using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 9 combat save block (`Round9State.Of&lt;CombatState&gt;(progress, CombatState.Key)`): the carry permit, the
    /// weapons owned with their ammo and attachments, rare finds, body armour, the Heartline upgrades, every crew's
    /// standing and rep, product packages being carried (lost on death or arrest), stash raid cooldowns and counters.
    /// Weapons owned are kept on death and arrest; the street's `Inventory` is filled from here when the city is built.
    /// </summary>
    public sealed class CombatState : Round9Block
    {
        public const string Key = "combat";

        public bool Permit;
        /// <summary>Rounds owned per weapon (raw value); a weapon is owned while it has an entry, even at 0.</summary>
        public Dictionary<string, int> Ammo = new Dictionary<string, int>();
        public string Equipped;
        public Dictionary<string, int> Attach = new Dictionary<string, int>();
        /// <summary>Rare caches already opened ("rare.mansion.0", "rare.scatter.3"...).</summary>
        public HashSet<string> Found = new HashSet<string>();
        public int HeartlineLevel;
        public int Armor;
        /// <summary>Per crew (CrewDef.Key): rep points and stance (CrewStance).</summary>
        public Dictionary<string, int> Rep = new Dictionary<string, int>();
        public Dictionary<string, int> Stance = new Dictionary<string, int>();
        /// <summary>Product packages carried (sell only to a rival crew's contact). Lost when killed or busted.</summary>
        public int Product;
        /// <summary>Which crew the carried product came from (it only sells to that crew's rival).</summary>
        public string ProductFrom = "";
        /// <summary>Playtime seconds when each stash (anchor id) was last raided.</summary>
        public Dictionary<string, double> Raided = new Dictionary<string, double>();
        public int CrewJobs, Kills, PoliceDowned, Deaths, Busts, Raids, PackagesSold;

        public bool Owns(WeaponID w) => Ammo.ContainsKey(w.RawValue());
        public int AmmoOf(WeaponID w) => Ammo.TryGetValue(w.RawValue(), out var n) ? n : 0;
        public Attachment AttachmentsOf(WeaponID w) => Attach.TryGetValue(w.RawValue(), out var a) ? (Attachment)a : Attachment.None;
        public void SetAttachments(WeaponID w, Attachment a) => Attach[w.RawValue()] = (int)a;

        /// <summary>Most rounds carried for a weapon (the street's cap; an extended mag adds half).</summary>
        public int AmmoCap(WeaponID w)
        {
            if (Arms.Info(w).IsMelee) return 0;
            int max = w.Spec().MaxAmmo;
            return (AttachmentsOf(w) & Attachment.ExtendedMag) != 0 ? (int)Math.Round(max * 1.5, MidpointRounding.AwayFromZero) : max;
        }

        public void Give(WeaponID w, int ammo)
        {
            int had = AmmoOf(w);
            Ammo[w.RawValue()] = Arms.Info(w).IsMelee ? 0 : Math.Min(AmmoCap(w), had + Math.Max(0, ammo));
            if (string.IsNullOrEmpty(Equipped)) Equipped = w.RawValue();
        }

        public void AddAmmo(WeaponID w, int ammo)
        {
            if (!Owns(w)) return;
            Ammo[w.RawValue()] = Math.Min(AmmoCap(w), AmmoOf(w) + Math.Max(0, ammo));
        }

        public WeaponID? EquippedWeapon => WeaponIDExtensions.FromRaw(Equipped);

        public CrewStance StanceWith(string crew) => Stance.TryGetValue(crew, out var s) ? (CrewStance)s : CrewStance.Neutral;
        public void SetStance(string crew, CrewStance s) => Stance[crew] = (int)s;
        public int RepWith(string crew) => Rep.TryGetValue(crew, out var r) ? r : 0;
        public void AddRep(string crew, int n) => Rep[crew] = Math.Max(-100, Math.Min(1000, RepWith(crew) + n));

        /// <summary>Puts what's owned into the street's inventory (a fresh city, a respawn).</summary>
        public void Fill(Inventory inv)
        {
            inv.Ammo.Clear();
            inv.Capped.Clear();
            foreach (var kv in Ammo)
                if (WeaponIDExtensions.FromRaw(kv.Key) is WeaponID w) inv.Ammo[w.RawValue()] = Arms.Info(w).IsMelee ? 0 : kv.Value;
            inv.Armor = Armor;
            var eq = EquippedWeapon;
            inv.Equipped = eq != null && inv.Owns(eq.Value) ? eq : null;
        }

        /// <summary>Reads back what the street changed (rounds fired, guns picked up, armour soaked).</summary>
        public void Absorb(Inventory inv)
        {
            foreach (var kv in inv.Ammo)
            {
                if (WeaponIDExtensions.FromRaw(kv.Key) == null) continue;
                Ammo[kv.Key] = kv.Value;
            }
            Armor = inv.Armor;
            if (inv.Equipped is WeaponID w) Equipped = w.RawValue();
        }

        public override Round9Block CloneBlock()
        {
            var c = (CombatState)MemberwiseClone();
            c.Ammo = new Dictionary<string, int>(Ammo);
            c.Attach = new Dictionary<string, int>(Attach);
            c.Found = new HashSet<string>(Found);
            c.Rep = new Dictionary<string, int>(Rep);
            c.Stance = new Dictionary<string, int>(Stance);
            c.Raided = new Dictionary<string, double>(Raided);
            return c;
        }

        static Dictionary<string, object> Ints(Dictionary<string, int> d)
        {
            var o = new Dictionary<string, object>();
            foreach (var kv in d) o[kv.Key] = (long)kv.Value;
            return o;
        }

        static void ReadInts(Dictionary<string, object> src, string key, Dictionary<string, int> into)
        {
            if (!(src.Obj(key) is Dictionary<string, object> d)) return;
            foreach (var kv in d)
            {
                if (kv.Value is long l) into[kv.Key] = (int)l;
                else if (kv.Value is double x) into[kv.Key] = (int)x;
            }
        }

        public override Dictionary<string, object> Encode()
        {
            var found = new List<object>();
            foreach (var f in Found) found.Add(f);
            var raided = new Dictionary<string, object>();
            foreach (var kv in Raided) raided[kv.Key] = kv.Value;
            return new Dictionary<string, object>
            {
                ["permit"] = Permit,
                ["ammo"] = Ints(Ammo),
                ["equipped"] = Equipped ?? "",
                ["attach"] = Ints(Attach),
                ["found"] = found,
                ["heartline"] = (long)HeartlineLevel,
                ["armor"] = (long)Armor,
                ["rep"] = Ints(Rep),
                ["stance"] = Ints(Stance),
                ["product"] = (long)Product,
                ["productFrom"] = ProductFrom ?? "",
                ["raided"] = raided,
                ["crewJobs"] = (long)CrewJobs,
                ["kills"] = (long)Kills,
                ["policeDowned"] = (long)PoliceDowned,
                ["deaths"] = (long)Deaths,
                ["busts"] = (long)Busts,
                ["raids"] = (long)Raids,
                ["sold"] = (long)PackagesSold,
            };
        }

        public override void Decode(Dictionary<string, object> d)
        {
            if (d == null) return;
            Permit = d.Bool("permit");
            ReadInts(d, "ammo", Ammo);
            // Unknown weapons from a newer build are dropped, not kept as broken entries.
            var drop = new List<string>();
            foreach (var k in Ammo.Keys) if (WeaponIDExtensions.FromRaw(k) == null) drop.Add(k);
            foreach (var k in drop) Ammo.Remove(k);
            Equipped = d.Str("equipped", "");
            ReadInts(d, "attach", Attach);
            if (d.Arr("found") is List<object> f) foreach (var o in f) if (o is string s) Found.Add(s);
            HeartlineLevel = Math.Max(0, Math.Min(HeartlineRules.MaxLevel, d.Int("heartline")));
            Armor = Math.Max(0, Math.Min(GunShopRules.ArmorFull, d.Int("armor")));
            ReadInts(d, "rep", Rep);
            ReadInts(d, "stance", Stance);
            Product = Math.Max(0, d.Int("product"));
            ProductFrom = d.Str("productFrom", "");
            if (d.Obj("raided") is Dictionary<string, object> r)
                foreach (var kv in r) if (kv.Value is double x) Raided[kv.Key] = x; else if (kv.Value is long l) Raided[kv.Key] = l;
            CrewJobs = d.Int("crewJobs"); Kills = d.Int("kills"); PoliceDowned = d.Int("policeDowned");
            Deaths = d.Int("deaths"); Busts = d.Int("busts"); Raids = d.Int("raids"); PackagesSold = d.Int("sold");
        }
    }
}
