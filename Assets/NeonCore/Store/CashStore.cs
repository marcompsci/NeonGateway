using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>One real-money cash top-up (an App Store "consumable" product). Fixed credits, never random.</summary>
    public readonly struct CashPack
    {
        /// <summary>The App Store product id (docs/IAP_SETUP.md; created in App Store Connect by Omari).</summary>
        public readonly string ProductId;
        /// <summary>App Store Connect "Reference Name" (only Apple and we see it).</summary>
        public readonly string ReferenceName;
        /// <summary>The shown name, also the App Store "Display Name" (localized there).</summary>
        public readonly string DisplayName;
        public readonly int Credits;
        /// <summary>Only a suggestion for App Store Connect; the game always shows Apple's localized price.</summary>
        public readonly string SuggestedUsd;

        public CashPack(string id, string reference, string display, int credits, string usd)
        {
            ProductId = id; ReferenceName = reference; DisplayName = display; Credits = credits; SuggestedUsd = usd;
        }
    }

    /// <summary>
    /// Round 10 (phase 27/28): the real-money cash top-ups. Rules (Omari): optional, consumable, a fixed amount of
    /// in-game cash for a fixed price, offered only when the player is short for a repair, tune or paint job; no random
    /// rewards, no timers, no energy, nothing that can only be bought. Everything here is pure rules (no store, no UI).
    /// </summary>
    public static class CashPacks
    {
        public const string Prefix = "com.phoronomicstudios.neongetaway.cash.";

        public static readonly CashPack[] All =
        {
            new CashPack(Prefix + "pocket", "Cash Top-Up Pocket 5000", "Pocket Cash", 5_000, "0.99"),
            new CashPack(Prefix + "roll", "Cash Top-Up Roll 15000", "Cash Roll", 15_000, "2.99"),
            new CashPack(Prefix + "stack", "Cash Top-Up Stack 40000", "Cash Stack", 40_000, "6.99"),
            new CashPack(Prefix + "vault", "Cash Top-Up Vault 100000", "Cash Vault", 100_000, "14.99"),
        };

        /// <summary>The most packs the sheet shows at once.</summary>
        public const int Shown = 3;

        public static CashPack? Find(string productId)
        {
            if (string.IsNullOrEmpty(productId)) return null;
            foreach (var p in All) if (p.ProductId == productId) return p;
            return null;
        }

        public static string[] ProductIds()
        {
            var ids = new string[All.Length];
            for (int i = 0; i < All.Length; i++) ids[i] = All[i].ProductId;
            return ids;
        }

        /// <summary>The packs to offer for a shortfall, smallest first: the smallest pack that covers it and the next
        /// ones up (never a pack that doesn't cover the job when one does; when none covers it, the biggest ones).
        /// Writes into `into` (cleared) so the sheet can reuse one list.</summary>
        public static void ForShortfall(long shortfall, List<CashPack> into)
        {
            into.Clear();
            int first = All.Length;
            for (int i = 0; i < All.Length; i++) if (All[i].Credits >= shortfall) { first = i; break; }
            if (first == All.Length) first = Math.Max(0, All.Length - Shown);
            for (int i = first; i < All.Length && into.Count < Shown; i++) into.Add(All[i]);
        }
    }

    public enum GrantResult { Granted, AlreadyGranted, UnknownProduct, BadTransaction }

    /// <summary>
    /// Round 10 (phase 27): the purchase ledger (Round9State key "store"). A purchase is granted at most once per App Store
    /// transaction id, so a transaction the App Store hands over again (after a crash, at launch, twice) never pays out
    /// twice; and the store only "finishes" a transaction after the save holding its credits was written, so a crash
    /// before that replays it and nothing is lost. Also the running totals shown in Settings › Purchases.
    /// </summary>
    public sealed class StoreLedger : Round9Block
    {
        public const string Key = "store";
        /// <summary>Granted ids kept (newest last). The App Store only re-delivers unfinished transactions, and those are
        /// finished right after the save, so the last few hundred are plenty.</summary>
        public const int KeepIds = 400;

        public List<string> Granted = new List<string>();
        public long CreditsBought;
        public int Purchases;
        /// <summary>Play-time seconds of the last top-up (0 = never).</summary>
        public double LastAt;

        public static StoreLedger Of(PlayerProgress p) => Round9State.Of<StoreLedger>(p, Key);

        public bool Has(string transactionId)
        {
            if (string.IsNullOrEmpty(transactionId)) return false;
            for (int i = Granted.Count - 1; i >= 0; i--) if (Granted[i] == transactionId) return true;
            return false;
        }

        /// <summary>Adds the pack's cash for this transaction, once. The caller saves, then finishes the transaction
        /// (for Granted and AlreadyGranted alike).</summary>
        public static GrantResult Grant(PlayerProgress p, string transactionId, string productId, double now = 0)
        {
            if (p == null || string.IsNullOrEmpty(transactionId)) return GrantResult.BadTransaction;
            var pack = CashPacks.Find(productId);
            if (pack == null) return GrantResult.UnknownProduct;
            var l = Of(p);
            if (l.Has(transactionId)) return GrantResult.AlreadyGranted;
            int add = pack.Value.Credits;
            long room = (long)int.MaxValue - Math.Max(0, p.Credits);
            if (add > room) add = (int)Math.Max(0, room);   // never wraps; a full wallet keeps the max
            p.Credits += add;
            p.Books.Record(add, LedgerCategory.Bonuses, "Cash top-up (App Store)", now);
            l.Granted.Add(transactionId);
            if (l.Granted.Count > KeepIds) l.Granted.RemoveRange(0, l.Granted.Count - KeepIds);
            l.CreditsBought += add;
            l.Purchases++;
            l.LastAt = now;
            return GrantResult.Granted;
        }

        public override Round9Block CloneBlock()
        {
            var c = (StoreLedger)MemberwiseClone();
            c.Granted = new List<string>(Granted);
            return c;
        }

        public override Dictionary<string, object> Encode()
        {
            var ids = new List<object>(Granted.Count);
            foreach (var g in Granted) ids.Add(g);
            return new Dictionary<string, object>
            {
                ["granted"] = ids, ["bought"] = CreditsBought, ["purchases"] = (long)Purchases, ["lastAt"] = LastAt,
            };
        }

        public override void Decode(Dictionary<string, object> d)
        {
            if (d == null) return;
            Granted = new List<string>();
            if (d.TryGetValue("granted", out var g) && g is List<object> list)
                foreach (var o in list)
                    if (o is string s && s.Length > 0 && s.Length <= 128 && Granted.Count < KeepIds) Granted.Add(s);
            CreditsBought = Math.Max(0, Num(d, "bought"));
            Purchases = (int)Math.Max(0, Math.Min(int.MaxValue, Num(d, "purchases")));
            LastAt = d.TryGetValue("lastAt", out var t) && t is double x && !double.IsNaN(x) && !double.IsInfinity(x) && x >= 0 ? x
                   : t is long lt && lt >= 0 ? lt : 0;
        }

        static long Num(Dictionary<string, object> d, string k)
        {
            if (!d.TryGetValue(k, out var o)) return 0;
            switch (o)
            {
                case long l: return l;
                case int i: return i;
                case double x when !double.IsNaN(x) && !double.IsInfinity(x): return (long)Math.Max(-1e15, Math.Min(1e15, x));
                default: return 0;
            }
        }
    }
}
