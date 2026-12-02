#if UNITY_EDITOR
using System;
using System.Diagnostics;
using NeonCore;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 vehicles smoke (FeatureSmoke calls Run): a drift fills the nitro and the boost spends it; every new model
    /// builds within budget (load + view time, triangles, draw calls); a bike wheelie; a plane takes off, climbs and lands;
    /// a helicopter lifts off a helipad and lands back on it; the flatbed hooks a car, drags it and drops it; the exotic
    /// spawner parks a mansion car; and the bytes allocated per frame while driving and while flying. One
    /// "[NG Smoke] ... ok" line per area; any failure throws.
    /// </summary>
    public static class VehicleSmoke9
    {
        static void Ticks(Bootstrap g, int n, float dt) { for (int i = 0; i < n; i++) g.Tick(dt); }
        static void Need(bool ok, string what) { if (!ok) throw new Exception("vehicles9: " + what); }

        public static void Run(Bootstrap game, float dt)
        {
            Need(VehicleDynamics.Arcade == game.Arcade && game.Arcade != null, "arcade handling not on for the player");
            Drift(game, dt);
            Budget(game);
            Wheelie(game, dt);
            Plane(game, dt);
            Helicopter(game, dt);
            TowRun(game, dt);
            Spawner(game, dt);
            Allocation(game, dt);
            game.ScriptStick = Vector2.zero;
            game.ScriptDrift9 = false;
            game.ScriptNitro(false);
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
        }

        static int Lend(Bootstrap game, VehicleID model, float dt)
        {
            game.RestartAtSafehouse();
            Ticks(game, 3, dt);
            int i = game.City.LendVehicle(model, game.City.PlayerPosition, game.City.Player.Heading);
            game.Camera.Snap();
            Ticks(game, 3, dt);
            return i;
        }

        static void Drift(Bootstrap game, float dt)
        {
            int i = Lend(game, VehicleID.KaitenR, dt);
            var a = game.Arcade;
            a.Nitro = 0;
            int started = a.DriftsStarted;
            var car = game.City.Vehicles[i];
            car.State.Velocity = car.State.Forward * (car.Spec.MaxSpeed * 0.7);
            game.ScriptStick = new Vector2(0.85f, 0.55f);
            game.ScriptDrift9 = true;
            double peak = 0;
            for (int k = 0; k < 50; k++) { game.Tick(dt); peak = Math.Max(peak, Math.Abs(a.SlipAngle)); }
            game.ScriptDrift9 = false;
            for (int k = 0; k < 20; k++) game.Tick(dt);
            Need(a.DriftsStarted > started, "the handbrake at speed didn't start a drift");
            Need(a.Nitro > 0.01, $"drifting didn't fill the nitro ({a.Nitro:0.000})");
            // Spend it.
            double before = a.Nitro;
            game.ScriptStick = new Vector2(0f, 1f);
            game.ScriptNitro(true);
            bool boosted = false;
            for (int k = 0; k < 20; k++) { game.Tick(dt); boosted |= a.Boosting; }
            game.ScriptNitro(false);
            game.ScriptStick = Vector2.zero;
            Need(boosted && a.Nitro < before, "NITRO didn't boost");
            Debug.Log($"[NG Smoke] vehicles9 drift ok: drift started (peak angle {peak * Mathf.Rad2Deg:0} deg), nitro {before:0.00} filled, boost spent it to {a.Nitro:0.00}");
        }

        static void Budget(Bootstrap game)
        {
            var root = new GameObject("R9Budget").transform;
            double worstLoad = 0, worstView = 0;
            int worstDraws = 0, worstTris = 0;
            string worstName = "";
            try
            {
                foreach (var name in VehicleLibrary.Round9)
                {
                    var sw = Stopwatch.StartNew();
                    var m = VehicleLibrary.Load(name);
                    double load = sw.Elapsed.TotalMilliseconds;
                    sw.Restart();
                    int draws = 0, tris = 0;
                    var id = Array.Find(Round9Fleet.Aircraft, x => Round9Fleet.Model(x) == name);
                    if (Round9Fleet.Model(id) == name && id.IsAircraft())
                    {
                        var av = new AircraftView(id, root);
                        foreach (var r in av.Root.GetComponentsInChildren<MeshRenderer>()) draws += r.sharedMaterials.Length;
                        foreach (var f in av.Root.GetComponentsInChildren<MeshFilter>()) tris += (int)(f.sharedMesh.triangles.Length / 3);
                    }
                    else
                    {
                        var v = new VehicleView(name, Color.red, root);
                        foreach (var r in v.Root.GetComponentsInChildren<MeshRenderer>()) draws += r.sharedMaterials.Length;
                        foreach (var f in v.Root.GetComponentsInChildren<MeshFilter>()) tris += (int)(f.sharedMesh.triangles.Length / 3);
                    }
                    double view = sw.Elapsed.TotalMilliseconds;
                    // Budget: a cold load (parse + atlas merge) under 400 ms in the Editor, a view under 40 ms, ≤ 40 draws, ≤ 45k triangles.
                    Need(load < 400, $"{name} took {load:0} ms to load");
                    Need(view < 40, $"{name} took {view:0.0} ms to build a view");
                    Need(draws <= 40, $"{name} draws {draws} sub-meshes");
                    Need(tris <= 45000, $"{name} has {tris} triangles");
                    if (draws > worstDraws) { worstDraws = draws; worstName = name; }
                    worstLoad = Math.Max(worstLoad, load);
                    worstView = Math.Max(worstView, view);
                    worstTris = Math.Max(worstTris, tris);
                    // Every exotic id draws its own model.
                }
                foreach (var id in Round9Fleet.Cars) Need(Bootstrap.ModelFor(id) == Round9Fleet.Model(id), id + " not mapped to its model");
                foreach (var id in Round9Fleet.Bikes)
                {
                    var v = new VehicleView(Bootstrap.ModelFor(id), Color.white, root);
                    Need(v.IsBike, id + " doesn't ride as a bike");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
            Debug.Log($"[NG Smoke] vehicles9 budget ok: {VehicleLibrary.Round9.Length} models, worst load {worstLoad:0} ms, worst view {worstView:0.0} ms, most draws {worstDraws} ({worstName}), most triangles {worstTris}");
        }

        static void Wheelie(Bootstrap game, float dt)
        {
            int i = Lend(game, VehicleID.Kiba, dt);
            var bike = game.City.Vehicles[i];
            bike.State.Velocity = bike.State.Forward * (bike.Spec.MaxSpeed * 0.2);
            game.ScriptStick = new Vector2(0f, 1f);
            game.ScriptDrift9 = true;
            float best = 0f;
            for (int k = 0; k < 40; k++) { game.Tick(dt); best = Mathf.Max(best, game.BikeWheelie); }
            game.ScriptDrift9 = false;
            game.ScriptStick = Vector2.zero;
            var view = game.ViewOf(i);
            Need(best > 20f, $"no wheelie (max {best:0} deg)");
            Need(view != null && view.IsBike, "the Kiba isn't drawn as a bike");
            Need(game.Vehicles9Wheelies > 0, "the wheelie wasn't counted");
            Ticks(game, 30, dt);
            Debug.Log($"[NG Smoke] vehicles9 wheelie ok: up to {best:0} deg on the Kiba RR");
        }

        static Bootstrap.ParkedAircraft Park(Bootstrap game, VehicleID id, Vector3 at, float yaw)
        {
            var p = new Bootstrap.ParkedAircraft { Id = id, At = at, Yaw = yaw, Place = "smoke" };
            game.Hangar.Add(p);
            return p;
        }

        static double Hold(Flight f, double pitch) => Math.Max(-1, Math.Min(1, (pitch - f.Pitch) * 4));

        static void Plane(Bootstrap game, float dt)
        {
            game.RestartAtSafehouse();
            Ticks(game, 3, dt);
            // A strip of flat ground just east of Port Aurora (the fallback land; the map work's airfield replaces it).
            var p = Park(game, VehicleID.Wren, new Vector3(District.PortAurora.Cols * 10f + 250f, 0f, -100f), 0f);
            Need(game.BoardAircraft(p), "couldn't board the plane");
            var f = game.Flight;
            game.FlightThrottle = 1f;
            bool tookOff = false, landed = false;
            double top = 0;
            for (int k = 0; k < 60 * 120 && !landed; k++)
            {
                double pitch;
                if (!tookOff) pitch = f.Airspeed > f.Spec.RotateSpeed ? 0.6 : 0;
                else if (f.Agl < 80 && top < 80) pitch = Hold(f, 0.14);
                else
                {
                    // Down again: sink ~3 m/s, flare low.
                    game.FlightThrottle = (float)(f.Airspeed > 34 ? 0.15 : 0.45);
                    double sink = f.Agl > 10 ? -3.5 : -1.2;
                    pitch = Hold(f, Math.Asin(Math.Max(-0.5, sink / Math.Max(f.Velocity.Length, 1))));
                }
                game.ScriptFlightInput = new FlightInput { Pitch = pitch, Throttle = game.FlightThrottle };
                game.Tick(dt);
                if (!game.Flying) break;
                tookOff |= !f.OnGround;
                top = Math.Max(top, f.Agl);
                landed = tookOff && top > 50 && f.OnGround;
                Need(!f.Crashed, $"the plane crashed ({f.Position}, agl {f.Agl:0.0})");
            }
            game.ScriptFlightInput = new FlightInput { Brake = true };
            for (int k = 0; k < 60 * 30 && f.Velocity.Length > 1; k++) game.Tick(dt);
            Need(tookOff, "the plane never left the ground");
            Need(top > 50, $"the plane didn't climb ({top:0} m)");
            Need(landed, "the plane didn't land");
            game.ScriptFlightInput = null;
            game.ScriptEnterExit();
            Ticks(game, 3, dt);
            Need(!game.Flying && game.City.IsOnFoot, "couldn't get out after landing");
            game.Hangar.Remove(p);
            p.View?.Destroy();
            Debug.Log($"[NG Smoke] vehicles9 plane ok: Wren took off, climbed to {top:0} m, landed and stopped");
        }

        static void Helicopter(Bootstrap game, float dt)
        {
            game.RestartAtSafehouse();
            Ticks(game, 3, dt);
            var pad = StateAnchors.Get(AnchorKind.Helipad);
            var p = Park(game, VehicleID.Firefly, Units.ToWorld(pad.Position), 0f);
            Need(game.BoardAircraft(p), "couldn't board the helicopter");
            var f = game.Flight;
            int padBefore = game.Vehicles9.HelipadLandings;
            double hover = f.HoverCollective;
            double top = 0;
            bool up = false, down = false;
            for (int k = 0; k < 60 * 60 && !down; k++)
            {
                double coll = !up ? hover + 0.12 : hover - (f.Velocity.Y > -1.2 ? 0.06 : -0.04);
                if (f.Agl > 25) up = true;
                game.ScriptFlightInput = new FlightInput { Throttle = coll };
                game.FlightThrottle = (float)coll;
                game.Tick(dt);
                Need(!f.Crashed, $"the helicopter crashed ({f.Position})");
                top = Math.Max(top, f.Agl);
                down = up && f.OnGround;
            }
            Need(up, $"the helicopter didn't climb ({top:0} m)");
            Need(down, "the helicopter didn't land");
            Need(game.Vehicles9.HelipadLandings > padBefore, "the pad landing wasn't recognised");
            game.ScriptFlightInput = null;
            game.ScriptEnterExit();
            Ticks(game, 3, dt);
            Need(!game.Flying, "couldn't get out of the helicopter");
            game.Hangar.Remove(p);
            p.View?.Destroy();
            Debug.Log($"[NG Smoke] vehicles9 helicopter ok: Firefly up to {top:0} m and back down on {pad.Name}");
        }

        static void TowRun(Bootstrap game, float dt)
        {
            int truck = Lend(game, VehicleID.FlatbedTow, dt);
            var t = game.City.Vehicles[truck].State;
            int car = game.City.ParkVehicle(VehicleID.Dorado, t.Position - t.Forward * 90, t.Heading);
            game.City.Vehicles[car].Owned = false;
            Ticks(game, 2, dt);
            game.ScriptHook();
            Ticks(game, 2, dt);
            Need(game.Tow.Hooked && game.Tow.Towed == car, "the flatbed didn't hook the car");
            game.ScriptStick = new Vector2(0f, 1f);
            Ticks(game, 90, dt);
            game.ScriptStick = Vector2.zero;
            Ticks(game, 90, dt);
            var tr = game.City.Vehicles[truck].State;
            Need(game.Tow.DistanceTowed > 20, $"the car wasn't dragged ({game.Tow.DistanceTowed:0} pt)");
            Need((game.City.Vehicles[car].State.Position - tr.Position).Length < 12, "the car fell off the deck");
            var view = game.ViewOf(car);
            Need(view != null && view.Root.transform.position.y > 0.8f, "the car isn't drawn up on the deck");
            game.ScriptHook();
            Ticks(game, 2, dt);
            Need(!game.Tow.Hooked && game.City.Carried == -1, "the car didn't come off");
            Debug.Log($"[NG Smoke] vehicles9 tow ok: hooked, dragged {game.Tow.DistanceTowed / Units.PointsPerMetre:0} m on the deck, dropped");
        }

        static void Spawner(Bootstrap game, float dt)
        {
            var mansion = StateAnchors.Get(AnchorKind.Mansion);
            int i = ExoticSpawner.SpawnAtMansion(mansion);
            Need(i >= 0 && !game.City.Vehicles[i].Owned, "the mansion exotic wasn't parked (or was owned)");
            Need(Array.IndexOf(Round9Fleet.MansionCars, game.City.Vehicles[i].Model) >= 0, "not a mansion exotic");
            Need(ExoticSpawner.SpawnAtMansion(mansion) >= 0 && game.City.Vehicles[i].Model == game.City.Vehicles[game.City.Vehicles.Count - 1].Model, "the same mansion should get the same car");
            game.City.RetireVehicle(i);
            game.City.RetireVehicle(game.City.Vehicles.Count - 1);
            Ticks(game, 2, dt);
            Debug.Log($"[NG Smoke] vehicles9 spawner ok: {game.City.Vehicles[i].Model} at {mansion.Name}");
        }

        static void Allocation(Bootstrap game, float dt)
        {
            int i = Lend(game, VehicleID.Brezza, dt);
            game.ScriptStick = new Vector2(0.2f, 1f);
            Ticks(game, 60, dt);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Ticks(game, 120, dt);
            long driving = (GC.GetAllocatedBytesForCurrentThread() - before) / 120;
            game.ScriptStick = Vector2.zero;
            game.RestartAtSafehouse();
            Ticks(game, 3, dt);
            var p = Park(game, VehicleID.Firefly, Units.ToWorld(game.City.PlayerPosition) + new Vector3(3f, 0f, 0f), 0f);
            Need(game.BoardAircraft(p), "couldn't board for the allocation check");
            game.ScriptFlightInput = new FlightInput { Throttle = game.Flight.HoverCollective + 0.1 };
            Ticks(game, 60, dt);
            before = GC.GetAllocatedBytesForCurrentThread();
            Ticks(game, 120, dt);
            long flying = (GC.GetAllocatedBytesForCurrentThread() - before) / 120;
            double hov = game.Flight.HoverCollective;
            for (int k = 0; k < 60 * 30 && game.Flying && !game.Flight.OnGround; k++)
            {
                game.ScriptFlightInput = new FlightInput { Throttle = hov - (game.Flight.Velocity.Y > -1.2 ? 0.06 : -0.04) };
                game.Tick(dt);
            }
            game.ScriptFlightInput = null;
            if (game.Flying) game.ScriptEnterExit();
            Ticks(game, 200, dt);
            game.Hangar.Remove(p);
            p.View?.Destroy();
            // The street itself allocates a little per step (City.Step's event lists); round 9 adds nothing per frame.
            Need(driving < 4096 && flying < 4096, $"too much garbage: driving {driving} B/frame, flying {flying} B/frame");
            Debug.Log($"[NG Smoke] vehicles9 alloc ok: driving {driving} B/frame, flying {flying} B/frame (whole game loop)");
        }
    }
}
#endif
