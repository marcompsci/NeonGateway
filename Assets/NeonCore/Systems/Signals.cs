using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a signal head shows.</summary>
    public enum SignalLight { Green, Yellow, Red }

    /// <summary>Which way the traffic a signal controls is travelling.</summary>
    public enum SignalAxis { NorthSouth, EastWest }

    /// <summary>A signalised crossing: the box of road tiles where a main street meets another.</summary>
    public readonly struct Junction
    {
        public readonly int Col0, Col1, Row0, Row1;
        /// <summary>World rectangle of the box.</summary>
        public readonly Rect Box;
        public readonly string Name;

        public Junction(int col0, int col1, int row0, int row1, Rect box, string name)
        {
            Col0 = col0; Col1 = col1; Row0 = row0; Row1 = row1; Box = box; Name = name;
        }

        public bool Covers(TileCoord c) => c.Col >= Col0 && c.Col <= Col1 && c.Row >= Row0 && c.Row <= Row1;
    }

    /// <summary>A crosswalk on one approach of a junction: two kerb corners and the line people walk along.</summary>
    public readonly struct Crosswalk
    {
        public readonly int Junction;
        /// <summary>Walkers go while this axis has green (they walk alongside that traffic).</summary>
        public readonly SignalAxis WalkWith;
        /// <summary>The footpath tiles at each end.</summary>
        public readonly TileCoord A, B;
        /// <summary>Where people wait at each end (the kerb edge, on the footpath).</summary>
        public readonly Vec2 KerbA, KerbB;

        public Crosswalk(int junction, SignalAxis walkWith, TileCoord a, TileCoord b, Vec2 kerbA, Vec2 kerbB)
        {
            Junction = junction; WalkWith = walkWith; A = a; B = b; KerbA = kerbA; KerbB = kerbB;
        }

        /// <summary>Unit vector along the crossing, from A to B.</summary>
        public Vec2 Along
        {
            get
            {
                var d = KerbB - KerbA;
                double l = d.Length;
                return l > 0.001 ? d * (1 / l) : new Vec2(1, 0);
            }
        }
    }

    /// <summary>
    /// Round 5: the traffic signals as part of the simulation. Every crossing of a main street (the same ones the
    /// city's mast-arm signals stand at, see CityStreets) shares one phase clock: north-south green, yellow, all red,
    /// then east-west green, yellow, all red (40 s round). Traffic stops for red and yellow and queues behind; people
    /// wait at the kerb for the walk phase; the visuals read <see cref="Light"/>. Immutable layout, mutable clock.
    /// </summary>
    public sealed class TrafficSignals
    {
        public const double GreenSeconds = 16, YellowSeconds = 3, AllRedSeconds = 1;
        public const double Cycle = 2 * (GreenSeconds + YellowSeconds + AllRedSeconds);
        /// <summary>People only start crossing in the first seconds of their green.</summary>
        public const double WalkStartSeconds = 5;
        /// <summary>Cars stop with their centre at least this far before the junction box (past the crosswalk).</summary>
        public const double StopLine = 72;
        /// <summary>Crosswalk line: this far out from the box edge.</summary>
        public const double CrosswalkInset = 24;
        /// <summary>How far ahead (tiles) a driver looks for a light.</summary>
        public const int LookTiles = 3;

        /// <summary>The streets with mast-arm signals (kept the same as CityStreets.Major).</summary>
        public static readonly HashSet<string> MajorStreets = new HashSet<string>
        {
            "Harbor Avenue", "Brisa Boulevard", "Tide Road", "Overlook Street", "Ridge Road", "Zenith Avenue", "Ocaso Avenue",
            "Beacon Street", "Neon Row", "Tidewater Drive", "Harborline Expressway", "Signal Street",
        };

        public readonly District District;
        public double Clock;
        readonly Junction[] junctions;
        readonly Crosswalk[] crosswalks;
        readonly int[] junctionOf;
        /// <summary>Per tile: up to two crosswalks that start or end on it (-1 = none).</summary>
        readonly int[] walkA, walkB;

        public IReadOnlyList<Junction> Junctions => junctions;
        public IReadOnlyList<Crosswalk> Crosswalks => crosswalks;

        TrafficSignals(District d, Junction[] j, Crosswalk[] c, int[] of, int[] wa, int[] wb)
        {
            District = d; junctions = j; crosswalks = c; junctionOf = of; walkA = wa; walkB = wb;
        }

        public TrafficSignals Clone() => new TrafficSignals(District, junctions, crosswalks, junctionOf, walkA, walkB) { Clock = Clock };

        static readonly Dictionary<District, TrafficSignals> built = new Dictionary<District, TrafficSignals>();

        /// <summary>The signal layout of a district (cached; a fresh clock each call).</summary>
        public static TrafficSignals For(District d)
        {
            TrafficSignals t;
            lock (built)
            {
                if (!built.TryGetValue(d, out t)) built[d] = t = Build(d);
            }
            return t.Clone();
        }

        static TrafficSignals Build(District d)
        {
            bool Road(int c, int r) => d.Tile(new TileCoord(c, r)).IsRoad();
            bool Foot(int c, int r)
            {
                var k = d.Tile(new TileCoord(c, r));
                return k == TileKind.Sidewalk || k == TileKind.Plaza;
            }
            var js = new List<Junction>();
            foreach (var h in d.Streets)
            {
                if (!h.Horizontal) continue;
                foreach (var v in d.Streets)
                {
                    if (v.Horizontal) continue;
                    if (v.Index < h.From || v.Index > h.To || h.Index < v.From - 1 || h.Index > v.To + 1) continue;
                    int ri0 = h.Index, ri1 = h.Index + h.Width - 1, ci0 = v.Index, ci1 = v.Index + v.Width - 1;
                    bool expressway = h.Name == "Harborline Expressway";
                    if (expressway) { ri0 = 44; ri1 = 48; }
                    if (!Road(ci0, ri0) || !Road(ci1, ri1)) continue;
                    if (expressway && ci0 != 58 && ci0 != 82) continue;
                    if (!(MajorStreets.Contains(h.Name) || MajorStreets.Contains(v.Name))) continue;
                    js.Add(new Junction(ci0, ci1, ri0, ri1, d.RectOf(ci0, ci1, ri0, ri1), $"{h.Name} & {v.Name}"));
                }
            }
            var of = new int[d.Cols * d.Rows];
            for (int i = 0; i < of.Length; i++) of[i] = -1;
            for (int j = 0; j < js.Count; j++)
                for (int r = js[j].Row0; r <= js[j].Row1; r++)
                    for (int c = js[j].Col0; c <= js[j].Col1; c++)
                        if (c >= 0 && c < d.Cols && r >= 0 && r < d.Rows) of[r * d.Cols + c] = j;

            var cw = new List<Crosswalk>();
            double t = d.TileSize;
            for (int j = 0; j < js.Count; j++)
            {
                var jn = js[j];
                var box = jn.Box;
                // North and south approaches: people walk east-west across the north-south street.
                foreach (int side in new[] { -1, 1 })
                {
                    int r = side < 0 ? jn.Row0 - 1 : jn.Row1 + 1;
                    bool roads = true;
                    for (int c = jn.Col0; c <= jn.Col1; c++) roads &= Road(c, r) && of[Index(d, c, r)] < 0;
                    if (!roads || !Foot(jn.Col0 - 1, r) || !Foot(jn.Col1 + 1, r)) continue;
                    double y = side < 0 ? box.MaxY + CrosswalkInset : box.MinY - CrosswalkInset;
                    var a = new Vec2(box.MinX - 10, y);
                    var b = new Vec2(box.MaxX + 10, y);
                    cw.Add(new Crosswalk(j, SignalAxis.EastWest, new TileCoord(jn.Col0 - 1, r), new TileCoord(jn.Col1 + 1, r), a, b));
                }
                // West and east approaches: people walk north-south across the east-west street.
                foreach (int side in new[] { -1, 1 })
                {
                    int c = side < 0 ? jn.Col0 - 1 : jn.Col1 + 1;
                    bool roads = true;
                    for (int r = jn.Row0; r <= jn.Row1; r++) roads &= Road(c, r) && of[Index(d, c, r)] < 0;
                    if (!roads || !Foot(c, jn.Row0 - 1) || !Foot(c, jn.Row1 + 1)) continue;
                    double x = side < 0 ? box.MinX - CrosswalkInset : box.MaxX + CrosswalkInset;
                    var a = new Vec2(x, box.MaxY + 10);
                    var b = new Vec2(x, box.MinY - 10);
                    cw.Add(new Crosswalk(j, SignalAxis.NorthSouth, new TileCoord(c, jn.Row0 - 1), new TileCoord(c, jn.Row1 + 1), a, b));
                }
            }
            var wa = new int[d.Cols * d.Rows];
            var wb = new int[d.Cols * d.Rows];
            for (int i = 0; i < wa.Length; i++) wa[i] = wb[i] = -1;
            void Note(TileCoord tc, int k)
            {
                int i = Index(d, tc.Col, tc.Row);
                if (i < 0) return;
                if (wa[i] < 0) wa[i] = k; else if (wb[i] < 0) wb[i] = k;
            }
            for (int k = 0; k < cw.Count; k++) { Note(cw[k].A, k); Note(cw[k].B, k); }
            _ = t;
            return new TrafficSignals(d, js.ToArray(), cw.ToArray(), of, wa, wb);
        }

        static int Index(District d, int c, int r) => c < 0 || c >= d.Cols || r < 0 || r >= d.Rows ? -1 : r * d.Cols + c;

        public void Step(double dt) => Clock = (Clock + dt) % Cycle;

        /// <summary>Time into the axis's own cycle (0 = its green just came on).</summary>
        double AxisTime(SignalAxis a)
        {
            double t = ((Clock % Cycle) + Cycle) % Cycle;
            return a == SignalAxis.NorthSouth ? t : (t + Cycle / 2) % Cycle;
        }

        public SignalLight Light(SignalAxis a)
        {
            double t = AxisTime(a);
            if (t < GreenSeconds) return SignalLight.Green;
            if (t < GreenSeconds + YellowSeconds) return SignalLight.Yellow;
            return SignalLight.Red;
        }

        /// <summary>Seconds the axis has been red (0 when it isn't).</summary>
        public double RedFor(SignalAxis a)
        {
            double t = AxisTime(a);
            return t >= GreenSeconds + YellowSeconds ? t - GreenSeconds - YellowSeconds : 0;
        }

        /// <summary>People may step off the kerb on this crosswalk now (the early part of their green).</summary>
        public bool WalkOn(in Crosswalk c) => AxisTime(c.WalkWith) < WalkStartSeconds;

        /// <summary>Seconds until the walk phase for this crosswalk next begins (0 while it's on).</summary>
        public double UntilWalk(in Crosswalk c)
        {
            double t = AxisTime(c.WalkWith);
            return t < WalkStartSeconds ? 0 : Cycle - t;
        }

        public int JunctionAt(TileCoord c)
        {
            int i = Index(District, c.Col, c.Row);
            return i < 0 ? -1 : junctionOf[i];
        }

        public int JunctionAt(Vec2 p) => JunctionAt(District.Coord(p));

        /// <summary>The crosswalks that start or end on a footpath tile (-1 when none).</summary>
        public void CrosswalksAt(TileCoord c, out int first, out int second)
        {
            int i = Index(District, c.Col, c.Row);
            first = i < 0 ? -1 : walkA[i];
            second = i < 0 ? -1 : walkB[i];
        }

        public static SignalAxis AxisOf(double heading) =>
            Math.Abs(Math.Cos(heading)) >= Math.Abs(Math.Sin(heading)) ? SignalAxis.EastWest : SignalAxis.NorthSouth;

        /// <summary>The junction a car is driving toward (within `LookTiles`) and the distance from its centre to the
        /// box edge, or -1 when there's none ahead (or it's already inside one).</summary>
        public int Ahead(Vec2 pos, double heading, out double gap, out SignalAxis axis)
        {
            gap = 0;
            axis = AxisOf(heading);
            var here = District.Coord(pos);
            if (JunctionAt(here) >= 0) return -1;
            int dc = 0, dr = 0;
            if (axis == SignalAxis.EastWest) dc = Math.Cos(heading) >= 0 ? 1 : -1;
            else dr = Math.Sin(heading) >= 0 ? -1 : 1;   // rows count down the map (north = smaller row)
            for (int k = 1; k <= LookTiles; k++)
            {
                int j = JunctionAt(new TileCoord(here.Col + dc * k, here.Row + dr * k));
                if (j < 0) continue;
                var box = junctions[j].Box;
                if (dc > 0) gap = box.MinX - pos.X;
                else if (dc < 0) gap = pos.X - box.MaxX;
                else if (dr < 0) gap = box.MinY - pos.Y;
                else gap = pos.Y - box.MaxY;
                return j;
            }
            return -1;
        }

        /// <summary>
        /// Whether a driver should hold for the light: red, or yellow with room to stop. A car already past the stop
        /// line (or in the box) carries on. `brake` is the car's braking (points/s²).
        /// </summary>
        public bool MustStop(Vec2 pos, double heading, double speed, double brake, out int junction)
        {
            junction = Ahead(pos, heading, out double gap, out var axis);
            if (junction < 0) return false;
            var light = Light(axis);
            if (light == SignalLight.Green) return false;
            if (gap < StopLine) return false;
            double stopping = speed > 0 ? speed * speed / (2 * Math.Max(100, brake) * 0.7) : 0;
            if (light == SignalLight.Yellow && gap < StopLine + stopping + 10) return false;
            return gap < StopLine + stopping + 30;
        }
    }
}
