using System;

namespace NeonCore
{
    /// <summary>Tricks on the board: ollie, kickflip, shove-it. A combo multiplies while you keep
    /// landing tricks within a couple of seconds of each other.</summary>
    public struct SkateSession : IEquatable<SkateSession>
    {
        public enum Trick { Ollie, Kickflip, Shuvit }

        public const double ComboWindow = 2.0;
        /// <summary>Board speed vs running.</summary>
        public const double SpeedMultiplier = 1.7;

        public int Score { get; private set; }
        public int Combo { get; private set; }
        /// <summary>The trick in the air, if any (Swift `air.trick`).</summary>
        public Trick? AirTrick { get; private set; }
        /// <summary>Seconds of air left (Swift `air.left`).</summary>
        public double AirLeft { get; private set; }
        // null stands for Swift's starting value 99, so the C# default struct matches `SkateSession()`.
        double? sinceLanding;
        double SinceLanding
        {
            get => sinceLanding ?? 99.0;
            set => sinceLanding = value;
        }

        public bool InAir => AirTrick != null;

        /// <summary>Starts a trick (ignored while already in the air). Returns whether it started.</summary>
        public bool Pop(Trick trick)
        {
            if (AirTrick != null) return false;
            AirTrick = trick;
            AirLeft = trick.Airtime();
            return true;
        }

        /// <summary>Advances time. Returns the points when a trick lands.</summary>
        public int? Step(double dt)
        {
            SinceLanding += dt;
            if (!(AirTrick is Trick t))
            {
                if (SinceLanding > ComboWindow) Combo = 0;
                return null;
            }
            double left = AirLeft - dt;
            if (left > 0)
            {
                AirLeft = left;
                return null;
            }
            AirTrick = null;
            AirLeft = 0;
            Combo = SinceLanding <= ComboWindow ? Combo + 1 : 1;
            SinceLanding = 0;
            int points = t.Points() * Combo;
            Score += points;
            return points;
        }

        public bool Equals(SkateSession o) =>
            Score == o.Score && Combo == o.Combo && AirTrick == o.AirTrick && (AirTrick == null || AirLeft == o.AirLeft);
        public override bool Equals(object obj) => obj is SkateSession o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Score, Combo, AirTrick);
    }

    public static class SkateTrickExtensions
    {
        public static int Points(this SkateSession.Trick t) =>
            t == SkateSession.Trick.Ollie ? 50 : t == SkateSession.Trick.Kickflip ? 150 : 100;

        public static string Label(this SkateSession.Trick t) =>
            t == SkateSession.Trick.Ollie ? "Ollie" : t == SkateSession.Trick.Kickflip ? "Kickflip" : "Shove-it";

        /// <summary>Seconds in the air.</summary>
        public static double Airtime(this SkateSession.Trick t) => t == SkateSession.Trick.Ollie ? 0.45 : 0.6;
    }
}
