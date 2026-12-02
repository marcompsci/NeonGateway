using NeonCore;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 movement: finds places in the climb map for the preview renders and the smoke run - a house or
    /// building face with open street in front of it, and two roofs with a gap to jump. Editor and test helpers: they
    /// walk every block (no use in the frame loop).
    /// </summary>
    public static class ClimbSpots
    {
        const double M = ClimbMap.M;

        static bool Open(District d, Vec2 p)
        {
            var k = d.Tile(p);
            return k == TileKind.Sidewalk || k == TileKind.Road || k == TileKind.Plaza || k == TileKind.Alley;
        }

        /// <summary>A face of a block (top between `minTop` and `maxTop` m) with open street `standOff` metres out
        /// from it, nearest to `near`. `start` is that street point, `heading` faces the wall.</summary>
        public static bool Wall(ClimbMap map, District d, double minTop, double maxTop, Vec2 near, double standOff,
                                out Vec2 start, out double heading, out int box, double maxFace = 1000)
        {
            start = Vec2.Zero; heading = 0; box = -1;
            double best = double.MaxValue;
            for (int i = 0; i < map.Slots; i++)
            {
                var b = map[i];
                if (!b.Live || b.Kind != ClimbKind.Building || b.Top < minTop || b.Top > maxTop || b.Bottom > 0.3) continue;
                var r = b.Area;
                for (int s = 0; s < 4; s++)
                {
                    Vec2 mid, n;
                    double width;
                    switch (s)
                    {
                        case 0: mid = new Vec2(r.Center.X, r.MinY); n = new Vec2(0, -1); width = r.Width; break;
                        case 1: mid = new Vec2(r.Center.X, r.MaxY); n = new Vec2(0, 1); width = r.Width; break;
                        case 2: mid = new Vec2(r.MinX, r.Center.Y); n = new Vec2(-1, 0); width = r.Height; break;
                        default: mid = new Vec2(r.MaxX, r.Center.Y); n = new Vec2(1, 0); width = r.Height; break;
                    }
                    if (width < 4 * M || width > maxFace * M) continue;
                    var q = mid + n * (standOff * M);
                    if (!Open(d, q) || !Open(d, mid + n * ((standOff + 2) * M))) continue;
                    if (map.SurfaceAt(q, 0.4, 0.2) > 0.5 || map.RoofAt(q) > 0.6) continue;
                    // Nothing else in between, and this face is the one a jump finds (its top the climb's top).
                    if (!map.Probe(q, n * -1, (standOff + 0.5) * M, map.SurfaceAt(q, 0.4, 0.2), 0.3, out var hit)) continue;
                    if (hit.Top < minTop || hit.Top > maxTop || hit.Kind != ClimbKind.Building) continue;
                    double dist = (q - near).Length;
                    if (dist >= best) continue;
                    best = dist;
                    start = q;
                    heading = System.Math.Atan2(-n.Y, -n.X);
                    box = hit.Box;
                }
            }
            return box >= 0;
        }

        /// <summary>Two roofs (tops `minTop`-`maxTop` m, within 2.5 m of each other) side by side with a gap of
        /// `minGap`-`maxGap` m, at least 4 m of shared frontage, nearest to `near`. `start` is 5 m back from A's edge.</summary>
        public static bool RoofGap(ClimbMap map, double minTop, double maxTop, double minGap, double maxGap, Vec2 near,
                                   out Vec2 start, out double heading, out int a, out int b)
        {
            start = Vec2.Zero; heading = 0; a = b = -1;
            double best = double.MaxValue;
            for (int i = 0; i < map.Slots; i++)
            {
                var A = map[i];
                if (!A.Live || A.Kind != ClimbKind.Building || A.Top < minTop || A.Top > maxTop) continue;
                for (int j = 0; j < map.Slots; j++)
                {
                    if (j == i) continue;
                    var B = map[j];
                    if (!B.Live || B.Kind != ClimbKind.Building || B.Top < minTop || B.Top > maxTop || System.Math.Abs(B.Top - A.Top) > 2.5) continue;
                    var ra = A.Area; var rb = B.Area;
                    for (int axis = 0; axis < 2; axis++)
                    {
                        double gap = axis == 0 ? rb.MinX - ra.MaxX : rb.MinY - ra.MaxY;
                        if (gap < minGap * M || gap > maxGap * M) continue;
                        double lo = axis == 0 ? System.Math.Max(ra.MinY, rb.MinY) : System.Math.Max(ra.MinX, rb.MinX);
                        double hi = axis == 0 ? System.Math.Min(ra.MaxY, rb.MaxY) : System.Math.Min(ra.MaxX, rb.MaxX);
                        if (hi - lo < 4 * M) continue;
                        double depthA = axis == 0 ? ra.Width : ra.Height;
                        if (depthA < 6 * M) continue;
                        double mid = (lo + hi) / 2;
                        var s = axis == 0 ? new Vec2(ra.MaxX - 5 * M, mid) : new Vec2(mid, ra.MaxY - 5 * M);
                        // The run-up must stand on A itself (no taller block on it).
                        if (map.SurfaceAt(s, A.Top + 0.1, 0.2) < A.Top - 0.01 || map.RoofAt(s) > A.Top + 0.01) continue;
                        double dist = (s - near).Length;
                        if (dist >= best) continue;
                        best = dist;
                        start = s;
                        heading = axis == 0 ? 0 : System.Math.PI / 2;
                        a = i; b = j;
                    }
                }
            }
            return a >= 0;
        }
    }
}
