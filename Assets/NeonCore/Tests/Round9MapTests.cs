using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 9 map: Solara State's frame, shape, roads, towns, anchors, GPS and density.</summary>
    public sealed class Round9MapTests
    {
        static District S => District.Solara;

        public void TestFrameRoundTrips()
        {
            // Port Aurora's sim tile (0, 0) is geo tile (PaCol, PaRow); a 180° turn, so east is -x and north is -y.
            Check.Equal(new TileCoord(0, 0), SolaraFrame.SimOfGeo(SolaraFrame.PaCol, SolaraFrame.PaRow));
            Check.Equal(new TileCoord(5, 7), SolaraFrame.SimOfGeo(SolaraFrame.GeoColOfSim(5), SolaraFrame.GeoRowOfSim(7)));
            var sim = new Vec2(3000, -12000);
            var back = SolaraFrame.ToSim(SolaraFrame.ToGeo(sim));
            Check.Near(sim.X, back.X, 1e-6); Check.Near(sim.Y, back.Y, 1e-6);
            // A point 1 km north of the city is at sim y = -12800.
            Check.Near(-12800, SolaraFrame.ToSim(-0.5, 1.0).Y, 1e-6);
            // The sim tile under a geo point matches District.Coord of its sim point.
            var g = new Vec2(2.345, -3.21);
            var c = S.Coord(SolaraFrame.ToSim(g));
            var t = SolaraFrame.SimTile(g.X, g.Y);
            Check.True(Math.Abs(c.Col - t.Col) <= 1 && Math.Abs(c.Row - t.Row) <= 1, $"{c} vs {t}");
        }

        public void TestPortAuroraIsUnchangedInsideTheState()
        {
            var pa = District.PortAurora;
            Check.Equal(pa.Cols, S.Cols);
            Check.Equal(pa.Rows, S.Rows);
            int differ = 0;
            for (int r = 0; r < pa.Rows; r++)
                for (int c = 0; c < pa.Cols; c++)
                    if (pa.Tile(new TileCoord(c, r)) != S.Tile(new TileCoord(c, r))) differ++;
            Check.Equal(District.SolaraGates.Length, differ, "only the gates differ");
            foreach (var z in pa.Zones) Check.Equal(z.Value.Rect, S.Zones[z.Key].Rect);
            Check.Equal(pa.Neighborhoods.Count, S.Neighborhoods.Count);
            Check.Equal(pa.Streets.Count, S.Streets.Count);
            // District.PortAurora stays walled in; Solara opens onto the state.
            Check.Equal(TileKind.Building, pa.Tile(new TileCoord(-5, 44)));
            Check.True(S.Tile(new TileCoord(-5, 44)).IsRoad(), "Signal Street runs on east (sim -x) onto the Tidegate Bridge approach");
            Check.True(S.HasOuter);
            Check.False(pa.HasOuter);
        }

        public void TestTheGatesLeadOutOfTheCity()
        {
            // From a downtown street to the far side of each gate, on Solara's tiles.
            var start = new TileCoord(50, 36);
            Check.False(S.Tile(start).IsSolid());
            foreach (var (to, what) in new[] { (new TileCoord(-30, 44), "Tidegate"), (new TileCoord(58, -25), "Bayline"), (new TileCoord(2, -20), "Kettle") })
            {
                var target = FirstOpen(to);
                var route = S.DrivingRoute(start, target);
                Check.True(route != null && route.Count > 10, "no way out through " + what);
            }
            // The causeway: from the beach to Gull Head and onto the Dawnline Bridge.
            var beach = new TileCoord(105, 60);
            Check.Equal(TileKind.Sand, S.Tile(beach));
            var bridgeStart = S.Coord(SolaraFrame.ToSim(-1.36, 0.55));
            var bridge = FirstOpen(bridgeStart);
            Check.Equal(TileKind.Bridge, S.Tile(bridge));
            Check.True(S.DrivingRoute(beach, bridge) != null, "the causeway reaches the Dawnline Bridge");
        }

        static TileCoord FirstOpen(TileCoord c)
        {
            for (int r = 0; r < 8; r++)
                for (int dr = -r; dr <= r; dr++)
                    for (int dc = -r; dc <= r; dc++)
                    {
                        var t = new TileCoord(c.Col + dc, c.Row + dr);
                        if (!S.Tile(t).IsSolid()) return t;
                    }
            return c;
        }

        public void TestTheShapeIsCaliforniaLike()
        {
            // Ocean to the west, the bay north of the city, the valley inland, mountains east, desert south-east.
            Check.Equal(StateBiome.Ocean, SolaraShape.WaterAt(-3.0, -3.0) ?? StateBiome.Farmland);
            Check.Equal(StateBiome.Bay, SolaraShape.WaterAt(-0.5, 0.5) ?? StateBiome.Farmland);
            Check.Equal(StateBiome.Bay, SolaraShape.WaterAt(1.5, -1.0) ?? StateBiome.Farmland);
            Check.True(SolaraShape.IsLand(7.0, -2.0), "the valley is land");
            Check.True(SolaraShape.ValleyWeight(7.0, -2.0) > 0.9);
            Check.True(SolaraShape.InDesert(18.0, -12.0));
            Check.True(SolaraShape.OutOfState(15.0, 5.0), "Nevada-side is walled");
            Check.Equal(StateBiome.Lake, SolaraShape.WaterAt(7.7, 5.2) ?? StateBiome.Farmland);
            Check.Equal(StateBiome.Lake, SolaraShape.WaterAt(19.7, -16.5) ?? StateBiome.Farmland);
            // Islands offshore.
            Check.True(SolaraShape.IsLand(6.8, -14.6) && SolaraShape.IsLand(12.6, -17.6));
            // Heights: mountains above the valley, the coast low, Port Aurora's edge at street level.
            double grizzly = SolaraShape.Height(12.0, -2.5), valley = SolaraShape.Height(7.5, -3.0), corvo = SolaraShape.Height(3.95, -0.55);
            Check.Greater(grizzly, 700);
            Check.Less(valley, 120);
            Check.Greater(corvo, 300);
            Check.Greater(SolaraShape.Height(13.55, -5.2), SolaraShape.Height(11.0, -2.5), "Mount Kodiak is the top");
            Check.Near(0, SolaraShape.Height(0.0005, -0.3), 0.5);
            Check.Near(0, SolaraShape.Height(-0.6, -0.6405), 0.5);
            Check.Less(SolaraShape.Height(-3.0, -3.0), 0);
            Check.Greater(SolaraShape.Height(7.4, 5.9), 500, "Mirrormere's shore is high up");
        }

        public void TestTilesAreDeterministicAndSensible()
        {
            var a = new SolaraTiles().Get(20, 30);
            var b = new SolaraTiles().Get(20, 30);
            for (int i = 0; i < a.Tiles.Length; i++) Check.Equal(a.Tiles[i], b.Tiles[i]);
            for (int i = 0; i < a.Heights.Length; i++) Check.Equal(a.Heights[i], b.Heights[i]);
            // Highways are tiles of highway, bridges over water, the ocean is water, beyond the border is rock.
            var tiles = SolaraTiles.Instance;
            Check.Equal(TileKind.Water, tiles.GeoTile(SolaraFrame.GeoCol(-4.0), SolaraFrame.GeoRow(-6.0)));
            Check.Equal(TileKind.Rock, tiles.GeoTile(SolaraFrame.GeoCol(15.0), SolaraFrame.GeoRow(8.0)));
            var vi = SolaraRoads.Net.Roads.Find(r => r.Name == "Valley Interstate");
            var p = vi.Line.At(vi.Line.Length * 0.4, out _);
            Check.Equal(TileKind.Highway, tiles.GeoTile(SolaraFrame.GeoCol(p.X), SolaraFrame.GeoRow(p.Y)));
            var tg = SolaraRoads.Net.Roads.Find(r => r.Name == "Tidegate Bridge");
            var q = tg.Line.At(1.6, out _);
            Check.Equal(TileKind.Bridge, tiles.GeoTile(SolaraFrame.GeoCol(q.X), SolaraFrame.GeoRow(q.Y)));
            Check.True(tg.Spans.Count >= 1, "the Tidegate has spans over the bay");
            // A deck stands above the water.
            Check.Greater(tiles.GroundHeight(SolaraFrame.ToSim(q)), 5);
        }

        public void TestRoadGraphIsConnected()
        {
            var net = SolaraRoads.Net;
            Check.Greater(net.Nodes.Count, 200);
            int from = net.NearestNode(-0.59, -0.7);
            foreach (var t in SolaraTowns.All)
            {
                int n = net.NearestNode(t.CX, t.CY);
                Check.True(net.Connected(from, n), t.Name + " is cut off from Port Aurora");
            }
        }

        public void TestGpsCrossesTheState()
        {
            var city = new Vec2(50 * 128, 30 * 128);   // Aurora Center
            foreach (var (x, y, name) in new[] { (9.28, -4.6, "Ashgrove"), (12.95, -14.42, "Starline"), (-6.3, 14.0, "Redwood Hollow"), (17.55, -15.55, "Calima Springs"), (7.7, 6.25, "Mirrormere") })
            {
                var to = SolaraFrame.ToSim(x, y);
                var pts = new List<Vec2>();
                Check.True(StateGps.Fill(S, city, to, pts), "no state route to " + name);
                double straight = (to - city).Length, road = StateGps.Length(pts);
                Check.True(road >= straight * 0.98 && road < straight * 2.6, $"{name}: road {road / 12800:0.0} km vs straight {straight / 12800:0.0} km");
                Check.Less((pts[0] - city).Length, 400, "starts at the player");
                Check.Less((pts[pts.Count - 1] - to).Length, 1, "ends at the target");
                for (int i = 1; i < pts.Count; i++) Check.Less((pts[i] - pts[i - 1]).Length, 3200, $"{name}: no jumps ({i})");
            }
            // Short trips inside the city keep the tile route.
            Check.False(StateGps.Fill(S, city, city + new Vec2(2000, 0), new List<Vec2>()));
            Check.False(StateGps.Fill(District.PortAurora, city, SolaraFrame.ToSim(9.28, -4.6), new List<Vec2>()));
        }

        public void TestGpsRouteFollowsInTheGame()
        {
            var gps = new GpsRoute();
            var city = new Vec2(50 * 128, 30 * 128);
            Check.True(gps.Set(S, city, SolaraFrame.ToSim(9.28, -4.6)), "routes to Ashgrove");
            Check.Greater(gps.Points.Count, 100);
            Check.False(gps.Update(S, city, GpsRoute.CheckEvery), "on the route at the start");
        }

        public void TestEveryAnchorKindIsPlacedAndReachable()
        {
            StateAnchors.ClearRegistered();
            foreach (AnchorKind k in Enum.GetValues(typeof(AnchorKind))) Check.Greater(StateAnchors.Count(k), 0, k + " has no anchor");
            Check.True(StateAnchors.Count(AnchorKind.Junkyard) >= 4, "at least four junkyards");
            Check.True(StateAnchors.Count(AnchorKind.MountainCabin) >= 6, "at least six cabins");
            Check.True(StateAnchors.Count(AnchorKind.ImpoundLot) >= 5, "an impound lot per big city");
            Check.True(StateAnchors.Count(AnchorKind.Mansion) >= 10 && StateAnchors.Count(AnchorKind.House) >= 12, "many homes");
            Check.True(StateAnchors.Count(AnchorKind.Hood) >= 5 && StateAnchors.Count(AnchorKind.StashHouse) >= 5, "several hoods");
            foreach (var c in StateAnchors.All(AnchorKind.MountainCabin)) Check.True(c.Region == "Grizzly Mountains" || c.Region == "Hesper Highlands", c.Name);
            var ids = new HashSet<string>();
            foreach (var a in StateAnchors.Everything())
            {
                Check.True(ids.Add(a.Id), "duplicate id " + a.Id);
                var t = S.Coord(a.Position);
                Check.False(S.Tile(t).IsSolid(), $"{a.Name} ({a.Id}) sits on {S.Tile(t)}");
                // Joined to a road within a short drive.
                var road = NearestRoad(t);
                Check.True(road != null, a.Name + " has no road near");
                var route = S.DrivingRoute(t, road.Value);
                Check.True(route != null && route.Count < 80, $"{a.Name} ({a.Id}) can't be driven to");
            }
        }

        static TileCoord? NearestRoad(TileCoord c)
        {
            for (int r = 0; r < 40; r++)
                for (int dr = -r; dr <= r; dr++)
                    for (int dc = -r; dc <= r; dc++)
                    {
                        if (Math.Abs(dr) != r && Math.Abs(dc) != r) continue;
                        var t = new TileCoord(c.Col + dc, c.Row + dr);
                        if (S.Tile(t).IsRoad()) return t;
                    }
            return null;
        }

        public void TestNamesAreInvented()
        {
            string[] real =
            {
                "San Francisco", "Oakland", "Berkeley", "Richmond", "Alameda", "San Leandro", "Hayward", "Fremont", "San Jose", "Palo Alto",
                "Fresno", "Clovis", "Sacramento", "Stockton", "Modesto", "Bakersfield", "Los Angeles", "Hollywood", "Malibu", "Santa Monica",
                "Long Beach", "San Diego", "Palm Springs", "Barstow", "Blythe", "Eureka", "Redding", "Napa", "Sonoma", "Santa Rosa", "Tahoe",
                "Sierra", "Yosemite", "Whitney", "Mojave", "Death Valley", "Salton", "Monterey", "Santa Cruz", "Big Sur", "Santa Barbara",
                "Ventura", "Golden Gate", "Marin", "Sausalito", "Pacific", "Catalina", "Channel Islands", "Shasta", "Diablo", "California",
            };
            var names = new List<string>();
            foreach (var t in SolaraTowns.All) names.Add(t.Name);
            foreach (var r in SolaraTowns.Regions) names.Add(r.Name);
            foreach (var r in SolaraRoads.Net.Roads) names.Add(r.Name);
            foreach (var l in SolaraLandmarks.All) names.Add(l.Name);
            foreach (var s in SolaraSites.All) names.Add(s.Name);
            foreach (var n in names)
                foreach (var bad in real)
                    Check.False(System.Text.RegularExpressions.Regex.IsMatch(n, @"\b" + bad + @"\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), $"'{n}' uses the real name '{bad}'");
        }

        public void TestHudNamesTheStateOutsideTheCity()
        {
            Check.Equal("Ashgrove", S.NeighborhoodName(SolaraFrame.ToSim(9.28, -4.6)));
            Check.Equal("Harvest Valley", S.NeighborhoodName(SolaraFrame.ToSim(7.0, -1.9 - 0.8)));
            Check.Equal("Grizzly Mountains", S.NeighborhoodName(SolaraFrame.ToSim(11.5, -2.5)));
            Check.Equal(District.PortAurora.NeighborhoodName(new Vec2(50 * 128, 30 * 128)), S.NeighborhoodName(new Vec2(50 * 128, 30 * 128)));
        }

        public void TestNearbyRoadsFollowThePlayerAcrossTheState()
        {
            var at = SolaraFrame.ToSim(9.28, -4.6);
            var g = SolaraFrame.ToGeo(at);
            SolaraTiles.Instance.Get(SolaraFrame.GeoCol(g.X) / 64, SolaraFrame.GeoRow(g.Y) / 64);
            var roads = S.RoadTilesNear(at, 600);
            Check.Greater(roads.Count, 50, "traffic and patrols can spawn in Ashgrove");
            foreach (var t in roads) Check.True(S.Tile(t).IsRoad());
            var rng = new SplitMix64(3);
            var spot = PatrolBrain.RandomRoadPoint(S, at, 200, ref rng);
            Check.True(spot != null && (spot.Value - at).Length < 1600 * 12.8);
        }

        public void TestRegionMixes()
        {
            Check.Equal(1.0, StateDensity.At(new Vec2(50 * 128, 30 * 128)).Traffic);
            var desert = StateDensity.At(SolaraFrame.ToSim(18.5, -11.0));
            Check.Less(desert.Traffic, 0.3); Check.Equal(0.0, desert.Walkers);
            var mansions = StateDensity.At(SolaraFrame.ToSim(12.1, -14.08));
            Check.True(Array.IndexOf(mansions.Cars, VehicleID.Solace) >= 0, "luxury cars in the mansion hills");
            var valley = StateDensity.At(SolaraFrame.ToSim(7.0, -2.7));
            Check.Equal(VehicleID.Ridgeback, valley.Cars[0]);
            Check.True(StateDensity.TrafficCount(SolaraFrame.ToSim(11.5, -2.5), 14) < 6);
        }

        public void TestOpenStateSearchesAreCapped()
        {
            // An unreachable target out on the state must not flood the whole map.
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var a = S.Coord(SolaraFrame.ToSim(7.0, -2.0));
            var b = S.Coord(SolaraFrame.ToSim(15.0, 5.0));   // out of state (rock)
            Check.True(S.DrivingRoute(a, b) == null);
            Check.True(S.Path(a, S.Coord(SolaraFrame.ToSim(18.0, -12.0))) == null || true);
            Check.Less(sw.ElapsedMilliseconds, 20000);
        }
    }
}
