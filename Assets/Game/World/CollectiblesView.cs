using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phases 22 and 23): the ten stunt ramps (steel wedges with yellow-and-black chevrons, a marker board) and
    /// the thirty neon tags (a concrete board against a wall carrying an original glowing mural from a procedural atlas:
    /// six motifs - gull, wave, wheel, lantern, moon, bolt - in five neon palettes). All ramps are one baked mesh and all
    /// tags another (a handful of draws for the whole city); the murals' glow follows the time of day.
    /// </summary>
    public sealed class CollectiblesView
    {
        readonly Transform root;
        readonly Material artMat;
        readonly Texture2D atlas, glow;
        public GameObject Ramps { get; private set; }
        public GameObject Tags { get; private set; }
        public int RampDraws { get; private set; }
        public int TagDraws { get; private set; }
        const int Cell = 128, Cols = 6, Rows = 5;
        float lastNight = -1f;

        public static readonly Color[] Palette =
        {
            new Color(1f, 0.22f, 0.66f), new Color(0.12f, 0.96f, 0.9f), new Color(1f, 0.8f, 0.22f), new Color(0.64f, 0.42f, 1f), new Color(1f, 0.5f, 0.14f),
        };

        public CollectiblesView(Transform parent)
        {
            root = new GameObject("Round8Collectibles").transform;
            root.SetParent(parent, false);
            BuildAtlas(out atlas, out glow);
            artMat = Mats.Mapped("r8.neonart", atlas, glow, Color.white * 0.6f, 0.25f);
            Ramps = BuildRamps();
            Tags = BuildTags();
        }

        // MARK: The mural atlas

        static float Seg(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
            float t = Mathf.Clamp01((wx * vx + wy * vy) / Mathf.Max(1e-6f, vx * vx + vy * vy));
            float dx = wx - vx * t, dy = wy - vy * t;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static float Poly(float x, float y, float[] p)
        {
            float d = 9f;
            for (int i = 0; i + 3 < p.Length; i += 2) d = Mathf.Min(d, Seg(x, y, p[i], p[i + 1], p[i + 2], p[i + 3]));
            return d;
        }

        static float Ring(float x, float y, float cx, float cy, float r) => Mathf.Abs(Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r);

        static float Arc(float x, float y, float cx, float cy, float r, float a0, float a1)
        {
            float a = Mathf.Atan2(y - cy, x - cx) * Mathf.Rad2Deg;
            if (a < 0) a += 360f;
            if (a >= a0 && a <= a1) return Ring(x, y, cx, cy, r);
            var p0 = new Vector2(cx + Mathf.Cos(a0 * Mathf.Deg2Rad) * r, cy + Mathf.Sin(a0 * Mathf.Deg2Rad) * r);
            var p1 = new Vector2(cx + Mathf.Cos(a1 * Mathf.Deg2Rad) * r, cy + Mathf.Sin(a1 * Mathf.Deg2Rad) * r);
            return Mathf.Min(Vector2.Distance(new Vector2(x, y), p0), Vector2.Distance(new Vector2(x, y), p1));
        }

        static readonly float[] GullL = { 0.14f, 0.56f, 0.26f, 0.64f, 0.38f, 0.62f, 0.5f, 0.48f };
        static readonly float[] GullR = { 0.5f, 0.48f, 0.62f, 0.62f, 0.74f, 0.64f, 0.86f, 0.56f };
        static readonly float[] Bolt = { 0.58f, 0.12f, 0.38f, 0.5f, 0.56f, 0.5f, 0.4f, 0.88f };
        static readonly float[] LanternBody = { 0.36f, 0.3f, 0.64f, 0.3f, 0.7f, 0.5f, 0.64f, 0.7f, 0.36f, 0.7f, 0.3f, 0.5f, 0.36f, 0.3f };

        /// <summary>Distance (cell units) to motif `m`'s lines at (x, y) in the cell (0...1, y up).</summary>
        static float Motif(int m, float x, float y)
        {
            switch (m)
            {
                case 0: return Mathf.Min(Mathf.Min(Poly(x, y, GullL), Poly(x, y, GullR)), Ring(x, y, 0.74f, 0.26f, 0.08f));
                case 1:
                {
                    float d = Ring(x, y, 0.5f, 0.74f, 0.11f);
                    for (int k = 0; k < 3; k++)
                    {
                        float baseY = 0.28f + k * 0.13f;
                        float wy = baseY + 0.05f * Mathf.Sin((x * 2.2f + k * 0.35f) * Mathf.PI * 2f);
                        if (x > 0.1f && x < 0.9f) d = Mathf.Min(d, Mathf.Abs(y - wy) * 0.85f);
                    }
                    return d;
                }
                case 2:
                {
                    float d = Mathf.Min(Ring(x, y, 0.5f, 0.52f, 0.31f), Ring(x, y, 0.5f, 0.52f, 0.05f));
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * Mathf.PI / 4f;
                        d = Mathf.Min(d, Seg(x, y, 0.5f, 0.52f, 0.5f + Mathf.Cos(a) * 0.31f, 0.52f + Mathf.Sin(a) * 0.31f));
                    }
                    return Mathf.Min(d, Mathf.Min(Seg(x, y, 0.5f, 0.52f, 0.34f, 0.12f), Seg(x, y, 0.5f, 0.52f, 0.66f, 0.12f)));
                }
                case 3:
                {
                    float d = Poly(x, y, LanternBody);
                    d = Mathf.Min(d, Seg(x, y, 0.5f, 0.3f, 0.5f, 0.7f));
                    d = Mathf.Min(d, Mathf.Min(Seg(x, y, 0.42f, 0.32f, 0.4f, 0.68f), Seg(x, y, 0.58f, 0.32f, 0.6f, 0.68f)));
                    d = Mathf.Min(d, Mathf.Min(Seg(x, y, 0.42f, 0.78f, 0.58f, 0.78f), Seg(x, y, 0.5f, 0.7f, 0.5f, 0.86f)));
                    return Mathf.Min(d, Mathf.Min(Seg(x, y, 0.5f, 0.3f, 0.5f, 0.16f), Seg(x, y, 0.46f, 0.16f, 0.54f, 0.16f)));
                }
                case 4:
                {
                    float d = Mathf.Min(Arc(x, y, 0.44f, 0.5f, 0.27f, 40f, 320f), Arc(x, y, 0.56f, 0.5f, 0.21f, 52f, 308f));
                    d = Mathf.Min(d, Mathf.Min(Seg(x, y, 0.76f, 0.7f, 0.84f, 0.7f), Seg(x, y, 0.8f, 0.66f, 0.8f, 0.74f)));
                    d = Mathf.Min(d, Mathf.Min(Seg(x, y, 0.7f, 0.3f, 0.76f, 0.3f), Seg(x, y, 0.73f, 0.27f, 0.73f, 0.33f)));
                    return d;
                }
                default: return Mathf.Min(Poly(x, y, Bolt), Ring(x, y, 0.5f, 0.5f, 0.4f));
            }
        }

        /// <summary>Thirty cells (motif × palette): a dark painted board with tube-light strokes; the glow map is the
        /// strokes only.</summary>
        static void BuildAtlas(out Texture2D albedo, out Texture2D emission)
        {
            int w = Cell * Cols, h = Cell * Rows;
            var a = new Color32[w * h];
            var e = new Color32[w * h];
            for (int pr = 0; pr < Rows; pr++)
                for (int m = 0; m < Cols; m++)
                {
                    var col = Palette[pr];
                    for (int py = 0; py < Cell; py++)
                        for (int px = 0; px < Cell; px++)
                        {
                            float x = (px + 0.5f) / Cell, y = (py + 0.5f) / Cell;
                            float d = Motif(m, x, y);
                            float core = Mathf.Exp(-(d * d) / (0.012f * 0.012f));
                            float halo = Mathf.Exp(-(d * d) / (0.045f * 0.045f)) * 0.55f;
                            // The board: dark blue-black with a faint brushed texture and a thin frame.
                            float frame = x < 0.03f || x > 0.97f || y < 0.03f || y > 0.97f ? 0.25f : 0f;
                            float grain = 0.03f * Mathf.Sin(px * 1.7f + py * 0.3f) * Mathf.Sin(py * 0.9f);
                            var board = new Color(0.07f + grain + frame * 0.4f, 0.07f + grain + frame * 0.35f, 0.1f + grain + frame * 0.5f);
                            var lit = col * halo + Color.Lerp(col, Color.white, 0.55f) * core;
                            var c = board + lit * 0.9f;
                            int i = (pr * Cell + py) * w + m * Cell + px;
                            a[i] = new Color32((byte)(Mathf.Clamp01(c.r) * 255), (byte)(Mathf.Clamp01(c.g) * 255), (byte)(Mathf.Clamp01(c.b) * 255), 255);
                            e[i] = new Color32((byte)(Mathf.Clamp01(lit.r) * 255), (byte)(Mathf.Clamp01(lit.g) * 255), (byte)(Mathf.Clamp01(lit.b) * 255), 255);
                        }
                }
            albedo = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "r8.neonart", wrapMode = TextureWrapMode.Clamp, anisoLevel = 2 };
            albedo.SetPixels32(a);
            albedo.Apply(true, true);
            emission = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "r8.neonglow", wrapMode = TextureWrapMode.Clamp };
            emission.SetPixels32(e);
            emission.Apply(true, true);
        }

        static UnityEngine.Rect CellRect(int motif, int palette) =>
            new UnityEngine.Rect((motif + 0.02f) / Cols, (palette + 0.02f) / Rows, 0.96f / Cols, 0.96f / Rows);

        // MARK: Building

        GameObject BuildTags()
        {
            var b = new MeshBuilder();
            var slab = Mats.Lit("r8.tagslab", new Color(0.42f, 0.41f, 0.4f), 0.2f);
            var cap = Mats.Lit("r8.tagcap", new Color(0.3f, 0.3f, 0.32f), 0.3f);
            foreach (var t in NeonTags.All)
            {
                var foot = EventsGround.At(t.At);
                var f = EventsGround.Dir(t.Facing);
                float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                // The board stands just off the wall; the mural is on its face.
                b.OrientedBox(slab, cap, foot - f * 0.12f, new Vector3(3.3f, 2.6f, 0.22f), yaw);
                var face = foot + f * 0.006f + Vector3.up * 1.32f;
                b.Panel(artMat, face, f, 3.0f, 2.25f, CellRect(t.Motif, t.Palette));
            }
            b.MergePlain(Mats.PlainCity());
            var go = b.Bake("NeonTags", root, true, true, false);
            TagDraws = go.GetComponent<MeshRenderer>().sharedMaterials.Length;
            return go;
        }

        GameObject BuildRamps()
        {
            var b = new MeshBuilder();
            var yellow = Mats.Lit("r8.rampYellow", new Color(0.95f, 0.75f, 0.08f), 0.35f);
            var black = Mats.Lit("r8.rampBlack", new Color(0.06f, 0.06f, 0.07f), 0.35f);
            var steel = Mats.Lit("r8.rampSteel", new Color(0.4f, 0.42f, 0.45f), 0.5f, 0.6f);
            var board = Mats.Glow("r8.rampBoard", new Color(0.95f, 0.75f, 0.08f), new Color(1f, 0.7f, 0.1f) * 0.25f, 0.4f);
            var sideMat = Mats.Lit("r11.rampSide", new Color(0.86f, 0.7f, 0.16f), 0.3f);   // round 11: the sides read (they were dark steel)
            float L = (float)StuntJumps.RampLength, W = (float)StuntJumps.RampWidth;
            foreach (var r in StuntJumps.All)
            {
                var f = EventsGround.Dir(r.Heading);
                var side = new Vector3(f.z, 0, -f.x);
                var lipC = Units.ToWorld(r.Lip);
                float h = (float)r.LipHeight;
                float G(Vector3 p) => 0.02f + WorldGround.Height(p);
                // Stripes up the slope: yellow and black chevron bands.
                const int bands = 6;
                for (int i = 0; i < bands; i++)
                {
                    float t0 = i / (float)bands, t1 = (i + 1) / (float)bands;
                    var c0 = lipC - f * (L * (1 - t0)); var c1 = lipC - f * (L * (1 - t1));
                    var a0 = c0 - side * (W / 2); var b0 = c0 + side * (W / 2); var a1 = c1 - side * (W / 2); var b1 = c1 + side * (W / 2);
                    a0.y = G(a0) + h * t0; b0.y = G(b0) + h * t0; a1.y = G(a1) + h * t1; b1.y = G(b1) + h * t1;
                    b.Quad(i % 2 == 0 ? yellow : black, a0, a1, b1, b0, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                }
                // Sides (triangles) and the back face under the lip.
                var footL = lipC - f * L - side * (W / 2); var footR = lipC - f * L + side * (W / 2);
                var lipL = lipC - side * (W / 2); var lipR = lipC + side * (W / 2);
                footL.y = G(footL); footR.y = G(footR);
                var lipLt = lipL; lipLt.y = G(lipL) + h; var lipRt = lipR; lipRt.y = G(lipR) + h;
                var lipLb = lipL; lipLb.y = G(lipL); var lipRb = lipR; lipRb.y = G(lipR);
                b.Quad(sideMat, footL, lipLt, lipLb, lipLb, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(sideMat, footL, lipLb, lipLt, lipLt, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(sideMat, footR, lipRb, lipRt, lipRt, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(sideMat, footR, lipRt, lipRb, lipRb, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(steel, lipLb, lipLt, lipRt, lipRb, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(steel, lipRb, lipRt, lipLt, lipLb, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                // Marker board on a post beside the foot: "this way up".
                var post = lipC - f * (L + 4f) + side * (W / 2 + 1.2f);
                post.y = G(post);
                b.Cylinder(steel, steel, post, 0.06f, 2.4f, 6);
                float yaw = Mathf.Atan2(-f.x, -f.z) * Mathf.Rad2Deg;
                b.OrientedBox(board, board, post + Vector3.up * 1.9f, new Vector3(1.1f, 0.8f, 0.05f), yaw);
                // A black chevron on the board's face (toward the approaching car).
                var face = post + Vector3.up * 2.3f - f * 0.03f;
                b.Beam(black, face + side * 0.32f + Vector3.up * 0.18f, face, 0.09f);
                b.Beam(black, face, face - side * 0.32f + Vector3.up * 0.18f, 0.09f);
            }
            b.MergePlain(Mats.PlainCity());
            var go = b.Bake("StuntRamps", root, true, true, false);
            RampDraws = go.GetComponent<MeshRenderer>().sharedMaterials.Length;
            return go;
        }

        /// <summary>The murals glow brighter as night falls.</summary>
        public void Tick(float night)
        {
            if (Mathf.Abs(night - lastNight) < 0.02f) return;
            lastNight = night;
            artMat.SetColor("_EmissionColor", Color.white * Mathf.Lerp(0.35f, 3.4f, night));
        }
    }
}
