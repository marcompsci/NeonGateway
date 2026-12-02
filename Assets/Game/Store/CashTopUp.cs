using System;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 contract: the garages (repair / tune / paint) call <see cref="Offer"/> when the player is short of cash for
    /// a job. The release agent implements the store behind it (real-money consumable cash top-ups through the App Store,
    /// only when the Logs/enable_iap flag built them in; otherwise, and in the editor mock, the offer explains how to earn
    /// the cash instead). Callers never block on it and never show it while driving or racing.
    /// </summary>
    public static class CashTopUp
    {
        /// <summary>True when real purchases can be offered in this build (store on and products loaded).</summary>
        public static Func<bool> Available = () => false;

        /// <summary>Show the top-up sheet. `shortfall` is how many credits the job is missing, `reason` the job name.
        /// `done(true)` is called after the cash landed (the caller re-checks the price), `done(false)` if cancelled.</summary>
        public static Action<long, string, Action<bool>> Offer = (shortfall, reason, done) => done?.Invoke(false);
    }
}
