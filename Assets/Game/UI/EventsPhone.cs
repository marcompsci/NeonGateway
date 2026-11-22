using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 phone pages (phase 24): CALENDAR - today (the city day, the weather), what's on now (the festival and its
    /// jobs, the night market), the race league (points, qualifying, the finals), the next ten days (festival, market,
    /// finals, the forecast), the weather log and the reminders switch; COLLECT - stunt jumps, neon tags (with the hints
    /// the rewards unlock), the landmark photo hunt and the market souvenirs.
    /// </summary>
    public sealed partial class PhoneUI
    {
        static readonly Color CalendarOrange = new Color(1f, 0.62f, 0.25f);
        readonly List<CalendarEntry> calendarScratch = new List<CalendarEntry>(32);

        partial void BuildEvents8(App app)
        {
            if (app == App.Calendar) BuildCalendar();
            else BuildCollect();
        }

        static string Clock(float hour)
        {
            int h = (int)hour % 24, m = (int)((hour - Mathf.Floor(hour)) * 60);
            return $"{(h % 12 == 0 ? 12 : h % 12)}:{m:00} {(h < 12 ? "AM" : "PM")}";
        }

        void BuildCalendar()
        {
            var p = game.Session.Progress;
            var s = Round8State.Of(p);
            int day = s.Day;
            var top = Card(CalendarOrange);
            Ui.Heading(top, $"{EventCalendar.DayName(day)}, day {day + 1}  ·  {Clock(game.Hour)}", CalendarOrange, 32);
            string weather = game.WeatherKind8 == WeatherEvent.Clear ? "Clear skies" : $"{EventCalendar.WeatherTitle(game.WeatherKind8)} ({Mathf.RoundToInt(game.WeatherStrength8 * 100)}%)";
            Ui.Fact(top, "Weather now", weather, Ui.Cream, 22);
            Ui.Fact(top, "Today's forecast", EventCalendar.WeatherTitle(EventCalendar.Forecast(day)), Ui.Cream, 22);
            Ui.Switch(top, "Morning reminders", s.Reminders, on => { s.Reminders = on; game.Session.Save(); });

            // On now.
            if (game.FestivalOn8)
            {
                var c = Card(Ui.Magenta);
                Ui.Heading(c, $"{Festival.Name}: on now", Ui.Magenta, 28);
                Ui.Body(c, $"Lanterns over Brisa Boulevard and Sundial Pier, food stalls and fireworks over the bay at {EventCalendar.HourText(EventCalendar.FireworksFrom)}. Takings are festival-week busy. Festival jobs pay half again:", 20);
                if (game.Missions.Active) Ui.Body(c, "Finish the job you're on to take one.", 20, Ui.Dim);
                else
                    foreach (var job in game.FestivalJobs())
                    {
                        var def = job;
                        Ui.Button(c, $"{def.Title.Replace(Festival.JobPrefix, "").ToUpperInvariant()}  ·  {Ui.Credits(def.BaseReward)}", Ui.Magenta, () => game.StartJob(def), 22, 58);
                    }
                Ui.Button(c, "GPS TO THE BOULEVARD", Ui.Dim, () => { game.SetWaypoint(Festival.Centre); Say("Waypoint set: Brisa Boulevard."); }, 22, 54);
            }
            if (game.MarketOn8)
            {
                var c = Card(Ui.Sunset);
                Ui.Heading(c, $"{NightMarket.Name}: open now", Ui.Sunset, 28);
                Ui.Body(c, "Food, crafts and the Second Gear Swap in Aurora Plaza until 2 AM. This week's rim deal: " +
                           $"{NightMarket.RimDeal(EventCalendar.Week(EventCalendar.MarketNightNow(day, game.Hour))).Style.Name().ToLowerInvariant()} rims for {Ui.Credits(NightMarket.RimDealPrice(EventCalendar.Week(EventCalendar.MarketNightNow(day, game.Hour))))}.", 20);
                Ui.Button(c, "GPS TO AURORA PLAZA", Ui.Sunset, () => { game.SetWaypoint(NightMarket.Centre); Say("Waypoint set: Aurora Plaza."); }, 22, 54);
            }

            // The league.
            RaceLeague.Roll(s, day);
            var lg = Card(Ui.Gold);
            Ui.Heading(lg, $"Race league  ·  season {EventCalendar.Season(day) + 1}", Ui.Gold, 28);
            for (int i = 0; i < RaceSeries.Count; i++) Ui.Fact(lg, RaceSeries.Def(i).Title.Replace("Race: ", ""), $"{s.Points[i]} pts", s.Points[i] >= RaceLeague.WinPoints ? Ui.Good : Ui.Cream, 21);
            bool qualified = RaceLeague.Qualified(s, day);
            Ui.Fact(lg, "Points", $"{s.SeasonPoints}/{RaceLeague.QualifyPoints}{(qualified ? "  ·  QUALIFIED" : "")}", qualified ? Ui.Good : Ui.Cream, 22);
            int finalsDay = EventCalendar.FinalsDayOf(EventCalendar.Season(day));
            Ui.Fact(lg, "Finals", EventCalendar.When(finalsDay, day) + (s.FinalsPlace > 0 ? $"  ·  best this season P{s.FinalsPlace}" : ""), Ui.Cream, 22);
            Ui.Body(lg, $"Points per series race: beat the rival {RaceLeague.WinPoints}, within 5% {RaceLeague.ClosePoints}, within 15% {RaceLeague.NearPoints}, any finish {RaceLeague.FinishPoints} (your best run counts). The finals: Paloma Canyon Road over the crest, Tidewater Drive and the Harborline, against all three rivals. Win: {Ui.Credits(RaceLeague.PlacePrize[0])}, the title and the Finals Flare paint.", 19, Ui.Dim);
            var why = RaceLeague.CanRace(p, day);
            if (why == null) Ui.Button(lg, "RACE THE FINALS NOW", Ui.Gold, () => { var r = game.StartFinals(); if (r != null) Say(r); }, 24, 62);
            else Ui.Body(lg, why.Value.Message(), 20, Ui.Sunset);
            if (s.Championships > 0) Ui.Fact(lg, "League titles", s.Championships.ToString(), Ui.Gold, 22);

            // What's coming.
            var next = Card(CalendarOrange);
            Ui.Heading(next, "Coming up", CalendarOrange, 28);
            EventCalendar.Upcoming(day, 10, calendarScratch, qualified);
            if (calendarScratch.Count == 0) Ui.Body(next, "A quiet stretch.", 20);
            foreach (var e in calendarScratch)
            {
                var colour = e.Kind == CalendarKind.Festival ? Ui.Magenta : e.Kind == CalendarKind.NightMarket ? Ui.Sunset : e.Kind == CalendarKind.LeagueFinals ? Ui.Gold : new Color(0.7f, 0.85f, 1f);
                string hours = e.Kind == CalendarKind.LeagueFinals ? "all day" : $"{EventCalendar.HourText(e.From)}-{EventCalendar.HourText(e.To)}";
                Ui.Heading(next, $"{EventCalendar.When(e.Day, day)}  ·  {e.Title}  ·  {hours}", colour, 22);
                Ui.Body(next, e.Detail, 18, Ui.Dim);
            }

            if (s.WeatherLog.Count > 0)
            {
                var log = Card(new Color(0.7f, 0.85f, 1f));
                Ui.Heading(log, "Weather log", new Color(0.7f, 0.85f, 1f), 26);
                for (int i = s.WeatherLog.Count - 1; i >= 0 && i >= s.WeatherLog.Count - 6; i--)
                {
                    int code = s.WeatherLog[i];
                    Ui.Body(log, $"{EventCalendar.DayName(code / 8)} (day {code / 8 + 1}): {EventCalendar.WeatherTitle((WeatherEvent)(code % 8)).ToLowerInvariant()}", 19, Ui.Cream);
                }
            }
        }

        void BuildCollect()
        {
            var p = game.Session.Progress;
            var s = Round8State.Of(p);
            var d = game.City.District;

            var st = Card(Ui.Gold);
            Ui.Heading(st, $"Stunt jumps  ·  {s.Stunts.Count}/{StuntJumps.Count} cleared", Ui.Gold, 28);
            Ui.Body(st, $"Yellow-and-black ramps around town. Hit one fast and straight: a clear jump pays {Ui.Credits(StuntJumps.FirstClearReward)} the first time; all ten pay {Ui.Credits(StuntJumps.AllClearBonus)}.", 19, Ui.Dim);
            for (int i = 0; i < StuntJumps.Count; i++)
            {
                var r = StuntJumps.All[i];
                bool done = s.Stunts.Contains(r.Id);
                string best = s.StuntBest.TryGetValue(r.Id, out int b) ? $"best {b} pts" : $"{r.MinSpeed * 3.6:0}+ km/h";
                var row = Ui.Row(st, 54).transform;
                var name = Ui.Label(row, $"{r.Name}  ·  {d.NeighborhoodName(r.Lip)}  ·  {(done ? "CLEARED, " : "")}{best}", 20, done ? Ui.Good : Ui.Cream);
                Ui.Size(name, 54, -1, 1);
                var lip = r.Lip;
                var gps = Ui.Button(row, "GPS", Ui.Dim, () => { game.SetWaypoint(lip); Say($"Waypoint set: {r.Name}."); }, 20, 50);
                Ui.Size(gps.Rt, 50, 110);
            }

            var tg = Card(Ui.Magenta);
            Ui.Heading(tg, $"Neon tags  ·  {s.Tags.Count}/{NeonTags.Count} found", Ui.Magenta, 28);
            Ui.Body(tg, $"Glowing murals on walls all over town, brightest at night. Walk or drive up to one to collect it. Every ten pays ({Ui.Credits(NeonTags.Rewards[0])}, {Ui.Credits(NeonTags.Rewards[1])}, {Ui.Credits(NeonTags.Rewards[2])}): after 10 this page shows where they're left, after 20 your map shows the rest.", 19, Ui.Dim);
            if (s.TagRewards >= 1)
            {
                foreach (var area in Discovery.Areas(d))
                {
                    int left = NeonTags.LeftIn(s, d, area);
                    if (left > 0) Ui.Fact(tg, area, $"{left} left", Ui.Cream, 20);
                }
                if (s.TagRewards >= 2) Ui.Body(tg, "The rest are marked on your map (Paint).", 20, Ui.Good);
            }
            for (int i = 0; i < NeonTags.Count; i++)
                if (NeonTags.Found(s, i)) Ui.Body(tg, $"{NeonTags.All[i].Name}  ·  {d.NeighborhoodName(NeonTags.All[i].At)}", 18, CollectiblesView.Palette[NeonTags.All[i].Palette]);

            var ph = Card(Ui.Teal);
            Ui.Heading(ph, $"Landmark photo hunt  ·  {s.Photos.Count}/{PhotoHunt.Count}", Ui.Teal, 28);
            Ui.Body(ph, $"Take a photo of each landmark in photo mode: get close enough and put it in the middle of the frame. {Ui.Credits(PhotoHunt.PhotoReward)} each, {Ui.Credits(PhotoHunt.AllBonus)} for all ten.", 19, Ui.Dim);
            foreach (var t in PhotoHunt.All)
            {
                bool done = s.Photos.Contains(t.Id);
                Ui.Body(ph, $"{t.Name}  ·  {(done ? "SNAPPED" : "not yet")}", 20, done ? Ui.Good : Ui.Cream);
            }

            var sv = Card(Ui.Sunset);
            Ui.Heading(sv, $"Souvenirs  ·  {s.Souvenirs.Count}/{NightMarket.Souvenirs}", Ui.Sunset, 28);
            foreach (var it in NightMarket.Items)
                if (it.Stall == StallKind.Crafts) Ui.Body(sv, $"{it.Name}  ·  {(s.Souvenirs.Contains(it.Id) ? "OWNED" : "at the craft stall")}", 20, s.Souvenirs.Contains(it.Id) ? Ui.Good : Ui.Cream);
            if (s.HeliChases > 0) Ui.Fact(sv, "Helicopters lost", $"{s.HeliEscapes}/{s.HeliChases}", Ui.Cream, 20);
        }
    }
}
