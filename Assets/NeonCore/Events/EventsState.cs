using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 8 phases 17-24 (saved in the "round8" block under "events"): the city calendar's day, weather events seen,
    /// the Tidelight Festival, the night market, the race league season, the police helicopter tally, stunt jumps, neon
    /// tags and the landmark photo hunt. Runs in progress (a jump in the air, the helicopter, a finals run) aren't saved.
    /// </summary>
    public sealed class EventsState
    {
        // MARK: Calendar

        /// <summary>The city's day, counted from the first evening (day 0 is a Friday). Advances when the sky's clock
        /// passes midnight (`EventCalendar.AdvanceClock`).</summary>
        public int Day;
        /// <summary>The sky hour last seen (not saved: a new session's clock starts where it starts).</summary>
        public float LastHour = -1f;
        /// <summary>The day the morning's reminders were last shown (-1 none).</summary>
        public int RemindedDay = -1;
        /// <summary>Reminder toasts on (the Calendar app's switch).</summary>
        public bool Reminders = true;
        /// <summary>Rewards that unlock things elsewhere (event paints: `EventPaints`).</summary>
        public List<string> Unlocks = new List<string>();

        // MARK: Weather events (phase 17)

        /// <summary>Days out in each weather event (`WeatherEvent` order).</summary>
        public int[] WeatherSeen = new int[EventCalendar.WeatherKinds];
        /// <summary>The weather log: recent events (day × 8 + kind), newest last, at most `LogKeep`.</summary>
        public List<int> WeatherLog = new List<int>();
        public const int LogKeep = 14;

        // MARK: Tidelight Festival (phase 18)

        public int FestivalsVisited, FestivalJobs, FireworksSeen;
        /// <summary>The first day of the last festival visited / the last night fireworks were seen (-1 none).</summary>
        public int LastFestivalVisit = -1, LastFireworksDay = -1;
        /// <summary>The festival set this week's market to festival week (it's put back when the festival ends).</summary>
        public bool MarketForced;

        // MARK: Night market (phase 19)

        public int MarketsVisited, MarketBuys, Snacks;
        public int LastMarketVisit = -1;
        /// <summary>Souvenirs bought from the craft stall (ids, each once).</summary>
        public List<string> Souvenirs = new List<string>();
        /// <summary>The market week whose rim deal was bought (-1 none).</summary>
        public int RimDealWeek = -1;

        // MARK: Race league (phase 20)

        /// <summary>The league season the points belong to (-1 none yet).</summary>
        public int Season = -1;
        /// <summary>Best points this season per series race (`RaceSeries` order).</summary>
        public int[] Points = new int[3];
        /// <summary>The best finals placing this season (1-4, 0 = not raced) and the season it was paid for.</summary>
        public int FinalsPlace;
        public int FinalsPaidSeason = -1;
        public int FinalsRuns, Championships, Podiums;
        /// <summary>Lifetime best finals time (seconds, 0 = none).</summary>
        public double FinalsBest;

        // MARK: Police helicopter (phase 21)

        public int HeliChases, HeliEscapes;

        // MARK: Stunt jumps (phase 22)

        /// <summary>Ramps cleared (ids, each once) and the best score at each.</summary>
        public List<string> Stunts = new List<string>();
        public Dictionary<string, int> StuntBest = new Dictionary<string, int>();
        public int Jumps;
        public bool StuntBonusPaid;

        // MARK: Neon tags and the landmark photo hunt (phase 23)

        public List<string> Tags = new List<string>();
        /// <summary>Rewards paid for every 10 tags (0-3).</summary>
        public int TagRewards;
        public List<string> Photos = new List<string>();
        public bool PhotoBonusPaid;

        public EventsState Clone()
        {
            var c = (EventsState)MemberwiseClone();
            c.Unlocks = new List<string>(Unlocks);
            c.WeatherSeen = (int[])WeatherSeen.Clone();
            c.WeatherLog = new List<int>(WeatherLog);
            c.Souvenirs = new List<string>(Souvenirs);
            c.Points = (int[])Points.Clone();
            c.Stunts = new List<string>(Stunts);
            c.StuntBest = new Dictionary<string, int>(StuntBest);
            c.Tags = new List<string>(Tags);
            c.Photos = new List<string>(Photos);
            return c;
        }

        public bool Has(string tag) => Unlocks.Contains(tag);

        public void Unlock(string tag)
        {
            if (!string.IsNullOrEmpty(tag) && !Unlocks.Contains(tag)) Unlocks.Add(tag);
        }

        /// <summary>League points this season.</summary>
        public int SeasonPoints
        {
            get { int n = 0; foreach (var x in Points) n += x; return n; }
        }
    }

    /// <summary>The "events" block. Decoding never throws: bad values are dropped, missing ones keep their defaults.</summary>
    public static class EventsCodec
    {
        static double R(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

        public static Dictionary<string, object> Encode(EventsState s)
        {
            var best = new Dictionary<string, object>();
            foreach (var kv in s.StuntBest) best[kv.Key] = kv.Value;
            var log = new List<object>();
            foreach (var x in s.WeatherLog) log.Add(x);
            return new Dictionary<string, object>
            {
                ["day"] = s.Day, ["remindedDay"] = s.RemindedDay, ["reminders"] = s.Reminders, ["unlocks"] = new List<string>(s.Unlocks),
                ["weather"] = new Dictionary<string, object> { ["seen"] = (int[])s.WeatherSeen.Clone(), ["log"] = log },
                ["festival"] = new Dictionary<string, object>
                {
                    ["visited"] = s.FestivalsVisited, ["jobs"] = s.FestivalJobs, ["fireworks"] = s.FireworksSeen,
                    ["lastVisit"] = s.LastFestivalVisit, ["lastFireworks"] = s.LastFireworksDay, ["marketForced"] = s.MarketForced,
                },
                ["market"] = new Dictionary<string, object>
                {
                    ["visited"] = s.MarketsVisited, ["buys"] = s.MarketBuys, ["snacks"] = s.Snacks, ["lastVisit"] = s.LastMarketVisit,
                    ["souvenirs"] = new List<string>(s.Souvenirs), ["rimWeek"] = s.RimDealWeek,
                },
                ["league"] = new Dictionary<string, object>
                {
                    ["season"] = s.Season, ["points"] = (int[])s.Points.Clone(), ["finalsPlace"] = s.FinalsPlace, ["paidSeason"] = s.FinalsPaidSeason,
                    ["runs"] = s.FinalsRuns, ["titles"] = s.Championships, ["podiums"] = s.Podiums, ["best"] = R(s.FinalsBest),
                },
                ["heli"] = new Dictionary<string, object> { ["chases"] = s.HeliChases, ["escapes"] = s.HeliEscapes },
                ["stunts"] = new Dictionary<string, object> { ["done"] = new List<string>(s.Stunts), ["best"] = best, ["jumps"] = s.Jumps, ["bonus"] = s.StuntBonusPaid },
                ["tags"] = new Dictionary<string, object> { ["found"] = new List<string>(s.Tags), ["rewards"] = s.TagRewards },
                ["photos"] = new Dictionary<string, object> { ["done"] = new List<string>(s.Photos), ["bonus"] = s.PhotoBonusPaid },
            };
        }

        static int NonNeg(Dictionary<string, object> d, string key) => Math.Max(0, d.Int(key));
        static int Day(Dictionary<string, object> d, string key) { int v = d.Int(key, -1); return v < 0 ? -1 : v; }

        static void Ints(List<object> list, int[] into, int max)
        {
            if (list == null) return;
            for (int i = 0; i < into.Length && i < list.Count; i++)
                if (list[i] is double v && !double.IsNaN(v)) into[i] = (int)Math.Max(0, Math.Min(max, v));
        }

        /// <summary>Known ids only, each once (an id from a newer build or a typo is dropped).</summary>
        static void Ids(List<object> list, List<string> into, Func<string, bool> known)
        {
            if (list == null) return;
            foreach (var o in list)
                if (o is string id && known(id) && !into.Contains(id)) into.Add(id);
        }

        /// <summary>Null when the block is missing.</summary>
        public static EventsState Decode(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var s = new EventsState
            {
                Day = Math.Max(0, Math.Min(1_000_000, d.Int("day"))),
                RemindedDay = Day(d, "remindedDay"),
                Reminders = d.Bool("reminders", true),
            };
            Ids(d.Arr("unlocks"), s.Unlocks, id => id.Length > 0 && id.Length < 64);
            if (d.Obj("weather") is Dictionary<string, object> w)
            {
                Ints(w.Arr("seen"), s.WeatherSeen, int.MaxValue / 2);
                if (w.Arr("log") is List<object> log)
                    foreach (var o in log)
                        if (o is double v && v >= 0 && v < int.MaxValue && (int)v % 8 < EventCalendar.WeatherKinds && s.WeatherLog.Count < EventsState.LogKeep)
                            s.WeatherLog.Add((int)v);
            }
            if (d.Obj("festival") is Dictionary<string, object> f)
            {
                s.FestivalsVisited = NonNeg(f, "visited"); s.FestivalJobs = NonNeg(f, "jobs"); s.FireworksSeen = NonNeg(f, "fireworks");
                s.LastFestivalVisit = Day(f, "lastVisit"); s.LastFireworksDay = Day(f, "lastFireworks"); s.MarketForced = f.Bool("marketForced", false);
            }
            if (d.Obj("market") is Dictionary<string, object> m)
            {
                s.MarketsVisited = NonNeg(m, "visited"); s.MarketBuys = NonNeg(m, "buys"); s.Snacks = NonNeg(m, "snacks");
                s.LastMarketVisit = Day(m, "lastVisit"); s.RimDealWeek = Day(m, "rimWeek");
                Ids(m.Arr("souvenirs"), s.Souvenirs, id => NightMarket.Find(id) is MarketItem it && it.Stall == StallKind.Crafts);
            }
            if (d.Obj("league") is Dictionary<string, object> l)
            {
                s.Season = l.Int("season", -1) < 0 ? -1 : l.Int("season");
                Ints(l.Arr("points"), s.Points, RaceLeague.MaxRacePoints);
                s.FinalsPlace = Math.Max(0, Math.Min(4, l.Int("finalsPlace")));
                s.FinalsPaidSeason = Day(l, "paidSeason");
                s.FinalsRuns = NonNeg(l, "runs"); s.Championships = NonNeg(l, "titles"); s.Podiums = NonNeg(l, "podiums");
                s.FinalsBest = Math.Max(0, l.Double("best"));
            }
            if (d.Obj("heli") is Dictionary<string, object> h) { s.HeliChases = NonNeg(h, "chases"); s.HeliEscapes = NonNeg(h, "escapes"); }
            if (d.Obj("stunts") is Dictionary<string, object> st)
            {
                Ids(st.Arr("done"), s.Stunts, id => StuntJumps.IndexOf(id) >= 0);
                if (st.Obj("best") is Dictionary<string, object> best)
                    foreach (var kv in best)
                        if (StuntJumps.IndexOf(kv.Key) >= 0 && kv.Value is double v && v > 0 && v < int.MaxValue) s.StuntBest[kv.Key] = (int)v;
                s.Jumps = NonNeg(st, "jumps");
                s.StuntBonusPaid = st.Bool("bonus", false);
            }
            if (d.Obj("tags") is Dictionary<string, object> t)
            {
                Ids(t.Arr("found"), s.Tags, id => NeonTags.IndexOf(id) >= 0);
                s.TagRewards = Math.Max(0, Math.Min(Math.Min(NeonTags.Rewards.Length, s.Tags.Count / NeonTags.RewardEvery), t.Int("rewards")));
            }
            if (d.Obj("photos") is Dictionary<string, object> ph)
            {
                Ids(ph.Arr("done"), s.Photos, id => PhotoHunt.IndexOf(id) >= 0);
                s.PhotoBonusPaid = ph.Bool("bonus", false) && s.Photos.Count >= PhotoHunt.Count;
            }
            return s;
        }

        /// <summary>A save from before round 8: a fresh block; race-series wins already on the board count as this first
        /// season's points.</summary>
        public static void Migrate(PlayerProgress p)
        {
            var r = p.Round8 ??= new Round8State();
            var s = r.Events ??= new EventsState();
            if (s.Season < 0 && p.Log != null && p.Log.RaceWins.Count > 0)
            {
                s.Season = 0;
                for (int i = 0; i < RaceSeries.Ids.Length; i++)
                    if (p.Log.RaceWins.Contains(RaceSeries.Ids[i])) s.Points[i] = RaceLeague.WinPoints;
            }
        }
    }
}
