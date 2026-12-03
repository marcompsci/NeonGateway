using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 11 driving feel, read off the round 10 chassis (NeonCore.DriveCore's tyre slips, wheel spin and locked
    /// wheels) instead of the round 5 rule of thumb (sideways speed over 5.5 m/s):
    /// * tyre marks: a pooled ring of flat quads in one mesh (one draw), laid per wheel while that tyre is sliding,
    ///   spinning or locked, darker the harder it works; each segment fades out 20-35 s after it was laid (time-sliced,
    ///   80 segments a frame), so a session's marks never just pile up;
    /// * drift smoke that reads by day: bigger, denser, warm-grey puffs off the sliding tyres (dimmer at night, where
    ///   unlit grey would glow), more for wheel spin;
    /// Bootstrap.LateDriving10 ticks it; StreetFx.ExternalTyreFx stops StreetFx's round 5 marks and tyre smoke so they
    /// don't double up. Nothing here allocates per frame.
    /// </summary>
    public sealed class DriveFx11
    {
        public const int Capacity = 900;
        const float FadeStart = 20f, FadeEnd = 35f;

        readonly Vector3[] v = new Vector3[Capacity * 4];
        readonly Color32[] c = new Color32[Capacity * 4];
        readonly float[] born = new float[Capacity];
        readonly byte[] baseAlpha = new byte[Capacity];
        readonly Mesh mesh;
        readonly MeshRenderer skidRenderer;
        readonly FxParticles smoke;
        readonly Vector3[] lastMark = new Vector3[8];
        readonly bool[] marking = new bool[8];
        int next, fadeCursor;
        bool dirtyVerts, dirtyCols;
        float clock, smokeClock;
        Vector3 lastPos;

        public int SegmentsLaid { get; private set; }
        public int SegmentsVisible { get; private set; }
        public int SmokeAlive => smoke.Alive;
        /// <summary>The strongest tyre effort last frame (0..1), for the smoke test's message.</summary>
        public float LastIntensity { get; private set; }

        public DriveFx11(Transform parent)
        {
            var root = new GameObject("DriveFx11").transform;
            root.SetParent(parent, false);
            var uv = new Vector2[Capacity * 4];
            var t = new int[Capacity * 6];
            for (int i = 0; i < Capacity; i++)
            {
                uv[i * 4] = new Vector2(0, 0); uv[i * 4 + 1] = new Vector2(0, 1); uv[i * 4 + 2] = new Vector2(1, 1); uv[i * 4 + 3] = new Vector2(1, 0);
                t[i * 6] = i * 4; t[i * 6 + 1] = i * 4 + 1; t[i * 6 + 2] = i * 4 + 2; t[i * 6 + 3] = i * 4; t[i * 6 + 4] = i * 4 + 2; t[i * 6 + 5] = i * 4 + 3;
            }
            mesh = new Mesh { name = "skids11" };
            mesh.MarkDynamic();
            mesh.vertices = v; mesh.uv = uv; mesh.colors32 = c; mesh.triangles = t;
            var go = new GameObject("TyreMarks11");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            skidRenderer = go.AddComponent<MeshRenderer>();
            skidRenderer.sharedMaterial = Mats.Fx("fx.skid11", new Color(0.03f, 0.03f, 0.035f, 1f), null, -50);
            skidRenderer.shadowCastingMode = ShadowCastingMode.Off;
            skidRenderer.receiveShadows = false;
            skidRenderer.enabled = false;
            smoke = new FxParticles(root, "DriftSmoke11", 160, Mats.Fx("fx.smoke11", Color.white, Textures.SoftDot(), 5), -0.28f, 1.25f, false);
        }

        public void Clear()
        {
            for (int i = 0; i < v.Length; i++) v[i] = Vector3.zero;
            for (int i = 0; i < Capacity; i++) baseAlpha[i] = 0;
            mesh.SetVertices(v, 0, v.Length);
            skidRenderer.enabled = false;
            smoke.Clear();
            next = 0;
            SegmentsVisible = 0;
            for (int i = 0; i < marking.Length; i++) marking[i] = false;
        }

        /// <summary>How hard wheel `i`'s tyre is working past its grip (0 = rolling, 1 = smoking).</summary>
        static float Effort(DriveCore core, bool front, bool driven, float speed, float side)
        {
            float slip = front ? Mathf.Abs((float)core.FrontSlip) : Mathf.Abs((float)core.RearSlip);
            float e = Mathf.Clamp01((slip - 0.09f) / 0.22f) * Mathf.Clamp01((speed - 2f) / 4f);
            float locked = (float)(front ? core.FrontLock : core.RearLock);
            if (locked > 0.2f && speed > 3f) e = Mathf.Max(e, 0.55f + 0.35f * locked);
            if (driven && core.WheelSpin > 0.15) e = Mathf.Max(e, Mathf.Clamp01((float)core.WheelSpin * 1.2f));
            // A car sliding sideways the chassis didn't steer into (shoved, knocked, a scripted slide) scrubs too.
            e = Mathf.Max(e, Mathf.Clamp01((side - 4f) / 6f));
            return e;
        }

        /// <summary>Per frame while the player drives (view / car null otherwise).</summary>
        public void Tick(VehicleView view, CityVehicle car, ArcadeDrive model, bool night, float dt, Camera cam)
        {
            clock += dt;
            LastIntensity = 0f;
            if (view != null && car != null && model != null && dt > 0f)
            {
                var core = model.Core;
                float speed = Mathf.Abs((float)car.State.Speed) * Units.Metre;
                float side = Mathf.Abs((float)car.State.SidewaysSpeed) * Units.Metre;
                var drive = model.DriveNow;
                for (int i = 0; i < view.WheelCount && i < marking.Length; i++)
                {
                    bool front = view.WheelIsFront(i);
                    bool driven = drive == Drivetrain.All || (front ? drive == Drivetrain.Front : drive == Drivetrain.Rear);
                    float e = Effort(core, front, driven, speed, side);
                    LastIntensity = Mathf.Max(LastIntensity, e);
                    var p = view.WheelContact(i);
                    p.y += 0.014f;
                    if (e > 0.12f)
                    {
                        if (!marking[i]) { lastMark[i] = p; marking[i] = true; }
                        else if ((p - lastMark[i]).sqrMagnitude > 0.09f)
                        {
                            if ((p - lastMark[i]).sqrMagnitude < 9f) Lay(lastMark[i], p, view.WheelWidth(i) * 0.9f, (byte)Mathf.Clamp(40 + e * 170f, 40, 215));
                            lastMark[i] = p;
                        }
                    }
                    else marking[i] = false;
                }

                // Smoke off the tyres that are working hardest (the rear in a drift, the driven ones in a burnout).
                float rearE = 0f;
                for (int i = 0; i < view.WheelCount; i++)
                    if (!view.WheelIsFront(i) || view.IsBike) rearE = Mathf.Max(rearE, Effort(core, view.WheelIsFront(i), true, speed, side));
                if (rearE > 0.3f)
                {
                    smokeClock += dt * Mathf.Lerp(10f, 34f, (rearE - 0.3f) / 0.7f);
                    var col = night ? new Color(0.42f, 0.43f, 0.5f, 0.42f) : new Color(0.9f, 0.89f, 0.87f, 0.62f + 0.2f * rearE);
                    var back = -view.Root.transform.forward;
                    var vel = new Vector3((float)car.State.Velocity.X, 0f, (float)car.State.Velocity.Y) * Units.Metre;
                    while (smokeClock > 1f)
                    {
                        smokeClock -= 1f;
                        for (int i = 0; i < view.WheelCount; i++)
                        {
                            if (view.WheelIsFront(i) && !view.IsBike) continue;
                            var at = view.WheelContact(i) + Vector3.up * 0.3f + back * 0.25f + Random.insideUnitSphere * 0.18f;
                            smoke.Emit(at, vel * 0.25f + Random.insideUnitSphere * 0.7f + Vector3.up * 0.55f, Random.Range(1.6f, 2.7f), 0.8f, 4.4f, col);
                        }
                    }
                }
                else smokeClock = 0f;
                lastPos = view.Root.transform.position;
            }
            else for (int i = 0; i < marking.Length; i++) marking[i] = false;

            Fade();
            if (dirtyVerts) { mesh.SetVertices(v, 0, v.Length); dirtyVerts = false; }
            if (dirtyCols) { mesh.SetColors(c, 0, c.Length); dirtyCols = false; }
            if (SegmentsVisible > 0)
            {
                // A box round the latest marks: older ones far away go with the mesh's culling (they're faded by then).
                mesh.bounds = new Bounds(lastPos, new Vector3(700f, 60f, 700f));
                if (!skidRenderer.enabled) skidRenderer.enabled = true;
            }
            else if (skidRenderer.enabled) skidRenderer.enabled = false;
            if (cam != null) smoke.Tick(dt, cam);
        }

        void Lay(Vector3 a, Vector3 b, float width, byte alpha)
        {
            var dir = b - a;
            var side = new Vector3(-dir.z, 0, dir.x).normalized * (width * 0.5f);
            int k = next * 4;
            if (baseAlpha[next] == 0) SegmentsVisible++;
            v[k] = a + side; v[k + 1] = b + side; v[k + 2] = b - side; v[k + 3] = a - side;
            var col = new Color32(0, 0, 0, alpha);
            c[k] = c[k + 1] = c[k + 2] = c[k + 3] = col;
            born[next] = clock;
            baseAlpha[next] = alpha;
            next = (next + 1) % Capacity;
            SegmentsLaid++;
            dirtyVerts = dirtyCols = true;
        }

        /// <summary>80 segments a frame: fade with age, collapse the gone ones.</summary>
        void Fade()
        {
            for (int n = 0; n < 80; n++)
            {
                int i = fadeCursor;
                fadeCursor = (fadeCursor + 1) % Capacity;
                if (baseAlpha[i] == 0) continue;
                float age = clock - born[i];
                if (age < FadeStart) continue;
                int k = i * 4;
                if (age >= FadeEnd)
                {
                    baseAlpha[i] = 0;
                    SegmentsVisible--;
                    v[k] = v[k + 1] = v[k + 2] = v[k + 3] = Vector3.zero;
                    dirtyVerts = true;
                    continue;
                }
                byte a = (byte)(baseAlpha[i] * (1f - (age - FadeStart) / (FadeEnd - FadeStart)));
                if (c[k].a != a)
                {
                    var col = new Color32(0, 0, 0, a);
                    c[k] = c[k + 1] = c[k + 2] = c[k + 3] = col;
                    dirtyCols = true;
                }
            }
        }

        /// <summary>Smoke test / renders: age every mark by `seconds` (to see the fade without waiting).</summary>
        public void ScriptAge(float seconds) { clock += seconds; }
    }
}
