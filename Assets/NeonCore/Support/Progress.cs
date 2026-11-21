using System;

namespace NeonCore
{
    // Minimal pieces of Swift Models/Progress.swift, Economy/UpgradeShop.swift and Economy/Properties.swift
    // that the street simulation needs, plus upgrade buying (UpgradeShop.NextTier / Check / Buy).

    public enum UpgradeTrack { Speed, Handling, Durability }

    /// <summary>Garage upgrade levels (0...4 per track).</summary>
    public struct UpgradeLevels : IEquatable<UpgradeLevels>
    {
        public int Speed;
        public int Handling;
        public int Durability;

        public UpgradeLevels(int speed = 0, int handling = 0, int durability = 0)
        {
            Speed = speed;
            Handling = handling;
            Durability = durability;
        }

        public bool Equals(UpgradeLevels o) => Speed == o.Speed && Handling == o.Handling && Durability == o.Durability;
        public override bool Equals(object obj) => obj is UpgradeLevels o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Speed, Handling, Durability);
    }

    /// <summary>The Garage upgrade rules (Swift `UpgradeShop`): levels and the spec maths only.</summary>
    public static class UpgradeShop
    {
        public const int MaxLevel = 4;
        /// <summary>Cost and reputation gate of levels 1...4, the same for every track.</summary>
        public static readonly int[] Costs = { 150, 400, 900, 1800 };
        public static readonly int[] RepGates = { 0, 1, 2, 3 };

        public static int Level(UpgradeTrack track, UpgradeLevels levels) =>
            track == UpgradeTrack.Speed ? levels.Speed : track == UpgradeTrack.Handling ? levels.Handling : levels.Durability;

        /// <summary>The car with upgrades applied. Speed: +8% top speed and +6% acceleration per level.
        /// Handling: +10% turn rate per level and firmer grip. Durability: +1 hull point per level.</summary>
        public static VehicleSpec Spec(VehicleSpec b, UpgradeLevels levels)
        {
            var s = b;
            double speed = Math.Min(Math.Max(levels.Speed, 0), MaxLevel);
            double handling = Math.Min(Math.Max(levels.Handling, 0), MaxLevel);
            int durability = Math.Min(Math.Max(levels.Durability, 0), MaxLevel);
            s.MaxSpeed *= 1 + 0.08 * speed;
            s.Acceleration *= 1 + 0.06 * speed;
            s.TurnRate *= 1 + 0.10 * handling;
            s.LateralRetention = Math.Max(0.3, s.LateralRetention - 0.04 * handling);
            s.MaxIntegrity += durability;
            return s;
        }

        /// <summary>Plain-words effect of one level, for the Garage.</summary>
        public static string EffectText(UpgradeTrack track) =>
            track == UpgradeTrack.Speed ? "+8% top speed, +6% acceleration"
            : track == UpgradeTrack.Handling ? "+10% steering, firmer grip" : "+1 hull point";

        /// <summary>What the Unity garage calls each track.</summary>
        public static string Label(UpgradeTrack track) =>
            track == UpgradeTrack.Speed ? "Engine" : track == UpgradeTrack.Handling ? "Tyres & suspension" : "Armour";

        public static readonly UpgradeTrack[] Tracks = { UpgradeTrack.Speed, UpgradeTrack.Handling, UpgradeTrack.Durability };

        // MARK: Buying (Swift `nextTier`, `check`, `buy`)

        public readonly struct Tier : IEquatable<Tier>
        {
            public readonly UpgradeTrack Track;
            /// <summary>The level this purchase reaches (1...4).</summary>
            public readonly int Level;
            public readonly int Cost;
            public readonly int RequiredRepLevel;
            public Tier(UpgradeTrack track, int level, int cost, int rep) { Track = track; Level = level; Cost = cost; RequiredRepLevel = rep; }
            public bool Equals(Tier o) => Track == o.Track && Level == o.Level && Cost == o.Cost && RequiredRepLevel == o.RequiredRepLevel;
            public override bool Equals(object obj) => obj is Tier o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(Track, Level, Cost);
        }

        public enum RefusalKind { Maxed, NeedsRep, NeedsCredits }

        public readonly struct Refusal : IEquatable<Refusal>
        {
            public readonly RefusalKind Kind;
            /// <summary>NeedsRep: the level. NeedsCredits: credits short.</summary>
            public readonly int Amount;
            public Refusal(RefusalKind kind, int amount = 0) { Kind = kind; Amount = amount; }
            public bool Equals(Refusal o) => Kind == o.Kind && Amount == o.Amount;
            public override bool Equals(object obj) => obj is Refusal o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(Kind, Amount);
            public override string ToString() => $"{Kind}({Amount})";
            public string Message() => Kind == RefusalKind.Maxed ? "Maxed out." : Kind == RefusalKind.NeedsRep ? $"Needs rep level {Amount}." : $"You're ¢{Amount:N0} short.";
        }

        public static Tier? NextTier(UpgradeTrack track, UpgradeLevels levels)
        {
            int current = Level(track, levels);
            if (current >= MaxLevel) return null;
            return new Tier(track, current + 1, Costs[current], RepGates[current]);
        }

        /// <summary>Whether the next level of `track` can be bought now; if not, why.</summary>
        public static Refusal? Check(UpgradeTrack track, PlayerProgress p, out Tier tier)
        {
            tier = default;
            if (!(NextTier(track, p.Upgrades) is Tier t)) return new Refusal(RefusalKind.Maxed);
            tier = t;
            if (ProgressionRules.Level(p.ReputationXP) < t.RequiredRepLevel) return new Refusal(RefusalKind.NeedsRep, t.RequiredRepLevel);
            if (p.Credits < t.Cost) return new Refusal(RefusalKind.NeedsCredits, t.Cost - p.Credits);
            return null;
        }

        /// <summary>Buys the next level: takes the credits and raises the track. Changes nothing if refused.</summary>
        public static Refusal? Buy(UpgradeTrack track, PlayerProgress p, double now = 0) => Buy(track, p, out _, now);

        public static Refusal? Buy(UpgradeTrack track, PlayerProgress p, out Tier tier, double now = 0)
        {
            if (Check(track, p, out tier) is Refusal r) return r;
            p.Credits -= tier.Cost;
            var u = p.Upgrades;
            if (track == UpgradeTrack.Speed) u.Speed = tier.Level;
            else if (track == UpgradeTrack.Handling) u.Handling = tier.Level;
            else u.Durability = tier.Level;
            p.Upgrades = u;
            var name = track.ToString();
            p.Books.Record(-tier.Cost, LedgerCategory.Upgrades, $"{name} level {tier.Level}", now);
            p.Career.UpgradesBought += 1;
            return null;
        }

        /// <summary>The handling the player's own car drives with: stock spec, then upgrades, then wear.</summary>
        public static VehicleSpec OwnedSpec(VehicleID model, UpgradeLevels levels, CarWear wear)
        {
            var s = Spec(model.Spec(), levels);
            return wear != null ? wear.Apply(s) : s;
        }
    }

    /// <summary>How generously shots snap to targets (Settings).</summary>
    public enum AimAssist { Off, Low, Standard, High }

    public static class AimAssistExtensions
    {
        public static string Label(this AimAssist a) => a.ToString();

        /// <summary>Multiplies a weapon's auto-aim cone.</summary>
        public static double ConeMultiplier(this AimAssist a)
        {
            switch (a)
            {
                case AimAssist.Off: return 0.12;
                case AimAssist.Low: return 0.6;
                case AimAssist.Standard: return 1;
                default: return 1.4;
            }
        }
    }

    /// <summary>Skill levels as the city uses them.</summary>
    public struct SkillLevels : IEquatable<SkillLevels>
    {
        public int Driving;
        public int Shooting;
        public int Stamina;
        public int Hustle;

        public SkillLevels(int driving = 0, int shooting = 0, int stamina = 0, int hustle = 0)
        {
            Driving = driving;
            Shooting = shooting;
            Stamina = stamina;
            Hustle = hustle;
        }

        public bool Equals(SkillLevels o) =>
            Driving == o.Driving && Shooting == o.Shooting && Stamina == o.Stamina && Hustle == o.Hustle;
        public override bool Equals(object obj) => obj is SkillLevels o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Driving, Shooting, Stamina, Hustle);
    }

    /// <summary>Skill thresholds and multipliers (Swift `Skills`, without `award`).</summary>
    public static class Skills
    {
        /// <summary>XP for level 0...5.</summary>
        public static readonly int[] Thresholds = { 0, 150, 500, 1_200, 2_600, 5_000 };
        public static int MaxLevel => Thresholds.Length - 1;

        public static int LevelForXP(int xp)
        {
            for (int i = Thresholds.Length - 1; i >= 0; i--) if (xp >= Thresholds[i]) return i;
            return 0;
        }

        /// <summary>XP still to go for the next level, or null at the top.</summary>
        public static int? XpToNext(int xp)
        {
            int next = LevelForXP(xp) + 1;
            return next < Thresholds.Length ? Thresholds[next] - xp : (int?)null;
        }

        public static double SteeringMultiplier(int level) => 1 + 0.03 * level;
        public static double AimMultiplier(int level) => 1 + 0.06 * level;
        public static double RunMultiplier(int level) => 1 + 0.04 * level;
        public static double HustleMultiplier(int level) => 1 + 0.05 * level;

        /// <summary>Points travelled per XP.</summary>
        public const double DrivePointsPerXP = 400.0;
        public const double RunPointsPerXP = 150.0;
        public const int XpPerHit = 6;
    }

    /// <summary>What the player did in one trip into the city, for skills and career stats.</summary>
    public struct RunStats : IEquatable<RunStats>
    {
        public double Driven;
        public double Run;
        public int HitsLanded;
        public int TicketsPaid;
        /// <summary>Knocks taken while driving (wear on the car).</summary>
        public int Knocks;

        public bool Equals(RunStats o) =>
            Driven == o.Driven && Run == o.Run && HitsLanded == o.HitsLanded && TicketsPaid == o.TicketsPaid && Knocks == o.Knocks;
        public override bool Equals(object obj) => obj is RunStats o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Driven, Run, HitsLanded, TicketsPaid, Knocks);
    }

    /// <summary>Body armour (Bolt &amp; Barrel). Only the numbers; buying needs PlayerProgress.</summary>
    public static class Armor
    {
        public const int Full = 100;
        public const int Price = 300;
    }
}
