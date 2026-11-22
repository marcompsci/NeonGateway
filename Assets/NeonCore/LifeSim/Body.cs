using System;
using System.Collections.Generic;

namespace NeonCore
{
    // MARK: Food

    public readonly struct FoodItem
    {
        public readonly string Id, Name;
        public readonly int Price;
        /// <summary>Health restored (of `City.MaxHealth`).</summary>
        public readonly double Heal;
        /// <summary>A short sprint boost: seconds, and how much longer a sprint lasts meanwhile (1.3 = 30% longer).</summary>
        public readonly double BoostSeconds, BoostScale;

        public FoodItem(string id, string name, int price, double heal, double boostSeconds = 0, double boostScale = 1)
        {
            Id = id; Name = name; Price = price; Heal = heal; BoostSeconds = boostSeconds; BoostScale = boostScale;
        }
    }

    public sealed class FoodVendor
    {
        public readonly string Id, Name, Blurb;
        public readonly Vec2 At;
        public readonly IReadOnlyList<FoodItem> Menu;
        public FoodVendor(string id, string name, string blurb, Vec2 at, FoodItem[] menu) { Id = id; Name = name; Blurb = blurb; At = at; Menu = menu; }
    }

    /// <summary>
    /// Street food: three vendors whose food heals and can give a short sprint boost. Hunger-free by design: nothing goes
    /// wrong if you never eat; food only ever helps.
    /// </summary>
    public static class Food
    {
        public static readonly IReadOnlyList<FoodVendor> Vendors = new[]
        {
            new FoodVendor("tacos", "Tacoluna Truck", "Grilled to order on the corner of Aurora Plaza.", LifeSpots.P(44.5, 35.4), new[]
            {
                new FoodItem("asada", "Carne asada tacos", 18, 25),
                new FoodItem("burrito", "Bean & rice burrito", 30, 45, 20, 1.25),
                new FoodItem("elote", "Street corn", 12, 15),
            }),
            new FoodVendor("coffee", "Driftbean Coffee Cart", "Cold brew and buns for the early shift.", LifeSpots.P(60.5, 35.4), new[]
            {
                new FoodItem("coldbrew", "Cold brew", 14, 10, 45, 1.4),
                new FoodItem("latte", "Oat latte", 16, 12, 40, 1.35),
                new FoodItem("bun", "Breakfast bun", 20, 30),
            }),
            new FoodVendor("smoothie", "Mango Tide Smoothies", "Fresh fruit at the top of the boardwalk.", LifeSpots.P(102.5, 51.5), new[]
            {
                new FoodItem("mango", "Mango-lime smoothie", 22, 35, 30, 1.3),
                new FoodItem("bowl", "Green power bowl", 28, 50, 25, 1.2),
                new FoodItem("coconut", "Coconut water", 10, 20),
            }),
        };

        public static FoodVendor Vendor(string id)
        {
            foreach (var v in Vendors) if (v.Id == id) return v;
            return null;
        }

        public static FoodItem? Item(FoodVendor v, string id)
        {
            if (v == null) return null;
            foreach (var i in v.Menu) if (i.Id == id) return i;
            return null;
        }

        public enum Refusal { NoSuchItem, NotEnoughCredits }

        public static string Message(this Refusal r) => r == Refusal.NotEnoughCredits ? "Not enough cash for that." : "Not on the menu.";

        /// <summary>Buys and eats: health back (to the maximum), the sprint boost on (the bigger boost wins; time restarts).</summary>
        public static Refusal? Eat(PlayerProgress p, City city, string vendorId, string itemId, double now)
        {
            var v = Vendor(vendorId);
            if (!(Item(v, itemId) is FoodItem item)) return Refusal.NoSuchItem;
            if (p.Credits < item.Price) return Refusal.NotEnoughCredits;
            p.Credits -= item.Price;
            p.Books.Record(-item.Price, LedgerCategory.Lifestyle, $"{v.Name}: {item.Name.ToLowerInvariant()}", now);
            var life = p.Life;
            life.Meals++;
            city?.SetHealth(city.Health + item.Heal);
            if (item.BoostSeconds > 0)
            {
                bool running = life.BoostUntil > now;
                life.BoostScale = running ? Math.Max(life.BoostScale, item.BoostScale) : item.BoostScale;
                life.BoostUntil = now + item.BoostSeconds;
            }
            return null;
        }

        /// <summary>The food boost on sprint time right now (1 = none).</summary>
        public static double Boost(LifeState life, double now) => life.BoostUntil > now ? Math.Max(1, life.BoostScale) : 1;
    }

    // MARK: Player stats

    public enum LifeStat { Stamina, Strength, Driving, Riding }

