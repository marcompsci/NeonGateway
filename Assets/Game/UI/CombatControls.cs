using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 touch controls for combat, added to the on-screen controls: FIRE (where PUNCH sits when a gun is out)
    /// and AIM on the right (aim is a hold, or a toggle in Settings › Aiming), RELOAD, the WEAPON button (tap for the
    /// next weapon, touch and hold for the weapon wheel: slide to a sector and let go), a small shoulder-swap button,
    /// an action button for the place you're at (raid a stash, open a case, the gun shop, talk to a crew contact),
    /// and HEARTLINE on the LEFT side of the screen. The left stick still moves and dragging on the right still aims.
    /// The left-handed layout mirrors them.
    /// </summary>
    public sealed class CombatControls
    {
        public readonly RectTransform Root;
        readonly HoldButton fire, aim, pulse, weapon;
        readonly Button reload, shoulder, action;
        readonly Text actionLabel, aimLabel;
        readonly List<(RectTransform rt, Vector2 pos, bool left)> placed = new List<(RectTransform, Vector2, bool)>();
        public event Action Reload, Shoulder, Action, NextWeapon;
        public bool FireHeld => fire.Held || ScriptFire;
        public bool AimHeld => aim.Held || ScriptAim;
        public bool PulseHeld => pulse.Held || ScriptPulse;
        /// <summary>The WEAPON button held long enough to open the wheel.</summary>
        public bool WheelHeld => weapon.Held && weaponHeldFor > 0.22f;
        public bool ScriptFire, ScriptAim, ScriptPulse;
        float weaponHeldFor;
        bool weaponWasHeld;
        public readonly CombatWheel Wheel;
        bool leftHanded;
        readonly CanvasGroup group;
        readonly DragTracker weaponDrag;
        float shownScale = -1f;

        public CombatControls(TouchControls controls)
        {
            var safe = controls.Root.Find("Safe") as RectTransform;
            if (safe == null) safe = controls.Root;
            Root = Ui.Rect("Combat", safe);
            Ui.Stretch(Root);
            fire = Hold(Root, "FIRE", new Vector2(-150, 70), 132, new Color(1f, 0.35f, 0.3f), false, out _);
            aim = Hold(Root, "AIM", new Vector2(-300, 190), 104, new Color(0.3f, 0.9f, 1f), false, out aimLabel);
            weapon = Hold(Root, "WEAPON", new Vector2(-440, 190), 86, new Color(1f, 0.84f, 0.3f), false, out _);
            reload = Tap(Root, "RELOAD", new Vector2(-430, 70), 86, new Color(1f, 0.62f, 0.25f), () => Reload?.Invoke(), false, out _);
            shoulder = Tap(Root, "<>", new Vector2(-60, 330), 64, Ui.Cream, () => Shoulder?.Invoke(), false, out _);
            action = Tap(Root, "ACTION", new Vector2(-300, 330), 116, Ui.Gold, () => Action?.Invoke(), false, out actionLabel);
            pulse = Hold(Root, Heartline.Name.ToUpperInvariant(), new Vector2(430, 120), 112, new Color(1f, 0.32f, 0.4f), true, out _);
            Wheel = new CombatWheel(Root);
            group = Root.gameObject.AddComponent<CanvasGroup>();
            weaponDrag = weapon.GetComponent<DragTracker>();
            Place();
        }

        public void SetLeftHanded(bool on) { leftHanded = on; Place(); }

        void Place()
        {
            foreach (var (rt, pos, left) in placed)
            {
                bool onLeft = left != leftHanded;
                rt.anchorMin = rt.anchorMax = new Vector2(onLeft ? 0 : 1, 0);
                // Round 10 fix: positions are authored for the right-handed layout; only the left-handed one mirrors.
                // (Before, the left-side Heartline button got -x on its left anchor and sat off the screen's edge.)
                rt.anchoredPosition = leftHanded ? new Vector2(-pos.x, pos.y) : pos;
            }
        }

        /// <summary>What's shown: the gun buttons only with a weapon (on foot), Heartline whenever on foot, the action
        /// button with its label when there's something to do here.</summary>
        public void Show(bool onFoot, bool armed, bool melee, string actionText, bool adsToggled, float scale, float opacity)
        {
            bool vis = onFoot;
            Root.gameObject.SetActive(vis);
            if (!vis) return;
            fire.gameObject.SetActive(armed);
            aim.gameObject.SetActive(armed && !melee);
            reload.gameObject.SetActive(armed && !melee);
            shoulder.gameObject.SetActive(armed && !melee);
            weapon.gameObject.SetActive(true);
            pulse.gameObject.SetActive(true);
            action.gameObject.SetActive(actionText != null);
            if (actionText != null && actionLabel.text != actionText) actionLabel.text = Loc.T(actionText);
            aimLabel.color = adsToggled ? Color.white : new Color(0.3f, 0.9f, 1f);
            if (scale != shownScale)
            {
                shownScale = scale;
                foreach (var (rt, _, _) in placed) rt.localScale = Vector3.one * scale;
            }
            group.alpha = opacity;
        }

        /// <summary>Per frame: a short tap on WEAPON cycles, a hold opens the wheel (which follows the finger).</summary>
        public void Tick(float realDt)
        {
            if (weapon.Held) weaponHeldFor += realDt;
            else
            {
                if (weaponWasHeld && weaponHeldFor <= 0.22f) NextWeapon?.Invoke();
                weaponHeldFor = 0f;
            }
            weaponWasHeld = weapon.Held;
        }

        /// <summary>Where the finger holding WEAPON is now, relative to where it pressed (canvas units).</summary>
        public Vector2 WeaponDrag => weaponDrag != null ? weaponDrag.Delta : Vector2.zero;

        HoldButton Hold(Transform parent, string label, Vector2 pos, float size, Color c, bool left, out Text text)
        {
            var rt = Round(parent, label, pos, size, c, left);
            text = Label(rt, label, 22, c);
            rt.gameObject.AddComponent<DragTracker>();
            return rt.gameObject.AddComponent<HoldButton>();
        }

        Button Tap(Transform parent, string label, Vector2 pos, float size, Color c, Action onTap, bool left, out Text text)
        {
            var rt = Round(parent, label, pos, size, c, left);
            text = Label(rt, label, 20, c);
            var b = rt.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => onTap());
            return b;
        }

        RectTransform Round(Transform parent, string name, Vector2 pos, float size, Color c, bool left)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(size, size);
            var img = go.AddComponent<Image>();
            img.sprite = TouchControls.Circle;
            img.color = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 0.55f);
            var ring = new GameObject("Ring", typeof(RectTransform));
            ring.transform.SetParent(rt, false);
            var rr = (RectTransform)ring.transform;
            rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one; rr.offsetMin = rr.offsetMax = Vector2.zero;
            var o = ring.AddComponent<Outline>();
            o.effectColor = c; o.effectDistance = new Vector2(2, 2);
            placed.Add((rt, pos, left));
            return rt;
        }

        static Text Label(RectTransform parent, string text, int size, Color c)
        {
            var t = Ui.Label(parent, text, size, c, TextAnchor.MiddleCenter);
            Ui.Stretch(t.rectTransform, 4, 4, 4, 4);
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = size; t.resizeTextMinSize = 12;
            return t;
        }
    }

    /// <summary>Remembers how far a finger has dragged since it pressed this button (the weapon wheel).</summary>
    public sealed class DragTracker : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        Vector2 start;
        public Vector2 Delta { get; private set; }
        public void OnPointerDown(PointerEventData e) { start = e.position; Delta = Vector2.zero; }
        public void OnDrag(PointerEventData e) => Delta = e.position - start;
        public void OnPointerUp(PointerEventData e) => Delta = Vector2.zero;
    }

    /// <summary>
    /// Round 9 weapon wheel: eight sectors (fists, melee, pistols, revolvers, SMGs, shotguns, rifles, marksman rifles),
    /// each showing the best weapon owned of that kind and its rounds; empty sectors are dim. Point with the finger
    /// (or the right stick) and let go to pick. Opening it slows the street a little.
    /// </summary>
    public sealed class CombatWheel
    {
        public static readonly string[] SectorNames = { "Fists", "Melee", "Pistol", "Revolver", "SMG", "Shotgun", "Rifle", "Marksman" };
        public static readonly WeaponClass?[] SectorClass = { null, WeaponClass.Melee, WeaponClass.Pistol, WeaponClass.Revolver, WeaponClass.Smg, WeaponClass.Shotgun, WeaponClass.Rifle, WeaponClass.Marksman };
        readonly RectTransform root;
        readonly Image[] sector = new Image[8];
        readonly Text[] label = new Text[8];
        public bool IsOpen => root.gameObject.activeSelf;
        public int Selected { get; private set; } = -1;
        readonly WeaponID?[] choice = new WeaponID?[8];

        public CombatWheel(RectTransform parent)
        {
            root = Ui.Rect("WeaponWheel", parent);
            Ui.Place(root, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 520));
            var back = root.gameObject.AddComponent<Image>();
            back.sprite = Ui.Circle; back.color = new Color(0.02f, 0.02f, 0.06f, 0.7f); back.raycastTarget = false;
            for (int i = 0; i < 8; i++)
            {
                float a = 90f - i * 45f;
                var rt = Ui.Rect("Sector" + i, root);
                Ui.Place(rt, new Vector2(0.5f, 0.5f), new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * 175f, new Vector2(150, 110));
                sector[i] = rt.gameObject.AddComponent<Image>();
                sector[i].sprite = Ui.Rounded; sector[i].type = Image.Type.Sliced; sector[i].raycastTarget = false;
                label[i] = Ui.Label(rt, SectorNames[i], 20, Ui.Cream, TextAnchor.MiddleCenter);
                Ui.Stretch(label[i].rectTransform, 6, 6, 6, 6);
            }
            root.gameObject.SetActive(false);
        }

        /// <summary>Fills the sectors from what's owned (the best of each class: the priciest).</summary>
        public void Open(Inventory inv)
        {
            for (int i = 0; i < 8; i++)
            {
                choice[i] = null;
                if (SectorClass[i] is WeaponClass c)
                {
                    foreach (var w in WeaponIDExtensions.AllCases)
                    {
                        if (!inv.Owns(w) || Arms.Info(w).Class != c) continue;
                        if (choice[i] == null || w.Spec().Price > choice[i].Value.Spec().Price) choice[i] = w;
                    }
                }
                string text = SectorNames[i];
                if (choice[i] is WeaponID cw)
                    text = Loc.T(Arms.Info(cw).Model) + (Arms.Info(cw).IsMelee ? "" : "\n" + inv.AmmoFor(cw));
                label[i].text = i == 0 ? Loc.T("Fists") : text;
            }
            Selected = -1;
            root.gameObject.SetActive(true);
            Paint();
        }

        /// <summary>Points at a sector with a finger's drag (pixels) or a stick (-1..1); `min` is the dead zone in
        /// the same units. Small moves keep the selection.</summary>
        public void Point(Vector2 dir, float min)
        {
            if (dir.sqrMagnitude < min * min) return;
            float a = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            int i = Mathf.RoundToInt((90f - a) / 45f);
            i = ((i % 8) + 8) % 8;
            if (i != Selected) { Selected = i; Paint(); Haptics.Selection(); }
        }

        void Paint()
        {
            for (int i = 0; i < 8; i++)
            {
                bool has = i == 0 || choice[i] != null;
                bool sel = i == Selected;
                sector[i].color = sel ? new Color(1f, 0.84f, 0.3f, 0.85f) : has ? new Color(0.15f, 0.13f, 0.28f, 0.9f) : new Color(0.08f, 0.08f, 0.1f, 0.6f);
                label[i].color = sel ? Ui.Ink : has ? Ui.Cream : Ui.Dim;
            }
        }

        /// <summary>Closes; returns (true, weapon or null for fists) if a filled sector was chosen.</summary>
        public bool Close(out WeaponID? picked)
        {
            root.gameObject.SetActive(false);
            picked = Selected > 0 ? choice[Selected] : null;
            bool ok = Selected == 0 || Selected > 0 && choice[Selected] != null;
            Selected = -1;
            return ok;
        }

        public void ScriptSelect(int i) { Selected = i; Paint(); }
    }
}
