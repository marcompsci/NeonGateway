using System;

namespace NeonCore
{
    /// <summary>
    /// Round 10: the driving model's extra sounds on top of StreetSynth's engine and squeal - a turbo whistle that
    /// follows the spool, the blow-off valve's hiss when lifting, the clunk-and-pop of a gear change, and the rumble
    /// of a locked or spinning tyre. Main thread sets the fields / calls the triggers; Render runs on the audio thread
    /// without allocating.
    /// </summary>
    public sealed class DriveSynth
    {
        const float TwoPi = (float)(Math.PI * 2);
        public volatile bool On;
        /// <summary>Turbo spool 0..1 and revs 0..1.</summary>
        public float Spool, Rpm;
        /// <summary>Locked / spinning tyre 0..1 (a low rumble under the squeal).</summary>
        public float Scrub;
        readonly float dt;
        uint noise = 0x9E3779B9;
        float whPhase, whGain, scGain, scLp, scLp2;
        float blowT = 99, shiftT = 99, shiftStrength;
        float blowLp, blowLp2, clunkPhase;
        volatile int blowQueued, shiftQueued;
        volatile float shiftQueuedStrength;

        public DriveSynth(int sampleRate) { dt = 1f / Math.Max(8000, sampleRate); }

        public void BlowOff() => blowQueued = 1;
        public void Shift(float strength) { shiftQueuedStrength = strength; shiftQueued = 1; }

        float Noise()
        {
            noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
            return (noise & 0xFFFFFF) / 8388608f - 1f;
        }

        public void Render(float[] data, int channels, float gain)
        {
            if (channels <= 0) return;
            if (blowQueued != 0) { blowQueued = 0; blowT = 0; }
            if (shiftQueued != 0) { shiftQueued = 0; shiftT = 0; shiftStrength = shiftQueuedStrength; clunkPhase = 0; }
            int frames = data.Length / channels;
            bool on = On;
            float spool = Math.Min(1, Math.Max(0, Spool)), rpm = Math.Min(1, Math.Max(0, Rpm)), scrub = Math.Min(1, Math.Max(0, Scrub));
            for (int f = 0; f < frames; f++)
            {
                float s = 0, n = Noise();
                // Turbo whistle: a thin tone rising with the spool.
                whGain += ((on ? spool * 0.05f : 0f) - whGain) * 0.001f;
                if (whGain > 0.0003f)
                {
                    whPhase += (2400f + 3200f * spool + 600f * rpm) * dt;
                    if (whPhase > 1) whPhase -= 1;
                    s += ((float)Math.Sin(whPhase * TwoPi) + n * 0.15f) * whGain;
                }
                // Blow-off: a 0.45 s falling hiss.
                if (blowT < 0.45f)
                {
                    blowLp += (n - blowLp) * (0.6f - blowT);
                    blowLp2 += (blowLp - blowLp2) * 0.5f;
                    float env = (float)Math.Exp(-blowT * 7f) * Math.Min(1f, blowT * 60f);
                    s += (blowLp - blowLp2) * env * 0.35f;
                    blowT += dt;
                }
                // Gear change: a short low clunk with a pop of exhaust.
                if (shiftT < 0.16f)
                {
                    clunkPhase += (90f - 200f * shiftT) * dt;
                    float env = (float)Math.Exp(-shiftT * 40f);
                    s += ((float)Math.Sin(clunkPhase * TwoPi) * 0.25f + (shiftT < 0.03f ? n * 0.2f : 0f)) * env * shiftStrength;
                    shiftT += dt;
                }
                // Scrub: low-passed rumble of rubber sliding.
                scGain += ((on ? scrub * 0.12f : 0f) - scGain) * 0.002f;
                if (scGain > 0.0003f)
                {
                    scLp += (n - scLp) * 0.08f;
                    scLp2 += (scLp - scLp2) * 0.08f;
                    s += scLp2 * 3f * scGain;
                }
                s *= gain;
                for (int c = 0; c < channels; c++) data[f * channels + c] += s;
            }
        }
    }
}
