using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// City dressing, baked with the rest of the city into a few combined meshes (one draw call per material):
    /// rooftop water tanks, AC units and antennas; awnings, balconies and shop signs on street-facing frontages;
    /// neon signs high on the taller buildings (a few flicker); benches, bins, hydrants, bus shelters and bollards;
    /// warm light spilling from the shopfronts at night; and the puddles that appear when it rains. Every sign name
    /// is invented (SignAtlas).
    /// </summary>
    public sealed partial class CityBuilder
    {
        Material leavesDark, signs, signsFlicker, metal, wood, hydrantRed, binMat, shelterGlass, spill, puddle;
        Material[] awnings;
        readonly List<(float x0, float z0, float x1, float z1)> spills = new List<(float, float, float, float)>();
        GameObject puddles, spillGo;
        Color signsNight, signsDay;
        int signCounter;

        /// <summary>How many shop / neon signs were placed (for the smoke test and the docs).</summary>
        public int SignCount { get; private set; }
        public int FurnitureCount { get; private set; }

        void MakeDressingMaterials()
        {
            leavesDark = Mats.Lit("c.leaves2", new Color(0.08f, 0.2f, 0.08f), 0.12f);
            SignAtlas.Textures(out var sa, out var se);
            signsDay = new Color(0.25f, 0.25f, 0.25f);
            signsNight = new Color(2.6f, 2.6f, 2.6f);
            signs = Mats.Mapped("c.signs", sa, se, signsDay, 0.6f);
            NightGlow.Add((signs, signsDay, signsNight));
            // The flickering ones are driven by TickNeon, not the day cycle list.
            signsFlicker = Mats.Mapped("c.signs.flicker", sa, se, signsDay, 0.6f);
            metal = Mats.Lit("c.metal", new Color(0.32f, 0.34f, 0.36f), 0.55f, 0.7f);
            wood = Mats.Lit("c.wood", new Color(0.36f, 0.22f, 0.12f), 0.3f);
            hydrantRed = Mats.Lit("c.hydrant", new Color(0.7f, 0.08f, 0.06f), 0.6f, 0.2f);
            binMat = Mats.Lit("c.bin", new Color(0.12f, 0.18f, 0.14f), 0.4f, 0.3f);
            shelterGlass = Mats.Clear("c.shelterglass", new Color(0.5f, 0.6f, 0.65f, 0.22f), 0.95f);
            awnings = new[]
            {
                Mats.Lit("c.awning0", new Color(0.62f, 0.1f, 0.18f), 0.25f),
                Mats.Lit("c.awning1", new Color(0.08f, 0.3f, 0.32f), 0.25f),
                Mats.Lit("c.awning2", new Color(0.7f, 0.45f, 0.1f), 0.25f),
                Mats.Lit("c.awning3", new Color(0.2f, 0.12f, 0.35f), 0.25f),
            };
            spill = Mats.Fx("c.spill", new Color(1f, 0.78f, 0.5f, 0f), Textures.SoftDot());
            puddle = Mats.Lit("c.puddle", new Color(0.015f, 0.017f, 0.02f), 0.97f, 0f);
        }

        /// <summary>The tile under world point (x, z).</summary>
        TileKind KAt(float x, float z) => K(Mathf.FloorToInt(x / Tile), d.Rows - 1 - Mathf.FloorToInt(z / Tile));

        // MARK: Roofs

        void Rooftop(MeshBuilder b, float x0, float z0, float x1, float z1, float top, int c0, int r0)
        {
            float h = Hash(c0 * 13, r0 * 7);
            if (h < 0.45f)
            {
                // A water tank on four legs.
                float tx = x0 + 2.2f + (x1 - x0 - 4.4f) * Hash(c0, r0 * 5), tz = z1 - 2.4f;
                for (int i = 0; i < 4; i++)
                {
                    float lx = tx + (i % 2 == 0 ? -0.8f : 0.8f), lz = tz + (i < 2 ? -0.8f : 0.8f);
                    b.Box(metal, metal, new Vector3(lx - 0.07f, top, lz - 0.07f), new Vector3(lx + 0.07f, top + 1.3f, lz + 0.07f));
                }
                b.Cylinder(wood, roof, new Vector3(tx, top + 1.3f, tz), 1.15f, 2.3f, 10);
                b.Cylinder(roof, roof, new Vector3(tx, top + 3.6f, tz), 0.5f, 0.45f, 8);
            }
            if (h > 0.6f)
            {
                // An antenna mast with cross bars.
                float ax = x1 - 1.2f, az = z0 + 1.2f;
                float mh = 4f + 4f * Hash(r0, c0);
                b.Box(metal, metal, new Vector3(ax - 0.05f, top, az - 0.05f), new Vector3(ax + 0.05f, top + mh, az + 0.05f));
                for (int k = 1; k <= 3; k++)
                {
                    float y = top + mh * (0.45f + 0.17f * k);
                    float w = 0.9f - 0.2f * k;
                    b.Box(metal, metal, new Vector3(ax - w, y, az - 0.03f), new Vector3(ax + w, y + 0.05f, az + 0.03f));
                }
            }
            // A row of small AC units with dark fan grilles.
            int units = 1 + Mathf.FloorToInt(Hash(c0 + 3, r0) * 3);
            for (int i = 0; i < units; i++)
            {
                float ux = x0 + 1.5f + i * 1.6f, uz = z0 + 1.4f;
                if (ux + 1.2f > x1 - 1f) break;
                b.Box(roofPlant, roofPlant, new Vector3(ux, top, uz), new Vector3(ux + 1.2f, top + 0.9f, uz + 1.0f));
                b.Cylinder(lampPole, null, new Vector3(ux + 0.6f, top + 0.9f, uz + 0.5f), 0.38f, 0.02f, 8);
            }
        }

        // MARK: Frontages

        void Frontage(MeshBuilder b, float x0, float z0, float x1, float z1, float shopH, float top, Material facade, int seed)
        {
            bool glass = facade == facades[2];
            for (int f = 0; f < 4; f++)
            {
                // Face f: 0 south (-z), 1 north (+z), 2 west (-x), 3 east (+x).
                Vector3 n = f == 0 ? Vector3.back : f == 1 ? Vector3.forward : f == 2 ? Vector3.left : Vector3.right;
                Vector3 a = f == 0 ? new Vector3(x0, 0, z0) : f == 1 ? new Vector3(x1, 0, z1) : f == 2 ? new Vector3(x0, 0, z1) : new Vector3(x1, 0, z0);
                Vector3 e = f == 0 ? new Vector3(x1, 0, z0) : f == 1 ? new Vector3(x0, 0, z1) : f == 2 ? new Vector3(x0, 0, z0) : new Vector3(x1, 0, z1);
                float len = (e - a).magnitude;
                if (len < 4f) continue;
                var mid = (a + e) * 0.5f;
                var outside = mid + n * 1.6f;
                var k = KAt(outside.x, outside.z);
                if (k != TileKind.Sidewalk && k != TileKind.Plaza && !k.IsRoad()) continue;
                var along = (e - a).normalized;
                float hf = Hash(seed + f * 101, seed * 7 + f);

                // Shop sign on the canopy ledge.
                int sign = (signCounter++ * 7 + seed) % SignAtlas.Names.Length;
                if (sign < 0) sign += SignAtlas.Names.Length;
                float sh = 0.75f, sw = sh * SignAtlas.Aspect(sign);
                if (sw < len - 1.2f)
                {
                    var at = mid + Vector3.up * (shopH + 0.35f + 0.5f) + n * 0.42f;
                    b.Panel(signs, at, n, sw, sh, SignAtlas.Uv(sign));
                    SignCount++;
                }
                // Awning under the ledge over part of the shopfront.
                if (hf < 0.6f)
                {
                    float w = Mathf.Min(len - 1.5f, 5.5f);
                    var c = mid - along * ((len - w) * 0.5f * (hf < 0.3f ? -0.6f : 0.6f) * 0.5f);
                    var m = awnings[Mathf.FloorToInt(hf * 97) % awnings.Length];
                    Awning(b, m, c, along, n, w, shopH - 0.25f);
                }
                // Light spill on the pavement in front (night).
                var s0 = a + n * 0.4f + along * 0.5f;
                var s1 = e + n * 3.2f - along * 0.5f;
                spills.Add((Mathf.Min(s0.x, s1.x), Mathf.Min(s0.z, s1.z), Mathf.Max(s0.x, s1.x), Mathf.Max(s0.z, s1.z)));

                // Balconies on the upper floors of the brick and render facades.
                if (!glass && top > 14f && k != TileKind.Plaza)
                {
                    for (float y = shopH + 3.6f; y < top - 2.6f; y += 6.4f)
                    {
                        int count = 1 + Mathf.FloorToInt(Hash(seed + (int)y, f) * 2f);
                        for (int i = 0; i < count; i++)
                        {
                            float u = (i + 0.5f) / count;
                            var p = a + along * (len * u) ;
                            Balcony(b, p, along, n, y);
                        }
                    }
                }
                // A big neon sign high up on the tall ones; one in four flickers.
                if (top > 18f && hf > 0.55f)
                {
                    int ns = (sign + 5) % SignAtlas.Names.Length;
                    float nh = 1.5f, nw = nh * SignAtlas.Aspect(ns);
                    if (nw < len - 1f)
                    {
                        float y = shopH + 5f + Hash(seed, f * 3) * 5f;
                        if (y + nh < top - 1f)
                        {
                            b.Panel(hf > 0.85f ? signsFlicker : signs, mid + Vector3.up * y + n * 0.12f, n, nw, nh, SignAtlas.Uv(ns));
                            // A dark backing frame so the sign reads at day.
                            b.Panel(roof, mid + Vector3.up * y + n * 0.1f, n, nw + 0.3f, nh + 0.3f, new UnityEngine.Rect(0, 0, 1, 1));
                            SignCount++;
                        }
                    }
                }
            }
        }

        void Awning(MeshBuilder b, Material m, Vector3 centre, Vector3 along, Vector3 n, float width, float y)
        {
            var half = along * (width * 0.5f);
            var wallL = centre - half + Vector3.up * y + n * 0.02f;
            var wallR = centre + half + Vector3.up * y + n * 0.02f;
            var outL = wallL + n * 1.4f + Vector3.down * 0.6f;
            var outR = wallR + n * 1.4f + Vector3.down * 0.6f;
            // Top (seen from above and out front) and underside (seen from the street).
            QuadFacing(b, m, wallL, wallR, outR, outL, Vector3.up + n);
            QuadFacing(b, m, wallL, wallR, outR, outL, Vector3.down - n);
            // Valance.
            var dropL = outL + Vector3.down * 0.3f;
            var dropR = outR + Vector3.down * 0.3f;
            QuadFacing(b, m, outL, outR, dropR, dropL, n);
            QuadFacing(b, m, outL, outR, dropR, dropL, -n);
        }

        /// <summary>A quad a-b-c-d in either winding, emitted so it faces `toward`.</summary>
        static void QuadFacing(MeshBuilder b, Material m, Vector3 a, Vector3 bb, Vector3 c, Vector3 dd, Vector3 toward)
        {
            if (Vector3.Dot(Vector3.Cross(bb - a, c - a), toward) >= 0)
                b.Quad(m, a, bb, c, dd, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            else
                b.Quad(m, a, dd, c, bb, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
        }

        void Balcony(MeshBuilder b, Vector3 at, Vector3 along, Vector3 n, float y)
        {
            var half = along * 1.2f;
            var p0 = at - half + Vector3.up * y;
            var p1 = at + half + n * 1.0f + Vector3.up * (y + 0.16f);
            b.Box(curb, curb, Vector3.Min(p0, p1), Vector3.Max(p0, p1));
            // Railing: a top rail and a see-through front (thin posts).
            var r0 = at - half + n * 0.96f + Vector3.up * (y + 0.16f);
            var r1 = at + half + n * 1.0f + Vector3.up * (y + 1.05f);
            var top0 = new Vector3(Mathf.Min(r0.x, r1.x), r1.y - 0.05f, Mathf.Min(r0.z, r1.z));
            var top1 = new Vector3(Mathf.Max(r0.x, r1.x), r1.y, Mathf.Max(r0.z, r1.z));
            b.Box(fence, fence, top0, top1);
            for (int i = 0; i <= 4; i++)
            {
                var p = at - half + along * (2.4f * i / 4f) + n * 0.98f + Vector3.up * (y + 0.16f);
                b.Box(fence, null, p - new Vector3(0.02f, 0, 0.02f), p + new Vector3(0.02f, 0.85f, 0.02f));
            }
        }

        // MARK: Street furniture

        void StreetFurniture(MeshBuilder b, MeshBuilder shaded)
        {
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    var k = K(c, r);
                    if (k == TileKind.Plaza) { Bollards(b, c, r); continue; }
                    if (k != TileKind.Sidewalk) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    // The kerb side, as Lamps() finds it.
                    Vector3 kerb, toRoad;
                    if (Road(c, r + 1)) { kerb = new Vector3((x0 + x1) / 2, Kerb, z0); toRoad = Vector3.back; }
                    else if (Road(c, r - 1)) { kerb = new Vector3((x0 + x1) / 2, Kerb, z1); toRoad = Vector3.forward; }
                    else if (Road(c - 1, r)) { kerb = new Vector3(x0, Kerb, (z0 + z1) / 2); toRoad = Vector3.left; }
                    else if (Road(c + 1, r)) { kerb = new Vector3(x1, Kerb, (z0 + z1) / 2); toRoad = Vector3.right; }
                    else continue;
                    var along = Vector3.Cross(Vector3.up, toRoad);
                    float h = Hash(c * 17 + 5, r * 29 + 3);
                    bool lampTile = (c + r) % 2 == 0;
                    if (h < 0.1f) { Bench(b, kerb - toRoad * 2.6f + along * 2.5f, toRoad); FurnitureCount++; }
                    else if (h < 0.22f) { b.Cylinder(binMat, binMat, kerb - toRoad * 0.7f + along * 3.2f, 0.28f, 0.95f, 8); FurnitureCount++; }
                    else if (h < 0.27f) { Hydrant(b, kerb - toRoad * 0.5f - along * 3.0f); FurnitureCount++; }
                    else if (h < 0.3f && !lampTile && K(c + (int)along.x, r - (int)along.z) == TileKind.Sidewalk) { Shelter(b, kerb - toRoad * 1.9f, toRoad, along); FurnitureCount++; }
                    else if (h < 0.37f && !lampTile) { Tree(shaded, kerb.x - toRoad.x * 1.4f, kerb.z - toRoad.z * 1.4f, 0.7f); FurnitureCount++; }
                }
        }

        void Bench(MeshBuilder b, Vector3 at, Vector3 facing)
        {
            var along = Vector3.Cross(Vector3.up, facing);
            for (int i = -1; i <= 1; i += 2)
            {
                var leg = at + along * (0.75f * i);
                b.Box(metal, metal, leg - new Vector3(0.04f, 0, 0.04f) - facing * 0.2f, leg + new Vector3(0.04f, 0.44f, 0.04f) + facing * 0.2f);
            }
            var s0 = at - along * 0.95f - facing * 0.25f + Vector3.up * 0.42f;
            var s1 = at + along * 0.95f + facing * 0.22f + Vector3.up * 0.48f;
            b.Box(wood, wood, Vector3.Min(s0, s1), Vector3.Max(s0, s1));
            var b0 = at - along * 0.95f - facing * 0.28f + Vector3.up * 0.55f;
            var b1 = at + along * 0.95f - facing * 0.22f + Vector3.up * 0.95f;
            b.Box(wood, wood, Vector3.Min(b0, b1), Vector3.Max(b0, b1));
        }

        void Hydrant(MeshBuilder b, Vector3 at)
        {
            b.Cylinder(hydrantRed, null, at, 0.15f, 0.55f, 8);
            b.Cylinder(hydrantRed, hydrantRed, at + Vector3.up * 0.55f, 0.11f, 0.18f, 8);
            b.Box(hydrantRed, hydrantRed, at + new Vector3(-0.24f, 0.32f, -0.05f), at + new Vector3(0.24f, 0.42f, 0.05f));
        }

        void Shelter(MeshBuilder b, Vector3 at, Vector3 toRoad, Vector3 along)
        {
            const float w = 3.6f, depth = 1.5f, h = 2.5f;
            for (int i = 0; i < 4; i++)
            {
                var p = at + along * (i % 2 == 0 ? -w / 2 : w / 2) + toRoad * (i < 2 ? -depth / 2 : depth / 2);
                b.Box(metal, metal, p - new Vector3(0.05f, 0, 0.05f), p + new Vector3(0.05f, h, 0.05f));
            }
            var r0 = at - along * (w / 2 + 0.1f) - toRoad * (depth / 2 + 0.1f) + Vector3.up * h;
            var r1 = at + along * (w / 2 + 0.1f) + toRoad * (depth / 2 + 0.2f) + Vector3.up * (h + 0.12f);
            b.Box(metal, metal, Vector3.Min(r0, r1), Vector3.Max(r0, r1), bottom: true, bottomMat: metal);
            // Glass back wall facing the road, and a lit advert panel at one end.
            var back = at - toRoad * (depth / 2) + Vector3.up * (h * 0.5f + 0.1f);
            b.Panel(shelterGlass, back, toRoad, w, h - 0.4f, new UnityEngine.Rect(0, 0, 1, 1));
            b.Panel(shelterGlass, back, -toRoad, w, h - 0.4f, new UnityEngine.Rect(0, 0, 1, 1));
            int ad = (signCounter++ * 5) % SignAtlas.Names.Length;
            b.Panel(signs, at + along * (w / 2) + Vector3.up * 1.3f, along, depth * 0.9f, depth * 0.9f / SignAtlas.Aspect(ad), SignAtlas.Uv(ad));
            Bench(b, at - toRoad * 0.25f, toRoad);
        }

        void Bollards(MeshBuilder b, int c, int r)
        {
            Rect(c, r, out float x0, out float z0, out float x1, out float z1);
            void Edge(Vector3 from, Vector3 to, Vector3 inward)
            {
                for (float t = 0.15f; t < 1f; t += 0.25f)
                {
                    var p = Vector3.Lerp(from, to, t) + inward * 0.45f;
                    b.Cylinder(metal, metal, new Vector3(p.x, Kerb, p.z), 0.1f, 0.85f, 6);
                    FurnitureCount++;
                }
            }
            if (Road(c, r + 1)) Edge(new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), Vector3.forward);
            if (Road(c, r - 1)) Edge(new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), Vector3.back);
            if (Road(c - 1, r)) Edge(new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), Vector3.right);
            if (Road(c + 1, r)) Edge(new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), Vector3.left);
        }

        // MARK: Night and rain

        void Spill()
        {
            if (spills.Count == 0) return;
            var b = new MeshBuilder();
            foreach (var (x0, z0, x1, z1) in spills)
                b.Quad(spill, new Vector3(x0, Kerb + 0.012f, z0), new Vector3(x0, Kerb + 0.012f, z1), new Vector3(x1, Kerb + 0.012f, z1), new Vector3(x1, Kerb + 0.012f, z0),
                       Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            spillGo = b.Bake("ShopLight", root, shadows: false, receive: false);
        }

        void Puddles()
        {
            var b = new MeshBuilder();
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (!Road(c, r) || Hash(c * 3 + 11, r * 5 + 7) > 0.32f) continue;
                    Rect(c, r, out float x0, out float z0, out _, out _);
                    int count = Hash(c, r * 13) > 0.6f ? 2 : 1;
                    for (int i = 0; i < count; i++)
                    {
                        float cx = x0 + 1.5f + 7f * Hash(c + i * 7, r), cz = z0 + 1.5f + 7f * Hash(r + i * 3, c);
                        float rx = 0.7f + 1.6f * Hash(c * 7, r + i), rz = 0.5f + 1.2f * Hash(r * 7, c + i);
                        const int sides = 10;
                        var centre = new Vector3(cx, 0.008f, cz);
                        for (int s = 0; s < sides; s++)
                        {
                            float a0 = s * Mathf.PI * 2 / sides, a1 = (s + 1) * Mathf.PI * 2 / sides;
                            float w0 = 0.8f + 0.35f * Hash(c * 31 + s, r + i), w1 = 0.8f + 0.35f * Hash(c * 31 + (s + 1) % sides, r + i);
                            var p0 = centre + new Vector3(Mathf.Cos(a0) * rx * w0, 0, Mathf.Sin(a0) * rz * w0);
                            var p1 = centre + new Vector3(Mathf.Cos(a1) * rx * w1, 0, Mathf.Sin(a1) * rz * w1);
                            b.Quad(puddle, centre, p1, p0, centre, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                        }
                    }
                }
            puddles = b.Bake("Puddles", root, shadows: false);
            puddles.SetActive(false);
        }

        float wetShown = -1;

        /// <summary>0 dry … 1 soaked: darker, glossier roads and paving; puddles once it's properly wet.</summary>
        public void SetWet(float wet)
        {
            wet = Mathf.Clamp01(wet);
            if (Mathf.Abs(wet - wetShown) < 0.01f) return;
            wetShown = wet;
            void Wet(Material m, float dry, float soaked, float dark)
            {
                if (m == null) return;
                m.SetFloat("_Smoothness", Mathf.Lerp(dry, soaked, wet));
                m.SetColor("_BaseColor", Color.Lerp(Color.white, new Color(dark, dark, dark * 1.03f), wet));
            }
            Wet(asphalt, 0.32f, 0.8f, 0.55f);
            Wet(paving, 0.3f, 0.62f, 0.72f);
            Wet(plaza, 0.3f, 0.55f, 0.75f);
            Wet(alley, 0.25f, 0.62f, 0.65f);
            Wet(dock, 0.2f, 0.6f, 0.65f);
            if (puddles != null && puddles.activeSelf != wet > 0.35f) puddles.SetActive(wet > 0.35f);
        }

        public bool PuddlesShown => puddles != null && puddles.activeSelf;

        /// <summary>Per frame: shop light on the pavement and the flickering neon follow the night.</summary>
        public void TickNeon(float night, float time)
        {
            if (spill != null) spill.SetColor("_Color", new Color(1f, 0.78f, 0.5f, 0.3f * night));
            if (spillGo != null && spillGo.activeSelf != night > 0.05f) spillGo.SetActive(night > 0.05f);
            if (signsFlicker == null) return;
            // Mostly on, with stutters: a fast buzz plus a slow chance of dropping out.
            float slow = Mathf.PerlinNoise(time * 0.7f, 0.37f);
            float on = slow < 0.28f ? (Mathf.PerlinNoise(time * 22f, 0.9f) > 0.5f ? 1f : 0.1f) : 1f;
            signsFlicker.SetColor("_EmissionColor", Color.Lerp(signsDay, signsNight, night) * on);
        }
    }
}
