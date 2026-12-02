using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum CrosshairStyle { Dot, Cross, Circle, Chevron }

    /// <summary>Round 9 combat buttons on a game controller (remappable; Settings › Aiming).</summary>
    public enum CombatPadAction { Aim, Fire, Reload, Wheel, Heartline, Shoulder }

    /// <summary>
    /// Round 9 Settings › Aiming. Kept with the settings (its own key, so a new game or another slot keeps them):
    /// sensitivity from the hip and aimed, aim assist strength, snap on ADS, auto-fire, invert Y, crosshair style and
    /// colour, ADS toggle or hold, recoil camera shake, gyro aiming, haptics on fire, and the controller's combat buttons.
    /// </summary>
    public sealed class AimPrefs
    {
        /// <summary>The settings key ("neon.unity.*" like the other Unity-only settings; never the Swift keys).</summary>
        public const string SaveKey = "neon.unity.aim.v1";

        public float HipSensitivity = 1f, AdsSensitivity = 0.6f;
        public AssistLevel Assist = AssistLevel.Medium;
        public bool Snap = true;
        public bool AutoFire;
        public bool InvertY;
        public CrosshairStyle Crosshair = CrosshairStyle.Cross;
        /// <summary>Index into `CrosshairColours`.</summary>
        public int CrosshairColour;
        public bool AdsToggle;
        /// <summary>Recoil camera shake 0..1.5 (0 = none).</summary>
        public float RecoilShake = 1f;
        public bool Gyro;
        public bool HapticFire = true;
        /// <summary>Button per CombatPadAction (PadButton as int).</summary>
        public int[] Pad = DefaultPad();

        public const float MinSensitivity = 0.2f, MaxSensitivity = 3f;
        public static readonly string[] CrosshairColourNames = { "White", "Teal", "Yellow", "Magenta", "Green" };
        public static readonly Rgb[] CrosshairColours =
        {
            new Rgb(0.98f, 0.97f, 0.94f), new Rgb(0.25f, 0.96f, 0.93f), new Rgb(1f, 0.88f, 0.25f), new Rgb(1f, 0.3f, 0.75f), new Rgb(0.45f, 1f, 0.55f),
        };

        // Matches PadButton's order in the Unity layer: South, East, West, North, LB, RB, LT, RT, Start, Select, LS, RS, Up, Down, Left, Right.
        public const int PadLT = 6, PadRT = 7, PadWest = 2, PadLB = 4, PadLS = 10, PadRS = 11, PadButtons = 16;

        public static int[] DefaultPad() => new[] { PadLT, PadRT, PadWest, PadLB, PadLS, PadRS };

        public AimPrefs Clone()
        {
            var c = (AimPrefs)MemberwiseClone();
            c.Pad = (int[])Pad.Clone();
            return c;
        }

        public AimPrefs Normalized()
        {
            var c = Clone();
            c.HipSensitivity = Clamp(c.HipSensitivity, MinSensitivity, MaxSensitivity);
            c.AdsSensitivity = Clamp(c.AdsSensitivity, MinSensitivity, MaxSensitivity);
            c.RecoilShake = Clamp(c.RecoilShake, 0f, 1.5f);
            c.CrosshairColour = Math.Max(0, Math.Min(CrosshairColours.Length - 1, c.CrosshairColour));
            if (!Enum.IsDefined(typeof(AssistLevel), c.Assist)) c.Assist = AssistLevel.Medium;
            if (!Enum.IsDefined(typeof(CrosshairStyle), c.Crosshair)) c.Crosshair = CrosshairStyle.Cross;
            var pad = DefaultPad();
            if (c.Pad != null)
                for (int i = 0; i < pad.Length && i < c.Pad.Length; i++)
                    if (c.Pad[i] >= 0 && c.Pad[i] < PadButtons) pad[i] = c.Pad[i];
            c.Pad = pad;
            return c;
        }

        static float Clamp(float v, float a, float b) => float.IsNaN(v) ? a : Math.Max(a, Math.Min(b, v));

        /// <summary>Remaps one combat action. A button already used by another combat action swaps with it.</summary>
        public void Remap(CombatPadAction a, int button)
        {
            if (button < 0 || button >= PadButtons) return;
            int i = (int)a;
            for (int k = 0; k < Pad.Length; k++)
                if (k != i && Pad[k] == button) Pad[k] = Pad[i];
            Pad[i] = button;
        }

        public string Encode()
        {
            var pad = new List<object>();
            foreach (var b in Pad) pad.Add((long)b);
            return Json.Write(new Dictionary<string, object>
            {
                ["hip"] = (double)HipSensitivity, ["ads"] = (double)AdsSensitivity, ["assist"] = (long)Assist, ["snap"] = Snap,
                ["autoFire"] = AutoFire, ["invertY"] = InvertY, ["crosshair"] = (long)Crosshair, ["colour"] = (long)CrosshairColour,
                ["adsToggle"] = AdsToggle, ["shake"] = (double)RecoilShake, ["gyro"] = Gyro, ["hapticFire"] = HapticFire, ["pad"] = pad,
            });
        }

        /// <summary>Never throws: damaged or missing values keep their defaults.</summary>
        public static AimPrefs Decode(string json)
        {
            var p = new AimPrefs();
            try
            {
                var d = string.IsNullOrEmpty(json) ? null : Json.ParseObject(json);
                if (d == null) return p;
                p.HipSensitivity = (float)d.Double("hip", p.HipSensitivity);
                p.AdsSensitivity = (float)d.Double("ads", p.AdsSensitivity);
                p.Assist = (AssistLevel)d.Int("assist", (int)p.Assist);
                p.Snap = d.Bool("snap", p.Snap);
                p.AutoFire = d.Bool("autoFire", p.AutoFire);
                p.InvertY = d.Bool("invertY", p.InvertY);
                p.Crosshair = (CrosshairStyle)d.Int("crosshair", (int)p.Crosshair);
                p.CrosshairColour = d.Int("colour", p.CrosshairColour);
                p.AdsToggle = d.Bool("adsToggle", p.AdsToggle);
                p.RecoilShake = (float)d.Double("shake", p.RecoilShake);
                p.Gyro = d.Bool("gyro", p.Gyro);
                p.HapticFire = d.Bool("hapticFire", p.HapticFire);
                if (d.Arr("pad") is List<object> pad)
                {
                    var arr = new int[pad.Count];
                    for (int i = 0; i < pad.Count; i++) arr[i] = pad[i] is long l ? (int)l : pad[i] is double x ? (int)x : -1;
                    p.Pad = arr;
                }
            }
            catch { return new AimPrefs(); }
            return p.Normalized();
        }
    }
}
