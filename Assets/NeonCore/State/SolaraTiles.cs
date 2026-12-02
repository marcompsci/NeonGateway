using System;
using System.Collections.Generic;
using System.Threading;

namespace NeonCore
{
    /// <summary>One generated 64 × 64-tile piece of the state (640 m): tile kinds, biomes, heights, and the road and
    /// footpath tiles for the street's near-the-player lookups. Immutable once published.</summary>
    public sealed class StateChunk
    {
        public const int N = SolaraFrame.Chunk;
        /// <summary>Height grid: (N/2 + 1)² samples every 20 m, row-major north to south.</summary>
        public const int HN = N / 2 + 1;
        public readonly int CX, CY;
        /// <summary>Geo tile of the north-west corner.</summary>
        public readonly int Col0, Row0;
        public readonly byte[] Tiles = new byte[N * N];
        public readonly byte[] Biome = new byte[N * N];
        public readonly float[] Heights = new float[HN * HN];
        /// <summary>Road tiles as sim coordinates (for traffic and patrols near the player).</summary>
        public readonly List<TileCoord> RoadTiles = new List<TileCoord>();
        public readonly List<TileCoord> FootTiles = new List<TileCoord>();
        /// <summary>Sites and landmarks whose lots touch this chunk (indices into SolaraSites.All / SolaraLandmarks.All).</summary>
        public readonly List<int> Sites = new List<int>();
        public readonly List<int> Landmarks = new List<int>();
        public StateChunk(int cx, int cy) { CX = cx; CY = cy; Col0 = cx * N; Row0 = cy * N; }

        public TileKind Tile(int lc, int lr) => (TileKind)Tiles[lr * N + lc];
        public StateBiome BiomeOf(int lc, int lr) => (StateBiome)Biome[lr * N + lc];

        /// <summary>Height at a geo tile position (fractional tiles from the chunk's north-west corner), on the same two
        /// triangles per 20 m cell the world view draws (split from the north-west to the south-east corner).</summary>
        public double HeightAt(double lc, double lr)
        {
            double u = Math.Max(0, Math.Min(HN - 1.0001, lc * 0.5)), v = Math.Max(0, Math.Min(HN - 1.0001, lr * 0.5));
            int i = (int)u, j = (int)v;
            double fu = u - i, fv = v - j;
            double h00 = Heights[j * HN + i], h10 = Heights[j * HN + i + 1], h01 = Heights[(j + 1) * HN + i], h11 = Heights[(j + 1) * HN + i + 1];
            return fu >= fv ? h00 + fu * (h10 - h00) + fv * (h11 - h10) : h00 + fv * (h01 - h00) + fu * (h11 - h01);
        }
    }

    /// <summary>
    /// Round 9: the generated Solara State outside Port Aurora, in 640 m chunks made on first use (or ahead of the
    /// player by the world streamer on a worker thread) and kept: about 4 KB of tiles each. Thread-safe: a chunk is
    /// generated under its own lock and published whole. Everything is a pure function of position.
    /// </summary>
    public sealed class SolaraTiles
    {
        static readonly Lazy<SolaraTiles> instance = new Lazy<SolaraTiles>(() => new SolaraTiles(), LazyThreadSafetyMode.ExecutionAndPublication);
        public static SolaraTiles Instance => instance.Value;

        readonly StateChunk[] chunks = new StateChunk[SolaraFrame.ChunkCols * SolaraFrame.ChunkRows];
        readonly object[] locks = new object[SolaraFrame.ChunkCols * SolaraFrame.ChunkRows];
        int generated;
        /// <summary>Chunks generated so far (the smoke watches this).</summary>
        public int Generated => Volatile.Read(ref generated);
        /// <summary>Total milliseconds spent generating (for the perf notes).</summary>
        public double GenerateMs { get; private set; }

        internal SolaraTiles()
        {
            for (int i = 0; i < locks.Length; i++) locks[i] = new object();
            // Make sure the network and sites exist before any thread asks for a chunk.
            _ = SolaraRoads.Net;
            _ = SolaraSites.All;
        }

        public static bool ValidChunk(int cx, int cy) => cx >= 0 && cy >= 0 && cx < SolaraFrame.ChunkCols && cy < SolaraFrame.ChunkRows;

