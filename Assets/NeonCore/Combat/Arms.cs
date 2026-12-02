using System;

namespace NeonCore
{
    /// <summary>Round 9: what kind of weapon it is (the wheel's sectors, the shop's shelves, the hold pose).</summary>
    public enum WeaponClass { Melee, Pistol, Revolver, Smg, Shotgun, Rifle, Marksman }

    /// <summary>Where a weapon rides when it isn't in the hands.</summary>
    public enum HolsterSlot { None, Hip, Back, Belt }

    /// <summary>Where a rare variant is found (never in a shop).</summary>
    public enum RareSource { None, Mansion, MountainCabin, Scatter, Secret }

    /// <summary>Gun-shop attachments (bit flags on a weapon's build).</summary>
    [Flags]
    public enum Attachment { None = 0, Scope = 1, Grip = 2, ExtendedMag = 4, Suppressor = 8 }

    /// <summary>
    /// Round 9 handling for every weapon: the maker and model (all invented), the class, magazine and reload, spread
    /// (degrees, hip and aimed), bloom while firing, recoil that kicks the camera and recovers, the aimed zoom and how
    /// it's held. Damage here is in "health points" of a 100-point body (crew members, the player's own health is
    /// `City.MaxHealth`); the sim-level damage that knocks down bystanders and officers stays `WeaponSpec.Damage`.
    /// </summary>
    public readonly struct ArmsInfo
    {
        public readonly WeaponID Id;
        public readonly WeaponClass Class;
        public readonly string Maker, Model;
        /// <summary>Health points per hit (per pellet for shotguns).</summary>
        public readonly float Damage;
        public readonly int Pellets;
        /// <summary>Rounds per magazine (0 for melee).</summary>
        public readonly int Magazine;
        public readonly float ReloadSeconds;
        /// <summary>Cone half-angles in degrees: from the hip, aimed down the sights.</summary>
        public readonly float HipSpread, AdsSpread;
        /// <summary>Degrees added per shot, the cap, and how fast it settles (deg/s).</summary>
        public readonly float Bloom, BloomMax, BloomRecover;
        /// <summary>Degrees added while moving at full speed.</summary>
        public readonly float MoveSpread;
        /// <summary>Camera kick per shot (degrees up, degrees either side) and recovery speed (1/s).</summary>
        public readonly float KickPitch, KickYaw, KickRecover;
        /// <summary>Field-of-view multiplier aimed (smaller = more zoom).</summary>
        public readonly float AdsZoom;
        /// <summary>Holds the trigger to keep firing.</summary>
        public readonly bool Automatic;
        public readonly bool TwoHanded;
        public readonly HolsterSlot Slot;
        public readonly RareSource Rare;
        /// <summary>Which attachments fit.</summary>
        public readonly Attachment Fits;
        /// <summary>Metres the barrel reaches from the grip (muzzle point for the 3D model).</summary>
        public readonly float Length;

        public ArmsInfo(WeaponID id, WeaponClass cls, string maker, string model, float damage, int pellets, int magazine,
                        float reload, float hip, float ads, float bloom, float bloomMax, float bloomRecover, float move,
                        float kickPitch, float kickYaw, float kickRecover, float zoom, bool auto, bool twoHanded,
                        HolsterSlot slot, RareSource rare, Attachment fits, float length)
        {
            Id = id; Class = cls; Maker = maker; Model = model; Damage = damage; Pellets = pellets; Magazine = magazine;
            ReloadSeconds = reload; HipSpread = hip; AdsSpread = ads; Bloom = bloom; BloomMax = bloomMax;
            BloomRecover = bloomRecover; MoveSpread = move; KickPitch = kickPitch; KickYaw = kickYaw;
            KickRecover = kickRecover; AdsZoom = zoom; Automatic = auto; TwoHanded = twoHanded; Slot = slot; Rare = rare;
            Fits = fits; Length = length;
        }

        public bool IsMelee => Class == WeaponClass.Melee;
        public bool IsRare => Rare != RareSource.None;
        public string FullName => Maker + " " + Model;
    }

