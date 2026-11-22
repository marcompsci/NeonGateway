using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Rain: a box of thin streaks around the camera (one static mesh drawn twice and slid down, so the GPU only
    /// moves two transforms a frame), wet roads (darker, glossier asphalt and paving, then puddles), and an overcast
    /// sky. When it rains is NeonCore's `WeatherExtensions.Roll` on four-minute spells of play; the sim's wet-road
    /// grip (`Weather.Rain`: more slide, softer brakes) comes on once the road is properly wet. The ClearWeatherOnly
    /// setting keeps it dry.
    /// </summary>
    public sealed class WeatherView
    {
        public const float SpellSeconds = 240f;
        const int Streaks = 650;
        const float BoxW = 26f, BoxH = 14f;

        readonly Transform rig;
        readonly Transform[] layers = new Transform[2];
        readonly MeshRenderer[] renderers = new MeshRenderer[2];
        readonly Material rainMat;
        readonly CityBuilder city;
        readonly Atmosphere sky;
        float fall;
        bool forced, forcedOn;
        Vector3 lastCam;

        /// <summary>It's raining now (the streaks are falling).</summary>
        public bool Raining { get; private set; }
        /// <summary>How wet the streets are, 0...1 (lags the rain both ways).</summary>
        public float Wetness { get; private set; }
        /// <summary>Round 8 thunderstorms: wind 0...1 blows the streaks sideways and drives them down faster.</summary>
        public float Wind { get; set; }
        /// <summary>The sim's weather: wet-road grip once the road is properly wet.</summary>
        public Weather SimWeather => Wetness > 0.5f ? Weather.Rain : Weather.Clear;

        public WeatherView(Transform parent, CityBuilder city, Atmosphere sky)
        {
            this.city = city;
            this.sky = sky;
            rig = new GameObject("Rain").transform;
            rig.SetParent(parent, false);
            rainMat = Mats.Fx("fx.rain", new Color(0.75f, 0.8f, 0.9f, 0.32f), Textures.Streak(), 10);
            var mesh = BuildMesh();
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("RainLayer" + i);
                go.transform.SetParent(rig, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = rainMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                layers[i] = go.transform;
                renderers[i] = r;
            }
            rig.gameObject.SetActive(false);
        }

        /// <summary>Streaks scattered in a box; each is a thin vertical quad in the rig's XY plane (the rig turns to face the camera).</summary>
        static Mesh BuildMesh()
        {
            var rng = new System.Random(1234);
            var v = new Vector3[Streaks * 4];
            var uv = new Vector2[Streaks * 4];
            var c = new Color32[Streaks * 4];
            var t = new int[Streaks * 6];
            for (int i = 0; i < Streaks; i++)
            {
                var p = new Vector3(((float)rng.NextDouble() - 0.5f) * BoxW, (float)rng.NextDouble() * BoxH, ((float)rng.NextDouble() - 0.5f) * BoxW);
                float len = 0.45f + 0.35f * (float)rng.NextDouble(), w = 0.012f + 0.01f * (float)rng.NextDouble();
                // Near drops are cut so they don't smear across the lens.
                if (new Vector2(p.x, p.z).sqrMagnitude < 2.2f) p.x += p.x >= 0 ? 1.6f : -1.6f;
                int k = i * 4;
                v[k] = p + new Vector3(-w, 0, 0); v[k + 1] = p + new Vector3(-w, len, 0); v[k + 2] = p + new Vector3(w, len, 0); v[k + 3] = p + new Vector3(w, 0, 0);
                uv[k] = new Vector2(0, 0); uv[k + 1] = new Vector2(0, 1); uv[k + 2] = new Vector2(1, 1); uv[k + 3] = new Vector2(1, 0);
                byte a = (byte)(150 + rng.Next(105));
                c[k] = c[k + 1] = c[k + 2] = c[k + 3] = new Color32(255, 255, 255, a);
                t[i * 6] = k; t[i * 6 + 1] = k + 1; t[i * 6 + 2] = k + 2; t[i * 6 + 3] = k; t[i * 6 + 4] = k + 2; t[i * 6 + 5] = k + 3;
            }
            var m = new Mesh { name = "rain" };
            m.vertices = v; m.uv = uv; m.colors32 = c; m.triangles = t;
            m.bounds = new Bounds(new Vector3(0, BoxH * 0.5f, 0), new Vector3(BoxW + 4, BoxH + 4, BoxW + 4));
            return m;
        }

        /// <summary>Force rain on or off (the smoke test, photo setups). `instant` soaks or dries the street at once.</summary>
        public void SetRain(bool on, bool instant = false)
        {
            forced = true;
            forcedOn = on;
            if (instant) Wetness = on ? 1f : 0f;
        }

        /// <summary>Back to the rolled schedule.</summary>
        public void Release() => forced = false;

        /// <summary>Preview shots (no frame loop): soaked streets, full overcast, rain hung in front of a fixed eye.</summary>
        public void PlaceForShot(Vector3 eye, Vector3 at)
        {
            SetRain(true, instant: true);
            Raining = true;
            sky.Overcast = 1f;
            city?.SetWet(1f);
            rainMat.color = new Color(0.75f, 0.8f, 0.9f, 0.32f);
            rig.gameObject.SetActive(true);
            var f = at - eye;
            float yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            rig.SetPositionAndRotation(eye + Vector3.down * (BoxH * 0.45f), Quaternion.Euler(0, yaw, 0));
            layers[0].localPosition = new Vector3(0, -3f, 0);
            layers[1].localPosition = new Vector3(0, BoxH - 3f, 0);
        }

        /// <summary>The scheduled weather for this moment of play (Roll per four-minute spell).</summary>
        public static bool RainDue(double playSeconds, ulong seed)
        {
            ulong spell = (ulong)System.Math.Max(0, (long)(playSeconds / SpellSeconds));
            return WeatherExtensions.Roll(seed * 1_000_003UL + spell) == Weather.Rain;
        }

        public void Tick(float dt, Camera cam, double playSeconds, bool clearOnly, bool reducedMotion)
        {
            bool want = forced ? forcedOn : !clearOnly && RainDue(playSeconds, 7);
            if (clearOnly && !forced) want = false;
            Raining = want;
            // Streets soak in ~25 s and dry in ~60 s.
            Wetness = Mathf.MoveTowards(Wetness, want ? 1f : 0f, dt * (want ? 0.04f : 0.017f));
            sky.Overcast = Mathf.MoveTowards(sky.Overcast, want ? 1f : 0f, dt * 0.08f);
            city?.SetWet(Wetness);

            bool show = Raining || rainMat.color.a > 0.01f;
            if (rig.gameObject.activeSelf != show) rig.gameObject.SetActive(show);
            if (!show) return;
            var c = rainMat.color;
            c.a = Mathf.MoveTowards(c.a, Raining ? 0.32f : 0f, dt * 0.25f);
            rainMat.color = c;

            var ct = cam.transform;
            var camPos = ct.position;
            var vel = dt > 0 ? (camPos - lastCam) / dt : Vector3.zero;
            lastCam = camPos;
            // Face the camera; lean the streaks against the car's motion (less with reduced motion).
            float yaw = ct.eulerAngles.y;
            var localVel = Quaternion.Euler(0, -yaw, 0) * vel;
            float lean = Mathf.Clamp(localVel.z * (reducedMotion ? 0.3f : 0.9f), -25f, 25f);
            rig.SetPositionAndRotation(camPos + Vector3.down * (BoxH * 0.45f), Quaternion.Euler(-lean, yaw, Wind * 24f));
            fall = (fall + dt * 11f * (1f + 0.6f * Wind)) % BoxH;
            layers[0].localPosition = new Vector3(0, -fall, 0);
            layers[1].localPosition = new Vector3(0, BoxH - fall, 0);
        }
    }
}
