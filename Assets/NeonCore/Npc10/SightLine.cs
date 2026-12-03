using System;

namespace NeonCore
{
    /// <summary>
    /// Round 11 (phase 12): can one point see another past the city? A 3D segment from (`a`, height `ha`) to (`b`,
    /// height `hb`) - sim points across, world metres up - is marched in ~1.25 m steps. A step is blocked by a climb
    /// map block (a building, tower, container, wall or slab) that spans the line's height there; fences and poles are
    /// see-through and low walls only block what's below their top. Where nothing was registered on a Building tile
    /// (a builder left it out, or the tests' bare districts), the tile itself blocks. The ends are skipped by
    /// `skip` points so someone leaning on a wall still sees past it. Static, no allocation: safe per person per frame.
    /// </summary>
    public static class SightLine
    {
        /// <summary>Step along the line (sim points; 1.25 m).</summary>
        public const double Step = 16.0;
        /// <summary>Default end skip (sim points; 0.6 m).</summary>
        public const double EndSkip = 7.7;

        public static int Checks { get; private set; }
        public static int Blocked { get; private set; }

        /// <summary>True when nothing solid stands between the two points.</summary>
        public static bool Clear(Vec2 a, double ha, Vec2 b, double hb, District district, ClimbMap map, double skip = EndSkip)
        {
            Checks++;
            var d = b - a;
            double len = d.Length;
            if (len <= skip * 2 + 1) return true;
            int steps = Math.Max(1, (int)Math.Ceiling((len - skip * 2) / Step));
            bool boxes = map != null && map.Count > 0;
            for (int i = 0; i <= steps; i++)
            {
                double t = (skip + (len - skip * 2) * i / steps) / len;
                var p = a + d * t;
                double h = ha + (hb - ha) * t;
                bool any = false;
                if (boxes && map.BlockAt(p, h, out any) >= 0) { Blocked++; return false; }
                if (!any && district != null && district.Tile(p) == TileKind.Building) { Blocked++; return false; }
            }
            return true;
        }
    }
}
