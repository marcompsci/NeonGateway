using System.Collections.Generic;
using System.Runtime.InteropServices;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The Swift version of Neon Getaway saved its progress as JSON Data in NSUserDefaults. The Unity
    /// build has the same bundle ID, so on the iPhone it reads that same store through a tiny native
    /// plugin (Plugins/iOS/NGDefaults.mm) and the player keeps their cash, cars and progress.
    /// In the Editor it falls back to PlayerPrefs.
    ///
    /// The Swift keys are read-only: `Write` refuses them, so the Swift app's save is never touched. The Unity
    /// build writes its own keys ("neon.unity.progress.v1", "neon.unity.settings.v1").
    /// `UseMemory` (the Editor smoke test) keeps everything in a dictionary instead, so tests never touch the
    /// developer's PlayerPrefs.
    ///
    /// Round 8: every Unity key is written through NeonCore.SaveVault - the new save must parse, goes to "key.tmp"
    /// first and is read back, the save it replaces is kept as "key.bak" (the last good save per slot), then it's
    /// swapped in and read back. `Read` repairs a save that doesn't parse from that backup (or a finished temp copy)
    /// and leaves a note in `Recovered` for the game to show. On the iPhone the verify-and-store part runs on the
    /// background worker (NSUserDefaults is thread-safe; the main thread only encodes): writes to the same key are
    /// coalesced, and `Read` of a key with a write still queued returns that newest value. `Flush` waits for the
    /// queue (the app going to the background or quitting).
    /// </summary>
    public static class SaveBridge
    {
        public const string ProgressKey = NeonCore.SaveCodec.SwiftProgressKey;
        public const string SettingsKey = NeonCore.SaveCodec.SwiftSettingsKey;

        public static bool UseMemory;
        public static readonly Dictionary<string, string> Memory = new Dictionary<string, string>();

        static bool IsSwiftKey(string key) => key == ProgressKey || key == SettingsKey
                                              || key.StartsWith(ProgressKey + ".") || key.StartsWith(SettingsKey + ".");

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern string NGDefaultsReadData(string key);
        [DllImport("__Internal")] static extern void NGDefaultsWriteData(string key, string json);
        static string NativeRead(string key) => NGDefaultsReadData(key);
        static void NativeWrite(string key, string json) => NGDefaultsWriteData(key, json);
        /// <summary>NSUserDefaults may be used from any thread; PlayerPrefs may not.</summary>
        static bool NativeThreadSafe => true;
#else
        static string NativeRead(string key) => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
        static void NativeWrite(string key, string json) { PlayerPrefs.SetString(key, json); PlayerPrefs.Save(); }
        static bool NativeThreadSafe => false;
#endif

        /// <summary>The store SaveVault works on: the memory dictionary or the native store (Unity keys only).</summary>
        sealed class Store : IKeyStore
        {
            public string Read(string key)
            {
                if (UseMemory) { lock (Memory) return Memory.TryGetValue(key, out var v) ? v : null; }
                return NativeRead(key);
            }
            public bool Write(string key, string value)
            {
                if (IsSwiftKey(key)) return false;
                if (UseMemory) { lock (Memory) Memory[key] = value; return true; }
                NativeWrite(key, value);
                return true;
            }
        }
        static readonly Store store = new Store();

        /// <summary>Writes go through the background worker (the iPhone; the smoke test can force it on the memory store).</summary>
        public static bool Async = true;
        public static bool ForceAsync;
        static bool UseWorker => ForceAsync || (Async && !UseMemory && NativeThreadSafe && Application.isPlaying);

        static readonly Dictionary<string, string> queued = new Dictionary<string, string>();
        static readonly object gate = new object();

        /// <summary>Saves repaired at load this session ("slot 2 was damaged; the previous save was restored").</summary>
        public static readonly List<string> Recovered = new List<string>();
        public static int Writes { get; private set; }
        public static int Failures { get; private set; }
        public static string LastError { get; private set; }
        static double writeMs;
        public static double AverageWriteMs => Writes > 0 ? writeMs / Writes : 0;

        public static string Read(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (gate) if (queued.TryGetValue(key, out var newest)) return newest;
            try
            {
                if (IsSwiftKey(key)) return store.Read(key);   // the Swift app's save: read as is, never repaired in place
                var text = SaveVault.Load(store, key, Verifier(key), out var result);
                if (result == SaveVault.LoadResult.RecoveredFromBackup || result == SaveVault.LoadResult.RecoveredFromTemp)
                {
                    var note = $"{Describe(key)} was damaged; the {(result == SaveVault.LoadResult.RecoveredFromBackup ? "previous save" : "last finished save")} was restored";
                    lock (Recovered) Recovered.Add(note);
                    Debug.LogWarning("[NG Save] " + note + " (" + key + ")");
                }
                else if (result == SaveVault.LoadResult.Corrupt)
                {
                    var note = $"{Describe(key)} was damaged and had no backup";
                    lock (Recovered) Recovered.Add(note);
                    Debug.LogWarning("[NG Save] " + note + " (" + key + "; kept as " + key + SaveVault.CorruptSuffix + ")");
                }
                return text;
            }
            catch (System.Exception e) { Debug.LogWarning("[NG Save] read failed " + key + ": " + e.Message); return null; }
        }

        /// <summary>Writes a Unity key. Returns false (and writes nothing) for the Swift app's keys.</summary>
        public static bool Write(string key, string json)
        {
            if (string.IsNullOrEmpty(key) || json == null || IsSwiftKey(key)) return false;
            Perf.Note(PerfCause.Save);
            if (UseWorker)
            {
                bool start;
                lock (gate)
                {
                    start = !queued.ContainsKey(key);
                    queued[key] = json;   // a newer save of the same key replaces one still waiting
                }
                if (start) BackgroundWork.Run(() => Drain(key));
                return true;
            }
            return Commit(key, json);
        }

        static void Drain(string key)
        {
            while (true)
            {
                string json;
                lock (gate) if (!queued.TryGetValue(key, out json)) return;
                Commit(key, json);
                lock (gate)
                {
                    // Done unless a newer value arrived meanwhile (Write saw the key queued and didn't start
                    // another drain, so this one commits that too).
                    if (!queued.TryGetValue(key, out var now) || ReferenceEquals(now, json)) { queued.Remove(key); return; }
                }
            }
        }

        static bool Commit(string key, string json)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                bool ok = SaveVault.Commit(store, key, json, Verifier(key), out var error);
                writeMs += clock.Elapsed.TotalMilliseconds;
                Writes++;
                if (!ok)
                {
                    Failures++;
                    LastError = key + ": " + error;
                    Debug.LogWarning("[NG Save] write refused " + key + ": " + error);
                }
                return ok;
            }
            catch (System.Exception e)
            {
                Failures++;
                LastError = key + ": " + e.Message;
                Debug.LogWarning("[NG Save] write failed " + key + ": " + e.Message);
                return false;
            }
        }

        /// <summary>Waits for queued writes to be stored (the app going to the background, quitting, a test).</summary>
        public static bool Flush(int timeoutMs = 2000)
        {
            lock (gate) if (queued.Count == 0) return true;
            return BackgroundWork.Flush(timeoutMs);
        }

        public static int Queued { get { lock (gate) return queued.Count; } }

        static System.Func<string, bool> Verifier(string key) =>
            key.StartsWith("neon.unity.slot") ? SaveVault.IsSlotEnvelope
            : key == SaveCodec.UnityProgressKey || key == SaveCodec.UnitySettingsKey ? SaveVault.IsJsonObject
            : (System.Func<string, bool>)LooksIntact;

        /// <summary>Other keys (records, power, whatever later rounds add): JSON must parse; plain text is taken as is.</summary>
        static bool LooksIntact(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            char c = text[0];
            return c == '{' || c == '[' ? Json.Parse(text) != null : true;
        }

        static string Describe(string key)
        {
            if (key.StartsWith("neon.unity.slot") && key.Length > 15 && char.IsDigit(key[15])) return "Save slot " + key[15];
            if (key == SaveCodec.UnitySettingsKey) return "Your settings";
            if (key == SaveCodec.UnityProgressKey) return "Your progress";
            return "A save";
        }
    }
}
