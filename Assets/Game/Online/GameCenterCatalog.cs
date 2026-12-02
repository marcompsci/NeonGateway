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

    /// <summary>Round 10: a racing region with its own sprint and circuit leaderboards.</summary>
    public sealed class GcRaceRegion
    {
        public readonly string Key, Name;
        /// <summary>Map region names (SolaraTowns.Regions / StateAnchor.Region) that count as this racing region.</summary>
        public readonly string[] Covers;
        public GcRaceRegion(string key, string name, params string[] covers) { Key = key; Name = name; Covers = covers; }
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
        public const int MaxTotalPoints = 1000, MaxPoints = 100, MaxAchievements = 100;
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

        /// <summary>Round 10: the racing regions (each has "sprint{Key}" and "circuit{Key}" leaderboards). Never rename a key.</summary>
        public static readonly GcRaceRegion[] RaceRegions =
        {
            new GcRaceRegion("portAurora", "Port Aurora", "Port Aurora"),
            new GcRaceRegion("bay", "Aurora Bay", "Aurora Bay", "Dawnline Strait", "Pelican Reach", "Reedwater Delta", "Corvo Hills", "The Peninsula", "East Bay", "North Bay"),
            new GcRaceRegion("coast", "Titan Coast", "Titan Coast", "Grand Sur Coast", "Sundown Ocean", "Sentinel Isles", "Isla Coral"),
            new GcRaceRegion("valley", "Harvest Valley", "Harvest Valley", "Vinara Valley"),
            new GcRaceRegion("mountains", "Grizzly Mountains", "Grizzly Mountains", "Hesper Highlands", "Mirrormere Lake"),
            new GcRaceRegion("desert", "Ember Desert", "Ember Desert", "Furnace Basin", "Calima Desert", "Starline Basin", "Saltmere"),
        };

        public static GcRaceRegion FindRaceRegion(string key)
        {
            if (key == null) return null;
            foreach (var r in RaceRegions) if (r.Key == key) return r;
            return null;
        }

        /// <summary>A race region key from a key, a region name or a place's region ("Grizzly Mountains" → "mountains").
        /// Unknown or empty names count as Port Aurora (the city's own races). No allocation.</summary>
        public static string RaceRegionKey(string regionOrKey)
        {
            if (string.IsNullOrEmpty(regionOrKey)) return RaceRegions[0].Key;
            foreach (var r in RaceRegions)
            {
                if (r.Key == regionOrKey || string.Equals(r.Name, regionOrKey, StringComparison.OrdinalIgnoreCase)) return r.Key;
                foreach (var c in r.Covers) if (string.Equals(c, regionOrKey, StringComparison.OrdinalIgnoreCase)) return r.Key;
            }
            return RaceRegions[0].Key;
        }

        static string Cap(string k) => char.ToUpperInvariant(k[0]) + k.Substring(1);
        public static string SprintKey(string region) => "sprint" + Cap(RaceRegionKey(region));
        public static string CircuitKey(string region) => "circuit" + Cap(RaceRegionKey(region));

        static int RegionsWith(Dictionary<string, long> times)
        {
            int n = 0;
            foreach (var r in RaceRegions) if (GameCenterState.Best(times, r.Key) > 0) n++;
            return n;
        }

        static GcLeaderboard[] RacingBoards()
        {
            var list = new List<GcLeaderboard>
            {
                new GcLeaderboard("driverPoints", "Driver Points", GcScoreFormat.Integer, " pts", false, 1, 100_000_000,
                    "Best driver points reached on the racing ladder.", (p, s) => s.BestDriverPoints),
                new GcLeaderboard("driftScore", "Drift Score", GcScoreFormat.Integer, " pts", false, 1, 100_000_000,
                    "Best drift score in one run.", (p, s) => s.BestDriftScore),
                new GcLeaderboard("stateRaceWins", "State Race Wins", GcScoreFormat.Integer, " wins", false, 1, 1_000_000,
                    "State Races won.", (p, s) => s.StateRaceWins),
            };
            foreach (var r in RaceRegions)
            {
                string key = r.Key;
                list.Add(new GcLeaderboard("sprint" + Cap(key), "Sprint: " + r.Name, GcScoreFormat.ElapsedHundredths, "", true, 1_000, 360_000,
                    "Fastest sprint race in " + r.Name + " (hundredths of a second; lower is better).", (p, s) => GameCenterState.Best(s.BestSprintCs, key)));
                list.Add(new GcLeaderboard("circuit" + Cap(key), "Circuit: " + r.Name, GcScoreFormat.ElapsedHundredths, "", true, 3_000, 720_000,
                    "Fastest circuit race (total time) in " + r.Name + " (hundredths of a second; lower is better).", (p, s) => GameCenterState.Best(s.BestCircuitCs, key)));
            }
            return list.ToArray();
        }

        static GcLeaderboard[] Join(GcLeaderboard[] a, GcLeaderboard[] b)
        {
            var all = new GcLeaderboard[a.Length + b.Length];
            a.CopyTo(all, 0); b.CopyTo(all, a.Length);
            return all;
        }

        public static readonly GcLeaderboard[] Leaderboards = Join(new[]
        {
            new GcLeaderboard("netWorth", "Net Worth", GcScoreFormat.Integer, " cr", false, 1, 2_000_000_000,
                "Cash, bank, businesses, homes and cars (the Records app's net worth), minus cash bought with real money (round 10).",
                (p, s) => Math.Max(0, p.NetWorth - StoreLedger.Of(p).CreditsBought)),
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
        }, RacingBoards());

        public static readonly GcAchievement[] AchievementsList =
        {
            // In-game trophies (same key as the trophy id).
            new GcAchievement("firstJob", "Open for Business", "Finish your first job.", "You finished your first job.", 5),
            new GcAchievement("jobs25", "Regular", "Finish 25 jobs.", "You finished 25 jobs.", 15),
            new GcAchievement("jobs100", "Port Aurora's Finest", "Finish 100 jobs.", "You finished 100 jobs.", 25),
            new GcAchievement("everyJob", "Seen It All", "Finish every job on the map.", "You finished every job on the map.", 25),
            new GcAchievement("firstBusiness", "Owner", "Buy your first business.", "You bought your first business.", 10),
            new GcAchievement("tycoon", "Tycoon", "Own every business in Port Aurora.", "You own every business in Port Aurora.", 25),
            new GcAchievement("worth50k", "Net Worth 50K", "Reach a net worth of 50,000.", "You reached a net worth of 50,000.", 10),
            new GcAchievement("worth250k", "Net Worth 250K", "Reach a net worth of 250,000.", "You reached a net worth of 250,000.", 20),
            new GcAchievement("collector", "Collector", "Keep four vehicles in your garage.", "You keep four vehicles in your garage.", 10),
            new GcAchievement("skilled", "Specialist", "Take any skill to level 5.", "You took a skill to level 5.", 15),
            new GcAchievement("marathon", "Marathon", "Run 40,000 m on foot.", "You ran 40,000 m on foot.", 10),
            new GcAchievement("photographer", "Say Cheese", "Take a photo in photo mode.", "You took a photo in photo mode.", 5),
            new GcAchievement("showroom", "New-Car Smell", "Buy a car at the Tidewater Motor Gallery.", "You bought a car at the Tidewater Motor Gallery.", 10),
            new GcAchievement("everyHome", "Keys to the City", "Own a place in every neighbourhood.", "You own a place in every neighbourhood.", 20),
            new GcAchievement("fullyTuned", "Nothing Left to Tune", "Max out every upgrade track.", "You maxed out every upgrade track.", 15),
            new GcAchievement("speedDemon", "Speed Demon", "Hit 160 km/h.", "You hit 160 km/h.", 10),
            new GcAchievement("drifter", "Sideways", "Hold a drift for 3 seconds.", "You held a drift for 3 seconds.", 10),
            new GcAchievement("ghostBuster", "Faster Than Nova", "Beat Nova for a Street Challenge gold.", "You beat Nova for a Street Challenge gold.", 15),
            new GcAchievement("explorer", "Local", "Find every neighbourhood in Port Aurora.", "You found every neighbourhood in Port Aurora.", 15),
            new GcAchievement("sightseer", "Sightseer", "See every landmark in Port Aurora.", "You saw every landmark in Port Aurora.", 15),
            new GcAchievement("raceChampion", "Street Royalty", "Beat all three rivals in the street race series.", "You beat all three street race rivals.", 20),
            new GcAchievement("plazaLegend", "Plaza Legend", "Score 3,000 in one line at the Sundial skate plaza.", "You scored 3,000 in one skate line.", 15),
            new GcAchievement("vanished", "Now You See Me", "Shake the heat with a respray or a quiet car swap.", "You shook the heat with a respray or a car swap.", 10),
            new GcAchievement("angler", "Angler", "Catch 10 fish off Sundial Pier.", "You caught 10 fish off Sundial Pier.", 10),
            new GcAchievement("tackleBox", "Full Tackle Box", "Catch every kind of fish in the bay.", "You caught every kind of fish in the bay.", 15),
            new GcAchievement("wholeCrew", "The Whole Crew", "Hang out with all five friends.", "You hung out with all five friends.", 15),
            new GcAchievement("bestMates", "Best Mates", "Reach the top friendship level with someone.", "You reached the top friendship level.", 15),
            new GcAchievement("newBestFriend", "New Best Friend", "Adopt a dog from the Tidewag Rescue House.", "You adopted a dog.", 5),
            new GcAchievement("onARoll", "On a Roll", "Reach a 7-day challenge streak.", "You reached a 7-day challenge streak.", 15),
            new GcAchievement("sideMoney", "Side Money", "Earn 5,000 on the side.", "You earned 5,000 on the side.", 10),
            new GcAchievement("rideRegular", "Five-Star Regular", "Give 10 rides as a rideshare driver.", "You gave 10 rideshare rides.", 10),
            new GcAchievement("compWinner", "Podium Top Step", "Win a skate comp.", "You won a skate comp.", 15),
            new GcAchievement("houseFlipper", "Flipped It", "Sell a renovated house for a profit.", "You sold a renovated house for a profit.", 15),
            new GcAchievement("stormChaser", "Storm Chaser", "Be out in three thunderstorms.", "You were out in three thunderstorms.", 10),
            new GcAchievement("leagueChampion", "League Champion", "Win the Harborline League Finals.", "You won the Harborline League Finals.", 25),
            new GcAchievement("outOfTheLight", "Out of the Spotlight", "Lose the police helicopter at five stars.", "You lost the police helicopter at five stars.", 20),
            new GcAchievement("stuntCity", "Stunt City", "Clear all ten stunt jumps.", "You cleared all ten stunt jumps.", 20),
            new GcAchievement("neonComplete", "Every Last Glow", "Find all 30 neon tags.", "You found all 30 neon tags.", 25),
            new GcAchievement("postcards", "Postcards", "Photograph all ten landmarks for the photo hunt.", "You photographed all ten landmarks.", 15),
            new GcAchievement("souvenirShelf", "Souvenir Shelf", "Collect every night market souvenir.", "You collected every night market souvenir.", 10),

            // Round 9: loot trophies (read from the "loot" block) and new ones fed by GameCenterHooks
            // (docs/GAME_CENTER_SETUP.md lists the calls each system makes).
            new GcAchievement("stashHound", "Under the Mattress", "Find 10 cash stashes.", "You found 10 cash stashes.", 10),
            new GcAchievement("stashHunter", "Stash Hunter", "Find 10,000 in hidden stashes.", "You found 10,000 in hidden stashes.", 15, false,
                (p, s) => Pct(s.StashCash, 10_000)),
            new GcAchievement("safeCracker", "Paper Trail", "Crack a safe with the code you found in the room.", "You cracked a safe with the code you found.", 10),
            new GcAchievement("safeMaster", "Combination Artist", "Crack 15 safes.", "You cracked 15 safes.", 15),
            new GcAchievement("firstWatch", "Time on Your Side", "Store a rare watch in your display case.", "You stored a rare watch in your display case.", 5),
            new GcAchievement("watchCase", "The Full Case", "Store 10 rare watches at home.", "You stored 10 rare watches at home.", 15),
            new GcAchievement("allWatches", "Every Tick", "Store one of every rare watch at your homes.", "You stored one of every rare watch.", 25, false,
                (p, s) => Pct(DistinctWatches(p), Watches.All.Count)),
            new GcAchievement("papersPlates", "Papers and Plates", "Keep a stolen supercar.", "You kept a stolen supercar.", 15),
            new GcAchievement("fromTheScrap", "From the Scrap Heap", "Rebuild a junkyard wreck.", "You rebuilt a junkyard wreck.", 15),
            new GcAchievement("impoundRaid", "Lot Lizard", "Drive a car out of the police impound lot.", "You drove a car out of the police impound lot.", 20, true),
            new GcAchievement("firstCabin", "Off the Grid", "Find a hidden cabin.", "You found a hidden cabin.", 5, false,
                (p, s) => s.CabinsFound >= 1 ? 100 : 0),
            new GcAchievement("allCabins", "Grizzly Country", "Find every hidden cabin in Solara State.", "You found every hidden cabin in Solara State.", 25, false,
                (p, s) => s.CabinTotal <= 0 ? 0 : Pct(s.CabinsFound, s.CabinTotal)),
            new GcAchievement("firstFlight", "Wheels Up", "Take off in an aircraft.", "You took off in an aircraft.", 15, false,
                (p, s) => VehiclesBlock9.Of(p).Takeoffs >= 1 ? 100 : 0),
            new GcAchievement("jetLanding", "Greased It", "Land a jet on a runway.", "You landed a jet on a runway.", 20, true,
                (p, s) => s.JetLandings >= 1 ? 100 : 0),
            new GcAchievement("fiveStarMinute", "Still Standing", "Stay free for a minute at five stars.", "You stayed free for a minute at five stars.", 15, false,
                (p, s) => Pct(s.BestFiveStarSeconds, 60)),
            new GcAchievement("fiveStarFive", "Untouchable", "Stay free for five minutes at five stars.", "You stayed free for five minutes at five stars.", 25, false,
                (p, s) => Pct(s.BestFiveStarSeconds, 300)),
            new GcAchievement("coastRunner", "Coast to Coast", "Finish the coast run.", "You finished the coast run.", 15, false,
                (p, s) => s.BestCoastRunCs > 0 ? 100 : 0),
            new GcAchievement("bigAir", "Big Air", "Land a 50 m jump in a vehicle.", "You landed a 50 m jump.", 15, false,
                (p, s) => Pct(s.BestJumpDm, 500)),

            // Round 10: racing (fed by GameCenterHooks from the race systems).
            new GcAchievement("lightsOut", "Lights Out", "Finish a sprint or circuit race.", "You finished a sprint or circuit race.", 5, false,
                (p, s) => s.BestSprintCs.Count + s.BestCircuitCs.Count > 0 ? 100 : 0),
            new GcAchievement("stateRaceWinner", "State Line Champion", "Win a State Race.", "You won a State Race.", 20, false,
                (p, s) => s.StateRaceWins >= 1 ? 100 : 0),
            new GcAchievement("stateRaceTen", "Talk of the State", "Win 10 State Races.", "You won 10 State Races.", 30, false,
                (p, s) => Pct(s.StateRaceWins, 10)),
            new GcAchievement("smokeShow", "Smoke Show", "Score 50,000 in one drift run.", "You scored 50,000 in one drift run.", 15, false,
                (p, s) => Pct(s.BestDriftScore, 50_000)),
            new GcAchievement("rankedDriver", "Ranked Driver", "Reach 1,000 driver points.", "You reached 1,000 driver points.", 20, false,
                (p, s) => Pct(s.BestDriverPoints, 1_000)),
            new GcAchievement("mapBurner", "Map Burner", "Set a sprint time in every racing region.", "You set a sprint time in every racing region.", 20, false,
                (p, s) => Pct(RegionsWith(s.BestSprintCs), RaceRegions.Length)),
            new GcAchievement("lapOfTheState", "Lap of the State", "Set a circuit time in every racing region.", "You set a circuit time in every racing region.", 20, false,
                (p, s) => Pct(RegionsWith(s.BestCircuitCs), RaceRegions.Length)),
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
            if (Leaderboards.Length < 8 || Leaderboards.Length > 40) bad.Add($"{Leaderboards.Length} leaderboards (want 8-40)");
            if (AchievementsList.Length < 40 || AchievementsList.Length > MaxAchievements) bad.Add($"{AchievementsList.Length} achievements (want 40-{MaxAchievements})");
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