        /// <summary>The chunk if it's already made, else null (never generates).</summary>
        public StateChunk Peek(int cx, int cy) => ValidChunk(cx, cy) ? Volatile.Read(ref chunks[cy * SolaraFrame.ChunkCols + cx]) : null;

        /// <summary>The chunk, generating it now if needed. Null outside the state.</summary>
        public StateChunk Get(int cx, int cy)
        {
            if (!ValidChunk(cx, cy)) return null;
            int i = cy * SolaraFrame.ChunkCols + cx;
            var c = Volatile.Read(ref chunks[i]);
            if (c != null) return c;
            lock (locks[i])
            {
                c = Volatile.Read(ref chunks[i]);
                if (c != null) return c;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                c = Generate(cx, cy);
                Volatile.Write(ref chunks[i], c);
                Interlocked.Increment(ref generated);
                GenerateMs += clock.Elapsed.TotalMilliseconds;
                return c;
            }
        }

        // MARK: Lookups (sim tile coordinates of the Port Aurora grid, any range)

        /// <summary>The tile at sim tile (c, r) outside Port Aurora's grid. Out of the state is rock.</summary>
        public TileKind SimTile(int simCol, int simRow)
        {
            int gc = SolaraFrame.GeoColOfSim(simCol), gr = SolaraFrame.GeoRowOfSim(simRow);
            return GeoTile(gc, gr);
        }

        public TileKind GeoTile(int gc, int gr)
        {
            if (!SolaraFrame.InState(gc, gr)) return TileKind.Rock;
            var ch = Get(gc / StateChunk.N, gr / StateChunk.N);
            return ch.Tile(gc - ch.Col0, gr - ch.Row0);
        }

        /// <summary>Ground height (m) under a sim point outside Port Aurora: decks on bridges, the terrain elsewhere.</summary>
        public double GroundHeight(Vec2 sim)
        {
            var g = SolaraFrame.ToGeo(sim);
            double fc = (g.X - SolaraFrame.WestKm) * 100.0, fr = (SolaraFrame.NorthKm - g.Y) * 100.0;
            int gc = (int)Math.Floor(fc), gr = (int)Math.Floor(fr);
            if (!SolaraFrame.InState(gc, gr)) return 0;
            var ch = Get(gc / StateChunk.N, gr / StateChunk.N);
            var k = ch.Tile(gc - ch.Col0, gr - ch.Row0);
            if (k == TileKind.Bridge || (k == TileKind.Highway && NearDawnline(g)))
            {
                var road = SolaraRoads.Net.Nearest(g.X, g.Y, out double along, out _, 0.05);
                if (road != null)
                {
                    double deck = road.DeckAt(along);
                    if (!double.IsNaN(deck)) return deck;
                }
            }
            // Paved surfaces are drawn 0.2 m proud of the terrain (sidewalks and plazas a kerb more, which the views add).
            bool paved = k.IsRoad() || k == TileKind.Alley || k == TileKind.Dock || k == TileKind.Plaza || k == TileKind.Sidewalk;
            return ch.HeightAt(fc - ch.Col0, fr - ch.Row0) + (paved ? SurfaceLift : 0.02);
        }

        /// <summary>How far roads and lots are drawn above the terrain (m).</summary>
        public const double SurfaceLift = 0.2;

        static bool NearDawnline(Vec2 g) => g.X < -1.25 && g.X > -1.8 && g.Y > 0.3 && g.Y < 2.1;

        /// <summary>Visual terrain height (m) at a geo point (no decks), generating the chunk if needed.</summary>
        public double TerrainHeight(double xKm, double yKm)
        {
            double fc = (xKm - SolaraFrame.WestKm) * 100.0, fr = (SolaraFrame.NorthKm - yKm) * 100.0;
            int gc = (int)Math.Floor(fc), gr = (int)Math.Floor(fr);
            if (!SolaraFrame.InState(gc, gr)) return SolaraShape.Height(xKm, yKm);
            var ch = Get(gc / StateChunk.N, gr / StateChunk.N);
            return ch.HeightAt(fc - ch.Col0, fr - ch.Row0);
        }

