using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a piece of climbable geometry is (decides which moves it allows).</summary>
    public enum ClimbKind : byte
    {
        /// <summary>A building mass: mantle, wall-run, climb (pipes, window ledges, balconies) up to <see cref="ClimbMap.MaxClimb"/>.</summary>
        Building,
        /// <summary>A low wall, kerb block or planter: vault over or step up.</summary>
        LowWall,
        /// <summary>A thin fence or railing: vault or hop over (never stood on).</summary>
        Fence,
        /// <summary>A shipping container or kiosk: mantle onto, walk along the top.</summary>
        Container,
        /// <summary>Something overhead (a tunnel slab, a canopy): slide under, stand on its top.</summary>
        Overhead,
        /// <summary>A post or pole: blocks, not climbable.</summary>
        Pole,
        /// <summary>Too tall to climb (a glass tower): blocks, its roof is still a surface.</summary>
        Tower,
    }

    /// <summary>An axis-aligned block in sim points (x, y) with a bottom and top in metres (world height).</summary>
    public struct ClimbBox
    {
        public Rect Area;
        public double Bottom, Top;
        public ClimbKind Kind;
        /// <summary>Who registered it (-1 = the district fallback, 0 = the main city, other = a streamed chunk).</summary>
        public int Owner;
        public bool Live;

        public bool Climbable => Kind == ClimbKind.Building || Kind == ClimbKind.Container;
        public bool Standable => Kind != ClimbKind.Fence && Kind != ClimbKind.Pole;
    }

    /// <summary>What a probe along the ground found: the nearest face of a block in the way.</summary>
    public struct ClimbHit
    {
        public int Box;
        /// <summary>Where the ray meets the face (sim points), and the face's outward normal (an axis).</summary>
        public Vec2 Edge, Normal;
        /// <summary>Distance to the face, and how deep the block is along the ray (sim points).</summary>
        public double Distance, Depth;
        public double Top, Bottom;
        public ClimbKind Kind;
        /// <summary>A parked car (not a box): `Box` is the vehicle index.</summary>
        public bool Car;
    }

    /// <summary>
    /// Round 9 movement (phase 13): the climbable world as a flat list of blocks in a spatial grid (5 m cells),
    /// registered by the world builders (Unity: every building, house, wall, container and slab the city builds) or
    /// derived from a <see cref="District"/>'s tiles when nothing was registered (the tests, and any tile the builders
    /// leave out). Heights are metres; positions are sim points. Queries never allocate.
    ///
    /// Streamed chunks: <see cref="Add"/> with a chunk id as the owner, <see cref="RemoveOwner"/> when the chunk unloads.
    /// </summary>
    public sealed class ClimbMap
    {
        public const double M = 12.8;
        /// <summary>Grid cell (sim points).</summary>
        public const double Cell = 64.0;
        /// <summary>The highest wall anyone climbs (metres).</summary>
        public const double MaxClimb = 24.0;

        /// <summary>The map the game's world builders fill (Unity sets it when a city is built).</summary>
        public static ClimbMap Current;

        readonly List<ClimbBox> boxes = new List<ClimbBox>(4096);
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>(4096);
        readonly Stack<int> free = new Stack<int>();
        /// <summary>Round 11: emptied grid cells' lists, reused (streamed chunks come and go without allocating).</summary>
        readonly Stack<List<int>> cellPool = new Stack<List<int>>();
        /// <summary>Visited marks for one query (a box can sit in several cells).</summary>
        int[] stamp = new int[4096];
        int stampNow;

        /// <summary>Ground height (metres) under a sim point: 0 by default; the game passes kerbs and hills.</summary>
        public Func<Vec2, double> Ground;

        public int Count { get; private set; }
        public int CountOf(int owner)
        {
            int n = 0;
            for (int i = 0; i < boxes.Count; i++) if (boxes[i].Live && boxes[i].Owner == owner) n++;
            return n;
        }

        public ClimbBox this[int i] => boxes[i];
        /// <summary>Slots in use or freed (index bound for walking every block: check <see cref="ClimbBox.Live"/>).</summary>
        public int Slots => boxes.Count;

        static long Key(int cx, int cy) => ((long)cx << 32) ^ (uint)cy;

        /// <summary>Adds a block (sim rect, metres). Returns its index.</summary>
        public int Add(Rect area, double bottom, double top, ClimbKind kind, int owner = 0)
        {
            if (!(area.Width > 0 && area.Height > 0 && top > bottom)) return -1;
            var b = new ClimbBox { Area = area, Bottom = bottom, Top = top, Kind = kind, Owner = owner, Live = true };
            int i;
            if (free.Count > 0) { i = free.Pop(); boxes[i] = b; }
            else { i = boxes.Count; boxes.Add(b); }
            if (stamp.Length < boxes.Count) Array.Resize(ref stamp, boxes.Count * 2);
            int x0 = (int)Math.Floor(area.MinX / Cell), x1 = (int)Math.Floor(area.MaxX / Cell);
            int y0 = (int)Math.Floor(area.MinY / Cell), y1 = (int)Math.Floor(area.MaxY / Cell);
            for (int cx = x0; cx <= x1; cx++)
                for (int cy = y0; cy <= y1; cy++)
                {
                    long k = Key(cx, cy);
                    if (!grid.TryGetValue(k, out var list)) grid[k] = list = cellPool.Count > 0 ? cellPool.Pop() : new List<int>(4);
                    list.Add(i);
                }
            Count++;
            return i;
        }

        /// <summary>Adds a block from a world-space box in metres (Unity x, y, z → sim x = x·12.8, sim y = z·12.8),
        /// classifying it from its shape.</summary>
        public int AddWorldBox(double minX, double minY, double minZ, double maxX, double maxY, double maxZ, int owner = 0)
        {
            var area = new Rect(minX * M, minZ * M, (maxX - minX) * M, (maxZ - minZ) * M);
            return Add(area, minY, maxY, Classify(maxX - minX, maxZ - minZ, minY, maxY), owner);
        }

        /// <summary>The kind a box is from its size (metres): the builders don't say, so its shape does.</summary>
        public static ClimbKind Classify(double w, double d, double bottom, double top)
        {
            double h = top - bottom, small = Math.Min(w, d), big = Math.Max(w, d);
            if (bottom > 0.6) return ClimbKind.Overhead;
            if (small < 0.9 && big < 0.9) return ClimbKind.Pole;
            if (small < 0.35) return h <= 1.4 ? ClimbKind.LowWall : ClimbKind.Fence;
            if (h <= 1.4) return ClimbKind.LowWall;
            if (h <= 3.4 && big <= 14) return ClimbKind.Container;
            if (h > MaxClimb) return ClimbKind.Tower;
            return ClimbKind.Building;
        }

        /// <summary>Removes every block a streamed chunk registered.</summary>
        public int RemoveOwner(int owner)
        {
            int n = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (!boxes[i].Live || boxes[i].Owner != owner) continue;
                Unlink(i);
                n++;
            }
            return n;
        }

        void Unlink(int i)
        {
            var b = boxes[i];
            int x0 = (int)Math.Floor(b.Area.MinX / Cell), x1 = (int)Math.Floor(b.Area.MaxX / Cell);
            int y0 = (int)Math.Floor(b.Area.MinY / Cell), y1 = (int)Math.Floor(b.Area.MaxY / Cell);
            for (int cx = x0; cx <= x1; cx++)
                for (int cy = y0; cy <= y1; cy++)
                {
                    long k = Key(cx, cy);
                    if (!grid.TryGetValue(k, out var list)) continue;
                    list.Remove(i);
                    if (list.Count == 0) { grid.Remove(k); cellPool.Push(list); }   // round 11: back to the pool
                }
            b.Live = false;
            boxes[i] = b;
            free.Push(i);
            Count--;
        }

        /// <summary>Grid cells in use (round 11: emptied cells go back to a pool).</summary>
        public int Cells => grid.Count;

        public void Clear()
        {
            boxes.Clear();
            grid.Clear();
            free.Clear();
            Count = 0;
        }

        // MARK: The district fallback

        /// <summary>Blocks for a district's solid tiles: buildings (a height from the tile, 7-15 m), containers (2.6 m),
        /// fences (a 2.4 m fence down the tile's middle). `buildings` false keeps only the fences (the city builder
        /// registered the real buildings and containers).</summary>
        public int AddDistrict(District d, bool buildings = true, int owner = -1)
        {
            int n = 0;
            double t = d.TileSize;
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    var tc = new TileCoord(c, r);
                    var k = d.Tile(tc);
                    var rect = d.RectOf(tc);
                    if (k == TileKind.Fence)
                    {
                        char lu = d.Landuse(tc);
                        if (lu == 's' || lu == 'm') continue;   // verges, not fences
                        bool ns = d.Tile(new TileCoord(c, r - 1)) == TileKind.Fence || d.Tile(new TileCoord(c, r + 1)) == TileKind.Fence;
                        var thin = ns ? new Rect(rect.Center.X - 0.5, rect.MinY, 1.0, t) : new Rect(rect.MinX, rect.Center.Y - 0.5, t, 1.0);
                        if (Add(thin, 0, 2.4, ClimbKind.Fence, owner) >= 0) n++;
                    }
                    else if (buildings && k == TileKind.Building)
                    {
                        double h = 7 + 8 * Hash(c, r);
                        if (Add(rect, 0, h, ClimbKind.Building, owner) >= 0) n++;
                    }
                    else if (buildings && k == TileKind.Container)
                    {
                        if (Add(rect, 0, 2.6, ClimbKind.Container, owner) >= 0) n++;
                    }
                }
            return n;
        }

        static double Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093 ^ b * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xFFFF) / 65535.0;
            }
        }

        // MARK: Queries (no allocation)

        double GroundAt(Vec2 p) => Ground != null ? Ground(p) : 0;

        /// <summary>The surface (metres) under a point that someone with feet at `feet` can stand on: the highest
        /// block top no more than `stepUp` above the feet, or the ground. `radius` (sim points) widens the footprint
        /// so a body half over a roof edge still stands on it.</summary>
        public double SurfaceAt(Vec2 p, double feet, double stepUp = 0.5, double radius = 0) => SurfaceAt(p, feet, stepUp, radius, out _);

        /// <summary>As above; `box` is the block stood on (-1 = the ground).</summary>
        public double SurfaceAt(Vec2 p, double feet, double stepUp, double radius, out int box)
        {
            box = -1;
            double best = GroundAt(p);
            double limit = feet + stepUp;
            int cx = (int)Math.Floor(p.X / Cell), cy = (int)Math.Floor(p.Y / Cell);
            if (!grid.TryGetValue(Key(cx, cy), out var list)) return best;
            for (int k = 0; k < list.Count; k++)
            {
                var b = boxes[list[k]];
                if (!b.Standable || b.Top > limit || b.Top <= best) continue;
                var a = b.Area;
                if (p.X < a.MinX - radius || p.X > a.MaxX + radius || p.Y < a.MinY - radius || p.Y > a.MaxY + radius) continue;
                best = b.Top;
                box = list[k];
            }
            return best;
        }

        /// <summary>The highest block top over a point whatever the height (for the camera and the far view).</summary>
        public double RoofAt(Vec2 p)
        {
            double best = GroundAt(p);
            int cx = (int)Math.Floor(p.X / Cell), cy = (int)Math.Floor(p.Y / Cell);
            if (!grid.TryGetValue(Key(cx, cy), out var list)) return best;
            for (int k = 0; k < list.Count; k++)
            {
                var b = boxes[list[k]];
                if (b.Top > best && b.Area.Contains(p)) best = b.Top;
            }
            return best;
        }

        /// <summary>Round 11 (sight lines): a solid block at point `p` that spans `height` (metres; fences and poles are
        /// see-through), or -1. `any`: some block (of any height) stands on `p`. No allocation.</summary>
        public int BlockAt(Vec2 p, double height, out bool any)
        {
            any = false;
            int cx = (int)Math.Floor(p.X / Cell), cy = (int)Math.Floor(p.Y / Cell);
            if (!grid.TryGetValue(Key(cx, cy), out var list)) return -1;
            for (int k = 0; k < list.Count; k++)
            {
                var b = boxes[list[k]];
                if (!b.Live || !b.Area.Contains(p)) continue;
                any = true;
                if (b.Kind == ClimbKind.Fence || b.Kind == ClimbKind.Pole) continue;
                if (height >= b.Bottom && height < b.Top) return list[k];
            }
            return -1;
        }

        /// <summary>Pushes a body (circle `radius`, feet at `feet`, `tall` metres high) out of every block that is a
        /// wall at that height (its top above the feet + `stepUp`, its bottom below the head). Returns true on contact;
        /// `normal` is the last push direction. Velocity into the wall is removed.</summary>
        public bool Resolve(ref VehicleState s, double radius, double feet, double tall, double stepUp, out Vec2 normal, out int hitBox)
        {
            normal = Vec2.Zero;
            hitBox = -1;
            bool hit = false;
            int x0 = (int)Math.Floor((s.Position.X - radius) / Cell), x1 = (int)Math.Floor((s.Position.X + radius) / Cell);
            int y0 = (int)Math.Floor((s.Position.Y - radius) / Cell), y1 = (int)Math.Floor((s.Position.Y + radius) / Cell);
            NextStamp();
            for (int cx = x0; cx <= x1; cx++)
                for (int cy = y0; cy <= y1; cy++)
                {
                    if (!grid.TryGetValue(Key(cx, cy), out var list)) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int i = list[k];
                        if (stamp[i] == stampNow) continue;
                        stamp[i] = stampNow;
                        var b = boxes[i];
                        if (b.Kind == ClimbKind.Pole || b.Top <= feet + stepUp || b.Bottom >= feet + tall) continue;
                        var r = b.Area;
                        var closest = new Vec2(Math.Min(Math.Max(s.Position.X, r.MinX), r.MaxX), Math.Min(Math.Max(s.Position.Y, r.MinY), r.MaxY));
                        var delta = s.Position - closest;
                        double dist = delta.Length;
                        if (!(dist < radius)) continue;
                        Vec2 n;
                        if (dist < 1e-6)
                        {
                            // Inside: out along the shortest side.
                            double l = s.Position.X - r.MinX, rr = r.MaxX - s.Position.X, dn = s.Position.Y - r.MinY, up = r.MaxY - s.Position.Y;
                            double m = Math.Min(Math.Min(l, rr), Math.Min(dn, up));
                            if (m == l) { n = new Vec2(-1, 0); s.Position = new Vec2(r.MinX - radius, s.Position.Y); }
                            else if (m == rr) { n = new Vec2(1, 0); s.Position = new Vec2(r.MaxX + radius, s.Position.Y); }
                            else if (m == dn) { n = new Vec2(0, -1); s.Position = new Vec2(s.Position.X, r.MinY - radius); }
                            else { n = new Vec2(0, 1); s.Position = new Vec2(s.Position.X, r.MaxY + radius); }
                        }
                        else
                        {
                            n = delta * (1 / dist);
                            s.Position = closest + n * radius;
                        }
                        double into = s.Velocity.Dot(n);
                        if (into < 0) s.Velocity = s.Velocity - n * into;
                        normal = n;
                        hitBox = i;
                        hit = true;
                    }
                }
            return hit;
        }

        void NextStamp()
        {
            stampNow++;
            if (stampNow == int.MaxValue) { Array.Clear(stamp, 0, stamp.Length); stampNow = 1; }
        }

        /// <summary>The nearest block face along a ray from `from` (unit `dir`, up to `reach` sim points) that stands
        /// higher than `feet` + `minRise` or hangs low enough to slide under (bottom below feet + 1.7 m). Fills `hit`.</summary>
        public bool Probe(Vec2 from, Vec2 dir, double reach, double feet, double minRise, out ClimbHit hit)
        {
            hit = default;
            hit.Box = -1;
            double best = reach;
            var end = from + dir * reach;
            int x0 = (int)Math.Floor(Math.Min(from.X, end.X) / Cell), x1 = (int)Math.Floor(Math.Max(from.X, end.X) / Cell);
            int y0 = (int)Math.Floor(Math.Min(from.Y, end.Y) / Cell), y1 = (int)Math.Floor(Math.Max(from.Y, end.Y) / Cell);
            NextStamp();
            bool found = false;
            for (int cx = x0; cx <= x1; cx++)
                for (int cy = y0; cy <= y1; cy++)
                {
                    if (!grid.TryGetValue(Key(cx, cy), out var list)) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int i = list[k];
                        if (stamp[i] == stampNow) continue;
                        stamp[i] = stampNow;
                        var b = boxes[i];
                        bool wall = b.Top > feet + minRise && b.Bottom < feet + 0.3;
                        bool over = b.Bottom >= feet + 0.3 && b.Bottom < feet + 1.75;
                        if (!wall && !over) continue;
                        if (!RaySlab(from, dir, b.Area, out double tIn, out double tOut, out var n)) continue;
                        if (tIn < -2) continue;   // a block we already stand against counts (tIn a hair below 0)
                        // Nearest face wins; on a shared face (a roof and its parapet) the taller block.
                        double at = Math.Max(0, tIn);
                        if (!(at < best - 0.01 || found && Math.Abs(at - best) <= 0.01 && b.Top > hit.Top)) continue;
                        best = Math.Max(0, tIn);
                        hit.Box = i;
                        hit.Distance = best;
                        hit.Depth = tOut - Math.Max(0, tIn);
                        hit.Edge = from + dir * best;
                        hit.Normal = n;
                        hit.Top = b.Top;
                        hit.Bottom = b.Bottom;
                        hit.Kind = b.Kind;
                        hit.Car = false;
                        found = true;
                    }
                }
            return found;
        }

        /// <summary>Ray against an axis-aligned rect: entry and exit distance and the entry face's normal.</summary>
        static bool RaySlab(Vec2 o, Vec2 d, Rect r, out double tIn, out double tOut, out Vec2 n)
        {
            tIn = double.NegativeInfinity; tOut = double.PositiveInfinity; n = Vec2.Zero;
            if (Math.Abs(d.X) < 1e-9) { if (o.X < r.MinX || o.X > r.MaxX) return false; }
            else
            {
                double a = (r.MinX - o.X) / d.X, b = (r.MaxX - o.X) / d.X;
                var na = new Vec2(d.X > 0 ? -1 : 1, 0);
                if (a > b) { double t = a; a = b; b = t; }
                if (a > tIn) { tIn = a; n = na; }
                if (b < tOut) tOut = b;
            }
            if (Math.Abs(d.Y) < 1e-9) { if (o.Y < r.MinY || o.Y > r.MaxY) return false; }
            else
            {
                double a = (r.MinY - o.Y) / d.Y, b = (r.MaxY - o.Y) / d.Y;
                var na = new Vec2(0, d.Y > 0 ? -1 : 1);
                if (a > b) { double t = a; a = b; b = t; }
                if (a > tIn) { tIn = a; n = na; }
                if (b < tOut) tOut = b;
            }
            return tOut >= Math.Max(tIn, 0) && tOut > 0;
        }

        /// <summary>How far along a wall face (sim points) a body can move sideways from `p` on box `i`'s face with
        /// outward normal `normal`: the face's extent either side, less `margin`.</summary>
        public void FaceSpan(int i, Vec2 p, Vec2 normal, double margin, out double left, out double right)
        {
            var r = boxes[i].Area;
            // Facing the wall (-normal), the right hand points along RightOf(normal) = (-n.y, n.x).
            var rt = RightOf(normal);
            if (Math.Abs(normal.X) > 0.5)
            {
                double toMax = r.MaxY - p.Y - margin, toMin = p.Y - r.MinY - margin;
                if (rt.Y > 0) { right = toMax; left = toMin; } else { right = toMin; left = toMax; }
            }
            else
            {
                double toMax = r.MaxX - p.X - margin, toMin = p.X - r.MinX - margin;
                if (rt.X > 0) { right = toMax; left = toMin; } else { right = toMin; left = toMax; }
            }
        }

        /// <summary>Facing a wall with outward normal `n`, the direction of the right hand.</summary>
        public static Vec2 RightOf(Vec2 n) => new Vec2(-n.Y, n.X);
    }
}
