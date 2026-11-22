using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 6, phases 9-20: life in the city, wired into the street loop (hooks called from GameFeatures.cs and
    /// Bootstrap.cs). Homes you can walk into (save, sleep, change clothes), the Loom &amp; Lantern clothing store and Gull
    /// Point Clippers (interiors from `Interiors.Build`), street food that heals and boosts, the beach gym and the four
    /// stats, the Ember Hill half-court, fishing off Sundial Pier, the Ironside night car meet, short street events
    /// near the player, the weekly business market, and the Tidewire news feed. Everything is saved in
    /// `PlayerProgress.Life` (schema 4). The panels are in UI/LifeSimPanels.cs, the props in Meta/LifeSimViews.cs.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public enum LifePrompt { None, Home, Clothing, Barber, Food, Gym, Court, Fish, Bait, Meet }

        public LifeSimPanels LifeUi { get; private set; }
        public LifeSimViews LifeProps { get; private set; }
        /// <summary>Inside a home or a shop (the street waits).</summary>
        public bool Indoors => room != null;
        public InteriorKind RoomKind => roomKind;
        /// <summary>The interaction point the player stands at inside ("wardrobe", "mirror", "bed", "chair", ...).</summary>
        public string RoomSpot { get; private set; }
        public HomeID RoomHome => roomHome;
        public LifePrompt Prompt => prompt;
        public int PromptIndex => promptIndex;
        public StreetEvent LifeEvent => lifeEvent;
        public int LifeEventsFinished { get; private set; }
        public int NewsAdded { get; private set; }
        /// <summary>A street mini-game (gym, court, pier, food, meet) holds the player in place.</summary>
        public bool LifeBusy => LifeUi != null && LifeUi.IsOpen;
        bool LifeFrozen => room != null || lifeFade > 0 || LifeBusy;

        InteriorKind roomKind;
        HomeID roomHome;
        InteriorInfo room;
        Transform interiorsRoot;
        readonly Dictionary<InteriorKind, InteriorInfo> rooms = new Dictionary<InteriorKind, InteriorInfo>();
        readonly Dictionary<InteriorKind, Vector3> roomCentres = new Dictionary<InteriorKind, Vector3>();
        Vector3 roomFrom, roomTo;
        float roomWalk = 1f;
        // The fade into or out of a room: > 0 while running; the swap happens half way.
        float lifeFade;
        Action fadeSwap;
        LifePrompt prompt;
        int promptIndex;
        float promptClock, lifeClock, newsClock, eventClock, meetClock;
        double lifeDriven, lifeRun, lifeStamina = 1, hitXpWindow, hitXpTime;
        float lastHour = -1;
        int lastRaceWins = -1, chaseMaxStars;
        float chaseTime;
        SplitMix64 lifeRng = new SplitMix64(0xC0FFEE);
        readonly HashSet<int> tunedCars = new HashSet<int>();
        readonly List<StreetEventKind> readyKinds = new List<StreetEventKind>(4);
        readonly List<string> meetUnlocked = new List<string>(4);
        // Street events.
        StreetEvent lifeEvent;
        int eventCar = -1, eventCarRetire = -1;
        float eventCarRetireIn;
        HumanView tourist;
        bool deliveryPicked;
        // Mini-game sessions.
        Workout workout;
        ShootAround court;
        FishingSession fishing;
        // The night meet: show cars in the other bays and people standing around.
        readonly List<int> meetCars = new List<int>(3);
        readonly List<HumanView> meetCrowd = new List<HumanView>(6);
        // The look being tried on (null = what the player wears).
        bool previewing;

        void InitLifeSim()
        {
            LifeProps = new LifeSimViews(world);
            LifeUi = new LifeSimPanels(menus, this);
            interiorsRoot = new GameObject("Interiors").transform;
            interiorsRoot.SetParent(world, false);
            interiorsRoot.localPosition = new Vector3(0, -600f, 0);
            lifeRng = new SplitMix64((ulong)Environment.TickCount | 1UL);
            RegisterLifePlaces();
        }

        /// <summary>The life-sim places on the phone's map and the minimap (the UI's place registry).</summary>
        static void RegisterLifePlaces()
        {
            MapPlaces.Register(PlaceKind.Shop, Wardrobe.StoreName, LifeSpots.ClothingDoor, "Clothes: try on, buy, wear.");
            MapPlaces.Register(PlaceKind.Shop, Barber.ShopName, LifeSpots.BarberDoor, "Haircuts, colours and beard trims.");
            foreach (var v in Food.Vendors) MapPlaces.Register(PlaceKind.Food, v.Name, v.At, v.Blurb + " Food heals and some gives a sprint boost.");
            MapPlaces.Register(PlaceKind.Gym, "Sundial beach gym", LifeSpots.Gym, "Free outdoor workouts: raise Strength and Stamina.");
            MapPlaces.Register(PlaceKind.Court, "Ember Hill half-court", LifeSpots.Court, "Free throws and threes: beat your daily best.");
            MapPlaces.Register(PlaceKind.Fishing, "Sundial Pier end", LifeSpots.FishingSpot, "Cast, wait, hook, reel.");
            MapPlaces.Register(PlaceKind.Shop, Fishing.ShopName, LifeSpots.BaitShop, "Sells your catch.");
            MapPlaces.Register(PlaceKind.CarMeet, CarMeet.Name, LifeSpots.MeetLot, "After 8 pm: park an owned car in a bay to earn meet rep.");
        }

        void CloseLifeSim()
        {
            if (room != null) FinishLeaving();
            LifeUi?.CloseSheet();
            EndStreetEvent(false);
            ClearMeet();
            lifeFade = 0;
            fadeSwap = null;
            LifeUi?.Fade(0);
        }

        void ResetLifeSim()
        {
            CloseLifeSim();
            tunedCars.Clear();
            eventCar = eventCarRetire = -1;
            lifeDriven = lifeRun = 0;
            lifeStamina = 1;
            meetCars.Clear();
        }

        LifeState Life => Session.Progress.Life;

        // MARK: The player's look

        /// <summary>The player's look: the created character in the clothes they wear now.</summary>
        public HumanLook PlayerLook() => LifeLooks.Of(Session.Progress.Profile, Session.Progress.Life);

        /// <summary>Tries a look on the player (store, barber, wardrobe). `EndPreview` puts their own back.</summary>
        public void PreviewLook(HumanLook look)
        {
            previewing = true;
            player.SetLook(look);
        }

        public void EndPreview()
        {
            if (!previewing) return;
            previewing = false;
            player.SetLook(PlayerLook());
        }

        public void PreviewOutfit(Outfit o) => PreviewLook(LifeLooks.Dress(Looks.FromProfile(Session.Progress.Profile), Wardrobe.Clean(o)));

        public void PreviewHair(int hair, int colour, int beard)
        {
            var pr = (Session.Progress.Profile ?? new PlayerProfile()).Clone();
            pr.Hair = hair; pr.HairColour = colour; if (Barber.BeardAllowed(pr)) pr.Beard = beard;
            PreviewLook(LifeLooks.Dress(Looks.FromProfile(pr), Wardrobe.Current(Session.Progress)));
        }

        // MARK: Per fixed step

        void StepLifeSim(List<CityEvent> events)
        {
            if (City == null || Session.Progress.Profile == null) return;
            var p = Session.Progress;
            var life = p.Life;
            double now = Session.Now;
            // Stats from use.
            var car = City.CurrentVehicle;
            if (City.Stats.Driven < lifeDriven || City.Stats.Run < lifeRun) { lifeDriven = City.Stats.Driven; lifeRun = City.Stats.Run; }
            double driven = City.Stats.Driven - lifeDriven, run = City.Stats.Run - lifeRun;
            lifeDriven = City.Stats.Driven;
            lifeRun = City.Stats.Run;
            if (driven > 0 && car != null)
            {
                bool bike = car.Model.IsMotorcycle();
                StatXp(bike ? LifeStat.Riding : LifeStat.Driving, driven / (bike ? LifeStats.RidePerXp : LifeStats.DrivePerXp));
            }
            if (run > 0 && car == null && !City.OnBoard) StatXp(LifeStat.Stamina, run / LifeStats.RunPerXp);
            // Longer sprints (Stamina and food), harder punches (Strength).
            if (City.IsOnFoot) LifeStats.RefundStamina(City, lifeStamina, LifeStats.SprintScale(life, now));
            lifeStamina = City.Stamina;
            City.PunchPower = LifeStats.PunchPower(life);
            if (now - hitXpTime > 60) { hitXpTime = now; hitXpWindow = 0; }
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == CityEventKind.Punch && e.Flag && hitXpWindow < LifeStats.HitXpPerMinute)
                {
                    hitXpWindow += LifeStats.XpPerHit;
                    StatXp(LifeStat.Strength, LifeStats.XpPerHit);
                }
                else if (e.Kind == CityEventKind.Entered && e.Id >= 0 && e.Id < City.Vehicles.Count && !ownedSlot.ContainsKey(e.Id) && tunedCars.Add(e.Id))
                {
                    var v = City.Vehicles[e.Id];
                    v.Spec = LifeStats.Tune(v.Spec, life, v.Model.IsMotorcycle());
                }
            }
            StepStreetEvent(VehicleDynamics.FixedStep);
        }

        void StatXp(LifeStat s, double xp)
        {
            if (LifeStats.Add(Life, s, xp))
            {
                Hud.Toast($"{s.Name().ToUpperInvariant()} UP: level {LifeStats.Level(Life, s)}  ·  see LIFE on your phone", Ui.Gold);
                Audio.MenuCue(Cue.Checkpoint);
                if (s == LifeStat.Driving || s == LifeStat.Riding) RefreshOwnedCars();
            }
        }

        /// <summary>The Driving / Riding grip bonus on one of the player's own cars (PrepareOwned calls this).</summary>
        void TuneOwned(int index, CityVehicle v)
        {
            v.Spec = LifeStats.Tune(v.Spec, Session.Progress.Life, v.Model.IsMotorcycle());
            tunedCars.Add(index);
        }

        // MARK: While the street runs

        void StreetTickLifeSim(float dt)
        {
            if (State != Mode.Playing || City == null) return;
            var p = Session.Progress;
            if (p.Profile == null) return;
            var life = p.Life;
            if (!life.HasOutfit) Wardrobe.Seed(p);
            // The day turns over at midnight.
            if (lastHour >= 0 && hour < lastHour - 12f) NewDay();
            lastHour = hour;
            // Twice a second: what can be used here.
            promptClock -= dt;
            if (promptClock <= 0) { promptClock = 0.25f; RefreshPrompt(); }
            // Every two seconds: the market week, race wins, chases for the news.
            lifeClock -= dt;
            if (lifeClock <= 0)
            {
                lifeClock = 2f;
                if (BusinessWeek.Advance(p, Session.Now) && life.MarketWeek > 0)
                {
                    AddNews(News.MarketWeek(p, Session.Now));
                    Hud.Toast($"NEW WEEK: {BusinessWeek.Title(life.Market)}  ·  your businesses are affected (Business app)", Ui.Good);
                }
                if (life.News.Count == 0) AddNews(News.DailyCity(life, life.Day, Session.Now));
                int wins = p.Log.RaceWins.Count;
                if (lastRaceWins >= 0 && wins > lastRaceWins)
                {
                    string id = p.Log.RaceWins[wins - 1];
                    int ri = Array.IndexOf(RaceSeries.Ids, id);
                    if (ri >= 0) AddNews(News.RaceWin(p, RaceSeries.Rivals[ri].Name, p.Log.RaceBest.TryGetValue(id, out double t) ? t : 0, Session.Now));
                }
                lastRaceWins = wins;
            }
            newsClock -= dt;
            if (newsClock <= 0) { newsClock = 5f; AddNews(News.BusinessMilestones(p, Session.Now)); }
            // A big chase that got away.
            int stars = City.Pursuit.Heat.Stars;
            if (Recovering > 0) { chaseTime = 0; chaseMaxStars = 0; }
            else if (stars > 0) { chaseTime += dt; chaseMaxStars = Math.Max(chaseMaxStars, stars); }
            else if (chaseTime > 0)
            {
                if (chaseMaxStars >= 3 && chaseTime > 15) AddNews(News.Chase(p, chaseMaxStars, chaseTime, Session.Now));
                chaseTime = 0;
                chaseMaxStars = 0;
            }
            // Street events.
            eventClock -= dt;
            if (eventClock <= 0)
            {
                eventClock = (float)StreetEvents.RollEvery;
                if (lifeEvent == null && LifeRandom.Unit(ref lifeRng) < StreetEvents.Chance) TryRollEvent();
            }
            if (eventCarRetire >= 0)
            {
                eventCarRetireIn -= dt;
                if (eventCarRetireIn <= 0 && eventCarRetire < City.Vehicles.Count && City.CurrentVehicleIndex != eventCarRetire)
                {
                    City.RetireVehicle(eventCarRetire);
                    eventCarRetire = -1;
                }
            }
            // The meet crowd comes and goes with the night.
            meetClock -= dt;
            if (meetClock <= 0) { meetClock = 1f; UpdateMeet(); }
        }

        void NewDay()
        {
            Life.Day++;
            AddNews(News.DailyCity(Life, Life.Day, Session.Now));
        }

        void AddNews(NewsItem item)
        {
            if (item == null) return;
            NewsAdded++;
        }

        void RefreshPrompt()
        {
            prompt = LifePrompt.None;
            promptIndex = -1;
            if (Frozen || Recovering > 0 || TaxiRiding || Skate.Active) { LifeUi.ShowPrompt(null); return; }
            var p = Session.Progress;
            var at = City.PlayerPosition;
            if (City.IsOnFoot)
            {
                bool busy = Missions.Active;
                if (!busy)
                {
                    foreach (var h in Homes.AllCases)
                        if (Homes.Owns(h, p) && LifeSpots.Near(at, Homes.Spawn(h, City.District).Position)) { prompt = LifePrompt.Home; promptIndex = (int)h; break; }
                    if (prompt == LifePrompt.None)
                    {
                        if (LifeSpots.Near(at, LifeSpots.ClothingDoor)) prompt = LifePrompt.Clothing;
                        else if (LifeSpots.Near(at, LifeSpots.BarberDoor)) prompt = LifePrompt.Barber;
                        else if (LifeSpots.Near(at, LifeSpots.Gym, 110)) prompt = LifePrompt.Gym;
                        else if (LifeSpots.Near(at, LifeSpots.Court, 90)) prompt = LifePrompt.Court;
                        else if (LifeSpots.Near(at, LifeSpots.FishingSpot, 90)) prompt = LifePrompt.Fish;
                        else if (LifeSpots.Near(at, LifeSpots.BaitShop, 80) && p.Life.Bag.Count > 0) prompt = LifePrompt.Bait;
                    }
                }
                if (prompt == LifePrompt.None)
                    for (int i = 0; i < Food.Vendors.Count; i++)
                        if (LifeSpots.Near(at, Food.Vendors[i].At, 80)) { prompt = LifePrompt.Food; promptIndex = i; break; }
            }
            else if (City.CurrentVehicle is CityVehicle car && LifeSpots.MeetHours(hour) && !Missions.Active && car.State.Speed < 40
                     && City.CurrentVehicleIndex is int ci && ownedSlot.TryGetValue(ci, out int slot) && slot < p.Garage.Count)
            {
                for (int i = 0; i < LifeSpots.MeetBays.Count; i++)
                    if (LifeSpots.Near(car.State.Position, LifeSpots.MeetBays[i], LifeSpots.MeetBayRadius)) { prompt = LifePrompt.Meet; promptIndex = slot; break; }
            }
            LifeUi.ShowPrompt(PromptLabel(prompt, promptIndex));
        }

        static readonly string ClothingLabel = "SHOP · " + Wardrobe.StoreName.ToUpperInvariant(), BarberLabel = "BARBER · " + Barber.ShopName.ToUpperInvariant();
        static readonly string[] FoodLabels = MakeFoodLabels();

        static string[] MakeFoodLabels()
        {
            var a = new string[Food.Vendors.Count];
            for (int i = 0; i < a.Length; i++) a[i] = "EAT · " + Food.Vendors[i].Name.ToUpperInvariant();
            return a;
        }

        /// <summary>Cached labels (the prompt refreshes four times a second without allocating).</summary>
        static string PromptLabel(LifePrompt k, int index)
        {
            switch (k)
            {
                case LifePrompt.Home: return "GO INSIDE";
                case LifePrompt.Clothing: return ClothingLabel;
                case LifePrompt.Barber: return BarberLabel;
                case LifePrompt.Food: return FoodLabels[index];
                case LifePrompt.Gym: return "WORK OUT";
                case LifePrompt.Court: return "SHOOT HOOPS";
                case LifePrompt.Fish: return "FISH";
                case LifePrompt.Bait: return "SELL YOUR CATCH";
                case LifePrompt.Meet: return "SHOW YOUR CAR";
                default: return null;
            }
        }

        /// <summary>The prompt button (or the smoke test) uses the place here.</summary>
        public void UseLifePrompt()
        {
            if (Frozen && !Indoors) return;
            var k = prompt;
            int i = promptIndex;
            prompt = LifePrompt.None;
            LifeUi.ShowPrompt(null);
            switch (k)
            {
                case LifePrompt.Home: EnterRoom(InteriorKind.Home, (HomeID)i); break;
                case LifePrompt.Clothing: EnterRoom(InteriorKind.ClothingStore, HomeNow); break;
                case LifePrompt.Barber: EnterRoom(InteriorKind.BarberShop, HomeNow); break;
                case LifePrompt.Food: Hold(Food.Vendors[i].At); LifeUi.OpenFood(i); break;
                case LifePrompt.Gym: Hold(LifeSpots.Gym); LifeUi.OpenGym(); break;
                case LifePrompt.Court: StartCourt(); break;
                case LifePrompt.Fish: StartFishing(); break;
                case LifePrompt.Bait: Hud.Toast(SellCatch(), Ui.Good); break;
                case LifePrompt.Meet: LifeUi.OpenMeet(i); break;
            }
        }

        /// <summary>Stops the player on the spot for a street activity (the street waits while its panel is open).</summary>
        void Hold(Vec2 lookAt)
        {
            var at = City.Foot.Position;
            var d = lookAt - at;
            City.Foot = new VehicleState(at, d.Length > 1 ? Math.Atan2(d.Y, d.X) : City.Foot.Heading);
            Controls.SetVisible(false);
        }

        /// <summary>A street activity's panel closed: back to the street.</summary>
        public void LifeSheetClosed()
        {
            workout = null;
            court = null;
            fishing = null;
            EndPreview();
            LifeProps?.EndActivity();
            if (State == Mode.Playing && room == null && !Phone.IsOpen && !Pause.IsOpen) Controls.SetVisible(true);
            Camera.Snap();
        }

        // MARK: Every frame

        void TickLifeSim(float dt)
        {
            if (LifeUi == null) return;
            if (lifeFade > 0)
            {
                float before = lifeFade;
                lifeFade -= dt;
                const float half = 0.35f;
                if (before > half && lifeFade <= half) { fadeSwap?.Invoke(); fadeSwap = null; }
                float a = lifeFade > half ? 1f - (lifeFade - half) / half : lifeFade / half;
                if (ReducedMotion) a = lifeFade > 0.05f ? 1f : 0f;
                LifeUi.Fade(lifeFade <= 0 ? 0 : Mathf.Clamp01(a));
                if (lifeFade <= 0) { lifeFade = 0; LifeUi.Fade(0); }
            }
            LifeUi.Tick(dt);
            if (State != Mode.Playing || (Frozen && LifeUi.PromptShown != null)) LifeUi.ShowPrompt(null);
            // The phone or the pause menu closing puts the touch controls back; not while inside or busy.
            if ((room != null || LifeBusy) && !Phone.IsOpen && !Pause.IsOpen) Controls.SetVisible(false);
            // Mini-games run on real time.
            if (workout != null && !workout.Done) workout.Advance(dt);
            if (workout != null && workout.Done) LifeUi.WorkoutFinished(FinishWorkout());
            if (court != null) court.Advance(dt);
            if (fishing != null && !fishing.Finished) fishing.Step(dt);
            if (City != null && LifeProps != null && room == null)
            {
                Vec2? ping = lifeEvent != null ? lifeEvent.PingAt(EventTargetAt()) : (Vec2?)null;
                LifeProps.Tick(City, ping, fishing, Camera.Cam.transform.position, sky.Night, dt);
                LifeUi.Ping(ping, City.PlayerPosition, Camera.Cam.transform.eulerAngles.y);
                PoseMeetCrowd(dt);
                if (tourist != null && lifeEvent != null && lifeEvent.Kind == StreetEventKind.LostTourist && lifeEvent.Now == StreetEvent.Stage.Active)
                    tourist.Pose(Units.ToWorld(lifeEvent.Spot, CityBuilder.Kerb), Units.Yaw(Math.Atan2(City.PlayerPosition.Y - lifeEvent.Spot.Y, City.PlayerPosition.X - lifeEvent.Spot.X)), 0, HumanMotion.Stand, dt);
            }
            else LifeUi.Ping(null, Vec2.Zero, 0);
        }

        // MARK: Poses (Sync calls this instead of the street pose while indoors or in a street activity)

        /// <summary>True when the life sim posed the player and the camera this frame.</summary>
        bool PoseLife(float realDt)
        {
            if (room != null)
            {
                // Feet on the room's floor, not the street's kerbs far above.
                if (player.Animator != null && player.Animator.Ground != null) player.Animator.Ground = null;
                roomWalk = Mathf.MoveTowards(roomWalk, 1f, realDt / 0.9f);
                var at = Vector3.Lerp(roomFrom, roomTo, Mathf.SmoothStep(0, 1, roomWalk));
                var centre = roomCentres.TryGetValue(roomKind, out var c) ? c : at + Vector3.forward;
                var toCentre = centre - at; toCentre.y = 0;
                var walkDir = roomTo - roomFrom; walkDir.y = 0;
                bool walking = roomWalk < 1f && walkDir.sqrMagnitude > 0.01f;
                float yaw = walking ? Quaternion.LookRotation(walkDir).eulerAngles.y
                          : RoomFacing(room, RoomSpot) ?? (toCentre.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toCentre).eulerAngles.y : room.SpawnYaw);
                var motion = walking ? HumanMotion.Walk : HumanMotion.Stand;
                // Sitting on the bed, the sofa or the barber's chair.
                if (!walking && (RoomSpot == "bed" || RoomSpot == "sofa" || RoomSpot == "chair") && RoomSeat(room, RoomSpot, out var seat)) { at = seat; motion = HumanMotion.Seated; }
                player.AirLift = 0;
                player.Tilt = Quaternion.identity;
                player.Pose(at, yaw, walking ? 1.3f : 0f, motion, realDt);
                // The camera: inside the room, a little above head height, looking at the player from the room's middle.
                var dir = toCentre.sqrMagnitude > 0.04f ? toCentre.normalized : Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var from = at + dir * 2.6f + Vector3.up * 1.6f;
                if (room.Bounds.size.sqrMagnitude > 0.01f)
                {
                    var b = room.Bounds;
                    from = new Vector3(Mathf.Clamp(from.x, b.min.x + 0.35f, b.max.x - 0.35f), Mathf.Clamp(from.y, b.min.y + 0.4f, b.max.y - 0.25f), Mathf.Clamp(from.z, b.min.z + 0.35f, b.max.z - 0.35f));
                }
                var look = new Vector3(at.x, (motion == HumanMotion.Seated ? at.y : at.y + 1.1f), at.z);
                if ((look - from).sqrMagnitude < 0.04f) from = look + Vector3.up * 0.8f + Vector3.back;
                Camera.Cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(look - from));
                Camera.Cam.fieldOfView = 58f;
                return true;
            }
            if (!LifeBusy || City.CurrentVehicle != null) return false;
            var f = City.Foot;
            var pos = Units.ToWorld(f.Position, CityBuilder.Kerb * KerbAt(f.Position));
            float yawNow = Units.Yaw(f.Heading);
            var act = HumanMotion.Stand;
            if (LifeUi.Open == LifeSimPanels.Sheet.Gym && workout != null && !workout.Done && workout.Time > Workout.Lead)
                act = (int)((workout.Time - Workout.Lead) / workout.Interval) % 2 == 0 ? HumanMotion.Punch : HumanMotion.Stand;
            if (LifeUi.Open == LifeSimPanels.Sheet.Court && LifeProps.BallFlying) act = HumanMotion.Punch;
            player.AirLift = 0;
            player.Pose(pos, yawNow, 0, act, realDt);
            // Frame the player from the side.
            var side = Quaternion.Euler(0, yawNow + 120f, 0) * Vector3.forward;
            var camFrom = pos + side * 4.2f + Vector3.up * 2.0f;
            var target = pos + Vector3.up * 1.1f + Quaternion.Euler(0, yawNow, 0) * Vector3.forward * 1.2f;
            Camera.Cam.transform.SetPositionAndRotation(camFrom, Quaternion.LookRotation(target - camFrom));
            Camera.Cam.fieldOfView = 50f;
            return true;
        }

        // MARK: Rooms (phases 9-11)

        // The interiors API (World/Interiors.cs) is read only through these.
        static Vector3 RoomSpawn(InteriorInfo r) => r.Spawn;
        static bool RoomPoint(InteriorInfo r, string name, out Vector3 at) => r.Point(name, out at);
        static bool RoomSeat(InteriorInfo r, string name, out Vector3 at) => r.Seats.TryGetValue(name, out at);
        static float? RoomFacing(InteriorInfo r, string name) => name != null && r.Facing.TryGetValue(name, out float y) ? y : (float?)null;

        static readonly string[] SpotOrder = { "wardrobe", "mirror", "bed", "tv", "sofa", "kitchen", "fridge", "rack", "rack2", "rack3", "shelf", "changing", "chair", "chair2", "waiting", "counter" };

        /// <summary>The interaction points this room has, in a sensible order.</summary>
        public List<string> RoomSpots()
        {
            var list = new List<string>();
            if (room == null) return list;
            foreach (var n in SpotOrder) if (RoomPoint(room, n, out _)) list.Add(n);
            return list;
        }

        public bool RoomHas(string spot) => room != null && RoomPoint(room, spot, out _);

        InteriorInfo RoomFor(InteriorKind kind)
        {
            if (rooms.TryGetValue(kind, out var r) && r != null) return r;
            var holder = new GameObject("Room." + kind).transform;
            holder.SetParent(interiorsRoot, false);
            holder.localPosition = new Vector3((int)kind * 60f, 0, 0);
            r = Interiors.Build(kind, holder);
            rooms[kind] = r;
            // The middle of the room (for the camera).
            roomCentres[kind] = r.Bounds.size.sqrMagnitude > 0.01f ? r.Bounds.center : RoomSpawn(r) + holder.forward * 2f;
            holder.gameObject.SetActive(false);
            return r;
        }

        /// <summary>Walks in: fade, then the room (built once and kept). The street waits until you leave.</summary>
        public bool EnterRoom(InteriorKind kind, HomeID home)
        {
            if (State != Mode.Playing || room != null || lifeFade > 0 || City.CurrentVehicle != null) return false;
            roomKind = kind;
            roomHome = home;
            Controls.SetVisible(false);
            Audio.MenuCue(Cue.Checkpoint);
            Hud.Caption("[Door]");
            StartFade(() =>
            {
                var r = RoomFor(kind);
                r.Root.transform.parent.gameObject.SetActive(true);
                room = r;
                roomFrom = roomTo = RoomSpawn(r);
                roomWalk = 1f;
                RoomSpot = null;
                Hud.SetVisible(false);
                if (kind == InteriorKind.Home) Life.HomeVisits++;
                LifeUi.OpenRoom(kind);
                if (kind == InteriorKind.ClothingStore) GoToSpot("mirror");
                else if (kind == InteriorKind.BarberShop) GoToSpot("chair");
                else GoToSpot("wardrobe");
            });
            return true;
        }

        /// <summary>Walks to one of the room's points.</summary>
        public bool GoToSpot(string name)
        {
            if (room == null || !RoomPoint(room, name, out var at)) return false;
            roomFrom = Vector3.Lerp(roomFrom, roomTo, Mathf.SmoothStep(0, 1, roomWalk));
            roomTo = at;
            roomWalk = 0;
            RoomSpot = name;
            return true;
        }

        public void LeaveRoom()
        {
            if (room == null || lifeFade > 0) return;
            EndPreview();
            Hud.Caption("[Door]");
            StartFade(FinishLeaving);
        }

        void FinishLeaving()
        {
            if (room?.Root != null) room.Root.transform.parent.gameObject.SetActive(false);
            room = null;
            RoomSpot = null;
            if (player?.Animator != null) player.Animator.Ground = HumanView.GroundHeight;
            LifeUi.CloseSheet();
            if (State == Mode.Playing) { Hud.SetVisible(true); Controls.SetVisible(true); }
            Camera.Snap();
        }

        void StartFade(Action swap)
        {
            fadeSwap = swap;
            lifeFade = 0.7f;
            if (SkipTitle && !ScriptJobCameras) { lifeFade = 0; swap(); }
        }

        public string SaveAtHome()
        {
            Session.Save();
            Audio.MenuCue(Cue.Checkpoint);
            return "Saved. Everything you own and have done is kept.";
        }

        /// <summary>Sleeps until 8 am (or 7 pm): full health and stamina. The clock moves; business tills don't (they fill
        /// as you play).</summary>
        public string Sleep(bool toMorning)
        {
            if (room == null || roomKind != InteriorKind.Home) return "You can only sleep at home.";
            float target = toMorning ? 8f : 19f;
            if (target <= hour) NewDay();
            SetHour(target);
            lastHour = hour;
            City.SetHealth(City.MaxHealth);
            City.Stamina = 1;
            lifeStamina = 1;
            Life.Sleeps++;
            Session.Save();
            Hud.Caption("[Yawn]");
            return toMorning ? "Morning. Fully rested: health and stamina full. Saved." : "Evening. Fully rested: health and stamina full. Saved.";
        }

        // MARK: Clothes and hair (phases 10-11)

        public string BuyClothing(string id, int colour)
        {
            var r = Wardrobe.Buy(Session.Progress, id, colour, Session.Now);
            if (r != null) return r.Value.Message();
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            return $"Bought: {Wardrobe.Find(id).Value.Name} in {PlayerProfile.ClothColours[colour].name.ToLowerInvariant()}. It's in your wardrobe.";
        }

        public string WearOutfit(Outfit o)
        {
            var r = Wardrobe.Wear(Session.Progress, o);
            if (r != null) return r.Value.Message();
            previewing = false;
            player.SetLook(PlayerLook());
            Session.Save();
            return "Looking good.";
        }

        public string GetHaircut(int hair, int colour, int beard)
        {
            var r = Barber.Apply(Session.Progress, hair, colour, beard, Session.Now);
            if (r != null) return r.Value.Message();
            previewing = false;
            player.SetLook(PlayerLook());
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            return $"Fresh: {PlayerProfile.HairStyles[Session.Progress.Profile.Hair].ToLowerInvariant()}, {PlayerProfile.HairColours[Session.Progress.Profile.HairColour].name.ToLowerInvariant()}.";
        }

        // MARK: Food (phase 12)

        public string Eat(int vendor, string item)
        {
            var v = Food.Vendors[Mathf.Clamp(vendor, 0, Food.Vendors.Count - 1)];
            var r = Food.Eat(Session.Progress, City, v.Id, item, Session.Now);
            if (r != null) return r.Value.Message();
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            var food = Food.Item(v, item).Value;
            return food.BoostSeconds > 0
                ? $"{food.Name}: +{food.Heal:0} health, sprints last {Mathf.RoundToInt((float)(food.BoostScale - 1) * 100)}% longer for {food.BoostSeconds:0} s."
                : $"{food.Name}: +{food.Heal:0} health.";
        }

        public double PlayerHealth => City?.Health ?? 0;

        // MARK: Gym (phase 13)

        public Workout StartWorkout(Exercise e)
        {
            workout = new Workout(e);
            return workout;
        }

        public Workout CurrentWorkout => workout;

        public string FinishWorkout()
        {
            if (workout == null || !workout.Done) return null;
            var w = workout;
            var (str, sta) = w.Finish(Life, Session.Now);
            workout = null;
            int strLevel = LifeStats.Level(Life, LifeStat.Strength), staLevel = LifeStats.Level(Life, LifeStat.Stamina);
            Session.Save();
            Audio.MenuCue(Cue.Success);
            return $"{Workout.Label(w.Kind)} done: {Mathf.RoundToInt((float)(w.Accuracy * 100))}% on the beat, best combo {w.BestCombo}. +{str:0} Strength XP (level {strLevel}), +{sta:0} Stamina XP (level {staLevel}).";
        }

        // MARK: Court (phase 14)

        void StartCourt()
        {
            City.Foot = new VehicleState(LifeSpots.FreeThrowSpot, Math.PI / 2);
            Hold(LifeSpots.Hoop);
            court = new ShootAround();
            LifeUi.OpenCourt();
        }

        public ShootAround CurrentCourt => court;

        public void SetShot(ShotKind k)
        {
            if (court == null) return;
            court.Kind = k;
            City.Foot = new VehicleState(k == ShotKind.FreeThrow ? LifeSpots.FreeThrowSpot : LifeSpots.ThreeSpot, City.Foot.Heading);
            Hold(LifeSpots.Hoop);
        }

        /// <summary>Lets the shot go now (the meter's value, or `meter` from the smoke test).</summary>
        public Court.Result? Shoot(double? meter = null)
        {
            if (court == null || court.Done) return null;
            var r = meter is double m ? court.ReleaseAt(m) : court.Release();
            LifeProps.Shoot(Units.ToWorld(City.Foot.Position, CityBuilder.Kerb) + Vector3.up * 2.1f, Units.ToWorld(LifeSpots.Hoop) + Vector3.up * 3.05f, r);
            Hud.Caption(Court.Scores(r) ? "[Swish]" : r == NeonCore.Court.Result.Rim ? "[Clang]" : "[Miss]");
            return r;
        }

        public string FinishCourt()
        {
            if (court == null || court.Taken == 0) return null;
            var c = court;
            int prize = NeonCore.Court.Record(Session.Progress, Life.Day, c.Points, c.Made, c.Taken, Session.Now);
            court = new ShootAround { Kind = c.Kind };
            Session.Save();
            Audio.MenuCue(prize > 0 ? Cue.Cash : Cue.Checkpoint);
            return $"{c.Made}/{c.Taken} made, {c.Points} pts. Today's best {Life.CourtDailyBest}, record {Life.CourtBest}." + (prize > 0 ? $"  +{Ui.Credits(prize)}" : "  (today's prizes are paid out)");
        }

        // MARK: Pier (phase 15)

        void StartFishing()
        {
            City.Foot = new VehicleState(LifeSpots.FishingSpot, 0);
            Hold(LifeSpots.FishingSpot + new Vec2(200, 0));
            fishing = new FishingSession(lifeRng.Next(), hour >= 20f || hour < 6f);
            LifeUi.OpenFishing();
        }

        public FishingSession CurrentFishing => fishing;

        public void Cast()
        {
            if (fishing == null) return;
            if (fishing.Finished) fishing = new FishingSession(lifeRng.Next(), hour >= 20f || hour < 6f);
            fishing.Cast();
            Hud.Caption("[Line whirs out]");
        }

        /// <summary>Files a landed fish. Returns the line to show.</summary>
        public string LandFish()
        {
            if (fishing == null || fishing.Now != FishingSession.Stage.Landed) return null;
            var f = fishing.Fish;
            var sp = fishing.Species;
            bool record = Fishing.Land(Life, f);
            var log = Life.FishLog[f.Species];
            if (record && log.Count > 1 && f.Size >= sp.MinCm + (sp.MaxCm - sp.MinCm) * 0.7) AddNews(News.Fish(Session.Progress, sp.Name, f.Size, Session.Now));
            fishing = new FishingSession(lifeRng.Next(), hour >= 20f || hour < 6f);
            Session.Save();
            Audio.MenuCue(Cue.Success);
            return $"{sp.Name}, {f.Size:0.0} cm{(record ? "  ·  NEW BEST" : "")}. Worth {Ui.Credits(Fishing.Price(f))} at {Fishing.ShopName}. Bag {Life.Bag.Count}/{Fishing.BagSize}.";
        }

        public string SellCatch()
        {
            int n = Life.Bag.Count;
            int paid = Fishing.SellAll(Session.Progress, Session.Now);
            if (paid <= 0) return "Nothing to sell: catch something at the end of the pier.";
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            return $"{Fishing.ShopName} bought {n} fish: +{Ui.Credits(paid)}.";
        }

        // MARK: Car meet (phase 16)

        public MeetScore? MeetScoreFor(int slot) => slot >= 0 && slot < Session.Progress.Garage.Count ? CarMeet.Score(Session.Progress.Garage[slot], Session.Progress.Upgrades) : (MeetScore?)null;

        public string ShowAtMeet(int slot)
        {
            var p = Session.Progress;
            if (slot < 0 || slot >= p.Garage.Count) return "Bring one of your own cars.";
            int gained = CarMeet.Show(p, slot, CarMeet.Night(Life.Day, hour), meetUnlocked);
            var car = p.Garage[slot];
            int score = CarMeet.Score(car, p.Upgrades).Total;
            if (gained > 0) AddNews(News.Meet(p, car.Model.Spec().DisplayName, score, Session.Now));
            foreach (var tag in meetUnlocked) Hud.Toast($"MEET REWARD: {CarMeet.RewardFor(tag)}", Ui.Gold);
            Session.Save();
            Audio.MenuCue(gained > 0 ? Cue.Success : Cue.Checkpoint);
            if (gained > 0) Hud.Caption("[Crowd cheers]");
            return gained > 0 ? $"The crowd scores your {car.Model.Spec().DisplayName} {score}: +{gained} meet rep (now {Life.MeetRep})." : $"Scored {score}. You've shown a car that good tonight already: come back tomorrow night, or bring a better one.";
        }

        void UpdateMeet()
        {
            bool on = !SkipTitle && LifeSpots.MeetHours(hour) && (City.PlayerPosition - LifeSpots.MeetLot).Length < 900 && room == null;
            if (on && meetCars.Count == 0)
            {
                VehicleID[] show = { VehicleID.Kestrel, VehicleID.Bruiser, VehicleID.Arc };
                int[] bays = { 0, 1, 3 };
                for (int i = 0; i < show.Length; i++) meetCars.Add(City.ParkVehicle(show[i], LifeSpots.MeetBays[bays[i]], -Math.PI / 2));
                for (int i = 0; i < 6; i++)
                {
                    var h = humanPool.Get(HumanLook.Random((ulong)(9001 + i * 37)));
                    meetCrowd.Add(h);
                }
            }
            else if (!on && meetCars.Count > 0) ClearMeet();
        }

        void ClearMeet()
        {
            if (City != null)
                foreach (var i in meetCars) if (i < City.Vehicles.Count && City.CurrentVehicleIndex != i) City.RetireVehicle(i);
            meetCars.Clear();
            colouredMeet.Clear();
            foreach (var h in meetCrowd) humanPool.Release(h);
            meetCrowd.Clear();
        }

        static readonly Color[] MeetPaint = { new Color(0.9f, 0.85f, 0.95f), new Color(0.05f, 0.5f, 0.55f), new Color(0.95f, 0.4f, 0.05f) };

        void PoseMeetCrowd(float dt)
        {
            for (int i = 0; i < meetCars.Count; i++)
                if (ViewOf(meetCars[i]) is VehicleView v && !colouredMeet.Contains(meetCars[i])) { v.SetColour(MeetPaint[i % MeetPaint.Length]); colouredMeet.Add(meetCars[i]); }
            if (meetCrowd.Count == 0) return;
            var focus = Units.ToWorld(LifeSpots.MeetLot) + Vector3.up * 1f;
            for (int i = 0; i < meetCrowd.Count; i++)
            {
                var bay = LifeSpots.MeetBays[i % LifeSpots.MeetBays.Count];
                var at = Units.ToWorld(bay + new Vec2(-40 + (i % 2) * 80, 70 + (i / 3) * 18));
                var look = focus - at; look.y = 0;
                meetCrowd[i].Pose(at, Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look : Vector3.forward).eulerAngles.y, 0, HumanMotion.Stand, dt);
            }
        }

        readonly HashSet<int> colouredMeet = new HashSet<int>();

        // MARK: Street events (phase 17)

        void TryRollEvent()
        {
            // Not in the smoke test (it starts events itself; a random one would get in the way of the other checks).
            if (SkipTitle || Missions.Active || TestDriving || Skate.Active || City.Pursuit.Heat.Stars > 0 || room != null) return;
            StreetEvents.ReadyKinds(Life, Session.Now, ref lifeRng, readyKinds);
            for (int i = 0; i < readyKinds.Count; i++) if (StartStreetEvent(readyKinds[i])) return;
        }

        /// <summary>Starts an event of this kind near the player (ignoring the cooldowns). False when there's nowhere for it.</summary>
        public bool StartStreetEvent(StreetEventKind k)
        {
            if (lifeEvent != null || City == null) return false;
            var at = City.PlayerPosition;
            var d = City.District;
            switch (k)
            {
                case StreetEventKind.StalledCar:
                {
                    if (!NearTile(at, 220, 600, true, out var spot)) return false;
                    eventCar = City.ParkVehicle(VehicleID.Dorado, spot, d.Tile(spot + new Vec2(128, 0)).IsRoad() ? 0 : Math.PI / 2);
                    lifeEvent = StreetEvents.Make(k, spot, spot, null, eventCar, Session.Now, Life);
                    break;
                }
                case StreetEventKind.PurseSnatcher:
                {
                    int best = -1;
                    var crowd = City.Crowd.People;
                    for (int i = 0; i < crowd.Count; i++)
                    {
                        var ped = crowd[i];
                        double dd = (ped.Position - at).Length;
                        if (ped.Mode == PedestrianMode.Walk && dd > 120 && dd < 450) { best = i; break; }
                    }
                    if (best < 0) return false;
                    var person = crowd[best];
                    person.Mode = PedestrianMode.Flee;
                    person.Timer = 40;
                    person.Target = at;
                    crowd[best] = person;
                    lifeEvent = StreetEvents.Make(k, person.Position, person.Position, null, person.Id, Session.Now, Life);
                    break;
                }
                case StreetEventKind.LostTourist:
                {
                    if (!NearTile(at, 150, 450, false, out var spot)) return false;
                    Landmark? pick = null;
                    foreach (var l in Discovery.Landmarks)
                    {
                        double dd = (l.Position - spot).Length;
                        if (dd > 900 && dd < 3200) { pick = l; break; }
                    }
                    if (!(pick is Landmark lm)) return false;
                    var goal = GpsRoute.Snap(d, lm.Position) ?? lm.Position;
                    lifeEvent = StreetEvents.Make(k, spot, goal, lm.Name, -1, Session.Now, Life);
                    tourist = humanPool.Get(HumanLook.Random((ulong)(Session.Now * 13) + 5));
                    break;
                }
                default:
                {
                    int vi = -1;
                    double bestD = 1500;
                    for (int i = 0; i < Food.Vendors.Count; i++)
                    {
                        double dd = (Food.Vendors[i].At - at).Length;
                        if (dd < bestD) { bestD = dd; vi = i; }
                    }
                    if (vi < 0) return false;
                    var vendor = Food.Vendors[vi];
                    (string name, Vec2 at)? drop = null;
                    foreach (var dp in LifeSpots.DropPoints)
                    {
                        double dd = (dp.at - vendor.At).Length;
                        if (dd > 700 && dd < 2600) { drop = dp; break; }
                    }
                    if (drop == null) return false;
                    lifeEvent = StreetEvents.Make(k, vendor.At, drop.Value.at, drop.Value.name, vi, Session.Now, Life);
                    break;
                }
            }
            Hud.Toast($"{lifeEvent.Title.ToUpperInvariant()}: {StreetEvents.Brief(lifeEvent)}", Ui.Teal);
            Hud.Caption("[Someone calls for help]");
            Audio.MenuCue(Cue.Checkpoint);
            return true;
        }

        /// <summary>A road (or sidewalk) tile centre between `min` and `max` points away.</summary>
        bool NearTile(Vec2 at, double min, double max, bool road, out Vec2 spot)
        {
            var d = City.District;
            spot = at;
            int cols = (int)(max / d.TileSize) + 1;
            var c0 = d.Coord(at);
            int start = LifeRandom.Below(ref lifeRng, 4);
            for (int pass = 0; pass < 2; pass++)
                for (int dr = -cols; dr <= cols; dr++)
                    for (int dc = -cols; dc <= cols; dc++)
                    {
                        int r = c0.Row + ((dr + start) % 2 == 0 ? dr : -dr), c = c0.Col + dc;
                        if (r < 0 || c < 0 || r >= d.Rows || c >= d.Cols) continue;
                        var t = new TileCoord(c, r);
                        var k = d.Tile(t);
                        if (road ? k != TileKind.Road : k != TileKind.Sidewalk && k != TileKind.Plaza) continue;
                        var centre = d.Center(t);
                        double dist = (centre - at).Length;
                        if (dist < min || dist > max) continue;
                        if (pass == 0 && LifeRandom.Below(ref lifeRng, 3) != 0) continue;
                        spot = centre;
                        return true;
                    }
            return false;
        }

        Vec2 EventTargetAt()
        {
            if (lifeEvent == null) return Vec2.Zero;
            if (lifeEvent.Kind == StreetEventKind.StalledCar && eventCar >= 0 && eventCar < City.Vehicles.Count) return City.Vehicles[eventCar].State.Position;
            if (lifeEvent.Kind == StreetEventKind.PurseSnatcher)
            {
                var crowd = City.Crowd.People;
                for (int i = 0; i < crowd.Count; i++) if (crowd[i].Id == lifeEvent.Target) return crowd[i].Position;
            }
            return lifeEvent.Spot;
        }

        void StepStreetEvent(double dt)
        {
            if (lifeEvent == null || State != Mode.Playing) return;
            var e = lifeEvent;
            var input = new StreetEventInput { Player = City.PlayerPosition, OnFoot = City.IsOnFoot, Speed = City.CurrentVehicle?.State.Speed ?? City.Foot.Speed, TargetAt = e.Spot };
            if (e.Kind == StreetEventKind.StalledCar)
            {
                if (eventCar < 0 || eventCar >= City.Vehicles.Count || City.Vehicles[eventCar].Retired) input.TargetGone = true;
                else
                {
                    var stalled = City.Vehicles[eventCar];
                    input.TargetAt = stalled.State.Position;
                    if (City.CurrentVehicleIndex == eventCar) input.TargetGone = true;
                    var mine = City.CurrentVehicle;
                    if (mine != null) input.Touching = (mine.State.Position - stalled.State.Position).Length < mine.Spec.Radius + stalled.Spec.Radius + 14;
                    // Pushing on foot rolls it slowly the way you push.
                    if (City.IsOnFoot && (City.Foot.Position - stalled.State.Position).Length <= StreetEvents.PushRange)
                    {
                        var dir = stalled.State.Position - City.Foot.Position;
                        double len = dir.Length;
                        if (len > 1) stalled.State.Position += dir * (14 * dt / len);
                    }
                }
            }
            else if (e.Kind == StreetEventKind.PurseSnatcher)
            {
                input.TargetGone = true;
                var crowd = City.Crowd.People;
                for (int i = 0; i < crowd.Count; i++)
                {
                    if (crowd[i].Id != e.Target) continue;
                    var ped = crowd[i];
                    input.TargetAt = ped.Position;
                    input.TargetDown = ped.Mode == PedestrianMode.Down;
                    input.TargetGone = ped.Mode == PedestrianMode.Inside || ped.Mode == PedestrianMode.Entering;
                    if (ped.Mode == PedestrianMode.Flee || ped.Mode == PedestrianMode.Walk)
                    {
                        // Keeps running from the player.
                        ped.Mode = PedestrianMode.Flee;
                        ped.Timer = Math.Max(ped.Timer, 1.5);
                        ped.Target = City.PlayerPosition;
                        crowd[i] = ped;
                    }
                    break;
                }
            }
            bool over = StreetEvents.Step(e, input, dt);
            // The tourist gets in.
            if (tourist != null && e.Now == StreetEvent.Stage.Carrying && tourist.Root.activeSelf) { tourist.Root.SetActive(false); Hud.Toast($"They're in. Drop them at {e.GoalName}", Ui.Teal); }
            else if (e.Kind == StreetEventKind.VendorDelivery && e.Now == StreetEvent.Stage.Carrying && !deliveryPicked) { deliveryPicked = true; Hud.Toast($"Order picked up. Take it to {e.GoalName}", Ui.Teal); }
            if (!over) return;
            FinishStreetEvent();
        }

        void FinishStreetEvent()
        {
            var e = lifeEvent;
            if (e == null) return;
            LifeEventsFinished++;
            if (e.Now == StreetEvent.Stage.Done)
            {
                int paid = StreetEvents.Complete(Session.Progress, e, Session.Now);
                if (e.Kind == StreetEventKind.PurseSnatcher)
                {
                    // Stopping a thief isn't a crime.
                    City.Reports.Clear();
                    if (City.Pursuit.Heat.Stars <= 1) City.Pursuit.ClearHeat();
                }
                AddNews(News.Helped(Session.Progress, e.Kind, Session.Now));
                Hud.Toast($"{e.Title.ToUpperInvariant()} SORTED  +{Ui.Credits(paid)}", Ui.Good);
                Audio.MenuCue(Cue.Cash);
                Haptics.Success();
                Session.Save();
            }
            else Hud.Toast($"{e.Title}: {e.Why}", Ui.Sunset);
            EndStreetEvent(true);
        }

        void EndStreetEvent(bool keepCar)
        {
            if (lifeEvent != null && eventCar >= 0)
            {
                if (keepCar) { eventCarRetire = eventCar; eventCarRetireIn = 20f; }
                else if (City != null && eventCar < City.Vehicles.Count && City.CurrentVehicleIndex != eventCar) City.RetireVehicle(eventCar);
            }
            eventCar = -1;
            if (tourist != null) { humanPool.Release(tourist); tourist = null; }
            deliveryPicked = false;
            lifeEvent = null;
        }

        /// <summary>For the smoke test: drop any event in progress.</summary>
        public void ScriptClearEvent() => EndStreetEvent(false);

        // MARK: Business decisions (phase 18)

        public string DecideBusiness(bool accept)
        {
            var p = Session.Progress;
            int offer = p.Life.Offer;
            var r = BusinessWeek.Decide(p, accept, Session.Now);
            if (r == BusinessWeek.Refusal.NotEnoughCredits) return $"A push costs {Ui.Credits(BusinessWeek.MarketingCost(p.Life.OfferFor))}.";
            if (r != null) return "Nothing to decide this week.";
            Session.Save();
            if (accept) Audio.MenuCue(Cue.Cash);
            return accept ? $"Done: {BusinessWeek.ChoiceTitle((BusinessChoice)offer).TrimEnd('?').ToLowerInvariant()} for the {p.Life.DecisionFor.Spec().Name}, until the week ends." : "You passed this week. Sometimes that's the right call.";
        }
    }

    /// <summary>Outfit (NeonCore indices) → the 3D people's look.</summary>
    public static class LifeLooks
    {
        static Color Cloth(int i) => Ui.ToColor(PlayerProfile.ClothColours[Mathf.Clamp(i, 0, PlayerProfile.ClothColours.Length - 1)].colour);

        public static HumanLook Of(PlayerProfile profile, LifeState life)
        {
            var look = Looks.FromProfile(profile);
            if (profile == null || life == null || !life.HasOutfit) return look;
            return Dress(look, life.Worn);
        }

        public static HumanLook Dress(HumanLook look, Outfit o)
        {
            look.Top = (TopKind)Mathf.Clamp(o.Top, 0, 5);
            look.TopColour = Cloth(o.TopColour);
            look.TopPattern = ClothPattern.Solid;
            look.TopPrint = 0;
            look.Jacket = o.Jacket && look.Top != TopKind.Hoodie && look.Top != TopKind.Dress;
            look.JacketStyle = (JacketKind)Mathf.Clamp(o.JacketKind, 0, 4);
            look.JacketColour = Cloth(o.JacketColour);
            look.Bottom = (BottomKind)Mathf.Clamp(o.Bottom, 0, 3);
            look.BottomColour = Cloth(o.BottomColour);
            look.BottomPattern = o.BottomColour == 9 && look.Bottom == BottomKind.Trousers ? ClothPattern.Denim : ClothPattern.Solid;
            look.Shoes = (ShoeKind)Mathf.Clamp(o.Shoes, 0, 3);
            look.ShoeColour = Cloth(o.ShoeColour);
            look.Hat = (HatKind)Mathf.Clamp(o.Hat, 0, 4);
            look.HatColour = Cloth(o.HatColour);
            return look;
        }
    }
}
