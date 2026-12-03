using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Settings: volumes, haptics, camera, graphics (adaptive quality, the performance overlay), units, hand,
    /// weather and accessibility (text size, colour-blind markers, reduced motion, high contrast, subtitles).
    /// Every change is saved at once (own key,
    /// "neon.unity.settings.v1") and applied live through GameSession.SettingsChanged.
    /// Round 8: language (System / English / Español), haptic strength (Off / Light / Full) and categories, touch button
    /// size and opacity, the controller remap screen and the phone's "Show all apps".
    /// </summary>
    public sealed class SettingsPanel
    {
        public readonly Fader Fader;
        public event Action Closed;
        readonly GameSession session;
        NeonSlider master, music, sfx, sensitivity, textSize;
        // Round 8: battery saver and the error log in About.
        NeonSwitch batterySaver;
        UnityEngine.UI.Text errorLog;
        NeonSwitch haptics, invert, radio, clearWeather, colourBlind, reducedMotion, highContrast, subtitles, adaptive, perfOverlay;
        Segmented graphics, fps, units, hand;
        // Round 6: difficulty and street density (kept with the settings, applied live).
        Segmented difficulty;
        NeonSlider trafficDensity, peopleDensity;
        // Round 8: language, all apps, haptic strength and categories, touch buttons, the controller map.
        Segmented language, hapticLevel;
        NeonSwitch allApps, hapticCrashes, hapticPunches, hapticUi, hapticEvents;
        NeonSlider touchScale, touchOpacity;
        // Round 9: Settings › Game Center (Online/GameCenterService.cs).
        UnityEngine.UI.Text gcStatus;
        /// <summary>The Game Center row's line as shown (the smoke test reads it).</summary>
        public string GameCenterStatus => gcStatus != null ? gcStatus.text : "";
        // Round 10: Settings › Purchases.
        UnityEngine.UI.Text storeStatus, storeBought;
        /// <summary>The Purchases row's status line as shown (the smoke test reads it).</summary>
        public string StoreStatus => storeStatus != null ? storeStatus.text : "";
        /// <summary>REMAP CONTROLLER BUTTONS was tapped (Bootstrap opens the remap screen).</summary>
        public event Action RemapRequested;

        public SettingsPanel(RectTransform parent, GameSession session)
        {
            this.session = session;
            var root = Ui.Rect("Settings", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -40));
            Ui.Dimmer(root, 0.6f);
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Teal);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980, 680));
            var title = Ui.Label(panel.rectTransform, "SETTINGS", 46, Ui.Teal);
            Ui.Place(title.rectTransform, new Vector2(0, 1), new Vector2(40, -22), new Vector2(500, 60));
            var done = Ui.Button(panel.rectTransform, "DONE", Ui.Teal, Close, 28);
            Ui.Place(done.Rt, new Vector2(1, 1), new Vector2(-30, -20), new Vector2(180, 66));
            var body = Ui.Rect("Body", panel.rectTransform);
            Ui.Stretch(body, 40, 40, 100, 24);
            var list = Ui.Scroll(body, 16, 4);
            var s = session.Settings;

            Ui.Heading(list, "Sound", Ui.Magenta, 32);
            master = Ui.Slider(list, "Master volume", s.MasterVolume, v => session.ChangeSettings(x => x.MasterVolume = v));
            music = Ui.Slider(list, "Radio volume", s.MusicVolume, v => session.ChangeSettings(x => x.MusicVolume = v));
            sfx = Ui.Slider(list, "Effects volume", s.SfxVolume, v => session.ChangeSettings(x => x.SfxVolume = v));
            radio = Ui.Switch(list, "Radio in cars", s.RadioOn, v => session.ChangeSettings(x => x.RadioOn = v));

            // Round 8 (phase 29): the language. "System" follows the phone's own language.
            Ui.Heading(list, "Language", Ui.Magenta, 32);
            language = Ui.Choice(list, "Language / Idioma", new[] { "System", "English", "Español" }, LanguageIndex(session.Ux.Language),
                                 i => session.ChangeUx(x => x.Language = i == 1 ? "en" : i == 2 ? "es" : "system"));
            Ui.Body(list, "Menus, the HUD, settings and the phone are translated. Job briefs, texts from contacts and help articles stay in English for now.", 22);

            // Round 8 (phase 28): haptic strength and what buzzes.
            Ui.Heading(list, "Haptics", Ui.Magenta, 32);
            hapticLevel = Ui.Choice(list, "Haptics (vibration)", new[] { "Off", "Light", "Full" }, HapticIndex(), SetHaptics);
            haptics = Ui.Switch(list, "Haptics on", s.Haptics, v => session.ChangeSettings(x => x.Haptics = v));
            haptics.Rt.gameObject.SetActive(false);   // kept for older scripts; the Off / Light / Full choice replaces it
            hapticCrashes = Ui.Switch(list, "Crashes", session.Ux.HapticCrashes, v => session.ChangeUx(x => x.HapticCrashes = v));
            hapticPunches = Ui.Switch(list, "Punches", session.Ux.HapticPunches, v => session.ChangeUx(x => x.HapticPunches = v));
            hapticUi = Ui.Switch(list, "Menu taps", session.Ux.HapticUi, v => session.ChangeUx(x => x.HapticUi = v));
            hapticEvents = Ui.Switch(list, "Events (jobs, rewards, busted)", session.Ux.HapticEvents, v => session.ChangeUx(x => x.HapticEvents = v));
            Ui.Body(list, "Light keeps every buzz soft. Menu taps are always a light tick.", 22);

            Ui.Heading(list, "Difficulty", Ui.Magenta, 32);
            var u = session.Ux;
            difficulty = Ui.Choice(list, "Difficulty", DifficultyRules.Labels, (int)u.Difficulty, i => session.ChangeUx(x => x.Difficulty = (Difficulty)i));
            Ui.Body(list, "Easy: lighter traffic, heat builds slower and fades faster, longer job clocks, less damage. Hard: the opposite. Races and the weekly challenge keep their own clocks.", 22);
            trafficDensity = Ui.Slider(list, "Traffic", u.TrafficDensity, v => session.ChangeUx(x => x.TrafficDensity = Mathf.Round(v * 20f) / 20f), DifficultyRules.MinTrafficDensity, DifficultyRules.MaxTrafficDensity);
            peopleDensity = Ui.Slider(list, "Pedestrians", u.PeopleDensity, v => session.ChangeUx(x => x.PeopleDensity = Mathf.Round(v * 20f) / 20f), DifficultyRules.MinPeopleDensity, DifficultyRules.MaxPeopleDensity);

            Ui.Heading(list, "Camera and controls", Ui.Magenta, 32);
            sensitivity = Ui.Slider(list, "Camera sensitivity", s.CameraSensitivity, v => session.ChangeSettings(x => x.CameraSensitivity = v), 0.3f, 2f);
            invert = Ui.Switch(list, "Invert look (up/down)", s.InvertLook, v => session.ChangeSettings(x => x.InvertLook = v));
            hand = Ui.Choice(list, "Stick on the", new[] { "Left (default)", "Right" }, s.LeftHanded ? 1 : 0, i => session.ChangeSettings(x => x.LeftHanded = i == 1));
            // Round 8 (phase 27): touch button size and opacity; the controller map.
            touchScale = Ui.Slider(list, "Touch button size", u.TouchScale, v => session.ChangeUx(x => x.TouchScale = Mathf.Round(v * 20f) / 20f), UxPrefs.MinTouchScale, UxPrefs.MaxTouchScale);
            touchOpacity = Ui.Slider(list, "Touch button opacity", u.TouchOpacity, v => session.ChangeUx(x => x.TouchOpacity = Mathf.Round(v * 20f) / 20f), UxPrefs.MinTouchOpacity, UxPrefs.MaxTouchOpacity);
            Ui.Button(list, "REMAP CONTROLLER BUTTONS", Ui.Teal, () => RemapRequested?.Invoke(), 26, 70);
            CombatSettings.Build(list);   // Round 9: Settings › Aiming (UI/CombatPanels.cs)
            DrivingSettings.Build(list);   // Round 10: Settings › Driving (Driving/DrivingSettings.cs)
            PeopleSettings11.Build(list);   // Round 11: Settings › People (People10/PeopleSettings11.cs)

            // Round 8 (phase 25): the phone's apps arrive as you play; this shows them all at once.
            Ui.Heading(list, "Phone", Ui.Magenta, 32);
            allApps = Ui.Switch(list, "Show all apps", u.AllApps, v => session.ChangeUx(x => x.AllApps = v));
            Ui.Body(list, "Off: new apps appear on your phone as you play (your first job, your first business...). On: every app from the start.", 22);

            Ui.Heading(list, "Graphics", Ui.Magenta, 32);
            graphics = Ui.Choice(list, "Graphics", new[] { "Performance", "Quality" }, (int)s.Graphics, i => session.ChangeSettings(x => x.Graphics = (GraphicsQuality)i));
            Ui.Body(list, "Performance draws at 75% resolution with shorter shadows: cooler phone, longer battery. Quality is full resolution.", 22);
            fps = Ui.Choice(list, "Frame rate", new[] { "30 fps (battery)", "60 fps (smooth)" }, s.FrameRate <= 30 ? 0 : 1, i => session.ChangeSettings(x => x.FrameRate = i == 0 ? 30 : 60));
            units = Ui.Choice(list, "Speed in", new[] { "km/h", "mph" }, s.UseMph ? 1 : 0, i => session.ChangeSettings(x => x.UseMph = i == 1));
            adaptive = Ui.Switch(list, "Adaptive quality", s.AdaptiveQuality, v => session.ChangeSettings(x => x.AdaptiveQuality = v));
            Ui.Body(list, "Steps resolution, shadow distance and how far away people are drawn down (and back up) to hold the frame rate.", 22);
            perfOverlay = Ui.Switch(list, "Performance overlay", s.PerfOverlay, v => session.ChangeSettings(x => x.PerfOverlay = v));
            // Round 8: battery saver (Render/PowerMode.cs keeps it; the phone also cools itself down automatically).
            batterySaver = Ui.Switch(list, "Battery saver", PowerMode.BatterySaver, PowerMode.SetBatterySaver);
            Ui.Body(list, "30 fps, a slightly softer picture and fewer people in the distance. When the phone gets hot the game does some of this on its own until it cools down.", 22);

            Ui.Heading(list, "Weather", Ui.Magenta, 32);
            clearWeather = Ui.Switch(list, "Clear weather only", s.ClearWeatherOnly, v => session.ChangeSettings(x => x.ClearWeatherOnly = v));
            Ui.Body(list, "Otherwise it rains now and then: wet roads are slippery and brakes take longer.", 22);

            Ui.Heading(list, "Accessibility", Ui.Magenta, 32);
            textSize = Ui.Slider(list, "Text size", s.TextScale, v => session.ChangeSettings(x => x.TextScale = Mathf.Round(v * 20f) / 20f), GameSettings.MinTextScale, GameSettings.MaxTextScale);
            colourBlind = Ui.Switch(list, "Colour-blind-safe markers", s.ColourBlindMarkers, v => session.ChangeSettings(x => x.ColourBlindMarkers = v));
            reducedMotion = Ui.Switch(list, "Reduced motion", s.ReducedMotion, v => session.ChangeSettings(x => x.ReducedMotion = v));
            Ui.Body(list, "No camera shake or speed zoom, screens fade instead of sliding, and job cameras cut instead of flying.", 22);
            highContrast = Ui.Switch(list, "High-contrast HUD", s.HighContrastHud, v => session.ChangeSettings(x => x.HighContrastHud = v));
            subtitles = Ui.Switch(list, "Subtitles for sounds and radio", s.Subtitles, v => session.ChangeSettings(x => x.Subtitles = v));
            Ui.Body(list, "Game controllers work too: drive, walk and use every menu with one connected.", 22);

            // Round 9 (phase 29): Game Center, optional (Apple's service: leaderboards and achievements only).
            Ui.Heading(list, "Game Center", Ui.Magenta, 32);
            gcStatus = Ui.Body(list, GameCenterService.StatusLine(), 22);
            Ui.Button(list, "OPEN GAME CENTER", Ui.Teal, () => { GameCenterService.Open(); RefreshGameCenter(); }, 26, 70);
            GameCenterService.Changed += RefreshGameCenter;

            // Round 10 (phase 28): Purchases (Store/StoreService.cs): optional cash top-ups, explained.
            Ui.Heading(list, "Purchases", Ui.Magenta, 32);
            storeStatus = Ui.Body(list, StoreService.StatusLine(), 22);
            storeBought = Ui.Body(list, "", 22);
            Ui.Body(list, "Purchases are optional. Every repair, part, paint job and race can be paid with cash earned in the game: no timers, no random rewards, nothing that can only be bought.", 22);
            Ui.Body(list, "Cash top-ups are used up once added, so there is nothing to restore: bought cash lives in your save on this iPhone. Starting a new game or deleting the app removes it with the rest of the save.", 22);
            Ui.Body(list, "Apple shows every price and asks you to confirm. Parents: Ask to Buy and Screen Time can approve or switch off purchases on this iPhone.", 22);
            StoreService.Changed += RefreshStore;

            Ui.Heading(list, "About", Ui.Magenta, 32);
            Ui.Body(list, "Neon Getaway is played offline. No ads, no tracking, no data collected by us. If you sign in to Game Center, your scores and achievements go to Apple's Game Center; nothing else leaves your phone. Your progress is saved on this device.", 22);
            // Round 8: the in-app error log (Core/CrashGuard.cs), refreshed each time Settings opens.
            errorLog = Ui.Body(list, CrashGuard.AboutText(), 20);
            Ui.Button(list, "CLEAR ERROR LOG", Ui.Teal, () => { CrashGuard.Clear(); errorLog.text = CrashGuard.AboutText(); }, 24, 60);
        }

        public void Open()
        {
            var s = session.Settings;
            master.Set(s.MasterVolume); music.Set(s.MusicVolume); sfx.Set(s.SfxVolume); sensitivity.Set(s.CameraSensitivity);
            haptics.Set(s.Haptics); invert.Set(s.InvertLook); radio.Set(s.RadioOn);
            graphics.Set((int)s.Graphics); fps.Set(s.FrameRate <= 30 ? 0 : 1); units.Set(s.UseMph ? 1 : 0); hand.Set(s.LeftHanded ? 1 : 0);
            textSize.Set(s.TextScale); clearWeather.Set(s.ClearWeatherOnly); colourBlind.Set(s.ColourBlindMarkers); reducedMotion.Set(s.ReducedMotion);
            highContrast.Set(s.HighContrastHud); subtitles.Set(s.Subtitles); adaptive.Set(s.AdaptiveQuality); perfOverlay.Set(s.PerfOverlay);
            var u = session.Ux;
            difficulty.Set((int)u.Difficulty); trafficDensity.Set(u.TrafficDensity); peopleDensity.Set(u.PeopleDensity);
            language.Set(LanguageIndex(u.Language)); hapticLevel.Set(HapticIndex()); allApps.Set(u.AllApps);
            hapticCrashes.Set(u.HapticCrashes); hapticPunches.Set(u.HapticPunches); hapticUi.Set(u.HapticUi); hapticEvents.Set(u.HapticEvents);
            touchScale.Set(u.TouchScale); touchOpacity.Set(u.TouchOpacity);
            batterySaver.Set(PowerMode.BatterySaver); errorLog.text = CrashGuard.AboutText();   // Round 8
            CombatSettings.Refresh();   // Round 9
            DrivingSettings.Refresh();   // Round 10
            PeopleSettings11.Refresh();   // Round 11
            RefreshGameCenter();   // Round 9
            RefreshStore();   // Round 10
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
        }

        public void Close()
        {
            if (!Fader.Shown) return;
            Fader.Show(false);
            Closed?.Invoke();
        }

        public bool IsOpen => Fader.Shown;
        public void Tick(float dt) => Fader.Tick(dt);

        /// <summary>For the smoke test: flip a switch and a choice the way a tap would.</summary>
        public void ScriptToggleHaptics() { haptics.Toggle(); hapticLevel.Set(HapticIndex()); }
        public void ScriptChooseUnits(int i) => units.Click(i);
        public void ScriptToggleClearWeather() => clearWeather.Toggle();
        public void ScriptToggleReducedMotion() => reducedMotion.Toggle();
        public void ScriptToggleSubtitles() => subtitles.Toggle();
        public void ScriptToggleHighContrast() => highContrast.Toggle();
        public void ScriptToggleColourBlind() => colourBlind.Toggle();
        public void ScriptChooseDifficulty(int i) => difficulty.Click(i);
        // Round 8.
        public void ScriptChooseLanguage(int i) => language.Click(i);
        public void ScriptChooseHaptics(int i) => hapticLevel.Click(i);
        public void ScriptToggleAllApps() => allApps.Toggle();

        void RefreshGameCenter() { if (gcStatus != null) gcStatus.text = GameCenterService.StatusLine(); }

        void RefreshStore()
        {
            if (storeStatus != null) storeStatus.text = StoreService.StatusLine();
            if (storeBought == null) return;
            var l = StoreLedger.Of(session.Progress);
            storeBought.text = l.Purchases > 0 ? Loc.F("Bought so far: {0} in {1} top-ups.", Ui.Credits((int)Math.Min(int.MaxValue, l.CreditsBought)), l.Purchases) : "";
            storeBought.gameObject.SetActive(l.Purchases > 0);
        }

        static int LanguageIndex(string pref) => pref == "en" ? 1 : pref == "es" ? 2 : 0;
        int HapticIndex() => session.Settings.Haptics ? (session.Ux.HapticLevel <= 1 ? 1 : 2) : 0;

        /// <summary>Off is the Haptics setting itself; Light and Full also pick the strength.</summary>
        void SetHaptics(int i)
        {
            if (i == 0) { session.ChangeSettings(x => x.Haptics = false); haptics.Set(false); return; }
            session.ChangeUx(x => x.HapticLevel = i);
            if (!session.Settings.Haptics) session.ChangeSettings(x => x.Haptics = true);
            haptics.Set(true);
        }
    }
}
