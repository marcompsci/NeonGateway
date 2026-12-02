using System;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 driving HUD bits: the gear box in the dash (gear, AUTO / MAN, a rev bar that goes red on the limiter),
    /// the GEAR − / GEAR + paddles (manual gearbox only), the live drift count and the CLEAN EXIT / SPUN OUT pop-up.
    /// Text only changes when its number does (no per-frame strings).
    /// </summary>
    public sealed class DriveHud10
    {
        readonly RectTransform root, gearBox, gearUp, gearDown, popRt;
        readonly Text gearText, modeText, popText, driftText;
        readonly Image revFill;
        public event Action ShiftUp, ShiftDown;
        public RectTransform GearBoxRt => gearBox;
        public RectTransform GearUpRt => gearUp;
        public RectTransform GearDownRt => gearDown;
        public bool PaddlesShown => gearUp.gameObject.activeSelf;
        /// <summary>The last pop-up's text (smoke test).</summary>
        public string LastPop { get; private set; } = "";
        int shownGear = int.MinValue, shownDrift = -1;
        bool shownManual;
        float popTimer, driftClock;

        public DriveHud10(RectTransform parent)
        {
            root = Ui.Rect("DriveHud10", parent);
            Ui.Stretch(root);
            gearBox = Ui.Rect("GearBox", root);
            var back = Ui.Panel(gearBox, "Back", new Color(0.05f, 0.04f, 0.1f, 0.72f), Ui.Teal, false);
            Ui.Stretch(back.rectTransform);
            gearText = Ui.Label(gearBox, "1", 40, Ui.Cream, TextAnchor.MiddleCenter);
            Ui.Stretch(gearText.rectTransform, 0, 0, 0, 14);
            gearText.raycastTarget = false;
            modeText = Ui.Label(gearBox, Loc.T("AUTO"), 13, Ui.Dim, TextAnchor.LowerCenter);
            Ui.Stretch(modeText.rectTransform, 0, 0, 2, 4);
            modeText.raycastTarget = false;
            var rev = Ui.Panel(gearBox, "Rev", new Color(1f, 1f, 1f, 0.08f), null, false);
            var rrt = rev.rectTransform;
            rrt.anchorMin = new Vector2(0f, 1f); rrt.anchorMax = new Vector2(1f, 1f); rrt.pivot = new Vector2(0f, 1f);
            rrt.offsetMin = new Vector2(4f, -8f); rrt.offsetMax = new Vector2(-4f, -4f);
            revFill = Ui.Panel(rev.rectTransform, "Fill", Ui.Teal, null, false);
            var frt = revFill.rectTransform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = new Vector2(0f, 1f); frt.pivot = new Vector2(0f, 0.5f);
            frt.offsetMin = frt.offsetMax = Vector2.zero;
            gearDown = Paddle("GEAR −", () => ShiftDown?.Invoke());
            gearUp = Paddle("GEAR +", () => ShiftUp?.Invoke());
            // Pop-ups: centre, above the tutorial line.
            popRt = Ui.Rect("DriftPop", root);
            Ui.Place(popRt, new Vector2(0.5f, 0f), new Vector2(0f, 300f), new Vector2(700f, 90f));
            popText = Ui.Label(popRt, "", 40, Ui.Gold, TextAnchor.MiddleCenter);
            Ui.Stretch(popText.rectTransform);
            popText.raycastTarget = false;
            popText.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.6f);
            driftText = Ui.Label(popRt, "", 28, Ui.Teal, TextAnchor.LowerCenter);
            Ui.Stretch(driftText.rectTransform, 0, 0, -44, 44);
            driftText.raycastTarget = false;
            root.gameObject.SetActive(false);
        }

        RectTransform Paddle(string label, Action tap)
        {
            var go = new GameObject(label, typeof(RectTransform));
            go.transform.SetParent(root, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(80, 80);
            var img = go.AddComponent<Image>();
            img.sprite = TouchControls.Circle;
            img.color = new Color(Ui.Cream.r * 0.3f, Ui.Cream.g * 0.3f, Ui.Cream.b * 0.3f, 0.55f);
            var o = go.AddComponent<Outline>();
            o.effectColor = Ui.Cream; o.effectDistance = new Vector2(2, 2);
            var t = Ui.Label(rt, Loc.T(label), 18, Ui.Cream, TextAnchor.MiddleCenter);
            Ui.Stretch(t.rectTransform, 4, 4, 4, 4);
            t.raycastTarget = false;
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = 18; t.resizeTextMinSize = 11;
            var b = go.AddComponent<Button>();
            b.onClick.AddListener(() => tap());
            go.SetActive(false);
            return rt;
        }

        /// <summary>Smoke test: tap a paddle the way a finger would.</summary>
        public void ScriptTap(bool up) => (up ? gearUp : gearDown).GetComponent<Button>().onClick.Invoke();

        public void Pop(string what, int points, bool good)
        {
            LastPop = points > 0 ? what + "  +" + points.ToString("N0") : what;
            popText.text = LastPop;
            popText.color = good ? Ui.Gold : Ui.Danger;
            popTimer = 1.6f;
        }

        public void Tick(float dt, bool driving, int gear, bool manual, float rpm, bool limiter, int driftPoints, float throttle, float brake)
        {
            if (root.gameObject.activeSelf != driving) root.gameObject.SetActive(driving);
            if (!driving) { popTimer = 0f; return; }
            if (gear != shownGear)
            {
                shownGear = gear;
                gearText.text = gear < 0 ? "R" : gear == 0 ? "N" : GearDigits[Mathf.Clamp(gear, 1, 9)];
            }
            if (manual != shownManual || modeText.text.Length == 0)
            {
                shownManual = manual;
                modeText.text = Loc.T(manual ? "MAN" : "AUTO");
            }
            if (gearUp.gameObject.activeSelf != manual) { gearUp.gameObject.SetActive(manual); gearDown.gameObject.SetActive(manual); }
            var f = revFill.rectTransform;
            f.anchorMax = new Vector2(Mathf.Clamp01(rpm), 1f);
            revFill.color = limiter || rpm > 0.96f ? Ui.Danger : rpm > 0.85f ? Ui.Gold : Ui.Teal;
            // Live drift count (a few updates a second at most).
            driftClock -= dt;
            if (driftPoints != shownDrift && driftClock <= 0f)
            {
                driftClock = 0.15f;
                shownDrift = driftPoints;
                driftText.text = driftPoints > 0 ? Loc.T("DRIFT") + "  " + driftPoints : "";
            }
            popTimer = Mathf.Max(0f, popTimer - dt);
            var c = popText.color;
            float alpha = Mathf.Clamp01(popTimer / 0.4f);
            if (Mathf.Abs(c.a - alpha) > 0.01f) { c.a = alpha; popText.color = c; }
        }

        static readonly string[] GearDigits = { "N", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
    }

    /// <summary>Round 10: hot front brake discs glowing orange through the wheels at night after hard braking.</summary>
    public sealed class BrakeGlow10
    {
        readonly Transform[] discs = new Transform[2];
        readonly Renderer[] rends = new Renderer[2];
        bool shown;

        public BrakeGlow10(Transform parent)
        {
            var mat = Mats.Fx("fx.brakeglow10", new Color(1f, 0.42f, 0.12f, 0.85f), Textures.SoftDot(), 2);
            for (int i = 0; i < discs.Length; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "BrakeGlow" + i;
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                var r = go.GetComponent<Renderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                rends[i] = r;
                discs[i] = go.transform;
                go.SetActive(false);
            }
        }

        public void Tick(VehicleView view, float heat)
        {
            bool on = view != null && heat > 0.12f;
            if (!on) { if (shown) { foreach (var d in discs) d.gameObject.SetActive(false); shown = false; } return; }
            shown = true;
            int k = 0;
            var root = view.Root.transform;
            for (int i = 0; i < view.WheelCount && k < discs.Length; i++)
            {
                if (!view.WheelIsFront(i)) continue;
                var p = view.WheelContact(i);
                float sideSign = Mathf.Sign(root.InverseTransformPoint(p).x);
                var outward = root.right * sideSign;
                var d = discs[k++];
                if (!d.gameObject.activeSelf) d.gameObject.SetActive(true);
                d.position = p + root.up * 0.33f + outward * 0.06f;
                d.rotation = Quaternion.LookRotation(outward, root.up);
                d.localScale = Vector3.one * (0.3f + 0.25f * heat);
            }
            for (; k < discs.Length; k++) if (discs[k].gameObject.activeSelf) discs[k].gameObject.SetActive(false);
        }
    }
}
