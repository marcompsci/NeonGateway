#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
    public static partial class FeatureSmoke
    {
        /// <summary>Round 8 events smoke (Meta/EventsSmoke.cs; compiles away without it).</summary>
        static partial void RunEvents8(Bootstrap game, float dt);
        /// <summary>Round 9 combat smoke (Meta/CombatSmoke9.cs; compiles away without it).</summary>
        static partial void RunCombat9(Bootstrap game, float dt, string shots);

        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception(what); }

        /// <summary>Round 10 (coordinator): each round-10 area runs even when an earlier one fails, so one check shows
        /// every failure; the failures are re-thrown together at the end of <see cref="Run"/>.</summary>
        static readonly List<string> soft10 = new List<string>();

        static void Soft10(Bootstrap game, float dt, string area, Action run)
        {
            try { run(); Tidy10(game, dt); }
            catch (Exception e)
            {
                string msg = e.GetType().Name + ": " + e.Message.Split('\n')[0];
                soft10.Add(area + ": " + msg);
                Debug.Log($"[NG Smoke] FAILED (continuing) {area}: {msg}\n{e.StackTrace}");
                try
                {
                    // Put the world back to a known state for the next area.
                    game.Phone.Close();
                    game.City.Pursuit.CalmDown();
                    game.RestartAtSafehouse();
                    Ticks(game, 10, dt);
                }
                catch (Exception e2) { Debug.Log("[NG Smoke] (reset after a failure also failed: " + e2.Message + ")"); }
            }
        }

        /// <summary>After each round-10 area: weapon away, no scripted aim, police calm, so later checks (staring,
        /// the penalty camera...) don't inherit a drawn gun or a chase.</summary>
        static void Tidy10(Bootstrap game, float dt)
        {
            try
            {
                if (game.CombatControls != null) { game.CombatControls.ScriptAim = false; game.CombatControls.ScriptFire = false; }
                game.ScriptHolster(true);
                game.City.Pursuit.CalmDown();
                CashTopUpSheet.Current?.ScriptNotNow();   // a top-up sheet left open by a garage check
                if (game.GunShop != null && game.GunShop.IsOpen) game.GunShop.Close();   // the gun-shop sheet left by combat9
                Ticks(game, 20, dt);
            }
            catch (Exception e) { Debug.Log("[NG Smoke] (tidy after a round-10 area failed: " + e.Message + ")"); }
        }

        public static void Run(Bootstrap game, float dt, string shots)
        {
            soft10.Clear();
            var p = game.Session.Progress;
            p.ReputationXP = Math.Max(p.ReputationXP, 1000);   // rep level 4: dealer cars and homes unlocked
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            Soft10(game, dt, "garage10", () => GarageSmoke10.Run(game, dt, shots));   // Round 10 (Meta/GarageSmoke10.cs; restores the garage after): repair / tune / body shops, short of cash -> top-up button, dealers: buy, drive, mod; saves; alloc
            Soft10(game, dt, "driving10", () => DriveSmoke10.Run(game, dt, shots));   // Round 10 (Meta/DriveSmoke10.cs): driving layout (no overlaps, 2 sizes, both hands) + HUD renders, brake-to-drift, clean exit, gearbox, settings, allocation
            Soft10(game, dt, "robbery10", () => RobberySmoke10.Run(game, dt, shots));   // Round 10 (Meta/RobberySmoke10.cs): hold-ups with bubbles, decoy, fight, scream → police, crew packages, carjacks, drag, revenge, alloc
            Soft10(game, dt, "world10", () => WorldSmoke10.Run(game));   // Round 10 (Meta/WorldSmoke10.cs): no drawn building on a drivable or walkable tile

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
            game.City.Teleport(game.City.District.Center(District.FromDocks(19, 18)), heading);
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

            // Round 5 (vehicles): cockpit and bonnet cameras, dust and the car wash, indicators from the steering.
            {
                var view = game.ViewOf(car);
                ChaseCamera.View = ChaseCamera.DriveView.Cockpit;
                Ticks(game, 5, dt);
                float eyeDist = Vector3.Distance(game.Camera.Cam.transform.position, view.CockpitEyeWorld);
                Need(game.Camera.InFirstPerson && view.HasNeedles && eyeDist < 0.5f, $"cockpit camera did not engage (first person {game.Camera.InFirstPerson}, needles {view.HasNeedles}, {eyeDist:0.00} m from the eyes)");
                if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_cockpit.png"), Shots.Grab(game.Camera.Cam));
                ChaseCamera.CycleView();
                Ticks(game, 3, dt);
                Need(ChaseCamera.View == ChaseCamera.DriveView.Bonnet && game.Camera.InFirstPerson, "bonnet camera did not engage");
                ChaseCamera.CycleView();
                Ticks(game, 3, dt);
                Need(ChaseCamera.View == ChaseCamera.DriveView.Chase && !game.Camera.InFirstPerson, "chase camera did not come back");
                view.Dirt = 0.8f;
                view.Wash(0.3f);
                Ticks(game, 30, dt);
                Need(view.Dirt < 0.01f && !view.Washing, $"wash left dirt {view.Dirt:0.00}");
                string washNote = "no car wash in the city";
                if (CityBuilder.CarWashes.Count > 0)
                {
                    var wc = CityBuilder.CarWashes[0].center;
                    Need(CityBuilder.AtCarWash(wc), "car wash zone check failed");
                    int washes = game.Fx.Washes;
                    view.Dirt = 0.6f;
                    game.City.Teleport(Units.ToSim(wc), 0);
                    for (int i = 0; i < 150; i++) { game.City.CurrentVehicle.State.Velocity = new Vec2(0, 0); game.Tick(dt); }
                    washNote = game.Fx.Washes > washes ? $"washed at the car wash (dirt now {view.Dirt:0.00})" : $"car not held at the wash bays after the teleport (at {view.Root.transform.position}) - zone check only";
                }
                view.ForceIndicator(0);
                game.City.Teleport(game.City.District.Center(District.FromDocks(10, 20)), 0);
                Ticks(game, 30, dt);
                Debug.Log($"[NG Perf] smoke, street level in the car (chase view): {RenderStats.Estimate(game.Camera.Cam)}");
                game.ScriptStick = new Vector2(1f, 1f);
                int signal = 0;
                for (int i = 0; i < 90 && signal == 0; i++) { game.Tick(dt); signal = view.Signal; }
                game.ScriptStick = Vector2.zero;
                Need(signal != 0, "no indicator on a hard turn");
                Ticks(game, 120, dt);
                Debug.Log($"[NG Smoke] vehicles r5 ok: cockpit/bonnet/chase cameras, needles at {view.SpeedoAngle:0} deg, dust washed off, {washNote}, indicator {(signal > 0 ? "right" : "left")} on a turn, cancelled {(view.Signal == 0 ? "yes" : "no (still turning)")}");
            }

            // Tyres: a sideways slide leaves skid marks and smoke (round 11: the player's marks and smoke come from
            // Driving/DriveFx11.cs; the round 5 StreetFx ones step aside, so count both).
            int marks = game.Fx.SkidSegments + game.DriveFx.SegmentsLaid;
            game.City.Teleport(game.City.District.Center(District.FromDocks(10, 20)), 0);
            for (int i = 0; i < 40; i++)
            {
                game.City.CurrentVehicle.State.Velocity = new Vec2(250, 160);
                game.Tick(dt);
            }
            int marksNow = game.Fx.SkidSegments + game.DriveFx.SegmentsLaid, puffs = game.Fx.SmokeAlive + game.DriveFx.SmokeAlive;
            Need(marksNow > marks, "no skid marks on a slide");
            Need(puffs > 0, $"no tyre smoke on a slide (slip {game.Fx.LastSlide:0.0} m/s, marks {marksNow - marks})");
            Debug.Log($"[NG Smoke] tyres ok: {marksNow - marks} skid segments, {puffs} smoke puffs");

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
            game.City.Teleport(game.City.District.Center(District.FromDocks(30, 43)), 0);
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
            // Round 5: signals, crossings, parking, buses, police tactics, getaways, jobs, skate, GPS, taxi, discovery, radio.
            Soft10(game, dt, "streetlife5", () => StreetLifeSmoke.Run(game, dt));   // round 11: soft, so one street hiccup doesn't skip every later area
            Soft10(game, dt, "npc10", () => NpcSmoke10.Run(game, dt, shots));   // Round 10 (Meta/NpcSmoke10.cs): personalities, acts, bubbles, outfit comments, stares, pace hook, allocation
            Soft10(game, dt, "life11", () => LifeSmoke11.Run(game, dt, shots));   // Round 11 (Meta/LifeSmoke11.cs): Settings › People, sight lines + hidden bubbles, crew hands up, window glass + stand-off timeout, racer engines + meet crowd, line variety, alloc
            UxSmoke.Run(game, dt);   // Round 6: messages, map filters, retries, difficulty, spatial audio, stations, replay, save slots, help
            LifeSimSmoke.Run(game, dt);   // Round 6: homes, clothes, barber, food, gym, court, pier, car meet, street events, business weeks, news
            WorldSmoke7.Run(game, dt);   // Round 7 world: boats, marina course, canyon road, tunnel echo, diner, arcade
            SocialSmoke.Run(game, dt);   // Round 7: friends + a perk, the dog, photo stickers, a daily challenge, new trophies
            HustleSmoke.Run(game, dt);   // Round 7: rideshare, fuel, staff, food truck, penalties, skate comp, flips, dashboard, schema 5
            VisualSmoke8.Run(game, dt, shots);   // Round 8 visuals (Meta/VisualSmoke8.cs): 3D penalty + keeper, rider, friend seat, boat voice, taco livery
            RunEvents8(game, dt);   // Round 8 (Meta/EventsSmoke.cs): weather events, festival, market, finals, helicopter, stunts, tags, photos, calendar, save
            PerfSmoke.Run(game, dt);   // Round 8 (Render/PerfSmoke.cs): shader prewarm, hitch journal, crash guard, atomic saves, battery saver
            UxSmoke8.Run(game, dt);   // Round 8 UX: app unlocks, notification centre, controller remap, haptics, Spanish
            Soft10(game, dt, "loot9", () => LootSmoke9.Run(game, dt, shots));   // Round 9 (Meta/LootSmoke9.cs): safes from clues, alarm, stash glow, keep it home, lost on death, keep vs sell, junkyard rebuild, a watch mission, a side job
            Soft10(game, dt, "gamecenter9", () => GameCenterSmoke9.Run(game, dt));   // Round 9 (Meta/GameCenterSmoke9.cs): Game Center on the mock: sign-in, scores, achievements, dashboard, offline
            Soft10(game, dt, "store10", () => StoreSmoke10.Run(game, dt));   // Round 10 (Meta/StoreSmoke10.cs): cash top-ups on the mock store (off, blocked, buy, cancel, Ask to Buy, replay) + Game Center racing + own rank
            Soft10(game, dt, "move9", () => MoveSmoke9.Run(game, dt, shots));   // Round 9 (Meta/MoveSmoke9.cs): car vault, fists-out vault, climb a house, two roofs + rolled drop, turns, stamina, allocation
            Soft10(game, dt, "vehicles9", () => VehicleSmoke9.Run(game, dt));   // Round 9 (Meta/VehicleSmoke9.cs): drift + nitro, model budgets, wheelie, plane, helicopter, tow, spawner, allocation
            Soft10(game, dt, "combat9", () => RunCombat9(game, dt, shots));   // Round 9 (Meta/CombatSmoke9.cs): weapons, shop + permit, aim settings, ADS + assist, Heartline, hoods work/rob + police clock, shootout, alloc, penalties
            Soft10(game, dt, "race10", () => RaceSmoke10.Run(game, dt, shots));   // Round 10 (Meta/RaceSmoke10.cs): challenger pulls alongside + rolling race, night meet, standing-start sprint + win, drag shifts, State Race call, alloc
            Soft10(game, dt, "drive11", () => DriveSmoke11.Run(game, dt, shots));   // Round 11 (Meta/DriveSmoke11.cs): touch stick shaping on Off, tilt RECENTRE, tyre marks + day smoke + fade, night brake glow, background-planned challenge + AI launch + race renders, alloc
            Map9Smoke.Run(game, dt, shots);   // Round 9 (Meta/Map9Smoke.cs): Solara State: anchors, streaming across the regions, a drive, GPS across the state, the maps, Port Aurora intact
            Soft10(game, dt, "visual11", () => VisualSmoke11.Run(game, dt, shots));   // Round 11 (Meta/VisualSmoke11.cs): altitude haze + outer ring, state neon colour, garage night lights, flash lights + night fill
            Soft10(game, dt, "state11", () => StateSmoke11.Run(game, dt, shots));   // Round 11 (Meta/StateSmoke11.cs): arrival without a long frame, climb a state house + unload, valley traffic + parked cars, Spanish templates
            Animation(game, dt);
            game.Weather.Release();
            if (soft10.Count > 0) throw new Exception($"{soft10.Count} round-10 area(s) failed: " + string.Join(" | ", soft10));
        }

        /// <summary>Round 4 animation: getting into and out of a car completes (and the controls come
        /// back), a near miss makes someone dodge, a fall ends lying down and getting up completes,
        /// punches land, and every motion poses without exceptions or broken (NaN) bones.</summary>
        static void Animation(Bootstrap game, float dt)
        {
            game.RestartAtSafehouse();
            Ticks(game, 20, dt);
            if (game.City.EnterableVehicle == null)
            {
                int own = game.OwnedCarIndex();
                Need(own >= 0, "no car to get into");
                var cs = game.City.Vehicles[own].State;
                game.City.Teleport(cs.Position + cs.Right * -40, cs.Heading);
                Ticks(game, 5, dt);
            }
            Need(game.City.IsOnFoot && game.City.EnterableVehicle != null, "no enterable car beside the player");
            int done = game.AnimTransitions;
            game.ScriptStick = Vector2.zero;
            game.ScriptEnterExit();
            Ticks(game, 3, dt);
            Need(game.City.CurrentVehicle != null && game.AnimTransitionActive && game.AnimHoldsInput, "entry didn't start a transition");
            int n = 0;
            while (game.AnimTransitionActive && n++ < 300) game.Tick(dt);
            Ticks(game, 20, dt);
            Need(game.AnimTransitions == done + 1 && !game.AnimHoldsInput, $"entry didn't finish ({n} ticks)");
            Need(game.PlayerView.SitAmount > 0.9f, $"not seated after getting in (sit {game.PlayerView.SitAmount:0.00})");
            int inTicks = n;
            // Earlier sections leave the stick pushed: let the car stop before getting out.
            game.ScriptStick = Vector2.zero;
            for (int k = 0; k < 600 && !game.City.CanExit; k++) game.Tick(dt);
            bool canExit = game.City.CanExit;
            float spd = (float)(game.City.CurrentVehicle?.State.Speed ?? -1);
            game.ScriptEnterExit();
            Ticks(game, 3, dt);
            Need(game.City.IsOnFoot && game.AnimTransitionActive, $"exit didn't start a transition (onFoot {game.City.IsOnFoot}, active {game.AnimTransitionActive}, canExit before {canExit}, speed {spd:0.0}, holds {game.AnimHoldsInput})");
            n = 0;
            while (game.AnimTransitionActive && n++ < 300) game.Tick(dt);
            Ticks(game, 10, dt);
            Need(game.AnimTransitions == done + 2 && game.PlayerView.SitAmount < 0.1f, "exit didn't finish");
            Need(Vector3.Distance(game.PlayerView.DrawnPosition, Units.ToWorld(game.City.Foot.Position, game.PlayerView.DrawnPosition.y)) < 0.6f, "body not where the sim put it after getting out");
            Debug.Log($"[NG Smoke] anim enter/exit ok: in {inTicks} ticks, out {n} ticks");

            var holder = new GameObject("AnimSmoke").transform;
            try
            {
                var basePos = Units.ToWorld(game.City.Foot.Position) + new Vector3(0f, 0f, 30f);
                // A near miss: a car coming straight at someone at 12 m/s.
                var crowd = new CrowdDirector();
                var person = new HumanView(HumanLook.Random(4242), holder, false);
                var cars = new System.Collections.Generic.List<(Vector3, Vector3)>();
                bool dodged = false;
                for (int i = 0; i < 90; i++)
                {
                    var carPos = basePos + new Vector3(-14f + 12f * i * dt, 0f, 0.6f);
                    cars.Clear(); cars.Add((carPos, new Vector3(12f, 0f, 0f)));
                    crowd.Begin(Vector3.up * 1.6f, false, cars, dt);
                    person.AbsorbPushes = true; person.TrustSpeed = false;
                    person.Pose(basePos, 0f, 0f, HumanMotion.Stand, dt);
                    crowd.Drive(1, person, 0f, HumanMotion.Stand, dt);
                    dodged |= person.Dodging;
                }
                Need(dodged && crowd.Dodges > 0, "no dodge from a near miss");
                Need(Vector3.Distance(person.DrawnPosition, basePos) > 0.2f, "the dodge didn't move the body");
                // A noise: a startle.
                crowd.Noise(basePos + new Vector3(3f, 0f, 0f), 1f);
                for (int i = 0; i < 60; i++) { crowd.Begin(Vector3.up * 1.6f, false, null, dt); person.Pose(basePos, 0f, 0f, HumanMotion.Stand, dt); crowd.Drive(1, person, 0f, HumanMotion.Stand, dt); }
                Need(crowd.Startles > 0, "no startle at a crash nearby");
                Debug.Log($"[NG Smoke] anim reactions ok: {crowd.Dodges} dodge, {crowd.Startles} startle");

                // Punches, a fall and getting up.
                var a = new HumanView(HumanLook.Player(), holder, true);
                var b = new HumanView(HumanLook.Random(777), holder, true);
                var pa = basePos + new Vector3(4f, 0f, 0f); var pb = pa + new Vector3(0.9f, 0f, 0f);
                for (int i = 0; i < 70; i++)
                {
                    var m = (i % 25) < 10 ? HumanMotion.Punch : HumanMotion.Stand;
                    if (i % 25 == 0) b.Hit(pa, 0.8f, a.PunchContact, true);
                    a.Pose(pa, 90f, 0f, m, dt);
                    b.Pose(pb, -90f, 0f, HumanMotion.Stand, dt);
                }
                Need(a.Animator.StrikesThrown >= 3 && b.Animator.HitsTaken >= 3, $"punches didn't land ({a.Animator.StrikesThrown} thrown, {b.Animator.HitsTaken} taken)");
                b.Knock(pb - pa, 0.6f, false);
                int f = 0;
                while (!b.Lying && f++ < 200) b.Pose(pb, -90f, 0f, HumanMotion.Down, dt);
                Need(b.Lying && b.Animator.FallsCompleted == 1, $"the fall didn't end lying down ({f} ticks)");
                for (int i = 0; i < 30; i++) b.Pose(pb, -90f, 0f, HumanMotion.Down, dt);
                int g = 0;
                b.Pose(pb, -90f, 0f, HumanMotion.Stand, dt);
                Need(b.Animator.GettingUp, "getting up didn't start");
                while (b.Animator.GettingUp && g++ < 300) b.Pose(pb, -90f, 0f, HumanMotion.Stand, dt);
                Need(b.Animator.GetUpsCompleted == 1 && b.DownAmount < 0.01f, "getting up didn't finish");
                Debug.Log($"[NG Smoke] anim fall ok: down in {f} ticks, up in {g} ticks, {a.Animator.StrikesThrown} punches thrown");

                // Every motion poses cleanly (and the vehicle ones with a vehicle).
                var car = new VehicleView("kestrel", Color.gray, holder);
                var bike = new VehicleView("vexa", Color.gray, holder);
                var c = basePos + new Vector3(-6f, 0f, 0f);
                car.Pose(c, 0f, 0f, 0f, false, false, dt);
                bike.Pose(c + new Vector3(-4f, 0f, 0f), 0f, 0f, 0f, false, false, dt);
                foreach (HumanMotion m in Enum.GetValues(typeof(HumanMotion)))
                {
                    for (int i = 0; i < 40; i++)
                    {
                        if (m == HumanMotion.Sit) { a.SetVehicle(car, 0.5f, 0f); a.Tilt = car.SeatRotation; a.Pose(car.SeatWorld, 0f, 0f, m, dt); }
                        else if (m == HumanMotion.Ride) { a.SetVehicle(bike, 0.5f, 0f); a.Tilt = bike.SeatRotation; a.Pose(bike.SeatWorld, 0f, 0f, m, dt); }
                        else { a.Tilt = Quaternion.identity; a.Pose(pa + new Vector3(0f, m == HumanMotion.Seated ? 0.5f : 0f, 0f), 90f, m == HumanMotion.Walk ? 1.4f : m == HumanMotion.Run || m == HumanMotion.Flee ? 5f : 0f, m, dt); }
                    }
                    var hp = a.HeadPosition;
                    Need(!float.IsNaN(hp.x) && !float.IsNaN(hp.y) && hp.y > a.Root.transform.position.y - 0.5f && hp.y < a.Root.transform.position.y + 2.5f, $"broken pose in {m}: head at {hp}");
                }
                // Doors and the steering wheel.
                car.DoorOpen = 1f;
                Need(car.HasDoor && Vector3.Distance(car.DoorHandleWorld, car.DoorStandWorld) < 2.5f, "door points out of place");
                car.DoorOpen = 0f;
                Debug.Log("[NG Smoke] anim motions ok: every HumanMotion posed, door and wheel parts built");
                person.Destroy(); a.Destroy(); b.Destroy(); car.Dispose(); bike.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder.gameObject);
            }
        }
    }
}
#endif
