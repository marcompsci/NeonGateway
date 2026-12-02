using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 5 GPS: a driving route (the sim's own `DrivingRoute`) from the player to a waypoint, followed as they go:
    /// progress moves along it, it's recomputed when they leave it, and it clears on arrival. The minimap draws
    /// <see cref="Points"/> from <see cref="Progress"/>; the ground arrow points along <see cref="Direction"/>.
    /// `Update` allocates only when it recomputes.
    /// </summary>
    public sealed class GpsRoute
    {
        /// <summary>Off the line by more than this (points) and the route is worked out again.</summary>
        public const double OffRoute = 210;
        public const double ArriveDistance = 170;
        public const double CheckEvery = 0.25;
        /// <summary>How far along the route the progress search looks.</summary>
        const int SearchAhead = 14;

        public Vec2? Target { get; private set; }
        /// <summary>Tile centres along the route.</summary>
        public readonly List<Vec2> Points = new List<Vec2>();
        public int Progress { get; private set; }
        public int Recomputes { get; private set; }
        public bool Arrived { get; private set; }
        double clock;

        public bool Active => Target != null && Points.Count > 0;

        public void Clear()
        {
            Target = null;
            Points.Clear();
            Progress = 0;
            Arrived = false;
        }

        /// <summary>Routes to `target` (moved to the nearest drivable tile if it's inside a building). False if there's no way.</summary>
        public bool Set(District d, Vec2 from, Vec2 target)
        {
            Arrived = false;
            var t = Snap(d, target);
            if (t == null) { Clear(); return false; }
            Target = t;
            return Recompute(d, from);
        }

        /// <summary>The nearest tile to `p` that isn't solid (searching outwards a few tiles), as a point.</summary>
        public static Vec2? Snap(District d, Vec2 p)
        {
            var c = d.Coord(p);
            if (!d.Tile(c).IsSolid()) return p;
            for (int r = 1; r <= 6; r++)
            {
                Vec2? best = null;
                double bestD = double.MaxValue;
                for (int dr = -r; dr <= r; dr++)
                    for (int dc = -r; dc <= r; dc++)
                    {
                        if (Math.Abs(dr) != r && Math.Abs(dc) != r) continue;
                        var t = new TileCoord(c.Col + dc, c.Row + dr);
                        if (d.Tile(t).IsSolid()) continue;
                        var q = d.Center(t);
                        double dist = (q - p).Length;
                        if (dist < bestD) { bestD = dist; best = q; }
                    }
                if (best != null) return best;
            }
            return null;
        }

        bool Recompute(District d, Vec2 from)
        {
            Points.Clear();
            Progress = 0;
            if (!(Target is Vec2 t)) return false;
            // Round 9: across Solara State, over the state road graph (short trips keep the tile route).
            if (StateGps.Fill(d, from, t, Points)) { Points[Points.Count - 1] = t; Recomputes++; return true; }
            var route = d.DrivingRoute(d.Coord(from), d.Coord(t));
            if (route == null || route.Count == 0) return false;
            for (int i = 0; i < route.Count; i++) Points.Add(d.Center(route[i]));
            Points[Points.Count - 1] = t;
            Recomputes++;
            return true;
        }

        /// <summary>Follows the player. Returns true when the route was recomputed (they left it) this call.</summary>
        public bool Update(District d, Vec2 position, double dt)
        {
            if (Target == null) return false;
            clock -= dt;
            if (clock > 0) return false;
            clock = CheckEvery;
            if ((Target.Value - position).Length < ArriveDistance)
            {
                var t = Target;
                Clear();
                Arrived = true;
                _ = t;
                return false;
            }
            if (Points.Count == 0) return Recompute(d, position);
            // Move the progress marker to the nearest point a little way ahead.
            int best = Progress;
            double bestD = double.MaxValue;
            int end = Math.Min(Points.Count - 1, Progress + SearchAhead);
            for (int i = Progress; i <= end; i++)
            {
                double dist = (Points[i] - position).Length;
                if (dist < bestD) { bestD = dist; best = i; }
            }
            Progress = best;
            if (bestD > OffRoute) return Recompute(d, position);
            return false;
        }

        /// <summary>Unit direction to follow from `position`: toward the route point a little ahead.</summary>
        public Vec2 Direction(Vec2 position)
        {
            if (Points.Count == 0) return Vec2.Zero;
            int i = Math.Min(Points.Count - 1, Progress + 2);
            var d = Points[i] - position;
            double l = d.Length;
            if (l < 1 && i + 1 < Points.Count) { d = Points[i + 1] - position; l = d.Length; }
            return l > 0.001 ? d * (1 / l) : Vec2.Zero;
        }

        /// <summary>Road distance left (points), roughly.</summary>
        public double Remaining(Vec2 position)
        {
            if (Points.Count == 0) return 0;
            double sum = (Points[Math.Min(Progress, Points.Count - 1)] - position).Length;
            for (int i = Progress; i < Points.Count - 1; i++) sum += (Points[i + 1] - Points[i]).Length;
            return sum;
        }
    }
}
