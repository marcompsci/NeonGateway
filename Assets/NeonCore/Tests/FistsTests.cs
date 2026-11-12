using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    public class FistsTests
    {
        readonly District district = District.PortAuroraDocks;
        const double dt = VehicleDynamics.FixedStep;

        /// <summary>Rows as before the city grew north.</summary>
        Vec2 At(int c, int r) => district.Center(new TileCoord(c, r + 16));

        City MakeCity(Vec2? offset)
        {
            var c = new City(district, new SpawnPoint(At(12, 4), 0), null, seed: 3, parked: new ParkedSpawn[0],
                             pickups: new PickupSpawn[0]);
            c.Crowd.People = offset is Vec2 o
                ? new List<Pedestrian> { new Pedestrian(8, At(12, 4) + o, Math.PI, At(12, 4) + o, 1) }
                : new List<Pedestrian>();
            c.Pursuit.Patrols = new List<Patrol>();
            return c;
        }

        static List<CityEvent> ThrowStrike(City c, Strike s)
        {
            var events = c.Step(VehicleInput.Idle, new CityActions(strike: s), dt);
            for (int n = 0; n < 30; n++) events.AddRange(c.Step(VehicleInput.Idle, new CityActions(), dt));   // recover
            return events;
        }

        public void TestPunchLandsOnSomeoneInFront()
        {
            var c = MakeCity(new Vec2(40, 0));
            Check.True(ThrowStrike(c, Strike.Jab).Contains(CityEvent.Punch(Strike.Jab, true)));
        }

        public void TestPunchingAirMisses()
        {
            var c = MakeCity(null);
            Check.True(ThrowStrike(c, Strike.Jab).Contains(CityEvent.Punch(Strike.Jab, false)));
        }

        public void TestHooksReachTheirOwnSide()
        {
            // Facing east; someone up-left (anticlockwise side) is a left-hook target.
            var c = MakeCity(new Vec2(28, 26));
            Check.True(ThrowStrike(c, Strike.Left).Contains(CityEvent.Punch(Strike.Left, true)));
            var d = MakeCity(new Vec2(28, 26));
            Check.True(ThrowStrike(d, Strike.Right).Contains(CityEvent.Punch(Strike.Right, false)),
                       "a right hook swings the other way");
        }

        public void TestTwoHooksKnockSomeoneDown()
        {
            var c = MakeCity(new Vec2(40, 0));
            var events = ThrowStrike(c, Strike.Left);
            Check.False(events.Contains(CityEvent.PedestrianDown(8)));
            // They got pushed back a step; follow up.
            var p = c.Crowd.People[0];
            p.Position = At(12, 4) + new Vec2(40, 0);
            c.Crowd.People[0] = p;
            events = ThrowStrike(c, Strike.Right);
            Check.True(events.Contains(CityEvent.PedestrianDown(8)));
        }

        public void TestPunchingAnOfficerStartsTheShooting()
        {
            var c = MakeCity(null);
            c.Pursuit.Add(HeatEvent.MissionEvent(35));
            c.Officers = new List<Officer> { new Officer(1, 99, At(12, 4) + new Vec2(40, 0), Math.PI, 1) };
            c.Standoff = Standoff.Warning(5);
            Check.True(ThrowStrike(c, Strike.Jab).Contains(CityEvent.CopsOpenFire));
        }
    }
}
