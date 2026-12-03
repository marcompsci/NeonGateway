#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using Rect = UnityEngine.Rect;

namespace NeonGateway
{
    /// <summary>
    /// Round 11 driving + racing smoke (FeatureSmoke runs it through Soft10):
    /// * touch: the stick goes through TouchSteer on assist Off (shaped, the dab lifted), the counter-steer aid switch saves;
    /// * tilt: switching it on shows RECENTRE on the dash (and asks for a calibration); tapping it recentres; Stick hides it;
    /// * feel: a slide on an open street lays tyre marks and drift smoke by day (render drive11_tyres_day), the marks fade
    ///   when aged; hot brake discs show at night (render drive11_brake_glow_night);
    /// * racing: a challenger pulls alongside, RACE plans the road in the background (no main-thread hitch), the rolling
    ///   start counts down (render race11_rolling_start at 2622x1206 with the safe area), the AI racer really launches
    ///   (more than 60 m in the first 6 s), the race HUD beside the driving dash (render race11_hud_2622x1206), QUIT shows
    ///   the results card (render race11_results);
    /// * the round 11 driving code allocates nothing per frame.
    /// One "[NG Smoke] drive11 ... ok" line per area; any failure throws. Leaves the player on foot at the safehouse.
    /// </summary>
    public static class DriveSmoke11
    {
        static void Ticks(Bootstrap g, int n, float dt) { for (int i = 0; i < n; i++) g.Tick(dt); }

