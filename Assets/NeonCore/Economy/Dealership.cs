using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Why the dealership said no (Swift `CarLineup.Refusal`).</summary>
    public enum CarRefusalKind { NotForSale, NeedsRep, NeedsGolds, NotEnoughCredits, GarageFull, AlreadyOwned, NeedsMeetRep }

    public readonly struct CarRefusal : IEquatable<CarRefusal>
    {
        public readonly CarRefusalKind Kind;
        /// <summary>NeedsRep: the level. NeedsGolds: golds still to win. NotEnoughCredits: credits short.</summary>
        public readonly int Amount;
        public CarRefusal(CarRefusalKind kind, int amount = 0) { Kind = kind; Amount = amount; }
        public bool Equals(CarRefusal o) => Kind == o.Kind && Amount == o.Amount;
        public override bool Equals(object obj) => obj is CarRefusal o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, Amount);
        public override string ToString() => $"{Kind}({Amount})";

        public string Message()
        {
            switch (Kind)
            {
                case CarRefusalKind.NotForSale: return "That one isn't for sale.";
                case CarRefusalKind.NeedsRep: return $"Needs rep level {Amount}.";
                case CarRefusalKind.NeedsGolds: return $"Win {Amount} more Street Challenge gold{(Amount == 1 ? "" : "s")}.";
                case CarRefusalKind.NotEnoughCredits: return $"You're ¢{Amount:N0} short.";
                case CarRefusalKind.GarageFull: return "Your garage is full. Sell a car first.";
                case CarRefusalKind.NeedsMeetRep: return $"Needs {Amount} rep at the Ironside Night Meet.";
                default: return "You already have one.";
            }
        }
    }

    // Port of the buying half of Swift Content/CarLineup.swift (check, acquire, unclaimed legends).
    public static partial class CarLineup
    {
        /// <summary>The dealership's name in the Unity build (an invented business).</summary>
        public const string DealerName = "Tidewater Motor Gallery";
        /// <summary>How long a test drive lasts (Unity).</summary>
        public const double TestDriveSeconds = 45;

        public static bool Owns(VehicleID model, PlayerProgress p)
        {
            foreach (var v in p.Garage) if (v.Model == model) return true;
            return false;
        }

        /// <summary>Can the player buy (or claim) this car right now?</summary>
        public static CarRefusal? Check(VehicleID model, PlayerProgress p)
        {
            if (!(Entry(model) is CarEntry e)) return new CarRefusal(CarRefusalKind.NotForSale);
            if (e.Tier != CarTier.Dealer && Owns(model, p)) return new CarRefusal(CarRefusalKind.AlreadyOwned);
            if (p.Garage.Count >= GarageRules.SlotsFor(p)) return new CarRefusal(CarRefusalKind.GarageFull);
            if (e.Tier == CarTier.Legendary)
                return p.Challenge.Golds >= e.Golds ? (CarRefusal?)null : new CarRefusal(CarRefusalKind.NeedsGolds, e.Golds - p.Challenge.Golds);
            if (model == CarMeet.RareCar && p.Life.MeetRep < CarMeet.RareCarRep) return new CarRefusal(CarRefusalKind.NeedsMeetRep, CarMeet.RareCarRep);
            if (ProgressionRules.Level(p.ReputationXP) < e.RepLevel) return new CarRefusal(CarRefusalKind.NeedsRep, e.RepLevel);
            if (p.Credits < e.Price) return new CarRefusal(CarRefusalKind.NotEnoughCredits, e.Price - p.Credits);
            return null;
        }

        /// <summary>Buys a dealer or exclusive car, or claims a won legend. It goes in the garage and is selected.</summary>
        public static CarRefusal? Acquire(VehicleID model, PlayerProgress p, double now = 0)
        {
            if (Check(model, p) is CarRefusal r) return r;
            var e = Entry(model).Value;
            if (e.Price > 0)
            {
                p.Credits -= e.Price;
                p.Books.Record(-e.Price, LedgerCategory.Investments, $"Bought a {model.Spec().DisplayName}", now);
                p.Career.CarsBought += 1;
            }
            var bought = new OwnedVehicle(model);
            if (model == CarMeet.RareCar)
            {
                // The meet build: Aurora Pearl matte on gold rims.
                bought.Colour = PaintShop.BaseColourCount + 2;
                bought.Finish = PaintFinish.Matte;
                bought.Rims = new RimSetup(RimStyle.Turbofan, 3);
            }
            p.Garage.Add(bought);
            p.SelectedVehicle = p.Garage.Count - 1;
            return null;
        }

        /// <summary>Legends the player has won but not yet driven off with.</summary>
        public static List<VehicleID> UnclaimedLegends(PlayerProgress p)
        {
            var list = new List<VehicleID>();
            foreach (var e in All)
                if (e.Tier == CarTier.Legendary && p.Challenge.Golds >= e.Golds && !Owns(e.Model, p)) list.Add(e.Model);
            return list;
        }
    }

    /// <summary>Port of Swift `RimShop`: fit rims (style and colour) to a car in the garage.</summary>
    public static class RimShop
    {
        public static int Cost(RimSetup from, RimSetup to) =>
            (to.Style == from.Style ? 0 : to.Style.Price()) + (to.Color == from.Color ? 0 : RimColors.Price);

        /// <summary>Null on success; otherwise the credits short (0 = no such car).</summary>
        public static int? Fit(RimSetup setup, int slot, PlayerProgress p, double now = 0)
        {
            if (slot < 0 || slot >= p.Garage.Count) return 0;
            if (setup.Color < 0 || setup.Color >= RimColors.Names.Length) return 0;
            var old = p.Garage[slot].Rims ?? new RimSetup();
            int price = Cost(old, setup);
            if (p.Credits < price) return price - p.Credits;
            p.Credits -= price;
            if (price > 0) p.Books.Record(-price, LedgerCategory.Mods, $"{setup.Style.Name()} rims, {RimColors.Names[setup.Color]}", now);
            p.Garage[slot].Rims = setup;
            return null;
        }
    }
}
