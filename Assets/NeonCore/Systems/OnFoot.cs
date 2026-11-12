using System;

namespace NeonCore
{
    /// <summary>The player out of the car. Stick style (run the way the stick points) or classic
    /// tank-style pads. Feet grip: no sliding, but a short ramp up and down.</summary>
    public static class FootDynamics
    {
        // Human speeds for the 3D game (12.8 points = 1 m): a jog of ~7 m/s and a flat-out sprint
        // of ~10 m/s. The top-down original ran at 18 m/s, which reads as gliding in third person.
        public const double RunSpeed = 92.0;
        /// <summary>SPRINT with stamina left.</summary>
        public const double SprintSpeed = 128.0;
        public const double BackSpeed = 40.0;
        /// <summary>Classic: rad/s at full steer; works standing still.</summary>
        public const double TurnRate = 5.2;
        /// <summary>Stick: how quickly the body swings round to face the stick (rad/s).</summary>
        public const double StickTurnRate = 18.0;
        /// <summary>points/s² toward the target velocity.</summary>
        public const double Acceleration = 640.0;
        public const double Radius = 9.0;

        /// <summary>Seconds of sprint on a full tank, and seconds to refill it from empty.</summary>
        public const double SprintSeconds = 3.2;
        public const double RefillSeconds = 4.5;
        /// <summary>Below this stick push the body stops.</summary>
        public const double DeadZone = 0.14;

        /// <summary>Advances the body `dt` seconds. Walls are resolved by the caller. `stamina` (0...1) is
        /// spent while sprinting and refilled otherwise.</summary>
        public static VehicleState Step(VehicleState state, VehicleInput input, double dt, ref double stamina,
                                        double speedScale = 1)
        {
            var s = state;
            bool sprinting = false;
            Vec2 target;
            if (input.Move is Vec2 move)
            {
                double push = Math.Min(1, move.Length);
                if (push < DeadZone)
                {
                    target = Vec2.Zero;
                }
                else
                {
                    double amount = Math.Min(1, (push - DeadZone) / (0.8 - DeadZone));
                    double wanted = Math.Atan2(move.Y, move.X);
                    double error = Math.IEEERemainder(wanted - s.Heading, 2 * Math.PI);
                    double turn = StickTurnRate * dt;
                    s.Heading = Math.Abs(error) <= turn ? wanted : s.Heading + (error > 0 ? turn : -turn);
                    s.Heading = Math.IEEERemainder(s.Heading, 2 * Math.PI);
                    sprinting = input.Sprint && stamina > 0 && amount > 0.5;
                    double top = (sprinting ? SprintSpeed : RunSpeed) * speedScale;
                    // Run the way the stick points, not where the body faces mid-turn.
                    target = Vec2.Unit(wanted) * (top * Math.Max(0.35, amount));
                }
            }
            else
            {
                double steer = Math.Min(Math.Max(input.Steer, -1), 1);
                s.Heading -= steer * TurnRate * dt;
                s.Heading = Math.IEEERemainder(s.Heading, 2 * Math.PI);
                if (input.Throttle > 0)
                {
                    sprinting = input.Sprint && stamina > 0;
                    double top = (sprinting ? SprintSpeed : RunSpeed) * speedScale;
                    target = s.Forward * (top * Math.Min(input.Throttle, 1));
                }
                else if (input.Brake > 0)
                {
                    target = s.Forward * (-BackSpeed * Math.Min(input.Brake, 1));
                }
                else
                {
                    target = Vec2.Zero;
                }
            }

            if (sprinting)
            {
                stamina = Math.Max(0, stamina - dt / SprintSeconds);
            }
            else if (input.Sprint && stamina <= 0)
            {
                // Winded: still holding SPRINT on an empty tank.
            }
            else
            {
                stamina = Math.Min(1, stamina + dt / RefillSeconds);
            }

            var delta = target - s.Velocity;
            double change = Acceleration * dt;
            double gap = delta.Length;
            s.Velocity = gap <= change ? target : s.Velocity + delta * (change / gap);
            s.Position += s.Velocity * dt;
            s.IsDrifting = false;
            return s;
        }

        /// <summary>Without stamina tracking (a full tank every step).</summary>
        public static VehicleState Step(VehicleState state, VehicleInput input, double dt, double speedScale = 1)
        {
            double stamina = 1.0;
            return Step(state, input, dt, ref stamina, speedScale);
        }
    }
}
