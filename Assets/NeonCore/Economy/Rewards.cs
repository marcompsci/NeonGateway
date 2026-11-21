using System;
using System.Collections.Generic;

namespace NeonCore
{
    // Port of Swift Economy/RewardCalculator.swift and Economy/ProgressionRules.swift.

    /// <summary>Everything about a finished run that pay and records depend on.</summary>
    public struct MissionResult
    {
        public MissionID MissionID;
        public MissionKind Kind;
        public MissionOutcome Outcome;
        public double Elapsed;
        public double? TimeLimit;
        public int Hits;
        public double DriftScore;
        /// <summary>Seconds on the job clock; differs from `Elapsed` when only part of the job was timed.</summary>
        public double ClockElapsed;

        public MissionResult(MissionID id, MissionKind kind, MissionOutcome outcome, double elapsed, double? timeLimit,
                             int hits, double driftScore, double? clockElapsed = null)
        {
            MissionID = id; Kind = kind; Outcome = outcome; Elapsed = elapsed; TimeLimit = timeLimit; Hits = hits;
            DriftScore = driftScore; ClockElapsed = clockElapsed ?? elapsed;
        }

        public bool IsClean => Hits == 0;

        public static MissionResult From(MissionDef def, MissionRunState run, int hits, double drift) =>
            new MissionResult(def.Id, def.Kind, run.Outcome ?? MissionOutcome.Quit, run.Elapsed, def.TimeLimit, hits, drift, run.ClockElapsed);
    }

    /// <summary>What a run pays out, itemised so the results screen can show each line.</summary>
    public struct Payout : IEquatable<Payout>
    {
        public int Base, TimeBonus, DriftBonus, DamagePenalty, Credits, RepXP, Score;

