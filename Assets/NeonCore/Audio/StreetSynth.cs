using System;

namespace NeonCore
{
    /// <summary>One-shot sounds (all synthesized).</summary>
    public enum Cue
    {
        Crash, WallThud, Punch, PunchHit, Footstep, UiClick, UiBack, Cash, Success, Failure, Busted, Door, Pickup,
        Checkpoint, Spotted,
    }

    /// <summary>Engine revs from road speed: a five-speed box (four for bikes) so the note climbs and drops with
    /// the shifts instead of rising forever.</summary>
    public static class EngineModel
    {
        static readonly double[] GearTop = { 0.18, 0.36, 0.56, 0.78, 1.0 };

        /// <summary>Revs 0 (idle) ... 1 (red line) for a speed fraction 0...1 of top speed.</summary>
        public static double Rpm(double speedFraction, double throttle, out int gear)
        {
            double v = Math.Min(1, Math.Max(0, Math.Abs(speedFraction)));
            gear = 0;
            while (gear < GearTop.Length - 1 && v > GearTop[gear]) gear++;
            double lo = gear == 0 ? 0 : GearTop[gear - 1];
            double within = (v - lo) / (GearTop[gear] - lo);
            double rpm = 0.12 + 0.18 * gear / (GearTop.Length - 1) + within * 0.7;
            // Blipping the throttle at a standstill.
            if (v < 0.03) rpm = 0.08 + 0.35 * Math.Max(0, throttle);
            return Math.Min(1, Math.Max(0, rpm));
        }
    }

    /// <summary>
    /// The street's sound effects: the player's engine (pitch from revs, growl from load; bikes higher and
    /// raspier, trucks lower), tyre squeal on drifts, a Harbor Patrol siren, city ambience (distant traffic, the
    /// harbour wash and a far-off horn) and one-shots. Set the public fields from the main thread; `Trigger`
    /// queues a one-shot. `Render` runs on the audio thread without allocating.
    /// </summary>
    public sealed class StreetSynth
    {
        const float TwoPi = (float)(Math.PI * 2);

        // Controls (main thread writes, audio thread reads).
        public volatile bool EngineOn;
        public float Rpm, Throttle;
        /// <summary>0 car, 1 bike, 2 heavy (van/truck).</summary>
        public int EngineKind;
        public float Slip;
        /// <summary>Round 9: wind noise 0..1 (flying, height and speed).</summary>
        public float Wind;
        public float Siren;
        public float Ambience = 1f;
        /// <summary>0 downtown ... 1 on the docks.</summary>
        public float Harbour;

        readonly float sr, dt;
        uint noise = 0x2545F491u;

        // Engine.
        float engPhase, subPhase, engGain, engLp, engLp2, rpmSmooth;
        // Round 9: extra voice oscillators and the wind.
        float voicePhase, voicePhase2, windGain, windLp, windLp2;
        // Squeal.
        float sqPhase, sqGain, sqBp1, sqBp2;
        // Siren.
        float sirenPhase, sirenClock, sirenGain;
        // Ambience.
        float ambLp, ambLp2, waveClock, hornT = 99, hornPhase, hornPhase2, swellT = 99, swellPan;
        float nextHorn = 40, nextSwell = 6;

        struct Shot { public Cue Cue; public float T, Phase, Strength, Lp; public bool Live; }
        readonly Shot[] shots = new Shot[16];
        readonly Cue[] pendingCue = new Cue[32];
        readonly float[] pendingStrength = new float[32];
        int pendingCount;
        readonly object gate = new object();

        public StreetSynth(int sampleRate)
        {
            sr = sampleRate;
            dt = 1f / sampleRate;
        }

        public void Trigger(Cue cue, float strength = 1f)
        {
            lock (gate)
            {
                if (pendingCount >= pendingCue.Length) return;
                pendingCue[pendingCount] = cue;
                pendingStrength[pendingCount] = Math.Min(1.5f, Math.Max(0.05f, strength));
                pendingCount++;
            }
        }

        public int ActiveShots
        {
            get { int n = 0; for (int i = 0; i < shots.Length; i++) if (shots[i].Live) n++; return n; }
        }

        float Noise()
        {
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;
            return (noise & 0xFFFFFF) / 8388608f - 1f;
        }

