#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The round-9 movement part of the Editor smoke test (FeatureSmoke calls Run), all through the live game loop
    /// (Bootstrap.Tick with scripted stick and JUMP): the climb map from the city builder, a running vault over a
    /// parked car, a fists-out vault that throws a punch, climbing a house to the roof, crossing two roofs and
    /// dropping to the street with a roll, turning on the spot, plant-and-turn, sprint stamina running out, and the
    /// allocation of the movement code. One "[NG Smoke] ... ok" line each; any failure throws.
    /// </summary>
    public static class MoveSmoke9
    {
        static void Need(bool ok, string what) { if (!ok) throw new Exception("movement9: " + what); }

        const double M = ClimbMap.M;

        /// <summary>The camera-relative script stick for a world direction (+y north).</summary>
        static void Stick(Bootstrap g, Vec2 world)
        {
            var f = g.Camera.Cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            f.Normalize();
            var r = new Vector3(f.z, 0f, -f.x);
            var w = new Vector3((float)world.X, 0f, (float)world.Y);
            g.ScriptStick = new Vector2(Vector3.Dot(w, r), Vector3.Dot(w, f));
        }

        static int Until(Bootstrap g, Func<bool> done, Func<Vec2> dir, int max, float dt, Action each = null)
        {
            int n = 0;
            while (!done() && n < max)
            {
                Stick(g, dir());
                each?.Invoke();
                g.Tick(dt);
                n++;
            }
            return n;
        }

        static bool Open(District d, ClimbMap map, Vec2 p) =>
            (d.Tile(p) == TileKind.Road || d.Tile(p) == TileKind.Sidewalk || d.Tile(p) == TileKind.Plaza) && map.RoofAt(p) < 0.6;

        /// <summary>A straight, open 18 m run near `p` (for the car vault).</summary>
        static bool Runway(District d, ClimbMap map, Vec2 p, out Vec2 start, out Vec2 dir)
        {
            start = p; dir = new Vec2(1, 0);
            for (int ring = 0; ring < 30; ring++)
                for (int k = 0; k < 16; k++)
                {
                    double ang = k * Math.PI / 8;
                    var s = p + Vec2.Unit(ang) * (ring * 6 * M);
                    for (int a = 0; a < 4; a++)
                    {
                        var dd = Vec2.Unit(a * Math.PI / 2);
                        bool ok = true;
                        for (double m = -1; m <= 18 && ok; m += 1) ok = Open(d, map, s + dd * (m * M)) && Open(d, map, s + dd * (m * M) + new Vec2(-dd.Y, dd.X) * (2.5 * M)) && Open(d, map, s + dd * (m * M) - new Vec2(-dd.Y, dd.X) * (2.5 * M));
                        if (!ok) continue;
                        start = s; dir = dd;
                        return true;
                    }
                }
            return false;
        }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            game.RestartAtSafehouse();
            for (int i = 0; i < 10; i++) game.Tick(dt);
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); for (int i = 0; i < 60; i++) game.Tick(dt); }
            var city = game.City;
            var mv = city.Moves;
            Need(mv != null && city.IsOnFoot, "no parkour body on foot");
            var map = mv.Map;
            var d = city.District;
            int builder = map.CountOf(0), fallback = map.CountOf(-1);
            Need(builder > 500, $"the city builder registered only {builder} climb blocks");
            int kinds = 0;
            var seenKind = new bool[8];
            for (int i = 0; i < map.Slots; i++) if (map[i].Live && !seenKind[(int)map[i].Kind]) { seenKind[(int)map[i].Kind] = true; kinds++; }
            Debug.Log($"[NG Smoke] climb map ok: {builder} blocks from the builders ({ClimbWorld.Registered} boxes), {fallback} fence tiles, {kinds} kinds");

            // ---- a running vault over a parked car, then a fists-out vault back that throws a punch
            // Street traffic or a parked car on the far side can block the landing, so try up to three runways.
            Vec2 run0 = default, runDir = default; double runHeading = 0; int car = -1, vaults = 0; bool overCar = false;
            var search = city.Foot.Position;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Need(Runway(d, map, search, out run0, out runDir), "no open runway for the car vault");
                runHeading = Math.Atan2(runDir.Y, runDir.X);
                car = city.ParkVehicle(VehicleID.Kestrel, run0 + runDir * (10 * M), runHeading + Math.PI / 2);
                city.PlaceOnFoot(run0, runHeading, 0);
                for (int i = 0; i < 5; i++) game.Tick(dt);
                vaults = mv.Vaults;
                overCar = false;
                int carNow = car;
                Until(game, () => mv.Vaults > vaults && mv.State == MoveState.Ground, () => runDir, 400, dt, () =>
                {
                    if (mv.State == MoveState.Ground && (city.Vehicles[carNow].State.Position - city.Foot.Position).Length < 4.3 * M) game.ScriptJump = true;
                    overCar |= mv.State == MoveState.Vault && mv.OverCar;
                });
                if (mv.Vaults > vaults && overCar) break;
                Debug.Log($"[NG Smoke] vault attempt {attempt + 1} missed ({mv.State}); trying another runway");
                for (int i = 0; i < 60 && mv.State != MoveState.Ground; i++) game.Tick(dt);
                search = run0 + new Vec2(-runDir.Y, runDir.X) * (40 * M) + runDir * (20 * M * (attempt + 1));
            }
            Need(mv.Vaults > vaults && overCar, $"no vault over the car ({mv.State}, {mv.Vaults - vaults} vaults)");
            double past = (city.Foot.Position - city.Vehicles[car].State.Position).Dot(runDir) / M;
            Need(past > 1.5, $"didn't get over the car ({past:0.0} m past it)");
            Debug.Log($"[NG Smoke] vault ok: over a parked car at a run, {past:0.0} m past it, speed after {mv.Speed:0.0} m/s");

            // Fists up, turn round and vault it again: the punch comes as the feet land.
            game.ScriptFists = true;
            var back = runDir * -1;
            for (int i = 0; i < 60; i++) { Stick(game, back * 0.3); game.Tick(dt); }
            city.PlaceOnFoot(city.Vehicles[car].State.Position + runDir * (8 * M), runHeading + Math.PI, 0);
            int strikes = city.MoveStrikes;
            vaults = mv.Vaults;
            Until(game, () => mv.Vaults > vaults && mv.State == MoveState.Ground && city.MoveStrikes > strikes, () => back, 400, dt, () =>
            {
                if (mv.State == MoveState.Ground && mv.Vaults == vaults && (city.Vehicles[car].State.Position - city.Foot.Position).Length < 4.3 * M) game.ScriptJump = true;
            });
            Need(mv.Vaults > vaults, "no fists-out vault");
            Need(city.MoveStrikes > strikes, "the fists-out vault threw no punch");
            Need(game.ParkourFrames > 0, "the animator never showed a parkour pose");
            Debug.Log($"[NG Smoke] fists-out vault ok: vault-punch thrown ({city.MoveStrikes - strikes}), fists up {mv.FistsUp}, {game.ParkourFrames} parkour frames posed");
            game.ScriptFists = false;
            for (int i = 0; i < 200; i++) { Stick(game, Vec2.Zero); game.Tick(dt); }
            city.RetireVehicle(car);

            // ---- climb a house to the roof
            Need(ClimbSpots.Wall(map, d, 6.5, 13.5, city.Foot.Position, 2.4, out var wallStart, out var wallHeading, out int wallBox)
                 || ClimbSpots.Wall(map, d, 4.5, 20, city.Foot.Position, 2.4, out wallStart, out wallHeading, out wallBox), "no climbable house front by a street");
            double wallTop = map[wallBox].Top;
            city.PlaceOnFoot(wallStart, wallHeading, 0);
            var toWall = Vec2.Unit(wallHeading);
            for (int i = 0; i < 20; i++) { Stick(game, Vec2.Zero); game.Tick(dt); }
            game.ScriptJump = true;
            int climbs = mv.Climbs + mv.WallRuns;
            int n = Until(game, () => mv.State == MoveState.Hang, () => toWall, 60 * 20, dt);
            Need(mv.Climbs + mv.WallRuns > climbs, $"JUMP at the house didn't start a climb ({mv.State}, hint {mv.Hint})");
            Need(mv.State == MoveState.Hang, $"never reached the ledge ({mv.State} at {mv.Height:0.0} m of {wallTop:0.0})");
            float hangAt = n * dt;
            n += Until(game, () => mv.State == MoveState.Ground && mv.Elevated, () => toWall, 60 * 5, dt);
            Need(city.PlayerElevation > 4, $"not up on the roof ({city.PlayerElevation:0.0} m)");
            for (int i = 0; i < 40; i++) { Stick(game, toWall * 0.4); game.Tick(dt); }
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_parkour_roof.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] climb ok: a {wallTop:0.0} m house, at the ledge in {hangAt:0.0} s, on the roof at {mv.Height:0.0} m after {n * dt:0.0} s");

            // ---- two roofs and a rolled drop to the street
            bool gap = ClimbSpots.RoofGap(map, 4.5, 14, 1.0, 3.4, city.Foot.Position, out var roof0, out var roofHeading, out int ra, out int rb)
                    || ClimbSpots.RoofGap(map, 4.5, 14, 0.15, 1.0, city.Foot.Position, out roof0, out roofHeading, out ra, out rb);
            Need(gap, "no pair of roofs to cross");
            city.PlaceOnFoot(roof0, roofHeading, map[ra].Top + 0.1);
            for (int i = 0; i < 10; i++) { Stick(game, Vec2.Zero); game.Tick(dt); }
            Need(Math.Abs(mv.Height - map[ra].Top) < 0.05, $"not standing on the first roof ({mv.Height:0.0} vs {map[ra].Top:0.0})");
            var runRoof = Vec2.Unit(roofHeading);
            double edgeA = (roofHeading == 0 ? map[ra].Area.MaxX : map[ra].Area.MaxY);
            int crossed = mv.RoofsCrossed, rolls = mv.Rolls, stumbles = mv.Stumbles;
            bool jumped = false, timed = false;
            double health = city.Health;
            game.City.MoveIn.Sprint = true;
            Until(game, () => (mv.Rolls > rolls || mv.Stumbles > stumbles) && mv.Height < 1.5 && mv.State != MoveState.Air, () => runRoof, 60 * 9, dt, () =>
            {
                double along = roofHeading == 0 ? city.Foot.Position.X : city.Foot.Position.Y;
                if (!jumped && mv.State == MoveState.Ground && along > edgeA - 1.0 * M) { game.ScriptJump = true; jumped = true; }
                if (jumped && !timed && mv.State == MoveState.Air && mv.Peak - mv.Height > 3 && mv.Height - map.SurfaceAt(city.Foot.Position, mv.Height, 0.05) < 0.9) { game.ScriptJump = true; timed = true; }
            });
            int roofsNow = mv.RoofsCrossed - crossed;
            Need(jumped, "never reached the roof edge");
            Need(roofsNow >= 1, $"never landed on the second roof ({roofsNow})");
            Need(mv.Rolls > rolls, $"the drop to the street wasn't rolled out ({mv.LastLanding} from {mv.LastDrop:0.0} m)");
            Need(city.Health > health - 12, $"the rolled drop hurt too much ({health - city.Health:0} hp)");
            game.City.MoveIn.Sprint = false;
            double gapM = (roofHeading == 0 ? map[rb].Area.MinX - map[ra].Area.MaxX : map[rb].Area.MinY - map[ra].Area.MaxY) / M;
            Debug.Log($"[NG Smoke] rooftops ok: jumped a {gapM:0.0} m gap, {roofsNow + 1} roofs, dropped {mv.LastDrop:0.0} m with a roll (-{health - city.Health:0} hp)");

            // ---- turn on the spot, plant-and-turn, stamina
            Need(Runway(d, map, city.Foot.Position, out var lane, out var laneDir), "no open lane for the turns");
            city.PlaceOnFoot(lane, Math.Atan2(laneDir.Y, laneDir.X), 0);
            for (int i = 0; i < 30; i++) { Stick(game, Vec2.Zero); game.Tick(dt); }
            int turns = mv.TurnsInPlace;
            var p0 = city.Foot.Position;
            for (int i = 0; i < 40; i++) { Stick(game, laneDir * -0.6); game.Tick(dt); }
            Need(mv.TurnsInPlace > turns, "no turn on the spot");
            double drift = (city.Foot.Position - p0).Length / M;
            Debug.Log($"[NG Smoke] turn in place ok: turned round within {drift:0.00} m");
            city.PlaceOnFoot(lane, Math.Atan2(laneDir.Y, laneDir.X), 0);
            city.Stamina = 1;
            int plants = mv.PlantTurns;
            Until(game, () => mv.Speed > 8.5, () => laneDir, 200, dt, () => game.City.MoveIn.Sprint = true);
            // Holding RUN is the touch button / pad; the script sets the sim's sprint through the input below.
            for (int i = 0; i < 6; i++) { Stick(game, laneDir * -1); game.Tick(dt); }
            game.City.MoveIn.Sprint = false;
            Need(mv.PlantTurns > plants, $"no plant-and-turn at {mv.Speed:0.0} m/s");
            Debug.Log($"[NG Smoke] plant-and-turn ok at a sprint");

            // ---- allocation of the movement code itself (the city step allocates its event lists as before)
            var probe = new Parkour(map, d);
            var body = new VehicleState(lane, 0);
            probe.Reset(lane);
            double st = 1;
            for (int i = 0; i < 60; i++) probe.Step(ref body, new MoveInput { Stick = laneDir, Sprint = true }, VehicleDynamics.FixedStep, ref st);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++)
                probe.Step(ref body, new MoveInput { Stick = i % 200 < 120 ? laneDir : laneDir * -1, Sprint = i % 300 < 150, JumpPressed = i % 90 == 0 }, VehicleDynamics.FixedStep, ref st);
            long simBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            var view = game.PlayerView;
            var pos = view.DrawnPosition;
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                var pose = MovePoser.Pose(probe, body, ref pos, out _);
                view.Animator.Parkour = pose;
            }
            long poseBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            for (int i = 0; i < 30; i++) { Stick(game, laneDir); game.Tick(dt); }
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++) { Stick(game, laneDir); game.Tick(dt); }
            long frame = (GC.GetAllocatedBytesForCurrentThread() - before) / 120;
            Need(simBytes == 0, $"the parkour sim allocated {simBytes} bytes in 600 steps");
            Need(poseBytes == 0, $"the parkour poser allocated {poseBytes} bytes");
            Debug.Log($"[NG Smoke] movement alloc ok: sim 0 B / 600 steps, poser 0 B, whole game ~{frame} B/frame while running");

            // ---- stamina: a long sprint runs the tank dry and the body is winded
            city.PlaceOnFoot(lane, Math.Atan2(laneDir.Y, laneDir.X), 0);
            city.Stamina = 1;
            for (int i = 0; i < 60 * 4; i++) { Stick(game, i % 120 < 60 ? laneDir : laneDir * -1); game.City.MoveIn.Sprint = true; game.Tick(dt); }
            game.ScriptStick = Vector2.zero;
            game.City.MoveIn.Sprint = false;
            Need(mv.Winded || city.Stamina < 0.25, $"4 s of sprinting left {city.Stamina:0.00} stamina");
            Debug.Log($"[NG Smoke] stamina ok: {city.Stamina:0.00} left after 4 s of sprinting, winded {mv.Winded}");
            for (int i = 0; i < 30; i++) game.Tick(dt);
            Debug.Log("[NG Smoke] movement9 ok");
        }
    }
}
#endif
