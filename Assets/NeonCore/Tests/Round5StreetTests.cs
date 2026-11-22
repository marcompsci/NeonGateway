using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 5 street life: signals, crosswalks, paces, kerbside parking, buses, red lights.</summary>
    public sealed class Round5StreetTests
    {
        static readonly District region = District.PortAurora;
        const double Dt = VehicleDynamics.FixedStep;

        static City NewCity(bool parking = false, int buses = 0, int traffic = 0, SpawnPoint? start = null, VehicleID? car = null)
        {
            var c = new City(region, start ?? GameCoreSpawns.SafehouseRoad, car, seed: 7,
                             parked: District.RegionParked, pickups: District.RegionPickups, dealer: District.RegionDealer, traffic: traffic);
            c.EnableStreetLife(buses, parking);
            return c;
        }

        static void Run(City c, double seconds, VehicleInput? input = null)
        {
            for (int i = 0; i < (int)(seconds * 60); i++) c.Step(input ?? VehicleInput.Idle, new CityActions(), Dt);
        }

        static Junction Find(TrafficSignals s, string name, out int index)
        {
            for (int i = 0; i < s.Junctions.Count; i++) if (s.Junctions[i].Name == name) { index = i; return s.Junctions[i]; }
            throw new CheckFailed("no junction " + name);
        }

        public void TestSignalPhasesNeverShowGreenBothWays()
        {
            var s = TrafficSignals.For(region);
            Check.Equal(40.0, TrafficSignals.Cycle);
            for (double t = 0; t < 80; t += 0.25)
            {
                s.Clock = t % TrafficSignals.Cycle;
                var ns = s.Light(SignalAxis.NorthSouth);
                var ew = s.Light(SignalAxis.EastWest);
                Check.False(ns != SignalLight.Red && ew != SignalLight.Red, $"both open at {t}");
            }
            s.Clock = 1; Check.Equal(SignalLight.Green, s.Light(SignalAxis.NorthSouth)); Check.Equal(SignalLight.Red, s.Light(SignalAxis.EastWest));
            s.Clock = 17; Check.Equal(SignalLight.Yellow, s.Light(SignalAxis.NorthSouth));
            s.Clock = 19.5; Check.Equal(SignalLight.Red, s.Light(SignalAxis.NorthSouth)); Check.Equal(SignalLight.Red, s.Light(SignalAxis.EastWest));
            s.Clock = 21; Check.Equal(SignalLight.Green, s.Light(SignalAxis.EastWest));
            s.Clock = 37; Check.Equal(SignalLight.Yellow, s.Light(SignalAxis.EastWest));
            s.Step(5); Check.Near(2, s.Clock, 1e-9, "the clock wraps");
        }

        public void TestJunctionsSitOnTheMainStreetsWithCrosswalks()
        {
            var s = TrafficSignals.For(region);
            Check.Greater(s.Junctions.Count, 30, "signalised junctions");
            Check.Greater(s.Crosswalks.Count, 60, "crosswalks");
            foreach (var j in s.Junctions)
            {
                for (int r = j.Row0; r <= j.Row1; r++)
                    for (int c = j.Col0; c <= j.Col1; c++)
                        Check.True(region.Tile(new TileCoord(c, r)).IsRoad(), $"{j.Name} box tile {c},{r}");
                var names = j.Name.Split(new[] { " & " }, StringSplitOptions.None);
                Check.True(TrafficSignals.MajorStreets.Contains(names[0]) || TrafficSignals.MajorStreets.Contains(names[1]), j.Name);
            }
            foreach (var cw in s.Crosswalks)
            {
                Check.False(region.Tile(cw.KerbA).IsSolid() || region.Tile(cw.KerbB).IsSolid(), "kerb spot in a wall");
                Check.Equal(region.Coord(cw.KerbA), cw.A, "kerb A on its corner tile");
                Check.Equal(region.Coord(cw.KerbB), cw.B, "kerb B on its corner tile");
                s.CrosswalksAt(cw.A, out int a, out int b);
                Check.True(a >= 0 || b >= 0, "corner lookup");
            }
            Find(s, "Harbor Avenue & Zenith Avenue", out _);
            Find(s, "Brisa Boulevard & Ocaso Avenue", out _);
        }

        /// <summary>Two cars driving east toward Harbor Avenue and Zenith Avenue on a red: the first stops at the line,
        /// the second queues behind (no edging past), and both go on green.</summary>
        public void TestTrafficStopsAtARedAndQueuesThenGoes()
        {
            var jn = Find(TrafficSignals.For(region), "Harbor Avenue & Zenith Avenue", out _);
            // The player stands on the corner (traffic far from the player on the big map is moved nearer).
            var city = NewCity(start: new SpawnPoint(region.Center(new TileCoord(jn.Col0 - 1, jn.Row0 - 1)), 0));
            var j = Find(city.Life.Signals, "Harbor Avenue & Zenith Avenue", out int ji);
            double yc = region.RectOf(j.Col0, j.Col0, j.Row0, j.Row1).Center.Y - StreetLanes.Lane2;
            var path = new List<Vec2>();
            for (double x = j.Box.MinX - 700; x < j.Box.MaxX + 1200; x += 128) path.Add(new Vec2(x, yc));
            int a = AddTraffic(city, new Vec2(j.Box.MinX - 380, yc), path);
            int b = AddTraffic(city, new Vec2(j.Box.MinX - 540, yc), path);
            city.Life.Signals.Clock = 0;   // north-south green: east-west red for 19 s
            Run(city, 9);
            var ca = city.Vehicles[a].State;
            var cb = city.Vehicles[b].State;
            double gap = j.Box.MinX - ca.Position.X;
            Check.Less(ca.Speed, 5, "first car stopped");
            Check.True(gap >= TrafficSignals.StopLine - 12 && gap < 220, $"first car stopped at the line (gap {gap:0})");
            Check.Less(cb.Speed, 5, "second car stopped");
            Check.Less(cb.Position.X, ca.Position.X - 25, "second car queued behind");
            var ta = city.Traffic.First(t => t.Vehicle == a);
            var tb = city.Traffic.First(t => t.Vehicle == b);
            Check.True(ta.HeldBySignal, "first car held by the light");
            Check.True(tb.Queued || tb.HeldBySignal, "second car queued");
            Check.Greater(city.Life.HeldAtRed, 0);
            city.Life.Signals.Clock = 20.2;   // east-west green
            Run(city, 10);
            Check.Greater(city.Vehicles[a].State.Position.X, j.Box.MaxX, "first car went on green");
            Check.Greater(city.Vehicles[b].State.Position.X, j.Box.MinX, "second car followed");
            _ = ji;
        }

        static int AddTraffic(City city, Vec2 at, List<Vec2> path)
        {
            int id = city.Vehicles.Count;
            city.Vehicles.Add(new CityVehicle(900 + id, VehicleID.Dorado, VehicleID.Dorado.Spec(), new VehicleState(at, 0), false));
            var car = new TrafficCar(id) { Path = new List<Vec2>(path) };
            while (car.Index < path.Count - 1 && path[car.Index].X < at.X) car.Index++;
            city.Traffic.Add(car);
            return id;
        }

        /// <summary>People wait at the kerb for the walk phase, then cross together to the far corner.</summary>
        public void TestPedestriansWaitForTheWalkSignalAndCrossInAGroup()
        {
            var city = NewCity();
            var s = city.Life.Signals;
            int k = -1;
            for (int i = 0; i < s.Crosswalks.Count; i++) if (s.Junctions[s.Crosswalks[i].Junction].Name == "Harbor Avenue & Zenith Avenue") { k = i; break; }
            Check.True(k >= 0, "a crosswalk at Harbor & Zenith");
            var cw = s.Crosswalks[k];
            // Walk is off for this crosswalk for a while.
            s.Clock = cw.WalkWith == SignalAxis.NorthSouth ? 22 : 2;
            Check.False(s.WalkOn(cw));
            var crowd = city.Crowd;
            for (int i = 0; i < 3; i++) Check.True(crowd.StartCrossing(i, k, true));
            var near = cw.KerbA;   // walkers far from the player on the big map are moved nearer
            for (int n = 0; n < 60 * 8; n++) { crowd.Step(Dt, near); s.Clock = cw.WalkWith == SignalAxis.NorthSouth ? 22 : 2; }
            for (int i = 0; i < 3; i++)
            {
                var p = crowd.People[i];
                Check.Equal(PedestrianErrand.Waiting, p.Errand, $"walker {i} waiting");
                Check.Equal(0.0, p.Speed, "standing still");
                Check.Equal(cw.A, region.Coord(p.Position), "on the near kerb");
            }
            Check.Equal(3, crowd.Waits);
            // Walk.
            s.Clock = cw.WalkWith == SignalAxis.NorthSouth ? 0.5 : 20.5;
            Check.True(s.WalkOn(cw));
            for (int n = 0; n < 60 * 25; n++) { crowd.Step(Dt, near); s.Step(Dt); }
            Check.Equal(3, crowd.Crossings, "all three crossed");
            for (int i = 0; i < 3; i++)
            {
                var p = crowd.People[i];
                Check.False(region.Tile(p.Position).IsRoad(), $"walker {i} off the road");
                Check.True((p.Position - cw.KerbB).Length < (p.Position - cw.KerbA).Length, $"walker {i} on the far side");
            }
        }

        public void TestPacesAreRealisticAndSomePeopleJog()
        {
            var city = NewCity();
            var paces = city.Crowd.People.Select(p => p.Pace / 12.8).ToList();
            Check.True(paces.All(v => v >= 1.15 && v <= 3.4), "every pace between a stroll and a jog");
            int joggers = paces.Count(v => v > 2.5);
            Check.True(joggers >= 2 && joggers <= paces.Count / 2, $"{joggers} joggers of {paces.Count}");
            double strollers = paces.Where(v => v < 2.5).Average();
            Check.Near(1.4, strollers, 0.15, "strollers average about 1.4 m/s");
            // They really move at their pace.
            var before = city.Crowd.People.Select(p => p.Position).ToList();
            for (int n = 0; n < 60; n++) city.Crowd.Step(Dt, city.PlayerPosition);
            for (int i = 0; i < city.Crowd.People.Count; i++)
            {
                var p = city.Crowd.People[i];
                if (p.Mode != PedestrianMode.Walk || p.Errand != PedestrianErrand.None) continue;
                if ((p.Position - before[i]).Length > 300) continue;   // moved nearer the player (big map)
                Check.LessOrEqual((p.Position - before[i]).Length, p.Pace * 1.0 + 1, "no faster than their pace");
            }
        }

        public void TestKerbsideSlotsLeaveTheLanesAndJunctionsClear()
        {
            var k = Kerbside.For(region, null);
            var s = TrafficSignals.For(region);
            Check.Greater(k.Slots.Count, 300, "kerb slots across the city");
            Check.Greater(k.Slots.Count(x => x.Used), k.Slots.Count / 4, "about half are used");
            foreach (var slot in k.Slots)
            {
                Check.Equal(TileKind.Road, region.Tile(slot.Position), "slot on the road");
                Check.Equal(-1, s.JunctionAt(slot.Position), "not in a junction");
                foreach (var j in s.Junctions)
                {
                    var b = j.Box;
                    var grown = new Rect(b.MinX - 128, b.MinY - 128, b.Width + 256, b.Height + 256);
                    Check.False(grown.Contains(slot.Position), $"slot by {j.Name}");
                }
            }
            // A lane point on the same street sits well clear of a parked car.
            var route = region.DrivingRoute(new TileCoord(40, 37), new TileCoord(56, 37));
            var lane = StreetLanes.Lane(region, route);
            double yLane = lane[3].Y;
            double yc = region.RectOf(40, 40, 36, 37).Center.Y;
            Check.Near(yc - StreetLanes.Lane2, yLane, 1e-6, "eastbound lane right of the centre line");
            Check.Greater(StreetLanes.KerbOffset(2) - StreetLanes.Lane2 - 15 - 15, 20, "room between the lane and the kerb");
        }

        /// <summary>Kerbside cars fill in around the player, traffic drives past without hitting them, and one can be
        /// taken (car theft rules as before).</summary>
        public void TestKerbsideCarsStayPutUnderTrafficAndCanBeTaken()
        {
            var start = new SpawnPoint(region.Center(new TileCoord(50, 36)), 0);
            var city = NewCity(parking: true, traffic: 14, start: start);
            Check.Greater(city.Life.Parking.Count, 8, "kerbside cars around the player");
            var slots = city.Life.Parking.Active.Select(a => (a.vehicle, pos: city.Vehicles[a.vehicle].State.Position)).ToList();
            Run(city, 60);
            int moved = slots.Count(x => (city.Vehicles[x.vehicle].State.Position - x.pos).Length > 20);
            Check.LessOrEqual(moved, 1, $"{moved} kerbside cars were knocked by traffic");
            // Walk up to one and take it.
            var target = slots[0];
            var at = city.Vehicles[target.vehicle].State;
            city.Teleport(at.Position + new Vec2(Math.Sin(at.Heading), -Math.Cos(at.Heading)) * -40, at.Heading);
            city.Foot = new VehicleState(at.Position + new Vec2(0, 0) + Vec2.Unit(at.Heading + Math.PI / 2) * 30, at.Heading);
            var events = city.Step(VehicleInput.Idle, new CityActions(enterExit: true), Dt);
            Check.True(events.Any(e => e.Kind == CityEventKind.Entered && e.Stolen), "taking a parked car is theft");
            Run(city, 1);
            Check.False(city.IsKerbside(target.vehicle), "a taken car leaves the kerbside list");
        }

        public void TestTheHarborLoopStopsAreAtTheKerb()
        {
            var line = BusLines.HarborLoop(region);
            Check.NotNull(line);
            Check.Equal(8, line.Stops.Count);
            foreach (var stop in line.Stops)
            {
                Check.Equal(TileKind.Road, region.Tile(stop.Position), $"{stop.Name} on the road");
                var door = region.Tile(stop.Door);
                Check.True(door == TileKind.Sidewalk || door == TileKind.Plaza, $"{stop.Name} door on the footpath ({door})");
            }
            for (int i = 0; i < line.Stops.Count; i++)
            {
                var a = line.Stops[i].Tile;
                var b = line.Stops[(i + 1) % line.Stops.Count].Tile;
                Check.NotNull(region.DrivingRoute(a, b), $"leg {i}");
            }
        }

        /// <summary>A bus drives the loop, pulls in at its stops and people get on and off.</summary>
        public void TestABusServesItsStopsInOrder()
        {
            var city = NewCity(buses: 1);
            Check.Equal(1, city.BusCount);
            var bus = city.Traffic.First(t => t.Bus != null);
            int first = bus.Bus.Next;
            var stopped = new List<int>();
            for (int i = 0; i < 60 * 240 && stopped.Count < 4; i++)
            {
                var ev = city.Step(VehicleInput.Idle, new CityActions(), Dt);
                foreach (var e in ev) if (e.Kind == CityEventKind.BusStopped) stopped.Add(e.Id);
            }
            Check.GreaterOrEqual(stopped.Count, 3, $"bus stops served: {stopped.Count}");
            for (int i = 0; i < stopped.Count; i++) Check.Equal((first + i) % 8, stopped[i], "in order");
            Check.Equal(stopped.Count, city.Life.BusStops);
            var busCar = city.Vehicles[bus.Vehicle];
            Check.Equal(VehicleID.Bus, busCar.Model);
            Check.False(region.Tile(busCar.State.Position).IsSolid());
        }

        /// <summary>Boarding through the crowd API: walkers near the door go in and ride; riders get off at a stop.</summary>
        public void TestBoardingAndAlighting()
        {
            var city = NewCity();
            var crowd = city.Crowd;
            var door = crowd.People[0].Position;
            for (int i = 0; i < 3; i++) { var p = crowd.People[i]; p.Position = door + new Vec2(i * 10, 0); p.Target = p.Position; crowd.People[i] = p; }
            int on = crowd.Board(door, 100, 2);
            Check.Equal(2, on);
            for (int n = 0; n < 120; n++) crowd.Step(Dt, city.PlayerPosition);
            Check.Equal(2, crowd.People.Count(p => p.Errand == PedestrianErrand.Riding && p.Mode == PedestrianMode.Inside));
            var elsewhere = region.Center(new TileCoord(100, 20));
            int off = crowd.Alight(elsewhere, city.PlayerPosition, 2);
            Check.Equal(2, off);
            Check.Equal(2, crowd.People.Count(p => p.Mode == PedestrianMode.Walk && (p.Position - elsewhere).Length < 1));
        }

        /// <summary>Running a red in front of a patrol adds a little heat; with nobody watching it's free.</summary>
        public void TestRunningARedInFrontOfAPatrolAddsHeat()
        {
            foreach (bool watched in new[] { false, true })
            {
                var j = Find(TrafficSignals.For(region), "Harbor Avenue & Zenith Avenue", out _);
                double yc = region.RectOf(j.Col0, j.Col0, j.Row0, j.Row1).Center.Y - StreetLanes.Lane2;
                var start = new SpawnPoint(new Vec2(j.Box.MinX - 260, yc), 0);
                var city = NewCity(start: start, car: VehicleID.Vesper);
                city.Pursuit.Patrols.Clear();
                if (watched)
                    city.Pursuit.Patrols.Add(new Patrol(77, new VehicleState(new Vec2(j.Box.MaxX + 80, yc + 100), Math.PI)) { Parked = true });
                city.Life.Signals.Clock = 2;   // east-west red
                city.CurrentVehicle.State.Velocity = new Vec2(300, 0);
                bool ran = false;
                for (int i = 0; i < 90; i++)
                {
                    var ev = city.Step(new VehicleInput(throttle: 1), new CityActions(), Dt);
                    if (ev.Any(e => e.Kind == CityEventKind.RanRedLight)) { ran = true; Check.Equal(watched, ev.First(e => e.Kind == CityEventKind.RanRedLight).Flag); }
                }
                Check.True(ran, "the red was run");
                Check.Equal(1, city.Life.RedLightsRun);
                if (watched) Check.Near(StreetLife.RedLightHeat, city.Pursuit.Heat.Points, 1.0, "small heat when seen");
                else Check.Near(0, city.Pursuit.Heat.Points, 1e-9, "no heat unseen");
            }
        }

        /// <summary>The Swift-era city is untouched: no street life unless asked for.</summary>
        public void TestStreetLifeIsOptIn()
        {
            var c = new City(region, GameCoreSpawns.SafehouseRoad, VehicleID.Vesper, seed: 7, traffic: 4);
            Check.Null(c.Life);
            Check.False(c.Pursuit.Tactics);
            Check.Null(c.Crowd.Signals);
            Check.True(c.Crowd.People.All(p => p.Pace == 0));
            var copy = NewCity(parking: true, buses: 1).Clone();
            Check.NotNull(copy.Life);
            Check.True(ReferenceEquals(copy.Crowd.Signals, copy.Life.Signals), "the clone's crowd shares the clone's signals");
        }
    }
}

