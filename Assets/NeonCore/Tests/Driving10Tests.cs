using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 10 driving model: weight transfer, tyres, drivetrains, drifting as a skill, assists, gearbox,
    /// setups, determinism, frame-rate independence, the AI racing-line driver and the touch layout.</summary>
    public sealed class Driving10Tests
    {
        const double dt = VehicleDynamics.FixedStep;

        static VehicleState AtSpeed(VehicleSpec spec, double frac) =>
            new VehicleState(Vec2.Zero, Math.PI / 2, Vec2.Unit(Math.PI / 2) * (spec.MaxSpeed * frac));

        static ArcadeDrive Model(DriveAssist a, HandlingSetup? setup = null) => new ArcadeDrive { Assist = a, SetupOverride = setup };

        static VehicleState Settle(ArcadeDrive d, VehicleState s, VehicleSpec spec)
        {
            for (int k = 0; k < 30; k++) s = d.Step(s, new VehicleInput(throttle: 0.5), spec, dt);
            return s;
        }

        static double Clamp(double v, double lo = -1, double hi = 1) => v < lo ? lo : v > hi ? hi : v;

        /// <summary>A driver: a short brake dab turning in, keep turning until the rear steps out, then counter-steer
        /// with the throttle chosen by `throttle(beta)` (null = a feathering controller holding `hold` radians).</summary>
        static Func<int, ArcadeDrive, VehicleInput> BrakeToDrift(double hold, Func<double, double> throttle = null, int exitAt = int.MaxValue)
        {
            bool caught = false;
            double integ = 0;
            return (k, d) =>
            {
                double b = d.Core.Beta;
                if (k < 12) return new VehicleInput(brake: 0.5, steer: 0.9);
                if (k >= exitAt) return new VehicleInput(throttle: 0.8, steer: Clamp(-1.0 * b));
                if (!caught && Math.Abs(b) < 0.25) return new VehicleInput(throttle: 0.6, steer: 0.9);
                caught = true;
                double thr;
                if (throttle != null) thr = throttle(b);
                else
                {
                    double e = hold - Math.Abs(b);
                    integ = Clamp(integ + e * dt * 3, -0.3, 0.6);
                    thr = Clamp(0.62 + 2.2 * e + integ, 0, 1);
                }
                return new VehicleInput(throttle: thr, steer: Clamp(-1.4 * b + 0.1));
            };
        }

        static (VehicleState s, double worst, double sum, int samples) Drive(ArcadeDrive d, VehicleSpec spec, double startFrac,
            Func<int, ArcadeDrive, VehicleInput> f, int steps, int measureFrom = 0)
        {
            var s = Settle(d, AtSpeed(spec, startFrac), spec);
            double worst = 0, sum = 0; int n = 0;
            for (int k = 0; k < steps; k++)
            {
                s = d.Step(s, f(k, d), spec, dt);
                double a = Math.Abs(d.Core.Beta);
                worst = Math.Max(worst, a);
                if (k >= measureFrom) { sum += a; n++; }
            }
            return (s, worst, sum, n);
        }

        // MARK: Phase 16 - real-feeling handling

        public void TestBrakingLoadsTheFrontAndThrottleTheRear()
        {
            var spec = VehicleSpec.Vesper;
            var d = Model(DriveAssist.Light);
            var s = Settle(d, AtSpeed(spec, 0.6), spec);
            for (int k = 0; k < 30; k++) s = d.Step(s, new VehicleInput(brake: 1), spec, dt);
            double braking = d.Core.FrontLoadShare;
            var d2 = Model(DriveAssist.Light);
            var s2 = new VehicleState(Vec2.Zero);
            for (int k = 0; k < 30; k++) s2 = d2.Step(s2, new VehicleInput(throttle: 1), spec, dt);
            double accel = d2.Core.FrontLoadShare;
            double rest = CarProfiles.For(VehicleID.Vesper).FrontWeight;
            Check.Greater(braking, rest + 0.05, "braking puts weight on the nose");
            Check.Less(accel, rest - 0.03, "accelerating squats onto the rear");
        }

        public void TestTopSpeedsAndAccelerationAreBelievablePerCar()
        {
            double Time100(VehicleID id, out double top)
            {
                var spec = id.Spec();
                var d = Model(DriveAssist.Light);
                var s = new VehicleState(Vec2.Zero);
                double t = -1;
                for (int k = 0; k < 60 * 40; k++)
                {
                    s = d.Step(s, new VehicleInput(throttle: 1), spec, dt);
                    if (t < 0 && s.Speed / DriveCore.P * 3.6 >= 100) t = (k + 1) * dt;
                }
                top = s.Speed / spec.MaxSpeed;
                return t;
            }
            double hyper = Time100(VehicleID.Tempesta, out double topH);
            double gt = Time100(VehicleID.Vesper, out double topV);
            double sedan = Time100(VehicleID.Dorado, out double topD);
            Check.True(hyper > 1.5 && hyper < 3.5, $"hypercar 0-100 {hyper:0.0}s");
            Check.True(gt > 3.5 && gt < 7, $"GT 0-100 {gt:0.0}s");
            Check.True(sedan > 6 && sedan < 11, $"sedan 0-100 {sedan:0.0}s");
            foreach (var top in new[] { topH, topV, topD })
            {
                Check.Greater(top, 0.95, "reaches its top speed");
                Check.Less(top, 1.005, "and never past it without nitro");
            }
        }

        public void TestEngineBrakingSlowsMoreThanRollingInLowGear()
        {
            var spec = VehicleSpec.Vesper;
            var d = Model(DriveAssist.Light);
            var s = Settle(d, AtSpeed(spec, 0.3), spec);
            double v0 = s.Speed;
            for (int k = 0; k < 60; k++) s = d.Step(s, VehicleInput.Idle, spec, dt);
            double lifted = v0 - s.Speed;
            Check.Greater(lifted, 0.05 * v0, "lifting off slows the car (engine braking + drag)");
            Check.Greater(s.Speed, 0.5 * v0, "but it coasts, it doesn't brake");
        }

        public void TestSteeringIsSpeedSensitive()
        {
            var spec = VehicleSpec.Vesper;
            var slow = Model(DriveAssist.Light); var fast = Model(DriveAssist.Light);
            var a = AtSpeed(spec, 0.2); var b = AtSpeed(spec, 0.9);
            for (int k = 0; k < 20; k++) { a = slow.Step(a, new VehicleInput(throttle: 0.3, steer: 1), spec, dt); b = fast.Step(b, new VehicleInput(throttle: 0.3, steer: 1), spec, dt); }
            Check.Greater(Math.Abs(slow.Core.SteerAngle), Math.Abs(fast.Core.SteerAngle) * 1.8, "less lock at speed");
        }

        public void TestFrontAndRearDriveBehaveDifferently()
        {
            var spec = VehicleSpec.Vesper;
            var rwd = HandlingSetup.Stock; rwd.DriveOverride = Drivetrain.Rear;
            var fwd = HandlingSetup.Stock; fwd.DriveOverride = Drivetrain.Front;
            Func<int, ArcadeDrive, VehicleInput> powerOn = (k, d) => new VehicleInput(throttle: 1, steer: 0.8);
            var r = Drive(Model(DriveAssist.Off, rwd), spec, 0.3, powerOn, 150);
            var f = Drive(Model(DriveAssist.Off, fwd), spec, 0.3, powerOn, 150);
            Check.Greater(r.worst, 0.5, "rear drive: floored in a corner, the rear comes round (power oversteer)");
            Check.Less(f.worst, 0.3, "front drive: it pushes wide instead (understeer)");
            // Lift-off on the front-driver tucks the nose in.
            var lift = Model(DriveAssist.Off, fwd);
            var s = Settle(lift, AtSpeed(spec, 0.6), spec);
            for (int k = 0; k < 40; k++) s = lift.Step(s, new VehicleInput(throttle: 0.8, steer: 0.6), spec, dt);
            double before = Math.Abs(lift.Core.YawRate);
            for (int k = 0; k < 15; k++) s = lift.Step(s, new VehicleInput(throttle: 0, steer: 0.6), spec, dt);
            Check.Greater(Math.Abs(lift.Core.YawRate), before, "front drive: lifting off rotates the car");
        }

        public void TestAllWheelDrivePullsOutOfASlide()
        {
            var spec = VehicleSpec.Vesper;
            var awd = HandlingSetup.Stock; awd.DriveOverride = Drivetrain.All;
            var rwd = HandlingSetup.Stock; rwd.DriveOverride = Drivetrain.Rear;
            var a = Drive(Model(DriveAssist.Off, awd), spec, 0.7, BrakeToDrift(9, b => 1), 200);
            var r = Drive(Model(DriveAssist.Off, rwd), spec, 0.7, BrakeToDrift(9, b => 1), 200);
            Check.Less(a.worst, r.worst, "floored mid-slide, all-wheel drive drags the nose straight where rear drive spins");
        }

        public void TestDamageCostsGripAndPower()
        {
            var spec = VehicleSpec.Vesper;
            var fresh = new CityVehicle(1, VehicleID.Vesper, spec, new VehicleState(Vec2.Zero), true);
            var hurt = new CityVehicle(2, VehicleID.Vesper, spec, new VehicleState(Vec2.Zero), true) { Damage = spec.MaxIntegrity - 1 };
            var a = new ArcadeDrive { Vehicle = fresh }; var b = new ArcadeDrive { Vehicle = hurt };
            VehicleState sa = fresh.State, sb = hurt.State;
            for (int k = 0; k < 180; k++) { sa = a.Step(sa, new VehicleInput(throttle: 1), spec, dt); sb = b.Step(sb, new VehicleInput(throttle: 1), spec, dt); }
            Check.Greater(sa.Speed, sb.Speed * 1.05, "a wreck accelerates slower");
        }

        // MARK: Phase 17 - drifting as a skill

        public void TestBrakeToDriftStartsADrift()
        {
            foreach (var assist in new[] { DriveAssist.Off, DriveAssist.Light, DriveAssist.Full })
            {
                var d = Model(assist);
                Drive(d, VehicleSpec.Vesper, 0.7, BrakeToDrift(0.45), 40);
                Check.True(d.DriftsStarted >= 1, assist + ": the brake dab started a drift");
                Check.Equal(DriftStart.Brake, d.LastStart, assist + ": counted as a brake drift");
                Check.True(d.BrakeDrifts >= 1);
            }
        }

        public void TestFlooredThrottleSpinsWithAssistOff()
        {
            var d = Model(DriveAssist.Off);
            Drive(d, VehicleSpec.Vesper, 0.7, BrakeToDrift(9, b => 1), 240);
            Check.True(d.Spins >= 1, "floor it mid-drift with no assist and it spins");
        }

        public void TestFeatheringHoldsTheAngle()
        {
            var d = Model(DriveAssist.Off);
            var r = Drive(d, VehicleSpec.Vesper, 0.7, BrakeToDrift(0.45), 150, 40);
            double mean = r.sum / r.samples;
            Check.Equal(0, d.Spins, "a feathered drift doesn't spin");
            Check.Greater(mean, 0.25, $"the angle is held (mean {mean:0.00} rad over ~2 s)");
            Check.Less(r.worst, 1.0);
        }

        public void TestLiftingStraightensTheCar()
        {
            var d = Model(DriveAssist.Off);
            var lift = BrakeToDrift(0.45);
            var r = Drive(d, VehicleSpec.Vesper, 0.7, (k, m) => k < 50 ? lift(k, m) : new VehicleInput(throttle: 0, steer: Clamp(-1.0 * m.Core.Beta)), 150);
            Check.Less(Math.Abs(d.Core.Beta), 0.1, "off the throttle, counter-steered, the car straightens");
            Check.Equal(0, d.Spins);
        }

        public void TestGettingBackOnTheGasGivesACleanExit()
        {
            var d = Model(DriveAssist.Off);
            double nitro0 = d.Nitro;
            Drive(d, VehicleSpec.Vesper, 0.7, BrakeToDrift(0.45, null, 110), 240);
            Check.True(d.CleanExits >= 1, "straightened on the gas: a clean exit");
            Check.Greater(d.FromCleanExit, 0, "with a nitro bonus");
            Check.Greater(d.LastDriftPoints, 0);
            // Spinning out is never clean.
            var spin = Model(DriveAssist.Off);
            Drive(spin, VehicleSpec.Vesper, 0.7, BrakeToDrift(9, b => 1), 240);
            Check.Equal(0, spin.CleanExits);
        }

        public void TestHandbrakeTurnsAHairpin()
        {
            var spec = VehicleSpec.Vesper;
            var d = Model(DriveAssist.Light);
            var s = Settle(d, AtSpeed(spec, 0.35), spec);
            double h0 = s.Heading;
            for (int k = 0; k < 40; k++) s = d.Step(s, new VehicleInput(throttle: 0.3, steer: 1, drift: k < 25), spec, dt);
            var g = Model(DriveAssist.Light);
            var s2 = Settle(g, AtSpeed(spec, 0.35), spec);
            for (int k = 0; k < 40; k++) s2 = g.Step(s2, new VehicleInput(throttle: 0.3, steer: 1), spec, dt);
            Check.Greater(Math.Abs(VehicleDynamics.Normalized(s.Heading - h0)), Math.Abs(VehicleDynamics.Normalized(s2.Heading - h0)) + 0.3,
                          "the handbrake swings the car round much tighter than grip alone");
            Check.Equal(DriftStart.Handbrake, d.LastStart);
        }

        public void TestClutchKickBreaksTheRearLoose()
        {
            var spec = Round9Fleet.Spec(VehicleID.Brezza);
            var kick = Model(DriveAssist.Off);
            var s = Settle(kick, AtSpeed(spec, 0.35), spec);
            for (int k = 0; k < 40; k++)
            {
                double thr = k >= 10 && k < 14 ? 0 : k < 10 ? 0.6 : 1;
                s = kick.Step(s, new VehicleInput(throttle: thr, steer: 0.6), spec, dt);
            }
            Check.Equal(1, kick.ClutchKicks, "lift-and-stab mid-corner is a clutch-kick");
            var plain = Model(DriveAssist.Off);
            var p = Settle(plain, AtSpeed(spec, 0.35), spec);
            double worstPlain = 0;
            for (int k = 0; k < 40; k++) { p = plain.Step(p, new VehicleInput(throttle: k < 10 ? 0.6 : 1, steer: 0.6), spec, dt); worstPlain = Math.Max(worstPlain, Math.Abs(plain.Core.Beta)); }
            Check.Greater(kick.BestAngle > 0 ? kick.BestAngle : Math.Abs(kick.Core.Beta), worstPlain, "the kick steps the rear out further than just flooring it");
        }

        public void TestDriftSetupChangesHowEasilyItSlides()
        {
            var grip = HandlingSetup.Stock; grip.DriftBias = -1; grip.Tyres = TyreCompound.SemiSlick; grip.Grip = 1.3;
            var drift = HandlingSetup.Stock; drift.DriftBias = 1; drift.Tyres = TyreCompound.Drift; drift.DiffLock = 1;
            Func<int, ArcadeDrive, VehicleInput> push = (k, d) => new VehicleInput(throttle: 1, steer: 0.8);
            var g = Drive(Model(DriveAssist.Light, grip), VehicleSpec.Vesper, 0.35, push, 120);
            var dr = Drive(Model(DriveAssist.Light, drift), VehicleSpec.Vesper, 0.35, push, 120);
            Check.Greater(dr.worst, g.worst + 0.15, "a drift setup steps out where a grip setup holds on");
            // More grip, tighter circle.
            var lo = HandlingSetup.Stock; lo.Grip = 0.7;
            var hi = HandlingSetup.Stock; hi.Grip = 1.5;
            var a = Model(DriveAssist.Full, lo); var b = Model(DriveAssist.Full, hi);
            var sa = Settle(a, AtSpeed(VehicleSpec.Vesper, 0.5), VehicleSpec.Vesper);
            var sb = Settle(b, AtSpeed(VehicleSpec.Vesper, 0.5), VehicleSpec.Vesper);
            double la = 0, lb = 0;
            for (int k = 0; k < 90; k++)
            {
                sa = a.Step(sa, new VehicleInput(throttle: 0.5, steer: 1), VehicleSpec.Vesper, dt);
                sb = b.Step(sb, new VehicleInput(throttle: 0.5, steer: 1), VehicleSpec.Vesper, dt);
                if (k > 45) { la = Math.Max(la, Math.Abs(a.Core.LatAccel)); lb = Math.Max(lb, Math.Abs(b.Core.LatAccel)); }
            }
            Check.Greater(lb, la * 1.3, "grippier tyres corner harder");
            Check.True(HandlingSetup.Stock.Sane().Grip == 1 && default(HandlingSetup).Sane().Power == 1, "a zero setup reads as stock");
        }

        // MARK: Phase 18 - assists

        public void TestFullAssistNeverSpins()
        {
            var specs = new[] { VehicleSpec.Vesper, Round9Fleet.Spec(VehicleID.Brezza), Round9Fleet.Spec(VehicleID.KaitenR), VehicleSpec.Dorado };
            foreach (var spec in specs)
            {
                // The worst a panicking player can do: floored, full lock, handbrake stabs, brake dabs.
                var d = Model(DriveAssist.Full);
                var r = Drive(d, spec, 0.75, (k, m) => new VehicleInput(throttle: 1, steer: (k / 50) % 2 == 0 ? 1 : -1, drift: k % 60 < 12, brake: k % 90 > 80 ? 1 : 0), 400);
                Check.Equal(0, d.Spins, spec.DisplayName + " spun with Full assist");
                Check.Less(r.worst, 1.2, spec.DisplayName + " slid past the stability limit");
            }
        }

        public void TestLightAssistStopsLockUpsAndWheelspin()
        {
            var spec = VehicleSpec.Vesper;
            var off = Model(DriveAssist.Off); var light = Model(DriveAssist.Light);
            var a = Settle(off, AtSpeed(spec, 0.7), spec); var b = Settle(light, AtSpeed(spec, 0.7), spec);
            double lockOff = 0, lockLight = 0;
            for (int k = 0; k < 30; k++)
            {
                a = off.Step(a, new VehicleInput(brake: 1), spec, dt); b = light.Step(b, new VehicleInput(brake: 1), spec, dt);
                lockOff = Math.Max(lockOff, off.Core.FrontLock); lockLight = Math.Max(lockLight, light.Core.FrontLock);
            }
            Check.Equal(1.0, lockOff, "stamping on the brakes with no ABS locks the fronts");
            Check.Equal(0.0, lockLight, "ABS keeps them turning");
            Check.True(light.Core.AbsActive);
        }

        public void TestManualGearboxShiftsOnRequest()
        {
            var spec = VehicleSpec.Vesper;
            var d = Model(DriveAssist.Light);
            d.ManualGearbox = true;
            var s = new VehicleState(Vec2.Zero);
            for (int k = 0; k < 240; k++) s = d.Step(s, new VehicleInput(throttle: 1), spec, dt);
            Check.Equal(1, d.Core.Gear, "a manual box stays in first");
            Check.True(d.Core.Limiter || d.Core.RpmFraction > 0.98, "on the limiter");
            double stuck = s.Speed;
            d.ShiftUp();
            s = d.Step(s, new VehicleInput(throttle: 1), spec, dt);
            Check.Equal(2, d.Core.Gear);
            Check.Equal(1, d.Core.Shifted);
            for (int k = 0; k < 120; k++) s = d.Step(s, new VehicleInput(throttle: 1), spec, dt);
            Check.Greater(s.Speed, stuck * 1.1, "second gear pulls past first's limiter");
            d.ShiftDown();
            s = d.Step(s, new VehicleInput(throttle: 1), spec, dt);
            Check.Equal(2, d.Core.Gear, "no money-shift: a downshift that would over-rev is refused");
        }

        public void TestThrottleFeatherGivesTouchAPedal()
        {
            var f = new ThrottleFeather();
            Check.Near(1, f.Shape(1, false, true, dt), 1e-9, "on grip the stick passes straight through");
            f = new ThrottleFeather();
            double first = f.Shape(1, true, true, dt);
            Check.Less(first, 0.8, "in a slide the rim doesn't floor it at once");
            double v = first;
            for (int k = 0; k < 30; k++) v = f.Shape(1, true, true, dt);
            Check.Near(1, v, 1e-9, "held at the rim it floors");
            Check.Near(ThrottleFeather.FeatherMax * 0.6 / ThrottleFeather.FloorPush, f.Shape(0.6, true, true, dt), 1e-9, "part push = part throttle");
            Check.Near(0.6, f.Shape(0.6, true, false, dt), 1e-9, "aid off: raw");
        }

        // MARK: Phase 20 - determinism, frame rate, AI, allocation

        public void TestDeterministic()
        {
            VehicleState Run()
            {
                var d = Model(DriveAssist.Light);
                return Drive(d, VehicleSpec.Vesper, 0.7, BrakeToDrift(0.45, null, 100), 200).s;
            }
            Check.Equal(Run(), Run());
        }

        public void TestFrameRateIndependent()
        {
            VehicleState At(double step)
            {
                var d = Model(DriveAssist.Light);
                var s = new VehicleState(Vec2.Zero);
                int n = (int)Math.Round(3.0 / step);
                for (int k = 0; k < n; k++) s = d.Step(s, new VehicleInput(throttle: 1, steer: k * step > 1.5 ? 0.4 : 0), VehicleSpec.Vesper, step);
                return s;
            }
            var a = At(1.0 / 60); var b = At(1.0 / 120); var c = At(1.0 / 30);
            Check.Less((a.Position - b.Position).Length, 2 * DriveCore.P, "60 vs 120 Hz within 2 m after 3 s");
            Check.Less((a.Position - c.Position).Length, 4 * DriveCore.P, "60 vs 30 Hz within 4 m after 3 s");
        }

        static List<Vec2> Oval()
        {
            // A 260 m x 120 m rounded rectangle (corners of radius 40 m), anticlockwise, points every ~4 m.
            var pts = new List<Vec2>();
            double W = 260, H = 120, R = 40, M = DriveCore.P;
            void Line(double x0, double y0, double x1, double y1) { int n = (int)(Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) / 4); for (int i = 0; i < n; i++) pts.Add(new Vec2((x0 + (x1 - x0) * i / n) * M, (y0 + (y1 - y0) * i / n) * M)); }
            void Arc(double cx, double cy, double a0) { for (int i = 0; i < 16; i++) { double a = a0 + Math.PI / 2 * i / 16; pts.Add(new Vec2((cx + R * Math.Cos(a)) * M, (cy + R * Math.Sin(a)) * M)); } }
            Line(R, 0, W - R, 0); Arc(W - R, R, -Math.PI / 2);
            Line(W, R, W, H - R); Arc(W - R, H - R, 0);
            Line(W - R, H, R, H); Arc(R, H - R, Math.PI / 2);
            Line(0, H - R, 0, R); Arc(R, R, Math.PI);
            return pts;
        }

        public void TestAiDriverLapsOnTheSameModel()
        {
            var line = Oval();
            foreach (var id in new[] { VehicleID.Vesper, VehicleID.Tempesta, VehicleID.Dorado })
            {
                var spec = id.Spec();
                var model = new ArcadeDrive { Assist = DriveAssist.Off, SetupOverride = HandlingSetup.Stock };
                var ai = new RacingLineDriver(line, true);
                var s = new VehicleState(line[0], 0);
                double worstOff = 0;
                for (int k = 0; k < 60 * 90 && ai.Laps < 2; k++)
                {
                    s = ai.StepCar(s, model, spec, dt);
                    double off = double.MaxValue;
                    for (int i = 0; i < line.Count; i++) off = Math.Min(off, (line[i] - s.Position).Length);
                    worstOff = Math.Max(worstOff, off);
                }
                Check.True(ai.Laps >= 2, $"{id}: two laps in 90 s (did {ai.Laps})");
                Check.Equal(0, model.Spins, id + " spun");
                Check.Less(worstOff / DriveCore.P, 12, $"{id} stayed within 12 m of the line ({worstOff / DriveCore.P:0.0} m)");
            }
        }

        public void TestDriveStepIsAllocationFree()
        {
            var spec = VehicleSpec.Vesper;
            var d = Model(DriveAssist.Full);
            var ai = new RacingLineDriver(Oval(), true);
            var s = new VehicleState(Oval()[0], 0);
            var f = BrakeToDrift(0.45, null, 100);
            for (int k = 0; k < 20; k++) s = d.Step(s, f(k, d), spec, dt);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 600; k++) { s = d.Step(s, new VehicleInput(throttle: 1, steer: (k / 60) % 2 == 0 ? 0.7 : -0.7, drift: k % 90 < 10, brake: k % 50 < 4 ? 0.5 : 0), spec, dt); s = ai.StepCar(s, d, spec, dt); }
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        public void TestDrivingBlockRoundTripsAndClamps()
        {
            var p = new PlayerProgress();
            var b = DrivingBlock10.Of(p);
            b.ManualGearbox = true; b.SteerSensitivity = 1.4; b.Steering = SteerMode.Tilt; b.FeatherAid = false; b.CameraShake = 0.3; b.Pedals = PadPedals.Racing; b.CleanExits = 7;
            var back = DrivingBlock10.Of(SaveCodec.Decode(SaveCodec.Encode(p)));
            Check.True(back.ManualGearbox && back.Steering == SteerMode.Tilt && !back.FeatherAid && back.Pedals == PadPedals.Racing);
            Check.Near(1.4, back.SteerSensitivity, 1e-9);
            Check.Equal(7, back.CleanExits);
            var bad = new DrivingBlock10();
            bad.Decode(new Dictionary<string, object> { ["sens"] = 99.0, ["shake"] = -3.0, ["steer"] = 7L });
            Check.Near(DrivingBlock10.MaxSensitivity, bad.SteerSensitivity, 1e-9);
            Check.Near(0, bad.CameraShake, 1e-9);
            Check.Equal(SteerMode.Stick, bad.Steering);
        }

        // MARK: Touch layout (Omari's iPhone 17 Pro report: NITRO over DRIFT, the meter over EXIT, the speed hidden)

        static readonly DriveControl[] Buttons = { DriveControl.Brake, DriveControl.Drift, DriveControl.Exit, DriveControl.Nitro, DriveControl.GearDown, DriveControl.GearUp, DriveControl.Hook };
        static readonly DriveControl[] All = { DriveControl.Brake, DriveControl.Drift, DriveControl.Exit, DriveControl.Nitro, DriveControl.GearDown, DriveControl.GearUp, DriveControl.Hook, DriveControl.Dash, DriveControl.AssistChip };

        // Screens in iOS points (landscape): width, height, side insets, bottom inset.
        static readonly (string name, double w, double h, double side, double bottom)[] Screens =
        {
            ("iPhone 17 Pro 2622x1206", 874, 402, 62, 21),
            ("19.5:9 2556x1179", 852, 393, 59, 21),
            ("19.5:9 Max 2868x1320", 956, 440, 62, 21),
            ("16:9 SE 1334x750", 667, 375, 0, 0),
        };

        public void TestDrivingButtonsNeverOverlapAtAnySize()
        {
            foreach (var scale in new[] { 0.8, 1.0, 1.2, 1.3 })
            {
                for (int i = 0; i < All.Length; i++)
                    for (int j = i + 1; j < All.Length; j++)
                    {
                        var a = All[i]; var b = All[j];
                        if ((a == DriveControl.Dash && b == DriveControl.AssistChip) || (a == DriveControl.AssistChip && b == DriveControl.Dash)) continue;
                        double gap = TouchLayout10.Separation(TouchLayout10.Bounds(a, scale), TouchLayout10.Bounds(b, scale));
                        Check.GreaterOrEqual(gap, TouchLayout10.Gap - 1e-9, $"{a} vs {b} at {scale:0.0}x: gap {gap:0}");
                    }
            }
        }

        public void TestDrivingButtonsFitTheSafeAreaClearOfTheHudAndStick()
        {
            foreach (var sc in Screens)
            {
                var (w, h) = TouchLayout10.SafeCanvas(sc.w, sc.h, sc.side, sc.side, sc.bottom);
                Check.GreaterOrEqual(TouchLayout10.Gap, TouchLayout10.UnitsFor24pt(sc.h) - 1e-9, sc.name + ": the gap is at least 24 pt");
                foreach (var scale in new[] { 0.8, 1.0, 1.3 })
                {
                    foreach (var c in All)
                    {
                        var b = TouchLayout10.Bounds(c, scale);
                        string what = $"{sc.name} {scale:0.0}x {c}";
                        Check.GreaterOrEqual(b.near, 0, what + " inside the safe area");
                        Check.LessOrEqual(b.top, h, what + " below the top");
                        bool touch = c != DriveControl.Dash && c != DriveControl.AssistChip;
                        if (touch) Check.Less(b.far, w * 0.55, what + " stays out of the stick's zone");
                        // Top-right HUD (pause / phone / radio / camera, credits, stars, heat line): from the side 20..448, from the top 20..260.
                        var hud = (20.0, 448.0, h - 260, h - 20);
                        Check.Greater(TouchLayout10.Separation(b, hud), 16, what + " clear of the top-right HUD");
                        // Minimap + clock + health (top-left: mirrored onto the buttons' side for the left-handed layout).
                        var map = (26.0, 236.0, h - 300, h - 22);
                        Check.Greater(TouchLayout10.Separation(b, map), 16, what + " clear of the minimap");
                        // The stick's resting ring on the far side (centre 230 in, 200 up, radius 110).
                        var stick = (w - 340, w - 120, 90.0, 310.0);
                        Check.Greater(TouchLayout10.Separation(b, stick), TouchLayout10.Gap, what + " clear of the stick");
                    }
                }
            }
        }
    }
}
