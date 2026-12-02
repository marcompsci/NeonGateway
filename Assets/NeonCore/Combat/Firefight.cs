using System;

namespace NeonCore
{
    public enum HostileRole : byte { Member, Lookout, Contact, Guard, Raider, Heavy }
    public enum HostileState : byte { Idle, Alert, Fight, Flee, Down }

    /// <summary>One armed person in a firefight: a crew member (team = crew index) or a heavy police unit (team
    /// `Firefight.PoliceTeam`). Health is out of 100 (heavies have more, and armour).</summary>
    public struct Hostile
    {
        public int Id;
        public int Team;
        public HostileRole Role;
        public HostileState State;
        public Vec2 Position, Home;
        public double Heading;
        public float Health, MaxHealth, Armor;
        public WeaponID Weapon;
        public float Cooldown, Aware, HitFlash, Stagger, DownTime, Reload, Strafe;
        public int Mag;
        /// <summary>The hood (anchor index) they belong to; -1 for police and visitors.</summary>
        public int Hood;
        /// <summary>Who they're shooting at: -1 the player, else a hostile slot, -2 nobody.</summary>
        public int Target;
        public bool Used;
        /// <summary>The player shot or hurt them (police heat, crew stance).</summary>
        public bool ByPlayer;
        public bool IsDown => State == HostileState.Down;
        public bool IsPolice => Team == Firefight.PoliceTeam;
    }

    public enum CombatEventKind : byte { Shot, PlayerHit, HostileHit, HostileDown, Reload, Spotted, OfficerHit, PersonHit, Impact }

    /// <summary>What happened (a ring buffer the views read; no allocation).</summary>
    public struct CombatEvent
    {
        public CombatEventKind Kind;
        /// <summary>Shooter slot (-1 the player).</summary>
        public int From;
        /// <summary>Hit slot or id (-1 the player / none).</summary>
        public int To;
        public Vec2 A, B;
        public float Amount;
        public bool Hit;
        public WeaponID Weapon;
    }

    /// <summary>
    /// Round 9: everyone with a gun who isn't Harbor Patrol on foot (those stay in `City.Officers`): crew members in
    /// their hoods, rival crews when they feud, and the heavy police units sent at four and five stars. Fixed arrays,
    /// no allocation per step. They notice the player when their crew is hostile and they can see them, keep a
    /// distance, strafe, fire in bursts with real magazines and reloads, hit more often up close and less when the
    /// player is moving, flee when badly hurt (never the heavies), and go down (a knockdown fall) at 0. Rivals that
    /// feud shoot each other. Everything happens in sim points on the 2D street with tile line of sight.
    /// </summary>
    public sealed class Firefight
    {
        public const int Capacity = 64;
        public const int PoliceTeam = 8;
        public const int Teams = 9;
        public const double SightRange = 620, HoldDistance = 230, MoveSpeed = 62, FleeSpeed = 84;
        public const float NpcDamageScale = 0.34f;

        public readonly Hostile[] H = new Hostile[Capacity];
        public int Count { get; private set; }
        /// <summary>Teams that shoot the player on sight.</summary>
        public readonly bool[] HostileToPlayer = new bool[Teams];
        /// <summary>Crews feuding right now (a crew fights its rival when either is flagged).</summary>
        public readonly bool[] Feuding = new bool[Teams];

        public const int EventCapacity = 128;
        readonly CombatEvent[] events = new CombatEvent[EventCapacity];
        public long EventSerial { get; private set; }
        SplitMix64 rng;
        int nextId = 1;
        public int Downed { get; private set; }

        public Firefight(ulong seed) { rng = new SplitMix64(seed ^ 0xF1F1UL); HostileToPlayer[PoliceTeam] = true; }

        double U() => (rng.Next() >> 11) * (1.0 / (1UL << 53));

        /// <summary>The event `serial` (if it's still in the ring).</summary>
        public bool TryEvent(long serial, out CombatEvent e)
        {
            if (serial < 0 || serial >= EventSerial || EventSerial - serial > EventCapacity) { e = default; return false; }
            e = events[serial % EventCapacity];
            return true;
        }

        internal void Emit(CombatEventKind kind, int from, int to, Vec2 a, Vec2 b, float amount, bool hit, WeaponID w)
        {
            ref var e = ref events[EventSerial % EventCapacity];
            e.Kind = kind; e.From = from; e.To = to; e.A = a; e.B = b; e.Amount = amount; e.Hit = hit; e.Weapon = w;
            EventSerial++;
        }

