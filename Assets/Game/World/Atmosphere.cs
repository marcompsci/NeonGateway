using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonGateway
{
    /// <summary>
    /// Sun, sky, fog and post-processing (ACES tonemapping, bloom for the neon and lamps, a touch
    /// of vignette), all built at runtime. SetHour drives the day-night cycle: sun angle and colour,
    /// ambient light, fog, and the emission of windows, signs and street lamps.
    /// Round 4 (California): a clear, high-contrast midday with a deep blue sky and long sight lines to the hills;
    /// a saturated golden hour and a warm evening haze; a morning marine layer that rolls in thick over the bay and
    /// the beach (thinner up on the hills) and burns off by late morning; a realtime reflection probe that follows
    /// the camera for the cars' paint and the towers' glass. The night neon and the rain look are unchanged.
    /// Round 5 (sky): a cloud dome over the skybox (NeonGetaway/SkyDome) - fair-weather cumulus by day that turn gold
    /// and pink at sunset and close into a grey deck in the rain, stars and a moon at night, and lightning in heavy
    /// rain (the clouds flash from inside, a cold light washes the street for a moment).
    /// </summary>
    public sealed class Atmosphere
    {
        public Light Sun { get; private set; }
        Material sky;
        Bloom bloom;
        ColorAdjustments grade;
        WhiteBalance balance;
        SplitToning split;
        FilmGrain grain;
        static readonly int RimId = Shader.PropertyToID("_NGRim");
        static readonly int NightId = Shader.PropertyToID("_NGNight");
        /// <summary>The camera's far plane: fog ends before it (Bootstrap sets it from the graphics setting).</summary>
        public float ViewDistance { get; set; } = 3000f;
        /// <summary>Round 9: stretches the haze (1 = normal). Aircraft and the state renders raise it to see the region.</summary>
        public float FogScale { get; set; } = 1f;
        /// <summary>Round 11: the camera's height above sea level (m) when it is up in the air (aircraft, sky renders; 0 on the
        /// street). The haze is then measured from the ground below rather than from the eye: clear straight down, deepening
        /// toward the horizon (aerial perspective), so the state reads clearly from above instead of through a white wash.</summary>
        public float Altitude { get; set; }
        /// <summary>Round 8 weather events: a dense marine fog bank (0…1, over the bay neighbourhoods at night) and a
        /// heatwave (0…1: hazy, warm light). Set before SetHour.</summary>
        public float FogBank { get; set; }
        public float Heat { get; set; }
        /// <summary>The marine layer now, 0…1 (also drives the fog banks through CityBuilder.MarineLayer).</summary>
        public float Marine { get; private set; }
        ReflectionProbe probe;
        Material dome;
        Light lightning;
        float nextFlash = -1f, flashStart = -10f, flashForced;
        /// <summary>Lightning brightness now (0 = none).</summary>
        public float Flash { get; private set; }
        /// <summary>Preview renders: keep a forced flash at its peak (there is no frame loop to time it).</summary>
        public bool HoldLightning { get; set; }
        /// <summary>Flashes so far (for the smoke test).</summary>
        public int Flashes { get; private set; }
        /// <summary>The sky dome is in use (its shader was found).</summary>
        public bool HasDome => dome != null;
        /// <summary>Cloud cover shown now, 0..1.</summary>
        public float CloudCover { get; private set; }
        Vector3 probeAt = new Vector3(1e6f, 0, 0);
        float probeHour = -10f, probeClock;
        Vector3 focus = new Vector3(400f, 0f, 300f);
        readonly List<(Material mat, Color day, Color night)> glow;
        readonly List<Light> lampLights = new List<Light>();
        public float Night { get; private set; }
        /// <summary>Rain clouds, 0 (clear) … 1 (heavy overcast): a dimmer, flatter, greyer day; the night look stays.</summary>
        public float Overcast { get; set; }
        /// <summary>Photo-mode grade preset (0 = the normal look).</summary>
        public int Grade { get; private set; }
        public static readonly string[] GradeNames = { "Normal", "Noir", "Golden", "Cool neon", "Vivid", "Faded" };
        float gradeSat, gradeContrast, gradeTemp, gradeExposure;

        /// <summary>Photo mode filters, applied on top of the time-of-day grade.</summary>
        public void SetGrade(int preset)
        {
            Grade = Mathf.Clamp(preset, 0, GradeNames.Length - 1);
            switch (Grade)
            {
                case 1: gradeSat = -100f; gradeContrast = 22f; gradeTemp = 0f; gradeExposure = 0.05f; break;
                case 2: gradeSat = 8f; gradeContrast = 6f; gradeTemp = 28f; gradeExposure = 0.1f; break;
                case 3: gradeSat = 18f; gradeContrast = 10f; gradeTemp = -30f; gradeExposure = 0f; break;
                case 4: gradeSat = 35f; gradeContrast = 18f; gradeTemp = 0f; gradeExposure = 0.05f; break;
                case 5: gradeSat = -35f; gradeContrast = -18f; gradeTemp = 6f; gradeExposure = 0.15f; break;
                default: gradeSat = gradeContrast = gradeTemp = gradeExposure = 0f; break;
            }
            if (grade != null)
            {
                grade.saturation.value = -6f + gradeSat;
                grade.contrast.value = 14f + gradeContrast;
            }
            SetHour(currentHour);
        }

        public Atmosphere(Transform parent, List<(Material, Color, Color)> nightGlow, List<Vector3> lamps)
        {
            glow = nightGlow;
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(parent, false);
            Sun = sunGo.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 0.85f;
            Sun.shadowBias = 0.04f;
            Sun.shadowNormalBias = 0.3f;
            RenderSettings.sun = Sun;

            sky = Resources.Load<Material>("Materials/NGSky");
            if (sky != null)
            {
                sky = new Material(sky);
                RenderSettings.skybox = sky;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 120f;
            RenderSettings.fogEndDistance = 520f;
            RenderSettings.reflectionIntensity = 0.9f;

            var volGo = new GameObject("Post");
            volGo.transform.SetParent(parent, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            // Cinematic grade, cheap on mobile: everything but bloom and grain is baked into the
            // colour-grading LUT (one texture lookup in the final pass). Filmic ACES curve, a
            // touch less saturation (skin doesn't go orange), cool shadows and warm highlights,
            // gentle contrast, soft bloom at quarter resolution and a light film grain.
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.6f);
            bloom.scatter.Override(0.62f);
            bloom.highQualityFiltering.Override(false);
            bloom.downscale.Override(BloomDownscaleMode.Quarter);
            bloom.maxIterations.Override(5);
            grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.Override(0.2f);
            grade.contrast.Override(14f);
            grade.saturation.Override(-6f);
            balance = profile.Add<WhiteBalance>(true);
            balance.temperature.Override(4f);
            balance.tint.Override(1f);
            split = profile.Add<SplitToning>(true);
            split.shadows.Override(new Color(0.42f, 0.5f, 0.62f));
            split.highlights.Override(new Color(0.62f, 0.53f, 0.42f));
            split.balance.Override(-15f);
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.97f, 0.99f, 1.04f, -0.02f));
            smh.midtones.Override(new Vector4(1f, 1f, 1f, 0f));
            smh.highlights.Override(new Vector4(1.03f, 1.0f, 0.96f, 0f));
            grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.14f);
            grain.response.Override(0.85f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.24f);
            vig.smoothness.Override(0.45f);
            vol.sharedProfile = profile;

            // Reflections: one realtime probe that follows the camera, re-rendered a face a frame when the light
            // changes or the camera has moved on.
            var probeGo = new GameObject("ReflectionProbe");
            probeGo.transform.SetParent(parent, false);
            probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution = 128;
            probe.size = new Vector3(4000f, 1500f, 4000f);
            probe.nearClipPlane = 0.5f;
            probe.farClipPlane = 900f;
            probe.hdr = true;
            probe.intensity = 1f;
            probe.boxProjection = false;

            MakeDome(parent);

            // A few real lights on the nearest lamps (mobile URP keeps a small per-object budget).
            for (int i = 0; i < 6; i++)
            {
                var lg = new GameObject("LampLight");
                lg.transform.SetParent(parent, false);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 20f;
                l.color = new Color(1f, 0.82f, 0.6f);
                l.shadows = LightShadows.None;
                l.enabled = false;
                lampLights.Add(l);
            }
            this.lamps = lamps;
        }

        readonly List<Vector3> lamps;
        readonly int[] nearest = new int[6];
        readonly float[] nearestD = new float[6];

        /// <summary>Street lamp head positions (for previews that want a figure under a lamp).</summary>
        public IReadOnlyList<Vector3> Lamps => lamps;

        /// <summary>Hour 0-24.</summary>
        public void SetHour(float hour)
        {
            // Sun: rises at 6, sets at 20, highest at 13 (a Californian summer day, the sun to the south).
            float day = Mathf.InverseLerp(6f, 20f, hour);
            float elev = Mathf.Sin(Mathf.Clamp01(day) * Mathf.PI) * 66f;
            bool up = hour > 6f && hour < 20f;
            // Round 9: geo north is the sim's -z (Port Aurora is San Francisco turned half round, see NeonCore SolaraFrame), so
            // the sun turns with the map: up over the East Bay hills, south at noon, down over the Sundown Ocean.
            float azim = Mathf.Lerp(-110f, 110f, Mathf.Clamp01(day)) + 30f + 180f;
            Sun.transform.rotation = Quaternion.Euler(up ? Mathf.Max(elev, 4f) : 35f, azim, 0f);
            float golden = up ? Mathf.Clamp01(1f - elev / 22f) : 0f;
            Night = up ? Mathf.Clamp01(1f - elev / 8f) * 0.6f : 1f;
            if (hour > 19.5f || hour < 6.5f) Night = Mathf.Max(Night, hour > 12 ? Mathf.InverseLerp(19.5f, 20.5f, hour) : Mathf.InverseLerp(6.5f, 5.5f, hour));
            bool evening = hour > 13f;

            // The marine layer: in before dawn, thickest around 7, burnt off by 11; thinner on the hills.
            float marine = hour < 12f ? Mathf.Clamp01(Mathf.InverseLerp(11f, 8.5f, hour)) * Mathf.Clamp01(Mathf.InverseLerp(4f, 6f, hour)) : 0f;
            float lowland = Mathf.Clamp01(1f - (focus.z - 300f) / 300f) * 0.6f + (focus.x > 950f ? 0.4f : 0.2f);
            Marine = marine * Mathf.Clamp01(0.45f + lowland) * (1f - Overcast);
            CityBuilder.MarineLayer = Mathf.Max(Marine, FogBank);   // round 8: the fog bank rolls the banks in too

            var noon = new Color(1f, 0.97f, 0.92f);
            var dusk = evening ? new Color(1f, 0.56f, 0.26f) : new Color(1f, 0.7f, 0.45f);
            var moon = new Color(0.45f, 0.55f, 0.8f);
            var hazeSun = new Color(0.92f, 0.9f, 0.86f);
            Sun.color = up ? Color.Lerp(Color.Lerp(Color.Lerp(noon, dusk, golden), hazeSun, Marine * 0.6f), new Color(0.78f, 0.8f, 0.84f), Overcast * 0.7f) : moon;
            Sun.intensity = (up ? Mathf.Lerp(1.9f, 0.85f, golden) : 0.18f) * (1f - 0.55f * Overcast * (1f - Night)) * (1f - 0.45f * Marine);
            Sun.shadowStrength = Mathf.Lerp(0.9f, 0.35f, Mathf.Max(Overcast, Marine * 0.7f) * (1f - Night));

            // Trilight ambient (what people's SH lighting comes from): a deep clear blue sky above at midday, a warm
            // bounce off the pale stucco and concrete below, gold at the ends of the day. Night: deep blue above, the
            // street bounce picks up the sodium lamps and the neon.
            var skyNoon = new Color(0.5f, 0.64f, 0.9f);
            var skyGold = new Color(0.66f, 0.5f, 0.46f);
            var marineSky = new Color(0.66f, 0.68f, 0.7f);
            RenderSettings.ambientSkyColor = Color.Lerp(Color.Lerp(Color.Lerp(skyNoon, skyGold, golden), marineSky, Marine), new Color(0.07f, 0.09f, 0.18f), Night);
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(Color.Lerp(new Color(0.56f, 0.56f, 0.56f), new Color(0.62f, 0.44f, 0.32f), golden), new Color(0.6f, 0.6f, 0.6f), Marine), new Color(0.1f, 0.07f, 0.12f), Night);
            RenderSettings.ambientGroundColor = Color.Lerp(Color.Lerp(new Color(0.26f, 0.23f, 0.19f), new Color(0.3f, 0.19f, 0.12f), golden), new Color(0.08f, 0.05f, 0.04f), Night);
            // People shaders: a faint rim from the city glow at night (cool) and the low sun at dusk (warm).
            Shader.SetGlobalColor(RimId, Color.Lerp(new Color(0.06f, 0.05f, 0.04f), new Color(0.4f, 0.2f, 0.08f), golden * (1f - Night)) + new Color(0.12f, 0.16f, 0.3f) * Night);
            Shader.SetGlobalFloat(NightId, Night);
            // Fog: a pale blue haze far off at midday, warm haze at golden hour, dense grey-white marine layer.
            var fogDay = new Color(0.72f, 0.8f, 0.9f);
            var fogGold = evening ? new Color(0.96f, 0.72f, 0.52f) : new Color(0.92f, 0.78f, 0.66f);
            var fogMarine = new Color(0.8f, 0.82f, 0.84f);
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(Color.Lerp(fogDay, fogGold, golden), fogMarine, Marine), new Color(0.04f, 0.05f, 0.1f), Night);
            float start = Mathf.Lerp(Mathf.Lerp(260f, 150f, golden), 25f, Marine);
            float end = Mathf.Lerp(Mathf.Lerp(2600f, 1700f, golden), 520f, Marine);
            end = Mathf.Lerp(end, 1500f, Night);
            if (Overcast > 0.001f)
            {
                // Rain clouds: a flatter, greyer sky light by day; at night only a little haze, so the neon still pops.
                float o = Overcast * (1f - 0.75f * Night);
                var grey = new Color(0.42f, 0.45f, 0.5f) * (1f - 0.85f * Night);
                RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, grey, o * 0.6f);
                RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, grey * 1.2f, o * 0.7f);
                start = Mathf.Lerp(start, 45f, Overcast);
                end = Mathf.Lerp(end, 380f, Overcast);
            }
            if (FogBank > 0.001f)
            {
                // Round 8: a fog night - a close grey wall, lit a little by the city at night.
                var bank = Color.Lerp(new Color(0.74f, 0.76f, 0.79f), new Color(0.15f, 0.16f, 0.2f), Night);
                RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, bank, FogBank * 0.9f);
                start = Mathf.Lerp(start, 6f, FogBank);
                end = Mathf.Lerp(end, 115f, FogBank);
            }
            if (Heat > 0.001f)
            {
                // Round 8: a heatwave - a warm, dusty haze that eats the far distance.
                RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, new Color(0.93f, 0.8f, 0.62f), Heat * 0.45f * (1f - Night));
                end = Mathf.Lerp(end, end * 0.55f, Heat * (1f - Night));
                Sun.intensity *= 1f + 0.12f * Heat;
            }
            float fogStart = start * FogScale, fogEnd = end * FogScale;
            if (Altitude > 40f)
            {
                // Round 11: aerial perspective. Fog starts about at the ground below and thins out over a visibility of
                // tens of km (less in the marine layer, rain or a fog bank, which keep their own close values).
                float k = Mathf.Clamp01((Altitude - 40f) / 900f) * (1f - Mathf.Max(Overcast, FogBank) * 0.8f);
                float clear = Altitude * 1.05f, vis = Altitude * 2.6f + 30000f * (1f - 0.6f * Marine);
                fogStart = Mathf.Max(fogStart, Mathf.Lerp(fogStart, clear, k));
                fogEnd = Mathf.Max(fogEnd, Mathf.Lerp(fogEnd, vis, k));
            }
            fogEnd = Mathf.Min(fogEnd, ViewDistance - 60f);
            RenderSettings.fogStartDistance = Mathf.Min(fogStart, fogEnd * 0.8f);
            RenderSettings.fogEndDistance = fogEnd;
            if (sky != null)
            {
                sky.SetFloat("_SunSize", 0.035f);
                sky.SetFloat("_AtmosphereThickness", Mathf.Lerp(Mathf.Lerp(0.82f, 1.65f, golden), 1.3f, Marine));
                sky.SetFloat("_Exposure", Mathf.Lerp(1.3f, 0.08f, Night) * (1f - 0.45f * Overcast));
                var tint = Color.Lerp(new Color(0.4f, 0.55f, 0.78f), new Color(0.55f, 0.5f, 0.5f), golden * 0.5f);
                sky.SetColor("_SkyTint", Color.Lerp(Color.Lerp(Color.Lerp(tint, new Color(0.45f, 0.47f, 0.5f), Overcast), new Color(0.6f, 0.62f, 0.64f), Marine), new Color(0.2f, 0.15f, 0.35f), Night));
                sky.SetColor("_GroundColor", Color.Lerp(new Color(0.52f, 0.5f, 0.46f), new Color(0.03f, 0.03f, 0.06f), Night));
            }
            foreach (var (mat, d, n) in glow) mat.SetColor("_EmissionColor", Color.Lerp(d, n, Night));
            if (bloom != null) bloom.intensity.value = Mathf.Lerp(0.3f, 1.15f, Night);
            if (grade != null)
            {
                grade.postExposure.value = Mathf.Lerp(0.15f, 0.5f, Night) + gradeExposure;
                // Midday is crisper and more saturated; the marine layer flattens it.
                grade.contrast.value = 14f + 8f * (1f - golden) * (1f - Night) * (1f - Marine) + gradeContrast;
                grade.saturation.value = -6f + 10f * (1f - Night) * (1f - Marine) + gradeSat;
            }
            if (balance != null) balance.temperature.value = Mathf.Lerp(Mathf.Lerp(2f, evening ? 14f : 8f, golden), -10f, Night) - 6f * Overcast * (1f - Night) - 5f * Marine + gradeTemp
                                                             + 12f * Heat * (1f - Night) - 4f * FogBank;   // round 8 weather events
            if (grain != null) grain.intensity.value = Mathf.Lerp(0.1f, 0.22f, Night);
            currentHour = hour;
            UpdateSky(hour);
        }

        float currentHour;

        // MARK: Sky dome, clouds, stars, lightning (round 5)

        void MakeDome(Transform parent)
        {
            var mat = Resources.Load<Material>("Materials/NGSkyDome");
            Shader sh = mat != null ? mat.shader : Shader.Find("NeonGetaway/SkyDome");
            if (sh == null || !sh.isSupported) return;
            dome = mat != null ? new Material(mat) : new Material(sh);
            dome.SetTexture("_Noise", CloudNoise());
            var go = new GameObject("SkyDome");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = DomeMesh();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = dome;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var lg = new GameObject("Lightning");
            lg.transform.SetParent(parent, false);
            lg.transform.rotation = Quaternion.Euler(70f, 30f, 0f);
            lightning = lg.AddComponent<Light>();
            lightning.type = LightType.Directional;
            lightning.color = new Color(0.75f, 0.82f, 1f);
            lightning.shadows = LightShadows.None;
            lightning.intensity = 0f;
            lightning.enabled = false;
        }

        /// <summary>A unit sphere (upper half and a skirt below the horizon); the shader projects it round the camera.</summary>
        static Mesh DomeMesh()
        {
            const int rings = 10, segs = 32;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i <= rings; i++)
            {
                float el = Mathf.Lerp(-0.25f, Mathf.PI / 2f, i / (float)rings);
                for (int k = 0; k <= segs; k++)
                {
                    float az = k * Mathf.PI * 2f / segs;
                    v.Add(new Vector3(Mathf.Cos(el) * Mathf.Cos(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Sin(az)));
                }
            }
            for (int i = 0; i < rings; i++)
                for (int k = 0; k < segs; k++)
                {
                    int a = i * (segs + 1) + k, b = a + segs + 1;
                    t.Add(a); t.Add(b); t.Add(a + 1); t.Add(a + 1); t.Add(b); t.Add(b + 1);
                }
            var m = new Mesh { name = "SkyDome" };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            // Never culled: it is drawn round whatever camera renders it.
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return m;
        }

        static Texture2D cloudTex;

        /// <summary>Tileable fractal value noise (256², five octaves) for the clouds.</summary>
        static Texture2D CloudNoise()
        {
            if (cloudTex != null) return cloudTex;
            const int N = 256;
            cloudTex = new Texture2D(N, N, TextureFormat.R8, true) { name = "fx.clouds", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var px = new byte[N * N];
            float Lattice(int x, int y, int period, int seed)
            {
                x = ((x % period) + period) % period; y = ((y % period) + period) % period;
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
            float Value(float u, float w, int period, int seed)
            {
                float x = u * period, y = w * period;
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0;
                fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
                float a = Mathf.Lerp(Lattice(x0, y0, period, seed), Lattice(x0 + 1, y0, period, seed), fx);
                float b = Mathf.Lerp(Lattice(x0, y0 + 1, period, seed), Lattice(x0 + 1, y0 + 1, period, seed), fx);
                return Mathf.Lerp(a, b, fy);
            }
            var vals = new float[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, w = y / (float)N;
                    float n = 0f, amp = 0.5f;
                    int period = 4;
                    for (int o = 0; o < 5; o++) { n += Value(u, w, period, o + 1) * amp; amp *= 0.5f; period *= 2; }
                    vals[y * N + x] = n;
                }
            // Rank-equalise: the texture's values are spread evenly over 0..1, so a cover of 0.35 really covers about
            // 35% of the sky (raw fBm bunches round the middle and the threshold misses it).
            var order = new int[N * N];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            System.Array.Sort((float[])vals.Clone(), order);
            for (int r = 0; r < order.Length; r++) px[order[r]] = (byte)(r * 255 / (order.Length - 1));
            cloudTex.SetPixelData(px, 0);
            cloudTex.Apply(true, true);
            return cloudTex;
        }

        /// <summary>A lightning flash now (strength 0..1.5) - previews and the smoke test.</summary>
        public void ForceLightning(float strength = 1f)
        {
            flashForced = strength;
            flashStart = Time.realtimeSinceStartup;
            Flashes++;
            UpdateSky(currentHour);
        }

        /// <summary>Clouds, sunset colours, stars and the moon, and lightning in heavy rain. Called from SetHour.</summary>
        void UpdateSky(float hour)
        {
            if (dome == null) return;
            float now = Time.realtimeSinceStartup;
            // Lightning: in heavy rain, every 6-20 s a double flicker (a bright strike, a dimmer echo).
            if (Overcast > 0.85f && flashForced <= 0f)
            {
                if (nextFlash < 0f || nextFlash > now + 30f) nextFlash = now + Random.Range(4f, 14f);
                if (now >= nextFlash) { flashStart = now; nextFlash = now + Random.Range(6f, 20f); Flashes++; }
            }
            float since = now - flashStart;
            float strength = flashForced > 0f ? flashForced : 1f;
            float f = since < 0f || since > 0.6f ? 0f
                    : since < 0.08f ? 1f : since < 0.16f ? 0.15f : since < 0.26f ? 0.7f : Mathf.Lerp(0.5f, 0f, (since - 0.26f) / 0.34f);
            if (HoldLightning) f = 1f;
            else if (since > 0.6f) flashForced = 0f;
            Flash = f * strength;
            if (lightning != null)
            {
                lightning.enabled = Flash > 0.01f;
                lightning.intensity = Flash * 2.2f;
            }

            var sunDir = -Sun.transform.forward;
            float golden = Mathf.Clamp01(1f - Mathf.Max(0f, sunDir.y) * 2.6f);
            float day = Mathf.Clamp01(sunDir.y * 5f + 0.4f) * (1f - Night);
            // Cover: a few fair-weather clouds most of the time (more in the afternoon), a closed deck in the rain.
            float fair = 0.32f + 0.12f * Mathf.Sin((hour - 9f) / 24f * Mathf.PI * 2f);
            CloudCover = Mathf.Clamp01(Mathf.Lerp(fair, 0.95f, Overcast) + Marine * 0.25f);
            dome.SetFloat("_Cover", CloudCover);
            // Colours: white tops and blue-grey bases by day; gold/salmon/pink at sunset; blue-black at night
            // (lit faintly by the city glow from below); grey-on-grey under rain.
            var dayLit = new Color(1.05f, 1.03f, 1f); var dayShade = new Color(0.62f, 0.67f, 0.76f);
            var sunsetLit = new Color(1.25f, 0.62f, 0.38f); var sunsetShade = new Color(0.55f, 0.36f, 0.46f);
            var nightLit = new Color(0.1f, 0.1f, 0.14f); var nightShade = new Color(0.05f, 0.05f, 0.08f);
            var rainLit = new Color(0.55f, 0.57f, 0.6f); var rainShade = new Color(0.3f, 0.32f, 0.35f);
            var lit = Color.Lerp(Color.Lerp(dayLit, sunsetLit, golden), nightLit, Night);
            var shade = Color.Lerp(Color.Lerp(dayShade, sunsetShade, golden), nightShade, Night);
            lit = Color.Lerp(lit, rainLit * (1f - 0.8f * Night), Overcast);
            shade = Color.Lerp(shade, rainShade * (1f - 0.8f * Night), Overcast);
            dome.SetColor("_CloudLit", lit);
            dome.SetColor("_CloudShade", shade);
            dome.SetColor("_SunCol", Sun.color * (day * (1f - Overcast)));
            dome.SetVector("_SunDir", sunDir);
            // The moon: up at night, opposite-ish the sun and a little south.
            var moonDir = Quaternion.Euler(0f, 160f, 0f) * new Vector3(-sunDir.x, Mathf.Abs(sunDir.y) * 0.8f + 0.25f, -sunDir.z);
            dome.SetVector("_MoonDir", moonDir.normalized);
            dome.SetFloat("_Stars", Night * (1f - Overcast) * (1f - Marine));
            dome.SetFloat("_Moon", Night * (1f - Overcast * 0.9f));
            dome.SetFloat("_Flash", Flash * 2.5f);
            dome.SetFloat("_Speed", 1f + 2.5f * Overcast);
            if (Flash > 0.01f)
            {
                RenderSettings.ambientSkyColor += new Color(0.5f, 0.55f, 0.7f) * Flash;
                RenderSettings.ambientEquatorColor += new Color(0.25f, 0.28f, 0.35f) * Flash;
            }
        }

        /// <summary>Turns the real point lights on for the lamps nearest the camera at night.</summary>
        public void UpdateLamps(Vector3 focus)
        {
            this.focus = focus;
            UpdateProbe(focus);
            bool on = Night > 0.5f;
            if (!on) { foreach (var l in lampLights) l.enabled = false; return; }
            // The nearest few, picked without sorting (no closure, no allocation).
            int n = lampLights.Count;
            for (int i = 0; i < n; i++) { nearest[i] = -1; nearestD[i] = float.MaxValue; }
            for (int j = 0; j < lamps.Count; j++)
            {
                float dd = (lamps[j] - focus).sqrMagnitude;
                if (dd >= nearestD[n - 1]) continue;
                int k = n - 1;
                while (k > 0 && nearestD[k - 1] > dd) { nearestD[k] = nearestD[k - 1]; nearest[k] = nearest[k - 1]; k--; }
                nearestD[k] = dd; nearest[k] = j;
            }
            for (int i = 0; i < n; i++)
            {
                var l = lampLights[i];
                l.enabled = nearest[i] >= 0;
                if (l.enabled) { l.transform.position = lamps[nearest[i]]; l.intensity = 55f * Night; }
            }
        }

        /// <summary>Re-renders the reflection probe (a face a frame) when the camera moved on or the light changed.</summary>
        void UpdateProbe(Vector3 at)
        {
            if (probe == null) return;
            probeClock += 0.5f;
            bool moved = (at - probeAt).sqrMagnitude > 140f * 140f;
            bool light = Mathf.Abs(Mathf.DeltaAngle(currentHour * 15f, probeHour * 15f)) > 7.5f;
            if (!moved && !light && probeClock < 20f) return;
            probeAt = at;
            probeHour = currentHour;
            probeClock = 0;
            probe.transform.position = at + Vector3.up * 3f;
            probe.RenderProbe();
        }

        /// <summary>For preview renders (no frame loop): place the probe and render all its faces now.</summary>
        public void ProbeForShot(Vector3 at)
        {
            if (probe == null) return;
            focus = at;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.transform.position = at + Vector3.up * 3f;
            probe.RenderProbe();
        }
    }
}
