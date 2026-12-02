using System;
using System.Collections.Generic;
using NeonCore;

namespace NeonGateway
{
    /// <summary>How App Store Connect shows a leaderboard's score (docs/GAME_CENTER_SETUP.md lists the exact choice).</summary>
    public enum GcScoreFormat
    {
        /// <summary>"Integer" (a whole number, with the suffix set in App Store Connect).</summary>
        Integer,
        /// <summary>"Fixed Point - To 1 Decimal Place": the score is sent in tenths (123 shows as 12.3).</summary>
        FixedPoint1,
        /// <summary>"Elapsed Time - To the Hundredth of a Second": the score is sent in hundredths of a second.</summary>
        ElapsedHundredths,
        /// <summary>"Elapsed Time - To the Second": the score is sent in seconds.</summary>
        ElapsedSeconds,
    }

    public sealed class GcLeaderboard
    {
        public readonly string Key, Name, Suffix, Note;
        public readonly GcScoreFormat Format;
        public readonly bool LowerIsBetter;
        public readonly long Min, Max;
        /// <summary>The score to submit now (0 = nothing yet).</summary>
        public readonly Func<PlayerProgress, GameCenterState, long> Value;
        public string Id => GameCenterCatalog.LeaderboardPrefix + Key;

        public GcLeaderboard(string key, string name, GcScoreFormat format, string suffix, bool lowerIsBetter, long min, long max,
                             string note, Func<PlayerProgress, GameCenterState, long> value)
        {
            Key = key; Name = name; Format = format; Suffix = suffix; LowerIsBetter = lowerIsBetter; Min = min; Max = max; Note = note; Value = value;
        }
    }

    public sealed class GcAchievement
    {
        public readonly string Key, Title, Pre, Post, TrophyId;
        public readonly int Points;
        public readonly bool Hidden;
        readonly Func<PlayerProgress, GameCenterState, double> percent;
        public string Id => GameCenterCatalog.AchievementPrefix + Key;

        /// <summary>Mirrors an in-game trophy (Assets/NeonCore/Economy/Achievements.cs): progress is the trophy's own.</summary>
        public GcAchievement(string trophyId, string title, string pre, string post, int points, bool hidden = false)
        {
            Key = trophyId; TrophyId = trophyId; Title = title; Pre = pre; Post = post; Points = points; Hidden = hidden;
            percent = (p, s) =>
            {
                var a = Achievements.Find(trophyId);
                return a == null || a.Goal <= 0 ? 0 : 100.0 * a.Progress(p) / a.Goal;
            };
        }

        /// <summary>A round-9 achievement worked out from the Game Center block (fed by GameCenterHooks).</summary>
        public GcAchievement(string key, string title, string pre, string post, int points, bool hidden,
                             Func<PlayerProgress, GameCenterState, double> percent)
        {
            Key = key; TrophyId = null; Title = title; Pre = pre; Post = post; Points = points; Hidden = hidden; this.percent = percent;
        }

        /// <summary>0...100.</summary>
        public double Percent(PlayerProgress p, GameCenterState s)
        {
            double v = percent(p, s);
            if (double.IsNaN(v) || v < 0) return 0;
            return v > 100 ? 100 : v;
        }
    }

    /// <summary>
    /// Round 9 (phase 29): every Game Center leaderboard and achievement, with the exact text Omari creates in App Store
    /// Connect (docs/GAME_CENTER_SETUP.md is generated from the same list by hand: keep both in step; Tools/release_gate.sh
    /// checks every ID here appears in the doc). IDs are stable: never rename a key once it is live.
    /// No UnityEngine here, so the catalog checks run outside Unity too.
    /// </summary>
    public static class GameCenterCatalog
    {
        public const string LeaderboardPrefix = "com.phoronomicstudios.neongetaway.leaderboard.";
        public const string AchievementPrefix = "com.phoronomicstudios.neongetaway.achievement.";
        public const int MaxTotalPoints = 1000, MaxPoints = 100;
        const double M = Records.PointsPerMetre;

