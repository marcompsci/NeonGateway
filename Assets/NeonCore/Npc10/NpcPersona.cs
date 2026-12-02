using System;

namespace NeonCore
{
    /// <summary>A tiny xorshift generator (a struct: no allocation, copyable, deterministic per seed).</summary>
    public struct NpcRng
    {
        uint s;
        public NpcRng(uint seed) { s = seed == 0 ? 0x9E3779B9u : seed; Next(); Next(); }
        public static NpcRng Of(int id, int salt = 0)
        {
            uint h = (uint)id * 2654435761u ^ (uint)salt * 2246822519u ^ 0x5bd1e995u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12;
            return new NpcRng(h | 1u);
        }
        public uint Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
        /// <summary>0..1 (exclusive of 1).</summary>
        public float F() => (Next() & 0xFFFFFF) / 16777216f;
        public float Range(float a, float b) => a + (b - a) * F();
        public int Below(int n) => n <= 0 ? 0 : (int)(Next() % (uint)n);
        public bool Chance(float p) => F() < p;
    }

    /// <summary>A day plan: when they're out, how energetic, what they tend to do (the brain deviates from it).</summary>
    public enum NpcRoutine : byte { Commuter, Jogger, Shopper, Tourist, NightOwl, Local, Worker }

    /// <summary>
    /// Round 10 (phase 2): who an NPC is. Seeded from the pedestrian's id, so the same person is the same person every
    /// time you meet them, but nothing about them is visible to the player except how they act. Traits are 0..1.
    /// The walking signature (gait, carriage, asymmetry, look style) leans on the traits: bold, vain people swagger,
    /// tired ones shuffle, shy ones walk hunched and glance away.
    /// </summary>
    public struct NpcPersona
    {
        public float Boldness, Humour, Temper, Vanity, Nosiness, MoodSwing, Energy, Warmth;
        public GaitStyle Gait;
        public NpcMood BaseMood;
        public ArmCarriage Carriage;
        public Asymmetry Asym;
        public LookStyle Look;
        public NpcRoutine Routine;
        public bool LeftHanded;
        /// <summary>Dance tempo (beats per minute) when the music takes them.</summary>
        public float Tempo;
        public int Seed;

