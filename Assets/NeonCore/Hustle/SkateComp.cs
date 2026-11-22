using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>An original rival on the Sundial comp circuit.</summary>
    public readonly struct CompRival
    {
        public readonly string Name, Style;
        /// <summary>Their typical judged run (0...100) and how much it varies.</summary>
        public readonly double Skill, Spread;
        public CompRival(string name, string style, double skill, double spread) { Name = name; Style = style; Skill = skill; Spread = spread; }
    }

    /// <summary>A line in the comp's results table.</summary>
    public struct CompEntry
    {
        public string Name;
        public double Best;
        public bool IsPlayer;
    }

    /// <summary>
    /// Round 7 phase 19: Sundial Sessions, the weekly skate comp at the Sundial skate plaza. Enter in the Hustle app (a
    /// small entry fee), then skate three lines at the plaza (the same 60-second line and scoring as always). Three judges
    /// score each run out of 100 from its points and variety (airs, grinds, board tricks); your best run counts. Five
    /// rivals (all invented) skate the same week; the top three split the prize pool (the entry fees plus a sponsor's
    /// purse), and places earn season points. Every result depends on how you skate: the rivals' runs are fixed for the
    /// week, so practice pays. Skill comp, not chance.
    /// </summary>
    public static class SkateComp
    {
        public const string Name = "Sundial Sessions";
        public const int Runs = 3, EntryFee = 60, Sponsor = 400, SeasonWeeks = 8;
        public static readonly double[] Split = { 0.5, 0.3, 0.2 };
        public static readonly int[] PlacePoints = { 10, 6, 4, 3, 2, 1 };

        public static readonly CompRival[] Rivals =
        {
            new CompRival("Tavi Brook", "smooth lines, big carves", 52, 7),
            new CompRival("Nell Marsh", "ledge technician", 58, 6),
            new CompRival("Dez Amaro", "fast and loose", 63, 10),
            new CompRival("Rumi Castell", "flip-trick wizard", 69, 6),
            new CompRival("Koa Lindgren", "the local legend", 74, 5),
        };

        public static int Pool => Sponsor + EntryFee * (Rivals.Length + 1);

        /// <summary>The three judges' scores for a run, and their average (each 0...100, one decimal).</summary>
        public static double Judge(int score, int airs, int grinds, int tricks, ulong seed, double[] judges = null)
        {
            double basePart = 100 * (1 - Math.Exp(-Math.Max(0, score) / 2500.0));
            int variety = (airs > 0 ? 1 : 0) + (grinds > 0 ? 1 : 0) + (tricks > 0 ? 1 : 0);
            double raw = Math.Min(100, basePart * 0.88 + variety * 4);
            var rng = new SplitMix64(seed * 0x9E3779B97F4A7C15UL + 0x5EE5);
            double sum = 0;
            for (int k = 0; k < 3; k++)
            {
                double j = Math.Round(Math.Min(100, Math.Max(0, raw + (LifeRandom.Unit(ref rng) - 0.5) * 5)), 1, MidpointRounding.AwayFromZero);
                if (judges != null && k < judges.Length) judges[k] = j;
                sum += j;
            }
            return Math.Round(sum / 3, 1, MidpointRounding.AwayFromZero);
        }

        public static double RivalRun(int week, int rival, int run)
        {
            var r = Rivals[rival];
            var rng = new SplitMix64((ulong)Math.Max(0, week) * 7919UL + (ulong)rival * 104729UL + (ulong)run * 31 + 1);
            double v = r.Skill + (LifeRandom.Unit(ref rng) - 0.5) * 2 * r.Spread;
            return Math.Round(Math.Min(100, Math.Max(0, v)), 1, MidpointRounding.AwayFromZero);
        }

        public static double RivalBest(int week, int rival)
        {
            double b = 0;
            for (int i = 0; i < Runs; i++) b = Math.Max(b, RivalRun(week, rival, i));
            return b;
        }

        /// <summary>The week's table, best first (the player in it when `playerBest` is given). Ties go to the earlier run
        /// on the list (the rivals, who skated first).</summary>
        public static List<CompEntry> Table(int week, double? playerBest)
        {
            var list = new List<CompEntry>(Rivals.Length + 1);
            for (int i = 0; i < Rivals.Length; i++) list.Add(new CompEntry { Name = Rivals[i].Name, Best = RivalBest(week, i) });
            if (playerBest is double pb) list.Add(new CompEntry { Name = "You", Best = pb, IsPlayer = true });
            // Stable sort, best first.
            for (int i = 1; i < list.Count; i++)
            {
                var x = list[i]; int j = i - 1;
                while (j >= 0 && list[j].Best < x.Best) { list[j + 1] = list[j]; j--; }
                list[j + 1] = x;
            }
            return list;
        }

        public static int Prize(int place) => place >= 1 && place <= Split.Length ? (int)Math.Round(Pool * Split[place - 1], MidpointRounding.AwayFromZero) : 0;
        public static int Points(int place) => place >= 1 && place <= PlacePoints.Length ? PlacePoints[place - 1] : 0;
        public static int Season(int week) => Math.Max(0, week) / SeasonWeeks;

        /// <summary>A rival's season points so far (weeks of this season up to `week`, the player's results counted in the
        /// weeks they skated).</summary>
        public static int RivalSeasonPoints(int week, int rival, HustleState h)
        {
            int pts = 0;
            for (int w = Season(week) * SeasonWeeks; w <= week; w++)
            {
                double? me = h != null && h.CompWeek == w && h.CompFiled ? Best(h) : (double?)null;
                var t = Table(w, me);
                for (int i = 0; i < t.Count; i++) if (!t[i].IsPlayer && t[i].Name == Rivals[rival].Name) { pts += Points(i + 1); break; }
            }
            return pts;
        }

        public static double Best(HustleState h)
        {
            double b = 0;
            for (int i = 0; i < Math.Min(h.CompRuns, Runs); i++) b = Math.Max(b, h.CompScores[i]);
            return b;
        }

        public static bool Entered(HustleState h, int week) => h.CompWeek == week;
        public static bool Skating(HustleState h, int week) => h.CompWeek == week && h.CompRuns < Runs && !h.CompFiled;

        public enum Refusal { AlreadyEntered, NotEnoughCredits, NotEntered, Finished }

        public static Refusal? Enter(PlayerProgress p, int week, double now)
        {
            var h = p.Round7.Hustle;
            if (h.CompWeek == week) return Refusal.AlreadyEntered;
            if (p.Credits < EntryFee) return Refusal.NotEnoughCredits;
            p.Earn(-EntryFee, LedgerCategory.Fines, $"{Name} entry fee", now);
            if (Season(week) != Season(Math.Max(0, h.CompWeek))) h.SeasonPoints = 0;
            h.CompWeek = week;
            h.CompRuns = 0;
            for (int i = 0; i < Runs; i++) h.CompScores[i] = 0;
            h.CompFiled = false;
            h.CompPlace = 0;
            h.CompsEntered++;
            return null;
        }

        /// <summary>Files a judged run. After the third, the result: place, prize, season points. Returns the run's score.</summary>
        public static double RecordRun(PlayerProgress p, int week, int score, int airs, int grinds, int tricks, double now, double[] judges = null)
        {
            var h = p.Round7.Hustle;
            if (!Skating(h, week)) return -1;
            double s = Judge(score, airs, grinds, tricks, (ulong)(week * 10 + h.CompRuns) + (ulong)score, judges);
            h.CompScores[h.CompRuns] = s;
            h.CompRuns++;
            h.CompBestRun = Math.Max(h.CompBestRun, s);
            if (h.CompRuns >= Runs) File(p, week, now);
            return s;
        }

        static void File(PlayerProgress p, int week, double now)
        {
            var h = p.Round7.Hustle;
            var table = Table(week, Best(h));
            int place = 1;
            for (int i = 0; i < table.Count; i++) if (table[i].IsPlayer) { place = i + 1; break; }
            h.CompPlace = place;
            h.CompFiled = true;
            h.SeasonPoints += Points(place);
            if (place == 1) h.CompWins++;
            if (place <= 3) h.CompPodiums++;
            int prize = Prize(place);
            h.CompPrizes += prize;
            if (prize > 0) p.Earn(prize, LedgerCategory.Prizes, $"{Name}: place {place}", now);
            Dashboard.AddHustle(p, HustleKind.SkateComps, prize - EntryFee);
        }

        public static string Ordinal(int n) => n == 1 ? "1st" : n == 2 ? "2nd" : n == 3 ? "3rd" : n + "th";

        public const string Lesson = "Entry fees and prize money: entering costs a little up front, and only the top three get paid, so a comp pays off when you're good enough to place. The rivals' scores are set for the week; practise at the plaza first and enter when your lines are landing.";
    }
}