        static float Duration(Cue c)
        {
            switch (c)
            {
                case Cue.Crash: return 0.7f;
                case Cue.WallThud: return 0.25f;
                case Cue.Punch: return 0.12f;
                case Cue.PunchHit: return 0.2f;
                case Cue.Footstep: return 0.09f;
                case Cue.UiClick: return 0.05f;
                case Cue.UiBack: return 0.08f;
                case Cue.Cash: return 0.45f;
                case Cue.Success: return 0.9f;
                case Cue.Failure: return 0.7f;
                case Cue.Busted: return 1.1f;
                case Cue.Door: return 0.16f;
                case Cue.Pickup: return 0.25f;
                case Cue.Checkpoint: return 0.35f;
                default: return 0.3f;
            }
        }

        float Square(float phase) => phase < 0.5f ? 1f : -1f;

        float ShotSample(ref Shot s)
        {
            float t = s.T, k = s.Strength;
            float n = Noise();
            switch (s.Cue)
            {
                case Cue.Crash:
                {
                    s.Lp += (n - s.Lp) * (0.5f - 0.4f * Math.Min(1, t * 3));
                    s.Phase += (70f - 30f * t) * dt;
                    float body = (float)Math.Sin(s.Phase * TwoPi) * (float)Math.Exp(-t * 9f);
                    float glass = t < 0.25f && (noise & 7) == 0 ? n * 0.5f : 0f;
                    return (s.Lp * (float)Math.Exp(-t * 5f) * 0.9f + body * 0.7f + glass * (float)Math.Exp(-t * 12f)) * k;
                }
                case Cue.WallThud:
                    s.Lp += (n - s.Lp) * 0.15f;
                    s.Phase += 55f * dt;
                    return (s.Lp * 0.8f + (float)Math.Sin(s.Phase * TwoPi) * 0.6f) * (float)Math.Exp(-t * 18f) * k;
                case Cue.Punch:
                    s.Lp += (n - s.Lp) * 0.4f;
                    return s.Lp * (float)Math.Exp(-t * 40f) * 0.5f * k;
                case Cue.PunchHit:
                    s.Lp += (n - s.Lp) * 0.25f;
                    s.Phase += (120f - 200f * t) * dt;
                    return (s.Lp * 0.6f + (float)Math.Sin(s.Phase * TwoPi) * 0.8f) * (float)Math.Exp(-t * 22f) * k;
                case Cue.Footstep:
                    s.Lp += (n - s.Lp) * 0.12f;
                    return s.Lp * (float)Math.Exp(-t * 60f) * 0.55f * k;
                case Cue.UiClick:
                    s.Phase += 1900f * dt;
                    return (float)Math.Sin(s.Phase * TwoPi) * (float)Math.Exp(-t * 90f) * 0.25f * k;
                case Cue.UiBack:
                    s.Phase += (1200f - 4000f * t) * dt;
                    return (float)Math.Sin(s.Phase * TwoPi) * (float)Math.Exp(-t * 50f) * 0.22f * k;
                case Cue.Cash:
                {
                    float f = t < 0.08f ? 1568f : t < 0.16f ? 2093f : 2637f;
                    s.Phase += f * dt;
                    float tt = t % 0.08f;
                    return Square(s.Phase % 1f) * (float)Math.Exp(-tt * 25f) * 0.09f * k;
                }
                case Cue.Success:
                {
                    int i = Math.Min(3, (int)(t / 0.12f));
                    float f = i == 0 ? 523f : i == 1 ? 659f : i == 2 ? 784f : 1047f;
                    s.Phase += f * dt;
                    float tt = i == 3 ? t - 0.36f : t % 0.12f;
                    return Square(s.Phase % 1f) * (float)Math.Exp(-tt * (i == 3 ? 4f : 14f)) * 0.1f * k;
                }
                case Cue.Failure:
                    s.Phase += (440f - 300f * t) * dt;
                    return Square(s.Phase % 1f) * (1 - t / 0.7f) * 0.1f * k;
                case Cue.Busted:
                    s.Phase += (220f - 110f * t) * dt;
                    return (Square(s.Phase % 1f) * 0.12f + (t < 0.15f ? n * 0.1f : 0f)) * (1 - t / 1.1f) * k;
                case Cue.Door:
                    s.Lp += (n - s.Lp) * 0.2f;
                    s.Phase += 110f * dt;
                    return (s.Lp * 0.5f + Square(s.Phase % 1f) * 0.1f) * (float)Math.Exp(-t * 30f) * k;
                case Cue.Pickup:
                    s.Phase += (t < 0.08f ? 660f : 990f) * dt;
                    return Square(s.Phase % 1f) * (float)Math.Exp(-(t % 0.08f) * 12f) * 0.09f * k;
                case Cue.Checkpoint:
                    s.Phase += (880f + 880f * Math.Min(1, t * 6)) * dt;
                    return (float)Math.Sin(s.Phase * TwoPi) * (float)Math.Exp(-t * 7f) * 0.2f * k;
                default:
                    s.Phase += (880f - 400f * t) * dt;
                    return Square(s.Phase % 1f) * (float)Math.Exp(-t * 6f) * 0.08f * k;
            }
        }

