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

        // Body parts (group ids in the body mesh, Tools/people/body.py PARTS) each garment
        // covers, so hidden skin is never drawn. Garment cuts and these parts share their bounds
        // (Tools/people/garments.py), so a garment always covers what it hides.
        static readonly string[] PartNames =
        {
            "neck", "collar", "chest", "belly", "pelvis", "shoulderL", "shoulderR", "upperArmL", "upperArmR", "elbowL", "elbowR",
            "forearmL", "forearmR", "handL", "handR", "hipL", "hipR", "thighL", "thighR", "kneeL", "kneeR", "shinL", "shinR", "feet",
        };

        static int Bit(string part) => 1 << System.Array.IndexOf(PartNames, part);

        static int Hides(string kind)
        {
            int shoulders = Bit("shoulderL") | Bit("shoulderR");
            int arms = shoulders | Bit("upperArmL") | Bit("upperArmR") | Bit("elbowL") | Bit("elbowR") | Bit("forearmL") | Bit("forearmR");
            int hips = Bit("pelvis") | Bit("hipL") | Bit("hipR");
            switch (kind)
            {
                case "tee": return Bit("chest") | Bit("belly") | shoulders;
                case "longsleeve": case "shirt": case "hoodie": case "jacket": return Bit("chest") | Bit("belly") | arms;
                case "tank": return Bit("belly");
                case "dress": return Bit("belly") | hips | Bit("thighL") | Bit("thighR");
                case "trousers": return hips | Bit("thighL") | Bit("thighR") | Bit("kneeL") | Bit("kneeR") | Bit("shinL") | Bit("shinR");
                case "shorts": return hips;
                case "skirt": return hips | Bit("thighL") | Bit("thighR");
                case "shoes": return Bit("feet");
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

        HumanSecondary secondary;
        Transform blob, blobL, blobR;
        bool secondaryRest;

        // Crowd levels of detail: "mid" near the camera, "lo" further away (swapped in Pose with
        // hysteresis; no allocation - both meshes are made up front and shared).
        struct LodSwap { public SkinnedMeshRenderer Skin; public MeshFilter Filter; public Mesh Mid, Lo; }
        readonly List<LodSwap> lodSwaps = new List<LodSwap>();
        readonly List<Mesh> personalMeshes = new List<Mesh>();
        bool farLod;
        public const float LodFar = 11f, LodNear = 9f;

        public void SetLook(HumanLook look)
        {
            Look = look.Clone();
            var l = Look;
            l.Frame = Mathf.Clamp(l.Frame, 0, 1);
            l.Build = Mathf.Clamp(l.Build, 0, 3);
            Clear();
            Root.transform.localScale = Vector3.one * Mathf.Clamp(l.Height, 0.7f, 1.3f);
            if (rigBuild != l.Build || rigFrame != l.Frame) BuildRig(l);
            else anim.Restart();
            ApplyBody(l);
            secondary = new HumanSecondary();
            string lod = HiDetail ? "hi" : "mid";
            string file = HumanLibrary.BodyFile(l.Build, l.Frame);
            var A = HumanLibrary.Anchors(l.Frame);
            var idw = FaceShape.Weights(l, HiDetail, out string idKey);
            farLod = false;

            // Clothes first (they decide which skin is hidden).
            int hidden = 0;
            var faceRenderers = new List<SkinnedMeshRenderer>();
            var worn = new List<string>();
            string top = TopName(l.Top);
            hidden |= Hides(top);
            bool hemSpring = top == "dress";
            Skinned("Top", file, $"cloth_{top}_", null, new[] { HumanTextures.Cloth(l.Build, l.Frame, top, l.TopColour, l.TopAccent, l.TopPattern, l.TopPrint, HiDetail) }, "",
                    hemSpring ? (System.Func<Vector3, float>)(p => Smooth01(0.98f, 0.6f, p.y) * 0.4f) : null);
            worn.Add($"cloth_{top}_hi");
            if (l.Jacket && l.Top != TopKind.Dress && l.Top != TopKind.Hoodie)
            {
                hidden |= Hides("jacket");
                Skinned("Jacket", file, "cloth_jacket_", null, new[] { HumanTextures.Cloth(l.Build, l.Frame, "jacket", l.JacketColour, l.JacketColour, ClothPattern.Solid, 0, HiDetail) }, "",
                        p => Smooth01(1.0f, 0.88f, p.y) * Smooth01(0.02f, 0.07f, Mathf.Abs(p.x) + Mathf.Max(0f, p.z)) * 0.4f);
                worn.Add("cloth_jacket_hi");
            }
            if (l.Top != TopKind.Dress)
            {
                string bottom = BottomName(l.Bottom);
                hidden |= Hides(bottom);
                Skinned("Bottom", file, $"cloth_{bottom}_", null, new[] { HumanTextures.Cloth(l.Build, l.Frame, bottom, l.BottomColour, l.TopAccent, l.BottomPattern, 0, HiDetail) }, "",
                        bottom == "skirt" ? (System.Func<Vector3, float>)(p => Smooth01(0.9f, 0.6f, p.y) * 0.35f) : null);
            }
            // Shoes: one atlas-mapped mesh and material (leather/suede/canvas, laces, stitching, tread).
            string shoe = $"shoe_{ShoeName(l.Shoes)}_";
            if (l.Shoes != ShoeKind.Heel) hidden |= Hides("shoes");
            var shoeMat = HumanTextures.Shoe(l.Shoes, l.ShoeColour, l.SoleColour, l.ShoeAccent, l.Persona);
            var shoeR = SkinnedMesh("Shoes", HumanMeshes.Shoe(file, shoe + lod, skel, l.Shoes), shoeMat);
            if (!HiDetail) AddSwap(shoeR, null, shoeR.sharedMesh, HumanMeshes.Shoe(file, shoe + "lo", skel, l.Shoes));

            // Skin.
            int mask = hidden;
            Skinned("Body", file, "body_", id => (mask & (1 << id)) == 0, new[] { HumanTextures.BodySkin(l, HiDetail) }, "#" + mask, null);
            var faceMat = HumanTextures.Face(l, HiDetail);
            var head = SkinnedMesh("Head", Personal($"head_f{l.Frame}_{lod}", idw, idKey), faceMat);
            if (!HiDetail) AddSwap(head, null, head.sharedMesh, Personal($"head_f{l.Frame}_lo", idw, idKey));
            faceRenderers.Add(head);
            var brow = Color.Lerp(l.HairColour, new Color(0.05f, 0.04f, 0.035f), 0.5f);
            if (HiDetail && HumanLibrary.Has(HumanLibrary.Heads, $"lashes_f{l.Frame}_hi"))
            {
                var lashes = SkinnedMesh("Lashes", Personal($"lashes_f{l.Frame}_hi", idw, idKey), HumanTextures.Lashes(Color.Lerp(brow, new Color(0.03f, 0.025f, 0.02f), 0.6f)));
                lashes.shadowCastingMode = ShadowCastingMode.Off;
                faceRenderers.Add(lashes);
            }
            if (l.Beard >= BeardStyle.Short)
            {
                string b = l.Beard.ToString().ToLowerInvariant();
                // Beards keep a natural colour even when the hair is dyed.
                Color.RGBToHSV(l.HairColour, out _, out float sat, out float val);
                var natural = sat > 0.55f && val > 0.35f ? new Color(0.09f, 0.065f, 0.05f) : l.HairColour;
                var beardCol = Color.Lerp(natural, new Color(0.7f, 0.7f, 0.68f), Mathf.Clamp01((l.Age - 45f) / 30f) * 0.5f);
                var beardMat = HumanTextures.Hair(beardCol, 3, false, false);
                var beard = SkinnedMesh("Beard", PersonalBeard($"beard_{b}_f{l.Frame}_{lod}", idw, idKey), beardMat);
                if (!HiDetail) AddSwap(beard, null, beard.sharedMesh, PersonalBeard($"beard_{b}_f{l.Frame}_lo", idw, idKey));
                faceRenderers.Add(beard);
            }

            // Hair on the head bone (skinned to a spring bone too when it hangs).
            var headBone = bones[skel["head"]];
            Vector3 headJoint = skel.Bind[skel["head"]];
            HumanMeshes.SetHead(l.Frame, headJoint);
            bool hairOn = l.Hair != HairStyle.Bald && !(l.Hat == HatKind.Beanie && (l.Hair == HairStyle.Buzz || l.Hair == HairStyle.Fade || l.Hair == HairStyle.Crop));
            if (hairOn)
            {
                string entry = $"hair_{l.Hair.ToString().ToLowerInvariant()}_f{l.Frame}_";
                int kind = HumanTextures.HairTexKind(l.Hair);
                var shellMat = HumanTextures.Hair(l.HairColour, kind);
                bool swings = HumanMeshes.HairSpring(l.Hair) != null;
                bool cards = HiDetail && l.Hat == HatKind.None && HumanMeshes.CardsFor(l.Hair) != HumanMeshes.CardStyle.None;
                if (swings)
                {
                    var hr = SkinnedMesh("Hair", HumanMeshes.SkinnedHair(entry + lod, skel, l.Hair, null, headJoint), shellMat);
                    if (!HiDetail) AddSwap(hr, null, hr.sharedMesh, HumanMeshes.SkinnedHair(entry + "lo", skel, l.Hair, null, headJoint));
                    if (cards)
                        SkinnedMesh("HairCards", HumanMeshes.SkinnedHair(entry + lod, skel, l.Hair, HumanMeshes.HairCards(entry + lod, headJoint, l.Hair), headJoint), HumanTextures.Hair(l.HairColour, kind, true));
                    var hs = bones[skel["hairSpring"]];
                    secondary.Add(hs, 60f, 7f, l.Hair == HairStyle.Ponytail ? 2.2f : 1.4f, l.Hair == HairStyle.Ponytail ? 22f : 10f);
                }
                else
                {
                    var go = RigidMesh("Hair", headBone, HumanLibrary.Rigid(HumanLibrary.Heads, entry + lod, headJoint, HiDetail ? 0.014f : 0f), shellMat);
                    if (!HiDetail) AddSwap(null, go.GetComponent<MeshFilter>(), go.GetComponent<MeshFilter>().sharedMesh, HumanLibrary.Rigid(HumanLibrary.Heads, entry + "lo", headJoint));
                    if (cards) RigidMesh("HairCards", headBone, HumanMeshes.HairCards(entry + lod, headJoint, l.Hair), HumanTextures.Hair(l.HairColour, kind, true));
                }
            }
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
                eyeL = Eye("EyeL", headBone, A.EyeL - headJoint, l.EyeColour, A);
                eyeR = Eye("EyeR", headBone, A.EyeR - headJoint, l.EyeColour, A);
            }
            face = new HumanFace(faceRenderers.ToArray(), eyeL, eyeR, seed);
            face.SetCharacter(l.Marks);

            // Accessories (original shapes, no brands).
            var chest = bones[skel["chest"]];
            var chestJoint = skel.Bind[skel["chest"]];
            var metal = HumanTextures.Metal(l.Gold);
            if (HiDetail)
            {
                if (l.Watch > 0)
                    RigidMesh("Watch", bones[skel["forearmL"]], HumanMeshes.Watch(skel, l.Watch == 2), l.Watch == 2 ? HumanTextures.Plain(new Color(0.06f, 0.06f, 0.07f), 0.45f) : metal);
                if (l.Chain > 0)
                {
                    var pivot = Pivot("ChainPivot", chest, Vector3.zero);
                    RigidMesh("Chain", pivot, HumanMeshes.Chain(file, worn.ToArray(), chestJoint, l.Chain == 2), metal);
                    secondary.Add(pivot, 140f, 10f, 0.25f, 2.5f);
                }
                if (l.Earrings > 0 && (l.Hair == HairStyle.Bald || HumanTextures.HairTexKind(l.Hair) != 0 || l.Hair == HairStyle.Ponytail || l.Hair == HairStyle.Bun || l.Hair == HairStyle.Crop))
                    RigidMesh("Earrings", headBone, HumanMeshes.Earrings(l.Frame, headJoint, l.Earrings == 2), metal);
                // The phone for the phone-checking idle, in the right hand.
                var phone = RigidMesh("Phone", bones[skel["handR"]], HumanMeshes.Phone(), HumanTextures.Plain(new Color(0.03f, 0.03f, 0.035f), 0.9f));
                phone.transform.localPosition = new Vector3(-0.012f, -0.075f, 0.012f);
                phone.transform.localRotation = Quaternion.AngleAxis(90f, Vector3.up) * Quaternion.AngleAxis(90f, Vector3.right);
                phone.SetActive(false);
                anim.Phone = phone.transform;
            }
            else anim.Phone = null;
            if (l.Bag == 2)
            {
                var pivot = Pivot("PackPivot", chest, Vector3.zero);
                RigidMesh("Backpack", pivot, HumanMeshes.Backpack(file, worn.ToArray(), chestJoint), HumanTextures.Bag(l.BagColour, false));
                secondary.Add(pivot, 90f, 9f, 0.5f, 4f);
            }
            else if (l.Bag == 1)
            {
                var bagMat = HumanTextures.Bag(l.BagColour, l.BagColour.grayscale < 0.35f);
                RigidMesh("Strap", chest, HumanMeshes.CrossStrap(file, worn.ToArray(), chestJoint), bagMat);
                var hips = bones[skel["hips"]];
                var pivot = Pivot("BagPivot", hips, new Vector3(-0.172f, 1.0f, 0.04f) - skel.Bind[skel["hips"]]);
                var bag = RigidMesh("Bag", pivot, HumanMeshes.BagBody(), bagMat);
                bag.transform.localPosition = new Vector3(-0.012f, 0f, 0f);
                secondary.Add(pivot, 45f, 4.5f, 2.5f, 25f);
            }
            secondary.Add(bones[skel["hemSpring"]], 55f, 6f, 1.2f, 9f);

            // Contact shadows: a soft blob under the body and one under each foot.
            var blobMat = HumanTextures.Blob();
            blob = Quad("ContactShadow", Root.transform, blobMat).transform;
            blob.localPosition = new Vector3(0f, 0.006f, 0f);
            blob.localScale = new Vector3(0.62f, 1f, 0.5f);
            if (HiDetail)
            {
                blobL = Quad("FootShadowL", Root.transform, blobMat).transform;
                blobR = Quad("FootShadowR", Root.transform, blobMat).transform;
            }
            else blobL = blobR = null;
            secondaryRest = true;
        }

        Mesh Personal(string entry, float[] id, string key)
        {
            var m = HumanLibrary.Personal(HumanLibrary.Heads, entry, skel, id, key);
            personalMeshes.Add(m);
            return m;
        }

        Mesh PersonalBeard(string entry, float[] id, string key) => Personal(entry, id, key);

        void AddSwap(SkinnedMeshRenderer smr, MeshFilter mf, Mesh mid, Mesh lo)
        {
            if (lo == null || lo == mid) return;
            lodSwaps.Add(new LodSwap { Skin = smr, Filter = mf, Mid = mid, Lo = lo });
        }

        void UpdateLod()
        {
            if (HiDetail || lodSwaps.Count == 0) return;
            var cam = Camera.main;
            if (cam == null) return;
            float d = (cam.transform.position - Root.transform.position).sqrMagnitude;
            bool far = farLod ? d > LodNear * LodNear : d > LodFar * LodFar;
            if (far == farLod) return;
            farLod = far;
            for (int i = 0; i < lodSwaps.Count; i++)
            {
                var s = lodSwaps[i];
                var m = far ? s.Lo : s.Mid;
                if (s.Skin != null) s.Skin.sharedMesh = m;
                if (s.Filter != null) s.Filter.sharedMesh = m;
            }
        }

        /// <summary>True when the crowd level of detail is showing (far from the camera).</summary>
        public bool FarLod => farLod;

        static float Smooth01(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>Realistic proportions and a gait of their own, both from the look (phases 1 and 10).</summary>
        void ApplyBody(HumanLook l)
        {
            uint h = (uint)l.Persona * 2246822519u + 374761393u;
            float R() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return (h & 0xFFFFFF) / 16777216f; }
            bool fem = l.Frame == 1;
            // The bodies are anatomically proportioned already (Tools/people): only small
            // per-person variation here, plus a slightly larger head for teenagers.
            float young = Mathf.Clamp01((20f - l.Age) / 6f);
            float headScale = 1f + young * 0.03f + (R() - 0.5f) * 0.025f;
            float neck = (R() - 0.5f) * 0.006f;
            float shoulders = (R() - 0.5f) * 0.008f;
            float hands = 1f + (R() - 0.5f) * 0.04f;
            float feet = 1f + (R() - 0.5f) * 0.04f;
            anim.SetProportions(headScale, neck, shoulders, hands, feet);

            float old = Mathf.Clamp01((l.Age - 55f) / 25f);
            anim.Style = new HumanAnimator.Gait
            {
                Stride = Mathf.Lerp(0.93f, 1.07f, R()) * (fem ? 0.97f : 1f),
                Arm = Mathf.Lerp(0.65f, 1.3f, R()) * (1f - 0.35f * old),
                Bounce = Mathf.Lerp(0.75f, 1.35f, R()) * (1f - 0.3f * old),
                Sway = fem ? Mathf.Lerp(1.3f, 1.9f, R()) : Mathf.Lerp(0.8f, 1.2f, R()),
                Lean = Mathf.Lerp(-2f, 3f, R()),
                Elbow = Mathf.Lerp(0f, 12f, R()),
                ToeOut = Mathf.Lerp(3f, 11f, R()),
                Shoulders = Mathf.Lerp(-4f, 4f, R()) + (l.Build == 3 ? 2f : 0f),
                HeadTilt = Mathf.Lerp(-2.5f, 2.5f, R()),
                Cadence = Mathf.Lerp(0.9f, 1.1f, R()),
            };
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

        /// <summary>A skinned part from `prefix` + level of detail ("hi", or "mid" with "lo" swapped in
        /// far from the camera).</summary>
        SkinnedMeshRenderer Skinned(string name, string file, string prefix, System.Func<int, bool> keep, Material[] materials, string suffix, System.Func<Vector3, float> hem = null)
        {
            int spring = hem != null ? skel["hemSpring"] : -1;
            var mesh = HumanLibrary.Skinned(file, prefix + (HiDetail ? "hi" : "mid"), skel, keep, suffix, hem, spring);
            var r = SkinnedMesh(name, mesh, materials);
            if (!HiDetail) AddSwap(r, null, mesh, HumanLibrary.Skinned(file, prefix + "lo", skel, keep, suffix, hem, spring));
            return r;
        }

        SkinnedMeshRenderer SkinnedMesh(string name, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Root.transform, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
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
            RigidMesh(name, bone, HumanLibrary.Rigid(HumanLibrary.Heads, entry, origin), materials);
        }

        GameObject RigidMesh(string name, Transform bone, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(bone, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            r.shadowCastingMode = HiDetail ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mats.AddRange(materials);
            parts.Add(go);
            return go;
        }

        Transform Pivot(string name, Transform parent, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            parts.Add(t.gameObject);
            return t;
        }

        GameObject Quad(string name, Transform parent, Material m)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = HumanMeshes.Blob();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            mats.Add(m);
            parts.Add(go);
            return go;
        }

        Transform Eye(string name, Transform headBone, Vector3 local, int colour, HumanLibrary.HeadAnchors A)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(headBone, false);
            pivot.localPosition = local;
            var ball = new GameObject("Ball");
            ball.transform.SetParent(pivot, false);
            // The eyeball mesh has a 11.8 mm radius; scale it to fill this head's eye socket.
            ball.transform.localScale = Vector3.one * (A.EyeRadius / 0.0118f);
            ball.AddComponent<MeshFilter>().sharedMesh = HumanLibrary.Rigid(HumanLibrary.Heads, "eye", Vector3.zero);
            var r = ball.AddComponent<MeshRenderer>();
            var m = HumanTextures.Eye(colour);
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            mats.Add(m);
            var cm = HumanTextures.Cornea();
            if (cm != null)
            {
                var cornea = new GameObject("Cornea");
                cornea.transform.SetParent(ball.transform, false);
                cornea.AddComponent<MeshFilter>().sharedMesh = HumanMeshes.Cornea(A.IrisDegrees);
                var cr = cornea.AddComponent<MeshRenderer>();
                cr.sharedMaterial = cm;
                cr.shadowCastingMode = ShadowCastingMode.Off;
                cr.receiveShadows = false;
                mats.Add(cm);
            }
            parts.Add(pivot.gameObject);
            return pivot;
        }

        void Clear()
        {
            foreach (var go in parts) HumanLibrary.Kill(go);
            parts.Clear();
            lodSwaps.Clear();
            foreach (var m in personalMeshes) HumanLibrary.ReleasePersonal(m);
            personalMeshes.Clear();
            foreach (var m in mats) HumanTextures.Release(m);
            mats.Clear();
        }

        // ------------------------------------------------------------ attention and idles

        /// <summary>Look at a world point (the player, a passing car...) with the head, neck and eyes; null to stop.</summary>
        public void SetAttention(Vector3? worldPoint)
        {
            if (anim != null) anim.LookTarget = worldPoint;
            if (face != null) face.Target = worldPoint;
        }

        public Vector3? Attention => anim != null ? anim.LookTarget : null;

        /// <summary>What to do with the hands while standing still (phone, arms folded, pockets, talking, hip-shot, looking round).</summary>
        public void SetIdle(IdleActivity activity)
        {
            if (anim == null) return;
            anim.Idle = activity;
            if (face != null) face.Talking = activity == IdleActivity.Talking || talkingByCall;
        }

        public IdleActivity Idle => anim != null ? anim.Idle : IdleActivity.None;
        bool talkingByCall;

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
            secondary.Update(dt, secondaryRest);
            secondaryRest = false;
            face.Update(dt, anim, 0f);
            UpdateShadows(motion);
            UpdateLod();
        }

        void UpdateShadows(HumanMotion motion)
        {
            if (blob == null) return;
            float down = anim.DownAmount, sit = anim.SitAmount;
            blob.gameObject.SetActive(sit < 0.5f);
            blob.localPosition = new Vector3(0f, 0.006f, -0.72f * down);
            blob.localScale = new Vector3(Mathf.Lerp(0.62f, 0.75f, down), 1f, Mathf.Lerp(0.5f, 1.9f, down));
            if (blobL == null) return;
            float ground = Root.transform.position.y;
            for (int s = 0; s < 2; s++)
            {
                var b = s == 0 ? blobL : blobR;
                var f = bones[skel[s == 0 ? "footL" : "footR"]];
                var toe = bones[skel[s == 0 ? "toeL" : "toeR"]];
                var mid = Vector3.Lerp(f.position, toe.position, 0.45f);
                float lift = Mathf.Max(0f, f.position.y - ground - 0.08f * Root.transform.localScale.y);
                float k = Mathf.Clamp01(1f - lift / 0.12f) * (1f - down) * (1f - sit);
                b.gameObject.SetActive(k > 0.05f);
                b.position = new Vector3(mid.x, ground + 0.007f, mid.z);
                var fwd = toe.position - f.position; fwd.y = 0f;
                b.rotation = fwd.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(fwd.normalized, Vector3.up) : Root.transform.rotation;
                b.localScale = new Vector3(0.13f, 1f, 0.3f) * Mathf.Lerp(0.6f, 1f, k);
            }
        }

        /// <summary>Move the mouth as if talking (until called with false).</summary>
        public void Talk(bool talking)
        {
            talkingByCall = talking;
            if (face != null) face.Talking = talking || Idle == IdleActivity.Talking;
        }

        public void Destroy()
        {
            Clear();
            HumanLibrary.Kill(Root);
        }
    }
}
