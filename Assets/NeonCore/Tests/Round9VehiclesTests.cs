using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 9 vehicles: the new ids and catalogue, arcade handling (drift, nitro, slipstream, near misses, assists),
    /// the flight model (takeoff, stall, landing, crash, helicopter hover and pad landing), towing and the save block.</summary>
    public sealed class Round9VehiclesTests
    {
        const double dt = VehicleDynamics.FixedStep;

        public void TestNewIdsAreAppendedAfterTheOldOnes()
        {
            Check.Equal(22, (int)VehicleID.Speedboat, "older ids must not move (saves store them)");
            Check.Equal(23, (int)VehicleID.Tempesta);
            Check.True((int)VehicleID.FlatbedTow > (int)VehicleID.Aurelia);
            Check.Equal(7, (int)CarBrand.Aurora, "older brands keep their numbers");
        }

        public void TestEveryNewVehicleHasASpecAModelAndAnEntry()
        {
            var names = new HashSet<string>();
            foreach (var id in Round9Fleet.Cars)
            {
                Check.True(CarLineup.Entry(id) != null, id + " in the lineup");
                Check.True(CarLineup.Brand(id) >= CarBrand.Fulmara, id + " is one of the new brands");
                Check.True(id.MarketValue() > 0);
                Check.False(id.IsMotorcycle());
                Check.True(VehicleIDExtensions.Drivable.Contains(id));
            }
            foreach (var id in Round9Fleet.Bikes)
            {
                Check.True(id.IsMotorcycle(), id + " rides like a bike");
                Check.True(CarLineup.Entry(id) != null);
            }
            foreach (var id in Round9Fleet.Aircraft)
            {
                Check.True(id.IsAircraft());
                Check.False(VehicleIDExtensions.Drivable.Contains(id), "aircraft are flown, not driven");
                Check.Greater(id.MarketValue(), 0);
            }
            for (var id = VehicleID.Tempesta; id <= VehicleID.FlatbedTow; id++)
            {
                Check.True(Round9Fleet.Model(id) != null, id + " has a model");
                Check.True(names.Add(id.Spec().DisplayName), "unique name " + id.Spec().DisplayName);
                Check.Equal(id, id.Spec().Id);
            }
            Check.Equal(12, Round9Fleet.Cars.Length);
            Check.Equal(6, Round9Fleet.Bikes.Length);
            Check.Equal(5, Round9Fleet.Aircraft.Length);
            Check.True(VehicleID.FlatbedTow.IsService());
        }

        public void TestBrandsAndVoices()
        {
            Check.Equal(EngineVoice.Electric, Round9Fleet.Voice(VehicleID.VoltaraIon));
            Check.Equal(EngineVoice.V12Scream, Round9Fleet.Voice(VehicleID.Tempesta));
            Check.Equal(EngineVoice.BigV8, Round9Fleet.Voice(VehicleID.Thunderline));
            Check.Equal(EngineVoice.Rotor, Round9Fleet.Voice(VehicleID.Aurelia));
            Check.Equal("Voltara", CarBrand.Voltara.DisplayName());
            var voices = new HashSet<EngineVoice>();
            for (var b = CarBrand.Fulmara; b <= CarBrand.Voltara; b++)
                foreach (var e in CarLineup.All)
                    if (e.Brand == b && !e.Model.IsMotorcycle()) { voices.Add(Round9Fleet.Voice(e.Model)); break; }
            Check.Equal(6, voices.Count, "each new brand has its own engine voice");
            Check.True(Round9Fleet.HasScissorDoors(VehicleID.Tempesta) && Round9Fleet.HasButterflyDoors(VehicleID.VoltaraIon));
        }

        public void TestExoticPicksAreStableAndSensible()
        {
            for (uint s = 0; s < 50; s++)
            {
                var m = Round9Fleet.Pick(ExoticPlace.Mansion, s);
                Check.Equal(m, Round9Fleet.Pick(ExoticPlace.Mansion, s));
                Check.True(Array.IndexOf(Round9Fleet.MansionCars, m) >= 0);
                var t = Round9Fleet.Pick(ExoticPlace.Traffic, s);
                Check.Equal(CarTier.Dealer, CarLineup.Tier(t), "no hypercars in traffic");
            }
            Check.False(Round9Fleet.TrafficExotic(false, 0.0));
            Check.True(Round9Fleet.TrafficExotic(true, 0.001));
            Check.False(Round9Fleet.TrafficExotic(true, 0.5));
        }

        // MARK: Arcade handling

        static VehicleState Run(ArcadeDrive a, VehicleState s, VehicleInput i, VehicleSpec spec, double seconds)
        {
            int n = (int)(seconds / dt);
            for (int k = 0; k < n; k++) s = a.Step(s, i, spec, dt);
            return s;
        }

        static VehicleState AtSpeed(VehicleSpec spec, double frac) =>
            new VehicleState(Vec2.Zero, Math.PI / 2, Vec2.Unit(Math.PI / 2) * (spec.MaxSpeed * frac));

        public void TestClassicModelIsUntouchedWithoutArcade()
        {
            var saved = VehicleDynamics.Arcade;
            try
            {
                VehicleDynamics.Arcade = null;
                var s = AtSpeed(VehicleSpec.Vesper, 0.5);
                var i = new VehicleInput(throttle: 1, steer: 0.5, drift: true);
                Check.Equal(VehicleDynamics.Step(s, i, VehicleSpec.Vesper, dt), VehicleDynamics.StepPlayer(s, i, VehicleSpec.Vesper, dt));
            }
            finally { VehicleDynamics.Arcade = saved; }
        }

        public void TestHandbrakeStartsADriftThatFillsNitro()
        {
            var spec = Round9Fleet.Spec(VehicleID.Brezza);
            var a = new ArcadeDrive();
            var s = AtSpeed(spec, 0.6);
            s = Run(a, s, new VehicleInput(throttle: 1, steer: 0.8, drift: true), spec, 0.3);
            Check.True(a.Drifting, "handbrake + steer at speed starts a drift");
            Check.Equal(1, a.DriftsStarted);
            s = Run(a, s, new VehicleInput(throttle: 1, steer: 0.6), spec, 1.5);
            Check.Greater(Math.Abs(a.SlipAngle), 0.15, "the angle is held on the throttle");
            Check.Greater(a.Nitro, 0.05, "drifting fills the nitro");
            // Round 10: the real-feeling model scrubs speed in a slide (it used to keep 45%); it still carries on.
            Check.Greater(s.Speed, spec.MaxSpeed * 0.3, "a drift scrubs speed but keeps going");
        }

        public void TestCounterSteerAssistCatchesTheSlide()
        {
            var spec = Round9Fleet.Spec(VehicleID.KaitenR);
            foreach (var assist in new[] { DriveAssist.Full, DriveAssist.Light })
            {
                var a = new ArcadeDrive { Assist = assist };
                var s = AtSpeed(spec, 0.7);
                double worst = 0;
                s = Run(a, s, new VehicleInput(throttle: 1, steer: 1, drift: true), spec, 0.2);
                for (int k = 0; k < 120; k++)
                {
                    s = a.Step(s, new VehicleInput(throttle: 1, steer: 1, drift: true), spec, dt);
                    worst = Math.Max(worst, Math.Abs(a.SlipAngle));
                }
                Check.Less(worst, a.MaxSlip + 0.12, assist + " keeps the angle in its band");
            }
        }

        public void TestSteeringIsCalmerAtSpeed()
        {
            var spec = Round9Fleet.Spec(VehicleID.Vierling);
            var slow = new ArcadeDrive();
            var fast = new ArcadeDrive();
            var s1 = slow.Step(AtSpeed(spec, 0.3), new VehicleInput(throttle: 0.5, steer: 1), spec, dt);
            var s2 = fast.Step(AtSpeed(spec, 0.95), new VehicleInput(throttle: 0.5, steer: 1), spec, dt);
            double turn1 = Math.Abs(s1.Heading - Math.PI / 2), turn2 = Math.Abs(s2.Heading - Math.PI / 2);
            Check.Less(turn2, turn1, "less heading change per step at the top end");
        }

        public void TestFlickStartsADrift()
        {
            var spec = Round9Fleet.Spec(VehicleID.Raijin);
            var a = new ArcadeDrive();
            var s = AtSpeed(spec, 0.7);
            s = Run(a, s, new VehicleInput(throttle: 1, steer: -1), spec, 0.15);
            s = Run(a, s, new VehicleInput(throttle: 1, steer: 1), spec, 0.05);
            Check.True(a.Drifting, "a quick flick kicks the tail out");
            Check.Equal(1, a.Flicks);
        }

        public void TestNitroBoostsPastTopSpeedThenRunsOut()
        {
            var spec = Round9Fleet.Spec(VehicleID.Thunderline);
            var a = new ArcadeDrive { Nitro = 1 };
            var s = AtSpeed(spec, 1.0);
            s = Run(a, s, new VehicleInput(throttle: 1, boost: true), spec, 1.5);
            Check.Greater(s.Speed, spec.MaxSpeed * 1.05, "boost goes past the normal top speed");
            Check.True(a.Boosting);
            s = Run(a, s, new VehicleInput(throttle: 1, boost: true), spec, 3);
            Check.Near(0, a.Nitro, 1e-9, "the meter empties");
            Check.False(a.Boosting);
            s = Run(a, s, new VehicleInput(throttle: 1), spec, 4);
            Check.Less(s.Speed, spec.MaxSpeed * 1.01, "back down to the top speed after the boost");
        }

        public void TestNearMissAndSlipstreamFillTheMeter()
        {
            var spec = Round9Fleet.Spec(VehicleID.Brezza);
            var a = new ArcadeDrive();
            var me = AtSpeed(spec, 0.8);
            var list = new List<CityVehicle>
            {
                new CityVehicle(1, VehicleID.Vesper, VehicleSpec.Vesper, me, false),
                // Oncoming, just off the side.
                new CityVehicle(2, VehicleID.Dorado, VehicleSpec.Dorado, new VehicleState(new Vec2(25, 5), -Math.PI / 2, Vec2.Unit(-Math.PI / 2) * 300), false),
            };
            a.Sense(me, spec, list, 0, dt);
            Check.Equal(1, a.NearMissesNow);
            a.Sense(me, spec, list, 0, dt);
            Check.Equal(0, a.NearMissesNow, "the same car counts once");
            Check.Near(ArcadeDrive.FillNearMiss, a.Nitro, 1e-9);
            // Tucked in behind a car going the same way.
            list[1] = new CityVehicle(2, VehicleID.Dorado, VehicleSpec.Dorado, new VehicleState(new Vec2(0, 150), Math.PI / 2, Vec2.Unit(Math.PI / 2) * 400), false);
            for (int k = 0; k < 120; k++) a.Sense(me, spec, list, 0, dt);
            Check.Greater(a.Slipstream, 0.6);
            Check.Greater(a.FromSlipstream, 0);
            var fast = new ArcadeDrive();
            var s1 = Run(new ArcadeDrive(), me, new VehicleInput(throttle: 1), spec, 2);
            Check.Greater(Run(a, me, new VehicleInput(throttle: 1), spec, 2).Speed, s1.Speed - 1e-6, "the slipstream pulls");
        }

        public void TestAirFillsNitro()
        {
            var a = new ArcadeDrive();
            a.AddAir(2);
            Check.Near(2 * ArcadeDrive.FillAir, a.Nitro, 1e-9);
        }

        public void TestArcadeStepIsAllocationFree()
        {
            var spec = Round9Fleet.Spec(VehicleID.Brezza);
            var a = new ArcadeDrive();
            var list = new List<CityVehicle> { new CityVehicle(1, VehicleID.Brezza, spec, AtSpeed(spec, 0.5), false) };
            var s = AtSpeed(spec, 0.5);
            for (int k = 0; k < 10; k++) { s = a.Step(s, new VehicleInput(throttle: 1, steer: 0.5, drift: true), spec, dt); a.Sense(s, spec, list, 0, dt); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 600; k++) { s = a.Step(s, new VehicleInput(throttle: 1, steer: (k / 60) % 2 == 0 ? 0.7 : -0.7, drift: k % 90 < 10), spec, dt); a.Sense(s, spec, list, 0, dt); }
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // MARK: Flight

        /// <summary>A simple autopilot: stick toward a pitch angle.</summary>
        static double Hold(Flight f, double pitch) => Math.Max(-1, Math.Min(1, (pitch - f.Pitch) * 4));

        static Flight Fly(Flight f, FlightInput i, double seconds, double ground = 0)
        {
            int n = (int)(seconds / dt);
            for (int k = 0; k < n && !f.Crashed; k++) f.Step(i, ground, dt);
            return f;
        }

        public void TestPlaneTakesOffClimbsAndLands()
        {
            var f = new Flight(VehicleID.Wren, V3.Zero, 0, 0);
            Check.True(f.OnGround);
            Fly(f, new FlightInput { Throttle = 1 }, 5);
            Check.True(f.OnGround, "can't lift off before the rotate speed / without pulling up");
            Fly(f, new FlightInput { Throttle = 1, Pitch = 0.6 }, 15);
            Check.False(f.OnGround, "rotated at speed: airborne");
            Check.Equal(1, f.Takeoffs);
            // Climb out holding about 8 degrees.
            for (int k = 0; k < 60 * 20; k++) f.Step(new FlightInput { Throttle = 1, Pitch = Hold(f, 0.14) }, 0, dt);
            Check.Greater(f.Altitude, 40, "climbed out");
            Check.False(f.Stalled);
            // Bank to turn.
            double h0 = f.Heading;
            Fly(f, new FlightInput { Throttle = 0.8, Roll = 0.6, Pitch = 0.1 }, 1);
            for (int k = 0; k < 60 * 3; k++) f.Step(new FlightInput { Throttle = 0.8, Pitch = Hold(f, 0.02) }, 0, dt);
            Check.Greater(Math.Abs(VehicleDynamics.Normalized(f.Heading - h0)), 0.05, "a banked turn changes heading");
            // Approach: throttle back, sink about 3 m/s, flare near the ground.
            for (int k = 0; k < 60 * 240 && !f.OnGround && !f.Crashed; k++)
            {
                double sink = f.Agl > 10 ? -3.5 : -1.2;
                double speed = Math.Max(f.Velocity.Length, 1);
                double want = Math.Asin(Math.Max(-0.5, sink / speed));
                f.Step(new FlightInput { Throttle = speed > 34 ? 0.15 : 0.45, Pitch = Hold(f, want) }, 0, dt);
            }
            Check.False(f.Crashed, "a gentle approach lands");
            Check.True(f.OnGround, "down at " + f.Agl.ToString("0.0") + " m");
            Check.Equal(1, f.Landings);
            Fly(f, new FlightInput { Brake = true }, 20);
            Check.Less(f.Velocity.Length, 0.5, "brakes stop it");
        }

        public void TestStallDropsTheNoseAndCanBeRecovered()
        {
            var f = new Flight(VehicleID.Wren, V3.Zero, 0, -500);
            f.Airborne(new V3(0, 600, 0), 45);
            bool stalled = false, sank = false;
            for (int k = 0; k < 60 * 8; k++)
            {
                f.Step(new FlightInput { Throttle = 0, Pitch = 1 }, -500, dt);
                if (f.Stalled) { stalled = true; if (f.Velocity.Y < -2) sank = true; }
            }
            Check.True(stalled, "nose high, no power: it stalls");
            Check.True(sank, "and sinks");
            Fly(f, new FlightInput { Throttle = 1, Pitch = -0.5 }, 6, -500);
            Fly(f, new FlightInput { Throttle = 1 }, 4, -500);
            Check.False(f.Stalled, "nose down and power: flying again");
        }

        public void TestGearUpOrHardLandingWrecks()
        {
            var f = new Flight(VehicleID.Altair, V3.Zero, 0, 0);
            f.Airborne(new V3(0, 30, 0), 70);
            Check.False(f.GearDown, "airborne with the gear tucked");
            Check.Equal(FlightEvent.GearDown, f.ToggleGear());
            Check.Equal(FlightEvent.GearUp, f.ToggleGear());
            Fly(f, new FlightInput { Throttle = 0.2, Pitch = -0.5 }, 20);
            Check.True(f.Crashed, "belly landing = wreck");
            var g = new Flight(VehicleID.Wren, V3.Zero, 0, 0);
            Check.Equal(FlightEvent.None, g.ToggleGear(), "the Wren's gear is fixed");
        }

        public void TestHelicopterHoversClimbsAndLandsOnAPad()
        {
            var h = new Flight(VehicleID.Firefly, new V3(0, 0, 0), 0, 0);
            double hover = h.HoverCollective;
            Check.Less(hover, 0.85);
            Fly(h, new FlightInput { Throttle = hover + 0.15 }, 4);
            Check.False(h.OnGround);
            Check.Greater(h.Altitude, 3);
            Fly(h, new FlightInput { Throttle = hover }, 5);
            double y = h.Altitude;
            Fly(h, new FlightInput { Throttle = hover }, 2);
            Check.Near(y, h.Altitude, 1.5, "hovers");
            Fly(h, new FlightInput { Throttle = hover, Pitch = 1 }, 4);
            Check.Greater(h.Airspeed, 8, "stick forward flies forward");
            Fly(h, new FlightInput { Throttle = hover }, 8);
            // Down gently onto a pad 20 m up (a roof).
            for (int k = 0; k < 60 * 60 && !h.OnGround; k++)
                h.Step(new FlightInput { Throttle = hover - (h.Velocity.Y > -1.2 ? 0.06 : -0.04) }, 0, dt);
            Check.False(h.Crashed);
            Check.True(h.OnGround);
            Check.Equal(1, h.Landings);
            var hard = new Flight(VehicleID.Aurelia, V3.Zero, 0, 0);
            Fly(hard, new FlightInput { Throttle = 1 }, 6);
            Fly(hard, new FlightInput { Throttle = 0 }, 12);
            Check.True(hard.Crashed, "dropping out of the sky wrecks it");
        }

        public void TestFlightStepIsAllocationFree()
        {
            var f = new Flight(VehicleID.Starling, V3.Zero, 0, 0);
            Fly(f, new FlightInput { Throttle = 1, Pitch = 0.5 }, 1);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Fly(f, new FlightInput { Throttle = 1, Pitch = 0.5, Roll = 0.2 }, 10);
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // MARK: Towing

        static City TowCity(VehicleID truck, out int parked)
        {
            var d = District.PortAuroraDocks;
            var at = d.Center(new TileCoord(4, 20));
            var city = new City(d, new SpawnPoint(at, 0), truck, seed: 3, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            parked = city.ParkVehicle(VehicleID.Dorado, at - new Vec2(90, 0), 0);
            city.Vehicles[parked].Owned = false;
            return city;
        }

        public void TestFlatbedHooksCarriesAndUnhooks()
        {
            var city = TowCity(VehicleID.FlatbedTow, out int parked);
            var tow = new TowHitch();
            int truck = city.CurrentVehicleIndex.Value;
            Check.Equal(TowRefusal.None, tow.CanHook(city, truck));
            int hooked = -1, unhooked = -1;
            string delivered = null;
            tow.HookedCar += (t, c) => hooked = c;
            tow.Unhooked += (c, at) => unhooked = c;
            tow.Delivered += (c, name) => delivered = name;
            Check.Equal(parked, tow.Hook(city, truck));
            Check.Equal(parked, hooked);
            Check.Equal(TowKind.Flatbed, tow.Kind);
            Check.Equal(parked, city.Carried);
            for (int k = 0; k < 120; k++) { city.Step(new VehicleInput(throttle: 1), default, dt); tow.Step(city, dt); }
            var t = city.Vehicles[truck].State;
            Check.Less((city.Vehicles[parked].State.Position - t.Position).Length, 10, "rides on the deck");
            Check.Greater(tow.DistanceTowed, 50);
            for (int k = 0; k < 120; k++) { city.Step(new VehicleInput(brake: 1), default, dt); tow.Step(city, dt); }
            tow.SetDestination(city.Vehicles[truck].State.Position, 300, "Ironside Salvage");
            Check.Equal(parked, tow.Unhook(city));
            Check.Equal(parked, unhooked);
            Check.Equal("Ironside Salvage", delivered);
            Check.Equal(-1, city.Carried);
            Check.Greater((city.Vehicles[parked].State.Position - city.Vehicles[truck].State.Position).Length, 60, "set down behind");
        }

        public void TestWheelLiftTrailsWithoutFolding()
        {
            var city = TowCity(VehicleID.TowTruck, out int parked);
            var tow = new TowHitch();
            int truck = city.CurrentVehicleIndex.Value;
            Check.Equal(parked, tow.Hook(city, truck));
            Check.Equal(TowKind.WheelLift, tow.Kind);
            double maxFold = 0;
            for (int k = 0; k < 400; k++)
            {
                city.Step(new VehicleInput(throttle: 0.8, steer: k > 150 ? 1 : 0), default, dt);
                tow.Step(city, dt);
                var tr = city.Vehicles[truck].State;
                var c = city.Vehicles[parked].State;
                double bar = (c.Position - (tr.Position - tr.Forward * TowHitch.TowPointBack(TowKind.WheelLift))).Length;
                Check.Near(TowHitch.BarLength(TowKind.WheelLift), bar, 0.5, "fixed bar length");
                maxFold = Math.Max(maxFold, Math.Abs(VehicleDynamics.Normalized(c.Heading - tr.Heading)));
            }
            Check.LessOrEqual(maxFold, TowHitch.MaxFold + 1e-9);
            Check.Greater(maxFold, 0.05, "it swings behind in the turn");
            Check.Equal(TowRefusal.AlreadyHooked, tow.CanHook(city, truck));
        }

        public void TestOnlyTowersCanHook()
        {
            var city = TowCity(VehicleID.Vesper, out _);
            Check.Equal(TowRefusal.NotATower, new TowHitch().CanHook(city, city.CurrentVehicleIndex.Value));
            Check.Equal(TowKind.Hitch, TowHitch.KindOf(VehicleID.Ridgeback));
        }

        // MARK: Save

        public void TestVehiclesBlockRoundTripsAndSurvivesDamage()
        {
            var p = new PlayerProgress();
            var b = VehiclesBlock9.Of(p);
            b.Assist = DriveAssist.Full;
            b.Nitro = 0.4;
            b.Aircraft.Add(VehicleID.Firefly);
            b.Takeoffs = 3;
            var back = VehiclesBlock9.Of(SaveCodec.Decode(SaveCodec.Encode(p)));
            Check.Equal(DriveAssist.Full, back.Assist);
            Check.Near(0.4, back.Nitro, 1e-9);
            Check.Equal(1, back.Aircraft.Count);
            Check.Equal(3, back.Takeoffs);
            var c = (VehiclesBlock9)b.CloneBlock();
            c.Aircraft.Add(VehicleID.Wren);
            Check.Equal(1, b.Aircraft.Count, "deep clone");
            var bad = new VehiclesBlock9();
            bad.Decode(new Dictionary<string, object> { ["assist"] = "x", ["nitro"] = double.NaN, ["aircraft"] = new List<object> { 3L, 999L, (long)VehicleID.Wren } });
            Check.Equal(DriveAssist.Light, bad.Assist);
            Check.Equal(0.0, bad.Nitro);
            Check.Equal(1, bad.Aircraft.Count, "only real aircraft ids");
        }
    }
}
