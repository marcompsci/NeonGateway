using System;

namespace NeonCore
{
    /// <summary>The pedals and wheel as the chassis sees them (after assists and aids). All 0..1, Steer -1 (left)..1 (right).</summary>
    public struct DriveControls
    {
        public double Throttle, Brake, Steer;
        /// <summary>Handbrake (the DRIFT button): locks the rear wheels and opens the clutch.</summary>
        public bool Handbrake;
    }

    /// <summary>What the electronics do (set from the assist level by <see cref="ArcadeDrive"/>).</summary>
    public struct DriveAids
    {
        /// <summary>ABS: the brakes stop just short of locking a wheel.</summary>
        public bool Abs;
        /// <summary>Traction control: the most of the driven tyres' grip the engine may use (99 = off).</summary>
        public double TcLimit;
        /// <summary>Stability control: past this body-slip angle (radians) a correcting yaw is applied (99 = off).</summary>
        public double EscBand;
        public double EscGain;
        /// <summary>Steering help: counter-steer added per radian of body slip (0 = none).</summary>
        public double CounterSteer;
        /// <summary>Braking aid: the rear brakes are held back so braking in a turn can't lock the rear (Full).</summary>
        public bool BrakeAid;

        public static DriveAids For(DriveAssist a)
        {
            switch (a)
            {
                case DriveAssist.Full: return new DriveAids { Abs = true, TcLimit = 0.95, EscBand = 0.56, EscGain = 4.5, CounterSteer = 0.35, BrakeAid = true };
                case DriveAssist.Light: return new DriveAids { Abs = true, TcLimit = 1.08, EscBand = 0.64, EscGain = 4, CounterSteer = 0.12 };
                default: return new DriveAids { Abs = false, TcLimit = 99, EscBand = 99, EscGain = 0, CounterSteer = 0 };
            }
        }
    }

    /// <summary>
    /// Round 10: the chassis behind the player's handling (and any AI racer that wants the same rules). A planar
    /// two-axle ("bicycle") model run in metres at 240 Hz sub-steps:
    /// * weight transfer: braking loads the front, throttle the rear (filtered by the suspension stiffness, bigger with a
    ///   higher centre of gravity), and each axle's grip follows its load;
    /// * slip-angle tyres with a peak and a fall-off past it (shape from the compound; drift tyres fall off gently);
    /// * a friction circle per axle: what the tyre spends on driving or braking it can't spend on cornering, so a
    ///   floored rear-drive car steps out, a locked rear slides, and a spinning front washes wide;
    /// * engine and gearbox: a torque curve per gear, automatic or manual shifts with a torque cut, a rev limiter,
    ///   engine braking, turbo spool, drag that sets the top speed;
    /// * speed-sensitive steering with a steering-rate limit, full lock opened up when the car is sideways;
    /// * ABS, traction and stability control and steering help as <see cref="DriveAids"/>.
    /// Forces are scaled by <see cref="WorldG"/> so a compact city's corners stay drivable; the ratios are real.
    /// Deterministic and allocation-free.
    /// </summary>
    public sealed class DriveCore
    {
        public const double P = 12.8;                 // points per metre
        /// <summary>Gravity used for tyre loads: real g times a world scale (the city is compact and quick).</summary>
        public const double WorldG = 9.81 * 3.2;
        public const double SubStep = 1.0 / 240.0;
        /// <summary>Share of top speed where the engine stops being traction/torque-limited and becomes power-limited.</summary>
        public const double PowerKnee = 0.35;
        /// <summary>The classic spec's acceleration was an arcade launch; real cars pull about half of it.</summary>
        public const double LaunchScale = 0.5;
        /// <summary>Longitudinal grip as a share of the (world-scaled) cornering grip: brakes and engine can overpower the
        /// tyres like a real car's do, so the rear can be broken loose with the throttle or the brakes.</summary>
        public const double LongGrip = 0.7;

