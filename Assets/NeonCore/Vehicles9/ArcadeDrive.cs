using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>How much the car helps. Off: raw. Light: ABS, mild traction control, a stability catch only at big
    /// angles. Full: ABS, traction and stability control, braking aid, steering help and auto-feathered throttle in a
    /// slide (it never spins).</summary>
    public enum DriveAssist { Off, Light, Full }

    /// <summary>How the current (or last) drift began.</summary>
    public enum DriftStart { None, Handbrake, Brake, Power, ClutchKick, Flick, Lift }

    /// <summary>
    /// The player's handling (VehicleDynamics.StepPlayer uses it when the game sets VehicleDynamics.Arcade; traffic,
    /// patrols, ghosts and the Swift-parity tests keep the classic model).
    ///
    /// Round 10: a real-feeling car on <see cref="DriveCore"/> (weight transfer, slip-angle tyres, friction circle,
    /// drivetrains, gearbox, engine braking, damage) tuned by the garage's <see cref="HandlingSetup"/>
    /// (<see cref="Handling.For"/> each step), with drifting as a skill:
    /// * starting one: a dab of brake while turning at speed (the weight goes forward and the rear steps out), the
    ///   handbrake (DRIFT) for hairpins, power-over on a rear-driven car, a clutch-kick (lift and re-floor the throttle
    ///   mid-corner), or a quick steering flick;
    /// * holding it: THE THROTTLE SETS THE ANGLE. Floor it and the rear keeps stepping out until it spins (assist Off),
    ///   feather it and the angle holds, lift and the car straightens; counter-steer catches it;
    /// * leaving it: straighten up back on the gas (not sliding into a wall, not spinning) for a CLEAN EXIT (bonus
    ///   nitro and drift points).
    /// Assists (<see cref="DriveAids"/>): Full feathers the throttle for you in a slide and never spins; Light is ABS
    /// and mild traction control; Off is raw. Manual gearbox: <see cref="ShiftUp"/> / <see cref="ShiftDown"/>.
    /// Still from round 9: the NITRO meter (drift, near misses, air, slipstream; held NITRO spends it) and the
    /// slipstream / near-miss <see cref="Sense"/>.
    /// AI racers can drive the same model: one ArcadeDrive per car (set <see cref="Vehicle"/> or
    /// <see cref="SetupOverride"/>), fed by <see cref="RacingLineDriver"/>. Allocation-free per step.
    /// </summary>
    public sealed class ArcadeDrive
    {
        public DriveAssist Assist = DriveAssist.Light;
        /// <summary>The chassis (gear, revs, tyre usage, weight transfer: the HUD, sound and effects read it).</summary>
        public readonly DriveCore Core = new DriveCore();
        /// <summary>The street vehicle being driven (City sets it before each step) - its model, damage and setup.</summary>
        public CityVehicle Vehicle;
        /// <summary>Tests and AI: use this setup instead of asking <see cref="Handling.For"/>.</summary>
        public HandlingSetup? SetupOverride;
        /// <summary>Tests: use this profile instead of the model's own.</summary>
        public CarProfile? ProfileOverride;
        /// <summary>Settings › Driving: steering sensitivity 0.5..2 (1 = normal).</summary>
        public double SteerSensitivity = 1;
        public bool ManualGearbox { get => Core.ManualGearbox; set => Core.ManualGearbox = value; }

        /// <summary>Boost meter 0..1.</summary>
        public double Nitro;
        public bool Boosting { get; private set; }
        public bool Drifting { get; private set; }
        /// <summary>Signed angle between the nose and the direction of travel (radians; + = sliding to the right).</summary>
        public double SlipAngle { get; private set; }
        /// <summary>Seconds into the current drift.</summary>
        public double DriftTime { get; private set; }
        /// <summary>0..1: how far into a slipstream.</summary>
        public double Slipstream { get; private set; }
        public int NearMisses { get; private set; }
        /// <summary>Near misses found by the last <see cref="Sense"/>.</summary>
        public int NearMissesNow { get; private set; }
        /// <summary>Drifts started (any way).</summary>
        public int DriftsStarted { get; private set; }
        public int Flicks { get; private set; }
        /// <summary>Total nitro gained from each source (for the HUD and tests).</summary>
        public double FromDrift, FromNearMiss, FromAir, FromSlipstream, FromCleanExit;

        // Round 10 drift read-outs.
        public DriftStart LastStart { get; private set; }
        public int BrakeDrifts { get; private set; }
        public int ClutchKicks { get; private set; }
        public int CleanExits { get; private set; }
        public int Spins { get; private set; }
        /// <summary>This step: a clean exit / a spin-out / the rear just let go (haptics, HUD).</summary>
        public bool CleanExitNow { get; private set; }
        public bool SpunOutNow { get; private set; }
        public bool TractionLostNow { get; private set; }
        /// <summary>Points of the drift in progress, and of the last finished one (with its clean-exit bonus).</summary>
        public double DriftPoints { get; private set; }
        public double LastDriftPoints { get; private set; }
        public double BestAngle { get; private set; }
        /// <summary>The throttle actually sent to the engine last step (after boost and the assist's feathering).</summary>
        public double ThrottleUsed { get; private set; }
        public double BrakeUsed { get; private set; }
        public Drivetrain DriveNow { get; private set; }

        public const double BoostAccel = 1.6, BoostTop = 1.18, BoostDrain = 0.3;
        public const double FillDrift = 0.13, FillNearMiss = 0.08, FillAir = 0.15, FillSlipstream = 0.04, FillCleanExit = 0.1;
        public const double NearMissGap = 30, NearMissRelSpeed = 200;
        public const double SlipstreamRange = 420, SlipstreamLane = 28;
        /// <summary>Body slip that counts as a drift (radians, ~9 degrees), and the spin-out angle.</summary>
        public const double DriftAngle = 0.16, SpinAngle = 1.75;
        /// <summary>A clean exit needs a drift at least this long (s) and this much throttle on the way out.</summary>
        public const double CleanMinTime = 0.8, CleanMinThrottle = 0.4;

        double flickTimer, endTimer, sinceBrake = 9, sinceHandbrake = 9, sinceKick = 9, liftTimer, exitThrottle, lastRearUsage;
        int heldSide, flickDir;
        bool dirty, lastWasFlick;
        VehicleState lastOut;
        bool haveLast;

        public void Reset()
        {
            Boosting = Drifting = false;
            SlipAngle = DriftTime = Slipstream = DriftPoints = 0;
            flickTimer = endTimer = liftTimer = exitThrottle = lastRearUsage = 0;
            sinceBrake = sinceHandbrake = sinceKick = 9;
            heldSide = flickDir = 0;
            dirty = lastWasFlick = false;
            haveLast = false;
            NearMissesNow = 0;
            CleanExitNow = SpunOutNow = TractionLostNow = false;
            Core.Reset();
            for (int i = 0; i < recent.Length; i++) recentTimer[i] = 0;
        }

        /// <summary>Air time (stunt jumps): fills the meter.</summary>
        public void AddAir(double seconds)
        {
            if (seconds <= 0) return;
            double g = FillAir * seconds;
            Fill(g);
            FromAir += g;
        }

        /// <summary>A wall or car hit: the slide is no longer clean, the yaw is knocked down.</summary>
        public void NotifyImpact() { dirty = true; Core.YawRate *= 0.4; }

        public void ShiftUp() => Core.RequestShift(1);
        public void ShiftDown() => Core.RequestShift(-1);

        void Fill(double amount) => Nitro = Math.Min(1, Nitro + amount);

        /// <summary>The slide angle the assist holds the car under (radians).</summary>
        public double MaxSlip => Assist == DriveAssist.Full ? 0.72 : Assist == DriveAssist.Light ? 0.85 : 1.6;

        public HandlingSetup SetupFor(VehicleSpec spec)
        {
            if (SetupOverride is HandlingSetup o) return o.Sane();
            if (Vehicle != null && Vehicle.Model == spec.Id)
            {
                var f = Handling.For;
                if (f != null) return f(Vehicle).Sane();
            }
            return HandlingSetup.Stock;
        }

        public CarProfile ProfileFor(VehicleSpec spec) => ProfileOverride ?? CarProfiles.For(spec.Id);

        public VehicleState Step(VehicleState state, VehicleInput raw, VehicleSpec spec, double dt)
        {
            var s = state;
            CleanExitNow = SpunOutNow = TractionLostNow = false;
            var input = VehicleDynamics.Clamped(raw);
            var prof = ProfileFor(spec);
            var set = SetupFor(spec);
            DriveNow = CarProfiles.DriveOf(prof, set);
            double damage = Vehicle != null && Vehicle.Model == spec.Id && spec.MaxIntegrity > 0 ? (double)Vehicle.Damage / spec.MaxIntegrity : 0;
            double max = Math.Max(1, spec.MaxSpeed);

            // Collisions happen after the step (City): a sudden change since our last output is a hit; a jump is a teleport.
            if (haveLast)
            {
                if ((s.Position - lastOut.Position).Length > 120 || Math.Abs(VehicleDynamics.Normalized(s.Heading - lastOut.Heading)) > 0.5) { Core.Reset(); Drifting = false; }
                else if ((s.Velocity - lastOut.Velocity).Length > 45) NotifyImpact();
            }

            Boosting = raw.Boost && Nitro > 0 && input.Brake < 0.5;
            if (Boosting) Nitro = Math.Max(0, Nitro - BoostDrain * dt / Math.Max(0.5, set.NitroTank));
            double topMul = (Boosting ? BoostTop : 1) * (1 + 0.06 * Slipstream);
            double accMul = (Boosting ? BoostAccel : 1) * (1 + 0.15 * Slipstream);
            double throttle = Boosting ? 1 : input.Throttle;
            double forward = s.ForwardSpeed;
            double frac = Math.Abs(forward) / max;

            // Input history: what started a slide.
            sinceBrake = input.Brake > 0.2 ? 0 : sinceBrake + dt;
            sinceHandbrake = input.Drift ? 0 : sinceHandbrake + dt;
            sinceKick += dt;
            // Clutch-kick: off the throttle briefly, then floored again, mid-corner at speed (not on a front-driver).
            if (throttle < 0.3) liftTimer += dt;
            else
            {
                if (throttle > 0.85 && liftTimer > 0.02 && liftTimer < 0.3 && Math.Abs(input.Steer) > 0.3 && frac > 0.3 && DriveNow != Drivetrain.Front)
                {
                    Core.ClutchKick();
                    sinceKick = 0;
                    ClutchKicks++;
                }
                liftTimer = 0;
            }
            // Flick: full one way, then full the other way within 0.35 s, at speed: the weight swings the tail out.
            flickTimer = Math.Max(0, flickTimer - dt);
            bool flick = false;
            if (Math.Abs(input.Steer) > 0.7)
            {
                int side = Math.Sign(input.Steer);
                if (flickTimer > 0 && side == -heldSide && frac > 0.45 && !Drifting)
                {
                    flick = true;
                    Flicks++;
                    flickDir = -side;   // steer right (+) = yaw clockwise (-)
                    Core.Flick(flickDir, 1.1 * Math.Min(1.4, 0.6 + frac));
                }
                heldSide = side;
                flickTimer = 0.35;
            }

            // Full assist: in a slide the throttle is feathered for you to hold a tidy angle.
            double beta = Core.Beta;
            if (Assist == DriveAssist.Full && throttle > 0.25 && Math.Abs(beta) > 0.12 && frac > 0.2)
            {
                double want = 0.42;
                throttle = Math.Min(throttle, Clamp01(0.5 + 2.2 * (want - Math.Abs(beta))) * 0.85 + 0.1);
            }
            ThrottleUsed = throttle;
            BrakeUsed = input.Brake;

            var ctl = new DriveControls { Throttle = throttle, Brake = input.Brake, Steer = input.Steer, Handbrake = input.Drift };
            double sens = SteerSensitivity * Clamp(spec.TurnRate / Math.Max(0.1, spec.Id.Spec().TurnRate), 0.8, 1.3);
            Core.Step(ref s, ctl, spec, prof, set, damage, DriveAids.For(Assist), sens, accMul, topMul, dt);

            // Traction lost: the rear just went past its grip (haptics).
            double ru = Core.RearUsage;
            if (ru > 1.02 && lastRearUsage <= 1.02 && frac > 0.15) TractionLostNow = true;
            lastRearUsage = ru;

            // The drift: detection, scoring, endings.
            beta = Core.Beta;
            SlipAngle = -beta;
            double a = Math.Abs(beta);
            forward = s.ForwardSpeed;
            frac = Math.Abs(forward) / max;
            if (!Drifting && forward > 0 && ((a > DriftAngle && frac > 0.22 && Math.Abs(Core.RearSlip) > 0.1) || flick))
            {
                Drifting = true;
                DriftTime = 0;
                DriftPoints = 0;
                BestAngle = 0;
                endTimer = 0;
                exitThrottle = throttle;
                dirty = false;
                lastWasFlick = flick;
                DriftsStarted++;
                LastStart = flick ? DriftStart.Flick : sinceHandbrake < 0.5 ? DriftStart.Handbrake : sinceKick < 0.5 ? DriftStart.ClutchKick
                          : sinceBrake < 0.7 ? DriftStart.Brake : throttle > 0.7 && DriveNow != Drivetrain.Front ? DriftStart.Power : DriftStart.Lift;
                if (LastStart == DriftStart.Brake) BrakeDrifts++;
            }
            if (Drifting)
            {
                DriftTime += dt;
                BestAngle = Math.Max(BestAngle, a);
                exitThrottle += (throttle - exitThrottle) * Math.Min(1, dt / 0.25);
                DriftPoints += Math.Min(a, 1.2) * Clamp01(frac / 0.3) * dt * 100;
                double g = FillDrift * Clamp01(a / 0.6) * Clamp01(frac / 0.4) * dt;
                Fill(g);
                FromDrift += g;
                endTimer = a < 0.1 ? endTimer + dt : 0;
                bool spun = a > SpinAngle || (a > 1.2 && frac < 0.25) || forward < 0;
                bool fizzled = lastWasFlick && DriftTime > 0.6 && BestAngle < DriftAngle;
                if (spun)
                {
                    Spins++;
                    SpunOutNow = true;
                    EndDrift(false);
                }
                else if (endTimer > 0.25 || frac < 0.12 || fizzled)
                {
                    bool clean = !fizzled && frac >= 0.12 && DriftTime >= CleanMinTime + 0.25 && exitThrottle >= CleanMinThrottle
                                 && BestAngle < 1.3 && !dirty && Math.Abs(input.Steer) < 0.6;
                    EndDrift(clean);
                }
            }

            s.IsDrifting = Math.Abs(s.SidewaysSpeed) > VehicleDynamics.DriftThreshold && Math.Abs(forward) > spec.MaxSpeed * 0.2;
            if (s.IsDrifting) s.DriftScore += Math.Abs(s.SidewaysSpeed) * dt * 0.1;
            lastOut = s;
            haveLast = true;
            return s;
        }

        void EndDrift(bool clean)
        {
            if (clean)
            {
                CleanExits++;
                CleanExitNow = true;
                Fill(FillCleanExit);
                FromCleanExit += FillCleanExit;
                DriftPoints *= 1.25;
            }
            LastDriftPoints = DriftPoints;
            Drifting = false;
            DriftTime = 0;
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

        // MARK: Near misses and the slipstream

        readonly int[] recent = new int[8];
        readonly double[] recentTimer = new double[8];

        /// <summary>After a step: near misses (each car counts once per 2 s) and the slipstream, from the street's vehicles.
        /// `mine` is the player's index in `vehicles`. No allocation.</summary>
        public void Sense(VehicleState me, VehicleSpec spec, IReadOnlyList<CityVehicle> vehicles, int mine, double dt)
        {
            NearMissesNow = 0;
            for (int i = 0; i < recentTimer.Length; i++) recentTimer[i] = Math.Max(0, recentTimer[i] - dt);
            double frac = me.ForwardSpeed / Math.Max(1, spec.MaxSpeed);
            double best = 0;
            var fwd = me.Forward;
            var right = me.Right;
            for (int i = 0; i < vehicles.Count; i++)
            {
                if (i == mine) continue;
                var v = vehicles[i];
                if (v.Retired) continue;
                var rel = v.State.Position - me.Position;
                double d = rel.Length;
                if (d > SlipstreamRange + 40) continue;
                double contact = (spec.Radius + v.Spec.Radius) / 2;
                // Near miss: close past at a good closing speed, without touching.
                double relSpeed = (me.Velocity - v.State.Velocity).Length;
                if (frac > 0.35 && relSpeed > NearMissRelSpeed && d > contact + 2 && d < contact + NearMissGap && !Recent(v.Id))
                {
                    Remember(v.Id);
                    NearMisses++;
                    NearMissesNow++;
                    Fill(FillNearMiss);
                    FromNearMiss += FillNearMiss;
                }
                // Slipstream: ahead, in line, heading the same way, moving.
                double along = rel.Dot(fwd), across = Math.Abs(rel.Dot(right));
                if (along > 40 && along < SlipstreamRange && across < SlipstreamLane && v.State.Speed > 150 && frac > 0.3
                    && Math.Abs(VehicleDynamics.Normalized(v.State.Heading - me.Heading)) < 0.35)
                {
                    double k = 1 - along / SlipstreamRange;
                    best = Math.Max(best, 0.4 + 0.6 * k);
                }
            }
            Slipstream = best > Slipstream ? Math.Min(best, Slipstream + dt * 0.8) : Math.Max(best, Slipstream - dt * 2);
            if (Slipstream > 0.5)
            {
                double g = FillSlipstream * dt;
                Fill(g);
                FromSlipstream += g;
            }
        }

        bool Recent(int id)
        {
            for (int i = 0; i < recent.Length; i++) if (recentTimer[i] > 0 && recent[i] == id) return true;
            return false;
        }

        void Remember(int id)
        {
            int slot = 0;
            for (int i = 1; i < recent.Length; i++) if (recentTimer[i] < recentTimer[slot]) slot = i;
            recent[slot] = id;
            recentTimer[slot] = 2;
        }
    }
}
