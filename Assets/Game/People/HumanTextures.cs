using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Paints the per-look textures at runtime and builds the people materials:
    ///   skin (NGSkin: albedo with an oil mask in alpha, crease/wrinkle normal map, tiled pores),
    ///   eyes (NGEye eyeball + wet cornea layer), hair (NGHair strands, shells, cards, lashes),
    ///   clothes and shoes (URP Lit with fold/seam normal maps, weave detail maps and a
    ///   smoothness map), plain parts and the contact shadow.
    /// Every material is a clone of a base material saved by NGBuild.MakeMaterials into
    /// Resources/Materials (so the shader variants ship); if a custom shader is missing it falls
    /// back to URP Lit. Materials are reference counted and shared between characters that look
    /// the same (a crowd reuses a handful). Colour-independent maps (normals, tiles) are shared
    /// for the whole session.
    /// </summary>
    public static class HumanTextures
    {
        public static readonly Color[] SkinTones =
        {
            new Color(0.96f, 0.83f, 0.76f), new Color(0.93f, 0.78f, 0.68f), new Color(0.88f, 0.71f, 0.6f), new Color(0.8f, 0.62f, 0.5f),
            new Color(0.74f, 0.53f, 0.38f), new Color(0.64f, 0.45f, 0.31f), new Color(0.55f, 0.37f, 0.25f), new Color(0.46f, 0.30f, 0.20f),
            new Color(0.37f, 0.24f, 0.16f), new Color(0.29f, 0.19f, 0.13f),
        };
        public static readonly Color[] EyeColours =
        {
            new Color(0.22f, 0.12f, 0.06f), new Color(0.35f, 0.20f, 0.09f), new Color(0.45f, 0.34f, 0.16f), new Color(0.30f, 0.42f, 0.24f),
            new Color(0.30f, 0.46f, 0.64f), new Color(0.46f, 0.51f, 0.56f),
        };

        public const float AtlasW = 3.2f, AtlasH = 1.6f;   // metres covered by the body/clothes atlas

        // ------------------------------------------------------------ base materials

        static Material baseSkin, baseHair, baseEye, baseCloth, baseLit, baseClear;
        static bool loaded;

        static Material LoadBase(string name, string shader, string fallback)
        {
            var m = Resources.Load<Material>("Materials/" + name);
            if (m != null && m.shader != null && m.shader.isSupported) return m;
            var sh = Shader.Find(shader);
            if (sh != null && sh.isSupported) return new Material(sh) { name = name };
            return null;
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            baseLit = Mats.Lit("ppl.base", Color.white, 0.4f);
            baseClear = Mats.Clear("ppl.clear", Color.black, 0f);
            baseCloth = LoadBase("NGLitCloth", "Universal Render Pipeline/Lit", null);
            if (baseCloth != null && Resources.Load<Material>("Materials/NGLitCloth") == null)
            {
                baseCloth.EnableKeyword("_NORMALMAP");
                baseCloth.EnableKeyword("_DETAIL_MULX2");
                baseCloth.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                baseCloth.SetFloat("_SmoothnessTextureChannel", 1f);
            }
            if (baseCloth == null) baseCloth = baseLit;
            baseSkin = LoadBase("NGSkin", "NeonGetaway/Skin", null);
            baseHair = LoadBase("NGHair", "NeonGetaway/Hair", null);
            baseEye = LoadBase("NGEye", "NeonGetaway/Eye", null);
        }

        /// <summary>True when the custom people shaders are available (else URP Lit stands in).</summary>
        public static bool CustomShaders { get { Load(); return baseSkin != null && baseHair != null && baseEye != null; } }

        // ------------------------------------------------------------ shared, ref-counted materials

        sealed class Entry { public Material Mat; public List<Texture2D> Tex = new List<Texture2D>(); public int Refs; }
        static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();

        static Material Acquire(string key, System.Func<Entry, Material> make)
        {
            Load();
            if (cache.TryGetValue(key, out var e)) { e.Refs++; return e.Mat; }
            e = new Entry { Refs = 1 };
            e.Mat = make(e);
            e.Mat.name = key;
            cache[key] = e;
            return e.Mat;
        }

        public static void Release(Material m)
        {
            if (m == null) return;
            if (!cache.TryGetValue(m.name, out var e) || e.Mat != m) return;
            if (--e.Refs > 0) return;
            cache.Remove(m.name);
            HumanLibrary.Kill(e.Mat);
            foreach (var t in e.Tex) HumanLibrary.Kill(t);
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGBA(c);

        static Color Lerp(Color a, Color b, float t) => new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1f);
        static Color Mul(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, 1f);
        public static Color Scale(Color a, float k) => new Color(a.r * k, a.g * k, a.b * k, 1f);
        static float Lum(Color c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
        static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
        static Color32 To32(Color c, float a = 1f) => new Color32(B(c.r), B(c.g), B(c.b), B(a));
        static float Hash(int x, int y, int s = 0) => HumanDetail.Hash(x, y, s);
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>A Lit (cloth base: normal + detail + smoothness-in-alpha) material.</summary>
        static Material ClothMat(Texture2D albedo, Texture2D normal, float normalScale, HumanDetail.Weave? weave, Vector2 tiling, float smooth)
        {
            // Keywords are never toggled here (only the base material's variant ships): no weave
            // means neutral detail maps, no normal map means the flat default.
            var m = new Material(baseCloth);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", albedo);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); }
            if (baseCloth == baseLit) m.EnableKeyword("_NORMALMAP");   // editor fallback only
            var wv = weave ?? HumanDetail.Weave.Jersey;
            m.SetTexture("_DetailNormalMap", weave.HasValue ? HumanDetail.WeaveNormal(wv) : HumanDetail.FlatNormal());
            m.SetTexture("_DetailAlbedoMap", weave.HasValue ? HumanDetail.WeaveAlbedo(wv) : HumanDetail.NeutralGrey());
            // Round 6: a little more weave relief (plain jersey read as painted on).
            m.SetFloat("_DetailNormalMapScale", wv == HumanDetail.Weave.Leather ? 0.6f : wv == HumanDetail.Weave.Knit ? 0.6f : wv == HumanDetail.Weave.Jersey ? 1.15f : 1.0f);
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.SetTextureScale("_DetailAlbedoMap", tiling);
            return m;
        }

        /// <summary>A plain coloured material (caps, glasses, metal), shared.</summary>
        public static Material Plain(Color c, float smooth, float metal = 0f)
        {
            string key = "plain:" + Hex(c) + ":" + smooth.ToString("0.00") + ":" + metal.ToString("0.00");
            return Acquire(key, e =>
            {
                var m = new Material(baseLit);
                m.SetColor("_BaseColor", c);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", metal);
                return m;
            });
        }

        public static Material Metal(bool gold) => Plain(gold ? new Color(0.95f, 0.72f, 0.36f) : new Color(0.86f, 0.86f, 0.88f), 0.82f, 1f);

        public static Color Skin(HumanLook l)
        {
            var c = SkinTones[Mathf.Clamp(l.SkinTone, 0, SkinTones.Length - 1)];
            return new Color(Mathf.Clamp01(c.r * l.SkinTint.r), Mathf.Clamp01(c.g * l.SkinTint.g), Mathf.Clamp01(c.b * l.SkinTint.b), 1f);
        }

        static Material SkinMat(Entry e, Texture2D albedo, Texture2D normal, Vector2 poreTiling, float poreStrength, float lum)
        {
            if (baseSkin == null)
            {
                // Fallback: URP Lit with the same maps (oil mask drives smoothness).
                return ClothMat(albedo, normal, 1f, null, Vector2.one, 0.55f);
            }
            var m = new Material(baseSkin);
            m.SetTexture("_BaseMap", albedo);
            if (normal != null) m.SetTexture("_BumpMap", normal);
            m.SetTexture("_DetailBump", HumanDetail.Pores());
            m.SetVector("_DetailTiling", new Vector4(poreTiling.x, poreTiling.y, 0, 0));
            m.SetFloat("_DetailStrength", poreStrength);
            // Deeper skin: a little more specular reads as healthy sheen; lighter skin scatters redder.
            m.SetFloat("_SpecWeight", Mathf.Lerp(0.95f, 0.75f, lum));
            m.SetFloat("_Smoothness", 0.5f);
            m.SetFloat("_Sheen", 0.3f);
            m.SetColor("_ScatterColor", Color.Lerp(new Color(0.75f, 0.3f, 0.2f), new Color(0.95f, 0.35f, 0.25f), lum));
            m.SetFloat("_Wrap", Mathf.Lerp(0.36f, 0.46f, lum));
            return m;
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

        /// <summary>Brow colour: a darker, natural version of the hair colour, greying later than the hair.</summary>
        public static Color BrowColour(HumanLook l)
        {
            float greyBrow = Mathf.Clamp01((l.Age - 50f) / 30f) * 0.6f;
            Color.RGBToHSV(l.HairColour, out _, out float sat, out float val);
            var natural = sat > 0.55f && val > 0.35f ? new Color(0.09f, 0.065f, 0.05f) : l.HairColour;
            return Color.Lerp(Color.Lerp(natural, new Color(0.08f, 0.06f, 0.05f), l.Age > 45 ? 0.2f : 0.45f), new Color(0.7f, 0.69f, 0.67f), greyBrow);
        }

        static int AgeBand(float age) => age < 32f ? 0 : age < 45f ? 1 : age < 60f ? 2 : 3;

        public static Material Face(HumanLook l, bool hi)
        {
            float stubble = l.Beard == BeardStyle.None ? (l.Frame == 0 && l.Age > 17 ? 0.1f : 0f)
                          : l.Beard == BeardStyle.Stubble ? 0.5f : l.Beard == BeardStyle.Moustache || l.Beard == BeardStyle.Goatee ? 0.22f : 0.55f;
            float scalp = l.Hat != HatKind.None && l.Hair == HairStyle.Bald ? 0f : ScalpPaint(l.Hair);
            var skin = Skin(l);
            var brow = BrowColour(l);
            string key = $"face:{l.Frame}:{(hi ? 1 : 0)}:{Hex(skin)}:{Hex(l.HairColour)}:{Hex(brow)}:{stubble:0.00}:{scalp:0.00}:{Hex(l.Lipstick)}:{l.Liner:0.0}:{AgeBand(l.Age)}:{l.Marks % 64}:{l.Freckles:0.0}";
            return Acquire(key, e =>
            {
                var tex = PaintFace(l, hi, skin, brow, stubble, scalp);
                e.Tex.Add(tex);
                var nrm = HumanDetail.FaceNormal(l.Frame, AgeBand(l.Age), hi);
                return SkinMat(e, tex, nrm, new Vector2(56f, 32f), hi ? 0.2f : 0.14f, Lum(skin));
            });
        }

        static Texture2D PaintFace(HumanLook l, bool hi, Color skin, Color brow, float stubble, float scalp)
        {
            var f = HumanDetail.Face(l.Frame);
            int R = hi ? 1024 : 256;
            float k = f.W / (float)R;
            float m = f.PxPerM;
            var px = new Color32[R * R];
            float L = Lum(skin);
            var warmTint = new Color(1f, 0.82f, 0.78f);
            float warmK = 0.22f + 0.25f * L;
            var hair = l.HairColour;
            var lipBase = Lerp(new Color(0.80f, 0.62f, 0.68f), new Color(0.93f, 0.68f, 0.68f), L);
            var lip = new Color(skin.r * lipBase.r + 0.02f, skin.g * lipBase.g, skin.b * lipBase.b + 0.015f, 1f);
            bool lipstick = l.Lipstick.a > 0;
            if (lipstick) lip = Lerp(lip, l.Lipstick, 0.75f);
            var mouth = new Color(0.20f, 0.06f, 0.07f);
            var inner = Mul(skin, new Color(1f, 0.70f, 0.70f));
            var lash = new Color(0.04f, 0.03f, 0.025f);
            var sclera = new Color(0.90f, 0.89f, 0.86f);
            var iris = EyeColours[Mathf.Clamp(l.EyeColour, 0, EyeColours.Length - 1)];
            float age = Mathf.Clamp01((l.Age - 35f) / 40f);
            int seed = l.Marks;
            // Per-person: blush strength, brow lift asymmetry, moles.
            float blushK = (0.10f + 0.12f * Hash(seed, 1, 1)) * (0.5f + L) * (l.Frame == 1 ? 1.25f : 0.8f);
            float browTilt = (Hash(seed, 2, 2) - 0.5f) * 0.004f * m;
            int moles = (int)(Hash(seed, 3, 3) * 3.2f);
            var molePos = new Vector2[moles]; var moleR = new float[moles];
            for (int i = 0; i < moles; i++)
            {
                molePos[i] = f.Nose + new Vector2((Hash(seed, 10 + i, 4) - 0.5f) * 0.11f * m, (Hash(seed, 20 + i, 5) - 0.45f) * 0.09f * m);
                moleR[i] = (0.0007f + 0.0009f * Hash(seed, 30 + i, 6)) * m;
            }
            Color.RGBToHSV(hair, out _, out float hsat, out float hval);
            var beardHair = hsat > 0.55f && hval > 0.35f ? new Color(0.09f, 0.065f, 0.05f) : hair;
            var stubbleTint = Lerp(Scale(beardHair, 0.9f), Mul(skin, new Color(0.62f, 0.64f, 0.7f)), 0.45f);
            float browTopY = Mathf.Max(f.Brow[0].y, f.Brow[1].y);
            for (int y = 0; y < R; y++)
            {
                for (int x = 0; x < R; x++)
                {
                    float fx = (x + 0.5f) * k - 0.5f, fy = (y + 0.5f) * k - 0.5f;
                    HumanDetail.FaceMap.Bilinear(f.A, f.W, f.H, fx, fy, out var a);
                    HumanDetail.FaceMap.Bilinear(f.Bm, f.W, f.H, fx, fy, out var b);
                    HumanDetail.FaceMap.Bilinear(f.C, f.W, f.H, fx, fy, out var c);
                    HumanDetail.FaceMap.Bilinear(f.D, f.W, f.H, fx, fy, out var d);
                    float shade = a.x, warm = a.y, lips = a.z, brows = a.w;
                    float lsh = b.x, beard = b.y, sc = b.z, mth = b.w;
                    float scl = c.x, iri = c.y, pup = c.z, inn = c.w;
                    float lid = d.x, nos = d.y;
                    float sh = 0.62f + 0.38f * Mathf.Lerp(shade, shade * shade, age * 0.6f);
                    var col = Scale(skin, sh);
                    col = Mul(col, Lerp(Color.white, warmTint, warm * warmK * (1f - 0.3f * age)));
                    // Mottling: low-frequency tone variation, a hint of redness.
                    float mot = HumanDetail.Noise(fx, fy, 14f, 41) - 0.5f;
                    float mot2 = HumanDetail.Noise(fx, fy, 4f, 42) - 0.5f;
                    col = Scale(col, 1f + mot * 0.06f + mot2 * 0.025f);
                    col = Mul(col, new Color(1f, 1f - Mathf.Max(0f, mot) * 0.05f, 1f - Mathf.Max(0f, mot) * 0.06f));
                    float oil = 0.28f;
                    for (int s = 0; s < 2; s++)
                    {
                        var e = f.Eye[s];
                        float side = s == 0 ? -1f : 1f;
                        // Cheek blush below and outside the eye.
                        float g = Gauss(fx - (e.x + side * 0.012f * m), fy - (e.y - 0.032f * m), 0.016f * m, 0.012f * m);
                        col = Mul(col, Lerp(Color.white, new Color(1f, 0.86f, 0.86f), g * blushK * 1.4f));
                        // Under-eye: thinner, darker, slightly violet skin.
                        float ue = Gauss(fx - e.x, fy - (e.y - 0.011f * m), 0.011f * m, 0.0045f * m);
                        col = Mul(col, Lerp(Color.white, new Color(0.9f, 0.86f, 0.92f), ue * (0.4f + 0.6f * age)));
                        oil += ue * 0.12f;
                        // Eye socket: the lid and the hollow under the brow sit deeper and darker.
                        float sock = Gauss(fx - (e.x + side * 0.002f * m), fy - (e.y + 0.003f * m), 0.017f * m, 0.011f * m);
                        col = Mul(col, Lerp(Color.white, new Color(0.88f, 0.84f, 0.84f), sock * (0.35f + 0.3f * age)));
                    }
                    // Nose tip and T-zone oiliness; redness on the nose tip.
                    float noseG = Gauss(fx - f.Nose.x, fy - (f.Nose.y + 0.012f * m), 0.009f * m, 0.02f * m);
                    col = Mul(col, Lerp(Color.white, new Color(1f, 0.9f, 0.88f), noseG * 0.6f * (0.4f + L)));
                    oil += noseG * 0.45f;
                    oil += Gauss(fx - f.W * 0.5f, fy - (browTopY + 0.03f * m), 0.022f * m, 0.02f * m) * 0.3f;
                    oil += Gauss(fx - f.Mouth.x, fy - (f.Mouth.y - 0.03f * m), 0.015f * m, 0.01f * m) * 0.15f;
                    col = Scale(col, 1f - 0.10f * lid);
                    col = Lerp(col, Scale(col, 0.35f), nos);
                    // Stubble: a shaved-shadow tint plus follicle dots.
                    if (beard * stubble > 0.001f)
                    {
                        // Stubble (round 5): short hairs as fine streaks growing down the face
                        // (staggered columns, each hair a short tapered stroke), over a shaved
                        // shadow - no follicle dots.
                        float w = beard * stubble;
                        float hairs = Streaks(fx, fy, k * R / 1024f, 1.15f, 3.2f, 77);
                        col = Lerp(col, stubbleTint, Mathf.Clamp01(w * 0.75f));
                        col = Lerp(col, Scale(beardHair, 0.8f), Mathf.Clamp01(w * (0.25f + 0.85f * hairs) - 0.1f));
                        oil -= w * 0.15f;
                    }
                    // Scalp under short hair: hair-coloured with fine strokes running back from
                    // the hairline, feathered at its edge (the close-up cards sit on top).
                    if (sc * scalp > 0.001f)
                    {
                        float hairs = Streaks(fx, fy, k * R / 1024f, 1.1f, 4.0f, 78);
                        float edge = Mathf.Clamp01(sc * scalp * (0.55f + 0.7f * hairs));
                        col = Lerp(col, Scale(hair, 0.75f + 0.4f * hairs), edge);
                        oil = Mathf.Lerp(oil, 0.12f, edge);
                    }
                    // Freckles and moles.
                    if (l.Freckles > 0f)
                    {
                        float fm = Gauss(fx - f.Nose.x, fy - (f.Nose.y + 0.018f * m), 0.035f * m, 0.02f * m);
                        int cx = Mathf.FloorToInt(fx / (0.0022f * m)), cy = Mathf.FloorToInt(fy / (0.0022f * m));
                        float hx = Hash(cx, cy, seed), hp = Hash(cx, cy, seed + 1);
                        if (hx < fm * l.Freckles * 0.6f)
                        {
                            float ox = (fx / (0.0022f * m) - cx) - (0.3f + 0.4f * hp), oy = (fy / (0.0022f * m) - cy) - 0.5f;
                            float dot = Smooth(0.35f, 0.15f, Mathf.Sqrt(ox * ox + oy * oy));
                            col = Lerp(col, Mul(col, new Color(0.82f, 0.68f, 0.55f)), dot * 0.7f);
                        }
                    }
                    for (int i = 0; i < moles; i++)
                    {
                        float dm = new Vector2(fx - molePos[i].x, fy - molePos[i].y).magnitude;
                        if (dm < moleR[i] * 1.5f) col = Lerp(col, Mul(skin, new Color(0.45f, 0.32f, 0.26f)), Smooth(moleR[i] * 1.4f, moleR[i] * 0.7f, dm) * (1f - lips) * (1f - scl));
                    }
                    // Age spots on older skin.
                    if (age > 0.5f)
                    {
                        float sp = HumanDetail.Noise(fx, fy, 3f, seed + 7);
                        col = Lerp(col, Mul(col, new Color(0.85f, 0.75f, 0.65f)), Smooth(0.78f, 0.86f, sp) * (age - 0.5f) * 1.2f);
                    }
                    // Brows: individual hairs following the brow's growth (up at the inner end,
                    // sweeping outwards and down at the tail), with a soft feathered edge.
                    // Widen the painted brow a little (a real brow is fuller than the mask line).
                    if (brows < 0.5f)
                    {
                        float o = 0.0016f * m;
                        HumanDetail.FaceMap.Bilinear(f.A, f.W, f.H, fx, fy - o, out var bu);
                        HumanDetail.FaceMap.Bilinear(f.A, f.W, f.H, fx, fy + o * 0.6f, out var bd);
                        brows = Mathf.Max(brows, Mathf.Max(bu.w, bd.w) * 0.75f);
                    }
                    if (brows > 0.02f)
                    {
                        int s = fx < f.W * 0.5f ? 0 : 1;
                        float side = s == 0 ? -1f : 1f;
                        var bi = f.BrowIn[s]; var bo = f.BrowOut[s];
                        float t = Mathf.Clamp01((fx - bi.x) / (bo.x - bi.x + (Mathf.Abs(bo.x - bi.x) < 1f ? side : 0f)));
                        float angDeg = Mathf.Lerp(70f, 12f, Smooth(0f, 0.6f, t)) * Mathf.Deg2Rad;
                        var dir = new Vector2(side * Mathf.Cos(angDeg), Mathf.Sin(angDeg));
                        var across = new Vector2(-dir.y, dir.x);
                        float py = fy - (s == 0 ? browTilt : -browTilt);
                        float u = (fx * across.x + py * across.y) / (0.0008f * m);
                        float along = (fx * dir.x + py * dir.y) / (0.006f * m);
                        int strand = Mathf.FloorToInt(u);
                        float fu = u - strand;
                        float seg = along + Hash(strand, 0, 61) * 7f;
                        // Fine hairs over a soft base (no on/off gating: that read as dots).
                        float hairLine = Smooth(0.5f, 0.1f, Mathf.Abs(fu - 0.5f)) * (0.35f + 0.65f * Hash(strand, Mathf.FloorToInt(seg), 62))
                                         * (0.7f + 0.3f * HumanDetail.Noise(fx, fy, 3f, 64));
                        float density = Smooth(0.03f, 0.6f, brows);
                        float wgt = Mathf.Clamp01(density * (0.35f + 0.5f * hairLine)) * (l.Frame == 1 ? 0.68f : 0.8f);
                        // Close-ups have card brows: the paint is only the soft skin-shadow under them.
                        if (hi) wgt *= 0.7f;
                        col = Lerp(col, brow * (0.85f + 0.3f * Hash(strand, 5, 63)), wgt);
                        oil = Mathf.Lerp(oil, 0.15f, wgt);
                    }
                    // Lips: colour, darker corners and vertical lines; glossy (more with lipstick).
                    if (lips > 0.001f)
                    {
                        float lines = 0.96f + 0.04f * Mathf.Abs(Mathf.Sin(fx / (0.0011f * m) * Mathf.PI + HumanDetail.Noise(fx, fy, 5f, 12) * 2f));
                        var lc = Scale(lip, lines);
                        float corner = Smooth(f.MouthW * 0.55f, f.MouthW * 1.05f, Mathf.Abs(fx - f.Mouth.x));
                        lc = Scale(lc, 1f - 0.18f * corner);
                        col = Lerp(col, lc, lips * 0.92f);
                        oil = Mathf.Lerp(oil, lipstick ? 0.95f : 0.72f - 0.25f * age, lips);
                    }
                    col = Lerp(col, mouth, mth);
                    // Teeth, gums and tongue (their own strip at the bottom of the map, masks C.a,
                    // D.a and D.b): ivory teeth with darker gaps, pink gums, a matte tongue.
                    float tongue = d.z, gums = d.w;
                    if (inn > 0.001f)
                    {
                        float gap = Mathf.Abs(Mathf.Sin(fx / (0.0042f * m) * Mathf.PI));
                        var teeth = Scale(Lerp(new Color(0.84f, 0.81f, 0.74f), new Color(0.93f, 0.9f, 0.84f), Hash(Mathf.FloorToInt(fx / (0.0042f * m)), 3, 9)), 0.8f + 0.2f * gap);
                        var gum = Mul(Lerp(skin, new Color(0.75f, 0.45f, 0.45f), 0.6f), new Color(1.1f, 0.7f, 0.7f));
                        col = Lerp(col, Lerp(teeth, gum, gums), inn);
                        oil = Mathf.Lerp(oil, 0.85f, inn);
                    }
                    if (tongue > 0.001f)
                    {
                        var tc = Mul(Lerp(skin, new Color(0.72f, 0.42f, 0.42f), 0.7f), new Color(1.05f, 0.72f, 0.72f));
                        col = Lerp(col, Scale(tc, 0.85f + 0.15f * HumanDetail.Noise(fx, fy, 2f, 13)), tongue);
                        oil = Mathf.Lerp(oil, 0.6f, tongue);
                    }
                    // Lower lash line lighter than the upper; a wet, pinkish tear line along the
                    // lower lid margin and the caruncle in the inner corner (round 5).
                    float lowerLid = 0f, caruncle = 0f;
                    for (int s2 = 0; s2 < 2; s2++)
                    {
                        var e2 = f.Eye[s2];
                        float inward = Mathf.Sign(f.Nose.x - e2.x);
                        caruncle = Mathf.Max(caruncle, Gauss(fx - (e2.x + inward * 0.0128f * m), fy - (e2.y - 0.0006f * m), 0.0016f * m, 0.0013f * m));
                        if (fy < e2.y && Mathf.Abs(fx - e2.x) < 0.016f * m) lowerLid = Mathf.Max(lowerLid, 1f - Mathf.Abs(fx - e2.x) / (0.016f * m));
                    }
                    float lashK = lsh * (1f + l.Liner) * (lowerLid > 0f ? 0.45f : 1f);
                    col = Lerp(col, lash, Mathf.Clamp01(lashK));
                    if (hi)
                    {
                        float tear = lsh * lowerLid;
                        col = Lerp(col, Mul(Lerp(skin, new Color(0.95f, 0.7f, 0.7f), 0.5f), new Color(1.12f, 1f, 1f)), Mathf.Clamp01(tear * 0.55f));
                        col = Lerp(col, Mul(Lerp(skin, new Color(0.9f, 0.55f, 0.55f), 0.55f), new Color(1.05f, 0.92f, 0.92f)), Mathf.Clamp01(caruncle * 0.8f) * (1f - scl));
                        oil = Mathf.Lerp(oil, 0.95f, Mathf.Clamp01(tear * 0.8f + caruncle * 0.9f));
                    }
                    if (!hi)
                    {
                        col = Lerp(col, sclera, scl);
                        col = Lerp(col, iris, iri);
                        col = Lerp(col, new Color(0.03f, 0.03f, 0.03f), pup);
                        oil = Mathf.Lerp(oil, 0.9f, scl);
                    }
                    px[y * R + x] = To32(col, Mathf.Clamp01(oil - 0.1f * age));
                }
            }
            return HumanDetail.Finish(HumanDetail.NewTex(R, R, false, false), px);
        }

        /// <summary>
        /// Fine hair streaks for painted short hair (stubble, scalp): staggered columns of short
        /// vertical strokes, each hair tapered at both ends with its own length and darkness.
        /// `pxScale` converts face-map pixels to 1024-texture pixels; w/h are a hair's width and
        /// length in those pixels. 0..1.
        /// </summary>
        static float Streaks(float fx, float fy, float pxScale, float w, float h, int seed)
        {
            float x = fx / Mathf.Max(pxScale, 1e-4f) / w, y = fy / Mathf.Max(pxScale, 1e-4f) / h;
            int cx = Mathf.FloorToInt(x);
            float off = Hash(cx, 0, seed);
            float yy = y + off * 3f + (HumanDetail.Noise(fx, fy, 23f, seed + 6) - 0.5f) * 1.5f;
            int cy = Mathf.FloorToInt(yy);
            float fxr = x - cx - (0.3f + 0.4f * Hash(cx, cy, seed + 1));
            float fyr = yy - cy;
            float len = 0.55f + 0.45f * Hash(cx, cy, seed + 2);
            float along = Mathf.Clamp01(fyr / len);
            float taper = fyr < len ? Mathf.Sin(along * Mathf.PI) : 0f;
            float lean = (Hash(cx, cy, seed + 3) - 0.5f) * 1.1f * fyr;
            float across = Mathf.Abs(fxr - lean);
            // not every cell grows a hair (an even grid of lines reads as fabric, not stubble)
            float present = Hash(cx, cy, seed + 5) < 0.62f ? 1f : 0f;
            return Smooth(0.42f, 0.12f, across) * taper * present * (0.45f + 0.55f * Hash(cx, cy, seed + 4));
        }

        static float Gauss(float dx, float dy, float sx, float sy) => Mathf.Exp(-(dx * dx) / (2f * sx * sx) - (dy * dy) / (2f * sy * sy));

        // ------------------------------------------------------------ eyes

        public static Material Eye(int colour)
        {
            colour = Mathf.Clamp(colour, 0, EyeColours.Length - 1);
            return Acquire("eye:" + colour, e =>
            {
                var tex = HumanDetail.Eye(EyeColours[colour], colour * 13 + 5);
                e.Tex.Add(tex);
                if (baseEye == null)
                {
                    var lm = new Material(baseLit);
                    lm.SetColor("_BaseColor", Color.white);
                    lm.SetTexture("_BaseMap", tex);
                    lm.SetFloat("_Smoothness", 0.9f);
                    return lm;
                }
                var m = new Material(baseEye);
                m.SetTexture("_BaseMap", tex);
                return m;
            });
        }

        /// <summary>The wet cornea layer (additive reflections only). Null when the eye shader is missing.</summary>
        public static Material Cornea()
        {
            Load();
            if (baseEye == null) return null;
            return Acquire("cornea", e =>
            {
                var m = new Material(baseEye);
                m.SetFloat("_Cornea", 1f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 5;
                return m;
            });
        }

        // ------------------------------------------------------------ body skin

        public static Material BodySkin(HumanLook l, bool hi)
        {
            var skin = Skin(l);
            string file = HumanLibrary.BodyFile(l.Build, l.Frame);
            return Acquire("skin:" + file + ":" + Hex(skin) + ":" + (hi ? 1 : 0), e =>
            {
                int W = hi ? 512 : 256, H = hi ? 256 : 128;
                var shade = HumanLibrary.Image(file, "skin_shade", out int SW, out int SH);
                var raster = HumanDetail.RasterOf(file, "body_hi", W, H);
                var skel = HumanLibrary.GetSkeleton(l.Build, l.Frame);
                var knuckles = new List<Vector3>();
                foreach (var nm in new[] { "index1", "middle1", "ring1", "pinky1", "index2", "middle2", "ring2", "pinky2", "thumb2" })
                    foreach (var s in new[] { "L", "R" }) { int bi = skel[nm + s]; if (bi >= 0) knuckles.Add(skel.Bind[bi]); }
                var px = new Color32[W * H];
                float L = Lum(skin);
                var warmTint = new Color(1f, 0.82f, 0.78f);
                var palmTint = Lerp(new Color(1.0f, 0.95f, 0.92f), new Color(1.55f, 1.45f, 1.4f), 1f - L);
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float su = (x + 0.5f) / W, sv = (y + 0.5f) / H;
                        float ao = HumanDetail.SampleR(shade, SW, SH, su, sv), warm = HumanDetail.SampleG(shade, SW, SH, su, sv);
                        var c = Scale(skin, 0.64f + 0.36f * ao);
                        c = Mul(c, Lerp(Color.white, warmTint, warm * (0.25f + 0.3f * L)));
                        float mot = HumanDetail.Noise(x, y, hi ? 9f : 5f, 43) - 0.5f;
                        c = Scale(c, 1f + mot * 0.06f);
                        float oil = 0.22f;
                        int i = y * W + x;
                        if (raster.In[i])
                        {
                            var p = raster.P[i]; var n = raster.N[i];
                            // Hands: lighter palms (most visible on deeper skin), darker knuckles, pink nails.
                            if (Mathf.Abs(p.x) > 0.36f && p.y < 1.0f)
                            {
                                float inward = Vector3.Dot(n, new Vector3(-Mathf.Sign(p.x), 0f, 0f));
                                float palm = Smooth(0.15f, 0.6f, inward);
                                c = Mul(c, Lerp(Color.white, palmTint, palm * 0.6f));
                                float kn = 0f;
                                foreach (var kp in knuckles) kn = Mathf.Max(kn, Smooth(0.012f, 0.004f, (p - kp).magnitude));
                                c = Scale(c, 1f - kn * (0.22f - 0.12f * L) * (1f - palm));
                                if (p.y < 0.86f) { float tip = Smooth(0.86f, 0.83f, p.y) * (1f - palm); c = Lerp(c, Mul(skin, new Color(1.15f, 0.95f, 0.95f)), tip * 0.35f); oil += tip * 0.3f; }
                            }
                            // Knees and elbows a touch darker and drier.
                        }
                        px[i] = To32(c, oil);
                    }
                var tex = HumanDetail.Finish(HumanDetail.NewTex(W, H, false, false), px);
                e.Tex.Add(tex);
                return SkinMat(e, tex, null, new Vector2(AtlasW / 0.02f, AtlasH / 0.02f), hi ? 0.3f : 0.2f, L);
            });
        }

        // ------------------------------------------------------------ clothes

        static HumanDetail.Weave WeaveFor(string kind, ClothPattern p, Color main)
        {
            if (p == ClothPattern.Denim) return HumanDetail.Weave.Denim;
            if (p == ClothPattern.Canvas || p == ClothPattern.HiVis) return HumanDetail.Weave.Canvas;
            if (p == ClothPattern.Swim) return HumanDetail.Weave.Jersey;
            if (kind == "puffer") return HumanDetail.Weave.Shirting;           // smooth nylon shell
            if (p == ClothPattern.Knit || kind == "knit") return HumanDetail.Weave.Knit;
            if (kind == "shirt" || p == ClothPattern.Plaid || p == ClothPattern.Stripes && kind != "tee") return HumanDetail.Weave.Shirting;
            if (kind == "jacket") return main.r > main.b * 1.4f && main.grayscale < 0.4f ? HumanDetail.Weave.Leather : HumanDetail.Weave.Canvas;
            if (kind == "trousers" || kind == "shorts" || kind == "skirt") return HumanDetail.Weave.Canvas;
            return HumanDetail.Weave.Jersey;
        }

        public static Material Cloth(int build, int frame, string kind, Color main, Color accent, ClothPattern pattern, int print, bool hi)
        {
            string file = HumanLibrary.BodyFile(build, frame);
            string key = $"cloth:{file}:{kind}:{Hex(main)}:{Hex(accent)}:{(int)pattern}:{print}:{(hi ? 1 : 0)}";
            return Acquire(key, e =>
            {
                var weave = WeaveFor(kind, pattern, main);
                float smooth = weave == HumanDetail.Weave.Leather ? 0.42f : weave == HumanDetail.Weave.Denim ? 0.28f : weave == HumanDetail.Weave.Shirting ? 0.34f : 0.24f;
                if (pattern == ClothPattern.Swim) smooth = 0.5f;                  // lycra sheen
                if (kind == "puffer") smooth = 0.55f;
                var skel = HumanLibrary.GetSkeleton(build, frame);
                var tex = PaintCloth(file, kind, main, accent, pattern, print, hi, weave, skel);
                e.Tex.Add(tex);
                var nrm = HumanDetail.ClothNormal(file, kind, skel, hi);
                float tile = HumanDetail.TileMetres(weave);
                return ClothMat(tex, nrm, 1f, weave, new Vector2(AtlasW / tile, AtlasH / tile), smooth);
            });
        }

        /// <summary>
        /// Round 5: where a pattern texel sits on the garment, in metres, from its real bind-pose
        /// position (not the atlas): round and up the torso, round and along each arm and leg.
        /// Stripes stay level and checks stay square over the chest, back and limbs instead of
        /// bending with the atlas islands.
        /// </summary>
        static Vector2 PatternCoord(Vector3 p, float mx, HumanLibrary.Skeleton skel)
        {
            bool torso = mx < 1.1f, arm = !torso && mx < 1.82f;
            if (torso) return new Vector2(Mathf.Atan2(p.x, p.z + 0.01f) * 0.16f + 2f, 1.8f - p.y);
            float side = p.x < 0f ? -1f : 1f;
            string s = side < 0f ? "L" : "R";
            Vector3 j0 = skel.Bind[skel[arm ? "upperArm" + s : "thigh" + s]], j1 = skel.Bind[skel[arm ? "hand" + s : "foot" + s]];
            var ax = (j1 - j0).normalized;
            var d = p - j0;
            float along = Vector3.Dot(d, ax);
            var rad = d - ax * along;
            var ref1 = Vector3.Cross(ax, Vector3.forward).normalized;
            var ref2 = Vector3.Cross(ax, ref1);
            float ang = Mathf.Atan2(Vector3.Dot(rad, ref2), Vector3.Dot(rad, ref1) * side);
            return new Vector2(ang * (arm ? 0.045f : 0.065f) + (arm ? 4f : 6f), along + (arm ? 0.3f : 0.9f));
        }

        static Texture2D PaintCloth(string file, string kind, Color main, Color accent, ClothPattern pattern, int print, bool hi, HumanDetail.Weave weave, HumanLibrary.Skeleton skel)
        {
            var shade = HumanLibrary.Image(file, "cloth_" + kind + "_shade", out int SW, out int SH);
            int w = hi ? 512 : 256, h = hi ? 256 : 128;
            var raster = HumanDetail.RasterOf(file, "cloth_" + kind + "_hi", w, h);
            var stitch = HumanDetail.ClothStitch(file, kind, w, h);
            var px = new Color32[w * h];
            float mpp = AtlasW / w;                         // metres per pixel
            var dark = Scale(main, 0.55f);
            bool leather = weave == HumanDetail.Weave.Leather;
            for (int y = 0; y < h; y++)
            {
                float my = (h - 1 - y + 0.5f) * mpp;
                for (int x = 0; x < w; x++)
                {
                    float mx = (x + 0.5f) * mpp;
                    int ri = y * w + x;
                    bool inside = raster.In[ri];
                    var pc = inside ? PatternCoord(raster.P[ri], mx, skel) : new Vector2(mx, my);
                    var c = Pattern(pattern, main, accent, pc.x, pc.y, x, y);
                    if (inside) c = Garment3D(kind, pattern, c, main, accent, raster.P[ri], mx);
                    c = Details(kind, c, main, accent, dark, print, mx, my);
                    float sx = (x + 0.5f) / w * SW - 0.5f, sy = (y + 0.5f) / h * SH - 0.5f;
                    int x0 = Mathf.Clamp((int)sx, 0, SW - 1), y0 = Mathf.Clamp((int)sy, 0, SH - 1);
                    int x1 = Mathf.Min(x0 + 1, SW - 1), y1 = Mathf.Min(y0 + 1, SH - 1);
                    float fx = Mathf.Clamp01(sx - x0), fy = Mathf.Clamp01(sy - y0);
                    float s0 = Mathf.Lerp(shade[y0 * SW + x0].r, shade[y0 * SW + x1].r, fx);
                    float s1 = Mathf.Lerp(shade[y1 * SW + x0].r, shade[y1 * SW + x1].r, fx);
                    float ao = Mathf.Lerp(s0, s1, fy) / 255f;
                    // Wear: lighter, rougher on raised folds (denim fades, leather scuffs).
                    float wear = HumanDetail.Noise(x, y, 7f, 51);
                    float sm = 1f;
                    if (pattern == ClothPattern.Denim) { c = Lerp(c, Scale(c, 1.35f), Smooth(0.55f, 0.95f, ao) * 0.35f * wear); }
                    if (leather) { sm = 0.55f + 0.45f * (1f - wear) * ao; c = Lerp(c, Scale(c, 1.25f), Smooth(0.7f, 0.95f, wear) * 0.2f); }
                    else sm = 0.7f + 0.3f * wear;
                    // Stitching along hems and seams (thread a little lighter or darker than the cloth).
                    float st = stitch[y * w + x] * 0.55f;                            // a thread line (dashes would be sub-texel)
                    var thread = pattern == ClothPattern.Denim ? new Color(0.78f, 0.6f, 0.3f) : Scale(main, main.grayscale > 0.5f ? 0.8f : 1.3f);
                    c = Lerp(c, thread, st * 0.75f);
                    px[y * w + x] = To32(Scale(c, 0.52f + 0.48f * ao), sm);
                }
            }
            return HumanDetail.Finish(HumanDetail.NewTex(w, h, false, false), px);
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
                    float fade = 0.92f + 0.12f * Hash(x / 6, y / 3, 11);
                    return Scale(a, fade * (0.96f + 0.04f * n));
                }
                case ClothPattern.Knit:
                    return Scale(a, 0.94f + 0.06f * n);
                case ClothPattern.Canvas:
                    return Scale(a, 0.93f + 0.05f * n + 0.05f * Hash(x / 5, y / 5, 12));
                case ClothPattern.Swim:
                    return Scale(a, 0.98f + 0.02f * n);
                case ClothPattern.HiVis:
                    return Scale(a, 0.97f + 0.03f * n);
                case ClothPattern.Dots:
                {
                    float fx = Frac(mx / 0.05f) - 0.5f, fy = Frac(my / 0.05f + (Mathf.Floor(mx / 0.05f) % 2) * 0.5f) - 0.5f;
                    return fx * fx + fy * fy < 0.06f ? b : Scale(a, 0.97f + 0.03f * n);
                }
                default:
                    return Scale(a, 0.97f + 0.03f * n);
            }
        }

        /// <summary>Round 5 details placed by the garment's real (bind-pose) position: swim
        /// colour-blocking, hi-vis reflective bands, puffer baffles, work-trouser knee panels.</summary>
        static Color Garment3D(string kind, ClothPattern pattern, Color c, Color main, Color accent, Vector3 p, float mx)
        {
            bool torso = mx < 1.1f;
            if (pattern == ClothPattern.Swim && torso)
            {
                // side panels and a chest band in the accent colour (a rash guard)
                if (Mathf.Abs(p.x) > 0.115f) c = Lerp(c, accent, 0.85f);
                if (p.y > 1.30f && p.y < 1.34f) c = Lerp(c, accent, 0.85f);
            }
            if (pattern == ClothPattern.HiVis)
            {
                // two retro-reflective silver bands round the body and over the shoulders
                bool band = (torso && ((p.y > 1.12f && p.y < 1.165f) || (p.y > 1.24f && p.y < 1.285f)))
                            || (torso && p.y > 1.30f && Mathf.Abs(Mathf.Abs(p.x) - 0.085f) < 0.022f);
                if (band) c = new Color(0.72f, 0.73f, 0.75f);
            }
            if (kind == "puffer")
            {
                // stitched baffles every 7 cm (the normal map puffs them up)
                float f = Frac((torso ? p.y : p.y + p.x * 0.3f) / 0.07f);
                c = Scale(c, 0.8f + 0.2f * Mathf.Sin(f * Mathf.PI));
            }
            if (pattern == ClothPattern.Canvas && kind == "trousers" && !torso && p.z > 0.02f && p.y > 0.42f && p.y < 0.6f)
                c = Scale(c, Mathf.Abs(p.y - 0.42f) < 0.004f || Mathf.Abs(p.y - 0.6f) < 0.004f ? 0.7f : 0.86f);
            return c;
        }

        const float FrontX = 0.55f;

        static Color Details(string kind, Color c, Color main, Color accent, Color dark, int print, float mx, float my)
        {
            bool torso = mx < 1.1f;
            float fx = mx - FrontX;
            if (torso && print > 0 && (kind == "tee" || kind == "hoodie"))
            {
                float py = my - (kind == "hoodie" ? 0.52f : 0.50f);
                bool ink = false;
                switch (print)
                {
                    case 1: { float r = Mathf.Sqrt(fx * fx + py * py); ink = (r > 0.045f && r < 0.06f) || r < 0.018f; break; }
                    case 2: ink = Mathf.Abs(fx) < 0.075f && ((py > -0.04f && py < -0.022f) || (py > -0.01f && py < 0.008f && fx > -0.05f) || (py > 0.02f && py < 0.038f && fx > -0.025f)); break;
                    case 3:
                    {
                        float a = Mathf.Atan2(py, fx), r = Mathf.Sqrt(fx * fx + py * py);
                        float edge = 0.032f + 0.03f * Mathf.Pow(Mathf.Abs(Mathf.Cos(2.5f * (a + Mathf.PI / 2f))), 3f);
                        ink = r < edge;
                        break;
                    }
                    case 4: ink = Mathf.Abs(fx) < 0.08f && Mathf.Abs(py) < 0.05f && Frac((py + 0.012f * Mathf.Sin(fx * 90f)) / 0.025f) < 0.4f; break;
                }
                // Screen print: slightly cracked ink.
                if (ink) return Lerp(accent, c, Hash(Mathf.FloorToInt(mx * 900f), Mathf.FloorToInt(my * 900f), 8) > 0.93f ? 0.6f : 0f);
            }
            if (kind == "shirt" && torso)
            {
                if (Mathf.Abs(fx) < 0.0035f) return Scale(c, 0.8f);
                if (Mathf.Abs(fx) < 0.006f && Frac(my / 0.085f) < 0.08f && my > 0.25f) return Lerp(c, new Color(0.92f, 0.9f, 0.86f), 0.8f);
            }
            if (kind == "hoodie")
            {
                // (atlas my = 1.8 m - height on the torso; see Tools/people/body.py)
                if (torso && my > 0.82f && my < 0.89f) return Scale(c, 0.85f);
                if (torso && Mathf.Abs(fx) < 0.09f && my > 0.70f && my < 0.82f && (Mathf.Abs(Mathf.Abs(fx) - 0.088f) < 0.004f || Mathf.Abs(my - 0.705f) < 0.004f)) return Scale(c, 0.75f);
                if (!torso && mx < 1.82f && my > 0.47f && my < 0.53f) return Scale(c, 0.85f);
            }
            if (kind == "jacket")
            {
                if (torso && Mathf.Abs(Mathf.Abs(fx) - 0.03f) < 0.004f && my > 0.38f) return Scale(c, 0.6f);
                if (torso && Mathf.Abs(fx) < 0.0015f && my > 0.38f) return new Color(0.6f, 0.6f, 0.62f);
                if (torso && my > 0.83f && my < 0.89f) return Scale(c, 0.85f);
            }
            if (kind == "trousers" || kind == "shorts")
            {
                if (torso && my > 0.75f && my < 0.79f) return Scale(c, 0.85f);
                if (torso && Mathf.Abs(fx) < 0.003f && my > 0.79f && my < 0.91f) return Scale(c, 0.75f);
                if (!torso && mx > 1.82f && mx < 3.02f)
                {
                    float lu = (mx - 1.82f) % 0.6f;
                    if (Mathf.Abs(lu - 0.15f) < 0.003f || Mathf.Abs(lu - 0.45f) < 0.003f) return Scale(c, 0.8f);
                }
            }
            if (kind == "tee" || kind == "longsleeve" || kind == "tank")
            {
                // (collars and hems get their rib/stitch from the normal map's island edges)
            }
            return c;
        }

        // ------------------------------------------------------------ shoes

        public static Material Shoe(ShoeKind kind, Color upper, Color sole, Color accent, int variant)
        {
            string key = $"shoe:{kind}:{Hex(upper)}:{Hex(sole)}:{Hex(accent)}:{variant % 3}";
            return Acquire(key, e =>
            {
                HumanDetail.Shoe(kind, upper, sole, accent, variant, out var alb, out var nrm);
                e.Tex.Add(alb); e.Tex.Add(nrm);
                return ClothMat(alb, nrm, 1f, null, Vector2.one, 1f);
            });
        }

        // ------------------------------------------------------------ hair

        public static int HairTexKind(HairStyle s)
        {
            switch (s)
            {
                case HairStyle.Buzz: case HairStyle.Fade: case HairStyle.Afro: case HairStyle.CurlyTop: return 1;
                case HairStyle.Braids: case HairStyle.Locs: case HairStyle.Cornrows: return 2;
                default: return 0;
            }
        }

        /// <summary>
        /// Hair: `cards` for strand cards (alpha-tested wisps), else the opaque shell. `radial`
        /// flows away from the crown (scalp hair, head-joint space), else down the surface
        /// (beards). Root/tip tones come from the colour; greyer hair is less glossy.
        /// </summary>
        /// <summary>Diagnostics: draw strand cards with the stock lit shader (alpha clip).</summary>
        public static bool DebugCardsLit;

        public static Material Hair(Color colour, int kind, bool cards = false, bool radial = true) => Hair(colour, kind, cards, radial, false);

        /// <summary>`under`: a shell drawn under close-up cards - a duller, self-shadowed under-layer
        /// (its own highlight would show through the strands as a shiny band).</summary>
        public static Material Hair(Color colour, int kind, bool cards, bool radial, bool under) => Hair(colour, kind, cards, radial, under, false);

        /// <summary>Round 7: `meshStrands` - the shell carries its strand directions in its tangents (skinned, swinging
        /// hair: HumanMeshes.SkinnedHair). Its object space is not the head's, so the crown-relative direction the shader
        /// works out for rigid hair went degenerate on top of the head there and lit a pale patch on the crown.</summary>
        public static Material Hair(Color colour, int kind, bool cards, bool radial, bool under, bool meshStrands)
        {
            var crown = HumanMeshes.Crown;
            string key = $"hair:{Hex(colour)}:{kind}:{(cards ? 1 : 0)}:{(radial ? 1 : 0)}{(DebugCardsLit && cards ? ":lit" : "")}{(under ? ":u" : "")}{(meshStrands ? ":t" : "")}";
            return Acquire(key, e =>
            {
                var tex = HumanDetail.Strands(kind, cards);
                if (baseHair == null || (cards && DebugCardsLit))
                {
                    var lm = new Material(baseLit);
                    lm.SetColor("_BaseColor", colour);
                    lm.SetTexture("_BaseMap", tex);
                    lm.SetFloat("_Smoothness", 0.35f);
                    if (cards) { lm.SetFloat("_AlphaClip", 1f); lm.SetFloat("_Cutoff", 0.4f); lm.EnableKeyword("_ALPHATEST_ON"); lm.SetFloat("_Cull", 0f); lm.SetInt("_Cull", 0); }
                    return lm;
                }
                var m = new Material(baseHair);
                m.SetTexture("_BaseMap", tex);
                float grey = Mathf.Clamp01((colour.grayscale - 0.4f) / 0.4f) * (1f - Mathf.Abs(colour.r - colour.b) * 3f);
                float L = colour.grayscale;
                m.SetColor("_BaseColor", colour);
                m.SetColor("_RootColor", Scale(colour, kind == 1 ? 0.7f : 0.62f));
                m.SetColor("_TipColor", Lerp(Scale(colour, 1.18f), new Color(colour.r * 1.3f + 0.03f, colour.g * 1.25f + 0.02f, colour.b * 1.15f + 0.01f), 0.4f));
                m.SetFloat("_Cutoff", cards ? (kind >= 3 ? 0.3f : 0.32f) : kind == 3 ? 0.42f : 0.05f);
                m.SetVector("_Crown", new Vector4(crown.x, crown.y, crown.z, meshStrands ? 2f : radial ? 1f : 0f));
                // Dark hair shows a whiter primary highlight; coily hair a broader, softer one;
                // facial hair (beard, brows) is coarse and matte.
                bool facial = kind >= 3;
                m.SetFloat("_Spec1", (kind == 1 ? 0.12f : facial ? 0.08f : 0.22f) * Mathf.Lerp(1.2f, 0.7f, L) * (1f - 0.4f * grey));
                m.SetFloat("_Spec2", kind == 1 ? 0.2f : kind == 4 ? 0.02f : facial ? 0.12f : 0.4f);
                m.SetFloat("_Exp1", kind == 1 ? 40f : facial ? 50f : 110f);
                m.SetFloat("_Exp2", kind == 1 ? 12f : facial ? 14f : 26f);
                m.SetFloat("_Occlusion", cards ? (facial ? 0.3f : 0.5f) : 0.2f);
                if (under) { m.SetFloat("_Spec1", m.GetFloat("_Spec1") * 0.35f); m.SetFloat("_Spec2", m.GetFloat("_Spec2") * 0.35f); m.SetFloat("_Occlusion", 0.45f); m.SetFloat("_Solid", 1f); }
                m.SetFloat("_EdgeFade", cards ? 0f : 1f);
                return m;
            });
        }

        public static Material Lashes(Color colour)
        {
            return Acquire("lashes:" + Hex(colour), e =>
            {
                var tex = HumanDetail.LashTex();
                if (baseHair == null)
                {
                    var lm = new Material(baseLit);
                    lm.SetColor("_BaseColor", colour);
                    lm.SetTexture("_BaseMap", tex);
                    lm.SetFloat("_AlphaClip", 1f); lm.SetFloat("_Cutoff", 0.5f); lm.EnableKeyword("_ALPHATEST_ON");
                    return lm;
                }
                var m = new Material(baseHair);
                m.SetTexture("_BaseMap", tex);
                m.SetColor("_RootColor", colour);
                m.SetColor("_TipColor", Scale(colour, 1.3f));
                m.SetFloat("_Cutoff", 0.45f);
                m.SetVector("_Crown", new Vector4(0, 0, 0, 0));
                m.SetFloat("_Spec1", 0.05f);
                m.SetFloat("_Spec2", 0.05f);
                m.SetFloat("_Occlusion", 0f);
                return m;
            });
        }

        public static Material Knit(Color colour)
        {
            return Acquire("knit:" + Hex(colour), e =>
            {
                const int S = 64;
                var px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                        px[y * S + x] = To32(Scale(colour, 0.82f + 0.2f * Mathf.Abs(Mathf.Sin((x + 0.5f) * Mathf.PI / 4f)) + 0.05f * Hash(x, y, 4)), 0.6f);
                var tex = HumanDetail.Finish(HumanDetail.NewTex(S, S, true, false), px);
                e.Tex.Add(tex);
                return ClothMat(tex, null, 1f, HumanDetail.Weave.Knit, new Vector2(4f, 4f), 0.15f);
            });
        }

        /// <summary>Woven straw for sun hats (round 5): a basket weave in the hat colour.</summary>
        public static Material Straw(Color colour)
        {
            return Acquire("straw:" + Hex(colour), e =>
            {
                const int S = 64;
                var px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        bool over = ((x / 4) + (y / 4)) % 2 == 0;
                        float along = over ? Mathf.Sin(((x % 4) + 0.5f) * Mathf.PI / 4f) : Mathf.Sin(((y % 4) + 0.5f) * Mathf.PI / 4f);
                        px[y * S + x] = To32(Scale(colour, 0.78f + 0.25f * along + 0.06f * Hash(x, y, 5)), 0.25f);
                    }
                var tex = HumanDetail.Finish(HumanDetail.NewTex(S, S, true, false), px);
                e.Tex.Add(tex);
                return ClothMat(tex, null, 1f, HumanDetail.Weave.Canvas, new Vector2(6f, 6f), 0.2f);
            });
        }

        public static Material Bag(Color colour, bool leather)
        {
            return Acquire("bag:" + Hex(colour) + (leather ? ":l" : ":c"), e =>
            {
                const int S = 32;
                var px = new Color32[S * S];
                for (int i = 0; i < px.Length; i++) px[i] = To32(colour, leather ? 0.8f : 0.6f);
                var tex = HumanDetail.Finish(HumanDetail.NewTex(S, S, true, false), px);
                e.Tex.Add(tex);
                return ClothMat(tex, null, 1f, leather ? HumanDetail.Weave.Leather : HumanDetail.Weave.Canvas, new Vector2(leather ? 6f : 25f, leather ? 6f : 25f), leather ? 0.55f : 0.22f);
            });
        }

        // ------------------------------------------------------------ contact shadow

        public static Material Blob()
        {
            return Acquire("blob", e =>
            {
                var m = new Material(baseClear);
                m.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0.55f));
                m.SetTexture("_BaseMap", HumanDetail.BlobTex());
                m.SetFloat("_Smoothness", 0f);
                return m;
            });
        }
    }
}
