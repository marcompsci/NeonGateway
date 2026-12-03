using System;
using System.Collections.Generic;
using System.Threading;
using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 gunfire effects, all pooled (no allocation per shot): muzzle flashes (glow sprites, a frame or two),
    /// tracers (fast streak particles from the muzzle to the impact), impact sparks off walls and metal, dust puffs off
    /// the ground, and a small dark cloth puff on a body hit (no blood: non-gratuitous by design), plus spent casings.
    /// </summary>
    public sealed class CombatFx
    {
        readonly FxParticles tracers, sparks, dust, casings;
        readonly GlowSprites flashes;
        struct Flash { public Vector3 P; public float T, Size; }
        readonly Flash[] live = new Flash[24];
        int liveCount;
        public int Shots { get; private set; }
        public int Impacts { get; private set; }

        public CombatFx(Transform parent)
        {
            var root = new GameObject("CombatFx").transform;
            root.SetParent(parent, false);
            tracers = new FxParticles(root, "Tracers", 96, Mats.Fx("fx.tracer", Color.white, Textures.Streak(), 8), 0f, 0f, true);
            sparks = new FxParticles(root, "ImpactSparks", 160, Mats.Fx("fx.sparks", Color.white, Textures.Streak(), 6), 9.8f, 0.6f, true);
            dust = new FxParticles(root, "ImpactDust", 120, Mats.Fx("fx.smoke", new Color(0.82f, 0.82f, 0.85f, 1f), Textures.SoftDot(), 5), -0.3f, 1.8f, false);
            casings = new FxParticles(root, "Casings", 48, Mats.Fx("fx.casing", new Color(1f, 0.85f, 0.45f, 1f), Textures.SoftDot(), 5), 9.8f, 0.3f, false);
            flashes = new GlowSprites(root, "MuzzleFlashes", 24, Mats.Fx("fx.glow", Color.white, Textures.SoftDot(), 7));
            // Round 11: a budget of two real lights for the flashes (the newest shots near the camera light the shooter and
            // the street for a frame or three) and one soft fill that makes a night fight readable while aiming.
            for (int i = 0; i < flashLights.Length; i++)
            {
                var lg = new GameObject("MuzzleLight");
                lg.transform.SetParent(root, false);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point; l.range = 7f; l.color = new Color(1f, 0.78f, 0.45f); l.shadows = LightShadows.None; l.enabled = false;
                flashLights[i] = l;
            }
            var fg = new GameObject("NightFill");
            fg.transform.SetParent(root, false);
            fill = fg.AddComponent<Light>();
            fill.type = LightType.Point; fill.range = 20f; fill.color = new Color(0.78f, 0.84f, 1f); fill.shadows = LightShadows.None; fill.enabled = false;
        }

        readonly Light[] flashLights = new Light[2];
        readonly float[] flashLeft = new float[2];
        readonly Light fill;
        int nextLight;
        Vector3 camAt;
        static readonly int NightId = Shader.PropertyToID("_NGNight");
        /// <summary>Round 11: real flash lights lit so far (smoke test).</summary>
        public int FlashLightsLit { get; private set; }
        public bool FillOn => fill != null && fill.enabled;

        /// <summary>Round 11: a soft cool fill above and ahead of the shooter while aiming at night (`amount` 0..1, scaled
        /// by the night), so people read against the dark street; off by day.</summary>
        public void NightFill(Vector3 at, float amount)
        {
            float night = Shader.GetGlobalFloat(NightId);
            float a = amount * Mathf.Clamp01((night - 0.3f) / 0.5f);
            fill.enabled = a > 0.01f;
            if (!fill.enabled) return;
            fill.transform.position = at;
            fill.intensity = 34f * a;
        }

        void FlashLight(Vector3 at, bool suppressed)
        {
            if (suppressed || (at - camAt).sqrMagnitude > 45f * 45f) return;   // only flashes near the camera light things
            var l = flashLights[nextLight];
            flashLeft[nextLight] = 0.07f;
            l.transform.position = at;
            l.intensity = 14f;
            l.enabled = true;
            nextLight = (nextLight + 1) % flashLights.Length;
            FlashLightsLit++;
        }

        /// <summary>A shot from `muzzle` toward `end`; `hit` what it struck (0 nothing, 1 wall, 2 body, 3 metal/car).</summary>
        public void Shot(Vector3 muzzle, Vector3 end, int hit, bool suppressed, bool reduced)
        {
            Shots++;
            FlashLight(muzzle, suppressed);
            if (liveCount < live.Length && !suppressed) live[liveCount++] = new Flash { P = muzzle, T = 0.05f, Size = 0.45f };
            else if (liveCount < live.Length) live[liveCount++] = new Flash { P = muzzle, T = 0.03f, Size = 0.15f };
            var d = end - muzzle;
            float len = d.magnitude;
            if (len > 0.5f)
            {
                var dir = d / len;
                // One streak running down the line (fast enough to read as a tracer, short-lived).
                float speed = Mathf.Min(320f, len / 0.06f);
                tracers.Emit(muzzle + dir * 0.4f, dir * speed, Mathf.Min(0.08f, len / speed), 0.035f, 0.02f, new Color(1f, 0.85f, 0.55f, 0.9f));
            }
            casings.Emit(muzzle - (len > 0 ? d / len : Vector3.forward) * 0.25f + Vector3.up * 0.02f, new Vector3(UnityEngine.Random.Range(0.6f, 1.4f), 1.6f, UnityEngine.Random.Range(-0.4f, 0.4f)), 0.6f, 0.025f, 0.02f, new Color(1f, 0.82f, 0.4f, 1f));
            if (hit > 0) Impact(end, len > 0 ? -d / len : Vector3.up, hit, reduced);
        }

        public void Impact(Vector3 at, Vector3 normal, int kind, bool reduced)
        {
            Impacts++;
            int n = reduced ? 3 : 7;
            if (kind == 2)
            {
                // A body hit: a dark cloth puff only.
                for (int i = 0; i < 3; i++) dust.Emit(at, (normal + UnityEngine.Random.insideUnitSphere * 0.5f) * 0.8f, 0.35f, 0.06f, 0.22f, new Color(0.25f, 0.24f, 0.26f, 0.5f));
                return;
            }
            for (int i = 0; i < n; i++)
            {
                var v = (normal + UnityEngine.Random.insideUnitSphere * 0.8f).normalized * UnityEngine.Random.Range(3f, 8f);
                sparks.Emit(at, v, UnityEngine.Random.Range(0.12f, 0.3f), 0.025f, 0.012f, new Color(1f, 0.75f, 0.35f, 1f));
            }
            for (int i = 0; i < (kind == 3 ? 1 : 3); i++)
                dust.Emit(at + normal * 0.05f, (normal + UnityEngine.Random.insideUnitSphere * 0.6f) * 0.9f, UnityEngine.Random.Range(0.5f, 0.9f), 0.08f, 0.45f, new Color(0.75f, 0.72f, 0.68f, 0.45f));
        }

        public void Tick(float dt, Camera cam)
        {
            tracers.Tick(dt, cam);
            sparks.Tick(dt, cam);
            dust.Tick(dt, cam);
            casings.Tick(dt, cam);
            if (cam != null) camAt = cam.transform.position;
            for (int i = 0; i < flashLights.Length; i++)
            {
                if (!flashLights[i].enabled) continue;
                flashLeft[i] -= dt;
                if (flashLeft[i] <= 0f) flashLights[i].enabled = false;
                else flashLights[i].intensity = 14f * Mathf.Clamp01(flashLeft[i] / 0.07f);
            }
            flashes.Begin(cam);
            for (int i = 0; i < liveCount;)
            {
                live[i].T -= dt;
                if (live[i].T <= 0f) { live[i] = live[--liveCount]; continue; }
                flashes.Add(live[i].P, live[i].Size * (0.7f + UnityEngine.Random.value * 0.6f), new Color32(255, 210, 140, 255));
                i++;
            }
            flashes.End();
        }

        public void Clear()
        {
            tracers.Clear(); sparks.Clear(); dust.Clear(); casings.Clear(); liveCount = 0;
            foreach (var l in flashLights) l.enabled = false;
            fill.enabled = false;
        }
    }

    /// <summary>
    /// Round 9 Heartline look and sound: colour drains (a global post-processing volume whose weight follows the
    /// slow-down), a dark vignette closes in, everything goes muffled (a low-pass on the listener), and people show
    /// through walls with an additive rim: red for threats, white for everyone else, blue for police. The rim is an
    /// extra material slot added to a person's renderers while revealed (cached per view, added and removed only when
    /// the state changes).
    /// </summary>
    public sealed class PulseFx
    {
        readonly Volume volume;
        readonly AudioLowPassFilter lowPass;
        readonly Material red, white, blue;
        static readonly int PulseId = Shader.PropertyToID("_Pulse");
        readonly Dictionary<HumanView, Renderer[]> renderers = new Dictionary<HumanView, Renderer[]>();
        readonly Dictionary<HumanView, int> marked = new Dictionary<HumanView, int>();
        readonly List<HumanView> scratch = new List<HumanView>(64);
        public int Revealed => marked.Count;
        public float Amount { get; private set; }

        public PulseFx(Transform parent, Camera cam)
        {
            var go = new GameObject("HeartlineVolume");
            go.transform.SetParent(parent, false);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50;
            volume.weight = 0f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var grade = profile.Add<ColorAdjustments>(true);
            grade.saturation.Override(-78f);
            grade.contrast.Override(18f);
            grade.postExposure.Override(-0.15f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.42f);
            vig.smoothness.Override(0.5f);
            vig.color.Override(new Color(0.05f, 0f, 0.02f));
            volume.sharedProfile = profile;
            lowPass = cam.gameObject.GetComponent<AudioLowPassFilter>();
            if (lowPass == null) lowPass = cam.gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = 22000f;
            lowPass.lowpassResonanceQ = 1f;
            red = RimMaterial("fx.pulse.red", new Color(1f, 0.12f, 0.08f));
            white = RimMaterial("fx.pulse.white", new Color(0.75f, 0.75f, 0.78f));
            blue = RimMaterial("fx.pulse.blue", new Color(0.2f, 0.45f, 1f));
        }

        static Material RimMaterial(string key, Color c)
        {
            var baseMat = Resources.Load<Material>("Materials/NGPulseRim");
            Material m;
            if (baseMat != null) m = new Material(baseMat) { name = key };
            else
            {
                var sh = Shader.Find("NeonGetaway/PulseRim");
                m = sh != null && sh.isSupported ? new Material(sh) { name = key } : new Material(Mats.Fx(key + ".fallback", c));
            }
            m.SetColor("_RimColor", c);
            m.SetFloat("_Strength", 1f);
            return m;
        }

        /// <summary>`amount` 0..1 (the eased slow-down); `beat` 0..1 the heartbeat envelope.</summary>
        public void Apply(float amount, float beat, bool reducedMotion)
        {
            Amount = amount;
            volume.weight = amount;
            volume.enabled = amount > 0.001f;
            lowPass.cutoffFrequency = Mathf.Lerp(22000f, 750f, amount * amount);
            lowPass.enabled = amount > 0.001f;
            float pulse = reducedMotion ? 0.3f : beat;
            red.SetFloat(PulseId, pulse); white.SetFloat(PulseId, pulse); blue.SetFloat(PulseId, pulse);
        }

        /// <summary>0 none, 1 threat (red), 2 person (white), 3 police (blue).</summary>
        public void Mark(HumanView v, int kind)
        {
            if (v == null) return;
            marked.TryGetValue(v, out int had);
            if (had == kind) return;
            if (had == 0 || !renderers.TryGetValue(v, out var rs))
            {
                rs = v.Root.GetComponentsInChildren<Renderer>(true);
                renderers[v] = rs;
            }
            var mat = kind == 1 ? red : kind == 3 ? blue : white;
            foreach (var r in rs)
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                int n = mats.Length;
                if (had != 0 && n > 0 && IsRim(mats[n - 1])) n--;
                var next = new Material[kind != 0 ? n + 1 : n];
                Array.Copy(mats, next, n);
                if (kind != 0) next[n] = mat;
                r.sharedMaterials = next;
            }
            if (kind == 0) marked.Remove(v); else marked[v] = kind;
        }

        bool IsRim(Material m) => m == red || m == white || m == blue;

        /// <summary>How a view is shown right now (0 none, 1 red, 2 white, 3 blue).</summary>
        public int KindOf(HumanView v) => v != null && marked.TryGetValue(v, out int k) ? k : 0;

        /// <summary>Takes the rim off everyone (Heartline ended).</summary>
        public void ClearMarks()
        {
            if (marked.Count == 0) return;
            scratch.Clear();
            foreach (var kv in marked) scratch.Add(kv.Key);
            foreach (var v in scratch) Mark(v, 0);
        }

        /// <summary>A pooled view is going away: forget its cached renderers.</summary>
        public void Forget(HumanView v)
        {
            if (marked.ContainsKey(v)) Mark(v, 0);
            renderers.Remove(v);
        }
    }

    /// <summary>
    /// Round 9 combat sound, synthesized (no audio files) on its own source: gunshots per class (a pistol's crack, a
    /// rifle's longer report, a shotgun's boom, a suppressed thump), a dry click, reload clicks, impacts, far-off
    /// gunfire from others (quieter with distance), and the Heartline heartbeat and breath. Triggers are queued from
    /// the main thread into a fixed ring the audio thread reads (no locks, no allocation).
    /// </summary>
    public sealed class CombatAudio
    {
        public enum Sound { Pistol, Rifle, Shotgun, Suppressed, Click, Reload, Impact, Distant, Swing }

        struct Voice { public Sound S; public float T, Gain, Pitch; public bool On; }
        readonly Voice[] voices = new Voice[16];
        readonly int[] queueS = new int[32];
        readonly float[] queueG = new float[32], queueP = new float[32];
        int qWrite, qRead;
        readonly int rate;
        uint noise = 22222;
        float beatPhase, breathPhase, lp1, lp2;
        /// <summary>0..1 how present the heartbeat and breathing are (set from the main thread).</summary>
        public volatile float Heart;
        public float Volume = 1f;
        public int Triggered { get; private set; }
        public float BeatEnvelope { get; private set; }

        public CombatAudio(Transform parent)
        {
            rate = Mathf.Max(8000, AudioSettings.outputSampleRate);
            var go = new GameObject("CombatAudio");
            go.transform.SetParent(parent, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = AudioClip.Create("combat.silence", rate, 1, rate, false);
            src.loop = true;
            src.spatialBlend = 0f;
            src.playOnAwake = false;
            go.AddComponent<SynthSource>().Render = Render;
            if (Application.isPlaying) src.Play();
        }

        public void Play(Sound s, float gain = 1f, float pitch = 1f)
        {
            Triggered++;
            int w = qWrite;
            int next = (w + 1) % queueS.Length;
            if (next == Volatile.Read(ref qRead)) return;   // full: drop
            queueS[w] = (int)s; queueG[w] = gain; queueP[w] = pitch;
            Volatile.Write(ref qWrite, next);
        }

        public static Sound For(WeaponID w, Attachment on)
        {
            if (Arms.Loudness(w, on) < 1) return Sound.Suppressed;
            var c = Arms.Info(w).Class;
            return c == WeaponClass.Shotgun ? Sound.Shotgun : c == WeaponClass.Rifle || c == WeaponClass.Marksman ? Sound.Rifle : c == WeaponClass.Melee ? Sound.Swing : Sound.Pistol;
        }

        float Rand() { noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5; return (noise & 0xFFFF) / 32768f - 1f; }

        void Render(float[] data, int channels)
        {
            // Start queued voices.
            while (qRead != Volatile.Read(ref qWrite))
            {
                int r = qRead;
                for (int v = 0; v < voices.Length; v++)
                {
                    if (voices[v].On) continue;
                    voices[v] = new Voice { S = (Sound)queueS[r], T = 0f, Gain = queueG[r], Pitch = queueP[r], On = true };
                    break;
                }
                Volatile.Write(ref qRead, (r + 1) % queueS.Length);
            }
            float dt = 1f / rate;
            float heart = Heart;
            float vol = Volume;
            float env = 0f;
            for (int i = 0; i < data.Length; i += channels)
            {
                float s = 0f;
                for (int v = 0; v < voices.Length; v++)
                {
                    if (!voices[v].On) continue;
                    ref var vc = ref voices[v];
                    float t = vc.T;
                    float x = Voice1(vc.S, t * vc.Pitch, out bool done);
                    s += x * vc.Gain;
                    vc.T += dt;
                    if (done) vc.On = false;
                }
                if (heart > 0.001f)
                {
                    // Lub-dub at ~54 bpm, a low thump each; slow breath as filtered noise swells.
                    beatPhase += dt * 0.9f;
                    if (beatPhase >= 1f) beatPhase -= 1f;
                    float b1 = Thump(beatPhase), b2 = Thump(beatPhase - 0.18f) * 0.7f;
                    env = Mathf.Max(env, b1 + b2);
                    breathPhase += dt * 0.22f;
                    if (breathPhase >= 1f) breathPhase -= 1f;
                    float breathEnv = Mathf.Max(0f, Mathf.Sin(breathPhase * Mathf.PI * 2f)) * 0.06f;
                    lp1 += (Rand() - lp1) * 0.05f;
                    s += heart * ((b1 + b2) * Mathf.Sin(beatPhase * 2f * Mathf.PI * 48f) * 0.9f + lp1 * breathEnv);
                }
                s = Mathf.Clamp(s * vol, -1f, 1f);
                for (int c = 0; c < channels; c++) data[i + c] += s;
            }
            BeatEnvelope = Mathf.Clamp01(env);
        }

        static float Thump(float p) => p < 0f || p > 0.12f ? 0f : Mathf.Sin(p / 0.12f * Mathf.PI) * (1f - p / 0.12f);

        float Voice1(Sound s, float t, out bool done)
        {
            switch (s)
            {
                case Sound.Pistol:
                {
                    done = t > 0.35f;
                    float crack = Rand() * Mathf.Exp(-t * 55f);
                    float body = Mathf.Sin(t * 2f * Mathf.PI * 140f) * Mathf.Exp(-t * 18f);
                    lp2 += (Rand() - lp2) * 0.15f;
                    return 0.55f * crack + 0.35f * body + 0.2f * lp2 * Mathf.Exp(-t * 7f);
                }
                case Sound.Rifle:
                {
                    done = t > 0.6f;
                    float crack = Rand() * Mathf.Exp(-t * 40f);
                    float body = Mathf.Sin(t * 2f * Mathf.PI * 95f) * Mathf.Exp(-t * 10f);
                    lp2 += (Rand() - lp2) * 0.08f;
                    return 0.6f * crack + 0.35f * body + 0.35f * lp2 * Mathf.Exp(-t * 4f);
                }
                case Sound.Shotgun:
                {
                    done = t > 0.7f;
                    lp2 += (Rand() - lp2) * 0.2f;
                    float boom = Mathf.Sin(t * 2f * Mathf.PI * (70f - 30f * t)) * Mathf.Exp(-t * 7f);
                    return 0.5f * lp2 * Mathf.Exp(-t * 12f) * 2f + 0.55f * boom;
                }
                case Sound.Suppressed:
                {
                    done = t > 0.15f;
                    lp2 += (Rand() - lp2) * 0.3f;
                    return 0.35f * lp2 * Mathf.Exp(-t * 35f) + 0.2f * Mathf.Sin(t * 2f * Mathf.PI * 180f) * Mathf.Exp(-t * 40f);
                }
                case Sound.Click:
                    done = t > 0.03f;
                    return 0.3f * Rand() * Mathf.Exp(-t * 300f);
                case Sound.Reload:
                {
                    done = t > 0.5f;
                    float a = Rand() * Mathf.Exp(-t * 200f);
                    float b = t > 0.32f ? Rand() * Mathf.Exp(-(t - 0.32f) * 160f) : 0f;
                    return 0.35f * a + 0.4f * b;
                }
                case Sound.Impact:
                    done = t > 0.08f;
                    return 0.25f * Rand() * Mathf.Exp(-t * 80f);
                case Sound.Swing:
                {
                    done = t > 0.25f;
                    lp2 += (Rand() - lp2) * 0.05f;
                    float w = Mathf.Sin(Mathf.Clamp01(t / 0.25f) * Mathf.PI);
                    return 0.5f * lp2 * w;
                }
                default:
                {
                    // Distant gunfire: dull and low.
                    done = t > 0.5f;
                    lp2 += (Rand() - lp2) * 0.04f;
                    return 0.5f * lp2 * Mathf.Exp(-t * 8f);
                }
            }
        }
    }
}
