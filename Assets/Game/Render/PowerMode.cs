using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8: battery and heat. Two inputs, one answer (a frame-rate cap and render/crowd multipliers that
    /// Bootstrap.ApplySettings folds into the player's own settings):
    ///  - "Battery saver" (Settings > Graphics): 30 fps, 80% render scale, people drawn to 65% of the usual distance.
    ///    Kept in its own key ("neon.unity.power.v1") so the shared settings codec doesn't change.
    ///  - Automatic heat response. On the iPhone it reads iOS's thermal state (ProcessInfo.thermalState, through
    ///    Plugins/iOS/NGThermal.mm; no permission needed) every 5 s: "serious" caps 30 fps and 90% render scale,
    ///    "critical" also drops to 75% render scale and fewer people; it steps back after a minute at "fair" or
    ///    better. Without a thermal reading (the Editor) it watches the frame-time trend instead: a full minute of
    ///    frames 25% over budget with adaptive quality already at its lowest step counts as "hot" (tried again
    ///    after five minutes).
    /// Every change (and the battery level at the time) is logged in perf.txt. Allocation-free per frame.
    /// </summary>
    public static class PowerMode
    {
        public const string Key = "neon.unity.power.v1";
        public static readonly string[] StateNames = { "nominal", "fair", "serious", "critical" };

        public static bool BatterySaver { get; private set; }
        /// <summary>iOS thermal state 0 nominal ... 3 critical, or -1 when the platform doesn't report one.</summary>
        public static int Thermal { get; private set; } = -1;
        /// <summary>0 none, 1 warm (30 fps, 90%), 2 hot (30 fps, 75%, fewer people).</summary>
        public static int Throttle { get; private set; }
        public static int ThermalPeak { get; private set; } = -1;
        public static event Action Changed;
        static bool loaded;

        public static int FrameRate(int chosen) { Load(); return BatterySaver || Throttle > 0 ? Math.Min(chosen <= 0 ? 60 : chosen, 30) : chosen; }
        public static float RenderScale { get { Load(); return (BatterySaver ? 0.8f : 1f) * (Throttle == 2 ? 0.75f : Throttle == 1 ? 0.9f : 1f); } }
        public static float CrowdScale { get { Load(); return (BatterySaver ? 0.65f : 1f) * (Throttle == 2 ? 0.7f : 1f); } }

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            var d = Json.ParseObject(SaveBridge.Read(Key));
            BatterySaver = d != null && d.Bool("batterySaver");
            PerfLog.Sections += Report;
            Log(BatterySaver ? "battery saver on at launch" : "launch");
        }

        public static void SetBatterySaver(bool on)
        {
            Load();
            if (on == BatterySaver) return;
            BatterySaver = on;
            SaveBridge.Write(Key, Json.Write(new Dictionary<string, object> { ["batterySaver"] = on }));
            Log(on ? "battery saver on" : "battery saver off");
            Perf.Note(PerfCause.PowerChange);
            Changed?.Invoke();
        }

        /// <summary>The smoke test: back to defaults without touching the stored choice.</summary>
        public static void ResetForTest() { BatterySaver = false; Throttle = 0; overSeconds = 0; }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int NGThermalState();
        static int ReadThermal() { try { return NGThermalState(); } catch (Exception) { return -1; } }
#else
        static int ReadThermal() => -1;
#endif

        static float poll, calm, overSeconds, coolOff;

        /// <summary>Main thread, every frame (real time). `lowestQuality`: adaptive quality is already at its last step.</summary>
        public static void Tick(float dt, int targetFps, bool lowestQuality)
        {
            if (!Application.isPlaying || dt <= 0f || dt > 0.5f) return;
            poll -= dt;
            if (poll <= 0f)
            {
                poll = 5f;
                int t = ReadThermal();
                if (t != Thermal)
                {
                    if (t >= 0 || Thermal >= 0) Log($"thermal {Name(Thermal)} -> {Name(t)}");
                    Thermal = t;
                    if (t > ThermalPeak) ThermalPeak = t;
                }
            }
            int want = Throttle;
            if (Thermal >= 0)
            {
                // iOS tells us: serious = warm, critical = hot; back off a step after a minute at fair or better.
                int level = Thermal >= 3 ? 2 : Thermal == 2 ? 1 : 0;
                if (level > Throttle) { want = level; calm = 0; }
                else if (level < Throttle) { calm += dt; if (calm > 60f) { want = Throttle - 1; calm = 0; } }
                else calm = 0;
            }
            else
            {
                // No thermal reading: a minute of slow frames with quality already lowered looks like heat.
                float budget = 1f / Mathf.Max(15, targetFps);
                overSeconds = lowestQuality && dt > budget * 1.25f ? overSeconds + dt : Mathf.Max(0f, overSeconds - dt * 0.5f);
                if (Throttle == 0 && overSeconds > 60f) { want = 1; coolOff = 300f; overSeconds = 0; }
                else if (Throttle > 0) { coolOff -= dt; if (coolOff <= 0f) { want = 0; } }
            }
            if (want != Throttle)
            {
                Log(want > Throttle ? $"throttle {Throttle} -> {want} ({(Thermal >= 0 ? "thermal " + Name(Thermal) : "slow frames")})"
                                    : $"throttle {Throttle} -> {want} (cooled down)");
                Throttle = want;
                Perf.Note(PerfCause.PowerChange);
                Changed?.Invoke();
            }
        }

        static string Name(int t) => t >= 0 && t < StateNames.Length ? StateNames[t] : "unknown";

        // The event log for perf.txt (a short ring of strings made only when something changes).
        static readonly List<string> events = new List<string>();
        static void Log(string what)
        {
            float level = SystemInfo.batteryLevel;
            var line = $"t {Time.realtimeSinceStartup,7:0} s  {what}  (battery {(level >= 0 ? (level * 100f).ToString("0") + "%" : "?")} {SystemInfo.batteryStatus})";
            lock (events)
            {
                events.Add(line);
                if (events.Count > 40) events.RemoveAt(0);
            }
        }

        static void Report(StringBuilder r)
        {
            r.AppendLine();
            r.AppendLine($"Power: battery saver {(BatterySaver ? "on" : "off")}, thermal {Name(Thermal)} (peak {Name(ThermalPeak)}), throttle {Throttle}, fps cap {FrameRate(60)}, render x{RenderScale:0.00}, people x{CrowdScale:0.00}");
            lock (events) foreach (var e in events) r.AppendLine("  " + e);
        }
    }
}
