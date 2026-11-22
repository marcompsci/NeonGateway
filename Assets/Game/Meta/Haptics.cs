using System.Runtime.InteropServices;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Taptic feedback for crashes, punches, finished jobs and getting busted. On the iPhone it calls the
    /// native plugin (Plugins/iOS/NGHaptics.mm, UIKit feedback generators); in the Editor it only counts, so
    /// the smoke test can see it fired. Respects the Haptics setting and rate-limits impacts.
    /// Round 8 (phase 28): an intensity (Light / Full; Off is the Haptics setting itself) and four categories the
    /// player can switch off one by one: crashes, punches, UI taps (always a light tick) and events (jobs done,
    /// busted, spotted, rewards).
    /// </summary>
    public static class Haptics
    {
        public static bool Enabled = true;
        /// <summary>1 light, 2 full.</summary>
        public static int Level = 2;
        public static bool Crashes = true, Punches = true, UiTaps = true, Events = true;
        /// <summary>How many taps were asked for (Editor and device), for tests.</summary>
        public static int Count { get; private set; }
        /// <summary>The last tap played: generator style (0 light, 1 medium, 2 heavy; notifications are 10 + type,
        /// selection 20), its intensity 0...1 and its category. For tests.</summary>
        public static int LastStyle { get; private set; } = -1;
        public static float LastIntensity { get; private set; }
        public static HapticCategory LastCategory { get; private set; }
        static float lastImpact = -1, lastTap = -1;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void NGHapticImpact(int style, float intensity);
        [DllImport("__Internal")] static extern void NGHapticNotify(int type);
        [DllImport("__Internal")] static extern void NGHapticSelection();
        static void NativeImpact(int style, float intensity) => NGHapticImpact(style, intensity);
        static void NativeNotify(int type) => NGHapticNotify(type);
        static void NativeSelection() => NGHapticSelection();
#else
        static void NativeImpact(int style, float intensity) { }
        static void NativeNotify(int type) { }
        static void NativeSelection() { }
#endif

        public static bool Allows(HapticCategory c)
        {
            if (!Enabled) return false;
            switch (c)
            {
                case HapticCategory.Crashes: return Crashes;
                case HapticCategory.Punches: return Punches;
                case HapticCategory.Ui: return UiTaps;
                default: return Events;
            }
        }

        static void Played(int style, float intensity, HapticCategory c)
        {
            Count++;
            LastStyle = style;
            LastIntensity = intensity;
            LastCategory = c;
        }

        /// <summary>A bump: 0...1 (crashes scale with the hit).</summary>
        public static void Impact(float strength) => Impact(strength, HapticCategory.Crashes);

        public static void Impact(float strength, HapticCategory category)
        {
            if (!Allows(category) || strength <= 0.05f) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastImpact < 0.08f) return;
            lastImpact = now;
            int style = strength > 0.66f ? 2 : strength > 0.33f ? 1 : 0;
            float intensity = Mathf.Clamp01(0.4f + strength * 0.6f);
            if (Level <= 1) { style = 0; intensity *= 0.5f; }
            Played(style, intensity, category);
            NativeImpact(style, intensity);
        }

        /// <summary>A punch that lands.</summary>
        public static void Punch() => Impact(0.5f, HapticCategory.Punches);

        /// <summary>A menu button: always a light tick (never heavier, whatever the intensity).</summary>
        public static void Tap()
        {
            if (!Allows(HapticCategory.Ui)) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastTap < 0.05f) return;
            lastTap = now;
            float intensity = Level <= 1 ? 0.3f : 0.45f;
            Played(0, intensity, HapticCategory.Ui);
            NativeImpact(0, intensity);
        }

        static void Notify(int type)
        {
            if (!Allows(HapticCategory.Events)) return;
            if (Level <= 1)
            {
                // Light: a single soft tap instead of the notification pattern.
                Played(0, 0.5f, HapticCategory.Events);
                NativeImpact(0, 0.5f);
                return;
            }
            Played(10 + type, 1f, HapticCategory.Events);
            NativeNotify(type);
        }

        public static void Success() => Notify(0);
        public static void Warning() => Notify(1);
        public static void Failure() => Notify(2);

        /// <summary>A small UI-like tick (a door, a text arriving, a stepper).</summary>
        public static void Selection()
        {
            if (!Allows(HapticCategory.Ui)) return;
            Played(20, Level <= 1 ? 0.5f : 1f, HapticCategory.Ui);
            NativeSelection();
        }
    }
}
