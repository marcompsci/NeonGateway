using System;
using System.Collections.Generic;
using NeonCore;

namespace NeonGateway
{
    /// <summary>Round 10: the local player's own place on one leaderboard (GameCenterService.LocalRank).</summary>
    public readonly struct GcRank
    {
        /// <summary>The leaderboard key ("stateRaceWins"), not the full id.</summary>
        public readonly string Key;
        /// <summary>1 = top; 0 = not ranked (no score yet, signed out, offline or Game Center off).</summary>
        public readonly long Rank;
        /// <summary>Players on the board (0 when unknown).</summary>
        public readonly long Players;
        public readonly long Score;
        public bool Ranked => Rank > 0;
        public GcRank(string key, long rank, long players, long score) { Key = key; Rank = rank; Players = players; Score = score; }
    }

    /// <summary>
    /// Round 9 (phase 29): the game's side of Game Center. It
    ///   - signs in once per launch (Apple's own sign-in screen at most once; after that only the player's tap in
    ///     Settings › Game Center asks again),
    ///   - files the GameCenterHooks events in the save (GameCenterState), signed in or not,
    ///   - every few seconds while signed in, sends each leaderboard score that beats what Game Center already
    ///     confirmed and each achievement's progress that moved (with Apple's banner at 100%), marking them only when
    ///     Game Center accepts; a failed send (offline) waits a minute and tries again,
    ///   - opens Apple's Game Center screens.
    /// Signed out, unavailable or offline, it does nothing that touches play: no waiting, no prompts, no errors shown.
    /// No UnityEngine here (GameCenterRunner drives it on the device); the clock is passed in.
    /// </summary>
    public static class GameCenterService
    {
        public const double SyncEvery = 6, RetryAfter = 60;

        static IGameCenter backend;
        /// <summary>The Game Center in use (set by GameCenterRunner on the iPhone; a mock that isn't available otherwise).</summary>
        public static IGameCenter Backend
        {
            get { if (backend == null) Use(new MockGameCenter()); return backend; }
        }

        /// <summary>The save the hooks write to (GameCenterRunner points this at the live session).</summary>
        public static Func<PlayerProgress> Progress;

        public static bool LaunchAuthAsked { get; private set; }
        public static int Submitted { get; private set; }
        public static int Reported { get; private set; }
        /// <summary>Plain-words reason the last sign-in didn't work (for the Settings row).</summary>
        public static string LastProblem { get; private set; }
        /// <summary>The sign-in state changed (Settings refreshes its row).</summary>
        public static event Action Changed;

        static readonly Dictionary<string, long> inFlight = new Dictionary<string, long>();
        static double nextSync, retryUntil;
        static bool hooked;

        public static void Use(IGameCenter gc)
        {
            if (backend != null)
            {
                backend.AuthChanged -= OnAuth;
                backend.ScoreDone -= OnScore;
                backend.AchievementDone -= OnAchievement;
                backend.RankLoaded -= OnRank;
            }
            backend = gc;
            backend.AuthChanged += OnAuth;
            backend.ScoreDone += OnScore;
            backend.AchievementDone += OnAchievement;
            backend.RankLoaded += OnRank;
            inFlight.Clear();
            rankWaiters.Clear();
            nextSync = retryUntil = 0;
            LaunchAuthAsked = false;
            HookUp();
        }

        public static bool SignedIn => Backend.SignedIn;

        /// <summary>The first sign-in of this launch (Apple may show its sign-in screen). Further calls do nothing.</summary>
        public static void AuthenticateOnce()
        {
            if (LaunchAuthAsked) return;
            LaunchAuthAsked = true;
            if (!Backend.Available) return;
            Backend.Authenticate(true);
        }

        /// <summary>Settings › Game Center: opens Apple's screen when signed in; otherwise asks GameKit again (the
        /// player tapped, so Apple's sign-in screen may show if GameKit still has one for this launch).</summary>
        public static void Open(GameCenterView view = GameCenterView.Dashboard, string leaderboardKey = null)
        {
            if (!Backend.Available) return;
            if (!Backend.SignedIn) { LaunchAuthAsked = true; Backend.Authenticate(true); return; }
            string id = leaderboardKey == null ? null : GameCenterCatalog.LeaderboardPrefix + leaderboardKey;
            Backend.Show(id != null ? GameCenterView.Leaderboard : view, id);
        }

        // MARK: Round 10: the local player's rank (for the race agent's State Race invitation)

        static readonly Dictionary<string, List<Action<GcRank>>> rankWaiters = new Dictionary<string, List<Action<GcRank>>>();

