using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 9 loot and economy (phases 23-28): safe codes and clues, stashes, side jobs, keep-or-sell pricing,
    /// junkyard rebuilds, the impound, watches and the "keep it home" storage rules.</summary>
    public sealed class Round9LootTests
    {
        static LootState Fresh(ulong seed = 0xC0DE5EED)
        {
            return new LootState { Seed = seed };
        }

        // MARK: Phase 23 safes

        public void TestSafeCodesAreDeterministicPerSeedAndDifferAcrossSlots()
        {
            var a = Fresh(11);
            var b = Fresh(11);
            var c = Fresh(12);
            int differ = 0;
            foreach (var place in Safes.Places)
                for (int i = 0; i < 2; i++)
                {
                    var sa = Safes.For(a, place, i);
                    var sb = Safes.For(b, place, i);
                    Check.Equal(sa.Code, sb.Code, "same seed, same code");
                    Check.Equal(sa.Clue, sb.Clue);
                    Check.Equal(string.Join("|", sa.ClueLines), string.Join("|", sb.ClueLines), "same clue text");
                    if (Safes.For(c, place, i).Code != sa.Code) differ++;
                }
            Check.True(differ >= 7, $"another slot's seed gives other codes ({differ}/10 differ)");
        }

        public void TestCodeKindsLengthsAndCluesMatch()
        {
            var s = Fresh();
            var kinds = new HashSet<SafeCodeKind>();
            for (ulong seed = 1; seed < 400; seed++)
            {
                s.Seed = seed;
                foreach (var place in Safes.Places)
                    for (int i = 0; i < 2; i++)
                    {
                        var safe = Safes.For(s, place, i);
                        kinds.Add(safe.CodeKind);
                        int want = safe.CodeKind == SafeCodeKind.Digits4 ? 4 : safe.CodeKind == SafeCodeKind.Digits5 ? 5 : safe.CodeKind == SafeCodeKind.Digits6 ? 6 : -1;
                        if (want > 0) { Check.Equal(want, safe.Code.Length); Check.True(safe.Code.All(char.IsDigit), safe.Code); }
                        else { Check.True(safe.Code.Length >= 5 && safe.Code.All(char.IsUpper), safe.Code); Check.True(safe.Clue == ClueKind.Painting || safe.Clue == ClueKind.BookSpine || safe.Clue == ClueKind.Note); }
                        Check.True(safe.ClueSpot != null && safe.ClueLines.Length > 0, "a clue in the room");
                        // The clue really gives the code away.
                        if (safe.Clue == ClueKind.Calendar)
                        {
                            Check.Equal(safe.Code, string.Concat(safe.Circled.Select(d => d.ToString())), "circled dates, in order, are the code");
                            for (int k = 1; k < safe.Circled.Length; k++) Check.True(safe.Circled[k] > safe.Circled[k - 1], "in calendar order");
                            Check.True(safe.Circled.All(d => d >= 1 && d <= 28));
                        }
                        else
                        {
                            string all = string.Join(" ", safe.ClueLines).Replace(" ", "");
                            Check.True(all.Contains(safe.Code), $"{safe.Clue} shows {safe.Code}: {string.Join(" / ", safe.ClueLines)}");
                        }
                    }
            }
            Check.Equal(4, kinds.Count, "4, 5, 6 digits and words all appear");
        }

        public void TestWrongTriesTripTheAlarmAfterThree()
        {
            var s = Fresh();
            var safe = Safes.For(s, AnchorKind.House, 0);
            string wrong = safe.Code == "0000" ? "1111" : "0000";
            Check.Equal(SafeTry.Invalid, Safes.Try(s, safe, "12", 0), "too short");
            Check.Equal(SafeTry.Wrong, Safes.Try(s, safe, wrong, 0));
            Check.Equal(SafeTry.Wrong, Safes.Try(s, safe, wrong, 0));
            Check.Equal(2, Safes.Tries(s, safe));
            Check.Equal(SafeTry.Alarm, Safes.Try(s, safe, wrong, 0));
            Check.Equal(1, s.AlarmsTripped);
            Check.Equal(0, Safes.Tries(s, safe), "counter restarts after the alarm");
            Check.Equal(SafeTry.Opened, Safes.Try(s, safe, safe.Code, 10));
            Check.Equal(SafeTry.AlreadyOpen, Safes.Try(s, safe, safe.Code, 11));
            int cash = Safes.Loot(s, safe);
            Check.True(cash > 0 && s.Carried.Any(c => c.Kind == LootKind.CashBag && c.Value == cash), "cash goes in a carried bag");
        }

        public void TestWordSafeTakesLettersInAnyCase()
        {
            var s = Fresh();
            var safe = Safes.For(s, AnchorKind.MountainCabin, 0);
            Check.True(safe.IsWord);
            Check.Equal(SafeTry.Opened, Safes.Try(s, safe, safe.Code.ToLowerInvariant(), 0));
        }

        public void TestEmptiedSafeRestocksWithANewCode()
        {
            var s = Fresh();
            var safe = Safes.For(s, AnchorKind.Mansion, 0);
            Safes.Try(s, safe, safe.Code, 100);
            Check.False(Safes.Restock(s, safe.Id, 100 + Safes.RefillSeconds - 1));
            Check.True(Safes.IsOpen(s, safe, 200));
            Check.True(Safes.Restock(s, safe.Id, 100 + Safes.RefillSeconds));
            var again = Safes.For(s, AnchorKind.Mansion, 0);
            Check.Equal(1, again.Round);
            Check.False(Safes.IsOpen(s, again, 100 + Safes.RefillSeconds));
            Check.NotEqual(safe.ClueKey, again.ClueKey);
        }

        // MARK: Phase 24 stashes and side jobs

        public void TestStashesScaleRespawnAndGlowOnlyWhenLooking()
        {
            var s = Fresh();
            var house = Stashes.In(s, AnchorKind.House, 0);
            var mansion = Stashes.In(s, AnchorKind.Mansion, 0);
            Check.True(house.Count >= 2 && house.Count <= 3);
            Check.True(mansion.Min(m => m.Amount) > house.Max(h => h.Amount), "mansions hide more than houses");
            var d = house[0];
            Check.Equal(d.Amount, Stashes.Take(s, d, 50));
            Check.Equal(0, Stashes.Take(s, d, 60), "already empty");
            Check.False(Stashes.Available(s, d, 50 + Stashes.RespawnSeconds - 1));
            Check.True(Stashes.Available(s, d, 50 + Stashes.RespawnSeconds));
            Check.Equal(0.0, Stashes.Glow(1.0, -1), "behind you: no glow");
            Check.Equal(0.0, Stashes.Glow(3.0, 1), "too far: no glow");
            Check.True(Stashes.Glow(1.0, 1) > 0.2 && Stashes.Glow(1.0, 1) <= 0.6, "close and looking: a faint glow");
            Check.True(Stashes.Glow(0.5, 1) > Stashes.Glow(2.0, 1), "brighter closer");
        }

        public void TestSideJobsRunTheirLegsAndRules()
        {
            var s = Fresh(7);
            var board = SideJobs.Board(s, 3);
            Check.Equal(SideJobs.OffersPerDay, board.Count);
            Check.Equal(board[0].Title, SideJobs.Board(s, 3)[0].Title, "the same board all day");
            var kinds = new HashSet<SideKind>();
            for (int i = 0; i < 60; i++) kinds.Add(SideJobs.Make(s.Seed, 1, i).Kind);
            Check.Equal(6, kinds.Count, "every kind of side job turns up");

            // A debt collection fails on a kill; a clean one pays.
            SideJob debt = null;
            for (int i = 0; debt == null; i++) { var j = SideJobs.Make(s.Seed, 2, i); if (j.Kind == SideKind.DebtCollection) debt = j; }
            var p = new PlayerProgress();
            Check.True(debt.Start(p, 0));
            Check.Equal(SideStep.Failed, debt.Step(0.1, debt.Current.At, false, 0, 1));
            debt = SideJobs.Make(s.Seed, 2, int.Parse(debt.Id.Split('.')[2]));
            debt.Start(p, 0);
            Check.Equal(SideStep.Running, debt.Step(0.1, debt.Current.At, false, 0, 0), "a talk leg waits for the prompt");
            Check.Equal(SideStep.LegDone, debt.Act(debt.Current.At));
            Check.Equal(SideStep.Done, debt.Step(0.1, debt.Current.At, false, 0, 0));
            int before = p.Credits;
            int paid = debt.Collect(p, s);
            Check.True(paid > 0 && p.Credits == before + paid && s.SideJobsDone == 1);
            Check.Equal(0, debt.Collect(p, s), "paid once");

            // A race wager takes the stake and pays it back doubled; the clock runs from the line.
            SideJob race = null;
            for (int i = 0; race == null; i++) { var j = SideJobs.Make(s.Seed, 4, i); if (j.Kind == SideKind.RaceWager) race = j; }
            p.Credits = race.Wager - 1;
            Check.False(race.Start(p, 0), "can't cover the wager");
            p.Credits = race.Wager;
            Check.True(race.Start(p, 0));
            Check.Equal(0, p.Credits);
            race.Step(100, new Vec2(-1e6, -1e6), true, 0, 0);
            Check.Equal(0.0, race.Elapsed, "no clock before the start line");
            for (int leg = 0; leg < race.Legs.Count; leg++) race.Step(1, race.Current.At, true, 0, 0);
            Check.True(race.Finished);
            Check.Equal(race.Wager * 2, race.Collect(p, s));
        }

        public void TestDeliveryClockAndEscortDamage()
        {
            var s = Fresh(9);
            SideJob del = null, esc = null;
            for (int i = 0; del == null || esc == null; i++)
            {
                var j = SideJobs.Make(s.Seed, 5, i);
                if (j.Kind == SideKind.Delivery && del == null) del = j;
                if (j.Kind == SideKind.Escort && esc == null) esc = j;
            }
            var p = new PlayerProgress();
            del.Start(p, 0);
            del.Act(del.Current.At);
            Check.Equal(SideStep.Failed, del.Step(del.TimeLimit + 1, new Vec2(-1e6, 0), false, 0, 0));
            esc.Start(p, 1);
            Check.Equal(SideStep.Running, esc.Step(0.1, esc.Current.At, false, 1, 0), "on foot doesn't count for an escort");
            Check.Equal(SideStep.LegDone, esc.Step(0.1, esc.Current.At, true, 1, 0));
            Check.Equal(SideStep.Failed, esc.Step(0.1, new Vec2(-1e6, 0), true, 1 + esc.MaxDamage + 0.5, 0));
        }

        // MARK: Phase 25 keep or sell

        public void TestKeepOrSellMathIsExact()
        {
            var s = Fresh(3);
            foreach (var m in CarDeals.Exotics)
                foreach (var src in new[] { "mansion.0", "mansion.1", "warehouse.0", "impoundlot.0" })
                {
                    var q = CarDeals.QuoteFor(s.Seed, m, src);
                    Check.True(q.SellPct >= 35 && q.SellPct <= 50 && q.KeepPct >= 55 && q.KeepPct <= 70);
                    Check.Equal(q.Value * q.SellPct / 100, q.Sell);
                    Check.Equal(q.Value * q.KeepPct / 100, q.Keep);
                    Check.True(q.Keep > q.Sell, "keeping always costs more than selling pays");
                    Check.Equal(q.Keep - q.Sell, q.Gap);
                    Check.Equal(q.Sell, CarDeals.QuoteFor(s.Seed, m, src).Sell, "same quote every time");
                }
            Check.Equal(92_000, CarDeals.ValueOf(VehicleID.Ombra), "collector value for a legend");
            LootHooks.CarValue = m => m == VehicleID.Razor ? 300_000 : 0;
            try { Check.Equal(300_000, CarDeals.ValueOf(VehicleID.Razor), "the vehicles work's value wins"); }
            finally { LootHooks.CarValue = null; }
        }

        public void TestKeepingAndSellingADeliveredCar()
        {
            var s = Fresh(4);
            var p = new PlayerProgress { Credits = 0 };
            s.CarriedCar = new StolenCar(VehicleID.RazorNoir, "mansion.0", CarDeals.ValueOf(VehicleID.RazorNoir));
            var q = CarDeals.QuoteFor(s.Seed, VehicleID.RazorNoir, "mansion.0");
            Check.Equal(CarDeals.Refusal.NotEnoughCredits, CarDeals.Keep(p, s));
            Check.Equal(q.Keep, CarDeals.Shortfall(p, s));
            // Sell another car to afford it.
            p.Garage.Add(new OwnedVehicle(VehicleID.Razor));
            int got = CarDeals.SellOwned(p, 1).Value;
            Check.Equal(GarageRules.ResaleValue(VehicleID.Razor), got);
            p.Credits = q.Keep;
            Check.True(CarDeals.Keep(p, s) == null);
            Check.Equal(0, p.Credits);
            Check.Equal(VehicleID.RazorNoir, p.Garage[p.Garage.Count - 1].Model);
            Check.True(s.CarriedCar == null && s.CarsKept == 1);
            s.CarriedCar = new StolenCar(VehicleID.Ombra, "mansion.1", CarDeals.ValueOf(VehicleID.Ombra));
            int sold = CarDeals.Sell(p, s).Value;
            Check.Equal(CarDeals.QuoteFor(s.Seed, VehicleID.Ombra, "mansion.1").Sell, sold);
            Check.Equal(sold, p.Credits);
        }

        // MARK: Phase 26 junkyard and impound

        public void TestRebuildStagesNeedPartsAndTime()
        {
            var s = Fresh(5);
            var p = new PlayerProgress { Credits = 1_000_000 };
            var wrecks = Junkyards.Wrecks(s, 0, 2);
            Check.Equal(Junkyards.WrecksPerYard, wrecks.Count);
            Check.Equal(wrecks[1].Id, Junkyards.Wrecks(s, 0, 2)[1].Id, "the same lot all week");
            var w = wrecks[0];
            Check.True(Junkyards.Buy(p, s, w) == null);
            Check.Equal(Junkyards.Refusal.AlreadyBought, Junkyards.Buy(p, s, w));
            var r = s.Rebuilds[0];
            Check.Equal(Junkyards.Refusal.NotHome, Junkyards.StartStage(p, r, 0), "tow it home first");
            Check.True(Junkyards.Delivered(s, r.Id));
            double t = 0;
            foreach (RebuildStage st in new[] { RebuildStage.Frame, RebuildStage.Engine, RebuildStage.Body, RebuildStage.Paint })
            {
                Check.Equal(st, r.Stage);
                Check.True(Junkyards.StartStage(p, r, t) == null);
                Check.Equal(Junkyards.Refusal.Busy, Junkyards.StartStage(p, r, t));
                Check.Equal(0, Junkyards.Step(s, t + Junkyards.StageSeconds[(int)st] - 1), "not before its time");
                t += Junkyards.StageSeconds[(int)st];
                Check.Equal(1, Junkyards.Step(s, t));
            }
            Check.Equal(RebuildStage.Done, r.Stage);
            Check.Equal(1, s.Rebuilt);
            int spent = w.Price;
            foreach (RebuildStage st in new[] { RebuildStage.Frame, RebuildStage.Engine, RebuildStage.Body, RebuildStage.Paint }) spent += Junkyards.PartsCost(w.Model, st);
            Check.Equal(spent, r.Spent);
            Check.True(Junkyards.Profit(r) > 0, "a finished rebuild makes money");
            int before = p.Credits;
            Check.True(Junkyards.SellFinished(p, s, r) == null);
            Check.Equal(before + Junkyards.RebuiltValue(w.Model), p.Credits);
            Check.Equal(0, s.Rebuilds.Count);
            Check.True(Junkyards.PartsCost(VehicleID.Arc, RebuildStage.Engine, true) > Junkyards.PartsCost(VehicleID.Arc, RebuildStage.Engine), "phone orders cost more");
        }

        public void TestImpoundSeizeAndRelease()
        {
            var s = Fresh(6);
            var p = new PlayerProgress { Credits = 100 };
            Check.False(Impound.Seize(p, s, 0), "the starter is towed home, not impounded");
            p.Garage.Add(new OwnedVehicle(VehicleID.Bruiser) { Colour = 3 });
            p.SelectedVehicle = 1;
            Check.True(Impound.Seize(p, s, 1));
            Check.Equal(1, p.Garage.Count);
            Check.Equal(0, p.SelectedVehicle);
            Check.Equal(Impound.Refusal.NotEnoughCredits, Impound.Release(p, s, 0));
            p.Credits = s.Impounded[0].Fee;
            Check.True(Impound.Release(p, s, 0) == null);
            Check.Equal(3, p.Garage[1].Colour, "paint kept");
            Check.Equal(0, p.Credits);
            var lot = Impound.Lot(s, 1);
            Check.True(CarDeals.Exotics.Contains(lot[0]) && CarDeals.Exotics.Contains(lot[1]), "exotics on the lot");
            Check.True(Impound.RaidHeat(Impound.Entry.Smash) >= HeatRules.StarThresholds[4], "smashing the gate: five stars");
        }

        // MARK: Phase 27 watches

        public void TestWatchCatalogueIsOriginalAndInRange()
        {
            Check.True(Watches.All.Count >= 20);
            Check.Equal(Watches.All.Count, Watches.All.Select(w => w.Id).Distinct().Count());
            Check.True(Watches.All.All(w => w.Value >= 100_000 && w.Value <= 500_000), "¢100,000 to ¢500,000");
            Check.True(Watches.All.Any(w => w.Maker == WatchMaker.Aubervane) && Watches.All.Any(w => w.Maker == WatchMaker.Kairovant));
            foreach (WatchMissionKind k in Enum.GetValues(typeof(WatchMissionKind))) Check.True(Watches.All.Any(w => w.Mission == k), "missions of every kind: " + k);
        }

        public void TestWatchMissionsTrailToTheVault()
        {
            var s = Fresh(8);
            var trail = Watches.All.First(w => w.Mission == WatchMissionKind.Trail);
            // Finish the ones before it so it's open.
            foreach (var w in Watches.All) { if (w == trail) break; s.WatchesFound.Add(w.Id); }
            Check.True(Watches.IsOpen(s, trail));
            var m = Watches.MissionFor(s, trail);
            Check.Equal(4, m.Steps.Count);
            Check.Equal(m.VaultSafe.Code, Watches.MissionFor(s, trail).VaultSafe.Code, "the same code every time");
            string pieces = "";
            for (int i = 0; i < 3; i++)
            {
                var st = m.Steps[i];
                Check.Equal(Watches.SearchResult.NotHere, Watches.Search(s, m, AnchorKind.Mansion, 0));
                Check.Equal(Watches.SearchResult.Revealed, Watches.Search(s, m, st.Place, st.Index));
                pieces += m.VaultSafe.Code.Substring(i * 2, 2);
                Check.True(st.Reveal.Contains(m.VaultSafe.Code.Substring(i * 2, 2)), "each spot gives a piece");
            }
            Check.Equal(m.VaultSafe.Code, pieces);
            var vault = Watches.VaultAt(s, m.Steps[3].Index);
            Check.True(vault != null && vault.Watch == trail, "the vault shows at the mansion now");
            Check.Equal(SafeTry.Opened, Safes.Try(s, vault.VaultSafe, pieces, 0));
            Safes.Loot(s, vault.VaultSafe);
            Watches.VaultOpened(s, vault);
            Check.True(s.Carried.Any(c => c.Kind == LootKind.Watch && c.Id == trail.Id), "the watch is in your hands");
            Check.True(Watches.Done(s, trail));
        }

        public void TestRiddleFindsTheWatchDirectly()
        {
            var s = Fresh(10);
            var riddle = Watches.All.First(w => w.Mission == WatchMissionKind.Riddle);
            foreach (var w in Watches.All) { if (w == riddle) break; s.WatchesFound.Add(w.Id); }
            var m = Watches.MissionFor(s, riddle);
            Check.Equal(1, m.Steps.Count);
            Check.Equal(Watches.SearchResult.Found, Watches.Search(s, m, AnchorKind.WatchHideout, m.Steps[0].Index));
            Check.Equal(riddle.Value, s.CarriedValue);
            Check.Equal(Watches.Open(s).Count, Math.Min(Watches.OpenAtOnce, Watches.All.Count(w => !Watches.Done(s, w))));
        }

        // MARK: Phase 28 storage rules

        public void TestCarriedLootIsYoursOnlyOnceStoredAndSaved()
        {
            var p = new PlayerProgress { Credits = 10 };
            var s = LootState.Of(p);
            var w = Watches.All[0];
            s.Carried.Add(w.Item);
            s.Carried.Add(new LootItem(LootKind.CashBag, "bag", "Cash", 2_500));
            s.CarriedCar = new StolenCar(VehicleID.Ombra, "mansion.0", 92_000);
            // Saved while still carried: none of it survives a reload.
            var reloaded = SaveCodec.Decode(SaveCodec.Encode(p));
            var rs = LootState.Of(reloaded);
            Check.Equal(0, rs.Carried.Count);
            Check.True(rs.CarriedCar == null);
            Check.Equal(s.Seed, rs.Seed, "the slot's seed is saved");
            // Stored at home, then saved: kept.
            var r = LootRules.StoreAll(p, s);
            Check.Equal(1, r.Watches);
            Check.Equal(2_500, r.Cash);
            Check.Equal(2_510, p.Credits);
            Check.Equal(0, s.Carried.Count);
            var after = LootState.Of(SaveCodec.Decode(SaveCodec.Encode(p)));
            Check.True(after.HasWatch(w.Id), "the stored watch survives the save");
            Check.Equal(1, after.WatchesStored);
        }

        public void TestDeathOrBustLosesCarriedLootOnce()
        {
            var s = Fresh();
            s.Carried.Add(new LootItem(LootKind.Jewellery, "j", "Ring", 4_000));
            s.Stored.Add(new LootItem(LootKind.Art, "a", "Painting", 9_000));
            s.CarriedCar = new StolenCar(VehicleID.Razor, "mansion.0", 24_000);
            Check.Equal(28_000, LootRules.LoseCarried(s));
            Check.Equal(0, LootRules.LoseCarried(s), "a second report loses nothing more");
            Check.Equal(1, s.Stored.Count, "stored loot is safe");
            Check.Equal(28_000, s.LootLost);
        }

        public void TestHomeAtAndFence()
        {
            var p = new PlayerProgress();
            var s = LootState.Of(p);
            var safehouse = Homes.Spawn(HomeID.SafehouseRow, District.PortAurora).Position;
            Check.Equal(HomeID.SafehouseRow, LootRules.HomeAt(p, safehouse));
            Check.True(LootRules.HomeAt(p, safehouse + new Vec2(5_000, 0)) == null);
            s.Stored.Add(Watches.All[0].Item);
            int pay = Fence.Sell(p, s, 0, false).Value;
            Check.Equal((int)Math.Round(Watches.All[0].Value * Watches.FenceShare, MidpointRounding.AwayFromZero), pay);
            Check.Equal(pay, p.Credits);
            Check.Equal(0, s.Stored.Count);
        }

        public void TestSaveRoundTripAndDamagedBlock()
        {
            var p = new PlayerProgress();
            var s = LootState.Of(p);
            s.SafeRound["safe.house.0"] = 2;
            s.SafeOpenedAt["safe.house.0"] = 55.5;
            s.CluesRead.Add("safe.house.0/2");
            s.StashTaken["stash.x"] = 12;
            s.Rebuilds.Add(new RebuildProject { Id = "wreck.0.0.0", Model = VehicleID.Arc, Stage = RebuildStage.Body, StartedAt = 9, Spent = 4321, AtHome = true });
            s.Impounded.Add(new ImpoundedCar { Model = VehicleID.Solace, Colour = 2, Fee = 900 });
            s.WatchSteps["aub.lune"] = 2;
            s.SafesCracked = 4; s.CarsReleased = 1;
            var back = LootState.Of(SaveCodec.Decode(SaveCodec.Encode(p)));
            Check.Equal(2, back.SafeRound["safe.house.0"]);
            Check.Equal(55.5, back.SafeOpenedAt["safe.house.0"]);
            Check.True(back.CluesRead.Contains("safe.house.0/2"));
            Check.Equal(RebuildStage.Body, back.Rebuilds[0].Stage);
            Check.Equal(4321, back.Rebuilds[0].Spent);
            Check.True(back.Rebuilds[0].AtHome);
            Check.Equal(900, back.Impounded[0].Fee);
            Check.Equal(2, back.WatchSteps["aub.lune"]);
            Check.Equal(4, back.SafesCracked);
            Check.Equal(1, back.CarsReleased);
            var clone = (LootState)s.CloneBlock();
            clone.Stored.Add(new LootItem(LootKind.Art, "x", "x", 1));
            Check.Equal(0, s.Stored.Count, "deep clone");
            var broken = new LootState();
            broken.Decode(new Dictionary<string, object> { ["stored"] = "nope", ["rebuilds"] = new List<object> { 5, null }, ["seed"] = 3.5 });
            Check.True(broken.Seed != 0 && broken.Stored.Count == 0 && broken.Rebuilds.Count == 0, "a damaged block loads with defaults");
        }

        public void TestLootHotPathsDontAllocate()
        {
            var s = Fresh();
            for (int i = 0; i < 6; i++) s.Carried.Add(new LootItem(LootKind.CashBag, "b" + i, "Cash", 100 * i));
            var job = SideJobs.Make(s.Seed, 1, 0);
            job.Start(new PlayerProgress { Credits = 1_000_000 }, 0);
            double acc = 0;
            for (int i = 0; i < 100; i++) { acc += s.CarriedValue + s.CarriedWeight + Stashes.Glow(1, 0.9); job.Step(0.016, new Vec2(-1e6, -1e6), false, 0, 0); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) { acc += s.CarriedValue + s.CarriedWeight + Stashes.Glow(1, 0.9); job.Step(0.0001, new Vec2(-1e6, -1e6), false, 0, 0); Junkyards.Step(s, i); }
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Check.True(used == 0, $"{used} bytes allocated in the loot per-frame paths");
            Check.True(acc > 0);
        }
    }
}
