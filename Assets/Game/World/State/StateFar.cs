using System;
using System.Collections.Generic;
using System.Threading;
using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: the whole of Solara State as low-poly terrain - 160 m cells coloured by ground cover, the coast, the
    /// mountains with their snow, the lakes, the towns as grey patches and the highways as ribbons - always drawn, so
    /// a pilot at altitude sees the whole region below. It is cut into 5 km blocks (one mesh each); the cells of a
    /// chunk the streamer has loaded in detail are left out (only the block's triangle list changes, the vertices stay).
    /// The heights are worked out once on a worker thread at boot (about 80 thousand samples).
    /// </summary>
    public sealed class StateFar
    {
        public const int CellsPerChunk = 4;                       // 160 m cells
        public const int Pad = 32;                                // cells beyond the state on every side (5 km)
        public const int BlockChunks = 8;                         // a block is 8 × 8 chunks
        const int BC = BlockChunks * CellsPerChunk;              // cells per block side
        public static readonly int CellsX = SolaraFrame.ChunkCols * CellsPerChunk + Pad * 2;
        public static readonly int CellsY = SolaraFrame.ChunkRows * CellsPerChunk + Pad * 2;
        public static readonly int BlocksX = (CellsX + BC - 1) / BC, BlocksY = (CellsY + BC - 1) / BC;

        readonly Transform root;
        float[] heights;          // (CellsX + 1) × (CellsY + 1)
        Color32[] colours;
        volatile bool ready;
        bool built;
        readonly bool[] loadedChunk = new bool[SolaraFrame.ChunkCols * SolaraFrame.ChunkRows];
        readonly bool[] dirty = new bool[BlocksX * BlocksY];
        readonly Mesh[] meshes = new Mesh[BlocksX * BlocksY];
        readonly List<int> tris = new List<int>(BC * BC * 6);
        readonly List<int> roadTris = new List<int>(4096);
        readonly List<int>[] roadChunk;            // per block: the chunk each road quad lies in
        int dirtyCount;
        public int BlocksBuilt { get; private set; }
        public bool Ready => ready;
        public float BuildSeconds { get; private set; }

        public StateFar(Transform parent)
        {
            root = new GameObject("FarState").transform;
            root.SetParent(parent, false);
            roadChunk = new List<int>[BlocksX * BlocksY];
            var t = new Thread(() =>
            {
                try { Compute(); }
                catch (Exception e) { CrashGuard.Capture("[NG State] far terrain: " + e.Message, e.StackTrace, LogType.Exception); }
            }) { IsBackground = true, Name = "NG State far", Priority = System.Threading.ThreadPriority.BelowNormal };
            try { t.Start(); } catch (Exception) { Compute(); }
        }

        /// <summary>Geo km of far vertex (i, j) (j = 0 at the north).</summary>
        static double VX(int i) => SolaraFrame.WestKm + (i - Pad) * 0.16;
        static double VY(int j) => SolaraFrame.NorthKm - (j - Pad) * 0.16;

        void Compute()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int nx = CellsX + 1, ny = CellsY + 1;
            var h = new float[nx * ny];
            var c = new Color32[nx * ny];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    double x = VX(i), y = VY(j);
                    bool ocean = OpenOcean(x, y);   // round 11: the pad beyond the sea-side polygon is ocean too
                    double hh = ocean ? -30.0 : SolaraShape.Height(x, y);
                    h[j * nx + i] = (float)hh - 1.5f;
                    c[j * nx + i] = ocean ? new Color32(120, 110, 90, 255) : Colour(x, y, hh);
                }
            heights = h; colours = c;
            ComputeOuter();
            BuildSeconds = (float)clock.Elapsed.TotalSeconds;
            ready = true;
        }

        /// <summary>Round 11: open sea beyond the sea-side polygon's box (west of it, south of the coast, north-west).</summary>
        static bool OpenOcean(double x, double y) => x < -9.0 || (y < -21.0 && x < 15.6) || (x < -6.0 && y > 18.5);

        static Color32 Colour(double x, double y, double h)
        {
            if (SolaraShape.OutOfState(x, y)) return Shade(h > 900 ? new Color(0.72f, 0.7f, 0.66f) : new Color(0.86f, 0.76f, 0.6f), h);
            var w = SolaraShape.WaterAt(x, y);
            if (w != null) return new Color32(120, 110, 90, 255);
            var t = SolaraTowns.At(x, y);
            if (t != null)
            {
                switch (t.Kind)
                {
                    case TownKind.Downtown: case TownKind.Industrial: case TownKind.Hood: return new Color32(150, 146, 142, 255);
                    case TownKind.DesertTown: return new Color32(220, 200, 170, 255);
                    default: return new Color32(170, 168, 140, 255);
                }
            }
            var bio = SolaraShape.BiomeAt(x, y, h);
            Color col;
            switch (bio)
            {
                case StateBiome.Beach: col = new Color(1f, 0.92f, 0.72f); break;
                case StateBiome.Redwood: col = new Color(0.18f, 0.3f, 0.15f); break;
                case StateBiome.Pine: col = new Color(0.28f, 0.4f, 0.22f); break;
                case StateBiome.Oak: col = new Color(0.58f, 0.6f, 0.34f); break;
                case StateBiome.GoldenHills: col = new Color(0.98f, 0.84f, 0.54f); break;
                case StateBiome.Chaparral: col = new Color(0.66f, 0.66f, 0.42f); break;
                case StateBiome.Marsh: col = new Color(0.55f, 0.64f, 0.4f); break;
                case StateBiome.Desert: col = new Color(0.98f, 0.86f, 0.66f); break;
                case StateBiome.DesertRange: col = new Color(0.8f, 0.6f, 0.45f); break;
                case StateBiome.SaltFlat: col = new Color(0.97f, 0.96f, 0.92f); break;
                case StateBiome.Granite: col = new Color(0.72f, 0.71f, 0.68f); break;
                case StateBiome.Snow: col = new Color(1f, 1f, 1f); break;
                case StateBiome.Farmland:
                {
                    int fx = (int)Math.Floor(x / 0.16), fy = (int)Math.Floor(y / 0.16);
                    double f = Geo.Hash(fx, fy, 77);
                    col = f < 0.25 ? new Color(0.53f, 0.7f, 0.3f) : f < 0.45 ? new Color(0.97f, 0.85f, 0.48f) : f < 0.6 ? new Color(0.6f, 0.47f, 0.36f) : f < 0.85 ? new Color(0.42f, 0.52f, 0.28f) : new Color(0.7f, 0.66f, 0.42f);
                    break;
                }
                default: col = new Color(0.7f, 0.68f, 0.5f); break;
            }
            return Shade(col, h);
        }

        static Color32 Shade(Color c, double h) => StateMeshData.Col(c.r, c.g, c.b);

        public void SetLoaded(int cx, int cy, bool on)
        {
            int i = cy * SolaraFrame.ChunkCols + cx;
            if (i < 0 || i >= loadedChunk.Length || loadedChunk[i] == on) return;
            loadedChunk[i] = on;
            int bx = (cx * CellsPerChunk + Pad) / BC, by = (cy * CellsPerChunk + Pad) / BC;
            if (bx >= 0 && by >= 0 && bx < BlocksX && by < BlocksY && !dirty[by * BlocksX + bx]) { dirty[by * BlocksX + bx] = true; dirtyCount++; }
        }

        /// <summary>Main thread: builds the blocks once the heights are in, then refreshes blocks whose loaded chunks changed.</summary>
        public void Tick()
        {
            if (!ready) return;
            if (!built) { BuildAll(); return; }
            if (dirtyCount == 0) return;
            for (int b = 0; b < dirty.Length; b++)
            {
                if (!dirty[b]) continue;
                dirty[b] = false;
                Triangles(b % BlocksX, b / BlocksX);
            }
            dirtyCount = 0;
        }

        /// <summary>Waits for the heights (editor renders) and builds everything now.</summary>
        public void BuildNow()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!ready && clock.Elapsed.TotalSeconds < 120) Thread.Sleep(10);
            unbudgeted = true;   // round 11: all of it now, not a slice a frame
            Tick();
            Tick();
            unbudgeted = false;
        }

        /// <summary>Round 11 (phase 18): the first build is spread over frames, this many main-thread milliseconds each
        /// (it was one long frame of all the blocks and the outer ring when the heights came in after boot).</summary>
        public float BuildBudgetMs = 4f;
        int buildNext;
        bool unbudgeted;
        /// <summary>Frames the first build took, and its longest slice (ms): the smoke and the perf notes.</summary>
        public int BuildFrames { get; private set; }
        public float WorstBuildMs { get; private set; }

        void BuildAll()
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            long limit = (long)(BuildBudgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            BuildFrames++;
            var mat = CityAtlas.Terrain;
            var mats = new[] { mat, CityAtlas.Ground };
            var verts = new List<Vector3>((BC + 1) * (BC + 1));
            var norms = new List<Vector3>((BC + 1) * (BC + 1));
            var uvs = new List<Vector3>((BC + 1) * (BC + 1));
            var cols = new List<Color32>((BC + 1) * (BC + 1));
            int nx = CellsX + 1;
            for (int bi = buildNext; bi < BlocksX * BlocksY; bi++)
                {
                    int bx = bi % BlocksX, by = bi / BlocksX;
                    verts.Clear(); norms.Clear(); uvs.Clear(); cols.Clear();
                    int i0 = bx * BC, j0 = by * BC;
                    var origin = StateChunkBuilder.U(VX(i0 + BC / 2), VY(j0 + BC / 2), 0);
                    for (int j = 0; j <= BC; j++)
                        for (int i = 0; i <= BC; i++)
                        {
                            int gi = Math.Min(CellsX, i0 + i), gj = Math.Min(CellsY, j0 + j);
                            float h = heights[gj * nx + gi];
                            var p = StateChunkBuilder.U(VX(gi), VY(gj), h);
                            verts.Add(p - origin);
                            float hl = heights[gj * nx + Math.Max(0, gi - 1)], hr = heights[gj * nx + Math.Min(CellsX, gi + 1)];
                            float hu = heights[Math.Max(0, gj - 1) * nx + gi], hd = heights[Math.Min(CellsY, gj + 1) * nx + gi];
                            norms.Add(new Vector3((hr - hl) / 320f, 1f, -(hd - hu) / 320f).normalized);
                            uvs.Add(new Vector3(p.x / 24f, p.z / 24f, 5));
                            cols.Add(colours[gj * nx + gi]);
                        }
                    // Highways as ribbons on top (seen from the air).
                    int b = by * BlocksX + bx;
                    roadChunk[b] = new List<int>();
                    var roadStart = verts.Count;
                    FarRoads(i0, j0, origin, verts, norms, uvs, cols, roadChunk[b]);
                    var mesh = new Mesh { name = "state.far" };
                    if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                    mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetColors(cols);
                    mesh.subMeshCount = 2;
                    meshes[b] = mesh;
                    farRoadStart[b] = roadStart;
                    var go = new GameObject("FarBlock");
                    go.transform.SetParent(root, false);
                    go.transform.localPosition = origin;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = true;
                    Triangles(bx, by);
                    mesh.RecalculateBounds();
                    BlocksBuilt++;
                    buildNext = bi + 1;
                    if (!unbudgeted && System.Diagnostics.Stopwatch.GetTimestamp() - start > limit) { NoteSlice(start); return; }
                }
            if (buildNext >= BlocksX * BlocksY && !built)
            {
                if (!unbudgeted && System.Diagnostics.Stopwatch.GetTimestamp() - start > limit / 2) { NoteSlice(start); return; }   // the outer ring gets a frame of its own
                built = true;
                BuildOuter();
            }
            NoteSlice(start);
        }

        void NoteSlice(long start)
        {
            float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000f / System.Diagnostics.Stopwatch.Frequency;
            if (ms > WorstBuildMs) WorstBuildMs = ms;
        }

        readonly Dictionary<int, int> farRoadStart = new Dictionary<int, int>();

        void FarRoads(int i0, int j0, Vector3 origin, List<Vector3> v, List<Vector3> n, List<Vector3> uv, List<Color32> c, List<int> chunkOf)
        {
            double xa = VX(i0), xb = VX(i0 + BC), yb = VY(j0), ya = VY(j0 + BC);
            var grey = new Color32(255, 255, 255, 255);
            foreach (var r in SolaraRoads.Net.Roads)
            {
                if (r.Kind == StateRoadKind.Road || r.Dawnline) continue;
                var l = r.Line;
                if (l.MaxX < xa || l.MinX > xb || l.MaxY < ya || l.MinY > yb) continue;
                double step = 0.08, hw = r.HalfWidth * 1.3;
                for (double s = 0; s < l.Length; s += step)
                {
                    double s1 = Math.Min(l.Length, s + step);
                    var mid = l.At((s + s1) * 0.5, out _);
                    if (mid.X < xa || mid.X >= xb || mid.Y < ya || mid.Y >= yb) continue;
                    if (SolaraFrame.InPortAuroraKm(mid.X, mid.Y)) continue;
                    var p0 = l.At(s, out var d0); var p1 = l.At(s1, out var d1);
                    Vector3 E(Vec2 p, Vec2 d, double side, double sAt)
                    {
                        double x = p.X - d.Y * side, y = p.Y + d.X * side;
                        double deck = r.DeckAt(sAt);
                        // Round 11: sit on the far mesh's own surface (its 160 m triangles), not the true height - over
                        // ridges the true height floated the ribbon in the air, in valleys it sank under the terrain.
                        double h = double.IsNaN(deck) ? GridHeight(x, y) + 2.0 : deck;
                        return StateChunkBuilder.U(x, y, h) - origin;
                    }
                    int k = v.Count;
                    v.Add(E(p0, d0, hw, s)); v.Add(E(p1, d1, hw, s1)); v.Add(E(p1, d1, -hw, s1)); v.Add(E(p0, d0, -hw, s));
                    for (int q = 0; q < 4; q++) { n.Add(Vector3.up); uv.Add(new Vector3(v[k + q].x / 6f, v[k + q].z / 6f, 0)); c.Add(grey); }
                    int cx = (int)Math.Floor((mid.X - SolaraFrame.WestKm) * 100.0 / StateChunk.N), cy = (int)Math.Floor((SolaraFrame.NorthKm - mid.Y) * 100.0 / StateChunk.N);
                    chunkOf.Add(SolaraTiles.ValidChunk(cx, cy) ? cy * SolaraFrame.ChunkCols + cx : -1);
                }
            }
        }

        /// <summary>Round 11: the far mesh's height at a geo point (the same triangle split as <see cref="Triangles"/>).</summary>
        double GridHeight(double x, double y)
        {
            int nx = CellsX + 1;
            double fi = (x - VX(0)) / 0.16, fj = (VY(0) - y) / 0.16;
            int i = Math.Max(0, Math.Min(CellsX - 1, (int)Math.Floor(fi))), j = Math.Max(0, Math.Min(CellsY - 1, (int)Math.Floor(fj)));
            double fx = Math.Max(0, Math.Min(1, fi - i)), fy = Math.Max(0, Math.Min(1, fj - j));
            double ha = heights[j * nx + i], hb = heights[j * nx + i + 1], hd = heights[(j + 1) * nx + i], hc = heights[(j + 1) * nx + i + 1];
            return fx >= fy ? ha + (hb - ha) * fx + (hc - hb) * fy : ha + (hd - ha) * fy + (hc - hd) * fx;
        }

        // MARK: Round 11 - the land and sea beyond the far terrain

        GameObject outer;
        /// <summary>Round 11: the out-of-state ring is drawn (only from high up; the haze hides it otherwise).</summary>
        public bool OuterShown => outer != null && outer.activeSelf;

        /// <summary>
        /// A coarse ring (2 km cells, one mesh) of land and sea out to 60 km beyond the far terrain, so a view from high up
        /// never runs off the edge of the world into the bare sky colour. The ocean side sits under the sea plane.
        /// </summary>
        const double OuterCell = 2.0, OuterReach = 60.0;
        float[] outerH;
        Color32[] outerC;
        int outerNx, outerNy;

        /// <summary>Worker thread: the ring's heights and colours (about 7 thousand samples).</summary>
        void ComputeOuter()
        {
            double ixa = VX(0), ixb = VX(CellsX), iyb = VY(0), iya = VY(CellsY);
            int nx = (int)Math.Ceiling((ixb - ixa + 2 * OuterReach) / OuterCell) + 1, ny = (int)Math.Ceiling((iyb - iya + 2 * OuterReach) / OuterCell) + 1;
            double ox = ixa - OuterReach, oy = iyb + OuterReach;
            var hs = new float[nx * ny]; var cs = new Color32[nx * ny];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    double x = ox + i * OuterCell, y = oy - j * OuterCell;
                    // The Sundown Ocean runs on past the sea-side polygon (west, and south of the coast); elsewhere
                    // the out-of-state land keeps its landform.
                    bool ocean = OpenOcean(x, y);
                    double h = ocean ? -30.0 : SolaraShape.Height(x, y);
                    hs[j * nx + i] = (float)h;
                    cs[j * nx + i] = ocean ? new Color32(120, 110, 90, 255) : Colour(x, y, h);
                }
            outerNx = nx; outerNy = ny; outerC = cs; outerH = hs;
        }

        void BuildOuter()
        {
            if (outerH == null) return;
            const double Cell = OuterCell, Reach = OuterReach;
            double ixa = VX(0), ixb = VX(CellsX), iyb = VY(0), iya = VY(CellsY);
            int nx = outerNx, ny = outerNy;
            double ox = ixa - Reach, oy = iyb + Reach;
            var verts = new List<Vector3>(nx * ny); var norms = new List<Vector3>(nx * ny);
            var uvs = new List<Vector3>(nx * ny); var cols = new List<Color32>(nx * ny);
            var origin = StateChunkBuilder.U((ixa + ixb) * 0.5, (iya + iyb) * 0.5, 0);
            var hs = outerH;
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    double x = ox + i * Cell, y = oy - j * Cell;
                    var p = StateChunkBuilder.U(x, y, hs[j * nx + i] - 4.0);
                    verts.Add(p - origin);
                    uvs.Add(new Vector3(p.x / 24f, p.z / 24f, 5));
                    cols.Add(outerC[j * nx + i]);
                }
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    float hl = hs[j * nx + Math.Max(0, i - 1)], hr = hs[j * nx + Math.Min(nx - 1, i + 1)];
                    float hu = hs[Math.Max(0, j - 1) * nx + i], hd = hs[Math.Min(ny - 1, j + 1) * nx + i];
                    norms.Add(new Vector3((hr - hl) / 4000f, 1f, -(hd - hu) / 4000f).normalized);
                }
            var t = new List<int>(nx * ny * 6);
            for (int j = 0; j < ny - 1; j++)
                for (int i = 0; i < nx - 1; i++)
                {
                    double cx = ox + (i + 0.5) * Cell, cy = oy - (j + 0.5) * Cell;
                    // Skip cells wholly inside the far terrain (keep a cell of overlap under its edge: no gap).
                    if (cx - Cell * 0.5 >= ixa && cx + Cell * 0.5 <= ixb && cy + Cell * 0.5 <= iyb && cy - Cell * 0.5 >= iya) continue;
                    int a = j * nx + i, b = a + 1, d = a + nx, c = d + 1;
                    t.Add(a); t.Add(b); t.Add(c);
                    t.Add(a); t.Add(c); t.Add(d);
                }
            var mesh = new Mesh { name = "state.outer" };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetColors(cols);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            outer = new GameObject("FarOuter");
            outer.transform.SetParent(root, false);
            outer.transform.localPosition = origin;
            outer.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = outer.AddComponent<MeshRenderer>();
            r.sharedMaterial = CityAtlas.Terrain;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Round 11: shows the outer ring only when the eye is high enough to see past the far terrain.</summary>
        public void ShowOuter(bool on)
        {
            if (outer != null && outer.activeSelf != on) outer.SetActive(on);
        }

        bool ChunkLoaded(int cell, int cellY)
        {
            int ci = cell - Pad, cj = cellY - Pad;
            if (ci < 0 || cj < 0) return false;
            int cx = ci / CellsPerChunk, cy = cj / CellsPerChunk;
            if (cx >= SolaraFrame.ChunkCols || cy >= SolaraFrame.ChunkRows) return false;
            return loadedChunk[cy * SolaraFrame.ChunkCols + cx];
        }

        /// <summary>The block's triangles: every cell except those under loaded chunks or inside Port Aurora.</summary>
        void Triangles(int bx, int by)
        {
            int b = by * BlocksX + bx;
            var mesh = meshes[b];
            if (mesh == null) return;
            tris.Clear();
            int i0 = bx * BC, j0 = by * BC;
            for (int j = 0; j < BC; j++)
                for (int i = 0; i < BC; i++)
                {
                    int gi = i0 + i, gj = j0 + j;
                    if (gi >= CellsX || gj >= CellsY) continue;
                    if (ChunkLoaded(gi, gj)) continue;
                    double cx = VX(gi) + 0.08, cy = VY(gj) - 0.08;
                    if (SolaraFrame.InPortAuroraKm(cx, cy)) continue;
                    int a = j * (BC + 1) + i, bb = a + 1, d = a + BC + 1, c = d + 1;
                    // Up-facing in Unity (geo east is -x): a (NW) → b (NE) → c (SE), a → c → d.
                    tris.Add(a); tris.Add(bb); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }
            mesh.SetTriangles(tris, 0, false);
            roadTris.Clear();
            var owners = roadChunk[b];
            int start = farRoadStart.TryGetValue(b, out var s0) ? s0 : 0;
            for (int q = 0; q < owners.Count; q++)
            {
                int key = owners[q];
                if (key >= 0 && loadedChunk[key]) continue;
                int k = start + q * 4;
                roadTris.Add(k); roadTris.Add(k + 1); roadTris.Add(k + 2);
                roadTris.Add(k); roadTris.Add(k + 2); roadTris.Add(k + 3);
            }
            mesh.SetTriangles(roadTris, 1, false);
        }
    }
}
