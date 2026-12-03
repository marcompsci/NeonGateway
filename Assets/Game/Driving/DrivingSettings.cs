using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10: Settings › Driving (SettingsPanel calls Build once and Refresh on open). Assist (saved in the round-9
    /// vehicles block), gearbox, steering (stick or tilt), steering sensitivity, the touch throttle feather aid, camera
    /// shake, controller pedals. Every change is saved in the "driving10" block and applied to the car at once.
    /// </summary>
    public static class DrivingSettings
    {
        static Segmented assist, gearbox, steering, pedals;
        static NeonSlider sensitivity, shake;
        static NeonSwitch feather, counterAid;
        /// <summary>The section's heading (the smoke test scrolls to it for the render).</summary>
        public static RectTransform HeadingRt { get; private set; }

        static Bootstrap Game => Bootstrap.Instance;

        static void Change(Action<DrivingBlock10> change)
        {
            var g = Game;
            if (g == null || g.Session == null) return;
            change(g.Driving10);
            if (g.Arcade != null) g.ApplyDrivingPrefs10();
        }

        public static void Build(RectTransform list)
        {
            var g = Game;
            var b = g != null && g.Session != null ? g.Driving10 : new DrivingBlock10();
            var h = Ui.Heading(list, "Driving", Ui.Magenta, 32);
            HeadingRt = h.rectTransform;
            assist = Ui.Choice(list, "Driving assist", new[] { "Off", "Light", "Full" }, (int)(g?.Arcade?.Assist ?? DriveAssist.Light),
                               i => { if (Game?.Arcade != null) Game.SetAssist((DriveAssist)i); });
            Ui.Body(list, "Full: the car catches slides, feathers the gas in a drift and never spins. Light: anti-lock brakes and mild traction control. Off: all you.", 22);
            gearbox = Ui.Choice(list, "Gearbox", new[] { "Automatic", "Manual" }, b.ManualGearbox ? 1 : 0, i => Change(x => x.ManualGearbox = i == 1));
            Ui.Body(list, "Manual adds GEAR − and GEAR + buttons (and the bumpers on a controller in Racing pedals). Hold the red line and the engine cuts out.", 22);
            steering = Ui.Choice(list, "Steering", new[] { "Stick", "Tilt the phone" }, (int)b.Steering, i => Change(x => x.Steering = (SteerMode)i));
            Ui.Button(list, "RECENTRE TILT", Ui.Teal, () => Game?.RecentreTilt(), 24, 62);
            Ui.Body(list, "Tilt: turn the phone like a wheel. Whatever angle you hold when you switch it on, get in a car or tap RECENTRE is straight ahead.", 22);
            sensitivity = Ui.Slider(list, "Steering sensitivity", (float)b.SteerSensitivity,
                                    v => Change(x => x.SteerSensitivity = Mathf.Round(v * 20f) / 20f), (float)DrivingBlock10.MinSensitivity, (float)DrivingBlock10.MaxSensitivity);
            feather = Ui.Switch(list, "Throttle feather aid (touch)", b.FeatherAid, v => Change(x => x.FeatherAid = v));
            Ui.Body(list, "In a slide or a hard turn at speed the stick gives part throttle; push to the rim and hold to floor it. With Tilt, the stick is your pedal: up for gas, down for brake.", 22);
            counterAid = Ui.Switch(list, "Counter-steer aid (assist Off)", b.CounterSteerAid, v => Change(x => x.CounterSteerAid = v));
            Ui.Body(list, "On touch, steers into a slide for you. Light and Full always have it; with Off it's your choice.", 22);
            shake = Ui.Slider(list, "Camera shake and lean", (float)b.CameraShake, v => Change(x => x.CameraShake = Mathf.Round(v * 20f) / 20f), 0f, 1f);
            pedals = Ui.Choice(list, "Controller pedals", new[] { "Classic", "Racing (RT gas, LT brake)" }, (int)b.Pedals, i => Change(x => x.Pedals = (PadPedals)i));
            Ui.Body(list, "How to drift: turning in at speed, dab the brake - the weight goes onto the nose and the tail steps out. Then the gas sets the angle: floor it and you spin, feather it to hold the slide, ease off to straighten. Get back on the gas as you straighten for a clean exit. The handbrake (DRIFT) swings you round hairpins.", 22);
        }

        public static void Refresh()
        {
            var g = Game;
            if (g == null || g.Session == null || assist == null) return;
            var b = g.Driving10;
            assist.Set((int)(g.Arcade?.Assist ?? DriveAssist.Light));
            gearbox.Set(b.ManualGearbox ? 1 : 0);
            steering.Set((int)b.Steering);
            sensitivity.Set((float)b.SteerSensitivity);
            feather.Set(b.FeatherAid);
            counterAid.Set(b.CounterSteerAid);
            shake.Set((float)b.CameraShake);
            pedals.Set((int)b.Pedals);
        }

        // Smoke test: tap the rows the way a finger would.
        public static void ScriptGearbox(int i) => gearbox.Click(i);
        public static void ScriptAssist(int i) => assist.Click(i);
        public static void ScriptSteering(int i) => steering.Click(i);
        public static int GearboxShown => gearbox != null ? gearbox.Index : -1;
    }
}
