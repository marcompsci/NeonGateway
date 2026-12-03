using System;

namespace NeonCore
{
    /// <summary>
    /// Round 11 (phase 14): engine sound for the other racers. Racer cars (a race's entrants, a challenger pulling
    /// alongside, the cars at a night meet) are offered each frame with their position, velocity, revs and throttle;
    /// the nearest <see cref="Budget"/> within <see cref="Range"/> get a voice. A voice keeps its car while that car is
    /// still among the nearest (no phase jumps), fades in and out, falls off with distance, pans to the listener's right
    /// and shifts pitch by Doppler (<see cref="Doppler.Factor"/>). The tone is the round-9 engine voice of each model
    /// (<see cref="EngineVoices.Shape"/>, <see cref="EngineVoices.Special"/> for the electric whine), the same pulse
    /// engine StreetSynth uses for the player. Main thread: Begin, Offer..., End. Audio thread: Render (writes the
    /// buffer). No allocation in either.
    /// </summary>
    public sealed class RacerVoices11
    {
        public const int Budget = 3, MaxOffers = 24;
        /// <summary>Metres: full volume inside Near, silent beyond Range.</summary>
        public const float Near = 6f, Range = 110f;

        sealed class Voice
        {
            // Targets (main thread).
            public volatile bool Active;
            public int Id = -1, Kind;
            public float Rpm, Throttle, Gain, Left = 0.7071f, Right = 0.7071f, Pitch = 1f, Distance;
            // Audio-thread state.
            public float RpmS, GainS, LeftS = 0.7071f, RightS = 0.7071f, PitchS = 1f, Phase, Sub, P1, P2, Lp, Lp2;
            public int KindS;
        }

        struct Offer
        {
            public int Id, Kind;
            public float X, Y, Z, Vx, Vy, Vz, Rpm, Throttle, D;
        }

        readonly Voice[] voices = new Voice[Budget];
        readonly Offer[] offers = new Offer[MaxOffers];
        readonly int[] chosen = new int[Budget];
        int offerCount;
        float lx, ly, lz, lvx, lvy, lvz, rx = 1f, ry, rz;
        readonly float dt;
        uint noise = 0x6A09E667u;
        const float TwoPi = (float)(Math.PI * 2);

        /// <summary>Doppler strength (1 physical; the tests and settings can soften it).</summary>
        public float DopplerScale = 1f;

        public RacerVoices11(int sampleRate)
        {
            dt = 1f / Math.Max(8000, sampleRate);
            for (int i = 0; i < voices.Length; i++) voices[i] = new Voice();
        }

        /// <summary>Voices sounding now (a car bound and audible).</summary>
        public int Sounding { get { int n = 0; foreach (var v in voices) if (v.Active && v.Gain > 0.0005f) n++; return n; } }
        /// <summary>Car ids bound to the voices (-1 free), for the smoke test.</summary>
        public int BoundId(int voice) => voices[voice].Id;
        public float GainOf(int voice) => voices[voice].Gain;
        public float PitchOf(int voice) => voices[voice].Pitch;
        public int Offered => offerCount;
        /// <summary>Loudest sample of the last Render (diagnostics).</summary>
        public float LastPeak { get; private set; }

        /// <summary>A new frame: the listener (camera) in metres, its velocity (m/s) and its right vector.</summary>
        public void Begin(float x, float y, float z, float vx, float vy, float vz, float rightX, float rightY, float rightZ)
        {
            lx = x; ly = y; lz = z; lvx = vx; lvy = vy; lvz = vz;
            float m = (float)Math.Sqrt(rightX * rightX + rightY * rightY + rightZ * rightZ);
            if (m > 1e-4f) { rx = rightX / m; ry = rightY / m; rz = rightZ / m; }
            offerCount = 0;
        }

