using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 11 state life: climbable state towns (pooled climb grid, a hedge-and-house lot on the state),
    /// regional traffic respawns, state-town parking, and the tile prefetch an arrival waits for.</summary>
    public sealed class StateLife11Tests
    {
        const double dt = VehicleDynamics.FixedStep;
        const double M = ClimbMap.M;
        static District S => District.Solara;

        // MARK: Phase 16

        public void TestStreamedChunksReuseTheClimbGrid()
        {
            var map = new ClimbMap();
            map.Add(new Rect(0, 0, 40 * M, 40 * M), 0, 9, ClimbKind.Building);   // the city stays
            int cellsCity = map.Cells;
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < 40; i++)
                    map.Add(new Rect((100 + i * 15) * M, 0, 12 * M, 10 * M), 120, 128, ClimbKind.Building, 1000000 + round);
                Check.Equal(40, map.CountOf(1000000 + round));
                Check.Near(128, map.SurfaceAt(new Vec2(106 * M, 5 * M), 128.1), 1e-9, "stands on a state roof (absolute heights)");
                Check.Equal(40, map.RemoveOwner(1000000 + round));
                Check.Equal(cellsCity, map.Cells, "the chunk's grid cells go back to the pool");
            }
            // Warm: adding and removing the same chunk again allocates nothing.
            for (int i = 0; i < 40; i++) map.Add(new Rect((100 + i * 15) * M, 0, 12 * M, 10 * M), 120, 128, ClimbKind.Building, 7);
            map.RemoveOwner(7);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 40; i++) map.Add(new Rect((100 + i * 15) * M, 0, 12 * M, 10 * M), 120, 128, ClimbKind.Building, 7);
            map.RemoveOwner(7);
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "a reloaded chunk allocates nothing");
            Check.Near(9, map.SurfaceAt(new Vec2(5 * M, 5 * M), 9.1), 1e-9, "the city's block is untouched");
        }

        /// <summary>A state house as the chunk builder registers it: the house's building tile is solid from the yard,
        /// the walls stand 1.2 m inside the tile's edge, the eaves at 5.2 m. Run at it from the lawn, jump, climb.</summary>
        public void TestClimbAStateHouseFromItsYard()
        {
            var d = S;
            // A lawn tile with a building tile east of it, in a state suburb.
            TileCoord yard = default; bool found = false;
            var town = Array.Find(SolaraTowns.All, t => t.Kind == TownKind.Suburb && !SolaraFrame.InPortAuroraKm(t.CX, t.CY));
            var centre = d.Coord(SolaraFrame.ToSim(town.CX, town.CY));
            for (int r = centre.Row - 30; r < centre.Row + 30 && !found; r++)
                for (int c = centre.Col - 30; c < centre.Col + 30 && !found; c++)
                {
                    var k = d.Tile(new TileCoord(c, r));
                    if (k.IsSolid() || k.IsRoad() || d.Tile(new TileCoord(c - 1, r)).IsSolid()) continue;
                    if (d.Tile(new TileCoord(c + 1, r)) == TileKind.Building) { yard = new TileCoord(c, r); found = true; }
                }
            Check.True(found, "a yard beside a house in " + town.Name);
            var tile = d.RectOf(new TileCoord(yard.Col + 1, yard.Row));
            double x0 = tile.MinX / M + 1.2, x1 = tile.MaxX / M - 1.2, y0 = tile.MinY / M + 1.2, y1 = tile.MaxY / M - 1.2;
            var map = new ClimbMap();
            map.Add(R(x0, y0, x1, y1), -1, 5.2, ClimbKind.Building, 1000001);
            var body = new Parkour(map, d);
            var at = new Vec2(d.Center(yard).X - 3 * M, (y0 + y1) * 0.5 * M);
            var s = new VehicleState(at, 0);
            body.Reset(at, 0);
            double stamina = 1;
            var east = new Vec2(1, 0);
            bool climbing = false, onRoof = false;
            for (int i = 0; i < 60 * 14 && !onRoof; i++)
            {
                double x = s.Position.X / M;
                bool jump = body.State == MoveState.Ground && body.Height < 0.5 && x > tile.MinX / M - 1.0;
                var input = new MoveInput { Stick = east, JumpPressed = jump, Jump = jump };
                body.Step(ref s, input, dt, ref stamina);
                climbing |= body.State == MoveState.Climb || body.State == MoveState.WallRun || body.State == MoveState.Hang;
                onRoof = body.State == MoveState.Ground && body.Height > 5;
            }
            Check.True(climbing, $"started up the wall (state {body.State}, {s.Position.X / M - x0:0.0} m from the wall)");
            Check.True(onRoof, $"up on the house (state {body.State}, height {body.Height:0.0})");
        }

        static Rect R(double x0, double y0, double x1, double y1) => new Rect(x0 * M, y0 * M, (x1 - x0) * M, (y1 - y0) * M);

        // MARK: Phase 17

        public void TestRespawnsTakeTheRegionsCars()
        {
            var valley = SolaraFrame.ToSim(7.0, -2.7);
            var mix = StateDensity.At(valley);
            Check.Equal(VehicleID.Ridgeback, RegionalTraffic.ModelFor(valley, VehicleID.Ridgeback, 5), "a valley truck stays a truck");
            int fits = 0;
            for (uint i = 0; i < 20; i++) if (Array.IndexOf(mix.Cars, RegionalTraffic.ModelFor(valley, VehicleID.Vesper, i)) >= 0) fits++;
            Check.Equal(20, fits, "a city coupe respawning in the valley becomes a valley car");
            var pa = new Vec2(50 * 128, 30 * 128);
            Check.Equal(VehicleID.Vesper, RegionalTraffic.ModelFor(pa, VehicleID.Vesper, 3), "Port Aurora keeps its traffic");
            var rich = StateDensity.At(SolaraFrame.ToSim(12.1, -14.08));
            var exotic = RegionalTraffic.ModelFor(rich, VehicleID.Ridgeback, 9);
            Check.True(Array.IndexOf(rich.Cars, exotic) >= 0, "the mansion hills get their cars");
        }

        static City SolaraCity(int traffic = 10) =>
            new City(S, GameCoreSpawns.SafehouseRoad, VehicleID.Vesper, seed: 7, parked: District.RegionParked,
                     pickups: District.RegionPickups, dealer: District.RegionDealer, traffic: traffic);

        static Vec2 TownStreet(StateTown t)
        {
            var at = SolaraFrame.ToSim(t.AvenueX, t.AvenueY);
            var c = S.Coord(at);
            for (int r = 0; r < 12; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                        if (S.Tile(new TileCoord(c.Col + dx, c.Row + dy)) == TileKind.Road) return S.Center(new TileCoord(c.Col + dx, c.Row + dy));
            return at;
        }

        public void TestFarTrafficComesBackAsValleyCars()
        {
            var city = SolaraCity();
            city.EnableStreetLife();
            for (int i = 0; i < 30; i++) city.Step(VehicleInput.Idle, default, dt);
            var farm = Array.Find(SolaraTowns.All, t => t.Kind == TownKind.FarmTown);
            var at = TownStreet(farm);
            city.Teleport(at, 0);
            var mix = StateDensity.At(at);
            for (int i = 0; i < 120; i++) city.Step(VehicleInput.Idle, default, dt);
            Check.Greater(city.RegionalSwaps, 0, "some traffic changed model on the way back");
            int local = 0, near = 0;
            foreach (var t in city.Traffic)
            {
                var v = city.Vehicles[t.Vehicle];
                if ((v.State.Position - at).Length > TrafficRules.StrayDistance) continue;
                near++;
                if (Array.IndexOf(mix.Cars, v.Model) >= 0) local++;
            }
            Check.Greater(near, 0, "traffic came back near the player");
            Check.Equal(near, local, $"every car around {farm.Name} is from the farm mix");
        }

        public void TestStateTownsGetParkedCars()
        {
            var city = SolaraCity(4);
            city.EnableStreetLife();
            city.EnableStateParking();
            var town = Array.Find(SolaraTowns.All, t => t.Kind == TownKind.Suburb && !SolaraFrame.InPortAuroraKm(t.CX, t.CY));
            var at = TownStreet(town);
            // Arrival generated the chunks around (the parking never generates any itself).
            var g = SolaraFrame.ToGeo(at);
            int cx = (int)Math.Floor((g.X - SolaraFrame.WestKm) * 100 / StateChunk.N), cy = (int)Math.Floor((SolaraFrame.NorthKm - g.Y) * 100 / StateChunk.N);
            for (int y = cy - 1; y <= cy + 1; y++) for (int x = cx - 1; x <= cx + 1; x++) SolaraTiles.Instance.Get(x, y);
            city.Teleport(at, 0);
            int vehicles = city.Vehicles.Count;
            for (int i = 0; i < 240; i++) { city.Step(VehicleInput.Idle, default, dt); city.StepStateParking(); }
            var k = city.StateParked;
            Check.Greater(k.Parked, 3, $"cars parked along {town.Name}'s streets ({k.Slots} slots seen)");
            Check.LessOrEqual(k.Parked, StateParking.MaxCars);
            var mix = StateDensity.At(at);
            for (int n = 0; n < k.Parked; n++)
            {
                var v = city.Vehicles[k.VehicleAt(n)];
                var tile = S.Coord(v.State.Position);
                Check.Equal(TileKind.Road, S.Tile(tile), "parked on a street tile");
                Check.True(Array.IndexOf(mix.Cars, v.Model) >= 0, "a local car");
                Check.Greater((v.State.Position - at).Length, StateParking.MinSpawn - 1, "not dropped on the player");
            }
            // Budgeted: the pool never grows past its size, and a warm step allocates nothing.
            Check.LessOrEqual(city.Vehicles.Count - vehicles, StateParking.MaxCars);
            for (int i = 0; i < 10; i++) city.StepStateParking();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 30; i++) city.StepStateParking();
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "a parking step allocates nothing");
            // Driving one off frees its slot.
            int taken = k.VehicleAt(0);
            city.Vehicles[taken].State = new VehicleState(city.Vehicles[taken].State.Position + new Vec2(300, 0), 0);
            city.StepStateParking();
            Check.False(k.IsParked(taken), "a shoved car is an ordinary street car now");
        }

        public void TestParkingNeverGeneratesChunks()
        {
            var city = SolaraCity(2);
            city.EnableStateParking();
            // Somewhere far from anything generated so far: the desert's far corner.
            var at = SolaraFrame.ToSim(SolaraFrame.EastKm - 1.0, SolaraFrame.SouthKm + 1.0);
            city.Teleport(at, 0);
            int before = SolaraTiles.Instance.Generated;
            for (int i = 0; i < 20; i++) city.StepStateParking();
            Check.Equal(before, SolaraTiles.Instance.Generated, "parking only reads chunks that exist");
        }
    }
}
