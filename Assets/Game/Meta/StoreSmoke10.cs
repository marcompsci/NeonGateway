#if UNITY_EDITOR
using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 (phases 27-29) smoke, on mocks only (no Apple, no network): the cash top-up sheet with purchases off
    /// (earn options only), never during driving/racing, a purchase through the mock store (credits land, saved, then
    /// finished, done(true) once), cancel / failure / Ask to Buy, unfinished transactions replayed at launch without a
    /// double grant, purchases waiting for the save on the title screen, Settings › Purchases; then Game Center racing
    /// (catalog within Apple's limits, region mapping, racing hooks → scores, the local player's own rank). Restores the
    /// Editor's mock store (purchases off) and Game Center (not available) at the end.
    /// </summary>
    public static class StoreSmoke10
    {
        static void Need(bool ok, string what) { if (!ok) throw new Exception("Store: " + what); }

        static int calls;
        static bool lastOk;
        static void Done(bool ok) { calls++; lastOk = ok; }

        public static void Run(Bootstrap game, float dt)
        {
            var p = game.Session.Progress;
            var oldGc = GameCenterService.Progress;
            try
            {
                game.RestartAtSafehouse();
                for (int i = 0; i < 5; i++) game.Tick(dt);
                StoreService.Use(new MockStore());   // the Editor's store: purchases not built in
                StoreRunner.Install();

                // 1. Purchases off: the sheet explains how to earn it; NOT NOW closes it with done(false), once.
                Need(!CashTopUp.Available(), "purchases offered in a build without them");
                bool canOpen = !StoreService.IsBlocked;
                if (!canOpen) Debug.Log("[NG Smoke] store note: player not on foot after restart; blocked-path checks only");
                calls = 0;
                CashTopUp.Offer(1_200, "Respray", Done);
                if (canOpen)
                {
                    var sh = CashTopUpSheet.Current;
                    Need(sh != null && sh.PacksShown == 0, "sheet with purchases off");
                    Need(sh.NeedText.Contains("1,200") || sh.NeedText.Contains("1.200") || sh.NeedText.Contains("1200"), "shortfall line: " + sh.NeedText);
                    Need(calls == 0, "done called before a choice");
                    sh.ScriptNotNow();
                    Need(calls == 1 && !lastOk && CashTopUpSheet.Current == null, "NOT NOW");
                    Debug.Log("[NG Smoke] store off ok: earn-it sheet only (" + sh.StatusText + ")");
                }
                else Need(calls == 1 && !lastOk, "blocked offer must answer at once");

                // 2. Never during a race (or driving): Offer answers false at once and shows nothing.
                StoreService.RaceRunning = () => true;
                calls = 0;
                CashTopUp.Offer(500, "Tune", Done);
                Need(calls == 1 && !lastOk && CashTopUpSheet.Current == null, "offer shown during a race");
                StoreService.RaceRunning = null;
                Debug.Log("[NG Smoke] store blocked ok: no sheet while racing");
                if (!canOpen) return;

                // 3. Purchases on (mock): Apple's prices, a purchase lands, is saved, then finished.
                var mock = new MockStore { Available = true };
                StoreService.Use(mock);
                StoreService.Start();
                Need(StoreService.Ready && CashTopUp.Available(), "mock products didn't load");
                var ledger = StoreLedger.Of(p);
                int buys0 = ledger.Purchases, saves0 = GameSession.SaveCount;
                calls = 0;
                CashTopUp.Offer(1_200, "Respray", Done);
                var s = CashTopUpSheet.Current;
                Need(s != null && s.PacksShown == CashPacks.Shown, "packs shown: " + (s?.PacksShown ?? -1));
                Need(s.PackPrice(0) == "$" + CashPacks.All[0].SuggestedUsd && s.PackProduct(0) == CashPacks.All[0].ProductId, "price is the store's: " + s.PackPrice(0));
                int before = p.Credits;
                s.ScriptBuy(0);
                Need(calls == 1 && lastOk && CashTopUpSheet.Current == null, "purchase didn't close with done(true)");
                Need(p.Credits >= before + CashPacks.All[0].Credits - 1 && ledger.Purchases == buys0 + 1, "credits not added");
                Need(GameSession.SaveCount > saves0, "not saved before finishing");
                Need(mock.Unfinished.Count == 0 && mock.Finished.Count == 1, "transaction not finished");
                Debug.Log($"[NG Smoke] store purchase ok: +{CashPacks.All[0].Credits} saved then finished, {mock.Sheets} Apple sheet");

                // 4. Cancel, failure, Ask to Buy: nothing added; the sheet stays for another choice.
                foreach (var outcome in new[] { MockStore.Outcome.Cancel, MockStore.Outcome.Fail, MockStore.Outcome.AskToBuy })
                {
                    mock.Next = outcome;
                    calls = 0;
                    before = p.Credits;
                    CashTopUp.Offer(800, "Repair", Done);
                    var sh = CashTopUpSheet.Current;
                    Need(sh != null, "sheet for " + outcome);
                    sh.ScriptBuy(0);
                    Need(calls == 0 && CashTopUpSheet.Current != null && p.Credits == before, outcome + " added cash or closed");
                    Need(sh.StatusText.Length > 0, outcome + " says nothing");
                    sh.ScriptNotNow();
                    Need(calls == 1 && !lastOk, outcome + " done");
                }
                Need(StoreService.AwaitingApproval, "Ask to Buy not shown as waiting");
                int arrived = 0;
                Action<int> onArrive = c => arrived += c;
                StoreService.Arrived += onArrive;
                before = p.Credits;
                mock.Approve(true);
                StoreService.Arrived -= onArrive;
                Need(arrived == CashPacks.All[0].Credits && p.Credits >= before + arrived - 1 && !StoreService.AwaitingApproval, "approved purchase didn't arrive");
                Debug.Log("[NG Smoke] store cancel ok: cancel / fail / Ask to Buy add nothing; approval arrives later with a toast");

                // 5. Crash recovery: unfinished transactions come back at launch. One never granted → granted once;
                //    one granted and saved before the crash → finished without paying again.
                string lost = mock.Queue(CashPacks.All[1].ProductId);
                string done = mock.Queue(CashPacks.All[0].ProductId);
                StoreLedger.Grant(p, done, CashPacks.All[0].ProductId);
                game.Session.Save();
                StoreService.ResetLaunch();
                before = p.Credits;
                int purchases = ledger.Purchases;
                StoreService.Start();
                Need(mock.Unfinished.Count == 0 && mock.Finished.Contains(lost) && mock.Finished.Contains(done), "replays not finished");
                Need(ledger.Purchases == purchases + 1 && p.Credits >= before + CashPacks.All[1].Credits - 1 && p.Credits < before + CashPacks.All[1].Credits + CashPacks.All[0].Credits, "replay granted wrong");
                StoreService.ResetLaunch();
                StoreService.Start();
                Need(ledger.Purchases == purchases + 1, "relaunch granted again");
                Debug.Log("[NG Smoke] store replay ok: unfinished purchase granted once, already-saved one only finished");

                // 6. A purchase arriving on the title screen waits for the save.
                var src = StoreService.Progress;
                StoreService.Progress = () => null;
                string early = mock.Queue(CashPacks.All[0].ProductId);
                mock.Resend();
                Need(StoreService.Waiting == 1 && mock.Unfinished.ContainsKey(early), "early purchase not held");
                StoreService.Progress = src;
                StoreService.Tick();
                Need(StoreService.Waiting == 0 && !mock.Unfinished.ContainsKey(early) && ledger.Has(early), "held purchase not granted");
                Debug.Log("[NG Smoke] store waits for save ok");

                // 7. Settings › Purchases, and the cash bought kept out of the net-worth leaderboard.
                game.Settings.Open();
                Need(game.Settings.StoreStatus.Length > 0, "settings purchases row empty");
                game.Settings.Close();
                for (int i = 0; i < 10; i++) game.Tick(dt);
                var worth = GameCenterCatalog.FindLeaderboard("netWorth");
                Need(worth.Value(p, GameCenterState.Of(p)) == Math.Max(0, p.NetWorth - ledger.CreditsBought), "bought cash counted in net worth board");
                Debug.Log("[NG Smoke] store settings ok: " + game.Settings.StoreStatus);

                // 8. Game Center racing on the mock.
                var problems = GameCenterCatalog.Problems();
                Need(problems.Count == 0, "catalog: " + string.Join("; ", problems));
                Need(GameCenterCatalog.TotalPoints <= GameCenterCatalog.MaxTotalPoints && GameCenterCatalog.AchievementsList.Length <= GameCenterCatalog.MaxAchievements, "Apple limits");
                Need(GameCenterCatalog.RaceRegionKey("Grizzly Mountains") == "mountains" && GameCenterCatalog.RaceRegionKey("Port Aurora") == "portAurora"
                     && GameCenterCatalog.RaceRegionKey("East Bay") == "bay" && GameCenterCatalog.RaceRegionKey(null) == "portAurora", "region mapping");
                foreach (var r in GameCenterCatalog.RaceRegions)
                    Need(GameCenterCatalog.FindLeaderboard(GameCenterCatalog.SprintKey(r.Key)) != null && GameCenterCatalog.FindLeaderboard(GameCenterCatalog.CircuitKey(r.Key)) != null, "boards for " + r.Key);
                var gc = new MockGameCenter { Available = true, AccountAlias = "SmokeRacer" };
                GameCenterService.Use(gc);
                GameCenterService.Progress = () => game.Session.Progress;
                bool gotNone = false;
                GameCenterService.LocalRank("driverPoints", r => gotNone = !r.Ranked);
                Need(gotNone, "rank while signed out");
                GameCenterService.Open();
                Need(gc.SignedIn, "mock sign-in");
                var st = GameCenterState.Of(p);
                int wins = st.StateRaceWins;
                GameCenterHooks.SprintFinished("Grizzly Mountains", 95.25);
                GameCenterHooks.SprintFinished("mountains", 120);   // slower: kept the best
                GameCenterHooks.CircuitFinished("Ember Desert", 300.5);
                GameCenterHooks.DriftScore(12_345);
                GameCenterHooks.DriverPoints(640);
                GameCenterHooks.StateRaceWon();
                GameCenterHooks.CoastRun(400);
                Need(GameCenterState.Best(st.BestSprintCs, "mountains") <= 9525 && st.StateRaceWins == wins + 1, "racing hooks not filed");
                GameCenterService.Sync(p);
                string sprintId = GameCenterCatalog.LeaderboardPrefix + "sprintMountains";
                Need(gc.Scores.TryGetValue(sprintId, out var sc) && sc == GameCenterState.Best(st.BestSprintCs, "mountains"), "sprint not submitted");
                Need(gc.Scores.ContainsKey(GameCenterCatalog.LeaderboardPrefix + "stateRaceWins") && gc.Percents.ContainsKey(GameCenterCatalog.AchievementPrefix + "stateRaceWinner"), "state race not reported");
                gc.MockRank = 42; gc.MockPlayers = 900;
                GcRank got = default;
                int answers = 0;
                GameCenterService.LocalRank("sprintMountains", r => { got = r; answers++; });
                GameCenterService.LocalRank("noSuchBoard", r => answers += r.Ranked ? 100 : 1);
                Need(answers == 2 && got.Rank == 42 && got.Key == "sprintMountains" && got.Score == sc, $"local rank: {got.Rank} {got.Key} ({answers})");
                gc.SignOut();
                Debug.Log($"[NG Smoke] game center racing ok: {GameCenterCatalog.Leaderboards.Length} boards, {GameCenterCatalog.AchievementsList.Length} achievements, {GameCenterCatalog.TotalPoints} points, own rank #{got.Rank}");
            }
            finally
            {
                if (CashTopUpSheet.Current != null) CashTopUpSheet.Current.ScriptNotNow();
                StoreService.RaceRunning = null;
                StoreService.Use(new MockStore());
                StoreRunner.Install();
                GameCenterService.Use(new MockGameCenter());
                GameCenterService.Progress = oldGc;
            }
        }
    }
}
#endif