        /// <summary>Road tiles (sim coords) in generated chunks within `radius` points of a sim point. Never generates.</summary>
        public void AddRoadTilesNear(Vec2 sim, double radius, List<TileCoord> into) => AddNear(sim, radius, into, true);

        public void AddFootTilesNear(Vec2 sim, double radius, List<TileCoord> into) => AddNear(sim, radius, into, false);

        void AddNear(Vec2 sim, double radius, List<TileCoord> into, bool roads)
        {
            var g = SolaraFrame.ToGeo(sim);
            double rk = radius / (1000.0 * SolaraFrame.PointsPerMetre);
            int c0 = SolaraFrame.GeoCol(g.X - rk) / StateChunk.N, c1 = SolaraFrame.GeoCol(g.X + rk) / StateChunk.N;
            int r0 = SolaraFrame.GeoRow(g.Y + rk) / StateChunk.N, r1 = SolaraFrame.GeoRow(g.Y - rk) / StateChunk.N;
            for (int cy = r0; cy <= r1; cy++)
                for (int cx = c0; cx <= c1; cx++)
                {
                    var ch = Peek(cx, cy);
                    if (ch == null) continue;
                    into.AddRange(roads ? ch.RoadTiles : ch.FootTiles);
                }
        }

        /// <summary>The place name for the HUD at a sim point outside Port Aurora (cached per 40 m cell).</summary>
        public string PlaceName(Vec2 sim)
        {
            var g = SolaraFrame.ToGeo(sim);
            long key = ((long)Math.Floor(g.X * 25) << 32) ^ (uint)Math.Floor(g.Y * 25);
            var last = lastPlace;
            if (last != null && last.Key == key) return last.Name;
            var t = SolaraTowns.At(g.X, g.Y);
            string name = t != null ? t.Name : SolaraTowns.RegionAt(g.X, g.Y);
            lastPlace = new PlaceCache(key, name);
            return name;
        }

        sealed class PlaceCache { public readonly long Key; public readonly string Name; public PlaceCache(long k, string n) { Key = k; Name = n; } }
        PlaceCache lastPlace;

        // MARK: Generation

        readonly List<(int road, int seg)> segScratch = new List<(int, int)>();

        StateChunk Generate(int cx, int cy)
        {
            var ch = new StateChunk(cx, cy);
            const int N = StateChunk.N, HN = StateChunk.HN;
            // Heights every 20 m (tile corners).
            for (int j = 0; j < HN; j++)
                for (int i = 0; i < HN; i++)
                {
                    double x = SolaraFrame.WestKm + (ch.Col0 + 2 * i) / 100.0, y = SolaraFrame.NorthKm - (ch.Row0 + 2 * j) / 100.0;
                    ch.Heights[j * HN + i] = (float)SolaraShape.Height(x, y);
                }
            double midX = SolaraFrame.TileX(ch.Col0 + N / 2), midY = SolaraFrame.TileY(ch.Row0 + N / 2);
            bool anyWater = SolaraShape.ShoreDistance(midX, midY, 0.6) < 0.55 || SolaraShape.OutOfState(midX, midY) ||
                            !SolaraShape.Outline.Contains(midX, midY) || NearEdge(midX, midY);
            StateBiome? chunkWater = anyWater ? null : SolaraShape.WaterAt(midX, midY);
            // Ground cover per 2 × 2 tiles, kinds per tile.
            var biomes = new StateBiome[(N / 2) * (N / 2)];
            for (int j = 0; j < N / 2; j++)
                for (int i = 0; i < N / 2; i++)
                {
                    double x = SolaraFrame.WestKm + (ch.Col0 + 2 * i + 1) / 100.0, y = SolaraFrame.NorthKm - (ch.Row0 + 2 * j + 1) / 100.0;
                    double h = ch.Heights[j * HN + i] * 0.25 + ch.Heights[j * HN + i + 1] * 0.25 + ch.Heights[(j + 1) * HN + i] * 0.25 + ch.Heights[(j + 1) * HN + i + 1] * 0.25;
                    biomes[j * (N / 2) + i] = SolaraShape.BiomeAt(x, y, h);
                }
            for (int lr = 0; lr < N; lr++)
                for (int lc = 0; lc < N; lc++)
                {
                    int gc = ch.Col0 + lc, gr = ch.Row0 + lr;
                    var bio = biomes[(lr / 2) * (N / 2) + lc / 2];
                    TileKind k;
                    if (!SolaraFrame.InState(gc, gr)) { k = TileKind.Rock; }
                    else
                    {
                        double x = SolaraFrame.TileX(gc), y = SolaraFrame.TileY(gr);
                        StateBiome? water = anyWater ? SolaraShape.WaterAt(x, y) : chunkWater;
                        if (anyWater && water == null && SolaraShape.OutOfState(x, y)) { k = TileKind.Rock; bio = StateBiome.Granite; }
                        else if (water != null) { k = TileKind.Water; bio = water.Value; }
                        else
                        {
                            if (bio == StateBiome.Ocean || bio == StateBiome.Bay || bio == StateBiome.Lake || bio == StateBiome.River)
                                bio = StateBiome.Beach;    // a 20 m cell that straddles the shore
                            k = GroundKind(bio, x, y, ch.HeightAt(lc + 0.5, lr + 0.5));
                        }
                    }
                    ch.Tiles[lr * N + lc] = (byte)k;
                    ch.Biome[lr * N + lc] = (byte)bio;
                }
            GradeRoads(ch);
            StampTowns(ch);
            StampRoads(ch);
            StampSites(ch);
            StampLandmarks(ch);
            // Port Aurora's own tiles are never read from here; mark them so nothing is drawn twice.
            for (int lr = 0; lr < N; lr++)
                for (int lc = 0; lc < N; lc++)
                {
                    var s = SolaraFrame.SimOfGeo(ch.Col0 + lc, ch.Row0 + lr);
                    if (SolaraFrame.InPortAurora(s.Col, s.Row)) { ch.Tiles[lr * N + lc] = (byte)TileKind.Building; continue; }
                    var k = (TileKind)ch.Tiles[lr * N + lc];
                    if (k.IsRoad()) ch.RoadTiles.Add(s);
                    else if (k == TileKind.Sidewalk || k == TileKind.Plaza || k == TileKind.Alley) ch.FootTiles.Add(s);
                }
            return ch;
        }

