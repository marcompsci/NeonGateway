using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 10: cash top-up rules (packs, the shortfall offer) and the purchase ledger (one grant per transaction,
    /// crash before/after the save, damaged blocks).</summary>
    public sealed class Store10Tests
    {
        public void TestPacksAreFixedConsumablesWithStableIds()
        {
            var ids = new HashSet<string>();
            int last = 0;
            foreach (var p in CashPacks.All)
            {
                Check.True(p.ProductId.StartsWith(CashPacks.Prefix), p.ProductId);
                Check.True(ids.Add(p.ProductId), "unique " + p.ProductId);
                Check.Greater(p.Credits, last, "packs grow");
                last = p.Credits;
                Check.True(p.ReferenceName.Length > 0 && p.ReferenceName.Length <= 64, "reference name");
                Check.True(p.DisplayName.Length > 0 && p.DisplayName.Length <= 30, "display name");
                Check.True(CashPacks.Find(p.ProductId) != null);
            }
            Check.True(CashPacks.All.Length >= 3 && CashPacks.All.Length <= 4, "3-4 packs");
            Check.True(CashPacks.Find("com.phoronomicstudios.neongetaway.cash.nope") == null);
            Check.True(CashPacks.Find(null) == null);
            Check.Equal(CashPacks.All.Length, CashPacks.ProductIds().Length);
        }

        public void TestShortfallOffersPacksThatCoverTheJob()
        {
            var l = new List<CashPack>();
            CashPacks.ForShortfall(800, l);
            Check.Equal(CashPacks.Shown, l.Count);
            Check.Equal(CashPacks.All[0].ProductId, l[0].ProductId, "smallest pack first");
            CashPacks.ForShortfall(CashPacks.All[1].Credits + 1, l);
            Check.Equal(CashPacks.All[2].ProductId, l[0].ProductId, "never a pack that can't pay for the job when one can");
            foreach (var p in l) Check.True(p.Credits > CashPacks.All[1].Credits);
            CashPacks.ForShortfall(10_000_000, l);
            Check.Equal(CashPacks.Shown, l.Count, "nothing covers: the biggest packs");
            Check.Equal(CashPacks.All[CashPacks.All.Length - 1].ProductId, l[l.Count - 1].ProductId);
        }

        public void TestGrantAddsCashOncePerTransaction()
        {
            var p = new PlayerProgress { Credits = 300 };
            var pack = CashPacks.All[1];
            Check.Equal(GrantResult.Granted, StoreLedger.Grant(p, "tx1", pack.ProductId, 50));
            Check.Equal(300 + pack.Credits, p.Credits);
            Check.Equal(GrantResult.AlreadyGranted, StoreLedger.Grant(p, "tx1", pack.ProductId, 51));
            Check.Equal(300 + pack.Credits, p.Credits, "no double grant");
            Check.Equal(GrantResult.Granted, StoreLedger.Grant(p, "tx2", pack.ProductId, 52));
            var l = StoreLedger.Of(p);
            Check.Equal(2, l.Purchases);
            Check.Equal(2L * pack.Credits, l.CreditsBought);
            Check.Equal(2 * pack.Credits, p.Books.Total(LedgerCategory.Bonuses), "in the books as a top-up");
            Check.Equal(GrantResult.UnknownProduct, StoreLedger.Grant(p, "tx3", "com.example.other", 0));
            Check.Equal(GrantResult.BadTransaction, StoreLedger.Grant(p, "", pack.ProductId, 0));
            Check.Equal(GrantResult.BadTransaction, StoreLedger.Grant(null, "tx4", pack.ProductId, 0));
            Check.Equal(300 + 2 * pack.Credits, p.Credits);
        }

        public void TestCrashAfterSaveDoesNotGrantTwice()
        {
            var p = new PlayerProgress();
            var pack = CashPacks.All[0];
            StoreLedger.Grant(p, "1000000123", pack.ProductId);
            // Saved, then the app died before the transaction was finished: the replay finds the id in the saved ledger.
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            Check.Equal(pack.Credits, back.Credits);
            Check.Equal(GrantResult.AlreadyGranted, StoreLedger.Grant(back, "1000000123", pack.ProductId));
            Check.Equal(pack.Credits, back.Credits);
        }

        public void TestCrashBeforeSaveGrantsOnReplay()
        {
            var saved = SaveCodec.Encode(new PlayerProgress { Credits = 40 });
            var live = SaveCodec.Decode(saved);
            var pack = CashPacks.All[2];
            StoreLedger.Grant(live, "1000000999", pack.ProductId);   // granted in memory, never saved, app died
            var relaunch = SaveCodec.Decode(saved);
            Check.Equal(GrantResult.Granted, StoreLedger.Grant(relaunch, "1000000999", pack.ProductId), "nothing lost");
            Check.Equal(40 + pack.Credits, relaunch.Credits);
        }

        public void TestFullWalletNeverWraps()
        {
            var p = new PlayerProgress { Credits = int.MaxValue - 10 };
            Check.Equal(GrantResult.Granted, StoreLedger.Grant(p, "big", CashPacks.All[3].ProductId));
            Check.Equal(int.MaxValue, p.Credits);
            Check.Equal(10L, StoreLedger.Of(p).CreditsBought, "only what fitted is counted");
        }

        public void TestLedgerKeepsRecentIdsAndClones()
        {
            var p = new PlayerProgress();
            for (int i = 0; i < StoreLedger.KeepIds + 20; i++) StoreLedger.Grant(p, "t" + i, CashPacks.All[0].ProductId);
            var l = StoreLedger.Of(p);
            Check.Equal(StoreLedger.KeepIds, l.Granted.Count);
            Check.True(l.Has("t" + (StoreLedger.KeepIds + 19)) && !l.Has("t0"));
            var c = (StoreLedger)l.CloneBlock();
            c.Granted.Add("x");
            Check.False(l.Has("x"), "deep clone");
        }

        public void TestDamagedLedgerDecodesSafely()
        {
            var l = new StoreLedger();
            l.Decode(new Dictionary<string, object>
            {
                ["granted"] = new List<object> { "ok", 5L, null, "", new string('x', 500) },
                ["bought"] = -9L, ["purchases"] = "many", ["lastAt"] = double.NaN,
            });
            Check.Equal(1, l.Granted.Count);
            Check.Equal(0L, l.CreditsBought);
            Check.Equal(0, l.Purchases);
            Check.Equal(0.0, l.LastAt);
            l.Decode(null);
            Check.Equal(1, l.Granted.Count, "null keeps what it had");
        }
    }
}
