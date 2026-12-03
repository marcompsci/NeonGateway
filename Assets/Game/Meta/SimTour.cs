#if NG_SIMTOUR
using System;
using System.Collections;
using System.IO;
using System.Text;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 (coordinator): an automatic tour for the iPhone 17 Pro simulator run (Tools/sim_build.command). Compiled
    /// only into simulator builds (scripting define NG_SIMTOUR, added by NGBuild.BuildIOSSimulator and removed after), so
    /// device and App Store builds never contain it. It boots straight into the street and walks through the places and
    /// screens worth looking at, a few seconds each, while the host takes simulator screenshots every few seconds. Each
    /// stop is logged with its time to Documents/tour.txt, plus anything that looks wrong: the player inside a drawn
    /// building, falling under the ground, an exception, a long frame.
    /// </summary>
    public sealed class SimTour : MonoBehaviour
    {
        static readonly StringBuilder log = new StringBuilder();
        static string path;
        static float t0;
        int problems;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Bootstrap.SkipTitle = true;
            path = Path.Combine(Application.persistentDataPath, "tour.txt");
            var go = new GameObject("NG SimTour");
            DontDestroyOnLoad(go);
            go.AddComponent<SimTour>();
            Application.logMessageReceived += (msg, trace, type) =>
            {
                if (type == LogType.Exception || type == LogType.Error)
                    Write($"ERROR {type}: {msg.Split('\n')[0]}");
            };
        }

        static void Write(string line)
        {
            line = $"{Time.realtimeSinceStartup - t0,7:0.0}s  {line}";
            log.AppendLine(line);
            try { File.WriteAllText(path, log.ToString()); } catch (Exception) { }
        }

        IEnumerator Start()
        {
            t0 = Time.realtimeSinceStartup;
            Write($"tour start, screen {Screen.width}x{Screen.height}, safe area {Screen.safeArea}");
            while (Bootstrap.Instance == null || Bootstrap.Instance.City == null) yield return null;
            var game = Bootstrap.Instance;
            yield return new WaitForSeconds(6f);
            StartCoroutine(Watch(game));

            yield return Stop(game, "street, in the car, day", () => { game.SetHour(13f); });
            yield return Drive(game, "driving up the street", new Vector2(0, 1), 6f);
            yield return Drive(game, "turning right", new Vector2(0.8f, 0.8f), 4f);
            yield return Drive(game, "braking", Vector2.zero, 3f);
            yield return Stop(game, "dusk", () => game.SetHour(19.2f));
            yield return Stop(game, "night, in the car", () => game.SetHour(22.3f));
            game.SetHour(13f);
            foreach (var (road, f) in new[] { ("Tidegate Bridge", 0.5), ("Bayline Freeway", 0.4), ("Valley Interstate", 0.6),
                                              ("Ashgrove Avenue", 0.5), ("Grizzly Pass Highway", 0.7), ("Citrine Freeway", 0.1),
                                              ("Sunbelt Interstate", 0.5), ("Coastline Highway North", 0.6) })
            {
                if (!OnRoad(road, f, out var at, out double heading)) { Write($"no road {road}"); continue; }
                // Round 11 (phase 18): fast travel fades to "Arriving in …" while the tiles are made off the main thread.
                game.ArriveAt(at, heading, road);
                for (float w = 0f; w < 14f && game.Arriving; w += Time.unscaledDeltaTime) yield return null;
                yield return new WaitForSeconds(0.5f);
                yield return Drive(game, "state: " + road, new Vector2(0, 1), 5f);
            }
            Write($"arrivals: {game.Arrivals11}, slowest wait for tiles {game.ArrivalWorstWait:0.00} s");
            yield return StateLife11(game);   // round 11 (state life): regional traffic in the valley, climbing a state-town house
            yield return Visuals11(game);   // round 11 (world visuals): flying high over the state, a state garage at night
            game.RestartAtSafehouse();
            yield return new WaitForSeconds(2f);
            yield return Drive(game, "back home, driving through Port Aurora", new Vector2(0, 1), 8f);
            yield return Drive(game, "Port Aurora turn", new Vector2(-0.8f, 0.8f), 5f);
            yield return Race11(game);   // round 11 (racing): a challenge accepted, the rolling start, mid-race HUD, results
            if (game.City.CurrentVehicle != null) game.ScriptEnterExit();
            yield return new WaitForSeconds(2f);
            yield return Drive(game, "on foot, walking", new Vector2(0, 1), 5f);
            yield return Stop(game, "on foot near people", null);
            yield return People11(game);   // round 11 (street life): people chatting by the player, a stare reaction
            yield return Stop(game, "phone open", () => game.OpenPhone());
            yield return Stop(game, "phone closed", () => game.Phone.Close());
            Write($"tour end: {problems} problems noted");
            File.WriteAllText(Path.Combine(Application.persistentDataPath, "tour_done.txt"), "done");
        }

        /// <summary>Round 11 (state life): two stops, ≤ 6 s each. (1) A farm town's street in Harvest Valley, driving: the
        /// traffic around is the valley's mix (vans, work trucks, the odd tow truck) and cars sit parked along the kerbs.
        /// (2) On foot in a state suburb's yard, running at a house, jumping and climbing to its roof.</summary>
        IEnumerator StateLife11(Bootstrap game)
        {
            // (1) The valley road.
            var farm = Array.Find(SolaraTowns.All, t => t.Kind == TownKind.FarmTown && t.Region == "Harvest Valley")
                       ?? Array.Find(SolaraTowns.All, t => t.Kind == TownKind.FarmTown);
            // The tiles are made off the main thread first (scanning them here must not generate a chunk in a frame).
            if (farm != null) yield return Prefetch(SolaraFrame.ToSim(farm.AvenueX, farm.AvenueY));
            if (farm != null && TownRoad(game.City.District, farm, out var at, out double heading))
            {
                if (game.City.CurrentVehicle == null) game.RestartAtSafehouse();
                game.ArriveAt(at, heading, farm.Name);
                for (float w = 0f; w < 14f && game.Arriving; w += Time.unscaledDeltaTime) yield return null;
                yield return Drive(game, "state life: valley road with regional traffic, " + farm.Name, new Vector2(0, 1), 5.5f);
                var c = game.City;
                var mix = StateDensity.At(c.PlayerPosition);
                int near = 0, local = 0;
                foreach (var t in c.Traffic)
                {
                    var v = c.Vehicles[t.Vehicle];
                    if ((v.State.Position - c.PlayerPosition).Length > TrafficRules.StrayDistance) continue;
                    near++;
                    if (Array.IndexOf(mix.Cars, v.Model) >= 0) local++;
                }
                Write($"regional traffic: {near} near, {local} of the {mix.Region} mix, {c.RegionalSwaps} swapped, {c.StateParked?.Parked ?? 0} parked");
            }
            else Write("no farm town street");

            // (2) A house in a state suburb.
            var town = Array.Find(SolaraTowns.All, t => t.Kind == TownKind.Suburb && !SolaraFrame.InPortAuroraKm(t.CX, t.CY));
            if (town != null) yield return Prefetch(SolaraFrame.ToSim(town.CX, town.CY));
            if (town != null && HouseYard(game.City.District, town, out var yard))
            {
                if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); yield return new WaitForSeconds(1.2f); }
                game.ArriveAt(yard, 0, town.Name);   // heading 0 = sim +x, at the house
                for (float w = 0f; w < 14f && game.Arriving; w += Time.unscaledDeltaTime) yield return null;
                Write("STOP state life: climbing a house in " + town.Name + Where(game));
                game.ScriptStick = new Vector2(0, 1);
                for (float t = 0f; t < 5.5f; t += Time.unscaledDeltaTime)
                {
                    var mv = game.Moves;
                    if (mv != null && mv.State == MoveState.Ground && game.City.PlayerElevation < 0.3 && t > 0.6f && t < 3f) game.ScriptJump = true;
                    yield return null;
                }
                game.ScriptStick = Vector2.zero;
                Write($"house climb: elevation {game.City.PlayerElevation:0.0} m, {game.Moves?.State}");
            }
            else Write("no state house yard");
        }

        static IEnumerator Prefetch(Vec2 at)
        {
            StatePrefetch.Request(at, 1);
            for (float w = 0f; w < 10f && !StatePrefetch.Ready(at, 1); w += Time.unscaledDeltaTime) yield return null;
        }

        /// <summary>A road tile near a town's avenue, and a heading along it.</summary>
        static bool TownRoad(District d, StateTown t, out Vec2 at, out double heading)
        {
            var c = d.Coord(SolaraFrame.ToSim(t.AvenueX, t.AvenueY));
            at = default; heading = 0;
            for (int r = 0; r < 14; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        var k = new TileCoord(c.Col + dx, c.Row + dy);
                        if (d.Tile(k) != TileKind.Road) continue;
                        at = d.Center(k);
                        bool ew = d.Tile(new TileCoord(k.Col + 1, k.Row)).IsRoad() && d.Tile(new TileCoord(k.Col - 1, k.Row)).IsRoad();
                        heading = ew ? 0 : Math.PI / 2;
                        return true;
                    }
            return false;
        }

        /// <summary>A lawn tile with a house's building tile on its +x side (the climb test's setup).</summary>
        static bool HouseYard(District d, StateTown town, out Vec2 at)
        {
            var centre = d.Coord(SolaraFrame.ToSim(town.CX, town.CY));
            at = default;
            for (int r = centre.Row - 30; r < centre.Row + 30; r++)
                for (int c = centre.Col - 30; c < centre.Col + 30; c++)
                {
                    var k = d.Tile(new TileCoord(c, r));
                    if (k.IsSolid() || k.IsRoad() || d.Tile(new TileCoord(c - 1, r)).IsSolid()) continue;
                    if (d.Tile(new TileCoord(c + 1, r)) != TileKind.Building) continue;
                    at = d.Center(new TileCoord(c, r)) - new Vec2(2 * Units.PointsPerMetre, 0);
                    return true;
                }
            return false;
        }

        /// <summary>Round 11 (world visuals): a jet level at 1,600 m heading inland over the bay (the state should read clearly,
        /// hazier toward the horizon, never an edge of the world), then a tuning garage in the state at night (its sign and
        /// strips in the shop's cyan, the bay lit warm, a cyan pool on the apron). Two stops, ≤ 6 s each.</summary>
        IEnumerator Visuals11(Bootstrap game)
        {
            Bootstrap.ParkedAircraft jet = null;
            try
            {
                game.RestartAtSafehouse();
                if (game.City.CurrentVehicle != null) game.ScriptEnterExit();
                var me = Units.ToWorld(game.City.PlayerPosition);
                jet = new Bootstrap.ParkedAircraft { Id = VehicleID.Starling, At = me + new Vector3(0f, 0f, 6f), Yaw = 270f, Place = "tour" };
                game.Hangar.Add(jet);
                if (game.BoardAircraft(jet)) game.Flight.Airborne(new V3(me.x - 400f, 1600f, me.z - 600f), 120);
            }
            catch (Exception e) { Write($"ERROR at flight setup: {e.Message}"); }
            Write("STOP flying above the state, 1600 m" + Where(game));
            for (float t = 0f; t < 5.5f && game.Flying; t += Time.unscaledDeltaTime)
            {
                var f = game.Flight;
                game.ScriptFlightInput = new FlightInput { Pitch = Math.Max(-1, Math.Min(1, (0.02 - f.Pitch) * 4)), Throttle = 0.75 };
                yield return null;
            }
            game.ScriptFlightInput = null;
            game.RestartAtSafehouse();
            if (jet != null) { game.Hangar.Remove(jet); jet.View?.Destroy(); }
            yield return new WaitForSeconds(1f);
            StateSite shop = null;
            foreach (var st in SolaraSites.All) if (st.Kind == AnchorKind.TuneShop && st.Region != "Port Aurora") { shop = st; break; }
            if (shop == null) { Write("no state tuning garage"); yield break; }
            game.City.Teleport(shop.SimPosition - new Vec2(Math.Cos(shop.SimHeading), Math.Sin(shop.SimHeading)) * (12 * Units.PointsPerMetre), shop.SimHeading);
            game.SetHour(22.3f);
            yield return new WaitForSeconds(1.5f);
            yield return Stop(game, "state garage at night: " + shop.Name, null);
            game.SetHour(13f);
        }

        /// <summary>Round 11 (street life): two stops, ≤ 6 s each. (1) Two people right by the player (held still, the player
        /// turned to face them) say a line each in speech bubbles: small talk at street level, text-size bubbles. (2) The
        /// player stares at one of them until they glance back, ask "can I help you?" and react (annoyed, flustered,
        /// flattered, creeped out, a staring contest or a laugh) with a bubble.</summary>
        IEnumerator People11(Bootstrap game)
        {
            var life = game.Npc10;
            if (life == null || game.City == null || !game.City.IsOnFoot) { Write("people11 skipped (no street or not on foot)"); yield break; }
            int id = -1; HumanView view = null;
            for (int k = 0; k < 90 && !game.Npc10Nearest(out id, out view, 1.5f); k++) yield return null;
            if (view == null) { Write("people11: nobody near"); yield break; }
            life.HoldForTest(id, 14f);
            var at = game.Npc10SimPosition(id);
            if (at.HasValue)
            {
                // Stand 3 m off them on open ground, facing them.
                for (int k = 0; k < 8; k++)
                {
                    var spot = at.Value + Vec2.Unit(k * Math.PI / 4) * (3 * Units.PointsPerMetre);
                    if (game.City.District.Tile(spot).IsSolid()) continue;
                    var to = at.Value - spot;
                    game.City.Teleport(spot, Math.Atan2(to.Y, to.X));
                    break;
                }
            }
            yield return new WaitForSeconds(0.6f);
            // The stare starts now (it takes 5-8 s to come to a reaction), so the second stop stays short.
            int r0 = life.StareReactions;
            life.StareOverride = id;
            try
            {
                NpcVoice.Say(view, LineCat.Greeting, id);
                if (game.Npc10Nearest(out int id2, out var other, 1.0f) && other != view) { life.HoldForTest(id2, 8f); NpcVoice.Say(other, LineCat.Ambient, id2 * 7 + 1); }
            }
            catch (Exception e) { Write($"ERROR at people11 chat: {e.Message}"); }
            Write("STOP people chatting near the player: \"" + (game.Bubbles10.LastText ?? "") + "\"" + Where(game));
            yield return new WaitForSeconds(4.5f);
            life.HoldForTest(id, 10f);
            Write("STOP staring at someone (glance, question, reaction)" + Where(game));
            for (float w = 0f; w < 6f && life.StareReactions == r0; w += Time.unscaledDeltaTime) yield return null;
            life.StareOverride = -1;
            Write(life.StareReactions > r0 ? $"stare reaction: {life.LastReaction}, \"{game.Bubbles10.LastText}\"" : "PROBLEM no stare reaction in 6 s");
            if (life.StareReactions == r0) problems++;
            yield return new WaitForSeconds(1.5f);
            life.HoldForTest(id, 0f);
        }

        /// <summary>Round 11 (racing), three stops ≤ 6 s each: (1) a challenger pulled alongside and RACE pressed - the
        /// route plans in the background, then the start lights count down on a rolling start (lights centre-top, the
        /// challenger beside); (2) the race HUD mid-race next to the driving dash, the AI racer pulling away ahead; (3) QUIT
        /// → the results card. Logs the plan time and how far the AI got.</summary>
        IEnumerator Race11(Bootstrap game)
        {
            if (game.City.CurrentVehicle == null) { Write("race11 skipped (not driving)"); yield break; }
            game.ScriptStick = new Vector2(0f, 0.7f);
            bool spawned = false;
            for (int k = 0; k < 6 && !spawned; k++) { spawned = game.ScriptChallenge(); if (!spawned) yield return new WaitForSeconds(0.5f); }
            if (!spawned) { game.ScriptStick = Vector2.zero; Write("race11: no challenger could spawn here"); yield break; }
            for (float w = 0f; w < 3f && !game.ChallengeOffered; w += 0.25f) { game.ScriptPullAlongside(); yield return new WaitForSeconds(0.25f); }
            game.AcceptChallenge();
            for (float w = 0f; w < 2f && game.Planning; w += Time.unscaledDeltaTime) yield return null;
            Write($"STOP race11: challenge accepted, rolling start lights (planned in {game.LastPlanMs:0} ms, racing {game.Racing}){Where(game)}");
            yield return new WaitForSeconds(4.5f);
            if (!game.Racing) { game.ScriptStick = Vector2.zero; Write("race11: the race didn't start"); yield break; }
            game.ScriptStick = new Vector2(0f, 1f);
            double ai0 = game.Race.Entrants.Count > 1 ? game.Race.Entrants[1].Progress : 0;
            yield return new WaitForSeconds(1f);
            Write("STOP race11: mid-race HUD beside the dash" + Where(game));
            yield return new WaitForSeconds(5f);
            double ai1 = game.Race.Entrants.Count > 1 ? game.Race.Entrants[1].Progress : 0;
            Write($"race11: AI racer drove {(ai1 - ai0) / Units.PointsPerMetre:0} m in 6 s");
            game.ScriptStick = Vector2.zero;
            game.QuitRace();
            Write("STOP race11: results card" + Where(game));
            yield return new WaitForSeconds(4f);
            game.CloseRaceResults();
        }

        IEnumerator Stop(Bootstrap game, string what, Action act)
        {
            try { act?.Invoke(); } catch (Exception e) { Write($"ERROR at {what}: {e.Message}"); }
            Write("STOP " + what + Where(game));
            yield return new WaitForSeconds(5f);
        }

        IEnumerator Drive(Bootstrap game, string what, Vector2 stick, float seconds)
        {
            Write("STOP " + what + Where(game));
            game.ScriptStick = stick;
            yield return new WaitForSeconds(seconds);
            game.ScriptStick = Vector2.zero;
        }

        static string Where(Bootstrap game)
        {
            var c = game.City;
            if (c == null) return "";
            var p = c.PlayerPosition;
            string zone;
            try { zone = c.District.NeighborhoodName(p); } catch (Exception) { zone = "?"; }
            return $"  @ {p.X / Units.PointsPerMetre:0},{p.Y / Units.PointsPerMetre:0} m, {zone}, {(c.CurrentVehicle != null ? "driving " + c.CurrentVehicle.Model : "on foot")}, " +
                   $"{c.Player.Speed / Units.PointsPerMetre * 3.6:0} km/h";
        }

        /// <summary>Every 0.25 s: the player inside a drawn building box, under the ground, or a slow frame.</summary>
        IEnumerator Watch(Bootstrap game)
        {
            float worst = 0f;
            double lastReport = -10;
            while (true)
            {
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                var c = game.City;
                var map = ClimbMap.Current;
                if (c != null && map != null && Time.realtimeSinceStartup - lastReport > 3)
                {
                    var p = c.PlayerPosition;
                    for (int i = 0; i < map.Slots; i++)
                    {
                        var b = map[i];
                        if (!b.Live || b.Bottom > 2.2 || b.Top - b.Bottom < 2.0 || b.Kind == ClimbKind.Fence || b.Kind == ClimbKind.Pole) continue;
                        if (!b.Area.Contains(p)) continue;
                        if (c.IsOnFoot && c.PlayerElevation >= b.Top - 0.5) continue;   // standing on its roof
                        problems++;
                        lastReport = Time.realtimeSinceStartup;
                        Write($"PROBLEM inside a drawn {b.Kind} (top {b.Top:0.0} m){Where(game)} tile {c.District.Tile(p)}");
                        break;
                    }
                }
                if (worst > 0.25f) { Write($"slow frame {worst * 1000f:0} ms"); worst = 0f; }
                yield return new WaitForSeconds(0.25f);
            }
        }

        static bool OnRoad(string road, double fraction, out Vec2 at, out double heading)
        {
            at = default; heading = 0;
            var r = SolaraRoads.Net.Roads.Find(x => x.Name == road);
            if (r == null) return false;
            var p = r.Line.At(r.Line.Length * fraction, out var dir);
            heading = SolaraFrame.SimHeading(dir.X, dir.Y);
            at = SolaraFrame.ToSim(p);
            return true;
        }
    }
}
#endif