        public int Spawn(int team, HostileRole role, Vec2 at, double heading, WeaponID weapon, int hood, float health = 100, float armor = 0)
        {
            int slot = -1;
            for (int i = 0; i < Capacity; i++) if (!H[i].Used) { slot = i; break; }
            if (slot < 0) return -1;
            var info = Arms.Info(weapon);
            H[slot] = new Hostile
            {
                Id = nextId++, Team = team, Role = role, State = HostileState.Idle, Position = at, Home = at, Heading = heading,
                Health = health, MaxHealth = health, Armor = armor, Weapon = weapon, Mag = Math.Max(1, info.Magazine), Hood = hood,
                Target = -2, Used = true, Cooldown = (float)(0.3 + U() * 0.8), Strafe = U() < 0.5 ? 1 : -1,
            };
            if (slot >= Count) Count = slot + 1;
            return slot;
        }

        public void Remove(int slot)
        {
            if (slot < 0 || slot >= Capacity) return;
            H[slot].Used = false;
            while (Count > 0 && !H[Count - 1].Used) Count--;
        }

        /// <summary>Removes everyone of a team (or of a hood when `hood` >= 0).</summary>
        public void Clear(int team = -1, int hood = -1)
        {
            for (int i = 0; i < Count; i++)
                if (H[i].Used && (team < 0 || H[i].Team == team) && (hood < 0 || H[i].Hood == hood)) H[i].Used = false;
            while (Count > 0 && !H[Count - 1].Used) Count--;
        }

        public int Alive(int team = -1)
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (H[i].Used && !H[i].IsDown && (team < 0 || H[i].Team == team)) n++;
            return n;
        }

        bool Enemies(int a, int b)
        {
            if (a == b) return false;
            if (a == PoliceTeam || b == PoliceTeam) return false;   // police heavies only hunt the player
            if (a >= Crews.All.Length || b >= Crews.All.Length) return false;
            return (Feuding[a] || Feuding[b]) && (Crews.All[a].Rival == b || Crews.All[b].Rival == a);
        }

        /// <summary>Makes a team hostile and puts everyone of it on alert at once (a shot fired at them, a raid).</summary>
        public void Alarm(int team, Vec2 at)
        {
            if (team >= 0 && team < Teams) HostileToPlayer[team] = true;
            for (int i = 0; i < Count; i++)
            {
                if (!H[i].Used || H[i].IsDown || H[i].Team != team) continue;
                if ((H[i].Position - at).Length < SightRange * 1.6) H[i].Aware = Math.Max(H[i].Aware, 1f);
            }
        }

