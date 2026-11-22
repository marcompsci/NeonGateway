using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Procedural detail maps painted at runtime (no texture assets): skin pores, face creases and
    /// age lines, cloth weave tiles, garment fold/seam normal maps (rasterised from the real garment
    /// mesh in UV space, so folds sit at the actual elbows, knees and waist), shoe atlases (leather,
    /// suede, canvas, laces, stitching, tread), hair strand textures, eyes and the contact shadow.
    /// Normal maps are stored as R=x, G=y, B=z, A=1 in linear space, which URP unpacks correctly
    /// on every platform path (RGB on mobile, AG*R on desktop).
    /// </summary>
    public static class HumanDetail
    {
        // ------------------------------------------------------------ basics

        public static Texture2D NewTex(int w, int h, bool repeat, bool linear, bool mips = true)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, mips, linear)
            {
                wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 2,
            };
        }

        public static Texture2D Finish(Texture2D t, Color32[] px)
        {
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        public static float Hash(int x, int y, int s = 0)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFF) / 65535f;
            }
        }

        /// <summary>Smooth value noise, period `cell` pixels (wraps every `wrap` cells if > 0).</summary>
        public static float Noise(float x, float y, float cell, int seed, int wrap = 0)
        {
            float fx = x / cell, fy = y / cell;
            int ix = Mathf.FloorToInt(fx), iy = Mathf.FloorToInt(fy);
            float tx = fx - ix, ty = fy - iy;
            tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
            int x0 = ix, x1 = ix + 1, y0 = iy, y1 = iy + 1;
            if (wrap > 0) { x0 = ((x0 % wrap) + wrap) % wrap; x1 = ((x1 % wrap) + wrap) % wrap; y0 = ((y0 % wrap) + wrap) % wrap; y1 = ((y1 % wrap) + wrap) % wrap; }
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        /// <summary>Normal map from a height field (wraps if `repeat`).</summary>
        public static Color32[] NormalsFromHeight(float[] h, int w, int hh, float strength, bool repeat)
        {
            var px = new Color32[w * hh];
            for (int y = 0; y < hh; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int xl = repeat ? (x - 1 + w) % w : Mathf.Max(0, x - 1), xr = repeat ? (x + 1) % w : Mathf.Min(w - 1, x + 1);
                    int yd = repeat ? (y - 1 + hh) % hh : Mathf.Max(0, y - 1), yu = repeat ? (y + 1) % hh : Mathf.Min(hh - 1, y + 1);
                    float dx = (h[y * w + xr] - h[y * w + xl]) * strength;
                    float dy = (h[yu * w + x] - h[yd * w + x]) * strength;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * w + x] = new Color32((byte)(n.x * 127.5f + 127.5f), (byte)(n.y * 127.5f + 127.5f), (byte)(n.z * 127.5f + 127.5f), 255);
                }
            }
            return px;
        }

        static Texture2D NormalTex(float[] h, int w, int hh, float strength, bool repeat)
            => Finish(NewTex(w, hh, repeat, true), NormalsFromHeight(h, w, hh, strength, repeat));

        static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Gauss(float dx, float dy, float sx, float sy) => Mathf.Exp(-(dx * dx) / (2f * sx * sx) - (dy * dy) / (2f * sy * sy));

        static readonly Dictionary<string, Texture2D> shared = new Dictionary<string, Texture2D>();

        /// <summary>Shared textures (tiles, normal maps that don't depend on colour) are kept for the session.</summary>
        static Texture2D Shared(string key, System.Func<Texture2D> make)
        {
            if (shared.TryGetValue(key, out var t) && t != null) return t;
            t = make();
            t.name = key;
            shared[key] = t;
            return t;
        }

        // ------------------------------------------------------------ skin

        /// <summary>Tiled micro-normal: pores (Worley pits), fine cross-hatched skin lines and noise.</summary>
        public static Texture2D Pores() => Shared("pores", () =>
        {
            const int S = 128;
            var h = new float[S * S];
            const int cell = 6;
            int cells = S / cell + 1;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int cx = x / cell, cy = y / cell;
                    float best = 99f, best2 = 99f;
                    for (int oy = -1; oy <= 1; oy++)
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int gx = cx + ox, gy = cy + oy;
                            int wx = ((gx % cells) + cells) % cells, wy = ((gy % cells) + cells) % cells;
                            float px = gx * cell + Hash(wx, wy, 1) * cell, py = gy * cell + Hash(wx, wy, 2) * cell;
                            float ddx = x - px, ddy = y - py;
                            // wrap distance
                            if (ddx > S / 2) ddx -= S; if (ddx < -S / 2) ddx += S;
                            if (ddy > S / 2) ddy -= S; if (ddy < -S / 2) ddy += S;
                            float d = ddx * ddx + ddy * ddy;
                            if (d < best) { best2 = best; best = d; } else if (d < best2) best2 = d;
                        }
                    float pit = -Mathf.Exp(-best / 1.6f) * 0.9f;
                    float ridge = Mathf.Sqrt(best2) - Mathf.Sqrt(best);       // cell borders: fine lines
                    float lines = -Mathf.Exp(-ridge * ridge / 0.8f) * 0.25f;
                    h[y * S + x] = pit + lines + (Noise(x, y, 3f, 9, S / 3) - 0.5f) * 0.3f;
                }
            return NormalTex(h, S, S, 1.6f, true);
        });

        /// <summary>Where the face's features are, measured from the head's paint masks (mask pixel space, y up).</summary>
        public sealed class FaceMap
        {
            public int W, H;
            public Color32[] A, Bm, C, D;
            public Vector2[] Eye = new Vector2[2], Brow = new Vector2[2], BrowIn = new Vector2[2], BrowOut = new Vector2[2];
            public Vector2 Mouth, Nose;
            public float EyeW, MouthW, Hairline, PxPerM;

            public static Color32 Bilinear(Color32[] img, int w, int h, float x, float y, out Vector4 v)
            {
                x = Mathf.Clamp(x, 0, w - 1.001f); y = Mathf.Clamp(y, 0, h - 1.001f);
                int x0 = (int)x, y0 = (int)y;
                float fx = x - x0, fy = y - y0;
                var a = img[y0 * w + x0]; var b = img[y0 * w + x0 + 1]; var c = img[(y0 + 1) * w + x0]; var d = img[(y0 + 1) * w + x0 + 1];
                float w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
                v = new Vector4(
                    (a.r * w00 + b.r * w10 + c.r * w01 + d.r * w11) / 255f,
                    (a.g * w00 + b.g * w10 + c.g * w01 + d.g * w11) / 255f,
                    (a.b * w00 + b.b * w10 + c.b * w01 + d.b * w11) / 255f,
                    (a.a * w00 + b.a * w10 + c.a * w01 + d.a * w11) / 255f);
                return a;
            }
        }

        static readonly Dictionary<int, FaceMap> faceMaps = new Dictionary<int, FaceMap>();

        public static FaceMap Face(int frame)
        {
            if (faceMaps.TryGetValue(frame, out var f)) return f;
            f = new FaceMap();
            string p = "face_f" + frame + "_";
            f.A = HumanLibrary.Image(HumanLibrary.Heads, p + "A", out f.W, out f.H);
            f.Bm = HumanLibrary.Image(HumanLibrary.Heads, p + "B", out _, out _);
            f.C = HumanLibrary.Image(HumanLibrary.Heads, p + "C", out _, out _);
            f.D = HumanLibrary.Image(HumanLibrary.Heads, p + "D", out _, out _);
            int W = f.W, H = f.H;
            var eyeS = new Vector3[2]; var browS = new Vector3[2];
            var browIn = new float[] { 1e9f, -1e9f }; var browOut = new float[] { -1e9f, 1e9f };
            var browInY = new float[2]; var browOutY = new float[2];
            Vector3 mouth = Vector3.zero, nose = Vector3.zero;
            float mMin = 1e9f, mMax = -1e9f, eMin0 = 1e9f, eMax0 = -1e9f;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    int s = x < W / 2 ? 0 : 1;
                    float scl = f.C[i].r / 255f, lips = f.A[i].b / 255f, brow = f.A[i].a / 255f, nos = f.D[i].g / 255f;
                    if (scl > 0.3f) { eyeS[s] += new Vector3(x * scl, y * scl, scl); if (s == 0) { eMin0 = Mathf.Min(eMin0, x); eMax0 = Mathf.Max(eMax0, x); } }
                    if (lips > 0.4f) { mouth += new Vector3(x * lips, y * lips, lips); mMin = Mathf.Min(mMin, x); mMax = Mathf.Max(mMax, x); }
                    if (nos > 0.3f) nose += new Vector3(x * nos, y * nos, nos);
                    if (brow > 0.4f)
                    {
                        browS[s] += new Vector3(x * brow, y * brow, brow);
                        // inner end is the one nearest the centre line
                        float dc = Mathf.Abs(x - W * 0.5f);
                        if (dc < Mathf.Abs(browIn[s] - W * 0.5f)) { browIn[s] = x; browInY[s] = y; }
                        if (dc > Mathf.Abs(browOut[s] - W * 0.5f) || browOut[s] > 1e8f || browOut[s] < -1e8f) { browOut[s] = x; browOutY[s] = y; }
                    }
                }
            for (int s = 0; s < 2; s++)
            {
                f.Eye[s] = eyeS[s].z > 0 ? new Vector2(eyeS[s].x / eyeS[s].z, eyeS[s].y / eyeS[s].z) : new Vector2(W * (0.44f + 0.12f * s), H * 0.58f);
                f.Brow[s] = browS[s].z > 0 ? new Vector2(browS[s].x / browS[s].z, browS[s].y / browS[s].z) : f.Eye[s] + new Vector2(0, 20);
                f.BrowIn[s] = new Vector2(browIn[s], browInY[s]);
                f.BrowOut[s] = new Vector2(browOut[s], browOutY[s]);
            }
            f.Mouth = mouth.z > 0 ? new Vector2(mouth.x / mouth.z, mouth.y / mouth.z) : new Vector2(W * 0.5f, H * 0.38f);
            f.Nose = nose.z > 0 ? new Vector2(nose.x / nose.z, nose.y / nose.z) : new Vector2(W * 0.5f, H * 0.45f);
            f.MouthW = Mathf.Max(8f, (mMax - mMin) * 0.5f);
            f.EyeW = Mathf.Max(6f, (eMax0 - eMin0) * 0.5f);
            f.PxPerM = Mathf.Max(100f, Mathf.Abs(f.Eye[1].x - f.Eye[0].x) / 0.063f);
            // Heads from Tools/people carry their landmarks (the masks' eye area is not on the
            // face layout there): use them.
            var an = HumanLibrary.Anchors(frame);
            if (an.HasUV)
            {
                Vector2 Px(Vector2 uv) => new Vector2(uv.x * W - 0.5f, uv.y * H - 0.5f);
                for (int s = 0; s < 2; s++)
                {
                    f.Eye[s] = Px(an.EyeUV[s]);
                    f.BrowIn[s] = Px(an.BrowInUV[s]);
                    f.BrowOut[s] = Px(an.BrowOutUV[s]);
                    f.Brow[s] = (f.BrowIn[s] + f.BrowOut[s]) * 0.5f;
                }
                f.Mouth = Px(an.MouthUV);
                f.Nose = Px(an.NoseUV);
                f.PxPerM = Mathf.Max(100f, Mathf.Abs(f.Eye[1].x - f.Eye[0].x) / Mathf.Max(0.03f, an.EyeDistance));
                f.MouthW = Mathf.Max(4f, Mathf.Abs(Px(an.MouthCornerUV).x - f.Mouth.x));
                f.EyeW = 0.015f * f.PxPerM;
            }
            // Hairline: scanning down the centre column, the first row where the scalp paint ends.
            f.Hairline = f.Brow[0].y + 0.05f * f.PxPerM;
            int cxm = W / 2;
            for (int y = H - 1; y > 0; y--) if (f.Bm[y * W + cxm].b < 128) { f.Hairline = y; break; }
            faceMaps[frame] = f;
            return f;
        }

        /// <summary>
        /// Face normal map (shared by everyone with the same frame and age band): eyelid creases,
        /// lip lines, nasolabial folds, and with age forehead lines, crow's feet and under-eye lines,
        /// plus fine noise. 512 for close-up people, 256 for the crowd.
        /// </summary>
        public static Texture2D FaceNormal(int frame, int ageBand, bool hi) => Shared($"facenrm:{frame}:{ageBand}:{(hi ? 1 : 0)}", () =>
        {
            var f = Face(frame);
            int R = hi ? 512 : 256;
            float k = f.W / (float)R;                   // mask px per output px
            float m = f.PxPerM;                         // mask px per metre
            float age = ageBand / 3f;
            var h = new float[R * R];
            for (int y = 0; y < R; y++)
                for (int x = 0; x < R; x++)
                {
                    float fx = (x + 0.5f) * k, fy = (y + 0.5f) * k;
                    FaceMap.Bilinear(f.A, f.W, f.H, fx, fy, out var a);
                    FaceMap.Bilinear(f.D, f.W, f.H, fx, fy, out var dd);
                    float v = (Noise(fx, fy, 2.2f, 31) - 0.5f) * 0.03f + (Noise(fx, fy, 9f, 32) - 0.5f) * 0.05f;
                    // Lips: fine vertical lines.
                    v += a.z * (Mathf.Sin(fx / (0.0011f * m) * Mathf.PI * 2f + Noise(fx, fy, 6f, 4) * 3f) * 0.08f - 0.05f);
                    for (int s = 0; s < 2; s++)
                    {
                        var e = f.Eye[s];
                        float dx = (fx - e.x) / m, dy = (fy - e.y) / m;                  // metres
                        float ex = Mathf.Abs(dx) / 0.016f;
                        // Upper-lid crease.
                        float crease = dy - 0.0062f * (1f - 0.45f * ex * ex);
                        if (ex < 1.15f) v -= Mathf.Exp(-crease * crease / (2f * 0.0007f * 0.0007f)) * 0.55f * (1f - Smooth(0.85f, 1.15f, ex));
                        // Lower-lid line (stronger with age).
                        float low = dy + 0.0062f * (1f - 0.3f * ex * ex);
                        if (ex < 1f) v -= Mathf.Exp(-low * low / (2f * 0.0006f * 0.0006f)) * (0.15f + 0.45f * age) * (1f - ex);
                        // Crow's feet at the outer corner.
                        float ox = dx * (s == 0 ? -1f : 1f) - 0.018f;
                        float r = Mathf.Sqrt(ox * ox + dy * dy);
                        if (age > 0.2f && r < 0.02f && ox > -0.004f)
                        {
                            float ang = Mathf.Atan2(dy, ox);
                            v -= Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 5.5f + Noise(fx, fy, 9f, 3) * 1.5f)), 6f) * Smooth(0.02f, 0.006f, r) * Smooth(0.001f, 0.005f, r) * age * 0.7f;
                        }
                        // Nasolabial fold: nose wing to just outside the mouth corner.
                        float side = s == 0 ? -1f : 1f;
                        var p0 = f.Nose + new Vector2(side * 0.016f * m, 0.004f * m);
                        var p1 = f.Mouth + new Vector2(side * (f.MouthW + 0.006f * m), -0.004f * m);
                        var seg = p1 - p0;
                        float t = Mathf.Clamp01(Vector2.Dot(new Vector2(fx, fy) - p0, seg) / seg.sqrMagnitude);
                        float dist = (new Vector2(fx, fy) - (p0 + seg * t)).magnitude / m;
                        v -= Mathf.Exp(-dist * dist / (2f * 0.0016f * 0.0016f)) * (0.35f + 0.8f * age) * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.1f, 0.9f, t));
                    }
                    // Forehead lines.
                    float browTop = Mathf.Max(f.Brow[0].y, f.Brow[1].y) + 0.012f * m;
                    if (fy > browTop && fy < f.Hairline - 0.008f * m)
                    {
                        float cx = (fx - f.W * 0.5f) / m;
                        float fade = Smooth(0.055f, 0.025f, Mathf.Abs(cx)) * Smooth(browTop, browTop + 0.006f * m, fy);
                        float wave = Mathf.Sin(fy / (0.0085f * m) * Mathf.PI * 2f + Mathf.Sin(cx * 60f) * 0.8f);
                        v -= Mathf.Pow(Mathf.Max(0f, wave), 5f) * fade * (0.08f + 0.75f * age * age);
                    }
                    // Lid fold and nostril edges from the masks.
                    v -= dd.x * 0.15f + dd.y * 0.4f;
                    h[y * R + x] = v;
                }
            return NormalTex(h, R, R, hi ? 2.6f : 1.6f, false);
        });

        /// <summary>Bilinear red channel (0..1) of an image at normalised coordinates.</summary>
        public static float SampleR(Color32[] img, int w, int h, float u, float v)
        {
            float x = Mathf.Clamp(u * w - 0.5f, 0f, w - 1.001f), y = Mathf.Clamp(v * h - 0.5f, 0f, h - 1.001f);
            int x0 = (int)x, y0 = (int)y;
            float fx = x - x0, fy = y - y0;
            float a = img[y0 * w + x0].r, b = img[y0 * w + x0 + 1].r, c = img[(y0 + 1) * w + x0].r, d = img[(y0 + 1) * w + x0 + 1].r;
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) / 255f;
        }

        public static float SampleB(Color32[] img, int w, int h, float u, float v)
        {
            float x = u * w - 0.5f, y = v * h - 0.5f;
            int x0 = Mathf.Clamp((int)Mathf.Floor(x), 0, w - 1), y0 = Mathf.Clamp((int)Mathf.Floor(y), 0, h - 1);
            int x1 = Mathf.Min(x0 + 1, w - 1), y1 = Mathf.Min(y0 + 1, h - 1);
            float fx = Mathf.Clamp01(x - x0), fy = Mathf.Clamp01(y - y0);
            float a = Mathf.Lerp(img[y0 * w + x0].b, img[y0 * w + x1].b, fx), b = Mathf.Lerp(img[y1 * w + x0].b, img[y1 * w + x1].b, fx);
            return Mathf.Lerp(a, b, fy) / 255f;
        }

        public static float SampleG(Color32[] img, int w, int h, float u, float v)
        {
            float x = Mathf.Clamp(u * w - 0.5f, 0f, w - 1.001f), y = Mathf.Clamp(v * h - 0.5f, 0f, h - 1.001f);
            int x0 = (int)x, y0 = (int)y;
            float fx = x - x0, fy = y - y0;
            float a = img[y0 * w + x0].g, b = img[y0 * w + x0 + 1].g, c = img[(y0 + 1) * w + x0].g, d = img[(y0 + 1) * w + x0 + 1].g;
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) / 255f;
        }

        // ------------------------------------------------------------ UV-space raster of a mesh

        /// <summary>Bind-space position and normal at each texel of a mesh's UV layout (0 where uncovered).</summary>
        public sealed class Raster
        {
            public int W, H;
            public Vector3[] P, N;
            public bool[] In;
        }

        static readonly Dictionary<string, Raster> rasters = new Dictionary<string, Raster>();

        public static Raster RasterOf(string file, string entry, int w, int h)
        {
            string key = file + "/" + entry + "@" + w + "x" + h;
            if (rasters.TryGetValue(key, out var r)) return r;
            // Only a few kept (each is a few MB): they are just for painting maps that get cached.
            if (rasters.Count >= 4) rasters.Clear();
            var d = HumanLibrary.GetData(file, entry);
            r = new Raster { W = w, H = h, P = new Vector3[w * h], N = new Vector3[w * h], In = new bool[w * h] };
            foreach (var tris in d.Groups)
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    Vector2 a = Vector2.Scale(d.UV[i0], new Vector2(w, h)), b = Vector2.Scale(d.UV[i1], new Vector2(w, h)), c = Vector2.Scale(d.UV[i2], new Vector2(w, h));
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                    float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                    if (Mathf.Abs(area) < 1e-6f) continue;
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            var p = new Vector2(x + 0.5f, y + 0.5f);
                            float w0 = ((b.x - p.x) * (c.y - p.y) - (c.x - p.x) * (b.y - p.y)) / area;
                            float w1 = ((c.x - p.x) * (a.y - p.y) - (a.x - p.x) * (c.y - p.y)) / area;
                            float w2 = 1f - w0 - w1;
                            const float e = -0.02f;
                            if (w0 < e || w1 < e || w2 < e) continue;
                            int i = y * w + x;
                            r.P[i] = d.V[i0] * w0 + d.V[i1] * w1 + d.V[i2] * w2;
                            r.N[i] = (d.N[i0] * w0 + d.N[i1] * w1 + d.N[i2] * w2).normalized;
                            r.In[i] = true;
                        }
                }
            rasters[key] = r;
            return r;
        }

        /// <summary>Distance in texels (capped at 4) to the nearest uncovered texel: UV island edges are hems and seams.</summary>
        static float[] EdgeDistance(Raster r)
        {
            int w = r.W, h = r.H;
            var dist = new float[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!r.In[i]) { dist[i] = 0; continue; }
                    float best = 4f;
                    for (int oy = -3; oy <= 3; oy++)
                        for (int ox = -3; ox <= 3; ox++)
                        {
                            int xx = x + ox, yy = y + oy;
                            if (xx < 0 || yy < 0 || xx >= w || yy >= h || !r.In[yy * w + xx])
                            {
                                float d = Mathf.Sqrt(ox * ox + oy * oy);
                                if (d < best) best = d;
                            }
                        }
                    dist[i] = best;
                }
            return dist;
        }

        // ------------------------------------------------------------ cloth

        /// <summary>
        /// A garment's normal map (shared by every colour of that garment): folds from the baked
        /// shade map, seams and hems at the UV island edges, and procedural creases where the body
        /// bends - inner elbows, behind the knees, the waist, bunching at the ankles, under the arms -
        /// placed from the garment's own bind-space positions.
        /// </summary>
        public static Texture2D ClothNormal(string file, string kind, HumanLibrary.Skeleton skel, bool hi) => Shared($"clothnrm:{file}:{kind}:{(hi ? 1 : 0)}", () =>
        {
            int w = hi ? 512 : 256, h = hi ? 256 : 128;
            var r = RasterOf(file, "cloth_" + kind + "_hi", w, h);
            var edge = EdgeDistance(r);
            var shade = HumanLibrary.Image(file, "cloth_" + kind + "_shade", out int SW, out int SH);
            var hf = new float[w * h];
            Vector3 J(string n) => skel.Bind[skel[n]];
            var elbows = new[] { (J("forearmL"), (J("handL") - J("upperArmL")).normalized), (J("forearmR"), (J("handR") - J("upperArmR")).normalized) };
            var knees = new[] { (J("shinL"), (J("footL") - J("thighL")).normalized), (J("shinR"), (J("footR") - J("thighR")).normalized) };
            var shoulders = new[] { J("upperArmL"), J("upperArmR") };
            bool legs = kind == "trousers" || kind == "shorts" || kind == "boardshorts";
            bool arms = kind == "longsleeve" || kind == "shirt" || kind == "hoodie" || kind == "jacket" || kind == "puffer";
            bool top = kind == "tee" || kind == "tank" || arms || kind == "dress" || kind == "vest";
            float mpp = HumanTextures.AtlasW / w;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float v = SampleR(shade, SW, SH, (x + 0.5f) / w, (y + 0.5f) / h) * 0.35f;   // soft folds from the bake (bilinear: no terraces)
                    if (!r.In[i]) { hf[i] = v; continue; }
                    var p = r.P[i];
                    float n1 = Noise(x, y, 5f, 21), n2 = Noise(x, y, 11f, 22);
                    // Round 5: the garment's own shape (baked by Tools/people/build.py): how loose
                    // it hangs off the body and where it is hollow. Loose cloth folds deeper.
                    float loose = SampleG(shade, SW, SH, (x + 0.5f) / w, (y + 0.5f) / h);
                    float hollow = SampleB(shade, SW, SH, (x + 0.5f) / w, (y + 0.5f) / h) - 0.5f;
                    if (hollow < -0.45f) hollow = 0f;           // old single-channel files: no data
                    float foldK = 1.15f + 1.3f * loose;
                    v -= hollow * 0.35f;
                    if (arms)
                        foreach (var (jp, ax) in elbows)
                        {
                            var dp = p - jp;
                            float s = Vector3.Dot(dp, ax);
                            if (Mathf.Abs(s) > 0.09f) continue;
                            // Round 6: only the sleeve round this elbow (the torso beside it used to get the elbow's
                            // ripples - horizontal rings across plain long sleeves and hoodies at the chest and belly).
                            float radial = (dp - ax * s).magnitude;
                            if (radial > 0.085f) continue;
                            var rad = (dp - ax * s).normalized;
                            float inner = (0.35f + 0.65f * Mathf.Clamp01(Vector3.Dot(rad, Vector3.forward) + 0.3f)) * Smooth(0.085f, 0.06f, radial);
                            float wgt = Mathf.Exp(-s * s / (2f * 0.035f * 0.035f)) * inner;
                            v += Mathf.Sin(s / 0.05f * Mathf.PI * 2f + n1 * 3f + Vector3.Dot(rad, Vector3.right) * 2f) * wgt * 0.35f * (0.4f + n2) * foldK;
                        }
                    if (legs && kind == "trousers")
                        foreach (var (jp, ax) in knees)
                        {
                            var dp = p - jp;
                            float s = Vector3.Dot(dp, ax);
                            if (Mathf.Abs(s) > 0.1f) continue;
                            float radial = (dp - ax * s).magnitude;
                            if (radial > 0.11f) continue;                 // this leg only
                            var rad = (dp - ax * s).normalized;
                            float back = 0.4f + 0.6f * Mathf.Clamp01(-Vector3.Dot(rad, Vector3.forward) + 0.3f);
                            float wgt = Mathf.Exp(-s * s / (2f * 0.04f * 0.04f)) * back;
                            v += Mathf.Sin(s / 0.06f * Mathf.PI * 2f + n2 * 3f) * wgt * 0.3f * (0.4f + n1) * foldK;
                        }
                    if (legs || kind == "skirt")
                    {
                        // Pulls from the waistband and, on the front, "whiskers" fanning from the crotch.
                        float wb = Smooth(0.86f, 0.93f, p.y) * Smooth(1.06f, 0.98f, p.y);
                        v += Mathf.Sin(p.y / 0.045f * Mathf.PI * 2f + n1 * 3f) * wb * 0.1f;
                        if (kind == "trousers")
                        {
                            if (p.z > 0f && p.y > 0.7f && p.y < 0.88f)
                            {
                                float ang = Mathf.Atan2(p.y - 0.82f, Mathf.Abs(p.x) + 0.02f);
                                v -= Mathf.Pow(Mathf.Max(0f, Mathf.Sin(ang * 14f + n2 * 2f)), 8f) * Smooth(0.7f, 0.78f, p.y) * Smooth(0.18f, 0.06f, Mathf.Abs(p.x)) * 0.5f;
                            }
                            float ank = Smooth(0.24f, 0.08f, p.y);
                            v += Mathf.Sin(p.y / 0.05f * Mathf.PI * 2f + n1 * 3f) * ank * 0.3f;
                        }
                    }
                    if (top)
                    {
                        // Under-arm drag lines: a few straight diagonal folds fanning from the armpit across the side of the
                        // chest (round 6: they were rings round the shoulder joint - the ring artefacts on plain tops).
                        foreach (var sj in shoulders)
                        {
                            var dp = p - sj;
                            float d = dp.magnitude;
                            if (d < 0.16f && p.y < sj.y - 0.02f)
                            {
                                float sx = Mathf.Sign(sj.x);
                                // distance across a fold direction running down and in from the armpit
                                float across = (dp.x * sx) * 0.8f + dp.y * 0.6f;
                                float fan = Smooth(0.16f, 0.06f, d) * Smooth(0.0f, 0.04f, -dp.y);
                                v += Mathf.Sin(across / 0.022f * Mathf.PI + n1 * 1.5f) * fan * 0.16f;
                            }
                        }
                        // Waist: soft, broken bunching where the top meets the waistband (not a perfect ring).
                        float waistAng = Mathf.Atan2(p.x, p.z);
                        v += Mathf.Sin(p.y / 0.045f * Mathf.PI * 2f + n2 * 4f + Mathf.Sin(waistAng * 3f) * 2f) * Smooth(1.04f, 0.96f, p.y) * Smooth(0.88f, 0.93f, p.y) * 0.07f * (0.5f + n1);
                        // Round 6: plain jersey has body - long, soft vertical drape folds over the front and back (more
                        // where the cloth stands off the body), so plain colours don't read as paint.
                        if (kind != "puffer")
                        {
                            float a2 = Mathf.Atan2(p.x, p.z);
                            float drape = Mathf.Sin(a2 * 7f + n1 * 2.2f + p.y * 3f) * 0.5f + Mathf.Sin(a2 * 13f + n2 * 3f - p.y * 5f) * 0.25f;
                            v += drape * (0.14f + 0.4f * Smooth(0.1f, 0.7f, loose)) * Smooth(1.42f, 1.25f, p.y) * Smooth(0.9f, 1.0f, p.y);
                        }
                    }
                    // Round 5: drape - loose cloth hanging below the waist (dresses, skirts, long tops)
                    // falls in soft vertical folds round the body; sleeves and legs of loose
                    // garments ripple along their length; puffers are quilted in baffles.
                    if (loose > 0.25f && p.y < 1.05f && (kind == "dress" || kind == "skirt" || kind == "hoodie" || kind == "jacket" || kind == "puffer" || kind == "boardshorts" || kind == "shorts"))
                    {
                        float ang = Mathf.Atan2(p.x, p.z);
                        v += Mathf.Sin(ang * 9f + n1 * 2.5f + p.y * 6f) * Smooth(0.25f, 0.8f, loose) * 0.45f;
                    }
                    if (kind == "puffer")
                    {
                        float f = Mathf.Repeat(p.y / 0.07f, 1f);
                        v += Mathf.Sin(f * Mathf.PI) * 1.1f;
                    }
                    if (kind == "vest" || kind == "jacket" || kind == "shirt")
                    {
                        // side seams (where the front and back panels meet) and shoulder seams
                        float side = Mathf.Abs(Mathf.Abs(Mathf.Atan2(p.x, p.z)) - Mathf.PI * 0.5f);
                        v -= Smooth(0.05f, 0.0f, side) * 0.35f * Smooth(1.45f, 1.35f, p.y);
                    }
                    if (kind == "trousers" || kind == "boardshorts")
                    {
                        // outseam down each leg side, a fly seam in front
                        float sideAng = Mathf.Abs(Mathf.Atan2(Mathf.Abs(p.x) - 0.09f, p.z));
                        v -= Smooth(0.08f, 0.0f, Mathf.Abs(sideAng - Mathf.PI * 0.5f)) * 0.3f * Smooth(1.0f, 0.9f, p.y);
                    }
                    // Hems and seams: a raised rolled edge with a stitch groove next to it.
                    float e = edge[i] * mpp;                                    // metres to the island edge
                    // (widths kept at a texel or more: the atlas is ~6 mm per texel at 512)
                    float hw = Mathf.Max(0.004f, mpp * 0.8f);
                    v += Smooth(hw * 1.5f, 0.0f, e) * 0.3f;
                    v -= Mathf.Exp(-(e - hw * 2.5f) * (e - hw * 2.5f) / (2f * hw * hw)) * 0.25f;
                    v += (n1 - 0.5f) * 0.05f;
                    hf[i] = v;
                }
            // Round 6: stronger relief (folds, seams and hems read on plain colours).
            return NormalTex(hf, w, h, hi ? 1.75f : 1.2f, false);
        });

        /// <summary>Stitch lines along hems and seams for the cloth albedo (same edges as the normal map).</summary>
        public static float[] ClothStitch(string file, string kind, int w, int h)
        {
            var r = RasterOf(file, "cloth_" + kind + "_hi", w, h);
            var edge = EdgeDistance(r);
            float mpp = HumanTextures.AtlasW / w;
            var s = new float[w * h];
            for (int i = 0; i < s.Length; i++)
            {
                if (!r.In[i]) continue;
                float e = edge[i] * mpp;
                float hw = Mathf.Max(0.003f, mpp * 0.6f);
                s[i] = Mathf.Exp(-(e - hw * 2.5f) * (e - hw * 2.5f) / (2f * hw * hw * 0.25f)) * (mpp < 0.008f ? 1f : 0f);
            }
            return s;
        }

        public enum Weave { Jersey, Denim, Knit, Shirting, Leather, Canvas }

        /// <summary>Weave detail normal (64 px tile). The tile covers `TileMetres` of fabric.</summary>
        public static Texture2D WeaveNormal(Weave wv) => Shared("weave:" + wv, () =>
        {
            const int S = 64;
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float v;
                    switch (wv)
                    {
                        case Weave.Denim:
                            v = Mathf.Sin((x + y) * Mathf.PI * 2f / 4f) * 0.6f + (Noise(x, y, 8f, 3, 8) - 0.5f) * 0.6f;   // twill ribs + slubs
                            break;
                        case Weave.Knit:
                        {
                            float cx = (x % 8) - 4f, cy = (y % 6);
                            v = -Mathf.Abs(Mathf.Abs(cx) - (cy * 0.55f)) * 0.5f + 1.2f - Mathf.Abs(cx) * 0.1f;      // V-stitches
                            break;
                        }
                        case Weave.Shirting:
                            v = (Mathf.Sin(x * Mathf.PI * 2f / 2f) + Mathf.Sin(y * Mathf.PI * 2f / 2f)) * 0.3f + ((x + y) % 2 == 0 ? 0.2f : -0.2f);
                            break;
                        case Weave.Leather:
                        {
                            float n = Noise(x, y, 4f, 5, 16) + Noise(x, y, 2f, 6, 32) * 0.5f;
                            v = -Mathf.Abs(n - 0.75f) * 1.5f;
                            break;
                        }
                        case Weave.Canvas:
                            v = Mathf.Sin(x * Mathf.PI * 2f / 4f) * Mathf.Sin(y * Mathf.PI * 2f / 4f) * 0.8f + (Hash(x, y, 7) - 0.5f) * 0.2f;
                            break;
                        default:   // jersey: tiny knit columns
                        {
                            float cx = (x % 4) - 2f, cy = y % 4;
                            v = -Mathf.Abs(Mathf.Abs(cx) - cy * 0.5f) * 0.4f + (Hash(x, y, 2) - 0.5f) * 0.15f;
                            break;
                        }
                    }
                    h[y * S + x] = v;
                }
            return NormalTex(h, S, S, wv == Weave.Leather ? 1.2f : 1.0f, true);
        });

        /// <summary>Weave detail albedo (URP "multiply x2": 0.5 = unchanged).</summary>
        public static Texture2D WeaveAlbedo(Weave wv) => Shared("weavealb:" + wv, () =>
        {
            const int S = 64;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float v;
                    switch (wv)
                    {
                        case Weave.Denim:
                            // Dark warp ribs with light weft peeking through, and faded slubs.
                            v = 0.5f + ((x + y) % 4 == 0 ? 0.09f : -0.025f) + (Noise(x, y, 8f, 3, 8) - 0.5f) * 0.12f + (Hash(x / 2, y, 9) - 0.5f) * 0.05f;
                            break;
                        case Weave.Knit:
                            v = 0.5f + (Mathf.Abs((x % 8) - 4f) < 1f ? -0.05f : 0.02f);
                            break;
                        case Weave.Leather:
                            v = 0.5f + (Noise(x, y, 8f, 7, 8) - 0.5f) * 0.08f;
                            break;
                        default:
                            v = 0.5f + (Hash(x, y, 4) - 0.5f) * 0.05f;
                            break;
                    }
                    byte b = B(v);
                    px[y * S + x] = new Color32(b, b, b, 255);
                }
            return Finish(NewTex(S, S, true, true), px);
        });

        public static Texture2D FlatNormal() => Shared("flatnrm", () =>
        {
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = new Color32(128, 128, 255, 255);
            return Finish(NewTex(4, 4, true, true), px);
        });

        public static Texture2D NeutralGrey() => Shared("grey50", () =>
        {
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = new Color32(128, 128, 128, 255);
            return Finish(NewTex(4, 4, true, true), px);
        });

        public static float TileMetres(Weave wv) => wv == Weave.Denim ? 0.012f : wv == Weave.Knit ? 0.022f : wv == Weave.Leather ? 0.05f : wv == Weave.Canvas ? 0.012f : 0.008f;

        // ------------------------------------------------------------ shoes

        /// <summary>
        /// A shoe atlas (albedo with smoothness in alpha, and a normal map) for the UV layout made
        /// by HumanMeshes.Shoe. Sneakers: leather or knit uppers, laces and eyelets, perforated toe,
        /// foam midsole, herringbone tread. Boots: grained leather, welt stitching, lug sole.
        /// Dress: smooth polished leather, cap-toe seam, stacked heel. Heels: glossy, thin sole.
        /// </summary>
        public static void Shoe(ShoeKind kind, Color upper, Color sole, Color accent, int variant, out Texture2D albedo, out Texture2D normal)
        {
            const int S = 256;
            var px = new Color32[S * S];
            var h = new float[S * S];
            bool knit = kind == ShoeKind.Sneaker && variant % 3 == 1;
            bool canvas = kind == ShoeKind.Sneaker && variant % 3 == 2;
            float soleH = HumanMeshes.SoleBand(kind);
            var laceCol = upper.grayscale > 0.6f ? new Color(0.92f, 0.92f, 0.9f) : Color.Lerp(upper, new Color(0.9f, 0.9f, 0.88f), 0.15f);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                    Color c; float sm; float ht = 0f;
                    float grain = Noise(x, y, 3f, 11) - 0.5f;
                    float fine = Hash(x, y, 12) - 0.5f;
                    if (u < 0.5f)
                    {
                        // Top view: lx -0.07..0.07, z -0.10..0.25
                        float lx = Mathf.Lerp(-0.07f, 0.07f, u / 0.5f), z = Mathf.Lerp(-0.10f, 0.25f, v);
                        UpperAt(kind, knit, canvas, upper, accent, grain, fine, x, y, out c, out sm, out ht);
                        if (kind == ShoeKind.Sneaker || kind == ShoeKind.Boot)
                        {
                            float zl0 = kind == ShoeKind.Boot ? -0.02f : 0.0f, zl1 = kind == ShoeKind.Boot ? 0.13f : 0.115f;
                            if (Mathf.Abs(lx) < 0.026f && z > zl0 && z < zl1)
                            {
                                // Tongue under the laces.
                                c = Color.Lerp(c, kind == ShoeKind.Boot ? upper * 0.8f : Color.Lerp(upper, Color.white, 0.1f), 0.5f);
                                // Laces: diagonal criss-cross bands every 12 mm.
                                float pitch = 0.012f;
                                float zz = (z - zl0) / pitch;
                                float t = zz - Mathf.Floor(zz);
                                float l1 = Mathf.Abs((lx / 0.021f) * 0.5f - (t - 0.5f));
                                float l2 = Mathf.Abs((-lx / 0.021f) * 0.5f - (t - 0.5f));
                                float lace = Mathf.Max(Smooth(0.12f, 0.05f, l1), Smooth(0.12f, 0.05f, l2)) * Smooth(0.021f, 0.017f, Mathf.Abs(lx));
                                if (lace > 0f)
                                {
                                    c = Color.Lerp(c, kind == ShoeKind.Boot ? new Color(0.35f, 0.25f, 0.15f) : laceCol * (0.9f + 0.2f * fine), lace);
                                    sm = Mathf.Lerp(sm, 0.15f, lace);
                                    ht += lace * 1.2f;
                                }
                                // Eyelets either side.
                                float ez = (z - zl0) / pitch;
                                float ed = new Vector2(Mathf.Abs(lx) - 0.022f, (ez - Mathf.Round(ez)) * pitch).magnitude;
                                if (ed < 0.0028f)
                                {
                                    float ring = Smooth(0.0028f, 0.0022f, ed) * Smooth(0.0008f, 0.0014f, ed);
                                    c = Color.Lerp(c, kind == ShoeKind.Boot ? new Color(0.55f, 0.45f, 0.3f) : upper * 0.55f, ring);
                                    sm = Mathf.Lerp(sm, kind == ShoeKind.Boot ? 0.8f : 0.3f, ring);
                                    ht += ring * 0.6f - Smooth(0.0012f, 0.0006f, ed) * 0.8f;
                                }
                            }
                            // Toe perforations on leather sneakers; toe cap stitch on boots.
                            if (kind == ShoeKind.Sneaker && !knit && z > 0.155f && z < 0.21f && Mathf.Abs(lx) < 0.03f)
                            {
                                float gx = lx / 0.005f, gz = z / 0.005f;
                                float dd = new Vector2(gx - Mathf.Round(gx), gz - Mathf.Round(gz)).magnitude;
                                if (dd < 0.22f) { c *= 0.55f; ht -= 0.8f; }
                            }
                        }
                        if (kind == ShoeKind.Dress)
                        {
                            float cap = Mathf.Abs(z - (0.155f + lx * lx * 8f));
                            if (cap < 0.0015f) { ht -= 0.7f; c *= 0.85f; }
                            if (Mathf.Abs(cap - 0.003f) < 0.0005f && Hash(Mathf.RoundToInt(lx * 900f), 0, 3) > 0.3f) c *= 0.7f;   // stitch
                        }
                        // Stitch line round the vamp.
                        float st = Mathf.Abs(Mathf.Abs(lx) - (kind == ShoeKind.Sneaker ? 0.034f : 0.04f));
                        if (st < 0.0006f && z > -0.02f && z < 0.15f && Mathf.Repeat(z / 0.003f, 1f) < 0.6f) { c *= 0.72f; ht -= 0.4f; }
                    }
                    else if (v >= 0.5f)
                    {
                        // Side view: z -0.10..0.25, y 0..0.22
                        float z = Mathf.Lerp(-0.10f, 0.25f, (u - 0.5f) / 0.5f), yy = Mathf.Lerp(0f, 0.22f, (v - 0.5f) / 0.5f);
                        if (yy < soleH)
                        {
                            // Sole sidewall.
                            c = sole * (0.95f + 0.1f * grain);
                            sm = kind == ShoeKind.Sneaker ? 0.25f : 0.35f;
                            if (kind == ShoeKind.Sneaker)
                            {
                                if (Mathf.Abs(yy - soleH * 0.35f) < 0.0012f) { ht -= 0.8f; c *= 0.85f; }        // foxing groove
                                ht += Smooth(soleH * 0.75f, soleH, yy) * 0.4f;
                            }
                            else if (kind == ShoeKind.Boot)
                            {
                                if (Mathf.Repeat(z / 0.006f, 1f) < 0.5f && yy < soleH * 0.55f) ht -= 0.5f;          // lug edges
                                if (Mathf.Abs(yy - soleH * 0.85f) < 0.0009f && Mathf.Repeat(z / 0.0035f, 1f) < 0.55f) c = new Color(0.75f, 0.68f, 0.5f);  // welt stitch
                            }
                            else
                            {
                                c = Color.Lerp(sole, new Color(0.28f, 0.17f, 0.1f), kind == ShoeKind.Dress ? 0.5f : 0f);
                                if (z < -0.02f && kind == ShoeKind.Dress && Mathf.Repeat(yy / 0.004f, 1f) < 0.12f) ht -= 0.6f;  // stacked heel
                            }
                        }
                        else
                        {
                            UpperAt(kind, knit, canvas, upper, accent, grain, fine, x, y, out c, out sm, out ht);
                            if (kind == ShoeKind.Sneaker)
                            {
                                // Heel counter overlay, side panel stitching and a collar pad.
                                bool counter = z < -0.045f && yy < 0.085f;
                                if (counter) { c = Color.Lerp(c, accent, 0.65f); sm += 0.05f; }
                                float pz = Mathf.Abs(z + 0.045f);
                                if (pz < 0.0009f && yy < 0.085f) { ht -= 0.6f; c *= 0.8f; }
                                float panel = Mathf.Abs(yy - (soleH + 0.012f + 0.03f * Mathf.Sin(Mathf.Clamp01((z + 0.05f) / 0.25f) * Mathf.PI)));
                                if (panel < 0.0007f && Mathf.Repeat(z / 0.003f, 1f) < 0.6f) { c *= 0.75f; ht -= 0.3f; }
                                if (yy > 0.095f) { ht += 0.3f; c *= 0.93f; }
                            }
                            if (kind == ShoeKind.Boot && Mathf.Abs(z - 0.02f) < 0.0007f) { ht -= 0.5f; c *= 0.8f; }
                            // A crease where the toe flexes.
                            if (z > 0.1f && z < 0.15f) ht += Mathf.Sin(z * 900f + grain * 4f) * 0.15f * Smooth(0.03f, 0.07f, yy);
                        }
                    }
                    else if (u < 0.75f)
                    {
                        // Sole (bottom view): lx -0.07..0.07, z -0.10..0.25
                        float lx = Mathf.Lerp(-0.07f, 0.07f, (u - 0.5f) / 0.25f), z = Mathf.Lerp(-0.10f, 0.25f, v / 0.5f);
                        c = sole * (0.92f + 0.12f * grain); sm = 0.2f;
                        if (kind == ShoeKind.Sneaker)
                        {
                            float hb = Mathf.Repeat((z + Mathf.Abs(lx) * 0.8f) / 0.006f, 1f);           // herringbone
                            ht = hb < 0.5f ? 0.8f : -0.8f;
                        }
                        else if (kind == ShoeKind.Boot)
                        {
                            float bx = Mathf.Repeat(lx / 0.018f, 1f), bz = Mathf.Repeat(z / 0.016f, 1f);
                            ht = (bx > 0.2f && bx < 0.8f && bz > 0.2f && bz < 0.8f) ? 1f : -1f;              // lugs
                        }
                        else { c = Color.Lerp(sole, new Color(0.35f, 0.22f, 0.12f), 0.4f); sm = 0.3f; ht = (fine) * 0.2f; }
                    }
                    else if (u < 0.875f)
                    {
                        // Accent panels (suede-like).
                        c = accent * (0.9f + 0.2f * grain + 0.08f * fine); sm = 0.12f; ht = fine * 0.4f;
                    }
                    else
                    {
                        // Lace cord (round 5: real lace geometry): a braided cord, its twist running along.
                        float tw = Mathf.Repeat((x * 0.7f + y * 1.4f) / 3f, 1f);
                        c = (kind == ShoeKind.Boot ? new Color(0.35f, 0.25f, 0.15f) : laceCol) * (0.86f + 0.18f * Mathf.Sin(tw * Mathf.PI));
                        sm = 0.15f; ht = Mathf.Sin(tw * Mathf.PI) * 0.6f;
                    }
                    px[y * S + x] = new Color32(B(c.r), B(c.g), B(c.b), B(sm));
                    h[y * S + x] = ht;
                }
            albedo = Finish(NewTex(S, S, false, false), px);
            normal = NormalTex(h, S, S, 1.6f, false);
        }

        static void UpperAt(ShoeKind kind, bool knit, bool canvas, Color upper, Color accent, float grain, float fine, int x, int y, out Color c, out float sm, out float ht)
        {
            if (knit)
            {
                float k = Mathf.Abs(((x % 6) - 3f)) - (y % 4) * 0.5f;
                c = upper * (0.88f + 0.12f * Mathf.Clamp01(k) + 0.06f * fine); sm = 0.12f; ht = -Mathf.Abs(k) * 0.3f;
            }
            else if (canvas)
            {
                c = upper * (0.92f + 0.08f * ((x + y) % 2) + 0.05f * fine); sm = 0.08f; ht = ((x % 2) ^ (y % 2)) * 0.4f;
            }
            else
            {
                // Leather: fine grain, a polish that varies (scuffs and creases are duller).
                float polish = kind == ShoeKind.Dress ? 0.82f : kind == ShoeKind.Heel ? 0.9f : kind == ShoeKind.Boot ? 0.42f : 0.5f;
                c = upper * (0.95f + 0.07f * grain + 0.03f * fine);
                sm = polish * (0.85f + 0.2f * grain);
                ht = -Mathf.Abs(grain) * (kind == ShoeKind.Boot ? 1.1f : 0.5f) + fine * 0.15f;
            }
        }

        // ------------------------------------------------------------ hair

        /// <summary>
        /// Hair strand texture: R strand tone, G root (0) -> tip (1), B per-strand highlight shift,
        /// A coverage. kind 0 straight/wavy, 1 curly/coily, 2 braided/twisted; `cards` makes the
        /// tapered, gappy version for strand cards (four clumps across u), else an opaque tiling one
        /// for the hair shells (strands run along v).
        /// </summary>
        public static Texture2D Strands(int kind, bool cards) => cards ? CardStrands(kind) : Shared($"strands:{kind}:0", () =>
        {
            int W = cards ? 128 : 128, H = cards ? 256 : 128;
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = (y + 0.5f) / H;
                    float tone, cover, root, shift;
                    if (kind == 1)
                    {
                        // Coils: zig-zag strands.
                        float zz = x + Mathf.Sin(y * 0.9f + Hash(x / 3, 0, 4) * 6f) * 1.6f;
                        int col = Mathf.FloorToInt(zz / 2f);
                        float f = zz / 2f - col;
                        tone = 0.55f + 0.45f * Hash(col, y / 5, 1);
                        cover = Smooth(0.0f, 0.35f, f) * Smooth(1f, 0.65f, f);
                        shift = Hash(col, 3, 2);
                    }
                    else if (kind == 3)
                    {
                        // Beard: short coarse curls with gaps that show the stubble-painted skin below.
                        float zz = x + Mathf.Sin(y * 1.3f + Hash(x / 2, 0, 4) * 6f) * 1.2f;
                        int col = Mathf.FloorToInt(zz / 1.6f);
                        float f = zz / 1.6f - col;
                        tone = 0.5f + 0.5f * Hash(col, y / 3, 1);
                        cover = Smooth(0.0f, 0.3f, f) * Smooth(1f, 0.7f, f) * (0.55f + 0.45f * Hash(col, y / 4, 8));
                        shift = Hash(col, 3, 2);
                    }
                    else if (kind == 2)
                    {
                        float t = ((x + Mathf.Abs((y % 16) - 8)) % 8) / 8f;
                        tone = 0.55f + 0.45f * Mathf.Sin(t * Mathf.PI) + 0.1f * Hash(x, y, 9);
                        cover = 1f; shift = Hash(x / 8, y / 16, 2);
                    }
                    else
                    {
                        float wav = Mathf.Sin(v * 9f + Hash(x / 6, 0, 5) * 6f) * 1.2f;
                        int col = Mathf.FloorToInt((x + wav) / 1.5f);
                        float f = (x + wav) / 1.5f - col;
                        tone = 0.45f + 0.55f * (Hash(col, 0, 1) * 0.6f + Hash(col / 4, 0, 101) * 0.4f);
                        cover = Smooth(0.0f, 0.4f, f) * Smooth(1f, 0.6f, f) * 0.7f + 0.3f;
                        shift = Hash(col, 7, 2);
                    }
                    root = cards ? v : 0.55f + 0.45f * Hash(x / 2, y / 32, 6);
                    float a = 1f;
                    if (cards)
                    {
                        // Clump of strands per quarter of u, tapering to wisps; some strands end early.
                        float cu = (x % (W / 4)) / (float)(W / 4);
                        float clump = Smooth(0f, 0.18f, cu) * Smooth(1f, 0.82f, cu);
                        int strand = Mathf.FloorToInt(x / 1.5f);
                        float end = 0.55f + 0.45f * Hash(strand, 1, 33);
                        float taper = Smooth(end, end - 0.25f, v);
                        a = cover * clump * taper * (kind == 1 ? 1f : 1f);
                        a = Mathf.Clamp01(a * 1.6f) * Smooth(0f, 0.04f, v);
                    }
                    else if (kind == 3) a = Mathf.Clamp01(cover * 1.15f);
                    px[y * W + x] = new Color32(B(tone), B(root), B(shift), B(a));
                }
            var tex = NewTex(W, H, true, true);
            if (cards) tex.wrapMode = TextureWrapMode.Clamp;
            tex.wrapModeU = TextureWrapMode.Repeat;
            return Finish(tex, px);
        });

        /// <summary>
        /// Strand-card texture (round 5): four clump variants across u (dense, medium, sparse,
        /// flyaway), each drawn hair by hair - antialiased strands with their own width, taper,
        /// wave or coil, tone and length, so alpha runs from a solid root to separate tips.
        /// R strand tone, G root (0) -> tip (1), B highlight shift, A coverage. kind 0 straight,
        /// 1 coily, 2 twisted (flyaways), 3 beard, 4 brow.
        /// </summary>
        public static Texture2D CardStrands(int kind) => Shared($"cardstrands:{kind}", () =>
        {
            const int W = 256, H = 256, Col = W / 4;
            var tone = new float[W * H]; var cov = new float[W * H]; var shift = new float[W * H];
            uint s = (uint)(kind * 7919 + 17);
            float R() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFF) / 16777216f; }
            // (dense enough that a clump still covers once mip-mapped: thin, sparse strands
            // averaged away to nothing in the first round-5 build)
            int[] perCol = kind == 4 ? new[] { 24, 18, 12, 8 } : kind == 3 ? new[] { 30, 24, 16, 10 } : kind == 1 || kind == 2 ? new[] { 50, 40, 28, 14 } : new[] { 80, 60, 40, 18 };
            for (int c = 0; c < 4; c++)
            {
                for (int k = 0; k < perCol[c]; k++)
                {
                    // Position across the clump: gathered towards the middle for dense clumps.
                    float g = (R() + R() + R()) / 3f;
                    float x0 = c * Col + Col * (0.08f + 0.84f * Mathf.Lerp(R(), g, c < 2 ? 0.7f : 0.2f));
                    float len = Mathf.Lerp(c == 3 ? 0.45f : 0.6f, 1f, R()) * (1f - 0.35f * Mathf.Abs(x0 - (c + 0.5f) * Col) / (Col * 0.5f));
                    float width = (kind == 3 ? 2.6f : kind == 4 ? 2.4f : kind == 1 ? 2.6f : 2.1f) * (0.75f + 0.5f * R());
                    float t0 = R() * 0.08f;                             // some hairs start a little higher
                    float amp = kind == 1 ? 3.5f + 3f * R() : kind == 2 ? 2f + 2f * R() : kind == 3 ? 2f * R() : 0.8f + 1.6f * R();
                    float freq = kind == 1 ? 18f + 10f * R() : kind == 2 ? 9f + 6f * R() : kind == 3 ? 5f : 2.5f + 2f * R();
                    float ph = R() * 6.28f, lean = (R() - 0.5f) * (c == 3 ? 22f : 9f);
                    float tn = 0.4f + 0.6f * R(), sh = R();
                    for (int y = 0; y < H; y++)
                    {
                        float v = (y + 0.5f) / H;
                        if (v < t0 || v > len) continue;
                        float tt = (v - t0) / Mathf.Max(len - t0, 1e-3f);
                        float xc = x0 + lean * tt * tt + Mathf.Sin(v * freq + ph) * amp * (kind == 1 ? 1f : tt);
                        float wv = width * Mathf.Lerp(1f, 0.35f, tt * tt);
                        float end = Smooth(1f, 0.85f, tt) * Smooth(0f, 0.04f, v);
                        int xa = Mathf.FloorToInt(xc - wv - 1), xb = Mathf.CeilToInt(xc + wv + 1);
                        for (int x = xa; x <= xb; x++)
                        {
                            int xx = ((x % W) + W) % W;
                            // stay inside this clump's column (no bleeding into the neighbour)
                            if (xx / Col != c) continue;
                            float a = Mathf.Clamp01(wv * 0.5f + 0.5f - Mathf.Abs(x + 0.5f - xc)) * end;
                            int i = y * W + xx;
                            if (a > cov[i]) { tone[i] = tn; shift[i] = sh; }
                            cov[i] = 1f - (1f - cov[i]) * (1f - a);
                        }
                    }
                }
            }
            var px = new Color32[W * H];
            // (facial hair: almost no core - brows and beards read as separate hairs, not blobs)
            float[] bodyK = kind == 4 ? new[] { 0.45f, 0.3f, 0.12f, 0f } : kind == 3 ? new[] { 0.22f, 0.12f, 0.05f, 0f } : new[] { 0.8f, 0.6f, 0.35f, 0f };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float v = (y + 0.5f) / H;
                    // the lock's body: a soft core under the strands towards the root
                    float u = ((x % Col) + 0.5f) / Col;
                    float prof = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u - 0.5f) / 0.42f), 0.7f);
                    float body = Mathf.Clamp01(1f - (v - 0.35f) / 0.5f) * Mathf.Clamp01(v / 0.04f) * prof * bodyK[x / Col];
                    float c = 1f - (1f - cov[i]) * (1f - body);
                    if (body > cov[i] && tone[i] == 0f) { tone[i] = 0.45f; shift[i] = 0.5f; }
                    px[i] = new Color32(B(tone[i]), B(v), B(shift[i]), B(Mathf.Clamp01(c * 1.1f)));
                }
            var tex = NewTex(W, H, true, true);
            tex.wrapModeU = TextureWrapMode.Repeat;
            tex.wrapModeV = TextureWrapMode.Clamp;
            return Finish(tex, px);
        });

        /// <summary>Eyelash strip texture: dark tapered lashes, root at v 0.</summary>
        public static Texture2D LashTex() => Shared("lashes", () =>
        {
            const int W = 128, H = 32;
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = (y + 0.5f) / H;
                    float bend = v * v * 3f;
                    float xx = x + bend;
                    int col = Mathf.FloorToInt(xx / 2.6f);
                    float f = xx / 2.6f - col;
                    float len = 0.6f + 0.4f * Hash(col, 0, 3);
                    float width = Mathf.Lerp(0.42f, 0.08f, v / len);
                    float a = (Mathf.Abs(f - 0.5f) < width ? 1f : 0f) * Smooth(len, len - 0.15f, v);
                    px[y * W + x] = new Color32(B(0.6f + 0.4f * Hash(col, 1, 2)), B(v), 128, B(a));
                }
            var t = NewTex(W, H, true, true);
            t.wrapModeV = TextureWrapMode.Clamp;
            return Finish(t, px);
        });

        // ------------------------------------------------------------ eyes

        /// <summary>
        /// Eyeball texture (front planar UVs, iris at the centre): sclera with warmth, pinker
        /// corners and faint vessels, a fibrous iris with a lighter collarette ring and crypts,
        /// a dark limbal ring, and the pupil.
        /// </summary>
        public static Texture2D Eye(Color eye, int seed)
        {
            const int S = 256;
            var px = new Color32[S * S];
            var sclera = new Color(0.885f, 0.87f, 0.845f);          // round 5: whiter (the socket AO is in the shader)
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S - 0.5f, v = (y + 0.5f) / S - 0.5f;
                    float ang = Mathf.Sqrt(u * u + v * v) * 2f * 60f;        // degrees from the eye's axis
                    float a = Mathf.Atan2(v, u);
                    var c = sclera;
                    // Corners pinker and veins towards the edge.
                    float edge = Smooth(38f, 58f, ang);
                    c = Color.Lerp(c, new Color(0.92f, 0.8f, 0.78f), edge * 0.45f);
                    // Fine, branching vessels: thin and faint, only towards the corners.
                    float horiz = Mathf.Abs(Mathf.Cos(a));
                    float vein = Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 13f + Noise(ang * 0.6f, a * 24f, 3f, seed) * 5f)), 90f) * Smooth(36f, 52f, ang) * horiz;
                    vein += Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 29f + ang * 0.21f + Noise(ang, a * 40f, 2f, seed + 9) * 4f)), 140f) * Smooth(42f, 56f, ang) * horiz * 0.7f;
                    c = Color.Lerp(c, new Color(0.78f, 0.36f, 0.36f), Mathf.Clamp01(vein) * 0.32f);
                    c = Color.Lerp(c, new Color(0.42f, 0.26f, 0.26f), Smooth(48f, 60f, ang));
                    // Iris.
                    float rIris = 30.5f;
                    float t = ang / rIris;                                          // 0 centre .. 1 limbus
                    float fib = Noise(a * 40f, t * 6f, 1f, seed + 3) * 0.6f + Noise(a * 90f, t * 12f, 1f, seed + 4) * 0.4f;
                    float crypt = Smooth(0.75f, 0.9f, Noise(a * 14f, t * 4f, 1f, seed + 5)) * Smooth(0.35f, 0.5f, t) * Smooth(0.85f, 0.7f, t);
                    var iris = eye * (0.7f + 0.55f * fib);
                    var light = new Color(Mathf.Min(1f, eye.r * 1.6f + 0.08f), Mathf.Min(1f, eye.g * 1.6f + 0.07f), Mathf.Min(1f, eye.b * 1.5f + 0.05f));
                    iris = Color.Lerp(iris, light, Smooth(0.55f, 0.42f, t) * Smooth(0.36f, 0.45f, t) * 0.7f);   // collarette
                    iris = Color.Lerp(iris, eye * 0.35f, crypt * 0.6f);
                    iris = Color.Lerp(iris, eye * 0.18f, Smooth(0.82f, 0.98f, t));                           // limbal ring
                    c = Color.Lerp(c, iris, Smooth(rIris + 1.2f, rIris - 0.3f, ang));
                    // Pupil.
                    c = Color.Lerp(c, new Color(0.015f, 0.015f, 0.02f), Smooth(12.5f, 11.5f, ang));
                    px[y * S + x] = new Color32(B(c.r), B(c.g), B(c.b), 255);
                }
            return Finish(NewTex(S, S, false, false), px);
        }

        // ------------------------------------------------------------ contact shadow

        public static Texture2D BlobTex() => Shared("blob", () =>
        {
            const int S = 64;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 1.8f);
                    px[y * S + x] = new Color32(0, 0, 0, B(a));
                }
            return Finish(NewTex(S, S, false, false), px);
        });
    }
}
