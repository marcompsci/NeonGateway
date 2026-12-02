using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>One weapon's 3D model: a shared mesh with four sub-meshes (metal, body, accent, glow) and the points
    /// the hands and attachments use, all in the weapon's space (metres; origin at the firing hand's grip, +Z down the
    /// barrel, +Y up).</summary>
    public sealed class WeaponModel
    {
        public WeaponID Id;
        public Mesh Mesh;
        public Material[] Mats;
        /// <summary>Where the round leaves (muzzle flash, tracers).</summary>
        public Vector3 Muzzle;
        /// <summary>Where the other hand holds it (fore-end, or the grip's other side for a pistol).</summary>
        public Vector3 Support;
        /// <summary>Top rail (scope), under the fore-end (grip), the magazine well, the barrel end (suppressor).</summary>
        public Vector3 Rail, Under, MagWell;
        public float Length;
    }

    /// <summary>
    /// Round 9: every weapon built in code, low-poly but with real detail, the same way the vehicles and props are:
    /// chamfered prisms (so edges catch the light), cylinders and tapers composed per family - pistols (slide, frame,
    /// angled grip, trigger guard, sights), revolvers (barrel with an under-lug, fluted cylinder, hammer, curved grip),
    /// SMGs and machine pistols, pump and auto shotguns (tube magazine, fore-end), carbines and battle rifles (receiver,
    /// vented handguard, curved magazine, rail, stock), the lever rifle, the marksman rifles (fixed scope, bipod) and
    /// melee (a taped bat, a lug wrench). The rare variants have their own finishes (gilded, smoke grey, frost white,
    /// engraved ember, pearl and violet). Attachments (scope, grip, extended mag, suppressor) are separate shared meshes
    /// placed at the model's points. Built once per weapon on first use and shared.
    /// </summary>
    public static class WeaponMeshes
    {
        static readonly Dictionary<WeaponID, WeaponModel> cache = new Dictionary<WeaponID, WeaponModel>();
        static readonly Dictionary<int, Mesh> attachCache = new Dictionary<int, Mesh>();

        public static WeaponModel Get(WeaponID w)
        {
            if (cache.TryGetValue(w, out var m)) return m;
            m = Build(w);
            cache[w] = m;
            return m;
        }

        public static int BuiltCount => cache.Count;

        // ---- materials (shared, keyed)

        static Material[] Palette(WeaponID w)
        {
            Material metal = Mats.Lit("w.metal", new Color(0.11f, 0.115f, 0.125f), 0.55f, 0.75f);
            Material polymer = Mats.Lit("w.polymer", new Color(0.07f, 0.07f, 0.075f), 0.28f);
            Material wood = Mats.Lit("w.wood", new Color(0.36f, 0.2f, 0.1f), 0.42f);
            Material steel = Mats.Lit("w.steel", new Color(0.55f, 0.56f, 0.58f), 0.7f, 0.9f);
            Material glow = Mats.Glow("w.glow", new Color(0.2f, 1f, 0.6f), new Color(0.3f, 2.2f, 1.1f));
            switch (w)
            {
                case WeaponID.Bat: return new[] { Mats.Lit("w.bat.cap", new Color(0.15f, 0.15f, 0.16f), 0.3f), Mats.Lit("w.bat.wood", new Color(0.72f, 0.55f, 0.34f), 0.45f), Mats.Lit("w.bat.tape", new Color(0.05f, 0.05f, 0.06f), 0.15f), glow };
                case WeaponID.TireIron: return new[] { steel, Mats.Lit("w.iron", new Color(0.2f, 0.2f, 0.21f), 0.4f, 0.8f), Mats.Lit("w.iron.rust", new Color(0.38f, 0.2f, 0.1f), 0.2f, 0.3f), glow };
                case WeaponID.Rifle: return new[] { metal, wood, steel, glow };
                case WeaponID.Shotgun: return new[] { metal, wood, steel, glow };
                case WeaponID.Revolver: return new[] { Mats.Lit("w.blued", new Color(0.08f, 0.09f, 0.12f), 0.68f, 0.85f), wood, steel, glow };
                case WeaponID.MarksmanRifle: return new[] { metal, Mats.Lit("w.olive", new Color(0.24f, 0.25f, 0.2f), 0.3f), steel, Mats.Glow("w.lens", new Color(0.3f, 0.5f, 0.9f), new Color(0.4f, 0.8f, 1.6f)) };
                case WeaponID.Carbine: return new[] { metal, Mats.Lit("w.tan", new Color(0.55f, 0.47f, 0.34f), 0.3f), steel, glow };
                // Rares: their own finishes.
                case WeaponID.Dawnbreaker: return new[] { Mats.Lit("w.gilt", new Color(0.95f, 0.74f, 0.3f), 0.85f, 1f), Mats.Lit("w.ivory", new Color(0.92f, 0.88f, 0.8f), 0.55f), Mats.Lit("w.mirror", new Color(0.9f, 0.9f, 0.92f), 0.95f, 1f), glow };
                case WeaponID.Wraith: return new[] { Mats.Lit("w.smoke", new Color(0.3f, 0.32f, 0.35f), 0.5f, 0.7f), Mats.Lit("w.smoke.body", new Color(0.16f, 0.17f, 0.19f), 0.3f), Mats.Lit("w.smoke.accent", new Color(0.55f, 0.6f, 0.66f), 0.6f, 0.8f), Mats.Glow("w.wraith.glow", new Color(0.6f, 0.8f, 1f), new Color(0.8f, 1.4f, 2.4f)) };
                case WeaponID.Frostline: return new[] { Mats.Lit("w.frost.metal", new Color(0.62f, 0.68f, 0.74f), 0.65f, 0.85f), Mats.Lit("w.frost", new Color(0.9f, 0.94f, 0.97f), 0.4f), Mats.Lit("w.frost.blue", new Color(0.4f, 0.65f, 0.85f), 0.6f, 0.5f), Mats.Glow("w.frost.lens", new Color(0.5f, 0.8f, 1f), new Color(0.6f, 1.3f, 2f)) };
                case WeaponID.Cinderhorn: return new[] { Mats.Lit("w.char", new Color(0.12f, 0.1f, 0.09f), 0.45f, 0.7f), Mats.Lit("w.ember.wood", new Color(0.3f, 0.12f, 0.06f), 0.45f), Mats.Lit("w.ember", new Color(1f, 0.45f, 0.12f), 0.6f, 0.8f), Mats.Glow("w.ember.glow", new Color(1f, 0.5f, 0.15f), new Color(2.2f, 0.8f, 0.2f)) };
                case WeaponID.Starling: return new[] { Mats.Lit("w.pearl.metal", new Color(0.82f, 0.8f, 0.86f), 0.7f, 0.8f), Mats.Lit("w.pearl", new Color(0.95f, 0.94f, 0.97f), 0.6f), Mats.Lit("w.violet", new Color(0.55f, 0.35f, 0.95f), 0.6f, 0.4f), Mats.Glow("w.violet.glow", new Color(0.7f, 0.5f, 1f), new Color(1.4f, 0.8f, 2.6f)) };
                default: return new[] { metal, polymer, steel, glow };
            }
        }

        // ---- the kit

        sealed class Kit
        {
            public readonly List<Vector3> V = new List<Vector3>(2048);
            public readonly List<Vector3> N = new List<Vector3>(2048);
            public readonly List<int>[] T = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            /// <summary>Extrudes a closed 2D section (XY, counter-clockwise) from z0 to z1 through `m`, scaling the
            /// section at each end (tapers), with flat end caps. Hard edges where the section turns sharply.</summary>
            public void Prism(Vector2[] sec, float z0, float z1, Matrix4x4 m, int sub, float s0 = 1f, float s1 = 1f, bool caps = true)
            {
                int n = sec.Length;
                var tris = T[sub];
                // Side: one quad per edge, own vertices (flat-ish shading per facet; chamfers give the highlights).
                for (int i = 0; i < n; i++)
                {
                    var a = sec[i]; var b = sec[(i + 1) % n];
                    var e = b - a;
                    var nn = new Vector3(e.y, -e.x, 0f).normalized;
                    var nw = m.MultiplyVector(nn).normalized;
                    int bi = V.Count;
                    V.Add(m.MultiplyPoint3x4(new Vector3(a.x * s0, a.y * s0, z0)));
                    V.Add(m.MultiplyPoint3x4(new Vector3(b.x * s0, b.y * s0, z0)));
                    V.Add(m.MultiplyPoint3x4(new Vector3(b.x * s1, b.y * s1, z1)));
                    V.Add(m.MultiplyPoint3x4(new Vector3(a.x * s1, a.y * s1, z1)));
                    for (int k = 0; k < 4; k++) N.Add(nw);
                    tris.Add(bi); tris.Add(bi + 1); tris.Add(bi + 2);
                    tris.Add(bi); tris.Add(bi + 2); tris.Add(bi + 3);
                }
                if (!caps) return;
                for (int end = 0; end < 2; end++)
                {
                    float z = end == 0 ? z0 : z1, s = end == 0 ? s0 : s1;
                    var nw = m.MultiplyVector(end == 0 ? Vector3.back : Vector3.forward).normalized;
                    int bi = V.Count;
                    for (int i = 0; i < n; i++) { V.Add(m.MultiplyPoint3x4(new Vector3(sec[i].x * s, sec[i].y * s, z))); N.Add(nw); }
                    for (int i = 1; i < n - 1; i++)
                    {
                        if (end == 0) { tris.Add(bi); tris.Add(bi + i + 1); tris.Add(bi + i); }
                        else { tris.Add(bi); tris.Add(bi + i); tris.Add(bi + i + 1); }
                    }
                }
            }

            /// <summary>A chamfered box (width x, height y, length z) centred at `c`, optionally pitched about X.</summary>
            public void Box(Vector3 c, Vector3 size, int sub, float chamfer = 0.15f, float pitch = 0f, float yaw = 0f, float roll = 0f)
            {
                float hx = size.x * 0.5f, hy = size.y * 0.5f;
                float k = Mathf.Min(hx, hy) * Mathf.Clamp01(chamfer) * 2f;
                Vector2[] sec = k <= 0.0005f
                    ? new[] { new Vector2(hx, -hy), new Vector2(hx, hy), new Vector2(-hx, hy), new Vector2(-hx, -hy) }
                    : new[]
                    {
                        new Vector2(hx, -hy + k), new Vector2(hx, hy - k), new Vector2(hx - k, hy), new Vector2(-hx + k, hy),
                        new Vector2(-hx, hy - k), new Vector2(-hx, -hy + k), new Vector2(-hx + k, -hy), new Vector2(hx - k, -hy),
                    };
                var m = Matrix4x4.TRS(c, Quaternion.Euler(pitch, yaw, roll), Vector3.one);
                Prism(sec, -size.z * 0.5f, size.z * 0.5f, m, sub);
            }

            /// <summary>A cylinder along +Z from `start`, pitched/yawed; r1 &lt; 0 means the same radius at the far end.</summary>
            public void Cyl(Vector3 start, float r0, float len, int sides, int sub, float r1 = -1f, float pitch = 0f, float yaw = 0f, bool caps = true)
            {
                var sec = Circle(sides, r0);
                var m = Matrix4x4.TRS(start, Quaternion.Euler(pitch, yaw, 0f), Vector3.one);
                Prism(sec, 0f, len, m, sub, 1f, r1 < 0 ? 1f : r1 / r0, caps);
            }

            /// <summary>A grip or magazine: a box hanging down from `top`, raked back by `rake` degrees.</summary>
            public void Hang(Vector3 top, Vector3 size, float rake, int sub, float chamfer = 0.3f)
            {
                var rot = Quaternion.Euler(90f + rake, 0f, 0f);   // +Z of the prism points down, raked back by `rake`
                var c = top + rot * new Vector3(0f, 0f, size.y * 0.5f);
                float hx = size.x * 0.5f, hz = size.z * 0.5f, k = Mathf.Min(hx, hz) * chamfer * 2f;
                var sec = new[]
                {
                    new Vector2(hx, -hz + k), new Vector2(hx, hz - k), new Vector2(hx - k, hz), new Vector2(-hx + k, hz),
                    new Vector2(-hx, hz - k), new Vector2(-hx, -hz + k), new Vector2(-hx + k, -hz), new Vector2(hx - k, -hz),
                };
                var m = Matrix4x4.TRS(c, rot, Vector3.one);
                Prism(sec, -size.y * 0.5f, size.y * 0.5f, m, sub);
            }

            /// <summary>A thin loop (trigger guard, lever): a ring of small boxes in the YZ plane.</summary>
            public void Loop(Vector3 c, float ry, float rz, float thick, int segs, float from, float to, int sub)
            {
                for (int i = 0; i < segs; i++)
                {
                    float a0 = Mathf.Lerp(from, to, i / (float)segs), a1 = Mathf.Lerp(from, to, (i + 1) / (float)segs);
                    var p0 = c + new Vector3(0f, Mathf.Sin(a0) * ry, Mathf.Cos(a0) * rz);
                    var p1 = c + new Vector3(0f, Mathf.Sin(a1) * ry, Mathf.Cos(a1) * rz);
                    var d = p1 - p0;
                    var rot = Quaternion.LookRotation(d.normalized, Vector3.right);
                    var sec = new[] { new Vector2(thick, -thick * 0.5f), new Vector2(thick, thick * 0.5f), new Vector2(-thick, thick * 0.5f), new Vector2(-thick, -thick * 0.5f) };
                    Prism(sec, 0f, d.magnitude, Matrix4x4.TRS(p0, rot, Vector3.one), sub);
                }
            }

            public Mesh Bake(string name)
            {
                var mesh = new Mesh { name = name };
                if (V.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(V);
                mesh.SetNormals(N);
                mesh.subMeshCount = 4;
                for (int s = 0; s < 4; s++) mesh.SetTriangles(T[s], s);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        static Vector2[] Circle(int sides, float r)
        {
            var c = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                c[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            }
            return c;
        }

        const int Metal = 0, Body = 1, Accent = 2, Glow = 3;

        // ---- families

        static WeaponModel Build(WeaponID w)
        {
            var k = new Kit();
            var m = new WeaponModel { Id = w };
            switch (Arms.Info(w).Class)
            {
                case WeaponClass.Melee: if (w == WeaponID.Bat) Bat(k, m); else TireIron(k, m); break;
                case WeaponClass.Pistol: Pistol(k, m, w); break;
                case WeaponClass.Revolver: Revolver(k, m, w == WeaponID.Dawnbreaker); break;
                case WeaponClass.Smg: if (w == WeaponID.Smg) Smg(k, m); else Pistol(k, m, w); break;
                case WeaponClass.Shotgun: Shotgun(k, m, w); break;
                case WeaponClass.Rifle: if (w == WeaponID.Rifle) LeverRifle(k, m); else Rifle(k, m, w); break;
                default: Marksman(k, m, w == WeaponID.Frostline); break;
            }
            m.Mesh = k.Bake("weapon/" + w.RawValue());
            m.Mats = Palette(w);
            m.Length = m.Muzzle.z;
            return m;
        }

        static void Pistol(Kit k, WeaponModel m, WeaponID w)
        {
            bool compact = w == WeaponID.CompactPistol, heavy = w == WeaponID.HeavyPistol, mp = w == WeaponID.MachinePistol, wraith = w == WeaponID.Wraith;
            float len = compact ? 0.15f : heavy ? 0.21f : mp || wraith ? 0.2f : 0.18f;
            float sw = heavy ? 0.03f : 0.026f, sh = heavy ? 0.034f : 0.03f;
            float y = 0.045f;
            // Slide with serrations at the back, the frame under it, the dust cover and rail.
            k.Box(new Vector3(0f, y, len * 0.5f - 0.035f), new Vector3(sw, sh, len), Metal, 0.22f);
            for (int i = 0; i < 5; i++) k.Box(new Vector3(0f, y, -0.025f + i * 0.007f), new Vector3(sw + 0.002f, sh * 0.7f, 0.003f), Body, 0f);
            k.Box(new Vector3(0f, y - sh * 0.62f, len * 0.42f - 0.03f), new Vector3(sw * 0.92f, sh * 0.5f, len * 0.82f), Body, 0.25f);
            k.Box(new Vector3(0f, y - sh * 0.95f, len * 0.6f - 0.02f), new Vector3(sw * 0.7f, 0.006f, len * 0.4f), Body, 0f);
            // Barrel crown, sights (glow dots), ejection port.
            k.Cyl(new Vector3(0f, y + 0.003f, len - 0.036f), 0.0075f, 0.012f, 10, Accent);
            k.Box(new Vector3(0f, y + sh * 0.58f, len - 0.045f), new Vector3(0.005f, 0.008f, 0.006f), Metal, 0f);
            k.Box(new Vector3(0f, y + sh * 0.58f, -0.025f), new Vector3(0.014f, 0.008f, 0.006f), Metal, 0f);
            k.Box(new Vector3(0f, y + sh * 0.62f, len - 0.045f), new Vector3(0.003f, 0.003f, 0.003f), Glow, 0f);
            k.Box(new Vector3(0.0131f, y + 0.004f, len * 0.3f), new Vector3(0.001f, 0.012f, 0.03f), Accent, 0f);
            // Grip (raked), with a beavertail and texture panels; the magazine base.
            float gl = compact ? 0.075f : 0.09f;
            k.Hang(new Vector3(0f, y - sh * 0.5f, -0.012f), new Vector3(sw * 1.05f, gl, 0.034f), 18f, Body, 0.35f);
            k.Hang(new Vector3(0.0005f, y - sh * 0.7f, -0.012f), new Vector3(sw * 1.12f, gl * 0.7f, 0.024f), 18f, Metal, 0.4f);
            k.Box(new Vector3(0f, y - sh * 0.2f, -0.032f), new Vector3(sw * 0.9f, 0.01f, 0.012f), Body, 0.3f);
            // Trigger guard and trigger.
            k.Loop(new Vector3(0f, y - sh * 0.9f, 0.012f), 0.016f, 0.022f, 0.0035f, 7, Mathf.PI * 1.05f, Mathf.PI * 1.95f, Body);
            k.Box(new Vector3(0f, y - sh * 1.05f, 0.006f), new Vector3(0.004f, 0.016f, 0.004f), Metal, 0f, -15f);
            k.Box(new Vector3(0f, y + sh * 0.2f, -0.042f), new Vector3(0.008f, 0.012f, 0.008f), Metal, 0.2f, 20f);   // hammer
            Vector3 muzzle = new Vector3(0f, y + 0.003f, len - 0.024f);
            if (mp || wraith)
            {
                // Long magazine, a folding fore-grip lug and (Wraith) an integral suppressor.
                k.Hang(new Vector3(0f, y - sh * 0.5f - gl * 0.9f, -0.018f), new Vector3(sw * 0.9f, 0.08f, 0.024f), 18f, Metal, 0.25f);
                k.Box(new Vector3(0f, y - sh * 1.1f, len * 0.62f), new Vector3(0.012f, 0.03f, 0.014f), Body, 0.3f, 10f);
                if (wraith)
                {
                    k.Cyl(muzzle, 0.017f, 0.13f, 14, Metal);
                    for (int i = 0; i < 4; i++) k.Cyl(muzzle + new Vector3(0f, 0f, 0.02f + i * 0.028f), 0.0178f, 0.004f, 14, Accent);
                    muzzle += new Vector3(0f, 0f, 0.13f);
                }
            }
            m.Muzzle = muzzle;
            m.Support = new Vector3(-0.026f, -0.04f, 0.0f);
            m.Rail = new Vector3(0f, y + sh * 0.6f, len * 0.3f);
            m.Under = new Vector3(0f, y - sh, len * 0.6f);
            m.MagWell = new Vector3(0f, y - sh, -0.015f);
        }

        static void Revolver(Kit k, WeaponModel m, bool gilded)
        {
            float y = 0.05f;
            // Barrel with a full under-lug and a ribbed top, the frame, the fluted cylinder, hammer, curved grip.
            k.Cyl(new Vector3(0f, y + 0.006f, 0.05f), 0.0095f, 0.2f, 12, Metal);
            k.Box(new Vector3(0f, y - 0.006f, 0.15f), new Vector3(0.016f, 0.016f, 0.2f), Metal, 0.3f);
            k.Box(new Vector3(0f, y + 0.017f, 0.15f), new Vector3(0.008f, 0.005f, 0.2f), Accent, 0.2f);
            k.Box(new Vector3(0f, y + 0.002f, 0.0f), new Vector3(0.02f, 0.045f, 0.07f), Metal, 0.2f);
            k.Cyl(new Vector3(0f, y + 0.002f, 0.003f), 0.02f, 0.042f, 12, gilded ? Accent : Metal);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f + Mathf.PI / 6f;
                k.Box(new Vector3(Mathf.Cos(a) * 0.019f, y + 0.002f + Mathf.Sin(a) * 0.019f, 0.024f), new Vector3(0.006f, 0.006f, 0.03f), Body, 0.4f, 0f, 0f, a * Mathf.Rad2Deg);
            }
            k.Box(new Vector3(0f, y + 0.026f, -0.04f), new Vector3(0.008f, 0.016f, 0.014f), Metal, 0.2f, 30f);
            k.Hang(new Vector3(0f, y - 0.015f, -0.035f), new Vector3(0.024f, 0.1f, 0.036f), 24f, Body, 0.5f);
            k.Hang(new Vector3(0f, y - 0.02f, -0.06f), new Vector3(0.026f, 0.045f, 0.012f), 34f, Accent, 0.4f);
            k.Loop(new Vector3(0f, y - 0.02f, 0.006f), 0.016f, 0.022f, 0.0035f, 7, Mathf.PI * 1.05f, Mathf.PI * 1.95f, Metal);
            k.Box(new Vector3(0f, y + 0.02f, 0.245f), new Vector3(0.004f, 0.008f, 0.01f), Glow, 0f);
            if (gilded)
                for (int i = 0; i < 3; i++) k.Cyl(new Vector3(0f, y + 0.006f, 0.08f + i * 0.05f), 0.0102f, 0.004f, 12, Body);
            m.Muzzle = new Vector3(0f, y + 0.006f, 0.25f);
            m.Support = new Vector3(-0.026f, -0.045f, 0.0f);
            m.Rail = new Vector3(0f, y + 0.02f, 0.12f);
            m.Under = new Vector3(0f, y - 0.02f, 0.15f);
            m.MagWell = new Vector3(0f, y, 0.01f);
        }

        /// <summary>Rifle-family receiver, rail, handguard with vents, barrel, magazine, grip and stock.</summary>
        static void Long(Kit k, float recv, float guard, float barrel, float magLen, float magCurve, bool woodStock, bool tube, float stockLen, int stockStyle)
        {
            float y = 0.06f;
            // Receiver (upper and lower), the rail on top with its slots, the charging handle.
            k.Box(new Vector3(0f, y + 0.012f, recv * 0.35f), new Vector3(0.034f, 0.036f, recv), Metal, 0.18f);
            k.Box(new Vector3(0f, y - 0.018f, recv * 0.25f), new Vector3(0.03f, 0.03f, recv * 0.8f), Body, 0.2f);
            k.Box(new Vector3(0f, y + 0.034f, recv * 0.35f + guard * 0.3f), new Vector3(0.02f, 0.007f, recv + guard * 0.6f), Metal, 0.1f);
            int slots = Mathf.RoundToInt((recv + guard * 0.6f) / 0.012f);
            for (int i = 0; i < slots; i++) k.Box(new Vector3(0f, y + 0.0385f, recv * 0.35f - (recv + guard * 0.6f) * 0.5f + i * 0.012f + 0.006f), new Vector3(0.021f, 0.002f, 0.004f), Metal, 0f);
            k.Box(new Vector3(0.019f, y + 0.012f, recv * 0.15f), new Vector3(0.008f, 0.01f, 0.03f), Accent, 0.3f);
            k.Box(new Vector3(0.0172f, y + 0.012f, recv * 0.45f), new Vector3(0.001f, 0.014f, 0.04f), Accent, 0f);   // ejection port
            // Handguard with vent slots, the barrel and its muzzle device.
            float g0 = recv * 0.85f;
            k.Box(new Vector3(0f, y + 0.006f, g0 + guard * 0.5f), new Vector3(0.036f, 0.04f, guard), Body, 0.3f);
            int vents = Mathf.Max(2, Mathf.RoundToInt(guard / 0.03f));
            for (int i = 0; i < vents; i++)
                for (int s = -1; s <= 1; s += 2)
                    k.Box(new Vector3(s * 0.0182f, y + 0.008f, g0 + 0.02f + i * (guard - 0.04f) / Mathf.Max(1, vents - 1)), new Vector3(0.002f, 0.014f, 0.012f), Metal, 0f);
            float b0 = g0 + guard;
            k.Cyl(new Vector3(0f, y + 0.008f, b0 - 0.01f), 0.009f, barrel, 10, Metal);
            k.Cyl(new Vector3(0f, y + 0.008f, b0 + barrel - 0.03f), 0.012f, 0.04f, 8, Accent);
            k.Box(new Vector3(0f, y + 0.03f, b0 - 0.02f), new Vector3(0.006f, 0.022f, 0.01f), Metal, 0f);   // front sight post
            k.Box(new Vector3(0f, y + 0.044f, b0 - 0.02f), new Vector3(0.003f, 0.003f, 0.003f), Glow, 0f);
            if (tube) k.Cyl(new Vector3(0f, y - 0.02f, g0), 0.011f, guard + barrel * 0.6f, 10, Metal);
            // Magazine: straight or curved (two raked segments).
            if (magLen > 0f)
            {
                k.Hang(new Vector3(0f, y - 0.03f, recv * 0.45f), new Vector3(0.024f, magLen * 0.55f, 0.034f), -4f, Metal, 0.25f);
                k.Hang(new Vector3(0f, y - 0.03f - magLen * 0.52f, recv * 0.45f + magLen * 0.04f), new Vector3(0.0235f, magLen * 0.5f, 0.033f), -4f - magCurve, Metal, 0.25f);
            }
            // Pistol grip, trigger guard and trigger.
            k.Hang(new Vector3(0f, y - 0.028f, 0.0f), new Vector3(0.028f, 0.085f, 0.034f), 20f, Body, 0.35f);
            k.Loop(new Vector3(0f, y - 0.035f, 0.035f), 0.016f, 0.026f, 0.0035f, 7, Mathf.PI * 1.05f, Mathf.PI * 1.95f, Body);
            k.Box(new Vector3(0f, y - 0.045f, 0.03f), new Vector3(0.004f, 0.016f, 0.004f), Metal, 0f, -15f);
            // Stock: 0 skeleton, 1 solid polymer, 2 wooden (sculpted), 3 thumbhole.
            float s0 = -0.02f;
            switch (stockStyle)
            {
                case 0:
                    k.Box(new Vector3(0f, y + 0.012f, s0 - stockLen * 0.5f), new Vector3(0.008f, 0.008f, stockLen), Metal, 0.3f);
                    k.Box(new Vector3(0f, y - 0.025f, s0 - stockLen * 0.5f), new Vector3(0.008f, 0.008f, stockLen), Metal, 0.3f, -8f);
                    k.Box(new Vector3(0f, y - 0.01f, s0 - stockLen), new Vector3(0.03f, 0.075f, 0.014f), Body, 0.3f);
                    break;
                case 1:
                    k.Box(new Vector3(0f, y + 0.008f, s0 - 0.04f), new Vector3(0.022f, 0.024f, 0.08f), Metal, 0.3f);
                    k.Cyl(new Vector3(0f, y + 0.008f, s0 - stockLen), 0.014f, stockLen * 0.6f, 8, Metal);
                    k.Box(new Vector3(0f, y - 0.005f, s0 - stockLen * 0.7f), new Vector3(0.036f, 0.07f, stockLen * 0.6f), Body, 0.3f, 4f);
                    k.Box(new Vector3(0f, y - 0.005f, s0 - stockLen - 0.004f), new Vector3(0.038f, 0.08f, 0.012f), Metal, 0.4f);
                    break;
                case 2:
                    k.Prism(new[] { new Vector2(0.018f, -0.03f), new Vector2(0.018f, 0.02f), new Vector2(-0.018f, 0.02f), new Vector2(-0.018f, -0.03f) },
                            s0 - stockLen, s0, Matrix4x4.TRS(new Vector3(0f, y, 0f), Quaternion.Euler(6f, 0f, 0f), Vector3.one), Body, 1.35f, 0.85f);
                    k.Box(new Vector3(0f, y - 0.008f, s0 - stockLen - 0.004f), new Vector3(0.026f, 0.085f, 0.01f), Metal, 0.3f, 6f);
                    break;
                default:
                    k.Prism(new[] { new Vector2(0.02f, -0.045f), new Vector2(0.02f, 0.025f), new Vector2(-0.02f, 0.025f), new Vector2(-0.02f, -0.045f) },
                            s0 - stockLen, s0, Matrix4x4.TRS(new Vector3(0f, y, 0f), Quaternion.identity, Vector3.one), Body, 1.2f, 0.9f);
                    k.Box(new Vector3(0f, y + 0.032f, s0 - stockLen * 0.45f), new Vector3(0.024f, 0.014f, stockLen * 0.5f), Body, 0.45f);   // cheek riser
                    k.Box(new Vector3(0f, y - 0.03f, s0 - stockLen * 0.35f), new Vector3(0.012f, 0.04f, 0.05f), Metal, 0.3f);              // thumbhole web
                    break;
            }
        }

        static void Smg(Kit k, WeaponModel m)
        {
            Long(k, 0.16f, 0.1f, 0.06f, 0.14f, 0f, false, false, 0.2f, 0);
            m.Muzzle = new Vector3(0f, 0.068f, 0.136f + 0.1f + 0.06f);
            m.Support = new Vector3(0f, 0.0f, 0.2f);
            m.Rail = new Vector3(0f, 0.098f, 0.08f);
            m.Under = new Vector3(0f, 0.04f, 0.2f);
            m.MagWell = new Vector3(0f, 0.03f, 0.07f);
        }

        static void Rifle(Kit k, WeaponModel m, WeaponID w)
        {
            bool battle = w == WeaponID.BattleRifle, starling = w == WeaponID.Starling;
            float recv = battle ? 0.22f : 0.2f, guard = battle ? 0.26f : starling ? 0.2f : 0.22f, barrel = battle ? 0.2f : 0.14f;
            Long(k, recv, guard, barrel, battle ? 0.13f : 0.17f, battle ? 4f : 14f, false, false, battle ? 0.27f : 0.24f, battle ? 1 : 0);
            if (starling)
            {
                // Pearl body with violet inlays along the handguard and a short integrated sight.
                for (int i = 0; i < 3; i++) k.Box(new Vector3(0.0185f, 0.062f, recv * 0.85f + 0.04f + i * 0.06f), new Vector3(0.0015f, 0.008f, 0.04f), Accent, 0f);
                k.Box(new Vector3(0f, 0.11f, recv * 0.35f), new Vector3(0.022f, 0.03f, 0.05f), Accent, 0.4f);
                k.Box(new Vector3(0f, 0.11f, recv * 0.35f + 0.026f), new Vector3(0.016f, 0.018f, 0.002f), Glow, 0f);
            }
            float b0 = recv * 0.85f + guard;
            m.Muzzle = new Vector3(0f, 0.068f, b0 + barrel);
            m.Support = new Vector3(0f, 0.035f, recv * 0.85f + guard * 0.55f);
            m.Rail = new Vector3(0f, 0.098f, recv * 0.35f);
            m.Under = new Vector3(0f, 0.04f, recv * 0.85f + guard * 0.5f);
            m.MagWell = new Vector3(0f, 0.03f, recv * 0.45f);
        }

        static void LeverRifle(Kit k, WeaponModel m)
        {
            float y = 0.06f;
            // Wooden fore-end and stock, a round barrel over a tube magazine, the lever loop, a saddle ring.
            k.Box(new Vector3(0f, y, 0.06f), new Vector3(0.03f, 0.05f, 0.16f), Metal, 0.2f);
            k.Cyl(new Vector3(0f, y + 0.014f, 0.12f), 0.01f, 0.56f, 12, Metal);
            k.Cyl(new Vector3(0f, y - 0.006f, 0.12f), 0.009f, 0.46f, 10, Metal);
            k.Box(new Vector3(0f, y - 0.004f, 0.26f), new Vector3(0.034f, 0.032f, 0.2f), Body, 0.4f);
            k.Box(new Vector3(0f, y + 0.03f, 0.66f), new Vector3(0.005f, 0.014f, 0.008f), Metal, 0f);
            k.Box(new Vector3(0f, y + 0.038f, 0.66f), new Vector3(0.003f, 0.003f, 0.003f), Glow, 0f);
            k.Loop(new Vector3(0f, y - 0.05f, 0.01f), 0.03f, 0.05f, 0.004f, 9, Mathf.PI * 1.0f, Mathf.PI * 2.0f, Metal);
            k.Hang(new Vector3(0f, y - 0.02f, -0.01f), new Vector3(0.026f, 0.06f, 0.034f), 30f, Body, 0.5f);
            k.Prism(new[] { new Vector2(0.018f, -0.035f), new Vector2(0.018f, 0.018f), new Vector2(-0.018f, 0.018f), new Vector2(-0.018f, -0.035f) },
                    -0.34f, -0.03f, Matrix4x4.TRS(new Vector3(0f, y - 0.01f, 0f), Quaternion.Euler(7f, 0f, 0f), Vector3.one), Body, 1.45f, 0.8f);
            k.Box(new Vector3(0f, y - 0.02f, -0.345f), new Vector3(0.028f, 0.1f, 0.012f), Metal, 0.3f, 7f);
            k.Cyl(new Vector3(0.019f, y + 0.0f, 0.0f), 0.008f, 0.003f, 10, Accent, -1f, 0f, 90f);
            m.Muzzle = new Vector3(0f, y + 0.014f, 0.68f);
            m.Support = new Vector3(0f, y - 0.02f, 0.28f);
            m.Rail = new Vector3(0f, y + 0.03f, 0.08f);
            m.Under = new Vector3(0f, y - 0.03f, 0.28f);
            m.MagWell = new Vector3(0f, y - 0.006f, 0.3f);
        }

        static void Shotgun(Kit k, WeaponModel m, WeaponID w)
        {
            bool auto = w == WeaponID.AutoShotgun, cinder = w == WeaponID.Cinderhorn;
            float y = 0.06f;
            k.Box(new Vector3(0f, y + 0.004f, 0.05f), new Vector3(0.036f, 0.056f, 0.2f), Metal, 0.2f);
            k.Cyl(new Vector3(0f, y + 0.018f, 0.15f), 0.0125f, 0.46f, 12, Metal);
            k.Box(new Vector3(0f, y + 0.032f, 0.38f), new Vector3(0.006f, 0.004f, 0.46f), Metal, 0f);   // vent rib
            k.Box(new Vector3(0f, y + 0.037f, 0.6f), new Vector3(0.004f, 0.004f, 0.004f), Glow, 0f);
            if (auto)
            {
                // Box magazine, a full handguard, a pistol grip and a fixed polymer stock.
                k.Box(new Vector3(0f, y + 0.008f, 0.28f), new Vector3(0.04f, 0.044f, 0.18f), Body, 0.3f);
                k.Hang(new Vector3(0f, y - 0.026f, 0.08f), new Vector3(0.03f, 0.1f, 0.06f), -4f, Metal, 0.2f);
                k.Hang(new Vector3(0f, y - 0.026f, -0.01f), new Vector3(0.028f, 0.085f, 0.034f), 18f, Body, 0.35f);
                k.Box(new Vector3(0f, y + 0.04f, 0.08f), new Vector3(0.02f, 0.007f, 0.16f), Metal, 0.1f);
                k.Box(new Vector3(0f, y - 0.002f, -0.17f), new Vector3(0.036f, 0.07f, 0.24f), Body, 0.3f, 3f);
                k.Box(new Vector3(0f, y - 0.004f, -0.29f), new Vector3(0.038f, 0.08f, 0.014f), Metal, 0.4f);
            }
            else
            {
                // Tube magazine with a sliding pump, a wooden stock with a grip wrist.
                k.Cyl(new Vector3(0f, y - 0.008f, 0.15f), 0.011f, 0.4f, 10, Metal);
                k.Box(new Vector3(0f, y - 0.006f, 0.32f), new Vector3(0.038f, 0.036f, 0.16f), Body, 0.45f);
                for (int i = 0; i < 6; i++) k.Box(new Vector3(0f, y - 0.006f, 0.255f + i * 0.026f), new Vector3(0.039f, 0.037f, 0.004f), Metal, 0.45f);
                k.Hang(new Vector3(0f, y - 0.022f, -0.02f), new Vector3(0.028f, 0.06f, 0.036f), 40f, Body, 0.5f);
                k.Prism(new[] { new Vector2(0.019f, -0.04f), new Vector2(0.019f, 0.016f), new Vector2(-0.019f, 0.016f), new Vector2(-0.019f, -0.04f) },
                        -0.34f, -0.04f, Matrix4x4.TRS(new Vector3(0f, y - 0.006f, 0f), Quaternion.Euler(8f, 0f, 0f), Vector3.one), Body, 1.5f, 0.85f);
                k.Box(new Vector3(0f, y - 0.02f, -0.345f), new Vector3(0.03f, 0.105f, 0.014f), Metal, 0.35f, 8f);
            }
            k.Loop(new Vector3(0f, y - 0.03f, 0.03f), 0.016f, 0.026f, 0.0035f, 7, Mathf.PI * 1.05f, Mathf.PI * 1.95f, Metal);
            if (cinder)
            {
                // Engraved ember bands on the receiver and the barrel, a glowing ember inlay.
                for (int i = 0; i < 4; i++) k.Box(new Vector3(0f, y + 0.004f, -0.02f + i * 0.045f), new Vector3(0.0372f, 0.058f, 0.006f), Accent, 0.2f);
                for (int i = 0; i < 3; i++) k.Cyl(new Vector3(0f, y + 0.018f, 0.3f + i * 0.1f), 0.0133f, 0.006f, 12, Accent);
                k.Box(new Vector3(0.0185f, y + 0.004f, 0.06f), new Vector3(0.001f, 0.02f, 0.08f), Glow, 0f);
            }
            m.Muzzle = new Vector3(0f, y + 0.018f, 0.61f);
            m.Support = new Vector3(0f, y - 0.026f, 0.32f);
            m.Rail = new Vector3(0f, y + 0.04f, 0.06f);
            m.Under = new Vector3(0f, y - 0.03f, 0.3f);
            m.MagWell = new Vector3(0f, y - 0.03f, 0.08f);
        }

        static void Marksman(Kit k, WeaponModel m, bool frost)
        {
            Long(k, 0.24f, 0.28f, 0.34f, 0.08f, 0f, false, false, 0.3f, 3);
            float y = 0.06f;
            // A fixed long scope with turrets and lens glow, and a folded bipod under the handguard.
            Scope(k, new Vector3(0f, y + 0.07f, 0.12f), 0.3f, 0.02f);
            k.Box(new Vector3(-0.012f, y - 0.02f, 0.48f), new Vector3(0.006f, 0.006f, 0.14f), Metal, 0.3f, -4f);
            k.Box(new Vector3(0.012f, y - 0.02f, 0.48f), new Vector3(0.006f, 0.006f, 0.14f), Metal, 0.3f, -4f);
            if (frost)
                for (int i = 0; i < 4; i++) k.Box(new Vector3(0.0185f, y + 0.008f, 0.24f + i * 0.06f), new Vector3(0.0015f, 0.01f, 0.03f), Accent, 0f);
            float b0 = 0.24f * 0.85f + 0.28f;
            m.Muzzle = new Vector3(0f, 0.068f, b0 + 0.34f);
            m.Support = new Vector3(0f, 0.035f, 0.24f * 0.85f + 0.28f * 0.5f);
            m.Rail = new Vector3(0f, 0.098f, 0.09f);
            m.Under = new Vector3(0f, 0.04f, 0.32f);
            m.MagWell = new Vector3(0f, 0.03f, 0.11f);
        }

        static void Scope(Kit k, Vector3 at, float len, float r)
        {
            k.Cyl(at + new Vector3(0f, 0f, -len * 0.5f), r * 1.35f, len * 0.22f, 14, 0, r);
            k.Cyl(at + new Vector3(0f, 0f, -len * 0.28f), r, len * 0.56f, 14, 0);
            k.Cyl(at + new Vector3(0f, 0f, len * 0.28f), r, len * 0.22f, 14, 0, r * 1.45f);
            k.Cyl(at + new Vector3(0f, r * 0.9f, 0f), r * 0.45f, r * 0.7f, 10, 2, -1f, -90f);
            k.Cyl(at + new Vector3(r * 0.9f, 0f, 0f), r * 0.45f, r * 0.7f, 10, 2, -1f, 0f, 90f);
            k.Cyl(at + new Vector3(0f, 0f, len * 0.5f - 0.002f), r * 1.3f, 0.003f, 14, 3);
            k.Cyl(at + new Vector3(0f, 0f, -len * 0.5f - 0.001f), r * 1.2f, 0.002f, 14, 3);
            k.Box(at + new Vector3(0f, -r * 1.3f, -len * 0.2f), new Vector3(0.016f, r * 1.2f, 0.016f), 0, 0.2f);
            k.Box(at + new Vector3(0f, -r * 1.3f, len * 0.2f), new Vector3(0.016f, r * 1.2f, 0.016f), 0, 0.2f);
        }

        static void Bat(Kit k, WeaponModel m)
        {
            // Knob, a taped handle, a long taper to the barrel and a rounded end cap. Held at the handle.
            k.Cyl(new Vector3(0f, 0f, -0.1f), 0.024f, 0.014f, 14, Metal, 0.02f);
            k.Cyl(new Vector3(0f, 0f, -0.086f), 0.0145f, 0.24f, 14, Accent, 0.016f);
            k.Cyl(new Vector3(0f, 0f, 0.154f), 0.016f, 0.36f, 14, Body, 0.033f);
            k.Cyl(new Vector3(0f, 0f, 0.514f), 0.033f, 0.2f, 14, Body, 0.034f);
            k.Cyl(new Vector3(0f, 0f, 0.714f), 0.034f, 0.025f, 14, Body, 0.022f);
            k.Cyl(new Vector3(0f, 0f, 0.739f), 0.022f, 0.008f, 14, Metal, 0.01f);
            m.Muzzle = new Vector3(0f, 0f, 0.74f);
            m.Support = new Vector3(0f, 0f, -0.05f);
            m.Rail = m.Under = m.MagWell = Vector3.zero;
        }

        static void TireIron(Kit k, WeaponModel m)
        {
            // An L-shaped lug wrench: a long bar with a bent socket end and a flattened pry tip.
            k.Cyl(new Vector3(0f, 0f, -0.08f), 0.011f, 0.48f, 10, Body);
            k.Box(new Vector3(0f, 0.035f, 0.40f), new Vector3(0.022f, 0.09f, 0.022f), Body, 0.3f);
            k.Cyl(new Vector3(0f, 0.08f, 0.40f), 0.016f, 0.03f, 6, Metal, -1f, -90f);
            k.Box(new Vector3(0f, -0.004f, -0.1f), new Vector3(0.026f, 0.006f, 0.04f), Metal, 0.2f, 8f);
            k.Cyl(new Vector3(0f, 0f, 0.1f), 0.0115f, 0.06f, 10, Accent);
            m.Muzzle = new Vector3(0f, 0.08f, 0.4f);
            m.Support = new Vector3(0f, 0f, 0.15f);
            m.Rail = m.Under = m.MagWell = Vector3.zero;
        }

        // ---- attachments

        public static Mesh AttachmentMesh(Attachment a, WeaponClass c)
        {
            int key = (int)a * 16 + (int)c;
            if (attachCache.TryGetValue(key, out var mesh)) return mesh;
            var k = new Kit();
            switch (a)
            {
                case Attachment.Scope:
                {
                    bool small = c == WeaponClass.Revolver || c == WeaponClass.Pistol || c == WeaponClass.Smg;
                    Scope(k, new Vector3(0f, small ? 0.03f : 0.035f, 0f), small ? 0.14f : 0.22f, small ? 0.014f : 0.018f);
                    k.Box(new Vector3(0f, 0.004f, 0f), new Vector3(0.02f, 0.008f, small ? 0.09f : 0.14f), 0, 0.2f);
                    break;
                }
                case Attachment.Grip:
                    k.Hang(new Vector3(0f, 0f, 0f), new Vector3(0.024f, 0.07f, 0.028f), -8f, 1, 0.45f);
                    k.Box(new Vector3(0f, -0.002f, 0f), new Vector3(0.02f, 0.006f, 0.04f), 0, 0.2f);
                    break;
                case Attachment.ExtendedMag:
                    k.Hang(new Vector3(0f, -0.01f, 0f), new Vector3(c == WeaponClass.Pistol ? 0.024f : 0.026f, c == WeaponClass.Pistol ? 0.06f : 0.1f, 0.03f), -6f, 0, 0.3f);
                    k.Hang(new Vector3(0f, -0.01f, 0f), new Vector3(0.028f, 0.012f, 0.034f), -6f, 2, 0.3f);
                    break;
                default:
                {
                    float r = c == WeaponClass.Pistol || c == WeaponClass.Revolver ? 0.015f : 0.019f;
                    k.Cyl(Vector3.zero, r, 0.17f, 14, 0);
                    for (int i = 0; i < 3; i++) k.Cyl(new Vector3(0f, 0f, 0.03f + i * 0.05f), r * 1.04f, 0.004f, 14, 2);
                    break;
                }
            }
            mesh = k.Bake("weapon/attach/" + a + "_" + c);
            attachCache[key] = mesh;
            return mesh;
        }

        public static Material[] AttachmentMats() => new[]
        {
            Mats.Lit("w.metal", new Color(0.11f, 0.115f, 0.125f), 0.55f, 0.75f),
            Mats.Lit("w.polymer", new Color(0.07f, 0.07f, 0.075f), 0.28f),
            Mats.Lit("w.steel", new Color(0.55f, 0.56f, 0.58f), 0.7f, 0.9f),
            Mats.Glow("w.lens", new Color(0.3f, 0.5f, 0.9f), new Color(0.4f, 0.8f, 1.6f)),
        };

        /// <summary>Where an attachment sits on a model (weapon space).</summary>
        public static Vector3 AttachPoint(WeaponModel m, Attachment a) =>
            a == Attachment.Scope ? m.Rail : a == Attachment.Grip ? m.Under : a == Attachment.ExtendedMag ? m.MagWell : m.Muzzle;

        /// <summary>Triangle count (cost report).</summary>
        public static int Triangles(WeaponID w)
        {
            var m = Get(w).Mesh;
            int n = 0;
            for (int s = 0; s < m.subMeshCount; s++) n += (int)m.GetIndexCount(s) / 3;
            return n;
        }
    }
}
