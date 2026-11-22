using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 7 (schema 5): everything new in round 7, saved under "round7" in the Unity save. It is a `partial` class so
    /// each round-7 system adds its own block in its own file without editing the others:
    ///
    ///   round7 = {
    ///     "hustle": { ... }          // Hustle/HustleState.cs: rideshare, street soccer, coaching, skate comps, house
    ///                                // flips, staff, the food truck, fuel stats, the business dashboard
    ///     ... more blocks ...        // e.g. the friends / dog / challenges system (its own partial file)
    ///   }
    ///
    /// To add a block from another file: declare `public sealed partial class Round7State { public MyState Mine = new MyState(); }`
    /// and implement the partial hooks below in `partial class Round7State` / `static partial class Round7Codec`
    /// (`CloneExtra`, `EncodeExtra`, `DecodeExtra`, `MigrateExtra`). Each hook is optional; unimplemented hooks compile away.
    /// Decoding never throws: a missing or damaged block keeps its defaults.
    /// </summary>
    public sealed partial class Round7State
    {
        /// <summary>The side hustles and the business additions (phases 17-24).</summary>
        public HustleState Hustle = new HustleState();

        public Round7State Clone()
        {
            var c = (Round7State)MemberwiseClone();
            c.Hustle = Hustle.Clone();
            CloneExtra(c);
            return c;
        }

        /// <summary>Other round-7 blocks deep-copy their own fields into `c` here.</summary>
        partial void CloneExtra(Round7State c);
    }

    /// <summary>The "round7" block of the Unity save (schema 5).</summary>
    public static partial class Round7Codec
    {
        public static Dictionary<string, object> Encode(Round7State r)
        {
            r ??= new Round7State();
            var d = new Dictionary<string, object> { ["hustle"] = HustleCodec.Encode(r.Hustle) };
            EncodeExtra(r, d);
            return d;
        }

        /// <summary>Null when the block is missing.</summary>
        public static Round7State Decode(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var r = new Round7State { Hustle = HustleCodec.Decode(d.Obj("hustle")) ?? new HustleState() };
            DecodeExtra(d, r);
            return r;
        }

        /// <summary>A save from before round 7 (schema ≤ 4, or the Swift import): a fresh block, seeded from what the
        /// save already shows (every owned car starts with a full tank; a taco-truck owner already has the truck).</summary>
        public static void Migrate(PlayerProgress p)
        {
            p.Round7 ??= new Round7State();
            HustleCodec.Migrate(p);
            MigrateExtra(p);
        }

        static partial void EncodeExtra(Round7State r, Dictionary<string, object> d);
        static partial void DecodeExtra(Dictionary<string, object> d, Round7State r);
        static partial void MigrateExtra(PlayerProgress p);
    }
}
