using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 4 preview sequences (NGBuild.RenderShots through Shots): a still can't show motion, so
    /// each of these steps a little scene at 60 Hz and tiles 12 frames into one contact sheet
    /// (Logs/shots/anim_*.png): walk to sprint, stopping and turning, getting into and out of a
    /// car, a near-miss dodge, a punch combo with a fall and getting up, a car braking and
    /// cornering (body dive and roll, the driver), and a bike leaning through a turn.
    /// </summary>
    public static class AnimSequences
    {
        const int Cols = 4, TileW = 480, TileH = 360;
        const float Step = 1f / 60f;

        public static void Add(List<Shots.Shot> list)
        {
            list.Add(Seq("anim_walk_run", 16.5f, WalkRun));
            list.Add(Seq("anim_stop_turn", 16.5f, StopTurn));
            list.Add(Seq("anim_car_entry", 15.5f, root => CarInOut(root, true)));
            list.Add(Seq("anim_car_exit", 15.5f, root => CarInOut(root, false)));
            list.Add(Seq("anim_dodge", 15f, Dodge));
            list.Add(Seq("anim_punch_fall", 16f, PunchFall));
            list.Add(Seq("anim_car_corner", 15f, CarCorner));
            list.Add(Seq("anim_bike_lean", 15f, BikeLean));
        }

        /// <summary>Builds a sequence shot: `setup` makes the scene and returns frame callbacks.</summary>
        static Shots.Shot Seq(string name, float hour, Func<Transform, Func<int, (Vector3, Vector3, float)>> setup)
        {
            var shot = new Shots.Shot { Name = name, Hour = hour, Frames = 12 };
            shot.Build = (root, sky) =>
            {
                shot.Frame = setup(root);
                return shot.Frame(-1);
            };
            return shot;
        }

        /// <summary>Renders every frame of a sequence into one sheet (Cols x rows tiles).</summary>
        public static byte[] Sheet(Shots.Shot shot, Camera cam, Atmosphere sky)
        {
            int rows = (shot.Frames + Cols - 1) / Cols;
            var sheet = new Texture2D(Cols * TileW, rows * TileH, TextureFormat.RGB24, false);
            var rt = new RenderTexture(TileW, TileH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tile = new Texture2D(TileW, TileH, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            for (int i = 0; i < shot.Frames; i++)
            {
                var (eye, at, fov) = shot.Frame(i);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                cam.fieldOfView = fov;
                // Outside play mode skinned meshes only re-skin when told to.
                foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
                    smr.forceMatrixRecalculationPerRender = true;
                sky.UpdateLamps(eye);
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                tile.ReadPixels(new Rect(0, 0, TileW, TileH), 0, 0);
                tile.Apply();
                int col = i % Cols, row = rows - 1 - i / Cols;
                var px = tile.GetPixels();
                // A thin frame line between tiles.
                for (int y = 0; y < TileH; y++) { px[y * TileW] = Color.black; px[y * TileW + TileW - 1] = Color.black; }
                for (int x = 0; x < TileW; x++) { px[x] = Color.black; px[(TileH - 1) * TileW + x] = Color.black; }
                sheet.SetPixels(col * TileW, row * TileH, TileW, TileH, px);
            }
            RenderTexture.active = null;
            cam.targetTexture = null;
            sheet.Apply();
            return sheet.EncodeToPNG();
        }

        static float G(Vector3 p) => Shots.GroundAt(p);

        static void Run(ref float t, float until, Action<float> step)
        {
            while (t < until - 1e-4f) { step(Step); t += Step; }
        }

        // ------------------------------------------------------------ walk -> jog -> run -> sprint

        static Func<int, (Vector3, Vector3, float)> WalkRun(Transform root)
        {
            var body = new HumanView(HumanLook.Player(), root, true);
            var start = new Vector3(22f, 0f, 107.5f);
            float x = 0f, v = 0f, t = 0f;
            float[] times = { 0.3f, 0.65f, 1.0f, 1.35f, 1.7f, 2.05f, 2.4f, 2.75f, 3.1f, 3.45f, 3.8f, 4.15f };
            void Tick(float dt)
            {
                // 0 -> 1.4 walk -> 3.2 jog -> 6.5 run -> 9.5 sprint.
                float want = t < 0.8f ? 1.4f : t < 1.7f ? 3.2f : t < 2.7f ? 6.5f : 9.5f;
                v = Mathf.MoveTowards(v, want, dt * 6f);
                x += v * dt;
                var p = start + new Vector3(x, 0f, 0f);
                p.y = G(p);
                body.Pose(p, 90f, v, v > 2.6f ? HumanMotion.Run : v > 0.2f ? HumanMotion.Walk : HumanMotion.Stand, dt);
            }
            return i =>
            {
                if (i >= 0) Run(ref t, times[i], Tick); else Tick(Step);
                var at = body.DrawnPosition + Vector3.up * 0.95f;
                return (at + new Vector3(-0.6f, 0.25f, 4.4f), at, 40f);
            };
        }

        // ------------------------------------------------------------ run, stop, turn on the spot

        static Func<int, (Vector3, Vector3, float)> StopTurn(Transform root)
        {
            var body = new HumanView(HumanLook.Random(77003), root, true);
            var p = new Vector3(24f, 0f, 107.5f);
            float v = 6.5f, yaw = 90f, t = 0f;
            float[] times = { 0.05f, 0.15f, 0.25f, 0.35f, 0.45f, 0.6f, 0.8f, 1.0f, 1.15f, 1.3f, 1.5f, 1.9f };
            void Tick(float dt)
            {
                // Running, a hard stop (as the sim decelerates on foot), then a 150-degree turn on the spot.
                if (t > 0.1f) v = Mathf.MoveTowards(v, 0f, dt * 18f);
                if (t > 0.75f) yaw = Mathf.MoveTowards(yaw, 90f + 150f, dt * 340f);
                p += Quaternion.Euler(0f, 90f, 0f) * Vector3.forward * v * dt;
                p.y = G(p);
                body.Pose(p, yaw, v, v > 2.6f ? HumanMotion.Run : v > 0.2f ? HumanMotion.Walk : HumanMotion.Stand, dt);
            }
            Run(ref t, 0f, Tick);
            for (int k = 0; k < 40; k++) { body.Pose(p - new Vector3(v * Step * (40 - k), 0f, 0f), 90f, v, HumanMotion.Run, Step); }
            return i =>
            {
                if (i >= 0) Run(ref t, times[i], Tick); else Tick(Step);
                var at = body.DrawnPosition + Vector3.up * 0.9f;
                return (at + new Vector3(0.9f, 0.3f, 3.8f), at, 42f);
            };
        }

        // ------------------------------------------------------------ getting into / out of a car

        static Func<int, (Vector3, Vector3, float)> CarInOut(Transform root, bool enter)
        {
            var car = new VehicleView("kestrel", new Color(0.55f, 0.04f, 0.08f), root);
            var carPos = new Vector3(46f, 0f, 118f);
            car.Pose(carPos, 90f, 0f, 0f, false, false, Step);
            car.Pose(carPos, 90f, 0f, 0f, false, false, Step);
            var body = new HumanView(HumanLook.Player(), root, true);
            var tr = new VehicleTransition();
            float t = 0f;
            var foot = car.Root.transform.TransformPoint(new Vector3(-3.0f, 0f, -1.6f));
            foot.y = G(foot);
            if (enter)
            {
                for (int k = 0; k < 20; k++) body.Pose(foot, 40f, 0f, HumanMotion.Stand, Step);
                tr.BeginEnter(car, foot, 40f);
            }
            else
            {
                for (int k = 0; k < 20; k++)
                {
                    body.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                    body.SetVehicle(car, 0f, 0f);
                    body.Pose(car.SeatWorld, 90f, 0f, HumanMotion.Sit, Step);
                }
                tr.BeginExit(car, foot, 250f);
            }
            float total = tr.Remaining + 0.3f;
            void Tick(float dt)
            {
                car.Pose(carPos, 90f, 0f, 0f, false, false, dt);
                if (tr.Active && tr.Pose(body, dt, out _)) return;
                body.Controls = HumanControls.None;
                if (enter)
                {
                    body.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                    body.SetVehicle(car, 0f, 0f);
                    body.Pose(car.SeatWorld, 90f, 0f, HumanMotion.Sit, dt);
                }
                else { body.Tilt = Quaternion.identity; body.Pose(foot, 250f, 0f, HumanMotion.Stand, dt); }
            }
            // The car's driver door is on its left (-x): look from that side, front three-quarter.
            var eye = car.Root.transform.TransformPoint(new Vector3(-5.2f, 2.0f, 2.6f));
            var look = car.Root.transform.TransformPoint(new Vector3(-0.9f, 0.85f, -0.4f));
            return i =>
            {
                if (i >= 0) Run(ref t, total * (i + 1) / 12f, Tick); else Tick(Step);
                return (eye, look, 40f);
            };
        }

        // ------------------------------------------------------------ a near miss

        static Func<int, (Vector3, Vector3, float)> Dodge(Transform root)
        {
            var crowd = new CrowdDirector();
            var person = new HumanView(HumanLook.Random(51511), root, false);
            var car = new VehicleView("meridian", new Color(0.1f, 0.2f, 0.42f), root);
            var cars = new List<(Vector3, Vector3)>();
            // The person crosses the road; the car comes along it and only just misses.
            var p0 = new Vector3(52f, 0f, 116.4f);
            var c0 = new Vector3(30f, 0f, 117.8f);
            float t = 0f;
            var pos = p0;
            void Tick(float dt)
            {
                var carPos = c0 + new Vector3(12f * t, 0f, 0f);
                car.Pose(carPos, 90f, 12f, 0f, false, false, dt);
                pos += new Vector3(0f, 0f, 1.3f * dt);
                pos.y = G(pos);
                cars.Clear(); cars.Add((carPos, new Vector3(12f, 0f, 0f)));
                crowd.Begin(new Vector3(0f, 1.6f, 0f), false, cars, dt);
                person.AbsorbPushes = true; person.TrustSpeed = false;
                person.Pose(pos, 0f, 1.3f, HumanMotion.Walk, dt);
                crowd.Drive(7, person, 1.3f, HumanMotion.Walk, dt);
            }
            float[] times = { 0.8f, 1.15f, 1.3f, 1.42f, 1.52f, 1.62f, 1.72f, 1.85f, 2.0f, 2.2f, 2.5f, 3.0f };
            return i =>
            {
                if (i >= 0) Run(ref t, times[i], Tick); else Tick(Step);
                var at = person.DrawnPosition + Vector3.up * 0.9f;
                // From the sidewalk side, so the person is between the camera and the passing car.
                return (at + new Vector3(-2.2f, 0.9f, -6.5f), at + new Vector3(-1.0f, 0f, 0.6f), 46f);
            };
        }

        // ------------------------------------------------------------ punch combo, fall, get up

        static Func<int, (Vector3, Vector3, float)> PunchFall(Transform root)
        {
            var a = new HumanView(HumanLook.Player(), root, true);
            var b = new HumanView(HumanLook.Random(90210), root, true);
            var pa = new Vector3(33.6f, 0f, 106.2f); pa.y = G(pa);
            var pb = pa + new Vector3(0.95f, 0f, 0f);
            float t = 0f;
            bool[] thrown = new bool[3];
            float[] at = { 0.15f, 0.6f, 1.05f };
            void Tick(float dt)
            {
                var motionA = HumanMotion.Stand;
                for (int k = 0; k < 3; k++)
                {
                    if (t >= at[k] && t < at[k] + 0.3f) motionA = HumanMotion.Punch;
                    if (!thrown[k] && t >= at[k])
                    {
                        thrown[k] = true;
                        if (k < 2) b.Hit(pa, 0.8f, 0.13f, true);
                        else { b.Hit(pa, 1f, 0.17f, true); b.Knock(pb - pa, 0.5f, false); b.DelayFall(0.17f); }
                    }
                }
                a.Pose(pa, 90f, 0f, motionA, dt);
                var motionB = t >= at[2] && t < 3.0f ? HumanMotion.Down : HumanMotion.Stand;
                b.Pose(pb, -90f, 0f, motionB, dt);
            }
            float[] times = { 0.2f, 0.32f, 0.72f, 1.12f, 1.25f, 1.38f, 1.52f, 1.75f, 3.15f, 3.55f, 3.95f, 4.6f };
            return i =>
            {
                if (i >= 0) Run(ref t, times[i], Tick); else Tick(Step);
                var mid = (pa + pb) * 0.5f + new Vector3(0.4f, 0.75f, 0f);
                return (mid + new Vector3(0.2f, 0.45f, 4.6f), mid, 44f);
            };
        }

        // ------------------------------------------------------------ a car braking hard, then cornering

        static Func<int, (Vector3, Vector3, float)> CarCorner(Transform root)
        {
            var car = new VehicleView("meridian", new Color(0.85f, 0.86f, 0.88f), root);
            var driver = new HumanView(HumanLook.Player(), root, true);
            car.PrepareInterior();
            var p = new Vector3(20f, 0f, 120.5f);
            float yaw = 90f, v = 17f, t = 0f, steer = 0f;
            void Tick(float dt)
            {
                // Cruise, brake hard to 8 m/s, then a sharp left turn.
                float brake = t > 0.3f && t < 1.3f && v > 8f ? 1f : 0f;
                if (brake > 0f) v = Mathf.MoveTowards(v, 8f, dt * 9f);
                float yr = t > 1.45f && t < 3.2f ? -55f : 0f;
                steer = Mathf.MoveTowards(steer, yr < 0f ? -0.8f : 0f, dt * 4f);
                yaw += yr * dt;
                p += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * v * dt;
                car.SetDriveInput(brake > 0f ? 0f : 0.3f, brake);
                car.Pose(p, yaw, v, steer, brake > 0f, false, dt);
                driver.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * car.SeatRotation;
                driver.SetVehicle(car, brake > 0f ? 0f : 0.3f, brake);
                driver.Pose(car.SeatWorld, yaw, 0f, HumanMotion.Sit, dt);
            }
            for (int k = 0; k < 30; k++) { t = 0f; Tick(Step); }
            t = 0f;
            float[] times = { 0.25f, 0.45f, 0.65f, 0.9f, 1.2f, 1.45f, 1.65f, 1.85f, 2.05f, 2.3f, 2.6f, 3.0f };
            return i =>
            {
                if (i >= 0) Run(ref t, times[i], Tick); else Tick(Step);
                var c = car.Root.transform;
                // Front three-quarter from the outside of the turn, a little high.
                var at = c.position + Vector3.up * 0.7f;
                var eye = c.TransformPoint(new Vector3(5.5f, 1.6f, 5.5f));
                return (eye, at, 44f);
            };
        }

        // ------------------------------------------------------------ a bike leaning through a turn

        static Func<int, (Vector3, Vector3, float)> BikeLean(Transform root)
        {
            var bike = new VehicleView("vexa", new Color(0.06f, 0.2f, 0.45f), root);
            var rider = new HumanView(HumanLook.Player(), root, true);
            bike.HasRider = true;
            var p = new Vector3(20f, 0f, 120.5f);
            float yaw = 90f, v = 3f, t = 0f;
            void Tick(float dt)
            {
                // Pull away, speed up, lean into a right-hander, flick across into a left-hander.
                v = Mathf.MoveTowards(v, 15f, dt * 6f);
                float yr = t < 1.2f ? 0f : t < 2.4f ? 48f : t < 2.7f ? 0f : -48f;
                yaw += yr * dt;
                p += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * v * dt;
                bike.Pose(p, yaw, v, 0f, false, false, dt);
                rider.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * bike.SeatRotation;
                rider.SetVehicle(bike, 0.6f, 0f);
                rider.Pose(bike.SeatWorld, yaw, 0f, HumanMotion.Ride, dt);
            }
            for (int k = 0; k < 20; k++) Tick(Step);
            float[] times = { 0.4f, 0.9f, 1.3f, 1.55f, 1.8f, 2.1f, 2.4f, 2.6f, 2.8f, 3.05f, 3.3f, 3.6f };
            return i =>
            {
                if (i >= 0) Run(ref t, times[i], Tick); else Tick(Step);
                var c = bike.Root.transform;
                var fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                var at = c.position + Vector3.up * 0.9f;
                return (at - fwd * 4.6f + Vector3.up * 0.9f, at + fwd * 1.5f, 46f);
            };
        }
    }
}
