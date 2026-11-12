using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Loads the people assets made by Tools/people/build.py (Resources/People/*.bytes, NGP1
    /// containers) and turns them into Unity meshes. Every mesh is cached and shared: characters
    /// of the same build, frame, style and level of detail use the same Mesh objects, only their
    /// textures and colours differ. Positions are already in Unity's frame (metres, y up, +z
    /// forward, clockwise front faces), so nothing is mirrored here.
    /// </summary>
    public static class HumanLibrary
    {
        public sealed class MeshData
        {
            public Vector3[] V, N;
            public Vector2[] UV;
            public BoneWeight[] Weights;               // null for rigid parts
            public List<int> GroupIds = new List<int>();
            public List<int[]> Groups = new List<int[]>();
            public List<ShapeData> Shapes = new List<ShapeData>();
        }

        public sealed class ShapeData
        {
            public string Name;
            public int[] Index;
            public Vector3[] DPos, DNrm;
        }

        public sealed class Skeleton
        {
            public string[] Names;
            public int[] Parents;
            public Vector3[] Bind;                     // bind-pose joint positions (character space)
            public float ArmOut, LegOut;               // radians the arms and legs are spread in the bind pose
            public Matrix4x4[] BindPoses;
            readonly Dictionary<string, int> index = new Dictionary<string, int>();

            public int this[string name] => index.TryGetValue(name, out var i) ? i : -1;

            public void Finish()
            {
                BindPoses = new Matrix4x4[Names.Length];
                for (int i = 0; i < Names.Length; i++)
                {
                    BindPoses[i] = Matrix4x4.Translate(-Bind[i]);
                    index[Names[i]] = i;
                }
            }
        }

        sealed class Container
        {
            public byte[] Data;
            public readonly Dictionary<string, (int type, int offset, int length)> Entries = new Dictionary<string, (int, int, int)>();
        }

        static readonly Dictionary<string, Container> files = new Dictionary<string, Container>();
        static readonly Dictionary<string, MeshData> meshData = new Dictionary<string, MeshData>();
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, Skeleton> skeletons = new Dictionary<string, Skeleton>();
        static readonly Dictionary<string, Color32[]> images = new Dictionary<string, Color32[]>();
        static readonly Dictionary<string, Vector2Int> imageSizes = new Dictionary<string, Vector2Int>();

        public static readonly Vector3 HeadJoint = new Vector3(0f, 1.565f, -0.005f);
        public const string Heads = "people_heads";
        public static string BodyFile(int build, int frame) => $"people_b{build}_f{frame}";

        static Container Open(string name)
        {
            if (files.TryGetValue(name, out var c)) return c;
            var asset = Resources.Load<TextAsset>("People/" + name);
            if (asset == null) throw new Exception("missing people asset " + name);
            c = new Container { Data = asset.bytes };
            Resources.UnloadAsset(asset);
            var d = c.Data;
            if (d.Length < 8 || d[0] != 'N' || d[1] != 'G' || d[2] != 'P' || d[3] != '1') throw new Exception("bad people file " + name);
            int count = BitConverter.ToInt32(d, 4);
            int p = 8;
            for (int i = 0; i < count; i++)
            {
                int type = d[p];
                int len = d[p + 1];
                string key = System.Text.Encoding.ASCII.GetString(d, p + 2, len);
                p += 2 + len;
                int size = BitConverter.ToInt32(d, p);
                p += 4;
                c.Entries[key] = (type, p, size);
                p += size;
            }
            files[name] = c;
            return c;
        }

        public static bool Has(string file, string entry) => Open(file).Entries.ContainsKey(entry);

        static BinaryReader Reader(string file, string entry, int type)
        {
            var c = Open(file);
            if (!c.Entries.TryGetValue(entry, out var e)) throw new Exception($"missing {entry} in {file}");
            if (e.type != type) throw new Exception($"{entry} in {file} has the wrong type");
            return new BinaryReader(new MemoryStream(c.Data, e.offset, e.length, false));
        }

        static string ReadName(BinaryReader r)
        {
            int n = r.ReadByte();
            return System.Text.Encoding.ASCII.GetString(r.ReadBytes(n));
        }

        public static Skeleton GetSkeleton(int build, int frame)
        {
            string file = BodyFile(build, frame);
            if (skeletons.TryGetValue(file, out var s)) return s;
            using (var r = Reader(file, "skel", 3))
            {
                int n = r.ReadByte();
                s = new Skeleton { Names = new string[n], Parents = new int[n], Bind = new Vector3[n] };
                for (int i = 0; i < n; i++)
                {
                    s.Names[i] = ReadName(r);
                    s.Parents[i] = r.ReadSByte();
                    s.Bind[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                }
                s.ArmOut = r.ReadSingle();
                s.LegOut = r.ReadSingle();
            }
            s.Finish();
            skeletons[file] = s;
            return s;
        }

        public static MeshData GetData(string file, string entry)
        {
            string key = file + "/" + entry;
            if (meshData.TryGetValue(key, out var m)) return m;
            m = new MeshData();
            using (var r = Reader(file, entry, 1))
            {
                int nv = r.ReadInt32();
                int flags = r.ReadInt32();
                m.V = new Vector3[nv]; m.N = new Vector3[nv]; m.UV = new Vector2[nv];
                for (int i = 0; i < nv; i++) m.V[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                for (int i = 0; i < nv; i++) m.N[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                for (int i = 0; i < nv; i++) m.UV[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                if ((flags & 1) != 0)
                {
                    var idx = r.ReadBytes(nv * 4);
                    var w = r.ReadBytes(nv * 4);
                    m.Weights = new BoneWeight[nv];
                    for (int i = 0; i < nv; i++)
                    {
                        int o = i * 4;
                        m.Weights[i] = new BoneWeight
                        {
                            boneIndex0 = idx[o], boneIndex1 = idx[o + 1], boneIndex2 = idx[o + 2], boneIndex3 = idx[o + 3],
                            weight0 = w[o] / 255f, weight1 = w[o + 1] / 255f, weight2 = w[o + 2] / 255f, weight3 = w[o + 3] / 255f,
                        };
                    }
                }
                int groups = r.ReadByte();
                for (int g = 0; g < groups; g++)
                {
                    int id = r.ReadByte();
                    int count = r.ReadInt32();
                    var tris = new int[count];
                    for (int i = 0; i < count; i++) tris[i] = r.ReadUInt16();
                    m.GroupIds.Add(id);
                    m.Groups.Add(tris);
                }
                if ((flags & 2) != 0)
                {
                    int shapes = r.ReadByte();
                    for (int s = 0; s < shapes; s++)
                    {
                        var sh = new ShapeData { Name = ReadName(r) };
                        int n = r.ReadInt32();
                        sh.Index = new int[n]; sh.DPos = new Vector3[n]; sh.DNrm = new Vector3[n];
                        for (int i = 0; i < n; i++) sh.Index[i] = r.ReadUInt16();
                        for (int i = 0; i < n; i++) sh.DPos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        for (int i = 0; i < n; i++) sh.DNrm[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        m.Shapes.Add(sh);
                    }
                }
            }
            meshData[key] = m;
            return m;
        }

        static Mesh NewMesh(string name, MeshData d, Vector3 offset)
        {
            var mesh = new Mesh { name = name };
            mesh.indexFormat = d.V.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            if (offset == Vector3.zero) mesh.vertices = d.V;
            else
            {
                var v = new Vector3[d.V.Length];
                for (int i = 0; i < v.Length; i++) v[i] = d.V[i] - offset;
                mesh.vertices = v;
            }
            mesh.normals = d.N;
            mesh.uv = d.UV;
            return mesh;
        }

        static void AddShapes(Mesh mesh, MeshData d)
        {
            int nv = d.V.Length;
            foreach (var s in d.Shapes)
            {
                var dp = new Vector3[nv];
                var dn = new Vector3[nv];
                for (int i = 0; i < s.Index.Length; i++)
                {
                    dp[s.Index[i]] = s.DPos[i];
                    dn[s.Index[i]] = s.DNrm[i];
                }
                mesh.AddBlendShapeFrame(s.Name, 100f, dp, dn, null);
            }
        }

        /// <summary>A skinned mesh with every group as its own submesh (in file order), or only the
        /// groups whose ids pass `keep`, merged into one submesh.</summary>
        public static Mesh Skinned(string file, string entry, Skeleton skel, Func<int, bool> keep = null, string keySuffix = "")
        {
            string key = file + "/" + entry + keySuffix;
            if (meshes.TryGetValue(key, out var mesh)) return mesh;
            var d = GetData(file, entry);
            mesh = NewMesh(entry, d, Vector3.zero);
            if (keep == null)
            {
                mesh.subMeshCount = d.Groups.Count;
                for (int g = 0; g < d.Groups.Count; g++) mesh.SetTriangles(d.Groups[g], g, false);
            }
            else
            {
                var all = new List<int>();
                for (int g = 0; g < d.Groups.Count; g++)
                    if (keep(d.GroupIds[g])) all.AddRange(d.Groups[g]);
                mesh.subMeshCount = 1;
                mesh.SetTriangles(all, 0, false);
            }
            if (d.Weights != null)
            {
                mesh.boneWeights = d.Weights;
                mesh.bindposes = skel.BindPoses;
            }
            AddShapes(mesh, d);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            meshes[key] = mesh;
            return mesh;
        }

        /// <summary>A rigid mesh (hair, hats, glasses), moved so it's relative to `origin` (the
        /// head joint), one submesh per group.</summary>
        public static Mesh Rigid(string file, string entry, Vector3 origin)
        {
            string key = file + "/" + entry + "#rigid";
            if (meshes.TryGetValue(key, out var mesh)) return mesh;
            var d = GetData(file, entry);
            mesh = NewMesh(entry, d, origin);
            mesh.subMeshCount = d.Groups.Count;
            for (int g = 0; g < d.Groups.Count; g++) mesh.SetTriangles(d.Groups[g], g, false);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            meshes[key] = mesh;
            return mesh;
        }

        /// <summary>Destroy an object at runtime or in the editor (screenshot tools run in edit mode).</summary>
        public static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        public static List<int> GroupIds(string file, string entry) => GetData(file, entry).GroupIds;

        /// <summary>The pixels of a PNG entry (row 0 at the bottom, as Unity stores them).</summary>
        public static Color32[] Image(string file, string entry, out int width, out int height)
        {
            string key = file + "/" + entry;
            if (images.TryGetValue(key, out var px))
            {
                var sz = imageSizes[key];
                width = sz.x; height = sz.y;
                return px;
            }
            var c = Open(file);
            if (!c.Entries.TryGetValue(entry, out var e) || e.type != 2) throw new Exception($"missing image {entry} in {file}");
            var bytes = new byte[e.length];
            Buffer.BlockCopy(c.Data, e.offset, bytes, 0, e.length);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            ImageConversion.LoadImage(tex, bytes, false);
            px = tex.GetPixels32();
            width = tex.width; height = tex.height;
            Kill(tex);
            images[key] = px;
            imageSizes[key] = new Vector2Int(width, height);
            return px;
        }
    }
}
