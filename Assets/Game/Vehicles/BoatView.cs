using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 7: the watercraft's shapes, built in code (original designs, no third-party assets): a sit-down jet ski
    /// (lofted hull, hood, saddle, handlebar) and a small open bow rider (lofted hull with a boot stripe, gunwales, a
    /// windscreen over a console, seats and an outboard). Local space: x right, y up, bow toward +z, the waterline at
    /// y = 0. The marina's moored fleet (CityRound7Coast) and the rented boat (BoatView) share these.
    /// </summary>
    public static class BoatShapes
    {
        public const float JetSkiLength = 3.2f, JetSkiBeam = 1.15f;
        public const float BoatLength = 5.8f, BoatBeam = 2.3f;

        /// <summary>Where the rider's hips go (local), and whether they straddle (jet ski) or sit (boat).</summary>
        public static Vector3 SeatLocal(VehicleID model) => model == VehicleID.JetSki ? new Vector3(0f, 0.93f, -0.3f) : new Vector3(0.48f, 0.78f, -0.35f);

        /// <summary>A V-bottomed hull lofted over `n` stations from the transom (t = 0) to the bow (t = 1): the bottom from
        /// the keel to the chine in `bottom`, the topsides from the chine to the sheer in `side`, a stripe band at the chine.</summary>
        static void Hull(MeshBuilder b, Matrix4x4 m, Material side, Material bottom, Material stripe, float len, float beam, float sheer, float keel, int n = 10)
        {
            Vector3 Keel(float t) => new Vector3(0f, -keel * (1f - 0.85f * t * t * t) + 0.02f, -len * 0.5f + t * len);
            float Half(float t) => beam * 0.5f * (t < 0.55f ? 0.93f + 0.07f * t / 0.55f : Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((t - 0.55f) / 0.45f, 2f))));
            float Sheer(float t) => sheer + 0.22f * sheer * t * t;
            Vector3 Chine(float t, float s) { var k = Keel(t); return new Vector3(s * Half(t) * 0.82f, Mathf.Lerp(k.y, Sheer(t), 0.32f), k.z); }
            Vector3 Strip(float t, float s) { var c = Chine(t, s); return new Vector3(s * Half(t) * 0.88f, c.y + 0.07f, c.z); }
            Vector3 Top(float t, float s) => new Vector3(s * Half(t), Sheer(t), Keel(t).z);
            for (int i = 0; i < n; i++)
            {
                float t0 = i / (float)n, t1 = (i + 1) / (float)n;
                foreach (float s in new[] { -1f, 1f })
                {
                    var outward = new Vector3(s, 0f, 0f);
                    PropKit.Q(b, m, bottom, Keel(t0), Keel(t1), Chine(t1, s), Chine(t0, s), outward + Vector3.down);
                    PropKit.Q(b, m, stripe, Chine(t0, s), Chine(t1, s), Strip(t1, s), Strip(t0, s), outward);
                    PropKit.Q(b, m, side, Strip(t0, s), Strip(t1, s), Top(t1, s), Top(t0, s), outward + Vector3.up * 0.2f);
                }
            }
            // The transom.
            foreach (float s in new[] { -1f, 1f })
            {
                PropKit.Q(b, m, bottom, Keel(0f), Chine(0f, s), Strip(0f, s), Keel(0f) + Vector3.up * 0.07f, Vector3.back);
                PropKit.Q(b, m, side, Keel(0f) + Vector3.up * 0.07f, Strip(0f, s), Top(0f, s), new Vector3(0f, Sheer(0f), Keel(0f).z), Vector3.back);
            }
        }

        static float SheerAt(float t, float sheer) => sheer + 0.22f * sheer * t * t;

        /// <summary>A deck over the hull at `y` (closed, from the transom to the bow point).</summary>
        static void Deck(MeshBuilder b, Matrix4x4 m, Material mat, float len, float beam, float sheer, int n = 10, float from = 0f)
        {
            float Half(float t) => beam * 0.5f * (t < 0.55f ? 0.93f + 0.07f * t / 0.55f : Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((t - 0.55f) / 0.45f, 2f))));
            for (int i = 0; i < n; i++)
            {
                float t0 = from + (1f - from) * i / n, t1 = from + (1f - from) * (i + 1) / n;
                float z0 = -len * 0.5f + t0 * len, z1 = -len * 0.5f + t1 * len;
                float y0 = SheerAt(t0, sheer), y1 = SheerAt(t1, sheer);
                PropKit.Q(b, m, mat, new Vector3(-Half(t0), y0, z0), new Vector3(Half(t0), y0, z0), new Vector3(Half(t1), y1, z1), new Vector3(-Half(t1), y1, z1), Vector3.up);
            }
        }

        public static void JetSki(MeshBuilder b, Matrix4x4 m, Material paint, Material accent, Material dark, Material trim)
        {
            const float L = JetSkiLength, B = JetSkiBeam, S = 0.32f, K = 0.24f;
            Hull(b, m, trim, dark, accent, L, B, S, K, 10);
            Deck(b, m, trim, L, B, S, 10);
            // The hood over the bow (paint), sloping up to the handlebar pod.
            PropKit.Q(b, m, paint, new Vector3(-0.5f, S + 0.02f, 0.25f), new Vector3(0.5f, S + 0.02f, 0.25f), new Vector3(0.28f, S + 0.36f, 0.55f), new Vector3(-0.28f, S + 0.36f, 0.55f), Vector3.up + Vector3.back);
            PropKit.Q(b, m, paint, new Vector3(-0.28f, S + 0.36f, 0.55f), new Vector3(0.28f, S + 0.36f, 0.55f), new Vector3(0.12f, S + 0.1f, 1.45f), new Vector3(-0.12f, S + 0.1f, 1.45f), Vector3.up + Vector3.forward * 0.3f);
            foreach (float s in new[] { -1f, 1f })
            {
                PropKit.Q(b, m, paint, new Vector3(s * 0.5f, S + 0.02f, 0.25f), new Vector3(s * 0.28f, S + 0.36f, 0.55f), new Vector3(s * 0.12f, S + 0.1f, 1.45f), new Vector3(s * 0.45f, S + 0.03f, 1.0f), new Vector3(s, 0.6f, 0f));
            }
            // The saddle (two tones), the steering pod and the bar, footwell rails, a stern step.
            PropKit.Box(b, m, dark, new Vector3(-0.24f, S, -1.05f), new Vector3(0.24f, S + 0.42f, 0.22f));
            PropKit.Box(b, m, accent, new Vector3(-0.25f, S + 0.42f, -1.0f), new Vector3(0.25f, S + 0.5f, 0.18f));
            PropKit.Box(b, m, dark, new Vector3(-0.16f, S + 0.36f, 0.42f), new Vector3(0.16f, S + 0.6f, 0.62f));
            PropKit.Bar(b, m, dark, new Vector3(-0.42f, S + 0.66f, 0.5f), new Vector3(0.42f, S + 0.66f, 0.5f), 0.022f, 6, null, true);
            PropKit.Bar(b, m, dark, new Vector3(0f, S + 0.5f, 0.56f), new Vector3(0f, S + 0.66f, 0.5f), 0.03f, 6);
            foreach (float s in new[] { -1f, 1f }) PropKit.Box(b, m, accent, new Vector3(s * 0.5f, S + 0.0f, -1.1f), new Vector3(s * 0.56f, S + 0.06f, 0.2f));
            PropKit.Box(b, m, dark, new Vector3(-0.4f, S - 0.2f, -1.72f), new Vector3(0.4f, S - 0.14f, -1.55f));
        }

        public static void Speedboat(MeshBuilder b, Matrix4x4 m, Material paint, Material stripe, Material white, Material dark, Material deck, Material glass, Material chrome)
        {
            const float L = BoatLength, B = BoatBeam, S = 0.62f, K = 0.42f;
            Hull(b, m, white, paint, stripe, L, B, S, K, 12);
            // An open cockpit: a floor inside, gunwales round it, a closed bow deck forward.
            float hw = B * 0.5f * 0.93f;
            PropKit.Box(b, m, deck, new Vector3(-hw + 0.12f, 0.12f, -L * 0.5f + 0.15f), new Vector3(hw - 0.12f, 0.16f, 1.2f));
            foreach (float s in new[] { -1f, 1f })
            {
                PropKit.Box(b, m, white, new Vector3(s * (hw - 0.14f), 0.16f, -L * 0.5f + 0.05f), new Vector3(s * hw, S + 0.03f, 1.25f));
                PropKit.Box(b, m, chrome, new Vector3(s * (hw - 0.02f), S + 0.03f, -L * 0.5f + 0.3f), new Vector3(s * (hw + 0.02f), S + 0.07f, 1.4f));
            }
            PropKit.Box(b, m, white, new Vector3(-hw, 0.16f, -L * 0.5f + 0.02f), new Vector3(hw, S + 0.05f, -L * 0.5f + 0.18f));
            // Bow deck: from the windscreen forward, rising to the bow.
            Deck(b, m, white, L, B, S, 8, (1.2f + L * 0.5f) / L);
            PropKit.Box(b, m, deck, new Vector3(-0.7f, S + 0.05f, 1.6f), new Vector3(0.7f, S + 0.07f, 2.1f));
            // Console with the wheel (starboard), a windscreen across the cockpit, seats, a stern bench.
            PropKit.Box(b, m, white, new Vector3(0.18f, 0.16f, 0.6f), new Vector3(0.85f, 0.98f, 1.15f));
            PropKit.Box(b, m, dark, new Vector3(0.22f, 0.98f, 0.62f), new Vector3(0.8f, 1.02f, 1.05f));
            PropKit.Bar(b, m, chrome, new Vector3(0.5f, 0.98f, 0.66f), new Vector3(0.5f, 1.08f, 0.55f), 0.02f, 6);
            PropKit.Cone(b, m, dark, new Vector3(0.5f, 0f, 0.54f), 0.17f, 0.17f, 1.07f, 1.1f, 12);
            PropKit.Q(b, m, glass, new Vector3(-hw + 0.1f, S + 0.05f, 1.2f), new Vector3(hw - 0.1f, S + 0.05f, 1.2f), new Vector3(hw - 0.25f, S + 0.48f, 0.98f), new Vector3(-hw + 0.25f, S + 0.48f, 0.98f), Vector3.forward + Vector3.up);
            PropKit.Bar(b, m, chrome, new Vector3(-hw + 0.25f, S + 0.48f, 0.98f), new Vector3(hw - 0.25f, S + 0.48f, 0.98f), 0.015f, 5);
            foreach (float x in new[] { -0.48f, 0.48f })
            {
                PropKit.Box(b, m, dark, new Vector3(x - 0.27f, 0.16f, -0.6f), new Vector3(x + 0.27f, 0.62f, -0.1f));
                PropKit.Box(b, m, dark, new Vector3(x - 0.27f, 0.62f, -0.62f), new Vector3(x + 0.27f, 1.05f, -0.5f));
            }
            PropKit.Box(b, m, dark, new Vector3(-hw + 0.15f, 0.16f, -L * 0.5f + 0.2f), new Vector3(hw - 0.15f, 0.58f, -L * 0.5f + 0.75f));
            // The outboard: a cowl over the transom, the leg and skeg down into the water.
            var cowl = new Vector3(0f, 0f, -L * 0.5f - 0.32f);
            PropKit.Box(b, m, dark, cowl + new Vector3(-0.26f, 0.45f, -0.3f), cowl + new Vector3(0.26f, 1.1f, 0.3f));
            PropKit.Box(b, m, white, cowl + new Vector3(-0.2f, 0.9f, -0.32f), cowl + new Vector3(0.2f, 1.12f, 0.12f));
            PropKit.Box(b, m, dark, cowl + new Vector3(-0.08f, -0.55f, -0.12f), cowl + new Vector3(0.08f, 0.45f, 0.12f));
            PropKit.Box(b, m, dark, cowl + new Vector3(-0.04f, -0.62f, -0.25f), cowl + new Vector3(0.04f, -0.5f, 0.2f));
        }
    }

    /// <summary>
    /// The player's rented jet ski or speedboat on the water: the hull riding the swell (Boat.Swell: heave, pitch and roll,
    /// the bow lifting as it planes), leaning into turns, with a fading foam wake behind it (one ribbon mesh) and a bow
    /// spray at speed. About 4-6 draw calls.
    /// </summary>
    public sealed class BoatView
    {
        /// <summary>The water surface (world y), as CityCoast draws it.</summary>
        public const float WaterLevel = -0.8f;

        public readonly VehicleID Model;
        public readonly GameObject Root;
        readonly Transform hull;
        readonly WakeTrail wake;
        readonly float seed;
        float lastYaw, yawRate, roll;
        bool posed;

        public float Length => Model == VehicleID.JetSki ? BoatShapes.JetSkiLength : BoatShapes.BoatLength;
        public bool Straddle => Model == VehicleID.JetSki;
        public int DrawCalls { get; private set; }

        public BoatView(VehicleID model, Color paint, Transform parent)
        {
            Model = model;
            Root = new GameObject(model == VehicleID.JetSki ? "Vehicle JetSki" : "Vehicle Speedboat");
            Root.transform.SetParent(parent, false);
            hull = new GameObject("Hull").transform;
            hull.SetParent(Root.transform, false);
            var b = new MeshBuilder();
            var m = Matrix4x4.identity;
            var paintMat = Mats.Paint(paint, 0.78f, 0.05f);
            var dark = Mats.Lit("boat.dark", new Color(0.07f, 0.075f, 0.085f), 0.45f);
            var white = Mats.Lit("boat.white", new Color(0.93f, 0.93f, 0.91f), 0.6f);
            if (model == VehicleID.JetSki)
                BoatShapes.JetSki(b, m, paintMat, Mats.Lit("boat.accent", new Color(0.95f, 0.95f, 0.95f), 0.55f), dark, white);
            else
                BoatShapes.Speedboat(b, m, paintMat, Mats.Lit("boat.stripe", new Color(0.08f, 0.16f, 0.32f), 0.55f), white, dark,
                                     Mats.Lit("boat.deck", new Color(0.55f, 0.56f, 0.55f), 0.2f), Mats.Clear("boat.glass", new Color(0.6f, 0.7f, 0.75f, 0.35f), 0.95f), PropKit.Steel);
            // Navigation lights: red to port, green to starboard at the bow, white at the stern (lit day and night).
            float len = Length, beamHalf = (model == VehicleID.JetSki ? BoatShapes.JetSkiBeam : BoatShapes.BoatBeam) * 0.3f, top = model == VehicleID.JetSki ? 0.45f : 0.75f;
            var red = Mats.Glow("boat.nav.red", new Color(1f, 0.1f, 0.1f), new Color(3f, 0.2f, 0.2f));
            var green = Mats.Glow("boat.nav.green", new Color(0.1f, 1f, 0.3f), new Color(0.2f, 3f, 0.6f));
            var stern = Mats.Glow("boat.nav.white", new Color(1f, 1f, 0.95f), new Color(3f, 3f, 2.8f));
            PropKit.Box(b, m, red, new Vector3(-beamHalf - 0.05f, top, len * 0.32f), new Vector3(-beamHalf + 0.05f, top + 0.08f, len * 0.32f + 0.1f));
            PropKit.Box(b, m, green, new Vector3(beamHalf - 0.05f, top, len * 0.32f), new Vector3(beamHalf + 0.05f, top + 0.08f, len * 0.32f + 0.1f));
            PropKit.Box(b, m, stern, new Vector3(-0.05f, top + 0.3f, -len * 0.45f), new Vector3(0.05f, top + 0.4f, -len * 0.45f + 0.1f));
            b.MergePlain(Mats.PlainCity());
            var go = b.Bake("Body", hull, true, true);
            DrawCalls = go.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
            wake = new WakeTrail(parent, model == VehicleID.JetSki ? 0.5f : 0.9f);
            DrawCalls += 1;
            seed = (float)(paint.r * 7.1 + paint.g * 3.3);
        }

        public Vector3 SeatWorld => hull.TransformPoint(BoatShapes.SeatLocal(Model));
        public Quaternion SeatRotation => hull.rotation;
        public Vector3 Position => Root.transform.position;
        public float Yaw => Root.transform.eulerAngles.y;

        /// <summary>Place the boat at `at` (x, z; y is the water) facing `yaw`, `speedFraction` of its top speed, its wake
        /// strength 0..1 and the time for the swell. `dt` 0 holds everything.</summary>
        public void Pose(Vector3 at, float yaw, float speedFraction, float wakeStrength, float time, float dt)
        {
            at.y = WaterLevel;
            if (!posed) { lastYaw = yaw; posed = true; }
            if (dt > 0f)
            {
                yawRate = Mathf.Lerp(yawRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, 1f - Mathf.Exp(-dt * 8f));
                lastYaw = yaw;
                // Lean into the turn (a jet ski leans harder), plus the swell.
                float lean = Mathf.Clamp(-yawRate * speedFraction * (Straddle ? 0.24f : 0.1f), -22f, 22f);
                roll = Mathf.Lerp(roll, lean, 1f - Mathf.Exp(-dt * 5f));
            }
            Boat.Swell(time, speedFraction, seed, out double heave, out double pitch, out double sroll);
            Root.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            hull.localPosition = new Vector3(0f, (float)heave + (Straddle ? 0.05f : 0.12f), 0f);
            hull.localRotation = Quaternion.Euler((float)pitch, 0f, roll + (float)sroll);
            var stern = Root.transform.TransformPoint(new Vector3(0f, 0f, -Length * 0.5f));
            wake.Tick(new Vector3(stern.x, WaterLevel + 0.04f, stern.z), Root.transform.right, wakeStrength, dt);
        }

        public void SetVisible(bool on)
        {
            if (Root.activeSelf != on) Root.SetActive(on);
            wake.SetVisible(on);
        }

        public int WakePoints => wake.Count;

        public void Destroy()
        {
            wake.Destroy();
            if (Application.isPlaying) UnityEngine.Object.Destroy(Root); else UnityEngine.Object.DestroyImmediate(Root);
        }
    }

    /// <summary>A foam ribbon on the water behind a boat: a point dropped every metre or so, each widening and fading over
    /// four seconds. Fixed arrays, one mesh rewritten per frame (no allocation), one draw.</summary>
    public sealed class WakeTrail
    {
        const int Max = 48;
        const float Life = 4f, Spacing = 1.1f;
        readonly Vector3[] pos = new Vector3[Max];
        readonly Vector3[] side = new Vector3[Max];
        readonly float[] age = new float[Max], strength = new float[Max];
        readonly Vector3[] verts = new Vector3[Max * 2];
        readonly Color32[] cols = new Color32[Max * 2];
        readonly Mesh mesh;
        readonly GameObject go;
        readonly float width;
        int head, count;

        public int Count => count;

        public WakeTrail(Transform parent, float width)
        {
            this.width = width;
            go = new GameObject("Wake");
            go.transform.SetParent(parent, false);
            mesh = new Mesh { name = "wake" };
            mesh.MarkDynamic();
            var tris = new int[(Max - 1) * 6];
            mesh.vertices = verts;
            mesh.colors32 = cols;
            mesh.triangles = tris;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = renderer = go.AddComponent<MeshRenderer>();
            mr.enabled = false;
            mr.sharedMaterial = Mats.Fx("r7.wake", new Color(1f, 1f, 1f, 1f));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        public void Tick(Vector3 stern, Vector3 right, float s, float dt)
        {
            for (int i = 0; i < count; i++) age[(head - 1 - i + Max) % Max] += dt;
            while (count > 0 && age[(head - count + Max) % Max] > Life) count--;
            int last = (head - 1 + Max) % Max;
            if (s > 0.05f && (count == 0 || (pos[last] - stern).sqrMagnitude > Spacing * Spacing))
            {
                pos[head] = stern; side[head] = right; age[head] = 0f; strength[head] = Mathf.Clamp01(s);
                head = (head + 1) % Max;
                count = Mathf.Min(Max, count + 1);
            }
            if (dt <= 0f && count > 0) return;
            if (renderer.enabled != count > 1) renderer.enabled = count > 1;
            var newest = count > 0 ? pos[(head - 1 + Max) % Max] : stern;
            // Oldest first: the ribbon from the far end to the stern.
            for (int k = 0; k < Max; k++)
            {
                if (k >= count) { verts[k * 2] = verts[k * 2 + 1] = newest; cols[k * 2] = cols[k * 2 + 1] = default; continue; }
                int i = (head - count + k + Max) % Max;
                float a = age[i] / Life;
                float w = width * (1f + a * 4f) * (0.5f + strength[i] * 0.5f);
                var p = pos[i];
                verts[k * 2] = p - side[i] * w;
                verts[k * 2 + 1] = p + side[i] * w;
                byte alpha = (byte)(Mathf.Clamp01((1f - a) * strength[i]) * 150f);
                cols[k * 2] = cols[k * 2 + 1] = new Color32(235, 245, 250, alpha);
            }
            mesh.vertices = verts;
            mesh.colors32 = cols;
            if (!trisSet && count > 1)
            {
                var tris = new int[(Max - 1) * 6];
                for (int k = 0; k < Max - 1; k++)
                {
                    int v = k * 2;
                    tris[k * 6] = v; tris[k * 6 + 1] = v + 2; tris[k * 6 + 2] = v + 1;
                    tris[k * 6 + 3] = v + 1; tris[k * 6 + 4] = v + 2; tris[k * 6 + 5] = v + 3;
                }
                mesh.triangles = tris;
                trisSet = true;
            }
            mesh.RecalculateBounds();
        }

        bool trisSet;
        readonly MeshRenderer renderer;

        public void SetVisible(bool on) { if (go.activeSelf != on) go.SetActive(on); }

        public void Destroy()
        {
            if (Application.isPlaying) { UnityEngine.Object.Destroy(go); UnityEngine.Object.Destroy(mesh); }
            else { UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }
}
