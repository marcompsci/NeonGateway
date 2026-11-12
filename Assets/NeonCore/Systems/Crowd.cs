using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>Swift `Pedestrian.Mode`. `Entering`: heading in through a shop door; `Inside`: in there.</summary>
    public enum PedestrianMode { Walk, Flee, Down, Entering, Inside }

    /// <summary>A bystander on the sidewalks. Cartoon rules: a hit knocks them flat; a few seconds
    /// later they're gone and someone else walks in elsewhere.</summary>
    public struct Pedestrian : IEquatable<Pedestrian>
    {
        public readonly int Id;
        public Vec2 Position;
        public double Heading;
        public PedestrianMode Mode;
        /// <summary>Seconds left fleeing, or lying down before respawning.</summary>
        public double Timer;
        /// <summary>Where a walker is heading, or what a runner is fleeing from.</summary>
        public Vec2 Target;
        /// <summary>Picks the clothes colours when drawn.</summary>
        public int Look;
        /// <summary>The door (index into `Crowd.Doors`) they're going in or are behind.</summary>
        public int? Door;

        public Pedestrian(int id, Vec2 position, double heading, Vec2 target, int look)
        {
            Id = id;
            Position = position;
            Heading = heading;
            Mode = PedestrianMode.Walk;
            Timer = 0;
            Target = target;
            Look = look;
            Door = null;
        }

        public bool IsDown => Mode == PedestrianMode.Down;
        /// <summary>Out on the street and standing: can be seen, hit, scared, and is a witness.</summary>
        public bool IsOut => Mode != PedestrianMode.Down && Mode != PedestrianMode.Inside;

        public bool Equals(Pedestrian o) =>
            Id == o.Id && Position == o.Position && Heading == o.Heading && Mode == o.Mode && Timer == o.Timer
            && Target == o.Target && Look == o.Look && Door == o.Door;
        public override bool Equals(object obj) => obj is Pedestrian o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, Position, Mode);
    }

    /// <summary>Everyone on foot who isn't the player. Walkers stay on footpaths; gunfire or a crash
    /// nearby sends them running.</summary>
    public sealed class Crowd
    {
        public const double WalkSpeed = 18.0;   // 1.4 m/s, an easy city stroll
        public const double FleeSpeed = 60.0;   // 4.7 m/s, running away
        public const double FleeSeconds = 4.0;
        public const double DownSeconds = 4.0;
        /// <summary>Respawns happen at least this far from the player, out of sight.</summary>
        public const double RespawnDistance = 700.0;
        public const double Radius = 8.0;
        /// <summary>A walker passing within this of a doorstep may pop in.</summary>
        public const double DoorReach = 200.0;
        /// <summary>Chance (per tile reached) of going into a nearby door.</summary>
        public const double DoorChance = 0.12;
        /// <summary>Seconds spent inside before coming back out (Swift `insideSeconds: 8...20`).</summary>
        public const double InsideSecondsMin = 8;
        public const double InsideSecondsMax = 20;
        /// <summary>Big maps: anyone left far behind reappears nearby.</summary>
        public const double StrayDistance = 2600.0;

        /// <summary>A shop door: where people wait on the sidewalk, and the door itself.</summary>
        public readonly struct Door : IEquatable<Door>
        {
            public readonly Vec2 Step;
            public readonly Vec2 DoorPoint;

            public Door(Vec2 step, Vec2 door)
            {
                Step = step;
                DoorPoint = door;
            }

            public bool Equals(Door o) => Step == o.Step && DoorPoint == o.DoorPoint;
            public override bool Equals(object obj) => obj is Door o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(Step, DoorPoint);
        }

        public readonly IReadOnlyList<Door> Doors;
        public List<Pedestrian> People = new List<Pedestrian>();
        internal readonly District District;
        internal readonly IReadOnlyList<TileCoord> Footpaths;
        internal readonly Dictionary<int, List<TileCoord>> FootpathBuckets;
        SplitMix64 rng;

        Crowd(District district, IReadOnlyList<Door> doors, IReadOnlyList<TileCoord> footpaths,
              Dictionary<int, List<TileCoord>> buckets, SplitMix64 rng)
        {
            District = district;
            Doors = doors;
            Footpaths = footpaths;
            FootpathBuckets = buckets;
            this.rng = rng;
        }

        public Crowd(District district, int count, Vec2 avoid, ulong seed, IReadOnlyList<Door> doors = null)
        {
            District = district;
            Doors = doors ?? Array.Empty<Door>();
            rng = new SplitMix64(seed ^ 0xC0FFEEUL);
            Footpaths = FootpathTiles(district);
            var buckets = new Dictionary<int, List<TileCoord>>();
            foreach (var c in Footpaths)
            {
                int key = District.BucketKey(c.Col, c.Row);
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<TileCoord>();
                list.Add(c);
            }
            FootpathBuckets = buckets;
            for (int id = 0; id < count; id++)
            {
                var spot = RandomFootpath(avoid, 160) ?? district.Bounds.Center;
                People.Add(new Pedestrian(id, spot, 0, spot, (int)(rng.Next() % 6)));
            }
            for (int i = 0; i < People.Count; i++)
            {
                var p = People[i];
                p.Target = NextTarget(p.Position);
                People[i] = p;
            }
        }

        /// <summary>Deep copy (Swift value semantics). The district and footpath index are shared (immutable).</summary>
        public Crowd Clone() => new Crowd(District, Doors, Footpaths, FootpathBuckets, rng) { People = new List<Pedestrian>(People) };

        static bool IsFootpathKind(TileKind k) =>
            k == TileKind.Sidewalk || k == TileKind.Plaza || k == TileKind.Alley || k == TileKind.Dock;

        internal static List<TileCoord> FootpathTiles(District district)
        {
            var output = new List<TileCoord>();
            for (int r = 0; r < district.Rows; r++)
                for (int c = 0; c < district.Cols; c++)
                {
                    var t = new TileCoord(c, r);
                    if (IsFootpathKind(district.Tile(t))) output.Add(t);
                }
            return output;
        }

        internal bool IsFootpath(TileCoord c) => IsFootpathKind(District.Tile(c));

        internal Vec2? RandomFootpath(Vec2 p, double minDistance)
        {
            if (Footpaths.Count == 0) return null;
            // On a big map, walkers come back near the player.
            IReadOnlyList<TileCoord> pool = District.IsLarge ? NearbyFootpaths(p, minDistance + 900) : Footpaths;
            if (pool.Count == 0) return null;
            for (int n = 0; n < 40; n++)
            {
                var c = pool[(int)(rng.Next() % (ulong)pool.Count)];
                var spot = District.Center(c);
                if ((spot - p).Length >= minDistance) return spot;
            }
            return null;
        }

        /// <summary>Footpath tiles in the buckets around `p` (big maps only).</summary>
        List<TileCoord> NearbyFootpaths(Vec2 p, double radius)
        {
            var c = District.Coord(p);
            int size = District.BucketSize;
            int span = (int)Math.Ceiling(radius / District.TileSize / size);
            var output = new List<TileCoord>();
            for (int dr = -span; dr <= span; dr++)
                for (int dc = -span; dc <= span; dc++)
                    if (FootpathBuckets.TryGetValue((c.Row / size + dr) * 10_000 + (c.Col / size + dc), out var list))
                        output.AddRange(list);
            return output;
        }

        static readonly (int, int)[] Steps = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        /// <summary>A neighbouring footpath tile to stroll to (any direction, so walkers wander).</summary>
        internal Vec2 NextTarget(Vec2 p)
        {
            var here = District.Coord(p);
            var options = new List<TileCoord>();
            foreach (var (dc, dr) in Steps)
            {
                var t = new TileCoord(here.Col + dc, here.Row + dr);
                if (IsFootpath(t)) options.Add(t);
            }
            if (options.Count == 0) return District.Center(here);
            return District.Center(options[(int)(rng.Next() % (ulong)options.Count)]);
        }

        public void Step(double dt, Vec2 player)
        {
            for (int i = 0; i < People.Count; i++)
            {
                var p = People[i];
                if (District.IsLarge && p.Mode != PedestrianMode.Down && p.Mode != PedestrianMode.Inside
                    && (p.Position - player).Length > StrayDistance
                    && RandomFootpath(player, RespawnDistance) is Vec2 stray)
                {
                    p.Position = stray;
                    p.Mode = PedestrianMode.Walk;
                    p.Door = null;
                    p.Target = NextTarget(stray);
                }
                switch (p.Mode)
                {
                    case PedestrianMode.Walk:
                    {
                        var delta = p.Target - p.Position;
                        if (delta.Length < 6)
                        {
                            if (NearbyDoor(p.Position) is int d && (double)(rng.Next() % 1000) / 1000 < DoorChance)
                            {
                                p.Mode = PedestrianMode.Entering;
                                p.Door = d;
                                p.Target = Doors[d].Step;
                            }
                            else
                            {
                                p.Target = NextTarget(p.Position);
                            }
                        }
                        else
                        {
                            var dir = delta * (1 / delta.Length);
                            p.Heading = Math.Atan2(dir.Y, dir.X);
                            p.Position += dir * Math.Min(WalkSpeed * dt, delta.Length);
                        }
                        break;
                    }
                    case PedestrianMode.Flee:
                    {
                        p.Timer -= dt;
                        var away = p.Position - p.Target;
                        if (away.Length < 0.001) away = new Vec2(1, 0);
                        var dir = away * (1 / away.Length);
                        var next = p.Position + dir * FleeSpeed * dt;
                        // Runners don't go through walls; they just stop at them.
                        if (!District.Tile(next).IsSolid()) p.Position = next;
                        p.Heading = Math.Atan2(dir.Y, dir.X);
                        if (p.Timer <= 0)
                        {
                            p.Mode = PedestrianMode.Walk;
                            p.Target = NextTarget(p.Position);
                        }
                        break;
                    }
                    case PedestrianMode.Entering:
                    {
                        if (!(p.Door is int d) || d < 0 || d >= Doors.Count)
                        {
                            p.Mode = PedestrianMode.Walk;
                            break;
                        }
                        var delta = p.Target - p.Position;
                        if (delta.Length < 4)
                        {
                            if (p.Target == Doors[d].Step)
                            {
                                p.Target = Doors[d].DoorPoint;   // through the door
                            }
                            else
                            {
                                p.Mode = PedestrianMode.Inside;
                                p.Timer = InsideSecondsMin
                                    + (double)(rng.Next() % 1000) / 1000 * (InsideSecondsMax - InsideSecondsMin);
                            }
                        }
                        else
                        {
                            var dir = delta * (1 / delta.Length);
                            p.Heading = Math.Atan2(dir.Y, dir.X);
                            p.Position += dir * Math.Min(WalkSpeed * dt, delta.Length);
                        }
                        break;
                    }
                    case PedestrianMode.Inside:
                    {
                        p.Timer -= dt;
                        if (p.Timer <= 0 && p.Door is int d && d >= 0 && d < Doors.Count)
                        {
                            // Back out through the same door, onto the sidewalk.
                            p.Mode = PedestrianMode.Walk;
                            p.Position = Doors[d].DoorPoint;
                            p.Target = Doors[d].Step;
                            p.Door = null;
                            p.Look = (int)(rng.Next() % 6);
                        }
                        else if (p.Door == null)
                        {
                            p.Mode = PedestrianMode.Walk;
                        }
                        break;
                    }
                    case PedestrianMode.Down:
                    {
                        p.Timer -= dt;
                        if (p.Timer <= 0)
                        {
                            var spot = RandomFootpath(player, RespawnDistance) ?? p.Position;
                            p.Position = spot;
                            p.Mode = PedestrianMode.Walk;
                            p.Target = NextTarget(spot);
                            p.Look = (int)(rng.Next() % 6);
                        }
                        break;
                    }
                }
                People[i] = p;
            }
        }

        /// <summary>The closest door within reach of `p`, if any.</summary>
        internal int? NearbyDoor(Vec2 p)
        {
            int? best = null;
            for (int i = 0; i < Doors.Count; i++)
            {
                double d = (Doors[i].Step - p).Length;
                if (!(d < DoorReach)) continue;
                if (best == null || d < (Doors[best.Value].Step - p).Length) best = i;
            }
            return best;
        }

        /// <summary>Knocks someone flat. False if they were already down (or inside).</summary>
        public bool KnockDown(int index)
        {
            if (index < 0 || index >= People.Count || !People[index].IsOut) return false;
            var p = People[index];
            p.Mode = PedestrianMode.Down;
            p.Door = null;
            p.Timer = DownSeconds;
            People[index] = p;
            return true;
        }

        /// <summary>Everyone standing within `radius` of `point` runs away from it.</summary>
        public void Scare(Vec2 point, double radius)
        {
            for (int i = 0; i < People.Count; i++)
            {
                var p = People[i];
                if (!(p.IsOut && (p.Position - point).Length < radius)) continue;
                p.Mode = PedestrianMode.Flee;
                p.Door = null;
                p.Timer = FleeSeconds;
                p.Target = point;
                People[i] = p;
            }
        }
    }
}
