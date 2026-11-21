using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Ports of Swift MissionRunnerTests, RewardCalculatorTests, ProgressionRulesTests and the mission
    /// parts of ContentValidationTests, plus the Unity street work.</summary>
    public sealed class MissionRunnerTests
    {
        readonly District district = District.PortAuroraDocks;
        readonly MissionDef def = Missions.ColdCrate;
        Vec2 DropCenter => district.Zones[ZoneID.LanternAlleyDrop].Rect.Center;
        Vec2 Away => def.Start.Position;

        public void TestReachingTheDropOffSucceeds()
        {
            var s = new MissionRunState();
            s = MissionRunner.Step(s, def, district, Away, 0, 1).state;
            Check.Null(s.Outcome);
            var (done, events) = MissionRunner.Step(s, def, district, DropCenter, 0, 1);
            Check.Equal(MissionOutcome.Success, done.Outcome.Value);
            Check.Equal(2.0, done.Elapsed);
            Check.True(events.SequenceEqual(new[] { MissionEvent.ObjectiveComplete(0), MissionEvent.Finished(MissionOutcome.Success) }));
        }

        public void TestRunningOutOfTimeFails()
        {
            var s = new MissionRunState();
            List<MissionEvent> last = null;
            for (int i = 0; i < 40; i++)
            {
                (s, last) = MissionRunner.Step(s, def, district, Away, 0, 1);
                if (s.IsFinished) break;
            }
            Check.Equal(MissionOutcome.TimeUp, s.Outcome.Value);
            Check.Equal(def.TimeLimit.Value, s.Elapsed, "clock stops exactly at the limit");
            Check.True(last.SequenceEqual(new[] { MissionEvent.Finished(MissionOutcome.TimeUp) }));
        }

        public void TestArrivingOnTheLastStepStillCounts()
        {
            var s = new MissionRunState { Elapsed = def.TimeLimit.Value - 0.5 };
            s.ClockElapsed = s.Elapsed;
            var done = MissionRunner.Step(s, def, district, DropCenter, 0, 1).state;
            Check.Equal(MissionOutcome.Success, done.Outcome.Value);
        }

        public void TestFinishedRunsDoNotChange()
        {
            var s = new MissionRunState { Outcome = MissionOutcome.Success, Elapsed = 12 };
            var (after, events) = MissionRunner.Step(s, def, district, Away, 0, 1);
            Check.True(after.SameAs(s));
            Check.Equal(0, events.Count);
            Check.Equal(MissionOutcome.Success, MissionRunner.End(s, MissionOutcome.Quit).Outcome.Value);
        }

        public void TestQuitEndsARun() =>
            Check.Equal(MissionOutcome.Quit, MissionRunner.End(new MissionRunState(), MissionOutcome.Quit).Outcome.Value);

        public void TestStepDoesNotChangeTheInputState()
        {
            var s = new MissionRunState();
            MissionRunner.Step(s, def, district, DropCenter, 0, 1);
            Check.Equal(0.0, s.Elapsed);
            Check.Null(s.Outcome);
        }

        public void TestTimeRemainingAndActiveZones()
        {
            var s = new MissionRunState { Elapsed = 10, ClockElapsed = 10 };
            Check.Equal(def.TimeLimit.Value - 10, MissionRunner.TimeRemaining(s, def).Value);
            Check.True(MissionRunner.ActiveZones(s, def).SequenceEqual(new[] { ZoneID.LanternAlleyDrop }));
            s.ObjectiveIndex = 1;
            Check.Equal(0, MissionRunner.ActiveZones(s, def).Count);
        }

        public void TestCollectObjectiveNeedsEveryZoneInAnyOrder()
        {
            var pickup = new MissionDef(MissionID.LanternSweep, "Test sweep", "", MissionKind.PickupRun, 0, def.Start,
                new[] { Objective.Collect(ZoneID.Pier4, ZoneID.Pier9), Objective.ReturnTo(ZoneID.Safehouse) }, null, 100, 10,
                new[] { "Collect", "Return" });
            var pier9 = district.Zones[ZoneID.Pier9].Rect.Center;
            var pier4 = district.Zones[ZoneID.Pier4].Rect.Center;
            var safe = district.Zones[ZoneID.Safehouse].Rect.Center;
            var s = new MissionRunState();
            List<MissionEvent> events;
            (s, events) = MissionRunner.Step(s, pickup, district, pier9, 0, 1);
            Check.True(events.SequenceEqual(new[] { MissionEvent.Collected(ZoneID.Pier9) }));
            Check.True(MissionRunner.ActiveZones(s, pickup).SequenceEqual(new[] { ZoneID.Pier4 }));
            (s, events) = MissionRunner.Step(s, pickup, district, pier4, 0, 1);
            Check.True(events.SequenceEqual(new[] { MissionEvent.Collected(ZoneID.Pier4), MissionEvent.ObjectiveComplete(0) }));
            Check.Null(s.Outcome);
            s = MissionRunner.Step(s, pickup, district, safe, 0, 100).state;
            Check.Equal(MissionOutcome.Success, s.Outcome.Value, "untimed jobs never run out of time");
        }

        public void TestCalmObjectiveWaitsForZeroStars()
        {
            var d = Missions.TideLineRun;
            var pier = district.Zones[ZoneID.Pier4].Rect.Center;
            var s = MissionRunner.Step(new MissionRunState(), d, district, pier, 1, 1).state;
            Check.Null(s.Outcome, "still has heat");
            Check.True(MissionRunner.IsWaitingForCalm(s, d, district, pier, 1));
            Check.False(MissionRunner.IsWaitingForCalm(s, d, district, Away, 1));
            s = MissionRunner.Step(s, d, district, pier, 0, 1).state;
            Check.Equal(MissionOutcome.Success, s.Outcome.Value);
        }

        public void TestEscapeHasNoClock()
        {
            var s = MissionRunner.Step(new MissionRunState(), Missions.TideLineRun, district, Away, 2, 10_000).state;
            Check.Null(s.Outcome);
            Check.Null(MissionRunner.TimeRemaining(s, Missions.TideLineRun));
        }

        public void TestDoubleJobStopsTheClockAfterTheDrop()
        {
            var d = Missions.DoubleCross;
            var pier9 = district.Zones[ZoneID.Pier9].Rect.Center;
            var s = MissionRunner.Step(new MissionRunState(), d, district, pier9, 0, 1).state;
            Check.Equal(1, s.ObjectiveIndex);
            Check.Null(MissionRunner.TimeRemaining(s, d), "the getaway half is untimed");
            s = MissionRunner.Step(s, d, district, Away, 3, 500).state;
            Check.Null(s.Outcome);
        }
    }

    public sealed class RewardCalculatorTests
    {
        readonly MissionDef def = Missions.ColdCrate; // base 200 credits, 60 XP, 35 s

        MissionResult Result(MissionOutcome outcome = MissionOutcome.Success, double elapsed = 30, int hits = 0, double drift = 0) =>
            new MissionResult(def.Id, def.Kind, outcome, elapsed, def.TimeLimit, hits, drift);

        public void TestFailedRunsPayNothing()
        {
            foreach (var o in new[] { MissionOutcome.TimeUp, MissionOutcome.Busted, MissionOutcome.Wrecked, MissionOutcome.Quit })
                Check.Equal(new Payout(), RewardCalculator.PayoutFor(Result(o), def));
        }

        public void TestFinishingAtTheLimitPaysBaseOnly()
        {
            var p = RewardCalculator.PayoutFor(Result(elapsed: 35), def);
            Check.Equal(0, p.TimeBonus);
            Check.Equal(200, p.Credits);
        }

        public void TestTimeBonusIsFullAtHalfTimeOrFaster()
        {
            Check.Equal(100, RewardCalculator.PayoutFor(Result(elapsed: 17.5), def).TimeBonus);
            Check.Equal(100, RewardCalculator.PayoutFor(Result(elapsed: 5), def).TimeBonus);
            Check.Equal(50, RewardCalculator.PayoutFor(Result(elapsed: 26.25), def).TimeBonus);
        }

        public void TestDriftBonusIsCapped()
        {
            Check.Equal(12, RewardCalculator.PayoutFor(Result(elapsed: 35, drift: 120), def).DriftBonus);
            Check.Equal(50, RewardCalculator.PayoutFor(Result(elapsed: 35, drift: 99_999), def).DriftBonus);
        }

        public void TestHitsCostButNeverBelowHalfBase()
        {
            var three = RewardCalculator.PayoutFor(Result(elapsed: 35, hits: 3), def);
            Check.Equal(170, three.Credits);
            Check.Equal(30, three.DamagePenalty);
            var wrecked = RewardCalculator.PayoutFor(Result(elapsed: 35, hits: 50), def);
            Check.Equal(100, wrecked.Credits);
            Check.Equal(100, wrecked.DamagePenalty);
        }

        public void TestCleanRunEarnsExtraXP()
        {
            Check.Equal(70, RewardCalculator.PayoutFor(Result(hits: 0), def).RepXP);
            Check.Equal(60, RewardCalculator.PayoutFor(Result(hits: 1), def).RepXP);
        }

        public void TestScoreRewardsSpeedStyleAndCleanDriving()
        {
            Check.Equal(1390, RewardCalculator.Score(Result(elapsed: 30, drift: 40)));
            Check.Equal(1040, RewardCalculator.Score(Result(elapsed: 30, hits: 2, drift: 40)));
            Check.Equal(0, RewardCalculator.Score(Result(MissionOutcome.TimeUp)));
        }

        public void TestLineItemsAddUp()
        {
            var p = RewardCalculator.PayoutFor(Result(elapsed: 20, hits: 1, drift: 300), def);
            Check.Equal(p.Credits, p.Base + p.TimeBonus + p.DriftBonus - p.DamagePenalty);
        }
    }

    public sealed class ProgressionRulesTests
    {
        readonly MissionDef def = Missions.ColdCrate;

        MissionResult Result(MissionOutcome outcome = MissionOutcome.Success, double elapsed = 30, int hits = 0, MissionKind kind = MissionKind.TimedDelivery) =>
            new MissionResult(def.Id, kind, outcome, elapsed, def.TimeLimit, hits, 0);

        public void TestLevelThresholds()
        {
            Check.Equal(0, ProgressionRules.Level(0));
            Check.Equal(0, ProgressionRules.Level(99));
            Check.Equal(1, ProgressionRules.Level(100));
            Check.Equal(4, ProgressionRules.Level(1499));
            Check.Equal(5, ProgressionRules.Level(50_000));
            Check.Equal(30, ProgressionRules.XpToNextLevel(70).Value);
            Check.Null(ProgressionRules.XpToNextLevel(1500));
        }

        public void TestSuccessAddsCreditsXPJobsAndBests()
        {
            var p = new PlayerProgress();
            var update = ProgressionRules.Apply(Result(elapsed: 30), def, p);
            Check.Equal(update.Payout.Credits, p.Credits);
            Check.Equal(70, p.ReputationXP);
            Check.Equal(1, p.CompletedJobs);
            Check.Equal(30.0, p.MissionBests["coldCrate"].BestTime.Value);
            Check.Equal(1, p.MissionBests["coldCrate"].TimesCompleted);
            Check.True(update.NewBestScore);
            Check.True(update.NewBestTime);
            Check.Equal(update.Payout.Credits, p.Books.Total(LedgerCategory.JobPay), "job pay lands in the books");
        }

        public void TestSlowerRepeatKeepsTheOldBest()
        {
            var p = new PlayerProgress();
            ProgressionRules.Apply(Result(elapsed: 20), def, p);
            var second = ProgressionRules.Apply(Result(elapsed: 30), def, p);
            Check.False(second.NewBestTime);
            Check.False(second.NewBestScore);
            Check.Equal(20.0, p.MissionBests["coldCrate"].BestTime.Value);
            Check.Equal(2, p.MissionBests["coldCrate"].TimesCompleted);
            Check.Equal(2, p.CompletedJobs);
        }

        public void TestFailureChangesNothing()
        {
            var p = new PlayerProgress();
            ProgressionRules.Apply(Result(MissionOutcome.TimeUp), def, p);
            Check.Equal(0, p.Credits);
            Check.Equal(0, p.ReputationXP);
            Check.Equal(0, p.CompletedJobs);
            Check.Equal(0, p.MissionBests.Count);
            Check.Equal(0, p.Books.Entries.Count);
        }

        public void TestLevelUpIsReportedWithTheJobsItOpens()
        {
            var p = new PlayerProgress { ReputationXP = 50 };
            var update = ProgressionRules.Apply(Result(), def, p);
            Check.Equal(1, update.LeveledUpTo.Value);
            Check.True(update.UnlockedJobs.SequenceEqual(new[] { MissionID.DeepFreeze }));
            Check.Null(ProgressionRules.Apply(Result(hits: 1), def, p).LeveledUpTo);
        }

        public void TestEscapeStreaks()
        {
            var p = new PlayerProgress();
            ProgressionRules.Apply(Result(kind: MissionKind.Escape), def, p);
            ProgressionRules.Apply(Result(kind: MissionKind.Escape), def, p);
            Check.Equal(2, p.CurrentEscapeStreak);
            ProgressionRules.Apply(Result(MissionOutcome.Quit, kind: MissionKind.Escape), def, p);
            Check.Equal(2, p.CurrentEscapeStreak, "quitting doesn't break a streak");
            ProgressionRules.Apply(Result(MissionOutcome.Busted, kind: MissionKind.Escape), def, p);
            Check.Equal(0, p.CurrentEscapeStreak);
            Check.Equal(2, p.BestEscapeStreak);
        }

        public void TestMissionUnlocking()
        {
            var p = new PlayerProgress();
            Check.True(ProgressionRules.IsUnlocked(def, p));
            Check.False(ProgressionRules.IsUnlocked(Missions.DoubleCross, p));
            p.ReputationXP = 1000;
            Check.True(ProgressionRules.IsUnlocked(Missions.DoubleCross, p));
        }

        public void TestStreetFeesNeverGoBelowZeroAndAreBooked()
        {
            var p = new PlayerProgress { Credits = 300 };
            Check.Equal(250, StreetFees.Busted(p));
            Check.Equal(50, p.Credits);
            Check.Equal(50, StreetFees.KnockedOut(p));
            Check.Equal(0, p.Credits);
            Check.Equal(0, StreetFees.Ticket(p), "nothing left to take");
            Check.Equal(-300, p.Books.Total(LedgerCategory.Fines));
            Check.Equal(300, p.Books.Expenses);
            Check.Equal(150, Pursuit.TicketFine, "the Swift ticket fine");
        }
    }

    /// <summary>Mission content checks (Swift ContentValidationTests' mission tests, now that missions are ported).</summary>
    public sealed class MissionContentTests
    {
        readonly District district = District.PortAurora;   // round 4: the jobs run in the region

        /// <summary>Drives a job with the autopilot through the real physics and walls (no patrols), always heading
        /// for the nearest unfinished target. Returns the finished run and the hard knocks.</summary>
        (MissionRunState run, int hits) AutopilotRun(MissionDef def, double limit = 120)
        {
            var spec = VehicleSpec.Vesper;
            var car = new VehicleState(def.Start.Position, def.Start.Heading);
            var run = new MissionRunState();
            int hits = 0;
            Autopilot pilot = null;
            ZoneID? target = null;
            const double dt = VehicleDynamics.FixedStep;
            for (int i = 0; i < (int)(limit * 60) && !run.IsFinished; i++)
            {
                var targets = MissionRunner.ActiveZones(run, def);
                ZoneID? nearest = null;
                double best = double.MaxValue;
                foreach (var z in targets)
                {
                    double d = (district.Zones[z].Rect.Center - car.Position).Length;
                    if (d < best) { best = d; nearest = z; }
                }
                if (nearest != target && nearest is ZoneID id)
                {
                    pilot = Autopilot.Create(district, car.Position, district.Zones[id].Rect.Center);
                    target = id;
                }
                var input = pilot?.Input(car) ?? VehicleInput.Idle;
                car = VehicleDynamics.Step(car, input, spec, dt);
                var contact = Collision.Resolve(car, spec.Radius, district.Solids(car.Position, spec.Radius));
                car = contact.State;
                if (contact.ImpactSpeed > 90) hits++;
                run = MissionRunner.Step(run, def, district, car.Position, 0, dt).state;
            }
            return (run, hits);
        }

        public void TestEveryMissionStartsOnARoadAndCanReachEachObjective()
        {
            foreach (var def in Missions.All)
            {
                var start = district.Coord(def.Start.Position);
                Check.False(district.Tile(start).IsSolid(), $"{def.Title} spawns inside a wall");
                foreach (var o in def.Objectives)
                    foreach (var z in o.Zones)
                    {
                        Check.True(district.Zones.ContainsKey(z), $"{z} missing");
                        Check.NotNull(district.PathLength(start, district.Coord(district.Zones[z].Rect.Center)), $"{def.Title} can't reach {z}");
                    }
            }
        }

        public void TestSpawnIsClearOfWalls()
        {
            foreach (var def in Missions.All)
            {
                var state = new VehicleState(def.Start.Position, def.Start.Heading);
                var solids = district.Solids(state.Position, VehicleSpec.Vesper.Radius);
                Check.False(Collision.Resolve(state, VehicleSpec.Vesper.Radius, solids).Hit, def.Title);
            }
        }

        public void TestEveryTimedJobIsBeatableWithRoomToSpare()
        {
            foreach (var def in Missions.All)
            {
                var (run, hits) = AutopilotRun(def);
                Check.Equal(MissionOutcome.Success, run.Outcome ?? MissionOutcome.Quit, $"{def.Title} autopilot didn't finish");
                if (def.TimeLimit is double limit) Check.Less(run.ClockElapsed, limit * 0.6, $"{def.Title}: {run.ClockElapsed}s of {limit}s");
                Check.Greater(run.Elapsed, 5, $"{def.Title} should not be a few seconds long");
                Check.LessOrEqual(hits, 4, $"{def.Title} route forces the car into walls");
            }
        }

        public void TestJobsAreDistinct()
        {
            Check.Equal(4, Missions.All.Select(d => d.Kind).Distinct().Count());
            Check.Equal(Missions.All.Count, Missions.All.Select(d => d.Title).Distinct().Count());
            Check.True(Missions.All.Select(d => d.Id).SequenceEqual(MissionIDExtensions.Jobs), "every job is on the map, in order");
            Check.Greater(Missions.TideLineRun.StartingHeat, HeatRules.StarThresholds[0]);
            Check.Null(Missions.TideLineRun.TimeLimit);
            Check.Greater(Missions.LanternSweep.PickupHeat, 0);
        }

        public void TestEscapeStartsInsideTheCustomsYard() =>
            Check.True(district.Zones[ZoneID.CustomsYard].Rect.Contains(Missions.TideLineRun.Start.Position));

        public void TestRawValuesMatchSwift()
        {
            Check.Equal("coldCrate", MissionID.ColdCrate.RawValue());
            Check.Equal("streetFlyers", MissionID.StreetFlyers.RawValue());
            Check.Equal(MissionID.TideLineRun, MissionIDExtensions.FromRaw("tideLineRun").Value);
            Check.Null(MissionIDExtensions.FromRaw("nope"));
        }

        public void TestStreetWorkIsReachableAndBeatable()
        {
            var starts = new[]
            {
                GameCoreSpawns.SafehouseRoad.Position, district.Center(District.FromDocks(15, 44)), district.Center(District.FromDocks(2, 29)),
                district.Center(District.FromDocks(30, 9)), district.Center(new TileCoord(99, 30)), district.Center(new TileCoord(60, 36)),
                district.Center(new TileCoord(86, 10)),
            };
            var from = starts[0];
            for (ulong seed = 1; seed <= 24; seed++)
            {
                from = starts[(int)(seed % (ulong)starts.Length)];
                Check.False(district.Tile(from).IsSolid(), "test start on a road");
                var board = StreetWork.Board(seed, from, district);
                Check.Equal(3, board.Count);
                Check.Equal(MissionKind.Taxi, board[0].Kind);
                Check.Equal(MissionID.Courier, board[2].Id);
                foreach (var def in board)
                {
                    Check.True(def.StartsHere);
                    Check.NotNull(def.TimeLimit);
                    Check.Greater(def.BaseReward, 0);
                    var (run, _) = AutopilotRun(def, 160);
                    Check.Equal(MissionOutcome.Success, run.Outcome ?? MissionOutcome.Quit, $"seed {seed}: {def.Title} limit {def.TimeLimit} obj {run.ObjectiveIndex} t {run.Elapsed:0.0}");
                    Check.Less(run.ClockElapsed, def.TimeLimit.Value * 0.8, $"seed {seed}: {def.Title} {run.ClockElapsed:0.0}s of {def.TimeLimit}");
                }
                if (board[0].Objectives[0].Zones[0] == board[0].Objectives[1].Zones[0]) Check.Fail("pickup and drop-off are the same");
            }
            var a = StreetWork.Board(3, from, district);
            var b = StreetWork.Board(3, from, district);
            Check.Equal(a[0].Title, b[0].Title, "same seed, same board");
        }

        public void TestStartingAtMovesTheStartOnly()
        {
            var def = StreetWork.Board(2, GameCoreSpawns.SafehouseRoad.Position)[0];
            var moved = StreetWork.StartingAt(def, new Vec2(100, 200), 1);
            Check.Equal(new Vec2(100, 200), moved.Start.Position);
            Check.Equal(def.Title, moved.Title);
            Check.Equal(def.BaseReward, moved.BaseReward);
        }
    }

    public sealed class TutorialTests
    {
        public void TestEachStepNeedsItsAction()
        {
            var s = new Tutorial.Snapshot();
            Check.False(Tutorial.Done(0, s));
            s.Driven = 500;
            Check.True(Tutorial.Done(0, s));
            Check.False(Tutorial.Done(1, new Tutorial.Snapshot { Braking = true, Speed = 200 }));
            Check.True(Tutorial.Done(1, new Tutorial.Snapshot { Braking = true, Speed = 10 }));
            Check.True(Tutorial.Done(2, new Tutorial.Snapshot { OnFoot = true }));
            Check.False(Tutorial.Done(3, new Tutorial.Snapshot { OnFoot = true }));
            Check.True(Tutorial.Done(3, new Tutorial.Snapshot { OnFoot = false }));
            Check.True(Tutorial.Done(4, new Tutorial.Snapshot { JobActive = true }));
            Check.Equal(Tutorial.StepCount, Tutorial.Prompts.Length);
        }
    }
}
