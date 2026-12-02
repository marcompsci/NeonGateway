using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>Port Aurora while the player is in it: their body or vehicle, every other vehicle, the
    /// crowd, weapons lying around and Harbor Patrol. Pure and steppable; the scene only draws it and
    /// feeds it input. A class: use `Clone()` where Swift copied the value.</summary>
    public sealed partial class City
    {
        // Tuning. Heat numbers are in the same points as `HeatRules`.
        /// <summary>How close the player must be to a vehicle's centre to get in.</summary>
        public const double EnterDistance = 72.0;
        /// <summary>Can't bail out above this speed.</summary>
        public const double ExitMaxSpeed = 90.0;
        public const double MaxHealth = 100.0;
        /// <summary>Taking a car a patrol can see.</summary>
        public const double TheftHeat = 15.0;
        /// <summary>A shot fired where a patrol can see it.</summary>
        public const double GunfireHeat = 3.0;
        public const double PedestrianHitHeat = 10.0;
        public const double PatrolShotHeat = 6.0;
        public const double PatrolDisabledHeat = 20.0;
        /// <summary>Hitting someone with a vehicle faster than this knocks them down.</summary>
        public const double RunOverSpeed = 70.0;
        public const double PickupRadius = 44.0;
        public const double PickupRespawn = 60.0;
        /// <summary>A wreck throws the player clear with this much health lost.</summary>
        public const double WreckHealthLoss = 15.0;
        /// <summary>A wall hit at least this fast costs a hull point.</summary>
        public const double HardHitSpeed = 260.0;
        /// <summary>A patrol bump closing at least this fast costs a hull point (or health on foot).</summary>
        public const double PatrolRamSpeed = 150.0;
        public const int CrowdSize = 28;
        /// <summary>Chance a civilian who gets knocked down drops a pistol.</summary>
        public const double CivilianDropChance = 0.25;
        /// <summary>Seconds a dropped gun stays on the ground.</summary>
        public const double DropLifetime = 45.0;
        public const double DealerAwaySeconds = 45.0;
        public const double DealerRobHeat = 15.0;
        /// <summary>How close to stand to trade with the dealer.</summary>
        public const double DealerTalkDistance = 64.0;
        /// <summary>Live play: weapon-damage points a car does to another player on foot.</summary>
        public const int RunOverDamage = 4;
        /// <summary>Bystanders this close (with a clear view) see a crime.</summary>
        public const double WitnessRange = 380.0;
        /// <summary>Seconds a witness takes to get through to Harbor Patrol.</summary>
        public const double ReportDelay = 4.0;
        /// <summary>Heat kept when the witness described a ride the player has since swapped.</summary>
        public const double WrongRideShare = 0.5;

        /// <summary>Pass as `dealer` to the constructor for a city with no dealer (Swift passed `nil`);
        /// leaving `dealer` null uses the docks dealer, like Swift's default.</summary>
        public static readonly TileCoord NoDealer = new TileCoord(int.MinValue, int.MinValue);

        public readonly District District;
        public List<CityVehicle> Vehicles = new List<CityVehicle>();
        /// <summary>Everyday drivers (see Traffic.cs).</summary>
        public List<TrafficCar> Traffic = new List<TrafficCar>();
        public PlayerMode Mode;
        /// <summary>The player's body; only meaningful on foot (it rides along while driving).</summary>
        public VehicleState Foot;
        public double Health = MaxHealth;
        /// <summary>On the skateboard (on foot only): faster, no sprint, tricks.</summary>
        public bool OnBoard;
        public SkateSession Skate = new SkateSession();
        /// <summary>Sprint stamina on foot, 0...1.</summary>
        public double Stamina = 1.0;
        public Inventory Inventory;
        public Crowd Crowd;
        public List<WeaponPickup> Pickups = new List<WeaponPickup>();
        public Dealer? Dealer;
        public Pursuit Pursuit;
        /// <summary>Knocks taken this run (walls, patrols, people), for scoring.</summary>
        public int Hits;
        /// <summary>Upgrades applied to vehicles the player owns.</summary>
        public readonly UpgradeLevels Tuning;
        /// <summary>The player's skill levels.</summary>
        public readonly SkillLevels Skills;
        /// <summary>Auto-aim cone multiplier from Settings.</summary>
        public readonly double AimAssist;
        /// <summary>Wet roads change grip (Unity: set by the weather view as the street soaks and dries).</summary>
        public Weather Weather;
        /// <summary>Witness calls on their way to Harbor Patrol.</summary>
        public List<CrimeReport> Reports = new List<CrimeReport>();
        /// <summary>What the player did this trip, for skills.</summary>
        public RunStats Stats;
        /// <summary>Live play: other players, refreshed by the session every frame.</summary>
        public List<RemoteAvatar> Remotes = new List<RemoteAvatar>();
        /// <summary>Live play: who last hit the player.</summary>
        public string LastAttacker { get; private set; }

        double fireCooldown;
        /// <summary>Harbor Patrol officers out on foot.</summary>
        public List<Officer> Officers = new List<Officer>();
        public Standoff Standoff = Standoff.None;
        internal int NextOfficerID;
        internal int CopHullHits;
        internal double SurrenderTime;
        /// <summary>Seconds since the player last fired.</summary>
        internal double SinceShot = 99.0;
        internal double PunchCooldown;
        /// <summary>The trick in the air (for the landed event).</summary>
        internal SkateSession.Trick? LastTrick;
        /// <summary>How dazed each person is from punches (by pedestrian id).</summary>
        internal Dictionary<int, double> Daze = new Dictionary<int, double>();
        /// <summary>Where AIM is locked on right now, for the scene's reticle.</summary>
        public Vec2? AimLock { get; private set; }
        double impactCooldown;
        double ramCooldown;
        int nextVehicleID;
        int nextPickupID = 1000;
        /// <summary>The last vehicle the player drove (Round 5: switching cars).</summary>
        int lastDriven = -1;
        internal SplitMix64 Rng;

        City(District district, UpgradeLevels tuning, SkillLevels skills, double aimAssist, Weather weather)
        {
            District = district;
            Tuning = tuning;
            Skills = skills;
            AimAssist = aimAssist;
            Weather = weather;
        }

        /// <param name="playerVehicle">The car the player starts in (their own), or null to start on foot.</param>
        /// <param name="parked">null = `District.DocksParked`.</param>
        /// <param name="pickups">null = `District.DocksPickups`.</param>
        /// <param name="dealer">null = `District.DocksDealer`; `City.NoDealer` = no dealer.</param>
        public City(District district, SpawnPoint start, VehicleID? playerVehicle, UpgradeLevels tuning = default,
                    Inventory inventory = null, double startingHeat = 0, ulong seed = 1,
                    IReadOnlyList<ParkedSpawn> parked = null, IReadOnlyList<PickupSpawn> pickups = null,
                    TileCoord? dealer = null, PaintDesign playerDesign = null, SkillLevels skills = default,
                    double aimAssist = 1, Weather weather = Weather.Clear, int traffic = 0)
            : this(district, tuning, skills, aimAssist, weather)
        {
            parked ??= District.DocksParked;
            pickups ??= District.DocksPickups;
            var dealerTile = dealer ?? District.DocksDealer;
            Inventory = inventory?.Clone() ?? new Inventory();
            var body = new VehicleState(start.Position, start.Heading);
            Foot = body;
            if (playerVehicle is VehicleID model)
            {
                Mode = PlayerMode.Driving(0);
                Vehicles.Add(new CityVehicle(0, model, UpgradeShop.Spec(model.Spec(), tuning),
                                             new VehicleState(start.Position, start.Heading), true, playerDesign));
                nextVehicleID = 1;
            }
            else
            {
                Mode = PlayerMode.OnFoot;
            }
            foreach (var spot in parked)
            {
                var position = district.Center(spot.Tile) + spot.Offset;
                // Don't park anything on top of the player.
                if (!((position - start.Position).Length > 120)) continue;
                Vehicles.Add(new CityVehicle(nextVehicleID, spot.Model, spot.Model.Spec(),
                                             new VehicleState(position, spot.Heading), false));
                nextVehicleID++;
            }
            for (int i = 0; i < pickups.Count; i++)
            {
                var p = pickups[i];
                Pickups.Add(new WeaponPickup(i, p.Weapon, p.Ammo, district.Center(p.Tile)));
            }
            var doors = Buildings.AllIn(district).Select(b => new Crowd.Door(b.Doorstep.Center, b.DoorPoint)).ToList();
            Crowd = new Crowd(district, CrowdSize, start.Position, seed, doors);
            Rng = new SplitMix64(seed ^ 0xD00DUL);
            Dealer = dealerTile == NoDealer ? (Dealer?)null : new Dealer(district.Center(dealerTile), -Math.PI / 2);
            Pursuit = new Pursuit(district, body, startingHeat, seed);
            SpawnTraffic(traffic);
        }

        /// <summary>A deep copy (Swift value semantics: `var copy = city`).</summary>
        public City Clone()
        {
            var c = new City(District, Tuning, Skills, AimAssist, Weather)
            {
                Vehicles = Vehicles.Select(v => v.Clone()).ToList(),
                Traffic = Traffic.Select(t => t.Clone()).ToList(),
                Mode = Mode,
                Foot = Foot,
                Health = Health,
                OnBoard = OnBoard,
                Skate = Skate,
                Stamina = Stamina,
                Inventory = Inventory.Clone(),
                Crowd = Crowd.Clone(),
                Pickups = new List<WeaponPickup>(Pickups),
                Dealer = Dealer,
                Pursuit = Pursuit.Clone(),
                Hits = Hits,
                Reports = new List<CrimeReport>(Reports),
                Stats = Stats,
                Remotes = new List<RemoteAvatar>(Remotes),
                fireCooldown = fireCooldown,
                Officers = new List<Officer>(Officers),
                Standoff = Standoff,
                NextOfficerID = NextOfficerID,
                CopHullHits = CopHullHits,
                SurrenderTime = SurrenderTime,
                SinceShot = SinceShot,
                PunchCooldown = PunchCooldown,
                PunchPower = PunchPower,
                LastTrick = LastTrick,
                Daze = new Dictionary<int, double>(Daze),
                impactCooldown = impactCooldown,
                ramCooldown = ramCooldown,
                nextVehicleID = nextVehicleID,
                nextPickupID = nextPickupID,
                Rng = Rng,
                Life = Life?.Clone(),
                lastDriven = lastDriven,
            };
            if (c.Life != null) c.Crowd.Signals = c.Life.Signals;
            c.LastAttacker = LastAttacker;
            c.AimLock = AimLock;
            return c;
        }

        /// <summary>Steps on or off the board (only on foot).</summary>
        public void SetBoard(bool on)
        {
            if (!(IsOnFoot || !on)) return;
            OnBoard = on;
            if (!on) Skate = new SkateSession();
        }

        /// <summary>Damage to the player on foot: body armour soaks it up first.</summary>
        public void Hurt(double amount)
        {
            if (!(amount > 0)) return;
            double soaked = Math.Min(Inventory.Armor, amount);
            Inventory.Armor = Math.Max(0, Inventory.Armor - (int)Math.Ceiling(soaked));
            Health -= amount - soaked;
        }

        /// <summary>Sets health directly, kept within 0...MaxHealth.</summary>
        public void SetHealth(double value) => Health = Math.Min(MaxHealth, Math.Max(0, value));

        // MARK: Reading

        public bool IsOnFoot => Mode == PlayerMode.OnFoot;

        public int? CurrentVehicleIndex => Mode.Kind == PlayerModeKind.Driving ? Mode.Vehicle : (int?)null;

        public CityVehicle CurrentVehicle => CurrentVehicleIndex is int i ? Vehicles[i] : null;

        /// <summary>The body that moves: the vehicle while driving, the player on foot.</summary>
        public VehicleState Player => CurrentVehicle?.State ?? Foot;

        public Vec2 PlayerPosition => Player.Position;

        /// <summary>The vehicle the player would get into now, if any.</summary>
        public int? EnterableVehicle
        {
            get
            {
                if (!IsOnFoot) return null;
                int? best = null;
                double bestDistance = 0;
                for (int i = 0; i < Vehicles.Count; i++)
                {
                    var v = Vehicles[i];
                    double d = (v.State.Position - Foot.Position).Length;
                    if (v.IsWrecked || v.Retired || !(d < EnterDistance)) continue;
                    if (best == null || d < bestDistance)
                    {
                        best = i;
                        bestDistance = d;
                    }
                }
                return best;
            }
        }

        public bool CanExit => CurrentVehicle is CityVehicle v && v.State.Speed < ExitMaxSpeed;

        /// <summary>Standing close enough to the dealer to trade.</summary>
        public bool NearDealer =>
            IsOnFoot && Dealer is Dealer d && d.IsHere && (d.Position - Foot.Position).Length < DealerTalkDistance;

        /// <summary>Drift points banked across every vehicle the player drove this run.</summary>
        public double TotalDrift => Vehicles.Aggregate(0.0, (sum, v) => sum + v.State.DriftScore);

        /// <summary>The zone the player is standing or parked in, if any.</summary>
        public Zone? ZoneOfKind(ZoneKind kind)
        {
            var p = PlayerPosition;
            foreach (var z in District.Zones.Values)
                if (z.Kind == kind && z.Rect.Contains(p)) return z;
            return null;
        }

        // MARK: Changing

        /// <summary>Marks the current vehicle as the player's own. Returns its model, or null if it was
        /// already theirs or they're on foot.</summary>
        public VehicleID? KeepCurrentVehicle()
        {
            if (!(CurrentVehicleIndex is int i) || Vehicles[i].Owned || !VehicleIDExtensions.Drivable.Contains(Vehicles[i].Model))
                return null;
            Vehicles[i].Owned = true;
            int damage = Vehicles[i].Damage;
            Vehicles[i].Spec = UpgradeShop.Spec(Vehicles[i].Model.Spec(), Tuning);
            Vehicles[i].Damage = damage;
            return Vehicles[i].Model;
        }

        // MARK: Step

        public List<CityEvent> Step(VehicleInput input, CityActions actions, double dt)
        {
            var events = new List<CityEvent>();
            impactCooldown -= dt;
            ramCooldown -= dt;
            fireCooldown -= dt;
            PunchCooldown -= dt;
            RecoverDaze(dt);

            if (actions.EnterExit) events.AddRange(ToggleVehicle());

            if (CurrentVehicleIndex is int i)
            {
                AimLock = null;
                events.AddRange(Drive(i, input, dt));
            }
            else
            {
                Walk(input, dt);
                if (OnBoard)
                {
                    if (actions.Trick is SkateSession.Trick t) Skate.Pop(t);
                    if (Skate.Step(dt) is int points && LastTrick is SkateSession.Trick last)
                        events.Add(CityEvent.TrickLanded(last, points));
                    if (actions.Trick is SkateSession.Trick t2 && Skate.InAir) LastTrick = t2;
                }
                if (actions.Strike is Strike s && !OnBoard) events.AddRange(StrikeWith(s));
                if (actions.Fire || (actions.AutoFire && ThreatInSights)) events.AddRange(Fire());
            }
            MovesAfterWalk(events);   // Round 9 (Movement/CityMovement.cs)
            StepTraffic(dt);
            if (Life != null)
            {
                events.AddRange(busEvents);
                busEvents.Clear();
                StepStreetLife(dt, events);
            }
            SettleParkedVehicles();

            // Harbor Patrol, against whichever body the player is in.
            var body = Player;
            if (Life != null)
            {
                Pursuit.PlayerInGarage = InGarage(body.Position);
                Pursuit.PlayerHidden = Pursuit.PlayerInGarage || District.Tile(body.Position) == TileKind.Alley;
            }
            var pursuitEvents = Pursuit.Step(ref body, dt, IsOnFoot);
            SetPlayerBody(body);
            foreach (var e in pursuitEvents)
            {
                switch (e.Kind)
                {
                    case PursuitEventKind.PatrolContact:
                        Hits++;
                        events.Add(CityEvent.PatrolContact);
                        events.Add(CityEvent.Impact(Math.Min(1, e.Impact / 300)));
                        if (e.Impact > PatrolRamSpeed && ramCooldown <= 0)
                        {
                            ramCooldown = 1;
                            if (CurrentVehicleIndex is int v) Vehicles[v].Damage += 1;
                            else Hurt(Math.Min(40, e.Impact * 0.15));
                        }
                        break;
                    case PursuitEventKind.Spotted:
                        events.Add(CityEvent.Spotted);
                        break;
                    case PursuitEventKind.Busted:
                        events.Add(CityEvent.Busted);
                        return events;
                    case PursuitEventKind.Ticketed:
                        Reports.Clear();
                        Stats.TicketsPaid += 1;
                        events.Add(CityEvent.Ticketed);
                        break;
                    case PursuitEventKind.StarsChanged:
                        break;
                    case PursuitEventKind.Pit:
                        Hits++;
                        events.Add(CityEvent.PitManeuver(e.Impact));
                        events.Add(CityEvent.Impact(0.35 + 0.4 * e.Impact));
                        break;
                    case PursuitEventKind.Roadblock:
                        events.Add(CityEvent.Roadblock(e.To));
                        break;
                }
            }
            events.AddRange(StepReports(dt));
            var copEvents = StepOfficers(dt);
            events.AddRange(copEvents);
            if (copEvents.Contains(CityEvent.Busted)) return events;

            if (CurrentVehicleIndex is int w && Vehicles[w].IsWrecked) events.AddRange(Bail(w, true));

            Crowd.Step(dt, PlayerPosition);
            if (Dealer is Dealer dl && dl.Away > 0)
            {
                dl.Away = Math.Max(0, dl.Away - dt);
                Dealer = dl;
            }
            CollectPickups(events, dt);

            if (Health <= 0)
            {
                Health = 0;
                events.Add(CityEvent.KnockedOut);
            }
            return events;
        }

        void SetPlayerBody(VehicleState body)
        {
            if (CurrentVehicleIndex is int i) Vehicles[i].State = body;
            else Foot = body;
        }

        // MARK: Solara State: lent and parked vehicles

        /// <summary>The player's own car as the garage has it: worn parts change how it drives, rims show.</summary>
        public void SetPlayerCar(CarWear wear, RimSetup? rims)
        {
            var v = Vehicles.FirstOrDefault(x => x.Id == 0 && x.Owned);
            if (v == null) return;
            if (wear != null) v.Spec = wear.Apply(v.Spec);
            v.Rims = rims;
            v.Dirt = wear?.Dirt ?? 0;
        }

        /// <summary>After a car wash: just the grime changes.</summary>
        public void SetPlayerDirt(double dirt)
        {
            var v = Vehicles.FirstOrDefault(x => x.Id == 0 && x.Owned);
            if (v == null) return;
            v.Dirt = dirt;
        }

        /// <summary>A vehicle appears at `position` and the player is put in it. A car the player was
        /// driving stays parked where it was.</summary>
        public int LendVehicle(VehicleID model, Vec2 position, double heading)
        {
            if (CurrentVehicleIndex is int c) Vehicles[c].State.Velocity = Vec2.Zero;
            int i = Vehicles.Count;
            Vehicles.Add(new CityVehicle(nextVehicleID, model, model.Spec(), new VehicleState(position, heading), true));
            nextVehicleID++;
            Foot.Position = position;
            Mode = PlayerMode.Driving(i);
            return i;
        }

        /// <summary>Parks a vehicle at `position` for the player to take. Taking it isn't theft.</summary>
        public int ParkVehicle(VehicleID model, Vec2 position, double heading)
        {
            Vehicles.Add(new CityVehicle(nextVehicleID, model, model.Spec(), new VehicleState(position, heading), true));
            nextVehicleID++;
            return Vehicles.Count - 1;
        }

        /// <summary>Hands a vehicle back: it leaves the street. If the player is in it they step out.</summary>
        public List<CityEvent> RetireVehicle(int i)
        {
            if (i < 0 || i >= Vehicles.Count) return new List<CityEvent>();
            var events = new List<CityEvent>();
            if (CurrentVehicleIndex == i) events = Bail(i, false);
            Vehicles[i].Retired = true;
            Vehicles[i].State.Velocity = Vec2.Zero;
            return events;
        }

        /// <summary>Round 9: the vehicle riding on (or hooked to) the player's tow truck - no shoving between the two.</summary>
        public int Carried = -1;

        /// <summary>Puts the player somewhere else on the map (fast travel).</summary>
        public void Teleport(Vec2 position, double heading)
        {
            if (CurrentVehicleIndex is int i) Vehicles[i].State = new VehicleState(position, heading);
            Foot = new VehicleState(position, heading);
        }

        // MARK: Getting in and out

        List<CityEvent> ToggleVehicle()
        {
            if (CurrentVehicleIndex is int current)
            {
                if (!CanExit) return new List<CityEvent>();
                return Bail(current, false);
            }
            if (!(EnterableVehicle is int i)) return new List<CityEvent>();
            bool stolen = !Vehicles[i].Owned;
            ReleaseTraffic(i);
            SetBoard(false);
            Mode = PlayerMode.Driving(i);
            Vehicles[i].State.Velocity = Vec2.Zero;
            var events = new List<CityEvent> { CityEvent.Entered(i, stolen) };
            // Round 5: a different car, taken where no unit can see, throws the patrols off the description.
            bool switched = Life != null && i != lastDriven && Pursuit.SwitchRide(Vehicles[i].State.Position);
            if (stolen) events.AddRange(Crime(TheftHeat, Vehicles[i].State.Position, null));
            if (switched) events.Add(CityEvent.SwitchedRide);
            lastDriven = i;
            return events;
        }

        /// <summary>Puts the player on foot beside vehicle `i`, on the first clear side.</summary>
        List<CityEvent> Bail(int i, bool wrecked)
        {
            lastDriven = i;
            var car = Vehicles[i].State;
            Vehicles[i].State.Velocity = Vec2.Zero;
            var offsets = new[] { car.Right * -34, car.Right * 34, car.Forward * -46, car.Forward * 46 };
            var spot = car.Position + offsets[0];
            foreach (var offset in offsets)
            {
                var p = car.Position + offset;
                if (!District.Tile(p).IsSolid() && District.Solids(p, FootDynamics.Radius).All(r => !r.Contains(p)))
                {
                    spot = p;
                    break;
                }
            }
            Foot = new VehicleState(spot, car.Heading);
            Mode = PlayerMode.OnFoot;
            if (wrecked)
            {
                Health -= WreckHealthLoss;
                return new List<CityEvent> { CityEvent.Wrecked(i), CityEvent.Impact(0.9) };
            }
            return new List<CityEvent> { CityEvent.Exited(i) };
        }

        // MARK: Moving

        List<CityEvent> Drive(int i, VehicleInput input, double dt)
        {
            var events = new List<CityEvent>();
            var v = Vehicles[i];
            var spec = Weather.Adjusted(v.Spec);
            spec.TurnRate *= NeonCore.Skills.SteeringMultiplier(Skills.Driving);
            if (VehicleDynamics.Arcade != null) VehicleDynamics.Arcade.Vehicle = v;   // round 10: the car's setup, profile and damage
            v.State = VehicleDynamics.StepPlayer(v.State, input, spec, dt);   // round 9: arcade handling when on
            Stats.Driven += v.State.Speed * dt;
            var contact = Collision.Resolve(v.State, v.Spec.Radius, District.SolidsNear(v.State.Position, v.Spec.Radius));
            v.State = contact.State;
            if (contact.ImpactSpeed > 90 && impactCooldown <= 0)
            {
                Hits++;
                Stats.Knocks += 1;
                impactCooldown = 0.3;
                Pursuit.Add(HeatEvent.WallHit);
                if (contact.ImpactSpeed > HardHitSpeed) v.Damage += 1;
                events.Add(CityEvent.WallHit);
                events.Add(CityEvent.Impact(Math.Min(1, contact.ImpactSpeed / 450)));
            }
            // Other vehicles get shoved.
            for (int j = 0; j < Vehicles.Count; j++)
            {
                if (j == i || Vehicles[j].Retired || j == Carried) continue;   // round 9: a car on the player's flatbed
                var other = Vehicles[j].State;
                double radius = (v.Spec.Radius + Vehicles[j].Spec.Radius) / 2;
                double impact = Collision.Separate(ref v.State, ref other, radius);
                Vehicles[j].State = other;
                if (impact > 90 && impactCooldown <= 0)
                {
                    Hits++;
                    Stats.Knocks += 1;
                    impactCooldown = 0.3;
                    if (impact > HardHitSpeed) v.Damage += 1;
                    events.Add(CityEvent.Impact(Math.Min(1, impact / 450)));
                }
            }
            Vehicles[i] = v;
            // People in the way.
            if (v.State.Speed > RunOverSpeed)
            {
                var people = Crowd.People.ToList();   // Swift iterates a snapshot
                for (int k = 0; k < people.Count; k++)
                {
                    var person = people[k];
                    if (!person.IsOut) continue;
                    if ((person.Position - v.State.Position).Length < v.Spec.Radius + Crowd.Radius)
                    {
                        events.AddRange(KnockDownPerson(k));
                        Crowd.Scare(person.Position, 260);
                        Hits++;
                        events.Add(CityEvent.Impact(0.4));
                    }
                }
                if (Dealer is Dealer d && d.IsHere && (d.Position - v.State.Position).Length < v.Spec.Radius + Crowd.Radius)
                {
                    events.AddRange(RobDealer());
                    events.Add(CityEvent.Impact(0.4));
                }
                if (ramCooldown <= 0)
                {
                    foreach (var remote in Remotes)
                    {
                        if (!(remote.IsOnFoot && !remote.IsDown
                              && (remote.Position - v.State.Position).Length < v.Spec.Radius + Crowd.Radius)) continue;
                        ramCooldown = 1;
                        events.Add(CityEvent.HitPlayer(remote.Id, RunOverDamage, null));
                        events.Add(CityEvent.Impact(0.4));
                        break;
                    }
                }
            }
            return events;
        }

        void Walk(VehicleInput input, double dt)
        {
            if (MovesWalk(input, dt)) return;   // Round 9: the parkour body when enabled (Movement/CityMovement.cs)
            var body = FootDynamics.Step(Foot,
                new VehicleInput(input.Throttle, input.Brake, input.Steer, move: input.Move, sprint: input.Sprint && !OnBoard),
                dt, ref Stamina,
                NeonCore.Skills.RunMultiplier(Skills.Stamina) * (OnBoard ? SkateSession.SpeedMultiplier : 1));
            Stats.Run += body.Speed * dt;
            // AIM: face the nearest target while the stick keeps moving the body.
            AimLock = null;
            if (input.Aim && LockTarget(body.Position) is Vec2 found)
            {
                AimLock = found;
                var delta = found - body.Position;
                double wanted = Math.Atan2(delta.Y, delta.X);
                double error = Math.IEEERemainder(wanted - body.Heading, 2 * Math.PI);
                double turn = FootDynamics.StickTurnRate * dt;
                body.Heading = Math.IEEERemainder(
                    Math.Abs(error) <= turn ? wanted : body.Heading + (error > 0 ? turn : -turn), 2 * Math.PI);
            }
            body = Collision.Resolve(body, FootDynamics.Radius, District.SolidsNear(body.Position, FootDynamics.Radius), 0).State;
            // Vehicles are solid to walk into.
            foreach (var v in Vehicles)
            {
                if (v.Retired) continue;
                var gap = body.Position - v.State.Position;
                double minimum = v.Spec.Radius + FootDynamics.Radius;
                double d = gap.Length;
                if (d < minimum && d > 0.001) body.Position = v.State.Position + gap * (minimum / d);
            }
            Foot = body;
        }

        readonly HashSet<int> drivenScratch = new HashSet<int>();

        /// <summary>Parked vehicles that got shoved slide to a stop and stay out of walls.</summary>
        void SettleParkedVehicles()
        {
            // Round 8: a kept set (TrafficVehicles builds a new one, through LINQ, every call).
            var driven = drivenScratch;
            driven.Clear();
            for (int t = 0; t < Traffic.Count; t++) driven.Add(Traffic[t].Vehicle);
            for (int j = 0; j < Vehicles.Count; j++)
            {
                if (j == CurrentVehicleIndex || Vehicles[j].Retired || Vehicles[j].Scripted || driven.Contains(j)) continue;   // round 10: racers drive themselves
                var s = Vehicles[j].State;
                if (!(s.Velocity.Length > 0.5)) continue;
                s.Velocity = s.Velocity * 0.9;
                s.Position += s.Velocity * VehicleDynamics.FixedStep;
                s = Collision.Resolve(s, Vehicles[j].Spec.Radius, District.SolidsNear(s.Position, Vehicles[j].Spec.Radius)).State;
                Vehicles[j].State = s;
            }
        }

        // MARK: Weapons

        enum TargetKind { Person, Patrol, Officer, Dealer, Remote }

        readonly struct Target
        {
            public readonly TargetKind Kind;
            public readonly int Index;
            public readonly string RemoteId;

            public Target(TargetKind kind, int index = 0, string remoteId = null)
            {
                Kind = kind;
                Index = index;
                RemoteId = remoteId;
            }
        }

        /// <summary>What a hit does to whoever it lands on.</summary>
        List<CityEvent> Apply(Target target, int damage, Vec2 origin)
        {
            switch (target.Kind)
            {
                case TargetKind.Person:
                    return KnockDownPerson(target.Index);
                case TargetKind.Officer:
                    return HitOfficer(target.Index, damage, origin);
                case TargetKind.Patrol:
                {
                    int id = target.Index;
                    var provoked = ProvokeCops(origin);
                    Pursuit.Add(HeatEvent.MissionEvent(PatrolShotHeat));
                    Vec2? position = Pursuit.Patrols.FirstOrDefault(p => p.Id == id)?.Car.Position;
                    if (!Pursuit.DamagePatrol(id, damage, origin)) return provoked;
                    Pursuit.Add(HeatEvent.MissionEvent(PatrolDisabledHeat));
                    provoked.Add(CityEvent.PatrolDisabled(id));
                    var events = provoked;
                    if (position is Vec2 pos)
                    {
                        // Every cruiser carries a sidearm or a shotgun.
                        var weapon = Rng.Next() % 2 == 0 ? WeaponID.Pistol : WeaponID.Shotgun;
                        events.AddRange(Drop(weapon, weapon.Spec().AmmoPack, pos));
                    }
                    return events;
                }
                case TargetKind.Dealer:
                    return RobDealer();
                default:
                    return new List<CityEvent> { CityEvent.HitPlayer(target.RemoteId, damage, Inventory.Equipped) };
            }
        }

        /// <summary>A bystander goes down (cartoon rules). Some of them were carrying.</summary>
        internal List<CityEvent> KnockDownPerson(int k)
        {
            var person = Crowd.People[k];
            if (!Crowd.KnockDown(k)) return new List<CityEvent>();
            var events = new List<CityEvent> { CityEvent.PedestrianDown(person.Id) };
            events.AddRange(Crime(PedestrianHitHeat, person.Position, person.Id));
            if ((double)(Rng.Next() % 1000) / 1000 < CivilianDropChance)
                events.AddRange(Drop(WeaponID.Pistol, 12, person.Position));
            return events;
        }

        /// <summary>The dealer goes down and his case spills: one of his better guns.</summary>
        List<CityEvent> RobDealer()
        {
            if (!(Dealer is Dealer d) || !d.IsHere) return new List<CityEvent>();
            var updated = d;
            updated.Away = DealerAwaySeconds;
            Dealer = updated;
            var witnessed = Crime(DealerRobHeat, d.Position, null);
            Crowd.Scare(d.Position, 300);
            var stock = new[] { WeaponID.Smg, WeaponID.Shotgun, WeaponID.Rifle };
            var weapon = stock[(int)(Rng.Next() % (ulong)stock.Length)];
            var events = new List<CityEvent> { CityEvent.DealerRobbed };
            events.AddRange(witnessed);
            events.AddRange(Drop(weapon, weapon.Spec().AmmoPack * 2, d.Position));
            return events;
        }

        internal List<CityEvent> Drop(WeaponID weapon, int ammo, Vec2 position)
        {
            // Nudge it off walls so it can be reached.
            var spot = position;
            if (District.Tile(spot).IsSolid()) spot = PlayerPosition;
            Pickups.Add(new WeaponPickup(nextPickupID, weapon, ammo, spot, isDrop: true, lifetime: DropLifetime));
            nextPickupID++;
            return new List<CityEvent> { CityEvent.DroppedWeapon(weapon) };
        }

        /// <summary>The nearest target within `cone` either side of `facing`, in range and in sight.
        /// `threatsOnly` leaves out bystanders and the dealer.</summary>
        (Target, Vec2, double)? BestTarget(Vec2 origin, double facing, double cone, double range, bool threatsOnly)
        {
            (Target, Vec2, double)? best = null;
            var map = District;
            void Consider(Target target, Vec2 p)
            {
                var delta = p - origin;
                double distance = delta.Length;
                if (!(distance <= range && distance > 1)) return;
                double angle = Math.IEEERemainder(Math.Atan2(delta.Y, delta.X) - facing, 2 * Math.PI);
                if (!(Math.Abs(angle) <= cone)) return;
                if (!PatrolBrain.LineOfSight(origin, p, map)) return;
                if (best == null || distance < best.Value.Item3) best = (target, p, distance);
            }
            if (!threatsOnly)
            {
                for (int k = 0; k < Crowd.People.Count; k++)
                    if (Crowd.People[k].IsOut) Consider(new Target(TargetKind.Person, k), Crowd.People[k].Position);
                if (Dealer is Dealer d && d.IsHere) Consider(new Target(TargetKind.Dealer), d.Position);
            }
            foreach (var patrol in Pursuit.Patrols) Consider(new Target(TargetKind.Patrol, patrol.Id), patrol.Car.Position);
            foreach (var officer in Officers)
                if (!officer.IsDown) Consider(new Target(TargetKind.Officer, officer.Id), officer.Position);
            foreach (var remote in Remotes)
                if (!remote.IsDown) Consider(new Target(TargetKind.Remote, remoteId: remote.Id), remote.Position);
            return best;
        }

        /// <summary>AIM's lock: the nearest cruiser or other player in range all round; with none
        /// about, the nearest anyone. null with nothing loaded or nobody in range.</summary>
        internal Vec2? LockTarget(Vec2 origin)
        {
            if (!(Inventory.Equipped is WeaponID weapon) || !Inventory.IsLoaded(weapon)) return null;
            double range = Inventory.SpecFor(weapon).Range;
            double all = Math.PI * 1.01;
            var found = BestTarget(origin, 0, all, range, true) ?? BestTarget(origin, 0, all, range, false);
            return found?.Item2;
        }

        /// <summary>A cruiser or another player sits in the sights of the loaded weapon right now (AUTO FIRE).</summary>
        public bool ThreatInSights
        {
            get
            {
                if (!IsOnFoot || !(Inventory.Equipped is WeaponID weapon) || !Inventory.IsLoaded(weapon)) return false;
                var spec = Inventory.SpecFor(weapon);
                double cone = spec.AimHalfAngle * AimAssist * NeonCore.Skills.AimMultiplier(Skills.Shooting);
                return BestTarget(Foot.Position, Foot.Heading, cone, spec.Range, true) != null;
            }
        }

        List<CityEvent> Fire()
        {
            if (!(fireCooldown <= 0) || !(Inventory.Equipped is WeaponID weapon)) return new List<CityEvent>();
            if (!Inventory.ConsumeRound())
            {
                fireCooldown = 0.4;
                return new List<CityEvent> { CityEvent.OutOfAmmo };
            }
            var spec = Inventory.SpecFor(weapon);
            fireCooldown = spec.FireInterval;
            var origin = Foot.Position;
            double facing = Foot.Heading;
            var events = new List<CityEvent>();

            // Auto-aim: the nearest person or cruiser in front, in range and in sight.
            double cone = spec.AimHalfAngle * AimAssist * NeonCore.Skills.AimMultiplier(Skills.Shooting);
            var best = BestTarget(origin, facing, cone, spec.Range, false);

            if (spec.IsMelee)
            {
                // A swing: quiet, no tracer, only what's right in front.
                if (best.HasValue)
                {
                    var (target, point, _) = best.Value;
                    events.Add(CityEvent.Swing(true));
                    Stats.HitsLanded += 1;
                    Crowd.Scare(point, 200);
                    events.AddRange(Apply(target, spec.Damage, origin));
                }
                else
                {
                    events.Add(CityEvent.Swing(false));
                }
                return events;
            }

            if (Pursuit.IsSeen) Pursuit.Add(HeatEvent.MissionEvent(GunfireHeat));
            Crowd.Scare(origin, 380);
            SinceShot = 0;
            // Gunfire right in front of officers: they don't wait out the warning.
            if (!Standoff.IsFiring && Officers.Any(o => !o.IsDown && (o.Position - origin).Length < 500))
                events.AddRange(ProvokeCops(origin));

            if (best.HasValue)
            {
                var (hitTarget, hitPoint, _) = best.Value;
                events.Add(CityEvent.Shot(new ShotTrace(origin, hitPoint, true)));
                Stats.HitsLanded += 1;
                events.AddRange(Apply(hitTarget, spec.Damage, origin));
            }
            else
            {
                // A miss flies straight until a wall or the end of its range.
                var end = origin;
                var step = Foot.Forward * 16;
                double travelled = 0.0;
                while (travelled + 16 <= spec.Range)
                {
                    var next = end + step;
                    if (District.Tile(next).IsSolid()) break;
                    end = next;
                    travelled += 16;
                }
                events.Add(CityEvent.Shot(new ShotTrace(origin, end, false)));
            }
            if (Inventory.AmmoFor(weapon) == 0)
            {
                Inventory.SwitchIfEmpty();
                events.Add(CityEvent.OutOfAmmo);
            }
            return events;
        }

        // MARK: Witnesses

        /// <summary>Something illegal happened at `position`. A patrol that sees it reacts at once.
        /// Otherwise the nearest bystander with a clear view calls it in after `ReportDelay`.</summary>
        internal List<CityEvent> Crime(double heat, Vec2 position, int? victim)
        {
            if (Pursuit.IsSeen)
            {
                Pursuit.Add(HeatEvent.MissionEvent(heat));
                return new List<CityEvent>();
            }
            Pedestrian? witness = null;
            double witnessDistance = 0;
            foreach (var p in Crowd.People)
            {
                if (!(p.IsOut && p.Id != victim && (p.Position - position).Length <= WitnessRange)) continue;
                if (!PatrolBrain.LineOfSight(p.Position, position, District)) continue;
                double d = (p.Position - position).Length;
                if (witness == null || d < witnessDistance)
                {
                    witness = p;
                    witnessDistance = d;
                }
            }
            if (!(witness is Pedestrian w)) return new List<CityEvent>();
            // One witness, one call: a second crime in front of the same person adds to it.
            int i = Reports.FindIndex(r => r.Witness == w.Id);
            if (i >= 0)
            {
                var old = Reports[i];
                Reports[i] = new CrimeReport(old.TimeLeft, old.Heat + heat, position, CurrentVehicleIndex, w.Id);
                return new List<CityEvent>();
            }
            Reports.Add(new CrimeReport(ReportDelay, heat, position, CurrentVehicleIndex, w.Id));
            return new List<CityEvent> { CityEvent.Witnessed };
        }

        List<CityEvent> StepReports(double dt)
        {
            if (Reports.Count == 0) return new List<CityEvent>();
            var events = new List<CityEvent>();
            var waiting = new List<CrimeReport>();
            foreach (var r in Reports)
            {
                var report = r;
                report.TimeLeft -= dt;
                if (!(report.TimeLeft <= 0))
                {
                    waiting.Add(report);
                    continue;
                }
                double share = report.Ride == CurrentVehicleIndex ? 1 : WrongRideShare;
                Pursuit.Report(report.Heat * share, report.Position);
                events.Add(CityEvent.Reported);
            }
            Reports = waiting;
            return events;
        }

        // MARK: Live play

        /// <summary>Another player hit this one. On foot it costs health; in a vehicle, hull.</summary>
        public List<CityEvent> TakeHit(int damage, string attacker)
        {
            LastAttacker = attacker;
            if (CurrentVehicleIndex is int i)
            {
                Vehicles[i].Damage += Math.Max(1, damage / 2);
                return new List<CityEvent> { CityEvent.Impact(0.6) };
            }
            Hurt(PvP.Health(damage));
            Health = Math.Max(0, Health);
            return new List<CityEvent> { CityEvent.Impact(0.5) };
        }

        /// <summary>Knocked out by another player: they get a gun. Removes it and returns it with its ammo.</summary>
        public (WeaponID weapon, int ammo)? SurrenderGun()
        {
            if (!(Inventory.Droppable is WeaponID w) || !(Inventory.Lose(w) is int left)) return null;
            return (w, Math.Max(left, w.Spec().AmmoPack / 2));
        }

        /// <summary>Back on your feet at a spawn point (live play doesn't end on a knockout).</summary>
        public void Respawn(SpawnPoint spawn)
        {
            if (CurrentVehicleIndex is int i) Vehicles[i].State.Velocity = Vec2.Zero;
            Mode = PlayerMode.OnFoot;
            Foot = new VehicleState(spawn.Position, spawn.Heading);
            Health = MaxHealth;
            LastAttacker = null;
            Reports.Clear();
            Pursuit.CalmDown();
            Officers.Clear();
            Standoff = Standoff.None;
            SurrenderTime = 0;
        }

        /// <summary>Another player's dropped gun appears in the street.</summary>
        public void AddNetworkDrop(NetDrop drop)
        {
            if (Pickups.Any(p => p.NetworkID == drop.Id)) return;
            Pickups.Add(new WeaponPickup(nextPickupID, drop.Weapon, drop.Ammo, new Vec2(drop.X, drop.Y), isDrop: true,
                                         lifetime: DropLifetime, networkID: drop.Id));
            nextPickupID++;
        }

        /// <summary>The drop's owner decided: it's gone from the street, and this player has it if `mine`.</summary>
        public List<CityEvent> ResolveNetworkDrop(string id, bool mine)
        {
            int i = Pickups.FindIndex(p => p.NetworkID == id);
            if (i < 0) return new List<CityEvent>();
            var pickup = Pickups[i];
            Pickups.RemoveAt(i);
            if (!mine) return new List<CityEvent>();
            int before = Inventory.AmmoFor(pickup.Weapon);
            Inventory.Acquire(pickup.Weapon, pickup.Ammo);
            return new List<CityEvent> { CityEvent.PickedUp(pickup.Weapon, Inventory.AmmoFor(pickup.Weapon) - before) };
        }

        readonly HashSet<int> pickupsGone = new HashSet<int>();

        void CollectPickups(List<CityEvent> events, double dt)
        {
            // Round 8: a kept set, and the RemoveAll below reads the field (a captured local cost a set and a closure every step).
            var gone = pickupsGone;
            gone.Clear();
            for (int i = 0; i < Pickups.Count; i++)
            {
                var p = Pickups[i];
                if (p.IsDrop)
                {
                    p.Lifetime -= dt;
                    if (p.Lifetime <= 0)
                    {
                        gone.Add(p.Id);
                        Pickups[i] = p;
                        continue;
                    }
                }
                else if (p.Respawn > 0)
                {
                    p.Respawn = Math.Max(0, p.Respawn - dt);
                    Pickups[i] = p;
                    continue;
                }
                if (!((p.Position - PlayerPosition).Length < PickupRadius))
                {
                    Pickups[i] = p;
                    continue;
                }
                // Another player's gun: ask its owner, don't just take it.
                if (p.NetworkID != null)
                {
                    if (!p.Claimed)
                    {
                        p.Claimed = true;
                        events.Add(CityEvent.ClaimDrop(p.NetworkID));
                    }
                    Pickups[i] = p;
                    continue;
                }
                var weapon = p.Weapon;
                int before = Inventory.AmmoFor(weapon);
                bool wasOwned = Inventory.Owns(weapon);
                bool wasCapped = Inventory.IsCapped(weapon);
                // A gun in hand is a new gun: any starter limit on that model comes off.
                Inventory.Acquire(weapon, p.Ammo);
                int gained = Inventory.AmmoFor(weapon) - before;
                // A full weapon leaves the pickup lying there.
                if (!(gained > 0 || !wasOwned || wasCapped))
                {
                    Pickups[i] = p;
                    continue;
                }
                if (p.IsDrop) gone.Add(p.Id);
                else p.Respawn = PickupRespawn;
                Pickups[i] = p;
                events.Add(CityEvent.PickedUp(weapon, gained));
            }
            if (gone.Count > 0) Pickups.RemoveAll(p => pickupsGone.Contains(p.Id));
        }
    }
}
