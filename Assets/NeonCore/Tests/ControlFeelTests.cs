using System;

namespace NeonCore.Tests
{
    /// <summary>Point-to-drive stick steering, direct on-foot movement, sprint and cruisers that don't
    /// flatten runners.</summary>
    public class ControlFeelTests
    {
        const double dt = VehicleDynamics.FixedStep;

        static double Rem(double a) => Math.IEEERemainder(a, 2 * Math.PI);

        void Drive(ref VehicleState car, Vec2 stick, double seconds, VehicleSpec? specOrNull = null, bool brake = false)
        {
            var spec = specOrNull ?? VehicleSpec.Vesper;
            var driver = new StickDriver();
            for (int n = 0; n < (int)(seconds * 60); n++)
            {
                var input = driver.Input(stick, brake, false, car, spec);
                car = VehicleDynamics.Step(car, input, spec, dt);
            }
        }

        public void TestStickUpDrivesNorthFromAStandstill()
        {
            var car = new VehicleState(Vec2.Zero, Math.PI / 2);
            Drive(ref car, new Vec2(0, 1), 1.5);
            Check.Greater(car.Position.Y, 200);
            Check.Near(0, car.Position.X, 1);
        }

        public void TestStickTurnsTheCarToFaceTheStick()
        {
            // Facing north at speed; push the stick east and the car swings round to head east.
            var car = new VehicleState(Vec2.Zero, Math.PI / 2, new Vec2(0, 300));
            Drive(ref car, new Vec2(1, 0), 1.5);
            Check.Near(0, Rem(car.Heading), 0.15);
            Check.Greater(car.Velocity.X, 150);
        }

        public void TestStickIsScreenAlignedWhicheverWayTheCarFaces()
        {
            // Facing south: pushing left still goes left (west), not the car's left.
            var car = new VehicleState(Vec2.Zero, -Math.PI / 2, new Vec2(0, -250));
            Drive(ref car, new Vec2(-1, 0), 1.5);
            Check.Less(car.Position.X, -150);
        }

        public void TestPullingBackAtSpeedBrakesThenReverses()
        {
            var car = new VehicleState(Vec2.Zero, Math.PI / 2, new Vec2(0, 400));
            var driver = new StickDriver();
            var first = driver.Input(new Vec2(0, -1), false, false, car, VehicleSpec.Vesper);
            Check.Equal(1.0, first.Brake);
            Check.Equal(0.0, first.Throttle);
            Drive(ref car, new Vec2(0, -1), 2.5);
            // Stopped, then backed up south without spinning round.
            Check.Less(car.ForwardSpeed, -20);
            Check.Near(0, Rem(car.Heading - Math.PI / 2), 0.3);
        }

        public void TestCentredStickCoasts()
        {
            var driver = new StickDriver();
            var car = new VehicleState(Vec2.Zero, 0, new Vec2(200, 0));
            var input = driver.Input(new Vec2(0.05, 0), false, false, car, VehicleSpec.Vesper);
            Check.Equal(0.0, input.Throttle);
            Check.Equal(0.0, input.Steer);
        }

        public void TestCarCanTakeARightAngleTurnWithinTwoLanes()
        {
            // Flat out north, then the stick goes east: heading east within 256 points of forward travel.
            var car = new VehicleState(Vec2.Zero, Math.PI / 2, new Vec2(0, VehicleSpec.Vesper.MaxSpeed));
            var driver = new StickDriver();
            bool turned = false;
            for (int n = 0; n < 180; n++)
            {
                var input = driver.Input(new Vec2(1, 0), false, false, car, VehicleSpec.Vesper);
                car = VehicleDynamics.Step(car, input, VehicleSpec.Vesper, dt);
                if (Math.Abs(Rem(car.Heading)) < 0.2)
                {
                    turned = true;
                    break;
                }
            }
            Check.True(turned);
            Check.Less(car.Position.Y, 256);
        }

        // MARK: On foot

