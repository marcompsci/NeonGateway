using System.Collections.Generic;
using System.Text;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 loot on screen: the place prompt, a banner for finds, a HUD line (side job and its clock, the alarm
    /// countdown, what you're carrying) and the sheets - a clue close-up (the same picture as the prop in the room, big,
    /// with a typed copy under it), the safe (a keypad for numbers, letter wheels for a word; a haptic tick on every
    /// press, a thud when it opens, the alarm after three wrong tries), keep-or-sell for a delivered stolen car (both
    /// prices side by side, your cash, and your other cars to sell), the junkyard, the impound lot, the fence and your
    /// stash at home. Labels are only rewritten when their text changes.
    /// </summary>
    public sealed class LootPanels
    {
        public enum Sheet { None, Clue, Safe, KeepSell, Junkyard, Impound, Fence, Home }

        readonly Bootstrap game;
        readonly RectTransform root, sheet, content, promptRt;
        readonly Text title, message, banner, line, roomName;
        readonly NeonButton promptButton, closeButton;
        float bannerLeft;
        string lineShown;
        public Sheet Open { get; private set; }
        public bool IsOpen => Open != Sheet.None;
        public string PromptShown { get; private set; }
        public string BannerText => banner.text;
        public string LastMessage => message.text;
        public string LineShown => lineShown;

        // The safe being worked.
        SafeDef safe;
        bool safeIsVault;
        readonly StringBuilder entry = new StringBuilder(8);
        char[] wheels;
        Text codeText, triesText;
        public SafeTry? LastTry { get; private set; }
        public string Entry => entry.ToString();
        int yardOpen;
        StoreResult? lastStore;

        public LootPanels(RectTransform parent, Bootstrap game)
        {
            this.game = game;
            root = Ui.Rect("Loot9", parent);
            Ui.Stretch(root);

            promptRt = Ui.Rect("LootPrompt", root);
            Ui.Place(promptRt, new Vector2(0.5f, 0), new Vector2(0, 300), new Vector2(600, 76));
            promptButton = Ui.Button(promptRt, "", Ui.Gold, () => game.UseLootPrompt(), 26, 76);
            Ui.Stretch(promptButton.Rt);
            promptRt.gameObject.SetActive(false);

            banner = Ui.Label(root, "", 40, Ui.Gold, TextAnchor.MiddleCenter);
            banner.rectTransform.anchorMin = banner.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            banner.rectTransform.pivot = new Vector2(0.5f, 1f);
            banner.rectTransform.sizeDelta = new Vector2(1500, 130);
            banner.rectTransform.anchoredPosition = new Vector2(0, -250);
            banner.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(3, -3);

            line = Ui.Label(root, "", 26, Ui.Cream, TextAnchor.MiddleCenter);
            line.rectTransform.anchorMin = line.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            line.rectTransform.pivot = new Vector2(0.5f, 1f);
            line.rectTransform.sizeDelta = new Vector2(1300, 44);
            line.rectTransform.anchoredPosition = new Vector2(0, -190);
            line.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);

            roomName = Ui.Label(root, "", 28, Ui.Cream, TextAnchor.UpperLeft);
            roomName.rectTransform.anchorMin = roomName.rectTransform.anchorMax = new Vector2(0f, 1f);
            roomName.rectTransform.pivot = new Vector2(0f, 1f);
            roomName.rectTransform.sizeDelta = new Vector2(900, 90);
            roomName.rectTransform.anchoredPosition = new Vector2(40, -30);
            roomName.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);

            var body = Ui.Panel(root, "LootSheet", new Color(0.03f, 0.025f, 0.07f, 0.95f), Ui.Gold);
            sheet = body.rectTransform;
            Ui.Place(sheet, new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(1180, 760));
            var bar = Ui.Rect("Bar", sheet);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1);
            bar.sizeDelta = new Vector2(0, 76); bar.anchoredPosition = Vector2.zero;
            title = Ui.Label(bar, "", 30, Ui.Cream, TextAnchor.MiddleLeft);
            Ui.Stretch(title.rectTransform, 24, 190, 0, 0);
            closeButton = Ui.Button(bar, "DONE", Ui.Magenta, CloseSheet, 24, 60);
            Ui.Place(closeButton.Rt, new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(170, 58));
            var page = Ui.Rect("Page", sheet);
            Ui.Stretch(page, 18, 18, 80, 64);
            content = Ui.Scroll(page, 12, 4);
            message = Ui.Label(sheet, "", 22, Ui.Sunset, TextAnchor.MiddleCenter, false);
            message.rectTransform.anchorMin = new Vector2(0, 0); message.rectTransform.anchorMax = new Vector2(1, 0);
            message.rectTransform.pivot = new Vector2(0.5f, 0);
            message.rectTransform.sizeDelta = new Vector2(-30, 58);
            message.rectTransform.anchoredPosition = new Vector2(0, 4);
            sheet.gameObject.SetActive(false);
        }

        // MARK: Prompt, banner, line

        public void ShowPrompt(string label)
        {
            bool on = label != null && !IsOpen && !game.Phone.IsOpen && !game.Pause.IsOpen;
            if (promptRt.gameObject.activeSelf != on) promptRt.gameObject.SetActive(on);
            if (on && !ReferenceEquals(label, PromptShown)) { promptButton.SetLabel(label); root.SetAsLastSibling(); }   // SetLabel: Loc.T
            PromptShown = on ? label : null;
        }

        public void Banner(string text, Color colour, float seconds = 3.5f)
        {
            banner.text = Loc.Toast(text ?? "");   // round 11: translated (exact or templated entry)
            banner.color = colour;
            bannerLeft = seconds;
            root.SetAsLastSibling();
        }

        public void Line(string text)
        {
            if (ReferenceEquals(text, lineShown)) return;
            lineShown = text;
            line.text = Loc.Toast(text ?? "");   // round 11: once per change, not per frame
        }

        int alarmSecs = -1; string alarmText;
        public string AlarmLine(int secs)
        {
            if (secs != alarmSecs) { alarmSecs = secs; alarmText = Loc.F("ALARM! Police in {0} s - get out with what you've got", secs); }
            return alarmText;
        }

        string sideLeg; int sideSecs = -2; string sideText;
        public string SideLine(string leg, int secs)
        {
            if (!ReferenceEquals(leg, sideLeg) || secs != sideSecs) { sideLeg = leg; sideSecs = secs; sideText = secs >= 0 ? Loc.F("SIDE JOB: {0}  ·  {1}:{2:00}", Loc.Toast(leg), secs / 60, secs % 60) : Loc.F("SIDE JOB: {0}", Loc.Toast(leg)); }
            return sideText;
        }

        int carryValue = -1, carryCount = -1; string carryText;
        public string CarryLine(int value, int count)
        {
            if (value != carryValue || count != carryCount) { carryValue = value; carryCount = count; carryText = Loc.F("CARRYING {0} ({1}) - only yours once it's stored at home", Ui.Credits(value), count); }
            return carryText;
        }

        public string TowLine() => Loc.T("TOWING A WRECK: take it to one of your homes");

        public void Tick(float dt)
        {
            if (bannerLeft > 0f)
            {
                bannerLeft -= dt;
                var c = banner.color;
                c.a = Mathf.Clamp01(bannerLeft / 0.6f);
                banner.color = c;
                if (bannerLeft <= 0f) banner.text = "";
            }
        }

        public void EnterRoom(string name)
        {
            roomName.text = name.ToUpperInvariant() + "\n<size=20>" + Loc.T("Walk around. Clues, a safe, and cash that glows when you're close and looking.") + "</size>";
            ShowPrompt(null);
        }

        public void LeaveRoom()
        {
            roomName.text = "";
            CloseSheet();
        }

        // MARK: Sheets

        RectTransform Card(Color rim)
        {
            var c = Ui.Panel(content, "Card", Ui.Card, rim);
            Ui.Column(c.rectTransform, 8, 16);
            return c.rectTransform;
        }

        void Begin(Sheet kind, string heading, Color rim)
        {
            Open = kind;
            sheet.gameObject.SetActive(true);
            sheet.GetComponent<Image>().color = new Color(0.03f, 0.025f, 0.07f, 0.95f);
            title.text = Loc.Toast(heading);
            title.color = rim;
            Ui.Clear(content);
            content.anchoredPosition = Vector2.zero;
            ShowPrompt(null);
            root.SetAsLastSibling();
        }

        public void Say(string s) => message.text = Loc.Toast(s ?? "");

        public void CloseSheet()
        {
            if (Open == Sheet.None) return;
            Open = Sheet.None;
            safe = null;
            sheet.gameObject.SetActive(false);
            message.text = "";
        }

        // MARK: Clue close-up

        public void OpenClue(SafeDef s, Texture2D tex)
        {
            Begin(Sheet.Clue, s.ClueTitle.ToUpperInvariant(), Ui.Gold);
            message.text = "";
            var row = Ui.Row(content, 470, 24, TextAnchor.UpperLeft);
            var pic = Ui.Rect("Clue", row.transform);
            Ui.Size(pic, 460, 460, 0);
            var raw = pic.gameObject.AddComponent<RawImage>();
            raw.texture = tex;
            var words = Ui.Rect("Words", row.transform);
            Ui.Column(words, 10, 6);
            Ui.Size(words, 460, -1, 1);
            Ui.Heading(words, "You read:", Ui.Dim, 24);
            if (s.Clue == ClueKind.Calendar)
            {
                Ui.Body(words, s.ClueLines[0] + " - three days ringed in red ink:".Replace("three", s.Circled.Length == 2 ? "two" : "three"), 26, Ui.Cream);
                Ui.Heading(words, string.Join("   ", System.Array.ConvertAll(s.Circled, d => d.ToString())), Ui.Danger, 44);
                Ui.Body(words, "Circled dates, in calendar order, often make a combination.", 22);
            }
            else
                foreach (var l in s.ClueLines) Ui.Body(words, l, l.Replace(" ", "") == s.Code ? 40 : 26, l.Replace(" ", "") == s.Code ? Ui.Gold : Ui.Cream);
            Ui.Body(words, s.IsWord ? "The safe here has a letter dial." : Loc.F("The safe here takes {0} digits.", s.Length), 22);
        }

        // MARK: The safe

        public void OpenSafe(SafeDef s, bool vault)
        {
            safe = s;
            safeIsVault = vault;
            entry.Clear();
            LastTry = null;
            wheels = s.IsWord ? new string('A', s.Length).ToCharArray() : null;
            BuildSafe();
        }

        void BuildSafe()
        {
            var s = safe;
            Begin(Sheet.Safe, safeIsVault ? "THE VAULT" : s.IsWord ? "LETTER-DIAL SAFE" : Loc.F("{0}-DIGIT SAFE", s.Length), Ui.Teal);
            var top = Card(Ui.Teal);
            codeText = Ui.Label(top, "", 64, Ui.Gold, TextAnchor.MiddleCenter);
            Ui.Size(codeText, 84);
            triesText = Ui.Label(top, "", 22, Ui.Dim, TextAnchor.MiddleCenter, false);
            Ui.Size(triesText, 34);
            if (s.IsWord)
            {
                var rowUp = Ui.Row(content, 70, 10, TextAnchor.MiddleCenter);
                var rowDn = Ui.Row(content, 70, 10, TextAnchor.MiddleCenter);
                for (int i = 0; i < s.Length; i++)
                {
                    int k = i;
                    Ui.Size(Ui.Button(rowUp.transform, "▲", Ui.Teal, () => Spin(k, 1), 28, 66).Rt, 66, 110, 0);
                    Ui.Size(Ui.Button(rowDn.transform, "▼", Ui.Teal, () => Spin(k, -1), 28, 66).Rt, 66, 110, 0);
                }
            }
            else
            {
                string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "CLEAR", "0", "◄" };
                for (int r = 0; r < 4; r++)
                {
                    var row = Ui.Row(content, 72, 10, TextAnchor.MiddleCenter);
                    for (int c = 0; c < 3; c++)
                    {
                        string key = keys[r * 3 + c];
                        Ui.Size(Ui.Button(row.transform, key, key.Length == 1 && char.IsDigit(key[0]) ? Ui.Teal : Ui.Dim, () => Key(key), 30, 68).Rt, 68, 220, 0);
                    }
                }
            }
            var go = Ui.Row(content, 76, 10, TextAnchor.MiddleCenter);
            Ui.Size(Ui.Button(go.transform, "OPEN", Ui.Gold, () => Enter(), 30, 72).Rt, 72, 420, 0);
            RefreshSafe();
        }

        void RefreshSafe()
        {
            if (safe == null) return;
            if (safe.IsWord) codeText.text = string.Join(" ", System.Array.ConvertAll(wheels, ch => ch.ToString()));
            else
            {
                var sb = new StringBuilder();
                for (int i = 0; i < safe.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(i < entry.Length ? entry[i] : '_'); }
                codeText.text = sb.ToString();
            }
            int tries = Safes.Tries(game.Loot9, safe);
            triesText.text = game.AlarmRunning ? Loc.T("The alarm is ringing: police are on the way.") : tries == 0 ? Loc.T("Three wrong tries trip the alarm.") : Loc.F("Wrong tries: {0} of {1} before the alarm.", tries, Safes.TriesBeforeAlarm - 1);
        }

        /// <summary>A keypad press (digits, CLEAR or ◄).</summary>
        public void Key(string key)
        {
            if (safe == null) return;
            Haptics.Selection();
            game.Audio.MenuCue(Cue.UiClick);
            if (key == "CLEAR") entry.Clear();
            else if (key == "◄") { if (entry.Length > 0) entry.Length--; }
            else if (entry.Length < safe.Length) entry.Append(key);
            RefreshSafe();
        }

        /// <summary>A letter wheel turned one notch.</summary>
        public void Spin(int wheel, int dir)
        {
            if (safe == null || wheels == null || wheel < 0 || wheel >= wheels.Length) return;
            Haptics.Selection();
            game.Audio.MenuCue(Cue.UiClick);
            int c = wheels[wheel] - 'A';
            c = ((c + dir) % 26 + 26) % 26;
            wheels[wheel] = (char)('A' + c);
            RefreshSafe();
        }

        /// <summary>Sets the letter wheels (the smoke test, or a fast spin).</summary>
        public void SetWheels(string word)
        {
            if (wheels == null) return;
            for (int i = 0; i < wheels.Length && i < word.Length; i++)
            {
                int steps = ((char.ToUpperInvariant(word[i]) - wheels[i]) % 26 + 26) % 26;
                for (int k = 0; k < steps; k++) Spin(i, 1);
            }
        }

        public SafeTry Enter()
        {
            if (safe == null) return SafeTry.Invalid;
            string code = safe.IsWord ? new string(wheels) : entry.ToString();
            var r = game.TrySafe(safe, code, safeIsVault);
            LastTry = r;
            switch (r)
            {
                case SafeTry.Opened: CloseSheet(); break;
                case SafeTry.Wrong: message.text = "Wrong. The dial resets."; entry.Clear(); break;
                case SafeTry.Alarm: message.text = "WRONG AGAIN: the alarm is ringing. Police in " + Safes.AlarmDelay + " s."; entry.Clear(); break;
                case SafeTry.Invalid: message.text = safe.IsWord ? Loc.T("Set every wheel.") : Loc.F("It takes {0} digits.", safe.Length); break;
                default: message.text = "It's already open."; break;
            }
            if (Open == Sheet.Safe) RefreshSafe();
            return r;
        }

        // MARK: Keep or sell (phase 25)

        public void OpenKeepSell()
        {
            var p = game.Session.Progress;
            var s = game.Loot9;
            if (!(s.CarriedCar is StolenCar car)) { CloseSheet(); return; }
            var q = CarDeals.QuoteFor(s.Seed, car.Model, car.Source);
            Begin(Sheet.KeepSell, Loc.F("STOLEN: {0}", car.Model.Spec().DisplayName.ToUpperInvariant()), Ui.Gold);
            var top = Card(Ui.Gold);
            Ui.Fact(top, "What it's worth", Ui.Credits(q.Value), Ui.Cream, 26);
            Ui.Fact(top, "Your cash", Ui.Credits(p.Credits), Ui.Gold, 26);
            Ui.Fact(top, "Garage", $"{p.Garage.Count}/{GarageRules.SlotsFor(p)}", p.Garage.Count >= GarageRules.SlotsFor(p) ? Ui.Danger : Ui.Cream, 24);
            var row = Ui.Row(content, 250, 16, TextAnchor.UpperCenter);
            var sell = Ui.Panel(row.transform, "Sell", Ui.Card, Ui.Sunset);
            Ui.Column(sell.rectTransform, 8, 14);
            Ui.Size(sell, 250, -1, 1);
            Ui.Heading(sell.rectTransform, "SELL IT (chop shop)", Ui.Sunset, 26);
            Ui.Heading(sell.rectTransform, "+" + Ui.Credits(q.Sell), Ui.Sunset, 44);
            Ui.Body(sell.rectTransform, Loc.F("{0}% of its value, cash now.", q.SellPct), 20);
            Ui.Button(sell.rectTransform, "SELL", Ui.Sunset, () => { Say(game.SellStolenCar()); if (game.Loot9.CarriedCar == null) CloseSheet(); }, 26, 62);
            var keep = Ui.Panel(row.transform, "Keep", Ui.Card, Ui.Teal);
            Ui.Column(keep.rectTransform, 8, 14);
            Ui.Size(keep, 250, -1, 1);
            Ui.Heading(keep.rectTransform, "KEEP IT (papers & plates)", Ui.Teal, 26);
            Ui.Heading(keep.rectTransform, "−" + Ui.Credits(q.Keep), Ui.Teal, 44);
            Ui.Body(keep.rectTransform, Loc.F("{0}% of its value. Keeping costs {1} more than selling pays.", q.KeepPct, Ui.Credits(q.Gap)), 20);
            Ui.Button(keep.rectTransform, "KEEP", Ui.Teal, () => { var r = game.KeepStolenCar(); if (game.Loot9.CarriedCar == null) { CloseSheet(); Banner(r, Ui.Teal); } else { OpenKeepSell(); Say(r); } }, 26, 62);
            int shortBy = CarDeals.Shortfall(p, s);
            if (shortBy > 0 || p.Garage.Count >= GarageRules.SlotsFor(p))
            {
                var more = Card(Ui.Dim);
                Ui.Heading(more, shortBy > 0 ? Loc.F("Short by {0}: sell one of yours?", Ui.Credits(shortBy)) : "Garage full: sell one of yours?", Ui.Cream, 24);
                for (int i = 1; i < p.Garage.Count; i++)
                {
                    int slot = i;
                    var m = p.Garage[i].Model;
                    Ui.Button(more, Loc.F("SELL YOUR {0}  +{1}", m.Spec().DisplayName.ToUpperInvariant(), Ui.Credits(GarageRules.ResaleValue(m))), Ui.Dim, () => { var r = game.SellOwnCar(slot); OpenKeepSell(); Say(r); }, 22, 56);
                }
                if (p.Garage.Count <= 1) Ui.Body(more, "Only your starter car in the garage (it can't be sold).", 20);
            }
        }

        // MARK: Junkyard (phase 26)

        public void OpenJunkyard(int yard)
        {
            yardOpen = yard;
            var p = game.Session.Progress;
            var s = game.Loot9;
            var a = StateAnchors.Get(AnchorKind.Junkyard, yard);
            Begin(Sheet.Junkyard, a.Name.ToUpperInvariant(), Ui.Sunset);
            var top = Card(Ui.Sunset);
            Ui.Body(top, "Wrecks to tow home and rebuild (frame, engine, body, paint - parts plus garage time), parts at yard prices, and the chop crew.", 21, Ui.Cream);
            Ui.Fact(top, "Your cash", Ui.Credits(p.Credits), Ui.Gold, 22);
            foreach (var w in game.WrecksAt(yard))
            {
                var wreck = w;
                bool bought = Junkyards.Bought(s, w.Id);
                var c = Card(bought ? Ui.Dim : Ui.Sunset);
                Ui.Heading(c, Loc.F("{0} wreck", w.Model.Spec().DisplayName), Ui.Cream, 26);
                int parts = 0;
                for (int st = 0; st < 4; st++) parts += Junkyards.PartsCost(w.Model, (RebuildStage)st);
                Ui.Body(c, Loc.F("Wreck {0} + parts {1} → rebuilt worth {2} (profit {3}).", Ui.Credits(w.Price), Ui.Credits(parts), Ui.Credits(w.RebuiltValue), Ui.Credits(w.RebuiltValue - w.Price - parts)), 20);
                RebuildProject proj = null;
                foreach (var r in s.Rebuilds) if (r.Id == w.Id) proj = r;
                if (proj == null) Ui.Button(c, Loc.F("BUY THE WRECK  {0}", Ui.Credits(w.Price)), Ui.Sunset, () => { Say(game.BuyWreck(wreck)); OpenJunkyard(yardOpen); }, 22, 58);
                else if (!proj.AtHome) Ui.Button(c, "TOW IT HOME", Ui.Teal, () => { var r = game.StartTow(wreck.Id, yardOpen); if (r != null) Say(r); }, 22, 58);
                else Ui.Body(c, "In your garage.", 20, Ui.Teal);
            }
            ProjectsCard(false);
            if (s.CarriedCar != null)
            {
                var c = Card(Ui.Magenta);
                Ui.Body(c, "The chop crew can take your stolen car here too.", 20);
                Ui.Button(c, "KEEP OR SELL IT", Ui.Magenta, OpenKeepSell, 22, 58);
            }
        }

        void ProjectsCard(bool phone)
        {
            var s = game.Loot9;
            var now = game.Session.Now;
            foreach (var r in s.Rebuilds)
            {
                if (!r.AtHome) continue;
                var proj = r;
                var c = Card(Ui.Teal);
                Ui.Heading(c, Loc.F("Rebuild: {0}  ·  {1}", r.Model.Spec().DisplayName, Loc.T(Junkyards.StageName(r.Stage))), Ui.Teal, 24);
                Ui.Body(c, Loc.F("Spent {0} · sells for {1} · profit {2}", Ui.Credits(r.Spent), Ui.Credits(Junkyards.RebuiltValue(r.Model)), Ui.Credits(Junkyards.Profit(r))), 20);
                if (r.Stage == RebuildStage.Done)
                {
                    var row = Ui.Row(c, 60, 10);
                    Ui.Size(Ui.Button(row.transform, "SELL IT", Ui.Gold, () => { Say(game.FinishRebuild(proj, false)); Reopen(); }, 22, 56).Rt, -1, -1, 1);
                    Ui.Size(Ui.Button(row.transform, "KEEP IT", Ui.Teal, () => { Say(game.FinishRebuild(proj, true)); Reopen(); }, 22, 56).Rt, -1, -1, 1);
                }
                else if (r.Working) Ui.Body(c, Loc.F("Crew working: {0} min left.", Mathf.CeilToInt((float)Junkyards.Left(r, now) / 60f)), 20, Ui.Cream);
                else
                {
                    bool delivered = phone || Open != Sheet.Junkyard;
                    int cost = Junkyards.PartsCost(r.Model, r.Stage, delivered);
                    Ui.Button(c, Loc.T(Junkyards.PartsName(r.Stage).ToUpperInvariant()) + "  " + Ui.Credits(cost) + (delivered ? Loc.T(" (delivered)") : ""), Ui.Teal,
                              () => { Say(game.StartRebuildStage(proj, delivered)); Reopen(); }, 21, 56);
                }
            }
        }

        void Reopen()
        {
            var said = message.text;
            if (Open == Sheet.Junkyard) OpenJunkyard(yardOpen);
            else if (Open == Sheet.Home) OpenHome(null);
            message.text = said;
        }

        // MARK: Impound (phase 26)

        public void OpenImpound()
        {
            var s = game.Loot9;
            Begin(Sheet.Impound, StateAnchors.Get(AnchorKind.ImpoundLot).Name.ToUpperInvariant(), Ui.Danger);
            var top = Card(Ui.Danger);
            Ui.Body(top, "Seized cars sit behind the fence - a couple of exotics among them. Pay to get yours back, or cut the fence: patrols swarm the moment a car rolls out.", 21, Ui.Cream);
            for (int i = 0; i < s.Impounded.Count; i++)
            {
                int k = i;
                var c = s.Impounded[i];
                Ui.Button(top, Loc.F("RELEASE YOUR {0}  {1}", c.Model.Spec().DisplayName.ToUpperInvariant(), Ui.Credits(c.Fee)), Ui.Teal, () => { Say(game.ReleaseImpounded(k)); OpenImpound(); }, 22, 58);
            }
            if (s.Impounded.Count == 0) Ui.Body(top, "None of your cars are here.", 20);
            if (game.City.IsOnFoot) Ui.Button(top, "CUT THE FENCE", Ui.Danger, () => game.Hud.Toast(game.CutImpoundFence(), Ui.Danger), 24, 62);
            else Ui.Body(top, "On foot you could cut the fence quietly. Driving in through the gate brings five stars.", 20);
        }

        // MARK: The fence (phase 27)

        public void OpenFence()
        {
            var s = game.Loot9;
            Begin(Sheet.Fence, StateAnchors.Get(AnchorKind.Fence).Name.ToUpperInvariant(), Ui.Violet);
            var top = Card(Ui.Violet);
            Ui.Body(top, Loc.F("Watches at {0:P0} of their value, jewellery {1:P0}, art {2:P0}, packages {3:P0}. Cash on the spot.", Watches.FenceShare, Fence.ShareFor(LootKind.Jewellery), Fence.ShareFor(LootKind.Art), Fence.ShareFor(LootKind.Package)), 21, Ui.Cream);
            void Items(List<LootItem> list, bool carried, string heading)
            {
                bool any = false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Kind == LootKind.CashBag) continue;
                    if (!any) { Ui.Heading(content, heading, Ui.Dim, 24); any = true; }
                    int k = i;
                    var it = list[i];
                    var c = Card(it.Kind == LootKind.Watch ? Ui.Gold : Ui.Violet);
                    Ui.Body(c, Loc.F("{0} - worth {1}", it.Name, Ui.Credits(it.Value)), 21, Ui.Cream);
                    Ui.Button(c, Loc.F("SELL  +{0}", Ui.Credits(Fence.Offer(it))), Ui.Violet, () => { Say(game.SellToFence(k, carried)); var m = message.text; OpenFence(); message.text = m; }, 22, 56);
                }
            }
            Items(s.Carried, true, "Carried");
            Items(s.Stored, false, "Stored at home");
            if (s.Carried.Count == 0 && s.Stored.Count == 0) Ui.Body(content, "Nothing to sell yet.", 22);
        }

        // MARK: Home (phase 28)

        public void OpenHome(StoreResult? stored)
        {
            if (stored != null) lastStore = stored;
            var p = game.Session.Progress;
            var s = game.Loot9;
            Begin(Sheet.Home, "YOUR STASH", Ui.Gold);
            if (stored is StoreResult r && r.Total > 0)
            {
                var c = Card(Ui.Good);
                Ui.Heading(c, "Stored and saved", Ui.Good, 26);
                Ui.Body(c, Loc.F("{0} watch(es) in the case, {1} item(s) in the stash, {2} into the cash safe. It's yours now.", r.Watches, r.Items + r.Packages, Ui.Credits(r.Cash)), 21, Ui.Cream);
            }
            var w = Card(Ui.Gold);
            Ui.Heading(w, Loc.F("Watch case  ·  {0}/{1}", s.StoredCount(LootKind.Watch), Watches.All.Count), Ui.Gold, 26);
            foreach (var it in s.Stored) if (it.Kind == LootKind.Watch) Ui.Body(w, $"{it.Name}  ·  {Ui.Credits(it.Value)}", 20, Ui.Cream);
            if (s.StoredCount(LootKind.Watch) == 0) Ui.Body(w, "Empty. Rare watches turn up in rumours, riddles and trails (LOOT app).", 20);
            var j = Card(Ui.Violet);
            Ui.Heading(j, "Stash: jewellery, art, packages", Ui.Violet, 24);
            foreach (var it in s.Stored) if (it.Kind != LootKind.Watch) Ui.Body(j, $"{it.Name}  ·  {Ui.Credits(it.Value)}", 20, Ui.Cream);
            Ui.Fact(j, "Collection worth", Ui.Credits(LootRules.CollectionValue(s)), Ui.Gold, 22);
            var cash = Card(Ui.Teal);
            Ui.Heading(cash, "Cash safe", Ui.Teal, 24);
            Ui.Fact(cash, "Cash", Ui.Credits(p.Credits), Ui.Gold, 22);
            Ui.Fact(cash, "Banked from loot", Ui.Credits(s.CashBanked), Ui.Cream, 22);
            var g = Card(Ui.Sunset);
            Ui.Heading(g, Loc.F("Garage  ·  {0}/{1}", p.Garage.Count, GarageRules.SlotsFor(p)), Ui.Sunset, 24);
            foreach (var car in p.Garage) Ui.Body(g, car.Model.Spec().DisplayName, 20, Ui.Cream);
            ProjectsCard(false);
            var wd = Card(Ui.Dim);
            Ui.Heading(wd, "Wardrobe", Ui.Cream, 24);
            Ui.Body(wd, Loc.F("{0} pieces of clothing. Walk inside the house to change.", p.Life.Owned.Count), 20);
        }

        /// <summary>For the smoke test: tap a keypad key sequence.</summary>
        public void ScriptType(string code) { foreach (var ch in code) Key(ch.ToString()); }
    }
}
