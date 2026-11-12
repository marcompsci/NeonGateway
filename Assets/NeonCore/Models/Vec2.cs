using System;

namespace NeonCore
{
    /// <summary>A small 2D vector in scene points.</summary>
    public struct Vec2 : IEquatable<Vec2>
    {
        public double X;
        public double Y;

        public Vec2(double x, double y)
        {
            X = x;
            Y = y;
        }

        public static readonly Vec2 Zero = new Vec2(0, 0);

        public double Length => Math.Sqrt(X * X + Y * Y);

        public double Dot(Vec2 other) => X * other.X + Y * other.Y;

        /// <summary>Unit vector pointing along `angle` (radians, 0 = +x, counter-clockwise).</summary>
        public static Vec2 Unit(double angle) => new Vec2(Math.Cos(angle), Math.Sin(angle));

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator *(Vec2 a, double s) => new Vec2(a.X * s, a.Y * s);

        public bool Equals(Vec2 o) => X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is Vec2 o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(X, Y);
        public static bool operator ==(Vec2 a, Vec2 b) => a.Equals(b);
        public static bool operator !=(Vec2 a, Vec2 b) => !a.Equals(b);
        public override string ToString() => $"({X}, {Y})";
    }

    /// <summary>An axis-aligned rectangle in scene points (origin = lower-left).</summary>
    public struct Rect : IEquatable<Rect>
    {
        public double MinX;
        public double MinY;
        public double Width;
        public double Height;

        public Rect(double x, double y, double width, double height)
        {
            MinX = x;
            MinY = y;
            Width = width;
            Height = height;
        }

        public double MaxX => MinX + Width;
        public double MaxY => MinY + Height;
        public Vec2 Center => new Vec2(MinX + Width / 2, MinY + Height / 2);

        public bool Contains(Vec2 p) => p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY;

        /// <summary>True if the two rects overlap (touching edges don't count).</summary>
        public bool Intersects(Rect o) => MinX < o.MaxX && o.MinX < MaxX && MinY < o.MaxY && o.MinY < MaxY;

        public bool Equals(Rect o) => MinX == o.MinX && MinY == o.MinY && Width == o.Width && Height == o.Height;
        public override bool Equals(object obj) => obj is Rect o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(MinX, MinY, Width, Height);
        public static bool operator ==(Rect a, Rect b) => a.Equals(b);
        public static bool operator !=(Rect a, Rect b) => !a.Equals(b);
        public override string ToString() => $"Rect({MinX}, {MinY}, {Width}, {Height})";
    }
}
