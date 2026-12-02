using System;

namespace NeonCore
{
    public enum OutcomeKind { Killed, Busted }

    /// <summary>What a death or an arrest cost and where the player wakes up.</summary>
    public readonly struct OutcomeInfo
    {
        public readonly OutcomeKind Kind;
        /// <summary>The hospital bill (killed) or the fine (busted) actually taken.</summary>
        public readonly int Fee;
        /// <summary>Bail actually taken (busted only).</summary>
        public readonly int Bail;
        /// <summary>Product packages lost (carried, never stored).</summary>
        public readonly int ProductLost;
        public readonly StateAnchor Place;

        public OutcomeInfo(OutcomeKind kind, int fee, int bail, int productLost, StateAnchor place)
        {
            Kind = kind; Fee = fee; Bail = bail; ProductLost = productLost; Place = place;
        }

        public int Total => Fee + Bail;
    }

    /// <summary>
    /// Round 9 penalties (Omari's rules): killed → wake at the hospital, keep everything owned, lose ¢1,000. Busted →
    /// lose ¢1,000 and pay ¢2,500 bail (¢3,500), wake outside the jail. Never below zero: it takes what's there. Loot
    /// carried but not yet stored at a home is lost either way: this clears the combat side (product packages) and
    /// raises `OnKilled` / `OnBusted` so the loot system clears its own carried items.
    /// </summary>
    public static class CombatOutcome
    {
        public const int DeathFee = 1000;
        public const int BustFine = 1000;
        public const int Bail = 2500;

        /// <summary>Raised after the money is taken (the loot system hooks these).</summary>
        public static event Action<OutcomeInfo> OnKilled, OnBusted;

        /// <summary>How much a penalty takes from `credits` (fee, bail) without going below zero.</summary>
        public static (int fee, int bail) Split(OutcomeKind kind, int credits)
        {
            int have = Math.Max(0, credits);
            if (kind == OutcomeKind.Killed) return (Math.Min(have, DeathFee), 0);
            int fee = Math.Min(have, BustFine);
            return (fee, Math.Min(have - fee, Bail));
        }

        public static StateAnchor WakePlace(OutcomeKind kind, Vec2 near)
        {
            var kindAnchor = kind == OutcomeKind.Killed ? AnchorKind.Hospital : AnchorKind.Jail;
            var all = StateAnchors.All(kindAnchor);
            var best = all[0];
            double bd = double.MaxValue;
            foreach (var a in all)
            {
                double d = (a.Position - near).Length;
                if (d < bd) { bd = d; best = a; }
            }
            return best;
        }

        /// <summary>Takes the money, drops carried product, counts it and raises the event.</summary>
        public static OutcomeInfo Apply(PlayerProgress p, CombatState s, OutcomeKind kind, Vec2 where, double now = 0)
        {
            var (fee, bail) = Split(kind, p.Credits);
            if (fee > 0) StreetFees.Charge(p, fee, kind == OutcomeKind.Killed ? "Hospital bill" : "Fine (busted)", now);
            if (bail > 0) StreetFees.Charge(p, bail, "Bail", now);
            int lost = s?.Product ?? 0;
            if (s != null)
            {
                s.Product = 0;
                s.ProductFrom = "";
                if (kind == OutcomeKind.Killed) s.Deaths++; else s.Busts++;
            }
            var info = new OutcomeInfo(kind, fee, bail, lost, WakePlace(kind, where));
            if (kind == OutcomeKind.Killed) OnKilled?.Invoke(info);
            else OnBusted?.Invoke(info);
            return info;
        }
    }

    public sealed partial class City
    {
        /// <summary>Round 9: officers put down by the player this session (each adds `PoliceResponse.KillHeat`).</summary>
        public int PoliceDowned;

        /// <summary>What one of the player's rounds hit.</summary>
        public enum ShotHitKind : byte { Nothing, Hostile, Officer, Person, Patrol }

