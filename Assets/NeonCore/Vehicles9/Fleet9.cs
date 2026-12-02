using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 9 engine voices (StreetSynth.EngineKind; 0-2 are the original car / bike / heavy).</summary>
    public enum EngineVoice
    {
        Car = 0, Bike = 1, Heavy = 2,
        /// <summary>A high, hard-edged V12 scream (Fulmara).</summary>
        V12Scream = 3,
        /// <summary>A raspy flat-six with a metallic edge (Stahlberg).</summary>
        FlatSix = 4,
        /// <summary>A smooth, deep V12 hum that opens up (Ashcombe).</summary>
        GrandV12 = 5,
        /// <summary>A light, buzzy, very high-revving engine (Akatora).</summary>
        HighRev = 6,
        /// <summary>A loose, burbling big V8 with a sub-bass (Vantor).</summary>
        BigV8 = 7,
        /// <summary>No combustion: a rising inverter whine with a faint gear hum (Voltara).</summary>
        Electric = 8,
        /// <summary>A superbike inline-four howl.</summary>
        SuperbikeFour = 9,
        /// <summary>A lumpy cruiser V-twin.</summary>
        VTwin = 10,
        /// <summary>A thumpy single (the dirt bike).</summary>
        Single = 11,
        /// <summary>A piston prop: drone with a blade beat.</summary>
        Prop = 12,
        /// <summary>A jet: whistle over a roar.</summary>
        Jet = 13,
        /// <summary>A helicopter: turbine whine and rotor slap.</summary>
        Rotor = 14,
    }

    /// <summary>Where exotics show up: mansion driveways, the dealer, rarely in traffic up in the rich hills.</summary>
    public enum ExoticPlace { Mansion, Dealer, Traffic }

    /// <summary>
    /// Round 9 vehicles: the handling numbers, model names, engine voices and aircraft catalogue for the invented
    /// exotics, superbikes, aircraft and the flatbed tow truck. Pure data plus the rules for where exotics appear.
    /// </summary>
    public static class Round9Fleet
    {
        public static readonly VehicleID[] Cars =
        {
            VehicleID.Tempesta, VehicleID.Brezza, VehicleID.KreisR, VehicleID.Vierling, VehicleID.Sovereign, VehicleID.Regent,
            VehicleID.Raijin, VehicleID.KaitenR, VehicleID.Thunderline, VehicleID.Overdrive, VehicleID.VoltaraIon, VehicleID.VoltaraLumen,
        };

        public static readonly VehicleID[] Bikes =
        {
            VehicleID.Furia, VehicleID.Kiba, VehicleID.Pfeil, VehicleID.Afterburn, VehicleID.DirtBike, VehicleID.Drifter,
        };

        public static readonly VehicleID[] Aircraft =
        {
            VehicleID.Wren, VehicleID.Altair, VehicleID.Starling, VehicleID.Firefly, VehicleID.Aurelia,
        };

        /// <summary>The cars that park in mansion drives (the supercars, hypercars and grand tourers).</summary>
        public static readonly VehicleID[] MansionCars =
        {
            VehicleID.Tempesta, VehicleID.Brezza, VehicleID.KreisR, VehicleID.Sovereign, VehicleID.Raijin,
            VehicleID.Thunderline, VehicleID.VoltaraIon, VehicleID.VoltaraLumen, VehicleID.Regent,
        };

        // id, name, max speed, accel, brake, reverse, rolling drag, turn rate, grip, drift grip, drift turn boost, radius, hull
        static readonly Dictionary<VehicleID, VehicleSpec> specs = new Dictionary<VehicleID, VehicleSpec>
        {
            [VehicleID.Tempesta] = new VehicleSpec(VehicleID.Tempesta, "Fulmara Tempesta", 860, 600, 1250, 170, 130, 3.5, 0.52, 0.9, 1.4, 16, 5),
            [VehicleID.Brezza] = new VehicleSpec(VehicleID.Brezza, "Fulmara Brezza", 760, 520, 1180, 170, 130, 3.5, 0.53, 0.9, 1.4, 16, 5),
            [VehicleID.KreisR] = new VehicleSpec(VehicleID.KreisR, "Stahlberg Kreis R", 740, 520, 1250, 170, 130, 3.6, 0.5, 0.88, 1.35, 15, 6),
            [VehicleID.Vierling] = new VehicleSpec(VehicleID.Vierling, "Stahlberg Vierling", 680, 470, 1100, 170, 135, 3.1, 0.54, 0.88, 1.3, 16, 7),
            [VehicleID.Sovereign] = new VehicleSpec(VehicleID.Sovereign, "Ashcombe Sovereign", 750, 470, 1080, 170, 130, 3.0, 0.55, 0.9, 1.3, 17, 7),
            [VehicleID.Regent] = new VehicleSpec(VehicleID.Regent, "Ashcombe Regent", 660, 420, 1050, 160, 135, 2.8, 0.57, 0.88, 1.25, 17, 8),
            [VehicleID.Raijin] = new VehicleSpec(VehicleID.Raijin, "Akatora Raijin", 780, 580, 1200, 170, 130, 3.6, 0.52, 0.9, 1.4, 16, 5),
            [VehicleID.KaitenR] = new VehicleSpec(VehicleID.KaitenR, "Akatora Kaiten R", 660, 450, 1080, 170, 140, 3.7, 0.57, 0.95, 1.55, 15, 5),
            [VehicleID.Thunderline] = new VehicleSpec(VehicleID.Thunderline, "Vantor Thunderline", 790, 560, 1150, 170, 130, 3.3, 0.54, 0.91, 1.4, 16, 6),
            [VehicleID.Overdrive] = new VehicleSpec(VehicleID.Overdrive, "Vantor Overdrive", 650, 470, 980, 160, 140, 2.9, 0.6, 0.93, 1.4, 16, 8),
            [VehicleID.VoltaraIon] = new VehicleSpec(VehicleID.VoltaraIon, "Voltara Ion", 880, 700, 1300, 190, 120, 3.5, 0.51, 0.88, 1.35, 16, 5),
            [VehicleID.VoltaraLumen] = new VehicleSpec(VehicleID.VoltaraLumen, "Voltara Lumen", 700, 600, 1100, 180, 120, 3.0, 0.55, 0.86, 1.25, 16, 7),
            [VehicleID.Furia] = new VehicleSpec(VehicleID.Furia, "Fulmara Furia 1200", 760, 600, 1050, 90, 160, 3.7, 0.44, 0.84, 1.3, 10, 3),
            [VehicleID.Kiba] = new VehicleSpec(VehicleID.Kiba, "Akatora Kiba RR", 740, 580, 1050, 90, 160, 3.8, 0.44, 0.84, 1.3, 10, 3),
            [VehicleID.Pfeil] = new VehicleSpec(VehicleID.Pfeil, "Stahlberg Pfeil S", 750, 590, 1100, 90, 160, 3.7, 0.43, 0.84, 1.3, 10, 3),
            [VehicleID.Afterburn] = new VehicleSpec(VehicleID.Afterburn, "Vantor Afterburn", 720, 620, 1000, 90, 160, 3.6, 0.45, 0.85, 1.3, 10, 3),
            [VehicleID.DirtBike] = new VehicleSpec(VehicleID.DirtBike, "Akatora Doro 450", 520, 480, 900, 90, 170, 4.0, 0.5, 0.8, 1.4, 9, 4),
            [VehicleID.Drifter] = new VehicleSpec(VehicleID.Drifter, "Vantor Drifter 1800", 580, 400, 880, 80, 160, 3.0, 0.48, 0.86, 1.25, 11, 4),
            [VehicleID.FlatbedTow] = new VehicleSpec(VehicleID.FlatbedTow, "Deckhand flatbed tow truck", 410, 220, 760, 120, 130, 2.2, 0.46, 0.68, 1.1, 19, 12),
            // Aircraft: never stepped by the street sim; a spec only so lookups never fail (taxiing uses Flight).
            [VehicleID.Wren] = new VehicleSpec(VehicleID.Wren, "Skywright Wren 180", 300, 120, 400, 40, 60, 1.5, 0.5, 0.8, 1.0, 22, 6),
            [VehicleID.Altair] = new VehicleSpec(VehicleID.Altair, "Skywright Altair 7", 300, 120, 400, 40, 60, 1.2, 0.5, 0.8, 1.0, 40, 8),
            [VehicleID.Starling] = new VehicleSpec(VehicleID.Starling, "Skywright Starling", 300, 150, 400, 40, 60, 1.4, 0.5, 0.8, 1.0, 28, 6),
            [VehicleID.Firefly] = new VehicleSpec(VehicleID.Firefly, "Skywright Firefly", 300, 150, 400, 40, 60, 2.0, 0.5, 0.8, 1.0, 22, 5),
            [VehicleID.Aurelia] = new VehicleSpec(VehicleID.Aurelia, "Skywright Aurelia 9", 300, 120, 400, 40, 60, 1.6, 0.5, 0.8, 1.0, 34, 8),
        };

        public static VehicleSpec Spec(VehicleID id) => specs.TryGetValue(id, out var s) ? s : VehicleSpec.Ombra;

        /// <summary>The generator model (Tools/vehicles/round9.py, Resources/Vehicles/&lt;name&gt;.bytes), or null.</summary>
        public static string Model(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Tempesta: return "tempesta";
                case VehicleID.Brezza: return "brezza";
                case VehicleID.KreisR: return "kreis";
                case VehicleID.Vierling: return "vierling";
                case VehicleID.Sovereign: return "sovereign";
                case VehicleID.Regent: return "regent";
                case VehicleID.Raijin: return "raijin";
                case VehicleID.KaitenR: return "kaiten";
                case VehicleID.Thunderline: return "thunderline";
                case VehicleID.Overdrive: return "overdrive";
                case VehicleID.VoltaraIon: return "ion";
                case VehicleID.VoltaraLumen: return "lumen";
                case VehicleID.Furia: return "furia";
                case VehicleID.Kiba: return "kiba";
                case VehicleID.Pfeil: return "pfeil";
                case VehicleID.Afterburn: return "afterburn";
                case VehicleID.DirtBike: return "doro";
                case VehicleID.Drifter: return "drifter";
                case VehicleID.Wren: return "wren";
                case VehicleID.Altair: return "altair";
                case VehicleID.Starling: return "starling";
                case VehicleID.Firefly: return "firefly";
                case VehicleID.Aurelia: return "aurelia";
                case VehicleID.FlatbedTow: return "deckhand";
                default: return null;
            }
        }

        public static EngineVoice Voice(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Wren: return EngineVoice.Prop;
                case VehicleID.Altair: case VehicleID.Starling: return EngineVoice.Jet;
                case VehicleID.Firefly: case VehicleID.Aurelia: return EngineVoice.Rotor;
                case VehicleID.Furia: case VehicleID.Kiba: case VehicleID.Pfeil: case VehicleID.Afterburn: return EngineVoice.SuperbikeFour;
                case VehicleID.Drifter: case VehicleID.Vandal: return EngineVoice.VTwin;
                case VehicleID.DirtBike: return EngineVoice.Single;
                case VehicleID.Flicker: case VehicleID.Scooter: return EngineVoice.Bike;
                case VehicleID.Ridgeback: case VehicleID.Hauler: case VehicleID.Bus: case VehicleID.TowTruck: case VehicleID.FlatbedTow: return EngineVoice.Heavy;
                case VehicleID.Arc: return EngineVoice.Electric;
            }
            switch (CarLineup.Brand(id))
            {
                case CarBrand.Fulmara: return EngineVoice.V12Scream;
                case CarBrand.Stahlberg: return EngineVoice.FlatSix;
                case CarBrand.Ashcombe: return EngineVoice.GrandV12;
                case CarBrand.Akatora: return EngineVoice.HighRev;
                case CarBrand.Vantor: return EngineVoice.BigV8;
                case CarBrand.Voltara: return EngineVoice.Electric;
                default: return EngineVoice.Car;
            }
        }

        /// <summary>Unique factory paints (sRGB 0xRRGGBB) per model: (colour, smoothness, metallic). Original names. Metallic stays
        /// at or under 0.35: a deep clear coat (the paint shader's flake, above 0.4, sparkles too much at a distance).</summary>
        public static (uint hex, float smooth, float metal, string name) Paint(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Tempesta: return (0xC8102E, 0.92f, 0.35f, "Rosso Vulcano");
                case VehicleID.Brezza: return (0xF2B705, 0.9f, 0.3f, "Giallo Brezza");
                case VehicleID.KreisR: return (0x8FA3A8, 0.85f, 0.35f, "Kreis Silbergrau");
                case VehicleID.Vierling: return (0x1B2A4A, 0.88f, 0.35f, "Nachtblau");
                case VehicleID.Sovereign: return (0x1F4D3A, 0.93f, 0.35f, "Sovereign Racing Green");
                case VehicleID.Regent: return (0x2B2B30, 0.95f, 0.35f, "Regent Graphite");
                case VehicleID.Raijin: return (0xEDEFF2, 0.9f, 0.35f, "Raijin Pearl");
                case VehicleID.KaitenR: return (0xFF5A1F, 0.88f, 0.3f, "Kaiten Sunrise");
                case VehicleID.Thunderline: return (0x0B5ED7, 0.9f, 0.35f, "Thunder Blue");
                case VehicleID.Overdrive: return (0x101012, 0.4f, 0.1f, "Overdrive Satin Black");
                case VehicleID.VoltaraIon: return (0x14E0D2, 0.94f, 0.35f, "Ion Teal");
                case VehicleID.VoltaraLumen: return (0xD9DDE3, 0.93f, 0.35f, "Lumen Moonstone");
                case VehicleID.Furia: return (0xB8001F, 0.9f, 0.3f, "Furia Red");
                case VehicleID.Kiba: return (0x22B14C, 0.9f, 0.3f, "Kiba Lime");
                case VehicleID.Pfeil: return (0xE9ECEF, 0.85f, 0.35f, "Pfeil White");
                case VehicleID.Afterburn: return (0x3A3F47, 0.55f, 0.35f, "Afterburn Gunmetal");
                case VehicleID.DirtBike: return (0xFF8C00, 0.75f, 0.05f, "Doro Orange");
                case VehicleID.Drifter: return (0x5A1E10, 0.92f, 0.35f, "Drifter Root Beer");
                case VehicleID.Wren: return (0xF3F1EA, 0.8f, 0.1f, "Wren Cream");
                case VehicleID.Altair: return (0xF5F6F8, 0.9f, 0.3f, "Altair White");
                case VehicleID.Starling: return (0x1D3C8F, 0.88f, 0.35f, "Starling Air-Show Blue");
                case VehicleID.Firefly: return (0xE8442E, 0.85f, 0.2f, "Firefly Red");
                case VehicleID.Aurelia: return (0x161A22, 0.94f, 0.35f, "Aurelia Midnight");
                case VehicleID.FlatbedTow: return (0xF2F2F2, 0.75f, 0.1f, "Fleet White");
                default: return (0x808080, 0.7f, 0.1f, "Factory");
            }
        }

        public static bool HasScissorDoors(VehicleID id) => id == VehicleID.Tempesta;
        public static bool HasButterflyDoors(VehicleID id) => id == VehicleID.Raijin || id == VehicleID.VoltaraIon;
        public static bool HasActiveWing(VehicleID id) => id == VehicleID.Tempesta || id == VehicleID.VoltaraIon || id == VehicleID.KreisR || id == VehicleID.Thunderline;

        // MARK: Aircraft catalogue

        public static int AircraftPrice(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Wren: return 45_000;
                case VehicleID.Altair: return 420_000;
                case VehicleID.Starling: return 260_000;
                case VehicleID.Firefly: return 85_000;
                case VehicleID.Aurelia: return 350_000;
                default: return 0;
            }
        }

        public static string AircraftBlurb(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Wren: return "A forgiving high-wing four-seater. Slow, steady, lands almost anywhere.";
                case VehicleID.Altair: return "Twin jets, leather club seats and a long runway's worth of speed.";
                case VehicleID.Starling: return "A nimble air-show jet: rolls on a thought. Civilian and unarmed.";
                case VehicleID.Firefly: return "A light two-seat helicopter. Hovers, hops rooftops, lands on any pad.";
                case VehicleID.Aurelia: return "A big luxury twin-turbine helicopter for arriving properly.";
                default: return "";
            }
        }

        // MARK: Where exotics appear

        /// <summary>Chance a traffic car spawned in a rich neighbourhood is an exotic (1 in ~40), else 0.</summary>
        public const double RichTrafficChance = 0.025;

        /// <summary>The exotic that spawns for a seed at a place (stable per seed): mansion drives get the hypercars too,
        /// traffic only the dealer-tier cars, the dealer everything in the lineup.</summary>
        public static VehicleID Pick(ExoticPlace place, uint seed)
        {
            seed = seed * 2654435761u + 0x9E3779B9u;
            switch (place)
            {
                case ExoticPlace.Mansion: return MansionCars[(int)(seed % (uint)MansionCars.Length)];
                case ExoticPlace.Traffic:
                {
                    // Dealer-tier exotics only (no hypercars cruising about).
                    int n = 0;
                    foreach (var c in Cars) if (CarLineup.Tier(c) == CarTier.Dealer) n++;
                    int k = (int)(seed % (uint)n);
                    foreach (var c in Cars) if (CarLineup.Tier(c) == CarTier.Dealer && k-- == 0) return c;
                    return VehicleID.Brezza;
                }
                default: return Cars[(int)(seed % (uint)Cars.Length)];
            }
        }

        /// <summary>The game turns this on (tests and the Swift-parity city keep their usual traffic).</summary>
        public static bool RichTraffic;
        /// <summary>Within this of a mansion anchor counts as a rich area (sim points, ~450 m).</summary>
        public const double RichRadius = 5760;

        public static bool IsRich(Vec2 at)
        {
            foreach (var a in StateAnchors.All(AnchorKind.Mansion))
                if ((a.Position - at).Length < RichRadius) return true;
            return false;
        }

        /// <summary>The model a street car spawning at `at` gets: usually `normal`, now and then (rich areas only, with
        /// <see cref="RichTraffic"/> on) a dealer-tier exotic. Stable per seed.</summary>
        public static VehicleID Street(VehicleID normal, Vec2 at, uint seed)
        {
            if (!RichTraffic) return normal;
            uint h = seed * 2246822519u ^ 0x5bd1e995u;
            h ^= h >> 15; h *= 2654435761u; h ^= h >> 13;
            double roll = (h & 0xFFFFFF) / (double)0x1000000;
            return TrafficExotic(roll < RichTrafficChance && IsRich(at), 0) ? Pick(ExoticPlace.Traffic, seed) : normal;
        }

        /// <summary>Should a traffic car spawning here be an exotic? `rich` = in a rich area (the hills, mansion zones).
        /// `roll` is a uniform 0..1 draw.</summary>
        public static bool TrafficExotic(bool rich, double roll) => rich && roll < RichTrafficChance;
    }
}