        /// <summary>The person behind pedestrian `id`, carrying `prop` (the carriage never fights the prop for a hand).</summary>
        public static NpcPersona Of(int id, PropHeld prop = PropHeld.None, int salt = 0)
        {
            var r = NpcRng.Of(id, salt + 1000);
            var p = new NpcPersona { Seed = id };
            // Traits: a bell-ish curve (mean of two) so extremes are rarer and memorable.
            float T() => (r.F() + r.F()) * 0.5f;
            p.Boldness = T(); p.Humour = T(); p.Temper = T(); p.Vanity = T(); p.Nosiness = T();
            p.MoodSwing = r.F(); p.Energy = T(); p.Warmth = T();
            p.LeftHanded = r.Chance(0.11f);
            p.Tempo = r.Range(96f, 126f);
            p.Routine = (NpcRoutine)r.Below(7);
            if (p.Routine == NpcRoutine.Jogger) p.Energy = Math.Max(p.Energy, 0.6f);
            if (p.Routine == NpcRoutine.NightOwl) p.Humour = Math.Max(p.Humour, 0.45f);

            // Gait: every style scores from the traits plus noise; the best wins.
            float best = float.MinValue; int pick = 0;
            for (int g = 0; g < Motion10.Gaits; g++)
            {
                float s = r.F() * 0.9f;
                switch ((GaitStyle)g)
                {
                    case GaitStyle.Stroll: s += 0.3f; break;
                    case GaitStyle.Brisk: s += p.Energy * 0.35f + (p.Routine == NpcRoutine.Commuter ? 0.2f : 0f) + 0.08f; break;
                    case GaitStyle.Swagger: s += p.Boldness * 0.5f + p.Vanity * 0.45f - 0.3f; break;
                    case GaitStyle.Shuffle: s += (1f - p.Energy) * 0.6f - 0.08f; break;
                    case GaitStyle.Bouncy: s += p.Energy * 0.4f + p.Humour * 0.35f - 0.2f; break;
                    case GaitStyle.Weary: s += (1f - p.Energy) * 0.5f + (p.Routine == NpcRoutine.Worker ? 0.25f : 0f) - 0.1f; break;
                    case GaitStyle.Proud: s += p.Vanity * 0.55f - 0.1f; break;
                    case GaitStyle.Hunched: s += (1f - p.Boldness) * 0.55f - 0.08f; break;
                    case GaitStyle.Glide: s += p.Vanity * 0.3f + (1f - p.Temper) * 0.2f; break;
                    case GaitStyle.March: s += p.Temper * 0.35f + p.Energy * 0.3f - 0.08f; break;
                    case GaitStyle.Sway: s += p.Humour * 0.3f + p.Warmth * 0.2f - 0.05f; break;
                    case GaitStyle.Amble: s += (1f - p.Energy) * 0.3f + (p.Routine == NpcRoutine.Tourist ? 0.4f : 0f); break;
                }
                if (s > best) { best = s; pick = g; }
            }
            p.Gait = (GaitStyle)pick;

            // Resting mood.
            float c = p.Warmth * 0.6f + p.Humour * 0.3f, g2 = p.Temper * 0.8f, a = (1f - p.Boldness) * 0.6f, t = (1f - p.Energy) * 0.7f;
            float m = Math.Max(Math.Max(c, g2), Math.Max(a, t));
            p.BaseMood = m < 0.38f ? NpcMood.Neutral : m == c ? NpcMood.Cheerful : m == g2 ? NpcMood.Grumpy : m == a ? NpcMood.Anxious : NpcMood.Tired;
            if (r.Chance(0.3f)) p.BaseMood = NpcMood.Neutral;

            // Carriage (with what the hands are free for).
            for (int tries = 0; tries < 12; tries++)
            {
                float u = r.F();
                var cg = u < 0.38f ? ArmCarriage.Natural : u < 0.5f ? ArmCarriage.Pockets : u < 0.6f ? ArmCarriage.OnePocket
                    : u < 0.67f ? ArmCarriage.BehindBack : u < 0.74f ? ArmCarriage.StrapHold : u < 0.8f ? ArmCarriage.Clasped
                    : u < 0.9f ? ArmCarriage.WideSwing : ArmCarriage.Tight;
                if (cg == ArmCarriage.WideSwing && p.Boldness < 0.35f) continue;
                if (cg == ArmCarriage.Tight && p.Boldness > 0.7f) continue;
                if (!Motion10.Fits(cg, prop)) continue;
                p.Carriage = cg;
                break;
            }
            if (!Motion10.Fits(p.Carriage, prop)) p.Carriage = ArmCarriage.Natural;

            p.Asym = (Asymmetry)r.Below(Motion10.Asyms);
            p.Look = p.Nosiness > 0.65f ? LookStyle.Nosy : p.Boldness < 0.3f ? LookStyle.Shy : (LookStyle)r.Below(Motion10.Looks);
            return p;
        }

        /// <summary>The walking signature right now (mood and weather come from the moment).</summary>
        public MotionSignature Signature(NpcMood mood, WeatherFeel weather, PropHeld prop) => new MotionSignature
        {
            Gait = Gait, Mood = mood, Carriage = Motion10.Fits(Carriage, prop) ? Carriage : ArmCarriage.Natural,
            Prop = prop, Weather = weather, Asym = Asym, Look = Look,
        };

        /// <summary>Hours this routine is most at home on the street (1 = peak).</summary>
        public float RoutineEnergy(float hour)
        {
            float h = ((hour % 24f) + 24f) % 24f;
            switch (Routine)
            {
                case NpcRoutine.Commuter: return Peak(h, 8f, 1.6f) + Peak(h, 18f, 1.8f) * 0.9f + 0.25f;
                case NpcRoutine.Jogger: return Peak(h, 7f, 2f) + Peak(h, 19f, 2f) * 0.7f + 0.3f;
                case NpcRoutine.Shopper: return Peak(h, 14f, 4f) + 0.2f;
                case NpcRoutine.Tourist: return Peak(h, 13f, 5f) + 0.3f;
                case NpcRoutine.NightOwl: return Peak(h, 23.5f, 3f) + Peak(h - 24f, 23.5f, 3f) + 0.15f;
                case NpcRoutine.Worker: return Peak(h, 12.5f, 1.2f) + 0.35f;
                default: return 0.55f;
            }
        }

        static float Peak(float h, float at, float width)
        {
            float d = (h - at) / width;
            return (float)Math.Exp(-d * d);
        }
    }

    /// <summary>Lets the Unity side pause a walker (0), let them walk (1) or hurry them (a jog burst, &gt; 1).
    /// <see cref="Crowd.PaceHook"/> asks it for walkers on no errand.</summary>
    public interface ICrowdPace
    {
        double PaceScale(int pedestrianId);
    }
}
