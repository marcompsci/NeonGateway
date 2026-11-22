using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// The Unity side of Loc: loads the string tables from Resources (Localization/Resources/NGLoc/es.txt, plain text),
    /// picks the language before the first label is built (from the saved settings, so even the loading screen is in
    /// the player's language), and re-labels every screen when the language changes. Every label made by Ui.Label from
    /// a string the tables know gets a LocLabel; switching language rewrites those labels whose text the game hasn't
    /// changed since. Nothing here runs per frame.
    /// </summary>
    public static class LocUi
    {
        static bool ready;

        /// <summary>Hooks the loader and applies the saved language. Safe to call more than once.</summary>
        public static void Ensure()
        {
            if (ready) return;
            ready = true;
            Loc.Loader = code =>
            {
                var asset = Resources.Load<TextAsset>("NGLoc/" + code);
                return asset != null ? asset.text : null;
            };
            string pref = "system";
            try { pref = UxPrefs.FromSettings(SaveBridge.Read(SaveCodec.UnitySettingsKey)).Language; } catch { pref = "system"; }
            Loc.Set(Resolve(pref));
        }

        public static bool SystemIsSpanish => Application.systemLanguage == SystemLanguage.Spanish;

        public static string Resolve(string pref) => Loc.Resolve(pref, SystemIsSpanish);

        /// <summary>Ui.Label's hook: the text in the current language, remembering the source when it can change.</summary>
        public static string Label(Text t, string text)
        {
            Ensure();
            if (string.IsNullOrEmpty(text) || !Loc.Known(text)) return text;
            var shown = Loc.T(text);
            var mark = t.GetComponent<LocLabel>();
            if (mark == null) mark = t.gameObject.AddComponent<LocLabel>();
            mark.Source = text;
            mark.Applied = shown;
            return shown;
        }

        /// <summary>Applies a language choice ("system", "en", "es"). Re-labels built screens if it changed.</summary>
        public static bool Apply(string pref)
        {
            Ensure();
            if (!Loc.Set(Resolve(pref))) return false;
            Relabel();
            return true;
        }

        /// <summary>Labels rewritten by the last Relabel (the smoke test reads it).</summary>
        public static int LastRelabelled { get; private set; }

        public static void Relabel()
        {
            int n = 0;
            foreach (var mark in Object.FindObjectsByType<LocLabel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var t = mark.GetComponent<Text>();
                if (t == null || mark.Source == null) continue;
                // The game wrote something else into this label since: it owns the text now.
                if (t.text != mark.Applied) continue;
                var shown = Loc.T(mark.Source);
                mark.Applied = shown;
                if (t.text != shown) { t.text = shown; n++; }
            }
            LastRelabelled = n;
        }
    }

    /// <summary>A label built from a translatable string: its English source and the text last put in it.</summary>
    public sealed class LocLabel : MonoBehaviour
    {
        public string Source;
        public string Applied;
    }
}
