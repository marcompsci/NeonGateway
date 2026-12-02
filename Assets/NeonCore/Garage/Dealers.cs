using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum DealerKind { UsedLot, Showroom, Bikes, Aircraft }

    /// <summary>A place that sells vehicles. Dealers sit on existing anchors (no new place kind): a used-car lot on the
    /// forecourt of every repair shop, a premium showroom beside the body shops in the big cities, bikes at the tuning
    /// garages, planes at the airfields and helicopters at the helipads.</summary>
    public readonly struct DealerPlace
    {
        public readonly DealerKind Kind;
        public readonly string Name;
        public readonly AnchorKind At;
        public readonly int Index;
        public readonly string Region;
        public DealerPlace(DealerKind kind, string name, AnchorKind at, int index, string region) { Kind = kind; Name = name; At = at; Index = index; Region = region; }
        public string Id => Kind.ToString().ToLowerInvariant() + "." + At.ToString().ToLowerInvariant() + "." + Index;
    }

    /// <summary>One vehicle for sale.</summary>
    public sealed class CarOffer
    {
        public VehicleID Model;
        public int Price;
        /// <summary>Used cars: wear on the parts (0 new) and dents; new cars: 0 and none.</summary>
        public double Wear;
        public int Dents;
        public int Km;
        public bool Used;
        /// <summary>"week:dealer:slot" for used offers (sold ones disappear for the week); null for new stock.</summary>
        public string Key;
        public int Colour = -1;
    }

    /// <summary>Round 10 dealerships: buy with in-game cash (short of it, the store's top-up may be offered with the
    /// usual rules), trade in or sell your own cars, test drives, and more garage bays for in-game cash.</summary>
    public static class Dealers
    {
        public const int MaxExtraBays = 4;
        static readonly int[] BayPrices = { 12_000, 25_000, 45_000, 80_000 };
        /// <summary>Trade-ins get a little more than selling outright (the dealer re-sells it).</summary>
        public const double TradeInBonus = 1.15;

        static readonly string[] BigCityRegions = { "Port Aurora", "East Bay", "Harvest Valley", "Starline Basin", "Lumen Valley" };

        static List<DealerPlace> places;
        static readonly object gate = new object();

        public static IReadOnlyList<DealerPlace> Places
        {
            get
            {
                lock (gate)
                {
                    if (places != null) return places;
                    var l = new List<DealerPlace>();
                    foreach (var a in StateAnchors.All(AnchorKind.RepairShop)) l.Add(new DealerPlace(DealerKind.UsedLot, a.Name + " Used Cars", AnchorKind.RepairShop, a.Index, a.Region));
                    foreach (var a in StateAnchors.All(AnchorKind.BodyShop))
                        if (Array.IndexOf(BigCityRegions, a.Region) >= 0) l.Add(new DealerPlace(DealerKind.Showroom, "Prestige Row at " + a.Name, AnchorKind.BodyShop, a.Index, a.Region));
                    foreach (var a in StateAnchors.All(AnchorKind.TuneShop)) l.Add(new DealerPlace(DealerKind.Bikes, a.Name + " Moto", AnchorKind.TuneShop, a.Index, a.Region));
                    foreach (var a in StateAnchors.All(AnchorKind.Airfield)) l.Add(new DealerPlace(DealerKind.Aircraft, a.Name + " Aircraft Sales", AnchorKind.Airfield, a.Index, a.Region));
                    foreach (var a in StateAnchors.All(AnchorKind.Helipad)) l.Add(new DealerPlace(DealerKind.Aircraft, a.Name + " Heli Sales", AnchorKind.Helipad, a.Index, a.Region));
                    places = l;
                    return l;
                }
            }
        }

        /// <summary>Dealers at an anchor (a repair shop also has its used lot, a body shop its showroom...).</summary>
        public static void At(AnchorKind kind, int index, List<DealerPlace> into)
        {
            into.Clear();
            foreach (var d in Places) if (d.At == kind && d.Index == index) into.Add(d);
        }

        static readonly VehicleID[] UsedPool =
        {
            VehicleID.Vesper, VehicleID.Dorado, VehicleID.Ridgeback, VehicleID.Kestrel, VehicleID.Summit, VehicleID.Bruiser, VehicleID.Solace,
            VehicleID.Arc, VehicleID.Overdrive, VehicleID.KaitenR, VehicleID.Vierling, VehicleID.Razor, VehicleID.Regent,
        };

        static readonly CarBrand[] PremiumBrands = { CarBrand.Fulmara, CarBrand.Stahlberg, CarBrand.Ashcombe, CarBrand.Akatora, CarBrand.Vantor, CarBrand.Voltara, CarBrand.Corvane };

        /// <summary>The week number used for the used lots' stock (a city day / 7).</summary>
        public static int Week(int day) => Math.Max(0, day) / 7;

        /// <summary>What a dealer has for sale (used lots change weekly and lose what was sold; new stock is fixed).</summary>
        public static List<CarOffer> Stock(DealerPlace d, int day, GarageState g)
        {
            var list = new List<CarOffer>();
            switch (d.Kind)
            {
                case DealerKind.UsedLot:
                {
                    int week = Week(day);
                    ulong seed = (ulong)(week * 7919 + d.Index * 104729 + 17);
                    for (int k = 0; k < 4; k++)
                    {
                        seed = seed * 6364136223846793005UL + 1442695040888963407UL;
                        var model = UsedPool[(int)((seed >> 33) % (ulong)UsedPool.Length)];
                        double r1 = ((seed >> 11) & 0xFFFF) / 65535.0, r2 = ((seed >> 27) & 0xFFFF) / 65535.0;
                        string key = week + ":" + d.Id + ":" + k;
                        if (g != null && g.Sold.Contains(key)) continue;
                        bool dup = false; foreach (var o in list) dup |= o.Model == model;
                        if (dup) continue;
                        double wear = 0.15 + 0.45 * r1;
                        int value = Math.Max(1500, model.MarketValue());
                        list.Add(new CarOffer
                        {
                            Model = model, Used = true, Wear = wear, Dents = (int)(r2 * 4), Km = 20_000 + (int)(r1 * 160_000),
                            Price = (int)Math.Round(value * (0.82 - 0.4 * wear) / 50) * 50, Key = key, Colour = (int)(r2 * PaintShop.BaseColourCount),
                        });
                    }
                    break;
                }
                case DealerKind.Showroom:
                    foreach (var e in CarLineup.All)
                        if (e.Price > 0 && Array.IndexOf(PremiumBrands, e.Brand) >= 0 && !e.Model.IsMotorcycle())
                            list.Add(new CarOffer { Model = e.Model, Price = e.Price });
                    break;
                case DealerKind.Bikes:
                    foreach (var e in CarLineup.All)
                        if (e.Price > 0 && e.Model.IsMotorcycle() && e.Model != CarMeet.RareCar) list.Add(new CarOffer { Model = e.Model, Price = e.Price });
                    break;
                case DealerKind.Aircraft:
                {
                    var ids = d.At == AnchorKind.Helipad ? new[] { VehicleID.Firefly, VehicleID.Aurelia } : new[] { VehicleID.Wren, VehicleID.Starling, VehicleID.Altair };
                    foreach (var id in ids) list.Add(new CarOffer { Model = id, Price = Round9Fleet.AircraftPrice(id) });
                    break;
                }
            }
            return list;
        }

        public static int Capacity(PlayerProgress p) => GarageRules.SlotsFor(p);

        public static int NextBayPrice(GarageState g) => g.ExtraBays >= MaxExtraBays ? 0 : BayPrices[g.ExtraBays];

        public enum Refusal { NotForSale, GarageFull, NotEnoughCredits, NeedsRep, AlreadyOwned, NoSuchCar, StarterCar, MaxBays }

        public static string Message(Refusal r, int amount = 0)
        {
            switch (r)
            {
                case Refusal.GarageFull: return "Your garage is full. Sell or trade in a car, or buy another bay.";
                case Refusal.NotEnoughCredits: return $"You're ¢{amount:N0} short.";
                case Refusal.NeedsRep: return $"Needs rep level {amount}.";
                case Refusal.AlreadyOwned: return "You already own one.";
                case Refusal.StarterCar: return "Your first car stays with you.";
                case Refusal.MaxBays: return "Your garage can't get any bigger.";
                default: return "That one isn't for sale.";
            }
        }

        public static int TradeValue(OwnedVehicle car) => (int)Math.Round(GarageRules.ResaleValue(car.Model) * TradeInBonus * (1 - 0.25 * WearOf(car)) / 10) * 10;

        static double WearOf(OwnedVehicle car)
        {
            double w = 0; int n = 0;
            if (car.Wear != null) foreach (CarPart part in Enum.GetValues(typeof(CarPart))) { w += car.Wear.Wear(part); n++; }
            return n > 0 ? w / n : 0;
        }

        /// <summary>Can the player buy this offer (optionally trading in `tradeSlot`)? `amount` = credits short or rep needed.</summary>
        public static Refusal? Check(PlayerProgress p, CarOffer o, int tradeSlot, out int amount)
        {
            amount = 0;
            var g = GarageState.Of(p);
            if (o == null) return Refusal.NotForSale;
            if (o.Model.IsAircraft())
            {
                foreach (var a in g.Aircraft) if (a.id == o.Model) return Refusal.AlreadyOwned;
            }
            else
            {
                bool trading = tradeSlot > 0 && tradeSlot < p.Garage.Count;
                if (tradeSlot == 0) return Refusal.StarterCar;
                if (!trading && p.Garage.Count >= Capacity(p)) return Refusal.GarageFull;
                if (!o.Used && CarLineup.Entry(o.Model) is CarEntry e && ProgressionRules.Level(p.ReputationXP) < e.RepLevel) { amount = e.RepLevel; return Refusal.NeedsRep; }
            }
            int credit = tradeSlot > 0 && tradeSlot < p.Garage.Count ? TradeValue(p.Garage[tradeSlot]) : 0;
            if (p.Credits + credit < o.Price) { amount = o.Price - p.Credits - credit; return Refusal.NotEnoughCredits; }
            return null;
        }

        public static JobQuote Quote(PlayerProgress p, CarOffer o, int tradeSlot)
        {
            int credit = tradeSlot > 0 && tradeSlot < p.Garage.Count ? TradeValue(p.Garage[tradeSlot]) : 0;
            var q = new JobQuote("Buy the " + o.Model.Spec().DisplayName, o.Price, p.Credits + credit);
            return q;
        }

        /// <summary>Buys a vehicle: cars and bikes go in the garage (used ones with their wear and dents), aircraft to the
        /// owner's list at `home` (an anchor id). With a trade-in the old car goes first. Returns the new garage slot
        /// (-1 for aircraft) or a refusal.</summary>
        public static Refusal? Buy(PlayerProgress p, CarOffer o, int tradeSlot, string home, out int slot, double now = 0)
        {
            slot = -1;
            if (Check(p, o, tradeSlot, out _) is Refusal r) return r;
            var g = GarageState.Of(p);
            if (tradeSlot > 0 && tradeSlot < p.Garage.Count && !o.Model.IsAircraft())
            {
                var old = p.Garage[tradeSlot];
                int credit = TradeValue(old);
                p.Garage.RemoveAt(tradeSlot);
                if (p.SelectedVehicle == tradeSlot) p.SelectedVehicle = 0; else if (p.SelectedVehicle > tradeSlot) p.SelectedVehicle -= 1;
                p.Credits += credit;
                p.Books.Record(credit, LedgerCategory.VehicleSale, $"Traded in the {old.Model.Spec().DisplayName}", now);
                g.CarsSold++;
                g.Bind(p.Garage);
            }
            p.Credits -= o.Price;
            p.Books.Record(-o.Price, LedgerCategory.Investments, $"Bought a {(o.Used ? "used " : "")}{o.Model.Spec().DisplayName}", now);
            p.Career.CarsBought += 1;
            g.CarsBought++;
            if (o.Model.IsAircraft())
            {
                g.Aircraft.Add((o.Model, home ?? ""));
                return null;
            }
            var car = new OwnedVehicle(o.Model) { Colour = o.Colour };
            if (o.Used)
            {
                car.Wear = new CarWear();
                foreach (CarPart part in Enum.GetValues(typeof(CarPart))) car.Wear.Parts[part.RawValue()] = Math.Min(1, o.Wear * (part == CarPart.Body ? 0.5 : 1));
                car.Wear.Dirt = 0.3;
                if (o.Dents > 0)
                {
                    car.Damage = new DamageState();
                    for (int i = 0; i < o.Dents; i++) car.Damage.AddImpact(i % 2 == 0 ? -0.8 : 0.8, 0.5, 1.6 - i * 0.9, 0.2, 2.2);
                    car.Damage.Broken = DamageState.Lamp.None;
                }
                if (o.Key != null) g.Sold.Add(o.Key);
            }
            p.Garage.Add(car);
            slot = p.Garage.Count - 1;
            p.SelectedVehicle = slot;
            g.Bind(p.Garage);
            return null;
        }

        /// <summary>Sell a car to a dealer outright (the starter can't go). Returns the credits paid or null.</summary>
        public static int? Sell(PlayerProgress p, int slot, double now = 0)
        {
            if (slot <= 0 || slot >= p.Garage.Count) return null;
            int? v = GarageRules.Sell(slot, p, now);
            if (v != null) { var g = GarageState.Of(p); g.CarsSold++; }
            return v;
        }

        public static Refusal? BuyBay(PlayerProgress p, double now = 0)
        {
            var g = GarageState.Of(p);
            if (g.ExtraBays >= MaxExtraBays) return Refusal.MaxBays;
            int price = BayPrices[g.ExtraBays];
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            p.Credits -= price;
            p.Books.Record(-price, LedgerCategory.Investments, "Another garage bay", now);
            g.ExtraBays++;
            return null;
        }
    }
}
