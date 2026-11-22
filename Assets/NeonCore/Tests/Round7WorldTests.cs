using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 7 world: water vehicles, the marina, the boat course, Paloma Canyon Road and its time trial, the
    /// Ember Hill tunnel, the diner / arcade / pitch places, the arcade cabinet game and the records.</summary>
    public sealed class Round7WorldTests
    {
        readonly District region = District.PortAurora;
        const double Dt = VehicleDynamics.FixedStep;
        const double M = Round7Places.PointsPerMetre;

        // MARK: Watercraft

        public void TestWatercraftAreTheirOwnKindOfVehicle()
        {
            foreach (var id in new[] { VehicleID.JetSki, VehicleID.Speedboat })
            {
                Check.True(id.IsWatercraft(), id.ToString());
                Check.Equal(id, id.Spec().Id);
                Check.False(VehicleIDExtensions.Drivable.Contains(id), "boats aren't street vehicles");
                Check.False(id.IsService() || id.IsMotorcycle() || id.IsTruck());
                Check.Equal(0, id.MarketValue());
                Check.Greater(id.Spec().LateralRetention, VehicleSpec.Vesper.LateralRetention + 0.25, "hulls slide: far less grip than a car");
                Check.Equal(id, SaveCodec.VehicleFromRaw(SaveCodec.VehicleRaw(id)).Value);
            }
            Check.False(VehicleID.Vesper.IsWatercraft());
            Check.Greater(VehicleSpec.Speedboat.MaxSpeed, VehicleSpec.JetSki.MaxSpeed, "the boat is faster flat out");
            Check.Greater(VehicleSpec.JetSki.TurnRate, VehicleSpec.Speedboat.TurnRate, "the jet ski turns tighter");
        }

        public void TestBoatsNeverGetOntoLand()
        {
            var dock = Marina.RentalDock;
            Check.True(BayWater.IsWater(region, dock.Berth), "the rental berth is open water");
            // Full throttle at the quay, at the beach from the ocean, at the terminal ship, at the marina's own pontoon.
            var runs = new (Vec2 from, double heading, string what)[]
            {
                (dock.Berth, Math.PI / 2, "the wharf quay"),
                (Round7Places.Metres(1160, 300), Math.PI, "Sundial Beach from the ocean"),
                (Round7Places.Metres(520, -60), Math.PI / 2, "the container ship"),
                (Round7Places.Metres(850, 25), Math.PI, "the marina slips"),
                (Round7Places.Metres(1000, -230), 0, "the headland"),
                (Round7Places.Metres(600, -540), -Math.PI / 2, "the end of the bay"),
            };
            foreach (var model in new[] { VehicleID.JetSki, VehicleID.Speedboat })
                foreach (var run in runs)
                {
                    Check.True(BayWater.IsWater(region, run.from), $"{run.what}: starts on water");
                    var boat = new Boat(model, run.from, run.heading);
                    double hit = 0;
                    for (int i = 0; i < 60 * 12; i++)
                    {
                        hit = Math.Max(hit, boat.Step(new VehicleInput(throttle: 1, steer: i > 400 ? 0.4 : 0), region, Dt));
                        var c = region.Coord(boat.State.Position);
                        Check.True(BayWater.WaterCell(region, c.Col, c.Row), $"{model} ran onto land at {run.what} ({c})");
                    }
                    Check.Greater(hit, 50, $"{model} met {run.what}");
                }
        }

        public void TestBoatsSlideAndBob()
        {
            var at = Round7Places.Metres(600, -250);
            var ski = new Boat(VehicleID.JetSki, at, 0);
            for (int i = 0; i < 240; i++) ski.Step(new VehicleInput(throttle: 1), region, Dt);
            Check.Greater(ski.State.Speed, VehicleSpec.JetSki.MaxSpeed * 0.7, "planes up to speed");
            double slide = 0;
            for (int i = 0; i < 40; i++) { ski.Step(new VehicleInput(throttle: 1, steer: 1), region, Dt); slide = Math.Max(slide, Math.Abs(ski.State.SidewaysSpeed)); }
            Check.Greater(slide, 60, "a hard turn slides the hull sideways");
            Check.Greater(ski.Wake, 0.5, "a wake behind a jet ski at speed");
            // Let go: the water slows it more than a car's rolling drag would.
            double v0 = ski.State.Speed;
            for (int i = 0; i < 120; i++) ski.Step(VehicleInput.Idle, region, Dt);
            Check.Less(ski.State.Speed, v0 * 0.65);
            for (double t = 0; t < 20; t += 0.25)
            {
                Boat.Swell(t, 0, 1.3, out double heave, out double pitch, out double roll);
                Check.InRange(heave, -0.2, 0.2); Check.InRange(pitch, -3, 3); Check.InRange(roll, -3.1, 3.1);
                Boat.Swell(t, 1, 1.3, out double h2, out double p2, out _);
                Check.Less(p2, -1.5, "the bow lifts when planing");
                Check.Greater(h2, 0, "rides higher at speed");
            }
        }

        // MARK: Marina

        public void TestDocksStandOnLandBesideOpenWater()
        {
            Check.Equal(1, Marina.Docks.Count(d => d.Rentals));
            Check.Equal(Marina.Name, Marina.RentalDock.Name);
            foreach (var d in Marina.Docks)
            {
                var k = region.Tile(d.Land);
                Check.False(k.IsSolid(), $"{d.Name}: the land point is walkable ({k})");
                Check.True(k == TileKind.Dock || k == TileKind.Plaza || k == TileKind.Sidewalk, $"{d.Name}: on a dock ({k})");
                Check.True(BayWater.IsWater(region, d.Berth), $"{d.Name}: the berth is water");
                Check.Less((d.Berth - d.Land).Length, Marina.ReturnRadius, $"{d.Name}: berth by the dock");
                Check.Equal(d.Name, Marina.DockOnFoot(d.Land)?.Name);
                Check.Equal(d.Name, Marina.DockByBoat(d.Berth)?.Name);
                // A boat leaving on the dock's heading is still on water a few seconds out.
                var b = new Boat(VehicleID.Speedboat, d.Berth, d.Heading);
                for (int i = 0; i < 240; i++) b.Step(new VehicleInput(throttle: 0.6), region, Dt);
                Check.Greater((b.State.Position - d.Berth).Length, 300, $"{d.Name}: a clear way out");
            }
            Check.Null(Marina.DockOnFoot(region.Center(new TileCoord(60, 30))));
            Check.Null(Marina.DockByBoat(Round7Places.Metres(500, -400)));
        }

        public void TestRentingRulesAndTheBill()
        {
            var p = new PlayerProgress { Credits = 1000 };
            var quay = Marina.RentalDock.Land;
            Check.Null(Marina.CanRent(p, quay, VehicleID.JetSki, 0, false, false));
            Check.Equal(Marina.Refusal.NotABoat, Marina.CanRent(p, quay, VehicleID.Vesper, 0, false, false));
            Check.Equal(Marina.Refusal.Wanted, Marina.CanRent(p, quay, VehicleID.JetSki, 2, false, false));
            Check.Equal(Marina.Refusal.InVehicle, Marina.CanRent(p, quay, VehicleID.JetSki, 0, true, false));
            Check.Equal(Marina.Refusal.AlreadyOut, Marina.CanRent(p, quay, VehicleID.JetSki, 0, false, true));
            Check.Equal(Marina.Refusal.NotAtDock, Marina.CanRent(p, region.Center(new TileCoord(60, 30)), VehicleID.JetSki, 0, false, false));
            Check.Equal(Marina.Refusal.NoRentalsHere, Marina.CanRent(p, Marina.Docks[1].Land, VehicleID.JetSki, 0, false, false));
            var poor = new PlayerProgress { Credits = 20 };
            Check.Null(Marina.CanRent(poor, quay, VehicleID.JetSki, 0, false, false));
            Check.Equal(Marina.Refusal.NotEnoughCredits, Marina.CanRent(poor, quay, VehicleID.Speedboat, 0, false, false));
            foreach (Marina.Refusal r in Enum.GetValues(typeof(Marina.Refusal))) Check.False(string.IsNullOrEmpty(r.Message()));
            // Per started minute, at least one.
            Check.Equal(15, Marina.Cost(VehicleID.JetSki, 5));
            Check.Equal(15, Marina.Cost(VehicleID.JetSki, 60));
            Check.Equal(30, Marina.Cost(VehicleID.JetSki, 61));
            Check.Equal(90, Marina.Cost(VehicleID.Speedboat, 150));
            int paid = Marina.Settle(p, VehicleID.Speedboat, 150, 42);
            Check.Equal(90, paid);
            Check.Equal(910, p.Credits);
            var e = p.Books.Entries.Last();
            Check.Equal(-90, e.Amount);
            Check.Equal(LedgerCategory.Travel, e.Category);
            Check.True(e.Note.Contains("speedboat") && e.Note.Contains("3 min"), e.Note);
            // Never below zero.
            Check.Equal(20, Marina.Settle(poor, VehicleID.Speedboat, 600));
            Check.Equal(0, poor.Credits);
        }

        // MARK: Courses

        public void TestTimedCourseOrderBestAndDropping()
        {
            var gates = new[] { new CourseGate("a", new Vec2(0, 0), 50), new CourseGate("b", new Vec2(1000, 0), 50), new CourseGate("c", new Vec2(2000, 0), 50) };
            var line = new TimedCourse("line", gates, loop: false, timeLimit: 60);
            Check.Equal(CourseEventKind.None, line.Step(new Vec2(1000, 0), true, 0.1).Kind, "the middle gate doesn't start it");
            Check.Equal(CourseEventKind.None, line.Step(new Vec2(0, 0), false, 0.1).Kind, "not eligible on foot");
            Check.Equal(CourseEventKind.Started, line.Step(new Vec2(0, 0), true, 0.1).Kind);
            Check.Equal(CourseEventKind.None, line.Step(new Vec2(2000, 0), true, 1).Kind, "gates in order");
            var cp = line.Step(new Vec2(1000, 0), true, 4);
            Check.Equal(CourseEventKind.Checkpoint, cp.Kind);
            Check.Equal(1, cp.Gate);
            var fin = line.Step(new Vec2(2000, 0), true, 5);
            Check.Equal(CourseEventKind.Finished, fin.Kind);
            Check.Near(10, fin.Time, 1e-9);
            Check.True(fin.NewBest);
            Check.Near(10, line.Best.Value, 1e-9);
            Check.False(line.Running);
            // Cooldown, then a slower run keeps the old best.
            Check.Equal(CourseEventKind.None, line.Step(new Vec2(0, 0), true, 0.1).Kind, "cooldown after a finish");
            for (int i = 0; i < 50; i++) line.Step(new Vec2(500, 500), true, 0.1);
            Check.Equal(CourseEventKind.Started, line.Step(new Vec2(0, 0), true, 0.1).Kind);
            line.Step(new Vec2(1000, 0), true, 10);
            var slow = line.Step(new Vec2(2000, 0), true, 10);
            Check.Equal(CourseEventKind.Finished, slow.Kind);
            Check.False(slow.NewBest);
            Check.Near(10, line.Best.Value, 1e-9);
            // Dropped: out of the vehicle for too long, or over time.
            for (int i = 0; i < 50; i++) line.Step(new Vec2(500, 500), true, 0.1);
            line.Step(new Vec2(0, 0), true, 0.1);
            CourseEvent last = default;
            for (int i = 0; i < 40 && last.Kind != CourseEventKind.Abandoned; i++) last = line.Step(new Vec2(300, 0), false, 0.1);
            Check.Equal(CourseEventKind.Abandoned, last.Kind);
            for (int i = 0; i < 50; i++) line.Step(new Vec2(500, 500), true, 0.1);
            line.Step(new Vec2(0, 0), true, 0.1);
            last = default;
            for (int i = 0; i < 700 && last.Kind != CourseEventKind.Abandoned; i++) last = line.Step(new Vec2(300, 0), true, 0.1);
            Check.Equal(CourseEventKind.Abandoned, last.Kind, "over the time limit");
            // A loop finishes back at the start gate.
            var loop = new TimedCourse("loop", gates, loop: true, timeLimit: 60);
            loop.Step(new Vec2(0, 0), true, 0.1);
            loop.Step(new Vec2(1000, 0), true, 1);
            loop.Step(new Vec2(2000, 0), true, 1);
            Check.Equal(CourseEventKind.Finished, loop.Step(new Vec2(0, 0), true, 1).Kind);
        }

        public void TestTheBayCourseIsOpenWaterAndSailable()
        {
            var course = WaterCourses.NewBayCourse();
            Check.Equal(8, course.Gates.Count);
            // Every leg is open water with room either side.
            for (int i = 0; i < course.Gates.Count; i++)
            {
                var a = course.Gates[i].At; var b = course.Gates[(i + 1) % course.Gates.Count].At;
                for (int k = 0; k <= 60; k++)
                {
                    var p = a + (b - a) * (k / 60.0);
                    foreach (var off in new[] { new Vec2(0, 0), new Vec2(5 * M, 0), new Vec2(-5 * M, 0), new Vec2(0, 5 * M), new Vec2(0, -5 * M) })
                        Check.True(BayWater.IsWater(region, p + off), $"leg {i}: not water at {p + off}");
                }
            }
            // A boat steering for each buoy in turn gets round inside the limit.
            var dock = Marina.RentalDock;
            var boat = new Boat(VehicleID.Speedboat, dock.Berth, dock.Heading);
            CourseEvent fin = default;
            int checkpoints = 0;
            for (int i = 0; i < 60 * 300 && fin.Kind != CourseEventKind.Finished; i++)
            {
                var target = course.NextGate.At;
                var to = target - boat.State.Position;
                double want = Math.Atan2(to.Y, to.X);
                double err = Math.IEEERemainder(want - boat.State.Heading, 2 * Math.PI);
                boat.Step(new VehicleInput(throttle: Math.Abs(err) > 1.2 ? 0.4 : 1, steer: Math.Max(-1, Math.Min(1, -err * 2))), region, Dt);
                var e = course.Step(boat.State.Position, true, Dt);
                if (e.Kind == CourseEventKind.Checkpoint) checkpoints++;
                if (e.Kind == CourseEventKind.Finished) fin = e;
                Check.False(e.Kind == CourseEventKind.Abandoned, "the course ran out of time");
            }
            Check.Equal(CourseEventKind.Finished, fin.Kind, $"finished the loop ({checkpoints} checkpoints)");
            Check.Equal(course.Gates.Count - 1, checkpoints);
            Check.InRange(fin.Time, 50, 200);
            Check.True(fin.NewBest);
        }

        // MARK: Canyon road

        public void TestCanyonRoadTilesAndNames()
        {
            foreach (var g in Canyon.Segments)
                for (int r = g.r0; r <= g.r1; r++)
                    for (int c = g.c0; c <= g.c1; c++)
                    {
                        Check.Equal(TileKind.Road, region.Tile(new TileCoord(c, r)), $"{c},{r}");
                        Check.Equal('j', region.Landuse(new TileCoord(c, r)));
                        Check.Equal(Canyon.Name, region.StreetAt(new TileCoord(c, r)), $"{c},{r} named");
                    }
            for (int r = Canyon.Overlook.r0; r <= Canyon.Overlook.r1; r++)
                for (int c = Canyon.Overlook.c0; c <= Canyon.Overlook.c1; c++)
                {
                    Check.Equal(TileKind.Alley, region.Tile(new TileCoord(c, r)));
                    Check.Equal('u', region.Landuse(new TileCoord(c, r)));
                }
            for (int r = 1; r <= 26; r++)
                for (int c = 101; c <= 109; c++)
                    if (Canyon.IsRockTile(c, r)) Check.True(region.Tile(new TileCoord(c, r)).IsSolid(), $"cut rock at {c},{r}");
            Check.Equal("Gull Point", region.NeighborhoodName(region.Zones[ZoneID.GullLookout].Rect.Center));
            Check.True(Canyon.IsOverlookTile(105, 12) && Canyon.IsOverlookTile(106, 13), "the lookout zone is the overlook");
            // Both ends join Tidewater Drive.
            Check.True(region.Tile(new TileCoord(99, 2)).IsRoad() && region.Tile(new TileCoord(99, 26)).IsRoad());
            var route = region.DrivingRoute(new TileCoord(99, 2), new TileCoord(104, 13));
            Check.NotNull(route, "the overlook is reachable");
            Check.True(route.Any(t => Canyon.IsRoadTile(t.Col, t.Row)), "by the canyon road");
        }

        public void TestCanyonHeightsAreSmoothAndLevelAtTheEnds()
        {
            double L = Canyon.Length;
            Check.Near(460, L, 1e-6);
            Check.Equal(0.0, Canyon.HeightAlong(0));
            Check.Equal(0.0, Canyon.HeightAlong(L));
            Check.Near(Canyon.CrestHeight, Canyon.HeightAlong(Canyon.CrestAlong), 1e-9);
            double prev = Canyon.HeightAt(Canyon.PointAt(0, out _)), maxGrade = 0;
            for (double s = 1; s <= L; s += 1)
            {
                double h = Canyon.HeightAt(Canyon.PointAt(s, out _));
                maxGrade = Math.Max(maxGrade, Math.Abs(h - prev));
                prev = h;
            }
            Check.Less(maxGrade, 0.12, "no steps or walls on the road (grade per metre)");
            Check.Near(0, Canyon.HeightAt(Canyon.PointAt(0, out _)), 0.05);
            Check.Near(0, Canyon.HeightAt(Canyon.PointAt(L, out _)), 0.05);
            // Downhill: the finish is lower than the start of the trial.
            var gates = Canyon.TrialGates;
            Check.Greater(Canyon.HeightAt(gates[0].At) - Canyon.HeightAt(gates[gates.Count - 1].At), 3.5);
            // The footpath along Tidewater Drive and the streets stay on the ground.
            for (int r = 3; r <= 24; r++) Check.Equal(0.0, Canyon.HeightAt(region.Center(new TileCoord(100, r))), $"footpath {r}");
            Check.Equal(0.0, Canyon.HeightAt(region.Center(new TileCoord(98, 10))));
            Check.Equal(0.0, Canyon.HeightAt(region.Center(new TileCoord(50, 30))));
            // The overlook is level.
            Check.Near(Canyon.OverlookHeight, Canyon.HeightAt(region.Center(new TileCoord(106, 12))), 0.05);
            Check.Near(Canyon.OverlookHeight, Canyon.HeightAt(region.Center(new TileCoord(108, 14))), 0.05);
            Check.Greater(Canyon.OverlookHeight, 1.5, "the overlook is up on the headland");
        }

        public void TestTheCanyonTrialCanBeDriven()
        {
            var trial = WaterCourses.NewCanyonTrial();
            var spec = VehicleSpec.Vesper;
            var start = Canyon.PointAt(Canyon.CrestAlong - 20, out double heading);
            var car = new VehicleState(start, heading);
            CourseEvent fin = default;
            int checkpoints = 0, hits = 0;
            for (int i = 0; i < 60 * 120 && fin.Kind != CourseEventKind.Finished; i++)
            {
                // Follow the centre line 14 m ahead of the nearest point.
                double here = Canyon.Along(car.Position.X / region.TileSize, region.Rows - car.Position.Y / region.TileSize);
                var target = Canyon.PointAt(here + 14, out _);
                var to = target - car.Position;
                double err = Math.IEEERemainder(Math.Atan2(to.Y, to.X) - car.Heading, 2 * Math.PI);
                double speedCap = Math.Abs(err) > 0.35 ? 160 : 330;
                var input = new VehicleInput(throttle: car.Speed < speedCap ? 0.8 : 0, brake: car.Speed > speedCap + 40 ? 0.6 : 0, steer: Math.Max(-1, Math.Min(1, -err * 2.5)));
                car = VehicleDynamics.Step(car, input, spec, Dt);
                var r = Collision.Resolve(car, spec.Radius, region.Solids(car.Position, spec.Radius));
                if (r.Hit) hits++;
                car = r.State;
                Check.False(region.Tile(car.Position).IsSolid(), "inside the rock");
                var e = trial.Step(car.Position, true, Dt);
                if (e.Kind == CourseEventKind.Checkpoint) checkpoints++;
                if (e.Kind == CourseEventKind.Finished) fin = e;
            }
            Check.Equal(CourseEventKind.Finished, fin.Kind, $"the descent finished ({checkpoints} checkpoints, {hits} wall contacts)");
            Check.Equal(Canyon.TrialGates.Count - 2, checkpoints);
            Check.InRange(fin.Time, 8, 90);
        }

        // MARK: Places

        public void TestTunnelDinerArcadeAndPitchPlaces()
        {
            Check.True(Round7Places.InTunnel(region.Center(new TileCoord(54, 17))), "Ridge Road under Ember Hill");
            Check.True(Round7Places.InTunnel(region.Center(new TileCoord(55, 19))), "its footpath");
            Check.False(Round7Places.InTunnel(region.Center(new TileCoord(60, 17))));
            Check.False(Round7Places.InTunnel(region.Center(new TileCoord(54, 21))));
            for (int c = Round7Places.TunnelCol0; c <= Round7Places.TunnelCol1; c++)
            {
                Check.True(region.Tile(new TileCoord(c, 17)).IsRoad() && region.Tile(new TileCoord(c, 18)).IsRoad(), $"road through the tunnel at {c}");
                Check.Equal(TileKind.Sidewalk, region.Tile(new TileCoord(c, 16)));
                Check.Equal(TileKind.Sidewalk, region.Tile(new TileCoord(c, 19)));
            }
            Check.Equal("Ember Hill", region.NeighborhoodName(Round7Places.EmberTunnel.Center));
            Check.False(region.Tile(Round7Places.DinerDoor).IsSolid(), "the diner door is on the car park");
            Check.True(region.Tile(Round7Places.DinerDoor + new Vec2(-200, 0)).IsSolid(), "with the diner behind it");
            Check.Equal(TileKind.Plaza, region.Tile(Round7Places.ArcadeDoor), "the arcade opens onto the boardwalk");
            Check.Equal('b', region.Landuse(new TileCoord(Round7Places.ArcadeCol, Round7Places.ArcadeRow0)));
            Check.Equal("Sundial Beach", region.NeighborhoodName(Round7Places.ArcadeDoor));
            var pts = Round7Places.PitchPoints;
            foreach (var key in new[] { "pitch_center", "goal_a", "goal_b", "penalty_spot" }) Check.True(pts.ContainsKey(key), key);
            foreach (var kv in pts)
            {
                Check.Equal(TileKind.Sand, region.Tile(kv.Value), $"{kv.Key} on the sand");
                Check.True(Round7Places.Pitch.Contains(kv.Value) || Round7Places.VolleyCourt.Contains(kv.Value), kv.Key);
            }
            Check.Less((pts["penalty_spot"] - pts["goal_a"]).Length, (pts["penalty_spot"] - pts["goal_b"]).Length, "the penalty spot is in front of goal A");
            Check.Near(32 * M, (pts["goal_b"] - pts["goal_a"]).Length, 1e-6);
            // Nothing else of the beach on the pitch: not the gym, the skate plaza or the lifeguard towers.
            Check.False(Round7Places.Pitch.Contains(LifeSpots.Gym));
            Check.False(Round7Places.Pitch.Intersects(region.Zones[ZoneID.SkatePlaza].Rect));
            Check.False(Round7Places.Pitch.Intersects(region.Zones[ZoneID.SundialPier].Rect));
        }

        // MARK: Arcade cabinet

        public void TestLaneDashPlaysAndScores()
        {
            var a = new LaneDash(7); var b = new LaneDash(7);
            for (int i = 0; i < 600; i++) { a.Step(1 / 60.0, a.SuggestMove()); b.Step(1 / 60.0, b.SuggestMove()); }
            Check.Equal(a.Score, b.Score, "same seed, same run");
            Check.Equal(a.Items.Count, b.Items.Count);
            // Doing nothing crashes soon; the simple player lasts much longer and picks up coins.
            var idle = new LaneDash(3);
            int frames = 0;
            while (idle.Alive && frames < 60 * 120) { idle.Step(1 / 60.0, 0); frames++; }
            Check.False(idle.Alive, "blocks come down the middle lane too");
            var auto = new LaneDash(3);
            int autoFrames = 0;
            while (auto.Alive && autoFrames < 60 * 120) { auto.Step(1 / 60.0, auto.SuggestMove()); autoFrames++; }
            Check.Greater(autoFrames, frames * 2, "dodging keeps you alive");
            Check.Greater(auto.Score, idle.Score);
            Check.Greater(auto.Coins, 0, "coins picked up");
            Check.Equal((int)Math.Floor(auto.Distance * 100) + auto.Coins * LaneDash.CoinPoints, auto.Score);
            Check.Greater(auto.Speed, LaneDash.StartSpeed, "speeds up");
            Check.Equal(LaneDash.EventKind.None, idle.Step(0.1, 1), "a crashed run is over");
            // Lanes stay on the road; every row leaves a way through.
            var g = new LaneDash(11);
            for (int i = 0; i < 5; i++) g.Step(1 / 60.0, -1);
            Check.Equal(0, g.Lane);
            for (int i = 0; i < 5; i++) g.Step(1 / 60.0, 1);
            Check.Equal(2, g.Lane);
            for (int i = 0; i < 60 * 40; i++)
            {
                g.Step(1 / 60.0, 0);
                var rows = g.Items.Where(it => it.Kind == LaneDash.ItemKind.Block).GroupBy(it => Math.Round(it.Y, 6));
                foreach (var row in rows) Check.Less(row.Count(), LaneDash.Lanes, "a row never blocks every lane");
                if (!g.Alive) g.Reset((ulong)i + 5);
            }
            g.Reset(9);
            Check.True(g.Alive && g.Score == 0 && g.Items.Count == 0 && g.Lane == 1);
        }

        public void TestWorldRecordsRoundTrip()
        {
            var r = new WorldRecords { BoatBest = 93.25, CanyonBest = 41.5, ArcadeBest = 4210, ArcadeBestName = "OMI", BoatRentals = 3, MinutesOnWater = 12 };
            var back = WorldRecords.Decode(r.Encode());
            Check.Near(93.25, back.BoatBest.Value, 1e-9);
            Check.Near(41.5, back.CanyonBest.Value, 1e-9);
            Check.Equal(4210, back.ArcadeBest);
            Check.Equal("OMI", back.ArcadeBestName);
            Check.Equal(3, back.BoatRentals);
            Check.Equal(12, back.MinutesOnWater);
            var empty = WorldRecords.Decode(new WorldRecords().Encode());
            Check.Null(empty.BoatBest);
            Check.Null(empty.CanyonBest);
            Check.Equal(0, empty.ArcadeBest);
            foreach (var junk in new[] { null, "", "{", "[1,2]", "{\"boatBest\": -4, \"arcadeBest\": -3}" })
            {
                var j = WorldRecords.Decode(junk);
                Check.Null(j.BoatBest);
                Check.Equal(0, j.ArcadeBest);
            }
        }
    }
}
