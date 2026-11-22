using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 phone pages: GULLWAY (the ride-hail driver app: go online, the request, the shift's earnings breakdown and
    /// what it teaches), HUSTLE (fuel and the stations, the taco truck's stock and event spots, the weekly skate comp,
    /// street soccer and the clinic), FLIPS (houses for sale this week, renovations, the sale quote with profit, ROI and
    /// over-improving, the market cycle), and in the Business app the dashboard (charts of the last seven business days)
    /// and the staff cards. Registered in PhoneUI's app list and switch.
    /// </summary>
    public sealed partial class PhoneUI
    {
        HustleChart businessChart, hustleChart;
        int dashBusiness = -1;
        float hustleRefresh;
        UnityEngine.UI.Text rideLive;
        RideShift.Stage rideShown = (RideShift.Stage)(-1);

        /// <summary>Bars the dashboard drew last refresh (the smoke test reads it), or -1 when it isn't on screen.</summary>
        public int DashboardBars => businessChart == null ? -1 : businessChart.BarsDrawn + (hustleChart?.BarsDrawn ?? 0);

        void TickHustlePages(float dt)
        {
            hustleRefresh -= dt;
            if (hustleRefresh > 0) return;
            hustleRefresh = 0.5f;
            var p = game.Session.Progress;
            if (Current == App.Business && businessChart != null)
            {
                businessChart.Draw(p.Round7.Hustle, p.Life.Day, dashBusiness);
                hustleChart?.Draw(p.Round7.Hustle, p.Life.Day, -1);
            }
            if (Current == App.Rideshare && game.Ride != null && game.Ride.Now != rideShown) Open(App.Rideshare);
        }

        /// <summary>Forgets page widgets when another page opens (called from Open).</summary>
        void ClearHustlePage()
        {
            businessChart = hustleChart = null;
            rideLive = null;
            rideShown = (RideShift.Stage)(-1);
        }

        static string Stars(double rating)
        {
            int full = (int)Math.Round(rating, MidpointRounding.AwayFromZero);
            return new string('*', Math.Max(0, Math.Min(5, full))) + new string('.', 5 - Math.Max(0, Math.Min(5, full)));
        }

        // MARK: Gullway

        void BuildRideshare()
        {
            title.text = Rideshare.AppName.ToUpperInvariant();
            var p = game.Session.Progress;
            var h = p.Round7.Hustle;
            var ride = game.Ride;
            rideShown = ride.Now;
            float hour = game.Hour;
            bool rain = game.Weather.Raining;
            double surge = Rideshare.Surge(hour, p.Life.Day, rain);
            var top = Card(Ui.Gold);
            Ui.Heading(top, $"{Rideshare.AppName}  ·  driver", Ui.Gold, 32);
            Ui.Fact(top, "Your rating", h.Ratings.Count == 0 ? "new driver (5.00)" : $"{Stars(h.DriverRating)}  {h.DriverRating:0.00} from {h.Ratings.Count} rides", Ui.Gold);
            Ui.Fact(top, "Status", ride.Online ? (ride.Paused ?? ride.Now.ToString()) : "offline", ride.Online ? Ui.Good : Ui.Dim);
            Ui.Fact(top, "Surge right now", surge > 1 ? $"×{surge:0.0} ({Rideshare.SurgeWhy(hour, p.Life.Day, rain)})" : "none (×1.0)", surge > 1 ? Ui.Sunset : Ui.Cream);
            Ui.Body(top, $"Fares are set up front: {Ui.Credits(Rideshare.BaseFare)} + {Ui.Credits(Rideshare.PerKm)} a km + {Ui.Credits(Rideshare.PerMinute)} an expected minute, times the surge. {Rideshare.AppName} keeps {Rideshare.FeeShare * 100:0}% of each fare; tips are all yours. Riders rate smooth driving, a sensible pace, no crashes and a clean car.", 20);
            if (!ride.Online)
                Ui.Button(pageContent, "GO ONLINE", Ui.Good, () => { Say(game.GoOnline()); Open(App.Rideshare); }, 30, 78);
            else
            {
                if (ride.Now == RideShift.Stage.Offered)
                {
                    var r = ride.Request;
                    var c = Card(Ui.Gold);
                    Ui.Heading(c, $"Request: {r.Rider}", Ui.Gold, 28);
                    Ui.Fact(c, "From → to", $"{r.PickupName} ({r.FromArea}) → {r.DropName} ({r.ToArea})", Ui.Cream, 21);
                    Ui.Fact(c, "Trip", $"{r.Km:0.00} km, about {r.Eta:0} s", Ui.Cream, 22);
                    Ui.Fact(c, "Fare (before the fee)", Ui.Credits(r.Fare) + (r.Surge > 1 ? $" incl. ×{r.Surge:0.0} surge" : ""), Ui.Good, 22);
                    Ui.Fact(c, "You'd get (before tips, fuel, wear)", Ui.Credits(r.Fare - Rideshare.Fee(r.Fare)), Ui.Gold, 22);
                    var row = Ui.Row(c, 66, 12);
                    Ui.Size(Ui.Button(row.transform, "ACCEPT", Ui.Good, () => { game.AcceptRide(); Close(); }, 26, 62).Rt, -1, -1, 1);
                    Ui.Size(Ui.Button(row.transform, "PASS", Ui.Cream, () => { game.DeclineRide(); Open(App.Rideshare); }, 26, 62).Rt, -1, -1, 1);
                }
                else if (ride.Target != null)
                {
                    var c = Card(Ui.Teal);
                    Ui.Heading(c, ride.Now == RideShift.Stage.Riding ? $"On a ride to {ride.Request.DropName}" : $"Picking up {ride.Request.Rider}", Ui.Teal, 26);
                    Ui.Button(c, "CANCEL RIDE", Ui.Danger, () => { game.CancelRide(); Open(App.Rideshare); }, 24, 62);
                }
                Ui.Button(pageContent, "GO OFFLINE (END SHIFT)", Ui.Sunset, () => { Say(game.GoOffline()); Open(App.Rideshare); }, 28, 74);
            }
            Shift(ride.Online ? "This shift so far" : "Last shift", ride.Online ? ride.Totals : h.LastShift);
            var life = Card(Ui.Dim);
            var lt = h.RideLifetime;
            Ui.Heading(life, $"All time: {lt.Rides} rides over {h.Shifts} shifts", Ui.Cream, 26);
            Ui.Fact(life, "Take-home · per business hour", $"{Ui.Credits(lt.TakeHome)} · {Ui.Credits((int)Math.Round(lt.PerHour))}", lt.TakeHome >= 0 ? Ui.Good : Ui.Danger, 22);
            Ui.Fact(life, "Paid out · of which tips", $"{Ui.Credits(lt.PaidOut)} · {Ui.Credits(lt.Tips)}", Ui.Cream, 22);
            Ui.Fact(life, "Kilometres while online", $"{lt.Km:0.0} km", Ui.Cream, 22);
            Ui.Heading(pageContent, "What driving teaches", Ui.Magenta, 30);
            Lesson("Gross isn't take-home", "What riders pay is gross. The app's fee comes off first, then the car's running costs: fuel you burn and wear on tyres, brakes and oil. What's left is what you really earned.", lt.Rides > 0);
            Lesson("Your car is your equipment", "Wear is a cost even though you pay it later at the mechanic. Driving to pickups and between rides costs fuel and wear too, with nobody paying a fare.", lt.Km > 0);
            Lesson("Surge is supply and demand", "When lots of people want rides (evenings, weekends, rain) and few drivers are out, fares go up. Choosing when you work is part of the job.", false);
            Lesson("Ratings are your reputation", "A good rating brings requests faster and bigger tips. A crash or a filthy car costs stars, and stars cost money.", h.Ratings.Count > 0);
            Ui.Body(pageContent, "These are this game's own rules. Real ride-hail apps set their own fees and pay rules, and they change.", 18);
        }

        void Shift(string heading, ShiftTotals t)
        {
            var c = Card(Ui.Good);
            Ui.Heading(c, $"{heading}: {t.Rides} rides", Ui.Good, 28);
            if (t.Rides == 0 && t.Seconds < 1) { Ui.Body(c, "No rides yet.", 21); return; }
            Ui.Fact(c, "Fares", Ui.Credits(t.Fares), Ui.Cream, 22);
            Ui.Fact(c, "+ Tips", Ui.Credits(t.Tips), Ui.Good, 22);
            Ui.Fact(c, $"− {Rideshare.AppName}'s fee ({Rideshare.FeeShare * 100:0}%)", Ui.Credits(t.Fee), Ui.Danger, 22);
            Ui.Fact(c, $"− Fuel burned ({t.Km:0.00} km)", Ui.Credits(t.Fuel), Ui.Danger, 22);
            Ui.Fact(c, "− Wear on the car", Ui.Credits(t.Wear), Ui.Danger, 22);
            Ui.Fact(c, "= Take-home", Ui.Credits(t.TakeHome), t.TakeHome >= 0 ? Ui.Gold : Ui.Danger, 26);
            Ui.Fact(c, "Per business hour", $"{Ui.Credits((int)Math.Round(t.PerHour))} ({t.Hours:0.0} h online)", Ui.Teal, 22);
            if (t.Rides > 0) Ui.Fact(c, "Average stars", $"{t.Rating:0.0}", Ui.Gold, 22);
            var taco = PropertyID.TacoTruck.Spec();
            Ui.Body(c, $"Compare: a level-1 {taco.Name.ToLowerInvariant()} makes about {Ui.Credits((int)Math.Round(taco.ProfitPerHour))} profit per business hour while you do something else. Driving pays only while you drive.", 19);
        }

        // MARK: Hustle

        void BuildHustle()
        {
            var p = game.Session.Progress;
            var h = p.Round7.Hustle;
            double now = game.Session.Now;
            FuelCard(p);
            TruckCard(p, h);
            CompCard(p, h, now);
            var s = Card(Ui.Good);
            Ui.Heading(s, "Street soccer · Sundial Beach pitch", Ui.Good, 28);
            Ui.Fact(s, "Penalties: today · record", $"{(h.SoccerDay == p.Life.Day ? h.PenaltyDailyBest : 0)} · {h.PenaltyBest} goals ({h.Goals}/{h.Kicks} lifetime)", Ui.Cream, 21);
            Ui.Fact(s, "Keepie-uppies: today · record", $"{(h.SoccerDay == p.Life.Day ? h.JuggleDailyBest : 0)} · {h.JuggleBest}", Ui.Cream, 21);
            Ui.Fact(s, "Pickup clinics · earned · word of mouth", $"{h.Clinics} · {Ui.Credits(h.ClinicEarned)} · {h.ClinicRep}/100", Ui.Cream, 21);
            Ui.Body(s, Clinic.CanRun(h, p.Life.Day) ? "You can coach a clinic today." : "You've coached today's clinic.", 20, Ui.Teal);
            Ui.Button(s, "SET GPS: THE PITCH", Ui.Good, () => { game.SetWaypoint(StreetSoccer.PenaltySpot); Say("GPS set to the beach pitch. Walk onto the penalty spot."); }, 22, 58);
            var t = Card(Ui.Dim);
            Ui.Heading(t, "Side hustle totals (lifetime take-home)", Ui.Cream, 26);
            for (int k = 0; k < HustleKindExtensions.Count; k++)
                Ui.Fact(t, HustleKindExtensions.AllCases[k].Label(), Ui.Credits(h.HustleTotals[k]), h.HustleTotals[k] >= 0 ? Ui.Good : Ui.Danger, 21);
        }

        void FuelCard(PlayerProgress p)
        {
            var c = Card(Ui.Gold);
            Ui.Heading(c, "Fuel", Ui.Gold, 30);
            int slot = game.ScriptOwnSlot();
            if (slot < 0) slot = p.SelectedVehicle;
            var car = slot >= 0 && slot < p.Garage.Count ? p.Garage[slot] : null;
            if (car != null)
            {
                var spec = Fuel.Spec(car.Model);
                Ui.Fact(c, car.Model.Spec().DisplayName, $"{Mathf.RoundToInt((float)car.Fuel * 100)}% · about {Fuel.RangeLeft(car):0.0} km left{(spec.Electric ? " (electric)" : "")}", car.Fuel < Fuel.Reserve ? Ui.Danger : Ui.Cream, 22);
                Ui.Fact(c, "Running cost per km", $"fuel {Ui.Credits((int)Math.Round(spec.CostPerKm))} + wear {Ui.Credits((int)Math.Round(Fuel.WearCostPerKm))}", Ui.Cream, 22);
            }
            foreach (var st in Fuel.Stations)
            {
                var row = Ui.Row(c, 58, 10);
                var lbl = Ui.Label(row.transform, $"{st.Name}{(st.Charger ? " (+ chargers)" : "")}: {(car != null ? Ui.Credits(Fuel.CostToFill(car, st)) + " to fill" : "")} · prices ×{st.PriceFactor:0.00}", 20, Ui.Cream);
                Ui.Size(lbl, -1, -1, 1);
                var at = st.At;
                var bt = Ui.Button(row.transform, "GPS", Ui.Gold, () => { game.SetWaypoint(at); Say("GPS set. Pull in and stop by the pumps."); }, 20, 54);
                Ui.Size(bt.Rt, -1, 110);
            }
            Ui.Body(c, $"Running dry never strands you: the car limps at a third of its speed and a tow to the nearest station costs {Ui.Credits(Fuel.TowFee)} (free if you're broke). Prices differ a little between stations: it pays to fill up where it's cheaper.", 19);
        }

        void TruckCard(PlayerProgress p, HustleState h)
        {
            var c = Card(Ui.Sunset);
            Ui.Heading(c, "The taco truck on tour", Ui.Sunset, 30);
            if (Properties.Owned(PropertyID.TacoTruck, p) == null) { Ui.Body(c, "Buy the taco truck business (Business app) and take the truck to where the crowds are.", 21); return; }
            if (FoodTruck.TruckSlot(p) < 0 || !h.TruckIssued)
                Ui.Button(c, "GET THE TRUCK (IT COMES WITH THE BUSINESS)", Ui.Sunset, () => { Say(game.IssueTruck()); Open(App.Hustle); }, 22, 62);
            Ui.Fact(c, "Food on board", $"{h.TruckStock}/{FoodTruck.MaxStock} portions", h.TruckStock > 0 ? Ui.Good : Ui.Danger, 22);
            Ui.Fact(c, "Price · food cost · margin", $"{Ui.Credits(FoodTruck.PortionPrice)} · {Ui.Credits(FoodTruck.PortionCost)} · {Ui.Credits(FoodTruck.PortionPrice - FoodTruck.PortionCost)} a taco", Ui.Cream, 22);
            var row = Ui.Row(c, 62, 10);
            Ui.Size(Ui.Button(row.transform, $"BUY 20 · {Ui.Credits(20 * FoodTruck.PortionCost)}", Ui.Good, () => { Say(game.Restock(20)); Open(App.Hustle); }, 22, 58).Rt, -1, -1, 1);
            int fill = FoodTruck.MaxStock - h.TruckStock;
            Ui.Size(Ui.Button(row.transform, $"FILL UP · {Ui.Credits(fill * FoodTruck.PortionCost)}", Ui.Gold, () => { Say(game.Restock(FoodTruck.MaxStock)); Open(App.Hustle); }, 22, 58).Rt, -1, -1, 1);
            if (game.Truck.Open) Ui.Button(c, "CLOSE THE HATCH", Ui.Danger, () => { game.CloseTruck(); Open(App.Hustle); }, 22, 58);
            for (int i = 0; i < FoodTruck.Spots.Count; i++)
            {
                var s = FoodTruck.Spots[i];
                var r2 = Ui.Row(c, 58, 10);
                var lbl = Ui.Label(r2.transform, $"{s.Name}  {s.Opens:00}:00-{s.Closes:00}:00 · ~{FoodTruck.Customers(i, p.Life, game.Weather.Raining):0}/h", 20, s.OpenAt(game.Hour) ? Ui.Good : Ui.Dim);
                Ui.Size(lbl, -1, -1, 1);
                var at = s.At;
                Ui.Size(Ui.Button(r2.transform, "GPS", Ui.Sunset, () => { game.SetWaypoint(at); Say("GPS set. Park there in the truck while it's on, then OPEN THE TRUCK."); }, 20, 54).Rt, -1, 110);
            }
            Ui.Body(c, $"At its usual corner the truck serves about {FoodTruck.UsualCustomers:0} customers a business hour. Events: {h.TruckEvents} · tacos sold {h.TruckSold} · taken {Ui.Credits(h.TruckRevenue)} · food bought {Ui.Credits(h.TruckFoodCost)}.", 19);
            Ui.Body(c, FoodTruck.Lesson, 19);
        }

        void CompCard(PlayerProgress p, HustleState h, double now)
        {
            int week = BusinessWeek.Week(now);
            var c = Card(Ui.Violet);
            Ui.Heading(c, $"{SkateComp.Name} · week {week}", Ui.Violet, 30);
            Ui.Body(c, $"Three judged lines at the Sundial skate plaza; your best run counts. Entry {Ui.Credits(SkateComp.EntryFee)}; the pool is {Ui.Credits(SkateComp.Pool)} (fees + sponsor): 1st {Ui.Credits(SkateComp.Prize(1))}, 2nd {Ui.Credits(SkateComp.Prize(2))}, 3rd {Ui.Credits(SkateComp.Prize(3))}.", 20);
            bool entered = SkateComp.Entered(h, week);
            if (!entered) Ui.Button(c, $"ENTER · {Ui.Credits(SkateComp.EntryFee)}", Ui.Violet, () => { Say(game.EnterComp()); Open(App.Hustle); }, 24, 62);
            else
            {
                string runs = "";
                for (int i = 0; i < SkateComp.Runs; i++) runs += i < h.CompRuns ? $"{h.CompScores[i]:0.0}  " : "—  ";
                Ui.Fact(c, "Your runs", runs, Ui.Gold, 22);
                if (h.CompFiled) Ui.Fact(c, "Result", $"{SkateComp.Ordinal(h.CompPlace)}{(SkateComp.Prize(h.CompPlace) > 0 ? $" · +{Ui.Credits(SkateComp.Prize(h.CompPlace))}" : "")} · +{SkateComp.Points(h.CompPlace)} season points", Ui.Good, 22);
                else Ui.Body(c, $"{SkateComp.Runs - h.CompRuns} runs left: step on the plaza's start pad.", 20, Ui.Teal);
            }
            var table = SkateComp.Table(week, entered && h.CompRuns > 0 ? SkateComp.Best(h) : (double?)null);
            for (int i = 0; i < table.Count; i++)
            {
                var e = table[i];
                string who = e.IsPlayer ? "You" : e.Name;
                Ui.Fact(c, $"{i + 1}. {who}", $"{e.Best:0.0}", e.IsPlayer ? Ui.Gold : Ui.Cream, 20);
            }
            Ui.Fact(c, "Season points · comps · wins · podiums", $"{h.SeasonPoints} · {h.CompsEntered} · {h.CompWins} · {h.CompPodiums}", Ui.Teal, 20);
            Ui.Body(c, SkateComp.Lesson, 19);
            Ui.Button(c, "SET GPS: SKATE PLAZA", Ui.Violet, () => { if (SkatePlaza.Has(game.City.District)) game.SetWaypoint(SkatePlaza.StartPad(game.City.District).Center); Say("GPS set to the plaza's start pad."); }, 22, 58);
        }

        // MARK: Flips

        void BuildFlips()
        {
            var p = game.Session.Progress;
            var h = p.Round7.Hustle;
            double now = game.Session.Now;
            Flips.Advance(p, now);
            int week = BusinessWeek.Week(now);
            double market = Flips.MarketIndex(week);
            var top = Card(Ui.Teal);
            Ui.Heading(top, $"Housing market: {Flips.MarketWord(market)} ({market:0.000})", Ui.Teal, 30);
            Ui.Body(top, $"Prices move in a slow cycle of about ten weeks (next week {Flips.MarketIndex(week + 1):0.000}). Flips sold: {h.FlipsSold}, total profit {Ui.Credits(h.FlipProfit)}.", 20);
            Ui.Body(top, Flips.Lesson, 19);
            Ui.Body(top, "General lessons about how flipping works in this game, not financial advice.", 17, Ui.Dim);
            foreach (var f in h.Flips.ToArray()) OwnedFlip(p, f, now);
            Ui.Heading(pageContent, $"For sale this week ({Flips.MaxOwned} at a time)", Ui.Gold, 30);
            var offers = Flips.Listings(week);
            for (int i = 0; i < offers.Count; i++)
            {
                var o = offers[i];
                bool taken = h.FlipsTaken.Contains(o.Key) || Flips.Owned(p, o.House.Id) != null;
                var c = Card(taken ? Ui.Dim : Ui.Gold);
                Ui.Heading(c, $"{o.House.Address}, {o.House.Neighbourhood}", taken ? Ui.Dim : Ui.Gold, 26);
                Ui.Body(c, o.House.Blurb, 19);
                Ui.Fact(c, "Condition · roof", $"{o.Condition * 100:0}% · {(o.BadRoof ? "leaks" : "sound")}", o.BadRoof ? Ui.Sunset : Ui.Cream, 21);
                Ui.Fact(c, "Asking price", Ui.Credits(o.Asking), Ui.Gold, 22);
                Ui.Fact(c, "Done up, a normal market · ceiling here", $"{Ui.Credits(o.House.Value)} · {Ui.Credits(o.House.Ceiling)}", Ui.Cream, 21);
                Ui.Fact(c, "Holding costs", $"{Ui.Credits(Flips.HoldingPerHour(o.House))} per business hour", Ui.Danger, 21);
                int k = i;
                var bt = Ui.Button(c, taken ? "SOLD" : $"BUY · {Ui.Credits(o.Asking)}", Ui.Magenta, () => { Say(game.BuyFlip(k)); Open(App.Flips); }, 24, 62);
                bt.Enabled = !taken;
                var door = game.City.District.Zones.TryGetValue(o.House.Door, out var z) ? z.Rect.Center : (Vec2?)null;
                if (door is Vec2 d) Ui.Button(c, "SEE IT (GPS)", Ui.Teal, () => { game.SetWaypoint(d); Say("GPS set to the house."); }, 20, 52);
            }
            if (h.FlipHistory.Count > 0)
            {
                var c = Card(Ui.Dim);
                Ui.Heading(c, "Past flips", Ui.Cream, 26);
                for (int i = h.FlipHistory.Count - 1; i >= 0; i--)
                {
                    var r = h.FlipHistory[i];
                    var house = Flips.Find(r.House);
                    Ui.Fact(c, house?.Address ?? r.House, $"{Ui.Credits(r.Profit)} · ROI {(r.CashIn > 0 ? r.Profit * 100.0 / r.CashIn : 0):0.0}%", r.Profit >= 0 ? Ui.Good : Ui.Danger, 21);
                }
            }
        }

        void OwnedFlip(PlayerProgress p, FlipHouse f, double now)
        {
            if (!(Flips.Find(f.House) is FlipListing house)) return;
            var c = Card(Ui.Good);
            Ui.Heading(c, $"Yours: {house.Address}", Ui.Good, 28);
            Ui.Fact(c, "Bought for · condition · roof", $"{Ui.Credits(f.BoughtFor)} · {f.Condition * 100:0}% · {(f.BadRoof ? "leaks" : "sound")}", Ui.Cream, 21);
            if (f.Working >= 0)
                Ui.Body(c, $"The crew is on: {Flips.Name((Renovation)f.Working)}, {Math.Max(0, (f.WorkEnds - now) / Properties.SecondsPerHour):0.0} business hours left.", 21, Ui.Teal);
            for (int r = 0; r < Flips.RenovationCount; r++)
            {
                var ren = (Renovation)r;
                bool done = (f.Done & (1 << r)) != 0;
                int cost = Flips.Cost(house, ren);
                int adds = (int)Math.Round(house.Value * Flips.ValueShare(ren, f.BadRoof));
                var row = Ui.Row(c, 60, 10);
                var lbl = Ui.Label(row.transform, $"{Flips.Name(ren)}: {Ui.Credits(cost)}, {Flips.Hours(ren):0} h, adds up to {Ui.Credits(adds)}", 19, done ? Ui.Good : Ui.Cream);
                Ui.Size(lbl, -1, -1, 1);
                var bt = Ui.Button(row.transform, done ? "DONE" : "DO IT", done ? Ui.Dim : Ui.Teal, () => { Say(game.Renovate(house.Id, ren)); Open(App.Flips); }, 20, 54);
                Ui.Size(bt.Rt, -1, 130);
                bt.Enabled = !done && f.Working < 0;
            }
            Ui.Body(c, "Why: " + string.Join(" ", Flips.Explain(Renovation.Paint), Flips.Explain(Renovation.Roof), Flips.Explain(Renovation.LuxuryKitchen)), 18);
            var q = Flips.Quote(p, f, now);
            Ui.Fact(c, "If you sold now", Ui.Credits(q.SalePrice) + $" (market ×{q.MarketIndex:0.000})", Ui.Gold, 22);
            Ui.Fact(c, "− bought · renovations", $"{Ui.Credits(q.BoughtFor)} · {Ui.Credits(q.RenoSpent)}", Ui.Danger, 21);
            Ui.Fact(c, "− holding so far · selling (5%)", $"{Ui.Credits(q.Holding)} · {Ui.Credits(q.SellingCosts)}", Ui.Danger, 21);
            Ui.Fact(c, "= Profit · ROI", $"{Ui.Credits(q.Profit)} · {q.Roi * 100:0.0}%", q.Profit >= 0 ? Ui.Good : Ui.Danger, 24);
            if (q.OverImproved > 0) Ui.Body(c, $"Over-improved: {Ui.Credits(q.OverImproved)} of work buyers in {house.Neighbourhood} won't pay for.", 20, Ui.Sunset);
            var sell = Ui.Button(c, f.Working >= 0 ? "WAIT FOR THE CREW" : $"SELL · {Ui.Credits(q.SalePrice)}", Ui.Magenta, () => { Say(game.SellFlip(house.Id)); Open(App.Flips); }, 24, 62);
            sell.Enabled = f.Working < 0;
        }

        // MARK: Business app: the dashboard and the staff

        void BusinessHustleCards()
        {
            var p = game.Session.Progress;
            var h = p.Round7.Hustle;
            int today = p.Life.Day;
            var d = Card(Ui.Gold);
            Ui.Heading(d, "Dashboard: the last seven business days", Ui.Gold, 30);
            var names = new List<string> { "ALL" };
            var ids = new List<int> { -1 };
            foreach (var o in p.Properties) { names.Add(o.Kind.Spec().Name.Split(' ')[0].ToUpperInvariant()); ids.Add((int)o.Kind); }
            int sel = Math.Max(0, ids.IndexOf(dashBusiness));
            dashBusiness = ids[sel];
            Ui.Choice(d, null, names.ToArray(), sel, i => { dashBusiness = ids[i]; Open(App.Business); }, Ui.Gold);
            Dashboard.Window(h, today, dashBusiness, out int inc, out int costs, out int hustle);
            Ui.Body(d, "Revenue (green) and costs (red) each day, with profit as the gold line. Collect tills to bank a day's takings.", 19);
            businessChart = new HustleChart(d, false);
            Ui.Fact(d, "Week: revenue − costs = profit", $"{Ui.Credits(inc)} − {Ui.Credits(costs)} = {Ui.Credits(inc - costs)}", inc - costs >= 0 ? Ui.Good : Ui.Danger, 22);
            Ui.Fact(d, "Margin", inc > 0 ? $"{(inc - costs) * 100 / inc}%" : "—", Ui.Cream, 22);
            Ui.Heading(d, "Side hustles: take-home per day, and by kind this week", Ui.Teal, 24);
            hustleChart = new HustleChart(d, true);
            Ui.Fact(d, "Side hustles this week", Ui.Credits(hustle), hustle >= 0 ? Ui.Good : Ui.Danger, 22);
            businessChart.Draw(h, today, dashBusiness);
            hustleChart.Draw(h, today, -1);

            if (p.Properties.Count == 0) return;
            Staffing.UpdateMorale(p, game.Session.Now);
            var s = Card(Ui.Teal);
            Ui.Heading(s, "Staff", Ui.Teal, 30);
            Ui.Body(s, Staffing.Lesson, 19);
            foreach (var o in p.Properties)
            {
                var id = o.Kind;
                int n = Staffing.Count(h, id);
                var c = Card(Ui.Teal);
                Ui.Heading(c, $"{id.Spec().Name}: {n}/{Staffing.MaxPerBusiness} on staff", Ui.Teal, 26);
                foreach (var m in h.Staff) if (m.Business == id) Ui.Fact(c, Staffing.Names[m.Name], $"{Staffing.PayLabels[m.Pay].ToLowerInvariant()} · morale {m.Morale * 100:0}%", m.Morale >= 0.6 ? Ui.Good : Ui.Sunset, 20);
                double now = Staffing.ProfitPerHour(p, o), more = Staffing.ProfitPerHour(p, o, +1), less = Staffing.ProfitPerHour(p, o, -1);
                Ui.Fact(c, "Profit per business hour now", Ui.Credits((int)Math.Round(now)), Ui.Cream, 22);
                if (n < Staffing.MaxPerBusiness) Ui.Fact(c, "With one more (going rate)", Ui.Credits((int)Math.Round(more)) + $" (wage {Ui.Credits(Staffing.Wage(id, 1))}/h)", more >= now ? Ui.Good : Ui.Danger, 22);
                if (n > 0) Ui.Fact(c, "With one fewer", Ui.Credits((int)Math.Round(less)), less >= now ? Ui.Good : Ui.Danger, 22);
                Ui.Fact(c, "Till runs between visits", $"{Staffing.TillHours(o, n):0} business hours", Ui.Cream, 22);
                var row = Ui.Row(c, 62, 10);
                if (n < Staffing.MaxPerBusiness) Ui.Size(Ui.Button(row.transform, $"HIRE · {Ui.Credits(Staffing.HiringCost(id))}", Ui.Good, () => { Say(game.Hire(id, 1)); Open(App.Business); }, 22, 58).Rt, -1, -1, 1);
                if (n > 0) Ui.Size(Ui.Button(row.transform, "LET ONE GO", Ui.Sunset, () => { Say(game.LetGo(id)); Open(App.Business); }, 22, 58).Rt, -1, -1, 1);
                if (n > 0)
                {
                    int pay = 1;
                    foreach (var m in h.Staff) if (m.Business == id) { pay = m.Pay; break; }
                    Ui.Choice(c, "Pay", new[] { "BELOW", "GOING RATE", "ABOVE" }, pay, i => { Say(game.SetPay(id, i)); Open(App.Business); }, Ui.Teal);
                }
            }
        }
    }
}
