using System.IO;
using System.Text;
using System.Threading;
using Unity.Profiling;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Round 8: what can happen in a frame that might make it long. Systems bump these through `Perf.Note`.</summary>
    public enum PerfCause
    {
        /// <summary>A garbage collection ran (from GC.CollectionCount, not a Note).</summary>
        GcCollect,
        /// <summary>A pooled body or car was built from nothing (new GameObject tree, meshes, materials).</summary>
        Instantiate,
        /// <summary>A pooled pedestrian body was re-dressed with a new look (clothes/face textures).</summary>
        Reskin,
        /// <summary>Textures created this frame (Texture.nonStreamingTextureCount went up).</summary>
        Texture,
        Material,
        Mesh,
        AudioClip,
        /// <summary>A screen opened or closed (pause, phone, settings, results, a room...): canvases rebuild.</summary>
        UiOpen,
        /// <summary>A save was written (encode + verify + store).</summary>
        Save,
        /// <summary>The camera jumped more than 20 m between frames (a cut: restart, taxi, room, job camera).</summary>
        CameraCut,
        /// <summary>An interior room was built.</summary>
        RoomBuild,
        /// <summary>A frame of the shader warm-up.</summary>
        ShaderWarm,
        /// <summary>An error or exception was logged (CrashGuard).</summary>
        ErrorLogged,
        /// <summary>perf.txt / errors.txt written from the main thread.</summary>
        FileWrite,
        /// <summary>The power manager changed frame rate or render scale.</summary>
        PowerChange,
        /// <summary>A spawn was held back by the per-frame budget (smoothing, not a cost).</summary>
        SpawnDeferred,
        Count,
    }

    /// <summary>
    /// Round 8: cheap counters that systems bump when they do something that could cost a frame. PerfLog diffs them
    /// every frame (no allocation) and, for every frame over 33 ms, keeps what moved in its hitch journal.
    /// `Note` is thread-safe (Interlocked); `Context` is a constant string naming what's on screen.
    /// </summary>
    public static class Perf
    {
        public const int Causes = (int)PerfCause.Count;
        public static readonly int[] Counters = new int[Causes];
        public static readonly string[] Names =
        {
            "gc collection", "built a body/car", "re-dressed a person", "texture created", "material created", "mesh baked",
            "audio clip made", "screen opened/closed", "save written", "camera cut", "room built", "shader warm-up",
            "error logged", "log file written", "power mode change", "spawn deferred",
        };

        /// <summary>What the game is showing: "boot", "title", "street", "phone", "pause", "room"... (constant strings only).</summary>
        public static string Context = "boot";

        public static void Note(PerfCause c, int n = 1) => Interlocked.Add(ref Counters[(int)c], n);
        public static int Get(PerfCause c) => Volatile.Read(ref Counters[(int)c]);
    }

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
    /// Round 8: a hitch journal. Every frame the `Perf` counters are diffed against the previous frame; a frame over
    /// 33 ms records its time, length, the CPU main/render-thread and GPU times (FrameTimingManager reports a frame a
    /// few frames late, so the entry keeps the largest values seen over the next five frames), the screen it happened
    /// on and every counter that moved. perf.txt gets the causes ranked (hitches, total and worst ms per cause, plus
    /// the hitches nothing explained), the screens they happened on, a length histogram, and the last 50 entries.
    /// Still no allocation per frame (the journal is flat arrays made once).
    ///
    /// Self-starting (RuntimeInitializeOnLoadMethod) so no scene or bootstrap wiring is needed; it never runs in the
    /// editor's batch checks unless `Enabled` is set.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public sealed class PerfLog : MonoBehaviour
    {
        public const int Window = 600;
        public const int JournalSize = 50;
        public const float HitchMs = 33.4f;
        static PerfLog instance;
        public static PerfLog Instance => instance;

        /// <summary>The overlay line (refreshed twice a second; empty until the first window has frames).</summary>
        public static string Overlay { get; private set; } = "";
        public static float AverageMs { get; private set; }
        public static float P95Ms { get; private set; }
        public static float CpuMs { get; private set; }
        public static float GpuMs { get; private set; }
        public static float CpuMainMs { get; private set; }
        public static float CpuRenderMs { get; private set; }
        public static long DrawCalls { get; private set; } = -1;
        public static long Batches { get; private set; } = -1;
        public static long SetPass { get; private set; } = -1;
        public static long Triangles { get; private set; } = -1;
        public static int Frames => instance != null ? instance.total : 0;
        /// <summary>Hitches (frames over 33 ms) in the journal so far this session.</summary>
        public static int Hitches => instance != null ? instance.over33 : 0;
        /// <summary>Where the report goes (persistentDataPath/perf.txt).</summary>
        public static string ReportPath => Path.Combine(Application.persistentDataPath, "perf.txt");
        /// <summary>Lets the editor smoke test drive it by hand (Record/Refresh/Write).</summary>
        public static bool Enabled = true;
        /// <summary>Extra report sections (shader prewarm, power, saves, errors) - each appends to the report.</summary>
        public static event System.Action<StringBuilder> Sections;

        readonly float[] frameMs = new float[Window];
        readonly float[] sorted = new float[Window];
        int head, count, total;
        double sumAll;
        float worstAll, refresh, worstWindowP95 = 0f, bestWindowAvg = float.MaxValue;
        int over33, over50, over100, over250;
        readonly FrameTiming[] timings = new FrameTiming[1];
        bool timingOn;
        double sumCpu, sumGpu, sumMain, sumRender; int timingFrames;
        ProfilerRecorder draws, batches, setPass, tris, gcAlloc, mainThread;
        bool counters;
        float started;

        // Round 8: the hitch journal (flat arrays; no allocation per frame).
        readonly int[] prev = new int[Perf.Causes];
        readonly int[] delta = new int[Perf.Causes];
        int prevGc = -1, prevTextures = -1;
        readonly float[] jTime = new float[JournalSize], jMs = new float[JournalSize], jCpu = new float[JournalSize], jGpu = new float[JournalSize],
                         jMain = new float[JournalSize], jRender = new float[JournalSize];
        readonly long[] jAlloc = new long[JournalSize];
        readonly string[] jContext = new string[JournalSize];
        readonly int[] jDelta = new int[JournalSize * Perf.Causes];
        int jHead, jCount, pendingEntry = -1, pendingFrames;
        readonly int[] causeHitches = new int[Perf.Causes];
        readonly double[] causeMs = new double[Perf.Causes];
        readonly float[] causeWorst = new float[Perf.Causes];
        int unexplained; double unexplainedMs; float unexplainedWorst;
        int bootHitches; double bootMs;
        // Hitches by screen: a small fixed table of (constant) context names.
        const int MaxContexts = 24;
        readonly string[] ctxName = new string[MaxContexts];
        readonly int[] ctxHitches = new int[MaxContexts], ctxFrames = new int[MaxContexts];
        readonly double[] ctxMs = new double[MaxContexts];
        int ctxCount;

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
            if (!Application.isEditor)
            {
                // Round 8: bytes allocated in the frame (only some players publish it; unused when not valid).
                gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            }
            for (int i = 0; i < Perf.Causes; i++) prev[i] = Perf.Get((PerfCause)i);
        }

        void OnDestroy()
        {
            if (counters) { draws.Dispose(); batches.Dispose(); setPass.Dispose(); tris.Dispose(); }
            if (gcAlloc.Valid) gcAlloc.Dispose();
            if (mainThread.Valid) mainThread.Dispose();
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
                    CpuMainMs = (float)timings[0].cpuMainThreadFrameTime;
                    CpuRenderMs = (float)timings[0].cpuRenderThreadFrameTime;
                    if (CpuMs > 0f && CpuMs < 1000f) { sumCpu += CpuMs; sumGpu += GpuMs; sumMain += CpuMainMs; sumRender += CpuRenderMs; timingFrames++; }
                }
            }
            if (counters)
            {
                DrawCalls = draws.LastValue; Batches = batches.LastValue; SetPass = setPass.LastValue; Triangles = tris.LastValue;
            }
            // Automatic counters: collections and textures (both are plain getters, no allocation).
            int gc = System.GC.CollectionCount(0);
            if (prevGc >= 0 && gc > prevGc) Perf.Note(PerfCause.GcCollect, gc - prevGc);
            prevGc = gc;
            int tex = (int)Texture.nonStreamingTextureCount;
            if (prevTextures >= 0 && tex > prevTextures) Perf.Note(PerfCause.Texture, tex - prevTextures);
            prevTextures = tex;
            Record(ms, Time.unscaledDeltaTime);
        }

        /// <summary>One frame of `ms` milliseconds (no allocation). `dt` drives the twice-a-second refresh.</summary>
        public void Record(float ms, float dt)
        {
            // Counters that moved since the last frame belong to this frame's time (unscaledDeltaTime is the time
            // from the previous frame's start to this one's: the work the previous frame did after this recorder ran).
            for (int i = 0; i < Perf.Causes; i++)
            {
                int now = Perf.Get((PerfCause)i);
                delta[i] = now - prev[i];
                prev[i] = now;
            }
            if (pendingEntry >= 0)
            {
                // FrameTimingManager reports a frame a few frames late: keep the largest seen for the hitch entry.
                if (CpuMs > jCpu[pendingEntry]) jCpu[pendingEntry] = CpuMs;
                if (GpuMs > jGpu[pendingEntry]) jGpu[pendingEntry] = GpuMs;
                if (CpuMainMs > jMain[pendingEntry]) jMain[pendingEntry] = CpuMainMs;
                if (CpuRenderMs > jRender[pendingEntry]) jRender[pendingEntry] = CpuRenderMs;
                if (--pendingFrames <= 0) pendingEntry = -1;
            }
            if (ms <= 0f || ms > 1000f) return;          // the app coming back from the background isn't a frame
            frameMs[head] = ms;
            head = (head + 1) % Window;
            if (count < Window) count++;
            total++;
            sumAll += ms;
            if (ms > worstAll) worstAll = ms;
            int ctx = ContextIndex(Perf.Context);
            if (ctx >= 0) ctxFrames[ctx]++;
            if (ms > HitchMs)
            {
                over33++;
                if (ms > 50f) over50++;
                if (ms > 100f) over100++;
                if (ms > 250f) over250++;
                Journal(ms, ctx);
            }
            refresh -= dt;
            if (refresh <= 0f) { refresh = 0.5f; Refresh(); }
        }

        void Journal(float ms, int ctx)
        {
            int e = jHead;
            jHead = (jHead + 1) % JournalSize;
            if (jCount < JournalSize) jCount++;
            jTime[e] = Time.realtimeSinceStartup - started;
            jMs[e] = ms;
            jCpu[e] = CpuMs; jGpu[e] = GpuMs; jMain[e] = CpuMainMs; jRender[e] = CpuRenderMs;
            jAlloc[e] = gcAlloc.Valid ? gcAlloc.LastValue : -1;
            jContext[e] = Perf.Context;
            pendingEntry = timingOn ? e : -1;
            pendingFrames = 5;
            bool explained = false;
            for (int i = 0; i < Perf.Causes; i++)
            {
                int d = delta[i];
                jDelta[e * Perf.Causes + i] = d;
                if (d <= 0 || i == (int)PerfCause.SpawnDeferred) continue;
                explained = true;
                causeHitches[i]++;
                causeMs[i] += ms;
                if (ms > causeWorst[i]) causeWorst[i] = ms;
            }
            if (!explained) { unexplained++; unexplainedMs += ms; if (ms > unexplainedWorst) unexplainedWorst = ms; }
            if (ctx >= 0) { ctxHitches[ctx]++; ctxMs[ctx] += ms; }
            if (ReferenceEquals(Perf.Context, "boot")) { bootHitches++; bootMs += ms; }
        }

        /// <summary>The slot for a context name (reference compare first: contexts are constant strings).</summary>
        int ContextIndex(string name)
        {
            if (name == null) return -1;
            for (int i = 0; i < ctxCount; i++) if (ReferenceEquals(ctxName[i], name)) return i;
            for (int i = 0; i < ctxCount; i++) if (ctxName[i] == name) return i;
            if (ctxCount >= MaxContexts) return -1;
            ctxName[ctxCount] = name;
            return ctxCount++;
        }

        /// <summary>The newest journal entry's length and whether `cause` moved in it (for the smoke test).</summary>
        public bool LastHitch(PerfCause cause, out float ms, out int moved)
        {
            ms = 0; moved = 0;
            if (jCount == 0) return false;
            int e = (jHead - 1 + JournalSize) % JournalSize;
            ms = jMs[e];
            moved = jDelta[e * Perf.Causes + (int)cause];
            return true;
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
            if (over33 > 0) sb.Append("  hitches ").Append(over33);
            Overlay = sb.ToString();
        }

        static StringBuilder sb;
        static StringBuilder Builder() { if (sb == null) sb = new StringBuilder(96); sb.Length = 0; return sb; }

        void OnApplicationPause(bool paused) { if (paused) { Write(); CrashGuard.Flush(true); ShaderPrewarm.SaveTrace(); } }
        void OnApplicationQuit() { Write(); CrashGuard.Flush(true); ShaderPrewarm.SaveTrace(); }
        // Round 7: iOS sends focus loss (control centre, a call, the app switcher) before or instead of a pause, and
        // installing a new build kills the running app with no callback at all - so the report is also refreshed once a
        // minute while playing (one small file write; Tools/ios_build.command copies it off the phone after installing).
        // Round 8: the once-a-minute refresh writes the file on the background worker (the text is built here).
        void OnApplicationFocus(bool focus) { if (!focus && !Application.isEditor) Write(); }
        float autosave = 60f;
        int minutes;
        void LateUpdate()
        {
            CrashGuard.Tick(Time.unscaledDeltaTime);   // Round 8: errors.txt, written at most once a second
            if (!Enabled || Application.isEditor) return;
            autosave -= Time.unscaledDeltaTime;
            if (autosave <= 0f)
            {
                autosave = 60f;
                WriteInBackground();
                if (++minutes % 3 == 0) ShaderPrewarm.SaveTrace();   // new pipeline states, every 3 minutes
            }
        }

        /// <summary>Writes the report to persistentDataPath/perf.txt. Returns the path, or null if it couldn't.</summary>
        public string Write()
        {
            var text = Report();
            if (text == null) return null;
            Perf.Note(PerfCause.FileWrite);
            return WriteFile(ReportPath, text) ? ReportPath : null;
        }

        /// <summary>Round 8: the same report, its file written by the background worker (the main thread only builds the text).</summary>
        public void WriteInBackground()
        {
            var text = Report();
            if (text == null) return;
            var path = ReportPath;
            BackgroundWork.Run(() => WriteFile(path, text));
        }

        static bool WriteFile(string path, string text)
        {
            try
            {
                // Temp + replace, so a kill mid-write never leaves half a report.
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, text);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[NG Perf] could not write perf.txt: " + e.Message);
                return false;
            }
        }

        /// <summary>The report text (null before the first frame).</summary>
        public string Report()
        {
            if (total == 0) return null;
            Refresh();
            var r = new StringBuilder(4096);
            r.AppendLine("Neon Getaway performance log");
            r.AppendLine($"written      {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            r.AppendLine($"device       {SystemInfo.deviceModel} | {SystemInfo.graphicsDeviceName} | {SystemInfo.operatingSystem}");
            r.AppendLine($"build        {Application.version} {(Debug.isDebugBuild ? "development" : "release")} | target {Application.targetFrameRate} fps | {Screen.width}x{Screen.height}");
            r.AppendLine($"session      {total} frames over {Time.realtimeSinceStartup - started:0} s, average {sumAll / total:0.00} ms ({1000.0 / (sumAll / total):0.0} fps), worst {worstAll:0.0} ms");
            r.AppendLine($"hitches      {over33} frames over 33 ms, {over50} over 50 ms, {over100} over 100 ms, {over250} over 250 ms ({bootHitches} of them while loading, {bootMs:0} ms)");
            r.AppendLine($"last {count,4}    average {AverageMs:0.00} ms, 95th percentile {P95Ms:0.00} ms, median {sorted[count / 2]:0.00} ms, best {sorted[0]:0.00} ms");
            if (worstWindowP95 > 0f) r.AppendLine($"windows      worst 95th percentile {worstWindowP95:0.00} ms, best average {bestWindowAvg:0.00} ms");
            if (timingOn && timingFrames > 0)
                r.AppendLine($"frame timing session average cpu {sumCpu / timingFrames:0.00} ms (main thread {sumMain / timingFrames:0.00}, render thread {sumRender / timingFrames:0.00}), gpu {sumGpu / timingFrames:0.00} ms over {timingFrames} frames; last frame cpu {CpuMs:0.00} gpu {GpuMs:0.00} (FrameTimingManager)");
            else r.AppendLine(timingOn ? "frame timing on, no frames reported yet"
                                       : "frame timing not available (enable Frame Timing Stats in the player settings for CPU/GPU split)");
            r.AppendLine(counters ? $"render       {DrawCalls} draw calls, {Batches} batches, {SetPass} set-pass calls, {Triangles / 1000}k triangles (ProfilerRecorder, last frame)"
                                  : "render       counters only in development builds");
            r.AppendLine($"memory       managed heap {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / (1024 * 1024)} MB used of {UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() / (1024 * 1024)} MB, total allocated {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024)} MB, gc {(UnityEngine.Scripting.GarbageCollector.isIncremental ? "incremental" : "stop-the-world")}, {System.GC.CollectionCount(0)} collections{(gcAlloc.Valid ? $", {gcAlloc.LastValue} bytes allocated last frame" : "")}");
            r.AppendLine($"quality      level {QualitySettings.GetQualityLevel()}, overlay \"{Overlay}\"");

            // Round 8: the hitch journal.
            r.AppendLine();
            r.AppendLine("Hitch causes (frames over 33 ms; a hitch counts for every cause that moved in it):");
            var order = new int[Perf.Causes];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            System.Array.Sort(order, (a, b) => causeMs[b].CompareTo(causeMs[a]));
            int shown = 0;
            foreach (int i in order)
            {
                if (causeHitches[i] == 0) continue;
                shown++;
                r.AppendLine($"  {Perf.Names[i],-22} {causeHitches[i],5} hitches, {causeMs[i],8:0} ms total, worst {causeWorst[i],6:0.0} ms   (session total {Perf.Get((PerfCause)i)})");
            }
            if (unexplained > 0) r.AppendLine($"  {"nothing counted",-22} {unexplained,5} hitches, {unexplainedMs,8:0} ms total, worst {unexplainedWorst,6:0.0} ms   (shader/PSO compile, OS, GPU or uncounted work)");
            if (shown == 0 && unexplained == 0) r.AppendLine("  none");
            if (Perf.Get(PerfCause.SpawnDeferred) > 0) r.AppendLine($"  (spawn budget held back {Perf.Get(PerfCause.SpawnDeferred)} spawns to later frames)");
            r.AppendLine("Hitches by screen:");
            for (int i = 0; i < ctxCount; i++)
                r.AppendLine($"  {ctxName[i],-10} {ctxHitches[i],5} hitches in {ctxFrames[i],8} frames ({(ctxFrames[i] > 0 ? 100.0 * ctxHitches[i] / ctxFrames[i] : 0):0.00}%), {ctxMs[i]:0} ms");

            try { Sections?.Invoke(r); }
            catch (System.Exception e) { r.AppendLine("(a report section failed: " + e.Message + ")"); }

            r.AppendLine();
            r.AppendLine($"Last {jCount} hitches (newest first; t = seconds since launch; cpu/gpu from FrameTimingManager when on):");
            for (int k = 0; k < jCount; k++)
            {
                int e = (jHead - 1 - k + JournalSize * 2) % JournalSize;
                r.Append($"  t {jTime[e],7:0.0}  {jMs[e],6:0.0} ms  {jContext[e] ?? "?",-8}");
                if (timingOn) r.Append($" cpu {jCpu[e],5:0.0} (main {jMain[e],5:0.0} render {jRender[e],5:0.0}) gpu {jGpu[e],5:0.0}");
                if (jAlloc[e] >= 0) r.Append($" alloc {jAlloc[e] / 1024}k");
                bool any = false;
                for (int i = 0; i < Perf.Causes; i++)
                {
                    int d = jDelta[e * Perf.Causes + i];
                    if (d <= 0) continue;
                    r.Append(any ? ", " : "  | ").Append(Perf.Names[i]);
                    if (d > 1) r.Append(" x").Append(d);
                    any = true;
                }
                if (!any) r.Append("  | nothing counted");
                r.AppendLine();
            }
            return r.ToString();
        }
    }
}
