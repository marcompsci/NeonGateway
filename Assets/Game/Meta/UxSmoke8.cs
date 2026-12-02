#if UNITY_EDITOR
using System;
using System.Threading;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// The round-8 UX part of the Editor smoke test (FeatureSmoke.Run calls it): an app unlocks with a toast, a notice, a
    /// tile and an intro card (and "Show all apps" shows a locked one); the notification centre collects a toast and a
    /// posted event, badges them, opens the app a tapped notice is about and clears; a controller remap swaps, is saved
    /// and resets, and touch buttons resize and fade; haptic intensity (light / full / off) and a category switch apply,
    /// and menu taps are a light tick; switching to Spanish changes HUD, menu, settings, phone and help strings and back.
    /// One "[NG Smoke] ... ok" line each; any failure throws.
    /// </summary>
    public static class UxSmoke8
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("round 8 ux: " + what); }

        static bool HasText(Transform root, string s)
        {
            foreach (var t in root.GetComponentsInChildren<Text>(true)) if (t.text == s) return true;
            return false;
        }

        public static void Run(Bootstrap game, float dt)
        {
            var p = game.Session.Progress;
            p.Profile ??= new PlayerProfile { Name = "Smoke Test" };
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            Unlocks(game, dt);
            Notices(game, dt);
            Remap(game, dt);
            HapticLevels(game, dt);
            Spanish(game, dt);
            game.Phone.Close();
            game.Settings.Close();
            Ticks(game, 10, dt);
        }

        // 25. A locked app unlocks: toast, notice, tile, intro card once. Show all apps shows a locked tile.
        static void Unlocks(Bootstrap game, float dt)
        {
            var slot = game.Session.Slot;
            bool allBefore = game.Session.Ux.AllApps;
            game.Session.ChangeUx(u => u.AllApps = false);
            var rule = AppUnlocks.RuleFor("TROPHIES");
            bool open = false;
            AppUnlocks.Register("TROPHIES", (a, b) => open);
            PhoneUI.IntroCardsOverride = true;   // batch mode skips intro cards; this check wants one
            try
            {
                game.ScriptCheckUnlocks();
                slot.Unlocked.Remove("TROPHIES");
                slot.IntroSeen.Remove("TROPHIES");
                NoticeRules.MarkRead(slot, "TROPHIES");
                game.Phone.RefreshTiles(true);
                game.OpenPhone();
                Ticks(game, 3, dt);
                Need(!game.Phone.TileShown(PhoneUI.App.Trophies), "a locked app's tile is on the home screen");
                Need(game.Phone.TileShown(PhoneUI.App.Map) && game.Phone.TileShown(PhoneUI.App.Home), "the everyday tiles are missing");
                open = true;
                int n = game.ScriptCheckUnlocks();
                Ticks(game, 3, dt);
                Need(n == 1, $"expected one unlock, got {n}");
                Need(game.LastUnlockToast != null && game.LastUnlockToast.Contains(Loc.T("TROPHIES")), $"no NEW APP toast ({game.LastUnlockToast})");
                Need(game.Phone.TileShown(PhoneUI.App.Trophies), "the unlocked tile didn't appear");
                Need(NoticeRules.UnreadFor(slot, "TROPHIES") == 1, "no notice for the new app");
                game.Phone.Open(PhoneUI.App.Trophies);
                Ticks(game, 2, dt);
                Need(game.Phone.IntroShown == "TROPHIES", "no intro card on the first visit");
                Need(NoticeRules.UnreadFor(slot, "TROPHIES") == 0, "opening the app didn't read its notice");
                game.Phone.ScriptDismissIntro();
                game.Phone.Open(PhoneUI.App.Home);
                game.Phone.Open(PhoneUI.App.Trophies);
                Need(game.Phone.IntroShown == null, "the intro card came back");
                // Show all apps.
                bool hadFlips = slot.Unlocked.Remove("FLIPS");
                game.Phone.Open(PhoneUI.App.Home);
                game.Phone.RefreshTiles(true);
                Need(!game.Phone.TileShown(PhoneUI.App.Flips), "a locked Flips tile shows");
                game.Session.ChangeUx(u => u.AllApps = true);
                game.Phone.RefreshTiles(true);
                Need(game.Phone.TileShown(PhoneUI.App.Flips), "Show all apps didn't show it");
                if (hadFlips) slot.Unlocked.Add("FLIPS");
                Debug.Log($"[NG Smoke] app unlocks ok: \"{game.LastUnlockToast}\", tile + notice + intro card, {game.Phone.TilesShown} tiles with all apps on");
            }
            finally
            {
                AppUnlocks.Register("TROPHIES", rule);
                PhoneUI.IntroCardsOverride = null;
                game.Session.ChangeUx(u => u.AllApps = allBefore);
                game.Phone.RefreshTiles(true);
                game.Phone.Close();
                Ticks(game, 3, dt);
            }
        }

        // 26. Toasts worth keeping land in the notification centre; badges; a tap opens the app; clear all.
        static void Notices(Bootstrap game, float dt)
        {
            var slot = game.Session.Slot;
            NoticeRules.ClearAll(slot);
            game.Hud.Toast("TROPHY: Smoke test  ·  claim +10 on your phone", Ui.Gold);
            game.Hud.Toast("Spotted!", Ui.Danger);
            Need(slot.Notices.Count == 1 && slot.Notices[0].App == "TROPHIES" && slot.Notices[0].Kind == NoticeKind.Trophy, $"the trophy toast wasn't collected ({slot.Notices.Count})");
            game.Notify(NoticeKind.Event, "SMOKE EVENT: the night market is open", "NEWS");
            Need(slot.Notices.Count == 2, "a posted event wasn't collected");
            Ticks(game, 3, dt);
            Need(game.Hud.UnreadShown >= 2, $"no badge on the phone button ({game.Hud.UnreadShown})");
            game.OpenPhone();
            Ticks(game, 3, dt);
            // (A business till filling during these ticks may add its own notice: hence "at least".)
            Need(game.Phone.BellShown >= 2, $"the bell shows {game.Phone.BellShown}");
            game.Phone.ScriptOpenNotices();
            Need(game.Phone.NoticesOpen && game.Phone.NoticesShown >= 2, $"the centre lists {game.Phone.NoticesShown}");
            Need(NoticeRules.Unread(slot) == 0, "looking at the list didn't read it");
            Need(game.Phone.ScriptTapNoticeFor("TROPHIES"), "no trophy row to tap");
            Ticks(game, 2, dt);
            Need(!game.Phone.NoticesOpen && game.Phone.Current == PhoneUI.App.Trophies, $"the tapped notice opened {game.Phone.Current}");
            game.Phone.ScriptDismissIntro();
            game.Phone.ScriptOpenNotices();
            game.Phone.ScriptClearNotices();
            Need(slot.Notices.Count == 0 && game.Phone.NoticesShown == 0, "clear all left notices");
            Ticks(game, 3, dt);
            // Round 10: new texts (racers, crews, loot) can land in these ticks; the badge catches up on its next refresh.
            for (int i = 0; i < 60 && game.Phone.BellShown != NoticeRules.Unread(slot); i++) game.Tick(dt);
            Need(game.Phone.BellShown == NoticeRules.Unread(slot), $"the bell badge didn't follow the cleared list (bell {game.Phone.BellShown}, unread {NoticeRules.Unread(slot)})");
            game.Phone.Close();
            Ticks(game, 3, dt);
            Debug.Log("[NG Smoke] notification centre ok: toast + event collected, badges, tap opened Trophies, cleared");
        }

        // 27. Remap swaps, is saved, resets; touch buttons resize and fade.
        static void Remap(Bootstrap game, float dt)
        {
            game.OpenSettings();
            game.OpenRemap();
            Ticks(game, 3, dt);
            Need(game.Remap.IsOpen && game.Settings.IsOpen, "the remap screen didn't open over settings");
            var r = game.Remap.Assign(PadAction.FootPunch, PadButton.North);
            Need(r == PadMapRules.AssignResult.Swapped, $"punch on Y/Triangle: {r}");
            Need(PadMapRules.Get(game.Pad.Map, PadAction.FootPunch) == PadButton.North && PadMapRules.Get(game.Pad.Map, PadAction.FootRadio) == PadButton.West, "the pad didn't take the new map");
            Need(PadMapRules.Clashes(game.Pad.Map) == 0, "the swap left a clash");
            var saved = UxPrefs.FromSettings(SaveBridge.Read(SaveCodec.UnitySettingsKey));
            Need(PadMapRules.Get(saved.PadMap, PadAction.FootPunch) == PadButton.North, "the map wasn't saved");
            Need(game.Remap.Assign(PadAction.Pause, PadButton.South) == PadMapRules.AssignResult.NotAllowed, "Pause was allowed on the menu select button");
            game.Remap.ResetAll();
            Need(PadMapRules.IsDefault(game.Pad.Map) && PadMapRules.IsDefault(game.Session.Ux.PadMap), "reset didn't restore the defaults");
            game.Remap.Close();
            Ticks(game, 3, dt);
            Need(game.Settings.IsOpen, "closing the remap screen didn't go back to settings");
            game.Session.ChangeUx(u => { u.TouchScale = 1.2f; u.TouchOpacity = 0.6f; });
            Need(Mathf.Approximately(game.Controls.ButtonScale, 1.2f) && Mathf.Approximately(game.Controls.ButtonOpacity, 0.6f), "touch buttons didn't resize / fade");
            game.Session.ChangeUx(u => { u.TouchScale = 1f; u.TouchOpacity = 1f; });
            game.Settings.Close();
            Ticks(game, 3, dt);
            Debug.Log("[NG Smoke] controller remap ok: punch swapped onto Y with the radio, saved, clash refused, reset; touch buttons 1.2x at 60%");
        }

        // 28. Light / full / off, a category switch, UI taps light.
        static void HapticLevels(Bootstrap game, float dt)
        {
            bool wasOn = game.Session.Settings.Haptics;
            int wasLevel = game.Session.Ux.HapticLevel;
            game.OpenSettings();
            try
            {
                game.Settings.ScriptChooseHaptics(1);
                Need(Haptics.Enabled && Haptics.Level == 1, "Light didn't apply");
                Thread.Sleep(120);
                Haptics.Impact(1f);
                Need(Haptics.LastStyle == 0 && Haptics.LastIntensity <= 0.5f, $"a light crash played style {Haptics.LastStyle} at {Haptics.LastIntensity}");
                game.Settings.ScriptChooseHaptics(2);
                Need(Haptics.Level == 2, "Full didn't apply");
                Thread.Sleep(120);
                Haptics.Impact(1f);
                Need(Haptics.LastStyle == 2 && Haptics.LastIntensity > 0.9f, $"a full crash played style {Haptics.LastStyle}");
                game.Session.ChangeUx(u => u.HapticCrashes = false);
                int before = Haptics.Count;
                Thread.Sleep(120);
                Haptics.Impact(1f);
                Need(Haptics.Count == before, "crashes buzzed with the category off");
                Thread.Sleep(120);
                Haptics.Punch();
                Need(Haptics.Count == before + 1 && Haptics.LastCategory == HapticCategory.Punches, "punches stopped too");
                Thread.Sleep(120);
                Ui.Clicked?.Invoke();
                Need(Haptics.LastCategory == HapticCategory.Ui && Haptics.LastStyle == 0 && Haptics.LastIntensity < 0.5f, "a menu tap wasn't a light tick");
                game.Settings.ScriptChooseHaptics(0);
                Need(!Haptics.Enabled && !game.Session.Settings.Haptics, "Off didn't turn haptics off");
                before = Haptics.Count;
                Haptics.Success();
                Need(Haptics.Count == before, "haptics played while off");
                Debug.Log("[NG Smoke] haptics ok: light (soft impact), full (heavy), crashes off while punches stay, menu taps light, off");
            }
            finally
            {
                game.Session.ChangeUx(u => { u.HapticCrashes = true; u.HapticLevel = wasLevel; });
                game.Session.ChangeSettings(x => x.Haptics = wasOn);
                game.Settings.Close();
                Ticks(game, 3, dt);
            }
        }

        // 29. Spanish: HUD, pause, settings, phone, help titles and a toast; then back to English.
        static void Spanish(Bootstrap game, float dt)
        {
            string before = game.Session.Ux.Language;
            try
            {
                game.OpenSettings();
                game.Settings.ScriptChooseLanguage(2);
                Ticks(game, 2, dt);
                Need(Loc.Code == Loc.Spanish && Loc.Count(Loc.Spanish) > 300, $"Spanish didn't load ({Loc.Code}, {Loc.Count(Loc.Spanish)} strings)");
                Need(LocUi.LastRelabelled > 20, $"only {LocUi.LastRelabelled} labels changed");
                Need(HasText(game.Settings.Fader.Rt, "AJUSTES") && HasText(game.Settings.Fader.Rt, "Volumen general"), "the settings panel is still English");
                Need(HasText(game.Pause.Fader.Rt, "REANUDAR") && HasText(game.Pause.Fader.Rt, "PAUSA"), "the pause menu is still English");
                Need(game.Hud.ScriptClockSuffix(true) == "a. m." && game.Hud.ScriptLoseHeatLine().StartsWith("Primero"), "the HUD strings are still English");
                game.Hud.Toast("Spotted!", Ui.Danger);
                Need(game.Hud.LastToastShown == "¡Te vieron!", $"toast shown as \"{game.Hud.LastToastShown}\"");
                game.Hud.Toast("TEXT from Juno  ·  phone > MESSAGES", Ui.Good);
                Need(game.Hud.LastToastShown == "MENSAJE de Juno  ·  teléfono > MENSAJES", $"templated toast shown as \"{game.Hud.LastToastShown}\"");
                game.Settings.Close();
                game.OpenPhone();
                Ticks(game, 2, dt);
                Need(HasText(game.Phone.Fader.Rt, "MAPA") && HasText(game.Phone.Fader.Rt, "TELÉFONO"), "the phone home screen is still English");
                game.Phone.Open(PhoneUI.App.Help);
                Ticks(game, 2, dt);
                Need(HasText(game.Phone.Fader.Rt, "Táctil: manejar") && HasText(game.Phone.Fader.Rt, "AYUDA"), "help titles are still English");
                game.Phone.Close();
                Ticks(game, 2, dt);
                game.OpenSettings();
                game.Settings.ScriptChooseLanguage(1);
                Ticks(game, 2, dt);
                Need(Loc.Code == Loc.English && HasText(game.Pause.Fader.Rt, "RESUME") && HasText(game.Settings.Fader.Rt, "Master volume"), "English didn't come back");
                Need(game.Hud.ScriptClockSuffix(true) == "AM", "the HUD stayed Spanish");
                game.Hud.Toast("Spotted!", Ui.Danger);
                Need(game.Hud.LastToastShown == "Spotted!", "toasts stayed Spanish");
                Debug.Log($"[NG Smoke] spanish ok: {Loc.Count(Loc.Spanish)} strings, HUD + pause + settings + phone + help titles + toasts switched and back");
            }
            finally
            {
                game.Session.ChangeUx(u => u.Language = before);
                game.Settings.Close();
                Ticks(game, 3, dt);
            }
        }
    }
}
#endif
