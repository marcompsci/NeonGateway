using System;

namespace NeonCore
{
    /// <summary>What a positional street voice sounds like.</summary>
    public enum VoiceKind { Engine, Siren, Crowd, CarRadio }

    /// <summary>
    /// Round 6: one small positional voice (a passing car's engine, a patrol siren, people talking and walking, the
    /// radio thumping out of another car). The game plays it through an AudioSource whose clip is all ones and
    /// `Render` multiplies its sound into those samples. Where it is comes from the main thread as plain numbers, so the
    /// result doesn't depend on the order Unity applies filters and spatialisation in: `Gain` (with the distance
    /// fall-off already in it), `Left` / `Right` (equal-power pan), `Pitch` (the doppler factor) and `Muffle` (0 clear
    /// ... 1 behind a building, which closes a low-pass for occlusion).
    ///
    /// Audio thread: no allocations, no locks; parameters are plain floats written by the main thread and glided to
    /// per buffer, so changes never click. About a dozen multiply-adds and at most two sines per sample.
    /// </summary>
    public sealed class SpatialVoice
    {
        const float TwoPi = (float)(Math.PI * 2);
        readonly float sr, dt;
        public readonly VoiceKind Kind;

        // Set from the main thread.
        public volatile bool Active;
        public float Gain = 1f, Pitch = 1f, Muffle, Rpm = 0.3f;
        /// <summary>Channel gains (equal-power pan; 0.707 each = straight ahead).</summary>
        public float Left = 0.7071f, Right = 0.7071f;

        float gain, pitch = 1f, muffle, rpm = 0.3f, left = 0.7071f, right = 0.7071f;
        float phase, phase2, lp, lp2, env, t;
        uint noise;
        int beat = -1;
        long sample;

        public SpatialVoice(VoiceKind kind, int sampleRate, uint seed = 1)
        {
            Kind = kind;
            sr = sampleRate;
            dt = 1f / sampleRate;
            noise = (seed * 2654435761u) | 1u;
        }

        /// <summary>Peak of the last render (tests and the smoke test read it).</summary>
        public float LastPeak { get; private set; }
        public long Rendered => sample;

        float Noise()
        {
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;
            return (noise & 0xFFFFFF) / 8388608f - 1f;
        }

