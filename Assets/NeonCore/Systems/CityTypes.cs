using System;

namespace NeonCore
{
    /// <summary>A car or bike in the city: the player's own, or one parked at the kerb that anyone can
    /// take. A class (it can carry a PaintDesign); `City.Clone()` copies each one.</summary>
    public sealed class CityVehicle
    {
        public readonly int Id;
        public readonly VehicleID Model;
        /// <summary>Handling in use: stock for street cars, Garage-tuned for the player's own.</summary>
        public VehicleSpec Spec;
        public VehicleState State;
        /// <summary>Hull points lost. At `Spec.MaxIntegrity` the vehicle is wrecked.</summary>
        public int Damage;
        /// <summary>In the player's garage: taking it isn't theft, and Garage upgrades apply.</summary>
        public bool Owned;
        /// <summary>Paint design on it (the player's own cars only).</summary>
        public PaintDesign Design;
        /// <summary>Handed back (a delivered freight rig): gone from the street.</summary>
        public bool Retired;
        /// <summary>Aftermarket rims (the player's own car).</summary>
        public RimSetup? Rims;
        /// <summary>Road grime on the player's own car (0 = clean).</summary>
        public double Dirt;
        /// <summary>Round 10: driven by a script each step (street racers): the city doesn't settle it like a parked car.</summary>
        public bool Scripted;

        public CityVehicle(int id, VehicleID model, VehicleSpec spec, VehicleState state, bool owned,
                           PaintDesign design = null)
        {
            Id = id;
            Model = model;
            Spec = spec;
            State = state;
            Owned = owned;
            Design = design;
        }

        public bool IsWrecked => Damage >= Spec.MaxIntegrity;
        public int Hull => Math.Max(0, Spec.MaxIntegrity - Damage);

        public CityVehicle Clone() => new CityVehicle(Id, Model, Spec, State, Owned, Design?.Clone())
        {
            Damage = Damage, Retired = Retired, Rims = Rims, Dirt = Dirt, Scripted = Scripted,
        };
    }

    /// <summary>A weapon lying in the street.</summary>
    public struct WeaponPickup : IEquatable<WeaponPickup>
    {
        public readonly int Id;
        public readonly WeaponID Weapon;
        public readonly int Ammo;
        public readonly Vec2 Position;
        /// <summary>Seconds until it's back after being taken; 0 = lying there now.</summary>
        public double Respawn;
        /// <summary>Dropped by someone: taken once, gone after a while.</summary>
        public bool IsDrop;
        /// <summary>Seconds a drop stays on the ground.</summary>
        public double Lifetime;
        /// <summary>Dropped by another player in live play.</summary>
        public string NetworkID;
        /// <summary>This player has asked for it and is waiting for the answer.</summary>
        public bool Claimed;

        public WeaponPickup(int id, WeaponID weapon, int ammo, Vec2 position, double respawn = 0, bool isDrop = false,
                            double lifetime = 0, string networkID = null, bool claimed = false)
        {
            Id = id;
            Weapon = weapon;
            Ammo = ammo;
            Position = position;
            Respawn = respawn;
            IsDrop = isDrop;
            Lifetime = lifetime;
            NetworkID = networkID;
            Claimed = claimed;
        }

        public bool IsAvailable => Respawn <= 0;