        static double Pct(double have, double goal) => goal <= 0 ? 0 : 100.0 * have / goal;

        /// <summary>Hood rep: the player's positive standing with every crew, added up (the combat block).</summary>
        static long HoodRep(PlayerProgress p)
        {
            long n = 0;
            foreach (var kv in Round9State.Of<CombatState>(p, CombatState.Key).Rep) if (kv.Value > 0) n += kv.Value;
            return n;
        }

        /// <summary>Different rare watches stored at the player's homes (the loot block).</summary>
        static int DistinctWatches(PlayerProgress p)
        {
            var s = LootState.Of(p);
            int n = 0;
            foreach (var w in Watches.All) if (s.HasWatch(w.Id)) n++;
            return n;
        }

        public static readonly GcLeaderboard[] Leaderboards =
        {
            new GcLeaderboard("netWorth", "Net Worth", GcScoreFormat.Integer, " cr", false, 1, 2_000_000_000,
                "Cash, bank, businesses, homes and cars (the Records app's net worth).", (p, s) => Math.Max(0, p.NetWorth)),
            new GcLeaderboard("stashCash", "Stash Cash Found", GcScoreFormat.Integer, " cr", false, 1, 2_000_000_000,
                "All the cash ever found in hidden stashes.", (p, s) => s.StashCash),
            new GcLeaderboard("topSpeed", "Top Speed", GcScoreFormat.Integer, " km/h", false, 1, 700,
                "Fastest the player has driven, km/h.", (p, s) => (long)Math.Round(p.Career.TopSpeed / M * 3.6)),
            new GcLeaderboard("longestDrift", "Longest Drift", GcScoreFormat.ElapsedHundredths, "", false, 1, 60_000,
                "Longest unbroken slide (sent in hundredths of a second).", (p, s) => (long)Math.Round(p.Career.LongestDrift * 100)),
            new GcLeaderboard("longestJump", "Longest Jump", GcScoreFormat.FixedPoint1, " m", false, 1, 10_000,
                "Longest landed jump in a vehicle (sent in tenths of a metre).", (p, s) => s.BestJumpDm),
            new GcLeaderboard("coastRun", "Fastest Coast Run", GcScoreFormat.ElapsedHundredths, "", true, 3_000, 360_000_000,
                "Quickest time on the coast run (sent in hundredths of a second; lower is better).", (p, s) => s.BestCoastRunCs),
            new GcLeaderboard("leaguePoints", "Race League Points", GcScoreFormat.Integer, " pts", false, 1, 10_000,
                "Harborline race league points in one season (Game Center keeps the best season).", (p, s) => Round8State.Of(p).SeasonPoints),
            new GcLeaderboard("watchValue", "Watch Collection Value", GcScoreFormat.Integer, " cr", false, 1, 2_000_000_000,
                "Value of the watch collection stored at the player's homes (the loot block).", (p, s) => LootState.Of(p).StoredValue(LootKind.Watch)),
            new GcLeaderboard("hoodRep", "Hood Rep", GcScoreFormat.Integer, " rep", false, 1, 2_000_000_000,
                "Respect earned with the neighbourhood crews (the combat block: positive standing summed).", (p, s) => HoodRep(p)),
            new GcLeaderboard("fiveStarSurvival", "Five-Star Survival", GcScoreFormat.ElapsedSeconds, "", false, 1, 86_400,
                "Longest time staying free at five wanted stars (seconds).", (p, s) => s.BestFiveStarSeconds),
        };