        /// <summary>
        /// Asks Game Center for the LOCAL player's own rank on one of our leaderboards (`key` without the prefix, e.g.
        /// "driverPoints" or GameCenterCatalog.SprintKey("Grizzly Mountains")). `done` is called exactly once, later (or at
        /// once when signed out / unavailable / unknown board: Rank 0). Only the player's own entry is read; nothing
        /// about other players is shown or kept. Never blocks; call it from a menu, not per frame.
        /// </summary>
        public static void LocalRank(string key, Action<GcRank> done)
        {
            if (done == null) return;
            if (key == null || GameCenterCatalog.FindLeaderboard(key) == null || !Backend.Available || !Backend.SignedIn)
            {
                done(new GcRank(key, 0, 0, 0));
                return;
            }
            string id = GameCenterCatalog.LeaderboardPrefix + key;
            if (rankWaiters.TryGetValue(id, out var list)) { list.Add(done); return; }   // one request per board at a time
            rankWaiters[id] = new List<Action<GcRank>> { done };
            Backend.LoadLocalRank(id);
        }

        static void OnRank(string id, long rank, long players, long score)
        {
            if (id == null || !rankWaiters.TryGetValue(id, out var list)) return;
            rankWaiters.Remove(id);
            string key = id.StartsWith(GameCenterCatalog.LeaderboardPrefix, StringComparison.Ordinal) ? id.Substring(GameCenterCatalog.LeaderboardPrefix.Length) : id;
            var r = new GcRank(key, rank, players, score);
            foreach (var d in list) { try { d(r); } catch (Exception) { /* a caller's bug must not stop the others */ } }
        }

        /// <summary>The Settings row's line, in the player's language.</summary>
        public static string StatusLine()
        {
            var b = Backend;
            if (!b.Available) return Loc.T("Game Center isn't switched on in this build. Everything else works offline.");
            if (b.SignedIn) return Loc.F("Signed in as {0}. Scores and achievements go to Game Center.", b.Alias ?? "?");
            if (!LaunchAuthAsked) return Loc.T("Checking Game Center...");
            return Loc.T("Not signed in. Sign in under the iPhone's Settings › Game Center, or tap below. The game plays the same either way.");
        }

        /// <summary>Called a few times a second at most (GameCenterRunner); does its work every SyncEvery seconds,
        /// and only while signed in.</summary>
        public static void Tick(double now)
        {
            LastNow = now;
            if (!Backend.SignedIn || now < nextSync || now < retryUntil) return;
            nextSync = now + SyncEvery;
            var p = Progress?.Invoke();
            if (p != null) Sync(p);
        }

        /// <summary>Sends everything that moved since Game Center last confirmed it. Returns how many sends went out.</summary>
        public static int Sync(PlayerProgress p)
        {
            var gc = Backend;
            if (p == null || !gc.SignedIn) return 0;
            var s = GameCenterState.Of(p);
            int sent = 0;
            foreach (var l in GameCenterCatalog.Leaderboards)
            {
                long v = l.Value(p, s);
                if (v < Math.Max(1, l.Min) || v > l.Max) continue;
                var id = l.Id;
                if (inFlight.ContainsKey(id)) continue;
                if (s.Reported.TryGetValue(id, out var done) && (l.LowerIsBetter ? v >= done : v <= done)) continue;
                inFlight[id] = v;
                sent++; Submitted++;
                gc.SubmitScore(id, v);
                if (!gc.SignedIn) return sent;
            }
            foreach (var a in GameCenterCatalog.AchievementsList)
            {
                double pct = a.Percent(p, s);
                long key = (long)Math.Floor(pct * 100);   // hundredths of a percent
                if (key <= 0) continue;
                var id = a.Id;
                if (inFlight.ContainsKey(id)) continue;
                if (s.Reported.TryGetValue(id, out var done) && key <= done) continue;
                inFlight[id] = key;
                sent++; Reported++;
                gc.ReportAchievement(id, key / 100.0, key >= 10_000);
                if (!gc.SignedIn) return sent;
            }
            return sent;
        }

        static void OnAuth(bool signedIn, string detail)
        {
            LastProblem = signedIn ? null : detail;
            if (signedIn) { nextSync = 0; retryUntil = 0; }
            inFlight.Clear();
            if (!signedIn && rankWaiters.Count > 0)
            {
                var ids = new List<string>(rankWaiters.Keys);
                foreach (var id in ids) OnRank(id, 0, 0, 0);
            }
            Changed?.Invoke();
        }

        static void OnScore(string id, bool ok) => Confirm(id, ok);
        static void OnAchievement(string id, bool ok) => Confirm(id, ok);

