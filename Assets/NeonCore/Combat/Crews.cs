using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>How the player stands with a crew.</summary>
    public enum CrewStance { Neutral, Working, Hostile }

    /// <summary>Work a crew offers by phone.</summary>
    public enum CrewJobKind { Courier, Collect, Protect }

    /// <summary>
    /// Round 9: an invented street crew (no real gang names or colours; every crew is a mixed group of adults). Each
    /// holds the hood at its `Hood` anchor index, has a contact you can phone, a colour worn as an accent (never red or
    /// blue), and a rival crew it feuds with.
    /// </summary>
    public readonly struct CrewDef
    {
        public readonly int Index;
        public readonly string Key, Name, Contact, Motto;
        public readonly Rgb Colour;
        public readonly int Rival;
        public readonly WeaponID[] Arms;

        public CrewDef(int index, string key, string name, string contact, string motto, Rgb colour, int rival, WeaponID[] arms)
        {
            Index = index; Key = key; Name = name; Contact = contact; Motto = motto; Colour = colour; Rival = rival; Arms = arms;
        }
    }

    /// <summary>One crew member's place in the hood (deterministic from the hood and a seed).</summary>
    public readonly struct CrewPost
    {
        public readonly Vec2 Position;
        public readonly double Heading;
        /// <summary>0 hangs out, 1 lookout (edge of the turf), 2 the contact, 3 guards the stash.</summary>
        public readonly int Role;
        public CrewPost(Vec2 p, double h, int role) { Position = p; Heading = h; Role = role; }
    }

    public static class Crews
    {
        public static readonly CrewDef[] All =
        {
            new CrewDef(0, "tidewater", "Tidewater Crew", "Marisol", "Keep the docks moving.", new Rgb(0.2f, 0.78f, 0.74f), 1,
                        new[] { WeaponID.Pistol, WeaponID.Smg, WeaponID.CompactPistol }),
            new CrewDef(1, "copperline", "Copperline", "Dev", "Nothing moves on the line without us.", new Rgb(0.85f, 0.45f, 0.18f), 0,
                        new[] { WeaponID.HeavyPistol, WeaponID.Shotgun, WeaponID.MachinePistol }),
            new CrewDef(2, "silverhour", "The Silver Hour", "Ines", "We keep late hours.", new Rgb(0.78f, 0.8f, 0.84f), 3,
                        new[] { WeaponID.Revolver, WeaponID.Carbine, WeaponID.Pistol }),
            new CrewDef(3, "dustwalkers", "Dustwalkers", "Kofi", "Out past the lights, we're the law.", new Rgb(0.78f, 0.68f, 0.46f), 2,
                        new[] { WeaponID.Shotgun, WeaponID.Rifle, WeaponID.HeavyPistol }),
            new CrewDef(4, "nightferry", "Night Ferry", "Yusuf", "Last boat out is ours.", new Rgb(0.92f, 0.88f, 0.76f), 5,
                        new[] { WeaponID.CompactPistol, WeaponID.Carbine, WeaponID.MachinePistol }),
            new CrewDef(5, "rosewood", "Rosewood", "Lena", "Pretty name. Ugly answers.", new Rgb(0.9f, 0.52f, 0.6f), 4,
                        new[] { WeaponID.Revolver, WeaponID.AutoShotgun, WeaponID.Pistol }),
        };

        /// <summary>The crew holding hood anchor `hood` (crews repeat if the map has more hoods than crews).</summary>
        public static CrewDef ForHood(int hood) => All[Math.Abs(hood) % All.Length];
        public static CrewDef Rival(CrewDef c) => All[c.Rival];
        public static CrewDef? ByKey(string key)
        {
            foreach (var c in All) if (c.Key == key) return c;
            return null;
        }

        // ---- turf

        /// <summary>Turf radius around the hood anchor (points): ~55 m.</summary>
        public const double TurfRadius = 700;
        public const int MembersPerHood = 8;

        /// <summary>Where each member stands (the same every time for a hood).</summary>
        public static void Posts(StateAnchor hood, CrewPost[] into)
        {
            var rng = new SplitMix64(0xC2E0UL ^ (ulong)(hood.Index * 7919 + 13));
            double U() => (rng.Next() >> 11) * (1.0 / (1UL << 53));
            var c = hood.Position;
            int n = Math.Min(into.Length, MembersPerHood);
            for (int i = 0; i < n; i++)
            {
                int role = i == 0 ? 2 : i < 3 ? 1 : i == 3 ? 3 : 0;
                double ang = i * 2.399963 + U() * 0.6;      // golden-angle spread
                double r = role == 1 ? TurfRadius * (0.75 + 0.15 * U()) : role == 2 ? 40 : role == 3 ? 0 : 90 + 200 * U();
                var p = role == 3 ? StashOf(hood).Position + Vec2.Unit(ang) * 50 : c + Vec2.Unit(ang) * r;
                into[i] = new CrewPost(p, ang + Math.PI, role);
            }
        }

        /// <summary>The stash house that belongs to a hood: the nearest StashHouse anchor, else a spot beside the hood.</summary>
        public static StateAnchor StashOf(StateAnchor hood)
        {
            var all = StateAnchors.All(AnchorKind.StashHouse);
            StateAnchor? best = null;
            double bd = double.MaxValue;
            foreach (var s in all)
            {
                double d = (s.Position - hood.Position).Length;
                if (d < bd && d < TurfRadius * 2.5) { bd = d; best = s; }
            }
            return best ?? new StateAnchor(AnchorKind.StashHouse, hood.Index, hood.Name + " stash house", hood.Region,
                                           hood.Position + new Vec2(160, 120));
        }

        /// <summary>The hood (anchor) the point is inside, or -1.</summary>
        public static int HoodAt(Vec2 p) => HoodAt(StateAnchors.All(AnchorKind.Hood), p);

        /// <summary>The same with the hoods already listed (no allocation).</summary>
        public static int HoodAt(List<StateAnchor> hoods, Vec2 p)
        {
            for (int i = 0; i < hoods.Count; i++)
                if ((hoods[i].Position - p).Length <= TurfRadius) return i;
            return -1;
        }

        // ---- work

        public static int JobPay(CrewJobKind k, int rep)
        {
            int base_ = k == CrewJobKind.Courier ? 600 : k == CrewJobKind.Collect ? 900 : 1200;
            return base_ + Math.Max(0, Math.Min(500, rep / 2));
        }

        public static string JobTitle(CrewJobKind k) =>
            k == CrewJobKind.Courier ? "Courier run" : k == CrewJobKind.Collect ? "Collect a debt" : "Protect the stash";

        public static string JobBrief(CrewJobKind k, CrewDef c) =>
            k == CrewJobKind.Courier ? $"Take a sealed package for {c.Name} to the drop. Don't open it, don't get stopped."
            : k == CrewJobKind.Collect ? $"Someone owes {c.Contact} money. Go to the address and collect it."
            : $"A rival crew is coming for the {c.Name} stash house. Hold it for a minute.";

        /// <summary>Taking work: the crew stops being hostile (a hostile crew won't call).</summary>
        public static bool StartWorking(CombatState s, CrewDef c)
        {
            if (s.StanceWith(c.Key) == CrewStance.Hostile) return false;
            s.SetStance(c.Key, CrewStance.Working);
            return true;
        }

        /// <summary>A job done: paid, rep with the crew, and their rivals like you a little less.</summary>
        public static int CompleteJob(PlayerProgress p, CombatState s, CrewDef c, CrewJobKind k)
        {
            int pay = JobPay(k, s.RepWith(c.Key));
            p.Credits += pay;
            s.AddRep(c.Key, 40);
            s.AddRep(Rival(c).Key, -10);
            s.CrewJobs++;
            return pay;
        }

        // ---- robbing

        /// <summary>Seconds of play before the same stash can be raided again (a city day is 13 minutes).</summary>
        public const double RaidCooldown = 26 * 60;

        public readonly struct Haul
        {
            public readonly int Cash, Packages;
            public readonly WeaponID? Weapon;
            public readonly int Ammo;
            public Haul(int cash, int packages, WeaponID? weapon, int ammo) { Cash = cash; Packages = packages; Weapon = weapon; Ammo = ammo; }
        }

        public static bool CanRaid(CombatState s, StateAnchor stash, double now) =>
            !s.Raided.TryGetValue(stash.Id, out var at) || now - at >= RaidCooldown;

        /// <summary>What's in the stash this time (seeded by the stash and how many raids you've done).</summary>
        public static Haul HaulFor(StateAnchor stash, CrewDef c, int raids)
        {
            var rng = new SplitMix64(0x57A5UL ^ (ulong)(stash.Index * 131 + raids * 7 + 1));
            int cash = 1500 + (int)(rng.Next() % 1501);
            int packages = 2 + (int)(rng.Next() % 3);
            var w = c.Arms[(int)(rng.Next() % (ulong)c.Arms.Length)];
            return new Haul(cash, packages, w, Arms.Info(w).IsMelee ? 0 : w.Spec().AmmoPack * 2);
        }

        /// <summary>A raid: the crew turns hostile, their rivals warm to you, the haul is carried (packages are lost if
        /// you die or get busted before selling them).</summary>
        public static Haul Raid(PlayerProgress p, CombatState s, StateAnchor stash, CrewDef c, double now)
        {
            var h = HaulFor(stash, c, s.Raids);
            s.Raided[stash.Id] = now;
            s.Raids++;
            s.SetStance(c.Key, CrewStance.Hostile);
            s.AddRep(c.Key, -200);
            s.AddRep(Rival(c).Key, 25);
            p.Credits += h.Cash;
            s.Product += h.Packages;
            s.ProductFrom = c.Key;
            if (h.Weapon is WeaponID w) s.Give(w, h.Ammo);
            return h;
        }

        /// <summary>Price a rival contact pays per package.</summary>
        public const int PackagePrice = 450;

        /// <summary>Product only sells to the rival of the crew it came from. Returns credits paid (0 if they won't buy).</summary>
        public static int SellProduct(PlayerProgress p, CombatState s, CrewDef buyer)
        {
            if (s.Product <= 0) return 0;
            var from = ByKey(s.ProductFrom);
            if (from == null || Rival(from.Value).Key != buyer.Key) return 0;
            if (s.StanceWith(buyer.Key) == CrewStance.Hostile) return 0;
            int paid = s.Product * PackagePrice;
            p.Credits += paid;
            s.PackagesSold += s.Product;
            s.Product = 0;
            s.ProductFrom = "";
            s.AddRep(buyer.Key, 30);
            return paid;
        }

        /// <summary>Violence in a crew's hood (shooting one of them, or near them): they turn hostile.</summary>
        public static void Provoke(CombatState s, CrewDef c)
        {
            if (s.StanceWith(c.Key) != CrewStance.Hostile) s.AddRep(c.Key, -60);
            s.SetStance(c.Key, CrewStance.Hostile);
        }

        /// <summary>Making peace (paying the contact) - a hostile crew can be worked with again.</summary>
        public static int PeacePrice(CombatState s, CrewDef c) => 1000 + Math.Max(0, -s.RepWith(c.Key)) * 5;

        public static bool MakePeace(PlayerProgress p, CombatState s, CrewDef c)
        {
            if (s.StanceWith(c.Key) != CrewStance.Hostile) return false;
            int price = PeacePrice(s, c);
            if (p.Credits < price) return false;
            p.Credits -= price;
            s.SetStance(c.Key, CrewStance.Neutral);
            s.Rep[c.Key] = Math.Max(0, s.RepWith(c.Key));
            return true;
        }
    }

    /// <summary>
    /// Round 9: violence in a hood brings the police after a delay of two to three minutes (seeded per incident), shown
    /// subtly on the HUD; when the clock runs out a report at the scene starts a normal response (two stars if you're
    /// still there, one if you've left), which then escalates as usual.
    /// </summary>
    public sealed class HoodAlarm
    {
        public const double MinDelay = 120, MaxDelay = 180;
        public int Hood { get; private set; } = -1;
        public double Left { get; private set; }
        public Vec2 Scene { get; private set; }
        public bool Running => Hood >= 0;
        public int Incidents { get; private set; }
        SplitMix64 rng;

        public HoodAlarm(ulong seed) { rng = new SplitMix64(seed ^ 0xA1A2UL); }

        public static double DelayFor(ulong roll) => MinDelay + roll % (ulong)(MaxDelay - MinDelay + 1);

        /// <summary>Shots fired or someone hurt in hood `hood`. The first incident starts the clock; more don't reset it.</summary>
        public bool Trigger(int hood, Vec2 at)
        {
            if (hood < 0 || Running) return false;
            Hood = hood;
            Scene = at;
            Left = DelayFor(rng.Next());
            Incidents++;
            return true;
        }

        /// <summary>Returns true the moment the police are called (raise the alarm at `Scene`).</summary>
        public bool Step(double dt)
        {
            if (!Running) return false;
            Left -= dt;
            if (Left > 0) return false;
            Hood = -1;
            Left = 0;
            return true;
        }

        public void Cancel() { Hood = -1; Left = 0; }

        /// <summary>Heat for the call: two stars on the scene, one if the player is well away.</summary>
        public static double CallHeat(bool playerNear) => playerNear ? HeatRules.StarThresholds[1] + 2 : HeatRules.StarThresholds[0] + 2;
    }
}