        public bool Equals(WeaponPickup o) =>
            Id == o.Id && Weapon == o.Weapon && Ammo == o.Ammo && Position == o.Position && Respawn == o.Respawn
            && IsDrop == o.IsDrop && Lifetime == o.Lifetime && NetworkID == o.NetworkID && Claimed == o.Claimed;
        public override bool Equals(object obj) => obj is WeaponPickup o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, Weapon, Ammo, Position);
    }

    /// <summary>Another player in a live match, as this city sees them.</summary>
    public struct RemoteAvatar : IEquatable<RemoteAvatar>
    {
        public string Id;
        public Vec2 Position;
        public double Heading;
        /// <summary>The vehicle they're in, or null on foot.</summary>
        public VehicleID? Vehicle;
        public int Health;

        public RemoteAvatar(string id, Vec2 position, double heading, VehicleID? vehicle, int health)
        {
            Id = id;
            Position = position;
            Heading = heading;
            Vehicle = vehicle;
            Health = health;
        }

        public bool IsOnFoot => Vehicle == null;
        public bool IsDown => Health <= 0;

        public bool Equals(RemoteAvatar o) =>
            Id == o.Id && Position == o.Position && Heading == o.Heading && Vehicle == o.Vehicle && Health == o.Health;
        public override bool Equals(object obj) => obj is RemoteAvatar o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, Position, Health);
    }

    /// <summary>The alley dealer: sells guns cheap, or drops his case if someone knocks him down.</summary>
    public struct Dealer : IEquatable<Dealer>
    {
        public Vec2 Position;
        public double Heading;
        /// <summary>Seconds until he's back after being robbed; 0 = standing there.</summary>
        public double Away;

        public Dealer(Vec2 position, double heading, double away = 0)
        {
            Position = position;
            Heading = heading;
            Away = away;
        }

        public bool IsHere => Away <= 0;

        public bool Equals(Dealer o) => Position == o.Position && Heading == o.Heading && Away == o.Away;
        public override bool Equals(object obj) => obj is Dealer o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Position, Heading, Away);
    }

    /// <summary>One shot, for drawing a tracer.</summary>
    public readonly struct ShotTrace : IEquatable<ShotTrace>
    {
        public readonly Vec2 From;
        public readonly Vec2 To;
        public readonly bool Hit;

        public ShotTrace(Vec2 from, Vec2 to, bool hit)
        {
            From = from;
            To = to;
            Hit = hit;
        }

        public bool Equals(ShotTrace o) => From == o.From && To == o.To && Hit == o.Hit;
        public override bool Equals(object obj) => obj is ShotTrace o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(From, To, Hit);
    }

    public enum PlayerModeKind { Driving, OnFoot }

    /// <summary>Swift `PlayerMode`: `.driving(vehicle:)` or `.onFoot`.</summary>
    public readonly struct PlayerMode : IEquatable<PlayerMode>
    {
        public readonly PlayerModeKind Kind;
        /// <summary>Index into `City.Vehicles` while driving.</summary>
        public readonly int Vehicle;

        PlayerMode(PlayerModeKind kind, int vehicle)
        {
            Kind = kind;
            Vehicle = vehicle;
        }

        public static PlayerMode Driving(int vehicle) => new PlayerMode(PlayerModeKind.Driving, vehicle);
        public static readonly PlayerMode OnFoot = new PlayerMode(PlayerModeKind.OnFoot, 0);

        public bool Equals(PlayerMode o) => Kind == o.Kind && Vehicle == o.Vehicle;
        public override bool Equals(object obj) => obj is PlayerMode o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, Vehicle);
        public static bool operator ==(PlayerMode a, PlayerMode b) => a.Equals(b);
        public static bool operator !=(PlayerMode a, PlayerMode b) => !a.Equals(b);
        public override string ToString() => Kind == PlayerModeKind.Driving ? $"Driving({Vehicle})" : "OnFoot";
    }

    /// <summary>What the player tapped this step (one-shot) or is holding.</summary>
    public struct CityActions : IEquatable<CityActions>
    {
        /// <summary>Get in the nearest vehicle, or get out of the current one.</summary>
        public bool EnterExit;
        /// <summary>FIRE is held.</summary>
        public bool Fire;
        /// <summary>AUTO FIRE is on: shoot whenever a cruiser or another player is in the sights.</summary>
        public bool AutoFire;
        /// <summary>A fist tapped this step (on foot).</summary>
        public Strike? Strike;
        /// <summary>On the skateboard: a trick popped this step.</summary>
        public SkateSession.Trick? Trick;

        public CityActions(bool enterExit = false, bool fire = false, bool autoFire = false, Strike? strike = null,
                           SkateSession.Trick? trick = null)
        {
            EnterExit = enterExit;
            Fire = fire;
            AutoFire = autoFire;
            Strike = strike;
            Trick = trick;
        }

        public static readonly CityActions None = new CityActions(false);

        public bool Equals(CityActions o) =>
            EnterExit == o.EnterExit && Fire == o.Fire && AutoFire == o.AutoFire && Strike == o.Strike && Trick == o.Trick;
        public override bool Equals(object obj) => obj is CityActions o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(EnterExit, Fire, AutoFire, Strike, Trick);
    }

    public enum CityEventKind
    {
        Impact, WallHit, PatrolContact, Spotted, Busted, KnockedOut, Entered, Exited, Wrecked, PickedUp, Shot,
        PedestrianDown, PatrolDisabled, OutOfAmmo, Swing, DroppedWeapon, DealerRobbed, Witnessed, Reported,
        Ticketed, HitPlayer, TrickLanded, ClaimDrop, OfficersOut, CopsWarning, CopsOpenFire, CopShot, OfficerDown,
        Punch,
        // Round 5.
        /// <summary>The player drove into a junction against a red (Flag: a patrol saw it). Id: junction.</summary>
        RanRedLight,
        /// <summary>A bus pulled in at a stop (Id: stop index, Count: people who got on and off).</summary>
        BusStopped,
        /// <summary>A cruiser clipped the player's rear quarter and spun them (Amount: how hard).</summary>
        PitManeuver,
        /// <summary>Harbor Patrol set up a roadblock ahead (Id: the first cruiser's id).</summary>
        Roadblock,
        /// <summary>The player switched cars out of sight: heat dropped.</summary>
        SwitchedRide,
    }

    /// <summary>Swift `CityEvent`: a kind plus its payload. Unused payload fields stay at their defaults,
    /// so value equality matches Swift's synthesized `==`.</summary>
    public readonly struct CityEvent : IEquatable<CityEvent>
    {
        public readonly CityEventKind Kind;
        /// <summary>Impact: something to feel, 0...1.</summary>
        public readonly double Amount;
        /// <summary>Entered/Exited/Wrecked: vehicle index. PedestrianDown: pedestrian id. PatrolDisabled /
        /// OfficersOut: patrol id. OfficerDown: officer id.</summary>
        public readonly int Id;
        /// <summary>Entered: stolen. Swing/Punch: hit.</summary>
        public readonly bool Flag;
        /// <summary>PickedUp/DroppedWeapon: the weapon. HitPlayer: the weapon (null = a car).</summary>
        public readonly WeaponID? Weapon;
        /// <summary>PickedUp: ammo. HitPlayer: damage. TrickLanded: points.</summary>
        public readonly int Count;
        /// <summary>Shot/CopShot: the tracer.</summary>
        public readonly ShotTrace Trace;
        /// <summary>HitPlayer/ClaimDrop: the other player's id or the drop id.</summary>
        public readonly string Text;
        public readonly SkateSession.Trick Trick;
        public readonly Strike Strike;

        CityEvent(CityEventKind kind, double amount = 0, int id = 0, bool flag = false, WeaponID? weapon = null,
                  int count = 0, ShotTrace trace = default, string text = null,
                  SkateSession.Trick trick = default, Strike strike = default)
        {
            Kind = kind;
            Amount = amount;
            Id = id;
            Flag = flag;
            Weapon = weapon;
            Count = count;
            Trace = trace;
            Text = text;
            Trick = trick;
            Strike = strike;
        }

        // Named views of the payload.
        public int Vehicle => Id;
        public bool Stolen => Flag;
        public bool Hit => Flag;
        public int Ammo => Count;
        public int Damage => Count;
        public int Points => Count;
        public string PlayerId => Text;

        /// <summary>Something to feel: 0...1.</summary>
        public static CityEvent Impact(double amount) => new CityEvent(CityEventKind.Impact, amount: amount);
        public static readonly CityEvent WallHit = new CityEvent(CityEventKind.WallHit);
        public static readonly CityEvent PatrolContact = new CityEvent(CityEventKind.PatrolContact);
        public static readonly CityEvent Spotted = new CityEvent(CityEventKind.Spotted);
        public static readonly CityEvent Busted = new CityEvent(CityEventKind.Busted);
        /// <summary>Health ran out (on foot): knocked out, not killed.</summary>
        public static readonly CityEvent KnockedOut = new CityEvent(CityEventKind.KnockedOut);
        public static CityEvent Entered(int vehicle, bool stolen) => new CityEvent(CityEventKind.Entered, id: vehicle, flag: stolen);
        public static CityEvent Exited(int vehicle) => new CityEvent(CityEventKind.Exited, id: vehicle);
        /// <summary>The vehicle the player was in gave out; they're on foot beside it.</summary>
        public static CityEvent Wrecked(int vehicle) => new CityEvent(CityEventKind.Wrecked, id: vehicle);
        public static CityEvent PickedUp(WeaponID weapon, int ammo) => new CityEvent(CityEventKind.PickedUp, weapon: weapon, count: ammo);
        public static CityEvent Shot(ShotTrace trace) => new CityEvent(CityEventKind.Shot, trace: trace);
        public static CityEvent PedestrianDown(int id) => new CityEvent(CityEventKind.PedestrianDown, id: id);
        public static CityEvent PatrolDisabled(int id) => new CityEvent(CityEventKind.PatrolDisabled, id: id);
        public static readonly CityEvent OutOfAmmo = new CityEvent(CityEventKind.OutOfAmmo);
        /// <summary>A melee swing, and whether it connected.</summary>
        public static CityEvent Swing(bool hit) => new CityEvent(CityEventKind.Swing, flag: hit);
        /// <summary>Someone dropped a gun; it's lying in the street.</summary>
        public static CityEvent DroppedWeapon(WeaponID weapon) => new CityEvent(CityEventKind.DroppedWeapon, weapon: weapon);
        public static readonly CityEvent DealerRobbed = new CityEvent(CityEventKind.DealerRobbed);
        /// <summary>Someone saw a crime and is calling it in.</summary>
        public static readonly CityEvent Witnessed = new CityEvent(CityEventKind.Witnessed);
        /// <summary>A witness's call went through.</summary>
        public static readonly CityEvent Reported = new CityEvent(CityEventKind.Reported);
        /// <summary>Caught with low heat: a ticket.</summary>
        public static readonly CityEvent Ticketed = new CityEvent(CityEventKind.Ticketed);
        /// <summary>Live play: the player hit another player.</summary>
        public static CityEvent HitPlayer(string id, int damage, WeaponID? weapon) =>
            new CityEvent(CityEventKind.HitPlayer, text: id, count: damage, weapon: weapon);
        /// <summary>A skate trick landed, for this many points.</summary>
        public static CityEvent TrickLanded(SkateSession.Trick trick, int points) =>
            new CityEvent(CityEventKind.TrickLanded, trick: trick, count: points);
        /// <summary>Live play: standing on another player's dropped gun and asking for it.</summary>
        public static CityEvent ClaimDrop(string id) => new CityEvent(CityEventKind.ClaimDrop, text: id);
        /// <summary>A cruiser pulled over and its officers got out.</summary>
        public static CityEvent OfficersOut(int patrolID) => new CityEvent(CityEventKind.OfficersOut, id: patrolID);
        /// <summary>"Freeze!": the officers' warning has started.</summary>
        public static readonly CityEvent CopsWarning = new CityEvent(CityEventKind.CopsWarning);
        /// <summary>Officers are shooting.</summary>
        public static readonly CityEvent CopsOpenFire = new CityEvent(CityEventKind.CopsOpenFire);
        /// <summary>An officer fired at the player.</summary>
        public static CityEvent CopShot(ShotTrace trace) => new CityEvent(CityEventKind.CopShot, trace: trace);
        public static CityEvent OfficerDown(int id) => new CityEvent(CityEventKind.OfficerDown, id: id);
        /// <summary>A fist thrown on foot, and whether it landed.</summary>
        public static CityEvent Punch(Strike strike, bool hit) => new CityEvent(CityEventKind.Punch, strike: strike, flag: hit);
        // Round 5.
        public static CityEvent RanRedLight(int junction, bool seen) => new CityEvent(CityEventKind.RanRedLight, id: junction, flag: seen);
        public static CityEvent BusStopped(int stop, int people) => new CityEvent(CityEventKind.BusStopped, id: stop, count: people);
        public static CityEvent PitManeuver(double amount) => new CityEvent(CityEventKind.PitManeuver, amount: amount);
        public static CityEvent Roadblock(int patrol) => new CityEvent(CityEventKind.Roadblock, id: patrol);
        public static readonly CityEvent SwitchedRide = new CityEvent(CityEventKind.SwitchedRide);

        public bool Equals(CityEvent o) =>
            Kind == o.Kind && Amount == o.Amount && Id == o.Id && Flag == o.Flag && Weapon == o.Weapon
            && Count == o.Count && Trace.Equals(o.Trace) && Text == o.Text && Trick == o.Trick && Strike == o.Strike;
        public override bool Equals(object obj) => obj is CityEvent o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, Amount, Id, Flag, Weapon, Count, Text);
        public static bool operator ==(CityEvent a, CityEvent b) => a.Equals(b);
        public static bool operator !=(CityEvent a, CityEvent b) => !a.Equals(b);
        public override string ToString() => $"{Kind}(amount {Amount}, id {Id}, flag {Flag}, weapon {Weapon}, count {Count}, text {Text})";
    }

    /// <summary>A witness on the phone to Harbor Patrol.</summary>
    public struct CrimeReport : IEquatable<CrimeReport>
    {
        /// <summary>Seconds until the call goes through.</summary>
        public double TimeLeft;
        public readonly double Heat;
        public readonly Vec2 Position;
        /// <summary>What the player was in when seen (a vehicle index), or null on foot.</summary>
        public readonly int? Ride;
        public readonly int Witness;

        public CrimeReport(double timeLeft, double heat, Vec2 position, int? ride, int witness)
        {
            TimeLeft = timeLeft;
            Heat = heat;
            Position = position;
            Ride = ride;
            Witness = witness;
        }

        public bool Equals(CrimeReport o) =>
            TimeLeft == o.TimeLeft && Heat == o.Heat && Position == o.Position && Ride == o.Ride && Witness == o.Witness;
        public override bool Equals(object obj) => obj is CrimeReport o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(TimeLeft, Heat, Position, Ride, Witness);
    }

    /// <summary>Rain makes roads slippery; it's set per trip.</summary>
    public enum Weather { Clear, Rain }

    public static class WeatherExtensions
    {
        /// <summary>Chance a trip starts in the rain.</summary>
        public const double RainChance = 0.3;

        public static Weather Roll(ulong seed)
        {
            var rng = new SplitMix64(seed ^ 0xBADC0FFEEUL);
            return (double)(rng.Next() % 1_000) / 1_000 < RainChance ? Weather.Rain : Weather.Clear;
        }

        /// <summary>Wet roads: more sideways slide, weaker brakes.</summary>
        public static VehicleSpec Adjusted(this Weather w, VehicleSpec spec)
        {
            if (w != Weather.Rain) return spec;
            var s = spec;
            s.LateralRetention = Math.Min(0.97, s.LateralRetention + (1 - s.LateralRetention) * 0.35);
            s.BrakeForce *= 0.8;
            return s;
        }
    }

    /// <summary>Light in the city, from the player's own clock.</summary>
    public enum TimeOfDay { Dawn, Day, Dusk, Night }

    public static class TimeOfDayExtensions
    {
        public static readonly TimeOfDay[] AllCases = { TimeOfDay.Dawn, TimeOfDay.Day, TimeOfDay.Dusk, TimeOfDay.Night };

        /// <summary>Swift `TimeOfDay.at(hour:)`.</summary>
        public static TimeOfDay At(int hour)
        {
            if (hour >= 5 && hour < 8) return TimeOfDay.Dawn;
            if (hour >= 8 && hour < 18) return TimeOfDay.Day;
            if (hour >= 18 && hour < 21) return TimeOfDay.Dusk;
            return TimeOfDay.Night;
        }
    }
}
