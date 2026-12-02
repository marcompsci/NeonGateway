using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 (phase 23): the pictures of the clues - a folded note, a sticky note, the back of a photo, a wall calendar
    /// with red rings round the dates, a painting of the bay with a word in its corner, a shelf of book spines - drawn
    /// once per clue into a small texture with the built-in 5×7 pixel font. The same texture goes on the prop in the
    /// room and, big, on the close-up card, so what you read up close is what's on the wall.
    /// </summary>
    public static class ClueTex
    {
        public const int Size = 256;

        sealed class Canvas
        {
            public readonly Color32[] Px;
            public readonly int W, H;
            public Canvas(int w, int h, Color32 bg) { W = w; H = h; Px = new Color32[w * h]; for (int i = 0; i < Px.Length; i++) Px[i] = bg; }

            /// <summary>y measured from the top.</summary>
            public void Rect(int x0, int y0, int x1, int y1, Color32 c)
            {
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(H, y1); y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(W, x1); x++) Px[(H - 1 - y) * W + x] = c;
            }

            public void Dot(int x, int y, Color32 c) { if (x >= 0 && x < W && y >= 0 && y < H) Px[(H - 1 - y) * W + x] = c; }

            public static int Width(string s, int scale)
            {
                int n = 0;
                foreach (var ch in s) n += SignAtlas.Glyph(ch) == null ? 4 : 6;
                return Mathf.Max(0, n - 1) * scale;
            }

            /// <summary>Text with its top-left at (x, y from the top).</summary>
            public void Text(string s, int x, int y, int scale, Color32 c)
            {
                foreach (var ch in s)
                {
                    var g = SignAtlas.Glyph(ch);
                    if (g == null) { x += 4 * scale; continue; }
                    for (int gy = 0; gy < 7; gy++)
                        for (int gx = 0; gx < 5; gx++)
                        {
                            if (g[gy][gx] != '#') continue;
                            for (int sy = 0; sy < scale; sy++)
                                for (int sx = 0; sx < scale; sx++) Dot(x + gx * scale + sx, y + gy * scale + sy, c);
                        }
                    x += 6 * scale;
                }
            }

            public void Centred(string s, int y, int scale, Color32 c) => Text(s, (W - Width(s, scale)) / 2, y, scale, c);

            public void Ring(int cx, int cy, float r, float thick, Color32 c)
            {
                for (int y = (int)(cy - r - thick); y <= cy + r + thick; y++)
                    for (int x = (int)(cx - r - thick); x <= cx + r + thick; x++)
                    {
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                        if (Mathf.Abs(d - r) <= thick * 0.5f) Dot(x, y, c);
                    }
            }

            public Texture2D Bake(string name)
            {
                var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
                t.SetPixels32(Px);
                t.Apply(true, false);
                return t;
            }
        }

        static readonly Color32 Ink = new Color32(30, 32, 48, 255), Pencil = new Color32(70, 70, 76, 255), Red = new Color32(205, 30, 36, 255);

        /// <summary>The clue's picture (a new texture: callers keep it while the room is up and destroy it after).</summary>
        public static Texture2D Make(SafeDef s)
        {
            switch (s.Clue)
            {
                case ClueKind.Note: return Note(s);
                case ClueKind.StickyNote: return Sticky(s);
                case ClueKind.PhotoBack: return Photo(s);
                case ClueKind.Calendar: return Calendar(s);
                case ClueKind.Painting: return Painting(s);
                default: return Books(s);
            }
        }

        /// <summary>A trail/vault clue found outside a room (the pieces or the photo's back): drawn as a photo back.</summary>
        public static Texture2D MakeLines(string[] lines)
        {
            var c = new Canvas(Size, Size, new Color32(238, 232, 214, 255));
            int y = 40;
            foreach (var l in lines) { c.Centred(l, y, l.Length <= 8 ? 4 : 2, Pencil); y += l.Length <= 8 ? 44 : 26; }
            return c.Bake("clue.lines");
        }

        static Texture2D Note(SafeDef s)
        {
            var c = new Canvas(Size, Size, new Color32(244, 238, 220, 255));
            for (int y = 34; y < Size; y += 22) c.Rect(10, y, Size - 10, y + 1, new Color32(170, 190, 220, 255));   // ruled lines
            c.Rect(0, Size / 2, Size, Size / 2 + 1, new Color32(210, 202, 184, 255));                               // the fold
            int yy = 18;
            foreach (var l in s.ClueLines)
            {
                bool code = l.Replace(" ", "") == s.Code;
                int scale = code ? 4 : 2;
                if (code) c.Centred(l, yy + 6, scale, Ink); else Wrap(c, l, 14, ref yy, scale, Ink);
                yy += code ? 48 : 0;
            }
            return c.Bake("clue.note");
        }

        static void Wrap(Canvas c, string line, int x, ref int y, int scale, Color32 col)
        {
            var words = line.Split(' ');
            string cur = "";
            foreach (var w in words)
            {
                string next = cur.Length == 0 ? w : cur + " " + w;
                if (Canvas.Width(next, scale) > Size - 2 * x) { c.Text(cur, x, y, scale, col); y += 22; cur = w; }
                else cur = next;
            }
            if (cur.Length > 0) { c.Text(cur, x, y, scale, col); y += 22; }
        }

        static Texture2D Sticky(SafeDef s)
        {
            var c = new Canvas(Size, Size, new Color32(250, 226, 92, 255));
            c.Rect(0, 0, Size, 26, new Color32(236, 206, 70, 255));   // the sticky strip
            c.Centred(s.Code, 92, s.Code.Length > 5 ? 5 : 6, Ink);
            c.Centred(s.ClueLines.Length > 1 ? s.ClueLines[1] : "", 190, 2, Pencil);
            return c.Bake("clue.sticky");
        }

        static Texture2D Photo(SafeDef s)
        {
            var c = new Canvas(Size, Size, new Color32(236, 230, 214, 255));
            c.Rect(8, 8, Size - 8, 10, new Color32(200, 194, 178, 255));
            int y = 50;
            foreach (var l in s.ClueLines)
            {
                bool code = l.Replace(" ", "") == s.Code;
                if (code) { c.Centred(l, y + 10, 4, Pencil); y += 60; }
                else { int yy = y; Wrap(c, l, 16, ref yy, 2, Pencil); y = yy + 10; }
            }
            return c.Bake("clue.photo");
        }

        static Texture2D Calendar(SafeDef s)
        {
            var c = new Canvas(Size, Size, new Color32(248, 248, 244, 255));
            c.Rect(0, 0, Size, 40, new Color32(190, 40, 52, 255));
            c.Centred(s.ClueLines[0].ToUpperInvariant(), 12, 3, new Color32(255, 250, 240, 255));
            // 28 days in a 7×4 grid.
            int gx0 = 10, gy0 = 52, cw = (Size - 20) / 7, ch = (Size - 62) / 4;
            for (int i = 0; i <= 7; i++) c.Rect(gx0 + i * cw, gy0, gx0 + i * cw + 1, gy0 + 4 * ch, new Color32(200, 200, 205, 255));
            for (int j = 0; j <= 4; j++) c.Rect(gx0, gy0 + j * ch, gx0 + 7 * cw + 1, gy0 + j * ch + 1, new Color32(200, 200, 205, 255));
            for (int d = 1; d <= 28; d++)
            {
                int col = (d - 1) % 7, row = (d - 1) / 7;
                string t = d.ToString();
                int x = gx0 + col * cw + (cw - Canvas.Width(t, 2)) / 2, y = gy0 + row * ch + (ch - 14) / 2;
                c.Text(t, x, y, 2, Ink);
                foreach (var circled in s.Circled)
                    if (circled == d) { c.Ring(gx0 + col * cw + cw / 2, gy0 + row * ch + ch / 2, Mathf.Min(cw, ch) * 0.42f, 3f, Red); c.Ring(gx0 + col * cw + cw / 2 + 1, gy0 + row * ch + ch / 2, Mathf.Min(cw, ch) * 0.45f, 2f, Red); }
            }
            return c.Bake("clue.calendar");
        }

        static Texture2D Painting(SafeDef s)
        {
            var c = new Canvas(Size, Size, new Color32(0, 0, 0, 255));
            // A sunset over the bay: sky bands, a low sun, hills, water with streaks.
            for (int y = 0; y < Size; y++)
            {
                float t = y / (float)Size;
                Color32 col = t < 0.55f ? Color32.Lerp(new Color32(60, 40, 110, 255), new Color32(250, 150, 90, 255), t / 0.55f)
                                        : Color32.Lerp(new Color32(40, 70, 110, 255), new Color32(20, 30, 60, 255), (t - 0.55f) / 0.45f);
                c.Rect(0, y, Size, y + 1, col);
            }
            for (int y = 110; y < 141; y++) for (int x = 150; x < 200; x++) if ((x - 175) * (x - 175) + (y - 140) * (y - 140) < 26 * 26 && y < 141) c.Dot(x, y, new Color32(255, 214, 120, 255));
            for (int x = 0; x < Size; x++)
            {
                int top = 120 + (int)(18 * Mathf.Sin(x * 0.03f) + 8 * Mathf.Sin(x * 0.11f + 1f));
                c.Rect(x, top, x + 1, 141, new Color32(46, 36, 70, 255));
            }
            for (int k = 0; k < 18; k++) { int y = 150 + k * 5; int x0 = 120 + (k * 37) % 90; c.Rect(x0, y, x0 + 30 + k % 3 * 10, y + 1, new Color32(240, 170, 110, 255)); }
            // The word, small, in the bottom-right corner, and the painter's name under it.
            var word = s.Code;
            c.Text(word, Size - 16 - Canvas.Width(word, 2), Size - 44, 2, new Color32(250, 236, 200, 255));
            var who = s.ClueLines.Length > 1 ? s.ClueLines[1].ToUpperInvariant() : "";
            c.Text(who, Size - 12 - Canvas.Width(who, 1), Size - 20, 1, new Color32(200, 190, 170, 255));
            return c.Bake("clue.painting");
        }

        static Texture2D Books(SafeDef s)
        {
            var c = new Canvas(Size, Size, new Color32(70, 46, 28, 255));
            Color32[] spines = { new Color32(120, 30, 40, 255), new Color32(30, 60, 110, 255), new Color32(40, 90, 60, 255), new Color32(150, 120, 60, 255), new Color32(60, 50, 90, 255), new Color32(30, 30, 34, 255) };
            int x = 6, pulled = 4, i = 0;
            while (x < Size - 6)
            {
                int w = i == pulled ? 34 : 18 + (i * 7) % 14;
                var col = i == pulled ? new Color32(236, 226, 196, 255) : spines[i % spines.Length];
                int top = i == pulled ? 14 : 24 + (i * 13) % 20;
                c.Rect(x, top, x + w, Size - 10, col);
                c.Rect(x, top + 10, x + w, top + 12, new Color32(210, 180, 90, 255));
                if (i == pulled)
                {
                    // The title, one letter under another down the spine.
                    int y = 34;
                    foreach (var ch in s.Code) { c.Text(ch.ToString(), x + (w - 10) / 2, y, 2, Ink); y += 18; }
                }
                x += w + 2;
                i++;
            }
            c.Rect(0, Size - 10, Size, Size, new Color32(50, 32, 20, 255));
            return c.Bake("clue.books");
        }
    }
}
