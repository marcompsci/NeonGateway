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
        readonly Text clock, speed, wanted, toast, credits, creditDelta, objective, timer, tutorial, tutorialStep, radioLabel, nowPlaying;
        readonly Image health, jobPanel;
        readonly RectTransform wantedRt, creditDeltaRt, tutorialRt, nowPlayingRt;
        public readonly MapView Minimap;
        public event Action PauseTapped, PhoneTapped, RadioTapped, SkipTutorial;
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
            var radio = RoundButton("Radio", new Vector2(-220, -20), "FM", Ui.Magenta, () => RadioTapped?.Invoke());
            radioLabel = radio.GetComponentInChildren<Text>();
            credits = Label(Root, "Credits", new Vector2(1, 1), new Vector2(-28, -118), 42, TextAnchor.UpperRight, 420);
            credits.color = Ui.Gold;
            creditDelta = Label(Root, "CreditDelta", new Vector2(1, 1), new Vector2(-28, -166), 30, TextAnchor.UpperRight, 420);
            creditDeltaRt = creditDelta.rectTransform;
            wanted = Label(Root, "Wanted", new Vector2(1, 1), new Vector2(-28, -168), 40, TextAnchor.UpperRight, 420);
            wanted.color = Ui.Gold;
            wantedRt = wanted.rectTransform;
            wantedRt.pivot = new Vector2(1, 1);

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

        /// <summary>Per frame.</summary>
        public void Show(CityVehicle car, float hour, City city, int creditsNow, bool mph, MissionDirector job, float cameraYaw, float playerYaw, float dt)
        {
            int h = (int)hour, m = (int)((hour - h) * 60);
            if (h * 60 + m != lastMinute)
            {
                lastMinute = h * 60 + m;
                clock.text = $"{(h % 12 == 0 ? 12 : h % 12)}:{m:00} {(h < 12 ? "AM" : "PM")}";
            }
            int sp = car != null ? Mathf.RoundToInt(Mathf.Abs(Units.Speed(car.State.Speed)) * (mph ? 2.23694f : 3.6f)) : -1;
            if (sp != lastSpeed || mph != lastMph)
            {
                lastSpeed = sp; lastMph = mph;
                speed.text = sp >= 0 ? $"{sp} <size=26>{(mph ? "mph" : "km/h")}</size>" : "";
            }
            float hp = Mathf.Clamp01((float)(city.Health / City.MaxHealth));
            health.fillAmount = hp;
            health.color = hp < 0.3f ? Ui.Danger : hp < 0.6f ? Ui.Sunset : Ui.Good;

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
            int stars = Mathf.Clamp(city.Pursuit.Heat.Stars, 0, 5);
            if (stars != lastStars)
            {
                if (stars > lastStars) starFlash = 1f;
                lastStars = stars;
                wanted.text = stars > 0 ? new string('★', stars) + new string('☆', 5 - stars) : "";
            }
            bool chased = false;
            for (int i = 0; i < city.Pursuit.Patrols.Count; i++) if (city.Pursuit.Patrols[i].Mode == PatrolMode.Chase) { chased = true; break; }
            starFlash = Mathf.Max(0, starFlash - dt * 1.5f);
            wantedRt.localScale = Vector3.one * (1f + 0.35f * starFlash);
            bool blinkRed = (Time.realtimeSinceStartup % 0.5f) < 0.25f;
            wanted.color = chased ? (blinkRed ? Ui.Danger : new Color(0.35f, 0.55f, 1f)) : Color.Lerp(Ui.Gold, Color.white, starFlash);
            // Wanted sits under the credit delta; shift down only while a delta shows.
            wantedRt.anchoredPosition = new Vector2(-28, deltaTime > 0 ? -206 : -168);

            // The job.
            bool active = job != null && job.Active;
            if (jobPanel.gameObject.activeSelf != active) jobPanel.gameObject.SetActive(active);
            if (active)
            {
                var line = job.WaitingForCalm ? "Lose the heat first: the drop won't happen with patrols on you" : job.ObjectiveLine;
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
            if (nowPlayingTime > 0)
            {
                nowPlayingTime -= dt;
                nowPlaying.color = new Color(Ui.Magenta.r, Ui.Magenta.g, Ui.Magenta.b, Mathf.Clamp01(nowPlayingTime));
                if (nowPlayingTime <= 0) nowPlaying.text = "";
            }
        }

        public void Toast(string text, Color? colour = null)
        {
            toast.text = text;
            var c = colour ?? Ui.Teal;
            toast.color = c;
            toastTime = 2.6f;
        }

        public void NowPlaying(string station, RadioTrack track)
        {
            nowPlaying.text = track == null ? station : $"{station}  ·  {track.Title} — {track.Artist}";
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
            tutorialStep.text = $"TUTORIAL {step + 1}/{NeonCore.Tutorial.StepCount}";
            tutorial.text = prompt;
        }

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
