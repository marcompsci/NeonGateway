using System;
using System.Collections.Generic;

namespace NeonCore
{
    // Port of Swift Content/StreetChallenge.swift: ghosts, medals and the weekly route.

    public struct GhostFrame : IEquatable<GhostFrame>
    {
        public double T, X, Y, Heading;
        public GhostFrame(double t, double x, double y, double heading) { T = t; X = x; Y = y; Heading = heading; }
        public bool Equals(GhostFrame o) => T == o.T && X == o.X && Y == o.Y && Heading == o.Heading;
        public override bool Equals(object obj) => obj is GhostFrame o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(T, X, Y, Heading);
    }

    /// <summary>A recorded drive that can be replayed as a see-through car.</summary>
    public sealed class Ghost
    {
        public const double Interval = 0.1;
        public List<GhostFrame> Frames = new List<GhostFrame>();
        public VehicleID Vehicle = VehicleID.Vesper;

        public double Duration => Frames.Count > 0 ? Frames[Frames.Count - 1].T : 0;

        public Ghost Clone() => new Ghost { Frames = new List<GhostFrame>(Frames), Vehicle = Vehicle };

        /// <summary>Most frames a saved ghost keeps (a 150 s run at 10 Hz is 1,500).</summary>
        public const int MaxFrames = 1_600;

        public bool SameAs(Ghost o)
        {
            if (o == null || Vehicle != o.Vehicle || Frames.Count != o.Frames.Count) return false;
            for (int i = 0; i < Frames.Count; i++) if (!Frames[i].Equals(o.Frames[i])) return false;
            return true;
        }

        /// <summary>Where the ghost is `t` seconds in, smoothly between frames; parked at the end once done.</summary>
        public (Vec2 position, double heading)? Pose(double t)
        {
            if (Frames.Count == 0) return null;
            var first = Frames[0];
            var last = Frames[Frames.Count - 1];
            if (t <= first.T) return (new Vec2(first.X, first.Y), first.Heading);
            if (t >= last.T) return (new Vec2(last.X, last.Y), last.Heading);
            int i = Math.Min(Frames.Count - 2, Math.Max(0, (int)((t - first.T) / Interval)));
            while (i > 0 && Frames[i].T > t) i--;
            while (i < Frames.Count - 2 && Frames[i + 1].T < t) i++;
            var a = Frames[i];
            var b = Frames[i + 1];
            double f = b.T > a.T ? (t - a.T) / (b.T - a.T) : 0;
            double turn = Math.IEEERemainder(b.Heading - a.Heading, 2 * Math.PI);
            return (new Vec2(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f), a.Heading + turn * f);
        }
    }

    /// <summary>Samples a run into a ghost as it's driven.</summary>
    public sealed class GhostRecorder
    {
        public readonly Ghost Ghost = new Ghost();
        double nextSample;

        public GhostRecorder(VehicleID vehicle = VehicleID.Vesper) { Ghost.Vehicle = vehicle; }

        public void Record(double t, Vec2 position, double heading)
        {
            if (t < nextSample) return;
            Ghost.Frames.Add(new GhostFrame(t, position.X, position.Y, heading));
            nextSample = t + Ghost.Interval;
        }

        /// <summary>The last pose, always kept (the finish line), whatever the sample timing.</summary>
        public void Finish(double t, Vec2 position, double heading)
        {
            if (Ghost.Frames.Count > 0 && Ghost.Frames[Ghost.Frames.Count - 1].T >= t) Ghost.Frames.RemoveAt(Ghost.Frames.Count - 1);
            Ghost.Frames.Add(new GhostFrame(t, position.X, position.Y, heading));
        }
    }

    public enum Medal { Bronze, Silver, Gold }

    public static class MedalExtensions
    {
        public static string Label(this Medal m) => m.ToString();
        public static string RawValue(this Medal m) => m.ToString().ToLowerInvariant();
        public static Medal? FromRaw(string s) => s == "gold" ? Medal.Gold : s == "silver" ? Medal.Silver : s == "bronze" ? Medal.Bronze : (Medal?)null;

        /// <summary>Paid the first time each medal is reached in a week.</summary>
        public static int Bonus(this Medal m) => m == Medal.Bronze ? 40 : m == Medal.Silver ? 90 : 180;
    }

