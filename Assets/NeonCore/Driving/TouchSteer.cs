using System;

namespace NeonCore
{
    /// <summary>
    /// Round 11: the touch stick's steering, shaped for the round 10 chassis. The round-1 stick is "point where you want
    /// to go" (<see cref="StickDriver"/>: steer = heading error × gain): a thumb swung 90° asks for full lock at once and
    /// keeps asking until the nose is round, so the car's yaw overshoots - and the stick added a brake dab on sharp turns
    /// at speed, which in the round 10 model is exactly a brake-to-drift entry. With assist Off that spun the car.
    /// Here, per step and allocation-free:
    /// * a steering curve (gentle near centre, full at the rim) and a speed-sensitive cap and rate (full lock in ~0.15 s
    ///   at a crawl, ~0.4 s at top speed; returning to centre and counter-steering are always quick);
    /// * yaw damping: the thumb's "I'm nearly round, ease off" that a heading stick lacks;
    /// * the automatic brake dab becomes a lift (Off / Light) - a deliberate BRAKE press still brake-drifts;
    /// * an optional counter-steer aid (Settings › Driving) that steers into a slide, for Off.
    /// Off stays raw where it matters: no stability control, no traction control, the throttle is yours; spins come from
    /// what you do with the pedals, not from the stick. Pads (analog sticks) and tilt aren't shaped.
    /// </summary>
    public sealed class TouchSteer
    {
        /// <summary>The steering sent last step (-1..1).</summary>
        public double Out { get; private set; }
        /// <summary>The counter-steer the aid added last step (diagnostics).</summary>
        public double AidNow { get; private set; }
        public bool DabLifted { get; private set; }
        /// <summary>The corner-throttle cap applied last step (1 = none).</summary>
        public double ThrottleCap { get; private set; } = 1;

        public const double Curve = 1.3;
        /// <summary>Yaw damping: steer units per rad/s of yaw (full from 10 m/s).</summary>
        public static double DampGain = 0.36;
        /// <summary>Counter-steer aid gain (input units per radian of body slip).</summary>
        public const double AidGain = 1.5;

        public void Reset() { Out = 0; AidNow = 0; DabLifted = false; }

        /// <param name="playerBrake">The BRAKE button (or key / pad brake) is held - a brake from the stick otherwise.</param>
        /// <param name="featherAid">Settings › Driving's touch feather aid (on by default): it also eases the stick's
        /// throttle while it asks for a hard turn at speed, and holds the push to an angle-keeping part throttle once the
        /// rear is sliding - flooring a rear-driven car mid-corner is what spun it. Off = the push is the pedal, raw.</param>
        public VehicleInput Shape(VehicleInput vin, bool playerBrake, VehicleState car, VehicleSpec spec, ArcadeDrive model, DriveAssist assist, bool counterAid, double dt, bool featherAid = true)
        {
            double fwd = car.ForwardSpeed;
            double frac = Math.Max(0, fwd) / Math.Max(1, spec.MaxSpeed);
            double ms = Math.Max(0, fwd) / DriveCore.P;
            var core = model != null ? model.Core : null;
            double beta = core != null ? core.Beta : 0;
            double yaw = core != null ? core.YawRate : 0;
            DabLifted = false;
            AidNow = 0;

            // 1. The stick's automatic dab on a sharp turn at speed (brake 0.5, no gas, not the player's BRAKE): a lift.
            if (!playerBrake && assist != DriveAssist.Full && vin.Throttle <= 0 && Math.Abs(vin.Brake - 0.5) < 1e-9 && fwd > 0)
            {
                vin.Brake = 0;
                DabLifted = true;
            }

            bool reversing = fwd < -0.5 || (vin.Brake > 0 && vin.Throttle <= 0 && ms < 2);
            double raw = vin.Steer < -1 ? -1 : vin.Steer > 1 ? 1 : vin.Steer;
            if (reversing)
            {
                // Backing up: the stick's own mirrored steering, unshaped.
                Out = raw;
                return vin;
            }

            // 2. Curve, then yaw damping (+ steer = right = negative yaw), then the speed cap.
            double target = Math.Sign(raw) * Math.Pow(Math.Abs(raw), Curve);
            double damp = DampGain * Clamp01(ms / 10);
            target += damp * yaw;
            double cap = 1 - 0.35 * Clamp01((frac - 0.25) / 0.6);
            if (target > cap) target = cap; else if (target < -cap) target = -cap;

            // 3. Counter-steer aid: steer into the slide (Beta + = sliding left: the nose wants to go left of travel).
            if (counterAid && ms > 4 && Math.Abs(beta) > 0.06)
            {
                AidNow = -AidGain * beta;
                target += AidNow;
            }
            if (target > 1) target = 1; else if (target < -1) target = -1;

            // 4. Rate: winding lock on slows with speed; unwinding / crossing over (a counter-steer) stays quick.
            double windRate = 7.0 - 4.2 * Clamp01(frac / 0.8);
            bool unwinding = Math.Abs(target) < Math.Abs(Out) || Math.Sign(target) != Math.Sign(Out);
            double rate = unwinding ? 9.0 : windRate;
            double stepMax = rate * dt;
            double next = Out + Math.Max(-stepMax, Math.Min(stepMax, target - Out));
            Out = next;
            vin.Steer = next;

            // 5. Corner throttle (with the feather aid): part throttle while turning hard at speed; in a slide the push
            // holds the angle rather than growing it. Straight again, the push is the full pedal.
            ThrottleCap = 1;
            if (featherAid && vin.Throttle > 0 && !playerBrake)
            {
                double turn = Clamp01((Math.Abs(next) - 0.3) / 0.5) * Clamp01((ms - 6) / 10);
                double slide = Clamp01((Math.Abs(beta) - 0.12) / 0.33);
                ThrottleCap = Math.Min(1 - 0.5 * turn, 1 - 0.7 * slide);
                if (vin.Throttle > ThrottleCap) vin.Throttle = ThrottleCap;
            }
            return vin;
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }
}
