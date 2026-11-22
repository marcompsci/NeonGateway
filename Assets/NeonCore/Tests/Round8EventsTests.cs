using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 8 phases 17-24: the calendar, weather events, the Tidelight Festival, the night market, the race
    /// league, the police helicopter, stunt jumps, neon tags, the landmark photo hunt and the "round8" save block.</summary>
    public sealed class Round8EventsTests
    {
        static District D => District.PortAurora;
        const double M = 12.8;

        static PlayerProgress Player(int credits = 50_000)
        {
            var p = new PlayerProgress { Credits = credits, Profile = new PlayerProfile() };
            Wardrobe.Seed(p);
            return p;
        }

        static int FirstDay(Func<int, bool> when, int from = 1)
        {
            for (int d = from; d < from + 2000; d++) if (when(d)) return d;
            throw new CheckFailed("no such day");
        }

        // MARK: Calendar (phase 24)

        public void TestCalendarSchedule()
        {
            Check.Equal("Friday", EventCalendar.DayName(0));
            Check.Equal("Thursday", EventCalendar.DayName(6));
            // Night market: Friday and Saturday nights, 6 PM to 2 AM.
            Check.True(EventCalendar.MarketOn(0, 18.5f));
            Check.False(EventCalendar.MarketOn(0, 17.9f));
            Check.True(EventCalendar.MarketOn(1, 1.5f), "Friday's market runs past midnight");
            Check.True(EventCalendar.MarketOn(2, 1.5f), "and Saturday's");
            Check.False(EventCalendar.MarketOn(3, 1.5f));
            Check.False(EventCalendar.MarketOn(4, 20f), "not on a Monday");
            Check.Equal(0, EventCalendar.MarketNightNow(1, 0.5f));
            // Tidelight: three days every 28, 10 AM to 2 AM, fireworks 9-11 PM.
            Check.True(EventCalendar.IsFestivalDay(9) && EventCalendar.IsFestivalDay(11) && !EventCalendar.IsFestivalDay(12) && !EventCalendar.IsFestivalDay(8));
            Check.True(EventCalendar.IsFestivalDay(37));
            Check.Equal(9, EventCalendar.NextFestival(0));
            Check.Equal(9, EventCalendar.NextFestival(10));
            Check.Equal(37, EventCalendar.NextFestival(12));
            Check.True(EventCalendar.FestivalOn(9, 10.5f) && !EventCalendar.FestivalOn(9, 9.5f) && EventCalendar.FestivalOn(12, 1f) && !EventCalendar.FestivalOn(12, 3f));
            Check.True(EventCalendar.FireworksOn(10, 21.5f) && !EventCalendar.FireworksOn(10, 23.5f) && !EventCalendar.FireworksOn(8, 21.5f));
            // Finals: Thursdays; a season is a week.
            Check.True(EventCalendar.IsFinalsDay(6) && EventCalendar.IsFinalsDay(13) && !EventCalendar.IsFinalsDay(7));
            Check.Equal(1, EventCalendar.Season(7));
            Check.Equal(13, EventCalendar.FinalsDayOf(1));

            // The list: every kind turns up, in day order, from today.
            var list = new List<CalendarEntry>();
            EventCalendar.Upcoming(5, 10, list);
            Check.True(list.Count > 0);
            for (int i = 1; i < list.Count; i++) Check.LessOrEqual(list[i - 1].Day, list[i].Day, "in day order");
            Check.True(list.All(e => e.Day >= 5 && e.Day < 15));
            Check.True(list.Any(e => e.Kind == CalendarKind.Festival && e.Day == 9));
            Check.True(list.Any(e => e.Kind == CalendarKind.NightMarket && e.Day == 7));
            Check.True(list.Any(e => e.Kind == CalendarKind.LeagueFinals && e.Day == 6));
            Check.Equal("Today", EventCalendar.When(5, 5));
            Check.Equal("Tomorrow", EventCalendar.When(6, 5));
            Check.Equal("6 PM", EventCalendar.HourText(18f));
        }

        public void TestClockAndReminders()
        {
            var s = new EventsState();
            Check.False(EventCalendar.AdvanceClock(s, 17.6f));
            Check.False(EventCalendar.AdvanceClock(s, 23.9f));
            Check.True(EventCalendar.AdvanceClock(s, 0.05f), "midnight");
            Check.Equal(1, s.Day);
            Check.False(EventCalendar.AdvanceClock(s, 6f));
            // Reminders: once a day from 7 AM.
            var lines = new List<string>();
            Check.Equal(0, EventCalendar.Reminders(s, 6.5f, lines, false));
            Check.Greater(EventCalendar.Reminders(s, 7.5f, lines, false), 0, "Saturday: the market");
            Check.True(lines.Any(l => l.Contains(NightMarket.Name)));
            Check.Equal(0, EventCalendar.Reminders(s, 9f, lines, false), "once a day");
            s.Reminders = false;
            s.Day = 2;
            Check.Equal(0, EventCalendar.Reminders(s, 9f, lines, false), "switched off");
        }

        // MARK: Weather events (phase 17)

        public void TestWeatherForecastAndWindows()
        {
            Check.Equal(WeatherEvent.Clear, EventCalendar.Forecast(0));
            var counts = new int[4];
            for (int d = 1; d <= 560; d++)
            {
                var w = EventCalendar.Forecast(d);
                Check.Equal(w, EventCalendar.Forecast(d), "the same for everyone");
                counts[(int)w]++;
                if (EventCalendar.IsFestivalDay(d)) Check.True(w != WeatherEvent.Thunderstorm, "no storm on the festival");
            }
            Check.InRange(counts[1], 50, 130, "fog nights");
            Check.InRange(counts[2], 30, 100, "heatwaves");
            Check.InRange(counts[3], 30, 100, "storms");
            Check.Greater(counts[0], 280);

            int fog = FirstDay(d => EventCalendar.Forecast(d) == WeatherEvent.MarineFog && EventCalendar.Forecast(d + 1) == WeatherEvent.Clear);
            Check.Equal(WeatherEvent.MarineFog, EventCalendar.WeatherNow(fog, 23f).kind);
            Check.Near(1, EventCalendar.WeatherNow(fog, 23f).strength, 1e-6);
            Check.Equal(WeatherEvent.MarineFog, EventCalendar.WeatherNow(fog + 1, 3f).kind, "burns off in the morning");
            Check.Equal(WeatherEvent.Clear, EventCalendar.WeatherNow(fog + 1, 12f).kind);
            Check.Equal(WeatherEvent.Clear, EventCalendar.WeatherNow(fog, 15f).kind);
            int heat = FirstDay(d => EventCalendar.Forecast(d) == WeatherEvent.Heatwave && EventCalendar.Forecast(d - 1) != WeatherEvent.MarineFog);
            Check.Equal(WeatherEvent.Heatwave, EventCalendar.WeatherNow(heat, 14f).kind);
            Check.Equal(WeatherEvent.Clear, EventCalendar.WeatherNow(heat, 20f).kind);
            Check.InRange(EventCalendar.WeatherNow(heat, 11.75f).strength, 0.3, 0.7, "eases in");
            int storm = FirstDay(d => EventCalendar.Forecast(d) == WeatherEvent.Thunderstorm && EventCalendar.Forecast(d - 1) != WeatherEvent.MarineFog);
            Check.Equal(WeatherEvent.Thunderstorm, EventCalendar.WeatherNow(storm, 18f).kind);
            Check.True(CityWeather.Raining(WeatherEvent.Thunderstorm, 1));
            Check.Near(CityWeather.StormTraffic, CityWeather.TrafficScale(WeatherEvent.Thunderstorm, 1), 1e-9);
            Check.Near(1, CityWeather.TrafficScale(WeatherEvent.Heatwave, 1), 1e-9);

            // The city log of weather: once per day and kind, the newest few.
            var s = new EventsState();
            Check.True(EventCalendar.LogWeather(s, fog, WeatherEvent.MarineFog));
            Check.False(EventCalendar.LogWeather(s, fog, WeatherEvent.MarineFog));
            Check.False(EventCalendar.LogWeather(s, fog, WeatherEvent.Clear));
            for (int d = 0; d < 30; d++) EventCalendar.LogWeather(s, 100 + d, WeatherEvent.Thunderstorm);
            Check.Equal(EventsState.LogKeep, s.WeatherLog.Count);
            Check.Equal(30, s.WeatherSeen[(int)WeatherEvent.Thunderstorm]);
        }

        public void TestFogShadeAndTraffic()
        {
            var wharf = EventPlaces.T(85, 52);
            var heights = EventPlaces.T(20, 10);
            Check.Equal("Brightwater Wharf", D.NeighborhoodName(wharf));
            Check.Near(1, CityWeather.FogAt(D, wharf, 1), 1e-9);
            Check.Near(CityWeather.HillFog, CityWeather.FogAt(D, heights, 1), 1e-9);
            // Shade: the plaza next door, reachable in a straight line.
            var nearPlaza = EventPlaces.T(44.5, 31);
            var shade = CityWeather.Shade(D, nearPlaza, 40 * M);
            Check.NotNull(shade);
            Check.Equal(TileKind.Plaza, D.Tile(shade.Value));
            Check.True(CityWeather.ClearLine(D, nearPlaza, shade.Value));
            Check.False(CityWeather.ClearLine(D, EventPlaces.T(43.5, 30.5), EventPlaces.T(38.5, 30.5)), "a building in the way");
            // People walk to it in a heatwave.
            var city = new City(D, new SpawnPoint(EventPlaces.T(44.5, 31), 0), null, seed: 3, traffic: 6);
            var rng = new SplitMix64(9);
            int turned = 0;
            for (int k = 0; k < 20; k++) turned += CityWeather.SeekShade(city.Crowd, D, city.PlayerPosition, 2000 * M, 4, ref rng);
            Check.Greater(turned, 0, "somebody heads for the shade");
            Check.True(city.Crowd.People.Any(pp => D.Tile(pp.Target) == TileKind.Plaza || D.Tile(pp.Target) == TileKind.Forest));
            // A storm slows everyday traffic.
            Check.Greater(city.Traffic.Count, 0);
            Check.Equal(city.Traffic.Count, CityWeather.PaceTraffic(city, 0.78));
            Check.Equal(0, CityWeather.PaceTraffic(city, 0.78), "already set");
            Check.True(city.Traffic.All(t => t.Driver.SpeedCap < TrafficRules.CruiseSpeed));
            CityWeather.PaceTraffic(city, 1);
            Check.True(city.Traffic.All(t => t.Driver.SpeedCap == TrafficRules.CruiseSpeed));
            // Beachgoers on the sand.
            var beach = CityWeather.BeachSpots(D, 12, 4);
            Check.Equal(12, beach.Count);
            Check.True(beach.All(b => D.Tile(b) == TileKind.Sand));
        }

        // MARK: Tidelight Festival (phase 18)

        public void TestFestivalPlacesAndTrade()
        {
            // Poles on sidewalks, the strings across the boulevard's road, stalls on the north sidewalk.
            foreach (var c in Festival.StringColumns)
            {
                Check.Equal(TileKind.Sidewalk, D.Tile(EventPlaces.T(c + 0.5, Festival.NorthPoleRow)), $"north pole at {c}");
                Check.Equal(TileKind.Sidewalk, D.Tile(EventPlaces.T(c + 0.5, Festival.SouthPoleRow)), $"south pole at {c}");
                Check.Equal(TileKind.Road, D.Tile(EventPlaces.T(c + 0.5, 37)));
            }
            foreach (var c in Festival.StallColumns) Check.Equal(TileKind.Sidewalk, D.Tile(EventPlaces.T(c, Festival.StallRow)), $"stall at {c}");
            Check.Equal("Brisa Boulevard", D.NeighborhoodName(Festival.Centre));
            foreach (var l in Festival.PierLanterns()) Check.True(D.Tile(l) == TileKind.Dock || D.Tile(l) == TileKind.Sidewalk || D.Tile(l) == TileKind.Plaza, $"lantern on {D.Tile(l)}");
            Check.True(BayWater.IsWater(D, Festival.FireworksAt), "fireworks over the water");
            Check.Greater(Festival.CrowdSpots().Count, 8);

            // Visits count once per festival.
            var p = Player();
            var s = Round8State.Of(p);
            Check.False(Festival.Visit(s, 5, 12f, Festival.Centre), "no festival on day 5");
            Check.True(Festival.Visit(s, 9, 12f, Festival.Centre));
            Check.False(Festival.Visit(s, 10, 12f, Festival.Centre), "same festival");
            Check.False(Festival.Visit(s, 37, 12f, EventPlaces.T(20, 10)), "not at the grounds");
            Check.True(Festival.Visit(s, 37, 12f, Festival.Centre));
            Check.Equal(2, s.FestivalsVisited);
            Check.True(Festival.SawFireworks(s, 9, 21.5f, Festival.Centre));
            Check.False(Festival.SawFireworks(s, 9, 22f, Festival.Centre));
            Check.Equal(1, s.FireworksSeen);

            // Festival week for the businesses while it runs, then the week's own market.
            p.Properties.Add(new OwnedProperty { Kind = PropertyID.TacoTruck, Level = 1, LastCollected = 0 });
            BusinessWeek.Advance(p, 0);
            Check.Equal(MarketKind.Steady, p.Life.Market);
            var taco = Properties.Owned(PropertyID.TacoTruck, p);
            int quiet = Properties.TillFor(p, taco, 1200).Revenue;
            Check.True(Festival.ApplyMarket(p, s, true, 0));
            Check.Equal(MarketKind.FestivalWeek, p.Life.Market);
            Check.True(s.MarketForced);
            int busy = Properties.TillFor(p, taco, 1200).Revenue;
            Check.Greater(busy, quiet, "the festival fills the till");
            Check.False(Festival.ApplyMarket(p, s, true, 0), "already on");
            Check.True(Festival.ApplyMarket(p, s, false, 0));
            Check.Equal(MarketKind.Steady, p.Life.Market);
            Check.False(s.MarketForced);
            Check.False(Festival.ApplyMarket(p, s, false, 0));

            // Festival jobs: two, paid half again, recognised by title.
            var jobs = Festival.Jobs(D, EventPlaces.T(84, 36.5), 0);
            Check.Equal(2, jobs.Count);
            Check.True(jobs.All(Festival.IsFestivalJob));
            Check.True(jobs.All(j => j.StartsHere && j.BaseReward >= 150));
            Check.False(Festival.IsFestivalJob(RaceSeries.Def(0)));
        }

        // MARK: Night market (phase 19)

        public void TestNightMarket()
        {
            foreach (var st in NightMarket.Stalls) Check.Equal(TileKind.Plaza, D.Tile(EventPlaces.T(st.col, st.row)));
            for (int i = 0; i < NightMarket.Stalls.Length; i++)
            {
                Check.True(NightMarket.InMarket(NightMarket.CounterAt(i)));
                Check.Equal(i, NightMarket.StallNear(NightMarket.CounterAt(i)));
            }
            Check.Equal(-1, NightMarket.StallNear(EventPlaces.T(20, 10)));
            Check.Equal(3, NightMarket.Stalls.Select(x => x.kind).Distinct().Count());

            var p = Player(5_000);
            p.Garage.Add(new OwnedVehicle(VehicleID.Vesper));
            var s = Round8State.Of(p);
            Check.Equal(NightMarket.Refusal.Closed, NightMarket.Buy(p, "garlicNoodles", 0, 12f, 0));
            Check.Equal(NightMarket.Refusal.Closed, NightMarket.Buy(p, "garlicNoodles", 3, 20f, 0));
            Check.Equal(NightMarket.Refusal.Unknown, NightMarket.Buy(p, "nope", 0, 20f, 0));
            // Food: eaten now, a sprint boost.
            int before = p.Credits;
            Check.Null(NightMarket.Buy(p, "garlicNoodles", 0, 20f, 100));
            Check.Equal(before - 14, p.Credits);
            Check.Equal(1, s.Snacks);
            Check.Greater(Food.Boost(p.Life, 120), 1.0);
            Check.True(p.Books.Entries.Last().Category == LedgerCategory.Lifestyle);
            // Crafts: once each.
            Check.Null(NightMarket.Buy(p, "driftGull", 0, 23f, 100));
            Check.Equal(NightMarket.Refusal.AlreadyOwned, NightMarket.Buy(p, "driftGull", 1, 20f, 100));
            Check.True(s.Souvenirs.Contains("driftGull"));
            // Rare paint: locked in the body shop until bought here.
            int copper = EventPaints.ColourOf(EventPaints.Copper);
            Check.Equal("Market Copper", PaintShop.Colours[copper].Name);
            Check.False(PaintShop.Unlocked(copper, p));
            Check.Equal(PaintShop.Refusal.Locked, PaintShop.Respray(p, 0, copper, PaintFinish.Gloss));
            Check.Null(NightMarket.Buy(p, "paintCopper", 0, 21f, 100));
            Check.True(PaintShop.Unlocked(copper, p));
            Check.Null(PaintShop.Respray(p, 0, copper, PaintFinish.Gloss));
            Check.Equal(NightMarket.Refusal.AlreadyOwned, NightMarket.Buy(p, "paintCopper", 1, 21f, 100));
            Check.True(PaintShop.LockedHint(EventPaints.ColourOf(EventPaints.Finals)).Contains("finals"));
            Check.True(PaintShop.LockedHint(PaintShop.BaseColourCount).Contains("meet"));
            // The rim deal: one a week, fitted to the selected car, under half price.
            int week = EventCalendar.Week(0);
            var deal = NightMarket.RimDeal(week);
            Check.True(deal.Style != RimStyle.Stock);
            Check.Less(NightMarket.RimDealPrice(week), deal.Style.Price() + RimColors.Price);
            Check.Null(NightMarket.Buy(p, NightMarket.RimDealId, 1, 22f, 100));
            Check.Equal(deal, p.Garage[0].Rims.Value);
            Check.Equal(NightMarket.Refusal.SoldOut, NightMarket.Buy(p, NightMarket.RimDealId, 2, 1f, 100), "Saturday's small hours: same week");
            Check.Equal(NightMarket.Refusal.Closed, NightMarket.Buy(p, NightMarket.RimDealId, 2, 20f, 100));
            Check.True(NightMarket.Buy(p, NightMarket.RimDealId, 7, 20f, 100) == null, "next week, a new set");
            var noCar = Player(5_000);
            noCar.Garage.Clear();
            Check.Equal(NightMarket.Refusal.NoCar, NightMarket.Buy(noCar, NightMarket.RimDealId, 0, 20f, 0));
            var broke = Player(5);
            Check.Equal(NightMarket.Refusal.NotEnoughCredits, NightMarket.Buy(broke, "charredCorn", 0, 20f, 0));
            Check.True(NightMarket.Visit(s, 0, 20f, NightMarket.Centre));
            Check.False(NightMarket.Visit(s, 1, 1f, NightMarket.Centre), "the same night");
            Check.True(NightMarket.Visit(s, 1, 20f, NightMarket.Centre));
        }

        // MARK: Race league (phase 20)

        public void TestRaceLeagueSeasonAndFinals()
        {
            Check.Equal(10, RaceLeague.Score(50, 60));
            Check.Equal(7, RaceLeague.Score(62, 60));
            Check.Equal(4, RaceLeague.Score(66, 60));
            Check.Equal(2, RaceLeague.Score(90, 60));
            var p = Player(0);
            var s = Round8State.Of(p);
            Check.Equal(RaceLeague.Refusal.SeriesLocked, RaceLeague.CanRace(p, 6));
            p.Log.Unlock(RaceSeries.Unlock);
            Check.Equal(RaceLeague.Refusal.NotFinalsDay, RaceLeague.CanRace(p, 5));
            Check.Equal(RaceLeague.Refusal.NotQualified, RaceLeague.CanRace(p, 6));
            RaceLeague.Record(s, 2, 0, 50, 60);
            RaceLeague.Record(s, 3, 1, 90, 60);
            RaceLeague.Record(s, 3, 1, 80, 60);   // the best per race counts, not the sum
            Check.Equal(12, s.SeasonPoints);
            Check.Equal(RaceLeague.Refusal.NotQualified, RaceLeague.CanRace(p, 6));
            RaceLeague.Record(s, 4, 2, 68, 60);
            Check.Equal(16, s.SeasonPoints);
            Check.Null(RaceLeague.CanRace(p, 6));
            // A new season starts from nothing.
            Check.Equal(RaceLeague.Refusal.NotQualified, RaceLeague.CanRace(p, 13));
            Check.Equal(0, s.SeasonPoints);

            // The route: on the road all the way (canyon, Tidewater, the expressway), corners rounded.
            var line = RaceLeague.Line;
            Check.Greater(line.Count, 300);
            foreach (var pt in line) Check.False(D.Tile(pt).IsSolid(), $"off the road at {D.Coord(pt)}");
            Check.True(line.Any(pt => D.Tile(pt) == TileKind.Highway), "on the expressway");
            Check.InRange(RaceLeague.Length, 1000, 1500);
            Check.InRange(RaceLeague.ReferenceTime, 35, 90);
            var gates = RaceLeague.Gates;
            Check.Equal(8, gates.Count);
            foreach (var g in gates) Check.True(line.Any(pt => g.Contains(pt)), $"gate {g.Name} is on the line");
            // Rivals, each quicker than the last, all faster than a lazy run.
            double t0 = RaceLeague.RivalTime(0), t1 = RaceLeague.RivalTime(1), t2 = RaceLeague.RivalTime(2);
            Check.Greater(t0, t1);
            Check.Greater(t1, t2);
            Check.Greater(RaceLeague.RivalGhost(2).Frames.Count, 100);
            Check.True(RaceLeague.RivalGhost(0).Pose(t0 * 0.5) != null);

            // Results: 4th pays nothing; a win pays the rest of the champion's prize, the title and the paint.
            var day = 13;
            RaceLeague.Roll(s, day);
            var r4 = RaceLeague.Finish(p, day, t0 + 30, 0);
            Check.Equal(4, r4.Place);
            Check.Equal(0, r4.Prize);
            var r2 = RaceLeague.Finish(p, day, (t1 + t2) / 2, 0);
            Check.Equal(2, r2.Place);
            Check.Equal(RaceLeague.PlacePrize[1], r2.Prize);
            Check.Equal(1, s.Podiums);
            Check.False(PaintShop.Unlocked(EventPaints.ColourOf(EventPaints.Finals), p));
            var r1 = RaceLeague.Finish(p, day, t2 - 1, 0);
            Check.Equal(1, r1.Place);
            Check.True(r1.Champion && r1.FirstTitle && r1.PaintUnlocked);
            Check.Equal(RaceLeague.PlacePrize[0] - RaceLeague.PlacePrize[1], r1.Prize);
            Check.Equal(RaceLeague.PlacePrize[0], p.Credits, "the season's prize is paid once in total");
            Check.True(PaintShop.Unlocked(EventPaints.ColourOf(EventPaints.Finals), p));
            var again = RaceLeague.Finish(p, day, t2 - 2, 0);
            Check.Equal(0, again.Prize);
            Check.Equal(1, s.Championships);
            Check.Equal(1, s.Podiums);
            Check.Near(t2 - 2, s.FinalsBest, 1e-9);
            Check.Equal(4, s.FinalsRuns);
            // The course runs gate to gate.
            var course = RaceLeague.Course();
            Check.Equal(CourseEventKind.Started, course.Step(gates[0].At, true, 0.1).Kind);
            Check.Equal(CourseEventKind.Checkpoint, course.Step(gates[1].At, true, 5).Kind);
        }

        // MARK: Police helicopter (phase 21)

        public void TestHelicopterSearchAndCover()
        {
            var heli = new PoliceHelicopter();
            var at = EventPlaces.T(60, 36.5);   // Harbor Avenue, out in the open
            Check.False(PoliceHelicopter.Covered(D, at));
            Check.Equal(HeliEventKind.None, heli.Step(at, 4, false, 0.1));
            Check.False(heli.Active);
            Check.Equal(HeliEventKind.Arrived, heli.Step(at, 5, false, 0.1));
            bool spotted = false;
            for (int i = 0; i < 300 && !spotted; i++) spotted = heli.Step(at, 5, false, 1 / 30.0) == HeliEventKind.Spotted;
            Check.True(spotted && heli.Sees, "the searchlight finds a player in the open");
            Check.Less((heli.Spot - at).Length, PoliceHelicopter.SpotRadius * 1.6);
            // Into the tunnel: line of sight breaks at once.
            var tunnel = Round7Places.EmberTunnel.Center;
            Check.True(PoliceHelicopter.Covered(D, tunnel));
            Check.Equal(HeliEventKind.LostSight, heli.Step(tunnel, 5, PoliceHelicopter.Covered(D, tunnel), 1 / 30.0));
            for (int i = 0; i < 120; i++) heli.Step(tunnel, 5, true, 1 / 30.0);
            Check.False(heli.Sees);
            Check.Greater(heli.SinceSeen, 3.5);
            // Garages and the hill park trees count as cover too; the open plaza doesn't.
            var garage = D.Zones[ZoneID.GarageBrisa].Rect.Center;
            Check.True(PoliceHelicopter.Covered(D, garage));
            Check.True(PoliceHelicopter.Covered(D, EventPlaces.T(22.5, 5.5)), "Lantern Heights Park's trees");
            Check.False(PoliceHelicopter.Covered(D, NightMarket.Centre));
            // Heat drops: it goes home.
            heli.Step(tunnel, 3, true, 0.1);
            Check.True(heli.Leaving);
            bool left = false;
            for (int i = 0; i < 600 && !left; i++) left = heli.Step(tunnel, 2, true, 1 / 30.0) == HeliEventKind.Left;
            Check.True(left && !heli.Active);
            Check.Equal(1, heli.Arrivals);
        }

        // MARK: Stunt jumps (phase 22)

        public void TestStuntRampsAndScoring()
        {
            Check.Equal(10, StuntJumps.Count);
            Check.Equal(10, StuntJumps.All.Select(r => r.Id).Distinct().Count());
            Check.True(StuntJumps.All.Count(r => Canyon.IsRoadTile(D.Coord(r.Lip).Col, D.Coord(r.Lip).Row)) >= 2, "two on the canyon road");
            foreach (var r in StuntJumps.All)
            {
                // A run-up and a landing on the road, nothing solid in the way.
                for (double m = -25; m <= r.ClearDistance + 12; m += 1)
                {
                    var pt = r.Lip + r.Forward * (m * M);
                    Check.False(D.Tile(pt).IsSolid(), $"{r.Name}: solid {m:0} m from the lip ({D.Tile(pt)} at {D.Coord(pt)})");
                }
                Check.InRange(r.ClearDistance, 12, 40, r.Name);
                // No side street across the ramp or its landing (the street ramps; the canyon's sides are rock).
                if (Canyon.IsRoadTile(D.Coord(r.Lip).Col, D.Coord(r.Lip).Row)) continue;
                var right = new Vec2(Math.Sin(r.Heading), -Math.Cos(r.Heading));
                for (double m = -StuntJumps.RampLength; m <= r.ClearDistance + 4; m += 1)
                {
                    var kerb = r.Lip + r.Forward * (m * M) + right * (D.TileSize * 1.0);
                    var k = D.Tile(kerb);
                    Check.True(k != TileKind.Road, $"{r.Name}: a side street {m:0} m from the lip at {D.Coord(kerb)}");
                }
            }
            var (air, peak, dist) = StuntJumps.Flight(25, 15);
            Check.InRange(air, 1.2, 1.5);
            Check.InRange(peak, 1.8, 2.5);
            Check.InRange(dist, 30, 34);

            // Crossing the lip launches; crossing it sideways or slowly doesn't.
            var ramp = StuntJumps.All[3];
            var f = ramp.Forward;
            var v = f * (24 * M);
            Check.Equal(3, StuntJumps.Detect(ramp.Lip - f * 10, ramp.Lip + f * 6, v));
            Check.Equal(-1, StuntJumps.Detect(ramp.Lip - f * 10, ramp.Lip + f * 6, f * (5 * M)), "too slow");
            Check.Equal(-1, StuntJumps.Detect(ramp.Lip + f * 6, ramp.Lip - f * 10, v * -1), "the wrong way");
            var side = new Vec2(-f.Y, f.X) * (6 * M);
            Check.Equal(-1, StuntJumps.Detect(ramp.Lip - f * 10 + side, ramp.Lip + f * 6 + side, v), "beside it");

            // A clean, fast jump clears and scores; a slow pop doesn't clear; a crash spoils it.
            var run = new StuntRun();
            run.Launch(3, ramp.Lip, 25);
            Check.True(run.Big);
            var pos = ramp.Lip;
            StuntResult? res = null;
            for (int i = 0; i < 200 && res == null; i++)
            {
                pos += f * (25 * M / 60);
                Check.GreaterOrEqual(run.Height, 0);
                res = run.Step(1 / 60.0, pos, 25);
            }
            Check.NotNull(res);
            Check.True(res.Value.Cleared && !res.Value.Crashed);
            Check.Greater(res.Value.Score, 300);
            var p = Player(0);
            Check.Equal(StuntJumps.FirstClearReward, StuntJumps.Record(p, res.Value, 0));
            Check.Equal(0, StuntJumps.Record(p, res.Value, 0), "the first clear pays once");
            Check.Equal(StuntJumps.FirstClearReward, p.Credits);
            Check.Equal(res.Value.Score, Round8State.Of(p).StuntBest[ramp.Id]);

            run.Launch(3, ramp.Lip, 10);
            Check.False(run.Big);
            StuntResult? slow = null;
            pos = ramp.Lip;
            for (int i = 0; i < 200 && slow == null; i++) { pos += f * (10 * M / 60); slow = run.Step(1 / 60.0, pos, 10); }
            Check.False(slow.Value.Cleared);

            run.Launch(3, ramp.Lip, 25);
            StuntResult? crash = null;
            for (int i = 0; i < 200 && crash == null; i++) crash = run.Step(1 / 60.0, ramp.Lip, i < 10 ? 25 : 2);
            Check.True(crash.Value.Crashed && !crash.Value.Cleared);

            // All ten: the bonus.
            for (int i = 0; i < StuntJumps.Count; i++) StuntJumps.Record(p, new StuntResult(i, true, false, 30, 1.3, 25, 2, 500), 0);
            Check.True(Round8State.Of(p).StuntBonusPaid);
            Check.Equal(StuntJumps.FirstClearReward * 10 + StuntJumps.AllClearBonus, p.Credits);
        }

        // MARK: Neon tags and the photo hunt (phase 23)

        public void TestNeonTags()
        {
            Check.Equal(30, NeonTags.Count);
            Check.Equal(30, NeonTags.All.Select(t => t.Id).Distinct().Count());
            Check.Equal(30, NeonTags.All.Select(t => t.Name).Distinct().Count());
            var areas = new HashSet<string>();
            foreach (var t in NeonTags.All)
            {
                Check.False(D.Tile(t.At).IsSolid(), $"{t.Name} stands on open ground");
                var behind = t.At - new Vec2(Math.Cos(t.Facing), Math.Sin(t.Facing)) * (1.0 * M);
                Check.True(D.Tile(behind).IsSolid(), $"{t.Name} has a wall behind it ({D.Tile(behind)})");
                areas.Add(D.NeighborhoodName(t.At));
                Check.InRange(t.Motif, 0, 5);
                Check.InRange(t.Palette, 0, 4);
            }
            Check.GreaterOrEqual(areas.Count, 9, "spread across the city");
            for (int i = 0; i < NeonTags.Count; i++)
                for (int j = i + 1; j < NeonTags.Count; j++)
                    Check.Greater((NeonTags.All[i].At - NeonTags.All[j].At).Length, 40 * M, "not bunched up");

            var p = Player(0);
            var s = Round8State.Of(p);
            Check.Equal(4, NeonTags.Near(s, NeonTags.All[4].At + new Vec2(2 * M, 0)));
            Check.Equal(-1, NeonTags.Near(s, NeonTags.All[4].At + new Vec2(30 * M, 0)));
            Check.Equal(-1, NeonTags.LeftIn(s, D, "Ember Hill"), "not revealed yet");
            Check.False(NeonTags.OnMap(s, 4));
            int paid = 0;
            for (int i = 0; i < 9; i++) paid += NeonTags.Collect(p, i, 0);
            Check.Equal(0, paid);
            Check.Equal(-1, NeonTags.Collect(p, 0, 0), "found already");
            Check.Equal(-1, NeonTags.Near(s, NeonTags.All[4].At), "a found tag isn't offered again");
            Check.Equal(NeonTags.Rewards[0], NeonTags.Collect(p, 9, 0));
            Check.GreaterOrEqual(NeonTags.LeftIn(s, D, "Ironside Terminal"), 1);
            Check.True(NeonTags.OnMap(s, 3) && !NeonTags.OnMap(s, 20));
            for (int i = 10; i < 20; i++) NeonTags.Collect(p, i, 0);
            Check.True(NeonTags.OnMap(s, 25), "after 20, the rest are on the map");
            for (int i = 20; i < 30; i++) NeonTags.Collect(p, i, 0);
            Check.Equal(NeonTags.Rewards.Sum(), p.Credits);
            Check.Equal(3, s.TagRewards);
        }

        public void TestPhotoHunt()
        {
            Check.Equal(10, PhotoHunt.Count);
            var wheel = PhotoHunt.All[PhotoHunt.IndexOf("wheel")];
            double wx = wheel.At.X / M, wz = wheel.At.Y / M;
            // From 40 m west, looking at the wheel's hub: counts.
            double cx = wx - 40, cy = 1.7, cz = wz;
            Check.Equal(PhotoHunt.IndexOf("wheel"), PhotoHunt.Verify(cx, cy, cz, wx - cx, wheel.Height - cy, wz - cz, 55));
            // Looking the other way, or from too far away: doesn't.
            Check.Equal(-1, PhotoHunt.Verify(cx, cy, cz, -(wx - cx), 0, 0, 55));
            Check.Equal(-1, PhotoHunt.Verify(wx - 400, cy, wz, 1, 0, 0, 55));
            // Twenty degrees off is the edge.
            double a = 30 * Math.PI / 180;
            Check.Equal(-1, PhotoHunt.Verify(cx, wheel.Height, cz, Math.Cos(a), 0, Math.Sin(a), 55));
            var p = Player(0);
            Check.Equal(PhotoHunt.PhotoReward, PhotoHunt.Snap(p, PhotoHunt.IndexOf("wheel"), 0));
            Check.Equal(-1, PhotoHunt.Snap(p, PhotoHunt.IndexOf("wheel"), 0));
            int total = PhotoHunt.PhotoReward;
            for (int i = 0; i < PhotoHunt.Count; i++) { int r = PhotoHunt.Snap(p, i, 0); if (r > 0) total += r; }
            Check.Equal(PhotoHunt.PhotoReward * 10 + PhotoHunt.AllBonus, total);
            Check.Equal(total, p.Credits);
            Check.True(Round8State.Of(p).PhotoBonusPaid);
        }

        // MARK: Save (phase 24)

        static PlayerProgress Busy()
        {
            var p = Player(1234);
            var s = Round8State.Of(p);
            s.Day = 41; s.RemindedDay = 41; s.Reminders = false;
            s.Unlock(EventPaints.Copper);
            EventCalendar.LogWeather(s, 40, WeatherEvent.MarineFog);
            EventCalendar.LogWeather(s, 41, WeatherEvent.Thunderstorm);
            s.FestivalsVisited = 2; s.FestivalJobs = 3; s.FireworksSeen = 1; s.LastFestivalVisit = 37; s.LastFireworksDay = 38; s.MarketForced = true;
            s.MarketsVisited = 4; s.MarketBuys = 9; s.Snacks = 5; s.LastMarketVisit = 36; s.Souvenirs.Add("bayMap"); s.RimDealWeek = 5;
            s.Season = 5; s.Points[0] = 10; s.Points[2] = 4; s.FinalsPlace = 2; s.FinalsPaidSeason = 5; s.FinalsRuns = 3; s.Championships = 1; s.Podiums = 2; s.FinalsBest = 61.234;
            s.HeliChases = 3; s.HeliEscapes = 2;
            s.Stunts.Add("crest"); s.StuntBest["crest"] = 777; s.Jumps = 12;
            s.Tags.Add("tag03"); s.Tags.Add("tag17"); s.TagRewards = 0;
            s.Photos.Add("pier");
            return p;
        }

        public void TestRound8SaveRoundTrip()
        {
            var p = Busy();
            var json = SaveCodec.Encode(p);
            Check.True(json.Contains("\"round8\""));
            var back = SaveCodec.Decode(json);
            Check.NotNull(back);
            var a = Round8State.Of(p);
            var b = Round8State.Of(back);
            Check.Equal(EventsCodec.Encode(a).Count, EventsCodec.Encode(b).Count);
            Check.Equal(Persistence(a), Persistence(b), "everything comes back");
            Check.Equal(41, b.Day);
            Check.False(b.Reminders);
            Check.True(back.Round8.Has(EventPaints.Copper));
            Check.True(PaintShop.Unlocked(EventPaints.ColourOf(EventPaints.Copper), back));
            Check.Equal(777, b.StuntBest["crest"]);
            Check.Near(61.234, b.FinalsBest, 1e-9);
            Check.Equal(2, b.WeatherLog.Count);
            // A deep copy.
            var c = p.Clone();
            Round8State.Of(c).Tags.Add("tag20");
            Round8State.Of(c).Points[1] = 7;
            Check.Equal(2, a.Tags.Count);
            Check.Equal(0, a.Points[1]);
        }

        static string Persistence(EventsState s) => Json.Write(EventsCodec.Encode(s));

        public void TestRound8MigrationAndDamagedBlocks()
        {
            // A round-7 save (no "round8"): a fresh block; series wins become this season's league points.
            var p = Player(500);
            p.Log.RaceWins.Add("heights");
            p.Log.RaceWins.Add("harborline");
            var obj = Json.ParseObject(SaveCodec.Encode(p));
            obj.Remove("round8");
            var back = SaveCodec.Decode(Json.Write(obj));
            Check.NotNull(back.Round8);
            var s = Round8State.Of(back);
            Check.Equal(0, s.Season);
            Check.Equal(RaceLeague.WinPoints, s.Points[0]);
            Check.Equal(0, s.Points[1]);
            Check.Equal(RaceLeague.WinPoints, s.Points[2]);
            Check.Equal(0, s.Day);
            Check.True(s.Reminders);
            // An older schema (4) and the Swift-era import both get one too.
            obj["schemaVersion"] = 4.0;
            Check.NotNull(SaveCodec.Decode(Json.Write(obj)).Round8);

            // Damaged values are dropped; unknown ids too; nothing throws.
            var bad = Json.ParseObject(SaveCodec.Encode(Busy()));
            var ev = bad.Obj("round8").Obj("events");
            ev["day"] = "soon";
            ev.Obj("stunts")["done"] = new List<object> { "crest", "notARamp", 5.0 };
            ev.Obj("stunts")["best"] = new Dictionary<string, object> { ["crest"] = -3.0, ["ghost"] = 99.0 };
            ev.Obj("tags")["found"] = new List<object> { "tag03", "tag99", "tag03" };
            ev.Obj("tags")["rewards"] = 3.0;
            ev.Obj("league")["points"] = new List<object> { 99.0, -4.0, "x" };
            ev.Obj("market")["souvenirs"] = new List<object> { "bayMap", "paintCopper" };
            ev["weather"] = "cloudy";
            var d = SaveCodec.Decode(Json.Write(bad));
            Check.NotNull(d);
            var ds = Round8State.Of(d);
            Check.Equal(0, ds.Day);
            Check.Equal(1, ds.Stunts.Count);
            Check.Equal(0, ds.StuntBest.Count);
            Check.Equal(1, ds.Tags.Count);
            Check.Equal(0, ds.TagRewards, "rewards can't outrun the tags found");
            Check.Equal(RaceLeague.MaxRacePoints, ds.Points[0]);
            Check.Equal(0, ds.Points[1]);
            Check.Equal(1, ds.Souvenirs.Count, "a paint isn't a souvenir");
            Check.Equal(0, ds.WeatherLog.Count);
            // A whole block that's the wrong type: a fresh one.
            var worse = Json.ParseObject(SaveCodec.Encode(Busy()));
            worse["round8"] = 12.0;
            var w = SaveCodec.Decode(Json.Write(worse));
            Check.NotNull(w.Round8);
            Check.Equal(0, Round8State.Of(w).Day);
        }

        public void TestRound8Trophies()
        {
            var p = Player(0);
            foreach (var id in new[] { "fogRunner", "stormChaser", "tidelight", "fireworks", "festivalCrew", "marketRegular", "souvenirShelf", "leaguePodium",
                                       "leagueChampion", "outOfTheLight", "airtime", "stuntCity", "tagHunter", "neonComplete", "postcards" })
            {
                var a = Achievements.Find(id);
                Check.NotNull(a, id);
                Check.Equal(0, a.Progress(p), id);
            }
            var s = Round8State.Of(p);
            s.Tags.AddRange(NeonTags.All.Take(10).Select(t => t.Id));
            Check.Equal(10, Achievements.Find("tagHunter").Progress(p));
            Check.True(Achievements.Find("tagHunter").IsDone(p));
            Check.Equal(Achievements.All.Count, Achievements.All.Select(a => a.Id).Distinct().Count());
        }
    }
}