        // State.
        public double YawRate;            // rad/s, + = counter-clockwise (left)
        public double SteerAngle;         // road wheels, rad, + = left
        public double LongAccel;          // m/s², filtered (weight transfer)
        public int Gear = 1;              // 1..N; -1 reverse
        public double Spool;              // turbo 0..1
        public double ShiftTimer;
        public bool ManualGearbox;
        int pendingShift;
        double kickTimer, flickTimer;
        double lastRearLat = 0, lastFrontLat = 0;

        // Read-outs (last step).
        public double FrontSlip { get; private set; }
        public double RearSlip { get; private set; }
        /// <summary>Share of each axle's grip in use (above 1 = sliding / spinning / locked).</summary>
        public double FrontUsage { get; private set; }
        public double RearUsage { get; private set; }
        public double WheelSpin { get; private set; }
        public double FrontLock { get; private set; }
        public double RearLock { get; private set; }
        /// <summary>Body slip (radians): angle from the nose to the direction of travel, + = travelling left of the nose.</summary>
        public double Beta { get; private set; }
        public double FrontLoadShare { get; private set; } = 0.5;
        public double LatAccel { get; private set; }
        /// <summary>Engine speed 0 (idle) .. 1 (red line).</summary>
        public double RpmFraction { get; private set; }
        public double Rpm { get; private set; }
        public bool Limiter { get; private set; }
        public bool TcActive { get; private set; }
        public bool EscActive { get; private set; }
        public bool AbsActive { get; private set; }
        /// <summary>Gear changed this step (+1 up, -1 down, 0 none).</summary>
        public int Shifted { get; private set; }
        /// <summary>Turbo blow-off this step (lifting off with boost built).</summary>
        public bool BlowOff { get; private set; }
        public int Gears { get; private set; } = 6;
        double lastThrottle;
        bool gearSynced;

        public void Reset()
        {
            YawRate = SteerAngle = LongAccel = Spool = ShiftTimer = kickTimer = flickTimer = 0;
            lastRearLat = lastFrontLat = lastThrottle = 0;
            pendingShift = 0;
            Gear = 1;
            gearSynced = false;
            Beta = FrontSlip = RearSlip = FrontUsage = RearUsage = WheelSpin = FrontLock = RearLock = LatAccel = 0;
            FrontLoadShare = 0.5;
        }

        /// <summary>Manual gearbox: queue a shift (applied next step, ignored while one is in progress).</summary>
        public void RequestShift(int dir) { if (dir != 0) pendingShift = Math.Sign(dir); }

        /// <summary>A clutch-kick: revs dumped into the driven wheels for a moment (×2 torque, 0.25 s).</summary>
        public void ClutchKick() => kickTimer = 0.25;

        /// <summary>A weight-shift flick: yaw impulse toward `dir` (+1 left) and a light rear for 0.3 s.</summary>
        public void Flick(int dir, double strength)
        {
            YawRate += dir * strength;
            flickTimer = 0.3;
        }

        // MARK: Parameters (worked out once per step; no allocation)

        struct Car
        {
            public double M, Iz, L, A, B, H, MuF, MuR, BF, CF, BR, CR, Lock, FrontDrive, Acc, AccStock, VTop, VTopStock,
                Brake, BrakeBias, Diff, Tau, Reverse, Rolling, Damage, Pull;
            public int Gears;
            public bool Electric, Bike, Turbo;
        }

        static double TyreMu(TyreCompound t) =>
            t == TyreCompound.Sport ? 1.07 : t == TyreCompound.SemiSlick ? 1.16 : t == TyreCompound.Drift ? 0.97 : t == TyreCompound.AllTerrain ? 0.9 : 1.0;
        static double TyreB(TyreCompound t) =>
            t == TyreCompound.Sport ? 10 : t == TyreCompound.SemiSlick ? 12 : t == TyreCompound.Drift ? 8 : t == TyreCompound.AllTerrain ? 7 : 9;
        static double TyreC(TyreCompound t) =>
            t == TyreCompound.Sport ? 1.6 : t == TyreCompound.SemiSlick ? 1.72 : t == TyreCompound.Drift ? 1.32 : t == TyreCompound.AllTerrain ? 1.45 : 1.55;

