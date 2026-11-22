using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>A bare-handed hit: left hook, right hook or a straight punch (jab).</summary>
    public enum Strike { Left, Right, Jab }

    public static class StrikeExtensions
    {
        public static readonly Strike[] AllCases = { Strike.Left, Strike.Right, Strike.Jab };

        public static string Label(this Strike s) =>
            s == Strike.Left ? "Left hook" : s == Strike.Right ? "Right hook" : "Punch";
    }

    /// <summary>Fist-fight rules (cartoon: people get knocked down, never hurt).</summary>
    public static class FistRules
    {
        /// <summary>Reach in points.</summary>
        public static double Reach(Strike s) => s == Strike.Jab ? 56 : 48;
        /// <summary>How wide the hit sweeps either side of its centre line.</summary>
        public static double HalfArc(Strike s) => s == Strike.Jab ? Math.PI / 7 : Math.PI / 4;
        /// <summary>Hooks swing round from the side they're thrown with (left is anticlockwise).</summary>
        public static double Offset(Strike s) =>
            s == Strike.Left ? Math.PI / 6 : s == Strike.Right ? -Math.PI / 6 : 0;
        /// <summary>Seconds before the next strike.</summary>
        public static double Recovery(Strike s) => s == Strike.Jab ? 0.22 : 0.36;
        /// <summary>Daze points per hit; a person goes down at `Knockdown`.</summary>
        public static double Power(Strike s) => s == Strike.Jab ? 1.2 : 1.75;
        public const double Knockdown = 3.0;
        /// <summary>Daze wears off at this many points a second.</summary>
        public const double RecoverPerSecond = 0.4;
        /// <summary>Throwing hands where someone can see it.</summary>
        public const double AssaultHeat = 4.0;
    }

    public sealed partial class City
    {
        enum FistHitKind { Person, Officer, Remote }

        /// <summary>Round 6: the player's punch power (the Strength stat; 1 = the original rules).</summary>
        public double PunchPower = 1.0;

        /// <summary>Throws a punch on foot (Swift `strike(_:)`). Hits the nearest person, officer or
        /// player in the arc in front.</summary>
        internal List<CityEvent> StrikeWith(Strike s)
        {
            if (!IsOnFoot || !(PunchCooldown <= 0)) return new List<CityEvent>();
            PunchCooldown = FistRules.Recovery(s);
            var origin = Foot.Position;
            double centre = Foot.Heading + FistRules.Offset(s);
            double reach = FistRules.Reach(s) + FootDynamics.Radius;
            double arc = FistRules.HalfArc(s);

            double? InArc(Vec2 p)
            {
                var d = p - origin;
                double dist = d.Length;
                if (!(dist <= reach && dist > 0.5)) return null;
                if (!(Math.Abs(Math.IEEERemainder(Math.Atan2(d.Y, d.X) - centre, 2 * Math.PI)) <= arc)) return null;
                return dist;
            }

            bool found = false;
            FistHitKind bestKind = FistHitKind.Person;
            int bestIndex = 0;
            string bestRemote = null;
            Vec2 bestPoint = Vec2.Zero;
            double bestDistance = 0;
            void Consider(FistHitKind kind, int index, string remote, Vec2 p)
            {
                if (InArc(p) is double d && (!found || d < bestDistance))
                {
                    found = true;
                    bestKind = kind;
                    bestIndex = index;
                    bestRemote = remote;
                    bestPoint = p;
                    bestDistance = d;
                }
            }
            for (int k = 0; k < Crowd.People.Count; k++)
                if (Crowd.People[k].IsOut) Consider(FistHitKind.Person, k, null, Crowd.People[k].Position);
            foreach (var o in Officers)
                if (!o.IsDown) Consider(FistHitKind.Officer, o.Id, null, o.Position);
            foreach (var r in Remotes)
                if (r.IsOnFoot && !r.IsDown) Consider(FistHitKind.Remote, 0, r.Id, r.Position);

            if (!found) return new List<CityEvent> { CityEvent.Punch(s, false) };
            Stats.HitsLanded += 1;
            var events = new List<CityEvent> { CityEvent.Punch(s, true) };
            var point = bestPoint;
            switch (bestKind)
            {
                case FistHitKind.Person:
                {
                    int k = bestIndex;
                    int id = Crowd.People[k].Id;
                    bool first = !Daze.ContainsKey(id);
                    Daze[id] = (Daze.TryGetValue(id, out var dz) ? dz : 0) + FistRules.Power(s) * PunchPower;
                    // Knocked back a step.
                    var push = (point - origin) * (10 / Math.Max(1, (point - origin).Length));
                    var person = Crowd.People[k];
                    person.Position += push;
                    Crowd.People[k] = person;
                    if (Daze[id] >= FistRules.Knockdown)
                    {
                        Daze.Remove(id);
                        Crowd.Scare(point, 220);
                        events.AddRange(KnockDownPerson(k));
                    }
                    else
                    {
                        Crowd.Scare(point, 140);
                        if (first) events.AddRange(Crime(FistRules.AssaultHeat, point, id));
                    }
                    break;
                }
                case FistHitKind.Officer:
                    events.AddRange(HitOfficer(bestIndex, 1, origin));
                    break;
                default:
                    events.Add(CityEvent.HitPlayer(bestRemote, 1, null));
                    break;
            }
            return events;
        }

        /// <summary>Daze wears off.</summary>
        internal void RecoverDaze(double dt)
        {
            if (Daze.Count == 0) return;
            foreach (var kv in Daze.ToList())
            {
                double left = kv.Value - FistRules.RecoverPerSecond * dt;
                if (left > 0) Daze[kv.Key] = left;
                else Daze.Remove(kv.Key);
            }
        }
    }
}
