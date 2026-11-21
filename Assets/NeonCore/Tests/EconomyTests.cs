using System;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Ports of the business parts of Swift BusinessTests and HustleTests (tills on play time here:
    /// one business hour = `Properties.SecondsPerHour` seconds of play), plus the paint shop and garage.</summary>
    public sealed class BusinessTests
    {
        const double H = Properties.SecondsPerHour;
        static PlayerProgress Player(int xp = 0, int credits = 0) => new PlayerProgress { ReputationXP = xp, Credits = credits };

        public void TestJobPayAndPaintLandInTheBooks()
        {
            var p = Player(credits: 500);
            p.Earn(200, LedgerCategory.JobPay, "Cold Crate");
            Check.Null(PaintShop.Respray(p, 0, 4, PaintFinish.Gloss));
            Check.Equal(500, p.Credits);
            Check.Equal(200, p.Books.Income);
            Check.Equal(200, p.Books.Expenses);
            Check.Equal(0, p.Books.Profit);
            Check.Equal(2, p.Books.Entries.Count);
        }

        public void TestOldEntriesAreTrimmedButTotalsStay()
        {
            var p = Player();
            for (int i = 0; i < Books.KeepEntries + 40; i++) p.Earn(10, LedgerCategory.JobPay, "job");
            Check.Equal(Books.KeepEntries, p.Books.Entries.Count);
            Check.Equal((Books.KeepEntries + 40) * 10, p.Books.Total(LedgerCategory.JobPay));
            Check.Equal(Books.KeepEntries + 40, p.Books.EntryCount);
        }

        public void TestANewSaveOwnsTheVesper()
        {
            var p = new PlayerProgress();
            Check.Equal(1, p.Garage.Count);
            Check.Equal(VehicleID.Vesper, p.SelectedModel);
        }

        public void TestKeepingAndSellingCars()
        {
            var p = Player();
            Check.True(GarageRules.Keep(VehicleID.Dorado, p));
            Check.True(GarageRules.Keep(VehicleID.Kestrel, p));
            Check.False(GarageRules.Keep(VehicleID.HarborPatrol, p), "no keeping cruisers");
            p.SelectedVehicle = 2;
            Check.Null(GarageRules.Sell(0, p), "the starter stays");
            Check.Equal(GarageRules.ResaleValue(VehicleID.Dorado), GarageRules.Sell(1, p).Value);
            Check.Equal(1, p.SelectedVehicle, "selection follows the car it pointed at");
            Check.Equal(VehicleID.Kestrel, p.SelectedModel);
            Check.Equal(720, p.Credits);
            Check.Equal(720, p.Books.Total(LedgerCategory.VehicleSale));
        }

        public void TestGarageHasLimitedSlots()
        {
            var p = Player();
            for (int i = 0; i < 10; i++) GarageRules.Keep(VehicleID.Dorado, p);
            Check.Equal(GarageRules.Slots, p.Garage.Count);
        }

        public void TestBuyingABusinessIsAnInvestmentNotAnExpense()
        {
            var p = Player(credits: 2_000);
            Check.Null(Properties.Buy(PropertyID.TacoTruck, p, 0));
            Check.Equal(500, p.Credits);
            Check.Equal(1_500, p.Books.Invested);
            Check.Equal(0, p.Books.Expenses);
            Check.Equal(new Properties.Refusal(Properties.RefusalKind.AlreadyOwned), Properties.Buy(PropertyID.TacoTruck, p, 0).Value);
            Check.Equal(new Properties.Refusal(Properties.RefusalKind.Locked, 4), Properties.Buy(PropertyID.Arcade, p, 0).Value);
            var poor = Player(credits: 1_000);
            Check.Equal(new Properties.Refusal(Properties.RefusalKind.NotEnoughCredits, 500), Properties.Buy(PropertyID.TacoTruck, poor, 0).Value);
        }

        public void TestTheTillFillsHourlyUpToItsCap()
        {
            var p = Player(credits: 2_000);
            Properties.Buy(PropertyID.TacoTruck, p, 100);
            var owned = Properties.Owned(PropertyID.TacoTruck, p);
            var twoHours = Properties.TillOf(owned, 0, 100 + 2 * H);
            Check.Equal(240, twoHours.Revenue);
            Check.Equal(108, twoHours.Costs);
            Check.False(twoHours.IsFull);
            var later = Properties.TillOf(owned, 0, 100 + 30 * H);
            Check.True(later.IsFull);
            Check.Equal(120 * 8, later.Revenue, "the till holds 8 hours");
            Check.Equal(132, Properties.Waiting(p, 100 + 2 * H));

            var till = Properties.Collect(PropertyID.TacoTruck, p, 100 + 2 * H);
            Check.Equal(132, till.Value.Profit);
            Check.Equal(500 + 132, p.Credits);
            Check.Equal(240, p.Books.Total(LedgerCategory.BusinessRevenue));
            Check.Equal(-108, p.Books.Total(LedgerCategory.BusinessCosts));
            Check.Null(Properties.Collect(PropertyID.TacoTruck, p, 100 + 2 * H), "empty till");
            Check.Greater(p.Skills.XpOf(Skill.Hustle), 0);
            Check.Equal(132, owned.LifetimeProfit);
        }

        public void TestUpgradesRaiseTakingsAndPaybackIsHonest()
        {
            var p = Player(xp: 5_000, credits: 50_000);
            Properties.Buy(PropertyID.CarWash, p, 0);
            Check.Null(Properties.Upgrade(PropertyID.CarWash, p, 0));
            Check.Null(Properties.Upgrade(PropertyID.CarWash, p, 0));
            Check.Equal(Properties.RefusalKind.MaxLevel, Properties.Upgrade(PropertyID.CarWash, p, 0).Value.Kind);
            var owned = Properties.Owned(PropertyID.CarWash, p);
            Check.Equal(3, owned.Level);
            Check.Equal(4_000 + 2_400 + 4_000, owned.Invested);
            var hour = Properties.TillOf(owned, 0, H);
            Check.Equal((int)(260 * 2.4), hour.Revenue);
            Check.Near(1_500 / 66.0, Properties.PaybackHours(PropertyID.TacoTruck), 0.01);
            int value = Properties.Sell(PropertyID.CarWash, p, H).Value;
            Check.Equal((int)Math.Round(owned.Invested * Properties.ResaleShare, MidpointRounding.AwayFromZero), value);
            Check.Equal(0, p.Properties.Count);
        }

        public void TestCollectAllEmptiesEveryTill()
        {
            var p = Player(xp: 5_000, credits: 10_000);
            Properties.Buy(PropertyID.TacoTruck, p, 0);
            Properties.Buy(PropertyID.CarWash, p, 0);
            var t = Properties.CollectAll(p, 3 * H);
            Check.Equal(360 + 780, t.Revenue);
            Check.Equal(0, Properties.Waiting(p, 3 * H));
        }

        public void TestRawValuesMatchSwift()
        {
            Check.Equal("tacoTruck", PropertyID.TacoTruck.RawValue());
            Check.Equal(PropertyID.Arcade, PropertyIDExtensions.FromRaw("arcade").Value);
            Check.Equal("businessRevenue", LedgerCategory.BusinessRevenue.RawValue());
        }
    }

    public sealed class PaintShopTests
    {
        public void TestResprayCostsByFinishAndRefusesTheSameJob()
        {
            var p = new PlayerProgress { Credits = 1_000 };
            Check.Equal(PaintShop.Refusal.SameAsNow, PaintShop.Respray(p, 0, 0, PaintFinish.Gloss).Value, "the starter is already Harbor Red gloss");
            Check.Null(PaintShop.Respray(p, 0, 5, PaintFinish.Metallic));
            Check.Equal(1_000 - 350, p.Credits);
            Check.Equal(5, p.Garage[0].Colour);
            Check.Equal(PaintFinish.Metallic, p.Garage[0].Finish);
            Check.Null(PaintShop.Respray(p, 0, 5, PaintFinish.Matte), "same colour, new finish is a job");
            Check.Equal(1_000 - 350 - 300, p.Credits);
            Check.Equal(-650, p.Books.Total(LedgerCategory.Paint));
        }

        public void TestResprayRefusals()
        {
            var p = new PlayerProgress { Credits = 100 };
            Check.Equal(PaintShop.Refusal.NotEnoughCredits, PaintShop.Respray(p, 0, 3, PaintFinish.Gloss).Value);
            Check.Equal(PaintShop.Refusal.NoSuchCar, PaintShop.Respray(p, 4, 3, PaintFinish.Gloss).Value);
            Check.Equal(PaintShop.Refusal.NoSuchColour, PaintShop.Respray(p, 0, 99, PaintFinish.Gloss).Value);
            Check.Equal(100, p.Credits);
        }

        public void TestFinishesLookDifferent()
        {
            Check.Greater(PaintFinish.Metallic.Metallic(), PaintFinish.Gloss.Metallic());
            Check.Less(PaintFinish.Matte.Smoothness(), PaintFinish.Gloss.Smoothness());
            Check.Equal(PaintShop.Colours[0].Colour, PaintShop.ColourOf(new OwnedVehicle(VehicleID.Vesper)));
        }
    }

    public sealed class ChallengeTests
    {
        readonly District district = District.PortAuroraDocks;

        public void TestWeeksStartOnMondayUTC()
        {
            var monday = StreetChallenge.Epoch;
            Check.Equal(0, StreetChallenge.Week(monday));
            Check.Equal(0, StreetChallenge.Week(monday.AddSeconds(7 * 86400 - 1)));
            Check.Equal(1, StreetChallenge.Week(monday.AddSeconds(7 * 86400)));
            Check.Equal(monday.AddSeconds(7 * 86400), StreetChallenge.Ends(0));
            Check.Equal(40, StreetChallenge.Week(DateTimeOffset.FromUnixTimeSeconds(1_791_950_000).UtcDateTime), "13 October 2026");
        }

        public void TestRouteIsFiveDifferentReachableCheckpointsAndStableForTheWeek()
        {
            for (int week = 0; week < 30; week++)
            {
                var route = StreetChallenge.Route(week);
                Check.Equal(StreetChallenge.CheckpointCount, route.Count);
                Check.Equal(route.Count, route.Distinct().Count(), $"week {week} repeats a checkpoint");
                Check.True(route.All(z => StreetChallenge.Pool.Contains(z)));
                Check.True(route.SequenceEqual(StreetChallenge.Route(week)), "same week, same route");
            }
            Check.False(StreetChallenge.Route(1).SequenceEqual(StreetChallenge.Route(2)), "routes change");
        }

        public void TestChallengeIsNotOnTheJobLadder()
        {
            Check.False(Missions.All.Any(d => d.Id == MissionID.StreetChallenge));
            Check.False(MissionIDExtensions.Jobs.Contains(MissionID.StreetChallenge));
            Check.Equal(StreetChallenge.CheckpointCount, Missions.With(MissionID.StreetChallenge).Objectives.Count);
        }

        public void TestNovaFinishesEveryRouteWithTimeToSpare()
        {
            for (int week = 0; week < 12; week++)
            {
                var def = StreetChallenge.Def(week);
                var ghost = StreetChallenge.Rival(def);
                Check.Greater(ghost.Duration, 15, $"week {week} is too short");
                Check.Less(ghost.Duration, StreetChallenge.TimeLimit * 0.7, $"week {week}: Nova took {ghost.Duration}s");
                var last = district.Zones[def.Objectives[def.Objectives.Count - 1].Zones[0]].Rect;
                Check.True(last.Contains(ghost.Pose(ghost.Duration + 5).Value.position), $"week {week} ghost ends off the route");
            }
        }

        public void TestRivalIsDeterministic()
        {
            var def = StreetChallenge.Def(7);
            Check.True(StreetChallenge.Rival(def).SameAs(StreetChallenge.Rival(def)));
        }

        public void TestGhostInterpolatesBetweenFrames()
        {
            var g = new Ghost();
            g.Frames.Add(new GhostFrame(0, 0, 0, 0));
            g.Frames.Add(new GhostFrame(0.1, 10, 0, 0.2));
            var mid = g.Pose(0.05).Value;
            Check.Near(5, mid.position.X, 0.001);
            Check.Near(0.1, mid.heading, 0.001);
            Check.Equal(10.0, g.Pose(9).Value.position.X, "parks at the end");
            Check.Null(new Ghost().Pose(1));
        }

        public void TestRecorderSamplesEveryTenthOfASecond()
        {
            var r = new GhostRecorder();
            for (int i = 0; i < 60; i++) r.Record(i / 60.0, new Vec2(i, 0), 0);
            Check.Near(10, r.Ghost.Frames.Count, 1);
        }

        public void TestMedals()
        {
            Check.Equal(Medal.Gold, StreetChallenge.MedalFor(40, 41));
            Check.Equal(Medal.Silver, StreetChallenge.MedalFor(45, 41));
            Check.Equal(Medal.Bronze, StreetChallenge.MedalFor(60, 41));
            Check.True(Medal.Gold > Medal.Silver && Medal.Silver > Medal.Bronze);
        }

        public void TestRecordPaysEachMedalOnceAndResetsWeekly()
        {
            var p = new PlayerProgress();
            var slow = StreetChallenge.Record(60, 41, 3, p);
            Check.Equal(Medal.Bronze, slow.Medal);
            Check.Equal(40, slow.Bonus);
            var gold = StreetChallenge.Record(40, 41, 3, p);
            Check.Equal(180 - 40, gold.Bonus, "pays the difference");
            Check.True(gold.NewBest);
            var again = StreetChallenge.Record(39, 41, 3, p);
            Check.Equal(0, again.Bonus);
            Check.Equal(180, p.Credits);
            Check.Equal(1, p.Challenge.Golds);
            Check.Equal(3, p.Challenge.Attempts);
            StreetChallenge.RecordAttempt(4, p);
            Check.Equal(4, p.Challenge.Week);
            Check.Null(p.Challenge.Medal, "a new week starts fresh");
            Check.Equal(1, p.Challenge.Golds, "golds are lifetime");
        }
    }
}
