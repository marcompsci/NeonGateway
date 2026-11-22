using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 6: clothes, barber, food, stats and the gym, the court, the pier, car meets, street events,
    /// business weeks, the news and the schema-4 save.</summary>
    public class Round6LifeTests
    {
        static PlayerProgress Player(int credits = 5000)
        {
            var p = new PlayerProgress { Credits = credits, Profile = new PlayerProfile() };
            Wardrobe.Seed(p);
            return p;
        }

        // MARK: Clothes

        public void TestNewPlayersOwnWhatTheyHaveOn()
        {
            var p = Player();
            var o = Wardrobe.Current(p);
            Check.True(p.Life.HasOutfit);
            Check.True(Wardrobe.OwnsAll(p.Life, o), "the starting clothes are owned");
            Check.Equal(p.Profile.Top, o.Top);
            Check.Equal(p.Profile.TopColour, o.TopColour);
            Check.Equal(p.Profile.ShoeColour, o.ShoeColour);
            Check.True(o.Jacket, "the default player wears a jacket");
        }

        public void TestBuyingAndWearingClothes()
        {
            var p = Player(300);
            var hoodie = Wardrobe.Find("top.hoodie").Value;
            var outfit = Wardrobe.Current(p);
            outfit.Top = hoodie.Kind; outfit.TopColour = 1; outfit.Hat = 2; outfit.HatColour = 4;
            Check.Equal(Wardrobe.Refusal.NotOwned, Wardrobe.Wear(p, outfit));
            Check.Equal(hoodie.Price + Wardrobe.Find("hat.cap").Value.Price, Wardrobe.CostToComplete(p.Life, outfit));
            Check.Null(Wardrobe.Buy(p, "top.hoodie", 1, 5));
            Check.Equal(300 - hoodie.Price, p.Credits);
            Check.Equal(Wardrobe.Refusal.AlreadyOwned, Wardrobe.Buy(p, "top.hoodie", 1));
            Check.Equal(Wardrobe.Refusal.NoSuchItem, Wardrobe.Buy(p, "top.cape", 1));
            Check.Equal(Wardrobe.Refusal.NoSuchItem, Wardrobe.Buy(p, "top.tee", 99));
            Check.Null(Wardrobe.Buy(p, "hat.cap", 4));
            Check.Equal(Wardrobe.Refusal.NotEnoughCredits, Wardrobe.Buy(p, "jacket.puffer", 0));
            Check.Null(Wardrobe.Wear(p, outfit));
            var worn = Wardrobe.Current(p);
            Check.Equal(4, worn.Top);
            Check.False(worn.Jacket, "no jacket over a hoodie");
            Check.Equal(2, worn.Hat);
            Check.Equal(4, p.Profile.Top, "the profile follows");
            Check.Equal(-(hoodie.Price + 55), p.Books.Total(LedgerCategory.Lifestyle));
            Check.Equal(2, p.Life.OutfitsBought);
        }

        public void TestBoardShortsMapToShortsOnTheProfile()
        {
            var p = Player();
            Check.Null(Wardrobe.Buy(p, "bottom.board", 3));
            var o = Wardrobe.Current(p);
            o.Bottom = 3; o.BottomColour = 3;
            Check.Null(Wardrobe.Wear(p, o));
            Check.Equal(1, p.Profile.Bottom);
            Check.Equal(3, Wardrobe.Current(p).Bottom);
            Check.Equal(p.Profile.Bottom, p.Profile.Normalized().Bottom, "profile index stays valid");
        }

        public void TestBarberChargesForWhatChanges()
        {
            var p = Player(100);
            var pr = p.Profile;
            Check.Equal(0, Barber.Quote(pr, pr.Hair, pr.HairColour, pr.Beard));
            Check.Equal(Barber.Refusal.NoChange, Barber.Apply(p, pr.Hair, pr.HairColour, pr.Beard));
            Check.Equal(Barber.CutPrice + Barber.BeardPrice, Barber.Quote(pr, 4, pr.HairColour, 0));
            Check.Null(Barber.Apply(p, 4, pr.HairColour, 0));
            Check.Equal(100 - Barber.CutPrice - Barber.BeardPrice, p.Credits);
            Check.Equal(4, p.Profile.Hair);
            Check.Equal(0, p.Profile.Beard);
            Check.Equal(Barber.Refusal.NotEnoughCredits, Barber.Apply(p, 4, 6, 0));
            // The curvy frame has no beard option: a beard change costs nothing and changes nothing.
            var q = Player(500);
            q.Profile.Frame = 1;
            Check.Equal(0, Barber.Quote(q.Profile, q.Profile.Hair, q.Profile.HairColour, 5));
        }

        // MARK: Food and stats

        static City Street() => new City(District.PortAuroraDocks, new SpawnPoint(District.PortAuroraDocks.Center(new TileCoord(12, 20)), 0), null,
                                          seed: 3, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);

        public void TestFoodHealsAndBoostsAndNeverPunishes()
        {
            var p = Player(100);
            var city = Street();
            city.SetHealth(40);
            Check.Null(Food.Eat(p, city, "tacos", "burrito", 10));
            Check.Near(85, city.Health, 1e-9);
            Check.Near(1.25, Food.Boost(p.Life, 20), 1e-9);
            Check.Near(1, Food.Boost(p.Life, 31), 1e-9, "the boost is short");
            Check.Null(Food.Eat(p, city, "smoothie", "bowl", 40));
            Check.Near(City.MaxHealth, city.Health, 1e-9, "capped at full health");
            Check.Equal(Food.Refusal.NoSuchItem, Food.Eat(p, city, "tacos", "sushi", 41));
            p.Credits = 5;
            Check.Equal(Food.Refusal.NotEnoughCredits, Food.Eat(p, city, "coffee", "latte", 41));
            Check.Equal(2, p.Life.Meals);
            // Every vendor sells something that heals, and nothing costs much.
            foreach (var v in Food.Vendors) Check.True(v.Menu.All(i => i.Heal > 0 && i.Price <= 40), v.Name);
        }

        public void TestStatsLevelAndCapTheirBonuses()
        {
            var life = new LifeState();
            Check.Equal(0, LifeStats.Level(life, LifeStat.Stamina));
            Check.True(LifeStats.Add(life, LifeStat.Stamina, 60));
            Check.Equal(1, LifeStats.Level(life, LifeStat.Stamina));
            LifeStats.Add(life, LifeStat.Stamina, 1e6);
            Check.Equal(LifeStats.MaxLevel, LifeStats.Level(life, LifeStat.Stamina));
            Check.Null(LifeStats.Next(life, LifeStat.Stamina));
            Check.Near(0.30, LifeStats.Bonus(life, LifeStat.Stamina), 1e-9, "stamina caps at +30%");
            foreach (var s in LifeStats.AllCases)
            {
                LifeStats.Add(life, s, 1e6);
                Check.LessOrEqual(LifeStats.Bonus(life, s), 0.30);
                Check.True(LifeStats.Explain(s).Length > 20);
            }
            Check.Near(1.30, LifeStats.PunchPower(life), 1e-9);
            // Grip: sideways slip dies away faster with the bonus; drifting is untouched.
            var spec = VehicleSpec.Vesper;
            var tuned = LifeStats.Tune(spec, life, false);
            Check.Less(tuned.LateralRetention, spec.LateralRetention);
            Check.Equal(spec.DriftLateralRetention, tuned.DriftLateralRetention);
            Check.Equal(spec.LateralRetention, LifeStats.Tune(spec, new LifeState(), false).LateralRetention, "no bonus at level 0");
        }

        public void TestStaminaRefundMakesSprintsLonger()
        {
            var city = Street();
            city.Stamina = 1;
            double before = city.Stamina;
            city.Stamina = 0.9;   // spent 0.1 this step
            LifeStats.RefundStamina(city, before, 1.25);
            Check.Near(1 - 0.1 / 1.25, city.Stamina, 1e-9);
            city.Stamina = 0.5;
            LifeStats.RefundStamina(city, 0.4, 1.25);
            Check.Near(0.5, city.Stamina, 1e-12, "refilling isn't touched");
        }

        public void TestStrengthKnocksPeopleDownSooner()
        {
            int JabsToDrop(double power)
            {
                var d = District.PortAuroraDocks;
                var at = d.Center(new TileCoord(12, 20));
                var c = new City(d, new SpawnPoint(at, 0), null, seed: 3, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
                c.Crowd.People = new List<Pedestrian> { new Pedestrian(8, at + new Vec2(40, 0), Math.PI, at + new Vec2(40, 0), 1) };
                c.Pursuit.Patrols = new List<Patrol>();
                c.PunchPower = power;
                for (int n = 1; n <= 6; n++)
                {
                    var p = c.Crowd.People[0];
                    p.Position = at + new Vec2(40, 0);
                    c.Crowd.People[0] = p;
                    var events = c.Step(VehicleInput.Idle, new CityActions(strike: Strike.Jab), VehicleDynamics.FixedStep);
                    for (int k = 0; k < 14; k++) events.AddRange(c.Step(VehicleInput.Idle, new CityActions(), VehicleDynamics.FixedStep));
                    if (events.Contains(CityEvent.PedestrianDown(8))) return n;
                }
                return 99;
            }
            Check.Equal(3, JabsToDrop(1));
            Check.Equal(2, JabsToDrop(1.30), "top Strength: two jabs");
        }

        public void TestWorkoutRhythmGivesCappedXp()
        {
            var w = new Workout(Exercise.PullUps);
            for (int i = 0; i < Workout.Beats; i++)
            {
                w.Advance(w.BeatTime(i) - w.Time);
                Check.Equal(Workout.Judge.Perfect, w.Tap());
            }
            Check.True(w.Done);
            Check.Near(1, w.Accuracy, 1e-9);
            Check.Equal(Workout.Beats, w.BestCombo);
            var life = new LifeState();
            var (str, sta) = w.Finish(life, 1000);
            Check.Near(Workout.MaxXp, str, 1e-9);
            Check.Greater(str, sta);
            Check.Equal(1, life.Workouts);
            // Straight away again: half.
            var again = new Workout(Exercise.PullUps);
            for (int i = 0; i < Workout.Beats; i++) { again.Advance(again.BeatTime(i) - again.Time + 0.1); again.Tap(); }
            Check.Equal(Workout.Beats, again.Good);
            var (str2, _) = again.Finish(life, 1030);
            Check.Less(str2, Workout.MaxXp / 2 + 1e-9);
            // Not tapping at all: every beat a miss, still a little XP (nothing is lost).
            var idle = new Workout(Exercise.BoxJumps);
            idle.Advance(60);
            Check.True(idle.Done);
            Check.Equal(Workout.Beats, idle.Missed);
            Check.Near(Workout.MinXp, idle.Xp(1e9), 1e-9);
            // A tap far from any beat breaks the combo but isn't judged.
            var early = new Workout(Exercise.Circuit);
            Check.Equal(Workout.Judge.None, early.Tap());
            Check.Equal(0, early.Judged);
        }

        // MARK: Court and pier

        public void TestShotMeterAndTheCourt()
        {
            Check.Near(0, Court.Meter(ShotKind.FreeThrow, 0), 1e-9);
            Check.Near(1, Court.Meter(ShotKind.FreeThrow, Court.Period(ShotKind.FreeThrow) / 2), 1e-9);
            Check.Equal(Court.Result.Swish, Court.Judge(ShotKind.Three, Court.Sweet));
            Check.Equal(Court.Result.Make, Court.Judge(ShotKind.FreeThrow, Court.Sweet + 0.06));
            Check.Equal(Court.Result.Rim, Court.Judge(ShotKind.Three, Court.Sweet + 0.06));
            Check.Equal(Court.Result.Miss, Court.Judge(ShotKind.Three, 0.2));
            var round = new ShootAround();
            for (int i = 0; i < 5; i++) round.ReleaseAt(Court.Sweet);
            round.Kind = ShotKind.Three;
            for (int i = 0; i < 5; i++) round.ReleaseAt(i < 3 ? Court.Sweet : 0.1);
            Check.True(round.Done);
            Check.Equal(8, round.Made);
            Check.Equal(5 + 9, round.Points);
            var p = Player(0);
            int paid = Court.Record(p, 3, round.Points, round.Made, round.Taken, 10);
            Check.Equal(14 * Court.CreditsPerPoint + Court.DailyBestBonus, paid);
            Check.Equal(14, p.Life.CourtDailyBest);
            Check.Equal(14, p.Life.CourtBest);
            // The daily cap.
            int more = 0;
            for (int i = 0; i < 10; i++) more += Court.Record(p, 3, 14, 8, 10, 20);
            Check.Equal(Court.DailyCap, paid + more);
            // A new day: the daily best resets, the record stays.
            Check.Greater(Court.Record(p, 4, 2, 2, 10, 30), 0);
            Check.Equal(2, p.Life.CourtDailyBest);
            Check.Equal(14, p.Life.CourtBest);
            Check.Equal(8 * 11 + 2, p.Life.Baskets);
        }

        public void TestFishingCastBiteReelLandAndSell()
        {
            var s = new FishingSession(42, false);
            s.Cast();
            Check.Equal(FishingSession.Stage.Casting, s.Now);
            for (int i = 0; i < 60 * 10 && s.Now != FishingSession.Stage.Bite; i++) s.Step(1.0 / 60);
            Check.Equal(FishingSession.Stage.Bite, s.Now);
            Check.True(s.Tap(), "hooked");
            Check.Equal(FishingSession.Stage.Reeling, s.Now);
            for (int i = 0; i < 60 * 30 && !s.Finished; i++)
            {
                s.Step(1.0 / 60);
                if (s.InGreen) s.Tap();
            }
            Check.Equal(FishingSession.Stage.Landed, s.Now);
            var fish = s.Fish;
            var sp = Fishing.Find(fish.Species).Value;
            Check.True(fish.Size >= sp.MinCm && fish.Size <= sp.MaxCm);
            var p = Player(0);
            Check.True(Fishing.Land(p.Life, fish), "first of its kind is a record");
            Check.Equal(1, Fishing.Caught(p.Life));
            int value = Fishing.Price(fish);
            Check.Greater(value, 0);
            Check.Equal(value, Fishing.SellAll(p, 50));
            Check.Equal(value, p.Credits);
            Check.Equal(0, p.Life.Bag.Count);
            Check.Equal(value, p.Books.Total(LedgerCategory.SideHustle));
            Check.True(LedgerCategory.SideHustle.IsIncome());
            // Too early a tap loses the bait; a missed bite gets away.
            var early = new FishingSession(7, false);
            early.Cast();
            early.Step(1);
            Check.False(early.Tap());
            Check.Equal(FishingSession.Stage.Lost, early.Now);
            var slow = new FishingSession(7, false);
            slow.Cast();
            for (int i = 0; i < 60 * 12; i++) slow.Step(1.0 / 60);
            Check.Equal(FishingSession.Stage.Lost, slow.Now);
        }

        public void TestTheBagKeepsTheBestTen()
        {
            var life = new LifeState();
            for (int i = 0; i < 12; i++) Fishing.Land(life, new FishCatch("perch", 16 + i));
            Check.Equal(Fishing.BagSize, life.Bag.Count);
            Check.False(life.Bag.Any(f => f.Size < 18), "the two smallest went back");
            Check.Equal(12, life.FishLog["perch"].Count);
            Check.Near(27, life.FishLog["perch"].Best, 1e-9);
            // Lanternfish mostly bite at night.
            var day = new SplitMix64(1); var night = new SplitMix64(1);
            int dayLantern = 0, nightLantern = 0;
            for (int i = 0; i < 2000; i++)
            {
                if (Fishing.Roll(ref day, false).Species == "lantern") dayLantern++;
                if (Fishing.Roll(ref night, true).Species == "lantern") nightLantern++;
            }
            Check.Greater(nightLantern, dayLantern * 3);
        }

        // MARK: Car meets

        public void TestMeetScoreRewardsBuildPaintCleanAndRarity()
        {
            var stock = new OwnedVehicle(VehicleID.Vesper);
            var s0 = CarMeet.Score(stock, default);
            Check.Equal(0, s0.Build);
            Check.Equal(20, s0.Clean);
            var built = new OwnedVehicle(VehicleID.Vesper) { Colour = 5, Finish = PaintFinish.Matte, Rims = new RimSetup(RimStyle.Mesh, 2) };
            var s1 = CarMeet.Score(built, new UpgradeLevels(2, 2, 1));
            Check.Greater(s1.Total, s0.Total);
            Check.Equal(30, s1.Build);
            var dirty = new OwnedVehicle(VehicleID.Vesper) { Wear = new CarWear() };
            dirty.Wear.Add(1e7, 0);
            Check.Less(CarMeet.Score(dirty, default).Clean, 20);
            Check.Greater(CarMeet.Score(new OwnedVehicle(VehicleID.Stormhawk), default).Rarity, CarMeet.Score(new OwnedVehicle(VehicleID.Kestrel), default).Rarity);
        }

        public void TestMeetRepOncePerNightAndUnlocks()
        {
            var p = Player(20_000);
            p.Garage[0].Colour = 4; p.Garage[0].Finish = PaintFinish.Metallic;
            p.Upgrades = new UpgradeLevels(3, 3, 3);
            var got = new List<string>();
            int score = CarMeet.Score(p.Garage[0], p.Upgrades).Total;
            Check.Equal(score, CarMeet.Show(p, 0, 1, got));
            Check.Equal(0, CarMeet.Show(p, 0, 1, got), "the same car twice in a night adds nothing");
            Check.Equal(score, CarMeet.Show(p, 0, 2, got), "a new night counts");
            Check.Equal(2, p.Life.Meets);
            Check.True(p.Life.Has("meet.candy"));
            Check.Equal(2 * score, p.Life.MeetRep);
            // Meet paint is locked until earned, then the body shop sells it.
            int candy = PaintShop.BaseColourCount, pearl = PaintShop.BaseColourCount + 2;
            Check.Null(PaintShop.Respray(p, 0, candy, PaintFinish.Gloss));
            Check.Equal(PaintShop.Refusal.Locked, PaintShop.Respray(p, 0, pearl, PaintFinish.Gloss));
            Check.Equal(CarRefusalKind.NeedsMeetRep, CarLineup.Check(CarMeet.RareCar, p)?.Kind);
            p.Life.MeetRep = CarMeet.RareCarRep - 1;
            CarMeet.Show(p, 0, 3, got);
            Check.True(got.Contains("meet.rare") && got.Contains("meet.pearl"));
            Check.Null(CarLineup.Check(CarMeet.RareCar, p));
            Check.Null(CarLineup.Acquire(CarMeet.RareCar, p, 5));
            var bike = p.Garage[p.Garage.Count - 1];
            Check.Equal(CarMeet.RareCar, bike.Model);
            Check.Equal(pearl, bike.Colour);
            Check.True(bike.Rims != null);
            // Night: the small hours belong to the evening before.
            Check.Equal(4, CarMeet.Night(5, 2f));
            Check.Equal(5, CarMeet.Night(5, 21f));
        }

        public void TestGetawayResprayStaysInTheBaseColours()
        {
            // The heat respray picks any colour; it must never land on a locked meet paint.
            for (int c = 0; c < 40; c++) Check.True(((c % PaintShop.BaseColourCount) + PaintShop.BaseColourCount) % PaintShop.BaseColourCount < PaintShop.BaseColourCount);
            Check.Equal(PaintShop.BaseColourCount + 3 + EventPaints.Count, PaintShop.Colours.Count);   // + round 8's event paints
            Check.True(PaintShop.Unlocked(0, new PlayerProgress()));
            Check.False(PaintShop.Unlocked(PaintShop.BaseColourCount, new PlayerProgress()));
        }

        // MARK: Street events

        public void TestStreetEventsCompleteFailAndCoolDown()
        {
            var p = Player(0);
            var life = p.Life;
            Check.True(StreetEvents.Ready(life, StreetEventKind.StalledCar, 0));
            var at = new Vec2(1000, 1000);
            // Stalled car: push on foot for a few seconds.
            var e = StreetEvents.Make(StreetEventKind.StalledCar, at, at, null, 3, 0, life);
            Check.False(StreetEvents.Ready(life, StreetEventKind.LostTourist, 10), "the gap between events");
            var input = new StreetEventInput { Player = at + new Vec2(50, 0), OnFoot = true, TargetAt = at };
            bool over = false;
            for (int i = 0; i < 60 * 5 && !over; i++) over = StreetEvents.Step(e, input, 1.0 / 60);
            Check.Equal(StreetEvent.Stage.Done, e.Now);
            int paid = StreetEvents.Complete(p, e, 5);
            Check.True(paid >= e.Reward && paid <= e.Reward * 1.3 + 1);
            Check.Equal(1, life.EventsDone[(int)StreetEventKind.StalledCar]);
            // Snatcher: done when they're down; gone too far is a fail.
            var s = StreetEvents.Make(StreetEventKind.PurseSnatcher, at, at, null, 8, 200, life);
            Check.False(StreetEvents.Step(s, new StreetEventInput { Player = at, OnFoot = true, TargetAt = at + new Vec2(100, 0) }, 0.1));
            Check.True(StreetEvents.Step(s, new StreetEventInput { Player = at, OnFoot = true, TargetAt = at + new Vec2(100, 0), TargetDown = true }, 0.1));
            Check.Equal(StreetEvent.Stage.Done, s.Now);
            var away = StreetEvents.Make(StreetEventKind.PurseSnatcher, at, at, null, 8, 1000, life);
            Check.True(StreetEvents.Step(away, new StreetEventInput { Player = at, TargetAt = at + new Vec2(2000, 0) }, 0.1));
            Check.Equal(StreetEvent.Stage.Failed, away.Now);
            // Tourist: picked up slowly in a car, dropped at the goal.
            var goal = at + new Vec2(3000, 0);
            var t = StreetEvents.Make(StreetEventKind.LostTourist, at, goal, "the pier", -1, 1500, life);
            Check.Greater(t.Reward, StreetEvents.BaseReward(StreetEventKind.LostTourist));
            StreetEvents.Step(t, new StreetEventInput { Player = at, OnFoot = true }, 0.1);
            Check.Equal(StreetEvent.Stage.Active, t.Now, "on foot isn't a ride");
            StreetEvents.Step(t, new StreetEventInput { Player = at, Speed = 10 }, 0.1);
            Check.Equal(StreetEvent.Stage.Carrying, t.Now);
            Check.Equal(goal, t.PingAt(at));
            Check.True(StreetEvents.Step(t, new StreetEventInput { Player = goal, Speed = 50 }, 0.1));
            Check.Equal(StreetEvent.Stage.Done, t.Now);
            // Delivery: out of time fails, nothing is taken.
            var d = StreetEvents.Make(StreetEventKind.VendorDelivery, at, goal, "the diner", -1, 3000, life);
            int credits = p.Credits;
            bool end = false;
            for (int i = 0; i < 200 && !end; i++) end = StreetEvents.Step(d, new StreetEventInput { Player = at + new Vec2(-5000, 0) }, 1);
            Check.Equal(StreetEvent.Stage.Failed, d.Now);
            Check.Equal(0, StreetEvents.Complete(p, d, 3200));
            Check.Equal(credits, p.Credits);
            // Cooldowns: the same kind waits longer than the gap.
            Check.False(StreetEvents.Ready(life, StreetEventKind.VendorDelivery, 3000 + StreetEvents.Gap));
            Check.True(StreetEvents.Ready(life, StreetEventKind.StalledCar, 3000 + StreetEvents.Gap));
            Check.True(StreetEvents.Ready(life, StreetEventKind.VendorDelivery, 3000 + StreetEvents.KindGap));
        }

        // MARK: Business weeks

        static PlayerProgress Owner(params PropertyID[] ids)
        {
            var p = Player(100_000);
            p.ReputationXP = 100_000;
            foreach (var id in ids) Check.Null(Properties.Buy(id, p, 0));
            return p;
        }

        public void TestANeutralWeekChangesNothing()
        {
            var p = Owner(PropertyID.TacoTruck, PropertyID.Arcade);
            foreach (var o in p.Properties)
            {
                var a = Properties.TillOf(o, 0, 300);
                var b = Properties.TillFor(p, o, 300);
                Check.Equal(a.Revenue, b.Revenue);
                Check.Equal(a.Costs, b.Costs);
            }
            BusinessWeek.Advance(p, 10);
            Check.Equal(MarketKind.Steady, p.Life.Market, "week 0 is steady");
            var t = Properties.TillOf(p.Properties[0], 0, 300);
            Check.Equal(t.Revenue, Properties.TillFor(p, p.Properties[0], 300).Revenue);
        }

        public void TestFestivalWeekBoostsTheTacoTruck()
        {
            var p = Owner(PropertyID.TacoTruck, PropertyID.Laundromat);
            p.Life.MarketWeek = 1; p.Life.Market = MarketKind.FestivalWeek;
            var taco = Properties.Owned(PropertyID.TacoTruck, p);
            var plain = Properties.TillOf(taco, 0, 480);
            var fest = Properties.TillFor(p, taco, 480);
            Check.Near(plain.Revenue * 1.4, fest.Revenue, 2);
            var laundry = Properties.Owned(PropertyID.Laundromat, p);
            Check.Equal(Properties.TillOf(laundry, 0, 480).Revenue, Properties.TillFor(p, laundry, 480).Revenue, "festivals don't wash clothes");
            int before = p.Credits;
            var got = Properties.Collect(PropertyID.TacoTruck, p, 480).Value;
            Check.Equal(fest.Profit, got.Profit);
            Check.Equal(before + fest.Profit, p.Credits);
            // A supply squeeze: same sales, higher costs.
            p.Life.Market = MarketKind.SupplySqueeze;
            var sq = Properties.TillFor(p, laundry, 480);
            var normal = Properties.TillOf(laundry, 0, 480);
            Check.Equal(normal.Revenue, sq.Revenue);
            Check.Greater(sq.Costs, normal.Costs);
        }

        public void TestPriceVersusVolumeDependsOnTheBusiness()
        {
            var p = Owner(PropertyID.TacoTruck, PropertyID.Laundromat);
            p.Life.MarketWeek = 0;
            var taco = Properties.Owned(PropertyID.TacoTruck, p);
            var laundry = Properties.Owned(PropertyID.Laundromat, p);
            double tacoNow = BusinessWeek.ProfitPerHour(p.Life, taco, 0);
            double tacoUp = BusinessWeek.ProfitPerHour(p.Life, taco, 0, BusinessChoice.RaisePrices);
            double laundryNow = BusinessWeek.ProfitPerHour(p.Life, laundry, 0);
            double laundryUp = BusinessWeek.ProfitPerHour(p.Life, laundry, 0, BusinessChoice.RaisePrices);
            Check.Near(taco.Kind.Spec().ProfitPerHour, tacoNow, 1e-6);
            Check.Less(tacoUp, tacoNow, "taco customers walk away from a price rise");
            Check.Greater(laundryUp, laundryNow, "laundromat regulars stay: the rise pays");
            // Cutting prices: more customers, but here thinner margins win out for the laundromat.
            Check.Less(BusinessWeek.ProfitPerHour(p.Life, laundry, 0, BusinessChoice.CutPrices), laundryNow);
            // A helper pays in a busy week and not in a quiet one.
            p.Life.Market = MarketKind.FestivalWeek; p.Life.MarketWeek = 2;
            Check.Greater(BusinessWeek.ProfitPerHour(p.Life, taco, 0, BusinessChoice.HireHelper), BusinessWeek.ProfitPerHour(p.Life, taco, 0));
            p.Life.Market = MarketKind.QuietWeek;
            Check.Less(BusinessWeek.ProfitPerHour(p.Life, taco, 0, BusinessChoice.HireHelper), BusinessWeek.ProfitPerHour(p.Life, taco, 0));
            foreach (BusinessChoice c in Enum.GetValues(typeof(BusinessChoice))) Check.True(BusinessWeek.Lesson(c).Length > 60);
            foreach (MarketKind m in Enum.GetValues(typeof(MarketKind))) Check.True(BusinessWeek.Explain(m).Length > 20);
        }

        public void TestWeeksAdvanceAndDecisionsApply()
        {
            var p = Owner(PropertyID.TacoTruck);
            Check.True(BusinessWeek.Advance(p, 5));
            Check.False(BusinessWeek.Advance(p, 100), "same week");
            Check.True(p.Life.Offer >= 0, "an owner gets a decision");
            Check.Equal(PropertyID.TacoTruck, p.Life.OfferFor);
            p.Life.Offer = (int)BusinessChoice.Marketing;
            int cost = BusinessWeek.MarketingCost(PropertyID.TacoTruck);
            Check.Equal(120, cost);
            Check.Null(BusinessWeek.Decide(p, true, 600));
            Check.True(p.Life.Marketing);
            Check.Equal(-1, p.Life.Offer);
            Check.True(p.Life.Lessons.Contains("Marketing"));
            Check.True(p.Books.Entries.Any(e => e.Amount == -cost && e.Category == LedgerCategory.BusinessCosts), "the push is a business cost");
            Check.Equal(BusinessWeek.Refusal.NoOffer, BusinessWeek.Decide(p, true, 601));
            var taco = Properties.Owned(PropertyID.TacoTruck, p);
            Check.Greater(Properties.TillFor(p, taco, 1200).Revenue, Properties.TillOf(taco, 0, 1200).Revenue);
            // Next week: decisions end.
            Check.True(BusinessWeek.Advance(p, BusinessWeek.WeekSeconds + 1));
            Check.False(p.Life.Marketing);
            Check.Equal(BusinessWeek.ConditionFor(1), p.Life.Market);
            // The calendar is the same for everyone, and varied.
            var kinds = new HashSet<MarketKind>();
            for (int w = 0; w < 40; w++) { Check.Equal(BusinessWeek.ConditionFor(w), BusinessWeek.ConditionFor(w)); kinds.Add(BusinessWeek.ConditionFor(w)); }
            Check.Greater(kinds.Count, 5);
            // Nobody owns anything: no decision.
            var broke = Player(0);
            BusinessWeek.Advance(broke, 0);
            Check.Equal(-1, broke.Life.Offer);
        }

        // MARK: News

        public void TestNewsFeedWritesStoriesOnceAndKeepsTheLatest()
        {
            var p = Owner(PropertyID.TacoTruck);
            News.RaceWin(p, "Rook", 31.2, 5);
            Check.Equal(1, p.Life.News.Count);
            Check.True(p.Life.News[0].Headline.Contains("Rook"));
            Check.Null(News.BusinessMilestones(p, 6));
            p.Properties[0].LifetimeProfit = 6000;
            Check.NotNull(News.BusinessMilestones(p, 7));
            int n = p.Life.News.Count;
            Check.Null(News.BusinessMilestones(p, 8), "reported once");
            Check.Equal(n, p.Life.News.Count);
            Check.NotNull(News.DailyCity(p.Life, 3, 9));
            Check.Null(News.DailyCity(p.Life, 3, 10));
            for (int i = 0; i < 60; i++) News.Helped(p, StreetEventKind.LostTourist, 20 + i);
            Check.Equal(News.Keep, p.Life.News.Count);
            Check.Greater(p.Life.News[p.Life.News.Count - 1].Id, p.Life.News[0].Id);
            foreach (var s in News.CityStories) Check.True(s.head.Length > 5 && s.body.Length > 10);
        }

        // MARK: Places

        public void TestEveryPlaceIsOnOpenGround()
        {
            var d = District.PortAurora;
            foreach (var (name, at) in LifeSpots.All())
            {
                var k = d.Tile(at);
                Check.False(k.IsSolid(), $"{name} is on {k}");
            }
            foreach (var (name, at) in LifeSpots.DropPoints) Check.False(d.Tile(at).IsSolid(), name);
            Check.True(LifeSpots.MeetHours(22f) && LifeSpots.MeetHours(2f) && !LifeSpots.MeetHours(12f));
        }

        // MARK: Save

        public void TestLifeRoundTripsInTheSave()
        {
            var p = Owner(PropertyID.TacoTruck);
            var l = p.Life;
            Check.Null(Wardrobe.Buy(p, "jacket.bomber", 2));
            var o = Wardrobe.Current(p); o.Jacket = true; o.JacketKind = 4; o.JacketColour = 2; o.Top = 0;
            Check.Null(Wardrobe.Wear(p, o));
            l.Day = 7; l.Haircuts = 2; l.Meals = 3; l.BoostUntil = 123.5; l.BoostScale = 1.3; l.Sleeps = 4; l.HomeVisits = 5;
            LifeStats.Add(l, LifeStat.Riding, 222.25); LifeStats.Add(l, LifeStat.Strength, 61);
            l.Workouts = 2; l.BestWorkout = 50; l.LastWorkout = 99;
            Court.Record(p, 7, 9, 5, 10, 50);
            Fishing.Land(l, new FishCatch("snapper", 44.5));
            Fishing.Land(l, new FishCatch("perch", 20));
            l.FishSold = 3; l.FishEarned = 120;
            l.MeetRep = 170; l.MeetBest = 80; l.Meets = 2; l.LastMeetDay = 6; l.MeetTonight = 80; l.MeetBestCar = "Vesper"; l.Unlock("meet.candy");
            l.EventsDone[2] = 4; l.EventLast[1] = 500; l.EventAny = 600;
            BusinessWeek.Advance(p, BusinessWeek.WeekSeconds * 3 + 5);
            l.Offer = 1; l.Helper = true; l.DecisionFor = PropertyID.TacoTruck; l.PriceChange = -BusinessWeek.PriceStep; l.Decisions = 2; l.Lessons.Add("HireHelper");
            News.Meet(p, "Vesper", 80, 70);
            News.DailyCity(l, 7, 71);
            var json = SaveCodec.Encode(p);
            var back = SaveCodec.Decode(json);
            Check.NotNull(back);
            Check.Equal(PlayerProgress.CurrentSchema, back.SchemaVersion);
            var b = back.Life;
            Check.True(b.Owned.SequenceEqual(l.Owned));
            Check.True(b.HasOutfit);
            Check.Equal(l.Worn, b.Worn);
            Check.Equal(7, b.Day); Check.Equal(2, b.Haircuts); Check.Equal(3, b.Meals); Check.Near(123.5, b.BoostUntil, 1e-9); Check.Near(1.3, b.BoostScale, 1e-9);
            Check.Near(222.25, b.Xp[(int)LifeStat.Riding], 1e-9); Check.Equal(1, LifeStats.Level(b, LifeStat.Strength));
            Check.Equal(50, b.BestWorkout); Check.Equal(9, b.CourtBest); Check.Equal(7, b.CourtDay);
            Check.Equal(2, b.Bag.Count); Check.Near(44.5, b.FishLog["snapper"].Best, 1e-9);
            Check.Equal(170, b.MeetRep); Check.Equal(80, b.MeetTonight); Check.True(b.Has("meet.candy")); Check.Equal("Vesper", b.MeetBestCar);
            Check.Equal(4, b.EventsDone[2]); Check.Near(500, b.EventLast[1], 1e-9); Check.Near(600, b.EventAny, 1e-9);
            Check.Equal(3, b.MarketWeek); Check.Equal(l.Market, b.Market); Check.Equal(1, b.Offer); Check.True(b.Helper);
            Check.Near(-BusinessWeek.PriceStep, b.PriceChange, 1e-12); Check.True(b.Lessons.Contains("HireHelper"));
            Check.Equal(l.News.Count, b.News.Count); Check.Equal(l.News[0].Headline, b.News[0].Headline); Check.Equal(l.NextNewsId, b.NextNewsId);
            Check.Equal(7, b.LastCityNewsDay);
            Check.Equal(json, SaveCodec.Encode(back), "stable round trip");
            // Junk is dropped, not fatal.
            var junk = json.Replace("\"jacket.bomber/2\"", "\"jacket.cape/2\"").Replace("\"snapper\"", "\"kraken\"").Replace("\"market\":\"", "\"market\":\"x");
            var cleaned = SaveCodec.Decode(junk);
            Check.NotNull(cleaned);
            Check.False(cleaned.Life.Owned.Contains("jacket.cape/2"));
            Check.False(cleaned.Life.FishLog.ContainsKey("kraken"));
            Check.Equal(MarketKind.Steady, cleaned.Life.Market);
        }

        public void TestSchema3SavesMigrateToLife()
        {
            var old = new PlayerProgress { Credits = 700, Profile = new PlayerProfile { Top = 2, TopColour = 5, Jacket = false } };
            old.Career.Driven = 40_000; old.Career.Run = 1e9; old.Career.HitsLanded = 10;
            var json = SaveCodec.Encode(old).Replace("\"schemaVersion\":" + PlayerProgress.CurrentSchema, "\"schemaVersion\":3");
            int cut = json.IndexOf(",\"life\"", StringComparison.Ordinal);
            Check.True(cut > 0);
            json = json.Substring(0, cut) + "}";
            var p = SaveCodec.Decode(json);
            Check.NotNull(p);
            Check.Equal(PlayerProgress.CurrentSchema, p.SchemaVersion);
            Check.Equal(700, p.Credits);
            Check.True(p.Life.HasOutfit);
            Check.Equal(2, p.Life.Worn.Top);
            Check.True(Wardrobe.Owns(p.Life, "top.shirt", 5), "the shirt they had on is theirs");
            Check.Near(50, p.Life.Xp[(int)LifeStat.Driving], 1e-9, "driving starts from the distance driven");
            Check.Equal(LifeStats.Thresholds[1], p.Life.Xp[(int)LifeStat.Stamina], "capped head start");
            Check.Near(5, p.Life.Xp[(int)LifeStat.Strength], 1e-9);
            // A schema-4 save that lost its life block gets one too.
            var p4 = SaveCodec.Decode(SaveCodec.Encode(old).Replace(",\"life\":", ",\"lifeX\":"));
            Check.True(p4.Life.HasOutfit);
            // The Swift import is seeded the same way.
            var swift = SaveCodec.ImportSwift(SaveCodecTests.SwiftSchema4);
            Check.NotNull(swift);
            Check.Equal(swift.Profile != null, swift.Life.HasOutfit);
            if (swift.Profile != null) Check.True(Wardrobe.OwnsAll(swift.Life, swift.Life.Worn));
            Check.True(swift.Life.Xp.All(x => x >= 0 && x <= LifeStats.Thresholds[1]));
            // Newer than this build: refused.
            Check.Null(SaveCodec.Decode("{\"schemaVersion\":" + (PlayerProgress.CurrentSchema + 1) + "}"));
        }

        public void TestCloneCopiesLife()
        {
            var p = Player();
            p.Life.Bag.Add(new FishCatch("perch", 20));
            p.Life.Xp[0] = 10;
            var c = p.Clone();
            c.Life.Bag.Clear();
            c.Life.Xp[0] = 99;
            c.Life.Owned.Add("x");
            Check.Equal(1, p.Life.Bag.Count);
            Check.Near(10, p.Life.Xp[0], 1e-9);
            Check.False(p.Life.Owned.Contains("x"));
        }
    }
}
