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
        double stuck, reverse, reverseSteer, longStuck, reverseClock, reverseStall, launchGrace;
        double laneHold, passOffset, passHold;
        bool laneSet;
        double driftHold;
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

            bool onRoute = route != null && route.Count > 2 && (Mode == DriverMode.Race || Mode == DriverMode.Drift || Mode == DriverMode.Drag || Mode == DriverMode.Cruise);
            // Round 11: which way the road goes from here (the point ~20 m on), for three-point turns and backing out.
            double roadErr = 0;
            if (onRoute)
            {
                double at = route.Project(st.Position, ref Hint, out Lateral);
                var to = route.PointAt(at + 260) - st.Position;
                roadErr = RaceMath.Wrap(Math.Atan2(to.Y, to.X) - st.Heading);
            }

            // Stuck against something: back out, then carry on (the same thing a player would do). Round 11: backing out
            // steers the nose round toward the road and stops once it points the right way (or the car behind is solid).
            if (reverse > 0)
            {
                reverse -= dt;
                reverseClock += dt;
                input.Brake = 1;
                input.Steer = reverseSteer;
                if (speed > -15 && reverseClock > 0.45) reverseStall += dt; else reverseStall = 0;
                if ((onRoute && reverseClock > 0.5 && Math.Abs(roadErr) < 0.45) || reverseStall > 0.35) reverse = 0;
                if (reverse <= 0) { reverseClock = reverseStall = 0; launchGrace = 1.2; }
                LastInput = input;
                return input;
            }
            launchGrace = Math.Max(0, launchGrace - dt);
            // Facing well away from the road at walking pace (a spin, a shove, a rolling start beside a wall): a three-point
            // turn - reverse with the wheels turned so the nose swings toward the road - instead of full lock into the kerb.
            if (onRoute && Math.Abs(speed) < 70 && Math.Abs(roadErr) > 1.25 && launchGrace <= 0)
            {
                reverse = 1.8;
                reverseClock = reverseStall = 0;
                reverseSteer = roadErr > 0 ? 1 : -1;
                Recoveries++;
                input.Brake = 1;
                input.Steer = reverseSteer;
                LastInput = input;
                return input;
            }

            double blockSpeed, blockGap, blockAcross, blockRadius;
            TrafficAhead(me, vehicles, out blockSpeed, out blockGap, out blockAcross, out blockRadius);
            // Round 11: a car stopped or crawling in our lane (a kerbside parked car, a queue at the lights) is passed, not
            // queued behind: aim for a lateral shift that clears it if that side of the street is open.
            double passShift = 0;
            bool passing = false;
            bool stationary = blockGap < 1e8 && blockSpeed < Math.Max(60, speed * 0.6);
            // Racing: a slower car on the line (another racer, traffic) is overtaken the same way - side by side if there's room.
            bool slower = blockGap < 1e8 && onRoute && blockSpeed < speed - 15;
            if (stationary || slower)
            {
                double clear = (spec.Radius + blockRadius) * 0.5 + 16;
                double side = blockAcross >= 0 ? -1 : 1;                 // pass on the side away from it
                passShift = blockAcross + side * clear;
                passing = PassOpen(st, blockGap, passShift, spec.Radius);
                if (!passing)
                {
                    passShift = blockAcross - side * clear;              // the other side, then
                    passing = PassOpen(st, blockGap, passShift, spec.Radius);
                }
                if (!passing) passShift = 0;
            }
            bool onLine = onRoute;
            if (onLine)
            {
                if (line == null || !ReferenceEquals(lineFor, route)) { line = new RacingLineDriver(LineOf(route), route.Loop); lineFor = route; }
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
                // Round 11: off the grid / a rolling start each car keeps its own lane for the first ~60 m and merges onto
                // the line gradually (it used to swing to the centre line at full lock from a standstill, into its
                // neighbour); passing moves the line over by the shift that clears the car ahead.
                double half = Math.Max(40, route.HalfWidth + 30);
                if (!laneSet) { laneSet = true; laneHold = RaceMath.Clamp(Lateral, -half, half); }
                laneHold *= Math.Exp(-Math.Max(0, speed) * dt / (60 * DriveCore.P));
                if (passing) { passOffset = RaceMath.Clamp(Lateral - passShift, -half, half); passHold = 1.2; }
                passHold = Math.Max(0, passHold - dt);
                line.Offset = passHold > 0 ? passOffset : laneHold;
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
                TargetSpeed = target;
                var to = aim - st.Position;
                double err = RaceMath.Wrap(Math.Atan2(to.Y, to.X) - st.Heading);
                input.Steer = RaceMath.Clamp(-err * 2.2 - model.Core.Beta * 1.2, -1, 1);
                if (speed < target - 12) input.Throttle = 1;
                else if (speed > target + 22) input.Brake = RaceMath.Clamp((speed - target) / 160, 0.25, 1);
                else input.Throttle = 0.4;
            }

            // Traffic in the way: steer round it when there's room (pure pursuit on the shifted point; steer + = right),
            // otherwise don't drive into the back of it.
            if (blockGap < 1e8)
            {
                if (passing)
                {
                    if (!onLine)
                    {
                        double ang = Math.Atan2(passShift, Math.Max(60, blockGap));
                        input.Steer = RaceMath.Clamp(input.Steer + ang * 2.4, -1, 1);
                    }
                    // Past a stopped car at a sensible speed (a swerve at full speed would just spin); a moving one is
                    // simply overtaken, braking only if we're about to touch while still overlapping.
                    double through = stationary ? 260 + blockSpeed : 1e9;
                    if (!stationary && blockGap < 80 && Math.Abs(blockAcross) < (spec.Radius + blockRadius) * 0.5 + 4) through = blockSpeed + 20;
                    if (speed > through + 20) { input.Throttle = 0; input.Brake = Math.Max(input.Brake, RaceMath.Clamp((speed - through) / 260, 0.15, 0.8)); input.Boost = false; }
                }
                else
                {
                    double safe = blockSpeed + Math.Max(0, blockGap - 90) * (Mode == DriverMode.Cruise ? 0.9 : 1.6);
                    if (speed > safe + 10) { input.Throttle = 0; input.Brake = Math.Max(input.Brake, RaceMath.Clamp((speed - safe) / 200, 0.2, 1)); input.Boost = false; }
                }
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

            // Stuck detection (round 11: quicker, ~0.9 s on the gas without moving).
            if (input.Throttle > 0.5 && Math.Abs(speed) < 30) stuck += dt; else stuck = Math.Max(0, stuck - dt * 2);
            if (stuck > 0.9)
            {
                stuck = 0;
                reverse = 1.3;
                reverseClock = reverseStall = 0;
                // Back away with the wheels turned the other way from where it wants to go (so the nose swings round).
                double want = onLine ? roadErr : -input.Steer;
                reverseSteer = Math.Abs(want) > 0.15 ? (want > 0 ? 1 : -1) : (input.Steer > 0 ? -1 : 1);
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
        public void ClearStuck() { longStuck = 0; stuck = 0; reverse = 0; reverseClock = reverseStall = 0; launchGrace = 0.8; }

        /// <summary>The street (walls) for passing checks; the session sets it. Null = assume the side is open.</summary>
        public District Streets;

        bool PassOpen(VehicleState st, double gap, double shift, double radius)
        {
            if (Streets == null) return true;
            var fwd = st.Forward;
            var right = st.Right;
            // The swerve's line (halfway and beside the blocker) on drivable ground, the car's half-width either side.
            for (int k = 0; k < 3; k++)
            {
                double along = gap * (0.5 + 0.5 * k);
                double lat = shift * (k == 0 ? 0.6 : 1);
                var p = st.Position + fwd * along + right * lat;
                if (Streets.Tile(p).IsSolid() || Streets.Tile(p + right * (Math.Sign(shift) * radius * 0.5)).IsSolid()) return false;
            }
            return true;
        }

        void TrafficAhead(CityVehicle me, IReadOnlyList<CityVehicle> vehicles, out double blockSpeed, out double blockGap, out double blockAcross, out double blockRadius)
        {
            blockSpeed = 0;
            blockGap = 1e9;
            blockAcross = 0;
            blockRadius = 0;
            var st = me.State;
            var fwd = st.Forward;
            var right = st.Right;
            double reach = 200 + Math.Max(0, st.ForwardSpeed) * 1.1;
            for (int i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                // Round 11: the Alongside / Hunt target is what we steer at; once racing the player is traffic like any car.
                if (ReferenceEquals(v, me) || v.Retired || (i == Target && (Mode == DriverMode.Alongside || Mode == DriverMode.Hunt))) continue;
                var rel = v.State.Position - st.Position;
                double along = rel.Dot(fwd);
                if (along < 0 || along > reach) continue;
                double across = rel.Dot(right);
                double lane = (me.Spec.Radius + v.Spec.Radius) * 0.5 + 14;
                if (Math.Abs(across) > Math.Max(lane, 40)) continue;
                double theirs = v.State.Velocity.Dot(fwd);
                // Pulling away from us (round 11: a stopped car is never "pulling away", even when we're crawling too).
                if (theirs > 40 && theirs > st.ForwardSpeed - 20) continue;
                if (along < blockGap) { blockGap = along; blockSpeed = Math.Max(0, theirs); blockAcross = across; blockRadius = v.Spec.Radius; }
            }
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
