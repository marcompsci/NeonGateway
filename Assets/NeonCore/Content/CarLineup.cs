using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>Fictional car makers. Every brand and model is invented for Neon Getaway.</summary>
    public enum CarBrand { Vesper, Kaze, Ironside, Halcyon, Brisa, Volta, Corvane, Aurora,
        // Round 9 exotic makers (all invented): Italian-feel, German-feel, British-feel, Japanese-feel, American-feel, electric.
        Fulmara, Stahlberg, Ashcombe, Akatora, Vantor, Voltara }

    public static class CarBrandExtensions
    {
        /// <summary>Display name (Swift raw value).</summary>
        public static string DisplayName(this CarBrand b) => b == CarBrand.Aurora ? "Aurora Motor Works" : b == CarBrand.Vantor ? "Vantor Motor Co." : b.ToString();

        public static string Tagline(this CarBrand b)
        {
            switch (b)
            {
                case CarBrand.Vesper: return "Port Aurora's own sports coupés.";
                case CarBrand.Kaze: return "Light, rev-happy rear-drive cars built to slide.";
                case CarBrand.Ironside: return "Big engines, loud pipes, straight-line speed.";
                case CarBrand.Halcyon: return "Quiet luxury: soft rides and long hoods.";
                case CarBrand.Brisa: return "Tough 4x4s for every road in Solara.";
                case CarBrand.Volta: return "Electric: instant shove, no gears, no fuel.";
                case CarBrand.Corvane: return "Hand-built supercars from the coast.";
                case CarBrand.Fulmara: return "Screaming V12s, scissor doors and red leather from the old hill-town works.";
                case CarBrand.Stahlberg: return "Engineered to the millimetre: mid-engined precision and very fast saloons.";
                case CarBrand.Ashcombe: return "Hand-stitched grand tourers with long bonnets and quiet manners.";
                case CarBrand.Akatora: return "Featherweight, high-revving machines tuned on mountain passes.";
                case CarBrand.Vantor: return "Big displacement, big tyres, big grins.";
                case CarBrand.Voltara: return "Electric hypercars: silent, savage and instant.";
                default: return "Everyday cars and vans for Port Aurora.";
            }
        }
    }

    /// <summary>How a car is drawn (top-down and side-on).</summary>
    public enum BodyStyle { Coupe, Sedan, Van, Bike, CruiserBike, Muscle, Luxury, Suv, Ev, Supercar, Fastback, Finned, Wedge, Truck, Patrol,
        // Round 9.
        Hypercar, GrandTourer, SportSedan, Superbike, DirtBike }

    /// <summary>Where a car comes from.</summary>
    public enum CarTier
    {
        /// <summary>On the streets of Port Aurora (take one and keep it).</summary>
        Street,
        /// <summary>The dealership: pay and drive.</summary>
        Dealer,
        /// <summary>Limited builds: one per player, rep-locked.</summary>
        Exclusive,
        /// <summary>Old legends won by racing. Never for sale.</summary>
        Legendary,
    }

    public static class CarTierExtensions
    {
        public static string Label(this CarTier t)
        {
            switch (t)
            {
                case CarTier.Street: return "Street";
                case CarTier.Dealer: return "Dealership";
                case CarTier.Exclusive: return "Exclusive build";
                default: return "Legendary";
            }
        }
    }

    public readonly struct CarEntry : IEquatable<CarEntry>
    {
        public readonly VehicleID Model;
        public readonly CarBrand Brand;
        public readonly CarTier Tier;
        public readonly BodyStyle Style;
        public readonly int Price;
        public readonly int RepLevel;
        /// <summary>Legendary: lifetime Street Challenge golds needed.</summary>
        public readonly int Golds;
        public readonly string Blurb;

        public CarEntry(VehicleID model, CarBrand brand, CarTier tier, BodyStyle style, int price, int repLevel,
                        int golds, string blurb)
        {
            Model = model;
            Brand = brand;
            Tier = tier;
            Style = style;
            Price = price;
            RepLevel = repLevel;
            Golds = golds;
            Blurb = blurb;
        }

        public bool Equals(CarEntry o) =>
            Model == o.Model && Brand == o.Brand && Tier == o.Tier && Style == o.Style && Price == o.Price
            && RepLevel == o.RepLevel && Golds == o.Golds && Blurb == o.Blurb;
        public override bool Equals(object obj) => obj is CarEntry o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Model, Price);
    }

    /// <summary>The cars the player can own and how to get them (catalogue data only; buying needs
    /// PlayerProgress, which isn't ported yet).</summary>
    public static partial class CarLineup
    {
        public static readonly IReadOnlyList<CarEntry> All = new[]
        {
            new CarEntry(VehicleID.Kestrel, CarBrand.Kaze, CarTier.Dealer, BodyStyle.Coupe, 5_500, 1, 0,
                         "Light and rear-drive: the easiest car in the city to drift."),
            new CarEntry(VehicleID.Summit, CarBrand.Brisa, CarTier.Dealer, BodyStyle.Suv, 6_500, 1, 0,
                         "Tall and tough. Shrugs off bumps and long state highways."),
            new CarEntry(VehicleID.Vandal, CarBrand.Ironside, CarTier.Dealer, BodyStyle.CruiserBike, 4_000, 1, 0,
                         "A low cruiser bike with a big engine. Fast, but one bad crash hurts."),
            new CarEntry(VehicleID.Bruiser, CarBrand.Ironside, CarTier.Dealer, BodyStyle.Muscle, 7_500, 2, 0,
                         "V8 muscle. Huge straight-line pull; brake early for corners."),
            new CarEntry(VehicleID.Solace, CarBrand.Halcyon, CarTier.Dealer, BodyStyle.Luxury, 9_000, 2, 0,
                         "Smooth, solid and quiet. Takes a beating and still looks good."),
            new CarEntry(VehicleID.Arc, CarBrand.Volta, CarTier.Dealer, BodyStyle.Ev, 11_000, 3, 0,
                         "Electric motors give full power at zero speed: nothing leaves a light faster."),
            new CarEntry(VehicleID.Razor, CarBrand.Corvane, CarTier.Dealer, BodyStyle.Supercar, 24_000, 4, 0,
                         "The fastest thing Corvane sells. Grippy, light, and easy to break."),
            new CarEntry(VehicleID.KestrelMidnight, CarBrand.Kaze, CarTier.Exclusive, BodyStyle.Coupe, 18_000, 3, 0,
                         "Kaze's tuned drift build: stiffer, quicker, midnight paint with violet trim."),
            new CarEntry(VehicleID.RazorNoir, CarBrand.Corvane, CarTier.Exclusive, BodyStyle.Supercar, 40_000, 5, 0,
                         "Only a handful built: matte black, gold pinstripe, more power than the Razor."),
            // Round 6: the car-meet bike (needs CarMeet.RareCarRep meet rep; comes in Aurora Pearl matte on gold rims).
            new CarEntry(VehicleID.Flicker, CarBrand.Kaze, CarTier.Exclusive, BodyStyle.Bike, 6_500, 0, 0,
                         "The Nightline Flicker: a light street bike the Ironside meet crew tuned and painted. Earn the meet's respect first."),
            new CarEntry(VehicleID.Stormhawk, CarBrand.Ironside, CarTier.Legendary, BodyStyle.Fastback, 0, 0, 1,
                         "A 1969 fastback legend. Win your first Street Challenge gold."),
            new CarEntry(VehicleID.Seabreeze, CarBrand.Halcyon, CarTier.Legendary, BodyStyle.Finned, 0, 0, 3,
                         "A 1957 cruiser with tail fins and a two-tone roof. Three Street Challenge golds."),
            new CarEntry(VehicleID.Ombra, CarBrand.Corvane, CarTier.Legendary, BodyStyle.Wedge, 0, 0, 5,
                         "The 1972 wedge that made Corvane famous. Five Street Challenge golds."),
            // Round 9 exotics (also found in mansion driveways and, rarely, in traffic in the hills).
            new CarEntry(VehicleID.Brezza, CarBrand.Fulmara, CarTier.Dealer, BodyStyle.Supercar, 58_000, 5, 0,
                         "A mid-engined V8 with a voice like a choir. Light, sharp, forgiving at the limit."),
            new CarEntry(VehicleID.KreisR, CarBrand.Stahlberg, CarTier.Dealer, BodyStyle.Supercar, 52_000, 5, 0,
                         "Rear-engined and razor-precise. Trail the brakes and it rotates on a coin."),
            new CarEntry(VehicleID.Vierling, CarBrand.Stahlberg, CarTier.Dealer, BodyStyle.SportSedan, 34_000, 4, 0,
                         "Four doors, four seats, twin turbos. The fastest way to take friends anywhere."),
            new CarEntry(VehicleID.Sovereign, CarBrand.Ashcombe, CarTier.Dealer, BodyStyle.GrandTourer, 62_000, 5, 0,
                         "A long-bonnet V12 grand tourer. Crosses Solara State in one sitting."),
            new CarEntry(VehicleID.Regent, CarBrand.Ashcombe, CarTier.Dealer, BodyStyle.SportSedan, 46_000, 4, 0,
                         "Hushed, huge and quicker than it has any right to be."),
            new CarEntry(VehicleID.Raijin, CarBrand.Akatora, CarTier.Dealer, BodyStyle.Supercar, 66_000, 5, 0,
                         "Hybrid supercar with butterfly doors. Electric shove out of every corner."),
            new CarEntry(VehicleID.KaitenR, CarBrand.Akatora, CarTier.Dealer, BodyStyle.GrandTourer, 38_000, 4, 0,
                         "Revs to the sky and slides on command. The drift crowd's favourite."),
            new CarEntry(VehicleID.Thunderline, CarBrand.Vantor, CarTier.Dealer, BodyStyle.Supercar, 55_000, 5, 0,
                         "A mid-engined V8 with a flat-plane bark. Stupidly fast in a straight line."),
            new CarEntry(VehicleID.Overdrive, CarBrand.Vantor, CarTier.Dealer, BodyStyle.SportSedan, 31_000, 3, 0,
                         "A supercharged family saloon that lights its rear tyres in third."),
            new CarEntry(VehicleID.VoltaraLumen, CarBrand.Voltara, CarTier.Dealer, BodyStyle.Ev, 48_000, 4, 0,
                         "An electric grand tourer: silent, sleek and brutal off the line."),
            new CarEntry(VehicleID.Tempesta, CarBrand.Fulmara, CarTier.Exclusive, BodyStyle.Hypercar, 140_000, 5, 0,
                         "The V12 hypercar: scissor doors, a wing that stands up under braking, and 12,000 rpm."),
            new CarEntry(VehicleID.VoltaraIon, CarBrand.Voltara, CarTier.Exclusive, BodyStyle.Hypercar, 160_000, 5, 0,
                         "Four motors, butterfly doors, no noise but a rising whine. Nothing in Solara is quicker."),
            // Round 9 bikes.
            new CarEntry(VehicleID.Furia, CarBrand.Fulmara, CarTier.Dealer, BodyStyle.Superbike, 22_000, 4, 0,
                         "A red-blooded V4 superbike. Tuck in and hold on."),
            new CarEntry(VehicleID.Kiba, CarBrand.Akatora, CarTier.Dealer, BodyStyle.Superbike, 19_000, 3, 0,
                         "Inline-four, screaming to 14,000. Lifts its front wheel in three gears."),
            new CarEntry(VehicleID.Pfeil, CarBrand.Stahlberg, CarTier.Dealer, BodyStyle.Superbike, 21_000, 4, 0,
                         "Winglets, launch control, and German manners until you open it up."),
            new CarEntry(VehicleID.Afterburn, CarBrand.Vantor, CarTier.Dealer, BodyStyle.Superbike, 18_000, 3, 0,
                         "A supercharged naked bike. All torque, no manners."),
            new CarEntry(VehicleID.DirtBike, CarBrand.Akatora, CarTier.Dealer, BodyStyle.DirtBike, 6_000, 1, 0,
                         "Long travel, knobbly tyres. Wheelies on demand, hills for breakfast."),
            new CarEntry(VehicleID.Drifter, CarBrand.Vantor, CarTier.Dealer, BodyStyle.CruiserBike, 14_000, 2, 0,
                         "A low, long V-twin cruiser built for coast roads and sunsets."),
        };

        public static CarEntry? Entry(VehicleID model)
        {
            foreach (var e in All) if (e.Model == model) return e;
            return null;
        }

        public static CarBrand Brand(VehicleID model)
        {
            if (Entry(model) is CarEntry e) return e.Brand;
            return model == VehicleID.Vesper ? CarBrand.Vesper : CarBrand.Aurora;
        }

        public static BodyStyle Style(VehicleID model)
        {
            if (Entry(model) is CarEntry e) return e.Style;
            switch (model)
            {
                case VehicleID.Vesper: return BodyStyle.Coupe;
                case VehicleID.Dorado: return BodyStyle.Sedan;
                case VehicleID.Ridgeback: return BodyStyle.Van;
                case VehicleID.Flicker: return BodyStyle.Bike;
                case VehicleID.Hauler: return BodyStyle.Truck;
                default: return BodyStyle.Patrol;
            }
        }

        public static CarTier Tier(VehicleID model) => Entry(model)?.Tier ?? CarTier.Street;
    }

    // MARK: Rims

    public enum RimStyle { Stock, FiveSplit, Mesh, DeepDish, Turbofan, Wire }

    public static class RimStyleExtensions
    {
        public static string Name(this RimStyle s)
        {
            switch (s)
            {
                case RimStyle.Stock: return "Stock steel";
                case RimStyle.FiveSplit: return "Split five-spoke";
                case RimStyle.Mesh: return "Cross mesh";
                case RimStyle.DeepDish: return "Deep dish";
                case RimStyle.Turbofan: return "Turbofan";
                default: return "Classic wire";
            }
        }

        public static int Price(this RimStyle s)
        {
            switch (s)
            {
                case RimStyle.Stock: return 0;
                case RimStyle.FiveSplit: return 600;
                case RimStyle.Mesh: return 900;
                case RimStyle.DeepDish: return 1_200;
                case RimStyle.Turbofan: return 1_500;
                default: return 1_800;
            }
        }

        /// <summary>Spokes drawn on the rim face.</summary>
        public static int Spokes(this RimStyle s)
        {
            switch (s)
            {
                case RimStyle.Stock: return 0;
                case RimStyle.FiveSplit: return 10;
                case RimStyle.Mesh: return 16;
                case RimStyle.DeepDish: return 6;
                case RimStyle.Turbofan: return 12;
                default: return 30;
            }
        }
    }

    /// <summary>Rim colours: chrome, gunmetal, gloss black, gold, white, neon pink, teal, bronze.</summary>
    public static class RimColors
    {
        public static readonly string[] Names = { "Chrome", "Gunmetal", "Gloss black", "Gold", "White", "Neon pink", "Teal", "Bronze" };
        public static readonly uint[] Hex = { 0xD7DCE3, 0x4A505A, 0x15171B, 0xE2B13C, 0xF2F2F2, 0xFF3EA5, 0x2EE6D6, 0xA8673A };
        public const int Price = 250;
    }

    public struct RimSetup : IEquatable<RimSetup>
    {
        public RimStyle Style;
        public int Color;

        public RimSetup(RimStyle style = RimStyle.Stock, int color = 0)
        {
            Style = style;
            Color = color;
        }

        public bool Equals(RimSetup o) => Style == o.Style && Color == o.Color;
        public override bool Equals(object obj) => obj is RimSetup o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Style, Color);
    }
}
