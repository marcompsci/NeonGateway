using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Meshes made at runtime on top of the shipped people meshes (all cached and shared):
    ///   Shoe     the shoe re-built with per-face atlas UVs (top / side / sole / accent), a toe
    ///            spring and one material, so leather, suede, canvas, laces, stitching and tread
    ///            can be painted into a small texture instead of flat colours.
    ///   Lashes   upper eyelashes grown from the head's lid margin, skinned like the head and
    ///            carrying the head's blend shapes, so they close with the blinks.
    ///   Cornea   the clear bulge over the iris (its own wet layer).
    ///   HairCards strand cards scattered over a hair shell so its silhouette breaks into wisps.
    ///   Accessories: watch, chain, hoops/studs, crossbody bag, backpack - original shapes, no
    ///            brands - built in bind space against the real body/clothes surface.
    ///   Blob     a soft contact-shadow quad.
    /// </summary>
    public static class HumanMeshes
    {
        // ------------------------------------------------------------ small mesh builder

        sealed class B
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            public int Add(Vector3 v, Vector3 n, Vector2 uv) { V.Add(v); N.Add(n); UV.Add(uv); return V.Count - 1; }
            public void Tri(int a, int b, int c) { T.Add(a); T.Add(b); T.Add(c); }
            public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

            public Mesh Make(string name, bool tangents = true)
            {
                var m = new Mesh { name = name };
                m.indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                // Wind every triangle so its front (clockwise in Unity) faces along its normals.
                for (int i = 0; i < T.Count; i += 3)
                {
                    int a = T[i], b = T[i + 1], c = T[i + 2];
                    if (Vector3.Dot(Vector3.Cross(V[b] - V[a], V[c] - V[a]), N[a] + N[b] + N[c]) < 0f) { T[i + 1] = c; T[i + 2] = b; }
                }
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV); m.SetTriangles(T, 0);
                m.RecalculateBounds();
                if (tangents) m.RecalculateTangents();
                m.UploadMeshData(true);
                return m;
            }
        }

        /// <summary>A tube along a polyline (closed or open), `sides` round.</summary>
        static void Tube(B b, IList<Vector3> path, float radius, int sides, bool closed, float vScale = 1f)
        {
            int n = path.Count;
            int start = b.V.Count;
            float along = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 prev = path[closed ? (i - 1 + n) % n : Mathf.Max(0, i - 1)];
                Vector3 next = path[closed ? (i + 1) % n : Mathf.Min(n - 1, i + 1)];
                Vector3 t = (next - prev).normalized;
                Vector3 a = Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 c = Vector3.Cross(t, a);
                if (i > 0) along += (path[i] - path[i - 1]).magnitude;
                for (int s = 0; s <= sides; s++)
                {
                    float ang = s / (float)sides * Mathf.PI * 2f;
                    Vector3 nrm = a * Mathf.Cos(ang) + c * Mathf.Sin(ang);
                    b.Add(path[i] + nrm * radius, nrm, new Vector2(s / (float)sides, along * vScale));
                }
            }
            int rings = closed ? n : n - 1;
            for (int i = 0; i < rings; i++)
            {
                int i0 = start + i * (sides + 1), i1 = start + ((i + 1) % n) * (sides + 1);
                for (int s = 0; s < sides; s++) b.Quad(i0 + s, i1 + s, i1 + s + 1, i0 + s + 1);
            }
        }

        static void Ellipsoid(B b, Vector3 c, Vector3 r, Quaternion rot, int seg, int rings)
        {
            int start = b.V.Count;
            for (int i = 0; i <= rings; i++)
            {
                float th = Mathf.PI * i / rings;
                for (int j = 0; j <= seg; j++)
                {
                    float ph = Mathf.PI * 2f * j / seg;
                    var u = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    var p = new Vector3(u.x * r.x, u.y * r.y, u.z * r.z);
                    var n = new Vector3(u.x / r.x, u.y / r.y, u.z / r.z).normalized;
                    b.Add(c + rot * p, rot * n, new Vector2(j / (float)seg, i / (float)rings));
                }
            }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < seg; j++)
                {
                    int a = start + i * (seg + 1) + j, d = a + seg + 1;
                    b.Quad(a, a + 1, d + 1, d);
                }
        }

        /// <summary>A box with bevelled (rounded) edges: a superellipsoid-ish blob, good for bags.</summary>
        static void SoftBox(B b, Vector3 c, Vector3 half, Quaternion rot, float round, int seg = 10)
        {
            int start = b.V.Count;
            int rings = seg;
            for (int i = 0; i <= rings; i++)
            {
                float th = Mathf.PI * i / rings;
                for (int j = 0; j <= seg; j++)
                {
                    float ph = Mathf.PI * 2f * j / seg;
                    float sx = Mathf.Sin(th) * Mathf.Cos(ph), sy = Mathf.Cos(th), sz = Mathf.Sin(th) * Mathf.Sin(ph);
                    // Superellipsoid with exponent ~ round (small = boxy).
                    float e = round;
                    var p = new Vector3(Sgn(sx) * Mathf.Pow(Mathf.Abs(sx), e) * half.x, Sgn(sy) * Mathf.Pow(Mathf.Abs(sy), e) * half.y, Sgn(sz) * Mathf.Pow(Mathf.Abs(sz), e) * half.z);
                    b.Add(c + rot * p, rot * new Vector3(sx / half.x, sy / half.y, sz / half.z).normalized, new Vector2(j / (float)seg * 2f, i / (float)rings));
                }
            }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < seg; j++)
                {
                    int a = start + i * (seg + 1) + j, d = a + seg + 1;
                    b.Quad(a, a + 1, d + 1, d);
                }
        }

        static float Sgn(float x) => x < 0f ? -1f : 1f;

        /// <summary>Pushes each path point out to the largest radius of its neighbours (no dips into cloth), then smooths.</summary>
        static void SmoothOut(List<Vector3> path, Vector3 offset)
        {
            int n = path.Count;
            var r = new float[n]; var c = new Vector3[n];
            for (int i = 0; i < n; i++) { var p = path[i] + offset; c[i] = new Vector3(0f, p.y, -0.005f); r[i] = new Vector2(p.x, p.z + 0.005f).magnitude; }
            var r2 = new float[n];
            for (int i = 0; i < n; i++) r2[i] = Mathf.Max(r[Mathf.Max(0, i - 1)], Mathf.Max(r[i], r[Mathf.Min(n - 1, i + 1)]));
            for (int i = 0; i < n; i++)
            {
                float rr = (r2[Mathf.Max(0, i - 1)] + 2f * r2[i] + r2[Mathf.Min(n - 1, i + 1)]) / 4f;
                var p = path[i] + offset;
                var dir = new Vector2(p.x, p.z + 0.005f).normalized;
                path[i] = new Vector3(dir.x * rr, p.y, dir.y * rr - 0.005f) - offset;
            }
        }

        // ------------------------------------------------------------ shoes

        /// <summary>
        /// The shoe re-built with atlas UVs: every triangle is projected from the side it faces
        /// (top view -> u 0..0.5; side view -> u 0.5..1, v 0.5..1; sole -> u 0.5..0.75, v 0..0.5;
        /// accent panels -> u 0.75..1, v 0..0.5). Atlas metres: x -0.07..0.07 from the foot centre
        /// line, z -0.10..0.25, y 0..0.22. A toe spring lifts the front of the sole.
        /// </summary>
        public static Mesh Shoe(string file, string entry, HumanLibrary.Skeleton skel, ShoeKind kind)
        {
            return HumanLibrary.Cached(file + "/" + entry + "#atlas", () =>
            {
                var d = HumanLibrary.GetData(file, entry);
                float footX = Mathf.Abs(skel.Bind[skel["footR"]].x);
                var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>();
                var W = new List<BoneWeight>(); var T = new List<int>();
                for (int g = 0; g < d.Groups.Count; g++)
                {
                    // The accent panels are painted into the atlas (heel counter, stitching) instead of a flat inlay.
                    bool accent = false;
                    int gid = d.GroupIds[g];                // 0 upper, 1 pump heel, 2 sole/welt/heel block, 3 laces
                    var tris = d.Groups[g];
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                        var fn = Vector3.Cross(d.V[b] - d.V[a], d.V[c] - d.V[a]);
                        // Front faces are clockwise in this data (Unity's convention).
                        fn = -fn.normalized;
                        if (Vector3.Dot(fn, d.N[a] + d.N[b] + d.N[c]) < 0f) fn = -fn;
                        int mode = accent ? 3 : fn.y < -0.55f ? 2 : fn.y > 0.5f ? 0 : 1;
                        if (gid == 2 && mode == 0) mode = 2;             // sole parts: tops are sole too
                        if (gid == 3) mode = 4;                          // laces: the cord strip
                        foreach (int k in new[] { a, b, c })
                        {
                            var p = d.V[k];
                            float side = p.x < 0f ? -1f : 1f;
                            float lx = (p.x - side * footX) * side;          // + outward
                            float zz = Mathf.InverseLerp(-0.10f, 0.25f, p.z), yy = Mathf.InverseLerp(0f, 0.22f, p.y);
                            float xx = Mathf.InverseLerp(-0.07f, 0.07f, lx);
                            Vector2 uv;
                            switch (mode)
                            {
                                case 0: uv = new Vector2(xx * 0.5f, zz); break;
                                case 2: uv = new Vector2(0.5f + xx * 0.25f, zz * 0.5f); break;
                                case 3: uv = new Vector2(0.75f + zz * 0.125f, yy * 0.5f); break;
                                case 4: uv = new Vector2(0.875f + xx * 0.125f, zz * 0.5f); break;
                                default:
                                    // sole sidewalls stay inside the painted sole band (stacked heels
                                    // and welts are taller than the band of the old flat shoes)
                                    if (gid == 2) yy = Mathf.Min(yy, SoleBand(kind) * 0.95f / 0.22f);
                                    uv = new Vector2(0.5f + zz * 0.5f, 0.5f + yy * 0.5f); break;
                            }
                            // Toe spring: the front of the shoe rises a little (shoes are not flat slippers).
                            float toe = Mathf.Max(0f, p.z - 0.12f);
                            float lift = toe * toe * (kind == ShoeKind.Heel ? 0.6f : 2.1f);
                            V.Add(p + new Vector3(0f, lift, 0f));
                            N.Add(d.N[k]);
                            UV.Add(uv);
                            W.Add(d.Weights[k]);
                            T.Add(V.Count - 1);
                        }
                    }
                }
                var m = new Mesh { name = entry + "#atlas" };
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV);
                m.boneWeights = W.ToArray();
                m.bindposes = skel.BindPoses;
                m.SetTriangles(T, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
                m.UploadMeshData(false);
                return m;
            });
        }

        /// <summary>Height (m) of the painted sole band on the shoe atlas's side view (HumanDetail.Shoe).</summary>
        public static float SoleBand(ShoeKind kind) => kind == ShoeKind.Sneaker ? 0.03f : kind == ShoeKind.Boot ? 0.026f : kind == ShoeKind.Dress ? 0.016f : 0.012f;

        // ------------------------------------------------------------ lashes

        /// <summary>
        /// Upper lashes: a curled strip along each upper lid margin (found from the face's lash
        /// mask), skinned to the same bones with the same blend shapes as the head.
        /// </summary>
        public static Mesh Lashes(string headEntry, int frame, HumanLibrary.Skeleton skel)
        {
            return HumanLibrary.Cached(HumanLibrary.Heads + "/" + headEntry + "#lashes", () =>
            {
                var d = HumanLibrary.GetData(HumanLibrary.Heads, headEntry);
                var mask = HumanLibrary.Image(HumanLibrary.Heads, "face_f" + frame + "_B", out int mw, out int mh);
                var eyeC = new Vector3(0.0315f, 1.651f, 0.0708f);
                var V = new List<Vector3>(); var N = new List<Vector3>(); var UV = new List<Vector2>();
                var W = new List<BoneWeight>(); var T = new List<int>(); var src = new List<int>();
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    // Lid-margin vertices: on the lash line, above the eye centre; per 1.6 mm of
                    // width keep the most forward one (the lid's edge rolls over the eyeball).
                    var bins = new Dictionary<int, int>();
                    for (int i = 0; i < d.V.Length; i++)
                    {
                        var p = d.V[i];
                        if (p.x * side < 0.012f || p.x * side > 0.05f) continue;
                        if (p.y < eyeC.y - 0.001f || p.y > eyeC.y + 0.012f || p.z < 0.07f) continue;
                        var uv = d.UV[i];
                        int px = Mathf.Clamp((int)(uv.x * mw), 0, mw - 1), py = Mathf.Clamp((int)(uv.y * mh), 0, mh - 1);
                        if (mask[py * mw + px].r < 90) continue;
                        int bin = Mathf.RoundToInt(p.x * side / 0.0016f);
                        if (!bins.TryGetValue(bin, out int best) || p.z + p.y * 0.3f > d.V[best].z + d.V[best].y * 0.3f) bins[bin] = i;
                    }
                    var keys = new List<int>(bins.Keys);
                    keys.Sort();
                    if (keys.Count < 3) continue;
                    int first = V.Count;
                    for (int k = 0; k < keys.Count; k++)
                    {
                        int vi = bins[keys[k]];
                        var root = d.V[vi];
                        float t = k / (float)(keys.Count - 1);                   // inner (0) -> outer (1)
                        float len = Mathf.Lerp(0.0055f, 0.0095f, Mathf.Sin(Mathf.Clamp01(t * 1.15f) * Mathf.PI * 0.85f)) * (frame == 1 ? 1.15f : 1f);
                        var outward = new Vector3(side * Mathf.Lerp(0.05f, 0.55f, t * t), 0f, 0f);
                        var d1 = (new Vector3(0f, 0.35f, 1f) + outward).normalized;
                        var d2 = (new Vector3(0f, 1.1f, 0.6f) + outward).normalized;
                        var p0 = root + new Vector3(0f, -0.0003f, 0.0006f);
                        var p1 = p0 + d1 * len * 0.55f;
                        var p2 = p1 + d2 * len * 0.45f;
                        var n = Vector3.Cross(d1, Vector3.right * side).normalized;
                        if (n.y < 0f) n = -n;
                        foreach (var (p, v) in new[] { (p0, 0f), (p1, 0.55f), (p2, 1f) })
                        {
                            V.Add(p); N.Add(n); UV.Add(new Vector2(t * 3f, v)); W.Add(d.Weights[vi]); src.Add(vi);
                        }
                        if (k > 0)
                        {
                            int a = first + (k - 1) * 3, b = first + k * 3;
                            T.Add(a); T.Add(b); T.Add(b + 1); T.Add(a); T.Add(b + 1); T.Add(a + 1);
                            T.Add(a + 1); T.Add(b + 1); T.Add(b + 2); T.Add(a + 1); T.Add(b + 2); T.Add(a + 2);
                        }
                    }
                }
                var m = new Mesh { name = headEntry + "#lashes" };
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV);
                m.boneWeights = W.ToArray();
                m.bindposes = skel.BindPoses;
                m.SetTriangles(T, 0);
                // The head's blend shapes, copied from each lash's root vertex.
                var map = new Dictionary<int, int>();
                foreach (var sh in d.Shapes)
                {
                    map.Clear();
                    for (int i = 0; i < sh.Index.Length; i++) map[sh.Index[i]] = i;
                    var dp = new Vector3[V.Count];
                    for (int i = 0; i < V.Count; i++)
                        if (map.TryGetValue(src[i], out int j)) dp[i] = sh.DPos[j];
                    m.AddBlendShapeFrame(sh.Name, 100f, dp, null, null);
                }
                m.RecalculateBounds();
                m.UploadMeshData(false);
                return m;
            });
        }

        // ------------------------------------------------------------ cornea

        /// <summary>A spherical cap over the iris, a touch proud of the eyeball (eye space, +z out).</summary>
        public static Mesh Cornea(float irisDegrees = 30.5f)
        {
            float deg = Mathf.Clamp(irisDegrees + 0.5f, 15f, 35f);
            return HumanLibrary.Cached("people/cornea" + deg.ToString("0.0"), () =>
            {
                var b = new B();
                const float r = 0.0118f;
                float edge = r * Mathf.Sin(deg * Mathf.Deg2Rad), ez = r * Mathf.Cos(deg * Mathf.Deg2Rad);
                float rc = edge / Mathf.Sin(41f * Mathf.Deg2Rad);
                float zc = ez - Mathf.Sqrt(rc * rc - edge * edge) + 0.0002f;
                float maxA = Mathf.Asin(edge / rc) + 0.03f;
                const int rings = 6, seg = 20;
                int top = b.Add(new Vector3(0, 0, zc + rc), Vector3.forward, new Vector2(0.5f, 0.5f));
                for (int i = 1; i <= rings; i++)
                {
                    float a = maxA * i / rings;
                    for (int j = 0; j < seg; j++)
                    {
                        float ph = Mathf.PI * 2f * j / seg;
                        var n = new Vector3(Mathf.Sin(a) * Mathf.Cos(ph), Mathf.Sin(a) * Mathf.Sin(ph), Mathf.Cos(a));
                        b.Add(new Vector3(0, 0, zc) + n * rc, n, new Vector2(0.5f + n.x, 0.5f + n.y));
                    }
                }
                for (int j = 0; j < seg; j++) b.Tri(top, 1 + (j + 1) % seg, 1 + j);
                for (int i = 1; i < rings; i++)
                    for (int j = 0; j < seg; j++)
                    {
                        int a = 1 + (i - 1) * seg + j, a2 = 1 + (i - 1) * seg + (j + 1) % seg;
                        int c = 1 + i * seg + j, c2 = 1 + i * seg + (j + 1) % seg;
                        b.Quad(a, a2, c2, c);
                    }
                return b.Make("cornea", false);
            });
        }

        // ------------------------------------------------------------ hair cards

        public enum CardStyle { None, Short, Long, Fuzz }

        public static CardStyle CardsFor(HairStyle s)
        {
            switch (s)
            {
                case HairStyle.Crop: case HairStyle.Ponytail: case HairStyle.Bun: return CardStyle.Short;
                case HairStyle.Bob: case HairStyle.Long: return CardStyle.Long;
                case HairStyle.Afro: case HairStyle.CurlyTop: case HairStyle.Locs: return CardStyle.Fuzz;
                default: return CardStyle.None;
            }
        }

        /// <summary>The crown point hair flows away from (head-joint space).</summary>
        public static Vector3 Crown = new Vector3(0f, 0.205f, -0.03f);
        // Eye level and the front of the face in head-joint space (set per frame by SetHead).
        static Vector3 eyeRel = new Vector3(0f, 0.086f, 0.076f);
        static float eyeY = 1.651f;

        /// <summary>Points the hair helpers at a frame's head (anchors relative to its head joint).</summary>
        public static void SetHead(int frame, Vector3 headJoint)
        {
            var a = HumanLibrary.Anchors(frame);
            Crown = a.Crown - headJoint;
            eyeRel = a.EyeMid - headJoint;
            eyeY = a.EyeMid.y;
            crownWorldZ = a.Crown.z;
        }

        /// <summary>
        /// Strand cards on a hair shell (head-joint space, same origin as the rigid hair mesh):
        /// each card starts just under the shell surface and flows away from the crown (or
        /// straight out for curly hair), bending under gravity, so the outline breaks into wisps.
        /// UV v runs root (0) to tip (1); u picks one of four strand clumps in the texture.
        /// </summary>
        /// <summary>The baked strand cards for a hair entry ("hair_crop_f0_hi" -> "hairc_crop_f0_hi"), or null.</summary>
        public static string BakedCards(string entry)
        {
            if (!entry.StartsWith("hair_")) return null;
            string k = "hairc_" + entry.Substring(5);
            return HumanLibrary.Has(HumanLibrary.Heads, k) ? k : null;
        }

        /// <summary>True when a style has baked close-up strand cards (round 5: every style).</summary>
        public static bool HasCards(int frame, HairStyle s)
        {
            if (s == HairStyle.Bald) return false;
            return BakedCards($"hair_{s.ToString().ToLowerInvariant()}_f{frame}_hi") != null || CardsFor(s) != CardStyle.None;
        }

        /// <summary>
        /// Whether the hair shell is still drawn under the close-up cards. Short cuts (buzz, fade,
        /// crop) are cards over the painted scalp only - a shell there reads as a helmet; volume
        /// styles keep it as the dense under-layer (or it carries the braids / locs / rows).
        /// </summary>
        public static bool ShellUnderCards(HairStyle s) => s != HairStyle.Buzz && s != HairStyle.Fade && s != HairStyle.Crop;

        public static Mesh HairCards(string entry, Vector3 origin, HairStyle style)
        {
            var cs = CardsFor(style);
            string baked = BakedCards(entry);
            if (baked != null)
                return HumanLibrary.Cached(HumanLibrary.Heads + "/" + entry + "#cards", () =>
                {
                    // Grown in Tools/people/strands.py: layered, clumped, collided cards (u >= 16).
                    var d = HumanLibrary.GetData(HumanLibrary.Heads, baked);
                    var v = new Vector3[d.V.Length];
                    for (int i = 0; i < v.Length; i++) v[i] = d.V[i] - origin;
                    var m = new Mesh { name = baked };
                    m.indexFormat = v.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                    m.vertices = v; m.normals = d.N; m.uv = d.UV;
                    m.uv2 = new Vector2[v.Length];          // explicit zero border/hanging channel (see HumanLibrary.Personal)
                    m.SetTriangles(d.Groups[0], 0);
                    m.RecalculateBounds();
                    m.RecalculateTangents();
                    m.UploadMeshData(false);
                    return m;
                });
            return HumanLibrary.Cached(HumanLibrary.Heads + "/" + entry + "#cards", () =>
            {
                var d = HumanLibrary.GetData(HumanLibrary.Heads, entry);
                var tris = d.Groups[0];
                // Area-weighted sampling, deterministic per style.
                int nt = tris.Length / 3;
                var cum = new float[nt];
                float total = 0f;
                for (int t = 0; t < nt; t++)
                {
                    var a = d.V[tris[t * 3]]; var b2 = d.V[tris[t * 3 + 1]]; var c = d.V[tris[t * 3 + 2]];
                    total += Vector3.Cross(b2 - a, c - a).magnitude * 0.5f;
                    cum[t] = total;
                }
                int count = cs == CardStyle.Long ? 260 : cs == CardStyle.Fuzz ? 300 : 190;
                uint rng = (uint)(entry.GetHashCode() | 1);
                float R() { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return (rng & 0xFFFFFF) / 16777216f; }
                var bld = new B();
                for (int k = 0; k < count; k++)
                {
                    float pick = R() * total;
                    int lo = 0, hi = nt - 1;
                    while (lo < hi) { int mid = (lo + hi) / 2; if (cum[mid] < pick) lo = mid + 1; else hi = mid; }
                    int i0 = tris[lo * 3], i1 = tris[lo * 3 + 1], i2 = tris[lo * 3 + 2];
                    float u = R(), v = R();
                    if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                    var p = d.V[i0] + (d.V[i1] - d.V[i0]) * u + (d.V[i2] - d.V[i0]) * v - origin;
                    var n = (d.N[i0] + (d.N[i1] - d.N[i0]) * u + (d.N[i2] - d.N[i0]) * v).normalized;
                    // Keep the face clear: no cards on the forehead/face side below the hairline.
                    // (eye-relative: the old head had its joint 8.6 cm below and 7.6 cm behind the eyes)
                    bool front = p.z > eyeRel.z - 0.046f && p.y < eyeRel.y + 0.089f;
                    if (front && p.y < eyeRel.y + 0.059f) continue;
                    if ((p - Crown).magnitude < 0.03f) continue;
                    if (front && Mathf.Abs(p.x) < 0.035f) continue;
                    var dir = p - Crown; dir -= n * Vector3.Dot(dir, n);
                    if (dir.sqrMagnitude < 1e-6f) dir = Vector3.Cross(n, Vector3.right);
                    dir.Normalize();
                    float len, wid;
                    switch (cs)
                    {
                        case CardStyle.Long: len = Mathf.Lerp(0.05f, 0.13f, R()); wid = Mathf.Lerp(0.012f, 0.022f, R()); break;
                        case CardStyle.Fuzz: len = Mathf.Lerp(0.008f, 0.018f, R()); wid = Mathf.Lerp(0.012f, 0.02f, R()); dir = (dir * 0.4f + n).normalized; break;
                        default: len = Mathf.Lerp(0.02f, 0.045f, R()); wid = Mathf.Lerp(0.01f, 0.016f, R()); break;
                    }
                    if (p.z > -0.01f && dir.z > 0.1f)
                    {
                        // Front half: hair is parted and swept to the sides and back, not combed onto the face.
                        dir.z = 0.1f;
                        dir.x += Mathf.Sign(p.x + 1e-4f) * 0.7f;
                        dir -= n * Vector3.Dot(dir, n); dir.Normalize();
                    }
                    if (front)
                    {
                        // Hairline: short wisps swept back and to the side, never over the eyes.
                        len *= 0.3f;
                        dir = (dir + new Vector3(Mathf.Sign(p.x + 1e-4f) * 0.8f, 0.3f, -0.5f)).normalized;
                        dir -= n * Vector3.Dot(dir, n); dir.Normalize();
                    }
                    // Below the shell's lowest point long cards would hang in the air: keep them on it.
                    var side = Vector3.Cross(n, dir).normalized;
                    int segs = cs == CardStyle.Long ? 3 : cs == CardStyle.Fuzz ? 1 : 2;
                    var pos = p - n * 0.0015f;
                    var t = dir;
                    float clump = Mathf.Floor(R() * 4f) * 0.25f;
                    int baseIdx = bld.V.Count;
                    for (int sgi = 0; sgi <= segs; sgi++)
                    {
                        float f = sgi / (float)segs;
                        float w = wid * Mathf.Lerp(1f, 0.55f, f);
                        var nn = Vector3.Cross(t, side).normalized;
                        if (Vector3.Dot(nn, n) < 0f) nn = -nn;
                        bld.Add(pos - side * w * 0.5f, nn, new Vector2(clump, f));
                        bld.Add(pos + side * w * 0.5f, nn, new Vector2(clump + 0.25f, f));
                        if (sgi < segs)
                        {
                            // Lift slightly off the shell, then droop with gravity (not for fuzz).
                            var step = t * (len / segs) + n * (cs == CardStyle.Fuzz ? 0f : 0.0025f);
                            pos += step;
                            // Never hang in front of the face.
                            if (pos.z > eyeRel.z - 0.041f && pos.y < eyeRel.y + 0.064f) pos = new Vector3(pos.x, eyeRel.y + 0.064f, pos.z);
                            if (cs != CardStyle.Fuzz && !front) t = (t + Vector3.down * 0.35f).normalized;
                        }
                    }
                    for (int sgi = 0; sgi < segs; sgi++)
                    {
                        int a = baseIdx + sgi * 2;
                        bld.Quad(a, a + 2, a + 3, a + 1);
                    }
                }
                return bld.Make(entry + "#cards", false);
            });
        }

        /// <summary>How much of each hair vertex (character space) follows the spring bone behind the head.</summary>
        public static System.Func<Vector3, float> HairSpring(HairStyle s)
        {
            switch (s)
            {
                case HairStyle.Long: case HairStyle.Braids: case HairStyle.Locs:
                    { float e = eyeY; return p => Smooth01(e + 0.009f, e - 0.18f, p.y); }
                case HairStyle.Bob:
                    { float e = eyeY; return p => Smooth01(e + 0.02f, e - 0.08f, p.y) * 0.55f; }
                case HairStyle.Ponytail:
                    { float e = eyeY, zc = crownWorldZ; return p => Smooth01(e + 0.05f, e - 0.02f, p.y) * Smooth01(zc - 0.05f, zc - 0.085f, p.z); }
                default:
                    return null;
            }
        }

        static float crownWorldZ = -0.035f;

        static float Smooth01(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>A hair shell (or its cards, `cards` != null in head-joint space) as a skinned mesh
        /// on the head bone plus the hair spring bone.</summary>
        public static Mesh SkinnedHair(string entry, HumanLibrary.Skeleton skel, HairStyle style, Mesh cards, Vector3 origin)
        {
            string key = HumanLibrary.Heads + "/" + entry + (cards != null ? "#cards" : "") + "#skinned" + skel.GetHashCode();
            return HumanLibrary.Cached(key, () =>
            {
                Vector3[] v; Vector3[] n; Vector2[] uv; int[] tris;
                if (cards != null)
                {
                    v = cards.vertices; n = cards.normals; uv = cards.uv; tris = cards.triangles;
                    for (int i = 0; i < v.Length; i++) v[i] += origin;
                }
                else
                {
                    var d = HumanLibrary.GetData(HumanLibrary.Heads, entry);
                    v = d.V; n = d.N; uv = d.UV;
                    var all = new List<int>();
                    foreach (var g in d.Groups) all.AddRange(g);
                    tris = all.ToArray();
                }
                int head = skel["head"], spring = skel["hairSpring"];
                var fn = HairSpring(style);
                var w = new BoneWeight[v.Length];
                for (int i = 0; i < v.Length; i++)
                    w[i] = HumanLibrary.AddInfluence(new BoneWeight { boneIndex0 = head, weight0 = 1f }, spring, fn != null ? fn(v[i]) : 0f);
                var m = new Mesh { name = entry + "#skinned" };
                m.indexFormat = v.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
                if (cards == null) m.uv2 = HumanLibrary.BorderFade(HumanLibrary.GetData(HumanLibrary.Heads, entry), 0.014f);
                else m.uv2 = new Vector2[v.Length];
                m.boneWeights = w;
                m.bindposes = skel.BindPoses;
                m.SetTriangles(tris, 0);
                m.RecalculateBounds();
                if (cards != null) m.RecalculateTangents();     // strand direction = the cards' v
                else m.SetTangents(CrownTangents(v, n, Crown + origin));
                m.UploadMeshData(false);
                return m;
            });
        }

        /// <summary>Round 7: per-vertex strand directions for a skinned hair shell - away from the crown (given in the
        /// mesh's own bind space), along the surface. Skinning carries them with the head and the hair spring, so the
        /// shader no longer works the direction out in object space (a skinned mesh's object space is not the head's:
        /// the crown it used sat far below the head, the direction went degenerate on top of the head and lit a pale
        /// highlight patch on the crown of long hair).</summary>
        static Vector4[] CrownTangents(Vector3[] v, Vector3[] n, Vector3 crown)
        {
            var t = new Vector4[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var nn = n[i].sqrMagnitude > 1e-12f ? n[i].normalized : Vector3.up;
                var d = v[i] - crown;
                var dir = d - nn * Vector3.Dot(d, nn);
                if (dir.sqrMagnitude < 1e-6f) { dir = Vector3.back - nn * Vector3.Dot(Vector3.back, nn); }      // the whorl itself
                if (dir.sqrMagnitude < 1e-10f) dir = Vector3.right;
                dir.Normalize();
                t[i] = new Vector4(dir.x, dir.y, dir.z, 1f);
            }
            return t;
        }

        /// <summary>A phone (dark glass slab with a thin frame), in hand-bone space.</summary>
        public static Mesh Phone()
        {
            return HumanLibrary.Cached("people/phone", () =>
            {
                var b = new B();
                SoftBox(b, Vector3.zero, new Vector3(0.036f, 0.0045f, 0.075f), Quaternion.identity, 0.2f, 10);
                return b.Make("phone");
            });
        }

        // ------------------------------------------------------------ accessories

        /// <summary>Radius of the outermost surface around the torso axis at height y and angle a
        /// (radians, 0 = +z front, +pi/2 = +x), from bind-space vertices.</summary>
        sealed class Surface
        {
            readonly List<Vector3> pts = new List<Vector3>();
            public void Add(Vector3[] v) => pts.AddRange(v);

            public float Radius(float y, float ang, float cz, float band = 0.025f, float spread = 0.35f)
            {
                float best = 0f;
                foreach (var p in pts)
                {
                    if (Mathf.Abs(p.y - y) > band) continue;
                    float dx = p.x, dz = p.z - cz;
                    if (Mathf.Abs(dx) > 0.3f) continue;
                    float a = Mathf.Atan2(dx, dz);
                    if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, ang * Mathf.Rad2Deg)) > spread * Mathf.Rad2Deg) continue;
                    float r = Mathf.Sqrt(dx * dx + dz * dz);
                    if (r > best) best = r;
                }
                return best;
            }

            public float MinZ(float y0, float y1, float halfX)
            {
                float z = 0f;
                foreach (var p in pts) if (p.y > y0 && p.y < y1 && Mathf.Abs(p.x) < halfX) z = Mathf.Min(z, p.z);
                return z;
            }

            public float MaxZ(float y0, float y1, float halfX)
            {
                float z = -1f;
                foreach (var p in pts) if (p.y > y0 && p.y < y1 && Mathf.Abs(p.x) < halfX) z = Mathf.Max(z, p.z);
                return z;
            }
        }

        static Surface Torso(string file, string[] entries)
        {
            // Torso only: vertices skinned mostly to arm/hand bones (sleeves, arms) are left out,
            // so straps and chains hug the chest, not the arms hanging beside it.
            var s = new Surface();
            var skel = HumanLibrary.GetSkeleton(int.Parse(file.Substring(file.IndexOf("_b") + 2, 1)), int.Parse(file.Substring(file.IndexOf("_f") + 2, 1)));
            var arm = new HashSet<int>();
            for (int i = 0; i < skel.Names.Length; i++)
            {
                string n = skel.Names[i];
                if (n.StartsWith("upperArm") || n.StartsWith("forearm") || n.StartsWith("hand") || n.StartsWith("thumb") || n.StartsWith("index") || n.StartsWith("middle") || n.StartsWith("ring") || n.StartsWith("pinky")) arm.Add(i);
            }
            void AddData(HumanLibrary.MeshData d)
            {
                var keep = new List<Vector3>();
                for (int i = 0; i < d.V.Length; i++)
                {
                    if (d.Weights != null)
                    {
                        var w = d.Weights[i];
                        float a = (arm.Contains(w.boneIndex0) ? w.weight0 : 0f) + (arm.Contains(w.boneIndex1) ? w.weight1 : 0f) + (arm.Contains(w.boneIndex2) ? w.weight2 : 0f) + (arm.Contains(w.boneIndex3) ? w.weight3 : 0f);
                        if (a > 0.3f) continue;
                    }
                    keep.Add(d.V[i]);
                }
                s.Add(keep.ToArray());
            }
            AddData(HumanLibrary.GetData(file, "body_hi"));
            foreach (var e in entries) if (e != null && HumanLibrary.Has(file, e)) AddData(HumanLibrary.GetData(file, e));
            return s;
        }

        /// <summary>A chain resting round the base of the neck, over whatever the person wears
        /// (chest-bone space: subtract the chest joint).</summary>
        public static Mesh Chain(string file, string[] clothes, Vector3 chestJoint, bool thick)
        {
            string key = file + "/chain:" + string.Join(",", clothes) + (thick ? ":t" : ":f");
            return HumanLibrary.Cached(key, () =>
            {
                var surf = Torso(file, clothes);
                var path = new List<Vector3>();
                const int n = 40;
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.PI * 2f * i / n;                 // 0 front
                    float front = Mathf.Max(0f, Mathf.Cos(a));
                    float y = 1.452f - 0.045f * front * front - 0.008f * front;
                    float cz = -0.012f;
                    float r = surf.Radius(y, a, cz, 0.012f, 0.2f);
                    if (r < 0.05f) r = 0.07f;
                    r += thick ? 0.0045f : 0.003f;
                    path.Add(new Vector3(Mathf.Sin(a) * r, y, cz + Mathf.Cos(a) * r) - chestJoint);
                }
                var b = new B();
                Tube(b, path, thick ? 0.0028f : 0.0013f, 5, true, 60f);
                return b.Make("chain");
            });
        }

        /// <summary>A watch on the left wrist (forearm-bone space).</summary>
        public static Mesh Watch(HumanLibrary.Skeleton skel, bool sporty)
        {
            string key = "watch:" + skel.GetHashCode() + (sporty ? ":s" : ":c");
            return HumanLibrary.Cached(key, () =>
            {
                var fa = skel.Bind[skel["forearmL"]];
                var hd = skel.Bind[skel["handL"]];
                var axis = (hd - fa).normalized;
                var c = Vector3.Lerp(fa, hd, 0.86f) - fa;
                // Wrist cross-section: wider front-to-back than side-to-side in this rest pose.
                var up = Vector3.forward;
                var side = Vector3.Cross(axis, up).normalized;
                up = Vector3.Cross(side, axis).normalized;
                var b = new B();
                var ring = new List<Vector3>();
                const int n = 24;
                float rx = 0.0285f, ry = 0.0235f;
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.PI * 2f * i / n;
                    ring.Add(c + side * Mathf.Cos(a) * rx + up * Mathf.Sin(a) * ry);
                }
                Tube(b, ring, sporty ? 0.0045f : 0.0032f, 6, true, 30f);
                // The case on the back of the wrist (the outward side).
                var outDir = -side;
                var caseC = c + outDir * (rx + 0.004f);
                var rot = Quaternion.LookRotation(axis, outDir);
                Ellipsoid(b, caseC, new Vector3(sporty ? 0.019f : 0.017f, sporty ? 0.0055f : 0.0045f, sporty ? 0.021f : 0.019f), rot, 16, 8);
                return b.Make("watch");
            });
        }

        /// <summary>Hoops or studs at both ear lobes (head-joint space).</summary>
        public static Mesh Earrings(int frame, Vector3 headJoint, bool hoops)
        {
            return HumanLibrary.Cached("earrings:" + frame + (hoops ? ":h" : ":s"), () =>
            {
                var anc = HumanLibrary.Anchors(frame);
                var b = new B();
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    // The lobe: the lowest point of the ear (from the head's anchors).
                    Vector3 lobe = s == 0 ? anc.LobeL : anc.LobeR;
                    lobe += new Vector3(side * 0.001f, 0.003f, 0f);
                    if (hoops)
                    {
                        var ring = new List<Vector3>();
                        const int n = 20;
                        float r = 0.0085f;
                        for (int i = 0; i < n; i++)
                        {
                            float a = Mathf.PI * 2f * i / n;
                            ring.Add(lobe + new Vector3(side * 0.0015f, -r + Mathf.Cos(a) * r, Mathf.Sin(a) * r) - headJoint);
                        }
                        Tube(b, ring, 0.0009f, 5, true, 40f);
                    }
                    else Ellipsoid(b, lobe + new Vector3(side * 0.0018f, -0.002f, 0f) - headJoint, new Vector3(0.0022f, 0.0022f, 0.0022f), Quaternion.identity, 8, 5);
                }
                return b.Make("earrings");
            });
        }

        /// <summary>A soft pack on the back with two shoulder straps (chest-bone space).</summary>
        public static Mesh Backpack(string file, string[] clothes, Vector3 chestJoint)
        {
            return HumanLibrary.Cached(file + "/backpack:" + string.Join(",", clothes), () =>
            {
                var surf = Torso(file, clothes);
                float back = surf.MinZ(1.05f, 1.42f, 0.14f);
                var b = new B();
                var c = new Vector3(0f, 1.22f, back - 0.07f);
                SoftBox(b, c - chestJoint, new Vector3(0.14f, 0.19f, 0.07f), Quaternion.Euler(-6f, 0f, 0f), 0.35f, 12);
                // Front pocket.
                SoftBox(b, c + new Vector3(0f, -0.07f, -0.065f) - chestJoint, new Vector3(0.1f, 0.08f, 0.025f), Quaternion.identity, 0.4f, 8);
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    var path = new List<Vector3>();
                    // Over the shoulder (top of pack -> trapezius -> chest -> down to the pack's bottom corner).
                    for (int i = 0; i <= 16; i++)
                    {
                        float t = i / 16f;
                        float a = Mathf.Lerp(Mathf.PI * 0.98f, Mathf.PI * 0.12f, t) * side;   // angle round the torso, back -> front
                        float y = t < 0.35f ? Mathf.Lerp(1.38f, 1.455f, t / 0.35f) : Mathf.Lerp(1.455f, 1.17f, (t - 0.35f) / 0.65f);
                        float x0 = side * Mathf.Lerp(0.085f, 0.12f, Mathf.Clamp01((t - 0.3f) * 2f));
                        float r = surf.Radius(y, a, -0.01f, 0.015f, 0.18f);
                        if (r < 0.05f) r = 0.12f;
                        var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                        var p = new Vector3(0f, y, -0.01f) + dir * (r + 0.006f);
                        p.x = Mathf.Lerp(p.x, x0, 0.55f);
                        path.Add(p - chestJoint);
                    }
                    Tube(b, path, 0.006f, 6, false, 20f);
                }
                return b.Make("backpack");
            });
        }

        /// <summary>A small crossbody bag on the left hip with its strap over the right shoulder
        /// (chest-bone space; the bag body is separate so it can swing - see BagBody).</summary>
        public static Mesh CrossStrap(string file, string[] clothes, Vector3 chestJoint)
        {
            return HumanLibrary.Cached(file + "/crossstrap:" + string.Join(",", clothes), () =>
            {
                var surf = Torso(file, clothes);
                var path = new List<Vector3>();
                // From the left hip, diagonally up the front to the right shoulder, down the back.
                for (int i = 0; i <= 28; i++)
                {
                    float t = i / 28f;
                    float a, y;
                    if (t < 0.55f) { float u = t / 0.55f; a = Mathf.Lerp(-1.25f, 0.95f, u); y = Mathf.Lerp(1.0f, 1.43f, u * u * 0.4f + u * 0.6f); }
                    else { float u = (t - 0.55f) / 0.45f; a = Mathf.Lerp(0.95f, Mathf.PI * 1.0f + 0.9f, u); y = Mathf.Lerp(1.43f, 1.0f, u); }
                    float r = surf.Radius(y, a, -0.005f, 0.02f, 0.2f);
                    if (r < 0.05f) r = 0.13f;
                    path.Add(new Vector3(Mathf.Sin(a) * (r + 0.011f), y, -0.005f + Mathf.Cos(a) * (r + 0.011f)) - chestJoint);
                }
                SmoothOut(path, chestJoint);
                var b = new B();
                Tube(b, path, 0.0045f, 5, false, 20f);
                return b.Make("crossstrap");
            });
        }

        /// <summary>The crossbody bag itself, centred on its strap anchor (for the spring joint).</summary>
        public static Mesh BagBody()
        {
            return HumanLibrary.Cached("bagbody", () =>
            {
                var b = new B();
                SoftBox(b, new Vector3(0f, -0.06f, 0f), new Vector3(0.025f, 0.065f, 0.095f), Quaternion.identity, 0.3f, 10);
                SoftBox(b, new Vector3(0.022f, -0.03f, 0f), new Vector3(0.006f, 0.035f, 0.09f), Quaternion.identity, 0.35f, 8);   // flap
                return b.Make("bag");
            });
        }

        // ------------------------------------------------------------ contact shadow

        public static Mesh Blob()
        {
            return HumanLibrary.Cached("people/blob", () =>
            {
                var b = new B();
                b.Add(new Vector3(-0.5f, 0, -0.5f), Vector3.up, new Vector2(0, 0));
                b.Add(new Vector3(-0.5f, 0, 0.5f), Vector3.up, new Vector2(0, 1));
                b.Add(new Vector3(0.5f, 0, 0.5f), Vector3.up, new Vector2(1, 1));
                b.Add(new Vector3(0.5f, 0, -0.5f), Vector3.up, new Vector2(1, 0));
                b.Quad(0, 1, 2, 3);
                return b.Make("blob", false);
            });
        }
    }
}
