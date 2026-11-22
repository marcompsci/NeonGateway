using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phases 25-29), wired from UxFeatures.cs (InitUx, ApplyUx, UxLateTick): apps unlocking as the player
    /// progresses (a "NEW APP" toast, a notice and an intro card the first time it opens), the notification centre
    /// collecting the toasts worth keeping (texts, trophies, challenges, events, business tills ready), the controller
    /// remap screen, haptic intensity and categories, touch button size and opacity, and the language. The per-frame
    /// part allocates nothing: unlocks are checked once a second and tills every two seconds.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public ControllerPanel Remap { get; private set; }
        /// <summary>Apps unlocked (with a toast) this session; the last unlock toast (smoke test).</summary>
        public int UnlocksAnnounced { get; private set; }
        public string LastUnlockToast { get; private set; }
        public int NoticesPosted { get; private set; }

        readonly List<string> newlyUnlocked = new List<string>(8);
        readonly HashSet<PropertyID> tillsFull = new HashSet<PropertyID>();
        float unlockClock, tillClock;
        SlotState tillSlot;

        void InitUx8()
        {
            LocUi.Ensure();
            // Menu buttons tick lightly (Settings › Haptics › UI taps). The audio director set Ui.Clicked to its click.
            Ui.Clicked += Haptics.Tap;
            Remap = new ControllerPanel(menus, this);
            Remap.Closed += () => { if (!Settings.IsOpen) OpenSettings(); };
            Settings.RemapRequested += OpenRemap;
            Hud.Toasted += OnToast;
            ApplyUx8();
        }

        /// <summary>Settings › Camera and controls › Remap buttons: on top of the settings panel, which stays open under
        /// it (so a controller's Back, which also closes settings, lands back in settings: see Remap.Closed).</summary>
        public void OpenRemap() => Remap.Open();

        /// <summary>The round-8 prefs, live: haptics, touch buttons, the controller map, the language.</summary>
        void ApplyUx8()
        {
            var u = Session.Ux;
            Haptics.Level = u.HapticLevel;
            Haptics.Crashes = u.HapticCrashes;
            Haptics.Punches = u.HapticPunches;
            Haptics.UiTaps = u.HapticUi;
            Haptics.Events = u.HapticEvents;
            Controls.SetLayout(u.TouchScale, u.TouchOpacity);
            if (!SameMap(Pad.Map, u.PadMap)) Pad.SetMap(u.PadMap);
            if (LocUi.Apply(u.Language)) LanguageChanged();
        }

        static bool SameMap(int[] a, int[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>The language changed: screens built from code re-label themselves (LocUi); the open phone page and
        /// the pause line are rebuilt.</summary>
        void LanguageChanged()
        {
            if (Phone.IsOpen) Phone.Open(Phone.Current);
            Phone.RefreshTiles(true);
            Hud.Toast(Loc.Code == Loc.Spanish ? "Idioma: Español" : "Language: English", Ui.Teal);
        }

        // MARK: Per frame (from UxLateTick)

        void UxLateTick8(float realDt)
        {
            Remap.Tick(realDt);
            if (State != Mode.Playing) return;
            var p = Session.Progress;
            var slot = Session.Slot;
            unlockClock -= realDt;
            if (unlockClock <= 0)
            {
                unlockClock = 1f;
                if (AppUnlocks.Check(p, slot, newlyUnlocked) > 0)
                {
                    for (int i = 0; i < newlyUnlocked.Count; i++) AnnounceUnlock(newlyUnlocked[i]);
                    Phone.RefreshTiles();
                    Session.Save();
                }
            }
            tillClock -= realDt;
            if (tillClock <= 0)
            {
                tillClock = 2f;
                CheckTills(p, slot);
            }
        }

        void AnnounceUnlock(string app)
        {
            if (Session.Ux.AllApps) return;   // nothing was hidden: no news
            var name = PhoneUI.DisplayName(app);
            var line = $"NEW APP: {name}  ·  check your phone";
            NoticeRules.Post(Session.Slot, NoticeKind.NewApp, line, app, Session.Now);
            NoticesPosted++;
            Hud.Toast(line, Ui.Gold);
            Audio.MenuCue(Cue.Checkpoint);
            Haptics.Success();
            UnlocksAnnounced++;
            LastUnlockToast = Hud.LastToastShown;
        }

        /// <summary>A business's till filled up (once per fill): a notice and a toast.</summary>
        void CheckTills(PlayerProgress p, SlotState slot)
        {
            if (!ReferenceEquals(slot, tillSlot)) { tillSlot = slot; tillsFull.Clear(); }
            for (int i = 0; i < p.Properties.Count; i++)
            {
                var o = p.Properties[i];
                bool full = Properties.TillFor(p, o, Session.Now).IsFull;
                if (!full) { tillsFull.Remove(o.Kind); continue; }
                if (!tillsFull.Add(o.Kind)) continue;
                Hud.Toast($"TILL FULL: {o.Kind.Spec().Name}  ·  collect in BUSINESS", Ui.Good);
            }
        }

        /// <summary>Every toast passes here (English text): the ones worth keeping go to the notification centre.</summary>
        void OnToast(string text)
        {
            if (!NoticeRules.Classify(text, out var kind, out var app)) return;
            if (NoticeRules.Post(Session.Slot, kind, text, app, Session.Now) != null) NoticesPosted++;
        }

        /// <summary>For other systems: put a line in the notification centre (and on screen). `app` is the phone app a tap
        /// opens (`PhoneUI.App` name in capitals, e.g. "NEWS"), or null.</summary>
        public void Notify(NoticeKind kind, string text, string app, bool toast = true)
        {
            if (NoticeRules.Post(Session.Slot, kind, text, app?.ToUpperInvariant(), Session.Now) != null) NoticesPosted++;
            if (toast) Hud.Toast(text, Ui.Teal);
        }

        /// <summary>For the smoke test: check unlocks now.</summary>
        public int ScriptCheckUnlocks()
        {
            unlockClock = 0;
            int before = UnlocksAnnounced;
            if (AppUnlocks.Check(Session.Progress, Session.Slot, newlyUnlocked) > 0)
            {
                for (int i = 0; i < newlyUnlocked.Count; i++) AnnounceUnlock(newlyUnlocked[i]);
                Phone.RefreshTiles();
            }
            return UnlocksAnnounced - before;
        }
    }
}
