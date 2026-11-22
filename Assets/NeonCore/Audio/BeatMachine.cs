using System;

namespace NeonCore
{
    /// <summary>
    /// Aurora FM's drum machine and synths: renders a `RadioTrack` sample by sample. Kick (pitch-dropping sine
    /// with a click), snare or clap (tone + filtered noise), hats (high-passed noise, with rolls), a sliding,
    /// saturated 808, chords (electric piano, dark pad, pluck or bells), a whistle-ish lead on the hook, and
    /// vinyl hiss on the chill tracks. An eight-bar arrangement (intro, verse, hook, verse, break, hook, outro)
    /// drops parts in and out. Round 6: soul tracks get tremolo keys and a sung-sounding lead with a wider vibrato;
    /// lo-fi tracks get tape wobble on the keys, low-passed (dusty) drums and the vinyl bed. One extra sine per sample
    /// at most for those two moods.
    ///
    /// `Render` runs on the audio thread: no allocations, no locks, no LINQ. Load a track from the main thread
    /// only between renders (the game swaps a whole machine instead).
    /// </summary>
    public sealed class BeatMachine
    {
        const float TwoPi = (float)(Math.PI * 2);
        static readonly int[] Minor = { 0, 2, 3, 5, 7, 8, 10 };

        readonly float sr, dt;
        RadioTrack track;
        double samplesPerStep;
        long sample;
        int step = -1;
        double nextStepAt;
        uint noise = 0x9E3779B9u;

        // Voices.
        float kickT = 9, kickPhase;
        float snareT = 9, snarePhase;
        float hatT = 9, hatDecay = 60, hatRollEvery, hatRollLeft;
        float hpPrev, hpOut;
        float bassT = 9, bassPhase, bassFreq, bassTarget, bassAmp;
        bool bassOn;
        float chordT = 9;
        readonly float[] chordFreq = new float[4];
        readonly float[] chordPhase = new float[8];
        float padLp;
        float leadT = 9, leadPhase, leadFreq;
        bool leadOn;
        float vinylLp, crackle;
        float lfoPhase, drumLp;
        float master = 0.9f;

        public RadioTrack Track => track;
        public long SamplePosition => sample;
        public double Seconds => sample / (double)sr;
        public double Duration => track?.Duration ?? 0;
        /// <summary>The track has played through (the station moves on).</summary>
        public bool Ended => track != null && Seconds >= Duration;
        /// <summary>The loudest sample of the last render (for tests and a level meter).</summary>
        public float LastPeak { get; private set; }

        public BeatMachine(int sampleRate)
        {
            sr = sampleRate;
            dt = 1f / sampleRate;
        }

        public void Load(RadioTrack t, double startSeconds = 0)
        {
            track = t;
            samplesPerStep = sr * 60.0 / t.Bpm / 4.0;
            sample = (long)(startSeconds * sr);
            step = (int)(sample / samplesPerStep) - 1;
            nextStepAt = StepStart(step + 1);
            kickT = snareT = hatT = bassT = chordT = leadT = 9;
            bassOn = leadOn = false;
            uint h = 2166136261u;
            foreach (char c in t.Id) h = unchecked((h ^ c) * 16777619u);
            noise = (0x9E3779B9u ^ h) | 1u;
        }

        double StepStart(int n) => n * samplesPerStep + ((n & 1) == 1 ? track.Swing * samplesPerStep : 0);

        float Noise()
        {
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;
            return (noise & 0xFFFFFF) / 8388608f - 1f;
        }

        static float Midi(float note) => 440f * (float)Math.Pow(2, (note - 69) / 12.0);

        int Degree(char c, out bool valid)
        {
            valid = c >= '0' && c <= '7';
            if (!valid) return 0;
            int d = c - '0';
            return d == 7 ? 12 : Minor[d];
        }

        /// <summary>Section of the arrangement for a bar: 0 intro, 1 verse, 2 hook, 3 break, 4 outro.</summary>
        public static int Section(int bar, int bars)
        {
            int s = bar / 8;
            int total = Math.Max(1, bars / 8);
            if (s == 0) return 0;
            if (s >= total - 1) return 4;
            switch ((s - 1) % 5) { case 0: return 1; case 1: return 2; case 2: return 1; case 3: return 3; default: return 2; }
        }

