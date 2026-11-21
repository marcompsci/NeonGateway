using System;
using System.Collections.Generic;

namespace NeonCore
{
    // Port of Swift `CareerStats` (Economy/Properties.swift) and `BankAccount` / `Bank` (Economy/League.swift),
    // plus the Unity build's personal records (top speed, longest drift and the new shops' counters).

    /// <summary>Lifetime totals the trophies and the Records app read. Distances are sim points (12.8 = 1 m).</summary>
    public sealed class CareerStats
    {
        // Swift fields.
        public double Driven;
        public double Run;
        public int HitsLanded;
        public int Tickets;
        public int Photos;
        // Unity records.
        /// <summary>Fastest the player has driven, points per second.</summary>
        public double TopSpeed;
        /// <summary>Longest unbroken slide, seconds.</summary>
        public double LongestDrift;
        public int Wrecks;
        public int Repairs;
        public int CarsBought;
        public int UpgradesBought;

        public CareerStats Clone() => (CareerStats)MemberwiseClone();

        /// <summary>Files a top speed / drift if it beats the record. True when either is a new record.</summary>
        public bool Note(double speed, double driftSeconds)
        {
            bool better = false;
            if (speed > TopSpeed + 1e-9) { TopSpeed = speed; better = true; }
            if (driftSeconds > LongestDrift + 1e-9) { LongestDrift = driftSeconds; better = true; }
            return better;
        }
    }

    /// <summary>The Records app: plain-words lines from the career and the save.</summary>
    public static class Records
    {
        public const double PointsPerMetre = 12.8;

        public static List<(string label, string value)> Lines(PlayerProgress p, bool mph = false)
        {
            var c = p.Career;
            double topMs = c.TopSpeed / PointsPerMetre;
            string top = mph ? $"{Math.Round(topMs * 2.23694):0} mph" : $"{Math.Round(topMs * 3.6):0} km/h";
            var lines = new List<(string, string)>
            {
                ("Top speed", c.TopSpeed > 0 ? top : "—"),
                ("Longest drift", c.LongestDrift > 0 ? $"{c.LongestDrift:0.0} s" : "—"),
                ("Driven", $"{c.Driven / PointsPerMetre / 1000:0.0} km"),
                ("Run on foot", $"{c.Run / PointsPerMetre:N0} m"),
                ("Jobs finished", p.CompletedJobs.ToString("N0")),
                ("Best escape streak", p.BestEscapeStreak.ToString("N0")),
                ("Street Challenge golds", p.Challenge.Golds.ToString("N0")),
                ("Wrecks", c.Wrecks.ToString("N0")),
                ("Repairs", c.Repairs.ToString("N0")),
                ("Cars bought", c.CarsBought.ToString("N0")),
                ("Photos taken", c.Photos.ToString("N0")),
                ("Tickets paid", c.Tickets.ToString("N0")),
                ("Net worth", "¢" + p.NetWorth.ToString("N0")),
            };
            return lines;
        }
    }

    /// <summary>Harbor Savings (Swift `BankAccount`).</summary>
    public sealed class BankAccount
    {
        public int Balance;
        /// <summary>The last day (`Bank.Day`) interest was worked out, or −1 before the first deposit.</summary>
        public int LastInterestDay = -1;
        public int InterestEarned;

        public BankAccount Clone() => (BankAccount)MemberwiseClone();
    }

    /// <summary>
    /// Port of Swift `Bank`: money parked here earns 1% a day, compounded, on up to 25,000, for at most 30 days
    /// away. Days are whole local calendar days (Swift `GameClock.day`), passed in so the rules stay testable.
    /// </summary>
    public static class Bank
    {
        public const double DailyRate = 0.01;
        public const int InterestCap = 25_000;
        public const int MaxCatchUpDays = 30;

        public enum RefusalKind { BadAmount, NotEnoughCash, NotEnoughSaved }

        public readonly struct Refusal : IEquatable<Refusal>
        {
            public readonly RefusalKind Kind;
            public readonly int Needed;
            public Refusal(RefusalKind kind, int needed = 0) { Kind = kind; Needed = needed; }
            public bool Equals(Refusal o) => Kind == o.Kind && Needed == o.Needed;
            public override bool Equals(object obj) => obj is Refusal o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(Kind, Needed);
            public override string ToString() => $"{Kind}({Needed})";
        }

        /// <summary>Swift `GameClock.day`: whole days since 1 Jan 1970 in local time.</summary>
        public static int Day(DateTime utc, TimeSpan offset)
        {
            double local = (utc.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds + offset.TotalSeconds;
            return (int)Math.Floor(local / 86_400);
        }

        /// <summary>Adds interest for every whole day since it was last worked out. Returns the interest paid.</summary>
        public static int Accrue(PlayerProgress p, int today, double now = 0)
        {
            var bank = p.Bank;
            if (bank.LastInterestDay < 0) { bank.LastInterestDay = today; return 0; }
            int days = Math.Min(MaxCatchUpDays, Math.Max(0, today - bank.LastInterestDay));
            bank.LastInterestDay = Math.Max(bank.LastInterestDay, today);
            int paid = 0;
            for (int i = 0; i < days; i++)
            {
                int interest = (int)Math.Floor(Math.Min(bank.Balance, InterestCap) * DailyRate);
                if (interest <= 0) break;
                bank.Balance += interest;
                paid += interest;
            }
            if (paid > 0)
            {
                bank.InterestEarned += paid;
                p.Books.Record(paid, LedgerCategory.Interest, days == 1 ? "Interest, 1 day" : $"Interest, {days} days", now);
            }
            return paid;
        }

        /// <summary>Moves cash into savings. Not income or spending, so the books don't change.</summary>
        public static Refusal? Deposit(int amount, PlayerProgress p, int today, double now = 0)
        {
            if (amount <= 0) return new Refusal(RefusalKind.BadAmount);
            if (p.Credits < amount) return new Refusal(RefusalKind.NotEnoughCash, amount - p.Credits);
            Accrue(p, today, now);
            p.Credits -= amount;
            p.Bank.Balance += amount;
            return null;
        }

        public static Refusal? Withdraw(int amount, PlayerProgress p, int today, double now = 0)
        {
            if (amount <= 0) return new Refusal(RefusalKind.BadAmount);
            Accrue(p, today, now);
            if (p.Bank.Balance < amount) return new Refusal(RefusalKind.NotEnoughSaved, amount - p.Bank.Balance);
            p.Bank.Balance -= amount;
            p.Credits += amount;
            return null;
        }

        /// <summary>What a balance grows to after `days` days of interest.</summary>
        public static int Projected(int balance, int days)
        {
            int b = balance;
            for (int i = 0; i < Math.Max(0, days); i++) b += (int)Math.Floor(Math.Min(b, InterestCap) * DailyRate);
            return b;
        }
    }
}