namespace NeonCore.Tests
{
    /// <summary>The live game's setup (Bootstrap.NewCity + EnableStreetLife): two minutes of driving around with
    /// everything on stays sane.</summary>
    public sealed class Round5LiveCityTests
    {
        public void TestTheFullStreetLifeCityRunsCleanly()
        {
            var region = District.PortAurora;
            var city = new City(region, GameCoreSpawns.SafehouseRoad, VehicleID.Vesper, seed: 7,
                                parked: District.RegionParked, pickups: District.RegionPickups, dealer: District.RegionDealer, traffic: 14);
            city.EnableStreetLife();
            Check.Equal(2, city.BusCount);
            Check.Greater(city.Life.Parking.Count, 5);
            // Drive with an autopilot across town (the player's car), past signals, kerbside cars and buses.
            var pilot = Autopilot.Create(region, city.PlayerPosition, region.Zones[ZoneID.SatelliteDiner].Rect.Center, 300);
            int busStops = 0, redsHeld = 0;
            for (int i = 0; i < 60 * 120; i++)
            {
                var car = city.CurrentVehicle;
                var input = car != null && pilot != null ? pilot.Input(car.State) : VehicleInput.Idle;
                var ev = city.Step(input, new CityActions(), VehicleDynamics.FixedStep);
                foreach (var e in ev) if (e.Kind == CityEventKind.BusStopped) busStops++;
                if (city.Traffic.Exists(t => t.HeldBySignal)) redsHeld++;
            }
            foreach (var v in city.Vehicles)
                if (!v.Retired) Check.False(region.Tile(v.State.Position).IsSolid(), $"vehicle {v.Id} ({v.Model}) inside a wall");
            foreach (var p in city.Crowd.People)
                if (p.IsOut) Check.False(region.Tile(p.Position).IsSolid(), $"walker {p.Id} inside a wall");
            Check.Greater(busStops, 2, "buses served stops");
            Check.Greater(redsHeld, 60, "traffic held at reds");
            Check.Greater(city.Crowd.Waits, 0, "people waited at crosswalks");
            Check.Greater(city.Life.Parking.Count, 5, "kerbside cars kept around the player");
            Check.LessOrEqual(city.Life.Parking.Count, Kerbside.MaxCars);
            Check.Equal(2, city.BusCount, "both buses still running");
            Check.Less(city.Vehicles.Count, 1 + District.RegionParked.Count + 14 + 2 + Kerbside.MaxCars + 2, "kerbside cars are recycled, not piled up");
        }

        /// <summary>Allocation per step with street life on (printed for the report; the bound is loose).</summary>
        public void TestStreetLifeStepAllocatesLittle()
        {
            var region = District.PortAurora;
            long Measure(bool life)
            {
                var city = new City(region, GameCoreSpawns.SafehouseRoad, VehicleID.Vesper, seed: 7,
                                    parked: District.RegionParked, pickups: District.RegionPickups, dealer: District.RegionDealer, traffic: 14);
                if (life) city.EnableStreetLife();
                for (int i = 0; i < 600; i++) city.Step(new VehicleInput(throttle: 0.3), new CityActions(), VehicleDynamics.FixedStep);
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 600; i++) city.Step(new VehicleInput(throttle: 0.3), new CityActions(), VehicleDynamics.FixedStep);
                return (GC.GetAllocatedBytesForCurrentThread() - a0) / 600;
            }
            long before = Measure(false), after = Measure(true);
            Console.WriteLine($"    alloc per step: Swift-era city {before} B, with street life {after} B");
            Check.Less(after, before + 4000, "street life adds little per step");
        }
    }
}
