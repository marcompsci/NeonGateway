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
