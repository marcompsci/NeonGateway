using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 driving previews (added to Shots.All): a brake-to-drift in four frames driven by the real model -
    /// the dab (nose down, brake lights, hot discs at night), the rear stepping out, held on the counter-steer with
    /// the throttle feathered (smoke), and the clean exit back on the gas. The car's slip angle, wheel angle and
    /// speed in each frame come from NeonCore.ArcadeDrive; it's posed on a long straight of Port Aurora with the
    /// direction of travel along the road (so buildings never cut through the slide). Dusk and night versions.
    /// </summary>
    public static class DriveShots10
    {
        public static void Add(List<Shots.Shot> list)
        {
            list.Add(Seq("drive10_brake_to_drift", 18.9f));
            list.Add(Seq("drive10_brake_to_drift_night", 22.2f));
        }

        struct Pose { public double Beta, Steer, Speed, Brake, Throttle; public bool Drifting; }

        /// <summary>The model's brake-to-drift on a Vesper (assist Light): dab, turn in, catch, feather, exit on the gas.</summary>
        static Pose[] Simulate(out int clean)
        {
            var spec = VehicleSpec.Vesper;
            var d = new ArcadeDrive { Assist = DriveAssist.Light, SetupOverride = HandlingSetup.Stock };
            var s = new VehicleState(Vec2.Zero, Math.PI / 2, Vec2.Unit(Math.PI / 2) * (spec.MaxSpeed * 0.7));
            const double dt = VehicleDynamics.FixedStep;
            for (int k = 0; k < 30; k++) s = d.Step(s, new VehicleInput(throttle: 0.5), spec, dt);
            var poses = new List<Pose>();
            bool caught = false;
            for (int k = 0; k < 200; k++)
            {
                double b = d.Core.Beta;
                VehicleInput i;
                if (k < 12) i = new VehicleInput(brake: 0.5, steer: 0.9);
                else if (k >= 120) i = new VehicleInput(throttle: 0.8, steer: Math.Max(-1, Math.Min(1, -b)));
                else if (!caught && Math.Abs(b) < 0.25) i = new VehicleInput(throttle: 0.6, steer: 0.9);
                else { caught = true; i = new VehicleInput(throttle: Math.Max(0, Math.Min(1, 0.62 + 2.2 * (0.45 - Math.Abs(b)))), steer: Math.Max(-1, Math.Min(1, -1.4 * b + 0.1))); }
                s = d.Step(s, i, spec, dt);
                poses.Add(new Pose { Beta = d.Core.Beta, Steer = d.Core.SteerAngle, Speed = s.Speed, Brake = i.Brake, Throttle = d.ThrottleUsed, Drifting = d.Drifting });
            }
            clean = d.CleanExits;
            return poses.ToArray();
        }

        /// <summary>The longest east-west run of road in Port Aurora (its middle and length in metres).</summary>
        static (Vector3 mid, float length) LongStraight()
        {
            var dist = District.PortAurora;
            int bestRow = 0, bestStart = 0, bestLen = 0;
            for (int r = 1; r < dist.Rows - 1; r++)
            {
                int run = 0;
                for (int c = 0; c < dist.Cols; c++)
                {
                    bool road = dist.Tile(new TileCoord(c, r)) == TileKind.Road;
                    run = road ? run + 1 : 0;
                    if (run > bestLen) { bestLen = run; bestRow = r; bestStart = c - run + 1; }
                }
            }
            var a = dist.RectOf(new TileCoord(bestStart, bestRow)).Center;
            var b = dist.RectOf(new TileCoord(bestStart + bestLen - 1, bestRow)).Center;
            var mid = Units.ToWorld(new Vec2((a.X + b.X) / 2, a.Y));
            return (mid, (float)(bestLen * dist.TileSize / DriveCore.P));
        }

        static Shots.Shot Seq(string name, float hour)
        {
            Func<int, (Vector3, Vector3, float)> frame = null;
            var shot = new Shots.Shot { Name = name, Hour = hour };
            shot.Build = (root, sky) =>
            {
                var poses = Simulate(out _);
                // Frames: the dab, rear stepping out, the held slide, the clean exit.
                int dab = 8, step = 0, held = 0, exit = 0;
                for (int k = 12; k < poses.Length; k++) if (Math.Abs(poses[k].Beta) > 0.25) { step = k; break; }
                double best = 0;
                for (int k = step; k < Math.Min(poses.Length, 120); k++) if (Math.Abs(poses[k].Beta) > best) { best = Math.Abs(poses[k].Beta); held = k; }
                for (int k = 120; k < poses.Length; k++) if (Math.Abs(poses[k].Beta) < 0.06) { exit = k; break; }
                if (step == 0) step = 30; if (held == 0) held = 60; if (exit == 0) exit = poses.Length - 1;
                var pick = new[] { dab, step, held, exit };
                var (mid, len) = LongStraight();
                var car = new VehicleView(Bootstrap.ModelFor(VehicleID.Vesper), new Color(0.85f, 0.12f, 0.2f), root);
                var smoke = new FxParticles(root, "DriveSmoke10", 220, Mats.Fx("fx.smoke10", new Color(0.86f, 0.86f, 0.9f, 1f), Textures.SoftDot(), 5), -0.3f, 1.2f, false);
                var glow = new BrakeGlow10(root);
                bool night = hour > 20f;
                float spacing = Mathf.Min(14f, len / 6f);
                frame = i =>
                {
                    var p = poses[pick[i]];
                    // Travel east along the road; the nose sits beta off it (beta + = travelling left of the nose).
                    var at = mid + new Vector3((i - 1.5f) * spacing, 0f, 0f);
                    float travelYaw = 90f;
                    float noseYaw = travelYaw + (float)(p.Beta * Mathf.Rad2Deg);
                    float steerIn = Mathf.Clamp((float)(-p.Steer / 0.56), -1f, 1f);
                    // A settled pose: a few poses in place so the body pitches / rolls like it would.
                    for (int k = 0; k < 6; k++) car.Pose(at, noseYaw, (float)(p.Speed * Units.Metre), steerIn, p.Brake > 0.05, night, 1f / 60f);
                    glow.Tick(night && i <= 1 ? car : null, i == 0 ? 0.55f : 0.35f);
                    // Camera: chase-side, on the outside of the slide, a touch high.
                    var right = Quaternion.Euler(0f, travelYaw, 0f) * Vector3.right;
                    var fwd = Quaternion.Euler(0f, travelYaw, 0f) * Vector3.forward;
                    var eye = at - fwd * 7.5f + right * (p.Beta > 0 ? 4.5f : -4.5f) + Vector3.up * 2.4f;
                    var cam = new GameObject("D10Cam").AddComponent<Camera>();
                    cam.transform.SetParent(root, false);
                    cam.enabled = false;
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at + Vector3.up * 0.6f - eye));
                    smoke.Tick(10f, cam);   // clear the last frame's smoke (it was posed elsewhere)
                    // Smoke from the rear tyres, trailing back along the line it came in on.
                    float density = Mathf.Clamp01((float)(Math.Abs(p.Beta) - 0.08) / 0.4f);
                    var back = Quaternion.Euler(0f, travelYaw, 0f) * Vector3.back;
                    var rng = new System.Random(10 + i);
                    for (int k = 0; k < (int)(90 * density); k++)
                    {
                        float t = k / 90f;
                        var q = at + back * (1.5f + t * 14f) + new Vector3(((float)rng.NextDouble() - 0.5f) * 1.5f, 0.25f + t * 0.9f, ((float)rng.NextDouble() - 0.5f) * 2.2f);
                        smoke.Emit(q, Vector3.up * 0.1f, 6f, 0.6f + t * 1.6f, 0.6f + t * 2.4f, new Color(0.9f, 0.9f, 0.93f, 0.48f * (1f - t * 0.6f)));
                    }
                    smoke.Tick(1f / 60f, cam);
                    return (eye, at + Vector3.up * 0.6f + fwd * 1.5f, 48f);
                };
                shot.Frames = pick.Length;
                sky.SetHour(hour);
                return (Vector3.zero, Vector3.forward, 50f);
            };
            shot.Frame = i =>
            {
                foreach (var c in Camera.allCameras) c.nearClipPlane = 0.05f;
                var v = frame(i);
                VehicleView.CameraPosition = v.Item1;
                return v;
            };
            return shot;
        }
    }
}