        /// <summary>Multiplies the voice into `data` (interleaved; usually the spatialised constant clip).</summary>
        public void Render(float[] data, int channels)
        {
            if (channels <= 0) return;
            int frames = data.Length / channels;
            float targetGain = Active ? Math.Max(0f, Gain) : 0f;
            float targetPitch = Math.Max(0.5f, Math.Min(2f, float.IsNaN(Pitch) ? 1f : Pitch));
            float targetMuffle = Math.Max(0f, Math.Min(1f, Muffle));
            float targetRpm = Math.Max(0f, Math.Min(1f, Rpm));
            float targetL = Math.Max(0f, Math.Min(1f, Left)), targetR = Math.Max(0f, Math.Min(1f, Right));
            if (gain < 0.0001f && targetGain < 0.0001f)
            {
                Array.Clear(data, 0, data.Length);
                LastPeak = 0;
                return;
            }
            float g0 = gain, p0 = pitch, m0 = muffle, r0 = rpm, l0 = left, rr0 = right;
            float inv = frames > 0 ? 1f / frames : 1f;
            float peak = 0;
            for (int f = 0; f < frames; f++)
            {
                float a = (f + 1) * inv;
                float g = g0 + (targetGain - g0) * a;
                float p = p0 + (targetPitch - p0) * a;
                float m = m0 + (targetMuffle - m0) * a;
                float r = r0 + (targetRpm - r0) * a;
                float s;
                switch (Kind)
                {
                    case VoiceKind.Engine:
                    {
                        // A low saw with a sub-octave, its pitch following the revs (and the doppler factor).
                        float freq = (32f + 95f * r) * p;
                        phase += freq * dt;
                        if (phase > 1) phase -= 1;
                        phase2 += freq * 0.5f * dt;
                        if (phase2 > 1) phase2 -= 1;
                        float saw = phase * 2 - 1, sub = phase2 < 0.5f ? 0.6f : -0.6f;
                        s = (saw * 0.55f + sub * 0.45f) * (0.55f + 0.45f * r);
                        break;
                    }
                    case VoiceKind.Siren:
                    {
                        // A two-tone wail: up and down every 2.6 s, a bright triangle.
                        t += dt;
                        float sweep = 0.5f + 0.5f * (float)Math.Sin(t * TwoPi / 2.6f);
                        float freq = (640f + 720f * sweep) * p;
                        phase += freq * dt;
                        if (phase > 1) phase -= 1;
                        float tri = phase < 0.5f ? phase * 4 - 1 : 3 - phase * 4;
                        s = tri * 0.8f;
                        break;
                    }
                    case VoiceKind.Crowd:
                    {
                        // Murmur: band-limited noise with a slow syllable rhythm, plus the odd footstep tick.
                        t += dt;
                        float n = Noise();
                        lp2 += (n - lp2) * 0.12f;
                        float band = lp2 - lp;
                        lp += (lp2 - lp) * 0.02f;
                        float syll = 0.5f + 0.5f * (float)Math.Sin(t * TwoPi * (3.1f + 0.7f * (float)Math.Sin(t * 0.9f)));
                        s = band * syll * 2.2f;
                        if ((noise & 0x7FFF) == 3) env = 1f;
                        s += n * env * 0.3f;
                        env *= 0.995f;
                        break;
                    }
                    default:
                    {
                        // Another car's radio: a kick every beat and a bass line, as heard through its windows.
                        const double Bpm = 90;
                        double spb = sr * 60.0 / Bpm;
                        int b = (int)(sample / spb);
                        if (b != beat) { beat = b; env = 1f; }
                        float kickF = 50f + 70f * env * env;
                        phase += kickF * dt;
                        if (phase > 1) phase -= 1;
                        float bassF = ((b & 3) == 3 ? 61.7f : (b & 3) == 2 ? 55f : 49f) * p;
                        phase2 += bassF * dt;
                        if (phase2 > 1) phase2 -= 1;
                        s = (float)Math.Sin(phase * TwoPi) * env * 0.8f + (float)Math.Sin(phase2 * TwoPi) * 0.35f;
                        env *= 0.9993f;
                        break;
                    }
                }
                sample++;
                // Occlusion: a one-pole low-pass that closes from ~8 kHz to ~600 Hz, and 40% quieter, behind buildings.
                float k = 0.65f - 0.6f * m;
                lpOut += (s - lpOut) * k;
                float o = lpOut * g * (1f - 0.4f * m);
                o = o > 1f ? 1f : o < -1f ? -1f : o;
                float abs = o < 0 ? -o : o;
                if (abs > peak) peak = abs;
                int at = f * channels;
                if (channels == 2)
                {
                    data[at] *= o * (l0 + (targetL - l0) * a);
                    data[at + 1] *= o * (rr0 + (targetR - rr0) * a);
                }
                else
                {
                    float mid = 0.5f * (l0 + rr0 + (targetL - l0 + targetR - rr0) * a);
                    for (int c = 0; c < channels; c++) data[at + c] *= o * mid;
                }
            }
            gain = targetGain; pitch = targetPitch; muffle = targetMuffle; rpm = targetRpm; left = targetL; right = targetR;
            LastPeak = peak;
        }

        float lpOut;
    }

    /// <summary>Round 6: the doppler pitch factor for a moving source and listener (speed of sound 343 m/s).</summary>
    public static class Doppler
    {
        public const double SpeedOfSound = 343.0;

