using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum StateRoadKind : byte
    {
        /// <summary>A divided interstate: about 3 tiles of highway.</summary>
        Interstate,
        /// <summary>A two-lane-each-way highway: 2-3 tiles of highway.</summary>
        Highway,
        /// <summary>A two-lane road (town avenues, country and mountain roads, drives): road tiles.</summary>
        Road,
    }

    /// <summary>One named road of the state network (a polyline in geo km).</summary>
    public sealed class StateRoad
    {
        public readonly int Index;
        public readonly string Name;
        public readonly StateRoadKind Kind;
        public readonly GeoLine Line;
        /// <summary>Half width (km) of the paved band rasterised into tiles.</summary>
        public readonly double HalfWidth;
        /// <summary>True for the Dawnline Bridge, whose deck the city backdrop already draws (its profile is fixed).</summary>
        public readonly bool Dawnline;
        /// <summary>Stretches over water (km along, start/end), filled in when the network is built.</summary>
        public readonly List<(double s0, double s1, double h0, double h1)> Spans = new List<(double, double, double, double)>();

        public StateRoad(int index, string name, StateRoadKind kind, GeoLine line, double halfWidth, bool dawnline = false)
        {
            Index = index; Name = name; Kind = kind; Line = line; HalfWidth = halfWidth; Dawnline = dawnline;
        }

        public bool IsHighway => Kind != StateRoadKind.Road;

        /// <summary>Deck height (m) at `s` km along if it is on a bridge span, else NaN.</summary>
        public double DeckAt(double s)
        {
            if (Dawnline)
            {
                double len = Line.Length, f = s / len;
                if (f < 0.08) return Geo.Lerp(30, 62, f / 0.08);
                if (f > 0.92) return Geo.Lerp(62, 30, (f - 0.92) / 0.08);
                return 62 + 6 * Math.Sin(f * Math.PI);
            }
            for (int i = 0; i < Spans.Count; i++)
            {
                var sp = Spans[i];
                if (s < sp.s0 - 0.03 || s > sp.s1 + 0.03) continue;
                double t = Geo.Clamp01((s - sp.s0) / Math.Max(1e-6, sp.s1 - sp.s0));
                double rise = Math.Min(28, 6 + (sp.s1 - sp.s0) * 18);   // long bridges stand taller in the middle
                return Geo.Lerp(sp.h0, sp.h1, t) + rise * Math.Sin(t * Math.PI);
            }
            return double.NaN;
        }
    }

    /// <summary>A node of the routing graph (a junction or a road end).</summary>
    public sealed class StateNode
    {
        public readonly int Id;
        public readonly double X, Y;
        public readonly List<int> Edges = new List<int>();
        public StateNode(int id, double x, double y) { Id = id; X = x; Y = y; }
    }

    /// <summary>A piece of a road between two nodes.</summary>
    public sealed class StateEdge
    {
        public readonly int Id, A, B, Road;
        public readonly double S0, S1;
        public readonly double Cost;
        public StateEdge(int id, int a, int b, int road, double s0, double s1, double cost) { Id = id; A = a; B = b; Road = road; S0 = s0; S1 = s1; Cost = cost; }
        public double Length => S1 - S0;
    }

    /// <summary>
    /// Round 9: the Solara State road network: interstates, highways, the coast road, mountain passes, town avenues
    /// and the valley's farm grid, as polylines; the routing graph made from them (split at every crossing and
    /// T-junction) and an A* router for the GPS; a spatial index for rasterising them into tiles; bridge spans.
    /// Built once (lazily), deterministic.
    /// </summary>
    public sealed class SolaraRoads
    {
        static readonly Lazy<SolaraRoads> instance = new Lazy<SolaraRoads>(() => new SolaraRoads());
        public static SolaraRoads Net => instance.Value;

        public readonly List<StateRoad> Roads = new List<StateRoad>();
        public readonly List<StateNode> Nodes = new List<StateNode>();
        public readonly List<StateEdge> Edges = new List<StateEdge>();

        public const double InterstateHalf = 0.016, HighwayHalf = 0.011, RoadHalf = 0.0071;

        // Spatial index: 0.5 km cells → (road, segment) pairs.
        const double Cell = 0.5;
        readonly Dictionary<long, List<(int road, int seg)>> grid = new Dictionary<long, List<(int, int)>>();

        SolaraRoads()
        {
            Define();
            foreach (var t in SolaraTowns.All) AddTownAvenues(t);
            AddValleyGrid();
            ConnectTowns();
            foreach (var r in Roads) Index(r);
            BuildGraph();
            foreach (var r in Roads) FindSpans(r);
        }

        StateRoad Add(string name, StateRoadKind kind, params double[] xy) => AddW(name, kind, -1, xy);

        StateRoad AddW(string name, StateRoadKind kind, double halfWidth, double[] xy)
        {
            double hw = halfWidth > 0 ? halfWidth : kind == StateRoadKind.Interstate ? InterstateHalf : kind == StateRoadKind.Highway ? HighwayHalf : RoadHalf;
            var r = new StateRoad(Roads.Count, name, kind, new GeoLine(name, xy), hw, name == "Dawnline Bridge");
            Roads.Add(r);
            return r;
        }

        void Define()
        {
            const StateRoadKind I = StateRoadKind.Interstate, H = StateRoadKind.Highway, R = StateRoadKind.Road;
            // Out of Port Aurora: east over the bay from Signal Street, south down the peninsula from Zenith Avenue and
            // Kettle Street, north over the strait from Sundial Beach's south end.
            Add("Tidegate Bridge", H, 0.0, -0.19, 0.45, -0.19, 1.2, -0.19, 2.45, -0.19);
            Add("Bayline Freeway", I, -0.59, -0.635, -0.59, -0.95, -0.2, -1.4, 0.25, -1.75, 0.35, -2.3, 0.4, -3.2, 0.95, -3.95, 1.6, -4.5, 2.2, -5.35, 2.8, -5.75, 3.3, -6.0);
            Add("Ridge Freeway", H, -0.59, -0.95, -0.8, -1.5, -0.85, -2.2, -0.6, -3.0, 0.0, -3.9, 0.6, -4.6, 1.5, -5.3, 2.2, -5.35);
            Add("Kettle Road", R, -0.03, -0.635, 0.05, -0.9, 0.25, -1.25, 0.25, -1.75);
            AddW("Gull Head Road", R, 0.011, new[] { -1.05, -0.03, -1.06, 0.06, -1.18, 0.2, -1.31, 0.33 });
            Add("Dawnline Bridge", H, -1.31, 0.33, -1.72, 2.05);
            AddCoastHighways();
            Add("Headlands Freeway", I, -1.72, 2.05, -1.4, 2.55, -1.05, 3.3, -0.95, 4.3, -1.3, 4.9, -2.45, 5.55, -3.2, 7.4, -4.0, 9.4, -5.1, 11.4, -5.9, 12.8, -6.3, 14.0);
            Add("Vinara Road", H, -0.95, 4.3, 0.0, 4.9, 0.6, 6.4, 1.2, 8.0, 2.4, 9.1);
            Add("Eastshore Freeway", I, 4.3, 5.6, 4.0, 4.3, 3.75, 3.4, 3.2, 2.8, 2.5, 2.0, 2.45, 0.9, 2.45, -0.19, 2.55, -1.2, 2.85, -2.3, 3.15, -3.3, 3.6, -4.4, 3.55, -5.4, 3.3, -6.0);
            Add("Corvo Freeway", H, 2.45, -0.19, 3.4, 0.1, 4.4, 0.6, 4.65, -1.0, 4.8, -2.2, 5.6, -2.0, 6.7, -1.2);
            Add("Delta Highway", H, 3.2, 2.8, 4.2, 2.4, 5.3, 1.1);
            Add("Poplar Tube", R, 2.52, -0.85, 2.1, -0.98, 1.9, -1.1);
            Add("Lumen Pass", R, 2.7, -6.05, 3.0, -6.0, 3.3, -6.0);
            Add("Talon Road", R, -1.05, 3.3, -1.7, 3.25, -2.2, 3.2);
            Add("Corvo Summit Road", R, 4.4, 0.6, 4.1, 0.0, 3.97, -0.48);
            // The valley and the north.
            Add("Valley Interstate", I, -0.45, 17.5, -0.5, 14.0, 0.8, 12.0, 2.4, 9.1, 3.5, 6.8, 4.3, 5.6, 4.9, 3.0, 5.3, 1.1, 5.95, -1.0, 6.85, -3.0,
                7.75, -5.0, 8.35, -7.5, 8.75, -9.6, 9.2, -11.4, 9.8, -12.4, 10.8, -13.0, 12.0, -13.6, 12.9, -14.3);
            Add("Orchard Highway", H, 4.3, 5.6, 5.3, 1.1, 6.7, -1.2, 7.75, -2.7, 8.6, -3.8, 9.28, -4.6, 9.6, -6.4, 9.8, -9.4, 9.2, -11.4);
            Add("Hesper Road", R, -0.5, 14.0, 0.7, 14.2, 1.2, 14.9, 1.05, 15.6, 1.3, 16.2, 2.0, 16.45);
            Add("Titan Road", R, -6.3, 14.0, -5.0, 14.6, -3.2, 15.2, -1.6, 14.9, -0.5, 14.0);
            // The Grizzly Mountains.
            Add("Grizzly Pass Highway", I, 4.3, 5.6, 5.3, 5.9, 6.2, 6.0, 6.85, 5.95, 7.3, 6.15, 7.7, 6.2, 8.3, 5.6, 8.42, 5.35);
            Add("Mirrormere Loop", R, 7.3, 6.15, 7.12, 5.2, 7.4, 4.3, 7.9, 4.25, 8.3, 4.8, 8.3, 5.6);
            Add("Silverpine Highway", H, 8.3, 4.8, 9.0, 4.0, 9.9, 2.6, 11.2, 0.9, 12.3, -0.6, 13.5, -1.6, 14.5, -2.6, 15.0, -3.4, 14.9, -6.0, 14.6, -8.5, 14.8, -11.0);
            Add("Granite Pass Road", H, 7.75, -2.7, 8.8, -1.7, 9.4, -1.2, 10.3, -0.85, 11.0, -1.0, 11.7, -0.7, 12.3, -0.6);
            Add("Titan Grove Road", R, 9.28, -4.6, 10.25, -4.3, 11.2, -4.0, 11.9, -4.2, 12.5, -4.6);
            // The south.
            Add("Mission Pass", H, 5.75, -10.35, 6.4, -10.1, 7.6, -9.8, 8.75, -9.6);
            Add("Windgate Road", H, 9.8, -9.4, 10.6, -9.8, 11.4, -10.1, 12.8, -10.5, 14.8, -11.0);
            Add("Citrine Freeway", I, 12.9, -14.3, 13.4, -15.0, 14.0, -15.9, 14.6, -17.0, 15.2, -18.4);
            Add("Starline Sign Road", R, 12.9, -14.3, 12.6, -14.0, 12.3, -13.85);
            Add("Velvet Drive", R, 11.2, -14.25, 11.6, -13.95, 12.3, -13.85);
            // The desert.
            Add("Sunbelt Interstate", I, 12.9, -14.3, 13.6, -14.2, 14.3, -14.05, 15.3, -14.25, 16.3, -14.9, 17.5, -15.4, 18.8, -15.25, 20.6, -14.9, 21.5, -14.35, 21.95, -14.35);
            Add("Dust Road", I, 14.3, -14.05, 14.55, -12.8, 14.8, -11.0, 16.0, -10.1, 17.6, -9.2, 19.0, -8.2, 19.6, -7.8);
            Add("Furnace Road", R, 14.9, -6.0, 16.0, -6.1, 17.1, -6.0, 18.0, -6.8, 18.6, -8.5);
            Add("Calima Road", R, 17.5, -15.4, 17.9, -16.6, 18.6, -17.6, 19.7, -17.8, 20.8, -17.35, 21.4, -16.0, 21.5, -14.35);
            Add("Mesa Road", R, 21.5, -14.35, 21.0, -13.4);
            Add("Spinetree Road", R, 16.3, -14.9, 16.8, -13.6, 17.8, -12.6, 18.8, -12.0, 18.6, -10.6, 18.0, -8.95);
            Add("Lonesome Route", R, 14.8, -11.0, 16.5, -11.6, 18.5, -12.2, 20.0, -13.0, 21.0, -13.4);
        }

        /// <summary>Two avenues through each town along its grid lines (so the GPS can reach town streets).</summary>
        void AddTownAvenues(StateTown t)
        {
            if (t.Kind == TownKind.Village || t.Kind == TownKind.MountainVillage) return;
            double ax = t.AvenueX, ay = t.AvenueY;
            if (Dry(ax, t.CY + t.HY * 0.92, ax, t.CY - t.HY * 0.92, out var a0, out var a1))
                Add(t.Name + " Avenue", StateRoadKind.Road, a0.X, a0.Y, a1.X, a1.Y);
            if (Dry(t.CX - t.HX * 0.92, ay, t.CX + t.HX * 0.92, ay, out var b0, out var b1))
                Add(t.Name + " Boulevard", StateRoadKind.Road, b0.X, b0.Y, b1.X, b1.Y);
        }

        /// <summary>The longest stretch of a straight line that stays off the sea and the bay (rivers may be bridged).</summary>
        static bool Dry(double x0, double y0, double x1, double y1, out Vec2 a, out Vec2 b)
        {
            a = b = default;
            double best = 0, len = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            int n = Math.Max(2, (int)(len / 0.01));
            int start = -1;
            for (int i = 0; i <= n + 1; i++)
            {
                bool wet = true;
                if (i <= n)
                {
                    double f = i / (double)n, x = x0 + (x1 - x0) * f, y = y0 + (y1 - y0) * f;
                    var w = SolaraShape.WaterAt(x, y);
                    wet = w == StateBiome.Ocean || w == StateBiome.Bay || SolaraShape.OutOfState(x, y);
                }
                if (!wet && start < 0) start = i;
                if (wet && start >= 0)
                {
                    int e = i - 1;
                    if ((e - start) / (double)n * len > best)
                    {
                        best = (e - start) / (double)n * len;
                        double fa = start / (double)n, fb = e / (double)n;
                        a = new Vec2(x0 + (x1 - x0) * fa, y0 + (y1 - y0) * fa);
                        b = new Vec2(x0 + (x1 - x0) * fb, y0 + (y1 - y0) * fb);
                    }
                    start = -1;
                }
            }
            return best > 0.08;
        }

        /// <summary>The coast highway: the coastline itself pushed 0.25 km inland, south from Fogcrest to the border
        /// and north from the Dawnline Bridge to the redwoods.</summary>
        void AddCoastHighways()
        {
            var sea = SolaraShape.SeaSide;
            int Find(double x, double y)
            {
                for (int i = 0; i < sea.Count; i++) if (Math.Abs(sea.X[i] - x) < 1e-9 && Math.Abs(sea.Y[i] - y) < 1e-9) return i;
                throw new InvalidOperationException("coast vertex missing");
            }
            var south = Inland(sea, Find(-1.15, -2.0), Find(15.3, -18.75), 0.25);
            south.InsertRange(0, new[] { -0.8, -1.5 });
            Add("Coastline Highway", StateRoadKind.Highway, south.ToArray());
            var north = Inland(sea, Find(-6.0, 15.8), Find(-2.6, 2.0), 0.25);
            north.AddRange(new[] { -2.2, 2.3, -1.72, 2.05 });
            north.InsertRange(0, new[] { -5.4, 17.5 });
            Add("Coastline Highway North", StateRoadKind.Highway, north.ToArray());
        }

        /// <summary>Polygon vertices i0..i1 (listed with land on the left) moved `km` inland, as x, y pairs.</summary>
        static List<double> Inland(GeoPoly p, int i0, int i1, double km)
        {
            var output = new List<double>();
            for (int i = i0; i <= i1; i++)
            {
                double nx = 0, ny = 0;
                for (int k = -1; k <= 0; k++)
                {
                    int a = Math.Max(i0, Math.Min(i1, i + k)), b = Math.Max(i0, Math.Min(i1, i + k + 1));
                    if (a == b) continue;
                    double dx = p.X[b] - p.X[a], dy = p.Y[b] - p.Y[a], l = Math.Sqrt(dx * dx + dy * dy);
                    nx += -dy / l; ny += dx / l;
                }
                double nl = Math.Sqrt(nx * nx + ny * ny);
                if (nl < 1e-9) continue;
                double x = p.X[i] + nx / nl * km, y = p.Y[i] + ny / nl * km;
                // Sharp capes: keep the road on land.
                for (int t = 0; t < 6 && !SolaraShape.IsLand(x, y); t++) { x += nx / nl * 0.1; y += ny / nl * 0.1; }
                output.Add(x); output.Add(y);
            }
            return output;
        }

        /// <summary>The farm grid: section roads every 1.6 km across the valley floor.</summary>
        void AddValleyGrid()
        {
            var v = SolaraShape.Valley;
            int n = 0;
            for (double x = Math.Ceiling(v.MinX / 1.6) * 1.6 + 0.4; x < v.MaxX; x += 1.6)
                foreach (var (a, b) in Runs(v, x, true))
                    if (b - a > 0.8) Add("Section Road " + (++n), StateRoadKind.Road, x, a, x, b);
            for (double y = Math.Ceiling(v.MinY / 1.6) * 1.6 + 0.4; y < v.MaxY; y += 1.6)
                foreach (var (a, b) in Runs(v, y, false))
                    if (b - a > 0.8) Add("Section Road " + (++n), StateRoadKind.Road, a, y, b, y);
        }

        /// <summary>Runs (km) of a vertical (x fixed) or horizontal (y fixed) line inside a polygon, trimmed 0.15 km.</summary>
        static List<(double, double)> Runs(GeoPoly p, double k, bool vertical)
        {
            var output = new List<(double, double)>();
            double lo = vertical ? p.MinY : p.MinX, hi = vertical ? p.MaxY : p.MaxX;
            double start = double.NaN;
            for (double s = lo; s <= hi + 0.05; s += 0.05)
            {
                bool inside = vertical ? p.Contains(k, s) : p.Contains(s, k);
                inside &= !(vertical ? SolaraShape.WaterAt(k, s) == StateBiome.Lake : SolaraShape.WaterAt(s, k) == StateBiome.Lake);
                if (inside && double.IsNaN(start)) start = s;
                if (!inside && !double.IsNaN(start)) { output.Add((start + 0.15, s - 0.2)); start = double.NaN; }
            }
            return output;
        }

        /// <summary>Each town and site area gets an access road to the nearest highway if none passes close.</summary>
        void ConnectTowns()
        {
            int defined = Roads.Count;
            foreach (var t in SolaraTowns.All)
            {
                double best = double.MaxValue; Vec2 at = default;
                for (int i = 0; i < defined; i++)
                {
                    var r = Roads[i];
                    if (r.Name.StartsWith(t.Name + " ")) continue;
                    double d = r.Line.Distance(t.CX, t.CY, out double s, best);
                    if (d < best) { best = d; at = r.Line.At(s, out _); }
                }
                if (best > Math.Min(t.HX, t.HY) * 0.6 && best < 4.0 && Dry(t.CX, t.CY, at.X, at.Y, out var a0, out var a1))
                    Add(t.Name + " Road", StateRoadKind.Road, a0.X, a0.Y, a1.X, a1.Y);
            }
        }

        static long Key(int cx, int cy) => ((long)cx << 32) ^ (uint)cy;

        void Index(StateRoad r)
        {
            var l = r.Line;
            for (int i = 1; i < l.X.Length; i++)
            {
                double m = r.HalfWidth + 0.03;
                int x0 = (int)Math.Floor((Math.Min(l.X[i - 1], l.X[i]) - m) / Cell), x1 = (int)Math.Floor((Math.Max(l.X[i - 1], l.X[i]) + m) / Cell);
                int y0 = (int)Math.Floor((Math.Min(l.Y[i - 1], l.Y[i]) - m) / Cell), y1 = (int)Math.Floor((Math.Max(l.Y[i - 1], l.Y[i]) + m) / Cell);
                for (int cx = x0; cx <= x1; cx++)
                    for (int cy = y0; cy <= y1; cy++)
                    {
                        long k = Key(cx, cy);
                        if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<(int, int)>();
                        list.Add((r.Index, i));
                    }
            }
        }

        /// <summary>Road segments that may lie within `margin` km of the box (duplicates possible). Fills `into`.</summary>
        public void SegmentsNear(double x0, double y0, double x1, double y1, List<(int road, int seg)> into)
        {
            into.Clear();
            int cx0 = (int)Math.Floor(x0 / Cell), cx1 = (int)Math.Floor(x1 / Cell);
            int cy0 = (int)Math.Floor(y0 / Cell), cy1 = (int)Math.Floor(y1 / Cell);
            for (int cx = cx0; cx <= cx1; cx++)
                for (int cy = cy0; cy <= cy1; cy++)
                    if (grid.TryGetValue(Key(cx, cy), out var list)) into.AddRange(list);
        }

        /// <summary>The nearest road (by its paved centre line) to a geo point within `cap` km, or null.</summary>
        public StateRoad Nearest(double x, double y, out double along, out double dist, double cap = 0.1)
        {
            along = 0; dist = cap;
            StateRoad best = null;
            var near = scratch ??= new List<(int, int)>();
            lock (near)
            {
                SegmentsNear(x - cap, y - cap, x + cap, y + cap, near);
                foreach (var (ri, si) in near)
                {
                    var l = Roads[ri].Line;
                    double d2 = Geo.SegDist2(x, y, l.X[si - 1], l.Y[si - 1], l.X[si], l.Y[si], out double t);
                    double d = Math.Sqrt(d2);
                    if (d < dist) { dist = d; best = Roads[ri]; along = l.S[si - 1] + t * (l.S[si] - l.S[si - 1]); }
                }
            }
            return best;
        }
        [ThreadStatic] static List<(int, int)> scratch;

        // MARK: Graph

        void BuildGraph()
        {
            // Cut points along each road: its ends, crossings with other roads, T-junctions where an end meets a road.
            var cuts = new List<double>[Roads.Count];
            for (int i = 0; i < Roads.Count; i++) cuts[i] = new List<double> { 0, Roads[i].Line.Length };
            var near = new List<(int, int)>();
            for (int i = 0; i < Roads.Count; i++)
            {
                var a = Roads[i].Line;
                for (int si = 1; si < a.X.Length; si++)
                {
                    double ax0 = a.X[si - 1], ay0 = a.Y[si - 1], ax1 = a.X[si], ay1 = a.Y[si];
                    SegmentsNear(Math.Min(ax0, ax1), Math.Min(ay0, ay1), Math.Max(ax0, ax1), Math.Max(ay0, ay1), near);
                    foreach (var (j, sj) in near)
                    {
                        if (j <= i) continue;
                        var b = Roads[j].Line;
                        if (Cross(ax0, ay0, ax1, ay1, b.X[sj - 1], b.Y[sj - 1], b.X[sj], b.Y[sj], out double ta, out double tb))
                        {
                            cuts[i].Add(a.S[si - 1] + ta * (a.S[si] - a.S[si - 1]));
                            cuts[j].Add(b.S[sj - 1] + tb * (b.S[sj] - b.S[sj - 1]));
                        }
                    }
                }
            }
            // T-junctions: a road's end within 60 m of another road joins it there.
            for (int i = 0; i < Roads.Count; i++)
            {
                var l = Roads[i].Line;
                foreach (int end in new[] { 0, l.X.Length - 1 })
                {
                    double ex = l.X[end], ey = l.Y[end];
                    for (int j = 0; j < Roads.Count; j++)
                    {
                        if (j == i) continue;
                        double d = Roads[j].Line.Distance(ex, ey, out double s, 0.06);
                        if (d < 0.06) cuts[j].Add(s);
                    }
                }
            }
            // Nodes (merged within 30 m) and edges between consecutive cuts.
            var nodeGrid = new Dictionary<long, List<int>>();
            int NodeAt(double x, double y)
            {
                int gx = (int)Math.Floor(x / 0.05), gy = (int)Math.Floor(y / 0.05);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (nodeGrid.TryGetValue(Key(gx + dx, gy + dy), out var ids))
                            foreach (int id in ids)
                                if ((Nodes[id].X - x) * (Nodes[id].X - x) + (Nodes[id].Y - y) * (Nodes[id].Y - y) < 0.03 * 0.03) return id;
                var n = new StateNode(Nodes.Count, x, y);
                Nodes.Add(n);
                long k = Key(gx, gy);
                if (!nodeGrid.TryGetValue(k, out var list)) nodeGrid[k] = list = new List<int>();
                list.Add(n.Id);
                return n.Id;
            }
            for (int i = 0; i < Roads.Count; i++)
            {
                var r = Roads[i];
                var c = cuts[i];
                c.Sort();
                var kept = new List<double>();
                foreach (double s in c) if (kept.Count == 0 || s - kept[kept.Count - 1] > 0.02) kept.Add(s);
                if (kept[kept.Count - 1] < r.Line.Length - 1e-6) kept[kept.Count - 1] = r.Line.Length;
                int prev = -1; double prevS = 0;
                foreach (double s in kept)
                {
                    var p = r.Line.At(s, out _);
                    int id = NodeAt(p.X, p.Y);
                    if (prev >= 0 && id != prev)
                    {
                        double factor = r.Kind == StateRoadKind.Interstate ? 1.0 : r.Kind == StateRoadKind.Highway ? 1.12 : 1.4;
                        var e = new StateEdge(Edges.Count, prev, id, i, prevS, s, (s - prevS) * factor);
                        Edges.Add(e);
                        Nodes[prev].Edges.Add(e.Id);
                        Nodes[id].Edges.Add(e.Id);
                    }
                    prev = id; prevS = s;
                }
            }
        }

        static bool Cross(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy, out double t, out double u)
        {
            t = u = 0;
            double rx = bx - ax, ry = by - ay, sx = dx - cx, sy = dy - cy;
            double den = rx * sy - ry * sx;
            if (Math.Abs(den) < 1e-12) return false;
            t = ((cx - ax) * sy - (cy - ay) * sx) / den;
            u = ((cx - ax) * ry - (cy - ay) * rx) / den;
            return t >= 0 && t <= 1 && u >= 0 && u <= 1;
        }

        /// <summary>Over-water stretches of a road, with the bank heights its deck runs between.</summary>
        void FindSpans(StateRoad r)
        {
            if (r.Dawnline) return;
            double len = r.Line.Length;
            double start = double.NaN;
            for (double s = 0; s <= len + 1e-9; s += 0.01)
            {
                var p = r.Line.At(Math.Min(s, len), out _);
                bool water = !SolaraFrame.InPortAuroraKm(p.X, p.Y) && SolaraShape.WaterAt(p.X, p.Y) != null;
                if (water && double.IsNaN(start)) start = s;
                if ((!water || s + 0.01 > len) && !double.IsNaN(start))
                {
                    double s0 = Math.Max(0, start - 0.02), s1 = Math.Min(len, s + 0.01);
                    var a = r.Line.At(s0, out _); var b = r.Line.At(s1, out _);
                    double h0 = Math.Max(1.5, SolaraShape.Height(a.X, a.Y)) + 0.5, h1 = Math.Max(1.5, SolaraShape.Height(b.X, b.Y)) + 0.5;
                    r.Spans.Add((s0, s1, h0, h1));
                    start = double.NaN;
                }
            }
        }

        // MARK: Routing

        /// <summary>The node nearest a geo point (straight line), for the GPS's ends.</summary>
        public int NearestNode(double x, double y, int skip = -1)
        {
            int best = -1; double bd = double.MaxValue;
            for (int i = 0; i < Nodes.Count; i++)
            {
                if (i == skip || Nodes[i].Edges.Count == 0) continue;
                double d = (Nodes[i].X - x) * (Nodes[i].X - x) + (Nodes[i].Y - y) * (Nodes[i].Y - y);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>
        /// A* over the network from the nodes near `from` to the nodes near `to` (geo km). Returns the route as geo
        /// points (km) about every 10 m along the roads, starting and ending at the chosen nodes, or null.
        /// </summary>
        public List<Vec2> Route(Vec2 from, Vec2 to, out double km)
        {
            km = 0;
            var starts = NearNodes(from.X, from.Y, 6);
            var goals = NearNodes(to.X, to.Y, 6);
            if (starts.Count == 0 || goals.Count == 0) return null;
            var goalCost = new Dictionary<int, double>();
            foreach (int g in goals) goalCost[g] = Dist(Nodes[g], to.X, to.Y) * 1.6;
            var cost = new Dictionary<int, double>();
            var prevEdge = new Dictionary<int, int>();
            var open = new SortedSet<(double f, int id)>();
            foreach (int s in starts)
            {
                double c = Dist(Nodes[s], from.X, from.Y) * 1.6;
                if (!cost.TryGetValue(s, out var old) || c < old) { cost[s] = c; open.Add((c + Dist(Nodes[s], to.X, to.Y), s)); }
            }
            int bestGoal = -1; double bestTotal = double.MaxValue;
            var closed = new HashSet<int>();
            while (open.Count > 0)
            {
                var top = open.Min; open.Remove(top);
                int n = top.id;
                if (closed.Contains(n)) continue;
                closed.Add(n);
                if (top.f >= bestTotal) break;
                double cn = cost[n];
                if (goalCost.TryGetValue(n, out var gc) && cn + gc < bestTotal) { bestTotal = cn + gc; bestGoal = n; }
                foreach (int ei in Nodes[n].Edges)
                {
                    var e = Edges[ei];
                    int m = e.A == n ? e.B : e.A;
                    if (closed.Contains(m)) continue;
                    double c = cn + e.Cost;
                    if (cost.TryGetValue(m, out var known) && known <= c) continue;
                    cost[m] = c; prevEdge[m] = ei;
                    open.Add((c + Dist(Nodes[m], to.X, to.Y), m));
                }
            }
            if (bestGoal < 0) return null;
            // Walk back and lay out the polylines.
            var chain = new List<(int edge, bool forward)>();
            int at = bestGoal;
            while (prevEdge.TryGetValue(at, out int ei))
            {
                var e = Edges[ei];
                bool forward = e.B == at;
                chain.Add((ei, forward));
                at = forward ? e.A : e.B;
                if (chain.Count > 100000) return null;
            }
            chain.Reverse();
            var pts = new List<Vec2> { new Vec2(Nodes[at].X, Nodes[at].Y) };
            foreach (var (ei, forward) in chain)
            {
                var e = Edges[ei];
                var line = Roads[e.Road].Line;
                double len = e.S1 - e.S0;
                km += len;
                int steps = Math.Max(1, (int)Math.Ceiling(len / 0.01));
                for (int k = 1; k <= steps; k++)
                {
                    double s = forward ? e.S0 + len * k / steps : e.S1 - len * k / steps;
                    pts.Add(line.At(s, out _));
                }
            }
            return pts;
        }

        static double Dist(StateNode n, double x, double y) => Math.Sqrt((n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y));

        List<int> NearNodes(double x, double y, int count)
        {
            var all = new List<(double d, int id)>();
            for (int i = 0; i < Nodes.Count; i++)
            {
                if (Nodes[i].Edges.Count == 0) continue;
                all.Add(((Nodes[i].X - x) * (Nodes[i].X - x) + (Nodes[i].Y - y) * (Nodes[i].Y - y), i));
            }
            all.Sort((a, b) => a.d.CompareTo(b.d));
            var output = new List<int>();
            for (int i = 0; i < Math.Min(count, all.Count); i++) output.Add(all[i].id);
            return output;
        }

        /// <summary>Whether two nodes are joined (for the tests): breadth-first over the graph.</summary>
        public bool Connected(int a, int b)
        {
            var seen = new HashSet<int> { a };
            var q = new Queue<int>();
            q.Enqueue(a);
            while (q.Count > 0)
            {
                int n = q.Dequeue();
                if (n == b) return true;
                foreach (int ei in Nodes[n].Edges)
                {
                    var e = Edges[ei];
                    int m = e.A == n ? e.B : e.A;
                    if (seen.Add(m)) q.Enqueue(m);
                }
            }
            return false;
        }
    }
}
