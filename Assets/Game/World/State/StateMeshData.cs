using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: mesh data for one piece of Solara State, filled on the world's worker thread (plain lists, no Unity
    /// objects) and copied into a pooled Mesh on the main thread. Sub-meshes are fixed slots, so a chunk's renderer
    /// takes the material array for the slots it uses (cached per combination: no allocation per chunk).
    /// UV0 is 3D like the city's meshes: xy in atlas cell tiles, z the atlas cell.
    /// </summary>
    public sealed class StateMeshData
    {
        public const int Terrain = 0, Ground = 1, Facade = 2, Plain = 3, Water = 4, Glow = 5, Slots = 6;

        public readonly List<Vector3> V = new List<Vector3>(8192);
        public readonly List<Vector3> N = new List<Vector3>(8192);
        public readonly List<Vector3> UV = new List<Vector3>(8192);
        public readonly List<Color32> C = new List<Color32>(8192);
        public readonly List<int>[] T = new List<int>[Slots];
        /// <summary>Centre of the piece (the mesh is built relative to it, so its numbers stay small).</summary>
        public Vector3 Origin;
        public int Key;

        /// <summary>Round 11 (phase 16): the climbable blocks of this piece (world-space min/max pairs in metres, the
        /// buildings and houses the builder made), registered in the climb map on the main thread when the piece is applied.</summary>
        public readonly List<Vector3> Climb = new List<Vector3>(256);
        /// <summary>The <see cref="NeonCore.ClimbKind"/> of each block in <see cref="Climb"/> (one per pair).</summary>
        public readonly List<NeonCore.ClimbKind> ClimbKinds = new List<NeonCore.ClimbKind>(128);

        /// <summary>Round 11: records one climbable block (worker thread; plain data). Heights are absolute (the state's
        /// terrain), so the kind is given here rather than guessed from the box's bottom like the city's boxes.</summary>
        public void AddClimb(Vector3 min, Vector3 max, NeonCore.ClimbKind kind) { Climb.Add(min); Climb.Add(max); ClimbKinds.Add(kind); }

        public StateMeshData()
        {
            for (int i = 0; i < Slots; i++) T[i] = new List<int>(i == Terrain ? 6200 : 4096);
        }

        public void Clear()
        {
            V.Clear(); N.Clear(); UV.Clear(); C.Clear();
            Climb.Clear(); ClimbKinds.Clear();
            for (int i = 0; i < Slots; i++) T[i].Clear();
        }

        public int Count => V.Count;
        public int Triangles { get { int t = 0; for (int i = 0; i < Slots; i++) t += T[i].Count / 3; return t; } }

        public int Mask
        {
            get { int m = 0; for (int i = 0; i < Slots; i++) if (T[i].Count > 0) m |= 1 << i; return m; }
        }

        int Vert(Vector3 p, Vector3 n, Vector3 uv, Color32 c)
        {
            V.Add(p - Origin); N.Add(n); UV.Add(uv); C.Add(c);
            return V.Count - 1;
        }

        /// <summary>A triangle facing up (or outward for walls: listed clockwise from the front).</summary>
        public void Tri(int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 uva, Vector3 uvb, Vector3 uvc, Color32 col)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            int s = Vert(a, n, uva, col);
            Vert(b, n, uvb, col); Vert(c, n, uvc, col);
            var t = T[slot];
            t.Add(s); t.Add(s + 1); t.Add(s + 2);
        }

        /// <summary>A quad a-b-c-d clockwise from the front, flat-shaded.</summary>
        public void Quad(int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 uva, Vector3 uvb, Vector3 uvc, Vector3 uvd, Color32 col)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            int s = Vert(a, n, uva, col);
            Vert(b, n, uvb, col); Vert(c, n, uvc, col); Vert(d, n, uvd, col);
            var t = T[slot];
            t.Add(s); t.Add(s + 1); t.Add(s + 2);
            t.Add(s); t.Add(s + 2); t.Add(s + 3);
        }

        /// <summary>A quad with its own normals and colours per corner (terrain).</summary>
        public void Quad(int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
                         Vector3 uva, Vector3 uvb, Vector3 uvc, Vector3 uvd, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
        {
            int s = Vert(a, na, uva, ca);
            Vert(b, nb, uvb, cb); Vert(c, nc, uvc, cc); Vert(d, nd, uvd, cd);
            var t = T[slot];
            t.Add(s); t.Add(s + 1); t.Add(s + 2);
            t.Add(s); t.Add(s + 2); t.Add(s + 3);
        }

        /// <summary>A horizontal quad over four corners (any order around), turned to face up.</summary>
        public void Floor(int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int cell, float cellSize, Color32 col)
        {
            float s = 1f / cellSize;
            Vector3 U(Vector3 p) => new Vector3(p.x * s, p.z * s, cell);
            if (Vector3.Cross(b - a, c - a).y >= 0) Quad(slot, a, b, c, d, U(a), U(b), U(c), U(d), col);
            else Quad(slot, a, d, c, b, U(a), U(d), U(c), U(b), col);
        }

        /// <summary>A vertical wall from a to e (ground points) between heights, facing the right of a→e seen from above.</summary>
        public void Wall(int slot, Vector3 a, Vector3 e, float y0a, float y0e, float y1, int cell, float cw, float ch, Color32 col, float u0 = 0)
        {
            float len = new Vector2(e.x - a.x, e.z - a.z).magnitude;
            var p0 = new Vector3(a.x, y0a, a.z); var p1 = new Vector3(a.x, y1, a.z);
            var p2 = new Vector3(e.x, y1, e.z); var p3 = new Vector3(e.x, y0e, e.z);
            float ua = u0 / cw, ub = (u0 + len) / cw;
            Quad(slot, p0, p1, p2, p3, new Vector3(ua, y0a / ch, cell), new Vector3(ua, y1 / ch, cell), new Vector3(ub, y1 / ch, cell), new Vector3(ub, y0e / ch, cell), col);
        }

        /// <summary>An axis-aligned box (walls with an atlas cell, an optional top).</summary>
        public void Box(int wallSlot, int wallCell, float cw, float ch, Color32 wall, Vector3 min, Vector3 max, int topSlot = -1, int topCell = 0, float topSize = 6f, Color32 top = default)
        {
            var a = new Vector3(min.x, 0, min.z); var b = new Vector3(max.x, 0, min.z);
            var c = new Vector3(max.x, 0, max.z); var d = new Vector3(min.x, 0, max.z);
            Wall(wallSlot, a, b, min.y, min.y, max.y, wallCell, cw, ch, wall, min.x);
            Wall(wallSlot, c, d, min.y, min.y, max.y, wallCell, cw, ch, wall, -max.x);
            Wall(wallSlot, d, a, min.y, min.y, max.y, wallCell, cw, ch, wall, -max.z);
            Wall(wallSlot, b, c, min.y, min.y, max.y, wallCell, cw, ch, wall, min.z);
            if (topSlot >= 0)
                Floor(topSlot, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), topCell, topSize, top);
        }

        /// <summary>A plain coloured box (props, trunks).</summary>
        public void Block(Vector3 min, Vector3 max, Color32 col) => Box(Plain, 0, 4, 4, col, min, max, Plain, 0, 4, col);

        /// <summary>An oriented plain box around a base centre.</summary>
        public void OBox(int slot, Vector3 baseCentre, Vector3 size, float yawDeg, Color32 col)
        {
            var q = Quaternion.Euler(0, yawDeg, 0);
            Vector3 hx = q * new Vector3(size.x * 0.5f, 0, 0), hz = q * new Vector3(0, 0, size.z * 0.5f), up = new Vector3(0, size.y, 0);
            var p0 = baseCentre - hx - hz; var p1 = baseCentre + hx - hz; var p2 = baseCentre + hx + hz; var p3 = baseCentre - hx + hz;
            var z = Vector3.zero;
            Quad(slot, p0, p0 + up, p1 + up, p1, z, z, z, z, col);
            Quad(slot, p1, p1 + up, p2 + up, p2, z, z, z, z, col);
            Quad(slot, p2, p2 + up, p3 + up, p3, z, z, z, z, col);
            Quad(slot, p3, p3 + up, p0 + up, p0, z, z, z, z, col);
            Quad(slot, p0 + up, p3 + up, p2 + up, p1 + up, z, z, z, z, col);
        }

        /// <summary>A beam between two points (a square section).</summary>
        public void Beam(int slot, Vector3 a, Vector3 b, float w, Color32 col)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var f = d.normalized;
            var side = Vector3.Cross(Mathf.Abs(f.y) > 0.95f ? Vector3.right : Vector3.up, f).normalized * (w * 0.5f);
            var up = Vector3.Cross(f, side).normalized * (w * 0.5f);
            var z = Vector3.zero;
            Vector3 a0 = a - side - up, a1 = a + side - up, a2 = a + side + up, a3 = a - side + up;
            Vector3 b0 = b - side - up, b1 = b + side - up, b2 = b + side + up, b3 = b - side + up;
            Quad(slot, a1, b1, b0, a0, z, z, z, z, col);
            Quad(slot, a2, b2, b1, a1, z, z, z, z, col);
            Quad(slot, a3, b3, b2, a2, z, z, z, z, col);
            Quad(slot, a0, b0, b3, a3, z, z, z, z, col);
        }

        /// <summary>A cone (or a frustum when r1 > 0) with `sides` faces, no bottom.</summary>
        public void Cone(int slot, Vector3 bottom, float r0, float r1, float h, int sides, Color32 col, Color32 tip)
        {
            var z = Vector3.zero;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = bottom + new Vector3(Mathf.Cos(a0) * r0, 0, Mathf.Sin(a0) * r0);
                var p1 = bottom + new Vector3(Mathf.Cos(a1) * r0, 0, Mathf.Sin(a1) * r0);
                if (r1 <= 0.01f)
                {
                    var top = bottom + new Vector3(0, h, 0);
                    var n = Vector3.Cross(top - p0, p1 - p0).normalized;
                    int s = Vert(p0, n, z, col); Vert(top, n, z, tip); Vert(p1, n, z, col);
                    var t = T[slot]; t.Add(s); t.Add(s + 1); t.Add(s + 2);
                }
                else
                {
                    var q0 = bottom + new Vector3(Mathf.Cos(a0) * r1, h, Mathf.Sin(a0) * r1);
                    var q1 = bottom + new Vector3(Mathf.Cos(a1) * r1, h, Mathf.Sin(a1) * r1);
                    Quad(slot, p0, q0, q1, p1, z, z, z, z, col);
                }
            }
        }

        /// <summary>A low blob (an octahedron squashed to `size`): oak crowns, boulders.</summary>
        public void Blob(int slot, Vector3 centre, Vector3 size, Color32 col, Color32 lit)
        {
            var z = Vector3.zero;
            var top = centre + new Vector3(0, size.y, 0); var bot = centre - new Vector3(0, size.y * 0.6f, 0);
            Vector3 e = new Vector3(size.x, 0, 0), n = new Vector3(0, 0, size.z);
            Vector3[] ring = { centre + e, centre + n * 0.7f + e * 0.7f, centre + n, centre - e * 0.7f + n * 0.7f, centre - e, centre - n * 0.7f - e * 0.7f, centre - n, centre + e * 0.7f - n * 0.7f };
            for (int i = 0; i < ring.Length; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % ring.Length];
                var nn = Vector3.Cross(top - a, b - a).normalized;
                int s = Vert(a, nn, z, col); Vert(top, nn, z, lit); Vert(b, nn, z, col);
                var t = T[slot]; t.Add(s); t.Add(s + 1); t.Add(s + 2);
                var nd = Vector3.Cross(b - a, bot - a).normalized;
                s = Vert(a, nd, z, col); Vert(b, nd, z, col); Vert(bot, nd, z, col);
                t.Add(s); t.Add(s + 1); t.Add(s + 2);
            }
        }

        /// <summary>Copies everything into `mesh` (main thread). Allocation-free with reused lists.</summary>
        public void Apply(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(V);
            mesh.SetNormals(N);
            mesh.SetUVs(0, UV);
            mesh.SetColors(C);
            int used = 0;
            for (int i = 0; i < Slots; i++) if (T[i].Count > 0) used++;
            mesh.subMeshCount = used;
            int k = 0;
            for (int i = 0; i < Slots; i++)
            {
                if (T[i].Count == 0) continue;
                mesh.SetTriangles(T[i], k++, false);
            }
            mesh.RecalculateBounds();
        }

        public static Color32 Col(float r, float g, float b, float a = 1f) =>
            new Color32((byte)(Mathf.Clamp01(r) * 255), (byte)(Mathf.Clamp01(g) * 255), (byte)(Mathf.Clamp01(b) * 255), (byte)(Mathf.Clamp01(a) * 255));
    }
}
