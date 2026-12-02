using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 10 street racing: roster, routes, AI racers on the real state roads, drag and drift rules, stakes,
    /// ladders, rivals, the State Race invite, the side-mission board, the saved record and steady-state allocation.</summary>
    public sealed class Racing10Tests
    {
        static District S => District.Solara;

        static City CityAt(Vec2 at, double heading, VehicleID car = VehicleID.Kestrel)
        {
            var city = new City(S, new SpawnPoint(at, heading), car, seed: 7, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            return city;
        }

        static RaceSession Run(City city, RaceDef def, double seconds, bool playerDrives = false)
        {
            var s = RaceSession.Start(city, def, city.CurrentVehicleIndex ?? 0, 42);
            var brain = playerDrives ? new RaceDriver(new RacerProfile("p", "P", "P", "", RacerAttitude.Cool, VehicleID.Kestrel, 0.8, 0, 0, 0, default, 0), 0.8, 9) : null;
            var playerModel = new ArcadeDrive();
            int steps = (int)(seconds / VehicleDynamics.FixedStep);
            for (int k = 0; k < steps; k++)
            {
                var input = VehicleInput.Idle;
                if (brain != null && s.Phase == RacePhase.Racing) input = brain.Think(def.Route, city.CurrentVehicle, playerModel, city.Vehicles, VehicleDynamics.FixedStep);
                city.Step(input, new CityActions(), VehicleDynamics.FixedStep);
                s.Step(city, input.Throttle, VehicleDynamics.FixedStep);
                if (s.Phase == RacePhase.Finished || s.Phase == RacePhase.Aborted) break;
                bool allDone = true;
                for (int i = 1; i < s.Entrants.Count; i++) if (!s.Entrants[i].Finished && !s.Entrants[i].Dnf) allDone = false;
                if (allDone && !playerDrives) break;
            }
            return s;
        }

        static RaceDef WithField(RaceDef def, int region, int n, double skillOverride = -1)
        {
            var list = new List<RacerProfile>();
            RaceRoster.OfRegion(region, list);
            def.Field.Clear();
            for (int i = 0; i < n && i < list.Count; i++) def.Field.Add(list[i]);
            return def;
        }

        public void TestRosterIsInventedStableAndOrdered()
        {
            var all = RaceRoster.All;
            Check.Equal(RaceRegions.All.Length * RaceRoster.PerRegion, all.Count);
            var ids = new HashSet<string>();
            var names = new HashSet<string>();
            foreach (var r in all)
            {
                Check.True(ids.Add(r.Id), "unique id " + r.Id);
                Check.True(names.Add(r.Name), "unique name " + r.Name);
                Check.InRange(r.Skill, 0.2, 0.98);
                Check.True(System.Linq.Enumerable.Contains(VehicleIDExtensions.Drivable, r.Car) || Round9Fleet.Model(r.Car) != null, "drivable car " + r.Car);
            }
            for (int region = 0; region < RaceRegions.All.Length; region++)
            {
                var list = new List<RacerProfile>();
                RaceRoster.OfRegion(region, list);
                for (int i = 1; i < list.Count; i++) Check.Greater(list[i - 1].Skill, list[i].Skill, "ladder slot order by skill");
            }
            Check.Equal(all[7].Name, RaceRoster.ById(all[7].Id).Name);
            var banned = new[] { "gta", "rockstar", "need for speed", "asphalt", "carx", "blacklist", "most wanted", "heat level", "f*" };
            foreach (var line in RaceLines.Everything())
                foreach (var b in banned) Check.False(line.ToLowerInvariant().Contains(b), "banned word in: " + line);
            foreach (var s in RaceStakes.Sponsors) foreach (var b in banned) Check.False(s.ToLowerInvariant().Contains(b));
            Check.True(RaceLines.OfferLine(all[0], 3, "¢1,000").Length > 5);
        }

        public void TestRegionsFollowTheMap()
        {
            Check.Equal("portAurora", RaceRegions.At(StateAnchors.Get(AnchorKind.RaceMeet, 0).Position).Key);
            Check.Equal("mountains", RaceRegions.At(SolaraFrame.ToSim(10.2, 1.8)).Key);
            Check.Equal("desert", RaceRegions.ForName("Ember Desert").Key);
            Check.Equal("bay", RaceRegions.ForName("East Bay").Key);
            Check.Equal("coast", RaceRegions.ForName("Grand Sur Coast").Key);
            Check.Equal("valley", RaceRegions.ForName("Harvest Valley").Key);
            Check.Equal(3, RaceRegions.ByKey("valley").Index);
        }

        public void TestRouteProjectionAndLoops()
        {
            var r = new RaceRoute(new List<Vec2> { new Vec2(0, 0), new Vec2(10000, 0), new Vec2(10000, 10000) }, false, 5000);
            Check.Near(20000, r.Length, 1e-6);
            Check.Equal(4, r.Checkpoints.Count);
            int hint = r.NearestIndex(new Vec2(4000, 300));
            double a = r.Project(new Vec2(4000, 300), ref hint, out double lat);
            Check.Near(4000, a, 1e-6);
            Check.Greater(lat, 0, "+y is left of travel along +x");
            Check.Near(Math.PI / 2, Math.Abs(r.TurnAhead(9000, 2000)), 0.01);
            Check.Greater(r.RadiusAt(5000), 1e5);
            var loop = new RaceRoute(new List<Vec2> { new Vec2(0, 0), new Vec2(10000, 0), new Vec2(10000, 10000), new Vec2(0, 10000) }, true);
            Check.Near(40000, loop.Length, 1e-6);
            Check.Near(0, (loop.PointAt(40000 + 2500) - new Vec2(2500, 0)).Length, 1e-6);
            Check.Near(39000, loop.Norm(-1000), 1e-6);
        }

        public void TestPlannerBuildsEveryKindOnRealRoads()
        {
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            foreach (var kind in new[] { RaceKind.Sprint, RaceKind.Circuit, RaceKind.Highway, RaceKind.Drag, RaceKind.Drift })
            {
                var def = RacePlanner.AtMeet(S, meet, kind, 11);
                Check.NotNull(def, "no " + kind + " at " + meet.Name);
                Check.Greater(def.Route.Length, 1000, kind + " length");
                Check.True(def.Route.Checkpoints.Count >= 1);
                // Every point is on drivable ground (or within a tile of it: the rounding of corners).
                int solid = 0;
                foreach (var p in def.Route.Points) if (S.Tile(p).IsSolid()) solid++;
                Check.Less(solid, Math.Max(3, def.Route.Points.Count / 20), kind + " runs through solid tiles: " + solid);
            }
            var drag = RacePlanner.AtMeet(S, meet, RaceKind.Drag, 1);
            Check.Near(RacePlanner.DragLength, drag.Route.Length, 300);
            Check.Less(Math.Abs(drag.Route.TurnAhead(0, drag.Route.Length - 1)), 0.06, "drag strip is straight");
            var coast = RacePlanner.AtMeet(S, meet, RaceKind.CoastRun, 1);
            Check.Equal("coastrun", coast.Id);
            Check.InRange(coast.KmLength, 5.5, 8);
            Check.Equal("coast", RaceRegions.All[coast.Region].Key);
            var pass = RacePlanner.AtMeet(S, meet, RaceKind.MountainPass, 1);
            Check.Equal("mountains", RaceRegions.All[pass.Region].Key);
            var state = RacePlanner.StateRace(S);
            Check.NotNull(state);
            Check.InRange(state.KmLength, 10, 40);
            Check.Equal(RaceRegions.All.Length, state.Field.Count);
            Check.True(state.Heat);
            // The same seed gives the same race.
            var a = RacePlanner.AtMeet(S, meet, RaceKind.Sprint, 5);
            var b = RacePlanner.AtMeet(S, meet, RaceKind.Sprint, 5);
            Check.Equal(a.Name, b.Name);
            Check.Near(a.Route.Length, b.Route.Length, 1e-6);
        }

        public void TestAiRacersFinishACitySprint()
        {
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var def = WithField(RacePlanner.AtMeet(S, meet, RaceKind.Sprint, 3), 0, 3);
            var city = CityAt(meet.Position, meet.Heading);
            var s = Run(city, def, 400);
            for (int i = 1; i < s.Entrants.Count; i++)
            {
                var e = s.Entrants[i];
                Check.True(e.Finished, $"{e.Name} didn't finish ({e.Progress / def.TotalLength:P0} of {def.Route.Length / 12.8:0} m, stuck resets {e.Driver.Recoveries})");
                Check.Greater(e.TopSpeed, city.Vehicles[e.Car].Spec.MaxSpeed * 0.5, "got up to speed");
                Check.LessOrEqual(e.TopSpeed, city.Vehicles[e.Car].Spec.MaxSpeed * ArcadeDrive.BoostTop * 1.08 + 5, "never faster than its car with nitro");
            }
        }

        public void TestAiRacersFinishAHighwayRun()
        {
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var def = WithField(RacePlanner.AtMeet(S, meet, RaceKind.Highway, 2), 1, 2);
            var city = CityAt(meet.Position, meet.Heading);
            var s = Run(city, def, 600);
            for (int i = 1; i < s.Entrants.Count; i++)
                Check.True(s.Entrants[i].Finished, $"{s.Entrants[i].Name} didn't finish the highway run ({s.Entrants[i].Progress / def.TotalLength:P0})");
        }

        public void TestAiBrakesForBendsAndSkillMatters()
        {
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var baseDef = RacePlanner.AtMeet(S, meet, RaceKind.Circuit, 4);
            double Lap(double skill)
            {
                var def = RacePlanner.AtMeet(S, meet, RaceKind.Circuit, 4);
                def.Laps = 1;
                var r = new RacerProfile("t", "T", "T", "", RacerAttitude.Cool, VehicleID.Kestrel, skill, 0, 0, 0, default, 0);
                def.Field.Add(r);
                var city = CityAt(meet.Position, meet.Heading);
                var s = Run(city, def, 400);
                Check.True(s.Entrants[1].Finished, "skill " + skill + " didn't finish a lap");
                return s.Entrants[1].FinishTime;
            }
            double good = Lap(0.95), poor = Lap(0.25);
            Check.Less(good, poor, $"a better driver is quicker ({good:0.0} s vs {poor:0.0} s)");
            // Corner speed is lower for a tighter bend.
            var spec = VehicleID.Kestrel.Spec();
            Check.Less(RaceDriver.CornerSpeed(spec, 150, 0.9), RaceDriver.CornerSpeed(spec, 1200, 0.9));
            _ = baseDef;
        }

        public void TestCollisionsAffectAiCars()
        {
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var def = WithField(RacePlanner.AtMeet(S, meet, RaceKind.Sprint, 3), 0, 1);
            var city = CityAt(meet.Position, meet.Heading);
            var s = RaceSession.Start(city, def, city.CurrentVehicleIndex.Value, 1);
            var ai = city.Vehicles[s.Entrants[1].Car];
            var me = city.CurrentVehicle;
            for (int k = 0; k < 400 && s.Phase == RacePhase.Countdown; k++) { city.Step(VehicleInput.Idle, new CityActions(), VehicleDynamics.FixedStep); s.Step(city, 0, VehicleDynamics.FixedStep); }
            // The AI at speed (one step to settle), then the player's car parked across its nose.
            ai.State = new VehicleState(ai.State.Position, ai.State.Heading, ai.State.Forward * 500);
            s.Step(city, 0, VehicleDynamics.FixedStep);
            int dmg = ai.Damage;
            double before = ai.State.Speed;
            me.State = new VehicleState(ai.State.Position + ai.State.Forward * 30, ai.State.Heading + Math.PI / 2);
            city.Step(VehicleInput.Idle, new CityActions(), VehicleDynamics.FixedStep);
            s.Step(city, 0, VehicleDynamics.FixedStep);
            Check.Less(ai.State.Speed, before * 0.8, "the AI car lost speed in the hit");
            Check.Greater(ai.Damage, dmg, "a hard hit costs the AI hull like the player");
            Check.Greater(s.PlayerHits, -1);
        }

        public void TestDragGearboxRewardsTiming()
        {
            var spec = VehicleID.Kestrel.Spec();
            double RunDrag(double shiftAt)
            {
                var box = new DragBox();
                var drive = new ArcadeDrive();
                var st = new VehicleState(Vec2.Zero, 0);
                double t = 0, x = 0;
                while (x < RacePlanner.DragLength && t < 60)
                {
                    st = drive.Step(st, new VehicleInput(throttle: 1), spec, VehicleDynamics.FixedStep);
                    box.Apply(ref st, spec, 1, VehicleDynamics.FixedStep);
                    if (box.Rpm >= shiftAt) box.Up();
                    t += VehicleDynamics.FixedStep;
                    x = st.Position.X;
                }
                return t;
            }
            double perfect = RunDrag(0.92), early = RunDrag(0.55), late = RunDrag(1.01);
            Check.Less(perfect, early, $"perfect shifts beat early ones ({perfect:0.00} vs {early:0.00})");
            Check.Less(perfect, late, $"perfect shifts beat the limiter ({perfect:0.00} vs {late:0.00})");
            var b = new DragBox();
            b.UpdateRpm(DragBox.GearTop[0] * 0.95);
            Check.Equal(DragBox.Shift.Perfect, b.Up());
            b.UpdateRpm(0.3);
            Check.Equal(DragBox.Shift.Early, b.Up());
            Check.InRange(DragBox.AiShiftAt(1, 0), DragBox.PerfectLow, DragBox.PerfectHigh);
        }

        public void TestDriftJudgeScoresAngleSpeedLine()
        {
            var j = new DriftJudge();
            for (int i = 0; i < 120; i++) j.Step(0.6, 0.6, 0, false, 1 / 60.0);
            Check.Greater(j.Pending, 50);
            Check.Greater(j.Combo, 1.5);
            for (int i = 0; i < 70; i++) j.Step(0, 0.6, 0, false, 1 / 60.0);
            Check.Equal(0.0, j.Pending);
            double banked = j.Score;
            Check.Greater(banked, 50);
            // Wider off the line and a smaller angle score less; a hit loses the chain.
            var wide = new DriftJudge();
            for (int i = 0; i < 120; i++) wide.Step(0.3, 0.6, 400, false, 1 / 60.0);
            Check.Less(wide.Pending, banked);
            wide.Step(0.6, 0.6, 0, true, 1 / 60.0);
            Check.Equal(0.0, wide.Pending);
        }

        static RaceSession Finished(int playerPlace, RaceStake stake, int wager, int n = 2, int region = 0, RaceKind kind = RaceKind.Sprint)
        {
            var route = new RaceRoute(new List<Vec2> { new Vec2(0, 0), new Vec2(20000, 0) });
            var def = new RaceDef { Kind = kind, Route = route, Stake = stake, Wager = wager, Region = region, Road = "Test Road", Id = "t" };
            var list = new List<RacerProfile>();
            RaceRoster.OfRegion(region, list);
            for (int i = 0; i < n - 1; i++) def.Field.Add(list[i]);
            var city = new City(District.PortAuroraDocks, new SpawnPoint(District.PortAuroraDocks.Center(new TileCoord(4, 20)), 0), VehicleID.Vesper,
                seed: 3, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            var s = RaceSession.Start(city, def, 0, 1, false);
            s.ScriptFinish(playerPlace);
            return s;
        }

        public void TestWagersPursesAndDnf()
        {
            var rec = new RaceRecord();
            var win = Finished(1, RaceStake.Cash, 1000);
            var pay = RaceStakes.Settle(rec, win, RaceStakes.StakeOf(win.Def));
            Check.Equal(2000, pay.CashBack, "1-on-1 winner takes both stakes");
            Check.Equal(1000, pay.Net);
            Check.Equal(1, rec.Wins);
            var lose = Finished(2, RaceStake.Cash, 1000);
            var lp = RaceStakes.Settle(rec, lose, 1000);
            Check.Equal(0, lp.CashBack);
            Check.Equal(-1000, lp.Net);
            var dnf = Finished(0, RaceStake.Cash, 2500);
            var dp = RaceStakes.Settle(rec, dnf, 2500);
            Check.Equal(0, dp.CashBack, "a DNF forfeits the stake");
            Check.Equal(1, rec.Dnfs);
            var meet = Finished(2, RaceStake.Cash, 500, 4);
            meet.Def.Purse = 10000;
            var mp = RaceStakes.Settle(rec, meet, 500);
            Check.Equal(500 * 4 * 3 / 10 + 2500, mp.CashBack, "2nd of 4: 30% of the pot and 25% of the purse");
            Check.Equal(0, RaceStakes.OfferWager(0.9, 200), "no bet when the player can't cover the smallest");
            Check.LessOrEqual(RaceStakes.OfferWager(0.9, 10000), 4000, "never more than 40% of the player's cash");
            Check.Equal(rec.Races, 4);
        }

        public void TestLadderRivalsAndTheTitle()
        {
            var rec = new RaceRecord();
            int before = RaceStakes.RegionRank(rec, 0);
            Check.Equal(RaceRoster.PerRegion + 1, before);
            var first = new List<RacerProfile>();
            RaceRoster.OfRegion(0, first);
            int wins = 0;
            while (RaceStakes.RegionRank(rec, 0) > 1 && wins < 60)
            {
                var s = Finished(1, RaceStake.Status, 0, 4);
                RaceStakes.Settle(rec, s, 0);
                wins++;
            }
            Check.Equal(1, RaceStakes.RegionRank(rec, 0), "enough wins put you top of the ladder");
            Check.InRange(wins, 3, 40);
            var rival = rec.Rival(first[0].Id);
            Check.Greater(rival.YouWon, 0);
            Check.Greater(rival.Grudge, 0, "beating a rival makes them want a rematch");
            Check.True(RaceStakes.AtTheTop(rec, 0));
            Check.Equal(RaceRoster.PerRegion + 1, RaceStakes.Ladder(rec, 0, "Me").Count);
            Check.True(RaceStakes.Ladder(rec, 0, "Me")[0].you);
            // The State Race win gives the title.
            var st = Finished(1, RaceStake.Status, 0, 4, 4, RaceKind.StateRace);
            var pay = RaceStakes.Settle(rec, st, 0);
            Check.True(pay.Title && rec.Champion && rec.StateRaceWins == 1);
            Check.Greater(rec.DriverPoints, 0);
        }

        public void TestStateRaceInviteRules()
        {
            var rec = new RaceRecord();
            Check.False(RaceStakes.ShouldInvite(rec, 0, 1000, false, 0), "not at the top: no call");
            Check.True(RaceStakes.ShouldInvite(rec, 1, 1000, false, 0.05), "top of Game Center: a call can come");
            Check.False(RaceStakes.ShouldInvite(rec, 1, 1000, true, 0.05), "never during a race or a chase");
            Check.False(RaceStakes.ShouldInvite(rec, 1, 1000, false, 0.5), "it's random");
            rec.LastInviteAt = 900;
            Check.False(RaceStakes.ShouldInvite(rec, 1, 1000, false, 0.05), "not again so soon");
            rec.InvitePending = true;
            Check.False(RaceStakes.ShouldInvite(rec, 1, 5000, false, 0.05));
            rec.InvitePending = false;
            rec.Points[2] = 5000;
            Check.True(RaceStakes.AtTheTop(rec, 0), "#1 on a region ladder counts");
        }

        public void TestChallengeRules()
        {
            Check.False(RaceStakes.ShouldChallenge(false, 0.5, false, 0, 200, true, 0), "on foot");
            Check.False(RaceStakes.ShouldChallenge(true, 0.5, false, 2, 200, true, 0), "wanted");
            Check.False(RaceStakes.ShouldChallenge(true, 0.1, false, 0, 200, true, 0), "crawling");
            Check.False(RaceStakes.ShouldChallenge(true, 0.5, false, 0, 10, true, 0), "too soon");
            Check.True(RaceStakes.ShouldChallenge(true, 0.5, false, 0, 200, true, 0.2));
            Check.False(RaceStakes.ShouldChallenge(true, 0.5, false, 0, 200, false, 0.2), "quieter by day");
            var rec = new RaceRecord();
            var who = RaceStakes.PickChallenger(rec, 0, 1, 5);
            Check.NotNull(who);
            Check.Equal(0, who.Region);
            Check.Equal(RaceStake.Fun, RaceStakes.PickStake(0.2, 0));
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var def = RacePlanner.Challenge(S, meet.Position, meet.Heading, 9);
            Check.NotNull(def, "a challenge race from the meet");
            Check.False(def.StandingStart);
        }

        public void TestSideBoardAndEscort()
        {
            var rec = new RaceRecord();
            var board = RaceStakes.Board(rec, 3, 9);
            Check.Equal(2, board.Count, "sponsor + escort (no grudge yet)");
            Check.True(board[0].Pay >= 8000 && board[1].Pay >= 15000, "side missions pay well");
            rec.Rival(RaceRoster.All[2].Id).Grudge = 3;
            board = RaceStakes.Board(rec, 3, 9);
            Check.Equal(3, board.Count);
            Check.Equal(SideRaceKind.Grudge, board[1].Kind);
            rec.SideDone[board[0].Id] = 3;
            Check.Equal(2, RaceStakes.Board(rec, 3, 9).Count, "done today drops off");
            Check.Equal(3, RaceStakes.Board(rec, 4, 9).Count, "a new day, a new board");
            var meets = StateAnchors.All(AnchorKind.RaceMeet);
            if (meets.Count > 1)
            {
                var esc = RacePlanner.Escort(S, meets[0], meets[1], VehicleID.Seabreeze);
                Check.NotNull(esc);
                Check.Equal(SideRaceKind.Escort, esc.Side);
            }
        }

        public void TestRecordSavesAndSurvivesDamage()
        {
            var p = new PlayerProgress();
            var rec = RaceRecord.Of(p);
            rec.Wins = 4; rec.Races = 9; rec.Points[3] = 420; rec.Champion = true; rec.BestDrift = 1234; rec.CashNet = -500;
            rec.NoteBest("coastrun", 171.25);
            Check.False(rec.NoteBest("coastrun", 180));
            rec.Rival(RaceRoster.All[0].Id).Grudge = 2;
            rec.AiDelta[RaceRoster.All[1].Id] = -40;
            rec.SideDone["sponsor.3"] = 3;
            var back = Round9State.Of<RaceRecord>(SaveCodec.Decode(SaveCodec.Encode(p)), RaceRecord.Key);
            Check.Equal(4, back.Wins);
            Check.Equal(420, back.Points[3]);
            Check.True(back.Champion);
            Check.Equal(17125L, back.Bests["coastrun"]);
            Check.Equal(2, back.Rival(RaceRoster.All[0].Id).Grudge);
            Check.Equal(-40, back.AiDelta[RaceRoster.All[1].Id]);
            Check.Equal(-500L, back.CashNet);
            Check.Equal(3, back.SideDone["sponsor.3"]);
            var clone = (RaceRecord)rec.CloneBlock();
            clone.Points[3] = 0;
            Check.Equal(420, rec.Points[3], "deep clone");
            var broken = new RaceRecord();
            broken.Decode(new Dictionary<string, object> { ["wins"] = "lots", ["points"] = new List<object> { -5.0, double.NaN, "x" }, ["rivals"] = 3, ["ai"] = new Dictionary<string, object> { ["nobody"] = 5L } });
            Check.Equal(0, broken.Wins);
            Check.Equal(0, broken.Points[0]);
            Check.Equal(0, broken.AiDelta.Count);
        }

        public void TestRaceStepIsAllocationFree()
        {
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var def = WithField(RacePlanner.AtMeet(S, meet, RaceKind.Sprint, 3), 0, 4);
            var city = CityAt(meet.Position, meet.Heading);
            var s = RaceSession.Start(city, def, city.CurrentVehicleIndex.Value, 1);
            for (int k = 0; k < 400; k++) { city.Step(VehicleInput.Idle, new CityActions(), VehicleDynamics.FixedStep); s.Step(city, 0, VehicleDynamics.FixedStep); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 300; k++) s.Step(city, 0, VehicleDynamics.FixedStep);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check.Less(bytes, 2048, $"race step allocated {bytes} bytes over 300 steps");
        }
    }
}
