#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The Round 5 part of the Editor smoke test (FeatureSmoke.Run calls it): traffic held at a red with the lamps
    /// matching, a pedestrian waiting for the walk signal and crossing, kerbside parking, a bus pulling in at a stop, a
    /// roadblock with its barriers, heat cooling in a parking garage, a food delivery on the lent scooter, a race
    /// checkpoint with the rival ghost, a skate plaza line that scores, a GPS route from a map tap (and a recompute), a
    /// cab ride with the fade, a neighbourhood discovered, and a radio host caption. One "[NG Smoke] ... ok" line each;
    /// any failure throws.
    /// </summary>
    public static class StreetLifeSmoke
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("round 5: " + what); }

        public static void Run(Bootstrap game, float dt)
        {
            var p = game.Session.Progress;
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 10, dt);
            var city = game.City;
            var d = city.District;
            var life = city.Life;
            Need(life != null && life.Signals != null, "street life is off");

            // 1. Signals: a car driving east on Harbor Avenue stops at the red at Zenith Avenue; the lamps agree.
            var s = life.Signals;
            int ji = -1;
            for (int i = 0; i < s.Junctions.Count; i++) if (s.Junctions[i].Name == "Harbor Avenue & Zenith Avenue") ji = i;
            Need(ji >= 0, "no junction at Harbor & Zenith");
            var j = s.Junctions[ji];
            city.Teleport(d.Center(new TileCoord(j.Col0 - 1, j.Row0 - 1)), 0);
            Ticks(game, 5, dt);
            s.Clock = 0.5;   // north-south green, east-west red until 20 s
            double lane = d.RectOf(j.Col0, j.Col0, j.Row0, j.Row1).Center.Y - StreetLanes.Lane2;
            var path = new List<Vec2>();
            for (double x = j.Box.MinX - 700; x < j.Box.MaxX + 1200; x += 128) path.Add(new Vec2(x, lane));
            int car = city.ScriptTraffic(VehicleID.Dorado, new Vec2(j.Box.MinX - 380, lane), 0, path);
            Ticks(game, 540, dt);
            var held = city.TrafficFor(car);
            // Round 10: more people and racers about can hold the car up on its way in; give it time to settle.
            for (int i = 0; i < 240 && !(held != null && held.HeldBySignal && city.Vehicles[car].State.Speed < 5); i++) { s.Clock = 0.5; game.Tick(dt); held = city.TrafficFor(car); }
            if (!(held != null && held.HeldBySignal && city.Vehicles[car].State.Speed < 5))
            {
                // Round 11: something else in the street (a walker, a parked car pulling out) can stop it short of the line;
                // a second car closer in must still be held by the light itself.
                double gap = (j.Box.MinX - city.Vehicles[car].State.Position.X) / Units.PointsPerMetre;
                Debug.Log($"[NG Smoke] round 5 note: the first car stopped {gap:0} m short of the junction without the light holding it; trying a second");
                car = city.ScriptTraffic(VehicleID.Dorado, new Vec2(j.Box.MinX - 260, lane), 0, path);
                for (int i = 0; i < 600 && !(held != null && held.HeldBySignal && city.Vehicles[car].State.Speed < 5); i++) { s.Clock = 0.5; game.Tick(dt); held = city.TrafficFor(car); }
            }
            Need(held != null && held.HeldBySignal && city.Vehicles[car].State.Speed < 5, $"traffic didn't stop at the red (speed {city.Vehicles[car].State.Speed:0}, {(j.Box.MinX - city.Vehicles[car].State.Position.X) / Units.PointsPerMetre:0} m short of the junction)");
            Need(j.Box.MinX - city.Vehicles[car].State.Position.X >= TrafficSignals.StopLine - 15, "stopped past the line");
            Need(game.CityView.SignalsShownNs == 0 && game.CityView.SignalsShownEw == 2, $"lamps show {game.CityView.SignalsShownNs}/{game.CityView.SignalsShownEw}");
            Debug.Log($"[NG Smoke] signals ok: car held at the red on {j.Name} {j.Box.MinX - city.Vehicles[car].State.Position.X:0} pts before the box, lamps NS green / EW red, {life.HeldAtRed} holds so far");

            // 2. Crosswalk: someone waits at the kerb with the walk off, then crosses.
            int k = -1;
            for (int i = 0; i < s.Crosswalks.Count; i++) if (s.Crosswalks[i].Junction == ji) { k = i; break; }
            Need(k >= 0, "no crosswalk");
            var cw = s.Crosswalks[k];
            s.Clock = cw.WalkWith == SignalAxis.NorthSouth ? 6 : 26;
            var crowd = city.Crowd;
            int who = 0;
            Need(crowd.StartCrossing(who, k, true), "couldn't send a walker to the kerb");
            Ticks(game, 240, dt);
            var walker = crowd.People[who];
            Need(walker.Errand == PedestrianErrand.Waiting && walker.Speed == 0, $"walker not waiting ({walker.Errand})");
            int crossed = crowd.Crossings;
            s.Clock = cw.WalkWith == SignalAxis.NorthSouth ? 0.2 : 20.2;
            for (int i = 0; i < 60 * 20 && crowd.Crossings == crossed; i++) game.Tick(dt);
            Need(crowd.Crossings > crossed, "walker didn't cross on the walk signal");
            Debug.Log($"[NG Smoke] crossing ok: waited at the kerb for the walk phase, crossed ({crowd.Waits} waits, {crowd.Crossings} crossings)");

            // 3. Kerbside parking around the player.
            int kerb = life.Parking.Count;
            Need(kerb >= 5, $"only {kerb} kerbside cars");
            int onRoad = 0;
            for (int i = 0; i < city.Vehicles.Count; i++) if (city.IsKerbside(i) && d.Tile(city.Vehicles[i].State.Position) == TileKind.Road) onRoad++;
            Need(onRoad == kerb, "a kerbside car off the road");
            Debug.Log($"[NG Smoke] parking ok: {kerb} kerbside cars around the player, {life.Parking.Slots.Count} slots in the city");

            // 4. A bus pulls in at the Aurora Plaza stop.
            int stops = life.BusStops;
            int bus = city.ScriptBus(1, 320);
            for (int i = 0; i < 60 * 20 && life.BusStops == stops; i++) game.Tick(dt);
            Need(life.BusStops > stops, "the bus didn't stop");
            Need(game.ViewOf(bus) != null, "no view for the bus");
            Debug.Log($"[NG Smoke] bus stop ok: pulled in at {life.Line.Stops[1].Name} ({life.Boarded} on, {life.Alighted} off so far), model {Bootstrap.ModelFor(VehicleID.Bus)}");

            // 5. Roadblock at three stars, barriers between the cruisers.
            game.ScriptDriveOwnCar();
            city.Teleport(d.Center(new TileCoord(40, 37)), 0);
            city.CurrentVehicle.State.Velocity = new Vec2(400, 0);
            city.Pursuit.Heat.Points = 60;
            var rb = city.Pursuit.SetRoadblock(city.Player);
            Need(rb != null && city.Pursuit.RoadblockUp, "no roadblock");
            Ticks(game, 3, dt);
            Need(game.LifeViews.BarriersShown == 2, "no barriers");
            Debug.Log($"[NG Smoke] roadblock ok: two cruisers across the street ahead, {game.LifeViews.BarriersShown} barriers");
            city.Pursuit.ClearRoadblock();
            city.Pursuit.CalmDown();

            // 6. Hiding: heat cools fast in the Brisa garage.
            city.Teleport(d.Zones[ZoneID.GarageBrisa].Rect.Center, 0);
            city.CurrentVehicle.State.Velocity = Vec2.Zero;
            city.Pursuit.Heat.Points = 45;
            city.Pursuit.Patrols.Clear();
            Ticks(game, 60 * 4, dt);
            Need(city.Pursuit.PlayerInGarage, "not counted as in the garage");
            Need(city.Pursuit.Heat.Points < 20, $"heat only cooled to {city.Pursuit.Heat.Points:0}");
            Debug.Log($"[NG Smoke] hide cooling ok: 45 -> {city.Pursuit.Heat.Points:0} heat in 4 s in the garage");
            city.Pursuit.CalmDown();

            // 7. A food delivery on the lent scooter.
            int deliveries = p.Log.Deliveries;
            var job = game.Missions.CityBoard(city)[0];
            game.StartJob(job);
            Ticks(game, 5, dt);
            Need(game.Missions.Active && game.JobVehicle >= 0 && city.CurrentVehicle?.Model == VehicleID.Scooter, "no scooter");
            int scooter = game.JobVehicle;
            for (int n = 0; n < 6 && game.Missions.Active; n++)
            {
                var zones = game.Missions.ActiveZones();
                if (zones.Count == 0) break;
                city.Teleport(d.Zones[zones[0]].Rect.Center, 0);
                Ticks(game, 4, dt);
            }
            Need(game.Missions.LastReport != null && game.Missions.LastReport.Success, "delivery didn't finish");
            Need(p.Log.Deliveries == deliveries + 1 && city.Vehicles[scooter].Retired, "delivery not counted / scooter kept");
            game.Results.Close();
            Ticks(game, 5, dt);
            Debug.Log($"[NG Smoke] delivery ok: {job.Title}, paid {game.Missions.LastReport.CreditsAfter - game.Missions.LastReport.CreditsBefore}, scooter handed back");

            // 8. A race checkpoint, with the rival's ghost on the road.
            p.Log.Unlock(RaceSeries.Unlock);
            game.StartRace(0);
            Ticks(game, 30, dt);
            Need(game.Missions.Active && game.Missions.Def.Id == MissionID.StreetRace, "race didn't start");
            var cp = game.Missions.ActiveZones()[0];
            city.Teleport(d.Zones[cp].Rect.Center, 0);
            Ticks(game, 4, dt);
            Need(game.Missions.Active && game.Missions.Run.ObjectiveIndex == 1, "checkpoint not taken");
            Need(game.Ghosts.NovaShown, "no rival ghost");
            Debug.Log($"[NG Smoke] race checkpoint ok: {d.Zones[cp].Name} taken, {RaceSeries.Rivals[0].Name}'s ghost racing ({RaceSeries.RivalTime(0):0.0} s)");
            game.QuitJob();
            Ticks(game, 5, dt);

            // 9. The skate plaza: the board comes out on the start pad; air off the kicker and a trick score.
            game.RestartAtSafehouse();
            city.Pursuit.CalmDown();
            Ticks(game, 5, dt);
            city.Teleport(SkatePlaza.StartPad(d).Center, 0);
            Ticks(game, 3, dt);
            Need(game.Skate.Active && city.OnBoard && game.LifeViews.BoardShown, "skate line didn't start");
            SkatePlaza.Feature kicker = default;
            foreach (var f in SkatePlaza.Features(d)) if (f.Name == "Kicker") kicker = f;
            var at = new Vec2(kicker.Area.MinX - 150, kicker.Area.Center.Y);
            for (int i = 0; i < 300 && game.Skate.Airs == 0; i++)
            {
                city.Foot = new VehicleState(at, 0) { Velocity = new Vec2(115, 0) };
                at += new Vec2(115 * dt, 0);
                game.Tick(dt);
            }
            Need(game.Skate.Airs >= 1, $"no air off the kicker (in air {game.Skate.InAir}, score {game.Skate.Score}, active {game.Skate.Active}, rider at {city.Foot.Position.X:0},{city.Foot.Position.Y:0}, kicker x {kicker.Area.MinX:0}-{kicker.Area.MaxX:0})");
            game.ScriptPunch();
            Ticks(game, 60, dt);
            Need(game.Skate.Score > 0, "no score");
            int score = game.Skate.Score;
            game.ScriptEndSkate();
            Need(p.Log.SkateBest >= score && !city.OnBoard, "skate best not kept");
            Debug.Log($"[NG Smoke] skate score ok: {score:N0} ({game.Skate.Airs} air), best {p.Log.SkateBest:N0}, {game.LifeViews.RampsBuilt} ramps built");

            // 10. GPS: a tap on the phone's map sets the waypoint; the line and arrow show; leaving the route recomputes it.
            game.OpenPhone(PhoneUI.App.Map);
            Ticks(game, 2, dt);
            game.Phone.BigMap.ScriptTap(d.Zones[ZoneID.SatelliteDiner].Rect.Center);
            Need(game.Gps.Active && p.Log.HasWaypoint, "waypoint not set from the map");
            game.Phone.Close();
            Ticks(game, 10, dt);
            Need(game.Hud.Minimap.RouteDotsShown > 0 && game.LifeViews.ArrowShown, "no route line or arrow");
            int recomputes = game.Gps.Recomputes;
            city.Teleport(d.Center(new TileCoord(10, 9)), 0);
            Ticks(game, 30, dt);
            Need(game.Gps.Recomputes > recomputes, "route not recomputed off route");
            Debug.Log($"[NG Smoke] gps ok: {game.Gps.Points.Count} route points, {game.Hud.Minimap.RouteDotsShown} dots on the minimap, recomputed off route");
            game.ClearWaypoint();

            // 11. A cab to Gull Point, with the fade.
            if (!p.Log.Areas.Contains("Gull Point")) p.Log.Areas.Add("Gull Point");
            p.Credits += 500;
            int rides = p.Log.TaxiRides;
            var why = game.CallTaxi("Gull Point");
            Need(why == null && game.TaxiRiding && game.Frozen, "taxi refused: " + why);
            Ticks(game, 150, dt);
            Need(!game.TaxiRiding && d.NeighborhoodName(city.PlayerPosition) == "Gull Point" && p.Log.TaxiRides == rides + 1, "cab didn't arrive");
            Debug.Log($"[NG Smoke] taxi ok: faded, arrived in {d.NeighborhoodName(city.PlayerPosition)}");

            // 12. Discovery.
            p.Log.Areas.Remove("Ember Hill");
            int discovered = game.Discovered;
            city.Teleport(d.Center(new TileCoord(50, 17)), 0);
            Ticks(game, 45, dt);
            Need(p.Log.Areas.Contains("Ember Hill") && game.Discovered > discovered, "Ember Hill not discovered");
            game.OpenPhone(PhoneUI.App.Aurora);
            Ticks(game, 2, dt);
            game.Phone.Close();
            Debug.Log($"[NG Smoke] discovery ok: Ember Hill found, {Discovery.Found(p, d)}/{Discovery.Total(d)} places");

            // 13. The radio host between tracks.
            game.ScriptDriveOwnCar();
            game.SetRadio(true);
            Ticks(game, 5, dt);
            int spoken = game.Host.Spoken;
            game.Audio.NextTrack();
            Ticks(game, 5, dt);
            Need(game.Host.Spoken > spoken && !string.IsNullOrEmpty(game.Hud.LastHostLine), "no host caption");
            Debug.Log($"[NG Smoke] radio caption ok: \"{game.Hud.LastHostLine}\"");

            // Saved: the log round-trips.
            game.Session.Save();
            var back = SaveCodec.Decode(SaveBridge.Read(SaveCodec.UnityProgressKey));
            Need(back != null && back.SchemaVersion == PlayerProgress.CurrentSchema && back.Log.Deliveries == p.Log.Deliveries
                 && back.Log.SkateBest == p.Log.SkateBest && back.Log.Areas.Count == p.Log.Areas.Count, "city log not saved");
            Debug.Log($"[NG Smoke] round 5 save ok: schema {back.SchemaVersion}, {back.Log.Areas.Count} areas, {back.Log.Deliveries} deliveries");
            game.RestartAtSafehouse();
            city.Pursuit.CalmDown();
            Ticks(game, 10, dt);
        }
    }
}
#endif
