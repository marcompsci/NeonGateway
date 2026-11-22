using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Shop and neon signs, drawn once at startup into one texture (albedo + emission) with a built-in 5×7 pixel
    /// font, so every sign in the city is one material and can be batched into the dressing mesh. Every name is
    /// invented for Port Aurora.
    /// </summary>
    public static class SignAtlas
    {
        public static readonly string[] Names =
        {
            "NOODLE NOVA", "TIDE & TONIC", "LUCKY LANTERN", "VOLT VIDEO", "ECHO RECORDS", "MOONWAKE MART",
            "SALT & SOY", "NEON NAILS", "KITE COFFEE", "GRID GYM", "ORBIT ARCADE", "DOCKSIDE DINER",
            "VELVET VINYL", "ROSE KARAOKE", "SUDS LAUNDRY", "CORAL CINEMA", "BYTE BAR", "HARBOR HOTEL",
            "PIER 9 PIZZA", "GLOW BOWL", "STARFISH SUSHI", "MIDNIGHT MOTEL", "AURORA BOOKS", "TWIN TIDES",
            // Round 4: the boulevard, the wharf and the beach (every name invented for Port Aurora).
            "TAQUERIA LUNA", "DONUT GALAXY", "PHO CORNER", "NAILS & CO", "LIQUOR MART", "BOBA BLISS",
            "SUN CLEANERS", "VIDEO VAULT", "BURRITO KING", "CELL SPOT", "THRIFT TIDE", "BRISA PLAZA",
            "PALMERA CENTER", "SUNBURST MART", "SATELLITE DINER", "DRIFTWOOD MOTEL", "SAND DOLLAR INN", "VACANCY",
            "WAVE WASH", "IRONSIDE TERMINAL", "BRIGHTWATER FISH CO", "CRAB SHACK", "OYSTER BAR", "BAIT & TACKLE",
            "SALT HOUSE", "SURF SHACK", "TACOS PLAYA", "ICE CREAM", "BIKE RENTALS", "SUNDIAL SNACKS",
            "SHAVE ICE", "BEACH GEAR", "FISH TACOS", "CASA PALOMA", "SUNBURST", "SUNDIAL PIER",
            "OPEN 24 HRS", "COCKTAILS", "AURORA FM",
            // Round 7: the marina, the canyon road, the tunnel, the arcade.
            "BRIGHTWATER MARINA", "BOATS & JET SKIS", "PALOMA CANYON RD", "GULL POINT OVERLOOK", "EMBER HILL TUNNEL",
            "PIXEL PIER ARCADE",
        };

        /// <summary>The first names are generic shops (the city picks from these for shopfronts at random).</summary>
        public const int ShopCount = 24;

        /// <summary>The atlas slot of a sign's name (0 if it isn't in the list).</summary>
        public static int IndexOf(string name)
        {
            for (int i = 0; i < Names.Length; i++) if (Names[i] == name) return i;
            return 0;
        }

        /// <summary>The neon colour of each sign (the tube colour at night).</summary>
        public static Color ColourOf(int i)
        {
            var c = new[]
            {
                new Color(1f, 0.25f, 0.68f), new Color(0.25f, 0.96f, 0.93f), new Color(1f, 0.62f, 0.25f), new Color(0.62f, 0.5f, 1f),
                new Color(1f, 0.84f, 0.3f), new Color(0.45f, 1f, 0.6f), new Color(1f, 0.33f, 0.38f), new Color(0.35f, 0.7f, 1f),
            };
            return c[i % c.Length];
        }

        public const int Columns = 4, Rows = 18;   // round 7: two more rows for the new names
        const int SlotW = 400, SlotH = 60, Scale = 3, Pad = 10;
        static Texture2D albedo, emission;

        /// <summary>UV rectangle of sign `i` in the atlas.</summary>
        public static Rect Uv(int i)
        {
            i %= Names.Length;
            int col = i % Columns, row = i / Columns;
            float w = Columns * SlotW, h = Rows * SlotH;
            // Only the part with text: centre the board around the word.
            int textW = Width(Names[i]) * Scale + Pad * 2;
            float x0 = col * SlotW + (SlotW - textW) / 2f;
            return new Rect(x0 / w, row * SlotH / h, textW / w, SlotH / h);
        }

        /// <summary>Width/height of sign `i`'s board (for a board `height` metres tall).</summary>
        public static float Aspect(int i)
        {
            var r = Uv(i);
            return r.width * Columns * SlotW / (r.height * Rows * SlotH);
        }

        public static void Textures(out Texture2D albedoTex, out Texture2D emissionTex)
        {
            if (albedo == null) Build();
            albedoTex = albedo;
            emissionTex = emission;
        }

        static int Width(string s)
        {
            int n = 0;
            foreach (var ch in s) n += Glyph(ch) == null ? 4 : 6;
            return Mathf.Max(0, n - 1);
        }

        static void Build()
        {
            int W = Columns * SlotW, H = Rows * SlotH;
            var a = new Color32[W * H];
            var e = new Color32[W * H];
            var board = new Color32(18, 14, 26, 255);
            for (int i = 0; i < a.Length; i++) { a[i] = board; e[i] = new Color32(0, 0, 0, 255); }
            var lit = new bool[W * H];
            for (int i = 0; i < Names.Length && i < Columns * Rows; i++)
            {
                int col = i % Columns, row = i / Columns;
                string name = Names[i];
                int x = col * SlotW + (SlotW - Width(name) * Scale) / 2;
                int y = row * SlotH + (SlotH - 7 * Scale) / 2;
                foreach (var ch in name)
                {
                    var g = Glyph(ch);
                    if (g == null) { x += 4 * Scale; continue; }
                    for (int gy = 0; gy < 7; gy++)
                        for (int gx = 0; gx < 5; gx++)
                        {
                            if (g[gy][gx] != '#') continue;
                            for (int sy = 0; sy < Scale; sy++)
                                for (int sx = 0; sx < Scale; sx++)
                                {
                                    int px = x + gx * Scale + sx, py = y + (6 - gy) * Scale + sy;
                                    if (px >= 0 && px < W && py >= 0 && py < H) lit[py * W + px] = true;
                                }
                        }
                    x += 6 * Scale;
                }
            }
            // Tubes: the lit pixels in the sign's colour, with a soft halo (splatted from each lit pixel) in the emission map.
            var halo = new float[W * H];
            for (int py = 0; py < H; py++)
                for (int px = 0; px < W; px++)
                {
                    if (!lit[py * W + px]) continue;
                    for (int dy = -3; dy <= 3; dy++)
                        for (int dx = -3; dx <= 3; dx++)
                        {
                            int qx = px + dx, qy = py + dy;
                            if (qx < 0 || qy < 0 || qx >= W || qy >= H) continue;
                            float h = 1f - Mathf.Sqrt(dx * dx + dy * dy) / 4.2f;
                            if (h > halo[qy * W + qx]) halo[qy * W + qx] = h;
                        }
                }
            for (int i = 0; i < Names.Length && i < Columns * Rows; i++)
            {
                int col = i % Columns, row = i / Columns;
                var c = ColourOf(i);
                for (int py = row * SlotH; py < (row + 1) * SlotH; py++)
                    for (int px = col * SlotW; px < (col + 1) * SlotW; px++)
                    {
                        int k = py * W + px;
                        if (lit[k])
                        {
                            a[k] = new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), 255);
                            e[k] = new Color32((byte)(Mathf.Lerp(c.r, 1, 0.35f) * 255), (byte)(Mathf.Lerp(c.g, 1, 0.35f) * 255), (byte)(Mathf.Lerp(c.b, 1, 0.35f) * 255), 255);
                            continue;
                        }
                        float h = halo[k];
                        if (h <= 0) continue;
                        h *= 0.45f;
                        e[k] = new Color32((byte)(c.r * h * 255), (byte)(c.g * h * 255), (byte)(c.b * h * 255), 255);
                        a[k] = new Color32((byte)Mathf.Lerp(board.r, c.r * 255, h * 0.5f), (byte)Mathf.Lerp(board.g, c.g * 255, h * 0.5f), (byte)Mathf.Lerp(board.b, c.b * 255, h * 0.5f), 255);
                    }
            }
            albedo = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "signs.albedo", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            albedo.SetPixels32(a);
            albedo.Apply(true, true);
            emission = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "signs.emission", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            emission.SetPixels32(e);
            emission.Apply(true, true);
        }

        static readonly Dictionary<char, string[]> Font = new Dictionary<char, string[]>
        {
            ['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
            ['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." },
            ['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
            ['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
            ['F'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." },
            ['G'] = new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####" },
            ['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['I'] = new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['J'] = new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." },
            ['K'] = new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" },
            ['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
            ['M'] = new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" },
            ['N'] = new[] { "#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#" },
            ['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
            ['Q'] = new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" },
            ['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
            ['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
            ['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
            ['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['V'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." },
            ['W'] = new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#." },
            ['X'] = new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" },
            ['Y'] = new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
            ['Z'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" },
            ['0'] = new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." },
            ['1'] = new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['2'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" },
            ['3'] = new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." },
            ['4'] = new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." },
            ['5'] = new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
            ['6'] = new[] { ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###." },
            ['7'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." },
            ['8'] = new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." },
            ['9'] = new[] { ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###." },
            ['&'] = new[] { ".##..", "#..#.", "#.#..", ".#...", "#.#.#", "#..#.", ".##.#" },
            ['-'] = new[] { ".....", ".....", ".....", "#####", ".....", ".....", "....." },
            ['.'] = new[] { ".....", ".....", ".....", ".....", ".....", ".##..", ".##.." },
            ['\''] = new[] { "..#..", "..#..", ".#...", ".....", ".....", ".....", "....." },
        };

        internal static string[] Glyph(char ch) => Font.TryGetValue(char.ToUpperInvariant(ch), out var g) ? g : null;
    }
}