    /// <summary>This week's Street Challenge on the save: best time, the ghost of that run, medal.</summary>
    public sealed class ChallengeState
    {
        public int Week = -1;
        public double? BestTime;
        /// <summary>The player's best run this week, replayed as a see-through car.</summary>
        public Ghost Ghost;
        public Medal? Medal;
        public int Attempts;
        /// <summary>Lifetime golds, for bragging.</summary>
        public int Golds;

        public ChallengeState Clone()
        {
            var c = (ChallengeState)MemberwiseClone();
            c.Ghost = Ghost?.Clone();
            return c;
        }
    }

    /// <summary>The weekly Street Challenge: five checkpoints across Port Aurora in order, a fresh route every
    /// Monday (UTC). Race Nova (the game's own driver, run through the real physics).</summary>
    public static class StreetChallenge
    {
        /// <summary>Monday 5 January 2026, 00:00 UTC: week 0.</summary>
        public static readonly DateTime Epoch = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);
        public const int CheckpointCount = 5;
        public const double TimeLimit = 150.0;
        public const string RivalName = "Nova";
        public const double SilverMargin = 1.2;

        /// <summary>Checkpoints a car can reach (no shops, no Safehouse, no Customs Yard).</summary>
        public static readonly ZoneID[] Pool =
        {
            ZoneID.Pier4, ZoneID.Pier9, ZoneID.LanternAlleyDrop, ZoneID.ParkLantern, ZoneID.ContainerLantern,
            ZoneID.AlleyLantern, ZoneID.NeonRowBay, ZoneID.MarketLane, ZoneID.SignalLantern, ZoneID.TideLantern,
            ZoneID.PrintShop, ZoneID.FlyerHarbor, ZoneID.FlyerNeonRow, ZoneID.FlyerTideRoad, ZoneID.FlyerAlleys,
            // The region's (a district uses the ones it has).
            ZoneID.HeightsPark, ZoneID.EmberSteps, ZoneID.PalomaCourt, ZoneID.AuroraPlaza, ZoneID.SatelliteDiner,
            ZoneID.DriftwoodMotel, ZoneID.SunburstFuel, ZoneID.IronsideGate, ZoneID.WharfMarket, ZoneID.SundialPier,
            ZoneID.Boardwalk,
        };

        /// <summary>On a big map each checkpoint is at most this far (points) from the last, so a route fits the clock.</summary>
        public const double LargeMapLeg = 4200.0;

        public static int Week(DateTime utc) => (int)Math.Floor((utc.ToUniversalTime() - Epoch).TotalSeconds / (7 * 86400.0));
        public static DateTime Ends(int week) => Epoch.AddSeconds((week + 1) * 7 * 86400.0);

        public static List<ZoneID> Route(int week, District district = null)
        {
            district ??= District.PortAuroraDocks;
            var rng = new SplitMix64(unchecked((ulong)(long)week * 0x2545F4914F6CDD1DUL + 77));
            var from = GameCoreSpawns.SafehouseRoad.Position;
            var left = new List<ZoneID>();
            foreach (var z in Pool) if (district.Zones.ContainsKey(z)) left.Add(z);
            var route = new List<ZoneID>();
            while (route.Count < CheckpointCount && left.Count > 0)
            {
                var far = left.FindAll(z => (district.Zones[z].Rect.Center - from).Length > 900
                                            && (!district.IsLarge || (district.Zones[z].Rect.Center - from).Length < LargeMapLeg));
                var choices = far.Count == 0 ? left : far;
                var pick = choices[(int)(rng.Next() % (ulong)choices.Count)];
                route.Add(pick);
                left.Remove(pick);
                from = district.Zones[pick].Rect.Center;
            }
            return route;
        }

        public static MissionDef Def(int week, District district = null)
        {
            district ??= District.PortAuroraDocks;
            var route = Route(week, district);
            var objectives = new Objective[route.Count];
            var lines = new string[route.Count];
            for (int i = 0; i < route.Count; i++)
            {
                objectives[i] = Objective.Reach(route[i]);
                lines[i] = $"Checkpoint {i + 1} of {route.Count}: {district.Zones[route[i]].Name}";
            }
            return new MissionDef(MissionID.StreetChallenge, "Street Challenge",
                $"This week's route: {route.Count} checkpoints across Port Aurora, in order. Race {RivalName}, the city's fastest courier. Beat {RivalName}'s time for gold. A new route every Monday.",
                MissionKind.TimedDelivery, 1, GameCoreSpawns.SafehouseRoad, objectives, TimeLimit, 120, 30, lines,
                collectLabel: "CHECK");
        }

