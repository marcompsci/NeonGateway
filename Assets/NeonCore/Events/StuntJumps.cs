using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>One of the ten marked stunt ramps.</summary>
    public readonly struct StuntRamp
    {
        public readonly string Id, Name;
        /// <summary>The lip (where the car leaves the ramp), sim points, and the way it launches (sim heading).</summary>
        public readonly Vec2 Lip;
        public readonly double Heading;
        /// <summary>Speed needed for a clear jump (m/s) and the distance that counts as cleared (metres).</summary>
        public readonly double MinSpeed, ClearDistance;
        /// <summary>The ramp's angle (degrees).</summary>
        public readonly double Angle;

        public StuntRamp(string id, string name, Vec2 lip, double heading, double minSpeed, double angle)
        {
            Id = id; Name = name; Lip = lip; Heading = heading; MinSpeed = minSpeed; Angle = angle;
            ClearDistance = StuntJumps.Flight(minSpeed, angle).distance;
        }

        public Vec2 Forward => new Vec2(Math.Cos(Heading), Math.Sin(Heading));
        /// <summary>The ramp's foot (where it starts rising).</summary>
        public Vec2 Foot => Lip - Forward * (StuntJumps.RampLength * StuntJumps.M);
        public double LipHeight => StuntJumps.RampLength * Math.Tan(Angle * Math.PI / 180);
    }

    public readonly struct StuntResult
    {
        public readonly int Ramp;
        public readonly bool Cleared, Crashed;
        public readonly double Distance, Air, Speed, Peak;
        public readonly int Score;

        public StuntResult(int ramp, bool cleared, bool crashed, double distance, double air, double speed, double peak, int score)
        {
            Ramp = ramp; Cleared = cleared; Crashed = crashed; Distance = distance; Air = air; Speed = speed; Peak = peak; Score = score;
        }
    }

    /// <summary>
    /// Round 8 (phase 22): ten marked stunt ramps on straight runs across the city, two of them on Paloma Canyon Road
    /// past the crest. Hit one fast enough and the car flies (the street sim keeps the car moving; the view lifts it on
    /// a ballistic arc and the game drops into slow motion). A jump clears when the car lands at least the ramp's clear
    /// distance away without hitting anything; it scores for distance and air time. The first clear of each ramp pays,
    /// clearing all ten pays a bonus.
    /// </summary>
    public static class StuntJumps
    {
        public const double M = CityWeather.PointsPerMetre;
        public const double G = 9.81;
        /// <summary>The ramp's length (metres) and width.</summary>
        public const double RampLength = 6, RampWidth = 3.4;
        public const int FirstClearReward = 200, AllClearBonus = 2_000;
        /// <summary>The slowest that still launches at all (m/s).</summary>
        public const double LaunchSpeed = 8;

        static Vec2 T(double c, double r) => EventPlaces.T(c, r);
        const double E = EventPlaces.East, W = EventPlaces.West, S = EventPlaces.South;

        static StuntRamp Canyon(string id, string name, double along, double minSpeed, double angle)
        {
            var p = NeonCore.Canyon.PointAt(along, out double h);
            // A little right of the centre line (clear of the oncoming lane).
            var right = new Vec2(Math.Sin(h), -Math.Cos(h));
            return new StuntRamp(id, name, p + right * (2.6 * M), h, minSpeed, angle);
        }

        /// <summary>The ten ramps. Street ramps sit in the kerb lane on the right of the way they launch, just past a
        /// junction so the run-up crosses it and the landing is clear before the next one.</summary>
        public static readonly StuntRamp[] All =
        {
            Canyon("crest", "Paloma Crest", NeonCore.Canyon.CrestAlong + 12, 15, 16),
            Canyon("gullDrop", "Gull Drop", 228, 15, 16),
            new StuntRamp("crestRoad", "Crest Road Kicker", T(77.2, 2.5), E, 22, 15),
            new StuntRamp("lantern", "Lantern Leap", T(21.2, 10.5), E, 21, 15),
            new StuntRamp("ember", "Ember Edge", T(48.8, 17.5), W, 21, 15),
            new StuntRamp("paloma", "Paloma Pop", T(85.2, 26.5), E, 22, 15),
            new StuntRamp("harborAve", "Harbor Avenue Hop", T(37.2, 37.5), E, 22, 15),
            new StuntRamp("harborline", "Harborline Launch", T(66, 48.5), E, 27, 13),
            new StuntRamp("tidewater", "Tidewater Flyer", T(98.5, 28.2), S, 22, 15),
            new StuntRamp("brightwater", "Brightwater Bump", T(80.8, 51.5), W, 20, 15),
        };

        public static int Count => All.Length;

        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Id == id) return i;
            return -1;
        }

        /// <summary>A launch at `speed` m/s off an `angle`° ramp: time in the air, the highest point and how far it carries.</summary>
        public static (double air, double peak, double distance) Flight(double speed, double angle)
        {
            double a = angle * Math.PI / 180;
            double vz = speed * Math.Sin(a);
            double air = 2 * vz / G;
            return (air, vz * vz / (2 * G), speed * Math.Cos(a) * air);
        }

        /// <summary>The car crossed a ramp's lip going its way this step (from `prev` to `now`, velocity in points/s):
        /// that ramp's index, else -1.</summary>
        public static int Detect(Vec2 prev, Vec2 now, Vec2 velocity)
        {
            double speed = velocity.Length / M;
            if (speed < LaunchSpeed) return -1;
            for (int i = 0; i < All.Length; i++)
            {
                var r = All[i];
                var f = r.Forward;
                if (velocity.Dot(f) < velocity.Length * 0.8) continue;   // within ~37° of the ramp's way
                double a0 = (prev - r.Lip).Dot(f), a1 = (now - r.Lip).Dot(f);
                if (!(a0 <= 0 && a1 > 0)) continue;
                if (a0 < -RampLength * M - velocity.Length * 0.05) continue;   // came from beside it, not up it
                var side = new Vec2(-f.Y, f.X);
                if (Math.Abs((now - r.Lip).Dot(side)) > (RampWidth * 0.5 + 0.6) * M) continue;
                return i;
            }
            return -1;
        }

        /// <summary>Records a landed jump: the best score, the first clear's reward, the all-ten bonus. Returns the
        /// credits paid.</summary>
        public static int Record(PlayerProgress p, StuntResult r, double now)
        {
            var s = Round8State.Of(p);
            s.Jumps++;
            if (r.Ramp < 0 || r.Ramp >= All.Length || !r.Cleared) return 0;
            string id = All[r.Ramp].Id;
            if (!s.StuntBest.TryGetValue(id, out int best) || r.Score > best) s.StuntBest[id] = r.Score;
            int paid = 0;
            if (!s.Stunts.Contains(id))
            {
                s.Stunts.Add(id);
                paid += FirstClearReward;
                p.Earn(FirstClearReward, LedgerCategory.Prizes, $"Stunt jump: {All[r.Ramp].Name}", now);
            }
            if (!s.StuntBonusPaid && s.Stunts.Count >= All.Length)
            {
                s.StuntBonusPaid = true;
                paid += AllClearBonus;
                p.Earn(AllClearBonus, LedgerCategory.Prizes, "Every stunt jump in Port Aurora", now);
            }
            return paid;
        }
    }

    /// <summary>A jump in progress (not saved): the arc the view lifts the car along, landing and scoring.</summary>
    public sealed class StuntRun
    {
        public bool Active { get; private set; }
        public int Ramp { get; private set; } = -1;
        public double T { get; private set; }
        public double AirTime { get; private set; }
        public double LaunchSpeed { get; private set; }
        public double Peak { get; private set; }
        /// <summary>It's fast enough to clear (the game slows time for these).</summary>
        public bool Big { get; private set; }
        Vec2 launchAt;
        double vz, lowest;

        public void Launch(int ramp, Vec2 at, double speedMs)
        {
            var r = StuntJumps.All[ramp];
            var (air, peak, _) = StuntJumps.Flight(speedMs, r.Angle);
            Active = true;
            Ramp = ramp;
            T = 0;
            AirTime = air;
            Peak = peak;
            LaunchSpeed = speedMs;
            vz = speedMs * Math.Sin(r.Angle * Math.PI / 180);
            launchAt = at;
            lowest = speedMs;
            Big = speedMs >= r.MinSpeed;
        }

        public void Cancel() { Active = false; Ramp = -1; }

        /// <summary>Height above the road now (metres): the lip's height plus the arc.</summary>
        public double Height
        {
            get
            {
                if (!Active) return 0;
                double lip = StuntJumps.All[Ramp].LipHeight;
                double arc = vz * T - 0.5 * StuntJumps.G * T * T;
                // Falls back from the lip's height to the road over the last part of the arc.
                double settle = AirTime > 0 ? Math.Max(0, 1 - T / AirTime) : 0;
                return Math.Max(0, arc + lip * settle);
            }
        }

        /// <summary>Nose pitch now (degrees, up positive): up off the lip, level at the top, down to land.</summary>
        public double Pitch => Active ? StuntJumps.All[Ramp].Angle * (1 - 2 * Math.Min(1, T / Math.Max(0.01, AirTime))) : 0;

        /// <summary>One step in the air. Returns the result when it lands.</summary>
        public StuntResult? Step(double dt, Vec2 at, double speedMs)
        {
            if (!Active) return null;
            T += dt;
            lowest = Math.Min(lowest, speedMs);
            if (T < AirTime) return null;
            Active = false;
            var r = StuntJumps.All[Ramp];
            double distance = (at - launchAt).Length / StuntJumps.M;
            // Hitting something in the air (the street sim stops the car) spoils it.
            bool crashed = lowest < LaunchSpeed * 0.45;
            bool cleared = !crashed && distance >= r.ClearDistance - 0.5;
            int score = crashed ? 0 : (int)Math.Round(distance * 10 + AirTime * 120 + Peak * 40, MidpointRounding.AwayFromZero);
            return new StuntResult(Ramp, cleared, crashed, distance, AirTime, LaunchSpeed, Peak, score);
        }
    }
}
