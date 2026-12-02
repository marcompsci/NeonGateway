using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A colour as three 0...1 channels (NeonCore has no engine types).</summary>
    public readonly struct Rgb : IEquatable<Rgb>
    {
        public readonly float R, G, B;
        public Rgb(float r, float g, float b) { R = r; G = g; B = b; }
        public bool Equals(Rgb o) => R == o.R && G == o.G && B == o.B;
        public override bool Equals(object obj) => obj is Rgb o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(R, G, B);
    }

    public enum PaintFinish { Gloss, Metallic, Matte }

    public static class PaintFinishExtensions
    {
        public static readonly PaintFinish[] AllCases = { PaintFinish.Gloss, PaintFinish.Metallic, PaintFinish.Matte };
        /// <summary>How shiny the clear coat is (0...1) and how metallic the flake is.</summary>
        public static float Smoothness(this PaintFinish f) => f == PaintFinish.Gloss ? 0.74f : f == PaintFinish.Metallic ? 0.86f : 0.2f;
        public static float Metallic(this PaintFinish f) => f == PaintFinish.Gloss ? 0.05f : f == PaintFinish.Metallic ? 0.7f : 0f;
        public static string Label(this PaintFinish f) => f.ToString();
    }

    /// <summary>A car in the player's garage (Swift `OwnedVehicle`: model, design, rims and wear; plus the Unity
    /// paint job and body damage).</summary>
    public sealed class OwnedVehicle
    {
        public VehicleID Model;
        /// <summary>Index into `PaintShop.Colours`; -1 = the factory colour.</summary>
        public int Colour = -1;
        public PaintFinish Finish = PaintFinish.Gloss;
        /// <summary>The paint design on it (a `PaintDesign.Id`), if any (imported from the Swift app).</summary>
        public string Design;
        /// <summary>Aftermarket wheels (null = the factory rims).</summary>
        public RimSetup? Rims;
        /// <summary>How worn each part is (null = brand new). The mechanic reads and fixes this.</summary>
        public CarWear Wear;
        /// <summary>Dents, broken lamps and hull damage (null = undamaged). The garage repairs it.</summary>
        public DamageState Damage;
        /// <summary>Round 7: the tank (or battery for the Volta electrics), 0 empty ... 1 full. See `Fuel`.</summary>
        public double Fuel = 1;

        public OwnedVehicle(VehicleID model) { Model = model; }

        public OwnedVehicle Clone()
        {
            var c = (OwnedVehicle)MemberwiseClone();
            c.Wear = Wear?.Clone();
            c.Damage = Damage?.Clone();
            return c;
        }
    }

    /// <summary>The body shop: repaint a car you own, in a colour and a finish, for credits.</summary>
    public static class PaintShop
    {
        public readonly struct Swatch
        {
            public readonly string Name;
            public readonly Rgb Colour;
            public Swatch(string name, float r, float g, float b) { Name = name; Colour = new Rgb(r, g, b); }
        }

        public static readonly IReadOnlyList<Swatch> Colours = new[]
        {
            new Swatch("Harbor Red", 0.55f, 0.04f, 0.08f),
            new Swatch("Midnight", 0.04f, 0.045f, 0.06f),
            new Swatch("Pearl", 0.9f, 0.9f, 0.88f),
            new Swatch("Gunmetal", 0.24f, 0.26f, 0.29f),
            new Swatch("Tide Blue", 0.06f, 0.18f, 0.5f),
            new Swatch("Neon Teal", 0.0f, 0.62f, 0.6f),
            new Swatch("Sunset Orange", 0.95f, 0.38f, 0.05f),
            new Swatch("Lemon Drop", 0.95f, 0.8f, 0.1f),
            new Swatch("Racing Green", 0.04f, 0.28f, 0.14f),
            new Swatch("Grape Soda", 0.3f, 0.08f, 0.45f),
            new Swatch("Hot Magenta", 0.85f, 0.08f, 0.5f),
            new Swatch("Sandstone", 0.72f, 0.6f, 0.42f),
            // Round 6: special paints unlocked by car-meet rep (CarMeet.Rewards).
            new Swatch("Candy Apple", 0.78f, 0.02f, 0.06f),
            new Swatch("Liquid Chrome", 0.8f, 0.82f, 0.86f),
            new Swatch("Aurora Pearl", 0.86f, 0.8f, 0.95f),
            // Round 8 (EventPaints): three rare night-market paints and the league champion's Finals Flare.
            new Swatch("Market Copper", 0.62f, 0.3f, 0.14f),
            new Swatch("Fogline Silver", 0.66f, 0.7f, 0.74f),
            new Swatch("Ember Glow", 0.9f, 0.22f, 0.04f),
            new Swatch("Finals Flare", 0.98f, 0.12f, 0.42f),
        };

        /// <summary>The colours every body shop sells; the ones after these are the meet paints.</summary>
        public const int BaseColourCount = 12;

        /// <summary>Round 6: the car-meet unlock a special colour needs (null for a base colour).</summary>
        public static string MeetTag(int colour) =>
            colour == BaseColourCount ? "meet.candy" : colour == BaseColourCount + 1 ? "meet.chrome" : colour == BaseColourCount + 2 ? "meet.pearl" : null;

        public static bool IsMeetColour(int colour) => colour >= BaseColourCount && colour < Colours.Count;

        public static bool Unlocked(int colour, PlayerProgress p) =>
            MeetTag(colour) is string tag ? p.Life.Has(tag) : !(EventPaints.TagOf(colour) is string ev) || (p.Round8?.Has(ev) ?? false);

        /// <summary>Why a locked colour is locked (for the body shop's message).</summary>
        public static string LockedHint(int colour) => EventPaints.TagOf(colour) != null ? EventPaints.Hint(colour)
            : "A meet paint: earn it with rep at the Ironside Night Meet (see LIFE).";

        public const int ResprayPrice = 200;
        public static int FinishPrice(PaintFinish f) => f == PaintFinish.Gloss ? 0 : f == PaintFinish.Metallic ? 150 : 100;
        public static int Price(PaintFinish f) => ResprayPrice + FinishPrice(f);

        /// <summary>The colour the starter car (and any unpainted car) wears: Harbor Red.</summary>
        public static Rgb ColourOf(OwnedVehicle v) =>
            v.Colour >= 0 && v.Colour < Colours.Count ? Colours[v.Colour].Colour : Colours[0].Colour;

        public enum Refusal { NoSuchCar, NoSuchColour, SameAsNow, NotEnoughCredits, Locked }

        public static Refusal? Respray(PlayerProgress p, int slot, int colour, PaintFinish finish, double now = 0)
        {
            if (slot < 0 || slot >= p.Garage.Count) return Refusal.NoSuchCar;
            if (colour < 0 || colour >= Colours.Count) return Refusal.NoSuchColour;
            if (!Unlocked(colour, p)) return Refusal.Locked;
            var car = p.Garage[slot];
            int current = car.Colour < 0 ? 0 : car.Colour;
            if (current == colour && car.Finish == finish) return Refusal.SameAsNow;
            int price = Price(finish);
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            p.Credits -= price;
            car.Colour = colour;
            car.Finish = finish;
            p.Books.Record(-price, LedgerCategory.Paint, $"{Colours[colour].Name} {finish.Label().ToLowerInvariant()} on the {car.Model.Spec().DisplayName}", now);
            return null;
        }
    }

    /// <summary>Port of Swift `GarageRules`: slots, keeping and selling cars.</summary>
    public static class GarageRules
    {
        public const int Slots = 6;
        public const double ResaleShare = 0.4;

        /// <summary>Round 10: the garage's size with the bays bought at a dealer (GarageState.ExtraBays).</summary>
        public static int SlotsFor(PlayerProgress p) => Slots + (p == null ? 0 : GarageState.Of(p).ExtraBays);

        public static int ResaleValue(VehicleID model) => (int)Math.Round(model.MarketValue() * ResaleShare, MidpointRounding.AwayFromZero);

        public static bool Keep(VehicleID model, PlayerProgress p)
        {
            if (p.Garage.Count >= SlotsFor(p) || model == VehicleID.HarborPatrol || model == VehicleID.Hauler) return false;
            p.Garage.Add(new OwnedVehicle(model));
            return true;
        }

        /// <summary>Sells the car in `slot`. The starter (slot 0) can't be sold.</summary>
        public static int? Sell(int slot, PlayerProgress p, double now = 0)
        {
            if (slot <= 0 || slot >= p.Garage.Count) return null;
            var model = p.Garage[slot].Model;
            p.Garage.RemoveAt(slot);
            int value = ResaleValue(model);
            p.Credits += value;
            p.Books.Record(value, LedgerCategory.VehicleSale, $"Sold {model.Spec().DisplayName}", now);
            if (p.SelectedVehicle == slot) p.SelectedVehicle = 0;
            else if (p.SelectedVehicle > slot) p.SelectedVehicle -= 1;
            if (p.SelectedVehicle >= p.Garage.Count) p.SelectedVehicle = 0;
            return value;
        }

        public static int AssetValue(PlayerProgress p)
        {
            int sum = 0;
            foreach (var v in p.Garage) sum += v.Model.MarketValue();
            return sum;
        }
    }
}
