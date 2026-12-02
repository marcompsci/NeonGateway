#if UNITY_EDITOR
using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The Round 7 side-hustle part of the Editor smoke test (FeatureSmoke.Run calls it): a Gullway ride from request to
    /// rating with its earnings breakdown, a penalty scored at the beach pitch, a skate-comp run judged, a house bought,
    /// renovated and sold, an employee hired and the till changing with them, a food-truck event sale, a fill-up at a
    /// station (after limping on empty), the business dashboard drawn, then the schema-5 save round trip and the
    /// migration of a schema-4 save. One "[NG Smoke] ... ok" line each; any failure throws.
    /// </summary>
    public static class HustleSmoke
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("round 7 hustle: " + what); }

        public static void Run(Bootstrap game, float dt)
        {
            var p = game.Session.Progress;
            var h = p.Round7.Hustle;
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 10, dt);
            p.Credits += 250_000;
            p.ReputationXP = Math.Max(p.ReputationXP, 200_000);
            game.SetHour(12f);

            // 1. Gullway: online in your own car, a request, pickup, drop-off, paid with the breakdown.
            game.ScriptDriveOwnCar();
            Ticks(game, 5, dt);
            game.City.Pursuit.CalmDown();
            var line = game.GoOnline();
            Need(game.Ride.Online, "couldn't go online: " + line);
            for (int i = 0; i < 60 * 30 && game.Ride.Now != RideShift.Stage.Offered; i++) game.Tick(dt);
            Need(game.Ride.Now == RideShift.Stage.Offered, $"no ride request (paused: {game.Ride.Paused})");
            Ticks(game, 2, dt);
            Need(game.HustleUi.BannerShown, "no Gullway banner");
            var req = game.Ride.Request;
            Need(game.AcceptRide() && game.Ride.Now == RideShift.Stage.ToPickup, "accept failed");
            Need(p.Log.Waypoint != null, "no GPS to the pickup");
            game.ScriptPlaceCar(req.Pickup);
            for (int i = 0; i < 60 * 5 && game.Ride.Now != RideShift.Stage.Riding; i++) { game.ScriptPlaceCar(req.Pickup); game.Tick(dt); }
            Need(game.Ride.Now == RideShift.Stage.Riding, $"rider never got in ({game.Ride.Now})");
            int credits = p.Credits, rides = game.RidesFinished;
            game.ScriptPlaceCar(req.Drop);
            for (int i = 0; i < 60 * 5 && game.RidesFinished == rides; i++) { game.ScriptPlaceCar(req.Drop); game.Tick(dt); }
            Need(game.RidesFinished == rides + 1, $"ride not finished ({game.Ride.Now})");
            var t = game.Ride.Totals;
            Need(t.Rides >= 1 && t.Fares >= Rideshare.MinFare && t.Fee == Rideshare.Fee(t.Fares), "fare and fee wrong");
            Need(p.Credits - credits == game.Ride.LastFare - game.Ride.LastFee + game.Ride.LastTip, "paid out wrong");
            Need(t.TakeHome == t.Fares + t.Tips - t.Fee - t.Fuel - t.Wear, "breakdown doesn't add up");
            game.OpenPhone(PhoneUI.App.Rideshare);
            Ticks(game, 2, dt);
            game.Phone.Close();
            Debug.Log($"[NG Smoke] rideshare ok: {req.PickupName} → {req.DropName}, {game.Ride.LastStars}★; fares {t.Fares} + tips {t.Tips} − fee {t.Fee} − fuel {t.Fuel} − wear {t.Wear} = {t.TakeHome} ({t.PerHour:0}/business hour)");
            game.GoOffline();
            Need(!game.Ride.Online && h.RideLifetime.Rides >= 1, "shift not filed");

            // 2. Fuel: limp mode on empty, then a fill-up at a station.
            int slot = game.ScriptOwnSlot();
            Need(slot >= 0, "not in an own car");
            var car = p.Garage[slot];
            double fullSpeed = game.City.CurrentVehicle.Spec.MaxSpeed;
            car.Fuel = 0;
            Ticks(game, 3, dt);
            Need(game.City.CurrentVehicle.Spec.MaxSpeed < fullSpeed * 0.5, "no limp mode on an empty tank");
            Need(game.HustleUi.GaugeShown != null && game.HustleUi.GaugeShown.Contains("0%"), "fuel gauge not on the HUD: " + game.HustleUi.GaugeShown);
            var station = Fuel.Stations[0];
            // Held in place each tick (a car in gear can creep), as the ride loop above does.
            for (int i = 0; i < 40 && game.HPrompt != Bootstrap.HustlePrompt.Refuel; i++) { game.ScriptPlaceCar(station.At); game.Tick(dt); }
            Need(game.HPrompt == Bootstrap.HustlePrompt.Refuel, $"no refuel prompt at {station.Name} (got {game.HPrompt}; frozen {game.Frozen}, speed {game.City.CurrentVehicle?.State.Speed ?? -1:0.0}, station {Fuel.StationAt(game.City.PlayerPosition)}, fuel {car.Fuel:0.00}, own slot {game.ScriptOwnSlot()}, garage sheet {game.GarageUi?.IsOpen})");
            credits = p.Credits;
            int cost = Fuel.CostToFill(car, station);
            game.UseHustlePrompt();
            Ticks(game, 2, dt);
            Need(car.Fuel >= 0.999 && credits - p.Credits == cost, "fill-up not paid/applied");
            Need(game.City.CurrentVehicle.Spec.MaxSpeed > fullSpeed * 0.9, "limp mode stuck after filling up");
            Debug.Log($"[NG Smoke] refuel ok: limped at {Fuel.LimpSpeedShare * 100:0}% speed on empty, filled up at {station.Name} for {cost}; gauge \"{game.HustleUi.GaugeShown}\"");

            // 3. Staff: a hire changes the till (more sales, wages in the costs).
            if (Properties.Owned(PropertyID.TacoTruck, p) == null) Properties.Buy(PropertyID.TacoTruck, p, game.Session.Now);
            var taco = Properties.Owned(PropertyID.TacoTruck, p);
            foreach (var s in h.Staff.ToArray()) if (s.Business == PropertyID.TacoTruck) Staffing.LetGo(p, PropertyID.TacoTruck, game.Session.Now);
            double before = Staffing.ProfitPerHour(p, taco);
            line = game.Hire(PropertyID.TacoTruck, 1);
            Need(Staffing.Count(h, PropertyID.TacoTruck) == 1, "hire failed: " + line);
            double after = Staffing.ProfitPerHour(p, taco);
            taco.LastCollected = game.Session.Now - 300;
            var plain = BusinessWeek.TillOf(taco, p.Skills.Level(Skill.Hustle), game.Session.Now, BusinessWeek.Effect(p.Life, PropertyID.TacoTruck));
            var staffed = Properties.TillFor(p, taco, game.Session.Now);
            Need(staffed.Revenue > plain.Revenue && staffed.Costs > plain.Costs && Math.Abs(after - before) > 0.01, "the hire didn't change the till");
            game.OpenPhone(PhoneUI.App.Business);
            Ticks(game, 2, dt);
            game.Phone.Close();
            Debug.Log($"[NG Smoke] staff ok: {line} Till {plain.Revenue}/{plain.Costs} → {staffed.Revenue}/{staffed.Costs} (revenue/costs), profit/h {before:0.0} → {after:0.0}");

            // 4. The food truck at the Aurora Plaza lunch rush.
            line = game.IssueTruck();
            int truck = FoodTruck.TruckSlot(p);
            Need(truck >= 0 && h.TruckIssued, "no truck: " + line);
            game.Restock(40);
            Need(h.TruckStock >= 40, "restock failed");
            game.Session.SelectCar(truck);
            game.ScriptDriveOwnCar();
            Ticks(game, 3, dt);
            Need(game.InTruck, "not driving the van");
            game.SetHour(12f);
            var spot = FoodTruck.Spots[1];
            game.ScriptPlaceCar(spot.At);
            for (int i = 0; i < 40 && game.HPrompt != Bootstrap.HustlePrompt.Truck; i++) { game.ScriptPlaceCar(spot.At); game.Tick(dt); }
            Need(game.HPrompt == Bootstrap.HustlePrompt.Truck, $"no truck prompt at {spot.Name} (got {game.HPrompt})");
            game.UseHustlePrompt();
            Need(game.Truck.Open, "the hatch didn't open");
            credits = p.Credits;
            for (int i = 0; i < 60 * 12; i++) { game.ScriptPlaceCar(spot.At); game.Tick(dt); }
            int sold = game.Truck.Sold, revenue = game.Truck.Revenue;
            game.CloseTruck();
            // Other payouts (a trophy or challenge for the first sale) can land in the same seconds, so the
            // wallet must grow by at least the takings.
            Need(sold > 0 && p.Credits - credits >= revenue && revenue == sold * FoodTruck.PortionPrice, $"no event sale ({sold} sold, {revenue}, wallet +{p.Credits - credits})");
            Debug.Log($"[NG Smoke] food truck ok: {sold} tacos at {spot.Name}, {revenue} in, margin {revenue - sold * FoodTruck.PortionCost}; {h.TruckStock} portions left");
            game.Session.SelectCar(0);

            // 5. Street soccer: a penalty in the top corner.
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 5, dt);
            game.City.Teleport(StreetSoccer.PenaltySpot, 0);
            for (int i = 0; i < 40 && game.HPrompt != Bootstrap.HustlePrompt.Pitch; i++) game.Tick(dt);
            Need(game.HPrompt == Bootstrap.HustlePrompt.Pitch, $"no pitch prompt (got {game.HPrompt})");
            game.UseHustlePrompt();
            Ticks(game, 2, dt);
            Need(game.HustleUi.IsOpen && game.Frozen && game.CurrentShootout != null, "pitch sheet not open");
            game.CurrentShootout.Aim(-0.85, 0.85);
            var kick = game.Kick(0.7);
            Need(kick == KickResult.Goal && game.CurrentShootout.Goals == 1, $"top-corner penalty not scored ({kick})");
            int goals = h.Goals;
            game.HustleUi.Close();
            Ticks(game, 2, dt);
            Need(!game.HustleUi.IsOpen && !game.Frozen && h.Goals == goals + 1 && h.PenaltyBest >= 1, "shootout not filed");
            Debug.Log($"[NG Smoke] penalty ok: GOAL into the top corner; best {h.PenaltyBest}, pitch at {StreetSoccer.PenaltySpot.X:0},{StreetSoccer.PenaltySpot.Y:0} ({(StreetSoccer.Point("penalty_spot") != null ? "world point" : "fallback")})");

            // 6. The skate comp: entered, one plaza line judged.
            line = game.EnterComp();
            int week = BusinessWeek.Week(game.Session.Now);
            Need(SkateComp.Skating(h, week), "comp not entered: " + line);
            var d = game.City.District;
            game.City.Teleport(SkatePlaza.StartPad(d).Center, 0);
            Ticks(game, 3, dt);
            Need(game.Skate.Active, "skate line didn't start");
            game.ScriptPunch();
            Ticks(game, 60, dt);
            int runs = h.CompRuns;
            game.ScriptEndSkate();
            Ticks(game, 3, dt);
            Need(h.CompRuns == runs + 1 && game.LastCompRun >= 0, $"comp run not judged (runs {h.CompRuns})");
            game.OpenPhone(PhoneUI.App.Hustle);
            Ticks(game, 2, dt);
            game.Phone.Close();
            Debug.Log($"[NG Smoke] skate comp ok: run {h.CompRuns} judged {game.LastCompRun:0.0}/100 at {SkateComp.Name} (week {week})");

            // 7. A house flip: bought, painted, sold.
            var offers = Flips.Listings(week);
            int pick = -1;
            for (int i = 0; i < offers.Count; i++) if (!h.FlipsTaken.Contains(offers[i].Key) && Flips.Owned(p, offers[i].House.Id) == null) { pick = i; break; }
            Need(pick >= 0 && h.Flips.Count < Flips.MaxOwned, "no listing free to buy");
            string id = offers[pick].House.Id;
            line = game.BuyFlip(pick);
            Need(Flips.Owned(p, id) != null, "flip not bought: " + line);
            line = game.Renovate(id, Renovation.Paint);
            Need(Flips.Owned(p, id).Working == (int)Renovation.Paint, "renovation didn't start: " + line);
            game.Session.AddPlaytime(Flips.Hours(Renovation.Paint) * Properties.SecondsPerHour + 1);
            Ticks(game, 130, dt);
            Need((Flips.Owned(p, id).Done & (1 << (int)Renovation.Paint)) != 0, "renovation didn't finish");
            game.OpenPhone(PhoneUI.App.Flips);
            Ticks(game, 2, dt);
            game.Phone.Close();
            int soldFlips = h.FlipsSold;
            line = game.SellFlip(id);
            Need(h.FlipsSold == soldFlips + 1 && Flips.Owned(p, id) == null, "flip not sold: " + line);
            Debug.Log($"[NG Smoke] house flip ok: {offers[pick].House.Address} bought for {offers[pick].Asking}, painted, {line}");

            // 8. The dashboard draws the days.
            game.OpenPhone(PhoneUI.App.Business);
            Ticks(game, 40, dt);
            Need(game.Phone.DashboardBars > 0, $"dashboard drew nothing ({game.Phone.DashboardBars})");
            Debug.Log($"[NG Smoke] dashboard ok: {game.Phone.DashboardBars} bars over the last {Dashboard.Days} business days; today revenue {Dashboard.Income(h, p.Life.Day)}, costs {Dashboard.Costs(h, p.Life.Day)}, hustles {Dashboard.Hustle(h, p.Life.Day)}");
            game.Phone.Close();

            // Saved: schema 5 with the hustle block; and a schema-4 save migrates.
            game.Session.Save();
            var back = SaveCodec.Decode(SaveBridge.Read(SaveCodec.UnityProgressKey));
            Need(back != null && back.SchemaVersion == 5 && back.Round7.Hustle.RideLifetime.Rides == h.RideLifetime.Rides && back.Round7.Hustle.FlipsSold == h.FlipsSold
                 && back.Round7.Hustle.Staff.Count == h.Staff.Count && back.Round7.Hustle.TruckSold == h.TruckSold && back.Round7.Hustle.CompRuns == h.CompRuns
                 && Math.Abs(back.Garage[slot].Fuel - p.Garage[slot].Fuel) < 0.001, "hustle not saved");
            var old = Json.ParseObject(SaveCodec.Encode(p));
            old.Remove("round7");
            old["schemaVersion"] = 4.0;
            foreach (var g in old.Arr("garage")) if (g is System.Collections.Generic.Dictionary<string, object> gd) gd.Remove("fuel");
            var migrated = SaveCodec.Decode(Json.Write(old));
            Need(migrated != null && migrated.SchemaVersion == 5 && migrated.Round7 != null && migrated.Round7.Hustle.RideLifetime.Rides == 0
                 && migrated.Garage.TrueForAll(c => c.Fuel >= 0.999) && migrated.Round7.Hustle.TruckIssued, "schema 4 didn't migrate");
            Debug.Log($"[NG Smoke] round 7 hustle save ok: schema {back.SchemaVersion}, {back.Round7.Hustle.RideLifetime.Rides} rides, {back.Round7.Hustle.Staff.Count} staff; schema 4 migrated to {migrated.SchemaVersion}");
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 10, dt);
        }
    }
}
#endif
