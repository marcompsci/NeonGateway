using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>How much the street talks: nothing, now and then, or as designed.</summary>
    public enum ChatterLevel : byte { Off, Fewer, On }

    /// <summary>Speech bubble size: the text-size setting as it is, or a step down / up from it.</summary>
    public enum BubbleSize : byte { FollowText, Smaller, Larger }

    /// <summary>
    /// Round 11 (phase 11): Settings › People. NPC chatter (on / fewer / off), outfit comments (on / off) and the speech
    /// bubble size, which always follows the accessibility text size (optionally a step smaller or larger). Saved with
    /// the settings under its own key, never in the game save; a new game keeps them.
    ///
    /// Chatter Off silences small talk (ambient lines, phone calls, greetings, car comments, callbacks, arguments, music
    /// and meet cheering). People still answer the player directly - a stare, a hold-up, a carjack - because those
    /// lines are how the game tells you what happened. Fewer keeps everything but spaces it out: a longer gap between
    /// lines, at most two bubbles up, and about a third of the small talk.
    /// </summary>
    public sealed class PeoplePrefs11
    {
        /// <summary>The settings key ("neon.unity.*" like the other Unity-only settings; never the Swift keys).</summary>
        public const string SaveKey = "neon.unity.people.v1";

        public ChatterLevel Chatter = ChatterLevel.On;
        public bool OutfitComments = true;
        public BubbleSize Bubbles = BubbleSize.FollowText;

        public PeoplePrefs11 Clone() => (PeoplePrefs11)MemberwiseClone();

        public PeoplePrefs11 Normalized()
        {
            var c = Clone();
            if (!Enum.IsDefined(typeof(ChatterLevel), c.Chatter)) c.Chatter = ChatterLevel.On;
            if (!Enum.IsDefined(typeof(BubbleSize), c.Bubbles)) c.Bubbles = BubbleSize.FollowText;
            return c;
        }

        /// <summary>Small-talk chance multiplier (Off 0, Fewer ~1/3, On 1).</summary>
        public float ChatScale => Chatter == ChatterLevel.Off ? 0f : Chatter == ChatterLevel.Fewer ? 0.35f : 1f;

        /// <summary>The gap between new lines (seconds) for a base gap.</summary>
        public float Gap(float baseGap) => Chatter == ChatterLevel.Fewer ? baseGap * 2.5f : baseGap;

        /// <summary>Bubbles up at once.</summary>
        public int MaxUp(int baseMax) => Chatter == ChatterLevel.Fewer ? Math.Min(baseMax, 2) : baseMax;

        /// <summary>The bubble scale for the text-size setting `textScale` (the bubble always follows it).</summary>
        public float BubbleScale(float textScale)
        {
            float t = float.IsNaN(textScale) ? 1f : Math.Max(0.5f, Math.Min(2f, textScale));
            return t * (Bubbles == BubbleSize.Smaller ? 0.85f : Bubbles == BubbleSize.Larger ? 1.2f : 1f);
        }

        /// <summary>Lines that answer the player directly (always shown, even with chatter off).</summary>
        public static bool Direct(LineCat c) => c >= LineCat.StareGlance && c <= LineCat.StareLaugh;

        /// <summary>May a line of `cat` go up at this chatter level? (Outfit comments have their own switch.)</summary>
        public bool Allows(LineCat cat) => cat != LineCat.None && (Chatter != ChatterLevel.Off || Direct(cat));

        public string Encode() => Json.Write(new Dictionary<string, object>
        {
            ["chatter"] = (long)Chatter, ["outfit"] = OutfitComments, ["bubbles"] = (long)Bubbles,
        });

        /// <summary>Never throws: damaged or missing values keep their defaults.</summary>
        public static PeoplePrefs11 Decode(string json)
        {
            var p = new PeoplePrefs11();
            try
            {
                var d = string.IsNullOrEmpty(json) ? null : Json.ParseObject(json);
                if (d == null) return p;
                p.Chatter = (ChatterLevel)d.Int("chatter", (int)p.Chatter);
                p.OutfitComments = d.Bool("outfit", p.OutfitComments);
                p.Bubbles = (BubbleSize)d.Int("bubbles", (int)p.Bubbles);
            }
            catch { return new PeoplePrefs11(); }
            return p.Normalized();
        }
    }
}
