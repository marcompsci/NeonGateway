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

        /// <summary>
        /// Metres the whole body is lifted off its posed position this frame (round 5: the rider
        /// leaves the ground with the board in the skate plaza - set it to
        /// Bootstrap.SkateAirHeight each frame, 0 otherwise). The contact shadows stay on the ground.
        /// </summary>
        public float AirLift { get; set; }

        /// <summary>Preview aid (round 5 shots): close-ups draw their hair cards without the shell under them.</summary>
        public static bool CardsOnlyPreview;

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
                case "boardshorts": return hips | Bit("thighL") | Bit("thighR");
                case "puffer": return Bit("chest") | Bit("belly") | arms;
                case "vest": return Bit("chest") | Bit("belly");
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

        static string BottomName(BottomKind b) => b == BottomKind.Shorts ? "shorts" : b == BottomKind.Skirt ? "skirt" : b == BottomKind.BoardShorts ? "boardshorts" : "trousers";

        /// <summary>The garment mesh of a jacket style (older body files fall back to the classic cut).</summary>
        static string JacketName(JacketKind k, string file)
        {
            string n = k == JacketKind.Puffer ? "puffer" : k == JacketKind.WorkVest ? "vest" : "jacket";
            return n == "jacket" || HumanLibrary.Has(file, $"cloth_{n}_hi") ? n : "jacket";
        }

        /// <summary>A bottom's garment mesh, with the same fallback.</summary>
        static string BottomMesh(BottomKind b, string file)
        {
            string n = BottomName(b);
            return n != "boardshorts" || HumanLibrary.Has(file, "cloth_boardshorts_hi") ? n : "shorts";
        }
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
            ResetMotionState();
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
            if (l.Jacket && l.Top != TopKind.Dress && (l.Top != TopKind.Hoodie || l.JacketStyle == JacketKind.WorkVest))
            {
                string jk = JacketName(l.JacketStyle, file);
                hidden |= Hides(jk);
                var jp = l.JacketStyle == JacketKind.Denim ? ClothPattern.Denim
                       : l.JacketStyle == JacketKind.WorkVest ? (l.JacketColour.g > 0.4f && l.JacketColour.b < 0.3f && l.JacketColour.r > 0.7f ? ClothPattern.HiVis : ClothPattern.Canvas)
                       : l.JacketStyle == JacketKind.Bomber ? ClothPattern.Knit : ClothPattern.Solid;
                Skinned("Jacket", file, $"cloth_{jk}_", null, new[] { HumanTextures.Cloth(l.Build, l.Frame, jk, l.JacketColour, l.JacketColour, jp, 0, HiDetail) }, "",
                        p => Smooth01(1.0f, 0.88f, p.y) * Smooth01(0.02f, 0.07f, Mathf.Abs(p.x) + Mathf.Max(0f, p.z)) * 0.4f);
                worn.Add($"cloth_{jk}_hi");
            }
            if (l.Top != TopKind.Dress)
            {
                string bottom = BottomMesh(l.Bottom, file);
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
                string cardEntry = $"beardc_{b}_f{l.Frame}_hi";
                if (HiDetail && HumanLibrary.Has(HumanLibrary.Heads, cardEntry))
                {
                    // Close-ups: strand cards rooted on the face (they follow the jaw and the face
                    // shape) over the stubble-shaded skin - no shell.
                    var cardsR = SkinnedMesh("Beard", Personal(cardEntry, idw, idKey), HumanTextures.Hair(beardCol, 3, true, false));
                    faceRenderers.Add(cardsR);
                }
                else
                {
                    var beardMat = HumanTextures.Hair(beardCol, 3, false, false);
                    var beard = SkinnedMesh("Beard", PersonalBeard($"beard_{b}_f{l.Frame}_{lod}", idw, idKey), beardMat);
                    if (!HiDetail) AddSwap(beard, null, beard.sharedMesh, PersonalBeard($"beard_{b}_f{l.Frame}_lo", idw, idKey));
                    faceRenderers.Add(beard);
                }
            }
            // Card brows (close-ups): thin / medium / thick per person, in the brow colour.
            int browK = BrowThickness(l);
            if (HiDetail && HumanLibrary.Has(HumanLibrary.Heads, $"brows_{browK}_f{l.Frame}_hi"))
            {
                var bm = SkinnedMesh("Brows", Personal($"brows_{browK}_f{l.Frame}_hi", idw, idKey), HumanTextures.Hair(HumanTextures.Scale(HumanTextures.BrowColour(l), 1.18f), 4, true, false));
                bm.shadowCastingMode = ShadowCastingMode.Off;
                faceRenderers.Add(bm);
            }

            // Hair on the head bone (skinned to a spring bone too when it hangs).
            var headBone = bones[skel["head"]];
            Vector3 headJoint = skel.Bind[skel["head"]];
            HumanMeshes.SetHead(l.Frame, headJoint);
            bool snugHat = l.Hat == HatKind.Beanie || l.Hat == HatKind.Bucket || l.Hat == HatKind.SunHat;
            bool hairOn = l.Hair != HairStyle.Bald && !(snugHat && (l.Hair == HairStyle.Buzz || l.Hair == HairStyle.Fade || l.Hair == HairStyle.Crop));
            if (hairOn)
            {
                string entry = $"hair_{l.Hair.ToString().ToLowerInvariant()}_f{l.Frame}_";
                int kind = HumanTextures.HairTexKind(l.Hair);
                bool cards = HiDetail && l.Hat == HatKind.None && HumanMeshes.HasCards(l.Frame, l.Hair);
                bool shell = !cards || ((HumanMeshes.ShellUnderCards(l.Hair) || HumanMeshes.BakedCards(entry + lod) == null) && !CardsOnlyPreview);
                // Under cards the shell is the dense under-layer: a shade darker (self-shadowed).
                bool swings = HumanMeshes.HairSpring(l.Hair) != null;
                // Skinned (swinging) hair carries its strand directions in its tangents (round 7: the crown patch on long hair).
                var shellMat = HumanTextures.Hair(cards ? HumanTextures.Scale(l.HairColour, 0.7f) : l.HairColour, kind, false, true, cards, swings);
                if (swings)
                {
                    if (shell)
                    {
                        var hr = SkinnedMesh("Hair", HumanMeshes.SkinnedHair(entry + lod, skel, l.Hair, null, headJoint), shellMat);
                        if (!HiDetail) AddSwap(hr, null, hr.sharedMesh, HumanMeshes.SkinnedHair(entry + "lo", skel, l.Hair, null, headJoint));
                    }
                    if (cards)
                        SkinnedMesh("HairCards", HumanMeshes.SkinnedHair(entry + lod, skel, l.Hair, HumanMeshes.HairCards(entry + lod, headJoint, l.Hair), headJoint), HumanTextures.Hair(l.HairColour, kind, true));
                    var hs = bones[skel["hairSpring"]];
                    secondary.Add(hs, 60f, 7f, l.Hair == HairStyle.Ponytail ? 2.2f : 1.4f, l.Hair == HairStyle.Ponytail ? 22f : 10f);
                }
                else
                {
                    if (shell)
                    {
                        var go = RigidMesh("Hair", headBone, HumanLibrary.Rigid(HumanLibrary.Heads, entry + lod, headJoint, HiDetail ? 0.014f : 0f), shellMat);
                        if (!HiDetail) AddSwap(null, go.GetComponent<MeshFilter>(), go.GetComponent<MeshFilter>().sharedMesh, HumanLibrary.Rigid(HumanLibrary.Heads, entry + "lo", headJoint));
                    }
                    if (cards) RigidMesh("HairCards", headBone, HumanMeshes.HairCards(entry + lod, headJoint, l.Hair), HumanTextures.Hair(l.HairColour, kind, true));
                }
            }
            if (l.Hat == HatKind.Beanie)
                Rigid("Hat", headBone, $"hat_beanie_f{l.Frame}_{lod}", headJoint, HumanTextures.Knit(l.HatColour));
            else if (l.Hat == HatKind.Cap)
                Rigid("Hat", headBone, $"hat_cap_f{l.Frame}_{lod}", headJoint, HumanTextures.Plain(l.HatColour, 0.2f));
            else if ((l.Hat == HatKind.Bucket || l.Hat == HatKind.SunHat) && HumanLibrary.Has(HumanLibrary.Heads, $"hat_{(l.Hat == HatKind.Bucket ? "bucket" : "sunhat")}_f{l.Frame}_{lod}"))
                Rigid("Hat", headBone, $"hat_{(l.Hat == HatKind.Bucket ? "bucket" : "sunhat")}_f{l.Frame}_{lod}", headJoint,
                      l.Hat == HatKind.SunHat ? HumanTextures.Straw(l.HatColour) : HumanTextures.Plain(l.HatColour, 0.12f));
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
            anim.Ground = GroundHeight;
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
            carryShown = CarryKind.None; carryProp = null; carryPhone = null;
            phoneOwned = anim.Phone;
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
            CollectFirstPersonParts();
        }

        // ------------------------------------------------------------ round 6: cockpit view

        // Everything on the head (and the hair hanging from it): hidden from the camera, shadows kept, when the
        // camera sits at this person's eyes (the cockpit view), so no strand, lash or brim shows in front of the lens.
        static readonly string[] FirstPersonPartNames = { "Head", "Lashes", "Beard", "Brows", "Hair", "HairCards", "Hat", "Glasses", "EyeL", "EyeR", "Earrings", "Chain" };
        readonly List<Renderer> fpRenderers = new List<Renderer>();
        readonly List<ShadowCastingMode> fpModes = new List<ShadowCastingMode>();
        bool fpHidden;
        /// <summary>The camera is at this person's eyes: Pose hides the head and hair (shadows stay).</summary>
        public bool FirstPersonHidden => fpHidden;
        /// <summary>Distance from the head bone to the camera under which the head counts as "the camera's own".</summary>
        public const float FirstPersonRadius = 0.42f;

        void CollectFirstPersonParts()
        {
            fpRenderers.Clear(); fpModes.Clear();
            fpHidden = false;
            foreach (var go in parts)
            {
                if (go == null || System.Array.IndexOf(FirstPersonPartNames, go.name) < 0) continue;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { fpRenderers.Add(r); fpModes.Add(r.shadowCastingMode); }
            }
        }

        /// <summary>Hide (true) or show the head parts. Off-shadow parts (lashes, brows, eyes) are switched off whole.</summary>
        public void SetFirstPerson(bool hide)
        {
            if (hide == fpHidden) return;
            fpHidden = hide;
            for (int i = 0; i < fpRenderers.Count; i++)
            {
                var r = fpRenderers[i];
                if (r == null) continue;
                if (fpModes[i] == ShadowCastingMode.Off) r.forceRenderingOff = hide;
                else r.shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : fpModes[i];
            }
        }

        /// <summary>Automatic: a close-up person seated with the camera at their head (cockpit view) hides it.</summary>
        void UpdateFirstPerson()
        {
            if (!HiDetail || fpRenderers.Count == 0) return;
            bool near = anim.SitAmount > 0.5f && (HeadPosition - VehicleView.CameraPosition).sqrMagnitude < FirstPersonRadius * FirstPersonRadius;
            SetFirstPerson(near);
        }

        Mesh Personal(string entry, float[] id, string key)
        {
            var m = HumanLibrary.Personal(HumanLibrary.Heads, entry, skel, id, key);
            personalMeshes.Add(m);
            return m;
        }

        Mesh PersonalBeard(string entry, float[] id, string key) => Personal(entry, id, key);

        /// <summary>Card-brow variant (0 thin, 1 medium, 2 thick): per person, fuller on the male
        /// frame, thinning a little with age.</summary>
        static int BrowThickness(HumanLook l)
        {
            uint h = (uint)l.Marks * 2246822519u + 97u;
            h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
            float r = (h & 0xFFFF) / 65535f + (l.Frame == 0 ? 0.25f : -0.2f) - (l.Age > 60f ? 0.2f : 0f);
            return r < 0.3f ? 0 : r < 0.85f ? 1 : 2;
        }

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
        /// <summary>Round 7: the last Pose call's inputs (the instant replay records them and plays them back through
        /// Pose, so people walk, run and sit in the replay instead of sliding).</summary>
        public Vector3 LastPosition { get; private set; }
        public float LastYaw { get; private set; }
        public float LastSpeed { get; private set; }
        public HumanMotion LastMotion { get; private set; }

        public void Pose(Vector3 position, float yaw, float speed, HumanMotion motion, float dt)
        {
            LastPosition = position; LastYaw = yaw; LastSpeed = speed; LastMotion = motion;
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            // A punch that knocks someone down: they go down when the fist lands, not before.
            if (fallDelay > 0f) { fallDelay -= dt; if (motion == HumanMotion.Down) motion = HumanMotion.Stand; }
            var at = VisualPosition(position, speed, motion, dt);
            if (AirLift > 0f) at.y += AirLift;
            float y = VisualYaw(yaw, dt);
            Root.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, y, 0f) * Tilt);
            TickHits(dt);
            // Far crowd: animate at half rate (alternate frames per person), skip the face and springs.
            bool far = farLod && !HiDetail;
            anim.Cheap = far;
            anim.TrustSpeed = TrustSpeed;
            if (far)
            {
                skipDt += dt;
                skipFrame++;
                if (((skipFrame + (int)(seed & 1)) & 1) == 0 && motion == lastMotionSeen) { UpdateLod(); return; }
                dt = skipDt;
            }
            skipDt = 0f;
            lastMotionSeen = motion;
            anim.Update(speed, motion, dt, Vector3.zero);
            if (!far)
            {
                secondary.Update(dt, secondaryRest);
                secondaryRest = false;
                face.Update(dt, anim, 0f);
            }
            UpdateCarry(dt);
            UpdateShadows(motion);
            UpdateLod();
            UpdateFirstPerson();
        }

        void UpdateShadows(HumanMotion motion)
        {
            if (blob == null) return;
            float down = anim.DownAmount, sit = anim.SitAmount;
            blob.gameObject.SetActive(sit < 0.5f);
            // Lying: the shadow stretches along the body, whichever way it fell.
            var along = Quaternion.Euler(0f, anim.DownYaw, 0f) * new Vector3(0f, 0f, anim.DownFront ? 0.72f : -0.72f);
            blob.localPosition = new Vector3(along.x * down, 0.006f - AirLift / Mathf.Max(Root.transform.localScale.y, 0.1f), along.z * down);
            blob.localRotation = Quaternion.Euler(0f, anim.DownYaw * down, 0f);
            blob.localScale = new Vector3(Mathf.Lerp(0.62f, 0.75f, down), 1f, Mathf.Lerp(0.5f, 1.9f, down));
            if (blobL == null) return;
            float ground = Root.transform.position.y - AirLift;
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

        // ------------------------------------------------------------ round 4: motion on top of the sim

        /// <summary>Ground height (world y) under a world point - the city's kerbs and steps. Set once by
        /// the game (and the preview shots); null means flat ground at the feet.</summary>
        public static System.Func<Vector3, float> GroundHeight;
        /// <summary>Player: the body swings round to a new heading with a little weight instead of snapping.</summary>
        public bool SmoothYaw;
        /// <summary>Crowd: a small jump in the sim position (a shove from a punch) plays as a stagger.</summary>
        public bool AbsorbPushes;
        /// <summary>False: measure the ground speed from how the body really moved (crowd, officers).</summary>
        public bool TrustSpeed = true;
        /// <summary>Extra rotation after the yaw: a driver rolls and pitches with the car body, a rider leans with the bike.</summary>
        public Quaternion Tilt = Quaternion.identity;
        public HumanAnimator Animator => anim;
        public HumanControls Controls { get => anim.Controls; set => anim.Controls = value; }
        /// <summary>Where the body is drawn (the sim position plus any stagger, dodge or slide).</summary>
        public Vector3 DrawnPosition => Root.transform.position;
        public Vector3 HeadPosition => bones[skel["head"]].position;
        public bool Dodging => anim.Dodging;
        public bool Lying => anim.Lying;
        public float SitAmount => anim.SitAmount;
        public float DownAmount => anim.DownAmount;

        Vector3 lastSim, pushOff, pushOffV, dodgeDir, knockDir;
        bool simValid;
        float visYaw, visYawV, dodgeOffT = -1f, dodgeDist, knockT = -1f, knockDist, knockBack;
        float skipDt;
        int skipFrame;
        HumanMotion lastMotionSeen;

        void ResetMotionState()
        {
            simValid = false; pushOff = pushOffV = Vector3.zero; dodgeOffT = -1f; knockT = -1f; knockBack = 0f; fallDelay = 0f;
            visYawV = 0f; Tilt = Quaternion.identity; AbsorbPushes = false; SmoothYaw = false; TrustSpeed = true;
            for (int i = 0; i < pending.Length; i++) pending[i].T = -1f;
            if (anim != null) anim.Controls = HumanControls.None;
        }

        Vector3 VisualPosition(Vector3 sim, float speed, HumanMotion motion, float dt)
        {
            if (simValid && dt > 0f)
            {
                var d = sim - lastSim; d.y = 0f;
                float expect = Mathf.Max(0f, speed) * dt * 2.5f + 0.15f;
                float m = d.magnitude;
                if (m > 3f) pushOff = pushOffV = Vector3.zero;                 // a respawn: no stagger across town
                else if (AbsorbPushes && m > expect && m < 2.2f) pushOff -= d * (1f - expect / m);
            }
            lastSim = sim; simValid = true;
            // The shove plays out over ~0.35 s (critically damped).
            if (pushOff.sqrMagnitude > 1e-6f)
            {
                const float w = 9f;
                var a = -w * w * pushOff - 2f * w * pushOffV;
                pushOffV += a * dt; pushOff += pushOffV * dt;
            }
            var off = pushOff;
            if (dodgeOffT >= 0f)
            {
                dodgeOffT += dt;
                float t = dodgeOffT;
                float k = t < 0.32f ? Smooth01(0f, 0.32f, t) : t < 1.3f ? 1f : 1f - Smooth01(1.3f, 3f, t);
                off += dodgeDir * (dodgeDist * k);
                if (t > 3f) dodgeOffT = -1f;
            }
            if (knockT >= 0f)
            {
                knockT += dt;
                // Thrown along the ground, slowing as it scrapes; slowly given back once up again.
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(knockT / 0.55f), 2.5f);
                if (motion != HumanMotion.Down) knockBack = Mathf.MoveTowards(knockBack, 1f, dt / 1.6f);
                off += knockDir * (knockDist * k * (1f - knockBack));
                if (knockBack >= 1f) { knockT = -1f; knockBack = 0f; }
            }
            off.y = 0f;
            var at = sim + off;
            if (off.sqrMagnitude > 1e-6f && GroundHeight != null) at.y = sim.y + (GroundHeight(at) - GroundHeight(sim));
            return at;
        }

        float VisualYaw(float yaw, float dt)
        {
            if (!SmoothYaw || !simValid || dt <= 0f) { visYaw = yaw; visYawV = 0f; return yaw; }
            // Critically damped toward the sim heading (a 180 takes ~0.2 s).
            float d = Mathf.DeltaAngle(visYaw, yaw);
            const float w = 20f;
            float a = w * w * d - 2f * w * visYawV;
            visYawV += a * dt;
            visYaw += visYawV * dt;
            if (Mathf.Abs(Mathf.DeltaAngle(visYaw, yaw)) > 150f) visYaw = yaw - Mathf.Sign(d) * 150f;
            return visYaw;
        }

        // ---- reactions

        struct PendingHit { public float T; public Vector3 From; public float Strength; public bool Head; }
        readonly PendingHit[] pending = new PendingHit[3];

        /// <summary>A blow from `fromWorld` lands after `delay` seconds (so it meets the attacker's fist).</summary>
        public void Hit(Vector3 fromWorld, float strength, float delay, bool head = true)
        {
            for (int i = 0; i < pending.Length; i++)
            {
                if (pending[i].T >= 0f) continue;
                pending[i] = new PendingHit { T = Mathf.Max(0f, delay), From = fromWorld, Strength = strength, Head = head };
                return;
            }
        }

        void TickHits(float dt)
        {
            for (int i = 0; i < pending.Length; i++)
            {
                if (pending[i].T < 0f) continue;
                pending[i].T -= dt;
                if (pending[i].T > 0f) continue;
                pending[i].T = -1f;
                var travel = Root.transform.position - pending[i].From; travel.y = 0f;
                anim.Hit(Root.transform.InverseTransformDirection(travel), pending[i].Strength, pending[i].Head);
            }
        }

        /// <summary>A startle at a sudden noise or crash at `sourceWorld`.</summary>
        public void Flinch(Vector3 sourceWorld, float strength)
        {
            if (anim.DownAmount > 0.1f) return;
            var d = sourceWorld - Root.transform.position; d.y = 0f;
            anim.Flinch(Root.transform.InverseTransformDirection(d), strength);
        }

        /// <summary>Jump clear of a car at `threat` moving at `threatVel` (m/s). False if already busy.</summary>
        public bool Dodge(Vector3 threat, Vector3 threatVel, float strength)
        {
            if (anim.Dodging || anim.DownAmount > 0.1f || anim.SitAmount > 0.2f) return false;
            var p = Root.transform.position;
            var v = threatVel; v.y = 0f;
            var rel = p - threat; rel.y = 0f;
            Vector3 away;
            if (v.sqrMagnitude > 1f)
            {
                var vn = v.normalized;
                var perp = rel - vn * Vector3.Dot(rel, vn);
                away = perp.sqrMagnitude > 0.01f ? perp.normalized : new Vector3(-vn.z, 0f, vn.x);
            }
            else away = rel.sqrMagnitude > 1e-4f ? rel.normalized : -Root.transform.forward;
            dodgeDir = away;
            dodgeDist = Mathf.Lerp(0.45f, 1.05f, Mathf.Clamp01(strength));
            dodgeOffT = 0f;
            anim.Dodge(Root.transform.InverseTransformDirection(away), Root.transform.InverseTransformDirection(-rel), strength);
            return true;
        }

        /// <summary>The next fall goes this way (world), thrown `strength` (0..1; a car ~1 slides the body along).</summary>
        public void Knock(Vector3 dirWorld, float strength, bool slide)
        {
            dirWorld.y = 0f;
            if (dirWorld.sqrMagnitude < 1e-4f) return;
            dirWorld.Normalize();
            anim.SetFall(Root.transform.InverseTransformDirection(dirWorld), strength);
            if (slide) { knockDir = dirWorld; knockDist = 0.6f + 1.4f * Mathf.Clamp01(strength); knockT = 0f; knockBack = 0f; }
        }

        float fallDelay;

        /// <summary>If the sim puts this person down within `seconds`, hold the fall until then.</summary>
        public void DelayFall(float seconds) => fallDelay = Mathf.Max(fallDelay, seconds);

        /// <summary>Raise the fists (squaring up to someone).</summary>
        public void RaiseGuard(float seconds) => anim.RaiseGuard(seconds);

        /// <summary>Seconds from a punch starting to the fist landing (the victim's reaction waits this long).</summary>
        public float PunchContact => anim.ContactTime;

        /// <summary>Put a foot down at a world point (vehicle transitions).</summary>
        public void PlantFoot(int side, Vector3 world, float yaw) => anim.PlantFoot(side, world, yaw);

        /// <summary>Talking idle: speaking or listening (turn-taking).</summary>
        public void SetSpeaking(bool speaking)
        {
            anim.Speaking = speaking;
            if (face != null) face.Speaking = speaking;
        }

        /// <summary>Walking with someone and chatting (0..1).</summary>
        public float WalkTalk { get => anim.WalkTalk; set { anim.WalkTalk = value; if (face != null) face.WalkTalk = value > 0.1f && anim.Speaking; } }

        // ---- vehicles

        /// <summary>Feeds the driver or rider with the vehicle's controls and forces (call before Pose with Sit or Ride).</summary>
        public void SetVehicle(VehicleView v, float throttle, float brake, bool passenger = false)
        {
            if (v == null) { anim.Drive = default; return; }
            var d = new DriveInput
            {
                LatAccel = v.LateralAccel, LonAccel = v.ForwardAccel, Speed = Mathf.Abs(v.Speed), YawRate = v.YawRate,
                Throttle = throttle, Brake = brake, Passenger = passenger && !v.IsBike,
            };
            if (d.Passenger) { }
            else if (v.IsBike)
            {
                d.Bars = true;
                v.Grips(out d.GripL, out d.GripR);
                v.Pegs(out d.PegL, out d.PegR);
                d.Lean = v.Lean;
                d.FootDown = Mathf.Abs(v.Speed) < 1.2f;
                d.FootDownAt = v.FootDownPoint;
            }
            else if (v.HasSteeringWheel)
            {
                d.Wheel = true;
                d.WheelCentre = v.SteeringWheelWorld;
                d.WheelAxis = v.BodyForward;
                d.WheelUp = v.BodyUp;
                d.WheelRadius = v.SteeringWheelRadius;
                d.WheelAngle = v.SteeringWheelAngle;
            }
            anim.Drive = d;
        }

        /// <summary>Round 8: the rider of a rented jet ski (hands on the bars, feet in the footwells, leaning with the
        /// hull) or the speedboat's driver (hands on the console wheel). Call before Pose with Ride (jet ski) or Sit.</summary>
        public void SetBoat(BoatView b, float throttle)
        {
            if (b == null) { anim.Drive = default; return; }
            var d = new DriveInput { Speed = b.Speed, YawRate = b.YawRate, LatAccel = b.LateralAccel, Throttle = throttle };
            if (b.Straddle)
            {
                d.Bars = true;
                b.Grips(out d.GripL, out d.GripR);
                b.Footwells(out d.PegL, out d.PegR);
                d.Lean = b.Lean;
            }
            else
            {
                d.Wheel = true;
                d.WheelCentre = b.WheelWorld;
                d.WheelAxis = b.WheelAxis;
                d.WheelUp = b.WheelUp;
                d.WheelRadius = BoatShapes.HelmRadius;
                d.WheelAngle = b.WheelAngle;
            }
            anim.Drive = d;
        }

        // ---- things carried

        GameObject carryProp, carryPhone;
        Transform phoneOwned;
        CarryKind carryShown;
        float bagSwing, bagSwingV, bagRoll, bagRollV;
        Vector3 bagLastVel, bagLastPos;

        public CarryKind Carry => anim.Carry;

        /// <summary>Carry a cup, a shopping bag or a phone while walking (CrowdDirector picks; None to stop).</summary>
        public void SetCarry(CarryKind kind)
        {
            if (kind == carryShown) return;
            if (carryProp != null) { parts.Remove(carryProp); HumanLibrary.Kill(carryProp); carryProp = null; }
            carryShown = kind;
            anim.Carry = kind;
            switch (kind)
            {
                case CarryKind.Coffee:
                {
                    carryProp = CarryProps.Make("Cup", bones[skel["handR"]], CarryProps.Cup(), CarryProps.CupMaterial(Look.Persona), HiDetail);
                    carryProp.transform.localPosition = new Vector3(0.015f, -0.085f, 0.035f);
                    break;
                }
                case CarryKind.Bag:
                {
                    carryProp = CarryProps.Make("ShoppingBag", bones[skel["handL"]], CarryProps.ShoppingBag(), CarryProps.BagMaterial(Look.Persona), HiDetail);
                    carryProp.transform.localPosition = new Vector3(0f, -0.07f, 0f);
                    break;
                }
                case CarryKind.Phone:
                    if (phoneOwned == null)
                    {
                        if (carryPhone == null)
                        {
                            carryPhone = CarryProps.Make("Phone", bones[skel["handR"]], HumanMeshes.Phone(), CarryProps.PhoneMaterial(), HiDetail);
                            carryPhone.transform.localPosition = new Vector3(-0.012f, -0.075f, 0.012f);
                            carryPhone.transform.localRotation = Quaternion.AngleAxis(90f, Vector3.up) * Quaternion.AngleAxis(90f, Vector3.right);
                        }
                        anim.Phone = carryPhone.transform;
                    }
                    break;
            }
            if (carryProp != null) parts.Add(carryProp);
            if (carryPhone != null && !parts.Contains(carryPhone)) parts.Add(carryPhone);
        }

        void UpdateCarry(float dt)
        {
            if (carryProp == null) return;
            float yaw = Root.transform.eulerAngles.y;
            if (carryShown == CarryKind.Coffee)
            {
                // A cup stays upright whatever the wrist does.
                carryProp.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                return;
            }
            // A bag swings from the hand: a pendulum pushed by the hand's acceleration.
            var p = carryProp.transform.parent.position;
            if (dt > 0f)
            {
                var v = (p - bagLastPos) / dt;
                var a = (v - bagLastVel) / dt;
                if (a.sqrMagnitude > 400f) a = a.normalized * 20f;
                bagLastVel = v;
                var la = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * a;
                const float w = 6.5f, z = 0.25f;
                bagSwingV += (-w * w * bagSwing - 2f * z * w * bagSwingV + la.z * 9f) * dt;
                bagRollV += (-w * w * bagRoll - 2f * z * w * bagRollV - la.x * 9f) * dt;
                bagSwing = Mathf.Clamp(bagSwing + bagSwingV * dt, -35f, 35f);
                bagRoll = Mathf.Clamp(bagRoll + bagRollV * dt, -25f, 25f);
            }
            bagLastPos = p;
            carryProp.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(bagSwing, 0f, bagRoll);
        }
    }
}