        /// <summary>
        /// One step. `player` is where the player is, `onFoot` whether they can be shot directly (in a car the hits
        /// land on the car: `CarHits` counts them), `moving01` how fast they're moving (0..1, harder to hit).
        /// Damage to the player goes through `city.Hurt` (armour first).
        /// </summary>
        public void Step(double dt, City city, Vec2 player, bool onFoot, float moving01, bool playerDown)
        {
            var map = city.District;
            float fdt = (float)dt;
            for (int i = 0; i < Count; i++)
            {
                ref var h = ref H[i];
                if (!h.Used) continue;
                h.HitFlash = Math.Max(0, h.HitFlash - fdt * 3f);
                if (h.IsDown) { h.DownTime += fdt; continue; }
                if (h.Stagger > 0) { h.Stagger -= fdt; continue; }
                if (h.Reload > 0)
                {
                    h.Reload -= fdt;
                    if (h.Reload <= 0) h.Mag = Math.Max(1, Arms.Info(h.Weapon).Magazine);
                }

                // Who to fight: the player if the team is hostile and they can see them, else a feuding rival.
                var toP = player - h.Position;
                double dp = toP.Length;
                bool seesPlayer = !playerDown && HostileToPlayer[h.Team] && dp < SightRange && PatrolBrain.LineOfSight(h.Position, player, map);
                if (seesPlayer) h.Aware = Math.Min(1.5f, h.Aware + fdt * (h.Role == HostileRole.Lookout ? 3f : 1.6f));
                else h.Aware = Math.Max(0, h.Aware - fdt * 0.12f);
                int target = -2;
                Vec2 tpos = default;
                if (h.Aware >= 1f && HostileToPlayer[h.Team] && !playerDown) { target = -1; tpos = player; }
                else
                {
                    double best = SightRange;
                    for (int j = 0; j < Count; j++)
                    {
                        if (j == i || !H[j].Used || H[j].IsDown || !Enemies(h.Team, H[j].Team)) continue;
                        double d = (H[j].Position - h.Position).Length;
                        if (d < best && PatrolBrain.LineOfSight(h.Position, H[j].Position, map)) { best = d; target = j; tpos = H[j].Position; }
                    }
                }
                if (target == -1 && h.State == HostileState.Idle)
                    Emit(CombatEventKind.Spotted, i, -1, h.Position, player, 0, false, h.Weapon);
                h.Target = target;

                // Badly hurt: run (heavies and guards hold).
                bool flee = h.Health < h.MaxHealth * 0.3f && h.Role != HostileRole.Heavy && h.Role != HostileRole.Guard && target != -2;
                if (target == -2)
                {
                    h.State = h.Aware > 0.2f ? HostileState.Alert : HostileState.Idle;
                    // Drift back to their post.
                    var home = h.Home - h.Position;
                    if (home.Length > 20) Walk(ref h, h.Home, MoveSpeed * 0.5, dt, map);
                    continue;
                }
                var to = tpos - h.Position;
                double gap = to.Length;
                h.Heading = Math.Atan2(to.Y, to.X);
                bool sees = PatrolBrain.LineOfSight(h.Position, tpos, map);
                if (flee)
                {
                    h.State = HostileState.Flee;
                    Walk(ref h, h.Position - to * (200 / Math.Max(1, gap)), FleeSpeed, dt, map);
                    h.Heading = Math.Atan2(to.Y, to.X);
                    continue;
                }
                h.State = HostileState.Fight;
                var info = Arms.Info(h.Weapon);
                var spec = h.Weapon.Spec();
                double range = Math.Min(spec.Range, SightRange);
                if (!sees || gap > Math.Min(range * 0.85, HoldDistance * 1.8))
                    Walk(ref h, tpos, MoveSpeed, dt, map);
                else if (gap < HoldDistance * 0.5)
                    Walk(ref h, h.Position - to * (80 / Math.Max(1, gap)), MoveSpeed * 0.7, dt, map);
                else
                {
                    // Strafe across the line of fire, switching sides now and then.
                    var side = new Vec2(-to.Y, to.X) * (h.Strafe / Math.Max(1, gap));
                    Walk(ref h, h.Position + side * 60, MoveSpeed * 0.45, dt, map);
                    if (U() < dt * 0.4) h.Strafe = -h.Strafe;
                }
                h.Heading = Math.Atan2(to.Y, to.X);

                h.Cooldown -= fdt;
                if (!sees || gap > range || h.Cooldown > 0 || h.Reload > 0) continue;
                if (h.Mag <= 0)
                {
                    h.Reload = Math.Max(1.2f, info.ReloadSeconds * 1.2f);
                    Emit(CombatEventKind.Reload, i, -2, h.Position, h.Position, 0, false, h.Weapon);
                    continue;
                }
                // Bursts for automatics, a steadier rhythm for the rest; slower than the player.
                bool burstGap = info.Automatic && U() < 0.22;
                h.Cooldown = (float)(spec.FireInterval * (info.Automatic ? 1.6 : 2.2) * (0.85 + U() * 0.4) + (burstGap ? 0.9 : 0));
                h.Mag--;
                double accuracy = h.Role == HostileRole.Heavy ? 0.78 : h.Role == HostileRole.Lookout ? 0.5 : 0.6;
                double chance = accuracy * Math.Max(0.15, 1 - gap / (range * 1.15));
                if (target == -1)
                {
                    chance *= 1 - 0.45 * Math.Max(0, Math.Min(1, moving01));
                    if (!onFoot) chance *= 0.6;
                }
                bool hit = U() < chance;
                var at = tpos;
                if (!hit)
                {
                    var side = new Vec2(-to.Y, to.X) * (1 / Math.Max(1, gap));
                    at = tpos + side * ((U() < 0.5 ? -1 : 1) * (14 + U() * 30)) + to * (40 / Math.Max(1, gap));
                }
                Emit(CombatEventKind.Shot, i, target, h.Position, at, 0, hit, h.Weapon);
                if (!hit) continue;
                float dmg = info.Damage * Math.Max(1, info.Pellets / 2) * NpcDamageScale;
                if (target == -1)
                {
                    if (onFoot) city.Hurt(dmg);
                    else CarHits++;
                    Emit(CombatEventKind.PlayerHit, i, -1, h.Position, player, dmg, true, h.Weapon);
                }
                else Damage(target, dmg * 1.5f, h.Position, false, h.Weapon);
            }
        }

        /// <summary>Shots that landed on the player's car (the game turns them into hull damage).</summary>
        public int CarHits;

