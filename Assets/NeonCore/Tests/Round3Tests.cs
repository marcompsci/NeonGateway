using System;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Port of Swift UpgradeShopTests (buying, gates, effects).</summary>
    public sealed class UpgradeShopTests
    {
        static PlayerProgress P(int credits, int xp = 0) => new PlayerProgress { Credits = credits, ReputationXP = xp };

        public void TestFirstLevelCostsOneFiftyAndNeedsNoRep()
        {
            var p = P(200);
            Check.Null(UpgradeShop.Buy(UpgradeTrack.Speed, p, out var tier));
            Check.Equal(1, tier.Level);
            Check.Equal(50, p.Credits);
            Check.Equal(1, p.Upgrades.Speed);
            Check.Equal(-150, p.Books.Total(LedgerCategory.Upgrades));
            Check.Equal(1, p.Career.UpgradesBought);
        }

        public void TestNotEnoughCreditsChangesNothing()
        {
            var p = P(100);
            Check.Equal(new UpgradeShop.Refusal(UpgradeShop.RefusalKind.NeedsCredits, 50), UpgradeShop.Buy(UpgradeTrack.Handling, p));
            Check.Equal(100, p.Credits);
            Check.Equal(default(UpgradeLevels), p.Upgrades);
            Check.Equal(0, p.Books.Entries.Count);
        }

        public void TestRepGateBlocksLevelTwoUntilRepLevelOne()
        {
            var p = P(5000);
            UpgradeShop.Buy(UpgradeTrack.Durability, p);
            Check.Equal(new UpgradeShop.Refusal(UpgradeShop.RefusalKind.NeedsRep, 1), UpgradeShop.Buy(UpgradeTrack.Durability, p));
            p.ReputationXP = 100;
            Check.Null(UpgradeShop.Buy(UpgradeTrack.Durability, p, out var t));
            Check.Equal(2, t.Level);
            Check.Equal(5000 - 150 - 400, p.Credits);
        }

        public void TestMaxLevelIsFour()
        {
            var p = P(10_000, 1500);
            for (int i = 0; i < 4; i++) UpgradeShop.Buy(UpgradeTrack.Speed, p);
            Check.Equal(4, p.Upgrades.Speed);
            Check.Equal(10_000 - (150 + 400 + 900 + 1800), p.Credits);
            Check.Equal(new UpgradeShop.Refusal(UpgradeShop.RefusalKind.Maxed), UpgradeShop.Buy(UpgradeTrack.Speed, p));
            Check.Null(UpgradeShop.NextTier(UpgradeTrack.Speed, p.Upgrades));
        }

        public void TestTracksAreIndependent()
        {
            var p = P(1000);
            UpgradeShop.Buy(UpgradeTrack.Speed, p);
            Check.Equal(150, UpgradeShop.NextTier(UpgradeTrack.Handling, p.Upgrades).Value.Cost);
            Check.Equal(400, UpgradeShop.NextTier(UpgradeTrack.Speed, p.Upgrades).Value.Cost);
        }

        public void TestFasterCarActuallyGoesFaster()
        {
            var fast = UpgradeShop.Spec(VehicleSpec.Vesper, new UpgradeLevels(speed: 4));
            var a = VehicleState.Default;
            var b = VehicleState.Default;
            for (int i = 0; i < 60 * 5; i++)
            {
                a = VehicleDynamics.Step(a, new VehicleInput(throttle: 1), VehicleSpec.Vesper, 1.0 / 60);
                b = VehicleDynamics.Step(b, new VehicleInput(throttle: 1), fast, 1.0 / 60);
            }
            Check.Greater(b.Speed, a.Speed * 1.25);
            Check.Greater(b.Speed, VehicleSpec.HarborPatrol.MaxSpeed, "fully upgraded cars outrun patrols");
        }

        public void TestUpgradesSurviveASave()
        {
            var p = P(500);
            UpgradeShop.Buy(UpgradeTrack.Handling, p);
            Check.Equal(1, SaveCodec.LoadProgress(SaveCodec.Encode(p)).Upgrades.Handling);
        }

        public void TestOwnedSpecStacksUpgradesThenWear()
        {
            var wear = new CarWear();
            wear.Parts["engine"] = 1;
            var levels = new UpgradeLevels(speed: 2);
            var s = UpgradeShop.OwnedSpec(VehicleID.Vesper, levels, wear);
            Check.Near(VehicleSpec.Vesper.MaxSpeed * 1.16 * 0.88, s.MaxSpeed, 1e-9);
            Check.Equal(UpgradeShop.Spec(VehicleSpec.Vesper, levels), UpgradeShop.OwnedSpec(VehicleID.Vesper, levels, null));
        }
    }

    /// <summary>Port of the buying parts of Swift CarLineupTests (dealer, locks, exclusives, legends, slots, rims).</summary>
    public sealed class DealershipTests
    {
        static PlayerProgress Rich() => new PlayerProgress { Credits = 100_000, ReputationXP = 1_000_000 };

        public void TestBuyingADealerCar()
        {
            var p = Rich();
            Check.Null(CarLineup.Acquire(VehicleID.Bruiser, p));
            Check.Equal(VehicleID.Bruiser, p.Garage.Last().Model);
            Check.Equal(VehicleID.Bruiser, p.SelectedModel);
            Check.Equal(100_000 - 7_500, p.Credits);
            Check.Equal(-7_500, p.Books.Total(LedgerCategory.Investments));
            Check.Equal(1, p.Career.CarsBought);
        }

        public void TestRepAndCreditLocks()
        {
            var p = new PlayerProgress { Credits = 50_000 };
            Check.Equal(new CarRefusal(CarRefusalKind.NeedsRep, 4), CarLineup.Check(VehicleID.Razor, p));
            p.ReputationXP = 1_000_000;
            p.Credits = 100;
            Check.Equal(new CarRefusal(CarRefusalKind.NotEnoughCredits, 5_400), CarLineup.Check(VehicleID.Kestrel, p));
            Check.Equal(new CarRefusal(CarRefusalKind.NotForSale), CarLineup.Check(VehicleID.HarborPatrol, p));
        }

        public void TestExclusivesAreOnePerPlayer()
        {
            var p = Rich();
            Check.Null(CarLineup.Acquire(VehicleID.RazorNoir, p));
            Check.Equal(new CarRefusal(CarRefusalKind.AlreadyOwned), CarLineup.Check(VehicleID.RazorNoir, p));
        }

        public void TestLegendsAreWonWithGolds()
        {
            var p = Rich();
            Check.Equal(new CarRefusal(CarRefusalKind.NeedsGolds, 1), CarLineup.Check(VehicleID.Stormhawk, p));
            p.Challenge.Golds = 3;
            Check.True(CarLineup.UnclaimedLegends(p).SequenceEqual(new[] { VehicleID.Stormhawk, VehicleID.Seabreeze }));
            int before = p.Credits;
            Check.Null(CarLineup.Acquire(VehicleID.Seabreeze, p));
            Check.Equal(before, p.Credits, "legends are free");
            Check.Equal(0, p.Career.CarsBought, "a claimed legend isn't a purchase");
            Check.Equal(new CarRefusal(CarRefusalKind.NeedsGolds, 2), CarLineup.Check(VehicleID.Ombra, p));
        }

        public void TestGarageSlotsStillLimit()
        {
            var p = Rich();
            for (int i = 0; i < 5; i++) CarLineup.Acquire(VehicleID.Kestrel, p);
            Check.Equal(GarageRules.Slots, p.Garage.Count);
            Check.Equal(new CarRefusal(CarRefusalKind.GarageFull), CarLineup.Check(VehicleID.Bruiser, p));
        }

        public void TestRims()
        {
            var p = Rich();
            Check.Null(RimShop.Fit(new RimSetup(RimStyle.DeepDish, 3), 0, p));
            Check.Equal(new RimSetup(RimStyle.DeepDish, 3), p.Garage[0].Rims.Value);
            Check.Equal(100_000 - 1_200 - 250, p.Credits);
            Check.Equal(250, RimShop.Cost(p.Garage[0].Rims.Value, new RimSetup(RimStyle.DeepDish, 1)));
            var poor = new PlayerProgress { Credits = 10 };
            Check.Equal(1_190, RimShop.Fit(new RimSetup(RimStyle.DeepDish, 0), 0, poor));
            Check.Null(poor.Garage[0].Rims);
        }

        public void TestSavesKeepRimsAndWear()
        {
            var p = new PlayerProgress();
            p.Garage[0].Rims = new RimSetup(RimStyle.Turbofan, 5);
            var w = new CarWear();
            w.Add(50_000, 3);
            p.Garage[0].Wear = w;
            p.Garage[0].Design = "mine.2";
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            Check.Equal(p.Garage[0].Rims.Value, back.Garage[0].Rims.Value);
            Check.True(w.Equals(back.Garage[0].Wear), "wear");
            Check.Equal("mine.2", back.Garage[0].Design);
            var old = SaveCodec.Decode("{\"garage\":[{\"model\":\"vesper\"}]}");
            Check.Null(old.Garage[0].Rims);
            Check.Null(old.Garage[0].Wear);
        }
    }

    /// <summary>Port of Swift MechanicTests.</summary>
    public sealed class MechanicTests
    {
        public void TestDrivingWearsPartsAndSlowsTheCar()
        {
            var w = new CarWear();
            w.Add(12_800 * 10, 4);
            Check.Greater(w.Wear(CarPart.Oil), 0.5);
            Check.Greater(w.Wear(CarPart.Body), 0.1);
            var spec = w.Apply(VehicleID.Vesper.Spec());
            Check.Less(spec.BrakeForce, VehicleID.Vesper.Spec().BrakeForce);
            Check.Less(spec.Acceleration, VehicleID.Vesper.Spec().Acceleration);
        }

        public void TestReportPutsTheWorstFirstAndFixingClearsIt()
        {
            var p = new PlayerProgress { Credits = 10_000 };
            var w = new CarWear();
            w.Add(12_800 * 12, 0);
            p.Garage[0].Wear = w;
            var report = Mechanic.Report(p.Garage[0]);
            Check.Equal(CarPart.Oil, report[0].Part);
            Check.True(Mechanic.Greeting(p.Garage[0]).Contains("oil"));
            var paid = Mechanic.Fix(CarPart.Oil, 0, p);
            Check.NotNull(paid);
            Check.Equal(0.0, p.Garage[0].Wear?.Wear(CarPart.Oil) ?? 0);
            Check.Equal(10_000 - paid.Value, p.Credits);
            Check.Equal(1, p.Career.Repairs);
            Check.Null(Mechanic.Fix(CarPart.Oil, 0, p), "nothing left to fix");
        }

        public void TestRecommendsShopsForWhatTheCarNeeds()
        {
            var car = new OwnedVehicle(VehicleID.Bruiser);
            var w = new CarWear();
            w.Add(0, 10);
            car.Wear = w;
            var tips = Mechanic.Recommendations(car);
            Check.Equal(ShopTip.Kind.Collision, tips[0].Type);
            Check.True(tips.Any(t => t.Type == ShopTip.Kind.Paint));
        }

        public void TestDexAnswersAboutParts()
        {
            var car = new OwnedVehicle(VehicleID.Vesper);
            Check.True(Mechanic.Answer("How do brakes work?", car).Contains("pads"));
            Check.True(Mechanic.Answer("Where should I get it painted?", car).Contains("Chrome & Candy"));
            Check.True(Mechanic.Answer("What's the weather tomorrow?", car).Contains("only know cars"));
            Check.True(Mechanic.Answer("What needs fixing?", car).Contains("great shape"));
        }
    }

    /// <summary>Port of Swift HustleTests.testTrophiesTrackProgressAndPayOnce, plus the Unity trophies and toasts.</summary>
    public sealed class AchievementTests
    {
        public void TestTrophiesTrackProgressAndPayOnce()
        {
            var p = new PlayerProgress();
            Check.Equal(Achievements.All.Count, Achievements.All.Select(a => a.Id).Distinct().Count(), "unique ids");
            Check.Equal(Achievements.Refusal.NotDone, Achievements.Claim("firstJob", p));
            p.CompletedJobs = 1;
            Check.True(Achievements.Claimable(p).Any(a => a.Id == "firstJob"));
            Check.Null(Achievements.Claim("firstJob", p));
            Check.Equal(100, p.Credits);
            Check.Equal(100, p.Books.Total(LedgerCategory.Prizes));
            Check.Equal(Achievements.Refusal.AlreadyClaimed, Achievements.Claim("firstJob", p));
            Check.Equal(Achievements.Refusal.Unknown, Achievements.Claim("nope", p));
            Check.Greater(Achievements.Completion(p), 0);
            Check.Equal(1, Achievements.Find("jobs25").Progress(p));
        }

        public void TestUnlockToastsFireOnce()
        {
            var p = new PlayerProgress();
            var list = new System.Collections.Generic.List<Achievement>();
            Check.Equal(0, Achievements.TakeUnlocked(p, list).Count);
            p.Career.Photos = 1;
            p.Career.CarsBought = 1;
            var got = Achievements.TakeUnlocked(p, list).Select(a => a.Id).ToList();
            Check.True(got.Contains("photographer") && got.Contains("showroom"), string.Join(",", got));
            Check.Equal(0, Achievements.TakeUnlocked(p, list).Count, "announced once");
        }

        public void TestUnityTrophiesMeasureRecords()
        {
            var p = new PlayerProgress();
            p.Career.TopSpeed = 160 / 3.6 * 12.8 + 0.1;
            p.Career.LongestDrift = 3.05;
            Check.True(Achievements.Find("speedDemon").IsDone(p));
            Check.True(Achievements.Find("drifter").IsDone(p));
            p.Upgrades = new UpgradeLevels(4, 4, 3);
            Check.Equal(11, Achievements.Find("fullyTuned").Progress(p));
            Check.False(Achievements.Find("fullyTuned").IsDone(p));
        }

        public void TestOldSavesDontToastEverything()
        {
            // A schema-1 save without the announced list: what's already done counts as announced.
            var p = SaveCodec.Decode("{\"schemaVersion\":1,\"completedJobs\":30}");
            Check.True(p.NotifiedAchievements.Contains("jobs25"));
            Check.Equal(0, Achievements.TakeUnlocked(p, new System.Collections.Generic.List<Achievement>()).Count);
        }
    }

    /// <summary>Port of Swift Bank rules (HustleTests' bank parts) with days passed in.</summary>
    public sealed class BankTests
    {
        public void TestDepositWithdrawAndRefusals()
        {
            var p = new PlayerProgress { Credits = 1_000 };
            Check.Equal(new Bank.Refusal(Bank.RefusalKind.BadAmount), Bank.Deposit(0, p, 100));
            Check.Equal(new Bank.Refusal(Bank.RefusalKind.NotEnoughCash, 500), Bank.Deposit(1_500, p, 100));
            Check.Null(Bank.Deposit(800, p, 100));
            Check.Equal(200, p.Credits);
            Check.Equal(800, p.Bank.Balance);
            Check.Equal(0, p.Books.Entries.Count, "moving money isn't income or spending");
            Check.Equal(new Bank.Refusal(Bank.RefusalKind.NotEnoughSaved, 200), Bank.Withdraw(1_000, p, 100));
            Check.Null(Bank.Withdraw(300, p, 100));
            Check.Equal(500, p.Bank.Balance);
            Check.Equal(500, p.Credits);
        }

        public void TestInterestCompoundsDailyWithACapAndCatchUpLimit()
        {
            var p = new PlayerProgress { Credits = 30_000 };
            Bank.Deposit(10_000, p, 10);
            Check.Equal(100 + 101, Bank.Accrue(p, 12));
            Check.Equal(10_201, p.Bank.Balance);
            Check.Equal(201, p.Bank.InterestEarned);
            Check.Equal(201, p.Books.Total(LedgerCategory.Interest));
            Check.Equal(0, Bank.Accrue(p, 12), "same day: nothing more");
            var big = new PlayerProgress { Credits = 100_000 };
            Bank.Deposit(90_000, big, 0);
            Check.Equal(250 * Bank.MaxCatchUpDays, Bank.Accrue(big, 400), "capped balance, at most 30 days");
            Check.Equal(10_201, Bank.Projected(10_000, 2));
        }

        public void TestDayMatchesSwiftGameClock()
        {
            // 1 Jan 1970 00:00 UTC is day 0; an hour west of UTC it's still 31 Dec 1969 (day -1).
            Check.Equal(0, Bank.Day(new DateTime(1970, 1, 1, 0, 30, 0, DateTimeKind.Utc), TimeSpan.Zero));
            Check.Equal(-1, Bank.Day(new DateTime(1970, 1, 1, 0, 30, 0, DateTimeKind.Utc), TimeSpan.FromHours(-1)));
            Check.Equal(20_000, Bank.Day(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(20_000.5), TimeSpan.Zero));
        }
    }

    /// <summary>Homes in other neighbourhoods: buying, the nearest-home respawn and the map data.</summary>
    public sealed class HomesTests
    {
        public void TestEveryHomeIsOnOpenGroundInItsNeighbourhood()
        {
            // Home tiles are Port Aurora region tiles (round 4); the docks homes keep their docks world positions.
            var d = District.PortAurora;
            foreach (var h in Homes.AllCases)
            {
                var spec = h.Spec();
                Check.False(d.Tile(spec.SpawnTile).IsSolid(), $"{h} spawn");
                Check.False(d.Tile(spec.ParkTile).IsSolid(), $"{h} parking");
                Check.NotEqual(spec.SpawnTile, spec.ParkTile);
                Check.Equal(spec.Neighbourhood, d.NeighborhoodName(Homes.Spawn(h, d).Position), h.ToString());
                Check.Equal(h, Homes.FromRaw(h.RawValue()).Value);
            }
            Check.Equal(GameCoreSpawns.SafehouseRoad.Position, Homes.Spawn(HomeID.SafehouseRow, d).Position);
            Check.Equal(GameCoreSpawns.SafehouseRoad.Position, Homes.Spawn(HomeID.SafehouseRow, District.PortAuroraDocks).Position);
            Check.Equal(7, Homes.ForSale.Count);
        }

        public void TestBuyingAHome()
        {
            var p = new PlayerProgress { Credits = 20_000 };
            Check.True(Homes.Owns(HomeID.SafehouseRow, p), "the Safehouse is always yours");
            Check.Equal(new Homes.Refusal(Homes.RefusalKind.NotForSale), Homes.Buy(HomeID.SafehouseRow, p));
            Check.Equal(new Homes.Refusal(Homes.RefusalKind.Locked, 2), Homes.Buy(HomeID.HillsideLoft, p));
            Check.Null(Homes.Buy(HomeID.DocksLockup, p));
            Check.Equal(14_000, p.Credits);
            Check.Equal(-6_000, p.Books.Total(LedgerCategory.Investments));
            Check.Equal(0, p.Books.Expenses, "a home is an investment, not a cost");
            Check.Equal(new Homes.Refusal(Homes.RefusalKind.AlreadyOwned), Homes.Buy(HomeID.DocksLockup, p));
            Check.Equal(14_000 + 3_600, p.NetWorth - GarageRules.AssetValue(p));
            var poor = new PlayerProgress { Credits = 100 };
            Check.Equal(new Homes.Refusal(Homes.RefusalKind.NotEnoughCredits, 4_400), Homes.Buy(HomeID.AlleysWalkup, poor));
        }

        public void TestRespawnIsAtTheNearestOwnedHome()
        {
            var d = District.PortAuroraDocks;
            var p = new PlayerProgress { Credits = 50_000, ReputationXP = 5_000 };
            var docks = d.Center(new TileCoord(30, 43));
            Check.Equal(HomeID.SafehouseRow, Homes.Nearest(p, d, docks), "only the Safehouse yet");
            Homes.Buy(HomeID.DocksLockup, p);
            Homes.Buy(HomeID.HillsideLoft, p);
            Check.Equal(HomeID.DocksLockup, Homes.Nearest(p, d, docks));
            Check.Equal(HomeID.HillsideLoft, Homes.Nearest(p, d, d.Center(new TileCoord(10, 2))));
            Check.Equal(3, Homes.Owned(p).Count);
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            Check.True(back.Homes.SequenceEqual(p.Homes), "homes are saved");
        }
    }

    /// <summary>Body damage: dents merge and are capped, lamps break on hard corner hits, repairs cost and clear.</summary>
    public sealed class DamageTests
    {
        public void TestDentsMergeAndAreCapped()
        {
            var d = new DamageState();
            Check.False(d.AddImpact(0, 0.5, 2.0, 0.02, 2.2), "too soft to mark");
            Check.True(d.IsClear);
            d.AddImpact(0.2, 0.5, 2.0, 0.3, 2.2);
            d.AddImpact(0.3, 0.5, 2.1, 0.3, 2.2);
            Check.Equal(1, d.Dents.Count, "close hits merge");
            for (int i = 0; i < 30; i++) d.AddImpact(i % 2 == 0 ? -0.9 : 0.9, 0.5, -2 + i * 0.15, 0.2 + (i % 5) * 0.1, 2.2);
            Check.LessOrEqual(d.Dents.Count, DamageState.MaxDents);
            Check.True(d.Dents.All(x => x.Depth <= DamageState.MaxDepth * 1.6 + 1e-9));
        }

        public void TestHardCornerHitsBreakTheNearestLamp()
        {
            var d = new DamageState();
            Check.True(d.AddImpact(-0.7, 0.6, 2.1, 0.8, 2.2));
            Check.Equal(DamageState.Lamp.HeadLeft, d.Broken);
            Check.False(d.AddImpact(-0.7, 0.6, 2.1, 0.8, 2.2), "already broken");
            Check.False(d.AddImpact(0.8, 0.6, 0.0, 0.9, 2.2), "a door hit breaks no lamp");
            d.AddImpact(0.7, 0.6, -2.1, 0.5, 2.2);
            Check.Equal(DamageState.Lamp.HeadLeft | DamageState.Lamp.TailRight, d.Broken);
        }

        public void TestSmokeThenSparksAsTheHullGoes()
        {
            var d = new DamageState { Hull = 2 };
            Check.False(d.Smoking(5));
            d.Hull = 3;
            Check.True(d.Smoking(5));
            Check.False(d.Sparking(5));
            d.Hull = 4;
            Check.True(d.Sparking(5));
        }

        public void TestRepairCostsAndClears()
        {
            var p = new PlayerProgress { Credits = 2_000 };
            Check.Equal(CollisionRepair.Refusal.NothingToFix, CollisionRepair.Repair(p, 0));
            var dmg = new DamageState { Hull = 2 };
            dmg.AddImpact(-0.7, 0.6, 2.1, 1.0, 2.2);
            p.Garage[0].Damage = dmg;
            int cost = CollisionRepair.Cost(dmg);
            Check.Equal(0, cost % 10);
            Check.InRange(cost, CollisionRepair.CallOut + 2 * CollisionRepair.PerHullPoint, 1_000);
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            Check.Equal(cost, CollisionRepair.Cost(back.Garage[0].Damage), "damage is saved");
            Check.Equal(dmg.Broken, back.Garage[0].Damage.Broken);
            Check.Null(CollisionRepair.Repair(p, 0));
            Check.Null(p.Garage[0].Damage);
            Check.Equal(2_000 - cost, p.Credits);
            Check.Equal(1, p.Career.Repairs);
            p.Credits = 10;
            p.Garage[0].Damage = new DamageState { Hull = 3 };
            Check.Equal(CollisionRepair.Refusal.NotEnoughCredits, CollisionRepair.Repair(p, 0));
        }
    }

    /// <summary>The player's best Street Challenge ghost is kept for the week and saved.</summary>
    public sealed class GhostSaveTests
    {
        static Ghost Line(int frames, double speed)
        {
            var r = new GhostRecorder(VehicleID.Kestrel);
            for (int i = 0; i < frames; i++) r.Record(i * Ghost.Interval, new Vec2(i * speed, 3), 0.25);
            return r.Ghost;
        }

        public void TestOnlyTheBestRunOfTheWeekIsKept()
        {
            var p = new PlayerProgress();
            var g1 = Line(120, 10);
            StreetChallenge.Record(12.0, 11.0, 44, p);
            Check.True(StreetChallenge.KeepGhost(g1, 12.0, 44, p));
            StreetChallenge.Record(13.0, 11.0, 44, p);
            Check.False(StreetChallenge.KeepGhost(Line(130, 9), 13.0, 44, p), "slower run");
            Check.Equal(g1.Frames.Count, p.Challenge.Ghost.Frames.Count);
            Check.False(StreetChallenge.KeepGhost(g1, 12.0, 45, p), "another week");
            // A new week drops last week's ghost.
            StreetChallenge.Record(20, 11.0, 45, p);
            Check.Null(p.Challenge.Ghost);
        }

        public void TestGhostRoundTripsAndPlaysBack()
        {
            var p = new PlayerProgress();
            StreetChallenge.Record(11.9, 11.0, 44, p);
            var line = Line(120, 10);
            Check.True(StreetChallenge.KeepGhost(line, 11.9, 44, p));
            var back = SaveCodec.Decode(SaveCodec.Encode(p)).Challenge.Ghost;
            Check.NotNull(back);
            Check.Equal(VehicleID.Kestrel, back.Vehicle);
            Check.Equal(line.Frames.Count, back.Frames.Count);
            var pose = back.Pose(5.05).Value;
            Check.Near(505, pose.position.X, 0.05);
            Check.Near(0.25, pose.heading, 1e-6);
        }
    }

    /// <summary>The rest of the Swift save comes across (read-only import; every field optional).</summary>
    public sealed class SwiftImportGapTests
    {
        public void TestBankCareerTrophiesGhostAndCarsComeAcross()
        {
            var p = SaveCodec.ImportSwift(SaveCodecTests.SwiftSchema4);
            Check.Equal(1_000, p.Bank.Balance);
            Check.Near(120000.5, p.Career.Driven, 1e-9);
            Check.Equal(12, p.Career.HitsLanded);
            Check.Equal(1, p.Career.Tickets);
            Check.True(p.ClaimedAchievements.SequenceEqual(new[] { "firstJob" }));
            Check.Equal(1, p.DesignSerial);
            var razor = p.Garage.First(c => c.Model == VehicleID.RazorNoir);
            Check.Equal("mine.0", razor.Design);
            Check.Near(0.2, razor.Wear.Wear(CarPart.Engine), 1e-9);
            Check.NotNull(p.Challenge.Ghost);
            Check.Equal(1, p.Challenge.Ghost.Frames.Count);
            Check.Equal("2026-11-01T10:00:00Z", p.Books.Entries[0].Date, "credit history keeps its dates");
            Check.Equal(1_000 + 5_230, p.NetWorth - GarageRules.AssetValue(p) - p.Properties.Sum(Properties.ResaleValue));
            Check.Equal(0, Achievements.TakeUnlocked(p, new System.Collections.Generic.List<Achievement>()).Count, "no toast flood after import");
        }

        public const string SwiftRich = @"{ ""schemaVersion"": 4, ""credits"": 10,
          ""garage"": [ { ""model"": ""vesper"", ""rims"": { ""style"": ""deepDish"", ""color"": 3 } },
                        { ""model"": ""kestrel"", ""rims"": { ""style"": ""laserSpokes"", ""color"": 1 }, ""wear"": { ""tires"": 7, ""oil"": ""bad"" } } ],
          ""bank"": { ""balance"": 2500, ""lastInterestDay"": 20400, ""interestEarned"": 75 },
          ""career"": { ""photos"": 3 },
          ""claimedAchievements"": [ ""firstJob"", 7, ""leagueWin"" ],
          ""designs"": [ { ""id"": ""mine.0"", ""name"": ""Tiger"", ""creator"": ""Rook"", ""cells"": [ CELLS ], ""price"": 300 },
                         { ""id"": ""broken"", ""name"": ""Short"", ""creator"": ""Rook"", ""cells"": [ 1, 2 ], ""price"": 1 } ],
          ""designSerial"": 1,
          ""challenge"": { ""week"": 44, ""ghost"": { ""frames"": [ { ""t"": 0, ""x"": 1, ""y"": 2, ""heading"": 0 }, { ""t"": 0.1, ""x"": 3, ""y"": 2, ""heading"": 0 } ], ""vehicle"": ""kestrel"" } } }";

        static string Rich()
        {
            var cells = string.Join(",", Enumerable.Range(0, PaintDesign.Width * PaintDesign.Height).Select(i => (i % 4).ToString()));
            return SwiftRich.Replace("CELLS", cells);
        }

        public void TestRimsDesignsAndOddValues()
        {
            var p = SaveCodec.ImportSwift(Rich());
            Check.Equal(new RimSetup(RimStyle.DeepDish, 3), p.Garage[0].Rims.Value);
            Check.Null(p.Garage[1].Rims, "unknown rim style dropped");
            Check.Near(1, p.Garage[1].Wear.Wear(CarPart.Tires), 1e-9, "wear clamped to 1");
            Check.Equal(0.0, p.Garage[1].Wear.Wear(CarPart.Oil), "bad wear value skipped");
            Check.Equal(2_500, p.Bank.Balance);
            Check.Equal(20_400, p.Bank.LastInterestDay);
            Check.Equal(75, p.Bank.InterestEarned);
            Check.Equal(3, p.Career.Photos);
            Check.True(p.ClaimedAchievements.SequenceEqual(new[] { "firstJob", "leagueWin" }), "non-strings skipped");
            Check.Equal(1, p.Designs.Count, "a short design is dropped");
            Check.Equal("Tiger", p.Designs[0].Name);
            Check.True(p.Designs[0].IsValid);
            Check.Equal(VehicleID.Kestrel, p.Challenge.Ghost.Vehicle);
            // And it all survives the Unity save.
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            Check.Equal(p.Designs[0], back.Designs[0]);
            Check.Equal(2, back.Challenge.Ghost.Frames.Count);
            Check.Equal(75, back.Bank.InterestEarned);
        }

        public void TestMissingFieldsKeepDefaults()
        {
            var p = SaveCodec.ImportSwift(SaveCodecTests.SwiftSchema1);
            Check.Equal(0, p.Bank.Balance);
            Check.Equal(-1, p.Bank.LastInterestDay);
            Check.Equal(0, p.Career.Photos);
            Check.Equal(0, p.Designs.Count);
            Check.Null(p.Challenge.Ghost);
            Check.Null(p.Garage[0].Wear);
        }

        public void TestReducedMotionCarriesOverOnlyWhenSet()
        {
            Check.False(SaveCodec.ImportSwiftSettings(SaveCodecTests.SwiftSettings).ReducedMotion);
            Check.True(SaveCodec.ImportSwiftSettings("{\"reduceMotionOverride\":true}").ReducedMotion);
            Check.False(SaveCodec.ImportSwiftSettings("{\"reduceMotionOverride\":false}").ReducedMotion);
        }
    }

    /// <summary>The new settings (weather, accessibility, performance) are saved and clamped.</summary>
    public sealed class Round3SettingsTests
    {
        public void TestAccessibilitySettingsRoundTrip()
        {
            var s = new GameSettings
            {
                ClearWeatherOnly = true, TextScale = 1.25f, ColourBlindMarkers = true, ReducedMotion = true, HighContrastHud = true,
                Subtitles = true, AdaptiveQuality = false, PerfOverlay = true,
            };
            var back = SaveCodec.DecodeSettings(SaveCodec.EncodeSettings(s));
            Check.True(s.SameAs(back), "round trip");
            Check.Equal(GameSettings.MaxTextScale, new GameSettings { TextScale = 9f }.Normalized().TextScale);
            Check.Equal(GameSettings.MinTextScale, new GameSettings { TextScale = 0.1f }.Normalized().TextScale);
            var old = SaveCodec.DecodeSettings("{\"masterVolume\":0.5}");
            Check.True(old.AdaptiveQuality, "on by default");
            Check.False(old.ReducedMotion);
            Check.Equal(1f, old.TextScale);
        }

        public void TestRecordsLines()
        {
            var p = new PlayerProgress();
            p.Career.TopSpeed = 50 * 12.8;
            p.Career.LongestDrift = 2.5;
            var lines = Records.Lines(p);
            Check.Equal("180 km/h", lines.First(l => l.label == "Top speed").value);
            Check.Equal("112 mph", Records.Lines(p, mph: true).First(l => l.label == "Top speed").value);
            Check.Equal("2.5 s", lines.First(l => l.label == "Longest drift").value);
            Check.True(p.Career.Note(10, 3));
            Check.False(p.Career.Note(10, 1));
            Check.Equal(3.0, p.Career.LongestDrift);
        }
    }
}
