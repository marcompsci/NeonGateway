using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 10: a race's road as a polyline in sim points (District.Solara), with the distance along it at every point,
    /// checkpoints and lookups the AI and the HUD use every step (allocation-free after it is built). A loop (circuit)
    /// repeats; `along` then wraps at <see cref="Length"/>.
    /// </summary>
    public sealed class RaceRoute
    {
        public readonly List<Vec2> Points = new List<Vec2>();
        double[] s = Array.Empty<double>();
        public double Length { get; private set; }
        public bool Loop { get; private set; }
        /// <summary>Along-distances of the checkpoints (the last one is the finish line of a lap).</summary>
        public readonly List<double> Checkpoints = new List<double>();
        /// <summary>Half the drivable width (points) the AI may use for its line.</summary>
        public double HalfWidth = 70;
        /// <summary>A checkpoint counts within this distance of its point (points).</summary>
        public double GateRadius = 560;

        public int Count => Points.Count;
        public double AlongAt(int i) => s[i];
        public Vec2 Start => Points.Count > 0 ? Points[0] : Vec2.Zero;
        public Vec2 End => Points.Count > 0 ? Points[Points.Count - 1] : Vec2.Zero;

        public RaceRoute() { }

        public RaceRoute(IList<Vec2> points, bool loop = false, double checkpointEvery = 5200)
        {
            Set(points, loop, checkpointEvery);
        }

        public void Set(IList<Vec2> points, bool loop, double checkpointEvery = 5200)
        {
            Points.Clear();
            for (int i = 0; i < points.Count; i++)
            {
                if (Points.Count > 0 && (points[i] - Points[Points.Count - 1]).Length < 24) continue;
                Points.Add(points[i]);
            }
            Loop = loop;
            if (loop && Points.Count > 2 && (Points[0] - Points[Points.Count - 1]).Length > 1) Points.Add(Points[0]);
            // Even spacing (at most 64 points ≈ 5 m between points): the racing-line driver looks ahead point by point.
            if (Points.Count >= 2)
            {
                var dense = new List<Vec2>(Points.Count * 2) { Points[0] };
                for (int i = 1; i < Points.Count; i++)
                {
                    var a = Points[i - 1];
                    var b = Points[i];
                    int k = (int)Math.Ceiling((b - a).Length / 64);
                    for (int j = 1; j < k; j++) dense.Add(a + (b - a) * (j / (double)k));
                    dense.Add(b);
                }
                Points.Clear();
                Points.AddRange(dense);
            }
            s = new double[Points.Count];
            for (int i = 1; i < Points.Count; i++) s[i] = s[i - 1] + (Points[i] - Points[i - 1]).Length;
            Length = Points.Count > 0 ? s[Points.Count - 1] : 0;
            Checkpoints.Clear();
            if (Length <= 0) return;
            int n = Math.Max(1, (int)Math.Round(Length / Math.Max(800, checkpointEvery)));
            for (int k = 1; k <= n; k++) Checkpoints.Add(Length * k / n);
        }

        /// <summary>Wraps (loop) or clamps a distance onto the route.</summary>
        public double Norm(double along)
        {
            if (Length <= 0) return 0;
            if (Loop)
            {
                along %= Length;
                return along < 0 ? along + Length : along;
            }
            return along < 0 ? 0 : along > Length ? Length : along;
        }

        int Segment(double along)
        {
            // Binary search: the segment [i, i+1] containing `along`.
            int lo = 0, hi = Points.Count - 2;
            if (hi < 0) return 0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (s[mid] <= along) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        public Vec2 PointAt(double along)
        {
            if (Points.Count == 0) return Vec2.Zero;
            if (Points.Count == 1) return Points[0];
            along = Norm(along);
            int i = Segment(along);
            double len = s[i + 1] - s[i];
            double t = len > 1e-9 ? (along - s[i]) / len : 0;
            return Points[i] + (Points[i + 1] - Points[i]) * t;
        }

        /// <summary>Unit direction of travel at `along`.</summary>
        public Vec2 DirAt(double along)
        {
            if (Points.Count < 2) return new Vec2(1, 0);
            along = Norm(along);
            int i = Segment(along);
            var d = Points[i + 1] - Points[i];
            double l = d.Length;
            return l > 1e-9 ? d * (1 / l) : new Vec2(1, 0);
        }

        public double HeadingAt(double along)
        {
            var d = DirAt(along);
            return Math.Atan2(d.Y, d.X);
        }

        /// <summary>Signed heading change (radians, + = turning left / counter-clockwise) from `along` over `window` points.</summary>
        public double TurnAhead(double along, double window)
        {
            double a = HeadingAt(along), b = HeadingAt(along + window);
            return RaceMath.Wrap(b - a);
        }

        /// <summary>The sharpest heading change over any `window` of the route (radians) - a U-turn shows up as ~pi.</summary>
        public double MaxTurn(double window = 260)
        {
            double worst = 0;
            double end = Loop ? Length : Length - window;
            for (double a = 0; a < end; a += 32) worst = Math.Max(worst, Math.Abs(TurnAhead(a, window)));
            return worst;
        }

        /// <summary>Radius (points) of the bend around `along` (huge on a straight).</summary>
        public double RadiusAt(double along, double window = 200)
        {
            double turn = Math.Abs(TurnAhead(along - window * 0.5, window));
            return turn < 1e-3 ? 1e6 : window / turn;
        }

        /// <summary>
        /// The along-distance of `p` (nearest point on the route), searching segments around `hint` (updated): from 4
        /// behind to `ahead` in front, so a driver is never matched to a far part of the route that passes nearby.
        /// `lateral` is + to the left of the direction of travel.
        /// </summary>
        public double Project(Vec2 p, ref int hint, out double lateral, int ahead = 48)
        {
            lateral = 0;
            int n = Points.Count;
            if (n < 2) return 0;
            int best = -1;
            double bestD = double.MaxValue, bestT = 0;
            int from = hint - 4, to = hint + ahead;
            for (int k = from; k <= to; k++)
            {
                int i = k;
                if (Loop) { i %= n - 1; if (i < 0) i += n - 1; }
                else if (i < 0 || i > n - 2) continue;
                var a = Points[i];
                var ab = Points[i + 1] - a;
                double len2 = ab.Dot(ab);
                double t = len2 > 1e-9 ? Math.Max(0, Math.Min(1, (p - a).Dot(ab) / len2)) : 0;
                var q = a + ab * t;
                double d = (p - q).Length;
                if (d < bestD - 1e-6) { bestD = d; best = i; bestT = t; }
            }
            if (best < 0) return 0;
            hint = best;
            var seg = Points[best + 1] - Points[best];
            double sl = seg.Length;
            if (sl > 1e-9)
            {
                var dir = seg * (1 / sl);
                var rel = p - Points[best];
                lateral = dir.X * rel.Y - dir.Y * rel.X;
            }
            return s[best] + (s[best + 1] - s[best]) * bestT;
        }

        /// <summary>The nearest segment index of `p` over the whole route (to seed a hint).</summary>
        public int NearestIndex(Vec2 p)
        {
            int best = 0;
            double bd = double.MaxValue;
            for (int i = 0; i < Points.Count; i++)
            {
                double d = (Points[i] - p).Length;
                if (d < bd) { bd = d; best = i; }
            }
            return Math.Min(best, Math.Max(0, Points.Count - 2));
        }

        /// <summary>Segment index at `along` (to place a driver).</summary>
        public int IndexAt(double along) => Segment(Norm(along));

        /// <summary>The route cut to [from, to] (along-distances; not for loops).</summary>
        public RaceRoute Section(double from, double to)
        {
            var pts = new List<Vec2> { PointAt(from) };
            for (int i = 0; i < Points.Count; i++) if (s[i] > from && s[i] < to) pts.Add(Points[i]);
            pts.Add(PointAt(to));
            return new RaceRoute(pts, false);
        }
    }

    public static class RaceMath
    {
        /// <summary>An angle wrapped into (-pi, pi].</summary>
        public static double Wrap(double a)
        {
            while (a > Math.PI) a -= 2 * Math.PI;
            while (a <= -Math.PI) a += 2 * Math.PI;
            return a;
        }

        public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
        public static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        /// <summary>0..1 from a generator.</summary>
        public static double Next01(ref SplitMix64 r) => (r.Next() >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>Builds race roads from the state's real roads (round 9 SolaraRoads, StateGps, the city's tile routes).</summary>
    public static class RaceRoutes
    {
        /// <summary>A point-to-point road between two sim points: the state road graph for long trips, the tile route in town.
        /// Null when there's no way.</summary>
        public static List<Vec2> Between(District d, Vec2 from, Vec2 to)
        {
            var raw = BetweenRaw(d, from, to);
            return raw == null ? null : Smooth(Straighten(RemoveSpurs(raw, false)));
        }

        /// <summary>The route's raw points (tile centres / road samples), before corners are rounded.</summary>
        public static List<Vec2> BetweenRaw(District d, Vec2 from, Vec2 to)
        {
            if (d.HasOuter && (from - to).Length >= StateGps.LocalReach)
            {
                var plan = StateGps.Plan(d, from, to);
                if (plan != null && plan.Count >= 2) return plan;
            }
            var a = GpsRoute.Snap(d, from);
            var b = GpsRoute.Snap(d, to);
            if (a == null || b == null) return null;
            var tiles = d.DrivingRoute(d.Coord(a.Value), d.Coord(b.Value));
            if (tiles == null || tiles.Count < 2) return null;
            var pts = new List<Vec2>(tiles.Count);
            for (int i = 0; i < tiles.Count; i++) pts.Add(d.Center(tiles[i]));
            return pts;
        }

        /// <summary>Several legs joined (the State Race, circuits through three corners), spurs cut, corners rounded.</summary>
        public static List<Vec2> Through(District d, IList<Vec2> stops)
        {
            var all = new List<Vec2>();
            for (int i = 0; i + 1 < stops.Count; i++)
            {
                var leg = BetweenRaw(d, stops[i], stops[i + 1]);
                if (leg == null) return null;
                if (all.Count > 0) leg.RemoveAt(0);
                all.AddRange(leg);
            }
            bool loop = stops.Count > 2 && (stops[0] - stops[stops.Count - 1]).Length < 1;
            all = RemoveSpurs(all, loop);
            var smooth = Smooth(Straighten(all));
            if (loop && smooth.Count > 2) smooth[smooth.Count - 1] = smooth[0];
            return smooth;
        }

        /// <summary>
        /// Cuts out-and-back spurs (a waypoint at a dead end: the path goes in and comes back the same way) so a race never
        /// doubles back on itself. With `loop`, the start and the end are also trimmed where they run over the same road.
        /// </summary>
        public static List<Vec2> RemoveSpurs(List<Vec2> pts, bool loop, double near = 140, int window = 160)
        {
            if (pts == null || pts.Count < 4) return pts;
            var o = new List<Vec2>(pts);
            for (int i = 0; i < o.Count - 2; i++)
            {
                int hi = Math.Min(o.Count - 1, i + window);
                for (int j = hi; j >= i + 2; j--)
                {
                    if ((o[j] - o[i]).Length > near) continue;
                    if (loop && i == 0 && j == o.Count - 1) continue;   // the loop's own closure
                    o.RemoveRange(i + 1, j - i);
                    break;
                }
            }
            if (loop)
            {
                // Out and back along the same road at the start/finish: move the line to where the paths split.
                int guard = 0;
                while (o.Count > 6 && guard++ < 400 && (o[1] - o[o.Count - 2]).Length < near)
                {
                    o.RemoveAt(o.Count - 1);
                    o.RemoveAt(0);
                    o[o.Count - 1] = o[0];
                }
            }
            return o;
        }

        /// <summary>A named state road between two along-distances (km), sampled every 10 m, in sim points.</summary>
        public static List<Vec2> AlongRoad(string roadName, double fromKm, double toKm)
        {
            var net = SolaraRoads.Net;
            StateRoad road = null;
            foreach (var r in net.Roads) if (r.Name == roadName) { road = r; break; }
            if (road == null) return null;
            double len = road.Line.Length;
            fromKm = Math.Max(0, Math.Min(len, fromKm));
            toKm = Math.Max(0, Math.Min(len, toKm));
            int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(toKm - fromKm) / 0.01));
            var pts = new List<Vec2>(steps + 1);
            for (int k = 0; k <= steps; k++)
            {
                double sKm = fromKm + (toKm - fromKm) * k / steps;
                pts.Add(SolaraFrame.ToSim(road.Line.At(sKm, out _)));
            }
            return pts;
        }

        public static double RoadLengthKm(string roadName)
        {
            foreach (var r in SolaraRoads.Net.Roads) if (r.Name == roadName) return r.Line.Length;
            return 0;
        }

        /// <summary>Drops the middle of straight runs of tile centres (keeps the corners).</summary>
        public static List<Vec2> Straighten(List<Vec2> pts)
        {
            if (pts.Count < 3) return pts;
            var o = new List<Vec2>(pts.Count) { pts[0] };
            for (int i = 1; i < pts.Count - 1; i++)
            {
                var a = pts[i] - o[o.Count - 1];
                var b = pts[i + 1] - pts[i];
                double cross = a.X * b.Y - a.Y * b.X;
                if (Math.Abs(cross) > 1e-6 * Math.Max(1, a.Length * b.Length) || (pts[i] - o[o.Count - 1]).Length > 1500) o.Add(pts[i]);
            }
            o.Add(pts[pts.Count - 1]);
            return o;
        }

        /// <summary>One pass of corner rounding (a quarter in from each end of every segment) - grid corners become arcs a
        /// car can follow without clipping the kerb.</summary>
        public static List<Vec2> Smooth(List<Vec2> pts)
        {
            if (pts.Count < 3) return pts;
            var o = new List<Vec2>(pts.Count * 2) { pts[0] };
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var a = pts[i];
                var b = pts[i + 1];
                double l = (b - a).Length;
                if (l < 60) { if (i + 1 == pts.Count - 1) o.Add(b); continue; }
                double cut = Math.Min(0.25, 160 / l);
                if (i > 0) o.Add(a + (b - a) * cut);
                if (i + 1 < pts.Count - 1) o.Add(a + (b - a) * (1 - cut));
                else o.Add(b);
            }
            return o;
        }
    }
}
