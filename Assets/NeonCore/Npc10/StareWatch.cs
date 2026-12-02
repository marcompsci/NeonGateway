using System;

namespace NeonCore
{
    public enum StareEvent : byte { None, Glance, Ask, React, Reset }

    /// <summary>How someone takes being stared at for too long.</summary>
    public enum StareReaction : byte { Annoyed, Flustered, Flattered, Creeped, WalkOff, StareBack, Laugh }

    /// <summary>
    /// Round 10 (phase 5): being stared at. The Unity side tells each NPC every frame whether the player's view is
    /// resting on them (close, centred, on foot or crawling in a car, not fighting). Held long enough they glance
    /// back (~1 s), then speak up ("Can I help you?") at their own threshold (3-5 s: nosy, bold people notice
    /// sooner), then react by personality: annoyed, flustered, flattered, creeped out and leaving, a staring
    /// contest, or a laugh. Looking away lets it cool off; after a reaction they ignore the player for a while.
    /// A struct: one per NPC, no allocation.
    /// </summary>
    public struct StareWatch
    {
        public float Held, Away, Cool;
        /// <summary>0 nothing, 1 glanced, 2 asked, 3 reacted.</summary>
        public byte Stage;

        public const float GlanceAt = 1.0f, EscalateAfter = 2.6f, CoolDown = 25f, Forgive = 1.4f;

        /// <summary>Seconds of staring before they say something (3-5 s).</summary>
        public static float Threshold(in NpcPersona p) => Clamp(4.6f - p.Nosiness * 1.0f - p.Boldness * 0.6f, 3f, 5f);

        public StareEvent Step(bool staredAt, bool eligible, float dt, float threshold)
        {
            if (Stage >= 3)
            {
                Cool -= dt;
                if (Cool <= 0f) { Stage = 0; Held = 0f; Away = 0f; return StareEvent.Reset; }
                return StareEvent.None;
            }
            if (!eligible) staredAt = false;
            if (staredAt)
            {
                Away = 0f;
                Held += dt;
                if (Stage == 0 && Held >= GlanceAt) { Stage = 1; return StareEvent.Glance; }
                if (Stage == 1 && Held >= threshold) { Stage = 2; return StareEvent.Ask; }
                if (Stage == 2 && Held >= threshold + EscalateAfter) { Stage = 3; Cool = CoolDown; return StareEvent.React; }
                return StareEvent.None;
            }
            Away += dt;
            if (Away > Forgive || !eligible) Held = Math.Max(0f, Held - dt * 2f);
            if (Held <= 0f && Stage > 0) { Stage = 0; return StareEvent.Reset; }
            return StareEvent.None;
        }

        /// <summary>The reaction this person has (seeded: the same person reacts the same way to the same rng).</summary>
        public static StareReaction Choose(in NpcPersona p, ref NpcRng rng)
        {
            float annoyed = p.Temper * 1.2f + 0.1f;
            float flustered = (1f - p.Boldness) * 0.9f * (0.5f + p.Warmth);
            float flattered = p.Vanity * 1.3f;
            float creeped = (1f - p.Boldness) * 0.6f + (1f - p.Warmth) * 0.3f;
            float walkOff = (1f - p.Nosiness) * 0.35f + p.Temper * 0.2f;
            float stareBack = p.Boldness * p.Temper * 1.4f + p.Boldness * 0.2f;
            float laugh = p.Humour * 1.1f;
            float sum = annoyed + flustered + flattered + creeped + walkOff + stareBack + laugh;
            float u = rng.F() * sum;
            if ((u -= annoyed) < 0f) return StareReaction.Annoyed;
            if ((u -= flustered) < 0f) return StareReaction.Flustered;
            if ((u -= flattered) < 0f) return StareReaction.Flattered;
            if ((u -= creeped) < 0f) return StareReaction.Creeped;
            if ((u -= walkOff) < 0f) return StareReaction.WalkOff;
            if ((u -= stareBack) < 0f) return StareReaction.StareBack;
            return StareReaction.Laugh;
        }

        public static LifeAct ActFor(StareReaction r)
        {
            switch (r)
            {
                case StareReaction.Annoyed: return LifeAct.Annoyed;
                case StareReaction.Flustered: return LifeAct.Flustered;
                case StareReaction.Flattered: return LifeAct.Flattered;
                case StareReaction.Creeped: return LifeAct.CreepedOut;
                case StareReaction.WalkOff: return LifeAct.WaveOff;
                case StareReaction.StareBack: return LifeAct.StareBack;
                default: return LifeAct.Laugh;
            }
        }

        public static LineCat LineFor(StareReaction r)
        {
            switch (r)
            {
                case StareReaction.Annoyed: return LineCat.StareAnnoyed;
                case StareReaction.Flustered: return LineCat.StareFlustered;
                case StareReaction.Flattered: return LineCat.StareFlattered;
                case StareReaction.Creeped: return LineCat.StareCreeped;
                case StareReaction.WalkOff: return LineCat.StareWalkOff;
                case StareReaction.StareBack: return LineCat.StareBack;
                default: return LineCat.StareLaugh;
            }
        }

        /// <summary>They leave afterwards (a jog away for the creeped-out and the ones who walk off).</summary>
        public static bool Leaves(StareReaction r) => r == StareReaction.Creeped || r == StareReaction.WalkOff;

        /// <summary>
        /// Is the view resting on a person? `toPersonDot` is the cosine between the view direction and the direction to
        /// their head, `distance` metres. A narrow cone that widens a little up close (a head is bigger then).
        /// </summary>
        public static bool Looking(float toPersonDot, float distance, float maxDistance = 9f)
        {
            if (distance > maxDistance || distance < 0.4f) return false;
            float halfAngle = 6f + 10f * Clamp(1f - (distance - 1f) / 7f, 0f, 1f);   // 16 deg at 1 m, 6 deg at 8 m
            return toPersonDot >= (float)Math.Cos(halfAngle * Math.PI / 180.0);
        }

        static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
    }
}
