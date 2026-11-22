using UnityEngine;

namespace NeonGateway
{
    /// <summary>Procedural textures (no image assets): asphalt, paving, facades with window
    /// emission maps, container ribs. Deterministic so every run looks the same.</summary>
    public static class Textures
    {
        static float Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        static float Noise(float x, float y, int s)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(xi, yi, s), b = Hash(xi + 1, yi, s), c = Hash(xi, yi + 1, s), d = Hash(xi + 1, yi + 1, s);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static Texture2D Make(int size, string name, bool linear = false)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            return t;
        }

        /// <summary>Asphalt: fine aggregate, darker tyre tracks, a few patches. One tile = 4 m.</summary>
        public static Texture2D Asphalt()
        {
            int N = 256;
            var t = Make(N, "asphalt");
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float g = 0.17f + 0.05f * Noise(x * 0.5f, y * 0.5f, 1) + 0.04f * (Hash(x, y, 2) - 0.5f) + 0.03f * Noise(x / 40f, y / 40f, 3);
                    if (Hash(x, y, 4) > 0.985f) g += 0.08f;
                    px[y * N + x] = new Color(g, g, g * 1.04f, 1);
                }
            t.SetPixels(px); t.Apply(true); return t;
        }

        /// <summary>Paving slabs with joints. One tile = 3 m (2 × 2 slabs).</summary>
        public static Texture2D Paving(Color tint)
        {
            int N = 256;
            var t = Make(N, "paving");
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int sx = x / 128, sy = y / 128;
                    float joint = (x % 128 < 3 || y % 128 < 3) ? 0.55f : 1f;
                    float g = (0.92f + 0.08f * Hash(sx, sy, 7)) * (0.94f + 0.06f * Noise(x * 0.3f, y * 0.3f, 8)) * joint;
                    px[y * N + x] = tint * g;
                    px[y * N + x].a = 1;
                }
            t.SetPixels(px); t.Apply(true); return t;
        }

        public static Texture2D Grass()
        {
            int N = 256;
            var t = Make(N, "grass");
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float n = 0.6f * Noise(x / 12f, y / 12f, 11) + 0.4f * Hash(x, y, 12);
                    px[y * N + x] = new Color(0.16f + 0.08f * n, 0.30f + 0.14f * n, 0.10f + 0.05f * n, 1);
                }
            t.SetPixels(px); t.Apply(true); return t;
        }

        /// <summary>
        /// A facade: four bays by four floors (the UV tile is 12 m wide, 12.8 m high). Albedo has
        /// the wall, mullions, sills and glass; the emission map has the lit windows (some warm,
        /// some cool, some dark), so at night the building glows window by window.
        /// </summary>
        public static void Facade(int style, out Texture2D albedo, out Texture2D emission)
        {
            int N = 256;
            albedo = Make(N, "facade" + style);
            emission = Make(N, "facadeE" + style);
            var a = new Color[N * N];
            var e = new Color[N * N];
            Color wall = style switch
            {
                0 => new Color(0.55f, 0.52f, 0.48f),   // limestone
                1 => new Color(0.42f, 0.24f, 0.19f),   // brick
                2 => new Color(0.24f, 0.27f, 0.30f),   // dark glass tower
                3 => new Color(0.70f, 0.68f, 0.64f),   // white render
                _ => new Color(0.36f, 0.38f, 0.42f),   // concrete
            };
            Color glass = style == 2 ? new Color(0.10f, 0.16f, 0.22f) : new Color(0.08f, 0.10f, 0.13f);
            int bayW = N / 4, floorH = N / 4;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int bx = x / bayW, fy = y / floorH;
                    float lx = (x % bayW) / (float)bayW, ly = (y % floorH) / (float)floorH;
                    bool win;
                    if (style == 2) win = lx > 0.04f && lx < 0.96f && ly > 0.08f && ly < 0.94f;       // curtain wall
                    else win = lx > 0.2f && lx < 0.8f && ly > 0.3f && ly < 0.86f;
                    float grain = 0.93f + 0.07f * Noise(x * 0.4f, y * 0.4f, 20 + style);
                    if (style == 1 && !win)
                    {
                        // Brick courses.
                        int row = y / 6;
                        bool mortar = y % 6 == 0 || ((x + (row % 2) * 6) % 12 == 0);
                        grain *= mortar ? 0.7f : 0.92f + 0.12f * Hash(x / 12, row, 21);
                    }
                    Color c;
                    if (win)
                    {
                        bool mull = Mathf.Abs(lx - 0.5f) < 0.012f && style != 2;
                        c = mull ? wall * 0.5f : glass * (0.85f + 0.3f * ly);
                        // Lit or not, decided per window.
                        float h = Hash(bx, fy, 30 + style);
                        Color lit = h < 0.38f ? new Color(1.0f, 0.78f, 0.45f) : h < 0.5f ? new Color(0.65f, 0.8f, 1.0f) : Color.black;
                        if (style == 2) lit *= 0.7f;
                        e[y * N + x] = mull ? Color.black : lit * (0.75f + 0.25f * Hash(bx * 7 + 3, fy, 31)) * (1f - 0.35f * ly);
                    }
                    else
                    {
                        bool sill = style != 2 && ly > 0.26f && ly < 0.3f && lx > 0.17f && lx < 0.83f;
                        c = (sill ? wall * 1.15f : wall) * grain;
                        e[y * N + x] = Color.black;
                    }
                    c.a = 1; e[y * N + x].a = 1;
                    a[y * N + x] = c;
                }
            albedo.SetPixels(a); albedo.Apply(true);
            emission.SetPixels(e); emission.Apply(true);
        }

        /// <summary>Shopfronts: big glass, a fascia band and a lit sign strip. UV tile 6 m × 4.5 m.</summary>
        public static void Shopfront(out Texture2D albedo, out Texture2D emission)
        {
            int N = 128;
            albedo = Make(N, "shop");
            emission = Make(N, "shopE");
            var a = new Color[N * N];
            var e = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float lx = x / (float)N, ly = y / (float)N;
                    Color c, em = Color.black;
                    if (ly > 0.78f) { c = new Color(0.12f, 0.12f, 0.14f); if (ly > 0.82f && ly < 0.94f && lx > 0.1f && lx < 0.9f) em = new Color(1f, 0.35f, 0.6f) * 0.9f; }
                    else if (lx < 0.05f || lx > 0.95f || ly < 0.06f) c = new Color(0.2f, 0.2f, 0.22f);
                    else { c = new Color(0.1f, 0.13f, 0.15f); em = new Color(1f, 0.85f, 0.6f) * (0.35f + 0.25f * ly); }
                    c.a = 1; em.a = 1;
                    a[y * N + x] = c; e[y * N + x] = em;
                }
            albedo.SetPixels(a); albedo.Apply(true);
            emission.SetPixels(e); emission.Apply(true);
        }

        public static Texture2D Ribbed(Color tint)
        {
            int N = 64;
            var t = Make(N, "ribs");
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float rib = 0.82f + 0.18f * Mathf.Abs(Mathf.Sin(x * Mathf.PI / 8f));
                    float rust = Noise(x / 6f, y / 6f, 40) > 0.75f ? 0.8f : 1f;
                    px[y * N + x] = tint * rib * rust; px[y * N + x].a = 1;
                }
            t.SetPixels(px); t.Apply(true); return t;
        }

        public static Texture2D Black()
        {
            var t = new Texture2D(4, 4); var px = new Color[16]; for (int i = 0; i < 16; i++) px[i] = Color.black;
            t.SetPixels(px); t.Apply(); return t;
        }

        static Texture2D softDot;
        /// <summary>A soft round blob (smoke puffs, lamp glows), white with alpha falling off to the edge.</summary>
        public static Texture2D SoftDot()
        {
            if (softDot != null) return softDot;
            const int N = 64;
            softDot = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "fx.softdot", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2 - 1, dy = (y + 0.5f) / N * 2 - 1;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * a * (3 - 2 * a) * 255));
                }
            softDot.SetPixels32(px);
            softDot.Apply(true, true);
            return softDot;
        }

        static Texture2D streak;
        /// <summary>A vertical streak: bright in the middle, fading at both ends and the sides (rain, sparks).</summary>
        public static Texture2D Streak()
        {
            if (streak != null) return streak;
            const int W = 8, H = 64;
            streak = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "fx.streak", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / W * 2 - 1), v = (y + 0.5f) / H;
                    float a = Mathf.Clamp01(1 - u) * Mathf.Sin(v * Mathf.PI);
                    px[y * W + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            streak.SetPixels32(px);
            streak.Apply(false, true);
            return streak;
        }

        static Texture2D waterNormal;

        /// <summary>Round 5: a tileable ripple normal map (256², linear) for the water: 24 sine waves on whole-number
        /// wave vectors (so it tiles), normals from their exact slopes.</summary>
        public static Texture2D WaterNormal()
        {
            if (waterNormal != null) return waterNormal;
            const int N = 256, Waves = 24;
            var rng = new System.Random(911);
            var kx = new int[Waves]; var ky = new int[Waves]; var amp = new float[Waves]; var ph = new float[Waves];
            for (int k = 0; k < Waves; k++)
            {
                int f = 2 + rng.Next(14);
                double a = rng.NextDouble() * System.Math.PI * 2;
                kx[k] = (int)System.Math.Round(System.Math.Cos(a) * f); ky[k] = (int)System.Math.Round(System.Math.Sin(a) * f);
                if (kx[k] == 0 && ky[k] == 0) kx[k] = 1;
                amp[k] = 0.6f / (f * f) * (0.6f + (float)rng.NextDouble());
                ph[k] = (float)(rng.NextDouble() * System.Math.PI * 2);
            }
            waterNormal = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "fx.waternormal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N, dx = 0f, dy = 0f;
                    for (int k = 0; k < Waves; k++)
                    {
                        float c = Mathf.Cos(2f * Mathf.PI * (kx[k] * u + ky[k] * v) + ph[k]) * amp[k] * 2f * Mathf.PI;
                        dx += c * kx[k]; dy += c * ky[k];
                    }
                    var n = new Vector3(-dx * 0.6f, 1f, -dy * 0.6f).normalized;
                    px[y * N + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255), (byte)((n.z * 0.5f + 0.5f) * 255), (byte)((n.y * 0.5f + 0.5f) * 255), 255);
                }
            waterNormal.SetPixels32(px);
            waterNormal.Apply(true, true);
            return waterNormal;
        }
    }

}
