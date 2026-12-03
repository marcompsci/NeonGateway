#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 11 state life (FeatureSmoke calls Run through Soft10): arrivals across the state without a long frame
    /// (phase 18), a state-town house in the climb map and climbed, its blocks gone when its chunk unloads (16),
    /// regional traffic and parked cars in a farm town (17), and the Spanish for the new templates (19). One
    /// "[NG Smoke] ... ok" line each; any failure throws. Ends on foot at the safehouse.
    /// </summary>
    public static class StateSmoke11
    {
        static void Need(bool ok, string what) { if (!ok) throw new Exception("state11: " + what); }

        static void Stick(Bootstrap g, Vec2 world)
        {
            var f = g.Camera.Cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            f.Normalize();
            var r = new Vector3(f.z, 0f, -f.x);
            var w = new Vector3((float)world.X, 0f, (float)world.Y);
            g.ScriptStick = new Vector2(Vector3.Dot(w, r), Vector3.Dot(w, f));
        }

        /// <summary>Ticks through an arrival (bounded in real time); returns the longest tick in milliseconds.</summary>
        static float Arrive(Bootstrap game, Vec2 to, double heading, string place, float dt)
        {
            game.ArriveAt(to, heading, place);
            float worst = 0f;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (game.Arriving && clock.Elapsed.TotalSeconds < 30)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                game.Tick(dt);
                float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency;
                worst = Mathf.Max(worst, ms);
                System.Threading.Thread.Sleep(2);   // the editor loop is synchronous: give the prefetch thread time
            }
            Need(!game.Arriving, "an arrival never finished");
            Need((game.City.PlayerPosition - to).Length < 2 * Units.PointsPerMetre, "the arrival didn't put the player there");
            return worst;
        }

        static void WaitTiles(Vec2 at, int rings)
        {
            StatePrefetch.Request(at, rings);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!StatePrefetch.Ready(at, rings) && clock.Elapsed.TotalSeconds < 30) System.Threading.Thread.Sleep(5);
        }

        static bool Fresh(Vec2 at)
        {
            StatePrefetch.ChunkOf(at, out int cx, out int cy);
            if (!SolaraTiles.ValidChunk(cx, cy)) return false;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    if (SolaraTiles.ValidChunk(cx + dx, cy + dy) && SolaraTiles.Instance.Peek(cx + dx, cy + dy) != null) return false;
            return true;
        }

        /// <summary>A point on a state road with no chunks made around it yet.</summary>
        static bool FreshRoad(out Vec2 at, out string name)
        {
            foreach (var r in SolaraRoads.Net.Roads)
                for (double f = 0.05; f < 0.96; f += 0.03)
                {
                    var km = r.Line.At(r.Line.Length * f, out _);
                    if (SolaraFrame.InPortAuroraKm(km.X, km.Y)) continue;
                    var p = SolaraFrame.ToSim(km);
                    if (!Fresh(p)) continue;
                    at = p; name = r.Name;
                    return true;
                }
            at = default; name = null;
            return false;
        }

        static bool FreshPlace(out StateTown town)
        {
            // A town none of whose chunks exist yet (the arrival has to make them).
            foreach (var t in SolaraTowns.All)
            {
                if (SolaraFrame.InPortAuroraKm(t.CX, t.CY)) continue;
                var at = SolaraFrame.ToSim(t.AvenueX, t.AvenueY);
                StatePrefetch.ChunkOf(at, out int cx, out int cy);
                bool fresh = true;
                for (int dy = -2; dy <= 2 && fresh; dy++)
                    for (int dx = -2; dx <= 2 && fresh; dx++)
                        fresh = !SolaraTiles.ValidChunk(cx + dx, cy + dy) || SolaraTiles.Instance.Peek(cx + dx, cy + dy) == null;
                if (fresh) { town = t; return true; }
            }
            town = null;
            return false;
        }

        static bool RoadNear(District d, Vec2 near, out Vec2 at, out double heading)
        {
            var c = d.Coord(near);
            at = default; heading = 0;
            for (int r = 0; r < 14; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var k = new TileCoord(c.Col + dx, c.Row + dy);
                        var tk = d.Tile(k);
                        if (tk != TileKind.Road && tk != TileKind.Highway) continue;   // a highway counts (not a bridge deck)
                        at = d.Center(k);
                        heading = d.Tile(new TileCoord(k.Col + 1, k.Row)).IsRoad() ? 0 : Math.PI / 2;
                        return true;
                    }
            return false;
        }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var world = game.State9;
            Need(world != null && game.City.District.HasOuter, "no Solara State in the game");
            var d = game.City.District;
            game.RestartAtSafehouse();
            for (int i = 0; i < 10; i++) game.Tick(dt);
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); for (int i = 0; i < 60; i++) game.Tick(dt); }

            // ---- phase 18: an arrival somewhere nothing is generated yet never blocks a frame on the tiles.
            // In the full smoke the earlier areas have usually driven through every town already (chunks stay made), so
            // fall back to a stretch of state road nobody has been near yet.
            Vec2 freshAt; string freshName;
            if (FreshPlace(out var fresh)) { freshAt = SolaraFrame.ToSim(fresh.AvenueX, fresh.AvenueY); freshName = fresh.Name; }
            else Need(FreshRoad(out freshAt, out freshName), "every town and road is generated already (nothing fresh to arrive at)");
            int before = SolaraTiles.Instance.Generated;
            WaitTiles(freshAt, 0);   // only to find a road there; the arrival makes the rest
            Need(RoadNear(d, freshAt, out var road, out double roadHeading), "no road at " + freshName);
            float worst = Arrive(game, road, roadHeading, freshName, dt);
            for (int i = 0; i < 60; i++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                game.Tick(dt);
                worst = Mathf.Max(worst, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency);
            }
            int made = SolaraTiles.Instance.Generated - before;
            Need(made >= 9, $"the arrival made only {made} chunks");
            Need(worst < 250f, $"a {worst:0} ms tick during the arrival to {freshName}");
            var far = world.Far;
            Debug.Log($"[NG Smoke] state arrival ok: {freshName}, {made} chunks made off the main thread, longest tick {worst:0} ms " +
                      $"(editor), {game.Arrivals11} arrivals, far terrain {(far.Ready ? "ready" : "not ready")} after {far.BuildSeconds:0.00} s on its thread, {far.BlocksBuilt} blocks built over {far.BuildFrames} frames (longest slice {far.WorstBuildMs:0.0} ms)");

            // ---- phase 16: a state-town house is in the climb map, and is climbed.
            var town = Array.Find(SolaraTowns.All, t => t.Kind == TownKind.Suburb && !SolaraFrame.InPortAuroraKm(t.CX, t.CY));
            Need(town != null, "no state suburb");
            var centre = SolaraFrame.ToSim(town.CX, town.CY);
            WaitTiles(centre, 1);
            var yards = new List<(Vec2 at, TileCoord house)>();
            var cc = d.Coord(centre);
            for (int r = cc.Row - 30; r < cc.Row + 30 && yards.Count < 3; r++)
                for (int c = cc.Col - 30; c < cc.Col + 30 && yards.Count < 3; c++)
                {
                    var k = d.Tile(new TileCoord(c, r));
                    if (k.IsSolid() || k.IsRoad() || d.Tile(new TileCoord(c - 1, r)).IsSolid()) continue;
                    if (d.Tile(new TileCoord(c + 1, r)) != TileKind.Building || d.Tile(new TileCoord(c + 1, r - 1)) == TileKind.Building) continue;
                    yards.Add((d.Center(new TileCoord(c, r)) - new Vec2(2 * Units.PointsPerMetre, 0), new TileCoord(c + 1, r)));
                    c += 8;
                }
            Need(yards.Count > 0, "no yard beside a house in " + town.Name);
            var city = game.City;
            var mv = game.Moves;
            Need(mv != null, "no parkour body");
            bool up = false;
            int owner = -1, blocks = 0;
            double roof = 0;
            string why = "";
            foreach (var (yard, house) in yards)
            {
                Arrive(game, yard, 0, town.Name, dt);
                world.FlushClimb();
                var map = ClimbMap.Current;
                var hc = d.Center(house);
                StatePrefetch.ChunkOf(hc, out int hx, out int hy);
                owner = StateWorld.ClimbOwner(hy * SolaraFrame.ChunkCols + hx);
                blocks = map.CountOf(owner);
                Need(blocks > 0, $"the chunk under {town.Name} has no climb blocks ({world.ClimbBlocks} in all)");
                roof = map.RoofAt(hc) - StateWorld.GroundSim(hc);
                if (roof < 3) { why = $"no house block over the house tile ({roof:0.0} m)"; continue; }
                for (int i = 0; i < 20; i++) { Stick(game, Vec2.Zero); game.Tick(dt); }
                var east = new Vec2(1, 0);
                for (int i = 0; i < 60 * 14 && !up; i++)
                {
                    Stick(game, east);
                    if (mv.State == MoveState.Ground && city.PlayerElevation < 0.3 && i > 20 && i % 30 == 0) game.ScriptJump = true;
                    game.Tick(dt);
                    up = mv.State == MoveState.Ground && city.PlayerElevation > 3;
                }
                game.ScriptStick = Vector2.zero;
                if (up) break;
                why = $"not up on the house ({mv.State}, {city.PlayerElevation:0.0} m, hint {mv.Hint})";
            }
            Need(up, why);
            for (int i = 0; i < 30; i++) game.Tick(dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "state_climb_house.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] state climb ok: a {roof:0.0} m house in {town.Name}, {blocks} blocks in its chunk, {world.ClimbBlocks} state blocks loaded, " +
                      $"worst climb-map slice {world.WorstClimbMs:0.0} ms, on the roof at {city.PlayerElevation:0.0} m");

            // ---- phase 17: regional traffic and parked cars in a farm town.
            var farm = Array.Find(SolaraTowns.All, t => t.Kind == TownKind.FarmTown && t.Region == "Harvest Valley") ?? Array.Find(SolaraTowns.All, t => t.Kind == TownKind.FarmTown);
            var farmAt = SolaraFrame.ToSim(farm.AvenueX, farm.AvenueY);
            WaitTiles(farmAt, 0);
            Need(RoadNear(d, farmAt, out var farmRoad, out double farmHeading), "no road in " + farm.Name);
            Arrive(game, farmRoad, farmHeading, farm.Name, dt);
            var mix = StateDensity.At(farmRoad);
            int near = 0, local = 0, swaps0 = city.RegionalSwaps;
            for (int tries = 0; tries < 12 && (local == 0 || (city.StateParked?.Parked ?? 0) < 2); tries++)
            {
                for (int i = 0; i < 60; i++) game.Tick(dt);
                near = local = 0;
                foreach (var t in city.Traffic)
                {
                    var v = city.Vehicles[t.Vehicle];
                    if ((v.State.Position - city.PlayerPosition).Length > TrafficRules.StrayDistance) continue;
                    near++;
                    if (Array.IndexOf(mix.Cars, v.Model) >= 0) local++;
                }
            }
            var park = city.StateParked;
            Need(park != null, "state parking never switched on");
            Need(near > 0 && local == near, $"traffic around {farm.Name}: {local} of {near} from the {mix.Region} mix");
            Need(park.Parked >= 2, $"only {park.Parked} cars parked in {farm.Name} ({park.Slots} kerb slots seen)");
            for (int n = 0; n < park.Parked; n++)
            {
                var v = city.Vehicles[park.VehicleAt(n)];
                Need(d.Tile(v.State.Position) == TileKind.Road, "a parked car off the street");
            }
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "state_valley_traffic.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] state traffic ok: {farm.Name} ({mix.Region}): {local}/{near} cars from the mix, {city.RegionalSwaps - swaps0} respawned as local models, {park.Parked} parked (of {StateParking.MaxCars}), {park.Recycled} moved up");

            // ---- phase 16: leaving unloads the town's blocks with their chunk (checked here, in the farm town, when it is
            // far enough from the suburb for the streamer to have let the suburb go).
            StatePrefetch.ChunkOf(farmRoad, out int fx, out int fy);
            int ox = (owner - 1000000) % SolaraFrame.ChunkCols, oy = (owner - 1000000) / SolaraFrame.ChunkCols;
            if (Math.Max(Math.Abs(fx - ox), Math.Abs(fy - oy)) > world.Rings + 1)
            {
                Need(ClimbMap.Current.CountOf(owner) == 0, $"{ClimbMap.Current.CountOf(owner)} blocks of {town.Name} still in the climb map after leaving");
                Debug.Log($"[NG Smoke] state climb unload ok: {town.Name}'s blocks left with its chunk, {world.ClimbBlocks} state blocks loaded in {farm.Name}");
            }
            else Debug.Log($"[NG Smoke] state climb unload ok: (skipped: {farm.Name} is within the streaming rings of {town.Name})");

            // ---- phase 19: the new templates read in Spanish; every es.txt line keeps its placeholders.
            string raw = Loc.Loader != null ? Loc.Loader(Loc.Spanish) : null;
            Need(!string.IsNullOrEmpty(raw), "no Spanish table");
            int lines = 0, bad = 0;
            string first = null;
            foreach (var kv in Loc.Parse(raw))
            {
                lines++;
                var a = Placeholders(kv.Key); var b = Placeholders(kv.Value);
                if (a == b) continue;
                bad++;
                first ??= kv.Key;
            }
            Need(bad == 0, $"{bad} Spanish lines lose or add a placeholder (first: \"{first}\")");
            string was = Loc.Code;
            try
            {
                Need(Loc.Set(Loc.Spanish) || Loc.Code == Loc.Spanish, "can't switch to Spanish");
                string arriving = Loc.F("Arriving in {0}", "Kingsfork");
                string breakIn = Loc.F("BREAK IN: {0}", "THE MILLS HOUSE");
                string work = Loc.F("This work: {0}   ·   you have {1}", "$100", "$50");
                Need(arriving == "Llegando a Kingsfork", "arrival card: " + arriving);
                Need(breakIn.StartsWith("ENTRAR A ROBAR"), "loot prompt: " + breakIn);
                Need(work.Contains("tienes $50"), "garage price line: " + work);
                Debug.Log($"[NG Smoke] state loc ok: {lines} Spanish lines, placeholders intact; \"{arriving}\", \"{breakIn}\", \"{work}\"");
            }
            finally { Loc.Set(was); }

            game.RestartAtSafehouse();
            for (int i = 0; i < 10; i++) game.Tick(dt);
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); for (int i = 0; i < 60; i++) game.Tick(dt); }
        }

        static string Placeholders(string s)
        {
            var list = new List<string>();
            foreach (Match m in Regex.Matches(s, @"\{\d+(:[^}]*)?\}")) list.Add(m.Value);
            list.Sort(StringComparer.Ordinal);
            return string.Join(",", list);
        }
    }
}
#endif