    public static class Arms
    {
        public const Attachment PistolFits = Attachment.ExtendedMag | Attachment.Suppressor;
        public const Attachment LongFits = Attachment.Scope | Attachment.Grip | Attachment.ExtendedMag | Attachment.Suppressor;

        static readonly ArmsInfo[] table =
        {
            //          id                      class                  maker               model            dmg pel mag reload hip  ads  bloom max  rec  move  kickP kickY rec  zoom  auto   2h     slot              rare                     fits                                     len
            new ArmsInfo(WeaponID.Bat,          WeaponClass.Melee,    "Riverbend",        "Slugger",       45, 1,  0, 0,    0,   0,   0,   0,   0,   0,    0,    0,    0,   1f,   false, true,  HolsterSlot.Back, RareSource.None,         Attachment.None,                         0.82f),
            new ArmsInfo(WeaponID.Pistol,       WeaponClass.Pistol,   "Corvane Arms",     "Ember 9",       26, 1, 15, 1.3f, 2.2f, 0.7f, 0.9f, 4f, 9f,  2.2f, 2.2f, 0.7f, 9f,  0.82f, false, false, HolsterSlot.Hip,  RareSource.None,         PistolFits,                              0.2f),
            new ArmsInfo(WeaponID.Smg,          WeaponClass.Smg,      "Ostrel Works",     "Rattler",       18, 1, 30, 1.8f, 3.2f, 1.3f, 0.55f, 5f, 8f, 2.6f, 1.1f, 0.6f, 11f, 0.78f, true,  true,  HolsterSlot.Back, RareSource.None,         LongFits,                                0.45f),
            new ArmsInfo(WeaponID.Shotgun,      WeaponClass.Shotgun,  "Halloran Tooling", "Breaker",       16, 8,  6, 2.6f, 5.5f, 4.2f, 1.2f, 4f, 5f,  1.6f, 4.5f, 1.2f, 6f,  0.86f, false, true,  HolsterSlot.Back, RareSource.None,         Attachment.Grip | Attachment.ExtendedMag, 0.78f),
            new ArmsInfo(WeaponID.Rifle,        WeaponClass.Rifle,    "Sable Ridge",      "Longshot",      58, 1,  8, 2.4f, 2.6f, 0.25f, 1.6f, 4f, 5f, 3.2f, 3.6f, 0.8f, 6f,  0.62f, false, true,  HolsterSlot.Back, RareSource.None,         LongFits,                                0.9f),
            new ArmsInfo(WeaponID.TireIron,     WeaponClass.Melee,    "Tidewell",         "Lug wrench",    38, 1,  0, 0,    0,   0,   0,   0,   0,   0,    0,    0,    0,   1f,   false, false, HolsterSlot.Belt, RareSource.None,         Attachment.None,                         0.5f),
            new ArmsInfo(WeaponID.CompactPistol,WeaponClass.Pistol,   "Corvane Arms",     "Wren 380",      20, 1, 10, 1.1f, 2.6f, 0.9f, 0.8f, 4f, 10f, 2.0f, 1.6f, 0.6f, 11f, 0.86f, false, false, HolsterSlot.Hip,  RareSource.None,         PistolFits,                              0.16f),
            new ArmsInfo(WeaponID.HeavyPistol,  WeaponClass.Pistol,   "Marrow & Finch",   "Brakeman 45",   38, 1,  7, 1.5f, 2.4f, 0.6f, 1.5f, 4.5f, 7f, 2.4f, 3.8f, 1.0f, 7f,  0.8f,  false, false, HolsterSlot.Hip,  RareSource.None,         PistolFits,                              0.22f),
            new ArmsInfo(WeaponID.Revolver,     WeaponClass.Revolver, "Marrow & Finch",   "Thunderhead",   52, 1,  6, 2.6f, 2.2f, 0.45f, 2.0f, 5f, 6f, 2.4f, 5.2f, 1.2f, 6f,  0.78f, false, false, HolsterSlot.Hip,  RareSource.None,         Attachment.Scope,                        0.26f),
            new ArmsInfo(WeaponID.MachinePistol,WeaponClass.Smg,      "Ostrel Works",     "Hornet",        14, 1, 24, 1.4f, 3.8f, 1.8f, 0.5f, 6f, 9f,  2.8f, 0.9f, 0.9f, 12f, 0.84f, true,  false, HolsterSlot.Hip,  RareSource.None,         PistolFits,                              0.2f),
            new ArmsInfo(WeaponID.AutoShotgun,  WeaponClass.Shotgun,  "Halloran Tooling", "Tempest",       13, 8,  8, 2.9f, 6f,   4.6f, 1.0f, 5f, 6f,  1.8f, 3.6f, 1.4f, 7f,  0.86f, true,  true,  HolsterSlot.Back, RareSource.None,         Attachment.Grip | Attachment.ExtendedMag, 0.74f),
            new ArmsInfo(WeaponID.Carbine,      WeaponClass.Rifle,    "Sable Ridge",      "Vanguard",      30, 1, 30, 2.1f, 2.8f, 0.5f, 0.45f, 3.5f, 9f, 2.6f, 1.3f, 0.5f, 10f, 0.7f, true,  true,  HolsterSlot.Back, RareSource.None,         LongFits,                                0.72f),
            new ArmsInfo(WeaponID.BattleRifle,  WeaponClass.Rifle,    "Sable Ridge",      "Ironclad",      42, 1, 20, 2.4f, 3.0f, 0.45f, 0.8f, 4.5f, 7f, 3.0f, 2.4f, 0.8f, 8f,  0.66f, true,  true,  HolsterSlot.Back, RareSource.None,         LongFits,                                0.86f),
            new ArmsInfo(WeaponID.MarksmanRifle,WeaponClass.Marksman, "Vantor Optics",    "Heron",         85, 1,  5, 2.8f, 4.0f, 0.1f, 2.4f, 5f, 4f,  4.0f, 6.0f, 0.6f, 4f,  0.42f, false, true,  HolsterSlot.Back, RareSource.None,         LongFits,                                1.02f),
            // Rare variants.
            new ArmsInfo(WeaponID.Dawnbreaker,  WeaponClass.Revolver, "Marrow & Finch",   "Dawnbreaker",   68, 1,  6, 2.2f, 1.8f, 0.3f, 1.6f, 4.5f, 7f, 2.0f, 4.4f, 1.0f, 7f,  0.74f, false, false, HolsterSlot.Hip,  RareSource.Mansion,      Attachment.Scope,                        0.27f),
            new ArmsInfo(WeaponID.Wraith,       WeaponClass.Smg,      "Ostrel Works",     "Wraith",        17, 1, 32, 1.2f, 3.0f, 1.2f, 0.4f, 5f, 10f, 2.2f, 0.7f, 0.6f, 13f, 0.8f,  true,  false, HolsterSlot.Hip,  RareSource.Secret,       Attachment.ExtendedMag,                  0.3f),
            new ArmsInfo(WeaponID.Frostline,    WeaponClass.Marksman, "Vantor Optics",    "Frostline",    110, 1,  6, 2.4f, 3.4f, 0.05f, 2.0f, 4.5f, 5f, 3.4f, 5.0f, 0.5f, 5f, 0.36f, false, true,  HolsterSlot.Back, RareSource.MountainCabin,Attachment.Grip | Attachment.Suppressor,  1.08f),
            new ArmsInfo(WeaponID.Cinderhorn,   WeaponClass.Shotgun,  "Halloran Tooling", "Cinderhorn",    18, 9,  8, 2.2f, 4.2f, 3.0f, 0.9f, 4f, 7f,  1.4f, 3.8f, 1.0f, 8f,  0.84f, false, true,  HolsterSlot.Back, RareSource.Scatter,      Attachment.Grip | Attachment.ExtendedMag, 0.76f),
            new ArmsInfo(WeaponID.Starling,     WeaponClass.Rifle,    "Sable Ridge",      "Starling",      36, 1, 30, 1.7f, 2.4f, 0.35f, 0.35f, 3f, 11f, 2.0f, 1.0f, 0.4f, 12f, 0.68f, true, true,  HolsterSlot.Back, RareSource.Mansion,      LongFits,                                0.7f),
        };

