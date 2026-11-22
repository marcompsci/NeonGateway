using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// The "life" block of the Unity save (schema 4). Like the rest of SaveCodec, decoding never throws: bad or unknown
    /// values are dropped and missing ones keep their defaults. Older saves (schema 3 and below, and the Swift import)
    /// get a fresh block seeded by `Migrate`: the clothes the player has on become theirs, the stats start from what
    /// they've already driven and run.
    /// </summary>
    public static class LifeCodec
    {
        static double R(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

        public static Dictionary<string, object> Encode(LifeState l)
        {
            var w = l.Worn;
            var log = new Dictionary<string, object>();
            foreach (var kv in l.FishLog) log[kv.Key] = new Dictionary<string, object> { ["count"] = kv.Value.Count, ["best"] = R(kv.Value.Best) };
            var bag = new List<object>();
            foreach (var f in l.Bag) bag.Add(new Dictionary<string, object> { ["species"] = f.Species, ["size"] = R(f.Size) });
            var news = new List<object>();
            foreach (var n in l.News)
                news.Add(new Dictionary<string, object> { ["id"] = n.Id, ["time"] = R(n.Time), ["headline"] = n.Headline, ["body"] = n.Body, ["tag"] = n.Tag });
            var xp = new double[LifeStats.Count];
            for (int i = 0; i < xp.Length; i++) xp[i] = R(l.Xp[i]);
            var last = new double[StreetEvents.KindCount];
            for (int i = 0; i < last.Length; i++) last[i] = R(l.EventLast[i]);
            return new Dictionary<string, object>
            {
                ["day"] = l.Day,
                ["owned"] = new List<string>(l.Owned),
                ["outfit"] = l.HasOutfit ? new[] { w.Top, w.TopColour, w.Jacket ? 1 : 0, w.JacketKind, w.JacketColour, w.Bottom, w.BottomColour, w.Shoes, w.ShoeColour, w.Hat, w.HatColour } : null,
                ["outfitsBought"] = l.OutfitsBought, ["haircuts"] = l.Haircuts,
                ["xp"] = xp,
                ["meals"] = l.Meals, ["boostUntil"] = R(l.BoostUntil), ["boostScale"] = R(l.BoostScale),
                ["sleeps"] = l.Sleeps, ["homeVisits"] = l.HomeVisits,
                ["workouts"] = l.Workouts, ["bestWorkout"] = l.BestWorkout, ["lastWorkout"] = R(l.LastWorkout),
                ["court"] = new Dictionary<string, object>
                {
                    ["day"] = l.CourtDay, ["dailyBest"] = l.CourtDailyBest, ["best"] = l.CourtBest, ["baskets"] = l.Baskets, ["shots"] = l.Shots, ["paidToday"] = l.CourtPaidToday,
                },
                ["fish"] = new Dictionary<string, object> { ["bag"] = bag, ["log"] = log, ["sold"] = l.FishSold, ["earned"] = l.FishEarned },
                ["meet"] = new Dictionary<string, object>
                {
                    ["rep"] = l.MeetRep, ["best"] = l.MeetBest, ["meets"] = l.Meets, ["lastNight"] = l.LastMeetDay, ["tonight"] = l.MeetTonight, ["bestCar"] = l.MeetBestCar,
                },
                ["events"] = new Dictionary<string, object> { ["done"] = (int[])l.EventsDone.Clone(), ["last"] = last, ["any"] = R(l.EventAny) },
                ["business"] = new Dictionary<string, object>
                {
                    ["week"] = l.MarketWeek, ["market"] = MarketRaw(l.Market), ["offer"] = l.Offer, ["offerFor"] = l.OfferFor.RawValue(),
                    ["priceChange"] = R(l.PriceChange), ["helper"] = l.Helper, ["marketing"] = l.Marketing, ["decisionFor"] = l.DecisionFor.RawValue(),
                    ["decisions"] = l.Decisions, ["lessons"] = new List<string>(l.Lessons),
                },
                ["news"] = news, ["nextNewsId"] = l.NextNewsId, ["reported"] = new List<string>(l.Reported), ["cityNewsDay"] = l.LastCityNewsDay,
                ["unlocks"] = new List<string>(l.Unlocks),
            };
        }

        public static string MarketRaw(MarketKind m)
        {
            var s = m.ToString();
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        public static MarketKind? MarketFromRaw(string raw)
        {
            foreach (MarketKind m in Enum.GetValues(typeof(MarketKind))) if (MarketRaw(m) == raw) return m;
            return null;
        }

        static int NonNeg(Dictionary<string, object> d, string key) => Math.Max(0, d.Int(key));

        static List<string> Strings(List<object> list, int max = 400)
        {
            var o = new List<string>();
            if (list == null) return o;
            foreach (var x in list) if (x is string s && s.Length > 0 && s.Length < 64 && !o.Contains(s) && o.Count < max) o.Add(s);
            return o;
        }

        static int ArrInt(List<object> a, int i, int fallback = 0) => a != null && i < a.Count && a[i] is double n && !double.IsNaN(n) ? (int)n : fallback;
        static double ArrDouble(List<object> a, int i, double fallback) => a != null && i < a.Count && a[i] is double n && !double.IsNaN(n) && !double.IsInfinity(n) ? n : fallback;

        /// <summary>Null when the block is missing.</summary>
        public static LifeState Decode(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var l = new LifeState
            {
                Day = NonNeg(d, "day"),
                OutfitsBought = NonNeg(d, "outfitsBought"), Haircuts = NonNeg(d, "haircuts"),
                Meals = NonNeg(d, "meals"), BoostUntil = d.Double("boostUntil"), BoostScale = Math.Min(2, Math.Max(1, d.Double("boostScale", 1))),
                Sleeps = NonNeg(d, "sleeps"), HomeVisits = NonNeg(d, "homeVisits"),
                Workouts = NonNeg(d, "workouts"), BestWorkout = NonNeg(d, "bestWorkout"), LastWorkout = d.Double("lastWorkout", -1e9),
                NextNewsId = Math.Max(1, d.Int("nextNewsId", 1)), LastCityNewsDay = d.Int("cityNewsDay", -1),
            };
            // Clothes: only items the store sells, in palette colours.
            foreach (var key in Strings(d.Arr("owned")))
            {
                int slash = key.LastIndexOf('/');
                if (slash <= 0 || !int.TryParse(key.Substring(slash + 1), out int colour) || colour < 0 || colour >= Wardrobe.Colours) continue;
                if (Wardrobe.Find(key.Substring(0, slash)) == null) continue;
                l.Owned.Add(key);
            }
            if (d.Arr("outfit") is List<object> o && o.Count >= 11)
            {
                l.Worn = Wardrobe.Clean(new Outfit
                {
                    Top = ArrInt(o, 0), TopColour = ArrInt(o, 1), Jacket = ArrInt(o, 2) != 0, JacketKind = ArrInt(o, 3), JacketColour = ArrInt(o, 4),
                    Bottom = ArrInt(o, 5), BottomColour = ArrInt(o, 6), Shoes = ArrInt(o, 7), ShoeColour = ArrInt(o, 8), Hat = ArrInt(o, 9), HatColour = ArrInt(o, 10),
                });
                l.HasOutfit = true;
            }
            var xp = d.Arr("xp");
            for (int i = 0; i < LifeStats.Count; i++) l.Xp[i] = Math.Min(LifeStats.Thresholds[LifeStats.MaxLevel - 1], Math.Max(0, ArrDouble(xp, i, 0)));
            if (d.Obj("court") is Dictionary<string, object> c)
            {
                l.CourtDay = c.Int("day", -1); l.CourtDailyBest = NonNeg(c, "dailyBest"); l.CourtBest = NonNeg(c, "best");
                l.Baskets = NonNeg(c, "baskets"); l.Shots = NonNeg(c, "shots"); l.CourtPaidToday = Math.Min(Court.DailyCap, NonNeg(c, "paidToday"));
            }
            if (d.Obj("fish") is Dictionary<string, object> f)
            {
                foreach (var item in f.Arr("bag") ?? new List<object>())
                    if (item is Dictionary<string, object> b && Fishing.Find(b.Str("species")) is FishSpecies s && l.Bag.Count < Fishing.BagSize)
                        l.Bag.Add(new FishCatch(s.Id, Math.Min(s.MaxCm, Math.Max(s.MinCm, b.Double("size", s.MinCm)))));
                if (f.Obj("log") is Dictionary<string, object> log)
                    foreach (var kv in log)
                        if (Fishing.Find(kv.Key) is FishSpecies s && kv.Value is Dictionary<string, object> r)
                            l.FishLog[s.Id] = new FishRecord { Count = NonNeg(r, "count"), Best = Math.Min(s.MaxCm, Math.Max(0, r.Double("best"))) };
                l.FishSold = NonNeg(f, "sold"); l.FishEarned = NonNeg(f, "earned");
            }
            if (d.Obj("meet") is Dictionary<string, object> m)
            {
                l.MeetRep = NonNeg(m, "rep"); l.MeetBest = NonNeg(m, "best"); l.Meets = NonNeg(m, "meets");
                l.LastMeetDay = m.Int("lastNight", -1); l.MeetTonight = NonNeg(m, "tonight");
                var car = m.Str("bestCar");
                l.MeetBestCar = car != null && car.Length < 64 ? car : null;
            }
            if (d.Obj("events") is Dictionary<string, object> e)
            {
                var done = e.Arr("done");
                var last = e.Arr("last");
                for (int i = 0; i < StreetEvents.KindCount; i++) { l.EventsDone[i] = Math.Max(0, ArrInt(done, i)); l.EventLast[i] = ArrDouble(last, i, -1e9); }
                l.EventAny = e.Double("any", -1e9);
            }
            if (d.Obj("business") is Dictionary<string, object> b2)
            {
                l.MarketWeek = b2.Int("week", -1);
                l.Market = MarketFromRaw(b2.Str("market")) ?? MarketKind.Steady;
                int offer = b2.Int("offer", -1);
                l.Offer = offer >= 0 && offer < 4 ? offer : -1;
                l.OfferFor = PropertyIDExtensions.FromRaw(b2.Str("offerFor")) ?? PropertyID.TacoTruck;
                double price = b2.Double("priceChange");
                l.PriceChange = Math.Abs(price - BusinessWeek.PriceStep) < 1e-6 ? BusinessWeek.PriceStep : Math.Abs(price + BusinessWeek.PriceStep) < 1e-6 ? -BusinessWeek.PriceStep : 0;
                l.Helper = b2.Bool("helper"); l.Marketing = b2.Bool("marketing");
                l.DecisionFor = PropertyIDExtensions.FromRaw(b2.Str("decisionFor")) ?? PropertyID.TacoTruck;
                l.Decisions = NonNeg(b2, "decisions");
                foreach (var s in Strings(b2.Arr("lessons"))) if (Enum.TryParse<BusinessChoice>(s, out _)) l.Lessons.Add(s);
            }
            foreach (var item in d.Arr("news") ?? new List<object>())
            {
                if (!(item is Dictionary<string, object> n)) continue;
                var head = n.Str("headline");
                if (string.IsNullOrEmpty(head) || head.Length > 160) continue;
                var body = n.Str("body", "");
                l.News.Add(new NewsItem { Id = n.Int("id"), Time = n.Double("time"), Headline = head, Body = body.Length > 600 ? body.Substring(0, 600) : body, Tag = n.Str("tag", "city") });
                if (l.News.Count >= News.Keep) break;
            }
            foreach (var n in l.News) l.NextNewsId = Math.Max(l.NextNewsId, n.Id + 1);
            l.Reported = Strings(d.Arr("reported"), 200);
            l.Unlocks = Strings(d.Arr("unlocks"));
            return l;
        }

        /// <summary>
        /// A save from before round 6 (schema ≤ 3, or the Swift import): a fresh life block where the clothes the player
        /// has on are theirs, Driving and Stamina start from the career's distance driven and run (a fair head start, capped
        /// at level 2) and Strength from punches landed. The market week opens when the game next runs.
        /// </summary>
        public static void Migrate(PlayerProgress p)
        {
            var l = p.Life ??= new LifeState();
            if (p.Profile != null && !l.HasOutfit) Wardrobe.Seed(p);
            double cap = LifeStats.Thresholds[1];
            if (l.Xp[(int)LifeStat.Driving] <= 0) l.Xp[(int)LifeStat.Driving] = Math.Min(cap, p.Career.Driven / LifeStats.DrivePerXp);
            if (l.Xp[(int)LifeStat.Stamina] <= 0) l.Xp[(int)LifeStat.Stamina] = Math.Min(cap, p.Career.Run / LifeStats.RunPerXp);
            if (l.Xp[(int)LifeStat.Strength] <= 0) l.Xp[(int)LifeStat.Strength] = Math.Min(cap, p.Career.HitsLanded * 0.5);
        }
    }
}
