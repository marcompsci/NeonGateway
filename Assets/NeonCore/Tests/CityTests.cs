using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>On foot, switching vehicles, guns and the crowd: the open-city layer of Port Aurora.</summary>
    public class CityTests
    {
        readonly District district = District.PortAuroraDocks;
        const double dt = VehicleDynamics.FixedStep;

        /// <summary>Rows as before the city grew north.</summary>
        Vec2 At(int col, int row) => district.Center(new TileCoord(col, row + 16));

        City OnFoot(int col, int row, double heading, IReadOnlyList<ParkedSpawn> parked = null,
                    IReadOnlyList<PickupSpawn> pickups = null, Inventory inventory = null) =>
            new City(district, new SpawnPoint(At(col, row), heading), null, inventory: inventory ?? new Inventory(),
                     seed: 7, parked: parked ?? new ParkedSpawn[0], pickups: pickups ?? new PickupSpawn[0]);

        /// <summary>Runs the city for `seconds` with the same input; returns every event.</summary>
        static List<CityEvent> Run(City city, double seconds, VehicleInput input = default, CityActions actions = default)
        {
            var events = new List<CityEvent>();
            int steps = (int)Math.Round(seconds / dt, MidpointRounding.AwayFromZero);
            for (int n = 0; n < steps; n++) events.AddRange(city.Step(input, actions, dt));
            return events;
        }

        static List<CityEvent> Tap(City city) => city.Step(VehicleInput.Idle, new CityActions(enterExit: true), dt);

        static bool HasShot(List<CityEvent> events, out ShotTrace trace)
        {
            foreach (var e in events)
            {
                if (e.Kind != CityEventKind.Shot) continue;
                trace = e.Trace;
                return true;
            }
            trace = default;
            return false;
        }

        static void SetPeople(City city, params Pedestrian[] people) => city.Crowd.People = people.ToList();

        static Pedestrian Person(int id, Vec2 p, double heading = 0, int look = 0) => new Pedestrian(id, p, heading, p, look);

        // MARK: Content

        public void TestParkedVehiclesAndPickupsSitInTheOpen()
        {
            foreach (var spot in District.DocksParked)
            {
                Check.False(district.Tile(spot.Tile).IsSolid(), $"{spot.Model} at {spot.Tile}");
                var state = new VehicleState(district.Center(spot.Tile), spot.Heading);
                var solids = district.Solids(state.Position, spot.Model.Spec().Radius);
                Check.False(Collision.Resolve(state, spot.Model.Spec().Radius, solids).Hit,
                            $"{spot.Model} at {spot.Tile} touches a wall");
            }
            foreach (var spot in District.DocksPickups)
                Check.False(district.Tile(spot.Tile).IsSolid(), $"{spot.Weapon} pickup at {spot.Tile}");
            Check.True(District.DocksParked.Any(p => p.Model.IsMotorcycle()), "a bike to find");
            Check.Equal(ZoneKind.Shop, district.Zones[ZoneID.GunStore].Kind);
        }

        public void TestNewVehiclesFeelDifferent()
        {
            Check.Greater(VehicleSpec.Flicker.Acceleration, VehicleSpec.Vesper.Acceleration);
            Check.Less(VehicleSpec.Flicker.MaxIntegrity, VehicleSpec.Vesper.MaxIntegrity);
            Check.Greater(VehicleSpec.Ridgeback.MaxIntegrity, VehicleSpec.Dorado.MaxIntegrity);
            Check.Less(VehicleSpec.Ridgeback.MaxSpeed, VehicleSpec.Dorado.MaxSpeed);
            Check.True(new[] { VehicleID.Vesper, VehicleID.Dorado, VehicleID.Ridgeback, VehicleID.Flicker }
                       .All(VehicleIDExtensions.Drivable.Contains));
            Check.False(VehicleIDExtensions.Drivable.Contains(VehicleID.HarborPatrol));
            Check.False(VehicleIDExtensions.Drivable.Contains(VehicleID.Hauler));
        }

        // MARK: On foot

        public void TestRunningOnFootIsSlowerThanDrivingAndStopsAtWalls()
        {
            // Harbor Avenue, facing north into the buildings at row 3.
            var city = OnFoot(14, 4, Math.PI / 2);
            Run(city, 2, new VehicleInput(throttle: 1));
            Check.False(district.Tile(city.Foot.Position).IsSolid());
            Check.Equal(4 + 16, district.Coord(city.Foot.Position).Row, "stopped at the wall");

            var open = OnFoot(6, 4, 0);
            Run(open, 1, new VehicleInput(throttle: 1));
            Check.Near(FootDynamics.RunSpeed, open.Foot.Speed, 1);
            Check.Less(FootDynamics.RunSpeed, VehicleSpec.Dorado.MaxSpeed * 0.55);
        }

        public void TestTurningOnTheSpot()
        {
            var city = OnFoot(6, 4, 0);
            Run(city, 0.5, new VehicleInput(steer: -1));
            Check.Greater(city.Foot.Heading, 1, "turned left while standing still");
            Check.Near(At(6, 4).X, city.Foot.Position.X, 0.001);
        }

        // MARK: Vehicles

        /// <summary>Seconds of jogging from tile (12, 7) to the Dorado parked at (12, 25).</summary>
        const double WalkToTheDorado = 3.3;

        static readonly ParkedSpawn[] OneDorado = { new ParkedSpawn(VehicleID.Dorado, new TileCoord(12, 25), Math.PI / 2) };

        public void TestWalkUpToAParkedCarAndTakeIt()
        {
            var city = OnFoot(12, 7, -Math.PI / 2, OneDorado);
            Check.Null(city.EnterableVehicle, "too far away at first");
            Run(city, WalkToTheDorado, new VehicleInput(throttle: 1));
            Check.Equal((int?)0, city.EnterableVehicle);
            var events = Tap(city);
            Check.Equal(CityEvent.Entered(0, true), events.First());
            Check.Equal(PlayerMode.Driving(0), city.Mode);
            Check.Equal(VehicleID.Dorado, city.CurrentVehicle?.Model);
            Check.Equal(city.Vehicles[0].State.Position, city.PlayerPosition);
        }

        public void TestStealingInFrontOfAPatrolAddsHeat()
        {
            var city = OnFoot(12, 7, -Math.PI / 2, OneDorado);
            Run(city, WalkToTheDorado, new VehicleInput(throttle: 1));
            double heatBefore = city.Pursuit.Heat.Points;
            // A cruiser right behind the player, nose toward them.
            city.Pursuit.Patrols = new List<Patrol>
            {
                new Patrol(90, new VehicleState(city.Foot.Position + new Vec2(0, 110), -Math.PI / 2)),
            };
            Run(city, dt);
            Check.True(city.Pursuit.IsSeen);
            Tap(city);
            Check.GreaterOrEqual(city.Pursuit.Heat.Points, heatBefore + City.TheftHeat);
        }

        public void TestCantBailOutAtSpeedButCanOnceSlow()
        {
            var city = new City(district, new SpawnPoint(At(4, 4), 0), VehicleID.Vesper, seed: 3);
            Run(city, 1, new VehicleInput(throttle: 1));
            Check.Greater(city.Player.Speed, City.ExitMaxSpeed);
            Check.Equal(0, Tap(city).Count);
            Check.False(city.IsOnFoot);
            // Brake to a stop (holding it longer would start reversing), then roll to rest.
            Run(city, 0.4, new VehicleInput(brake: 1));
            Run(city, 1);
            Check.True(city.CanExit);
            Check.True(Tap(city).SequenceEqual(new[] { CityEvent.Exited(0) }));
            Check.True(city.IsOnFoot);
            Check.False(district.Tile(city.Foot.Position).IsSolid());
            Check.Less((city.Foot.Position - city.Vehicles[0].State.Position).Length, City.EnterDistance,
                       "you get out right beside it, so you can get back in");
        }

        public void TestAWreckThrowsThePlayerClear()
        {
            var city = new City(district, new SpawnPoint(At(6, 4), 0), VehicleID.Flicker, seed: 3);
            city.Vehicles[0].Damage = city.Vehicles[0].Spec.MaxIntegrity;
            var events = Run(city, dt);
            Check.True(events.Contains(CityEvent.Wrecked(0)));
            Check.True(city.IsOnFoot);
            Check.Equal(City.MaxHealth - City.WreckHealthLoss, city.Health);
            Check.Null(city.EnterableVehicle, "a wreck can't be driven");
        }

        public void TestKeepingAStolenCarMakesItYoursAndTuned()
        {
            var tuning = new UpgradeLevels { Speed = 2 };
            var city = new City(district, new SpawnPoint(At(12, 7), -Math.PI / 2), null, tuning, seed: 7,
                                parked: OneDorado, pickups: new PickupSpawn[0]);
            Run(city, WalkToTheDorado, new VehicleInput(throttle: 1));
            Tap(city);
            Check.Equal(VehicleSpec.Dorado.MaxSpeed, city.CurrentVehicle.Spec.MaxSpeed, "stock while stolen");
            Check.Equal((VehicleID?)VehicleID.Dorado, city.KeepCurrentVehicle());
            Check.True(city.CurrentVehicle.Owned);
            Check.Greater(city.CurrentVehicle.Spec.MaxSpeed, VehicleSpec.Dorado.MaxSpeed);
            Check.Null(city.KeepCurrentVehicle(), "already yours");
        }

        public void TestRunningSomeoneOverKnocksThemDownAndAddsHeat()
        {
            var city = new City(district, new SpawnPoint(At(5, 4), 0), VehicleID.Vesper, seed: 3,
                                parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            SetPeople(city, Person(1, At(9, 4)),
                      // A witness across the road.
                      Person(2, At(7, 5)));
            var events = Run(city, 2, new VehicleInput(throttle: 1));
            Check.True(events.Contains(CityEvent.PedestrianDown(1)));
            Check.True(events.Contains(CityEvent.Witnessed));
            Check.Less(city.Pursuit.Heat.Points, 1, "no heat until the call goes through");
            Check.True(CallGoesThrough(city));
            Check.GreaterOrEqual(city.Pursuit.Heat.Points, City.PedestrianHitHeat - 1);
        }

        /// <summary>Idles until a witness's call lands; true if one did.</summary>
        static bool CallGoesThrough(City city)
        {
            for (int n = 0; n < (int)((City.ReportDelay + 1) / dt); n++)
                if (city.Step(VehicleInput.Idle, new CityActions(), dt).Contains(CityEvent.Reported)) return true;
            return false;
        }

        // MARK: Witnesses and tickets

        public void TestNoWitnessNoHeat()
        {
            var city = OnFoot(12, 4, 0, inventory: Armed(WeaponID.Pistol, 10));
            city.Pursuit.Patrols = new List<Patrol>();
            SetPeople(city, Person(4, At(12, 4) + new Vec2(200, 0)));
            var events = city.Step(VehicleInput.Idle, new CityActions(fire: true), dt);
            Check.True(events.Contains(CityEvent.PedestrianDown(4)));
            Check.False(events.Contains(CityEvent.Witnessed));
            Check.False(CallGoesThrough(city));
            Check.Equal(0.0, city.Pursuit.Heat.Points);
        }

        public void TestDitchingTheRideHalvesTheReport()
        {
            var city = OnFoot(12, 7, -Math.PI / 2, OneDorado);
            city.Pursuit.Patrols = new List<Patrol>();
            SetPeople(city, Person(3, At(12, 7)));
            Run(city, WalkToTheDorado, new VehicleInput(throttle: 1));
            var events = Tap(city);
            Check.True(events.Contains(CityEvent.Witnessed), "someone saw the theft");
            Check.Equal((int?)0, city.Reports.First().Ride);
            // Out of the car before the call lands: the description no longer fits.
            Tap(city);
            Check.True(city.IsOnFoot);
            Check.True(CallGoesThrough(city));
            Check.Near(City.TheftHeat * City.WrongRideShare, city.Pursuit.Heat.Points, 0.01);
        }

        public void TestLowHeatGetsATicketNotABust()
        {
            var city = OnFoot(12, 4, 0);
            city.Crowd.People = new List<Pedestrian>();
            city.Pursuit.Heat.Points = 15;   // one star
            var cop = new Patrol(5, new VehicleState(At(12, 4) + new Vec2(-60, 0), 0)) { Mode = PatrolMode.Chase };
            city.Pursuit.Patrols = new List<Patrol> { cop };
            var events = new List<CityEvent>();
            for (int n = 0; n < (int)(5 / dt); n++)
            {
                if (events.Contains(CityEvent.Ticketed)) continue;
                events.AddRange(city.Step(VehicleInput.Idle, new CityActions(), dt));
            }
            Check.True(events.Contains(CityEvent.Ticketed));
            Check.False(events.Contains(CityEvent.Busted));
            Check.False(city.Pursuit.IsBusted);
            Check.Equal(0, city.Pursuit.Heat.Stars);
            Check.Equal(1, city.Stats.TicketsPaid);
        }

        public void TestRainMakesCarsSlide()
        {
            var wet = Weather.Rain.Adjusted(VehicleSpec.Dorado);
            Check.Greater(wet.LateralRetention, VehicleSpec.Dorado.LateralRetention);
            Check.Less(wet.BrakeForce, VehicleSpec.Dorado.BrakeForce);
            Check.Equal(VehicleSpec.Dorado.BrakeForce, Weather.Clear.Adjusted(VehicleSpec.Dorado).BrakeForce);
            int rainy = Enumerable.Range(0, 200).Count(n => WeatherExtensions.Roll((ulong)n) == Weather.Rain);
            Check.Greater(rainy, 30);
            Check.Less(rainy, 90);
            Check.Equal(TimeOfDay.Night, TimeOfDayExtensions.At(23));
            Check.Equal(TimeOfDay.Day, TimeOfDayExtensions.At(12));
        }

        public void TestSkillsAndAimAssistChangeTheGame()
        {
            var fast = new City(district, new SpawnPoint(At(6, 4), 0), null, seed: 7, parked: new ParkedSpawn[0],
                                pickups: new PickupSpawn[0], skills: new SkillLevels(stamina: 5));
            Run(fast, 1, new VehicleInput(throttle: 1));
            Check.Near(FootDynamics.RunSpeed * Skills.RunMultiplier(5), fast.Foot.Speed, 1);
            Check.Greater(fast.Stats.Run, 100);

            // A target 20° off the nose: standard aim hits it, aim assist off doesn't.
            double angle = 20.0 * Math.PI / 180;
            var target = At(12, 4) + new Vec2(Math.Cos(angle), Math.Sin(angle)) * 160;
            bool Shoot(AimAssist assist)
            {
                var c = new City(district, new SpawnPoint(At(12, 4), 0), null, inventory: Armed(WeaponID.Pistol, 5),
                                 seed: 7, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0],
                                 aimAssist: assist.ConeMultiplier());
                SetPeople(c, Person(9, target));
                return c.Step(VehicleInput.Idle, new CityActions(fire: true), dt).Contains(CityEvent.PedestrianDown(9));
            }
            Check.True(Shoot(AimAssist.Standard));
            Check.False(Shoot(AimAssist.Off));
        }

        // MARK: Guns

        static Inventory Armed(WeaponID weapon, int ammo)
        {
            var inv = new Inventory();
            inv.Add(weapon, ammo);
            return inv;
        }

        public void TestShootingThePersonInFront()
        {
            var city = OnFoot(12, 4, 0, inventory: Armed(WeaponID.Pistol, 10));
            SetPeople(city, Person(4, At(12, 4) + new Vec2(200, 0)));
            var events = city.Step(VehicleInput.Idle, new CityActions(fire: true), dt);
            Check.True(events.Contains(CityEvent.PedestrianDown(4)));
            Check.True(events.Any(e => e.Kind == CityEventKind.Shot && e.Trace.Hit));
            Check.Equal(9, city.Inventory.AmmoFor(WeaponID.Pistol));
            Check.Equal(1, city.Stats.HitsLanded);
        }

        public void TestShotsOnlyHitWhatYoureFacing()
        {
            var city = OnFoot(12, 4, 0, inventory: Armed(WeaponID.Pistol, 10));
            SetPeople(city, Person(4, At(12, 4) - new Vec2(200, 0)));
            var events = city.Step(VehicleInput.Idle, new CityActions(fire: true), dt);
            Check.False(events.Contains(CityEvent.PedestrianDown(4)));
            if (!HasShot(events, out var trace)) Check.Fail("a shot was fired");
            Check.False(trace.Hit);
            Check.LessOrEqual((trace.To - trace.From).Length, WeaponID.Pistol.Spec().Range + 1);
            Check.Greater(trace.To.X, trace.From.X, "flew the way the player faces");
        }

        public void TestWallsStopShots()
        {
            // Facing north from Harbor Avenue: the buildings at row 3 are one tile away.
            var city = OnFoot(14, 4, Math.PI / 2, inventory: Armed(WeaponID.Pistol, 10));
            SetPeople(city, Person(4, At(14, 1)));
            var events = city.Step(VehicleInput.Idle, new CityActions(fire: true), dt);
            Check.False(events.Contains(CityEvent.PedestrianDown(4)));
            if (HasShot(events, out var trace))
            {
                Check.False(district.Tile(trace.To).IsSolid());
                Check.Less(trace.To.Y, district.RectOf(new TileCoord(14, 19)).MinY);
            }
        }

        public void TestFireRateAndNoAmmo()
        {
            var city = OnFoot(12, 4, 0, inventory: Armed(WeaponID.Pistol, 2));
            city.Crowd.People = new List<Pedestrian>();
            var held = new CityActions(fire: true);
            int shots = 0;
            bool empty = false;
            for (int n = 0; n < 60; n++)
            {
                foreach (var e in city.Step(VehicleInput.Idle, held, dt))
                {
                    if (e.Kind == CityEventKind.Shot) shots++;
                    if (e == CityEvent.OutOfAmmo) empty = true;
                }
            }
            Check.Equal(2, shots, "two rounds, then dry");
            Check.True(empty);
            Check.False(city.Inventory.CanFire);
        }

        public void TestRunningDrySwitchesToAnotherLoadedGun()
        {
            var inv = Armed(WeaponID.Pistol, 1);
            inv.Add(WeaponID.Smg, 30);
            inv.Equipped = WeaponID.Pistol;
            var city = OnFoot(12, 4, 0, inventory: inv);
            city.Crowd.People = new List<Pedestrian>();
            city.Step(VehicleInput.Idle, new CityActions(fire: true), dt);
            Check.Equal((WeaponID?)WeaponID.Smg, city.Inventory.Equipped);
        }

        public void TestShootingACruiserDisablesItAndBringsHeat()
        {
            var city = OnFoot(12, 4, 0, inventory: Armed(WeaponID.Shotgun, 8));
            city.Crowd.People = new List<Pedestrian>();
            city.Pursuit.Patrols = new List<Patrol> { new Patrol(70, new VehicleState(At(12, 4) + new Vec2(190, 0), Math.PI)) };
            var events = Run(city, 1.5, actions: new CityActions(fire: true));
            // The officers jump out shooting; the nearest of cruiser or officer takes the hits.
            Check.True(events.Contains(CityEvent.CopsOpenFire));
            Check.True(events.Contains(CityEvent.OfficersOut(70)));
            Check.True(CopsAnswered(events, 70), "something goes down");
            Check.GreaterOrEqual(city.Pursuit.Heat.Stars, 2);
        }

        internal static bool CopsAnswered(List<CityEvent> events, int patrol) =>
            events.Contains(CityEvent.PatrolDisabled(patrol)) || events.Any(e => e.Kind == CityEventKind.OfficerDown);

        public void TestPickingUpAWeapon()
        {
            var pickup = new PickupSpawn(WeaponID.Smg, 60, new TileCoord(12, 20));
            var city = OnFoot(12, 4, 0, pickups: new[] { pickup });
            var events = Run(city, dt);
            Check.True(events.Where(e => e.Kind == CityEventKind.PickedUp).SequenceEqual(new[] { CityEvent.PickedUp(WeaponID.Smg, 60) }));
            Check.Equal((WeaponID?)WeaponID.Smg, city.Inventory.Equipped);
            Check.False(city.Pickups[0].IsAvailable);
            Check.True(Run(city, 1).All(e => e.Kind != CityEventKind.PickedUp));
            Run(city, City.PickupRespawn + 0.5);
            Check.Equal(120, city.Inventory.AmmoFor(WeaponID.Smg), "it came back and was picked up again");
        }

        public void TestInventoryCapsAndCycles()
        {
            var inv = new Inventory();
            inv.Add(WeaponID.Shotgun, 999);
            Check.Equal(WeaponID.Shotgun.Spec().MaxAmmo, inv.AmmoFor(WeaponID.Shotgun));
            inv.Add(WeaponID.Pistol, 5);
            Check.Equal((WeaponID?)WeaponID.Shotgun, inv.Equipped, "picking up doesn't steal the equipped slot");
            inv.Cycle();
            Check.Equal((WeaponID?)WeaponID.Pistol, inv.Equipped);
            inv.Cycle();
            Check.Equal((WeaponID?)WeaponID.Shotgun, inv.Equipped);
        }

        // MARK: Health and crowd

        public void TestRunningOutOfHealthKnocksThePlayerOut()
        {
            var city = OnFoot(12, 4, 0);
            city.Health = 0;
            Check.True(Run(city, dt).Contains(CityEvent.KnockedOut));
        }

        public void TestTheCrowdWalksTheFootpathsAndComesBack()
        {
            var city = OnFoot(19, 2, 0);
            Check.Equal(City.CrowdSize, city.Crowd.People.Count);
            city.Crowd.KnockDown(0);
            Run(city, 20);
            foreach (var person in city.Crowd.People)
                Check.False(district.Tile(person.Position).IsSolid(), $"person {person.Id} in a wall");
            Check.False(city.Crowd.People[0].IsDown, "got back up somewhere else");
        }

        public void TestGunfireScattersTheCrowd()
        {
            var city = OnFoot(12, 4, Math.PI / 2, inventory: Armed(WeaponID.Pistol, 5));
            SetPeople(city, Person(2, At(10, 5)));
            city.Step(VehicleInput.Idle, new CityActions(fire: true), dt);
            Check.Equal(PedestrianMode.Flee, city.Crowd.People[0].Mode);
        }

        // Not ported: testStreetFlyersStartsOnFootAndIsRunnable (needs MissionDef).

        // MARK: Port-only checks

        public void TestCloneIsADeepCopy()
        {
            var city = OnFoot(12, 7, -Math.PI / 2, OneDorado);
            var walker = city.Clone();
            Run(walker, WalkToTheDorado, new VehicleInput(throttle: 1));
            Tap(walker);
            Check.True(city.IsOnFoot, "the original didn't move");
            Check.Equal(At(12, 7), city.Foot.Position);
            Check.False(walker.IsOnFoot);
            // Same seeds and inputs give the same result.
            var again = OnFoot(12, 7, -Math.PI / 2, OneDorado);
            Run(again, WalkToTheDorado, new VehicleInput(throttle: 1));
            Tap(again);
            Check.Equal(walker.Player, again.Player);
            Check.True(walker.Crowd.People.SequenceEqual(again.Crowd.People));
        }
    }
}