        /// <summary>A racer car this frame: id (stable while it exists), engine voice kind (<see cref="EngineVoice"/> as
        /// int), position (m), velocity (m/s), revs 0..1 and throttle 0..1. Out of range or past the cap is ignored.</summary>
        public void Add(int id, int kind, float x, float y, float z, float vx, float vy, float vz, float rpm, float throttle)
        {
            float dx = x - lx, dy = y - ly, dz = z - lz;
            float d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (!(d <= Range)) return;
            if (offerCount >= offers.Length)
            {
                // Full: replace the furthest if this one is nearer.
                int far = 0;
                for (int i = 1; i < offerCount; i++) if (offers[i].D > offers[far].D) far = i;
                if (offers[far].D <= d) return;
                offerCount--;
                offers[far] = offers[offerCount];
            }
            offers[offerCount++] = new Offer
            {
                Id = id, Kind = kind, X = x, Y = y, Z = z, Vx = vx, Vy = vy, Vz = vz,
                Rpm = Clamp01(rpm), Throttle = Clamp01(throttle), D = d,
            };
        }

        /// <summary>Hands the voices to the nearest offers and sets their targets. `gain` = the effects volume.</summary>
        public void End(float gain)
        {
            // The nearest `Budget` offers (selection; tiny lists).
            for (int k = 0; k < Budget; k++) chosen[k] = -1;
            for (int i = 0; i < offerCount; i++)
                for (int k = 0; k < Budget; k++)
                {
                    if (chosen[k] >= 0 && offers[chosen[k]].D <= offers[i].D) continue;
                    for (int j = Budget - 1; j > k; j--) chosen[j] = chosen[j - 1];
                    chosen[k] = i;
                    break;
                }
            // Keep voices whose car is still chosen; free the rest.
            for (int v = 0; v < voices.Length; v++)
            {
                var vo = voices[v];
                if (vo.Id < 0) continue;
                bool still = false;
                for (int k = 0; k < Budget; k++) if (chosen[k] >= 0 && offers[chosen[k]].Id == vo.Id) { still = true; break; }
                if (!still) { vo.Id = -1; vo.Gain = 0f; vo.Active = false; }
            }
            for (int k = 0; k < Budget; k++)
            {
                if (chosen[k] < 0) continue;
                ref var o = ref offers[chosen[k]];
                Voice vo = null;
                for (int v = 0; v < voices.Length; v++) if (voices[v].Id == o.Id) { vo = voices[v]; break; }
                if (vo == null)
                {
                    // A free voice that has faded out (so a new car never takes over a sounding note).
                    for (int v = 0; v < voices.Length && vo == null; v++) if (voices[v].Id < 0 && voices[v].GainS < 0.002f) vo = voices[v];
                    for (int v = 0; v < voices.Length && vo == null; v++) if (voices[v].Id < 0) vo = voices[v];
                    if (vo == null) continue;
                    vo.Id = o.Id;
                }
                vo.Kind = o.Kind;
                vo.Rpm = o.Rpm;
                vo.Throttle = o.Throttle;
                vo.Distance = o.D;
                float x = Clamp01((o.D - Near) / (Range - Near));
                float fall = (1f - x) * (1f - x);
                vo.Gain = (0.1f + 0.1f * o.Throttle + 0.04f * o.Rpm) * fall * Math.Max(0f, gain);
                // Equal-power pan along the listener's right.
                float inv = o.D > 0.01f ? 1f / o.D : 0f;
                float pan = Math.Max(-1f, Math.Min(1f, ((o.X - lx) * rx + (o.Y - ly) * ry + (o.Z - lz) * rz) * inv));
                float ang = (pan + 1f) * (float)Math.PI * 0.25f;
                vo.Left = (float)Math.Cos(ang);
                vo.Right = (float)Math.Sin(ang);
                vo.Pitch = (float)Doppler.Factor(lx, ly, lz, lvx, lvy, lvz, o.X, o.Y, o.Z, o.Vx, o.Vy, o.Vz, DopplerScale);
                vo.Active = true;
            }
        }

        /// <summary>Silence everything (pause, title, a scene change).</summary>
        public void Stop()
        {
            offerCount = 0;
            foreach (var v in voices) { v.Active = false; v.Gain = 0f; v.Id = -1; }
        }

