using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Where the job wants you, in the street: a see-through glowing column over each target zone, with a
    /// gold arrow bobbing and turning above it. Pooled (six), updated without allocating.
    /// </summary>
    public sealed class WorldMarkers
    {
        sealed class Marker
        {
            public GameObject Root;
            public Transform Column, Ring, Arrow;
        }

        readonly List<Marker> markers = new List<Marker>();
        readonly Transform parent;
        static Mesh arrowMesh;
        float t;

        public WorldMarkers(Transform parent)
        {
            this.parent = parent;
            for (int i = 0; i < 6; i++) markers.Add(Make(i));
        }

        Marker Make(int i)
        {
            var m = new Marker { Root = new GameObject("Marker " + i) };
            m.Root.transform.SetParent(parent, false);
            var cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            m.Column = Part(m.Root.transform, "Column", cyl, Mats.Clear("marker.column", new Color(1f, 0.8f, 0.25f, 0.22f), 0.2f));
            m.Ring = Part(m.Root.transform, "Ring", cyl, Mats.Glow("marker.ring", new Color(1f, 0.8f, 0.2f), new Color(4f, 2.8f, 0.6f)));
            m.Arrow = Part(m.Root.transform, "Arrow", ArrowMesh, Mats.Glow("marker.arrow", new Color(1f, 0.82f, 0.25f), new Color(6f, 4.2f, 1f)));
            m.Root.SetActive(false);
            return m;
        }

        static Transform Part(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>A chunky arrow pointing down (a box shaft on a four-sided head).</summary>
        static Mesh ArrowMesh
        {
            get
            {
                if (arrowMesh != null) return arrowMesh;
                var v = new List<Vector3>();
                var tris = new List<int>();
                void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
                {
                    int i = v.Count;
                    v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                    tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                }
                void Tri(Vector3 a, Vector3 b, Vector3 c)
                {
                    int i = v.Count;
                    v.Add(a); v.Add(b); v.Add(c);
                    tris.AddRange(new[] { i, i + 1, i + 2 });
                }
                float s = 0.28f, h0 = 0.9f, h1 = 2.0f, w = 0.8f;
                // Shaft (four sides and a top).
                var p = new[] { new Vector3(-s, h0, -s), new Vector3(s, h0, -s), new Vector3(s, h0, s), new Vector3(-s, h0, s) };
                var q = new[] { new Vector3(-s, h1, -s), new Vector3(s, h1, -s), new Vector3(s, h1, s), new Vector3(-s, h1, s) };
                for (int k = 0; k < 4; k++) Quad(p[k], q[k], q[(k + 1) % 4], p[(k + 1) % 4]);
                Quad(q[0], q[3], q[2], q[1]);
                // Head: a pyramid pointing down to y = 0.
                var tip = Vector3.zero;
                var b4 = new[] { new Vector3(-w, h0, -w), new Vector3(w, h0, -w), new Vector3(w, h0, w), new Vector3(-w, h0, w) };
                for (int k = 0; k < 4; k++) Tri(tip, b4[(k + 1) % 4], b4[k]);
                Quad(b4[0], b4[3], b4[2], b4[1]);
                arrowMesh = new Mesh { name = "marker.arrow" };
                arrowMesh.SetVertices(v);
                arrowMesh.SetTriangles(tris, 0);
                arrowMesh.RecalculateNormals();
                arrowMesh.RecalculateBounds();
                return arrowMesh;
            }
        }

        public void Update(List<ZoneID> zones, District district, float dt)
        {
            t += dt;
            for (int i = 0; i < markers.Count; i++)
            {
                var m = markers[i];
                bool on = zones != null && i < zones.Count && district.Zones.ContainsKey(zones[i]);
                if (m.Root.activeSelf != on) m.Root.SetActive(on);
                if (!on) continue;
                var rect = district.Zones[zones[i]].Rect;
                var c = Units.ToWorld(rect.Center);
                float w = (float)rect.Width * Units.Metre, h = (float)rect.Height * Units.Metre;
                m.Root.transform.position = c;
                // Cylinder.fbx is 2 m tall, 1 m across.
                m.Column.localScale = new Vector3(w * 0.9f, 2.2f, h * 0.9f);
                m.Column.localPosition = new Vector3(0, 2.2f, 0);
                float pulse = 1f + 0.04f * Mathf.Sin(t * 4f + i);
                m.Ring.localScale = new Vector3(w * 0.92f * pulse, 0.04f, h * 0.92f * pulse);
                m.Ring.localPosition = new Vector3(0, 0.06f, 0);
                m.Arrow.localPosition = new Vector3(0, 5.2f + 0.45f * Mathf.Sin(t * 2.6f + i), 0);
                m.Arrow.localRotation = Quaternion.Euler(0, t * 90f + i * 40, 0);
                m.Arrow.localScale = Vector3.one * 1.2f;
            }
        }

        public void Hide() => Update(null, null, 0);

        // Starts as the normal-mode colour, so the first SetPalette (colour-blind mode off) changes nothing.
        Color palette = Ui.Gold;

        /// <summary>Recolours the job markers (the colour-blind-safe palette swaps gold for a clearer yellow).</summary>
        public void SetPalette(Color c)
        {
            if (c == palette) return;
            palette = c;
            Mats.Find("marker.column")?.SetColor("_BaseColor", new Color(c.r, c.g, c.b, 0.22f));
            var ring = Mats.Find("marker.ring");
            if (ring != null) { ring.SetColor("_BaseColor", c); ring.SetColor("_EmissionColor", c * 4f); }
            var arrow = Mats.Find("marker.arrow");
            if (arrow != null) { arrow.SetColor("_BaseColor", c); arrow.SetColor("_EmissionColor", c * 6f); }
        }
    }
}
