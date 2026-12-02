using System;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 contract: the garages (repair / tune / paint) call <see cref="Offer"/> when the player is short of cash for
    /// a job. The release agent implements the store behind it (real-money consumable cash top-ups through the App Store,
    /// only when the Logs/enable_iap flag built them in; otherwise, and in the editor mock, the offer explains how to earn
    /// the cash instead). Callers never block on it and never show it while driving or racing.
    ///
    /// Implementation (phase 28): <see cref="CashTopUpSheet"/> shows the shortfall, the job, up to three cash packs with
    /// Apple's own localized prices (only when purchases are built in, allowed on this iPhone and loaded) and the free
    /// ways to earn it (a side job, a race nearby: GPS). Buying goes through Apple's sheet; when the cash is in the saved
    /// game the sheet closes with done(true). Cancel, a failed purchase, Ask to Buy, NOT NOW or an earn option close it with
    /// done(false). `done` is always called exactly once. While driving, on a job or in a race, Offer does nothing but
    /// call done(false) (StoreService.IsBlocked).
    /// </summary>
    public static class CashTopUp
    {
        /// <summary>True when real purchases can be offered in this build (store on and products loaded).</summary>
        public static Func<bool> Available = () => StoreService.Ready && !StoreService.IsBlocked;

        /// <summary>Show the top-up sheet. `shortfall` is how many credits the job is missing, `reason` the job name.
        /// `done(true)` is called after the cash landed (the caller re-checks the price), `done(false)` if cancelled.</summary>
        public static Action<long, string, Action<bool>> Offer = CashTopUpSheet.Offer;
    }
}
