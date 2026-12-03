using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 race UI: the challenge banner (RACE), the race prompt (meets, start lines), the race HUD (place, lap and
    /// gate, time, gap, stake; drift score; drag gear + revs and a big SHIFT; RESET and QUIT), the start lights, flash
    /// lines (GO!, CHECKPOINT, OVERTAKE...), the results card (place, time, what you earned, ladder move, the rival's word),
    /// the night meet sheet, the State Race phone call and the champion's banner. Live text only changes when the number
    /// it shows changes.
    /// </summary>
    public sealed class RacePanels
    {
        readonly Bootstrap game;
        readonly RectTransform root, sheetRoot;

        // Prompt.
        readonly RectTransform promptRt;
        readonly NeonButton promptButton;
        Action promptAction;
        public string PromptShown { get; private set; }

        // Challenge banner.
        readonly RectTransform banner;
        readonly Text bannerText;
        public string ChallengeShown { get; private set; }

        // Race HUD.
        readonly RectTransform hud;
        readonly Text placeText, lineText, timeText, gapText, stakeText;
        readonly RectTransform rpmBack;
        readonly Image rpmFill, rpmGreen;
        readonly NeonButton shiftButton, resetButton, quitButton;
        int shownPlace = -1, shownOf = -1, shownCp = -1, shownLap = -1, shownTenths = -1, shownGap = int.MinValue, shownDrift = -1, shownGear = -1;

        // Start lights and flash text.
        readonly RectTransform lights;
        readonly Image[] lamps = new Image[5];
        readonly Text flash;
        float flashLeft, lightsHold;

        // Results.
        readonly RectTransform results, resultsContent;
        public bool ResultsOpen { get; private set; }
        public string ResultsTitle { get; private set; }

        // Meet sheet.
        readonly RectTransform sheet, sheetContent;
        readonly Text sheetTitle, sheetMessage;
        public bool SheetOpen { get; private set; }

        // The call.
        readonly RectTransform call;
        readonly Text callText;
        readonly NeonButton answerButton, declineButton;
        int callStage;
        float ring;
        public bool CallShown => call.gameObject.activeSelf;
        public int CallStage => callStage;

        // Champion banner.
        readonly RectTransform crown;
        public bool CrownShown => crown.gameObject.activeSelf;

        public RacePanels(RectTransform hudRoot, RectTransform menus, Bootstrap game)
        {
            this.game = game;
            root = Ui.Rect("Racing", hudRoot);
            Ui.Stretch(root);

            promptRt = Ui.Rect("RacePrompt", root);
            Ui.Place(promptRt, new Vector2(0.5f, 0), new Vector2(0, 372), new Vector2(620, 84));
            promptButton = Ui.Button(promptRt, "", Ui.Magenta, () => promptAction?.Invoke(), 28, 84);
            Ui.Stretch(promptButton.Rt);
            promptRt.gameObject.SetActive(false);

            var b = Ui.Panel(root, "Challenge", Ui.Ink, Ui.Magenta, true);
            banner = b.rectTransform;
            Ui.Place(banner, new Vector2(0.5f, 1), new Vector2(0, -126), new Vector2(900, 128));
            bannerText = Ui.Label(banner, "", 23, Ui.Cream, TextAnchor.MiddleLeft, false);
            Ui.Stretch(bannerText.rectTransform, 20, 190, 8, 8);
            var accept = Ui.Button(banner, "RACE", Ui.Good, () => game.AcceptChallenge(), 30, 92);
            Ui.Place(accept.Rt, new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(160, 92));
            var hint = Ui.Label(banner, Loc.T("drive off to pass"), 16, Ui.Dim, TextAnchor.LowerRight, false);
            Ui.Place(hint.rectTransform, new Vector2(1, 0), new Vector2(-14, -22), new Vector2(240, 22));
            banner.gameObject.SetActive(false);

            // The race HUD, under the minimap.
            var h = Ui.Panel(root, "RaceHud", new Color(0.03f, 0.025f, 0.07f, 0.78f), Ui.Magenta, false);
            hud = h.rectTransform;
            // Round 11: beside the minimap, not under it - at 2622x1206 the old spot (26, -300) ran into the stick's zone
            // (RESET sat on the joystick's ring). Leaves room above for the champion's banner.
            Ui.Place(hud, new Vector2(0, 1), new Vector2(250, -70), new Vector2(320, 238));
            placeText = Ui.Label(hud, "", 52, Ui.Gold, TextAnchor.UpperLeft);
            Ui.Place(placeText.rectTransform, new Vector2(0, 1), new Vector2(16, -6), new Vector2(200, 64));
            timeText = Ui.Label(hud, "", 26, Ui.Cream, TextAnchor.UpperRight);
            Ui.Place(timeText.rectTransform, new Vector2(1, 1), new Vector2(-14, -12), new Vector2(150, 34));
            lineText = Ui.Label(hud, "", 22, Ui.Teal, TextAnchor.UpperLeft);
            Ui.Place(lineText.rectTransform, new Vector2(0, 1), new Vector2(16, -72), new Vector2(290, 30));
            gapText = Ui.Label(hud, "", 22, Ui.Cream, TextAnchor.UpperLeft, false);
            Ui.Place(gapText.rectTransform, new Vector2(0, 1), new Vector2(16, -102), new Vector2(300, 30));
            stakeText = Ui.Label(hud, "", 19, Ui.Dim, TextAnchor.UpperLeft, false);
            Ui.Place(stakeText.rectTransform, new Vector2(0, 1), new Vector2(16, -132), new Vector2(300, 28));
            rpmBack = Ui.Panel(hud, "Rpm", new Color(0, 0, 0, 0.6f), null, false).rectTransform;
            Ui.Place(rpmBack, new Vector2(0, 1), new Vector2(16, -166), new Vector2(288, 16));
            var green = Ui.Rect("Green", rpmBack);
            green.anchorMin = new Vector2((float)DragBox.PerfectLow, 0); green.anchorMax = new Vector2((float)DragBox.PerfectHigh, 1);
            green.offsetMin = green.offsetMax = Vector2.zero;
            rpmGreen = green.gameObject.AddComponent<Image>();
            rpmGreen.color = new Color(0.45f, 1f, 0.6f, 0.45f); rpmGreen.raycastTarget = false;
            var fill = Ui.Rect("Fill", rpmBack);
            Ui.Stretch(fill, 2, 2, 2, 2);
            rpmFill = fill.gameObject.AddComponent<Image>();
            rpmFill.sprite = Ui.Rounded; rpmFill.type = Image.Type.Filled; rpmFill.fillMethod = Image.FillMethod.Horizontal;
            rpmFill.color = Ui.Magenta; rpmFill.raycastTarget = false;
            resetButton = Ui.Button(hud, "RESET", Ui.Teal, () => game.RaceReset(), 20, 46);
            Ui.Place(resetButton.Rt, new Vector2(0, 0), new Vector2(16, 10), new Vector2(140, 46));
            quitButton = Ui.Button(hud, "QUIT", Ui.Danger, () => game.QuitRace(), 20, 46);
            Ui.Place(quitButton.Rt, new Vector2(1, 0), new Vector2(-16, 10), new Vector2(120, 46));
            shiftButton = Ui.Button(root, "SHIFT", Ui.Good, () => game.RaceShift(), 34, 110);
            Ui.Place(shiftButton.Rt, new Vector2(1, 0), new Vector2(-180, 430), new Vector2(230, 110));
            shiftButton.Active = false;
            hud.gameObject.SetActive(false);

            // Start lights.
            var lr = Ui.Panel(root, "Lights", new Color(0.02f, 0.02f, 0.04f, 0.85f), Ui.Cream, false);
            lights = lr.rectTransform;
            Ui.Place(lights, new Vector2(0.5f, 1), new Vector2(0, -230), new Vector2(430, 96));
            for (int i = 0; i < lamps.Length; i++)
            {
                var l = Ui.Rect("Lamp", lights);
                Ui.Place(l, new Vector2(0, 0.5f), new Vector2(22 + i * 80, 0), new Vector2(66, 66));
                lamps[i] = l.gameObject.AddComponent<Image>();
                lamps[i].sprite = Ui.Circle;
                lamps[i].raycastTarget = false;
            }
            lights.gameObject.SetActive(false);

            flash = Ui.Label(root, "", 64, Ui.Gold, TextAnchor.MiddleCenter);
            Ui.Place(flash.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(1200, 100));   // round 11: below the start lights, not on them
            flash.gameObject.SetActive(false);

            // The champion's banner, beside the minimap.
            var cr = Ui.Panel(root, "Crown", new Color(0.12f, 0.08f, 0.02f, 0.85f), Ui.Gold, false);
            crown = cr.rectTransform;
            Ui.Place(crown, new Vector2(0, 1), new Vector2(250, -24), new Vector2(330, 40));
            var ct = Ui.Label(crown, Loc.T("★ SOLARA'S BEST DRIVER"), 20, Ui.Gold, TextAnchor.MiddleCenter);
            Ui.Stretch(ct.rectTransform);
            crown.gameObject.SetActive(false);

            // The call: a phone card on the right.
            var cp = Ui.Panel(root, "Call", Ui.Ink, Ui.Good, true);
            call = cp.rectTransform;
            // Round 11: top centre - on the right it covered EXIT / NITRO of the driving cluster.
            Ui.Place(call, new Vector2(0.5f, 1), new Vector2(60, -110), new Vector2(560, 310));
            callText = Ui.Label(call, "", 23, Ui.Cream, TextAnchor.UpperLeft, false);
            Ui.Stretch(callText.rectTransform, 22, 22, 18, 100);
            answerButton = Ui.Button(call, "ANSWER", Ui.Good, () => CallButton(true), 26, 72);
            Ui.Place(answerButton.Rt, new Vector2(0, 0), new Vector2(22, 16), new Vector2(240, 72));
            declineButton = Ui.Button(call, "DECLINE", Ui.Danger, () => CallButton(false), 26, 72);
            Ui.Place(declineButton.Rt, new Vector2(1, 0), new Vector2(-22, 16), new Vector2(240, 72));
            call.gameObject.SetActive(false);

            // Sheets on the menu canvas: results and the meet.
            sheetRoot = Ui.Rect("RacingSheets", menus);
            Ui.Stretch(sheetRoot);
            var rp = Ui.Panel(sheetRoot, "Results", new Color(0.03f, 0.025f, 0.07f, 0.96f), Ui.Gold);
            results = rp.rectTransform;
            Ui.Place(results, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 660));
            var page = Ui.Rect("Page", results);
            Ui.Stretch(page, 24, 24, 20, 96);
            resultsContent = Ui.Scroll(page, 8, 4);
            var cont = Ui.Button(results, "CONTINUE", Ui.Good, () => game.CloseRaceResults(), 26, 70);
            Ui.Place(cont.Rt, new Vector2(1, 0), new Vector2(-24, 14), new Vector2(260, 70));
            var rec = Ui.Button(results, "RECORD", Ui.Violet, () => { game.CloseRaceResults(); game.OpenPhone(PhoneUI.App.Racing); }, 26, 70);
            Ui.Place(rec.Rt, new Vector2(0, 0), new Vector2(24, 14), new Vector2(220, 70));
            results.gameObject.SetActive(false);

            var sp = Ui.Panel(sheetRoot, "Meet", new Color(0.03f, 0.025f, 0.07f, 0.95f), Ui.Magenta);
            sheet = sp.rectTransform;
            Ui.Place(sheet, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(760, 720));
            var bar = Ui.Rect("Bar", sheet);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1);
            bar.sizeDelta = new Vector2(0, 76); bar.anchoredPosition = Vector2.zero;
            sheetTitle = Ui.Label(bar, "", 30, Ui.Magenta, TextAnchor.MiddleLeft);
            Ui.Stretch(sheetTitle.rectTransform, 24, 170, 0, 0);
            var close = Ui.Button(bar, "DONE", Ui.Cream, () => game.CloseMeetSheet(), 24, 60);
            Ui.Place(close.Rt, new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(150, 58));
            var sheetPage = Ui.Rect("Page", sheet);
            Ui.Stretch(sheetPage, 18, 18, 80, 60);
            sheetContent = Ui.Scroll(sheetPage, 12, 4);
            sheetMessage = Ui.Label(sheet, "", 21, Ui.Sunset, TextAnchor.MiddleCenter, false);
            Ui.Place(sheetMessage.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 8), new Vector2(720, 48));
            sheet.gameObject.SetActive(false);
        }

        public void HideAll()
        {
            ShowPrompt(null, null);
            ShowChallenge(null);
            ShowRace(false);
            HideResults();
            CloseSheet();
            HideCall();
        }

        // MARK: Prompt / banner / flash

        public void ShowPrompt(string label, Action action)
        {
            bool on = label != null && !game.Phone.IsOpen && !game.Pause.IsOpen && !SheetOpen && !ResultsOpen;
            if (promptRt.gameObject.activeSelf != on) promptRt.gameObject.SetActive(on);
            if (on && label != PromptShown) promptButton.Text.text = label;
            promptAction = on ? action : null;
            PromptShown = on ? label : null;
        }

        public void UsePrompt() => promptAction?.Invoke();

        public void ShowChallenge(string text)
        {
            bool on = text != null;
            if (banner.gameObject.activeSelf != on) banner.gameObject.SetActive(on);
            if (on) { bannerText.text = text; banner.SetAsLastSibling(); }
            ChallengeShown = text;
        }

        public string LastFlash { get; private set; }

        public void Flash(string text, Color colour, float seconds = 1.2f)
        {
            flash.text = text;
            flash.color = colour;
            flashLeft = seconds;
            LastFlash = text;
            if (!flash.gameObject.activeSelf) flash.gameObject.SetActive(true);
        }

        // MARK: Race HUD

        public void ShowRace(bool on)
        {
            if (hud.gameObject.activeSelf != on) hud.gameObject.SetActive(on);
            if (!on) { lights.gameObject.SetActive(false); shiftButton.Active = false; }
            shownPlace = shownOf = shownCp = shownLap = shownTenths = shownGear = shownDrift = -1;
            shownGap = int.MinValue;
        }

        public bool RaceHudShown => hud.gameObject.activeSelf;

        public void Tick(float dt)
        {
            if (flashLeft > 0)
            {
                flashLeft -= dt;   // round 11: the game clock (the editor smoke has no frame time)
                var c = flash.color; c.a = Mathf.Clamp01(flashLeft * 3f); flash.color = c;
                if (flashLeft <= 0) flash.gameObject.SetActive(false);
            }
            if (call.gameObject.activeSelf && callStage == 0)
            {
                ring += dt;
                float s = 1f + 0.03f * Mathf.Sin(ring * 18f) * (Mathf.Repeat(ring, 1.6f) < 0.8f ? 1f : 0f);
                call.localScale = new Vector3(s, s, 1);
            }
            bool champ = game.State == Bootstrap.Mode.Playing && game.RaceSave.Champion && !game.Phone.IsOpen;
            if (crown.gameObject.activeSelf != champ) crown.gameObject.SetActive(champ);

            var race = game.Race;
            if (race == null || !hud.gameObject.activeSelf) return;
            var def = race.Def;
            // Start lights: one red per second, then all green.
            bool showLights = race.Phase == RacePhase.Countdown || lightsHold > 0;
            if (race.Phase == RacePhase.Countdown) lightsHold = 1.2f; else lightsHold -= dt;
            if (lights.gameObject.activeSelf != showLights) lights.gameObject.SetActive(showLights);
            if (showLights)
            {
                bool go = race.Phase != RacePhase.Countdown;
                for (int i = 0; i < lamps.Length; i++)
                    lamps[i].color = go ? Ui.Good : i < race.Lights + 1 ? new Color(1f, 0.15f, 0.2f) : new Color(0.2f, 0.05f, 0.06f);
            }
            var me = race.Player;
            int of = race.RacersCount;
            int place = def.Kind == RaceKind.Escort ? 0 : me.Place;
            if (place != shownPlace || of != shownOf)
            {
                shownPlace = place; shownOf = of;
                placeText.text = def.Kind == RaceKind.Escort ? Loc.T("ESCORT") : Ordinal(place) + "<size=26>/" + of + "</size>";
                placeText.supportRichText = true;
            }
            int cp = me.NextCheckpoint, lap = race.PlayerLap;
            if (cp != shownCp || lap != shownLap)
            {
                shownCp = cp; shownLap = lap;
                int perLap = Math.Max(1, def.Route.Checkpoints.Count);
                lineText.text = def.Laps > 1 ? Loc.F("LAP {0}/{1}  ·  GATE {2}/{3}", lap, def.Laps, cp % perLap + 1, perLap)
                    : Loc.F("GATE {0}/{1}", Math.Min(cp + 1, def.TotalCheckpoints), def.TotalCheckpoints);
                stakeText.text = Bootstrap.StakeText(def);
            }
            int tenths = race.Phase == RacePhase.Countdown ? -(int)Math.Ceiling(race.CountdownLeft) : (int)(race.Clock * 10);
            if (tenths != shownTenths)
            {
                shownTenths = tenths;
                timeText.text = race.Phase == RacePhase.Countdown ? Math.Max(1, -tenths).ToString() : Clock(race.Clock);
            }
            if (def.Kind == RaceKind.Drift)
            {
                int score = (int)me.Score;
                if (score != shownDrift) { shownDrift = score; gapText.text = Loc.F("DRIFT {0:N0}  ×{1:0.0}", score, me.Drift.Combo); }
            }
            else if (def.Kind == RaceKind.Escort)
            {
                int away = (int)(race.ClientAway * 10);
                if (away != shownGap) { shownGap = away; gapText.text = race.ClientAway > 0 ? Loc.F("CATCH UP: {0:0}s", 30 - race.ClientAway) : Loc.T("Client safe"); }
            }
            else
            {
                int gap = (int)Math.Round(race.GapAhead() * 10);
                if (gap != shownGap)
                {
                    shownGap = gap;
                    gapText.text = place == 1 ? Loc.F("LEAD  {0:0.0} s", -gap / 10f) : Loc.F("GAP  +{0:0.0} s", gap / 10f);
                    gapText.color = place == 1 ? Ui.Good : Ui.Cream;
                }
            }
            bool drag = def.Kind == RaceKind.Drag && race.Phase == RacePhase.Racing;
            if (rpmBack.gameObject.activeSelf != (def.Kind == RaceKind.Drag)) rpmBack.gameObject.SetActive(def.Kind == RaceKind.Drag);
            shiftButton.Active = drag && game.State == Bootstrap.Mode.Playing;
            if (def.Kind == RaceKind.Drag)
            {
                var box = me.Box;
                double rpm = game.Arcade != null && game.Arcade.ManualGearbox ? game.Arcade.Core.RpmFraction : box.Rpm;
                rpmFill.fillAmount = (float)rpm;
                rpmFill.color = rpm >= DragBox.PerfectLow && rpm <= DragBox.PerfectHigh ? Ui.Good : rpm > DragBox.PerfectHigh ? Ui.Danger : Ui.Magenta;
                int gear = game.Arcade != null && game.Arcade.ManualGearbox ? game.Arcade.Core.Gear : box.Gear + 1;
                if (gear != shownGear) { shownGear = gear; shiftButton.SetLabel(Loc.F("SHIFT  ({0})", gear)); }
            }
        }

        static string Ordinal(int n)
        {
            if (n <= 0) return "-";
            int t = n % 100;
            string suf = t >= 11 && t <= 13 ? "th" : (n % 10) == 1 ? "st" : (n % 10) == 2 ? "nd" : (n % 10) == 3 ? "rd" : "th";
            return n + suf;
        }

        static string Clock(double s)
        {
            if (double.IsInfinity(s) || double.IsNaN(s)) return "--:--";
            int m = (int)(s / 60);
            return m + ":" + (s - m * 60).ToString("00.0");
        }

        // MARK: Results

        public void ShowResults(RaceSession race, RacePayout pay)
        {
            ResultsOpen = true;
            results.gameObject.SetActive(true);
            sheetRoot.SetAsLastSibling();
            Ui.Clear(resultsContent);
            resultsContent.anchoredPosition = Vector2.zero;
            var me = race.Player;
            bool dnf = me.Dnf || race.Phase != RacePhase.Finished;
            string title = race.Def.Kind == RaceKind.Escort ? Loc.T(dnf ? "JOB FAILED" : "DELIVERED")
                : dnf ? Loc.T("DID NOT FINISH") : pay.Title ? Loc.T("STATE CHAMPION") : Loc.F("{0} PLACE", Ordinal(me.Place).ToUpperInvariant());
            ResultsTitle = title;
            Ui.Heading(resultsContent, title, dnf ? Ui.Danger : me.Place == 1 ? Ui.Gold : Ui.Teal, 54);
            Ui.Body(resultsContent, race.Def.Name, 24, Ui.Cream);
            if (!dnf)
            {
                if (race.Def.ScoredByDrift) Ui.Fact(resultsContent, "Drift score", ((long)me.Score).ToString("N0"), Ui.Gold, 24);
                else Ui.Fact(resultsContent, "Time", Clock(me.FinishTime) + (me.Penalty > 0 ? Loc.F("  (incl. +{0:0} s)", me.Penalty) : ""), Ui.Cream, 24);
                if (pay.NewBest) Ui.Body(resultsContent, Loc.T("NEW PERSONAL BEST"), 22, Ui.Good);
            }
            else Ui.Body(resultsContent, race.EndReason ?? "", 22, Ui.Sunset);
            if (pay.Staked > 0) Ui.Fact(resultsContent, "Staked", "−" + Ui.Credits(pay.Staked), Ui.Dim, 22);
            if (pay.WagerWon > 0) Ui.Fact(resultsContent, "Wagers won", "+" + Ui.Credits(pay.WagerWon), Ui.Good, 22);
            if (pay.PurseShare > 0) Ui.Fact(resultsContent, "Purse", "+" + Ui.Credits(pay.PurseShare), Ui.Good, 22);
            if (pay.SponsorPay > 0) Ui.Fact(resultsContent, "Sponsor", "+" + Ui.Credits(pay.SponsorPay), Ui.Good, 22);
            if (pay.SponsorNote != null) Ui.Body(resultsContent, pay.SponsorNote, 20, pay.SponsorMissed ? Ui.Sunset : Ui.Good);
            if (pay.EscortPay > 0) Ui.Fact(resultsContent, "Escort fee", "+" + Ui.Credits(pay.EscortPay), Ui.Good, 22);
            Ui.Fact(resultsContent, "Net", Ui.Signed(pay.Net), pay.Net >= 0 ? Ui.Good : Ui.Danger, 26);
            var region = RaceRegions.All[Mathf.Clamp(race.Def.Region, 0, RaceRegions.All.Length - 1)];
            if (race.Def.Kind != RaceKind.Escort)
            {
                Ui.Fact(resultsContent, "Ladder points", Ui.Signed(pay.PointsDelta), pay.PointsDelta >= 0 ? Ui.Good : Ui.Sunset, 22);
                Ui.Fact(resultsContent, Loc.F("{0} ladder", region.Name), pay.RegionRankAfter < pay.RegionRankBefore
                    ? Loc.F("#{0} → #{1}", pay.RegionRankBefore, pay.RegionRankAfter) : "#" + pay.RegionRankAfter, Ui.Cream, 22);
            }
            // Everyone's place.
            for (int i = 0; i < race.Order.Length; i++)
            {
                var e = race.Entrants[race.Order[i]];
                if (e.IsClient || e.IsChaser) continue;
                string v = e.Dnf ? Loc.T("DNF") : race.Def.ScoredByDrift ? ((long)e.ProjectedScore).ToString("N0") : Clock(e.ResultTime);
                Ui.Fact(resultsContent, Ordinal(e.Place) + "  " + (e.IsPlayer ? Loc.T("You") : e.Profile.Display), v, e.IsPlayer ? Ui.Gold : Ui.Dim, 20);
            }
            foreach (var l in pay.Lines) Ui.Body(resultsContent, l, 21, Ui.Violet);
        }

        public void HideResults()
        {
            ResultsOpen = false;
            results.gameObject.SetActive(false);
        }

        // MARK: Meet sheet

        public void OpenMeet()
        {
            var a = game.MeetAnchor;
            if (a == null) return;
            SheetOpen = true;
            sheet.gameObject.SetActive(true);
            sheetRoot.SetAsLastSibling();
            sheetTitle.text = a.Value.Name;
            sheetMessage.text = "";
            BuildMeet(a.Value);
        }

        public void CloseSheet()
        {
            SheetOpen = false;
            sheet.gameObject.SetActive(false);
        }

        RectTransform Card(Color rim)
        {
            var c = Ui.Panel(sheetContent, "Card", Ui.Card, rim);
            Ui.Column(c.rectTransform, 8, 16);
            return c.rectTransform;
        }

        void BuildMeet(StateAnchor a)
        {
            Ui.Clear(sheetContent);
            sheetContent.anchoredPosition = Vector2.zero;
            var rec = game.RaceSave;
            var region = RaceRegions.ForName(a.Region);
            var top = Card(Ui.Magenta);
            Ui.Heading(top, Loc.F("{0} meet", region.Name), Ui.Magenta, 28);
            Ui.Body(top, Loc.F("Ladder: #{0} of {1}  ·  {2} pts  ·  {3}", RaceStakes.RegionRank(rec, region.Index), RaceRoster.PerRegion + 1,
                rec.PointsIn(region.Index), Ui.Credits(game.Session.Progress.Credits)), 20, Ui.Cream);
            Ui.Body(top, Loc.T("Entry ¢200. Wagers are in-game cash only. Win, place, or show: the purse pays the top three."), 18, Ui.Dim);
            var field = game.MeetField(3);
            var names = new System.Text.StringBuilder();
            foreach (var r in field) { if (names.Length > 0) names.Append(", "); names.Append(r.Handle).Append(" (").Append(r.Spec.DisplayName).Append(")"); }
            Ui.Body(top, Loc.F("Tonight: {0}", names.ToString()), 19, Ui.Teal);

            foreach (var kind in game.MeetKinds)
            {
                var c = Card(Ui.Teal);
                Ui.Heading(c, Loc.T(RacePlanner.KindName(kind)), Ui.Teal, 26);
                Ui.Body(c, Loc.T(KindBlurb(kind)), 19, Ui.Cream);
                var row = Ui.Row(c, 58, 10).transform;
                var k = kind;
                var cash = Ui.Button(row, "FOR CASH", Ui.Gold, () => Start(k, RaceStake.Cash), 20, 56);
                Ui.Size(cash.Rt, 56, 200);
                var ladder = Ui.Button(row, "FOR THE LADDER", Ui.Violet, () => Start(k, RaceStake.Status), 20, 56);
                Ui.Size(ladder.Rt, 56, 250);
                var fun = Ui.Button(row, "FUN", Ui.Cream, () => Start(k, RaceStake.Fun), 20, 56);
                Ui.Size(fun.Rt, 56, 130);
            }

            // Side missions starting here, and the State Race if Rae called.
            var meets = StateAnchors.All(AnchorKind.RaceMeet);
            foreach (var o in RaceStakes.Board(rec, CityDay(), meets.Count))
            {
                var c = Card(Ui.Gold);
                Ui.Heading(c, o.Title, Ui.Gold, 24);
                Ui.Body(c, o.Detail, 19, Ui.Cream);
                Ui.Fact(c, "Pays", Ui.Credits(o.Pay) + (o.Kind == SideRaceKind.Grudge ? Loc.T(" (stakes included)") : ""), Ui.Good, 21);
                var offer = o;
                string where = meets[Mathf.Clamp(o.Meet, 0, meets.Count - 1)].Name;
                Ui.Button(c, o.Meet == game.MeetShown ? "START" : Loc.F("GPS TO {0}", where.ToUpperInvariant()), Ui.Gold, () => { game.StartSide(offer); }, 20, 54);
            }
        }

        int CityDay() => (int)(game.Session.Progress.PlaytimeSeconds / (13f * 60f));

        void Start(RaceKind k, RaceStake stake)
        {
            sheetMessage.text = Loc.T("Planning the route...");
            if (!game.StartMeetRace(k, stake)) sheetMessage.text = Loc.T("Couldn't start that one.");
        }

        static string KindBlurb(RaceKind k)
        {
            switch (k)
            {
                case RaceKind.Sprint: return "Point to point through town. Gates every few hundred metres; miss one and it's +5 s.";
                case RaceKind.Circuit: return "Two laps of a loop through the streets.";
                case RaceKind.Highway: return "Onto the freeway and flat out. Traffic stays on; near misses fill your nitro. Patrols notice.";
                case RaceKind.Drag: return "A straight quarter mile. Launch on GREEN, SHIFT in the green band.";
                case RaceKind.Drift: return "Scored, not timed: angle, speed and holding the line. Link slides for the multiplier.";
                case RaceKind.MountainPass: return "The pass road through the Grizzly Mountains. Hairpins, drops, no barriers worth trusting.";
                case RaceKind.CoastRun: return "The Coastline Highway at full speed. Your time goes to the coast-run board.";
            }
            return "";
        }

        // MARK: The call

        public void ShowCall(bool champion)
        {
            callStage = 0;
            ring = 0;
            call.gameObject.SetActive(true);
            call.SetAsLastSibling();
            callText.text = Loc.T("INCOMING CALL") + "\n<size=30><b>Rae Castellan</b></size>\n" + Loc.T("Solara Street Circuit");
            callText.supportRichText = true;
            answerButton.SetLabel("ANSWER");
            declineButton.SetLabel("DECLINE");
            _ = champion;
        }

        void CallButton(bool yes)
        {
            if (callStage == 0)
            {
                if (!yes) { game.AnswerCall(false); return; }
                callStage = 1;
                call.localScale = Vector3.one;
                bool champ = game.RaceSave.Champion;
                callText.text = champ
                    ? Loc.T("\"Rae again. Champions don't get to rest: the best of every region wants your title. State Race, from Pier 9, over the Tidegate and up the Grizzly Pass. Defend it?\"")
                    : Loc.T("\"Rae Castellan, Solara Street Circuit. Your driving record crossed my desk: you're top of the board. The State Race runs from Pier 9, across the bay, through the valley and over the Grizzly Pass. The best driver in every region will be on the grid. Win it and you're Solara's Best Driver. In?\"");
                answerButton.SetLabel("I'M IN");
                declineButton.SetLabel("NOT NOW");
                return;
            }
            game.AnswerCall(yes);
        }

        public void HideCall()
        {
            call.gameObject.SetActive(false);
            call.localScale = Vector3.one;
            callStage = 0;
        }

        /// <summary>Smoke: the call's buttons.</summary>
        public void ScriptCall(bool yes) => CallButton(yes);
    }
}
