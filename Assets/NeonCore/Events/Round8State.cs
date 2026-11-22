using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 8: everything new in round 8, saved under "round8" in the Unity save (beside "round7"; no schema bump: a
    /// save without the block - schema ≤ 5, a round-7 save, the Swift import - gets a fresh one through `Migrate`).
    /// Like `Round7State` it is a `partial` class so other round-8 systems add their own blocks in their own files:
    ///
    ///   round8 = {
    ///     "events": { ... }          // Events/EventsState.cs: the city calendar, weather events, the Tidelight Festival,
    ///                                // the night market, the race league, the helicopter tally, stunt jumps, neon tags,
    ///                                // the landmark photo hunt
    ///     ... more blocks ...        // `partial class Round8State` + the `Round8Codec` hooks below
    ///   }
    ///
    /// Hooks (each optional; unimplemented ones compile away): `CloneExtra`, `EncodeExtra`, `DecodeExtra`, `MigrateExtra`.
    /// Decoding never throws: a missing or damaged block keeps its defaults.
    /// </summary>
    public sealed partial class Round8State
    {
        /// <summary>Phases 17-24: events, collectibles and the calendar.</summary>
        public EventsState Events = new EventsState();

        public Round8State Clone()
        {
            var c = (Round8State)MemberwiseClone();
            c.Events = (Events ?? new EventsState()).Clone();
            CloneExtra(c);
            return c;
        }

        /// <summary>Other round-8 blocks deep-copy their own fields into `c` here.</summary>
        partial void CloneExtra(Round8State c);

        /// <summary>A round-8 unlock (event paints, rewards) the player has.</summary>
        public bool Has(string tag) => Events != null && tag != null && Events.Unlocks.Contains(tag);

        /// <summary>The player's round-8 events block (created when missing).</summary>
        public static EventsState Of(PlayerProgress p)
        {
            var r = p.Round8 ??= new Round8State();
            return r.Events ??= new EventsState();
        }
    }

    /// <summary>The "round8" block of the Unity save.</summary>
    public static partial class Round8Codec
    {
        public static Dictionary<string, object> Encode(Round8State r)
        {
            r ??= new Round8State();
            var d = new Dictionary<string, object> { ["events"] = EventsCodec.Encode(r.Events ?? new EventsState()) };
            EncodeExtra(r, d);
            return d;
        }

        /// <summary>Null when the block is missing.</summary>
        public static Round8State Decode(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var r = new Round8State { Events = EventsCodec.Decode(d.Obj("events")) ?? new EventsState() };
            DecodeExtra(d, r);
            return r;
        }

        /// <summary>A save from before round 8: a fresh block, seeded from what the save already shows (race-series wins
        /// count toward this season's league points; landmarks found count as places to photograph next).</summary>
        public static void Migrate(PlayerProgress p)
        {
            p.Round8 ??= new Round8State();
            EventsCodec.Migrate(p);
            MigrateExtra(p);
        }

        static partial void EncodeExtra(Round8State r, Dictionary<string, object> d);
        static partial void DecodeExtra(Dictionary<string, object> d, Round8State r);
        static partial void MigrateExtra(PlayerProgress p);
    }
}
