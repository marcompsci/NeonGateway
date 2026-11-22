using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    public enum PursuitEventKind
    {
        StarsChanged, Spotted, PatrolContact, Busted, Ticketed,
        /// <summary>Round 5: a cruiser's PIT-lite nudge spun the player (Impact: how hard).</summary>
        Pit,
        /// <summary>Round 5: a roadblock went up ahead (To: the first cruiser's id).</summary>
        Roadblock,
    }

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
        public static PursuitEvent Pit(double impact) => new PursuitEvent(PursuitEventKind.Pit, impact: impact);
        public static PursuitEvent Roadblock(int id) => new PursuitEvent(PursuitEventKind.Roadblock, to: id);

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

        // Round 5 tactics (off for the Swift-era city; `City.EnableStreetLife` turns them on).
        /// <summary>Roadblocks at high heat, flanking and PIT-lite nudges, sweeping searches, faster cooling in hiding.</summary>
        public bool Tactics;
        /// <summary>Set by the city each step: the player is in a hiding spot (patrols only see them close up).</summary>
        public bool PlayerHidden;
        /// <summary>Set by the city each step: the player is in a parking garage (patrols barely see in).</summary>
        public bool PlayerInGarage;
        /// <summary>Patrol ids of the roadblock standing now (empty = none).</summary>
        public List<int> RoadblockIds = new List<int>();
        public double RoadblockAge { get; private set; }
        public int RoadblocksSet { get; private set; }
        public int Pits { get; private set; }
        double roadblockCooldown, pitCooldown, switchCooldown;

        public const int RoadblockStars = 3;
        public const double RoadblockLife = 40, RoadblockCooldown = 30, RoadblockDistance = 700;
        public const double HiddenVision = 180, GarageVision = 90;
        public const double PitCooldown = 5, PitTurn = 0.5;
        /// <summary>Hidden: heat starts cooling after this long out of sight, this many times faster.</summary>
        public const double HiddenGrace = 1.5, HiddenCooling = 2.5, GarageCooling = 4.0;
        /// <summary>Long unseen anywhere: cooling picks up a little after this long.</summary>
        public const double LongUnseen = 12, LongUnseenCooling = 1.5;
        public const double SwitchShare = 0.6, SwitchCooldown = 25;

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
                Tactics = Tactics,
                PlayerHidden = PlayerHidden,
                PlayerInGarage = PlayerInGarage,
                RoadblockIds = new List<int>(RoadblockIds),
                roadblockCooldown = roadblockCooldown,
                pitCooldown = pitCooldown,
                switchCooldown = switchCooldown,
            };
            c.RoadblockAge = RoadblockAge;
            c.RoadblocksSet = RoadblocksSet;
            c.Pits = Pits;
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

        bool InZone(ZoneKind kind, Vec2 pos)
        {
            var zones = District.ZoneArray;
            for (int i = 0; i < zones.Length; i++) if (zones[i].Kind == kind && zones[i].Rect.Contains(pos)) return true;
            return false;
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
            if (Tactics) AssignFlanks();
            double vision = !Tactics ? PatrolBrain.VisionRange : PlayerInGarage ? GarageVision : PlayerHidden ? HiddenVision : PatrolBrain.VisionRange;
            foreach (var p in Patrols)
            {
                if (PatrolBrain.Step(p, player, Heat.Stars, District, ref rng, dt, onFoot, Tactics, vision)) seen = true;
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
            // Round 8: plain loops (the lambdas captured `pos` and allocated every step).
            bool inRestricted = InZone(ZoneKind.Restricted, pos);
            bool inSafehouse = InZone(ZoneKind.Safehouse, pos);
            Heat = HeatSystem.Step(Heat, dt, seen || dispatching, inRestricted, inSafehouse);
            if (inSafehouse) DispatchTime = 0;
            if (Tactics) TacticsStep(ref player, dt, seen || dispatching, onFoot, events);
            if (seen && !IsSeen && Heat.Stars > 0) events.Add(PursuitEvent.Spotted);
            IsSeen = seen;

            // Bust meter: stopped right next to a chasing patrol.
            bool cornered = false;
            for (int i = 0; i < Patrols.Count && !cornered; i++)
                cornered = Patrols[i].Mode == PatrolMode.Chase && (Patrols[i].Car.Position - pos).Length < BustDistance;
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

        // MARK: Round 5 tactics

        /// <summary>Heat is cooling right now (stars showing, nobody can see the player).</summary>
        public bool Cooling => Heat.Stars > 0 && !IsSeen && DispatchTime <= 0 && Heat.TimeUnseen > (PlayerHidden || PlayerInGarage ? HiddenGrace : HeatRules.GraceSeconds);

        /// <summary>How many times the normal rate heat is cooling at (0 when it isn't).</summary>
        public double CoolingRate
        {
            get
            {
                if (!Cooling) return 0;
                if (!Tactics) return 1;
                if (PlayerInGarage) return GarageCooling;
                if (PlayerHidden) return HiddenCooling;
                return Heat.TimeUnseen > LongUnseen ? LongUnseenCooling : 1;
            }
        }

        public bool RoadblockUp => RoadblockIds.Count > 0;

        /// <summary>The second chaser runs wide on the right, the third on the left; the rest tail.</summary>
        void AssignFlanks()
        {
            int n = 0;
            for (int i = 0; i < Patrols.Count; i++)
            {
                var p = Patrols[i];
                if (p.Mode != PatrolMode.Chase || p.Roadblock) { p.FlankSide = 0; continue; }
                p.FlankSide = n == 1 ? 1 : n == 2 ? -1 : 0;
                n++;
            }
        }

        void TacticsStep(ref VehicleState player, double dt, bool seen, bool onFoot, List<PursuitEvent> events)
        {
            // Extra cooling while hiding, or after a long while out of sight.
            if (!seen && Heat.Points > 0)
            {
                double extra = 0;
                if (PlayerInGarage && Heat.TimeUnseen > HiddenGrace) extra = GarageCooling - (Heat.TimeUnseen > HeatRules.GraceSeconds ? 1 : 0);
                else if (PlayerHidden && Heat.TimeUnseen > HiddenGrace) extra = HiddenCooling - (Heat.TimeUnseen > HeatRules.GraceSeconds ? 1 : 0);
                else if (Heat.TimeUnseen > LongUnseen) extra = LongUnseenCooling - 1;
                if (extra > 0) Heat.Points = Math.Max(0, Heat.Points - HeatRules.DecayPerSecond * extra * dt);
            }

            // PIT-lite: a chaser alongside the rear quarter at speed nudges the tail round.
            pitCooldown -= dt;
            switchCooldown -= dt;
            if (!onFoot && pitCooldown <= 0 && player.Speed > 150)
            {
                double c = Math.Cos(player.Heading), s = Math.Sin(player.Heading);
                for (int i = 0; i < Patrols.Count; i++)
                {
                    var p = Patrols[i];
                    if (p.Mode != PatrolMode.Chase || p.Parked || p.Car.Speed < 140) continue;
                    var rel = p.Car.Position - player.Position;
                    double along = rel.X * c + rel.Y * s;
                    double side = rel.X * s - rel.Y * c;   // + = on the player's right
                    if (!(along < -4 && along > -46 && Math.Abs(side) > 8 && Math.Abs(side) < 42)) continue;
                    double turn = side > 0 ? -PitTurn : PitTurn;
                    player.Heading = Math.IEEERemainder(player.Heading + turn, 2 * Math.PI);
                    player.Velocity = player.Velocity * 0.8;
                    pitCooldown = PitCooldown;
                    Pits++;
                    events.Add(PursuitEvent.Pit(Math.Min(1, p.Car.Speed / 400)));
                    break;
                }
            }

            // Roadblocks.
            roadblockCooldown -= dt;
            if (RoadblockIds.Count > 0)
            {
                RoadblockAge += dt;
                double nearest = double.MaxValue;
                for (int i = RoadblockIds.Count - 1; i >= 0; i--)
                {
                    int k = IndexOfPatrol(RoadblockIds[i]);
                    if (k < 0) { RoadblockIds.RemoveAt(i); continue; }
                    nearest = Math.Min(nearest, (Patrols[k].Car.Position - player.Position).Length);
                }
                bool stale = RoadblockAge > RoadblockLife || (RoadblockAge > 8 && nearest > 1600) || (Heat.Stars == 0 && nearest > 500);
                if (stale || RoadblockIds.Count == 0) ClearRoadblock();
            }
            else if (Heat.Stars >= RoadblockStars && !onFoot && roadblockCooldown <= 0 && player.Speed > 120)
            {
                roadblockCooldown = 3;   // try again soon if there's nowhere to put one
                if (SetRoadblock(player) is int first)
                {
                    roadblockCooldown = RoadblockCooldown;
                    events.Add(PursuitEvent.Roadblock(first));
                }
            }
        }

        int IndexOfPatrol(int id)
        {
            for (int i = 0; i < Patrols.Count; i++) if (Patrols[i].Id == id) return i;
            return -1;
        }

        /// <summary>Two cruisers parked across a street ahead of the player. Returns the first one's id, or null.</summary>
        public int? SetRoadblock(VehicleState player)
        {
            var v = player.Velocity;
            double speed = v.Length;
            var dir = speed > 1 ? v * (1 / speed) : Vec2.Unit(player.Heading);
            var aim = player.Position + dir * RoadblockDistance;
            var c = District.Coord(aim);
            TileCoord? best = null;
            bool horizontal = false;
            double bestD = double.MaxValue;
            for (int dr = -3; dr <= 3; dr++)
                for (int dc = -3; dc <= 3; dc++)
                {
                    var t = new TileCoord(c.Col + dc, c.Row + dr);
                    if (District.Tile(t) != TileKind.Road) continue;
                    var p = District.Center(t);
                    var to = p - player.Position;
                    double d = to.Length;
                    if (d < 450 || d > 1000 || to.Dot(dir) < d * 0.8) continue;
                    // Block a street running the way the player is going.
                    bool h = Math.Abs(dir.X) >= Math.Abs(dir.Y);
                    if (StreetLanes.WidthAt(District, t, h) != 2) continue;
                    double score = (p - aim).Length;
                    if (score < bestD) { bestD = score; best = t; horizontal = h; }
                }
            if (!(best is TileCoord tile)) return null;
            double centre = StreetLanes.CentreAt(District, tile, horizontal);
            var mid = District.Center(tile);
            var at = horizontal ? new Vec2(mid.X, centre) : new Vec2(centre, mid.Y);
            var across = horizontal ? new Vec2(0, 1) : new Vec2(1, 0);
            double heading = horizontal ? Math.PI / 2 : 0;
            int firstId = nextID;
            foreach (int side in new[] { -1, 1 })
            {
                var patrol = new Patrol(nextID, new VehicleState(at + across * (54.0 * side), heading + (side > 0 ? Math.PI : 0)))
                {
                    Mode = PatrolMode.Chase, Parked = true, Roadblock = true, LastSeen = player.Position, ModeTime = 0,
                };
                Patrols.Add(patrol);
                RoadblockIds.Add(nextID);
                nextID++;
            }
            RoadblockAge = 0;
            RoadblocksSet++;
            return firstId;
        }

        /// <summary>The roadblock is packed up (its cruisers leave).</summary>
        public void ClearRoadblock()
        {
            foreach (var id in RoadblockIds)
            {
                int i = IndexOfPatrol(id);
                if (i >= 0 && Patrols[i].Roadblock) Patrols.RemoveAt(i);
            }
            RoadblockIds.Clear();
            RoadblockAge = 0;
        }

        /// <summary>Round 5: the player swapped cars where no unit could see. Heat drops, chasers fall back to searching
        /// the last sighting. False when it doesn't count (seen, no heat, or too soon after the last swap).</summary>
        public bool SwitchRide(Vec2 at)
        {
            if (!Tactics || switchCooldown > 0 || Heat.Stars == 0 || IsSeen || DispatchTime > 0) return false;
            foreach (var p in Patrols)
                if (!p.Roadblock && PatrolBrain.CanSee(p.Car, at, District)) return false;
            Heat.Points *= SwitchShare;
            foreach (var p in Patrols)
            {
                if (p.Roadblock || p.Mode != PatrolMode.Chase) continue;
                p.Mode = PatrolMode.Search;
                p.ModeTime = 0;
                p.Pilot = null;
                p.LastSeen ??= at;
            }
            switchCooldown = SwitchCooldown;
            return true;
        }

        /// <summary>Round 5: a respray at the body shop — the description on the radio is wrong now. Heat clears.</summary>
        public void ClearHeat()
        {
            Heat = new HeatState(0);
            BustProgress = 0;
            DispatchTime = 0;
            foreach (var p in Patrols)
            {
                if (p.Roadblock) continue;
                p.Mode = PatrolMode.Cruise;
                p.ModeTime = 0;
                p.LastSeen = null;
                p.Pilot = null;
            }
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
