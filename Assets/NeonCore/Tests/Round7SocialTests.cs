using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 7 phases 25-29: friendships and their perks, the dog (adoption, the follow brain), photo
    /// decorations, daily and weekly challenges with the gentle streak, the new trophies and the "social" save block.</summary>
    public class Round7SocialTests
    {
        static PlayerProgress Player(int credits = 5000) => new PlayerProgress { Credits = credits, Profile = new PlayerProfile() };

        // MARK: Friends

        public void TestFriendsMatchTheContacts()
        {
            Check.Equal(5, Friends.All.Count);
            Check.Equal(ChapterTwo.Contact, Friends.Of(FriendID.Juno).Name);
            Check.Equal("Tavi Brandt", Friends.Of(FriendID.Tavi).Name);
            Check.Equal("Benny", Friends.Of(FriendID.Benny).First);
            for (int i = 0; i < Friends.All.Count; i++) Check.Equal((FriendID)i, Friends.All[i].Id);
            // Every activity can be done with someone at some hour, and each friend is free at some point every day.
            foreach (var k in Friends.Kinds)
            {
                bool any = false;
                for (float h = 0; h < 24; h += 0.5f) foreach (var f in Friends.Ids) if (Friends.KindOpen(k, h) && Friends.FreeAt(f, h)) any = true;
                Check.True(any, $"nobody can do {k}");
            }
            foreach (var f in Friends.Ids)
            {
                int free = 0;
                for (float h = 0; h < 24; h += 1) if (Friends.FreeAt(f, h)) free++;
                Check.InRange(free, 6, 18, $"{f} free hours");
            }
        }

        public void TestLevelsAndThresholds()
        {
            Check.Equal(0, Friends.Level(0));
            Check.Equal(0, Friends.Level(Friends.Thresholds[0] - 1));
            Check.Equal(1, Friends.Level(Friends.Thresholds[0]));
            Check.Equal(Friends.MaxLevel, Friends.Level(99999));
            for (int i = 1; i < Friends.Thresholds.Length; i++) Check.Greater(Friends.Thresholds[i], Friends.Thresholds[i - 1]);
            var s = new SocialState();
            Check.Equal((0, Friends.Thresholds[0]), Friends.Next(s, FriendID.Rook).Value);
            s.FriendXp[(int)FriendID.Rook] = 99999;
            Check.Null(Friends.Next(s, FriendID.Rook));
        }

        public void TestInviteRules()
        {
            var p = Player();
            var s = SocialState.Of(p);
            Check.Equal(Friends.Refusal.NoProfile, Friends.CanInvite(s, new PlayerProgress(), FriendID.Juno, HangoutKind.Diner, 12));
            // Juno works the night window: free at noon, busy at 11 pm.
            Check.Null(Friends.CanInvite(s, p, FriendID.Juno, HangoutKind.Diner, 12));
            Check.Equal(Friends.Refusal.Busy, Friends.CanInvite(s, p, FriendID.Juno, HangoutKind.Diner, 23));
            Check.True(Friends.Reply(FriendID.Juno, HangoutKind.Diner, Friends.Refusal.Busy).Contains("free from"), "a busy reply says when they're free");
            // The car meet only runs at night; Rook and Tavi are free then (wrapping past midnight).
            Check.Equal(Friends.Refusal.WrongTime, Friends.CanInvite(s, p, FriendID.Tavi, HangoutKind.CarMeet, 18));
            Check.Null(Friends.CanInvite(s, p, FriendID.Tavi, HangoutKind.CarMeet, 21));
            Check.Null(Friends.CanInvite(s, p, FriendID.Rook, HangoutKind.CarMeet, 1.5f));
            // One hangout at a time.
            Check.Null(Friends.Invite(s, p, FriendID.Rook, HangoutKind.Hoops, 16, 10));
            Check.NotNull(s.Active);
            Check.Equal(Hangout.Stage.Coming, s.Active.Now);
            Check.Equal(Friends.Refusal.AlreadyOut, Friends.CanInvite(s, p, FriendID.Benny, HangoutKind.Fishing, 16));
            Friends.Cancel(s);
            Check.Null(s.Active);
            Check.Equal(1, s.Invites);
        }

        public void TestHangoutsGrowFriendshipWithLessForRepeats()
        {
            var p = Player();
            var s = SocialState.Of(p);
            Check.Null(Friends.Invite(s, p, FriendID.Rook, HangoutKind.Hoops, 16, 0));
            var r = Friends.Finish(s, p, 1.0, 100, 50).Value;
            // Hoops is Rook's favourite: base + favourite + full quality.
            Check.Equal(Friends.HangoutXp + Friends.FavouriteBonus + Friends.QualityXp, r.Xp);
            Check.Equal(r.Xp, s.FriendXp[(int)FriendID.Rook]);
            Check.Equal(1, r.LevelAfter);
            Check.True(r.LevelledUp);
            Check.Null(s.Active);
            Check.Equal(1, s.Hangouts[(int)FriendID.Rook]);
            Check.Equal(1, s.KindsDone[(int)HangoutKind.Hoops]);
            // Again the same day: a fraction.
            Friends.Invite(s, p, FriendID.Rook, HangoutKind.Gym, 16, 0);
            var again = Friends.Finish(s, p, 0, 100, 60).Value;
            Check.Equal((int)Math.Round(Friends.HangoutXp * Friends.RepeatScale, MidpointRounding.AwayFromZero), again.Xp);
            // The next day: full points again. Quality is clamped.
            Friends.Invite(s, p, FriendID.Rook, HangoutKind.Gym, 16, 0);
            Check.Equal(Friends.HangoutXp + Friends.QualityXp, Friends.Finish(s, p, 7, 101, 70).Value.Xp);
            Check.Null(Friends.Finish(s, p, 1, 101, 80), "nothing to finish");
            Check.Equal(3, Friends.TotalHangouts(s));
        }

        public void TestPerksUnlockWithLevels()
        {
            var p = Player();
            var s = SocialState.Of(p);
            Check.Equal(0.0, Friends.RepairDiscount(s));
            Check.Equal(0, Friends.RepairRebate(s, 1000));
            Check.False(Friends.RaceIntel(s));
            Check.Equal(0.0, Friends.JobBonus(s));
            Check.False(Friends.FreeMealReady(s, 5));
            s.FriendXp[(int)FriendID.Tavi] = Friends.Thresholds[2];   // level 3
            Check.Equal(120, Friends.RepairRebate(s, 1000));
            s.FriendXp[(int)FriendID.Juno] = Friends.Thresholds[1];   // level 2
            Check.Equal(50, Friends.JobTip(s, 1000));
            s.FriendXp[(int)FriendID.Rook] = Friends.Thresholds[0];
            Check.True(Friends.RaceIntel(s));
            Check.NotNull(Friends.Intel(0));
            Check.Equal(0.0, Friends.RaceBonus(s));
            s.FriendXp[(int)FriendID.Rook] = Friends.Thresholds[4];
            Check.Equal(0.25, Friends.RaceBonus(s));
            s.FriendXp[(int)FriendID.Benny] = Friends.Thresholds[0];
            Check.True(Friends.FreeMealReady(s, 5));
            Friends.UseFreeMeal(s, 5);
            Check.False(Friends.FreeMealReady(s, 5), "one free meal a day");
            Check.True(Friends.FreeMealReady(s, 6));
            Check.False(Friends.FreeDiner(s));
            foreach (var f in Friends.Ids) Check.True(Friends.Perks(f).Count > 0, $"{f} has perks");
        }

        public void TestMarisolsBoostIsPaidOnceADay()
        {
            var p = Player(0);
            var s = SocialState.Of(p);
            Check.Equal(0, Friends.BusinessBoost(s, 4000, 1), "needs level 2");
            s.FriendXp[(int)FriendID.Marisol] = Friends.Thresholds[1];
            Check.Equal(400, Friends.BusinessBoost(s, 4000, 1));
            Check.Equal(600, Friends.BusinessBoost(s, 90000, 1), "capped");
            Check.Equal(0, Friends.BusinessBoost(s, 0, 1), "no business, no boost");
            Friends.Invite(s, p, FriendID.Marisol, HangoutKind.Gym, 12, 0);
            var r = Friends.Finish(s, p, 0.5, 1, 10, waiting: 4000).Value;
            Check.Equal(400, r.Paid);
            Check.Equal(400, p.Credits);
            Check.Equal(400, p.Books.Total(LedgerCategory.Bonuses));
            Friends.Invite(s, p, FriendID.Marisol, HangoutKind.Gym, 12, 0);
            Check.Equal(0, Friends.Finish(s, p, 0.5, 1, 20, waiting: 4000).Value.Paid, "once a day");
            Check.False(string.IsNullOrEmpty(Friends.Tip(s)));
        }

        public void TestHangoutPlacesAreWalkable()
        {
            var d = District.PortAurora;
            foreach (var k in Friends.Kinds)
            {
                var at = Friends.Spot(k);
                Check.True(at.X > 0 && at.Y > 0 && at.X < d.Cols * d.TileSize && at.Y < d.Rows * d.TileSize, $"{k} on the map");
            }
            foreach (var at in new[] { SocialSpots.Diner, SocialSpots.Shelter })
            {
                var t = d.Tile(at);
                Check.True(t == TileKind.Sidewalk || t == TileKind.Plaza, $"walkable ({t})");
            }
            Check.Less((SocialSpots.Diner - d.Zones[ZoneID.SatelliteDiner].Rect.Center).Length, 8 * d.TileSize, "the diner spot is at the diner");
            // The shelter isn't on top of another place's door.
            foreach (var (name, at) in LifeSpots.All()) Check.Greater((SocialSpots.Shelter - at).Length, LifeSpots.UseRadius, $"shelter clear of {name}");
        }

        // MARK: The dog

        public void TestAdoption()
        {
            var p = Player(100);
            var s = SocialState.Of(p);
            Check.Equal(Pets.Refusal.NotEnoughCredits, Pets.Adopt(s, p, DogBreed.PierPup, DogCoat.Cocoa, "Waffles", 0));
            p.Credits = 500;
            Check.Equal(Pets.Refusal.BadName, Pets.Adopt(s, p, DogBreed.PierPup, DogCoat.Cocoa, "   ", 0));
            Check.Equal(Pets.Refusal.BadName, Pets.Adopt(s, p, DogBreed.PierPup, DogCoat.Cocoa, "Sir Waffles The Third", 0));
            Check.Equal(Pets.Refusal.BadName, Pets.Adopt(s, p, DogBreed.PierPup, DogCoat.Cocoa, "<b>", 0));
            Check.Null(Pets.Adopt(s, p, DogBreed.PierPup, DogCoat.Cocoa, "  Waffles  ", 3));
            Check.True(s.HasDog);
            Check.Equal("Waffles", s.DogName);
            Check.Equal(500 - Pets.AdoptionFee, p.Credits);
            Check.Equal(-Pets.AdoptionFee, p.Books.Total(LedgerCategory.Lifestyle));
            Check.Equal(Pets.Refusal.AlreadyHaveDog, Pets.Adopt(s, p, DogBreed.HillHound, DogCoat.Sandy, "Two", 0));
            Check.Equal("O'Malley", Pets.CleanName("O'Malley"));
            Check.Null(Pets.CleanName("123"), "needs a letter");
            Check.Equal(Pets.Shapes.Count, Enum.GetValues(typeof(DogBreed)).Length);
            Check.Equal(Pets.Coats.Count, Enum.GetValues(typeof(DogCoat)).Length);
            foreach (var r in Pets.Residents) Check.NotNull(Pets.CleanName(r.name));
        }

        public void TestPatsAndRidesBuildBond()
        {
            var s = new SocialState();
            Check.False(Pets.Pat(s, 1), "no dog");
            s.HasDog = true;
            int bond = s.DogBond;
            for (int i = 0; i < Pets.PatsPerDay + 5; i++) Pets.Pat(s, 1);
            Check.Equal(bond + Pets.PatsPerDay * Pets.PatBond, s.DogBond, "daily cap on bond from pats");
            Check.Equal(Pets.PatsPerDay + 5, s.DogPats, "every pat is counted");
            Check.True(Pets.Pat(s, 2), "a new day");
            Pets.Ride(s);
            Check.Equal(1, s.DogRides);
            Check.NotNull(Pets.BondTitle(s.DogBond));
        }

        public void TestTrailGivesThePointBehind()
        {
            var t = new Trail();
            t.Reset(new Vec2(0, 0));
            for (int x = 0; x <= 200; x += 2) t.Add(new Vec2(x, 0));
            var owner = new Vec2(200, 0);
            var b = t.Behind(owner, 30);
            Check.Near(170, b.X, 6.5);
            Check.Near(0, b.Y, 1e-9);
            // A corner: the follower goes round it, not across.
            var c = new Trail();
            c.Reset(new Vec2(0, 0));
            for (int x = 0; x <= 100; x += 2) c.Add(new Vec2(x, 0));
            for (int y = 0; y <= 40; y += 2) c.Add(new Vec2(100, y));
            var corner = c.Behind(new Vec2(100, 40), 60);
            Check.Near(0, corner.Y, 1e-6, "back round the corner on the first leg");
            Check.Near(80, corner.X, 6.6);
            Check.True(t.Count <= Trail.Size);
        }

        static void Walk(ref DogSim d, Trail trail, ref Vec2 owner, Vec2 velocity, double seconds, ref SplitMix64 rng, double dt = 1 / 60.0)
        {
            for (double t = 0; t < seconds; t += dt)
            {
                owner += velocity * dt;
                trail.Add(owner);
                DogBrain.Step(ref d, trail, owner, velocity.Length, dt, ref rng);
            }
        }

        public void TestDogFollowsSitsAndCatchesUp()
        {
            var rng = new SplitMix64(42);
            var owner = new Vec2(1000, 1000);
            var trail = new Trail();
            trail.Reset(owner);
            var d = new DogSim();
            DogBrain.Place(ref d, owner - new Vec2(20, 0), 0);
            // Walking east at 1.4 m/s for 20 s: it keeps up, a couple of metres behind.
            Walk(ref d, trail, ref owner, new Vec2(1.4 * DogBrain.PPM, 0), 20, ref rng);
            double gap = (owner - d.Position).Length;
            if (d.Mode != DogMode.Sniff) Check.InRange(gap, 0.4 * DogBrain.PPM, 3.5 * DogBrain.PPM, "walking gap");
            Check.True(d.Position.X < owner.X + 1, "behind the owner");
            Check.Greater(d.Walked, 15 * DogBrain.PPM, "it walked");
            // Standing still: it settles and sits within a few seconds.
            Walk(ref d, trail, ref owner, Vec2.Zero, 4, ref rng);
            Check.True(d.Mode == DogMode.Sit || d.Mode == DogMode.Sniff, $"sits when the owner stops (mode {d.Mode})");
            Check.Less(d.Speed, 0.5 * DogBrain.PPM);
            // Sprinting (10 m/s) for 10 s: it runs and stays close.
            Walk(ref d, trail, ref owner, new Vec2(0, 10 * DogBrain.PPM), 10, ref rng);
            Check.Equal(DogMode.Follow, d.Mode);
            Check.Less((owner - d.Position).Length, 6 * DogBrain.PPM, "keeps up with a sprint");
            Check.Greater(d.Speed, 7 * DogBrain.PPM, "running");
            // Left far behind (a teleport): it's put back at the owner's side.
            owner += new Vec2(5000, 0);
            trail.Reset(owner);
            DogBrain.Step(ref d, trail, owner, 0, 1 / 60.0, ref rng);
            Check.Less((owner - d.Position).Length, 3 * DogBrain.PPM, "back beside the owner");
        }

        public void TestDogSniffsNowAndThenAndStopsForPats()
        {
            var rng = new SplitMix64(7);
            var owner = new Vec2(500, 500);
            var trail = new Trail();
            trail.Reset(owner);
            var d = new DogSim();
            DogBrain.Place(ref d, owner - new Vec2(18, 0), 0);
            bool sniffed = false;
            for (int i = 0; i < 60 * 90 && !sniffed; i++)
            {
                // A slow stroll with pauses.
                var v = (i / 300) % 2 == 0 ? new Vec2(0.8 * DogBrain.PPM, 0) : Vec2.Zero;
                owner += v * (1 / 60.0);
                trail.Add(owner);
                DogBrain.Step(ref d, trail, owner, v.Length, 1 / 60.0, ref rng);
                sniffed |= d.Mode == DogMode.Sniff;
            }
            Check.True(sniffed, "it stops to sniff on a slow walk");
            DogBrain.StartPat(ref d, owner);
            Check.Equal(DogMode.Petted, d.Mode);
            for (int i = 0; i < 60; i++) DogBrain.Step(ref d, trail, owner, 0, 1 / 60.0, ref rng);
            Check.Equal(DogMode.Petted, d.Mode);
            for (int i = 0; i < 120; i++) DogBrain.Step(ref d, trail, owner, 0, 1 / 60.0, ref rng);
            Check.Equal(DogMode.Sit, d.Mode, "sits after the pat");
            // In the car and at home it doesn't wander.
            DogBrain.Board(ref d);
            var at = d.Position;
            DogBrain.Step(ref d, trail, owner + new Vec2(900, 0), 50, 1, ref rng);
            Check.Equal(at, d.Position);
            DogBrain.Alight(ref d, owner, 0);
            Check.Equal(DogMode.Sit, d.Mode);
            DogBrain.StayHome(ref d, new Vec2(10, 10));
            DogBrain.Step(ref d, trail, owner, 50, 1, ref rng);
            Check.Equal(new Vec2(10, 10), d.Position);
        }

        public void TestFriendWalksBesideTheOwner()
        {
            var trail = new Trail();
            var owner = new Vec2(0, 0);
            trail.Reset(owner);
            var w = new WalkerSim { Position = new Vec2(-300, 0) };
            double heading = 0;
            for (int i = 0; i < 60 * 30; i++)
            {
                owner += new Vec2(1.4 * Walker.PPM / 60.0, 0);
                trail.Add(owner);
                Walker.Step(ref w, Walker.Beside(trail, owner, heading), 1.4 * Walker.PPM, 1 / 60.0);
            }
            Check.Less((w.Position - owner).Length, 3.2 * Walker.PPM, "caught up and walking alongside");
            Check.Less(w.Position.Y, 0, "on the right of an eastbound owner");
        }

        // MARK: Photo decorations

        public void TestPhotoLayout()
        {
            var l = new PhotoLayout();
            Check.False(l.IsDecorated);
            var star = l.Add(DecorKind.Sticker, 0);
            var label = l.Add(DecorKind.Label, 7);
            Check.NotNull(star);
            Check.True(l.IsDecorated);
            Check.NotEqual(star.X, label.X);
            l.Move(star, 2, -1);
            Check.Equal(1 - PhotoLayout.Edge, star.X);
            Check.Equal(PhotoLayout.Edge, star.Y);
            l.Resize(star, 10);
            Check.Equal(PhotoLayout.MaxScale, star.Scale);
            l.Turn(star, -90);
            Check.Equal(-PhotoLayout.MaxTurn, star.Rotation);
            l.Recolour(star, -1);
            Check.Equal(PhotoDecor.Colours.Length - 1, star.Colour);
            Check.Null(l.Add(DecorKind.Sticker, 99));
            while (l.Items.Count < PhotoLayout.MaxItems) Check.NotNull(l.Add(DecorKind.Sticker, 1));
            Check.Null(l.Add(DecorKind.Sticker, 1), "full");
            Check.True(ReferenceEquals(l.HitTest(l.Items[l.Items.Count - 1].X, l.Items[l.Items.Count - 1].Y), l.Items[l.Items.Count - 1]), "the top item is hit");
            Check.True(l.Remove(star));
            l.SetFrame(-1);
            Check.Equal(PhotoDecor.Frames.Length - 1, l.Frame);
            l.Clear();
            Check.False(l.IsDecorated);
            Check.Equal("ACE", PhotoDecor.LabelText(7, "Ace", null));
            Check.Equal("PUP + ME", PhotoDecor.LabelText(8, "Ace", null));
            Check.Equal("MOCHI + ME", PhotoDecor.LabelText(8, "Ace", "Mochi"));
        }

        // MARK: Challenges

        public void TestBoardDrawsThreeDifferentDailiesAndAWeekly()
        {
            var p = Player();
            var s = SocialState.Of(p);
            var b = s.Board;
            Check.True(Challenges.Refresh(b, p, s, 20000));
            Check.False(Challenges.Refresh(b, p, s, 20000), "same day, same board");
            var metrics = new HashSet<ChallengeMetric>();
            foreach (var slot in b.Daily)
            {
                Check.True(slot.Def >= 0 && !Challenges.All[slot.Def].Weekly);
                Check.True(metrics.Add(Challenges.All[slot.Def].Metric), "three different kinds");
                Check.True(Challenges.IsOpen(Challenges.All[slot.Def], p, s), "only open challenges");
                Check.False(slot.Done);
            }
            Check.True(b.Weekly.Def >= 0 && Challenges.All[b.Weekly.Def].Weekly);
            // Deterministic per day; changes from day to day.
            var again = new ChallengeBoard();
            Challenges.Refresh(again, p, s, 20000);
            Check.Equal(b.Daily[0].Def, again.Daily[0].Def);
            bool differs = false;
            for (int day = 20001; day < 20008 && !differs; day++)
            {
                var other = new ChallengeBoard();
                Challenges.Refresh(other, p, s, day);
                differs = other.Daily[0].Def != b.Daily[0].Def || other.Daily[1].Def != b.Daily[1].Def;
            }
            Check.True(differs, "a new day brings new challenges");
            // Locked ones never come up: no dog, no dog challenges.
            for (int day = 0; day < 200; day++)
            {
                var o = new ChallengeBoard();
                Challenges.Refresh(o, p, s, day);
                foreach (var slot in o.Daily) Check.False(Challenges.All[slot.Def].Metric == ChallengeMetric.DogPats, "dog pats without a dog");
            }
            // Weeks start on Monday (day 0 = Thursday 1 Jan 1970; day 4 = Monday 5 Jan).
            Check.Equal(Challenges.Week(4), Challenges.Week(10));
            Check.NotEqual(Challenges.Week(3), Challenges.Week(4));
        }

        static int SlotOf(ChallengeBoard b, ChallengeMetric m)
        {
            for (int i = 0; i < ChallengeBoard.DailyCount; i++) if (b.Daily[i].Def >= 0 && Challenges.All[b.Daily[i].Def].Metric == m) return i;
            return -1;
        }

        public void TestCompletingDailiesPaysAndCountsTheStreak()
        {
            var p = Player(0);
            var s = SocialState.Of(p);
            var b = s.Board;
            int day = 20000;
            Challenges.Refresh(b, p, s, day);
            // Put a known challenge in the first slot.
            int drive = Challenges.IndexOf("drive3");
            b.Daily[0] = new ChallengeSlot { Def = drive, Base = Challenges.Measure(ChallengeMetric.DriveMetres, p, s) };
            for (int i = 1; i < 3; i++) b.Daily[i] = new ChallengeSlot { Def = Challenges.IndexOf(i == 1 ? "photo1" : "jobs2"), Base = 0 };
            var news = Challenges.Check(b, p, s, day, 0);
            Check.False(news.Any);
            p.Career.Driven += 2000 * Records.PointsPerMetre;
            Check.Equal("2.0 / 3 km", Challenges.ProgressText(b.Daily[0], p, s));
            Check.False(Challenges.Check(b, p, s, day, 0).Any);
            p.Career.Driven += 1000 * Records.PointsPerMetre;
            news = Challenges.Check(b, p, s, day, 10);
            Check.Equal(1, news.Completed);
            Check.Equal(drive, news.LastDef);
            Check.True(news.StreakGrew);
            Check.True(b.Daily[0].Done);
            Check.Equal(Challenges.All[drive].Reward, p.Credits);
            Check.Equal(1, b.Streak);
            Check.Equal(1, b.DailiesDone);
            Check.False(Challenges.Check(b, p, s, day, 0).Any, "paid once");
            // Finish the other two: the all-three bonus.
            p.Career.Photos = 1;
            p.CompletedJobs = 2;
            int before = p.Credits;
            news = Challenges.Check(b, p, s, day, 20);
            Check.True(news.AllThree);
            Check.Equal(2, news.Completed);
            Check.Equal(Challenges.All[Challenges.IndexOf("photo1")].Reward + Challenges.All[Challenges.IndexOf("jobs2")].Reward + Challenges.AllThreeBonus, p.Credits - before);
            Check.Equal(1, b.Streak, "one day, however many done");
            Check.Equal(1, b.PerfectDays);
            Check.Equal(p.Credits, p.Books.Total(LedgerCategory.Prizes));
        }

        public void TestStreakIsGentle()
        {
            var b = new ChallengeBoard();
            Check.True(Challenges.CountStreak(b, 100));
            Check.False(Challenges.CountStreak(b, 100), "a day counts once");
            Challenges.CountStreak(b, 101);
            Challenges.CountStreak(b, 102);
            Check.Equal(3, b.Streak);
            // One missed day: the banked rest day covers it.
            Check.Equal(1, b.RestDays);
            Challenges.CountStreak(b, 104);
            Check.Equal(4, b.Streak);
            Check.Equal(0, b.RestDays);
            // Away for a week with no rest days: a fresh start, nothing taken away, the best stays.
            Challenges.CountStreak(b, 112);
            Check.Equal(1, b.Streak);
            Check.Equal(4, b.BestStreak);
            Check.True(Challenges.StreakText(b, 112).Contains("best"), "kind words");
            // Seven days in a row earn a rest day back.
            for (int d = 113; d <= 118; d++) Challenges.CountStreak(b, d);
            Check.Equal(7, b.Streak);
            Check.Equal(1, b.RestDays);
            Check.Equal(7, b.BestStreak);
            // The clock going backwards doesn't break anything.
            Challenges.CountStreak(b, 50);
            Check.Equal(8, b.Streak);
        }

        public void TestStreakMilestonesPayOnce()
        {
            var p = Player(0);
            var s = SocialState.Of(p);
            var b = s.Board;
            Challenges.Refresh(b, p, s, 300);
            b.Streak = 3;
            b.LastStreakDay = 300;
            var news = Challenges.Check(b, p, s, 300, 0);
            Check.Equal(3, news.Milestone);
            Check.Equal(Challenges.MilestoneBonus[0], p.Credits);
            Check.Equal(0, Challenges.Check(b, p, s, 300, 0).Milestone);
            Check.Equal((7, Challenges.MilestoneBonus[1]), Challenges.NextMilestone(b).Value);
        }

        public void TestWeeklyChallenge()
        {
            var p = Player(0);
            var s = SocialState.Of(p);
            var b = s.Board;
            Challenges.Refresh(b, p, s, 400);
            b.Weekly = new ChallengeSlot { Def = Challenges.IndexOf("w.hangouts5"), Base = 0 };
            s.Hangouts[0] = 3; s.Hangouts[4] = 2;
            var news = Challenges.Check(b, p, s, 400, 0);
            Check.True(b.Weekly.Done);
            Check.Equal(1, b.WeekliesDone);
            Check.Equal(Challenges.All[Challenges.IndexOf("w.hangouts5")].Reward, news.Paid);
            // A new week: a new weekly from the current totals.
            int nextWeekDay = 400 + 7;
            Challenges.Check(b, p, s, nextWeekDay, 0);
            Check.False(b.Weekly.Done);
            Check.Equal(Challenges.Week(nextWeekDay), b.Week);
            Check.Equal(Challenges.Measure(Challenges.All[b.Weekly.Def].Metric, p, s), b.Weekly.Base);
        }

        public void TestChallengeCheckDoesNotAllocate()
        {
            var p = Player();
            var s = SocialState.Of(p);
            p.Life.FishLog["perch"] = new FishRecord { Count = 2, Best = 20 };
            Challenges.Check(s.Board, p, s, 500, 0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) Challenges.Check(s.Board, p, s, 500, 0);
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "Check allocates");
            var trail = new Trail();
            trail.Reset(Vec2.Zero);
            var d = new DogSim();
            var rng = new SplitMix64(1);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) { trail.Add(new Vec2(i, 0)); DogBrain.Step(ref d, trail, new Vec2(i, 0), 60, 1 / 60.0, ref rng); }
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "the dog brain allocates");
        }

        // MARK: Trophies and the save

        public void TestNewTrophies()
        {
            var ids = new[] { "beachRegular", "nothingButNet", "angler", "tackleBox", "meetRegular", "goodCompany", "wholeCrew", "bestMates", "allRounder",
                              "newBestFriend", "goodDog", "roadDog", "dailyGrind", "onARoll", "bigWeek", "scrapbook", "sideMoney",
                              "rideRegular", "streetGoals", "compWinner", "houseFlipper", "firstHire", "truckCircuit", "coach" };
            Check.GreaterOrEqual(ids.Length, 12);
            Check.Equal(Achievements.All.Count, Achievements.All.Select(a => a.Id).Distinct().Count(), "trophy ids are unique");
            var p = Player(0);
            foreach (var id in ids)
            {
                var a = Achievements.Find(id);
                Check.NotNull(a, id);
                Check.False(a.IsDone(p), $"{id} done on a new save");
                Check.Greater(a.Reward, 0);
            }
            var s = SocialState.Of(p);
            Pets.Adopt(s, p, DogBreed.DockRunner, DogCoat.Sandy, "Biscuit", 0);   // no cash: refused
            Check.False(Achievements.Find("newBestFriend").IsDone(p));
            p.Credits = 500;
            Pets.Adopt(s, p, DogBreed.DockRunner, DogCoat.Sandy, "Biscuit", 0);
            Check.True(Achievements.Find("newBestFriend").IsDone(p));
            Friends.Invite(s, p, FriendID.Benny, HangoutKind.Fishing, 15, 0);
            Friends.Finish(s, p, 1, 1, 0);
            Check.True(Achievements.Find("goodCompany").IsDone(p));
            Check.Equal(1, Achievements.Find("wholeCrew").Progress(p));
            var got = Achievements.TakeUnlocked(p, new List<Achievement>());
            Check.True(got.Any(a => a.Id == "goodCompany") && got.Any(a => a.Id == "newBestFriend"));
            Check.Null(Achievements.Claim("goodCompany", p));
        }

        public void TestSocialBlockRoundTrips()
        {
            var p = Player();
            var s = SocialState.Of(p);
            s.FriendXp[1] = 333; s.Hangouts[1] = 4; s.LastHangoutDay[1] = 20123; s.KindsDone[4] = 2; s.Invites = 6;
            s.FreeMealDay = 20120; s.FreeMeals = 3;
            Pets.Adopt(s, p, DogBreed.HillHound, DogCoat.Pepper, "Scout", 12.5);
            s.DogPats = 40; s.DogRides = 3; s.DogAtHome = true; s.DogSeat = 1;
            Challenges.Refresh(s.Board, p, s, 20123);
            s.Board.Daily[1].Done = true; s.Board.Streak = 5; s.Board.BestStreak = 9; s.Board.LastStreakDay = 20122; s.Board.DailiesDone = 14;
            s.RacesWon = 2; s.DecoratedPhotos = 7;
            s.Active = new Hangout { Friend = FriendID.Rook };
            var json = SaveCodec.Encode(p);
            var back = SaveCodec.Decode(json);
            Check.NotNull(back);
            var t = SocialState.Of(back);
            Check.Equal(333, t.FriendXp[1]);
            Check.Equal(4, t.Hangouts[1]);
            Check.Equal(20123, t.LastHangoutDay[1]);
            Check.Equal(int.MinValue, t.LastHangoutDay[0]);
            Check.Equal(2, t.KindsDone[4]);
            Check.Equal(20120, t.FreeMealDay);
            Check.Equal(int.MinValue, t.BoostDay);
            Check.True(t.HasDog);
            Check.Equal("Scout", t.DogName);
            Check.Equal(DogBreed.HillHound, t.Breed);
            Check.Equal(DogCoat.Pepper, t.Coat);
            Check.True(t.DogAtHome);
            Check.Equal(1, t.DogSeat);
            Check.Equal(40, t.DogPats);
            Check.Equal(20123, t.Board.Day);
            for (int i = 0; i < 3; i++) Check.Equal(s.Board.Daily[i].Def, t.Board.Daily[i].Def);
            Check.True(t.Board.Daily[1].Done);
            Check.Equal(s.Board.Weekly.Def, t.Board.Weekly.Def);
            Check.Equal(5, t.Board.Streak);
            Check.Equal(9, t.Board.BestStreak);
            Check.Equal(14, t.Board.DailiesDone);
            Check.Equal(2, t.RacesWon);
            Check.Equal(7, t.DecoratedPhotos);
            Check.Null(t.Active, "a hangout in progress isn't saved");
            // The clone is deep.
            var c = s.Clone();
            c.FriendXp[1] = 0; c.Board.Daily[0].Base = -5;
            Check.Equal(333, s.FriendXp[1]);
            Check.NotEqual(-5.0, s.Board.Daily[0].Base);
            Check.Equal(333, SocialState.Of(p.Clone()).FriendXp[1]);
        }

        public void TestFreshBoardRoundTripsStably()
        {
            var s = new SocialState();
            Check.Equal(-1, s.Board.Weekly.Def);
            Check.Equal(-1, s.Board.Daily[2].Def);
            var json = Json.Write(SocialCodec.Encode(s));
            var back = SocialCodec.Decode(Json.ParseObject(json));
            Check.Equal(json, Json.Write(SocialCodec.Encode(back)));
            Check.Equal(int.MinValue, back.Board.Day);
            Check.Equal(-1, back.Board.Weekly.Def);
        }

        public void TestDamagedSocialBlockDecodesToDefaults()
        {
            Check.Null(SocialCodec.Decode(null));
            var d = Json.ParseObject("{\"friendXp\":[\"x\",-5,40],\"dog\":{\"name\":\"\"},\"board\":{\"daily\":[{\"id\":\"nope\"},{\"id\":\"w.drive40\"}],\"weekly\":{\"id\":\"drive3\"},\"restDays\":99,\"streak\":-3}}");
            var s = SocialCodec.Decode(d);
            Check.Equal(0, s.FriendXp[0]);
            Check.Equal(0, s.FriendXp[1]);
            Check.Equal(40, s.FriendXp[2]);
            Check.False(s.HasDog, "a dog with no name isn't kept");
            Check.Equal(int.MinValue, s.Board.Day, "a board with no valid dailies is drawn again");
            Check.Equal(int.MinValue, s.Board.Week, "a daily in the weekly slot is dropped");
            Check.Equal(Challenges.MaxRestDays, s.Board.RestDays);
            Check.Equal(0, s.Board.Streak);
            // An older save (schema 4, no round-7 block) gets a fresh social block.
            var p = Player();
            var json = SaveCodec.Encode(p);
            var obj = Json.ParseObject(json);
            obj.Remove("round7");
            obj["schemaVersion"] = 4.0;
            var old = SaveCodec.Decode(Json.Write(obj));
            Check.NotNull(old);
            Check.NotNull(SocialState.Of(old));
            Check.False(SocialState.Of(old).HasDog);
        }
    }
}
