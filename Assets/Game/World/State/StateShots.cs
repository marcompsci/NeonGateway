using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 map renders (Shots): the whole of Solara State from very high, the bay area, the Grizzly Mountains at
    /// Mirrormere Lake, Ashgrove (the valley city), Starline (the south) and the desert at Calima Springs, plus a
    /// street-level look in Ashgrove. Each builds the streamed world around its view synchronously.
    /// </summary>
    public static class StateShots
    {
        static StateWorld last;

        public static void Add(List<Shots.Shot> list)
        {
            list.Add(Shot("state_aerial", 15.2f, 120000f, 0.0, 0.0, 0, (7.5, -9.0, 44000.0), (7.5, 0.5, 0.0), 50f, 0));
            list.Add(Shot("bay_area_aerial", 16.4f, 30000f, 0.8, -1.6, 3, (1.9, -7.2, 4200.0), (0.7, 0.4, 0.0), 52f, 4));
            list.Add(Shot("grizzly_mountains", 14.5f, 30000f, 7.6, 5.0, 3, (6.1, 3.3, 1500.0), (8.0, 5.8, 520.0), 55f, 2));
            list.Add(Shot("valley_city", 17.2f, 20000f, 9.2, -4.55, 3, (8.25, -5.55, 300.0), (9.3, -4.45, 30.0), 54f, 1.6f));
            list.Add(Shot("southern_city", 16.8f, 25000f, 12.6, -14.4, 3, (11.85, -15.55, 520.0), (12.75, -14.05, 80.0), 55f, 1.6f));
            list.Add(Shot("desert", 17.6f, 25000f, 17.6, -15.6, 2, (16.3, -16.6, 980.0), (17.75, -15.3, 60.0), 55f, 2));
            list.Add(Shot("state_street", 11.5f, 4000f, 9.28, -4.6, 1, (9.248, -4.62, 0.0), (9.30, -4.585, 0.0), 58f, 1, street: true));
        }

        /// <summary>A shot: chunks around (fx, fy) km in `rings`; eye and target in geo km with heights in metres (above the
        /// ground when `street`).</summary>
        static Shots.Shot Shot(string name, float hour, float farClip, double fx, double fy, int rings, (double x, double y, double h) eye, (double x, double y, double h) at, float fov, float fog, bool street = false)
        {
            return new Shots.Shot
            {
                Name = name, Hour = hour, FarClip = farClip,
                Build = (root, sky) =>
                {
                    last?.Stop();
                    // The painted backdrop hills of the city are replaced by the state.
                    foreach (var n in new[] { "HillsNorth", "HillsWest", "Headland", "FarShore", "FarSkyline", "FarLights" })
                    {
                        var t = Find(root, n);
                        if (t != null) t.gameObject.SetActive(false);
                    }
                    var world = new StateWorld(root);
                    last = world;
                    world.Far.BuildNow();
                    if (rings > 0) world.BuildNow(StateChunkBuilder.U(fx, fy, 0), rings, 2);
                    sky.FogScale = fog <= 0 ? 30f : fog;
                    Vector3 e, a;
                    if (street)
                    {
                        e = StateChunkBuilder.U(eye.x, eye.y, StateWorld.GroundSim(SolaraFrame.ToSim(eye.x, eye.y)) + 1.7);
                        a = StateChunkBuilder.U(at.x, at.y, StateWorld.GroundSim(SolaraFrame.ToSim(at.x, at.y)) + 4.0);
                    }
                    else
                    {
                        // Round 11: never inside a hill (the round-9 desert shot sat 220 m inside the Ember range and
                        // showed roads hanging across the sky): at least 120 m over the highest ground within 600 m.
                        double hill = -1e9;
                        for (int k = 0; k < 25; k++)
                            hill = System.Math.Max(hill, SolaraShape.Height(eye.x + (k % 5 - 2) * 0.3, eye.y + (k / 5 - 2) * 0.3));
                        e = StateChunkBuilder.U(eye.x, eye.y, System.Math.Max(eye.h, hill + 120.0));
                        a = StateChunkBuilder.U(at.x, at.y, at.h);
                        sky.Altitude = e.y;
                    }
                    Debug.Log($"[NG State] shot {name}: {world.Loaded} chunks, {world.Triangles / 1000}k triangles, far {world.Far.BlocksBuilt} blocks");
                    return (e, a, fov);
                }
            };
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }
    }
}
