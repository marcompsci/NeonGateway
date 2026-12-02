using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 garage sheet, docked on the right so the car stays in view on the left: tabs for what the place does
    /// (REPAIR, TUNE, SETUP, BODY, CARS for sale, GARAGE for selling and bays). Simple menus: one row per part with
    /// ◄ level ► and FIT, a big performance rating with before → after stats, live previews on the car in the body shop
    /// (put back if you leave without paying). When a job costs more than you have, the SHORT OF CASH card shows the
    /// price, what you have, cheaper ways to do it and a GET CASH button that calls CashTopUp.Offer - never on its own.
    /// </summary>
    public sealed class GaragePanels
    {
        public enum Tab { Repair, Tune, Setup, Body, Cars, Garage }

        readonly Bootstrap game;
        readonly RectTransform root, sheet, content, tabsRow, promptRt;
        readonly Text title, cash, message;
        readonly NeonButton promptButton;
        readonly List<(Tab tab, NeonButton b)> tabButtons = new List<(Tab, NeonButton)>();
        public bool IsOpen { get; private set; }
        public Tab Current { get; private set; }
        public GarageSpot Spot { get; private set; }
        public string PromptShown { get; private set; }
        public string LastMessage => message.text;
        /// <summary>The short-of-cash card is showing (and what it was for).</summary>
        public JobQuote ShortQuote { get; private set; }
        public int TopUpsOffered { get; private set; }
        public bool LastTopUpResult { get; private set; }
        readonly List<Tab> tabs = new List<Tab>(6);

        // Tuning: the level each row previews.
        readonly int[] preview = new int[PerfParts.Slots.Length];
        TyreCompound previewTyres;
        Text statsText;
        // Body shop: the look being designed (shown on the car until paid for or abandoned).
        CarLook draft;
        Text priceText;
        int dealerIndex, tradeSlot = -1, plateIndex;
        List<CarOffer> offers;

        public GaragePanels(RectTransform parent, Bootstrap game)
        {
            this.game = game;
            root = Ui.Rect("Garage10", parent);
            Ui.Stretch(root);

            promptRt = Ui.Rect("GaragePrompt", root);
            Ui.Place(promptRt, new Vector2(0.5f, 0), new Vector2(0, 390), new Vector2(680, 76));
            promptButton = Ui.Button(promptRt, "", Ui.Teal, () => game.UseGaragePrompt(), 26, 76);
            Ui.Stretch(promptButton.Rt);
            promptRt.gameObject.SetActive(false);

            var body = Ui.Panel(root, "GarageSheet", new Color(0.03f, 0.025f, 0.07f, 0.94f), Ui.Teal);
            sheet = body.rectTransform;
            sheet.anchorMin = new Vector2(1, 0); sheet.anchorMax = new Vector2(1, 1); sheet.pivot = new Vector2(1, 0.5f);
            sheet.sizeDelta = new Vector2(880, -60); sheet.anchoredPosition = new Vector2(-24, 0);
            var bar = Ui.Rect("Bar", sheet);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1);
            bar.sizeDelta = new Vector2(0, 70); bar.anchoredPosition = Vector2.zero;
            title = Ui.Label(bar, "", 28, Ui.Cream, TextAnchor.MiddleLeft);
            Ui.Stretch(title.rectTransform, 22, 200, 0, 0);
            var close = Ui.Button(bar, "DONE", Ui.Magenta, () => Close(true), 24, 58);
            Ui.Place(close.Rt, new Vector2(1, 0.5f), new Vector2(-12, 0), new Vector2(170, 56));
            cash = Ui.Label(sheet, "", 22, Ui.Gold, TextAnchor.MiddleLeft, false);
            cash.rectTransform.anchorMin = new Vector2(0, 1); cash.rectTransform.anchorMax = new Vector2(1, 1); cash.rectTransform.pivot = new Vector2(0.5f, 1);
            cash.rectTransform.sizeDelta = new Vector2(-44, 34); cash.rectTransform.anchoredPosition = new Vector2(0, -70);
            tabsRow = Ui.Rect("Tabs", sheet);
            tabsRow.anchorMin = new Vector2(0, 1); tabsRow.anchorMax = new Vector2(1, 1); tabsRow.pivot = new Vector2(0.5f, 1);
            tabsRow.sizeDelta = new Vector2(-36, 60); tabsRow.anchoredPosition = new Vector2(0, -108);
            var h = tabsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            var page = Ui.Rect("Page", sheet);
            Ui.Stretch(page, 18, 18, 176, 64);
            content = Ui.Scroll(page, 12, 4);
            message = Ui.Label(sheet, "", 21, Ui.Sunset, TextAnchor.MiddleCenter, false);
            message.rectTransform.anchorMin = new Vector2(0, 0); message.rectTransform.anchorMax = new Vector2(1, 0);
            message.rectTransform.pivot = new Vector2(0.5f, 0);
            message.rectTransform.sizeDelta = new Vector2(-30, 58);
            message.rectTransform.anchoredPosition = new Vector2(0, 4);
            sheet.gameObject.SetActive(false);
        }

        // MARK: Prompt

        public void ShowPrompt(string label)
        {
            bool on = label != null && !IsOpen && !game.Phone.IsOpen && !game.Pause.IsOpen;
            if (promptRt.gameObject.activeSelf != on) promptRt.gameObject.SetActive(on);
            if (on && !ReferenceEquals(label, PromptShown)) { promptButton.SetLabel(label); root.SetAsLastSibling(); }
            PromptShown = on ? label : null;
        }

        public void Tick(float dt) { }

        // MARK: Open / close / tabs

        public void Open(GarageSpot spot)
        {
            Spot = spot;
            IsOpen = true;
            // The car stays in view on the left: the HUD and the touch controls step aside while the sheet is up.
            game.Hud.SetVisible(false);
            game.Controls.SetVisible(false);
            sheet.gameObject.SetActive(true);
            ShowPrompt(null);
            root.SetAsLastSibling();
            tabs.Clear();
            switch (spot.Kind)
            {
                case AnchorKind.RepairShop: tabs.Add(Tab.Repair); break;
                case AnchorKind.TuneShop: tabs.Add(Tab.Tune); tabs.Add(Tab.Setup); break;
                case AnchorKind.BodyShop: tabs.Add(Tab.Body); break;
            }
            if (spot.Dealers.Count > 0) { tabs.Add(Tab.Cars); tabs.Add(Tab.Garage); }
            Ui.Clear(tabsRow);
            tabButtons.Clear();
            foreach (var t in tabs)
            {
                var tt = t;
                var b = new NeonButton(tabsRow, TabName(t), Ui.Teal, () => Show(tt), 22);
                tabButtons.Add((t, b));
            }
            dealerIndex = 0; tradeSlot = -1;
            draft = null;
            ResetPreview();
            title.text = spot.Name.ToUpperInvariant();
            title.color = GarageSiteProps.KindColour(spot.Kind == AnchorKind.Airfield || spot.Kind == AnchorKind.Helipad ? AnchorKind.TuneShop : spot.Kind);
            Show(tabs.Count > 0 ? tabs[0] : Tab.Garage);
        }

        static string TabName(Tab t)
        {
            switch (t)
            {
                case Tab.Repair: return "REPAIR";
                case Tab.Tune: return "TUNE";
                case Tab.Setup: return "SETUP";
                case Tab.Body: return "BODY";
                case Tab.Cars: return "BUY";
                default: return "MY CARS";
            }
        }

        public void Close(bool byPlayer)
        {
            if (!IsOpen) return;
            IsOpen = false;
            ShortQuote = null;
            draft = null;
            sheet.gameObject.SetActive(false);
            message.text = "";
            game.Hud.SetVisible(true);
            game.Controls.SetVisible(true);
            game.GarageClosed();
        }

        public void Show(Tab t)
        {
            Current = t;
            ShortQuote = null;
            foreach (var (tab, b) in tabButtons) b.SetColour(tab == t ? Ui.Teal : new Color(0.6f, 0.58f, 0.66f));
            if (t != Tab.Body && draft != null) { draft = null; game.RefreshOwnedCars(); }
            Ui.Clear(content);
            content.anchoredPosition = Vector2.zero;
            statsText = null; priceText = null;
            UpdateCash();
            var car = game.GarageWorkCar(out _, out _);
            switch (t)
            {
                case Tab.Repair: if (NeedCar(car)) BuildRepair(car); break;
                case Tab.Tune: if (NeedCar(car)) BuildTune(car); break;
                case Tab.Setup: if (NeedCar(car)) BuildSetup(car); break;
                case Tab.Body: if (NeedCar(car)) BuildBody(car); break;
                case Tab.Cars: BuildCars(); break;
                default: BuildMyCars(); break;
            }
        }

        bool NeedCar(OwnedVehicle car)
        {
            if (car != null) return true;
            var c = Card(Ui.Sunset);
            Ui.Heading(c, Loc.T("Bring your car in"), Ui.Sunset, 28);
            Ui.Body(c, Loc.T("Drive one of your own cars into the bay and stop: the crew works on the car you're sitting in."), 22);
            return false;
        }

        void UpdateCash()
        {
            var p = game.Session.Progress;
            var car = game.GarageWorkCar(out _, out _);
            cash.text = Loc.T("Cash") + " " + Ui.Credits(p.Credits) + (car != null ? "   ·   " + car.Model.Spec().DisplayName : "") + "   ·   " + Loc.T("Garage") + $" {p.Garage.Count}/{GarageRules.SlotsFor(p)}";
        }

        RectTransform Card(Color rim)
        {
            var c = Ui.Panel(content, "Card", Ui.Card, rim);
            Ui.Column(c.rectTransform, 8, 16);
            return c.rectTransform;
        }

        public void Say(string s) => message.text = s ?? "";

        void Done(string said)
        {
            Say(said);
            game.Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            game.GarageChanged();
            Show(Current);
            Say(said);
        }

        // MARK: Repair

        void BuildRepair(OwnedVehicle car)
        {
            var spec = car.Model.Spec();
            var d = car.Damage;
            var c = Card(Ui.Sunset);
            Ui.Heading(c, Loc.T("Condition"), Ui.Sunset, 28);
            int maxHull = Math.Max(1, spec.MaxIntegrity);
            Ui.Fact(c, Loc.T("Body"), d == null || d.Hull == 0 ? Loc.T("Solid") : $"{d.Hull}/{maxHull} " + Loc.T("hits"), d != null && d.Hull > 0 ? Ui.Danger : Ui.Good, 22);
            int lamps = 0; if (d != null) for (int b = (int)d.Broken; b != 0; b &= b - 1) lamps++;
            Ui.Fact(c, Loc.T("Dents"), d == null ? "0" : d.Dents.Count.ToString(), Ui.Cream, 22);
            Ui.Fact(c, Loc.T("Broken lamps"), lamps.ToString(), lamps > 0 ? Ui.Danger : Ui.Cream, 22);
            double wear = 0; if (car.Wear != null) foreach (CarPart part in Enum.GetValues(typeof(CarPart))) wear = Math.Max(wear, car.Wear.Wear(part));
            Ui.Fact(c, Loc.T("Most worn part"), $"{wear * 100:0}%", wear > 0.5 ? Ui.Sunset : Ui.Cream, 22);
            Ui.Fact(c, Loc.T("Dirt"), $"{(car.Wear?.Dirt ?? 0) * 100:0}%", Ui.Cream, 22);
            foreach (var kind in new[] { RepairShop.Kind.Wash, RepairShop.Kind.Quick, RepairShop.Kind.Full })
            {
                var k = kind;
                var card = Card(Ui.Teal);
                Ui.Heading(card, Loc.T(RepairShop.Label(k)), Ui.Teal, 26);
                Ui.Body(card, Loc.T(k == RepairShop.Kind.Wash ? "Suds, rinse, wax. Your paint shines again." : k == RepairShop.Kind.Quick ? "Hull and lamps fixed today; the dents wait for another day." : "Panels beaten out, lamps, every worn part replaced, and a wash."), 20);
                bool need = RepairShop.NeedsRepair(car, k);
                int price = RepairShop.Price(car, k);
                var b = Ui.Button(card, need ? Loc.T("DO IT") + "  " + Ui.Credits(price) : Loc.T("NOTHING TO DO"), need ? Ui.Gold : Ui.Dim, () => Repair(k), 24, 62);
                b.Enabled = need;
            }
            Ui.Body(Card(Ui.Dim), Loc.T("Pay up front: the crew doesn't do tabs."), 20);
        }

        /// <summary>A repair job (the smoke test calls this).</summary>
        public bool Repair(RepairShop.Kind kind)
        {
            var p = game.Session.Progress;
            var car = game.GarageWorkCar(out _, out _);
            if (car == null) return false;
            var r = RepairShop.Do(p, car, kind, game.Session.Now);
            if (r == RepairShop.Refusal.NotEnoughCredits)
            {
                var q = RepairShop.Quote(p, car, kind);
                var options = new List<(string, int, Action)>();
                if (kind == RepairShop.Kind.Full && RepairShop.NeedsRepair(car, RepairShop.Kind.Quick)) options.Add((Loc.T("Quick repair: hull and lamps, dents stay"), RepairShop.Price(car, RepairShop.Kind.Quick), () => Repair(RepairShop.Kind.Quick)));
                if (kind != RepairShop.Kind.Wash && RepairShop.NeedsRepair(car, RepairShop.Kind.Wash)) options.Add((Loc.T("Wash"), RepairShop.WashPrice, () => Repair(RepairShop.Kind.Wash)));
                ShowShort(q, options, () => Repair(kind));
                return false;
            }
            if (r != null) { Say(Loc.T("Nothing to do on this one.")); return false; }
            game.Garage10.Repairs++;
            Done(Loc.T(kind == RepairShop.Kind.Wash ? "Washed and waxed." : kind == RepairShop.Kind.Quick ? "Patched up: hull and lamps fixed." : "Good as new."));
            return true;
        }

        // MARK: Tune

        void ResetPreview()
        {
            var car = game.GarageWorkCar(out _, out _);
            var b = car != null ? game.Garage10.Find(car) : null;
            for (int i = 0; i < preview.Length; i++) preview[i] = b?.Levels[i] ?? 0;
            previewTyres = b?.Tyres ?? TyreCompound.Street;
        }

        CarBuild PreviewBuild(CarBuild now)
        {
            var b = now.Clone();
            for (int i = 0; i < preview.Length; i++) b.Levels[i] = preview[i];
            b.Tyres = previewTyres;
            b.Setup = Tuning.ClampSetup(b, b.Setup);
            return b;
        }

        string StatsLine(VehicleID id, CarBuild now, CarBuild after)
        {
            var spec = game.Session.Progress.Upgrades.Equals(default(UpgradeLevels)) ? id.Spec() : UpgradeShop.Spec(id.Spec(), game.Session.Progress.Upgrades);
            var a = Tuning.Stats(spec, Tuning.Setup(now));
            var z = Tuning.Stats(spec, Tuning.Setup(after));
            string Arrow(double x, double y, bool lowerBetter, string fmt) => Math.Abs(x - y) < 1e-6 ? x.ToString(fmt)
                : $"{x.ToString(fmt)} → <color={((y < x) == lowerBetter ? "#73FF99" : "#FF5560")}>{y.ToString(fmt)}</color>";
            string zero(double v) => double.IsInfinity(v) ? "—" : v.ToString("0.0") + " s";
            string zz = Math.Abs(a.ZeroTo100 - z.ZeroTo100) < 1e-6 || double.IsInfinity(a.ZeroTo100) ? zero(a.ZeroTo100) : $"{zero(a.ZeroTo100)} → <color={(z.ZeroTo100 < a.ZeroTo100 ? "#73FF99" : "#FF5560")}>{zero(z.ZeroTo100)}</color>";
            return $"<size=44>{Loc.T("Class")} {a.Class} {a.Rating}</size>" + (z.Rating != a.Rating ? $"<size=44>  →  <color=#FFD54D>{z.Class} {z.Rating}</color></size>" : "")
                + $"\n{Loc.T("Top speed")}  {Arrow(a.TopKmh, z.TopKmh, false, "0")} km/h"
                + $"\n0-100 km/h  {zz}"
                + $"\n{Loc.T("Grip")}  {Arrow(a.Grip, z.Grip, false, "0.00")} g"
                + $"\n{Loc.T("Braking 100-0")}  {Arrow(a.BrakeMetres, z.BrakeMetres, true, "0.0")} m";
        }

        void BuildTune(OwnedVehicle car)
        {
            var g = game.Garage10;
            var b = g.For(car);
            var top = Card(Ui.Gold);
            Ui.Heading(top, Loc.T("Performance rating"), Ui.Gold, 26);
            statsText = Ui.Body(top, StatsLine(car.Model, b, PreviewBuild(b)), 24, Ui.Cream);
            Ui.Body(top, Loc.T("Pick a level with ◄ ►: the numbers above show the change before you buy. Parts fit at once; taking a part back to stock is free."), 19);
            foreach (var slot in PerfParts.Slots)
            {
                if (!Tuning.Fits(car.Model, slot)) continue;
                var s = slot;
                int cur = b.Level(s), want = preview[(int)s];
                var row = Card(want != cur ? Ui.Gold : Ui.Teal);
                var line = Ui.Row(row, 56, 8);
                var name = Ui.Label(line.transform, Loc.T(PerfParts.Label(s)), 22, Ui.Dim, TextAnchor.MiddleLeft, false);
                Ui.Size(name, -1, 200, 0);
                Ui.Size(Ui.Button(line.transform, "◄", Ui.Teal, () => Step(s, -1), 24, 52).Rt, 52, 64, 0);
                var lvl = Ui.Label(line.transform, Loc.T(PerfParts.Levels(s)[want].Name), 21, want != cur ? Ui.Gold : Ui.Cream, TextAnchor.MiddleCenter);
                Ui.Size(lvl, -1, -1, 1);
                Ui.Size(Ui.Button(line.transform, "►", Ui.Teal, () => Step(s, 1), 24, 52).Rt, 52, 64, 0);
                int price = Tuning.Quote(car, b, s, want);
                var fit = Ui.Button(line.transform, want == cur ? Loc.T("FITTED") : price == 0 ? Loc.T("STOCK") : Ui.Credits(price), want == cur ? Ui.Dim : Ui.Gold, () => FitPart(s, preview[(int)s]), 21, 52);
                Ui.Size(fit.Rt, 52, 160, 0);
                fit.Enabled = want != cur;
                Ui.Body(row, Loc.T(PerfParts.Levels(s)[want].Effect), 18);
            }
            // Tyres.
            var tr = Card(previewTyres != b.Tyres ? Ui.Gold : Ui.Teal);
            var tl = Ui.Row(tr, 56, 8);
            Ui.Size(Ui.Label(tl.transform, Loc.T("Tyres"), 22, Ui.Dim, TextAnchor.MiddleLeft, false), -1, 200, 0);
            Ui.Size(Ui.Button(tl.transform, "◄", Ui.Teal, () => StepTyres(-1), 24, 52).Rt, 52, 64, 0);
            Ui.Size(Ui.Label(tl.transform, Loc.T(PerfParts.TyreName(previewTyres)), 21, previewTyres != b.Tyres ? Ui.Gold : Ui.Cream, TextAnchor.MiddleCenter), -1, -1, 1);
            Ui.Size(Ui.Button(tl.transform, "►", Ui.Teal, () => StepTyres(1), 24, 52).Rt, 52, 64, 0);
            var tfit = Ui.Button(tl.transform, previewTyres == b.Tyres ? Loc.T("FITTED") : Ui.Credits(Tuning.TyrePrice(car.Model, previewTyres)), previewTyres == b.Tyres ? Ui.Dim : Ui.Gold, () => FitTyres(previewTyres), 21, 52);
            Ui.Size(tfit.Rt, 52, 160, 0);
            tfit.Enabled = previewTyres != b.Tyres;
            // Drivetrain swap.
            if (Tuning.CanSwap(car.Model))
            {
                var stock = Tuning.StockDrive(car.Model);
                var now = b.Swap ?? stock;
                var dc = Card(Ui.Violet);
                Ui.Heading(dc, Loc.T("Drivetrain") + ": " + Loc.T(DriveName(now)) + (b.Swap == null ? " (" + Loc.T("factory") + ")" : ""), Ui.Violet, 24);
                var dr = Ui.Row(dc, 60, 8);
                foreach (var dt in new[] { Drivetrain.Rear, Drivetrain.All, Drivetrain.Front })
                {
                    if (dt == now || (dt == Drivetrain.Front && stock != Drivetrain.Front)) continue;
                    var d = dt;
                    int price = d == stock ? 0 : Tuning.SwapPrice(car.Model);
                    Ui.Size(Ui.Button(dr.transform, Loc.T(DriveName(d)) + "  " + (price == 0 ? Loc.T("free") : Ui.Credits(price)), Ui.Violet, () => Swap(d), 20, 56).Rt, 56, -1, 1);
                }
                Ui.Body(dc, Loc.T("Rear: slides on the throttle. All-wheel: grips out of corners, drifts with a dab of brake. Front: pulls, safe."), 18);
            }
        }

        static string DriveName(Drivetrain d) => d == Drivetrain.Rear ? "Rear-wheel drive" : d == Drivetrain.All ? "All-wheel drive" : "Front-wheel drive";

        void Step(PerfSlot s, int dir)
        {
            preview[(int)s] = Mathf.Clamp(preview[(int)s] + dir, 0, PerfParts.MaxLevel(s));
            Haptics.Selection();
            Show(Tab.Tune);
        }

        void StepTyres(int dir)
        {
            int i = Array.IndexOf(PerfParts.Tyres, previewTyres);
            previewTyres = PerfParts.Tyres[(i + dir + PerfParts.Tyres.Length) % PerfParts.Tyres.Length];
            Haptics.Selection();
            Show(Tab.Tune);
        }

        /// <summary>Fits one part (the smoke test calls this).</summary>
        public bool FitPart(PerfSlot s, int level)
        {
            var p = game.Session.Progress;
            var car = game.GarageWorkCar(out _, out _);
            if (car == null) return false;
            var b = game.Garage10.For(car);
            var r = Tuning.Fit(p, car, b, s, level, game.Session.Now);
            if (r == Tuning.Refusal.NotEnoughCredits)
            {
                var q = new JobQuote(PerfParts.Levels(s)[level].Name + " - " + car.Model.Spec().DisplayName, Tuning.PartPrice(car.Model, s, level), p.Credits);
                var options = new List<(string, int, Action)>();
                for (int l = level - 1; l > b.Level(s); l--)
                {
                    int ll = l;
                    options.Add((PerfParts.Levels(s)[l].Name, Tuning.PartPrice(car.Model, s, l), () => { preview[(int)s] = ll; FitPart(s, ll); }));
                }
                ShowShort(q, options, () => FitPart(s, level));
                return false;
            }
            if (r != null) { Say(Loc.T(r == Tuning.Refusal.DoesNotFit ? "That doesn't fit this car." : "Already fitted.")); return false; }
            preview[(int)s] = level;
            game.Garage10.PartsFitted++;
            Done(Loc.T("Fitted") + ": " + Loc.T(PerfParts.Levels(s)[level].Name));
            return true;
        }

        public bool FitTyres(TyreCompound t)
        {
            var p = game.Session.Progress;
            var car = game.GarageWorkCar(out _, out _);
            if (car == null) return false;
            var b = game.Garage10.For(car);
            var r = Tuning.FitTyres(p, car, b, t, game.Session.Now);
            if (r == Tuning.Refusal.NotEnoughCredits)
            {
                var q = new JobQuote(PerfParts.TyreName(t), Tuning.TyrePrice(car.Model, t), p.Credits);
                var options = new List<(string, int, Action)>();
                foreach (var o in PerfParts.Tyres) if (o != b.Tyres && Tuning.TyrePrice(car.Model, o) < q.Price) { var oo = o; options.Add((PerfParts.TyreName(o), Tuning.TyrePrice(car.Model, o), () => { previewTyres = oo; FitTyres(oo); })); }
                ShowShort(q, options, () => FitTyres(t));
                return false;
            }
            if (r != null) return false;
            previewTyres = t;
            game.Garage10.PartsFitted++;
            Done(Loc.T("Fitted") + ": " + Loc.T(PerfParts.TyreName(t)));
            return true;
        }

        public bool Swap(Drivetrain d)
        {
            var p = game.Session.Progress;
            var car = game.GarageWorkCar(out _, out _);
            if (car == null) return false;
            var b = game.Garage10.For(car);
            var r = Tuning.SwapDrive(p, car, b, d, game.Session.Now);
            if (r == Tuning.Refusal.NotEnoughCredits)
            {
                ShowShort(new JobQuote(DriveName(d) + " swap", Tuning.SwapPrice(car.Model), p.Credits), new List<(string, int, Action)>(), () => Swap(d));
                return false;
            }
            if (r != null) return false;
            Done(Loc.T("Swapped to") + " " + Loc.T(DriveName(d).ToLowerInvariant()));
            return true;
        }

        // MARK: Setup (free)

        void BuildSetup(OwnedVehicle car)
        {
            var b = game.Garage10.For(car);
            var top = Card(Ui.Gold);
            Ui.Heading(top, Loc.T("Handling setup"), Ui.Gold, 26);
            statsText = Ui.Body(top, StatsLine(car.Model, b, b), 24, Ui.Cream);
            Ui.Body(top, Loc.T("Free to change. Some sliders need a part: coilovers for stiffness and ride height, the adjustable diff for the lock, a close-ratio box for the final drive, an angle kit for more lock."), 19);
            var s = b.Setup;
            var c = Card(Ui.Teal);
            Slider(c, "Grip  ◄►  Drift", (float)s.DriftBias, -1, 1, v => SetSetup(x => x.DriftBias = v), true);
            Slider(c, "Brake bias (front)", (float)s.BrakeBias, 0.4f, 0.8f, v => SetSetup(x => x.BrakeBias = v), true);
            Slider(c, "Diff lock", (float)s.DiffLock, 0, 1, v => SetSetup(x => x.DiffLock = v), b.Level(PerfSlot.Differential) >= 2);
            Slider(c, "Stiffness", (float)s.Stiffness, 0, 1, v => SetSetup(x => x.Stiffness = v), b.Level(PerfSlot.Suspension) >= 3);
            Slider(c, "Ride height", (float)s.RideHeight, 0, 1, v => SetSetup(x => x.RideHeight = v), b.Level(PerfSlot.Suspension) >= 3);
            Slider(c, "Steering lock", (float)s.SteerLock, 0.9f, b.Level(PerfSlot.AngleKit) == 0 ? 1f : b.Level(PerfSlot.AngleKit) == 1 ? 1.25f : 1.5f, v => SetSetup(x => x.SteerLock = v), b.Level(PerfSlot.AngleKit) > 0);
            Slider(c, "Final drive  (acceleration ◄► top speed)", (float)s.FinalDrive, -1, 1, v => SetSetup(x => x.FinalDrive = v), b.Level(PerfSlot.Gearbox) >= 2);
            var row = Ui.Row(content, 64, 10, TextAnchor.MiddleCenter);
            Ui.Size(Ui.Button(row.transform, Loc.T("BACK TO NEUTRAL"), Ui.Sunset, () => { SetSetup(x => { var n = SetupSliders.Neutral; x.DriftBias = n.DriftBias; x.BrakeBias = n.BrakeBias; x.DiffLock = n.DiffLock; x.Stiffness = n.Stiffness; x.RideHeight = n.RideHeight; x.SteerLock = n.SteerLock; x.FinalDrive = n.FinalDrive; }); Show(Tab.Setup); }, 22, 60).Rt, 60, 360, 0);
        }

        void Slider(RectTransform parent, string label, float v, float min, float max, Action<float> changed, bool unlocked)
        {
            var s = Ui.Slider(parent, Loc.T(label) + (unlocked ? "" : "  · " + Loc.T("needs the part")), v, unlocked ? changed : (Action<float>)(_ => { }), min, max);
            s.Slider.interactable = unlocked;
        }

        /// <summary>Changes one setup slider (free) and shows the new numbers.</summary>
        public void SetSetup(Action<Box> edit)
        {
            var car = game.GarageWorkCar(out _, out var view);
            if (car == null) return;
            var b = game.Garage10.For(car);
            var box = new Box { S = b.Setup };
            edit(box);
            Tuning.SaveSetup(b, box.S);
            game.RefreshGarageSetups();
            if (view != null) view.RideDrop = view.IsBike ? 0f : (float)(Tuning.Setup(b).RideHeight - 0.5) * 0.12f;
            if (statsText != null) statsText.text = StatsLine(car.Model, b, b);
        }

        /// <summary>The setup being edited (a class so the lambdas can change its fields).</summary>
        public sealed class Box
        {
            public SetupSliders S;
            public double DriftBias { set => S.DriftBias = value; }
            public double BrakeBias { set => S.BrakeBias = value; }
            public double DiffLock { set => S.DiffLock = value; }
            public double Stiffness { set => S.Stiffness = value; }
            public double RideHeight { set => S.RideHeight = value; }
            public double SteerLock { set => S.SteerLock = value; }
            public double FinalDrive { set => S.FinalDrive = value; }
        }

        // MARK: Body & paint

        static readonly string[] Plates = { "NEON 10", "SOLARA", "SLIDEWAY", "NIGHTOWL", "GRIP 4 U", "APEX", "PIER 9", "TORQUE", "LATE ONE", "SKYLINE", "SIDEWAYS", "HUSTLE" };

        void BuildBody(OwnedVehicle car)
        {
            var b = game.Garage10.For(car);
            draft ??= b.Look.Clone();
            var p = game.Session.Progress;
            var top = Card(Ui.Magenta);
            Ui.Heading(top, Loc.T("Body & paint"), Ui.Magenta, 26);
            Ui.Body(top, Loc.T("Every change shows on the car straight away. Pay to keep it; leave and it goes back."), 19);
            priceText = Ui.Body(top, "", 24, Ui.Gold);
            var pay = Ui.Row(content, 66, 10, TextAnchor.MiddleCenter);
            Ui.Size(Ui.Button(pay.transform, Loc.T("PAY AND KEEP"), Ui.Gold, () => PayBody(), 24, 62).Rt, 62, 330, 0);
            Ui.Size(Ui.Button(pay.transform, Loc.T("UNDO ALL"), Ui.Dim, () => { draft = b.Look.Clone(); Preview(); Show(Tab.Body); }, 22, 62).Rt, 62, 220, 0);

            var pal = new Color[BodyCatalog.Palette.Length];
            for (int i = 0; i < pal.Length; i++) pal[i] = BodyCatalog.Unlocked(i, p) ? Ui.ToColor(BodyCatalog.Palette[i].Colour) : new Color(0.2f, 0.2f, 0.22f);
            var paint = Card(Ui.Magenta);
            Ui.Heading(paint, Loc.T("Paint"), Ui.Magenta, 24);
            Stepper(paint, "Type", Names(typeof(PaintType), t => BodyCatalog.PaintName((PaintType)t)), (int)draft.Paint, i => { draft.Paint = (PaintType)i; Preview(); });
            Ui.Swatches(paint, Loc.T("Colour"), pal, Math.Max(0, draft.Primary), i => { if (!BodyCatalog.Unlocked(i, p)) { Say(PaintShop.LockedHint(i)); return; } draft.Primary = i; Preview(); });
            Stepper(paint, "Two-tone", BodyCatalog.TwoToneNames, (int)draft.Tone, i => { draft.Tone = (TwoTone)i; Preview(); });
            Ui.Swatches(paint, Loc.T("Second colour (two-tone, colour-shift)"), pal, draft.Secondary, i => { if (!BodyCatalog.Unlocked(i, p)) { Say(PaintShop.LockedHint(i)); return; } draft.Secondary = i; Preview(); });

            var wrap = Card(Ui.Violet);
            Ui.Heading(wrap, Loc.T("Wrap and decals"), Ui.Violet, 24);
            Stepper(wrap, "Wrap", BodyCatalog.WrapNames, (int)draft.Wrap, i => { draft.Wrap = (Livery)i; Preview(); });
            Ui.Swatches(wrap, Loc.T("Wrap colour"), pal, draft.WrapColour, i => { if (!BodyCatalog.Unlocked(i, p)) return; draft.WrapColour = i; Preview(); });
            Stepper(wrap, "Door decal", BodyCatalog.DecalNames, (int)draft.Decal, i => { draft.Decal = (Decal)i; Preview(); });
            Ui.Swatches(wrap, Loc.T("Decal colour"), pal, draft.DecalColour, i => { draft.DecalColour = i; Preview(); });
            Ui.Slider(wrap, Loc.T("Race number"), draft.DecalNumber, v => { draft.DecalNumber = Mathf.RoundToInt(v); Preview(); }, 0, 99);

            var kit = Card(Ui.Teal);
            Ui.Heading(kit, Loc.T("Body kit"), Ui.Teal, 24);
            Stepper(kit, "Front", BodyCatalog.FrontBumpers, draft.FrontBumper, i => { draft.FrontBumper = i; Preview(); });
            Stepper(kit, "Side skirts", BodyCatalog.SideSkirts, draft.SideSkirts, i => { draft.SideSkirts = i; Preview(); });
            Stepper(kit, "Spoiler", BodyCatalog.Spoilers, draft.Spoiler, i => { draft.Spoiler = i; Preview(); });
            Stepper(kit, "Hood", BodyCatalog.Hoods, draft.Hood, i => { draft.Hood = i; Preview(); });
            Stepper(kit, "Diffuser", BodyCatalog.Diffusers, draft.Diffuser, i => { draft.Diffuser = i; Preview(); });
            Stepper(kit, "Exhaust tips", BodyCatalog.ExhaustTips, draft.ExhaustTip, i => { draft.ExhaustTip = i; Preview(); });

            var wheels = Card(Ui.Gold);
            Ui.Heading(wheels, Loc.T("Wheels"), Ui.Gold, 24);
            Stepper(wheels, "Rims", BodyCatalog.RimDesigns, draft.RimDesign, i => { draft.RimDesign = i; Preview(); });
            Ui.Slider(wheels, Loc.T("Rim size"), draft.RimSize, v => { draft.RimSize = Mathf.RoundToInt(v); Preview(); }, 0, 4);
            Ui.Slider(wheels, Loc.T("Offset (stance)"), draft.RimOffset, v => { draft.RimOffset = Mathf.RoundToInt(v); Preview(); }, 0, 4);
            var rims = new Color[RimColors.Hex.Length];
            for (int i = 0; i < rims.Length; i++) { uint hx = RimColors.Hex[i]; rims[i] = new Color(((hx >> 16) & 0xFF) / 255f, ((hx >> 8) & 0xFF) / 255f, (hx & 0xFF) / 255f); }
            Ui.Swatches(wheels, Loc.T("Rim colour"), rims, draft.RimColour, i => { draft.RimColour = i; Preview(); });
            Ui.Swatches(wheels, Loc.T("Brake calipers"), pal, Math.Max(0, draft.Calipers), i => { draft.Calipers = i; Preview(); });

            var extra = Card(Ui.Sunset);
            Ui.Heading(extra, Loc.T("Glass, lights, plate"), Ui.Sunset, 24);
            Stepper(extra, "Window tint", BodyCatalog.Tints, draft.WindowTint, i => { draft.WindowTint = i; Preview(); });
            Stepper(extra, "Lamp tint", BodyCatalog.LampTints, draft.LampTint, i => { draft.LampTint = i; Preview(); });
            Stepper(extra, "Underglow", new[] { "Off", "On" }, draft.Underglow >= 0 ? 1 : 0, i => { draft.Underglow = i == 0 ? -1 : Math.Max(5, draft.Underglow); Preview(); });
            Ui.Swatches(extra, Loc.T("Underglow colour"), pal, Math.Max(0, draft.Underglow), i => { draft.Underglow = i; Preview(); });
            var pr = Ui.Row(extra, 60, 10);
            var plateLabel = Ui.Label(pr.transform, Loc.T("Plate") + ": " + (string.IsNullOrEmpty(draft.Plate) ? Loc.T("factory") : draft.Plate), 22, Ui.Cream);
            Ui.Size(plateLabel, -1, -1, 1);
            Ui.Size(Ui.Button(pr.transform, Loc.T("NEW TEXT"), Ui.Sunset, () => { plateIndex = (plateIndex + 1) % (Plates.Length + 1); draft.Plate = plateIndex == Plates.Length ? "" : Plates[plateIndex]; plateLabel.text = Loc.T("Plate") + ": " + (string.IsNullOrEmpty(draft.Plate) ? Loc.T("factory") : draft.Plate); Preview(); }, 21, 56).Rt, 56, 220, 0);
            Preview();
        }

        static string[] Names(Type e, Func<int, string> name)
        {
            var v = Enum.GetValues(e);
            var s = new string[v.Length];
            for (int i = 0; i < s.Length; i++) s[i] = name(i);
            return s;
        }

        /// <summary>◄ name ► for a list too long for buttons.</summary>
        void Stepper(RectTransform parent, string label, string[] names, int index, Action<int> changed)
        {
            var row = Ui.Row(parent, 58, 8);
            Ui.Size(Ui.Label(row.transform, Loc.T(label), 22, Ui.Dim, TextAnchor.MiddleLeft, false), -1, 210, 0);
            int at = Mathf.Clamp(index, 0, names.Length - 1);
            Text value = null;
            void Move(int d)
            {
                at = (at + d + names.Length) % names.Length;
                value.text = Loc.T(names[at]);
                Haptics.Selection();
                changed(at);
            }
            Ui.Size(Ui.Button(row.transform, "◄", Ui.Teal, () => Move(-1), 24, 52).Rt, 52, 64, 0);
            value = Ui.Label(row.transform, Loc.T(names[at]), 22, Ui.Cream, TextAnchor.MiddleCenter);
            Ui.Size(value, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, "►", Ui.Teal, () => Move(1), 24, 52).Rt, 52, 64, 0);
        }

        /// <summary>Sets the body shop's draft (the smoke test and renders use this) and shows it on the car.</summary>
        public void SetDraft(CarLook look) { draft = look.Clone(); Preview(); }
        public CarLook Draft => draft;

        void Preview()
        {
            var car = game.GarageWorkCar(out _, out var view);
            if (car == null || draft == null) return;
            draft.Clamp();
            var b = game.Garage10.For(car).Clone();
            b.Look = draft;
            if (view != null) CarKit.Apply(view, car, b);
            var p = game.Session.Progress;
            int price = BodyShop.Price(car.Model, game.Garage10.For(car).Look, draft);
            if (priceText != null) priceText.text = price == 0 ? Loc.T("No changes yet.") : Loc.T("This work") + ": " + Ui.Credits(price) + "   ·   " + Loc.T("you have") + " " + Ui.Credits(p.Credits);
        }

        /// <summary>Pays for the draft look (the smoke test calls this).</summary>
        public bool PayBody()
        {
            var p = game.Session.Progress;
            var car = game.GarageWorkCar(out _, out _);
            if (car == null || draft == null) return false;
            var b = game.Garage10.For(car);
            var r = BodyShop.Apply(p, car, b, draft, game.Session.Now);
            if (r == BodyShop.Refusal.NotEnoughCredits)
            {
                var q = BodyShop.Quote(p, car, b.Look, draft);
                var options = new List<(string, int, Action)>();
                var from = b.Look.Clone();
                var paintOnly = from.Clone(); paintOnly.Paint = draft.Paint; paintOnly.Primary = draft.Primary;
                var noPaint = draft.Clone(); noPaint.Paint = from.Paint; noPaint.Primary = from.Primary;
                foreach (var (label, price) in q.Cheaper)
                {
                    var target = label == "Just the paint" ? paintOnly : noPaint;
                    options.Add((Loc.T(label), price, () => { draft = target.Clone(); PayBody(); }));
                }
                var keep = draft.Clone();
                ShowShort(q, options, () => { draft = keep; PayBody(); });
                return false;
            }
            if (r == BodyShop.Refusal.Locked) { Say(Loc.T("One of those colours isn't unlocked yet.")); return false; }
            if (r == BodyShop.Refusal.NoChange) { Say(Loc.T("Nothing changed.")); return false; }
            if (r != null) return false;
            game.Garage10.BodyJobs++;
            draft = null;
            Done(Loc.T("Looking sharp. It's yours."));
            return true;
        }

        // MARK: Cars for sale

        DealerPlace? Dealer => Spot != null && Spot.Dealers.Count > 0 ? Spot.Dealers[Mathf.Clamp(dealerIndex, 0, Spot.Dealers.Count - 1)] : (DealerPlace?)null;
        public IReadOnlyList<CarOffer> Offers => offers;

        void BuildCars()
        {
            if (!(Dealer is DealerPlace d)) return;
            var p = game.Session.Progress;
            if (Spot.Dealers.Count > 1)
            {
                var names = new string[Spot.Dealers.Count];
                for (int i = 0; i < names.Length; i++) names[i] = Spot.Dealers[i].Name;
                Ui.Choice(content, null, names, dealerIndex, i => { dealerIndex = i; Show(Tab.Cars); });
            }
            offers = Dealers.Stock(d, game.CityDay, game.Garage10);
            var head = Card(Ui.Sunset);
            Ui.Heading(head, d.Name, Ui.Sunset, 26);
            Ui.Body(head, Loc.T(d.Kind == DealerKind.UsedLot ? "Used cars, new stock every week. Cash only, no finance." : d.Kind == DealerKind.Aircraft ? "Yours to keep at this field. Fly it any time." : "Brand new. Cash only, no finance."), 20);
            if (d.Kind != DealerKind.Aircraft)
            {
                var names = new List<string> { Loc.T("No trade-in") };
                for (int i = 1; i < p.Garage.Count; i++) names.Add($"{p.Garage[i].Model.Spec().DisplayName}  +{Ui.Credits(Dealers.TradeValue(p.Garage[i]))}");
                int at = tradeSlot < 1 ? 0 : tradeSlot;
                Stepper(head, "Trade in", names.ToArray(), at, i => { tradeSlot = i == 0 ? -1 : i; Show(Tab.Cars); });
            }
            if (offers.Count == 0) Ui.Body(Card(Ui.Dim), Loc.T("Sold out this week. Come back next week."), 22);
            for (int k = 0; k < offers.Count; k++)
            {
                var o = offers[k];
                int idx = k;
                var c = Card(o.Model.IsAircraft() ? Ui.Teal : Ui.Gold);
                var spec = o.Model.Spec();
                Ui.Heading(c, spec.DisplayName, Ui.Cream, 26);
                if (o.Used) Ui.Body(c, $"{o.Km:N0} km  ·  {Loc.T("wear")} {o.Wear * 100:0}%  ·  {o.Dents} {Loc.T("dents")}", 20);
                else if (CarLineup.Entry(o.Model) is CarEntry e) Ui.Body(c, Loc.T(e.Blurb), 20);
                if (!o.Model.IsAircraft())
                {
                    var st = Tuning.Stats(o.Model, new CarBuild());
                    Ui.Body(c, $"{Loc.T("Class")} {st.Class} {st.Rating}  ·  {st.TopKmh:0} km/h", 20, Ui.Teal);
                }
                var refusal = Dealers.Check(p, o, tradeSlot, out int amount);
                var row = Ui.Row(c, 60, 10);
                var buy = Ui.Button(row.transform, Loc.T("BUY") + "  " + Ui.Credits(o.Price), Ui.Gold, () => BuyOffer(idx), 22, 56);
                Ui.Size(buy.Rt, 56, -1, 1);
                if (!o.Model.IsAircraft())
                    Ui.Size(Ui.Button(row.transform, Loc.T("TEST DRIVE"), Ui.Teal, () => TestDrive(idx), 20, 56).Rt, 56, 230, 0);
                if (refusal is Dealers.Refusal r && r != Dealers.Refusal.NotEnoughCredits) Ui.Body(c, Loc.T(Dealers.Message(r, amount)), 19, Ui.Sunset);
            }
        }

        /// <summary>Buys offer k (with the chosen trade-in). The smoke test calls this.</summary>
        public bool BuyOffer(int k)
        {
            if (offers == null || k < 0 || k >= offers.Count || !(Dealer is DealerPlace d)) return false;
            var p = game.Session.Progress;
            var o = offers[k];
            int trade = tradeSlot;
            if (trade > 0 && trade == game.GarageWorkSlot) { Say(Loc.T("Step out of the car you're trading in first.")); return false; }
            var r = Dealers.Buy(p, o, trade, d.At.ToString().ToLowerInvariant() + "." + d.Index, out int slot, game.Session.Now);
            if (r == Dealers.Refusal.NotEnoughCredits)
            {
                var q = Dealers.Quote(p, o, trade);
                var options = new List<(string, int, Action)>();
                for (int i = 0; i < offers.Count; i++) if (offers[i].Price < o.Price && i != k) { int ii = i; options.Add((offers[i].Model.Spec().DisplayName, offers[i].Price, () => BuyOffer(ii))); }
                options.Sort((a, b) => a.Item2.CompareTo(b.Item2));
                if (options.Count > 3) options.RemoveRange(3, options.Count - 3);
                ShowShort(q, options, () => BuyOffer(k));
                return false;
            }
            if (r != null) { Say(Loc.T(Dealers.Message(r.Value))); return false; }
            if (trade > 0) game.GarageSlotRemoved(trade);
            tradeSlot = -1;
            string said;
            if (o.Model.IsAircraft()) { game.GarageAircraftBought(); said = Loc.T("It's yours: parked at") + " " + Spot.Name + "."; }
            else { game.DeliverBoughtCar(slot); said = Loc.T("Keys in hand. It's parked out front."); }
            Done(said);
            return true;
        }

        public bool TestDrive(int k)
        {
            if (offers == null || k < 0 || k >= offers.Count) return false;
            var model = offers[k].Model;
            if (game.City.CurrentVehicle != null) { Say(Loc.T("Step out of your car for a test drive.")); return false; }
            Close(false);
            if (!game.StartTestDrive(model)) { game.Hud.Toast(Loc.T("No test drive right now."), Ui.Sunset); return false; }
            return true;
        }

        // MARK: My cars (sell, bays)

        void BuildMyCars()
        {
            var p = game.Session.Progress;
            var g = game.Garage10;
            var head = Card(Ui.Sunset);
            Ui.Heading(head, Loc.T("Your garage") + $"  {p.Garage.Count}/{GarageRules.SlotsFor(p)}", Ui.Sunset, 26);
            int bay = Dealers.NextBayPrice(g);
            if (bay > 0) Ui.Button(head, Loc.T("BUY ANOTHER BAY") + "  " + Ui.Credits(bay), Ui.Gold, () => BuyBay(), 22, 60);
            else Ui.Body(head, Loc.T("Your garage is as big as it gets."), 20);
            int working = game.GarageWorkSlot;
            for (int i = 0; i < p.Garage.Count; i++)
            {
                int slot = i;
                var car = p.Garage[i];
                var c = Card(i == working ? Ui.Teal : Ui.Dim);
                var st = Tuning.Stats(car.Model, g.Find(car));
                Ui.Heading(c, car.Model.Spec().DisplayName + (i == working ? "  (" + Loc.T("in the bay") + ")" : ""), Ui.Cream, 24);
                Ui.Body(c, $"{Loc.T("Class")} {st.Class} {st.Rating}", 20, Ui.Teal);
                if (i == 0) { Ui.Body(c, Loc.T("Your first car stays with you."), 19); continue; }
                if (i == working) { Ui.Body(c, Loc.T("Step out to sell the car you're in."), 19); continue; }
                Ui.Button(c, Loc.T("SELL") + "  " + Ui.Credits(GarageRules.ResaleValue(car.Model)), Ui.Sunset, () => SellCar(slot), 22, 56);
            }
            if (g.Aircraft.Count > 0)
            {
                var a = Card(Ui.Teal);
                Ui.Heading(a, Loc.T("Your aircraft"), Ui.Teal, 24);
                foreach (var (id, home) in g.Aircraft) Ui.Body(a, id.Spec().DisplayName, 20, Ui.Cream);
            }
        }

        public bool SellCar(int slot)
        {
            var p = game.Session.Progress;
            if (slot == game.GarageWorkSlot) return false;
            var model = slot >= 0 && slot < p.Garage.Count ? p.Garage[slot].Model : VehicleID.Vesper;
            var v = Dealers.Sell(p, slot, game.Session.Now);
            if (v == null) return false;
            game.GarageSlotRemoved(slot);
            Done(Loc.T("Sold the") + " " + model.Spec().DisplayName + " " + Loc.T("for") + " " + Ui.Credits(v.Value) + ".");
            return true;
        }

        public bool BuyBay()
        {
            var p = game.Session.Progress;
            var r = Dealers.BuyBay(p, game.Session.Now);
            if (r == Dealers.Refusal.NotEnoughCredits)
            {
                ShowShort(new JobQuote(Loc.T("Another garage bay"), Dealers.NextBayPrice(game.Garage10), p.Credits), new List<(string, int, Action)>(), () => BuyBay());
                return false;
            }
            if (r != null) return false;
            Done(Loc.T("One more bay. Room for another car."));
            return true;
        }

        // MARK: Short of cash

        Action retryJob;

        /// <summary>The job costs more than you have: the price, what you have, cheaper ways, and a button for cash.</summary>
        void ShowShort(JobQuote q, List<(string label, int price, Action act)> cheaper, Action retry)
        {
            ShortQuote = q;
            retryJob = retry;
            Ui.Clear(content);
            content.anchoredPosition = Vector2.zero;
            statsText = null; priceText = null;
            var c = Card(Ui.Danger);
            Ui.Heading(c, Loc.T("Short of cash"), Ui.Danger, 30);
            Ui.Body(c, q.Job, 22, Ui.Cream);
            Ui.Fact(c, Loc.T("Price"), Ui.Credits(q.Price), Ui.Cream, 24);
            Ui.Fact(c, Loc.T("You have"), Ui.Credits(q.Have), Ui.Gold, 24);
            Ui.Fact(c, Loc.T("Short by"), Ui.Credits(q.Short), Ui.Danger, 24);
            var p = game.Session.Progress;
            if (cheaper.Count > 0)
            {
                var o = Card(Ui.Teal);
                Ui.Heading(o, Loc.T("Cheaper options"), Ui.Teal, 24);
                foreach (var (label, price, act) in cheaper)
                {
                    var a = act;
                    var b = Ui.Button(o, label + "  " + Ui.Credits(price), price <= p.Credits ? Ui.Teal : Ui.Dim, () => { ShortQuote = null; a(); }, 20, 56);
                    b.Enabled = price <= p.Credits;
                }
            }
            var get = Card(Ui.Gold);
            Ui.Body(get, Loc.T("Earn it with side jobs, races and deliveries, or top up your cash."), 20);
            var row = Ui.Row(get, 62, 10);
            Ui.Size(Ui.Button(row.transform, Loc.T("GET CASH"), Ui.Gold, () => OfferTopUp(), 22, 58).Rt, 58, -1, 1);
            Ui.Size(Ui.Button(row.transform, Loc.T("BACK"), Ui.Dim, () => Show(Current), 22, 58).Rt, 58, 200, 0);
            Haptics.Warning();
        }

        /// <summary>The GET CASH button: the store's top-up sheet (it never opens on its own). The smoke test taps this.</summary>
        public void OfferTopUp()
        {
            var q = ShortQuote;
            if (q == null || q.Short <= 0) return;
            TopUpsOffered++;
            game.Garage10.TopUpsOffered++;
            CashTopUp.Offer(q.Short, q.Job, ok =>
            {
                LastTopUpResult = ok;
                if (!IsOpen) return;
                if (ok && game.Session.Progress.Credits >= q.Price) { ShortQuote = null; retryJob?.Invoke(); }
                else if (ok) Say(Loc.T("Cash added. Still a little short."));
            });
        }
    }
}
