using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 10: how an NPC racer's car moves. It is the SAME arcade model the player drives (ArcadeDrive: grip, drift,
    /// nitro, slipstream, near misses) with the same wall collisions and hull damage, so AI cars brake, slide, get shoved
    /// and get wrecked exactly like the player's. This adapter is the one place to swap in the driving agent's reworked
    /// model when its AI input API lands (set <see cref="Model"/>); until then it wraps the round 9 ArcadeDrive.
    /// </summary>
    public sealed class RaceCarPhysics
    {
        /// <summary>Optional replacement for the step (state, input, spec, dt) → state, e.g. the round 10 driving model's
        /// AI entry point. Null = this car's own ArcadeDrive.</summary>
        public static Func<ArcadeDrive, VehicleState, VehicleInput, VehicleSpec, double, VehicleState> Model;

        public readonly ArcadeDrive Drive = new ArcadeDrive { Assist = DriveAssist.Light };
        /// <summary>Hard hits this race (walls and cars).</summary>
        public int Hits;
        public double LastImpact;
        /// <summary>Diagnostics: the state after the drive model, before walls.</summary>
        public VehicleState AfterDrive;
        double hitCooldown;

        /// <summary>A racer's tuned setup (grip and power with their upgrade levels; the garage rules' ranges).</summary>
        public void TuneFor(RacerProfile r)
        {
            var set = HandlingSetup.Stock;
            if (r != null)
            {
                double k = r.Skill;
                set.Power = 1 + 0.25 * k;
                set.Grip = 1 + 0.12 * k;
                set.Brakes = 1 + 0.2 * k;
                set.Tyres = k > 0.6 ? TyreCompound.SemiSlick : k > 0.35 ? TyreCompound.Sport : TyreCompound.Street;
            }
            Drive.SetupOverride = set;
        }

        public void Reset()
        {
            Drive.Reset();
            Drive.Nitro = 0.35;
            Hits = 0;
            LastImpact = 0;
            hitCooldown = 0;
        }

        /// <summary>One fixed step of `car`: drive model, walls, damage. Allocation-free.</summary>
        public void Step(CityVehicle car, VehicleInput input, District d, Weather weather, double dt)
        {
            var spec = weather.Adjusted(car.Spec);
            Drive.Vehicle = car;
            var m = Model;
            car.State = m != null ? m(Drive, car.State, input, spec, dt) : Drive.Step(car.State, input, spec, dt);
            AfterDrive = car.State;
            var contact = Collision.Resolve(car.State, car.Spec.Radius, d.SolidsNear(car.State.Position, car.Spec.Radius));
            car.State = contact.State;
            hitCooldown -= dt;
            LastImpact = contact.ImpactSpeed;
            if (contact.ImpactSpeed > 90 && hitCooldown <= 0)
            {
                hitCooldown = 0.3;
                Hits++;
                if (contact.ImpactSpeed > City.HardHitSpeed) car.Damage += 1;
            }
        }

        /// <summary>Car-to-car contact between two racers (both are shoved; a hard knock costs both a hull point).</summary>
        public static double Bump(CityVehicle a, CityVehicle b)
        {
            if (a.Retired || b.Retired) return 0;
            double r = (a.Spec.Radius + b.Spec.Radius) / 2;
            if ((a.State.Position - b.State.Position).Length > r * 1.05) return 0;
            double impact = Collision.Separate(ref a.State, ref b.State, r);
            if (impact > City.HardHitSpeed) { a.Damage += 1; b.Damage += 1; }
            return impact;
        }
    }

    /// <summary>
    /// Drag racing's shift judge. With the round 10 driving model (a real gearbox in manual mode) it reads the engine's
    /// revs and only judges the shift (<see cref="Sync"/>, then <see cref="Up"/> and the model's own ShiftUp); without
    /// one it is a five-gear overlay that caps speed per gear. Perfect shifts (the green band) give a short pull, early
    /// shifts bog, sitting on the limiter wastes time. Launch: on the throttle within 0.25 s of GREEN is a perfect launch.
    /// Same rules for the player (SHIFT button) and the AI (shifts by skill).
    /// </summary>
    public sealed class DragBox
    {
        /// <summary>Top of each overlay gear as a fraction of the car's top speed.</summary>
        public static readonly double[] GearTop = { 0.27, 0.46, 0.64, 0.82, 1.0 };
        public const double PerfectLow = 0.86, PerfectHigh = 0.97, GoodLow = 0.72;
        public enum Shift { None, Perfect, Good, Early, Late, Launch }

        public int Gear { get; private set; }
        public int Gears { get; private set; } = GearTop.Length;
        /// <summary>0 (bottom of the gear) .. 1 (limiter).</summary>
        public double Rpm { get; private set; }
        public Shift Last { get; private set; }
        public bool External { get; private set; }
        public int Perfects, Goods, Earlies, Lates;
        double pull, bog, limiter;
        public bool OnLimiter => Rpm >= 0.995;

        public void Reset() { Gear = 0; Rpm = 0; Last = Shift.None; pull = bog = limiter = 0; Perfects = Goods = Earlies = Lates = 0; External = false; Gears = GearTop.Length; }

        static double Low(int g) => g == 0 ? 0 : GearTop[g - 1] * 0.62;

        public void UpdateRpm(double speedFrac)
        {
            if (External) return;
            double lo = Low(Gear), hi = GearTop[Gear];
            Rpm = Math.Max(0, Math.Min(1, (speedFrac - lo) / Math.Max(0.01, hi - lo)));
        }

        /// <summary>Reads a real gearbox (the driving model's core): gear and revs.</summary>
        public void Sync(DriveCore core, double dt)
        {
            External = true;
            Gears = Math.Max(2, core.Gears);
            Gear = Math.Max(0, core.Gear - 1);
            Rpm = core.RpmFraction;
            limiter = core.Limiter ? limiter + dt : 0;
        }

        /// <summary>Launch at GREEN: `reaction` = seconds from green to full throttle.</summary>
        public void Launch(double reaction)
        {
            if (reaction <= 0.25) { pull = 0.9; Last = Shift.Launch; }
        }

        public bool CanShift => Gear < Gears - 1;

        /// <summary>Up a gear (the SHIFT button). Returns what kind of shift it was (the caller also shifts a real gearbox).</summary>
        public Shift Up()
        {
            if (!CanShift) return Shift.None;
            var kind = Rpm >= PerfectLow && Rpm <= PerfectHigh ? Shift.Perfect : Rpm > PerfectHigh ? (limiter > 0.25 ? Shift.Late : Shift.Good)
                : Rpm >= GoodLow ? Shift.Good : Shift.Early;
            if (!External) Gear++;
            limiter = 0;
            switch (kind)
            {
                case Shift.Perfect: pull = 1.2; Perfects++; break;
                case Shift.Good: Goods++; break;
                case Shift.Early: bog = 0.8; Earlies++; break;
                case Shift.Late: Lates++; break;
            }
            Last = kind;
            return kind;
        }

        /// <summary>After the car's own step: the shift's pull or bog (and, as an overlay, the gear's speed cap).</summary>
        public void Apply(ref VehicleState s, VehicleSpec spec, double throttle, double dt)
        {
            double max = Math.Max(1, spec.MaxSpeed);
            double fwd = s.ForwardSpeed;
            UpdateRpm(fwd / max);
            double add = 0;
            if (throttle > 0.3)
            {
                if (pull > 0) add += spec.Acceleration * 0.3 * dt;
                if (bog > 0) add -= spec.Acceleration * 0.35 * dt;
            }
            pull = Math.Max(0, pull - dt);
            bog = Math.Max(0, bog - dt);
            double target = fwd + add;
            if (!External)
            {
                double cap = GearTop[Gear] * max;
                if (target > cap) { target = cap; limiter += dt; } else limiter = 0;
            }
            if (Math.Abs(target - fwd) > 1e-9) s.Velocity = s.Velocity + s.Forward * (target - fwd);
        }

        /// <summary>The AI's shift point for a skill (0..1) and a jitter (-1..1): good drivers shift in the green band.</summary>
        public static double AiShiftAt(double skill, double jitter) => Math.Min(0.985, 0.915 + jitter * (0.03 + (1 - skill) * 0.14));
    }

    /// <summary>
    /// Drift battles: points while sliding, more for a bigger angle (up to ~50°), more speed, and holding the line near the
    /// route's centre; a combo multiplier grows through a linked slide and is banked when the drift ends, lost on a hard
    /// hit. Same judge for the player and the AI.
    /// </summary>
    public sealed class DriftJudge
    {
        public double Score { get; private set; }
        /// <summary>The slide being scored now (not yet banked).</summary>
        public double Pending { get; private set; }
        public double Combo { get; private set; } = 1;
        public double BestChain { get; private set; }
        public int Chains { get; private set; }
        double straight;

        public void Reset() { Score = Pending = 0; Combo = 1; BestChain = 0; Chains = 0; straight = 0; }

        /// <summary>One step. `angle` radians (absolute slide angle), `speedFrac` 0..1, `lateral` metres off the line,
        /// `hit` = a hard knock this step.</summary>
        public void Step(double angle, double speedFrac, double lateralPoints, bool hit, double dt)
        {
            angle = Math.Abs(angle);
            if (hit && Pending > 0) { Pending = 0; Combo = 1; straight = 0; return; }
            bool sliding = angle > 0.18 && speedFrac > 0.22;
            if (sliding)
            {
                straight = 0;
                double a = Math.Min(angle, 0.9) / 0.9;
                double line = Math.Max(0.4, 1 - Math.Abs(lateralPoints) / 260);
                Pending += 100 * a * (0.4 + speedFrac) * line * Combo * dt;
                Combo = Math.Min(5, Combo + dt * 0.35);
            }
            else if (Pending > 0)
            {
                straight += dt;
                if (straight > 0.9) Bank();
            }
        }

        public void Bank()
        {
            if (Pending <= 0) return;
            Score += Pending;
            BestChain = Math.Max(BestChain, Pending);
            Chains++;
            Pending = 0;
            Combo = 1;
            straight = 0;
        }

        public long Total => (long)Math.Round(Score + Pending);
    }
}
