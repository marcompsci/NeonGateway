#if UNITY_EDITOR
using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 (phase 29) Game Center smoke, on the mock (no Apple, no network): the catalog is valid for App Store
    /// Connect; signed out the game plays on and the hooks still file their values; the launch sign-in asks once;
    /// a tap signs in; scores and achievement progress are sent once and marked when accepted; an offline send is
    /// kept and sent later; the dashboard, achievements and one leaderboard open; the Settings row shows the state;
    /// the per-frame hook allocates nothing. Restores the Editor's "not available" Game Center at the end.
    /// </summary>
    public static class GameCenterSmoke9
    {
        static void Need(bool ok, string what) { if (!ok) throw new Exception("Game Center: " + what); }

        public static void Run(Bootstrap game, float dt)
        {
            var problems = GameCenterCatalog.Problems();
            Need(problems.Count == 0, "catalog: " + string.Join("; ", problems));
            Debug.Log($"[NG Smoke] game center catalog ok: {GameCenterCatalog.Leaderboards.Length} leaderboards, {GameCenterCatalog.AchievementsList.Length} achievements, {GameCenterCatalog.TotalPoints} points");

            var p = game.Session.Progress;
            var oldSource = GameCenterService.Progress;
            var mock = new MockGameCenter { Available = true, AccountAlias = null };   // the player says no at first
            GameCenterService.Use(mock);
            GameCenterService.Progress = () => game.Session.Progress;
            var s = GameCenterState.Of(p);
            try
            {
                // Signed out / offline: one sign-in attempt per launch, play goes on, hooks still recorded.
                GameCenterService.AuthenticateOnce();
                GameCenterService.AuthenticateOnce();
                Need(mock.AuthCalls == 1 && mock.Prompts == 1 && !mock.SignedIn, $"launch sign-in asked {mock.AuthCalls}x, prompted {mock.Prompts}x");
                long cash0 = s.StashCash;
                GameCenterHooks.StashFound(500);
                int jets0 = s.JetLandings;
                GameCenterHooks.JetLanded();
                Need(s.StashCash == cash0 + 500 && s.JetLandings == jets0 + 1, "hooks not filed while signed out");
                Need(GameCenterService.Sync(p) == 0 && mock.Scores.Count == 0, "sent something while signed out");
                game.RestartAtSafehouse();
                for (int i = 0; i < 20; i++) { GameCenterService.Tick(i * 0.1); game.Tick(dt); }
                Need(!game.Frozen && game.State == Bootstrap.Mode.Playing, "signed-out Game Center blocked play");
                Debug.Log("[NG Smoke] game center signed out ok: asked once, play goes on, stash + jet landing filed for later");

                // A tap in Settings signs in.
                mock.AccountAlias = "SmokeDriver";
                GameCenterService.Open();
                Need(mock.SignedIn && mock.AuthCalls == 2 && GameCenterService.SignedIn, "tap did not sign in");
                game.Settings.Open();
                Need(game.Settings.GameCenterStatus.Contains("SmokeDriver"), "settings row: " + game.Settings.GameCenterStatus);
                game.Settings.Close();
                Debug.Log("[NG Smoke] game center sign-in ok: " + game.Settings.GameCenterStatus);

                // Scores and achievements.
                int sent = GameCenterService.Sync(p);
                string stash = GameCenterCatalog.LeaderboardPrefix + "stashCash", worth = GameCenterCatalog.LeaderboardPrefix + "netWorth";
                string safe = GameCenterCatalog.AchievementPrefix + "jetLanding", stashHunter = GameCenterCatalog.AchievementPrefix + "stashHunter";
                Need(mock.Scores.TryGetValue(stash, out var sc) && sc == s.StashCash, "stash score not submitted");
                Need(p.NetWorth <= 0 || mock.Scores.ContainsKey(worth), "net worth not submitted");
                Need(mock.Percents.TryGetValue(safe, out var pc) && pc >= 100 && mock.Banners.Contains(safe), "jet landing not reported with a banner");
                Need(mock.Percents.ContainsKey(stashHunter) && !mock.Banners.Contains(stashHunter) || s.StashCash >= 10_000, "partial progress not reported");
                Need(s.Reported.ContainsKey(stash) && s.Reported.ContainsKey(safe), "accepted sends not marked");
                Need(GameCenterService.Sync(p) == 0, "sent again with nothing new");
                Debug.Log($"[NG Smoke] game center score submit ok: {sent} sends ({mock.Scores.Count} scores, {mock.Percents.Count} achievements), nothing resent");

                // Offline: the send fails, stays unmarked, goes out later.
                mock.Offline = true;
                GameCenterHooks.StashFound(250);
                Need(GameCenterService.Sync(p) >= 1 && s.Reported[stash] == s.StashCash - 250, "offline send was marked");
                mock.Offline = false;
                Need(GameCenterService.Sync(p) >= 1 && s.Reported[stash] == s.StashCash && mock.Scores[stash] == s.StashCash, "offline score not sent later");
                Debug.Log("[NG Smoke] game center achievement report ok: banner at 100%, partial progress, offline send kept and sent later");

                // Apple's screens.
                GameCenterService.Open(GameCenterView.Achievements);
                Need(mock.ShowCalls == 1 && mock.LastView == GameCenterView.Achievements, "achievements screen not opened");
                GameCenterService.Open(GameCenterView.Dashboard, "topSpeed");
                Need(mock.ShowCalls == 2 && mock.LastView == GameCenterView.Leaderboard, "leaderboard not opened");
                Debug.Log("[NG Smoke] game center dashboard ok: achievements + one leaderboard");

                // The per-frame hook allocates nothing (a chase may call it every frame).
                GameCenterHooks.WantedSurvival(5, 1);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++) GameCenterHooks.WantedSurvival(5, 2 + i * 0.016);
                long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
                Need(alloc == 0, $"WantedSurvival hook allocated {alloc} bytes");
                mock.SignOut();
                Need(GameCenterService.Sync(p) == 0, "sent after signing out");
                Debug.Log("[NG Smoke] game center offline ok: signed out sends nothing, hooks allocate 0 bytes");
            }
            finally
            {
                GameCenterService.Use(new MockGameCenter());
                GameCenterService.Progress = oldSource;
            }
        }
    }
}
#endif