        float Noise()
        {
            noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
            return (noise & 0xFFFFFF) / 8388608f - 1f;
        }

        /// <summary>Audio thread: writes `data` (interleaved, `channels`).</summary>
        public void Render(float[] data, int channels)
        {
            int frames = data.Length / Math.Max(1, channels);
            Array.Clear(data, 0, data.Length);
            float peak = 0f;
            for (int v = 0; v < voices.Length; v++)
            {
                var vo = voices[v];
                float gainT = vo.Active ? vo.Gain : 0f;
                if (gainT <= 0.0002f && vo.GainS <= 0.0002f) { vo.GainS = 0f; continue; }
                int kind = vo.Kind;
                if (vo.GainS <= 0.0005f) { vo.KindS = kind; vo.RpmS = vo.Rpm; vo.PitchS = vo.Pitch; }
                kind = vo.KindS;
                float idle = kind == 1 ? 42f : kind == 2 ? 22f : 30f;
                float range = kind == 1 ? 230f : kind == 2 ? 70f : 135f;
                float pulseW = kind == 1 ? 0.7f : 0.4f, subW = kind == 2 ? 0.9f : 0.6f, bright = kind == 1 ? 0.15f : 0f;
                if (kind >= 3) EngineVoices.Shape(kind, ref idle, ref range, ref pulseW, ref subW, ref bright);
                bool special = kind == (int)EngineVoice.Electric || kind >= (int)EngineVoice.Prop;
                float rpmT = vo.Rpm, pitchT = vo.Pitch, throttle = vo.Throttle, lT = vo.Left, rT = vo.Right;
                for (int f = 0; f < frames; f++)
                {
                    vo.GainS += (gainT - vo.GainS) * 0.0008f;
                    vo.RpmS += (rpmT - vo.RpmS) * 0.0012f;
                    vo.PitchS += (pitchT - vo.PitchS) * 0.0006f;
                    vo.LeftS += (lT - vo.LeftS) * 0.001f;
                    vo.RightS += (rT - vo.RightS) * 0.001f;
                    float n = Noise();
                    float freq = (idle + range * vo.RpmS) * vo.PitchS;
                    vo.Phase += freq * dt; if (vo.Phase > 1f) vo.Phase -= 1f;
                    vo.Sub += freq * 0.5f * dt; if (vo.Sub > 1f) vo.Sub -= 1f;
                    float raw;
                    if (special) raw = EngineVoices.Special(kind, ref vo.P1, ref vo.P2, freq, vo.RpmS, throttle, n, dt);
                    else
                    {
                        float saw = vo.Phase * 2f - 1f;
                        float pulse = vo.Phase < 0.18f ? 1f : -0.2f;
                        raw = saw * 0.5f + pulse * pulseW + (float)Math.Sin(vo.Sub * TwoPi) * subW;
                        raw += n * (0.08f + 0.25f * throttle) * (vo.Phase < 0.3f ? 1f : 0.3f);
                    }
                    // Further away sounds duller (air and the city soak up the top end).
                    float cutoff = (0.05f + 0.25f * throttle + 0.15f * vo.RpmS + bright) * (1f - 0.5f * Clamp01(vo.Distance / Range));
                    vo.Lp += (raw - vo.Lp) * cutoff;
                    vo.Lp2 += (vo.Lp - vo.Lp2) * cutoff;
                    float s = vo.Lp2 * vo.GainS;
                    if (channels >= 2)
                    {
                        int at = f * channels;
                        data[at] += s * vo.LeftS;
                        data[at + 1] += s * vo.RightS;
                    }
                    else data[f] += s * 0.7071f;
                }
            }
            for (int i = 0; i < data.Length; i++)
            {
                float a = data[i];
                if (a > 1f) a = data[i] = 1f; else if (a < -1f) a = data[i] = -1f;
                float m = a < 0 ? -a : a;
                if (m > peak) peak = m;
            }
            LastPeak = peak;
        }

        static float Clamp01(float v) => float.IsNaN(v) ? 0f : v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
