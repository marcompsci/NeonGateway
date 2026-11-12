using System;

namespace NeonCore
{
    /// <summary>"Point where you want to go" driving for a touch stick. The stick is in world space
    /// (+y = north); the driver steers the nose round to it, feeds gas with push, lifts for tight
    /// corners, and backs up when the stick points behind a slow car.</summary>
    public struct StickDriver : IEquatable<StickDriver>
    {
        /// <summary>Below this push the stick counts as centred.</summary>
        public const double DeadZone = 0.14;
        /// <summary>Steering gain: radians of heading error for full lock.</summary>
        public const double SteerGain = 2.4;
        /// <summary>The stick this far (radians) behind the car means "brake / reverse".</summary>
        public const double ReverseAngle = 2.15;
        /// <summary>Within this of dead astern, pulling back brakes in a straight line.</summary>
        public const double StraightBack = 2.7;
        /// <summary>Slower than this (points/s) and pulling back reverses instead of braking.</summary>
        public const double ReverseSpeed = 70.0;

        public bool Reversing { get; private set; }

        public VehicleInput Input(Vec2 stick, bool brake, bool drift, VehicleState car, VehicleSpec spec)
        {
            double push = Math.Min(1, stick.Length);
            if (!(push >= DeadZone))
            {
                Reversing = false;
                return new VehicleInput(0, brake ? 1 : 0, 0, drift);
            }
            // Rescale so the first bit past the dead zone is gentle and the edge is full.
            double amount = Math.Min(1, (push - DeadZone) / (0.85 - DeadZone));
            double wanted = Math.Atan2(stick.Y, stick.X);
            double error = Wrap(wanted - car.Heading);
            double forward = car.ForwardSpeed;

            if (Reversing)
            {
                // Keep backing up while the stick stays behind; let go once it's in front.
                if (Math.Abs(error) < Math.PI / 2 || brake)
                {
                    Reversing = false;
                }
                else
                {
                    // Backing up: the tail points at the stick, steering is mirrored.
                    double tailError = Wrap(wanted - (car.Heading + Math.PI));
                    return new VehicleInput(0, amount, Math.Max(-1, Math.Min(1, tailError * SteerGain)), false);
                }
            }

            if (Math.Abs(error) > ReverseAngle)
            {
                if (forward > ReverseSpeed)
                {
                    // Moving and the stick's pulled back: brake (and swing round if off to one side).
                    double steer = Math.Abs(error) > StraightBack ? 0 : SteerFor(error);
                    return new VehicleInput(0, 1, steer, drift);
                }
                Reversing = true;
                double tail = Wrap(wanted - (car.Heading + Math.PI));
                return new VehicleInput(0, amount, Math.Max(-1, Math.Min(1, tail * SteerGain)), false);
            }

            // Ease off the gas in a tight corner at speed; flat out once lined up.
            double speedShare = Math.Max(0, forward) / Math.Max(1, spec.MaxSpeed);
            double throttle = amount;
            if (Math.Abs(error) > 0.9 && speedShare > 0.45) throttle *= 0.25;
            else if (Math.Abs(error) > 0.5 && speedShare > 0.6) throttle *= 0.6;
            // A very sharp turn at speed gets a dab of brake too.
            double dab = Math.Abs(error) > 1.3 && speedShare > 0.55 && !drift ? 0.5 : 0;
            return new VehicleInput(dab > 0 ? 0 : throttle, brake ? 1 : dab, SteerFor(error), drift);
        }

        /// <summary>Positive steer = right = heading decreases, so a positive (left) error steers left.</summary>
        internal static double SteerFor(double error) => Math.Max(-1, Math.Min(1, -error * SteerGain));

        internal static double Wrap(double a) => Math.IEEERemainder(a, 2 * Math.PI);

        public bool Equals(StickDriver o) => Reversing == o.Reversing;
        public override bool Equals(object obj) => obj is StickDriver o && Equals(o);
        public override int GetHashCode() => Reversing.GetHashCode();
    }
}
