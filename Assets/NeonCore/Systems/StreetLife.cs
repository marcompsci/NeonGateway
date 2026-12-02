using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 5 lanes: traffic drives a set distance right of a named street's real centre line (not the centre of
    /// whichever tile its route happens to use), which leaves the kerb lane free for parked cars and bus stops.
    /// Streets two or four tiles wide get this; anything else (the expressway, unnamed lanes) keeps the old lane.
    /// </summary>
    public static class StreetLanes
    {
        /// <summary>Travel lane: this far right of the centre line on a two-lane street (3.4 m).</summary>
        public const double Lane2 = 44;
        /// <summary>On a four-tile boulevard: the middle of the right-hand half.</summary>
        public const double Lane4 = 108;

        public static double LaneOffset(int width) => width >= 4 ? Lane4 : Lane2;
        /// <summary>Kerb lane (parking, bus stops): this far from the centre line.</summary>
        public static double KerbOffset(int width) => width * 64 - 30;

        sealed class Layout
        {
            public double[] H, V;
            public byte[] HW, VW;
        }

        static readonly Dictionary<District, Layout> layouts = new Dictionary<District, Layout>();

        static Layout For(District d)
        {
            lock (layouts)
            {
                if (layouts.TryGetValue(d, out var l)) return l;
                int n = d.Cols * d.Rows;
                l = new Layout { H = new double[n], V = new double[n], HW = new byte[n], VW = new byte[n] };
                foreach (var s in d.Streets)
                {
                    if (s.Width != 2 && s.Width != 4) continue;
                    if (s.Name == "Harborline Expressway") continue;
                    for (int k = s.From; k <= s.To; k++)
                        for (int w = 0; w < s.Width; w++)
                        {
                            int c = s.Horizontal ? k : s.Index + w;
                            int r = s.Horizontal ? s.Index + w : k;
                            if (c < 0 || c >= d.Cols || r < 0 || r >= d.Rows) continue;
                            if (d.Tile(new TileCoord(c, r)) != TileKind.Road) continue;
                            int i = r * d.Cols + c;
                            if (s.Horizontal && l.HW[i] == 0)
                            {
                                l.H[i] = d.RectOf(k, k, s.Index, s.Index + s.Width - 1).Center.Y;
                                l.HW[i] = (byte)s.Width;
                            }
                            else if (!s.Horizontal && l.VW[i] == 0)
                            {
                                l.V[i] = d.RectOf(s.Index, s.Index + s.Width - 1, k, k).Center.X;
                                l.VW[i] = (byte)s.Width;
                            }
                        }
                }
                layouts[d] = l;
                return l;
            }
        }

        /// <summary>Width of the named street running east-west (horizontal) or north-south through a tile, 0 if none.</summary>
        public static int WidthAt(District d, TileCoord c, bool horizontal)
        {
            if (c.Col < 0 || c.Col >= d.Cols || c.Row < 0 || c.Row >= d.Rows) return 0;
            var l = For(d);
            int i = c.Row * d.Cols + c.Col;
            return horizontal ? l.HW[i] : l.VW[i];
        }

        /// <summary>The centre line's y (horizontal) or x (vertical) through a tile; NaN if no such street.</summary>
        public static double CentreAt(District d, TileCoord c, bool horizontal)
        {
            if (WidthAt(d, c, horizontal) == 0) return double.NaN;
            var l = For(d);
            int i = c.Row * d.Cols + c.Col;
            return horizontal ? l.H[i] : l.V[i];
        }

        /// <summary>A route's tiles as points in the right-hand travel lane.</summary>
        public static List<Vec2> Lane(District d, IReadOnlyList<TileCoord> route)
        {
            var output = new List<Vec2>(route.Count + 1);
            var l = For(d);
            for (int i = 0; i < route.Count; i++)
            {
                var t = route[i];
                var centre = d.Center(t);
                int dc, dr;
                if (i < route.Count - 1) { dc = route[i + 1].Col - t.Col; dr = route[i + 1].Row - t.Row; }
                else if (i > 0) { dc = t.Col - route[i - 1].Col; dr = t.Row - route[i - 1].Row; }
                else { output.Add(centre); continue; }
                var dir = new Vec2(Math.Sign(dc), -Math.Sign(dr));   // rows count down the map
                var right = new Vec2(dir.Y, -dir.X);
                int idx = t.Row * d.Cols + t.Col;
                bool inside = t.Col >= 0 && t.Col < d.Cols && t.Row >= 0 && t.Row < d.Rows;
                if (inside && dc != 0 && l.HW[idx] > 0)
                    output.Add(new Vec2(centre.X, l.H[idx]) + right * LaneOffset(l.HW[idx]));
                else if (inside && dr != 0 && l.VW[idx] > 0)
                    output.Add(new Vec2(l.V[idx], centre.Y) + right * LaneOffset(l.VW[idx]));
                else
                    output.Add(centre + right * TrafficRules.LaneOffset);
            }
            return output;
        }

        /// <summary>A point in a street's kerb lane: `along` is the column (horizontal) or row (vertical); side -1 is
        /// the north or west kerb, +1 the south or east. Heading is the direction traffic on that side travels.</summary>
        public static bool KerbPoint(District d, StreetName s, int along, int side, out Vec2 point, out double heading, out Vec2 door)
        {
            double off = KerbOffset(s.Width);
            if (s.Horizontal)
            {
                var r = d.RectOf(along, along, s.Index, s.Index + s.Width - 1);
                double yc = r.Center.Y;
                point = new Vec2(r.Center.X, side < 0 ? yc + off : yc - off);
                heading = side < 0 ? Math.PI : 0;
                door = point + new Vec2(0, side < 0 ? 40 : -40);
            }
            else
            {
                var r = d.RectOf(s.Index, s.Index + s.Width - 1, along, along);
                double xc = r.Center.X;
                point = new Vec2(side < 0 ? xc - off : xc + off, r.Center.Y);
                heading = side < 0 ? -Math.PI / 2 : Math.PI / 2;
                door = point + new Vec2(side < 0 ? -40 : 40, 0);
            }
            return !d.Tile(point).IsSolid();
        }

        /// <summary>The tile just past the kerb lane (the footpath beside a kerb point).</summary>
        public static TileCoord KerbTile(District d, StreetName s, int along, int side) => s.Horizontal
            ? new TileCoord(along, side < 0 ? s.Index - 1 : s.Index + s.Width)
            : new TileCoord(side < 0 ? s.Index - 1 : s.Index + s.Width, along);
    }

    /// <summary>Round 5: parking along the kerbs of the city's two- and four-lane streets.</summary>
    public sealed class Kerbside
    {
        public readonly struct Slot
        {
            public readonly Vec2 Position;
            public readonly double Heading;
            /// <summary>This slot is one of the ones people park in (about half are).</summary>
            public readonly bool Used;

            public Slot(Vec2 position, double heading, bool used) { Position = position; Heading = heading; Used = used; }
        }

        /// <summary>Kerbside cars kept around the player at once (the big map recycles the far ones).</summary>
        public const int MaxCars = 20;
        public const double FillRadius = 1150, MinSpawnDistance = 650, RecycleDistance = 1700;
        /// <summary>A parked car shoved further than this off its slot is left as an ordinary street car.</summary>
        public const double MovedDistance = 40;

        public IReadOnlyList<Slot> Slots => slots;
        readonly Slot[] slots;
        readonly bool[] taken;
        /// <summary>(slot, vehicle index) of each kerbside car on the street now.</summary>
        internal readonly List<(int slot, int vehicle)> Active = new List<(int, int)>();
        internal int Cursor;
        internal double Clock;

        Kerbside(Slot[] slots, bool[] taken) { this.slots = slots; this.taken = taken; }

        public Kerbside Clone()
        {
            var c = new Kerbside(slots, (bool[])taken.Clone()) { Cursor = Cursor, Clock = Clock };
            c.Active.AddRange(Active);
            return c;
        }

        public int Count => Active.Count;
        public bool IsTaken(int slot) => taken[slot];
        internal void Take(int slot, bool on) => taken[slot] = on;

        static readonly Dictionary<District, Slot[]> cache = new Dictionary<District, Slot[]>();

        /// <summary>The kerb slots of a district (cached), clear of junctions, crosswalks, zones and the given spots.</summary>
        public static Kerbside For(District d, IReadOnlyList<Vec2> keepClear)
        {
            Slot[] s;
            lock (cache)
            {
                if (!cache.TryGetValue(d, out s)) cache[d] = s = Build(d, keepClear);
            }
            return new Kerbside(s, new bool[s.Length]);
        }

        static Slot[] Build(District d, IReadOnlyList<Vec2> keepClear)
        {
            var list = new List<Slot>();
            var zones = new List<Rect>();
            foreach (var z in d.Zones.Values) zones.Add(new Rect(z.Rect.MinX - 64, z.Rect.MinY - 64, z.Rect.Width + 128, z.Rect.Height + 128));
            bool Side(TileCoord c) => d.Tile(c) == TileKind.Sidewalk;
            foreach (var s in d.Streets)
            {
                if (s.Width != 2 && s.Width != 4) continue;
                if (s.Name == "Harborline Expressway") continue;
                for (int k = s.From + 1; k < s.To; k++)
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        bool ok = true;
                        for (int dk = -1; dk <= 1 && ok; dk++)
                        {
                            for (int w = 0; w < s.Width && ok; w++)
                            {
                                var t = s.Horizontal ? new TileCoord(k + dk, s.Index + w) : new TileCoord(s.Index + w, k + dk);
                                ok &= d.Tile(t) == TileKind.Road && StreetLanes.WidthAt(d, t, s.Horizontal) == s.Width;
                            }
                            // Both kerbs unbroken: no side street or junction within a tile.
                            ok &= Side(StreetLanes.KerbTile(d, s, k + dk, side)) && Side(StreetLanes.KerbTile(d, s, k + dk, -side));
                        }
                        if (!ok) continue;
                        if (!StreetLanes.KerbPoint(d, s, k, side, out var p, out double heading, out _)) continue;
                        bool clear = true;
                        foreach (var z in zones) if (z.Contains(p)) { clear = false; break; }
                        if (keepClear != null)
                            foreach (var q in keepClear) if ((q - p).Length < 260) { clear = false; break; }
                        if (!clear) continue;
                        // Stable "is this a spot people park in" from the tile, so the street looks the same each visit.
                        uint h = unchecked((uint)(k * 73856093) ^ (uint)(s.Index * 19349663) ^ (uint)((side + 2) * 83492791));
                        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                        list.Add(new Slot(p, heading, h % 100 < 50));
                    }
                }
            }
            return list.ToArray();
        }
    }

    /// <summary>A bus stop: where the bus pulls in (kerb lane), its heading there, and the door on the footpath side.</summary>
    public readonly struct BusStop
    {
        public readonly string Name;
        public readonly Vec2 Position;
        public readonly double Heading;
        public readonly Vec2 Door;
        public readonly TileCoord Tile;

        public BusStop(string name, Vec2 position, double heading, Vec2 door, TileCoord tile)
        {
            Name = name; Position = position; Heading = heading; Door = door; Tile = tile;
        }
    }

    public sealed class BusLine
    {
        public readonly string Name;
        public readonly IReadOnlyList<BusStop> Stops;
        public BusLine(string name, IReadOnlyList<BusStop> stops) { Name = name; Stops = stops; }
    }

    /// <summary>Round 5: Port Aurora's bus routes (route data the vehicles agent's bus model drives along).</summary>
    public static class BusLines
    {
        /// <summary>The Harbor Loop: east along Harbor Avenue and Brisa Boulevard, up Tidewater Drive past the beach,
        /// back west along Overlook Street and down Beacon Street. (street, column or row, kerb side).</summary>
        static readonly (string name, string street, int along, int side)[] HarborLoopStops =
        {
            ("Beacon & Harbor", "Harbor Avenue", 40, 1),
            ("Aurora Plaza", "Harbor Avenue", 54, 1),
            ("Brisa Strip", "Brisa Boulevard", 71, 1),
            ("Satellite Diner", "Brisa Boulevard", 86, 1),
            ("Sundial Beach", "Tidewater Drive", 30, 1),
            ("Paloma Hills", "Overlook Street", 86, -1),
            ("Ember Hill", "Overlook Street", 54, -1),
            ("Downtown", "Beacon Street", 30, -1),
        };

        static readonly Dictionary<District, BusLine> cache = new Dictionary<District, BusLine>();

        /// <summary>The Harbor Loop in a district that has its streets, or null.</summary>
        public static BusLine HarborLoop(District d)
        {
            lock (cache)
            {
                if (cache.TryGetValue(d, out var line)) return line;
                var stops = new List<BusStop>();
                foreach (var (name, street, along, side) in HarborLoopStops)
                {
                    StreetName? found = null;
                    foreach (var s in d.Streets)
                        if (s.Name == street && along >= s.From && along <= s.To) { found = s; break; }
                    if (!(found is StreetName st)) continue;
                    if (!StreetLanes.KerbPoint(d, st, along, side, out var p, out double heading, out var door)) continue;
                    stops.Add(new BusStop(name, p, heading, door, d.Coord(p)));
                }
                line = stops.Count >= 3 ? new BusLine("Harbor Loop", stops) : null;
                cache[d] = line;
                return line;
            }
        }
    }

    /// <summary>A bus's place on its line.</summary>
    public sealed class BusRun
    {
        public readonly BusLine Line;
        /// <summary>The stop it's heading for (or standing at).</summary>
        public int Next;
        public bool AtStop;
        public double Dwell;
        public int Served;

        public BusRun(BusLine line, int next) { Line = line; Next = next; }
        public BusRun Clone() => new BusRun(Line, Next) { AtStop = AtStop, Dwell = Dwell, Served = Served };
        public BusStop Stop => Line.Stops[Next];
    }

    /// <summary>Round 5 street life on top of the Swift-era city: signals, kerbside parking, buses, red lights.</summary>
    public sealed class StreetLife
    {
        public TrafficSignals Signals;
        public Kerbside Parking;
        public BusLine Line;
        /// <summary>Counters (the smoke test and the trophies read them).</summary>
        public int RedLightsRun, BusStops, Boarded, Alighted, HeldAtRed;
        internal int PlayerJunction = -1;
        /// <summary>Vehicle index → traffic car index this step (-1 = not traffic).</summary>
        internal int[] TrafficOf = new int[64];
        /// <summary>The parking garages (Hideout zones).</summary>
        public List<Rect> Garages = new List<Rect>();

        public StreetLife Clone() => new StreetLife
        {
            Signals = Signals?.Clone(), Parking = Parking?.Clone(), Line = Line, RedLightsRun = RedLightsRun, BusStops = BusStops,
            Boarded = Boarded, Alighted = Alighted, HeldAtRed = HeldAtRed, PlayerJunction = PlayerJunction,
            TrafficOf = (int[])TrafficOf.Clone(), Garages = new List<Rect>(Garages),
        };

        public const double DwellSeconds = 8;
        /// <summary>Heat for running a red in front of Harbor Patrol.</summary>
        public const double RedLightHeat = 6;
        public const double RedLightMinSpeed = 80;
    }

    public sealed partial class City
    {
        /// <summary>Round 5 street life (null = the Swift-era city, which the determinism tests use).</summary>
        public StreetLife Life;

        /// <summary>
        /// Turns on Round 5 street life: signals shared with the visuals, crosswalks, the walkers' own paces, kerbside
        /// parking around the player, `buses` buses on the Harbor Loop, and Harbor Patrol's tactics. Call once after
        /// building the city.
        /// </summary>
        public void EnableStreetLife(int buses = 2, bool parking = true)
        {
            if (Life != null) return;
            Life = new StreetLife { Signals = TrafficSignals.For(District), Line = BusLines.HarborLoop(District) };
            foreach (var z in District.Zones.Values) if (z.Kind == ZoneKind.Hideout) Life.Garages.Add(z.Rect);
            Crowd.EnableStreetLife(Life.Signals, (ulong)Vehicles.Count * 31 + 5);
            Pursuit.Tactics = true;
            var clear = new List<Vec2>();
            if (Life.Line != null) foreach (var s in Life.Line.Stops) clear.Add(s.Position);
            if (parking)
            {
                Life.Parking = Kerbside.For(District, clear);
                FillKerbside(true);
            }
            if (Life.Line != null)
                for (int b = 0; b < buses; b++)
                {
                    int stop = (b * Life.Line.Stops.Count / Math.Max(1, buses) + 1) % Life.Line.Stops.Count;
                    var at = Life.Line.Stops[(stop + Life.Line.Stops.Count - 1) % Life.Line.Stops.Count];
                    int id = Vehicles.Count;
                    Vehicles.Add(new CityVehicle(nextVehicleID++, VehicleID.Bus, VehicleID.Bus.Spec(), new VehicleState(at.Position, at.Heading), false));
                    Traffic.Add(new TrafficCar(id) { Bus = new BusRun(Life.Line, stop) });
                }
            // Existing traffic re-plans on the new lanes.
            foreach (var t in Traffic) if (t.Bus == null) { t.Path = new List<Vec2>(); t.Index = 0; }
        }

        /// <summary>Round 5: inside a parking garage (a Hideout zone).</summary>
        public bool InGarage(Vec2 p)
        {
            var g = Life?.Garages;
            if (g == null) return false;
            for (int i = 0; i < g.Count; i++) if (g[i].Contains(p)) return true;
            return false;
        }

        /// <summary>Round 5: somewhere patrols struggle to see into (a garage or an alley).</summary>
        public bool IsHidingSpot(Vec2 p) => InGarage(p) || District.Tile(p) == TileKind.Alley;

        /// <summary>The buses on the street now (vehicle indices).</summary>
        public int BusCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Traffic.Count; i++) if (Traffic[i].Bus != null) n++;
                return n;
            }
        }

        /// <summary>Per step, after the traffic: the signal clock, red lights, kerbside parking.</summary>
        internal void StepStreetLife(double dt, List<CityEvent> events)
        {
            if (Life == null) return;
            Life.Signals?.Step(dt);
            CheckRedLight(events);
            if (Life.Parking != null)
            {
                Life.Parking.Clock -= dt;
                if (Life.Parking.Clock <= 0)
                {
                    Life.Parking.Clock = 0.5;
                    FillKerbside(false);
                }
            }
        }

        void CheckRedLight(List<CityEvent> events)
        {
            var signals = Life.Signals;
            if (signals == null) return;
            var car = CurrentVehicle;
            int j = car != null ? signals.JunctionAt(car.State.Position) : -1;
            if (j >= 0 && j != Life.PlayerJunction && car.State.Speed > StreetLife.RedLightMinSpeed)
            {
                var v = car.State.Velocity;
                var axis = TrafficSignals.AxisOf(Math.Atan2(v.Y, v.X));
                if (signals.Light(axis) == SignalLight.Red && signals.RedFor(axis) > 0.5)
                {
                    Life.RedLightsRun++;
                    bool seen = false;
                    for (int i = 0; i < Pursuit.Patrols.Count && !seen; i++)
                        seen = PatrolBrain.CanSee(Pursuit.Patrols[i].Car, car.State.Position, District);
                    if (seen) Pursuit.Add(HeatEvent.MissionEvent(StreetLife.RedLightHeat));
                    events.Add(CityEvent.RanRedLight(j, seen));
                }
            }
            Life.PlayerJunction = j;
        }

        // MARK: Kerbside parking

        void FillKerbside(bool initial)
        {
            var k = Life.Parking;
            var me = PlayerPosition;
            // Cars that left their slot (taken, shoved, wrecked) become ordinary street cars.
            for (int i = k.Active.Count - 1; i >= 0; i--)
            {
                var (slot, vi) = k.Active[i];
                var v = vi < Vehicles.Count ? Vehicles[vi] : null;
                bool gone = v == null || v.Retired || v.Owned || v.IsWrecked || CurrentVehicleIndex == vi
                            || (v.State.Position - k.Slots[slot].Position).Length > Kerbside.MovedDistance;
                if (!gone) continue;
                k.Take(slot, false);
                k.Active.RemoveAt(i);
            }
            int budget = initial ? k.Slots.Count : 96;
            double minD = initial ? 140 : Kerbside.MinSpawnDistance;
            int placed = 0;
            for (int n = 0; n < budget && k.Slots.Count > 0; n++)
            {
                int s = k.Cursor;
                k.Cursor = (k.Cursor + 1) % k.Slots.Count;
                var slot = k.Slots[s];
                if (!slot.Used || k.IsTaken(s)) continue;
                double d = (slot.Position - me).Length;
                if (d < minD || d > Kerbside.FillRadius) continue;
                if (!ClearOfVehicles(slot.Position, 44)) continue;
                int vi = -1;
                if (k.Active.Count >= Kerbside.MaxCars)
                {
                    // Recycle the farthest kerbside car that's well out of the way.
                    int far = -1;
                    double farD = Kerbside.RecycleDistance;
                    for (int i = 0; i < k.Active.Count; i++)
                    {
                        double fd = (Vehicles[k.Active[i].vehicle].State.Position - me).Length;
                        if (fd > farD) { farD = fd; far = i; }
                    }
                    if (far < 0) break;
                    vi = k.Active[far].vehicle;
                    k.Take(k.Active[far].slot, false);
                    k.Active.RemoveAt(far);
                    Vehicles[vi].State = new VehicleState(slot.Position, slot.Heading);
                }
                else
                {
                    var model = TrafficRules.Models[(s * 7 + 3) % TrafficRules.Models.Length];
                    model = Round9Fleet.Street(model, slot.Position, (uint)(s * 7919 + nextVehicleID));   // round 9: rare exotics in rich areas
                    vi = Vehicles.Count;
                    Vehicles.Add(new CityVehicle(nextVehicleID++, model, model.Spec(), new VehicleState(slot.Position, slot.Heading), false));
                }
                k.Take(s, true);
                k.Active.Add((s, vi));
                placed++;
                if (!initial && placed >= 2) break;
                if (initial && k.Active.Count >= Kerbside.MaxCars) break;
            }
        }

        bool ClearOfVehicles(Vec2 p, double r)
        {
            for (int i = 0; i < Vehicles.Count; i++)
            {
                var v = Vehicles[i];
                if (v.Retired) continue;
                if ((v.State.Position - p).Length < r + v.Spec.Radius) return false;
            }
            if ((PlayerPosition - p).Length < r + 20) return false;
            return true;
        }

        /// <summary>The kerbside car parked at a vehicle index (true) or not.</summary>
        public bool IsKerbside(int vehicle)
        {
            var k = Life?.Parking;
            if (k == null) return false;
            for (int i = 0; i < k.Active.Count; i++) if (k.Active[i].vehicle == vehicle) return true;
            return false;
        }

        // MARK: Buses

        /// <summary>Next leg for a bus (or its stop).</summary>
        void PlanBus(TrafficCar car, CityVehicle v)
        {
            var run = car.Bus;
            if (run.AtStop)
            {
                if (run.Dwell > 0) return;
                run.AtStop = false;
                run.Next = (run.Next + 1) % run.Line.Stops.Count;
            }
            var stop = run.Stop;
            car.Index = 0;
            var route = District.DrivingRoute(District.Coord(v.State.Position), stop.Tile);
            if (route == null || route.Count == 0)
            {
                car.Path = new List<Vec2> { stop.Position };
                return;
            }
            var path = StreetLanes.Lane(District, route);
            // Pull in to the kerb at the stop (the last lane point is replaced by the stop itself).
            if (path.Count > 1) path[path.Count - 1] = stop.Position;
            else path.Add(stop.Position);
            TrimBehind(path, v.State);
            car.Path = path;
        }

        /// <summary>Drops the first lane points that are beside or behind the car (it would circle them otherwise).</summary>
        internal static void TrimBehind(List<Vec2> path, VehicleState car)
        {
            var fwd = Vec2.Unit(car.Heading);
            int drop = 0;
            while (drop < path.Count - 1 && (path[drop] - car.Position).Length < 220 && (path[drop] - car.Position).Dot(fwd) < 90) drop++;
            if (drop > 0) path.RemoveRange(0, drop);
        }

        /// <summary>A bus reached its stop: people get off and on.</summary>
        void BusArrived(TrafficCar car)
        {
            var run = car.Bus;
            run.AtStop = true;
            run.Dwell = StreetLife.DwellSeconds;
            run.Served++;
            var stop = run.Stop;
            int off = Crowd.Alight(stop.Door, PlayerPosition, 1 + (run.Served % 2));
            int on = Crowd.Board(stop.Door, 280, 2);
            Life.BusStops++;
            Life.Alighted += off;
            Life.Boarded += on;
            busEvents.Add(CityEvent.BusStopped(run.Next, off + on));
        }

        readonly List<CityEvent> busEvents = new List<CityEvent>(2);

        /// <summary>Puts an everyday driver at `at` following `path` (lane points); returns its vehicle index. For the
        /// smoke test and debugging.</summary>
        public int ScriptTraffic(VehicleID model, Vec2 at, double heading, IReadOnlyList<Vec2> path)
        {
            int id = Vehicles.Count;
            Vehicles.Add(new CityVehicle(nextVehicleID++, model, model.Spec(), new VehicleState(at, heading), false));
            var car = new TrafficCar(id) { Path = new List<Vec2>(path) };
            var fwd = Vec2.Unit(heading);
            while (car.Index < car.Path.Count - 1 && (car.Path[car.Index] - at).Dot(fwd) < 0) car.Index++;
            Traffic.Add(car);
            return id;
        }

        /// <summary>The traffic car driving vehicle `vehicle`, or null.</summary>
        public TrafficCar TrafficFor(int vehicle)
        {
            for (int i = 0; i < Traffic.Count; i++) if (Traffic[i].Vehicle == vehicle) return Traffic[i];
            return null;
        }

        /// <summary>A bus `before` points short of stop `stop`, heading for it (smoke test). Returns its vehicle index.</summary>
        public int ScriptBus(int stop, double before = 320)
        {
            if (Life?.Line == null) return -1;
            var s = Life.Line.Stops[stop % Life.Line.Stops.Count];
            var back = Vec2.Unit(s.Heading) * -before;
            var right = new Vec2(Math.Sin(s.Heading), -Math.Cos(s.Heading));
            var at = s.Position + back + right * -(StreetLanes.KerbOffset(2) - StreetLanes.Lane2);
            int id = Vehicles.Count;
            Vehicles.Add(new CityVehicle(nextVehicleID++, VehicleID.Bus, VehicleID.Bus.Spec(), new VehicleState(at, s.Heading), false));
            Traffic.Add(new TrafficCar(id) { Bus = new BusRun(Life.Line, stop % Life.Line.Stops.Count) });
            return id;
        }
    }
}
