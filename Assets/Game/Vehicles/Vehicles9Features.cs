using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 vehicles, wired into the street loop (GameFeatures.cs calls the *Vehicles9 hooks; Bootstrap.Step reads
    /// <see cref="NitroHeld"/>):
    /// * arcade handling for the player's car (NeonCore.ArcadeDrive via VehicleDynamics.Arcade): drift from the DRIFT
    ///   button or a steering flick, angle hold and counter-steer assist (the assist level is saved), a NITRO meter that
    ///   fills from drifts, near misses, air and slipstreams; the NITRO button (N on a keyboard, the pad's remappable
    ///   "Nitro") spends it;
    /// * the camera: a field-of-view kick on boost and at speed, a slight roll into fast corners, speed lines at the
    ///   screen edges, a bigger shake on hard hits (all off with reduced motion);
    /// * bikes: wheelies (hard launches, or DRIFT held on a bike), stoppies under hard braking, the rider tucks at
    ///   speed and leans; a hard crash throws the rider off (a short tumble) and the bike is wrecked;
    /// * towing (NeonCore.TowHitch): HOOK / DROP on a tow truck or pickup, the flatbed's deck tilts, the towed car
    ///   rides the deck or trails on the lift; <see cref="Tow"/> is public for the loot agent's junkyard runs;
    /// * exotics: factory paints, the loot agent's <see cref="ExoticSpawner"/>, rare exotics in rich-area traffic.
    /// Aircraft live in Aircraft/FlightFeatures.cs (same partial class).
    /// </summary>
    public sealed partial class Bootstrap
    {
        /// <summary>The player's arcade handling (also VehicleDynamics.Arcade while the game runs).</summary>
        public ArcadeDrive Arcade { get; private set; }
        /// <summary>Round 9 towing: hook, carry, unhook; events for the junkyard runs.</summary>
        public TowHitch Tow { get; private set; }
        public VehiclesBlock9 Vehicles9 => VehiclesBlock9.Of(Session.Progress);

        Vehicles9Ui v9ui;
        bool scriptNitro;
        float speedLine, camRoll, wheelie, wheelieTimer, bailTimer, bikeTuck, nearMissFlash;
        Vector3 bailFrom, bailVel;
        bool bailing, wantHook, wasBoosting;
        int lastTowed = -1;
        double driftBest;

        /// <summary>NITRO held this step (touch button, keyboard N, the pad, or the smoke test).</summary>
        public bool NitroHeld => scriptNitro || (v9ui != null && v9ui.NitroHeld) || KeyNitro || PadHeld(PadAction.DriveNitro);
        /// <summary>The smoke test holds DRIFT (the touch button can't be pressed from a script).</summary>
        public bool ScriptDrift9;
        NitroFx nitroFx;
        float nitroShown;
        /// <summary>The smoke test holds NITRO.</summary>
        public void ScriptNitro(bool on) => scriptNitro = on;
        /// <summary>The smoke test (and the HOOK button) asks to hook / drop.</summary>
        public void ScriptHook() => wantHook = true;
        public float BikeWheelie => wheelie;
        public bool RiderBailing => bailing;
        public int Vehicles9Wheelies { get; private set; }

        static bool KeyNitro
        {
            get { var kb = UnityEngine.InputSystem.Keyboard.current; return kb != null && kb.nKey.isPressed; }
        }

        bool PadHeld(PadAction a)
        {
            var pad = UnityEngine.InputSystem.Gamepad.current;
            if (pad == null || Pad == null || Pad.Listening) return false;
            return Pad9.Held(pad, PadMapRules.Get(Pad.Map, a));
        }

        static Color Vehicles9Paint(VehicleID id)
        {
            var p = Round9Fleet.Paint(id);
            return new Color(((p.hex >> 16) & 0xFF) / 255f, ((p.hex >> 8) & 0xFF) / 255f, (p.hex & 0xFF) / 255f);
        }

        void InitVehicles9()
        {
            Arcade = new ArcadeDrive();
            VehicleDynamics.Arcade = Arcade;
            Round9Fleet.RichTraffic = true;
            var b = Vehicles9;
            Arcade.Assist = b.Assist;
            Arcade.Nitro = b.Nitro;
            Tow = new TowHitch();
            Tow.HookedCar += (t, c) => { Hud.Toast(Loc.T("Hooked: ") + City.Vehicles[c].Spec.DisplayName, Ui.Gold); Haptics.Success(); Vehicles9.Tows++; };
            Tow.Unhooked += (c, at) => Hud.Toast(Loc.T("Dropped it off"), Ui.Cream);
            v9ui = new Vehicles9Ui(Controls.SafeRoot ?? Controls.Root);   // round 10: inside the safe area; Driving/DriveLayout10 places it
            v9ui.HookTapped += () => wantHook = true;
            v9ui.AssistTapped += CycleAssist;
            ExoticSpawner.Game = this;
            nitroFx = new NitroFx(world);
            InitFlight();
        }

        /// <summary>Off → Light → Full (saved).</summary>
        public void CycleAssist()
        {
            var a = Arcade.Assist == DriveAssist.Off ? DriveAssist.Light : Arcade.Assist == DriveAssist.Light ? DriveAssist.Full : DriveAssist.Off;
            SetAssist(a);
            Hud.Toast(Loc.T("Driving assist: ") + Loc.T(a.ToString()), Ui.Teal);
        }

        public void SetAssist(DriveAssist a)
        {
            Arcade.Assist = a;
            Vehicles9.Assist = a;
        }

        void CloseVehicles9()
        {
            if (Tow.Hooked) Tow.Reset(City);
            CloseFlight();
            v9ui?.SetVisible(false, false, false, null);
        }

        void ResetVehicles9()
        {
            Tow.Reset(City);
            Arcade.Reset();
            bailing = false;
            wheelie = 0f;
            ResetFlight();
        }

        void StreetTickVehicles9(float dt)
        {
            // Saved a little at a time (the autosave writes it).
            var b = Vehicles9;
            b.Nitro = Arcade.Nitro;
        }

        void TickVehicles9(float dt)
        {
            TickFlightUi(dt);
        }

        /// <summary>After each street step: slipstream and near misses, the tow, the bike, records.</summary>
        void StepVehicles9(int carIndex, List<CityEvent> events)
        {
            const double dt = VehicleDynamics.FixedStep;
            var car = City.CurrentVehicle;
            if (car != null && !Flying)
            {
                int mine = City.CurrentVehicleIndex.Value;
                Arcade.Sense(car.State, car.Spec, City.Vehicles, mine, dt);
                if (Arcade.NearMissesNow > 0)
                {
                    Vehicles9.NearMisses += Arcade.NearMissesNow;
                    nearMissFlash = 1f;
                    Hud.Toast(Loc.T("NEAR MISS  +NITRO"), Ui.Teal);
                    Haptics.Impact(0.15f, HapticCategory.Events);
                }
                if (Arcade.Drifting) driftBest = Math.Max(driftBest, Arcade.DriftTime);
                else if (driftBest > 0) { Vehicles9.LongestDrift = Math.Max(Vehicles9.LongestDrift, driftBest); driftBest = 0; }
                StepBike(car, mine, events);
            }
            else Arcade.Reset();
            // The tow: hook / drop on request, then the towed car follows.
            if (wantHook)
            {
                wantHook = false;
                if (Tow.Hooked) { lastTowed = Tow.Unhook(City); }
                else if (City.CurrentVehicleIndex is int t)
                {
                    var why = Tow.CanHook(City, t);
                    if (why == TowRefusal.None) Tow.Hook(City, t);
                    else Hud.Toast(Loc.T(TowWhy(why)), Ui.Sunset);
                }
            }
            if (Tow.Hooked && (City.CurrentVehicleIndex != Tow.Tower)) { }   // the truck parked: the car stays on it
            Tow.Step(City, dt);
        }

        static string TowWhy(TowRefusal r)
        {
            switch (r)
            {
                case TowRefusal.TooFast: return "Stop to hook a car";
                case TowRefusal.NothingBehind: return "Back up to a car to hook it";
                case TowRefusal.CantTowThat: return "Can't tow that on a hitch";
                case TowRefusal.AlreadyHooked: return "Already towing";
                default: return "This vehicle can't tow";
            }
        }

        /// <summary>Wheelies, stoppies and the bail-off.</summary>
        void StepBike(CityVehicle car, int mine, List<CityEvent> events)
        {
            if (!car.Model.IsMotorcycle()) { wheelie = 0f; return; }
            const float dt = (float)VehicleDynamics.FixedStep;
            float frac = (float)(car.State.ForwardSpeed / Math.Max(1, car.Spec.MaxSpeed));
            bool launch = inputSteerThrottle > 0.9f && frac > 0.05f && frac < 0.45f;
            bool pop = (Controls.Drift || keyShift || Pad.Drift || ScriptDrift9) && inputSteerThrottle > 0.5f && frac > 0.08f && frac < 0.8f;
            bool stoppie = Braking && frac > 0.35f;
            float want = pop ? 34f : launch ? 14f + 10f * Mathf.Clamp01((0.45f - frac) / 0.4f) : stoppie ? -14f : 0f;
            if (car.Model == VehicleID.Scooter || car.Model == VehicleID.Drifter) want = Mathf.Min(want, 6f);
            wheelie = Mathf.MoveTowards(wheelie, want, dt * (want > wheelie ? 60f : 90f));
            if (wheelie > 20f) { wheelieTimer += dt; if (wheelieTimer > 0.1f && wheelieTimer - dt <= 0.1f) { Vehicles9Wheelies++; Vehicles9.Wheelies++; } Arcade.AddAir(dt * 0.4); }
            else wheelieTimer = 0f;
            bikeTuck = Mathf.MoveTowards(bikeTuck, frac > 0.55f && !Braking ? 1f : 0f, dt * 2f);
            // A hard hit throws the rider: the bike is done.
            for (int i = 0; i < events.Count; i++)
                if (events[i].Kind == CityEventKind.Impact && events[i].Amount > 0.55 && frac > 0.3f && !bailing)
                {
                    car.Damage = car.Spec.MaxIntegrity;   // the street bails the rider next step
                    StartBail(car);
                    break;
                }
        }

        void StartBail(CityVehicle car)
        {
            bailing = true;
            bailTimer = 0f;
            bailFrom = Units.ToWorld(car.State.Position);
            bailVel = Units.Rotation(car.State.Heading) * Vector3.forward * Mathf.Min(Units.Speed(car.State.Speed) * 0.45f, 9f) + Vector3.up * 4.5f;
            Hud.Toast(Loc.T("THROWN OFF"), Ui.Danger);
            Haptics.Impact(1f);
            Camera.Impact(0.9f);
        }

        /// <summary>After the street is drawn: camera kick, speed lines, the rider's tumble, the bike pose, the deck, the UI.</summary>
        void LateVehicles9(float dt, float realDt)
        {
            LateFlight(dt, realDt);
            bool playing = State == Mode.Playing && !Frozen;
            var car = City.CurrentVehicle;
            VehicleView view = car != null && City.CurrentVehicleIndex is int ci && ci < carViews.Count ? carViews[ci] : null;
            float frac = car != null ? (float)(car.State.Speed / Math.Max(1, car.Spec.MaxSpeed)) : 0f;
            bool reduced = reducedMotion || Fader.ReducedMotion;

            // Bikes: wheelie and tuck on the view; lean is the view's own.
            if (view != null && view.IsBike) { view.Wheelie = wheelie; view.Tuck = bikeTuck; }
            // The flatbed's deck tilts while hooking / dropping (stopped), level when towing.
            if (view != null && view.Exotic != null && view.Exotic.Deck != null)
                view.Exotic.DeckTilt = car.Model == VehicleID.FlatbedTow && Tow.Hooked == false && car.State.Speed < 10 && TowHitch.Candidate(City, City.CurrentVehicleIndex.Value) >= 0 ? 1f : 0f;
            // The towed car up on the deck / on the lift.
            if (Tow.Hooked && Tow.Towed < carViews.Count && carViews[Tow.Towed] != null)
            {
                var tv = carViews[Tow.Towed].Root.transform;
                if (Tow.Kind == TowKind.Flatbed) tv.position += Vector3.up * 1.05f;
                else tv.rotation = tv.rotation * Quaternion.Euler(-6f, 0f, 0f);
                tv.position += Vector3.up * (Tow.Kind == TowKind.Flatbed ? 0f : 0.25f);
            }

            // The rider thrown off a bike: a short ballistic tumble from where it happened, then lying still.
            if (bailing)
            {
                bailTimer += dt;
                float t = Mathf.Min(bailTimer, 0.9f);
                var at = bailFrom + bailVel * t + Vector3.down * (4.9f * t * t);
                at.y = Mathf.Max(at.y, 0.1f);
                if (player != null && City.IsOnFoot)
                {
                    player.Root.transform.position = at;
                    player.Root.transform.rotation = Quaternion.LookRotation(new Vector3(bailVel.x, 0f, bailVel.z).normalized + Vector3.up * 0.001f) * Quaternion.Euler(Mathf.Min(bailTimer, 0.9f) * 400f, 0f, 0f);
                }
                if (bailTimer > 1.6f) bailing = false;
            }

            // Camera: FOV kick on boost and at speed, roll into fast corners, speed lines.
            if (playing && car != null && !Flying && !Camera.InFirstPerson && view != null)
            {
                if (Arcade.Boosting && !wasBoosting && !reduced) Camera.Impact(0.12f);
                wasBoosting = Arcade.Boosting;
                float kick = reduced ? 0f : (Arcade.Boosting ? 9f : 0f) + 4f * Mathf.Clamp01((frac - 0.6f) / 0.4f);
                Camera.Cam.fieldOfView = Mathf.Clamp(Camera.Cam.fieldOfView + kick * 0.6f, 30f, 95f);
                float rollWant = reduced ? 0f : Mathf.Clamp(-view.YawRate * 0.012f * frac, -3.5f, 3.5f) + (float)(Arcade.Drifting ? -Math.Sign(Arcade.SlipAngle) * 1.5 : 0);
                camRoll = Mathf.Lerp(camRoll, rollWant, 1f - Mathf.Exp(-realDt * 4f));
                if (Mathf.Abs(camRoll) > 0.01f) Camera.Cam.transform.rotation *= Quaternion.Euler(0f, 0f, camRoll);
                float lines = reduced ? 0f : Mathf.Clamp01((frac - 0.55f) / 0.4f) * 0.6f + (Arcade.Boosting ? 0.5f : 0f) + (Arcade.Slipstream > 0.5 ? 0.2f : 0f);
                speedLine = Mathf.MoveTowards(speedLine, Mathf.Clamp01(lines), realDt * 2.5f);
            }
            else { speedLine = Mathf.MoveTowards(speedLine, 0f, realDt * 3f); camRoll = 0f; wasBoosting = false; }
            nearMissFlash = Mathf.MoveTowards(nearMissFlash, 0f, realDt * 1.5f);
            nitroShown = Mathf.MoveTowards(nitroShown, playing && Arcade.Boosting && view != null ? 1f : 0f, realDt * 6f);
            nitroFx.Tick(Camera.Cam, view, nitroShown, realDt);

            // The HUD bits.
            bool driving = playing && car != null && !Flying;
            string hook = null;
            if (driving && TowHitch.KindOf(car.Model) != TowKind.None)
                hook = Tow.Hooked ? "DROP" : car.State.Speed < TowHitch.HookMaxSpeed && TowHitch.Candidate(City, City.CurrentVehicleIndex.Value) >= 0 ? "HOOK" : null;
            v9ui.SetVisible(playing, driving, driving, hook);
            v9ui.Tick(realDt, (float)Arcade.Nitro, Arcade.Boosting, Arcade.Drifting, (float)Arcade.Slipstream, nearMissFlash, speedLine, Arcade.Assist, Controls.LeftHanded);
        }
    }

    /// <summary>Reads a pad button the way GamepadInput does (round 9's extra actions).</summary>
    public static class Pad9
    {
        public static bool Held(UnityEngine.InputSystem.Gamepad pad, PadButton b)
        {
            switch (b)
            {
                case PadButton.South: return pad.buttonSouth.isPressed;
                case PadButton.East: return pad.buttonEast.isPressed;
                case PadButton.West: return pad.buttonWest.isPressed;
                case PadButton.North: return pad.buttonNorth.isPressed;
                case PadButton.LeftShoulder: return pad.leftShoulder.isPressed;
                case PadButton.RightShoulder: return pad.rightShoulder.isPressed;
                case PadButton.LeftTrigger: return pad.leftTrigger.ReadValue() > 0.3f;
                case PadButton.RightTrigger: return pad.rightTrigger.ReadValue() > 0.3f;
                case PadButton.Start: return pad.startButton.isPressed;
                case PadButton.Select: return pad.selectButton.isPressed;
                case PadButton.LeftStick: return pad.leftStickButton.isPressed;
                case PadButton.RightStick: return pad.rightStickButton.isPressed;
                case PadButton.DpadUp: return pad.dpad.up.isPressed;
                case PadButton.DpadDown: return pad.dpad.down.isPressed;
                case PadButton.DpadLeft: return pad.dpad.left.isPressed;
                default: return pad.dpad.right.isPressed;
            }
        }

        static readonly bool[] was = new bool[32];

        /// <summary>Pressed this frame (edge), tracked per action slot.</summary>
        public static bool Down(UnityEngine.InputSystem.Gamepad pad, PadButton b, int slot)
        {
            bool now = pad != null && Held(pad, b);
            bool down = now && !was[slot];
            was[slot] = now;
            return down;
        }
    }

    /// <summary>
    /// Round 9 public API for other systems: put an exotic somewhere on the street (mansion driveways - the loot agent -
    /// and dealer showrooms). The car is parked, not owned: taking it is theft.
    /// </summary>
    public static class ExoticSpawner
    {
        internal static Bootstrap Game;

        /// <summary>Parks `model` at the anchor (its position and heading). Returns the street vehicle index, or -1 when
        /// the street isn't running.</summary>
        public static int Spawn(VehicleID model, StateAnchor anchor) => Spawn(model, anchor.Position, anchor.Heading);

        public static int Spawn(VehicleID model, Vec2 position, double heading)
        {
            var g = Game ?? Bootstrap.Instance;
            if (g == null || g.City == null || model.IsAircraft()) return -1;
            int i = g.City.ParkVehicle(model, position, heading);
            g.City.Vehicles[i].Owned = false;
            return i;
        }

        /// <summary>A mansion's exotic for this anchor (stable: the same house always has the same car).</summary>
        public static int SpawnAtMansion(StateAnchor anchor) =>
            Spawn(Round9Fleet.Pick(ExoticPlace.Mansion, (uint)(anchor.Index * 977 + anchor.Id.Length)), anchor);
    }

    /// <summary>The round-9 driving HUD: the NITRO button and meter, a HOOK / DROP button, the assist chip, speed lines.</summary>
    public sealed class Vehicles9Ui
    {
        readonly RectTransform root, meter, lines;
        readonly Image fill, glow, flash;
        readonly Text label, assist;
        readonly HoldButton nitro;
        readonly RectTransform nitroRt, hookRt;
        readonly Text hookLabel;
        readonly Image[] streaks = new Image[14];
        readonly float[] streakPhase = new float[14];
        public event Action HookTapped, AssistTapped;
        public bool NitroHeld => nitro != null && nitro.isActiveAndEnabled && nitro.Held;
        // Round 10: the driving layout (Driving/DriveLayout10.cs) places these.
        public RectTransform NitroRt => nitroRt;
        public RectTransform HookRt => hookRt;
        public RectTransform MeterRt => meter;
        public RectTransform ChipRt => (RectTransform)assist.transform.parent;
        public Text ChipText => assist;
        public void ScriptHook() => HookTapped?.Invoke();

        public Vehicles9Ui(RectTransform controlsRoot)
        {
            root = Ui.Rect("Vehicles9", controlsRoot);
            Ui.Stretch(root);
            // Speed lines: thin streaks at the screen edges (behind everything).
            lines = Ui.Rect("SpeedLines", root);
            Ui.Stretch(lines);
            for (int i = 0; i < streaks.Length; i++)
            {
                var s = Ui.Panel(lines, "Streak", new Color(1f, 1f, 1f, 0f), null, false);
                var rt = (RectTransform)s.transform;
                bool left = i % 2 == 0;
                rt.anchorMin = rt.anchorMax = new Vector2(left ? 0.04f : 0.96f, 0.15f + 0.7f * ((i * 0.37f) % 1f));
                rt.sizeDelta = new Vector2(260f, 3f);
                rt.localRotation = Quaternion.Euler(0f, 0f, left ? -8f + i : 8f - i);
                streaks[i] = s;
                streakPhase[i] = (i * 0.61f) % 1f;
            }
            // The meter: a rounded bar above the right-hand buttons.
            meter = Ui.Rect("NitroMeter", root);
            Ui.Place(meter, new Vector2(1f, 0f), new Vector2(-300f, 345f), new Vector2(240f, 22f));
            Ui.Stretch(Ui.Panel(meter, "Back", new Color(0.05f, 0.04f, 0.1f, 0.7f), Ui.Teal, false).rectTransform);   // round 10: stretched (it drew as a box)
            fill = Ui.Panel(meter, "Fill", Ui.Teal, null, false);
            var frt = (RectTransform)fill.transform;
            frt.anchorMin = new Vector2(0f, 0f); frt.anchorMax = new Vector2(0f, 1f); frt.pivot = new Vector2(0f, 0.5f);
            frt.offsetMin = new Vector2(3f, 3f); frt.offsetMax = new Vector2(3f, -3f);
            glow = Ui.Panel(meter, "Glow", new Color(0.25f, 0.96f, 0.93f, 0f), null, false);
            Ui.Stretch(glow.rectTransform);
            label = Ui.Label(meter, Loc.T("NITRO"), 14, Ui.Cream, TextAnchor.MiddleCenter);
            Ui.Stretch((RectTransform)label.transform);
            flash = Ui.Panel(meter, "NearMiss", new Color(1f, 1f, 1f, 0f), null, false);
            Ui.Stretch(flash.rectTransform);
            // NITRO (hold) beside DRIFT; HOOK / DROP above BRAKE.
            nitroRt = Round(root, "NITRO", new Vector2(-420f, 70f), 92f, Ui.Teal, out _);
            nitro = nitroRt.gameObject.AddComponent<HoldButton>();
            hookRt = Round(root, "HOOK", new Vector2(-290f, 200f), 96f, Ui.Gold, out hookLabel);
            hookRt.gameObject.AddComponent<Button>().onClick.AddListener(() => HookTapped?.Invoke());
            // The assist chip, under the meter.
            var chip = Ui.Rect("Assist", root);
            Ui.Place(chip, new Vector2(1f, 0f), new Vector2(-300f, 318f), new Vector2(240f, 24f));
            assist = Ui.Label(chip, "", 15, Ui.Dim, TextAnchor.MiddleCenter);
            Ui.Stretch((RectTransform)assist.transform);
            assist.raycastTarget = true;
            chip.gameObject.AddComponent<Button>().onClick.AddListener(() => AssistTapped?.Invoke());
            root.gameObject.SetActive(false);
        }

        static RectTransform Round(Transform parent, string label, Vector2 pos, float size, Color c, out Text text)
        {
            var go = new GameObject(label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1, 0);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(size, size);
            var img = go.AddComponent<Image>();
            img.sprite = TouchControls.Circle;
            img.color = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 0.55f);
            var o = go.AddComponent<Outline>();
            o.effectColor = c; o.effectDistance = new Vector2(2, 2);
            text = Ui.Label(rt, Loc.T(label), 22, c, TextAnchor.MiddleCenter);
            Ui.Stretch((RectTransform)text.transform);
            text.raycastTarget = false;
            text.resizeTextForBestFit = true; text.resizeTextMaxSize = 22; text.resizeTextMinSize = 12;
            return rt;
        }

        public void SetVisible(bool playing, bool meterOn, bool nitroOn, string hook)
        {
            if (root.gameObject.activeSelf != playing) root.gameObject.SetActive(playing);
            if (!playing) return;
            if (meter.gameObject.activeSelf != meterOn) meter.gameObject.SetActive(meterOn);
            if (nitroRt.gameObject.activeSelf != nitroOn) nitroRt.gameObject.SetActive(nitroOn);
            bool h = hook != null;
            if (hookRt.gameObject.activeSelf != h) hookRt.gameObject.SetActive(h);
            if (h && hookLabel.text != hook) hookLabel.text = Loc.T(hook);
        }

        DriveAssist shownAssist = (DriveAssist)(-1);
        float pulse;

        public void Tick(float dt, float nitroLevel, bool boosting, bool drifting, float slip, float nearMiss, float speedLines, DriveAssist a, bool leftHanded)
        {
            if (!root.gameObject.activeSelf) return;
            // Round 10: left-handed mirroring is the driving layout's job now (Driving/DriveLayout10.cs).
            var frt = (RectTransform)fill.transform;
            frt.sizeDelta = new Vector2((meter.sizeDelta.x - 6f) * Mathf.Clamp01(nitroLevel), frt.sizeDelta.y);
            pulse += dt * (boosting ? 14f : drifting ? 6f : 2f);
            fill.color = boosting ? Color.Lerp(Ui.Teal, Color.white, 0.5f + 0.5f * Mathf.Sin(pulse)) : nitroLevel >= 0.999f ? Color.Lerp(Ui.Teal, Ui.Gold, 0.5f + 0.5f * Mathf.Sin(pulse)) : Ui.Teal;
            glow.color = new Color(0.25f, 0.96f, 0.93f, drifting ? 0.18f + 0.12f * Mathf.Sin(pulse) : slip > 0.5f ? 0.12f : 0f);
            flash.color = new Color(1f, 1f, 1f, nearMiss * 0.5f);
            if (a != shownAssist) { shownAssist = a; assist.text = Loc.T("ASSIST: ") + Loc.T(a == DriveAssist.Off ? "OFF" : a == DriveAssist.Light ? "LIGHT" : "FULL"); }
            for (int i = 0; i < streaks.Length; i++)
            {
                streakPhase[i] = (streakPhase[i] + dt * (1.2f + 2.5f * speedLines)) % 1f;
                float alpha = speedLines * 0.35f * Mathf.Sin(streakPhase[i] * Mathf.PI);
                streaks[i].color = new Color(1f, 1f, 1f, alpha);
                var rt = (RectTransform)streaks[i].transform;
                bool left = i % 2 == 0;
                rt.anchoredPosition = new Vector2((left ? 1f : -1f) * streakPhase[i] * 90f, 0f);
            }
        }
    }
}
