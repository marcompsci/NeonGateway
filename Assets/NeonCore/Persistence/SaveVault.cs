using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A key-value store (NSUserDefaults on the iPhone, PlayerPrefs in the Editor, a dictionary in tests).</summary>
    public interface IKeyStore
    {
        string Read(string key);
        bool Write(string key, string value);
    }

    /// <summary>
    /// Round 8: saves that can't be half-written or silently lost. `Commit` writes a save the safe way:
    ///   1. the new text must parse (a save that wouldn't load is refused and the old one kept),
    ///   2. it's written to "key.tmp" and read back (the store really holds it),
    ///   3. the save it replaces, if it parses, becomes "key.bak" (the last good save, one per key/slot),
    ///   4. it's written to "key" and read back, then "key.tmp" is emptied.
    /// `Load` reads it back the same careful way: a save that doesn't parse is kept aside as "key.corrupt" and the
    /// backup (or a finished temp copy) is restored in its place, with `Recovered` saying so. An empty value is a
    /// deliberate "no save" (a deleted slot) and clears the backup too, so a deleted game never comes back.
    /// Pure C#: the same code runs in the game and in the cloud test runner.
    /// </summary>
    public static class SaveVault
    {
        public const string TempSuffix = ".tmp", BackupSuffix = ".bak", CorruptSuffix = ".corrupt";

        public enum LoadResult { Empty, Ok, RecoveredFromBackup, RecoveredFromTemp, Corrupt }

        /// <summary>The value each key held after its last verified write or read, so an unchanged save isn't parsed again.</summary>
        static readonly Dictionary<string, string> lastGood = new Dictionary<string, string>();
        static readonly object gate = new object();

        public static int Commits { get; private set; }
        public static int Refused { get; private set; }
        public static int Recoveries { get; private set; }

        /// <summary>True when `text` is a JSON object (every Unity save and settings blob is one).</summary>
        public static bool IsJsonObject(string text) => Json.ParseObject(text) != null;

        /// <summary>A save slot: a JSON object whose "progress" is itself a JSON object.</summary>
        public static bool IsSlotEnvelope(string text)
        {
            var d = Json.ParseObject(text);
            if (d == null) return false;
            var progress = d.Str("progress");
            return !string.IsNullOrEmpty(progress) && Json.ParseObject(progress) != null;
        }

        /// <summary>Writes `value` to `key` atomically (see the class notes). False, with `error`, if nothing was replaced.</summary>
        public static bool Commit(IKeyStore store, string key, string value, Func<string, bool> verify, out string error)
        {
            error = null;
            if (store == null || string.IsNullOrEmpty(key) || value == null) { error = "nothing to save"; return false; }
            verify ??= IsJsonObject;
            if (value.Length == 0)
            {
                // A deliberate clear (a deleted slot): no backup of it either.
                bool ok = store.Write(key, "");
                store.Write(key + BackupSuffix, "");
                store.Write(key + TempSuffix, "");
                lock (gate) lastGood.Remove(key);
                if (!ok) error = "the store refused the write";
                return ok;
            }
            if (!Safe(verify, value)) { Refused++; error = "the new save doesn't parse; the previous save was kept"; return false; }
            if (!store.Write(key + TempSuffix, value) || store.Read(key + TempSuffix) != value)
            {
                error = "the temporary copy didn't read back";
                return false;
            }
            var current = store.Read(key);
            if (!string.IsNullOrEmpty(current) && current != value)
            {
                bool known;
                lock (gate) known = lastGood.TryGetValue(key, out var good) && good == current;
                if (known || Safe(verify, current)) store.Write(key + BackupSuffix, current);
            }
            if (!store.Write(key, value) || store.Read(key) != value)
            {
                // The temp copy still holds the new save; Load finds it if the main key is now broken.
                error = "the save didn't read back";
                return false;
            }
            store.Write(key + TempSuffix, "");
            lock (gate) lastGood[key] = value;
            Commits++;
            return true;
        }

        /// <summary>Reads `key`, repairing it from the backup or a finished temp copy if it doesn't parse.</summary>
        public static string Load(IKeyStore store, string key, Func<string, bool> verify, out LoadResult result)
        {
            result = LoadResult.Empty;
            if (store == null || string.IsNullOrEmpty(key)) return null;
            verify ??= IsJsonObject;
            var main = store.Read(key);
            if (string.IsNullOrEmpty(main))
            {
                // Never written, deliberately cleared - or killed between the temp write and the swap on a first save.
                var tmp = store.Read(key + TempSuffix);
                if (!string.IsNullOrEmpty(tmp) && Safe(verify, tmp) && string.IsNullOrEmpty(store.Read(key + BackupSuffix)) && main == null)
                {
                    store.Write(key, tmp);
                    store.Write(key + TempSuffix, "");
                    lock (gate) lastGood[key] = tmp;
                    Recoveries++;
                    result = LoadResult.RecoveredFromTemp;
                    return tmp;
                }
                return main;
            }
            bool known;
            lock (gate) known = lastGood.TryGetValue(key, out var good) && good == main;
            if (known || Safe(verify, main))
            {
                lock (gate) lastGood[key] = main;
                result = LoadResult.Ok;
                return main;
            }
            // Damaged: keep it aside for a look later, then fall back to the newest copy that parses.
            store.Write(key + CorruptSuffix, main);
            var temp = store.Read(key + TempSuffix);
            var backup = store.Read(key + BackupSuffix);
            string use = null;
            if (!string.IsNullOrEmpty(temp) && Safe(verify, temp)) { use = temp; result = LoadResult.RecoveredFromTemp; }
            else if (!string.IsNullOrEmpty(backup) && Safe(verify, backup)) { use = backup; result = LoadResult.RecoveredFromBackup; }
            if (use == null) { result = LoadResult.Corrupt; return null; }
            store.Write(key, use);
            store.Write(key + TempSuffix, "");
            lock (gate) lastGood[key] = use;
            Recoveries++;
            return use;
        }

        static bool Safe(Func<string, bool> verify, string text)
        {
            try { return verify(text); }
            catch (Exception) { return false; }
        }

        /// <summary>Tests: forget what was verified.</summary>
        public static void ResetForTest() { lock (gate) lastGood.Clear(); Commits = Refused = Recoveries = 0; }
    }

    /// <summary>A store in a dictionary (tests, and the Editor smoke test). `FailWrites` simulates a full disk.</summary>
    public sealed class MemoryKeyStore : IKeyStore
    {
        public readonly Dictionary<string, string> Data;
        public bool FailWrites;
        readonly object gate = new object();
        public MemoryKeyStore(Dictionary<string, string> data = null) { Data = data ?? new Dictionary<string, string>(); }
        public string Read(string key) { lock (gate) return Data.TryGetValue(key, out var v) ? v : null; }
        public bool Write(string key, string value)
        {
            if (FailWrites) return false;
            lock (gate) Data[key] = value;
            return true;
        }
    }
}
