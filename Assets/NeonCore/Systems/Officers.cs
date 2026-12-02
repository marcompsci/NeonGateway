using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>A Harbor Patrol officer out of the cruiser on foot.</summary>
    public struct Officer : IEquatable<Officer>
    {
        public readonly int Id;
        /// <summary>The cruiser they came from.</summary>
        public readonly int PatrolID;
        public Vec2 Position;
        public double Heading;
        public int Health;
        /// <summary>Walking back to the cruiser to drive off.</summary>
        public bool Returning;
        internal double FireCooldown;
        internal double DownTime;

        public const int MaxHealth = 3;

        public Officer(int id, int patrolID, Vec2 position, double heading, double fireCooldown)
        {
            Id = id;
            PatrolID = patrolID;
            Position = position;
            Heading = heading;
            Health = MaxHealth;
            Returning = false;
            FireCooldown = fireCooldown;
            DownTime = 0;
        }

        public bool IsDown => Health <= 0;

        public bool Equals(Officer o) =>
            Id == o.Id && PatrolID == o.PatrolID && Position == o.Position && Heading == o.Heading
            && Health == o.Health && Returning == o.Returning && FireCooldown == o.FireCooldown && DownTime == o.DownTime;
        public override bool Equals(object obj) => obj is Officer o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, PatrolID, Position, Health);
    }

    public enum StandoffKind { None, Warning, Firing }

    /// <summary>How a stop with officers on foot is going: none, a "Freeze!" warning with seconds left,
    /// or shots fired.</summary>
    public readonly struct Standoff : IEquatable<Standoff>
    {
        public readonly StandoffKind Kind;
        /// <summary>Warning: seconds left before they open fire.</summary>
        public readonly double Seconds;

        Standoff(StandoffKind kind, double seconds)
        {
            Kind = kind;
            Seconds = seconds;
        }

        public static readonly Standoff None = new Standoff(StandoffKind.None, 0);
        public static Standoff Warning(double seconds) => new Standoff(StandoffKind.Warning, seconds);
        public static readonly Standoff Firing = new Standoff(StandoffKind.Firing, 0);

        public int? SecondsLeft => Kind == StandoffKind.Warning ? Math.Max(1, (int)Math.Ceiling(Seconds)) : (int?)null;
        public bool IsFiring => Kind == StandoffKind.Firing;

        public bool Equals(Standoff o) => Kind == o.Kind && Seconds == o.Seconds;
        public override bool Equals(object obj) => obj is Standoff o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, Seconds);
        public static bool operator ==(Standoff a, Standoff b) => a.Equals(b);
        public static bool operator !=(Standoff a, Standoff b) => !a.Equals(b);
        public override string ToString() => Kind == StandoffKind.Warning ? $"Warning({Seconds})" : Kind.ToString();
    }

    /// <summary>The rules for officers on foot.</summary>
    public static class CopRules
    {
        /// <summary>A chasing cruiser this close to a slow player pulls over and the officers get out.</summary>
        public const double DismountDistance = 300.0;
        /// <summary>The player has to be slower than this for a cruiser to pull over.</summary>
        public const double DismountPlayerSpeed = 130.0;
        /// <summary>Officers only get out at this many stars, unless shot at.</summary>
        public const int DismountStars = 2;
        /// <summary>The warning before they shoot.</summary>
        public const double WarningSeconds = 5.0;
        public const double Range = 430.0;
        public const double FireInterval = 1.1;
        public const double WalkSpeed = 84.0;   // 6.6 m/s on foot: a little under the player's jog
        /// <summary>Officers close in to about this far and hold.</summary>
        public const double HoldDistance = 190.0;
        /// <summary>Health lost per hit on foot.</summary>
        public const double FootDamage = 7.0;
        /// <summary>Hits on a vehicle per hull point.</summary>
        public const int HitsPerHull = 3;
        /// <summary>The player this far from an officer: they head back to the cruiser.</summary>
        public const double RemountDistance = 900.0;
        /// <summary>Shooting at cops makes every cruiser this close pull over and fire back.</summary>
        public const double RetaliationRadius = 650.0;
        /// <summary>Standing still this long near an officer (not shooting) is giving up.</summary>
        public const double SurrenderSeconds = 2.5;
        public const double SurrenderDistance = 260.0;
        /// <summary>A knocked-down officer is picked up after this long.</summary>
        public const double DownSeconds = 20.0;
        public const double ShotHeat = 6.0;
        public const double DownHeat = 12.0;
    }

    public sealed partial class City
    {
        /// <summary>Officers getting out, warning, shooting, and getting back in. Runs after the patrols move.</summary>
        internal List<CityEvent> StepOfficers(double dt)
        {
            var events = new List<CityEvent>();
            var player = Player;
            int stars = Pursuit.Heat.Stars;
            SinceShot += dt;

            // Heat gone: nobody is after the player any more; officers walk back.
            if (stars == 0)
            {
                Standoff = Standoff.None;
                for (int i = 0; i < Officers.Count; i++)
                {
                    if (Officers[i].IsDown) continue;
                    var o = Officers[i];
                    o.Returning = true;
                    Officers[i] = o;
                }
            }

            // Pull over: chasing cruisers close to a slow player.
            bool hostile = Standoff.IsFiring;
            if (stars >= CopRules.DismountStars || (hostile && stars > 0))
            {
                foreach (var patrol in Pursuit.Patrols.ToList())
                {
                    if (patrol.Parked || patrol.Mode != PatrolMode.Chase) continue;
                    double gap = (patrol.Car.Position - player.Position).Length;
                    if (!(gap < CopRules.DismountDistance) || !(player.Speed < CopRules.DismountPlayerSpeed)
                        || !PatrolBrain.LineOfSight(patrol.Car.Position, player.Position, District)) continue;
                    events.AddRange(Dismount(patrol.Id));
                }
            }

            // The warning runs out.
            if (Standoff.Kind == StandoffKind.Warning)
            {
                double left = Standoff.Seconds - dt;
                if (left <= 0)
                {
                    Standoff = Standoff.Firing;
                    events.Add(CityEvent.CopsOpenFire);
                }
                else
                {
                    Standoff = Standoff.Warning(left);
                }
            }

            // Officers move and shoot.
            int hullHits = 0;
            for (int i = 0; i < Officers.Count; i++)
            {
                if (Officers[i].IsDown)
                {
                    var down = Officers[i];
                    down.DownTime += dt;
                    Officers[i] = down;
                    continue;
                }
                var o = Officers[i];
                var toPlayer = player.Position - o.Position;
                double gap = toPlayer.Length;
                if (gap > CopRules.RemountDistance || (CurrentVehicleIndex != null && player.Speed > 250 && gap > 450))
                    o.Returning = true;
                if (o.Returning)
                {
                    int patrolID = o.PatrolID;
                    Vec2? car = Pursuit.Patrols.FirstOrDefault(p => p.Id == patrolID)?.Car.Position;
                    if (!(car is Vec2 carPos))
                    {
                        o.DownTime = CopRules.DownSeconds + 1;   // no cruiser left: gone
                        Officers[i] = o;
                        continue;
                    }
                    o = WalkOfficer(o, carPos, dt);
                    if ((carPos - o.Position).Length < 36) o.DownTime = CopRules.DownSeconds + 1;
                    Officers[i] = o;
                    continue;
                }
                bool sees = PatrolBrain.LineOfSight(o.Position, player.Position, District);
                o.Heading = Math.Atan2(toPlayer.Y, toPlayer.X);
                if (gap > CopRules.HoldDistance || !sees)
                {
                    o = WalkOfficer(o, player.Position, dt);
                    o.Heading = Math.Atan2(toPlayer.Y, toPlayer.X);
                }
                o.FireCooldown -= dt;
                if (Standoff.IsFiring && sees && gap < CopRules.Range && o.FireCooldown <= 0)
                {
                    o.FireCooldown = CopRules.FireInterval * (0.85 + (double)(Rng.Next() % 30) / 100);
                    // Closer is likelier; a car on the move is hard to hit.
                    double chance = Math.Min(0.7, Math.Max(0.2, 0.78 - gap / 700));
                    if (CurrentVehicleIndex != null && player.Speed > 120) chance *= 0.5;
                    bool hit = (double)(Rng.Next() % 1000) / 1000 < chance;
                    var to = player.Position;
                    if (!hit)
                    {
                        var side = new Vec2(-toPlayer.Y, toPlayer.X) * (1 / Math.Max(1, gap));
                        to = player.Position + side * (Rng.Next() % 2 == 0 ? 34 : -34) + toPlayer * (60 / Math.Max(1, gap));
                    }
                    events.Add(CityEvent.CopShot(new ShotTrace(o.Position, to, hit)));
                    if (hit)
                    {
                        Hits++;
                        if (CurrentVehicleIndex != null) hullHits++;
                        else Hurt(CopRules.FootDamage * PoliceResponse.DamageScale(stars));   // Round 9: armed and heavy units hit harder
                        events.Add(CityEvent.Impact(0.35));
                    }
                }
                Officers[i] = o;
            }
            if (hullHits > 0 && CurrentVehicleIndex is int v)
            {
                CopHullHits += hullHits;
                while (CopHullHits >= CopRules.HitsPerHull)
                {
                    CopHullHits -= CopRules.HitsPerHull;
                    Vehicles[v].Damage += 1;
                }
            }

            // Picked up / back in the car.
            // Round 8: look before building the list (it was made, empty, every step).
            bool anyGone = false;
            for (int i = 0; i < Officers.Count && !anyGone; i++) anyGone = Officers[i].DownTime > CopRules.DownSeconds;
            var gone = anyGone ? Officers.Where(o => o.DownTime > CopRules.DownSeconds).ToList() : null;
            if (gone != null && gone.Count > 0)
            {
                Officers.RemoveAll(o => o.DownTime > CopRules.DownSeconds);
                foreach (int id in gone.Select(o => o.PatrolID).Distinct())
                {
                    if (Officers.Any(o => o.PatrolID == id && !o.IsDown)) continue;
                    Officers.RemoveAll(o => o.PatrolID == id);
                    Pursuit.SetParked(id, false);
                }
            }
            // A cruiser whose officers are all down sits there until they're picked up.
            if (Officers.Count == 0 && !Standoff.IsFiring) Standoff = Standoff.None;

            // Giving up: standing still near an officer without shooting.
            // Round 9: officers on the street can't cuff a player who is up on a roof or a wall.
            bool nearOfficer = PlayerElevation < 2.5 && Officers.Any(o => !o.IsDown && !o.Returning
                                                 && (o.Position - player.Position).Length < CopRules.SurrenderDistance);
            if (nearOfficer && player.Speed < 25 && SinceShot > 1 && stars > 0) SurrenderTime += dt;
            else SurrenderTime = Math.Max(0, SurrenderTime - dt * 2);
            if (SurrenderTime >= CopRules.SurrenderSeconds)
            {
                SurrenderTime = 0;
                var caught = Pursuit.Caught();
                if (caught.Kind == PursuitEventKind.Ticketed)
                {
                    Reports.Clear();
                    Stats.TicketsPaid += 1;
                    Standoff = Standoff.None;
                    for (int i = 0; i < Officers.Count; i++)
                    {
                        if (Officers[i].IsDown) continue;
                        var o = Officers[i];
                        o.Returning = true;
                        Officers[i] = o;
                    }
                    events.Add(CityEvent.Ticketed);
                }
                else
                {
                    events.Add(CityEvent.Busted);
                }
            }
            return events;
        }

        /// <summary>Fraction of the surrender (0...1), for the HUD.</summary>
        public double SurrenderFraction => Math.Min(1, SurrenderTime / CopRules.SurrenderSeconds);

        /// <summary>A cruiser pulls over and two officers step out either side.</summary>
        List<CityEvent> Dismount(int patrolID)
        {
            var patrol = Pursuit.Patrols.FirstOrDefault(p => p.Id == patrolID);
            if (patrol == null || patrol.Parked) return new List<CityEvent>();
            Pursuit.SetParked(patrolID, true);
            var car = patrol.Car;
            var side = new Vec2(-Math.Sin(car.Heading), Math.Cos(car.Heading));
            foreach (double sign in new[] { 1.0, -1.0 })
            {
                var spot = car.Position + side * (sign * 42);
                if (District.Tile(spot).IsSolid()) spot = car.Position - car.Forward * 50;
                Officers.Add(new Officer(NextOfficerID, patrolID, spot, car.Heading,
                                         Standoff.IsFiring ? 0.25 + (NextOfficerID % 3) * 0.2 : CopRules.FireInterval));
                // Round 9: tougher officers at three stars and up (Combat/Firefight.cs PoliceResponse).
                var fresh = Officers[Officers.Count - 1];
                fresh.Health = PoliceResponse.OfficerHealth(Pursuit.Heat.Stars);
                Officers[Officers.Count - 1] = fresh;
                NextOfficerID++;
            }
            var events = new List<CityEvent> { CityEvent.OfficersOut(patrolID) };
            if (Standoff == Standoff.None)
            {
                Standoff = Standoff.Warning(CopRules.WarningSeconds);
                events.Add(CityEvent.CopsWarning);
            }
            return events;
        }

        Officer WalkOfficer(Officer officer, Vec2 target, double dt)
        {
            var o = officer;
            var delta = target - o.Position;
            double d = delta.Length;
            if (!(d > 1)) return o;
            var body = new VehicleState(o.Position + delta * (Math.Min(d, CopRules.WalkSpeed * dt) / d), o.Heading);
            body = Collision.Resolve(body, FootDynamics.Radius, District.SolidsNear(body.Position, FootDynamics.Radius), 0).State;
            o.Position = body.Position;
            o.Heading = Math.Atan2(delta.Y, delta.X);
            return o;
        }

        /// <summary>The player shot at Harbor Patrol: no more warnings. Nearby cruisers pull over and every
        /// officer fires back at once.</summary>
        internal List<CityEvent> ProvokeCops(Vec2 origin)
        {
            var events = new List<CityEvent>();
            bool wasFiring = Standoff.IsFiring;
            Standoff = Standoff.Firing;
            // Shooting at Harbor Patrol is at least "Wanted" (two stars).
            double wanted = HeatRules.StarThresholds[CopRules.DismountStars - 1];
            if (Pursuit.Heat.Points < wanted) Pursuit.Add(HeatEvent.MissionEvent(wanted - Pursuit.Heat.Points + 1));
            for (int i = 0; i < Officers.Count; i++)
            {
                if (Officers[i].IsDown) continue;
                var o = Officers[i];
                o.Returning = false;
                o.FireCooldown = Math.Min(o.FireCooldown, 0.2);
                Officers[i] = o;
            }
            foreach (var patrol in Pursuit.Patrols.ToList())
            {
                if (patrol.Parked || !((patrol.Car.Position - origin).Length < CopRules.RetaliationRadius)) continue;
                events.AddRange(Dismount(patrol.Id));
            }
            if (!wasFiring) events.Add(CityEvent.CopsOpenFire);
            return events;
        }

        /// <summary>A shot lands on an officer.</summary>
        internal List<CityEvent> HitOfficer(int id, int damage, Vec2 origin)
        {
            int i = Officers.FindIndex(o => o.Id == id);
            if (i < 0 || Officers[i].IsDown) return new List<CityEvent>();
            Pursuit.Add(HeatEvent.MissionEvent(CopRules.ShotHeat));
            var events = ProvokeCops(origin);
            var officer = Officers[i];
            officer.Health -= Math.Max(1, damage);
            Officers[i] = officer;
            if (officer.IsDown)
            {
                Pursuit.Add(HeatEvent.MissionEvent(CopRules.DownHeat + PoliceResponse.KillHeat));   // Round 9: downing police raises heat sharply
                PoliceDowned++;
                events.Add(CityEvent.OfficerDown(id));
                // Every officer carries a sidearm; it lands in the street.
                events.AddRange(Drop(WeaponID.Pistol, WeaponID.Pistol.Spec().AmmoPack, officer.Position));
            }
            return events;
        }
    }
}
