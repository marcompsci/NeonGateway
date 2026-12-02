using System;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 (phase 29): one-line calls other systems make when something Game Center cares about happens. Each call
    /// only raises a static event; GameCenterService listens and files the value in the save's Game Center block
    /// (GameCenterState), signed in or not. Cheap and allocation-free; safe to call when Game Center is off, in the
    /// Editor and in tests. No UnityEngine and no GameKit here.
    ///
    /// Safes, stashes found, watches, kept cars, rebuilds and the impound (loot block), take-offs (vehicles block) and
    /// hood rep (combat block) are read straight from the save, so they need no hook. Who calls what (docs/GAME_CENTER_SETUP.md, "Hooks"):
    ///   GameCenterHooks.StashFound(cash)                       a hidden cash stash was emptied (cash = amount found)
    ///   GameCenterHooks.Cabins(found, total)                   a hidden cabin was found (found/total so far)
    ///   GameCenterHooks.JetLanded()                            the player landed a jet on a runway
    ///   GameCenterHooks.CoastRun(seconds)                      the coast run was finished, in this time
    ///   GameCenterHooks.WantedSurvival(stars, seconds)         time free since reaching `stars` (any time during or at the end of a chase)
    ///   GameCenterHooks.JumpLanded(metres)                     a vehicle jump landed, this far
    /// Round 10 racing (the race agent):
    ///   GameCenterHooks.CoastRun(seconds)                      a coast run was finished (same hook as above; lower is better)
    ///   GameCenterHooks.DriverPoints(points)                   the player's driver points changed (send the current total)
    ///   GameCenterHooks.DriftScore(score)                      a drift run / drift zone ended with this score
    ///   GameCenterHooks.SprintFinished(region, seconds)        a sprint race was finished (any place) in this time
    ///   GameCenterHooks.CircuitFinished(region, seconds)       a circuit race was finished (total time)
    ///   GameCenterHooks.StateRaceWon()                         the player won a State Race
    /// `region` is a race region key (GameCenterCatalog.RaceRegions: "portAurora", "bay", "coast", "valley", "mountains",
    /// "desert") or any StateAnchor.Region / HUD region name ("Grizzly Mountains"), mapped by GameCenterCatalog.RaceRegionKey.
    /// </summary>
    public static class GameCenterHooks
    {
        public static event Action<long> OnStashFound;
        public static event Action<int, int> OnCabins;
        public static event Action OnJetLanded;
        public static event Action<double> OnCoastRun, OnJumpLanded;
        public static event Action<int, double> OnWantedSurvival;
        public static event Action<long> OnDriverPoints, OnDriftScore;
        public static event Action<string, double> OnSprint, OnCircuit;
        public static event Action OnStateRaceWon;

        public static void StashFound(long cash) { if (cash > 0) OnStashFound?.Invoke(cash); }
        public static void Cabins(int found, int total) => OnCabins?.Invoke(Math.Max(0, found), Math.Max(0, total));
        public static void JetLanded() => OnJetLanded?.Invoke();
        public static void CoastRun(double seconds) { if (seconds > 0 && !double.IsInfinity(seconds)) OnCoastRun?.Invoke(seconds); }
        public static void WantedSurvival(int stars, double seconds) { if (stars > 0 && seconds > 0 && !double.IsInfinity(seconds)) OnWantedSurvival?.Invoke(stars, seconds); }
        public static void JumpLanded(double metres) { if (metres > 0 && !double.IsInfinity(metres)) OnJumpLanded?.Invoke(metres); }
        public static void DriverPoints(long points) { if (points > 0) OnDriverPoints?.Invoke(points); }
        public static void DriftScore(long score) { if (score > 0) OnDriftScore?.Invoke(score); }
        public static void SprintFinished(string region, double seconds) { if (seconds > 0 && !double.IsInfinity(seconds) && !double.IsNaN(seconds)) OnSprint?.Invoke(region, seconds); }
        public static void CircuitFinished(string region, double seconds) { if (seconds > 0 && !double.IsInfinity(seconds) && !double.IsNaN(seconds)) OnCircuit?.Invoke(region, seconds); }
        public static void StateRaceWon() => OnStateRaceWon?.Invoke();
    }
}
