using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum MarketKind { Steady, FestivalWeek, HeatWave, RainyWeek, TouristSeason, SupplySqueeze, BackToSchool, QuietWeek }

    /// <summary>A decision a business owner faces.</summary>
    public enum BusinessChoice { RaisePrices, CutPrices, HireHelper, Marketing }

    /// <summary>How this week's market and the owner's decisions change one business's till.</summary>
    public struct BusinessEffect
    {
        /// <summary>Customers (1 = normal), price per sale (1 = normal), the share of sales that goes on supplies/rent, a wage per hour.</summary>
        public double Volume, Price, CostShare, WagePerHour;

        public static BusinessEffect Neutral(PropertyID id) => new BusinessEffect { Volume = 1, Price = 1, CostShare = id.Spec().CostShare, WagePerHour = 0 };

        public bool IsNeutral(PropertyID id) => Volume == 1 && Price == 1 && WagePerHour == 0 && CostShare == id.Spec().CostShare;
    }

    /// <summary>
    /// Round 6 business weeks. Every `WeekSeconds` of play the city's market changes (a festival, a heat wave, rain,
    /// tourists, a supply squeeze, back-to-school, a quiet week) and moves some businesses' takings. Each week one of your
    /// businesses gets a decision to make (raise or cut prices, hire a helper, pay for marketing), shown with what it
    /// would do to profit and why: the trade-offs of price vs volume, wages vs capacity, and spending to grow.
    /// Decisions last until the week ends.
    /// </summary>
    public static class BusinessWeek
    {
        /// <summary>One market week: 30 business hours (30 minutes of play).</summary>
        public const double WeekSeconds = 1800;
        public const double PriceStep = 0.15, HelperVolume = 0.3, HelperWageShare = 0.15, MarketingVolume = 0.2, MarketingCostShare = 0.08;

        public static int Week(double now) => (int)Math.Floor(Math.Max(0, now) / WeekSeconds);

        /// <summary>The market a week has: week 0 is steady, then a fixed shuffle (so every save sees the same calendar).</summary>
        public static MarketKind ConditionFor(int week)
        {
            if (week <= 0) return MarketKind.Steady;
            var rng = new SplitMix64((ulong)week * 2654435761UL + 99);
            var all = (MarketKind[])Enum.GetValues(typeof(MarketKind));
            return all[LifeRandom.Below(ref rng, all.Length)];
        }

        public static string Title(MarketKind m)
        {
            switch (m)
            {
                case MarketKind.FestivalWeek: return "Festival week";
                case MarketKind.HeatWave: return "Heat wave";
                case MarketKind.RainyWeek: return "Rainy week";
                case MarketKind.TouristSeason: return "Tourist season";
                case MarketKind.SupplySqueeze: return "Supply squeeze";
                case MarketKind.BackToSchool: return "Back to school";
                case MarketKind.QuietWeek: return "Quiet week";
                default: return "Steady week";
            }
        }

        public static string Explain(MarketKind m)
        {
            switch (m)
            {
                case MarketKind.FestivalWeek: return "Festival crowds fill the streets (a street fair, or the Tidelight Festival on Brisa): food sells fast (taco truck +40%) and the arcade is busy (+15%).";
                case MarketKind.HeatWave: return "Hot and dusty: everyone wants a clean car (car wash +35%); fewer people sit in a warm laundromat (−10%).";
                case MarketKind.RainyWeek: return "Rain all week: nobody washes a car (−40%), but dryers and arcades fill up (laundromat +20%, arcade +20%).";
                case MarketKind.TouristSeason: return "Visitors everywhere: tacos +20%, arcade +25%, print shop +10% (maps and posters).";
                case MarketKind.SupplySqueeze: return "A shipping delay pushes up what supplies cost: every business pays 8 points more of each sale in costs. Same sales, thinner margins.";
                case MarketKind.BackToSchool: return "Flyers, forms and posters: the print shop is slammed (+35%); the arcade is quieter in the day (−10%).";
                case MarketKind.QuietWeek: return "A slow week across town: every business sees 10% fewer customers. Costs that scale with sales fall too; fixed ones don't.";
                default: return "Nothing unusual: a normal week of trade.";
            }
        }

        /// <summary>How the market changes customers for one business, and the extra cost share.</summary>
        public static (double volume, double cost) Market(MarketKind m, PropertyID id)
        {
            switch (m)
            {
                case MarketKind.FestivalWeek: return (id == PropertyID.TacoTruck ? 1.4 : id == PropertyID.Arcade ? 1.15 : 1, 0);
                case MarketKind.HeatWave: return (id == PropertyID.CarWash ? 1.35 : id == PropertyID.Laundromat ? 0.9 : 1, 0);
                case MarketKind.RainyWeek: return (id == PropertyID.CarWash ? 0.6 : id == PropertyID.Laundromat || id == PropertyID.Arcade ? 1.2 : 1, 0);
                case MarketKind.TouristSeason: return (id == PropertyID.TacoTruck ? 1.2 : id == PropertyID.Arcade ? 1.25 : id == PropertyID.PrintShop ? 1.1 : 1, 0);
                case MarketKind.SupplySqueeze: return (1, 0.08);
                case MarketKind.BackToSchool: return (id == PropertyID.PrintShop ? 1.35 : id == PropertyID.Arcade ? 0.9 : 1, 0);
                case MarketKind.QuietWeek: return (0.9, 0);
                default: return (1, 0);
            }
        }

        /// <summary>How much customers react to price for each business: lots of competition (tacos) means they react a lot;
        /// a laundromat's regulars hardly notice.</summary>
        public static double Elasticity(PropertyID id)
        {
            switch (id)
            {
                case PropertyID.TacoTruck: return 1.8;
                case PropertyID.CarWash: return 1.0;
                case PropertyID.Laundromat: return 0.4;
                case PropertyID.PrintShop: return 0.7;
                default: return 1.2;
            }
        }

        /// <summary>Revenue per business hour before any market or decision (level and Hustle included).</summary>
        public static double BaseRate(OwnedProperty o, int hustle)
        {
            int li = Math.Min(Math.Max(o.Level, 1), Properties.MaxLevel) - 1;
            return o.Kind.Spec().RevenuePerHour * Properties.LevelRevenue[li] * Skills.HustleMultiplier(hustle);
        }

        /// <summary>This week's effect on a business: the market, plus the decisions taken for it.</summary>
        public static BusinessEffect Effect(LifeState life, PropertyID id) => Effect(life, id, null);

        /// <summary>The effect if `choice` were also taken (for the projection on the decision card).</summary>
        public static BusinessEffect Effect(LifeState life, PropertyID id, BusinessChoice? choice)
        {
            var e = BusinessEffect.Neutral(id);
            if (life == null || life.MarketWeek < 0) { if (choice == null) return e; }
            var (vol, cost) = life != null && life.MarketWeek >= 0 ? Market(life.Market, id) : (1.0, 0.0);
            e.Volume *= vol;
            e.CostShare += cost;
            double price = life != null && life.DecisionFor == id ? life.PriceChange : 0;
            bool helper = life != null && life.DecisionFor == id && life.Helper;
            bool marketing = life != null && life.DecisionFor == id && life.Marketing;
            switch (choice)
            {
                case BusinessChoice.RaisePrices: price = PriceStep; break;
                case BusinessChoice.CutPrices: price = -PriceStep; break;
                case BusinessChoice.HireHelper: helper = true; break;
                case BusinessChoice.Marketing: marketing = true; break;
            }
            if (price != 0)
            {
                e.Price *= 1 + price;
                e.Volume *= Math.Max(0.1, 1 - Elasticity(id) * price);
            }
            if (marketing) e.Volume *= 1 + MarketingVolume;
            if (helper)
            {
                e.Volume *= 1 + HelperVolume;
                e.WagePerHour = HelperWageShare * id.Spec().RevenuePerHour;
            }
            return e;
        }

        /// <summary>A till with this week's effects (the same as `Properties.TillOf` in a neutral week).</summary>
        public static Properties.Till TillOf(OwnedProperty o, int hustle, double now, BusinessEffect fx)
        {
            if (fx.IsNeutral(o.Kind)) return Properties.TillOf(o, hustle, now);
            int li = Math.Min(Math.Max(o.Level, 1), Properties.MaxLevel) - 1;
            double cap = Properties.TillHours[li];
            double elapsed = Math.Max(0, now - o.LastCollected) / Properties.SecondsPerHour;
            double hours = Math.Min(cap, elapsed);
            double baseRate = BaseRate(o, hustle);
            int revenue = (int)Math.Floor(baseRate * fx.Volume * fx.Price * hours);
            // Supplies scale with customers served (not with the price); wages are paid by the hour.
            int costs = (int)Math.Round(baseRate * fx.Volume * fx.CostShare * hours + fx.WagePerHour * hours, MidpointRounding.AwayFromZero);
            return new Properties.Till { Revenue = revenue, Costs = costs, Hours = hours, IsFull = elapsed >= cap };
        }

        /// <summary>Profit per business hour for a business this week, with or without a choice.</summary>
        public static double ProfitPerHour(LifeState life, OwnedProperty o, int hustle, BusinessChoice? choice = null)
        {
            var fx = Effect(life, o.Kind, choice);
            double rate = BaseRate(o, hustle);
            return rate * fx.Volume * fx.Price - rate * fx.Volume * fx.CostShare - fx.WagePerHour;
        }

        /// <summary>The up-front cost of a marketing push for a business (8% of what it cost to buy).</summary>
        public static int MarketingCost(PropertyID id) => (int)Math.Round(id.Spec().Price * MarketingCostShare, MidpointRounding.AwayFromZero);

        public static string ChoiceTitle(BusinessChoice c)
        {
            switch (c)
            {
                case BusinessChoice.RaisePrices: return "Raise prices 15%?";
                case BusinessChoice.CutPrices: return "Cut prices 15%?";
                case BusinessChoice.HireHelper: return "Hire a helper this week?";
                default: return "Pay for a marketing push?";
            }
        }

        public static string Lesson(BusinessChoice c)
        {
            switch (c)
            {
                case BusinessChoice.RaisePrices:
                    return "Price vs volume: a higher price earns more on every sale, but some customers go elsewhere. Where there's lots of competition (food trucks) people walk away fast; where customers depend on you (a laundromat) most stay.";
                case BusinessChoice.CutPrices:
                    return "A price cut brings more customers, but every sale earns less and you still pay for each one's supplies. It only pays when the extra customers more than make up for the thinner margin.";
                case BusinessChoice.HireHelper:
                    return "Hiring: a helper serves the people who'd leave a long queue (more sales), but wages are paid every hour whether it's busy or not. Hiring pays in busy weeks and costs you in quiet ones.";
                default:
                    return "Marketing: you pay up front, then hope more customers come. Compare the cost to the extra profit it brings this week: that's the return on the spend.";
            }
        }

        /// <summary>
        /// Starts a new market week if one has begun: the condition, decisions cleared, and a decision offered for one of the
        /// businesses owned (none if there are none). Returns true when a new week started.
        /// </summary>
        public static bool Advance(PlayerProgress p, double now)
        {
            var life = p.Life;
            int week = Week(now);
            if (week == life.MarketWeek) return false;
            life.MarketWeek = week;
            life.Market = ConditionFor(week);
            life.PriceChange = 0;
            life.Helper = life.Marketing = false;
            life.Offer = -1;
            if (p.Properties.Count > 0)
            {
                var rng = new SplitMix64((ulong)week * 7919UL + (ulong)p.Properties.Count);
                var o = p.Properties[LifeRandom.Below(ref rng, p.Properties.Count)];
                life.OfferFor = o.Kind;
                life.Offer = LifeRandom.Below(ref rng, 4);
            }
            return true;
        }

        public enum Refusal { NoOffer, NotEnoughCredits }

        /// <summary>Takes (or turns down) this week's decision. Marketing is paid now. The till is collected first so
        /// takings so far are paid at the old terms.</summary>
        public static Refusal? Decide(PlayerProgress p, bool accept, double now)
        {
            var life = p.Life;
            if (life.Offer < 0) return Refusal.NoOffer;
            var choice = (BusinessChoice)life.Offer;
            var id = life.OfferFor;
            if (accept)
            {
                int cost = choice == BusinessChoice.Marketing ? MarketingCost(id) : 0;
                if (p.Credits < cost) return Refusal.NotEnoughCredits;
                if (Properties.Owned(id, p) != null) Properties.Collect(id, p, now);
                if (cost > 0) p.Earn(-cost, LedgerCategory.BusinessCosts, $"Marketing push for the {id.Spec().Name}", now);
                life.DecisionFor = id;
                switch (choice)
                {
                    case BusinessChoice.RaisePrices: life.PriceChange = PriceStep; break;
                    case BusinessChoice.CutPrices: life.PriceChange = -PriceStep; break;
                    case BusinessChoice.HireHelper: life.Helper = true; break;
                    default: life.Marketing = true; break;
                }
            }
            string lesson = choice.ToString();
            if (!life.Lessons.Contains(lesson)) life.Lessons.Add(lesson);
            life.Decisions++;
            life.Offer = -1;
            return null;
        }
    }
}
