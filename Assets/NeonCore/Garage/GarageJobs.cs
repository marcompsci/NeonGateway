using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a garage job costs against what the player has, and cheaper ways to do it (the short-of-cash
    /// sheet shows all three; the store's top-up is only ever offered with it, never instead of it).</summary>
    public sealed class JobQuote
    {
        public string Job;
        public int Price;
        public int Have;
        public int Short => Math.Max(0, Price - Have);
        public bool Affordable => Have >= Price;
        /// <summary>Cheaper options the shop can do now (label, price), cheapest first.</summary>
        public readonly List<(string label, int price)> Cheaper = new List<(string, int)>();

        public JobQuote(string job, int price, int have) { Job = job; Price = Math.Max(0, price); Have = have; }
    }

    /// <summary>Round 10 repair shop: dents, hull and lamps (round 8's damage model), the mechanic's wear, a wash.
    /// Quick repair = hull + lamps (dents stay); full repair = everything (dents, lamps, hull, worn parts) plus a
    /// wash. Priced by how bad the damage is and what the car is worth. No pay-later: you pay up front or not at all.</summary>
    public static class RepairShop
    {
        public enum Kind { Wash, Quick, Full }

        public const int WashPrice = 40;
        public const int CallOut = 60, PerHullPoint = 140, PerLamp = 45, PerDentMetre = 900, PerWearUnit = 260;

        /// <summary>Repairs to an expensive car cost more (parts and paint): 0.8 ... 3.5.</summary>
        public static double ValueFactor(VehicleID id) => Math.Max(0.8, Math.Min(3.5, 0.75 + id.MarketValue() / 30000.0));

        static int Lamps(DamageState.Lamp l) { int n = 0; for (int b = (int)l; b != 0; b &= b - 1) n++; return n; }

        static double WearUnits(CarWear w)
        {
            if (w == null) return 0;
            double sum = 0;
            foreach (CarPart part in Enum.GetValues(typeof(CarPart))) sum += w.Wear(part);
            return sum;
        }

        public static bool NeedsRepair(OwnedVehicle car, Kind kind)
        {
            if (car == null) return false;
            var d = car.Damage;
            switch (kind)
            {
                case Kind.Wash: return (car.Wear?.Dirt ?? 0) > 0.02;
                case Kind.Quick: return d != null && (d.Hull > 0 || d.Broken != DamageState.Lamp.None);
                default: return (d != null && !d.IsClear) || WearUnits(car.Wear) > 0.05;
            }
        }

        /// <summary>0 when there's nothing to do. Rounded to tens.</summary>
        public static int Price(OwnedVehicle car, Kind kind)
        {
            if (!NeedsRepair(car, kind)) return 0;
            if (kind == Kind.Wash) return WashPrice;
            var d = car.Damage ?? new DamageState();
            double f = ValueFactor(car.Model);
            double raw = CallOut + d.Hull * PerHullPoint + Lamps(d.Broken) * PerLamp;
            if (kind == Kind.Full)
            {
                double depth = 0;
                foreach (var dent in d.Dents) depth += dent.Depth;
                raw += depth * PerDentMetre + WearUnits(car.Wear) * PerWearUnit;
            }
            return (int)Math.Round(raw * f / 10, MidpointRounding.AwayFromZero) * 10;
        }

        public static JobQuote Quote(PlayerProgress p, OwnedVehicle car, Kind kind)
        {
            var q = new JobQuote(Label(kind) + " - " + car.Model.Spec().DisplayName, Price(car, kind), p.Credits);
            if (kind == Kind.Full && NeedsRepair(car, Kind.Quick)) q.Cheaper.Add((Label(Kind.Quick) + ": hull and lamps, dents stay", Price(car, Kind.Quick)));
            if (kind != Kind.Wash && NeedsRepair(car, Kind.Wash)) q.Cheaper.Add((Label(Kind.Wash), WashPrice));
            q.Cheaper.Sort((a, b) => a.price.CompareTo(b.price));
            return q;
        }

        public static string Label(Kind k) => k == Kind.Wash ? "Wash" : k == Kind.Quick ? "Quick repair" : "Full repair";

        public enum Refusal { NoSuchCar, NothingToDo, NotEnoughCredits }

        public static Refusal? Do(PlayerProgress p, OwnedVehicle car, Kind kind, double now = 0)
        {
            if (car == null) return Refusal.NoSuchCar;
            if (!NeedsRepair(car, kind)) return Refusal.NothingToDo;
            int price = Price(car, kind);
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            p.Credits -= price;
            p.Books.Record(-price, kind == Kind.Wash ? LedgerCategory.Lifestyle : LedgerCategory.Upgrades, $"{Label(kind)} on the {car.Model.Spec().DisplayName}", now);
            switch (kind)
            {
                case Kind.Wash:
                    if (car.Wear != null) car.Wear.Dirt = 0;
                    break;
                case Kind.Quick:
                    car.Damage.Hull = 0;
                    car.Damage.Broken = DamageState.Lamp.None;
                    if (car.Damage.IsClear) car.Damage = null;
                    p.Career.Repairs += 1;
                    break;
                default:
                    car.Damage = null;
                    if (car.Wear != null) car.Wear = null;   // every part like new, and washed
                    p.Career.Repairs += 1;
                    break;
            }
            return null;
        }
    }

    /// <summary>Round 10 body and paint shop: prices a change of look (only what changed is charged) and applies it,
    /// keeping the classic paint fields (OwnedVehicle.Colour/Finish/Rims) in step so the car meet and older views agree.</summary>
    public static class BodyShop
    {
        public static int Price(VehicleID id, CarLook from, CarLook to)
        {
            int p = 0;
            if (to.Paint != from.Paint || to.Primary != from.Primary) p += BodyCatalog.PaintPrice(to.Paint);
            if (to.Tone != from.Tone || (to.Tone != TwoTone.None && to.Secondary != from.Secondary)) p += to.Tone == TwoTone.None ? 0 : BodyCatalog.TwoTonePrice;
            if (to.Wrap != from.Wrap) p += to.Wrap == Livery.None ? 0 : BodyCatalog.WrapPrice;
            else if (to.Wrap != Livery.None && to.WrapColour != from.WrapColour) p += BodyCatalog.WrapColourPrice;
            if (to.Decal != from.Decal || to.DecalColour != from.DecalColour || to.DecalNumber != from.DecalNumber) p += to.Decal == Decal.None ? 0 : BodyCatalog.DecalPrice;
            if (to.Calipers != from.Calipers) p += BodyCatalog.CaliperPrice;
            if (to.RimColour != from.RimColour) p += BodyCatalog.RimColourPrice;
            if (to.RimDesign != from.RimDesign) p += to.RimDesign == 0 ? 0 : BodyCatalog.RimDesignPrice;
            if (to.RimSize != from.RimSize) p += BodyCatalog.RimSizePrice;
            if (to.RimOffset != from.RimOffset) p += BodyCatalog.RimOffsetPrice;
            p += Kit(from.FrontBumper, to.FrontBumper, BodyCatalog.BumperStep) + Kit(from.SideSkirts, to.SideSkirts, BodyCatalog.SkirtStep)
               + Kit(from.Spoiler, to.Spoiler, BodyCatalog.SpoilerStep) + Kit(from.Hood, to.Hood, BodyCatalog.HoodStep) + Kit(from.Diffuser, to.Diffuser, BodyCatalog.DiffuserStep);
            if (to.WindowTint != from.WindowTint) p += BodyCatalog.TintPrice;
            if (to.LampTint != from.LampTint) p += BodyCatalog.LampTintPrice;
            if (to.Underglow != from.Underglow) p += to.Underglow < 0 ? 0 : BodyCatalog.UnderglowPrice;
            if ((to.Plate ?? "") != (from.Plate ?? "")) p += BodyCatalog.PlatePrice;
            if (to.ExhaustTip != from.ExhaustTip) p += to.ExhaustTip == 0 ? 0 : BodyCatalog.ExhaustPrice;
            // Supercar panels cost a little more to paint and fit.
            double f = Math.Max(1.0, Math.Min(2.0, 0.9 + id.MarketValue() / 100000.0));
            return (int)Math.Round(p * f / 10, MidpointRounding.AwayFromZero) * 10;
        }

        static int Kit(int from, int to, int step) => from == to ? 0 : BodyCatalog.KitPrice(to, step);

        public enum Refusal { NoSuchCar, NoChange, Locked, NotEnoughCredits }

        /// <summary>A locked colour (a meet or event paint not earned yet) anywhere in the new look.</summary>
        public static bool Locked(CarLook to, PlayerProgress p) =>
            !BodyCatalog.Unlocked(to.Primary, p) || to.Tone != TwoTone.None && !BodyCatalog.Unlocked(to.Secondary, p)
            || to.Wrap != Livery.None && !BodyCatalog.Unlocked(to.WrapColour, p);

        public static JobQuote Quote(PlayerProgress p, OwnedVehicle car, CarLook from, CarLook to)
        {
            var q = new JobQuote("Body shop - " + car.Model.Spec().DisplayName, Price(car.Model, from, to), p.Credits);
            // Cheaper: the paint alone, or everything but the paint.
            var paintOnly = from.Clone(); paintOnly.Paint = to.Paint; paintOnly.Primary = to.Primary;
            int po = Price(car.Model, from, paintOnly);
            if (po > 0 && po < q.Price) q.Cheaper.Add(("Just the paint", po));
            var noPaint = to.Clone(); noPaint.Paint = from.Paint; noPaint.Primary = from.Primary;
            int np = Price(car.Model, from, noPaint);
            if (np > 0 && np < q.Price) q.Cheaper.Add(("Everything but the paint", np));
            q.Cheaper.Sort((a, b) => a.price.CompareTo(b.price));
            return q;
        }

        public static Refusal? Apply(PlayerProgress p, OwnedVehicle car, CarBuild b, CarLook to, double now = 0)
        {
            if (car == null || b == null || to == null) return Refusal.NoSuchCar;
            to = to.Clone(); to.Clamp();
            if (to.Equals(b.Look)) return Refusal.NoChange;
            if (Locked(to, p)) return Refusal.Locked;
            int price = Price(car.Model, b.Look, to);
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            if (price > 0)
            {
                p.Credits -= price;
                p.Books.Record(-price, LedgerCategory.Paint, $"Body shop work on the {car.Model.Spec().DisplayName}", now);
            }
            b.Look = to;
            Sync(car, to);
            return null;
        }

        /// <summary>The classic fields follow the new look (colour and finish for the car meet, rims for the old views).</summary>
        public static void Sync(OwnedVehicle car, CarLook k)
        {
            if (k.Primary >= 0 && k.Primary < PaintShop.Colours.Count) car.Colour = k.Primary;
            car.Finish = k.Paint == PaintType.Matte || k.Paint == PaintType.Satin ? PaintFinish.Matte
                : k.Paint == PaintType.Gloss ? PaintFinish.Gloss : PaintFinish.Metallic;
            car.Rims = k.RimDesign == 0 && k.RimColour == 0 ? (RimSetup?)null : new RimSetup(BodyCatalog.StyleOf(k.RimDesign), k.RimColour);
        }
    }
}
