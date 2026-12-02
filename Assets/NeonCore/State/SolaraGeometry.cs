using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A closed polygon in geo km with a bounding box, point-in-polygon and edge distance (no allocation).</summary>
    public sealed class GeoPoly
    {
        public readonly string Name;
        public readonly double[] X, Y;
        public readonly double MinX, MinY, MaxX, MaxY;

        public GeoPoly(string name, params double[] xy)
        {
            Name = name;
            int n = xy.Length / 2;
            X = new double[n]; Y = new double[n];
            MinX = MinY = double.MaxValue; MaxX = MaxY = double.MinValue;
            for (int i = 0; i < n; i++)
            {
                X[i] = xy[2 * i]; Y[i] = xy[2 * i + 1];
                MinX = Math.Min(MinX, X[i]); MaxX = Math.Max(MaxX, X[i]);
                MinY = Math.Min(MinY, Y[i]); MaxY = Math.Max(MaxY, Y[i]);
            }
        }

        public int Count => X.Length;

        public bool BoxNear(double x, double y, double margin) =>
            x >= MinX - margin && x <= MaxX + margin && y >= MinY - margin && y <= MaxY + margin;

        public bool Contains(double x, double y)
        {
            if (x < MinX || x > MaxX || y < MinY || y > MaxY) return false;
            bool inside = false;
            int n = X.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                if ((Y[i] > y) != (Y[j] > y) && x < (X[j] - X[i]) * (y - Y[i]) / (Y[j] - Y[i]) + X[i]) inside = !inside;
            }
            return inside;
        }

        /// <summary>Distance (km) to the nearest edge, or `cap` if the box is further than that.</summary>
        public double EdgeDistance(double x, double y, double cap = double.MaxValue)
        {
            if (!BoxNear(x, y, cap)) return cap;
            double best = cap * cap;
            int n = X.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double d = Geo.SegDist2(x, y, X[j], Y[j], X[i], Y[i]);
                if (d < best) best = d;
            }
            return Math.Sqrt(best);
        }
    }

    /// <summary>An ellipse in geo km (optionally turned by `Turn` radians, counter-clockwise).</summary>
    public readonly struct GeoEllipse
    {
        public readonly string Name;
        public readonly double CX, CY, RX, RY, Turn;

        public GeoEllipse(string name, double cx, double cy, double rx, double ry, double turn = 0)
        {
            Name = name; CX = cx; CY = cy; RX = rx; RY = ry; Turn = turn;
        }

        /// <summary>0 at the centre, 1 on the rim.</summary>
        public double Norm(double x, double y)
        {
            double dx = x - CX, dy = y - CY;
            if (Turn != 0)
            {
                double c = Math.Cos(-Turn), s = Math.Sin(-Turn);
                double rx = dx * c - dy * s, ry = dx * s + dy * c;
                dx = rx; dy = ry;
            }
            return Math.Sqrt(dx * dx / (RX * RX) + dy * dy / (RY * RY));
        }

        public bool Contains(double x, double y) => Norm(x, y) <= 1.0;

        /// <summary>Approximate distance (km) to the rim (good enough for shore blending).</summary>
        public double RimDistance(double x, double y) => Math.Abs(Norm(x, y) - 1.0) * Math.Min(RX, RY);

        public double MaxR => Math.Max(RX, RY);
    }

    /// <summary>A polyline in geo km with cumulative lengths.</summary>
    public sealed class GeoLine
    {
        public readonly string Name;
        public readonly double[] X, Y, S;
        public readonly double MinX, MinY, MaxX, MaxY;
        public double Length => S[S.Length - 1];

        public GeoLine(string name, params double[] xy) : this(name, Split(xy, 0), Split(xy, 1)) { }

        public GeoLine(string name, double[] xs, double[] ys)
        {
            Name = name;
            X = xs; Y = ys;
            S = new double[X.Length];
            MinX = MinY = double.MaxValue; MaxX = MaxY = double.MinValue;
            for (int i = 0; i < X.Length; i++)
            {
                if (i > 0) S[i] = S[i - 1] + Math.Sqrt((X[i] - X[i - 1]) * (X[i] - X[i - 1]) + (Y[i] - Y[i - 1]) * (Y[i] - Y[i - 1]));
                MinX = Math.Min(MinX, X[i]); MaxX = Math.Max(MaxX, X[i]);
                MinY = Math.Min(MinY, Y[i]); MaxY = Math.Max(MaxY, Y[i]);
            }
        }

        static double[] Split(double[] xy, int k)
        {
            var r = new double[xy.Length / 2];
            for (int i = 0; i < r.Length; i++) r[i] = xy[2 * i + k];
            return r;
        }

        public bool BoxNear(double x, double y, double margin) =>
            x >= MinX - margin && x <= MaxX + margin && y >= MinY - margin && y <= MaxY + margin;

        /// <summary>Distance (km) to the line and the arc length of the nearest point; `cap` if further.</summary>
        public double Distance(double x, double y, out double along, double cap = double.MaxValue)
        {
            along = 0;
            if (!BoxNear(x, y, cap)) return cap;
            double best = cap * cap;
            for (int i = 1; i < X.Length; i++)
            {
                double d = Geo.SegDist2(x, y, X[i - 1], Y[i - 1], X[i], Y[i], out double t);
                if (d < best) { best = d; along = S[i - 1] + t * (S[i] - S[i - 1]); }
            }
            return Math.Sqrt(best);
        }

        public double Distance(double x, double y, double cap = double.MaxValue) => Distance(x, y, out _, cap);

        /// <summary>The point `s` km along (clamped) and the unit direction there.</summary>
        public Vec2 At(double s, out Vec2 dir)
        {
            if (s <= 0) { dir = Dir(1); return new Vec2(X[0], Y[0]); }
            for (int i = 1; i < X.Length; i++)
            {
                if (s <= S[i] || i == X.Length - 1)
                {
                    double seg = S[i] - S[i - 1];
                    double t = seg > 0 ? Math.Min(1, (s - S[i - 1]) / seg) : 0;
                    dir = Dir(i);
                    return new Vec2(X[i - 1] + (X[i] - X[i - 1]) * t, Y[i - 1] + (Y[i] - Y[i - 1]) * t);
                }
            }
            dir = Dir(X.Length - 1);
            return new Vec2(X[X.Length - 1], Y[Y.Length - 1]);
        }

        Vec2 Dir(int i)
        {
            double dx = X[i] - X[i - 1], dy = Y[i] - Y[i - 1];
            double l = Math.Sqrt(dx * dx + dy * dy);
            return l > 1e-9 ? new Vec2(dx / l, dy / l) : new Vec2(1, 0);
        }
    }

    public static class Geo
    {
        public static double SegDist2(double px, double py, double ax, double ay, double bx, double by) =>
            SegDist2(px, py, ax, ay, bx, by, out _);

        public static double SegDist2(double px, double py, double ax, double ay, double bx, double by, out double t)
        {
            double dx = bx - ax, dy = by - ay;
            double l2 = dx * dx + dy * dy;
            t = l2 > 0 ? ((px - ax) * dx + (py - ay) * dy) / l2 : 0;
            if (t < 0) t = 0; else if (t > 1) t = 1;
            double qx = ax + dx * t - px, qy = ay + dy * t - py;
            return qx * qx + qy * qy;
        }

        public static double Smooth(double e0, double e1, double x)
        {
            double t = (x - e0) / (e1 - e0);
            if (t < 0) t = 0; else if (t > 1) t = 1;
            return t * t * (3 - 2 * t);
        }

        public static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>Deterministic hash of two ints into 0…1.</summary>
        public static double Hash(int a, int b, int salt = 0)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(salt * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; h *= 0x27d4eb2d; h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215.0;
            }
        }

        /// <summary>Smooth value noise 0…1 with cells of 1 unit.</summary>
        public static double Noise(double x, double y, int salt = 0)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            double fx = x - ix, fy = y - iy;
            double ux = fx * fx * (3 - 2 * fx), uy = fy * fy * (3 - 2 * fy);
            double a = Hash(ix, iy, salt), b = Hash(ix + 1, iy, salt), c = Hash(ix, iy + 1, salt), d = Hash(ix + 1, iy + 1, salt);
            return Lerp(Lerp(a, b, ux), Lerp(c, d, ux), uy);
        }

        /// <summary>Three octaves of value noise, 0…1.</summary>
        public static double Fbm(double x, double y, int salt = 0) =>
            0.55 * Noise(x, y, salt) + 0.3 * Noise(x * 2.03 + 5.1, y * 2.03 + 1.7, salt + 1) + 0.15 * Noise(x * 4.1 + 9.3, y * 4.1 + 3.2, salt + 2);

        /// <summary>Ridged noise (sharp crests), 0…1.</summary>
        public static double Ridged(double x, double y, int salt = 0)
        {
            double n = 1 - Math.Abs(Noise(x, y, salt) * 2 - 1);
            double m = 1 - Math.Abs(Noise(x * 2.1 + 3.3, y * 2.1 + 7.7, salt + 5) * 2 - 1);
            return 0.65 * n * n + 0.35 * m * m;
        }
    }
}
