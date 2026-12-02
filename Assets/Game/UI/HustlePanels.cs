using System;
using NeonCore;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 on-screen bits for the side hustles: the hustle prompt (play at the pitch, fill up, open the truck, call a
    /// tow), the Sundial Beach pitch sheet (penalties: swipe to shoot, or tap a target and time the power meter; the
    /// keepie-uppie juggle; the pickup clinic's passing drill), the Gullway banner (the request with ACCEPT / DECLINE, then
    /// where to go and the rating), and the fuel gauge over the speedometer. Live widgets update without allocating unless
    /// the number they show changes.
    /// </summary>
    public sealed class HustlePanels
    {
        public enum Mode { Penalties, Juggle, Clinic }

        readonly Bootstrap game;
        readonly RectTransform root, sheet, content;
        readonly Text title, message;
        readonly NeonButton promptButton, closeButton;
        public bool IsOpen { get; private set; }
        public Mode Showing { get; private set; }
        public string PromptShown { get; private set; }
        public string LastMessage => message.text;

        // Pitch widgets.
        RectTransform goalRt, keeperRt, ballRt, aimRt, meterTrack, meterMarker, meterGreen, juggleTrack, juggleBall, clinicBar;
        Text liveText, callText;
        NeonButton liveButton;
        int shownTaken = -1, shownTouches = -1, shownCall = -2, shownGoals = -1;
        double lastAimX = 9, lastAimY = 9;

        // The Gullway banner.
        readonly RectTransform banner;
        readonly Text bannerText;
        readonly NeonButton acceptButton, declineButton;
        RideShift.Stage shownStage = (RideShift.Stage)(-1);
        int shownSecond = -1, shownSerial = -1, shownRides = -1;
        string shownPaused;

        // The fuel gauge.
        readonly RectTransform gauge;
        readonly Image gaugeFill;
        readonly Text gaugeText;
        int shownFuel = -1;
        bool shownElectric;

        public HustlePanels(RectTransform parent, Bootstrap game)
        {
            this.game = game;
            root = Ui.Rect("Hustle", parent);
            Ui.Stretch(root);

            var promptRt = Ui.Rect("HustlePrompt", root);
            Ui.Place(promptRt, new Vector2(0.5f, 0), new Vector2(0, 286), new Vector2(560, 84));
            promptButton = Ui.Button(promptRt, "", Ui.Gold, () => game.UseHustlePrompt(), 28, 84);
            Ui.Stretch(promptButton.Rt);
            promptRt.gameObject.SetActive(false);

            var body = Ui.Panel(root, "PitchSheet", new Color(0.03f, 0.025f, 0.07f, 0.94f), Ui.Good);
            sheet = body.rectTransform;
            Ui.Place(sheet, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(720, 700));
            var bar = Ui.Rect("Bar", sheet);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1);
            bar.sizeDelta = new Vector2(0, 76); bar.anchoredPosition = Vector2.zero;
            title = Ui.Label(bar, "Sundial Beach pitch", 32, Ui.Good, TextAnchor.MiddleLeft);
            Ui.Stretch(title.rectTransform, 24, 170, 0, 0);
            closeButton = Ui.Button(bar, "DONE", Ui.Magenta, Close, 24, 60);
            Ui.Place(closeButton.Rt, new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(150, 58));
            var page = Ui.Rect("Page", sheet);
            Ui.Stretch(page, 18, 18, 80, 64);
            content = Ui.Scroll(page, 12, 4);
            message = Ui.Label(sheet, "", 22, Ui.Sunset, TextAnchor.MiddleCenter, false);
            message.rectTransform.anchorMin = new Vector2(0, 0); message.rectTransform.anchorMax = new Vector2(1, 0);
            message.rectTransform.pivot = new Vector2(0.5f, 0);
            message.rectTransform.sizeDelta = new Vector2(-30, 58);
            message.rectTransform.anchoredPosition = new Vector2(0, 4);
            sheet.gameObject.SetActive(false);

            // The Gullway banner: top centre (the job panel's place; rides wait while a job runs).
            var b = Ui.Panel(game.Hud.Root, "Gullway", Ui.Ink, Ui.Gold, true);
            banner = b.rectTransform;
            Ui.Place(banner, new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(820, 104));
            bannerText = Ui.Label(banner, "", 24, Ui.Cream, TextAnchor.MiddleLeft, false);
            Ui.Stretch(bannerText.rectTransform, 20, 300, 6, 6);
            acceptButton = Ui.Button(banner, "ACCEPT", Ui.Good, () => game.AcceptRide(), 24, 70);
            Ui.Place(acceptButton.Rt, new Vector2(1, 0.5f), new Vector2(-152, 0), new Vector2(136, 70));
            declineButton = Ui.Button(banner, "PASS", Ui.Cream, () => game.DeclineRide(), 24, 70);
            Ui.Place(declineButton.Rt, new Vector2(1, 0.5f), new Vector2(-10, 0), new Vector2(130, 70));
            banner.gameObject.SetActive(false);

            // The fuel gauge, above the speed readout (bottom right).
            gauge = Ui.Rect("Fuel", game.Hud.Root);
            Ui.Place(gauge, new Vector2(1, 0), new Vector2(-330, 96), new Vector2(240, 44));
            var back = Ui.Panel(gauge, "Back", new Color(0, 0, 0, 0.5f), null, false);
            Ui.Place(back.rectTransform, new Vector2(1, 0.5f), new Vector2(0, 0), new Vector2(140, 16));
            var fill = Ui.Rect("Level", back.rectTransform);
            Ui.Stretch(fill, 3, 3, 3, 3);
            gaugeFill = fill.gameObject.AddComponent<Image>();
            gaugeFill.sprite = Ui.Rounded; gaugeFill.type = Image.Type.Filled; gaugeFill.fillMethod = Image.FillMethod.Horizontal;
            gaugeFill.color = Ui.Gold; gaugeFill.raycastTarget = false;
            gaugeText = Ui.Label(gauge, "", 20, Ui.Cream, TextAnchor.MiddleLeft);
            Ui.Place(gaugeText.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(100, 40));
            gauge.gameObject.SetActive(false);
        }

        void Say(string s) => message.text = s ?? "";
        /// <summary>The game finished something on this sheet (a juggle dropped, the clinic's last call).</summary>
        public void Said(string s) { if (s != null && IsOpen) Say(s); }

        // MARK: Prompt

        public void ShowPrompt(string label)
        {
            bool on = label != null && !IsOpen && !game.Indoors && !game.Phone.IsOpen && !game.Pause.IsOpen && !game.LifeBusy;
            var go = promptButton.Rt.parent.gameObject;
            if (go.activeSelf != on) go.SetActive(on);
            if (on && !ReferenceEquals(label, PromptShown)) promptButton.SetLabel(label);
            PromptShown = on ? label : null;
            if (on) root.SetAsLastSibling();
        }

        // MARK: The pitch

        RectTransform Card(Color rim)
        {
            var c = Ui.Panel(content, "Card", Ui.Card, rim);
            Ui.Column(c.rectTransform, 8, 16);
            return c.rectTransform;
        }

        public void OpenPitch(Mode mode = Mode.Penalties)
        {
            IsOpen = true;
            sheet.gameObject.SetActive(true);
            root.SetAsLastSibling();
            ShowPrompt(null);
            Build(mode);
        }

        void Build(Mode mode)
        {
            Showing = mode;
            // Round 8: over the 3D pitch (Meta/Soccer3D.cs) the sheet is see-through for penalties and keepie-uppies.
            var bg = sheet.GetComponent<Image>();
            if (bg != null) { var bc = bg.color; bc.a = mode == Mode.Clinic ? 0.94f : 0.55f; bg.color = bc; }
            Ui.Clear(content);
            content.anchoredPosition = Vector2.zero;
            goalRt = keeperRt = ballRt = aimRt = meterTrack = meterMarker = meterGreen = juggleTrack = juggleBall = clinicBar = null;
            liveText = callText = null; liveButton = null;
            shownTaken = shownTouches = shownCall = shownGoals = -2;
            lastAimX = lastAimY = 9;
            Ui.Choice(content, null, new[] { "PENALTIES", "KEEPIE-UPPIES", "CLINIC" }, (int)mode, i =>
            {
                if (game.CurrentShootout != null && game.CurrentShootout.Taken > 0) Say(game.FinishShootout());
                if (game.CurrentJuggle != null && game.CurrentJuggle.Touches > 0) Say(game.FinishJuggle());
                Build((Mode)i);
            }, Ui.Good);
            var h = game.Session.Progress.Round7.Hustle;
            int day = game.Session.Progress.Life.Day;
            if (mode == Mode.Penalties) BuildPenalties(h, day);
            else if (mode == Mode.Juggle) BuildJuggle(h, day);
            else BuildClinic(h, day);
        }

        void BuildPenalties(HustleState h, int day)
        {
            game.StartShootout();
            var c = Card(Ui.Good);
            Ui.Body(c, $"Five kicks. SWIPE in the box to shoot (direction aims, length is power), or tap a target and press KICK when the meter is in the green. Firm and in the corner beats the keeper; too hard and it flies over. Prizes: {StreetSoccer.CreditsPerGoal} a goal, +{StreetSoccer.DailyBestBonus} for a new daily best, up to {Ui.Credits(StreetSoccer.DailyCap)} a day.", 19);
            Ui.Fact(c, "Today's best · record", $"{(h.SoccerDay == day ? h.PenaltyDailyBest : 0)} · {h.PenaltyBest} goals", Ui.Gold, 22);
            // The goal: frame, keeper, ball, aim ring.
            var goal = Ui.Panel(c, "Goal", new Color(0.1f, 0.35f, 0.2f, 0.6f), Ui.Cream, true);
            Ui.Size(goal, 190);
            goalRt = goal.rectTransform;
            keeperRt = Dot(goalRt, "Keeper", new Color(1f, 0.45f, 0.3f), new Vector2(56, 120));
            ballRt = Dot(goalRt, "Ball", Ui.Cream, new Vector2(26, 26));
            aimRt = Dot(goalRt, "Aim", new Color(1, 1, 1, 0.35f), new Vector2(44, 44));
            // Round 8: the keeper and the ball are in the 3D view now; this box is the aim pad (swipe here).
            goal.color = new Color(0.1f, 0.35f, 0.2f, 0.25f);
            keeperRt.gameObject.SetActive(false);
            ballRt.gameObject.SetActive(false);
            var swipe = goal.gameObject.AddComponent<HustleSwipe>();
            swipe.Swiped += d =>
            {
                var s = game.CurrentShootout ?? game.StartShootout();
                if (s.Done) return;
                s.Aim(Mathf.Clamp(d.x / 220f, -1.2f, 1.2f), Mathf.Clamp(d.y / 200f, 0f, 1.2f));
                Kicked(game.Kick(Mathf.Clamp01(d.magnitude / 420f)));
            };
            var grid = Ui.Row(c, 58, 8);
            void Target(string label, double x, double y)
            {
                var bt = Ui.Button(grid.transform, label, Ui.Teal, () => game.CurrentShootout?.Aim(x, y), 18, 54);
                Ui.Size(bt.Rt, -1, -1, 1);
            }
            Target("TOP L", -0.82, 0.82); Target("LOW L", -0.82, 0.2); Target("MIDDLE", 0, 0.4); Target("LOW R", 0.82, 0.2); Target("TOP R", 0.82, 0.82);
            var track = Ui.Panel(c, "Power", new Color(1, 1, 1, 0.1f), null, false);
            Ui.Size(track, 36);
            meterTrack = track.rectTransform;
            meterGreen = Bar(meterTrack, new Color(0.45f, 1f, 0.6f, 0.7f));
            meterMarker = Bar(meterTrack, Ui.Cream);
            meterMarker.sizeDelta = new Vector2(8, 8);
            liveText = Ui.Body(c, "", 24, Ui.Cream);
            liveButton = Ui.Button(content, "KICK", Ui.Gold, () =>
            {
                var s = game.CurrentShootout;
                if (s == null) { game.StartShootout(); shownTaken = -2; return; }
                if (s.Done) { Say(game.FinishShootout()); game.StartShootout(); shownTaken = -2; return; }
                Kicked(game.Kick());
            }, 40, 120);
            Say(null);
        }

        void Kicked(KickResult? r)
        {
            if (r == null) return;
            Say(StreetSoccer.Say(r.Value));
            var s = game.CurrentShootout;
            if (s != null && s.Done)
            {
                Say(StreetSoccer.Say(r.Value) + "  " + game.FinishShootout());
                if (liveText != null) liveText.text = $"Round over: {s.Goals} of {s.Taken}. KICK (or swipe) to start a new round.";
                shownTaken = s.Taken; shownGoals = s.Goals;
            }
        }

        static RectTransform Dot(RectTransform parent, string name, Color c, Vector2 size)
        {
            var rt = Ui.Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Ui.Rounded; img.color = c; img.raycastTarget = false;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0); rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = size;
            return rt;
        }

        static RectTransform Bar(RectTransform track, Color c)
        {
            var rt = Ui.Rect("Bar", track);
            rt.gameObject.AddComponent<Image>().color = c;
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f);
            return rt;
        }

        void BuildJuggle(HustleState h, int day)
        {
            game.StartJuggle();
            var c = Card(Ui.Teal);
            Ui.Body(c, $"Keep it up: TAP as the ball drops to your foot. It speeds up as you go; a perfect touch steadies it. {StreetSoccer.CreditsPerTouch} credit a touch, +{StreetSoccer.DailyBestBonus} for a new daily best (5 or more).", 19);
            Ui.Fact(c, "Today's best · record", $"{(h.SoccerDay == day ? h.JuggleDailyBest : 0)} · {h.JuggleBest} touches", Ui.Gold, 22);
            var track = Ui.Panel(c, "Height", new Color(1, 1, 1, 0.08f), null, false);
            Ui.Size(track, 220);
            juggleTrack = track.rectTransform;
            var foot = Dot(juggleTrack, "Foot", new Color(0.45f, 1f, 0.6f, 0.5f), new Vector2(160, 18));
            foot.anchoredPosition = Vector2.zero;
            juggleBall = Dot(juggleTrack, "Ball", Ui.Cream, new Vector2(40, 40));
            liveText = Ui.Body(c, "", 24, Ui.Cream);
            liveButton = Ui.Button(content, "TAP", Ui.Gold, () =>
            {
                if (game.CurrentJuggle == null) { game.StartJuggle(); shownTouches = -2; Say(null); return; }
                game.JuggleTap();
            }, 44, 140);
            Say(null);
        }

        void BuildClinic(HustleState h, int day)
        {
            var c = Card(Ui.Sunset);
            int players = Clinic.Players(h.ClinicRep);
            var (fees, tips, profit) = Clinic.Earnings(players, Clinic.Calls);
            Ui.Body(c, $"Coach an hour of adult pickup: {players} players at {Ui.Credits(Clinic.FeePerPlayer)} each; the pitch permit is {Ui.Credits(Clinic.Permit)}. Run the passing drill: call LEFT, RIGHT or THROUGH as each pass comes up. A sharp session earns tips and word of mouth (more players next time). Once a day.", 19);
            Ui.Fact(c, "Clinics coached · earned", $"{h.Clinics} · {Ui.Credits(h.ClinicEarned)}", Ui.Gold, 22);
            Ui.Fact(c, "Word of mouth", $"{h.ClinicRep}/100", Ui.Teal, 22);
            Ui.Fact(c, "Best case today", $"{Ui.Credits(fees)} fees + {Ui.Credits(tips)} tips − {Ui.Credits(Clinic.Permit)} = {Ui.Credits(profit)}", Ui.Good, 20);
            Ui.Body(c, Clinic.Lesson, 18);
            if (!Clinic.CanRun(h, day)) { Ui.Body(content, "You've coached today. Come back tomorrow.", 24, Ui.Cream); return; }
            var d = Card(Ui.Gold);
            callText = Ui.Label(d, "READY", 56, Ui.Gold, TextAnchor.MiddleCenter);
            Ui.Size(callText, 90);
            var track = Ui.Panel(d, "Clock", new Color(1, 1, 1, 0.1f), null, false);
            Ui.Size(track, 14);
            clinicBar = Bar(track.rectTransform, Ui.Sunset);
            liveText = Ui.Body(d, "", 22, Ui.Cream);
            var row = Ui.Row(content, 96, 10);
            for (int i = 0; i < Clinic.CallNames.Length; i++)
            {
                int k = i;
                var bt = Ui.Button(row.transform, Clinic.CallNames[i], Ui.Teal, () =>
                {
                    if (game.CurrentClinic == null) { if (game.StartClinic() == null) Say("You've coached today."); shownCall = -2; return; }
                    game.ClinicCall(k);
                }, 28, 92);
                Ui.Size(bt.Rt, -1, -1, 1);
            }
            liveButton = Ui.Button(content, "START THE CLINIC", Ui.Gold, () =>
            {
                if (game.CurrentClinic != null) return;
                if (game.StartClinic() == null) { Say("You've coached today."); return; }
                shownCall = -2;
                Say(null);
            }, 30, 80);
            Say(null);
        }

        /// <summary>DONE: files a round in progress and closes.</summary>
        public void Close() => CloseSheet();

        public void CloseSheet()
        {
            if (!IsOpen) return;
            IsOpen = false;
            sheet.gameObject.SetActive(false);
            game.HustleSheetClosed();
        }

        // MARK: Every frame

        public void Tick(float dt, OwnedVehicle car, RideShift ride, bool jobActive)
        {
            if (IsOpen) TickPitch();
            TickBanner(ride, jobActive);
            TickGauge(car);
        }

        void TickPitch()
        {
            var s = game.CurrentShootout;
            if (Showing == Mode.Penalties && goalRt != null)
            {
                float w = goalRt.rect.width, hgt = goalRt.rect.height;
                if (s != null)
                {
                    if (game.Pad != null && game.Pad.Active && game.Pad.Move.sqrMagnitude > 0.04f) s.Aim(game.Pad.Move.x, (game.Pad.Move.y + 1) * 0.5f);
                    if (s.AimX != lastAimX || s.AimY != lastAimY)
                    {
                        lastAimX = s.AimX; lastAimY = s.AimY;
                        aimRt.anchoredPosition = new Vector2((float)s.AimX * w * 0.45f, (float)s.AimY * (hgt - 44));
                    }
                    if (meterTrack != null)
                    {
                        float mw = meterTrack.rect.width;
                        meterMarker.anchoredPosition = new Vector2((float)s.Power * mw, 0);
                        meterGreen.anchoredPosition = new Vector2((float)(StreetSoccer.SweetPower - 0.1) * mw, 0);
                        meterGreen.sizeDelta = new Vector2(0.2f * mw, 0);
                    }
                    if (s.Taken != shownTaken || s.Goals != shownGoals)
                    {
                        shownTaken = s.Taken; shownGoals = s.Goals;
                        keeperRt.anchoredPosition = new Vector2(s.Taken == 0 ? 0 : s.LastDive * 0.6f * w * 0.45f, 0);
                        ballRt.anchoredPosition = s.Taken == 0 ? new Vector2(0, -40) : new Vector2((float)s.AimX * w * 0.45f, (float)s.AimY * (hgt - 26));
                        liveText.text = s.Done ? $"{s.Goals} of {s.Taken} scored" : $"Kick {s.Taken + 1} of {StreetSoccer.Kicks}  ·  {s.Goals} scored";
                        liveButton?.SetLabel(s.Done ? "NEW ROUND" : "KICK");
                    }
                }
            }
            else if (Showing == Mode.Juggle && juggleTrack != null)
            {
                var j = game.CurrentJuggle;
                float hgt = juggleTrack.rect.height;
                juggleBall.anchoredPosition = new Vector2(0, 18 + (float)(j?.Height ?? 0) * (hgt - 60));
                int touches = j?.Touches ?? -1;
                if (touches != shownTouches && liveText != null)
                {
                    shownTouches = touches;
                    liveText.text = j == null ? "Dropped. TAP to go again." : $"{j.Touches} touches  ·  {j.Perfects} perfect";
                    liveButton?.SetLabel(j == null ? "AGAIN" : "TAP");
                }
            }
            else if (Showing == Mode.Clinic && callText != null)
            {
                var c = game.CurrentClinic;
                int call = c == null ? -1 : c.Index * 4 + Math.Max(0, c.Current);
                if (clinicBar != null) { var tr = (RectTransform)clinicBar.parent; float bw = tr.rect.width; float f = c == null ? 0 : (float)(1 - c.T / Clinic.CallSeconds); clinicBar.anchoredPosition = new Vector2(bw * f * 0.5f, 0); clinicBar.sizeDelta = new Vector2(bw * f, 0); }
                if (call != shownCall)
                {
                    shownCall = call;
                    callText.text = c == null ? "READY" : c.Done ? "DONE" : Clinic.CallNames[c.Current] + "!";
                    if (liveText != null) liveText.text = c == null ? "" : $"Pass {Math.Min(c.Index + 1, Clinic.Calls)} of {Clinic.Calls}  ·  {c.Score} right";
                    if (liveButton != null) liveButton.Enabled = c == null && Clinic.CanRun(game.Session.Progress.Round7.Hustle, game.Session.Progress.Life.Day);
                }
            }
        }

        void TickBanner(RideShift ride, bool jobActive)
        {
            bool on = ride != null && ride.Online && !jobActive && game.State == Bootstrap.Mode.Playing && !game.Indoors;
            if (banner.gameObject.activeSelf != on) banner.gameObject.SetActive(on);
            if (!on) { shownStage = (RideShift.Stage)(-1); return; }
            var st = ride.Now;
            int second = st == RideShift.Stage.Offered ? Mathf.CeilToInt((float)ride.Timer) : -1;
            if (st == shownStage && second == shownSecond && ride.Serial == shownSerial && ride.Totals.Rides == shownRides && ReferenceEquals(ride.Paused, shownPaused)) return;
            shownStage = st; shownSecond = second; shownSerial = ride.Serial; shownRides = ride.Totals.Rides; shownPaused = ride.Paused;
            var r = ride.Request;
            bool offered = st == RideShift.Stage.Offered;
            acceptButton.Active = offered;
            declineButton.Active = offered;
            double rating = game.Session.Progress.Round7.Hustle.DriverRating;
            switch (st)
            {
                case RideShift.Stage.Offered:
                    bannerText.text = $"<b>{Rideshare.AppName.ToUpperInvariant()} REQUEST</b> ({second}s)  {r.Rider}\n{r.PickupName} → {r.DropName} ({r.ToArea}) · {r.Km:0.00} km · {Ui.Credits(r.Fare)}{(r.Surge > 1 ? $" ×{r.Surge:0.0}" : "")}";
                    break;
                case RideShift.Stage.ToPickup:
                case RideShift.Stage.Boarding:
                    bannerText.text = $"<b>{Rideshare.AppName.ToUpperInvariant()}</b>  Pick up: {r.Rider}\nat {r.PickupName}. Stop beside them.";
                    break;
                case RideShift.Stage.Riding:
                    bannerText.text = $"<b>{Rideshare.AppName.ToUpperInvariant()}</b>  To {r.DropName}, {r.ToArea}\nExpected {r.Eta:0}s · smooth, no crashes, sensible speed";
                    break;
                case RideShift.Stage.Rated:
                    bannerText.text = $"<b>{new string('*', ride.LastStars)}</b>  {Rideshare.Explain(ride.LastNotes)}\nPaid {Ui.Credits(ride.LastFare - ride.LastFee + ride.LastTip)} (tip {Ui.Credits(ride.LastTip)}) · rating {rating:0.00}";
                    break;
                default:
                    bannerText.text = ride.Paused != null ? $"<b>{Rideshare.AppName.ToUpperInvariant()}</b> online, paused\n{ride.Paused}"
                        : $"<b>{Rideshare.AppName.ToUpperInvariant()}</b> online · rating {rating:0.00}\nWaiting for a request… {ride.Totals.Rides} rides this shift";
                    break;
            }
        }

        void TickGauge(OwnedVehicle car)
        {
            bool on = car != null && game.State == Bootstrap.Mode.Playing && !game.Frozen;
            if (gauge.gameObject.activeSelf != on) gauge.gameObject.SetActive(on);
            if (!on) return;
            float f = (float)car.Fuel;
            gaugeFill.fillAmount = f;
            int pct = Mathf.RoundToInt(f * 100);
            bool electric = Fuel.IsElectric(car.Model);
            if (pct == shownFuel && electric == shownElectric) return;
            shownFuel = pct; shownElectric = electric;
            gaugeFill.color = f <= 0 ? Ui.Danger : f < Fuel.Reserve ? Ui.Sunset : electric ? Ui.Teal : Ui.Gold;
            gaugeText.text = (electric ? "CHARGE " : "FUEL ") + pct + "%";
        }

        /// <summary>Round 10: the fuel gauge (the driving layout puts it in the dash).</summary>
        public RectTransform GaugeRt => gauge;

        /// <summary>The fuel gauge's text (the smoke test reads it).</summary>
        public string GaugeShown => gauge.gameObject.activeSelf ? gaugeText.text : null;
        public bool BannerShown => banner.gameObject.activeSelf;
    }

    /// <summary>A swipe on a panel: reports the drag from where it started (canvas pixels) when the finger lifts.</summary>
    public sealed class HustleSwipe : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public event Action<Vector2> Swiped;
        Vector2 start;
        public void OnBeginDrag(PointerEventData e) => start = e.position;
        public void OnDrag(PointerEventData e) { }
        public void OnEndDrag(PointerEventData e)
        {
            var d = e.position - start;
            float scale = transform.lossyScale.x > 0 ? 1f / transform.lossyScale.x : 1f;
            if (d.magnitude * scale > 30) Swiped?.Invoke(d * scale);
        }
    }
}
