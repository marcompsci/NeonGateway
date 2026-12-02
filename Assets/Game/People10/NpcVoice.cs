using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10: the small public API other systems use to make anyone on the street speak and react (the robbery
    /// agent's victims and witnesses, scripted moments, tests). Works on any HumanView. Lines go through the shared
    /// bubble pool (so they respect text size, high contrast, reduced motion and subtitles) and are never more than
    /// three at once; reactions play an act from the life layer and can make the person look at a point.
    ///
    ///   NpcVoice.Say(view, "Not my wallet!", NpcTone.Nervous);          // a line of your own (Loc.T it first)
    ///   NpcVoice.Say(view, LineCat.NearMiss, seed);                     // a line from the bank, in their voice
    ///   NpcVoice.React(view, LifeAct.Gasp, 1.5f, robberHead);           // a body reaction (+ a look)
    ///   NpcVoice.IsSpeaking(view); NpcVoice.Hush(view);
    ///
    /// All of these return false (and do nothing) before the street exists or for a null view.
    /// </summary>
    public static class NpcVoice
    {
        /// <summary>The live bubble pool (set by Bootstrap; previews set their own).</summary>
        public static SpeechBubbles10 Bubbles;
        /// <summary>The street's NPC director (set by Bootstrap), for picking lines and holding walkers.</summary>
        public static NpcLife10 Life;

        /// <summary>Put a line over someone's head. `seconds` 0 = long enough to read it.</summary>
        public static bool Say(HumanView view, string line, NpcTone tone = NpcTone.Dry, float seconds = 0f)
        {
            if (Bubbles == null || view == null || string.IsNullOrEmpty(line)) return false;
            bool ok = Bubbles.Show(view, line, tone, seconds);
            if (ok && Life != null) Life.NoteSpoken(view);
            return ok;
        }

        /// <summary>A line from the bank of `cat` (picked for this person's personality when the director knows
        /// them, else by `seed`). Returns false when the category is empty or nobody can speak.</summary>
        public static bool Say(HumanView view, LineCat cat, int seed)
        {
            if (Bubbles == null || view == null) return false;
            var persona = NpcPersona.Of(seed);
            var mood = persona.BaseMood;
            if (Life != null && Life.PersonaOf(view, out var p, out var m)) { persona = p; mood = m; }
            var rng = NpcRng.Of(seed, (int)cat * 131 + Time.frameCount);
            var chat = Life != null ? Life.Chat : scratch;
            int idx = chat.Pick(cat, persona, mood, ref rng);
            if (idx < 0) return false;
            var l = NpcLines.Get(idx);
            chat.Mark(idx);
            return Say(view, Loc.T(l.Text), l.Tone);
        }

        static readonly NpcChat scratch = new NpcChat();

        /// <summary>Play a reaction or habit from the life layer; optionally look at a world point while it runs.</summary>
        public static bool React(HumanView view, LifeAct act, float seconds = 0f, Vector3? lookAt = null)
        {
            if (view == null || view.Animator == null) return false;
            var a = view.Animator;
            a.PlayAct10(act, seconds);
            if (lookAt.HasValue) a.ActTarget10 = lookAt;
            if (Life != null) Life.NoteReact(view, act, a.Act10 == act ? seconds : 0f, lookAt);
            else if (lookAt.HasValue) view.SetAttention(lookAt);
            return true;
        }

        public static bool IsSpeaking(HumanView view) => Bubbles != null && view != null && Bubbles.IsSpeaking(view);

        public static void Hush(HumanView view) { if (Bubbles != null && view != null) Bubbles.Hush(view); }
    }
}
