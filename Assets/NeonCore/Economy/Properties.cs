using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Port of Swift Economy/Properties.swift (businesses). One change for the Unity build: tills fill over
    /// play time, not the wall clock. A "business hour" is `SecondsPerHour` seconds of play (one minute), so
    /// the numbers on the cards (per hour, payback in hours) are the Swift ones and stay easy to read.
    /// </summary>
    public enum PropertyID { TacoTruck, CarWash, Laundromat, PrintShop, Arcade }

    public sealed class PropertySpec
    {
        public readonly PropertyID Id;
        public readonly string Name;
        public readonly string Blurb;
        public readonly int Price;
        /// <summary>What customers pay per hour at level 1.</summary>
        public readonly int RevenuePerHour;
        /// <summary>Share of revenue that goes on supplies, wages and rent.</summary>
        public readonly double CostShare;
        public readonly int RequiredRepLevel;

        public PropertySpec(PropertyID id, string name, string blurb, int price, int revenuePerHour, double costShare, int rep)
        {
            Id = id; Name = name; Blurb = blurb; Price = price; RevenuePerHour = revenuePerHour; CostShare = costShare; RequiredRepLevel = rep;
        }

        public double ProfitPerHour => RevenuePerHour * (1 - CostShare);
    }

    public static class PropertyIDExtensions
    {
        public static readonly PropertyID[] AllCases = (PropertyID[])Enum.GetValues(typeof(PropertyID));

        static readonly Dictionary<PropertyID, PropertySpec> Specs = new Dictionary<PropertyID, PropertySpec>
        {
            [PropertyID.TacoTruck] = new PropertySpec(PropertyID.TacoTruck, "Taco truck", "Cheap to start, small margins: ingredients eat almost half.", 1_500, 120, 0.45, 0),
            [PropertyID.CarWash] = new PropertySpec(PropertyID.CarWash, "Suds car wash", "Water and soap are cheap; the machines do the hard work.", 4_000, 260, 0.35, 1),
            [PropertyID.Laundromat] = new PropertySpec(PropertyID.Laundromat, "Spin City laundromat", "Steady customers every day. Rent and power are the big costs.", 7_500, 420, 0.40, 2),
            [PropertyID.PrintShop] = new PropertySpec(PropertyID.PrintShop, "Inkwell print shop", "Flyers, posters, menus. High margins once the press is paid for.", 12_000, 640, 0.30, 3),
            [PropertyID.Arcade] = new PropertySpec(PropertyID.Arcade, "Pixel Pier Arcade", "The big one on the Sundial boardwalk: lots of customers, staff on every shift.", 20_000, 1_000, 0.35, 4),
        };

        public static PropertySpec Spec(this PropertyID id) => Specs[id];

        public static string RawValue(this PropertyID id)
        {
            var s = id.ToString();
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        public static PropertyID? FromRaw(string raw)
        {
            foreach (var p in AllCases) if (p.RawValue() == raw) return p;
            return null;
        }
    }

    public sealed class OwnedProperty
    {
        public PropertyID Kind;
        /// <summary>1...3.</summary>
        public int Level = 1;
        /// <summary>Play-time seconds when the till was last emptied.</summary>
        public double LastCollected;
        /// <summary>Spent on it so far (purchase plus upgrades).</summary>
        public int Invested;
        public int LifetimeProfit;

        public OwnedProperty Clone() => (OwnedProperty)MemberwiseClone();
    }

    public static class Properties
    {
        /// <summary>Play-time seconds in one business hour.</summary>
        public const double SecondsPerHour = 60.0;
        public const int MaxLevel = 3;
        public static readonly double[] LevelRevenue = { 1.0, 1.6, 2.4 };
        /// <summary>Hours of takings the till holds at level 1, 2, 3.</summary>
        public static readonly double[] TillHours = { 8.0, 10.0, 12.0 };
        public const double ResaleShare = 0.6;

        public enum RefusalKind { NotEnoughCredits, AlreadyOwned, NotOwned, MaxLevel, Locked, NothingToCollect }

        public readonly struct Refusal : IEquatable<Refusal>
        {
            public readonly RefusalKind Kind;
            /// <summary>NotEnoughCredits: credits still needed. Locked: the rep level needed.</summary>
            public readonly int Amount;
            public Refusal(RefusalKind kind, int amount = 0) { Kind = kind; Amount = amount; }
            public bool Equals(Refusal o) => Kind == o.Kind && Amount == o.Amount;
            public override bool Equals(object obj) => obj is Refusal o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(Kind, Amount);
            public override string ToString() => $"{Kind}({Amount})";

            public string Message()
            {
                switch (Kind)
                {
                    case RefusalKind.NotEnoughCredits: return $"You need {Amount} more credits.";
                    case RefusalKind.AlreadyOwned: return "You already own it.";
                    case RefusalKind.NotOwned: return "Buy it first.";
                    case RefusalKind.MaxLevel: return "It's fully upgraded.";
                    case RefusalKind.Locked: return $"Reach rep level {Amount} first.";
                    default: return "Nothing in the till yet.";
                }
            }
        }

        public struct Till
        {
            public int Revenue, Costs;
            public double Hours;
            public bool IsFull;
            public int Profit => Revenue - Costs;
        }

        public static OwnedProperty Owned(PropertyID id, PlayerProgress p)
        {
            foreach (var o in p.Properties) if (o.Kind == id) return o;
            return null;
        }

        public static int? UpgradePrice(OwnedProperty property)
        {
            if (property.Level >= MaxLevel) return null;
            double price = property.Kind.Spec().Price;
            return (int)(price * (property.Level == 1 ? 0.6 : 1.0));
        }

        public static double ProfitPerHour(PropertyID id, int level, int hustle = 0) =>
            id.Spec().ProfitPerHour * LevelRevenue[Math.Min(Math.Max(level, 1), MaxLevel) - 1] * Skills.HustleMultiplier(hustle);

        /// <summary>Hours of profit it takes to earn back what was paid (the payback period).</summary>
        public static double PaybackHours(PropertyID id) => id.Spec().Price / id.Spec().ProfitPerHour;

        public static Till TillOf(OwnedProperty property, int hustle, double now)
        {
            var spec = property.Kind.Spec();
            int li = Math.Min(Math.Max(property.Level, 1), MaxLevel) - 1;
            double cap = TillHours[li];
            double elapsed = Math.Max(0, now - property.LastCollected) / SecondsPerHour;
            double hours = Math.Min(cap, elapsed);
            int revenue = (int)Math.Floor(spec.RevenuePerHour * LevelRevenue[li] * Skills.HustleMultiplier(hustle) * hours);
            int costs = (int)Math.Round(revenue * spec.CostShare, MidpointRounding.AwayFromZero);
            return new Till { Revenue = revenue, Costs = costs, Hours = hours, IsFull = elapsed >= cap };
        }

        public static int ResaleValue(OwnedProperty property) =>
            (int)Math.Round(property.Invested * ResaleShare, MidpointRounding.AwayFromZero);

        public static Refusal? Buy(PropertyID id, PlayerProgress p, double now)
        {
            var spec = id.Spec();
            if (Owned(id, p) != null) return new Refusal(RefusalKind.AlreadyOwned);
            int level = ProgressionRules.Level(p.ReputationXP);
            if (level < spec.RequiredRepLevel) return new Refusal(RefusalKind.Locked, spec.RequiredRepLevel);
            if (p.Credits < spec.Price) return new Refusal(RefusalKind.NotEnoughCredits, spec.Price - p.Credits);
            p.Credits -= spec.Price;
            p.Books.Record(-spec.Price, LedgerCategory.Investments, $"Bought the {spec.Name}", now);
            p.Properties.Add(new OwnedProperty { Kind = id, LastCollected = now, Invested = spec.Price });
            return null;
        }

        public static Refusal? Upgrade(PropertyID id, PlayerProgress p, double now)
        {
            var o = Owned(id, p);
            if (o == null) return new Refusal(RefusalKind.NotOwned);
            if (!(UpgradePrice(o) is int price)) return new Refusal(RefusalKind.MaxLevel);
            if (p.Credits < price) return new Refusal(RefusalKind.NotEnoughCredits, price - p.Credits);
            // Empty the till first, so takings so far are paid at the old rate.
            Collect(id, p, now);
            p.Credits -= price;
            o.Level += 1;
            o.Invested += price;
            p.Books.Record(-price, LedgerCategory.Investments, $"Upgraded the {id.Spec().Name} to level {o.Level}", now);
            return null;
        }

        /// <summary>Empties a till: revenue and running costs go in the books, profit into credits.</summary>
        public static Till? Collect(PropertyID id, PlayerProgress p, double now)
        {
            var o = Owned(id, p);
            if (o == null) return null;
            // Round 6: this week's market and the owner's decisions (identical to TillOf in a neutral week).
            // Round 7: the staff (more customers served, wages, a longer till); identical to round 6 with nobody hired.
            var till = Staffing.TillOf(p, o, now);
            Staffing.UpdateMorale(p, now);
            o.LastCollected = now;
            if (till.Revenue <= 0) return null;
            var name = id.Spec().Name;
            p.Earn(till.Revenue, LedgerCategory.BusinessRevenue, $"{name} takings", now);
            p.Earn(-till.Costs, LedgerCategory.BusinessCosts, $"{name} supplies, wages, rent", now);
            o.LifetimeProfit += till.Profit;
            Dashboard.AddBusiness(p, id, till.Revenue, till.Costs);
            p.Skills.Add(Skill.Hustle, Math.Max(1, till.Profit / 20));
            return till;
        }

        public static Till CollectAll(PlayerProgress p, double now)
        {
            var total = new Till();
            foreach (var o in p.Properties.ToArray())
            {
                if (Collect(o.Kind, p, now) is Till t)
                {
                    total.Revenue += t.Revenue;
                    total.Costs += t.Costs;
                    total.Hours = Math.Max(total.Hours, t.Hours);
                }
            }
            return total;
        }

        /// <summary>Profit waiting in every till right now.</summary>
        public static int Waiting(PlayerProgress p, double now)
        {
            int hustle = p.Skills.Level(Skill.Hustle), sum = 0;
            for (int i = 0; i < p.Properties.Count; i++) sum += TillFor(p, p.Properties[i], now).Profit;
            return sum;
        }

        /// <summary>Round 6: a till with this week's market and decisions applied (round 7: and the staff).</summary>
        public static Till TillFor(PlayerProgress p, OwnedProperty o, double now) => Staffing.TillOf(p, o, now);

        public static int? Sell(PropertyID id, PlayerProgress p, double now)
        {
            if (Owned(id, p) == null) return null;
            Collect(id, p, now);
            var o = Owned(id, p);
            int value = ResaleValue(o);
            p.Properties.Remove(o);
            Staffing.Release(p, id);   // Round 7: the staff go with the business
            p.Credits += value;
            p.Books.Record(value, LedgerCategory.Investments, $"Sold the {id.Spec().Name}", now);
            return value;
        }
    }

    // MARK: Skills (Swift SkillBook; the thresholds and multipliers are in Support/Progress.cs `Skills`).

    public enum Skill { Driving, Shooting, Stamina, Hustle }

    public static class SkillExtensions
    {
        public static readonly Skill[] AllCases = (Skill[])Enum.GetValues(typeof(Skill));
        public static string RawValue(this Skill s) => s.ToString().ToLowerInvariant();
        public static string Name(this Skill s) => s.ToString();
    }

    public sealed class SkillBook
    {
        public Dictionary<string, int> Xp = new Dictionary<string, int>();

        public int XpOf(Skill s) => Xp.TryGetValue(s.RawValue(), out var v) ? v : 0;
        public int Level(Skill s) => Skills.LevelForXP(XpOf(s));

        public void Add(Skill s, int amount)
        {
            if (amount <= 0) return;
            Xp[s.RawValue()] = XpOf(s) + amount;
        }

        public SkillLevels Levels => new SkillLevels(Level(Skill.Driving), Level(Skill.Shooting), Level(Skill.Stamina), Level(Skill.Hustle));

        public SkillBook Clone() => new SkillBook { Xp = new Dictionary<string, int>(Xp) };
    }
}
