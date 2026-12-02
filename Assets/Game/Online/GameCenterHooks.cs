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
    /// </summary>
    public static class GameCenterHooks
    {
        public static event Action<long> OnStashFound;
        public static event Action<int, int> OnCabins;
        public static event Action OnJetLanded;
        public static event Action<double> OnCoastRun, OnJumpLanded;
        public static event Action<int, double> OnWantedSurvival;

        public static void StashFound(long cash) { if (cash > 0) OnStashFound?.Invoke(cash); }
        public static void Cabins(int found, int total) => OnCabins?.Invoke(Math.Max(0, found), Math.Max(0, total));
        public static void JetLanded() => OnJetLanded?.Invoke();
        public static void CoastRun(double seconds) { if (seconds > 0 && !double.IsInfinity(seconds)) OnCoastRun?.Invoke(seconds); }
        public static void WantedSurvival(int stars, double seconds) { if (stars > 0 && seconds > 0 && !double.IsInfinity(seconds)) OnWantedSurvival?.Invoke(stars, seconds); }
        public static void JumpLanded(double metres) { if (metres > 0 && !double.IsInfinity(metres)) OnJumpLanded?.Invoke(metres); }
    }
}
