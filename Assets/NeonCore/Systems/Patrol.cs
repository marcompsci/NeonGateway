using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum PatrolMode
    {
        /// <summary>Driving between random road tiles at a relaxed speed.</summary>
        Cruise,
        /// <summary>Has the player in sight (or just lost them) and is driving at them flat out.</summary>
        Chase,
        /// <summary>Lost the player; driving to where they were last seen, then giving up.</summary>
        Search,
    }

    /// <summary>One Harbor Patrol cruiser.</summary>
    public sealed class Patrol
    {
        public readonly int Id;
        public VehicleState Car;
        public PatrolMode Mode = PatrolMode.Cruise;
        public Vec2? LastSeen;
        /// <summary>Seconds since the player was last in sight (chase) or since the search began (search).</summary>
        public double ModeTime;
        /// <summary>Shots a cruiser can take before it's disabled.</summary>
        public int Health = MaxHealth;
        public const int MaxHealth = 6;
        /// <summary>Pulled over with the officers out on foot.</summary>
        public bool Parked;
        internal Autopilot Pilot;
        internal Driver Driver = new Driver(null);
        internal double ReplanTime;
        /// <summary>Round 5: part of a roadblock (parked across a street).</summary>
        public bool Roadblock;
        /// <summary>Round 5 tactics: chasing wide on the player's left (-1) or right (+1); 0 = straight at them.</summary>
        public int FlankSide;
        /// <summary>Round 5 tactics: the spot this unit is sweeping around the last sighting.</summary>
        public Vec2? Sweep;

        public Patrol(int id, VehicleState car)
        {
            Id = id;
            Car = car;
        }

        public Patrol Clone() => new Patrol(Id, Car)
        {
            Mode = Mode, LastSeen = LastSeen, ModeTime = ModeTime, Health = Health, Parked = Parked,
            Pilot = Pilot?.Clone(), Driver = Driver, ReplanTime = ReplanTime, Roadblock = Roadblock, FlankSide = FlankSide,
            Sweep = Sweep,
        };
    }

    public static class PatrolBrain
    {
        public static readonly VehicleSpec Spec = VehicleSpec.HarborPatrol;
        /// <summary>Round 10: what patrols actually drive with. The player's car now accelerates like a real car
        /// (round 10 driving model, a sports car takes ~4-5 s to 100 km/h), so the cruiser's arcade launch (340, about
        /// 1 s to 100 km/h) is cut to an interceptor's (~2 s); top speed and braking are unchanged.</summary>
        public static readonly VehicleSpec Drive = new VehicleSpec(VehicleID.HarborPatrol, "Harbor Patrol cruiser", 470, 200, 900, 160, 140, 3.0, 0.55, 0.9, 1.2, 15, 99);
        /// <summary>How far ahead a patrol can see, and its field of view either side of the nose.</summary>
        public const double VisionRange = 440.0;
        public const double VisionHalfAngle = Math.PI / 4;
        /// <summary>Anything this close is noticed whichever way the patrol faces.</summary>
        public const double NearRange = 150.0;
        /// <summary>A chase becomes a search after this long out of sight.</summary>
        public const double ChaseMemory = 1.5;
        /// <summary>A search gives up after this long.</summary>
        public const double SearchTime = 6.0;
        /// <summary>A chasing patrol this close to a slow player stops to box them in.</summary>
        public const double BoxInDistance = 70.0;
        /// <summary>Top speed of a cruiser chasing someone on foot: between a run and a sprint.</summary>
        public const double FootChaseSpeed = 112.0;   // between the player's jog and sprint
        /// <summary>Cruising speed cap, points/s.</summary>
        public const double CruiseSpeed = 230.0;

        /// <summary>Clear line of sight between two points (no solid tile in the way).</summary>
        public static bool LineOfSight(Vec2 a, Vec2 b, District district)
        {
            var delta = b - a;
            double length = delta.Length;
            int steps = Math.Max(1, (int)(length / 24));
            for (int i = 1; i < steps; i++)
            {
                var p = a + delta * ((double)i / steps);
                if (district.Tile(p).IsSolid()) return false;
            }
            return true;
        }

        /// <summary>Round 5 tactics: a search lasts longer and sweeps the streets around the last sighting.</summary>
        public const double TacticalSearchTime = 11.0;
        public const double SweepRadius = 420.0;
        /// <summary>Round 5 tactics: how far a flanking unit runs wide of the player.</summary>
        public const double FlankOffset = 80.0;

        public static bool CanSee(VehicleState patrol, Vec2 target, District district) => CanSee(patrol, target, district, VisionRange);

        /// <summary>`range`: shorter while the player hides (a garage, an alley).</summary>
        public static bool CanSee(VehicleState patrol, Vec2 target, District district, double range)
        {
            var delta = target - patrol.Position;
            double distance = delta.Length;
            if (!(distance <= range)) return false;
            if (distance > NearRange)
            {
                double angle = Math.IEEERemainder(Math.Atan2(delta.Y, delta.X) - patrol.Heading, 2 * Math.PI);
                if (!(Math.Abs(angle) <= VisionHalfAngle)) return false;
            }
            return LineOfSight(patrol.Position, target, district);
        }

        /// <summary>Picks a random road tile at least `minDistance` from `away`.</summary>
        public static Vec2? RandomRoadPoint(District district, Vec2 away, double minDistance, ref SplitMix64 rng)
        {
            // On a big map, only roads around the player.
            IReadOnlyList<TileCoord> roads = district.IsLarge
                ? district.RoadTilesNear(away, minDistance + 900)
                : district.RoadTiles;
            if (roads.Count == 0) return null;
            for (int n = 0; n < 30; n++)
            {
                var c = roads[(int)(rng.Next() % (ulong)roads.Count)];
                var p = district.Center(c);
                if ((p - away).Length >= minDistance) return p;
            }
            return null;
        }

        /// <summary>Advances one patrol by `dt`. Returns whether it saw the player this step.</summary>
        public static bool Step(Patrol patrol, VehicleState player, int heatStars, District district,
                                ref SplitMix64 rng, double dt, bool playerOnFoot = false, bool tactics = false,
                                double visionRange = VisionRange)
        {
            bool sees = CanSee(patrol.Car, player.Position, district, visionRange);
            if (sees) patrol.LastSeen = player.Position;

            // Mode changes.
            switch (patrol.Mode)
            {
                case PatrolMode.Cruise:
                case PatrolMode.Search:
                    if (sees && heatStars > 0)
                    {
                        patrol.Mode = PatrolMode.Chase;
                        patrol.ModeTime = 0;
                        patrol.Pilot = null;
                    }
                    break;
                case PatrolMode.Chase:
                    if (heatStars == 0)
                    {
                        patrol.Mode = PatrolMode.Cruise;
                        patrol.Pilot = null;
                    }
                    else if (sees)
                    {
                        patrol.ModeTime = 0;
                    }
                    break;
            }
            // A search only counts down once the patrol reaches the spot where it lost the player.
            bool atLastSeen = patrol.LastSeen is Vec2 ls ? (ls - patrol.Car.Position).Length < 250 : true;
            if (patrol.Mode != PatrolMode.Search || atLastSeen) patrol.ModeTime += dt;
            if (patrol.Mode == PatrolMode.Chase && patrol.ModeTime > ChaseMemory)
            {
                patrol.Mode = PatrolMode.Search;
                patrol.ModeTime = 0;
                patrol.Pilot = null;
            }
            if (patrol.Mode == PatrolMode.Search && patrol.ModeTime > (tactics ? TacticalSearchTime : SearchTime))
            {
                patrol.Mode = PatrolMode.Cruise;
                patrol.Pilot = null;
                patrol.Sweep = null;
            }
            if (patrol.Mode != PatrolMode.Search) patrol.Sweep = null;

            // Driving.
            var input = VehicleInput.Idle;
            patrol.ReplanTime -= dt;
            if (patrol.Parked)
            {
                // Officers are out: roll to a stop and wait.
                input = patrol.Car.ForwardSpeed > 5 ? new VehicleInput(brake: 1) : VehicleInput.Idle;
                patrol.Car = VehicleDynamics.Step(patrol.Car, input, Drive, dt);
                if (patrol.Car.Speed < 8) patrol.Car.Velocity = Vec2.Zero;
                return sees;
            }
            switch (patrol.Mode)
            {
                case PatrolMode.Chase:
                    if (sees && LineOfSight(patrol.Car.Position, player.Position, district))
                    {
                        if ((player.Position - patrol.Car.Position).Length < BoxInDistance && player.Speed < 120)
                        {
                            // Right on top of a slow player: pull up and box them in rather than ram.
                            input = patrol.Car.ForwardSpeed > 15 ? new VehicleInput(brake: 1) : VehicleInput.Idle;
                        }
                        else
                        {
                            double gap = (player.Position - patrol.Car.Position).Length;
                            if (playerOnFoot)
                                // A runner: creep after them rather than flooring it down a pavement.
                                patrol.Driver.SpeedCap = Math.Min(FootChaseSpeed, Math.Max(70, gap * 1.3));
                            else
                                patrol.Driver.SpeedCap = player.Speed < 150 ? Math.Max(90, gap * 1.6) : (double?)null;
                            var lead = player.Position + player.Velocity * 0.35;
                            if (tactics && patrol.FlankSide != 0 && !playerOnFoot && player.Speed > 140 && gap > 110)
                            {
                                // Flank: run wide and level with the player instead of tailing them.
                                double h = player.Heading;
                                var right = new Vec2(Math.Sin(h), -Math.Cos(h));
                                lead = player.Position + player.Velocity * 0.6 + right * (FlankOffset * patrol.FlankSide);
                            }
                            input = patrol.Driver.Steer(lead, patrol.Car, dt);
                        }
                    }
                    else
                    {
                        input = Follow(patrol, patrol.LastSeen ?? player.Position, district, null, 0.6, dt);
                    }
                    break;
                case PatrolMode.Search:
                    if (tactics && patrol.LastSeen is Vec2 seenAt && (seenAt - patrol.Car.Position).Length < 250 || patrol.Sweep != null)
                    {
                        // At the last sighting: sweep the nearby streets, one spot after another.
                        if (patrol.Sweep == null || (patrol.Sweep.Value - patrol.Car.Position).Length < 120)
                        {
                            patrol.Sweep = SweepPoint(district, patrol.LastSeen ?? patrol.Car.Position, patrol.Car.Position, ref rng);
                            patrol.Pilot = null;
                        }
                        input = Follow(patrol, patrol.Sweep ?? patrol.Car.Position, district, 260, 999, dt);
                    }
                    else input = Follow(patrol, patrol.LastSeen ?? patrol.Car.Position, district, null, 999, dt);
                    break;
                case PatrolMode.Cruise:
                    if (patrol.Pilot == null || patrol.Pilot.IsFinished)
                    {
                        var target = RandomRoadPoint(district, patrol.Car.Position, 600, ref rng);
                        patrol.Pilot = target is Vec2 t
                            ? Autopilot.Create(district, patrol.Car.Position, t, CruiseSpeed)
                            : null;
                    }
                    input = patrol.Pilot?.Input(patrol.Car, dt) ?? VehicleInput.Idle;
                    break;
            }

            patrol.Car = VehicleDynamics.Step(patrol.Car, input, Drive, dt);
            patrol.Car = Collision.Resolve(patrol.Car, Spec.Radius, district.SolidsNear(patrol.Car.Position, Spec.Radius)).State;
            return sees;
        }

        /// <summary>A road spot within `SweepRadius` of `around`, away from where the unit is.</summary>
        static Vec2? SweepPoint(District district, Vec2 around, Vec2 from, ref SplitMix64 rng)
        {
            var c = district.Coord(around);
            int span = (int)Math.Ceiling(SweepRadius / district.TileSize);
            for (int n = 0; n < 24; n++)
            {
                int dc = (int)(rng.Next() % (ulong)(2 * span + 1)) - span;
                int dr = (int)(rng.Next() % (ulong)(2 * span + 1)) - span;
                var t = new TileCoord(c.Col + dc, c.Row + dr);
                if (!district.Tile(t).IsRoad()) continue;
                var p = district.Center(t);
                if ((p - around).Length > SweepRadius || (p - from).Length < 150) continue;
                return p;
            }
            return null;
        }

        static VehicleInput Follow(Patrol patrol, Vec2 target, District district, double? cap, double replanEvery,
                                   double dt)
        {
            if (patrol.Pilot == null || patrol.ReplanTime <= 0)
            {
                patrol.Pilot = Autopilot.Create(district, patrol.Car.Position, target, cap);
                patrol.ReplanTime = replanEvery;
            }
            return patrol.Pilot?.Input(patrol.Car, dt) ?? VehicleInput.Idle;
        }
    }
}
