using System;

namespace NeonCore
{
    /// <summary>A 3D vector in metres for the flight model (x east, y up, z north = the sim's +Y).</summary>
    public struct V3
    {
        public double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static readonly V3 Zero = new V3(0, 0, 0);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public double Dot(V3 o) => X * o.X + Y * o.Y + Z * o.Z;
        public V3 Normalized { get { double l = Length; return l > 1e-9 ? this * (1 / l) : Zero; } }
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, double s) => new V3(a.X * s, a.Y * s, a.Z * s);
        public override string ToString() => $"({X:0.0}, {Y:0.0}, {Z:0.0})";
    }

    public enum AircraftKind { Plane, Helicopter }

    /// <summary>Handling numbers for one aircraft (metres, seconds, radians).</summary>
    public readonly struct FlightSpec
    {
        public readonly VehicleID Id;
        public readonly AircraftKind Kind;
        /// <summary>Plane: full-throttle thrust (m/s²). Helicopter: full-collective lift (m/s²).</summary>
        public readonly double Thrust;
        /// <summary>Quadratic drag (per metre).</summary>
        public readonly double Drag;
        /// <summary>Plane: below this airspeed the wing stops carrying the weight (m/s).</summary>
        public readonly double StallSpeed;
        /// <summary>Plane: the nose can come up off the runway from here (m/s).</summary>
        public readonly double RotateSpeed;
        public readonly double PitchRate, RollRate, YawRate;
        /// <summary>Helicopter: the most it tilts for the stick (radians).</summary>
        public readonly double MaxTilt;
        public readonly bool RetractableGear;
        /// <summary>Height of the fuselage centre above the ground when sitting on its gear (m).</summary>
        public readonly double GearHeight;
        /// <summary>Hardest touchdown it survives (m/s down).</summary>
        public readonly double MaxSinkRate;

        public FlightSpec(VehicleID id, AircraftKind kind, double thrust, double drag, double stall, double rotate, double pitchRate,
                          double rollRate, double yawRate, double maxTilt, bool retractable, double gearHeight, double maxSink)
        {
            Id = id; Kind = kind; Thrust = thrust; Drag = drag; StallSpeed = stall; RotateSpeed = rotate; PitchRate = pitchRate;
            RollRate = rollRate; YawRate = yawRate; MaxTilt = maxTilt; RetractableGear = retractable; GearHeight = gearHeight;
            MaxSinkRate = maxSink;
        }

        public bool IsHelicopter => Kind == AircraftKind.Helicopter;
        /// <summary>Top speed in level flight at full throttle (where thrust meets drag).</summary>
        public double TopSpeed => Kind == AircraftKind.Plane ? Math.Sqrt(Thrust / Drag) : Math.Sqrt(Flight.G * Math.Tan(MaxTilt) / Drag);

        public static FlightSpec Of(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Wren: return new FlightSpec(id, AircraftKind.Plane, 5.5, 0.0011, 24, 28, 0.9, 1.6, 0.35, 0, false, 1.15, 4.5);
                case VehicleID.Altair: return new FlightSpec(id, AircraftKind.Plane, 9.0, 0.00034, 46, 52, 0.6, 1.1, 0.22, 0, true, 1.45, 4.0);
                case VehicleID.Starling: return new FlightSpec(id, AircraftKind.Plane, 12.0, 0.00042, 42, 48, 1.4, 3.6, 0.45, 0, true, 1.25, 4.0);
                case VehicleID.Firefly: return new FlightSpec(id, AircraftKind.Helicopter, 14.5, 0.0045, 0, 0, 1.4, 1.6, 1.6, 0.42, false, 0.9, 4.0);
                case VehicleID.Aurelia: return new FlightSpec(id, AircraftKind.Helicopter, 13.5, 0.0032, 0, 0, 1.0, 1.1, 1.1, 0.36, false, 1.2, 3.5);
                default: return new FlightSpec(VehicleID.Wren, AircraftKind.Plane, 5.5, 0.0011, 24, 28, 0.9, 1.6, 0.35, 0, false, 1.15, 4.5);
            }
        }
    }

    /// <summary>The pilot's inputs this step.</summary>
    public struct FlightInput
    {
        /// <summary>-1 nose down ... 1 nose up (helicopter: back ... forward is -1..1 reversed: + = tilt back).</summary>
        public double Pitch;
        /// <summary>-1 left ... 1 right.</summary>
        public double Roll;
        /// <summary>Rudder / tail rotor: -1 left ... 1 right.</summary>
        public double Yaw;
        /// <summary>Throttle (plane) or collective (helicopter), 0..1, as set on the slider.</summary>
        public double Throttle;
        /// <summary>Wheel brakes on the ground.</summary>
        public bool Brake;
    }

    public enum FlightEvent { None, TookOff, Landed, Stalled, Recovered, Crashed, GearUp, GearDown }

    /// <summary>
    /// Round 9: an arcade-but-believable flight model, pure and deterministic (fixed 1/60 s steps from the game).
    ///
    /// Plane: thrust along the nose, quadratic drag, gravity along the flight path (climbing trades speed, diving gains
    /// it), the velocity swings onto the nose while the wing flies (fast above the stall, weakly below it), lift holds the
    /// weight in proportion to (airspeed / stall)², banked turns (heading rate = g·tan(bank)/v) plus a little rudder,
    /// bank levels itself when the stick is centred. Below the stall the nose drops and it sinks until it has speed again.
    /// On the ground it rolls on its gear: it can't rotate before the rotate speed, brakes, steers with the rudder.
    /// Touching down: wheels down, sink under the limit, wings nearly level and the nose not down = a landing; anything
    /// else (or meeting the ground with the gear up) = a wreck.
    ///
    /// Helicopter: the collective lifts (hover near 0.68 on the Firefly), the stick tilts the disc (up to MaxTilt) and
    /// the tilt pushes it along, the pedals turn it, it levels itself when the stick is centred. A slow, level touchdown
    /// lands it (helipads or anywhere flat); a hard or tilted one wrecks it.
    /// </summary>
    public sealed class Flight
    {
        public const double G = 9.81;
        public readonly FlightSpec Spec;
        public V3 Position;
        public V3 Velocity;
        /// <summary>Heading in sim radians (0 = east, counter-clockwise), pitch (+ nose up), roll (+ right wing down).</summary>
        public double Heading, Pitch, Roll;
        public bool GearDown = true;
        public bool OnGround { get; private set; }
        public bool Stalled { get; private set; }
        public bool Crashed { get; private set; }
        public double Airspeed { get; private set; }
        public double Altitude => Position.Y;
        /// <summary>Height above the ground under it (set from the last step's ground height).</summary>
        public double Agl { get; private set; }
        public double Throttle { get; private set; }
        public double AirTime { get; private set; }
        public int Takeoffs { get; private set; }
        public int Landings { get; private set; }
        public FlightEvent Last { get; private set; }

        public Flight(VehicleID id, V3 at, double heading, double groundY)
        {
            Spec = FlightSpec.Of(id);
            Heading = heading;
            Position = new V3(at.X, groundY + Spec.GearHeight, at.Z);
            OnGround = true;
        }

        /// <summary>Puts it in the air at `at`, flying level along its heading at `speed` m/s (gear up if it retracts).</summary>
        public void Airborne(V3 at, double speed)
        {
            Position = at;
            Pitch = Roll = 0;
            Velocity = new V3(Math.Cos(Heading), 0, Math.Sin(Heading)) * speed;
            OnGround = false;
            Stalled = Crashed = false;
            if (Spec.RetractableGear) GearDown = false;
        }

        /// <summary>The nose direction.</summary>
        public V3 Forward => new V3(Math.Cos(Pitch) * Math.Cos(Heading), Math.Sin(Pitch), Math.Cos(Pitch) * Math.Sin(Heading));

        public FlightEvent ToggleGear()
        {
            if (!Spec.RetractableGear || OnGround || Crashed) return FlightEvent.None;
            GearDown = !GearDown;
            return GearDown ? FlightEvent.GearDown : FlightEvent.GearUp;
        }

        /// <summary>Hit something solid (a building): a wreck.</summary>
        public void Crash()
        {
            if (Crashed) return;
            Crashed = true;
            Last = FlightEvent.Crashed;
        }

        /// <summary>One step. `groundY` is the terrain or water height under the aircraft (m), `water` if it's the sea.</summary>
        public FlightEvent Step(FlightInput input, double groundY, double dt, bool water = false)
        {
            Last = FlightEvent.None;
            if (Crashed)
            {
                // A wreck slides to a stop on the ground.
                Velocity = Velocity * Math.Max(0, 1 - 2.5 * dt);
                Position = Position + Velocity * dt;
                Position.Y = Math.Max(groundY + 0.4, Position.Y - 9 * dt);
                return FlightEvent.None;
            }
            Throttle += (Clamp(input.Throttle, 0, 1) - Throttle) * Math.Min(1, dt * (Spec.IsHelicopter ? 2.5 : 1.2));
            var e = Spec.IsHelicopter ? StepHeli(input, groundY, dt, water) : StepPlane(input, groundY, dt, water);
            Agl = Position.Y - groundY - Spec.GearHeight;
            if (!OnGround) AirTime += dt;
            if (e != FlightEvent.None) Last = e;
            return e;
        }

        FlightEvent StepPlane(FlightInput input, double groundY, double dt, bool water)
        {
            var ev = FlightEvent.None;
            double pitchIn = Clamp(input.Pitch, -1, 1), rollIn = Clamp(input.Roll, -1, 1), yawIn = Clamp(input.Yaw, -1, 1);
            var fwd = Forward;
            double speed = Velocity.Length;
            Airspeed = Math.Max(0, Velocity.Dot(fwd));
            double lift = Math.Min(1.25, Sq(Airspeed / Spec.StallSpeed));
            double control = Clamp(Airspeed / Spec.StallSpeed, 0.15, 1.2);

            if (OnGround)
            {
                Roll = Approach(Roll, 0, dt * 2);
                // The nose only comes up at the rotate speed; it sits on its wheels otherwise.
                if (Airspeed >= Spec.RotateSpeed && pitchIn > 0) Pitch = Math.Min(0.22, Pitch + Spec.PitchRate * 0.5 * pitchIn * dt);
                else Pitch = Approach(Pitch, 0, dt * 0.6);
                Heading = Norm(Heading - yawIn * Math.Min(0.6, 0.06 + Airspeed * 0.02) * dt);
                double along = Velocity.Dot(Flat(fwd));
                along += (Spec.Thrust * Throttle - Spec.Drag * along * Math.Abs(along) - (input.Brake ? 6 : 0.25) * Math.Sign(along)) * dt;
                if (input.Brake && Math.Abs(along) < 0.5) along = 0;
                along = Math.Max(0, along);
                var flat = Flat(new V3(Math.Cos(Heading), 0, Math.Sin(Heading)));
                Velocity = flat * along;
                // Lift-off: rotated and fast enough to fly.
                if (Pitch > 0.05 && lift >= 1)
                {
                    OnGround = false;
                    Velocity = Forward * along;
                    Takeoffs++;
                    ev = FlightEvent.TookOff;
                }
                Position = Position + Velocity * dt;
                if (OnGround) Position.Y = groundY + Spec.GearHeight;
                return ev;
            }

            // Attitude.
            Pitch += pitchIn * Spec.PitchRate * control * dt;
            if (Math.Abs(rollIn) > 0.05) Roll += rollIn * Spec.RollRate * control * dt;
            else Roll = Approach(Roll, 0, dt * 0.9);   // wings level themselves
            Roll = Clamp(Roll, -1.2, 1.2);
            if (lift < 0.8) Pitch = Approach(Pitch, -0.35, dt * 0.7 * (1 - lift));   // stalled: the nose drops
            Pitch = Clamp(Pitch, -1.3, 1.3);
            // Banked turn plus rudder.
            double turn = G * Math.Tan(Roll) / Math.Max(Airspeed, 12) * Math.Min(1, lift);
            Heading = Norm(Heading - (turn + yawIn * Spec.YawRate) * dt);

            fwd = Forward;
            // Along the path: thrust, drag, gravity's share.
            double v = Math.Max(speed, 0.01);
            var dir = Velocity * (1 / v);
            double alongAcc = Spec.Thrust * Throttle - Spec.Drag * v * v - G * dir.Y;
            v = Math.Max(0, v + alongAcc * dt);
            // The path swings onto the nose while the wing flies.
            double align = Math.Min(1, dt * (0.6 + 3.4 * Math.Min(1, lift)));
            dir = (dir + (fwd - dir) * align).Normalized;
            Velocity = dir * v;
            // What the wing can't carry falls.
            Velocity.Y -= G * (1 - Math.Min(1, lift)) * dt;

            bool nowStalled = lift < 0.7;
            if (nowStalled && !Stalled) ev = FlightEvent.Stalled;
            else if (!nowStalled && Stalled) ev = FlightEvent.Recovered;
            Stalled = nowStalled;

            Position = Position + Velocity * dt;
            if (Position.Y <= groundY + Spec.GearHeight)
            {
                double sink = -Velocity.Y;
                bool ok = !water && GearDown && sink <= Spec.MaxSinkRate && Math.Abs(Roll) < 0.3 && Pitch > -0.12;
                Position.Y = groundY + Spec.GearHeight;
                if (!ok) { Crash(); return FlightEvent.Crashed; }
                OnGround = true;
                Stalled = false;
                Pitch = Math.Max(0, Pitch);
                Roll = 0;
                Velocity = Flat(Velocity);
                Landings++;
                ev = FlightEvent.Landed;
            }
            return ev;
        }

        FlightEvent StepHeli(FlightInput input, double groundY, double dt, bool water)
        {
            var ev = FlightEvent.None;
            double pitchIn = Clamp(input.Pitch, -1, 1), rollIn = Clamp(input.Roll, -1, 1), yawIn = Clamp(input.Yaw, -1, 1);
            // Disc tilt follows the stick (nose down = forward: pitch input +1 = nose down here, like pushing the stick).
            double tiltTargetP = OnGround ? 0 : -pitchIn * Spec.MaxTilt;
            double tiltTargetR = OnGround ? 0 : rollIn * Spec.MaxTilt;
            Pitch = Approach(Pitch, tiltTargetP, Spec.PitchRate * dt);
            Roll = Approach(Roll, tiltTargetR, Spec.RollRate * dt);
            Heading = Norm(Heading - yawIn * Spec.YawRate * dt);

            double liftAcc = Spec.Thrust * Throttle;
            // Tilt directions: nose-down pushes forward, right-down pushes right.
            var fwd = new V3(Math.Cos(Heading), 0, Math.Sin(Heading));
            var right = new V3(Math.Sin(Heading), 0, -Math.Cos(Heading));
            var acc = fwd * (-Math.Sin(Pitch) * liftAcc) + right * (Math.Sin(Roll) * liftAcc);
            acc.Y = liftAcc * Math.Cos(Pitch) * Math.Cos(Roll) - G;
            // Ground effect: a little extra lift close down.
            double agl = Position.Y - groundY - Spec.GearHeight;
            if (agl < 4) acc.Y += liftAcc * 0.08 * (1 - agl / 4);
            // Drag: horizontal quadratic, vertical linear.
            var h = new V3(Velocity.X, 0, Velocity.Z);
            double hs = h.Length;
            acc = acc - h * (Spec.Drag * hs);
            acc.Y -= Velocity.Y * 0.6;
            Velocity = Velocity + acc * dt;
            Airspeed = new V3(Velocity.X, 0, Velocity.Z).Length;

            if (OnGround)
            {
                Velocity = new V3(0, Math.Max(0, Velocity.Y), 0);
                if (Velocity.Y > 0.3)
                {
                    OnGround = false;
                    Takeoffs++;
                    ev = FlightEvent.TookOff;
                }
            }
            Position = Position + Velocity * dt;
            if (Position.Y <= groundY + Spec.GearHeight)
            {
                double sink = -Velocity.Y;
                Position.Y = groundY + Spec.GearHeight;
                if (!OnGround)
                {
                    bool ok = !water && sink <= Spec.MaxSinkRate && Math.Abs(Roll) < 0.25 && Math.Abs(Pitch) < 0.25 && Airspeed < 8;
                    if (!ok) { Crash(); return FlightEvent.Crashed; }
                    OnGround = true;
                    Landings++;
                    ev = FlightEvent.Landed;
                }
                Velocity = V3.Zero;
            }
            return ev;
        }

        /// <summary>The collective that holds a hover (helicopters).</summary>
        public double HoverCollective => G / Spec.Thrust;

        static V3 Flat(V3 v) => new V3(v.X, 0, v.Z);
        static double Sq(double x) => x * x;
        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static double Approach(double v, double t, double amount) => v > t ? Math.Max(t, v - amount) : Math.Min(t, v + amount);
        static double Norm(double a) => VehicleDynamics.Normalized(a);

        // MARK: Sim-space helpers (12.8 points per metre)

        public const double PointsPerMetre = 12.8;
        public Vec2 SimPosition => new Vec2(Position.X * PointsPerMetre, Position.Z * PointsPerMetre);
        public static V3 FromSim(Vec2 p, double y) => new V3(p.X / PointsPerMetre, y, p.Y / PointsPerMetre);
    }
}