        public void TestFootStickRunsTheWayItPoints()
        {
            var body = new VehicleState(Vec2.Zero, Math.PI / 2);
            double stamina = 1.0;
            for (int n = 0; n < 60; n++)
                body = FootDynamics.Step(body, new VehicleInput(move: new Vec2(-1, 0)), dt, ref stamina);
            Check.Less(body.Position.X, -FootDynamics.RunSpeed * 0.8);
            Check.Near(0, body.Position.Y, 2);
            Check.Near(FootDynamics.RunSpeed, body.Speed, 1);
            Check.Near(0, Rem(body.Heading - Math.PI), 0.01);
        }

        public void TestFootStopsQuicklyWhenTheStickIsReleased()
        {
            var body = new VehicleState(Vec2.Zero, 0, new Vec2(FootDynamics.RunSpeed, 0));
            double stamina = 1.0;
            for (int n = 0; n < 12; n++)
                body = FootDynamics.Step(body, new VehicleInput(move: Vec2.Zero), dt, ref stamina);
            Check.Near(0, body.Speed, 0.01);
        }

        public void TestSprintIsFasterAndRunsOutThenRefills()
        {
            var body = new VehicleState(Vec2.Zero, 0);
            double stamina = 1.0;
            var sprint = new VehicleInput(move: new Vec2(1, 0), sprint: true);
            for (int n = 0; n < 30; n++) body = FootDynamics.Step(body, sprint, dt, ref stamina);
            Check.Near(FootDynamics.SprintSpeed, body.Speed, 1);
            for (int n = 0; n < (int)(FootDynamics.SprintSeconds * 60); n++) body = FootDynamics.Step(body, sprint, dt, ref stamina);
            for (int n = 0; n < 20; n++) body = FootDynamics.Step(body, sprint, dt, ref stamina);
            Check.Equal(0.0, stamina);
            Check.Near(FootDynamics.RunSpeed, body.Speed, 1);
            for (int n = 0; n < (int)(FootDynamics.RefillSeconds * 60) + 2; n++)
                body = FootDynamics.Step(body, new VehicleInput(move: Vec2.Zero), dt, ref stamina);
            Check.Equal(1.0, stamina);
        }

        public void TestRunningIsFasterThanBefore()
        {
            // Realistic in 3D: a 6-8.5 m/s jog.
            Check.GreaterOrEqual(FootDynamics.RunSpeed, 6 * 12.8);
            Check.LessOrEqual(FootDynamics.RunSpeed, 8.5 * 12.8);
            Check.Greater(FootDynamics.SprintSpeed, PatrolBrain.FootChaseSpeed);
            Check.Greater(PatrolBrain.FootChaseSpeed, FootDynamics.RunSpeed);
        }

        public void TestCruiserChasingARunnerKeepsUnderTheFootChaseCap()
        {
            var district = District.PortAuroraDocks;
            // A straight stretch of Harbor Avenue: patrol behind a runner, both heading east.
            var start = district.Center(new TileCoord(3, 20));
            var patrol = new Patrol(1, new VehicleState(start, 0, new Vec2(PatrolBrain.FootChaseSpeed, 0))) { Mode = PatrolMode.Chase };
            var rng = new SplitMix64(3);
            var runner = new VehicleState(start + new Vec2(400, 0), 0, new Vec2(FootDynamics.RunSpeed, 0));
            double top = 0.0;
            for (int n = 0; n < 120; n++)
            {
                runner.Position += runner.Velocity * dt;
                PatrolBrain.Step(patrol, runner, 3, district, ref rng, dt, playerOnFoot: true);
                top = Math.Max(top, patrol.Car.Speed);
            }
            Check.LessOrEqual(top, PatrolBrain.FootChaseSpeed + 30);
        }

        public void TestCityWalksWithTheStickAndSpendsStamina()
        {
            var city = new City(District.PortAuroraDocks, GameCoreSpawns.SafehouseRoad, null,
                                new UpgradeLevels(), new Inventory(), 0, 1);
            var before = city.Foot.Position;
            for (int n = 0; n < 30; n++)
                city.Step(new VehicleInput(move: new Vec2(1, 0), sprint: true), new CityActions(), dt);
            Check.Greater(city.Foot.Position.X, before.X + 40);
            Check.Less(city.Stamina, 1);
        }
    }
}
