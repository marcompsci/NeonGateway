using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Harbor Patrol on foot: pulling over, the 5-second warning, shooting back, giving up.</summary>
    public class OfficersTests
    {
        readonly District district = District.PortAuroraDocks;
        const double dt = VehicleDynamics.FixedStep;

        /// <summary>Rows as before the city grew north.</summary>
        Vec2 At(int col, int row) => district.Center(new TileCoord(col, row + 16));

        /// <summary>On foot on the avenue with a chasing cruiser a little way east.</summary>
        City StandoffCity(double stars = 35, bool armed = false)
        {
            var inv = new Inventory();
            if (armed) inv.Add(WeaponID.Pistol, 30);
            var city = new City(district, new SpawnPoint(At(12, 4), 0), null, inventory: inv, seed: 7,
                                parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            city.Crowd.People = new List<Pedestrian>();
            if (stars > 0) city.Pursuit.Add(HeatEvent.MissionEvent(stars));
            var patrol = new Patrol(50, new VehicleState(At(12, 4) + new Vec2(220, 0), Math.PI)) { Mode = PatrolMode.Chase };
            city.Pursuit.Patrols = new List<Patrol> { patrol };
            return city;
        }

        /// <summary>Pacing up and down (so it isn't giving up), for `seconds`.</summary>
        static List<CityEvent> Pace(City city, double seconds, bool fire = false)
        {
            var events = new List<CityEvent>();
            int steps = (int)Math.Round(seconds / dt, MidpointRounding.AwayFromZero);
            for (int n = 0; n < steps; n++)
            {
                var dir = (n / 30) % 2 == 0 ? new Vec2(-1, 0) : new Vec2(1, 0);
                events.AddRange(city.Step(new VehicleInput(move: dir), new CityActions(fire: fire), dt));
                if (events.Contains(CityEvent.Busted)) break;
            }
            return events;
        }

        static int CopShots(List<CityEvent> events) => events.Count(e => e.Kind == CityEventKind.CopShot);

        public void TestOfficersGetOutAndWarnFiveSecondsBeforeShooting()
        {
            var city = StandoffCity();
            var events = Pace(city, 0.5);
            Check.True(events.Contains(CityEvent.OfficersOut(50)), "the cruiser pulls over");
            Check.True(events.Contains(CityEvent.CopsWarning));
            Check.Equal(2, city.Officers.Count);
            Check.Equal((int?)5, city.Standoff.SecondsLeft);
            events = Pace(city, 4.3);
            Check.Equal(0, CopShots(events), "no shots during the warning");
            Check.NotNull(city.Standoff.SecondsLeft);
            events = Pace(city, 3);
            Check.True(events.Contains(CityEvent.CopsOpenFire));
            Check.Greater(CopShots(events), 0, "they shoot once the warning is up");
            Check.Less(city.Health, City.MaxHealth);
        }

        public void TestShootingAtCopsMeansImmediateReturnFire()
        {
            var city = StandoffCity(0, true);
            // Facing the cruiser (east), pull the trigger once.
            var first = city.Step(VehicleInput.Idle, new CityActions(fire: true), dt);
            Check.True(first.Contains(CityEvent.CopsOpenFire), "no warning after shooting at a cruiser");
            Check.True(first.Contains(CityEvent.OfficersOut(50)), "the officers jump out");
            Check.True(city.Standoff.IsFiring);
            Check.GreaterOrEqual(city.Pursuit.Heat.Stars, 2);
            var events = Pace(city, 1.2);
            Check.Greater(CopShots(events), 0, "they fire back within about a second");
        }

        public void TestStandingStillIsGivingUp()
        {
            var city = StandoffCity();
            var events = new List<CityEvent>();
            for (int n = 0; n < (int)(4.5 / dt); n++)
            {
                events.AddRange(city.Step(VehicleInput.Idle, new CityActions(), dt));
                if (events.Contains(CityEvent.Busted)) break;
            }
            Check.True(events.Contains(CityEvent.Busted), "hands up before the warning ends: arrested, not shot");
            Check.Equal(0, CopShots(events));
        }

        public void TestOfficersCanBeKnockedDown()
        {
            var city = StandoffCity(armed: true);
            Pace(city, 0.3);
            Check.Equal(2, city.Officers.Count);
            // Face the nearest officer and fire until one goes down.
            bool downed = false;
            for (int n = 0; n < (int)(4 / dt); n++)
            {
                if (downed) continue;
                var standing = city.Officers.Where(o => !o.IsDown).ToList();
                if (standing.Count > 0)
                {
                    var o = standing.OrderBy(x => (x.Position - city.Foot.Position).Length).First();
                    var d = o.Position - city.Foot.Position;
                    city.Foot.Heading = Math.Atan2(d.Y, d.X);
                }
                var events = city.Step(VehicleInput.Idle, new CityActions(fire: true), dt);
                downed = events.Any(e => e.Kind == CityEventKind.OfficerDown);
            }
            Check.True(downed);
            Check.True(city.Standoff.IsFiring, "shooting an officer ends the warning");
        }

        public void TestOfficersGoBackWhenTheHeatIsGone()
        {
            var city = StandoffCity();
            Pace(city, 0.5);
            Check.True(city.Officers.Count > 0);
            city.Pursuit.CalmDown();
            Pace(city, 6);
            Check.Equal(0, city.Officers.Count, "back in the cruiser");
            Check.Equal(Standoff.None, city.Standoff);
            Check.False(city.Pursuit.Patrols.FirstOrDefault(p => p.Id == 50)?.Parked ?? false);
        }

        public void TestLowHeatStaysInTheCar()
        {
            var city = StandoffCity(12);   // one star: a ticket, not a standoff
            var events = Pace(city, 1);
            Check.False(events.Contains(CityEvent.OfficersOut(50)));
            Check.Equal(0, city.Officers.Count);
        }
    }
}