        public struct ShotOutcome
        {
            public ShotHitKind Kind;
            /// <summary>Firefight slot, officer id, crowd index or patrol id.</summary>
            public int Index;
            public Vec2 End;
            public bool Down;
            /// <summary>The ray stopped on a wall (impact sparks) rather than running out of range.</summary>
            public bool Wall;
        }

        /// <summary>
        /// Round 9: the noise of the player's gun going off (once per trigger pull): heat if a patrol is watching, people
        /// scatter, officers close by stop warning and shoot. `loudness` 0.4 for a suppressor.
        /// </summary>
        public void GunfireNoise(Vec2 origin, double loudness)
        {
            SinceShot = 0;
            if (loudness <= 0) return;
            if (Pursuit.IsSeen) Pursuit.Add(HeatEvent.MissionEvent(GunfireHeat * loudness));
            Crowd.Scare(origin, 380 * loudness);
            if (Standoff.IsFiring) return;
            for (int i = 0; i < Officers.Count; i++)
                if (!Officers[i].IsDown && (Officers[i].Position - origin).Length < 500 * loudness) { ProvokeCops(origin); return; }
        }

        /// <summary>
        /// Round 9: one of the player's rounds (or pellets), as a ray on the street from `origin` at `angle` up to
        /// `range` points or the first wall: the nearest of the firefight's hostiles, Harbor Patrol officers, people and
        /// cruisers along it takes the hit. `hp` is damage out of 100 (hostiles); `simDamage` the Swift-scale damage
        /// for officers, cruisers and bystanders. No allocation unless it hits an officer, a cruiser or a bystander.
        /// </summary>
        public ShotOutcome FireRound(Firefight fight, Vec2 origin, double angle, double range, float hp, int simDamage, WeaponID weapon)
        {
            var o = new ShotOutcome { Kind = ShotHitKind.Nothing, Index = -1 };
            double cx = Math.Cos(angle), cy = Math.Sin(angle);
            // The first wall along the ray.
            double wallT = range;
            const double step = 8;
            for (double t = step; t <= range; t += step)
            {
                if (District.Tile(new Vec2(origin.X + cx * t, origin.Y + cy * t)).IsSolid()) { wallT = t; o.Wall = true; break; }
            }
            double best = wallT;
            if (fight != null)
            {
                int hostile = fight.Raycast(origin, angle, best, out double ht);
                if (hostile >= 0) { best = ht; o.Kind = ShotHitKind.Hostile; o.Index = hostile; }
            }
            for (int i = 0; i < Officers.Count; i++)
            {
                if (Officers[i].IsDown) continue;
                if (RayHits(origin, cx, cy, Officers[i].Position, 7, best, out double t)) { best = t; o.Kind = ShotHitKind.Officer; o.Index = Officers[i].Id; }
            }
            var people = Crowd.People;
            for (int k = 0; k < people.Count; k++)
            {
                if (!people[k].IsOut) continue;
                if (RayHits(origin, cx, cy, people[k].Position, 6, best, out double t)) { best = t; o.Kind = ShotHitKind.Person; o.Index = k; }
            }
            var patrols = Pursuit.Patrols;
            for (int i = 0; i < patrols.Count; i++)
                if (RayHits(origin, cx, cy, patrols[i].Car.Position, 22, best, out double t)) { best = t; o.Kind = ShotHitKind.Patrol; o.Index = patrols[i].Id; }
            o.End = new Vec2(origin.X + cx * best, origin.Y + cy * best);
            if (o.Kind != ShotHitKind.Nothing) o.Wall = false;
            switch (o.Kind)
            {
                case ShotHitKind.Hostile:
                {
                    bool police = fight.H[o.Index].IsPolice;
                    o.Down = fight.Damage(o.Index, hp, origin, true, weapon);
                    if (police)
                    {
                        Pursuit.Add(HeatEvent.MissionEvent(CopRules.ShotHeat));
                        if (o.Down) { PoliceDowned++; Pursuit.Add(HeatEvent.MissionEvent(CopRules.DownHeat + PoliceResponse.KillHeat)); }
                    }
                    Stats.HitsLanded += 1;
                    break;
                }
                case ShotHitKind.Officer:
                {
                    int dmg = Math.Max(1, (int)Math.Round(hp / 28f));
                    HitOfficer(o.Index, Math.Max(dmg, simDamage), origin);
                    int i = Officers.FindIndex(x => x.Id == o.Index);
                    o.Down = i >= 0 && Officers[i].IsDown;
                    Stats.HitsLanded += 1;
                    break;
                }
                case ShotHitKind.Person:
                    KnockDownPerson(o.Index);
                    o.Down = true;
                    Stats.HitsLanded += 1;
                    break;
                case ShotHitKind.Patrol:
                {
                    ProvokeCops(origin);
                    Pursuit.Add(HeatEvent.MissionEvent(PatrolShotHeat));
                    if (Pursuit.DamagePatrol(o.Index, Math.Max(1, simDamage), origin)) { Pursuit.Add(HeatEvent.MissionEvent(PatrolDisabledHeat)); o.Down = true; }
                    break;
                }
            }
            return o;
        }