        public static ArmsInfo Info(WeaponID w)
        {
            int i = (int)w;
            return table[i >= 0 && i < table.Length ? i : 1];
        }

        /// <summary>The 14 shop/standard weapons (melee first), then the 5 rares.</summary>
        public static readonly WeaponID[] Standard =
        {
            WeaponID.Bat, WeaponID.TireIron, WeaponID.CompactPistol, WeaponID.Pistol, WeaponID.HeavyPistol, WeaponID.Revolver,
            WeaponID.MachinePistol, WeaponID.Smg, WeaponID.Shotgun, WeaponID.AutoShotgun, WeaponID.Carbine, WeaponID.BattleRifle,
            WeaponID.Rifle, WeaponID.MarksmanRifle,
        };

        public static readonly WeaponID[] Rares = { WeaponID.Dawnbreaker, WeaponID.Wraith, WeaponID.Frostline, WeaponID.Cinderhorn, WeaponID.Starling };

        public static string ClassName(WeaponClass c)
        {
            switch (c)
            {
                case WeaponClass.Melee: return "Melee";
                case WeaponClass.Pistol: return "Pistol";
                case WeaponClass.Revolver: return "Revolver";
                case WeaponClass.Smg: return "SMG";
                case WeaponClass.Shotgun: return "Shotgun";
                case WeaponClass.Rifle: return "Rifle";
                default: return "Marksman rifle";
            }
        }

