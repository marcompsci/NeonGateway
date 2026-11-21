#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The round-3 part of the Editor smoke test (NGBuild.Smoke calls Run after the business check): weather,
    /// a collision that dents the player's car and a garage repair, tyre marks and smoke, night lights, a
    /// dealership purchase and test drive, a home and a restart there, an upgrade that raises top speed, a photo
    /// capture and gallery delete, a trophy unlock and claim, the touch path with no controller, a Street
    /// Challenge ghost recorded and played back, adaptive quality stepping both ways, and the accessibility
    /// switches. One "[NG Smoke] ... ok" line per area; any failure throws. Editor only.
    /// </summary>
    public static class FeatureSmoke
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception(what); }

        public static void Run(Bootstrap game, float dt, string shots)
        {
            var p = game.Session.Progress;
            p.ReputationXP = Math.Max(p.ReputationXP, 1000);   // rep level 4: dealer cars and homes unlocked
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);

            // Weather: rain on (soaked at once), the sim's grip follows, puddles show; then dry again.
            game.Weather.SetRain(true, instant: true);
            Ticks(game, 30, dt);
            Need(game.Weather.Raining && game.Weather.Wetness > 0.9f, "rain did not start");
            Need(game.City.Weather == Weather.Rain, "wet-road grip not on in the sim");
            Need(game.CityView.PuddlesShown, "no puddles on wet roads");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_rain.png"), Shots.Grab(game.Camera.Cam));
            game.Weather.SetRain(false, instant: true);
            Ticks(game, 10, dt);
            Need(!game.Weather.Raining && game.City.Weather == Weather.Clear && !game.CityView.PuddlesShown, "rain did not stop");
            Debug.Log("[NG Smoke] weather ok: rain on/off, wet grip, puddles");

            // Damage: the player's own car, a hard hit into the building west of the Safehouse road, then a repair.
            int slot = p.SelectedVehicle;
            int car = game.ScriptDriveOwnCar();
            Ticks(game, 5, dt);
            var heading = Math.PI;
            game.City.Teleport(game.City.District.Center(new TileCoord(19, 18)), heading);
            bool hit = false;
            for (int i = 0; i < 90 && !hit; i++)
            {
                // Held at speed until it meets the wall (the stick isn't pressed, so the car would brake).
                game.City.CurrentVehicle.State.Velocity = new Vec2(Math.Cos(heading), Math.Sin(heading)) * 480;
                game.Tick(dt);
                hit = p.Garage[slot].Damage != null && p.Garage[slot].Damage.Dents.Count > 0 && p.Garage[slot].Damage.Hull > 0;
            }
            var dmg = p.Garage[slot].Damage;
            Need(hit && dmg.Hull >= 1, $"crash left no damage (hull {dmg?.Hull}, dents {dmg?.Dents.Count})");
            Need(game.ViewOf(car) != null, "no view for the player's car");
            int cost = CollisionRepair.Cost(dmg);
            p.Credits += cost + 500;
            int before = p.Credits;
            game.RepairCar(slot);
            Need(p.Garage[slot].Damage == null && p.Credits == before - cost, "repair did not clear the damage");
            Need(game.City.Vehicles[car].Damage == 0, "repaired car still damaged on the street");
            Debug.Log($"[NG Smoke] damage ok: {dmg.Dents.Count} dent(s), hull {dmg.Hull}, lamps {dmg.Broken}, repaired for {cost}");

            // Tyres: a sideways slide leaves skid marks and smoke.
            int marks = game.Fx.SkidSegments;
            game.City.Teleport(game.City.District.Center(new TileCoord(10, 20)), 0);
            for (int i = 0; i < 40; i++)
            {
                game.City.CurrentVehicle.State.Velocity = new Vec2(250, 160);
                game.Tick(dt);
            }
            Need(game.Fx.SkidSegments > marks, "no skid marks on a slide");
            Need(game.Fx.SmokeAlive > 0, $"no tyre smoke on a slide (slip {game.Fx.LastSlide:0.0} m/s, marks {game.Fx.SkidSegments - marks})");
            Debug.Log($"[NG Smoke] tyres ok: {game.Fx.SkidSegments - marks} skid segments, {game.Fx.SmokeAlive} smoke puffs");

            // Night: headlight beams on the player's car and glows on cars near the camera.
            float hourWas = game.Hour;
            game.SetHour(23f);
            game.City.CurrentVehicle.State.Velocity = new Vec2(200, 0);
            Ticks(game, 20, dt);
            Need(game.Fx.BeamsOn, "no headlight beams at night");
            Need(game.Fx.GlowCount > 0, "no tail-light or headlight glows at night");
            Need(game.CityView.SignCount > 10, "too few shop and neon signs");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_night_lights.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] lights ok: beams, {game.Fx.GlowCount} glows, {game.CityView.SignCount} signs, {game.CityView.FurnitureCount} street props");
            game.SetHour(hourWas);

            // Dealership: buy a Kestrel (delivered to the nearest home), then test-drive a Bruiser.
            p.Credits += 20_000;
            before = p.Credits;
            var msg = game.BuyCar(VehicleID.Kestrel);
            Need(p.SelectedModel == VehicleID.Kestrel && p.Credits == before - 5_500, "dealership purchase failed: " + msg);
            bool delivered = false;
            foreach (var v in game.City.Vehicles) delivered |= !v.Retired && v.Owned && v.Model == VehicleID.Kestrel;
            Need(delivered, "bought car not delivered to the street");
            Need(game.StartTestDrive(VehicleID.Bruiser), "test drive refused");
            Ticks(game, 20, dt);
            Need(game.TestDriving && game.City.CurrentVehicle?.Model == VehicleID.Bruiser, "not in the test-drive car");
            game.EndTestDrive();
            Ticks(game, 5, dt);
            Need(!game.TestDriving && game.City.IsOnFoot, "test drive did not end");
            Debug.Log("[NG Smoke] dealer ok: bought, delivered, test drive in and out");

            // Homes: buy the docks lock-up, go down to the docks, restart: you wake up there.
            p.Credits += 10_000;
            game.BuyHome(HomeID.DocksLockup);
            Need(Homes.Owns(HomeID.DocksLockup, p), "home not bought");
            game.City.Teleport(game.City.District.Center(new TileCoord(30, 43)), 0);
            Ticks(game, 5, dt);
            Need(game.HomeNow == HomeID.DocksLockup, "nearest home isn't the lock-up");
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
            Need((game.City.PlayerPosition - Homes.Spawn(HomeID.DocksLockup, game.City.District).Position).Length < 1, "didn't restart at the new home");
            Need(game.Hud.Minimap.HomesShown >= 2, "home not on the map");
            Debug.Log("[NG Smoke] homes ok: bought, nearest, restarted there, on the map");

            // Upgrades: the engine upgrade raises the top speed of the car parked outside.
            int own = game.OwnedCarIndex();
            Need(own >= 0, "no own car on the street");
            double top = game.City.Vehicles[own].Spec.MaxSpeed;
            p.Credits += 2_000;
            game.BuyUpgrade(UpgradeTrack.Speed);
            Need(game.City.Vehicles[own].Spec.MaxSpeed > top * 1.07, $"upgrade didn't change top speed ({top:0} -> {game.City.Vehicles[own].Spec.MaxSpeed:0})");
            Debug.Log($"[NG Smoke] upgrades ok: top speed {top:0} -> {game.City.Vehicles[own].Spec.MaxSpeed:0} pts/s");

            // Photo mode: from the pause menu, capture into the in-app gallery, see it, delete it.
            Need(PhotoGallery.Folder.StartsWith(Application.persistentDataPath, StringComparison.Ordinal), "gallery isn't in the app's data folder");
            var folder = Path.Combine("Logs", "smoke_photos");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            PhotoGallery.FolderOverride = folder;
            try
            {
                game.OpenPause();
                game.OpenPhotoMode();
                Need(game.Photo.IsOpen && game.Frozen, "photo mode didn't open");
                game.Photo.Distance = 8f;
                game.Photo.SetFilter(1);
                Ticks(game, 5, dt);
                int photos = p.Career.Photos;
                var path = game.CapturePhoto();
                Need(path != null && File.Exists(path), "photo not saved");
                Need(p.Career.Photos == photos + 1, "photo not counted");
                game.Photo.Close();
                Need(!game.Photo.IsOpen && game.Paused, "photo mode didn't return to the pause menu");
                game.ClosePause();
                game.OpenPhone(PhoneUI.App.Gallery);
                Ticks(game, 2, dt);
                Need(game.Phone.GalleryShown == 1, "gallery doesn't show the photo");
                game.Phone.ScriptView(path);
                Need(PhotoGallery.Delete(path) && !File.Exists(path), "photo not deleted");
                game.Phone.Open(PhoneUI.App.Gallery);
                Need(game.Phone.GalleryShown == 0, "deleted photo still listed");
                game.Phone.Close();
                Ticks(game, 10, dt);
            }
            finally
            {
                PhotoGallery.FolderOverride = null;
            }
            Debug.Log("[NG Smoke] photo ok: captured in app data, shown, deleted");

            // Trophies: what was just done unlocks with a toast; claiming pays.
            Ticks(game, 75, dt);
            Need(game.TrophiesAnnounced > 0, "no trophy toast");
            before = p.Credits;
            game.ClaimTrophy("photographer");
            Need(p.Credits == before + 100 && Achievements.IsClaimed("photographer", p), "trophy claim failed");
            Debug.Log($"[NG Smoke] trophies ok: {game.TrophiesAnnounced} announced, claimed Say cheese");

            // No controller: the touch controls stay up and no controller hints show.
            Need(!game.Pad.Active && game.Controls.Canvas.enabled, "touch controls hidden without a controller");
            Debug.Log($"[NG Smoke] controller ok: touch path (pad connected: {game.Pad.Connected})");

            // Street Challenge: Nova's ghost drives, the run is recorded, a finish saves the best ghost.
            Bootstrap.ScriptJobCameras = true;
            try
            {
                int week = StreetChallenge.Week(DateTime.UtcNow);
                game.StartJob(StreetChallenge.Def(week, game.City.District));
                Need(game.Missions.Active, "challenge didn't start");
                Need(game.JobCam.Active, "no job intro camera");
                game.JobCam.Skip();
                Need(!game.JobCam.Active, "intro not skippable");
                game.ScriptStick = new Vector2(0, 1);
                Ticks(game, 60, dt);
                var nova0 = game.Ghosts.NovaPosition;
                Ticks(game, 120, dt);
                game.ScriptStick = Vector2.zero;
                Need(game.Ghosts.NovaShown && (game.Ghosts.NovaPosition - nova0).magnitude > 5f, "Nova's ghost isn't driving");
                Need(game.Missions.Recording != null && game.Missions.Recording.Frames.Count >= 20, "run not recorded");
                for (int k = 0; k < 8 && game.Missions.Active; k++)
                {
                    var zones = game.Missions.ActiveZones();
                    if (zones.Count == 0) break;
                    game.City.Teleport(game.City.District.Zones[zones[0]].Rect.Center, 0);
                    Ticks(game, 4, dt);
                }
                Need(game.Missions.LastReport != null && game.Missions.LastReport.Success, "challenge didn't finish");
                Need(game.Missions.GhostSaved && p.Challenge.Ghost != null && p.Challenge.Ghost.Frames.Count >= 20, "best ghost not kept");
                Need(game.JobCam.Active, "no job outro camera");
                game.JobCam.Skip();
                Need(game.Results.IsOpen, "results not shown after the outro");
                game.Results.Close();
                Ticks(game, 10, dt);
                var back = SaveCodec.Decode(SaveBridge.Read(SaveCodec.UnityProgressKey));
                Need(back?.Challenge.Ghost != null && back.Challenge.Ghost.Frames.Count == p.Challenge.Ghost.Frames.Count, "ghost not saved");
                Debug.Log($"[NG Smoke] ghost ok: Nova drove, recorded {p.Challenge.Ghost.Frames.Count} frames, saved; job cameras skip");
            }
            finally
            {
                Bootstrap.ScriptJobCameras = false;
            }

            // Adaptive quality: slow frames step it down, quick ones bring it back.
            var q = game.Quality;
            q.Reset();
            for (int i = 0; i < 240; i++) q.Tick(1f / 22f, 60, true);
            int low = q.Level;
            for (int i = 0; i < 2400; i++) q.Tick(1f / 120f, 60, true);
            Need(low > 0 && q.Level < low, $"adaptive quality didn't step (down to {low}, back to {q.Level})");
            q.Reset();
            Debug.Log($"[NG Smoke] quality ok: stepped down to {low}, back up to 0 after quick frames");

            // Accessibility: each switch applies live and is saved.
            game.OpenSettings();
            game.Settings.ScriptToggleReducedMotion();
            game.Settings.ScriptToggleSubtitles();
            game.Settings.ScriptToggleHighContrast();
            game.Settings.ScriptToggleColourBlind();
            game.Session.ChangeSettings(x => x.TextScale = 1.3f);
            Need(Fader.ReducedMotion && game.ReducedMotion && game.Hud.Subtitles && game.Hud.HighContrast && Ui.ColourBlind, "accessibility not applied");
            Need(Mathf.Approximately(Ui.TextScale, 1.3f), "text size not applied");
            var saved = SaveCodec.DecodeSettings(SaveBridge.Read(SaveCodec.UnitySettingsKey));
            Need(saved != null && saved.ReducedMotion && saved.Subtitles && saved.HighContrastHud && saved.ColourBlindMarkers && Mathf.Approximately(saved.TextScale, 1.3f), "accessibility not saved");
            game.Hud.Caption("[Test]");
            Need(game.Hud.LastCaption == "[Test]", "captions don't show");
            game.Settings.ScriptToggleReducedMotion();
            game.Settings.ScriptToggleSubtitles();
            game.Settings.ScriptToggleHighContrast();
            game.Settings.ScriptToggleColourBlind();
            game.Session.ChangeSettings(x => x.TextScale = 1f);
            game.Settings.Close();
            Ticks(game, 10, dt);
            Need(!Fader.ReducedMotion && !Ui.ColourBlind && Mathf.Approximately(Ui.TextScale, 1f), "accessibility didn't switch back");
            Debug.Log("[NG Smoke] accessibility ok: reduced motion, subtitles, high contrast, colour-blind markers, text size");
            game.Weather.Release();
        }
    }
}
#endif
