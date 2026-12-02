using System;
using System.Collections.Generic;

namespace NeonGateway
{
    public enum GameCenterView { Dashboard, Leaderboards, Achievements, Leaderboard }

    /// <summary>
    /// Round 9 (phase 29): Game Center as the game sees it. The iPhone build uses NativeGameCenter (GameKit through
    /// Plugins/iOS/NGGameCenter.mm); the Editor, batch mode and tests use MockGameCenter. Every call returns at once;
    /// results arrive later through the events, on the main thread. Nothing here may block play.
    /// </summary>
    public interface IGameCenter
    {
        /// <summary>This build can talk to Game Center at all (GameKit linked and the capability switched on).</summary>
        bool Available { get; }
        bool SignedIn { get; }
        /// <summary>The player's Game Center name when signed in, else null.</summary>
        string Alias { get; }
        /// <summary>Asks GameKit who the player is. With `mayPrompt`, Apple's sign-in screen may be shown (once).</summary>
        void Authenticate(bool mayPrompt);
        void SubmitScore(string leaderboardId, long value);
        void ReportAchievement(string achievementId, double percent, bool showBanner);
        void Show(GameCenterView view, string leaderboardId);
        /// <summary>Round 10: the LOCAL player's own rank on one leaderboard (all-time, everyone). Nobody else's entries
        /// are read or kept. Answer: RankLoaded.</summary>
        void LoadLocalRank(string leaderboardId);

        /// <summary>(signed in, alias or the reason it isn't).</summary>
        event Action<bool, string> AuthChanged;
        /// <summary>(id, accepted).</summary>
        event Action<string, bool> ScoreDone, AchievementDone;
        /// <summary>Apple's Game Center screen was closed.</summary>
        event Action Closed;
        /// <summary>Round 10: (id, rank 1... or 0 = not ranked / failed, players on the board, the player's score).</summary>
        event Action<string, long, long, long> RankLoaded;
    }

    /// <summary>
    /// Game Center without Apple: same interface, everything recorded so the smoke test can check it. Modes: not
    /// available (the default in the Editor), signed out, signed in, or "offline" (signed in, every send fails).
    /// Callbacks fire straight away, like GameKit's do on the next frame.
    /// </summary>
    public sealed class MockGameCenter : IGameCenter
    {
        public bool Available { get; set; }
        public bool SignedIn { get; private set; }
        public string Alias { get; private set; }
        /// <summary>Signing in succeeds (when Available) with this name; null = the player says no.</summary>
        public string AccountAlias = "TestDriver";
        /// <summary>Sends fail as if there were no connection.</summary>
        public bool Offline;
        public int AuthCalls, Prompts, ShowCalls;
        public GameCenterView LastView;
        /// <summary>Last accepted score per leaderboard ID.</summary>
        public readonly Dictionary<string, long> Scores = new Dictionary<string, long>();
        public readonly Dictionary<string, double> Percents = new Dictionary<string, double>();
        public readonly List<string> Banners = new List<string>();
        /// <summary>Round 10: the rank the mock reports for any board (0 = not ranked) and how many players it has.</summary>
        public long MockRank = 0, MockPlayers = 0;
        public int RankCalls;

        public event Action<bool, string> AuthChanged;
        public event Action<string, bool> ScoreDone, AchievementDone;
        public event Action Closed;
        public event Action<string, long, long, long> RankLoaded;

        public void LoadLocalRank(string id)
        {
            RankCalls++;
            bool ok = SignedIn && !Offline && id != null && Scores.ContainsKey(id);
            long rank = ok ? (MockRank > 0 ? MockRank : 1) : 0;
            RankLoaded?.Invoke(id, rank, ok ? Math.Max(rank, MockPlayers) : 0, ok ? Scores[id] : 0);
        }

        public void Authenticate(bool mayPrompt)
        {
            AuthCalls++;
            if (!Available) { SignedIn = false; Alias = null; AuthChanged?.Invoke(false, "unavailable"); return; }
            if (mayPrompt && !SignedIn) Prompts++;
            SignedIn = AccountAlias != null && (mayPrompt || SignedIn);
            Alias = SignedIn ? AccountAlias : null;
            AuthChanged?.Invoke(SignedIn, SignedIn ? Alias : "signed out");
        }

        public void SignOut()
        {
            SignedIn = false; Alias = null;
            AuthChanged?.Invoke(false, "signed out");
        }

        public void SubmitScore(string id, long value)
        {
            bool ok = SignedIn && !Offline;
            if (ok) Scores[id] = value;   // the last accepted score (Game Center itself keeps each board's best)
            ScoreDone?.Invoke(id, ok);
        }

        public void ReportAchievement(string id, double percent, bool showBanner)
        {
            bool ok = SignedIn && !Offline;
            if (ok)
            {
                if (!Percents.TryGetValue(id, out var v) || percent > v) Percents[id] = percent;
                if (showBanner && percent >= 100) Banners.Add(id);
            }
            AchievementDone?.Invoke(id, ok);
        }

        public void Show(GameCenterView view, string leaderboardId)
        {
            ShowCalls++;
            LastView = view;
            Closed?.Invoke();
        }
    }
}
