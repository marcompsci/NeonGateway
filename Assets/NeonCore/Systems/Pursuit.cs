using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    public enum PursuitEventKind { StarsChanged, Spotted, PatrolContact, Busted, Ticketed }

    public readonly struct PursuitEvent : IEquatable<PursuitEvent>
    {
        public readonly PursuitEventKind Kind;
        public readonly int From;
        public readonly int To;
        public readonly double Impact;

        PursuitEvent(PursuitEventKind kind, int from = 0, int to = 0, double impact = 0)
        {
            Kind = kind;
            From = from;
            To = to;
            Impact = impact;
        }

        public static PursuitEvent StarsChanged(int from, int to) => new PursuitEvent(PursuitEventKind.StarsChanged, from, to);
        /// <summary>A patrol caught sight of the player while they had heat.</summary>
        public static readonly PursuitEvent Spotted = new PursuitEvent(PursuitEventKind.Spotted);
        public static PursuitEvent PatrolContact(double impact) => new PursuitEvent(PursuitEventKind.PatrolContact, impact: impact);
        public static readonly PursuitEvent Busted = new PursuitEvent(PursuitEventKind.Busted);
        /// <summary>Caught with only a little heat: a ticket instead of an arrest. Heat clears.</summary>
        public static readonly PursuitEvent Ticketed = new PursuitEvent(PursuitEventKind.Ticketed);

        public bool Equals(PursuitEvent o) => Kind == o.Kind && From == o.From && To == o.To && Impact == o.Impact;
        public override bool Equals(object obj) => obj is PursuitEvent o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, From, To, Impact);
        public static bool operator ==(PursuitEvent a, PursuitEvent b) => a.Equals(b);
        public static bool operator !=(PursuitEvent a, PursuitEvent b) => !a.Equals(b);
        public override string ToString() => Kind switch
        {
            PursuitEventKind.StarsChanged => $"StarsChanged({From}->{To})",
            PursuitEventKind.PatrolContact => $"PatrolContact({Impact})",
            _ => Kind.ToString(),
        };
    }

    /// <summary>Everything Harbor Patrol: the cruisers, the player's heat, and the bust meter.</summary>
    public sealed class Pursuit
    {
        public readonly District District;
        public List<Patrol> Patrols = new List<Patrol>();
        /// <summary>A field (not a property) so `pursuit.Heat.Points = x` works.</summary>
        public HeatState Heat;
        /// <summary>Seconds spent stopped next to a chasing patrol; at `BustSeconds` the player is busted.</summary>
        public double BustProgress { get; private set; }
        public bool IsSeen { get; private set; }
        public bool IsBusted { get; private set; }
        /// <summary>Seconds left on a dispatch radio fix: patrols know where the player is, heat can't cool.</summary>
        public double DispatchTime { get; private set; }

        SplitMix64 rng;
        int nextID;
        double spawnCooldown;
        double contactCooldown;

        /// <summary>Cruisers on the streets even with no heat.</summary>
        public const int BasePatrols = 2;
        public const int MaxPatrols = 5;
        public const double BustSeconds = 3.0;
        public const double BustDistance = 90.0;
        /// <summary>Below this speed next to a chasing patrol, the bust meter fills.</summary>
        public const double BustSpeed = 70.0;
        public const double SpawnMinDistance = 900.0;
        public const double DespawnDistance = 1100.0;
        public const double ContactImpact = 40.0;
        /// <summary>The player has to be driving into a patrol at least this fast for a bump to add heat.</summary>
        public const double PlayerRamSpeed = 100.0;
        /// <summary>Dispatch fix on a job that starts hot, and on each new star.</summary>
        public const double HotStartDispatch = 10.0;
        public const double NewStarDispatch = 3.0;
        /// <summary>At this many stars or fewer, getting caught means a ticket, not an arrest.</summary>
        public const int TicketMaxStars = 1;
        public const int TicketFine = 150;

        Pursuit(District district) { District = district; }

        public Pursuit(District district, VehicleState player, double startingHeat = 0, ulong seed = 1)
        {
            District = district;
            Heat = new HeatState(startingHeat);
            rng = new SplitMix64(seed);
            for (int n = 0; n < BasePatrols; n++)
                Spawn(player.Position, SpawnMinDistance, PatrolMode.Cruise, null);
            // A job that starts hot has units already responding to where the player is.
            int upTo = Math.Max(BasePatrols, DesiredPatrols);
            for (int n = BasePatrols; n < upTo; n++)
                Spawn(player.Position, 450, PatrolMode.Search, player.Position);
            if (Heat.Stars > 0)
            {
                foreach (var p in Patrols)
                {
                    if (p.Mode != PatrolMode.Cruise) continue;
                    p.Mode = PatrolMode.Search;
                    p.LastSeen = player.Position;
                }
                DispatchTime = HotStartDispatch;
            }
        }

        public Pursuit Clone()
        {
            var c = new Pursuit(District)
            {
                Patrols = Patrols.Select(p => p.Clone()).ToList(),
                Heat = Heat,
                rng = rng,
                nextID = nextID,
                spawnCooldown = spawnCooldown,
                contactCooldown = contactCooldown,
            };
            c.BustProgress = BustProgress;
            c.IsSeen = IsSeen;
            c.IsBusted = IsBusted;
            c.DispatchTime = DispatchTime;
            return c;
        }

        public int DesiredPatrols => Math.Min(MaxPatrols, Math.Max(BasePatrols, Heat.Stars));
        public int ChasingCount => Patrols.Count(p => p.Mode == PatrolMode.Chase);

        /// <summary>Adds heat from something the player did (a crash, a job event).</summary>
        public List<PursuitEvent> Add(HeatEvent e)
        {
            int before = Heat.Stars;
            Heat = HeatSystem.Apply(e, Heat);
            if (Heat.Stars > before) DispatchTime = Math.Max(DispatchTime, NewStarDispatch);
            return before == Heat.Stars
                ? new List<PursuitEvent>()
                : new List<PursuitEvent> { PursuitEvent.StarsChanged(before, Heat.Stars) };
        }

        /// <summary>A job alarm: heat jumps, dispatch gets a radio fix, units are sent from nearby.</summary>
        public List<PursuitEvent> RaiseAlarm(double points, Vec2 position)
        {
            var events = Add(HeatEvent.MissionEvent(points));
            Heat.TimeUnseen = 0;
            DispatchTime = Math.Max(DispatchTime, HotStartDispatch);
            foreach (var p in Patrols)
            {
                if (p.Mode == PatrolMode.Chase) continue;
                p.Mode = PatrolMode.Search;
                p.ModeTime = 0;
                p.LastSeen = position;
            }
            while (Patrols.Count < DesiredPatrols)
            {
                int before = Patrols.Count;
                Spawn(position, 450, PatrolMode.Search, position);
                if (Patrols.Count == before) break;
            }
            spawnCooldown = 2;
            return events;
        }

        /// <summary>Heat gone and units back on patrol (after a live-play knockout).</summary>
        public void CalmDown()
        {
            Heat = new HeatState(0);
            BustProgress = 0;
            DispatchTime = 0;
            IsBusted = false;
            foreach (var p in Patrols)
            {
                p.Mode = PatrolMode.Cruise;
                p.ModeTime = 0;
                p.LastSeen = null;
                p.Parked = false;
            }
        }

        /// <summary>A witness's call: heat goes up and every unit not already chasing heads to the scene.</summary>
        public List<PursuitEvent> Report(double points, Vec2 position)
        {
            var events = Add(HeatEvent.MissionEvent(points));
            foreach (var p in Patrols)
            {
                if (p.Mode == PatrolMode.Chase) continue;
                p.Mode = PatrolMode.Search;
                p.ModeTime = 0;
                p.LastSeen = position;
            }
            return events;
        }

        /// <summary>A shot hits a cruiser. Every unit learns where the shooter is. True when that cruiser
        /// is disabled (it's removed).</summary>
        public bool DamagePatrol(int id, int amount, Vec2 shooter)
        {
            int i = Patrols.FindIndex(p => p.Id == id);
            if (i < 0) return false;
            Patrols[i].Health -= amount;
            foreach (var p in Patrols)
            {
                p.Mode = PatrolMode.Chase;
                p.ModeTime = 0;
                p.LastSeen = shooter;
            }
            if (Patrols[i].Health > 0) return false;
            Patrols.RemoveAt(i);
            spawnCooldown = Math.Max(spawnCooldown, 4);
            return true;
        }

        public List<PursuitEvent> Step(ref VehicleState player, double dt, bool onFoot = false)
        {
            if (IsBusted) return new List<PursuitEvent>();
            var events = new List<PursuitEvent>();
            int starsBefore = Heat.Stars;
            // The bust check uses the player's own speed, before any bump from a patrol.
            double playerSpeed = player.Speed;

            // Dispatch radio: every unit homes in on the player's live position.
            DispatchTime = Math.Max(0, DispatchTime - dt);
            bool dispatching = DispatchTime > 0 && Heat.Stars > 0;
            if (dispatching)
            {
                foreach (var p in Patrols)
                {
                    p.Mode = PatrolMode.Chase;
                    p.ModeTime = 0;
                    p.LastSeen = player.Position;
                }
            }

            // Patrols think and drive.
            bool seen = false;
            foreach (var p in Patrols)
            {
                if (PatrolBrain.Step(p, player, Heat.Stars, District, ref rng, dt, onFoot)) seen = true;
            }

            // Bumps: player against patrols, then patrols against each other.
            contactCooldown -= dt;
            foreach (var p in Patrols)
            {
                // How hard the player was driving into this patrol (not the other way round).
                var toPatrol = p.Car.Position - player.Position;
                double gap = toPatrol.Length;
                double playerInto = gap > 0.001 ? player.Velocity.Dot(toPatrol * (1 / gap)) : 0;
                double impact = Collision.Separate(ref player, ref p.Car, PatrolBrain.Spec.Radius);
                if (impact > ContactImpact && contactCooldown <= 0)
                {
                    contactCooldown = 0.5;
                    // Ramming a patrol is a crime; being rammed by one isn't.
                    if (playerInto > PlayerRamSpeed) Heat = HeatSystem.Apply(HeatEvent.PatrolHit, Heat);
                    events.Add(PursuitEvent.PatrolContact(impact));
                    // A patrol that gets hit knows exactly where you are.
                    p.Mode = PatrolMode.Chase;
                    p.ModeTime = 0;
                    p.LastSeen = player.Position;
                }
            }
            if (Patrols.Count > 1)
            {
                for (int i = 0; i < Patrols.Count - 1; i++)
                {
                    for (int j = i + 1; j < Patrols.Count; j++)
                    {
                        var a = Patrols[i].Car;
                        var b = Patrols[j].Car;
                        if (Collision.Separate(ref a, ref b, PatrolBrain.Spec.Radius) > 0
                            || a.Position != Patrols[i].Car.Position)
                        {
                            Patrols[i].Car = a;
                            Patrols[j].Car = b;
                        }
                    }
                }
            }

            // Heat.
            var pos = player.Position;
            bool inRestricted = District.Zones.Values.Any(z => z.Kind == ZoneKind.Restricted && z.Rect.Contains(pos));
            bool inSafehouse = District.Zones.Values.Any(z => z.Kind == ZoneKind.Safehouse && z.Rect.Contains(pos));
            Heat = HeatSystem.Step(Heat, dt, seen || dispatching, inRestricted, inSafehouse);
            if (inSafehouse) DispatchTime = 0;
            if (seen && !IsSeen && Heat.Stars > 0) events.Add(PursuitEvent.Spotted);
            IsSeen = seen;

            // Bust meter: stopped right next to a chasing patrol.
            bool cornered = Patrols.Any(p => p.Mode == PatrolMode.Chase && (p.Car.Position - pos).Length < BustDistance);
            if (cornered && playerSpeed < BustSpeed) BustProgress += dt;
            else BustProgress = Math.Max(0, BustProgress - dt * 2);
            if (BustProgress >= BustSeconds) events.Add(Caught());

            // Bring units in or send them home to match the heat.
            spawnCooldown -= dt;
            if (Patrols.Count < DesiredPatrols && spawnCooldown <= 0)
            {
                bool responding = Heat.Stars > 0;
                Spawn(player.Position, SpawnMinDistance, responding ? PatrolMode.Search : PatrolMode.Cruise,
                      responding ? player.Position : (Vec2?)null);
                spawnCooldown = 2;
            }
            else if (Patrols.Count > DesiredPatrols)
            {
                int i = Patrols.FindIndex(p => p.Mode == PatrolMode.Cruise && (p.Car.Position - pos).Length > DespawnDistance);
                if (i >= 0) Patrols.RemoveAt(i);
            }

            if (Heat.Stars > starsBefore) DispatchTime = Math.Max(DispatchTime, NewStarDispatch);
            if (Heat.Stars != starsBefore) events.Insert(0, PursuitEvent.StarsChanged(starsBefore, Heat.Stars));
            return events;
        }

        /// <summary>The player gave up (or was boxed in): a ticket with little heat, otherwise an arrest.</summary>
        public PursuitEvent Caught()
        {
            if (Heat.Stars <= TicketMaxStars)
            {
                // A warning and a fine: heat clears and the units go back to patrolling.
                BustProgress = 0;
                Heat.Points = 0;
                DispatchTime = 0;
                foreach (var p in Patrols)
                {
                    p.Mode = PatrolMode.Cruise;
                    p.ModeTime = 0;
                    p.LastSeen = null;
                }
                return PursuitEvent.Ticketed;
            }
            IsBusted = true;
            return PursuitEvent.Busted;
        }

        /// <summary>A unit arrives already chasing (a dispatcher sending backup to a spot).</summary>
        public void DispatchUnit(Vec2 position, double heading)
        {
            var patrol = new Patrol(nextID, new VehicleState(position, heading)) { Mode = PatrolMode.Chase };
            Patrols.Add(patrol);
            nextID++;
        }

        /// <summary>Officers pulled over (or set off again).</summary>
        internal void SetParked(int id, bool parked)
        {
            var p = Patrols.FirstOrDefault(x => x.Id == id);
            if (p == null) return;
            p.Parked = parked;
            if (parked) p.Mode = PatrolMode.Chase;
            p.ModeTime = 0;
        }

        void Spawn(Vec2 p, double minDistance, PatrolMode mode, Vec2? lastSeen)
        {
            var spot = PatrolBrain.RandomRoadPoint(District, p, minDistance, ref rng);
            if (!(spot is Vec2 s)) return;
            // Face roughly toward the player so responders don't start by driving away.
            var toward = p - s;
            var patrol = new Patrol(nextID, new VehicleState(s, Math.Atan2(toward.Y, toward.X)))
            {
                Mode = mode,
                LastSeen = lastSeen,
            };
            Patrols.Add(patrol);
            nextID++;
        }
    }
}
