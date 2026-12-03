using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>
    /// Round 11 racing polish. The in-game report: an AI racer covered ~60 m in 14 s at the start of a Port Aurora
    /// challenge sprint while the core tests said AI racers finish city sprints. The core tests ran a standing start from
    /// the meet with the player idle and the classic model; the game runs a rolling challenge in traffic with the player's
    /// own ArcadeDrive on. Causes found by reproducing the game's setup here (<see cref="ChallengeLaunch"/>):
    /// the challenge road was planned where RACE was pressed, so after a 4 s rolling countdown its first corner was ~50 m
    /// behind the cars (and the any-direction fallback often began with a U-turn); the AI then spun full lock into the
    /// kerb, backed out for 1.1 s with the wrong lock, and repeated; braking in reverse made it reverse harder; parked
    /// cars at the kerb counted as "pulling away" once the AI slowed, so it queued behind them; off the grid every car
    /// swung to the centre line at full lock into its neighbour; and challengers spawned on grass / behind parked cars.
    /// </summary>
    public sealed class Racing11Tests
    {
        static District S => District.Solara;
        const double P = 12.8;

        /// <summary>Straight Port Aurora street spots (a road tile with ≥ `run` road tiles ahead and 2 behind), heading along it.</summary>
        public static List<(Vec2 at, double heading)> CityStraights(int want, int run = 8)
        {
            var d = District.PortAurora;
            var list = new List<(Vec2, double)>();
            var dirs = new[] { (1, 0, 0.0), (-1, 0, Math.PI), (0, -1, Math.PI / 2), (0, 1, -Math.PI / 2) };   // row-1 = +y
            for (int row = 3; row < d.Rows - 3 && list.Count < want; row += 7)
                for (int col = 3; col < d.Cols - 3 && list.Count < want; col += 11)
                    foreach (var (dc, dr, h) in dirs)
                    {
                        bool ok = true;
                        for (int k = -2; k <= run && ok; k++) ok = S.Tile(new TileCoord(col + dc * k, row + dr * k)) == TileKind.Road;
                        if (!ok) continue;
                        list.Add((S.Center(new TileCoord(col, row)), h));
                        break;
                    }
            return list;
        }

        public sealed class LaunchResult
        {
            /// <summary>Metres the AI gained along the route in the seconds after GO.</summary>
            public double AiMetres, PlayerMetres, AiTopFraction;
            public int Recoveries;
            public string Route, Skip;
        }

        static City GameCity(Vec2 at, double heading) =>
            new City(S, new SpawnPoint(at, heading), VehicleID.Kestrel, seed: 7,
                parked: District.RegionParked, pickups: District.RegionPickups, dealer: District.RegionDealer, traffic: 14);

        /// <summary>
        /// The in-game challenge as Bootstrap runs it: the game's City (traffic 14, parked cars, street life), the player's
        /// own ArcadeDrive on (VehicleDynamics.Arcade), the challenger placed by RacePlanner.ChallengerSpot and pulled
        /// alongside by RaceDriver.Alongside on its own RaceCarPhysics, then RacePlanner.Challenge (with the countdown's
        /// lead-in, as AcceptChallenge passes it) + RaceSession.Start(existingCar) and the 4 s rolling countdown.
        /// `playerDrives`: the player races the route (a RaceDriver brain); otherwise the round 10 smoke's player (held at
        /// 30 % through the countdown, then hands off - the car coasts to a stop in the road).
        /// </summary>
        public static LaunchResult ChallengeLaunch(Vec2 at, double heading, double skill, bool playerDrives, double raceSeconds = 14, ulong seed = 3)
        {
            var saved = VehicleDynamics.Arcade;
            var playerModel = new ArcadeDrive();
            VehicleDynamics.Arcade = playerModel;
            try
            {
                var city = GameCity(at, heading);
                city.EnableStreetLife();
                double dt = VehicleDynamics.FixedStep;
                var me = city.CurrentVehicle;
                me.State = new VehicleState(at, heading, Vec2.Unit(heading) * 200);
                var who = new RacerProfile("t11", "T", "Tester", "", RacerAttitude.Cool, VehicleID.Kestrel, skill, 0, 0, 0, default, 0);
                var st = me.State;
                Vec2? spot = RacePlanner.ChallengerSpot(city.District, city.Vehicles, st, city.CurrentVehicleIndex.Value);
                if (spot == null) return new LaunchResult { Skip = "no spawn spot" };
                int idx = city.ParkVehicle(who.Car, spot.Value, heading);
                var car = city.Vehicles[idx];
                car.Owned = false; car.Scripted = true; car.Spec = who.Spec;
                car.State = new VehicleState(spot.Value, heading, st.Forward * 200);
                var phys = new RaceCarPhysics(); phys.Reset(); phys.TuneFor(who);
                var drv = new RaceDriver(who, skill, seed) { Mode = DriverMode.Alongside, Target = city.CurrentVehicleIndex.Value, Side = -1, Car = idx, Streets = city.District };
                // Cruise ~15 m/s down the street until the challenger has been alongside for 0.6 s (the game's offer rule).
                double alongside = 0;
                for (int k = 0; k < 25 / dt && alongside < 0.6; k++)
                {
                    var pin = new VehicleInput(throttle: me.State.ForwardSpeed < 200 ? 0.6 : 0, brake: me.State.ForwardSpeed > 240 ? 0.3 : 0,
                        steer: HoldHeading(me.State, heading));
                    city.Step(pin, new CityActions(), dt);
                    phys.Step(car, drv.Think(null, car, phys.Drive, city.Vehicles, dt), city.District, city.Weather, dt);
                    var rel = car.State.Position - me.State.Position;
                    bool beside = Math.Abs(rel.Dot(me.State.Forward)) < 140 && Math.Abs(rel.Dot(me.State.Right)) < 160 && me.State.Speed > 60;
                    alongside = beside ? alongside + dt : Math.Max(0, alongside - dt);
                }
                if (alongside < 0.6) return new LaunchResult { Skip = "never alongside" };   // the game never offers this one
                var def = RacePlanner.Challenge(city.District, me.State.Position, me.State.Heading, 977UL * seed,
                    Math.Max(0, me.State.ForwardSpeed) * RaceSession.CountdownSeconds);
                if (def == null) return new LaunchResult { Skip = "no route" };
                def.Field.Add(who);
                var s = RaceSession.Start(city, def, city.CurrentVehicleIndex.Value, seed * 7919UL, true, idx);
                s.PlayerModel = playerModel;
                var brain = playerDrives ? new RaceDriver(who, 0.6, 99) { Streets = city.District } : null;
                var res = new LaunchResult { Route = def.Name };
                var e = s.Entrants[1];
                double raced = 0, aiAtGo = 0, meAtGo = 0, top = 0;
                for (int k = 0; k < (4.5 + raceSeconds) / dt; k++)
                {
                    VehicleInput pin;
                    if (brain != null && s.Phase == RacePhase.Racing) pin = brain.Think(def.Route, me, playerModel, city.Vehicles, dt);
                    else if (brain != null) pin = new VehicleInput(throttle: me.State.ForwardSpeed < 180 ? 0.5 : 0, steer: HoldHeading(me.State, me.State.Heading));
                    else
                    {
                        pin = VehicleInput.Idle;
                        if (s.Phase == RacePhase.Countdown) me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.3);
                    }
                    city.Step(pin, new CityActions(), dt);
                    var before = s.Phase;
                    s.Step(city, pin.Throttle, dt);
                    if (before == RacePhase.Countdown && s.Phase == RacePhase.Racing) { aiAtGo = e.Progress; meAtGo = s.Player.Progress; }
                    if (s.Phase == RacePhase.Racing)
                    {
                        raced += dt;
                        top = Math.Max(top, city.Vehicles[e.Car].State.Speed);
                        if (raced >= raceSeconds) break;
                    }
                    if (s.Phase == RacePhase.Finished || s.Phase == RacePhase.Aborted) break;
                }
                res.AiMetres = (e.Progress - aiAtGo) / P;
                res.PlayerMetres = (s.Player.Progress - meAtGo) / P;
                res.Recoveries = e.Driver.Recoveries;
                res.AiTopFraction = top / Math.Max(1, city.Vehicles[e.Car].Spec.MaxSpeed);
                return res;
            }
            finally { VehicleDynamics.Arcade = saved; }
        }

        static double HoldHeading(VehicleState s, double heading) => Math.Max(-1, Math.Min(1, -VehicleDynamics.Normalized(heading - s.Heading) * 2));

        static double Median(List<double> xs) { xs.Sort(); return xs.Count == 0 ? 0 : xs[xs.Count / 2]; }

        public void TestChallengeRoadLeavesTheWayYouFace()
        {
            int made = 0, tried = 0;
            foreach (var (at, h) in CityStraights(12))
            {
                tried++;
                var def = RacePlanner.Challenge(S, at, h, 977, 12.6 * P * RaceSession.CountdownSeconds);
                if (def == null) continue;
                made++;
                Check.True(RacePlanner.StartsAhead(def.Route, h), $"{def.Name} from {at} starts against the way the cars face");
                Check.Less((def.Route.Start - at).Length, 90, "the road starts where the cars are");
                Check.False(def.StandingStart);
                // The first corner is past where the cars will be at GO (12.6 m/s × 4 s), unless the street ends sooner.
                double straight = 0;
                for (double a = 64; a < def.Route.Length && a <= 900; a += 32) { if (def.Route.DirAt(a).Dot(Vec2.Unit(h)) < 0.97) break; straight = a; }
                bool streetEnds = false;
                for (double x = 64; x <= 640; x += 64) if (!(S.Tile(at + Vec2.Unit(h) * x) is var k && (k == TileKind.Road || k == TileKind.Highway || k == TileKind.Bridge))) { streetEnds = true; break; }
                Check.True(streetEnds || straight >= 600, $"{def.Name}: the first bend is only {straight / P:0} m on");
            }
            Check.GreaterOrEqual(made, tried - 1, $"a challenge road from {made} of {tried} city straights");
        }

        public void TestChallengeLaunchesLikeTheGame()
        {
            // The reproduction: in game the AI covered ~60 m in 14 s; before the fixes this harness gave 41-136 m at most
            // spots. Now every skill must launch and race (no speed cheat: the top speed stays the car's own).
            var spots = CityStraights(12);
            var racing = new List<double>();
            var idle = new List<double>();
            int runs = 0;
            foreach (var (at, h) in spots)
            {
                if (runs >= 5) break;
                var probe = ChallengeLaunch(at, h, 0.6, true);
                if (probe.Skip != null) continue;
                runs++;
                foreach (double skill in new[] { 0.25, 0.6, 0.95 })
                {
                    var r = skill == 0.6 ? probe : ChallengeLaunch(at, h, skill, true);
                    Check.True(r.Skip == null, "same spot, different skill: " + r.Skip);
                    Check.Greater(r.AiMetres, 120, $"skill {skill} on {r.Route} from {at}: only {r.AiMetres:0} m in 14 s ({r.Recoveries} recoveries)");
                    Check.LessOrEqual(r.AiTopFraction, ArcadeDrive.BoostTop * 1.08 + 0.01, "never faster than its car with nitro");
                    racing.Add(r.AiMetres);
                }
                var hands = ChallengeLaunch(at, h, 0.6, false);
                if (hands.Skip == null)
                {
                    Check.Greater(hands.AiMetres, 80, $"player hands-off on {hands.Route}: AI only {hands.AiMetres:0} m");
                    idle.Add(hands.AiMetres);
                }
            }
            Check.GreaterOrEqual(runs, 4, "enough city straights offered a challenge");
            Check.Greater(Median(racing), 250, "median AI distance in the first 14 s of a challenge");
            Check.Greater(Median(idle), 200, "median AI distance with the player hands-off");
        }

        public void TestGridLaunchKeepsLanesAndGoes()
        {
            var saved = VehicleDynamics.Arcade;
            VehicleDynamics.Arcade = new ArcadeDrive();
            try
            {
                var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
                foreach (ulong seed in new ulong[] { 3, 8 })
                {
                    var def = RacePlanner.AtMeet(S, meet, RaceKind.Sprint, seed);
                    foreach (double sk in new[] { 0.2, 0.5, 0.95 })
                        def.Field.Add(new RacerProfile("g" + sk, "G", "G" + sk, "", RacerAttitude.Cool, VehicleID.Kestrel, sk, 0, 0, 0, default, 0));
                    var city = GameCity(meet.Position, meet.Heading);
                    city.EnableStreetLife();
                    var s = RaceSession.Start(city, def, city.CurrentVehicleIndex.Value, seed);
                    double dt = VehicleDynamics.FixedStep;
                    for (int k = 0; k < (RaceSession.CountdownSeconds + 14) / dt; k++) { city.Step(VehicleInput.Idle, new CityActions(), dt); s.Step(city, 0, dt); }
                    for (int i = 1; i < s.Entrants.Count; i++)
                    {
                        var e = s.Entrants[i];
                        Check.Greater(e.Progress / P, 200, $"{def.Name} skill {e.Driver.Skill}: {e.Progress / P:0} m in 14 s off the grid");
                        Check.LessOrEqual(e.Driver.Recoveries, 1, $"skill {e.Driver.Skill} needed {e.Driver.Recoveries} recoveries off the grid");
                    }
                }
            }
            finally { VehicleDynamics.Arcade = saved; }
        }

        static (City city, RaceSession s) Sprint(ulong seed = 3, double skill = 0.6)
        {
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var def = RacePlanner.AtMeet(S, meet, RaceKind.Sprint, seed);
            def.Field.Add(new RacerProfile("x", "X", "X", "", RacerAttitude.Cool, VehicleID.Kestrel, skill, 0, 0, 0, default, 0));
            var city = new City(S, new SpawnPoint(meet.Position, meet.Heading), VehicleID.Kestrel, seed: 7, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            var s = RaceSession.Start(city, def, city.CurrentVehicleIndex.Value, seed);
            for (int k = 0; k < RaceSession.CountdownSeconds / VehicleDynamics.FixedStep + 2; k++) { city.Step(VehicleInput.Idle, new CityActions(), VehicleDynamics.FixedStep); s.Step(city, 0, VehicleDynamics.FixedStep); }
            Check.Equal(RacePhase.Racing, s.Phase);
            return (city, s);
        }

        /// <summary>Somewhere along the route with ≥ 80 m of straight road ahead.</summary>
        static double StraightAt(RaceRoute r)
        {
            for (double a = 600; a < r.Length - 1200; a += 64)
                if (Math.Abs(r.TurnAhead(a, 1100)) < 0.05) return a;
            return -1;
        }

        public void TestStuckRacerTurnsRoundToTheRoad()
        {
            var (city, s) = Sprint();
            var route = s.Def.Route;
            var e = s.Entrants[1];
            var car = city.Vehicles[e.Car];
            double a = StraightAt(route);
            Check.Greater(a, 0, "a straight on the sprint");
            // Stopped, facing back the way it came (a spin): it must turn round and go, not grind at full lock.
            double h = route.HeadingAt(a);
            car.State = new VehicleState(route.PointAt(a), h + Math.PI * 0.95);
            e.Driver.ClearStuck();
            double dt = VehicleDynamics.FixedStep;
            bool turned = false;
            for (int k = 0; k < 8 / dt && !turned; k++)
            {
                city.Step(VehicleInput.Idle, new CityActions(), dt);
                s.Step(city, 0, dt);
                turned = Math.Abs(VehicleDynamics.Normalized(car.State.Heading - route.HeadingAt(route.Norm(e.Progress)))) < 0.5 && car.State.ForwardSpeed > 5 * P;
            }
            Check.True(turned, $"the racer never turned round (heading err {VehicleDynamics.Normalized(car.State.Heading - h):0.00}, speed {car.State.ForwardSpeed / P:0.0} m/s)");
            // And reversing never runs away: braking while rolling backwards doesn't keep it going backwards.
            Check.Greater(car.State.ForwardSpeed, 0);
        }

        public void TestRacerPassesAParkedCarInItsLane()
        {
            var (city, s) = Sprint();
            var route = s.Def.Route;
            var e = s.Entrants[1];
            var car = city.Vehicles[e.Car];
            double a = StraightAt(route);
            Check.Greater(a, 0, "a straight on the sprint");
            double h = route.HeadingAt(a);
            car.State = new VehicleState(route.PointAt(a), h, Vec2.Unit(h) * (10 * P));
            e.Driver.ClearStuck();
            // A parked car on the line 30 m ahead.
            var blockAt = route.PointAt(a + 30 * P);
            int parked = city.ParkVehicle(VehicleID.Kestrel, blockAt, h);
            double dt = VehicleDynamics.FixedStep;
            double slowest = 1e9;
            int hitsBefore = e.Physics.Hits;
            bool past = false;
            for (int k = 0; k < 8 / dt && !past; k++)
            {
                city.Step(VehicleInput.Idle, new CityActions(), dt);
                s.Step(city, 0, dt);
                slowest = Math.Min(slowest, car.State.ForwardSpeed);
                past = (car.State.Position - blockAt).Dot(Vec2.Unit(h)) > 15 * P;
            }
            Check.True(past, $"stuck behind a parked car ({(car.State.Position - blockAt).Dot(Vec2.Unit(h)) / P:0} m from it)");
            Check.Greater(slowest, 2 * P, "went round it without stopping");
            Check.Less((city.Vehicles[parked].State.Position - blockAt).Length, 30, "didn't shove the parked car out of the way");
            Check.LessOrEqual(e.Physics.Hits, hitsBefore, "no hit");
        }

        public void TestChallengerAppearsOnClearRoadBehind()
        {
            int found = 0;
            foreach (var (at, h) in CityStraights(10))
            {
                var city = GameCity(at, h);
                var me = new VehicleState(at, h, Vec2.Unit(h) * 200);
                city.CurrentVehicle.State = me;
                var p = RacePlanner.ChallengerSpot(city.District, city.Vehicles, me, city.CurrentVehicleIndex.Value);
                if (p == null) continue;
                found++;
                var k = S.Tile(p.Value);
                Check.True(k == TileKind.Road || k == TileKind.Highway || k == TileKind.Bridge, "on road: " + k);
                double behind = (at - p.Value).Dot(Vec2.Unit(h));
                Check.InRange(behind / P, 25, 70);
                for (int i = 0; i < city.Vehicles.Count; i++)
                    if (i != city.CurrentVehicleIndex && !city.Vehicles[i].Retired)
                        Check.Greater((city.Vehicles[i].State.Position - p.Value).Length, 40, "nothing parked on the spot");
            }
            Check.GreaterOrEqual(found, 6, "a spot behind on most city straights");
        }

        public void TestPlanningOnAWorkerMatchesInlineWhileTrafficReplans()
        {
            // The game plans START / RACE routes on a worker thread (no 100-300 ms hitch); the simulation keeps replanning
            // traffic on its own thread meanwhile. Same race either way, and neither corrupts the other's search.
            var meet = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var inline = RacePlanner.AtMeet(S, meet, RaceKind.Circuit, 21);
            var spots = CityStraights(6);
            var inlineChallenge = RacePlanner.Challenge(S, spots[1].at, spots[1].heading, 5, 600);
            RaceDef worker = null, workerChallenge = null;
            var t = new System.Threading.Thread(() =>
            {
                District.PrivateRouteTables = true;
                worker = RacePlanner.AtMeet(S, meet, RaceKind.Circuit, 21);
                workerChallenge = RacePlanner.Challenge(S, spots[1].at, spots[1].heading, 5, 600);
            });
            t.Start();
            var d = District.PortAurora;
            int routes = 0;
            var a = S.Coord(spots[0].at);
            var b = S.Coord(spots[3].at);
            var first = S.DrivingRoute(a, b);
            while (t.IsAlive)
            {
                var r = S.DrivingRoute(a, b);
                Check.Equal(first.Count, r.Count, "the sim thread's route changed under a worker plan");
                routes++;
            }
            t.Join();
            Check.NotNull(worker);
            Check.Near(inline.Route.Length, worker.Route.Length, 1e-6, "same circuit from the worker");
            Check.Equal(inline.Name, worker.Name);
            Check.Near(inlineChallenge.Route.Length, workerChallenge.Route.Length, 1e-6, "same challenge road from the worker");
            Check.False(District.PrivateRouteTables, "the flag is per thread");
            Check.Greater(routes, 0);
            _ = d;
        }
    }
}
