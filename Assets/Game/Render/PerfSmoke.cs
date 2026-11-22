#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 part of the Editor smoke test (FeatureSmoke calls Run): the shader warm-up ran at boot, the hitch
    /// journal records a forced spike with its cause and allocates nothing per frame, the crash guard captures a test
    /// exception into its log (then clears it), an atomic save survives a corrupted copy (and the background save path
    /// returns the newest value), and battery saver caps the frame rate and comes back off. One "[NG Smoke] ... ok"
    /// line each; any failure throws. Editor only (nothing written outside Logs/).
    /// </summary>
    public static class PerfSmoke
    {
        static void Need(bool ok, string what) { if (!ok) throw new Exception(what); }

        public static void Run(Bootstrap game, float dt)
        {
            // 1. The warm-up ran during the boot (rooms, spares and boats built first).
            Need(ShaderPrewarm.Ran, "shader prewarm didn't run");
            Need(ShaderPrewarm.Materials > 0 && ShaderPrewarm.Draws >= ShaderPrewarm.Materials, $"prewarm drew {ShaderPrewarm.Draws} for {ShaderPrewarm.Materials} materials");
            Debug.Log($"[NG Smoke] prewarm ok: {ShaderPrewarm.Materials} distinct materials drawn ({ShaderPrewarm.Draws} draws), {ShaderPrewarm.SvcVariants} collection variants, {ShaderPrewarm.Ms:0} ms; spawn budget built {FrameBudget.Built} ({FrameBudget.BuiltAhead} ahead), deferred {FrameBudget.Deferred}");

            // 2. The hitch journal: a forced 120 ms frame with a save in it.
            var host = new GameObject("PerfSmoke");
            try
            {
                var p = PerfLog.CreateForTest(host.transform);
                for (int i = 0; i < 700; i++) p.Record(16f + (i % 5) * 0.2f, 1f / 60f);   // warm-up: builders made once
                Perf.Note(PerfCause.Save);
                Perf.Note(PerfCause.Reskin, 2);
                p.Record(120f, 1f / 60f);
                Need(p.LastHitch(PerfCause.Save, out float ms, out int moved) && moved == 1 && Mathf.Abs(ms - 120f) < 0.01f, $"spike not journalled (ms {ms}, save moved {moved})");
                Need(p.LastHitch(PerfCause.Reskin, out _, out int reskins) && reskins == 2, "reskin count not journalled");
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 600; i++)
                {
                    if (i % 50 == 0) Perf.Note(PerfCause.Texture);
                    p.Record(i % 97 == 0 ? 48f : 16.6f, 0f);   // hitches included
                }
                long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
                Need(alloc == 0, $"the journal allocated {alloc} bytes over 600 frames");
                var report = p.Report();
                Need(report.Contains("Hitch causes") && report.Contains("save written") && report.Contains("Last ") && report.Contains("Shader prewarm:")
                     && report.Contains("Power:") && report.Contains("Saves:"), "report sections missing");
                Debug.Log($"[NG Smoke] hitch journal ok: 120 ms spike recorded with its save and 2 re-dresses, {PerfLog.Hitches} hitches, 0 bytes over 600 frames, report {report.Length} chars");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }

            // 3. The crash guard: a thrown-and-caught test exception, a repeat, and a logged error through the hook.
            Directory.CreateDirectory("Logs");
            CrashGuard.LogPath = Path.GetFullPath("Logs/smoke_errors.txt");
            CrashGuard.Clear();
            try
            {
                int captured = CrashGuard.Captured;
                for (int i = 0; i < 2; i++)
                {
                    try { throw new InvalidOperationException("perf smoke test failure " + 42); }
                    catch (InvalidOperationException e) { CrashGuard.Capture(e.GetType().Name + ": " + e.Message, e.StackTrace, LogType.Exception); }
                }
                CrashGuard.Install();
                Debug.LogError("perf smoke: a deliberate test error for the crash guard (expected)");
                CrashGuard.Uninstall();
                CrashGuard.Flush(true);
                var text = File.Exists(CrashGuard.Path) ? File.ReadAllText(CrashGuard.Path) : "";
                Need(text.Contains("perf smoke test failure 42") && text.Contains("(x2)"), "error log missing the test entry or its repeat count");
                Need(text.Contains("deliberate test error"), "the log hook didn't capture an error");
                Need(CrashGuard.Captured - captured == 3, $"captured {CrashGuard.Captured - captured}, wanted 3");
                Need(CrashGuard.AboutText().Contains("perf smoke test failure 42"), "Settings > About doesn't show it");
                CrashGuard.Clear();
                Need(!File.Exists(CrashGuard.Path) && CrashGuard.Recent == 0, "clear left entries");
                Debug.Log($"[NG Smoke] crash guard ok: test failure caught (x2) and a logged error, written to {Path.GetFileName(CrashGuard.Path)}, shown in About, cleared");
            }
            finally { CrashGuard.Uninstall(); CrashGuard.LogPath = null; }

            // 4. Atomic save: two saves, the newest damaged on "disk", recovered from the backup.
            const string key = "neon.unity.slot9.v1";
            string Env(int credits) => SaveSlots.Encode(SaveSlots.Make(new PlayerProgress { Credits = credits }, SaveCodec.Encode(new PlayerProgress { Credits = credits }), "Smoke", new SlotState(), DateTime.Now));
            try
            {
                var a = Env(111);
                var b = Env(222);
                Need(SaveBridge.Write(key, a) && SaveBridge.Write(key, b), "atomic writes failed");
                Need(SaveBridge.Memory[key + SaveVault.BackupSuffix] == a, "no last-good backup kept");
                Need(!SaveBridge.Write(key, b.Substring(0, b.Length / 2)) && SaveBridge.Memory[key] == b, "a broken save replaced a good one");
                SaveBridge.Memory[key] = b.Substring(0, b.Length - 9);   // the disk mangles it
                SaveVault.ResetForTest();
                lock (SaveBridge.Recovered) SaveBridge.Recovered.Clear();
                var back = SaveBridge.Read(key);
                Need(back == a && SaveSlots.Decode(back).Credits == 111, "not recovered from the backup");
                Need(SaveBridge.Recovered.Count == 1 && SaveBridge.Recovered[0].Contains("previous save was restored"), "no recovery message");
                Need(SaveBridge.Memory.ContainsKey(key + SaveVault.CorruptSuffix), "damaged copy not kept aside");
                // The background path (as on the phone): reads see the queued value, Flush stores it.
                SaveBridge.ForceAsync = true;
                var c = Env(333);
                SaveBridge.Write(key, c);
                Need(SaveBridge.Read(key) == c, "a queued save wasn't what a read returned");
                Need(SaveBridge.Flush(3000) && SaveBridge.Queued == 0 && SaveBridge.Memory[key] == c, "the background save didn't land");
                SaveBridge.ForceAsync = false;
                // The game's own save keeps a backup of the slot.
                game.Session.Save();
                for (int i = 0; i < 5; i++) game.Tick(dt);
                game.Session.Save();
                var slotKey = SaveSlots.Key(game.Session.Ux.ActiveSlot);
                Need(SaveBridge.Memory.TryGetValue(slotKey + SaveVault.BackupSuffix, out var bak) && SaveVault.IsSlotEnvelope(bak), "the game's slot has no backup");
                Debug.Log($"[NG Smoke] atomic save ok: backup kept, broken write refused, damaged save restored (\"{SaveBridge.Recovered[0]}\"), background write landed, slot {game.Session.Ux.ActiveSlot} backed up");
            }
            finally
            {
                SaveBridge.ForceAsync = false;
                foreach (var suffix in new[] { "", SaveVault.TempSuffix, SaveVault.BackupSuffix, SaveVault.CorruptSuffix }) SaveBridge.Memory.Remove(key + suffix);
                lock (SaveBridge.Recovered) SaveBridge.Recovered.Clear();
            }

            // 5. Battery saver: 30 fps and fewer people while on, the player's own choice back when off.
            int chosen = game.Session.Settings.FrameRate;
            PowerMode.SetBatterySaver(true);
            for (int i = 0; i < 3; i++) game.Tick(dt);
            Need(Application.targetFrameRate == Mathf.Min(30, chosen) && PowerMode.CrowdScale < 1f && PowerMode.RenderScale < 1f, $"battery saver on: {Application.targetFrameRate} fps, people x{PowerMode.CrowdScale}");
            Need(SaveVault.IsJsonObject(SaveBridge.Read(PowerMode.Key)) && SaveBridge.Read(PowerMode.Key).Contains("true"), "battery saver not saved");
            PowerMode.SetBatterySaver(false);
            for (int i = 0; i < 3; i++) game.Tick(dt);
            Need(Application.targetFrameRate == chosen && PowerMode.CrowdScale == 1f, $"battery saver off: {Application.targetFrameRate} fps");
            Debug.Log($"[NG Smoke] battery saver ok: on = {Mathf.Min(30, chosen)} fps, render x0.8, people x0.65; off = {chosen} fps; thermal {(PowerMode.Thermal < 0 ? "not reported here" : PowerMode.StateNames[PowerMode.Thermal])}");
        }
    }
}
#endif
