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
    /// car, the body shop), Business (your books, savings and the businesses you can own), Radio, Dealer (buy and
    /// test-drive cars), Homes (places in other neighbourhoods), Mechanic (upgrades, repairs, rims, Dex), Trophies
    /// (trophies and records), Gallery (photo mode shots, kept in the app) and Settings. Round 5: Taxi (a cab to any
    /// neighbourhood you've found), Aurora (the Port Aurora completion list), a tap on the Map sets the GPS waypoint, and
    /// the Jobs app adds deliveries, tow work, Juno's chapter and the street race series. Round 6 (UI/PhoneRound6.cs):
    /// Messages (texts from contacts, with job links and unread badges), Help (searchable), the Map's place icons,
    /// legend and filters, and the Radio app's station picker; the home screen scrolls, six apps to a row.
    /// </summary>
    public sealed partial class PhoneUI
    {
        public enum App { Home, Map, Jobs, Garage, Business, Radio, Dealer, Homes, Mechanic, Trophies, Gallery, Taxi, Aurora, Messages, Help, Life, News,
            // Round 7 (UI/SocialPhone.cs).
            Friends, Challenges, Dog,
            // Round 7 side hustles (UI/HustlePhone.cs).
            Rideshare, Hustle, Flips,
            // Round 8 events and collectibles (UI/EventsPhone.cs).
            Calendar, Collect,
            // Round 9 combat (UI/CombatPhone.cs).
            Crews,
            // Round 9 loot (UI/LootPhone.cs).
            Loot,
            // Round 10 racing (Racing/RacingPhone.cs).
            Racing }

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

        static readonly (App app, string name, Icons.Kind icon, Color colour)[] Apps =
        {
            (App.Map, "MAP", Icons.Kind.Map, new Color(0.35f, 0.7f, 1f)),
            (App.Messages, "MESSAGES", Icons.Kind.Messages, new Color(0.45f, 1f, 0.6f)),
            (App.Jobs, "JOBS", Icons.Kind.Jobs, new Color(1f, 0.84f, 0.3f)),
            (App.Garage, "GARAGE", Icons.Kind.Garage, new Color(1f, 0.45f, 0.35f)),
            (App.Business, "BUSINESS", Icons.Kind.Business, new Color(0.45f, 1f, 0.6f)),
            (App.Dealer, "DEALER", Icons.Kind.Dealer, new Color(1f, 0.62f, 0.25f)),
            (App.Homes, "HOMES", Icons.Kind.Homes, new Color(0.25f, 0.96f, 0.93f)),
            (App.Mechanic, "MECHANIC", Icons.Kind.Mechanic, new Color(0.75f, 0.78f, 0.85f)),
            (App.Trophies, "TROPHIES", Icons.Kind.Trophies, new Color(1f, 0.84f, 0.3f)),
            (App.Radio, "RADIO", Icons.Kind.Radio, new Color(1f, 0.3f, 0.72f)),
            (App.Gallery, "GALLERY", Icons.Kind.Gallery, new Color(0.62f, 0.5f, 1f)),
            (App.Taxi, "TAXI", Icons.Kind.Taxi, new Color(1f, 0.78f, 0.15f)),
            (App.Aurora, "AURORA", Icons.Kind.Compass, new Color(0.4f, 0.9f, 1f)),
            (App.Help, "HELP", Icons.Kind.Help, new Color(1f, 0.95f, 0.6f)),
            // Round 6 life sim (UI/PhoneLifeSim.cs).
            (App.Life, "LIFE", Icons.Kind.Gym, new Color(0.62f, 0.5f, 1f)),
            (App.News, "NEWS", Icons.Kind.Messages, new Color(1f, 0.3f, 0.72f)),
            // Round 7: friends and hangouts, daily challenges, the dog (UI/SocialPhone.cs).
            (App.Friends, "FRIENDS", Icons.Kind.Player, new Color(0.45f, 1f, 0.6f)),
            (App.Challenges, "CHALLENGES", Icons.Kind.Star, new Color(1f, 0.84f, 0.3f)),
            (App.Dog, "DOG", Icons.Kind.House, new Color(1f, 0.62f, 0.25f)),
            // Round 7 side hustles (UI/HustlePhone.cs).
            (App.Rideshare, Rideshare.AppName.ToUpperInvariant(), Icons.Kind.Taxi, new Color(1f, 0.84f, 0.3f)),
            (App.Hustle, "HUSTLE", Icons.Kind.Jobs, new Color(0.45f, 1f, 0.6f)),
            (App.Flips, "FLIPS", Icons.Kind.Homes, new Color(0.25f, 0.96f, 0.93f)),
            // Round 8 events and collectibles (UI/EventsPhone.cs).
            (App.Calendar, "CALENDAR", Icons.Kind.Star, new Color(1f, 0.62f, 0.25f)),
            (App.Collect, "COLLECT", Icons.Kind.Compass, new Color(1f, 0.3f, 0.72f)),
            // Round 9: crews (UI/CombatPhone.cs).
            (App.Crews, "CREWS", Icons.Kind.Player, new Color(1f, 0.32f, 0.4f)),
            // Round 9 loot (UI/LootPhone.cs).
            (App.Loot, "LOOT", Icons.Kind.Business, new Color(1f, 0.8f, 0.3f)),
            // Round 10: street racing (Racing/RacingPhone.cs).
            (App.Racing, "RACING", Icons.Kind.Star, new Color(1f, 0.25f, 0.68f)),
            (App.Home, "SETTINGS", Icons.Kind.Settings, new Color(0.8f, 0.8f, 0.9f)),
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
            back = Ui.Button(bar, "< HOME", Ui.Teal, () => Open(App.Home), 26);
            Ui.Place(back.Rt, new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(200, 62));
            title = Ui.Label(bar, "", 36, Ui.Cream, TextAnchor.MiddleCenter);
            Ui.Stretch(title.rectTransform, 230, 230, 0, 0);
            clock = Ui.Label(bar, "", 26, Ui.Dim, TextAnchor.MiddleRight);
            Ui.Stretch(clock.rectTransform, 0, 140, 0, 0);
            var x = Ui.Button(bar, "X", Ui.Magenta, Close, 30);
            Ui.Place(x.Rt, new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(100, 62));

            home = Ui.Rect("Home", screen.rectTransform);
            Ui.Stretch(home, 30, 30, 100, 24);
            // Fits the phone screen on every landscape iPhone (1316 canvas units wide at 16:9 down to the notch models).
            // Round 6: six apps to a row in a scrolling grid, so more apps never push off the screen.
            var gridRt = HomeGrid(home);
            foreach (var a in Apps)
            {
                var appCopy = a;
                var tile = Ui.Panel(gridRt, a.name, new Color(a.colour.r * 0.16f, a.colour.g * 0.16f, a.colour.b * 0.16f, 1f), a.colour);
                var icon = Icons.Add(tile.rectTransform, a.icon, a.colour, 60);
                Ui.Place(icon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -12), new Vector2(60, 60));
                var name = Ui.Label(tile.rectTransform, a.name, 21, Ui.Cream, TextAnchor.LowerCenter);
                Ui.Stretch(name.rectTransform, 0, 0, 0, 12);
                if (a.app == App.Messages) AddBadge(tile.rectTransform);
                RegisterTile(a.app, a.name, tile.rectTransform);   // Round 8: unlocks and badges (UI/PhoneRound8.cs)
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
            BuildRound8(screen.rectTransform, bar);   // Round 8: bell, notification centre, intro cards, swipe down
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

        /// <summary>Round 8 pages (UI/EventsPhone.cs; compiles away without it).</summary>
        partial void BuildEvents8(App app);
        /// <summary>Round 9 crews page (UI/CombatPhone.cs).</summary>
        partial void BuildCombat9();
        /// <summary>Round 9 loot page (UI/LootPhone.cs).</summary>
        partial void BuildLoot9(App app);
        /// <summary>Round 10 racing page (Racing/RacingPhone.cs).</summary>
        partial void BuildRacing10();

        public void Open(App app)
        {
            Current = app;
            tills.Clear();
            waitingText = null; radioTitle = null; radioBar = null; collectAll = null; paintPrice = null; shownTrack = null; shownStation = -1;
            ReleaseThumbs();
            ClearHustlePage();
            message.text = "";
            bool isHome = app == App.Home;
            home.gameObject.SetActive(isHome);
            page.gameObject.SetActive(!isHome && app != App.Map);
            mapHolder.gameObject.SetActive(app == App.Map);
            back.Active = !isHome;
            title.text = Loc.T(isHome ? "PHONE" : app.ToString().ToUpperInvariant());
            BeforeOpen8(app);   // Round 8: unlock if opened another way, read its notices, intro card, tiles
            Ui.Clear(pageContent);
            pageContent.anchoredPosition = Vector2.zero;
            switch (app)
            {
                case App.Map: BuildMap(); break;
                case App.Jobs: BuildJobs(); break;
                case App.Garage: BuildGarage(); break;
                case App.Business: BuildBusiness(); break;
                case App.Radio: BuildRadio(); break;
                case App.Dealer: BuildDealer(); break;
                case App.Homes: BuildHomes(); break;
                case App.Mechanic: BuildMechanic(); break;
                case App.Trophies: BuildTrophies(); break;
                case App.Gallery: BuildGallery(); break;
                case App.Taxi: BuildTaxi(); break;
                case App.Aurora: BuildAurora(); break;
                case App.Messages: BuildMessages(); BuildMessagesSocial(); break;
                case App.Help: BuildHelp(); break;
                case App.Life: BuildLife(); break;
                case App.News: BuildNews(); break;
                case App.Friends: BuildFriends(); break;
                case App.Challenges: BuildChallenges(); break;
                case App.Dog: BuildDog(); break;
                case App.Rideshare: BuildRideshare(); break;
                case App.Hustle: BuildHustle(); break;
                case App.Flips: BuildFlips(); break;
                case App.Calendar: case App.Collect: BuildEvents8(app); break;   // Round 8 (UI/EventsPhone.cs)
                case App.Crews: BuildCombat9(); break;   // Round 9 (UI/CombatPhone.cs)
                case App.Loot: BuildLoot9(app); break;   // Round 9 (UI/LootPhone.cs)
                case App.Racing: BuildRacing10(); break;   // Round 10 (Racing/RacingPhone.cs)
            }
            Opened?.Invoke();
        }

        /// <summary>A page was built (the game-controller layer picks a button to focus).</summary>
        public event Action Opened;

        public void Tick(float dt)
        {
            Fader.Tick(dt);
            if (!Fader.Visible) return;
            TickRound6(dt);
            Tick8(dt);   // Round 8: tile and bell badges
            TickHustlePages(dt);   // Round 7: the dashboard charts, the Gullway page
            refreshClock -= dt;
            if (refreshClock <= 0) { refreshClock = 1f; clock.text = game.ClockText; }
            if (Current == App.Map && bigMap != null)
            {
                bigMap.SetRoute(game.Gps, game.Session.Progress.Log.Waypoint);
                bigMap.Update(game.City, 0, game.PlayerYaw, game.Missions.Active ? game.Missions.ActiveZones() : null, dt);
            }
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
                    var t = Properties.TillFor(p, o, game.Session.Now);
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
                bigMap.Tapped += at =>
                {
                    game.SetWaypoint(at);
                    Say($"Waypoint set: {game.City.District.NeighborhoodName(at)}. Follow the blue line.");
                };
                var legend = Ui.Rect("Legend", mapHolder);
                Ui.Place(legend, new Vector2(1, 1), new Vector2(-10, -10), new Vector2(520, 530));
                BuildMapPanel(legend);
            }
            bigMap.SetHomes(game.HomeSpots);
            bigMap.SetPlaces(game.Places, game.Session.Ux.MapFilters);
            bigMap.SetRoute(game.Gps, game.Session.Progress.Log.Waypoint);
            bigMap.Update(game.City, 0, game.PlayerYaw, game.Missions.Active ? game.Missions.ActiveZones() : null, 0);
        }

        void LegendRow(Transform parent, Icons.Kind icon, Color c, string text)
        {
            var row = Ui.Row(parent, 40, 12);
            var img = Icons.Add(row.transform, icon, c, 32);
            Ui.Size(img, 32, 32, 0);
            var l = Ui.Label(row.transform, text, 24, Ui.Cream, TextAnchor.MiddleLeft, false);
            Ui.Size(l, -1, -1, 1);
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
            // Round 5: food deliveries (a scooter is lent) and tow work (once Juno opens it up).
            foreach (var def in game.Missions.CityBoard(city))
            {
                string why = game.Missions.WhyNot(def);
                string extra = def.Id == MissionID.FoodDelivery ? $"A scooter is waiting for you  ·  deliveries done: {p.Log.Deliveries}"
                             : $"Hookline lends you a tow truck  ·  tows done: {p.Log.Tows}";
                JobCard(def, why != null && !busy, extra, why == null, why ?? "");
            }
            Ui.Heading(pageContent, "Classic jobs (optional)", Ui.Magenta, 32);   // Round 9: free play, no story order
            foreach (var def in Missions.All)
            {
                bool locked = false;
                string best = p.MissionBests.TryGetValue(def.Id.RawValue(), out var b)
                    ? $"Done {b.TimesCompleted}×  ·  best {b.BestScore:N0} pts" + (b.BestTime is double bt ? $" in {bt:0.0} s" : "") : null;
                JobCard(def, locked, best, !busy, busy ? "FINISH YOUR JOB FIRST" : $"NEEDS REP LEVEL {def.RequiredRepLevel}");
            }
            // Round 5: Juno's chapter.
            Ui.Heading(pageContent, $"{ChapterTwo.Title}  ·  {ChapterTwo.Finished(p)}/{ChapterTwo.All.Count}", Ui.Magenta, 32);
            Ui.Body(pageContent, $"{ChapterTwo.Contact}, {ChapterTwo.ContactRole}: \"Come by the Satellite when you're ready. I've got work all over the east side.\"", 22, Ui.Teal);
            foreach (var def in ChapterTwo.All)
            {
                string why = game.Missions.WhyNot(def);
                bool locked = why != null && why != "FINISH YOUR JOB FIRST";
                string best = p.MissionBests.TryGetValue(def.Id.RawValue(), out var cb)
                    ? $"Done {cb.TimesCompleted}×  ·  best {cb.BestScore:N0} pts" : ChapterTwo.UnlockFor(def.Id) is (string _, string text) ? "Opens: " + text : null;
                JobCard(def, locked, best, why == null, why ?? "");
            }
            // Round 5: the race series.
            Ui.Heading(pageContent, $"Street race series  ·  {p.Log.RaceWins.Count}/{RaceSeries.Count} rivals beaten", Ui.Magenta, 32);
            for (int i = 0; i < RaceSeries.Count; i++)
            {
                var def = RaceSeries.Def(i);
                string why = game.Missions.WhyNot(def);
                bool locked = why != null && why != "FINISH YOUR JOB FIRST";
                string id = RaceSeries.Ids[i];
                string raceLine = $"Rival: {RaceSeries.Rivals[i].Name}, {RaceSeries.RivalTime(i):0.0} s  ·  " +
                              (p.Log.RaceBest.TryGetValue(id, out double rb) ? $"your best {rb:0.0} s" : "no run yet") +
                              (p.Log.RaceWins.Contains(id) ? "  ·  BEATEN" : $"  ·  win +{Ui.Credits(RaceSeries.WinBonus[i])}");
                JobCard(def, locked, raceLine, why == null, why ?? "");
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
                Ui.Body(c, $"You're at one of your garages. Keep it and it's yours: worth {Ui.Credits(v.Model.MarketValue())} as an asset. Slots used: {p.Garage.Count}/{GarageRules.SlotsFor(p)}.", 22);
                var keep = Ui.Button(c, p.Garage.Count < GarageRules.SlotsFor(p) ? "KEEP IT" : "GARAGE FULL", Ui.Gold, () =>
                {
                    Say(game.KeepCurrentCar() ? "It's yours now. Find it in the list below." : "No room in the garage.");
                    Open(App.Garage);
                }, 28, 70);
                keep.Enabled = p.Garage.Count < GarageRules.SlotsFor(p);
            }
            Ui.Heading(pageContent, $"Your cars ({p.Garage.Count}/{GarageRules.SlotsFor(p)})", Ui.Magenta, 32);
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

            if (p.Designs.Count > 0)
                Ui.Body(pageContent, $"Paint designs brought over from the original app: {string.Join(", ", p.Designs.ConvertAll(d => d.Name))}. They're kept on your save; this version paints in solid colours.", 21);
            var hurt = p.Garage.FindAll(c => c.Damage != null && !c.Damage.IsClear).Count;
            if (hurt > 0) Ui.Body(pageContent, $"{hurt} of your cars {(hurt == 1 ? "has" : "have")} body damage: the Mechanic app fixes dents and lamps.", 22, Ui.Sunset);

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
                else Say(r == PaintShop.Refusal.SameAsNow ? "That's the paint it has now." : r == PaintShop.Refusal.NotEnoughCredits ? $"You need {Ui.Credits(PaintShop.Price((PaintFinish)paintFinish))} for that." : r == PaintShop.Refusal.Locked ? PaintShop.LockedHint(paintColour) : "Can't do that one.");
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

            BusinessWeekCard();   // Round 6: the market week and the decision on offer
            BusinessHustleCards();   // Round 7: the dashboard charts and the staff
            Savings();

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
                    var t = Properties.TillFor(p, owned, now);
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

        void Savings()
        {
            int interest = game.Session.AccrueInterest();
            var p = game.Session.Progress;
            var c = Card(Ui.Teal);
            Ui.Heading(c, "Harbor Savings", Ui.Teal, 30);
            Ui.Body(c, $"Money saved here earns {Bank.DailyRate * 100:0}% a day (on up to {Ui.Credits(Bank.InterestCap)}), for up to {Bank.MaxCatchUpDays} days away. Tickets and fees only ever come out of cash.", 21);
            Ui.Fact(c, "Saved", Ui.Credits(p.Bank.Balance), Ui.Good);
            Ui.Fact(c, "Interest earned (lifetime)", Ui.Credits(p.Bank.InterestEarned));
            if (interest > 0) Ui.Body(c, $"+{Ui.Credits(interest)} interest since your last visit.", 22, Ui.Good);
            var row = Ui.Row(c, 66, 10);
            void Move(string label, Func<int> amount, bool deposit)
            {
                var b = Ui.Button(row.transform, label, deposit ? Ui.Good : Ui.Sunset, () =>
                {
                    int a = amount();
                    var r = deposit ? game.Session.Deposit(a) : game.Session.Withdraw(a);
                    if (r == null) { game.Audio.MenuCue(Cue.Cash); Say(deposit ? $"Saved {Ui.Credits(a)}." : $"Took out {Ui.Credits(a)}."); }
                    else Say(r.Value.Kind == Bank.RefusalKind.BadAmount ? "Nothing to move." : r.Value.Kind == Bank.RefusalKind.NotEnoughCash ? "Not enough cash on you." : "Not that much saved.");
                    Open(App.Business);
                }, 22, 62);
                Ui.Size(b.Rt, -1, -1, 1);
            }
            Move("SAVE 500", () => 500, true);
            Move("SAVE ALL", () => game.Session.Progress.Credits, true);
            Move("TAKE 500", () => 500, false);
            Move("TAKE ALL", () => game.Session.Progress.Bank.Balance, false);

            var h = Card(Ui.Dim);
            Ui.Heading(h, "Recent money in and out", Ui.Cream, 28);
            var entries = p.Books.Entries;
            if (entries.Count == 0) Ui.Body(h, "Nothing yet.", 21);
            for (int i = entries.Count - 1, n = 0; i >= 0 && n < 12; i--, n++)
            {
                var e = entries[i];
                string when = e.Date != null && e.Date.Length >= 10 ? $"  ·  {e.Date.Substring(0, 10)} (Swift app)" : "";
                Ui.Fact(h, $"{e.Note}{when}", Ui.Signed(e.Amount), e.Amount >= 0 ? Ui.Good : Ui.Danger, 21);
            }
        }

        // MARK: Dealer

        void BuildDealer()
        {
            var p = game.Session.Progress;
            var top = Card(Ui.Sunset);
            Ui.Heading(top, CarLineup.DealerName, Ui.Sunset, 32);
            Ui.Body(top, $"New cars, delivered to your nearest home ({game.HomeNow.Spec().Name}). Test drives last {CarLineup.TestDriveSeconds:0} seconds, from where you stand. Garage: {p.Garage.Count}/{GarageRules.SlotsFor(p)}  ·  cash {Ui.Credits(p.Credits)}  ·  rep level {p.RepLevel}.", 22);
            if (game.TestDriving) Ui.Button(top, "END THE TEST DRIVE", Ui.Danger, () => { game.EndTestDrive(); Open(App.Dealer); }, 26, 66);
            foreach (var tier in new[] { CarTier.Dealer, CarTier.Exclusive, CarTier.Legendary })
            {
                Ui.Heading(pageContent, tier.Label(), Ui.Magenta, 30);
                foreach (var e in CarLineup.All)
                {
                    if (e.Tier != tier) continue;
                    var entry = e;
                    var spec = e.Model.Spec();
                    bool owned = CarLineup.Owns(e.Model, p);
                    var c = Card(owned ? Ui.Teal : Ui.Dim);
                    Ui.Heading(c, $"{e.Brand.DisplayName()} {spec.DisplayName}" + (owned ? "  ·  in your garage" : ""), owned ? Ui.Teal : Ui.Cream, 28);
                    Ui.Body(c, e.Blurb, 21);
                    string cost = tier == CarTier.Legendary ? $"Win {e.Golds} Street Challenge gold{(e.Golds == 1 ? "" : "s")} (you have {p.Challenge.Golds})" : $"{Ui.Credits(e.Price)}  ·  rep level {e.RepLevel}";
                    Ui.Body(c, $"{cost}  ·  top speed {Mathf.RoundToInt((float)(spec.MaxSpeed / 12.8 * 3.6))} km/h  ·  takes {spec.MaxIntegrity} hits", 21, Ui.Teal);
                    var row = Ui.Row(c, 66, 12);
                    var refusal = CarLineup.Check(e.Model, p);
                    string label = refusal == null ? (tier == CarTier.Legendary ? "CLAIM IT" : $"BUY · {Ui.Credits(e.Price)}") : refusal.Value.Message().ToUpperInvariant().TrimEnd('.');
                    var buy = Ui.Button(row.transform, label, Ui.Gold, () => { Say(game.BuyCar(entry.Model)); Open(App.Dealer); }, 22, 62);
                    Ui.Size(buy.Rt, -1, -1, 1);
                    buy.Enabled = refusal == null;
                    if (tier != CarTier.Legendary)
                    {
                        var drive = Ui.Button(row.transform, "TEST DRIVE", Ui.Teal, () => { if (!game.StartTestDrive(entry.Model)) Say("Finish your job or test drive first."); }, 22, 62);
                        Ui.Size(drive.Rt, -1, 260, 0);
                        drive.Enabled = !game.Missions.Active && !game.TestDriving;
                    }
                }
            }
        }

        // MARK: Homes

        void BuildHomes()
        {
            var p = game.Session.Progress;
            var top = Card(Ui.Teal);
            Ui.Heading(top, "Places to live", Ui.Teal, 32);
            Ui.Body(top, $"Own a place in another neighbourhood and you wake up at the nearest one after a bust or a knockout (and when you restart), with your car parked outside. Right now that's {game.HomeNow.Spec().Name}.", 22);
            foreach (var id in Homes.AllCases)
            {
                var spec = id.Spec();
                bool owned = Homes.Owns(id, p);
                var c = Card(owned ? Ui.Teal : Ui.Dim);
                Ui.Heading(c, $"{spec.Name}  ·  {spec.Neighbourhood}", owned ? Ui.Teal : Ui.Cream, 28);
                Ui.Body(c, spec.Blurb, 21);
                if (owned) { Ui.Body(c, id == HomeID.SafehouseRow ? "Always yours." : $"Yours. Worth {Ui.Credits((int)(spec.Price * Homes.ValueShare))} as an asset.", 22, Ui.Good); continue; }
                bool locked = p.RepLevel < spec.RequiredRepLevel;
                var homeId = id;
                var buy = Ui.Button(c, locked ? $"NEEDS REP LEVEL {spec.RequiredRepLevel}" : $"BUY · {Ui.Credits(spec.Price)}", Ui.Magenta, () => { Say(game.BuyHome(homeId)); Open(App.Homes); }, 24, 66);
                buy.Enabled = !locked;
            }
        }

        // MARK: Mechanic

        int mechSlot, rimStyle, rimColour;
        Text rimPrice, dexAnswer;

        void BuildMechanic()
        {
            var p = game.Session.Progress;
            mechSlot = Mathf.Clamp(mechSlot, 0, p.Garage.Count - 1);
            var car = p.Garage[mechSlot];
            // Which car.
            var pick = Ui.Row(pageContent, 66, 10);
            for (int i = 0; i < p.Garage.Count; i++)
            {
                int slot = i;
                var b = Ui.Button(pick.transform, p.Garage[i].Model.Spec().DisplayName, slot == mechSlot ? Ui.Teal : Ui.Dim, () => { mechSlot = slot; Open(App.Mechanic); }, 18, 60);
                Ui.Size(b.Rt, -1, -1, 1);
            }

            var up = Card(Ui.Gold);
            Ui.Heading(up, "Upgrades (every car you own)", Ui.Gold, 30);
            foreach (var track in UpgradeShop.Tracks)
            {
                var t = track;
                int level = UpgradeShop.Level(track, p.Upgrades);
                var row = Ui.Row(up, 70, 12);
                var l = Ui.Label(row.transform, $"{UpgradeShop.Label(track)}  {new string('|', level)}{new string('.', UpgradeShop.MaxLevel - level)}  {level}/{UpgradeShop.MaxLevel}\n<size=19><color=#FFFFFF99>{UpgradeShop.EffectText(track)} per level</color></size>", 24, Ui.Cream);
                Ui.Size(l, -1, -1, 1);
                var refusal = UpgradeShop.Check(track, p, out var tier);
                string label = refusal?.Kind == UpgradeShop.RefusalKind.Maxed ? "MAXED" : refusal?.Kind == UpgradeShop.RefusalKind.NeedsRep ? $"REP {tier.RequiredRepLevel}" : $"BUY · {Ui.Credits(tier.Cost)}";
                var b = Ui.Button(row.transform, label, Ui.Gold, () => { Say(game.BuyUpgrade(t)); Open(App.Mechanic); }, 22, 62);
                Ui.Size(b.Rt, -1, 230, 0);
                b.Enabled = refusal == null;
            }

            var dex = Card(Ui.Teal);
            Ui.Heading(dex, $"{Mechanic.Name} on the {car.Model.Spec().DisplayName}", Ui.Teal, 30);
            Ui.Body(dex, Mechanic.Greeting(car), 22, Ui.Cream);
            foreach (var item in Mechanic.Report(car))
            {
                var part = item.Part;
                var row = Ui.Row(dex, 60, 12);
                var l = Ui.Label(row.transform, $"{part.Name()}: {item.Condition} ({Mathf.RoundToInt((float)item.Wear * 100)}% worn)", 23, item.NeedsWork ? Ui.Sunset : Ui.Cream, TextAnchor.MiddleLeft, false);
                Ui.Size(l, -1, -1, 1);
                var b = Ui.Button(row.transform, item.Cost > 0 ? $"FIX · {Ui.Credits(item.Cost)}" : "OK", Ui.Teal, () => { Say(game.FixPart(part, mechSlot)); Open(App.Mechanic); }, 20, 56);
                Ui.Size(b.Rt, -1, 210, 0);
                b.Enabled = item.Cost > 0 && p.Credits >= item.Cost;
            }

            var body = Card(Ui.Sunset);
            Ui.Heading(body, "Collision repair", Ui.Sunset, 30);
            var dmg = car.Damage;
            int cost = CollisionRepair.Cost(dmg);
            if (dmg == null || dmg.IsClear) Ui.Body(body, "Not a scratch on it.", 22);
            else
            {
                int lamps = 0;
                for (int bits = (int)dmg.Broken; bits != 0; bits &= bits - 1) lamps++;
                Ui.Body(body, $"{dmg.Dents.Count} dent{(dmg.Dents.Count == 1 ? "" : "s")}, {lamps} broken lamp{(lamps == 1 ? "" : "s")}, hull {dmg.Hull}/{car.Model.Spec().MaxIntegrity + p.Upgrades.Durability} hits taken.", 22, Ui.Cream);
            }
            var repair = Ui.Button(body, cost > 0 ? $"REPAIR · {Ui.Credits(cost)}" : "NOTHING TO REPAIR", Ui.Sunset, () => { Say(game.RepairCar(mechSlot)); Open(App.Mechanic); }, 24, 64);
            repair.Enabled = cost > 0 && p.Credits >= cost;

            var rims = Card(Ui.Violet);
            Ui.Heading(rims, "Wheels", Ui.Violet, 30);
            var current = car.Rims ?? new RimSetup();
            rimStyle = (int)current.Style;
            rimColour = current.Color;
            var styles = (RimStyle[])Enum.GetValues(typeof(RimStyle));
            var names = new string[styles.Length];
            for (int i = 0; i < styles.Length; i++) names[i] = styles[i].Name();
            Ui.Choice(rims, "Style", names, rimStyle, i => { rimStyle = i; ShowRimPrice(); }, Ui.Violet);
            var colours = new Color[RimColors.Hex.Length];
            for (int i = 0; i < colours.Length; i++) { uint h = RimColors.Hex[i]; colours[i] = new Color(((h >> 16) & 255) / 255f, ((h >> 8) & 255) / 255f, (h & 255) / 255f); }
            Ui.Swatches(rims, "Colour", colours, rimColour, i => { rimColour = i; ShowRimPrice(); });
            rimPrice = Ui.Body(rims, "", 22, Ui.Cream);
            Ui.Body(rims, "The finish and colour change on the car; the spoke shape is the model's own in this build.", 19);
            Ui.Button(rims, "FIT THESE RIMS", Ui.Violet, () => { Say(game.FitRims(new RimSetup((RimStyle)rimStyle, rimColour), mechSlot)); Open(App.Mechanic); }, 24, 64);
            ShowRimPrice();

            var ask = Card(Ui.Teal);
            Ui.Heading(ask, $"Ask {Mechanic.Name}", Ui.Teal, 30);
            var qs = Ui.Rect("Questions", ask);
            var grid = qs.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(330, 58); grid.spacing = new Vector2(10, 10); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 3;
            Ui.Size(qs.gameObject.AddComponent<LayoutElement>(), 128);
            foreach (var q in Mechanic.Suggestions)
            {
                var question = q;
                new NeonButton(qs, q, Ui.Teal, () => { if (dexAnswer != null) dexAnswer.text = Mechanic.Answer(question, game.Session.Progress.Garage[mechSlot]); }, 19);
            }
            dexAnswer = Ui.Body(ask, "Tap a question.", 22, Ui.Cream);
            foreach (var tip in Mechanic.Recommendations(car))
                Ui.Body(ask, $"<color=#40F5EE>{tip.Name}</color> ({tip.Place}): {tip.Pitch}", 20);
        }

        void ShowRimPrice()
        {
            if (rimPrice == null) return;
            var p = game.Session.Progress;
            var car = p.Garage[Mathf.Clamp(mechSlot, 0, p.Garage.Count - 1)];
            var want = new RimSetup((RimStyle)rimStyle, rimColour);
            int cost = RimShop.Cost(car.Rims ?? new RimSetup(), want);
            rimPrice.text = cost > 0 ? $"{want.Style.Name()}, {RimColors.Names[want.Color].ToLowerInvariant()}: {Ui.Credits(cost)}. You have {Ui.Credits(p.Credits)}." : "That's what it has now.";
        }

        // MARK: Trophies and records

        void BuildTrophies()
        {
            var p = game.Session.Progress;
            var top = Card(Ui.Gold);
            int done = 0;
            foreach (var a in Achievements.All) if (a.IsDone(p)) done++;
            Ui.Heading(top, $"{Mathf.RoundToInt((float)Achievements.Completion(p) * 100)}% complete  ·  {done} of {Achievements.All.Count} trophies", Ui.Gold, 30);
            if (GameCenterService.Backend.Available)   // Round 9: Apple's achievements and leaderboards (signs in on a tap)
                Ui.Button(top, GameCenterService.SignedIn ? "GAME CENTER" : "SIGN IN TO GAME CENTER", Ui.Teal, () => GameCenterService.Open(GameCenterView.Achievements), 22, 60);
            var rec = Card(Ui.Teal);
            Ui.Heading(rec, "Records", Ui.Teal, 30);
            foreach (var (label, value) in Records.Lines(p, game.Session.Settings.UseMph)) Ui.Fact(rec, label, value, Ui.Cream, 22);
            // Claimable first, then in progress, then claimed.
            var ordered = new List<Achievement>(Achievements.All);
            int Rank(Achievement a) => a.IsDone(p) ? (Achievements.IsClaimed(a.Id, p) ? 2 : 0) : 1;
            ordered.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            foreach (var a in ordered)
            {
                bool isDone = a.IsDone(p), claimed = Achievements.IsClaimed(a.Id, p);
                var c = Card(isDone && !claimed ? Ui.Gold : Ui.Dim);
                var row = Ui.Row(c, 64, 12);
                var icon = Icons.Add(row.transform, isDone ? Icons.Kind.Trophies : Icons.Kind.StarOutline, isDone ? Ui.Gold : Ui.Dim, 48);
                Ui.Size(icon, 48, 48, 0);
                var l = Ui.Label(row.transform, $"{a.Title}\n<size=19><color=#FFFFFF99>{a.Detail}{(isDone ? "" : $"  ({a.Progress(p):N0} / {a.Goal:N0})")}</color></size>", 24, isDone ? Ui.Cream : Ui.Dim);
                Ui.Size(l, -1, -1, 1);
                var id = a.Id;
                var b = Ui.Button(row.transform, claimed ? "CLAIMED" : isDone ? $"CLAIM +{a.Reward:N0}" : $"{a.Reward:N0} cr", Ui.Gold, () => { Say(game.ClaimTrophy(id)); Open(App.Trophies); }, 20, 56);
                Ui.Size(b.Rt, -1, 210, 0);
                b.Enabled = isDone && !claimed;
            }
        }

        // MARK: Round 5: Taxi and Aurora

        /// <summary>Areas shown on the Taxi page last time (the smoke test reads it).</summary>
        public int TaxiDestinations { get; private set; }

        void BuildTaxi()
        {
            var p = game.Session.Progress;
            var city = game.City;
            var d = city.District;
            var top = Card(Ui.Gold);
            Ui.Heading(top, "Aurora Cabs", Ui.Gold, 32);
            Ui.Body(top, "A cab to any neighbourhood you've been to. Not with heat on you, not mid-job, and you'll need to be on foot.", 22);
            TaxiDestinations = 0;
            foreach (var area in Discovery.Areas(d))
            {
                bool known = p.Log.Areas.Contains(area);
                var c = Card(known ? Ui.Gold : Ui.Dim);
                var row = Ui.Row(c, 60, 12);
                var l = Ui.Label(row.transform, known ? area : $"{area}  <size=19><color=#FFFFFF88>(not found yet)</color></size>", 26, known ? Ui.Cream : Ui.Dim);
                Ui.Size(l, -1, -1, 1);
                if (!known) continue;
                TaxiDestinations++;
                int fare = TaxiService.Fare(d, city.PlayerPosition, area);
                var why = TaxiService.Check(p, d, area, city.PlayerPosition, city.Pursuit.Heat.Stars, game.Missions.Active, city.CurrentVehicle != null);
                var a = area;
                var b = Ui.Button(row.transform, why == null ? $"GO  {Ui.Credits(fare)}" : why == TaxiService.Refusal.AlreadyThere ? "YOU'RE HERE" : $"{Ui.Credits(fare)}", Ui.Gold, () =>
                {
                    var msg = game.CallTaxi(a);
                    if (msg != null) Say(msg);
                }, 22, 56);
                Ui.Size(b.Rt, -1, 210, 0);
                b.Enabled = why == null;
                if (why != null && why != TaxiService.Refusal.AlreadyThere && why != TaxiService.Refusal.NoCash) Say(why.Value.Message());
            }
        }

        void BuildAurora()
        {
            var p = game.Session.Progress;
            var d = game.City.District;
            var top = Card(Ui.Teal);
            int found = Discovery.Found(p, d), total = Discovery.Total(d);
            Ui.Heading(top, $"Port Aurora  ·  {Mathf.RoundToInt((float)Discovery.Completion(p, d) * 100)}% explored", Ui.Teal, 32);
            Ui.Body(top, $"{found} of {total} places found. Each neighbourhood pays {Ui.Credits(Discovery.AreaReward)}, each landmark {Ui.Credits(Discovery.LandmarkReward)}, and finding everything pays {Ui.Credits(Discovery.CompletionReward)}." +
                         (p.Log.CompletionPaid ? "  You've seen it all." : ""), 22);
            Ui.Heading(pageContent, $"Neighbourhoods  ·  {Discovery.AreasFound(p, d)}/{Discovery.Areas(d).Count}", Ui.Magenta, 30);
            foreach (var area in Discovery.Areas(d))
            {
                bool known = p.Log.Areas.Contains(area);
                Ui.Fact(pageContent, area, known ? "FOUND" : "—", known ? Ui.Good : Ui.Dim, 24);
            }
            Ui.Heading(pageContent, $"Landmarks  ·  {Discovery.LandmarksFound(p)}/{Discovery.Landmarks.Count}", Ui.Magenta, 30);
            foreach (var l in Discovery.Landmarks)
            {
                bool seen = p.Log.Landmarks.Contains(l.Id);
                var c = Card(seen ? Ui.Gold : Ui.Dim);
                Ui.Heading(c, seen ? l.Name : "???", seen ? Ui.Gold : Ui.Dim, 26);
                Ui.Body(c, seen ? l.Blurb : $"Somewhere in {d.NeighborhoodName(l.Position)}.", 20);
            }
            Ui.Heading(pageContent, "Around town", Ui.Magenta, 30);
            Ui.Fact(pageContent, "Skate plaza best", p.Log.SkateBest > 0 ? p.Log.SkateBest.ToString("N0") : "—", Ui.Cream, 22);
            Ui.Fact(pageContent, "Rivals beaten", $"{p.Log.RaceWins.Count}/{RaceSeries.Count}", Ui.Cream, 22);
            Ui.Fact(pageContent, "Deliveries · tows · cab rides", $"{p.Log.Deliveries} · {p.Log.Tows} · {p.Log.TaxiRides}", Ui.Cream, 22);
            Ui.Fact(pageContent, "Getaways (resprays · quiet swaps)", $"{p.Log.Resprays} · {p.Log.CarSwitches}", Ui.Cream, 22);
            Ui.Fact(pageContent, "Red lights run", p.Log.RedLights.ToString(), Ui.Cream, 22);
        }

        /// <summary>The phone's map view (the smoke test taps it).</summary>
        public MapView BigMap => bigMap;

        // MARK: Gallery

        readonly List<Texture2D> thumbs = new List<Texture2D>();
        string viewing;

        void ReleaseThumbs()
        {
            foreach (var t in thumbs)
                if (t != null) { if (Application.isPlaying) UnityEngine.Object.Destroy(t); else UnityEngine.Object.DestroyImmediate(t); }
            thumbs.Clear();
        }

        /// <summary>Photos on the page right now (for the smoke test).</summary>
        public int GalleryShown { get; private set; }

        void BuildGallery()
        {
            var photos = PhotoGallery.List();
            GalleryShown = 0;
            var top = Card(Ui.Violet);
            Ui.Heading(top, $"Gallery  ·  {photos.Count}/{PhotoGallery.MaxPhotos}", Ui.Violet, 30);
            Ui.Body(top, "Take photos from the pause menu (PHOTO MODE). They stay inside the game on this phone: nothing goes to your photo library and nothing is uploaded.", 21);
            if (viewing != null && !photos.Contains(viewing)) viewing = null;
            if (viewing != null)
            {
                var tex = PhotoGallery.Load(viewing);
                if (tex != null)
                {
                    thumbs.Add(tex);
                    var big = Ui.Rect("Photo", pageContent);
                    var raw = big.gameObject.AddComponent<RawImage>();
                    raw.texture = tex;
                    Ui.Size(raw, 1050f * tex.height / Mathf.Max(1, tex.width), 1050);
                    var row = Ui.Row(pageContent, 66, 12);
                    var path = viewing;
                    Ui.Size(Ui.Button(row.transform, "CLOSE", Ui.Teal, () => { viewing = null; Open(App.Gallery); }, 24, 62).Rt, -1, -1, 1);
                    Ui.Size(Ui.Button(row.transform, "DELETE", Ui.Danger, () => { if (PhotoGallery.Delete(path)) Say("Photo deleted."); viewing = null; Open(App.Gallery); }, 24, 62).Rt, -1, -1, 1);
                }
            }
            if (photos.Count == 0) { Ui.Body(pageContent, "No photos yet.", 24, Ui.Cream); return; }
            var gridRt = Ui.Rect("Thumbs", pageContent);
            var grid = gridRt.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(250, 150); grid.spacing = new Vector2(14, 14);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 4;
            int shown = Mathf.Min(photos.Count, 16);
            Ui.Size(gridRt.gameObject.AddComponent<LayoutElement>(), Mathf.Ceil(shown / 4f) * 164);
            for (int i = 0; i < shown; i++)
            {
                var path = photos[i];
                var tex = PhotoGallery.LoadThumb(path);
                if (tex == null) continue;
                thumbs.Add(tex);
                var cell = Ui.Rect("Thumb", gridRt);
                var raw = cell.gameObject.AddComponent<RawImage>();
                raw.texture = tex;
                var b = cell.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { Ui.Clicked?.Invoke(); viewing = path; Open(App.Gallery); });
                cell.gameObject.AddComponent<PressScale>();
                GalleryShown++;
            }
            if (photos.Count > shown) Ui.Body(pageContent, $"And {photos.Count - shown} older photos.", 21);
        }

        /// <summary>For the smoke test: open a photo, or delete the one open.</summary>
        public void ScriptView(string path) { viewing = path; Open(App.Gallery); }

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
            StationPicker(now);
            var row = Ui.Row(now, 76, 12);
            Ui.Size(Ui.Button(row.transform, "<< BACK", Ui.Magenta, () => audio.PreviousTrack(), 26, 70).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, "STATION", Ui.Teal, () => { game.CycleStation(); Open(App.Radio); }, 26, 70).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, "NEXT >>", Ui.Magenta, () => audio.NextTrack(), 26, 70).Rt, -1, -1, 1);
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
