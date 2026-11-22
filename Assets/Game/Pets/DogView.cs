using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>What the dog's body is doing (the brain's mode, plus riding and lying at home).</summary>
    public enum DogPose { Move, Sit, Sniff, Petted, Ride, Lie }

    /// <summary>
    /// Round 7 phase 26: the dog on screen. Its body is generated here from a `DogShape` (no imported model: an
    /// original look, nothing licensed): ellipsoid pieces for the torso, neck, head, snout, ears, legs, paws and tail,
    /// rigidly skinned to a small rig (body, neck, head, two ears, four two-bone legs, two tail bones) in ONE skinned
    /// mesh with ONE material (a 2x2 palette texture: coat, accent, nose/eyes, collar), so a dog costs one draw call.
    /// The rig is posed procedurally every frame: a walk (lateral sequence), a trot (diagonal pairs) and a run blend
    /// by speed with planted stance feet, plus sitting, sniffing, lying down, a happy tail for pats, floppy ears on a
    /// spring and the head turning to look at the owner. Allocation-free once built.
    /// </summary>
    public sealed class DogView
    {
        public readonly GameObject Root;
        public DogShape Shape { get; private set; }
        public DogCoat CoatId { get; private set; }
        readonly Transform body, neck, head, earL, earR, tail1, tail2;
        readonly Transform[] upper = new Transform[4], lower = new Transform[4];
        readonly SkinnedMeshRenderer skin;
        readonly Transform blob;
        Mesh mesh;
        // Leg order: 0 front-left, 1 front-right, 2 hind-left, 3 hind-right.
        readonly float[] legLength = new float[4];
        float phase, wagT, sitW, lieW, sniffW, happyW, rideW, earV, earA, headYaw, lastYaw, speedSmooth;
        bool posed;

        static readonly Dictionary<DogCoat, Material> mats = new Dictionary<DogCoat, Material>();

        /// <summary>Gait offsets (fraction of a cycle) per leg: walk, trot, run.</summary>
        static readonly float[] WalkOff = { 0f, 0.5f, 0.75f, 0.25f }, TrotOff = { 0f, 0.5f, 0.5f, 0f }, RunOff = { 0f, 0.12f, 0.55f, 0.67f };

        public DogView(DogShape shape, DogCoat coat, Transform parent)
        {
            Root = new GameObject("Dog");
            Root.transform.SetParent(parent, false);
            body = Bone("Body", Root.transform);
            neck = Bone("Neck", body);
            head = Bone("Head", neck);
            earL = Bone("EarL", head);
            earR = Bone("EarR", head);
            tail1 = Bone("Tail1", body);
            tail2 = Bone("Tail2", tail1);
            for (int i = 0; i < 4; i++)
            {
                upper[i] = Bone("Leg" + i, body);
                lower[i] = Bone("Shin" + i, upper[i]);
            }
            var go = new GameObject("DogMesh");
            go.transform.SetParent(Root.transform, false);
            skin = go.AddComponent<SkinnedMeshRenderer>();
            skin.quality = SkinQuality.Bone1;
            skin.updateWhenOffscreen = false;
            skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            skin.receiveShadows = true;
            // A soft blob shadow under the body (cheap contact shadow, like the people's).
            var b = new GameObject("DogShadow");
            b.AddComponent<MeshFilter>().sharedMesh = ShadowQuad();
            blob = b.transform;
            blob.SetParent(Root.transform, false);
            blob.localRotation = Quaternion.Euler(90, 0, 0);
            var br = b.AddComponent<MeshRenderer>();
            br.sharedMaterial = Mats.Fx("dog.shadow", new Color(0, 0, 0, 0.35f), Ui.Glow.texture);
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Rebuild(shape, coat);
        }

        static Mesh shadowQuad;

        /// <summary>A unit quad facing -z (turned to face up), shared by every dog.</summary>
        static Mesh ShadowQuad()
        {
            if (shadowQuad != null) return shadowQuad;
            shadowQuad = new Mesh { name = "dog.shadow" };
            shadowQuad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) };
            shadowQuad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            shadowQuad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            shadowQuad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            shadowQuad.RecalculateBounds();
            return shadowQuad;
        }

        static Transform Bone(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        public bool Visible
        {
            get => Root.activeSelf;
            set { if (Root.activeSelf != value) Root.SetActive(value); }
        }

        // MARK: Building

        /// <summary>A new body plan or coat (the shelter preview, or the adopted dog): the rig and mesh are rebuilt.</summary>
        public void Rebuild(DogShape shape, DogCoat coat)
        {
            Shape = shape;
            CoatId = coat;
            var s = shape;
            float fl = 1f + s.Fluff * 0.35f;
            float bodyY = s.Shoulder - s.Chest * 0.42f;
            float half = s.Body * 0.5f;
            // Rig in the bind pose (root space: +z forward, y up, feet on y = 0).
            body.localPosition = new Vector3(0, bodyY, 0); body.localRotation = Quaternion.identity;
            neck.localPosition = new Vector3(0, s.Chest * 0.22f, half * 0.92f); neck.localRotation = Quaternion.identity;
            head.localPosition = new Vector3(0, s.Neck * 0.82f, s.Neck * 0.55f); head.localRotation = Quaternion.identity;
            float earX = s.Head * 0.42f;
            earL.localPosition = new Vector3(-earX, s.Head * 0.38f, -s.Head * 0.1f); earL.localRotation = Quaternion.identity;
            earR.localPosition = new Vector3(earX, s.Head * 0.38f, -s.Head * 0.1f); earR.localRotation = Quaternion.identity;
            tail1.localPosition = new Vector3(0, s.Chest * 0.2f, -half * 0.98f); tail1.localRotation = Quaternion.identity;
            tail2.localPosition = new Vector3(0, 0, -s.Tail * 0.5f); tail2.localRotation = Quaternion.identity;
            float legX = s.Chest * 0.3f * fl;
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float x = (i % 2 == 0 ? -1 : 1) * legX;
                float z = front ? half * 0.72f : -half * 0.74f;
                float hipY = front ? -s.Chest * 0.12f : -s.Chest * 0.05f;
                upper[i].localPosition = new Vector3(x, hipY, z); upper[i].localRotation = Quaternion.identity;
                float len = bodyY + hipY;   // to the ground
                legLength[i] = len;
                lower[i].localPosition = new Vector3(0, -len * (front ? 0.5f : 0.48f), front ? 0 : 0.02f); lower[i].localRotation = Quaternion.identity;
            }
            BuildMesh();
            skin.sharedMaterial = MaterialFor(coat);
            blob.localScale = new Vector3(s.Chest * 1.6f * fl, s.Body * 1.5f, 1f);
            blob.localPosition = new Vector3(0, 0.01f, 0);
            posed = false;
        }

        static Material MaterialFor(DogCoat coat)
        {
            if (mats.TryGetValue(coat, out var m) && m != null) return m;
            var c = Pets.Coat(coat);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "dog.palette." + coat, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(new[]
            {
                Ui.ToColor(c.Main), Ui.ToColor(c.Accent),                      // row 0: coat, accent
                new Color(0.05f, 0.04f, 0.04f), new Color(0.85f, 0.15f, 0.35f), // row 1: nose and eyes, collar
            });
            tex.Apply(false, true);
            m = Mats.Mapped("dog." + coat, tex, Texture2D.blackTexture, Color.black, 0.22f);
            mats[coat] = m;
            return m;
        }

        // Palette cells (UV centres).
        static readonly Vector2 Coat = new Vector2(0.25f, 0.25f), Accent = new Vector2(0.75f, 0.25f), Dark = new Vector2(0.25f, 0.75f), Collar = new Vector2(0.75f, 0.75f);

        readonly List<Vector3> verts = new List<Vector3>(2200);
        readonly List<Vector3> norms = new List<Vector3>(2200);
        readonly List<Vector2> uvs = new List<Vector2>(2200);
        readonly List<BoneWeight> weights = new List<BoneWeight>(2200);
        readonly List<int> tris = new List<int>(6000);
        Transform[] boneList;

        int BoneIndex(Transform t) => System.Array.IndexOf(boneList, t);

        void BuildMesh()
        {
            verts.Clear(); norms.Clear(); uvs.Clear(); weights.Clear(); tris.Clear();
            boneList = new[] { body, neck, head, earL, earR, tail1, tail2, upper[0], upper[1], upper[2], upper[3], lower[0], lower[1], lower[2], lower[3] };
            var s = Shape;
            float fl = 1f + s.Fluff * 0.35f;
            // Positions are given in each bone's own space (the bind pose), so pieces sit on their bones.
            // Torso: one long ellipsoid, a little deeper at the chest; the front underside is the accent colour.
            Ellipsoid(body, new Vector3(0, 0, 0.02f), new Vector3(s.Chest * 0.42f * fl, s.Chest * 0.5f * fl, s.Body * 0.56f), Quaternion.identity, 0.82f, 8, 12,
                      (p) => p.y < -s.Chest * 0.18f && p.z > -s.Body * 0.1f ? Accent : Coat);
            // Chest and haunches give the outline some shape.
            Ellipsoid(body, new Vector3(0, -s.Chest * 0.02f, s.Body * 0.3f), new Vector3(s.Chest * 0.46f * fl, s.Chest * 0.52f * fl, s.Body * 0.26f), Quaternion.identity, 1f, 6, 10,
                      (p) => p.y < -s.Chest * 0.15f ? Accent : Coat);
            Ellipsoid(body, new Vector3(0, s.Chest * 0.02f, -s.Body * 0.34f), new Vector3(s.Chest * 0.44f * fl, s.Chest * 0.48f * fl, s.Body * 0.22f), Quaternion.identity, 1f, 6, 10, null);
            // Neck, leaning forward, with the collar.
            var neckDir = Quaternion.Euler(-55f, 0, 0);
            Ellipsoid(neck, new Vector3(0, s.Neck * 0.4f, s.Neck * 0.25f), new Vector3(s.Chest * 0.26f * fl, s.Chest * 0.28f * fl, s.Neck * 0.75f + 0.04f), neckDir, 0.85f, 6, 9, null);
            Ellipsoid(neck, new Vector3(0, s.Neck * 0.28f, s.Neck * 0.14f), new Vector3(s.Chest * 0.29f * fl, s.Chest * 0.3f * fl, 0.022f), neckDir, 1f, 3, 12, _ => Collar);
            // Head: skull, snout (accent), nose, eyes.
            float h = s.Head;
            Ellipsoid(head, Vector3.zero, new Vector3(h * 0.5f, h * 0.48f, h * 0.55f), Quaternion.identity, 1f, 7, 10, null);
            Ellipsoid(head, new Vector3(0, -h * 0.12f, h * 0.38f + s.Snout * 0.5f), new Vector3(h * 0.3f, h * 0.26f, s.Snout * 0.6f + h * 0.12f), Quaternion.identity, 0.8f, 5, 9, _ => Accent);
            Ellipsoid(head, new Vector3(0, -h * 0.03f, h * 0.45f + s.Snout * 1.05f), new Vector3(h * 0.12f, h * 0.09f, h * 0.08f), Quaternion.identity, 1f, 4, 6, _ => Dark);
            for (int side = -1; side <= 1; side += 2)
                Ellipsoid(head, new Vector3(side * h * 0.23f, h * 0.12f, h * 0.42f), new Vector3(h * 0.065f, h * 0.07f, h * 0.05f), Quaternion.identity, 1f, 3, 6, _ => Dark);
            // Ears: pricked ones point up and out; floppy ones hang down beside the head.
            for (int side = 0; side < 2; side++)
            {
                var ear = side == 0 ? earL : earR;
                float sx = side == 0 ? -1 : 1;
                var rot = Quaternion.Slerp(Quaternion.Euler(0, 0, -sx * 14f), Quaternion.Euler(0, 0, sx * 160f), s.Floppy);
                var off = rot * new Vector3(0, s.Ear * 0.5f, 0);
                Ellipsoid(ear, off, new Vector3(s.Ear * 0.42f, s.Ear * 0.55f, s.Ear * 0.12f + 0.006f), rot, s.Floppy > 0.5f ? 0.9f : 0.35f, 4, 7,
                          _ => s.Floppy > 0.5f ? Coat : Accent);
            }
            // Legs: upper and lower, tapered; paws in the accent colour.
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float len = legLength[i];
                float upLen = -lower[i].localPosition.y, lowLen = len - upLen;
                float thick = s.Chest * (front ? 0.15f : 0.19f) * fl;
                Ellipsoid(upper[i], new Vector3(0, -upLen * 0.5f, 0), new Vector3(thick, upLen * 0.62f, thick * 1.15f), Quaternion.identity, 0.72f, 5, 8, null, vertical: true);
                Ellipsoid(lower[i], new Vector3(0, -lowLen * 0.5f, 0), new Vector3(thick * 0.7f, lowLen * 0.56f, thick * 0.75f), Quaternion.identity, 0.8f, 5, 8, null, vertical: true);
                Ellipsoid(lower[i], new Vector3(0, -lowLen + thick * 0.45f, thick * 0.35f), new Vector3(thick * 0.85f, thick * 0.5f, thick * 1.2f), Quaternion.identity, 1f, 4, 7, _ => Accent);
            }
            // Tail: two segments (thicker with fluff).
            float tr = (0.028f + s.Fluff * 0.04f);
            Ellipsoid(tail1, new Vector3(0, 0, -s.Tail * 0.26f), new Vector3(tr * 1.1f, tr * 1.1f, s.Tail * 0.32f), Quaternion.identity, 0.85f, 4, 7, null);
            Ellipsoid(tail2, new Vector3(0, 0, -s.Tail * 0.24f), new Vector3(tr, tr, s.Tail * 0.3f), Quaternion.identity, 0.55f, 4, 7, _ => s.Fluff > 0.3f ? Accent : Coat);

            if (mesh == null) mesh = new Mesh { name = "dog" };
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.boneWeights = weights.ToArray();
            // Bind poses: every bone relative to the root, in the pose just set up.
            var bind = new Matrix4x4[boneList.Length];
            for (int i = 0; i < boneList.Length; i++) bind[i] = boneList[i].worldToLocalMatrix * skin.transform.localToWorldMatrix;
            mesh.bindposes = bind;
            mesh.RecalculateBounds();
            skin.bones = boneList;
            skin.rootBone = body;
            skin.sharedMesh = mesh;
            skin.localBounds = new Bounds(new Vector3(0, 0, 0.1f), new Vector3(1.2f, 1.4f, 1.8f));
        }

        /// <summary>An ellipsoid piece on a bone: centre and radii in the bone's space, optionally turned; `taper` narrows
        /// it towards its -z end (or its bottom when `vertical`). `cell` picks the palette colour per vertex.</summary>
        void Ellipsoid(Transform bone, Vector3 centre, Vector3 radii, Quaternion rot, float taper, int rings, int segs, System.Func<Vector3, Vector2> cell, bool vertical = false)
        {
            int bi = BoneIndex(bone);
            // The bone's bind-pose matrix (bone space → the mesh's space).
            var toMesh = skin.transform.worldToLocalMatrix * bone.localToWorldMatrix;
            int start = verts.Count;
            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings;
                float lat = Mathf.Lerp(-Mathf.PI / 2, Mathf.PI / 2, v);
                for (int sIdx = 0; sIdx <= segs; sIdx++)
                {
                    float lon = (float)sIdx / segs * Mathf.PI * 2;
                    // Unit sphere with "z" as the long axis (or y when vertical).
                    float cl = Mathf.Cos(lat), sl = Mathf.Sin(lat);
                    Vector3 u = vertical ? new Vector3(cl * Mathf.Cos(lon), sl, cl * Mathf.Sin(lon)) : new Vector3(cl * Mathf.Cos(lon), cl * Mathf.Sin(lon), sl);
                    float along = vertical ? u.y : u.z;
                    float k = Mathf.Lerp(taper, 1f, (along + 1f) * 0.5f);
                    var p = vertical ? new Vector3(u.x * radii.x * k, u.y * radii.y, u.z * radii.z * k) : new Vector3(u.x * radii.x * k, u.y * radii.y * k, u.z * radii.z);
                    var n = new Vector3(u.x / Mathf.Max(radii.x * k, 1e-4f), u.y / Mathf.Max(vertical ? radii.y : radii.y * k, 1e-4f), u.z / Mathf.Max(vertical ? radii.z * k : radii.z, 1e-4f)).normalized;
                    var local = centre + rot * p;
                    verts.Add(toMesh.MultiplyPoint3x4(local));
                    norms.Add(toMesh.MultiplyVector(rot * n).normalized);
                    uvs.Add(cell != null ? cell(local) : Coat);
                    weights.Add(new BoneWeight { boneIndex0 = bi, weight0 = 1f });
                }
            }
            int row = segs + 1;
            for (int r = 0; r < rings; r++)
                for (int sIdx = 0; sIdx < segs; sIdx++)
                {
                    int a = start + r * row + sIdx, b = a + 1, c = a + row, d = c + 1;
                    if (vertical) { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
                    else { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
                }
        }

        public int VertexCount => mesh != null ? mesh.vertexCount : 0;

        // MARK: Posing (every frame; no allocations)

        /// <summary>Places and animates the dog. `feet`: where it stands (world); `yaw`: Unity degrees; `speed`: m/s;
        /// `look`: a point to turn the head to (the owner) or null.</summary>
        public void Pose(Vector3 feet, float yaw, float speed, DogPose pose, Vector3? look, float dt)
        {
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            var s = Shape;
            if (!posed) { lastYaw = yaw; speedSmooth = speed; posed = true; }
            speedSmooth = Mathf.Lerp(speedSmooth, speed, 1f - Mathf.Exp(-dt * 10f));
            float v = speedSmooth;
            bool moving = pose == DogPose.Move || pose == DogPose.Sniff;
            Approach(ref sitW, pose == DogPose.Sit || pose == DogPose.Petted ? 1f : 0f, dt * 4f);
            Approach(ref lieW, pose == DogPose.Lie || pose == DogPose.Ride ? 1f : 0f, dt * 3f);
            Approach(ref sniffW, pose == DogPose.Sniff && v < 0.6f ? 1f : 0f, dt * 3f);
            Approach(ref happyW, pose == DogPose.Petted ? 1f : 0f, dt * 3f);
            Approach(ref rideW, pose == DogPose.Ride ? 1f : 0f, dt * 6f);
            Root.transform.SetPositionAndRotation(feet, Quaternion.Euler(0, yaw, 0));
            blob.gameObject.SetActive(rideW < 0.5f);

            // Gait: stride length grows with speed; walk -> trot -> run offsets blend by speed.
            float stride = Mathf.Lerp(s.Shoulder * 1.9f, s.Shoulder * 3.6f, Mathf.InverseLerp(1.5f, 7f, v));
            if (moving && v > 0.05f) phase = Mathf.Repeat(phase + v * dt / Mathf.Max(0.1f, stride), 1f);
            float trot = Mathf.InverseLerp(0.9f, 1.8f, v), run = Mathf.InverseLerp(3.6f, 5.5f, v);
            float stanceFrac = Mathf.Lerp(Mathf.Lerp(0.62f, 0.5f, trot), 0.38f, run);
            float gaitW = moving ? Mathf.Clamp01(v / 0.35f) : 0f;
            float stand = 1f - Mathf.Max(sitW, lieW);

            // Body: height bobs twice a cycle at a trot, rocks at a run; drops for sitting and lying.
            float bodyY = s.Shoulder - s.Chest * 0.42f;
            float bob = gaitW * stand * (Mathf.Sin(phase * Mathf.PI * 4f) * 0.012f * (1 - run) + Mathf.Sin(phase * Mathf.PI * 2f) * 0.03f * run);
            float sitDrop = sitW * (1 - lieW) * bodyY * 0.28f, lieDrop = lieW * (bodyY - s.Chest * 0.5f);
            float pitch = -sitW * (1 - lieW) * 28f + run * gaitW * Mathf.Sin(phase * Mathf.PI * 2f + 1.2f) * 6f;
            // The sitting dog pivots about its hips: move the body back a little as it tips up.
            float sitBack = sitW * (1 - lieW) * s.Body * 0.18f;
            body.localPosition = new Vector3(0, bodyY + bob - sitDrop - lieDrop, -sitBack);
            // A small lean into turns.
            float turn = dt > 0 ? Mathf.DeltaAngle(lastYaw, yaw) / dt : 0;
            lastYaw = yaw;
            float roll = Mathf.Clamp(-turn * 0.03f, -8f, 8f) * gaitW;
            body.localRotation = Quaternion.Euler(pitch, 0, roll);

            // Legs.
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float off = Mathf.Lerp(Mathf.Lerp(WalkOff[i], TrotOff[i], trot), RunOff[i], run);
                float t = Mathf.Repeat(phase + off, 1f);
                float len = legLength[i];
                float amp = Mathf.Asin(Mathf.Clamp(stanceFrac * stride / (2f * len), 0f, 0.6f)) * Mathf.Rad2Deg;
                float swingAngle, lift;
                if (t < stanceFrac)
                {
                    // Planted: the foot sweeps back under the body.
                    swingAngle = Mathf.Lerp(amp, -amp, t / stanceFrac);
                    lift = 0f;
                }
                else
                {
                    float u = (t - stanceFrac) / (1f - stanceFrac);
                    swingAngle = Mathf.Lerp(-amp, amp, Mathf.SmoothStep(0, 1, u));
                    lift = Mathf.Sin(u * Mathf.PI);
                }
                swingAngle *= gaitW * stand;
                lift *= gaitW * stand;
                float upperX = -swingAngle - pitch * (front ? 1f : 0.6f) * stand;   // legs stay roughly vertical as the body pitches
                float lowerX = lift * (front ? 55f : 40f) * (1 + run * 0.4f);
                // Sitting: front legs straight (against the body's pitch), hind legs folded under.
                if (front) upperX = Mathf.Lerp(upperX, -pitch, sitW * (1 - lieW));
                else { upperX = Mathf.Lerp(upperX, -75f, sitW * (1 - lieW)); lowerX = Mathf.Lerp(lowerX, 120f, sitW * (1 - lieW)); }
                // Lying: front legs out in front, hind legs tucked.
                if (front) { upperX = Mathf.Lerp(upperX, -80f, lieW); lowerX = Mathf.Lerp(lowerX, -8f, lieW); }
                else { upperX = Mathf.Lerp(upperX, -95f, lieW); lowerX = Mathf.Lerp(lowerX, 150f, lieW); }
                // Sniffing: front legs spread a touch.
                float splay = (i % 2 == 0 ? 1 : -1) * sniffW * 4f;
                upper[i].localRotation = Quaternion.Euler(upperX, 0, splay);
                lower[i].localRotation = Quaternion.Euler(lowerX, 0, 0);
            }

            // Head: turn to the owner when settled, down to the ground for a sniff, up for a pat; bobs with the trot.
            float wantYaw = 0f;
            if (look is Vector3 lp && (!moving || v < 0.4f))
            {
                var to = Root.transform.InverseTransformPoint(lp);
                wantYaw = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -70f, 70f);
            }
            headYaw = Mathf.LerpAngle(headYaw, wantYaw, 1f - Mathf.Exp(-dt * 4f));
            float nod = gaitW * stand * Mathf.Sin(phase * Mathf.PI * 4f + 0.6f) * 4f;
            float sniffNod = sniffW * (38f + Mathf.Sin(Time.time * 17f) * 4f);
            float neckX = -pitch * 0.4f + sniffW * 30f - happyW * 12f + lieW * 18f + run * gaitW * 12f;
            neck.localRotation = Quaternion.Euler(neckX, headYaw * 0.4f, 0);
            head.localRotation = Quaternion.Euler(nod + sniffNod - happyW * 10f - lieW * 14f, headYaw * 0.6f, happyW * Mathf.Sin(Time.time * 1.7f) * 10f);

            // Tail: an easy wag, a fast happy one, held out straight at a run, tucked in the car.
            wagT += dt * (Mathf.Lerp(5f, 14f, happyW) + v * 0.6f);
            float wag = Mathf.Sin(wagT) * Mathf.Lerp(Mathf.Lerp(16f, 6f, run), 42f, happyW) * (1f - rideW * 0.6f);
            float lift0 = Mathf.Lerp(-35f, -95f, s.Curl) * (1f - run * 0.5f) + sitW * 30f + lieW * 40f;
            tail1.localRotation = Quaternion.Euler(lift0, wag, 0);
            tail2.localRotation = Quaternion.Euler(Mathf.Lerp(-10f, -70f, s.Curl), wag * 0.8f, 0);

            // Ears: floppy ones swing on a spring driven by the body's bounce; pricked ones twitch now and then.
            float accel = (bob - earA) / Mathf.Max(dt, 1e-3f);
            earA = bob;
            earV += (-earV * 6f - accel * 40f * s.Floppy) * dt;
            float earSwing = Mathf.Clamp(earV, -25f, 25f) + Mathf.Lerp(0, -20f, run * gaitW) * s.Floppy;
            float twitch = s.Floppy < 0.5f ? Mathf.Max(0, Mathf.Sin(Time.time * 0.9f) - 0.97f) * 600f : 0f;
            earL.localRotation = Quaternion.Euler(earSwing - happyW * 10f, 0, -twitch);
            earR.localRotation = Quaternion.Euler(earSwing - happyW * 10f, 0, twitch * 0.5f);
        }

        static void Approach(ref float x, float target, float rate) => x = Mathf.MoveTowards(x, target, rate);

        public void Destroy()
        {
            if (mesh != null) HumanLibrary.Kill(mesh);
            HumanLibrary.Kill(Root);
        }
    }
}