        void Trigger(int n)
        {
            var t = track;
            int i = n & 15;
            int bar = n >> 4;
            int section = Section(bar, t.Bars);
            bool drums = section == 1 || section == 2 || (section == 4 && bar % 8 < 4);
            bool hats = section != 3;
            bool bass = section == 1 || section == 2 || section == 3;
            bool lead = section == 2;
            // Last bar of a section: drop the kick for a breath.
            bool fill = bar % 8 == 7;

            if (drums && t.Kick[i] == 'x' && !(fill && i >= 8)) { kickT = 0; kickPhase = 0; }
            if (drums && t.Snare[i] == 'x') { snareT = 0; snarePhase = 0; }
            if (fill && drums && i >= 12) { snareT = 0; } // a little roll into the next section
            if (hats)
            {
                char h = t.Hats[i];
                if (h == 'x') { hatT = 0; hatDecay = t.Mood == TrackMood.Heavy ? 90 : 60; hatRollLeft = 0; }
                else if (h == 'o') { hatT = 0; hatDecay = 9; hatRollLeft = 0; }
                else if (h == 'r') { hatT = 0; hatDecay = 110; hatRollLeft = 2; hatRollEvery = (float)(samplesPerStep / 3 / sr); }
            }
            if (bass)
            {
                char b = t.Bass[i];
                int deg = Degree(b, out bool note);
                if (note)
                {
                    bassTarget = Midi(t.Root - 12 + deg);
                    // Bay tracks slide into the note; everything else lands on it.
                    if (!bassOn || t.Mood != TrackMood.Bay) bassFreq = bassTarget;
                    bassT = 0;
                    bassOn = true;
                }
                else if (b == '.') bassOn = false;
            }
            else bassOn = false;
            if (i == 0)
            {
                int chordDeg = t.Chords[bar % t.Chords.Length];
                int baseNote = t.Root + 12 + Minor[chordDeg % 7];
                // A minor-key triad on that degree, plus the seventh for colour.
                for (int k = 0; k < 4; k++)
                {
                    int d = chordDeg + k * 2;
                    int semis = Minor[d % 7] + 12 * (d / 7) - Minor[chordDeg % 7];
                    chordFreq[k] = Midi(baseNote + semis);
                }
                chordT = 0;
            }
            if (t.Keys == KeysSound.Pluck && (i & 1) == 0 && i != 0) chordT = 0;
            if (lead)
            {
                char c = t.Lead[(bar & 1) * 16 + i];
                int deg = Degree(c, out bool note);
                if (note) { leadFreq = Midi(t.Root + 24 + deg); leadT = 0; leadOn = true; }
                else if (c == '.') leadOn = false;
            }
            else leadOn = false;
        }

