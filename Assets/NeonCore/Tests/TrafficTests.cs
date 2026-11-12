using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Everyday traffic and people going in and out of shops.</summary>
    public class TrafficTests
    {
        readonly District district = District.PortAuroraDocks;
        const double dt = VehicleDynamics.FixedStep;

        City MakeCity(int traffic, ulong seed = 3) =>
            new City(district, GameCoreSpawns.SafehouseRoad, null, seed: seed, traffic: traffic);

        static void Run(City city, double seconds)
        {
            int steps = (int)Math.Round(seconds / dt, MidpointRounding.AwayFromZero);
            for (int n = 0; n < steps; n++) city.Step(VehicleInput.Idle, new CityActions(), dt);
        }

        public void TestTrafficSpawnsOnRoadsOutOfSight()
        {
            var c = MakeCity(10);
            Check.Equal(10, c.Traffic.Count);
            foreach (var t in c.Traffic)
            {
                var p = c.Vehicles[t.Vehicle].State.Position;
                Check.True(district.Tile(p).IsRoad(), $"traffic car spawned off the road at {p}");
                Check.GreaterOrEqual((p - c.PlayerPosition).Length, TrafficRules.SpawnDistance);
                Check.False(c.Vehicles[t.Vehicle].Owned);
            }
        }

        public void TestNoTrafficByDefault()
        {
            Check.Equal(0, new City(district, GameCoreSpawns.SafehouseRoad, null).Traffic.Count);
        }

        public void TestTrafficDrivesAroundAndStaysOnTheStreets()
        {
            var c = MakeCity(8);
            var start = c.Traffic.Select(t => c.Vehicles[t.Vehicle].State.Position).ToList();
            Run(c, 20);
            int moved = 0;
            for (int k = 0; k < c.Traffic.Count; k++)
            {
                var v = c.Vehicles[c.Traffic[k].Vehicle];
                if ((v.State.Position - start[k]).Length > 300) moved++;
                Check.False(district.Tile(v.State.Position).IsSolid(), "traffic ended up inside a wall");
                Check.Less(v.State.Speed, TrafficRules.CruiseSpeed + 60, "traffic should keep to an easy pace");
            }
            Check.GreaterOrEqual(moved, 5, "most traffic should get somewhere in 20 s");
        }

        public void TestTrafficStopsForSomeoneInTheRoad()
        {
            var c = MakeCity(1);
            int i = c.Traffic[0].Vehicle;
            // Put the car on a straight road heading east with the player standing in front.
            var road = district.RoadTiles.First(tile =>
                Enumerable.Range(1, 4).All(d => district.Tile(new TileCoord(tile.Col + d, tile.Row)).IsRoad()));
            var from = district.Center(road);
            c.Vehicles[i].State = new VehicleState(from, 0, new Vec2(150, 0));
            c.Teleport(from + new Vec2(110, 0), Math.PI);
            Run(c, 2);
            Check.True(c.Traffic[0].Yielding || c.Vehicles[i].State.Speed < 20);
            Check.Greater((c.Vehicles[i].State.Position - c.PlayerPosition).Length, 30, "it should stop short of the player");
        }

        public void TestTakingATrafficCarIsTheftAndItStopsDriving()
        {
            var c = MakeCity(1);
            int i = c.Traffic[0].Vehicle;
            c.Teleport(c.Vehicles[i].State.Position + new Vec2(0, 30), 0);
            c.Vehicles[i].State.Velocity = Vec2.Zero;
            var events = c.Step(VehicleInput.Idle, new CityActions(enterExit: true), dt);
            Check.True(events.Contains(CityEvent.Entered(i, true)));
            Check.Equal(0, c.Traffic.Count);
        }

        public void TestLaneOffsetKeepsRight()
        {
            var lane = TrafficRules.Lane(new[] { new Vec2(0, 0), new Vec2(100, 0), new Vec2(200, 0) });
            // Heading east, the right-hand side is south (y down).
            Check.True(lane.All(p => Math.Abs(p.Y + TrafficRules.LaneOffset) < 0.01));
        }

        // MARK: Shop doors

        public void TestPeopleGoIntoShopsAndComeBackOut()
        {
            var c = MakeCity(0, 11);
            Check.True(c.Crowd.Doors.Count > 0, "the docks have doors to walk into");
            var wentIn = new HashSet<int>();
            var cameOut = new HashSet<int>();
            for (int n = 0; n < (int)(180 / dt); n++)
            {
                c.Step(VehicleInput.Idle, new CityActions(), dt);
                foreach (var p in c.Crowd.People)
                {
                    if (p.Mode == PedestrianMode.Inside) wentIn.Add(p.Id);
                    else if (wentIn.Contains(p.Id) && p.Mode == PedestrianMode.Walk) cameOut.Add(p.Id);
                }
            }
            Check.True(wentIn.Count > 0, "someone should pop into a shop in three minutes");
            Check.True(cameOut.Count > 0, "and come back out again");
        }

        public void TestPeopleInsideCanNotBeHitOrScared()
        {
            var crowd = new Crowd(district, 1, Vec2.Zero, 1, new[] { new Crowd.Door(new Vec2(10, 10), new Vec2(10, 20)) });
            var p = crowd.People[0];
            p.Mode = PedestrianMode.Inside;
            p.Door = 0;
            p.Timer = 5;
            crowd.People[0] = p;
            Check.False(crowd.KnockDown(0));
            crowd.Scare(crowd.People[0].Position, 1_000);
            Check.Equal(PedestrianMode.Inside, crowd.People[0].Mode);
            Check.False(crowd.People[0].IsOut);
        }
    }
}
