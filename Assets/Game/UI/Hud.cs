using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Heads-up display: rotating minimap (top left) with the clock and health under it; credits that count up
    /// or down when they change; heat stars that flash when they rise and blink red/blue while patrols chase;
    /// pause, phone and radio buttons (top right); the job panel (objective, timer) at the top; toasts; the
    /// speedometer (km/h or mph); and the tutorial prompt. Show() runs every frame and doesn't allocate unless a
    /// number on screen changed.
    /// </summary>
    public sealed class Hud
    {
        readonly Text clock, speed, toast, credits, creditDelta, objective, timer, tutorial, tutorialStep, radioLabel, nowPlaying, caption, perf, padPrompt;
        // Round 5.
        readonly Text activity, hostLine, heatStatus;
        float hostTime;
        string shownActivity, shownHeat;
        readonly Image[] stars = new Image[5];
        readonly List<Image> plates = new List<Image>();
        float captionTime;
        readonly Image health, jobPanel;
        readonly RectTransform wantedRt, creditDeltaRt, tutorialRt, nowPlayingRt;
        public readonly MapView Minimap;
        public event Action PauseTapped, PhoneTapped, RadioTapped, SkipTutorial;
        readonly Text viewLabel;
        public readonly RectTransform Root;
        float toastTime, shownCredits, deltaTime, starFlash, nowPlayingTime;
        int lastCredits = int.MinValue, lastStars, lastMinute = -1, lastSpeed = int.MinValue, lastTimer = int.MinValue;
        bool lastMph;
        int lastTutorial = -1;
        string lastObjective;

        public Hud(RectTransform root, District district)
        {
            var safe = root.Find("Safe") as RectTransform;
            if (safe == null) safe = root;
            Root = Ui.Rect("HUD", safe);
            Ui.Stretch(Root);

            // Top left: minimap, clock and health.
            Minimap = new MapView(Root, district, 210, true, 1100f);
            Ui.Place(Minimap.Rt, new Vector2(0, 1), new Vector2(26, -22), new Vector2(210, 210));
            clock = Label(Root, "Clock", new Vector2(0, 1), new Vector2(34, -238), 28, TextAnchor.UpperLeft, 200);
            var bar = Ui.Panel(Root, "HealthBack", new Color(0, 0, 0, 0.5f), null, false);
            Ui.Place(bar.rectTransform, new Vector2(0, 1), new Vector2(36, -284), new Vector2(190, 16));
            var fill = Ui.Rect("Health", bar.rectTransform);
            Ui.Stretch(fill, 3, 3, 3, 3);
            health = fill.gameObject.AddComponent<Image>();
            health.sprite = Ui.Rounded; health.type = Image.Type.Filled; health.fillMethod = Image.FillMethod.Horizontal;
            health.color = Ui.Good; health.raycastTarget = false;

            // Top right: buttons, then credits and stars.
            RoundButton("Pause", new Vector2(-24, -20), "II", Ui.Cream, () => PauseTapped?.Invoke());
            var phone = RoundButton("Phone", new Vector2(-122, -20), "", Ui.Teal, () => PhoneTapped?.Invoke());
            var icon = Ui.Rect("Icon", phone);
            icon.sizeDelta = new Vector2(30, 46);
            var ii = icon.gameObject.AddComponent<Image>();
            ii.sprite = Ui.Ring; ii.type = Image.Type.Sliced; ii.color = Ui.Teal; ii.raycastTarget = false;
            // Round 6: unread texts on the phone button.
            var badgeRt = Ui.Rect("Unread", phone);
            Ui.Place(badgeRt, new Vector2(1, 1), new Vector2(6, 6), new Vector2(36, 36));
            unreadBadge = badgeRt.gameObject.AddComponent<Image>();
            unreadBadge.sprite = Ui.Circle; unreadBadge.color = Ui.Danger; unreadBadge.raycastTarget = false;
            unreadText = Ui.Label(badgeRt, "", 20, Color.white, TextAnchor.MiddleCenter);
            Ui.Stretch(unreadText.rectTransform);
            badgeRt.gameObject.SetActive(false);
            var radio = RoundButton("Radio", new Vector2(-220, -20), "FM", Ui.Magenta, () => RadioTapped?.Invoke());
            radioLabel = radio.GetComponentInChildren<Text>();
            // Camera view: chase -> cockpit -> bonnet while driving.
            var view = RoundButton("View", new Vector2(-318, -20), "CAM", Ui.Cream, () =>
            {
                ChaseCamera.CycleView();
                viewLabel.text = ChaseCamera.ViewLabel.Substring(0, 3);
                Toast(ChaseCamera.ViewLabel + " VIEW");
            });
            viewLabel = view.GetComponentInChildren<Text>();
            credits = Label(Root, "Credits", new Vector2(1, 1), new Vector2(-28, -118), 42, TextAnchor.UpperRight, 420);
            credits.color = Ui.Gold;
            creditDelta = Label(Root, "CreditDelta", new Vector2(1, 1), new Vector2(-28, -166), 30, TextAnchor.UpperRight, 420);
            creditDeltaRt = creditDelta.rectTransform;
            // Heat: five drawn stars (the font's star glyphs aren't on every device).
            wantedRt = Ui.Rect("Wanted", Root);
            Ui.Place(wantedRt, new Vector2(1, 1), new Vector2(-28, -168), new Vector2(5 * 40, 40));
            for (int i = 0; i < 5; i++)
            {
                var img = Icons.Add(wantedRt, Icons.Kind.StarOutline, Ui.Gold, 38);
                Ui.Place(img.rectTransform, new Vector2(0, 0.5f), new Vector2(i * 40, 0), new Vector2(38, 38));
                img.rectTransform.pivot = new Vector2(0, 0.5f);
                stars[i] = img;
            }
            wantedRt.gameObject.SetActive(false);

            // Top centre: the job.
            jobPanel = Ui.Panel(Root, "Job", Ui.Ink, Ui.Gold, false);
            Ui.Place(jobPanel.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(660, 96));
            objective = Ui.Label(jobPanel.rectTransform, "", 28, Ui.Cream, TextAnchor.MiddleLeft);
            Ui.Stretch(objective.rectTransform, 24, 170, 6, 6);
            timer = Ui.Label(jobPanel.rectTransform, "", 44, Ui.Gold, TextAnchor.MiddleRight);
            Ui.Stretch(timer.rectTransform, 480, 22, 4, 4);
            jobPanel.gameObject.SetActive(false);

            toast = Label(Root, "Toast", new Vector2(0.5f, 1), new Vector2(0, -128), 34, TextAnchor.UpperCenter, 1000);
            toast.color = Ui.Teal;
            nowPlaying = Label(Root, "NowPlaying", new Vector2(0.5f, 1), new Vector2(0, -186), 24, TextAnchor.UpperCenter, 900);
            nowPlaying.color = Ui.Magenta;
            nowPlayingRt = nowPlaying.rectTransform;
            speed = Label(Root, "Speed", new Vector2(1, 0), new Vector2(-330, 30), 48, TextAnchor.LowerRight, 400);
            // Captions for important sounds (Settings › Subtitles), above the tutorial prompt.
            caption = Label(Root, "Caption", new Vector2(0.5f, 0), new Vector2(0, 170), 26, TextAnchor.LowerCenter, 1000);
            caption.color = Ui.Cream;
            perf = Label(Root, "Perf", new Vector2(0, 1), new Vector2(34, -306), 20, TextAnchor.UpperLeft, 520);
            perf.color = Ui.Good;
            padPrompt = Label(Root, "PadPrompts", new Vector2(0.5f, 0), new Vector2(0, 8), 22, TextAnchor.LowerCenter, 1400);
            padPrompt.color = Ui.Dim;

            // Round 5: the activity line (skate plaza, races), the radio host's caption, the heat status, a cue line.
            activity = Label(Root, "Activity", new Vector2(0.5f, 1), new Vector2(0, -232), 30, TextAnchor.UpperCenter, 1100);
            activity.color = Ui.Gold;
            hostLine = Label(Root, "RadioHost", new Vector2(0.5f, 0), new Vector2(0, 214), 22, TextAnchor.LowerCenter, 1100);
            hostLine.color = new Color(1f, 0.6f, 0.85f);
            heatStatus = Label(Root, "HeatStatus", new Vector2(1, 1), new Vector2(-28, -214), 22, TextAnchor.UpperRight, 420);
            heatStatus.color = Ui.Teal;

            // Tutorial prompt, bottom centre (between the stick and the buttons).
            var tut = Ui.Panel(Root, "Tutorial", Ui.Ink, Ui.Teal, false);
            tutorialRt = tut.rectTransform;
            Ui.Place(tutorialRt, new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(640, 128));
            tutorialStep = Ui.Label(tutorialRt, "", 22, Ui.Teal, TextAnchor.UpperLeft);
            Ui.Stretch(tutorialStep.rectTransform, 22, 140, 10, 90);
            tutorial = Ui.Label(tutorialRt, "", 26, Ui.Cream, TextAnchor.UpperLeft, false);
            Ui.Stretch(tutorial.rectTransform, 22, 22, 42, 8);
            var skip = new NeonButton(tutorialRt, "SKIP", Ui.Dim, () => SkipTutorial?.Invoke(), 20);
            Ui.Place(skip.Rt, new Vector2(1, 1), new Vector2(-12, -10), new Vector2(110, 40));
            tutorialRt.gameObject.SetActive(false);
        }

        RectTransform RoundButton(string name, Vector2 pos, string label, Color c, Action tap)
        {
            var img = Ui.Panel(Root, name, new Color(c.r * 0.2f, c.g * 0.2f, c.b * 0.2f, 0.75f), c, true);
            img.sprite = Ui.Circle;
            img.type = Image.Type.Simple;
            var rt = img.rectTransform;
            Ui.Place(rt, new Vector2(1, 1), pos, new Vector2(82, 82));
            var rim = rt.Find("Rim").GetComponent<Image>();
            rim.sprite = Ui.CircleRing; rim.type = Image.Type.Simple;
            var halo = rt.Find("Halo").GetComponent<Image>();
            halo.sprite = Ui.Circle; halo.type = Image.Type.Simple; halo.color = new Color(c.r, c.g, c.b, 0.12f);
            if (label.Length > 0) Ui.Stretch(Ui.Label(rt, label, 28, c, TextAnchor.MiddleCenter).rectTransform);
            var b = rt.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { Ui.Clicked?.Invoke(); tap(); });
            rt.gameObject.AddComponent<PressScale>();
            return rt;
        }

        static Text Label(RectTransform parent, string name, Vector2 anchor, Vector2 pos, int size, TextAnchor align, float width)
        {
            var t = Ui.Label(parent, "", size, Color.white, align);
            t.name = name;
            Ui.Place(t.rectTransform, anchor, pos, new Vector2(width, size + 24));
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
            return t;
        }

        public void SetVisible(bool on) { if (Root.gameObject.activeSelf != on) Root.gameObject.SetActive(on); }

        /// <summary>Round 10: the speed read-out (the driving layout moves it into the dash beside the gear).</summary>
        public RectTransform SpeedRt => speed.rectTransform;

        // Round 6.
        Image unreadBadge;
        Text unreadText;
        int unreadShown;

        /// <summary>Unread texts on the phone button (0 hides the badge). Cheap to call every frame.</summary>
        public void SetUnread(int n)
        {
            if (n == unreadShown) return;
            unreadShown = n;
            unreadBadge.gameObject.SetActive(n > 0);
            unreadText.text = n > 9 ? "9+" : n.ToString();
        }

        public int UnreadShown => unreadShown;

        /// <summary>A new game or a rebuilt city: the credit counter snaps instead of rolling a huge delta.</summary>
        public void ResetCounters()
        {
            lastCredits = int.MinValue;
            deltaTime = 0;
            creditDelta.text = "";
            lastStars = -1;
            lastMinute = -1;
            lastSpeed = int.MinValue;
            lastTimer = int.MinValue;
            lastObjective = null;
            toast.text = "";
            toastTime = 0;
        }

        /// <summary>Per frame.</summary>
        public void Show(CityVehicle car, float hour, City city, int creditsNow, bool mph, MissionDirector job, float cameraYaw, float playerYaw, float dt)
        {
            LocStrings();   // Round 8: an int compare unless the language just changed
            int h = (int)hour, m = (int)((hour - h) * 60);
            if (h * 60 + m != lastMinute)
            {
                lastMinute = h * 60 + m;
                clock.text = $"{(h % 12 == 0 ? 12 : h % 12)}:{m:00} {(h < 12 ? amText : pmText)}";
            }
            int sp = car != null ? Mathf.RoundToInt(Mathf.Abs(Units.Speed(car.State.Speed)) * (mph ? 2.23694f : 3.6f)) : -1;
            if (sp != lastSpeed || mph != lastMph)
            {
                lastSpeed = sp; lastMph = mph;
                speed.text = sp >= 0 ? $"{sp} <size=26>{(mph ? "mph" : "km/h")}</size>" : "";
            }
            float hp = Mathf.Clamp01((float)(city.Health / City.MaxHealth));
            health.fillAmount = hp;
            health.color = hp < 0.3f ? Ui.HealthLow : hp < 0.6f ? Ui.HealthMid : Ui.HealthGood;

            // Credits roll toward the real number.
            if (lastCredits == int.MinValue) { lastCredits = creditsNow; shownCredits = creditsNow; credits.text = Ui.Credits(creditsNow); }
            if (creditsNow != lastCredits)
            {
                int diff = creditsNow - lastCredits;
                creditDelta.text = Ui.Signed(diff);
                creditDelta.color = diff > 0 ? Ui.Good : Ui.Danger;
                deltaTime = 2f;
                lastCredits = creditsNow;
            }
            if (Mathf.Abs(shownCredits - creditsNow) > 0.5f)
            {
                shownCredits = Mathf.MoveTowards(shownCredits, creditsNow, Mathf.Max(30f, Mathf.Abs(creditsNow - shownCredits) * 3f) * dt);
                credits.text = Ui.Credits(Mathf.RoundToInt(shownCredits));
            }
            if (deltaTime > 0)
            {
                deltaTime -= dt;
                creditDelta.color = new Color(creditDelta.color.r, creditDelta.color.g, creditDelta.color.b, Mathf.Clamp01(deltaTime));
                creditDeltaRt.anchoredPosition = new Vector2(-28, -166 + (2f - deltaTime) * 14f);
                if (deltaTime <= 0) creditDelta.text = "";
            }

            // Heat: stars flash when they rise, blink while chased.
            int heat = Mathf.Clamp(city.Pursuit.Heat.Stars, 0, 5);
            if (heat != lastStars)
            {
                if (heat > lastStars) starFlash = 1f;
                lastStars = heat;
                wantedRt.gameObject.SetActive(heat > 0);
                for (int i = 0; i < 5; i++) stars[i].sprite = Icons.Get(i < heat ? Icons.Kind.Star : Icons.Kind.StarOutline);
            }
            bool chased = false;
            for (int i = 0; i < city.Pursuit.Patrols.Count; i++) if (city.Pursuit.Patrols[i].Mode == PatrolMode.Chase) { chased = true; break; }
            starFlash = Mathf.Max(0, starFlash - dt * 1.5f);
            wantedRt.localScale = Vector3.one * (1f + 0.35f * starFlash);
            bool blinkRed = (Time.realtimeSinceStartup % 0.5f) < 0.25f;
            var starColour = chased ? (blinkRed ? Ui.MarkerDanger : Ui.MarkerDangerAlt) : Color.Lerp(Ui.Gold, Color.white, starFlash);
            for (int i = 0; i < 5; i++) stars[i].color = starColour;
            // Wanted sits under the credit delta; shift down only while a delta shows.
            wantedRt.anchoredPosition = new Vector2(-28, deltaTime > 0 ? -206 : -168);

            // The job.
            bool active = job != null && job.Active;
            if (jobPanel.gameObject.activeSelf != active) jobPanel.gameObject.SetActive(active);
            if (active)
            {
                var line = job.WaitingForCalm ? loseHeatText : job.ObjectiveLine;
                if (!ReferenceEquals(line, lastObjective)) { lastObjective = line; objective.text = line; }
                var left = job.TimeLeft;
                int secs = left is double l ? Mathf.CeilToInt((float)l) : -1;
                if (secs != lastTimer)
                {
                    lastTimer = secs;
                    timer.text = secs >= 0 ? $"{secs / 60}:{secs % 60:00}" : "";
                }
                timer.color = secs >= 0 && secs <= 10 ? (blinkRed ? Ui.Danger : Ui.Gold) : Ui.Gold;
            }
            Minimap.Update(city, cameraYaw, playerYaw, job != null && job.Active ? job.ActiveZones() : null, dt);

            if (toastTime > 0)
            {
                toastTime -= dt;
                toast.color = new Color(toast.color.r, toast.color.g, toast.color.b, Mathf.Clamp01(toastTime));
                if (toastTime <= 0) toast.text = "";
            }
            UpdatePlates();
            if (captionTime > 0)
            {
                captionTime -= dt;
                caption.color = new Color(caption.color.r, caption.color.g, caption.color.b, Mathf.Clamp01(captionTime * 2f));
                if (captionTime <= 0) caption.text = "";
            }
            TickRound5(dt);
            if (nowPlayingTime > 0)
            {
                nowPlayingTime -= dt;
                nowPlaying.color = new Color(Ui.Magenta.r, Ui.Magenta.g, Ui.Magenta.b, Mathf.Clamp01(nowPlayingTime));
                if (nowPlayingTime <= 0) nowPlaying.text = "";
            }
        }

        // MARK: Round 5

        /// <summary>A line for what the player's doing (a skate line, a race), shown under the toasts; null hides it.
        /// Pass the same string instance to avoid re-layout.</summary>
        public void Activity(string line)
        {
            if (ReferenceEquals(line, shownActivity)) return;
            shownActivity = line;
            activity.text = line ?? "";
        }

        public string ActivityShown => shownActivity;

        /// <summary>The radio host's words (there's no voice: this is how they talk), for a few seconds.</summary>
        public void HostLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            LastHostLine = line;
            hostLine.text = line;
            hostTime = 6f;
        }

        public string LastHostLine { get; private set; }

        /// <summary>"COOLING", "HIDDEN" or "ROADBLOCK AHEAD" under the stars (null hides).</summary>
        public void HeatStatus(string line, Color colour)
        {
            if (!ReferenceEquals(line, shownHeat)) { shownHeat = line; heatStatus.text = Loc.T(line ?? ""); }
            if (line != null) heatStatus.color = colour;
        }

        void TickRound5(float dt)
        {
            if (hostTime > 0)
            {
                hostTime -= dt;
                var c = hostLine.color;
                hostLine.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(hostTime));
                if (hostTime <= 0) hostLine.text = "";
            }
        }

        /// <summary>Round 8: every toast, in English as the game wrote it (the notification centre listens).</summary>
        public event Action<string> Toasted;
        /// <summary>The last toast as shown on screen (in the player's language).</summary>
        public string LastToastShown { get; private set; }

        public void Toast(string text, Color? colour = null)
        {
            Toasted?.Invoke(text);
            text = Loc.Toast(text);   // Round 8: shown in the player's language
            LastToastShown = text;
            toast.text = text;
            var c = colour ?? Ui.Teal;
            toast.color = c;
            toastTime = 2.6f;
        }

        /// <summary>Subtitles for sounds and the radio (only when the setting is on).</summary>
        public bool Subtitles;

        /// <summary>A caption for an important sound, e.g. "[Siren]". Ignored unless subtitles are on.</summary>
        public void Caption(string text)
        {
            if (!Subtitles || string.IsNullOrEmpty(text)) return;
            caption.text = text;
            caption.color = Ui.Cream;
            captionTime = 2.4f;
        }

        public string LastCaption => caption.text;

        /// <summary>The frame-time readout (Settings › Performance overlay); null hides it.</summary>
        public void Perf(string line)
        {
            bool on = line != null;
            if (perf.gameObject.activeSelf != on) perf.gameObject.SetActive(on);
            if (on && !ReferenceEquals(line, perf.text)) perf.text = line;
        }

        /// <summary>Controller button hints along the bottom while a game controller is in use (null hides).</summary>
        public void PadPrompts(string line)
        {
            bool on = line != null;
            if (padPrompt.gameObject.activeSelf != on)
            {
                padPrompt.gameObject.SetActive(on);
                // The tutorial card moves up so the hint line under it stays readable.
                tutorialRt.anchoredPosition = new Vector2(0, on ? 52 : 26);
            }
            if (on && !ReferenceEquals(line, padPrompt.text)) padPrompt.text = line;
        }

        /// <summary>High-contrast HUD: dark plates behind the readouts and a heavy black outline on the text.</summary>
        public void SetHighContrast(bool on)
        {
            var texts = plateTexts ??= new[] { clock, credits, speed, toast, nowPlaying, caption, activity, hostLine };
            if (plates.Count == 0)
                foreach (var t in texts)
                {
                    // A sibling drawn just before the label, on the same rectangle.
                    var plate = Ui.Rect("Plate " + t.name, t.rectTransform.parent);
                    var tr = t.rectTransform;
                    plate.anchorMin = tr.anchorMin; plate.anchorMax = tr.anchorMax; plate.pivot = tr.pivot;
                    plate.anchoredPosition = tr.anchoredPosition; plate.sizeDelta = tr.sizeDelta + new Vector2(20, 4);
                    plate.SetSiblingIndex(tr.GetSiblingIndex());
                    var img = plate.gameObject.AddComponent<Image>();
                    img.sprite = Ui.Rounded; img.type = Image.Type.Sliced; img.color = new Color(0, 0, 0, 0.7f); img.raycastTarget = false;
                    plates.Add(img);
                    var outline = t.gameObject.AddComponent<Outline>();
                    outline.effectColor = Color.black;
                    outline.effectDistance = new Vector2(2, -2);
                    outline.enabled = false;
                }
            foreach (var p in plates) p.enabled = on;
            foreach (var t in texts)
            {
                var o = t.GetComponent<Outline>();
                if (o != null) o.enabled = on;
            }
            HighContrast = on;
        }

        public bool HighContrast { get; private set; }
        Text[] plateTexts;

        /// <summary>Plates only behind labels that are showing something.</summary>
        void UpdatePlates()
        {
            if (!HighContrast || plateTexts == null) return;
            for (int i = 0; i < plates.Count; i++)
            {
                bool want = plateTexts[i].text.Length > 0 && plateTexts[i].gameObject.activeInHierarchy;
                if (plates[i].enabled != want) plates[i].enabled = want;
            }
        }

        public void NowPlaying(string station, RadioTrack track)
        {
            nowPlaying.text = track == null ? station : $"{(Subtitles ? "Now playing: " : "")}{station}  ·  {track.Title} — {track.Artist}";
            nowPlayingTime = 3.5f;
            radioLabel.text = station == "Radio off" ? "OFF" : "FM";
        }

        public void Tutorial(int step, string prompt)
        {
            bool on = prompt != null;
            if (tutorialRt.gameObject.activeSelf != on) tutorialRt.gameObject.SetActive(on);
            if (!on) { lastTutorial = -1; return; }
            if (step == lastTutorial) return;
            lastTutorial = step;
            tutorialStep.text = $"{Loc.T("TUTORIAL")} {step + 1}/{NeonCore.Tutorial.StepCount}";
            tutorial.text = Loc.T(prompt);
        }

        // Round 8: per-frame strings, looked up again only when the language changes (no allocation per frame).
        int locVersion = -1;
        string amText = "AM", pmText = "PM", loseHeatText = "Lose the heat first: the drop won't happen with patrols on you";

        void LocStrings()
        {
            if (locVersion == Loc.Version) return;
            locVersion = Loc.Version;
            amText = Loc.T("AM");
            pmText = Loc.T("PM");
            loseHeatText = Loc.T("Lose the heat first: the drop won't happen with patrols on you");
            lastMinute = -1;
            lastObjective = null;
            lastTutorial = -1;
        }

        /// <summary>For the smoke test: the clock and the job line as the HUD would show them now.</summary>
        public string ScriptClockSuffix(bool morning) { LocStrings(); return morning ? amText : pmText; }
        public string ScriptLoseHeatLine() { LocStrings(); return loseHeatText; }

        public void Events(List<CityEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == CityEventKind.Entered) Toast(e.Stolen ? "Stolen ride" : "Your ride");
                else if (e.Kind == CityEventKind.Spotted) Toast("Spotted!", Ui.Danger);
                else if (e.Kind == CityEventKind.Wrecked) Toast("Wrecked", Ui.Sunset);
            }
        }
    }
}
