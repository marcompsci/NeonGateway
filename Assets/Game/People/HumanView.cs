using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// One person on screen, built at runtime from Resources/People (no prefabs, no Animator):
    /// a skeleton of Transforms, a skinned body (skin hidden wherever clothes cover it), a skinned
    /// head with blend-shape face, eyeballs, hair, beard, layered clothes, shoes and accessories,
    /// all sharing the same bones. Meshes are shared between people; only textures/colours differ.
    /// Drive it every frame with Pose().
    /// </summary>
    public sealed class HumanView
    {
        public readonly GameObject Root;
        public HumanLook Look { get; private set; }
        public bool HiDetail { get; }

        Transform rig;
        Transform[] bones;
        HumanLibrary.Skeleton skel;
        HumanAnimator anim;
        HumanFace face;
        int rigBuild = -1, rigFrame = -1;
        readonly List<GameObject> parts = new List<GameObject>();
        readonly List<Material> mats = new List<Material>();
        readonly ulong seed;
        static ulong counter;

        // Body parts (ids in the body mesh) each garment covers, so hidden skin is never drawn.
        static readonly string[] PartNames =
        {
            "neck", "chest", "belly", "pelvis", "upperArmL", "upperArmR", "elbowL", "elbowR", "forearmL", "forearmR",
            "handL", "handR", "thighL", "thighR", "kneeL", "kneeR", "shinL", "shinR",
        };

        static int Bit(string part) => 1 << System.Array.IndexOf(PartNames, part);

        static int Hides(string kind)
        {
            int arms = Bit("upperArmL") | Bit("upperArmR");
            int longArms = arms | Bit("elbowL") | Bit("elbowR") | Bit("forearmL") | Bit("forearmR");
            int torso = Bit("chest") | Bit("belly");
            switch (kind)
            {
                case "tee": return torso | arms;
                case "longsleeve": case "shirt": case "hoodie": case "jacket": return torso | longArms;
                case "tank": return torso;
                case "dress": return torso | Bit("pelvis") | Bit("thighL") | Bit("thighR");
                case "trousers": return Bit("pelvis") | Bit("thighL") | Bit("thighR") | Bit("kneeL") | Bit("kneeR") | Bit("shinL") | Bit("shinR");
                case "shorts": case "skirt": return Bit("thighL") | Bit("thighR");
                default: return 0;
            }
        }

        static string TopName(TopKind t)
        {
            switch (t)
            {
                case TopKind.LongSleeve: return "longsleeve";
                case TopKind.Shirt: return "shirt";
                case TopKind.Tank: return "tank";
                case TopKind.Hoodie: return "hoodie";
                case TopKind.Dress: return "dress";
                default: return "tee";
            }
        }

        static string BottomName(BottomKind b) => b == BottomKind.Shorts ? "shorts" : b == BottomKind.Skirt ? "skirt" : "trousers";
        static string ShoeName(ShoeKind s) => s == ShoeKind.Boot ? "boot" : s == ShoeKind.Dress ? "dress" : s == ShoeKind.Heel ? "heel" : "sneaker";

        public HumanView(HumanLook look, Transform parent, bool hiDetail)
        {
            HiDetail = hiDetail;
            seed = (ulong)(look.GetHashCode() & 0x7fffffff) * 31UL + (++counter) * 7919UL;
            Root = new GameObject("Human");
            Root.transform.SetParent(parent, false);
            SetLook(look);
        }

        public void SetLook(HumanLook look)
        {
            Look = look.Clone();
            var l = Look;
            l.Frame = Mathf.Clamp(l.Frame, 0, 1);
            l.Build = Mathf.Clamp(l.Build, 0, 3);
            Clear();
            Root.transform.localScale = Vector3.one * Mathf.Clamp(l.Height, 0.7f, 1.3f);
            if (rigBuild != l.Build || rigFrame != l.Frame) BuildRig(l);
            string lod = HiDetail ? "hi" : "lo";
            string file = HumanLibrary.BodyFile(l.Build, l.Frame);

            // Clothes first (they decide which skin is hidden).
            int hidden = 0;
            var faceRenderers = new List<SkinnedMeshRenderer>();
            string top = TopName(l.Top);
            hidden |= Hides(top);
            Skinned("Top", file, $"cloth_{top}_{lod}", null, HumanTextures.Cloth(l.Build, l.Frame, top, l.TopColour, l.TopAccent, l.TopPattern, l.TopPrint, HiDetail));
            if (l.Jacket && l.Top != TopKind.Dress && l.Top != TopKind.Hoodie)
            {
                hidden |= Hides("jacket");
                Skinned("Jacket", file, $"cloth_jacket_{lod}", null, HumanTextures.Cloth(l.Build, l.Frame, "jacket", l.JacketColour, l.JacketColour, ClothPattern.Solid, 0, HiDetail));
            }
            if (l.Top != TopKind.Dress)
            {
                string bottom = BottomName(l.Bottom);
                hidden |= Hides(bottom);
                Skinned("Bottom", file, $"cloth_{bottom}_{lod}", null, HumanTextures.Cloth(l.Build, l.Frame, bottom, l.BottomColour, l.TopAccent, l.BottomPattern, 0, HiDetail));
            }
            // Shoes: one submesh per material slot (0 upper, 1 sole, 2 accent).
            string shoe = $"shoe_{ShoeName(l.Shoes)}_{lod}";
            var ids = HumanLibrary.GroupIds(file, shoe);
            var shoeMats = new Material[ids.Count];
            float shine = l.Shoes == ShoeKind.Sneaker ? 0.35f : l.Shoes == ShoeKind.Boot ? 0.45f : 0.75f;
            for (int i = 0; i < ids.Count; i++)
                shoeMats[i] = ids[i] == 1 ? HumanTextures.Plain(l.SoleColour, 0.25f) : ids[i] == 2 ? HumanTextures.Plain(l.ShoeAccent, shine * 0.8f) : HumanTextures.Plain(l.ShoeColour, shine);
            Skinned("Shoes", file, shoe, null, shoeMats);

            // Skin.
            int mask = hidden;
            Skinned("Body", file, "body_" + lod, id => (mask & (1 << id)) == 0, HumanTextures.BodySkin(l), "#" + mask);
            var head = Skinned("Head", HumanLibrary.Heads, $"head_f{l.Frame}_{lod}", null, HumanTextures.Face(l, HiDetail));
            faceRenderers.Add(head);
            if (l.Beard >= BeardStyle.Short)
            {
                string b = l.Beard.ToString().ToLowerInvariant();
                faceRenderers.Add(Skinned("Beard", HumanLibrary.Heads, $"beard_{b}_f{l.Frame}_{lod}", null,
                    HumanTextures.Hair(Color.Lerp(l.HairColour, new Color(0.7f, 0.7f, 0.68f), Mathf.Clamp01((l.Age - 45f) / 30f) * 0.5f), 1)));
            }

            // Rigid parts on the head bone.
            var headBone = bones[skel["head"]];
            Vector3 headJoint = skel.Bind[skel["head"]];
            if (l.Hair != HairStyle.Bald && !(l.Hat == HatKind.Beanie && (l.Hair == HairStyle.Buzz || l.Hair == HairStyle.Fade || l.Hair == HairStyle.Crop)))
                Rigid("Hair", headBone, $"hair_{l.Hair.ToString().ToLowerInvariant()}_f{l.Frame}_{lod}", headJoint,
                      HumanTextures.Hair(l.HairColour, HumanTextures.HairTexKind(l.Hair)));
            if (l.Hat == HatKind.Beanie)
                Rigid("Hat", headBone, $"hat_beanie_f{l.Frame}_{lod}", headJoint, HumanTextures.Knit(l.HatColour));
            else if (l.Hat == HatKind.Cap)
                Rigid("Hat", headBone, $"hat_cap_f{l.Frame}_{lod}", headJoint, HumanTextures.Plain(l.HatColour, 0.2f));
            if (l.Glasses != GlassesKind.None)
            {
                string g = l.Glasses == GlassesKind.Sun ? "sun" : "clear";
                var frameMat = HumanTextures.Plain(new Color(0.06f, 0.05f, 0.05f), 0.7f);
                if (l.Glasses == GlassesKind.Sun)
                    Rigid("Glasses", headBone, $"glasses_{g}_f{l.Frame}_{lod}", headJoint, frameMat, HumanTextures.Plain(new Color(0.02f, 0.02f, 0.03f), 0.95f));
                else
                    Rigid("Glasses", headBone, $"glasses_{g}_f{l.Frame}_{lod}", headJoint, frameMat);
            }
            Transform eyeL = null, eyeR = null;
            if (HiDetail)
            {
                var eyeC = new Vector3(0.0315f, 1.651f, 0.0708f);
                eyeL = Eye("EyeL", headBone, new Vector3(-eyeC.x, eyeC.y, eyeC.z) - headJoint, l.EyeColour);
                eyeR = Eye("EyeR", headBone, eyeC - headJoint, l.EyeColour);
            }
            face = new HumanFace(faceRenderers.ToArray(), eyeL, eyeR, seed);
        }

        void BuildRig(HumanLook l)
        {
            if (rig != null) HumanLibrary.Kill(rig.gameObject);
            skel = HumanLibrary.GetSkeleton(l.Build, l.Frame);
            rig = new GameObject("Rig").transform;
            rig.SetParent(Root.transform, false);
            bones = new Transform[skel.Names.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var t = new GameObject(skel.Names[i]).transform;
                int p = skel.Parents[i];
                t.SetParent(p >= 0 ? bones[p] : rig, false);
                t.localPosition = skel.Bind[i] - (p >= 0 ? skel.Bind[p] : Vector3.zero);
                bones[i] = t;
            }
            anim = new HumanAnimator(Root.transform, bones, skel, seed, l.Age);
            rigBuild = l.Build; rigFrame = l.Frame;
        }

        SkinnedMeshRenderer Skinned(string name, string file, string entry, System.Func<int, bool> keep, params Material[] materials)
        {
            return Skinned(name, file, entry, keep, materials, "");
        }

        SkinnedMeshRenderer Skinned(string name, string file, string entry, System.Func<int, bool> keep, Material material, string suffix)
        {
            return Skinned(name, file, entry, keep, new[] { material }, suffix);
        }

        SkinnedMeshRenderer Skinned(string name, string file, string entry, System.Func<int, bool> keep, Material[] materials, string suffix)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root.transform, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = HumanLibrary.Skinned(file, entry, skel, keep, suffix);
            smr.bones = bones;
            smr.rootBone = bones[skel["hips"]];
            smr.localBounds = new Bounds(new Vector3(0f, 0.1f, 0f), new Vector3(2.4f, 2.8f, 2.4f));
            smr.updateWhenOffscreen = false;
            smr.quality = HiDetail ? SkinQuality.Bone4 : SkinQuality.Bone2;
            smr.shadowCastingMode = ShadowCastingMode.On;
            smr.sharedMaterials = materials;
            mats.AddRange(materials);
            parts.Add(go);
            return smr;
        }

        void Rigid(string name, Transform bone, string entry, Vector3 origin, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(bone, false);
            go.AddComponent<MeshFilter>().sharedMesh = HumanLibrary.Rigid(HumanLibrary.Heads, entry, origin);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = HiDetail ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mats.AddRange(materials);
            parts.Add(go);
        }

        Transform Eye(string name, Transform headBone, Vector3 local, int colour)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(headBone, false);
            pivot.localPosition = local;
            var ball = new GameObject("Ball");
            ball.transform.SetParent(pivot, false);
            ball.AddComponent<MeshFilter>().sharedMesh = HumanLibrary.Rigid(HumanLibrary.Heads, "eye", Vector3.zero);
            var r = ball.AddComponent<MeshRenderer>();
            var m = HumanTextures.Eye(colour);
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            mats.Add(m);
            parts.Add(pivot.gameObject);
            return pivot;
        }

        void Clear()
        {
            foreach (var go in parts) HumanLibrary.Kill(go);
            parts.Clear();
            foreach (var m in mats) HumanTextures.Release(m);
            mats.Clear();
        }

        /// <summary>
        /// Place and animate the person. position: where the feet are (Sit: the seat, i.e. the
        /// hips); yaw: Unity Y rotation in degrees; speed: ground speed in m/s (drives the stride:
        /// ~1.4 walking, 4-6 running); dt: seconds since the last call.
        /// </summary>
        public void Pose(Vector3 position, float yaw, float speed, HumanMotion motion, float dt)
        {
            Root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            anim.Update(speed, motion, dt, Vector3.zero);
            face.Update(dt, anim, 0f);
        }

        /// <summary>Move the mouth as if talking (until called with false).</summary>
        public void Talk(bool talking)
        {
            if (face != null) face.Talking = talking;
        }

        public void Destroy()
        {
            Clear();
            HumanLibrary.Kill(Root);
        }
    }
}
