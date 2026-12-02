using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>How much the arcade model helps: steering calmed at speed, drift angle held, counter-steer caught.</summary>
    public enum DriveAssist { Off, Light, Full }

    /// <summary>
    /// Round 9: the player's arcade-racing handling (VehicleDynamics.StepPlayer uses it when the game sets
    /// VehicleDynamics.Arcade; traffic, patrols and ghosts keep the classic model).
    ///
    /// * Tighter grip off the drift, and speed-sensitive steering (calmer at the top end, scaled by the assist).
    /// * Drift initiation: the DRIFT button (handbrake) with some steering above ~30% speed, or a quick steering flick
    ///   (full one way then full the other inside 0.35 s) at speed. The car kicks out and keeps most of its speed.
    /// * Drift angle hold: throttle and steering into the slide keep the angle; the assist nudges it back into the
    ///   20-45 degree band. Counter-steer assist: past the band the nose is pulled back toward the direction of travel
    ///   (Full catches every slide, Light most, Off none - spin it and the drift ends).
    /// * NITRO meter 0..1: fills from drifting (more at a bigger angle), near misses, air time and the slipstream; held
    ///   NITRO spends it for +60% acceleration and +18% top speed.
    /// * Slipstream: tucked in behind a moving car (within ~33 m, about a lane width off its line, heading the same
    ///   way) builds to 1 for +6% top speed and +15% pull. <see cref="Sense"/> works it out, with the near misses,
    ///   from the street's vehicles after each step.
    /// Allocation-free per step.
    /// </summary>
    public sealed class ArcadeDrive
    {
        public DriveAssist Assist = DriveAssist.Light;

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
        /// <summary>Drifts started (handbrake or flick).</summary>
        public int DriftsStarted { get; private set; }
        public int Flicks { get; private set; }
        /// <summary>Total nitro gained from each source (for the HUD and tests).</summary>
        public double FromDrift, FromNearMiss, FromAir, FromSlipstream;

        public const double BoostAccel = 1.6, BoostTop = 1.18, BoostDrain = 0.3;
        public const double FillDrift = 0.13, FillNearMiss = 0.08, FillAir = 0.15, FillSlipstream = 0.04;
        public const double NearMissGap = 30, NearMissRelSpeed = 200;
        public const double SlipstreamRange = 420, SlipstreamLane = 28;

        double flickTimer, endTimer, driftDir;
        int heldSide;

        public void Reset()
        {
            Boosting = Drifting = false;
            SlipAngle = DriftTime = Slipstream = 0;
            flickTimer = endTimer = driftDir = 0;
            heldSide = 0;
            NearMissesNow = 0;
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

        void Fill(double amount) => Nitro = Math.Min(1, Nitro + amount);

        double SteerCalm => Assist == DriveAssist.Full ? 0.5 : Assist == DriveAssist.Light ? 0.6 : 0.72;
        double Grip(VehicleSpec spec) => Math.Min(spec.LateralRetention, Assist == DriveAssist.Off ? 0.52 : 0.46);
        /// <summary>The slide angle the assist holds the car under (radians).</summary>
        public double MaxSlip => Assist == DriveAssist.Full ? 0.72 : Assist == DriveAssist.Light ? 0.85 : 1.6;

        public VehicleState Step(VehicleState state, VehicleInput raw, VehicleSpec spec, double dt)
        {
            var s = state;
            var input = VehicleDynamics.Clamped(raw);
            double forward = s.ForwardSpeed;
            double sideways = s.SidewaysSpeed;
            double max = Math.Max(1, spec.MaxSpeed);

            Boosting = raw.Boost && Nitro > 0 && input.Brake < 0.5;
            if (Boosting) Nitro = Math.Max(0, Nitro - BoostDrain * dt);
            double top = spec.MaxSpeed * (Boosting ? BoostTop : 1) * (1 + 0.06 * Slipstream);
            double acc = spec.Acceleration * (Boosting ? BoostAccel : 1) * (1 + 0.15 * Slipstream);
            double throttle = Boosting ? Math.Max(input.Throttle, 1) : input.Throttle;

            // Pedals (as the classic model, with the boosted numbers; over the top speed it bleeds off, no wall).
            if (throttle > 0)
            {
                if (forward < 0) forward = Math.Min(0, forward + spec.BrakeForce * throttle * dt);
                else if (forward < top) forward = Math.Min(top, forward + acc * throttle * dt);
            }
            if (input.Brake > 0)
            {
                if (forward > VehicleDynamics.ReverseEngageSpeed) forward = Math.Max(0, forward - spec.BrakeForce * input.Brake * dt);
                else forward -= spec.Acceleration * 0.6 * input.Brake * dt;
            }
            if (throttle == 0 && input.Brake == 0) forward = VehicleDynamics.Approach(forward, 0, spec.RollingDrag * dt);
            if (forward > top) forward = VehicleDynamics.Approach(forward, top, 260 * dt);
            forward = Math.Max(forward, -spec.ReverseMaxSpeed);
            double frac = Math.Abs(forward) / max;

            // Flick: full one way, then full the other way within 0.35 s, at speed.
            flickTimer = Math.Max(0, flickTimer - dt);
            bool flick = false;
            if (Math.Abs(input.Steer) > 0.7)
            {
                int side = Math.Sign(input.Steer);
                if (flickTimer > 0 && side == -heldSide && frac > 0.45 && !Drifting) { flick = true; Flicks++; }
                heldSide = side;
                flickTimer = 0.35;
            }

            // Starting a drift.
            if (!Drifting && forward > 0 && ((input.Drift && frac > 0.3 && Math.Abs(input.Steer) > 0.2) || flick))
            {
                Drifting = true;
                DriftTime = 0;
                endTimer = 0;
                driftDir = Math.Sign(input.Steer);
                DriftsStarted++;
                // The tail steps out: a yaw kick into the turn.
                s.Heading -= driftDir * (flick ? 0.16 : 0.12);
            }

            // Steering: never on the spot (low-speed factor), calmer at the top end unless sliding.
            double lowFactor = Math.Min(1, Math.Abs(forward) / (max * 0.25));
            double high = Drifting ? 1 : 1 - (1 - SteerCalm) * Clamp01((frac - 0.35) / 0.65);
            double turn = spec.TurnRate * (Drifting ? spec.DriftTurnBoost : 1) * lowFactor * high;
            double direction = forward >= 0 ? 1 : -1;
            s.Heading -= input.Steer * turn * direction * dt;

            // Re-split the old velocity along the new heading.
            var world = state.Forward * forward + state.Right * sideways;
            double speedBefore = world.Length;
            s.Heading = VehicleDynamics.Normalized(s.Heading);
            forward = world.Dot(s.Forward);
            sideways = world.Dot(s.Right);

            double retention = Drifting ? spec.DriftLateralRetention : Grip(spec);
            sideways *= Math.Pow(retention, dt * 60);
            if (Drifting && input.Throttle > 0.2)
            {
                // Arcade drift: the slide scrubs only a little speed under power.
                double now = Math.Sqrt(forward * forward + sideways * sideways);
                double keep = Math.Max(now, speedBefore * (1 - 0.18 * dt));
                if (now > 1) { forward *= keep / now; sideways *= keep / now; }
            }

            SlipAngle = Math.Abs(forward) > 1 || Math.Abs(sideways) > 1 ? Math.Atan2(sideways, Math.Max(Math.Abs(forward), 1)) : 0;
            if (Drifting)
            {
                DriftTime += dt;
                double a = Math.Abs(SlipAngle);
                double sign = Math.Sign(SlipAngle);
                // Counter-steer assist: past the band, the nose comes back toward the direction of travel.
                if (Assist != DriveAssist.Off && a > MaxSlip)
                {
                    double back = (a - MaxSlip) * (Assist == DriveAssist.Full ? 1.0 : 0.7);
                    RotateVelocityFrame(ref s, ref forward, ref sideways, -sign * back);
                }
                // Angle hold: on the throttle, steering into the slide, a small angle grows back toward the band.
                if (Assist != DriveAssist.Off && input.Throttle > 0.3 && a < 0.35 && Math.Sign(input.Steer) == driftDir)
                {
                    double hold = (Assist == DriveAssist.Full ? 0.9 : 0.55) * dt;
                    RotateVelocityFrame(ref s, ref forward, ref sideways, -driftDir * hold);
                }
                SlipAngle = Math.Atan2(sideways, Math.Max(Math.Abs(forward), 1));
                a = Math.Abs(SlipAngle);
                // Nitro from the slide.
                double g = FillDrift * Clamp01(a / 0.6) * Clamp01(frac / 0.4) * dt;
                Fill(g);
                FromDrift += g;
                // Ending: straightened out, too slow, a real brake, or a spin with no assist.
                endTimer = a < 0.12 ? endTimer + dt : 0;
                if (endTimer > 0.25 || frac < 0.2 || (input.Brake > 0.5 && !input.Drift) || a > 1.75)
                {
                    Drifting = false;
                    DriftTime = 0;
                }
            }

            s.Velocity = s.Forward * forward + s.Right * sideways;
            s.Position += s.Velocity * dt;
            s.IsDrifting = Math.Abs(sideways) > VehicleDynamics.DriftThreshold && Math.Abs(forward) > spec.MaxSpeed * 0.2;
            if (s.IsDrifting) s.DriftScore += Math.Abs(sideways) * dt * 0.1;
            return s;
        }

        /// <summary>Turns the car's nose by `angle` (radians, + = left/counter-clockwise) keeping its world velocity.</summary>
        static void RotateVelocityFrame(ref VehicleState s, ref double forward, ref double sideways, double angle)
        {
            var world = s.Forward * forward + s.Right * sideways;
            s.Heading = VehicleDynamics.Normalized(s.Heading + angle);
            forward = world.Dot(s.Forward);
            sideways = world.Dot(s.Right);
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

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
