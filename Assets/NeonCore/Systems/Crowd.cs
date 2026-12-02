using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>Swift `Pedestrian.Mode`. `Entering`: heading in through a shop door; `Inside`: in there.</summary>
    public enum PedestrianMode { Walk, Flee, Down, Entering, Inside }

    /// <summary>Round 5 street life: what a walker is doing besides strolling (only with `Crowd.Signals` set).
    /// `ToKerb`/`Waiting`/`Crossing`: using a signalled crosswalk; `Boarding`/`Riding`: taking the bus.</summary>
    public enum PedestrianErrand : byte { None, ToKerb, Waiting, Crossing, Boarding, Riding }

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
        /// <summary>Round 5: their own walking pace (points/s; 0 = the standard stroll). Joggers are about 3 m/s.</summary>
        public double Pace;
        /// <summary>Round 5: a crosswalk or a bus ride in progress.</summary>
        public PedestrianErrand Errand;
        /// <summary>The crosswalk (index into `TrafficSignals.Crosswalks`) they're using, and from which end.</summary>
        public int Crosswalk;
        public bool FromA;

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
            Pace = 0;
            Errand = PedestrianErrand.None;
            Crosswalk = -1;
            FromA = false;
        }

        /// <summary>Points per second they walk at right now (0 while waiting at a kerb).</summary>
        public double Speed => Mode == PedestrianMode.Flee ? Crowd.FleeSpeed
            : Mode != PedestrianMode.Walk && Mode != PedestrianMode.Entering ? 0
            : Errand == PedestrianErrand.Waiting ? 0
            : (Pace > 0 ? Pace : Crowd.WalkSpeed) * (Errand == PedestrianErrand.Crossing ? Crowd.CrossingHurry : 1);

        /// <summary>A jogger (Round 5 pace variety).</summary>
        public bool Jogging => Pace >= Crowd.JogPace - 4 && Mode == PedestrianMode.Walk && Errand != PedestrianErrand.Waiting;

        public bool IsDown => Mode == PedestrianMode.Down;
        /// <summary>Out on the street and standing: can be seen, hit, scared, and is a witness.</summary>
        public bool IsOut => Mode != PedestrianMode.Down && Mode != PedestrianMode.Inside;

        public bool Equals(Pedestrian o) =>
            Id == o.Id && Position == o.Position && Heading == o.Heading && Mode == o.Mode && Timer == o.Timer
            && Target == o.Target && Look == o.Look && Door == o.Door && Pace == o.Pace && Errand == o.Errand
            && Crosswalk == o.Crosswalk && FromA == o.FromA;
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
        // Round 5 street life (only with `Signals` set).
        /// <summary>A jog: about 3 m/s.</summary>
        public const double JogPace = 38.4;
        /// <summary>Share of people who jog.</summary>
        public const double JoggerShare = 0.18;
        /// <summary>Chance of using a crosswalk when a walker reaches its corner.</summary>
        public const double CrossChance = 0.4;
        /// <summary>People step a little quicker over the road.</summary>
        public const double CrossingHurry = 1.15;
        /// <summary>Seconds of a bus ride before the rider gets off somewhere else.</summary>
        public const double RideSecondsMin = 25, RideSecondsMax = 70;

        /// <summary>Round 5: the city's signals. When set, walkers use the crosswalks and wait for the walk phase.</summary>
        public TrafficSignals Signals;
        /// <summary>Round 5 counters (the smoke test reads them).</summary>
        public int Crossings, Waits;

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
        /// <summary>Round 10 (Npc10): pauses (0), hurries (&gt; 1) or leaves (1) walkers on no errand. Null = none.</summary>
        public ICrowdPace PaceHook;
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
        public Crowd Clone() => new Crowd(District, Doors, Footpaths, FootpathBuckets, rng)
        {
            People = new List<Pedestrian>(People), Signals = Signals?.Clone(), Crossings = Crossings, Waits = Waits,
        };

        /// <summary>Round 5: everyone gets their own pace (strollers 1.2–1.55 m/s, about one in six jogs at ~3 m/s).
        /// The signals are shared with the city (`City.EnableStreetLife`).</summary>
        public void EnableStreetLife(TrafficSignals signals, ulong seed)
        {
            Signals = signals;
            var r = new SplitMix64(seed ^ 0x5EED_CA11UL);
            for (int i = 0; i < People.Count; i++)
            {
                var p = People[i];
                double u = (double)(r.Next() % 1000) / 1000;
                p.Pace = u < JoggerShare ? JogPace + (double)(r.Next() % 100) / 100 * 3 - 1.5
                                         : 15.4 + (double)(r.Next() % 1000) / 1000 * 4.4;
                People[i] = p;
            }
        }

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
            District.AddOuterFootpathsNear(p, radius, output);   // round 9: the towns of Solara State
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
                    p.Errand = PedestrianErrand.None;
                    p.Target = NextTarget(stray);
                }
                switch (p.Mode)
                {
                    case PedestrianMode.Walk:
                    {
                        if (p.Errand != PedestrianErrand.None && Signals != null)
                        {
                            StepErrand(ref p, dt);
                            break;
                        }
                        double paceK = PaceHook != null ? PaceHook.PaceScale(p.Id) : 1;   // Round 10 (Npc10): stop to do something, or hurry
                        if (paceK <= 0) break;
                        var delta = p.Target - p.Position;
                        if (delta.Length < 6)
                        {
                            if (Signals != null && TryCrosswalk(ref p)) { }
                            else if (NearbyDoor(p.Position) is int d && (double)(rng.Next() % 1000) / 1000 < DoorChance)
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
                            p.Position += dir * Math.Min((p.Pace > 0 ? p.Pace : WalkSpeed) * paceK * dt, delta.Length);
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
                        if (p.Errand == PedestrianErrand.Riding)
                        {
                            // A bus rider gets off somewhere else (unless a stop lets them off first).
                            if (p.Timer <= 0)
                            {
                                var spot = RandomFootpath(player, RespawnDistance) ?? p.Position;
                                p.Position = spot;
                                p.Mode = PedestrianMode.Walk;
                                p.Errand = PedestrianErrand.None;
                                p.Target = NextTarget(spot);
                            }
                        }
                        else if (p.Timer <= 0 && p.Door is int d && d >= 0 && d < Doors.Count)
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

        // MARK: Round 5: crosswalks and buses

        /// <summary>At a crosswalk corner, maybe head for the kerb to cross. True when they do.</summary>
        bool TryCrosswalk(ref Pedestrian p)
        {
            var here = District.Coord(p.Position);
            Signals.CrosswalksAt(here, out int a, out int b);
            if (a < 0) return false;
            if ((double)(rng.Next() % 1000) / 1000 >= CrossChance) return false;
            int k = b >= 0 && (rng.Next() & 1) == 1 ? b : a;
            var cw = Signals.Crosswalks[k];
            p.Crosswalk = k;
            p.FromA = cw.A == here;
            p.Errand = PedestrianErrand.ToKerb;
            p.Target = WaitSpot(cw, p.FromA, p.Id);
            return true;
        }

        /// <summary>Sends walker `index` to a crosswalk's kerb (end A or B) to wait for the walk phase (tests, smoke).</summary>
        public bool StartCrossing(int index, int crosswalk, bool fromA)
        {
            if (Signals == null || index < 0 || index >= People.Count || crosswalk < 0 || crosswalk >= Signals.Crosswalks.Count) return false;
            var p = People[index];
            var cw = Signals.Crosswalks[crosswalk];
            p.Mode = PedestrianMode.Walk;
            p.Door = null;
            p.Position = District.Center(fromA ? cw.A : cw.B);
            p.Crosswalk = crosswalk;
            p.FromA = fromA;
            p.Errand = PedestrianErrand.ToKerb;
            p.Target = WaitSpot(cw, fromA, p.Id);
            People[index] = p;
            return true;
        }

        /// <summary>Where someone waits at a kerb: spread along the kerb and back from the edge so a group stands together.</summary>
        static Vec2 WaitSpot(in Crosswalk cw, bool fromA, int id)
        {
            var along = cw.Along;
            var side = new Vec2(-along.Y, along.X);
            var kerb = fromA ? cw.KerbA : cw.KerbB;
            var back = fromA ? along * -1 : along;
            return kerb + side * (((id % 5) - 2) * 7.0) + back * ((id % 3) * 7.0);
        }

        void StepErrand(ref Pedestrian p, double dt)
        {
            switch (p.Errand)
            {
                case PedestrianErrand.ToKerb:
                case PedestrianErrand.Crossing:
                case PedestrianErrand.Boarding:
                {
                    var delta = p.Target - p.Position;
                    double step = p.Speed * dt;
                    if (delta.Length <= Math.Max(2, step))
                    {
                        p.Position = p.Target;
                        if (p.Errand == PedestrianErrand.ToKerb)
                        {
                            p.Errand = PedestrianErrand.Waiting;
                            Waits++;
                            var cw = Signals.Crosswalks[p.Crosswalk];
                            var to = (p.FromA ? cw.KerbB : cw.KerbA) - p.Position;
                            p.Heading = Math.Atan2(to.Y, to.X);
                        }
                        else if (p.Errand == PedestrianErrand.Crossing)
                        {
                            p.Errand = PedestrianErrand.None;
                            p.Crosswalk = -1;
                            Crossings++;
                            p.Target = NextTarget(p.Position);
                        }
                        else
                        {
                            // Through the bus door.
                            p.Errand = PedestrianErrand.Riding;
                            p.Mode = PedestrianMode.Inside;
                            p.Door = null;
                            p.Timer = RideSecondsMin + (double)(rng.Next() % 1000) / 1000 * (RideSecondsMax - RideSecondsMin);
                        }
                    }
                    else
                    {
                        var dir = delta * (1 / delta.Length);
                        p.Heading = Math.Atan2(dir.Y, dir.X);
                        p.Position += dir * step;
                    }
                    break;
                }
                case PedestrianErrand.Waiting:
                {
                    if (p.Crosswalk < 0 || p.Crosswalk >= Signals.Crosswalks.Count) { p.Errand = PedestrianErrand.None; break; }
                    var cw = Signals.Crosswalks[p.Crosswalk];
                    if (Signals.WalkOn(cw))
                    {
                        p.Errand = PedestrianErrand.Crossing;
                        // Straight over to the matching spot on the far kerb.
                        var near = p.FromA ? cw.KerbA : cw.KerbB;
                        var far = p.FromA ? cw.KerbB : cw.KerbA;
                        var offset = p.Position - near;
                        var along = cw.Along;
                        double sideways = offset.Dot(new Vec2(-along.Y, along.X));
                        p.Target = far + new Vec2(-along.Y, along.X) * sideways;
                    }
                    break;
                }
                default:
                    p.Errand = PedestrianErrand.None;
                    break;
            }
        }

        /// <summary>Round 5: up to `count` walkers near a bus door walk to it and get on (they ride, then get off
        /// elsewhere). Returns how many set off.</summary>
        public int Board(Vec2 door, double radius, int count)
        {
            int n = 0;
            for (int i = 0; i < People.Count && n < count; i++)
            {
                var p = People[i];
                if (p.Mode != PedestrianMode.Walk || p.Errand != PedestrianErrand.None) continue;
                if (!((p.Position - door).Length < radius)) continue;
                p.Errand = PedestrianErrand.Boarding;
                p.Target = door;
                People[i] = p;
                n++;
            }
            return n;
        }

        /// <summary>Round 5: up to `count` people step off a bus at `door`: riders first, otherwise walkers far from the
        /// player (out of sight) are brought here. Returns how many got off.</summary>
        public int Alight(Vec2 door, Vec2 player, int count)
        {
            int n = 0;
            for (int i = 0; i < People.Count && n < count; i++)
            {
                var p = People[i];
                if (p.Errand != PedestrianErrand.Riding) continue;
                Off(ref p, door);
                People[i] = p;
                n++;
            }
            for (int i = 0; i < People.Count && n < count; i++)
            {
                var p = People[i];
                if (p.Mode != PedestrianMode.Walk || p.Errand != PedestrianErrand.None || (p.Position - player).Length < RespawnDistance + 300) continue;
                if ((door - player).Length < 60) break;
                Off(ref p, door);
                People[i] = p;
                n++;
            }
            return n;
        }

        void Off(ref Pedestrian p, Vec2 door)
        {
            p.Mode = PedestrianMode.Walk;
            p.Errand = PedestrianErrand.None;
            p.Door = null;
            p.Position = door;
            var here = District.Coord(door);
            p.Target = IsFootpath(here) ? NextTarget(door) : door;
        }

        /// <summary>Knocks someone flat. False if they were already down (or inside).</summary>
        public bool KnockDown(int index)
        {
            if (index < 0 || index >= People.Count || !People[index].IsOut) return false;
            var p = People[index];
            p.Mode = PedestrianMode.Down;
            p.Door = null;
            p.Errand = PedestrianErrand.None;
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
                if (p.Errand != PedestrianErrand.Riding) p.Errand = PedestrianErrand.None;
                p.Timer = FleeSeconds;
                p.Target = point;
                People[i] = p;
            }
        }
    }
}
