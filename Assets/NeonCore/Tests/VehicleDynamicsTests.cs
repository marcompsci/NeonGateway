using System;

namespace NeonCore.Tests
{
    public class VehicleDynamicsTests
    {
        readonly VehicleSpec spec = VehicleSpec.Vesper;
        const double dt = VehicleDynamics.FixedStep;

        VehicleState Run(VehicleState state, VehicleInput input, double seconds)
        {
            var s = state;
            int steps = (int)Math.Round(seconds / dt, MidpointRounding.AwayFromZero);
            for (int n = 0; n < steps; n++) s = VehicleDynamics.Step(s, input, spec, dt);
            return s;
        }

        public void TestFullThrottleReachesButNeverExceedsTopSpeed()
        {
            var s = Run(VehicleState.Default, new VehicleInput(throttle: 1), 4);
            Check.Near(spec.MaxSpeed, s.ForwardSpeed, 0.001);
            var later = Run(s, new VehicleInput(throttle: 1), 2);
            Check.LessOrEqual(later.Speed, spec.MaxSpeed + 0.001);
        }

        public void TestCarMovesInTheDirectionItFaces()
        {
            var start = new VehicleState(Vec2.Zero, Math.PI / 2);   // facing +y
            var s = Run(start, new VehicleInput(throttle: 1), 1);
            Check.Greater(s.Position.Y, 100);
            Check.Near(0, s.Position.X, 0.001);
        }

        public void TestBrakeStopsTheCarThenReversesUpToCap()
        {
            var moving = Run(VehicleState.Default, new VehicleInput(throttle: 1), 2);
            var stopped = Run(moving, new VehicleInput(brake: 1), 0.6);
            Check.Less(stopped.ForwardSpeed, moving.ForwardSpeed * 0.5);

            var reversing = Run(moving, new VehicleInput(brake: 1), 5);
            Check.Less(reversing.ForwardSpeed, 0, "holding brake at a stop should reverse");
            Check.GreaterOrEqual(reversing.ForwardSpeed, -spec.ReverseMaxSpeed - 0.001);
        }

        public void TestCoastingSlowsToAStop()
        {
            var moving = Run(VehicleState.Default, new VehicleInput(throttle: 1), 2);
            var coasted = Run(moving, VehicleInput.Idle, 6);
            Check.Near(0, coasted.Speed, 0.001);
        }

        public void TestNoSpinInPlaceAtRest()
        {
            var start = new VehicleState(Vec2.Zero, 0.3);
            var s = Run(start, new VehicleInput(steer: 1), 2);
            Check.Near(0.3, s.Heading, 0.0001);
            Check.Equal(Vec2.Zero, s.Position);
        }

        public void TestSteerRightTurnsClockwise()
        {
            var moving = Run(new VehicleState(Vec2.Zero, Math.PI / 2), new VehicleInput(throttle: 1), 1);
            var turned = Run(moving, new VehicleInput(throttle: 1, steer: 1), 0.3);
            Check.Less(turned.Heading, moving.Heading, "steering right should decrease heading");
            Check.Greater(turned.Position.X, moving.Position.X, "car should drift toward +x");
        }

        public void TestReversingFlipsSteering()
        {
            var reversing = Run(new VehicleState(Vec2.Zero, Math.PI / 2), new VehicleInput(brake: 1), 2);
            var turned = Run(reversing, new VehicleInput(brake: 1, steer: 1), 0.3);
            Check.Greater(turned.Heading, reversing.Heading);
        }

        public void TestDriftKeepsMoreSidewaysSlideThanGrip()
        {
            var fast = Run(VehicleState.Default, new VehicleInput(throttle: 1), 3);
            var grip = Run(fast, new VehicleInput(throttle: 1, steer: 1), 0.5);
            var drift = Run(fast, new VehicleInput(throttle: 1, steer: 1, drift: true), 0.5);
            Check.Greater(Math.Abs(drift.SidewaysSpeed), Math.Abs(grip.SidewaysSpeed) * 2);
            Check.True(drift.IsDrifting);
            Check.Greater(drift.DriftScore, 0);
        }

        public void TestNormalCorneringIsNotScoredAsDrift()
        {
            var fast = Run(VehicleState.Default, new VehicleInput(throttle: 1), 3);
            var grip = Run(fast, new VehicleInput(throttle: 1, steer: 1), 0.5);
            Check.False(grip.IsDrifting);
            Check.Equal(0.0, grip.DriftScore);
        }

        public void TestRoughlyFrameRateIndependent()
        {
            var a = VehicleState.Default;
            var b = VehicleState.Default;
            var input = new VehicleInput(throttle: 1, steer: 0.5);
            for (int n = 0; n < 120; n++) a = VehicleDynamics.Step(a, input, spec, 1.0 / 60);
            for (int n = 0; n < 240; n++) b = VehicleDynamics.Step(b, input, spec, 1.0 / 120);
            Check.Less((a.Position - b.Position).Length, 25);
        }

        public void TestInputIsClamped()
        {
            var wild = Run(VehicleState.Default, new VehicleInput(throttle: 9, steer: -40), 4);
            Check.LessOrEqual(wild.Speed, spec.MaxSpeed + 0.001);
        }

        public void TestHeadingStaysNormalized()
        {
            var fast = Run(VehicleState.Default, new VehicleInput(throttle: 1), 2);
            var spun = Run(fast, new VehicleInput(throttle: 1, steer: 1), 10);
            Check.LessOrEqual(Math.Abs(spun.Heading), Math.PI + 0.0001);
        }
    }
}
