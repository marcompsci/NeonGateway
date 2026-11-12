using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>The district/map parts of Swift ContentValidationTests (the mission ones wait for MissionDef).</summary>
    public class ContentValidationTests
    {
        readonly District district = District.PortAuroraDocks;

        public void TestMapIsTheSizeWeExpect()
        {
            Check.Equal(40, district.Cols);
            Check.Equal(48, district.Rows);
            Check.Equal(40 * 48, district.Tiles.Count);
        }

        public void TestEveryDrivableTileIsReachableFromTheSafehouse()
        {
            var safe = district.Coord(district.Zones[ZoneID.Safehouse].Rect.Center);
            var reachable = district.Reachable(safe);
            var drivable = new HashSet<TileCoord>();
            for (int r = 0; r < district.Rows; r++)
                for (int c = 0; c < district.Cols; c++)
                    if (!district.Tile(new TileCoord(c, r)).IsSolid()) drivable.Add(new TileCoord(c, r));
            Check.True(drivable.SetEquals(reachable), "every road, alley and dock tile should connect");
        }

        public void TestEveryZoneSitsOnDrivableTilesOnly()
        {
            foreach (var zone in district.Zones.Values)
            {
                double t = district.TileSize;
                for (double y = zone.Rect.MinY + t / 2; y < zone.Rect.MaxY; y += t)
                    for (double x = zone.Rect.MinX + t / 2; x < zone.Rect.MaxX; x += t)
                        Check.False(district.Tile(new Vec2(x, y)).IsSolid(), $"{zone.Name} covers a solid tile");
            }
        }

        public void TestTileLookupMatchesTheMapStrings()
        {
            Check.Equal(TileKind.Building, district.Tile(new TileCoord(0, 0)));
            Check.Equal(TileKind.Water, district.Tile(new TileCoord(5, 47)));
            Check.Equal(TileKind.Road, district.Tile(new TileCoord(5, 20)));
            Check.Equal(TileKind.Road, district.Tile(new TileCoord(20, 1)));
            // World point in the lower-left tile is row 47.
            Check.Equal(new TileCoord(0, 47), district.Coord(new Vec2(10, 10)));
            // Off the map counts as solid.
            Check.True(district.Tile(new TileCoord(-1, 20)).IsSolid());
        }

        /// <summary>Every north-south street runs on up the hill to Ridge Road.</summary>
        public void TestNoNorthDeadEnds()
        {
            foreach (int col in new[] { 2, 10, 18, 26, 34 })
                for (int row = 1; row <= 20; row++)
                    Check.True(district.Tile(new TileCoord(col, row)).IsRoad(), $"col {col} row {row}");
            // Harbor Avenue, Signal Street and Tide Road carry on east past Neon Row.
            foreach (int row in new[] { 20, 28, 35 })
                for (int col = 1; col <= 35; col++)
                    Check.True(district.Tile(new TileCoord(col, row)).IsRoad(), $"row {row} col {col}");
        }

        public void TestSolidsNearOnlyReturnsNearbyWalls()
        {
            var road = district.Center(new TileCoord(12, 20));
            Check.Equal(0, district.Solids(road, 15).Count);
            var besideBuilding = new Vec2(district.RectOf(new TileCoord(12, 19)).Center.X,
                                          district.RectOf(new TileCoord(12, 20)).MaxY - 5);
            Check.Equal(1, district.Solids(besideBuilding, 15).Count);
        }

        public void TestNeighborhoodNames()
        {
            Check.Equal("The Alleys", district.NeighborhoodName(district.Zones[ZoneID.LanternAlleyDrop].Rect.Center));
            // MissionDef.coldCrate.start is the centre of tile (16, 45); inlined until missions are ported.
            Check.Equal("The Docks", district.NeighborhoodName(district.Center(new TileCoord(16, 45))));
            Check.Equal("Downtown", district.NeighborhoodName(district.Center(new TileCoord(14, 29))));
            Check.Equal("Hillside", district.NeighborhoodName(district.Center(new TileCoord(20, 5))));
            Check.Equal("East Harbor", district.NeighborhoodName(district.Center(new TileCoord(30, 25))));
        }

        public void TestEscapeStartsInsideTheCustomsYard()
        {
            // MissionDef.tideLineRun.start is the centre of tile (21, 41); inlined until missions are ported.
            Check.True(district.Zones[ZoneID.CustomsYard].Rect.Contains(district.Center(new TileCoord(21, 41))));
        }

        /// <summary>Port-only: the autopilot drives a route through real physics without getting stuck
        /// (stands in for the mission autopilot runs until missions are ported).</summary>
        public void TestAutopilotReachesTheSafehouseFromPier9()
        {
            var spec = VehicleSpec.Vesper;
            var car = new VehicleState(district.Center(new TileCoord(16, 45)), Math.PI / 2);
            var target = district.Zones[ZoneID.Safehouse].Rect.Center;
            var pilot = Autopilot.Create(district, car.Position, target);
            Check.NotNull(pilot);
            const double dt = VehicleDynamics.FixedStep;
            bool arrived = false;
            for (int n = 0; n < 60 * 60 && !arrived; n++)
            {
                car = VehicleDynamics.Step(car, pilot.Input(car), spec, dt);
                car = Collision.Resolve(car, spec.Radius, district.Solids(car.Position, spec.Radius)).State;
                arrived = district.Zones[ZoneID.Safehouse].Rect.Contains(car.Position);
            }
            Check.True(arrived, "the autopilot should reach the Safehouse within a minute");
        }

        public void TestDrivingRouteKeepsOffWallsAndIsDeterministic()
        {
            var a = district.Coord(district.Center(new TileCoord(16, 45)));
            var b = district.Coord(district.Zones[ZoneID.Safehouse].Rect.Center);
            var route = district.DrivingRoute(a, b);
            Check.NotNull(route);
            Check.Equal(a, route.First());
            Check.Equal(b, route.Last());
            Check.True(route.All(c => !district.Tile(c).IsSolid()));
            Check.True(route.SequenceEqual(district.DrivingRoute(a, b)));
            Check.GreaterOrEqual(route.Count - 1, district.PathLength(a, b) ?? int.MaxValue);
        }
    }
}
