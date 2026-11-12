using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>Point-to-point steering with a recovery move: brakes for sharp turns, and backs up when
    /// the target is behind or the car is stuck. A value type: keep it in a field (not a property)
    /// so `Steer` mutates the stored copy.</summary>
    public struct Driver
    {
        /// <summary>Optional top speed in points/s.</summary>
        public double? SpeedCap;
        private double reverseTime;
        private double stuckTime;

        public Driver(double? speedCap)
        {
            SpeedCap = speedCap;
            reverseTime = 0;
            stuckTime = 0;
        }

        public VehicleInput Steer(Vec2 target, VehicleState car, double dt)
        {
            var toTarget = target - car.Position;
            double error = Math.IEEERemainder(Math.Atan2(toTarget.Y, toTarget.X) - car.Heading, 2 * Math.PI);
            double speed = car.Speed;

            if (reverseTime <= 0 && ((Math.Abs(error) > 2.4 && speed < 80) || stuckTime > 0.8))
            {
                reverseTime = 0.9;
                stuckTime = 0;
            }
            if (reverseTime > 0)
            {
                reverseTime -= dt;
                // Reversing flips steering, so steer the other way to swing the nose round.
                return new VehicleInput(0, 1, Math.Min(Math.Max(error * 2.5, -1), 1));
            }
            stuckTime = speed < 40 ? stuckTime + dt : 0;

            bool sharpTurn = Math.Abs(error) > 0.5 && speed > 230;
            bool overCap = SpeedCap is double cap && speed > cap;
            // Well over the cap and still rolling forward: brake, don't just coast.
            bool wayOverCap = SpeedCap is double cap2 && car.ForwardSpeed > cap2 + 30;
            return new VehicleInput(sharpTurn || overCap ? 0 : 1, sharpTurn || wayOverCap ? 1 : 0,
                                    Math.Min(Math.Max(-error * 2.5, -1), 1));
        }
    }

    /// <summary>A route-follower used by patrols, tests and hands-free debug driving.</summary>
    public sealed class Autopilot
    {
        public readonly IReadOnlyList<Vec2> Waypoints;
        public int Index { get; private set; }
        public Driver Driver;

        Autopilot(IReadOnlyList<Vec2> waypoints, Driver driver, int index)
        {
            Waypoints = waypoints;
            Driver = driver;
            Index = index;
        }

        /// <summary>Swift's failable `init?`: null when there's no route.</summary>
        public static Autopilot Create(District district, Vec2 start, Vec2 target, double? speedCap = null)
        {
            var route = district.DrivingRoute(district.Coord(start), district.Coord(target));
            if (route == null || route.Count == 0) return null;
            return new Autopilot(route.Select(district.Center).ToArray(), new Driver(speedCap), 0);
        }

        public Autopilot Clone() => new Autopilot(Waypoints, Driver, Index);

        public bool IsFinished => Index >= Waypoints.Count - 1;
        public Vec2 Destination => Waypoints[Waypoints.Count - 1];

        public VehicleInput Input(VehicleState car, double dt = VehicleDynamics.FixedStep)
        {
            while (Index < Waypoints.Count - 1 && (Waypoints[Index] - car.Position).Length < 110) Index++;
            // Arrived: stop rather than circle the last waypoint.
            if (Index == Waypoints.Count - 1 && (Destination - car.Position).Length < 70)
                return car.ForwardSpeed > 15 ? new VehicleInput(brake: 1) : VehicleInput.Idle;
            var target = Waypoints[Index];
            if (Index < Waypoints.Count - 1 && (Waypoints[Index] - car.Position).Length < 200)
                target = Waypoints[Index + 1];
            return Driver.Steer(target, car, dt);
        }
    }
}
