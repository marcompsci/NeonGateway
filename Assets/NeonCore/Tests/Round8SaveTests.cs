using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 8: atomic saves, the last good backup per key, and recovery from damaged or half-written saves.</summary>
    public sealed class Round8SaveTests
    {
        const string Key = "neon.unity.slot1.v1";

        static string Progress(int credits)
        {
            var p = new PlayerProgress { Credits = credits };
            return SaveCodec.Encode(p);
        }

        static string Slot(int credits) => Json.Write(new Dictionary<string, object> { ["v"] = 1, ["progress"] = Progress(credits) });

        public void TestCommitWritesAndReadsBack()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            Check.True(SaveVault.Commit(store, Key, Slot(100), SaveVault.IsSlotEnvelope, out var err), err);
            Check.Equal(Slot(100), store.Read(Key));
            Check.Equal("", store.Read(Key + SaveVault.TempSuffix), "temp emptied after the swap");
            Check.True(string.IsNullOrEmpty(store.Read(Key + SaveVault.BackupSuffix)), "no backup on a first save");
        }

        public void TestSecondCommitKeepsTheLastGoodAsBackup()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            SaveVault.Commit(store, Key, Slot(100), SaveVault.IsSlotEnvelope, out _);
            SaveVault.Commit(store, Key, Slot(250), SaveVault.IsSlotEnvelope, out _);
            Check.Equal(Slot(250), store.Read(Key));
            Check.Equal(Slot(100), store.Read(Key + SaveVault.BackupSuffix));
        }

        public void TestUnparseableSaveIsRefusedAndOldKept()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            SaveVault.Commit(store, Key, Slot(100), SaveVault.IsSlotEnvelope, out _);
            var broken = Slot(999).Substring(0, 40);
            Check.False(SaveVault.Commit(store, Key, broken, SaveVault.IsSlotEnvelope, out var err));
            Check.NotNull(err);
            Check.Equal(Slot(100), store.Read(Key), "the good save stays");
            Check.Equal(1, SaveVault.Refused);
        }

        public void TestCorruptSaveRecoversFromBackup()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            SaveVault.Commit(store, Key, Slot(100), SaveVault.IsSlotEnvelope, out _);
            SaveVault.Commit(store, Key, Slot(250), SaveVault.IsSlotEnvelope, out _);
            // The disk mangles the newest save after it was written.
            store.Data[Key] = "{\"v\":1,\"progress\":\"{\\\"credits\\\":25";
            SaveVault.ResetForTest();   // a fresh launch: nothing remembered
            var text = SaveVault.Load(store, Key, SaveVault.IsSlotEnvelope, out var result);
            Check.Equal(SaveVault.LoadResult.RecoveredFromBackup, result);
            Check.Equal(Slot(100), text);
            Check.Equal(Slot(100), store.Read(Key), "the backup is put back in place");
            Check.True(store.Read(Key + SaveVault.CorruptSuffix).StartsWith("{\"v\":1"), "the damaged copy is kept aside");
            var env = Json.ParseObject(text);
            Check.Equal(100, SaveCodec.Decode(env.Str("progress")).Credits);
        }

        public void TestInterruptedCommitRecoversFromTemp()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            SaveVault.Commit(store, Key, Slot(100), SaveVault.IsSlotEnvelope, out _);
            // Killed after the temp copy was written, while the main key was being overwritten (truncated).
            store.Data[Key + SaveVault.TempSuffix] = Slot(300);
            store.Data[Key] = "{\"v\":1,\"pro";
            SaveVault.ResetForTest();
            var text = SaveVault.Load(store, Key, SaveVault.IsSlotEnvelope, out var result);
            Check.Equal(SaveVault.LoadResult.RecoveredFromTemp, result);
            Check.Equal(Slot(300), text, "the newest finished copy wins");
        }

        public void TestFirstSaveKilledBeforeSwapRecoversFromTemp()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            store.Data[Key + SaveVault.TempSuffix] = Slot(40);
            var text = SaveVault.Load(store, Key, SaveVault.IsSlotEnvelope, out var result);
            Check.Equal(SaveVault.LoadResult.RecoveredFromTemp, result);
            Check.Equal(Slot(40), store.Read(Key));
        }

        public void TestCorruptWithNoBackupReportsCorrupt()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            store.Data[Key] = "garbage";
            var text = SaveVault.Load(store, Key, SaveVault.IsSlotEnvelope, out var result);
            Check.Equal(SaveVault.LoadResult.Corrupt, result);
            Check.Null(text);
            Check.Equal("garbage", store.Read(Key + SaveVault.CorruptSuffix));
        }

        public void TestDeletedSlotClearsBackupAndStaysDeleted()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            SaveVault.Commit(store, Key, Slot(100), SaveVault.IsSlotEnvelope, out _);
            SaveVault.Commit(store, Key, Slot(200), SaveVault.IsSlotEnvelope, out _);
            Check.True(SaveVault.Commit(store, Key, "", SaveVault.IsSlotEnvelope, out _));
            Check.Equal("", store.Read(Key));
            Check.Equal("", store.Read(Key + SaveVault.BackupSuffix));
            SaveVault.ResetForTest();
            var text = SaveVault.Load(store, Key, SaveVault.IsSlotEnvelope, out var result);
            Check.Equal(SaveVault.LoadResult.Empty, result);
            Check.Equal("", text);
        }

        public void TestFailedStoreWriteKeepsOldSave()
        {
            SaveVault.ResetForTest();
            var store = new MemoryKeyStore();
            SaveVault.Commit(store, Key, Slot(100), SaveVault.IsSlotEnvelope, out _);
            store.FailWrites = true;
            Check.False(SaveVault.Commit(store, Key, Slot(500), SaveVault.IsSlotEnvelope, out var err));
            Check.NotNull(err);
            store.FailWrites = false;
            Check.Equal(Slot(100), store.Read(Key));
        }

        public void TestPlainJsonVerifierForProgressAndSettings()
        {
            Check.True(SaveVault.IsJsonObject(Progress(5)));
            Check.True(SaveVault.IsJsonObject(SaveCodec.EncodeSettings(new GameSettings())));
            Check.False(SaveVault.IsJsonObject("[1,2]"));
            Check.False(SaveVault.IsJsonObject(""));
            Check.False(SaveVault.IsSlotEnvelope(Progress(5)), "a bare progress blob isn't a slot");
        }
    }
}