        public static readonly GcAchievement[] AchievementsList =
        {
            // In-game trophies (same key as the trophy id).
            new GcAchievement("firstJob", "Open for Business", "Finish your first job.", "You finished your first job.", 5),
            new GcAchievement("jobs25", "Regular", "Finish 25 jobs.", "You finished 25 jobs.", 15),
            new GcAchievement("jobs100", "Port Aurora's Finest", "Finish 100 jobs.", "You finished 100 jobs.", 30),
            new GcAchievement("everyJob", "Seen It All", "Finish every job on the map.", "You finished every job on the map.", 35),
            new GcAchievement("firstBusiness", "Owner", "Buy your first business.", "You bought your first business.", 10),
            new GcAchievement("tycoon", "Tycoon", "Own every business in Port Aurora.", "You own every business in Port Aurora.", 35),
            new GcAchievement("worth50k", "Net Worth 50K", "Reach a net worth of 50,000.", "You reached a net worth of 50,000.", 10),
            new GcAchievement("worth250k", "Net Worth 250K", "Reach a net worth of 250,000.", "You reached a net worth of 250,000.", 25),
            new GcAchievement("collector", "Collector", "Keep four vehicles in your garage.", "You keep four vehicles in your garage.", 10),
            new GcAchievement("skilled", "Specialist", "Take any skill to level 5.", "You took a skill to level 5.", 15),
            new GcAchievement("marathon", "Marathon", "Run 40,000 m on foot.", "You ran 40,000 m on foot.", 10),
            new GcAchievement("photographer", "Say Cheese", "Take a photo in photo mode.", "You took a photo in photo mode.", 5),
            new GcAchievement("showroom", "New-Car Smell", "Buy a car at the Tidewater Motor Gallery.", "You bought a car at the Tidewater Motor Gallery.", 10),
            new GcAchievement("everyHome", "Keys to the City", "Own a place in every neighbourhood.", "You own a place in every neighbourhood.", 25),
            new GcAchievement("fullyTuned", "Nothing Left to Tune", "Max out every upgrade track.", "You maxed out every upgrade track.", 20),
            new GcAchievement("speedDemon", "Speed Demon", "Hit 160 km/h.", "You hit 160 km/h.", 10),
            new GcAchievement("drifter", "Sideways", "Hold a drift for 3 seconds.", "You held a drift for 3 seconds.", 10),
            new GcAchievement("ghostBuster", "Faster Than Nova", "Beat Nova for a Street Challenge gold.", "You beat Nova for a Street Challenge gold.", 15),
            new GcAchievement("explorer", "Local", "Find every neighbourhood in Port Aurora.", "You found every neighbourhood in Port Aurora.", 20),
            new GcAchievement("sightseer", "Sightseer", "See every landmark in Port Aurora.", "You saw every landmark in Port Aurora.", 15),
            new GcAchievement("raceChampion", "Street Royalty", "Beat all three rivals in the street race series.", "You beat all three street race rivals.", 25),
            new GcAchievement("plazaLegend", "Plaza Legend", "Score 3,000 in one line at the Sundial skate plaza.", "You scored 3,000 in one skate line.", 15),
            new GcAchievement("vanished", "Now You See Me", "Shake the heat with a respray or a quiet car swap.", "You shook the heat with a respray or a car swap.", 10),
            new GcAchievement("angler", "Angler", "Catch 10 fish off Sundial Pier.", "You caught 10 fish off Sundial Pier.", 10),
            new GcAchievement("tackleBox", "Full Tackle Box", "Catch every kind of fish in the bay.", "You caught every kind of fish in the bay.", 15),
            new GcAchievement("wholeCrew", "The Whole Crew", "Hang out with all five friends.", "You hung out with all five friends.", 15),
            new GcAchievement("bestMates", "Best Mates", "Reach the top friendship level with someone.", "You reached the top friendship level.", 20),
            new GcAchievement("newBestFriend", "New Best Friend", "Adopt a dog from the Tidewag Rescue House.", "You adopted a dog.", 5),
            new GcAchievement("onARoll", "On a Roll", "Reach a 7-day challenge streak.", "You reached a 7-day challenge streak.", 15),
            new GcAchievement("sideMoney", "Side Money", "Earn 5,000 on the side.", "You earned 5,000 on the side.", 10),
            new GcAchievement("rideRegular", "Five-Star Regular", "Give 10 rides as a rideshare driver.", "You gave 10 rideshare rides.", 10),
            new GcAchievement("compWinner", "Podium Top Step", "Win a skate comp.", "You won a skate comp.", 15),
            new GcAchievement("houseFlipper", "Flipped It", "Sell a renovated house for a profit.", "You sold a renovated house for a profit.", 15),
            new GcAchievement("stormChaser", "Storm Chaser", "Be out in three thunderstorms.", "You were out in three thunderstorms.", 10),
            new GcAchievement("leagueChampion", "League Champion", "Win the Harborline League Finals.", "You won the Harborline League Finals.", 30),
            new GcAchievement("outOfTheLight", "Out of the Spotlight", "Lose the police helicopter at five stars.", "You lost the police helicopter at five stars.", 25),
            new GcAchievement("stuntCity", "Stunt City", "Clear all ten stunt jumps.", "You cleared all ten stunt jumps.", 25),
            new GcAchievement("neonComplete", "Every Last Glow", "Find all 30 neon tags.", "You found all 30 neon tags.", 35),
            new GcAchievement("postcards", "Postcards", "Photograph all ten landmarks for the photo hunt.", "You photographed all ten landmarks.", 20),
            new GcAchievement("souvenirShelf", "Souvenir Shelf", "Collect every night market souvenir.", "You collected every night market souvenir.", 10),

            // Round 9: loot trophies (read from the "loot" block) and new ones fed by GameCenterHooks
            // (docs/GAME_CENTER_SETUP.md lists the calls each system makes).
            new GcAchievement("stashHound", "Under the Mattress", "Find 10 cash stashes.", "You found 10 cash stashes.", 10),
            new GcAchievement("stashHunter", "Stash Hunter", "Find 10,000 in hidden stashes.", "You found 10,000 in hidden stashes.", 15, false,
                (p, s) => Pct(s.StashCash, 10_000)),
            new GcAchievement("safeCracker", "Paper Trail", "Crack a safe with the code you found in the room.", "You cracked a safe with the code you found.", 10),
            new GcAchievement("safeMaster", "Combination Artist", "Crack 15 safes.", "You cracked 15 safes.", 20),
            new GcAchievement("firstWatch", "Time on Your Side", "Store a rare watch in your display case.", "You stored a rare watch in your display case.", 5),
            new GcAchievement("watchCase", "The Full Case", "Store 10 rare watches at home.", "You stored 10 rare watches at home.", 15),
            new GcAchievement("allWatches", "Every Tick", "Store one of every rare watch at your homes.", "You stored one of every rare watch.", 35, false,
                (p, s) => Pct(DistinctWatches(p), Watches.All.Count)),
            new GcAchievement("papersPlates", "Papers and Plates", "Keep a stolen supercar.", "You kept a stolen supercar.", 15),
            new GcAchievement("fromTheScrap", "From the Scrap Heap", "Rebuild a junkyard wreck.", "You rebuilt a junkyard wreck.", 15),
            new GcAchievement("impoundRaid", "Lot Lizard", "Drive a car out of the police impound lot.", "You drove a car out of the police impound lot.", 20, true),
            new GcAchievement("firstCabin", "Off the Grid", "Find a hidden cabin.", "You found a hidden cabin.", 5, false,
                (p, s) => s.CabinsFound >= 1 ? 100 : 0),
            new GcAchievement("allCabins", "Grizzly Country", "Find every hidden cabin in Solara State.", "You found every hidden cabin in Solara State.", 35, false,
                (p, s) => s.CabinTotal <= 0 ? 0 : Pct(s.CabinsFound, s.CabinTotal)),
            new GcAchievement("firstFlight", "Wheels Up", "Take off in an aircraft.", "You took off in an aircraft.", 15, false,
                (p, s) => VehiclesBlock9.Of(p).Takeoffs >= 1 ? 100 : 0),
            new GcAchievement("jetLanding", "Greased It", "Land a jet on a runway.", "You landed a jet on a runway.", 25, true,
                (p, s) => s.JetLandings >= 1 ? 100 : 0),
            new GcAchievement("fiveStarMinute", "Still Standing", "Stay free for a minute at five stars.", "You stayed free for a minute at five stars.", 15, false,
                (p, s) => Pct(s.BestFiveStarSeconds, 60)),
            new GcAchievement("fiveStarFive", "Untouchable", "Stay free for five minutes at five stars.", "You stayed free for five minutes at five stars.", 35, false,
                (p, s) => Pct(s.BestFiveStarSeconds, 300)),
            new GcAchievement("coastRunner", "Coast to Coast", "Finish the coast run.", "You finished the coast run.", 15, false,
                (p, s) => s.BestCoastRunCs > 0 ? 100 : 0),
            new GcAchievement("bigAir", "Big Air", "Land a 50 m jump in a vehicle.", "You landed a 50 m jump.", 15, false,
                (p, s) => Pct(s.BestJumpDm, 500)),
        };