    /// <summary>
    /// Four stats that grow with use, each worth a small, capped bonus: Stamina (sprint time), Strength (punch power),
    /// Driving (car grip) and Riding (bike grip). Levels 0-5.
    /// </summary>
    public static class LifeStats
    {
        public const int Count = 4, MaxLevel = 5;
        public static readonly LifeStat[] AllCases = { LifeStat.Stamina, LifeStat.Strength, LifeStat.Driving, LifeStat.Riding };
        /// <summary>XP needed for levels 1...5.</summary>
        public static readonly double[] Thresholds = { 60, 160, 320, 560, 900 };
        /// <summary>Bonus per level: +6% sprint time, +6% punch power, +2% car grip, +3% bike grip.</summary>
        public static readonly double[] PerLevel = { 0.06, 0.06, 0.02, 0.03 };
        /// <summary>Points driven (or ridden, or run) per XP point.</summary>
        public const double DrivePerXp = 800, RidePerXp = 600, RunPerXp = 1000;
        public const double XpPerHit = 3;
        /// <summary>At most this much Strength XP from punches per 60 s of play.</summary>
        public const double HitXpPerMinute = 15;

        public static string Name(this LifeStat s) => s.ToString();

        public static double XpOf(LifeState life, LifeStat s) => life.Xp[(int)s];

        public static int Level(LifeState life, LifeStat s)
        {
            double xp = life.Xp[(int)s];
            int level = 0;
            while (level < MaxLevel && xp >= Thresholds[level]) level++;
            return level;
        }

        /// <summary>XP into the current level and needed for the next (null at the top).</summary>
        public static (double into, double need)? Next(LifeState life, LifeStat s)
        {
            int l = Level(life, s);
            if (l >= MaxLevel) return null;
            double from = l == 0 ? 0 : Thresholds[l - 1];
            return (life.Xp[(int)s] - from, Thresholds[l] - from);
        }

        /// <summary>Adds XP (capped at the top level). Returns true if it levelled up.</summary>
        public static bool Add(LifeState life, LifeStat s, double xp)
        {
            if (!(xp > 0)) return false;
            int before = Level(life, s);
            life.Xp[(int)s] = Math.Min(Thresholds[MaxLevel - 1], life.Xp[(int)s] + xp);
            return Level(life, s) > before;
        }

        /// <summary>The bonus (0.06 = 6%) this stat gives now.</summary>
        public static double Bonus(LifeState life, LifeStat s) => Level(life, s) * PerLevel[(int)s];

        public static string Explain(LifeStat s)
        {
            switch (s)
            {
                case LifeStat.Stamina: return "How long you can sprint. +6% sprint time a level (up to +30%). Grows when you run and train at the beach gym.";
                case LifeStat.Strength: return "How hard your punches land, so people go down sooner. +6% a level (up to +30%). Grows with gym sessions and fights.";
                case LifeStat.Driving: return "How well cars grip in corners. +2% grip a level (up to +10%). Grows with every kilometre you drive.";
                default: return "How steady bikes and scooters are when you lean into a turn. +3% grip a level (up to +15%). Grows as you ride.";
            }
        }

        /// <summary>How much longer a sprint lasts now: the Stamina stat times any food boost.</summary>
        public static double SprintScale(LifeState life, double now) => (1 + Bonus(life, LifeStat.Stamina)) * Food.Boost(life, now);

        /// <summary>
        /// Makes a sprint last `scale` times longer: after a step that spent `before - city.Stamina`, gives back the share
        /// a longer tank wouldn't have spent. Allocation-free.
        /// </summary>
        public static void RefundStamina(City city, double before, double scale)
        {
            if (!(scale > 1) || city.Stamina >= before) return;
            double spent = before - city.Stamina;
            city.Stamina = Math.Min(1, city.Stamina + spent * (1 - 1 / scale));
        }

        /// <summary>Punch power with the Strength bonus (City.PunchPower).</summary>
        public static double PunchPower(LifeState life) => 1 + Bonus(life, LifeStat.Strength);

        /// <summary>
        /// A vehicle's spec with the Driving (cars) or Riding (bikes and scooters) bonus: sideways slip dies away faster.
        /// `LateralRetention` r becomes r^(1 + bonus); the drift retention is left alone so drifting feels the same.
        /// </summary>
        public static VehicleSpec Tune(VehicleSpec spec, LifeState life, bool bike)
        {
            double bonus = Bonus(life, bike ? LifeStat.Riding : LifeStat.Driving);
            if (bonus <= 0) return spec;
            spec.LateralRetention = Math.Pow(spec.LateralRetention, 1 + bonus);
            return spec;
        }
    }

    // MARK: The beach gym

    public enum Exercise { PullUps, BoxJumps, Circuit }

