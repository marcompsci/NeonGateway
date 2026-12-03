using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 11 driving polish: the touch stick on the round 10 chassis (a fast 90° thumb swing used to spin an
    /// assist-Off car), the counter-steer aid, Light for everyone, Off still raw, and tilt steering's sign / dead zone /
    /// calibration in both landscapes.</summary>
    public sealed class Driving11Tests
    {
        const double dt = VehicleDynamics.FixedStep;
        const double P = 12.8;

        public sealed class TurnResult { public bool Spun; public double MaxBeta, HeadErr, Speed; }

        /// <summary>
        /// A human thumb on the "point where you want to go" stick, through the game's touch path (DriveInput10:
        /// StickDriver → TouchSteer → the feather aid → ArcadeDrive): straight on at `speedMs`, then the stick swung 90° to
        /// the right over `swing` s, pushed to the rim, and held there 3 s (the stick is in world space, so the error
        /// closes as the car comes round, like a thumb holding the new direction).
        /// </summary>
        public static TurnResult ThumbTurn(DriveAssist assist, VehicleID id, double speedMs, bool shaped, bool counterAid, bool featherAid = true, double swing = 0.12)
        {
            var spec = id.Spec();
            var d = new ArcadeDrive { Assist = assist };
            var stick = new StickDriver();
            var shaper = new TouchSteer();
            var feather = new ThrottleFeather();
            double h0 = Math.PI / 2;
            var s = new VehicleState(Vec2.Zero, h0, Vec2.Unit(h0) * (speedMs * P));
            var r = new TurnResult();
            double t = 0;
            int n = (int)((0.6 + swing + 3) / dt);
            for (int k = 0; k < n; k++, t += dt)
            {
                double a = t < 0.6 ? 0 : Math.Min(1, (t - 0.6) / swing);
                var vin = stick.Input(Vec2.Unit(h0 - a * Math.PI / 2), false, false, s, spec);
                if (shaped) vin = shaper.Shape(vin, false, s, spec, d, assist, counterAid, dt, featherAid);
                vin.Throttle = feather.Shape(vin.Throttle, d.Drifting || Math.Abs(d.Core.Beta) > 0.12, featherAid, dt);
                s = d.Step(s, vin, spec, dt);
                r.MaxBeta = Math.Max(r.MaxBeta, Math.Abs(d.Core.Beta));
                if (d.SpunOutNow) r.Spun = true;
            }
            r.HeadErr = VehicleDynamics.Normalized(s.Heading - (h0 - Math.PI / 2));
            r.Speed = s.ForwardSpeed / P;
            r.Spun |= r.MaxBeta > 1.2;
            return r;
        }

        static bool IsBike(VehicleID id) => CarProfiles.For(id).Bike;

        public void TestRawStickSpinsAnOffCarInAFastTurn()
        {
            // The report, reproduced: round 10's stick straight into the round 10 chassis, assist Off.
            var r = ThumbTurn(DriveAssist.Off, VehicleID.Kestrel, 30, shaped: false, counterAid: false);
            Check.True(r.Spun, $"the unshaped stick should reproduce the spin (max slip {r.MaxBeta:0.00} rad)");
        }

        public void TestOffSurvivesAFastCityThumbTurnInEveryCar()
        {
            // ~80 km/h, a 90° swing in 0.12 s, the thumb at the rim: every car (counter-steer aid off - Off is raw on the
            // chassis; the stick's own shaping and the default feather aid do the work).
            foreach (var id in VehicleIDExtensions.Drivable)
            {
                if (22 * P > id.Spec().MaxSpeed * 0.95) continue;
                var r = ThumbTurn(DriveAssist.Off, id, 22, true, false);
                Check.False(r.Spun, $"{id} spun in a fast city turn on Off (max slip {r.MaxBeta:0.00})");
                Check.Less(Math.Abs(r.HeadErr), 0.2, $"{id} didn't end up going the new way");
                Check.Greater(r.Speed, 8, $"{id} stalled in the turn");
            }
            // The default car at ~110 km/h too.
            var k = ThumbTurn(DriveAssist.Off, VehicleID.Kestrel, 30, true, false);
            Check.False(k.Spun, $"Kestrel at 30 m/s on Off: max slip {k.MaxBeta:0.00}");
        }

        public void TestCounterSteerAidCatchesTheLooseCarsAtSpeed()
        {
            int caught = 0, raw = 0;
            foreach (var id in VehicleIDExtensions.Drivable)
            {
                if (IsBike(id) || 30 * P > id.Spec().MaxSpeed * 0.95) continue;
                var with = ThumbTurn(DriveAssist.Off, id, 30, true, true);
                Check.False(with.Spun, $"{id} spun at 30 m/s even with the counter-steer aid (max slip {with.MaxBeta:0.00})");
                if (ThumbTurn(DriveAssist.Off, id, 30, true, false).MaxBeta > with.MaxBeta + 0.02) caught++;
                raw++;
            }
            Check.Greater(caught, raw / 2, "the aid should reduce the slide in most cars");
        }

        public void TestLightIsFriendlyOnTouch()
        {
            // Light is the default: a non-racing fan's thumb never spins it, and the car turns where it was pointed.
            foreach (var id in VehicleIDExtensions.Drivable)
                foreach (double v in new[] { 15.0, 22.0, 30.0 })
                {
                    if (v * P > id.Spec().MaxSpeed * 0.95) continue;
                    var r = ThumbTurn(DriveAssist.Light, id, v, true, true);
                    Check.False(r.Spun, $"{id} spun on Light at {v} m/s");
                    Check.Less(r.MaxBeta, 0.72, $"{id} on Light at {v} m/s slid {r.MaxBeta:0.00} rad");
                    Check.Less(Math.Abs(r.HeadErr), 0.2, $"{id} on Light at {v} m/s ended {r.HeadErr:0.00} rad off");
                }
            // Gentle turns at city speed barely slide at all.
            var calm = ThumbTurn(DriveAssist.Light, VehicleID.Kestrel, 15, true, true);
            Check.Less(calm.MaxBeta, 0.15, "a 15 m/s turn on Light");
        }

        public void TestStickShapingCurveRateAndDab()
        {
            var spec = VehicleID.Kestrel.Spec();
            var d = new ArcadeDrive { Assist = DriveAssist.Off };
            // Curve: half stick → well under half steer once settled at a crawl.
            var slow = new VehicleState(Vec2.Zero, 0, Vec2.Unit(0) * (3 * P));
            var ts = new TouchSteer();
            VehicleInput o = default;
            for (int k = 0; k < 60; k++) o = ts.Shape(new VehicleInput(throttle: 0.5, steer: 0.5), false, slow, spec, d, DriveAssist.Off, false, dt);
            Check.InRange(o.Steer, 0.3, 0.45);
            // Rate: full lock takes longer at speed than at a crawl; letting go is quick.
            int StepsToLock(double ms)
            {
                var st = new TouchSteer();
                var car = new VehicleState(Vec2.Zero, 0, Vec2.Unit(0) * (ms * P));
                for (int k = 1; k < 200; k++) if (st.Shape(new VehicleInput(throttle: 0.3, steer: 1), false, car, spec, d, DriveAssist.Off, false, dt).Steer >= 0.6) return k;
                return 999;
            }
            Check.Less(StepsToLock(4), StepsToLock(35), "slower winding at speed");
            var back = new TouchSteer();
            var fast = new VehicleState(Vec2.Zero, 0, Vec2.Unit(0) * (35 * P));
            for (int k = 0; k < 60; k++) back.Shape(new VehicleInput(steer: 1), false, fast, spec, d, DriveAssist.Off, false, dt);
            double held = back.Out;
            int release = 0;
            while (back.Shape(new VehicleInput(), false, fast, spec, d, DriveAssist.Off, false, dt).Steer > 0.05 && release < 100) release++;
            Check.Less(release, StepsToLock(35), "unwinding is quicker than winding on");
            Check.Greater(held, 0.3);
            // The stick's automatic brake dab becomes a lift on Off / Light, but the player's own BRAKE stays.
            var dab = new TouchSteer().Shape(new VehicleInput(brake: 0.5, steer: -1), false, fast, spec, d, DriveAssist.Off, false, dt);
            Check.Equal(0.0, dab.Brake);
            var mine = new TouchSteer().Shape(new VehicleInput(brake: 0.5, steer: -1), true, fast, spec, d, DriveAssist.Off, false, dt);
            Check.Equal(0.5, mine.Brake);
            var full = new TouchSteer().Shape(new VehicleInput(brake: 0.5, steer: -1), false, fast, spec, d, DriveAssist.Full, false, dt);
            Check.Equal(0.5, full.Brake);
            // Backing up isn't shaped.
            var rev = new TouchSteer().Shape(new VehicleInput(brake: 0.8, steer: 0.7), false, new VehicleState(Vec2.Zero, 0, Vec2.Unit(0) * -40), spec, d, DriveAssist.Off, false, dt);
            Check.Near(0.7, rev.Steer, 1e-9);
        }

        public void TestOffWithAidsOffStaysRaw()
        {
            // Feather aid off and counter-steer aid off: the push is the pedal (no corner throttle, no counter-steer).
            var spec = VehicleID.Kestrel.Spec();
            var d = new ArcadeDrive { Assist = DriveAssist.Off };
            var car = new VehicleState(Vec2.Zero, 0, Vec2.Unit(0) * (25 * P));
            var ts = new TouchSteer();
            for (int k = 0; k < 30; k++)
            {
                var o = ts.Shape(new VehicleInput(throttle: 1, steer: 1), false, car, spec, d, DriveAssist.Off, false, dt, featherAid: false);
                Check.Equal(1.0, o.Throttle);
                Check.Equal(0.0, ts.AidNow);
            }
            // ...and flooring it in a hard turn still lets a rear-driven car go (skill, not a safety net).
            var r = ThumbTurn(DriveAssist.Off, VehicleID.Razor, 30, true, false, featherAid: false);
            Check.Greater(r.MaxBeta, 0.6, "raw Off should still let the rear go when floored mid-corner");
        }

        public void TestTouchShapingIsAllocationFree()
        {
            var spec = VehicleID.Kestrel.Spec();
            var d = new ArcadeDrive { Assist = DriveAssist.Off };
            var ts = new TouchSteer();
            var tilt = new TiltSteer();
            var car = new VehicleState(Vec2.Zero, 0, Vec2.Unit(0) * 300);
            ts.Shape(new VehicleInput(throttle: 1, steer: 0.4), false, car, spec, d, DriveAssist.Light, true, dt);
            tilt.Steer(0.1, -0.9, TiltOrientation.LandscapeLeft, false);
            long before = GC.GetAllocatedBytesForCurrentThread();
            double sum = 0;
            for (int k = 0; k < 2000; k++)
            {
                sum += ts.Shape(new VehicleInput(throttle: 1, steer: Math.Sin(k * 0.01)), false, car, spec, d, DriveAssist.Light, true, dt).Steer;
                sum += tilt.Steer(Math.Sin(k * 0.01) * 0.3, -0.9, TiltOrientation.LandscapeRight, false);
            }
            Check.Less(GC.GetAllocatedBytesForCurrentThread() - before, 64, "allocated " + sum);
        }

        // MARK: Tilt

        /// <summary>Gravity in device (portrait) axes for a phone held in `o`, turned `roll` radians clockwise like a wheel.</summary>
        static (double gx, double gy) DeviceGravity(TiltOrientation o, double roll, double tipBack = 0.6)
        {
            // In screen axes: gravity points down the screen, rotated toward the right edge by the roll; tipping the phone
            // back moves some of it into z (scales the in-plane part).
            double k = Math.Cos(tipBack);
            double sx = Math.Sin(roll) * k, sy = -Math.Cos(roll) * k;
            // Screen → device (inverse of TiltSteer.ToScreen).
            if (o == TiltOrientation.LandscapeLeft) return (sy, -sx);
            return (-sy, sx);
        }

        public void TestTiltSignInBothLandscapes()
        {
            foreach (var o in new[] { TiltOrientation.LandscapeLeft, TiltOrientation.LandscapeRight })
                foreach (bool compensated in new[] { false, true })
                {
                    var t = new TiltSteer();
                    (double, double) G(double roll, double tip = 0.6)
                    {
                        var (gx, gy) = DeviceGravity(o, roll, tip);
                        if (!compensated) return (gx, gy);
                        TiltSteer.ToScreen(gx, gy, o, false, out double sx, out double sy);
                        return (sx, sy);
                    }
                    var (cx, cy) = G(0);
                    Check.Equal(0.0, t.Steer(cx, cy, o, compensated), $"{o} level is straight");
                    var (rx, ry) = G(0.25);
                    Check.Greater(t.Steer(rx, ry, o, compensated), 0.4, $"{o} (compensated {compensated}): turning the phone clockwise steers right");
                    var (lx, ly) = G(-0.25);
                    Check.Less(t.Steer(lx, ly, o, compensated), -0.4, $"{o}: anticlockwise steers left");
                    var (fx, fy) = G(0.6);
                    Check.Equal(1.0, t.Steer(fx, fy, o, compensated), "full lock past ~24°");
                    // How far the phone is tipped back doesn't change the steering.
                    var (ax, ay) = G(0.2, 0.2);
                    var (bx, by) = G(0.2, 1.0);
                    Check.Near(t.Steer(ax, ay, o, compensated), t.Steer(bx, by, o, compensated), 1e-9, "tip doesn't matter");
                }
        }

        public void TestTiltDeadZoneAndCalibration()
        {
            var o = TiltOrientation.LandscapeLeft;
            var t = new TiltSteer();
            // Held at a natural 10° lean when tilt is switched on: that's the new straight ahead.
            var (gx, gy) = DeviceGravity(o, 0.17);
            Check.Equal(0.0, t.Steer(gx, gy, o, false));
            Check.Near(0.17, t.Centre, 1e-6);
            // Small wobble inside the dead zone: straight.
            var (wx, wy) = DeviceGravity(o, 0.17 + 0.04);
            Check.Equal(0.0, t.Steer(wx, wy, o, false));
            // Just past it: a small steer, not a jump.
            var (px, py) = DeviceGravity(o, 0.17 + 0.09);
            double s = t.Steer(px, py, o, false);
            Check.InRange(s, 0.01, 0.15);
            // RECENTRE: the current hold becomes straight.
            t.RequestRecentre();
            Check.Equal(0.0, t.Steer(px, py, o, false));
            var (lx, ly) = DeviceGravity(o, 0.17 + 0.09 - 0.3);
            Check.Less(t.Steer(lx, ly, o, false), -0.4);
            // A silly hold (the phone on its side) doesn't calibrate.
            t.RequestRecentre();
            var (sx, sy) = DeviceGravity(o, 1.2);
            t.Steer(sx, sy, o, false);
            Check.Near(0.26, t.Centre, 1e-6, "kept the last good centre");
            // Flat on a table: no roll to read, straight.
            Check.Equal(0.0, t.Steer(0.01, 0.01, o, false));
        }

        public void TestDrivingBlockKeepsTheCounterSteerAid()
        {
            var b = new DrivingBlock10 { CounterSteerAid = true };
            var c = new DrivingBlock10();
            c.Decode(b.Encode());
            Check.True(c.CounterSteerAid);
            var old = new DrivingBlock10();
            old.Decode(new Dictionary<string, object> { ["manual"] = true });
            Check.False(old.CounterSteerAid, "off by default (Off stays raw)");
        }
    }
}
