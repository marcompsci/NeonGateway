using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 9 hooks the other systems fill in (none of them required): the vehicles work's car values and exotic
    /// models, and the combat work's rare-weapon grant. Until they're set, loot falls back to the existing cars.
    /// </summary>
    public static class LootHooks
    {
        /// <summary>A car's value (the vehicles work's models); null or ≤ 0 = use the fallback.</summary>
        public static Func<VehicleID, int> CarValue;
        /// <summary>The expensive cars mansions and warehouses keep (the vehicles work's exotics); null = fallback list.</summary>
        public static IReadOnlyList<VehicleID> Exotics;
        /// <summary>Hands the player a rare weapon from a safe (combat). Returns its name, or null if it couldn't.</summary>
        public static Func<PlayerProgress, ulong, string> RareWeapon;
    }

    /// <summary>Phase 25: stolen supercars - value, the chop price and the "papers &amp; plates" price to keep one.</summary>
    public static class CarDeals
    {
        /// <summary>Until the vehicles work adds its exotics: the rarest cars in the lineup.</summary>
        public static readonly VehicleID[] FallbackExotics = { VehicleID.RazorNoir, VehicleID.Ombra, VehicleID.Razor, VehicleID.Stormhawk, VehicleID.Seabreeze, VehicleID.KestrelMidnight };

        public static IReadOnlyList<VehicleID> Exotics => LootHooks.Exotics != null && LootHooks.Exotics.Count > 0 ? LootHooks.Exotics : FallbackExotics;

        /// <summary>A car's value: the vehicles work's number if it has one, else the dealer price, with collector values for
        /// the three legends (priceless at the dealer: they're earned, not sold).</summary>
        public static int ValueOf(VehicleID m)
        {
            int hooked = LootHooks.CarValue?.Invoke(m) ?? 0;
            if (hooked > 0) return hooked;
            switch (m)
            {
                case VehicleID.Stormhawk: return 65_000;
                case VehicleID.Seabreeze: return 58_000;
                case VehicleID.Ombra: return 92_000;
            }
            return Math.Max(m.MarketValue(), 1_000);
        }

        public const int SellMinPct = 35, SellMaxPct = 50, KeepMinPct = 55, KeepMaxPct = 70;

        public readonly struct Quote
        {
            public readonly int Value, SellPct, KeepPct, Sell, Keep;
            public Quote(int value, int sellPct, int keepPct)
            {
                Value = value; SellPct = sellPct; KeepPct = keepPct;
                Sell = value * sellPct / 100;
                Keep = value * keepPct / 100;
            }
            /// <summary>How much more keeping costs than the chop shop would pay: the real price of keeping it.</summary>
            public int Gap => Keep - Sell;
        }

        /// <summary>The two numbers side by side. Shares vary by car and where it came from (35-50% to sell, 55-70% to
        /// keep), so keeping always costs more than selling pays; integer maths, exactly reproducible.</summary>
        public static Quote QuoteFor(ulong seed, VehicleID m, string source)
        {
            var rng = new SplitMix64(Safes.Mix(seed, "car." + m + "." + source, 0));
            int sell = SellMinPct + (int)(rng.Next() % (ulong)(SellMaxPct - SellMinPct + 1));
            int keep = KeepMinPct + (int)(rng.Next() % (ulong)(KeepMaxPct - KeepMinPct + 1));
            return new Quote(ValueOf(m), sell, keep);
        }

        public enum Refusal { NothingDelivered, NotEnoughCredits, GarageFull }

        /// <summary>Pays papers &amp; plates and adds the delivered car to the garage.</summary>
        public static Refusal? Keep(PlayerProgress p, LootState s, double now = 0)
        {
            if (!(s.CarriedCar is StolenCar car)) return Refusal.NothingDelivered;
            var q = QuoteFor(s.Seed, car.Model, car.Source);
            if (p.Garage.Count >= GarageRules.SlotsFor(p)) return Refusal.GarageFull;
            if (p.Credits < q.Keep) return Refusal.NotEnoughCredits;
            p.Credits -= q.Keep;
            p.Books.Record(-q.Keep, LedgerCategory.Investments, $"Papers & plates: {car.Model.Spec().DisplayName}", now);
            p.Garage.Add(new OwnedVehicle(car.Model));
            s.CarriedCar = null;
            s.CarsKept++;
            return null;
        }

        /// <summary>Sells the delivered car to the chop shop. Returns what it paid (null = nothing delivered).</summary>
        public static int? Sell(PlayerProgress p, LootState s, double now = 0)
        {
            if (!(s.CarriedCar is StolenCar car)) return null;
            var q = QuoteFor(s.Seed, car.Model, car.Source);
            p.Earn(q.Sell, LedgerCategory.VehicleSale, $"Chop shop: {car.Model.Spec().DisplayName}", now);
            s.CarriedCar = null;
            s.CarsChopped++;
            return q.Sell;
        }

        /// <summary>Selling one of your own cars to afford keeping this one (the garage's usual resale price).</summary>
        public static int? SellOwned(PlayerProgress p, int slot, double now = 0) => GarageRules.Sell(slot, p, now);

        /// <summary>Cash still needed to keep it (0 = can afford).</summary>
        public static int Shortfall(PlayerProgress p, LootState s) =>
            s.CarriedCar is StolenCar car ? Math.Max(0, QuoteFor(s.Seed, car.Model, car.Source).Keep - p.Credits) : 0;
    }

    // MARK: Phase 26: junkyards, wrecks and rebuilds

    public enum RebuildStage { Frame, Engine, Body, Paint, Done }

    public sealed class RebuildProject
    {
        public string Id;
        public VehicleID Model;
        public RebuildStage Stage;
        /// <summary>Play time the current stage's work started (-1 = waiting for its parts).</summary>
        public double StartedAt = -1;
        /// <summary>What it's cost so far (wreck + parts): the profit line.</summary>
        public int Spent;
        /// <summary>Towed home yet (a wreck still at the yard can't be worked on).</summary>
        public bool AtHome;

        public RebuildProject Clone() => (RebuildProject)MemberwiseClone();
        public bool Working => Stage != RebuildStage.Done && StartedAt >= 0;

        public Dictionary<string, object> Encode() => new Dictionary<string, object>
        {
            ["id"] = Id, ["m"] = Model.ToString(), ["s"] = (long)Stage, ["t"] = StartedAt, ["spent"] = (long)Spent, ["home"] = AtHome,
        };

        public static RebuildProject Decode(object o)
        {
            if (!(o is Dictionary<string, object> d) || !Enum.TryParse<VehicleID>(d.Str("m", ""), out var m)) return null;
            int st = Math.Max(0, Math.Min((int)RebuildStage.Done, d.Int("s")));
            double t = d.Double("t", -1);
            return new RebuildProject { Id = d.Str("id", "rebuild." + m), Model = m, Stage = (RebuildStage)st, StartedAt = double.IsNaN(t) ? -1 : t, Spent = Math.Max(0, d.Int("spent")), AtHome = d.Bool("home") };
        }
    }

    public readonly struct WreckOffer
    {
        public readonly string Id;
        public readonly VehicleID Model;
        public readonly int Price;
        public readonly int RebuiltValue;
        public readonly int YardIndex;
        public WreckOffer(string id, VehicleID model, int price, int rebuilt, int yard) { Id = id; Model = model; Price = price; RebuiltValue = rebuilt; YardIndex = yard; }
    }

    public static class Junkyards
    {
        /// <summary>Wreck price, then each stage's parts, as shares of the car's value; a finished rebuild sells at
        /// <see cref="RebuiltShare"/>. 0.15 + 0.46 = 0.61 spent, 0.92 back: about half again on the money, if you wait.</summary>
        public const double WreckShare = 0.15, RebuiltShare = 0.92;
        public static readonly double[] PartsShare = { 0.10, 0.18, 0.12, 0.06 };
        /// <summary>Play seconds of garage work per stage (frame, engine, body, paint).</summary>
        public static readonly double[] StageSeconds = { 180, 300, 240, 120 };
        /// <summary>Ordering parts by phone instead of picking them up at a yard costs this much more.</summary>
        public const double DeliveryMarkup = 1.25;
        public const int MaxProjects = 3;
        public const int WrecksPerYard = 3;

        static readonly VehicleID[] WreckModels = { VehicleID.Dorado, VehicleID.Kestrel, VehicleID.Summit, VehicleID.Bruiser, VehicleID.Solace, VehicleID.Arc, VehicleID.Razor, VehicleID.Stormhawk, VehicleID.Seabreeze };

        public static string StageName(RebuildStage s) => s switch
        {
            RebuildStage.Frame => "Frame",
            RebuildStage.Engine => "Engine",
            RebuildStage.Body => "Body",
            RebuildStage.Paint => "Paint",
            _ => "Done",
        };

        public static string PartsName(RebuildStage s) => s switch
        {
            RebuildStage.Frame => "Frame straightening kit",
            RebuildStage.Engine => "Rebuilt engine and gearbox",
            RebuildStage.Body => "Body panels and glass",
            RebuildStage.Paint => "Primer and paint",
            _ => "",
        };

        public static int RebuiltValue(VehicleID m) => (int)Math.Round(CarDeals.ValueOf(m) * RebuiltShare, MidpointRounding.AwayFromZero);
        public static int WreckPrice(VehicleID m) => (int)Math.Round(CarDeals.ValueOf(m) * WreckShare, MidpointRounding.AwayFromZero);
        public static int PartsCost(VehicleID m, RebuildStage s, bool delivered = false)
        {
            if (s == RebuildStage.Done) return 0;
            double c = CarDeals.ValueOf(m) * PartsShare[(int)s] * (delivered ? DeliveryMarkup : 1);
            return (int)Math.Round(c, MidpointRounding.AwayFromZero);
        }

        /// <summary>A yard's wrecks this week (same for everyone in the save; a new lot every 7 city days).</summary>
        public static List<WreckOffer> Wrecks(LootState s, int yard, int week, List<WreckOffer> into = null)
        {
            into ??= new List<WreckOffer>();
            into.Clear();
            var rng = new SplitMix64(Safes.Mix(s.Seed, "yard." + yard, week));
            for (int i = 0; i < WrecksPerYard; i++)
            {
                var m = WreckModels[(int)(rng.Next() % (ulong)WreckModels.Length)];
                into.Add(new WreckOffer($"wreck.{yard}.{week}.{i}", m, WreckPrice(m), RebuiltValue(m), yard));
            }
            return into;
        }

        public enum Refusal { NotEnoughCredits, TooManyProjects, AlreadyBought, NotHome, Busy, Finished, NotFinished, GarageFull }

        public static bool Bought(LootState s, string wreckId)
        {
            foreach (var r in s.Rebuilds) if (r.Id == wreckId) return true;
            return false;
        }

        /// <summary>Buys a wreck (it waits at the yard for a tow).</summary>
        public static Refusal? Buy(PlayerProgress p, LootState s, WreckOffer w, double now = 0)
        {
            if (Bought(s, w.Id)) return Refusal.AlreadyBought;
            if (s.Rebuilds.Count >= MaxProjects) return Refusal.TooManyProjects;
            if (p.Credits < w.Price) return Refusal.NotEnoughCredits;
            p.Credits -= w.Price;
            p.Books.Record(-w.Price, LedgerCategory.Investments, $"Wreck: {w.Model.Spec().DisplayName}", now);
            s.Rebuilds.Add(new RebuildProject { Id = w.Id, Model = w.Model, Stage = RebuildStage.Frame, Spent = w.Price });
            return null;
        }

        /// <summary>The tow got it home: work can start.</summary>
        public static bool Delivered(LootState s, string id)
        {
            foreach (var r in s.Rebuilds) if (r.Id == id && !r.AtHome) { r.AtHome = true; return true; }
            return false;
        }

        /// <summary>Pays for the current stage's parts and starts the work.</summary>
        public static Refusal? StartStage(PlayerProgress p, RebuildProject r, double now, bool delivered = false)
        {
            if (r.Stage == RebuildStage.Done) return Refusal.Finished;
            if (!r.AtHome) return Refusal.NotHome;
            if (r.Working) return Refusal.Busy;
            int cost = PartsCost(r.Model, r.Stage, delivered);
            if (p.Credits < cost) return Refusal.NotEnoughCredits;
            p.Credits -= cost;
            p.Books.Record(-cost, LedgerCategory.Mods, $"{PartsName(r.Stage)} for the {r.Model.Spec().DisplayName}", now);
            r.Spent += cost;
            r.StartedAt = now;
            return null;
        }

        /// <summary>Seconds of work left on the current stage (0 when done or not started).</summary>
        public static double Left(RebuildProject r, double now) => r.Working ? Math.Max(0, StageSeconds[(int)r.Stage] - (now - r.StartedAt)) : 0;

        /// <summary>Moves finished stages on. Returns how many stages finished.</summary>
        public static int Step(LootState s, double now)
        {
            int n = 0;
            foreach (var r in s.Rebuilds)
            {
                if (!r.Working || now - r.StartedAt < StageSeconds[(int)r.Stage]) continue;
                r.Stage++;
                r.StartedAt = -1;
                n++;
                if (r.Stage == RebuildStage.Done) s.Rebuilt++;
            }
            return n;
        }

        public static int Profit(RebuildProject r) => RebuiltValue(r.Model) - r.Spent;

        public static Refusal? SellFinished(PlayerProgress p, LootState s, RebuildProject r, double now = 0)
        {
            if (r.Stage != RebuildStage.Done) return Refusal.NotFinished;
            int v = RebuiltValue(r.Model);
            p.Earn(v, LedgerCategory.VehicleSale, $"Sold the rebuilt {r.Model.Spec().DisplayName}", now);
            s.Rebuilds.Remove(r);
            return null;
        }

        public static Refusal? KeepFinished(PlayerProgress p, LootState s, RebuildProject r)
        {
            if (r.Stage != RebuildStage.Done) return Refusal.NotFinished;
            if (p.Garage.Count >= GarageRules.SlotsFor(p)) return Refusal.GarageFull;
            p.Garage.Add(new OwnedVehicle(r.Model));
            s.Rebuilds.Remove(r);
            return null;
        }
    }

    /// <summary>Phase 26: the police impound lot - your own seized cars wait there for a fee; the lot can be robbed.</summary>
    public static class Impound
    {
        public enum Entry { CutFence, Smash }
        /// <summary>Heat when the raid is noticed: cutting the fence is quieter (four stars), smashing the gate is five.</summary>
        public static double RaidHeat(Entry e) => e == Entry.Smash ? 92 : 72;
        /// <summary>Seconds before a fence-cutter is noticed (the gate is noticed at once).</summary>
        public static double NoticeDelay(Entry e) => e == Entry.Smash ? 0 : 6;
        public const int MinFee = 500;
        public const int LotCars = 4;

        public static int ReleaseFee(VehicleID m) => Math.Max(MinFee, CarDeals.ValueOf(m) / 10 / 50 * 50);

        /// <summary>Busted in one of your own cars: it goes to the impound (the starter Vesper in slot 0 is towed home instead).</summary>
        public static bool Seize(PlayerProgress p, LootState s, int slot)
        {
            if (slot <= 0 || slot >= p.Garage.Count) return false;
            var car = p.Garage[slot];
            s.Impounded.Add(new ImpoundedCar { Model = car.Model, Colour = car.Colour, Finish = car.Finish, Fee = ReleaseFee(car.Model) });
            p.Garage.RemoveAt(slot);
            if (p.SelectedVehicle == slot) p.SelectedVehicle = 0;
            else if (p.SelectedVehicle > slot) p.SelectedVehicle--;
            if (p.SelectedVehicle >= p.Garage.Count) p.SelectedVehicle = 0;
            return true;
        }

        public enum Refusal { Nothing, NotEnoughCredits, GarageFull }

        public static Refusal? Release(PlayerProgress p, LootState s, int index, double now = 0)
        {
            if (index < 0 || index >= s.Impounded.Count) return Refusal.Nothing;
            var c = s.Impounded[index];
            if (p.Garage.Count >= GarageRules.SlotsFor(p)) return Refusal.GarageFull;
            if (p.Credits < c.Fee) return Refusal.NotEnoughCredits;
            p.Credits -= c.Fee;
            p.Books.Record(-c.Fee, LedgerCategory.Fines, $"Impound release: {c.Model.Spec().DisplayName}", now);
            p.Garage.Add(new OwnedVehicle(c.Model) { Colour = c.Colour, Finish = c.Finish });
            s.Impounded.RemoveAt(index);
            s.CarsReleased++;
            return null;
        }

        /// <summary>The seized cars on the lot this week (two of them exotics).</summary>
        public static List<VehicleID> Lot(LootState s, int week, List<VehicleID> into = null)
        {
            into ??= new List<VehicleID>();
            into.Clear();
            var rng = new SplitMix64(Safes.Mix(s.Seed, "impound", week));
            var ex = CarDeals.Exotics;
            VehicleID[] plain = { VehicleID.Dorado, VehicleID.Kestrel, VehicleID.Bruiser, VehicleID.Summit, VehicleID.Solace, VehicleID.Arc };
            for (int i = 0; i < LotCars; i++)
                into.Add(i < 2 ? ex[(int)(rng.Next() % (ulong)ex.Count)] : plain[(int)(rng.Next() % (ulong)plain.Length)]);
            return into;
        }
    }
}
