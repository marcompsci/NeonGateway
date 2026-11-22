using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum Renovation { Paint, Landscaping, Roof, Kitchen, LuxuryKitchen }

    /// <summary>A house in the pool that comes up for sale (an invented address in one of the residential neighbourhoods).</summary>
    public readonly struct FlipListing
    {
        public readonly string Id, Address, Neighbourhood, Blurb;
        public readonly ZoneID Door;
        /// <summary>What it sells for done up nicely, in a normal market (the "after-repair value").</summary>
        public readonly int Value;
        /// <summary>The most buyers in this neighbourhood will pay for this kind of house, as a share of `Value`.</summary>
        public readonly double CeilingShare;

        public FlipListing(string id, string address, string hood, ZoneID door, int value, double ceiling, string blurb)
        {
            Id = id; Address = address; Neighbourhood = hood; Door = door; Value = value; CeilingShare = ceiling; Blurb = blurb;
        }

        public int Ceiling => (int)Math.Round(Value * CeilingShare, MidpointRounding.AwayFromZero);
    }

    /// <summary>A listing on the market this week: the house, its state and the asking price.</summary>
    public readonly struct FlipOffer
    {
        public readonly FlipListing House;
        public readonly double Condition;
        public readonly bool BadRoof;
        public readonly int Asking;
        public readonly int Week;
        public FlipOffer(FlipListing house, double condition, bool badRoof, int asking, int week) { House = house; Condition = condition; BadRoof = badRoof; Asking = asking; Week = week; }
        public string Key => Week + "." + House.Id;
    }

    /// <summary>The numbers on a flip if it sold now.</summary>
    public struct FlipQuote
    {
        public int SalePrice, SellingCosts, BoughtFor, RenoSpent, Holding;
        /// <summary>Value the renovations added that buyers here won't pay for (over-improving).</summary>
        public int OverImproved;
        public double MarketIndex;
        public int CashIn => BoughtFor + RenoSpent + Holding + SellingCosts;
        public int Profit => SalePrice - CashIn;
        /// <summary>Return on investment: profit over everything put in.</summary>
        public double Roi => CashIn > 0 ? (double)Profit / CashIn : 0;
    }

    /// <summary>
    /// Round 7 phase 20: house flipping. Run-down houses in the residential neighbourhoods come up for sale in the phone's
    /// FLIPS app each market week (three at a time, from a pool of eight). Buy one, choose renovations (paint, landscaping,
    /// a roof, a standard or a luxury kitchen; each costs credits and business hours of work, one at a time), and sell when
    /// the market suits. The sale price is what the house is worth done up, capped at what buyers in that neighbourhood
    /// pay (over-improving loses money), times the housing market's cycle. Holding costs (property tax, insurance,
    /// utilities) run every hour you own it, and selling costs 5% (agent and closing). The app shows profit or loss and
    /// return on investment before and after. General lessons about how flipping works, not financial advice.
    /// </summary>
    public static class Flips
    {
        public const int MaxOwned = 2, PerWeek = 3, HistoryKept = 6;
        public const double SellingShare = 0.05;
        /// <summary>Holding costs per business hour as a share of the house's done-up value.</summary>
        public const double HoldingShare = 0.0012;
        /// <summary>Sellers of run-down houses take a little under what they're worth as-is.</summary>
        public const double MotivatedSeller = 0.9;
        public const double RoofPenalty = 0.08;
        public static readonly int RenovationCount = 5;
        public const int AllDone = 31;

        public static readonly FlipListing[] Houses =
        {
            new FlipListing("heights14", "14 Gaslight Street", "Lantern Heights", ZoneID.DoorHeights, 42_000, 1.05, "A narrow Victorian with good bones and a sagging porch."),
            new FlipListing("cinder3", "3 Cinder Street", "Ember Hill", ZoneID.DoorCinder, 30_000, 0.95, "A brick terrace by the lofts. Tired, but the street is on the way up."),
            new FlipListing("alba22", "22 Calle Alba", "Paloma Hills", ZoneID.DoorPaloma, 48_000, 1.05, "Stucco bungalow, cracked tiles, a lemon tree that needs a prune."),
            new FlipListing("brisa9", "9 Brisa Lane", "Paloma Hills", ZoneID.DoorBrisa, 36_000, 1.0, "A plain bungalow on a quiet lane. Nothing fancy, nothing wrong with it either."),
            new FlipListing("ember61", "61 Ember Court", "Ember Hill", ZoneID.DoorEmber, 26_000, 0.92, "A small courtyard flat. Starter-home buyers want it clean, not fancy."),
            new FlipListing("gull5", "5 Gull Point Row", "Gull Point", ZoneID.DoorGull, 55_000, 1.08, "A cliff-top cottage with sea views and a garden gone wild."),
            new FlipListing("beach2", "2 Boardwalk Way", "Sundial Beach", ZoneID.DoorBeach, 60_000, 1.06, "A beach house that took a few storms. Salt on every surface."),
            new FlipListing("wharf17", "17 Wharf Terrace", "Brightwater Wharf", ZoneID.DoorWharf, 24_000, 0.9, "Two rooms over a net loft. Buyers here count every credit."),
        };

        public static FlipListing? Find(string id)
        {
            foreach (var h in Houses) if (h.Id == id) return h;
            return null;
        }

        public static string Name(Renovation r)
        {
            switch (r)
            {
                case Renovation.Paint: return "Fresh paint";
                case Renovation.Landscaping: return "Landscaping";
                case Renovation.Roof: return "New roof";
                case Renovation.Kitchen: return "Kitchen (standard)";
                default: return "Kitchen (luxury)";
            }
        }

        /// <summary>Cost as a share of the house's done-up value.</summary>
        public static double CostShare(Renovation r)
        {
            switch (r)
            {
                case Renovation.Paint: return 0.025;
                case Renovation.Landscaping: return 0.02;
                case Renovation.Roof: return 0.05;
                case Renovation.Kitchen: return 0.06;
                default: return 0.15;
            }
        }

        /// <summary>Value added (share of the done-up value). A new roof on a sound one adds little; on a leaking one it
        /// removes the inspection discount buyers would demand.</summary>
        public static double ValueShare(Renovation r, bool badRoof)
        {
            switch (r)
            {
                case Renovation.Paint: return 0.05;
                case Renovation.Landscaping: return 0.03;
                case Renovation.Roof: return badRoof ? RoofPenalty + 0.01 : 0.01;
                case Renovation.Kitchen: return 0.09;
                default: return 0.16;
            }
        }

        public static double Hours(Renovation r)
        {
            switch (r)
            {
                case Renovation.Paint: return 3;
                case Renovation.Landscaping: return 2;
                case Renovation.Roof: return 4;
                case Renovation.Kitchen: return 6;
                default: return 9;
            }
        }

        public static int Cost(FlipListing h, Renovation r) => (int)Math.Round(h.Value * CostShare(r) / 10, MidpointRounding.AwayFromZero) * 10;

        public static string Explain(Renovation r)
        {
            switch (r)
            {
                case Renovation.Paint: return "Cheap and quick, and buyers notice it first: usually the best return.";
                case Renovation.Landscaping: return "Curb appeal: a tidy front makes a good first impression for little money.";
                case Renovation.Roof: return "Buyers' inspectors find a leaking roof and knock money off. Fixing a sound roof adds almost nothing.";
                case Renovation.Kitchen: return "A clean, modern kitchen: a solid return in most neighbourhoods.";
                default: return "Marble and brass. Only pays where buyers spend that kind of money; elsewhere it's over-improving.";
            }
        }

        static bool Has(int done, Renovation r) => (done & (1 << (int)r)) != 0;

        // MARK: The market

        /// <summary>The housing market's level in a week: a slow cycle (about ten weeks up and down, ±8%) plus a little noise.</summary>
        public static double MarketIndex(int week)
        {
            week = Math.Max(0, week);
            var rng = new SplitMix64((ulong)week * 0x2545F4914F6CDD1DUL + 3);
            double noise = (LifeRandom.Unit(ref rng) - 0.5) * 0.04;
            return Math.Round(1 + 0.08 * Math.Sin(2 * Math.PI * week / 10.0) + noise, 3, MidpointRounding.AwayFromZero);
        }

        public static string MarketWord(double index) => index >= 1.04 ? "hot" : index >= 1.0 ? "rising" : index >= 0.96 ? "soft" : "cold";

        // MARK: Listings

        /// <summary>The week's three listings (the same for every save in that week).</summary>
        public static List<FlipOffer> Listings(int week)
        {
            week = Math.Max(0, week);
            var rng = new SplitMix64((ulong)week * 0x9E3779B97F4A7C15UL + 0xF11B);
            var pool = new List<int>(Houses.Length);
            for (int i = 0; i < Houses.Length; i++) pool.Add(i);
            var list = new List<FlipOffer>(PerWeek);
            double market = MarketIndex(week);
            for (int k = 0; k < PerWeek && pool.Count > 0; k++)
            {
                int at = LifeRandom.Below(ref rng, pool.Count);
                var h = Houses[pool[at]];
                pool.RemoveAt(at);
                double condition = Math.Round(0.15 + 0.6 * LifeRandom.Unit(ref rng), 2, MidpointRounding.AwayFromZero);
                bool roof = LifeRandom.Unit(ref rng) < 0.4;
                int asking = (int)Math.Round(AsIs(h, condition, roof) * market * MotivatedSeller / 100, MidpointRounding.AwayFromZero) * 100;
                list.Add(new FlipOffer(h, condition, roof, asking, week));
            }
            return list;
        }

        /// <summary>What the house is worth as it stands (normal market).</summary>
        public static double AsIs(FlipListing h, double condition, bool badRoof) =>
            h.Value * (0.62 + 0.25 * Math.Min(1, Math.Max(0, condition)) - (badRoof ? RoofPenalty : 0));

        /// <summary>What it's worth with the finished renovations (normal market), before the neighbourhood ceiling, and after.</summary>
        public static double Worth(FlipListing h, FlipHouse f, out double uncapped)
        {
            double v = AsIs(h, f.Condition, f.BadRoof);
            for (int i = 0; i < RenovationCount; i++) if (Has(f.Done, (Renovation)i)) v += h.Value * ValueShare((Renovation)i, f.BadRoof);
            uncapped = v;
            return Math.Min(h.Ceiling, v);
        }

        public static int HoldingPerHour(FlipListing h) => (int)Math.Round(h.Value * HoldingShare, MidpointRounding.AwayFromZero);

        public static FlipHouse Owned(PlayerProgress p, string id)
        {
            foreach (var f in p.Round7.Hustle.Flips) if (f.House == id) return f;
            return null;
        }

        public enum Refusal { NotListed, Taken, TooMany, NotEnoughCredits, NotOwned, Busy, AlreadyDone, OneKitchen }

        public static string Message(Refusal r)
        {
            switch (r)
            {
                case Refusal.NotListed: return "That house isn't on the market this week.";
                case Refusal.Taken: return "Already sold this week.";
                case Refusal.TooMany: return $"You can carry {MaxOwned} flips at a time. Sell one first.";
                case Refusal.NotEnoughCredits: return "Not enough cash.";
                case Refusal.NotOwned: return "You don't own that house.";
                case Refusal.Busy: return "The crew is still working on it.";
                case Refusal.AlreadyDone: return "Already done.";
                default: return "It only has room for one kitchen.";
            }
        }

        public static Refusal? Buy(PlayerProgress p, FlipOffer offer, double now)
        {
            var h = p.Round7.Hustle;
            if (h.FlipsTaken.Contains(offer.Key)) return Refusal.Taken;
            if (Owned(p, offer.House.Id) != null) return Refusal.Taken;
            if (h.Flips.Count >= MaxOwned) return Refusal.TooMany;
            if (p.Credits < offer.Asking) return Refusal.NotEnoughCredits;
            p.Credits -= offer.Asking;
            p.Books.Record(-offer.Asking, LedgerCategory.Investments, $"Bought {offer.House.Address} to flip", now);
            h.Flips.Add(new FlipHouse { House = offer.House.Id, BoughtFor = offer.Asking, BoughtAt = now, Condition = offer.Condition, BadRoof = offer.BadRoof });
            h.FlipsTaken.Add(offer.Key);
            if (h.FlipsTaken.Count > 48) h.FlipsTaken.RemoveAt(0);
            return null;
        }

        public static Refusal? Renovate(PlayerProgress p, string id, Renovation r, double now)
        {
            Advance(p, now);
            var f = Owned(p, id);
            if (f == null || !(Find(id) is FlipListing h)) return Refusal.NotOwned;
            if (f.Working >= 0) return Refusal.Busy;
            if (Has(f.Done, r)) return Refusal.AlreadyDone;
            if ((r == Renovation.Kitchen && Has(f.Done, Renovation.LuxuryKitchen)) || (r == Renovation.LuxuryKitchen && Has(f.Done, Renovation.Kitchen))) return Refusal.OneKitchen;
            int cost = Cost(h, r);
            if (p.Credits < cost) return Refusal.NotEnoughCredits;
            p.Credits -= cost;
            p.Books.Record(-cost, LedgerCategory.Investments, $"{Name(r)} at {h.Address}", now);
            f.RenoSpent += cost;
            f.Working = (int)r;
            f.WorkEnds = now + Hours(r) * Properties.SecondsPerHour;
            return null;
        }

        /// <summary>Finishes renovations whose time is up. Returns how many finished.</summary>
        public static int Advance(PlayerProgress p, double now)
        {
            int n = 0;
            foreach (var f in p.Round7.Hustle.Flips)
                if (f.Working >= 0 && now >= f.WorkEnds) { f.Done |= 1 << f.Working; f.Working = -1; n++; }
            return n;
        }

        public static FlipQuote Quote(PlayerProgress p, FlipHouse f, double now)
        {
            var h = Find(f.House).Value;
            double worth = Worth(h, f, out double uncapped);
            double market = MarketIndex(BusinessWeek.Week(now));
            int sale = (int)Math.Round(worth * market / 100, MidpointRounding.AwayFromZero) * 100;
            double hours = Math.Max(0, now - f.BoughtAt) / Properties.SecondsPerHour;
            return new FlipQuote
            {
                SalePrice = sale, SellingCosts = (int)Math.Round(sale * SellingShare, MidpointRounding.AwayFromZero),
                BoughtFor = f.BoughtFor, RenoSpent = f.RenoSpent, Holding = (int)Math.Round(HoldingPerHour(h) * hours, MidpointRounding.AwayFromZero),
                OverImproved = (int)Math.Round(Math.Max(0, uncapped - worth) * market, MidpointRounding.AwayFromZero), MarketIndex = market,
            };
        }

        /// <summary>Sells a flip (not while the crew is working): the price in, the selling and holding costs out, the
        /// profit or loss filed. Null if it can't be sold now (see `why`).</summary>
        public static FlipQuote? Sell(PlayerProgress p, string id, double now, out Refusal? why)
        {
            Advance(p, now);
            why = null;
            var f = Owned(p, id);
            if (f == null) { why = Refusal.NotOwned; return null; }
            if (f.Working >= 0) { why = Refusal.Busy; return null; }
            var q = Quote(p, f, now);
            var h = Find(id).Value;
            var hs = p.Round7.Hustle;
            p.Credits += q.SalePrice;
            p.Books.Record(q.SalePrice, LedgerCategory.Investments, $"Sold {h.Address}", now);
            p.Earn(-q.SellingCosts, LedgerCategory.BusinessCosts, $"Selling costs on {h.Address} (agent, closing)", now);
            p.Earn(-q.Holding, LedgerCategory.BusinessCosts, $"Holding costs on {h.Address} (tax, insurance, utilities)", now);
            hs.Flips.Remove(f);
            hs.FlipsSold++;
            hs.FlipProfit += q.Profit;
            hs.FlipHistory.Add(new FlipRecord { House = id, Profit = q.Profit, CashIn = q.CashIn });
            if (hs.FlipHistory.Count > HistoryKept) hs.FlipHistory.RemoveAt(0);
            Dashboard.AddHustle(p, HustleKind.Flips, q.Profit);
            return q;
        }

        /// <summary>What the flips are worth now (for net worth).</summary>
        public static int AssetValue(PlayerProgress p, double now)
        {
            int v = 0;
            foreach (var f in p.Round7.Hustle.Flips) v += Quote(p, f, now).SalePrice;
            return v;
        }

        public const string Lesson = "Flipping in one line: buy below what a house will be worth, add value for less than it costs, and sell before holding costs eat the gap. Return on investment (ROI) is profit divided by everything you put in. Holding costs run every hour you own it, so slow work costs money. Every neighbourhood has a ceiling: spend past what its buyers pay and you're over-improving. And the market moves: the same house sells for more in a hot week than a cold one.";
    }
}
