using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a challenge counts. Each is read straight from the save (lifetime totals), so a challenge is the
    /// rise in one number since the day (or week) began: it can't drift out of step with what the player did.</summary>
    public enum ChallengeMetric
    {
        DriveMetres, RunMetres, HustleCredits, JobPayCredits, FishCaught, Baskets, Workouts, Meals, Meets, Deliveries, Tows,
        Jobs, RacesWon, Photos, Hangouts, DogPats, StreetHelps, TaxiRides, DogRides, DecoratedPhotos,
        /// <summary>Round 7 side hustles: rides given as a rideshare driver.</summary>
        RideshareRides,
        /// <summary>Round 7: street soccer goals, pickup clinics run, skate-comp runs, food-truck events, refuels.</summary>
        SoccerGoals, Clinics, CompRuns, TruckEvents, Refuels,
    }

    public sealed class ChallengeDef
    {
        public readonly string Id, Text;
        public readonly ChallengeMetric Metric;
        /// <summary>The rise needed (metres for distances, credits for money, a count otherwise).</summary>
        public readonly double Goal;
        public readonly int Reward;
        public readonly bool Weekly;
        /// <summary>Can it be done in this save yet (a race needs the series, dog pats need a dog)? Null = always.</summary>
        public readonly Func<PlayerProgress, SocialState, bool> Open;

        public ChallengeDef(string id, string text, ChallengeMetric metric, double goal, int reward, bool weekly = false, Func<PlayerProgress, SocialState, bool> open = null)
        {
            Id = id; Text = text; Metric = metric; Goal = goal; Reward = reward; Weekly = weekly; Open = open;
        }
    }

    /// <summary>One challenge on the board: which, the number it started from, done.</summary>
    public struct ChallengeSlot
    {
        public int Def;
        public double Base;
        public bool Done;
    }

    /// <summary>The challenge board (saved): today's three, this week's one, the streak.</summary>
    public sealed class ChallengeBoard
    {
        public const int DailyCount = 3;
        public int Day = int.MinValue, Week = int.MinValue;
        public ChallengeSlot[] Daily = { Empty, Empty, Empty };
        public ChallengeSlot Weekly = Empty;
        /// <summary>No challenge (before the first draw).</summary>
        public static readonly ChallengeSlot Empty = new ChallengeSlot { Def = -1, Done = true };
        /// <summary>Days in a row with at least one daily done; the best ever; the last day that counted.</summary>
        public int Streak, BestStreak, LastStreakDay = int.MinValue;
        /// <summary>Missed days the streak can absorb without restarting (gentle: earned back every 7-day streak).</summary>
        public int RestDays = 1;
        /// <summary>Lifetime: dailies and weeklies done, days with all three done, credits paid.</summary>
        public int DailiesDone, WeekliesDone, PerfectDays, Paid;
        /// <summary>The streak milestones already paid (bit n = Milestones[n]) this streak.</summary>
        public int MilestonesPaid;
        public bool AllThreePaid;

        public ChallengeBoard Clone()
        {
            var c = (ChallengeBoard)MemberwiseClone();
            c.Daily = (ChallengeSlot[])Daily.Clone();
            return c;
        }
    }

    /// <summary>What changed in one `Check` (for the HUD toasts).</summary>
    public struct ChallengeNews
    {
        public int Completed;
        public int Paid;
        /// <summary>A daily / the weekly just completed (the newest), or -1.</summary>
        public int LastDef;
        public bool AllThree, StreakGrew;
        public int Milestone;
        public bool Any => Completed > 0 || Milestone > 0;
    }

    /// <summary>
    /// Round 7 phase 28: three daily challenges drawn from every activity, a bigger weekly one, and a streak with gentle
    /// rewards. Days are calendar days on the device (`Bank.Day`), weeks start on Monday. Rewards are in-game credits paid
    /// the moment a challenge is done. Missing a day never takes anything away: a rest day covers it, and if those are
    /// used up the streak just starts again (the best streak and every reward stay).
    /// </summary>
    public static class Challenges
    {
        const double KM = 1000 * Records.PointsPerMetre, M = Records.PointsPerMetre;

        public const int AllThreeBonus = 250;
        public const int MaxRestDays = 2;
        public static readonly int[] Milestones = { 3, 7, 14, 30 };
        public static readonly int[] MilestoneBonus = { 300, 800, 1500, 3000 };

        static bool Races(PlayerProgress p, SocialState s) => RaceSeries.IsUnlocked(p);
        static bool Dog(PlayerProgress p, SocialState s) => s.HasDog;
        static bool Towing(PlayerProgress p, SocialState s) => p.Log.Has("towJobs");
        static bool OwnsTruck(PlayerProgress p, SocialState s) => p.Round7?.Hustle?.TruckIssued ?? false;
        static bool HasDogToDrive(PlayerProgress p, SocialState s) => s.HasDog;

        public static readonly IReadOnlyList<ChallengeDef> All = new[]
        {
            // Daily.
            new ChallengeDef("drive3", "Drive 3 km", ChallengeMetric.DriveMetres, 3000, 150),
            new ChallengeDef("drive8", "Drive 8 km", ChallengeMetric.DriveMetres, 8000, 250),
            new ChallengeDef("run800", "Cover 800 m on foot", ChallengeMetric.RunMetres, 800, 150),
            new ChallengeDef("hustle300", "Earn ¢300 on the side (hustles, fish, favours)", ChallengeMetric.HustleCredits, 300, 200),
            new ChallengeDef("jobpay600", "Earn ¢600 from jobs", ChallengeMetric.JobPayCredits, 600, 200),
            new ChallengeDef("fish1", "Catch a fish off Sundial Pier", ChallengeMetric.FishCaught, 1, 150),
            new ChallengeDef("fish3", "Catch 3 fish", ChallengeMetric.FishCaught, 3, 250),
            new ChallengeDef("baskets5", "Sink 5 baskets at the Ember Hill half-court", ChallengeMetric.Baskets, 5, 150),
            new ChallengeDef("workout1", "Finish a workout at the beach gym", ChallengeMetric.Workouts, 1, 150),
            new ChallengeDef("meal1", "Grab a bite from a street-food stand", ChallengeMetric.Meals, 1, 100),
            new ChallengeDef("delivery2", "Finish 2 food deliveries", ChallengeMetric.Deliveries, 2, 250),
            new ChallengeDef("tow1", "Finish a tow job", ChallengeMetric.Tows, 1, 250, false, Towing),
            new ChallengeDef("jobs2", "Finish 2 jobs", ChallengeMetric.Jobs, 2, 250),
            new ChallengeDef("race1", "Win a street race", ChallengeMetric.RacesWon, 1, 300, false, Races),
            new ChallengeDef("photo1", "Take a photo in photo mode", ChallengeMetric.Photos, 1, 100),
            new ChallengeDef("sticker1", "Save a photo with a sticker or frame", ChallengeMetric.DecoratedPhotos, 1, 150),
            new ChallengeDef("hangout1", "Hang out with a friend", ChallengeMetric.Hangouts, 1, 200),
            new ChallengeDef("pats3", "Give your dog 3 pats", ChallengeMetric.DogPats, 3, 100, false, Dog),
            new ChallengeDef("dogride1", "Take your dog for a drive", ChallengeMetric.DogRides, 1, 150, false, HasDogToDrive),
            new ChallengeDef("help1", "Help someone out in a street event", ChallengeMetric.StreetHelps, 1, 200),
            new ChallengeDef("meet1", "Show a car at the Ironside night meet", ChallengeMetric.Meets, 1, 200),
            new ChallengeDef("cab1", "Take a cab ride", ChallengeMetric.TaxiRides, 1, 100),
            new ChallengeDef("rides3", "Give 3 Gullway rides", ChallengeMetric.RideshareRides, 3, 250),
            new ChallengeDef("goals3", "Score 3 goals at street soccer", ChallengeMetric.SoccerGoals, 3, 150),
            new ChallengeDef("clinic1", "Run a pickup clinic at the beach pitch", ChallengeMetric.Clinics, 1, 200),
            new ChallengeDef("comp1", "Skate a judged run at Sundial Sessions", ChallengeMetric.CompRuns, 1, 200),
            new ChallengeDef("truck1", "Take the food truck to an event", ChallengeMetric.TruckEvents, 1, 250, false, OwnsTruck),
            new ChallengeDef("fuel1", "Fill up at a fuel station", ChallengeMetric.Refuels, 1, 100),
            // Weekly.
            new ChallengeDef("w.drive40", "Drive 40 km this week", ChallengeMetric.DriveMetres, 40000, 1500, true),
            new ChallengeDef("w.hustle2500", "Earn ¢2,500 on the side this week", ChallengeMetric.HustleCredits, 2500, 2000, true),
            new ChallengeDef("w.hangouts5", "Hang out with friends 5 times this week", ChallengeMetric.Hangouts, 5, 1500, true),
            new ChallengeDef("w.fish10", "Catch 10 fish this week", ChallengeMetric.FishCaught, 10, 1500, true),
            new ChallengeDef("w.jobs10", "Finish 10 jobs this week", ChallengeMetric.Jobs, 10, 2000, true),
            new ChallengeDef("w.rides15", "Give 15 Gullway rides this week", ChallengeMetric.RideshareRides, 15, 2000, true),
            new ChallengeDef("w.baskets40", "Sink 40 baskets this week", ChallengeMetric.Baskets, 40, 1500, true),
        };

        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].Id == id) return i;
            return -1;
        }

        public static int Week(int day) => (int)Math.Floor((day + 3) / 7.0);

        /// <summary>The number a metric reads now (lifetime totals; distances in metres).</summary>
        public static double Measure(ChallengeMetric m, PlayerProgress p, SocialState s)
        {
            switch (m)
            {
                case ChallengeMetric.DriveMetres: return p.Career.Driven / M;
                case ChallengeMetric.RunMetres: return p.Career.Run / M;
                case ChallengeMetric.HustleCredits: return p.Books.Total(LedgerCategory.SideHustle);
                case ChallengeMetric.JobPayCredits: return p.Books.Total(LedgerCategory.JobPay);
                case ChallengeMetric.FishCaught:
                {
                    int n = 0;
                    foreach (var kv in p.Life.FishLog) n += kv.Value.Count;
                    return n;
                }
                case ChallengeMetric.Baskets: return p.Life.Baskets;
                case ChallengeMetric.Workouts: return p.Life.Workouts;
                case ChallengeMetric.Meals: return p.Life.Meals;
                case ChallengeMetric.Meets: return p.Life.Meets;
                case ChallengeMetric.Deliveries: return p.Log.Deliveries;
                case ChallengeMetric.Tows: return p.Log.Tows;
                case ChallengeMetric.Jobs: return p.CompletedJobs;
                case ChallengeMetric.RacesWon: return s.RacesWon;
                case ChallengeMetric.Photos: return p.Career.Photos;
                case ChallengeMetric.Hangouts: return Friends.TotalHangouts(s);
                case ChallengeMetric.DogPats: return s.DogPats;
                case ChallengeMetric.StreetHelps: return StreetEvents.Done(p.Life);
                case ChallengeMetric.TaxiRides: return p.Log.TaxiRides;
                case ChallengeMetric.DogRides: return s.DogRides;
                case ChallengeMetric.DecoratedPhotos: return s.DecoratedPhotos;
                case ChallengeMetric.RideshareRides: return p.Round7?.Hustle?.RideLifetime.Rides ?? 0;
                case ChallengeMetric.SoccerGoals: return p.Round7?.Hustle?.Goals ?? 0;
                case ChallengeMetric.Clinics: return p.Round7?.Hustle?.Clinics ?? 0;
                case ChallengeMetric.CompRuns: return p.Round7?.Hustle?.CompRuns ?? 0;
                case ChallengeMetric.TruckEvents: return p.Round7?.Hustle?.TruckEvents ?? 0;
                case ChallengeMetric.Refuels: return p.Round7?.Hustle?.Refuels ?? 0;
                default: return 0;
            }
        }

        public static bool IsOpen(ChallengeDef d, PlayerProgress p, SocialState s)
        {
            if (d.Open == null) return true;
            try { return d.Open(p, s); } catch { return false; }
        }

        /// <summary>How far along a slot is, 0...goal.</summary>
        public static double Progress(ChallengeSlot slot, PlayerProgress p, SocialState s)
        {
            if (slot.Def < 0 || slot.Def >= All.Count) return 0;
            var d = All[slot.Def];
            if (slot.Done) return d.Goal;
            return Math.Max(0, Math.Min(d.Goal, Measure(d.Metric, p, s) - slot.Base));
        }

        /// <summary>"1.2 / 3 km", "2 / 5", "¢120 / ¢300".</summary>
        public static string ProgressText(ChallengeSlot slot, PlayerProgress p, SocialState s)
        {
            if (slot.Def < 0 || slot.Def >= All.Count) return "";
            var d = All[slot.Def];
            double v = Progress(slot, p, s);
            switch (d.Metric)
            {
                case ChallengeMetric.DriveMetres: return d.Goal >= 1000 ? $"{v / 1000:0.0} / {d.Goal / 1000:0} km" : $"{v:0} / {d.Goal:0} m";
                case ChallengeMetric.RunMetres: return $"{v:0} / {d.Goal:0} m";
                case ChallengeMetric.HustleCredits:
                case ChallengeMetric.JobPayCredits: return $"¢{v:N0} / ¢{d.Goal:N0}";
                default: return $"{v:0} / {d.Goal:0}";
            }
        }

        /// <summary>Draws `count` different open challenges for a day or week (deterministic for the seed, no two on the
        /// same metric). Allocates: called once a day.</summary>
        public static List<int> Draw(int seed, bool weekly, int count, PlayerProgress p, SocialState s)
        {
            var pool = new List<int>();
            for (int i = 0; i < All.Count; i++) if (All[i].Weekly == weekly && IsOpen(All[i], p, s)) pool.Add(i);
            var rng = new SplitMix64(unchecked((ulong)(seed * 2654435761L) ^ (weekly ? 0x9E3779B97F4A7C15UL : 0x1234567UL)));
            var picked = new List<int>(count);
            var metrics = new List<ChallengeMetric>(count);
            while (picked.Count < count && pool.Count > 0)
            {
                int k = (int)(rng.Next() % (ulong)pool.Count);
                int def = pool[k];
                pool.RemoveAt(k);
                if (metrics.Contains(All[def].Metric)) continue;
                metrics.Add(All[def].Metric);
                picked.Add(def);
            }
            return picked;
        }

        /// <summary>A new day (and maybe a new week): fresh challenges, counted from now. The streak isn't touched here
        /// (only finishing a daily moves it). Returns true when the board changed.</summary>
        public static bool Refresh(ChallengeBoard b, PlayerProgress p, SocialState s, int day)
        {
            bool changed = false;
            if (b.Day != day)
            {
                var picks = Draw(day, false, ChallengeBoard.DailyCount, p, s);
                for (int i = 0; i < ChallengeBoard.DailyCount; i++)
                {
                    int def = i < picks.Count ? picks[i] : -1;
                    b.Daily[i] = new ChallengeSlot { Def = def, Base = def >= 0 ? Measure(All[def].Metric, p, s) : 0, Done = def < 0 };
                }
                b.Day = day;
                b.AllThreePaid = false;
                changed = true;
            }
            int week = Week(day);
            if (b.Week != week)
            {
                var picks = Draw(week, true, 1, p, s);
                int def = picks.Count > 0 ? picks[0] : -1;
                b.Weekly = new ChallengeSlot { Def = def, Base = def >= 0 ? Measure(All[def].Metric, p, s) : 0, Done = def < 0 };
                b.Week = week;
                changed = true;
            }
            return changed;
        }

        /// <summary>Marks what's done since the last call and pays for it (rewards, the all-three bonus, streak
        /// milestones). Allocation-free; call every second or so. `now` is play time (the books' clock).</summary>
        public static ChallengeNews Check(ChallengeBoard b, PlayerProgress p, SocialState s, int day, double now)
        {
            var news = new ChallengeNews { LastDef = -1 };
            if (b.Day != day || b.Week != Week(day)) Refresh(b, p, s, day);
            int doneToday = 0;
            for (int i = 0; i < ChallengeBoard.DailyCount; i++)
            {
                var slot = b.Daily[i];
                if (slot.Def < 0) { doneToday++; continue; }
                // A count that starts again (a weekly tally) moves the start down with it, so progress is never lost.
                if (!slot.Done) { double m0 = Measure(All[slot.Def].Metric, p, s); if (m0 < slot.Base) { slot.Base = m0; b.Daily[i] = slot; } }
                if (!slot.Done && Measure(All[slot.Def].Metric, p, s) - slot.Base >= All[slot.Def].Goal - 1e-9)
                {
                    slot.Done = true;
                    b.Daily[i] = slot;
                    b.DailiesDone++;
                    Pay(b, p, All[slot.Def].Reward, "Daily challenge: " + All[slot.Def].Text, now, ref news);
                    news.Completed++;
                    news.LastDef = slot.Def;
                    if (CountStreak(b, day)) news.StreakGrew = true;
                }
                if (b.Daily[i].Done) doneToday++;
            }
            if (doneToday == ChallengeBoard.DailyCount && !b.AllThreePaid && HasReal(b))
            {
                b.AllThreePaid = true;
                b.PerfectDays++;
                news.AllThree = true;
                Pay(b, p, AllThreeBonus, "All three daily challenges", now, ref news);
            }
            var w = b.Weekly;
            if (w.Def >= 0 && !w.Done) { double m1 = Measure(All[w.Def].Metric, p, s); if (m1 < w.Base) { w.Base = m1; b.Weekly = w; } }
            if (w.Def >= 0 && !w.Done && Measure(All[w.Def].Metric, p, s) - w.Base >= All[w.Def].Goal - 1e-9)
            {
                w.Done = true;
                b.Weekly = w;
                b.WeekliesDone++;
                Pay(b, p, All[w.Def].Reward, "Weekly challenge: " + All[w.Def].Text, now, ref news);
                news.Completed++;
                news.LastDef = w.Def;
            }
            // Streak milestones (paid once each per streak).
            for (int m = 0; m < Milestones.Length; m++)
            {
                if (b.Streak < Milestones[m] || (b.MilestonesPaid & (1 << m)) != 0) continue;
                b.MilestonesPaid |= 1 << m;
                news.Milestone = Milestones[m];
                Pay(b, p, MilestoneBonus[m], $"{Milestones[m]}-day challenge streak", now, ref news);
            }
            return news;
        }

        static bool HasReal(ChallengeBoard b)
        {
            for (int i = 0; i < ChallengeBoard.DailyCount; i++) if (b.Daily[i].Def >= 0) return true;
            return false;
        }

        static void Pay(ChallengeBoard b, PlayerProgress p, int amount, string note, double now, ref ChallengeNews news)
        {
            p.Earn(amount, LedgerCategory.Prizes, note, now);
            b.Paid += amount;
            news.Paid += amount;
        }

        /// <summary>The first daily done on `day` counts the day for the streak. A gap of missed days uses rest days; with
        /// none left the streak restarts at 1 (nothing paid is taken back; the best streak stays). True if it counted.</summary>
        public static bool CountStreak(ChallengeBoard b, int day)
        {
            if (b.LastStreakDay == day) return false;
            int missed = b.LastStreakDay == int.MinValue ? 0 : day - b.LastStreakDay - 1;
            if (b.LastStreakDay != int.MinValue && day < b.LastStreakDay) missed = 0;   // the clock went back: just count it
            if (b.Streak == 0 || b.LastStreakDay == int.MinValue) b.Streak = 1;
            else if (missed <= 0) b.Streak++;
            else if (missed <= b.RestDays) { b.RestDays -= missed; b.Streak++; }
            else { b.Streak = 1; b.MilestonesPaid = 0; }
            b.LastStreakDay = day;
            if (b.Streak % 7 == 0) b.RestDays = Math.Min(MaxRestDays, b.RestDays + 1);
            b.BestStreak = Math.Max(b.BestStreak, b.Streak);
            return true;
        }

        /// <summary>What the streak line says (kind words either way).</summary>
        public static string StreakText(ChallengeBoard b, int day)
        {
            if (b.Streak <= 0) return "Finish any daily challenge to start a streak.";
            bool today = b.LastStreakDay == day;
            int missed = day - b.LastStreakDay - 1;
            string rest = b.RestDays == 1 ? "1 rest day" : $"{b.RestDays} rest days";
            if (today) return $"{b.Streak}-day streak (best {b.BestStreak}). Today counts. {rest} banked.";
            if (missed <= 0) return $"{b.Streak}-day streak (best {b.BestStreak}). Finish one today to keep it growing.";
            if (missed <= b.RestDays) return $"{b.Streak}-day streak, covered by rest days. Finish one today to carry on.";
            return $"Welcome back! Your best streak is {b.BestStreak}. Finish one today to start a new one.";
        }

        /// <summary>The next milestone and its bonus, or null after the last.</summary>
        public static (int days, int bonus)? NextMilestone(ChallengeBoard b)
        {
            for (int m = 0; m < Milestones.Length; m++) if (b.Streak < Milestones[m]) return (Milestones[m], MilestoneBonus[m]);
            return null;
        }
    }
}
