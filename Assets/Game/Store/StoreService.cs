using System;
using System.Collections.Generic;
using NeonCore;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 (phase 27): the game's side of the cash top-ups.
    ///   - Starts the payment-queue listener at launch (purchases left unfinished by a crash arrive then) and loads the
    ///     products with Apple's localized prices.
    ///   - Buy → Apple's sheet → Purchased: credits added once per transaction id (StoreLedger), the save is written,
    ///     and only then is the transaction finished. A crash before the save replays it at the next launch; a crash
    ///     after it finds the id in the ledger and just finishes it. Never a double grant, never a lost purchase.
    ///   - Ask to Buy (deferred): the sheet closes; when a parent approves, the cash arrives by itself (a toast).
    ///   - Cancelled / failed: nothing is added, nothing is charged by us; the sheet says so.
    ///   - Never during driving or a race (`Blocked`), and nothing at all unless the build has purchases (the flag).
    /// No UnityEngine here (StoreRunner drives it on the device; the smoke drives it with MockStore).
    /// </summary>
    public static class StoreService
    {
        static IStore backend;
        public static IStore Backend
        {
            get { if (backend == null) Use(new MockStore()); return backend; }
        }

        /// <summary>The live save (null on the title screen: purchases that arrive then wait for it).</summary>
        public static Func<PlayerProgress> Progress;
        /// <summary>Writes the save now and waits until it is on disk (GameSession.Save + SaveBridge.Flush). Must throw if
        /// it couldn't.</summary>
        public static Action SaveNow;
        /// <summary>Play-time clock for the books.</summary>
        public static Func<double> Now;
        /// <summary>True while the player drives or races (or anything else where a purchase prompt is not allowed).</summary>
        public static Func<bool> Blocked;
        /// <summary>Another system's own race (the race agent): true while it runs. Checked together with Blocked.</summary>
        public static Func<bool> RaceRunning;

        /// <summary>Cash arrived for a purchase the open sheet didn't ask for (Ask to Buy approved, a replay): (credits).</summary>
        public static event Action<int> Arrived;
        /// <summary>Products, availability or the last message changed (Settings and the sheet refresh).</summary>
        public static event Action Changed;

        public static bool Started { get; private set; }
        public static bool ProductsLoaded { get; private set; }
        public static string LoadError { get; private set; }
        /// <summary>The last thing that happened, in plain words (already in the player's language).</summary>
        public static string LastMessage { get; private set; }
        /// <summary>A purchase is waiting for a parent's approval.</summary>
        public static bool AwaitingApproval { get; private set; }
        public static int Grants { get; private set; }

        static readonly Dictionary<string, StoreProduct> products = new Dictionary<string, StoreProduct>();
        static readonly List<StoreTx> waiting = new List<StoreTx>();
        static string buying;
        static Action<bool, int> buyDone;

        public static void Use(IStore store)
        {
            if (backend != null) { backend.Products -= OnProducts; backend.Transaction -= OnTx; }
            backend = store;
            backend.Products += OnProducts;
            backend.Transaction += OnTx;
            products.Clear();
            waiting.Clear();
            buying = null; buyDone = null;
            Started = ProductsLoaded = AwaitingApproval = false;
            LoadError = LastMessage = null;
        }

        /// <summary>Purchases are built into this app.</summary>
        public static bool Enabled => Backend.Available;
        /// <summary>Real purchases can be offered right now: built in, allowed on this iPhone, products loaded.</summary>
        public static bool Ready => Backend.Available && Backend.CanPay && ProductsLoaded && products.Count > 0;
        public static bool Busy => buying != null;
        public static bool IsBlocked => (Blocked?.Invoke() ?? false) || (RaceRunning?.Invoke() ?? false);

        public static StoreProduct Product(string id) => id != null && products.TryGetValue(id, out var p) ? p : null;

        /// <summary>Once per launch: listen to the queue (replays) and load the products.</summary>
        public static void Start()
        {
            if (Started || !Backend.Available) return;
            Started = true;
            Backend.Start();
            Backend.Fetch(CashPacks.ProductIds());
        }

        /// <summary>Products failed to load (offline): try again (the sheet calls this when it opens).</summary>
        public static void RetryProducts()
        {
            if (!Started || ProductsLoaded || !Backend.Available) return;
            Backend.Fetch(CashPacks.ProductIds());
        }

        /// <summary>Shows Apple's purchase sheet for a pack. `done(true, credits)` once the cash is in the saved game.</summary>
        public static bool Buy(string productId, Action<bool, int> done)
        {
            if (!Ready || Busy || IsBlocked || Product(productId) == null || CashPacks.Find(productId) == null)
            {
                done?.Invoke(false, 0);
                return false;
            }
            buying = productId;
            buyDone = done;
            LastMessage = Loc.T("Waiting for the App Store...");
            Changed?.Invoke();
            Backend.Buy(productId);
            return true;
        }

        /// <summary>Hands purchases that arrived before the save was loaded to the save (StoreRunner, every second or so).</summary>
        public static void Tick()
        {
            if (waiting.Count == 0 || Progress?.Invoke() == null) return;
            var copy = waiting.ToArray();
            waiting.Clear();
            foreach (var tx in copy) OnTx(tx);
        }

        public static int Waiting => waiting.Count;

        static void OnProducts(List<StoreProduct> found, List<string> invalid, string error)
        {
            products.Clear();
            if (found != null) foreach (var p in found) if (p?.Id != null && CashPacks.Find(p.Id) != null && !string.IsNullOrEmpty(p.Price)) products[p.Id] = p;
            ProductsLoaded = products.Count > 0;
            LoadError = error ?? (ProductsLoaded ? null : "no products");
            Changed?.Invoke();
        }

        static void OnTx(StoreTx tx)
        {
            switch (tx.State)
            {
                case StoreTxState.Purchasing:
                    return;
                case StoreTxState.Deferred:
                    AwaitingApproval = true;
                    LastMessage = Loc.T("Waiting for approval (Ask to Buy). The cash arrives on its own once it's approved.");
                    End(tx.ProductId, false, 0);
                    return;
                case StoreTxState.Cancelled:
                    LastMessage = Loc.T("Purchase cancelled. Nothing was charged.");
                    End(tx.ProductId, false, 0);
                    return;
                case StoreTxState.Failed:
                    if (AwaitingApproval && buying == null) AwaitingApproval = false;   // an Ask to Buy request was declined
                    LastMessage = Loc.T("The purchase didn't go through. Your cash is unchanged.");
                    End(tx.ProductId, false, 0);
                    return;
            }

            // Purchased (or Restored: consumables aren't restored, but treat it the same, once per id).
            var p = Progress?.Invoke();
            if (p == null) { if (!Queued(tx.Id)) waiting.Add(tx); return; }   // the title screen: wait for the save
            var before = p.Credits;
            var r = StoreLedger.Grant(p, tx.Id, tx.ProductId, Now?.Invoke() ?? 0);
            if (r == GrantResult.UnknownProduct || r == GrantResult.BadTransaction)
            {
                // Not ours to finish (a product a newer build knows): left in the queue, nothing added.
                End(tx.ProductId, false, 0);
                return;
            }
            int added = p.Credits - before;
            if (r == GrantResult.Granted) Grants++;
            // Saved (again, for an id already granted: the grant may still be only in memory) before finishing.
            try { SaveNow?.Invoke(); }
            catch (Exception)
            {
                // The cash is in the live game but maybe not on disk: don't finish. The next launch replays the
                // transaction and the ledger (saved or not) decides.
                LastMessage = Loc.T("Cash added. It will be saved with your next save.");
                End(tx.ProductId, r == GrantResult.Granted, added);
                return;
            }
            Backend.Finish(tx.Id);
            AwaitingApproval = false;
            if (r == GrantResult.Granted)
            {
                LastMessage = Loc.F("Cash added: +{0}", "¢" + added.ToString("N0"));
                bool asked = buying != null && buying == tx.ProductId;
                End(tx.ProductId, true, added);
                if (!asked && added > 0) Arrived?.Invoke(added);
            }
            else End(tx.ProductId, false, 0);
        }

        static bool Queued(string id)
        {
            foreach (var w in waiting) if (w.Id == id) return true;
            return false;
        }

        static void End(string productId, bool ok, int credits)
        {
            if (buying != null && (productId == null || productId == buying))
            {
                var d = buyDone;
                buying = null; buyDone = null;
                d?.Invoke(ok, credits);
            }
            Changed?.Invoke();
        }

        /// <summary>Settings › Purchases: the store's state in plain words.</summary>
        public static string StatusLine()
        {
            var b = Backend;
            if (!b.Available) return Loc.T("There are no purchases in this build. All cash is earned in the game.");
            if (!b.CanPay) return Loc.T("Purchases are turned off on this iPhone (Screen Time). The game plays the same.");
            if (AwaitingApproval) return Loc.T("A cash top-up is waiting for approval (Ask to Buy).");
            if (!ProductsLoaded) return Loc.T("Cash top-ups can't be reached right now (no connection?). The game plays the same.");
            return Loc.T("Optional cash top-ups are offered only when you're short for a repair, tune or paint job.");
        }

        /// <summary>For tests: forget this launch (a fresh start on the same backend).</summary>
        public static void ResetLaunch()
        {
            Started = ProductsLoaded = AwaitingApproval = false;
            products.Clear(); waiting.Clear();
            buying = null; buyDone = null;
            LastMessage = LoadError = null;
        }
    }
}