        static void Confirm(string id, bool ok)
        {
            if (id == null || !inFlight.TryGetValue(id, out var v)) return;
            inFlight.Remove(id);
            if (!ok) { retryUntil = LastNow + RetryAfter; return; }
            var p = Progress?.Invoke();
            if (p == null) return;
            var rep = GameCenterState.Of(p).Reported;
            var l = id.StartsWith(GameCenterCatalog.LeaderboardPrefix, StringComparison.Ordinal)
                ? GameCenterCatalog.FindLeaderboard(id.Substring(GameCenterCatalog.LeaderboardPrefix.Length)) : null;
            bool lower = l != null && l.LowerIsBetter;
            if (!rep.TryGetValue(id, out var old) || (lower ? v < old : v > old)) rep[id] = v;
        }

        /// <summary>The runner's clock, for the retry wait.</summary>
        public static double LastNow;

        /// <summary>For tests: forget this launch's sign-in attempt and waits (a fresh launch).</summary>
        public static void ResetLaunch()
        {
            LaunchAuthAsked = false;
            inFlight.Clear();
            nextSync = retryUntil = 0;
        }

        // MARK: Hooks → the save

        static void HookUp()
        {
            if (hooked) return;
            hooked = true;
            GameCenterHooks.OnStashFound += StashFound;
            GameCenterHooks.OnCabins += Cabins;
            GameCenterHooks.OnJetLanded += JetLanded;
            GameCenterHooks.OnCoastRun += CoastRun;
            GameCenterHooks.OnWantedSurvival += WantedSurvival;
            GameCenterHooks.OnJumpLanded += JumpLanded;
            // Round 10: racing.
            GameCenterHooks.OnDriverPoints += DriverPoints;
            GameCenterHooks.OnDriftScore += DriftScore;
            GameCenterHooks.OnSprint += Sprint;
            GameCenterHooks.OnCircuit += Circuit;
            GameCenterHooks.OnStateRaceWon += StateRaceWon;
        }

        static void DriverPoints(long pts) { var s = State(); if (s == null || pts <= s.BestDriverPoints) return; s.BestDriverPoints = pts; News(); }
        static void DriftScore(long score) { var s = State(); if (s == null || score <= s.BestDriftScore) return; s.BestDriftScore = score; News(); }
        static void StateRaceWon() { var s = State(); if (s == null) return; s.StateRaceWins++; News(); }
        static void Sprint(string region, double sec) { var s = State(); if (s != null && Faster(s.BestSprintCs, region, sec)) News(); }
        static void Circuit(string region, double sec) { var s = State(); if (s != null && Faster(s.BestCircuitCs, region, sec)) News(); }

        static bool Faster(Dictionary<string, long> times, string region, double sec)
        {
            long cs = (long)Math.Round(sec * 100);
            if (cs <= 0) return false;
            string key = GameCenterCatalog.RaceRegionKey(region);
            if (times.TryGetValue(key, out var old) && old > 0 && cs >= old) return false;
            times[key] = cs;
            return true;
        }

        // Static methods, not lambdas: a hook may be called every frame (WantedSurvival) and must not allocate.
        static GameCenterState State()
        {
            var p = Progress?.Invoke();
            return p == null ? null : GameCenterState.Of(p);
        }

        /// <summary>Something new to send: the next Tick does it (no wait for the timer).</summary>
        static void News() => nextSync = 0;

        static void StashFound(long cash) { var s = State(); if (s == null) return; s.StashCash += cash; News(); }
        static void JetLanded() { var s = State(); if (s == null) return; s.JetLandings++; News(); }

        static void Cabins(int n, int all)
        {
            var s = State(); if (s == null) return;
            if (n <= s.CabinsFound && all <= s.CabinTotal) return;
            s.CabinsFound = Math.Max(s.CabinsFound, n); s.CabinTotal = Math.Max(s.CabinTotal, all);
            News();
        }

        static void CoastRun(double sec)
        {
            var s = State(); if (s == null) return;
            long cs = (long)Math.Round(sec * 100);
            if (cs <= 0 || (s.BestCoastRunCs != 0 && cs >= s.BestCoastRunCs)) return;
            s.BestCoastRunCs = cs; News();
        }


        static void WantedSurvival(int stars, double sec)
        {
            if (stars < 5) return;
            var s = State(); if (s == null) return;
            long whole = (long)Math.Floor(sec);
            if (whole <= s.BestFiveStarSeconds) return;
            s.BestFiveStarSeconds = whole;
            // Every new second at five stars would be a new best: send at most every SyncEvery seconds while it climbs.
        }

        static void JumpLanded(double m)
        {
            var s = State(); if (s == null) return;
            long dm = (long)Math.Round(m * 10);
            if (dm <= s.BestJumpDm) return;
            s.BestJumpDm = dm; News();
        }
    }
}
