using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 combat in the street (phases 7-12): weapons in the hands, a deliberate over-the-shoulder aim (ADS zoom,
    /// shoulder swap, camera recoil that recovers, spread that blooms while firing or moving, real magazines and
    /// reloads, hit reactions and knockdown falls, sparks and dust), aim assist with a soft lock and an ADS snap,
    /// Heartline (time slows, the world drains and muffles, threats glow red through walls, tag and release to fire),
    /// the crews in every hood (work for them or rob their stash houses and stash cars, rival feuds), the hood alarm that
    /// brings the police two to three minutes after violence there, the escalating police (armed officers, heavy units,
    /// the helicopter at five stars), the gun shop and its permit, rare weapons in hidden cases, and the penalties
    /// (hospital ¢1,000; busted ¢1,000 + ¢2,500 bail; carried loot lost). Nothing here allocates in a firefight's frame.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public CombatState CombatSave => Round9State.Of<CombatState>(Session.Progress, CombatState.Key);
        public AimPrefs Aim => CombatSettings.Prefs;
        public Firefight Fight { get; private set; }
        public Heartline Pulse { get; private set; }
        public HoodAlarm HoodAlarm { get; private set; }
        public CombatHud CombatHud { get; private set; }
        public CombatControls CombatControls { get; private set; }
        public CombatShop GunShop { get; private set; }
        public CombatFx CombatFx { get; private set; }
        public PulseFx PulseFx { get; private set; }
        public CombatAudio CombatAudio { get; private set; }

        GunHandling gun;
        WeaponProps playerProps;
        readonly HumanView[] slotViews = new HumanView[Firefight.Capacity];
        readonly WeaponProps[] slotProps = new WeaponProps[Firefight.Capacity];
        readonly int[] slotIds = new int[Firefight.Capacity];
        readonly Vec2[] slotLast = new Vec2[Firefight.Capacity];
        readonly Dictionary<int, WeaponProps> officerProps = new Dictionary<int, WeaponProps>();
        readonly Dictionary<HumanView, WeaponProps> propsByView = new Dictionary<HumanView, WeaponProps>();
        readonly AimTarget[] targets = new AimTarget[96];
        readonly int[] targetSlot = new int[96];      // >= 0 firefight slot, -1000-id officer, -2 a person
        int targetCount;
        readonly float[] pelletYaw = new float[GunHandling.MaxPellets], pelletPitch = new float[GunHandling.MaxPellets];
        readonly Vector2[] tagScreen = new Vector2[HeartlineRules.MaxTags];
        List<StateAnchor> hoods = new List<StateAnchor>(), stashes = new List<StateAnchor>(), gunShops = new List<StateAnchor>();
        List<RareCache> caches = new List<RareCache>();
        GameObject[] cacheViews = new GameObject[0];
        bool[] hoodLive = new bool[0];
        int[] stashCar = new int[0];
        readonly bool[] provoked = new bool[Firefight.Teams];
        readonly CrewPost[] posts = new CrewPost[Crews.MembersPerHood];
        long eventSeen;
        float combatAnchorClock, hoodClock, absorbClock, heavyClock, markClock, feudClock = 240f, feudLeft;
        int feudTeam = -1;

        // Aim state (degrees; yaw is the Unity yaw, pitch is up-positive).
        public float AimYaw { get; private set; }
        public float AimPitch { get; private set; }
        public bool Drawn { get; private set; }
        public bool Aiming { get; private set; }
        public float AdsAmount { get; private set; }
        public int ShoulderSide { get; private set; } = 1;
        public int AimTargetId { get; private set; } = -1;
        public float CombatTimeScale { get; private set; } = 1f;
        float drawnW, shoulderW = 1f, swingT = -1f, sinceFire = 9f, lookDx, lookDy;
        bool adsToggled, aimWas, fireWas, pulseWas, wheelWas, holstered, haveAim;
        Vector3 aimPoint;
        Vec2 aimSim;
        // The weapon's spread on screen (pixels) for the crosshair.
        float spreadPx;
        bool onThreat;
        // Pending penalty (wake place) and the crew job in progress.
        bool wakePending;
        StateAnchor wakePlace;
        int jobHood = -1, jobPhase;
        CrewJobKind jobKind;
        Vec2 jobTarget;
        float jobTimer;
        public bool CrewJobActive => jobHood >= 0;
        public CrewJobKind? CrewJob => jobHood >= 0 ? jobKind : (CrewJobKind?)null;
        public string ActionShown { get; private set; }
        int actionKind = -1, actionIndex = -1;

        void InitCombat()
        {
            Fight = new Firefight(7);
            Pulse = new Heartline(CombatSave.HeartlineLevel);
            HoodAlarm = new HoodAlarm(11);
            CombatHud = new CombatHud(Hud.Root);
            CombatControls = new CombatControls(Controls);
            CombatControls.Reload += () => wantReload = true;
            CombatControls.Shoulder += SwapShoulder;
            CombatControls.Action += DoAction;
            CombatControls.NextWeapon += NextWeapon;
            GunShop = new CombatShop(menus);
            GunShop.Closed += () => { if (State == Mode.Playing && !Pause.IsOpen) Controls.SetVisible(true); FillInventory(); };
            CombatFx = new CombatFx(world);
            PulseFx = new PulseFx(world, Camera.Cam);
            CombatAudio = new CombatAudio(transform);
            playerProps = new WeaponProps(player, true);
            CombatSettings.Changed += ApplyAimSettings;
            Session.SettingsChanged += ApplyAimSettings;
            Session.SlotLoaded += () => { Pulse.SetLevel(CombatSave.HeartlineLevel); FillInventory(); };
            RefreshAnchors();
            FillInventory();
            ApplyAimSettings();
        }

        bool wantReload;

        void ApplyAimSettings() => CombatControls?.SetLeftHanded(Session.Settings.LeftHanded);

        /// <summary>The street's inventory from the save (a new city, a respawn, after the shop).</summary>
        public void FillInventory()
        {
            if (City == null) return;
            var s = CombatSave;
            s.Fill(City.Inventory);
            var w = City.Inventory.Equipped;
            gun = new GunHandling(w ?? WeaponID.Pistol, 0, 99);
            if (w is WeaponID e) gun.Switch(e, City.Inventory.AmmoFor(e), Arms.With(e, s.AttachmentsOf(e)));
        }

        void RefreshAnchors()
        {
            hoods = StateAnchors.All(AnchorKind.Hood);
            stashes.Clear();
            foreach (var h in hoods) stashes.Add(Crews.StashOf(h));
            gunShops = StateAnchors.All(AnchorKind.GunShop);
            if (hoodLive.Length != hoods.Count) { hoodLive = new bool[hoods.Count]; stashCar = new int[hoods.Count]; for (int i = 0; i < stashCar.Length; i++) stashCar[i] = -1; }
            caches = RareCaches.All(City.District);
            if (cacheViews.Length != caches.Count)
            {
                foreach (var v in cacheViews) if (v != null) { if (Application.isPlaying) Object.Destroy(v); else Object.DestroyImmediate(v); }
                cacheViews = new GameObject[caches.Count];
                for (int i = 0; i < caches.Count; i++) cacheViews[i] = MakeCase(caches[i]);
            }
            for (int i = 0; i < caches.Count; i++) cacheViews[i].transform.position = Units.ToWorld(caches[i].Position, KerbAt(caches[i].Position) * CityBuilder.Kerb);
        }

        /// <summary>A hard case with a faint glow, where a rare weapon waits.</summary>
        GameObject MakeCase(RareCache c)
        {
            var go = new GameObject("RareCase " + c.Id);
            go.transform.SetParent(world, false);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(go.transform, false);
            body.transform.localScale = new Vector3(0.9f, 0.22f, 0.35f);
            body.transform.localPosition = new Vector3(0f, 0.11f, 0f);
            body.GetComponent<Renderer>().sharedMaterial = Mats.Lit("w.case", new Color(0.12f, 0.12f, 0.13f), 0.5f, 0.3f);
            var lid = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(lid.GetComponent<Collider>());
            lid.transform.SetParent(go.transform, false);
            lid.transform.localScale = new Vector3(0.92f, 0.03f, 0.37f);
            lid.transform.localPosition = new Vector3(0f, 0.235f, 0f);
            lid.GetComponent<Renderer>().sharedMaterial = Mats.Glow("w.case.trim", new Color(1f, 0.8f, 0.35f), new Color(1.2f, 0.9f, 0.3f));
            var gunGo = new GameObject("Weapon");
            gunGo.transform.SetParent(go.transform, false);
            gunGo.transform.localPosition = new Vector3(-0.25f, 0.33f, 0f);
            gunGo.transform.localRotation = Quaternion.Euler(0f, 90f, 90f);
            var m = WeaponMeshes.Get(c.Weapon);
            gunGo.AddComponent<MeshFilter>().sharedMesh = m.Mesh;
            gunGo.AddComponent<MeshRenderer>().sharedMaterials = m.Mats;
            return go;
        }

        // ------------------------------------------------------------ input

        /// <summary>A drag on the right of the screen: aims while a weapon is out (true = used).</summary>
        bool CombatLook(Vector2 d)
        {
            if (Fight == null || !Drawn) return false;
            lookDx += d.x; lookDy += d.y;
            return true;
        }

        void SwapShoulder() { ShoulderSide = -ShoulderSide; Haptics.Selection(); }

        void NextWeapon()
        {
            if (!City.IsOnFoot) return;
            if (holstered && City.Inventory.Equipped != null) { holstered = false; return; }
            City.Inventory.Cycle();
            Haptics.Selection();
        }

        static bool PadHeld(Gamepad pad, int b)
        {
            switch (b)
            {
                case 0: return pad.buttonSouth.isPressed;
                case 1: return pad.buttonEast.isPressed;
                case 2: return pad.buttonWest.isPressed;
                case 3: return pad.buttonNorth.isPressed;
                case 4: return pad.leftShoulder.isPressed;
                case 5: return pad.rightShoulder.isPressed;
                case 6: return pad.leftTrigger.ReadValue() > 0.3f;
                case 7: return pad.rightTrigger.ReadValue() > 0.3f;
                case 8: return pad.startButton.isPressed;
                case 9: return pad.selectButton.isPressed;
                case 10: return pad.leftStickButton.isPressed;
                case 11: return pad.rightStickButton.isPressed;
                case 12: return pad.dpad.up.isPressed;
                case 13: return pad.dpad.down.isPressed;
                case 14: return pad.dpad.left.isPressed;
                default: return pad.dpad.right.isPressed;
            }
        }

        bool padAim, padFire, padReload, padWheel, padPulse, padShoulder, padShoulderWas, padReloadWas;

        void ReadCombatPad()
        {
            padAim = padFire = padReload = padWheel = padPulse = padShoulder = false;
            var pad = Gamepad.current;
            if (pad == null || !Pad.Active) return;
            var map = Aim.Pad;
            padAim = PadHeld(pad, map[(int)CombatPadAction.Aim]);
            padFire = PadHeld(pad, map[(int)CombatPadAction.Fire]);
            padReload = PadHeld(pad, map[(int)CombatPadAction.Reload]);
            padWheel = PadHeld(pad, map[(int)CombatPadAction.Wheel]);
            padPulse = PadHeld(pad, map[(int)CombatPadAction.Heartline]);
            padShoulder = PadHeld(pad, map[(int)CombatPadAction.Shoulder]);
        }

        // ------------------------------------------------------------ per frame, before the views

        /// <summary>Smoke test: bytes the combat layer allocated in its own per-frame work (CombatTick + CombatLate).</summary>
        public static bool MeasureCombatAlloc;
        public static long CombatAllocBytes;
        City combatCity;

        void CombatTick(float dt, float realDtIn)
        {
            if (Fight == null) return;
            long a0 = MeasureCombatAlloc ? System.GC.GetAllocatedBytesForCurrentThread() : 0;
            CombatTickInner(dt, realDtIn);
            if (MeasureCombatAlloc) CombatAllocBytes += System.GC.GetAllocatedBytesForCurrentThread() - a0;
        }

        void CombatTickInner(float dt, float realDtIn)
        {
            if (!ReferenceEquals(combatCity, City))
            {
                // A new street (new game, a slot loaded): its inventory from the save, hoods and stash cars rebuilt.
                combatCity = City;
                Fight.Clear();
                for (int i = 0; i < hoodLive.Length; i++) { hoodLive[i] = false; stashCar[i] = -1; }
                FillInventory();
                combatAnchorClock = 0f;
            }
            float realDt = Application.isPlaying && Time.timeScale > 0.001f ? realDtIn / Time.timeScale : realDtIn;
            realDt = Mathf.Min(realDt, 0.1f);
            CombatControls.Tick(realDt);
            GunShop.Tick(realDt);   // round 11 integration: the sheet never faded away after DONE (nothing ticked its fader)
            bool playing = State == Mode.Playing && !Frozen && Recovering <= 0f && !GunShop.IsOpen;
            combatAnchorClock -= realDt;
            if (combatAnchorClock <= 0f && Fight.Alive() == 0) { combatAnchorClock = 30f; RefreshAnchors(); }
            if (!playing)
            {
                if (Pulse.Active) Pulse.End();
                Pulse.Step(realDt);
                SetTimeScale(1f);
                CombatControls.Show(false, false, false, null, false, Controls.ButtonScale, Controls.ButtonOpacity);
                if (CombatControls.Wheel.IsOpen) CombatControls.Wheel.Close(out _);
                return;
            }
            ReadCombatPad();
            var inv = City.Inventory;
            var s = CombatSave;
            absorbClock -= realDt;
            if (absorbClock <= 0f) { absorbClock = 0.5f; s.Absorb(inv); }

            // The weapon in hand.
            var eq = inv.Equipped;
            if (eq is WeaponID e0 && (e0 != gun.Weapon || gun.InMag > inv.AmmoFor(e0))) gun.Switch(e0, inv.AmmoFor(e0), Arms.With(e0, s.AttachmentsOf(e0)));
            bool knocked = City.Health <= 0;
            Drawn = City.IsOnFoot && eq != null && !holstered && !knocked && !City.OnBoard;
            CombatStance = Drawn;   // round 9 integration: movement strafes in stance while a weapon is out
            var info = eq is WeaponID ew ? Arms.With(ew, s.AttachmentsOf(ew)) : Arms.Info(WeaponID.Bat);
            bool melee = info.IsMelee;
            int reserve = eq is WeaponID rw ? inv.AmmoFor(rw) : 0;
            if (eq != null && gun.Step(dt, info, reserve)) CombatAudio.Play(CombatAudio.Sound.Click, 0.6f);

            // Weapon wheel (touch hold or pad), slowing the street while it's open.
            bool wheel = (CombatControls.WheelHeld || padWheel) && City.IsOnFoot;
            if (wheel && !wheelWas) CombatControls.Wheel.Open(inv);
            if (wheel)
            {
                if (padWheel && Gamepad.current != null) CombatControls.Wheel.Point(Gamepad.current.rightStick.ReadValue(), 0.5f);
                else CombatControls.Wheel.Point(CombatControls.WeaponDrag, 30f);
            }
            if (!wheel && wheelWas && CombatControls.Wheel.Close(out var picked))
            {
                if (picked is WeaponID pw) { inv.Equip(pw); holstered = false; }
                else holstered = true;
            }
            wheelWas = wheel;

            // Aim (hold or toggle).
            bool aimInput = CombatControls.AimHeld || padAim || MouseAim();
            if (Aim.AdsToggle) { if (aimInput && !aimWas) adsToggled = !adsToggled; }
            else adsToggled = aimInput;
            aimWas = aimInput;
            bool wasAiming = Aiming;
            Aiming = Drawn && adsToggled && !melee;
            if (!Drawn) adsToggled = false;
            AdsAmount = Mathf.MoveTowards(AdsAmount, Aiming ? 1f : 0f, realDt / 0.2f);
            drawnW = Mathf.MoveTowards(drawnW, Drawn ? 1f : 0f, realDt / 0.3f);
            shoulderW = Mathf.MoveTowards(shoulderW, ShoulderSide, realDt / 0.25f);
            if (padShoulder && !padShoulderWas) SwapShoulder();
            padShoulderWas = padShoulder;

            // Look: the drag (or right stick, or gyro) turns the aim; sensitivity hip/aimed.
            if (Drawn && !haveAim)
            {
                var f = Camera.Cam.transform.forward;
                AimYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                AimPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg + 6f, -40f, 50f);
                haveAim = true;
            }
            if (!Drawn) haveAim = false;
            float sens = Mathf.Lerp(Aim.HipSensitivity, Aim.AdsSensitivity, AdsAmount) * Session.Settings.CameraSensitivity;
            float inv_ = Aim.InvertY ? -1f : 1f;
            AimYaw += lookDx * sens;
            AimPitch += lookDy * 0.6f * sens * inv_;
            lookDx = lookDy = 0f;
            if (Pad.Active && Drawn)
            {
                var ls = Pad.Look;
                AimYaw += ls.x * 160f * sens * realDt;
                AimPitch += ls.y * 110f * sens * realDt * inv_;
            }
            if (Aim.Gyro && Aiming && UnityEngine.InputSystem.Gyroscope.current != null)
            {
                if (!UnityEngine.InputSystem.Gyroscope.current.enabled) InputSystem.EnableDevice(UnityEngine.InputSystem.Gyroscope.current);
                var g = UnityEngine.InputSystem.Gyroscope.current.angularVelocity.ReadValue();
                AimYaw -= g.y * Mathf.Rad2Deg * realDt * 0.8f;
                AimPitch += g.x * Mathf.Rad2Deg * realDt * 0.8f * inv_;
            }
            AimPitch = Mathf.Clamp(AimPitch, -50f, 55f);

            // Who could be aimed at, and aim assist.
            if (Drawn) GatherTargets();
            else targetCount = 0;
            AimTargetId = -1;
            if (Drawn && !melee)
            {
                if (Aiming && !wasAiming && Aim.Snap)
                {
                    int sn = AimLock.Snap(AimYaw, AimPitch, targets, targetCount, Aim.Assist);
                    if (sn >= 0) { AimYaw = targets[sn].Yaw; AimPitch = targets[sn].Pitch; }
                }
                int lk = AimLock.Soft(AimYaw, AimPitch, targets, targetCount, Aim.Assist, Aiming, realDt, out float dy, out float dp);
                AimYaw += dy; AimPitch += dp;
                if (lk >= 0) AimTargetId = targetSlot[lk];
            }
            float move01 = Mathf.Clamp01((float)City.Foot.Speed / 90f);
            float spread = Drawn ? gun.Spread(info, Aiming, move01) : 0f;
            spreadPx = spread / Mathf.Max(1f, Camera.Cam.fieldOfView) * Screen.height;
            onThreat = Drawn && AimLock.OnTarget(AimYaw, AimPitch, targets, targetCount, Mathf.Max(1f, spread));

            // The body faces the aim while a weapon is out.
            if (Drawn) City.Foot.Heading = (90f - AimYaw) * Mathf.Deg2Rad;
            ComputeAimPoint(info);

            // Heartline.
            bool pulseIn = CombatControls.PulseHeld || padPulse || KeyHeld(UnityEngine.InputSystem.Key.Z);
            if (pulseIn && !pulseWas && City.IsOnFoot) { if (Pulse.Begin()) CombatAudio.Heart = 1f; }
            if (!pulseIn && pulseWas && Pulse.Active) ReleasePulse(info);
            pulseWas = pulseIn;
            if (Pulse.Step(realDt)) ReleasePulse(info);
            CombatAudio.Heart = Pulse.Amount;
            SetTimeScale(Mathf.Min(Pulse.TimeScale, CombatControls.Wheel.IsOpen ? 0.35f : 1f));

            // Fire, reload, swing.
            bool fireIn = CombatControls.FireHeld || padFire || MouseFire();
            bool auto = Aim.AutoFire && Drawn && !melee && onThreat;
            bool reloadIn = wantReload || padReload && !padReloadWas || KeyDown(UnityEngine.InputSystem.Key.R);
            padReloadWas = padReload;
            wantReload = false;
            if (Drawn && eq is WeaponID w)
            {
                if (reloadIn && gun.StartReload(info, reserve)) CombatAudio.Play(CombatAudio.Sound.Reload);
                bool trigger = fireIn && (info.Automatic || !fireWas) || auto;
                if (Pulse.Active && Aiming && fireIn && !fireWas)
                {
                    // In Heartline, FIRE tags the target under the crosshair instead.
                    if (AimTargetId >= 0 && Pulse.TagTarget(AimTargetId)) { Haptics.Selection(); CombatAudio.Play(CombatAudio.Sound.Click, 0.5f); }
                }
                else if (trigger)
                {
                    if (!melee && gun.InMag <= 0 && gun.Reloading <= 0)
                    {
                        if (!fireWas || auto) CombatAudio.Play(CombatAudio.Sound.Click, 0.8f);
                        if (!gun.StartReload(info, reserve) && !fireWas) { inv.SwitchIfEmpty(); }
                    }
                    else FireOnce(w, info, move01, Pulse.Amount);
                }
            }
            fireWas = fireIn;
            sinceFire += dt;
            if (swingT >= 0f) { swingT += dt / 0.45f; if (swingT > 1f) swingT = -1f; }

            // The street: the firefight, hood life, the alarm, police units, the crew job, a feud.
            Fight.Step(dt, City, City.Foot.Position, City.IsOnFoot, move01, knocked || Recovering > 0f);
            if (Fight.CarHits >= 4 && City.CurrentVehicle != null) { City.CurrentVehicle.Damage += 1; Fight.CarHits = 0; }
            HoodTick(dt, realDt);
            if (HoodAlarm.Step(dt))
            {
                bool near = (City.PlayerPosition - HoodAlarm.Scene).Length < Crews.TurfRadius * 1.5;
                City.Pursuit.RaiseAlarm(HoodAlarm.CallHeat(near), HoodAlarm.Scene);
                Hud.Toast(Loc.T("Someone called the police"), Ui.Sunset);
            }
            PoliceTick(dt);
            JobTick(dt);
            ReadFightEvents();
            ResolveAction();
            CombatControls.Show(City.IsOnFoot, eq != null && !holstered, melee, ActionShown, Aim.AdsToggle && adsToggled, Controls.ButtonScale, Controls.ButtonOpacity);
            int mask = 0;
            if (Drawn) for (int i = 0; i < Aim.Pad.Length; i++) mask |= 1 << Aim.Pad[i];
            Pad.CombatMask = mask;
        }

        static bool KeyHeld(Key k) { var kb = Keyboard.current; return kb != null && kb[k].isPressed; }
        static bool KeyDown(Key k) { var kb = Keyboard.current; return kb != null && kb[k].wasPressedThisFrame; }
        static bool MouseAim() { var m = Mouse.current; return m != null && Application.isEditor && m.rightButton.isPressed; }
        static bool MouseFire() { var m = Mouse.current; return m != null && Application.isEditor && m.leftButton.isPressed && Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed; }

        void SetTimeScale(float t)
        {
            CombatTimeScale = t;
            if (!Application.isPlaying) return;
            if (Mathf.Abs(Time.timeScale - t) > 0.001f) Time.timeScale = t;
        }

        /// <summary>The aim camera's ray: what it's pointing at (a target under the crosshair, a wall, or far away).</summary>
        void ComputeAimPoint(in ArmsInfo info)
        {
            var cam = Camera.Cam.transform;
            var rot = Quaternion.Euler(-AimPitch, AimYaw, 0f);
            var dir = rot * Vector3.forward;
            var origin = cam.position;
            float range = (float)(info.IsMelee ? 3.0 : (City.Inventory.Equipped is WeaponID w ? w.Spec().Range : 400) * Units.Metre);
            aimPoint = origin + dir * range;
            if (Physics.Raycast(origin, dir, out var hit, range, ~0, QueryTriggerInteraction.Ignore)) aimPoint = hit.point;
            if (AimTargetId >= 0 && TargetWorld(AimTargetId, out var tp) && Vector3.Angle(dir, tp - origin) < 2.5f) aimPoint = tp;
            aimSim = Units.ToSim(aimPoint);
        }

        bool TargetWorld(int id, out Vector3 p)
        {
            p = default;
            if (id >= 0 && id < Firefight.Capacity && Fight.H[id].Used) { p = Units.ToWorld(Fight.H[id].Position, 1.25f); return true; }
            if (id <= -1000)
            {
                int oid = -1000 - id;
                for (int i = 0; i < City.Officers.Count; i++)
                    if (City.Officers[i].Id == oid) { p = Units.ToWorld(City.Officers[i].Position, 1.25f); return true; }
            }
            return false;
        }

        void GatherTargets()
        {
            targetCount = 0;
            var cam = Camera.Cam.transform.position;
            var me = City.Foot.Position;
            const double reach = 900;
            for (int i = 0; i < Fight.Count && targetCount < targets.Length; i++)
            {
                ref var h = ref Fight.H[i];
                if (!h.Used || h.IsDown || (h.Position - me).Length > reach) continue;
                AddTarget(cam, Units.ToWorld(h.Position, 1.25f), Fight.HostileToPlayer[h.Team] && h.Aware >= 0.5f || h.IsPolice,
                          PatrolBrain.LineOfSight(me, h.Position, City.District), i);
            }
            bool copsHostile = City.Standoff.IsFiring || City.Pursuit.Heat.Stars >= 2;
            for (int i = 0; i < City.Officers.Count && targetCount < targets.Length; i++)
            {
                var o = City.Officers[i];
                if (o.IsDown || (o.Position - me).Length > reach) continue;
                AddTarget(cam, Units.ToWorld(o.Position, 1.25f), copsHostile, PatrolBrain.LineOfSight(me, o.Position, City.District), -1000 - o.Id);
            }
        }

        void AddTarget(Vector3 cam, Vector3 p, bool threat, bool visible, int slot)
        {
            var d = p - cam;
            float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z);
            targets[targetCount] = new AimTarget
            {
                Yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, Pitch = Mathf.Atan2(d.y, Mathf.Max(0.05f, flat)) * Mathf.Rad2Deg,
                Distance = d.magnitude, Threat = threat, Visible = visible, Id = slot,
            };
            targetSlot[targetCount] = slot;
            targetCount++;
        }

        /// <summary>One trigger pull: rounds (pellets) down the street, noise, recoil, effects, sound, haptics.</summary>
        void FireOnce(WeaponID w, in ArmsInfo info, float move01, float steady)
        {
            var spec = w.Spec();
            int n = gun.Fire(info, (float)spec.FireInterval, Aiming, move01, steady, pelletYaw, pelletPitch);
            if (n == 0) return;
            sinceFire = 0f;
            var s = CombatSave;
            var parts = s.AttachmentsOf(w);
            var origin = City.Foot.Position;
            var muzzle = playerProps.Muzzle;
            double baseAngle = Mathf.Atan2((float)(aimSim.Y - origin.Y), (float)(aimSim.X - origin.X));
            if ((aimSim - origin).Length < 8) baseAngle = (90f - AimYaw) * Mathf.Deg2Rad;
            if (info.IsMelee)
            {
                swingT = 0f;
                CombatAudio.Play(CombatAudio.Sound.Swing);
                var o = City.Swing(Fight, origin, City.Foot.Heading, 26, info.Damage, w);
                AfterHit(o, w, muzzle, true);
                return;
            }
            City.Inventory.ConsumeRound();
            double loud = Arms.Loudness(w, parts);
            City.GunfireNoise(origin + Vec2.Unit(baseAngle) * 8, loud);
            HoodViolence(origin, loud);
            for (int i = 0; i < n; i++)
            {
                double ang = baseAngle - pelletYaw[i] * Mathf.Deg2Rad;
                var o = City.FireRound(Fight, origin + Vec2.Unit(ang) * 6, ang, spec.Range, info.Damage, spec.Damage, w);
                AfterHit(o, w, muzzle, i == 0);
            }
            playerAnimKick = true;
            CombatAudio.Play(CombatAudio.For(w, parts), 0.9f, Random.Range(0.94f, 1.06f));
            if (Aim.HapticFire) Haptics.Impact(info.Class == WeaponClass.Shotgun || info.Class == WeaponClass.Marksman ? 0.6f : 0.35f, HapticCategory.Punches);
            if (!reducedMotion) Camera.Impact(0.04f * Aim.RecoilShake * (info.KickPitch / 3f));
            if (gun.InMag == 0) gun.StartReload(info, City.Inventory.AmmoFor(w));
        }

        bool playerAnimKick;

        void AfterHit(City.ShotOutcome o, WeaponID w, Vector3 muzzle, bool first)
        {
            float dist = (float)(o.End - City.Foot.Position).Length * Units.Metre;
            float endY = o.Kind != City.ShotHitKind.Nothing ? 1.2f : Mathf.Clamp(muzzle.y + Mathf.Tan(AimPitch * Mathf.Deg2Rad) * dist, 0.05f, 8f);
            var end = Units.ToWorld(o.End, endY);
            int kind = o.Kind == City.ShotHitKind.Hostile || o.Kind == City.ShotHitKind.Officer || o.Kind == City.ShotHitKind.Person ? 2
                     : o.Kind == City.ShotHitKind.Patrol ? 3 : o.Wall ? 1 : 0;
            if (!Arms.Info(w).IsMelee) CombatFx.Shot(muzzle, end, kind, Arms.Loudness(w, CombatSave.AttachmentsOf(w)) < 1, reducedMotion);
            if (o.Kind == City.ShotHitKind.Nothing) return;
            CombatHud.HitMarker(o.Down);
            if (first) CombatAudio.Play(CombatAudio.Sound.Impact, 0.5f);
            switch (o.Kind)
            {
                case City.ShotHitKind.Hostile:
                {
                    ref var h = ref Fight.H[o.Index];
                    if (!h.IsPolice && h.Team < Crews.All.Length)
                    {
                        provoked[h.Team] = true;
                        Crews.Provoke(CombatSave, Crews.All[h.Team]);
                        Fight.Alarm(h.Team, h.Position);
                        if (h.Hood >= 0) HoodAlarm.Trigger(h.Hood, h.Position);
                    }
                    if (o.Down) { CombatSave.Kills++; Pulse.Takedown(); }
                    break;
                }
                case City.ShotHitKind.Officer:
                    if (o.Down) { CombatSave.PoliceDowned++; Pulse.Takedown(); }
                    break;
                case City.ShotHitKind.Person:
                {
                    int hood = Crews.HoodAt(hoods, o.End);
                    if (hood >= 0) HoodAlarm.Trigger(hood, o.End);
                    break;
                }
            }
        }

        /// <summary>Gunfire in a hood: the crew there turns on you (unless you work with them) and the alarm starts.</summary>
        void HoodViolence(Vec2 at, double loud)
        {
            if (loud <= 0) return;
            int hood = Crews.HoodAt(hoods, at);
            if (hood < 0) return;
            HoodAlarm.Trigger(hood, at);
            var crew = Crews.ForHood(hood);
            if (CombatSave.StanceWith(crew.Key) == CrewStance.Working) return;
            if (loud >= 1 || (at - hoods[hood].Position).Length < Crews.TurfRadius * 0.5)
            {
                provoked[crew.Index] = true;
                Fight.Alarm(crew.Index, at);
            }
        }

        void ReleasePulse(in ArmsInfo info)
        {
            int n = Pulse.End();
            if (n == 0 || !(City.Inventory.Equipped is WeaponID w) || info.IsMelee) return;
            var spec = w.Spec();
            var origin = City.Foot.Position;
            for (int i = 0; i < n; i++)
            {
                int id = Pulse.Tag(i);
                if (!TargetWorld(id, out var tp)) continue;
                if (!City.Inventory.ConsumeRound()) break;
                if (gun.InMag > 0) gun.InMag--;
                var t = Units.ToSim(tp);
                double ang = System.Math.Atan2(t.Y - origin.Y, t.X - origin.X);
                var o = City.FireRound(Fight, origin + Vec2.Unit(ang) * 6, ang, spec.Range * 1.2, Arms.Info(w).Damage * 1.6f, spec.Damage + 1, w);
                AfterHit(o, w, playerProps.Muzzle, true);
                CombatAudio.Play(CombatAudio.For(w, CombatSave.AttachmentsOf(w)), 0.9f);
                if (i == 0) City.GunfireNoise(origin, Arms.Loudness(w, CombatSave.AttachmentsOf(w)));
            }
            HoodViolence(origin, Arms.Loudness(w, CombatSave.AttachmentsOf(w)));
            Pulse.ClearTags();
            playerAnimKick = true;
        }

        // ------------------------------------------------------------ the hoods

        void HoodTick(float dt, float realDt)
        {
            for (int c = 0; c < Crews.All.Length; c++)
                Fight.HostileToPlayer[c] = provoked[c] || CombatSave.StanceWith(Crews.All[c].Key) == CrewStance.Hostile;
            hoodClock -= realDt;
            if (hoodClock > 0f) return;
            hoodClock = 0.5f;
            var me = City.PlayerPosition;
            for (int i = 0; i < hoods.Count; i++)
            {
                double d = (hoods[i].Position - me).Length;
                if (hoodLive[i] && !HoodHasMembers(i)) hoodLive[i] = false;   // cleared (a new street, a test)
                if (!hoodLive[i] && d < Crews.TurfRadius + 900) SpawnHood(i);
                else if (hoodLive[i] && d > Crews.TurfRadius + 1400) { Fight.Clear(-1, i); hoodLive[i] = false; }
            }
            // A feud: now and then rivals come into the hood you're in.
            feudClock -= 0.5f;
            if (feudLeft > 0f)
            {
                feudLeft -= 0.5f;
                if (feudLeft <= 0f && feudTeam >= 0) { Fight.Clear(feudTeam, 100 + feudTeam); Fight.Feuding[feudTeam] = false; feudTeam = -1; }
            }
            int at = Crews.HoodAt(hoods, me);
            if (feudClock <= 0f && at >= 0 && feudTeam < 0 && jobHood < 0 && Application.isPlaying)   // (not in the scripted smoke)
            {
                feudClock = 240f + Random.Range(0f, 120f);
                StartFeud(at, 3);
            }
        }

        bool HoodHasMembers(int hood)
        {
            for (int k = 0; k < Fight.Count; k++) if (Fight.H[k].Used && Fight.H[k].Hood == hood) return true;
            return false;
        }

        /// <summary>Rivals of the crew in hood `hood` arrive at the edge of the turf, `count` of them.</summary>
        public void StartFeud(int hood, int count)
        {
            var crew = Crews.ForHood(hood);
            var rival = Crews.Rival(crew);
            feudTeam = rival.Index;
            Fight.Feuding[rival.Index] = true;
            feudLeft = 90f;
            var c = hoods[hood].Position;
            for (int k = 0; k < count; k++)
            {
                double a = k * 0.4 + 1.1;
                var p = RareCaches.Walkable(City.District, c + Vec2.Unit(a) * (Crews.TurfRadius * 0.7));
                Fight.Spawn(rival.Index, HostileRole.Raider, p, a + System.Math.PI, rival.Arms[k % rival.Arms.Length], 100 + rival.Index);
            }
            Hud.Toast(Loc.F("{0} are moving on {1}", rival.Name, hoods[hood].Name), Ui.Sunset);
        }

        void SpawnHood(int i)
        {
            var crew = Crews.ForHood(i);
            Crews.Posts(hoods[i], posts);
            for (int k = 0; k < posts.Length; k++)
            {
                var role = posts[k].Role == 1 ? HostileRole.Lookout : posts[k].Role == 2 ? HostileRole.Contact : posts[k].Role == 3 ? HostileRole.Guard : HostileRole.Member;
                var p = RareCaches.Walkable(City.District, posts[k].Position);
                Fight.Spawn(crew.Index, role, p, posts[k].Heading, crew.Arms[k % crew.Arms.Length], i);
            }
            hoodLive[i] = true;
            if (stashCar[i] < 0)
            {
                var spot = RareCaches.Walkable(City.District, stashes[i].Position + new Vec2(-90, 40));
                stashCar[i] = City.ParkVehicle(VehicleID.Dorado, spot, 0.3);
            }
        }

        // ------------------------------------------------------------ police

        void PoliceTick(float dt)
        {
            int stars = City.Pursuit.Heat.Stars;
            int want = PoliceResponse.HeavyUnits(stars);
            int alive = Fight.Alive(Firefight.PoliceTeam);
            heavyClock -= dt;
            if (alive < want && heavyClock <= 0f && City.IsOnFoot)
            {
                heavyClock = 6f;
                var me = City.Foot.Position;
                for (int tries = 0; tries < 8; tries++)
                {
                    double a = Random.Range(0f, Mathf.PI * 2f);
                    var p = me + Vec2.Unit(a) * Random.Range(380f, 520f);
                    if (City.District.Tile(p).IsSolid()) continue;
                    Fight.Spawn(Firefight.PoliceTeam, HostileRole.Heavy, p, a + System.Math.PI, stars >= 5 ? WeaponID.BattleRifle : WeaponID.Carbine, -1,
                                PoliceResponse.HeavyHealth, PoliceResponse.HeavyArmor);
                    Fight.Alarm(Firefight.PoliceTeam, me);
                    break;
                }
            }
            if (stars <= 2 && alive > 0)
            {
                // They pull back once the heat drops (the fallen are picked up too).
                for (int i = 0; i < Fight.Count; i++) if (Fight.H[i].Used && Fight.H[i].IsPolice) Fight.Remove(i);
            }
        }

        // ------------------------------------------------------------ crew jobs

        /// <summary>Called by the phone: take a job from the crew in hood `hood`.</summary>
        public bool StartCrewJob(int hood, CrewJobKind kind)
        {
            if (jobHood >= 0 || hood < 0 || hood >= hoods.Count) return false;
            var crew = Crews.ForHood(hood);
            if (!Crews.StartWorking(CombatSave, crew)) return false;
            provoked[crew.Index] = false;
            jobHood = hood; jobKind = kind; jobPhase = 0; jobTimer = 0f;
            jobTarget = kind == CrewJobKind.Courier ? StateAnchors.Get(AnchorKind.SideMission, hood + 1).Position
                      : kind == CrewJobKind.Collect ? StateAnchors.Get(AnchorKind.House, hood).Position
                      : stashes[hood].Position;
            jobTarget = RareCaches.Walkable(City.District, jobTarget);
            SetWaypoint(jobTarget);
            Hud.Toast(Loc.F("{0}: {1}", crew.Contact, Loc.T(Crews.JobTitle(kind))), Ui.ToColor(crew.Colour));
            Session.Save();
            return true;
        }

        public void CrewChanged(CrewDef c) { provoked[c.Index] = false; Session.Save(); }

        void JobTick(float dt)
        {
            if (jobHood < 0) return;
            var crew = Crews.ForHood(jobHood);
            double d = (City.PlayerPosition - jobTarget).Length;
            switch (jobKind)
            {
                case CrewJobKind.Courier:
                    if (d < 70) CompleteJob(crew);
                    break;
                case CrewJobKind.Collect:
                    if (d < 70) { jobTimer += dt; if (jobTimer > 3f) CompleteJob(crew); }
                    else jobTimer = 0f;
                    break;
                default:
                    if (jobPhase == 0 && d < 160)
                    {
                        jobPhase = 1; jobTimer = 60f;
                        var rival = Crews.Rival(crew);
                        provoked[rival.Index] = true;
                        StartFeud(jobHood, 4);
                    }
                    else if (jobPhase == 1)
                    {
                        jobTimer -= dt;
                        if (jobTimer <= 0f || feudTeam >= 0 && Fight.Alive(feudTeam) == 0) CompleteJob(crew);
                    }
                    break;
            }
        }

        void CompleteJob(CrewDef crew)
        {
            int pay = Crews.CompleteJob(Session.Progress, CombatSave, crew, jobKind);
            Hud.Toast(Loc.F("{0} done  +{1}", Loc.T(Crews.JobTitle(jobKind)), Ui.Credits(pay)), Ui.Gold);
            CombatAudio.Play(CombatAudio.Sound.Reload, 0.3f);
            Haptics.Success();
            jobHood = -1;
            Session.Save();
        }

        void CancelJob() { jobHood = -1; jobPhase = 0; }

        // ------------------------------------------------------------ the action button

        void ResolveAction()
        {
            ActionShown = null; actionKind = -1; actionIndex = -1;
            if (!City.IsOnFoot) return;
            if (RobberyAction10(true)) return;   // Round 10 (Robbery/RobberyFeatures.cs): DEMAND during a hold-up or carjack
            var me = City.Foot.Position;
            for (int i = 0; i < gunShops.Count; i++)
                if ((gunShops[i].Position - me).Length < 90) { ActionShown = "GUN SHOP"; actionKind = 0; actionIndex = i; return; }
            var s = CombatSave;
            for (int i = 0; i < caches.Count; i++)
                if (!s.Found.Contains(caches[i].Id) && (caches[i].Position - me).Length < RareCaches.Reach + 10) { ActionShown = "OPEN THE CASE"; actionKind = 1; actionIndex = i; return; }
            for (int i = 0; i < stashes.Count && i < hoodLive.Length; i++)
            {
                if ((stashes[i].Position - me).Length < 140 && Crews.CanRaid(s, stashes[i], Session.Now)) { ActionShown = "RAID THE STASH"; actionKind = 2; actionIndex = i; return; }
                if (stashCar[i] >= 0 && stashCar[i] < City.Vehicles.Count && (City.Vehicles[stashCar[i]].State.Position - me).Length < 60
                    && !s.Raided.ContainsKey(stashes[i].Id + ".car")) { ActionShown = "SEARCH THE STASH CAR"; actionKind = 3; actionIndex = i; return; }
            }
            for (int i = 0; i < Fight.Count; i++)
            {
                ref var h = ref Fight.H[i];
                if (!h.Used || h.IsDown || h.Role != HostileRole.Contact || Fight.HostileToPlayer[h.Team] || (h.Position - me).Length > 60) continue;
                ActionShown = "TALK"; actionKind = 4; actionIndex = i; return;
            }
            RobberyAction10(false);   // Round 10: ROB someone within reach
        }

        public void DoAction()
        {
            var s = CombatSave;
            var p = Session.Progress;
            switch (actionKind)
            {
                case 0: OpenGunShop(gunShops[actionIndex].Name); break;
                case 1:
                {
                    var got = RareCaches.TryOpen(caches, s, City.Foot.Position);
                    if (got is RareCache c)
                    {
                        FillInventory();
                        City.Inventory.Equip(c.Weapon);
                        holstered = false;
                        Hud.Toast(Loc.F("RARE: {0}", Arms.Info(c.Weapon).FullName), Ui.Gold);
                        Haptics.Success();
                        Session.Save();
                    }
                    break;
                }
                case 2:
                {
                    var crew = Crews.ForHood(actionIndex);
                    var haul = Crews.Raid(p, s, stashes[actionIndex], crew, Session.Now);
                    provoked[crew.Index] = true;
                    Fight.Alarm(crew.Index, City.Foot.Position);
                    HoodAlarm.Trigger(actionIndex, City.Foot.Position);
                    FillInventory();
                    Hud.Toast(Loc.F("STASH: +{0}, {1} packages", Ui.Credits(haul.Cash), haul.Packages), Ui.Gold);
                    NeonGateway.GameCenterHooks.StashFound(haul.Cash);
                    Session.Save();
                    break;
                }
                case 3:
                {
                    var crew = Crews.ForHood(actionIndex);
                    s.Raided[stashes[actionIndex].Id + ".car"] = Session.Now;
                    int cash = 400 + (int)(Session.Now * 13) % 500;
                    p.Credits += cash;
                    s.Product += 1; s.ProductFrom = crew.Key;
                    Crews.Provoke(s, crew);
                    provoked[crew.Index] = true;
                    Fight.Alarm(crew.Index, City.Foot.Position);
                    HoodAlarm.Trigger(actionIndex, City.Foot.Position);
                    Hud.Toast(Loc.F("STASH CAR: +{0}, 1 package", Ui.Credits(cash)), Ui.Gold);
                    NeonGateway.GameCenterHooks.StashFound(cash);
                    Session.Save();
                    break;
                }
                case 4: OpenPhone(PhoneUI.App.Crews); break;
                case 90: case 91: RobberyDo10(actionKind, actionIndex); break;   // Round 10: DEMAND / ROB
            }
        }

        public void OpenGunShop(string name)
        {
            if (State != Mode.Playing) return;
            s_shopNameCache = name;
            CombatSave.Absorb(City.Inventory);
            GunShop.Open(name, () => Session.Progress, () => CombatSave, () => { Session.Save(); Pulse.SetLevel(CombatSave.HeartlineLevel); });
            Controls.SetVisible(false);
        }

        static string s_shopNameCache;

        // ------------------------------------------------------------ events from the sim and the firefight

        void CombatEvents(List<CityEvent> events)
        {
            if (Fight == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == CityEventKind.CopShot)
                {
                    var from = Units.ToWorld(e.Trace.From, 1.4f);
                    var to = Units.ToWorld(e.Trace.To, e.Trace.Hit ? 1.2f : 0.9f);
                    CombatFx.Shot(from, to, e.Trace.Hit ? 2 : 1, false, reducedMotion);
                    CombatAudio.Play(CombatAudio.Sound.Distant, Mathf.Clamp01(1.4f - (float)(e.Trace.From - City.PlayerPosition).Length / 900f));
                    if (e.Trace.Hit) { CombatHud.Hurt((float)CopRules.FootDamage); if (Aim.HapticFire) Haptics.Impact(0.4f, HapticCategory.Crashes); }
                }
                else if (e.Kind == CityEventKind.KnockedOut || e.Kind == CityEventKind.Busted)
                {
                    if (Pulse.Active) Pulse.End();
                    CancelJob();
                }
            }
        }

        void ReadFightEvents()
        {
            if (eventSeen < Fight.EventSerial - Firefight.EventCapacity) eventSeen = Fight.EventSerial - Firefight.EventCapacity;
            for (; eventSeen < Fight.EventSerial; eventSeen++)
            {
                if (!Fight.TryEvent(eventSeen, out var e)) continue;
                switch (e.Kind)
                {
                    case CombatEventKind.Shot:
                    {
                        var view = e.From >= 0 ? slotViews[e.From] : null;
                        var props = e.From >= 0 ? slotProps[e.From] : null;
                        var from = props != null && props.Shown != null ? props.Muzzle : Units.ToWorld(e.A, 1.4f);
                        CombatFx.Shot(from, Units.ToWorld(e.B, e.Hit ? 1.2f : 0.8f), e.Hit ? 2 : 1, false, reducedMotion);
                        float near = Mathf.Clamp01(1.3f - (float)(e.A - City.PlayerPosition).Length / 1000f);
                        CombatAudio.Play(near > 0.8f ? CombatAudio.For(e.Weapon, Attachment.None) : CombatAudio.Sound.Distant, 0.35f + 0.45f * near, Random.Range(0.92f, 1.05f));
                        if (view != null) view.Animator.Gun.Kick = 0.7f;
                        break;
                    }
                    case CombatEventKind.PlayerHit:
                        CombatHud.Hurt(e.Amount);
                        player.Flinch(Units.ToWorld(e.A, 1.3f), 0.6f);
                        if (!reducedMotion) Camera.Impact(0.12f);
                        if (Aim.HapticFire) Haptics.Impact(0.45f, HapticCategory.Crashes);
                        break;
                    case CombatEventKind.HostileHit:
                    {
                        var view = slotViews[e.To];
                        if (view != null && !Fight.H[e.To].IsDown) view.Flinch(Units.ToWorld(e.A, 1.3f), 0.9f);
                        break;
                    }
                    case CombatEventKind.HostileDown:
                    {
                        var view = slotViews[e.To];
                        if (view != null)
                        {
                            var dir = Units.ToWorld(e.B) - Units.ToWorld(e.A);
                            view.Knock(dir, 0.85f, true);
                        }
                        break;
                    }
                    case CombatEventKind.Spotted:
                        if (e.From >= 0 && Fight.H[e.From].Role == HostileRole.Lookout) CombatAudio.Play(CombatAudio.Sound.Click, 0.3f, 0.6f);
                        break;
                }
            }
        }

        // ------------------------------------------------------------ penalties

        /// <summary>Killed (health ran out) or busted: the money (exact rules in NeonCore.CombatOutcome), where you wake.</summary>
        int CombatPenalty(bool busted)
        {
            if (Fight == null) return Session.ChargeFee(busted ? CityEventKind.Busted : CityEventKind.KnockedOut);
            var s = CombatSave;
            s.Absorb(City.Inventory);
            var info = CombatOutcome.Apply(Session.Progress, s, busted ? OutcomeKind.Busted : OutcomeKind.Killed, City.PlayerPosition, Session.Now);
            wakePending = true;
            wakePlace = info.Place;
            HoodAlarm.Cancel();
            Fight.Clear(Firefight.PoliceTeam);
            for (int c = 0; c < provoked.Length; c++) provoked[c] = false;
            if (Pulse.Active) Pulse.End();
            CancelJob();
            if (info.ProductLost > 0) Hud.Toast(Loc.F("{0} packages lost", info.ProductLost), Ui.Danger);
            Session.Save();
            return info.Total;
        }

        bool CombatRecover()
        {
            if (Fight == null || !wakePending) return false;
            wakePending = false;
            var at = RareCaches.Walkable(City.District, wakePlace.Position + new Vec2(0, -40));
            City.Respawn(new SpawnPoint(at, -System.Math.PI / 2));
            FillInventory();
            holstered = true;
            Camera.Snap();
            Hud.Toast(Loc.F("Outside {0}", wakePlace.Name));
            return true;
        }

        // ------------------------------------------------------------ after the views: camera, people, effects, HUD

        void CombatLate(float dt, float realDt)
        {
            if (Fight == null) return;
            long a0 = MeasureCombatAlloc ? System.GC.GetAllocatedBytesForCurrentThread() : 0;
            CombatLateInner(dt, realDt);
            if (MeasureCombatAlloc) CombatAllocBytes += System.GC.GetAllocatedBytesForCurrentThread() - a0;
        }

        void CombatLateInner(float dt, float realDt)
        {
            realDt = Application.isPlaying && Time.timeScale > 0.001f ? Mathf.Min(0.1f, realDt / Time.timeScale) : realDt;
            bool playing = State == Mode.Playing;
            var s = CombatSave;
            var eq = City.Inventory.Equipped;

            // The player's weapons: in hand or holstered, a second long gun on the back.
            WeaponID? second = null;
            if (eq is WeaponID e1 && Arms.Info(e1).Slot != HolsterSlot.Back)
                foreach (var w in WeaponIDExtensions.AllCases)
                    if (City.Inventory.Owns(w) && Arms.Info(w).Slot == HolsterSlot.Back && !Arms.Info(w).IsMelee && (second == null || w.Spec().Price > second.Value.Spec().Price)) second = w;
            bool inCar = !City.IsOnFoot;
            // The player's body can be rebuilt (a new outfit or look) and take the weapon objects on its bones with it.
            if (!playerProps.Alive) playerProps = new WeaponProps(player, true);
            playerProps.Set(inCar ? null : eq, Drawn, eq is WeaponID e2 ? s.AttachmentsOf(e2) : Attachment.None, inCar ? null : second);
            var pg = player.Animator.Gun;
            pg.Weapon = playerProps.Shown != null && Drawn ? playerProps.Weapon : null;
            pg.Support = playerProps.Support;
            pg.TwoHanded = eq is WeaponID e3 && Arms.Info(e3).TwoHanded;
            pg.Melee = eq is WeaponID e4 && Arms.Info(e4).IsMelee;
            pg.Weight = Drawn ? (Aiming || sinceFire < 1.2f || pg.Melee ? 1f : 0.7f) : 0f;
            pg.Ads = AdsAmount;
            pg.Dir = (aimPoint - (player.DrawnPosition + Vector3.up * 1.45f)).normalized;
            pg.Reload = gun.IsReloading ? gun.ReloadProgress : -1f;
            pg.Swing = swingT;
            pg.Shoulder = ShoulderSide;
            if (playerAnimKick) { pg.Kick = 1f; playerAnimKick = false; }
            player.Animator.Gun = pg;

            PoseHostiles(dt);
            ArmOfficers();
            if (playing && drawnW > 0.001f && Camera != null && !Photo.IsOpen && !JobCam.Active) AimCamera(realDt);
            else CombatFx.NightFill(Vector3.zero, 0f);   // round 11: the night fill only while the weapon is out

            // Heartline look: the volume, the muffling, the rim on people in range (refreshed a few times a second).
            PulseFx.Apply(Pulse.Amount, CombatAudio.BeatEnvelope, reducedMotion);
            if (Pulse.Amount > 0.01f)
            {
                markClock -= realDt;
                if (markClock <= 0f) { markClock = 0.2f; MarkReveal(); }
            }
            else if (PulseFx.Revealed > 0) PulseFx.ClearMarks();

            CombatFx.Tick(dt, Camera.Cam);
            for (int i = 0; i < cacheViews.Length; i++)
            {
                bool show = !s.Found.Contains(caches[i].Id) && (caches[i].Position - City.PlayerPosition).Length < 900;
                if (cacheViews[i].activeSelf != show) cacheViews[i].SetActive(show);
            }

            Controls.SetArmed(Drawn && playing);   // FIRE takes PUNCH's place
            // HUD.
            bool hud = playing && !Frozen;
            CombatHud.SetVisible(hud);
            if (!hud) return;
            int reserve = eq is WeaponID e5 ? City.Inventory.AmmoFor(e5) : 0;
            CombatHud.Tick(realDt, eq != null && City.IsOnFoot, Drawn && !(eq is WeaponID e6 && Arms.Info(e6).IsMelee), eq, gun.InMag, Mathf.Max(0, reserve - gun.InMag),
                           gun.IsReloading ? gun.ReloadProgress : -1f, spreadPx, Aiming, onThreat, Aim, City.Inventory.Armor / (float)GunShopRules.ArmorFull,
                           Pulse.Meter / Pulse.Max, Pulse.Active);
            CombatHud.Sirens(HoodAlarm.Running ? HoodAlarm.Left : -1);
            CombatHud.Prompt(ActionShown);
            int tags = 0;
            for (int i = 0; i < Pulse.TagCount && tags < tagScreen.Length; i++)
                if (TargetWorld(Pulse.Tag(i), out var tp))
                {
                    var sp = Camera.Cam.WorldToScreenPoint(tp + Vector3.up * 0.6f);
                    if (sp.z > 0f) tagScreen[tags++] = new Vector2(sp.x, sp.y);
                }
            CombatHud.Tags(tagScreen, tags, Controls.Canvas.scaleFactor);
        }

        /// <summary>Over the shoulder: close behind, offset to one side (it swaps), in tight for ADS with the weapon's zoom;
        /// recoil lifts the view and settles. Blends in from the chase camera as the weapon comes out.</summary>
        void AimCamera(float realDt)
        {
            var cam = Camera.Cam;
            var info = City.Inventory.Equipped is WeaponID w ? Arms.With(w, CombatSave.AttachmentsOf(w)) : Arms.Info(WeaponID.Pistol);
            float shake = reducedMotion ? 0f : Aim.RecoilShake;
            float ads = AdsAmount * AdsAmount * (3f - 2f * AdsAmount);
            var rot = Quaternion.Euler(-(AimPitch + gun.KickPitch * shake), AimYaw + gun.KickYaw * shake, 0f);
            var pivot = player.DrawnPosition + Vector3.up * Mathf.Lerp(1.6f, 1.62f, ads);
            var right = rot * Vector3.right;
            float side = Mathf.Lerp(0.62f, 0.42f, ads) * shoulderW;
            float dist = Mathf.Lerp(2.5f, 1.25f, ads);
            // Round 11: collision with a sphere the size of the near plane's corners (a thin ray let the near plane cut
            // into walls indoors), first out to the shoulder, then back from it; when a wall pushes the camera in, it
            // rises a little and keeps more of the shoulder offset so the player doesn't fill the screen.
            const float R = 0.3f;
            var toShoulder = right * side;
            float sideLen = toShoulder.magnitude;
            if (sideLen > 0.01f && Physics.SphereCast(pivot, R * 0.8f, toShoulder / sideLen, out var hs, sideLen, ~0, QueryTriggerInteraction.Ignore))
                toShoulder *= Mathf.Clamp01((hs.distance - 0.02f) / sideLen);
            var head = pivot + toShoulder;
            var back = -(rot * Vector3.forward);
            float got = dist;
            if (Physics.SphereCast(head, R, back, out var hit, dist, ~0, QueryTriggerInteraction.Ignore)) got = Mathf.Max(0.3f, hit.distance - 0.04f);
            float pushed = 1f - Mathf.Clamp01(got / dist);
            var want = head + back * got + Vector3.up * (0.28f * pushed);
            float k = drawnW * drawnW * (3f - 2f * drawnW);
            // A soft fill over the shoulder at night so the targets ahead read (CombatFx.NightFill; off by day).
            CombatFx.NightFill(pivot + rot * new Vector3(0f, 1.6f, 4.5f), k);
            var pos = Vector3.Lerp(cam.transform.position, want, k);
            var r = Quaternion.Slerp(cam.transform.rotation, rot, k);
            cam.transform.SetPositionAndRotation(pos, r);
            float fov = 55f * Mathf.Lerp(1f, info.AdsZoom, ads) * (1f - 0.08f * Pulse.Amount);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, k);
        }

        void PoseHostiles(float dt)
        {
            var camSim = Units.ToSim(Camera.Cam.transform.position);
            double cull = 75 * Units.PointsPerMetre;
            for (int i = 0; i < Firefight.Capacity; i++)
            {
                bool used = i < Fight.Count && Fight.H[i].Used;
                var view = slotViews[i];
                if (view != null && (!used || Fight.H[i].Id != slotIds[i] || (Fight.H[i].Position - camSim).Length > cull * 1.1))
                {
                    ReleaseSlot(i);
                    view = null;
                }
                if (!used) continue;
                ref var h = ref Fight.H[i];
                double dist = (h.Position - camSim).Length;
                if (dist > cull) continue;
                if (view == null)
                {
                    if (!FrameBudget.TrySpawn(dist < cull * 0.35)) continue;
                    long built = FrameBudget.Begin();
                    view = humanPool.Get(CrewLook(h));
                    slotViews[i] = view; slotIds[i] = h.Id; slotLast[i] = h.Position;
                    if (!propsByView.TryGetValue(view, out var pr) || !pr.Alive) { pr = new WeaponProps(view, false); propsByView[view] = pr; }
                    slotProps[i] = pr;
                    view.AbsorbPushes = true;
                    view.TrustSpeed = false;
                    FrameBudget.End(built);
                }
                float speed = dt > 0f ? (float)(h.Position - slotLast[i]).Length * Units.Metre / dt : 0f;
                slotLast[i] = h.Position;
                var motion = h.IsDown ? HumanMotion.Down : speed > 2.5f ? HumanMotion.Run : speed > 0.3f ? HumanMotion.Walk : HumanMotion.Stand;
                bool armedUp = h.State == HostileState.Fight || h.State == HostileState.Alert;
                slotProps[i].Set(h.IsDown ? (WeaponID?)null : h.Weapon, armedUp, Attachment.None);
                var g = view.Animator.Gun;
                g.Weapon = armedUp && !h.IsDown ? slotProps[i].Weapon : null;
                g.Support = slotProps[i].Support;
                g.TwoHanded = Arms.Info(h.Weapon).TwoHanded;
                g.Melee = false;
                g.Weight = armedUp ? 1f : 0f;
                g.Ads = h.State == HostileState.Fight ? 0.6f : 0f;
                Vector3 target = h.Target == -1 ? player.DrawnPosition + Vector3.up * 1.2f
                               : h.Target >= 0 ? Units.ToWorld(Fight.H[h.Target].Position, 1.2f) : view.DrawnPosition + Units.Rotation(h.Heading) * Vector3.forward * 5f + Vector3.up * 1.2f;
                g.Dir = (target - (view.DrawnPosition + Vector3.up * 1.45f)).normalized;
                g.Reload = h.Reload > 0f ? 1f - Mathf.Clamp01(h.Reload / 2f) : -1f;
                g.Swing = -1f;
                view.Animator.Gun = g;
                if (RobberySlotPose11(i, view, slotProps[i], ref motion, ref target)) armedUp = true;   // Round 11 (Robbery/RobberyPolish11.cs): held up - hands up, cower, bolt
                view.SetAttention(armedUp ? target : (Vector3?)null);
                view.Pose(Units.ToWorld(h.Position, CityBuilder.Kerb * KerbAt(h.Position)), Units.Yaw(h.Heading), speed, motion, dt);
            }
        }

        void ReleaseSlot(int i)
        {
            var view = slotViews[i];
            if (view == null) return;
            slotProps[i]?.Hide();
            view.Animator.Gun = GunPose.None;
            PulseFx.Forget(view);
            humanPool.Release(view);
            slotViews[i] = null; slotProps[i] = null; slotIds[i] = 0;
        }

        static HumanLook CrewLook(in Hostile h)
        {
            if (h.IsPolice)
            {
                var o = Looks.Officer(h.Id + 7000);
                o.Jacket = true; o.JacketColour = new Color(0.06f, 0.07f, 0.1f);
                o.Hat = HatKind.Cap; o.HatColour = new Color(0.05f, 0.06f, 0.09f);
                return o;
            }
            var look = HumanLook.Random((ulong)(h.Id * 2654435761L) ^ 0xC2E0UL);
            look.Age = Mathf.Clamp(look.Age, 21f, 46f);   // everyone in the crews is an adult
            var crew = Crews.All[Mathf.Clamp(h.Team, 0, Crews.All.Length - 1)];
            var c = Ui.ToColor(crew.Colour);
            // The crew's colour as an accent: a jacket or a cap; the rest is their own clothes.
            if (h.Id % 3 != 0) { look.Jacket = true; look.JacketColour = c * 0.85f; }
            else { look.Hat = HatKind.Cap; look.HatColour = c; }
            return look;
        }

        /// <summary>Officers carry the weapon their tier issues; it comes up when they're facing the player down.</summary>
        readonly List<int> officerGone = new List<int>(16);
        readonly Dictionary<int, HumanView> officerViewOf = new Dictionary<int, HumanView>();

        void ArmOfficers()
        {
            int stars = City.Pursuit.Heat.Stars;
            // Officers gone (their pooled body goes back to the crowd): weapons off, arms back to normal.
            officerGone.Clear();
            foreach (var kv in officerProps)
                if (!officerViews.TryGetValue(kv.Key, out var still) || !ReferenceEquals(still, officerViewOf[kv.Key])) officerGone.Add(kv.Key);
            for (int i = 0; i < officerGone.Count; i++)
            {
                int id = officerGone[i];
                officerProps[id].Hide();
                var old = officerViewOf[id];
                if (old != null) { old.Animator.Gun = GunPose.None; PulseFx.Forget(old); }
                officerProps.Remove(id);
                officerViewOf.Remove(id);
            }
            foreach (var kv in officerViews)
            {
                var view = kv.Value;
                if (!officerProps.TryGetValue(kv.Key, out var pr))
                {
                    if (!propsByView.TryGetValue(view, out pr) || !pr.Alive) { pr = new WeaponProps(view, false); propsByView[view] = pr; }
                    officerProps[kv.Key] = pr;
                    officerViewOf[kv.Key] = view;
                }
                Officer o = default;
                bool found = false;
                for (int i = 0; i < City.Officers.Count; i++) if (City.Officers[i].Id == kv.Key) { o = City.Officers[i]; found = true; break; }
                if (!found || o.IsDown) { pr.Hide(); view.Animator.Gun = GunPose.None; continue; }
                var w = PoliceResponse.OfficerWeapon(stars, o.Id);
                bool up = City.Standoff.Kind != StandoffKind.None && !o.Returning;
                pr.Set(w, up, Attachment.None);
                var g = view.Animator.Gun;
                g.Weapon = up ? pr.Weapon : null;
                g.Support = pr.Support;
                g.TwoHanded = Arms.Info(w).TwoHanded;
                g.Melee = false;
                g.Weight = up ? 1f : 0f;
                g.Ads = City.Standoff.IsFiring ? 0.7f : 0.2f;
                g.Dir = (player.DrawnPosition + Vector3.up * 1.2f - (view.DrawnPosition + Vector3.up * 1.45f)).normalized;
                g.Reload = -1f; g.Swing = -1f;
                view.Animator.Gun = g;
            }
        }

        void MarkReveal()
        {
            var me = City.Foot.Position;
            double range = HeartlineRules.RevealRange * Units.PointsPerMetre;
            for (int i = 0; i < Firefight.Capacity; i++)
            {
                var v = slotViews[i];
                if (v == null) continue;
                ref var h = ref Fight.H[i];
                bool inRange = h.Used && !h.IsDown && (h.Position - me).Length < range;
                PulseFx.Mark(v, !inRange ? 0 : h.IsPolice ? 3 : Fight.HostileToPlayer[h.Team] ? 1 : 2);
            }
            foreach (var kv in officerViews)
            {
                bool inRange = (Units.ToSim(kv.Value.DrawnPosition) - me).Length < range && kv.Value.Root.activeSelf;
                PulseFx.Mark(kv.Value, inRange ? 3 : 0);
            }
            foreach (var kv in people)
            {
                bool inRange = kv.Value.Root.activeSelf && (Units.ToSim(kv.Value.DrawnPosition) - me).Length < range * 0.6;
                PulseFx.Mark(kv.Value, inRange ? 2 : 0);
            }
        }

        // ------------------------------------------------------------ for the smoke test

        public void ScriptHolster(bool on) => holstered = on;
        public void ScriptAim(float yaw, float pitch) { AimYaw = yaw; AimPitch = pitch; haveAim = true; }
        public int ScriptTargetCount => targetCount;
        public float ScriptSpreadPx => spreadPx;
        public GunHandling ScriptGun => gun;
        public bool ScriptOnThreat => onThreat;
        public int HoodSpawned(int hood) => hood >= 0 && hood < hoodLive.Length && hoodLive[hood] ? 1 : 0;
        public int StashCarIndex(int hood) => hood >= 0 && hood < stashCar.Length ? stashCar[hood] : -1;
        public HumanView SlotView(int slot) => slot >= 0 && slot < slotViews.Length ? slotViews[slot] : null;
        public WeaponProps PlayerWeapon => playerProps;
        public List<RareCache> RareCachesHere => caches;
        public StateAnchor StashFor(int hood) => stashes[hood];
        public void ScriptAction(int kind, int index) { actionKind = kind; actionIndex = index; DoAction(); }
        public void ScriptProvoke(int crew, bool on) => provoked[crew] = on;
        public Vec2 CombatJobTarget => jobTarget;
        /// <summary>The same path as a bust from the street (Step): the penalty, then the pause before waking.</summary>
        public int ScriptBusted()
        {
            Missions.End(MissionOutcome.Busted);
            int fee = CombatPenalty(true);
            Recovering = 2.5f;
            return fee;
        }
    }
}
