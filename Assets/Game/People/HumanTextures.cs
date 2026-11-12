using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Paints the per-look textures at runtime: the face (skin tone with baked shading and warmth,
    /// lips, brows, lash line, stubble, scalp under short hair; painted eyes at low detail), the
    /// body skin, clothes (patterns and prints at real-world scale over the shared metre-scaled
    /// atlas, multiplied by baked cloth folds), hair strands and eyes. Materials are reference
    /// counted and shared between characters that look the same (a crowd reuses a handful).
    /// Formulas match Tools/people/texture.py.
    /// </summary>
    public static class HumanTextures
    {
        public static readonly Color[] SkinTones =
        {
            new Color(0.97f, 0.82f, 0.72f), new Color(0.94f, 0.76f, 0.63f), new Color(0.89f, 0.69f, 0.55f), new Color(0.82f, 0.61f, 0.46f),
            new Color(0.74f, 0.53f, 0.38f), new Color(0.64f, 0.45f, 0.31f), new Color(0.55f, 0.37f, 0.25f), new Color(0.46f, 0.30f, 0.20f),
            new Color(0.37f, 0.24f, 0.16f), new Color(0.29f, 0.19f, 0.13f),
        };
        public static readonly Color[] EyeColours =
        {
            new Color(0.22f, 0.12f, 0.06f), new Color(0.35f, 0.20f, 0.09f), new Color(0.45f, 0.34f, 0.16f), new Color(0.30f, 0.42f, 0.24f),
            new Color(0.30f, 0.46f, 0.64f), new Color(0.46f, 0.51f, 0.56f),
        };

        public const float AtlasW = 3.2f, AtlasH = 1.6f;   // metres covered by the body/clothes atlas

        // ------------------------------------------------------------ shared, ref-counted materials

        sealed class Entry { public Material Mat; public Texture2D Tex; public int Refs; }
        static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();

        static Material Acquire(string key, System.Func<Texture2D> paint, float smooth, float metal = 0f)
        {
            if (cache.TryGetValue(key, out var e))
            {
                e.Refs++;
                return e.Mat;
            }
            var tex = paint != null ? paint() : null;
            var m = new Material(Mats.Lit("ppl.base", Color.white, 0.4f)) { name = key };
            m.SetColor("_BaseColor", Color.white);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            cache[key] = new Entry { Mat = m, Tex = tex, Refs = 1 };
            return m;
        }

        /// <summary>A plain coloured material (shoe parts, caps, glasses), shared.</summary>
        public static Material Plain(Color c, float smooth, float metal = 0f)
        {
            string key = "plain:" + Hex(c) + ":" + smooth.ToString("0.00") + ":" + metal.ToString("0.00");
            if (cache.TryGetValue(key, out var e)) { e.Refs++; return e.Mat; }
            var m = new Material(Mats.Lit("ppl.base", Color.white, 0.4f)) { name = key };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            cache[key] = new Entry { Mat = m, Refs = 1 };
            return m;
        }

        public static void Release(Material m)
        {
            if (m == null) return;
            if (!cache.TryGetValue(m.name, out var e) || e.Mat != m) return;
            if (--e.Refs > 0) return;
            cache.Remove(m.name);
            HumanLibrary.Kill(e.Mat);
            HumanLibrary.Kill(e.Tex);
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGBA(c);

        static Texture2D NewTex(int w, int h, bool repeat)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, false)
            {
                wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 2,
            };
            return t;
        }

        static Texture2D Finish(Texture2D t, Color32[] px)
        {
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        static Color Lerp(Color a, Color b, float t) => new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1f);
        static Color Mul(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, 1f);
        static Color Scale(Color a, float k) => new Color(a.r * k, a.g * k, a.b * k, 1f);
        static float Lum(Color c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;

        static Color32 To32(Color c) =>
            new Color32((byte)(Mathf.Clamp01(c.r) * 255f + 0.5f), (byte)(Mathf.Clamp01(c.g) * 255f + 0.5f), (byte)(Mathf.Clamp01(c.b) * 255f + 0.5f), 255);

        static float Hash(int x, int y, int s = 0)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFF) / 65535f;
            }
        }

        public static Color Skin(HumanLook l)
        {
            var c = SkinTones[Mathf.Clamp(l.SkinTone, 0, SkinTones.Length - 1)];
            return new Color(Mathf.Clamp01(c.r * l.SkinTint.r), Mathf.Clamp01(c.g * l.SkinTint.g), Mathf.Clamp01(c.b * l.SkinTint.b), 1f);
        }

        // ------------------------------------------------------------ face

        public static float ScalpPaint(HairStyle s)
        {
            switch (s)
            {
                case HairStyle.Bald: return 0f;
                case HairStyle.Buzz: return 0.75f;
                case HairStyle.Fade: return 0.55f;
                case HairStyle.CurlyTop: return 0.7f;
                case HairStyle.Crop: return 0.8f;
                case HairStyle.Cornrows: return 0.85f;
                case HairStyle.Afro: return 1f;
                default: return 0.9f;
            }
        }

        public static Material Face(HumanLook l, bool hi)
        {
            float stubble = l.Beard == BeardStyle.None ? (l.Frame == 0 && l.Age > 17 ? 0.08f : 0f)
                          : l.Beard == BeardStyle.Stubble ? 0.42f : l.Beard == BeardStyle.Moustache || l.Beard == BeardStyle.Goatee ? 0.18f : 0.5f;
            float scalp = l.Hat != HatKind.None && l.Hair == HairStyle.Bald ? 0f : ScalpPaint(l.Hair);
            var skin = Skin(l);
            var brow = Color.Lerp(l.HairColour, new Color(0.08f, 0.06f, 0.05f), l.Age > 45 ? 0.2f : 0.45f);
            string key = $"face:{l.Frame}:{(hi ? 1 : 0)}:{Hex(skin)}:{Hex(l.HairColour)}:{Hex(brow)}:{l.EyeColour}:{stubble:0.00}:{scalp:0.00}:{Hex(l.Lipstick)}:{l.Liner:0.0}:{Mathf.Round(l.Age / 10)}";
            return Acquire(key, () => PaintFace(l, hi, skin, brow, stubble, scalp), 0.32f);
        }

        static Texture2D PaintFace(HumanLook l, bool hi, Color skin, Color brow, float stubble, float scalp)
        {
            string f = "face_f" + l.Frame + "_";
            var A = HumanLibrary.Image(HumanLibrary.Heads, f + "A", out int W, out int H);
            var Bm = HumanLibrary.Image(HumanLibrary.Heads, f + "B", out _, out _);
            var C = HumanLibrary.Image(HumanLibrary.Heads, f + "C", out _, out _);
            var D = HumanLibrary.Image(HumanLibrary.Heads, f + "D", out _, out _);
            int step = hi ? 1 : 2;
            int w = W / step, h = H / step;
            var px = new Color32[w * h];
            float L = Lum(skin);
            var warmTint = new Color(1f, 0.82f, 0.78f);
            float warmK = 0.22f + 0.25f * L;
            var hair = l.HairColour;
            var lipBase = Lerp(new Color(0.84f, 0.70f, 0.76f), new Color(0.93f, 0.70f, 0.70f), L);
            var lip = new Color(skin.r * lipBase.r + 0.02f, skin.g * lipBase.g, skin.b * lipBase.b + 0.015f, 1f);
            if (l.Lipstick.a > 0) lip = Lerp(lip, l.Lipstick, 0.75f);
            var mouth = new Color(0.20f, 0.06f, 0.07f);
            var inner = Mul(skin, new Color(1f, 0.70f, 0.70f));
            var lash = new Color(0.05f, 0.035f, 0.03f);
            var sclera = new Color(0.90f, 0.89f, 0.86f);
            var iris = EyeColours[Mathf.Clamp(l.EyeColour, 0, EyeColours.Length - 1)];
            float age = Mathf.Clamp01((l.Age - 35f) / 40f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = (y * step) * W + x * step;
                    Color32 a = A[i], b = Bm[i], c = C[i], d = D[i];
                    float shade = a.r / 255f, warm = a.g / 255f, lips = a.b / 255f, brows = a.a / 255f;
                    float lsh = b.r / 255f, beard = b.g / 255f, sc = b.b / 255f, mth = b.a / 255f;
                    float scl = c.r / 255f, iri = c.g / 255f, pup = c.b / 255f, inn = c.a / 255f;
                    float lid = d.r / 255f, nos = d.g / 255f;
                    // Age: deeper creases (a stronger shade term) and a little less warmth.
                    float sh = 0.6f + 0.4f * Mathf.Lerp(shade, shade * shade, age * 0.6f);
                    var col = Scale(skin, sh);
                    col = Mul(col, Lerp(Color.white, warmTint, warm * warmK * (1f - 0.3f * age)));
                    col = Scale(col, 1f - 0.10f * lid);
                    col = Lerp(col, Scale(col, 0.35f), nos);
                    col = Lerp(col, Lerp(hair * 0.85f, col, 0.15f), beard * stubble);
                    col = Lerp(col, hair, sc * scalp);
                    // Brows: individual hairs (a little noise along the arch).
                    float bn = 0.75f + 0.25f * Hash(x, y / 2, 7);
                    col = Lerp(col, brow, brows * 0.92f * bn);
                    col = Lerp(col, lip, lips * 0.9f);
                    col = Lerp(col, mouth, mth);
                    col = Lerp(col, inner, inn);
                    col = Lerp(col, lash, Mathf.Clamp01(lsh * (1f + l.Liner)));
                    if (!hi)
                    {
                        col = Lerp(col, sclera, scl);
                        col = Lerp(col, iris, iri);
                        col = Lerp(col, new Color(0.03f, 0.03f, 0.03f), pup);
                    }
                    px[y * w + x] = To32(col);
                }
            }
            return Finish(NewTex(w, h, false), px);
        }

        // ------------------------------------------------------------ eyes

        public static Material Eye(int colour)
        {
            colour = Mathf.Clamp(colour, 0, EyeColours.Length - 1);
            return Acquire("eye:" + colour, () => PaintEye(EyeColours[colour]), 0.88f);
        }

        static Texture2D PaintEye(Color eye)
        {
            const int S = 64;
            var px = new Color32[S * S];
            var sclera = new Color(0.93f, 0.91f, 0.88f);
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S - 0.5f, v = (y + 0.5f) / S - 0.5f;
                    float ang = Mathf.Sqrt(u * u + v * v) * 2f * 60f;
                    float a = Mathf.Atan2(v, u);
                    var c = Lerp(sclera, new Color(0.86f, 0.74f, 0.72f), Mathf.Clamp01((ang - 35f) / 15f) * 0.6f);
                    // Round the side of the ball (only seen in the corners) it's in the lids' shadow.
                    c = Lerp(c, new Color(0.42f, 0.26f, 0.26f), Mathf.Clamp01((ang - 46f) / 12f));
                    float streak = 0.85f + 0.15f * Mathf.Sin(a * 23f) * Mathf.Sin(a * 7f + 1.3f);
                    var iris = Scale(eye, streak);
                    iris = Lerp(iris, new Color(eye.r * 1.35f + 0.04f, eye.g * 1.35f + 0.04f, eye.b * 1.35f + 0.04f), Mathf.Clamp01((16f - ang) / 5f) * 0.5f);
                    iris = Lerp(iris, Scale(eye, 0.35f), Mathf.Clamp01((ang - 23f) / 4.5f));
                    c = Lerp(c, iris, Mathf.Clamp01((27.5f - ang) / 1.2f));
                    c = Lerp(c, new Color(0.02f, 0.02f, 0.025f), Mathf.Clamp01((11f - ang) / 1f));
                    px[y * S + x] = To32(c);
                }
            }
            return Finish(NewTex(S, S, false), px);
        }

        // ------------------------------------------------------------ body skin

        public static Material BodySkin(HumanLook l)
        {
            var skin = Skin(l);
            string file = HumanLibrary.BodyFile(l.Build, l.Frame);
            return Acquire("skin:" + file + ":" + Hex(skin), () =>
            {
                var shade = HumanLibrary.Image(file, "skin_shade", out int W, out int H);
                var px = new Color32[W * H];
                float L = Lum(skin);
                var warmTint = new Color(1f, 0.82f, 0.78f);
                for (int i = 0; i < px.Length; i++)
                {
                    float ao = shade[i].r / 255f, warm = shade[i].g / 255f;
                    var c = Scale(skin, 0.62f + 0.38f * ao);
                    c = Mul(c, Lerp(Color.white, warmTint, warm * (0.25f + 0.3f * L)));
                    px[i] = To32(c);
                }
                return Finish(NewTex(W, H, false), px);
            }, 0.32f);
        }

        // ------------------------------------------------------------ clothes

        public static Material Cloth(int build, int frame, string kind, Color main, Color accent, ClothPattern pattern, int print, bool hi)
        {
            string file = HumanLibrary.BodyFile(build, frame);
            string key = $"cloth:{file}:{kind}:{Hex(main)}:{Hex(accent)}:{(int)pattern}:{print}:{(hi ? 1 : 0)}";
            float smooth = kind == "jacket" ? 0.38f : pattern == ClothPattern.Denim ? 0.12f : 0.18f;
            return Acquire(key, () => PaintCloth(file, kind, main, accent, pattern, print, hi), smooth);
        }

        static Texture2D PaintCloth(string file, string kind, Color main, Color accent, ClothPattern pattern, int print, bool hi)
        {
            var shade = HumanLibrary.Image(file, "cloth_" + kind + "_shade", out int SW, out int SH);
            int w = hi ? 512 : 256, h = hi ? 256 : 128;
            var px = new Color32[w * h];
            float mpp = AtlasW / w;                         // metres per pixel
            var dark = Scale(main, 0.55f);
            for (int y = 0; y < h; y++)
            {
                // Texture row y = 0 is the bottom (v = 0); the atlas measures metres from the top.
                float my = (h - 1 - y + 0.5f) * mpp;
                for (int x = 0; x < w; x++)
                {
                    float mx = (x + 0.5f) * mpp;
                    var c = Pattern(pattern, main, accent, mx, my, x, y);
                    c = Details(kind, c, main, accent, dark, print, mx, my);
                    // Baked folds and occlusion (bilinear from the smaller shade map).
                    float sx = (x + 0.5f) / w * SW - 0.5f, sy = (y + 0.5f) / h * SH - 0.5f;
                    int x0 = Mathf.Clamp((int)sx, 0, SW - 1), y0 = Mathf.Clamp((int)sy, 0, SH - 1);
                    int x1 = Mathf.Min(x0 + 1, SW - 1), y1 = Mathf.Min(y0 + 1, SH - 1);
                    float fx = Mathf.Clamp01(sx - x0), fy = Mathf.Clamp01(sy - y0);
                    float s0 = Mathf.Lerp(shade[y0 * SW + x0].r, shade[y0 * SW + x1].r, fx);
                    float s1 = Mathf.Lerp(shade[y1 * SW + x0].r, shade[y1 * SW + x1].r, fx);
                    float ao = Mathf.Lerp(s0, s1, fy) / 255f;
                    px[y * w + x] = To32(Scale(c, 0.5f + 0.5f * ao));
                }
            }
            return Finish(NewTex(w, h, false), px);
        }

        static float Frac(float v) => v - Mathf.Floor(v);

        static Color Pattern(ClothPattern p, Color a, Color b, float mx, float my, int x, int y)
        {
            float n = Hash(x, y, 3);
            switch (p)
            {
                case ClothPattern.Stripes:
                    return Frac(my / 0.055f) < 0.38f ? Lerp(b, a, 0.1f) : Scale(a, 0.97f + 0.03f * n);
                case ClothPattern.Plaid:
                {
                    var c = a;
                    if (Frac(mx / 0.085f) < 0.28f) c = Lerp(c, b, 0.5f);
                    if (Frac(my / 0.085f) < 0.28f) c = Lerp(c, b, 0.5f);
                    float fx = Frac(mx / 0.085f), fy = Frac(my / 0.085f);
                    if ((fx > 0.6f && fx < 0.64f) || (fy > 0.6f && fy < 0.64f)) c = Scale(c, 0.6f);
                    return Scale(c, 0.96f + 0.04f * n);
                }
                case ClothPattern.Denim:
                {
                    float twill = ((x + y) % 4 == 0) ? 1.08f : 0.96f;
                    float fade = 0.92f + 0.12f * Hash(x / 6, y / 3, 11);
                    return Scale(a, twill * fade * (0.95f + 0.05f * n));
                }
                case ClothPattern.Knit:
                    return Scale(a, 0.88f + 0.12f * Mathf.Abs(Mathf.Sin(mx * Mathf.PI / 0.006f)) + 0.03f * n);
                case ClothPattern.Dots:
                {
                    float fx = Frac(mx / 0.05f) - 0.5f, fy = Frac(my / 0.05f + (Mathf.Floor(mx / 0.05f) % 2) * 0.5f) - 0.5f;
                    return fx * fx + fy * fy < 0.06f ? b : Scale(a, 0.97f + 0.03f * n);
                }
                default:
                    return Scale(a, 0.97f + 0.03f * n);
            }
        }

        // Atlas positions (metres): torso front centre is at u = 0.55, chest height y 1.30 -> 0.50 down.
        const float FrontX = 0.55f;

        static Color Details(string kind, Color c, Color main, Color accent, Color dark, int print, float mx, float my)
        {
            bool torso = mx < 1.1f;
            float fx = mx - FrontX;                        // across the front, metres
            if (torso && print > 0 && (kind == "tee" || kind == "hoodie"))
            {
                float py = my - (kind == "hoodie" ? 0.52f : 0.50f);
                bool ink = false;
                switch (print)
                {
                    case 1:   // a ring with a dot
                    {
                        float r = Mathf.Sqrt(fx * fx + py * py);
                        ink = (r > 0.045f && r < 0.06f) || r < 0.018f;
                        break;
                    }
                    case 2:   // three bold bars, stepped
                        ink = Mathf.Abs(fx) < 0.075f && ((py > -0.04f && py < -0.022f) || (py > -0.01f && py < 0.008f && fx > -0.05f) || (py > 0.02f && py < 0.038f && fx > -0.025f));
                        break;
                    case 3:   // a five-pointed star
                    {
                        float a = Mathf.Atan2(py, fx), r = Mathf.Sqrt(fx * fx + py * py);
                        float edge = 0.032f + 0.03f * Mathf.Pow(Mathf.Abs(Mathf.Cos(2.5f * (a + Mathf.PI / 2f))), 3f);
                        ink = r < edge;
                        break;
                    }
                    case 4:   // waves
                        ink = Mathf.Abs(fx) < 0.08f && Mathf.Abs(py) < 0.05f && Frac((py + 0.012f * Mathf.Sin(fx * 90f)) / 0.025f) < 0.4f;
                        break;
                }
                if (ink) return accent;
            }
            if (kind == "shirt" && torso)
            {
                if (Mathf.Abs(fx) < 0.0035f) return Scale(c, 0.8f);                  // placket
                if (Mathf.Abs(fx) < 0.006f && Frac(my / 0.085f) < 0.08f && my > 0.25f) return Lerp(c, new Color(0.92f, 0.9f, 0.86f), 0.8f);
            }
            if (kind == "hoodie")
            {
                if (torso && my > 0.86f && my < 0.93f) return Scale(c, 0.85f);           // rib at the hem
                if (torso && Mathf.Abs(fx) < 0.09f && my > 0.73f && my < 0.86f && (Mathf.Abs(Mathf.Abs(fx) - 0.088f) < 0.004f || Mathf.Abs(my - 0.735f) < 0.004f)) return Scale(c, 0.75f);
                if (!torso && mx < 1.82f && my > 0.47f && my < 0.53f) return Scale(c, 0.85f);  // cuffs
            }
            if (kind == "jacket")
            {
                if (torso && Mathf.Abs(Mathf.Abs(fx) - 0.03f) < 0.004f && my > 0.38f) return Scale(c, 0.6f);   // zip tracks
                if (torso && my > 0.86f && my < 0.94f) return Scale(c, 0.85f);
            }
            if (kind == "trousers" || kind == "shorts")
            {
                if (torso && my > 0.80f && my < 0.84f) return Scale(c, 0.85f);           // waistband
                if (torso && Mathf.Abs(fx) < 0.003f && my > 0.84f) return Scale(c, 0.75f); // fly seam
                if (!torso && mx > 1.82f && mx < 3.02f)
                {
                    float lu = (mx - 1.82f) % 0.6f;                                        // round each leg
                    if (Mathf.Abs(lu - 0.15f) < 0.003f || Mathf.Abs(lu - 0.45f) < 0.003f) return Scale(c, 0.8f);  // side seams
                }
            }
            if (kind == "tee" || kind == "longsleeve" || kind == "tank")
            {
                if (torso && my > 0.27f && my < 0.30f && Mathf.Abs(fx) < 0.12f && kind != "tank") return Scale(c, 0.9f);  // neck rib
            }
            return c;
        }

        // ------------------------------------------------------------ hair and knit

        public static int HairTexKind(HairStyle s)
        {
            switch (s)
            {
                case HairStyle.Buzz: case HairStyle.Fade: case HairStyle.Afro: case HairStyle.CurlyTop: return 1;
                case HairStyle.Braids: case HairStyle.Locs: case HairStyle.Cornrows: return 2;
                default: return 0;
            }
        }

        public static Material Hair(Color colour, int kind)
        {
            return Acquire("hair:" + Hex(colour) + ":" + kind, () => PaintHair(colour, kind), kind == 0 ? 0.42f : 0.22f);
        }

        static Texture2D PaintHair(Color baseCol, int kind)
        {
            const int S = 64;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float v;
                    if (kind == 0)
                    {
                        int col = (x + Mathf.RoundToInt(2f * Mathf.Sin(y * 2f * Mathf.PI / S)) + S) % S;
                        v = 0.62f + 0.55f * (Hash(col, 0, 1) * 0.45f + Hash(col / 3, 0, 101) * 0.25f);
                    }
                    else if (kind == 1)
                    {
                        float fx = (x % 4) / 4f - 0.5f, fy = (y % 4) / 4f - 0.5f;
                        float r = Mathf.Sqrt(fx * fx + fy * fy);
                        v = 0.6f + 0.5f * Hash(x / 4, y / 4, 5) * (1f - Mathf.Clamp01(r * 1.6f)) + 0.15f * (1f - Mathf.Clamp01(r * 2f));
                    }
                    else
                    {
                        float t = ((x + Mathf.Abs((y % 16) - 8)) % 8) / 8f;
                        v = 0.65f + 0.45f * Mathf.Sin(t * Mathf.PI) + 0.1f * Hash(x, y, 9);
                    }
                    px[y * S + x] = To32(Scale(baseCol, v));
                }
            }
            return Finish(NewTex(S, S, true), px);
        }

        public static Material Knit(Color colour)
        {
            return Acquire("knit:" + Hex(colour), () =>
            {
                const int S = 32;
                var px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                        px[y * S + x] = To32(Scale(colour, 0.8f + 0.25f * Mathf.Abs(Mathf.Sin((x + 0.5f) * Mathf.PI / 4f)) + 0.05f * Hash(x, y, 4)));
                return Finish(NewTex(S, S, true), px);
            }, 0.1f);
        }
    }
}