        static bool NearEdge(double x, double y) =>
            x < SolaraFrame.WestKm + 0.7 || x > SolaraFrame.EastKm - 0.7 || y > SolaraFrame.NorthKm - 0.7 || y < SolaraFrame.SouthKm + 0.7;

        static TileKind GroundKind(StateBiome bio, double x, double y, double h)
        {
            double n = Geo.Fbm(x * 14, y * 14, 61);
            switch (bio)
            {
                case StateBiome.Beach:
                case StateBiome.Desert:
                case StateBiome.SaltFlat:
                    return TileKind.Sand;
                case StateBiome.DesertRange:
                    return n > 0.7 ? TileKind.Rock : TileKind.Sand;
                case StateBiome.Redwood:
                    return n > 0.5 ? TileKind.Forest : TileKind.Grass;
                case StateBiome.Pine:
                    return n > 0.56 ? TileKind.Forest : TileKind.Grass;
                case StateBiome.Granite:
                    return n > 0.6 ? TileKind.Rock : TileKind.Grass;
                case StateBiome.Snow:
                    return n > 0.5 ? TileKind.Rock : TileKind.Grass;
                case StateBiome.Oak:
                    return n > 0.72 ? TileKind.Forest : TileKind.Grass;
                case StateBiome.Chaparral:
                    return n > 0.76 ? TileKind.Forest : TileKind.Grass;
                default:
                    return TileKind.Grass;
            }
        }

