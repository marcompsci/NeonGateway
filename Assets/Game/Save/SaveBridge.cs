using System.Collections.Generic;
using System.Runtime.InteropServices;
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
    /// </summary>
    public static class SaveBridge
    {
        public const string ProgressKey = NeonCore.SaveCodec.SwiftProgressKey;
        public const string SettingsKey = NeonCore.SaveCodec.SwiftSettingsKey;

        public static bool UseMemory;
        public static readonly Dictionary<string, string> Memory = new Dictionary<string, string>();

        static bool IsSwiftKey(string key) => key == ProgressKey || key == SettingsKey;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern string NGDefaultsReadData(string key);
        [DllImport("__Internal")] static extern void NGDefaultsWriteData(string key, string json);
        static string NativeRead(string key) => NGDefaultsReadData(key);
        static void NativeWrite(string key, string json) => NGDefaultsWriteData(key, json);
#else
        static string NativeRead(string key) => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
        static void NativeWrite(string key, string json) { PlayerPrefs.SetString(key, json); PlayerPrefs.Save(); }
#endif

        public static string Read(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (UseMemory) return Memory.TryGetValue(key, out var v) ? v : null;
            try { return NativeRead(key); }
            catch (System.Exception e) { Debug.LogWarning("[NG Save] read failed " + key + ": " + e.Message); return null; }
        }

        /// <summary>Writes a Unity key. Returns false (and writes nothing) for the Swift app's keys.</summary>
        public static bool Write(string key, string json)
        {
            if (string.IsNullOrEmpty(key) || json == null || IsSwiftKey(key)) return false;
            if (UseMemory) { Memory[key] = json; return true; }
            try { NativeWrite(key, json); return true; }
            catch (System.Exception e) { Debug.LogWarning("[NG Save] write failed " + key + ": " + e.Message); return false; }
        }
    }
}
