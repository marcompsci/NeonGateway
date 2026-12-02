using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8, phases 17-24, wired into the street loop (hooks declared in GameFeatures.cs): weather events from the
    /// calendar (marine fog nights over the bay, heatwaves that send people to the shade and onto the beach,
    /// thunderstorms with wind-blown rain, splashes and slower traffic), the Tidelight Festival (dressing, crowds,
    /// fireworks, festival jobs, festival-week trade), the Aurora Night Market (stalls you buy from), the race league
    /// (points from the series, the Thursday finals against all three rivals), Harbor Patrol's helicopter at five stars,
    /// the stunt ramps (slow motion in the air), the neon tags, the landmark photo hunt and the calendar's reminders.
    /// Rules are in NeonCore/Events; everything is saved in `PlayerProgress.Round8` ("round8").
    /// </summary>
    public sealed partial class Bootstrap
    {
        public EventsState Events8 => Round8State.Of(Session.Progress);
        public Atmosphere Sky8 => sky;
        public bool StormRaining => stormRain;
        /// <summary>The highest the car's view was lifted during the last scripted jump (metres).</summary>
        public float LastStuntLift { get; private set; }
        public FestivalDressing Dressing8 { get; private set; }
        public CollectiblesView Collectibles8 { get; private set; }
        public FestivalWeather WeatherFx8 { get; private set; }
        public PoliceHeliView HeliView { get; private set; }
        public EventsPanels EventsUi { get; private set; }
        public readonly PoliceHelicopter Heli = new PoliceHelicopter();
        public readonly StuntRun Stunt = new StuntRun();
        public WeatherEvent WeatherKind8 { get; private set; }
        public float WeatherStrength8 { get; private set; }
        public bool FestivalOn8 { get; private set; }
        public bool MarketOn8 { get; private set; }
        public bool FireworksOn8 { get; private set; }
        public int CityDay => Events8.Day;
        public TimedCourse Finals { get; private set; }
        public bool FinalsRunning => Finals != null;
        public float FinalsCountdown => finalsCountdown;
        public RaceLeague.Result? LastFinals { get; private set; }
        public StuntResult? LastStunt { get; private set; }
        public string LastEventsNotice { get; private set; }
        public int TagsCollectedNow { get; private set; }
        public int ShadeTurns { get; private set; }
        public int PacedCars { get; private set; }
        public int EventCrowdShown => eventCrowd.Count;
        public VehicleView FinalsGhost(int i) => i >= 0 && i < finalsGhosts.Length ? finalsGhosts[i] : null;
        /// <summary>The smoke test and previews force the events (else the calendar decides).</summary>
        public bool? ForceFestival, ForceMarket, ForceFireworks;
        public WeatherEvent? ForceWeather;
        public float ForceWeatherStrength = 1f;

        float eventsClock, shadeClock, paceClock, tagClock, toastClock, heliNoteClock;
        bool stormRain, wasPaced;
        int crowdGroup = -1;
        float finalsCountdown, slowmo = 1f;
        int finalsCar = -1, finalsSeason = -1;
        Vec2 stuntPrev;
        bool stuntPrevValid;
        SplitMix64 eventsRng = new SplitMix64(0x8E5E57);
        readonly List<string> reminderLines = new List<string>(4);
        readonly Queue<string> toastQueue = new Queue<string>();
        readonly List<HumanView> eventCrowd = new List<HumanView>(14);
        readonly List<(Vector3 at, float yaw, HumanMotion motion, IdleActivity idle)> crowdSpots = new List<(Vector3, float, HumanMotion, IdleActivity)>(14);
        readonly VehicleView[] finalsGhosts = new VehicleView[3];
        static readonly Color[] RivalTint = { new Color(1f, 0.8f, 0.25f, 0.34f), new Color(1f, 0.5f, 0.15f, 0.34f), new Color(0.65f, 0.5f, 1f, 0.34f) };
        float[] lineS;
        int playerAlong, playerAlongHint;
        readonly int[] rivalHint = new int[3];

        partial void InitEvents()
        {
            Dressing8 = new FestivalDressing(world);
            Collectibles8 = new CollectiblesView(world);
            WeatherFx8 = new FestivalWeather(world);
            HeliView = new PoliceHeliView(world);
            EventsUi = new EventsPanels(menus, this);
            Photo.CaptureTapped += () => SnapHunt();
            eventsRng = new SplitMix64((ulong)Environment.TickCount | 5UL);
            MapPlaces.Register(PlaceKind.Food, NightMarket.Name, NightMarket.Centre, "Friday and Saturday nights from 6 PM: food, crafts, rare paint and rims.");
            MapPlaces.Register(PlaceKind.Food, Festival.Name, Festival.Centre, "Brisa Boulevard and Sundial Pier, three days every city year (see CALENDAR).");
            foreach (var r in StuntJumps.All) MapPlaces.Register(PlaceKind.Job, "Stunt ramp: " + r.Name, r.Lip, $"Hit it at {r.MinSpeed * 3.6:0} km/h or more to clear {r.ClearDistance:0} m.");
            MapPlaces.Register(PlaceKind.Job, RaceLeague.FinalsName, RaceLeague.Start.Position, "Thursdays, for drivers with enough league points (see CALENDAR).");
            // The round-8 phone (UI/UxCore8.cs): when the apps appear, and which toasts go to the notification centre.
            AppUnlocks.Register("CALENDAR", (p, slot) => p.PlaytimeSeconds >= 240 || Round8State.Of(p).MarketsVisited > 0 || Round8State.Of(p).FestivalsVisited > 0 || RaceSeries.IsUnlocked(p));
            AppUnlocks.Register("COLLECT", (p, slot) => { var e = Round8State.Of(p); return p.PlaytimeSeconds >= 900 || e.Tags.Count > 0 || e.Jumps > 0 || e.Photos.Count > 0 || e.Souvenirs.Count > 0; });
            foreach (var pre in new[] { "Today:", "Tonight:", "Forecast:", "LEAGUE:", "TIDELIGHT FESTIVAL", "AURORA NIGHT MARKET", "FOG ROLLING", "HEATWAVE", "THUNDERSTORM" })
                NoticeRules.AddPrefix(pre, NoticeKind.Event, "CALENDAR");
            foreach (var pre in new[] { "NEON TAG", "PHOTO HUNT" }) NoticeRules.AddPrefix(pre, NoticeKind.Event, "COLLECT");
        }

        partial void CloseEvents()
        {
            EventsUi?.Close();
            EventsUi?.ShowPrompt(null);
            EndFinals(null);
            Stunt.Cancel();
            SetSlowmo(1f);
            ReleaseEventCrowd();
            Heli.Reset();
            HeliView?.Hide();
            Dressing8?.Show(false, false);
            WeatherFx8?.Clear();
            if (stormRain) { Weather.Release(); stormRain = false; }
            if (sky != null) { sky.FogBank = 0f; sky.Heat = 0f; }
            if (Weather != null) Weather.Wind = 0f;
        }

        partial void ResetEvents()
        {
            CloseEvents();
            Events8.LastHour = -1f;
            toastQueue.Clear();
            RefreshTagMap();
        }

        // MARK: Every frame (frozen or not)

        bool eventsJobsHooked;

        partial void TickEvents(float dt)
        {
            // The mission director is made after the features: listen to it once it's there.
            if (!eventsJobsHooked && Missions != null) { Missions.Finished += EventsJobFinished; eventsJobsHooked = true; }
            EventsUi.Tick(dt);
            if (State != Mode.Playing || City == null) { EventsUi.ShowPrompt(null); EventsUi.FinalsLine(null); EventsUi.HeliLine(null); return; }
            var s = Events8;
            if (EventCalendar.AdvanceClock(s, hour)) OnNewDay(s);
            WeatherTick(s, dt);

            FestivalOn8 = ForceFestival ?? EventCalendar.FestivalOn(s.Day, hour);
            MarketOn8 = ForceMarket ?? EventCalendar.MarketOn(s.Day, hour);
            FireworksOn8 = FestivalOn8 && (ForceFireworks ?? EventCalendar.FireworksOn(s.Day, hour));
            Dressing8.Show(FestivalOn8, MarketOn8);

            eventsClock += dt;
            if (eventsClock >= 1f)
            {
                eventsClock = 0f;
                SlowEventsTick(s);
            }
            // Reminder toasts, one every few seconds.
            toastClock -= dt;
            if (toastClock <= 0f && toastQueue.Count > 0 && !Frozen)
            {
                toastClock = 3f;
                Hud.Toast(toastQueue.Dequeue(), Ui.Sunset);
            }
            UpdateEventsPrompt();
        }

        void OnNewDay(EventsState s)
        {
            RaceLeague.Roll(s, s.Day);
            Say8($"{EventCalendar.DayName(s.Day)}: a new day in Port Aurora");
        }

        void Say8(string line) => LastEventsNotice = line;

        void SlowEventsTick(EventsState s)
        {
            var p = Session.Progress;
            double now = Session.Now;
            // Festival-week trade while the festival runs.
            if (Festival.ApplyMarket(p, s, FestivalOn8, now) && FestivalOn8) Say8("Festival week for the businesses");
            var at = City.PlayerPosition;
            if (Festival.Visit(s, s.Day, hour, at))
            {
                Hud.Toast($"{Festival.Name.ToUpperInvariant()}: lanterns on Brisa, fireworks at 9 PM", Ui.Sunset);
                Say8("Visited the festival");
                AddEventNews("tidelight." + EventCalendar.FestivalFirstDay(s.Day), $"{Festival.Name} lights up Brisa Boulevard",
                    "Lanterns over the boulevard, stalls on every corner and fireworks over the bay each night at nine. Busy days for the taco trucks.");
            }
            if (Festival.SawFireworks(s, s.Day, hour, at)) { Hud.Toast("Fireworks over the bay!", Ui.Magenta); Hud.Caption("[Fireworks bursting]"); }
            if (NightMarket.Visit(s, s.Day, hour, at)) Hud.Toast($"{NightMarket.Name.ToUpperInvariant()} is open: stalls in Aurora Plaza", Ui.Sunset);
            // The morning's reminders.
            if (EventCalendar.Reminders(s, hour, reminderLines, RaceLeague.Qualified(s, s.Day)) > 0)
                foreach (var l in reminderLines) toastQueue.Enqueue(l);
            UpdateEventCrowd();
        }

        void AddEventNews(string key, string head, string body)
        {
            try { if (News.Once(Session.Progress.Life, key, head, body, "events", Session.Now) != null) Say8("News: " + head); }
            catch (Exception e) { Debug.LogWarning("[NG] events news: " + e.Message); }
        }

        // MARK: Weather events (phase 17)

        void WeatherTick(EventsState s, float dt)
        {
            var (kind, strength) = ForceWeather is WeatherEvent fw ? (fw, ForceWeatherStrength) : EventCalendar.WeatherNow(s.Day, hour);
            if (Session.Settings.ClearWeatherOnly && ForceWeather == null) { kind = WeatherEvent.Clear; strength = 0f; }
            WeatherKind8 = strength > 0f ? kind : WeatherEvent.Clear;
            WeatherStrength8 = WeatherKind8 == WeatherEvent.Clear ? 0f : strength;
            var at = City.PlayerPosition;
            float fogWant = kind == WeatherEvent.MarineFog ? (float)CityWeather.FogAt(City.District, at, strength) : 0f;
            float heatWant = kind == WeatherEvent.Heatwave ? strength : 0f;
            sky.FogBank = Mathf.MoveTowards(sky.FogBank, fogWant, dt * 0.15f + (ForceWeather != null ? 1f : 0f));
            sky.Heat = Mathf.MoveTowards(sky.Heat, heatWant, dt * 0.15f + (ForceWeather != null ? 1f : 0f));
            bool storm = kind == WeatherEvent.Thunderstorm;
            Weather.Wind = storm ? strength : Mathf.MoveTowards(Weather.Wind, 0f, dt * 0.2f);
            bool rain = CityWeather.Raining(kind, strength);
            if (rain && !stormRain) { Weather.SetRain(true); stormRain = true; }
            else if (!rain && stormRain) { Weather.Release(); stormRain = false; }

            // A light hand on the street: slower traffic in the storm, shade-seekers in the heat.
            paceClock -= dt;
            if (paceClock <= 0f)
            {
                paceClock = 1f;
                double scale = CityWeather.TrafficScale(kind, strength);
                if (scale < 0.999 || wasPaced) { PacedCars += CityWeather.PaceTraffic(City, scale); wasPaced = scale < 0.999; }
            }
            if (kind == WeatherEvent.Heatwave && strength > 0.3f)
            {
                shadeClock -= dt;
                if (shadeClock <= 0f) { shadeClock = 2f; ShadeTurns += CityWeather.SeekShade(City.Crowd, City.District, at, 90 * Units.PointsPerMetre, 3, ref eventsRng); }
            }
            // Out in it: the city's weather log, the trophy counts, a line in The Tidewire.
            if (kind != WeatherEvent.Clear && strength > 0.5f && EventCalendar.LogWeather(s, s.Day, kind))
            {
                string line = kind == WeatherEvent.MarineFog ? "FOG ROLLING IN off the bay: headlights on" : kind == WeatherEvent.Heatwave ? "HEATWAVE: everyone's heading for the shade and the beach" : "THUNDERSTORM: slick roads, slower traffic";
                Hud.Toast(line, new Color(0.75f, 0.85f, 1f));
                if (kind == WeatherEvent.Thunderstorm) Hud.Caption("[Thunder rolling]");
                AddEventNews($"weather.{s.Day}.{(int)kind}", EventCalendar.WeatherTitle(kind) + " over Port Aurora", EventCalendar.WeatherDetail(kind));
                Say8("Weather: " + EventCalendar.WeatherTitle(kind));
            }
        }

        // MARK: Only while the street runs

        partial void StreetTickEvents(float dt)
        {
            if (State != Mode.Playing || City == null) return;
            StuntTick(dt);
            HeliTick(dt);
            FinalsTick(dt);
            tagClock -= dt;
            if (tagClock <= 0f) { tagClock = 0.25f; TagTick(); }
        }

        // MARK: Stunt jumps (phase 22)

        void SetSlowmo(float scale)
        {
            if (Mathf.Approximately(slowmo, scale)) return;
            slowmo = scale;
            // Slow motion only in the live game (the smoke test steps the clock itself).
            if (Application.isPlaying && !SkipTitle) Time.timeScale = scale;
        }

        void StuntTick(float dt)
        {
            var car = City.CurrentVehicle;
            if (car == null) { if (Stunt.Active) { Stunt.Cancel(); SetSlowmo(1f); } stuntPrevValid = false; return; }
            var pos = car.State.Position;
            double speed = car.State.Speed / Units.PointsPerMetre;
            if (Stunt.Active)
            {
                if (Frozen) SetSlowmo(1f);
                var res = Stunt.Step(dt, pos, speed);
                if (res is StuntResult r) Landed(r);
            }
            else if (stuntPrevValid)
            {
                int i = StuntJumps.Detect(stuntPrev, pos, car.State.Velocity);
                if (i >= 0)
                {
                    Stunt.Launch(i, pos, speed);
                    if (Stunt.Big) { SetSlowmo(reducedMotion ? 0.6f : 0.4f); Hud.Caption("[Engine roaring, then silence]"); }
                    Say8("Stunt jump: " + StuntJumps.All[i].Name);
                }
            }
            stuntPrev = pos;
            stuntPrevValid = true;
        }

        void Landed(StuntResult r)
        {
            SetSlowmo(1f);
            LastStunt = r;
            var ramp = StuntJumps.All[r.Ramp];
            int paid = StuntJumps.Record(Session.Progress, r, Session.Now);
            var s = Events8;
            if (r.Cleared)
            {
                NeonGateway.GameCenterHooks.JumpLanded(r.Distance);
                EventsUi.Banner($"{ramp.Name.ToUpperInvariant()}  ·  CLEARED\n{r.Distance:0.0} m  ·  {r.Air:0.0} s air  ·  {r.Score} pts{(paid > 0 ? "  ·  +" + Ui.Credits(paid) : "")}", Ui.Gold);
                Audio.MenuCue(Cue.Success);
                Haptics.Success();
            }
            else
            {
                EventsUi.Banner(r.Crashed ? $"{ramp.Name.ToUpperInvariant()}  ·  BAILED" : $"{ramp.Name.ToUpperInvariant()}  ·  {r.Distance:0.0} m\nNeed {ramp.MinSpeed * 3.6:0} km/h to clear {ramp.ClearDistance:0} m", Ui.Sunset, 3f);
                Haptics.Impact(0.6f);
            }
            Say8($"Stunt {(r.Cleared ? "cleared" : "missed")}: {ramp.Name} ({s.Stunts.Count}/{StuntJumps.Count})");
            Session.Save();
        }

        /// <summary>For the smoke test: a jump from `ramp` at `speedMs` straight off the lip (the car is placed on the
        /// run-up and driven through the sim). Returns the result once it lands, or null.</summary>
        public StuntResult? ScriptStunt(int ramp, double speedMs, float dt)
        {
            var r = StuntJumps.All[ramp];
            var car = City.CurrentVehicle;
            if (car == null) return null;
            LastStunt = null;
            var start = r.Lip - r.Forward * (3 * Units.PointsPerMetre);
            City.Teleport(start, r.Heading);
            car = City.CurrentVehicle;
            stuntPrevValid = false;
            LastStuntLift = 0f;
            int ci = City.CurrentVehicleIndex ?? -1;
            for (int i = 0; i < 400 && LastStunt == null; i++)
            {
                car = City.CurrentVehicle;
                if (car == null) break;
                car.State.Heading = r.Heading;
                car.State.Velocity = r.Forward * (speedMs * Units.PointsPerMetre);
                Tick(dt);
                if (Stunt.Active && ViewOf(ci) is VehicleView v)
                    LastStuntLift = Mathf.Max(LastStuntLift, v.Root.transform.position.y - EventsGround.Y(City.PlayerPosition));
            }
            return LastStunt;
        }

        // MARK: Police helicopter (phase 21)

        double secondsAtFive;

        void HeliTick(float dt)
        {
            int stars = City.Pursuit.Heat.Stars;
            // Round 9 Game Center: time survived at five stars (no allocation).
            if (stars >= 5 && !City.Pursuit.IsBusted) { secondsAtFive += dt; NeonGateway.GameCenterHooks.WantedSurvival(stars, secondsAtFive); }
            else secondsAtFive = 0;
            var pos = City.PlayerPosition;
            bool covered = PoliceHelicopter.Covered(City.District, pos);
            var ev = Heli.Step(pos, stars, covered, dt);
            var s = Events8;
            switch (ev)
            {
                case HeliEventKind.Arrived:
                    s.HeliChases++;
                    Hud.Toast("HELICOPTER UP: get under cover (a tunnel, a garage, thick trees)", new Color(0.75f, 0.9f, 1f));
                    Hud.Caption("[Rotor blades overhead]");
                    Say8("Helicopter up");
                    break;
                case HeliEventKind.Spotted:
                    Hud.Caption("[Searchlight on you]");
                    break;
                case HeliEventKind.Left:
                    if (!City.Pursuit.IsBusted && stars <= PoliceHelicopter.LeaveStars)
                    {
                        s.HeliEscapes++;
                        Hud.Toast("The helicopter's heading home", Ui.Teal);
                        Say8("Lost the helicopter");
                        Session.Save();
                    }
                    break;
            }
            if (Heli.Active && Heli.Sees)
            {
                // It calls you in: the heat can't cool and the patrols search where you are.
                City.Pursuit.Heat.TimeUnseen = 0;
                foreach (var patrol in City.Pursuit.Patrols)
                    if (patrol.Mode != PatrolMode.Cruise) patrol.LastSeen = pos;
            }
            heliNoteClock -= dt;
            string line = !Heli.Active || Heli.Leaving ? null : Heli.Sees ? "HELICOPTER · SPOTLIGHT ON YOU" : covered ? "HELICOPTER · UNDER COVER" : "HELICOPTER · SEARCHING";
            EventsUi.HeliLine(line);
        }

        // MARK: Race league finals (phase 20)

        /// <summary>Puts the player's car on the start line at the top of Paloma Canyon Road with the three rivals beside
        /// it and counts down. Null when it started, else why not. `force` skips the day and qualifying (smoke test).</summary>
        public string StartFinals(bool force = false)
        {
            var p = Session.Progress;
            var s = Events8;
            if (!force && RaceLeague.CanRace(p, s.Day) is RaceLeague.Refusal why) return why.Message();
            if (Missions.Active) return "Finish the job you're on first.";
            if (Finals != null) return "You're already racing.";
            Phone.Close();
            EndTestDrive(false);
            var start = RaceLeague.Start;
            RetireOwnedCars(-1);
            int i = City.LendVehicle(p.SelectedModel, start.Position, start.Heading);
            ownedSlot[i] = p.SelectedVehicle;
            PrepareOwned(i);
            finalsCar = i;
            finalsSeason = EventCalendar.Season(s.Day);
            Finals = RaceLeague.Course(s.FinalsBest > 0 ? s.FinalsBest : (double?)null);
            finalsCountdown = 3.2f;
            Camera.Snap();
            for (int k = 0; k < 3; k++)
            {
                var g = RaceLeague.RivalGhost(k);
                if (finalsGhosts[k] == null)
                {
                    var v = new VehicleView(ModelFor(g.Vehicle), RivalTint[k], world);
                    v.SetGhost(Mats.Clear("r8.ghost" + k, RivalTint[k], 0.9f, 0.2f));
                    v.Root.name = "Finals rival " + RaceSeries.Rivals[k].Name;
                    finalsGhosts[k] = v;
                }
                finalsGhosts[k].SetVisible(true);
                rivalHint[k] = 0;
            }
            if (lineS == null)
            {
                var line = RaceLeague.Line;
                lineS = new float[line.Count];
                for (int k = 1; k < line.Count; k++) lineS[k] = lineS[k - 1] + (float)(line[k] - line[k - 1]).Length;
            }
            playerAlongHint = 0;
            Hud.Toast($"{RaceLeague.FinalsName.ToUpperInvariant()}: Wren, Dash and Mina on the line", Ui.Magenta);
            Audio.MenuCue(Cue.Checkpoint);
            Say8("Finals started");
            return null;
        }

        int AlongIndex(Vec2 p, ref int hint)
        {
            var line = RaceLeague.Line;
            int best = hint;
            double bd = double.MaxValue;
            int from = Math.Max(0, hint - 30), to = Math.Min(line.Count - 1, hint + 120);
            for (int k = from; k <= to; k++)
            {
                var dv = line[k] - p; double d = dv.Dot(dv);
                if (d < bd) { bd = d; best = k; }
            }
            hint = best;
            return best;
        }

        void FinalsTick(float dt)
        {
            if (Finals == null) return;
            var car = City.CurrentVehicle;
            if (finalsCountdown > 0f)
            {
                int before = Mathf.CeilToInt(finalsCountdown);
                finalsCountdown -= dt;
                if (car != null) car.State.Velocity = Vec2.Zero;
                int after = Mathf.CeilToInt(finalsCountdown);
                if (after != before && after > 0) Audio.MenuCue(Cue.UiClick);
                EventsUi.FinalsLine(finalsCountdown > 0f ? CountText(after) : "GO!");
                if (finalsCountdown <= 0f)
                {
                    finalsCountdown = 0f;
                    Finals.Step(RaceLeague.Gates[0].At, true, 0);   // through the start line
                    Audio.MenuCue(Cue.Checkpoint);
                }
                return;
            }
            var pos = car != null ? car.State.Position : City.PlayerPosition;
            var ev = Finals.Step(pos, car != null, dt);
            switch (ev.Kind)
            {
                case CourseEventKind.Checkpoint:
                    Audio.MenuCue(Cue.Checkpoint);
                    break;
                case CourseEventKind.Finished:
                {
                    var r = RaceLeague.Finish(Session.Progress, Events8.Day, ev.Time, Session.Now);
                    LastFinals = r;
                    string place = r.Place == 1 ? "1ST" : r.Place == 2 ? "2ND" : r.Place == 3 ? "3RD" : "4TH";
                    EventsUi.Banner($"{RaceLeague.FinalsName.ToUpperInvariant()}: {place}\n{ev.Time:0.00} s{(r.Prize > 0 ? "  ·  +" + Ui.Credits(r.Prize) : "")}{(r.PaintUnlocked ? "  ·  FINALS FLARE PAINT" : "")}",
                                    r.Place == 1 ? Ui.Gold : Ui.Cream, 5f);
                    if (r.Place == 1) { Audio.MenuCue(Cue.Success); Haptics.Success(); }
                    if (r.Champion) AddEventNews("finals." + finalsSeason, $"New {RaceLeague.FinalsName} champion",
                        "A newcomer beat Wren Calloway, Dash Okoro and Mina Torrez over the canyon and along the Harborline. Rook Ashby says the board has a new name on top.");
                    Say8($"Finals: P{r.Place} in {ev.Time:0.00} s");
                    EndFinals(null);
                    Session.Save();
                    return;
                }
                case CourseEventKind.Abandoned:
                    EndFinals("Finals abandoned: stay in the car and keep to the route.");
                    return;
            }
            if (!Finals.Running) return;
            // Place: rivals further along the line than you at this moment.
            double t = Finals.Elapsed;
            playerAlong = AlongIndex(pos, ref playerAlongHint);
            int placeNow = 1;
            for (int k = 0; k < 3; k++)
            {
                var pose = RaceLeague.RivalGhost(k).Pose(t);
                int along = pose == null ? lineS.Length - 1 : AlongIndex(pose.Value.position, ref rivalHint[k]);
                if (along > playerAlong) placeNow++;
            }
            int next = Math.Min(Finals.Next, RaceLeague.Gates.Count - 1);
            EventsUi.FinalsLine(FinalsHud(t, placeNow, RaceLeague.Gates[next].Name));
        }

        static readonly string[] Counts = { "GO!", "1", "2", "3", "3" };
        static string CountText(int n) => Counts[Mathf.Clamp(n, 0, 4)];

        string finalsHudCache;
        int finalsHudKey = -1;

        string FinalsHud(double t, int place, string next)
        {
            int key = (int)(t * 10) * 10 + place;
            if (key == finalsHudKey) return finalsHudCache;
            finalsHudKey = key;
            finalsHudCache = $"FINALS  {t:0.0} s  ·  P{place}  ·  next: {next}";
            return finalsHudCache;
        }

        void EndFinals(string why)
        {
            if (Finals == null && finalsCountdown <= 0f) { HideFinalsGhosts(); return; }
            Finals = null;
            finalsCountdown = 0f;
            finalsCar = -1;
            HideFinalsGhosts();
            EventsUi?.FinalsLine(null);
            if (why != null) { Hud.Toast(why, Ui.Sunset); Say8(why); }
        }

        void HideFinalsGhosts()
        {
            foreach (var g in finalsGhosts) g?.SetVisible(false);
        }

        // MARK: Neon tags and the photo hunt (phase 23)

        void TagTick()
        {
            var s = Events8;
            int i = NeonTags.Near(s, City.PlayerPosition);
            if (i < 0) return;
            CollectTag(i);
        }

        /// <summary>Collects tag `i` (its toast, the reward, the map). Returns the reward paid or -1.</summary>
        public int CollectTag(int i)
        {
            int paid = NeonTags.Collect(Session.Progress, i, Session.Now);
            if (paid < 0) return paid;
            TagsCollectedNow++;
            var s = Events8;
            var t = NeonTags.All[i];
            Hud.Toast($"NEON TAG {s.Tags.Count}/{NeonTags.Count}: {t.Name}{(paid > 0 ? "  ·  +" + Ui.Credits(paid) : "")}", CollectiblesView.Palette[t.Palette]);
            if (paid > 0)
            {
                EventsUi.Banner(s.TagRewards >= 3 ? "EVERY NEON TAG FOUND" : s.TagRewards == 2 ? $"{s.Tags.Count} NEON TAGS · THE REST ARE ON YOUR MAP" : $"{s.Tags.Count} NEON TAGS · COLLECT SHOWS WHERE MORE ARE", Ui.Magenta);
                Audio.MenuCue(Cue.Cash);
            }
            else Audio.MenuCue(Cue.Pickup);
            Haptics.Selection();
            RefreshTagMap();
            Say8("Neon tag: " + t.Name);
            Session.Save();
            return paid;
        }

        /// <summary>The map's neon tags for this save: the ones found, and every remaining one once 20 are found.</summary>
        void RefreshTagMap()
        {
            MapPlaces.Extra.RemoveAll(m => m.Name != null && m.Name.StartsWith("Neon tag: ", StringComparison.Ordinal));
            if (Session?.Progress == null) return;
            var s = Events8;
            for (int i = 0; i < NeonTags.Count; i++)
                if (NeonTags.OnMap(s, i))
                    MapPlaces.Register(PlaceKind.Paint, "Neon tag: " + NeonTags.All[i].Name, NeonTags.All[i].At, NeonTags.Found(s, i) ? "Found." : "Not found yet.");
        }

        /// <summary>The photo hunt: does the camera now frame a landmark? Called when a photo is taken. Returns a line, or
        /// null when the photo doesn't count.</summary>
        public string SnapHunt()
        {
            if (Camera?.Cam == null || Session?.Progress == null) return null;
            var ct = Camera.Cam.transform;
            var f = ct.forward;
            int i = PhotoHunt.Verify(ct.position.x, ct.position.y, ct.position.z, f.x, f.y, f.z, Camera.Cam.fieldOfView);
            if (i < 0) return null;
            int paid = PhotoHunt.Snap(Session.Progress, i, Session.Now);
            var s = Events8;
            string line = paid < 0 ? $"Photo hunt: {PhotoHunt.All[i].Name} (already in the album)"
                                   : $"PHOTO HUNT {s.Photos.Count}/{PhotoHunt.Count}: {PhotoHunt.All[i].Name}  +{Ui.Credits(paid)}";
            Hud.Toast(line, Ui.Teal);
            if (paid > 0) { Audio.MenuCue(Cue.Cash); Session.Save(); }
            Say8(line);
            return line;
        }

        // MARK: Jobs finishing (festival jobs, league points)

        void EventsJobFinished(JobReport r)
        {
            if (r == null || !r.Success) return;
            var s = Events8;
            if (Festival.IsFestivalJob(r.Def)) { s.FestivalJobs++; Say8("Festival job done"); }
            if (r.Race is RaceSeries.Result race && r.RaceIndex >= 0)
            {
                int pts = RaceLeague.Record(s, s.Day, r.RaceIndex, r.Elapsed, race.RivalTime);
                bool q = RaceLeague.Qualified(s, s.Day);
                toastQueue.Enqueue($"LEAGUE: +{pts} points  ·  {s.SeasonPoints}/{RaceLeague.QualifyPoints} to qualify{(q ? "  ·  YOU'RE IN THE FINALS (Thursday)" : "")}");
                Say8($"League points: {s.SeasonPoints}");
            }
        }

        /// <summary>Festival jobs for the phone (they start where you stand).</summary>
        public List<MissionDef> FestivalJobs() => Festival.Jobs(City.District, City.PlayerPosition, City.Player.Heading);

        // MARK: The night market (phase 19)

        public string BuyAtMarket(string id)
        {
            var p = Session.Progress;
            var r = NightMarket.Buy(p, id, Events8.Day, hour, Session.Now, City);
            if (r != null) { Audio.MenuCue(Cue.UiBack); return r.Value.Message(); }
            var item = NightMarket.Find(id).Value;
            if (item.Stall == StallKind.Parts) RefreshOwnedCars();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            Session.Save();
            string line = item.Stall == StallKind.Food ? $"{item.Name}: delicious." : item.Stall == StallKind.Crafts ? $"{item.Name}: yours to keep."
                        : item.Id == NightMarket.RimDealId ? "Used rims fitted to your car." : $"{item.Name.Replace("Rare paint: ", "")} unlocked in every body shop.";
            Say8("Market: " + line);
            return line;
        }

        // MARK: The prompt

        enum EventsPrompt { None, Stall, FestivalJobs, Finals }
        EventsPrompt promptKind;
        int promptStall = -1;
        const string FestivalPromptLabel = "TIDELIGHT FESTIVAL · JOBS AND WHAT'S ON", FinalsPromptLabel = "LEAGUE FINALS · RACE NOW";
        static readonly string[] StallPromptLabels = MakeStallLabels();

        static string[] MakeStallLabels()
        {
            var a = new string[NightMarket.Stalls.Length];
            for (int i = 0; i < a.Length; i++) a[i] = "NIGHT MARKET · " + NightMarket.StallName(NightMarket.Stalls[i].kind).ToUpperInvariant();
            return a;
        }

        void UpdateEventsPrompt()
        {
            promptKind = EventsPrompt.None;
            string label = null;
            if (!Frozen && City.IsOnFoot && MarketOn8 && !EventsUi.IsOpen)
            {
                promptStall = NightMarket.StallNear(City.Foot.Position);
                if (promptStall >= 0) { promptKind = EventsPrompt.Stall; label = StallPromptLabels[promptStall]; }
            }
            if (promptKind == EventsPrompt.None && !Frozen && FestivalOn8 && City.IsOnFoot && (City.Foot.Position - Festival.Centre).Length < 14 * Units.PointsPerMetre)
            { promptKind = EventsPrompt.FestivalJobs; label = FestivalPromptLabel; }
            if (promptKind == EventsPrompt.None && !Frozen && Finals == null && City.CurrentVehicle != null && (City.PlayerPosition - RaceLeague.Start.Position).Length < 25 * Units.PointsPerMetre
                && RaceLeague.CanRace(Session.Progress, Events8.Day) == null)
            { promptKind = EventsPrompt.Finals; label = FinalsPromptLabel; }
            EventsUi.ShowPrompt(label);
        }

        public void UseEventsPrompt()
        {
            switch (promptKind)
            {
                case EventsPrompt.Stall: EventsUi.OpenStall(promptStall); break;
                case EventsPrompt.FestivalJobs: OpenPhone(); Phone.Open(PhoneUI.App.Calendar); break;
                case EventsPrompt.Finals: { var why = StartFinals(); if (why != null) Hud.Toast(why, Ui.Sunset); break; }
            }
        }

        // MARK: Event crowds (festival, market, the heatwave's beach)

        void ReleaseEventCrowd()
        {
            foreach (var h in eventCrowd) { h.SetIdle(IdleActivity.None); humanPool.Release(h); }
            eventCrowd.Clear();
            crowdSpots.Clear();
            crowdGroup = -1;
        }

        void UpdateEventCrowd()
        {
            var at = City.PlayerPosition;
            double m = Units.PointsPerMetre;
            int want = -1;
            if (MarketOn8 && (at - NightMarket.Centre).Length < 200 * m) want = 0;
            else if (FestivalOn8 && (at - Festival.Centre).Length < 260 * m) want = 1;
            else if (WeatherKind8 == WeatherEvent.Heatwave && WeatherStrength8 > 0.3f && EventPlaces.In(at, 92, 119, 24, 60)) want = 2;
            if (want == crowdGroup) return;
            ReleaseEventCrowd();
            crowdGroup = want;
            if (want < 0) return;
            IdleActivity[] idles = { IdleActivity.Talking, IdleActivity.Phone, IdleActivity.LookAround, IdleActivity.ArmsFolded, IdleActivity.HandsInPockets };
            if (want == 0)
            {
                // A vendor behind each stall, shoppers at the counters.
                for (int i = 0; i < NightMarket.Stalls.Length; i++)
                {
                    var st = NightMarket.Stalls[i];
                    var f = new Vec2(Math.Cos(st.heading), Math.Sin(st.heading));
                    crowdSpots.Add((EventsGround.At(NightMarket.StallAt(i) - f * (0.2 * m)), Units.Yaw(st.heading), HumanMotion.Stand, IdleActivity.Talking));
                    if (i % 2 == 0 || i == 3)
                        crowdSpots.Add((EventsGround.At(NightMarket.CounterAt(i) + new Vec2(f.Y, -f.X) * (0.6 * m)), Units.Yaw(st.heading + Math.PI), HumanMotion.Stand, idles[i % idles.Length]));
                }
            }
            else if (want == 1)
            {
                foreach (var (spot, heading) in Festival.CrowdSpots())
                    crowdSpots.Add((EventsGround.At(spot), Units.Yaw(heading), HumanMotion.Stand, idles[crowdSpots.Count % idles.Length]));
            }
            else
            {
                var spots = CityWeather.BeachSpots(City.District, 10, 77);
                for (int i = 0; i < spots.Count; i++)
                    crowdSpots.Add((EventsGround.At(spots[i]), (i * 67) % 360, i % 3 == 0 ? HumanMotion.Stand : HumanMotion.Sit, idles[i % idles.Length]));
            }
            while (crowdSpots.Count > 14) crowdSpots.RemoveAt(crowdSpots.Count - 1);
            for (int i = 0; i < crowdSpots.Count; i++)
            {
                var h = humanPool.Get(HumanLook.Random((ulong)(8800 + want * 101 + i * 37)));
                h.SetIdle(crowdSpots[i].idle);
                eventCrowd.Add(h);
            }
        }

        // MARK: After the street is drawn

        partial void LateEvents(float dt, float realDt)
        {
            if (State != Mode.Playing || City == null) { HeliView?.Hide(); return; }
            var cam = Camera.Cam;
            Dressing8.Tick(dt, cam, sky.Night, FireworksOn8);
            Collectibles8.Tick(sky.Night);
            WeatherFx8.Tick(dt, cam, Weather.Wetness, Weather.Raining, WeatherKind8 == WeatherEvent.Thunderstorm ? WeatherStrength8 : 0f,
                            WeatherKind8 == WeatherEvent.Heatwave ? WeatherStrength8 : 0f, reducedMotion);
            HeliView.Pose(Heli, cam, dt, true);
            for (int i = 0; i < eventCrowd.Count; i++) eventCrowd[i].Pose(crowdSpots[i].at, crowdSpots[i].yaw, 0, crowdSpots[i].motion, realDt);
            // The rivals' ghosts at the race clock.
            if (Finals != null)
            {
                double t = Finals.Running ? Finals.Elapsed : 0;
                for (int k = 0; k < 3; k++)
                {
                    var v = finalsGhosts[k];
                    var pose = RaceLeague.RivalGhost(k).Pose(t);
                    if (v == null || pose == null) continue;
                    // On the start line side by side during the countdown.
                    var (position, heading) = pose.Value;
                    if (!Finals.Running) position += new Vec2(-Math.Sin(heading), Math.Cos(heading)) * ((k - 1) * 3.2 * Units.PointsPerMetre) - new Vec2(Math.Cos(heading), Math.Sin(heading)) * (4 * Units.PointsPerMetre);
                    v.Pose(Units.ToWorld(position), Units.Yaw(heading), 12f, 0f, false, sky.Night > 0.4f, dt);
                }
            }
            // A car on a ramp or in the air: lift and pitch its view.
            var car = City.CurrentVehicle;
            int ci = City.CurrentVehicleIndex ?? -1;
            if (car != null && ViewOf(ci) is VehicleView view)
            {
                float lift = 0f, pitch = 0f;
                if (Stunt.Active) { lift = (float)Stunt.Height; pitch = (float)Stunt.Pitch; }
                else
                {
                    // Up the slope of a ramp before the lip.
                    var pos = car.State.Position;
                    for (int i = 0; i < StuntJumps.All.Length; i++)
                    {
                        var r = StuntJumps.All[i];
                        var rel = pos - r.Lip;
                        if (rel.Dot(rel) > 100 * Units.PointsPerMetre * Units.PointsPerMetre) continue;
                        double along = rel.Dot(r.Forward) / Units.PointsPerMetre, across = Math.Abs(rel.Dot(new Vec2(-r.Forward.Y, r.Forward.X))) / Units.PointsPerMetre;
                        if (along > -StuntJumps.RampLength && along <= 0 && across < StuntJumps.RampWidth * 0.5 + 0.3)
                        {
                            lift = (float)((along + StuntJumps.RampLength) * Math.Tan(r.Angle * Math.PI / 180));
                            pitch = (float)(car.State.Velocity.Dot(r.Forward) > 0 ? r.Angle : -r.Angle);
                        }
                    }
                }
                if (lift > 0.001f)
                {
                    var t = view.Root.transform;
                    t.SetPositionAndRotation(t.position + Vector3.up * lift, t.rotation * Quaternion.Euler(-pitch, 0, 0));
                }
            }
        }
    }
}