        void StampTowns(StateChunk ch)
        {
            const int N = StateChunk.N;
            double x0 = SolaraFrame.TileX(ch.Col0), x1 = SolaraFrame.TileX(ch.Col0 + N - 1);
            double y0 = SolaraFrame.TileY(ch.Row0 + N - 1), y1 = SolaraFrame.TileY(ch.Row0);
            foreach (var t in SolaraTowns.All)
            {
                if (t.CX + t.HX * 1.1 < x0 || t.CX - t.HX * 1.1 > x1 || t.CY + t.HY * 1.1 < y0 || t.CY - t.HY * 1.1 > y1) continue;
                for (int lr = 0; lr < N; lr++)
                    for (int lc = 0; lc < N; lc++)
                    {
                        int i = lr * N + lc;
                        var k = (TileKind)ch.Tiles[i];
                        if (k == TileKind.Water || (k == TileKind.Rock && ch.Biome[i] == (byte)StateBiome.Granite && ch.HeightAt(lc, lr) < 0)) continue;
                        int gc = ch.Col0 + lc, gr = ch.Row0 + lr;
                        double x = SolaraFrame.TileX(gc), y = SolaraFrame.TileY(gr);
                        if (!t.Contains(x, y) || SolaraTowns.At(x, y) != t) continue;
                        if (SolaraShape.OutOfState(x, y)) continue;
                        var kind = SolaraTowns.Pattern(t, gc, gr);
                        if (t.Kind == TownKind.Beach && k == TileKind.Sand && kind != TileKind.Road) continue;   // keep the beach
                        ch.Tiles[i] = (byte)kind;
                    }
            }
        }