        public bool Equals(Payout o) => Base == o.Base && TimeBonus == o.TimeBonus && DriftBonus == o.DriftBonus &&
            DamagePenalty == o.DamagePenalty && Credits == o.Credits && RepXP == o.RepXP && Score == o.Score;
        public override bool Equals(object obj) => obj is Payout o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Base, TimeBonus, DriftBonus, DamagePenalty, Credits, RepXP, Score);
    }

    public static class RewardCalculator
    {
        public const double MaxTimeBonusShare = 0.5;
        public const double DriftPointsPerCredit = 10.0;
        public const double MaxDriftBonusShare = 0.25;
        public const double PenaltyPerHitShare = 0.05;
        public const double PayFloorShare = 0.5;
        public const int CleanRunXP = 10;

        static int Round(double x) => (int)Math.Round(x, MidpointRounding.AwayFromZero);

        public static Payout PayoutFor(MissionResult r, MissionDef def)
        {
            var p = new Payout();
            if (r.Outcome != MissionOutcome.Success) return p;
            double b = def.BaseReward;
            p.Base = def.BaseReward;
            if (r.TimeLimit is double limit && limit > 0)
            {
                double speed = Math.Min(Math.Max((limit - r.ClockElapsed) / (limit / 2), 0), 1);
                p.TimeBonus = Round(b * MaxTimeBonusShare * speed);
            }
            p.DriftBonus = (int)Math.Floor(Math.Min(r.DriftScore / DriftPointsPerCredit, b * MaxDriftBonusShare));
            int beforePenalty = p.Base + p.TimeBonus + p.DriftBonus;
            int penalty = Round(b * PenaltyPerHitShare * r.Hits);
            int floor = Round(b * PayFloorShare);
            p.Credits = Math.Max(floor, beforePenalty - penalty);
            p.DamagePenalty = beforePenalty - p.Credits;
            p.RepXP = def.BaseRepXP + (r.IsClean ? CleanRunXP : 0);
            p.Score = Score(r);
            return p;
        }

        /// <summary>Score for records: rewards speed, style and a clean car. Failed runs score 0.</summary>
        public static int Score(MissionResult r)
        {
            if (r.Outcome != MissionOutcome.Success) return 0;
            double timeLeft = r.TimeLimit is double l ? Math.Max(0, l - r.ClockElapsed) : 0;
            double raw = 1000 + timeLeft * 20 + r.DriftScore + (r.IsClean ? 250 : 0) - r.Hits * 50;
            return Math.Max(0, Round(raw));
        }
    }

    public static class ProgressionRules
    {
        /// <summary>XP needed to reach rep level 0, 1, 2, ...</summary>
        public static readonly int[] LevelThresholds = { 0, 100, 300, 600, 1000, 1500 };

        public static int Level(int xp)
        {
            int level = 0;
            for (int i = 0; i < LevelThresholds.Length; i++) if (xp >= LevelThresholds[i]) level = i;
            return level;
        }

        public static int? XpToNextLevel(int xp)
        {
            int next = Level(xp) + 1;
            return next < LevelThresholds.Length ? LevelThresholds[next] - xp : (int?)null;
        }

        public static bool IsUnlocked(MissionDef def, PlayerProgress p) => Level(p.ReputationXP) >= def.RequiredRepLevel;

        public struct Update
        {
            public Payout Payout;
            public bool NewBestScore;
            public bool NewBestTime;
            public int? LeveledUpTo;
            public List<MissionID> UnlockedJobs;
        }

        /// <summary>Folds a finished run into saved progress.</summary>
        public static Update Apply(MissionResult result, MissionDef def, PlayerProgress p, double now = 0)
        {
            var payout = RewardCalculator.PayoutFor(result, def);
            int levelBefore = Level(p.ReputationXP);
            p.ReputationXP += payout.RepXP;
            p.Earn(payout.Credits, LedgerCategory.JobPay, def.Title, now);

            bool newBestScore = false, newBestTime = false;
            if (result.Outcome == MissionOutcome.Success)
            {
                p.CompletedJobs += 1;
                var key = result.MissionID.RawValue();
                var best = p.MissionBests.TryGetValue(key, out var b) ? b : new MissionBest(0, null, 0);
                if (payout.Score > best.BestScore) { best.BestScore = payout.Score; newBestScore = true; }
                if (best.BestTime == null || result.Elapsed < best.BestTime.Value) { best.BestTime = result.Elapsed; newBestTime = true; }
                best.TimesCompleted += 1;
                p.MissionBests[key] = best;
            }
            if (result.Kind.EndsInEscape())
            {
                if (result.Outcome == MissionOutcome.Success)
                {
                    p.CurrentEscapeStreak += 1;
                    p.BestEscapeStreak = Math.Max(p.BestEscapeStreak, p.CurrentEscapeStreak);
                }
                else if (result.Outcome != MissionOutcome.Quit) p.CurrentEscapeStreak = 0;
            }
            if (result.Outcome == MissionOutcome.Busted) p.CurrentEscapeStreak = 0;

            int levelAfter = Level(p.ReputationXP);
            var unlocked = new List<MissionID>();
            foreach (var d in Missions.All)
                if (d.RequiredRepLevel > levelBefore && d.RequiredRepLevel <= levelAfter) unlocked.Add(d.Id);
            return new Update
            {
                Payout = payout, NewBestScore = newBestScore, NewBestTime = newBestTime,
                LeveledUpTo = levelAfter > levelBefore ? levelAfter : (int?)null, UnlockedJobs = unlocked,
            };
        }
    }

    /// <summary>
    /// What getting caught costs (Unity rules). A ticket is Harbor Patrol's flat fine (`Pursuit.TicketFine`, as in
    /// the Swift game); an arrest adds a bigger impound fee, a knockout a clinic bill. Each takes only what the
    /// player has, so nobody goes below zero, and it all goes in the books as a cost of risk.
    /// </summary>
    public static class StreetFees
    {
        public const int ImpoundFee = 250;
        public const int ClinicFee = 100;

        public static int Charge(PlayerProgress p, int fee, string note, double now = 0)
        {
            int paid = Math.Min(Math.Max(0, p.Credits), fee);
            if (paid <= 0) return 0;
            p.Credits -= paid;
            p.Books.Record(-paid, LedgerCategory.Fines, note, now);
            return paid;
        }

        public static int Ticket(PlayerProgress p, double now = 0) => Charge(p, Pursuit.TicketFine, "Harbor Patrol ticket", now);
        public static int Busted(PlayerProgress p, double now = 0) => Charge(p, ImpoundFee, "Impound fee (busted)", now);
        public static int KnockedOut(PlayerProgress p, double now = 0) => Charge(p, ClinicFee, "Clinic bill (knocked out)", now);
    }
}
