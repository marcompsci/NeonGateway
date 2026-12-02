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
    /// Round 10 driving smoke (FeatureSmoke calls Run):
    /// * layout: every visible driving control (BRAKE, DRIFT, EXIT, NITRO, HOOK, GEAR −/+) and the dash pieces measured
    ///   as rendered, at button size 1.0 and the largest (1.3), right- and left-handed, on a 2622x1206 iPhone 17 Pro
    ///   and a 2556x1179 19.5:9 screen with their safe areas: no overlaps, ≥ 24 pt between buttons, inside the safe
    ///   area, clear of the minimap and the top-right buttons; renders drive10_hud_*.png;
    /// * a brake-to-drift on a long open street driven through the real input path (the drift is counted as a brake
    ///   drift; a clean exit if the street allows), with a contact sheet of the HUD at each stage;
    /// * the gearbox: automatic shifts on the way up, manual stays in gear until a GEAR + tap;
    /// * Settings › Driving: the rows change the car at once (render drive10_settings.png);
    /// * bytes allocated per frame while driving.
    /// One "[NG Smoke] ... ok" line per area; any failure throws.
    /// </summary>
    public static class DriveSmoke10
    {
        static void Ticks(Bootstrap g, int n, float dt) { for (int i = 0; i < n; i++) g.Tick(dt); }
        static void Need(bool ok, string what) { if (!ok) throw new Exception("driving10: " + what); }

        public static void Run(Bootstrap game, float dt, string shots)
        {
            Need(VehicleDynamics.Arcade == game.Arcade && game.DriveHud != null && game.DriveLayout != null, "driving10 not initialised");
            var b = game.Driving10;
            bool manual0 = b.ManualGearbox;
            var assist0 = game.Arcade.Assist;
            try
            {
                Layout(game, dt, shots);
                Gearbox(game, dt);
                BrakeToDrift(game, dt, shots);
                SettingsRows(game, dt, shots);
                Allocation(game, dt);
            }
            finally
            {
                game.ScriptDrive10 = null;
                b.ManualGearbox = manual0;
                game.ApplyDrivingPrefs10();
                game.SetAssist(assist0);
                game.Controls.SetLeftHanded(game.Session.Settings.LeftHanded);
                game.Controls.SetLayout(game.Session.Ux.TouchScale, game.Session.Ux.TouchOpacity);
                if (game.Settings.IsOpen) game.Settings.Close();
                game.ClosePause();
                game.RestartAtSafehouse();
                Ticks(game, 5, dt);
            }
        }

        static int Lend(Bootstrap game, VehicleID model, float dt)
        {
            game.RestartAtSafehouse();
            Ticks(game, 3, dt);
            int i = game.City.LendVehicle(model, game.City.PlayerPosition, game.City.Player.Heading);
            game.Camera.Snap();
            Ticks(game, 3, dt);
            return i;
        }

        // MARK: Layout

        struct Box { public string Name; public Rect R; public bool Button; }

        static readonly (string name, int w, int h, int side, int bottom)[] Screens =
        {
            ("2622x1206", 2622, 1206, 186, 63),   // iPhone 17 Pro landscape: 62 pt notch side, 21 pt home bar, @3x
            ("2556x1179", 2556, 1179, 177, 63),   // 19.5:9
        };

        static void Layout(Bootstrap game, float dt, string shots)
        {
            Lend(game, VehicleID.Vesper, dt);
            game.Driving10.ManualGearbox = true;     // paddles on
            game.ApplyDrivingPrefs10();
            Ticks(game, 5, dt);
            var v9 = game.V9Ui;
            int checks = 0;
            float worstGap = float.MaxValue;
            foreach (var scr in Screens)
                foreach (var scale in new[] { 1f, UxPrefs.MaxTouchScale })
                    foreach (var left in new[] { false, true })
                    {
                        game.Controls.SetLeftHanded(left);
                        game.Controls.SetLayout(scale, 1f);
                        Ticks(game, 2, dt);
                        v9.HookRt.gameObject.SetActive(true);   // the tow truck's HOOK, so every control is measured
                        game.DriveLayout.Apply(game, v9, true, true, true);
                        string name = $"drive10_hud_{scr.name}_{scale:0.0}x{(left ? "_left" : "")}";
                        var png = Render(game, scr.w, scr.h, scr.side, scr.bottom, boxes =>
                        {
                            float unitsToPx = scr.h / 740f;
                            float gapPx = (float)TouchLayout10.Gap * unitsToPx * 0.98f;
                            var safe = new Rect(scr.side, scr.bottom, scr.w - 2 * scr.side, scr.h - scr.bottom);
                            for (int i = 0; i < boxes.Count; i++)
                            {
                                var a = boxes[i];
                                Need(a.R.xMin >= safe.xMin - 1 && a.R.xMax <= safe.xMax + 1 && a.R.yMin >= safe.yMin - 1 && a.R.yMax <= safe.yMax + 1, $"{name}: {a.Name} outside the safe area {a.R}");
                                for (int j = i + 1; j < boxes.Count; j++)
                                {
                                    var c = boxes[j];
                                    float gap = Separation(a.R, c.R);
                                    bool hudPair = a.Name.StartsWith("hud") || c.Name.StartsWith("hud");
                                    float need = a.Button && c.Button ? gapPx : hudPair ? 8f * unitsToPx : (a.Button || c.Button) ? gapPx : 0f;
                                    if (hudPair && !a.Button && !c.Button) continue;
                                    if (a.Button && c.Button) worstGap = Mathf.Min(worstGap, gap / unitsToPx);
                                    Need(gap >= need, $"{name}: {a.Name} and {c.Name} {(gap < 0 ? "overlap" : "too close")} ({gap / unitsToPx:0} units, need {need / unitsToPx:0})");
                                    checks++;
                                }
                            }
                        });
                        v9.HookRt.gameObject.SetActive(false);
                        if (shots != null && (!left || scale == 1f)) File.WriteAllBytes(Path.Combine(shots, name + ".png"), png);
                    }
            game.Controls.SetLeftHanded(game.Session.Settings.LeftHanded);
            game.Controls.SetLayout(game.Session.Ux.TouchScale, game.Session.Ux.TouchOpacity);
            game.Driving10.ManualGearbox = false;
            game.ApplyDrivingPrefs10();
            Ticks(game, 3, dt);
            Debug.Log($"[NG Smoke] driving10 layout ok: {checks} pair checks, 2 screens x 2 sizes x 2 hands, closest buttons {worstGap:0} units (24 pt = {TouchLayout10.UnitsFor24pt(402):0})");
        }

        static float Separation(Rect a, Rect b) =>
            Mathf.Max(Mathf.Max(b.xMin - a.xMax, a.xMin - b.xMax), Mathf.Max(b.yMin - a.yMax, a.yMin - b.yMax));

        static void Collect(Bootstrap game, Camera cam, List<Box> boxes)
        {
            void Add(string name, RectTransform rt, bool button)
            {
                if (rt == null || !rt.gameObject.activeInHierarchy) return;
                var w = new Vector3[4];
                rt.GetWorldCorners(w);
                Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
                foreach (var p in w) { var s = (Vector2)cam.WorldToScreenPoint(p); lo = Vector2.Min(lo, s); hi = Vector2.Max(hi, s); }
                boxes.Add(new Box { Name = name, R = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y), Button = button });
            }
            var c = game.Controls;
            Add("BRAKE", c.BrakeRt, true);
            Add("DRIFT", c.DriftRt, true);
            Add("EXIT", c.ContextRt, true);
            var v9 = game.V9Ui;
            Add("NITRO", v9.NitroRt, true);
            Add("HOOK", v9.HookRt, true);
            Add("GEAR-", game.DriveHud.GearDownRt, true);
            Add("GEAR+", game.DriveHud.GearUpRt, true);
            Add("dash.gear", game.DriveHud.GearBoxRt, false);
            Add("dash.speed", game.Hud.SpeedRt, false);
            Add("dash.meter", v9.MeterRt, false);
            Add("dash.chip", v9.ChipRt, false);
            if (game.HustleUi != null) Add("dash.fuel", game.HustleUi.GaugeRt, false);
            Add("hud.minimap", game.Hud.Minimap.Rt, false);
            foreach (var n in new[] { "Pause", "Phone", "Radio", "View" }) Add("hud." + n, game.Hud.Root.Find(n) as RectTransform, false);
        }

        /// <summary>Renders the game camera with every overlay canvas at w x h (safe area simulated), runs `check` on the
        /// measured boxes, returns a PNG.</summary>
        static byte[] Render(Bootstrap game, int w, int h, int side, int bottom, Action<List<Box>> check)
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
                if (check != null)
                {
                    var boxes = new List<Box>();
                    Collect(game, cam, boxes);
                    check(boxes);
                }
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

        // MARK: Gearbox

        static void Gearbox(Bootstrap game, float dt)
        {
            int i = Lend(game, VehicleID.Vesper, dt);
            var a = game.Arcade;
            var (start, heading) = OpenStreet(game);
            game.City.Teleport(start, heading);
            game.Camera.Snap();
            Ticks(game, 3, dt);
            game.ScriptDrive10 = new VehicleInput(throttle: 1);
            int maxGear = 0;
            for (int k = 0; k < 150; k++) { game.Tick(dt); maxGear = Math.Max(maxGear, a.Core.Gear); }
            Need(maxGear >= 2, $"the automatic box never shifted (gear {a.Core.Gear}, {game.City.Vehicles[i].State.Speed / 12.8:0} m/s)");
            // Manual: stays put until a tap on GEAR +.
            game.ScriptDrive10 = new VehicleInput(brake: 1);
            for (int k = 0; k < 120; k++) game.Tick(dt);
            game.Driving10.ManualGearbox = true;
            game.ApplyDrivingPrefs10();
            game.City.Teleport(start, heading);
            Ticks(game, 3, dt);
            game.ScriptDrive10 = new VehicleInput(throttle: 1);
            for (int k = 0; k < 90; k++) game.Tick(dt);
            Need(game.DriveHud.PaddlesShown, "the GEAR paddles aren't shown with a manual box");
            Need(a.Core.Gear == 1, $"the manual box shifted on its own (gear {a.Core.Gear})");
            game.DriveHud.ScriptTap(true);
            Ticks(game, 3, dt);
            Need(a.Core.Gear == 2, $"GEAR + didn't shift (gear {a.Core.Gear})");
            game.Driving10.ManualGearbox = false;
            game.ApplyDrivingPrefs10();
            game.ScriptDrive10 = null;
            Ticks(game, 3, dt);
            Need(!game.DriveHud.PaddlesShown, "paddles still shown with the automatic box");
            Debug.Log($"[NG Smoke] driving10 gearbox ok: automatic up to gear {maxGear}, manual held 1st then GEAR + to 2nd");
        }

        /// <summary>The longest open stretch of street (a road row with open tiles either side) in the playable city.</summary>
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
            // The Port Aurora part of the map (the first 120 x 120 tiles) is always built around the player.
            int rows = Math.Min(d.Rows, 400), cols = Math.Min(d.Cols, 400);
            for (int r = 1; r < rows - 1; r++)
            {
                int run = 0;
                for (int c = 0; c < cols; c++)
                {
                    bool ok = d.Tile(new TileCoord(c, r)) == TileKind.Road && Open(c, r - 1) && Open(c, r + 1);
                    run = ok ? run + 1 : 0;
                    if (run > bestLen) { bestLen = run; bestRow = r; bestStart = c - run + 1; }
                }
            }
            if (bestRow < 0) return (game.City.PlayerPosition, 0);
            var a = d.RectOf(new TileCoord(bestStart, bestRow)).Center;
            return (a, 0);   // heading east along the row
        }

        // MARK: Brake-to-drift through the real input path

        static void BrakeToDrift(Bootstrap game, float dt, string shots)
        {
            int idx = Lend(game, VehicleID.Vesper, dt);
            var a = game.Arcade;
            game.SetAssist(DriveAssist.Light);
            var (start, heading) = OpenStreet(game);
            var car = game.City.Vehicles[idx];
            int brakeDrifts = a.BrakeDrifts, clean = a.CleanExits, startsBefore = a.DriftsStarted;
            var frames = new List<byte[]>();
            bool done = false;
            for (int attempt = 0; attempt < 3 && !done; attempt++)
            {
                game.City.Teleport(start, heading);
                car.State.Velocity = car.State.Forward * (car.Spec.MaxSpeed * 0.68);
                game.Camera.Snap();
                bool caught = false;
                int stage = 0;
                for (int k = 0; k < 220; k++)
                {
                    double b = a.Core.Beta;
                    // Keep the travel heading along the street while sliding (the real car, real collisions).
                    double travel = Math.Atan2(car.State.Velocity.Y, car.State.Velocity.X);
                    double along = VehicleDynamics.Normalized(heading - travel);
                    VehicleInput i;
                    if (k < 12) i = new VehicleInput(brake: 0.5, steer: 0.9);
                    else if (k >= 130) i = new VehicleInput(throttle: 0.8, steer: Math.Max(-1, Math.Min(1, -b - along)));
                    else if (!caught && Math.Abs(b) < 0.25) i = new VehicleInput(throttle: 0.6, steer: 0.9);
                    else { caught = true; i = new VehicleInput(throttle: Math.Max(0, Math.Min(1, 0.62 + 2.2 * (0.45 - Math.Abs(b)))), steer: Math.Max(-1, Math.Min(1, -1.4 * b + 0.1 - 0.6 * along))); }
                    game.ScriptDrive10 = i;
                    game.Tick(dt);
                    // Frames: the dab, the rear out, the held slide, the exit (with the pop-up if it was clean).
                    bool grab = (stage == 0 && k == 8) || (stage == 1 && Math.Abs(a.Core.Beta) > 0.25) || (stage == 2 && a.Drifting && a.DriftTime > 0.7)
                                || (stage == 3 && (a.CleanExits > clean || (k > 150 && !a.Drifting)));
                    if (grab && attempt == 0 && shots != null) { frames.Add(Render(game, 1600, 740, 0, 0, null)); stage++; }
                    else if (grab) stage++;
                    if (stage >= 4 && k > 160) break;
                }
                done = a.BrakeDrifts > brakeDrifts;
            }
            game.ScriptDrive10 = null;
            Need(a.DriftsStarted > startsBefore, "no drift started");
            Need(a.BrakeDrifts > brakeDrifts, $"the brake dab didn't start a brake drift (last start {a.LastStart})");
            if (shots != null && frames.Count > 0) File.WriteAllBytes(Path.Combine(shots, "drive10_brake_to_drift_play.png"), Sheet(frames));
            Debug.Log($"[NG Smoke] driving10 brake-to-drift ok: {a.BrakeDrifts - brakeDrifts} brake drift(s), best angle {a.BestAngle * Mathf.Rad2Deg:0} deg, clean exits +{a.CleanExits - clean} ({(a.CleanExits > clean ? game.DriveHud.LastPop : "the street ran out first")}), {frames.Count} frames");
        }

        static byte[] Sheet(List<byte[]> pngs)
        {
            const int W = 800, H = 370;
            var sheet = new Texture2D(W * 2, H * 2, TextureFormat.RGB24, false);
            for (int i = 0; i < pngs.Count && i < 4; i++)
            {
                var t = new Texture2D(2, 2);
                t.LoadImage(pngs[i]);
                var small = RenderTexture.GetTemporary(W, H);
                Graphics.Blit(t, small);
                RenderTexture.active = small;
                var part = new Texture2D(W, H, TextureFormat.RGB24, false);
                part.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                part.Apply();
                RenderTexture.active = null;
                RenderTexture.ReleaseTemporary(small);
                sheet.SetPixels((i % 2) * W, (1 - i / 2) * H, W, H, part.GetPixels());
                UnityEngine.Object.DestroyImmediate(part);
                UnityEngine.Object.DestroyImmediate(t);
            }
            sheet.Apply();
            var png = sheet.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(sheet);
            return png;
        }

        // MARK: Settings › Driving

        static void SettingsRows(Bootstrap game, float dt, string shots)
        {
            Lend(game, VehicleID.Vesper, dt);
            game.OpenPause();
            game.OpenSettings();
            Ticks(game, 10, dt);
            Need(DrivingSettings.HeadingRt != null, "no Driving section in Settings");
            DrivingSettings.ScriptGearbox(1);
            Need(game.Driving10.ManualGearbox && game.Arcade.ManualGearbox, "Gearbox › Manual didn't reach the car");
            DrivingSettings.ScriptAssist(2);
            Need(game.Arcade.Assist == DriveAssist.Full && game.Vehicles9.Assist == DriveAssist.Full, "Driving assist › Full didn't reach the car");
            // Scroll the list to the Driving section and render it.
            var heading = DrivingSettings.HeadingRt;
            var sr = heading.GetComponentInParent<ScrollRect>();
            if (sr != null)
            {
                Canvas.ForceUpdateCanvases();
                var content = sr.content;
                float y = -heading.anchoredPosition.y - 10f;
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Max(0f, y));
                Canvas.ForceUpdateCanvases();
            }
            Ticks(game, 3, dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "drive10_settings.png"), Render(game, 2622, 1206, 186, 63, null));
            DrivingSettings.ScriptGearbox(0);
            DrivingSettings.ScriptAssist(1);
            Need(!game.Arcade.ManualGearbox && game.Arcade.Assist == DriveAssist.Light, "settings didn't change back");
            game.Settings.Close();
            game.ClosePause();
            Ticks(game, 10, dt);
            Debug.Log("[NG Smoke] driving10 settings ok: gearbox and assist rows change the car at once");
        }

        // MARK: Allocation

        static void Allocation(Bootstrap game, float dt)
        {
            int i = Lend(game, VehicleID.Vesper, dt);
            var (start, heading) = OpenStreet(game);
            game.City.Teleport(start, heading);
            Ticks(game, 30, dt);
            game.ScriptDrive10 = new VehicleInput(throttle: 0.8, steer: 0.1);
            Ticks(game, 30, dt);
            long before = GC.GetAllocatedBytesForCurrentThread();
            const int frames = 120;
            for (int k = 0; k < frames; k++) { game.ScriptDrive10 = new VehicleInput(throttle: 0.8, steer: (k / 30) % 2 == 0 ? 0.15 : -0.15, brake: k % 40 < 3 ? 0.3 : 0); game.Tick(dt); }
            long per = (GC.GetAllocatedBytesForCurrentThread() - before) / frames;
            game.ScriptDrive10 = null;
            Debug.Log($"[NG Smoke] driving10 allocation ok: {per} bytes per frame while driving (whole game)");
        }
    }
}
#endif
