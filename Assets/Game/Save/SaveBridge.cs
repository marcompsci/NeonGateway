using System.Runtime.InteropServices;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The Swift version of Neon Getaway saved its progress as JSON Data in NSUserDefaults. The Unity
    /// build has the same bundle ID, so on the iPhone it reads that same store through a tiny native
    /// plugin (Plugins/iOS/NGDefaults.mm) and the player keeps their cash, cars and progress.
    /// In the Editor it falls back to PlayerPrefs.
    /// </summary>
    public static class SaveBridge
    {
        public const string ProgressKey = "neon.progress.v1";
        public const string SettingsKey = "neon.settings.v1";

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern string NGDefaultsReadData(string key);
        [DllImport("__Internal")] static extern void NGDefaultsWriteData(string key, string json);
        public static string Read(string key) => NGDefaultsReadData(key);
        public static void Write(string key, string json) => NGDefaultsWriteData(key, json);
#else
        public static string Read(string key) => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
        public static void Write(string key, string json) { PlayerPrefs.SetString(key, json); PlayerPrefs.Save(); }
#endif
    }
}
