using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 11: the state's garages read as lit, open places at night. Their workshops are baked into the chunk meshes
    /// (StateChunkBuilder.GarageDressing; the neon now takes its colour through <see cref="Mats.VertexGlow"/>), and two
    /// pooled point lights follow the nearest garage within reach of the camera: a warm work light under the bay roof and
    /// a pool of the shop's colour over the apron. Two lights in all, whatever the number of shops: no extra draw calls
    /// beyond the lit objects themselves, nothing allocated per frame (the garage list is built once).
    /// </summary>
    public sealed class StateGarageLights
    {
        const float Reach = 260f;          // metres from the camera's ground point
        readonly Light bay, apron;
        static List<StateSite> garages;
        float clock;
        int current = -1;

        /// <summary>The garage the lights are on now (-1 none), for the smoke test.</summary>
        public int Current => current;
        public bool On => bay.enabled;

        public StateGarageLights(Transform parent)
        {
            bay = Make(parent, "GarageBayLight", 20f);
            apron = Make(parent, "GarageApronLight", 22f);
        }

        static Light Make(Transform parent, string name, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            l.enabled = false;
            return l;
        }

        static List<StateSite> Garages()
        {
            if (garages != null) return garages;
            garages = new List<StateSite>();
            foreach (var s in SolaraSites.All) if (s.IsGarage) garages.Add(s);
            return garages;
        }

        /// <summary>Per frame (cheap: the search runs twice a second).</summary>
        public void Tick(Vector3 focus, float night, float dt)
        {
            if (night < 0.35f) { if (bay.enabled) { bay.enabled = false; apron.enabled = false; current = -1; } return; }
            clock -= dt;
            if (clock <= 0f)
            {
                clock = 0.5f;
                int best = -1;
                float bd = Reach * Reach;
                var list = Garages();
                for (int i = 0; i < list.Count; i++)
                {
                    var w = Units.ToWorld(list[i].BaySimPosition);
                    float dx = w.x - focus.x, dz = w.z - focus.z, d = dx * dx + dz * dz;
                    if (d < bd) { bd = d; best = i; }
                }
                if (best != current)
                {
                    current = best;
                    if (best >= 0) Place(bay, apron, list[best]);
                }
            }
            bool on = current >= 0;
            bay.enabled = on; apron.enabled = on;
            if (on)
            {
                bay.intensity = 75f * night;
                apron.intensity = 70f * night;
            }
        }

        /// <summary>Positions the two lights at a garage (bay under the roof, apron pool toward the gate).</summary>
        static void Place(Light bay, Light apron, StateSite s)
        {
            var b = s.BaySimPosition; var g = s.SimPosition;
            var bw = Units.ToWorld(b, StateWorld.GroundSim(b));
            var gw = Units.ToWorld(g, StateWorld.GroundSim(g));
            bay.transform.position = bw + Vector3.up * 5.6f;
            bay.color = new Color(1f, 0.9f, 0.76f);
            var mid = Vector3.Lerp(gw, bw, 0.45f);
            apron.transform.position = mid + Vector3.up * 6.5f;
            apron.color = Color.Lerp(Color.white, GarageSiteProps.KindColour(s.Kind), 0.75f);
        }

        /// <summary>Preview renders (no frame loop): the two lights at a garage now, at full night strength.</summary>
        public static void ForShot(Transform root, StateSite s)
        {
            var l = new StateGarageLights(root);
            Place(l.bay, l.apron, s);
            l.bay.enabled = l.apron.enabled = true;
            l.bay.intensity = 75f; l.apron.intensity = 70f;
        }
    }
}
