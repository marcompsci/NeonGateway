using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 4: the Port Aurora region (the docks map embedded in a 120 × 64 city).</summary>
    public sealed class RegionTests
    {
        readonly District region = District.PortAurora;
        readonly District docks = District.PortAuroraDocks;

        public void TestRegionSizeAndTheDocksSitUnchangedInside()
        {
            Check.Equal(120, region.Cols);
            Check.Equal(64, region.Rows);
            Check.True(region.IsLarge, "the region uses the big-map traffic and crowd paths");
            Check.Greater(region.Cols * region.Rows, 3 * docks.Cols * docks.Rows - 1, "at least three times the docks");
            int changed = 0;
            for (int r = 1; r < docks.Rows; r++)
                for (int c = 0; c < 36; c++)
                {
                    var t = new TileCoord(c, r);
                    var rt = District.FromDocks(t);
                    if (docks.Tile(t) != region.Tile(rt)) changed++;
                    // Same world position for the same tile.
                    Check.Equal(docks.Center(t), region.Center(rt));
                }
            Check.Equal(0, changed, "docks tiles west of column 36 are unchanged");
            Check.Equal("Port Aurora Docks", region.Embeds);
        }

        public void TestEveryDrivableTileIsReachableFromTheSafehouse()
        {
            var safe = region.Coord(region.Zones[ZoneID.Safehouse].Rect.Center);
            var reachable = region.Reachable(safe);
            int drivable = 0;
            for (int r = 0; r < region.Rows; r++)
                for (int c = 0; c < region.Cols; c++)
                    if (!region.Tile(new TileCoord(c, r)).IsSolid())
                    {
                        drivable++;
                        Check.True(reachable.Contains(new TileCoord(c, r)), $"tile {c},{r} is cut off");
                    }
            Check.Equal(drivable, reachable.Count);
        }

        public void TestEveryZoneSitsOnDrivableTilesAndTheDocksZonesKeepTheirPlace()
        {
            foreach (var zone in region.Zones.Values)
            {
                double t = region.TileSize;
                for (double y = zone.Rect.MinY + t / 2; y < zone.Rect.MaxY; y += t)
                    for (double x = zone.Rect.MinX + t / 2; x < zone.Rect.MaxX; x += t)
                        Check.False(region.Tile(new Vec2(x, y)).IsSolid(), $"{zone.Name} covers a solid tile");
            }
            foreach (var kv in docks.Zones) Check.Equal(kv.Value.Rect, region.Zones[kv.Key].Rect, kv.Key.ToString());
            foreach (var z in new[] { ZoneID.HeightsPark, ZoneID.AuroraPlaza, ZoneID.SatelliteDiner, ZoneID.SundialPier, ZoneID.GullLookout })
                Check.True(region.Zones.ContainsKey(z), z.ToString());
        }

        public void TestNeighbourhoodNames()
        {
            // The docks names still answer at the docks places.
            Check.Equal("The Alleys", region.NeighborhoodName(region.Zones[ZoneID.LanternAlleyDrop].Rect.Center));
            Check.Equal("The Docks", region.NeighborhoodName(region.Center(District.FromDocks(16, 45))));
            Check.Equal("Downtown", region.NeighborhoodName(region.Center(District.FromDocks(14, 29))));
            Check.Equal("Hillside", region.NeighborhoodName(region.Center(District.FromDocks(20, 5))));
            Check.Equal("East Harbor", region.NeighborhoodName(region.Center(District.FromDocks(30, 25))));
            // The new city.
            Check.Equal("Lantern Heights", region.NeighborhoodName(region.Center(new TileCoord(12, 5))));
            Check.Equal("Ember Hill", region.NeighborhoodName(region.Center(new TileCoord(50, 20))));
            Check.Equal("Paloma Hills", region.NeighborhoodName(region.Center(new TileCoord(86, 10))));
            Check.Equal("Aurora Center", region.NeighborhoodName(region.Zones[ZoneID.AuroraPlaza].Rect.Center));
            Check.Equal("Brisa Boulevard", region.NeighborhoodName(region.Center(new TileCoord(80, 36))));
            Check.Equal("Harborline Expressway", region.NeighborhoodName(region.Center(new TileCoord(70, 47))));
            Check.Equal("Ironside Terminal", region.NeighborhoodName(region.Zones[ZoneID.IronsideGate].Rect.Center));
            Check.Equal("Brightwater Wharf", region.NeighborhoodName(region.Zones[ZoneID.WharfMarket].Rect.Center));
            Check.Equal("Gull Point", region.NeighborhoodName(region.Zones[ZoneID.GullLookout].Rect.Center));
            Check.Equal("Sundial Beach", region.NeighborhoodName(region.Zones[ZoneID.SundialPier].Rect.Center));
        }

        public void TestTheExpresswayIsDividedAndDrivenOnTheRight()
        {
            // Two carriageways with a solid median between the crossings.
            for (int c = 42; c <= 95; c++)
            {
                if (c == 58 || c == 59 || c == 82 || c == 83) continue;
                Check.True(region.Tile(new TileCoord(c, 46)).IsSolid(), $"median at {c}");
                Check.Equal(-1, region.Flow(new TileCoord(c, 44)));
                Check.Equal(1, region.Flow(new TileCoord(c, 48)));
            }
            Check.Equal(0, docks.Flow(new TileCoord(10, 20)), "the docks map has no one-way roads");
            // Routes keep to their own carriageway: east on the south side, west on the north side.
            var east = region.DrivingRoute(new TileCoord(40, 47), new TileCoord(96, 47));
            var west = region.DrivingRoute(new TileCoord(96, 44), new TileCoord(40, 44));
            Check.NotNull(east);
            Check.NotNull(west);
            int wrongEast = 0, wrongWest = 0;
            for (int i = 1; i < east.Count; i++)
                if (region.Flow(east[i]) * (east[i].Col - east[i - 1].Col) < 0) wrongEast++;
            for (int i = 1; i < west.Count; i++)
                if (region.Flow(west[i]) * (west[i].Col - west[i - 1].Col) < 0) wrongWest++;
            Check.Equal(0, wrongEast);
            Check.Equal(0, wrongWest);
            Check.True(east.Count(t => t.Row >= 47 && t.Row <= 48) > 40, "eastbound uses the south carriageway");
            Check.True(west.Count(t => t.Row >= 44 && t.Row <= 45) > 40, "westbound uses the north carriageway");
        }

        public void TestRampsAndCrossingsConnectTheExpressway()
        {
            // North ramps onto the westbound side, south ramps off the eastbound side, two signalled crossings.
            foreach (int c in new[] { 50, 74 }) Check.True(region.Tile(new TileCoord(c, 43)).IsRoad(), $"ramp {c}");
            foreach (int c in new[] { 66, 90 }) Check.True(region.Tile(new TileCoord(c, 49)).IsRoad(), $"ramp {c}");
            foreach (int c in new[] { 58, 82 })
                for (int r = 42; r <= 51; r++) Check.False(region.Tile(new TileCoord(c, r)).IsSolid(), $"crossing {c},{r}");
        }

        public void TestSpawnsAndPickupsAreOnOpenGround()
        {
            var seen = new HashSet<Vec2>();
            foreach (var p in District.RegionParked)
            {
                var at = region.Center(p.Tile) + p.Offset;
                Check.False(region.Tile(at).IsSolid(), $"{p.Model} at {p.Tile}");
                Check.False(region.Tile(p.Tile).IsRoad() && p.Tile.Row >= 43 && p.Tile.Row <= 49, "nothing parks on the expressway");
                foreach (var other in seen) Check.Greater((other - at).Length, 40, $"{p.Tile} too close to another car");
                seen.Add(at);
            }
            Check.Greater(District.RegionParked.Count, District.DocksParked.Count + 10);
            foreach (var p in District.RegionPickups) Check.False(region.Tile(p.Tile).IsSolid(), $"{p.Weapon} at {p.Tile}");
            Check.Equal(region.Center(District.RegionDealer), docks.Center(District.DocksDealer));
            Check.Equal(Buildings.AllIn(docks).Count, Buildings.AllIn(region).Count, "the docks doors work in the region");
        }

        public void TestStreetsAreNamedAndLanduseCoversTheBuildings()
        {
            int roads = 0, named = 0;
            for (int r = 0; r < region.Rows; r++)
                for (int c = 0; c < region.Cols; c++)
                {
                    var t = new TileCoord(c, r);
                    var k = region.Tile(t);
                    if (k == TileKind.Road || k == TileKind.Highway)
                    {
                        roads++;
                        if (region.StreetAt(t) != null) named++;
                    }
                    if (k == TileKind.Building) Check.NotEqual('.', region.Landuse(t), $"building {c},{r} has no style");
                    if (k == TileKind.Sand) Check.Equal('Y', region.Landuse(t));
                }
            Check.Greater(named, roads * 0.95, $"{named} of {roads} road tiles named");
            foreach (var s in region.Streets) Check.False(string.IsNullOrEmpty(s.Name));
            Check.Equal("Brisa Boulevard", region.StreetAt(new TileCoord(80, 36)));
            Check.Equal("Tidewater Drive", region.StreetAt(new TileCoord(98, 30)));
            Check.Equal('.', docks.Landuse(new TileCoord(5, 5)));
        }

        public void TestTheCityRunsOnTheRegion()
        {
            var city = new City(region, GameCoreSpawns.SafehouseRoad, VehicleID.Vesper, seed: 7,
                                parked: District.RegionParked, pickups: District.RegionPickups, dealer: District.RegionDealer, traffic: 14);
            Check.Equal(1 + District.RegionParked.Count + 14, city.Vehicles.Count);
            var input = new VehicleInput(throttle: 0.6);
            for (int i = 0; i < 60 * 30; i++) city.Step(input, new CityActions(), VehicleDynamics.FixedStep);
            foreach (var v in city.Vehicles)
                if (!v.Retired) Check.False(region.Tile(v.State.Position).IsSolid(), $"vehicle {v.Id} inside a wall");
            foreach (var p in city.Crowd.People)
                if (p.IsOut) Check.False(region.Tile(p.Position).IsSolid(), $"walker {p.Id} inside a wall");
        }

        public void TestTheChallengeFitsTheClockOnTheRegion()
        {
            for (int week = 0; week < 6; week++)
            {
                var def = StreetChallenge.Def(week, region);
                Check.Equal(StreetChallenge.CheckpointCount, def.Objectives.Count);
                var ghost = StreetChallenge.Rival(def, region);
                Check.Less(ghost.Duration, StreetChallenge.TimeLimit - 10, $"week {week}: Nova took {ghost.Duration:0.0}s");
            }
            // The docks route is what it always was (the region's stops aren't on the docks map).
            Check.True(StreetChallenge.Route(3).All(z => docks.Zones.ContainsKey(z)));
        }
    }
}
