using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>One step of an AI driver's hands and feet (the same controls a player has).</summary>
    public struct DriveCommand
    {
        /// <summary>-1 (left) .. 1 (right).</summary>
        public double Steer;
        public double Throttle, Brake;
        public bool Handbrake;
        public bool Nitro;

        public VehicleInput ToInput() => new VehicleInput(throttle: Throttle, brake: Brake, steer: Steer, drift: Handbrake, boost: Nitro);
    }

    /// <summary>
    /// Round 10 AI input API: drives a car along a racing line through the SAME model the player uses
    /// (<see cref="ArcadeDrive"/> on <see cref="DriveCore"/>), so AI cars brake, slide and get knocked about by the same
    /// rules - no rubber grip. Usage (the race agent): one ArcadeDrive + one RacingLineDriver per AI car;
    /// each fixed step <c>state = driver.StepCar(state, model, spec, dt)</c> (or <c>Drive(...)</c> for just the
    /// command). The line is a list of sim points (12.8 per metre) through the middle of the racing line.
    /// Speed planning: the corner speed at each point from the line's curvature and the car's grip
    /// (<see cref="Pace"/> of the limit), braked for in advance; steering is pure pursuit with a speed-scaled
    /// look-ahead and a counter-steer catch; the throttle is feathered when the tail steps out. Allocation-free.
    /// </summary>
    public sealed class RacingLineDriver
    {
        readonly IReadOnlyList<Vec2> line;
        public readonly bool Loop;
        /// <summary>Share of the car's grip the driver dares to use (0.6 cautious .. 1.0 on the limit).</summary>
        public double Pace = 0.88;
        /// <summary>0..1: how late and hard it brakes (1 = right on the limit).</summary>
        public double Skill = 0.8;
        /// <summary>Allowed to use nitro on straights.</summary>
        public bool UseNitro;
        /// <summary>Index of the line point the car is nearest to (progress), and laps completed on a loop.</summary>
        public int Index { get; private set; }
        public int Laps { get; private set; }
        /// <summary>Round 11: drive this far to the left (+) or right (-) of the line, in points - a racer holding its grid
        /// lane off the start, or moving over to pass a slower car. The speed plan still uses the line's own curvature.</summary>
        public double Offset;
        public bool Finished => !Loop && Index >= line.Count - 2;

        public RacingLineDriver(IReadOnlyList<Vec2> line, bool loop)
        {
            if (line == null || line.Count < 3) throw new ArgumentException("a racing line needs at least 3 points");
            this.line = line;
            Loop = loop;
        }

        Vec2 At(int i)
        {
            int n = line.Count;
            if (Loop) { i %= n; if (i < 0) i += n; return line[i]; }
            return line[Math.Max(0, Math.Min(n - 1, i))];
        }

        /// <summary>Curvature (1/points) at point i from its neighbours.</summary>
        double Curvature(int i)
        {
            var a = At(i - 1); var b = At(i); var c = At(i + 1);
            double ab = (b - a).Length, bc = (c - b).Length, ca = (a - c).Length;
            double cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            double den = ab * bc * ca;
            return den < 1e-6 ? 0 : 2 * Math.Abs(cross) / den;
        }

        /// <summary>The command for this step (doesn't move the car).</summary>
        public DriveCommand Drive(VehicleState car, ArcadeDrive model, VehicleSpec spec, double dt)
        {
            // Progress: walk forward while the next point is closer.
            int n = line.Count;
            for (int guard = 0; guard < n; guard++)
            {
                int next = Index + 1;
                if (!Loop && next >= n) break;
                if ((At(next) - car.Position).Length <= (At(Index) - car.Position).Length + 1e-9) { Index = next; if (Loop && Index >= n) { Index -= n; Laps++; } }
                else break;
            }
            // Round 11: forward speed (rolling backwards is not "too fast": braking there only reversed harder).
            double speed = Math.Max(0, car.ForwardSpeed);    // points/s
            double v = speed / DriveCore.P;                   // m/s
            // Look-ahead target for steering.
            double look = (6 + 0.45 * v) * DriveCore.P;
            int ti = Index;
            double acc = 0;
            for (int k = 0; k < n && acc < look; k++) { acc += (At(ti + 1) - At(ti)).Length; ti++; }
            var target = At(ti);
            if (Offset != 0)
            {
                var seg = At(ti + 1) - At(ti - 1);
                double sl = seg.Length;
                if (sl > 1e-6) target = target + new Vec2(-seg.Y / sl, seg.X / sl) * Offset;
            }
            var to = target - car.Position;
            double want = Math.Atan2(to.Y, to.X);
            double err = VehicleDynamics.Normalized(want - car.Heading);
            // Pure pursuit on the heading error, plus a catch for the slide (steer toward travel).
            double steer = -err * 2.2 - model.Core.Beta * 1.2;
            steer = Math.Max(-1, Math.Min(1, steer));

            // Speed planning: the slowest required speed among upcoming corners, braking at the car's limit.
            double mu = DriveCore.MuFromSpec(spec) * model.SetupFor(spec).Grip;
            double aLat = DriveCore.WorldG * mu * Pace;
            double aBrake = DriveCore.WorldG * mu * DriveCore.LongGrip * (0.55 + 0.35 * Skill);
            double vMax = spec.MaxSpeed / DriveCore.P * 1.2;
            double need = vMax;
            double dist = 0;
            int pi = Index;
            double horizon = (v * v) / (2 * aBrake) * DriveCore.P + 40 * DriveCore.P;
            for (int k = 0; k < n && dist < horizon; k++)
            {
                double kappa = Curvature(pi) * DriveCore.P;   // 1/m
                double vc = kappa > 1e-4 ? Math.Sqrt(aLat / kappa) : vMax;
                double reach = Math.Sqrt(vc * vc + 2 * aBrake * dist / DriveCore.P);
                if (reach < need) need = reach;
                dist += (At(pi + 1) - At(pi)).Length;
                pi++;
                if (!Loop && pi >= n - 1) { need = Math.Min(need, Math.Sqrt(2 * aBrake * dist / DriveCore.P)); break; }
            }
            var cmd = new DriveCommand { Steer = steer };
            double over = v - need;
            if (over > 0.5) { cmd.Brake = Math.Min(1, over / 6); cmd.Throttle = 0; }
            else
            {
                cmd.Throttle = Math.Min(1, Math.Max(0.15, (need - v) / 4 + 0.35));
                // Feather when the tail steps out; lift if it keeps going.
                double slide = Math.Abs(model.Core.Beta);
                if (slide > 0.2) cmd.Throttle *= Math.Max(0.2, 1 - (slide - 0.2) * 2.5);
                cmd.Nitro = UseNitro && model.Nitro > 0.2 && Math.Abs(err) < 0.08 && need > v + 8;
            }
            return cmd;
        }

        /// <summary>Command + one step of the model.</summary>
        public VehicleState StepCar(VehicleState car, ArcadeDrive model, VehicleSpec spec, double dt) =>
            model.Step(car, Drive(car, model, spec, dt).ToInput(), spec, dt);
    }
}
