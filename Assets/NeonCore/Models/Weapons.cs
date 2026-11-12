using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>Weapons in Port Aurora. Names and models are invented.</summary>
    public enum WeaponID { Bat, Pistol, Smg, Shotgun, Rifle }

    public static class WeaponIDExtensions
    {
        public static readonly WeaponID[] AllCases = { WeaponID.Bat, WeaponID.Pistol, WeaponID.Smg, WeaponID.Shotgun, WeaponID.Rifle };

        /// <summary>Swift raw value ("bat", "pistol", ...), used as the inventory/save key.</summary>
        public static string RawValue(this WeaponID w)
        {
            switch (w)
            {
                case WeaponID.Bat: return "bat";
                case WeaponID.Pistol: return "pistol";
                case WeaponID.Smg: return "smg";
                case WeaponID.Shotgun: return "shotgun";
                default: return "rifle";
            }
        }

        public static WeaponSpec Spec(this WeaponID w)
        {
            switch (w)
            {
                case WeaponID.Bat:
                    return new WeaponSpec(w, "Slugger bat", 1, 0.5, 52, Math.PI / 3, 0, 120, 0, 0, isMelee: true);
                case WeaponID.Pistol:
                    return new WeaponSpec(w, "Ember 9 pistol", 1, 0.35, 420, Math.PI / 6, 120, 300, 24, 40);
                case WeaponID.Smg:
                    return new WeaponSpec(w, "Rattler SMG", 1, 0.11, 360, Math.PI / 7, 300, 900, 60, 90);
                case WeaponID.Shotgun:
                    return new WeaponSpec(w, "Breaker shotgun", 4, 0.85, 230, Math.PI / 4, 40, 1200, 8, 80);
                default:
                    return new WeaponSpec(w, "Longshot rifle", 3, 1.2, 620, Math.PI / 10, 60, 1600, 10, 100);
            }
        }

        /// <summary>One-line description for the onboarding picker and the store.</summary>
        public static string Pitch(this WeaponID w)
        {
            switch (w)
            {
                case WeaponID.Bat: return "Close up and quiet. Never runs out.";
                case WeaponID.Pistol: return "Reliable all-rounder. Easy to find ammo for.";
                case WeaponID.Smg: return "Sprays fast at mid range. Eats ammo.";
                case WeaponID.Shotgun: return "Huge hit up close. Slow to fire again.";
                default: return "Reaches across a whole block. Slow and steady.";
            }
        }
    }

    public readonly struct WeaponSpec : IEquatable<WeaponSpec>
    {
        public readonly WeaponID Id;
        public readonly string Name;
        /// <summary>Damage per hit. A bystander drops at 1; a patrol cruiser takes `Patrol.MaxHealth`.</summary>
        public readonly int Damage;
        /// <summary>Seconds between shots (or swings) while FIRE is held.</summary>
        public readonly double FireInterval;
        /// <summary>How far a shot reaches, points.</summary>
        public readonly double Range;
        /// <summary>Auto-aim: the nearest target within this angle either side of facing is hit.</summary>
        public readonly double AimHalfAngle;
        /// <summary>Most ammo a full (non-starter) gun can carry. 0 for melee.</summary>
        public readonly int MaxAmmo;
        public readonly int Price;
        public readonly int AmmoPack;
        public readonly int AmmoPrice;
        /// <summary>Melee weapons never use ammo and never leave tracers.</summary>
        public readonly bool IsMelee;

        public WeaponSpec(WeaponID id, string name, int damage, double fireInterval, double range, double aimHalfAngle,
                          int maxAmmo, int price, int ammoPack, int ammoPrice, bool isMelee = false)
        {
            Id = id;
            Name = name;
            Damage = damage;
            FireInterval = fireInterval;
            Range = range;
            AimHalfAngle = aimHalfAngle;
            MaxAmmo = maxAmmo;
            Price = price;
            AmmoPack = ammoPack;
            AmmoPrice = ammoPrice;
            IsMelee = isMelee;
        }

        public bool Equals(WeaponSpec o) =>
            Id == o.Id && Name == o.Name && Damage == o.Damage && FireInterval == o.FireInterval && Range == o.Range
            && AimHalfAngle == o.AimHalfAngle && MaxAmmo == o.MaxAmmo && Price == o.Price && AmmoPack == o.AmmoPack
            && AmmoPrice == o.AmmoPrice && IsMelee == o.IsMelee;
        public override bool Equals(object obj) => obj is WeaponSpec o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, Damage, FireInterval, Range, MaxAmmo);
    }

    /// <summary>What the player carries. A weapon is owned while it has an entry, even at 0 ammo.
    /// A starter gun is capped at `StarterAmmoCap` rounds until modded or replaced.</summary>
    public sealed class Inventory : IEquatable<Inventory>
    {
        public const int StarterAmmoCap = 35;

        /// <summary>Ammo per owned weapon, keyed by `WeaponID.RawValue()`.</summary>
        public Dictionary<string, int> Ammo = new Dictionary<string, int>();
        public WeaponID? Equipped;
        /// <summary>Starter guns still held to `StarterAmmoCap`.</summary>
        public HashSet<string> Capped = new HashSet<string>();
        /// <summary>Workbench builds per weapon, keyed by `WeaponID.RawValue()`.</summary>
        public Dictionary<string, GunBuild> Builds = new Dictionary<string, GunBuild>();
        /// <summary>Body armour left (0...`Armor.Full`): takes hits before health does.</summary>
        public int Armor;

        public Inventory() { }

        public Inventory Clone()
        {
            var c = new Inventory
            {
                Ammo = new Dictionary<string, int>(Ammo),
                Equipped = Equipped,
                Capped = new HashSet<string>(Capped),
                Armor = Armor,
            };
            foreach (var kv in Builds) c.Builds[kv.Key] = kv.Value.Clone();
            return c;
        }

        /// <summary>The weapon as built: base stats changed by its installed parts.</summary>
        public WeaponSpec SpecFor(WeaponID w) => BuildFor(w).Apply(w.Spec());

        public GunBuild BuildFor(WeaponID w) => Builds.TryGetValue(w.RawValue(), out var b) ? b : new GunBuild();

        public List<WeaponID> Owned => WeaponIDExtensions.AllCases.Where(w => Ammo.ContainsKey(w.RawValue())).ToList();

        public bool Owns(WeaponID w) => Ammo.ContainsKey(w.RawValue());

        public int AmmoFor(WeaponID w) => Ammo.TryGetValue(w.RawValue(), out var n) ? n : 0;

        public bool IsCapped(WeaponID w) => Capped.Contains(w.RawValue());

        /// <summary>Most rounds this weapon can carry right now.</summary>
        public int AmmoCap(WeaponID w)
        {
            if (w.Spec().IsMelee) return 0;
            int max = SpecFor(w).MaxAmmo;
            return IsCapped(w) ? Math.Min(StarterAmmoCap, max) : max;
        }

        /// <summary>Can this weapon be used right now (melee always; guns with ammo)?</summary>
        public bool IsLoaded(WeaponID w) => Owns(w) && (w.Spec().IsMelee || AmmoFor(w) > 0);

        /// <summary>The player's first weapon. Guns start full but capped at 35 rounds.</summary>
        public void AddStarter(WeaponID w)
        {
            if (w.Spec().IsMelee)
            {
                Ammo[w.RawValue()] = 0;
            }
            else
            {
                Capped.Add(w.RawValue());
                Ammo[w.RawValue()] = AmmoCap(w);
            }
            Equipped = w;
        }

        /// <summary>Adds ammo (and the weapon, if new) within the current cap. Equips it if nothing usable is.</summary>
        public void Add(WeaponID w, int amount)
        {
            Ammo[w.RawValue()] = Math.Min(AmmoCap(w), AmmoFor(w) + Math.Max(0, amount));
            if (Equipped == null || !IsLoaded(Equipped.Value)) Equipped = w;
        }

        /// <summary>A new gun in hand (bought, found or taken): any starter cap on that gun comes off.</summary>
        public void Acquire(WeaponID w, int amount)
        {
            Capped.Remove(w.RawValue());
            Add(w, amount);
        }

        /// <summary>Hands a weapon over. Returns the ammo it had, or null if not owned.</summary>
        public int? Lose(WeaponID w)
        {
            if (!Owns(w)) return null;
            int left = AmmoFor(w);
            Ammo.Remove(w.RawValue());
            Capped.Remove(w.RawValue());
            if (Equipped == w)
            {
                var owned = Owned;
                WeaponID? next = null;
                foreach (var o in owned)
                {
                    if (IsLoaded(o) && !o.Spec().IsMelee) { next = o; break; }
                }
                if (next == null && owned.Count > 0) next = owned[0];
                Equipped = next;
            }
            return left;
        }

        /// <summary>The gun a knocked-out player drops: the one in hand if it's a gun, else their priciest gun.</summary>
        public WeaponID? Droppable
        {
            get
            {
                if (Equipped is WeaponID w && !w.Spec().IsMelee) return w;
                WeaponID? best = null;
                foreach (var o in Owned)
                {
                    if (o.Spec().IsMelee) continue;
                    if (best == null || best.Value.Spec().Price < o.Spec().Price) best = o;
                }
                return best;
            }
        }

        /// <summary>The Extended Mag mod: lifts the starter cap.</summary>
        public void Uncap(WeaponID w) => Capped.Remove(w.RawValue());

        /// <summary>Uses one round of the equipped weapon (melee never runs out). False if it can't fire.</summary>
        public bool ConsumeRound()
        {
            if (!(Equipped is WeaponID w) || !Owns(w)) return false;
            if (w.Spec().IsMelee) return true;
            if (AmmoFor(w) <= 0) return false;
            Ammo[w.RawValue()] = AmmoFor(w) - 1;
            return true;
        }

        /// <summary>Puts a particular weapon in hand. False if it isn't owned or is empty.</summary>
        public bool Equip(WeaponID w)
        {
            if (!IsLoaded(w)) return false;
            Equipped = w;
            return true;
        }

        /// <summary>Next usable weapon after the equipped one; stays put if there's none.</summary>
        public void Cycle()
        {
            var loaded = Owned.Where(IsLoaded).ToList();
            if (loaded.Count == 0) return;
            int i = Equipped is WeaponID current ? loaded.IndexOf(current) : -1;
            Equipped = i >= 0 ? loaded[(i + 1) % loaded.Count] : loaded[0];
        }

        /// <summary>After running dry, switch to another loaded gun, else to a melee weapon.</summary>
        public void SwitchIfEmpty()
        {
            if (!(Equipped is WeaponID w) || IsLoaded(w)) return;
            var owned = Owned;
            foreach (var o in owned)
            {
                if (!o.Spec().IsMelee && IsLoaded(o)) { Equipped = o; return; }
            }
            foreach (var o in owned)
            {
                if (o.Spec().IsMelee) { Equipped = o; return; }
            }
        }

        public bool CanFire => Equipped is WeaponID w && IsLoaded(w);

        public bool Equals(Inventory o)
        {
            if (o is null) return false;
            return Equipped == o.Equipped && Armor == o.Armor
                && Ammo.Count == o.Ammo.Count && Ammo.All(kv => o.Ammo.TryGetValue(kv.Key, out var v) && v == kv.Value)
                && Capped.SetEquals(o.Capped)
                && Builds.Count == o.Builds.Count
                && Builds.All(kv => o.Builds.TryGetValue(kv.Key, out var b) && b.Equals(kv.Value));
        }
        public override bool Equals(object obj) => obj is Inventory o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Equipped, Armor, Ammo.Count);
    }

    public enum GunSlot { Barrel, Magazine, Grip }

    /// <summary>One part on the Workbench.</summary>
    public enum GunPart { LongBarrel, ShortBarrel, ExtendedMag, SteadyGrip, QuickGrip }

    public static class GunPartExtensions
    {
        public static GunSlot Slot(this GunPart p)
        {
            switch (p)
            {
                case GunPart.LongBarrel:
                case GunPart.ShortBarrel: return GunSlot.Barrel;
                case GunPart.ExtendedMag: return GunSlot.Magazine;
                default: return GunSlot.Grip;
            }
        }

        public static string Name(this GunPart p)
        {
            switch (p)
            {
                case GunPart.LongBarrel: return "Long barrel";
                case GunPart.ShortBarrel: return "Snub barrel";
                case GunPart.ExtendedMag: return "Extended mag";
                case GunPart.SteadyGrip: return "Steady grip";
                default: return "Quick grip";
            }
        }

        public static int Price(this GunPart p)
        {
            switch (p)
            {
                case GunPart.LongBarrel:
                case GunPart.ShortBarrel: return 200;
                case GunPart.ExtendedMag: return 250;
                default: return 180;
            }
        }

        /// <summary>Melee weapons only take a finish.</summary>
        public static bool Fits(this GunPart p, WeaponID w) => !w.Spec().IsMelee;
    }

    /// <summary>A gun as built at the Workbench: one part per slot plus a paint finish.</summary>
    public sealed class GunBuild : IEquatable<GunBuild>
    {
        public const int FinishCount = 8;
        public const int FinishPrice = 60;

        public GunPart? Barrel;
        public GunPart? Magazine;
        public GunPart? Grip;
        public int Finish;
        /// <summary>Parts bought for this gun; swapping between them is free.</summary>
        public HashSet<GunPart> Owned = new HashSet<GunPart>();

        public GunBuild Clone() => new GunBuild
        {
            Barrel = Barrel, Magazine = Magazine, Grip = Grip, Finish = Finish,
            Owned = new HashSet<GunPart>(Owned),
        };

        public GunPart? Installed(GunSlot slot) =>
            slot == GunSlot.Barrel ? Barrel : slot == GunSlot.Magazine ? Magazine : Grip;

        public void Install(GunPart? part, GunSlot slot)
        {
            switch (slot)
            {
                case GunSlot.Barrel: Barrel = part; break;
                case GunSlot.Magazine: Magazine = part; break;
                default: Grip = part; break;
            }
        }

        /// <summary>Base stats changed by the installed parts.</summary>
        public WeaponSpec Apply(WeaponSpec b)
        {
            if (b.IsMelee) return b;
            double range = b.Range, interval = b.FireInterval, aim = b.AimHalfAngle;
            int maxAmmo = b.MaxAmmo;
            if (Barrel == GunPart.LongBarrel) { range *= 1.3; interval *= 1.1; }
            else if (Barrel == GunPart.ShortBarrel) { range *= 0.8; interval *= 0.85; }
            if (Magazine == GunPart.ExtendedMag) maxAmmo = (int)Math.Round(maxAmmo * 1.5, MidpointRounding.AwayFromZero);
            if (Grip == GunPart.SteadyGrip) aim *= 1.4;
            else if (Grip == GunPart.QuickGrip) { interval *= 0.85; aim *= 0.9; }
            return new WeaponSpec(b.Id, b.Name, b.Damage, interval, range, aim, maxAmmo, b.Price, b.AmmoPack,
                                  b.AmmoPrice, b.IsMelee);
        }

        public bool Equals(GunBuild o) =>
            o != null && Barrel == o.Barrel && Magazine == o.Magazine && Grip == o.Grip && Finish == o.Finish
            && Owned.SetEquals(o.Owned);
        public override bool Equals(object obj) => obj is GunBuild o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Barrel, Magazine, Grip, Finish);
    }
}
