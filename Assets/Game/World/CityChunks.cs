using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// The city is cut into 160 m chunks. Each layer (ground, markings, buildings, props, dressing, vegetation, the far
    /// low-detail version...) keeps one MeshBuilder per chunk; geometry goes to the chunk under its position. At bake
    /// time every chunk gets one GameObject with a LODGroup: the detailed layers are LOD0, the merged far layer is
    /// LOD1, and the ground is drawn always. Unity picks the level per chunk from its screen size, so only the chunks
    /// near the camera are drawn in full; nothing runs per frame.
    /// </summary>
    public sealed class Chunks
    {
        public const float Size = 160f;
        public readonly int NX, NZ;
        public readonly string Name;
        readonly MeshBuilder[] items;

        public Chunks(string name, float width, float depth)
        {
            Name = name;
            NX = Mathf.Max(1, Mathf.CeilToInt(width / Size));
            NZ = Mathf.Max(1, Mathf.CeilToInt(depth / Size));
            items = new MeshBuilder[NX * NZ];
            for (int i = 0; i < items.Length; i++) items[i] = new MeshBuilder();
        }

        public int Count => items.Length;
        public MeshBuilder this[int i] => items[i];

        public int IndexAt(float x, float z)
        {
            int ix = Mathf.Clamp(Mathf.FloorToInt(x / Size), 0, NX - 1);
            int iz = Mathf.Clamp(Mathf.FloorToInt(z / Size), 0, NZ - 1);
            return iz * NX + ix;
        }

        public MeshBuilder At(float x, float z) => items[IndexAt(x, z)];
        public MeshBuilder At(Vector3 p) => items[IndexAt(p.x, p.z)];

        public int Vertices
        {
            get { int n = 0; foreach (var b in items) n += b.VertexCount; return n; }
        }

        public int Triangles
        {
            get { int n = 0; foreach (var b in items) n += b.TriangleCount; return n; }
        }
    }

    /// <summary>Collision boxes for the buildings (the chase camera's raycasts), one invisible mesh per chunk.</summary>
    public sealed class ColliderBoxes
    {
        readonly List<Vector3>[] verts;
        readonly List<int>[] tris;
        readonly Chunks layout;

        public ColliderBoxes(Chunks layout)
        {
            ClimbWorld.BeginCity();   // Round 9 movement: these boxes are the climbable world too
            this.layout = layout;
            verts = new List<Vector3>[layout.Count];
            tris = new List<int>[layout.Count];
            for (int i = 0; i < layout.Count; i++) { verts[i] = new List<Vector3>(); tris[i] = new List<int>(); }
        }

        public void Box(Vector3 min, Vector3 max)
        {
            ClimbWorld.Box(min, max);   // Round 9 movement (Movement/ClimbWorld.cs)
            int i = layout.IndexAt((min.x + max.x) * 0.5f, (min.z + max.z) * 0.5f);
            var v = verts[i];
            var t = tris[i];
            int s = v.Count;
            v.Add(new Vector3(min.x, min.y, min.z)); v.Add(new Vector3(max.x, min.y, min.z));
            v.Add(new Vector3(max.x, min.y, max.z)); v.Add(new Vector3(min.x, min.y, max.z));
            v.Add(new Vector3(min.x, max.y, min.z)); v.Add(new Vector3(max.x, max.y, min.z));
            v.Add(new Vector3(max.x, max.y, max.z)); v.Add(new Vector3(min.x, max.y, max.z));
            int[] q = { 0, 4, 5, 1, 1, 5, 6, 2, 2, 6, 7, 3, 3, 7, 4, 0, 4, 7, 6, 5 };
            for (int k = 0; k < q.Length; k += 4)
            {
                t.Add(s + q[k]); t.Add(s + q[k + 1]); t.Add(s + q[k + 2]);
                t.Add(s + q[k]); t.Add(s + q[k + 2]); t.Add(s + q[k + 3]);
            }
        }

        public void Bake(Transform[] chunkRoots)
        {
            for (int i = 0; i < verts.Length; i++)
            {
                if (verts[i].Count == 0) continue;
                var go = new GameObject("Colliders");
                go.transform.SetParent(chunkRoots[i], false);
                var mesh = new Mesh { name = "colliders", indexFormat = verts[i].Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(verts[i]);
                mesh.SetTriangles(tris[i], 0);
                mesh.RecalculateBounds();
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }
    }
}
