using System;

namespace NeonCore.Tests
{
    public class CollisionTests
    {
        readonly Rect wall = new Rect(100, -500, 50, 1000);

        public void TestNoContactLeavesStateUnchanged()
        {
            var s = new VehicleState(new Vec2(0, 0), velocity: new Vec2(100, 0));
            var r = Collision.Resolve(s, 15, new[] { wall });
            Check.False(r.Hit);
            Check.Equal(s, r.State);
        }

        public void TestHittingAWallPushesOutAndBounces()
        {
            var s = new VehicleState(new Vec2(90, 0), velocity: new Vec2(300, 0));
            var r = Collision.Resolve(s, 15, new[] { wall }, 0.5);
            Check.True(r.Hit);
            Check.Near(300, r.ImpactSpeed, 0.001);
            Check.Near(85, r.State.Position.X, 0.001);
            Check.Near(-150, r.State.Velocity.X, 0.001);
        }

        public void TestSlidingAlongAWallKeepsParallelSpeed()
        {
            var s = new VehicleState(new Vec2(90, 0), velocity: new Vec2(50, 400));
            var r = Collision.Resolve(s, 15, new[] { wall }, 0);
            Check.Near(400, r.State.Velocity.Y, 0.001);
            Check.Near(0, r.State.Velocity.X, 0.001);
        }

        public void TestMovingAwayIsNotAnImpact()
        {
            var s = new VehicleState(new Vec2(90, 0), velocity: new Vec2(-200, 0));
            var r = Collision.Resolve(s, 15, new[] { wall });
            Check.False(r.Hit);
            Check.Near(85, r.State.Position.X, 0.001, "still pushed out of overlap");
        }

        public void TestCentreInsideRectIsPushedOutShortestWay()
        {
            var s = new VehicleState(new Vec2(105, 0), velocity: Vec2.Zero);
            var r = Collision.Resolve(s, 15, new[] { wall });
            Check.LessOrEqual(r.State.Position.X, 85.001);
        }

        public void TestCarStaysInsideTheTestLot()
        {
            var lot = TestLot.Standard;
            var s = new VehicleState(lot.Spawn, -Math.PI / 2);   // facing the bottom wall
            for (int n = 0; n < 600; n++)
            {
                s = VehicleDynamics.Step(s, new VehicleInput(throttle: 1), VehicleSpec.Vesper, VehicleDynamics.FixedStep);
                s = Collision.Resolve(s, VehicleSpec.Vesper.Radius, lot.Solids).State;
            }
            Check.True(lot.Bounds.Contains(s.Position));
        }

        public void TestTestLotSpawnIsClearOfBlocks()
        {
            var lot = TestLot.Standard;
            var s = new VehicleState(lot.Spawn);
            Check.False(Collision.Resolve(s, 15, lot.Solids).Hit);
            Check.Equal(lot.Spawn, Collision.Resolve(s, 15, lot.Solids).State.Position);
        }
    }
}
