using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Car effects, each a single pooled mesh so they cost one draw call apiece: skid-mark strips (a ring buffer of
    /// quads on the road), tyre smoke on drifts and burnouts, sparks on scrapes and from a badly damaged car,
    /// hood smoke once the hull is half gone (no fire), tail-light and headlight glows for every car near the
    /// camera at night, and the player car's headlight beams (two cheap cone meshes plus two real spot lights).
    /// Nothing here allocates per frame.
    /// </summary>
    public sealed class StreetFx
    {
        readonly FxParticles smoke, sparks;
        readonly GlowSprites glows;
        readonly Skids skids;
        readonly Transform beamRig;
        readonly Light[] spots = new Light[2];
        readonly Transform[] cones = new Transform[2];
        readonly Vector3[] lastMark = new Vector3[8];
        readonly bool[] marking = new bool[8];
        float smokeClock, sparkClock, hoodClock;
        VehicleView beamOwner;
        float driftTime;

        public int SkidSegments => skids.Written;
        public int SmokeAlive => smoke.Alive;
        /// <summary>Last measured sideways slip of the player's car, m/s (for the smoke test's message).</summary>
        public float LastSlide { get; private set; }
        public int SparksAlive => sparks.Alive;
        public int GlowCount => glows.Count;
        public bool BeamsOn => beamRig.gameObject.activeSelf;
        /// <summary>Seconds the player has been sliding without a break (for the records).</summary>
        public float DriftTime => driftTime;

        /// <summary>Round 11 (Driving/DriveFx11.cs): the player's tyre marks and drift smoke come from the round 10
        /// chassis' slips; while set, PlayerCar leaves them out here (sparks, hood smoke, beams and dust unchanged).</summary>
        public static bool ExternalTyreFx;

        public StreetFx(Transform parent)
        {
            var root = new GameObject("StreetFx").transform;
            root.SetParent(parent, false);
            smoke = new FxParticles(root, "TyreSmoke", 90, Mats.Fx("fx.smoke", new Color(0.82f, 0.82f, 0.85f, 1f), Textures.SoftDot(), 5), -0.35f, 1.4f, false);
            sparks = new FxParticles(root, "Sparks", 120, Mats.Fx("fx.sparks", Color.white, Textures.Streak(), 6), 9.8f, 0.6f, true);
            glows = new GlowSprites(root, "CarGlows", 200, Mats.Fx("fx.glow", Color.white, Textures.SoftDot(), 7));
            skids = new Skids(root, 700);

            beamRig = new GameObject("Headlights").transform;
            beamRig.SetParent(root, false);
            var coneMesh = ConeMesh(11f, 3.0f, 18);
            var beamMat = Mats.Fx("fx.beam", new Color(1f, 0.96f, 0.85f, 0.11f), null, 4);
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Beam" + i);
                go.transform.SetParent(beamRig, false);
                go.AddComponent<MeshFilter>().sharedMesh = coneMesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = beamMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                cones[i] = go.transform;
                var lg = new GameObject("Spot" + i);
                lg.transform.SetParent(go.transform, false);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 38f;
                l.spotAngle = 58f;
                l.innerSpotAngle = 30f;
                l.intensity = 9f;
                l.color = new Color(1f, 0.95f, 0.85f);
                l.shadows = LightShadows.None;
                spots[i] = l;
            }
            beamRig.gameObject.SetActive(false);
        }

        /// <summary>An open cone along +z from the tip, fading out with distance (vertex alpha).</summary>
        static Mesh ConeMesh(float length, float radius, int sides)
        {
            var v = new Vector3[sides + 1 + sides];
            var c = new Color32[v.Length];
            v[0] = Vector3.zero;
            c[0] = new Color32(255, 255, 255, 200);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                // Flattened a little (wider than tall), like a real low beam.
                v[1 + i] = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius * 0.55f, length);
                c[1 + i] = new Color32(255, 255, 255, 0);
                v[1 + sides + i] = new Vector3(Mathf.Cos(a) * radius * 0.35f, Mathf.Sin(a) * radius * 0.2f, length * 0.35f);
                c[1 + sides + i] = new Color32(255, 255, 255, 110);
            }
            var tris = new int[sides * 9];
            int k = 0;
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                tris[k++] = 0; tris[k++] = 1 + sides + j; tris[k++] = 1 + sides + i;
                tris[k++] = 1 + sides + i; tris[k++] = 1 + sides + j; tris[k++] = 1 + j;
                tris[k++] = 1 + sides + i; tris[k++] = 1 + j; tris[k++] = 1 + i;
            }
            var m = new Mesh { name = "beam" };
            m.vertices = v;
            m.colors32 = c;
            m.uv = new Vector2[v.Length];
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        public void ClearMarks() { skids.Clear(); smoke.Clear(); sparks.Clear(); }

        /// <summary>Begins the frame's glow sprites.</summary>
        public void BeginFrame(Camera cam) => glows.Begin(cam);

        static readonly Color32 TailOn = new Color32(255, 40, 30, 150), TailBrake = new Color32(255, 30, 20, 235), Head = new Color32(255, 245, 225, 170);

        /// <summary>Tail lights (and brake lights by day), headlight flares at night, for one visible car.</summary>
        static readonly Color32 Amber = new Color32(255, 150, 20, 230);

        public void Glow(VehicleView v, bool night, bool braking, float distance)
        {
            if (distance > 70f) return;
            // Round 5: blinking indicators get a flare at each corner on that side (day and night).
            if (v.IndicatorLeftLit || v.IndicatorRightLit)
            {
                var side = v.Root.transform.right;
                float s0 = night ? 0.45f : 0.32f;
                if (v.IndicatorLeftLit) { glows.Add(v.HeadLeftWorld - side * 0.12f, s0, Amber); glows.Add(v.TailLeftWorld - side * 0.1f, s0, Amber); }
                if (v.IndicatorRightLit) { glows.Add(v.HeadRightWorld + side * 0.12f, s0, Amber); glows.Add(v.TailRightWorld + side * 0.1f, s0, Amber); }
            }
            if (v.IsBike && !night) return;
            if (!night && !braking) return;
            var broken = v.BrokenLamps;
            float s = braking ? 0.75f : 0.5f;
            var tail = braking ? TailBrake : TailOn;
            var back = v.Root.transform.forward * -0.06f;
            if ((broken & DamageState.Lamp.TailLeft) == 0) glows.Add(v.TailLeftWorld + back, s, tail);
            if ((broken & DamageState.Lamp.TailRight) == 0 && !v.IsBike) glows.Add(v.TailRightWorld + back, s, tail);
            if (!night) return;
            var front = v.Root.transform.forward * 0.08f;
            if ((broken & DamageState.Lamp.HeadLeft) == 0) glows.Add(v.HeadLeftWorld + front, 0.85f, Head);
            if ((broken & DamageState.Lamp.HeadRight) == 0 && !v.IsBike) glows.Add(v.HeadRightWorld + front, 0.85f, Head);
        }

        /// <summary>A shower of sparks where the car scraped something.</summary>
        public void Scrape(Vector3 at, Vector3 away, float strength)
        {
            int n = 6 + (int)(strength * 22);
            for (int i = 0; i < n; i++)
            {
                var dir = (away + Random.insideUnitSphere * 0.8f + Vector3.up * 0.6f).normalized;
                sparks.Emit(at, dir * Random.Range(2.5f, 7f) * (0.6f + strength), Random.Range(0.25f, 0.55f), 0.035f, 0.01f,
                            new Color(1f, Random.Range(0.55f, 0.85f), 0.25f, 1f));
            }
        }

        /// <summary>Per frame for the car the player is driving (null when on foot).</summary>
        public void PlayerCar(VehicleView view, CityVehicle car, bool braking, float throttle, bool night, DamageState damage, float dt, bool reducedMotion)
        {
            ChaseCamera.PlayerVehicle = view;
            if (view != null && car != null) DirtAndWash(view, car, dt);
            if (view == null || car == null || dt <= 0)
            {
                for (int i = 0; i < marking.Length; i++) marking[i] = false;
                driftTime = 0;
                SetBeams(null, false);
                return;
            }
            var s = car.State;
            var fwd = new Vec2(System.Math.Cos(s.Heading), System.Math.Sin(s.Heading));
            float side = Mathf.Abs((float)(s.Velocity.X * -fwd.Y + s.Velocity.Y * fwd.X)) * Units.Metre;
            float speed = (float)s.Speed * Units.Metre;
            float forward = (float)s.ForwardSpeed * Units.Metre;
            bool drifting = side > 5.5f && speed > 4f;
            LastSlide = side;
            bool burnout = throttle > 0.85f && Mathf.Abs(forward) < 5f && !braking && !car.Model.IsTruck();
            bool hardBrake = braking && speed > 11f;
            driftTime = drifting ? driftTime + dt : 0;

            for (int i = 0; i < view.WheelCount && i < marking.Length; i++)
            {
                bool front = view.WheelIsFront(i);
                bool mark = !ExternalTyreFx && (drifting || (burnout && !front) || (hardBrake && !view.IsBike));
                var p = view.WheelContact(i);
                p.y += 0.012f;
                if (mark)
                {
                    if (!marking[i]) { lastMark[i] = p; marking[i] = true; }
                    else if ((p - lastMark[i]).sqrMagnitude > 0.09f)
                    {
                        byte a = (byte)Mathf.Clamp(60 + side * 9f + (burnout ? 80 : 0), 40, 190);
                        skids.Add(lastMark[i], p, view.WheelWidth(i), a);
                        lastMark[i] = p;
                    }
                }
                else marking[i] = false;
            }

            // Smoke off the rear tyres.
            if ((drifting || burnout) && !ExternalTyreFx)
            {
                smokeClock += dt * (burnout ? 26f : Mathf.Clamp(side * 1.6f, 8f, 26f));
                while (smokeClock > 1f)
                {
                    smokeClock -= 1f;
                    for (int i = 0; i < view.WheelCount; i++)
                    {
                        if (view.WheelIsFront(i)) continue;
                        var p = view.WheelContact(i) + Vector3.up * 0.25f;
                        smoke.Emit(p + Random.insideUnitSphere * 0.15f, Random.insideUnitSphere * 0.6f + Vector3.up * 0.5f, Random.Range(1.2f, 2.2f), 0.6f, 3.2f,
                                   new Color(0.85f, 0.85f, 0.88f, burnout ? 0.55f : 0.4f));
                    }
                }
            }
            // Damage: hood smoke from half way, sparks dragging underneath near the end (never fire).
            if (damage != null)
            {
                int max = Mathf.Max(1, car.Spec.MaxIntegrity);
                if (damage.Smoking(max))
                {
                    hoodClock += dt * 7f;
                    while (hoodClock > 1f)
                    {
                        hoodClock -= 1f;
                        var dark = damage.Sparking(max) ? 0.28f : 0.5f;
                        smoke.Emit(view.HoodWorld + Random.insideUnitSphere * 0.2f, Vector3.up * 1.1f + Random.insideUnitSphere * 0.3f, Random.Range(1.4f, 2.4f), 0.4f, 2.0f,
                                   new Color(dark, dark, dark * 1.05f, 0.5f));
                    }
                }
                if (damage.Sparking(max) && speed > 3f)
                {
                    sparkClock += dt * Mathf.Min(30f, speed * 1.5f);
                    while (sparkClock > 1f)
                    {
                        sparkClock -= 1f;
                        var back = -view.Root.transform.forward;
                        sparks.Emit(view.UnderWorld, (back * speed * 0.35f + Random.insideUnitSphere * 1.5f + Vector3.up * 1.2f), Random.Range(0.2f, 0.4f), 0.03f, 0.01f,
                                    new Color(1f, 0.7f, 0.3f, 1f));
                    }
                }
            }
            SetBeams(night && view.LightsOn ? view : null, damage != null);
        }

        // MARK: Dust and the car wash (round 5)

        VehicleView dirtOwner;
        float washWait;
        static readonly int WetId = Shader.PropertyToID("_NGWet");
        /// <summary>Washes finished at a car wash this session (for the smoke test and the gameplay side).</summary>
        public int Washes { get; private set; }
        /// <summary>Raised when the player's car comes out clean (gameplay can reset the sim's dirt: City.SetPlayerDirt(0)).</summary>
        public event System.Action<VehicleView> Washed;

        /// <summary>The player's car gathers dust as it drives (seeded from the garage's dirt when it changes); waiting
        /// a moment, slowly, at a car wash's bays washes it.</summary>
        void DirtAndWash(VehicleView view, CityVehicle car, float dt)
        {
            if (dirtOwner != view) { dirtOwner = view; view.Dirt = Mathf.Max(view.Dirt, (float)car.Dirt); washWait = 0f; }
            if (dt <= 0f) return;
            float speed = Mathf.Abs((float)car.State.Speed * Units.Metre);
            view.AddDust(speed * dt, Shader.GetGlobalFloat(WetId));
            bool atWash = speed < 3f && CityBuilder.AtCarWash(view.Root.transform.position);
            washWait = atWash ? washWait + dt : 0f;
            if (washWait > 1.2f && !view.Washing && view.Dirt > 0.02f)
            {
                view.Wash();
                Washes++;
                Washed?.Invoke(view);
            }
            if (ChaseCamera.View != ChaseCamera.DriveView.Chase) view.PrepareInterior();
        }

        void SetBeams(VehicleView view, bool damaged)
        {
            bool on = view != null;
            if (beamRig.gameObject.activeSelf != on) beamRig.gameObject.SetActive(on);
            if (!on) { beamOwner = null; return; }
            if (beamOwner != view)
            {
                beamOwner = view;
                beamRig.SetParent(view.Root.transform, false);
                beamRig.localPosition = Vector3.zero;
                beamRig.localRotation = Quaternion.identity;
            }
            var broken = view.BrokenLamps;
            var m = view.Model;
            cones[0].localPosition = m.HeadLeft + Vector3.forward * 0.05f;
            cones[1].localPosition = m.HeadRight + Vector3.forward * 0.05f;
            for (int i = 0; i < 2; i++)
            {
                cones[i].localRotation = Quaternion.Euler(7f, i == 0 ? -3f : 3f, 0);
                bool lit = (broken & (i == 0 ? DamageState.Lamp.HeadLeft : DamageState.Lamp.HeadRight)) == 0;
                if (view.IsBike && i == 1) lit = false;
                if (cones[i].gameObject.activeSelf != lit) cones[i].gameObject.SetActive(lit);
            }
        }

        /// <summary>Hands the beams back before the car they hang on goes back to the pool.</summary>
        public void Detach(Transform parent)
        {
            beamRig.SetParent(parent, false);
            beamOwner = null;
            beamRig.gameObject.SetActive(false);
        }

        public void Tick(float dt, Camera cam)
        {
            RenderStats.Sample();
            smoke.Tick(dt, cam);
            sparks.Tick(dt, cam);
            skids.Flush();
            glows.End();
        }

        /// <summary>Skid marks: a ring buffer of flat quads in one mesh; the oldest are overwritten.</summary>
        sealed class Skids
        {
            readonly Vector3[] v;
            readonly Color32[] c;
            readonly Mesh mesh;
            readonly MeshRenderer r;
            int next;
            bool dirty;
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            public int Written { get; private set; }

            public Skids(Transform parent, int capacity)
            {
                v = new Vector3[capacity * 4];
                c = new Color32[capacity * 4];
                var uv = new Vector2[capacity * 4];
                var t = new int[capacity * 6];
                for (int i = 0; i < capacity; i++)
                {
                    uv[i * 4] = new Vector2(0, 0); uv[i * 4 + 1] = new Vector2(0, 1); uv[i * 4 + 2] = new Vector2(1, 1); uv[i * 4 + 3] = new Vector2(1, 0);
                    t[i * 6] = i * 4; t[i * 6 + 1] = i * 4 + 1; t[i * 6 + 2] = i * 4 + 2; t[i * 6 + 3] = i * 4; t[i * 6 + 4] = i * 4 + 2; t[i * 6 + 5] = i * 4 + 3;
                }
                mesh = new Mesh { name = "skids" };
                mesh.MarkDynamic();
                mesh.vertices = v; mesh.uv = uv; mesh.colors32 = c; mesh.triangles = t;
                var go = new GameObject("SkidMarks");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Mats.Fx("fx.skid", new Color(0.02f, 0.02f, 0.02f, 1f), null, -50);
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.enabled = false;
            }

            public void Add(Vector3 a, Vector3 b, float width, byte alpha)
            {
                var dir = b - a;
                var side = new Vector3(-dir.z, 0, dir.x).normalized * (width * 0.5f);
                int k = next * 4;
                // Facing up (clockwise seen from above).
                v[k] = a + side; v[k + 1] = b + side; v[k + 2] = b - side; v[k + 3] = a - side;
                var col = new Color32(0, 0, 0, alpha);
                c[k] = c[k + 1] = c[k + 2] = c[k + 3] = col;
                next = (next + 1) % (v.Length / 4);
                Written++;
                min = Vector3.Min(min, Vector3.Min(a, b));
                max = Vector3.Max(max, Vector3.Max(a, b));
                dirty = true;
            }

            public void Flush()
            {
                if (!dirty) return;
                dirty = false;
                mesh.SetVertices(v, 0, v.Length);
                mesh.SetColors(c, 0, c.Length);
                var bounds = new Bounds();
                bounds.SetMinMax(min - Vector3.one, max + Vector3.one);
                mesh.bounds = bounds;
                r.enabled = true;
            }

            public void Clear()
            {
                for (int i = 0; i < v.Length; i++) v[i] = Vector3.zero;
                mesh.SetVertices(v, 0, v.Length);
                next = 0;
                r.enabled = false;
                min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            }
        }
    }
}
