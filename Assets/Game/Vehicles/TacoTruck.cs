using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phase 13): the taco truck's conversion, fitted to the player's van (the Haulmark crew cab: a kitchen box
    /// over the bed). An original painted livery for the invented business "Tacoluna" - a hand-painted mural of a
    /// crescent moon over a sunset sea with chillies, leaves and stars, the name in big cream capitals - on both sides
    /// and the back; a serving hatch on the kerb side whose panel swings up into an awning (striped canopy, a warm lit
    /// kitchen behind a counter) when the truck is selling; a chalk menu board beside it and a crescent-moon sign over
    /// the cab. Everything is drawn in code (VehicleView.SetTacoTruck); about 5 draw calls, only on that one van.
    /// </summary>
    public sealed class TacoTruckKit
    {
        public const string Name = "TACOLUNA";
        public readonly GameObject Root;
        readonly Transform hatch;
        float open, target;

        /// <summary>The livery material (the smoke test checks it's on the van).</summary>
        public Material Livery { get; private set; }
        public float HatchOpen => open;
        public bool Selling => target > 0.5f;

        /// <summary>Builds the box onto `body` (the van's body transform). `kerb` is +1 if the kerb side is +x.</summary>
        public TacoTruckKit(Transform body, Bounds bounds, float kerb)
        {
            Root = new GameObject("Tacoluna");
            Root.transform.SetParent(body, false);
            // The box over the bed: from just behind the cab to the tailgate, cab-roof height and a bit.
            float x = Mathf.Min(bounds.extents.x * 0.86f, 0.98f);
            float z0 = Mathf.Max(bounds.min.z + 0.06f, -2.8f), z1 = -0.64f, y0 = 1.2f, y1 = 2.62f;
            var liv = LiveryTexture();
            Livery = Mats.Mapped("r8.tacoluna", liv, Black(), Color.black, 0.35f);
            var trim = Mats.Lit("r8.taco.trim", new Color(0.93f, 0.9f, 0.84f), 0.5f);
            var dark = Mats.Lit("r8.taco.dark", new Color(0.09f, 0.08f, 0.08f), 0.4f);
            var steel = PropKit.Steel;
            var warm = Mats.Glow("r8.taco.kitchen", new Color(1f, 0.82f, 0.55f), new Color(1.6f, 1.05f, 0.5f));
            var menuMat = Mats.Mapped("r8.taco.menu", MenuTexture(), MenuGlow(), new Color(0.9f, 0.9f, 0.9f), 0.2f);
            var b = new MeshBuilder();
            // Hatch opening (kerb side), in the box's z/y.
            float hz0 = z0 + 0.55f, hz1 = z1 - 0.32f, hy0 = 1.62f, hy1 = 2.36f;
            Vector2 UvSide(float z, float y) => new Vector2(Mathf.InverseLerp(z1, z0, z), Mathf.InverseLerp(y0, y1, y));
            void Side(float s)
            {
                float sx = s * x;
                var n = new Vector3(s, 0f, 0f);
                if (s != kerb)
                {
                    Q(b, Livery, new Vector3(sx, y0, z1), new Vector3(sx, y0, z0), new Vector3(sx, y1, z0), new Vector3(sx, y1, z1), n, s > 0, UvSide);
                    return;
                }
                // Around the hatch: below, above, in front, behind.
                Q(b, Livery, new Vector3(sx, y0, z1), new Vector3(sx, y0, z0), new Vector3(sx, hy0, z0), new Vector3(sx, hy0, z1), n, s > 0, UvSide);
                Q(b, Livery, new Vector3(sx, hy1, z1), new Vector3(sx, hy1, z0), new Vector3(sx, y1, z0), new Vector3(sx, y1, z1), n, s > 0, UvSide);
                Q(b, Livery, new Vector3(sx, hy0, z1), new Vector3(sx, hy0, hz1), new Vector3(sx, hy1, hz1), new Vector3(sx, hy1, z1), n, s > 0, UvSide);
                Q(b, Livery, new Vector3(sx, hy0, hz0), new Vector3(sx, hy0, z0), new Vector3(sx, hy1, z0), new Vector3(sx, hy1, hz0), n, s > 0, UvSide);
                // The kitchen behind: a recess with a warm back wall, a steel counter sticking out under the opening.
                float d = 0.38f;
                PropKit.Q(b, Matrix4x4.identity, warm, new Vector3(sx - s * d, hy0, hz1), new Vector3(sx - s * d, hy0, hz0), new Vector3(sx - s * d, hy1, hz0), new Vector3(sx - s * d, hy1, hz1), n);
                PropKit.Q(b, Matrix4x4.identity, dark, new Vector3(sx, hy1, hz1), new Vector3(sx, hy1, hz0), new Vector3(sx - s * d, hy1, hz0), new Vector3(sx - s * d, hy1, hz1), Vector3.down);
                PropKit.Q(b, Matrix4x4.identity, trim, new Vector3(sx, hy0, hz1), new Vector3(sx - s * d, hy0, hz1), new Vector3(sx - s * d, hy1, hz1), new Vector3(sx, hy1, hz1), Vector3.back);
                PropKit.Q(b, Matrix4x4.identity, trim, new Vector3(sx, hy0, hz0), new Vector3(sx - s * d, hy0, hz0), new Vector3(sx - s * d, hy1, hz0), new Vector3(sx, hy1, hz0), Vector3.forward);
                PropKit.Box(b, Matrix4x4.identity, steel, new Vector3(sx - s * 0.05f, hy0 - 0.04f, hz0 + 0.04f), new Vector3(sx + s * 0.3f, hy0, hz1 - 0.04f));
                // Things on the counter: a napkin box, two bottles, a tip jar.
                PropKit.Box(b, Matrix4x4.identity, trim, new Vector3(sx + s * 0.05f, hy0, hz1 - 0.35f), new Vector3(sx + s * 0.2f, hy0 + 0.12f, hz1 - 0.2f));
                PropKit.Cone(b, Matrix4x4.identity, Mats.Lit("r8.taco.red", new Color(0.85f, 0.12f, 0.08f), 0.6f), new Vector3(sx + s * 0.14f, hy0, hz1 - 0.55f), 0.03f, 0.025f, 0f, 0.2f, 6);
                PropKit.Cone(b, Matrix4x4.identity, Mats.Lit("r8.taco.green", new Color(0.2f, 0.6f, 0.15f), 0.6f), new Vector3(sx + s * 0.14f, hy0, hz1 - 0.65f), 0.03f, 0.025f, 0f, 0.2f, 6);
                PropKit.Cone(b, Matrix4x4.identity, Mats.Clear("r8.taco.jar", new Color(0.8f, 0.9f, 0.95f, 0.4f)), new Vector3(sx + s * 0.15f, hy0, hz0 + 0.3f), 0.06f, 0.06f, 0f, 0.15f, 8);
                // The menu board behind the hatch, toward the back.
                float mz0 = z0 + 0.06f, mz1 = hz0 - 0.08f;
                if (mz1 - mz0 > 0.25f)
                    QUv(b, menuMat, new Vector3(sx + s * 0.012f, hy0 - 0.05f, mz1), new Vector3(sx + s * 0.012f, hy0 - 0.05f, mz0), new Vector3(sx + s * 0.012f, hy1 + 0.1f, mz0), new Vector3(sx + s * 0.012f, hy1 + 0.1f, mz1), n);
            }
            Side(1f); Side(-1f);
            // Back (over the tailgate) and front (over the cab): livery on the back, the moon sign at the front.
            // The back: the moon corner of the mural, read the right way round from behind.
            {
                var a0 = new Vector3(x, y0, z0); var a1 = new Vector3(-x, y0, z0); var a2 = new Vector3(-x, y1, z0); var a3 = new Vector3(x, y1, z0);
                Vector2 Ub(Vector3 q) => new Vector2(Mathf.InverseLerp(x, -x, q.x) * 0.36f, Mathf.InverseLerp(y0, y1, q.y));
                if (Vector3.Dot(Vector3.Cross(a1 - a0, a2 - a0), Vector3.back) < 0f) { var tq = a1; a1 = a3; a3 = tq; }
                b.Quad(Livery, a0, a1, a2, a3, Ub(a0), Ub(a1), Ub(a2), Ub(a3));
            }
            PropKit.Q(b, Matrix4x4.identity, trim, new Vector3(-x, y0 + 0.6f, z1), new Vector3(x, y0 + 0.6f, z1), new Vector3(x, y1, z1), new Vector3(-x, y1, z1), Vector3.forward);
            PropKit.Q(b, Matrix4x4.identity, trim, new Vector3(-x, y1, z1), new Vector3(x, y1, z1), new Vector3(x, y1, z0), new Vector3(-x, y1, z0), Vector3.up);
            // A roof rail and a vent, a moon on the front.
            PropKit.Box(b, Matrix4x4.identity, steel, new Vector3(-0.25f, y1, z1 - 0.7f), new Vector3(0.25f, y1 + 0.16f, z1 - 0.3f));
            var moon = Mats.Glow("r8.taco.moon", new Color(1f, 0.92f, 0.6f), new Color(1.6f, 1.3f, 0.6f));
            for (int k = 0; k < 10; k++)
            {
                float a0 = Mathf.Lerp(-1.9f, 1.9f, k / 10f), a1 = Mathf.Lerp(-1.9f, 1.9f, (k + 1) / 10f);
                var c = new Vector3(0f, y1 - 0.35f, z1 + 0.012f);
                Vector3 O(float a, float r) => c + new Vector3(Mathf.Sin(a) * r, Mathf.Cos(a) * r, 0f);
                PropKit.Q(b, Matrix4x4.identity, moon, O(a0, 0.26f), O(a1, 0.26f), O(a1 * 0.92f, 0.17f) + new Vector3(0.06f, 0f, 0f), O(a0 * 0.92f, 0.17f) + new Vector3(0.06f, 0f, 0f), Vector3.forward);
            }
            b.MergePlain(Mats.PlainCity());
            b.Bake("Box", Root.transform, true, true, false);
            // The hatch: hinged along its top edge, swinging up and out into an awning; a striped canopy edge.
            hatch = new GameObject("Hatch").transform;
            hatch.SetParent(Root.transform, false);
            hatch.localPosition = new Vector3(kerb * (x + 0.01f), hy1, 0f);
            var hb = new MeshBuilder();
            float k2 = kerb;
            Q(hb, Livery, new Vector3(0f, hy0 - hy1, hz1), new Vector3(0f, hy0 - hy1, hz0), new Vector3(0f, 0f, hz0), new Vector3(0f, 0f, hz1), new Vector3(k2, 0f, 0f), k2 > 0,
              (zz, yy) => UvSide(zz, yy + hy1));
            PropKit.Q(hb, Matrix4x4.identity, trim, new Vector3(-k2 * 0.03f, hy0 - hy1, hz1), new Vector3(-k2 * 0.03f, hy0 - hy1, hz0), new Vector3(-k2 * 0.03f, 0f, hz0), new Vector3(-k2 * 0.03f, 0f, hz1), new Vector3(-k2, 0f, 0f));
            var stripeA = Mats.Lit("r8.taco.stripeA", new Color(0.98f, 0.55f, 0.1f), 0.3f);
            var stripeB = Mats.Lit("r8.taco.stripeB", new Color(0.96f, 0.93f, 0.85f), 0.3f);
            int n = 8;
            for (int i = 0; i < n; i++)
            {
                float za = Mathf.Lerp(hz1, hz0, i / (float)n), zb = Mathf.Lerp(hz1, hz0, (i + 1) / (float)n);
                var y = hy0 - hy1;
                PropKit.Q(hb, Matrix4x4.identity, i % 2 == 0 ? stripeA : stripeB, new Vector3(k2 * 0.01f, y, za), new Vector3(k2 * 0.01f, y, zb), new Vector3(k2 * 0.01f, y - 0.16f, zb), new Vector3(k2 * 0.01f, y - 0.16f, za), new Vector3(k2, 0f, 0f));
                PropKit.Q(hb, Matrix4x4.identity, i % 2 == 0 ? stripeA : stripeB, new Vector3(-k2 * 0.01f, y, za), new Vector3(-k2 * 0.01f, y, zb), new Vector3(-k2 * 0.01f, y - 0.16f, zb), new Vector3(-k2 * 0.01f, y - 0.16f, za), new Vector3(-k2, 0f, 0f));
            }
            // Struts from the box to the open panel's edge (they fold away with it).
            hb.MergePlain(Mats.PlainCity());
            hb.Bake("Panel", hatch, true, true, false);
            this.kerb = kerb;
            Apply();
        }

        readonly float kerb;

        /// <summary>Open the hatch (selling) or shut it.</summary>
        public void SetSelling(bool on) => target = on ? 1f : 0f;

        public void Tick(float dt)
        {
            if (Mathf.Approximately(open, target)) return;
            open = dt <= 0f ? target : Mathf.MoveTowards(open, target, dt / 1.2f);
            Apply();
        }

        /// <summary>Snap the hatch (the preview shots).</summary>
        public void SetOpen(float amount) { open = target = Mathf.Clamp01(amount); Apply(); }

        void Apply()
        {
            float e = open * open * (3f - 2f * open);
            // Up and out to about 80 degrees: the panel becomes the awning over the counter.
            hatch.localRotation = Quaternion.Euler(0f, 0f, kerb * 82f * e);
        }

        static void Q(MeshBuilder b, Material m, Vector3 a, Vector3 c1, Vector3 c2, Vector3 d, Vector3 n, bool mirror, System.Func<float, float, Vector2> uv)
        {
            Vector2 U(Vector3 p) { var t = uv(p.z, p.y); if (mirror) t.x = 1f - t.x; return t; }
            // Wind to face n (Unity: clockwise seen from the front).
            if (Vector3.Dot(Vector3.Cross(c1 - a, c2 - a), n) < 0f) { var t = c1; c1 = d; d = t; }
            b.Quad(m, a, c1, c2, d, U(a), U(c1), U(c2), U(d));
        }

        static void QUv(MeshBuilder b, Material m, Vector3 a, Vector3 c1, Vector3 c2, Vector3 d, Vector3 n)
        {
            var ua = new Vector2(1, 0); var u1 = new Vector2(0, 0); var u2 = new Vector2(0, 1); var ud = new Vector2(1, 1);
            if (Vector3.Dot(Vector3.Cross(c1 - a, c2 - a), n) < 0f) { var t = c1; c1 = d; d = t; var tu = u1; u1 = ud; ud = tu; }
            b.Quad(m, a, c1, c2, d, ua, u1, u2, ud);
        }

        // MARK: Textures (made once)

        static Texture2D livery, menu, menuGlow, black;

        static Texture2D Black()
        {
            if (black != null) return black;
            black = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "taco.black" };
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = new Color32(0, 0, 0, 255);
            black.SetPixels32(px); black.Apply(false, true);
            return black;
        }

        static void Text(Color32[] px, int w, int h, string s, int x, int y, int scale, Color32 c, Color32? outline = null)
        {
            void Put(int px0, int py0, Color32 col)
            {
                for (int sy = 0; sy < scale; sy++)
                    for (int sx = 0; sx < scale; sx++)
                    {
                        int qx = px0 + sx, qy = py0 + sy;
                        if (qx >= 0 && qy >= 0 && qx < w && qy < h) px[qy * w + qx] = col;
                    }
            }
            for (int pass = outline.HasValue ? 0 : 1; pass < 2; pass++)
            {
                int cx = x;
                foreach (var ch in s)
                {
                    var g = SignAtlas.Glyph(ch);
                    if (g == null) { cx += 4 * scale; continue; }
                    for (int gy = 0; gy < 7; gy++)
                        for (int gx = 0; gx < 5; gx++)
                        {
                            if (g[gy][gx] != '#') continue;
                            int bx = cx + gx * scale, by = y + (6 - gy) * scale;
                            if (pass == 0)
                            {
                                for (int oy = -1; oy <= 1; oy++) for (int ox = -1; ox <= 1; ox++) Put(bx + ox * Mathf.Max(1, scale / 2), by + oy * Mathf.Max(1, scale / 2), outline.Value);
                            }
                            else Put(bx, by, c);
                        }
                    cx += 6 * scale;
                }
            }
        }

        static int TextWidth(string s, int scale)
        {
            int n = 0;
            foreach (var ch in s) n += SignAtlas.Glyph(ch) == null ? 4 : 6;
            return (n - 1) * scale;
        }

        /// <summary>The mural: a sunset sea under a crescent moon, waves, chillies, leaves and stars, and the name.</summary>
        public static Texture2D LiveryTexture()
        {
            if (livery != null) return livery;
            const int W = 512, H = 256;
            var px = new Color32[W * H];
            var top = new Color(0.2f, 0.08f, 0.36f); var mid = new Color(0.86f, 0.22f, 0.42f); var low = new Color(1f, 0.62f, 0.2f);
            for (int j = 0; j < H; j++)
            {
                float t = j / (H - 1f);
                var c = t > 0.5f ? Color.Lerp(mid, top, (t - 0.5f) * 2f) : Color.Lerp(low, mid, t * 2f);
                for (int i = 0; i < W; i++)
                {
                    // Brush texture: soft horizontal strokes.
                    float n = Mathf.PerlinNoise(i * 0.02f, j * 0.18f) * 0.12f - 0.06f;
                    px[j * W + i] = (Color32)new Color(c.r + n, c.g + n, c.b + n, 1f);
                }
            }
            void Disc(float cx, float cy, float r, Color32 col, float soft = 1.2f)
            {
                for (int j = Mathf.Max(0, (int)(cy - r - 2)); j < Mathf.Min(H, (int)(cy + r + 2)); j++)
                    for (int i = Mathf.Max(0, (int)(cx - r - 2)); i < Mathf.Min(W, (int)(cx + r + 2)); i++)
                    {
                        float d = Mathf.Sqrt((i - cx) * (i - cx) + (j - cy) * (j - cy));
                        float a = Mathf.Clamp01((r - d) / soft);
                        if (a <= 0f) continue;
                        px[j * W + i] = Color32.Lerp(px[j * W + i], col, a * col.a / 255f);
                    }
            }
            // Stars.
            var rng = new System.Random(5150);
            for (int k = 0; k < 60; k++) Disc(rng.Next(W), 150 + rng.Next(H - 150), 0.8f + (float)rng.NextDouble() * 1.4f, new Color32(255, 244, 210, 230), 0.8f);
            // The crescent moon (a disc with a sky-coloured bite), with a halo.
            Disc(92, 176, 70, new Color32(255, 200, 150, 60), 30f);
            Disc(92, 176, 52, new Color32(255, 236, 170, 255));
            Disc(118, 190, 46, new Color32(70, 24, 96, 255));
            // The sea: three wave bands with cream crests.
            for (int band = 0; band < 3; band++)
            {
                var col = band == 0 ? new Color32(18, 140, 150, 255) : band == 1 ? new Color32(12, 110, 128, 255) : new Color32(8, 82, 104, 255);
                float baseY = 62 - band * 20;
                for (int i = 0; i < W; i++)
                {
                    float y = baseY + Mathf.Sin(i * 0.045f + band * 1.7f) * 7f + Mathf.Sin(i * 0.11f + band) * 2.5f;
                    for (int j = 0; j < (int)y && j < H; j++) px[j * W + i] = col;
                    for (int j = (int)y; j < (int)y + 3 && j < H; j++) px[j * W + i] = new Color32(250, 240, 215, 255);
                }
            }
            // Chillies (red teardrops with green stems) and leaves round the name.
            void Chilli(float cx, float cy, float ang)
            {
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                for (int k = 0; k <= 16; k++)
                {
                    float u = k / 16f;
                    var p = new Vector2(cx, cy) + dir * (u * 34f) + new Vector2(-dir.y, dir.x) * (Mathf.Sin(u * 2.6f) * 6f);
                    Disc(p.x, p.y, Mathf.Lerp(7.5f, 1.5f, u * u), new Color32(214, 28, 30, 255), 1f);
                }
                Disc(cx - dir.x * 4f, cy - dir.y * 4f, 4f, new Color32(40, 150, 50, 255), 1f);
            }
            void Leaf(float cx, float cy, float ang, float len)
            {
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                for (int k = 0; k <= 14; k++)
                {
                    float u = k / 14f;
                    var p = new Vector2(cx, cy) + dir * (u * len);
                    Disc(p.x, p.y, Mathf.Sin(u * Mathf.PI) * len * 0.22f + 0.5f, new Color32(60, 170, 70, 255), 1f);
                }
            }
            Chilli(470, 200, -2.4f); Chilli(205, 205, -0.5f); Chilli(440, 92, 2.8f);
            Leaf(190, 100, 0.6f, 40f); Leaf(484, 132, 2.2f, 34f); Leaf(250, 228, -0.2f, 30f);
            // The name: big cream capitals with a dark outline, the line under it.
            int sc = 6;
            int tw = TextWidth(Name, sc);
            int tx = 195 + (W - 195 - tw) / 2, ty = 128;
            Text(px, W, H, Name, tx, ty, sc, new Color32(255, 243, 214, 255), new Color32(46, 14, 54, 255));
            string tag = "STREET TACOS * PORT AURORA";
            int tw2 = TextWidth(tag, 2);
            Text(px, W, H, tag, 195 + (W - 195 - tw2) / 2, 104, 2, new Color32(255, 214, 120, 255), new Color32(46, 14, 54, 255));
            livery = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "tacoluna.livery", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            livery.SetPixels32(px);
            livery.Apply(true, true);
            return livery;
        }

        /// <summary>The chalk menu (invented items and prices in credits).</summary>
        public static Texture2D MenuTexture()
        {
            if (menu != null) return menu;
            MakeMenu();
            return menu;
        }

        static Texture2D MenuGlow()
        {
            if (menuGlow != null) return menuGlow;
            MakeMenu();
            return menuGlow;
        }

        static void MakeMenu()
        {
            const int W = 96, H = 160;
            var px = new Color32[W * H];
            var glow = new Color32[W * H];
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    bool frame = i < 4 || j < 4 || i >= W - 4 || j >= H - 4;
                    float n = Mathf.PerlinNoise(i * 0.2f, j * 0.2f) * 10f;
                    px[j * W + i] = frame ? new Color32(150, 92, 40, 255) : new Color32((byte)(26 + n), (byte)(32 + n), (byte)(30 + n), 255);
                    glow[j * W + i] = new Color32(0, 0, 0, 255);
                }
            var chalk = new Color32(236, 234, 222, 255);
            var gold = new Color32(255, 200, 90, 255);
            Text(px, W, H, "MENU", (W - TextWidth("MENU", 2)) / 2, H - 26, 2, gold);
            string[] items = { "TACO   4", "BURRITO 7", "QUESADI 6", "ELOTE   3", "AGUA    2" };
            for (int k = 0; k < items.Length; k++) Text(px, W, H, items[k], 8, H - 50 - k * 21, 1, chalk);
            // A faint lit edge so it reads at night.
            for (int i = 0; i < px.Length; i++) glow[i] = new Color32((byte)(px[i].r / 5), (byte)(px[i].g / 5), (byte)(px[i].b / 5), 255);
            menu = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "tacoluna.menu", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            menu.SetPixels32(px); menu.Apply(true, true);
            menuGlow = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "tacoluna.menu.glow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            menuGlow.SetPixels32(glow); menuGlow.Apply(true, true);
        }

        public void Destroy()
        {
            if (Application.isPlaying) Object.Destroy(Root); else Object.DestroyImmediate(Root);
        }
    }
}
