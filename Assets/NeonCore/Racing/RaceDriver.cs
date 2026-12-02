using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What an NPC racer is doing.</summary>
    public enum DriverMode
    {
        /// <summary>Racing the route: racing line, braking for bends, nitro on straights.</summary>
        Race,
        /// <summary>Drift battle: throws the car into bends on the handbrake and holds the slide.</summary>
        Drift,
        /// <summary>Drag strip: flat out, straight, shifting by skill.</summary>
        Drag,
        /// <summary>An escort client: careful, slower, keeps clear of traffic.</summary>
        Cruise,
        /// <summary>Escort chaser: goes after a target car and rams it.</summary>
        Hunt,
        /// <summary>A challenger pulling up alongside the player (and holding there through a rolling countdown).</summary>
        Alongside,
        /// <summary>Peeling off after a declined challenge / the end: drive on and away.</summary>
        Leave,
        /// <summary>Waiting on the grid: brakes on.</summary>
        Hold,
    }

    /// <summary>
    /// Round 10: an NPC racer's brain. Each step it turns the route, the car and the street around it into plain
    /// VehicleInput (throttle / brake / steer / drift / boost) for the same driving model the player uses. Skill sets how
    /// late it brakes, how tight its line is, how often it makes a mistake (late braking, a wobble, a lift, running wide)
    /// and how quickly it reacts at the lights; rubber-banding is light (a few percent of corner courage either way) and
    /// never adds speed above what the car can do. Allocation-free.
    /// </summary>
    public sealed class RaceDriver
    {
        public readonly RacerProfile Profile;
        public double Skill;
        public DriverMode Mode = DriverMode.Race;
        /// <summary>Along-distance on the route (unwrapped for laps: lap × length + along).</summary>
        public double Progress;
        public int Hint;
        public double Lateral;
        /// <summary>The car index it drives in City.Vehicles.</summary>
        public int Car = -1;
        /// <summary>Rubber band input: metres the racer is ahead of the player (negative = behind).</summary>
        public double LeadOverPlayer;
        /// <summary>Hunt / Alongside target (a car index), and the lateral side to hold alongside (+1 left, -1 right).</summary>
        public int Target = -1;
        public double Side = -1;
        /// <summary>Seconds after GREEN before it goes (its reaction time).</summary>
        public double Reaction;
        public double SpeedCap = 1;

        // Diagnostics for tests / the HUD.
        public double TargetSpeed { get; private set; }
        public int Mistakes { get; private set; }
        public int Recoveries { get; private set; }
        public bool Reversing => reverse > 0;
        public string LastMistake { get; private set; }
        public VehicleInput LastInput { get; private set; }

        SplitMix64 rng;
        double mistakeClock, lateBrake, wobble, lift, wide, wobblePhase;
        double stuck, reverse, reverseSteer, longStuck;
        double driftHold, driftKick;
        double lastAlong;

        public RaceDriver(RacerProfile profile, double skill, ulong seed)
        {
            Profile = profile;
            Skill = Math.Max(0, Math.Min(1, skill));
            rng = new SplitMix64(seed * 0x9E3779B97F4A7C15UL + 17);
            Reaction = 0.12 + (1 - Skill) * 0.35 + RaceMath.Next01(ref rng) * 0.08;
        }

        double R01() => RaceMath.Next01(ref rng);

        /// <summary>How fast a car can take a bend of `radius` points at `pace` (share of grip), m/s × P = points/s - the same
        /// planning the round 10 racing-line driver uses (DriveCore grip from the spec).</summary>
        public static double CornerSpeed(VehicleSpec spec, double radius, double pace)
        {
            double mu = DriveCore.MuFromSpec(spec);
            double aLat = DriveCore.WorldG * mu * pace;
            double v = Math.Sqrt(aLat * Math.Max(1, radius) / DriveCore.P) * DriveCore.P;
            return Math.Min(spec.MaxSpeed, v);
        }

        RacingLineDriver line;
        RaceRoute lineFor;
        /// <summary>The racing line the driver follows: the route plus a run-off past the finish (so it doesn't brake for the line).</summary>
        static List<Vec2> LineOf(RaceRoute route)
        {
            var pts = new List<Vec2>(route.Points.Count + 40);
            pts.AddRange(route.Points);
            if (route.Loop) { if (pts.Count > 2 && (pts[0] - pts[pts.Count - 1]).Length < 1) pts.RemoveAt(pts.Count - 1); }
            else
            {
                var d = route.DirAt(route.Length - 1);
                for (int k = 1; k <= 40; k++) pts.Add(route.End + d * (64 * k));
            }
            return pts;
        }

        /// <summary>
        /// One step of thinking. `me` is the racer's car, `model` its drive model (the same one the player has), `vehicles`
        /// everything on the street (traffic to avoid), `route` the race road (may be null in Alongside / Hunt / Leave).
        /// Returns the input for RaceCarPhysics.Step.
        /// </summary>
        public VehicleInput Think(RaceRoute route, CityVehicle me, ArcadeDrive model, IReadOnlyList<CityVehicle> vehicles, double dt)
        {
            var st = me.State;
            var spec = me.Spec;
            double max = Math.Max(1, spec.MaxSpeed);
            double speed = st.ForwardSpeed;
            var input = new VehicleInput();
            if (Mode == DriverMode.Hold) { LastInput = input; return input; }
            TickMistakes(dt);

            // Stuck against something: back out, then carry on (the same thing a player would do).
            if (reverse > 0)
            {
                reverse -= dt;
                input.Brake = 1;
                input.Steer = reverseSteer;
                LastInput = input;
                return input;
            }

            double blockSpeed, blockGap;
            double avoid = TrafficAhead(me, vehicles, out blockSpeed, out blockGap);
            bool onLine = route != null && route.Count > 2 && (Mode == DriverMode.Race || Mode == DriverMode.Drift || Mode == DriverMode.Drag || Mode == DriverMode.Cruise);
            if (onLine)
            {
                if (line == null || !ReferenceEquals(lineFor, route)) { line = new RacingLineDriver(LineOf(route), route.Loop); lineFor = route; }
                route.Project(st.Position, ref Hint, out Lateral);
                // Skill: how much of the grip it dares to use and how late it brakes; mistakes and a light rubber band on top.
                double pace = 0.78 + 0.17 * Skill;
                if (lateBrake > 0) pace += 0.12;
                if (Mode == DriverMode.Race || Mode == DriverMode.Drift)
                {
                    if (LeadOverPlayer > 220) pace -= 0.03;
                    else if (LeadOverPlayer < -220) pace += 0.02;
                }
                if (Mode == DriverMode.Cruise) pace = 0.7;
                line.Pace = Math.Min(1.02, pace);
                line.Skill = Skill;
                line.UseNitro = Mode == DriverMode.Race && Skill > 0.3 && SpeedCap >= 1;
                var cmd = line.Drive(st, model, spec, dt);
                input = cmd.ToInput();
                curveAhead = route.TurnAhead(route.Norm(lastAlong = ProjectedAlong(route, st)) + 60, 420);
                TargetSpeed = 0;
            }
            else
            {
                Vec2 aim;
                double target;
                switch (Mode)
                {
                    case DriverMode.Alongside:
                    case DriverMode.Hunt:
                    {
                        if (Target < 0 || Target >= vehicles.Count) { input.Brake = 0.4; LastInput = input; return input; }
                        var t = vehicles[Target].State;
                        if (Mode == DriverMode.Alongside)
                        {
                            var right = t.Right;
                            aim = t.Position + t.Forward * 160 - right * (Side * 62);
                            var slot = t.Position - right * (Side * 62);
                            double ahead = (slot - st.Position).Dot(t.Forward);
                            target = Math.Max(0, t.ForwardSpeed + RaceMath.Clamp(ahead * 1.6, -160, 220));
                        }
                        else { aim = t.Position + t.Velocity * 0.35; target = max; }
                        break;
                    }
                    default:
                        aim = st.Position + st.Forward * 400;
                        if (route != null && route.Count > 1)
                        {
                            double a = route.Project(st.Position, ref Hint, out Lateral);
                            aim = route.PointAt(a + 200);
                        }
                        target = max * 0.7;
                        break;
                }
                if (avoid != 0) aim = aim + st.Right * (-avoid * 80);
                TargetSpeed = target;
                var to = aim - st.Position;
                double err = RaceMath.Wrap(Math.Atan2(to.Y, to.X) - st.Heading);
                input.Steer = RaceMath.Clamp(-err * 2.2 - model.Core.Beta * 1.2, -1, 1);
                if (speed < target - 12) input.Throttle = 1;
                else if (speed > target + 22) input.Brake = RaceMath.Clamp((speed - target) / 160, 0.25, 1);
                else input.Throttle = 0.4;
            }

            // Traffic in the way: ease toward the side with room, and don't drive into the back of it.
            if (blockGap < 1e8)
            {
                double safe = blockSpeed + Math.Max(0, blockGap - 90) * (Mode == DriverMode.Cruise ? 0.9 : 1.6);
                if (speed > safe + 10) { input.Throttle = 0; input.Brake = Math.Max(input.Brake, RaceMath.Clamp((speed - safe) / 200, 0.2, 1)); input.Boost = false; }
                if (onLine) input.Steer = RaceMath.Clamp(input.Steer + avoid * 0.25, -1, 1);
            }
            if (Mode == DriverMode.Cruise && speed > max * 0.68) { input.Throttle = 0; input.Boost = false; }
            if (speed > max * SpeedCap) { input.Throttle = 0; input.Boost = false; }
            if (wobble > 0) input.Steer = RaceMath.Clamp(input.Steer + Math.Sin(wobblePhase * 9) * 0.3, -1, 1);
            if (lift > 0) input.Throttle *= 0.55;
            if (wide > 0) input.Steer *= 0.85;

            // Drift battles: handbrake into the bend, throttle to hold it.
            if (Mode == DriverMode.Drift)
            {
                if (Math.Abs(curveAhead) > 0.4 && speed > max * 0.3) driftHold = 0.45 + Skill * 0.45;
                if (driftHold > 0)
                {
                    driftHold -= dt;
                    input.Drift = driftHold > 0.25;
                    input.Brake = 0;
                    input.Throttle = Math.Max(input.Throttle, 0.6 + 0.2 * Skill);
                }
            }

            // Stuck detection.
            if (input.Throttle > 0.5 && Math.Abs(speed) < 30) stuck += dt; else stuck = Math.Max(0, stuck - dt * 2);
            if (stuck > 1.6)
            {
                stuck = 0;
                reverse = 1.1;
                reverseSteer = input.Steer > 0 ? -1 : 1;
                Recoveries++;
            }
            LastInput = input;
            return input;
        }

        double curveAhead;
        double ProjectedAlong(RaceRoute route, VehicleState st) => route.Project(st.Position, ref Hint, out Lateral);

        /// <summary>Seconds this racer has been unable to make progress (the session resets it onto the road).</summary>
        public double LongStuck => longStuck;
        public void NoteProgress(double gained, double dt)
        {
            if (gained > 8 * dt) longStuck = 0; else longStuck += dt;
        }
        public void ClearStuck() { longStuck = 0; stuck = 0; reverse = 0; }

        double TrafficAhead(CityVehicle me, IReadOnlyList<CityVehicle> vehicles, out double blockSpeed, out double blockGap)
        {
            blockSpeed = 0;
            blockGap = 1e9;
            var st = me.State;
            var fwd = st.Forward;
            var right = st.Right;
            double reach = 200 + Math.Max(0, st.ForwardSpeed) * 1.1;
            double side = 0;
            for (int i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                if (ReferenceEquals(v, me) || v.Retired || i == Target) continue;
                var rel = v.State.Position - st.Position;
                double along = rel.Dot(fwd);
                if (along < 0 || along > reach) continue;
                double across = rel.Dot(right);
                if (Math.Abs(across) > 58) continue;
                double theirs = v.State.Velocity.Dot(fwd);
                if (theirs > st.ForwardSpeed - 20) continue;   // pulling away from us
                if (along < blockGap) { blockGap = along; blockSpeed = Math.Max(0, theirs); side = across; }
            }
            if (blockGap > 1e8) return 0;
            // Move to the side with more room (away from the obstacle).
            return side >= 0 ? -1 : 1;
        }

        void TickMistakes(double dt)
        {
            mistakeClock -= dt;
            lateBrake = Math.Max(0, lateBrake - dt);
            wobble = Math.Max(0, wobble - dt);
            lift = Math.Max(0, lift - dt);
            wide = Math.Max(0, wide - dt);
            wobblePhase += dt;
            if (mistakeClock > 0) return;
            mistakeClock = 1;
            if (Mode != DriverMode.Race && Mode != DriverMode.Drift) return;
            double p = (1 - Skill) * 0.09 + 0.005;
            if (R01() > p) return;
            Mistakes++;
            switch ((int)(R01() * 4))
            {
                case 0: lateBrake = 2.5; LastMistake = "late brake"; break;
                case 1: wobble = 0.6; LastMistake = "wobble"; break;
                case 2: lift = 0.8; LastMistake = "lift"; break;
                default: wide = 1.5; LastMistake = "wide"; break;
            }
        }
    }
}