        /// <summary>Positions in metres, velocities in m/s. Above 1 when they close in, below 1 when they part.
        /// Clamped to 0.5...2 (and `scale` softens it: 1 is physical, 0 none).</summary>
        public static double Factor(double lx, double ly, double lz, double lvx, double lvy, double lvz,
                                    double sx, double sy, double sz, double svx, double svy, double svz, double scale = 1)
        {
            double dx = sx - lx, dy = sy - ly, dz = sz - lz;
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d < 1e-4 || scale <= 0) return 1;
            dx /= d; dy /= d; dz /= d;
            // Listener speed toward the source, source speed away from the listener.
            double vl = (lvx * dx + lvy * dy + lvz * dz) * scale;
            double vs = (svx * dx + svy * dy + svz * dz) * scale;
            double c = SpeedOfSound;
            vl = Math.Max(-c * 0.5, Math.Min(c * 0.5, vl));
            vs = Math.Max(-c * 0.5, Math.Min(c * 0.5, vs));
            double f = (c + vl) / (c + vs);
            return Math.Max(0.5, Math.Min(2, f));
        }
    }

    /// <summary>Where the listener is, for the street echo.</summary>
    public enum EchoSpace { Open, Tunnel, Garage, UnderBridge }

    /// <summary>
    /// Round 6: a cheap, convolution-free echo for enclosed spaces (tunnels, parking garages, under the bridge): one
    /// damped feedback delay mixed back in, its delay and feedback set by the space, its wet level glided so moving in
    /// and out is smooth. Preallocated; `Process` runs on the audio thread and allocates nothing.
    /// </summary>
    public sealed class StreetEcho
    {
        readonly float[] line;
        readonly int sr;
        int write, delay;
        float wet, feedback = 0.4f, damp, targetWet;
        public volatile int Space;

        public StreetEcho(int sampleRate)
        {
            sr = Math.Max(8000, sampleRate);
            line = new float[(int)(sr * 0.32f) + 2];
            delay = (int)(sr * 0.08f);
        }

        public static void Preset(EchoSpace s, out float delaySeconds, out float feedback, out float wet)
        {
            switch (s)
            {
                case EchoSpace.Tunnel: delaySeconds = 0.075f; feedback = 0.55f; wet = 0.45f; break;
                case EchoSpace.Garage: delaySeconds = 0.05f; feedback = 0.45f; wet = 0.38f; break;
                case EchoSpace.UnderBridge: delaySeconds = 0.16f; feedback = 0.35f; wet = 0.3f; break;
                default: delaySeconds = 0.08f; feedback = 0.3f; wet = 0f; break;
            }
        }

        public float Wet => wet;

        public void Process(float[] data, int channels)
        {
            if (channels <= 0) return;
            var space = (EchoSpace)Space;
            Preset(space, out float ds, out float fb, out float w);
            targetWet = w;
            if (space != EchoSpace.Open)
            {
                int want = Math.Max(1, Math.Min(line.Length - 1, (int)(ds * sr)));
                // Change the delay only once the echo has faded (no zipper when moving between spaces).
                if (want != delay && wet < 0.02f) delay = want;
                if (want == delay) feedback = fb;
                else targetWet = 0f;
            }
            if (wet < 0.0005f && targetWet < 0.0005f) { wet = 0; return; }
            int frames = data.Length / channels;
            int n = line.Length;
            for (int f = 0; f < frames; f++)
            {
                wet += (targetWet - wet) * 0.0005f;
                int at = f * channels;
                float dry = 0;
                for (int c = 0; c < channels; c++) dry += data[at + c];
                dry /= channels;
                int read = write - delay;
                if (read < 0) read += n;
                float y = line[read];
                damp += (y - damp) * 0.35f;
                line[write] = dry + damp * feedback;
                write++;
                if (write >= n) write = 0;
                float e = damp * wet;
                for (int c = 0; c < channels; c++)
                {
                    float o = data[at + c] + e;
                    data[at + c] = o > 1f ? 1f : o < -1f ? -1f : o;
                }
            }
        }
    }
}
