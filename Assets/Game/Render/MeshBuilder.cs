using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>Collects quads and boxes per material and bakes them into one mesh with submeshes.
    /// Front faces are clockwise seen from outside (Unity's convention). UV0 is 3D: xy as usual, z the atlas cell
    /// for the city shader (0 for everything else). Vertex colours are bytes (tints, the window-light seed).</summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector3> uv = new List<Vector3>();
        readonly List<Color32> col = new List<Color32>();
        readonly List<Material> mats = new List<Material>();
        readonly List<List<int>> tris = new List<List<int>>();
        static readonly Color32 White = new Color32(255, 255, 255, 255);

        public int VertexCount => v.Count;
        public bool Empty => v.Count == 0;

        List<int> Sub(Material m)
        {
            int i = mats.IndexOf(m);
            if (i < 0) { mats.Add(m); tris.Add(new List<int>()); i = mats.Count - 1; }
            return tris[i];
        }

        /// <summary>A quad a-b-c-d listed clockwise as seen from the side it faces.</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uva, Vector2 uvb, Vector2 uvc, Vector2 uvd, Color? tint = null)
        {
            Color32 t = tint.HasValue ? (Color32)tint.Value : White;
            AQuad(m, a, b, c, d, uva, uvb, uvc, uvd, 0, t);
        }

        /// <summary>An atlas quad: UVs in cell tiles, `cell` the atlas cell, `tint` the paint (alpha = light seed).</summary>
        public void AQuad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uva, Vector2 uvb, Vector2 uvc, Vector2 uvd, int cell, Color32 tint)
        {
            var nn = Vector3.Cross(b - a, c - a).normalized;
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
            uv.Add(new Vector3(uva.x, uva.y, cell)); uv.Add(new Vector3(uvb.x, uvb.y, cell));
            uv.Add(new Vector3(uvc.x, uvc.y, cell)); uv.Add(new Vector3(uvd.x, uvd.y, cell));
            col.Add(tint); col.Add(tint); col.Add(tint); col.Add(tint);
            var l = Sub(m);
            l.Add(s); l.Add(s + 1); l.Add(s + 2);
            l.Add(s); l.Add(s + 2); l.Add(s + 3);
        }

        /// <summary>A quad with a colour per corner (water: foam and shelf blend across it).</summary>
        public void Quad4(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
        {
            var nn = Vector3.Cross(b - a, c - a).normalized;
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
            uv.Add(Vector3.zero); uv.Add(Vector3.up); uv.Add(Vector3.one); uv.Add(Vector3.right);
            col.Add(ca); col.Add(cb); col.Add(cc); col.Add(cd);
            var l = Sub(m);
            l.Add(s); l.Add(s + 1); l.Add(s + 2);
            l.Add(s); l.Add(s + 2); l.Add(s + 3);
        }

        /// <summary>A triangle a-b-c (clockwise from the front) with atlas UVs.</summary>
        public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c, Vector2 uva, Vector2 uvb, Vector2 uvc, int cell, Color32 tint)
        {
            var nn = Vector3.Cross(b - a, c - a).normalized;
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nn); n.Add(nn); n.Add(nn);
            uv.Add(new Vector3(uva.x, uva.y, cell)); uv.Add(new Vector3(uvb.x, uvb.y, cell)); uv.Add(new Vector3(uvc.x, uvc.y, cell));
            col.Add(tint); col.Add(tint); col.Add(tint);
            var l = Sub(m);
            l.Add(s); l.Add(s + 1); l.Add(s + 2);
        }

        /// <summary>
        /// A vertical wall from `a` to `e` (on the ground plane; y ignored) between heights y0 and y1. It faces to the
        /// right of a→e seen from above (walking along the street side of a facade from the viewer's left to right).
        /// UVs tile the atlas cell from `uStart` metres along and `vBase` metres up.
        /// </summary>
        public void Wall(Material m, Vector3 a, Vector3 e, float y0, float y1, CityAtlas.CellInfo cell, Color32 tint, float uStart = 0f, float vBase = 0f)
        {
            float len = new Vector2(e.x - a.x, e.z - a.z).magnitude;
            var p0 = new Vector3(a.x, y0, a.z); var p1 = new Vector3(a.x, y1, a.z);
            var p2 = new Vector3(e.x, y1, e.z); var p3 = new Vector3(e.x, y0, e.z);
            float u0 = uStart / cell.Width, u1 = (uStart + len) / cell.Width;
            float v0 = (y0 - vBase) / cell.Height, v1 = (y1 - vBase) / cell.Height;
            AQuad(m, p0, p1, p2, p3, new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0), cell.Index, tint);
        }

        /// <summary>A horizontal rectangle facing up with atlas UVs in world metres / cell size.</summary>
        public void AFloor(Material m, float x0, float z0, float x1, float z1, float y, CityAtlas.CellInfo cell, Color32 tint)
        {
            float us = 1f / cell.Width, vs = 1f / cell.Height;
            AQuad(m, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
                  new Vector2(x0 * us, z0 * vs), new Vector2(x0 * us, z1 * vs), new Vector2(x1 * us, z1 * vs), new Vector2(x1 * us, z0 * vs), cell.Index, tint);
        }

        /// <summary>A box whose four sides tile an atlas cell (from its base) and whose top uses `topCell` (or none).</summary>
        public void ABox(Material side, CityAtlas.CellInfo sideCell, Color32 tint, Vector3 min, Vector3 max, Material top = null, CityAtlas.CellInfo topCell = default, Color32? topTint = null, float vBase = float.NaN)
        {
            float vb = float.IsNaN(vBase) ? min.y : vBase;
            var a = new Vector3(min.x, 0, min.z); var b = new Vector3(max.x, 0, min.z);
            var c = new Vector3(max.x, 0, max.z); var d = new Vector3(min.x, 0, max.z);
            // Walls listed so each faces outward: south a→b faces -z when walked with the wall on the left? Use explicit
            // corner order (clockwise from outside).
            Wall(side, a, b, min.y, max.y, sideCell, tint, min.x, vb);          // south (-z)
            Wall(side, c, d, min.y, max.y, sideCell, tint, -max.x, vb);         // north (+z)
            Wall(side, d, a, min.y, max.y, sideCell, tint, -max.z, vb);         // west (-x)
            Wall(side, b, c, min.y, max.y, sideCell, tint, min.z, vb);          // east (+x)
            if (top != null) AFloor(top, min.x, min.z, max.x, max.z, max.y, topCell, topTint ?? tint);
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

        /// <summary>A box turned by `yaw` degrees about its base centre (signs, cars' stand-ins, crane parts).</summary>
        public void OrientedBox(Material side, Material top, Vector3 centreBase, Vector3 size, float yaw, Color? tint = null)
        {
            var q = Quaternion.Euler(0, yaw, 0);
            Vector3 P(float x, float y, float z) => centreBase + q * new Vector3(x, y, z);
            float hx = size.x / 2, hz = size.z / 2, h = size.y;
            var c000 = P(-hx, 0, -hz); var c100 = P(hx, 0, -hz); var c101 = P(hx, 0, hz); var c001 = P(-hx, 0, hz);
            var c010 = P(-hx, h, -hz); var c110 = P(hx, h, -hz); var c111 = P(hx, h, hz); var c011 = P(-hx, h, hz);
            Quad(side, c000, c010, c110, c100, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, tint);
            Quad(side, c101, c111, c011, c001, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, tint);
            Quad(side, c001, c011, c010, c000, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, tint);
            Quad(side, c100, c110, c111, c101, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, tint);
            if (top != null) Quad(top, c010, c011, c111, c110, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, tint);
        }

        /// <summary>A thin beam from `a` to `b` with a square section `w` wide (cables, wires, struts, rails).</summary>
        public void Beam(Material m, Vector3 a, Vector3 b, float w, Color? tint = null)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            var f = d / len;
            var side = Vector3.Cross(f, Mathf.Abs(f.y) > 0.95f ? Vector3.right : Vector3.up).normalized * (w * 0.5f);
            var up = Vector3.Cross(side, f).normalized * (w * 0.5f);
            var p = new[] { -side - up, side - up, side + up, -side + up };
            for (int i = 0; i < 4; i++)
            {
                var o0 = p[i]; var o1 = p[(i + 1) % 4];
                Quad(m, a + o0, b + o0, b + o1, a + o1, Vector2.zero, new Vector2(0, len), new Vector2(1, len), Vector2.right, tint);
            }
        }

        /// <summary>An upright n-sided prism (posts, bins, tanks, hydrants), capped on top.</summary>
        public void Cylinder(Material side, Material top, Vector3 bottom, float radius, float height, int sides = 8)
        {
            Frustum(side, top, bottom, radius, radius, height, sides);
        }

        /// <summary>A tapered prism (trunks, poles, chimneys): radius r0 at the base, r1 at the top.</summary>
        public void Frustum(Material side, Material top, Vector3 bottom, float r0, float r1, float height, int sides = 8, Color? tint = null)
        {
            var up = Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                var p0 = bottom + d0 * r0; var p1 = bottom + d1 * r0;
                var q0 = bottom + up + d0 * r1; var q1 = bottom + up + d1 * r1;
                Quad(side, p0, q0, q1, p1, new Vector2(a0 * r0, 0), new Vector2(a0 * r0, height), new Vector2(a1 * r0, height), new Vector2(a1 * r0, 0), tint);
                if (top != null)
                {
                    var c = bottom + up;
                    Quad(top, c, q1, q0, c, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, tint);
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
        public void Blob(Material m, Vector3 centre, Vector3 scale, Color? tint = null)
        {
            Color32 t = tint.HasValue ? (Color32)tint.Value : White;
            for (int i = 0; i < IcoTris.Length; i += 3)
            {
                // The list winds so Cross(b - a, c - a) points outward: the side this builder treats as the front.
                var a = centre + Vector3.Scale(Ico[IcoTris[i]], scale);
                var b = centre + Vector3.Scale(Ico[IcoTris[i + 1]], scale);
                var c = centre + Vector3.Scale(Ico[IcoTris[i + 2]], scale);
                var nn = Vector3.Cross(b - a, c - a).normalized;
                // Soften the faceting a little: blend the face normal toward the blob's radial direction.
                int s = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                n.Add((nn + (a - centre).normalized * 0.6f).normalized);
                n.Add((nn + (b - centre).normalized * 0.6f).normalized);
                n.Add((nn + (c - centre).normalized * 0.6f).normalized);
                uv.Add(new Vector3(a.x, a.y, 0)); uv.Add(new Vector3(b.x, b.y, 0)); uv.Add(new Vector3(c.x, c.y, 0));
                col.Add(t); col.Add(t); col.Add(t);
                var l = Sub(m);
                l.Add(s); l.Add(s + 1); l.Add(s + 2);
            }
        }

        /// <summary>A flat rectangle standing on edge, facing `normal` (signs, awnings' faces). Single-sided.</summary>
        public void Panel(Material m, Vector3 centre, Vector3 normal, float width, float height, Rect uvRect, Color? tint = null)
        {
            var nn = normal.normalized;
            var right = Vector3.Cross(nn, Vector3.up).normalized * (width * 0.5f);
            var up = Vector3.up * (height * 0.5f);
            Quad(m, centre - right - up, centre - right + up, centre + right + up, centre + right - up,
                 new Vector2(uvRect.xMin, uvRect.yMin), new Vector2(uvRect.xMin, uvRect.yMax), new Vector2(uvRect.xMax, uvRect.yMax), new Vector2(uvRect.xMax, uvRect.yMin), tint);
        }

        /// <summary>Copies one submesh of `src` (transformed) into this builder under `mat` (parked cars, props).</summary>
        public void Append(Mesh src, int sub, Material mat, Matrix4x4 xf, List<Vector3> scratchV, List<Vector3> scratchN, List<Vector2> scratchUv, List<int> scratchT)
        {
            src.GetVertices(scratchV);
            src.GetNormals(scratchN);
            src.GetUVs(0, scratchUv);
            src.GetTriangles(scratchT, sub);
            var map = new Dictionary<int, int>();
            var l = Sub(mat);
            var nx = xf.inverse.transpose;
            bool mirrored = xf.determinant < 0;
            int start = l.Count;
            foreach (int idx in scratchT)
            {
                if (!map.TryGetValue(idx, out int to))
                {
                    to = v.Count;
                    map[idx] = to;
                    v.Add(xf.MultiplyPoint3x4(scratchV[idx]));
                    n.Add(scratchN.Count > idx ? nx.MultiplyVector(scratchN[idx]).normalized : Vector3.up);
                    var u = scratchUv.Count > idx ? scratchUv[idx] : Vector2.zero;
                    uv.Add(new Vector3(u.x, u.y, 0));
                    col.Add(White);
                }
                l.Add(to);
            }
            // A mirrored copy (the left-side wheels) flips the winding back.
            if (mirrored)
                for (int k = start; k + 2 < l.Count; k += 3) { int t = l[k + 1]; l[k + 1] = l[k + 2]; l[k + 2] = t; }
        }

        /// <summary>
        /// Round 6 (draw calls): folds every sub-mesh drawn with a plain colour (Mats.IsPlain) into one sub-mesh drawn
        /// with `into` (Mats.PlainCity: the city shader painted by the vertex colour). Each vertex's colour becomes its
        /// tint times the material's colour (linear, as URP Lit would light it); UV.z goes to cell 0. Returns how many
        /// sub-meshes were folded.
        /// </summary>
        public int MergePlain(Material into)
        {
            int target = -1, folded = 0;
            for (int i = 0; i < mats.Count; i++) if (mats[i] == into) target = i;
            for (int i = 0; i < mats.Count; i++)
            {
                if (!Mats.IsPlain(mats[i]) || tris[i].Count == 0) continue;
                if (target < 0) { mats.Add(into); tris.Add(new List<int>()); target = mats.Count - 1; }
                var c = mats[i].GetColor("_BaseColor").linear;
                // a satin metal reads darker than its base colour under URP Lit (little diffuse): match that roughly
                float metal = mats[i].HasProperty("_Metallic") ? mats[i].GetFloat("_Metallic") : 0f;
                c *= 1f - 0.45f * metal;
                var seen = new HashSet<int>();
                foreach (int k in tris[i])
                {
                    if (!seen.Add(k)) continue;
                    var t = col[k];
                    col[k] = new Color32((byte)Mathf.Clamp(t.r * c.r, 0f, 255f), (byte)Mathf.Clamp(t.g * c.g, 0f, 255f), (byte)Mathf.Clamp(t.b * c.b, 0f, 255f), t.a);
                    var u = uv[k];
                    uv[k] = new Vector3(u.x, u.y, 0f);
                }
                tris[target].AddRange(tris[i]);
                tris[i].Clear();
                folded++;
            }
            for (int i = mats.Count - 1; i >= 0; i--)
                if (tris[i].Count == 0) { mats.RemoveAt(i); tris.RemoveAt(i); }
            return folded;
        }

        /// <summary>Round 6 diagnostics: adds "layer/material" for each sub-mesh to `counts`.</summary>
        public void Census(string layer, Dictionary<string, int> counts)
        {
            foreach (var m in mats)
            {
                string k = layer + "/" + (m != null ? m.name : "null");
                counts.TryGetValue(k, out int n);
                counts[k] = n + 1;
            }
        }

        public GameObject Bake(string name, Transform parent, bool shadows = true, bool receive = true, bool keepReadable = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            Perf.Note(PerfCause.Mesh);   // Round 8: hitch journal
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetColors(col);
            mesh.subMeshCount = tris.Count;
            for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateBounds();
            if (!keepReadable) mesh.UploadMeshData(true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats.ToArray();
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = receive;
            return go;
        }

        /// <summary>Triangles collected so far (for the performance notes).</summary>
        public int TriangleCount
        {
            get { int t = 0; foreach (var l in tris) t += l.Count / 3; return t; }
        }
    }
}
