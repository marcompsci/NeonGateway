using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Builds Port Aurora from the district's tile map and its landuse layer (round 4: a Californian bay city):
    /// streets with worn and patched asphalt, kerbs and lane markings; Victorian and Edwardian rows on the hills,
    /// Spanish-revival bungalows and courtyard apartments, glass towers and Art Deco downtown, strip malls, a diner,
    /// motels, a gas station and a car wash on the boulevard, warehouses, a container terminal and wharf sheds on the
    /// bay, a beach with a pier and a wheel; palms, eucalyptus and cypress; signals, signs and wires; golden hills,
    /// mountains and a suspension bridge beyond. Walls, roofs and ground use the city atlas shader (one material each).
    /// The city is cut into 160 m chunks with a LODGroup each (see Chunks).
    /// </summary>
    public sealed partial class CityBuilder
    {
        public const float Tile = 10f;      // metres (128 points)
        public const float Kerb = 0.15f;

        readonly District d;
        readonly Transform root;
        /// <summary>Materials whose emission follows the time of day (windows, signs, lamps).</summary>
        public readonly List<(Material mat, Color day, Color night)> NightGlow = new List<(Material, Color, Color)>();
        public readonly List<Vector3> LampPositions = new List<Vector3>();

        Material fac, gnd, asphalt, paving, plaza, grass, dock, curb, roof, roofPlant, line, yellow, water, quay, alley, fence, lampPole, lampHead, trunk, leaves, shop;
        Material[] facades, containers;
        Chunks ground, marks, blocks, props, dress, veg, far, farVeg, cars;
        ColliderBoxes solids;
        /// <summary>The builder the dressing helpers write to (set per building).</summary>
        MeshBuilder dressNow;

        /// <summary>Totals for the performance notes (logged at build time).</summary>
        public int Vertices { get; private set; }
        public int Triangles { get; private set; }
        public int ChunkCount { get; private set; }
        public float BuildSeconds { get; private set; }

        public CityBuilder(District district, Transform parent)
        {
            d = district;
            root = new GameObject("City").transform;
            root.SetParent(parent, false);
        }

        float Size(int tiles) => tiles * Tile;
        /// <summary>Round 7: tiles the canyon renderer draws itself (raised road, overlook, cut rock).</summary>
        bool Round7Owns(int c, int r) { char lu = LU(c, r); return lu == 'j' || lu == 'u' || lu == 'c'; }
        bool In(int c, int r) => c >= 0 && r >= 0 && c < d.Cols && r < d.Rows;
        TileKind K(int c, int r) => In(c, r) ? d.Tile(new TileCoord(c, r)) : TileKind.Water;
        char LU(int c, int r) => In(c, r) ? d.Landuse(new TileCoord(c, r)) : '.';
        bool Road(int c, int r) => In(c, r) && K(c, r).IsRoad();
        float Width => d.Cols * Tile;
        float Depth => d.Rows * Tile;

        /// <summary>World rectangle of tile (c, r): x from c*10, z from (rows-1-r)*10.</summary>
        void Rect(int c, int r, out float x0, out float z0, out float x1, out float z1)
        {
            x0 = c * Tile; x1 = x0 + Tile;
            z0 = (d.Rows - 1 - r) * Tile; z1 = z0 + Tile;
        }

        /// <summary>World rectangle of a tile block (columns c0..c1, rows r0..r1).</summary>
        void Rect(int c0, int c1, int r0, int r1, out float x0, out float z0, out float x1, out float z1)
        {
            x0 = c0 * Tile; x1 = (c1 + 1) * Tile;
            z0 = (d.Rows - 1 - r1) * Tile; z1 = (d.Rows - r0) * Tile;
        }

        static Color32 C(float r, float g, float b, float a = 1f) => new Color32((byte)(Mathf.Clamp01(r) * 255), (byte)(Mathf.Clamp01(g) * 255), (byte)(Mathf.Clamp01(b) * 255), (byte)(Mathf.Clamp01(a) * 255));
        static Color32 C(Color c, float a = 1f) => C(c.r, c.g, c.b, a);
        static readonly Color32 W32 = new Color32(255, 255, 255, 255);

        void MakeMaterials()
        {
            fac = CityAtlas.Facade;
            gnd = CityAtlas.Ground;
            var asphaltTex = Textures.Asphalt();
            var black = Textures.Black();
            // The old single-texture materials stay for the dressing (and for anything that still asks for them).
            asphalt = Mats.Mapped("c.asphalt", asphaltTex, black, Color.black, 0.32f);
            paving = Mats.Mapped("c.paving", Textures.Paving(new Color(0.62f, 0.6f, 0.57f)), black, Color.black, 0.3f);
            plaza = Mats.Mapped("c.plaza", Textures.Paving(new Color(0.66f, 0.58f, 0.5f)), black, Color.black, 0.3f);
            alley = Mats.Mapped("c.alley", Textures.Paving(new Color(0.38f, 0.36f, 0.35f)), black, Color.black, 0.25f);
            grass = Mats.Mapped("c.grass", Textures.Grass(), black, Color.black, 0.15f);
            dock = Mats.Mapped("c.dock", Textures.Paving(new Color(0.46f, 0.46f, 0.47f)), black, Color.black, 0.2f);
            curb = Mats.Lit("c.curb", new Color(0.66f, 0.65f, 0.62f), 0.3f);
            roof = Mats.Lit("c.roof", new Color(0.2f, 0.2f, 0.22f), 0.25f);
            roofPlant = Mats.Lit("c.plant", new Color(0.45f, 0.47f, 0.5f), 0.45f, 0.6f);
            line = Mats.Lit("c.line", new Color(0.82f, 0.82f, 0.79f), 0.4f);
            yellow = Mats.Lit("c.yellow", new Color(0.86f, 0.66f, 0.14f), 0.4f);
            quay = Mats.Lit("c.quay", new Color(0.32f, 0.31f, 0.3f), 0.2f);
            fence = Mats.Lit("c.fence", new Color(0.5f, 0.52f, 0.55f), 0.5f, 0.8f);
            lampPole = Mats.Lit("c.pole", new Color(0.36f, 0.37f, 0.38f), 0.5f, 0.6f);
            lampHead = Mats.Glow("c.lamp", new Color(1f, 0.92f, 0.75f), new Color(0.1f, 0.1f, 0.08f), 0.8f);
            NightGlow.Add((lampHead, new Color(0.1f, 0.1f, 0.08f), new Color(6f, 4.8f, 3.2f)));
            trunk = Mats.Lit("c.trunk", new Color(0.25f, 0.18f, 0.12f), 0.2f);
            leaves = Mats.Lit("c.leaves", new Color(0.13f, 0.28f, 0.1f), 0.15f);
            facades = new Material[5];
            for (int s = 0; s < 5; s++)
            {
                Textures.Facade(s, out var alb, out var em);
                facades[s] = Mats.Mapped("c.facade" + s, alb, em, new Color(0.25f, 0.25f, 0.25f), s == 2 ? 0.85f : 0.3f);
                NightGlow.Add((facades[s], new Color(0.08f, 0.08f, 0.08f), new Color(1.6f, 1.6f, 1.6f)));
            }
            Textures.Shopfront(out var sa, out var se);
            shop = Mats.Mapped("c.shop", sa, se, Color.white * 0.5f, 0.8f);
            NightGlow.Add((shop, new Color(0.35f, 0.35f, 0.35f), new Color(2.2f, 2.2f, 2.2f)));
            var cols = new[] { new Color(0.6f, 0.12f, 0.08f), new Color(0.1f, 0.28f, 0.5f), new Color(0.12f, 0.4f, 0.2f), new Color(0.75f, 0.5f, 0.1f), new Color(0.45f, 0.45f, 0.47f) };
            containers = new Material[cols.Length];
            for (int i = 0; i < cols.Length; i++)
                containers[i] = Mats.Mapped("c.cont" + i, Textures.Ribbed(cols[i]), black, Color.black, 0.35f);
        }

        /// <summary>Car wash bays (world bounds, the apron included) for the dust-and-wash effect.</summary>
        public static readonly List<Bounds> CarWashes = new List<Bounds>();

        public static bool AtCarWash(Vector3 p)
        {
            p.y = 2f;
            for (int i = 0; i < CarWashes.Count; i++) if (CarWashes[i].Contains(p)) return true;
            return false;
        }

        /// <summary>The city built most recently (preview shots reach it for wet roads).</summary>
        public static CityBuilder Last { get; private set; }

        public Transform Build()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Last = this;
            CarWashes.Clear();
            // A new city starts dry: the wet-road global (_NGWet) outlives the city that set it (a rainy session, or
            // the rain preview shot), and SetWet skips unchanged values, so reset both here. Round 5 fix for the
            // pale "frost" blotches (stale puddles) on dry asphalt.
            MaterialCensus?.Clear();
            MakeMaterials();
            ResetWet();
            MakeDressingMaterials();
            MakeWorldMaterials();
            float w = Width, h = Depth;
            ground = new Chunks("Ground", w, h);
            marks = new Chunks("Markings", w, h);
            blocks = new Chunks("Buildings", w, h);
            props = new Chunks("Props", w, h);
            dress = new Chunks("Dressing", w, h);
            veg = new Chunks("Trees", w, h);
            far = new Chunks("Far", w, h);
            farVeg = new Chunks("FarTrees", w, h);
            cars = new Chunks("ParkedCars", w, h);
            solids = new ColliderBoxes(ground);

            GroundTiles();
            Markings();
            Buildings();
            Lamps();
            Safehouse();
            StreetFurniture();
            StreetDetails();
            Vegetation();
            Coast();
            ParkedAndProps();
            Round7();   // Paloma Canyon Road, the Ember Hill tunnel, the marina, the beach pitch, the arcade (CityRound7*.cs)

            BakeChunks();
            Spill();
            Puddles();
            Water();
            Backdrop();
            BuildSeconds = (float)clock.Elapsed.TotalSeconds;
            Debug.Log($"[NG World] {d.Name}: {ChunkCount} chunks, {Vertices / 1000}k vertices, {Triangles / 1000}k triangles, {SignCount} signs, {PlainFolded} plain sub-meshes folded, built in {BuildSeconds:0.00}s");
            return root;
        }

        static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093 ^ b * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xFFFF) / 65535f;
            }
        }

        // MARK: Ground

        /// <summary>Every tile's surface: asphalt, raised sidewalks with kerbs, lots, parks, quays, sand, grass.</summary>
        void GroundTiles()
        {
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    // Round 7: the canyon road, its car park and the cut rock are drawn raised by CityRound7.cs.
                    if (Round7Owns(c, r)) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    var b = ground.At(x0 + 5, z0 + 5);
                    var k = K(c, r);
                    char lu = LU(c, r);
                    float hv = Hash(c * 7 + 1, r * 13 + 5);
                    var tone = C(0.94f + 0.12f * hv, 0.94f + 0.12f * hv, 0.94f + 0.12f * hv);
                    switch (k)
                    {
                        case TileKind.Road:
                        case TileKind.Highway:
                        case TileKind.Bridge:
                            b.AFloor(gnd, x0, z0, x1, z1, 0f, hv < 0.3f ? CityAtlas.AsphaltPatched : CityAtlas.Asphalt, tone);
                            break;
                        case TileKind.Sidewalk:
                            RaisedA(b, CityAtlas.Sidewalk, tone, c, r, x0, z0, x1, z1, Kerb);
                            break;
                        case TileKind.Plaza:
                            if (lu == 'K') { Boardwalk(b, c, r, x0, z0, x1, z1); break; }
                            if (lu == 'Z') { RaisedA(b, CityAtlas.Pavers, tone, c, r, x0, z0, x1, z1, Kerb); break; }
                            if (lu == 'H') { RaisedA(b, hv < 0.5f ? CityAtlas.DryGrass : CityAtlas.Lawn, W32, c, r, x0, z0, x1, z1, Kerb); break; }
                            RaisedA(b, CityAtlas.Lawn, W32, c, r, x0, z0, x1, z1, Kerb);
                            break;
                        case TileKind.Alley:
                        case TileKind.Safehouse:
                            if (lu == 'P') b.AFloor(gnd, x0, z0, x1, z1, 0.02f, CityAtlas.LotAsphalt, tone);
                            else if (lu == 'G' || lu == 'W') b.AFloor(gnd, x0, z0, x1, z1, 0.02f, CityAtlas.Quay, C(1.25f, 1.25f, 1.22f));
                            else b.AFloor(gnd, x0, z0, x1, z1, 0.02f, CityAtlas.AsphaltPatched, C(0.8f, 0.78f, 0.76f));
                            break;
                        case TileKind.Dock:
                            if (lu == 'R') { PierDeck(b, c, r, x0, z0, x1, z1); break; }
                            RaisedA(b, CityAtlas.Quay, tone, c, r, x0, z0, x1, z1, 0f);
                            break;
                        case TileKind.Container:
                            b.AFloor(gnd, x0, z0, x1, z1, 0f, CityAtlas.Quay, tone);
                            Containers(props.At(x0 + 5, z0 + 5), c, r, x0, z0);
                            break;
                        case TileKind.Fence:
                            if (lu == 's' || lu == 'm') { Verge(b, c, r, x0, z0, x1, z1, lu == 'm'); break; }
                            b.AFloor(gnd, x0, z0, x1, z1, 0f, CityAtlas.Quay, tone);
                            FenceTile(props.At(x0 + 5, z0 + 5), c, r, x0, z0, x1, z1);
                            break;
                        case TileKind.Water:
                            break;
                        case TileKind.Sand:
                            // Tiles at the water's edge slope into it (CityCoast.Coast draws those).
                            if (NearWater(c, r)) break;
                            b.AFloor(gnd, x0, z0, x1, z1, 0.05f, CityAtlas.Sand, C(1f, 1f, 1f));
                            break;
                        case TileKind.Grass:
                        case TileKind.Forest:
                            b.AFloor(gnd, x0, z0, x1, z1, 0.05f, hv < 0.25f ? CityAtlas.IcePlant : CityAtlas.DryGrass, W32);
                            break;
                        case TileKind.Rock:
                            RockTile(b, c, r, x0, z0, x1, z1);
                            break;
                        case TileKind.Landmark:
                            PierDeck(b, c, r, x0, z0, x1, z1);
                            break;
                        default:
                            // Under buildings: a paved pad (yards and gardens are drawn by the lot builders).
                            b.AFloor(gnd, x0, z0, x1, z1, Kerb, CityAtlas.Sidewalk, tone);
                            break;
                    }
                }
        }

        bool NearWater(int c, int r)
        {
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    if (K(c + i, r + j) == TileKind.Water) return true;
            return false;
        }

        /// <summary>A raised atlas tile with kerb faces wherever the neighbour is lower (road or water).</summary>
        void RaisedA(MeshBuilder b, CityAtlas.CellInfo cell, Color32 tint, int c, int r, float x0, float z0, float x1, float z1, float h)
        {
            b.AFloor(gnd, x0, z0, x1, z1, h, cell, tint);
            float Drop(int cc, int rr)
            {
                var k = K(cc, rr);
                if (k == TileKind.Water) return -3f;
                if (k.IsRoad() || k == TileKind.Alley || k == TileKind.Sand) return 0f;
                return h;
            }
            void Face(float lo, Vector3 a, Vector3 e, int nc, int nr)
            {
                if (lo >= h) return;
                if (lo < -1)
                {
                    // Quay wall down into the water.
                    b.Wall(gnd, a, e, lo, h, CityAtlas.Block, C(0.62f, 0.6f, 0.56f));
                    return;
                }
                b.Quad(KerbMat(c, r, nc, nr), new Vector3(a.x, lo, a.z), new Vector3(a.x, h, a.z), new Vector3(e.x, h, e.z), new Vector3(e.x, lo, e.z),
                       new Vector2(0, lo), new Vector2(0, h), new Vector2(Tile, h), new Vector2(Tile, lo));
            }
            // Row r-1 is north (+z side).
            Face(Drop(c, r + 1), new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), c, r + 1);   // south edge, faces -z
            Face(Drop(c, r - 1), new Vector3(x1, 0, z1), new Vector3(x0, 0, z1), c, r - 1);   // north edge, faces +z
            Face(Drop(c - 1, r), new Vector3(x0, 0, z1), new Vector3(x0, 0, z0), c - 1, r);   // west, faces -x
            Face(Drop(c + 1, r), new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), c + 1, r);   // east, faces +x
        }

        /// <summary>The old raised tile (kept for the dressing helpers that still use the plain materials).</summary>
        void Raised(MeshBuilder b, Material top, int c, int r, float x0, float z0, float x1, float z1, float h, float uv)
        {
            b.Floor(top, x0, z0, x1, z1, h, uv);
        }

        int RunV(int c, int r)
        {
            int n = 1;
            for (int k = r - 1; Road(c, k); k--) n++;
            for (int k = r + 1; Road(c, k); k++) n++;
            return n;
        }

        int RunH(int c, int r)
        {
            int n = 1;
            for (int k = c - 1; Road(k, r); k--) n++;
            for (int k = c + 1; Road(k, r); k++) n++;
            return n;
        }

        // MARK: Markings

        /// <summary>Centre lines (double yellow), dashed lane lines, stop lines and crosswalks on two-lane streets;
        /// four lanes and a double yellow on the boulevard; lane lines, edge lines and chevrons on the expressway.</summary>
        void Markings()
        {
            const float y = 0.012f;
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (!Road(c, r) || Round7Owns(c, r)) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    var b = marks.At(x0 + 5, z0 + 5);
                    if (K(c, r) == TileKind.Highway && d.Flow(new TileCoord(c, r)) != 0) { HighwayMarks(b, c, r, x0, z0, x1, z1); continue; }
                    int v = RunV(c, r), h = RunH(c, r);
                    bool hStreet = (v == 2 || v == 4) && h > 2, vStreet = h == 2 && v > 2;
                    if (hStreet && v == 4)
                    {
                        BoulevardMarks(b, c, r, x0, z0, x1, z1);
                        continue;
                    }
                    if (hStreet)
                    {
                        bool upper = Road(c, r + 1);      // partner to the south: centre at z0
                        float zc = upper ? z0 : z1;
                        bool nearCross = !(RunV(c - 1, r) == 2) || !(RunV(c + 1, r) == 2);
                        if (!nearCross)
                        {
                            b.Floor(yellow, x0, zc - 0.22f, x1, zc - 0.1f, y);
                            b.Floor(yellow, x0, zc + 0.1f, x1, zc + 0.22f, y);
                            float zl = upper ? z0 + 5f : z1 - 5f;
                            for (float x = x0 + 1f; x < x1; x += 5f) b.Floor(line, x, zl - 0.08f, x + 2.5f, zl + 0.08f, y);
                            if (BikeLane(c, r))
                            {
                                float zb = upper ? z1 - 1.8f : z0 + 1.8f;
                                b.Floor(line, x0, zb - 0.08f, x1, zb + 0.08f, y);
                                if ((c + r) % 3 == 0) BikeSymbol(b, new Vector3((x0 + x1) / 2, y, upper ? z1 - 0.9f : z0 + 0.9f), upper ? 90f : -90f);
                            }
                        }
                        else
                        {
                            bool crossWest = RunV(c - 1, r) != 2;
                            float xe = crossWest ? x0 : x1;
                            float dir = crossWest ? 1 : -1;
                            // Continental crosswalk then a stop line on the approach side.
                            for (float z = z0 + 0.6f; z < z1 - 0.4f; z += 1.2f)
                                b.Floor(line, Mathf.Min(xe + dir * 0.6f, xe + dir * 3.6f), z, Mathf.Max(xe + dir * 0.6f, xe + dir * 3.6f), z + 0.6f, y);
                            bool approach = upper ? !crossWest : crossWest;   // traffic keeps right
                            if (approach) b.Floor(line, Mathf.Min(xe + dir * 4.2f, xe + dir * 4.6f), z0, Mathf.Max(xe + dir * 4.2f, xe + dir * 4.6f), z1, y);
                        }
                    }
                    else if (vStreet)
                    {
                        bool right = Road(c - 1, r);      // partner to the west: centre at x0
                        float xc = right ? x0 : x1;
                        bool nearCross = !(RunH(c, r - 1) == 2) || !(RunH(c, r + 1) == 2);
                        if (!nearCross)
                        {
                            b.Floor(yellow, xc - 0.22f, z0, xc - 0.1f, z1, y);
                            b.Floor(yellow, xc + 0.1f, z0, xc + 0.22f, z1, y);
                            float xl = right ? x0 + 5f : x1 - 5f;
                            for (float z = z0 + 1f; z < z1; z += 5f) b.Floor(line, xl - 0.08f, z, xl + 0.08f, z + 2.5f, y);
                            if (BikeLane(c, r))
                            {
                                float xb = right ? x1 - 1.8f : x0 + 1.8f;
                                b.Floor(line, xb - 0.08f, z0, xb + 0.08f, z1, y);
                                if ((c + r) % 3 == 0) BikeSymbol(b, new Vector3(right ? x1 - 0.9f : x0 + 0.9f, y, (z0 + z1) / 2), right ? 0f : 180f);
                            }
                        }
                        else
                        {
                            bool crossNorth = RunH(c, r - 1) != 2;
                            float ze = crossNorth ? z1 : z0;
                            float dir = crossNorth ? -1 : 1;
                            for (float x = x0 + 0.6f; x < x1 - 0.4f; x += 1.2f)
                                b.Floor(line, x, Mathf.Min(ze + dir * 0.6f, ze + dir * 3.6f), x + 0.6f, Mathf.Max(ze + dir * 0.6f, ze + dir * 3.6f), y);
                        }
                    }
                }
        }

        /// <summary>Streets with a painted bike lane: Gaslight Street, Calle Alba, Crest Road and Tide Road.</summary>
        bool BikeLane(int c, int r)
        {
            var s = d.StreetAt(new TileCoord(c, r));
            return s == "Gaslight Street" || s == "Calle Alba" || s == "Crest Road" || s == "Tide Road";
        }

        void BikeSymbol(MeshBuilder b, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0, yaw, 0);
            void Bar(float ax, float az, float bx, float bz) { var p = at + q * new Vector3(ax, 0, az); var e = at + q * new Vector3(bx, 0, bz); b.Beam(line, p, e, 0.07f); }
            // Two wheels (squares are fine at road scale), a frame and a rider's arrow.
            for (int k = 0; k < 8; k++)
            {
                float a0 = k * Mathf.PI / 4, a1 = (k + 1) * Mathf.PI / 4;
                Bar(-0.45f + Mathf.Cos(a0) * 0.28f, Mathf.Sin(a0) * 0.28f, -0.45f + Mathf.Cos(a1) * 0.28f, Mathf.Sin(a1) * 0.28f);
                Bar(0.45f + Mathf.Cos(a0) * 0.28f, Mathf.Sin(a0) * 0.28f, 0.45f + Mathf.Cos(a1) * 0.28f, Mathf.Sin(a1) * 0.28f);
            }
            Bar(-0.45f, 0, 0, 0.35f); Bar(0, 0.35f, 0.45f, 0); Bar(-0.1f, 0f, 0.3f, 0.4f);
        }

        void BoulevardMarks(MeshBuilder b, int c, int r, float x0, float z0, float x1, float z1)
        {
            const float y = 0.012f;
            // Rows of the four-lane boulevard, north to south: 0..3. The centre is between rows 1 and 2.
            int top = r; while (Road(c, top - 1)) top--;
            int lane = r - top;
            bool nearCross = RunV(c - 1, r) != 4 || RunV(c + 1, r) != 4;
            if (nearCross)
            {
                bool crossWest = RunV(c - 1, r) != 4;
                float xe = crossWest ? x0 : x1, dir = crossWest ? 1 : -1;
                for (float z = z0 + 0.6f; z < z1 - 0.4f; z += 1.2f)
                    b.Floor(line, Mathf.Min(xe + dir * 0.6f, xe + dir * 3.6f), z, Mathf.Max(xe + dir * 0.6f, xe + dir * 3.6f), z + 0.6f, y);
                return;
            }
            if (lane == 1) { b.Floor(yellow, x0, z0 + 0.1f, x1, z0 + 0.22f, y); b.Floor(yellow, x0, z0 - 0.22f, x1, z0 - 0.1f, y); }
            if (lane == 0 || lane == 2)
                for (float x = x0 + 1f; x < x1; x += 5f) b.Floor(line, x, z0 - 0.08f, x + 2.5f, z0 + 0.08f, y);
        }

        void HighwayMarks(MeshBuilder b, int c, int r, float x0, float z0, float x1, float z1)
        {
            const float y = 0.012f;
            int f = d.Flow(new TileCoord(c, r));
            // Carriageway rows: westbound 44-45 (median to the south), eastbound 47-48 (median to the north).
            bool medianSouth = K(c, r + 1) == TileKind.Fence || (K(c, r + 1) == TileKind.Highway && K(c, r + 2) == TileKind.Fence);
            bool innerRow = (f < 0 && K(c, r + 1) == TileKind.Fence) || (f > 0 && K(c, r - 1) == TileKind.Fence);
            bool cross = K(c, r + 1) == TileKind.Highway && K(c, r - 1) == TileKind.Highway && (K(c, r + 2) == TileKind.Highway || K(c, r - 2) == TileKind.Highway);
            if (cross) return;
            if (innerRow)
            {
                // Yellow edge line by the median, then a lane line.
                float ze = f < 0 ? z0 + 0.9f : z1 - 0.9f;
                b.Floor(yellow, x0, ze - 0.08f, x1, ze + 0.08f, y);
                float zl = f < 0 ? z0 + 4.6f : z1 - 4.6f;
                for (float x = x0 + 0.5f; x < x1; x += 7f) b.Floor(line, x, zl - 0.08f, x + 3f, zl + 0.08f, y);
                // The lane line on the shared edge between the two carriageway rows.
                float zs = f < 0 ? z1 : z0;
                for (float x = x0 + 4f; x < x1; x += 7f) b.Floor(line, x, zs - 0.08f, x + 3f, zs + 0.08f, y);
            }
            else
            {
                float zl = f < 0 ? z1 - 5.6f : z0 + 5.6f;
                for (float x = x0 + 0.5f; x < x1; x += 7f) b.Floor(line, x, zl - 0.08f, x + 3f, zl + 0.08f, y);
                // White edge line by the shoulder (unless a ramp opens here).
                float ze = f < 0 ? z1 - 2.2f : z0 + 2.2f;
                bool ramp = f < 0 ? Road(c, r - 1) : Road(c, r + 1);
                if (!ramp) b.Floor(line, x0, ze - 0.1f, x1, ze + 0.1f, y);
                else
                    for (float x = x0 + 0.5f; x < x1; x += 2.5f) b.Floor(line, x, ze - 0.1f, x + 1.2f, ze + 0.1f, y);
            }
            _ = medianSouth;
        }

        // MARK: Baking

        /// <summary>Screen height (fraction) above which a chunk shows everything (dressing and parked cars included).</summary>
        public const float LodFull = 1.1f;          // round 6: ~130 m (was 1.0, ~145 m)
        /// <summary>Round 6: plain-colour sub-meshes folded into the shared vertex-coloured material at bake time.</summary>
        public int PlainFolded { get; private set; }
        /// <summary>Round 6 diagnostics: when set before Build, every chunk layer's sub-mesh materials are counted here
        /// ("Layer/material" -> chunks using it).</summary>
        public static Dictionary<string, int> MaterialCensus;

        void BakeChunks()
        {
            int n = ground.Count;
            var roots = new Transform[n];
            for (int i = 0; i < n; i++)
            {
                roots[i] = new GameObject($"Chunk {i % ground.NX},{i / ground.NX}").transform;
                roots[i].SetParent(root, false);
            }
            var lod0 = new List<Renderer>();
            var lod1 = new List<Renderer>();
            var lodMid = new List<Renderer>();
            for (int i = 0; i < n; i++)
            {
                lod0.Clear(); lod1.Clear(); lodMid.Clear();
                Renderer Bake(Chunks layer, bool shadows, bool receive = true)
                {
                    var mb = layer[i];
                    if (mb.Empty) return null;
                    // Round 6: plain colours share one vertex-coloured material (a few draws a chunk, not dozens).
                    PlainFolded += mb.MergePlain(Mats.PlainCity());
                    if (MaterialCensus != null) mb.Census(layer.Name, MaterialCensus);
                    Vertices += mb.VertexCount;
                    Triangles += mb.TriangleCount;
                    return mb.Bake(layer.Name, roots[i], shadows, receive, keepReadable: false).GetComponent<Renderer>();
                }
                Bake(ground, false);
                var mk = Bake(marks, false);
                var bl = Bake(blocks, true);
                var pr = Bake(props, true);
                var dr = Bake(dress, false);
                var vg = Bake(veg, true);
                var cr = Bake(cars, true);
                var fr = Bake(far, false);
                var fv = Bake(farVeg, false);
                foreach (var r in new[] { mk, bl, pr, dr, vg, cr }) if (r != null) lod0.Add(r);
                foreach (var r in new[] { mk, bl, pr, vg }) if (r != null) lodMid.Add(r);
                foreach (var r in new[] { fr, fv, mk }) if (r != null) lod1.Add(r);
                if (lod0.Count == 0 && lod1.Count == 0) continue;
                var lg = roots[i].gameObject.AddComponent<LODGroup>();
                lg.localReferencePoint = new Vector3((i % ground.NX + 0.5f) * Chunks.Size, 20f, (i / ground.NX + 0.5f) * Chunks.Size);
                lg.size = Chunks.Size;
                // Full detail within roughly 230 m of the chunk's centre (60° view), the merged far version to the fog.
                // Round 5 (performance): full detail within ~145 m of the chunk's centre; out to ~240 m without the
                // small dressing and the parked scenery cars; then the merged far version to the fog.
                // Round 6 (draw calls): full detail within ~130 m, without dressing and parked cars to ~220 m.
                lg.SetLODs(new[] { new LOD(LodFull, lod0.ToArray()), new LOD(0.66f, lodMid.ToArray()), new LOD(0.02f, lod1.ToArray()) });
                ChunkCount++;
            }
            solids.Bake(roots);
        }
    }
}
