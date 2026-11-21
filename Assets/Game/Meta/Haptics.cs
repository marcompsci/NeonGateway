using System.Runtime.InteropServices;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Taptic feedback for crashes, punches, finished jobs and getting busted. On the iPhone it calls the
    /// native plugin (Plugins/iOS/NGHaptics.mm, UIKit feedback generators); in the Editor it only counts, so
    /// the smoke test can see it fired. Respects the Haptics setting and rate-limits impacts.
    /// </summary>
    public static class Haptics
    {
        public static bool Enabled = true;
        /// <summary>How many taps were asked for (Editor and device), for tests.</summary>
        public static int Count { get; private set; }
        static float lastImpact = -1;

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

        /// <summary>A bump: 0...1 (crashes scale with the hit).</summary>
        public static void Impact(float strength)
        {
            if (!Enabled || strength <= 0.05f) return;
            float now = Time.realtimeSinceStartup;
            if (now - lastImpact < 0.08f) return;
            lastImpact = now;
            Count++;
            int style = strength > 0.66f ? 2 : strength > 0.33f ? 1 : 0;
            NativeImpact(style, Mathf.Clamp01(0.4f + strength * 0.6f));
        }

        public static void Success() { if (!Enabled) return; Count++; NativeNotify(0); }
        public static void Warning() { if (!Enabled) return; Count++; NativeNotify(1); }
        public static void Failure() { if (!Enabled) return; Count++; NativeNotify(2); }
        public static void Selection() { if (!Enabled) return; Count++; NativeSelection(); }
    }
}
