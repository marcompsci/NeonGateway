using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Builds Port Aurora from the district's tile map: asphalt with lane lines and crossings,
    /// raised kerbs and paving, parks with trees, buildings extruded from each block (shopfronts on
    /// the ground floor, facades above, rooftop plant), container stacks on the docks, quay walls
    /// and the bay. Everything is merged into a handful of meshes per material.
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

        Material asphalt, paving, plaza, grass, dock, curb, roof, roofPlant, line, yellow, water, quay, alley, fence, lampPole, lampHead, trunk, leaves, shop;
        MeshBuilder dress;
        Material[] facades, containers;

        public CityBuilder(District district, Transform parent)
        {
            d = district;
            root = new GameObject("City").transform;
            root.SetParent(parent, false);
        }

        float Size(int tiles) => tiles * Tile;
        bool In(int c, int r) => c >= 0 && r >= 0 && c < d.Cols && r < d.Rows;
        TileKind K(int c, int r) => In(c, r) ? d.Tile(new TileCoord(c, r)) : TileKind.Water;
        bool Road(int c, int r) => In(c, r) && K(c, r).IsRoad();

        /// <summary>World rectangle of tile (c, r): x from c*10, z from (rows-1-r)*10.</summary>
        void Rect(int c, int r, out float x0, out float z0, out float x1, out float z1)
        {
            x0 = c * Tile; x1 = x0 + Tile;
            z0 = (d.Rows - 1 - r) * Tile; z1 = z0 + Tile;
        }

        void MakeMaterials()
        {
            var asphaltTex = Textures.Asphalt();
            var black = Textures.Black();
            asphalt = Mats.Mapped("c.asphalt", asphaltTex, black, Color.black, 0.32f);
            paving = Mats.Mapped("c.paving", Textures.Paving(new Color(0.62f, 0.6f, 0.57f)), black, Color.black, 0.3f);
            plaza = Mats.Mapped("c.plaza", Textures.Paving(new Color(0.66f, 0.58f, 0.5f)), black, Color.black, 0.3f);
            alley = Mats.Mapped("c.alley", Textures.Paving(new Color(0.38f, 0.36f, 0.35f)), black, Color.black, 0.25f);
            grass = Mats.Mapped("c.grass", Textures.Grass(), black, Color.black, 0.15f);
            dock = Mats.Mapped("c.dock", Textures.Paving(new Color(0.46f, 0.46f, 0.47f)), black, Color.black, 0.2f);
            curb = Mats.Lit("c.curb", new Color(0.6f, 0.6f, 0.58f), 0.3f);
            roof = Mats.Lit("c.roof", new Color(0.2f, 0.2f, 0.22f), 0.25f);
            roofPlant = Mats.Lit("c.plant", new Color(0.45f, 0.47f, 0.5f), 0.45f, 0.6f);
            line = Mats.Lit("c.line", new Color(0.85f, 0.85f, 0.82f), 0.4f);
            yellow = Mats.Lit("c.yellow", new Color(0.85f, 0.65f, 0.12f), 0.4f);
            water = Mats.Clear("c.water", new Color(0.03f, 0.1f, 0.14f, 0.92f), 0.97f, 0.1f);
            quay = Mats.Lit("c.quay", new Color(0.32f, 0.31f, 0.3f), 0.2f);
            fence = Mats.Lit("c.fence", new Color(0.5f, 0.52f, 0.55f), 0.5f, 0.8f);
            lampPole = Mats.Lit("c.pole", new Color(0.12f, 0.13f, 0.14f), 0.5f, 0.7f);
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

        /// <summary>The city built most recently (preview shots reach it for wet roads).</summary>
        public static CityBuilder Last { get; private set; }

        public Transform Build()
        {
            Last = this;
            MakeMaterials();
            var ground = new MeshBuilder();
            var marks = new MeshBuilder();
            var blocks = new MeshBuilder();
            var props = new MeshBuilder();

            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    var k = K(c, r);
                    switch (k)
                    {
                        case TileKind.Road:
                        case TileKind.Highway:
                        case TileKind.Bridge:
                            ground.Floor(asphalt, x0, z0, x1, z1, 0f, 0.25f);
                            break;
                        case TileKind.Sidewalk:
                            Raised(ground, paving, c, r, x0, z0, x1, z1, Kerb, 1f / 3f);
                            break;
                        case TileKind.Plaza:
                            Raised(ground, grass, c, r, x0, z0, x1, z1, Kerb, 0.25f);
                            Tree(props, x0 + Tile / 2 + (Hash(c, r) - 0.5f) * 4, z0 + Tile / 2 + (Hash(r, c) - 0.5f) * 4, 0.8f + 0.5f * Hash(c * 3, r));
                            break;
                        case TileKind.Alley:
                            ground.Floor(alley, x0, z0, x1, z1, 0.02f, 1f / 3f);
                            break;
                        case TileKind.Safehouse:
                            ground.Floor(alley, x0, z0, x1, z1, 0.02f, 1f / 3f);
                            break;
                        case TileKind.Dock:
                            Raised(ground, dock, c, r, x0, z0, x1, z1, 0f, 1f / 3f);
                            break;
                        case TileKind.Container:
                            ground.Floor(dock, x0, z0, x1, z1, 0f, 1f / 3f);
                            Containers(props, c, r, x0, z0);
                            break;
                        case TileKind.Fence:
                            ground.Floor(dock, x0, z0, x1, z1, 0f, 1f / 3f);
                            FenceTile(props, c, r, x0, z0, x1, z1);
                            break;
                        case TileKind.Water:
                            break;
                        case TileKind.Grass:
                        case TileKind.Forest:
                            ground.Floor(grass, x0, z0, x1, z1, 0f, 0.25f);
                            break;
                        default:
                            ground.Floor(paving, x0, z0, x1, z1, Kerb, 1f / 3f);
                            break;
                    }
                }

            MakeDressingMaterials();
            dress = new MeshBuilder();
            Markings(marks);
            Buildings(blocks);
            Lamps(props);
            Safehouse(blocks);
            StreetFurniture(dress, props);

            ground.Bake("Ground", root, shadows: false);
            marks.Bake("Markings", root, shadows: false);
            blocks.Bake("Buildings", root).AddComponent<MeshCollider>();
            props.Bake("Props", root);
            dress.Bake("Dressing", root, shadows: false);
            Spill();
            Puddles();
            Water();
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

        /// <summary>A raised tile with kerb faces wherever the neighbour is lower (road or water).</summary>
        void Raised(MeshBuilder b, Material top, int c, int r, float x0, float z0, float x1, float z1, float h, float uv)
        {
            b.Floor(top, x0, z0, x1, z1, h, uv);
            float drop(int cc, int rr)
            {
                var k = K(cc, rr);
                if (k == TileKind.Water) return -3f;
                if (k.IsRoad()) return 0f;
                return h;
            }
            void face(float lo, Vector3 a, Vector3 e)
            {
                if (lo >= h) return;
                var mat = lo < -1 ? quay : curb;
                b.Quad(mat, new Vector3(a.x, lo, a.z), new Vector3(a.x, h, a.z), new Vector3(e.x, h, e.z), new Vector3(e.x, lo, e.z),
                       new Vector2(0, lo), new Vector2(0, h), new Vector2(Tile, h), new Vector2(Tile, lo));
            }
            // Row r-1 is north (+z side).
            face(drop(c, r + 1), new Vector3(x0, 0, z0), new Vector3(x1, 0, z0));   // south edge, faces -z
            face(drop(c, r - 1), new Vector3(x1, 0, z1), new Vector3(x0, 0, z1));   // north edge, faces +z
            face(drop(c - 1, r), new Vector3(x0, 0, z1), new Vector3(x0, 0, z0));   // west, faces -x
            face(drop(c + 1, r), new Vector3(x1, 0, z0), new Vector3(x1, 0, z1));   // east, faces +x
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

        /// <summary>Centre lines (double yellow), dashed lane lines, stop lines and zebra crossings.</summary>
        void Markings(MeshBuilder b)
        {
            const float y = 0.012f;
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (!Road(c, r)) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    int v = RunV(c, r), h = RunH(c, r);
                    bool hStreet = v == 2 && h > 2, vStreet = h == 2 && v > 2;
                    if (hStreet)
                    {
                        // The street's centre is the shared edge with its partner row.
                        bool upper = Road(c, r + 1);      // partner to the south: centre at z0
                        float zc = upper ? z0 : z1;
                        bool nearCross = !(RunV(c - 1, r) == 2) || !(RunV(c + 1, r) == 2);
                        if (!nearCross)
                        {
                            b.Floor(yellow, x0, zc - 0.22f, x1, zc - 0.1f, y);
                            b.Floor(yellow, x0, zc + 0.1f, x1, zc + 0.22f, y);
                            float zl = upper ? z0 + 5f : z1 - 5f;
                            for (float x = x0 + 1f; x < x1; x += 5f) b.Floor(line, x, zl - 0.08f, x + 2.5f, zl + 0.08f, y);
                        }
                        else
                        {
                            bool crossWest = RunV(c - 1, r) != 2;
                            float xe = crossWest ? x0 : x1;
                            float dir = crossWest ? 1 : -1;
                            // Zebra crossing then a stop line on the approach side.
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

        /// <summary>Each connected block of building tiles becomes one building (or a row of them).</summary>
        void Buildings(MeshBuilder b)
        {
            var seen = new bool[d.Cols, d.Rows];
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (seen[c, r] || K(c, r) != TileKind.Building) continue;
                    // Flood fill the block.
                    var tiles = new List<(int c, int r)>();
                    var q = new Queue<(int, int)>();
                    q.Enqueue((c, r)); seen[c, r] = true;
                    while (q.Count > 0)
                    {
                        var (cc, rr) = q.Dequeue();
                        tiles.Add((cc, rr));
                        foreach (var (dc, dr) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            int nc = cc + dc, nr = rr + dr;
                            if (In(nc, nr) && !seen[nc, nr] && K(nc, nr) == TileKind.Building) { seen[nc, nr] = true; q.Enqueue((nc, nr)); }
                        }
                    }
                    Block(b, tiles);
                }
        }

        void Block(MeshBuilder b, List<(int c, int r)> tiles)
        {
            int minC = int.MaxValue, maxC = int.MinValue, minR = int.MaxValue, maxR = int.MinValue;
            foreach (var t in tiles) { minC = Mathf.Min(minC, t.c); maxC = Mathf.Max(maxC, t.c); minR = Mathf.Min(minR, t.r); maxR = Mathf.Max(maxR, t.r); }
            bool rect = tiles.Count == (maxC - minC + 1) * (maxR - minR + 1);
            bool edge = minC == 0 || minR == 0 || maxC >= d.Cols - 3 || maxR == d.Rows - 1;
            float seed = Hash(minC * 31 + maxC, minR * 17 + maxR);
            // Downtown (rows 11-34) is taller; the map edge is a wall of mid-rise.
            bool downtown = minR >= 11 && maxR <= 34 && !edge;
            float height = edge ? 22f + 14f * seed : downtown ? 28f + 46f * seed * seed : 14f + 16f * seed;
            int style = Mathf.FloorToInt(Hash(minC, minR * 3) * 5) % 5;
            if (downtown && seed > 0.6f) style = 2;
            var facade = facades[style];
            if (rect && !edge && tiles.Count >= 4)
            {
                // Split big blocks into two or three buildings of different heights.
                int w = maxC - minC + 1;
                int parts = w >= 4 ? 2 : 1;
                for (int p = 0; p < parts; p++)
                {
                    int c0 = minC + p * w / parts, c1 = minC + (p + 1) * w / parts - 1;
                    float hh = height * (p == 0 ? 1f : 0.6f + 0.5f * Hash(c0, minR));
                    var fac = p == 0 ? facade : facades[(style + 1 + p) % 5];
                    Tower(b, c0, c1, minR, maxR, hh, fac, downtown && hh > 40f);
                }
            }
            else
            {
                foreach (var (c, r) in tiles)
                {
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    float hh = height;
                    BoxUV(b, facade, roof, new Vector3(x0, 0, z0), new Vector3(x1, hh, z1), 1f / 12f, 1f / 12.8f);
                }
            }
        }

        /// <summary>A building on tiles c0..c1 × r0..r1: shopfront band, facade above, parapet and
        /// roof plant; tall ones get a setback crown.</summary>
        void Tower(MeshBuilder b, int c0, int c1, int r0, int r1, float h, Material facade, bool crown)
        {
            Rect(c0, r1, out float x0, out float z0, out _, out _);
            Rect(c1, r0, out _, out _, out float x1, out float z1);
            const float inset = 0.6f;
            x0 += inset; z0 += inset; x1 -= inset; z1 -= inset;
            const float shopH = 4.5f;
            // Shopfront band (UV: 6 m × 4.5 m per tile of texture).
            BoxUV(b, shop, null, new Vector3(x0, 0, z0), new Vector3(x1, shopH, z1), 1f / 6f, 1f / shopH);
            // Canopy ledge.
            b.Box(curb, curb, new Vector3(x0 - 0.4f, shopH, z0 - 0.4f), new Vector3(x1 + 0.4f, shopH + 0.35f, z1 + 0.4f));
            float top = crown ? h * 0.8f : h;
            BoxUV(b, facade, roof, new Vector3(x0, shopH + 0.35f, z0), new Vector3(x1, top, z1), 1f / 12f, 1f / 12.8f);
            // Parapet.
            b.Box(roof, roof, new Vector3(x0, top, z0), new Vector3(x1, top + 1.1f, z0 + 0.3f));
            b.Box(roof, roof, new Vector3(x0, top, z1 - 0.3f), new Vector3(x1, top + 1.1f, z1));
            b.Box(roof, roof, new Vector3(x0, top, z0), new Vector3(x0 + 0.3f, top + 1.1f, z1));
            b.Box(roof, roof, new Vector3(x1 - 0.3f, top, z0), new Vector3(x1, top + 1.1f, z1));
            if (crown)
            {
                float m = Mathf.Min(x1 - x0, z1 - z0) * 0.18f;
                BoxUV(b, facade, roof, new Vector3(x0 + m, top, z0 + m), new Vector3(x1 - m, h, z1 - m), 1f / 12f, 1f / 12.8f);
                b.Box(roofPlant, roofPlant, new Vector3((x0 + x1) / 2 - 0.15f, h, (z0 + z1) / 2 - 0.15f), new Vector3((x0 + x1) / 2 + 0.15f, h + 8f, (z0 + z1) / 2 + 0.15f));
            }
            else
            {
                // Rooftop plant: an AC unit and a water tank box.
                float cx = x0 + (x1 - x0) * (0.3f + 0.4f * Hash(c0, r0)), cz = z0 + (z1 - z0) * 0.4f;
                b.Box(roofPlant, roofPlant, new Vector3(cx - 1.5f, top, cz - 1f), new Vector3(cx + 1.5f, top + 1.6f, cz + 1f));
                b.Box(roof, roof, new Vector3(cx + 2.5f, top, cz + 1.5f), new Vector3(cx + 4f, top + 2.6f, cz + 3f));
                Rooftop(dress, x0, z0, x1, z1, top, c0, r0);
            }
            Frontage(dress, x0, z0, x1, z1, shopH, top, facade, c0 * 31 + r0);
        }

        /// <summary>A box whose sides use separate u/v scales (facade tiles aren't square).</summary>
        void BoxUV(MeshBuilder b, Material side, Material topMat, Vector3 min, Vector3 max, float us, float vs)
        {
            float x0 = min.x, y0 = min.y, z0 = min.z, x1 = max.x, y1 = max.y, z1 = max.z;
            // v starts at the box bottom so floors line up with the shopfront ledge.
            float v0 = 0, v1 = (y1 - y0) * vs;
            b.Quad(side, new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0),
                   new Vector2(x0 * us, v0), new Vector2(x0 * us, v1), new Vector2(x1 * us, v1), new Vector2(x1 * us, v0));
            b.Quad(side, new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1),
                   new Vector2(-x1 * us, v0), new Vector2(-x1 * us, v1), new Vector2(-x0 * us, v1), new Vector2(-x0 * us, v0));
            b.Quad(side, new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0),
                   new Vector2(-z1 * us, v0), new Vector2(-z1 * us, v1), new Vector2(-z0 * us, v1), new Vector2(-z0 * us, v0));
            b.Quad(side, new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1),
                   new Vector2(z0 * us, v0), new Vector2(z0 * us, v1), new Vector2(z1 * us, v1), new Vector2(z1 * us, v0));
            if (topMat != null) b.Floor(topMat, x0, z0, x1, z1, y1, 0.2f);
        }

        void Containers(MeshBuilder b, int c, int r, float x0, float z0)
        {
            // Two rows of 6 m boxes, stacked one to three high.
            for (int row = 0; row < 2; row++)
            {
                int stack = 1 + Mathf.FloorToInt(Hash(c * 5 + row, r) * 2.99f);
                for (int s = 0; s < stack; s++)
                {
                    var m = containers[Mathf.FloorToInt(Hash(c + s * 13, r * 7 + row) * containers.Length) % containers.Length];
                    float zz = z0 + 1.2f + row * 3.0f + 1.8f;
                    float xx = x0 + 2f + Hash(r, c + s) * 1.0f;
                    b.Box(m, m, new Vector3(xx, s * 2.6f, zz), new Vector3(xx + 6.06f, (s + 1) * 2.6f - 0.02f, zz + 2.44f), uvScale: 0.5f);
                }
            }
        }

        void FenceTile(MeshBuilder b, int c, int r, float x0, float z0, float x1, float z1)
        {
            bool ns = K(c, r - 1) == TileKind.Fence || K(c, r + 1) == TileKind.Fence;
            float mx = (x0 + x1) / 2, mz = (z0 + z1) / 2;
            if (ns) b.Box(fence, fence, new Vector3(mx - 0.04f, 0, z0), new Vector3(mx + 0.04f, 2.4f, z1));
            else b.Box(fence, fence, new Vector3(x0, 0, mz - 0.04f), new Vector3(x1, 2.4f, mz + 0.04f));
        }

        /// <summary>A tree: a tapered trunk and a crown of faceted blobs in two greens (one of three shapes).</summary>
        void Tree(MeshBuilder b, float x, float z, float s)
        {
            int kind = Mathf.FloorToInt(Hash((int)(x * 7), (int)(z * 3)) * 3f) % 3;
            float trunkH = (kind == 2 ? 3.4f : 2.4f) * s;
            b.Cylinder(trunk, null, new Vector3(x, Kerb, z), 0.2f * s, trunkH * 0.55f, 6);
            b.Cylinder(trunk, trunk, new Vector3(x, Kerb + trunkH * 0.55f, z), 0.13f * s, trunkH * 0.5f, 6);
            float top = Kerb + trunkH;
            if (kind == 2)
            {
                // Tall and narrow (a poplar).
                b.Blob(leaves, new Vector3(x, top + 1.2f * s, z), new Vector3(1.1f, 2.4f, 1.1f) * s);
                b.Blob(leavesDark, new Vector3(x + 0.2f * s, top + 2.6f * s, z - 0.1f * s), new Vector3(0.8f, 1.6f, 0.8f) * s);
                return;
            }
            float w = kind == 0 ? 1.0f : 1.25f;
            b.Blob(leaves, new Vector3(x, top + 0.9f * s, z), new Vector3(1.9f * w, 1.4f, 1.9f * w) * s);
            b.Blob(leavesDark, new Vector3(x - 0.9f * s, top + 0.5f * s, z + 0.5f * s), new Vector3(1.2f * w, 1.0f, 1.2f * w) * s);
            b.Blob(leavesDark, new Vector3(x + 0.8f * s, top + 0.6f * s, z - 0.6f * s), new Vector3(1.1f * w, 1.0f, 1.1f * w) * s);
            b.Blob(leaves, new Vector3(x + 0.2f * s, top + 1.9f * s, z + 0.1f * s), new Vector3(1.2f * w, 1.0f, 1.2f * w) * s);
        }

        /// <summary>Street lamps on the kerbside of sidewalks, about every 20 m.</summary>
        void Lamps(MeshBuilder b)
        {
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (K(c, r) != TileKind.Sidewalk || (c + r) % 2 != 0) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    Vector3 p; Vector3 arm;
                    if (Road(c, r + 1)) { p = new Vector3((x0 + x1) / 2, Kerb, z0 + 0.6f); arm = new Vector3(0, 0, -1.6f); }
                    else if (Road(c, r - 1)) { p = new Vector3((x0 + x1) / 2, Kerb, z1 - 0.6f); arm = new Vector3(0, 0, 1.6f); }
                    else if (Road(c - 1, r)) { p = new Vector3(x0 + 0.6f, Kerb, (z0 + z1) / 2); arm = new Vector3(-1.6f, 0, 0); }
                    else if (Road(c + 1, r)) { p = new Vector3(x1 - 0.6f, Kerb, (z0 + z1) / 2); arm = new Vector3(1.6f, 0, 0); }
                    else continue;
                    b.Box(lampPole, lampPole, p + new Vector3(-0.09f, 0, -0.09f), p + new Vector3(0.09f, 7f, 0.09f));
                    var head = p + arm + Vector3.up * 6.9f;
                    var lo = Vector3.Min(p + Vector3.up * 6.9f, head) - new Vector3(0.06f, 0.06f, 0.06f);
                    var hi = Vector3.Max(p + Vector3.up * 6.9f, head) + new Vector3(0.06f, 0.06f, 0.06f);
                    b.Box(lampPole, lampPole, lo, hi);
                    b.Box(lampHead, lampPole, head + new Vector3(-0.35f, -0.18f, -0.25f), head + new Vector3(0.35f, 0.02f, 0.25f), bottom: true, bottomMat: lampHead);
                    LampPositions.Add(head + Vector3.down * 0.3f);
                }
        }

        void Safehouse(MeshBuilder b)
        {
            int minC = int.MaxValue, maxC = int.MinValue, minR = int.MaxValue, maxR = int.MinValue;
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                    if (K(c, r) == TileKind.Safehouse) { minC = Mathf.Min(minC, c); maxC = Mathf.Max(maxC, c); minR = Mathf.Min(minR, r); maxR = Mathf.Max(maxR, r); }
            if (minC == int.MaxValue) return;
            Rect(minC, maxR, out float x0, out float z0, out _, out _);
            Rect(maxC, minR, out _, out _, out float x1, out float z1);
            // A garage canopy: posts and a flat roof, open to the street.
            var m = facades[4];
            foreach (var x in new[] { x0 + 0.3f, x1 - 0.6f })
                foreach (var z in new[] { z0 + 0.3f, z1 - 0.6f })
                    b.Box(curb, curb, new Vector3(x, 0, z), new Vector3(x + 0.3f, 5f, z + 0.3f));
            b.Box(m, roof, new Vector3(x0, 5f, z0), new Vector3(x1, 5.8f, z1), bottom: true, bottomMat: roof);
            var sign = Mats.Glow("c.safesign", new Color(0.1f, 0.9f, 0.8f), new Color(0.2f, 2.4f, 2.2f));
            b.Box(sign, sign, new Vector3(x0 + 2f, 5.8f, z0 - 0.05f), new Vector3(x1 - 2f, 6.5f, z0 + 0.1f));
        }

        void Water()
        {
            var go = new MeshBuilder();
            float w = d.Cols * Tile, h = d.Rows * Tile;
            go.Floor(water, -400f, -400f, w + 400f, h + 400f, -0.8f, 0.05f);
            // Seabed under it so the water reads dark and deep.
            go.Floor(Mats.Lit("c.seabed", new Color(0.02f, 0.04f, 0.05f), 0.1f), -400f, -400f, w + 400f, h + 400f, -6f);
            go.Bake("Bay", root, shadows: false);
        }
    }
}
