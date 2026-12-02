using System;

namespace NeonCore
{
    /// <summary>Arcade top-down car model. Pure function of (state, input, spec, dt). The scene calls
    /// `Step` at a fixed 1/60 s.</summary>
    public static class VehicleDynamics
    {
        public const double FixedStep = 1.0 / 60.0;

        /// <summary>Sideways speed (points/s) above which the car counts as drifting.</summary>
        public const double DriftThreshold = 80;

        /// <summary>Below this forward speed, the brake pedal becomes reverse.</summary>
        public const double ReverseEngageSpeed = 12;

        /// <summary>Round 9: the arcade-racing model for the player's car (null = the classic model above, which traffic,
        /// patrols, ghosts and the Swift-parity tests keep using). The game sets it; City.Drive steps through StepPlayer.</summary>
        public static ArcadeDrive Arcade;

        /// <summary>Round 9: the player's car - the arcade model when it is on, else the classic Step.</summary>
        public static VehicleState StepPlayer(VehicleState state, VehicleInput input, VehicleSpec spec, double dt) =>
            Arcade != null ? Arcade.Step(state, input, spec, dt) : Step(state, input, spec, dt);

        public static VehicleState Step(VehicleState state, VehicleInput rawInput, VehicleSpec spec, double dt)
        {
            var s = state;
            var input = Clamped(rawInput);

            double forwardSpeed = s.ForwardSpeed;
            double sideways = s.SidewaysSpeed;

            // Pedals.
            if (input.Throttle > 0)
            {
                if (forwardSpeed < 0)
                    // Throttle while rolling backwards acts as a brake first.
                    forwardSpeed = Math.Min(0, forwardSpeed + spec.BrakeForce * input.Throttle * dt);
                else
                    forwardSpeed += spec.Acceleration * input.Throttle * dt;
            }
            if (input.Brake > 0)
            {
                if (forwardSpeed > ReverseEngageSpeed)
                    forwardSpeed = Math.Max(0, forwardSpeed - spec.BrakeForce * input.Brake * dt);
                else
                    forwardSpeed -= spec.Acceleration * 0.6 * input.Brake * dt;
            }
            if (input.Throttle == 0 && input.Brake == 0)
                forwardSpeed = Approach(forwardSpeed, 0, spec.RollingDrag * dt);
            forwardSpeed = Math.Min(Math.Max(forwardSpeed, -spec.ReverseMaxSpeed), spec.MaxSpeed);

            // Steering scales with speed so the car never spins in place; reversing flips it.
            double speedFactor = Math.Min(1, Math.Abs(forwardSpeed) / (spec.MaxSpeed * 0.25));
            double direction = forwardSpeed >= 0 ? 1 : -1;
            double boost = input.Drift ? spec.DriftTurnBoost : 1;
            // Positive steer = right = clockwise = heading decreases.
            s.Heading -= input.Steer * spec.TurnRate * boost * speedFactor * direction * dt;
            s.Heading = Normalized(s.Heading);

            // Split the old velocity along the NEW heading: what no longer lines up is sideways slip.
            var oldForward = state.Forward;
            var oldRight = state.Right;
            var worldVelocity = oldForward * forwardSpeed + oldRight * sideways;
            forwardSpeed = worldVelocity.Dot(s.Forward);
            sideways = worldVelocity.Dot(s.Right);

            // Grip, frame-rate independent. Drift keeps more of the slip.
            double retention = input.Drift ? spec.DriftLateralRetention : spec.LateralRetention;
            sideways *= Math.Pow(retention, dt * 60);

            s.Velocity = s.Forward * forwardSpeed + s.Right * sideways;
            s.Position += s.Velocity * dt;

            s.IsDrifting = Math.Abs(sideways) > DriftThreshold && Math.Abs(forwardSpeed) > spec.MaxSpeed * 0.2;
            if (s.IsDrifting) s.DriftScore += Math.Abs(sideways) * dt * 0.1;
            return s;
        }

        internal static VehicleInput Clamped(VehicleInput i) =>
            new VehicleInput(Math.Min(Math.Max(i.Throttle, 0), 1), Math.Min(Math.Max(i.Brake, 0), 1),
                             Math.Min(Math.Max(i.Steer, -1), 1), i.Drift);

        internal static double Approach(double value, double target, double amount)
        {
            if (value > target) return Math.Max(target, value - amount);
            return Math.Min(target, value + amount);
        }

        /// <summary>Swift `truncatingRemainder` (C# `%`), then wrapped into -π...π.</summary>
        internal static double Normalized(double angle)
        {
            double a = angle % (2 * Math.PI);
            if (a > Math.PI) a -= 2 * Math.PI;
            if (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }
    }
}