        /// <summary>Grip from the spec's classic lateral retention (lower retention = more grip; rain raises it).</summary>
        public static double MuFromSpec(VehicleSpec spec) => Clamp(1 + (0.56 - spec.LateralRetention) * 1.2, 0.55, 1.25);

        static Car Build(VehicleSpec spec, CarProfile prof, HandlingSetup set, double damage, double accMul, double topMul)
        {
            var c = new Car();
            double mass = prof.MassKg * set.Mass;
            c.M = mass;
            c.L = prof.Wheelbase;
            double fw = Clamp(prof.FrontWeight, 0.3, 0.7);
            c.A = c.L * (1 - fw);        // CG to front axle
            c.B = c.L * fw;              // CG to rear axle
            c.Iz = mass * c.A * c.B * 1.1;
            c.H = prof.CgHeight * (0.85 + 0.3 * set.RideHeight);
            c.Damage = Clamp(damage, 0, 1);
            double mu = MuFromSpec(spec) * set.Grip * TyreMu(set.Tyres) * (1 - 0.12 * c.Damage);
            c.MuF = mu * (1 + 0.04 * set.DriftBias);
            c.MuR = mu * (1 - 0.08 * set.DriftBias);
            double sharp = 0.9 + 0.2 * set.Stiffness;
            c.BF = TyreB(set.Tyres) * sharp;
            c.BR = c.BF;
            c.CF = TyreC(set.Tyres);
            c.CR = Math.Max(1.15, TyreC(set.Tyres) - 0.12 * set.DriftBias);
            c.Lock = (prof.Bike ? 0.45 : 0.56) * set.SteerLock;
            var drive = CarProfiles.DriveOf(prof, set);
            c.FrontDrive = drive == Drivetrain.Front ? 1 : drive == Drivetrain.All ? 0.4 : 0;
            c.AccStock = spec.Acceleration / P;
            c.Acc = c.AccStock * LaunchScale * set.Power / set.Mass * accMul * (1 - 0.3 * c.Damage);
            c.VTopStock = Math.Max(5, spec.MaxSpeed / P);
            c.VTop = c.VTopStock * set.TopSpeed * topMul * (1 - 0.08 * c.Damage);
            c.Brake = Math.Min(spec.BrakeForce / P, WorldG * LongGrip * 1.3) * set.Brakes / Math.Sqrt(set.Mass);
            c.BrakeBias = Clamp(set.BrakeBias, 0.3, 0.8);
            c.Diff = Clamp(set.DiffLock, 0, 1);
            c.Tau = 0.24 - 0.14 * Clamp(set.Stiffness, 0, 1);
            c.Reverse = spec.ReverseMaxSpeed / P;
            c.Rolling = WorldG * 0.02;
            c.Pull = 0.03 * c.Damage;
            c.Gears = Math.Max(1, prof.Gears);
            c.Electric = prof.Electric;
            c.Bike = prof.Bike;
            c.Turbo = prof.Turbo;
            return c;
        }

        /// <summary>Top of gear g (1..n) as a share of top speed.</summary>
        static double GearTop(int g, int n) => n <= 1 ? 1 : Math.Pow((double)g / n, 0.72);

        /// <summary>Torque across a gear's rev range (0 = bottom, 1 = red line): rises then flattens.</summary>
        static double Torque(double r) { r = Clamp(r, 0, 1); return 0.6 + 0.55 * r - 0.15 * r * r; }

        static double Tyre(double alpha, double b, double c) => Math.Sin(c * Math.Atan(b * alpha));

        // MARK: Step

