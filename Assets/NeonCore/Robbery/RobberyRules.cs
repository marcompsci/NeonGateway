using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What's being taken.</summary>
    public enum RobGoods : byte { Cash, Product, Car }

    /// <summary>Who's being robbed.</summary>
    public enum VictimKind : byte { Pedestrian, CrewMember, Driver }

    /// <summary>How a person on foot reacts to a hold-up (seeded per person: the same person always reacts the same way
    /// to the same kind of threat).</summary>
    public enum Resist : byte { Complies, Haggles, Stalls, FakeWallet, Bolts, FightsBack, PullsWeapon, Screams }

    /// <summary>How a driver reacts to a carjacking.</summary>
    public enum JackResist : byte { Complies, LocksDoors, FloorsIt, DragsYou, Argues, BringsFriend, ChasesYou }

    /// <summary>What a bystander does during a hold-up.</summary>
    public enum BystanderAct : byte { None, Films, Intervenes, Flees }

    /// <summary>The kind of place it happens in: decides purses, resistance and how fast the police come.</summary>
    public enum RobArea : byte { Ordinary, Rich, Hood, Rural }

    /// <summary>Everything a hold-up needs to know about the person being robbed.</summary>
    public struct VictimProfile
    {
        public VictimKind Kind;
        public Resist Resist;
        public RobArea Area;
        public RobGoods Goods;
        /// <summary>Cash they carry (credits).</summary>
        public int Purse;
        /// <summary>Product packages they carry (crew members, some hood corners).</summary>
        public int Packages;
        /// <summary>Tough enough to pull something (a tyre iron) - only tough people and crew members ever do.</summary>
        public bool Tough;
        /// <summary>Crew index for crew members and hood corners (-1 none).</summary>
        public int Crew;
    }

    /// <summary>Per-area balance: what people carry, how they react, how fast the police come.</summary>
    public readonly struct AreaProfile
    {
        public readonly int CashMin, CashMax;
        /// <summary>Chance a pedestrian here carries a package (hood corners).</summary>
        public readonly double PackageChance;
        /// <summary>Chance a pedestrian here is tough.</summary>
        public readonly double ToughChance;
        /// <summary>Resist weights in <see cref="Resist"/> order.</summary>
        public readonly int[] Weights;
        /// <summary>Driver resist weights in <see cref="JackResist"/> order.</summary>
        public readonly int[] JackWeights;
        /// <summary>Seconds from a report to the police arriving.</summary>
        public readonly double PoliceDelay;
        /// <summary>Bystander chances: someone films, someone steps in.</summary>
        public readonly double FilmChance, InterveneChance;

        public AreaProfile(int cashMin, int cashMax, double packages, double tough, int[] w, int[] jw, double police, double film, double intervene)
        {
            CashMin = cashMin; CashMax = cashMax; PackageChance = packages; ToughChance = tough; Weights = w; JackWeights = jw;
            PoliceDelay = police; FilmChance = film; InterveneChance = intervene;
        }
    }

    /// <summary>
    /// Round 10 robbery balance and consequences. Rich districts pay more and fight back less (but the police come
    /// fast); hoods carry more product and fight back more (the police take their time, the crews don't); out in the
    /// country it's slow on both counts. Robbing the same person twice in a short while doesn't pay, an area gets wary
    /// as you work it, crews remember who robbed their people, and nothing can be robbed during a job it would break.
    /// </summary>
    public static class RobberyRules
    {
        public static readonly AreaProfile Ordinary = new AreaProfile(40, 260, 0.0, 0.08,
            new[] { 22, 15, 12, 10, 15, 10, 4, 12 }, new[] { 25, 20, 15, 7, 20, 6, 7 }, 40, 0.30, 0.16);
        public static readonly AreaProfile Rich = new AreaProfile(180, 900, 0.0, 0.03,
            new[] { 32, 16, 16, 8, 12, 3, 2, 16 }, new[] { 35, 25, 10, 3, 15, 5, 7 }, 22, 0.42, 0.08);
        public static readonly AreaProfile Hood = new AreaProfile(20, 160, 0.22, 0.30,
            new[] { 12, 12, 8, 8, 14, 24, 12, 4 }, new[] { 15, 10, 15, 10, 15, 20, 15 }, 150, 0.18, 0.28);
        public static readonly AreaProfile Rural = new AreaProfile(30, 200, 0.05, 0.20,
            new[] { 18, 14, 14, 8, 12, 18, 8, 8 }, new[] { 20, 10, 20, 10, 15, 15, 10 }, 95, 0.12, 0.2);

        public static AreaProfile For(RobArea a) => a switch
        {
            RobArea.Rich => Rich,
            RobArea.Hood => Hood,
            RobArea.Rural => Rural,
            _ => Ordinary,
        };

        // ---------------------------------------------------------------- where

        /// <summary>What kind of place a town is.</summary>
        public static RobArea AreaOfTown(TownKind? k)
        {
            if (k == null) return RobArea.Rural;
            switch (k.Value)
            {
                case TownKind.Mansion:
                case TownKind.Resort: return RobArea.Rich;
                case TownKind.Hood: return RobArea.Hood;
                case TownKind.Downtown:
                case TownKind.Suburb:
                case TownKind.Industrial:
                case TownKind.Beach:
                case TownKind.Tech: return RobArea.Ordinary;
                default: return RobArea.Rural;
            }
        }

        /// <summary>
        /// The area at a sim point: inside a crew's turf = hood; near a mansion anchor = rich; inside Port Aurora =
        /// ordinary; out in the state, from the town (none = rural). Pass the anchor lists in (no allocation).
        /// </summary>
        public static RobArea AreaAt(Vec2 p, List<StateAnchor> hoods, List<StateAnchor> mansions, Rect city)
        {
            if (hoods != null && Crews.HoodAt(hoods, p) >= 0) return RobArea.Hood;
            if (mansions != null)
                for (int i = 0; i < mansions.Count; i++)
                    if ((mansions[i].Position - p).Length < Round9Fleet.RichRadius) return RobArea.Rich;
            if (city.Contains(p)) return RobArea.Ordinary;
            var g = SolaraFrame.ToGeo(p);
            return AreaOfTown(SolaraTowns.At(g.X, g.Y)?.Kind);
        }

        // ---------------------------------------------------------------- who

        static ulong Mix(ulong a, ulong b)
        {
            ulong z = a ^ (b * 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        static double U(ulong h, int salt) => (Mix(h, (ulong)salt) >> 11) * (1.0 / (1UL << 53));

        /// <summary>A person's own seed: the world seed and their id (stable for as long as they're on the street).</summary>
        public static ulong PersonSeed(ulong world, int id, VictimKind kind) => Mix(world ^ ((ulong)kind << 56), (ulong)(uint)id + 1);

        /// <summary>
        /// Picks how a person reacts. `armed`: a weapon is pointed at them (complying goes up, fighting goes down);
        /// unarmed hold-ups get laughed at and fought more. Weapons are only ever pulled by tough people and crew
        /// members; crew members never scream for the police (they call their own). `wary` 0..1 (the area's been worked
        /// lately) shifts people from complying to resisting.
        /// </summary>
        public static Resist PickResist(ulong personSeed, RobArea area, VictimKind kind, bool armed, bool tough, double wary = 0)
        {
            var w = For(area).Weights;
            var x = new double[8];   // once per encounter
            for (int i = 0; i < 8; i++) x[i] = w[i];
            if (kind == VictimKind.CrewMember)
            {
                x[(int)Resist.Complies] = 10; x[(int)Resist.Haggles] = 8; x[(int)Resist.Stalls] = 6; x[(int)Resist.FakeWallet] = 6;
                x[(int)Resist.Bolts] = 10; x[(int)Resist.FightsBack] = 22; x[(int)Resist.PullsWeapon] = 38; x[(int)Resist.Screams] = 0;
            }
            else if (!tough) x[(int)Resist.PullsWeapon] = 0;
            if (armed)
            {
                x[(int)Resist.Complies] *= 2.0; x[(int)Resist.FightsBack] *= 0.4; x[(int)Resist.Bolts] *= 0.8; x[(int)Resist.Stalls] *= 0.8;
            }
            else
            {
                x[(int)Resist.Complies] *= 0.45; x[(int)Resist.FightsBack] *= 1.8; x[(int)Resist.Haggles] *= 1.2; x[(int)Resist.Bolts] *= 1.2;
            }
            if (tough) { x[(int)Resist.FightsBack] *= 1.6; x[(int)Resist.Screams] *= 0.4; x[(int)Resist.Complies] *= 0.6; }
            wary = Math.Max(0, Math.Min(1, wary));
            x[(int)Resist.Complies] *= 1 - 0.5 * wary;
            x[(int)Resist.FakeWallet] *= 1 + 1.5 * wary;   // word gets round: people start carrying decoys
            x[(int)Resist.Screams] *= 1 + 0.6 * wary;
            double total = 0;
            for (int i = 0; i < 8; i++) total += x[i];
            double r = U(personSeed, armed ? 11 : 12) * total;
            for (int i = 0; i < 8; i++) { if (r < x[i]) return (Resist)i; r -= x[i]; }
            return Resist.Complies;
        }

        /// <summary>The full profile of a person on foot. `crew` is the hood's crew (or the member's own) for packages.</summary>
        public static VictimProfile Profile(ulong world, int id, VictimKind kind, RobArea area, bool armed, double wary, int crew)
        {
            ulong s = PersonSeed(world, id, kind);
            var a = For(area);
            bool tough = kind == VictimKind.CrewMember || U(s, 3) < a.ToughChance;
            var v = new VictimProfile { Kind = kind, Area = area, Tough = tough, Crew = crew };
            int cash = a.CashMin + (int)(U(s, 4) * (a.CashMax - a.CashMin + 1));
            if (kind == VictimKind.CrewMember) cash = 120 + (int)(U(s, 4) * 381);
            // A wary area carries less (up to half).
            cash = (int)Math.Round(cash * (1 - 0.5 * Math.Max(0, Math.Min(1, wary))), MidpointRounding.AwayFromZero);
            v.Purse = Math.Max(5, cash);
            if (kind == VictimKind.CrewMember && crew >= 0) v.Packages = 1 + (int)(U(s, 5) * 3);
            else if (crew >= 0 && U(s, 5) < a.PackageChance) v.Packages = 1;
            v.Goods = v.Packages > 0 ? RobGoods.Product : RobGoods.Cash;
            v.Resist = PickResist(s, area, kind, armed, tough, wary);
            return v;
        }

        /// <summary>How a driver reacts. `armed`: a gun at the window; `dazed`: their car was just hit (angrier, but slower).</summary>
        public static JackResist PickJack(ulong personSeed, RobArea area, bool armed, bool dazed)
        {
            var w = For(area).JackWeights;
            var x = new double[7];   // once per encounter
            for (int i = 0; i < 7; i++) x[i] = w[i];
            if (armed)
            {
                x[(int)JackResist.Complies] *= 2.2; x[(int)JackResist.Argues] *= 0.5; x[(int)JackResist.DragsYou] *= 0.5; x[(int)JackResist.LocksDoors] *= 0.7;
            }
            if (dazed)
            {
                x[(int)JackResist.FloorsIt] *= 0.3; x[(int)JackResist.Argues] *= 1.6; x[(int)JackResist.ChasesYou] *= 1.5; x[(int)JackResist.BringsFriend] *= 1.3;
            }
            double total = 0;
            for (int i = 0; i < 7; i++) total += x[i];
            double r = U(personSeed, armed ? 21 : 22) * total;
            for (int i = 0; i < 7; i++) { if (r < x[i]) return (JackResist)i; r -= x[i]; }
            return JackResist.Complies;
        }

        /// <summary>What the `n`th bystander does (deterministic per hold-up).</summary>
        public static BystanderAct Bystander(ulong encounterSeed, RobArea area, int n)
        {
            var a = For(area);
            double r = U(encounterSeed, 40 + n);
            if (r < a.FilmChance) return BystanderAct.Films;
            if (r < a.FilmChance + a.InterveneChance) return BystanderAct.Intervenes;
            return r < 0.85 ? BystanderAct.Flees : BystanderAct.None;
        }

        // ---------------------------------------------------------------- police

        /// <summary>
        /// Seconds from the moment someone reports it to the police arriving: rich districts are quick, hoods slow (the
        /// crews keep them out), the country slow. Filmed: 40% quicker (the clip's already out). A scream gets the call
        /// in straight away, so the response is quicker again.
        /// </summary>
        public static double PoliceDelay(RobArea area, bool filmed, bool screamed)
        {
            double d = For(area).PoliceDelay;
            if (filmed) d *= 0.6;
            if (screamed) d *= 0.7;
            return Math.Max(8, d);
        }

        /// <summary>Heat when the report lands: two stars if you're still there, one if you've gone; a carjack in
        /// front of a camera is worse.</summary>
        public static double ReportHeat(bool playerNear, bool filmed)
        {
            double h = playerNear ? HeatRules.StarThresholds[1] + 2 : HeatRules.StarThresholds[0] + 2;
            return filmed ? h + 6 : h;
        }

        // ---------------------------------------------------------------- cooldowns and wariness

        /// <summary>Seconds between hold-ups (no machine-gunning a crowd).</summary>
        public const double GlobalCooldown = 6;
        /// <summary>Seconds before the same person can be robbed again (two city days); before then they just yell.</summary>
        public const double PersonCooldown = 26 * 60;
        /// <summary>Wariness added by each robbery in an area (0..1); it fades over <see cref="WaryFade"/> seconds.</summary>
        public const double WaryStep = 0.22, WaryFade = 900;

        public static double Wary(RobberyState s, RobArea area, double now)
        {
            int i = (int)area;
            double w = s.Wary[i] - Math.Max(0, now - s.WaryAt[i]) / WaryFade;
            return Math.Max(0, Math.Min(1, w));
        }

        public static void AddWary(RobberyState s, RobArea area, double now)
        {
            int i = (int)area;
            s.Wary[i] = Math.Min(1, Wary(s, area, now) + WaryStep);
            s.WaryAt[i] = now;
        }

        // ---------------------------------------------------------------- crews

        public const int CrewMemberRep = -35, HoodCornerRep = -8, RivalBonus = 10, HostileBelow = -50;

        /// <summary>
        /// A crew member (or someone on their corner) robbed: they remember. Robbing a crew you work for turns them at
        /// once; anyone else turns hostile once their rep with you drops below <see cref="HostileBelow"/>. Their rival
        /// likes you a little more for a crew member. Returns true if the crew turned hostile.
        /// </summary>
        public static bool CrewRobbed(CombatState s, CrewDef c, bool member)
        {
            bool working = s.StanceWith(c.Key) == CrewStance.Working;
            s.AddRep(c.Key, member ? CrewMemberRep : HoodCornerRep);
            if (member) s.AddRep(Crews.Rival(c).Key, RivalBonus);
            if (s.StanceWith(c.Key) == CrewStance.Hostile) return false;
            if ((member && working) || s.RepWith(c.Key) < HostileBelow)
            {
                Crews.Provoke(s, c);
                return true;
            }
            return false;
        }

        /// <summary>Taken packages join the carried product (lost on death or bust like a stash's). Packages from a
        /// different crew replace the source (product only sells to its crew's rival).</summary>
        public static void TakePackages(CombatState s, CrewDef from, int n)
        {
            if (n <= 0) return;
            if (s.Product > 0 && s.ProductFrom != from.Key) s.Product = 0;
            s.Product += n;
            s.ProductFrom = from.Key;
        }

        // ---------------------------------------------------------------- when not to

        /// <summary>What's going on that robbing would break.</summary>
        public struct Busy
        {
            public bool Mission, CrewJob, SideJob, Rideshare, Race, Flying, OnWater, Indoors, LootRoom, Phone;
        }

        /// <summary>Why a robbery can't start now (null = it can).</summary>
        public static string Blocked(in Busy b)
        {
            if (b.Indoors || b.LootRoom) return "Not in here.";
            if (b.Flying || b.OnWater) return "Not from up here.";
            if (b.Mission) return "Not during a job.";
            if (b.Race) return "Not during a race.";
            if (b.CrewJob) return "Not on crew business.";
            if (b.SideJob) return "Finish the side job first.";
            if (b.Rideshare) return "Not on a rideshare shift.";
            if (b.Phone) return "Put the phone away.";
            return null;
        }

        /// <summary>A carjacked car worth delivering home (it becomes the loot system's stolen car); ordinary cars are just
        /// rides.</summary>
        public const int KeepableCarValue = 20_000;

        public static bool KeepableCar(VehicleID m)
        {
            foreach (var e in CarDeals.Exotics) if (e == m) return true;
            return !m.IsService() && CarDeals.ValueOf(m) >= KeepableCarValue;
        }
    }
}
