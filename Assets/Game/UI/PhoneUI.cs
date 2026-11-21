using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// The in-game phone: slides up over the street (which waits while it's open). Apps: Map (the whole
    /// district, north up), Jobs (street work, the story jobs, the weekly Street Challenge), Garage (pick your
    /// car, the body shop), Business (your books and the businesses you can own), Radio and Settings.
    /// </summary>
    public sealed class PhoneUI
    {
        public enum App { Home, Map, Jobs, Garage, Business, Radio }

        public readonly Fader Fader;
        public event Action Closed;
        public App Current { get; private set; } = App.Home;
        readonly Bootstrap game;
        readonly RectTransform home, page, pageContent;
        readonly Text title, clock, message;
        readonly NeonButton back;
        MapView bigMap;
        RectTransform mapHolder;
        // Live bits.
        readonly List<(PropertyID id, Text till)> tills = new List<(PropertyID, Text)>();
        Text waitingText, radioTitle, radioArtist, radioStation;
        Image radioBar;
        NeonButton collectAll;
        float refresh, refreshClock;
        RadioTrack shownTrack;
        bool shownOn;
        int shownStation = -1;
        // Garage state.
        int paintSlot, paintColour, paintFinish;
        Text paintPrice;

        static readonly (App app, string name, string glyph, Color colour)[] Apps =
        {
            (App.Map, "MAP", "○", new Color(0.35f, 0.7f, 1f)),
            (App.Jobs, "JOBS", "$", new Color(1f, 0.84f, 0.3f)),
            (App.Garage, "GARAGE", "■", new Color(1f, 0.45f, 0.35f)),
            (App.Business, "BUSINESS", "▲", new Color(0.45f, 1f, 0.6f)),
            (App.Radio, "RADIO", "♪", new Color(1f, 0.3f, 0.72f)),
            (App.Home, "SETTINGS", "≡", new Color(0.8f, 0.8f, 0.9f)),
        };

        public PhoneUI(RectTransform parent, Bootstrap game)
        {
            this.game = game;
            var root = Ui.Rect("Phone", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -760));
            var dim = Ui.Dimmer(root, 0.5f);
            var close = dim.gameObject.AddComponent<Button>();
            close.transition = Selectable.Transition.None;
            close.onClick.AddListener(Close);

            var body = Ui.Panel(root, "Body", new Color(0.02f, 0.02f, 0.05f, 0.98f), Ui.Teal);
            Ui.Place(body.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(1180, 700));
            var screen = Ui.Panel(body.rectTransform, "Screen", new Color(0.07f, 0.05f, 0.14f, 1f), null);
            Ui.Stretch(screen.rectTransform, 18, 18, 18, 18);
            var bar = Ui.Rect("Bar", screen.rectTransform);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1);
            bar.sizeDelta = new Vector2(0, 84); bar.anchoredPosition = Vector2.zero;
            back = Ui.Button(bar, "‹ HOME", Ui.Teal, () => Open(App.Home), 26);
            Ui.Place(back.Rt, new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(200, 62));
            title = Ui.Label(bar, "", 36, Ui.Cream, TextAnchor.MiddleCenter);
            Ui.Stretch(title.rectTransform, 230, 230, 0, 0);
            clock = Ui.Label(bar, "", 26, Ui.Dim, TextAnchor.MiddleRight);
            Ui.Stretch(clock.rectTransform, 0, 140, 0, 0);
            var x = Ui.Button(bar, "X", Ui.Magenta, Close, 30);
            Ui.Place(x.Rt, new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(100, 62));

            home = Ui.Rect("Home", screen.rectTransform);
            Ui.Stretch(home, 60, 60, 120, 50);
            var grid = home.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(310, 220);
            grid.spacing = new Vector2(40, 36);
            grid.childAlignment = TextAnchor.MiddleCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            foreach (var a in Apps)
            {
                var appCopy = a;
                var tile = Ui.Panel(home, a.name, new Color(a.colour.r * 0.16f, a.colour.g * 0.16f, a.colour.b * 0.16f, 1f), a.colour);
                var glyph = Ui.Label(tile.rectTransform, a.glyph, 84, a.colour, TextAnchor.MiddleCenter);
                Ui.Stretch(glyph.rectTransform, 0, 0, 10, 60);
                var name = Ui.Label(tile.rectTransform, a.name, 30, Ui.Cream, TextAnchor.LowerCenter);
                Ui.Stretch(name.rectTransform, 0, 0, 0, 22);
                var b = tile.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    Ui.Clicked?.Invoke();
                    if (appCopy.name == "SETTINGS") game.OpenSettings();
                    else Open(appCopy.app);
                });
                tile.gameObject.AddComponent<PressScale>();
            }

            page = Ui.Rect("Page", screen.rectTransform);
            Ui.Stretch(page, 26, 26, 96, 70);
            pageContent = Ui.Scroll(page, 14, 6);
            mapHolder = Ui.Rect("MapHolder", screen.rectTransform);
            Ui.Stretch(mapHolder, 26, 26, 96, 70);
            message = Ui.Label(screen.rectTransform, "", 24, Ui.Sunset, TextAnchor.MiddleCenter, false);
            message.rectTransform.anchorMin = new Vector2(0, 0); message.rectTransform.anchorMax = new Vector2(1, 0);
            message.rectTransform.pivot = new Vector2(0.5f, 0);
            message.rectTransform.sizeDelta = new Vector2(-40, 60);
            message.rectTransform.anchoredPosition = new Vector2(0, 6);
            Open(App.Home);
        }

        public bool IsOpen => Fader.Shown;

        public void Show(App app = App.Home)
        {
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
            Open(app);
        }

        public void Close()
        {
            if (!Fader.Shown) return;
            Fader.Show(false);
            Closed?.Invoke();
        }

        void Say(string s) => message.text = s ?? "";

        public void Open(App app)
        {
            Current = app;
            tills.Clear();
            waitingText = null; radioTitle = null; radioBar = null; collectAll = null; paintPrice = null; shownTrack = null; shownStation = -1;
            message.text = "";
            bool isHome = app == App.Home;
            home.gameObject.SetActive(isHome);
            page.gameObject.SetActive(!isHome && app != App.Map);
            mapHolder.gameObject.SetActive(app == App.Map);
            back.Active = !isHome;
            title.text = isHome ? "PHONE" : app.ToString().ToUpperInvariant();
            Ui.Clear(pageContent);
            pageContent.anchoredPosition = Vector2.zero;
            switch (app)
            {
                case App.Map: BuildMap(); break;
                case App.Jobs: BuildJobs(); break;
                case App.Garage: BuildGarage(); break;
                case App.Business: BuildBusiness(); break;
                case App.Radio: BuildRadio(); break;
            }
        }

        public void Tick(float dt)
        {
            Fader.Tick(dt);
            if (!Fader.Visible) return;
            refreshClock -= dt;
            if (refreshClock <= 0) { refreshClock = 1f; clock.text = game.ClockText; }
            if (Current == App.Map && bigMap != null)
                bigMap.Update(game.City, 0, game.PlayerYaw, game.Missions.Active ? game.Missions.ActiveZones() : null, dt);
            if (Current == App.Radio && radioBar != null)
            {
                radioBar.fillAmount = (float)game.Audio.TrackProgress;
                var t = game.Audio.NowPlaying;
                if (!ReferenceEquals(t, shownTrack) || game.Audio.RadioOn != shownOn || game.Audio.Station != shownStation)
                {
                    shownTrack = t; shownOn = game.Audio.RadioOn; shownStation = game.Audio.Station;
                    radioStation.text = game.Audio.StationName.ToUpperInvariant();
                    radioTitle.text = t?.Title ?? (game.Audio.RadioOn ? "Tuning in…" : "Radio off");
                    radioArtist.text = t == null ? "" : $"{t.Artist}  ·  {t.Mood} · {t.Bpm:0} bpm";
                }
            }
            refresh -= dt;
            if (refresh <= 0 && Current == App.Business)
            {
                refresh = 0.5f;
                var p = game.Session.Progress;
                int hustle = p.Skills.Level(Skill.Hustle);
                foreach (var (id, till) in tills)
                {
                    var o = Properties.Owned(id, p);
                    if (o == null) continue;
                    var t = Properties.TillOf(o, hustle, game.Session.Now);
                    till.text = t.IsFull ? $"Till full: {Ui.Credits(t.Profit)} profit" : $"In the till: {Ui.Credits(t.Profit)} profit ({t.Hours:0.0} h)";
                    till.color = t.IsFull ? Ui.Sunset : Ui.Cream;
                }
                int waiting = Properties.Waiting(p, game.Session.Now);
                if (waitingText != null) waitingText.text = Ui.Credits(waiting);
                if (collectAll != null) { collectAll.Enabled = waiting > 0; collectAll.SetLabel(waiting > 0 ? $"COLLECT EVERYTHING (+{Ui.Credits(waiting)})" : "TILLS ARE EMPTY"); }
            }
        }

        // MARK: Map

        void BuildMap()
        {
            if (bigMap == null)
            {
                bigMap = new MapView(mapHolder, game.City.District, 520, false);
                Ui.Place(bigMap.Rt, new Vector2(0, 0.5f), new Vector2(30, 0), new Vector2(520, 520));
                var legend = Ui.Rect("Legend", mapHolder);
                Ui.Place(legend, new Vector2(1, 1), new Vector2(-10, -20), new Vector2(480, 520));
                Ui.Column(legend, 10);
                Ui.Heading(legend, "Port Aurora Docks", Ui.Teal, 34);
                Ui.Body(legend, "<color=#FFFFFF>▲</color> You\n<color=#FFD54D>♦</color> Where the job wants you\n<color=#40F5EE>S</color> The Safehouse (your garage)\n<color=#FF5561>●</color> Harbor Patrol (flashing: chasing you)", 26, Ui.Cream);
                Ui.Body(legend, "North is up. The docks and piers are south, Hillside and Overlook Park north, the Alleys west and East Harbor past Neon Row.", 22);
            }
            bigMap.Update(game.City, 0, game.PlayerYaw, game.Missions.Active ? game.Missions.ActiveZones() : null, 0);
        }

        // MARK: Jobs

        RectTransform Card(Color rim)
        {
            var card = Ui.Panel(pageContent, "Card", Ui.Card, rim);
            Ui.Column(card.rectTransform, 8, 18);
            return card.rectTransform;
        }

        void JobCard(MissionDef def, bool locked, string extra, bool canTake, string why)
        {
            var c = Card(locked ? Ui.Dim : Ui.Gold);
            Ui.Heading(c, def.Title, locked ? Ui.Dim : Ui.Gold, 32);
            Ui.Body(c, def.Brief, 22);
            var pay = def.TimeLimit is double l ? $"{def.Kind.Label()}  ·  pays {Ui.Credits(def.BaseReward)}+  ·  {l:0} s on the clock" : $"{def.Kind.Label()}  ·  pays {Ui.Credits(def.BaseReward)}+  ·  no clock";
            Ui.Body(c, pay + (extra != null ? "\n" + extra : ""), 22, Ui.Teal);
            var take = Ui.Button(c, locked ? why : canTake ? "TAKE THE JOB" : why, Ui.Gold, () =>
            {
                game.StartJob(def);
            }, 28, 70);
            take.Enabled = !locked && canTake;
        }

        void BuildJobs()
        {
            var p = game.Session.Progress;
            var city = game.City;
            if (game.Missions.Active)
            {
                var d = game.Missions.Def;
                var c = Card(Ui.Teal);
                Ui.Heading(c, "On the job: " + d.Title, Ui.Teal, 30);
                Ui.Body(c, game.Missions.ObjectiveLine, 24, Ui.Cream);
                Ui.Button(c, "DROP THIS JOB", Ui.Danger, () => { game.QuitJob(); Open(App.Jobs); }, 26, 66);
            }
            bool busy = game.Missions.Active;
            bool inCar = city.CurrentVehicle != null;
            int level = p.RepLevel;
            Ui.Heading(pageContent, $"Street work   ·   rep level {level}", Ui.Magenta, 32);
            Ui.Body(pageContent, "Quick paid work that starts right where you are. The board changes after every job.", 22);
            foreach (var def in game.Missions.Board(city))
            {
                bool needsCar = def.Kind == MissionKind.Taxi;
                JobCard(def, false, null, !busy && (!needsCar || inCar), busy ? "FINISH YOUR JOB FIRST" : "GET IN A CAR FIRST");
            }
            Ui.Heading(pageContent, "Story jobs", Ui.Magenta, 32);
            foreach (var def in Missions.All)
            {
                bool locked = level < def.RequiredRepLevel;
                string best = p.MissionBests.TryGetValue(def.Id.RawValue(), out var b)
                    ? $"Done {b.TimesCompleted}×  ·  best {b.BestScore:N0} pts" + (b.BestTime is double bt ? $" in {bt:0.0} s" : "") : null;
                JobCard(def, locked, best, !busy, busy ? "FINISH YOUR JOB FIRST" : $"NEEDS REP LEVEL {def.RequiredRepLevel}");
            }
            // The weekly challenge.
            int week = StreetChallenge.Week(DateTime.UtcNow);
            var challenge = StreetChallenge.Def(week, city.District);
            var state = StreetChallenge.State(week, p);
            string line = state.BestTime is double bestTime ? $"Your best this week: {bestTime:0.0} s" + (state.Medal is Medal m ? $" ({m.Label()})" : "") : "No run yet this week";
            Ui.Heading(pageContent, "Street Challenge", Ui.Magenta, 32);
            JobCard(challenge, level < challenge.RequiredRepLevel, line + $"  ·  lifetime golds: {state.Golds}", !busy && inCar,
                    level < challenge.RequiredRepLevel ? "NEEDS REP LEVEL 1" : busy ? "FINISH YOUR JOB FIRST" : "GET IN A CAR FIRST");
        }

        // MARK: Garage

        void BuildGarage()
        {
            var p = game.Session.Progress;
            var city = game.City;
            paintSlot = Mathf.Clamp(paintSlot, 0, p.Garage.Count - 1);
            if (city.CurrentVehicle is CityVehicle v && !v.Owned && game.InSafehouse && v.Model != VehicleID.HarborPatrol)
            {
                var c = Card(Ui.Gold);
                Ui.Heading(c, $"Keep the {v.Spec.DisplayName}?", Ui.Gold, 30);
                Ui.Body(c, $"You're in the Safehouse garage. Keep it and it's yours: worth {Ui.Credits(v.Model.MarketValue())} as an asset. Slots used: {p.Garage.Count}/{GarageRules.Slots}.", 22);
                var keep = Ui.Button(c, p.Garage.Count < GarageRules.Slots ? "KEEP IT" : "GARAGE FULL", Ui.Gold, () =>
                {
                    Say(game.KeepCurrentCar() ? "It's yours now. Find it in the list below." : "No room in the garage.");
                    Open(App.Garage);
                }, 28, 70);
                keep.Enabled = p.Garage.Count < GarageRules.Slots;
            }
            Ui.Heading(pageContent, $"Your cars ({p.Garage.Count}/{GarageRules.Slots})", Ui.Magenta, 32);
            for (int i = 0; i < p.Garage.Count; i++)
            {
                int slot = i;
                var car = p.Garage[i];
                var row = Ui.Row(pageContent, 86, 14);
                var chip = Ui.Rect("Paint", row.transform);
                var ci = chip.gameObject.AddComponent<Image>();
                ci.sprite = Ui.Circle; ci.color = Ui.ToColor(PaintShop.ColourOf(car)); ci.preserveAspect = true;
                Ui.Size(ci, 60, 60, 0);
                var name = Ui.Label(row.transform, $"{car.Model.Spec().DisplayName}\n<size=20><color=#FFFFFF99>{(car.Colour < 0 ? PaintShop.Colours[0].Name : PaintShop.Colours[car.Colour].Name)} {car.Finish.Label().ToLowerInvariant()}  ·  worth {Ui.Credits(car.Model.MarketValue())}</color></size>", 28, Ui.Cream);
                Ui.Size(name, -1, -1, 1);
                bool selected = p.SelectedVehicle == i;
                var pick = Ui.Button(row.transform, selected ? "DRIVING" : "DRIVE", Ui.Teal, () => { game.Session.SelectCar(slot); Say($"The {car.Model.Spec().DisplayName} waits at the Safehouse next time you start there."); Open(App.Garage); }, 24, 70);
                Ui.Size(pick.Rt, -1, 170, 0);
                pick.Enabled = !selected;
                var paintButton = Ui.Button(row.transform, paintSlot == i ? "PAINTING" : "PAINT", Ui.Sunset, () => { paintSlot = slot; Open(App.Garage); }, 24, 70);
                Ui.Size(paintButton.Rt, -1, 170, 0);
            }

            // Body shop.
            var target = p.Garage[paintSlot];
            paintColour = target.Colour < 0 ? 0 : target.Colour;
            paintFinish = (int)target.Finish;
            var shop = Card(Ui.Sunset);
            Ui.Heading(shop, $"Body shop: {target.Model.Spec().DisplayName}", Ui.Sunset, 32);
            var colours = new Color[PaintShop.Colours.Count];
            for (int i = 0; i < colours.Length; i++) colours[i] = Ui.ToColor(PaintShop.Colours[i].Colour);
            Ui.Swatches(shop, "Colour", colours, paintColour, i => { paintColour = i; ShowPrice(); });
            Ui.Choice(shop, "Finish", new[] { "Gloss", "Metallic", "Matte" }, paintFinish, i => { paintFinish = i; ShowPrice(); }, Ui.Sunset);
            paintPrice = Ui.Body(shop, "", 24, Ui.Cream);
            Ui.Button(shop, "RESPRAY", Ui.Sunset, () =>
            {
                var r = game.Session.Respray(paintSlot, paintColour, (PaintFinish)paintFinish);
                if (r == null) { game.RefreshOwnedPaint(); game.Audio.MenuCue(Cue.Cash); Say($"Fresh paint: {PaintShop.Colours[paintColour].Name} {((PaintFinish)paintFinish).Label().ToLowerInvariant()}."); Open(App.Garage); }
                else Say(r == PaintShop.Refusal.SameAsNow ? "That's the paint it has now." : r == PaintShop.Refusal.NotEnoughCredits ? $"You need {Ui.Credits(PaintShop.Price((PaintFinish)paintFinish))} for that." : "Can't do that one.");
            }, 28, 72);
            ShowPrice();
        }

        void ShowPrice()
        {
            if (paintPrice == null) return;
            var f = (PaintFinish)paintFinish;
            paintPrice.text = $"{PaintShop.Colours[paintColour].Name}, {f.Label().ToLowerInvariant()}: {Ui.Credits(PaintShop.Price(f))} (paint {Ui.Credits(PaintShop.ResprayPrice)} + finish {Ui.Credits(PaintShop.FinishPrice(f))}). You have {Ui.Credits(game.Session.Progress.Credits)}.";
        }

        // MARK: Business

        void BuildBusiness()
        {
            var p = game.Session.Progress;
            var books = p.Books;
            double now = game.Session.Now;
            int hustle = p.Skills.Level(Skill.Hustle);
            var top = Card(Ui.Good);
            Ui.Heading(top, "This is your business", Ui.Good, 32);
            Ui.Fact(top, "Cash", Ui.Credits(p.Credits), Ui.Gold);
            waitingText = Ui.Fact(top, "In the tills", Ui.Credits(Properties.Waiting(p, now)), Ui.Good);
            Ui.Fact(top, "Invested in businesses", Ui.Credits(books.Invested));
            Ui.Fact(top, "Money in (lifetime)", Ui.Credits(books.Income));
            Ui.Fact(top, "Money out (lifetime)", Ui.Credits(books.Expenses));
            Ui.Fact(top, "Profit", Ui.Credits(books.Profit), books.Profit >= 0 ? Ui.Good : Ui.Danger);
            Ui.Fact(top, "Margin", books.Margin is double m ? $"{Mathf.RoundToInt((float)m * 100)}%" : "—");
            Ui.Fact(top, "Net worth (cash + cars + businesses)", Ui.Credits(p.NetWorth), Ui.Teal);
            Ui.Body(top, "Profit is what you keep after costs. Margin is the share of each credit earned that you keep. Buying a business is an investment, not a cost: the books keep it apart from spending.", 21);
            collectAll = Ui.Button(pageContent, "COLLECT EVERYTHING", Ui.Good, () =>
            {
                var t = game.Session.CollectAll();
                if (t.Revenue > 0) { game.Audio.MenuCue(Cue.Cash); Haptics.Success(); }
                Say(t.Revenue > 0 ? $"Took {Ui.Credits(t.Revenue)} in, paid {Ui.Credits(t.Costs)} in running costs: {Ui.Credits(t.Profit)} profit." : "The tills are empty.");
                Open(App.Business);
            }, 28, 74);

            foreach (var id in PropertyIDExtensions.AllCases)
            {
                var spec = id.Spec();
                var owned = Properties.Owned(id, p);
                int level = owned?.Level ?? 1;
                var c = Card(owned != null ? Ui.Teal : Ui.Dim);
                Ui.Heading(c, owned != null ? $"{spec.Name}  ·  level {owned.Level}" : spec.Name, owned != null ? Ui.Teal : Ui.Cream, 30);
                Ui.Body(c, spec.Blurb, 21);
                Ui.Fact(c, "Profit per business hour", Ui.Credits(Mathf.RoundToInt((float)Properties.ProfitPerHour(id, level, hustle))), Ui.Good, 24);
                Ui.Fact(c, "Running costs", $"{Mathf.RoundToInt((float)spec.CostShare * 100)}% of sales", Ui.Cream, 24);
                Ui.Fact(c, "Pays itself back in", $"{Mathf.RoundToInt((float)Properties.PaybackHours(id))} h of play", Ui.Cream, 24);
                if (owned != null)
                {
                    var t = Properties.TillOf(owned, hustle, now);
                    var till = Ui.Body(c, "", 24, Ui.Cream);
                    tills.Add((id, till));
                    Ui.Body(c, $"Made {Ui.Credits(owned.LifetimeProfit)} profit so far on {Ui.Credits(owned.Invested)} invested.", 21);
                    var row = Ui.Row(c, 70, 12);
                    var collect = Ui.Button(row.transform, "COLLECT", Ui.Good, () =>
                    {
                        var r = game.Session.CollectBusiness(id);
                        if (r is Properties.Till got) { game.Audio.MenuCue(Cue.Cash); Say($"{spec.Name}: {Ui.Credits(got.Revenue)} sales − {Ui.Credits(got.Costs)} costs = {Ui.Credits(got.Profit)} profit."); }
                        else Say("Nothing in the till yet.");
                        Open(App.Business);
                    }, 24, 66);
                    Ui.Size(collect.Rt, -1, -1, 1);
                    if (Properties.UpgradePrice(owned) is int price)
                    {
                        var up = Ui.Button(row.transform, $"UPGRADE · {Ui.Credits(price)}", Ui.Sunset, () => { Say(game.Session.UpgradeBusiness(id)); Open(App.Business); }, 24, 66);
                        Ui.Size(up.Rt, -1, -1, 1);
                    }
                    var sell = Ui.Button(row.transform, $"SELL · {Ui.Credits(Properties.ResaleValue(owned))}", Ui.Cream, () =>
                    {
                        if (game.Session.SellBusiness(id) is int v) Say($"Sold the {spec.Name} for {Ui.Credits(v)} (60% of what went into it).");
                        Open(App.Business);
                    }, 24, 66);
                    Ui.Size(sell.Rt, -1, -1, 1);
                }
                else
                {
                    bool locked = p.RepLevel < spec.RequiredRepLevel;
                    var buy = Ui.Button(c, locked ? $"NEEDS REP LEVEL {spec.RequiredRepLevel}" : $"BUY · {Ui.Credits(spec.Price)}", Ui.Magenta, () =>
                    {
                        var msg = game.Session.BuyBusiness(id);
                        if (Properties.Owned(id, game.Session.Progress) != null) { game.Audio.MenuCue(Cue.Cash); Haptics.Success(); }
                        Say(msg);
                        Open(App.Business);
                    }, 26, 70);
                    buy.Enabled = !locked;
                }
            }
            Ui.Body(pageContent, $"A business hour is {Properties.SecondsPerHour:0} seconds of play. Tills fill for {Properties.TillHours[0]:0} hours ({Properties.TillHours[2]:0} at level 3), then stop until you collect. Your Hustle skill adds 5% a level.", 21);
            Ui.Heading(pageContent, "Money tips", Ui.Magenta, 30);
            Lesson("Revenue isn't profit", "Revenue is everything a sale brings in. Profit is what's left after what it cost to make that sale: supplies, wages, rent, repairs.", books.Total(LedgerCategory.JobPay) > 0);
            Lesson("Passive income", "A business you own keeps taking money while you do something else. It isn't free money: you paid up front, and running costs come out of every sale.", p.Properties.Count > 0);
            Lesson("Payback period", "Divide what a business cost by its profit per hour and you get how long it takes to earn the money back. After that, every hour is profit.", p.Properties.Exists(o => o.LifetimeProfit > 0));
            Lesson("Cash vs assets", "Cars and businesses are assets: worth money, but not money yet. Selling turns them into cash, usually for less than they're worth.", p.Garage.Count >= 2 || p.Properties.Count > 0);
            Lesson("Fines are a cost of risk", "A ticket or impound fee comes straight out of profit. Businesses budget for risks and work to keep them rare.", books.Total(LedgerCategory.Fines) < 0);
        }

        void Lesson(string head, string text, bool unlocked)
        {
            var c = Card(unlocked ? Ui.Sunset : new Color(1, 1, 1, 0.2f));
            Ui.Heading(c, unlocked ? head : "Locked tip", unlocked ? Ui.Sunset : Ui.Dim, 26);
            Ui.Body(c, unlocked ? text : "Keep playing to unlock it.", 21);
        }

        // MARK: Radio

        void BuildRadio()
        {
            var audio = game.Audio;
            var now = Card(Ui.Magenta);
            radioStation = Ui.Heading(now, audio.StationName.ToUpperInvariant(), Ui.Magenta, 38);
            radioTitle = Ui.Heading(now, "", Ui.Cream, 32);
            radioArtist = Ui.Body(now, "", 24, Ui.Dim);
            var barBack = Ui.Panel(now, "Bar", new Color(1, 1, 1, 0.1f), null, false);
            Ui.Size(barBack, 14);
            var fill = Ui.Rect("Fill", barBack.rectTransform);
            Ui.Stretch(fill);
            radioBar = fill.gameObject.AddComponent<Image>();
            radioBar.sprite = Ui.Rounded; radioBar.type = Image.Type.Filled; radioBar.fillMethod = Image.FillMethod.Horizontal; radioBar.color = Ui.Magenta;
            var row = Ui.Row(now, 76, 12);
            Ui.Size(Ui.Button(row.transform, "‹‹ BACK", Ui.Magenta, () => audio.PreviousTrack(), 26, 70).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, "STATION", Ui.Teal, () => { game.CycleStation(); Open(App.Radio); }, 26, 70).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, "NEXT ››", Ui.Magenta, () => audio.NextTrack(), 26, 70).Rt, -1, -1, 1);
            Ui.Switch(now, "Radio on", audio.RadioOn, on => game.SetRadio(on));
            Ui.Body(now, "The radio plays while you're in a car. Every track is original, made on your phone as you listen.", 21);
            foreach (var station in AuroraFM.Stations)
            {
                Ui.Heading(pageContent, station.Name, Ui.Teal, 30);
                Ui.Body(pageContent, station.Tagline, 21);
                foreach (int ti in station.Tracks)
                {
                    var t = AuroraFM.Tracks[ti];
                    int index = ti;
                    var b = Ui.Button(pageContent, $"{t.Title}  —  {t.Artist}", Ui.Cream, () => { audio.Play(index); game.SetRadio(true); }, 24, 66);
                    b.Text.alignment = TextAnchor.MiddleLeft;
                }
            }
        }
    }
}
