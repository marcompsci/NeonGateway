using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 5 jobs: chapter 2, food deliveries, tow jobs, the race series (reachable and beatable by the
    /// test autopilot through the real physics and walls, like the mission content tests).</summary>
    public sealed class Round5JobTests
    {
        static readonly District district = District.PortAurora;

        static (MissionRunState run, int hits) AutopilotRun(MissionDef def, double limit = 200)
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

        static void StartsAndReaches(MissionDef def)
        {
            var start = district.Coord(def.Start.Position);
            Check.False(district.Tile(start).IsSolid(), $"{def.Title} starts in a wall");
            Check.False(Collision.Resolve(new VehicleState(def.Start.Position, def.Start.Heading), VehicleSpec.Vesper.Radius,
                                          district.Solids(def.Start.Position, VehicleSpec.Vesper.Radius)).Hit, $"{def.Title} spawn touches a wall");
            foreach (var o in def.Objectives)
                foreach (var z in o.Zones)
                {
                    Check.True(district.Zones.ContainsKey(z), $"{z} missing");
                    Check.NotNull(district.PathLength(start, district.Coord(district.Zones[z].Rect.Center)), $"{def.Title} can't reach {z}");
                }
        }

        public void TestChapterTwoJobsAreReachableAndBeatable()
        {
            Check.Equal(7, ChapterTwo.All.Count);
            Check.Equal(7, ChapterTwo.All.Select(d => d.Title).Distinct().Count());
            var areas = new HashSet<string>();
            foreach (var def in ChapterTwo.All)
            {
                StartsAndReaches(def);
                Check.True(def.Brief.StartsWith("Juno:"), $"{def.Title} has Juno's briefing");
                var (run, hits) = AutopilotRun(def);
                Check.Equal(MissionOutcome.Success, run.Outcome ?? MissionOutcome.Quit, $"{def.Title} autopilot didn't finish (objective {run.ObjectiveIndex})");
                if (def.TimeLimit is double limit) Check.Less(run.ClockElapsed, limit * 0.6, $"{def.Title}: {run.ClockElapsed:0.0}s of {limit}s");
                Check.Greater(run.Elapsed, 5, $"{def.Title} should not be a few seconds long");
                Check.LessOrEqual(hits, 4, $"{def.Title} route forces the car into walls");
                areas.Add(district.NeighborhoodName(def.Start.Position));
                foreach (var o in def.Objectives) foreach (var z in o.Zones) areas.Add(district.NeighborhoodName(district.Zones[z].Rect.Center));
                Check.Equal(def, Missions.With(def.Id), "Missions.With finds chapter 2");
            }
            // Spread over the new city.
            foreach (var a in new[] { "Ember Hill", "Paloma Hills", "Brightwater Wharf", "Gull Point", "Sundial Beach", "Brisa Boulevard", "Lantern Heights" })
                Check.True(areas.Contains(a), $"chapter 2 visits {a}");
            Check.True(ChapterTwo.All.Any(d => d.Kind == MissionKind.Escape) && ChapterTwo.All.Any(d => d.Kind == MissionKind.Double));
        }

        public void TestChapterTwoUnlocksInOrderWithRewards()
        {
            var p = new PlayerProgress();
            Check.False(ChapterTwo.IsUnlocked(ChapterTwo.DinerRun, p), "needs rep 1");
            p.ReputationXP = 100;
            Check.True(ChapterTwo.IsUnlocked(ChapterTwo.DinerRun, p));
            Check.False(ChapterTwo.IsUnlocked(ChapterTwo.HillCourier, p));
            Check.True(ChapterTwo.LockReason(ChapterTwo.HillCourier, p).Contains("DINER RUN"));
            foreach (var def in ChapterTwo.All)
            {
                Check.True(ChapterTwo.IsUnlocked(def, p), def.Title);
                var run = new MissionRunState { Outcome = MissionOutcome.Success, Elapsed = 20, ClockElapsed = 20 };
                ProgressionRules.Apply(MissionResult.From(def, run, 0, 0), def, p);
                ChapterTwo.Reward(def.Id, p);
            }
            Check.True(p.Log.Has("raceSeries") && p.Log.Has("towJobs") && p.Log.Has("chapterTwo"));
            Check.Equal(ChapterTwo.FinaleBonus, p.Books.Total(LedgerCategory.Bonuses));
            Check.Null(ChapterTwo.Reward(MissionID.LastCall, p), "the finale pays once");
            Check.Equal(7, ChapterTwo.Finished(p));
            Check.True(Achievements.Find("chapterTwo").IsDone(p));
        }

        public void TestDeliveriesAndTowsAreReachableAndBeatable()
        {
            var starts = new[]
            {
                GameCoreSpawns.SafehouseRoad.Position, district.Center(new TileCoord(60, 36)), district.Center(new TileCoord(86, 10)),
                district.Center(new TileCoord(99, 30)), district.Center(new TileCoord(30, 9)), district.Center(new TileCoord(74, 52)),
            };
            for (ulong seed = 1; seed <= 12; seed++)
            {
                var from = starts[(int)(seed % (ulong)starts.Length)];
                foreach (var def in new[] { CityWork.Delivery(seed, from, district), CityWork.Tow(seed, from, district) })
                {
                    Check.True(def.StartsHere);
                    Check.NotNull(def.Vehicle);
                    Check.Greater(def.BaseReward, 0);
                    var (run, _) = AutopilotRun(def, 200);
                    Check.Equal(MissionOutcome.Success, run.Outcome ?? MissionOutcome.Quit, $"seed {seed}: {def.Title} obj {run.ObjectiveIndex}");
                    Check.Less(run.ClockElapsed, def.TimeLimit.Value * 0.7, $"seed {seed}: {def.Title} {run.ClockElapsed:0.0}s of {def.TimeLimit}");
                }
            }
            var d = CityWork.Delivery(3, starts[1], district);
            Check.Equal(VehicleID.Scooter, d.Vehicle.Value);
            Check.Equal(MissionKind.Delivery, d.Kind);
            Check.True(CityWork.Kitchens.Contains(d.Objectives[0].Zones[0]));
            Check.Equal(2, d.Objectives[1].Zones.Count);
            Check.NotEqual(d.Objectives[1].Zones[0], d.Objectives[1].Zones[1]);
            var t = CityWork.Tow(3, starts[1], district);
            Check.Equal(VehicleID.TowTruck, t.Vehicle.Value);
            Check.Equal(ZoneID.TowYard, t.Objectives[1].Zones[0]);
            Check.Equal(d.Title, CityWork.Delivery(3, starts[1], district).Title, "same seed, same job");
            var moved = StreetWork.StartingAt(d, new Vec2(1, 2), 0);
            Check.Equal(VehicleID.Scooter, moved.Vehicle.Value, "the lent vehicle survives StartingAt");
        }

        public void TestRaceSeriesHasThreeRivalsAndIsWinnable()
        {
            Check.Equal(3, RaceSeries.Count);
            Check.Equal(3, RaceSeries.Rivals.Select(r => r.Name).Distinct().Count());
            var areas = new HashSet<string>();
            for (int i = 0; i < RaceSeries.Count; i++)
            {
                var def = RaceSeries.Def(i);
                StartsAndReaches(def);
                Check.Equal(MissionKind.Race, def.Kind);
                Check.Equal(i, RaceSeries.IndexOf(def));
                Check.GreaterOrEqual(def.Objectives.Count, 4, "checkpoints");
                foreach (var o in def.Objectives) areas.Add(district.NeighborhoodName(district.Zones[o.Zones[0]].Rect.Center));
                double rival = RaceSeries.RivalTime(i);
                Check.Greater(rival, 15, "a real race");
                Check.Greater(def.TimeLimit.Value, rival * 1.4, "the clock lets you finish behind the rival");
                var (run, hits) = AutopilotRun(def);
                Check.Equal(MissionOutcome.Success, run.Outcome ?? MissionOutcome.Quit, def.Title);
                Check.LessOrEqual(hits, 4, def.Title);
                Check.Greater(RaceSeries.RivalGhost(i).Frames.Count, 50, "rival ghost recorded");
            }
            Check.GreaterOrEqual(areas.Count, 6, "the races cross the neighbourhoods");
            var p = new PlayerProgress();
            var r0 = RaceSeries.Record(0, RaceSeries.RivalTime(0) + 3, p);
            Check.False(r0.Won);
            Check.True(r0.NewBest);
            int before = p.Credits;
            for (int i = 0; i < 3; i++) RaceSeries.Record(i, RaceSeries.RivalTime(i) - 1, p);
            Check.True(RaceSeries.Champion(p));
            Check.Equal(before + RaceSeries.WinBonus.Sum() + RaceSeries.SeriesBonus, p.Credits);
            Check.False(RaceSeries.Record(1, 1, p).FirstWin, "a win pays once");
        }
    }

    /// <summary>Round 5 systems: GPS, discovery, taxi, the skate plaza, the radio host, tactics and getaways, saves.</summary>
    public sealed class Round5SystemTests
    {
        static readonly District region = District.PortAurora;
        const double Dt = VehicleDynamics.FixedStep;

        public void TestGpsRoutesFollowsAndRecomputesWhenOffRoute()
        {
            var gps = new GpsRoute();
            var from = region.Center(new TileCoord(40, 36));
            Check.True(gps.Set(region, from, region.Zones[ZoneID.SatelliteDiner].Rect.Center));
            Check.True(gps.Active);
            Check.Greater(gps.Points.Count, 20);
            int recomputes = gps.Recomputes;
            // Follow the route: progress moves, no recompute.
            for (int i = 0; i < 12; i++) gps.Update(region, gps.Points[Math.Min(gps.Points.Count - 1, i)], GpsRoute.CheckEvery);
            Check.Greater(gps.Progress, 5);
            Check.Equal(recomputes, gps.Recomputes);
            var dir = gps.Direction(gps.Points[gps.Progress]);
            Check.Near(1, dir.Length, 1e-6, "a unit direction");
            // Leave it: recomputed from where the player went.
            var off = region.Center(new TileCoord(10, 9));
            Check.True(gps.Update(region, off, GpsRoute.CheckEvery), "recomputed off route");
            Check.Equal(region.Center(new TileCoord(10, 9)), gps.Points[0]);
            // Arrive.
            gps.Update(region, gps.Target.Value, GpsRoute.CheckEvery);
            Check.True(gps.Arrived);
            Check.False(gps.Active);
            // A waypoint inside a building snaps to the street.
            var inside = region.Center(new TileCoord(6, 5));
            Check.True(region.Tile(inside).IsSolid());
            Check.True(gps.Set(region, from, inside));
            Check.False(region.Tile(gps.Target.Value).IsSolid());
        }

        public void TestDiscoveryPaysOnceAndCompletes()
        {
            var p = new PlayerProgress();
            var found = new List<string>();
            var areas = Discovery.Areas(region);
            Check.Equal(17, areas.Count);
            int paid = Discovery.Visit(p, region, region.Zones[ZoneID.AuroraPlaza].Rect.Center, found);
            Check.True(found.Contains("Aurora Center") && found.Contains("Aurora Plaza"), string.Join(",", found));
            Check.Equal(Discovery.AreaReward + Discovery.LandmarkReward, paid);
            Check.Equal(0, Discovery.Visit(p, region, region.Zones[ZoneID.AuroraPlaza].Rect.Center, found), "pays once");
            Check.Equal(0, found.Count);
            int total = 0;
            foreach (var n in region.Neighborhoods) total += Discovery.Visit(p, region, n.Rect.Center, found);
            foreach (var l in Discovery.Landmarks) total += Discovery.Visit(p, region, l.Position, found);
            Check.True(Discovery.Complete(p, region));
            Check.True(p.Log.CompletionPaid);
            Check.True(found.Count == 0 || found.Last().StartsWith("Port Aurora"), "the completion line comes last");
            Check.Equal(Discovery.AreaReward * 17 + Discovery.LandmarkReward * Discovery.Landmarks.Count + Discovery.CompletionReward, p.Books.Total(LedgerCategory.Prizes));
            Check.True(Achievements.Find("explorer").IsDone(p) && Achievements.Find("sightseer").IsDone(p));
            foreach (var l in Discovery.Landmarks) Check.True(l.Radius > 0 && region.Bounds.Contains(l.Position), l.Name);
        }

        public void TestTaxiGoesOnlyToFoundNeighbourhoodsForAFare()
        {
            var p = new PlayerProgress { Credits = 1000 };
            var from = GameCoreSpawns.SafehouseRoad.Position;
            Check.Equal(TaxiService.Refusal.NotFound, TaxiService.Check(p, region, "Gull Point", from, 0, false, false));
            p.Log.Areas.Add("Gull Point");
            Check.Equal(TaxiService.Refusal.Wanted, TaxiService.Check(p, region, "Gull Point", from, 1, false, false));
            Check.Equal(TaxiService.Refusal.OnJob, TaxiService.Check(p, region, "Gull Point", from, 0, true, false));
            Check.Equal(TaxiService.Refusal.InVehicle, TaxiService.Check(p, region, "Gull Point", from, 0, false, true));
            int fare = TaxiService.Fare(region, from, "Gull Point");
            Check.Greater(fare, TaxiService.BaseFare);
            Check.Null(TaxiService.Ride(p, region, "Gull Point", from, 0, false, false, out var to));
            Check.Equal(1000 - fare, p.Credits);
            Check.Equal(1, p.Log.TaxiRides);
            Check.Equal("Gull Point", region.NeighborhoodName(to));
            Check.False(region.Tile(to).IsSolid() || region.Tile(to).IsRoad(), "dropped on the footpath");
            Check.Equal(TaxiService.Refusal.AlreadyThere, TaxiService.Check(p, region, "Gull Point", to, 0, false, false));
            foreach (var a in Discovery.Areas(region))
            {
                var rank = TaxiService.Rank(region, a);
                Check.False(region.Tile(rank).IsSolid(), $"{a} rank in a wall");
                Check.NotNull(region.PathLength(region.Coord(rank), region.Coord(from)), $"{a} rank reachable");
            }
            p.Credits = 1;
            p.Log.Areas.Add("Ember Hill");
            Check.Equal(TaxiService.Refusal.NoCash, TaxiService.Check(p, region, "Ember Hill", from, 0, false, false));
        }

        /// <summary>A line through the plaza: rolling, air off the kicker, a ledge grind and a trick chain the combo.</summary>
        public void TestSkatePlazaScoresAirGrindsAndTricks()
        {
            var plaza = new SkatePlaza();
            var area = SkatePlaza.Area(region);
            Check.False(region.Tile(area.Center).IsSolid(), "plaza on open ground");
            Check.Equal("Sundial Beach", region.NeighborhoodName(area.Center));
            foreach (var f in SkatePlaza.Features(region))
            {
                Check.True(area.Contains(new Vec2(f.Area.MinX, f.Area.MinY)) && area.Contains(new Vec2(f.Area.MaxX, f.Area.MaxY)), $"{f.Name} inside the plaza");
                Check.False(region.Tile(f.Area.Center).IsSolid(), f.Name);
            }
            plaza.Start();
            var fs = SkatePlaza.Features(region);
            var kicker = fs.First(f => f.Name == "Kicker");
            var ledge = fs.First(f => f.Grind);
            double speed = 9 * 12.8;   // 9 m/s on the board
            // Roll in and over the kicker's lip.
            var pos = new Vec2(kicker.Area.MinX - 200, kicker.Area.Center.Y);
            int total = 0;
            for (int i = 0; i < 200 && !plaza.InAir; i++) { var next = pos + new Vec2(speed * Dt, 0); total += plaza.Step(region, pos, next, Dt); pos = next; }
            Check.True(plaza.InAir, "air off the kicker");
            Check.Greater(plaza.AirHeight + 0.0001, 0);
            double peak = 0;
            while (plaza.InAir) { var next = pos + new Vec2(speed * Dt, 0); plaza.Step(region, pos, next, Dt); pos = next; peak = Math.Max(peak, plaza.AirHeight); }
            Check.Equal(1, plaza.Airs);
            Check.Greater(peak, 0.3, "a real hop");
            int afterAir = plaza.Score;
            Check.Greater(afterAir, 120);
            // Grind the ledge, then a trick inside the combo window.
            pos = new Vec2(ledge.Area.MinX + 2, ledge.Area.Center.Y);
            while (ledge.Area.Contains(pos)) { var next = pos + new Vec2(speed * Dt, 0); plaza.Step(region, pos, next, Dt); pos = next; }
            plaza.Step(region, pos, pos + new Vec2(speed * Dt, 0), Dt);
            Check.Equal(1, plaza.Grinds);
            plaza.Step(region, pos, pos + new Vec2(speed * Dt, 0), Dt, trickPoints: 150);
            Check.Equal(1, plaza.Tricks);
            Check.Greater(plaza.Combo, 1, "chained");
            Check.Greater(plaza.Multiplier, 1);
            Check.Greater(plaza.Score, afterAir + 150);
            // Slow over a ramp: no air.
            var slow = new SkatePlaza();
            slow.Start();
            pos = new Vec2(kicker.Area.MinX + 2, kicker.Area.Center.Y);
            for (int i = 0; i < 200; i++) { var next = pos + new Vec2(1.5 * 12.8 * Dt, 0); slow.Step(region, pos, next, Dt); pos = next; }
            Check.Equal(0, slow.Airs, "too slow for air");
            // The clock ends it; the best is kept and paid.
            for (int i = 0; i < 60 * 61 && plaza.Active; i++) plaza.Step(region, pos, pos, Dt);
            Check.True(plaza.Finished);
            var p = new PlayerProgress();
            Check.True(SkatePlaza.Record(p, plaza.Score));
            Check.Equal(plaza.Score, p.Log.SkateBest);
            Check.False(SkatePlaza.Record(p, plaza.Score - 1));
            Check.Equal(2, p.Log.SkateSessions);
            Check.Greater(p.Credits, 0);
        }

        public void TestRadioHostSpeaksBetweenTracksAndOnEvents()
        {
            var host = new RadioHost(5);
            var c = new RadioContext { Station = 0, Audible = true, Hour = 12f };
            Check.Null(host.Next(c, 1), "nothing yet");
            c.TrackChanged = true;
            var id = host.Next(c, 1);
            Check.NotNull(id);
            Check.True(id.StartsWith(RadioHost.Hosts[0] + ": "), id);
            c.TrackChanged = false;
            Check.Null(host.Next(c, 1), "event lines wait for the gap");
            c.Raining = true;
            string rain = null;
            for (int i = 0; i < 40 && rain == null; i++) rain = host.Next(c, 1);
            Check.NotNull(rain, "rain line");
            c.Stars = 3; c.Chased = true;
            string chase = null;
            for (int i = 0; i < 40 && chase == null; i++) chase = host.Next(c, 1);
            Check.NotNull(chase, "chase line");
            Check.True(chase.Contains("Patrol") || chase.Contains("siren") || chase.Contains("Siren") || chase.Contains("bumper"), chase);
            c.Audible = false; c.TrackChanged = true;
            Check.Null(host.Next(c, 1), "silent when the radio can't be heard");
            Check.Greater(host.Spoken, 2);
            // Original lines only: none name a real brand or place outside Port Aurora.
            foreach (int station in new[] { 0, 1 })
                foreach (var line in RadioHost.AllLines(station))
                {
                    Check.Greater(line.Length, 10);
                    foreach (var banned in new[] { "Los Santos", "Rockstar", "San Francisco", "Los Angeles", "Spotify", "Apple" })
                        Check.False(line.Contains(banned), line);
                }
        }

        static City TacticalCity(Vec2 at, double heading, VehicleID? car = VehicleID.Vesper)
        {
            var c = new City(region, new SpawnPoint(at, heading), car, seed: 9, parked: District.RegionParked,
                             pickups: District.RegionPickups, dealer: District.RegionDealer);
            c.EnableStreetLife(0, false);
            return c;
        }

        public void TestRoadblockGoesUpAheadAtThreeStars()
        {
            var at = region.Center(new TileCoord(40, 37));
            var city = TacticalCity(at, 0);
            city.Pursuit.Heat.Points = 60;
            var player = city.Player;
            player.Velocity = new Vec2(400, 0);
            var id = city.Pursuit.SetRoadblock(player);
            Check.NotNull(id, "roadblock placed");
            Check.True(city.Pursuit.RoadblockUp);
            var rb = city.Pursuit.Patrols.Where(p => p.Roadblock).ToList();
            Check.Equal(2, rb.Count);
            foreach (var p in rb)
            {
                Check.True(p.Parked, "parked across the street");
                Check.Equal(TileKind.Road, region.Tile(p.Car.Position));
                double ahead = p.Car.Position.X - at.X;
                Check.True(ahead > 400 && ahead < 1100, $"ahead of the player ({ahead:0})");
            }
            Check.Greater(Math.Abs(rb[0].Car.Position.Y - rb[1].Car.Position.Y), 80, "across both lanes");
            city.Pursuit.ClearRoadblock();
            Check.False(city.Pursuit.RoadblockUp);
            Check.Equal(0, city.Pursuit.Patrols.Count(p => p.Roadblock));
            // Through the step: three stars at speed sets one up and reports it.
            var c2 = TacticalCity(at, 0);
            c2.Pursuit.Heat.Points = 60;
            bool seen = false;
            for (int i = 0; i < 60 * 2 && !seen; i++)
            {
                c2.CurrentVehicle.State.Velocity = new Vec2(300, 0);
                var ev = c2.Step(new VehicleInput(throttle: 1), new CityActions(), Dt);
                seen = ev.Any(e => e.Kind == CityEventKind.Roadblock);
            }
            Check.True(seen, "roadblock event");
            Check.Equal(1, c2.Pursuit.RoadblocksSet);
        }

        public void TestHidingInAGarageCoolsHeatFaster()
        {
            double Cool(Vec2 at)
            {
                var city = TacticalCity(at, 0, null);
                city.Pursuit.Heat.Points = 45;
                city.Pursuit.Patrols.Clear();
                for (int i = 0; i < 60 * 8; i++) city.Step(VehicleInput.Idle, new CityActions(), Dt);
                return city.Pursuit.Heat.Points;
            }
            var garage = region.Zones[ZoneID.GarageBrisa].Rect.Center;
            var street = region.Center(new TileCoord(70, 36));
            double hidden = Cool(garage), open = Cool(street);
            Check.Less(hidden, open - 10, $"garage {hidden:0.0} vs street {open:0.0}");
            var alley = TacticalCity(region.Center(new TileCoord(94, 31)), 0, null);
            Check.Equal(TileKind.Alley, region.Tile(alley.PlayerPosition));
            Check.True(alley.IsHidingSpot(alley.PlayerPosition));
            Check.True(alley.InGarage(garage));
            Check.False(alley.IsHidingSpot(street));
        }

        public void TestSwitchingCarsOutOfSightDropsTheHeat()
        {
            var at = region.Center(new TileCoord(70, 36));
            var city = TacticalCity(at, 0, null);
            city.Pursuit.Patrols.Clear();
            city.Pursuit.Heat.Points = 40;
            int car = city.ParkVehicle(VehicleID.Dorado, at + new Vec2(30, 0), 0);
            city.Vehicles[car].Owned = false;
            var ev = city.Step(VehicleInput.Idle, new CityActions(enterExit: true), Dt);
            Check.True(ev.Any(e => e.Kind == CityEventKind.SwitchedRide), "switched");
            Check.Less(city.Pursuit.Heat.Points, 40 * 0.65);
            // Seen: it doesn't count.
            var c2 = TacticalCity(at, 0, null);
            c2.Pursuit.Patrols.Clear();
            c2.Pursuit.Patrols.Add(new Patrol(5, new VehicleState(at + new Vec2(120, 0), Math.PI)));
            c2.Pursuit.Heat.Points = 40;
            int car2 = c2.ParkVehicle(VehicleID.Dorado, at + new Vec2(30, 0), 0);
            var ev2 = c2.Step(VehicleInput.Idle, new CityActions(enterExit: true), Dt);
            Check.False(ev2.Any(e => e.Kind == CityEventKind.SwitchedRide), "a patrol saw the swap");
            _ = car2;
        }

        public void TestAChaserAtTheRearQuarterSpinsThePlayer()
        {
            var at = region.Center(new TileCoord(30, 37));
            var pursuit = new Pursuit(region, new VehicleState(at, 0), 60, 3) { Tactics = true };
            pursuit.Patrols.Clear();
            var player = new VehicleState(at, 0) { Velocity = new Vec2(300, 0) };
            var chaser = new Patrol(1, new VehicleState(at + new Vec2(-22, -26), 0) { Velocity = new Vec2(310, 0) }) { Mode = PatrolMode.Chase };
            pursuit.Patrols.Add(chaser);
            double before = player.Heading;
            var ev = pursuit.Step(ref player, Dt);
            Check.True(ev.Any(e => e.Kind == PursuitEventKind.Pit), "PIT-lite");
            // The rear quarter is shoved away from the chaser, so the nose swings toward it (clockwise here).
            Check.Less(player.Heading - before, -0.3, "spun");
            Check.Equal(1, pursuit.Pits);
        }

        public void TestFlankersAndSweepingSearch()
        {
            var at = region.Center(new TileCoord(40, 37));
            var pursuit = new Pursuit(region, new VehicleState(at, 0), 60, 3) { Tactics = true };
            pursuit.Patrols.Clear();
            for (int i = 0; i < 3; i++) pursuit.Patrols.Add(new Patrol(10 + i, new VehicleState(at + new Vec2(-200 - 60 * i, 0), 0)) { Mode = PatrolMode.Chase, LastSeen = at });
            var player = new VehicleState(at, 0) { Velocity = new Vec2(300, 0) };
            pursuit.Step(ref player, Dt);
            Check.Equal(0, pursuit.Patrols[0].FlankSide);
            Check.Equal(1, pursuit.Patrols[1].FlankSide);
            Check.Equal(-1, pursuit.Patrols[2].FlankSide);
            // A unit at the last sighting sweeps the streets around it.
            var s = new Patrol(30, new VehicleState(at, 0)) { Mode = PatrolMode.Search, LastSeen = at };
            var rng = new SplitMix64(4);
            var far = new VehicleState(region.Center(new TileCoord(5, 2)), 0);
            PatrolBrain.Step(s, far, 2, region, ref rng, Dt, false, true);
            Check.NotNull(s.Sweep, "sweeping");
            Check.LessOrEqual((s.Sweep.Value - at).Length, PatrolBrain.SweepRadius + 1);
            Check.Equal(TileKind.Road, region.Tile(s.Sweep.Value));
        }

        public void TestResprayAtTheBodyShopClearsHeat()
        {
            var bay = region.Zones[ZoneID.PaintBay].Rect.Center;
            var city = TacticalCity(bay, 0);
            city.Pursuit.Patrols.Clear();
            city.Pursuit.Heat.Points = 55;
            var p = new PlayerProgress { Credits = 1000 };
            Check.Null(Getaway.Respray(city, p, 0, 3), "resprayed");
            Check.Equal(0.0, city.Pursuit.Heat.Points);
            Check.Equal(1000 - Getaway.ResprayCost, p.Credits);
            Check.Equal(3, p.Garage[0].Colour, "the garage car changed colour");
            Check.Equal(1, p.Log.Resprays);
            Check.Equal(Getaway.Refusal.NoHeat, Getaway.CanRespray(city, p));
            city.Teleport(region.Center(new TileCoord(40, 37)), 0);
            city.Pursuit.Heat.Points = 30;
            Check.Equal(Getaway.Refusal.NotHere, Getaway.CanRespray(city, p));
        }

        public void TestCityLogRoundTripsAndOldSavesMigrate()
        {
            var p = new PlayerProgress { Credits = 77 };
            p.Log.Areas.AddRange(new[] { "Gull Point", "Ember Hill" });
            p.Log.Landmarks.Add("wheel");
            p.Log.Deliveries = 4; p.Log.Tows = 2; p.Log.TaxiRides = 3; p.Log.Resprays = 1; p.Log.CarSwitches = 2;
            p.Log.RedLights = 5; p.Log.Roadblocks = 1; p.Log.SkateBest = 2345; p.Log.SkateSessions = 6;
            p.Log.RaceBest["heights"] = 31.25; p.Log.RaceWins.Add("heights"); p.Log.Unlock("raceSeries");
            p.Log.Waypoint = new Vec2(1234.5, 678.25); p.Log.CompletionPaid = true;
            var json = SaveCodec.Encode(p);
            var back = SaveCodec.Decode(json);
            Check.NotNull(back);
            Check.Equal(PlayerProgress.CurrentSchema, back.SchemaVersion);
            var l = back.Log;
            Check.True(l.Areas.SequenceEqual(p.Log.Areas));
            Check.True(l.Landmarks.SequenceEqual(p.Log.Landmarks));
            Check.Equal(4, l.Deliveries); Check.Equal(2, l.Tows); Check.Equal(3, l.TaxiRides); Check.Equal(1, l.Resprays);
            Check.Equal(2, l.CarSwitches); Check.Equal(5, l.RedLights); Check.Equal(1, l.Roadblocks);
            Check.Equal(2345, l.SkateBest); Check.Equal(6, l.SkateSessions);
            Check.Near(31.25, l.RaceBest["heights"], 1e-9);
            Check.True(l.RaceWins.Contains("heights") && l.Has("raceSeries") && l.CompletionPaid);
            Check.Equal(new Vec2(1234.5, 678.25), l.Waypoint.Value);
            Check.Equal(json, SaveCodec.Encode(back), "stable round trip");
            // Junk in the log is dropped.
            var junk = json.Replace("\"Gull Point\"", "\"Nowhere Town\"").Replace("\"wheel\"", "\"moon\"");
            var cleaned = SaveCodec.Decode(junk).Log;
            Check.False(cleaned.Areas.Contains("Nowhere Town"));
            Check.False(cleaned.Landmarks.Contains("moon"));

            // Schema 2 (no city log): seeded from the docks, owned homes and finished jobs; nothing new to announce.
            var old = new PlayerProgress { Credits = 500 };
            old.Homes.Add(HomeID.SundialCottage.RawValue());
            old.MissionBests[MissionID.DeepFreeze.RawValue()] = new MissionBest(900, 40, 1);
            var oldJson = SaveCodec.Encode(old).Replace("\"schemaVersion\":" + PlayerProgress.CurrentSchema, "\"schemaVersion\":2");
            int cut = oldJson.IndexOf(",\"cityLog\"", StringComparison.Ordinal);
            Check.True(cut > 0, "test fixture has a city log to remove");
            oldJson = oldJson.Substring(0, cut) + "}";
            Check.True(oldJson.Contains("\"schemaVersion\":2") && !oldJson.Contains("cityLog"));
            var migrated = SaveCodec.Decode(oldJson);
            Check.NotNull(migrated);
            Check.Equal(500, migrated.Credits);
            Check.Equal(PlayerProgress.CurrentSchema, migrated.SchemaVersion);
            foreach (var n in District.PortAuroraDocks.Neighborhoods) Check.True(migrated.Log.Areas.Contains(n.Name), n.Name);
            Check.True(migrated.Log.Areas.Contains("Sundial Beach"), "the cottage's neighbourhood");
            Check.True(migrated.Log.Areas.Contains("Paloma Hills"), "Deep Freeze's drop (the Satellite Diner)");
            Check.True(Achievements.TakeUnlocked(migrated, new List<Achievement>()).Count == 0, "no toast flood after the migration");
            // Swift import: the docks are known.
            var swift = SaveCodec.ImportSwift(SaveCodecTests.SwiftSchema4);
            Check.True(swift.Log.Areas.Contains("Downtown") && swift.Log.Areas.Contains("The Docks"));
            // Still refuses a newer schema.
            Check.Null(SaveCodec.Decode("{\"schemaVersion\":" + (PlayerProgress.CurrentSchema + 1) + "}"));
        }

        public void TestRound5TrophiesTrackTheLog()
        {
            var p = new PlayerProgress();
            foreach (var id in new[] { "explorer", "sightseer", "chapterTwo", "raceChampion", "plazaLegend", "foodRunner", "hookline", "cabRegular", "vanished" })
            {
                Check.NotNull(Achievements.Find(id), id);
                Check.False(Achievements.Find(id).IsDone(p), id);
            }
            p.Log.Deliveries = 10; p.Log.Tows = 5; p.Log.TaxiRides = 5; p.Log.SkateBest = 3000; p.Log.Resprays = 1;
            foreach (var id in new[] { "foodRunner", "hookline", "cabRegular", "plazaLegend", "vanished" }) Check.True(Achievements.Find(id).IsDone(p), id);
        }

        public void TestServiceVehiclesAreNotForSale()
        {
            foreach (var v in new[] { VehicleID.Bus, VehicleID.TowTruck, VehicleID.Scooter })
            {
                Check.True(v.IsService());
                Check.Equal(0, v.MarketValue());
                Check.False(VehicleIDExtensions.Drivable.Contains(v), "can't be kept");
                Check.Equal(v, v.Spec().Id);
                Check.Equal(v, SaveCodec.VehicleFromRaw(SaveCodec.VehicleRaw(v)).Value);
            }
            Check.True(VehicleID.Scooter.IsMotorcycle(), "ridden like a bike");
            Check.Greater(VehicleSpec.Bus.Radius, VehicleSpec.Vesper.Radius);
            Check.Less(VehicleSpec.Bus.MaxSpeed, VehicleSpec.Vesper.MaxSpeed);
        }
    }
}