        // ---- attachments

        public static readonly Attachment[] AllAttachments = { Attachment.Scope, Attachment.Grip, Attachment.ExtendedMag, Attachment.Suppressor };

        public static int Price(Attachment a)
        {
            switch (a)
            {
                case Attachment.Scope: return 400;
                case Attachment.Grip: return 250;
                case Attachment.ExtendedMag: return 300;
                default: return 450;
            }
        }

        public static string Name(Attachment a)
        {
            switch (a)
            {
                case Attachment.Scope: return "Scope";
                case Attachment.Grip: return "Grip";
                case Attachment.ExtendedMag: return "Extended mag";
                default: return "Suppressor";
            }
        }

        public static string Effect(Attachment a)
        {
            switch (a)
            {
                case Attachment.Scope: return "More zoom, tighter aimed spread";
                case Attachment.Grip: return "A third less recoil";
                case Attachment.ExtendedMag: return "Half again as many rounds";
                default: return "Quieter: less heat, fewer people panic";
            }
        }

        public static bool FitsOn(WeaponID w, Attachment a) => (Info(w).Fits & a) != 0;

        /// <summary>The weapon as built: its handling with the attachments on it.</summary>
        public static ArmsInfo With(WeaponID w, Attachment on)
        {
            var b = Info(w);
            if (on == Attachment.None || b.IsMelee) return b;
            on &= b.Fits;
            float zoom = b.AdsZoom, ads = b.AdsSpread, kp = b.KickPitch, ky = b.KickYaw, dmg = b.Damage;
            int mag = b.Magazine;
            if ((on & Attachment.Scope) != 0) { zoom *= 0.7f; ads *= 0.6f; }
            if ((on & Attachment.Grip) != 0) { kp *= 0.67f; ky *= 0.67f; }
            if ((on & Attachment.ExtendedMag) != 0) mag = (int)Math.Round(mag * 1.5, MidpointRounding.AwayFromZero);
            if ((on & Attachment.Suppressor) != 0) dmg *= 0.92f;
            return new ArmsInfo(b.Id, b.Class, b.Maker, b.Model, dmg, b.Pellets, mag, b.ReloadSeconds, b.HipSpread, ads, b.Bloom,
                                b.BloomMax, b.BloomRecover, b.MoveSpread, kp, ky, b.KickRecover, zoom, b.Automatic, b.TwoHanded,
                                b.Slot, b.Rare, b.Fits, b.Length);
        }

