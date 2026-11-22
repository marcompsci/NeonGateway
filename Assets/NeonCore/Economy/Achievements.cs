using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>
    /// A trophy with a progress bar and a credit reward to claim (Swift `Achievement`). Worked out from the save,
    /// so it can't drift out of step with what the player has actually done.
    /// </summary>
    public sealed class Achievement
    {
        public readonly string Id;
        public readonly string Title;
        public readonly string Detail;
        public readonly int Goal;
        public readonly int Reward;
        readonly Func<PlayerProgress, int> measure;

        public Achievement(string id, string title, string detail, int goal, int reward, Func<PlayerProgress, int> measure)
        {
            Id = id; Title = title; Detail = detail; Goal = goal; Reward = reward; this.measure = measure;
        }

        public int Progress(PlayerProgress p) => Math.Min(Goal, Math.Max(0, measure(p)));
        public bool IsDone(PlayerProgress p) => measure(p) >= Goal;
    }

    /// <summary>
    /// Port of Swift Economy/Achievements.swift. The trophies that need systems the offline Unity build doesn't have
    /// (the weekly league, the all-time rankings, the design market, the gun workbench, daily streaks and the paint
    /// studio) are left out; the Unity build adds trophies for its own shops and records. Ids of ported trophies
    /// are the Swift ids, so trophies claimed in the Swift app stay claimed after the import.
    /// </summary>
    public static class Achievements
    {
        public enum Refusal { Unknown, NotDone, AlreadyClaimed }

        const double M = Records.PointsPerMetre;

        public static readonly IReadOnlyList<Achievement> All = new[]
        {
            // Swift trophies.
            new Achievement("firstJob", "Open for business", "Finish your first job.", 1, 100, p => p.CompletedJobs),
            new Achievement("jobs25", "Regular", "Finish 25 jobs.", 25, 500, p => p.CompletedJobs),
            new Achievement("jobs100", "Port Aurora's finest", "Finish 100 jobs.", 100, 2_000, p => p.CompletedJobs),
            new Achievement("everyJob", "Seen it all", "Finish every job on the map.", Missions.All.Count, 1_500,
                p => Missions.All.Count(m => p.MissionBests.ContainsKey(m.Id.RawValue()))),
            new Achievement("firstBusiness", "Owner", "Buy your first business.", 1, 300, p => p.Properties.Count),
            new Achievement("tycoon", "Tycoon", "Own every business in Port Aurora.", PropertyIDExtensions.AllCases.Length, 5_000, p => p.Properties.Count),
            new Achievement("maxedOut", "Fully loaded", "Upgrade a business to level 3.", Properties.MaxLevel, 800,
                p => p.Properties.Count == 0 ? 0 : p.Properties.Max(o => o.Level)),
            new Achievement("passive", "Money while you sleep", "Earn 10,000 profit from businesses.", 10_000, 1_000,
                p => p.Properties.Sum(o => o.LifetimeProfit)),
            new Achievement("saver", "Rainy-day fund", "Save 5,000 in the bank.", 5_000, 400, p => p.Bank.Balance),
            new Achievement("compound", "Compound interest", "Earn 1,000 in savings interest.", 1_000, 500, p => p.Bank.InterestEarned),
            new Achievement("worth50k", "Net worth 50K", "Reach a net worth of 50,000.", 50_000, 1_000, p => p.NetWorth),
            new Achievement("worth250k", "Net worth 250K", "Reach a net worth of 250,000.", 250_000, 5_000, p => p.NetWorth),
            new Achievement("collector", "Collector", "Keep four vehicles in your garage.", 4, 500, p => p.Garage.Count),
            new Achievement("skilled", "Specialist", "Take any skill to level 5.", Skills.MaxLevel, 1_000,
                p => ((Skill[])Enum.GetValues(typeof(Skill))).Max(s => p.Skills.Level(s))),
            new Achievement("marathon", "Marathon", "Run 40,000 m on foot.", 40_000, 300, p => (int)(p.Career.Run / M)),
            new Achievement("photographer", "Say cheese", "Take a photo in photo mode.", 1, 100, p => p.Career.Photos),
            // Unity trophies.
            new Achievement("showroom", "New-car smell", "Buy a car at the Tidewater Motor Gallery.", 1, 300, p => p.Career.CarsBought),
            new Achievement("homeowner", "Second home", "Buy a place in another neighbourhood.", 1, 400, p => p.Homes.Count),
            new Achievement("everyHome", "Keys to the city", "Own a place in every neighbourhood.", Homes.ForSale.Count, 2_500, p => p.Homes.Count),
            new Achievement("tuned", "Tuned up", "Buy an upgrade at the garage.", 1, 150, p => p.Upgrades.Speed + p.Upgrades.Handling + p.Upgrades.Durability),
            new Achievement("fullyTuned", "Nothing left to tune", "Max out every upgrade track.", UpgradeShop.MaxLevel * 3, 2_000,
                p => p.Upgrades.Speed + p.Upgrades.Handling + p.Upgrades.Durability),
            new Achievement("fixer", "Good as new", "Have a car repaired at the garage.", 1, 100, p => p.Career.Repairs),
            new Achievement("speedDemon", "Speed demon", "Hit 160 km/h.", 160, 500, p => (int)(p.Career.TopSpeed / M * 3.6)),
            new Achievement("drifter", "Sideways", "Hold a drift for 3 seconds.", 30, 300, p => (int)(p.Career.LongestDrift * 10)),
            new Achievement("ghostBuster", "Faster than Nova", "Beat Nova for a Street Challenge gold.", 1, 400, p => p.Challenge.Golds),
            // Round 5 trophies.
            new Achievement("explorer", "Local", "Find every neighbourhood in Port Aurora.", Discovery.Areas(District.PortAurora).Count, 800,
                p => Discovery.AreasFound(p, District.PortAurora)),
            new Achievement("sightseer", "Sightseer", "See every landmark in Port Aurora.", Discovery.Landmarks.Count, 600, p => Discovery.LandmarksFound(p)),
            new Achievement("chapterTwo", "Family", "Finish Juno Calder's chapter.", ChapterTwo.All.Count, 1_200, p => ChapterTwo.Finished(p)),
            new Achievement("raceChampion", "Street royalty", "Beat all three rivals in the street race series.", RaceSeries.Ids.Length, 1_000, p => p.Log.RaceWins.Count),
            new Achievement("plazaLegend", "Plaza legend", "Score 3,000 in one line at the Sundial skate plaza.", 3_000, 500, p => p.Log.SkateBest),
            new Achievement("foodRunner", "Hot food, happy tips", "Finish 10 food deliveries.", 10, 400, p => p.Log.Deliveries),
            new Achievement("hookline", "Hook, line and haul", "Finish 5 tow jobs.", 5, 400, p => p.Log.Tows),
            new Achievement("cabRegular", "Cab regular", "Take 5 cab rides.", 5, 150, p => p.Log.TaxiRides),
            new Achievement("vanished", "Now you see me", "Shake the heat with a respray or a quiet car swap.", 1, 250, p => p.Log.Resprays + p.Log.CarSwitches),
        };

        public static Achievement Find(string id)
        {
            foreach (var a in All) if (a.Id == id) return a;
            return null;
        }

        public static bool IsClaimed(string id, PlayerProgress p) => p.ClaimedAchievements.Contains(id);

        /// <summary>Done but not yet claimed.</summary>
        public static List<Achievement> Claimable(PlayerProgress p) => All.Where(a => a.IsDone(p) && !IsClaimed(a.Id, p)).ToList();

        /// <summary>Share of trophies done, 0...1.</summary>
        public static double Completion(PlayerProgress p) => (double)All.Count(a => a.IsDone(p)) / All.Count;

        public static Refusal? Claim(string id, PlayerProgress p, double now = 0)
        {
            var a = Find(id);
            if (a == null) return Refusal.Unknown;
            if (IsClaimed(id, p)) return Refusal.AlreadyClaimed;
            if (!a.IsDone(p)) return Refusal.NotDone;
            p.ClaimedAchievements.Add(id);
            p.Credits += a.Reward;
            p.Books.Record(a.Reward, LedgerCategory.Prizes, $"Trophy: {a.Title}", now);
            return null;
        }

        /// <summary>Trophies done since the last call (for the unlock toast); they're marked as announced.
        /// Allocation-free when there's nothing new (the common case, checked every second or so).</summary>
        public static List<Achievement> TakeUnlocked(PlayerProgress p, List<Achievement> into)
        {
            into.Clear();
            for (int i = 0; i < All.Count; i++)
            {
                var a = All[i];
                if (p.NotifiedAchievements.Contains(a.Id) || !a.IsDone(p)) continue;
                p.NotifiedAchievements.Add(a.Id);
                into.Add(a);
            }
            return into;
        }

        /// <summary>Counts everything already done as announced (an imported or older save: no toast flood).</summary>
        public static void MarkAllAnnounced(PlayerProgress p)
        {
            foreach (var a in All) if (a.IsDone(p) && !p.NotifiedAchievements.Contains(a.Id)) p.NotifiedAchievements.Add(a.Id);
        }
    }
}
