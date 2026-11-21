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
        readonly List<(Material mat, Color day, Color night)> glow;
        readonly List<Light> lampLights = new List<Light>();
        public float Night { get; private set; }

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

        /// <summary>Street lamp head positions (for previews that want a figure under a lamp).</summary>
        public IReadOnlyList<Vector3> Lamps => lamps;

        /// <summary>Hour 0-24.</summary>
        public void SetHour(float hour)
        {
            // Sun: rises at 6, sets at 20, highest at 13.
            float day = Mathf.InverseLerp(6f, 20f, hour);
            float elev = Mathf.Sin(Mathf.Clamp01(day) * Mathf.PI) * 62f;
            bool up = hour > 6f && hour < 20f;
            float azim = Mathf.Lerp(-110f, 110f, Mathf.Clamp01(day)) + 30f;
            Sun.transform.rotation = Quaternion.Euler(up ? Mathf.Max(elev, 4f) : 35f, azim, 0f);
            float golden = up ? Mathf.Clamp01(1f - elev / 25f) : 0f;
            Night = up ? Mathf.Clamp01(1f - elev / 8f) * 0.6f : 1f;
            if (hour > 19.5f || hour < 6.5f) Night = Mathf.Max(Night, hour > 12 ? Mathf.InverseLerp(19.5f, 20.5f, hour) : Mathf.InverseLerp(6.5f, 5.5f, hour));

            var noon = new Color(1f, 0.96f, 0.9f);
            var dusk = new Color(1f, 0.6f, 0.35f);
            var moon = new Color(0.45f, 0.55f, 0.8f);
            Sun.color = up ? Color.Lerp(noon, dusk, golden) : moon;
            Sun.intensity = up ? Mathf.Lerp(1.6f, 0.7f, golden) : 0.18f;

            // Trilight ambient (what people's SH lighting comes from): a brighter, bluer sky above,
            // a neutral horizon and a darker warm bounce from the street, so faces and bodies get
            // form (lit tops of heads and shoulders, shaded chins) even in the shade. Night: the
            // sky goes deep blue and the street bounce picks up the sodium lamps and the neon.
            RenderSettings.ambientSkyColor = Color.Lerp(Color.Lerp(new Color(0.6f, 0.7f, 0.88f), new Color(0.62f, 0.48f, 0.5f), golden), new Color(0.07f, 0.09f, 0.18f), Night);
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(new Color(0.54f, 0.55f, 0.57f), new Color(0.55f, 0.4f, 0.32f), golden), new Color(0.1f, 0.07f, 0.12f), Night);
            RenderSettings.ambientGroundColor = Color.Lerp(Color.Lerp(new Color(0.2f, 0.18f, 0.16f), new Color(0.24f, 0.16f, 0.11f), golden), new Color(0.08f, 0.05f, 0.04f), Night);
            // People shaders: a faint rim from the city glow at night (cool) and the low sun at dusk (warm).
            Shader.SetGlobalColor(RimId, Color.Lerp(new Color(0.06f, 0.05f, 0.04f), new Color(0.35f, 0.18f, 0.08f), golden * (1f - Night)) + new Color(0.12f, 0.16f, 0.3f) * Night);
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(new Color(0.68f, 0.74f, 0.82f), new Color(0.85f, 0.6f, 0.5f), golden), new Color(0.04f, 0.05f, 0.1f), Night);
            if (sky != null)
            {
                sky.SetFloat("_SunSize", 0.035f);
                sky.SetFloat("_AtmosphereThickness", Mathf.Lerp(0.9f, 1.5f, golden));
                sky.SetFloat("_Exposure", Mathf.Lerp(1.25f, 0.08f, Night));
                sky.SetColor("_SkyTint", Color.Lerp(new Color(0.5f, 0.55f, 0.65f), new Color(0.2f, 0.15f, 0.35f), Night));
                sky.SetColor("_GroundColor", Color.Lerp(new Color(0.4f, 0.4f, 0.42f), new Color(0.03f, 0.03f, 0.06f), Night));
            }
            foreach (var (mat, d, n) in glow) mat.SetColor("_EmissionColor", Color.Lerp(d, n, Night));
            if (bloom != null) bloom.intensity.value = Mathf.Lerp(0.35f, 1.15f, Night);
            if (grade != null) grade.postExposure.value = Mathf.Lerp(0.2f, 0.5f, Night);
            if (balance != null) balance.temperature.value = Mathf.Lerp(Mathf.Lerp(0f, 10f, golden), -10f, Night);
            if (grain != null) grain.intensity.value = Mathf.Lerp(0.12f, 0.22f, Night);
        }

        /// <summary>Turns the real point lights on for the lamps nearest the camera at night.</summary>
        public void UpdateLamps(Vector3 focus)
        {
            bool on = Night > 0.5f;
            if (!on) { foreach (var l in lampLights) l.enabled = false; return; }
            lamps.Sort((a, b) => (a - focus).sqrMagnitude.CompareTo((b - focus).sqrMagnitude));
            for (int i = 0; i < lampLights.Count; i++)
            {
                var l = lampLights[i];
                l.enabled = i < lamps.Count;
                if (l.enabled) { l.transform.position = lamps[i]; l.intensity = 55f * Night; }
            }
        }
    }
}
