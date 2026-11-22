using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// The Tidewire, Port Aurora's (invented) news feed: headlines written from what the player does (a big chase, a
    /// race win, a business milestone, a car-meet showing, a record fish, helping someone out) and from the city's own
    /// happenings (the market week, daily local stories). All in-world; nothing is fetched.
    /// </summary>
    public static class News
    {
        public const string Outlet = "The Tidewire";
        public const int Keep = 40;

        public static NewsItem Add(LifeState life, string headline, string body, string tag, double now)
        {
            var item = new NewsItem { Id = life.NextNewsId++, Time = now, Headline = headline, Body = body, Tag = tag };
            life.News.Add(item);
            if (life.News.Count > Keep) life.News.RemoveRange(0, life.News.Count - Keep);
            return item;
        }

        /// <summary>Adds a story once per key (milestones). Null if it's been reported.</summary>
        public static NewsItem Once(LifeState life, string key, string headline, string body, string tag, double now)
        {
            if (life.Reported.Contains(key)) return null;
            life.Reported.Add(key);
            if (life.Reported.Count > 200) life.Reported.RemoveAt(0);
            return Add(life, headline, body, tag, now);
        }

        static string Who(PlayerProgress p) => p.Profile?.Name ?? "A local driver";

        public static NewsItem Chase(PlayerProgress p, int stars, double seconds, double now) =>
            Add(p.Life, stars >= 4 ? "Harbor Patrol loses a driver after a city-wide chase" : "Driver shakes off Harbor Patrol",
                $"Units chased a car through Port Aurora for {seconds:0} seconds at {stars} stars before losing it. Harbor Patrol asks drivers to slow down near schools and the plaza.", "you", now);

        public static NewsItem RaceWin(PlayerProgress p, string rival, double time, double now) =>
            Add(p.Life, $"{Who(p)} beats {rival} in a street race", $"Witnesses say the run took {time:0.0} seconds. The racing crews are already talking about a rematch.", "sports", now);

        public static NewsItem Meet(PlayerProgress p, string car, int score, double now) =>
            Add(p.Life, $"Ironside meet crowd cheers a {car}", $"The night meet scored it {score}. Regulars point to the build, the paint and how clean it was kept.", "you", now);

        public static NewsItem Fish(PlayerProgress p, string species, double size, double now) =>
            Add(p.Life, $"Pier record: a {size:0.0} cm {species.ToLowerInvariant()}", "Anglers at the end of Sundial Pier say it's the best of the season. The bait shop has the photo on the wall.", "sports", now);

        public static NewsItem Helped(PlayerProgress p, StreetEventKind k, double now)
        {
            switch (k)
            {
                case StreetEventKind.StalledCar: return Add(p.Life, "Good samaritan clears a stalled car", "A passer-by pushed a broken-down car out of the lane and traffic moved again.", "city", now);
                case StreetEventKind.PurseSnatcher: return Add(p.Life, "Bag snatcher stopped on the street", "A quick-thinking local chased down a thief and the bag went back to its owner.", "city", now);
                case StreetEventKind.LostTourist: return Add(p.Life, "Lost visitor gets a ride", "A tourist who couldn't find their way was driven right to the door. \"Port Aurora is friendly,\" they said.", "city", now);
                default: return Add(p.Life, "Order delivered on time, by a stranger", "A street vendor's order got where it was going thanks to a helpful local.", "city", now);
            }
        }

        /// <summary>Business milestones: lifetime profit across the businesses (reported once each).</summary>
        public static readonly int[] ProfitMilestones = { 1_000, 5_000, 25_000, 100_000 };

        static readonly string[] ProfitKeys = Array.ConvertAll(ProfitMilestones, m => "profit." + m);
        static readonly string[] MaxedKeys = Array.ConvertAll(PropertyIDExtensions.AllCases, id => "maxed." + id.RawValue());

        /// <summary>Checks the milestones (allocation-free unless one is new). Returns the latest story added, or null.</summary>
        public static NewsItem BusinessMilestones(PlayerProgress p, double now)
        {
            int profit = 0;
            foreach (var o in p.Properties) profit += o.LifetimeProfit;
            NewsItem latest = null;
            for (int i = 0; i < ProfitMilestones.Length; i++)
            {
                int m = ProfitMilestones[i];
                if (profit < m || p.Life.Reported.Contains(ProfitKeys[i])) continue;
                latest = Once(p.Life, ProfitKeys[i], $"Local owner passes ¢{m:N0} in business profit",
                              $"{Who(p)}'s businesses have now earned ¢{m:N0} after costs. \"Watch the margins, reinvest the profit,\" they told {Outlet}.", "business", now) ?? latest;
            }
            foreach (var o in p.Properties)
            {
                var key = MaxedKeys[(int)o.Kind];
                if (o.Level < Properties.MaxLevel || p.Life.Reported.Contains(key)) continue;
                latest = Once(p.Life, key, $"The {o.Kind.Spec().Name} expands again", "More staff, more space and a bigger till: the business is fully built out.", "business", now) ?? latest;
            }
            return latest;
        }

        public static NewsItem MarketWeek(PlayerProgress p, double now) =>
            Add(p.Life, $"{BusinessWeek.Title(p.Life.Market)} in Port Aurora", BusinessWeek.Explain(p.Life.Market), "business", now);

        /// <summary>Original local stories for the daily city slot.</summary>
        public static readonly (string head, string body)[] CityStories =
        {
            ("Sundial Wheel gets new lights", "The big wheel at the end of the pier will glow in new colours every night this month."),
            ("Harbor Loop buses add late runs", "Buses on the Harbor Loop now run until 1 a.m. on weekends."),
            ("Ember Hill rec park repaints its court", "Fresh lines and new nets at the half-court. Pick-up games start at dusk."),
            ("Beach gym opens a free morning class", "Coaches lead a bodyweight session on Sundial Beach at sunrise. Bring water."),
            ("Fish market sets a record morning", "Brightwater traders sold out of mackerel before 7 a.m."),
            ("Skate plaza crew hosts a best-trick jam", "Locals filled the Sundial plaza; the kickflip line went on past dark."),
            ("Fog rolls in off the bay", "Drivers on Tidewater Drive are asked to use low beams and leave space."),
            ("New taco recipe on the plaza", "The Tacoluna truck is testing a spicy mango salsa. Early reviews: hot."),
            ("Night market draws a crowd", "Stalls of food, prints and vintage clothes lined the Ironside waterfront."),
            ("City paints new bike lanes", "Calle Lucero gets a protected lane from Ridge Road to Brisa Boulevard."),
            ("Youth soccer league opens sign-ups", "Saturday games at Lantern Heights Park; volunteer coaches wanted."),
            ("Pier anglers report a lanternfish run", "The glowing little fish are biting after dark at the end of Sundial Pier."),
            ("Small business class at the library", "Free evening session: pricing, costs and how to read your books."),
            ("Container cranes break a loading record", "Ironside Terminal moved more boxes this week than ever before."),
            ("Gull Point lighthouse turns 100", "Tours of the lamp room run all weekend."),
            ("Coffee cart wins the commuter vote", "Driftbean's cold brew topped a readers' poll of the best early-morning cup."),
        };

        /// <summary>One city story a day (by the in-game day). Null if today's is out.</summary>
        public static NewsItem DailyCity(LifeState life, int day, double now)
        {
            if (life.LastCityNewsDay == day) return null;
            life.LastCityNewsDay = day;
            var rng = new SplitMix64((ulong)(day + 1) * 104729UL);
            var s = CityStories[LifeRandom.Below(ref rng, CityStories.Length)];
            return Add(life, s.head, s.body, "city", now);
        }
    }
}
