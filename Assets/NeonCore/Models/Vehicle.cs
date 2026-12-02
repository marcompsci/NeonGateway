using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum VehicleID
    {
        /// <summary>The player's starter coupe.</summary>
        Vesper,
        /// <summary>Generic Harbor Patrol cruiser.</summary>
        HarborPatrol,
        /// <summary>A plain four-door. Slower, tougher.</summary>
        Dorado,
        /// <summary>A delivery van: slow, heavy, hard to wreck.</summary>
        Ridgeback,
        /// <summary>A light motorcycle: quick but fragile.</summary>
        Flicker,
        /// <summary>Solara State freight rig. Only lent out for freight jobs.</summary>
        Hauler,
        // Dealership (see CarLineup).
        Kestrel, Bruiser, Solace, Summit, Arc, Razor, Vandal,
        // Exclusive builds.
        RazorNoir, KestrelMidnight,
        // Legendary classics.
        Stormhawk, Seabreeze, Ombra,
        // Round 5: city service vehicles (not for sale; the vehicles agent draws them, see Bootstrap.ModelFor).
        /// <summary>A Port Aurora city bus on the Harbor Loop.</summary>
        Bus,
        /// <summary>A flatbed tow truck for tow jobs.</summary>
        TowTruck,
        /// <summary>A small delivery scooter for food runs.</summary>
        Scooter,
        // Round 7: watercraft (rented at Brightwater Marina; driven only on water, see Systems/VehicleWater.cs).
        /// <summary>A sit-down jet ski: quick, twitchy, slides on every turn.</summary>
        JetSki,
        /// <summary>A small open speedboat (bow rider): faster flat out, wider turns.</summary>
        Speedboat,
        // Round 9 (vehicles agent): invented exotics. Appended only - saves store these numbers. See CarLineup / Round9Fleet.
        /// <summary>Fulmara Tempesta: V12 hypercar, scissor doors, active wing.</summary>
        Tempesta,
        /// <summary>Fulmara Brezza: mid-engined V8 supercar.</summary>
        Brezza,
        /// <summary>Stahlberg Kreis R: track-bred rear-engined supercar.</summary>
        KreisR,
        /// <summary>Stahlberg Vierling: four-door fast saloon.</summary>
        Vierling,
        /// <summary>Ashcombe Sovereign: long-bonnet V12 grand tourer.</summary>
        Sovereign,
        /// <summary>Ashcombe Regent: big, quick luxury saloon.</summary>
        Regent,
        /// <summary>Akatora Raijin: hybrid supercar with butterfly doors.</summary>
        Raijin,
        /// <summary>Akatora Kaiten R: light, high-revving GT coupe.</summary>
        KaitenR,
        /// <summary>Vantor Thunderline: American mid-engined V8 supercar.</summary>
        Thunderline,
        /// <summary>Vantor Overdrive: supercharged muscle saloon.</summary>
        Overdrive,
        /// <summary>Voltara Ion: electric hypercar, butterfly doors.</summary>
        VoltaraIon,
        /// <summary>Voltara Lumen: electric grand-touring saloon.</summary>
        VoltaraLumen,
        // Round 9 bikes.
        /// <summary>Fulmara Furia 1200 superbike.</summary>
        Furia,
        /// <summary>Akatora Kiba RR superbike.</summary>
        Kiba,
        /// <summary>Stahlberg Pfeil S superbike.</summary>
        Pfeil,
        /// <summary>Vantor Afterburn superbike.</summary>
        Afterburn,
        /// <summary>Akatora Doro 450 dirt bike.</summary>
        DirtBike,
        /// <summary>Vantor Drifter 1800 cruiser.</summary>
        Drifter,
        // Round 9 aircraft (flown, not driven: see NeonCore.Flight). Never on the street sim.
        /// <summary>Skywright Wren 180: four-seat high-wing prop plane.</summary>
        Wren,
        /// <summary>Skywright Altair 7: twin-engined business jet.</summary>
        Altair,
        /// <summary>Skywright Starling: two-seat air-show jet (civilian, unarmed).</summary>
        Starling,
        /// <summary>Skywright Firefly: light two-seat helicopter.</summary>
        Firefly,
        /// <summary>Skywright Aurelia 9: big luxury twin-turbine helicopter.</summary>
        Aurelia,
        // Round 9 tow work.
        /// <summary>A flatbed (rollback) tow truck. TowTruck is the wheel-lift one.</summary>
        FlatbedTow,
    }

    public static class VehicleIDExtensions
    {
        public static readonly VehicleID[] AllCases = (VehicleID[])Enum.GetValues(typeof(VehicleID));

        /// <summary>Vehicles the player can drive (everything but patrol cruisers and the rig).</summary>
        public static readonly IReadOnlyList<VehicleID> Drivable = new[]
        {
            VehicleID.Vesper, VehicleID.Dorado, VehicleID.Ridgeback, VehicleID.Flicker, VehicleID.Kestrel,
            VehicleID.Bruiser, VehicleID.Solace, VehicleID.Summit, VehicleID.Arc, VehicleID.Razor, VehicleID.Vandal,
            VehicleID.RazorNoir, VehicleID.KestrelMidnight, VehicleID.Stormhawk, VehicleID.Seabreeze, VehicleID.Ombra,
            // Round 9 exotics and bikes.
            VehicleID.Tempesta, VehicleID.Brezza, VehicleID.KreisR, VehicleID.Vierling, VehicleID.Sovereign, VehicleID.Regent,
            VehicleID.Raijin, VehicleID.KaitenR, VehicleID.Thunderline, VehicleID.Overdrive, VehicleID.VoltaraIon, VehicleID.VoltaraLumen,
            VehicleID.Furia, VehicleID.Kiba, VehicleID.Pfeil, VehicleID.Afterburn, VehicleID.DirtBike, VehicleID.Drifter,
        };

        public static VehicleSpec Spec(this VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Vesper: return VehicleSpec.Vesper;
                case VehicleID.HarborPatrol: return VehicleSpec.HarborPatrol;
                case VehicleID.Dorado: return VehicleSpec.Dorado;
                case VehicleID.Ridgeback: return VehicleSpec.Ridgeback;
                case VehicleID.Flicker: return VehicleSpec.Flicker;
                case VehicleID.Hauler: return VehicleSpec.Hauler;
                case VehicleID.Kestrel: return VehicleSpec.Kestrel;
                case VehicleID.Bruiser: return VehicleSpec.Bruiser;
                case VehicleID.Solace: return VehicleSpec.Solace;
                case VehicleID.Summit: return VehicleSpec.Summit;
                case VehicleID.Arc: return VehicleSpec.Arc;
                case VehicleID.Razor: return VehicleSpec.Razor;
                case VehicleID.Vandal: return VehicleSpec.Vandal;
                case VehicleID.RazorNoir: return VehicleSpec.RazorNoir;
                case VehicleID.KestrelMidnight: return VehicleSpec.KestrelMidnight;
                case VehicleID.Stormhawk: return VehicleSpec.Stormhawk;
                case VehicleID.Seabreeze: return VehicleSpec.Seabreeze;
                case VehicleID.Bus: return VehicleSpec.Bus;
                case VehicleID.TowTruck: return VehicleSpec.TowTruck;
                case VehicleID.Scooter: return VehicleSpec.Scooter;
                case VehicleID.JetSki: return VehicleSpec.JetSki;
                case VehicleID.Speedboat: return VehicleSpec.Speedboat;
                case VehicleID.Ombra: return VehicleSpec.Ombra;
                default: return Round9Fleet.Spec(id);
            }
        }

        public static bool IsMotorcycle(this VehicleID id) => id == VehicleID.Flicker || id == VehicleID.Vandal || id == VehicleID.Scooter
            || (id >= VehicleID.Furia && id <= VehicleID.Drifter);

        /// <summary>Round 9: planes, jets and helicopters (flown with NeonCore.Flight, never stepped by the street sim).</summary>
        public static bool IsAircraft(this VehicleID id) => id >= VehicleID.Wren && id <= VehicleID.Aurelia;

        /// <summary>Round 9: helicopters among the aircraft.</summary>
        public static bool IsHelicopter(this VehicleID id) => id == VehicleID.Firefly || id == VehicleID.Aurelia;

        /// <summary>Round 5 service vehicles: lent for jobs or driven by the city, never kept or sold.</summary>
        public static bool IsService(this VehicleID id) => id == VehicleID.Bus || id == VehicleID.TowTruck || id == VehicleID.Scooter || id == VehicleID.FlatbedTow;

        /// <summary>Big freight rigs: slow to start, can't drift, can't be kept.</summary>
        public static bool IsTruck(this VehicleID id) => id == VehicleID.Hauler;

        /// <summary>What the car is worth to the player's garage, in credits.</summary>
        public static int MarketValue(this VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Vesper: return 3000;
                case VehicleID.Dorado: return 1800;
                case VehicleID.Ridgeback: return 2200;
                case VehicleID.Flicker: return 1500;
                case VehicleID.HarborPatrol:
                case VehicleID.Hauler:
                case VehicleID.Bus:
                case VehicleID.TowTruck:
                case VehicleID.Scooter:
                case VehicleID.JetSki:
                case VehicleID.Speedboat:
                case VehicleID.FlatbedTow: return 0;
                default: return id.IsAircraft() ? Round9Fleet.AircraftPrice(id) : CarLineup.Entry(id)?.Price ?? 0;
            }
        }
    }

    /// <summary>Handling numbers for one car. Units: scene points and seconds.</summary>
    public struct VehicleSpec : IEquatable<VehicleSpec>
    {
        public readonly VehicleID Id;
        public readonly string DisplayName;
        public double MaxSpeed;              // points/s, forward
        public double Acceleration;          // points/s²
        public double BrakeForce;            // points/s²
        public double ReverseMaxSpeed;       // points/s
        public double RollingDrag;           // points/s² with no pedal held
        public double TurnRate;              // rad/s at full lock and speed
        /// <summary>Fraction of sideways speed kept per 1/60 s with normal grip.</summary>
        public double LateralRetention;
        /// <summary>Fraction of sideways speed kept per 1/60 s while DRIFT is held.</summary>
        public double DriftLateralRetention;
        public double DriftTurnBoost;        // turn-rate multiplier while drifting
        public double Radius;                // collision circle, points
        public int MaxIntegrity;             // hits before wrecked

        public VehicleSpec(VehicleID id, string displayName, double maxSpeed, double acceleration, double brakeForce,
                           double reverseMaxSpeed, double rollingDrag, double turnRate, double lateralRetention,
                           double driftLateralRetention, double driftTurnBoost, double radius, int maxIntegrity)
        {
            Id = id;
            DisplayName = displayName;
            MaxSpeed = maxSpeed;
            Acceleration = acceleration;
            BrakeForce = brakeForce;
            ReverseMaxSpeed = reverseMaxSpeed;
            RollingDrag = rollingDrag;
            TurnRate = turnRate;
            LateralRetention = lateralRetention;
            DriftLateralRetention = driftLateralRetention;
            DriftTurnBoost = driftTurnBoost;
            Radius = radius;
            MaxIntegrity = maxIntegrity;
        }

        public bool Equals(VehicleSpec o) =>
            Id == o.Id && DisplayName == o.DisplayName && MaxSpeed == o.MaxSpeed && Acceleration == o.Acceleration
            && BrakeForce == o.BrakeForce && ReverseMaxSpeed == o.ReverseMaxSpeed && RollingDrag == o.RollingDrag
            && TurnRate == o.TurnRate && LateralRetention == o.LateralRetention
            && DriftLateralRetention == o.DriftLateralRetention && DriftTurnBoost == o.DriftTurnBoost
            && Radius == o.Radius && MaxIntegrity == o.MaxIntegrity;
        public override bool Equals(object obj) => obj is VehicleSpec o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, MaxSpeed, Acceleration, TurnRate, Radius, MaxIntegrity);
        public static bool operator ==(VehicleSpec a, VehicleSpec b) => a.Equals(b);
        public static bool operator !=(VehicleSpec a, VehicleSpec b) => !a.Equals(b);

        public static readonly VehicleSpec Vesper = new VehicleSpec(VehicleID.Vesper, "Vesper GT", 520, 360, 900, 170, 140, 3.1, 0.60, 0.90, 1.3, 15, 5);
        public static readonly VehicleSpec Dorado = new VehicleSpec(VehicleID.Dorado, "Dorado sedan", 460, 300, 850, 160, 140, 2.8, 0.58, 0.88, 1.25, 15, 7);
        public static readonly VehicleSpec Ridgeback = new VehicleSpec(VehicleID.Ridgeback, "Ridgeback van", 400, 240, 800, 140, 150, 2.4, 0.5, 0.85, 1.15, 17, 10);
        /// <summary>The freight rig: heavy, slow to pick up, wide turns.</summary>
        public static readonly VehicleSpec Hauler = new VehicleSpec(VehicleID.Hauler, "Longhaul diesel rig", 430, 150, 520, 90, 70, 1.7, 0.35, 0.45, 1.0, 24, 16);
        public static readonly VehicleSpec Flicker = new VehicleSpec(VehicleID.Flicker, "Flicker 250 motorcycle", 560, 440, 950, 90, 160, 3.6, 0.45, 0.85, 1.3, 10, 3);
        /// <summary>Patrol cruisers: a little slower than the Vesper at the top end, but corner hard.</summary>
        public static readonly VehicleSpec HarborPatrol = new VehicleSpec(VehicleID.HarborPatrol, "Harbor Patrol cruiser", 470, 340, 900, 160, 140, 3.0, 0.55, 0.9, 1.2, 15, 99);

        // The lineup (see CarLineup).
        public static readonly VehicleSpec Kestrel = new VehicleSpec(VehicleID.Kestrel, "Kaze Kestrel RS", 540, 380, 950, 170, 140, 3.3, 0.58, 0.93, 1.4, 15, 5);
        public static readonly VehicleSpec Bruiser = new VehicleSpec(VehicleID.Bruiser, "Ironside Bruiser V8", 580, 420, 820, 160, 140, 2.7, 0.62, 0.92, 1.35, 16, 7);
        public static readonly VehicleSpec Solace = new VehicleSpec(VehicleID.Solace, "Halcyon Solace", 540, 330, 950, 160, 130, 2.9, 0.55, 0.86, 1.2, 16, 8);
        public static readonly VehicleSpec Summit = new VehicleSpec(VehicleID.Summit, "Brisa Summit 4x4", 470, 300, 880, 160, 150, 2.6, 0.52, 0.84, 1.15, 17, 10);
        public static readonly VehicleSpec Arc = new VehicleSpec(VehicleID.Arc, "Volta Arc EV", 560, 520, 1000, 180, 120, 3.0, 0.56, 0.86, 1.2, 15, 6);
        public static readonly VehicleSpec Razor = new VehicleSpec(VehicleID.Razor, "Corvane Razor", 680, 480, 1100, 170, 130, 3.4, 0.54, 0.9, 1.35, 16, 5);
        public static readonly VehicleSpec Vandal = new VehicleSpec(VehicleID.Vandal, "Ironside Vandal cruiser", 580, 420, 900, 90, 160, 3.3, 0.47, 0.86, 1.3, 10, 4);
        public static readonly VehicleSpec RazorNoir = new VehicleSpec(VehicleID.RazorNoir, "Corvane Razor Noir", 720, 500, 1150, 170, 130, 3.5, 0.53, 0.9, 1.4, 16, 6);
        public static readonly VehicleSpec KestrelMidnight = new VehicleSpec(VehicleID.KestrelMidnight, "Kaze Kestrel Midnight R", 600, 420, 1000, 170, 140, 3.5, 0.57, 0.95, 1.5, 15, 6);
        public static readonly VehicleSpec Stormhawk = new VehicleSpec(VehicleID.Stormhawk, "'69 Ironside Stormhawk", 600, 440, 760, 150, 140, 2.6, 0.64, 0.93, 1.4, 17, 8);
        public static readonly VehicleSpec Seabreeze = new VehicleSpec(VehicleID.Seabreeze, "'57 Halcyon Seabreeze", 520, 300, 700, 140, 140, 2.5, 0.6, 0.9, 1.3, 17, 9);
        // Round 5 service vehicles.
        public static readonly VehicleSpec Bus = new VehicleSpec(VehicleID.Bus, "Harbor Loop city bus", 330, 150, 650, 90, 90, 1.7, 0.4, 0.5, 1.0, 22, 14);
        public static readonly VehicleSpec TowTruck = new VehicleSpec(VehicleID.TowTruck, "Hookline flatbed tow truck", 420, 230, 780, 130, 130, 2.3, 0.48, 0.7, 1.1, 18, 12);
        public static readonly VehicleSpec Scooter = new VehicleSpec(VehicleID.Scooter, "Zippa 50 delivery scooter", 330, 300, 900, 60, 170, 3.6, 0.45, 0.8, 1.2, 9, 3);
        // Round 7 watercraft: low grip (the hull slides through every turn), lots of water drag (see Boat.WaterDrag).
        public static readonly VehicleSpec JetSki = new VehicleSpec(VehicleID.JetSki, "Gullwing 110 jet ski", 290, 230, 260, 45, 90, 2.7, 0.93, 0.975, 1.35, 13, 4);
        public static readonly VehicleSpec Speedboat = new VehicleSpec(VehicleID.Speedboat, "Brightwater 19 bow rider", 340, 150, 200, 55, 70, 1.65, 0.95, 0.98, 1.2, 26, 8);
        public static readonly VehicleSpec Ombra = new VehicleSpec(VehicleID.Ombra, "'72 Corvane Ombra", 650, 420, 950, 160, 130, 3.2, 0.56, 0.9, 1.35, 16, 6);
    }

    /// <summary>What the player is pressing this step. Values are clamped by VehicleDynamics.</summary>
    public struct VehicleInput : IEquatable<VehicleInput>
    {
        public double Throttle;   // 0...1
        public double Brake;      // 0...1 (also reverse when nearly stopped)
        public double Steer;      // -1 (left) ... 1 (right)
        public bool Drift;
        /// <summary>On foot with the stick: direction to move in (+y = north), length 0...1. null = tank pads.</summary>
        public Vec2? Move;
        /// <summary>Round 9: NITRO held (ArcadeDrive spends the boost meter).</summary>
        public bool Boost;
        /// <summary>On foot: SPRINT held.</summary>
        public bool Sprint;
        /// <summary>On foot: AIM held.</summary>
        public bool Aim;

        public VehicleInput(double throttle = 0, double brake = 0, double steer = 0, bool drift = false,
                            Vec2? move = null, bool sprint = false, bool aim = false, bool boost = false)
        {
            Boost = boost;
            Throttle = throttle;
            Brake = brake;
            Steer = steer;
            Drift = drift;
            Move = move;
            Sprint = sprint;
            Aim = aim;
        }

        public static readonly VehicleInput Idle = new VehicleInput(0);

        public bool Equals(VehicleInput o) =>
            Throttle == o.Throttle && Brake == o.Brake && Steer == o.Steer && Drift == o.Drift
            && Nullable.Equals(Move, o.Move) && Sprint == o.Sprint && Aim == o.Aim && Boost == o.Boost;
        public override bool Equals(object obj) => obj is VehicleInput o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Throttle, Brake, Steer, Drift, Move, Sprint, Aim);
        public static bool operator ==(VehicleInput a, VehicleInput b) => a.Equals(b);
        public static bool operator !=(VehicleInput a, VehicleInput b) => !a.Equals(b);
    }

    /// <summary>The car's moving state in world space. Note: `new VehicleState()` (C# default) has
    /// heading 0; Swift's `VehicleState()` faced north, so pass a position (or use `Default`).</summary>
    public struct VehicleState : IEquatable<VehicleState>
    {
        public Vec2 Position;
        /// <summary>Radians, 0 = facing +x, counter-clockwise positive.</summary>
        public double Heading;
        public Vec2 Velocity;
        /// <summary>True while the car is sliding sideways fast enough to score drift.</summary>
        public bool IsDrifting;
        /// <summary>Drift points banked this run.</summary>
        public double DriftScore;

        public VehicleState(Vec2 position, double heading = Math.PI / 2, Vec2 velocity = default,
                            bool isDrifting = false, double driftScore = 0)
        {
            Position = position;
            Heading = heading;
            Velocity = velocity;
            IsDrifting = isDrifting;
            DriftScore = driftScore;
        }

        /// <summary>Swift's `VehicleState()`: at the origin, facing north.</summary>
        public static VehicleState Default => new VehicleState(Vec2.Zero);

        public Vec2 Forward => Vec2.Unit(Heading);
        /// <summary>Unit vector to the car's right.</summary>
        public Vec2 Right => Vec2.Unit(Heading - Math.PI / 2);
        public double ForwardSpeed => Velocity.Dot(Forward);
        public double SidewaysSpeed => Velocity.Dot(Right);
        public double Speed => Velocity.Length;

        public bool Equals(VehicleState o) =>
            Position == o.Position && Heading == o.Heading && Velocity == o.Velocity && IsDrifting == o.IsDrifting
            && DriftScore == o.DriftScore;
        public override bool Equals(object obj) => obj is VehicleState o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Position, Heading, Velocity, IsDrifting, DriftScore);
        public static bool operator ==(VehicleState a, VehicleState b) => a.Equals(b);
        public static bool operator !=(VehicleState a, VehicleState b) => !a.Equals(b);
        public override string ToString() => $"VehicleState(pos {Position}, heading {Heading}, vel {Velocity})";
    }
}
