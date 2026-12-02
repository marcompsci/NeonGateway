using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 9: the keyed per-system save blocks and the state anchors contract.</summary>
    public sealed class Round9StateTests
    {
        sealed class Probe : Round9Block
        {
            public long Count;
            public bool Migrated;
            public override Round9Block CloneBlock() => (Probe)MemberwiseClone();
            public override Dictionary<string, object> Encode() => new Dictionary<string, object> { ["count"] = Count };
            public override void Decode(Dictionary<string, object> d) { if (d.TryGetValue("count", out var v) && v is long n) Count = n; else if (v is double x) Count = (long)x; }
            public override void Migrate(PlayerProgress p) { Migrated = true; Count = p.Credits; }
        }

        public void TestFreshBlockIsMigratedOnce()
        {
            var p = new PlayerProgress { Credits = 77 };
            var b = Round9State.Of<Probe>(p, "probe");
            Check.True(b.Migrated);
            Check.Equal(77L, b.Count);
            Check.True(ReferenceEquals(b, Round9State.Of<Probe>(p, "probe")), "same block on the second ask");
        }

        public void TestRoundTripThroughTheSave()
        {
            var p = new PlayerProgress();
            Round9State.Of<Probe>(p, "probe").Count = 42;
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            Check.True(back != null);
            var b = Round9State.Of<Probe>(back, "probe");
            Check.Equal(42L, b.Count);
            Check.False(b.Migrated, "decoded, not migrated");
        }

        public void TestUntouchedBlocksSurviveASave()
        {
            var p = new PlayerProgress();
            Round9State.Of<Probe>(p, "other").Count = 9;
            var once = SaveCodec.Decode(SaveCodec.Encode(p));      // "other" stays raw here
            var twice = SaveCodec.Decode(SaveCodec.Encode(once));
            Check.Equal(9L, Round9State.Of<Probe>(twice, "other").Count);
        }

        public void TestCloneIsDeep()
        {
            var p = new PlayerProgress();
            Round9State.Of<Probe>(p, "probe").Count = 1;
            var c = p.Clone();
            Round9State.Of<Probe>(c, "probe").Count = 2;
            Check.Equal(1L, Round9State.Of<Probe>(p, "probe").Count);
        }

        public void TestOldSaveWithoutRound9Loads()
        {
            var p = new PlayerProgress { Credits = 5 };
            var json = SaveCodec.Encode(p).Replace("\"round9\"", "\"round9_gone\"");
            var back = SaveCodec.Decode(json);
            Check.True(back != null && back.Round9 != null);
            Check.Equal(5L, Round9State.Of<Probe>(back, "probe").Count);
        }

        public void TestAnchorsFallBackAndRegister()
        {
            StateAnchors.ClearRegistered();
            Check.True(StateAnchors.Count(AnchorKind.Junkyard) >= 1);
            var fallback = StateAnchors.Get(AnchorKind.Junkyard);
            StateAnchors.Register(new StateAnchor(AnchorKind.Junkyard, 0, "Test yard", "Test", new Vec2(1, 2)));
            Check.Equal("Test yard", StateAnchors.Get(AnchorKind.Junkyard).Name);
            Check.Equal(1, StateAnchors.Count(AnchorKind.Junkyard));
            StateAnchors.ClearRegistered();
            Check.Equal(fallback.Name, StateAnchors.Get(AnchorKind.Junkyard).Name);
        }
    }
}
