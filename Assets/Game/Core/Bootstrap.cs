using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonGateway
{
    /// <summary>
    /// The game's entry point (the only object in Main.unity). Builds Port Aurora, the sky and the
    /// camera, then runs the shared street simulation (NeonCore.City, the same rules as the Swift
    /// game) at a fixed 60 Hz and mirrors it into the 3D scene every frame.
    ///
    /// Around the street: the title (over the live city), create-a-player and the tutorial on first launch,
    /// the HUD and minimap, the pause menu, settings, the phone (map, jobs, garage, business, radio), jobs with
    /// markers and a results screen, the synthesized audio and radio, haptics, and saving. Round 3 (in
    /// Meta/GameFeatures.cs): weather, car damage and tyre effects, night lights, the Street Challenge ghosts,
    /// the dealership, homes, the mechanic, trophies and records, photo mode, job cameras, accessibility, game
    /// controllers and adaptive quality. The Editor smoke test sets `SkipTitle` to boot straight into the street
    /// and drives it through `Tick`.
    /// </summary>
    public sealed partial class Bootstrap : MonoBehaviour
    {
        public enum Mode { Title, Creating, Playing }

        public static Bootstrap Instance { get; private set; }
        /// <summary>Boot straight into the street (no title, no create-a-player, no tutorial): the smoke test.</summary>
        public static bool SkipTitle;

        public City City { get; private set; }
        public ChaseCamera Camera { get; private set; }
        public TouchControls Controls { get; private set; }
        public Hud Hud { get; private set; }
        public GameSession Session { get; private set; }
        public MissionDirector Missions { get; private set; }
        public AudioDirector Audio { get; private set; }
        public TitleScreen Title { get; private set; }
        public PauseMenu Pause { get; private set; }
        public SettingsPanel Settings { get; private set; }
        public PhoneUI Phone { get; private set; }
        public ResultsPanel Results { get; private set; }
        public CreatePlayerScreen Creator { get; private set; }
        public Mode State { get; private set; }

        Atmosphere sky;
        Transform world;
        RectTransform menus;
        VehiclePool vehiclePool;
        HumanPool humanPool;
        readonly CrowdDirector crowdLife = new CrowdDirector();
        readonly List<(Vector3 pos, Vector3 vel)> carsNow = new List<(Vector3 pos, Vector3 vel)>();
        WorldMarkers markers;
        readonly List<VehicleView> carViews = new List<VehicleView>();
        /// <summary>Street vehicle index → garage slot, for the player's own cars (their paint).</summary>
        readonly Dictionary<int, int> ownedSlot = new Dictionary<int, int>();
        readonly Dictionary<int, HumanView> people = new Dictionary<int, HumanView>();
        readonly Dictionary<int, VehicleView> patrolViews = new Dictionary<int, VehicleView>();
        readonly Dictionary<int, HumanView> officerViews = new Dictionary<int, HumanView>();
        readonly HashSet<int> seen = new HashSet<int>();
        readonly List<int> scratch = new List<int>(32);
        HumanView player;
        StickDriver stick;
        double accumulator;
        bool wantEnterExit;
        Strike? wantStrike;
        float hour = 17.6f;
        float lampTimer, autosave, titleAngle, previewTime;
        double tutorialDriven;
        const float DaySeconds = 13f * 60f;
        /// <summary>People and parked cars further than this from the camera aren't drawn (adaptive quality
        /// shortens the people distance).</summary>
        const float CullPeople = 80f, CullCars = 190f;
        static readonly Vector3 PreviewOffset = new Vector3(0, 0, 6f);

        // Round 7: in the player the boot runs in steps behind the loading screen (first frame = that screen, never
        // black); batch checks and the smoke test call Boot() and get it all at once.
        void Awake()
        {
            if (Application.isPlaying && !Application.isBatchMode && !SkipTitle) StartCoroutine(BootStaged());
            else Boot();
        }

        void Update()
        {
            if (!bootDone) return;
            Tick(Mathf.Min(Time.deltaTime, 0.1f));
        }

        bool bootDone;
        /// <summary>The loading screen while the staged boot runs (null once it has faded out).</summary>
        public LoadingScreen Loading { get; private set; }

        System.Collections.IEnumerator BootStaged()
        {
            Loading = new LoadingScreen(transform);
            yield return null;                      // the loading screen is on screen before any heavy work
            var steps = BootSteps();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (steps.MoveNext())
            {
                Loading.Step(steps.Current.progress, steps.Current.next);
                Loading.Tick(Time.unscaledDeltaTime);
                yield return null;
            }
            Debug.Log($"[NG Boot] staged boot {clock.ElapsedMilliseconds} ms");
            Loading.Finish();
            while (Loading.Tick(Time.unscaledDeltaTime)) yield return null;
            Loading = null;
        }

        /// <summary>Scripted input for the editor smoke test (NGBuild.Smoke).</summary>
        public Vector2 ScriptStick;
        public void ScriptEnterExit() => wantEnterExit = true;

        bool booted;

        public void Boot()
        {
            var steps = BootSteps();
            while (steps.MoveNext()) { }
        }

        /// <summary>The boot, one step per yield: (progress after it, what comes next) for the loading screen.</summary>
        System.Collections.Generic.IEnumerator<(float progress, string next)> BootSteps()
        {
            // Awake and an explicit Boot (the smoke test) must not wire everything twice.
            if (booted) yield break;
            booted = true;
            Instance = this;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Session = GameSession.Load();
            world = new GameObject("World").transform;
            yield return (0.05f, "Building Port Aurora");

            CityBuilder.StateAround = StateWorld.Enabled;   // round 9: Solara State around the city (World/State)
            var builder = new CityBuilder(StateWorld.Enabled ? District.Solara : District.PortAurora, world);
            builder.Build();
            BuildState();
            cityBuilder = builder;
            yield return (0.3f, "Lighting the sky");
            sky = new Atmosphere(world, builder.NightGlow, builder.LampPositions);
            Camera = new ChaseCamera(world);
            Controls = new TouchControls(transform);
            Hud = new Hud(Controls.Root, StateWorld.Enabled ? District.Solara : District.PortAurora);
            Controls.Context += () => wantEnterExit = true;
            Controls.Punch += () => wantStrike = Strike.Jab;
            Controls.Look += d =>
            {
                if (State != Mode.Playing || Frozen) return;
                if (CombatLook(d)) return;   // Round 9: a weapon out: the drag aims (Combat/CombatFeatures.cs)
                var s = Session.Settings;
                Camera.Orbit(d.x * s.CameraSensitivity, (s.InvertLook ? d.y : -d.y) * 0.5f * s.CameraSensitivity);
            };
            Hud.PauseTapped += OpenPause;
            Hud.PhoneTapped += () => OpenPhone();
            Hud.RadioTapped += CycleStation;
            Hud.SkipTutorial += () => { Session.Progress.TutorialDone = true; Session.Save(); Hud.Toast("Tutorial skipped"); };

            yield return (0.38f, "Tuning Aurora FM");
            vehiclePool = new VehiclePool(world);
            humanPool = new HumanPool(world);
            markers = new WorldMarkers(world);
            Audio = new AudioDirector(transform);
            yield return (0.45f, "Charging your phone");

            menus = Ui.Canvas(transform, "Menus", 20, out _);
            Title = new TitleScreen(menus);
            Creator = new CreatePlayerScreen(menus);
            Pause = new PauseMenu(menus);
            Phone = new PhoneUI(menus, this);
            Results = new ResultsPanel(menus);
            Settings = new SettingsPanel(menus, Session);
            InitFeatures();
            Wire();
            yield return (0.6f, "Filling the streets");

            Missions = new MissionDirector(Session);
            Missions.Finished += JobFinished;
            Missions.Notice += s => Hud.Toast(s, Ui.Gold);
            Missions.Sound += c => { Audio.Sfx(c); CaptionFor(c); };

            NewCity();
            yield return (0.75f, "Getting you dressed");
            player = new HumanView(PlayerLook(), world, true);
            InitAnimation();
            InitCombat();   // Round 9 (Combat/CombatFeatures.cs): weapons, aiming, Heartline, crews, police response
            InitMovement();   // Round 9 (Movement/MovementFeatures.cs): JUMP, feet on roofs
            sky.SetHour(hour);
            Session.SettingsChanged += ApplySettings;
            ApplySettings();
            yield return (0.9f, "Almost there");
            InitUx();   // Round 6 (UI/UxFeatures.cs)
            foreach (var step in PerfBootSteps()) yield return step;   // Round 8 (Render/PerfFeatures.cs): rooms, spares, shader warm-up
            Application.lowMemory -= OnLowMemory;
            Application.lowMemory += OnLowMemory;

            if (SkipTitle) EnterPlaying();
            else EnterTitle();
            Audio.EnsurePlaying();
            bootDone = true;
            yield return (1f, null);
        }

        void Wire()
        {
            Title.Continue += () =>
            {
                if (Session.Progress.Profile == null) EnterCreating();
                else EnterPlaying();
            };
            Title.NewGame += () =>
            {
                Session.NewGame();
                ResetCity();
                EnterCreating();
            };
            Title.Settings += OpenSettings;
            Creator.Changed += p => player.SetLook(Looks.FromProfile(p));
            Creator.Done += p =>
            {
                Session.CreatePlayer(p);
                player.SetLook(PlayerLook());
                EnterPlaying();
                Hud.Toast($"Welcome to Port Aurora, {Session.Progress.Profile.Name}");
            };
            Pause.Resume += ClosePause;
            Pause.Settings += OpenSettings;
            Pause.Restart += () => { ClosePause(); RestartAtSafehouse(); };
            Pause.Quit += QuitToTitle;
            Pause.Photo += OpenPhotoMode;
            Results.Continue += () => Results.Close();
            Phone.Closed += () => { if (State == Mode.Playing && !Pause.IsOpen) Controls.SetVisible(true); };
        }

        // MARK: Modes and overlays

        /// <summary>The street waits: paused, phone or results open, a settings panel, or making a character.</summary>
        public bool Frozen => State == Mode.Creating || Pause.IsOpen || Phone.IsOpen || Results.IsOpen || Settings.IsOpen || Photo.IsOpen || JobCam.Active || TaxiRiding || ReplayActive || LifeFrozen || SocialFrozen || HustleFrozen || World7Frozen || LootFrozen || Garage10Frozen || RaceFrozen || Arrival11Frozen;
        public bool Paused => Pause.IsOpen;

        void EnterTitle()
        {
            State = Mode.Title;
            Pause.Close(); Phone.Close(); Results.Close(); Creator.Close();
            CloseFeatures();
            Title.Open(Session.HasSave);
            Controls.SetVisible(false);
            Hud.SetVisible(false);
            Audio.Pause(false);
        }

        void EnterCreating()
        {
            State = Mode.Creating;
            Title.Close();
            Creator.Open(Session.Progress.Profile);
            Controls.SetVisible(false);
            Hud.SetVisible(false);
        }

        void EnterPlaying()
        {
            State = Mode.Playing;
            Title.Close();
            Creator.Close();
            Controls.SetVisible(true);
            Hud.SetVisible(true);
            Camera.Snap();
            Audio.Pause(false);
        }

        public void OpenPause()
        {
            if (State != Mode.Playing || Pause.IsOpen || Photo.IsOpen || ReplayActive) return;
            Phone.Close();
            var zone = City.District.NeighborhoodName(City.PlayerPosition);
            Pause.Open($"{zone ?? "Port Aurora"}  ·  {Ui.Credits(Session.Progress.Credits)}  ·  rep level {Session.Progress.RepLevel}");
            Audio.Pause(true);
            Controls.SetVisible(false);
            Session.Save();
        }

        public void ClosePause()
        {
            if (!Pause.IsOpen) return;
            Pause.Close();
            Settings.Close();
            Audio.Pause(false);
            if (State == Mode.Playing) Controls.SetVisible(true);
        }

        public void OpenPhone(PhoneUI.App app = PhoneUI.App.Home)
        {
            if (State != Mode.Playing || Pause.IsOpen || Results.IsOpen || Photo.IsOpen || JobCam.Active || ReplayActive) return;
            Phone.Show(app);
            Controls.SetVisible(false);
        }

        public void OpenSettings()
        {
            Settings.Open();
        }

        public void QuitToTitle()
        {
            EndTestDrive(false);
            Missions.End(MissionOutcome.Quit);
            Session.Save();
            Settings.Close();
            EnterTitle();
        }

        /// <summary>Back outside the Safehouse on foot, your car parked beside you, any job dropped.</summary>
        public void RestartAtSafehouse()
        {
            EndTestDrive(false);
            Missions.End(MissionOutcome.Quit);
            Recover();
        }

        // MARK: Settings

        void ApplySettings()
        {
            var s = Session.Settings;
            Haptics.Enabled = s.Haptics;
            Audio.Apply(s);
            Controls.SetLeftHanded(s.LeftHanded);
            Application.targetFrameRate = PowerMode.FrameRate(s.FrameRate);   // Round 8: battery saver / heat cap
            ApplyQuality();
            // Round 4: the hills, the mountains and the bridge are on the skyline (the chunks' LODs keep it cheap).
            Camera.Cam.farClipPlane = s.Graphics == GraphicsQuality.Performance ? 1800f : 3000f;
            sky.ViewDistance = Camera.Cam.farClipPlane;
            ApplyAccessibility(s);
        }

        /// <summary>Render scale and shadow distance: the graphics preset, times the adaptive-quality step.</summary>
        void ApplyQuality()
        {
            var s = Session.Settings;
            // The URP asset is shared with the Editor project, so only change it on the device.
            if (!Application.isEditor && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = s.RenderScale * Quality.RenderScale * PowerMode.RenderScale;
                urp.shadowDistance = (s.Graphics == GraphicsQuality.Performance ? 35f : 70f) * Quality.ShadowScale;
            }
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused || Session == null || !bootDone) return;
            if (State == Mode.Playing) OpenPause();
            Session.Save();
            SaveBridge.Flush();   // Round 8: the background save worker finishes before iOS may suspend us
        }

        void OnApplicationFocus(bool focused)
        {
            // On the phone, losing focus (a call, the notification shade) pauses; in the Editor it would be a nuisance.
            if (!focused && !Application.isEditor && State == Mode.Playing && Session != null && bootDone) OpenPause();
        }

        void OnApplicationQuit() { Session?.Save(); SaveBridge.Flush(); }

        void OnLowMemory()
        {
            // The headlight rig hangs on the player's car view; take it off before spare views are destroyed.
            Fx?.Detach(world);
            vehiclePool?.Trim();
            humanPool?.Trim();
            // Far pedestrians are rebuilt when they come back into view.
            scratch.Clear();
            foreach (var kv in people) if (!kv.Value.Root.activeSelf) scratch.Add(kv.Key);
            foreach (var id in scratch) { people[id].Destroy(); people.Remove(id); }
            Resources.UnloadUnusedAssets();
            GC.Collect();
            Debug.Log("[NG] low memory: trimmed pools");
        }

        // MARK: The city

        void NewCity()
        {
            var p = Session.Progress;
            City = new City(StateWorld.Enabled ? District.Solara : District.PortAurora, GameCoreSpawns.SafehouseRoad, p.SelectedModel, p.Upgrades, seed: 7,
                            parked: District.RegionParked, pickups: District.RegionPickups, dealer: District.RegionDealer, traffic: 14);
            // Round 5: signals, crosswalks, kerbside parking, buses and Harbor Patrol tactics (Meta/StreetLifeFeatures.cs).
            City.EnableStreetLife();
            EnableMovement9();   // Round 9 (Movement/MovementFeatures.cs): climbing, parkour, weighty locomotion
            CityBuiltRound5();
            ownedSlot[0] = p.SelectedVehicle;
            PrepareOwned(0);
            Missions.Attach(City);
            statsDriven = statsRun = 0;
        }

        void ResetCity()
        {
            for (int i = 0; i < carViews.Count; i++) { vehiclePool.Release(carViews[i]); }
            carViews.Clear();
            ownedSlot.Clear();
            foreach (var kv in patrolViews) vehiclePool.Release(kv.Value);
            patrolViews.Clear();
            foreach (var kv in people) humanPool.Release(kv.Value);
            people.Clear();
            foreach (var kv in officerViews) humanPool.Release(kv.Value);
            officerViews.Clear();
            ResetAnimation();
            Recovering = 0;
            accumulator = 0;
            ResetFeatures();
            NewCity();
            player.SetLook(PlayerLook());
            Hud.ResetCounters();
        }

        /// <summary>Seconds left on the "Busted" / "Knocked out" pause before the player is put back.</summary>
        public float Recovering { get; private set; }

        public void Tick(float dt)
        {
            PerfFrame(dt);   // Round 8: spawn budget, hitch counters, screen name, power (Render/PerfFeatures.cs)
            ReadKeyboard();
            bool frozen = Frozen;
            if (!frozen)
            {
                if (Recovering > 0)
                {
                    // The street keeps still for a beat, then the player wakes up outside the safehouse.
                    Recovering -= dt;
                    if (Recovering <= 0) Recover();
                    accumulator = 0;
                }
                else accumulator += dt;
                int steps = 0;
                while (accumulator >= VehicleDynamics.FixedStep && steps < 6 && Recovering <= 0)
                {
                    Step();
                    accumulator -= VehicleDynamics.FixedStep;
                    steps++;
                }
                if (steps == 6) accumulator = 0;
                hour = (hour + dt * 24f / DaySeconds) % 24f;
                sky.SetHour(hour);
                FeaturesStreetTick(dt);
                if (State == Mode.Playing)
                {
                    Session.AddPlaytime(dt);
                    TutorialTick();
                    autosave += dt;
                    if (autosave > 30f) { autosave = 0; Session.Save(); }
                }
            }
            else accumulator = 0;

            FeaturesTick(dt);
            CombatTick(frozen ? 0f : dt, dt);   // Round 9: before the views are posed
            Sync(frozen ? 0f : dt, dt);
            StateTick(dt);   // round 9: stream Solara State around the camera (World/State/StateFeatures.cs)
            FeaturesLateTick(frozen ? 0f : dt, dt);
            CombatLate(frozen ? 0f : dt, dt);   // Round 9: the aim camera, armed people, effects, HUD
            UxLateTick(frozen ? 0f : dt, dt);
            lampTimer -= dt;
            if (lampTimer <= 0) { lampTimer = 0.5f; sky.UpdateLamps(Camera.Cam.transform.position); }
            Audio.Tick(dt, City, !frozen && State == Mode.Playing && Recovering <= 0, State == Mode.Title);
            markers.Update(Missions.Active ? Missions.ActiveZones() : null, City.District, dt);

            Title.Tick(dt);
            Creator.Tick(dt);
            Pause.Tick(dt);
            Phone.Tick(dt);
            Results.Tick(dt);
            Settings.Tick(dt);
            Photo.Tick(dt);
        }

        /// <summary>Editor convenience: WASD / arrows, space brake, shift drift/run, E enter, F punch, Esc pause, Tab phone.</summary>
        Vector2 keys;
        bool keyBrake, keyShift;
        void ReadKeyboard()
        {
            PollPad();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            keys = Vector2.zero; keyBrake = keyShift = false;
            if (kb == null) return;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) keys.y += 1;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) keys.y -= 1;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) keys.x -= 1;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) keys.x += 1;
            keyBrake = kb.spaceKey.isPressed;
            keyShift = kb.leftShiftKey.isPressed;
            if (kb.eKey.wasPressedThisFrame) wantEnterExit = true;
            if (kb.fKey.wasPressedThisFrame) wantStrike = Strike.Jab;
            if (kb.escapeKey.wasPressedThisFrame) { if (Photo.IsOpen) Photo.Close(); else if (Pause.IsOpen) ClosePause(); else if (Phone.IsOpen) Phone.Close(); else OpenPause(); }
            if (kb.tabKey.wasPressedThisFrame) { if (Phone.IsOpen) Phone.Close(); else OpenPhone(); }
        }

        /// <summary>The stick in sim space: up on the stick is "away from the camera".</summary>
        Vec2 StickWorld()
        {
            var s = Controls.Stick + keys + ScriptStick + Pad.Move;
            if (s.sqrMagnitude > 1) s.Normalize();
            var f = Camera.Cam.transform.forward; f.y = 0; f.Normalize();
            var r = new Vector3(f.z, 0, -f.x);
            var w = r * s.x + f * s.y;
            return new Vec2(w.x, w.z);
        }

        bool Braking => Controls.Brake || keyBrake || Pad.Brake;

        void Step()
        {
            BoatPreStep();   // Round 7 (Meta/WaterFeatures.cs): drives a rented boat; the street's player then waits ashore
            MovementInput();   // Round 9 (Movement/MovementFeatures.cs): JUMP, fists-up stance, flying knees
            FlightPreStep();   // Round 9 (Aircraft/FlightFeatures.cs): flies an aircraft; the street's player waits below
            RobberyBeforeStep10();   // Round 10 (Robbery/RobberyFeatures.cs): the enter button at a driven car starts a carjack
            bool input = State == Mode.Playing;
            // On the board (the skate plaza) the punch button pops a trick instead.
            var actions = input ? new CityActions(enterExit: wantEnterExit, strike: City.OnBoard ? null : wantStrike,
                                                  trick: City.OnBoard && wantStrike != null ? NextTrick() : (SkateSession.Trick?)null) : new CityActions();
            wantEnterExit = false;
            wantStrike = null;
            VehicleInput vin;
            var car = City.CurrentVehicle;
            if (!input) vin = car != null ? new VehicleInput(brake: car.State.Speed > 5 ? 0.3 : 0) : VehicleInput.Idle;
            else if (car != null)
                vin = stick.Input(StickWorld(), Braking, Controls.Drift || keyShift || Pad.Drift, car.State, car.Spec);
            else
                vin = new VehicleInput(move: StickWorld(), sprint: Controls.Sprint || keyShift || Pad.Drift);
            // Getting in or out of a vehicle (or up off the ground): the controls wait for the body.
            if (input && AnimHoldsInput) vin = car != null ? new VehicleInput(brake: 1) : VehicleInput.Idle;
            if (OnWater) vin = VehicleInput.Idle;   // Round 7: aboard a boat
            if (Flying) vin = VehicleInput.Idle;    // Round 9: in an aircraft
            else if (car != null && input) { vin.Boost = NitroHeld; vin.Drift |= ScriptDrift9; }   // Round 9: NITRO (Vehicles/Vehicles9Features.cs)
            if (car != null && input && !Flying && !OnWater && !AnimHoldsInput) vin = DriveInput10(vin, car);   // Round 10: pad pedals, tilt, feather aid (Driving/)
            inputSteer = (float)vin.Steer;
            inputSteerThrottle = (float)vin.Throttle;
            Audio.SetThrottle((float)vin.Throttle);
            if (actions.Strike != null) punchTimer = 0.35f;
            var before = car != null ? car.State.Position : City.Foot.Position;
            var velBefore = car != null ? car.State.Velocity : Vec2.Zero;
            int carIndex = City.CurrentVehicleIndex ?? -1;
            UxBeforeStep();
            var events = City.Step(vin, actions, VehicleDynamics.FixedStep);
            UxAfterStep();
            AfterStep(carIndex, velBefore, events);
            AnimEvents(events);
            if (City.CurrentVehicle != null && car != null) tutorialDriven += (City.CurrentVehicle.State.Position - before).Length;
            Hud.Events(events);
            Audio.Events(events);
            CombatEvents(events);   // Round 9: officers' shots as tracers, officers down count
            if (State == Mode.Playing) Missions.Step(VehicleDynamics.FixedStep);
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == CityEventKind.Ticketed)
                {
                    Session.Progress.Career.Tickets += 1;
                    int fine = Session.ChargeFee(CityEventKind.Ticketed);
                    Hud.Toast(fine > 0 ? $"TICKET  −{Ui.Credits(fine)}" : "TICKET (waived: no cash)", Ui.Sunset);
                }
                if (e.Kind == CityEventKind.Busted || e.Kind == CityEventKind.KnockedOut)
                {
                    bool busted = e.Kind == CityEventKind.Busted;
                    Missions.End(busted ? MissionOutcome.Busted : MissionOutcome.KnockedOut);
                    int fee = CombatPenalty(busted);   // Round 9: killed ¢1,000 (hospital); busted ¢1,000 + ¢2,500 bail
                    if (Results.IsOpen) Results.AddFee(fee);
                    Hud.Toast((busted ? "BUSTED" : "DOWN") + (fee > 0 ? $"  −{Ui.Credits(fee)}" : ""), Ui.Danger);
                    Recovering = 2.5f;
                    break;
                }
                if (e.Kind == CityEventKind.Wrecked) { Session.Progress.Career.Wrecks += 1; Missions.End(MissionOutcome.Wrecked); }
            }
        }

        /// <summary>
        /// Back on your feet outside the safehouse with full health and no heat, your garage car parked
        /// beside you. Without this a bust or a knockout left the street frozen with no way out.
        /// </summary>
        void Recover()
        {
            Recovering = 0;
            if (CombatRecover()) return;   // Round 9: wake at the hospital or outside the jail
            var home = HomeNow;
            City.Respawn(Homes.Spawn(home, City.District));
            ParkOwnCar(home);
            Camera.Snap();
            Hud.Toast(home == HomeID.SafehouseRow ? "Back at the safehouse" : $"Back at the {home.Spec().Name}");
        }

        /// <summary>The selected garage car waits outside a home (the last one sent home goes back in).</summary>
        void ParkOwnCar(HomeID home)
        {
            RetireOwnedCars(-1);
            var p = Session.Progress;
            var spot = Homes.Parking(home, City.District);
            int i = City.ParkVehicle(p.SelectedModel, spot, home.Spec().Heading);
            ownedSlot[i] = p.SelectedVehicle;
            PrepareOwned(i);
        }

        /// <summary>The player's own cars left around town go home (keeps one copy of each on the street).</summary>
        void RetireOwnedCars(int except)
        {
            scratch.Clear();
            foreach (var kv in ownedSlot) if (kv.Key != except && kv.Key != City.CurrentVehicleIndex) scratch.Add(kv.Key);
            foreach (var idx in scratch)
            {
                if (idx < City.Vehicles.Count && !City.Vehicles[idx].Retired) City.RetireVehicle(idx);
                ownedSlot.Remove(idx);
            }
        }

        // MARK: Jobs, garage and radio (the phone calls these)

        public void StartJob(MissionDef def)
        {
            if (!Missions.CanStart(def)) { Hud.Toast("Can't take that job yet", Ui.Sunset); return; }
            Phone.Close();
            if (def.StartsHere)
            {
                // Street work starts from where you stand; the board is re-made here so its clock is fair.
                var board = Missions.Board(City);
                for (int i = 0; i < board.Count; i++) if (board[i].Title == def.Title) { def = board[i]; break; }
            }
            EndTestDrive(false);
            Missions.Start(def, City, (model, pos, heading) =>
            {
                RetireOwnedCars(-1);
                int i = City.LendVehicle(model, pos, heading);
                ownedSlot[i] = Session.Progress.SelectedVehicle;
                PrepareOwned(i);
                return i;
            });
            Round5JobStarted(def);
            Camera.Snap();
            Controls.SetVisible(true);
            Audio.MenuCue(Cue.Checkpoint);
            JobIntro(def);
        }

        public void QuitJob() => Missions.End(MissionOutcome.Quit);

        /// <summary>At the Safehouse garage, or outside another home the player owns (where a car can be kept).</summary>
        public bool InSafehouse
        {
            get
            {
                if (City.District.Zones.TryGetValue(ZoneID.Safehouse, out var z) && (z.Rect.Center - City.PlayerPosition).Length < 420) return true;
                foreach (var h in HomeSpots) if ((h - City.PlayerPosition).Length < 300) return true;
                return false;
            }
        }

        public bool KeepCurrentCar()
        {
            if (!(City.CurrentVehicleIndex is int i) || City.Vehicles[i].Owned) return false;
            var model = City.Vehicles[i].Model;
            if (Session.Progress.Garage.Count >= GarageRules.SlotsFor(Session.Progress) || model == VehicleID.HarborPatrol) return false;
            if (City.KeepCurrentVehicle() == null) return false;
            if (!Session.KeepCar(model)) return false;
            ownedSlot[i] = Session.Progress.Garage.Count - 1;
            // The street car keeps its dents in the garage.
            if (damageOf.TryGetValue(i, out var dmg)) Session.Progress.Garage[ownedSlot[i]].Damage = dmg;
            RefreshOwnedPaint();
            Hud.Toast($"The {model.Spec().DisplayName} is yours");
            Haptics.Success();
            return true;
        }

        /// <summary>Repaints the player's cars on the street after the body shop.</summary>
        public void RefreshOwnedPaint()
        {
            foreach (var kv in ownedSlot)
                if (kv.Key < carViews.Count && carViews[kv.Key] != null) ApplyPaint(carViews[kv.Key], kv.Value);
        }

        void ApplyPaint(VehicleView view, int slot)
        {
            var garage = Session.Progress.Garage;
            if (slot < 0 || slot >= garage.Count) return;
            var car = garage[slot];
            view.SetPaint(Ui.ToColor(PaintShop.ColourOf(car)), car.Finish.Smoothness(), car.Finish.Metallic());
            GarageLook(view, slot);   // round 10: the body shop's paint, kit and wheels (Garage/GarageFeatures.cs)
        }

        public void CycleStation()
        {
            Audio.CycleStation(out bool on, out int station);
            shownTrack = Audio.NowPlaying;
            Session.ChangeSettings(s => { s.RadioOn = on; s.RadioStation = station; });
            Hud.NowPlaying(Audio.StationName, Audio.NowPlaying);
        }

        public void SetRadio(bool on)
        {
            Audio.SetRadio(on);
            Session.ChangeSettings(s => { s.RadioOn = on; s.RadioStation = Audio.Station; });
        }

        public string ClockText
        {
            get
            {
                int h = (int)hour, m = (int)((hour - h) * 60);
                return $"{(h % 12 == 0 ? 12 : h % 12)}:{m:00} {(h < 12 ? "AM" : "PM")}";
            }
        }

        public float PlayerYaw => Units.Yaw(City.Player.Heading);

        // MARK: Tutorial

        void TutorialTick()
        {
            var p = Session.Progress;
            if (SkipTitle || p.TutorialDone || p.Profile == null) { Hud.Tutorial(0, null); return; }
            var car = City.CurrentVehicle;
            var snap = new Tutorial.Snapshot
            {
                Driven = tutorialDriven, Braking = Braking, Speed = car?.State.Speed ?? 0, OnFoot = City.IsOnFoot,
                JobActive = Missions.Active,
            };
            if (Tutorial.Done(p.TutorialStep, snap))
            {
                p.TutorialStep++;
                tutorialDriven = 0;
                Audio.MenuCue(Cue.Checkpoint);
                if (p.TutorialStep >= Tutorial.StepCount)
                {
                    p.TutorialDone = true;
                    Session.Save();
                    Hud.Toast("Tutorial done. Port Aurora is yours.", Ui.Gold);
                    Hud.Tutorial(0, null);
                    return;
                }
                Hud.Toast("Nice!", Ui.Good);
            }
            Hud.Tutorial(p.TutorialStep, Tutorial.Prompt(p.TutorialStep));
        }

        // MARK: Drawing the street

        public static string ModelFor(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Vesper: return "kestrel";
                case VehicleID.Kestrel: return "kestrel";
                case VehicleID.RazorNoir: return "razor";
                case VehicleID.Stormhawk: return "razor";
                case VehicleID.Dorado: return "meridian";
                case VehicleID.HarborPatrol: return "meridian";
                case VehicleID.Ridgeback: return "haulmark";
                case VehicleID.Flicker: return "vexa";
                case VehicleID.Hauler: return "atlas";
                // Round 5 models (vehicles agent): city service vehicles and the dealer cars that now have their own body.
                case VehicleID.Bus: return "tidebus";
                case VehicleID.TowTruck: return "hookline";
                case VehicleID.Scooter: return "zipp";
                case VehicleID.Summit: return "bastion";
                case VehicleID.Arc: return "aerin";
                case VehicleID.Seabreeze: return "seabreeze";
                case VehicleID.Vandal: return "vexa";
                default:
                    if (Round9Fleet.Model(id) is string r9) return r9;   // round 9: exotics, bikes, aircraft, the flatbed
                    var n = VehicleLibrary.Names;
                    return n[((int)id * 7 + 3) % (n.Length - 2)];
            }
        }

        static readonly Color[] Palette =
        {
            new Color(0.08f, 0.09f, 0.1f), new Color(0.85f, 0.86f, 0.88f), new Color(0.5f, 0.52f, 0.55f),
            new Color(0.1f, 0.2f, 0.42f), new Color(0.55f, 0.08f, 0.06f), new Color(0.2f, 0.3f, 0.22f),
            new Color(0.75f, 0.6f, 0.35f), new Color(0.9f, 0.45f, 0.05f), new Color(0.25f, 0.12f, 0.3f),
        };

        static Color ColourFor(CityVehicle v)
        {
            if (v.Model == VehicleID.HarborPatrol) return new Color(0.92f, 0.93f, 0.95f);
            // Round 5 service liveries: Harbor Loop teal, Hookline orange, a red delivery scooter.
            if (v.Model == VehicleID.Bus) return new Color(0.05f, 0.55f, 0.58f);
            if (v.Model == VehicleID.TowTruck) return new Color(0.95f, 0.62f, 0.08f);
            if (v.Model == VehicleID.Scooter) return new Color(0.9f, 0.2f, 0.3f);
            if (v.Owned) return new Color(0.55f, 0.04f, 0.08f);
            if (Round9Fleet.Model(v.Model) != null) return Vehicles9Paint(v.Model);   // round 9 factory paints
            return Palette[(int)(unchecked((uint)v.Id * 2654435761u) % (uint)Palette.Length)];
        }

        /// <summary>Mirrors the sim into the scene. `dt` is 0 while frozen (animations hold). No allocations in steady state.</summary>
        void Sync(float dt, float realDt)
        {
            bool night = sky.Night > 0.35f;
            var camPos = Camera.Cam.transform.position;
            var camSim = Units.ToSim(camPos);
            float cullCars = CullCars * Units.PointsPerMetre, cullPeople = CullPeople * Quality.CrowdScale * PowerMode.CrowdScale * Units.PointsPerMetre;
            carsDrawn = peopleDrawn = 0;
            Fx.BeginFrame(Camera.Cam);
            int mine = City.CurrentVehicleIndex ?? -1;
            while (carViews.Count < City.Vehicles.Count) carViews.Add(null);
            for (int i = 0; i < City.Vehicles.Count; i++)
            {
                var v = City.Vehicles[i];
                var view = carViews[i];
                if (view != null && Model11Changed(i, v)) { vehiclePool.Release(view); carViews[i] = view = null; }   // round 11: a respawn changed its model
                if (v.Retired)
                {
                    if (view != null) { vehiclePool.Release(view); carViews[i] = null; }
                    continue;
                }
                float camDist = (float)(v.State.Position - camSim).Length;
                bool far = i != mine && camDist > cullCars;
                if (far) { view?.SetVisible(false); continue; }
                if (view == null)
                {
                    // Round 8: building cars is spread over frames (near ones and the player's never wait).
                    if (i != mine && !FrameBudget.TrySpawn(camDist < cullCars * 0.25f)) continue;
                    long built = FrameBudget.Begin();
                    view = vehiclePool.Get(ModelFor(v.Model), ColourFor(v), v.Model == VehicleID.HarborPatrol);
                    carViews[i] = view;
                    Model11Built(i, v);
                    if (ownedSlot.TryGetValue(i, out int slot)) ApplyPaint(view, slot);
                    ApplyLook(view, i);
                    FrameBudget.End(built);
                }
                view.SetVisible(true);
                carsDrawn++;
                float speed = Units.Speed(v.State.ForwardSpeed);
                bool isMine = mine == i;
                float steer = isMine ? lastSteer : 0f;
                bool braking = isMine ? Braking : speed < 1f && speed > -1f;
                view.Pose(Units.ToWorld(v.State.Position), Units.Yaw(v.State.Heading), speed, steer, braking, night || braking && isMine, dt);
                // Glows for the player's car and moving traffic (parked cars sit dark).
                if (isMine || speed > 0.5f || speed < -0.5f) Fx.Glow(view, night, isMine && Braking, camDist * Units.Metre);
            }

            // Harbor Patrol cruisers, with the lightbar going while they chase.
            seen.Clear();
            var patrols = City.Pursuit.Patrols;
            for (int i = 0; i < patrols.Count; i++)
            {
                var p = patrols[i];
                seen.Add(p.Id);
                if (!patrolViews.TryGetValue(p.Id, out var view))
                {
                    view = vehiclePool.Get("meridian", new Color(0.92f, 0.93f, 0.95f), true);
                    patrolViews[p.Id] = view;
                }
                float speed = Units.Speed(p.Car.ForwardSpeed);
                view.Pose(Units.ToWorld(p.Car.Position), Units.Yaw(p.Car.Heading), speed, 0, speed < 1f && speed > -1f, night, dt);
                view.SetSiren(p.Mode == PatrolMode.Chase || p.Parked, night, realDt);
                if (speed > 0.5f || speed < -0.5f) Fx.Glow(view, night, false, (float)(p.Car.Position - camSim).Length * Units.Metre);
                carsDrawn++;
            }
            scratch.Clear();
            foreach (var kv in patrolViews) if (!seen.Contains(kv.Key)) scratch.Add(kv.Key);
            for (int k = 0; k < scratch.Count; k++) { vehiclePool.Release(patrolViews[scratch[k]]); patrolViews.Remove(scratch[k]); }

            // Officers on foot.
            seen.Clear();
            for (int i = 0; i < City.Officers.Count; i++)
            {
                var o = City.Officers[i];
                seen.Add(o.Id);
                if (!officerViews.TryGetValue(o.Id, out var h))
                {
                    h = humanPool.Get(Looks.Officer(o.Id));
                    officerViews[o.Id] = h;
                }
                PoseOfficer(o, h, dt);
            }
            scratch.Clear();
            foreach (var kv in officerViews) if (!seen.Contains(kv.Key)) scratch.Add(kv.Key);
            for (int k = 0; k < scratch.Count; k++) { humanPool.Release(officerViews[scratch[k]]); officerViews.Remove(scratch[k]); }

            // Pedestrians: pooled bodies, hidden when far from the camera. CrowdDirector adds glances
            // at the player and passing cars, and idle habits when someone stands still.
            carsNow.Clear();
            for (int i = 0; i < City.Vehicles.Count; i++)
            {
                var v = City.Vehicles[i];
                if (v.Retired) continue;
                carsNow.Add((Units.ToWorld(v.State.Position), Units.Rotation(v.State.Heading) * Vector3.forward * Units.Speed(v.State.ForwardSpeed)));
            }
            crowdLife.Begin(player.Root.transform.position + Vector3.up * 1.6f, City.IsOnFoot, carsNow, dt);
            seen.Clear();
            var crowd = City.Crowd.People;
            for (int i = 0; i < crowd.Count; i++)
            {
                var p = crowd[i];
                if (!p.IsOut && p.Mode != PedestrianMode.Down) continue;
                seen.Add(p.Id);
                double dist = (p.Position - camSim).Length;
                bool far = dist > cullPeople;
                people.TryGetValue(p.Id, out var h);
                if (far)
                {
                    if (h != null && h.Root.activeSelf) h.Root.SetActive(false);
                    // Round 8: on a frame that built nothing, dress someone just beyond the draw distance (hidden).
                    else if (h == null && dist < cullPeople * 1.3f && FrameBudget.Ahead()) PrebuildPerson(p);
                    continue;
                }
                if (h == null)
                {
                    // Round 8: one body per frame (more within the 3 ms budget; anyone close never waits).
                    if (!FrameBudget.TrySpawn(dist < cullPeople * 0.35f)) continue;
                    long built = FrameBudget.Begin();
                    h = humanPool.Get(PedestrianLook(p));
                    people[p.Id] = h;
                    FrameBudget.End(built);
                }
                else if (!h.Root.activeSelf) h.Root.SetActive(true);
                PosePedestrian(p, h, dt);
                peopleDrawn++;
            }
            scratch.Clear();
            foreach (var kv in people) if (!seen.Contains(kv.Key)) scratch.Add(kv.Key);
            for (int k = 0; k < scratch.Count; k++) { humanPool.Release(people[scratch[k]]); people.Remove(scratch[k]); crowdLife.Forget(scratch[k]); }
            PoseSitters(camPos, dt);

            // The player and the camera.
            var car = City.CurrentVehicle;
            var cityCar = car != null ? carViews[City.CurrentVehicleIndex.Value] : null;
            if (State == Mode.Creating)
            {
                previewTime += realDt;
                var at = Units.ToWorld(GameCoreSpawns.SafehouseRoad.Position) + PreviewOffset;
                player.Pose(at, 12f * Mathf.Sin(previewTime * 0.6f), 0, HumanMotion.Stand, realDt);
                var target = at + Vector3.up * 1.0f + Vector3.right * 0.85f;
                var from = target + Vector3.forward * 3.6f + Vector3.up * 0.25f;
                Camera.Cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
                Camera.Cam.fieldOfView = 42f;
                Camera.Snap();
            }
            else if (State == Mode.Playing && PoseLoot(realDt)) { }   // Round 9: inside a building you broke into (Loot/LootFeatures.cs)
            else if (State == Mode.Playing && PoseLife(realDt)) { }   // Round 6: inside a room, or a street activity
            else if (State == Mode.Playing && PoseBoat(dt, realDt)) { }   // Round 7: on a rented boat (Meta/WaterFeatures.cs)
            else if (State == Mode.Playing && PoseFlight(dt, realDt)) { }   // Round 9: flying (Aircraft/FlightFeatures.cs)
            else if (car != null && cityCar != null)
            {
                player.AirLift = 0f;
                PosePlayerInVehicle(cityCar, dt);
                lastSteer = Mathf.Lerp(lastSteer, inputSteer, 0.3f);
                if (State == Mode.Title) TitleCamera(cityCar.Root.transform.position, realDt);
                else Camera.Follow(cityCar.Root.transform.position, cityCar.Root.transform.eulerAngles.y, Units.Speed(car.State.ForwardSpeed), false, cityCar.Length, Mathf.Max(dt, 0.0001f));
                Fx.PlayerCar(cityCar, car, Braking, inputSteerThrottle, night, DamageOf(City.CurrentVehicleIndex.Value), dt, reducedMotion);
                Controls.SetMode(true, City.CanExit ? "EXIT" : "");
            }
            else
            {
                var f = City.Foot;
                float speed = Units.Speed(f.Speed);
                var motion = speed > 2.6f ? HumanMotion.Run : speed > 0.2f ? HumanMotion.Walk : HumanMotion.Stand;
                if (punchTimer > 0) motion = HumanMotion.Punch;
                var pos = Units.ToWorld(f.Position, CityBuilder.Kerb * KerbAt(f.Position) + WorldGround.CanyonSim(f.Position));   // round 7: raised canyon road (round 9: the state's ground is in KerbAt)
                player.AirLift = SkateAirHeight;   // the rider leaves the ground with the board
                pos = MovementPose(pos, dt);   // Round 9 (Movement/MovementFeatures.cs): roofs, walls, parkour poses
                var focus = PosePlayerOnFoot(pos, Units.Yaw(f.Heading), speed, motion, dt);
                if (State == Mode.Title) TitleCamera(pos, realDt);
                else Camera.Follow(focus, Units.Yaw(f.Heading), speed, true, 0, Mathf.Max(dt, 0.0001f));
                Fx.PlayerCar(null, null, false, 0, night, null, dt, reducedMotion);
                Controls.SetMode(false, City.EnterableVehicle != null ? "ENTER" : "");
            }
            if (State == Mode.Playing)
                Hud.Show(car, hour, City, Session.Progress.Credits, Session.Settings.UseMph, Missions, Camera.Cam.transform.eulerAngles.y, PlayerYaw, realDt);
            punchTimer -= dt;
        }

        /// <summary>The title camera: a slow, high circle around the player's car.</summary>
        void TitleCamera(Vector3 focus, float dt)
        {
            titleAngle += dt * 7f;
            float a = titleAngle * Mathf.Deg2Rad;
            var from = focus + new Vector3(Mathf.Sin(a) * 15f, 6.5f, Mathf.Cos(a) * 15f);
            var look = focus + Vector3.up * 1.2f;
            Camera.Cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(look - from));
            Camera.Cam.fieldOfView = 55f;
            Camera.Snap();
        }

        float lastSteer, punchTimer, inputSteer, inputSteerThrottle;

        /// <summary>1 on raised ground (sidewalk, plaza), 0 on the road.</summary>
        float KerbAt(Vec2 p)
        {
            var k = City.District.Tile(p);
            // Round 9: out in Solara State the ground has height (as a multiple of the kerb, which every caller applies).
            return (k == TileKind.Sidewalk || k == TileKind.Plaza ? 1f : 0f) + StateWorld.GroundSim(p) / CityBuilder.Kerb;
        }

        public void NotePunch() => punchTimer = 0.35f;

        static void Kill(GameObject g)
        {
            if (Application.isPlaying) Destroy(g); else DestroyImmediate(g);
        }

        void OnDestroy()
        {
            Application.lowMemory -= OnLowMemory;
            if (Session != null) Session.SettingsChanged -= ApplySettings;
            if (Instance == this) { Instance = null; Ui.Clicked = null; }
        }
    }
}
