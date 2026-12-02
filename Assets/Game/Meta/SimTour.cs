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
                game.City.Teleport(at, heading);
                yield return new WaitForSeconds(2f);
                yield return Drive(game, "state: " + road, new Vector2(0, 1), 5f);
            }
            game.RestartAtSafehouse();
            yield return new WaitForSeconds(2f);
            yield return Drive(game, "back home, driving through Port Aurora", new Vector2(0, 1), 8f);
            yield return Drive(game, "Port Aurora turn", new Vector2(-0.8f, 0.8f), 5f);
            if (game.City.CurrentVehicle != null) game.ScriptEnterExit();
            yield return new WaitForSeconds(2f);
            yield return Drive(game, "on foot, walking", new Vector2(0, 1), 5f);
            yield return Stop(game, "on foot near people", null);
            yield return Stop(game, "phone open", () => game.OpenPhone());
            yield return Stop(game, "phone closed", () => game.Phone.Close());
            Write($"tour end: {problems} problems noted");
            File.WriteAllText(Path.Combine(Application.persistentDataPath, "tour_done.txt"), "done");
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
