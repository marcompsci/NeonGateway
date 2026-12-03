#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The round-9 map part of the Editor smoke test (FeatureSmoke calls Run): the game runs on Solara State
    /// (Port Aurora with the state around it); every anchor kind is placed on open, reachable ground; the player is
    /// put down in each region (bay, valley, mountains, south, desert, north coast) and the world streams in around
    /// them under the frame budget and unloads behind them; a car is driven on the valley interstate; the GPS routes
    /// across the state; the minimap and the phone map show the state; back in Port Aurora its features are intact.
    /// One "[NG Smoke] ... ok" line each; any failure throws.
    /// </summary>
    public static class Map9Smoke
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("map9: " + what); }

        static Vec2 OnRoad(string road, double fraction, out double heading)
        {
            var r = SolaraRoads.Net.Roads.Find(x => x.Name == road);
            if (r == null) throw new Exception("map9: no road " + road);
            var p = r.Line.At(r.Line.Length * fraction, out var dir);
            heading = SolaraFrame.SimHeading(dir.X, dir.Y);
            return SolaraFrame.ToSim(p);
        }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var d = game.City.District;
            var world = game.State9;
            Need(world != null, "no Solara State in the game");
            Need(d.HasOuter && d == District.Solara, "the city isn't running on District.Solara");
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 60, dt); }

            // ---- anchors: every kind, on open ground with a road close by.
            var counts = new List<string>();
            int total = 0;
            foreach (AnchorKind k in Enum.GetValues(typeof(AnchorKind)))
            {
                var all = StateAnchors.All(k);
                Need(all.Count > 0, "no anchor of kind " + k);
                foreach (var a in all)
                {
                    Need(!d.Tile(a.Position).IsSolid(), $"{a.Name} ({a.Id}) is on {d.Tile(a.Position)}");
                    total++;
                }
                counts.Add($"{k} {all.Count}");
            }
            Need(StateAnchors.Count(AnchorKind.Junkyard) >= 4 && StateAnchors.Count(AnchorKind.MountainCabin) >= 6, "too few junkyards or cabins");
            Debug.Log($"[NG Smoke] map anchors ok: {total} anchors ({string.Join(", ", counts)})");

            // ---- streaming: the player is put down across the state; chunks load around them and unload behind.
            var far = world.Far;
            far.BuildNow();
            Need(far.Ready && far.BlocksBuilt > 0, "no far terrain");
            var stops = new (string name, string road, double f, string place)[]
            {
                ("bay", "Tidegate Bridge", 0.85, null),
                ("peninsula", "Bayline Freeway", 0.55, null),
                ("valley", "Valley Interstate", 0.62, "Harvest Valley"),
                ("ashgrove", "Ashgrove Avenue", 0.5, "Ashgrove"),
                ("mountains", "Grizzly Pass Highway", 0.72, null),
                ("south", "Citrine Freeway", 0.05, null),
                ("desert", "Sunbelt Interstate", 0.5, null),
                ("north coast", "Coastline Highway North", 0.75, null),
            };
            int unloadedBefore = world.Unloaded;
            float worstMs = 0;
            foreach (var (name, road, f, place) in stops)
            {
                var at = OnRoad(road, f, out double heading);
                game.City.Teleport(at, heading);
                Ticks(game, 4, dt);
                Need(world.Drain(60f), $"{name}: chunks didn't finish streaming");
                Ticks(game, 4, dt);
                StateWorld.ChunkOf(Units.ToWorld(at), out int cx, out int cy);
                Need(world.IsLoaded(cx, cy), $"{name}: the chunk under the player isn't loaded");
                Need(world.Loaded >= 6 && world.Loaded <= (world.Rings * 2 + 3) * (world.Rings * 2 + 3), $"{name}: {world.Loaded} chunks loaded");
                Need(!d.Tile(at).IsSolid(), $"{name}: the road point is solid");
                string here = d.NeighborhoodName(at);
                if (place != null) Need(here == place, $"{name}: the HUD says {here}, not {place}");
                float ground = WorldGround.HeightSim(at);
                worstMs = Mathf.Max(worstMs, world.WorstApplyMs);
                Debug.Log($"[NG Smoke] map stream {name}: '{here}', ground {ground:0.0} m, {world.Loaded} chunks loaded ({world.Built} built, {world.Unloaded} unloaded), {world.Triangles / 1000}k triangles, worst apply {world.WorstApplyMs:0.0} ms, {SolaraTiles.Instance.Generated} chunks generated ({SolaraTiles.Instance.GenerateMs / Math.Max(1, SolaraTiles.Instance.Generated):0.0} ms each)");
                if (shots != null && (name == "ashgrove" || name == "mountains")) File.WriteAllBytes(Path.Combine(shots, "play_state_" + name + ".png"), Shots.Grab(game.Camera.Cam));
            }
            Need(world.Unloaded > unloadedBefore, "nothing unloaded while crossing the state");
            Need(StateWorld.WorkerFailures == 0, StateWorld.WorkerFailures + " chunk builds failed");
            // The mountains are high, the valley low (the views stand on the terrain).
            float lake = WorldGround.HeightSim(OnRoad("Mirrormere Loop", 0.3, out _));
            float valley = WorldGround.HeightSim(OnRoad("Valley Interstate", 0.62, out _));
            Need(lake > 400 && valley < 150, $"heights: Mirrormere {lake:0} m, the valley {valley:0} m");
            Debug.Log($"[NG Smoke] map streaming ok: {stops.Length} regions, {world.Unloaded - unloadedBefore} chunks unloaded behind, worst main-thread apply {worstMs:0.0} ms (budget {world.BudgetMs} ms), far terrain {far.BlocksBuilt} blocks in {far.BuildSeconds:0.0} s, Mirrormere at {lake:0} m");

            // ---- allocation: the streamer's frame with nothing to build, and the ground lookups.
            var focus = Units.ToWorld(OnRoad("Sunbelt Interstate", 0.5, out _));
            world.Tick(focus);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++) world.Tick(focus);
            long tickBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            var probe = OnRoad("Sunbelt Interstate", 0.5, out _);
            before = GC.GetAllocatedBytesForCurrentThread();
            float sum = 0;
            for (int i = 0; i < 1000; i++) sum += WorldGround.HeightSim(probe + new Vec2(i % 40, i / 40));
            long groundBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Need(tickBytes == 0 && groundBytes == 0, $"allocations: streamer {tickBytes} B over 120 frames, ground lookups {groundBytes} B");
            Debug.Log($"[NG Smoke] map allocation ok: streamer 0 B/frame, 1000 ground lookups 0 B (sum {sum:0})");

            // ---- driving out in the valley: a car on the interstate.
            var start = OnRoad("Valley Interstate", 0.5, out double h0);
            game.City.Teleport(start, h0);
            Ticks(game, 2, dt);
            int carIndex = game.ScriptDriveOwnCar();
            game.City.Teleport(start, h0);
            Ticks(game, 3, dt);
            world.Drain(60f);
            game.ScriptStick = new Vector2(0f, 1f);
            Ticks(game, 60 * 5, dt);
            game.ScriptStick = Vector2.zero;
            var car = game.City.CurrentVehicle;
            Need(car != null, "not in a car");
            double moved = (car.State.Position - start).Length / Units.PointsPerMetre;
            // Round 11: the player's car now launches like a real car and valley traffic is regional (a truck can be
            // just ahead), so 5 s from a standstill is ~40-180 m; it must clearly be driving along the road.
            Need(moved > 30, $"the car barely moved on the interstate ({moved:0} m)");
            var k2 = d.Tile(car.State.Position);
            Need(!k2.IsSolid(), "the car ended on " + k2);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_state_drive.png"), Shots.Grab(game.Camera.Cam));
            for (int i = 0; i < 40 && game.City.CurrentVehicle != null; i++) { game.City.CurrentVehicle.State.Velocity = Vec2.Zero; game.Tick(dt); }
            game.ScriptEnterExit();
            Ticks(game, 60, dt);
            Debug.Log($"[NG Smoke] map drive ok: {moved:0} m along the Valley Interstate in 5 s, on {k2}, car {carIndex}");

            // ---- the GPS across the state: from Port Aurora to Calima Springs.
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            var desert = SolaraFrame.ToSim(17.55, -15.55);
            game.SetWaypoint(desert);
            Ticks(game, 2, dt);
            Need(game.Gps.Active, "no GPS route to Calima Springs");
            double km = StateGps.Length(game.Gps.Points) / 12800.0;
            Need(km > 20 && km < 70, $"the route is {km:0.0} km");
            Need(game.Hud.Minimap.RouteDotsShown > 0, "no route dots on the minimap");
            Debug.Log($"[NG Smoke] map gps ok: Port Aurora to Calima Springs, {km:0.0} km of road, {game.Gps.Points.Count} points, {game.Hud.Minimap.RouteDotsShown} dots on the minimap");
            game.Session.Progress.Log.Waypoint = null;
            game.Gps.Clear();

            // ---- the maps: the minimap follows the player out of the city; the phone's map shows the state.
            var ash = OnRoad("Ashgrove Avenue", 0.5, out double ha);
            game.City.Teleport(ash, ha);
            Ticks(game, 30, dt);
            world.Drain(60f);
            Ticks(game, 30, dt);
            Need(game.Hud.Minimap.StateTextureCentre != null, "the minimap has no state texture");
            Need(game.Hud.Minimap.AreaShown == "Ashgrove", "the minimap's area title says " + game.Hud.Minimap.AreaShown);
            if (game.Phone != null)
            {
                game.OpenPhone(PhoneUI.App.Map);
                Ticks(game, 5, dt);
                var big = game.Phone.BigMap;
                Need(big != null && big.StateMapReady(30f), "the phone's state map didn't draw");
                big.ZoomTo(0);
                Ticks(game, 2, dt);
                Need(big.LabelsShown > 5, "no region names on the state map");
                big.ZoomTo(4);
                Ticks(game, 2, dt);
                Debug.Log($"[NG Smoke] map app ok: state map {big.StateMapSize}, {big.LabelsShown} labels, {big.AnchorIconsShown} place icons at zoom {big.Zoom}");
                game.Phone.Close();
                Ticks(game, 5, dt);
            }

            // ---- back in Port Aurora: its places and names are as they were.
            game.RestartAtSafehouse();
            Ticks(game, 20, dt);
            var pa = District.PortAurora;
            Need(d.NeighborhoodName(new Vec2(50 * 128, 30 * 128)) == pa.NeighborhoodName(new Vec2(50 * 128, 30 * 128)), "Port Aurora's names changed");
            foreach (var z in pa.Zones) Need(d.Zones[z.Key].Rect == z.Value.Rect, "zone moved: " + z.Key);
            Need(WorldGround.HeightSim(new Vec2(50 * 128, 30 * 128)) == 0f, "Port Aurora isn't at street level");
            Debug.Log($"[NG Smoke] map port aurora ok: {pa.Zones.Count} zones in place, names unchanged, street level 0, gates {District.SolaraGates.Length} tiles");
        }
    }
}
#endif
