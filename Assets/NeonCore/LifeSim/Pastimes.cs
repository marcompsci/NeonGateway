using System;
using System.Collections.Generic;

namespace NeonCore
{
    // MARK: The street court

    public enum ShotKind { FreeThrow, Three }

    /// <summary>
    /// The Ember Hill half-court: a timing meter swings up and down; let go in the green to score. Free throws (1 point)
    /// have a wide green, threes (3 points) a narrow one. A round is ten shots; the day's best and the all-time best are
    /// kept, and small prizes are paid (capped per day).
    /// </summary>
    public static class Court
    {
        public const int ShotsPerRound = 10;
        /// <summary>Where the green is on the meter, and its half-width per shot.</summary>
        public const double Sweet = 0.82;
        public static double HalfGreen(ShotKind k) => k == ShotKind.FreeThrow ? 0.075 : 0.045;
        /// <summary>Within this of the green it hits the rim and stays out.</summary>
        public const double RimBand = 0.06;
        /// <summary>Seconds for the meter to go up and back down.</summary>
        public static double Period(ShotKind k) => k == ShotKind.FreeThrow ? 1.7 : 1.3;
        public static int Points(ShotKind k) => k == ShotKind.FreeThrow ? 1 : 3;
        public const int CreditsPerPoint = 3, DailyCap = 120, DailyBestBonus = 40;

        public enum Result { Swish, Make, Rim, Miss }

        /// <summary>The meter, 0...1, `t` seconds into a shot (a triangle wave starting at 0).</summary>
        public static double Meter(ShotKind k, double t)
        {
            double p = Period(k);
            double x = ((t % p) + p) % p / p;
            return x < 0.5 ? x * 2 : 2 - x * 2;
        }

        public static Result Judge(ShotKind k, double meter)
        {
            double gap = Math.Abs(meter - Sweet), half = HalfGreen(k);
            if (gap <= half * 0.35) return Result.Swish;
            if (gap <= half) return Result.Make;
            if (gap <= half + RimBand) return Result.Rim;
            return Result.Miss;
        }

        public static bool Scores(Result r) => r == Result.Swish || r == Result.Make;

        /// <summary>
        /// Files a finished round (its points and baskets): today's best, the record, the prize (points × 3, at most 120 a
        /// day, plus 40 for a new daily best above zero). Returns the credits paid.
        /// </summary>
        public static int Record(PlayerProgress p, int day, int points, int baskets, int shots, double now)
        {
            var life = p.Life;
            if (life.CourtDay != day) { life.CourtDay = day; life.CourtDailyBest = 0; life.CourtPaidToday = 0; }
            bool dailyBest = points > life.CourtDailyBest;
            if (dailyBest) life.CourtDailyBest = points;
            life.CourtBest = Math.Max(life.CourtBest, points);
            life.Baskets += Math.Max(0, baskets);
            life.Shots += Math.Max(0, shots);
            int prize = points * CreditsPerPoint + (dailyBest && points > 0 ? DailyBestBonus : 0);
            prize = Math.Max(0, Math.Min(prize, DailyCap - life.CourtPaidToday));
            if (prize > 0)
            {
                life.CourtPaidToday += prize;
                p.Earn(prize, LedgerCategory.Prizes, $"Half-court round: {points} pts", now);
            }
            return prize;
        }
    }

    /// <summary>A round at the court in progress: pick a shot, release on the meter, ten shots.</summary>
    public sealed class ShootAround
    {
        public ShotKind Kind = ShotKind.FreeThrow;
        public int Taken { get; private set; }
        public int Made { get; private set; }
        public int Points { get; private set; }
        public Court.Result? Last { get; private set; }
        public double LastMeter { get; private set; }
        public double T;
        public bool Done => Taken >= Court.ShotsPerRound;
        public double Meter => Court.Meter(Kind, T);

        public void Advance(double dt) => T += Math.Max(0, dt);

        /// <summary>Lets go now.</summary>
        public Court.Result Release() => ReleaseAt(Meter);

