using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 driving, wired into the street loop (GameFeatures.cs calls InitDriving10 / StepDriving10 /
    /// LateDriving10; Bootstrap.Step passes the car's input through <see cref="DriveInput10"/>):
    /// * the real-feeling model (NeonCore.ArcadeDrive on DriveCore) with the player's Settings › Driving applied:
    ///   manual gearbox (paddles), steering sensitivity, tilt steering, the touch throttle feather aid, controller
    ///   "Racing" pedals (RT / LT analog, left stick steers, B / Circle handbrake);
    /// * the cluster layout (<see cref="DriveLayout10"/>), the dash (gear, speed, nitro, assist), drift / clean-exit
    ///   pop-ups (<see cref="DriveHud10"/>);
    /// * feel: camera lean / lag / shift kick (scaled by the camera-shake setting, off with reduced motion), the
    ///   gearbox's revs and the tyres' slip to the engine and squeal, turbo whistle / blow-off / shift clunk / scrub
    ///   (NeonCore.DriveSynth), wind with speed, brake glow at night (<see cref="BrakeGlow10"/>), haptics when the rear
    ///   lets go, on shifts and on a clean exit.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public DrivingBlock10 Driving10 => DrivingBlock10.Of(Session.Progress);
        public DriveHud10 DriveHud { get; private set; }
        public DriveLayout10 DriveLayout { get; private set; }
        /// <summary>The smoke test drives with these exact inputs when set (the touch buttons can't be pressed from a script).</summary>
        public VehicleInput? ScriptDrive10;
        /// <summary>The round-9 driving HUD (NITRO, HOOK, meter, assist label) the layout places.</summary>
        public Vehicles9Ui V9Ui => v9ui;

        ThrottleFeather feather10;
        // Round 11: the touch stick's shaping for the round 10 chassis, and tilt steering in screen axes (NeonCore/Driving).
        readonly TouchSteer touchSteer11 = new TouchSteer();
        readonly TiltSteer tilt11 = new TiltSteer();
        bool wasDriving11;
        /// <summary>Tilt: the current hold becomes straight ahead (the RECENTRE button, Settings › Driving).</summary>
        public void RecentreTilt() { tilt11.RequestRecentre(); Haptics.Selection(); }
        public TiltSteer Tilt11 => tilt11;
        public TouchSteer TouchSteer11 => touchSteer11;
        /// <summary>The view of the car the player is driving (null on foot).</summary>
        public VehicleView CurrentCarView => City != null && City.CurrentVehicleIndex is int ci && ci >= 0 && ci < carViews.Count ? carViews[ci] : null;
        DriveSynth driveSynth10;
        BrakeGlow10 brakeGlow10;
        DriveFx11 driveFx11;
        public DriveFx11 DriveFx => driveFx11;
        public BrakeGlow10 BrakeGlow => brakeGlow10;
        /// <summary>Smoke / renders: the brake heat (0..1) the glow shows.</summary>
        public float BrakeHeat10 { get => brakeHeat10; set => brakeHeat10 = Mathf.Clamp01(value); }
        float camLean10, camKick10, camPitch10, brakeHeat10;
        double drift10Best;
        bool accelOn10;
        public int CleanExitsShown10 { get; private set; }

        void InitDriving10()
        {
            ApplyDrivingPrefs10();
            DriveHud = new DriveHud10(Controls.SafeRoot ?? Controls.Root);
            DriveHud.ShiftUp += () => { Arcade.ShiftUp(); Haptics.Impact(0.1f, HapticCategory.Ui); };
            DriveHud.ShiftDown += () => { Arcade.ShiftDown(); Haptics.Impact(0.1f, HapticCategory.Ui); };
            DriveHud.Recentre += RecentreTilt;
            DriveLayout = new DriveLayout10();
            driveSynth10 = new DriveSynth(Mathf.Max(8000, AudioSettings.outputSampleRate));
            var go = new GameObject("DriveSynth10");
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            int rate = Mathf.Max(8000, AudioSettings.outputSampleRate);
            src.clip = AudioClip.Create("drive10.silence", rate, 1, rate, false);
            src.loop = true; src.spatialBlend = 0; src.playOnAwake = false;
            var synth = driveSynth10;
            go.AddComponent<SynthSource>().Render = (d, c) => { Array.Clear(d, 0, d.Length); synth.Render(d, c, driveGain10); };
            if (Application.isPlaying) src.Play();
            brakeGlow10 = new BrakeGlow10(world);
            driveFx11 = new DriveFx11(world);
        }

        volatile float driveGain10 = 0.6f;

        /// <summary>Settings › Driving onto the model (called at start and on every change).</summary>
        public void ApplyDrivingPrefs10()
        {
            var b = Driving10;
            Arcade.ManualGearbox = b.ManualGearbox;
            Arcade.SteerSensitivity = b.SteerSensitivity;
            bool tilt = b.Steering == SteerMode.Tilt;
            if (tilt != accelOn10)
            {
                accelOn10 = tilt;
                if (tilt) tilt11.RequestRecentre();   // round 11: calibrate on switching tilt on
                var acc = Accelerometer.current;
                if (acc != null) { if (tilt) InputSystem.EnableDevice(acc); else InputSystem.DisableDevice(acc); }
            }
        }

        /// <summary>The car's controls this step, after the round-10 options: analog pad pedals, tilt, the feather aid.</summary>
        VehicleInput DriveInput10(VehicleInput vin, CityVehicle car)
        {
            if (ScriptDrive10 is VehicleInput scripted) { scripted.Boost = vin.Boost; return scripted; }
            var b = Driving10;
            bool analog = false;
            var pad = Gamepad.current;
            if (pad != null && Pad != null && Pad.Active && !Pad.Listening)
            {
                float lt = pad.leftTrigger.ReadValue(), rt = pad.rightTrigger.ReadValue();
                if (b.Pedals == PadPedals.Racing)
                {
                    var stick = pad.leftStick.ReadValue();
                    float sx = Mathf.Abs(stick.x) < 0.08f ? 0f : stick.x;
                    vin.Steer = Mathf.Clamp(Mathf.Sign(sx) * Mathf.Pow(Mathf.Abs(sx), 1.4f), -1f, 1f);
                    vin.Throttle = rt < 0.04f ? 0 : rt;
                    vin.Brake = lt < 0.04f ? 0 : lt;
                    vin.Drift = pad.buttonEast.isPressed || Controls.Drift || ScriptDrift9;
                    analog = true;
                }
                else if (vin.Brake > 0 && lt > 0.04f && PadMapRules.Get(Pad.Map, PadAction.DriveBrake) == PadButton.LeftTrigger)
                    vin.Brake = Mathf.Max(lt, pad.buttonEast.isPressed ? 1f : 0f);   // classic: LT is a real (analog) brake
            }
            if (!analog && b.Steering == SteerMode.Tilt)
            {
                var acc = Accelerometer.current;
                if (acc != null)
                {
                    // Round 11: roll in screen axes from a calibrated centre, with a dead zone (NeonCore.TiltSteer: the
                    // sign is unit-tested for both landscapes, with and without the Input System's orientation compensation).
                    var g = acc.acceleration.ReadValue();
                    var o = Screen.orientation == ScreenOrientation.LandscapeRight ? TiltOrientation.LandscapeRight
                          : Screen.orientation == ScreenOrientation.LandscapeLeft ? TiltOrientation.LandscapeLeft : TiltOrientation.Portrait;
                    bool screenAxes = InputSystem.settings != null && InputSystem.settings.compensateForScreenOrientation;
                    vin.Steer = tilt11.Steer(g.x, g.y, o, screenAxes);
                }
                // The stick (screen up / down) is a real pedal: up = gas, down = brake.
                var st = Controls.Stick;
                vin.Throttle = Mathf.Clamp01(st.y);
                vin.Brake = Mathf.Max(Braking ? 1f : 0f, Mathf.Clamp01(-st.y));
                analog = true;
            }
            bool sliding = Arcade.Drifting || Math.Abs(Arcade.Core.Beta) > 0.12;
            if (!analog)
            {
                // Round 11: the "point where you want to go" stick, shaped (curve, speed-sensitive rate, yaw damping, the
                // auto brake-dab as a lift, corner throttle with the feather aid, counter-steer aid: always on Light / Full,
                // a Settings switch on Off). A 90° thumb swing used to spin an Off car.
                var a = Arcade;
                bool aid = a.Assist != DriveAssist.Off || b.CounterSteerAid;
                vin = touchSteer11.Shape(vin, Braking, car.State, car.Spec, a, a.Assist, aid, VehicleDynamics.FixedStep, b.FeatherAid);
                vin.Throttle = feather10.Shape(vin.Throttle, sliding, b.FeatherAid, VehicleDynamics.FixedStep);
            }
            else touchSteer11.Reset();
            return vin;
        }

        /// <summary>After each street step: haptics, records, sounds and pop-ups from what the model did.</summary>
        void StepDriving10(List<CityEvent> events)
        {
            var car = City.CurrentVehicle;
            if (car == null || Flying || OnWater) return;
            var a = Arcade;
            var core = a.Core;
            // The wheels (and the driver's hands) show the real wheel angle - counter-steer included.
            inputSteer = Mathf.Clamp((float)(-core.SteerAngle / 0.56), -1f, 1f);
            for (int i = 0; i < events.Count; i++) if (events[i].Kind == CityEventKind.WallHit) a.NotifyImpact();
            if (a.TractionLostNow) { Haptics.Impact(0.22f, HapticCategory.Crashes); if (!reducedMotion && !Fader.ReducedMotion) Camera.Impact(0.04f * (float)Driving10.CameraShake); }
            if (core.Shifted != 0)
            {
                driveSynth10.Shift(core.Shifted > 0 ? 0.7f : 0.5f);
                camKick10 = core.Shifted > 0 ? 1f : -0.6f;
                if (a.ManualGearbox) Haptics.Impact(0.12f, HapticCategory.Ui);
            }
            if (core.BlowOff) driveSynth10.BlowOff();
            var b = Driving10;
            if (a.Drifting) drift10Best = Math.Max(drift10Best, a.DriftTime);
            if (a.CleanExitNow)
            {
                b.CleanExits++;
                b.BestDriftPoints = Math.Max(b.BestDriftPoints, a.LastDriftPoints);
                b.LongestDrift = Math.Max(b.LongestDrift, drift10Best);
                CleanExitsShown10++;
                DriveHud.Pop(Loc.T("CLEAN EXIT"), (int)Math.Round(a.LastDriftPoints), true);
                Haptics.Success();
            }
            else if (a.SpunOutNow) { b.Spins++; DriveHud.Pop(Loc.T("SPUN OUT"), 0, false); }
            if (!a.Drifting) drift10Best = 0;
            if (a.LastStart == DriftStart.Brake && a.DriftsStarted > 0 && a.Drifting && a.DriftTime < VehicleDynamics.FixedStep * 1.5) b.BrakeDrifts++;
        }

        /// <summary>After the street is drawn: layout, HUD, camera feel, sound, brake glow.</summary>
        void LateDriving10(float dt, float realDt)
        {
            bool playing = State == Mode.Playing && !Frozen;
            var car = City.CurrentVehicle;
            bool driving = playing && car != null && !Flying && !OnWater;
            var a = Arcade;
            var core = a.Core;
            bool reduced = reducedMotion || Fader.ReducedMotion;
            float shakeK = reduced ? 0f : (float)Driving10.CameraShake;

            // Layout and HUD.
            bool hook = v9ui != null && v9ui.HookRt.gameObject.activeSelf;
            DriveLayout.Apply(this, v9ui, Controls.DrivingMode, a.ManualGearbox && driving, hook);
            bool tiltOn = Driving10.Steering == SteerMode.Tilt;
            if (driving && !wasDriving11 && tiltOn) tilt11.RequestRecentre();   // round 11: calibrate as driving starts
            if (!driving) touchSteer11.Reset();
            wasDriving11 = driving;
            DriveHud.Tick(realDt, driving, car != null ? core.Gear : 0, a.ManualGearbox, (float)core.RpmFraction, core.Limiter,
                          a.Drifting ? (int)a.DriftPoints : 0, (float)a.ThrottleUsed, (float)a.BrakeUsed, tiltOn);
            if (v9ui != null)
            {
                // The assist label belongs to the dash: only while driving a car (it used to stay up on foot).
                var chipGo = v9ui.ChipRt.gameObject;
                if (chipGo.activeSelf != driving) chipGo.SetActive(driving);
                if (driving) v9ui.ChipText.alignment = Controls.LeftHanded ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            }

            // Sound: the gearbox's revs, the tyres' slip, turbo, scrub, wind.
            if (driving)
            {
                Audio.DriveRpm = (float)Math.Max(0.06, core.RpmFraction);
                double slip = Math.Max(Math.Max(Math.Abs(core.RearSlip), Math.Abs(core.FrontSlip)) - 0.07, 0) / 0.3;
                slip = Math.Max(slip, Math.Max(core.WheelSpin, Math.Max(core.FrontLock, core.RearLock)) * 0.8);
                float frac = (float)(car.State.Speed / Math.Max(1, car.Spec.MaxSpeed));
                Audio.DriveSlip = frac < 0.06f ? 0f : Mathf.Clamp01((float)slip);
                driveSynth10.On = true;
                driveSynth10.Spool = (float)core.Spool;
                driveSynth10.Rpm = (float)core.RpmFraction;
                driveSynth10.Scrub = Mathf.Clamp01((float)Math.Max(core.WheelSpin, Math.Max(core.FrontLock, core.RearLock)) * Mathf.Clamp01(frac * 4f));
                Audio.Wind = Mathf.Max(Audio.Wind, frac * frac * 0.55f);
                var s = Session.Settings;
                driveGain10 = s.SfxVolume * 0.9f;
            }
            else
            {
                Audio.DriveRpm = -1f; Audio.DriveSlip = -1f;
                driveSynth10.On = false;
            }

            // Camera: lean away from the corner (lateral g), lag on hard braking, a kick on shifts.
            if (driving && !Camera.InFirstPerson && shakeK > 0f)
            {
                float latG = (float)(core.LatAccel / DriveCore.WorldG);
                float longG = (float)(core.LongAccel / DriveCore.WorldG);
                camLean10 = Mathf.Lerp(camLean10, Mathf.Clamp(latG, -1.2f, 1.2f), 1f - Mathf.Exp(-realDt * 5f));
                camPitch10 = Mathf.Lerp(camPitch10, Mathf.Clamp(-longG, -0.8f, 0.8f), 1f - Mathf.Exp(-realDt * 6f));
                camKick10 = Mathf.MoveTowards(camKick10, 0f, realDt * 5f);
                var t = Camera.Cam.transform;
                t.position += t.right * (-camLean10 * 0.22f * shakeK) + t.forward * (camKick10 * -0.12f * shakeK) + Vector3.up * (camPitch10 * 0.05f * shakeK);
                t.rotation *= Quaternion.Euler(camPitch10 * 1.2f * shakeK, 0f, 0f);
            }
            else { camLean10 = camPitch10 = camKick10 = 0f; }

            // Brake glow at night: hot front discs after hard braking from speed.
            if (driving && dt > 0f)
            {
                float frac = (float)(car.State.Speed / Math.Max(1, car.Spec.MaxSpeed));
                brakeHeat10 = Mathf.Clamp01(brakeHeat10 + (float)a.BrakeUsed * frac * dt * 1.6f - dt * 0.22f);
            }
            else brakeHeat10 = Mathf.MoveTowards(brakeHeat10, 0f, realDt * 0.3f);
            bool night = hour >= 19.5f || hour < 6f;
            VehicleView view = car != null && City.CurrentVehicleIndex is int ci && ci < carViews.Count ? carViews[ci] : null;
            brakeGlow10.Tick(driving && night && view != null && !view.IsBike ? view : null, brakeHeat10, Camera.Cam);
            // Round 11: tyre marks and drift smoke from the chassis' own slips (StreetFx's round 5 ones step aside).
            StreetFx.ExternalTyreFx = true;
            driveFx11.Tick(driving ? view : null, driving ? car : null, a, night, dt, Camera.Cam);
        }
    }
}