        public static MissionDef Current(DateTime utc) => Def(Week(utc));

        /// <summary>Nova's run: the autopilot drives the route through the real physics and walls (no traffic,
        /// no patrols) in the starter car. Deterministic for a given week.</summary>
        public static Ghost Rival(MissionDef def, District district = null)
        {
            district ??= District.PortAuroraDocks;
            var spec = VehicleSpec.Vesper;
            var car = new VehicleState(def.Start.Position, def.Start.Heading);
            var run = new MissionRunState();
            Autopilot pilot = null;
            int pilotIndex = -1;
            var recorder = new GhostRecorder(VehicleID.Vesper);
            const double dt = VehicleDynamics.FixedStep;
            int steps = (int)(def.TimeLimit ?? TimeLimit) * 60;
            var active = new List<ZoneID>();
            for (int n = 0; n < steps && !run.IsFinished; n++)
            {
                MissionRunner.ActiveZones(run, def, active);
                if (run.ObjectiveIndex != pilotIndex && active.Count > 0 && district.Zones.TryGetValue(active[0], out var zone))
                {
                    pilot = Autopilot.Create(district, car.Position, zone.Rect.Center);
                    pilotIndex = run.ObjectiveIndex;
                }
                recorder.Record(run.Elapsed, car.Position, car.Heading);
                var input = pilot?.Input(car) ?? VehicleInput.Idle;
                car = VehicleDynamics.Step(car, input, spec, dt);
                car = Collision.Resolve(car, spec.Radius, district.Solids(car.Position, spec.Radius)).State;
                run = MissionRunner.Step(run, def, district, car.Position, 0, dt).state;
            }
            recorder.Finish(run.Elapsed, car.Position, car.Heading);
            return recorder.Ghost;
        }

        public static Medal MedalFor(double time, double rival)
        {
            if (time <= rival) return Medal.Gold;
            if (time <= rival * SilverMargin) return Medal.Silver;
            return Medal.Bronze;
        }

        public struct Outcome
        {
            public Medal Medal;
            public bool NewBest;
            public int Bonus;
            public double GapToRival;
            public double? PreviousBest;
        }

        static void Roll(PlayerProgress p, int week)
        {
            if (p.Challenge.Week == week) return;
            int golds = p.Challenge.Golds;
            p.Challenge = new ChallengeState { Week = week, Golds = golds };
        }

        /// <summary>Files a successful run on the save: weekly best, medal, and the medal bonus.</summary>
        public static Outcome Record(double time, double rivalTime, int week, PlayerProgress p, double now = 0)
        {
            Roll(p, week);
            p.Challenge.Attempts += 1;
            var previous = p.Challenge.BestTime;
            bool newBest = previous == null || time < previous.Value;
            if (newBest) p.Challenge.BestTime = time;
            var medal = MedalFor(time, rivalTime);
            int bonus = 0;
            if (p.Challenge.Medal == null || medal > p.Challenge.Medal.Value)
            {
                bonus = medal.Bonus() - (p.Challenge.Medal?.Bonus() ?? 0);
                if (medal == Medal.Gold) p.Challenge.Golds += 1;
                p.Challenge.Medal = medal;
                p.Earn(bonus, LedgerCategory.JobPay, $"Street Challenge {medal.Label().ToLowerInvariant()}", now);
            }
            return new Outcome { Medal = medal, NewBest = newBest, Bonus = bonus, GapToRival = time - rivalTime, PreviousBest = previous };
        }

        /// <summary>Keeps `ghost` as the player's ghost for the week if `time` is this week's best (call after
        /// `Record`). True when it was kept.</summary>
        public static bool KeepGhost(Ghost ghost, double time, int week, PlayerProgress p)
        {
            if (ghost == null || ghost.Frames.Count < 2 || ghost.Frames.Count > Ghost.MaxFrames) return false;
            if (p.Challenge.Week != week || !(p.Challenge.BestTime is double best) || time > best + 1e-9) return false;
            p.Challenge.Ghost = ghost.Clone();
            return true;
        }

        public static void RecordAttempt(int week, PlayerProgress p)
        {
            Roll(p, week);
            p.Challenge.Attempts += 1;
        }

        public static ChallengeState State(int week, PlayerProgress p)
        {
            if (p.Challenge.Week == week) return p.Challenge;
            return new ChallengeState { Week = week, Golds = p.Challenge.Golds };
        }
    }
}
