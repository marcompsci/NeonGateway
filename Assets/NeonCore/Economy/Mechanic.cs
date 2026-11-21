using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>The mechanic's words for each part (Swift `CarPart.name`, `howItWorks`, `whyFix`, `fullCost`).</summary>
    public static class CarPartInfo
    {
        public static readonly CarPart[] AllCases = { CarPart.Oil, CarPart.Tires, CarPart.Brakes, CarPart.Engine, CarPart.Suspension, CarPart.Body };

        public static string Name(this CarPart p)
        {
            switch (p)
            {
                case CarPart.Oil: return "Engine oil";
                case CarPart.Tires: return "Tyres";
                case CarPart.Brakes: return "Brakes";
                case CarPart.Engine: return "Engine";
                case CarPart.Suspension: return "Suspension";
                default: return "Body panels";
            }
        }

        public static string HowItWorks(this CarPart p)
        {
            switch (p)
            {
                case CarPart.Oil: return "Oil coats every moving metal part inside the engine so they slide instead of grinding. Heat breaks it down, so it gets thin and dirty over time.";
                case CarPart.Tires: return "Tyres are the only part of the car touching the road. The tread pushes water away and the rubber grips; as it wears, grip goes, especially in turns and rain.";
                case CarPart.Brakes: return "Pressing the pedal squeezes pads against discs on each wheel. Friction turns your speed into heat. Pads wear thin with every stop.";
                case CarPart.Engine: return "Fuel and air burn in the cylinders, pushing pistons that turn the crankshaft and, through the gearbox, the wheels. Spark plugs and filters keep it breathing.";
                case CarPart.Suspension: return "Springs hold the car up and shocks stop it bouncing, so the tyres stay pressed to the road over bumps and through corners.";
                default: return "Panels and the frame keep the shape of the car and protect you. Dents and bent frames make it weaker in the next crash.";
            }
        }

        public static string WhyFix(this CarPart p)
        {
            switch (p)
            {
                case CarPart.Oil: return "Old oil lets parts rub, which wears the engine out fast and cuts power. An oil change is the cheapest way to save an engine.";
                case CarPart.Tires: return "Bald tyres slide wide in corners and take longer to stop. New tyres bring the grip back.";
                case CarPart.Brakes: return "Worn pads mean longer stops, and grinding metal damages the discs too, which costs more.";
                case CarPart.Engine: return "A tired engine pulls slower and tops out lower. A tune-up restores power.";
                case CarPart.Suspension: return "Worn shocks make the car wallow and bounce; it steers lazily and grips less.";
                default: return "A battered body can't take as many hits before the car is wrecked. Panel work makes it strong again.";
            }
        }

        /// <summary>Credits to bring the part back to new, per point of wear (0...1).</summary>
        public static int FullCost(this CarPart p)
        {
            switch (p)
            {
                case CarPart.Oil: return 120;
                case CarPart.Tires: return 600;
                case CarPart.Brakes: return 450;
                case CarPart.Engine: return 1_400;
                case CarPart.Suspension: return 900;
                default: return 800;
            }
        }
    }

    /// <summary>A shop the mechanic sends you to (Swift `ShopTip`; every name is invented for the game).</summary>
    public readonly struct ShopTip
    {
        public enum Kind { Collision, Paint, Wheels, Performance }
        public readonly string Name, Place, Pitch;
        public readonly Kind Type;
        public ShopTip(string name, string place, Kind kind, string pitch) { Name = name; Place = place; Type = kind; Pitch = pitch; }
    }

    /// <summary>
    /// Port of Swift Content/Mechanic.swift: Dex checks the car, explains every part, quotes fixes and says where to
    /// take it. The "Ask Dex" answers are the Swift offline keyword answers (the on-device language model isn't used).
    /// </summary>
    public static class Mechanic
    {
        public const string Name = "Dex";

        public static readonly IReadOnlyList<ShopTip> Shops = new[]
        {
            new ShopTip("Aurora Body Shop", "Port Aurora · the docks garage", ShopTip.Kind.Paint,
                "Colour and finish for any car you own. Right here in the garage."),
            new ShopTip("Cinder Flats Collision Center", "Solara · Cinder Flats", ShopTip.Kind.Collision,
                "Frame straightening and panel work. They've rebuilt rigs that rolled on the Interstate."),
            new ShopTip("Chrome & Candy Customs", "Solara · Mesa Rojo", ShopTip.Kind.Paint,
                "Candy and pearl paint, pinstriping by hand. The place for a classic."),
            new ShopTip("Starline Wrap Lab", "Solara · Starline Hills", ShopTip.Kind.Paint,
                "Vinyl wraps in a day: matte, satin, colour-shift. No paint booth wait."),
            new ShopTip("Redwood Wheel & Tire", "Solara · Redwood Hollow", ShopTip.Kind.Wheels,
                "Rims, tyres and alignment. They'll balance a deep dish so it doesn't shake at speed."),
            new ShopTip("Steamvale Tune Works", "Solara · Steamvale", ShopTip.Kind.Performance,
                "Engine tune-ups and dyno runs. Bring a tired V8 and leave with a loud one."),
        };

        public readonly struct Item
        {
            public readonly CarPart Part;
            /// <summary>0 = new, 1 = shot.</summary>
            public readonly double Wear;
            public readonly int Cost;
            public Item(CarPart part, double wear, int cost) { Part = part; Wear = wear; Cost = cost; }
            public string Condition => Wear < 0.2 ? "Good" : Wear < 0.5 ? "Worn" : Wear < 0.8 ? "Needs work" : "Fix now";
            public bool NeedsWork => Wear >= 0.5;
        }

        /// <summary>Every part, worst first (a stable sort, like Swift's for equal wear).</summary>
        public static List<Item> Report(OwnedVehicle car)
        {
            var wear = car.Wear ?? new CarWear();
            return CarPartInfo.AllCases
                .Select(part =>
                {
                    double w = wear.Wear(part);
                    return new Item(part, w, (int)Math.Round(part.FullCost() * w / 10, MidpointRounding.AwayFromZero) * 10);
                })
                .OrderByDescending(i => i.Wear)
                .ToList();
        }

        public static string Greeting(OwnedVehicle car)
        {
            string name = car.Model.Spec().DisplayName;
            var items = Report(car);
            var worst = items[0];
            if (worst.Wear < 0.2)
                return $"The {name} is in great shape. Keep changing the oil and she'll run forever. Ask me anything about how cars work.";
            if (worst.NeedsWork)
                return $"Your {worst.Part.Name().ToLowerInvariant()} on the {name} needs work. {worst.Part.WhyFix()} I can do it for {worst.Cost} cr.";
            return $"The {name} is fine, but the {worst.Part.Name().ToLowerInvariant()} is getting worn. No rush, but don't leave it too long.";
        }

        public static List<ShopTip> Recommendations(OwnedVehicle car)
        {
            var wear = car.Wear ?? new CarWear();
            var kinds = new List<ShopTip.Kind>();
            if (wear.Wear(CarPart.Body) >= 0.3) kinds.Add(ShopTip.Kind.Collision);
            if (wear.Wear(CarPart.Tires) >= 0.4 || wear.Wear(CarPart.Suspension) >= 0.4) kinds.Add(ShopTip.Kind.Wheels);
            if (wear.Wear(CarPart.Engine) >= 0.4) kinds.Add(ShopTip.Kind.Performance);
            kinds.Add(ShopTip.Kind.Paint);
            var outList = new List<ShopTip>();
            foreach (var k in kinds) outList.AddRange(Shops.Where(s => s.Type == k));
            return outList.Take(4).ToList();
        }

        /// <summary>Fixes one part for its quoted price. Returns the credits paid, or null (nothing to fix, no cash).</summary>
        public static int? Fix(CarPart part, int slot, PlayerProgress p, double now = 0)
        {
            if (slot < 0 || slot >= p.Garage.Count) return null;
            var car = p.Garage[slot];
            var item = Report(car).First(i => i.Part == part);
            if (item.Cost <= 0 || p.Credits < item.Cost) return null;
            p.Credits -= item.Cost;
            p.Books.Record(-item.Cost, LedgerCategory.Upgrades, $"Mechanic: {part.Name()} on the {car.Model.Spec().DisplayName}", now);
            var wear = car.Wear ?? new CarWear();
            wear.Fix(part);
            car.Wear = wear.Parts.Count == 0 ? null : wear;
            p.Career.Repairs += 1;
            return item.Cost;
        }

        public static readonly string[] Suggestions =
            { "What needs fixing?", "How do brakes work?", "Why change the oil?", "Where should I get it painted?", "How do tyres grip?", "Where for bodywork?" };

        static string Normalise(string s)
        {
            var chars = (s ?? "").ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray();
            return " " + string.Join(" ", new string(chars).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) + " ";
        }

        /// <summary>Dex's offline answers (the Swift fallback when there's no on-device model).</summary>
        public static string Answer(string question, OwnedVehicle car)
        {
            var q = Normalise(question);
            bool Has(string w) => q.Contains(w);
            if (Has("fix") || Has("wrong") || Has("repair") || Has("check") || Has("service")) return Greeting(car);
            if (Has("paint") || Has("wrap") || Has("color") || Has("colour"))
                return "For paint: " + string.Join(" ", Shops.Where(s => s.Type == ShopTip.Kind.Paint).Select(s => $"{s.Name} ({s.Place}): {s.Pitch}"));
            if (Has("body") || Has("dent") || Has("crash") || Has("collision"))
            {
                var s = Shops.First(x => x.Type == ShopTip.Kind.Collision);
                return $"For bodywork go to {s.Name} in {s.Place}. {s.Pitch} I can also do panels here: {Report(car).First(i => i.Part == CarPart.Body).Cost} cr right now.";
            }
            if (Has("rim") || Has("wheel"))
            {
                var s = Shops.First(x => x.Type == ShopTip.Kind.Wheels);
                return $"Rims are in the Wheels part of the garage. For tyres and alignment on the road, {s.Name} in {s.Place} is the best.";
            }
            foreach (var part in CarPartInfo.AllCases)
            {
                var raw = part.RawValue();
                var words = new List<string> { raw, part.Name().ToLowerInvariant(), raw.Substring(0, raw.Length - 1) };
                if (part == CarPart.Tires) words.AddRange(new[] { "tire", "tyre", "grip" });
                if (part == CarPart.Oil) words.Add("oil change");
                if (words.Any(w => q.Contains(w))) return part.HowItWorks() + " " + part.WhyFix();
            }
            return "I only know cars and the garage. Ask me about oil, tyres, brakes, the engine, suspension or bodywork, or what your car needs.";
        }
    }
}
