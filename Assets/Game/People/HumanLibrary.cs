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
            // Extra spring bones (not in the files) for secondary motion: one behind the head for
            // long hair, one at the waist for hems. Every skinned mesh gets their bind poses too.
            int head = Array.IndexOf(s.Names, "head"), spine = Array.IndexOf(s.Names, "spine");
            Array.Resize(ref s.Names, s.Names.Length + 2);
            Array.Resize(ref s.Parents, s.Parents.Length + 2);
            Array.Resize(ref s.Bind, s.Bind.Length + 2);
            int n0 = s.Names.Length - 2;
            s.Names[n0] = "hairSpring"; s.Parents[n0] = head; s.Bind[n0] = new Vector3(0f, 1.6f, -0.07f);
            s.Names[n0 + 1] = "hemSpring"; s.Parents[n0 + 1] = spine; s.Bind[n0 + 1] = new Vector3(0f, s.Bind[spine].y - 0.04f, 0f);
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
            if (m.Weights == null && Has(file, entry + "_src")) RootOnHead(file, entry, m);
            return m;
        }

        /// <summary>
        /// Face cards (beard and brow strands, round 5): every card vertex grows from one vertex of
        /// head_f{frame}_hi (entry "_src", index in x). The cards take that root's skin weights and
        /// its expression and identity shapes (moved, not deformed), so they follow the jaw, the
        /// brows and every face shape, and Personal() fits them per person like the head.
        /// </summary>
        static void RootOnHead(string file, string entry, MeshData m)
        {
            int fi = entry.IndexOf("_f", StringComparison.Ordinal);
            int frame = fi >= 0 && fi + 2 < entry.Length ? entry[fi + 2] - '0' : 0;
            var head = GetData(file, $"head_f{Mathf.Clamp(frame, 0, 1)}_hi");
            var src = GetData(file, entry + "_src").V;
            int nv = m.V.Length;
            var root = new int[nv];
            for (int i = 0; i < nv; i++) root[i] = Mathf.Clamp(Mathf.RoundToInt(src[Mathf.Min(i, src.Length - 1)].x), 0, head.V.Length - 1);
            m.Weights = new BoneWeight[nv];
            for (int i = 0; i < nv; i++) m.Weights[i] = head.Weights != null ? head.Weights[root[i]] : new BoneWeight { weight0 = 1f };
            var at = new Dictionary<int, int>();
            var idx = new List<int>(); var dp = new List<Vector3>();
            foreach (var hs in head.Shapes)
            {
                at.Clear();
                for (int j = 0; j < hs.Index.Length; j++) at[hs.Index[j]] = j;
                idx.Clear(); dp.Clear();
                for (int i = 0; i < nv; i++)
                    if (at.TryGetValue(root[i], out int j)) { idx.Add(i); dp.Add(hs.DPos[j]); }
                if (idx.Count == 0 && IsIdentity(hs.Name)) continue;
                m.Shapes.Add(new ShapeData { Name = hs.Name, Index = idx.ToArray(), DPos = dp.ToArray(), DNrm = new Vector3[idx.Count] });
            }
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

        /// <summary>Identity shapes ("id_*") shape the person and are baked per person (see
        /// Personal); every other shape is an expression blend shape.</summary>
        public static bool IsIdentity(string shape) => shape.StartsWith("id_");

        static void AddShapes(Mesh mesh, MeshData d)
        {
            int nv = d.V.Length;
            foreach (var s in d.Shapes)
            {
                if (IsIdentity(s.Name)) continue;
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
        public static Mesh Skinned(string file, string entry, Skeleton skel, Func<int, bool> keep = null, string keySuffix = "", Func<Vector3, float> spring = null, int springBone = -1, float border = 0f)
        {
            string key = file + "/" + entry + keySuffix + (spring != null ? "#spring" + springBone : "") + (border > 0f ? "#b" : "");
            if (meshes.TryGetValue(key, out var mesh)) return mesh;
            var d = GetData(file, entry);
            mesh = NewMesh(entry, d, Vector3.zero);
            if (border > 0f) mesh.uv2 = BorderFade(d, border);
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
                mesh.boneWeights = spring != null ? WithSpring(d, spring, springBone) : d.Weights;
                mesh.bindposes = skel.BindPoses;
            }
            AddShapes(mesh, d);
            mesh.RecalculateBounds();
            if (HasUVs(d)) mesh.RecalculateTangents();       // normal-mapped skin and cloth
            mesh.UploadMeshData(false);
            meshes[key] = mesh;
            return mesh;
        }

        // ------------------------------------------------------------ per-person heads

        sealed class PersonalEntry { public Mesh Mesh; public int Refs; }
        static readonly Dictionary<string, PersonalEntry> personal = new Dictionary<string, PersonalEntry>();
        static readonly Dictionary<Mesh, string> personalKey = new Dictionary<Mesh, string>();

        /// <summary>
        /// A skinned head-family mesh (head, beard, lashes) with this person's identity shapes
        /// baked into its vertices and normals; expression shapes stay blend shapes. `id` holds
        /// one weight per identity shape name (FaceShape.Names order); meshes are shared between
        /// people whose (quantised) identity is the same and reference counted - give each one
        /// back with ReleasePersonal.
        /// </summary>
        public static Mesh Personal(string file, string entry, Skeleton skel, float[] id, string idKey)
        {
            string key = file + "/" + entry + "@" + idKey;
            if (personal.TryGetValue(key, out var pe) && pe.Mesh != null) { pe.Refs++; return pe.Mesh; }
            var d = GetData(file, entry);
            int nv = d.V.Length;
            var v = (Vector3[])d.V.Clone();
            var n = (Vector3[])d.N.Clone();
            foreach (var sh in d.Shapes)
            {
                if (!IsIdentity(sh.Name)) continue;
                int k = FaceShape.Index(sh.Name);
                if (k < 0 || id == null || k >= id.Length) continue;
                float w = id[k];
                if (w == 0f) continue;
                for (int i = 0; i < sh.Index.Length; i++)
                {
                    int j = sh.Index[i];
                    v[j] += sh.DPos[i] * w;
                    n[j] += sh.DNrm[i] * w;
                }
            }
            for (int i = 0; i < nv; i++) n[i] = n[i].sqrMagnitude > 1e-12f ? n[i].normalized : Vector3.up;
            var mesh = new Mesh { name = entry + "@" + idKey };
            mesh.indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = v;
            mesh.normals = n;
            mesh.uv = d.UV;
            // beards: closeness to the border in uv2 (strands thin out at the edge)
            if (entry.StartsWith("beard_")) mesh.uv2 = BorderFade(d, 0.012f);
            // Hair-shader meshes read UV2 (border fade / hanging flags): give cards and lashes an
            // explicit zero channel - a missing channel is not guaranteed to read as zero, and the
            // strand cards were clipped away entirely in the first round-5 renders.
            else if (entry.StartsWith("beardc_") || entry.StartsWith("brows_") || entry.StartsWith("lashes_")) mesh.uv2 = new Vector2[nv];
            mesh.subMeshCount = d.Groups.Count;
            for (int g = 0; g < d.Groups.Count; g++) mesh.SetTriangles(d.Groups[g], g, false);
            if (d.Weights != null)
            {
                mesh.boneWeights = d.Weights;
                mesh.bindposes = skel.BindPoses;
            }
            AddShapes(mesh, d);
            mesh.RecalculateBounds();
            if (HasUVs(d)) mesh.RecalculateTangents();
            mesh.UploadMeshData(false);
            personal[key] = new PersonalEntry { Mesh = mesh, Refs = 1 };
            personalKey[mesh] = key;
            return mesh;
        }

        public static void ReleasePersonal(Mesh m)
        {
            if (m == null || !personalKey.TryGetValue(m, out var key)) return;
            if (!personal.TryGetValue(key, out var pe) || --pe.Refs > 0) return;
            personal.Remove(key);
            personalKey.Remove(m);
            Kill(m);
        }

        /// <summary>Landmarks of a frame's head (character space, bind pose).</summary>
        public sealed class HeadAnchors
        {
            public Vector3 EyeL, EyeR, Crown, LobeL, LobeR, EyeMid, Top, Mouth, NoseTip;
            public float EyeRadius = 0.0118f, IrisDegrees = 30f;
            /// <summary>Face-texture UVs of the eyes, brow ends (in/out per side), mouth centre and
            /// corner, nostrils; and the distance between the eye centres in metres. HasUV is
            /// false for old files (the painter then finds the landmarks in the masks).</summary>
            public bool HasUV;
            public Vector2[] EyeUV = new Vector2[2], BrowInUV = new Vector2[2], BrowOutUV = new Vector2[2];
            public Vector2 MouthUV, MouthCornerUV, NoseUV;
            public float EyeDistance = 0.063f;
        }

        static readonly HeadAnchors[] anchors = new HeadAnchors[2];

        public static HeadAnchors Anchors(int frame)
        {
            frame = Mathf.Clamp(frame, 0, 1);
            if (anchors[frame] != null) return anchors[frame];
            var a = new HeadAnchors();
            string e = "anchors_f" + frame;
            if (Has(Heads, e))
            {
                var p = GetData(Heads, e).V;
                a.EyeL = p[0]; a.EyeR = p[1]; a.Crown = p[2]; a.LobeL = p[3]; a.LobeR = p[4];
                a.EyeRadius = p[5].x; a.IrisDegrees = p[5].y;
                a.EyeMid = p[6]; a.Top = p[7]; a.Mouth = p[8]; a.NoseTip = p[9];
                var d = GetData(Heads, e);
                if (p.Length >= 18)
                {
                    var uv = d.UV;
                    a.HasUV = true;
                    a.EyeUV[0] = uv[0]; a.EyeUV[1] = uv[1];
                    a.BrowInUV[0] = uv[10]; a.BrowOutUV[0] = uv[11]; a.BrowInUV[1] = uv[12]; a.BrowOutUV[1] = uv[13];
                    a.MouthUV = uv[8]; a.MouthCornerUV = uv[14]; a.NoseUV = uv[15];
                    a.EyeDistance = Vector3.Distance(p[0], p[1]);
                }
            }
            else
            {
                a.EyeL = new Vector3(-0.0315f, 1.651f, 0.0708f); a.EyeR = new Vector3(0.0315f, 1.651f, 0.0708f);
                a.Crown = new Vector3(0f, 1.77f, -0.035f); a.LobeL = new Vector3(-0.085f, 1.6f, 0f); a.LobeR = new Vector3(0.085f, 1.6f, 0f);
                a.EyeMid = (a.EyeL + a.EyeR) * 0.5f; a.Top = new Vector3(0f, 1.774f, 0f); a.Mouth = new Vector3(0f, 1.57f, 0.09f); a.NoseTip = new Vector3(0f, 1.61f, 0.11f);
            }
            anchors[frame] = a;
            return a;
        }

        /// <summary>A rigid mesh (hair, hats, glasses), moved so it's relative to `origin` (the
        /// head joint), one submesh per group.</summary>
        public static Mesh Rigid(string file, string entry, Vector3 origin, float border = 0f)
        {
            string key = file + "/" + entry + "#rigid" + (border > 0f ? "#b" : "");
            if (meshes.TryGetValue(key, out var mesh)) return mesh;
            var d = GetData(file, entry);
            mesh = NewMesh(entry, d, origin);
            if (border > 0f) mesh.uv2 = BorderFade(d, border);
            else if (entry.StartsWith("hair_"))
            {
                var flags = new Vector2[d.V.Length];
                for (int i = 0; i < flags.Length; i++) flags[i] = new Vector2(0f, d.UV[i].x >= 7.5f ? 1f : 0f);
                mesh.uv2 = flags;
            }
            mesh.subMeshCount = d.Groups.Count;
            for (int g = 0; g < d.Groups.Count; g++) mesh.SetTriangles(d.Groups[g], g, false);
            mesh.RecalculateBounds();
            if (HasUVs(d)) mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            meshes[key] = mesh;
            return mesh;
        }

        /// <summary>Blends weight `spring(position)` (0..1) of every vertex onto an extra bone, keeping four influences.</summary>
        public static BoneWeight[] WithSpring(MeshData d, Func<Vector3, float> spring, int bone)
        {
            var w = new BoneWeight[d.V.Length];
            for (int i = 0; i < w.Length; i++) w[i] = AddInfluence(d.Weights != null ? d.Weights[i] : new BoneWeight { weight0 = 1f }, bone, spring(d.V[i]));
            return w;
        }

        public static BoneWeight AddInfluence(BoneWeight b, int bone, float s)
        {
            s = Mathf.Clamp01(s);
            if (s <= 0f) return b;
            var idx = new[] { b.boneIndex0, b.boneIndex1, b.boneIndex2, b.boneIndex3, bone };
            var wt = new[] { b.weight0 * (1f - s), b.weight1 * (1f - s), b.weight2 * (1f - s), b.weight3 * (1f - s), s };
            // Drop the smallest of the five and renormalise.
            int min = 0;
            for (int k = 1; k < 4; k++) if (wt[k] < wt[min]) min = k;
            idx[min] = idx[4]; wt[min] = wt[4];
            float sum = wt[0] + wt[1] + wt[2] + wt[3];
            if (sum <= 0f) sum = 1f;
            return new BoneWeight
            {
                boneIndex0 = idx[0], boneIndex1 = idx[1], boneIndex2 = idx[2], boneIndex3 = idx[3],
                weight0 = wt[0] / sum, weight1 = wt[1] / sum, weight2 = wt[2] / sum, weight3 = wt[3] / sum,
            };
        }

        /// <summary>
        /// Per-vertex closeness to the mesh's open border (hairlines, beard edges) in UV2.x:
        /// 1 on the border falling to 0 at `width` metres inside (geodesic, along edges). The hair
        /// shader thins strands out there, so shells end in a soft, broken edge instead of a line.
        /// Meshes without UV2 read 0 (no fade).
        /// </summary>
        public static Vector2[] BorderFade(MeshData d, float width)
        {
            int n = d.V.Length;
            // Weld by position (UV seams split vertices).
            var weld = new int[n];
            var keyOf = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < n; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(d.V[i].x * 5000f), Mathf.RoundToInt(d.V[i].y * 5000f), Mathf.RoundToInt(d.V[i].z * 5000f));
                if (!keyOf.TryGetValue(k, out int w)) { w = i; keyOf[k] = i; }
                weld[i] = w;
            }
            var edgeCount = new Dictionary<long, int>();
            var nbr = new Dictionary<int, List<int>>();
            void Edge(int a, int b)
            {
                a = weld[a]; b = weld[b];
                if (a == b) return;
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                edgeCount.TryGetValue(key, out int c);
                edgeCount[key] = c + 1;
                if (!nbr.TryGetValue(a, out var la)) nbr[a] = la = new List<int>();
                if (!nbr.TryGetValue(b, out var lb)) nbr[b] = lb = new List<int>();
                if (!la.Contains(b)) la.Add(b);
                if (!lb.Contains(a)) lb.Add(a);
            }
            foreach (var g in d.Groups)
                for (int t = 0; t < g.Length; t += 3) { Edge(g[t], g[t + 1]); Edge(g[t + 1], g[t + 2]); Edge(g[t + 2], g[t]); }
            var dist = new float[n];
            for (int i = 0; i < n; i++) dist[i] = float.MaxValue;
            var queue = new Queue<int>();
            foreach (var kv in edgeCount)
                if (kv.Value == 1)
                {
                    int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff);
                    if (dist[a] != 0f) { dist[a] = 0f; queue.Enqueue(a); }
                    if (dist[b] != 0f) { dist[b] = 0f; queue.Enqueue(b); }
                }
            // Relaxation (a few passes of BFS order is plenty for meshes this size).
            int guard = n * 8;
            while (queue.Count > 0 && guard-- > 0)
            {
                int a = queue.Dequeue();
                if (!nbr.TryGetValue(a, out var la)) continue;
                foreach (int b in la)
                {
                    float nd = dist[a] + (d.V[a] - d.V[b]).magnitude;
                    if (nd < dist[b] && nd < width * 1.5f) { dist[b] = nd; queue.Enqueue(b); }
                }
            }
            var uv2 = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float dd = dist[weld[i]];
                float t = dd == float.MaxValue ? 1f : Mathf.Clamp01(dd / width);
                // y: hanging hair (curtains, braids, tails: u >= 8 in Tools/people) never thins
                // out at the silhouette
                uv2[i] = new Vector2(1f - t * t * (3f - 2f * t), d.UV[i].x >= 7.5f ? 1f : 0f);
            }
            return uv2;
        }

        static bool HasUVs(MeshData d)
        {
            for (int i = 0; i < d.UV.Length; i += 7) if (d.UV[i] != Vector2.zero) return true;
            return false;
        }

        /// <summary>Caches a mesh built at runtime (shoes, hair cards, lashes, accessories) by key.</summary>
        public static Mesh Cached(string key, Func<Mesh> build)
        {
            if (meshes.TryGetValue(key, out var m) && m != null) return m;
            m = build();
            meshes[key] = m;
            return m;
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
