using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>How the player steers on touch.</summary>
    public enum SteerMode
    {
        /// <summary>Point the stick where you want to go (round 1 onwards): the car steers itself toward it.</summary>
        Stick = 0,
        /// <summary>Tilt the phone to steer; the stick's up / down is gas / brake (a real feathering pedal).</summary>
        Tilt = 1,
    }

    /// <summary>Controller pedals.</summary>
    public enum PadPedals
    {
        /// <summary>As before: the left stick points where to go, LT brakes, RT is the handbrake.</summary>
        Classic = 0,
        /// <summary>RT gas and LT brake (both analog), the left stick steers left / right, B / Circle is the handbrake.</summary>
        Racing = 1,
    }

    /// <summary>
    /// Round 10 driving save block ("driving10" in the round-9 state): Settings › Driving (gearbox, steering
    /// sensitivity, tilt, touch feather aid, camera shake, controller pedals) and the drift records. The assist level
    /// itself stays in the round-9 vehicles block.
    /// </summary>
    public sealed class DrivingBlock10 : Round9Block
    {
        public const string Key = "driving10";
        public const double MinSensitivity = 0.5, MaxSensitivity = 1.8;

        public bool ManualGearbox;
        public double SteerSensitivity = 1;
        public SteerMode Steering = SteerMode.Stick;
        /// <summary>Touch feather aid: in a slide the stick's push maps to part throttle; push to the rim and hold to floor it.</summary>
        public bool FeatherAid = true;
        /// <summary>Camera shake / speed effects 0..1 (reduced motion turns them off regardless).</summary>
        public double CameraShake = 1;
        public PadPedals Pedals = PadPedals.Classic;
        /// <summary>Round 11: touch counter-steer aid for assist Off (Light and Full always have it on touch).</summary>
        public bool CounterSteerAid;
        // Records.
        public int CleanExits, BrakeDrifts, Spins;
        public double BestDriftPoints, LongestDrift;

        public static DrivingBlock10 Of(PlayerProgress p) => Round9State.Of<DrivingBlock10>(p, Key);

        public override Round9Block CloneBlock() => (DrivingBlock10)MemberwiseClone();

        public override Dictionary<string, object> Encode() => new Dictionary<string, object>
        {
            ["manual"] = ManualGearbox, ["sens"] = SteerSensitivity, ["steer"] = (long)Steering, ["feather"] = FeatherAid,
            ["shake"] = CameraShake, ["pedals"] = (long)Pedals, ["clean"] = (long)CleanExits, ["brakeDrifts"] = (long)BrakeDrifts,
            ["spins"] = (long)Spins, ["bestPoints"] = BestDriftPoints, ["longest"] = LongestDrift, ["csAid"] = CounterSteerAid,
        };

        public override void Decode(Dictionary<string, object> d)
        {
            ManualGearbox = Bool(d, "manual", false);
            SteerSensitivity = Clamp(Dbl(d, "sens", 1), MinSensitivity, MaxSensitivity);
            long st = Long(d, "steer");
            Steering = st == 1 ? SteerMode.Tilt : SteerMode.Stick;
            FeatherAid = Bool(d, "feather", true);
            CameraShake = Clamp(Dbl(d, "shake", 1), 0, 1);
            Pedals = Long(d, "pedals") == 1 ? PadPedals.Racing : PadPedals.Classic;
            CounterSteerAid = Bool(d, "csAid", false);
            CleanExits = (int)Long(d, "clean");
            BrakeDrifts = (int)Long(d, "brakeDrifts");
            Spins = (int)Long(d, "spins");
            BestDriftPoints = Math.Max(0, Dbl(d, "bestPoints", 0));
            LongestDrift = Math.Max(0, Dbl(d, "longest", 0));
        }

        static double Clamp(double v, double lo, double hi) => double.IsNaN(v) ? lo : v < lo ? lo : v > hi ? hi : v;
        static bool Bool(Dictionary<string, object> d, string k, bool fallback) => d.TryGetValue(k, out var v) && v is bool b ? b : fallback;
        static long Long(Dictionary<string, object> d, string k) =>
            d.TryGetValue(k, out var v) ? v is long l ? Math.Max(0, l) : v is double x && !double.IsNaN(x) ? Math.Max(0, (long)x) : 0 : 0;
        static double Dbl(Dictionary<string, object> d, string k, double fallback) =>
            d.TryGetValue(k, out var v) ? v is double x && !double.IsNaN(x) && !double.IsInfinity(x) ? x : v is long l ? l : fallback : fallback;
    }

    /// <summary>
    /// Touch throttle is all-or-nothing (the stick is pushed to its rim), so in a slide this gives it a pedal's travel:
    /// the push up to <see cref="FloorPush"/> maps onto <see cref="FeatherMax"/> of throttle, and pushing to the rim
    /// floors it only after it's been held there <see cref="FloorHold"/> s. Out of a slide (or with the aid off) the
    /// throttle passes straight through. Allocation-free.
    /// </summary>
    public struct ThrottleFeather
    {
        public const double FloorPush = 0.95, FeatherMax = 0.72, FloorHold = 0.35;
        double held;
        /// <summary>0..1 throttle actually sent (the HUD's pedal arc).</summary>
        public double Out { get; private set; }

        public double Shape(double raw, bool sliding, bool aidOn, double dt)
        {
            raw = raw < 0 ? 0 : raw > 1 ? 1 : raw;
            if (!aidOn || !sliding) { held = raw >= FloorPush ? held + dt : 0; Out = raw; return raw; }
            if (raw >= FloorPush) held += dt; else held = 0;
            double feather = FeatherMax * Math.Min(1, raw / FloorPush);
            double floor = Math.Min(1, held / FloorHold);
            Out = feather + (1 - feather) * (held > 0 ? floor * floor : 0);
            return Out;
        }
    }
}
