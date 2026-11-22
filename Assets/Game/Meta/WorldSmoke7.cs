#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The round-7 world part of the Editor smoke test (FeatureSmoke calls Run): rent a jet ski at Brightwater Marina and
    /// drive it, ram it at the quay (it can't get onto land), the bay course's start and first buoy, stepping off at the
    /// dock with the bill, Paloma Canyon Road driven top to bottom (raised on the hill, the timed descent finishes), the
    /// Ember Hill tunnel's street echo, the diner and arcade interiors with their points, the arcade cabinet played for a
    /// few seconds (score, high score kept), the jukebox, and the view costs. One "[NG Smoke] ... ok" line each.
    /// </summary>
    public static class WorldSmoke7
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("world7: " + what); }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            var d = game.City.District;
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 60, dt); }

            // Rent a jet ski on the marina quay and drive it out.
            p.Credits += 800;
            var dock = Marina.RentalDock;
            game.City.Teleport(dock.Land, Math.PI / 2);
            Ticks(game, 5, dt);
            Need(game.City.IsOnFoot, "not on foot at the marina");
            int before = p.Credits;
            var refusal = game.RentBoat(VehicleID.JetSki);
            Need(refusal == null, "rental refused: " + refusal);
            Need(game.OnWater && game.BoatView != null, "no jet ski on the water");
            var start = game.Boat.State.Position;
            game.ScriptStick = new Vector2(0f, 1f);
            Ticks(game, 240, dt);
            game.ScriptStick = Vector2.zero;
            double moved = (game.Boat.State.Position - start).Length / Units.PointsPerMetre;
            Need(moved > 25, $"the jet ski barely moved ({moved:0.0} m)");
            Need(BayWater.IsWater(d, game.Boat.State.Position), "the jet ski is not on water");
            Need(game.BoatView.WakePoints > 3, "no wake behind it");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_jetski.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] jet ski ok: rented, {moved:0} m out, speed {game.Boat.State.Speed / Units.PointsPerMetre:0.0} m/s, wake {game.BoatView.WakePoints} points, {game.BoatView.DrawCalls} draws");

            // Full throttle at the quay: it stops at the edge.
            double impact = 0;
            game.Boat.State = new VehicleState(Round7Places.Metres(800, 30), Math.PI / 2);
            for (int i = 0; i < 120; i++)
            {
                game.Boat.State.Velocity = new Vec2(0, 300);
                game.Tick(dt);
                impact = Math.Max(impact, game.Boat.LastImpact);
                var c = d.Coord(game.Boat.State.Position);
                Need(BayWater.WaterCell(d, c.Col, c.Row), $"the jet ski got onto land at {c}");
            }
            Need(impact > 50, "never met the quay");
            Debug.Log($"[NG Smoke] water only ok: rammed the quay at {impact / Units.PointsPerMetre:0.0} m/s and stayed afloat at {game.Boat.State.Position.Y / Units.PointsPerMetre:0.0} m north");

            // The bay course: through the start buoys, then the first buoy.
            var gates = game.BayCourse.Gates;
            game.Boat.State = new VehicleState(gates[0].At, -Math.PI / 2);
            Ticks(game, 3, dt);
            Need(game.BayCourse.Running && game.LastCourseEvent.Kind == CourseEventKind.Started, "the bay course didn't start");
            game.Boat.State = new VehicleState(gates[1].At, Math.PI);
            Ticks(game, 3, dt);
            Need(game.LastCourseEvent.Kind == CourseEventKind.Checkpoint && game.LastCourseEvent.Gate == 1, "the first buoy didn't count");
            Debug.Log($"[NG Smoke] boat course ok: started, buoy 1 at {game.LastCourseEvent.Time:0.00} s, next {game.BayCourse.NextGate.Name}");

            // Back alongside the marina: step off, pay by the minute.
            game.Boat.State = new VehicleState(dock.Berth, dock.Heading);
            Ticks(game, 3, dt);
            game.ScriptEnterExit();
            Ticks(game, 5, dt);
            Need(!game.OnWater && game.BoatView == null, "couldn't step off at the dock");
            var paidEntry = p.Books.Entries[p.Books.Entries.Count - 1];
            Need(game.LastRentalBill >= Marina.RatePerMinute(VehicleID.JetSki) && paidEntry.Amount == -game.LastRentalBill && paidEntry.Category == LedgerCategory.Travel, $"bill {game.LastRentalBill}, last ledger entry {paidEntry.Amount} {paidEntry.Category}");
            Need(game.City.IsOnFoot && (game.City.Foot.Position - dock.Land).Length < 20, "not back on the quay");
            Need(SaveBridge.Read(WorldRecords.Key) != null, "records not saved");
            // Not from the street, and not away from a dock.
            game.City.Teleport(d.Center(new TileCoord(60, 30)), 0);
            Ticks(game, 3, dt);
            Need(game.RentBoat(VehicleID.Speedboat) != null, "rented a boat in Aurora Center");
            Debug.Log($"[NG Smoke] marina ok: stepped off at {dock.Name}, paid {game.LastRentalBill}, refused away from the docks");

            // Paloma Canyon Road: in the player's car from Crest Road's end over the crest and down the hairpins.
            int car = game.ScriptDriveOwnCar();
            double s = 6;
            var startAt = Canyon.PointAt(s, out double heading);
            game.City.Teleport(startAt, heading);
            Ticks(game, 3, dt);
            float topY = 0f;
            bool finished = false;
            double gone = 0;
            for (int i = 0; i < 60 * 60 && !finished; i++)
            {
                var v = game.City.CurrentVehicle;
                if (v == null) break;
                double here = Canyon.Along(v.State.Position.X / d.TileSize, d.Rows - v.State.Position.Y / d.TileSize);
                var target = Canyon.PointAt(here + 14, out _);
                var to = target - v.State.Position;
                double hd = Math.Atan2(to.Y, to.X);
                v.State.Heading = hd;
                v.State.Velocity = new Vec2(Math.Cos(hd), Math.Sin(hd)) * 220;
                game.Tick(dt);
                gone = Math.Max(gone, here);
                var view = game.ViewOf(car);
                if (view != null) topY = Mathf.Max(topY, view.Root.transform.position.y);
                Need(!d.Tile(game.City.CurrentVehicle.State.Position).IsSolid(), "the car left the road");
                finished = game.LastCourseEvent.Kind == CourseEventKind.Finished && game.CanyonTrial.Best != null;
                if (i == 60 * 6 && shots != null) File.WriteAllBytes(Path.Combine(shots, "play_canyon.png"), Shots.Grab(game.Camera.Cam));
            }
            Need(gone > Canyon.Length - 50, $"the car only got {gone:0} m down the road");
            Need(topY > (float)Canyon.CrestHeight - 0.6f, $"the car wasn't drawn up on the crest (top {topY:0.00} m)");
            Need(finished, "the canyon descent didn't finish");
            Debug.Log($"[NG Smoke] canyon road ok: {Canyon.Length:0} m driven, crest drawn at {topY:0.0} m, descent {game.CanyonTrial.Best:0.0} s");

            // The Ember Hill tunnel: the street echo knows it's a tunnel. (Stop and get out of the car first.)
            for (int i = 0; i < 30 && game.City.CurrentVehicle != null; i++) { game.City.CurrentVehicle.State.Velocity = Vec2.Zero; game.Tick(dt); }
            game.ScriptEnterExit();
            Ticks(game, 70, dt);
            Need(game.City.IsOnFoot, "couldn't get out of the car after the descent");
            var mid = Round7Places.EmberTunnel.Center;
            game.City.Teleport(mid + new Vec2(0, 1.4 * d.TileSize), 0);
            game.Camera.Snap();
            Ticks(game, 40, dt);
            var space = game.Audio.Spatial.Space;
            Need(space == EchoSpace.Tunnel, $"echo space in the tunnel is {space}");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_tunnel.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] tunnel echo ok: {space} at {Round7Places.TunnelName}, {game.CityView.TunnelLights} lights");

            // The diner and the arcade: built, with their points.
            var holder = new GameObject("World7Rooms").transform;
            holder.position = new Vector3(-300f, -620f, -300f);
            try
            {
                var diner = Interiors.Build(InteriorKind.Diner, holder);
                foreach (var k in new[] { "booth", "counter", "jukebox", "pass", "exit" }) Need(diner.Points.ContainsKey(k), "diner point " + k);
                Need(diner.Seats.ContainsKey("booth") && diner.Seats.ContainsKey("counter") && diner.SeatYaw.ContainsKey("booth"), "diner seats");
                var arcade = Interiors.Build(InteriorKind.Arcade, holder);
                foreach (var k in new[] { "cabinet", "cabinet2", "prizes", "change", "exit" }) Need(arcade.Points.ContainsKey(k), "arcade point " + k);
                Debug.Log($"[NG Smoke] diner and arcade ok: diner {diner.DrawCalls} draws ({diner.Points.Count} points), arcade {arcade.DrawCalls} draws ({arcade.Points.Count} points)");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder.gameObject); }

            // The cabinet: open it at the arcade door, play a few seconds with the simple player, then let it crash.
            game.City.Teleport(Round7Places.ArcadeDoor, 0);
            Ticks(game, 3, dt);
            game.ScriptEnterExit();
            Ticks(game, 2, dt);
            Need(game.ArcadeOpen && game.Frozen, "the cabinet didn't open at the door");
            for (int i = 0; i < 240; i++) { game.ArcadeMove(game.ArcadeGame.SuggestMove()); game.Tick(dt); }
            int score = game.ArcadeGame.Score;
            Need(score > 0 && game.ArcadeGame.Alive, $"no score after four seconds ({score})");
            for (int i = 0; i < 60 * 40 && game.ArcadeGame.Alive; i++) game.Tick(dt);
            Need(!game.ArcadeGame.Alive, "the run never ended");
            Need(game.Records7.ArcadeBest >= game.ArcadeGame.Score && WorldRecords.Decode(SaveBridge.Read(WorldRecords.Key)).ArcadeBest == game.Records7.ArcadeBest, "high score not kept");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_arcade.png"), ArcadeScreen.Shared.Texture.EncodeToPNG());
            game.CloseArcade();
            Ticks(game, 3, dt);
            Need(!game.Frozen, "the street stayed frozen after the cabinet");
            Debug.Log($"[NG Smoke] arcade game ok: {score} after 4 s, final {game.ArcadeGame.Score}, high score {game.Records7.ArcadeBest}");

            // The jukebox changes the station.
            int station = game.Audio.Station;
            bool on = game.Audio.RadioAudible;
            game.DinerJukebox();
            Need(game.Audio.Station != station || game.Audio.RadioAudible != on, "the jukebox changed nothing");
            Debug.Log($"[NG Smoke] jukebox ok: {game.LastWorldNotice}");

            // What the new places cost to draw from street level.
            var cam = game.Camera.Cam;
            var keep = cam.transform.position; var keepRot = cam.transform.rotation;
            foreach (var (name, eye, at) in new[]
            {
                ("marina", new Vector3(838f, 1.8f, 52f), new Vector3(822f, 0f, 20f)),
                ("canyon", new Vector3(1070f, 6.5f, 560f), new Vector3(1050f, 3f, 520f)),
                ("tunnel", new Vector3(523f, 1.7f, 472f), new Vector3(560f, 2f, 458f)),
                ("pitch", new Vector3(1025f, 1.7f, 214f), new Vector3(1055f, 0f, 232f)),
            })
            {
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                Debug.Log($"[NG Perf] world7 view {name}: {RenderStats.Estimate(cam)}");
            }
            cam.transform.SetPositionAndRotation(keep, keepRot);
            Debug.Log($"[NG Perf] world7 build: {game.CityView.Round7Seconds * 1000f:0} ms of the city's {game.CityView.BuildSeconds:0.00} s");
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
        }
    }
}
#endif