        public static int TotalPoints
        {
            get { int n = 0; foreach (var a in AchievementsList) n += a.Points; return n; }
        }

        public static GcAchievement FindAchievement(string key)
        {
            foreach (var a in AchievementsList) if (a.Key == key) return a;
            return null;
        }

        public static GcLeaderboard FindLeaderboard(string key)
        {
            foreach (var l in Leaderboards) if (l.Key == key) return l;
            return null;
        }

        /// <summary>Everything App Store Connect would reject or that would break a live ID: empty list = fine.</summary>
        public static List<string> Problems()
        {
            var bad = new List<string>();
            var ids = new HashSet<string>();
            var titles = new HashSet<string>();
            if (Leaderboards.Length < 8 || Leaderboards.Length > 12) bad.Add($"{Leaderboards.Length} leaderboards (want 8-12)");
            if (AchievementsList.Length < 40 || AchievementsList.Length > 60) bad.Add($"{AchievementsList.Length} achievements (want 40-60)");
            if (TotalPoints > MaxTotalPoints) bad.Add($"achievement points {TotalPoints} > {MaxTotalPoints}");
            foreach (var l in Leaderboards)
            {
                if (!ids.Add(l.Id)) bad.Add("duplicate id " + l.Id);
                if (!Ok(l.Key)) bad.Add("bad key " + l.Key);
                if (l.Name.Length == 0 || l.Name.Length > 32) bad.Add("leaderboard name length " + l.Name);
                if (l.Min < 0 || l.Max <= l.Min) bad.Add("range " + l.Key);
            }
            foreach (var a in AchievementsList)
            {
                if (!ids.Add(a.Id)) bad.Add("duplicate id " + a.Id);
                if (!Ok(a.Key)) bad.Add("bad key " + a.Key);
                if (!titles.Add(a.Title)) bad.Add("duplicate title " + a.Title);
                if (a.Title.Length == 0 || a.Title.Length > 30) bad.Add("title length " + a.Title);
                if (a.Pre.Length == 0 || a.Pre.Length > 200 || a.Post.Length == 0 || a.Post.Length > 200) bad.Add("description length " + a.Key);
                if (a.Points < 1 || a.Points > MaxPoints) bad.Add("points " + a.Key);
                if (a.TrophyId != null && Achievements.Find(a.TrophyId) == null) bad.Add("no trophy " + a.TrophyId);
                if (a.Id.Length > 100) bad.Add("id too long " + a.Id);
            }
            return bad;
        }

        static bool Ok(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            foreach (char c in key) if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9')) return false;
            return true;
        }
    }
}
