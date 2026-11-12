using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Swift DayClockTests (the clock parts).</summary>
    public class DayClockTests
    {
        public void TestAFullDayTakesThirteenMinutes()
        {
            var clock = new DayClock(0);
            double seconds = 0.0;
            var changes = new List<TimeOfDay>();
            do
            {
                if (clock.Advance(0.5)) changes.Add(clock.Light);
                seconds += 0.5;
            } while ((clock.Minutes > 1 && seconds < 2_000) || seconds < 10);
            Check.Near(780, seconds, 3);
            Check.True(changes.SequenceEqual(new[] { TimeOfDay.Dawn, TimeOfDay.Day, TimeOfDay.Dusk, TimeOfDay.Night }));
        }

        public void TestStartingPointsMatchTheirLight()
        {
            foreach (var light in TimeOfDayExtensions.AllCases) Check.Equal(light, DayClock.ForLight(light).Light);
        }

        public void TestLabel()
        {
            Check.Equal("07:45", new DayClock(7.75).Label);
            Check.Equal("01:00", new DayClock(25).Label);
        }
    }

    /// <summary>The catalogue part of Swift CarLineupTests (buying needs PlayerProgress).</summary>
    public class CarLineupTests
    {
        public void TestEveryLineupCarHasASpecAndIsDrivable()
        {
            foreach (var e in CarLineup.All)
            {
                Check.Equal(e.Model, e.Model.Spec().Id);
                Check.True(VehicleIDExtensions.Drivable.Contains(e.Model), e.Model.ToString());
                Check.False(string.IsNullOrEmpty(e.Blurb));
            }
            Check.Equal(CarLineup.All.Count, CarLineup.All.Select(e => e.Model).Distinct().Count());
        }

        public void TestEveryVehicleHasItsOwnSpec()
        {
            foreach (var id in VehicleIDExtensions.AllCases) Check.Equal(id, id.Spec().Id);
            Check.Equal(3000, VehicleID.Vesper.MarketValue());
            Check.Equal(5_500, VehicleID.Kestrel.MarketValue());
            Check.Equal(0, VehicleID.HarborPatrol.MarketValue());
        }
    }

    /// <summary>Port-only checks of the small value types and helpers.</summary>
    public class PortingTests
    {
        public void TestSplitMix64MatchesTheReferenceSequence()
        {
            // SplitMix64 reference values for seed 0 (Vigna's splitmix64.c).
            var rng = new SplitMix64(0);
            Check.Equal(0xE220A8397B1DCDAFUL, rng.Next());
            Check.Equal(0x6E789E6AA1B965F4UL, rng.Next());
            Check.Equal(0x06C45D188009454FUL, rng.Next());
        }

        public void TestSwiftRoundingAndRemainderHelpers()
        {
            Check.Equal(3.0, Math.Round(2.5, MidpointRounding.AwayFromZero));
            Check.Near(-Math.PI / 2, Math.IEEERemainder(3 * Math.PI / 2, 2 * Math.PI), 1e-12);
            Check.Near(-2.0, VehicleDynamics.Normalized(-2.0), 1e-12);
            Check.Near(Math.PI - 0.5, VehicleDynamics.Normalized(3 * Math.PI - 0.5), 1e-9);
        }

        public void TestInventoryStarterCapAndClone()
        {
            var inv = new Inventory();
            inv.AddStarter(WeaponID.Smg);
            Check.Equal(Inventory.StarterAmmoCap, inv.AmmoFor(WeaponID.Smg));
            var copy = inv.Clone();
            copy.Acquire(WeaponID.Smg, 100);
            Check.True(inv.IsCapped(WeaponID.Smg), "the original keeps its cap");
            Check.False(copy.IsCapped(WeaponID.Smg));
            Check.Equal(135, copy.AmmoFor(WeaponID.Smg));
            var build = new GunBuild { Magazine = GunPart.ExtendedMag };
            Check.Equal(450, build.Apply(WeaponID.Smg.Spec()).MaxAmmo);
            Check.Equal((int?)135, copy.Lose(WeaponID.Smg));
            Check.Null(copy.Equipped);
        }

        public void TestCityEventEquality()
        {
            Check.Equal(CityEvent.Entered(2, true), CityEvent.Entered(2, true));
            Check.NotEqual(CityEvent.Entered(2, true), CityEvent.Entered(2, false));
            Check.NotEqual(CityEvent.PedestrianDown(1), CityEvent.PatrolDisabled(1));
            Check.Equal(CityEvent.HitPlayer("a", 4, null), CityEvent.HitPlayer("a", 4, null));
            Check.NotEqual(CityEvent.HitPlayer("a", 4, null), CityEvent.HitPlayer("a", 4, WeaponID.Pistol));
            Check.Equal(Standoff.Warning(5), Standoff.Warning(5));
            Check.Equal((int?)3, Standoff.Warning(2.2).SecondsLeft);
        }

        public void TestUpgradesAndWearChangeTheSpec()
        {
            var tuned = UpgradeShop.Spec(VehicleSpec.Vesper, new UpgradeLevels(speed: 2, handling: 1, durability: 4));
            Check.Near(520 * 1.16, tuned.MaxSpeed, 1e-9);
            Check.Equal(VehicleSpec.Vesper.MaxIntegrity + 4, tuned.MaxIntegrity);
            var wear = new CarWear();
            wear.Add(12_800 * 10, 3);
            var worn = wear.Apply(VehicleSpec.Vesper);
            Check.Less(worn.MaxSpeed, VehicleSpec.Vesper.MaxSpeed);
            Check.Greater(wear.Dirt, 0);
        }

        public void TestDocksBuildingsHaveDoorsOnTheirFaces()
        {
            var docks = District.PortAuroraDocks;
            var all = Buildings.AllIn(docks);
            Check.Equal(11, all.Count);
            foreach (var b in all)
            {
                Check.False(docks.Tile(b.Doorstep.Center).IsSolid(), $"{b.Name} doorstep is walkable");
                var p = b.DoorPoint;
                Check.True(p.X >= b.Footprint.MinX - 0.001 && p.X <= b.Footprint.MaxX + 0.001
                           && p.Y >= b.Footprint.MinY - 0.001 && p.Y <= b.Footprint.MaxY + 0.001, $"{b.Name} door on its wall");
            }
        }
    }
}
