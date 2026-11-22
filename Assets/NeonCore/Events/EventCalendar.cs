using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 8 weather events, on top of the rolled rain spells (phase 17).</summary>
    public enum WeatherEvent { Clear, MarineFog, Heatwave, Thunderstorm }

    public enum CalendarKind { Festival, NightMarket, LeagueFinals, Weather }

    /// <summary>One line of the phone's Calendar app.</summary>
    public readonly struct CalendarEntry
    {
        public readonly int Day;
        public readonly CalendarKind Kind;
        public readonly WeatherEvent Weather;
        public readonly string Title, Detail;
        /// <summary>When it starts and ends on its day (hours; an end below the start runs past midnight).</summary>
        public readonly float From, To;

        public CalendarEntry(int day, CalendarKind kind, string title, string detail, float from, float to, WeatherEvent weather = WeatherEvent.Clear)
        {
            Day = day; Kind = kind; Title = title; Detail = detail; From = from; To = to; Weather = weather;
        }
    }

    /// <summary>
    /// Round 8 (phase 24): Port Aurora's calendar. The city day is the sky's day (13 minutes of play) and counts up when
    /// the clock passes midnight; day 0 is a Friday. On it run the Tidelight Festival (three days every 28), the night
    /// market (Friday and Saturday nights in Aurora Plaza), the race league finals (Thursdays: a season is a week) and
    /// the weather forecast (marine fog nights, heatwaves, thunderstorms). Everything is a pure function of the day, so
    /// every save sees the same calendar and the phone can list what's coming.
    /// </summary>
    public static class EventCalendar
    {
        public const int WeatherKinds = 4;
        public const int WeekDays = 7, YearDays = 28;
        public static readonly string[] Weekdays = { "Friday", "Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday" };

        public static int Mod(int a, int n) => ((a % n) + n) % n;
        public static string DayName(int day) => Weekdays[Mod(day, WeekDays)];

        /// <summary>"Today", "Tomorrow" or the weekday (with "next" past a week).</summary>
        public static string When(int day, int today)
        {
            int d = day - today;
            if (d == 0) return "Today";
            if (d == 1) return "Tomorrow";
            return d < WeekDays ? DayName(day) : "Next " + DayName(day);
        }

        public static string HourText(float h)
        {
            int hh = Mod((int)Math.Floor(h), 24);
            return hh == 0 ? "midnight" : hh == 12 ? "noon" : hh < 12 ? $"{hh} AM" : $"{hh - 12} PM";
        }

        // MARK: The clock

        /// <summary>Follows the sky's hour; a jump back of more than twelve hours is midnight passing (the day counts
        /// up). Returns true on a new day.</summary>
        public static bool AdvanceClock(EventsState s, float hour)
        {
            bool newDay = s.LastHour >= 0f && hour + 12f < s.LastHour;
            if (newDay) s.Day++;
            s.LastHour = hour;
            return newDay;
        }

        // MARK: Tidelight Festival (phase 18)

        public const int FestivalStart = 9, FestivalDays = 3;
        public const float FestivalOpens = 10f, FestivalCloses = 2f, FireworksFrom = 21f, FireworksTo = 23f;

        public static bool IsFestivalDay(int day) => day >= 0 && Mod(day, YearDays) >= FestivalStart && Mod(day, YearDays) < FestivalStart + FestivalDays;

        /// <summary>The festival's first day for a festival day (else -1).</summary>
        public static int FestivalFirstDay(int day) => IsFestivalDay(day) ? day - (Mod(day, YearDays) - FestivalStart) : -1;

        /// <summary>The first day of the festival running now or next.</summary>
        public static int NextFestival(int day)
        {
            if (IsFestivalDay(day)) return FestivalFirstDay(day);
            int year = Math.Max(0, day) / YearDays;
            int start = year * YearDays + FestivalStart;
            return start >= day ? start : start + YearDays;
        }

        /// <summary>The festival is on: from 10 AM on a festival day to 2 AM after it.</summary>
        public static bool FestivalOn(int day, float hour) =>
            (IsFestivalDay(day) && hour >= FestivalOpens) || (IsFestivalDay(day - 1) && hour < FestivalCloses);

        /// <summary>The festival's day for this moment (the small hours belong to the evening before), or -1.</summary>
        public static int FestivalDayNow(int day, float hour) => IsFestivalDay(day) && hour >= FestivalOpens ? day : IsFestivalDay(day - 1) && hour < FestivalCloses ? day - 1 : -1;

        public static bool FireworksOn(int day, float hour) => IsFestivalDay(day) && hour >= FireworksFrom && hour < FireworksTo;

        // MARK: Night market (phase 19)

        public const float MarketOpens = 18f, MarketCloses = 2f;

        /// <summary>Friday and Saturday nights.</summary>
        public static bool IsMarketNight(int day) => day >= 0 && Mod(day, WeekDays) <= 1;

        public static bool MarketOn(int day, float hour) => (IsMarketNight(day) && hour >= MarketOpens) || (IsMarketNight(day - 1) && hour < MarketCloses);

        /// <summary>The market night this moment belongs to, or -1.</summary>
        public static int MarketNightNow(int day, float hour) => IsMarketNight(day) && hour >= MarketOpens ? day : IsMarketNight(day - 1) && hour < MarketCloses ? day - 1 : -1;

        public static int Week(int day) => Math.Max(0, day) / WeekDays;

        // MARK: Race league (phase 20)

        /// <summary>A league season is a city week (Friday to Thursday); the finals are on its Thursday.</summary>
        public static int Season(int day) => Week(day);
        public const int FinalsWeekday = 6;
        public static bool IsFinalsDay(int day) => day >= 0 && Mod(day, WeekDays) == FinalsWeekday;
        public static int FinalsDayOf(int season) => season * WeekDays + FinalsWeekday;

        // MARK: Weather forecast (phase 17)

        public const double FogChance = 0.16, HeatChance = 0.11, StormChance = 0.11;
        public const float FogFrom = 20f, FogTo = 8f, HeatFrom = 11f, HeatTo = 18f, StormFrom = 14f, StormTo = 22f;

        /// <summary>The day's weather event (the same for every save). The first day is always clear, and the festival
        /// never gets a thunderstorm.</summary>
        public static WeatherEvent Forecast(int day)
        {
            if (day <= 0) return WeatherEvent.Clear;
            var rng = new SplitMix64(unchecked((ulong)day * 0x9E3779B97F4A7C15UL + 0x5EEDUL));
            double u = LifeRandom.Unit(ref rng);
            var k = u < FogChance ? WeatherEvent.MarineFog : u < FogChance + HeatChance ? WeatherEvent.Heatwave
                  : u < FogChance + HeatChance + StormChance ? WeatherEvent.Thunderstorm : WeatherEvent.Clear;
            if (k == WeatherEvent.Thunderstorm && IsFestivalDay(day)) k = WeatherEvent.Clear;
            return k;
        }

        static float Window(float hour, float from, float to, float ramp) =>
            Math.Max(0f, Math.Min(1f, Math.Min(hour - from, to - hour) / ramp));

        /// <summary>The weather event now and its strength 0...1 (it eases in and out over an hour or so). A fog night
        /// rolls in at 8 PM and burns off by 8 the next morning.</summary>
        public static (WeatherEvent kind, float strength) WeatherNow(int day, float hour)
        {
            var today = Forecast(day);
            float storm = today == WeatherEvent.Thunderstorm ? Window(hour, StormFrom, StormTo, 1f) : 0f;
            float heat = today == WeatherEvent.Heatwave ? Window(hour, HeatFrom, HeatTo, 1.5f) : 0f;
            float fog = 0f;
            if (today == WeatherEvent.MarineFog) fog = Window(hour, FogFrom, 24f + FogTo, 1.2f);
            if (Forecast(day - 1) == WeatherEvent.MarineFog) fog = Math.Max(fog, Window(hour + 24f, FogFrom, 24f + FogTo, 1.2f));
            if (storm >= heat && storm >= fog && storm > 0) return (WeatherEvent.Thunderstorm, storm);
            if (heat >= fog && heat > 0) return (WeatherEvent.Heatwave, heat);
            if (fog > 0) return (WeatherEvent.MarineFog, fog);
            return (WeatherEvent.Clear, 0f);
        }

        public static string WeatherTitle(WeatherEvent k)
        {
            switch (k)
            {
                case WeatherEvent.MarineFog: return "Marine fog night";
                case WeatherEvent.Heatwave: return "Heatwave";
                case WeatherEvent.Thunderstorm: return "Thunderstorm";
                default: return "Clear";
            }
        }

        public static string WeatherDetail(WeatherEvent k)
        {
            switch (k)
            {
                case WeatherEvent.MarineFog: return "Thick fog rolls in off the bay from 8 PM until morning: the wharf, the terminal, the beach and the expressway disappear. Headlights on, take it slow.";
                case WeatherEvent.Heatwave: return "Hot from 11 AM to 6 PM: everyone heads for the shade and the beach. Car washes and cold drinks sell fast.";
                case WeatherEvent.Thunderstorm: return "Storm from 2 PM to 10 PM: wind-driven rain, lightning over the bay, slick roads and slower traffic.";
                default: return "Nothing unusual.";
            }
        }

        static (float from, float to) WeatherHours(WeatherEvent k) =>
            k == WeatherEvent.MarineFog ? (FogFrom, FogTo) : k == WeatherEvent.Heatwave ? (HeatFrom, HeatTo) : (StormFrom, StormTo);

        /// <summary>Notes a weather event the player was out in, once per day and kind: the city log of weather (the
        /// newest `LogKeep`) and the days seen. Returns true when it's new.</summary>
        public static bool LogWeather(EventsState s, int day, WeatherEvent k)
        {
            if (k == WeatherEvent.Clear || day < 0) return false;
            int code = day * 8 + (int)k;
            if (s.WeatherLog.Contains(code)) return false;
            s.WeatherLog.Add(code);
            while (s.WeatherLog.Count > EventsState.LogKeep) s.WeatherLog.RemoveAt(0);
            s.WeatherSeen[(int)k]++;
            return true;
        }

        // MARK: The list

        /// <summary>What's on from `today` for `days` days, in order (festival, market, finals, weather per day).
        /// `includeQualified` adds the finals only when the player has qualified (pass true to always show them).</summary>
        public static void Upcoming(int today, int days, List<CalendarEntry> into, bool finalsQualified = true)
        {
            into.Clear();
            for (int d = Math.Max(0, today); d < today + days; d++)
            {
                if (IsFestivalDay(d))
                {
                    int n = d - FestivalFirstDay(d) + 1;
                    into.Add(new CalendarEntry(d, CalendarKind.Festival, $"{Festival.Name} · day {n} of {FestivalDays}",
                        $"Lanterns on Brisa Boulevard and Sundial Pier, food stalls, crowds, festival jobs and busy tills. Fireworks over the bay {HourText(FireworksFrom)}-{HourText(FireworksTo)}.",
                        FestivalOpens, FestivalCloses));
                }
                if (IsMarketNight(d))
                    into.Add(new CalendarEntry(d, CalendarKind.NightMarket, NightMarket.Name,
                        "Food, crafts and the Second Gear parts stall (rare paint, a rim deal each week) in Aurora Plaza.", MarketOpens, MarketCloses));
                if (IsFinalsDay(d))
                    into.Add(new CalendarEntry(d, CalendarKind.LeagueFinals, RaceLeague.FinalsName,
                        finalsQualified ? "Canyon road and the Harborline against Wren, Dash and Mina. All day."
                                        : $"Qualify first: {RaceLeague.QualifyPoints} league points from the street race series this week.", 0f, 24f));
                var w = Forecast(d);
                if (w != WeatherEvent.Clear)
                {
                    var (from, to) = WeatherHours(w);
                    into.Add(new CalendarEntry(d, CalendarKind.Weather, WeatherTitle(w), WeatherDetail(w), from, to, w));
                }
            }
        }

        /// <summary>The morning's reminders (once a day, from 7 AM): today's festival, market, finals and weather, as
        /// short toast lines. Returns how many were added.</summary>
        public static int Reminders(EventsState s, float hour, List<string> into, bool finalsQualified)
        {
            into.Clear();
            if (!s.Reminders || hour < 7f || s.RemindedDay == s.Day) return 0;
            s.RemindedDay = s.Day;
            int d = s.Day;
            if (IsFestivalDay(d)) into.Add(d == FestivalFirstDay(d) ? $"Today: the {Festival.Name} starts! Lanterns on Brisa, fireworks at {HourText(FireworksFrom)}" : $"Today: {Festival.Name}, fireworks at {HourText(FireworksFrom)}");
            if (IsMarketNight(d)) into.Add($"Tonight: {NightMarket.Name} in Aurora Plaza from {HourText(MarketOpens)}");
            if (IsFinalsDay(d)) into.Add(finalsQualified ? $"Today: {RaceLeague.FinalsName}. You're in!" : $"Today: {RaceLeague.FinalsName} (not qualified this week)");
            var w = Forecast(d);
            if (w != WeatherEvent.Clear)
            {
                var (from, to) = WeatherHours(w);
                into.Add($"Forecast: {WeatherTitle(w).ToLowerInvariant()} {HourText(from)}-{HourText(to)}");
            }
            return into.Count;
        }
    }
}
