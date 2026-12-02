using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>One round-9 system's saved state. Each system (map, combat, movement, vehicles, loot, Game Center...)
    /// subclasses this in its own file and reaches it with <see cref="Round9State.Of{T}"/>; no shared file needs
    /// editing to add a block.</summary>
    public abstract class Round9Block
    {
        /// <summary>A deep copy.</summary>
        public abstract Round9Block CloneBlock();
        /// <summary>Plain JSON values only (string, bool, long/double, List&lt;object&gt;, Dictionary&lt;string, object&gt;).</summary>
        public abstract Dictionary<string, object> Encode();
        /// <summary>Must never throw: keep defaults for anything missing or damaged.</summary>
        public abstract void Decode(Dictionary<string, object> d);
        /// <summary>Called once when the block is first created for a save that didn't have it (seed from older data).</summary>
        public virtual void Migrate(PlayerProgress p) { }
    }

    /// <summary>
    /// Round 9: saved under "round9" in the Unity save (no schema bump). Holds one keyed block per system:
    ///
    ///   round9 = { "map": {...}, "combat": {...}, "loot": {...}, ... }
    ///
    /// Blocks are decoded lazily: a key read from disk stays as raw JSON until its system asks for it with
    /// <see cref="Of{T}"/>, and raw blocks are written back unchanged, so a block survives even in a build or
    /// test that never touches it.
    /// </summary>
    public sealed class Round9State
    {
        readonly Dictionary<string, Round9Block> live = new Dictionary<string, Round9Block>();
        readonly Dictionary<string, Dictionary<string, object>> raw = new Dictionary<string, Dictionary<string, object>>();

        /// <summary>The player's block for `key` (decoded from the save, or created fresh and migrated).</summary>
        public static T Of<T>(PlayerProgress p, string key) where T : Round9Block, new()
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            var r = p.Round9 ??= new Round9State();
            return r.Get<T>(key, p);
        }

        public T Get<T>(string key, PlayerProgress owner = null) where T : Round9Block, new()
        {
            if (live.TryGetValue(key, out var b))
            {
                if (b is T t) return t;
                throw new InvalidOperationException($"round9 block '{key}' is {b.GetType().Name}, not {typeof(T).Name}");
            }
            var block = new T();
            if (raw.TryGetValue(key, out var d))
            {
                try { block.Decode(d); } catch { block = new T(); }
                raw.Remove(key);
            }
            else if (owner != null)
            {
                block.Migrate(owner);
            }
            live[key] = block;
            return block;
        }

        public bool Has(string key) => live.ContainsKey(key) || raw.ContainsKey(key);

        public Round9State Clone()
        {
            var c = new Round9State();
            foreach (var kv in live) c.live[kv.Key] = kv.Value.CloneBlock();
            foreach (var kv in raw) c.raw[kv.Key] = kv.Value; // raw JSON is never mutated in place
            return c;
        }

        public Dictionary<string, object> Encode()
        {
            var d = new Dictionary<string, object>();
            foreach (var kv in raw) d[kv.Key] = kv.Value;
            foreach (var kv in live)
            {
                try { d[kv.Key] = kv.Value.Encode(); } catch { /* a broken encoder must not lose the rest of the save */ }
            }
            return d;
        }

        /// <summary>Null when the block is missing.</summary>
        public static Round9State Decode(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var r = new Round9State();
            foreach (var kv in d)
                if (kv.Value is Dictionary<string, object> block) r.raw[kv.Key] = block;
            return r;
        }
    }
}
