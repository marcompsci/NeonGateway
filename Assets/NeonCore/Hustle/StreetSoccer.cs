using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum KickResult { Goal, Saved, Post, Wide, Over }

    /// <summary>
    /// Round 7 phase 18: street soccer at the Sundial Beach pitch. A five-kick penalty shootout against the keeper (aim
    /// with a swipe or the stick, set power on a timing meter: too soft and he gets to it, too hard and it sails), and a
    /// keepie-uppie juggle (tap as the ball drops to your foot; it speeds up). Daily bests and small capped prizes, like
    /// the half-court. Plus a side gig: coach an adult pickup clinic once a day (a passing drill), paid per player.
    /// The pitch's points come from the world (named "pitch_center", "goal_a", "goal_b", "penalty_spot"); these are the
    /// fallbacks on the beach sand.
    /// </summary>
    public static class StreetSoccer
    {
        public const int Kicks = 5;
        public const int CreditsPerGoal = 8, CreditsPerTouch = 1, DailyBestBonus = 30, DailyCap = 120;
        public const double UseRadius = 110;

        static readonly Vec2 FallbackSpot = LifeSpots.P(108.0, 57.6), FallbackCenter = LifeSpots.P(108.0, 55.5);

        /// <summary>A named pitch point from the world ("pitch_center", "goal_a", "goal_b", "penalty_spot"), or null.</summary>
        public static Vec2? Point(string name)
        {
            var pts = Round7Places.PitchPoints;
            return pts != null && pts.TryGetValue(name, out var v) ? v : (Vec2?)null;
        }

        /// <summary>Where the kicker stands (the world's penalty spot, or a spot on the sand).</summary>
        public static Vec2 PenaltySpot => Point("penalty_spot") ?? FallbackSpot;
        public static Vec2 PitchCenter => Point("pitch_center") ?? FallbackCenter;
        /// <summary>The goal the penalties are taken at.</summary>
        public static Vec2 Goal => Point("goal_a") ?? PenaltySpot + new Vec2(-6 * 12.8, 0);

        /// <summary>Power where the shot is clean; above it the aim drifts and the ball rises.</summary>
        public const double SweetPower = 0.75;
        /// <summary>How far the keeper reaches either side of where he dives (goal half-widths), and how high (0 ground, 1 bar).</summary>
        public const double KeeperReach = 0.42, KeeperHeight = 0.72;

        /// <summary>The power meter, 0...1, `t` seconds in (a triangle wave; one up-and-down every 1.4 s).</summary>
        public static double PowerMeter(double t)
        {
            const double period = 1.4;
            double x = ((t % period) + period) % period / period;
            return x < 0.5 ? x * 2 : 2 - x * 2;
        }

        /// <summary>Where the keeper dives for kick `n` (-1 left, 0 stays, +1 right): he guesses, leaning toward the side the
        /// player has shot at most so far this round (he's watched you).</summary>
        public static int KeeperDive(ulong seed, int n, int leftShots, int rightShots)
        {
            var rng = new SplitMix64(seed * 0xBF58476D1CE4E5B9UL + (ulong)n * 31 + 5);
            double u = LifeRandom.Unit(ref rng);
            double lean = leftShots == rightShots ? 0 : leftShots > rightShots ? -0.15 : 0.15;
            double left = 0.38 - lean, stay = 0.24;
            return u < left ? -1 : u < left + stay ? 0 : 1;
        }

        /// <summary>
        /// One kick: aim `x` (-1 left post ... +1 right post), `y` (0 ground ... 1 the bar), `power` 0...1, against a keeper
        /// diving to `dive`. Over the sweet power the aim drifts outward and up (`drift` from the seed picks how). Weak shots
        /// are easy saves anywhere he can reach; a firm shot just inside his reach beats him; corners up high are unreachable.
        /// </summary>
        public static KickResult Kick(double x, double y, double power, int dive, double drift = 0.5)
        {
            x = Math.Max(-1.3, Math.Min(1.3, x));
            y = Math.Max(0, Math.Min(1.3, y));
            power = Math.Max(0, Math.Min(1, power));
            double over = Math.Max(0, power - SweetPower);
            double ax = x + Math.Sign(x == 0 ? drift - 0.5 : x) * over * 0.9 * (0.5 + drift);
            double ay = y + over * 1.6;
            if (power < 0.2) ay = 0;
            if (Math.Abs(ax) > 1.04) return KickResult.Wide;
            if (ay > 1.04) return KickResult.Over;
            if (Math.Abs(ax) > 0.96 || ay > 0.96) return KickResult.Post;
            double gap = Math.Abs(ax - dive * 0.6);
            bool reach = gap <= KeeperReach && ay <= KeeperHeight + (dive == 0 ? 0.25 : 0);
            if (!reach) return KickResult.Goal;
            // In reach: soft shots are saved; firm ones at the edge of his reach squeeze past.
            if (power < 0.45) return KickResult.Saved;
            if (gap > KeeperReach * 0.65 && power >= 0.6) return KickResult.Goal;
            return KickResult.Saved;
        }

        public static string Say(KickResult r)
        {
            switch (r)
            {
                case KickResult.Goal: return "GOAL!";
                case KickResult.Saved: return "Saved!";
                case KickResult.Post: return "Off the post!";
                case KickResult.Wide: return "Wide.";
                default: return "Over the bar.";
            }
        }

        static void NewDay(HustleState h, int day)
        {
            if (h.SoccerDay == day) return;
            h.SoccerDay = day; h.PenaltyDailyBest = 0; h.JuggleDailyBest = 0; h.SoccerPaidToday = 0;
        }

        static int Pay(PlayerProgress p, int prize, string note, double now)
        {
            var h = p.Round7.Hustle;
            prize = Math.Max(0, Math.Min(prize, DailyCap - h.SoccerPaidToday));
            if (prize <= 0) return 0;
            h.SoccerPaidToday += prize;
            p.Earn(prize, LedgerCategory.Prizes, note, now);
            Dashboard.AddHustle(p, HustleKind.Soccer, prize);
            return prize;
        }

        /// <summary>Files a shootout: bests, totals and the prize (8 per goal, +30 for a new daily best, at most 120 a day
        /// across penalties and juggling). Returns the credits paid.</summary>
        public static int RecordShootout(PlayerProgress p, int day, int goals, int kicks, double now)
        {
            var h = p.Round7.Hustle;
            NewDay(h, day);
            bool best = goals > h.PenaltyDailyBest;
            if (best) h.PenaltyDailyBest = goals;
            h.PenaltyBest = Math.Max(h.PenaltyBest, goals);
            h.Goals += Math.Max(0, goals);
            h.Kicks += Math.Max(0, kicks);
            return Pay(p, goals * CreditsPerGoal + (best && goals > 0 ? DailyBestBonus : 0), $"Beach penalties: {goals}/{kicks}", now);
        }

        public static int RecordJuggle(PlayerProgress p, int day, int touches, double now)
        {
            var h = p.Round7.Hustle;
            NewDay(h, day);
            bool best = touches > h.JuggleDailyBest;
            if (best) h.JuggleDailyBest = touches;
            h.JuggleBest = Math.Max(h.JuggleBest, touches);
            return Pay(p, touches * CreditsPerTouch + (best && touches >= 5 ? DailyBestBonus : 0), $"Keepie-uppies: {touches}", now);
        }
    }

    /// <summary>A shootout in progress: five kicks against the keeper.</summary>
    public sealed class Shootout
    {
        public int Taken { get; private set; }
        public int Goals { get; private set; }
        public KickResult? Last { get; private set; }
        public int LastDive { get; private set; }
        public double AimX, AimY = 0.4;
        /// <summary>Seconds into the power meter (reset after each kick).</summary>
        public double T;
        public bool Done => Taken >= StreetSoccer.Kicks;
        public double Power => StreetSoccer.PowerMeter(T);
        readonly ulong seed;
        int lefts, rights;

        public Shootout(ulong seed) { this.seed = seed; }

        public void Advance(double dt) { if (!Done) T += Math.Max(0, dt); }

        public void Aim(double x, double y) { AimX = Math.Max(-1.2, Math.Min(1.2, x)); AimY = Math.Max(0, Math.Min(1.2, y)); }

        /// <summary>Kicks with the meter's power now.</summary>
        public KickResult Shoot() => ShootWith(Power);

        public KickResult ShootWith(double power)
        {
            if (Done) return KickResult.Wide;
            int dive = StreetSoccer.KeeperDive(seed, Taken, lefts, rights);
            var rng = new SplitMix64(seed + (ulong)Taken * 977);
            var r = StreetSoccer.Kick(AimX, AimY, power, dive, LifeRandom.Unit(ref rng));
            if (AimX < -0.2) lefts++; else if (AimX > 0.2) rights++;
            LastDive = dive;
            Last = r;
            Taken++;
            if (r == KickResult.Goal) Goals++;
            T = 0;
            return r;
        }
    }

    /// <summary>Keepie-uppie: the ball rises and falls; tap as it reaches your foot. Each touch speeds it up a little
    /// (a perfect one barely); a mistimed tap or a missed ball ends it.</summary>
    public sealed class Juggle
    {
        public const double FirstInterval = 1.1, MinInterval = 0.5, Window = 0.13, Perfect = 0.05;
        public int Touches { get; private set; }
        public int Perfects { get; private set; }
        public double Interval { get; private set; } = FirstInterval;
        public double T { get; private set; }
        public bool Done { get; private set; }

        /// <summary>The ball's height, 0 (at the foot) ... 1 (top of the bounce).</summary>
        public double Height { get { double x = Math.Min(1, T / Interval); return 4 * x * (1 - x); } }

        public void Advance(double dt)
        {
            if (Done) return;
            T += Math.Max(0, dt);
            if (T > Interval + Window) Done = true;
        }

        /// <summary>A tap now. True when it kept the ball up.</summary>
        public bool Tap()
        {
            if (Done) return false;
            double gap = Math.Abs(T - Interval);
            if (gap > Window) { Done = true; return false; }
            Touches++;
            bool perfect = gap <= Perfect;
            if (perfect) Perfects++;
            Interval = Math.Max(MinInterval, Interval * (perfect ? 0.99 : 0.95));
            T = 0;
            return true;
        }
    }

    /// <summary>
    /// The pickup clinic: an hour coaching adults at the beach pitch, once a day. Players pay a fee each; the pitch
    /// permit is paid out of it. The drill: call the pass (LEFT, RIGHT or THROUGH) as each one comes up; a sharp session
    /// earns tips and word of mouth, so more people come next time.
    /// </summary>
    public sealed class Clinic
    {
        public const int Calls = 8, FeePerPlayer = 20, Permit = 40, TipPerPlayer = 5, MaxPlayers = 12;
        public const double CallSeconds = 1.6;
        public static readonly string[] CallNames = { "LEFT", "RIGHT", "THROUGH" };

        public int Index { get; private set; }
        public int Score { get; private set; }
        public double T { get; private set; }
        public bool Done => Index >= Calls;
        public int Current => Done ? -1 : sequence[Index];
        public bool? LastRight { get; private set; }
        readonly int[] sequence = new int[Calls];

        public Clinic(ulong seed)
        {
            var rng = new SplitMix64(seed * 0x94D049BB133111EBUL + 11);
            for (int i = 0; i < Calls; i++) sequence[i] = LifeRandom.Below(ref rng, CallNames.Length);
        }

        public static int Players(int rep) => Math.Min(MaxPlayers, 4 + Math.Max(0, rep) / 12);

        public void Advance(double dt)
        {
            if (Done) return;
            T += Math.Max(0, dt);
            if (T >= CallSeconds) { Index++; T = 0; LastRight = false; }
        }

        public bool Call(int choice)
        {
            if (Done) return false;
            bool right = choice == sequence[Index];
            if (right) Score++;
            LastRight = right;
            Index++;
            T = 0;
            return right;
        }

        /// <summary>The money for a clinic of `players` that scored `score` of 8: fees − the permit + tips if it went well.</summary>
        public static (int fees, int tips, int profit) Earnings(int players, int score)
        {
            int fees = players * FeePerPlayer;
            int tips = score >= 6 ? players * TipPerPlayer : 0;
            return (fees, tips, fees + tips - Permit);
        }

        public static bool CanRun(HustleState h, int day) => h.ClinicDay != day;

        /// <summary>Files a finished clinic (once a day): pays the profit, moves word of mouth. Returns the profit.</summary>
        public static int Record(PlayerProgress p, int day, int score, double now)
        {
            var h = p.Round7.Hustle;
            if (h.ClinicDay == day) return 0;
            int players = Players(h.ClinicRep);
            var (fees, tips, profit) = Earnings(players, score);
            h.ClinicDay = day;
            h.Clinics++;
            h.ClinicEarned += profit;
            h.ClinicRep = Math.Min(100, Math.Max(0, h.ClinicRep + (int)Math.Round((score / (double)Calls - 0.5) * 24, MidpointRounding.AwayFromZero)));
            p.Earn(fees + tips, LedgerCategory.SideHustle, $"Pickup clinic: {players} players", now);
            p.Earn(-Permit, LedgerCategory.BusinessCosts, "Beach pitch permit", now);
            Dashboard.AddHustle(p, HustleKind.Coaching, profit);
            return profit;
        }

        public const string Lesson = "Coaching as a small business: revenue is price × players; the pitch permit is a fixed cost you pay however many come. A session people enjoy earns tips and word of mouth, so more players come next time: happy customers are the cheapest marketing there is.";
    }
}