        public Court.Result ReleaseAt(double meter)
        {
            if (Done) return Court.Result.Miss;
            var r = Court.Judge(Kind, meter);
            LastMeter = meter;
            Last = r;
            Taken++;
            if (Court.Scores(r)) { Made++; Points += Court.Points(Kind); }
            T = 0;
            return r;
        }
    }

    // MARK: Pier fishing

    public readonly struct FishSpecies
    {
        public readonly string Id, Name, Blurb;
        public readonly double MinCm, MaxCm, PerCm;
        /// <summary>How often it bites (relative), and at night.</summary>
        public readonly double Weight, NightWeight;
        /// <summary>0...1: how hard it fights (the reel green narrows, the marker speeds up).</summary>
        public readonly double Fight;

        public FishSpecies(string id, string name, double min, double max, double perCm, double weight, double night, double fight, string blurb)
        {
            Id = id; Name = name; MinCm = min; MaxCm = max; PerCm = perCm; Weight = weight; NightWeight = night; Fight = fight; Blurb = blurb;
        }
    }

    /// <summary>Sundial Pier fishing: species, prices at the bait shop, the catch log.</summary>
    public static class Fishing
    {
        public const string ShopName = "Saltline Bait & Tackle";
        public const int BagSize = 10;

        public static readonly IReadOnlyList<FishSpecies> Species = new[]
        {
            new FishSpecies("perch", "Aurora perch", 16, 32, 2, 40, 30, 0.1, "Silver and quick. Every pier kid's first fish."),
            new FishSpecies("mackerel", "Neon mackerel", 24, 44, 3, 30, 22, 0.35, "Blue-green stripes that shine under the pier lights."),
            new FishSpecies("snapper", "Glasseye snapper", 30, 60, 4, 18, 18, 0.55, "Big eyes, bigger appetite."),
            new FishSpecies("halibut", "Sundial halibut", 50, 110, 5, 8, 10, 0.8, "A flat giant that hugs the sand. Hold on."),
            new FishSpecies("lantern", "Harbor lanternfish", 10, 20, 14, 2, 14, 0.45, "Glows faintly. Mostly bites after dark."),
        };

        public static FishSpecies? Find(string id)
        {
            foreach (var s in Species) if (s.Id == id) return s;
            return null;
        }

        /// <summary>What the bait shop pays for one fish.</summary>
        public static int Price(FishCatch c) => Find(c.Species) is FishSpecies s ? (int)Math.Round(c.Size * s.PerCm, MidpointRounding.AwayFromZero) : 0;

        public static int BagValue(LifeState life)
        {
            int sum = 0;
            foreach (var c in life.Bag) sum += Price(c);
            return sum;
        }

        /// <summary>Picks what bites and how big it is.</summary>
        public static FishCatch Roll(ref SplitMix64 rng, bool night)
        {
            double total = 0;
            foreach (var s in Species) total += night ? s.NightWeight : s.Weight;
            double r = LifeRandom.Unit(ref rng) * total;
            var pick = Species[0];
            foreach (var s in Species)
            {
                r -= night ? s.NightWeight : s.Weight;
                if (r < 0) { pick = s; break; }
            }
            // Smaller ones are commoner: square the roll.
            double u = LifeRandom.Unit(ref rng);
            double size = pick.MinCm + (pick.MaxCm - pick.MinCm) * u * u;
            return new FishCatch(pick.Id, Math.Round(size, 1, MidpointRounding.AwayFromZero));
        }

        /// <summary>A landed fish: into the bag (the smallest goes back if it's full) and the catch log. True for a record.</summary>
        public static bool Land(LifeState life, FishCatch c)
        {
            life.FishLog.TryGetValue(c.Species, out var rec);
            bool record = c.Size > rec.Best;
            rec.Count++;
            rec.Best = Math.Max(rec.Best, c.Size);
            life.FishLog[c.Species] = rec;
            if (life.Bag.Count >= BagSize)
            {
                int smallest = 0;
                for (int i = 1; i < life.Bag.Count; i++) if (Price(life.Bag[i]) < Price(life.Bag[smallest])) smallest = i;
                if (Price(life.Bag[smallest]) >= Price(c)) return record;
                life.Bag.RemoveAt(smallest);
            }
            life.Bag.Add(c);
            return record;
        }

