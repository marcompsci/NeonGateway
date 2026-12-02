using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: turns one generated <see cref="StateChunk"/> (640 m of Solara State) into mesh data on the world's
    /// worker thread: the ground on 20 m cells coloured by what covers it (golden hills, oak, redwoods, pine, granite
    /// and snow, the valley's fields and orchards, desert sand, beaches), the roads as smooth ribbons along their
    /// centre lines with lane markings (bridge decks over water), town streets and sidewalks tile by tile, buildings
    /// from the tile map styled by the town around them, trees, fences, wrecks, the content sites' dressing and the
    /// landmarks. Pure data: no Unity objects are touched here.
    /// </summary>
    public sealed partial class StateChunkBuilder
    {
        // Ground atlas cells (CityAtlas): asphalt 0, patched 1, sidewalk 2, pavers 3, sand 4, dry grass 5, lawn 6, quay 9,
        // roof membrane 10, clay 11, shingle 12, lot asphalt 13.
        const int Asphalt = 0, Patched = 1, SidewalkCell = 2, Pavers = 3, SandCell = 4, DryGrass = 5, Lawn = 6, RoofMembrane = 10, Clay = 11, Shingle = 12, LotAsphalt = 13;
        // Facade cells (index, width, height).
        static readonly (int i, float w, float h) Clapboard = (0, 2.4f, 3.4f), Stucco = (2, 3.6f, 3.2f), StuccoArched = (3, 3.6f, 3.4f),
            StuccoPlain = (4, 3.6f, 3.2f), Arcade = (5, 3.2f, 3.4f), Curtain = (6, 1.5f, 3.8f), Deco = (7, 2.0f, 3.6f), Brick = (8, 3.0f, 3.8f),
            Concrete = (9, 3.0f, 3.2f), Shopfront = (10, 5.0f, 4.5f), Motel = (12, 4.0f, 3.0f), Corrugated = (13, 4.0f, 4.0f), Board = (15, 3.0f, 3.0f);

        readonly List<(int road, int seg)> segs = new List<(int, int)>();
        readonly bool[] owned = new bool[StateChunk.N * StateChunk.N];
        readonly bool[] used = new bool[StateChunk.N * StateChunk.N];
        /// <summary>Round 10 fix: tiles of this chunk that lie inside Port Aurora. The city builder draws those; the
        /// chunk marks them Building so nothing reads them as open ground, and the builder must draw nothing there
        /// (before this, state buildings were drawn over Port Aurora's streets near the chunk edges).</summary>
        readonly bool[] pa = new bool[StateChunk.N * StateChunk.N];
        bool anyPa;
        readonly int[] siteOf = new int[StateChunk.N * StateChunk.N];
        StateChunk ch;
        StateMeshData m;
        double x0Km, y0Km;   // the chunk's north-west corner in geo km

        /// <summary>Detail: 2 = full (trees everywhere), 1 = mid (a third of the trees), 0 = far (no trees or props).</summary>
        public int Detail = 2;

        public static Vector3 U(double xKm, double yKm, double h) => new Vector3((float)(-xKm * 1000.0), (float)h, (float)(-yKm * 1000.0));

        /// <summary>Unity centre of chunk (cx, cy) at sea level.</summary>
        public static Vector3 ChunkCentre(int cx, int cy) =>
            U(SolaraFrame.WestKm + (cx * StateChunk.N + StateChunk.N * 0.5) / 100.0, SolaraFrame.NorthKm - (cy * StateChunk.N + StateChunk.N * 0.5) / 100.0, 0);

        double GX(int gc) => SolaraFrame.WestKm + gc / 100.0;
        double GY(int gr) => SolaraFrame.NorthKm - gr / 100.0;

        /// <summary>Terrain height at a geo point inside (or near) the chunk.</summary>
        double H(double xKm, double yKm)
        {
            double lc = (xKm - x0Km) * 100.0, lr = (y0Km - yKm) * 100.0;
            if (lc >= 0 && lr >= 0 && lc <= StateChunk.N && lr <= StateChunk.N) return ch.HeightAt(lc, lr);
            return SolaraTiles.Instance.TerrainHeight(xKm, yKm);
        }

        Vector3 P(double xKm, double yKm, double lift = 0) => U(xKm, yKm, H(xKm, yKm) + lift);

        public void Build(StateChunk chunk, StateMeshData data)
        {
            ch = chunk; m = data;
            m.Clear();
            m.Origin = ChunkCentre(ch.CX, ch.CY);
            m.Key = ch.CY * SolaraFrame.ChunkCols + ch.CX;
            x0Km = GX(ch.Col0); y0Km = GY(ch.Row0);
            Array.Clear(owned, 0, owned.Length);
            Array.Clear(used, 0, used.Length);
            for (int i = 0; i < siteOf.Length; i++) siteOf[i] = -1;
            anyPa = false;
            for (int lr = 0; lr < StateChunk.N; lr++)
                for (int lc = 0; lc < StateChunk.N; lc++)
                {
                    var s = SolaraFrame.SimOfGeo(ch.Col0 + lc, ch.Row0 + lr);
                    bool inside = SolaraFrame.InPortAurora(s.Col, s.Row);
                    pa[lr * StateChunk.N + lc] = inside;
                    anyPa |= inside;
                }
            MarkSites();
            Terrain();
            Water();
            Roads();
            TileSurfaces();
            Buildings();
            Fences();
            if (Detail > 0) { Trees(); SiteDressing(); }
            Landmarks();
        }

        // MARK: Terrain

        static Color32 C(float r, float g, float b, float a = 1f) => StateMeshData.Col(r, g, b, a);

        void Terrain()
        {
            const int HN = StateChunk.HN;
            var nrm = new Vector3[HN * HN];
            for (int j = 0; j < HN; j++)
                for (int i = 0; i < HN; i++)
                {
                    float hl = ch.Heights[j * HN + Math.Max(0, i - 1)], hr = ch.Heights[j * HN + Math.Min(HN - 1, i + 1)];
                    float hu = ch.Heights[Math.Max(0, j - 1) * HN + i], hd = ch.Heights[Math.Min(HN - 1, j + 1) * HN + i];
                    float dx = (i > 0 && i < HN - 1) ? 40f : 20f, dz = (j > 0 && j < HN - 1) ? 40f : 20f;
                    // Geo east is Unity -x, geo south is Unity +z.
                    nrm[j * HN + i] = new Vector3((hr - hl) / dx, 1f, -(hd - hu) / dz).normalized;
                }
            for (int j = 0; j < HN - 1; j++)
                for (int i = 0; i < HN - 1; i++)
                {
                    int lc = i * 2, lr = j * 2;
                    var bio = ch.BiomeOf(lc, lr);
                    double gx = GX(ch.Col0 + lc), gy = GY(ch.Row0 + lr);
                    float h00 = ch.Heights[j * HN + i], h10 = ch.Heights[j * HN + i + 1], h01 = ch.Heights[(j + 1) * HN + i], h11 = ch.Heights[(j + 1) * HN + i + 1];
                    var a = U(gx, gy, h00); var b = U(gx + 0.02, gy, h10); var c = U(gx + 0.02, gy - 0.02, h11); var d = U(gx, gy - 0.02, h01);
                    if (anyPa && pa[lr * StateChunk.N + lc] && pa[lr * StateChunk.N + Math.Min(StateChunk.N - 1, lc + 1)]
                        && pa[Math.Min(StateChunk.N - 1, lr + 1) * StateChunk.N + lc]) continue;   // the city draws its own ground
                    int cell = CellOf(bio, ch.Tile(lc, lr));
                    var col = Colour(bio, gx + 0.01, gy - 0.01, (h00 + h11) * 0.5f, lc, lr);
                    float us = 1f / 24f;
                    Vector3 Uv(Vector3 p) => new Vector3(p.x * us, p.z * us, cell);
                    m.Quad(StateMeshData.Terrain, a, b, c, d, nrm[j * HN + i], nrm[j * HN + i + 1], nrm[(j + 1) * HN + i + 1], nrm[(j + 1) * HN + i],
                           Uv(a), Uv(b), Uv(c), Uv(d), Shade(col, h00, nrm[j * HN + i]), Shade(col, h10, nrm[j * HN + i + 1]),
                           Shade(col, h11, nrm[(j + 1) * HN + i + 1]), Shade(col, h01, nrm[(j + 1) * HN + i]));
                }
            // Skirts on the chunk's edges hide cracks against the far terrain and neighbours still loading.
            for (int k = 0; k < HN - 1; k++)
            {
                Skirt(k, 0, k + 1, 0); Skirt(k + 1, HN - 1, k, HN - 1);
                Skirt(0, k + 1, 0, k); Skirt(HN - 1, k, HN - 1, k + 1);
            }
        }

        void Skirt(int i0, int j0, int i1, int j1)
        {
            const int HN = StateChunk.HN;
            float h0 = ch.Heights[j0 * HN + i0], h1 = ch.Heights[j1 * HN + i1];
            var a = U(GX(ch.Col0 + i0 * 2), GY(ch.Row0 + j0 * 2), h0); var b = U(GX(ch.Col0 + i1 * 2), GY(ch.Row0 + j1 * 2), h1);
            var col = C(0.35f, 0.33f, 0.28f);
            var z = new Vector3(0, 0, DryGrass);
            m.Quad(StateMeshData.Terrain, a, b, b - new Vector3(0, 18, 0), a - new Vector3(0, 18, 0), z, z, z, z, col);
        }

        static int CellOf(StateBiome bio, TileKind k)
        {
            switch (bio)
            {
                case StateBiome.Beach: case StateBiome.Desert: case StateBiome.SaltFlat: case StateBiome.Ocean: case StateBiome.Bay: return SandCell;
                case StateBiome.Farmland: case StateBiome.Marsh: case StateBiome.Redwood: case StateBiome.Pine: return Lawn;
                default: return DryGrass;
            }
        }

        static Color32 Shade(Color32 c, float h, Vector3 n)
        {
            // Lit slopes facing the afternoon sun a touch warmer, steep faces a touch darker; haze up high.
            float steep = Mathf.Clamp01((1f - n.y) * 2.2f);
            float k = 1f - steep * 0.25f;
            return new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255);
        }

        Color32 Colour(StateBiome bio, double x, double y, float h, int lc, int lr)
        {
            float n = (float)Geo.Noise(x * 9, y * 9, 7), n2 = (float)Geo.Noise(x * 30, y * 30, 9);
            var town = Detail >= 0 ? SolaraTowns.At(x, y) : null;
            if (town != null && bio != StateBiome.Beach && bio != StateBiome.Desert)
            {
                if (town.Kind == TownKind.DesertTown) return C(0.95f, 0.82f, 0.62f);
                // Lawns, kept a little green.
                return Lerp(C(0.62f, 0.72f, 0.4f), C(0.48f, 0.6f, 0.32f), n2);
            }
            switch (bio)
            {
                case StateBiome.Ocean: case StateBiome.Bay: return C(0.55f, 0.5f, 0.42f);
                case StateBiome.Lake: case StateBiome.River: return C(0.45f, 0.42f, 0.36f);
                case StateBiome.Beach: return Lerp(C(1.02f, 0.93f, 0.74f), C(0.95f, 0.86f, 0.66f), n2);
                case StateBiome.Redwood: return Lerp(C(0.22f, 0.36f, 0.18f), C(0.3f, 0.42f, 0.22f), n);
                case StateBiome.Pine: return Lerp(C(0.34f, 0.46f, 0.26f), C(0.5f, 0.5f, 0.32f), n);
                case StateBiome.Oak: return Lerp(C(0.62f, 0.62f, 0.36f), C(0.48f, 0.54f, 0.3f), n2);
                case StateBiome.GoldenHills: return Lerp(C(1.02f, 0.88f, 0.56f), C(0.9f, 0.76f, 0.5f), n);
                case StateBiome.Chaparral: return Lerp(C(0.72f, 0.7f, 0.46f), C(0.58f, 0.6f, 0.38f), n);
                case StateBiome.Marsh: return Lerp(C(0.55f, 0.66f, 0.4f), C(0.7f, 0.68f, 0.42f), n2);
                case StateBiome.Desert: return Lerp(C(1.0f, 0.88f, 0.68f), C(0.93f, 0.78f, 0.58f), n);
                case StateBiome.DesertRange: return Lerp(C(0.84f, 0.62f, 0.46f), C(0.7f, 0.56f, 0.46f), n);
                case StateBiome.SaltFlat: return C(0.98f, 0.97f, 0.93f);
                case StateBiome.Granite: return Lerp(C(0.78f, 0.76f, 0.72f), C(0.62f, 0.62f, 0.6f), n2);
                case StateBiome.Snow: return C(1.0f, 1.0f, 1.02f);
                case StateBiome.Farmland:
                {
                    // 160 m fields: alfalfa, wheat, tilled earth, orchards, vineyards.
                    int fx = (int)Math.Floor(x / 0.16), fy = (int)Math.Floor(y / 0.16);
                    double f = Geo.Hash(fx, fy, 77);
                    if (f < 0.25) return Lerp(C(0.55f, 0.72f, 0.3f), C(0.5f, 0.66f, 0.28f), n2);
                    if (f < 0.45) return Lerp(C(1.0f, 0.88f, 0.5f), C(0.95f, 0.82f, 0.45f), n2);
                    if (f < 0.6) return Lerp(C(0.62f, 0.5f, 0.38f), C(0.56f, 0.44f, 0.34f), n2);
                    if (f < 0.85) return C(0.5f, 0.56f, 0.32f);   // orchard floor
                    return C(0.7f, 0.66f, 0.42f);                   // vineyard
                }
                default: return C(0.7f, 0.7f, 0.5f);
            }
        }

        static Color32 Lerp(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, Mathf.Clamp01(t));

        static bool OrchardAt(double x, double y)
        {
            int fx = (int)Math.Floor(x / 0.16), fy = (int)Math.Floor(y / 0.16);
            double f = Geo.Hash(fx, fy, 77);
            return f >= 0.6 && f < 0.85;
        }

        // MARK: Water (lakes and rivers; the sea and the bay are one plane, see StateWorld)

        void Water()
        {
            const int N = StateChunk.N;
            var black = new Color32(0, 0, 0, 255);
            for (int lr = 0; lr < N; lr++)
            {
                int lc = 0;
                while (lc < N)
                {
                    var bio = ch.BiomeOf(lc, lr);
                    if (ch.Tile(lc, lr) != TileKind.Water || (bio != StateBiome.Lake && bio != StateBiome.River)) { lc++; continue; }
                    int start = lc;
                    while (lc < N && ch.Tile(lc, lr) == TileKind.Water && ch.BiomeOf(lc, lr) == bio && lc - start < 16) lc++;
                    double gx0 = GX(ch.Col0 + start), gx1 = GX(ch.Col0 + lc), gy0 = GY(ch.Row0 + lr), gy1 = GY(ch.Row0 + lr + 1);
                    double level = bio == StateBiome.Lake ? SolaraShape.LakeLevel((gx0 + gx1) * 0.5, gy0) : H((gx0 + gx1) * 0.5, (gy0 + gy1) * 0.5) + 2.6;
                    m.Floor(StateMeshData.Water, U(gx0, gy0, level), U(gx1, gy0, level), U(gx1, gy1, level), U(gx0, gy1, level), 0, 10, black);
                }
            }
        }

        // MARK: Roads

        void Roads()
        {
            var net = SolaraRoads.Net;
            const int N = StateChunk.N;
            double xa = x0Km, xb = x0Km + N / 100.0, yb = y0Km, ya = y0Km - N / 100.0;
            net.SegmentsNear(xa - 0.05, ya - 0.05, xb + 0.05, yb + 0.05, segs);
            // Which tiles the ribbons cover (so the tile pass doesn't draw them again).
            foreach (var (ri, si) in segs)
            {
                var r = net.Roads[ri];
                var l = r.Line;
                double ax = l.X[si - 1], ay = l.Y[si - 1], bx = l.X[si], by = l.Y[si];
                double hw = r.HalfWidth + 0.002;
                int c0 = Math.Max(0, SolaraFrame.GeoCol(Math.Min(ax, bx) - hw) - ch.Col0), c1 = Math.Min(N - 1, SolaraFrame.GeoCol(Math.Max(ax, bx) + hw) - ch.Col0);
                int r0 = Math.Max(0, SolaraFrame.GeoRow(Math.Max(ay, by) + hw) - ch.Row0), r1 = Math.Min(N - 1, SolaraFrame.GeoRow(Math.Min(ay, by) - hw) - ch.Row0);
                for (int lr = r0; lr <= r1; lr++)
                    for (int lc = c0; lc <= c1; lc++)
                    {
                        double x = SolaraFrame.TileX(ch.Col0 + lc), y = SolaraFrame.TileY(ch.Row0 + lr);
                        if (Geo.SegDist2(x, y, ax, ay, bx, by) <= hw * hw && ch.Tile(lc, lr).IsRoad()) owned[lr * N + lc] = true;
                    }
            }
            // One pass per road: 10 m steps whose middle lies in this chunk.
            var done = new HashSet<int>();
            foreach (var (ri, _) in segs)
            {
                if (!done.Add(ri)) continue;
                var r = net.Roads[ri];
                if (r.Dawnline) continue;
                Ribbon(r, xa, xb, ya, yb);
            }
        }

        void Ribbon(StateRoad r, double xa, double xb, double ya, double yb)
        {
            var l = r.Line;
            double len = l.Length, step = 0.01;
            double hwv = r.HalfWidth + (r.Kind == StateRoadKind.Road ? 0.0005 : 0.0015);
            // Drawn at the street's ground height (SolaraTiles.SurfaceLift); bigger roads a hair above smaller ones where they meet.
            float lift = 0.2f + (r.Kind == StateRoadKind.Interstate ? 0.02f : r.Kind == StateRoadKind.Highway ? 0.01f : 0f) + (r.Index % 3) * 0.003f;
            var asphalt = C(1, 1, 1);
            for (double s = 0; s < len - 1e-6; s += step)
            {
                double s1 = Math.Min(len, s + step);
                var mid = l.At((s + s1) * 0.5, out _);
                if (mid.X < xa || mid.X >= xb || mid.Y < ya || mid.Y >= yb) continue;
                if (SolaraFrame.InPortAuroraKm(mid.X, mid.Y) || SolaraFrame.DistanceToPortAurora(mid.X, mid.Y) < 0.004) continue;
                var p0 = l.At(s, out var d0); var p1 = l.At(s1, out var d1);
                // Smooth the corner directions.
                var n0 = new Vec2(-d0.Y, d0.X); var n1 = new Vec2(-d1.Y, d1.X);
                double deck0 = r.DeckAt(s), deck1 = r.DeckAt(s1);
                bool bridge = !double.IsNaN(deck0) || !double.IsNaN(deck1);
                Vector3 Edge(Vec2 p, Vec2 n, double side, double deck)
                {
                    double x = p.X + n.X * side, y = p.Y + n.Y * side;
                    double h = double.IsNaN(deck) ? H(x, y) + lift : deck;
                    return U(x, y, h);
                }
                var a = Edge(p0, n0, hwv, deck0); var b = Edge(p1, n1, hwv, deck1); var c = Edge(p1, n1, -hwv, deck1); var d = Edge(p0, n0, -hwv, deck0);
                float cw = 6f;
                Vector3 Uv(Vector3 q, int cell) => new Vector3(q.x / cw, q.z / cw, cell);
                int cellR = r.Kind == StateRoadKind.Road && (r.Name.StartsWith("Section") || r.Name.Contains("Mesa") || r.Name.Contains("Furnace")) ? Patched : Asphalt;
                m.Floor(StateMeshData.Ground, a, b, c, d, cellR, cw, asphalt);
                if (bridge) Deck(r, s, s1, a, b, c, d, deck0, deck1, p0, p1);
                if (Detail > 0) Markings(r, s, s1, p0, p1, n0, n1, deck0, deck1, lift);
            }
        }

        /// <summary>Barriers along the deck edges, a girder under it and a pier every 40 m.</summary>
        void Deck(StateRoad r, double s, double s1, Vector3 a, Vector3 b, Vector3 c, Vector3 d, double deck0, double deck1, Vec2 p0, Vec2 p1)
        {
            if (double.IsNaN(deck0)) deck0 = a.y; if (double.IsNaN(deck1)) deck1 = b.y;
            var steel = C(0.62f, 0.64f, 0.66f); var concrete = C(0.7f, 0.68f, 0.64f);
            var up = new Vector3(0, 1.1f, 0);
            m.Beam(StateMeshData.Plain, a + up * 0.5f, b + up * 0.5f, 0.35f, concrete);
            m.Beam(StateMeshData.Plain, d + up * 0.5f, c + up * 0.5f, 0.35f, concrete);
            // The girder.
            var ma = (a + d) * 0.5f; var mb = (b + c) * 0.5f;
            m.Beam(StateMeshData.Plain, ma - new Vector3(0, 1.6f, 0), mb - new Vector3(0, 1.6f, 0), (a - d).magnitude * 0.8f, steel);
            if (((int)Math.Round(s / 0.01)) % 4 == 0)
            {
                double bed = Math.Min(H(p0.X, p0.Y), -1);
                var top = ma - new Vector3(0, 3f, 0);
                m.OBox(StateMeshData.Plain, new Vector3(top.x, (float)bed - 2f, top.z), new Vector3((a - d).magnitude * 0.6f, top.y - (float)bed + 2f, 2.4f),
                       Mathf.Atan2(b.x - a.x, b.z - a.z) * Mathf.Rad2Deg, concrete);
            }
            // The Tidegate's suspension span: two towers and cables over the eastern channel.
            if (r.Name == "Tidegate Bridge") TidegateTowers(r, s, s1);
        }

        void Markings(StateRoad r, double s, double s1, Vec2 p0, Vec2 p1, Vec2 n0, Vec2 n1, double deck0, double deck1, float lift)
        {
            var white = C(0.92f, 0.92f, 0.9f); var yellow = C(0.95f, 0.75f, 0.15f);
            double hw = r.HalfWidth;
            float up = lift + 0.03f;
            void Line(double off, double w, Color32 col, bool dashed)
            {
                double e0 = s, e1 = s1;
                if (dashed) { e1 = s + (s1 - s) * 0.32; }
                var a = Pt(p0, p1, n0, n1, s, s1, e0, off - w, deck0, deck1, up); var b = Pt(p0, p1, n0, n1, s, s1, e1, off - w, deck0, deck1, up);
                var c = Pt(p0, p1, n0, n1, s, s1, e1, off + w, deck0, deck1, up); var d = Pt(p0, p1, n0, n1, s, s1, e0, off + w, deck0, deck1, up);
                m.Floor(StateMeshData.Plain, a, b, c, d, 0, 4, col);
            }
            if (r.Kind == StateRoadKind.Interstate)
            {
                Line(0.0006, 0.00012, yellow, false); Line(-0.0006, 0.00012, yellow, false);
                Line(0.0055, 0.0001, white, true); Line(-0.0055, 0.0001, white, true);
                Line(0.0105, 0.0001, white, true); Line(-0.0105, 0.0001, white, true);
                Line(hw - 0.0012, 0.00012, white, false); Line(-(hw - 0.0012), 0.00012, white, false);
            }
            else if (r.Kind == StateRoadKind.Highway)
            {
                Line(0.00025, 0.0001, yellow, false); Line(-0.00025, 0.0001, yellow, false);
                Line(0.0055, 0.0001, white, true); Line(-0.0055, 0.0001, white, true);
                Line(hw - 0.001, 0.0001, white, false); Line(-(hw - 0.001), 0.0001, white, false);
            }
            else if (!r.Name.StartsWith("Section"))
            {
                Line(0, 0.0001, yellow, true);
            }
        }

        Vector3 Pt(Vec2 p0, Vec2 p1, Vec2 n0, Vec2 n1, double s, double s1, double e, double off, double deck0, double deck1, float up)
        {
            double t = (e - s) / Math.Max(1e-9, s1 - s);
            var p = p0 + (p1 - p0) * t; var n = n0 + (n1 - n0) * t;
            double x = p.X + n.X * off, y = p.Y + n.Y * off;
            double deck = double.IsNaN(deck0) ? deck1 : double.IsNaN(deck1) ? deck0 : deck0 + (deck1 - deck0) * t;
            double h = double.IsNaN(deck) ? H(x, y) + up : deck + 0.08;
            return U(x, y, h);
        }

        void TidegateTowers(StateRoad r, double s, double s1)
        {
            // Over the eastern channel (between Midbay Island and the East Bay): towers at 1.6 km and 2.1 km along.
            double[] at = { 1.6, 2.1 };
            var steel = C(0.78f, 0.8f, 0.82f);
            foreach (double t in at)
            {
                if (t < s || t >= s1) continue;
                var p = r.Line.At(t, out var dir);
                var n = new Vec2(-dir.Y, dir.X);
                double deck = r.DeckAt(t); if (double.IsNaN(deck)) deck = 20;
                for (int side = -1; side <= 1; side += 2)
                {
                    var b = U(p.X + n.X * side * 0.013, p.Y + n.Y * side * 0.013, -4);
                    m.OBox(StateMeshData.Plain, b, new Vector3(4.5f, 118f, 6f), (float)(Math.Atan2(-dir.X, -dir.Y) * Mathf.Rad2Deg), steel);
                }
                var c0 = U(p.X + n.X * 0.013, p.Y + n.Y * 0.013, 0); var c1 = U(p.X - n.X * 0.013, p.Y - n.Y * 0.013, 0);
                foreach (float y in new[] { deck + 10, 70, 110 })
                    m.Beam(StateMeshData.Plain, new Vector3(c0.x, (float)y, c0.z), new Vector3(c1.x, (float)y, c1.z), 3f, steel);
            }
            // Cables: a catenary between the towers and down to the decks beyond them.
            double sa = 1.6, sb = 2.1;
            double lo = Math.Max(s, sa - 0.35), hi = Math.Min(s1, sb + 0.35);
            if (hi <= lo) return;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 CableAt(double q)
                {
                    var p = r.Line.At(q, out var dir);
                    var n = new Vec2(-dir.Y, dir.X);
                    double deck = r.DeckAt(q); if (double.IsNaN(deck)) deck = 15;
                    double y;
                    if (q < sa) y = Geo.Lerp(deck + 2, 112, (q - (sa - 0.35)) / 0.35);
                    else if (q > sb) y = Geo.Lerp(112, deck + 2, (q - sb) / 0.35);
                    else { double u = (q - sa) / (sb - sa); y = 112 - (112 - deck - 6) * 4 * u * (1 - u); }
                    return U(p.X + n.X * side * 0.0125, p.Y + n.Y * side * 0.0125, y);
                }
                m.Beam(StateMeshData.Plain, CableAt(lo), CableAt(hi), 0.9f, steel);
                if (lo > sa && hi < sb)
                {
                    var top = CableAt((lo + hi) * 0.5);
                    var p = r.Line.At((lo + hi) * 0.5, out var dir); var n = new Vec2(-dir.Y, dir.X);
                    double deck = r.DeckAt((lo + hi) * 0.5); if (double.IsNaN(deck)) deck = 15;
                    m.Beam(StateMeshData.Plain, top, U(p.X + n.X * side * 0.0125, p.Y + n.Y * side * 0.0125, deck + 1), 0.2f, steel);
                }
            }
        }

        // MARK: Tiles

        void MarkSites()
        {
            const int N = StateChunk.N;
            var sites = SolaraSites.All;
            foreach (int si in ch.Sites)
            {
                sites[si].Bounds(out int c0, out int r0, out int c1, out int r1);
                for (int gr = Math.Max(r0, ch.Row0); gr <= Math.Min(r1, ch.Row0 + N - 1); gr++)
                    for (int gc = Math.Max(c0, ch.Col0); gc <= Math.Min(c1, ch.Col0 + N - 1); gc++)
                        siteOf[(gr - ch.Row0) * N + (gc - ch.Col0)] = si;
            }
        }

        /// <summary>Town streets, sidewalks, plazas, alleys and lots, one quad per tile (or per run along a row).</summary>
        void TileSurfaces()
        {
            const int N = StateChunk.N;
            var white = C(1, 1, 1);
            for (int lr = 0; lr < N; lr++)
                for (int lc = 0; lc < N; lc++)
                {
                    int i = lr * N + lc;
                    if (pa[i]) continue;
                    var k = ch.Tile(lc, lr);
                    int cell; float lift; float size = 3f;
                    switch (k)
                    {
                        case TileKind.Road: case TileKind.Highway: if (owned[i]) continue; cell = Asphalt; lift = 0.2f; size = 6f; break;
                        case TileKind.Bridge: continue;
                        case TileKind.Sidewalk: cell = SidewalkCell; lift = 0.35f; break;
                        case TileKind.Plaza:
                        {
                            int si = siteOf[i];
                            var sk = si >= 0 ? SolaraSites.All[si].Kind : (AnchorKind)(-1);
                            cell = sk == AnchorKind.Airfield || sk == AnchorKind.ImpoundLot || sk == AnchorKind.Overlook || sk == AnchorKind.Helipad ? LotAsphalt : Pavers;
                            lift = cell == LotAsphalt ? 0.2f : 0.35f; size = cell == LotAsphalt ? 6f : 3f;
                            break;
                        }
                        case TileKind.Alley: cell = Patched; lift = 0.2f; size = 8f; break;
                        case TileKind.Dock: cell = LotAsphalt; lift = 0.2f; size = 6f; break;
                        default: continue;
                    }
                    double gx = GX(ch.Col0 + lc), gy = GY(ch.Row0 + lr);
                    var a = U(gx, gy, ch.HeightAt(lc, lr) + lift); var b = U(gx + 0.01, gy, ch.HeightAt(lc + 1, lr) + lift);
                    var c = U(gx + 0.01, gy - 0.01, ch.HeightAt(lc + 1, lr + 1) + lift); var d = U(gx, gy - 0.01, ch.HeightAt(lc, lr + 1) + lift);
                    m.Floor(StateMeshData.Ground, a, b, c, d, cell, size, white);
                    if (k == TileKind.Sidewalk) Kerbs(lc, lr, a, b, c, d);
                }
        }

        /// <summary>The kerb faces where a sidewalk meets a lower street tile.</summary>
        void Kerbs(int lc, int lr, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var kerb = C(0.68f, 0.67f, 0.64f);
            bool Low(int x, int y) { if (x < 0 || y < 0 || x >= StateChunk.N || y >= StateChunk.N) return false; var k = ch.Tile(x, y); return k.IsRoad() || k == TileKind.Alley; }
            var down = new Vector3(0, -0.15f, 0);
            var z = Vector3.zero;
            if (Low(lc, lr - 1)) m.Quad(StateMeshData.Plain, a, a + down, b + down, b, z, z, z, z, kerb);   // north edge (faces -z)
            if (Low(lc, lr + 1)) m.Quad(StateMeshData.Plain, c, c + down, d + down, d, z, z, z, z, kerb);   // south (+z)
            if (Low(lc - 1, lr)) m.Quad(StateMeshData.Plain, d, d + down, a + down, a, z, z, z, z, kerb);   // west (+x)
            if (Low(lc + 1, lr)) m.Quad(StateMeshData.Plain, b, b + down, c + down, c, z, z, z, z, kerb);   // east (-x)
        }
    }
}