        void Walk(ref Hostile h, Vec2 target, double speed, double dt, District map)
        {
            var d = target - h.Position;
            double len = d.Length;
            if (len < 1) return;
            var next = h.Position + d * (Math.Min(len, speed * dt) / len);
            if (!map.Tile(next).IsSolid()) h.Position = next;
            else
            {
                // Slide along the wall: try each axis.
                var nx = new Vec2(next.X, h.Position.Y);
                var ny = new Vec2(h.Position.X, next.Y);
                if (!map.Tile(nx).IsSolid()) h.Position = nx;
                else if (!map.Tile(ny).IsSolid()) h.Position = ny;
            }
        }

        /// <summary>Damage to one slot (armour first). Returns true if it put them down.</summary>
        public bool Damage(int slot, float amount, Vec2 from, bool byPlayer, WeaponID weapon)
        {
            if (slot < 0 || slot >= Count || !H[slot].Used || H[slot].IsDown) return false;
            ref var h = ref H[slot];
            float soak = Math.Min(h.Armor, amount * 0.6f);
            h.Armor -= soak;
            h.Health -= amount - soak;
            h.HitFlash = 1f;
            h.Stagger = Math.Min(0.35f, 0.08f + amount * 0.006f);
            h.Aware = Math.Max(h.Aware, 1.2f);
            if (byPlayer) h.ByPlayer = true;
            Emit(CombatEventKind.HostileHit, byPlayer ? -1 : -2, slot, from, h.Position, amount, true, weapon);
            if (h.Health > 0) return false;
            h.Health = 0;
            h.State = HostileState.Down;
            h.DownTime = 0;
            Downed++;
            Emit(CombatEventKind.HostileDown, byPlayer ? -1 : -2, slot, from, h.Position, amount, true, weapon);
            return true;
        }

        /// <summary>
        /// The first hostile a ray from `origin` at `angle` passes through before `maxT` (points), with its distance.
        /// Bodies are circles of `BodyRadius`. -1 if none.
        /// </summary>
        public int Raycast(Vec2 origin, double angle, double maxT, out double t)
        {
            t = maxT;
            int best = -1;
            double cx = Math.Cos(angle), cy = Math.Sin(angle);
            for (int i = 0; i < Count; i++)
            {
                if (!H[i].Used || H[i].IsDown) continue;
                double rx = H[i].Position.X - origin.X, ry = H[i].Position.Y - origin.Y;
                double along = rx * cx + ry * cy;
                if (along <= 0 || along >= t) continue;
                double perp = Math.Abs(rx * cy - ry * cx);
                if (perp > BodyRadius) continue;
                t = along;
                best = i;
            }
            return best;
        }

        /// <summary>A body's hit radius in points (~0.5 m).</summary>
        public const double BodyRadius = 6.5;
    }

    /// <summary>
    /// Round 9 police escalation on top of the Swift heat model: patrols at one star, officers on foot with sidearms at
    /// two, armed officers (carbines: harder hits, tougher) at three, heavy units in armour at four, and the helicopter
    /// at five. Downing an officer raises the heat sharply.
    /// </summary>
    public static class PoliceResponse
    {
        public enum Tier { None, Patrol, Officers, Armed, Heavy, Air }

        public static Tier TierFor(int stars) =>
            stars <= 0 ? Tier.None : stars == 1 ? Tier.Patrol : stars == 2 ? Tier.Officers : stars == 3 ? Tier.Armed : stars == 4 ? Tier.Heavy : Tier.Air;

        /// <summary>Officers' hits on foot are multiplied by this.</summary>
        public static double DamageScale(int stars) => stars >= 4 ? 1.9 : stars == 3 ? 1.5 : 1.0;

        /// <summary>Health of an officer getting out of a cruiser.</summary>
        public static int OfficerHealth(int stars) => stars >= 4 ? 5 : stars == 3 ? 4 : Officer.MaxHealth;

        /// <summary>What an officer carries (the 3D model in their hands).</summary>
        public static WeaponID OfficerWeapon(int stars, int id) =>
            stars >= 4 ? (id % 2 == 0 ? WeaponID.BattleRifle : WeaponID.Carbine) : stars == 3 ? (id % 3 == 0 ? WeaponID.Shotgun : WeaponID.Carbine) : WeaponID.Pistol;

        /// <summary>Extra heat for putting an officer down (on top of the Swift ShotHeat and DownHeat).</summary>
        public const double KillHeat = 22.0;

        /// <summary>Heavy units sent on foot (Firefight's police team).</summary>
        public static int HeavyUnits(int stars) => stars >= 5 ? 4 : stars == 4 ? 2 : 0;

        public const float HeavyHealth = 190, HeavyArmor = 80;
    }
}
