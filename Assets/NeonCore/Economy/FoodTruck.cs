using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A place the taco truck can trade at, and when the crowd is there.</summary>
    public readonly struct TruckSpot
    {
        public readonly string Name, Blurb;
        public readonly Vec2 At;
        /// <summary>Open from `Opens` to `Closes` (24 h clock; may wrap past midnight).</summary>
        public readonly float Opens, Closes;
        /// <summary>Customers per business hour at a normal week, in dry weather.</summary>
        public readonly double Crowd;
        public readonly bool Outdoor;

        public TruckSpot(string name, Vec2 at, float opens, float closes, double crowd, bool outdoor, string blurb)
        {
            Name = name; At = at; Opens = opens; Closes = closes; Crowd = crowd; Outdoor = outdoor; Blurb = blurb;
        }

        public bool OpenAt(float hour) => Opens <= Closes ? hour >= Opens && hour < Closes : hour >= Opens || hour < Closes;
    }

    /// <summary>
    /// Round 7 phase 22: the taco truck goes where the crowds are. Owning the Taco truck business puts its van in the
    /// garage (any van works). Drive it to an event spot while the crowd is there (the boardwalk by day, Aurora Plaza at
    /// lunchtime, the Ironside night meet), park and open the hatch: sales come much faster than at the truck's usual
    /// corner, but only while there's food on board. Stock is bought up front (restock at the truck's page in the Hustle
    /// app); what's left at the end keeps for next time. This week's market (`BusinessWeek`) moves the crowd too. The
    /// lessons: inventory (sell out and the queue walks away; overbuy and cash sits in the fridge), and gross margin
    /// (price minus what the food cost).
    /// </summary>
    public static class FoodTruck
    {
        public const int MaxStock = 80, PortionPrice = 9, PortionCost = 4;
        public const double SpotRadius = 170, ParkedSpeed = 10;

        static TruckSpot[] spots;

        public static IReadOnlyList<TruckSpot> Spots
        {
            get
            {
                if (spots != null) return spots;
                var d = District.PortAurora;
                Vec2 Z(ZoneID id, Vec2 fallback) => d.Zones.TryGetValue(id, out var z) ? z.Rect.Center : fallback;
                spots = new[]
                {
                    new TruckSpot("Sundial boardwalk", Z(ZoneID.Boardwalk, LifeSpots.P(102.5, 53)), 10f, 19f, 42, true, "Beach crowds all day. Rain keeps them home."),
                    new TruckSpot("Aurora Plaza lunch rush", Z(ZoneID.AuroraPlaza, LifeSpots.P(47, 31)), 11f, 14f, 66, false, "Office workers on their lunch hour: short and very busy."),
                    new TruckSpot("Ironside night meet", LifeSpots.MeetLot, LifeSpots.MeetStarts, LifeSpots.MeetEnds, 48, true, "Car people get hungry after dark."),
                };
                return spots;
            }
        }

        public static bool IsTruck(VehicleID model) => CarLineup.Style(model) == BodyStyle.Van;

        /// <summary>The garage slot of the player's van (-1 none).</summary>
        public static int TruckSlot(PlayerProgress p)
        {
            for (int i = 0; i < p.Garage.Count; i++) if (IsTruck(p.Garage[i].Model)) return i;
            return -1;
        }

        public enum Refusal { NoBusiness, NoTruck, NoCash, Full, NotAtSpot, Closed, NoStock, NotParked }

        /// <summary>The taco truck business comes with its van: puts a Ridgeback in the garage if there's no van yet.</summary>
        public static Refusal? IssueTruck(PlayerProgress p)
        {
            if (Properties.Owned(PropertyID.TacoTruck, p) == null) return Refusal.NoBusiness;
            var h = p.Round7.Hustle;
            if (TruckSlot(p) < 0) p.Garage.Add(new OwnedVehicle(VehicleID.Ridgeback));
            h.TruckIssued = true;
            return null;
        }

        /// <summary>Buys food: up to `portions` more, as far as the cash and the fridge go. Returns the portions bought.</summary>
        public static int Restock(PlayerProgress p, int portions, double now, out Refusal? why)
        {
            why = null;
            var h = p.Round7.Hustle;
            if (Properties.Owned(PropertyID.TacoTruck, p) == null) { why = Refusal.NoBusiness; return 0; }
            int room = MaxStock - h.TruckStock;
            if (room <= 0) { why = Refusal.Full; return 0; }
            int n = Math.Min(room, Math.Min(portions, p.Credits / PortionCost));
            if (n <= 0) { why = Refusal.NoCash; return 0; }
            int cost = n * PortionCost;
            h.TruckStock += n;
            h.TruckFoodCost += cost;
            p.Earn(-cost, LedgerCategory.BusinessCosts, $"Taco truck: {n} portions of food", now);
            Dashboard.AddBusiness(p, PropertyID.TacoTruck, 0, cost);
            return n;
        }

        /// <summary>The spot at a position that's open at `hour` (-1 none).</summary>
        public static int SpotAt(Vec2 at, float hour)
        {
            var s = Spots;
            for (int i = 0; i < s.Count; i++) if ((s[i].At - at).Length <= SpotRadius && s[i].OpenAt(hour)) return i;
            return -1;
        }

        /// <summary>Customers per business hour at a spot now: its crowd, this week's market for tacos, rain outdoors.</summary>
        public static double Customers(int spot, LifeState life, bool raining)
        {
            var s = Spots[spot];
            double v = s.Crowd;
            if (life != null && life.MarketWeek >= 0) v *= BusinessWeek.Market(life.Market, PropertyID.TacoTruck).volume;
            if (raining && s.Outdoor) v *= 0.5;
            return v;
        }

        /// <summary>The truck's usual corner trade, for comparison: level-1 revenue per hour over the portion price.</summary>
        public static double UsualCustomers => PropertyID.TacoTruck.Spec().RevenuePerHour / (double)PortionPrice;

        public const string Lesson = "Inventory and margin: every taco sold earns its price minus what its food cost (the gross margin). Food is bought before it's sold, so cash goes out first. Run out and the queue walks away; buy too much and your money sits in the fridge. Going where the customers are (events, rush hours) sells the same food much faster.";
    }

    /// <summary>One trading session at an event spot: open while parked there in its hours, with stock on board.</summary>
    public sealed class TruckEvent
    {
        public int Spot { get; private set; } = -1;
        public bool Open { get; private set; }
        public int Sold { get; private set; }
        public int Revenue { get; private set; }
        public double Seconds { get; private set; }
        /// <summary>Why it closed ("Sold out", "Drove off", "The crowd has gone home").</summary>
        public string Closed { get; private set; }
        public bool SoldOut { get; private set; }
        double carry;

        public FoodTruck.Refusal? Start(PlayerProgress p, Vec2 at, double speed, float hour, bool inTruck)
        {
            if (Properties.Owned(PropertyID.TacoTruck, p) == null) return FoodTruck.Refusal.NoBusiness;
            if (!inTruck) return FoodTruck.Refusal.NoTruck;
            int spot = FoodTruck.SpotAt(at, hour);
            if (spot < 0)
            {
                for (int i = 0; i < FoodTruck.Spots.Count; i++) if ((FoodTruck.Spots[i].At - at).Length <= FoodTruck.SpotRadius) return FoodTruck.Refusal.Closed;
                return FoodTruck.Refusal.NotAtSpot;
            }
            if (speed > FoodTruck.ParkedSpeed) return FoodTruck.Refusal.NotParked;
            if (p.Round7.Hustle.TruckStock <= 0) return FoodTruck.Refusal.NoStock;
            Spot = spot; Open = true; Sold = Revenue = 0; Seconds = 0; carry = 0; Closed = null; SoldOut = false;
            return null;
        }

        /// <summary>One step while open (no allocation). Returns portions sold this step.</summary>
        public int Step(PlayerProgress p, Vec2 at, double speed, float hour, bool raining, double dt, double now)
        {
            if (!Open) return 0;
            var s = FoodTruck.Spots[Spot];
            if ((s.At - at).Length > FoodTruck.SpotRadius || speed > FoodTruck.ParkedSpeed * 2) { Close(p, "You drove off", now); return 0; }
            if (!s.OpenAt(hour)) { Close(p, "The crowd has gone home", now); return 0; }
            Seconds += dt;
            carry += FoodTruck.Customers(Spot, p.Life, raining) * dt / Properties.SecondsPerHour;
            var h = p.Round7.Hustle;
            int n = 0;
            while (carry >= 1 && h.TruckStock > 0) { carry -= 1; h.TruckStock--; Sold++; n++; Revenue += FoodTruck.PortionPrice; }
            if (h.TruckStock <= 0) { SoldOut = true; Close(p, "Sold out", now); }
            return n;
        }

        /// <summary>Shuts the hatch: the takings are paid in and filed under the taco truck business.</summary>
        public void Close(PlayerProgress p, string why, double now)
        {
            if (!Open) return;
            Open = false;
            Closed = why;
            var h = p.Round7.Hustle;
            h.TruckEvents++;
            h.TruckSold += Sold;
            h.TruckRevenue += Revenue;
            if (Revenue > 0)
            {
                p.Earn(Revenue, LedgerCategory.BusinessRevenue, $"Taco truck at {FoodTruck.Spots[Spot].Name}: {Sold} sold", now);
                Dashboard.AddBusiness(p, PropertyID.TacoTruck, Revenue, 0);
                if (Properties.Owned(PropertyID.TacoTruck, p) is OwnedProperty o) o.LifetimeProfit += Revenue - Sold * FoodTruck.PortionCost;
            }
        }

        /// <summary>Gross margin on what was sold this session.</summary>
        public int Margin => Revenue - Sold * FoodTruck.PortionCost;
    }
}
