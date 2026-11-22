using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8: catches what goes wrong on the phone so Omari can read it. Every error, assert and exception Unity logs
    /// (from any thread, through Application.logMessageReceivedThreaded) plus unhandled exceptions on other threads go
    /// into a rolling in-app log at Application.persistentDataPath/errors.txt (the app's Documents folder on iOS).
    /// The same message repeating is counted, not written again (a per-frame error can't flood the file); the file is
    /// capped at 64 KB (the oldest half is dropped). Settings > About shows the newest entries. Nothing is ever sent
    /// anywhere: Tools/ios_build.command copies the file to Logs/ios/errors.txt over the USB cable after an install.
    ///
    /// Capture only queues (thread-safe, cheap); the main thread writes the queue to the file at most once a second,
    /// through BackgroundWork so the frame doesn't wait on the disk.
    /// </summary>
    public static class CrashGuard
    {
        public const int MaxBytes = 64 * 1024;
        const int MaxPending = 64, MaxTraceLines = 8;

        public struct Entry { public string Time, Kind, Message, Trace; public int Repeats; }

        static readonly object gate = new object();
        static readonly List<Entry> pending = new List<Entry>();
        static readonly List<Entry> recent = new List<Entry>();   // the newest 30, for Settings > About
        static string lastKey;
        static int lastIndex = -1;
        static bool hooked, runtimeHooked;
        static float flushTimer;

        /// <summary>Errors and exceptions captured this session (repeats included).</summary>
        public static int Captured { get; private set; }
        public static int Dropped { get; private set; }
        /// <summary>The log file. The smoke test points it somewhere harmless.</summary>
        public static string LogPath = null;
        public static string Path => LogPath ?? (defaultPath ??= System.IO.Path.Combine(Application.persistentDataPath, "errors.txt"));
        static string defaultPath;   // worked out on the main thread (Install), usable from any thread after

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!Application.isPlaying || Application.isBatchMode) return;
            Install();
        }

        /// <summary>Hooks Unity's log and the runtime's unhandled-exception events (once).</summary>
        public static void Install()
        {
            if (hooked) return;
            hooked = true;
            try { _ = Path; } catch (Exception) { }
            Application.logMessageReceivedThreaded += OnLog;
            if (runtimeHooked) return;   // the runtime's events stay hooked for the app's life
            runtimeHooked = true;
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                Capture("Unhandled: " + (ex != null ? ex.GetType().Name + ": " + ex.Message : "unknown"), ex?.StackTrace, LogType.Exception);
                Flush(true);
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                Capture("Unobserved task: " + e.Exception?.GetBaseException().Message, e.Exception?.StackTrace, LogType.Exception);
                e.SetObserved();
            };
            Application.quitting += () => Flush(true);
        }

        public static void Uninstall()
        {
            if (!hooked) return;
            Application.logMessageReceivedThreaded -= OnLog;
            hooked = false;
        }

        static void OnLog(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Capture(message, trace, type);
        }

        /// <summary>Queues one entry (any thread). The same message as the last one only bumps its repeat count.</summary>
        public static void Capture(string message, string trace, LogType type)
        {
            message = message ?? "";
            lock (gate)
            {
                Captured++;
                Perf.Note(PerfCause.ErrorLogged);
                string key = type + "|" + message;
                if (key == lastKey && lastIndex >= 0 && lastIndex < pending.Count)
                {
                    var e = pending[lastIndex];
                    e.Repeats++;
                    pending[lastIndex] = e;
                    return;
                }
                if (pending.Count >= MaxPending) { Dropped++; return; }
                var entry = new Entry
                {
                    Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    Kind = type.ToString(),
                    Message = message.Length > 600 ? message.Substring(0, 600) + "..." : message,
                    Trace = Trim(trace),
                    Repeats = 1,
                };
                pending.Add(entry);
                lastKey = key;
                lastIndex = pending.Count - 1;
                recent.Add(entry);
                if (recent.Count > 30) recent.RemoveAt(0);
            }
        }

        static string Trim(string trace)
        {
            if (string.IsNullOrEmpty(trace)) return "";
            var lines = trace.Split('\n');
            var sb = new StringBuilder();
            for (int i = 0, n = 0; i < lines.Length && n < MaxTraceLines; i++)
            {
                var l = lines[i].Trim();
                if (l.Length == 0) continue;
                sb.Append("    ").Append(l.Length > 200 ? l.Substring(0, 200) : l).Append('\n');
                n++;
            }
            return sb.ToString();
        }

        /// <summary>Main thread, every frame: writes what's queued at most once a second (on the background worker).</summary>
        public static void Tick(float dt)
        {
            flushTimer -= dt;
            if (flushTimer > 0f) return;
            flushTimer = 1f;
            lock (gate) if (pending.Count == 0) return;
            Flush(false);
        }

        /// <summary>Appends the queue to the file. `now` writes on the calling thread (quitting, a crash, the smoke test).</summary>
        public static void Flush(bool now)
        {
            string text;
            lock (gate)
            {
                if (pending.Count == 0) return;
                var sb = new StringBuilder(512);
                foreach (var e in pending)
                {
                    sb.Append(e.Time).Append("  [").Append(e.Kind).Append("] ").Append(e.Message);
                    if (e.Repeats > 1) sb.Append("   (x").Append(e.Repeats).Append(')');
                    sb.Append('\n');
                    if (!string.IsNullOrEmpty(e.Trace)) sb.Append(e.Trace);
                }
                if (Dropped > 0) { sb.Append("(").Append(Dropped).Append(" more dropped: too many at once)\n"); Dropped = 0; }
                pending.Clear();
                lastKey = null;
                lastIndex = -1;
                text = sb.ToString();
            }
            string path;
            try { path = Path; } catch (Exception) { return; }   // persistentDataPath off the main thread can fail
            if (now) Append(path, text);
            else BackgroundWork.Run(() => Append(path, text));
        }

        static void Append(string path, string text)
        {
            // Never log from here (an error writing the error log would loop back into Capture).
            try
            {
                var header = File.Exists(path) ? "" : "Neon Getaway error log (stays on this device; newest at the bottom)\n";
                File.AppendAllText(path, header + text);
                var info = new FileInfo(path);
                if (info.Length > MaxBytes)
                {
                    // Keep the newest half, from a line start.
                    var all = File.ReadAllText(path);
                    int cut = all.Length - MaxBytes / 2;
                    int nl = all.IndexOf('\n', Math.Max(0, cut));
                    var kept = "Neon Getaway error log (older entries trimmed)\n" + (nl >= 0 ? all.Substring(nl + 1) : "");
                    File.WriteAllText(path + ".tmp", kept);
                    File.Delete(path);
                    File.Move(path + ".tmp", path);
                }
            }
            catch (Exception) { }
        }

        /// <summary>For Settings > About: the newest entries (newest first), or a line saying there are none.</summary>
        public static string AboutText(int max = 8)
        {
            var sb = new StringBuilder();
            List<Entry> copy;
            lock (gate) copy = new List<Entry>(recent);
            string file = null;
            if (copy.Count == 0)
            {
                // Nothing this session: show the tail of the file from earlier sessions.
                try
                {
                    if (File.Exists(Path))
                    {
                        var lines = File.ReadAllLines(Path);
                        var heads = new List<string>();
                        for (int i = lines.Length - 1; i >= 0 && heads.Count < max; i--)
                            if (lines[i].Length > 0 && !lines[i].StartsWith(" ") && !lines[i].StartsWith("Neon Getaway error log")) heads.Add(lines[i]);
                        if (heads.Count > 0) file = string.Join("\n", heads);
                    }
                }
                catch (Exception) { }
            }
            if (copy.Count == 0 && file == null) return "Error log: nothing has gone wrong. (Kept on this phone only, in the app's errors.txt.)";
            sb.Append("Error log (kept on this phone only, in the app's errors.txt; newest first):\n");
            if (copy.Count > 0)
            {
                for (int i = copy.Count - 1, n = 0; i >= 0 && n < max; i--, n++)
                {
                    var e = copy[i];
                    var msg = e.Message.Length > 160 ? e.Message.Substring(0, 160) + "..." : e.Message;
                    sb.Append(e.Time.Substring(11)).Append(" ").Append(e.Kind).Append(": ").Append(msg);
                    if (e.Repeats > 1) sb.Append(" (x").Append(e.Repeats).Append(')');
                    sb.Append('\n');
                }
            }
            else sb.Append("From earlier sessions:\n").Append(file);
            return sb.ToString().TrimEnd();
        }

        /// <summary>Forgets this session's entries and deletes the file (Settings > About "Clear", and the smoke test).</summary>
        public static void Clear()
        {
            lock (gate) { pending.Clear(); recent.Clear(); lastKey = null; lastIndex = -1; Dropped = 0; }
            try { if (File.Exists(Path)) File.Delete(Path); } catch (Exception) { }
        }

        public static int Recent { get { lock (gate) return recent.Count; } }
    }
}
