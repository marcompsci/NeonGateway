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
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.8f);
            bloom.scatter.Override(0.65f);
            grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.Override(0.15f);
            grade.contrast.Override(12f);
            grade.saturation.Override(8f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.5f);
            vol.sharedProfile = profile;

            // A few real lights on the nearest lamps (mobile URP keeps a small per-object budget).
            for (int i = 0; i < 6; i++)
            {
                var lg = new GameObject("LampLight");
                lg.transform.SetParent(parent, false);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 16f;
                l.color = new Color(1f, 0.82f, 0.6f);
                l.shadows = LightShadows.None;
                l.enabled = false;
                lampLights.Add(l);
            }
            this.lamps = lamps;
        }

        readonly List<Vector3> lamps;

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

            RenderSettings.ambientSkyColor = Color.Lerp(Color.Lerp(new Color(0.55f, 0.65f, 0.8f), new Color(0.6f, 0.45f, 0.45f), golden), new Color(0.07f, 0.08f, 0.16f), Night);
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(new Color(0.5f, 0.52f, 0.55f), new Color(0.55f, 0.4f, 0.3f), golden), new Color(0.09f, 0.06f, 0.12f), Night);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.22f, 0.21f, 0.2f), new Color(0.03f, 0.03f, 0.05f), Night);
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
            if (bloom != null) bloom.intensity.value = Mathf.Lerp(0.5f, 1.3f, Night);
            if (grade != null) grade.postExposure.value = Mathf.Lerp(0.15f, 0.45f, Night);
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
                if (l.enabled) { l.transform.position = lamps[i]; l.intensity = 9f * Night; }
            }
        }
    }
}