        /// <summary>Fills `data` (interleaved) with the next samples, times `gain`.</summary>
        public void Render(float[] data, int channels, float gain)
        {
            if (channels <= 0) return;
            lock (gate)
            {
                for (int p = 0; p < pendingCount; p++)
                {
                    int slot = -1;
                    for (int i = 0; i < shots.Length; i++) if (!shots[i].Live) { slot = i; break; }
                    if (slot < 0) break;
                    shots[slot] = new Shot { Cue = pendingCue[p], Strength = pendingStrength[p], Live = true };
                }
                pendingCount = 0;
            }
            int frames = data.Length / channels;
            bool engineOn = EngineOn;
            float rpmTarget = Math.Min(1, Math.Max(0, Rpm));
            float throttle = Math.Min(1, Math.Max(0, Throttle));
            int kind = EngineKind;
            float slip = Math.Min(1, Math.Max(0, Slip));
            float siren = Math.Min(1, Math.Max(0, Siren));
            float amb = Math.Min(1, Math.Max(0, Ambience));
            float harbour = Math.Min(1, Math.Max(0, Harbour));
            float idle = kind == 1 ? 42f : kind == 2 ? 22f : 30f;
            float range = kind == 1 ? 230f : kind == 2 ? 70f : 135f;
            // Round 9 voices (NeonCore.EngineVoice): firing rate range, pulse sharpness, sub weight, brightness.
            float pulseW = kind == 1 ? 0.7f : 0.4f, subW = kind == 2 ? 0.9f : 0.6f, bright = kind == 1 ? 0.15f : 0f;
            if (kind >= 3) EngineVoices.Shape(kind, ref idle, ref range, ref pulseW, ref subW, ref bright);
            bool special = kind == (int)EngineVoice.Electric || kind >= (int)EngineVoice.Prop;
            float wind = Math.Min(1, Math.Max(0, Wind));
            for (int f = 0; f < frames; f++)
            {
                float s = 0;
                float n = Noise();

                // Engine: a pulse-y sawtooth at the firing rate, a sub an octave down, and grit with load.
                engGain += ((engineOn ? 0.16f + 0.1f * throttle : 0f) - engGain) * 0.0006f;
                if (engGain > 0.0005f)
                {
                    rpmSmooth += (rpmTarget - rpmSmooth) * 0.0009f;
                    float freq = idle + range * rpmSmooth;
                    engPhase += freq * dt;
                    if (engPhase > 1) engPhase -= 1;
                    subPhase += freq * 0.5f * dt;
                    if (subPhase > 1) subPhase -= 1;
                    float saw = engPhase * 2 - 1;
                    float pulse = engPhase < 0.18f ? 1f : -0.2f;
                    float raw = saw * 0.5f + pulse * pulseW + (float)Math.Sin(subPhase * TwoPi) * subW;
                    raw += n * (0.08f + 0.25f * throttle) * (engPhase < 0.3f ? 1f : 0.3f);
                    if (special) raw = EngineVoices.Special(kind, ref voicePhase, ref voicePhase2, freq, rpmSmooth, throttle, n, dt);
                    float cutoff = 0.05f + 0.25f * throttle + 0.15f * rpmSmooth + bright;
                    engLp += (raw - engLp) * cutoff;
                    engLp2 += (engLp - engLp2) * cutoff;
                    s += engLp2 * engGain;
                }

                // Round 9: wind - low, slowly gusting noise.
                windGain += (wind * 0.2f - windGain) * 0.0004f;
                if (windGain > 0.0005f)
                {
                    windLp += (n - windLp) * 0.06f;
                    windLp2 += (windLp - windLp2) * 0.06f;
                    float gust = 0.7f + 0.3f * (float)Math.Sin(sirenClock * 0.7f) * (float)Math.Sin(sirenClock * 0.23f + 1f);
                    s += windLp2 * 2.2f * windGain * gust;
                }

                // Tyres: band-passed noise plus a wavering squeal tone.
                sqGain += (slip * 0.22f - sqGain) * 0.002f;
                if (sqGain > 0.0005f)
                {
                    sqBp1 += (n - sqBp1) * 0.45f;
                    sqBp2 += (sqBp1 - sqBp2) * 0.45f;
                    float band = sqBp1 - sqBp2;
                    sqPhase += (820f + 60f * (float)Math.Sin(sirenClock * 23f)) * dt;
                    if (sqPhase > 1) sqPhase -= 1;
                    s += (band * 0.8f + (float)Math.Sin(sqPhase * TwoPi) * 0.35f) * sqGain;
                }

                // Siren: two tones, swapping every 0.45 s.
                sirenClock += dt;
                sirenGain += (siren * 0.06f - sirenGain) * 0.0005f;
                if (sirenGain > 0.0005f)
                {
                    bool high = ((int)(sirenClock / 0.45f) & 1) == 0;
                    sirenPhase += (high ? 960f : 720f) * dt;
                    if (sirenPhase > 1) sirenPhase -= 1;
                    float tri = 4 * Math.Abs(sirenPhase - 0.5f) - 1;
                    s += tri * sirenGain;
                }

                // Ambience: far traffic rumble, the harbour's slow wash, a horn now and then.
                if (amb > 0.001f)
                {
                    ambLp += (n - ambLp) * 0.02f;
                    ambLp2 += (ambLp - ambLp2) * 0.02f;
                    waveClock += dt;
                    float wave = 0.5f + 0.5f * (float)Math.Sin(waveClock * 0.9f) * (float)Math.Sin(waveClock * 0.37f);
                    float city = ambLp2 * 0.5f * (1 - harbour * 0.6f);
                    float sea = ambLp * wave * 0.5f * harbour;
                    s += (city + sea) * amb;
                    swellT += dt;
                    if (waveClock > nextSwell) { swellT = 0; nextSwell = waveClock + 5f + (noise & 0xFF) / 25f; swellPan = 0.4f + (noise & 0x3F) / 100f; }
                    if (swellT < 2.5f)
                    {
                        float e = (float)Math.Sin(Math.PI * swellT / 2.5f);
                        s += ambLp * e * 0.6f * swellPan * amb * (1 - harbour * 0.5f);
                    }
                    hornT += dt;
                    if (waveClock > nextHorn && harbour > 0.3f) { hornT = 0; nextHorn = waveClock + 45f + (noise & 0xFF) / 8f; }
                    if (hornT < 2.2f)
                    {
                        hornPhase += 73f * dt; if (hornPhase > 1) hornPhase -= 1;
                        hornPhase2 += 110f * dt; if (hornPhase2 > 1) hornPhase2 -= 1;
                        float e = Math.Min(1f, hornT * 4f) * Math.Max(0f, 1f - (hornT - 1.6f) / 0.6f);
                        s += ((float)Math.Sin(hornPhase * TwoPi) + 0.5f * (float)Math.Sin(hornPhase2 * TwoPi)) * e * 0.05f * amb;
                    }
                }

                // One-shots.
                for (int i = 0; i < shots.Length; i++)
                {
                    if (!shots[i].Live) continue;
                    s += ShotSample(ref shots[i]);
                    shots[i].T += dt;
                    if (shots[i].T >= Duration(shots[i].Cue)) shots[i].Live = false;
                }

                float o = (float)Math.Tanh(s) * gain;
                int at = f * channels;
                for (int c = 0; c < channels; c++) data[at + c] = o;
            }
        }
    }
}
