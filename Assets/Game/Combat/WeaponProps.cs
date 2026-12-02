using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: the weapons one person carries, as 3D props on their skeleton. The weapon in use sits in the right hand
    /// (the animator turns the hand so the barrel follows the aim and puts the left hand on the fore-end); put away, a
    /// pistol rides in a hip holster, a long gun slung across the back, a bat or wrench through the belt. A second
    /// long gun owned can be shown on the back while a pistol is out. Attachments are child meshes at the model's points.
    /// No allocation once built; swapping weapons swaps shared meshes.
    /// </summary>
    public sealed class WeaponProps
    {
        readonly HumanView view;
        readonly GameObject main, back;
        readonly MeshFilter mainMf, backMf;
        readonly MeshRenderer mainMr, backMr;
        readonly GameObject[] parts = new GameObject[4];
        readonly MeshFilter[] partMf = new MeshFilter[4];
        public WeaponID? Shown { get; private set; }
        public WeaponID? BackShown { get; private set; }
        public bool InHand { get; private set; }
        Attachment shownParts = (Attachment)(-1);
        public Transform Weapon => main.transform;
        public WeaponModel Model { get; private set; }

        public WeaponProps(HumanView view, bool shadows)
        {
            this.view = view;
            main = Make("Weapon", out mainMf, out mainMr, shadows);
            back = Make("WeaponBack", out backMf, out backMr, shadows);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = new GameObject("Attachment" + i);
                parts[i].transform.SetParent(main.transform, false);
                partMf[i] = parts[i].AddComponent<MeshFilter>();
                var r = parts[i].AddComponent<MeshRenderer>();
                r.sharedMaterials = WeaponMeshes.AttachmentMats();
                r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                parts[i].SetActive(false);
            }
            main.SetActive(false);
            back.SetActive(false);
        }

        static GameObject Make(string name, out MeshFilter mf, out MeshRenderer mr, bool shadows)
        {
            var go = new GameObject(name);
            mf = go.AddComponent<MeshFilter>();
            mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Shows `w` in the hand (inHand) or put away on its slot; `second` is an extra long gun on the back.</summary>
        public void Set(WeaponID? w, bool inHand, Attachment parts, WeaponID? second = null)
        {
            var anim = view.Animator;
            if (w is WeaponID id)
            {
                if (Shown != id) { Model = WeaponMeshes.Get(id); mainMf.sharedMesh = Model.Mesh; mainMr.sharedMaterials = Model.Mats; Shown = id; shownParts = (Attachment)(-1); }
                if (InHand != inHand || main.transform.parent == null)
                {
                    InHand = inHand;
                    var info = Arms.Info(id);
                    if (inHand)
                    {
                        main.transform.SetParent(anim.HandBone(1), false);
                        // The grip in the palm: a touch toward the fingers and the thumb side.
                        main.transform.localPosition = new Vector3(-0.012f, -0.075f, 0.018f);
                        main.transform.localRotation = Quaternion.identity;
                    }
                    else Holster(main.transform, info.Slot, anim, false);
                }
                if (shownParts != parts) ShowParts(id, parts);
                if (!main.activeSelf) main.SetActive(true);
            }
            else if (main.activeSelf) { main.SetActive(false); Shown = null; }

            if (second is WeaponID b && (w == null || b != w.Value))
            {
                if (BackShown != b)
                {
                    var bm = WeaponMeshes.Get(b);
                    backMf.sharedMesh = bm.Mesh; backMr.sharedMaterials = bm.Mats; BackShown = b;
                    Holster(back.transform, HolsterSlot.Back, anim, true);
                }
                if (!back.activeSelf) back.SetActive(true);
            }
            else if (back.activeSelf) { back.SetActive(false); BackShown = null; }
        }

        static void Holster(Transform t, HolsterSlot slot, HumanAnimator anim, bool second)
        {
            switch (slot)
            {
                case HolsterSlot.Hip:
                    t.SetParent(anim.HipsBone, false);
                    t.localPosition = new Vector3(0.19f, -0.06f, -0.01f);
                    t.localRotation = Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, 0f, 90f);
                    break;
                case HolsterSlot.Belt:
                    t.SetParent(anim.HipsBone, false);
                    t.localPosition = new Vector3(-0.17f, -0.02f, -0.06f);
                    t.localRotation = Quaternion.Euler(100f, 0f, 0f);
                    break;
                default:
                    // Slung diagonally across the back, muzzle up over the shoulder.
                    t.SetParent(anim.ChestBone, false);
                    t.localPosition = new Vector3(second ? -0.05f : 0.04f, -0.02f, -0.15f);
                    t.localRotation = Quaternion.Euler(-70f, 180f, second ? -35f : 35f);
                    break;
            }
        }

        void ShowParts(WeaponID id, Attachment on)
        {
            shownParts = on;
            var cls = Arms.Info(id).Class;
            for (int i = 0; i < parts.Length; i++)
            {
                var a = Arms.AllAttachments[i];
                bool show = (on & a) != 0 && Arms.FitsOn(id, a);
                parts[i].SetActive(show);
                if (!show) continue;
                partMf[i].sharedMesh = WeaponMeshes.AttachmentMesh(a, cls);
                parts[i].transform.localPosition = WeaponMeshes.AttachPoint(Model, a);
            }
        }

        /// <summary>False once the person it hangs on has been destroyed (a pool or scene clear).</summary>
        public bool Alive => main != null && back != null;

        public void Hide()
        {
            if (main != null && main.activeSelf) main.SetActive(false);
            if (back != null && back.activeSelf) back.SetActive(false);
            Shown = BackShown = null;
        }

        /// <summary>World muzzle point (tracers, flashes).</summary>
        public Vector3 Muzzle
        {
            get
            {
                if (Model == null || main == null || !main.activeSelf) return view.DrawnPosition + Vector3.up * 1.4f;
                var p = Model.Muzzle;
                if ((shownParts & Attachment.Suppressor) != 0 && Shown is WeaponID w && Arms.FitsOn(w, Attachment.Suppressor)) p += new Vector3(0f, 0f, 0.17f);
                return main.transform.TransformPoint(p);
            }
        }

        /// <summary>The left hand's hold point in the weapon's space (for the animator).</summary>
        public Vector3 Support => Model != null ? Model.Support : Vector3.zero;

        public void Destroy()
        {
            if (main != null) Object.Destroy(main);
            if (back != null) Object.Destroy(back);
        }
    }
}
