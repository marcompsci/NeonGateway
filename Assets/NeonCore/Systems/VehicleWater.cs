using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 7: where boats can go. Inside the map that is every Water tile; beyond it the open bay to the south and the
    /// ocean to the east (the water the views draw out to the horizon), up to `SouthReach` / `EastReach`, minus the
    /// moored and anchored ships, the sailboats and tugs riding at anchor, the marina's floating dock and the headland
    /// where the bridge lands. Everything that is not water is "shore": a boat's circle is pushed off it like a car
    /// off a wall, so a boat can never get onto land.
    /// </summary>
    public static class BayWater
    {
        /// <summary>Open water beyond the map edge (metres): south into the bay, east into the ocean.</summary>
        public const double SouthReachMetres = 560, EastReachMetres = 300;

        const double M = Round7Places.PointsPerMetre;

        /// <summary>Things afloat or ashore in the open water (world metres, x0, x1, z0, z1): the container ship at
        /// the terminal quay, the ship at anchor, the two tugs, the marina's walkway and slips, the jet ski float.</summary>
        public static readonly (double x0, double x1, double z0, double z1, string name)[] Hulls =
        {
            (395, 640, -4, 28, "container ship"),
            (760, 980, -330, -300, "anchored ship"),
            (368, 392, -37, -23, "tug"),
            (648, 672, -57, -43, "tug"),
            (804, 826.5, 10, 40, "marina slips"),
            (827, 833, 14, 20, "jet ski float"),
        };

        /// <summary>The sailboats riding at anchor in the bay (world metres; the same spots Assets/Game/World/CityCoast
        /// draws them at), each kept clear by `SailboatRadiusMetres`.</summary>
        public static IReadOnlyList<(double x, double z)> Sailboats => sailboats ??= MakeSailboats();
        static (double, double)[] sailboats;
        public const double SailboatRadiusMetres = 6;

        static (double, double)[] MakeSailboats()
        {
            var s = new (double, double)[7];
            for (int i = 0; i < 7; i++) s[i] = (250.0 + i * 140.0 + Hash(i, 1) * 60.0, -80.0 - Hash(i, 2) * 260.0);
            return s;
        }

        /// <summary>CityBuilder's tile hash (the views place the sailboats with it).</summary>
        static double Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093 ^ b * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (float)((h & 0xFFFF) / 65535f);
            }
        }

        /// <summary>The headland south-east of the beach (the bridge's landing), as an ellipse in metres.</summary>
        public const double HeadlandX = 1290, HeadlandZ = -230, HeadlandRX = 241, HeadlandRZ = 200;

        static bool Headland(double x, double z)
        {
            double ex = (x - HeadlandX) / HeadlandRX, ez = (z - HeadlandZ) / HeadlandRZ;
            return ex * ex + ez * ez < 1.08 * 1.08;
        }

        /// <summary>Whether a whole map-grid cell (it can lie outside the map) is open water.</summary>
        public static bool WaterCell(District d, int col, int row)
        {
            if (col >= 0 && col < d.Cols && row >= 0 && row < d.Rows) return d.Tile(new TileCoord(col, row)) == TileKind.Water;
            double t = d.TileSize / M;          // metres per tile
            double x = (col + 0.5) * t, z = (d.Rows - row - 0.5) * t;
            double w = d.Cols * t;
            bool south = row >= d.Rows && z > -SouthReachMetres && x > 0 && x < w + EastReachMetres;
            bool east = col >= d.Cols && row >= 0 && x < w + EastReachMetres && z > -SouthReachMetres;
            if (!south && !east) return false;
            return !Headland(x, z);
        }

        /// <summary>True if `p` (sim points) is open water.</summary>
        public static bool IsWater(District d, Vec2 p)
        {
            int col = (int)Math.Floor(p.X / d.TileSize), row = d.Rows - 1 - (int)Math.Floor(p.Y / d.TileSize);
            if (!WaterCell(d, col, row)) return false;
            double x = p.X / M, z = p.Y / M;
            foreach (var h in Hulls) if (x >= h.x0 && x <= h.x1 && z >= h.z0 && z <= h.z1) return false;
            foreach (var s in Sailboats) if ((x - s.x) * (x - s.x) + (z - s.z) * (z - s.z) < SailboatRadiusMetres * SailboatRadiusMetres) return false;
            return true;
        }

        /// <summary>Shore near a boat at `p` with `radius` (sim points): every non-water cell the circle could touch, plus
        /// the hulls and sailboats (as squares) close by. Reuses `into` when given.</summary>
        public static List<Rect> Shore(District d, Vec2 p, double radius, List<Rect> into = null)
        {
            var result = into ?? new List<Rect>();
            result.Clear();
            double T = d.TileSize;
            int minCol = (int)Math.Floor((p.X - radius) / T), maxCol = (int)Math.Floor((p.X + radius) / T);
            int minY = (int)Math.Floor((p.Y - radius) / T), maxY = (int)Math.Floor((p.Y + radius) / T);
            for (int col = minCol; col <= maxCol; col++)
                for (int yi = minY; yi <= maxY; yi++)
                {
                    int row = d.Rows - 1 - yi;
                    if (!WaterCell(d, col, row)) result.Add(new Rect(col * T, yi * T, T, T));
                }
            double reach = radius + 2 * T;
            foreach (var h in Hulls)
            {
                var r = new Rect(h.x0 * M, h.z0 * M, (h.x1 - h.x0) * M, (h.z1 - h.z0) * M);
                if (p.X > r.MinX - reach && p.X < r.MaxX + reach && p.Y > r.MinY - reach && p.Y < r.MaxY + reach) result.Add(r);
            }
            double sr = SailboatRadiusMetres * M;
            foreach (var s in Sailboats)
            {
                double sx = s.x * M, sz = s.z * M;
                if (Math.Abs(p.X - sx) < reach + sr && Math.Abs(p.Y - sz) < reach + sr) result.Add(new Rect(sx - sr, sz - sr, 2 * sr, 2 * sr));
            }
            return result;
        }
    }

    public static class VehicleIDWater
    {
        /// <summary>Round 7 watercraft: driven only on water (BayWater), rented at the marina.</summary>
        public static bool IsWatercraft(this VehicleID id) => id == VehicleID.JetSki || id == VehicleID.Speedboat;
    }

    /// <summary>A boat or jet ski on the water: the same arcade model as the cars (low grip, so it slides and carves),
    /// with the shore as its walls. `Step` is pure apart from the boat's own state.</summary>
    public sealed class Boat
    {
        public readonly VehicleID Model;
        public VehicleSpec Spec;
        /// <summary>A field (not a property), like the city's vehicles: `boat.State.Velocity = ...` works.</summary>
        public VehicleState State;
        /// <summary>Seconds on the water.</summary>
        public double Time;
        /// <summary>Hard knocks against the shore this trip.</summary>
        public int Knocks;
        /// <summary>The last step's impact speed into the shore (points/s), 0 if none.</summary>
        public double LastImpact { get; private set; }
        /// <summary>Wake strength 0..1 (speed and how hard it carves), for the views' trail and spray.</summary>
        public double Wake { get; private set; }

        readonly List<Rect> shore = new List<Rect>(16);

        /// <summary>Water drag (per second, fraction of speed) on top of the spec's rolling drag: boats coast less than cars.</summary>
        public const double WaterDrag = 0.18;
        public const double KnockSpeed = 120;

        public Boat(VehicleID model, Vec2 at, double heading)
        {
            Model = model;
            Spec = model.Spec();
            State = new VehicleState(at, heading);
        }

        public bool Moving => State.Speed > 6;

        public double Step(VehicleInput input, District d, double dt)
        {
            input.Move = null;
            var s = VehicleDynamics.Step(State, input, Spec, dt);
            s.Velocity *= Math.Max(0, 1 - WaterDrag * dt);
            s.IsDrifting = Math.Abs(s.SidewaysSpeed) > VehicleDynamics.DriftThreshold * 0.6 && s.Speed > Spec.MaxSpeed * 0.3;
            var r = Collision.Resolve(s, Spec.Radius, BayWater.Shore(d, s.Position, Spec.Radius, shore), 0.25);
            State = r.State;
            LastImpact = r.ImpactSpeed;
            if (r.ImpactSpeed > KnockSpeed) Knocks++;
            Time += dt;
            double carve = Math.Min(1, Math.Abs(State.SidewaysSpeed) / 120);
            Wake = Math.Min(1, State.Speed / Spec.MaxSpeed * 0.85 + carve * 0.35);
            return r.ImpactSpeed;
        }

        /// <summary>The view's bob: heave (metres), pitch and roll (degrees) on the swell at time `t`, flattening the
        /// waves the faster it planes; the bow lifts with speed. Pure, so the tests and every view agree.</summary>
        public static void Swell(double t, double speedFraction, double seed, out double heave, out double pitch, out double roll)
        {
            double calm = 1 - Math.Min(1, speedFraction) * 0.6;
            heave = (Math.Sin(t * 1.7 + seed) * 0.09 + Math.Sin(t * 2.9 + seed * 1.7) * 0.05) * calm + speedFraction * 0.12;
            pitch = (Math.Sin(t * 1.3 + seed * 0.7) * 2.2) * calm - Math.Min(1, speedFraction) * 4.5;
            roll = Math.Sin(t * 1.1 + seed * 1.3) * 3.0 * calm;
        }
    }

    /// <summary>A place to step on or off a boat: on foot at `Land` (a dock or quay tile), the boat at `Berth` (water).</summary>
    public readonly struct DockSpot
    {
        public readonly string Name;
        public readonly Vec2 Land, Berth;
        /// <summary>The heading a boat leaves the berth on (sim radians).</summary>
        public readonly double Heading;
        /// <summary>Boats and jet skis are rented here (any dock takes them back).</summary>
        public readonly bool Rentals;

        public DockSpot(string name, Vec2 land, Vec2 berth, double heading, bool rentals)
        {
            Name = name; Land = land; Berth = berth; Heading = heading; Rentals = rentals;
        }
    }

    /// <summary>
    /// Brightwater Marina (round 7): rent a jet ski or a speedboat on the quay, pay by the minute when it comes back to
    /// any dock. No renting with heat or from behind the wheel; you need at least a minute's money up front. The bill
    /// only takes what the player has (like the street fees) and goes in the books as Travel.
    /// </summary>
    public static class Marina
    {
        public const string Name = "Brightwater Marina";
        /// <summary>How close to stand (on foot) to a dock to rent or board (sim points, about 7 m).</summary>
        public const double UseRadius = 90;
        /// <summary>How close a boat must be to a dock's berth to step off (sim points, about 22 m).</summary>
        public const double ReturnRadius = 280;
        /// <summary>A boat must be slower than this to step off (points/s).</summary>
        public const double StepOffSpeed = 70;

        static Vec2 M(double x, double z) => Round7Places.Metres(x, z);

        public static readonly IReadOnlyList<DockSpot> Docks = new[]
        {
            new DockSpot(Name, M(825, 42.5), M(838, 30), -Math.PI / 2, true),
            new DockSpot("Fish market pier", M(898.5, 25), M(907, 25), 0, false),
            new DockSpot("Sundial Pier end", M(1188.5, 254.5), M(1197, 254.5), 0, false),
            new DockSpot("Old pier, Ironside", M(155, 21), M(155, 7), -Math.PI / 2, false),
        };

        public static DockSpot RentalDock => Docks[0];

        public static int RatePerMinute(VehicleID model) => model == VehicleID.Speedboat ? 30 : model == VehicleID.JetSki ? 15 : 0;

        public static string Label(VehicleID model) => model == VehicleID.Speedboat ? "speedboat" : "jet ski";

        /// <summary>Whole minutes, rounded up, at least one.</summary>
        public static int Cost(VehicleID model, double seconds) => Math.Max(1, (int)Math.Ceiling(Math.Max(0, seconds) / 60.0 - 1e-9)) * RatePerMinute(model);

        /// <summary>The dock whose land point is within `UseRadius` of someone on foot, or null.</summary>
        public static DockSpot? DockOnFoot(Vec2 at)
        {
            foreach (var d in Docks) if ((d.Land - at).Length <= UseRadius) return d;
            return null;
        }

        /// <summary>The dock whose berth a boat at `at` is within `ReturnRadius` of, or null.</summary>
        public static DockSpot? DockByBoat(Vec2 at)
        {
            DockSpot? best = null;
            double bestD = ReturnRadius;
            foreach (var d in Docks)
            {
                double dist = (d.Berth - at).Length;
                if (dist <= bestD) { bestD = dist; best = d; }
            }
            return best;
        }

        public enum Refusal { NotAtDock, NoRentalsHere, Wanted, InVehicle, AlreadyOut, NotEnoughCredits, NotABoat }

        public static string Message(this Refusal r)
        {
            switch (r)
            {
                case Refusal.NotAtDock: return "Rentals are on the Brightwater Marina quay.";
                case Refusal.NoRentalsHere: return "No rentals at this dock: Brightwater Marina rents boats.";
                case Refusal.Wanted: return "The marina won't rent to you with Harbor Patrol looking.";
                case Refusal.InVehicle: return "Get out of the car first.";
                case Refusal.AlreadyOut: return "You already have a boat out.";
                case Refusal.NotEnoughCredits: return "You need a minute's money up front.";
                default: return "That's not a boat.";
            }
        }

        public static Refusal? CanRent(PlayerProgress p, Vec2 at, VehicleID model, int stars, bool inVehicle, bool renting)
        {
            if (!model.IsWatercraft()) return Refusal.NotABoat;
            if (renting) return Refusal.AlreadyOut;
            if (inVehicle) return Refusal.InVehicle;
            var dock = DockOnFoot(at);
            if (dock == null) return Refusal.NotAtDock;
            if (!dock.Value.Rentals) return Refusal.NoRentalsHere;
            if (stars > 0) return Refusal.Wanted;
            if (p.Credits < RatePerMinute(model)) return Refusal.NotEnoughCredits;
            return null;
        }

        /// <summary>Pays for a rental of `seconds`: takes what the player has, up to the bill. Returns what was paid.</summary>
        public static int Settle(PlayerProgress p, VehicleID model, double seconds, double now = 0)
        {
            int bill = Cost(model, seconds);
            int paid = Math.Min(Math.Max(0, p.Credits), bill);
            if (paid <= 0) return 0;
            p.Credits -= paid;
            p.Books.Record(-paid, LedgerCategory.Travel, $"{Name}: {Label(model)} rental ({Math.Max(1, (int)Math.Ceiling(seconds / 60.0 - 1e-9))} min)", now);
            return paid;
        }
    }

    /// <summary>A gate on a timed course: within `Radius` of `At` counts as through it.</summary>
    public readonly struct CourseGate
    {
        public readonly string Name;
        public readonly Vec2 At;
        public readonly double Radius;

        public CourseGate(string name, Vec2 at, double radius)
        {
            Name = name; At = at; Radius = radius;
        }

        public bool Contains(Vec2 p) => (p - At).Length <= Radius;
    }

    public enum CourseEventKind { None, Started, Checkpoint, Finished, Abandoned }

    public readonly struct CourseEvent
    {
        public readonly CourseEventKind Kind;
        public readonly int Gate;
        public readonly double Time;
        public readonly bool NewBest;

        public CourseEvent(CourseEventKind kind, int gate = 0, double time = 0, bool newBest = false)
        {
            Kind = kind; Gate = gate; Time = time; NewBest = newBest;
        }

        public static readonly CourseEvent None = new CourseEvent(CourseEventKind.None);
    }

    /// <summary>
    /// A simple timed course (round 7: the Brightwater Bay boat course and the Paloma Canyon descent): pass gate 0 to
    /// start, each gate in order, the last to finish. A best time is kept. A run is dropped after `TimeLimit`, or when
    /// the player stops being eligible (out of the boat or car) for `GraceSeconds`. A loop course reuses gate 0 as its
    /// finish when `Loop` is set.
    /// </summary>
    public sealed class TimedCourse
    {
        public readonly string Name;
        public readonly IReadOnlyList<CourseGate> Gates;
        public readonly bool Loop;
        public readonly double TimeLimit;
        public const double GraceSeconds = 3;

        public bool Running { get; private set; }
        public int Next { get; private set; }
        public double Elapsed { get; private set; }
        public double? Best;
        /// <summary>Seconds after a finish or an abandoned run before gate 0 can start a new run (so a loop's finish
        /// doesn't restart it at once).</summary>
        public double Cooldown { get; private set; }
        double ineligible;

        public TimedCourse(string name, IReadOnlyList<CourseGate> gates, bool loop, double timeLimit, double? best = null)
        {
            Name = name; Gates = gates; Loop = loop; TimeLimit = timeLimit; Best = best;
        }

        /// <summary>Gates to pass after the start (the loop's finish counts as one).</summary>
        public int GatesToFinish => Loop ? Gates.Count : Gates.Count - 1;

        /// <summary>Where the next gate is (or the start while waiting).</summary>
        public CourseGate NextGate => Running ? Gates[Next % Gates.Count] : Gates[0];

        public void Cancel()
        {
            Running = false;
            Next = 0;
            Elapsed = 0;
        }

        public CourseEvent Step(Vec2 at, bool eligible, double dt)
        {
            if (Cooldown > 0) Cooldown = Math.Max(0, Cooldown - dt);
            if (!Running)
            {
                if (eligible && Cooldown <= 0 && Gates[0].Contains(at))
                {
                    Running = true;
                    Next = 1;
                    Elapsed = 0;
                    ineligible = 0;
                    return new CourseEvent(CourseEventKind.Started, 0);
                }
                return CourseEvent.None;
            }
            Elapsed += dt;
            ineligible = eligible ? 0 : ineligible + dt;
            if (Elapsed > TimeLimit || ineligible > GraceSeconds)
            {
                Cancel();
                Cooldown = 2;
                return new CourseEvent(CourseEventKind.Abandoned);
            }
            var gate = Gates[Next % Gates.Count];
            if (!eligible || !gate.Contains(at)) return CourseEvent.None;
            int passed = Next;
            Next++;
            bool done = Next > GatesToFinish;
            if (!done) return new CourseEvent(CourseEventKind.Checkpoint, passed, Elapsed);
            double time = Elapsed;
            bool best = Best == null || time < Best.Value;
            if (best) Best = time;
            Cancel();
            Cooldown = 4;
            return new CourseEvent(CourseEventKind.Finished, passed, time, best);
        }
    }

    /// <summary>Round 7 courses and their gates.</summary>
    public static class WaterCourses
    {
        public const string BayCourseName = "Brightwater Bay loop";

        /// <summary>The boat course (world metres): from the start buoy off the marina west along the wharf, round the
        /// terminal ship's tugs and out past the sailboats, back east round the ship at anchor and home.</summary>
        public static readonly (double x, double z)[] BayBuoys =
        {
            (850, -20), (720, -130), (470, -120), (320, -180), (370, -400), (700, -440), (1040, -420), (1025, -300),
        };

        public const double BuoyRadiusMetres = 25;

        public static IReadOnlyList<CourseGate> BayGates
        {
            get
            {
                var g = new CourseGate[BayBuoys.Length];
                for (int i = 0; i < g.Length; i++)
                    g[i] = new CourseGate(i == 0 ? "Start buoy" : $"Buoy {i}", Round7Places.Metres(BayBuoys[i].x, BayBuoys[i].z), BuoyRadiusMetres * Round7Places.PointsPerMetre);
                return g;
            }
        }

        public static TimedCourse NewBayCourse(double? best = null) => new TimedCourse(BayCourseName, BayGates, loop: true, timeLimit: 300, best);

        public static TimedCourse NewCanyonTrial(double? best = null) => new TimedCourse(Canyon.TrialName, Canyon.TrialGates, loop: false, timeLimit: 150, best);
    }

    /// <summary>Round 7 personal bests (boat course, canyon descent, the arcade cabinet), saved as their own small JSON
    /// record (the Unity side keeps it under `Key`), so the main save format is untouched.</summary>
    public sealed class WorldRecords
    {
        public const string Key = "neongetaway.unity.world7.v1";
        public double? BoatBest, CanyonBest;
        public int ArcadeBest;
        public string ArcadeBestName = "";
        public int BoatRentals, MinutesOnWater;

        public string Encode()
        {
            var o = new Dictionary<string, object>
            {
                ["v"] = 1, ["arcadeBest"] = ArcadeBest, ["arcadeName"] = ArcadeBestName ?? "", ["rentals"] = BoatRentals, ["minutes"] = MinutesOnWater,
            };
            if (BoatBest != null) o["boatBest"] = BoatBest.Value;
            if (CanyonBest != null) o["canyonBest"] = CanyonBest.Value;
            return Json.Write(o);
        }

        public static WorldRecords Decode(string json)
        {
            var r = new WorldRecords();
            if (string.IsNullOrEmpty(json)) return r;
            Dictionary<string, object> o;
            try { o = Json.ParseObject(json); }
            catch (Exception) { return r; }
            if (o == null) return r;
            r.BoatBest = Positive(o.OptDouble("boatBest"));
            r.CanyonBest = Positive(o.OptDouble("canyonBest"));
            r.ArcadeBest = Math.Max(0, o.Int("arcadeBest"));
            r.ArcadeBestName = o.Str("arcadeName", "") ?? "";
            r.BoatRentals = Math.Max(0, o.Int("rentals"));
            r.MinutesOnWater = Math.Max(0, o.Int("minutes"));
            return r;
        }

        static double? Positive(double? v) => v != null && v.Value > 0 && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) ? v : null;
    }
}