        /// <summary>A melee swing: the nearest hostile, officer or person within reach in front (no allocation for hostiles).</summary>
        public ShotOutcome Swing(Firefight fight, Vec2 origin, double facing, double reach, float hp, WeaponID weapon)
        {
            var o = new ShotOutcome { Kind = ShotHitKind.Nothing, Index = -1, End = origin + Vec2.Unit(facing) * reach };
            double best = reach + 8;
            bool InFront(Vec2 p, out double d)
            {
                var v = p - origin;
                d = v.Length;
                if (d > reach + 8 || d < 0.5) return false;
                return Math.Abs(Math.IEEERemainder(Math.Atan2(v.Y, v.X) - facing, 2 * Math.PI)) <= Math.PI / 3.5;
            }
            if (fight != null)
                for (int i = 0; i < fight.Count; i++)
                    if (fight.H[i].Used && !fight.H[i].IsDown && InFront(fight.H[i].Position, out double d) && d < best) { best = d; o.Kind = ShotHitKind.Hostile; o.Index = i; }
            for (int i = 0; i < Officers.Count; i++)
                if (!Officers[i].IsDown && InFront(Officers[i].Position, out double d) && d < best) { best = d; o.Kind = ShotHitKind.Officer; o.Index = Officers[i].Id; }
            for (int k = 0; k < Crowd.People.Count; k++)
                if (Crowd.People[k].IsOut && InFront(Crowd.People[k].Position, out double d) && d < best) { best = d; o.Kind = ShotHitKind.Person; o.Index = k; }
            switch (o.Kind)
            {
                case ShotHitKind.Hostile:
                    o.End = fight.H[o.Index].Position;
                    o.Down = fight.Damage(o.Index, hp, origin, true, weapon);
                    if (fight.H[o.Index].IsPolice && o.Down) { PoliceDowned++; Pursuit.Add(HeatEvent.MissionEvent(CopRules.DownHeat + PoliceResponse.KillHeat)); }
                    break;
                case ShotHitKind.Officer:
                    HitOfficer(o.Index, 1, origin);
                    break;
                case ShotHitKind.Person:
                    o.End = Crowd.People[o.Index].Position;
                    KnockDownPerson(o.Index);
                    o.Down = true;
                    break;
            }
            return o;
        }

        static bool RayHits(Vec2 origin, double cx, double cy, Vec2 p, double radius, double maxT, out double t)
        {
            double rx = p.X - origin.X, ry = p.Y - origin.Y;
            t = rx * cx + ry * cy;
            if (t <= 0 || t >= maxT) return false;
            return Math.Abs(rx * cy - ry * cx) <= radius;
        }
    }
}
