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
        public static Vector3 SeatLocal(VehicleID model) => model == VehicleID.JetSki ? new Vector3(0f, 0.93f, -0.3f) : new Vector3(0.48f, 0.76f, -0.06f);

        // Round 8: the controls the rider's hands hold (local, hull space).
        /// <summary>The jet ski's steering pivot (the bars turn about it) and the grips' half span.</summary>
        public static readonly Vector3 BarsPivot = new Vector3(0f, 0.92f, 0.5f);
        public const float BarsHalf = 0.4f;
        /// <summary>The speedboat's wheel: centre, the column axis (forward and down into the console), and its radius.</summary>
        public static readonly Vector3 HelmCentre = new Vector3(0.5f, 1.08f, 0.42f);
        public static readonly Vector3 HelmAxis = new Vector3(0f, -0.42f, 1f).normalized;
        public const float HelmRadius = 0.16f;
        /// <summary>Where the jet ski rider's feet go (the footwells either side of the saddle).</summary>
        public static readonly Vector3 FootwellL = new Vector3(-0.4f, 0.38f, -0.12f), FootwellR = new Vector3(0.4f, 0.38f, -0.12f);

        /// <summary>The jet ski's handlebar (its own part so it can turn): local to BarsPivot.</summary>
        public static void Bars(MeshBuilder b, Matrix4x4 m, Material dark, Material grip)
        {
            PropKit.Bar(b, m, dark, new Vector3(-BarsHalf, 0.06f, 0f), new Vector3(BarsHalf, 0.06f, 0f), 0.022f, 6, null, true);
            PropKit.Bar(b, m, dark, new Vector3(0f, -0.1f, 0.04f), new Vector3(0f, 0.06f, 0f), 0.03f, 6);
            foreach (float s in new[] { -1f, 1f })
                PropKit.Bar(b, m, grip, new Vector3(s * (BarsHalf - 0.12f), 0.06f, 0f), new Vector3(s * (BarsHalf + 0.01f), 0.06f, 0f), 0.03f, 8, null, true);
        }

        /// <summary>The speedboat's wheel (its own part so it can turn): a rim, three spokes and a hub, local to HelmCentre
        /// with the column along +z.</summary>
        public static void Helm(MeshBuilder b, Matrix4x4 m, Material dark, Material chrome)
        {
            const int N = 14;
            for (int i = 0; i < N; i++)
            {
                float a0 = i * Mathf.PI * 2f / N, a1 = (i + 1) * Mathf.PI * 2f / N;
                PropKit.Bar(b, m, dark, new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * HelmRadius, new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * HelmRadius, 0.016f, 5);
            }
            for (int i = 0; i < 3; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI * 2f / 3f;
                PropKit.Bar(b, m, chrome, Vector3.zero, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * HelmRadius, 0.01f, 4);
            }
            PropKit.Bar(b, m, chrome, new Vector3(0f, 0f, -0.03f), new Vector3(0f, 0f, 0.05f), 0.035f, 8, null, true);
            PropKit.Bar(b, m, dark, new Vector3(0f, 0f, 0.05f), new Vector3(0f, 0f, 0.22f), 0.025f, 6);
        }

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

        public static void JetSki(MeshBuilder b, Matrix4x4 m, Material paint, Material accent, Material dark, Material trim, bool bars = true)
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
            PropKit.Box(b, m, dark, new Vector3(-0.16f, S + 0.36f, 0.42f), new Vector3(0.16f, S + 0.5f, 0.62f));
            if (bars) Bars(b, m * Matrix4x4.Translate(BarsPivot), dark, dark);
            foreach (float s in new[] { -1f, 1f }) PropKit.Box(b, m, accent, new Vector3(s * 0.5f, S + 0.0f, -1.1f), new Vector3(s * 0.56f, S + 0.06f, 0.2f));
            PropKit.Box(b, m, dark, new Vector3(-0.4f, S - 0.2f, -1.72f), new Vector3(0.4f, S - 0.14f, -1.55f));
        }

        public static void Speedboat(MeshBuilder b, Matrix4x4 m, Material paint, Material stripe, Material white, Material dark, Material deck, Material glass, Material chrome, bool helm = true)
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
            // Round 8: a raked panel on the console's back face carrying the wheel's column, close enough to hold.
            PropKit.Q(b, m, dark, new Vector3(0.24f, 0.7f, 0.6f), new Vector3(0.78f, 0.7f, 0.6f), new Vector3(0.78f, 0.98f, 0.66f), new Vector3(0.24f, 0.98f, 0.66f), Vector3.back);
            if (helm) Helm(b, m * Matrix4x4.TRS(HelmCentre, Quaternion.LookRotation(HelmAxis, Vector3.up), Vector3.one), dark, chrome);
            PropKit.Q(b, m, glass, new Vector3(-hw + 0.1f, S + 0.05f, 1.2f), new Vector3(hw - 0.1f, S + 0.05f, 1.2f), new Vector3(hw - 0.25f, S + 0.48f, 0.98f), new Vector3(-hw + 0.25f, S + 0.48f, 0.98f), Vector3.forward + Vector3.up);
            PropKit.Bar(b, m, chrome, new Vector3(-hw + 0.25f, S + 0.48f, 0.98f), new Vector3(hw - 0.25f, S + 0.48f, 0.98f), 0.015f, 5);
            foreach (float x in new[] { -0.48f, 0.48f })
            {
                PropKit.Box(b, m, dark, new Vector3(x - 0.27f, 0.16f, -0.34f), new Vector3(x + 0.27f, 0.6f, 0.14f));
                PropKit.Box(b, m, dark, new Vector3(x - 0.27f, 0.6f, -0.36f), new Vector3(x + 0.27f, 1.05f, -0.24f));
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
    /// the bow lifting as it planes), leaning into turns, with a fading foam wake behind it (one ribbon mesh) and spray.
    /// Round 8: the jet ski's bars and the speedboat's wheel are their own parts and turn with the steering (the rider's
    /// hands hold them: HumanView.SetBoat), the bow spray and the jet ski's rooster tail grow with speed (one particle
    /// mesh), and the wake is a soft foam texture lifted clear of the swell. About 6-8 draw calls.
    /// </summary>
    public sealed class BoatView
    {
        /// <summary>The water surface (world y), as CityCoast draws it.</summary>
        public const float WaterLevel = -0.8f;
        /// <summary>Round 8: the wake ribbon's height over the mean water level (the NGWater swell reaches ~0.15 m RMS in
        /// open water: at +0.04 the wake was mostly under the waves).</summary>
        public const float WakeLift = 0.2f;

        public readonly VehicleID Model;
        public readonly GameObject Root;
        readonly Transform hull, steer;
        readonly WakeTrail wake;
        readonly BoatSpray spray;
        readonly float seed;
        float lastYaw, yawRate, roll, speed, steerAngle;
        Vector3 lastPos;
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
                BoatShapes.JetSki(b, m, paintMat, Mats.Lit("boat.accent", new Color(0.95f, 0.95f, 0.95f), 0.55f), dark, white, bars: false);
            else
                BoatShapes.Speedboat(b, m, paintMat, Mats.Lit("boat.stripe", new Color(0.08f, 0.16f, 0.32f), 0.55f), white, dark,
                                     Mats.Lit("boat.deck", new Color(0.55f, 0.56f, 0.55f), 0.2f), Mats.Clear("boat.glass", new Color(0.6f, 0.7f, 0.75f, 0.35f), 0.95f), PropKit.Steel, helm: false);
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
            // The part the rider steers with: the jet ski's bars (about a raked pivot) or the boat's wheel (about its column).
            steer = new GameObject(model == VehicleID.JetSki ? "Bars" : "Helm").transform;
            steer.SetParent(hull, false);
            var sb = new MeshBuilder();
            if (model == VehicleID.JetSki)
            {
                steer.localPosition = BoatShapes.BarsPivot;
                BoatShapes.Bars(sb, Matrix4x4.identity, dark, Mats.Lit("boat.grip", new Color(0.13f, 0.13f, 0.14f), 0.2f));
            }
            else
            {
                steer.localPosition = BoatShapes.HelmCentre;
                BoatShapes.Helm(sb, Matrix4x4.identity, dark, PropKit.Steel);
            }
            sb.MergePlain(Mats.PlainCity());
            DrawCalls += sb.Bake("Part", steer, true, true).GetComponent<MeshFilter>().sharedMesh.subMeshCount;
            wake = new WakeTrail(parent, model == VehicleID.JetSki ? 0.5f : 0.9f);
            spray = new BoatSpray(parent, model == VehicleID.JetSki ? 72 : 96);
            DrawCalls += 2;
            seed = (float)(paint.r * 7.1 + paint.g * 3.3);
        }

        public Vector3 SeatWorld => hull.TransformPoint(BoatShapes.SeatLocal(Model));
        public Quaternion SeatRotation => hull.rotation;
        public Vector3 Position => Root.transform.position;
        public float Yaw => Root.transform.eulerAngles.y;

        // Round 8: what the rider's body follows (HumanView.SetBoat).
        /// <summary>Speed in m/s, turn rate in deg/s (+ right), sideways acceleration (m/s², + right), the hull's lean
        /// (degrees, + leaning left like a bike's).</summary>
        public float Speed => speed;
        public float YawRate => yawRate;
        public float LateralAccel => speed * yawRate * Mathf.Deg2Rad;
        public float Lean => roll;
        /// <summary>The steering part's angle, degrees (+ turned right).</summary>
        public float WheelAngle => steerAngle;
        public void Grips(out Vector3 left, out Vector3 right)
        {
            left = steer.TransformPoint(new Vector3(-(BoatShapes.BarsHalf - 0.06f), 0.06f, 0f));
            right = steer.TransformPoint(new Vector3(BoatShapes.BarsHalf - 0.06f, 0.06f, 0f));
        }
        public void Footwells(out Vector3 left, out Vector3 right)
        {
            left = hull.TransformPoint(BoatShapes.FootwellL);
            right = hull.TransformPoint(BoatShapes.FootwellR);
        }
        public Vector3 WheelWorld => hull.TransformPoint(BoatShapes.HelmCentre);
        public Vector3 WheelAxis => hull.TransformDirection(BoatShapes.HelmAxis);
        public Vector3 WheelUp => hull.TransformDirection(Vector3.Cross(BoatShapes.HelmAxis, Vector3.right).normalized);
        /// <summary>Spray particles alive (the smoke test and the shots read it).</summary>
        public int SprayAlive => spray.Alive;

        /// <summary>Place the boat at `at` (x, z; y is the water) facing `yaw`, `speedFraction` of its top speed, its wake
        /// strength 0..1 and the time for the swell. `dt` 0 holds everything.</summary>
        public void Pose(Vector3 at, float yaw, float speedFraction, float wakeStrength, float time, float dt)
        {
            at.y = WaterLevel;
            if (!posed) { lastYaw = yaw; lastPos = at; posed = true; }
            if (dt > 0f)
            {
                yawRate = Mathf.Lerp(yawRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, 1f - Mathf.Exp(-dt * 8f));
                lastYaw = yaw;
                var moved = at - lastPos; moved.y = 0f;
                if (moved.sqrMagnitude < 400f) speed = Mathf.Lerp(speed, moved.magnitude / dt, 1f - Mathf.Exp(-dt * 6f));
                lastPos = at;
                // Lean into the turn (a jet ski leans harder), plus the swell.
                float lean = Mathf.Clamp(-yawRate * speedFraction * (Straddle ? 0.24f : 0.1f), -22f, 22f);
                roll = Mathf.Lerp(roll, lean, 1f - Mathf.Exp(-dt * 5f));
                // The bars / wheel follow the turn (the wheel turns further: it's geared).
                float want = Mathf.Clamp(yawRate * (Straddle ? 0.35f : 1.6f), Straddle ? -28f : -150f, Straddle ? 28f : 150f);
                steerAngle = Mathf.Lerp(steerAngle, want, 1f - Mathf.Exp(-dt * 10f));
            }
            Boat.Swell(time, speedFraction, seed, out double heave, out double pitch, out double sroll);
            Root.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            hull.localPosition = new Vector3(0f, (float)heave + (Straddle ? 0.05f : 0.12f), 0f);
            hull.localRotation = Quaternion.Euler((float)pitch, 0f, roll + (float)sroll);
            // Bars: about a pivot raked back 25 degrees; wheel: about its column.
            steer.localRotation = Straddle ? Quaternion.AngleAxis(steerAngle, Quaternion.Euler(-25f, 0f, 0f) * Vector3.up)
                                           : Quaternion.LookRotation(BoatShapes.HelmAxis, Vector3.up) * Quaternion.Euler(0f, 0f, -steerAngle);
            var sternAt = Root.transform.TransformPoint(new Vector3(0f, 0f, -Length * 0.5f));
            wake.Tick(new Vector3(sternAt.x, WaterLevel + WakeLift, sternAt.z), Root.transform.right, wakeStrength, dt);
            // Spray: off both sides of the bow once planing, and the jet ski's rooster tail; more and higher with speed.
            if (dt > 0f)
            {
                float k = Mathf.Clamp01((speedFraction - 0.12f) / 0.8f);
                var fwd = Root.transform.forward; var right = Root.transform.right;
                var bow = Root.transform.TransformPoint(new Vector3(0f, 0f, Length * (Straddle ? 0.22f : 0.28f)));
                bow.y = WaterLevel + 0.15f;
                float rate = k * k * (Straddle ? 70f : 90f);
                sprayDebt += rate * dt;
                while (sprayDebt >= 1f)
                {
                    sprayDebt -= 1f;
                    float s = (sprayToggle = !sprayToggle) ? 1f : -1f;
                    float half = (Straddle ? BoatShapes.JetSkiBeam : BoatShapes.BoatBeam) * 0.45f;
                    var p = bow + right * (s * half) + fwd * UnityEngine.Random.Range(-0.4f, 0.2f);
                    var v = right * (s * (1.5f + 2.5f * k)) + Vector3.up * (1.2f + 2.4f * k) + fwd * (speed * 0.35f) + UnityEngine.Random.insideUnitSphere * 0.5f;
                    spray.Emit(p, v, 0.45f + 0.3f * k, 0.12f, 0.35f + 0.35f * k, (byte)(110 + 80 * k));
                }
                if (Straddle && k > 0.05f)
                {
                    tailDebt += k * 40f * dt;
                    while (tailDebt >= 1f)
                    {
                        tailDebt -= 1f;
                        var p = sternAt; p.y = WaterLevel + 0.2f;
                        var v = -fwd * (1.5f + 2f * k) + Vector3.up * (2.5f + 3.5f * k) + UnityEngine.Random.insideUnitSphere * 0.6f + fwd * (speed * 0.6f);
                        spray.Emit(p, v, 0.6f + 0.35f * k, 0.15f, 0.55f + 0.5f * k, (byte)(100 + 90 * k));
                    }
                }
            }
            spray.Tick(dt, ViewFrom);
        }

        float sprayDebt, tailDebt;
        bool sprayToggle;
        /// <summary>Where the spray faces (the camera; ChaseCamera keeps VehicleView.CameraPosition up to date).</summary>
        public static Vector3 ViewFrom => VehicleView.CameraPosition.x > 9e5f ? new Vector3(0f, 30f, -1000f) : VehicleView.CameraPosition;

        public void SetVisible(bool on)
        {
            if (Root.activeSelf != on) Root.SetActive(on);
            wake.SetVisible(on);
            spray.SetVisible(on);
        }

        public int WakePoints => wake.Count;

        public void Destroy()
        {
            wake.Destroy();
            spray.Destroy();
            if (Application.isPlaying) UnityEngine.Object.Destroy(Root); else UnityEngine.Object.DestroyImmediate(Root);
        }
    }

    /// <summary>Round 8: spray thrown off a boat - soft droplets on ballistic paths, camera-facing, fading as they fall
    /// back. Fixed arrays, one mesh rewritten per frame (no allocation), one draw; dead quads collapse onto a live
    /// particle (never onto the world origin, which made a sliver across the screen).</summary>
    public sealed class BoatSpray
    {
        struct P { public Vector3 Pos, Vel; public float Age, Life, S0, S1; public byte A; }
        readonly P[] ps;
        readonly Vector3[] verts;
        readonly Color32[] cols;
        readonly Mesh mesh;
        readonly GameObject go;
        readonly MeshRenderer renderer;
        int alive, next;

        public int Alive => alive;

        public BoatSpray(Transform parent, int capacity)
        {
            ps = new P[capacity];
            verts = new Vector3[capacity * 4];
            cols = new Color32[capacity * 4];
            var uvs = new Vector2[capacity * 4];
            var tris = new int[capacity * 6];
            for (int i = 0; i < capacity; i++)
            {
                uvs[i * 4] = new Vector2(0, 0); uvs[i * 4 + 1] = new Vector2(0, 1); uvs[i * 4 + 2] = new Vector2(1, 1); uvs[i * 4 + 3] = new Vector2(1, 0);
                tris[i * 6] = i * 4; tris[i * 6 + 1] = i * 4 + 1; tris[i * 6 + 2] = i * 4 + 2;
                tris[i * 6 + 3] = i * 4; tris[i * 6 + 4] = i * 4 + 2; tris[i * 6 + 5] = i * 4 + 3;
            }
            mesh = new Mesh { name = "spray" };
            mesh.MarkDynamic();
            mesh.vertices = verts; mesh.uv = uvs; mesh.colors32 = cols; mesh.triangles = tris;
            go = new GameObject("Spray");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Mats.Fx("r8.spray", new Color(0.93f, 0.97f, 1f, 1f), Textures.SoftDot(), 3);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
        }

        public void Emit(Vector3 pos, Vector3 vel, float life, float s0, float s1, byte alpha)
        {
            int i;
            if (alive < ps.Length) i = alive++;
            else { i = next; next = (next + 1) % ps.Length; }
            ps[i] = new P { Pos = pos, Vel = vel, Life = Mathf.Max(0.05f, life), S0 = s0, S1 = s1, A = alpha };
        }

        public void Tick(float dt, Vector3 eye)
        {
            if (alive == 0) { if (renderer.enabled) renderer.enabled = false; return; }
            if (dt > 0f)
            {
                float damp = Mathf.Exp(-1.6f * dt);
                for (int i = 0; i < alive; i++)
                {
                    var p = ps[i];
                    p.Age += dt;
                    if (p.Age >= p.Life || p.Pos.y < BoatView.WaterLevel - 0.3f) { alive--; ps[i] = ps[alive]; i--; continue; }
                    p.Vel.y -= 9.8f * dt;
                    p.Vel *= damp;
                    p.Pos += p.Vel * dt;
                    ps[i] = p;
                }
            }
            if (alive == 0) { renderer.enabled = false; return; }
            var anchor = ps[0].Pos;
            var min = anchor; var max = anchor;
            for (int i = 0; i < ps.Length; i++)
            {
                int v = i * 4;
                if (i >= alive) { verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = anchor; cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = default; continue; }
                var p = ps[i];
                float t = p.Age / p.Life;
                float size = Mathf.Lerp(p.S0, p.S1, t) * 0.5f;
                var to = eye - p.Pos;
                var right = Vector3.Cross(Vector3.up, to).normalized * size;
                var up = Vector3.Cross(to, right).normalized * size;
                verts[v] = p.Pos - right - up; verts[v + 1] = p.Pos - right + up; verts[v + 2] = p.Pos + right + up; verts[v + 3] = p.Pos + right - up;
                byte a = (byte)(p.A * (1f - t) * Mathf.Clamp01(t * 6f + 0.3f));
                cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = new Color32(240, 248, 255, a);
                min = Vector3.Min(min, p.Pos); max = Vector3.Max(max, p.Pos);
            }
            mesh.SetVertices(verts, 0, verts.Length);
            mesh.SetColors(cols, 0, cols.Length);
            var bnd = new Bounds();
            bnd.SetMinMax(min - Vector3.one * 2f, max + Vector3.one * 2f);
            mesh.bounds = bnd;
            if (!renderer.enabled) renderer.enabled = true;
        }

        public void SetVisible(bool on) { if (go.activeSelf != on) go.SetActive(on); }

        public void Destroy()
        {
            if (Application.isPlaying) { UnityEngine.Object.Destroy(go); UnityEngine.Object.Destroy(mesh); }
            else { UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }

    /// <summary>A foam ribbon on the water behind a boat: a point dropped every metre or so, each widening and fading over
    /// four seconds. Fixed arrays, one mesh rewritten per frame (no allocation), one draw. Round 8: a foam texture (soft
    /// edges, streaks along the run) instead of a flat pale sheet, the unused tail collapsed onto the newest point.</summary>
    public sealed class WakeTrail
    {
        const int Max = 48;
        const float Life = 4f, Spacing = 1.1f;
        readonly Vector3[] pos = new Vector3[Max];
        readonly Vector3[] side = new Vector3[Max];
        readonly float[] age = new float[Max], strength = new float[Max], run = new float[Max];
        readonly Vector3[] verts = new Vector3[Max * 2];
        readonly Color32[] cols = new Color32[Max * 2];
        readonly Vector2[] uvs = new Vector2[Max * 2];
        readonly Mesh mesh;
        readonly GameObject go;
        readonly float width;
        int head, count;
        float runTotal;

        public int Count => count;

        public WakeTrail(Transform parent, float width)
        {
            this.width = width;
            go = new GameObject("Wake");
            go.transform.SetParent(parent, false);
            mesh = new Mesh { name = "wake" };
            mesh.MarkDynamic();
            var tris = new int[(Max - 1) * 6];
            for (int k = 0; k < Max - 1; k++)
            {
                int v = k * 2;
                tris[k * 6] = v; tris[k * 6 + 1] = v + 2; tris[k * 6 + 2] = v + 1;
                tris[k * 6 + 3] = v + 1; tris[k * 6 + 4] = v + 2; tris[k * 6 + 5] = v + 3;
            }
            mesh.vertices = verts;
            mesh.colors32 = cols;
            mesh.uv = uvs;
            mesh.triangles = tris;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = renderer = go.AddComponent<MeshRenderer>();
            mr.enabled = false;
            mr.sharedMaterial = Mats.Fx("r8.wake", new Color(1f, 1f, 1f, 1f), FoamTexture(), 2);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        static Texture2D foam;

        /// <summary>A 64 x 128 foam strip: opaque streaks along v, soft at both edges (u 0 and 1), broken up by noise.</summary>
        public static Texture2D FoamTexture()
        {
            if (foam != null) return foam;
            const int W = 64, H = 128;
            var px = new Color32[W * H];
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    float u = i / (W - 1f), v = j / (float)H;
                    float edge = Mathf.Clamp01(1f - Mathf.Abs(u - 0.5f) * 2f);
                    edge = Mathf.SmoothStep(0f, 1f, edge * 1.6f);
                    // Two foam lines down the middle-ish of each half (the hull's twin wash), streaky noise along the run.
                    float lines = Mathf.Max(Mathf.Exp(-Mathf.Pow((u - 0.28f) / 0.09f, 2f)), Mathf.Exp(-Mathf.Pow((u - 0.72f) / 0.09f, 2f)));
                    float n = Mathf.PerlinNoise(u * 9f, v * 6f * Mathf.PI) * 0.7f + Mathf.PerlinNoise(u * 23f + 4f, v * 15f) * 0.5f;
                    float a = edge * Mathf.Clamp01(0.25f + lines * 0.7f + (n - 0.55f) * 1.3f);
                    px[j * W + i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            foam = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "wake.foam", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            foam.SetPixels32(px);
            foam.Apply(true, true);
            return foam;
        }

        public void Tick(Vector3 stern, Vector3 right, float s, float dt)
        {
            for (int i = 0; i < count; i++) age[(head - 1 - i + Max) % Max] += dt;
            while (count > 0 && age[(head - count + Max) % Max] > Life) count--;
            int last = (head - 1 + Max) % Max;
            if (s > 0.05f && (count == 0 || (pos[last] - stern).sqrMagnitude > Spacing * Spacing))
            {
                if (count > 0) runTotal += (pos[last] - stern).magnitude;
                pos[head] = stern; side[head] = right; age[head] = 0f; strength[head] = Mathf.Clamp01(s); run[head] = runTotal;
                head = (head + 1) % Max;
                count = Mathf.Min(Max, count + 1);
            }
            if (dt <= 0f && count > 0) return;
            bool show = count > 1;
            if (renderer.enabled != show) renderer.enabled = show;
            if (!show) return;
            var newest = pos[(head - 1 + Max) % Max];
            // Oldest first: the ribbon from the far end to the stern; the unused tail sits on the newest point, invisible.
            var min = newest; var max = newest;
            for (int k = 0; k < Max; k++)
            {
                if (k >= count) { verts[k * 2] = verts[k * 2 + 1] = newest; cols[k * 2] = cols[k * 2 + 1] = default; continue; }
                int i = (head - count + k + Max) % Max;
                float a = age[i] / Life;
                float w = width * (1f + a * 4f) * (0.5f + strength[i] * 0.5f);
                var p = pos[i];
                verts[k * 2] = p - side[i] * w;
                verts[k * 2 + 1] = p + side[i] * w;
                float fadeIn = k == count - 1 ? 0.35f : 1f;     // the newest point is under the transom: softly in
                byte alpha = (byte)(Mathf.Clamp01((1f - a) * strength[i] * fadeIn) * 235f);
                cols[k * 2] = cols[k * 2 + 1] = new Color32(240, 248, 252, alpha);
                float v = run[i] / (width * 6f);
                uvs[k * 2] = new Vector2(0f, v); uvs[k * 2 + 1] = new Vector2(1f, v);
                min = Vector3.Min(min, Vector3.Min(verts[k * 2], verts[k * 2 + 1]));
                max = Vector3.Max(max, Vector3.Max(verts[k * 2], verts[k * 2 + 1]));
            }
            mesh.vertices = verts;
            mesh.colors32 = cols;
            mesh.uv = uvs;
            var bnd = new Bounds();
            bnd.SetMinMax(min - Vector3.one, max + Vector3.one);
            mesh.bounds = bnd;
        }

        readonly MeshRenderer renderer;

        public void SetVisible(bool on) { if (go.activeSelf != on) go.SetActive(on); }

        public void Destroy()
        {
            if (Application.isPlaying) { UnityEngine.Object.Destroy(go); UnityEngine.Object.Destroy(mesh); }
            else { UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }
}