    /// <summary>
    /// A tap-in-rhythm workout: 16 beats; tap on each. Perfect within 0.07 s, good within 0.15 s, otherwise a miss.
    /// The result is XP for Strength and/or Stamina (capped; a second session within two minutes earns half).
    /// </summary>
    public sealed class Workout
    {
        public const int Beats = 16;
        public const double Lead = 1.2, PerfectWindow = 0.07, GoodWindow = 0.15, LateWindow = 0.25;
        public const double MaxXp = 45, MinXp = 12, RestSeconds = 120;

        public enum Judge { None, Perfect, Good, Miss }

        public readonly Exercise Kind;
        public readonly double Interval;
        public double Time { get; private set; }
        public int Perfect { get; private set; }
        public int Good { get; private set; }
        public int Missed { get; private set; }
        public int Combo { get; private set; }
        public int BestCombo { get; private set; }
        public Judge Last { get; private set; }
        readonly Judge[] judged = new Judge[Beats];

        public Workout(Exercise kind)
        {
            Kind = kind;
            Interval = kind == Exercise.PullUps ? 0.75 : kind == Exercise.BoxJumps ? 0.6 : 0.68;
        }

        public static string Label(Exercise e) => e == Exercise.PullUps ? "Pull-up bar" : e == Exercise.BoxJumps ? "Box jumps" : "Full circuit";
        public static string Detail(Exercise e) => e == Exercise.PullUps ? "Mostly Strength." : e == Exercise.BoxJumps ? "Mostly Stamina." : "A bit of both.";

        public double BeatTime(int i) => Lead + i * Interval;
        public int Judged => Perfect + Good + Missed;
        public bool Done => Judged >= Beats;
        public Judge BeatJudge(int i) => judged[i];

        /// <summary>The next beat not judged yet (Beats when done).</summary>
        public int NextBeat
        {
            get
            {
                for (int i = 0; i < Beats; i++) if (judged[i] == Judge.None) return i;
                return Beats;
            }
        }

        /// <summary>Moves the clock; beats left too long are misses.</summary>
        public void Advance(double dt)
        {
            Time += Math.Max(0, dt);
            for (int i = 0; i < Beats; i++)
                if (judged[i] == Judge.None && Time > BeatTime(i) + LateWindow) Mark(i, Judge.Miss);
        }

        /// <summary>A tap now: judged against the nearest open beat. A tap with no beat near breaks the combo.</summary>
        public Judge Tap()
        {
            int best = -1;
            double bestGap = double.MaxValue;
            for (int i = 0; i < Beats; i++)
            {
                if (judged[i] != Judge.None) continue;
                double gap = Math.Abs(Time - BeatTime(i));
                if (gap < bestGap) { bestGap = gap; best = i; }
            }
            if (best < 0 || bestGap > LateWindow) { Combo = 0; Last = Judge.None; return Judge.None; }
            var j = bestGap <= PerfectWindow ? Judge.Perfect : bestGap <= GoodWindow ? Judge.Good : Judge.Miss;
            Mark(best, j);
            return j;
        }

        void Mark(int i, Judge j)
        {
            judged[i] = j;
            Last = j;
            if (j == Judge.Perfect) Perfect++;
            else if (j == Judge.Good) Good++;
            else Missed++;
            Combo = j == Judge.Miss ? 0 : Combo + 1;
            BestCombo = Math.Max(BestCombo, Combo);
        }

        /// <summary>0...1: perfects count fully, goods 60%.</summary>
        public double Accuracy => (Perfect + Good * 0.6) / Beats;

        public int Score => Perfect * 3 + Good * 2 + BestCombo;

        /// <summary>XP the session is worth before splitting between the stats.</summary>
        public double Xp(double sinceLast) => (MinXp + (MaxXp - MinXp) * Accuracy) * (sinceLast < RestSeconds ? 0.5 : 1);

        /// <summary>Files a finished session: XP into the stats, the best score. Returns (strength, stamina) XP given.</summary>
        public (double strength, double stamina) Finish(LifeState life, double now)
        {
            double xp = Xp(now - life.LastWorkout);
            double str = Kind == Exercise.PullUps ? xp : Kind == Exercise.BoxJumps ? xp * 0.35 : xp * 0.65;
            double sta = Kind == Exercise.BoxJumps ? xp : Kind == Exercise.PullUps ? xp * 0.35 : xp * 0.65;
            LifeStats.Add(life, LifeStat.Strength, str);
            LifeStats.Add(life, LifeStat.Stamina, sta);
            life.Workouts++;
            life.BestWorkout = Math.Max(life.BestWorkout, Score);
            life.LastWorkout = now;
            return (str, sta);
        }
    }
}
