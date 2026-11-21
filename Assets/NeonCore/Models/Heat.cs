using System;
using System.Linq;

namespace NeonCore
{
    /// <summary>How hot the player is with Harbor Patrol: 0...100 points, shown as 0–5 stars.</summary>
    public struct HeatState : IEquatable<HeatState>
    {
        public double Points;
        /// <summary>Seconds since any patrol last saw the player.</summary>
        public double TimeUnseen;

        public HeatState(double points)
        {
            Points = Math.Min(Math.Max(points, 0), HeatRules.MaxPoints);
            TimeUnseen = 0;
        }

        public int Stars => HeatRules.Stars(Points);
        public string Label => HeatRules.Labels[Stars];

        public bool Equals(HeatState o) => Points == o.Points && TimeUnseen == o.TimeUnseen;
        public override bool Equals(object obj) => obj is HeatState o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Points, TimeUnseen);
    }

    public enum HeatEventKind { WallHit, PatrolHit, MissionEvent }

    public readonly struct HeatEvent : IEquatable<HeatEvent>
    {
        public readonly HeatEventKind Kind;
        /// <summary>Points for `MissionEvent`.</summary>
        public readonly double Points;

        HeatEvent(HeatEventKind kind, double points)
        {
            Kind = kind;
            Points = points;
        }

        public static readonly HeatEvent WallHit = new HeatEvent(HeatEventKind.WallHit, 0);
        public static readonly HeatEvent PatrolHit = new HeatEvent(HeatEventKind.PatrolHit, 0);
        /// <summary>Set per job, e.g. grabbing a pickup.</summary>
        public static HeatEvent MissionEvent(double points) => new HeatEvent(HeatEventKind.MissionEvent, points);

        public bool Equals(HeatEvent o) => Kind == o.Kind && Points == o.Points;
        public override bool Equals(object obj) => obj is HeatEvent o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, Points);
    }

    public static class HeatRules
    {
        public const double MaxPoints = 100.0;
        /// <summary>Points needed for 1...5 stars.</summary>
        public static readonly double[] StarThresholds = { 10.0, 30.0, 50.0, 70.0, 90.0 };
        public static readonly string[] Labels = { "Calm", "Noticed", "Wanted", "Hunted", "Pursuit", "Manhunt" };

        public const double WallHit = 4.0;
        public const double PatrolHit = 15.0;
        public const double RestrictedPerSecond = 4.0;
        public const double DecayPerSecond = 8.0;
        /// <summary>Heat only starts falling after this long out of every patrol's sight.</summary>
        public const double GraceSeconds = 4.0;

        public static int Stars(double points)
        {
            // A plain loop (not LINQ): this runs several times a frame.
            int n = 0;
            for (int i = 0; i < StarThresholds.Length; i++) if (points >= StarThresholds[i]) n++;
            return n;
        }
    }

    public static class HeatSystem
    {
        public static HeatState Apply(HeatEvent e, HeatState state)
        {
            var s = state;
            switch (e.Kind)
            {
                case HeatEventKind.WallHit: s.Points += HeatRules.WallHit; break;
                case HeatEventKind.PatrolHit: s.Points += HeatRules.PatrolHit; break;
                default: s.Points += e.Points; break;
            }
            s.Points = Math.Min(Math.Max(s.Points, 0), HeatRules.MaxPoints);
            return s;
        }

        /// <summary>One time step. `seen`: a patrol can see the player right now.</summary>
        public static HeatState Step(HeatState state, double dt, bool seen, bool inRestricted, bool inSafehouse)
        {
            var s = state;
            if (inSafehouse)
            {
                s.Points = 0;
                s.TimeUnseen = 0;
                return s;
            }
            s.TimeUnseen = seen ? 0 : s.TimeUnseen + dt;
            if (inRestricted) s.Points += HeatRules.RestrictedPerSecond * dt;
            if (s.TimeUnseen > HeatRules.GraceSeconds) s.Points -= HeatRules.DecayPerSecond * dt;
            s.Points = Math.Min(Math.Max(s.Points, 0), HeatRules.MaxPoints);
            return s;
        }
    }
}