        /// <summary>Advances `s` by `dt` (sub-stepped). `accMul`/`topMul` are the nitro / slipstream multipliers.</summary>
        public void Step(ref VehicleState s, DriveControls ctl, VehicleSpec spec, CarProfile prof, HandlingSetup set,
                         double damage, DriveAids aids, double steerSensitivity, double accMul, double topMul, double dt)
        {
            Shifted = 0;
            BlowOff = false;
            if (dt <= 0) return;
            var c = Build(spec, prof, set, damage, accMul, topMul);
            Gears = c.Gears;
            if (Gear > c.Gears) Gear = c.Gears;
            // Picked up already moving (a new car, a teleport, a reset): start in the gear that suits the speed.
            if (!gearSynced)
            {
                gearSynced = true;
                double f0 = Math.Max(0, s.ForwardSpeed / P) / c.VTop;
                Gear = 1;
                while (Gear < c.Gears && f0 > GearTop(Gear, c.Gears) * 0.9) Gear++;
            }
            int n = Math.Max(1, (int)Math.Ceiling(dt / SubStep - 1e-9));
            double h = dt / n;
            ctl.Throttle = Clamp(ctl.Throttle, 0, 1);
            ctl.Brake = Clamp(ctl.Brake, 0, 1);
            ctl.Steer = Clamp(ctl.Steer, -1, 1);
            // Turbo blow-off: lifting sharply with boost built.
            if (c.Turbo && lastThrottle > 0.6 && ctl.Throttle < 0.15 && Spool > 0.5) BlowOff = true;
            lastThrottle = ctl.Throttle;
            for (int k = 0; k < n; k++) SubStepOnce(ref s, ctl, c, aids, steerSensitivity, h);
            s.Heading = VehicleDynamics.Normalized(s.Heading);
            Rpm = prof.IdleRpm + (prof.Redline - prof.IdleRpm) * Clamp(RpmFraction, 0, 1);
        }

