using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Painted boards drawn once at startup into one texture with the built-in 5×7 font (SignAtlas.Glyph): the green
    /// street-name blades, the expressway's guide signs, the billboard ads and the gas station's price panel. Every
    /// word on them is invented for Port Aurora. Shelf-packed; `Uv(key)` gives a board's rectangle.
    /// </summary>
    public sealed class TextBoards
    {
        public struct Board
        {
            public string Key;
            public string[] Lines;
            public int[] Scales;
            public Color32 Top, Bottom, Text, Accent;
            public int W, H;
            /// <summary>0 plain, 1 white border, 2 sun, 3 waves, 4 wheel, 5 stripes, 6 octagon (stop).</summary>
            public int Motif;
        }

        public readonly Texture2D Texture;
        readonly Dictionary<string, Rect> rects = new Dictionary<string, Rect>();
        readonly Dictionary<string, float> aspects = new Dictionary<string, float>();

        public TextBoards(string name, int width, int height, IList<Board> boards)
        {
            var px = new Color32[width * height];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(40, 40, 40, 255);
            int x = 0, y = 0, shelf = 0;
            foreach (var b in boards)
            {
                if (x + b.W > width) { x = 0; y += shelf + 4; shelf = 0; }
                if (y + b.H > height) { Debug.LogWarning($"[NG World] {name}: no room for {b.Key}"); break; }
                Draw(px, width, x, y, b);
                rects[b.Key] = new Rect((float)x / width, (float)y / height, (float)b.W / width, (float)b.H / height);
                aspects[b.Key] = (float)b.W / b.H;
                x += b.W + 4;
                shelf = Mathf.Max(shelf, b.H);
            }
            Texture = new Texture2D(width, height, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            Texture.SetPixels32(px);
            Texture.Apply(true, true);
        }

        public Rect Uv(string key) => rects.TryGetValue(key, out var r) ? r : new Rect(0, 0, 0.01f, 0.01f);
        public float Aspect(string key) => aspects.TryGetValue(key, out var a) ? a : 1f;
        public bool Has(string key) => rects.ContainsKey(key);

        static int TextWidth(string s, int scale)
        {
            int n = 0;
            foreach (var ch in s) n += SignAtlas.Glyph(ch) == null ? 4 : 6;
            return Mathf.Max(0, n - 1) * scale;
        }

        static void Draw(Color32[] px, int width, int ox, int oy, Board b)
        {
            // Background gradient (texture rows go up: oy is the bottom of the board).
            for (int j = 0; j < b.H; j++)
            {
                float t = (float)j / Mathf.Max(1, b.H - 1);
                var c = Color32.Lerp(b.Bottom, b.Top, t);
                for (int i = 0; i < b.W; i++) px[(oy + j) * width + ox + i] = c;
            }
            void Dot(int i, int j, Color32 c)
            {
                if (i < 0 || j < 0 || i >= b.W || j >= b.H) return;
                px[(oy + j) * width + ox + i] = c;
            }
            switch (b.Motif)
            {
                case 2:
                {
                    // A setting sun with bands.
                    int cx = b.W * 3 / 4, cy = b.H / 3, r = b.H / 3;
                    for (int j = 0; j < b.H; j++)
                        for (int i = 0; i < b.W; i++)
                        {
                            int dx = i - cx, dy = j - cy;
                            if (dx * dx + dy * dy < r * r && ((j - cy + r) / Mathf.Max(1, r / 5)) % 2 == 0) Dot(i, j, b.Accent);
                        }
                    break;
                }
                case 3:
                    for (int i = 0; i < b.W; i++)
                        for (int k = 0; k < 3; k++)
                        {
                            int j = (int)(b.H * (0.12f + 0.08f * k) + Mathf.Sin(i * 0.08f + k) * b.H * 0.04f);
                            for (int w = 0; w < 4; w++) Dot(i, j + w, b.Accent);
                        }
                    break;
                case 4:
                {
                    int cx = b.W * 4 / 5, cy = b.H / 2, r = (int)(b.H * 0.38f);
                    for (int a = 0; a < 720; a++)
                    {
                        float ang = a * Mathf.PI / 360f;
                        for (int w = 0; w < 3; w++) Dot(cx + (int)(Mathf.Cos(ang) * (r - w)), cy + (int)(Mathf.Sin(ang) * (r - w)), b.Accent);
                        if (a % 60 == 0)
                            for (int s = 0; s < r; s++) Dot(cx + (int)(Mathf.Cos(ang) * s), cy + (int)(Mathf.Sin(ang) * s), b.Accent);
                    }
                    break;
                }
                case 5:
                    for (int j = 0; j < b.H; j++)
                        for (int i = 0; i < b.W; i++)
                            if (((i + j) / 18) % 2 == 0 && j < b.H / 5) Dot(i, j, b.Accent);
                    break;
                case 6:
                {
                    // A red octagon on white.
                    int cx = b.W / 2, cy = b.H / 2, r = b.H / 2 - 1;
                    for (int j = 0; j < b.H; j++)
                        for (int i = 0; i < b.W; i++)
                        {
                            int dx = Mathf.Abs(i - cx), dy = Mathf.Abs(j - cy);
                            bool inO = dx <= r && dy <= r && dx + dy <= r * 1.42f;
                            bool inI = dx <= r - 4 && dy <= r - 4 && dx + dy <= (r - 4) * 1.42f;
                            if (!inO) Dot(i, j, new Color32(0, 0, 0, 0));
                            else if (!inI) Dot(i, j, new Color32(240, 240, 240, 255));
                        }
                    break;
                }
            }
            if (b.Motif == 1 || b.Motif == 2 || b.Motif == 3 || b.Motif == 4)
            {
                // A white (or accent) border.
                var bc = b.Motif == 1 ? b.Text : b.Accent;
                for (int i = 2; i < b.W - 2; i++) { Dot(i, 2, bc); Dot(i, 3, bc); Dot(i, b.H - 3, bc); Dot(i, b.H - 4, bc); }
                for (int j = 2; j < b.H - 2; j++) { Dot(2, j, bc); Dot(3, j, bc); Dot(b.W - 3, j, bc); Dot(b.W - 4, j, bc); }
            }
            // Text lines, centred (left-aligned when a sun or wheel takes the right side).
            int lines = b.Lines.Length;
            int total = 0;
            for (int l = 0; l < lines; l++) total += 7 * b.Scales[l] + (l > 0 ? b.Scales[l] * 3 : 0);
            int yy = (b.H + total) / 2;
            bool left = b.Motif == 2 || b.Motif == 4;
            for (int l = 0; l < lines; l++)
            {
                int sc = b.Scales[l];
                if (l > 0) yy -= sc * 3;
                yy -= 7 * sc;
                string s = b.Lines[l];
                int tw = TextWidth(s, sc);
                int xx = left ? Mathf.Max(8, b.W / 16) : (b.W - tw) / 2;
                foreach (var ch in s)
                {
                    var g = SignAtlas.Glyph(ch);
                    if (g == null) { xx += 4 * sc; continue; }
                    for (int gy = 0; gy < 7; gy++)
                        for (int gx = 0; gx < 5; gx++)
                        {
                            if (g[gy][gx] != '#') continue;
                            for (int sy = 0; sy < sc; sy++)
                                for (int sx = 0; sx < sc; sx++)
                                    Dot(xx + gx * sc + sx, yy + (6 - gy) * sc + sy, b.Text);
                        }
                    xx += 6 * sc;
                }
            }
        }
    }
}