        /// <summary>Sells the whole bag at the bait shop. Returns the credits.</summary>
        public static int SellAll(PlayerProgress p, double now)
        {
            var life = p.Life;
            if (life.Bag.Count == 0) return 0;
            int value = BagValue(life);
            int n = life.Bag.Count;
            life.Bag.Clear();
            life.FishSold += n;
            life.FishEarned += value;
            p.Earn(value, LedgerCategory.SideHustle, $"{ShopName}: {n} fish", now);
            return value;
        }

        public static int Caught(LifeState life)
        {
            int n = 0;
            foreach (var kv in life.FishLog) n += kv.Value.Count;
            return n;
        }
    }

    /// <summary>
    /// One cast: cast out, wait for a bite, tap to hook it inside the bite window, then reel: tap while the moving
    /// marker is in the green. Three good taps land it; three misses and it gets away.
    /// </summary>
    public sealed class FishingSession
    {
        public enum Stage { Idle, Casting, Waiting, Bite, Reeling, Landed, Lost }

        public const double CastSeconds = 0.8, BiteWindow = 1.1, MinWait = 2.0, MaxWait = 6.0;
        public const int HitsToLand = 3, MissesToLose = 3;

        public Stage Now { get; private set; } = Stage.Idle;
        public FishCatch Fish { get; private set; }
        public int Hits { get; private set; }
        public int Misses { get; private set; }
        public double Clock { get; private set; }
        double wait;
        SplitMix64 rng;
        readonly bool night;

        public FishingSession(ulong seed, bool night)
        {
            rng = new SplitMix64(seed);
            this.night = night;
        }

        public FishSpecies Species => Fishing.Find(Fish.Species) ?? Fishing.Species[0];

        public void Cast()
        {
            if (Now == Stage.Casting || Now == Stage.Waiting || Now == Stage.Bite || Now == Stage.Reeling) return;
            Now = Stage.Casting;
            Clock = 0;
            Hits = Misses = 0;
            wait = MinWait + (MaxWait - MinWait) * LifeRandom.Unit(ref rng);
            Fish = Fishing.Roll(ref rng, night);
        }

        /// <summary>Half-width of the reel green (narrower for a fighter and a big one).</summary>
        public double Green => 0.2 - 0.09 * Species.Fight - 0.03 * Math.Min(1, (Fish.Size - Species.MinCm) / Math.Max(1, Species.MaxCm - Species.MinCm));

        /// <summary>The reel marker, 0...1 (a sine sweep; faster for a fighter).</summary>
        public double Marker => 0.5 + 0.5 * Math.Sin(Clock * (2.4 + 2.2 * Species.Fight));

        public bool InGreen => Math.Abs(Marker - 0.5) <= Green;

        public void Step(double dt)
        {
            Clock += Math.Max(0, dt);
            switch (Now)
            {
                case Stage.Casting:
                    if (Clock >= CastSeconds) { Now = Stage.Waiting; Clock = 0; }
                    break;
                case Stage.Waiting:
                    if (Clock >= wait) { Now = Stage.Bite; Clock = 0; }
                    break;
                case Stage.Bite:
                    if (Clock > BiteWindow) { Now = Stage.Lost; Clock = 0; }
                    break;
            }
        }

        /// <summary>The tap: hooks a bite, or reels. True when the tap counted.</summary>
        public bool Tap()
        {
            switch (Now)
            {
                case Stage.Bite:
                    Now = Stage.Reeling;
                    Clock = 0;
                    return true;
                case Stage.Reeling:
                    if (InGreen) Hits++; else Misses++;
                    if (Hits >= HitsToLand) Now = Stage.Landed;
                    else if (Misses >= MissesToLose) Now = Stage.Lost;
                    return Now != Stage.Lost;
                case Stage.Waiting:
                    // Too early: the bait comes back; cast again.
                    Now = Stage.Lost;
                    return false;
                default:
                    return false;
            }
        }

        public bool Finished => Now == Stage.Landed || Now == Stage.Lost;
    }
}
