using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 11 (phase 11): Settings › People. NPC chatter (On / Fewer / Off), outfit comments (on / off) and the speech
    /// bubble size, which follows the Accessibility text size (or a step smaller / larger than it). Saved with the
    /// settings under its own key (<see cref="PeoplePrefs11.SaveKey"/>, written through SaveBridge like the aiming
    /// settings) - never in the game save, so a new game keeps them. Changes apply to the street at once.
    /// </summary>
    public static class PeopleSettings11
    {
        static PeoplePrefs11 prefs;
        public static event Action Changed;

        public static PeoplePrefs11 Prefs
        {
            get
            {
                if (prefs == null) prefs = PeoplePrefs11.Decode(SaveBridge.Read(PeoplePrefs11.SaveKey));
                return prefs;
            }
        }

        public static void Change(Action<PeoplePrefs11> change)
        {
            var next = Prefs.Clone();
            change(next);
            prefs = next.Normalized();
            SaveBridge.Write(PeoplePrefs11.SaveKey, prefs.Encode());
            Apply(Bootstrap.Instance);
            Changed?.Invoke();
        }

        /// <summary>Reloads from storage (tests).</summary>
        public static void Reload() { prefs = null; Apply(Bootstrap.Instance); Changed?.Invoke(); }

        /// <summary>Hands the preferences to the street (NPC life, both kinds of speech bubble).</summary>
        public static void Apply(Bootstrap g)
        {
            var p = Prefs;
            float mul = p.BubbleScale(1f);
            SpeechBubbles10.SizeMul = mul;
            RobberySpeech.SizeMul = mul;
            if (g != null && g.Npc10 != null)
            {
                g.Npc10.Prefs = p;
                // Straight away, not only when the next pedestrian is posed.
                g.Npc10.Chat.Gap = p.Gap(NpcLife10.BaseGap);
                g.Npc10.Chat.MaxUp = p.MaxUp(NpcLife10.BaseMaxUp);
                // Chatter switched off: lines already up go away now.
                if (p.Chatter == ChatterLevel.Off) g.Bubbles10?.Clear();
            }
        }

        static Segmented chatter, size;
        static NeonSwitch outfit;
        static UnityEngine.UI.Text sizeNote;
        /// <summary>The section's heading (the smoke test scrolls to it for the render).</summary>
        public static RectTransform HeadingRt { get; private set; }

        public static void Build(RectTransform list)
        {
            var p = Prefs;
            var h = Ui.Heading(list, "People", Ui.Magenta, 32);
            HeadingRt = h.rectTransform;
            chatter = Ui.Choice(list, "Street chatter", new[] { "On", "Fewer", "Off" }, ChatterIndex(p.Chatter),
                                i => Change(x => x.Chatter = i == 0 ? ChatterLevel.On : i == 1 ? ChatterLevel.Fewer : ChatterLevel.Off));
            Ui.Body(list, "Fewer: people still talk, just less often and never more than two at once. Off: no small talk. People still answer you when you stare at them or rob them.", 22);
            outfit = Ui.Switch(list, "Comments on your outfit", p.OutfitComments, v => Change(x => x.OutfitComments = v));
            size = Ui.Choice(list, "Speech bubble size", new[] { "Same as text", "Smaller", "Larger" }, (int)p.Bubbles, i => Change(x => x.Bubbles = (BubbleSize)i));
            sizeNote = Ui.Body(list, "Speech bubbles follow the text size in Accessibility.", 22);
        }

        public static void Refresh()
        {
            if (chatter == null) return;
            var p = Prefs;
            chatter.Set(ChatterIndex(p.Chatter));
            outfit.Set(p.OutfitComments);
            size.Set((int)p.Bubbles);
        }

        static int ChatterIndex(ChatterLevel c) => c == ChatterLevel.On ? 0 : c == ChatterLevel.Fewer ? 1 : 2;

        // Smoke test: tap the rows the way a finger would.
        public static void ScriptChatter(int i) => chatter?.Click(i);
        public static void ScriptOutfit() { if (outfit != null) outfit.Toggle(); }
        public static void ScriptSize(int i) => size?.Click(i);
        public static int ChatterShown => chatter != null ? chatter.Index : -1;
        public static bool Built => chatter != null;
    }
}
