using System;
using System.Collections.Generic;

namespace NeonGateway
{
    /// <summary>Where an App Store transaction is. Failed covers every error; Cancelled is the player closing Apple's sheet.</summary>
    public enum StoreTxState { Purchasing, Purchased, Failed, Cancelled, Deferred, Restored }

    /// <summary>A product as the App Store describes it: Apple's own localized title and price (never ours).</summary>
    public sealed class StoreProduct
    {
        public string Id, Title, Price;
    }

    /// <summary>One transaction update from the App Store. `Id` is Apple's transaction id (empty for deferred/failed ones).</summary>
    public struct StoreTx
    {
        public string Id, ProductId, Error;
        public StoreTxState State;
    }

    /// <summary>
    /// Round 10 (phase 27): the App Store as the game sees it. The iPhone build uses NativeStore (Plugins/iOS/NGStore.mm);
    /// the Editor, batch mode and tests use MockStore. Every call returns at once; answers come later through the events,
    /// on the main thread. Purchases are OFF unless the build was made with the Logs/enable_iap flag file (Info.plist
    /// NGStore = YES): then `Available` is true.
    /// </summary>
    public interface IStore
    {
        /// <summary>Purchases are built into this app (the flag) — not whether the products loaded.</summary>
        bool Available { get; }
        /// <summary>False when purchases are switched off on this iPhone (Screen Time / parental restrictions).</summary>
        bool CanPay { get; }
        /// <summary>Starts listening to the payment queue: unfinished transactions from earlier launches arrive now.</summary>
        void Start();
        void Fetch(string[] productIds);
        /// <summary>Shows Apple's own purchase sheet (its price, its confirm, Ask to Buy, Face ID...).</summary>
        void Buy(string productId);
        /// <summary>Tells the App Store the transaction is done. Called only after the credits were saved.</summary>
        void Finish(string transactionId);
        /// <summary>Hands every unfinished transaction over again (the game wasn't ready the first time).</summary>
        void Resend();

        /// <summary>(products found, ids the App Store doesn't know, error or null).</summary>
        event Action<List<StoreProduct>, List<string>, string> Products;
        event Action<StoreTx> Transaction;
    }

    /// <summary>
    /// The store without Apple, for the Editor, the smoke and tests. Products, prices and every outcome are scripted;
    /// unfinished transactions stay "in the queue" like the real one and come back on Start/Resend.
    /// </summary>
    public sealed class MockStore : IStore
    {
        public enum Outcome { Buy, Cancel, Fail, AskToBuy }

        public bool Available { get; set; }
        public bool CanPay { get; set; } = true;
        /// <summary>What the next Buy does.</summary>
        public Outcome Next = Outcome.Buy;
        /// <summary>The App Store doesn't answer the product request (no connection).</summary>
        public bool Offline;
        public readonly Dictionary<string, string> Prices = new Dictionary<string, string>();
        /// <summary>Transactions handed over and not finished yet (id → product).</summary>
        public readonly Dictionary<string, string> Unfinished = new Dictionary<string, string>();
        public readonly List<string> Finished = new List<string>();
        public readonly List<string> Deferred = new List<string>();
        public int Starts, Fetches, Buys, Sheets;
        int serial = 1000;

        public event Action<List<StoreProduct>, List<string>, string> Products;
        public event Action<StoreTx> Transaction;

        public MockStore()
        {
            foreach (var p in NeonCore.CashPacks.All) Prices[p.ProductId] = "$" + p.SuggestedUsd;
        }

        public void Start() { Starts++; Resend(); }

        public void Fetch(string[] ids)
        {
            Fetches++;
            if (!Available) return;
            if (Offline) { Products?.Invoke(new List<StoreProduct>(), new List<string>(), "offline"); return; }
            var found = new List<StoreProduct>();
            var missing = new List<string>();
            foreach (var id in ids)
            {
                if (Prices.TryGetValue(id, out var price))
                    found.Add(new StoreProduct { Id = id, Price = price, Title = NeonCore.CashPacks.Find(id)?.DisplayName ?? id });
                else missing.Add(id);
            }
            Products?.Invoke(found, missing, null);
        }

        public void Buy(string productId)
        {
            Buys++;
            if (!Available || !CanPay) { Send(new StoreTx { ProductId = productId, State = StoreTxState.Failed, Error = "not allowed" }); return; }
            Sheets++;
            Send(new StoreTx { ProductId = productId, State = StoreTxState.Purchasing });
            switch (Next)
            {
                case Outcome.Cancel: Send(new StoreTx { ProductId = productId, State = StoreTxState.Cancelled }); break;
                case Outcome.Fail: Send(new StoreTx { ProductId = productId, State = StoreTxState.Failed, Error = "error 0" }); break;
                case Outcome.AskToBuy: Deferred.Add(productId); Send(new StoreTx { ProductId = productId, State = StoreTxState.Deferred }); break;
                default: Deliver(productId); break;
            }
        }

        /// <summary>A parent approves (or declines) a deferred purchase later.</summary>
        public void Approve(bool yes)
        {
            if (Deferred.Count == 0) return;
            var id = Deferred[0];
            Deferred.RemoveAt(0);
            if (yes) Deliver(id); else Send(new StoreTx { ProductId = id, State = StoreTxState.Failed, Error = "declined" });
        }

        /// <summary>A purchase the game never heard about (it crashed): sits in the queue until Start/Resend.</summary>
        public string Queue(string productId)
        {
            var id = "mock." + (serial++);
            Unfinished[id] = productId;
            return id;
        }

        void Deliver(string productId)
        {
            var id = Queue(productId);
            Send(new StoreTx { Id = id, ProductId = productId, State = StoreTxState.Purchased });
        }

        public void Finish(string id)
        {
            if (id != null && Unfinished.Remove(id)) Finished.Add(id);
        }

        public void Resend()
        {
            if (!Available || Unfinished.Count == 0) return;
            var copy = new List<KeyValuePair<string, string>>(Unfinished);
            foreach (var kv in copy) Send(new StoreTx { Id = kv.Key, ProductId = kv.Value, State = StoreTxState.Purchased });
        }

        void Send(StoreTx tx) => Transaction?.Invoke(tx);
    }
}
