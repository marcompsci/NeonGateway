using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 (phase 29): Game Center on the iPhone, through Plugins/iOS/NGGameCenter.mm (GameKit). Every call returns
    /// at once; GameKit's answers come back as UnitySendMessage calls to the "NGGameCenter" object (GameCenterRunner),
    /// which hands them to Receive*. Game Center is switched on per build: the iOS post-process writes NGGameCenter =
    /// YES into Info.plist only when the Game Center entitlement is added (Logs/enable_game_center on the Mac), and
    /// the plugin reports "not available" otherwise, so a build without the capability never shows a sign-in screen.
    /// </summary>
    public sealed class NativeGameCenter : IGameCenter
    {
        public const string Receiver = "NGGameCenter";

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int NGGCAvailable();
        [DllImport("__Internal")] static extern void NGGCAuthenticate(string receiver, int mayPrompt);
        [DllImport("__Internal")] static extern void NGGCSubmitScore(string leaderboardId, long value);
        [DllImport("__Internal")] static extern void NGGCReportAchievement(string achievementId, double percent, int banner);
        [DllImport("__Internal")] static extern void NGGCShow(int view, string leaderboardId);
        [DllImport("__Internal")] static extern void NGGCLoadLocalRank(string leaderboardId);
        public static bool Supported => true;
#else
        static int NGGCAvailable() => 0;
        static void NGGCAuthenticate(string receiver, int mayPrompt) { }
        static void NGGCSubmitScore(string leaderboardId, long value) { }
        static void NGGCReportAchievement(string achievementId, double percent, int banner) { }
        static void NGGCShow(int view, string leaderboardId) { }
        static void NGGCLoadLocalRank(string leaderboardId) { }
        public static bool Supported => false;
#endif

        bool available, checkedAvailable;
        public bool Available
        {
            get
            {
                if (!checkedAvailable) { checkedAvailable = true; try { available = NGGCAvailable() != 0; } catch (Exception) { available = false; } }
                return available;
            }
        }

        public bool SignedIn { get; private set; }
        public string Alias { get; private set; }

        public event Action<bool, string> AuthChanged;
        public event Action<string, bool> ScoreDone, AchievementDone;
        public event Action Closed;
        public event Action<string, long, long, long> RankLoaded;

        public void Authenticate(bool mayPrompt) { if (Available) NGGCAuthenticate(Receiver, mayPrompt ? 1 : 0); }
        public void SubmitScore(string id, long value) { if (SignedIn) NGGCSubmitScore(id, value); else ScoreDone?.Invoke(id, false); }
        public void ReportAchievement(string id, double percent, bool banner) { if (SignedIn) NGGCReportAchievement(id, percent, banner ? 1 : 0); else AchievementDone?.Invoke(id, false); }
        public void Show(GameCenterView view, string leaderboardId) { if (Available) NGGCShow((int)view, leaderboardId ?? ""); }
        public void LoadLocalRank(string id) { if (SignedIn && !string.IsNullOrEmpty(id)) NGGCLoadLocalRank(id); else RankLoaded?.Invoke(id, 0, 0, 0); }

        // MARK: Answers from the plugin ("1\talias", "0\treason"; "id\t1" / "id\t0")

        public void ReceiveAuth(string msg)
        {
            Split(msg, out var a, out var b);
            SignedIn = a == "1";
            Alias = SignedIn ? b : null;
            AuthChanged?.Invoke(SignedIn, b);
        }

        public void ReceiveScore(string msg) { Split(msg, out var id, out var ok); ScoreDone?.Invoke(id, ok == "1"); }
        public void ReceiveAchievement(string msg) { Split(msg, out var id, out var ok); AchievementDone?.Invoke(id, ok == "1"); }
        public void ReceiveClosed() => Closed?.Invoke();

        /// <summary>Round 10: "id\trank\ttotal\tscore" (rank 0 = not ranked or failed).</summary>
        public void ReceiveRank(string msg)
        {
            var f = (msg ?? "").Split('\t');
            if (f.Length < 4) return;
            long.TryParse(f[1], out var rank); long.TryParse(f[2], out var total); long.TryParse(f[3], out var score);
            RankLoaded?.Invoke(f[0], Math.Max(0, rank), Math.Max(0, total), score);
        }

        static void Split(string msg, out string a, out string b)
        {
            msg ??= "";
            int t = msg.IndexOf('\t');
            a = t < 0 ? msg : msg.Substring(0, t);
            b = t < 0 ? "" : msg.Substring(t + 1);
        }
    }

    /// <summary>
    /// Drives Game Center on the device: made before the first scene, kept across scenes, named "NGGameCenter" so the
    /// plugin's UnitySendMessage calls find it. It points the service at the live save, asks GameKit who the player
    /// is a few seconds after the game has booted (once per launch), and ticks the sync. In the Editor it stays on
    /// the mock (not available) and does nothing.
    /// </summary>
    public sealed class GameCenterRunner : MonoBehaviour
    {
        static NativeGameCenter native;
        float bootSeen = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (!NativeGameCenter.Supported || Application.isBatchMode) return;
            var go = new GameObject(NativeGameCenter.Receiver);
            DontDestroyOnLoad(go);
            go.AddComponent<GameCenterRunner>();
            native = new NativeGameCenter();
            GameCenterService.Use(native);
            GameCenterService.Progress = () => Bootstrap.Instance != null ? Bootstrap.Instance.Session?.Progress : null;
        }

        void Update()
        {
            var game = Bootstrap.Instance;
            if (game == null || game.Session == null) return;
            float now = Time.realtimeSinceStartup;
            if (bootSeen < 0) bootSeen = now;
            // A few seconds after boot, so Apple's sign-in screen never lands on the loading screen.
            if (!GameCenterService.LaunchAuthAsked && now - bootSeen > 3f) GameCenterService.AuthenticateOnce();
            GameCenterService.Tick(now);
        }

        // UnitySendMessage targets (NGGameCenter.mm).
        void OnGCAuth(string msg) => native?.ReceiveAuth(msg);
        void OnGCScore(string msg) => native?.ReceiveScore(msg);
        void OnGCAchievement(string msg) => native?.ReceiveAchievement(msg);
        void OnGCClosed(string msg) => native?.ReceiveClosed();
        void OnGCRank(string msg) => native?.ReceiveRank(msg);   // Round 10
    }
}
