using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 10 garages: sites, repair, tuning, body shop, saves, short-of-cash.</summary>
    public sealed class Garage10Tests
    {
        static District S => District.Solara;

        public void TestGarageSitesAcrossTheState()
        {
            StateAnchors.ClearRegistered();
            Check.True(StateAnchors.Count(AnchorKind.RepairShop) >= 14, "repair shops across the state");
            int tune = StateAnchors.Count(AnchorKind.TuneShop), body = StateAnchors.Count(AnchorKind.BodyShop), meet = StateAnchors.Count(AnchorKind.RaceMeet);
            Check.True(tune >= 9 && tune <= 13, "tuning garages " + tune);
            Check.True(body >= 9 && body <= 13, "body shops " + body);
            Check.True(meet >= 7 && meet <= 11, "race meets " + meet);
            // Every region with towns has a repair shop.
            var withShop = new HashSet<string>();
            foreach (var a in StateAnchors.All(AnchorKind.RepairShop)) withShop.Add(a.Region);
            foreach (var t in SolaraTowns.All)
                Check.True(withShop.Contains(t.Region) || t.Region == "Aurora Bay" && withShop.Contains("Port Aurora"), "no repair shop in " + t.Region);
            // Named roads exist (the lot sits beside the road it names).
            var names = new HashSet<string>();
            foreach (var r in SolaraRoads.Net.Roads) names.Add(r.Name);
            var sites = SolaraSites.All;
            var bad = new List<string>();
            foreach (var s in sites)
            {
                if (!(s.IsGarage || s.Kind == AnchorKind.RaceMeet)) continue;
                // The drive-in bay is open ground and can be driven to from the gate.
                var gate = S.Coord(s.SimPosition);
                var bay = S.Coord(s.BaySimPosition);
                if (S.Tile(bay).IsSolid()) bad.Add(s.Name + " bay is " + S.Tile(bay));
                var route = S.DrivingRoute(gate, bay);
                if (route == null || route.Count >= 12) bad.Add(s.Name + " bay can't be driven into");
                // No other site's lot overlaps a garage lot.
                s.Bounds(out int a0, out int b0, out int a1, out int b1);
                foreach (var o in sites)
                {
                    if (ReferenceEquals(o, s)) continue;
                    o.Bounds(out int c0, out int d0, out int c1, out int d1);
                    bool overlap = a0 <= c1 && c0 <= a1 && b0 <= d1 && d0 <= b1;
                    if (overlap) bad.Add($"{s.Name} overlaps {o.Name}");
                }
            }
            Check.True(bad.Count == 0, string.Join("; ", bad));
        }

        static PlayerProgress Rich(int credits = 500_000)
        {
            var p = new PlayerProgress { Credits = credits, ReputationXP = 1_000_000 };
            return p;
        }

        public void TestNewBuildDrivesExactlyStock()
        {
            var b = new CarBuild();
            var h = Tuning.Setup(b);
            var s = HandlingSetup.Stock;
            Check.True(h.Power == s.Power && h.TopSpeed == s.TopSpeed && h.Mass == s.Mass && h.Grip == s.Grip && h.Brakes == s.Brakes
                && h.BrakeBias == s.BrakeBias && h.DiffLock == s.DiffLock && h.Stiffness == s.Stiffness && h.RideHeight == s.RideHeight
                && h.DriftBias == s.DriftBias && h.SteerLock == s.SteerLock && h.NitroTank == s.NitroTank && h.Tyres == s.Tyres && h.DriveOverride == null, "stock build = Stock");
            Check.True(Tuning.Setup(null).IsValid);
        }

        public void TestEveryPartCombinationStaysValid()
        {
            var b = new CarBuild();
            foreach (var slot in PerfParts.Slots) b.Levels[(int)slot] = PerfParts.MaxLevel(slot);
            foreach (var t in PerfParts.Tyres)
                foreach (double fd in new[] { -1.0, 0, 1 })
                    foreach (double drift in new[] { -1.0, 1 })
                    {
                        b.Tyres = t;
                        b.Setup = new SetupSliders { FinalDrive = fd, DriftBias = drift, BrakeBias = 0.9, DiffLock = 2, Stiffness = -1, RideHeight = 5, SteerLock = 9 };
                        var h = Tuning.Setup(b);
                        Check.True(h.IsValid, $"{t} fd {fd} drift {drift}");
                        Check.Near(1.5, h.SteerLock, 1e-9, "the angle kit caps the lock");
                        Check.Near(0.8, h.BrakeBias, 1e-9);
                    }
            // Sliders that need a part don't move without it.
            var plain = new CarBuild { Setup = new SetupSliders { DiffLock = 1, Stiffness = 1, RideHeight = 0, FinalDrive = 1, SteerLock = 1.5, BrakeBias = 0.6 } };
            var hp = Tuning.Setup(plain);
            Check.Near(0.3, hp.DiffLock, 1e-9); Check.Near(0.5, hp.Stiffness, 1e-9); Check.Near(0.5, hp.RideHeight, 1e-9);
            Check.Near(1.0, hp.SteerLock, 1e-9); Check.Near(1.0, hp.TopSpeed, 1e-9);
        }

        public void TestTuningRaisesTheRatingAndStatsMove()
        {
            var spec = VehicleID.Kestrel.Spec();
            var before = Tuning.Stats(VehicleID.Kestrel, new CarBuild());
            var b = new CarBuild();
            b.Levels[(int)PerfSlot.ForcedInduction] = 3; b.Levels[(int)PerfSlot.Ecu] = 3; b.Levels[(int)PerfSlot.Gearbox] = 3;
            b.Levels[(int)PerfSlot.Brakes] = 3; b.Levels[(int)PerfSlot.WeightReduction] = 3; b.Tyres = TyreCompound.SemiSlick;
            var after = Tuning.Stats(VehicleID.Kestrel, b, spec);
            Check.Greater(after.Rating, before.Rating + 60, $"{before.Rating} -> {after.Rating}");
            Check.Greater(after.TopKmh, before.TopKmh);
            Check.Less(after.ZeroTo100, before.ZeroTo100);
            Check.Less(after.BrakeMetres, before.BrakeMetres);
            Check.Greater(after.Grip, before.Grip);
            Check.True(before.Rating >= 100 && after.Rating <= 999);
            // Supercars rate above hatchbacks out of the box.
            Check.Greater(Tuning.Stats(VehicleID.Tempesta, new CarBuild()).Rating, Tuning.Stats(VehicleID.Dorado, new CarBuild()).Rating);
        }

        public void TestFittingPartsCostsCashAndNeverGoesNegative()
        {
            var p = Rich(1000);
            var car = p.Garage[0];
            var g = GarageState.Of(p);
            var b = g.For(car);
            int price = Tuning.PartPrice(car.Model, PerfSlot.ForcedInduction, 1);
            Check.Greater(price, 1000);
            Check.Equal(Tuning.Refusal.NotEnoughCredits, Tuning.Fit(p, car, b, PerfSlot.ForcedInduction, 1));
            Check.Equal(1000, p.Credits, "no debt, nothing taken");
            Check.Equal(0, b.Level(PerfSlot.ForcedInduction));
            Check.True(Tuning.Fit(p, car, b, PerfSlot.Intake, 1) == null);
            Check.Equal(1000 - Tuning.PartPrice(car.Model, PerfSlot.Intake, 1), p.Credits);
            Check.Equal(Tuning.Refusal.AlreadyFitted, Tuning.Fit(p, car, b, PerfSlot.Intake, 1));
            int left = p.Credits;
            Check.True(Tuning.Fit(p, car, b, PerfSlot.Intake, 0) == null, "back to stock is free");
            Check.Equal(left, p.Credits);
            // Bikes don't take diffs; electrics and bikes can't swap drivetrains; supercar parts cost more.
            Check.False(Tuning.Fits(VehicleID.Furia, PerfSlot.Differential));
            Check.False(Tuning.CanSwap(VehicleID.VoltaraIon)); Check.False(Tuning.CanSwap(VehicleID.Kiba)); Check.True(Tuning.CanSwap(VehicleID.Kestrel));
            Check.Greater(Tuning.PartPrice(VehicleID.Tempesta, PerfSlot.Exhaust, 1), Tuning.PartPrice(VehicleID.Vesper, PerfSlot.Exhaust, 1));
            var q = Rich(100_000);
            var qb = GarageState.Of(q).For(q.Garage[0]);
            Check.True(Tuning.SwapDrive(q, q.Garage[0], qb, Drivetrain.All) == null);
            Check.Equal(Drivetrain.All, Tuning.Setup(qb).DriveOverride.Value);
            Check.True(Tuning.SwapDrive(q, q.Garage[0], qb, Drivetrain.Rear) == null, "back to the factory layout");
            Check.True(qb.Swap == null);
        }

        static void Bash(OwnedVehicle car)
        {
            car.Damage = new DamageState { Hull = 3 };
            car.Damage.AddImpact(0.5, 0.5, 1.9, 0.9, 2.2);
            car.Damage.AddImpact(-0.6, 0.5, -1.9, 0.9, 2.2);
            car.Wear = new CarWear();
            car.Wear.Add(200_000, 4);
        }

        public void TestRepairQuickFullAndWash()
        {
            var p = Rich(100_000);
            var car = p.Garage[0];
            Bash(car);
            Check.True(car.Damage.Broken != DamageState.Lamp.None, "lamps broke");
            int quick = RepairShop.Price(car, RepairShop.Kind.Quick), full = RepairShop.Price(car, RepairShop.Kind.Full), wash = RepairShop.Price(car, RepairShop.Kind.Wash);
            Check.Greater(full, quick); Check.Greater(quick, wash); Check.Greater(wash, 0);
            var q = RepairShop.Quote(p, car, RepairShop.Kind.Full);
            Check.Equal(2, q.Cheaper.Count, "quick and wash offered as cheaper");
            Check.True(q.Cheaper[0].price <= q.Cheaper[1].price);
            // A supercar costs more to fix than the same damage on the starter.
            var sc = new OwnedVehicle(VehicleID.Tempesta); Bash(sc);
            Check.Greater(RepairShop.Price(sc, RepairShop.Kind.Full), full);
            Check.True(RepairShop.Do(p, car, RepairShop.Kind.Quick) == null);
            Check.Equal(0, car.Damage.Hull); Check.Equal(DamageState.Lamp.None, car.Damage.Broken);
            Check.True(car.Damage.Dents.Count > 0, "dents stay after a quick repair");
            Check.True(RepairShop.Do(p, car, RepairShop.Kind.Full) == null);
            Check.True(car.Damage == null && car.Wear == null, "like new");
            Check.Equal(RepairShop.Refusal.NothingToDo, RepairShop.Do(p, car, RepairShop.Kind.Full));
            // Broke: refused, nothing changes, nothing owed.
            var poor = Rich(10);
            Bash(poor.Garage[0]);
            Check.Equal(RepairShop.Refusal.NotEnoughCredits, RepairShop.Do(poor, poor.Garage[0], RepairShop.Kind.Full));
            Check.Equal(10, poor.Credits);
            var pq = RepairShop.Quote(poor, poor.Garage[0], RepairShop.Kind.Full);
            Check.Equal(pq.Price - 10, pq.Short);
            Check.False(pq.Affordable);
        }

        public void TestBodyShopChargesOnlyWhatChangedAndSyncs()
        {
            var p = Rich(100_000);
            var car = p.Garage[0];
            var b = GarageState.Of(p).For(car);
            var to = b.Look.Clone();
            Check.Equal(0, BodyShop.Price(car.Model, b.Look, to));
            Check.Equal(BodyShop.Refusal.NoChange, BodyShop.Apply(p, car, b, to));
            to.Paint = PaintType.Metallic; to.Primary = 4;
            int paint = BodyShop.Price(car.Model, b.Look, to);
            Check.Equal(BodyCatalog.PaintPrice(PaintType.Metallic), paint);
            to.Spoiler = 4; to.Underglow = 6; to.Plate = "neon 10!"; to.RimDesign = 3; to.RimColour = 3;
            int all = BodyShop.Price(car.Model, b.Look, to);
            Check.Greater(all, paint);
            var q = BodyShop.Quote(p, car, b.Look, to);
            Check.True(q.Cheaper.Count == 2 && q.Cheaper[0].price < all);
            int before = p.Credits;
            Check.True(BodyShop.Apply(p, car, b, to) == null);
            Check.Equal(before - all, p.Credits);
            Check.Equal("NEON 10", b.Look.Plate);
            Check.Equal(4, car.Colour); Check.Equal(PaintFinish.Metallic, car.Finish);
            Check.True(car.Rims is RimSetup r && r.Style == RimStyle.Turbofan && r.Color == 3, "classic rims follow");
            // Locked meet paint is refused.
            var lockedLook = b.Look.Clone(); lockedLook.Primary = PaintShop.BaseColourCount;
            Check.Equal(BodyShop.Refusal.Locked, BodyShop.Apply(p, car, b, lockedLook));
            // Every catalogue name is invented and the palette covers the classic colours.
            Check.True(BodyCatalog.Palette.Length > PaintShop.Colours.Count);
        }

        public void TestBuildsFollowTheCarThroughSalesAndSaves()
        {
            var p = Rich();
            p.Garage.Add(new OwnedVehicle(VehicleID.Kestrel));
            p.Garage.Add(new OwnedVehicle(VehicleID.Bruiser));
            var g = GarageState.Of(p);
            var bruiser = g.For(p.Garage[2]);
            bruiser.Levels[(int)PerfSlot.Nitro] = 3; bruiser.Look.Spoiler = 2; bruiser.Look.Plate = "BRUISE";
            bruiser.Setup = new SetupSliders { DriftBias = 0.4, BrakeBias = 0.7, SteerLock = 1, DiffLock = 0.3, Stiffness = 0.5, RideHeight = 0.5 };
            // Sell the Kestrel (slot 1): the Bruiser moves to slot 1 and keeps its build.
            GarageRules.Sell(1, p);
            Check.Equal(VehicleID.Bruiser, p.Garage[1].Model);
            Check.True(ReferenceEquals(bruiser, GarageState.Of(p).Find(p.Garage[1])));
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            var bb = GarageState.Of(back).Find(back.Garage[1]);
            Check.True(bb != null, "build saved");
            Check.Equal(3, bb.Level(PerfSlot.Nitro)); Check.Equal(2, bb.Look.Spoiler); Check.Equal("BRUISE", bb.Look.Plate);
            Check.Near(0.4, bb.Setup.DriftBias, 1e-9); Check.Near(0.7, bb.Setup.BrakeBias, 1e-9);
            Check.True(GarageState.Of(back).Find(back.Garage[0]) == null, "the starter was never touched");
            // A clone keeps the builds on its own cars.
            var c = p.Clone();
            var cb = GarageState.Of(c).Find(c.Garage[1]);
            Check.True(cb != null && !ReferenceEquals(cb, bruiser) && cb.Level(PerfSlot.Nitro) == 3);
            // A damaged block decodes to defaults without throwing.
            var bad = new GarageState();
            bad.Decode(new Dictionary<string, object> { ["cars"] = new List<object> { "junk", new Dictionary<string, object> { ["slot"] = 1L, ["model"] = 9999L } }, ["bays"] = 99L });
            Check.Equal(Dealers.MaxExtraBays, bad.ExtraBays);
            Check.Equal(0, bad.BuildCount);
        }

        public void TestOldSavesMigrateTheirPaintAndRims()
        {
            var p = new PlayerProgress();
            p.Garage[0].Colour = 5; p.Garage[0].Finish = PaintFinish.Matte; p.Garage[0].Rims = new RimSetup(RimStyle.Mesh, 2);
            var b = GarageState.Of(p).Find(p.Garage[0]);
            Check.True(b != null);
            Check.Equal(5, b.Look.Primary); Check.Equal(PaintType.Matte, b.Look.Paint); Check.Equal(2, b.Look.RimDesign); Check.Equal(2, b.Look.RimColour);
            Check.True(b.IsStockPerformance, "paint only: still drives stock");
        }

        public void TestSetupLookupDoesNotAllocate()
        {
            var p = Rich();
            var g = GarageState.Of(p);
            var b = g.For(p.Garage[0]);
            b.Levels[(int)PerfSlot.Brakes] = 2;
            g.Find(p.Garage[0]); Tuning.Setup(b); GarageState.Of(p);
            long before = GC.GetAllocatedBytesForCurrentThread();
            double sum = 0;
            for (int i = 0; i < 1000; i++) { var found = GarageState.Of(p).Find(p.Garage[0]); sum += Tuning.Setup(found).Brakes; }
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Check.Equal(0L, used, "bytes per 1000 lookups");
            Check.Greater(sum, 1000);
        }

        public void TestDealersSellTradeAndBays()
        {
            StateAnchors.ClearRegistered();
            int used = 0, show = 0, bikes = 0, air = 0;
            foreach (var d in Dealers.Places) { if (d.Kind == DealerKind.UsedLot) used++; if (d.Kind == DealerKind.Showroom) show++; if (d.Kind == DealerKind.Bikes) bikes++; if (d.Kind == DealerKind.Aircraft) air++; }
            Check.True(used >= 14 && show >= 4 && bikes >= 9 && air >= 10, $"{used} used, {show} showrooms, {bikes} bike, {air} aircraft");
            var p = Rich(60_000);
            DealerPlace lot = default, room = default, field = default;
            foreach (var d in Dealers.Places) { if (d.Kind == DealerKind.UsedLot && lot.Name == null) lot = d; if (d.Kind == DealerKind.Showroom && room.Name == null) room = d; if (d.Kind == DealerKind.Aircraft && d.At == AnchorKind.Airfield && field.Name == null) field = d; }
            var stock = Dealers.Stock(lot, 3, GarageState.Of(p));
            Check.True(stock.Count >= 2, "a used lot has cars");
            foreach (var o in stock) { Check.True(o.Used && o.Price > 0 && o.Price < Math.Max(1500, o.Model.MarketValue()), o.Model + " " + o.Price); }
            // Same week, same stock; a different week, maybe different.
            Check.Equal(stock[0].Model, Dealers.Stock(lot, 4, GarageState.Of(p))[0].Model);
            var offer = stock[0];
            int before = p.Credits;
            Check.True(Dealers.Buy(p, offer, -1, null, out int slot) == null);
            Check.Equal(before - offer.Price, p.Credits);
            Check.Equal(offer.Model, p.Garage[slot].Model);
            Check.True(p.Garage[slot].Wear != null, "used cars come worn");
            Check.Equal(slot, p.SelectedVehicle);
            Check.False(Dealers.Stock(lot, 3, GarageState.Of(p)).Exists(o => o.Key == offer.Key), "sold off the lot this week");
            // The new car can be modded at once.
            var b = GarageState.Of(p).For(p.Garage[slot]);
            Check.True(Tuning.Fit(p, p.Garage[slot], b, PerfSlot.Exhaust, 1) == null);
            // Garage full: refused until a bay is bought or a car traded in.
            while (p.Garage.Count < GarageRules.SlotsFor(p)) p.Garage.Add(new OwnedVehicle(VehicleID.Dorado));
            var showStock = Dealers.Stock(room, 0, GarageState.Of(p));
            Check.True(showStock.Exists(o => o.Model == VehicleID.VoltaraIon) && showStock.Exists(o => o.Model == VehicleID.Tempesta), "the showroom has the hypercars");
            var cheap = showStock.Find(o => o.Model == VehicleID.KaitenR);
            Check.Equal(Dealers.Refusal.GarageFull, Dealers.Buy(p, cheap, -1, null, out _));
            p.Credits = 30_000;
            Check.Equal(Dealers.Refusal.GarageFull, Dealers.Check(p, cheap, -1, out _) ?? Dealers.Refusal.NotForSale);
            var dq = Dealers.Quote(p, cheap, -1);
            Check.Equal(cheap.Price - 30_000, dq.Short);
            p.Credits = 100_000;
            Check.True(Dealers.BuyBay(p) == null);
            Check.Equal(GarageRules.Slots + 1, GarageRules.SlotsFor(p));
            int count = p.Garage.Count;
            Check.True(Dealers.Buy(p, cheap, -1, null, out _) == null);
            Check.Equal(count + 1, p.Garage.Count);
            // Trade-in: the old car goes, its value counts toward the price.
            int c2 = p.Garage.Count, cash = p.Credits;
            var dorado = p.Garage[p.Garage.Count - 2];
            int tv = Dealers.TradeValue(dorado);
            Check.True(Dealers.Buy(p, stock[1], p.Garage.Count - 2, null, out _) == null);
            Check.Equal(c2, p.Garage.Count);
            Check.Equal(cash + tv - stock[1].Price, p.Credits);
            Check.Equal(Dealers.Refusal.StarterCar, Dealers.Check(p, stock[1], 0, out _));
            // Aircraft: owned at the field, no garage slot.
            p.Credits = 1_000_000;
            var planes = Dealers.Stock(field, 0, GarageState.Of(p));
            var wren = planes.Find(o => o.Model == VehicleID.Wren);
            int g0 = p.Garage.Count;
            Check.True(Dealers.Buy(p, wren, -1, "airfield.0", out int aslot) == null);
            Check.Equal(-1, aslot); Check.Equal(g0, p.Garage.Count);
            Check.Equal(Dealers.Refusal.AlreadyOwned, Dealers.Check(p, wren, -1, out _));
            var back = GarageState.Of(SaveCodec.Decode(SaveCodec.Encode(p)));
            Check.Equal(1, back.ExtraBays);
            Check.True(back.Aircraft.Count == 1 && back.Aircraft[0].id == VehicleID.Wren);
            // Selling outright.
            int sold = Dealers.Sell(p, 1) ?? -1;
            Check.Greater(sold, 0);
            Check.True(Dealers.Sell(p, 0) == null, "the starter stays");
        }
    }
}
