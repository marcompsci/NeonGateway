using System;

namespace NeonCore
{
    /// <summary>Things the street remembers about the player (for callbacks: "you're the one who hit the hydrant").</summary>
    public enum Gossip : byte { Crash, NearMiss, Stare, Outfit, Any }

    /// <summary>
    /// Round 10 (phase 3): who gets to speak, and what. One per street. Keeps speech rare enough to stay funny: a global
    /// gap between new lines, a cap on bubbles up at once, a per-person cooldown (kept by the caller), and a ring of
    /// recently used lines so nobody repeats a joke within the next ~90 lines. Lines are picked by category and
    /// weighted by the speaker's tone (warm people say warm things). Callbacks use what the street remembers.
    /// Deterministic for a given rng; no allocation.
    /// </summary>
    public sealed class NpcChat
    {
        public float Gap = 2.4f;
        public int MaxUp = 3;
        float gapLeft, time;
        int up;
        readonly int[] recent = new int[96];
        int recentHead, recentCount;
        readonly float[] gossipAt = new float[5];
        /// <summary>Round 11: when the street last made a callback about each thing (so one stare isn't brought up
        /// by every passer-by for ten minutes).</summary>
        readonly float[] spentAt = new float[5];
        /// <summary>Round 11: a callback about the same thing waits this long after the last one (unless it happens again).</summary>
        public const float CallbackRest = 150f;
        public int Said { get; private set; }
        public int LastLine { get; private set; } = -1;

        public NpcChat() { for (int i = 0; i < gossipAt.Length; i++) { gossipAt[i] = -1e9f; spentAt[i] = -1e9f; } }

        public void Reset()
        {
            gapLeft = 0f; time = 0f; up = 0; recentHead = recentCount = 0; Said = 0; LastLine = -1;
            for (int i = 0; i < gossipAt.Length; i++) { gossipAt[i] = -1e9f; spentAt[i] = -1e9f; }
        }

        public void Tick(float dt, int bubblesUp) { time += dt; if (gapLeft > 0f) gapLeft -= dt; up = bubblesUp; }

        /// <summary>A new line may start now (urgent lines - reactions to the player - skip the gap but not the cap).</summary>
        public bool Open(bool urgent) => up < MaxUp && (urgent || gapLeft <= 0f);

        public void Note(Gossip g) => gossipAt[(int)g] = time;

        /// <summary>Seconds since the street last saw this (huge when never).</summary>
        public float Since(Gossip g) => time - gossipAt[(int)g];

        /// <summary>A callback worth making now (the event happened 20 s - 10 min ago), else None.</summary>
        public LineCat Callback(ref NpcRng rng)
        {
            var best = LineCat.None;
            float bestAge = float.MaxValue;
            for (int g = 0; g < 4; g++)
            {
                float age = time - gossipAt[g];
                if (age < 20f || age > 600f || age >= bestAge) continue;
                if (spentAt[g] > gossipAt[g] && time - spentAt[g] < CallbackRest) continue;   // round 11: already brought up
                bestAge = age;
                best = g == 0 ? LineCat.CallbackCrash : g == 1 ? LineCat.CallbackNearMiss : g == 2 ? LineCat.CallbackStare : LineCat.CallbackOutfit;
            }
            if (best == LineCat.None && time - gossipAt[0] < 1800f && time - spentAt[4] > CallbackRest && rng.Chance(0.2f)) best = LineCat.CallbackAny;
            return best;
        }

        /// <summary>Round 11: a callback line of `cat` went up (the street rests that topic for a while).</summary>
        public void Spend(LineCat cat)
        {
            int g = cat == LineCat.CallbackCrash ? 0 : cat == LineCat.CallbackNearMiss ? 1 : cat == LineCat.CallbackStare ? 2
                  : cat == LineCat.CallbackOutfit ? 3 : cat == LineCat.CallbackAny ? 4 : -1;
            if (g >= 0) spentAt[g] = time;
        }

        /// <summary>Picks a line of `cat` for this speaker (tone-weighted, not used lately). -1 when the category is empty.</summary>
        public int Pick(LineCat cat, in NpcPersona p, NpcMood mood, ref NpcRng rng)
        {
            int s = NpcLines.Start(cat), n = NpcLines.CountOf(cat);
            if (n <= 0) return -1;
            // Weighted reservoir over the category, skipping recent lines (unless all are recent).
            int pick = -1; float total = 0f;
            for (int pass = 0; pass < 2 && pick < 0; pass++)
                for (int i = 0; i < n; i++)
                {
                    int idx = s + i;
                    if (pass == 0 && Recent(idx)) continue;
                    float w = NpcLines.ToneWeight(NpcLines.Get(idx).Tone, p, mood);
                    if (w <= 0.01f) w = 0.01f;
                    total += w;
                    if (rng.F() * total < w) pick = idx;
                }
            return pick;
        }

        bool Recent(int idx)
        {
            for (int i = 0; i < recentCount; i++) if (recent[i] == idx) return true;
            return false;
        }

        /// <summary>The line went up: start the gap, remember it.</summary>
        public void Mark(int idx)
        {
            if (idx < 0) return;
            recent[recentHead] = idx;
            recentHead = (recentHead + 1) % recent.Length;
            if (recentCount < recent.Length) recentCount++;
            gapLeft = Gap;
            Said++;
            LastLine = idx;
        }

        /// <summary>How long a bubble stays up: time to read it, 2.2-6.5 s.</summary>
        public static float ReadTime(string text) => text == null ? 2.2f : Math.Max(2.2f, Math.Min(6.5f, 1.4f + 0.06f * text.Length));

        /// <summary>The category a moment calls for, from what's around (None = nothing worth saying).</summary>
        public static LineCat Ambient(in NpcContext c, ref NpcRng rng, bool phone)
        {
            if (phone) return LineCat.PhoneCall;
            float u = rng.F();
            if (c.Festival && u < 0.35f) return LineCat.Festival;
            switch (c.Weather)
            {
                case WeatherFeel.Cold: if (u < 0.45f) return LineCat.Fog; break;
                case WeatherFeel.Hot: if (u < 0.45f) return LineCat.Heat; break;
                case WeatherFeel.Wet: if (u < 0.45f) return LineCat.Rain; break;
                case WeatherFeel.Windy: if (u < 0.35f) return LineCat.Storm; break;
            }
            u = rng.F();
            if (c.Hour >= 6f && c.Hour < 10f && u < 0.2f) return LineCat.Morning;
            if ((c.Hour >= 21f || c.Hour < 4f) && u < 0.25f) return LineCat.Night;
            return rng.Chance(0.3f) ? LineCat.City : LineCat.Ambient;
        }
    }
}
