using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 6: an on-device frame-time recorder. Every frame (no allocation) it stores the frame time in a rolling
    /// window of the last 600 frames - the CPU and GPU times from Unity's FrameTimingManager when the player has frame
    /// timing stats on, the unscaled delta time otherwise - and, in development builds, Unity's own render counters
    /// (draw calls, batches, set-pass calls, triangles) through ProfilerRecorder. Twice a second it works out the
    /// average and the 95th-percentile frame time (a sort into a buffer made once) and refreshes the one-line summary
    /// the performance overlay shows (`Overlay`). When the app is paused or quits it writes a short report to
    /// Application.persistentDataPath/perf.txt (overwritten each time; nothing leaves the device) so a device run can
    /// be read back afterwards: whole-session stats, the worst windows, and the counters.
    ///
    /// Self-starting (RuntimeInitializeOnLoadMethod) so no scene or bootstrap wiring is needed; it never runs in the
    /// editor's batch checks unless `Enabled` is set.
    /// </summary>
    public sealed class PerfLog : MonoBehaviour
    {
        public const int Window = 600;
        static PerfLog instance;

        /// <summary>The overlay line (refreshed twice a second; empty until the first window has frames).</summary>
        public static string Overlay { get; private set; } = "";
        public static float AverageMs { get; private set; }
        public static float P95Ms { get; private set; }
        public static float CpuMs { get; private set; }
        public static float GpuMs { get; private set; }
        public static long DrawCalls { get; private set; } = -1;
        public static long Batches { get; private set; } = -1;
        public static long SetPass { get; private set; } = -1;
        public static long Triangles { get; private set; } = -1;
        public static int Frames => instance != null ? instance.total : 0;
        /// <summary>Where the report goes (persistentDataPath/perf.txt).</summary>
        public static string ReportPath => Path.Combine(Application.persistentDataPath, "perf.txt");
        /// <summary>Lets the editor smoke test drive it by hand (Record/Refresh/Write).</summary>
        public static bool Enabled = true;

        readonly float[] frameMs = new float[Window];
        readonly float[] sorted = new float[Window];
        int head, count, total;
        double sumAll;
        float worstAll, refresh, worstWindowP95 = 0f, bestWindowAvg = float.MaxValue;
        int over33, over50;
        readonly FrameTiming[] timings = new FrameTiming[1];
        bool timingOn;
        ProfilerRecorder draws, batches, setPass, tris;
        bool counters;
        float started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Application.isPlaying || Application.isBatchMode || instance != null) return;
            var go = new GameObject("PerfLog") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<PerfLog>();
        }

        /// <summary>For tests and the smoke run: a recorder that isn't tied to the player loop.</summary>
        public static PerfLog CreateForTest(Transform parent)
        {
            var go = new GameObject("PerfLog (test)");
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<PerfLog>();
            instance = p;
            return p;
        }

        void Awake()
        {
            instance = this;
            started = Time.realtimeSinceStartup;
            timingOn = FrameTimingManager.IsFeatureEnabled();
            if (Debug.isDebugBuild && !Application.isEditor)
            {
                draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
                batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
                setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                counters = true;
            }
        }

        void OnDestroy()
        {
            if (counters) { draws.Dispose(); batches.Dispose(); setPass.Dispose(); tris.Dispose(); }
            if (instance == this) instance = null;
        }

        void Update()
        {
            if (!Enabled) return;
            float ms = Time.unscaledDeltaTime * 1000f;
            if (timingOn)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    CpuMs = (float)timings[0].cpuFrameTime;
                    GpuMs = (float)timings[0].gpuFrameTime;
                }
            }
            if (counters)
            {
                DrawCalls = draws.LastValue; Batches = batches.LastValue; SetPass = setPass.LastValue; Triangles = tris.LastValue;
            }
            Record(ms, Time.unscaledDeltaTime);
        }

        /// <summary>One frame of `ms` milliseconds (no allocation). `dt` drives the twice-a-second refresh.</summary>
        public void Record(float ms, float dt)
        {
            if (ms <= 0f || ms > 1000f) return;          // the app coming back from the background isn't a frame
            frameMs[head] = ms;
            head = (head + 1) % Window;
            if (count < Window) count++;
            total++;
            sumAll += ms;
            if (ms > worstAll) worstAll = ms;
            if (ms > 33.4f) over33++;
            if (ms > 50f) over50++;
            refresh -= dt;
            if (refresh <= 0f) { refresh = 0.5f; Refresh(); }
        }

        /// <summary>Recomputes the window's average and 95th percentile and the overlay line.</summary>
        public void Refresh()
        {
            if (count == 0) return;
            float sum = 0f;
            for (int i = 0; i < count; i++) { sorted[i] = frameMs[i]; sum += frameMs[i]; }
            System.Array.Sort(sorted, 0, count);
            AverageMs = sum / count;
            P95Ms = sorted[Mathf.Min(count - 1, (int)(count * 0.95f))];
            if (count >= 120)
            {
                if (P95Ms > worstWindowP95) worstWindowP95 = P95Ms;
                if (AverageMs < bestWindowAvg) bestWindowAvg = AverageMs;
            }
            // Rebuilt at 2 Hz only (the overlay reads the cached string every frame).
            var sb = Builder();
            sb.Append("avg ").Append(AverageMs.ToString("0.0")).Append(" ms  p95 ").Append(P95Ms.ToString("0.0")).Append(" ms");
            if (timingOn && CpuMs > 0f) sb.Append("  cpu ").Append(CpuMs.ToString("0.0")).Append(" gpu ").Append(GpuMs.ToString("0.0"));
            if (counters) sb.Append("  draws ").Append(DrawCalls).Append(" batches ").Append(Batches);
            Overlay = sb.ToString();
        }

        static StringBuilder sb;
        static StringBuilder Builder() { if (sb == null) sb = new StringBuilder(96); sb.Length = 0; return sb; }

        void OnApplicationPause(bool paused) { if (paused) Write(); }
        void OnApplicationQuit() => Write();
        // Round 7: iOS sends focus loss (control centre, a call, the app switcher) before or instead of a pause, and
        // installing a new build kills the running app with no callback at all - so the report is also refreshed once a
        // minute while playing (one small file write; Tools/ios_build.command copies it off the phone after installing).
        void OnApplicationFocus(bool focus) { if (!focus && !Application.isEditor) Write(); }
        float autosave = 60f;
        void LateUpdate()
        {
            if (!Enabled || Application.isEditor) return;
            autosave -= Time.unscaledDeltaTime;
            if (autosave <= 0f) { autosave = 60f; Write(); }
        }

        /// <summary>Writes the report to persistentDataPath/perf.txt. Returns the path, or null if it couldn't.</summary>
        public string Write()
        {
            if (total == 0) return null;
            Refresh();
            var r = new StringBuilder(1024);
            r.AppendLine("Neon Getaway performance log");
            r.AppendLine($"written      {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            r.AppendLine($"device       {SystemInfo.deviceModel} | {SystemInfo.graphicsDeviceName} | {SystemInfo.operatingSystem}");
            r.AppendLine($"build        {Application.version} {(Debug.isDebugBuild ? "development" : "release")} | target {Application.targetFrameRate} fps | {Screen.width}x{Screen.height}");
            r.AppendLine($"session      {total} frames over {Time.realtimeSinceStartup - started:0} s, average {sumAll / total:0.00} ms ({1000.0 / (sumAll / total):0.0} fps), worst {worstAll:0.0} ms");
            r.AppendLine($"hitches      {over33} frames over 33 ms, {over50} over 50 ms");
            r.AppendLine($"last {count,4}    average {AverageMs:0.00} ms, 95th percentile {P95Ms:0.00} ms, median {sorted[count / 2]:0.00} ms, best {sorted[0]:0.00} ms");
            if (worstWindowP95 > 0f) r.AppendLine($"windows      worst 95th percentile {worstWindowP95:0.00} ms, best average {bestWindowAvg:0.00} ms");
            r.AppendLine(timingOn ? $"frame timing cpu {CpuMs:0.00} ms, gpu {GpuMs:0.00} ms (FrameTimingManager, last frame)"
                                  : "frame timing not available (enable Frame Timing Stats in the player settings for CPU/GPU split)");
            r.AppendLine(counters ? $"render       {DrawCalls} draw calls, {Batches} batches, {SetPass} set-pass calls, {Triangles / 1000}k triangles (ProfilerRecorder, last frame)"
                                  : "render       counters only in development builds");
            r.AppendLine($"quality      level {QualitySettings.GetQualityLevel()}, overlay \"{Overlay}\"");
            try
            {
                var path = ReportPath;
                File.WriteAllText(path, r.ToString());
                return path;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[NG Perf] could not write perf.txt: " + e.Message);
                return null;
            }
        }
    }
}
