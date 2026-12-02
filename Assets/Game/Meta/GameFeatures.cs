using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 3 of the game, wired into the street loop: weather, car damage, tyre and light effects, the Street
    /// Challenge ghosts, the dealership and test drives, homes, upgrades and the mechanic, trophies and records,
    /// photo mode, job cameras, accessibility, game controllers and adaptive quality. Bootstrap.cs calls the
    /// hooks below (InitFeatures, the three ticks, AfterStep, JobFinished...); the phone and the smoke test use
    /// the public methods.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public WeatherView Weather { get; private set; }
        public StreetFx Fx { get; private set; }
        public GhostRacer Ghosts { get; private set; }
        public JobCamera JobCam { get; private set; }
        public PhotoMode Photo { get; private set; }
        public GamepadInput Pad { get; private set; }
        public AdaptiveQuality Quality { get; private set; }
        public CityBuilder CityView => cityBuilder;
        /// <summary>Home positions (sim points) for the maps.</summary>
        public readonly List<Vec2> HomeSpots = new List<Vec2>();
        /// <summary>Cars and people drawn last frame (the performance overlay).</summary>
        public int CarsDrawn => carsDrawn;
        public int PeopleDrawn => peopleDrawn;
        public int TrophiesAnnounced { get; private set; }

        CityBuilder cityBuilder;
        int carsDrawn, peopleDrawn;
        double statsDriven, statsRun, wearDriven;
        int wearKnocks, lastKnocks;
        float wearClock, trophyClock, perfClock, shake;
        bool reducedMotion;
        RadioTrack shownTrack;
        int testDriveIndex = -1;
        float testDriveLeft;
        int lastWarned;
        /// <summary>Dents on street cars the player has driven (their own cars keep theirs in the garage).</summary>
        readonly Dictionary<int, DamageState> damageOf = new Dictionary<int, DamageState>();
        readonly List<Achievement> unlocked = new List<Achievement>(4);

        // Round 8 hooks (implemented in Meta/EventsFeatures.cs; they compile away without it).
        partial void InitEvents();
        partial void CloseEvents();
        partial void ResetEvents();
        partial void StreetTickEvents(float dt);
        partial void TickEvents(float dt);
        partial void LateEvents(float dt, float realDt);
        // Round 9 loot hooks (implemented in Loot/LootFeatures.cs).
        partial void InitLoot();
        partial void CloseLoot();
        partial void ResetLoot();
        partial void StreetTickLoot(float dt);
        partial void TickLoot(float dt);
        partial void StepLoot(List<CityEvent> events);
        // Round 10 NPC life hooks (implemented in People10/BootstrapNpc10.cs).
        partial void InitNpc10();
        partial void CloseNpc10();
        partial void ResetNpc10();
        partial void StepNpc10(List<CityEvent> events);
        partial void LateNpc10(float dt, float realDt);
        // Round 10 garage hooks (implemented in Garage/GarageFeatures.cs).
        partial void InitGarage10();
        partial void CloseGarage10();
        partial void ResetGarage10();
        partial void StreetTickGarage10(float dt);
        partial void TickGarage10(float dt);
        partial void GarageLook(VehicleView view, int slot);
        // Round 10 racing hooks (implemented in Racing/RacingFeatures.cs).
        partial void InitRacing10();
        partial void CloseRacing10();
        partial void ResetRacing10();
        partial void StreetTickRacing10(float dt);
        partial void TickRacing10(float dt);
        partial void LateRacing10(float dt, float realDt);
        partial void StepRacing10(List<CityEvent> events);

        void InitFeatures()
        {
            Weather = new WeatherView(world, cityBuilder, sky);
            Fx = new StreetFx(world);
            // A finished car wash cleans the sim's dirt too, not only the paint on screen.
            Fx.Washed += _ => City.SetPlayerDirt(0);
            Ghosts = new GhostRacer(world);
            JobCam = new JobCamera(menus);
            Photo = new PhotoMode(menus);
            Pad = new GamepadInput();
            Quality = new AdaptiveQuality();
            InitRound5();
            InitLifeSim();
            InitWorld7();   // Round 7 (Meta/WaterFeatures.cs): boats, the marina, courses, the arcade cabinet
            InitHustle();   // Round 7 (Meta/HustleFeatures.cs)
            InitSocial();   // Round 7 (Meta/SocialFeatures.cs): friends, the dog, photo stickers, challenges
            InitEvents();   // Round 8 (Meta/EventsFeatures.cs): weather events, festival, night market, league, helicopter, stunts, tags, calendar
            InitLoot();   // Round 9 (Loot/LootFeatures.cs): safes, stashes, side jobs, stolen cars, junkyards, watches, keep it home
            InitVehicles9();   // Round 9 (Vehicles/Vehicles9Features.cs): arcade handling, nitro, exotics, bikes, aircraft, towing
            InitNpc10();   // Round 10 (People10/BootstrapNpc10.cs): NPC personalities, acts, chatter, outfit comments, stares
            InitDriving10();   // Round 10 (Driving/DrivingFeatures10.cs): real-feeling handling, drift skill, driving settings, cluster layout
            InitGarage10();   // Round 10 (Garage/GarageFeatures.cs): repair, tuning and body shops, dealers, builds on the street
            InitRacing10();   // Round 10 (Racing/RacingFeatures.cs): street-race challenges, night meets, side missions, the State Race
            Photo.FilterChanged += f => sky.SetGrade(f);
            Photo.CaptureTapped += () => CapturePhoto();
            Photo.Closed += () =>
            {
                sky.SetGrade(0);
                if (State != Mode.Playing) return;
                Hud.SetVisible(true);
                Camera.Snap();
                OpenPause();
            };
            RefreshHomes();
        }

        /// <summary>Leaving for the title: nothing left running.</summary>
        void CloseFeatures()
        {
            JobCam.Cancel();
            Photo.Close();
            Ghosts.Hide();
            EndTestDrive(false);
            CloseRound5();
            CloseLifeSim();
            CloseWorld7();
            CloseHustle();
            CloseSocial();
            CloseEvents();
            CloseLoot();   // Round 9
            CloseGarage10();   // Round 10
            CloseRacing10();   // Round 10
            CloseVehicles9();
            CloseNpc10();   // Round 10
        }

        /// <summary>A new game rebuilds the city: forget per-car state and effects.</summary>
        void ResetFeatures()
        {
            EndTestDrive(false);
            damageOf.Clear();
            Fx.Detach(world);
            Fx.ClearMarks();
            Ghosts.Hide();
            JobCam.Cancel();
            ResetRound5();
            ResetLifeSim();
            ResetWorld7();
            ResetHustle();
            ResetSocial();
            ResetEvents();
            ResetLoot();   // Round 9
            ResetVehicles9();
            ResetNpc10();   // Round 10
            ResetGarage10();   // Round 10 (after the hangar is re-placed)
            ResetRacing10();   // Round 10
            RefreshHomes();
        }

        // MARK: Ticks

        /// <summary>Before the fixed steps: the game controller (moves, buttons, menus).</summary>
        void PollPad()
        {
            Pad.Poll();
            if (!Pad.Connected && !Pad.Active) return;
            if ((Pad.EnterExit || Pad.Back) && JobCam.Active) { JobCam.Skip(); return; }
            if (Pad.Pause) { if (Photo.IsOpen) Photo.Close(); else if (Pause.IsOpen) ClosePause(); else if (Phone.IsOpen) Phone.Close(); else OpenPause(); }
            if (Pad.Phone && State == Mode.Playing) { if (Phone.IsOpen) Phone.Close(); else OpenPhone(); }
            if (Pad.Back)
            {
                if (Photo.IsOpen) Photo.Close();
                else if (Settings.IsOpen) Settings.Close();
                else if (Phone.IsOpen) { if (Phone.Current != PhoneUI.App.Home) Phone.Open(PhoneUI.App.Home); else Phone.Close(); }
                else if (Pause.IsOpen) ClosePause();
                else if (Results.IsOpen) Results.Close();
            }
            if (State != Mode.Playing || Frozen) return;
            if (Pad.EnterExit) wantEnterExit = true;
            if (Pad.Punch) wantStrike = Strike.Jab;
            if (Pad.Radio) CycleStation();
            // Round 7: the shoulder button uses the place prompt on screen (go inside, eat, gym, court, fishing, meet).
            if (Pad.Use && LifeUi != null && LifeUi.PromptShown != null) UseLifePrompt();
            else if (Pad.Use && HustleUi != null && HustleUi.PromptShown != null) UseHustlePrompt();   // Round 7: pitch, fuel, truck, tow
            else if (Pad.Use && LootUi != null && LootUi.PromptShown != null) UseLootPrompt();   // Round 9: break in, safes, stashes, keep or sell
            if (Pad.Look != Vector2.zero)
            {
                var s = Session.Settings;
                float k = 140f * Time.unscaledDeltaTime;
                Camera.Orbit(Pad.Look.x * k * s.CameraSensitivity, (s.InvertLook ? -Pad.Look.y : Pad.Look.y) * 0.5f * k * s.CameraSensitivity);
            }
        }

        /// <summary>Only while the street runs: the test-drive clock and car wear.</summary>
        void FeaturesStreetTick(float dt)
        {
            if (testDriveIndex >= 0)
            {
                testDriveLeft -= dt;
                int secs = Mathf.CeilToInt(testDriveLeft);
                if (secs <= 10 && secs > 0 && secs != lastWarned && (secs == 10 || secs <= 3)) { lastWarned = secs; Hud.Toast($"Test drive: {secs} s left", Ui.Sunset); }
                if (testDriveLeft <= 0 || City.CurrentVehicleIndex != testDriveIndex) EndTestDrive(true);
            }
            StreetTickRound5(dt);
            StreetTickLifeSim(dt);
            StreetTickWorld7(dt);
            StreetTickHustle(dt);
            StreetTickVehicles9(dt);   // Round 9
            StreetTickSocial(dt);
            StreetTickEvents(dt);   // Round 8
            StreetTickLoot(dt);   // Round 9
            StreetTickRacing10(dt);   // Round 10: challenges, meets, start lines, the State Race call
            StreetTickGarage10(dt);   // Round 10: the garage bay prompt, builds' handling on the street
            wearClock += dt;
            if (wearClock >= 5f)
            {
                wearClock = 0;
                ApplyWear();
            }
        }

        /// <summary>Every frame, frozen or not.</summary>
        void FeaturesTick(float dt)
        {
            var s = Session.Settings;
            TickRound5(dt);
            TickLifeSim(dt);
            TickWorld7(dt);
            TickHustle(dt);
            TickEvents(dt);   // Round 8: before the weather view (storms force the rain)
            TickLoot(dt);   // Round 9: loot prompts, rooms, the alarm
            TickGarage10(dt);   // Round 10: the garage prompt and sheet
            TickRacing10(dt);   // Round 10: race HUD, prompts
            RobberyTick10(dt);   // Round 10 (Robbery/RobberyFeatures.cs): hold-ups, carjacks, bystanders, the police clock
            TickVehicles9(dt);   // Round 9
            SocialUi.Tick(dt);
            Decor.Tick(dt);
            Weather.Tick(dt, Camera.Cam, Session.Progress.PlaytimeSeconds, s.ClearWeatherOnly, reducedMotion);
            City.Weather = Weather.SimWeather;
            cityBuilder.TickNeon(sky.Night, Time.realtimeSinceStartup);
            if (Quality.Tick(dt, Application.targetFrameRate > 0 ? Application.targetFrameRate : s.FrameRate, s.AdaptiveQuality)) ApplyQuality();

            bool playing = State == Mode.Playing;
            if (playing && !Frozen)
            {
                Controls.SetVisible(!Pad.Active);
                trophyClock += dt;
                if (trophyClock > 1f) { trophyClock = 0; AnnounceTrophies(); }
            }
            Hud.PadPrompts(playing ? Pad.Prompts(City.CurrentVehicle != null, Frozen) : null);
            Pad.KeepFocus(TopMenu(), dt);
            // Radio track names as subtitles.
            if (Hud.Subtitles && Audio.RadioAudible && Audio.NowPlaying != null && !ReferenceEquals(Audio.NowPlaying, shownTrack))
            {
                shownTrack = Audio.NowPlaying;
                Hud.NowPlaying(Audio.StationName, shownTrack);
            }
            perfClock -= dt;
            if (perfClock <= 0)
            {
                perfClock = 0.5f;
                Hud.Perf(s.PerfOverlay && playing ? $"{Quality.Fps:0} fps  {Quality.AverageMs:0.0} ms  ·  people {peopleDrawn}  cars {carsDrawn}  ·  quality {Quality.Level}/{AdaptiveQuality.Levels - 1}{(Weather.Raining ? "  ·  rain" : "")}\n{PerfLog.Overlay}" : null);
            }
        }

        /// <summary>After the street is drawn: ghosts, effects, and whoever has the camera (photo mode, a job move, a shake).</summary>
        void FeaturesLateTick(float dt, float realDt)
        {
            // The weekly challenge's Nova, or a race rival (Round 5), as a ghost car.
            if (Missions.Active && (Missions.Def.Id == MissionID.StreetChallenge || Missions.Def.Id == MissionID.StreetRace))
                Ghosts.Update(Missions.RivalGhost, Missions.BestGhost, Missions.ElapsedNow, dt);
            else Ghosts.Hide();
            LateRound5(dt);
            LateWorld7(dt);
            LateSocial(dt, realDt);
            LateEvents(dt, realDt);   // Round 8: the helicopter, rival ghosts, a car in the air
            LateVehicles9(dt, realDt);   // Round 9: nitro HUD, camera kick, tow, bikes, aircraft, sky
            LateNpc10(dt, realDt);   // Round 10: speech bubbles follow heads, the walking-hands budget
            LateRacing10(dt, realDt);   // Round 10: gates, racers' paint, the meet, race GPS
            LateDriving10(dt, realDt);   // Round 10: driving layout, dash, camera lean, revs / squeal / turbo, brake glow
            RobberyLate10(dt, realDt);   // Round 10: robbery actors and speech bubbles
            Fx.Tick(dt, Camera.Cam);
            var cam = Camera.Cam;
            if (Photo.IsOpen) { Photo.Drive(cam); return; }
            if (JobCam.Tick(realDt, cam)) return;
            if (State != Mode.Playing) return;
            if (reducedMotion)
            {
                // No speed zoom: hold the base field of view.
                cam.fieldOfView = City.IsOnFoot ? 55f : 58f;
                shake = 0;
            }
            else if (shake > 0.001f && dt > 0)
            {
                cam.transform.position += UnityEngine.Random.insideUnitSphere * (shake * 0.14f);
                shake = Mathf.MoveTowards(shake, 0, realDt * 3f);
            }
        }

        Fader TopMenu()
        {
            if (Photo.IsOpen) return Photo.Fader;
            if (Settings.IsOpen) return Settings.Fader;
            if (Phone.IsOpen) return Phone.Fader;
            if (Results.IsOpen) return Results.Fader;
            if (Pause.IsOpen) return Pause.Fader;
            if (State == Mode.Creating) return Creator.Fader;
            if (State == Mode.Title) return Title.Fader;
            return null;
        }

        void AnnounceTrophies()
        {
            var got = Achievements.TakeUnlocked(Session.Progress, unlocked);
            if (got.Count == 0) return;
            foreach (var a in got)
            {
                TrophiesAnnounced++;
                Hud.Toast($"TROPHY: {a.Title}  ·  claim +{a.Reward:N0} on your phone", Ui.Gold);
                Hud.Caption("[Trophy chime]");
            }
            Audio.MenuCue(Cue.Success);
            Haptics.Success();
            Session.Save();
        }

        // MARK: After each fixed step: career, records, damage

        void AfterStep(int carIndex, Vec2 velBefore, List<CityEvent> events)
        {
            var p = Session.Progress;
            double driven = City.Stats.Driven - statsDriven, run = City.Stats.Run - statsRun;
            statsDriven = City.Stats.Driven;
            statsRun = City.Stats.Run;
            if (driven > 0) { p.Career.Driven += driven; if (carIndex >= 0 && ownedSlot.ContainsKey(carIndex)) wearDriven += driven; }
            if (run > 0) p.Career.Run += run;
            var car = carIndex >= 0 && carIndex < City.Vehicles.Count ? City.Vehicles[carIndex] : null;
            if (car != null && City.CurrentVehicleIndex == carIndex) p.Career.Note(car.State.Speed, Fx.DriftTime);
            if (City.Stats.Knocks != lastKnocks) { if (carIndex >= 0 && ownedSlot.ContainsKey(carIndex)) wearKnocks += City.Stats.Knocks - lastKnocks; lastKnocks = City.Stats.Knocks; }

            StepRound5(events);
            StepVehicles9(carIndex, events);   // Round 9: near misses, slipstream, tow, bike crash
            StepDriving10(events);   // Round 10: traction-loss haptics, shifts, blow-off, clean exits
            StepLifeSim(events);
            StepHustle(events);
            StepLoot(events);   // Round 9: stolen loot cars, carried loot lost on a bust or knockout
            StepNpc10(events);   // Round 10: crashes the street saw
            StepRacing10(events);   // Round 10: the race (AI racers, gates, places), a challenger pulling alongside
            StepRobbery10(events);   // Round 10: punches on robbery victims, carjacked cars, busts
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case CityEventKind.Impact:
                        if (car != null && e.Amount > 0.05) Dent(carIndex, car, velBefore, (float)e.Amount, HasWallHit(events));
                        if (e.Amount > 0.45) Hud.Caption("[Crash]");
                        break;
                    case CityEventKind.Punch:
                    case CityEventKind.Swing:
                        if (e.Hit) p.Career.HitsLanded += 1;
                        break;
                    case CityEventKind.Spotted: Hud.Caption("[Siren]"); break;
                    case CityEventKind.Busted: Hud.Caption("[Siren - busted]"); break;
                    case CityEventKind.Ticketed: Hud.Caption("[Whistle - ticket]"); break;
                    case CityEventKind.PickedUp: Hud.Caption("[Pickup chime]"); break;
                    case CityEventKind.Entered:
                    case CityEventKind.Exited: Hud.Caption("[Car door]"); break;
                    case CityEventKind.KnockedOut: Hud.Caption("[Thud]"); break;
                }
            }
        }

        static bool HasWallHit(List<CityEvent> events)
        {
            for (int i = 0; i < events.Count; i++) if (events[i].Kind == CityEventKind.WallHit) return true;
            return false;
        }

        /// <summary>A hit: a dent where the car met something (opposite to how it was shoved), maybe a lamp, sparks on a scrape.</summary>
        void Dent(int index, CityVehicle car, Vec2 velBefore, float amount, bool scrape)
        {
            var view = index < carViews.Count ? carViews[index] : null;
            if (view == null) return;
            var dv = car.State.Velocity - velBefore;
            var worldPush = new Vector3((float)dv.X, 0, (float)dv.Y);
            if (worldPush.sqrMagnitude < 1e-4f) worldPush = -(Units.Rotation(car.State.Heading) * Vector3.forward);
            var local = Quaternion.Inverse(Units.Rotation(car.State.Heading)) * -worldPush.normalized;
            var point = view.SurfacePoint(local);
            var dmg = DamageFor(index);
            bool lamp = dmg.AddImpact(point.x, point.y, point.z, amount, view.Model.Bounds.extents.z);
            dmg.Hull = car.Damage;
            view.ShowDamage(dmg);
            if (lamp) Hud.Caption("[Glass breaks]");
            if (!reducedMotion) shake = Mathf.Max(shake, amount);
            if (scrape || amount > 0.3f) Fx.Scrape(view.Root.transform.TransformPoint(point), worldPush.normalized, amount);
        }

        DamageState DamageFor(int index)
        {
            if (ownedSlot.TryGetValue(index, out int slot) && slot >= 0 && slot < Session.Progress.Garage.Count)
                return Session.Progress.Garage[slot].Damage ??= new DamageState();
            if (!damageOf.TryGetValue(index, out var d)) damageOf[index] = d = new DamageState();
            return d;
        }

        /// <summary>The damage shown on vehicle `index` (null = none).</summary>
        public DamageState DamageOf(int index)
        {
            if (ownedSlot.TryGetValue(index, out int slot) && slot >= 0 && slot < Session.Progress.Garage.Count) return Session.Progress.Garage[slot].Damage;
            return damageOf.TryGetValue(index, out var d) ? d : null;
        }

        /// <summary>Wear on the player's own car from the last few seconds of driving (the mechanic fixes it).</summary>
        void ApplyWear()
        {
            if (!(City.CurrentVehicleIndex is int i) || !ownedSlot.TryGetValue(i, out int slot) || slot >= Session.Progress.Garage.Count) { wearDriven = 0; wearKnocks = 0; return; }
            if (wearDriven <= 0 && wearKnocks == 0) return;
            var car = Session.Progress.Garage[slot];
            var wear = car.Wear ?? new CarWear();
            wear.Add(wearDriven, wearKnocks);
            car.Wear = wear;
            wearDriven = 0;
            wearKnocks = 0;
            PrepareOwned(i, keepHull: true);
        }

        /// <summary>One of the player's cars on the street: garage-tuned and worn handling, rims, saved dents and hull.</summary>
        void PrepareOwned(int index, bool keepHull = false)
        {
            if (!ownedSlot.TryGetValue(index, out int slot) || index >= City.Vehicles.Count) return;
            var garage = Session.Progress.Garage;
            if (slot < 0 || slot >= garage.Count) return;
            var car = garage[slot];
            var v = City.Vehicles[index];
            v.Spec = UpgradeShop.OwnedSpec(v.Model, Session.Progress.Upgrades, car.Wear);
            TuneOwned(index, v);   // Round 6: the Driving / Riding grip bonus
            v.Rims = car.Rims;
            v.Dirt = car.Wear?.Dirt ?? 0;
            if (!keepHull) v.Damage = Math.Min(car.Damage?.Hull ?? 0, Math.Max(0, v.Spec.MaxIntegrity - 1));
            if (car.Damage != null) car.Damage.Hull = v.Damage;
            if (index < carViews.Count && carViews[index] != null) ApplyLook(carViews[index], index);
        }

        void ApplyLook(VehicleView view, int index)
        {
            view.ShowDamage(DamageOf(index));
            if (ownedSlot.TryGetValue(index, out int slot) && slot >= 0 && slot < Session.Progress.Garage.Count) { view.SetRims(Session.Progress.Garage[slot].Rims); GarageLook(view, slot); }
            else { view.SetRims(null); GarageLook(view, -1); }
        }

        /// <summary>After an upgrade, a repair or new rims: every one of the player's cars on the street.</summary>
        public void RefreshOwnedCars()
        {
            scratch.Clear();
            foreach (var kv in ownedSlot) scratch.Add(kv.Key);
            foreach (var i in scratch) if (i < City.Vehicles.Count && !City.Vehicles[i].Retired) PrepareOwned(i);
            RefreshOwnedPaint();
        }

        // MARK: Jobs: cameras and results

        void JobIntro(MissionDef def)
        {
            if (!Missions.Active || SkipTitle && !ScriptJobCameras) return;
            var focus = player.Root.transform.position;
            if (City.CurrentVehicleIndex is int i && i < carViews.Count && carViews[i] != null) focus = carViews[i].Root.transform.position;
            Controls.SetVisible(false);
            JobCam.Intro(focus, PlayerYaw, def.Title.ToUpperInvariant(), reducedMotion, () => { Camera.Snap(); });
        }

        /// <summary>The smoke test turns the job cameras on (they're skipped by default there so its timings hold).</summary>
        public static bool ScriptJobCameras;

        void JobFinished(JobReport r)
        {
            Round5JobFinished(r);
            SocialJobFinished(r);   // Round 7: Juno's tip, Rook's race bonus
            if (r.Outcome == MissionOutcome.Quit) { Hud.Toast("Job dropped"); return; }
            if (r.Success && (!SkipTitle || ScriptJobCameras))
            {
                JobCam.Outro(player.Root.transform.position, PlayerYaw, "JOB DONE", reducedMotion, () => { Camera.Snap(); Results.Open(r); });
                return;
            }
            Results.Open(r);
        }

        void CaptionFor(Cue c)
        {
            switch (c)
            {
                case Cue.Checkpoint: Hud.Caption("[Checkpoint chime]"); break;
                case Cue.Success: Hud.Caption("[Job complete fanfare]"); break;
                case Cue.Failure: Hud.Caption("[Job failed sting]"); break;
                case Cue.Pickup: Hud.Caption("[Pickup chime]"); break;
                case Cue.Spotted: Hud.Caption("[Alarm]"); break;
            }
        }

        // MARK: Photo mode

        public void OpenPhotoMode()
        {
            if (State != Mode.Playing || Photo.IsOpen) return;
            Pause.Close();
            Phone.Close();
            Settings.Close();
            Hud.SetVisible(false);
            Controls.SetVisible(false);
            Photo.Open(player.Root.transform.position, PlayerYaw);
        }

        /// <summary>Saves what the photo camera sees into the gallery. Returns the file, or null.</summary>
        public string CapturePhoto()
        {
            var path = PhotoGallery.Capture(Camera.Cam);
            if (path == null) { Photo.Say("Gallery full: delete some in the phone's Gallery app."); return null; }
            Session.Progress.Career.Photos += 1;
            Decor.Captured();   // Round 7: a decorated photo counts for the scrapbook
            Session.Save();
            Audio.MenuCue(Cue.Checkpoint);
            Haptics.Selection();
            Photo.Say($"Saved to the Gallery ({PhotoGallery.List().Count}/{PhotoGallery.MaxPhotos})");
            return path;
        }

        // MARK: Settings

        void ApplyAccessibility(GameSettings s)
        {
            reducedMotion = s.ReducedMotion;
            Fader.ReducedMotion = s.ReducedMotion;
            bool rescale = !Mathf.Approximately(Ui.TextScale, s.TextScale);
            Ui.TextScale = s.TextScale;
            if (rescale)
            {
                Ui.Rescale(menus.parent);
                Ui.Rescale(Controls.Root);
            }
            Ui.ColourBlind = s.ColourBlindMarkers;
            markers.SetPalette(Ui.MarkerTarget);
            Hud.Subtitles = s.Subtitles;
            Hud.SetHighContrast(s.HighContrastHud);
        }

        public bool ReducedMotion => reducedMotion;

        // MARK: Dealership and test drives

        public bool TestDriving => testDriveIndex >= 0;
        public float TestDriveLeft => testDriveLeft;

        public string BuyCar(VehicleID model)
        {
            var r = Session.BuyCar(model);
            if (r != null) return r.Value.Message();
            var home = HomeNow;
            // Delivered: it waits outside the nearest home (a car you're driving stays with you).
            ParkOwnCar(home);
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            return $"The {model.Spec().DisplayName} is yours. It's waiting outside the {home.Spec().Name}.";
        }

        /// <summary>Puts the player in a dealer car for `CarLineup.TestDriveSeconds`, on the road nearest them.</summary>
        public bool StartTestDrive(VehicleID model)
        {
            if (Missions.Active || TestDriving || State != Mode.Playing || !(CarLineup.Entry(model) is CarEntry e) || e.Tier == CarTier.Legendary) return false;
            Phone.Close();
            var at = City.PlayerPosition;
            Vec2 spot = at;
            double best = double.MaxValue;
            foreach (var t in City.District.RoadTilesNear(at, 600))
            {
                var c = City.District.Center(t);
                double d = (c - at).Length;
                if (d < 90 || d >= best) continue;
                best = d;
                spot = c;
            }
            testDriveIndex = City.LendVehicle(model, spot, City.Player.Heading);
            testDriveLeft = (float)CarLineup.TestDriveSeconds;
            lastWarned = 0;
            Camera.Snap();
            Controls.SetVisible(true);
            Hud.Toast($"Test drive: {CarLineup.TestDriveSeconds:0} s in the {model.Spec().DisplayName}", Ui.Sunset);
            return true;
        }

        public void EndTestDrive() => EndTestDrive(true);

        void EndTestDrive(bool say)
        {
            if (testDriveIndex < 0) return;
            int i = testDriveIndex;
            testDriveIndex = -1;
            if (City != null && i < City.Vehicles.Count) City.RetireVehicle(i);
            damageOf.Remove(i);
            if (say) Hud.Toast("Test drive over. Like it? It's on the Dealer app.", Ui.Sunset);
        }

        // MARK: Homes

        /// <summary>The owned home nearest the player now (where they'd wake up).</summary>
        public HomeID HomeNow => Homes.Nearest(Session.Progress, City.District, City.PlayerPosition);

        public string BuyHome(HomeID id)
        {
            var r = Session.BuyHome(id);
            if (r != null) return r.Value.Message();
            RefreshHomes();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            return $"The {id.Spec().Name} is yours. It's on your map.";
        }

        void RefreshHomes()
        {
            HomeSpots.Clear();
            foreach (var h in Homes.Owned(Session.Progress)) HomeSpots.Add(City != null ? Homes.Spawn(h, City.District).Position : Homes.Spawn(h, District.PortAurora).Position);
            Hud?.Minimap.SetHomes(HomeSpots);
        }

        // MARK: Garage: upgrades, mechanic, rims, repairs

        public string BuyUpgrade(UpgradeTrack track)
        {
            var r = Session.BuyUpgrade(track);
            if (r != null) return r.Value.Message();
            RefreshOwnedCars();
            Audio.MenuCue(Cue.Cash);
            return $"{UpgradeShop.Label(track)} level {UpgradeShop.Level(track, Session.Progress.Upgrades)}: {UpgradeShop.EffectText(track)}. Every car you own has it.";
        }

        public string FixPart(CarPart part, int slot)
        {
            var paid = Session.FixPart(part, slot);
            if (paid == null) return "Nothing to fix there, or not enough cash.";
            RefreshOwnedCars();
            Audio.MenuCue(Cue.Cash);
            return $"{part.Name()} fixed for {Ui.Credits(paid.Value)}." + TaviRebate(paid.Value);
        }

        public string RepairCar(int slot)
        {
            int before = Session.Progress.Credits;
            var r = Session.RepairBody(slot);
            if (r != null) return r == CollisionRepair.Refusal.NotEnoughCredits ? "Not enough cash for that repair." : "Nothing to repair.";
            RefreshOwnedCars();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            return "Panels straightened, lamps replaced: good as new." + TaviRebate(before - Session.Progress.Credits);   // Round 7: Tavi's mate rate
        }

        public string FitRims(RimSetup setup, int slot)
        {
            var r = Session.FitRims(setup, slot);
            if (r != null) return r.Value > 0 ? $"You're {Ui.Credits(r.Value)} short." : "Can't fit those.";
            RefreshOwnedCars();
            Audio.MenuCue(Cue.Cash);
            return $"{setup.Style.Name()} rims in {RimColors.Names[setup.Color].ToLowerInvariant()}, fitted.";
        }

        // MARK: Smoke-test hooks

        /// <summary>Puts the player in their selected garage car where they stand (as a story job would).</summary>
        public int ScriptDriveOwnCar()
        {
            EndTestDrive(false);
            RetireOwnedCars(-1);
            int i = City.LendVehicle(Session.Progress.SelectedModel, City.PlayerPosition, City.Player.Heading);
            ownedSlot[i] = Session.Progress.SelectedVehicle;
            PrepareOwned(i);
            Camera.Snap();
            return i;
        }

        /// <summary>The street index of one of the player's own cars, or -1.</summary>
        public int OwnedCarIndex()
        {
            foreach (var kv in ownedSlot)
                if (kv.Key < City.Vehicles.Count && !City.Vehicles[kv.Key].Retired) return kv.Key;
            return -1;
        }

        public float Hour => hour;
        public void SetHour(float h) { hour = Mathf.Repeat(h, 24f); sky.SetHour(hour); }
        public VehicleView ViewOf(int index) => index >= 0 && index < carViews.Count ? carViews[index] : null;

        public string ClaimTrophy(string id)
        {
            var r = Session.ClaimTrophy(id);
            if (r != null) return r == Achievements.Refusal.AlreadyClaimed ? "Already claimed." : "Not done yet.";
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            var a = Achievements.Find(id);
            return $"{a.Title}: +{Ui.Credits(a.Reward)}.";
        }
    }
}