        void SubStepOnce(ref VehicleState s, DriveControls ctl, Car c, DriveAids aids, double sens, double h)
        {
            var fwd = s.Forward;
            var right = s.Right;
            double vx = s.Velocity.Dot(fwd) / P;
            double vy = -s.Velocity.Dot(right) / P;    // + = left
            double r = YawRate;
            double speed = Math.Sqrt(vx * vx + vy * vy);
            double frac = Math.Abs(vx) / c.VTopStock;
            double G = WorldG;
            kickTimer = Math.Max(0, kickTimer - h);
            flickTimer = Math.Max(0, flickTimer - h);

            Beta = speed > 1.5 ? Math.Atan2(vy, Math.Max(Math.Abs(vx), 0.5)) : 0;

            // Steering: speed-sensitive lock, opened back up when the car is sideways (room to counter-steer).
            double vs = 19 * Clamp(sens, 0.5, 2);
            double kv = 1 / (1 + Math.Pow(Math.Abs(vx) / vs, 1.5));
            double open = Clamp((Math.Abs(Beta) - 0.08) / 0.3, 0, 1);
            double lockNow = c.Lock * (kv + (1 - kv) * open);
            double target = -ctl.Steer * lockNow + c.Pull;
            if (aids.CounterSteer > 0 && speed > 4) target += aids.CounterSteer * Beta;
            target = Clamp(target, -c.Lock, c.Lock);
            double rate = (Math.Abs(target) < Math.Abs(SteerAngle) ? 10 : 7) * Math.Max(kv, open) * Clamp(sens, 0.5, 2);
            SteerAngle = Approach(SteerAngle, target, Math.Max(0.6, rate) * h);
            double delta = SteerAngle;

            // Weight transfer.
            LongAccel += (Clamp(LongAccelRaw, -2.2 * G, 2.2 * G) - LongAccel) * Math.Min(1, h / c.Tau);
            double dF = c.M * LongAccel * c.H / c.L;
            double fzF = Math.Max(c.M * G * 0.12, c.M * G * c.B / c.L - dF);
            double fzR = Math.Max(c.M * G * 0.12, c.M * G * c.A / c.L + dF);
            FrontLoadShare = fzF / (fzF + fzR);
            double capF = c.MuF * fzF, capR = c.MuR * fzR;
            if (flickTimer > 0) capR *= 0.75;
            // Trail-braking: braking in a turn lightens the rear more than the static sum says (the car pitches).
            if (ctl.Brake > 0.05 && Math.Abs(ctl.Steer) > 0.2 && vx > 8) capR *= 1 - 0.3 * ctl.Brake * (c.BrakeBias + 0.4);

            // Engine and gearbox.
            bool reversing = Gear < 0;
            if (!reversing && ctl.Brake > 0.05 && ctl.Throttle < 0.05 && vx < VehicleDynamics.ReverseEngageSpeed / P && !ctl.Handbrake) { Gear = -1; reversing = true; }
            if (reversing && (ctl.Throttle > 0.05 || (ctl.Brake < 0.05 && vx > 0.5))) { Gear = 1; reversing = false; }
            double driveF = 0;
            Limiter = false;
            if (reversing)
            {
                RpmFraction = Clamp(Math.Abs(vx) / Math.Max(1, c.Reverse), 0, 1) * 0.6;
                if (vx > -c.Reverse) driveF = -c.M * c.AccStock * 0.6 * ctl.Brake;
            }
            else
            {
                ShiftTimer = Math.Max(0, ShiftTimer - h);
                double fTop = Math.Max(0, vx) / c.VTop;
                if (ShiftTimer <= 0)
                {
                    if (ManualGearbox)
                    {
                        if (pendingShift > 0 && Gear < c.Gears) { Gear++; Shifted = 1; ShiftTimer = 0.12; }
                        else if (pendingShift < 0 && Gear > 1 && fTop < GearTop(Gear - 1, c.Gears) * 1.02) { Gear--; Shifted = -1; ShiftTimer = 0.12; }
                        pendingShift = 0;
                    }
                    else if (!c.Electric)
                    {
                        double rNow = fTop / GearTop(Gear, c.Gears);
                        double rLower = Gear > 1 ? fTop / GearTop(Gear - 1, c.Gears) : 2;
                        // Sliding on the throttle, the box holds a lower gear (revs up, the rear stays lit) like a driver would.
                        bool slide = Math.Abs(Beta) > 0.15 && ctl.Throttle > 0.4;
                        bool up = slide ? rNow > 1.0 : rNow > 0.96 || (rNow > 0.9 && ctl.Throttle > 0.2);
                        if (Gear < c.Gears && up && !ctl.Handbrake) { Gear++; Shifted = 1; ShiftTimer = 0.18; }
                        else if (Gear > 1 && (rLower < 0.62 || (ctl.Throttle > 0.9 && rLower < 0.82) || (ctl.Brake > 0.3 && rLower < 0.78) || (slide && rLower < 0.92))) { Gear--; Shifted = -1; ShiftTimer = 0.14; }
                    }
                }
                if (c.Electric) Gear = 1;
                double top = GearTop(Gear, c.Gears);
                double rg = fTop / top;
                RpmFraction = Clamp(rg, 0, 1.02);
                double env = c.Electric ? Math.Min(1, PowerKnee / Math.Max(fTop, 0.02)) : Math.Min(1, PowerKnee / top) * Torque(rg);
                if (c.Turbo)
                {
                    double want = ctl.Throttle * Clamp((rg - 0.25) / 0.4, 0, 1);
                    Spool = Approach(Spool, want, (want > Spool ? 2.2 : 6) * h);
                    env *= 0.8 + 0.27 * Spool;
                }
                double thr = ctl.Handbrake ? 0 : ctl.Throttle;    // clutch in on the handbrake
                if (ShiftTimer > 0) thr *= 0.15;
                if (rg >= 1.0) { Limiter = thr > 0.1; thr = 0; }
                double kick = kickTimer > 0 ? 2.0 : 1;
                driveF = c.M * c.Acc * env * thr * kick;
                // Engine braking off the throttle (stronger in low gears, high revs).
                if (thr < 0.05 && vx > 0.5 && !ctl.Handbrake && ShiftTimer <= 0)
                    driveF -= c.M * c.AccStock * 0.1 * Math.Min(1, PowerKnee / top) * (0.4 + 0.6 * Clamp(rg, 0, 1));
                // Throttle while rolling backwards: the brakes first.
                if (vx < -0.3 && ctl.Throttle > 0) driveF = 0;
            }

            // Brakes (oppose the wheel's roll).
            double brakeTotal = 0;
            if (!reversing) brakeTotal = c.M * c.Brake * ctl.Brake;
            if (vx < -0.3 && ctl.Throttle > 0) brakeTotal = c.M * c.Brake * ctl.Throttle;
            double bias = c.BrakeBias;
            double brakeF = brakeTotal * bias, brakeR = brakeTotal * (1 - bias);
            if (aids.BrakeAid && Math.Abs(ctl.Steer) > 0.25) { brakeR = Math.Min(brakeR, 0.7 * capR * LongGrip); }
            double dir = vx >= 0 ? 1 : -1;
            // Never brake through zero inside one sub-step.
            double stopCap = c.M * Math.Abs(vx) / h;
            brakeF = Math.Min(brakeF, stopCap); brakeR = Math.Min(brakeR, stopCap);

            // Longitudinal demand per axle (signed, + forward).
            double fxF = driveF * c.FrontDrive - dir * brakeF;
            double fxR = driveF * (1 - c.FrontDrive) - dir * brakeR;
            // Open diff: the inside wheel spins away some drive when the axle is cornering hard.
            double openLoss = 1 - (1 - c.Diff) * 0.3;
            if (driveF > 0)
            {
                double capDriveF = capF * LongGrip * (1 - (1 - c.Diff) * 0.3 * Math.Min(1, lastFrontLat));
                double capDriveR = capR * LongGrip * (1 - (1 - c.Diff) * 0.3 * Math.Min(1, lastRearLat));
                capDriveF = Math.Max(capDriveF, capF * LongGrip * openLoss);
                capDriveR = Math.Max(capDriveR, capR * LongGrip * openLoss * 0.9);
                // Traction control trims the throttle on the driven axles.
                TcActive = false;
                if (c.FrontDrive > 0 && fxF > aids.TcLimit * capDriveF) { fxF = aids.TcLimit * capDriveF; TcActive = true; }
                if (c.FrontDrive < 1 && fxR > aids.TcLimit * capDriveR) { fxR = aids.TcLimit * capDriveR; TcActive = true; }
            }
            else TcActive = false;
            AbsActive = false;
            if (aids.Abs && brakeTotal > 0)
            {
                if (Math.Abs(fxF) > 0.95 * capF * LongGrip && brakeF > 0) { fxF = Math.Sign(fxF) * 0.95 * capF * LongGrip; AbsActive = true; }
                if (Math.Abs(fxR) > 0.95 * capR * LongGrip && brakeR > 0 && !ctl.Handbrake) { fxR = Math.Sign(fxR) * 0.95 * capR * LongGrip; AbsActive = true; }
            }

            // Slip angles (low speed handled kinematically below).
            double vxe = Math.Max(Math.Abs(vx), 1.0);
            double aF = Math.Atan2(vy + c.A * r, vxe) - delta * (vx >= 0 ? 1 : -1);
            double aR = Math.Atan2(vy - c.B * r, vxe);
            FrontSlip = aF; RearSlip = aR;

            // Axle forces through the friction circle.
            double latF, latR;
            Resolve(ref fxF, capF * LongGrip, false, dir, out latF, out double uF, out double lockF, out _);
            Resolve(ref fxR, capR * LongGrip, ctl.Handbrake && speed > 0.5, dir, out latR, out double uR, out double lockR, out double spinR);
            double fyF = -capF * latF * Tyre(aF, c.BF, c.CF);
            double fyR = -capR * latR * Tyre(aR, c.BR, c.CR);
            FrontUsage = uF; RearUsage = uR; FrontLock = lockF; RearLock = lockR;
            WheelSpin = c.FrontDrive >= 1 ? Math.Max(0, uF - 1) : spinR;
            lastFrontLat = capF > 0 ? Math.Abs(fyF) / capF : 0;
            lastRearLat = capR > 0 ? Math.Abs(fyR) / capR : 0;

            double cd = Math.Cos(delta), sd = Math.Sin(delta);
            double fx = fxF * cd - fyF * sd + fxR;
            double fy = fxF * sd + fyF * cd + fyR;
            double mz = c.A * (fxF * sd + fyF * cd) - c.B * fyR;
            // Aero drag (sets the top speed with the engine) and rolling resistance.
            double drag = c.M * c.AccStock * LaunchScale * PowerKnee * 0.85 * (vx / c.VTopStock) * Math.Abs(vx / c.VTopStock);
            fx -= drag;
            if (Math.Abs(vx) > 0.05) fx -= Math.Sign(vx) * c.M * c.Rolling * Math.Min(1, Math.Abs(vx));
            // Locked diff resists rotation a little (entry understeer, straight-line stability).
            if (driveF > 0 && c.Diff > 0.5) mz -= (c.Diff - 0.5) * 0.25 * c.Iz * r;
            // Stability control: a correcting yaw past the band.
            EscActive = false;
            if (aids.EscBand < 10 && speed > 4 && Math.Abs(Beta) > aids.EscBand)
            {
                double over = Math.Abs(Beta) - aids.EscBand;
                mz += Math.Sign(Beta) * aids.EscGain * over * c.M * G * c.L * 0.6;
                // ...and it damps a yaw that's still winding the slide up.
                if (Math.Sign(r) == -Math.Sign(Beta)) mz -= r * c.Iz * aids.EscGain * 2.5;
                EscActive = true;
            }

            double ax = fx / c.M, ay = fy / c.M;
            LongAccelRaw = ax;
            LatAccel = ay;
            vx += (ax + r * vy) * h;
            vy += (ay - r * vx) * h;
            r += mz / c.Iz * h;

            // Low speed: blend toward rolling without slip (no tyre-model jitter near a stop).
            double sp = Math.Sqrt(vx * vx + vy * vy);
            double w = vx < 0 ? 0 : Clamp((sp - 1.5) / 3.0, 0, 1);
            if (w < 1)
            {
                double rk = vx * Math.Tan(delta) / c.L;
                double vyk = c.B * rk;
                r = rk + (r - rk) * w;
                vy = vyk + (vy - vyk) * w;
            }
            if (Math.Abs(vx) < 0.05 && Math.Abs(vy) < 0.3 && ctl.Throttle < 0.02 && !(reversing && ctl.Brake > 0.05)) { vx = 0; vy = 0; r = 0; }
            if (reversing) vx = Math.Max(vx, -c.Reverse);

            YawRate = r;
            s.Heading += r * h;
            var f2 = Vec2.Unit(s.Heading);
            var r2 = Vec2.Unit(s.Heading - Math.PI / 2);
            s.Velocity = f2 * (vx * P) + r2 * (-vy * P);
            s.Position += s.Velocity * h;
        }

        double LongAccelRaw;

        /// <summary>Clips an axle's longitudinal force to its grip and says how much lateral grip is left.</summary>
        static void Resolve(ref double fx, double cap, bool locked, double dir, out double lat, out double usage, out double lockAmt, out double spin)
        {
            lockAmt = 0; spin = 0;
            if (cap <= 0) { fx = 0; lat = 0; usage = 0; return; }
            if (locked)
            {
                fx = -dir * cap * 0.85;
                lat = 0.2;
                usage = 1.4;
                lockAmt = 1;
                return;
            }
            double u = Math.Abs(fx) / cap;
            usage = u;
            if (u <= 1) { lat = Math.Sqrt(Math.Max(0, 1 - 0.92 * u * u)); return; }
            bool braking = fx * dir < 0;
            fx = Math.Sign(fx) * cap * 0.88;
            if (braking) { lockAmt = 1; lat = 0.22; }
            else { spin = Math.Min(1, u - 1); lat = Clamp(0.3 / Math.Sqrt(u), 0.12, 0.3); }
        }

        static double Approach(double v, double target, double amount) => v < target ? Math.Min(target, v + amount) : Math.Max(target, v - amount);
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
