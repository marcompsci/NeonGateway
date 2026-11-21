using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>Collects quads and boxes per material and bakes them into one mesh with submeshes.
    /// Front faces are clockwise seen from outside (Unity's convention).</summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color> col = new List<Color>();
        readonly List<Material> mats = new List<Material>();
        readonly List<List<int>> tris = new List<List<int>>();

        public int VertexCount => v.Count;

        List<int> Sub(Material m)
        {
            int i = mats.IndexOf(m);
            if (i < 0) { mats.Add(m); tris.Add(new List<int>()); i = mats.Count - 1; }
            return tris[i];
        }

        /// <summary>A quad a-b-c-d listed clockwise as seen from the side it faces.</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uva, Vector2 uvb, Vector2 uvc, Vector2 uvd, Color? tint = null)
        {
            var nn = Vector3.Cross(b - a, c - a).normalized;
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
            uv.Add(uva); uv.Add(uvb); uv.Add(uvc); uv.Add(uvd);
            var t = tint ?? Color.white;
            col.Add(t); col.Add(t); col.Add(t); col.Add(t);
            var l = Sub(m);
            l.Add(s); l.Add(s + 1); l.Add(s + 2);
            l.Add(s); l.Add(s + 2); l.Add(s + 3);
        }

        /// <summary>A horizontal rectangle facing up, UVs in metres (scaled).</summary>
        public void Floor(Material m, float x0, float z0, float x1, float z1, float y, float uvScale = 1f)
        {
            Quad(m, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
                 new Vector2(x0, z0) * uvScale, new Vector2(x0, z1) * uvScale, new Vector2(x1, z1) * uvScale, new Vector2(x1, z0) * uvScale);
        }

        /// <summary>An axis-aligned box (min/max corners). Side UVs in metres: u along the wall, v up.</summary>
        public void Box(Material side, Material top, Vector3 min, Vector3 max, bool bottom = false, float uvScale = 1f, Material bottomMat = null)
        {
            float x0 = min.x, y0 = min.y, z0 = min.z, x1 = max.x, y1 = max.y, z1 = max.z;
            float w = x1 - x0, d = z1 - z0, h = y1 - y0;
            // South (-z)
            Quad(side, new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0),
                 new Vector2(x0, y0) * uvScale, new Vector2(x0, y1) * uvScale, new Vector2(x1, y1) * uvScale, new Vector2(x1, y0) * uvScale);
            // North (+z)
            Quad(side, new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1),
                 new Vector2(-x1, y0) * uvScale, new Vector2(-x1, y1) * uvScale, new Vector2(-x0, y1) * uvScale, new Vector2(-x0, y0) * uvScale);
            // West (-x)
            Quad(side, new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0),
                 new Vector2(-z1, y0) * uvScale, new Vector2(-z1, y1) * uvScale, new Vector2(-z0, y1) * uvScale, new Vector2(-z0, y0) * uvScale);
            // East (+x)
            Quad(side, new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1),
                 new Vector2(z0, y0) * uvScale, new Vector2(z0, y1) * uvScale, new Vector2(z1, y1) * uvScale, new Vector2(z1, y0) * uvScale);
            if (top != null) Floor(top, x0, z0, x1, z1, y1, uvScale);
            if (bottom)
                Quad(bottomMat ?? top ?? side, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1),
                     Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
        }

        /// <summary>An upright n-sided prism (posts, bins, tanks, hydrants), capped on top.</summary>
        public void Cylinder(Material side, Material top, Vector3 bottom, float radius, float height, int sides = 8)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                var p0 = bottom + new Vector3(Mathf.Cos(a0) * radius, 0, Mathf.Sin(a0) * radius);
                var p1 = bottom + new Vector3(Mathf.Cos(a1) * radius, 0, Mathf.Sin(a1) * radius);
                var up = Vector3.up * height;
                Quad(side, p0, p0 + up, p1 + up, p1, new Vector2(a0 * radius, 0), new Vector2(a0 * radius, height), new Vector2(a1 * radius, height), new Vector2(a1 * radius, 0));
                if (top != null)
                {
                    var c = bottom + Vector3.up * height;
                    Quad(top, c, p1 + up, p0 + up, c, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                }
            }
        }

        static readonly Vector3[] Ico = BuildIco();
        static Vector3[] BuildIco()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized;
            return v;
        }
        static readonly int[] IcoTris =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };

        /// <summary>A faceted blob (an icosahedron, squashed by `scale`): tree crowns, shrubs.</summary>
        public void Blob(Material m, Vector3 centre, Vector3 scale)
        {
            for (int i = 0; i < IcoTris.Length; i += 3)
            {
                // The list winds so Cross(b - a, c - a) points outward: the side this builder treats as the front.
                var a = centre + Vector3.Scale(Ico[IcoTris[i]], scale);
                var b = centre + Vector3.Scale(Ico[IcoTris[i + 1]], scale);
                var c = centre + Vector3.Scale(Ico[IcoTris[i + 2]], scale);
                var nn = Vector3.Cross(b - a, c - a).normalized;
                int s = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(nn); n.Add(nn); n.Add(nn);
                uv.Add(new Vector2(a.x, a.y)); uv.Add(new Vector2(b.x, b.y)); uv.Add(new Vector2(c.x, c.y));
                col.Add(Color.white); col.Add(Color.white); col.Add(Color.white);
                var l = Sub(m);
                l.Add(s); l.Add(s + 1); l.Add(s + 2);
            }
        }

        /// <summary>A flat rectangle standing on edge, facing `normal` (signs, awnings' faces). Single-sided.</summary>
        public void Panel(Material m, Vector3 centre, Vector3 normal, float width, float height, Rect uvRect)
        {
            var nn = normal.normalized;
            var right = Vector3.Cross(nn, Vector3.up).normalized * (width * 0.5f);
            var up = Vector3.up * (height * 0.5f);
            Quad(m, centre - right - up, centre - right + up, centre + right + up, centre + right - up,
                 new Vector2(uvRect.xMin, uvRect.yMin), new Vector2(uvRect.xMin, uvRect.yMax), new Vector2(uvRect.xMax, uvRect.yMax), new Vector2(uvRect.xMax, uvRect.yMin));
        }

        public GameObject Bake(string name, Transform parent, bool shadows = true, bool receive = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetColors(col);
            mesh.subMeshCount = tris.Count;
            for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats.ToArray();
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = receive;
            return go;
        }
    }
}