        /// <summary>
        /// Round 10: a level road bed. The terrain under and beside every road takes the height of the road's centre line
        /// (flat across the road, eased back into the hillside over the next 40 m), so a highway along a slope is a cut
        /// and fill instead of a tilted ribbon, cars stay level on it, and the hillside never rises over the shoulder.
        /// Bridges keep their own decks. Pure function of position, like the rest of the chunk.
        /// </summary>
        void GradeRoads(StateChunk ch)
        {
            const int HN = StateChunk.HN;
            var net = SolaraRoads.Net;
            double x0 = SolaraFrame.WestKm + ch.Col0 / 100.0, x1 = x0 + StateChunk.N / 100.0;
            double y1 = SolaraFrame.NorthKm - ch.Row0 / 100.0, y0 = y1 - StateChunk.N / 100.0;
            const double Ease = 0.04;
            lock (segScratch)
            {
                net.SegmentsNear(x0 - 0.08, y0 - 0.08, x1 + 0.08, y1 + 0.08, segScratch);
                if (segScratch.Count == 0) return;
                for (int j = 0; j < HN; j++)
                    for (int i = 0; i < HN; i++)
                    {
                        double x = SolaraFrame.WestKm + (ch.Col0 + 2 * i) / 100.0, y = SolaraFrame.NorthKm - (ch.Row0 + 2 * j) / 100.0;
                        double bestW = 0, bestH = 0;
                        foreach (var (ri, si) in segScratch)
                        {
                            var road = net.Roads[ri];
                            var l = road.Line;
                            double ax = l.X[si - 1], ay = l.Y[si - 1], bx = l.X[si], by = l.Y[si];
                            double flat = road.HalfWidth + (road.IsHighway ? 0.016 : 0.008);
                            double d2 = Geo.SegDist2(x, y, ax, ay, bx, by);
                            if (d2 >= (flat + Ease) * (flat + Ease)) continue;
                            double d = Math.Sqrt(d2);
                            double w = d <= flat ? 1.0 : 1.0 - Geo.Smooth(flat, flat + Ease, d);
                            if (w <= bestW) continue;
                            // The centre-line point nearest this sample.
                            double vx = bx - ax, vy = by - ay, len2 = vx * vx + vy * vy;
                            double u = len2 > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * vx + (y - ay) * vy) / len2)) : 0;
                            double cx = ax + vx * u, cy = ay + vy * u;
                            if (SolaraShape.WaterAt(cx, cy) != null) continue;   // bridges: decks, not ground
                            bestW = w;
                            bestH = SolaraShape.Height(cx, cy);
                        }
                        if (bestW <= 0) continue;
                        int k = j * HN + i;
                        double h = ch.Heights[k];
                        if (h < 0 && bestH < 0) continue;
                        ch.Heights[k] = (float)(h + (bestH - h) * bestW);
                    }
            }
        }

        void StampRoads(StateChunk ch)
        {
            const int N = StateChunk.N;
            var net = SolaraRoads.Net;
            double x0 = SolaraFrame.WestKm + ch.Col0 / 100.0, x1 = x0 + N / 100.0;
            double y1 = SolaraFrame.NorthKm - ch.Row0 / 100.0, y0 = y1 - N / 100.0;
            lock (segScratch)
            {
                net.SegmentsNear(x0 - 0.05, y0 - 0.05, x1 + 0.05, y1 + 0.05, segScratch);
                // Lower kinds first so the bigger roads win where they meet; shoulders cleared for highways.
                for (int pass = 0; pass < 3; pass++)
                {
                    var want = pass == 0 ? StateRoadKind.Road : pass == 1 ? StateRoadKind.Highway : StateRoadKind.Interstate;
                    foreach (var (ri, si) in segScratch)
                    {
                        var road = net.Roads[ri];
                        if (road.Kind != want) continue;
                        var l = road.Line;
                        double ax = l.X[si - 1], ay = l.Y[si - 1], bx = l.X[si], by = l.Y[si];
                        double hw = road.HalfWidth, shoulder = road.IsHighway ? hw + 0.012 : hw + 0.004;
                        int c0 = Math.Max(0, SolaraFrame.GeoCol(Math.Min(ax, bx) - shoulder) - ch.Col0);
                        int c1 = Math.Min(N - 1, SolaraFrame.GeoCol(Math.Max(ax, bx) + shoulder) - ch.Col0);
                        int r0 = Math.Max(0, SolaraFrame.GeoRow(Math.Max(ay, by) + shoulder) - ch.Row0);
                        int r1 = Math.Min(N - 1, SolaraFrame.GeoRow(Math.Min(ay, by) - shoulder) - ch.Row0);
                        for (int lr = r0; lr <= r1; lr++)
                            for (int lc = c0; lc <= c1; lc++)
                            {
                                double x = SolaraFrame.TileX(ch.Col0 + lc), y = SolaraFrame.TileY(ch.Row0 + lr);
                                double d = Math.Sqrt(Geo.SegDist2(x, y, ax, ay, bx, by));
                                int i = lr * N + lc;
                                var k = (TileKind)ch.Tiles[i];
                                if (d <= hw)
                                {
                                    if (SolaraShape.OutOfState(x, y) && !SolaraShape.SeaSide.Contains(x, y)) continue;
                                    bool wet = k == TileKind.Water || k == TileKind.Bridge;
                                    if (wet) ch.Tiles[i] = (byte)TileKind.Bridge;
                                    else if (road.IsHighway) ch.Tiles[i] = (byte)TileKind.Highway;
                                    else if (k != TileKind.Highway && k != TileKind.Bridge) ch.Tiles[i] = (byte)TileKind.Road;
                                }
                                else if (d <= shoulder)
                                {
                                    if (k == TileKind.Forest || k == TileKind.Rock || k == TileKind.Building || k == TileKind.Fence || k == TileKind.Container)
                                        ch.Tiles[i] = (byte)(ch.Biome[i] == (byte)StateBiome.Desert || ch.Biome[i] == (byte)StateBiome.DesertRange ? TileKind.Sand : TileKind.Grass);
                                }
                            }
                    }
                }
            }
        }

        void StampSites(StateChunk ch)
        {
            const int N = StateChunk.N;
            var sites = SolaraSites.All;
            for (int si = 0; si < sites.Count; si++)
            {
                var s = sites[si];
                s.Bounds(out int c0, out int r0, out int c1, out int r1);
                // The drive from the road's centre to the gate.
                int dc0 = Math.Min(SolaraFrame.GeoCol(s.RoadX), s.GateCol) - 2, dc1 = Math.Max(SolaraFrame.GeoCol(s.RoadX), s.GateCol) + 2;
                int dr0 = Math.Min(SolaraFrame.GeoRow(s.RoadY), s.GateRow) - 2, dr1 = Math.Max(SolaraFrame.GeoRow(s.RoadY), s.GateRow) + 2;
                int bc0 = Math.Min(c0, dc0), bc1 = Math.Max(c1, dc1), br0 = Math.Min(r0, dr0), br1 = Math.Max(r1, dr1);
                if (bc1 < ch.Col0 || bc0 >= ch.Col0 + N || br1 < ch.Row0 || br0 >= ch.Row0 + N) continue;
                ch.Sites.Add(si);
                s.Step(out int fc, out int fr);
                for (int gr = Math.Max(r0, ch.Row0); gr <= Math.Min(r1, ch.Row0 + N - 1); gr++)
                    for (int gc = Math.Max(c0, ch.Col0); gc <= Math.Min(c1, ch.Col0 + N - 1); gc++)
                    {
                        int i = (gr - ch.Row0) * N + (gc - ch.Col0);
                        var k = (TileKind)ch.Tiles[i];
                        if (k == TileKind.Highway || k == TileKind.Bridge || k == TileKind.Water) continue;
                        int depth = fc != 0 ? (gc - s.GateCol) * fc : (gr - s.GateRow) * fr;
                        int side = fc != 0 ? gr - r0 : gc - c0;
                        if (fc != 0 && fc < 0) side = r1 - gr;    // keep "left/right" consistent either way
                        if (fr != 0 && fr > 0) side = c1 - gc;
                        var t = s.LotTile(depth, side);
                        // Desert and mountain lots keep their ground under the open parts.
                        if (t == TileKind.Grass && (ch.Biome[i] == (byte)StateBiome.Desert || ch.Biome[i] == (byte)StateBiome.DesertRange)) t = TileKind.Sand;
                        ch.Tiles[i] = (byte)t;
                    }
                // The drive: tiles within 7 m of the road-to-gate segment (2 m past the gate).
                double ax = s.RoadX, ay = s.RoadY;
                double ex = s.GateX + (s.GateX - s.RoadX) * 0.0, ey = s.GateY;
                for (int gr = Math.Max(dr0, ch.Row0); gr <= Math.Min(dr1, ch.Row0 + N - 1); gr++)
                    for (int gc = Math.Max(dc0, ch.Col0); gc <= Math.Min(dc1, ch.Col0 + N - 1); gc++)
                    {
                        double x = SolaraFrame.TileX(gc), y = SolaraFrame.TileY(gr);
                        if (Geo.SegDist2(x, y, ax, ay, ex, ey) > 0.0071 * 0.0071) continue;
                        int i = (gr - ch.Row0) * N + (gc - ch.Col0);
                        var k = (TileKind)ch.Tiles[i];
                        if (k.IsRoad() || k == TileKind.Water) continue;
                        ch.Tiles[i] = (byte)(gc == s.GateCol && gr == s.GateRow ? s.LotTile(0, s.Width / 2) : TileKind.Road);
                    }
                // The gate itself is always open ground.
                if (s.GateCol >= ch.Col0 && s.GateCol < ch.Col0 + N && s.GateRow >= ch.Row0 && s.GateRow < ch.Row0 + N)
                {
                    int i = (s.GateRow - ch.Row0) * N + (s.GateCol - ch.Col0);
                    if (((TileKind)ch.Tiles[i]).IsSolid()) ch.Tiles[i] = (byte)TileKind.Plaza;
                }
            }
        }

        void StampLandmarks(StateChunk ch)
        {
            const int N = StateChunk.N;
            var all = SolaraLandmarks.All;
            for (int li = 0; li < all.Length; li++)
            {
                var l = all[li];
                int gc = SolaraFrame.GeoCol(l.X), gr = SolaraFrame.GeoRow(l.Y);
                int reach = 40;   // drawn landmarks can be big (the sign, the wheel)
                if (gc + reach < ch.Col0 || gc - reach >= ch.Col0 + N || gr + reach < ch.Row0 || gr - reach >= ch.Row0 + N) continue;
                ch.Landmarks.Add(li);
                if (l.SolidKm <= 0) continue;
                int rt = (int)Math.Ceiling(l.SolidKm * 100);
                for (int r = gr - rt; r <= gr + rt; r++)
                    for (int c = gc - rt; c <= gc + rt; c++)
                    {
                        if (c < ch.Col0 || c >= ch.Col0 + N || r < ch.Row0 || r >= ch.Row0 + N) continue;
                        double dx = SolaraFrame.TileX(c) - l.X, dy = SolaraFrame.TileY(r) - l.Y;
                        if (dx * dx + dy * dy > l.SolidKm * l.SolidKm) continue;
                        int i = (r - ch.Row0) * N + (c - ch.Col0);
                        var k = (TileKind)ch.Tiles[i];
                        if (k.IsRoad() || k == TileKind.Water) continue;
                        ch.Tiles[i] = (byte)TileKind.Landmark;
                    }
            }
        }
    }
}