        /// <summary>Fills `data` (interleaved, `channels` wide) with the next samples, times `gain`.</summary>
        public void Render(float[] data, int channels, float gain)
        {
            if (track == null || channels <= 0)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }
            var t = track;
            bool lofi = t.Mood == TrackMood.LoFi, soul = t.Mood == TrackMood.Soul;
            bool chill = t.Mood == TrackMood.Chill || lofi;
            float lfoRate = lofi ? 0.45f : soul ? 5.2f : 0f;
            float kickDecay = t.Mood == TrackMood.Heavy ? 5f : soul ? 6.2f : 7f;
            float hatGain = lofi ? 0.075f : chill ? 0.1f : soul ? 0.11f : 0.14f;
            float vibDepth = soul ? 0.012f : 0.006f, leadGain = t.Mood == TrackMood.Bay ? 0.09f : soul ? 0.075f : lofi ? 0.05f : 0.06f;
            float drive = (float)t.BassDrive;
            float driveNorm = (float)Math.Tanh(drive);
            float bassDecay = (float)t.BassDecay;
            float peak = 0;
            int frames = data.Length / channels;
            for (int f = 0; f < frames; f++)
            {
                while (sample >= nextStepAt)
                {
                    step++;
                    Trigger(step);
                    nextStepAt = StepStart(step + 1);
                }
                sample++;
                float s = 0;
                // Round 6: one slow LFO (lo-fi tape wobble) or a fast one (soul tremolo).
                float lfo = 0;
                if (lfoRate > 0)
                {
                    lfoPhase += lfoRate * dt;
                    if (lfoPhase > 1) lfoPhase -= 1;
                    lfo = (float)Math.Sin(lfoPhase * TwoPi);
                }
                float kdt = lofi ? dt * (1f + 0.0045f * lfo) : dt;

                // Kick.
                if (kickT < 0.6f)
                {
                    float freq = 46f + 90f * (float)Math.Exp(-kickT * 30f);
                    kickPhase += freq * dt;
                    if (kickPhase > 1) kickPhase -= 1;
                    float amp = (float)Math.Exp(-kickT * kickDecay);
                    s += (float)Math.Sin(kickPhase * TwoPi) * amp * 0.85f;
                    if (kickT < 0.004f) s += Noise() * 0.25f;
                    kickT += dt;
                }

                // Snare / clap.
                if (snareT < 0.4f)
                {
                    float n = Noise();
                    float env;
                    if (t.Clap)
                    {
                        float tt = snareT < 0.03f ? (snareT % 0.01f) : snareT - 0.02f;
                        env = (float)Math.Exp(-tt * 38f);
                        s += n * env * 0.42f;
                    }
                    else
                    {
                        snarePhase += 185f * dt;
                        if (snarePhase > 1) snarePhase -= 1;
                        env = (float)Math.Exp(-snareT * 16f);
                        s += ((float)Math.Sin(snarePhase * TwoPi) * (float)Math.Exp(-snareT * 30f) * 0.3f + n * env * 0.32f);
                    }
                    snareT += dt;
                }

                // Hats: high-passed noise.
                {
                    float n = Noise();
                    hpOut = 0.92f * (hpOut + n - hpPrev);
                    hpPrev = n;
                    if (hatT < 0.5f)
                    {
                        s += hpOut * (float)Math.Exp(-hatT * hatDecay) * hatGain;
                        hatT += dt;
                        if (hatRollLeft > 0 && hatT >= hatRollEvery) { hatT = 0; hatRollLeft--; }
                    }
                }

                // Lo-fi: the drums (everything so far) through a dusty one-pole low-pass.
                if (lofi) { drumLp += (s - drumLp) * 0.22f; s = drumLp * 1.15f; }

                // 808.
                if (bassOn || bassAmp > 0.0005f)
                {
                    bassFreq += (bassTarget - bassFreq) * 0.0016f;
                    bassPhase += bassFreq * dt;
                    if (bassPhase > 1) bassPhase -= 1;
                    float target = bassOn ? (float)Math.Exp(-bassT / bassDecay) : 0f;
                    float attack = bassT < 0.004f ? bassT / 0.004f : 1f;
                    bassAmp += (target * attack - bassAmp) * 0.01f;
                    float raw = (float)Math.Sin(bassPhase * TwoPi);
                    s += (float)Math.Tanh(raw * drive) / driveNorm * bassAmp * 0.55f;
                    bassT += dt;
                }

                // Chords.
                if (chordT < 4f)
                {
                    float keys = 0;
                    switch (t.Keys)
                    {
                        case KeysSound.ElectricPiano:
                        {
                            float env = (float)Math.Exp(-chordT * 1.6f) * Math.Min(1f, chordT * 200f);
                            for (int k = 0; k < 4; k++)
                            {
                                chordPhase[k] += chordFreq[k] * kdt;
                                if (chordPhase[k] > 1) chordPhase[k] -= 1;
                                float ph = chordPhase[k] * TwoPi;
                                keys += (float)Math.Sin(ph + 1.1f * env * (float)Math.Sin(ph * 2));
                            }
                            keys *= env * 0.07f;
                            break;
                        }
                        case KeysSound.DarkPad:
                        {
                            float env = Math.Min(1f, chordT * 1.5f) * (chordT > 3.2f ? Math.Max(0, (4f - chordT) / 0.8f) : 1f);
                            float sum = 0;
                            for (int k = 0; k < 4; k++)
                            {
                                for (int v = 0; v < 2; v++)
                                {
                                    int idx = k * 2 + v;
                                    chordPhase[idx] += chordFreq[k] * (v == 0 ? 0.997f : 1.004f) * dt;
                                    if (chordPhase[idx] > 1) chordPhase[idx] -= 1;
                                    sum += chordPhase[idx] * 2 - 1;
                                }
                            }
                            padLp += (sum - padLp) * 0.035f;
                            keys = padLp * env * 0.045f;
                            break;
                        }
                        case KeysSound.Pluck:
                        {
                            float env = (float)Math.Exp(-chordT * 9f);
                            int k = (int)(step & 3);
                            chordPhase[k] += chordFreq[k] * kdt;
                            if (chordPhase[k] > 1) chordPhase[k] -= 1;
                            float sq = chordPhase[k] < 0.5f ? 1f : -1f;
                            padLp += (sq - padLp) * (0.05f + 0.25f * env);
                            keys = padLp * env * 0.12f;
                            break;
                        }
                        default:
                        {
                            float env = (float)Math.Exp(-chordT * 2.4f) * Math.Min(1f, chordT * 300f);
                            for (int k = 0; k < 3; k++)
                            {
                                chordPhase[k] += chordFreq[k] * 2 * kdt;
                                if (chordPhase[k] > 1) chordPhase[k] -= 1;
                                float ph = chordPhase[k] * TwoPi;
                                keys += (float)Math.Sin(ph) + 0.3f * (float)Math.Sin(ph * 3.01f);
                            }
                            keys *= env * 0.06f;
                            break;
                        }
                    }
                    if (soul) keys *= 0.82f + 0.18f * lfo;
                    s += keys;
                    chordT += dt;
                }

                // Lead: a sine with vibrato, soft attack.
                if (leadOn || leadT < 0.3f)
                {
                    float vib = 1f + vibDepth * (float)Math.Sin(leadT * 34f);
                    leadPhase += leadFreq * vib * dt;
                    if (leadPhase > 1) leadPhase -= 1;
                    float env = Math.Min(1f, leadT * 40f) * (leadOn ? 1f : Math.Max(0f, 1f - leadT / 0.3f));
                    s += (float)Math.Sin(leadPhase * TwoPi) * env * leadGain;
                    leadT += dt;
                }

                // Vinyl: low hiss and the odd crackle.
                if (chill)
                {
                    float n = Noise();
                    vinylLp += (n - vinylLp) * 0.2f;
                    s += vinylLp * 0.012f;
                    if ((noise & 0x3FFF) == 7) crackle = 0.18f;
                    s += crackle * n;
                    crackle *= 0.9f;
                }

                // Master: gentle glue and a soft clip, so it never splats.
                float o = (float)Math.Tanh(s * 1.1f) * master * gain;
                float a = o < 0 ? -o : o;
                if (a > peak) peak = a;
                int at = f * channels;
                for (int c = 0; c < channels; c++) data[at + c] = o;
            }
            LastPeak = peak;
        }
    }
}