        /// <summary>Sheets an earlier area may have left open would cover the renders (the gun shop did).</summary>
        static void Tidy(Bootstrap game)
        {
            if (game.GunShop != null && game.GunShop.IsOpen) game.GunShop.Close();
            if (game.Phone.IsOpen) game.Phone.Close();
            game.ClosePause();
            game.CloseMeetSheet();
        }
        static void Need(bool ok, string what) { if (!ok) throw new Exception("drive11: " + what); }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            Need(game.DriveHud != null && game.DriveFx != null && game.BrakeGlow != null, "driving11 not initialised");
            var b = game.Driving10;
            var assist0 = game.Arcade.Assist;
            var steer0 = b.Steering;
            bool aid0 = b.CounterSteerAid;
            bool bg0 = game.PlanInBackground;
            float hour0 = game.HourNow;
            try
            {
                Touch(game, dt);
                Tilt(game, dt);
                Tyres(game, dt, shots);
                Race(game, dt, shots);
                Allocation(game, dt);
            }
            finally
            {
                game.ScriptDrive10 = null;
                game.ScriptStick = Vector2.zero;
                b.Steering = steer0;
                b.CounterSteerAid = aid0;
                game.ApplyDrivingPrefs10();
                game.SetAssist(assist0);
                game.PlanInBackground = bg0;
                if (game.Racing) game.QuitRace(false);
                game.CloseRaceResults();
                game.ScriptDropChallenge();
                game.ScriptHour(hour0);
                game.BrakeHeat10 = 0f;
                game.RestartAtSafehouse();
                Ticks(game, 5, dt);
                if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 60, dt); }
            }
        }

        static int Lend(Bootstrap game, VehicleID model, float dt)
        {
            Tidy(game);
            game.RestartAtSafehouse();
            Ticks(game, 3, dt);
            int i = game.City.LendVehicle(model, game.City.PlayerPosition, game.City.Player.Heading);
            game.Camera.Snap();
            Ticks(game, 3, dt);
            return i;
        }

        /// <summary>The longest open stretch of road in Port Aurora (a road row with open tiles either side), heading east.</summary>
        static (Vec2 start, double heading) OpenStreet(Bootstrap game)
        {
            var d = game.City.District;
            bool Open(int c, int r)
            {
                if (c < 0 || r < 0 || c >= d.Cols || r >= d.Rows) return false;
                var t = d.Tile(new TileCoord(c, r));
                return t == TileKind.Road || t == TileKind.Plaza || t == TileKind.Sidewalk;
            }
            int bestRow = -1, bestStart = 0, bestLen = 0;
            for (int r = 1; r < d.Rows - 1; r++)
            {
                int run = 0;
                for (int c = 0; c < d.Cols; c++)
                {
                    bool ok = d.Tile(new TileCoord(c, r)) == TileKind.Road && Open(c, r - 1) && Open(c, r + 1);
                    run = ok ? run + 1 : 0;
                    if (run > bestLen) { bestLen = run; bestRow = r; bestStart = c - run + 1; }
                }
            }
            if (bestRow < 0) return (game.City.PlayerPosition, 0);
            return (d.RectOf(new TileCoord(bestStart, bestRow)).Center, 0);
        }

        // MARK: Touch

        static void Touch(Bootstrap game, float dt)
        {
            Lend(game, VehicleID.Kestrel, dt);
            var (start, heading) = OpenStreet(game);
            game.City.Teleport(start, heading);
            game.Camera.Snap();
            game.SetAssist(DriveAssist.Off);
            game.Driving10.Steering = SteerMode.Stick;
            game.ApplyDrivingPrefs10();
            Ticks(game, 3, dt);
            var ts = game.TouchSteer11;
            // Up to speed on the stick (screen-up = away from the camera = along the street), then swing it right.
            game.ScriptStick = new Vector2(0f, 1f);
            for (int k = 0; k < 120; k++) game.Tick(dt);
            double v0 = game.City.CurrentVehicle.State.Speed / 12.8;
            game.ScriptStick = new Vector2(1f, 0.15f);
            double most = 0;
            int lifted = 0;
            for (int k = 0; k < 30; k++) { game.Tick(dt); most = Math.Max(most, Math.Abs(ts.Out)); if (ts.DabLifted) lifted++; }
            game.ScriptStick = Vector2.zero;
            Need(most > 0.2, $"the stick's steering never reached the car through TouchSteer ({most:0.00})");
            Need(Math.Abs(game.Arcade.Core.Beta) < 1.4, "spun on the first swing");
            // The counter-steer aid switch is saved in the driving block.
            game.Driving10.CounterSteerAid = true;
            var copy = new DrivingBlock10();
            copy.Decode(game.Driving10.Encode());
            Need(copy.CounterSteerAid, "counter-steer aid not saved");
            game.Driving10.CounterSteerAid = false;
            Debug.Log($"[NG Smoke] drive11 touch ok: assist Off, {v0:0} m/s, stick swung right → steer {most:0.00} through TouchSteer, dab lifted {lifted} steps, max slip {Math.Abs(game.Arcade.Core.Beta):0.00} rad; counter-steer aid saves");
        }

        // MARK: Tilt

        static void Tilt(Bootstrap game, float dt)
        {
            var b = game.Driving10;
            Need(game.City.CurrentVehicle != null, "not driving for the tilt check");
            b.Steering = SteerMode.Tilt;
            game.ApplyDrivingPrefs10();
            Ticks(game, 3, dt);
            Need(game.Tilt11.RecentrePending || game.Tilt11.Calibrated, "switching tilt on didn't ask for a calibration");
            Need(game.DriveHud.RecentreShown, "no RECENTRE on the dash with tilt on");
            game.DriveHud.ScriptRecentre();
            Need(game.Tilt11.RecentrePending, "RECENTRE didn't ask for a recentre");
            b.Steering = SteerMode.Stick;
            game.ApplyDrivingPrefs10();
            Ticks(game, 3, dt);
            Need(!game.DriveHud.RecentreShown, "RECENTRE should hide with stick steering");
            Debug.Log("[NG Smoke] drive11 tilt ok: on → calibration asked + RECENTRE on the dash; tap → recentre; stick → hidden (off by default)");
        }

        // MARK: Tyre marks, smoke, brake glow

        static void Tyres(Bootstrap game, float dt, string shots)
        {
            Lend(game, VehicleID.Razor, dt);
            var (start, heading) = OpenStreet(game);
            game.City.Teleport(start, heading);
            game.Camera.Snap();
            game.ScriptHour(13f);
            game.SetAssist(DriveAssist.Off);
            Ticks(game, 3, dt);
            var fx = game.DriveFx;
            int laid0 = fx.SegmentsLaid;
            int smokeMost = 0;
            float effort = 0f;
            // Up to speed, then a handbrake flick and a floored slide (retry once from the start: streets vary).
            for (int attempt = 0; attempt < 2 && (fx.SegmentsLaid - laid0 < 6 || smokeMost == 0); attempt++)
            {
                if (attempt > 0) { game.City.Teleport(start, heading); game.Camera.Snap(); Ticks(game, 3, dt); }
                game.ScriptDrive10 = new VehicleInput(throttle: 1);
                for (int k = 0; k < 110; k++) game.Tick(dt);
                game.ScriptDrive10 = new VehicleInput(throttle: 0.2, steer: 1, drift: true);
                for (int k = 0; k < 14; k++) { game.Tick(dt); effort = Mathf.Max(effort, fx.LastIntensity); smokeMost = Math.Max(smokeMost, fx.SmokeAlive); }
                game.ScriptDrive10 = new VehicleInput(throttle: 1, steer: -0.4);
                for (int k = 0; k < 24; k++) { game.Tick(dt); effort = Mathf.Max(effort, fx.LastIntensity); smokeMost = Math.Max(smokeMost, fx.SmokeAlive); }
            }
            game.ScriptDrive10 = new VehicleInput(brake: 0.3);
            Ticks(game, 6, dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "drive11_tyres_day.png"), Render(game, 1600, 740, 0, 0));
            int laid = fx.SegmentsLaid - laid0;
            Need(laid >= 6, $"a handbrake slide laid only {laid} tyre-mark segments (tyre effort {effort:0.00})");
            Need(smokeMost > 0, "no drift smoke in a handbrake slide");
            // The fade: age them past 35 s and they go (80 a frame → the whole ring in ~12 frames).
            int visible = fx.SegmentsVisible;
            fx.ScriptAge(40f);
            Ticks(game, 16, dt);
            Need(fx.SegmentsVisible < Math.Max(1, visible / 4), $"aged marks didn't fade ({visible} → {fx.SegmentsVisible})");

            // Night: hot discs after hard braking.
            game.ScriptHour(22.5f);
            game.ScriptDrive10 = new VehicleInput(brake: 1);
            game.BrakeHeat10 = 1f;
            Ticks(game, 3, dt);
            game.BrakeHeat10 = 1f;
            game.Tick(dt);
            Need(game.BrakeGlow.DiscsShown == 2, $"brake glow showed {game.BrakeGlow.DiscsShown} discs at night");
            if (shots != null)
            {
                // From the front corner so the wheel faces the camera.
                var view = game.City.CurrentVehicle != null ? FindView(game) : null;
                var cam = game.Camera.Cam.transform;
                var pos0 = cam.position; var rot0 = cam.rotation;
                if (view != null)
                {
                    var root = view.Root.transform;
                    cam.position = root.position + root.right * 3.2f + root.forward * 2.2f + Vector3.up * 1.0f;
                    cam.rotation = Quaternion.LookRotation(root.position + root.forward * 1.1f + Vector3.up * 0.3f - cam.position, Vector3.up);
                    game.BrakeGlow.Tick(view, 1f, game.Camera.Cam);
                }
                File.WriteAllBytes(Path.Combine(shots, "drive11_brake_glow_night.png"), Render(game, 1600, 740, 0, 0));
                cam.position = pos0; cam.rotation = rot0;
            }
            game.ScriptDrive10 = null;
            game.BrakeHeat10 = 0f;
            game.ScriptHour(13f);
            Debug.Log($"[NG Smoke] drive11 tyres ok: slide laid {laid} mark segments (effort {effort:0.00}), {smokeMost} smoke puffs by day, aged marks faded {visible} → {fx.SegmentsVisible}; night brake glow on {game.BrakeGlow.DiscsShown} front discs");
        }

        static VehicleView FindView(Bootstrap game) => game.CurrentCarView;

        // MARK: Racing

        static void Race(Bootstrap game, float dt, string shots)
        {
            Tidy(game);
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
            Need(game.ScriptDriveOwnCar() >= 0 && game.City.CurrentVehicle != null, "no car to race in");
            Ticks(game, 5, dt);
            game.ScriptHour(19.4f);
            game.SetAssist(DriveAssist.Light);
            game.Session.Progress.Credits = Math.Max(game.Session.Progress.Credits, 60_000);
            game.ScriptDropChallenge();
            Ticks(game, 3, dt);
            var me = game.City.CurrentVehicle;
            me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.3);
            bool spawned = false;
            for (int attempt = 0; attempt < 12 && !spawned; attempt++)
            {
                spawned = game.ScriptChallenge();
                if (!spawned) { me = game.City.CurrentVehicle; me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.3); Ticks(game, 10, dt); }
            }
            Need(spawned, "no challenger could spawn behind the player");
            for (int k = 0; k < 240 && !game.ChallengeOffered; k++)
            {
                me = game.City.CurrentVehicle;
                me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.3);
                if (k % 20 == 0) game.ScriptPullAlongside();
                game.Tick(dt);
            }
            Need(game.ChallengeOffered, "the challenger never offered a race");
            // RACE: planned on a worker thread while the street keeps running.
            game.PlanInBackground = true;
            int bg0 = game.PlansInBackground;
            float worstFrame = 0f;
            game.AcceptChallenge();
            Need(game.Planning || game.Racing, "RACE didn't start planning");
            for (int k = 0; k < 600 && game.Planning; k++)
            {
                me = game.City.CurrentVehicle;
                if (me != null) me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.3);
                float t0 = Time.realtimeSinceStartup;
                game.Tick(dt);
                worstFrame = Mathf.Max(worstFrame, Time.realtimeSinceStartup - t0);
                if (game.Planning) System.Threading.Thread.Sleep(2);
            }
            Need(!game.Planning, "the background plan never landed");
            Need(game.PlansInBackground > bg0, "the plan didn't run in the background");
            Need(game.Racing, $"the planned challenge didn't start (last toast: {game.Hud.LastToastShown})");
            Need(!game.Race.Def.StandingStart && game.Race.Entrants.Count == 2, "a challenge is a rolling start with the challenger");
            // The countdown, rolling.
            for (int k = 0; k < 60 && game.Race.Phase == RacePhase.Countdown && game.Race.Lights < 2; k++)
            {
                me = game.City.CurrentVehicle;
                if (me != null) me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.3);
                game.Tick(dt);
            }
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race11_rolling_start.png"), Render(game, 2622, 1206, 186, 63));
            for (int k = 0; k < 60 * 6 && game.Race.Phase == RacePhase.Countdown; k++)
            {
                me = game.City.CurrentVehicle;
                if (me != null) me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.3);
                game.Tick(dt);
            }
            Need(game.Racing && game.Race.Phase == RacePhase.Racing, "never got GO");
            var ai = game.Race.Entrants[1];
            double p0 = ai.Progress;
            game.ScriptStick = new Vector2(0f, 1f);
            for (int k = 0; k < 60 * 6 && game.Racing; k++) game.Tick(dt);
            game.ScriptStick = Vector2.zero;
            double gained = (ai.Progress - p0) / 12.8;
            Need(gained > 60, $"the AI racer only made {gained:0} m in the first 6 s (recoveries {ai.Driver.Recoveries})");
            Need(game.RaceUi.RaceHudShown, "no race HUD");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race11_hud_2622x1206.png"), Render(game, 2622, 1206, 186, 63));
            string route = game.Race.Def.Name;
            game.QuitRace();
            Need(game.RaceUi.ResultsOpen, "no results card after QUIT");
            Ticks(game, 20, dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race11_results.png"), Render(game, 2622, 1206, 186, 63));
            game.CloseRaceResults();
            game.PlanInBackground = false;
            Ticks(game, 10, dt);
            Debug.Log($"[NG Smoke] drive11 race ok: {route} planned in the background in {game.LastPlanMs:0} ms (worst frame meanwhile {worstFrame * 1000f:0} ms), AI racer made {gained:0} m in the first 6 s ({ai.Driver.Recoveries} recoveries), HUD + results rendered");
        }

        // MARK: Allocation

        static void Allocation(Bootstrap game, float dt)
        {
            Lend(game, VehicleID.Kestrel, dt);
            var (start, heading) = OpenStreet(game);
            game.City.Teleport(start, heading);
            game.Camera.Snap();
            Ticks(game, 3, dt);
            var car = game.City.CurrentVehicle;
            var view = game.CurrentCarView;
            var a = game.Arcade;
            var ts = new TouchSteer();
            var tilt = new TiltSteer();
            var fx = game.DriveFx;
            for (int k = 0; k < 5; k++) fx.Tick(view, car, a, false, dt, game.Camera.Cam);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 120; k++)
            {
                ts.Shape(new VehicleInput(throttle: 1, steer: Mathf.Sin(k * 0.1f)), false, car.State, car.Spec, a, DriveAssist.Light, true, dt);
                tilt.Steer(0.1, -0.9, TiltOrientation.LandscapeLeft, false);
                fx.Tick(view, car, a, false, dt, game.Camera.Cam);
                game.BrakeGlow.Tick(view, 0.8f, game.Camera.Cam);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            game.BrakeGlow.Tick(null, 0f);
            Need(bytes < 1024, $"round 11 driving code allocated {bytes} B over 120 frames");
            Debug.Log($"[NG Smoke] drive11 alloc ok: touch + tilt shaping, tyre marks / smoke, brake glow: {bytes} B over 120 frames");
        }

        // MARK: Rendering (the game camera + every overlay canvas at w x h; side / bottom = the safe-area insets)

        static byte[] Render(Bootstrap game, int w, int h, int side, int bottom)
        {
            var cam = game.Camera.Cam;
            var canvases = new List<Canvas>();
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) canvases.Add(c);
            var safes = UnityEngine.Object.FindObjectsByType<SafeArea>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            try
            {
                foreach (var c in canvases)
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = cam.nearClipPlane + 0.02f + (32000 - c.sortingOrder) * 1e-6f;
                    var sc = c.GetComponent<CanvasScaler>();
                    if (sc != null && sc.enabled) { sc.enabled = false; sc.enabled = true; }
                }
                foreach (var sa in safes)
                {
                    var r = (RectTransform)sa.transform;
                    r.anchorMin = new Vector2(side / (float)w, bottom / (float)h);
                    r.anchorMax = new Vector2(1f - side / (float)w, 1f);
                    r.offsetMin = r.offsetMax = Vector2.zero;
                }
                Canvas.ForceUpdateCanvases();
                foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) smr.forceMatrixRecalculationPerRender = true;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                var png = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);
                return png;
            }
            finally
            {
                cam.targetTexture = old;
                foreach (var c in canvases)
                {
                    if (c == null) continue;
                    c.renderMode = RenderMode.ScreenSpaceOverlay;
                    var sc = c.GetComponent<CanvasScaler>();
                    if (sc != null && sc.enabled) { sc.enabled = false; sc.enabled = true; }
                }
                foreach (var sa in safes)
                {
                    if (sa == null) continue;
                    var r = (RectTransform)sa.transform;
                    r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                }
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }
    }
}
#endif