        /// <summary>How loud a shot is (1 = normal): suppressed guns draw less heat and scare fewer people.</summary>
        public static double Loudness(WeaponID w, Attachment on) =>
            Info(w).IsMelee ? 0 : (on & Attachment.Suppressor) != 0 || w == WeaponID.Wraith ? 0.4 : 1.0;
    }

    /// <summary>Round 9 gun shop rules (anchor GunShop): a one-time carry permit, then guns, ammo and attachments.</summary>
    public static class GunShopRules
    {
        public const int PermitPrice = 2000;

        public enum Result { Ok, NeedPermit, NotSold, TooPoor, AlreadyOwned, DoesNotFit, Full }

        /// <summary>Melee needs no permit; guns do. Rares are never on the shelf.</summary>
        public static bool NeedsPermit(WeaponID w) => !Arms.Info(w).IsMelee;

        public static Result BuyPermit(PlayerProgress p, CombatState s)
        {
            if (s.Permit) return Result.AlreadyOwned;
            if (p.Credits < PermitPrice) return Result.TooPoor;
            p.Credits -= PermitPrice;
            s.Permit = true;
            return Result.Ok;
        }

        public static Result BuyWeapon(PlayerProgress p, CombatState s, WeaponID w)
        {
            var info = Arms.Info(w);
            if (info.IsRare) return Result.NotSold;
            if (NeedsPermit(w) && !s.Permit) return Result.NeedPermit;
            if (s.Owns(w)) return Result.AlreadyOwned;
            int price = w.Spec().Price;
            if (p.Credits < price) return Result.TooPoor;
            p.Credits -= price;
            s.Give(w, info.IsMelee ? 0 : Math.Max(info.Magazine * 2, w.Spec().AmmoPack));
            return Result.Ok;
        }

        public static Result BuyAmmo(PlayerProgress p, CombatState s, WeaponID w)
        {
            if (!s.Owns(w) || Arms.Info(w).IsMelee) return Result.NotSold;
            if (!s.Permit) return Result.NeedPermit;
            if (s.AmmoOf(w) >= s.AmmoCap(w)) return Result.Full;
            int price = w.Spec().AmmoPrice;
            if (p.Credits < price) return Result.TooPoor;
            p.Credits -= price;
            s.AddAmmo(w, w.Spec().AmmoPack);
            return Result.Ok;
        }

        public static Result BuyAttachment(PlayerProgress p, CombatState s, WeaponID w, Attachment a)
        {
            if (!s.Owns(w)) return Result.NotSold;
            if (!s.Permit) return Result.NeedPermit;
            if (!Arms.FitsOn(w, a)) return Result.DoesNotFit;
            if ((s.AttachmentsOf(w) & a) != 0) return Result.AlreadyOwned;
            int price = Arms.Price(a);
            if (p.Credits < price) return Result.TooPoor;
            p.Credits -= price;
            s.SetAttachments(w, s.AttachmentsOf(w) | a);
            return Result.Ok;
        }

        /// <summary>Body armour: a full vest (permit not needed; the Swift original's price).</summary>
        public const int ArmorPrice = NeonCore.Armor.Price;
        public const int ArmorFull = NeonCore.Armor.Full;

        public static Result BuyArmor(PlayerProgress p, CombatState s)
        {
            if (s.Armor >= ArmorFull) return Result.Full;
            if (p.Credits < ArmorPrice) return Result.TooPoor;
            p.Credits -= ArmorPrice;
            s.Armor = ArmorFull;
            return Result.Ok;
        }
    }
}
