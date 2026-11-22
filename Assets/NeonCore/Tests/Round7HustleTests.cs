using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 7 phases 17-24: rideshare economics, street soccer and clinics, skate comps, house flips, staff, the
    /// food truck, fuel, the dashboard, and the schema-5 save (round trip and migration).</summary>
    public class Round7HustleTests
    {
        static PlayerProgress Player(int credits = 50_000)
        {
            var p = new PlayerProgress { Credits = credits, Profile = new PlayerProfile() };
            Wardrobe.Seed(p);
            return p;
        }

        static District D => District.PortAurora;

        static void Same<T>(IEnumerable<T> a, IEnumerable<T> b, string what = null) =>
            Check.True(a.SequenceEqual(b), $"{what}: [{string.Join(",", a)}] vs [{string.Join(",", b)}]");

        // MARK: Phase 17: rideshare

        public void TestFareFeeAndSurgeMaths()
        {
            Check.Equal(163, Rideshare.Fare(0.4, 30, 1.0), "30 + 300×0.4 + 25×0.5 = 162.5 → 163");
            Check.Equal(Rideshare.MinFare, Rideshare.Fare(0, 0, 1.0), "short hops pay the minimum");
            Check.Near(162.5 * 1.4, Rideshare.Fare(0.4, 30, 1.4), 0.51, "times the surge");
            Check.Equal(41, Rideshare.Fee(163), "the app keeps 25%");
            Check.Near(1.0, Rideshare.Surge(10f, 1, false), 1e-9, "a weekday morning");
            Check.Near(1.4, Rideshare.Surge(18f, 2, false), 1e-9, "the evening rush");
            Check.Near(1.2, Rideshare.Surge(12f, 6, false), 1e-9, "weekend");
            Check.Near(1.3, Rideshare.Surge(9f, 0, true), 1e-9, "rain");
            Check.Near(2.0, Rideshare.Surge(23f, 5, true), 1e-9, "capped at ×2");
            Check.True(Rideshare.Weekend(5) && Rideshare.Weekend(6) && !Rideshare.Weekend(7) && Rideshare.Weekend(13));
            Check.Equal("evening rush + rain", Rideshare.SurgeWhy(18f, 0, true));
        }

        public void TestRidersRateTheRide()
        {
            Check.Equal(5, Rideshare.Stars(new RideConduct { Seconds = 30, Eta = 40, TopSpeed = 200, Dirt = 0.1 }, out var n));
            Check.Equal(RideNotes.Smooth, n);
            // One crash and a dirty car: 5 - 1 - 0.5 = 3.5 → 4.
            Check.Equal(4, Rideshare.Stars(new RideConduct { Crashes = 1, Seconds = 30, Eta = 40, Dirt = 0.7 }, out n));
            Check.True((n & RideNotes.Crash) != 0 && (n & RideNotes.Dirty) != 0);
            // Two crashes and very late: 5 - 2 - 1 = 2.
            Check.Equal(2, Rideshare.Stars(new RideConduct { Crashes = 3, Seconds = 70, Eta = 40 }, out n));
            Check.True((n & RideNotes.Late) != 0);
            // Everything wrong still gives at least one star.
            Check.Equal(1, Rideshare.Stars(new RideConduct { Crashes = 5, Bumps = 4, Harsh = 5, TopSpeed = 900, Seconds = 200, Eta = 40, Dirt = 1 }, out _));
            Check.Equal(4, Rideshare.Stars(new RideConduct { Harsh = 3, Bumps = 2, TopSpeed = Rideshare.NervousSpeed + 1, Seconds = 30, Eta = 40 }, out _), "3.5 rounds up");
            Check.Equal(3, Rideshare.Stars(new RideConduct { Harsh = 3, Bumps = 2, TopSpeed = Rideshare.NervousSpeed + 1, Seconds = 55, Eta = 40 }, out _));
            Check.True(Rideshare.Explain(RideNotes.Crash | RideNotes.Late).StartsWith("You crashed"));
        }

        public void TestTipsFollowTheStars()
        {
            for (ulong s = 1; s < 40; s++)
            {
                int five = Rideshare.Tip(200, 5, s), four = Rideshare.Tip(200, 4, s);
                Check.True(five >= Math.Round(200 * 0.15 * 0.6) && five <= Math.Round(200 * 0.15 * 1.4), "5★ tips about 15%");
                Check.True(four < five, "4★ tips less");
                Check.Equal(0, Rideshare.Tip(200, 3, s), "3★ no tip");
            }
            Check.Equal(Rideshare.Tip(180, 5, 9), Rideshare.Tip(180, 5, 9), "deterministic");
        }

        public void TestRequestsCrossNeighbourhoodsAndQuoteUpFront()
        {
            var from = D.Zones[ZoneID.AuroraPlaza].Rect.Center;
            for (ulong s = 1; s <= 20; s++)
            {
                var r = Rideshare.Request(D, from, s, 1.0);
                Check.True(r != null, "a request near the plaza");
                var q = r.Value;
                Check.NotEqual(q.FromArea, q.ToArea, "drop-off in another neighbourhood");
                Check.True(q.Km > 0 && q.Km * Rideshare.PointsPerKm <= StreetWork.LargeMapReach * 2, "short enough");
                Check.Equal(Rideshare.Fare(q.Km, q.Eta, 1.0), q.Fare, "the up-front fare");
                Check.True(!string.IsNullOrEmpty(q.Rider) && !string.IsNullOrEmpty(q.PickupName));
            }
            Check.Equal(Rideshare.Request(D, from, 5, 1.0).Value.DropName, Rideshare.Request(D, from, 5, 1.0).Value.DropName, "deterministic");
        }

        static RideInput Input(Vec2 at, double speed, double driven = 0, double impact = 0) => new RideInput
        {
            Position = at, Speed = speed, Dt = 1 / 60.0, Driven = driven, Impact = impact, InOwnCar = true, Hour = 10f, Day = 1,
            FuelPerKm = Fuel.Spec(VehicleID.Vesper).CostPerKm, Dirt = 0.1,
        };

        /// <summary>Drives a whole ride: wait, accept, pick up, drive there, drop off.</summary>
        static RideShift Ride(PlayerProgress p, ulong seed, bool crash = false)
        {
            var shift = new RideShift();
            shift.GoOnline(seed);
            var at = D.Zones[ZoneID.AuroraPlaza].Rect.Center;
            for (int i = 0; i < 600 && shift.Now != RideShift.Stage.Offered; i++) shift.Step(p, D, Input(at, 0), 1);
            Check.Equal(RideShift.Stage.Offered, shift.Now, "a request came");
            Check.True(shift.Accept());
            var req = shift.Request;
            // To the pickup (driven distance counts toward fuel and wear).
            shift.Step(p, D, Input(req.Pickup, 0, (req.Pickup - at).Length), 1);
            Check.Equal(RideShift.Stage.Boarding, shift.Now);
            for (int i = 0; i < 120 && shift.Now == RideShift.Stage.Boarding; i++) shift.Step(p, D, Input(req.Pickup, 0), 1);
            Check.Equal(RideShift.Stage.Riding, shift.Now, "rider aboard");
            // The ride: 30 s of driving, then stop at the drop-off.
            double road = req.Km * Rideshare.PointsPerKm;
            for (int i = 0; i < 1800; i++) shift.Step(p, D, Input(req.Pickup + new Vec2(0, 5000), 150, road / 1800, crash && i == 900 ? 0.6 : 0), 2);
            var ev = shift.Step(p, D, Input(req.Drop, 0), 3);
            Check.Equal(RideShift.Event.Dropped, ev);
            return shift;
        }

        public void TestARideIsPaidAndBrokenDown()
        {
            var p = Player(0);
            var shift = Ride(p, 42);
            var t = shift.Totals;
            Check.Equal(1, t.Rides);
            Check.Equal(5, shift.LastStars, "a clean ride");
            Check.Equal(shift.Request.Fare, t.Fares);
            Check.Equal(Rideshare.Fee(t.Fares), t.Fee);
            Check.True(t.Tips > 0, "5★ tip");
            Check.Equal(t.Fares - t.Fee + t.Tips, p.Credits, "paid out: fare − fee + tip");
            Check.Equal(t.Fares - t.Fee + t.Tips, p.Books.Total(LedgerCategory.SideHustle));
            double km = t.Km;
            Check.True(km > shift.Request.Km * 0.9, "the drive is counted");
            Check.Equal((int)Math.Round(km * Fuel.Spec(VehicleID.Vesper).CostPerKm, MidpointRounding.AwayFromZero), t.Fuel, "fuel costed per km");
            Check.Equal((int)Math.Round(km * Fuel.WearCostPerKm, MidpointRounding.AwayFromZero), t.Wear, "wear at the mechanic's prices");
            Check.Equal(t.Fares + t.Tips - t.Fee - t.Fuel - t.Wear, t.TakeHome);
            Check.Near(t.TakeHome / (t.Seconds / Properties.SecondsPerHour), t.PerHour, 1e-6, "take-home per business hour");
            Check.True(t.TakeHome < t.PaidOut, "running costs come out of what you were paid");
            // Filed into the save as the shift goes.
            var h = p.Round7.Hustle;
            Check.Equal(1, h.RideLifetime.Rides);
            Check.Equal(t.Fares, h.LastShift.Fares);
            Same(new List<int> { 5 }, h.Ratings, "ratings");
            Check.Equal(shift.LastTakeHome, Dashboard.Hustle(h, p.Life.Day, (int)HustleKind.Rideshare));
            var end = shift.GoOffline(p);
            Check.False(shift.Online);
            Check.Equal(1, h.Shifts);
            Check.Equal(end.Fares, h.RideLifetime.Fares, "nothing filed twice");
            Check.Near(end.Seconds, h.RideLifetime.Seconds, 1e-6);
        }

        public void TestACrashCostsStarsAndTips()
        {
            var p = Player(0);
            var shift = Ride(p, 42, crash: true);
            Check.Equal(4, shift.LastStars);
            Check.True((shift.LastNotes & RideNotes.Crash) != 0);
            var clean = Ride(Player(0), 42);
            Check.True(shift.LastTip < clean.LastTip, "a worse ride, a smaller tip");
        }

        public void TestNoRidesWithoutYourCarOrWithHeat()
        {
            var p = Player();
            var shift = new RideShift();
            shift.GoOnline(1);
            var inp = Input(D.Zones[ZoneID.AuroraPlaza].Rect.Center, 0);
            inp.InOwnCar = false;
            for (int i = 0; i < 1200; i++) shift.Step(p, D, inp, 1);
            Check.Equal(RideShift.Stage.Waiting, shift.Now);
            Check.True(shift.Paused != null);
            inp.InOwnCar = true; inp.HeatStars = 2;
            for (int i = 0; i < 1200; i++) shift.Step(p, D, inp, 1);
            Check.Equal(RideShift.Stage.Waiting, shift.Now, "no riders with the police after you");
            Check.True(Rideshare.WaitFor(3.5) > Rideshare.WaitFor(5), "a low rating means longer waits");
        }

        public void TestCancellingWithARiderCostsAStar()
        {
            var p = Player();
            var shift = new RideShift();
            shift.GoOnline(3);
            var at = D.Zones[ZoneID.AuroraPlaza].Rect.Center;
            for (int i = 0; i < 600 && shift.Now != RideShift.Stage.Offered; i++) shift.Step(p, D, Input(at, 0), 1);
            shift.Accept();
            shift.Step(p, D, Input(shift.Request.Pickup, 0), 1);
            for (int i = 0; i < 120 && shift.Now != RideShift.Stage.Riding; i++) shift.Step(p, D, Input(shift.Request.Pickup, 0), 1);
            shift.Cancel(p);
            Check.Equal(RideShift.Stage.Waiting, shift.Now);
            Same(new List<int> { 1 }, p.Round7.Hustle.Ratings, "ratings");
            Check.Equal(50_000, p.Credits, "no fare");
        }

        // MARK: Phase 23: fuel

        public void TestFuelBurnsLimpsAndRefuels()
        {
            var p = Player(1000);
            var car = p.Garage[0];
            var spec = Fuel.Spec(car.Model);
            Check.Near(1, car.Fuel, 1e-9, "a new car is full");
            double cost = Fuel.Burn(car, spec.RangeKm / 2);
            Check.Near(0.5, car.Fuel, 1e-9);
            Check.Near(spec.TankCost / 2.0, cost, 1e-9, "the fuel burned is worth half a tank");
            Check.Equal(1.0, Fuel.SpeedScale(car));
            Fuel.Burn(car, spec.RangeKm);
            Check.True(Fuel.Empty(car) && Fuel.Low(car));
            Check.Near(Fuel.LimpSpeedShare, Fuel.SpeedScale(car), 1e-9, "limp mode, not stranded");
            int station = 0;
            Check.Equal(Fuel.CostToFill(car, Fuel.Stations[station]), spec.TankCost);
            Check.Null(Fuel.Refuel(p, 0, station, out int paid));
            Check.Equal(spec.TankCost, paid);
            Check.Equal(1000 - spec.TankCost, p.Credits);
            Check.Near(1, car.Fuel, 1e-9);
            Check.Equal(Fuel.Refusal.AlreadyFull, Fuel.Refuel(p, 0, station, out _));
            // Short of cash: fill what you can afford.
            Fuel.Burn(car, spec.RangeKm);
            p.Credits = 30;
            Check.Null(Fuel.Refuel(p, 0, station, out paid));
            Check.Equal(30, paid);
            Check.Near(30.0 / spec.TankCost, car.Fuel, 1e-6);
            Check.Equal(0, p.Credits);
            Check.Equal(Fuel.Refusal.NoCash, Fuel.Refuel(p, 0, station, out _));
            Check.Equal(2, p.Round7.Hustle.Refuels);
        }

        public void TestTowsAreNeverBlocking()
        {
            var p = Player(0);
            int st = Fuel.Tow(p, LifeSpots.P(60, 20), out int fee);
            Check.Equal(0, fee, "free when broke");
            Check.True(st >= 0 && st < Fuel.Stations.Count);
            p.Credits = 500;
            Fuel.Tow(p, LifeSpots.P(60, 20), out fee);
            Check.Equal(Fuel.TowFee, fee);
            Check.Equal(2, p.Round7.Hustle.Tows);
        }

        public void TestStationsAreOnTheRoadAndPricesDiffer()
        {
            var st = Fuel.Stations;
            Check.Equal(3, st.Count);
            foreach (var s in st)
            {
                var t = D.Tile(s.At);
                Check.True(D.RoadTilesNear(s.At, 1).Count > 0, $"{s.Name} is on a road ({t})");
                Check.True(Fuel.StationAt(s.At) >= 0);
            }
            Check.True(st.Select(s => s.PriceFactor).Distinct().Count() == 3, "shop around");
            Check.True(Fuel.Spec(VehicleID.Arc).Electric, "the Volta charges");
            Check.True(Fuel.Spec(VehicleID.Ridgeback).CostPerKm > Fuel.Spec(VehicleID.Vesper).CostPerKm, "a van drinks more");
            Check.Near(72, Fuel.WearCostPerKm, 0.01, "wear per km at the mechanic's prices");
        }

        // MARK: Phase 21: staff

        static OwnedProperty Own(PlayerProgress p, PropertyID id, double now = 0)
        {
            p.ReputationXP = 1_000_000;
            Check.Null(Properties.Buy(id, p, now));
            return Properties.Owned(id, p);
        }

        public void TestNoStaffMeansRound6Tills()
        {
            var p = Player();
            var o = Own(p, PropertyID.CarWash);
            var plain = BusinessWeek.TillOf(o, 0, 300, BusinessWeek.Effect(p.Life, o.Kind));
            var now = Properties.TillFor(p, o, 300);
            Check.Equal(plain.Revenue, now.Revenue);
            Check.Equal(plain.Costs, now.Costs);
            Check.Equal(plain.IsFull, now.IsFull);
        }

        public void TestHiringRaisesSalesCostsWagesAndFreesTime()
        {
            var p = Player();
            var o = Own(p, PropertyID.Arcade);
            double before = Staffing.ProfitPerHour(p, o);
            double projected = Staffing.ProfitPerHour(p, o, +1);
            Check.Null(Staffing.Hire(p, PropertyID.Arcade, 1, 0));
            Check.Equal(1, Staffing.Count(p.Round7.Hustle, PropertyID.Arcade));
            Check.Near(projected, Staffing.ProfitPerHour(p, o), 1e-6, "the projection on the card is what happens");
            Check.Greater(Staffing.ProfitPerHour(p, o), before, "a busy arcade: the first hire pays for themselves");
            Check.Equal(-Staffing.HiringCost(PropertyID.Arcade), p.Books.Total(LedgerCategory.BusinessCosts), "recruiting and training");
            var till = Properties.TillFor(p, o, 600);
            int hustle = 0;
            double rate = BusinessWeek.BaseRate(o, hustle);
            double vol = 1 + Staffing.Boost[0] * Staffing.Productivity(Staffing.StartMorale);
            Check.Equal((int)Math.Floor(rate * vol * 10), till.Revenue, "more customers served");
            Check.Equal((int)Math.Round(rate * vol * o.Kind.Spec().CostShare * 10 + Staffing.Wage(o.Kind, 1) * 10, MidpointRounding.AwayFromZero), till.Costs, "supplies plus wages");
            // Owner time freed: the till keeps filling 4 hours longer.
            var late = Properties.TillFor(p, o, 11 * 60);
            Check.Near(11, late.Hours, 1e-9);
            Check.False(late.IsFull);
            Check.Near(Properties.TillHours[0] + Staffing.ExtraTillHours, Staffing.TillHours(o, 1), 1e-9);
            // Collecting pays revenue minus wages and supplies, and shows on the dashboard.
            var got = Properties.Collect(PropertyID.Arcade, p, 600).Value;
            Check.Equal(got.Revenue, Dashboard.Income(p.Round7.Hustle, p.Life.Day, (int)PropertyID.Arcade));
            Check.Equal(got.Costs + Staffing.HiringCost(PropertyID.Arcade), Dashboard.Costs(p.Round7.Hustle, p.Life.Day, (int)PropertyID.Arcade));
        }

        public void TestOverStaffingCostsMoney()
        {
            var p = Player();
            var o = Own(p, PropertyID.TacoTruck);
            double[] perHour = new double[4];
            perHour[0] = Staffing.ProfitPerHour(p, o);
            for (int i = 1; i <= 3; i++) { Check.Null(Staffing.Hire(p, PropertyID.TacoTruck, 1, 0)); perHour[i] = Staffing.ProfitPerHour(p, o); }
            Check.Less(perHour[3], perHour[2], "the third person on a small taco truck costs more than they bring");
            Check.Equal(Staffing.Refusal.Full, Staffing.Hire(p, PropertyID.TacoTruck, 1, 0));
            Check.Equal(Staffing.Refusal.NotOwned, Staffing.Hire(p, PropertyID.PrintShop, 1, 0));
            Check.Null(Staffing.LetGo(p, PropertyID.TacoTruck, 0));
            Check.Equal(2, Staffing.Count(p.Round7.Hustle, PropertyID.TacoTruck));
            Properties.Sell(PropertyID.TacoTruck, p, 10);
            Check.Equal(0, Staffing.Count(p.Round7.Hustle, PropertyID.TacoTruck), "staff go with the business");
        }

        public void TestMoraleFollowsPay()
        {
            var p = Player();
            var o = Own(p, PropertyID.Laundromat);
            Staffing.Hire(p, PropertyID.Laundromat, 0, 0);
            double startBoost = Staffing.VolumeBoost(p.Round7.Hustle, o.Kind);
            Staffing.UpdateMorale(p, 40 * 60);
            var m = p.Round7.Hustle.Staff[0].Morale;
            Check.Less(m, Staffing.StartMorale, "underpaid people lose heart");
            Check.Near(Staffing.MoraleTarget[0], m, 0.05);
            Check.Less(Staffing.VolumeBoost(p.Round7.Hustle, o.Kind), startBoost, "and get less done");
            Staffing.SetPay(p, PropertyID.Laundromat, 2, 40 * 60);
            Staffing.UpdateMorale(p, 100 * 60);
            Check.Greater(p.Round7.Hustle.Staff[0].Morale, 0.85, "paid above the going rate, morale climbs");
            Check.True(Staffing.Wage(o.Kind, 2) > Staffing.Wage(o.Kind, 1) && Staffing.Wage(o.Kind, 1) > Staffing.Wage(o.Kind, 0));
        }

        // MARK: Phase 20: flips

        public void TestListingsAreDeterministicAndDistinct()
        {
            for (int w = 0; w < 12; w++)
            {
                var a = Flips.Listings(w);
                var b = Flips.Listings(w);
                Check.Equal(Flips.PerWeek, a.Count);
                Check.Equal(a.Count, a.Select(x => x.House.Id).Distinct().Count());
                for (int i = 0; i < a.Count; i++)
                {
                    Check.Equal(a[i].Asking, b[i].Asking);
                    Check.True(a[i].Asking > 0 && a[i].Asking < a[i].House.Value, "a run-down house costs less than done up");
                    Check.True(a[i].Condition >= 0.15 && a[i].Condition <= 0.75);
                }
            }
            foreach (var h in Flips.Houses)
            {
                Check.True(D.Zones.ContainsKey(h.Door), h.Address);
                Check.Equal(h.Neighbourhood, D.NeighborhoodName(D.Zones[h.Door].Rect.Center), $"{h.Address} is in {h.Neighbourhood}");
            }
        }

        public void TestMarketCycles()
        {
            double lo = 9, hi = 0;
            for (int w = 0; w < 40; w++) { double m = Flips.MarketIndex(w); lo = Math.Min(lo, m); hi = Math.Max(hi, m); }
            Check.True(lo >= 0.89 && lo < 0.95, $"cold weeks ({lo})");
            Check.True(hi <= 1.11 && hi > 1.05, $"hot weeks ({hi})");
        }

        static int WeekWithMarket(Func<double, bool> ok)
        {
            for (int w = 1; w < 60; w++) if (ok(Flips.MarketIndex(w))) return w;
            throw new CheckFailed("no such week");
        }

        public void TestASensibleFlipProfits()
        {
            var p = Player(200_000);
            int week = WeekWithMarket(m => m >= 1.0 && m <= 1.03);
            double now = week * BusinessWeek.WeekSeconds + 1;
            var offer = Flips.Listings(week).First(o => o.House.CeilingShare >= 1.0);
            Check.Null(Flips.Buy(p, offer, now));
            Check.Equal(200_000 - offer.Asking, p.Credits);
            Check.Equal(Flips.Refusal.Taken, Flips.Buy(p, offer, now), "one buyer per listing");
            string id = offer.House.Id;
            var plan = new List<Renovation> { Renovation.Paint, Renovation.Landscaping, Renovation.Kitchen };
            if (offer.BadRoof) plan.Add(Renovation.Roof);
            foreach (var r in plan)
            {
                Check.Null(Flips.Renovate(p, id, r, now));
                Check.Equal(Flips.Refusal.Busy, Flips.Renovate(p, id, Renovation.Roof, now));
                Check.True(Flips.Sell(p, id, now, out var why) == null && why == Flips.Refusal.Busy, "can't sell mid-renovation");
                now += Flips.Hours(r) * Properties.SecondsPerHour;
                Check.Equal(1, Flips.Advance(p, now));
            }
            Check.Equal(Flips.Refusal.AlreadyDone, Flips.Renovate(p, id, Renovation.Paint, now));
            Check.Equal(Flips.Refusal.OneKitchen, Flips.Renovate(p, id, Renovation.LuxuryKitchen, now));
            var f = Flips.Owned(p, id);
            var q = Flips.Quote(p, f, now);
            Check.Equal(q.SalePrice - q.BoughtFor - q.RenoSpent - q.Holding - q.SellingCosts, q.Profit);
            Check.Equal((int)Math.Round(Flips.HoldingPerHour(offer.House) * (now - (week * BusinessWeek.WeekSeconds + 1)) / 60.0, MidpointRounding.AwayFromZero), q.Holding);
            Check.Greater(q.Profit, 0, $"a sensible flip in a normal market makes money ({q.Profit})");
            Check.Near((double)q.Profit / q.CashIn, q.Roi, 1e-9);
            int before = p.Credits;
            var sold = Flips.Sell(p, id, now, out _).Value;
            Check.Equal(before + sold.SalePrice - sold.SellingCosts - sold.Holding, p.Credits);
            Check.Equal(1, p.Round7.Hustle.FlipsSold);
            Check.Equal(sold.Profit, p.Round7.Hustle.FlipProfit);
            Check.Equal(sold.Profit, Dashboard.Hustle(p.Round7.Hustle, p.Life.Day, (int)HustleKind.Flips));
            Check.Null(Flips.Owned(p, id));
        }

        public void TestOverImprovingAndHoldingCostsLose()
        {
            var h = Flips.Find("wharf17").Value;
            var f = new FlipHouse { House = h.Id, Condition = 0.75, BoughtFor = 15_000 };
            double worth = Flips.Worth(h, f, out double raw);
            f.Done = (1 << (int)Renovation.Paint) | (1 << (int)Renovation.LuxuryKitchen) | (1 << (int)Renovation.Landscaping);
            worth = Flips.Worth(h, f, out raw);
            Check.Equal((double)h.Ceiling, worth, "capped at what buyers here pay");
            Check.Greater(raw, worth, "value lost to over-improving");
            var p = Player();
            p.Round7.Hustle.Flips.Add(f);
            var q = Flips.Quote(p, f, 0);
            Check.Greater(q.OverImproved, 0);
            // A luxury kitchen in a cheap street adds less than it costs.
            var bare = new FlipHouse { House = h.Id, Condition = 0.75 };
            var lux = new FlipHouse { House = h.Id, Condition = 0.75, Done = 1 << (int)Renovation.LuxuryKitchen };
            Check.Less(Flips.Worth(h, lux, out _) - Flips.Worth(h, bare, out _), Flips.Cost(h, Renovation.LuxuryKitchen));
            // Paint is the best value per credit.
            Check.Greater(Flips.ValueShare(Renovation.Paint, false) / Flips.CostShare(Renovation.Paint), Flips.ValueShare(Renovation.LuxuryKitchen, false) / Flips.CostShare(Renovation.LuxuryKitchen));
            // A roof matters only when it leaks.
            Check.Greater(Flips.ValueShare(Renovation.Roof, true), Flips.CostShare(Renovation.Roof));
            Check.Less(Flips.ValueShare(Renovation.Roof, false), Flips.CostShare(Renovation.Roof));
            // Holding costs grow with time.
            var q1 = Flips.Quote(p, f, 600);
            var q2 = Flips.Quote(p, f, 6000);
            Check.Greater(q2.Holding, q1.Holding);
        }

        public void TestFlipLimitsAndCash()
        {
            var p = Player(500);
            var offers = Flips.Listings(2);
            Check.Equal(Flips.Refusal.NotEnoughCredits, Flips.Buy(p, offers[0], 0));
            p.Credits = 1_000_000;
            Check.Null(Flips.Buy(p, offers[0], 0));
            Check.Null(Flips.Buy(p, offers[1], 0));
            Check.Equal(Flips.Refusal.TooMany, Flips.Buy(p, offers[2], 0));
            Check.Greater(p.NetWorth, 1_000_000 - offers[0].Asking - offers[1].Asking, "flips count toward net worth");
        }

        // MARK: Phase 22: the food truck

        public void TestTheTruckComesWithTheBusiness()
        {
            var p = Player();
            Check.Equal(FoodTruck.Refusal.NoBusiness, FoodTruck.IssueTruck(p));
            Own(p, PropertyID.TacoTruck);
            Check.Equal(-1, FoodTruck.TruckSlot(p));
            Check.Null(FoodTruck.IssueTruck(p));
            Check.True(FoodTruck.TruckSlot(p) > 0 && p.Garage[FoodTruck.TruckSlot(p)].Model == VehicleID.Ridgeback);
            int cars = p.Garage.Count;
            FoodTruck.IssueTruck(p);
            Check.Equal(cars, p.Garage.Count, "one truck");
        }

        public void TestRestockingAndAnEventSale()
        {
            var p = Player();
            Own(p, PropertyID.TacoTruck);
            p.Credits = 100;
            Check.Equal(25, FoodTruck.Restock(p, 60, 0, out var why), "as far as the cash goes");
            Check.Null(why);
            Check.Equal(0, p.Credits);
            p.Credits = 1000;
            Check.Equal(FoodTruck.MaxStock - 25, FoodTruck.Restock(p, 500, 0, out _), "as far as the fridge goes");
            Check.Equal(0, FoodTruck.Restock(p, 5, 0, out why));
            Check.Equal(FoodTruck.Refusal.Full, why);
            var plaza = FoodTruck.Spots[1];
            var ev = new TruckEvent();
            Check.Equal(FoodTruck.Refusal.NoTruck, ev.Start(p, plaza.At, 0, 12f, false));
            Check.Equal(FoodTruck.Refusal.Closed, ev.Start(p, plaza.At, 0, 18f, true), "the lunch crowd is gone");
            Check.Equal(FoodTruck.Refusal.NotAtSpot, ev.Start(p, LifeSpots.P(5, 5), 0, 12f, true));
            Check.Equal(FoodTruck.Refusal.NotParked, ev.Start(p, plaza.At, 50, 12f, true));
            Check.Null(ev.Start(p, plaza.At, 0, 12f, true));
            int credits = p.Credits;
            for (int i = 0; i < 60 * 30; i++) ev.Step(p, plaza.At, 0, 12f, false, 1 / 60.0, 5);
            int expected = (int)Math.Floor(FoodTruck.Customers(1, p.Life, false) * 30 / 60.0 + 1e-6);
            Check.True(Math.Abs(ev.Sold - expected) <= 1, $"sold {ev.Sold}, about {expected}");
            Check.Greater(FoodTruck.Customers(1, p.Life, false), FoodTruck.UsualCustomers, "events beat the usual corner");
            Check.Equal(ev.Sold * FoodTruck.PortionPrice, ev.Revenue);
            ev.Step(p, plaza.At + new Vec2(500, 0), 60, 12f, false, 1 / 60.0, 6);
            Check.False(ev.Open, "driving off closes the hatch");
            Check.Equal(credits + ev.Revenue, p.Credits);
            Check.Equal(ev.Revenue - ev.Sold * FoodTruck.PortionCost, ev.Margin);
            Check.Equal(FoodTruck.MaxStock - ev.Sold, p.Round7.Hustle.TruckStock);
            Check.Equal(ev.Revenue, Dashboard.Income(p.Round7.Hustle, p.Life.Day, (int)PropertyID.TacoTruck));
            Check.Equal(1, p.Round7.Hustle.TruckEvents);
        }

        public void TestSellingOutAndTheMarketWeek()
        {
            var p = Player();
            Own(p, PropertyID.TacoTruck);
            FoodTruck.Restock(p, 5, 0, out _);
            var beach = FoodTruck.Spots[0];
            var ev = new TruckEvent();
            Check.Null(ev.Start(p, beach.At, 0, 12f, true));
            for (int i = 0; i < 60 * 60 && ev.Open; i++) ev.Step(p, beach.At, 0, 12f, false, 1 / 60.0, 1);
            Check.True(ev.SoldOut && !ev.Open && ev.Sold == 5, "sold out: the queue walks away");
            double normal = FoodTruck.Customers(0, p.Life, false);
            Check.Near(normal * 0.5, FoodTruck.Customers(0, p.Life, true), 1e-9, "rain empties the beach");
            Check.Near(FoodTruck.Customers(1, p.Life, false), FoodTruck.Customers(1, p.Life, true), 1e-9, "the plaza is covered");
            p.Life.MarketWeek = 1; p.Life.Market = MarketKind.FestivalWeek;
            Check.Near(normal * 1.4, FoodTruck.Customers(0, p.Life, false), 1e-9, "festival week");
            Check.True(FoodTruck.Spots[2].OpenAt(23f) && FoodTruck.Spots[2].OpenAt(2f) && !FoodTruck.Spots[2].OpenAt(12f), "the night meet wraps midnight");
        }

        // MARK: Phase 18: street soccer

        public void TestKicks()
        {
            Check.Equal(KickResult.Goal, StreetSoccer.Kick(-0.85, 0.2, 0.7, 1), "far corner, keeper went the other way");
            Check.Equal(KickResult.Saved, StreetSoccer.Kick(-0.6, 0.3, 0.4, -1), "soft, at the keeper");
            Check.Equal(KickResult.Goal, StreetSoccer.Kick(-0.85, 0.85, 0.7, -1), "top corner beats a diving keeper");
            Check.Equal(KickResult.Over, StreetSoccer.Kick(0, 0.7, 1.0, 1), "blasted");
            Check.Equal(KickResult.Wide, StreetSoccer.Kick(1.2, 0.2, 0.6, 0));
            Check.Equal(KickResult.Post, StreetSoccer.Kick(0.98, 0.2, 0.6, 0));
            Check.Equal(KickResult.Saved, StreetSoccer.Kick(0, 0.3, 0.7, 0), "straight at him");
            Check.Near(0, StreetSoccer.PowerMeter(0), 1e-9);
            Check.Near(1, StreetSoccer.PowerMeter(0.7), 1e-9);
            var a = new Shootout(7); var b = new Shootout(7);
            for (int i = 0; i < StreetSoccer.Kicks; i++) { a.Aim(-0.8, 0.3); b.Aim(-0.8, 0.3); Check.Equal(a.ShootWith(0.7), b.ShootWith(0.7)); }
            Check.True(a.Done);
            Check.Equal(KickResult.Wide, a.ShootWith(0.7), "no sixth kick");
        }

        public void TestShootoutPrizesAreCapped()
        {
            var p = Player(0);
            Check.Equal(5 * 8 + 30, StreetSoccer.RecordShootout(p, 1, 5, 5, 0));
            Check.Equal(4 * 8, StreetSoccer.RecordShootout(p, 1, 4, 5, 0), "no daily-best bonus");
            Check.Equal(StreetSoccer.DailyCap - 70 - 32, StreetSoccer.RecordJuggle(p, 1, 18, 0), "18 touches + 30, capped at 120 a day");
            Check.Equal(StreetSoccer.DailyCap, p.Round7.Hustle.SoccerPaidToday);
            Check.Equal(0, StreetSoccer.RecordShootout(p, 1, 5, 5, 0), "nothing more today");
            Check.Equal(StreetSoccer.DailyCap, p.Credits);
            Check.Greater(StreetSoccer.RecordShootout(p, 2, 3, 5, 0), 0, "a new day");
            Check.Equal(5, p.Round7.Hustle.PenaltyBest);
            Check.Equal(18, p.Round7.Hustle.JuggleBest);
        }

        public void TestJuggleTiming()
        {
            var j = new Juggle();
            for (int k = 0; k < 10; k++)
            {
                j.Advance(j.Interval);
                Check.True(j.Tap(), $"touch {k + 1} on time");
            }
            Check.Equal(10, j.Touches);
            Check.Equal(10, j.Perfects);
            Check.Less(j.Interval, Juggle.FirstInterval, "it speeds up");
            j.Advance(j.Interval * 0.3);
            Check.False(j.Tap(), "too early");
            Check.True(j.Done);
            var k2 = new Juggle();
            k2.Advance(Juggle.FirstInterval + Juggle.Window + 0.01);
            Check.True(k2.Done, "let it drop");
            Check.Near(0, new Juggle().Height, 1e-9);
        }

        public void TestClinicPaysOncePerDayAndWordOfMouth()
        {
            var p = Player(0);
            var c = new Clinic(5);
            for (int i = 0; i < Clinic.Calls; i++) c.Call(c.Current);
            Check.True(c.Done);
            Check.Equal(Clinic.Calls, c.Score);
            int players = Clinic.Players(p.Round7.Hustle.ClinicRep);
            var (fees, tips, profit) = Clinic.Earnings(players, c.Score);
            Check.Equal(players * Clinic.FeePerPlayer, fees);
            Check.Equal(players * Clinic.TipPerPlayer, tips);
            Check.Equal(fees + tips - Clinic.Permit, profit);
            Check.Equal(profit, Clinic.Record(p, 3, c.Score, 0));
            Check.Equal(profit, p.Credits);
            Check.Equal(0, Clinic.Record(p, 3, 8, 0), "once a day");
            Check.Greater(p.Round7.Hustle.ClinicRep, 30, "a good session spreads the word");
            Check.Greater(Clinic.Players(100), Clinic.Players(0));
            var bad = Player(0);
            Clinic.Record(bad, 1, 1, 0);
            Check.Less(bad.Round7.Hustle.ClinicRep, 30);
            var miss = new Clinic(5);
            miss.Advance(Clinic.CallSeconds + 0.01);
            Check.Equal(1, miss.Index, "too slow counts as a miss");
            Check.Equal(0, miss.Score);
        }

        // MARK: Phase 19: skate comps

        public void TestJudgesRewardPointsAndVariety()
        {
            double low = SkateComp.Judge(800, 1, 0, 0, 1), mid = SkateComp.Judge(2500, 1, 0, 0, 1), high = SkateComp.Judge(6000, 1, 0, 0, 1);
            Check.True(low < mid && mid < high);
            Check.Greater(SkateComp.Judge(2500, 2, 2, 3, 1), SkateComp.Judge(2500, 3, 0, 0, 1) + 4, "variety counts");
            var judges = new double[3];
            double avg = SkateComp.Judge(3000, 1, 1, 1, 9, judges);
            Check.Near((judges[0] + judges[1] + judges[2]) / 3, avg, 0.051);
            foreach (var j in judges) Check.True(j >= 0 && j <= 100 && Math.Abs(j - avg) < 5);
            Check.True(SkateComp.Judge(6000, 1, 1, 1, 3) > SkateComp.Rivals.Max(r => r.Skill + r.Spread), "a great line beats everyone");
        }

        public void TestACompIsEnteredSkatedAndFiled()
        {
            var p = Player(1000);
            Check.Null(SkateComp.Enter(p, 4, 0));
            Check.Equal(1000 - SkateComp.EntryFee, p.Credits);
            Check.Equal(SkateComp.Refusal.AlreadyEntered, SkateComp.Enter(p, 4, 0));
            var h = p.Round7.Hustle;
            Check.True(SkateComp.Skating(h, 4));
            SkateComp.RecordRun(p, 4, 1200, 1, 0, 1, 0);
            SkateComp.RecordRun(p, 4, 7000, 3, 2, 4, 0);
            Check.False(h.CompFiled);
            SkateComp.RecordRun(p, 4, 900, 0, 0, 0, 0);
            Check.True(h.CompFiled);
            Check.Equal(1, h.CompPlace, "the 7,000 line wins");
            Check.Equal(1000 - SkateComp.EntryFee + SkateComp.Prize(1), p.Credits);
            Check.Equal(SkateComp.Pool / 2, SkateComp.Prize(1));
            Check.Equal(10, h.SeasonPoints);
            Check.Equal(1, h.CompWins);
            Check.Equal(SkateComp.Prize(1) - SkateComp.EntryFee, Dashboard.Hustle(h, p.Life.Day, (int)HustleKind.SkateComps));
            Check.Equal(-1.0, SkateComp.RecordRun(p, 4, 9000, 1, 1, 1, 0), "no fourth run");
            var table = SkateComp.Table(4, SkateComp.Best(h));
            Check.Equal(6, table.Count);
            for (int i = 1; i < table.Count; i++) Check.True(table[i - 1].Best >= table[i].Best, "best first");
            Check.True(table[0].IsPlayer);
            // A weak comp: no prize, a loss of the entry fee, a few points.
            var q = Player(1000);
            SkateComp.Enter(q, 5, 0);
            for (int i = 0; i < 3; i++) SkateComp.RecordRun(q, 5, 300, 0, 0, 0, 0);
            Check.Equal(6, q.Round7.Hustle.CompPlace);
            Check.Equal(1000 - SkateComp.EntryFee, q.Credits);
            Check.Equal(1, q.Round7.Hustle.SeasonPoints);
            Check.Equal(SkateComp.Rivals.Length, Enumerable.Range(0, SkateComp.Rivals.Length).Count(r => SkateComp.RivalSeasonPoints(5, r, q.Round7.Hustle) > 0));
        }

        public void TestRivalsAreFixedForTheWeek()
        {
            for (int r = 0; r < SkateComp.Rivals.Length; r++)
            {
                Check.Equal(SkateComp.RivalBest(3, r), SkateComp.RivalBest(3, r));
                var rv = SkateComp.Rivals[r];
                Check.True(SkateComp.RivalBest(3, r) <= rv.Skill + rv.Spread + 0.05 && SkateComp.RivalBest(3, r) >= rv.Skill - rv.Spread - 0.05);
            }
        }

        // MARK: Phase 24: the dashboard

        public void TestDashboardDaysRollOver()
        {
            var p = Player();
            var h = p.Round7.Hustle;
            p.Life.Day = 3;
            Dashboard.AddBusiness(p, PropertyID.CarWash, 500, 200);
            Dashboard.AddHustle(p, HustleKind.Rideshare, 120);
            Dashboard.AddHustle(p, HustleKind.Flips, -900);
            Check.Equal(500, Dashboard.Income(h, 3));
            Check.Equal(300, Dashboard.Profit(h, 3, (int)PropertyID.CarWash));
            Check.Equal(-780, Dashboard.Hustle(h, 3));
            Check.Equal(0, Dashboard.Income(h, 2));
            p.Life.Day = 3 + Dashboard.Days;
            Dashboard.AddBusiness(p, PropertyID.CarWash, 50, 0);
            Check.Equal(50, Dashboard.Income(h, 3 + Dashboard.Days), "the ring slot was reused");
            Check.Equal(0, Dashboard.Income(h, 3), "and the old day is gone");
            Check.Equal(120, h.HustleTotals[(int)HustleKind.Rideshare], "lifetime totals keep it");
            Dashboard.Window(h, 3 + Dashboard.Days, -1, out int inc, out int costs, out int hustle);
            Check.Equal(50, inc);
            Check.True(Dashboard.Scale(h, 3 + Dashboard.Days, -1) >= 50);
        }

        public void TestSteadyStateIsAllocationFree()
        {
            var p = Player();
            p.Life.Day = 2;
            Dashboard.AddBusiness(p, PropertyID.CarWash, 500, 200);
            var h = p.Round7.Hustle;
            var shift = new RideShift();
            shift.GoOnline(1);
            var inp = Input(LifeSpots.P(40, 30), 0);
            inp.InOwnCar = false;
            var busy = new RideShift();
            busy.GoOnline(2);
            var busyInput = Input(LifeSpots.P(40, 30), 30, 12.8);
            busyInput.Busy = true;
            Own(p, PropertyID.TacoTruck);
            FoodTruck.Restock(p, 80, 0, out _);
            var ev = new TruckEvent();
            ev.Start(p, FoodTruck.Spots[1].At, 0, 12f, true);
            var juggle = new Juggle();
            var o = Properties.Owned(PropertyID.TacoTruck, p);
            // Warm up, then measure.
            for (int i = 0; i < 10; i++) { shift.Step(p, D, inp, 1); busy.Step(p, D, busyInput, 1); Dashboard.Scale(h, 2, -1); Fuel.Spec(VehicleID.Arc); Fuel.Stations.Count.ToString(); FoodTruck.Spots.Count.ToString(); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            int sum = 0;
            for (int i = 0; i < 1000; i++)
            {
                shift.Step(p, D, inp, 1);
                for (int day = 0; day < Dashboard.Days; day++) sum += Dashboard.Income(h, day, -1) + Dashboard.Costs(h, day, 1) + Dashboard.Hustle(h, day, -1);
                sum += Dashboard.Scale(h, 2, -1);
                juggle.Advance(0.0001);
                sum += (int)Fuel.SpeedScale(p.Garage[0]);
                sum += (int)Fuel.Burn(p.Garage[0], 0.00001) + (int)Fuel.Spec(VehicleID.Arc).CostPerKm + (Fuel.IsElectric(VehicleID.Ridgeback) ? 1 : 0);
                sum += Fuel.StationAt(LifeSpots.P(40, 30)) + FoodTruck.SpotAt(LifeSpots.P(40, 30), 12f);
                busy.Step(p, D, busyInput, 1);
            }
            for (int i = 0; i < 30; i++) ev.Step(p, FoodTruck.Spots[1].At, 0, 12f, false, 1 / 600.0, 1);
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Check.Equal(0L, used, $"per-frame hustle code allocated {used} bytes ({sum})");
        }

        // MARK: Schema 5

        static PlayerProgress Busy()
        {
            var p = Player(100_000);
            p.Life.Day = 4;
            Own(p, PropertyID.TacoTruck);
            Own(p, PropertyID.Arcade);
            FoodTruck.IssueTruck(p);
            FoodTruck.Restock(p, 30, 0, out _);
            Staffing.Hire(p, PropertyID.Arcade, 2, 0);
            Staffing.Hire(p, PropertyID.TacoTruck, 0, 0);
            Ride(p, 11);
            StreetSoccer.RecordShootout(p, 4, 3, 5, 0);
            StreetSoccer.RecordJuggle(p, 4, 12, 0);
            Clinic.Record(p, 4, 7, 0);
            SkateComp.Enter(p, 0, 0);
            SkateComp.RecordRun(p, 0, 2000, 1, 1, 0, 0);
            var offer = Flips.Listings(0)[0];
            Flips.Buy(p, offer, 0);
            Flips.Renovate(p, offer.House.Id, Renovation.Paint, 0);
            p.Garage[0].Fuel = 0.42;
            Fuel.Refuel(p, 0, 1, out _);
            p.Garage[0].Fuel = 0.37;
            Fuel.Tow(p, LifeSpots.P(10, 10), out _);
            return p;
        }

        public void TestSchema5RoundTrip()
        {
            var p = Busy();
            var json = SaveCodec.Encode(p);
            Check.True(json.Contains("\"round7\"") && json.Contains("\"hustle\""));
            var back = SaveCodec.Decode(json);
            Check.Equal(5, back.SchemaVersion);
            var a = p.Round7.Hustle; var b = back.Round7.Hustle;
            Same(a.Ratings, b.Ratings, "Ratings");
            Check.Equal(a.RideLifetime.Fares, b.RideLifetime.Fares);
            Check.Equal(a.RideLifetime.Rides, b.RideLifetime.Rides);
            Check.Near(a.RideLifetime.Km, b.RideLifetime.Km, 0.001);
            Check.Equal(a.LastShift.Tips, b.LastShift.Tips);
            Check.Equal(a.PenaltyBest, b.PenaltyBest);
            Check.Equal(a.JuggleDailyBest, b.JuggleDailyBest);
            Check.Equal(a.SoccerPaidToday, b.SoccerPaidToday);
            Check.Equal(a.ClinicRep, b.ClinicRep);
            Check.Equal(a.ClinicDay, b.ClinicDay);
            Check.Equal(a.CompWeek, b.CompWeek);
            Check.Equal(a.CompRuns, b.CompRuns);
            Check.Near(a.CompScores[0], b.CompScores[0], 0.001);
            Check.Equal(a.Flips.Count, b.Flips.Count);
            Check.Equal(a.Flips[0].House, b.Flips[0].House);
            Check.Equal(a.Flips[0].Working, b.Flips[0].Working);
            Check.Equal(a.Flips[0].BoughtFor, b.Flips[0].BoughtFor);
            Check.Equal(a.Flips[0].RenoSpent, b.Flips[0].RenoSpent);
            Check.Equal(a.Flips[0].BadRoof, b.Flips[0].BadRoof);
            Same(a.FlipsTaken, b.FlipsTaken, "FlipsTaken");
            Check.Equal(a.Staff.Count, b.Staff.Count);
            Check.Equal(a.Staff[0].Business, b.Staff[0].Business);
            Check.Equal(a.Staff[1].Pay, b.Staff[1].Pay);
            Check.Equal(a.Hires, b.Hires);
            Check.Equal(a.TruckStock, b.TruckStock);
            Check.True(b.TruckIssued);
            Check.Equal(a.TruckFoodCost, b.TruckFoodCost);
            Check.Equal(a.Refuels, b.Refuels);
            Check.Equal(a.FuelSpent, b.FuelSpent);
            Check.Equal(a.Tows, b.Tows);
            Same(a.DashDay, b.DashDay, "DashDay");
            Same(a.DashIncome, b.DashIncome, "DashIncome");
            Same(a.DashCosts, b.DashCosts, "DashCosts");
            Same(a.DashHustle, b.DashHustle, "DashHustle");
            Same(a.HustleTotals, b.HustleTotals, "HustleTotals");
            Check.Near(0.37, back.Garage[0].Fuel, 1e-9, "the tank is saved");
            Check.Near(1, back.Garage[back.Garage.Count - 1].Fuel, 1e-9);
            Check.False(SaveCodec.Encode(new PlayerProgress()).Contains("\"fuel\":1"), "a full tank isn't written");
            Check.Equal(Json.Write(HustleCodec.Encode(p.Round7.Hustle)), Json.Write(HustleCodec.Encode(back.Round7.Hustle)), "a second round trip of the hustle block is identical");
        }

        public void TestSchema4SavesMigrate()
        {
            var old = Player(5000);
            Own(old, PropertyID.TacoTruck);
            old.Garage.Add(new OwnedVehicle(VehicleID.Ridgeback));
            var json = SaveCodec.Encode(old);
            // Make it a schema-4 save: no round7 block, no fuel.
            var d = Json.ParseObject(json);
            d.Remove("round7");
            d["schemaVersion"] = 4.0;
            var v4 = Json.Write(d);
            var p = SaveCodec.Decode(v4);
            Check.Equal(PlayerProgress.CurrentSchema, p.SchemaVersion);
            Check.Equal(0, p.Round7.Hustle.Ratings.Count);
            Check.Equal(-1, p.Round7.Hustle.CompWeek);
            Check.True(p.Round7.Hustle.TruckIssued, "a taco truck owner with a van already has the truck");
            foreach (var car in p.Garage) Check.Near(1, car.Fuel, 1e-9, "full tanks");
            Check.Equal(Dashboard.Days, p.Round7.Hustle.DashDay.Length);
            Check.Equal(5000 - PropertyID.TacoTruck.Spec().Price, p.Credits);
            // The Swift import gets a fresh block too.
            var swift = SaveCodec.ImportSwift("{\"schemaVersion\":4,\"credits\":12}");
            Check.True(swift.Round7 != null && swift.Round7.Hustle != null);
            Check.Near(1, swift.Garage[0].Fuel, 1e-9);
        }

        public void TestDamagedRound7BlocksAreSafe()
        {
            var good = SaveCodec.Encode(Busy());
            var d = Json.ParseObject(good);
            d["round7"] = new Dictionary<string, object>
            {
                ["hustle"] = new Dictionary<string, object>
                {
                    ["ride"] = new Dictionary<string, object> { ["ratings"] = new List<object> { 9.0, 0.0, 4.0, "x" }, ["lifetime"] = "nope" },
                    ["soccer"] = new Dictionary<string, object> { ["paidToday"] = 99999.0, ["clinicRep"] = 500.0 },
                    ["comp"] = new Dictionary<string, object> { ["runs"] = 77.0, ["scores"] = new List<object> { 999.0, double.NaN } },
                    ["flips"] = new Dictionary<string, object> { ["owned"] = new List<object> { new Dictionary<string, object> { ["house"] = "castle" }, 3.0 } },
                    ["staff"] = new Dictionary<string, object> { ["people"] = new List<object> { new Dictionary<string, object> { ["business"] = "spaceport" } } },
                    ["truck"] = new Dictionary<string, object> { ["stock"] = 1e9 },
                    ["dash"] = new Dictionary<string, object> { ["days"] = new List<object> { 1.0 }, ["income"] = "bad" },
                },
            };
            var p = SaveCodec.Decode(Json.Write(d));
            var h = p.Round7.Hustle;
            Same(new List<int> { 4 }, h.Ratings, "ratings");
            Check.Equal(StreetSoccer.DailyCap, h.SoccerPaidToday);
            Check.Equal(100, h.ClinicRep);
            Check.Equal(SkateComp.Runs, h.CompRuns);
            Check.Near(100, h.CompScores[0], 1e-9);
            Check.Equal(0, h.Flips.Count);
            Check.Equal(0, h.Staff.Count);
            Check.Equal(FoodTruck.MaxStock, h.TruckStock);
            Check.Equal(1, h.DashDay[0]);
            Check.Equal(-1, h.DashDay[1]);
            d["round7"] = "garbage";
            var q = SaveCodec.Decode(Json.Write(d));
            Check.True(q.Round7 != null && q.Round7.Hustle.Ratings.Count == 0, "a broken block starts fresh");
        }

        public void TestCloneIsDeep()
        {
            var p = Busy();
            var c = p.Clone();
            c.Round7.Hustle.Ratings.Add(1);
            c.Round7.Hustle.Flips[0].RenoSpent = 1;
            c.Round7.Hustle.Staff[0].Morale = 0;
            c.Round7.Hustle.DashIncome[0] = 12345;
            c.Garage[0].Fuel = 0;
            Check.NotEqual(p.Round7.Hustle.Ratings.Count, c.Round7.Hustle.Ratings.Count);
            Check.NotEqual(1, p.Round7.Hustle.Flips[0].RenoSpent);
            Check.NotEqual(0.0, p.Round7.Hustle.Staff[0].Morale);
            Check.NotEqual(12345, p.Round7.Hustle.DashIncome[0]);
            Check.NotEqual(0.0, p.Garage[0].Fuel);
        }
    }
}
