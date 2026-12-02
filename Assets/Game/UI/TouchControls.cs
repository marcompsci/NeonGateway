using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// The on-screen controls, built in code: a floating stick on the left half (drive by pointing
    /// where you want to go, or walk), buttons on the right (context: enter / exit / talk; brake;
    /// drift; sprint; punch), and drag-to-look on the free part of the right half.
    /// </summary>
    public sealed class TouchControls
    {
        public Vector2 Stick { get; private set; }
        public bool Brake => brake.Held;
        public bool Drift => drift.Held;
        public bool Sprint => sprint.Held;
        /// <summary>Round 9 movement: JUMP held, and how many times it has been pressed (a tap between steps still counts).</summary>
        public bool JumpHeld => jump.Held;
        public int JumpPresses => jump.Presses;
        public event Action Context, Punch;
        public event Action<Vector2> Look;
        public readonly Canvas Canvas;
        public readonly RectTransform Root;
        readonly HoldButton brake, drift, sprint, jump;
        Text jumpLabel;
        readonly Button contextButton, punchButton;
        readonly Text contextLabel;
        readonly RectTransform stickZone, lookZone;
        readonly StickZone stickComp;
        readonly List<(RectTransform rt, Vector2 pos)> buttons = new List<(RectTransform, Vector2)>();
        public bool LeftHanded { get; private set; }
        public static Font Font => font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        static Font font;

        public TouchControls(Transform parent)
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.transform.SetParent(parent, false);
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }
            var cgo = new GameObject("Controls");
            cgo.transform.SetParent(parent, false);
            Canvas = cgo.AddComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 10;
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 740);
            scaler.matchWidthOrHeight = 1f;
            cgo.AddComponent<GraphicRaycaster>();
            Root = (RectTransform)cgo.transform;
            var safe = Panel("Safe", Root, Color.clear);
            safe.gameObject.AddComponent<SafeArea>();
            SafeRoot = safe;   // round 10: the driving layout parents its controls here

            // Left half: the stick zone.
            var left = Panel("StickZone", safe, new Color(0, 0, 0, 0.001f));
            left.anchorMin = new Vector2(0, 0); left.anchorMax = new Vector2(0.45f, 0.85f);
            left.offsetMin = left.offsetMax = Vector2.zero;
            var stick = left.gameObject.AddComponent<StickZone>();
            stick.Build();
            stick.Changed += v => Stick = v;
            stickZone = left;
            stickComp = stick;

            // Right half: look drag behind the buttons.
            var right = Panel("LookZone", safe, new Color(0, 0, 0, 0.001f));
            right.anchorMin = new Vector2(0.45f, 0); right.anchorMax = new Vector2(1, 0.85f);
            right.offsetMin = right.offsetMax = Vector2.zero;
            right.gameObject.AddComponent<DragZone>().Dragged += d => Look?.Invoke(d);
            lookZone = right;

            brake = Hold(safe, "BRAKE", new Vector2(-150, 70), 120, new Color(0.95f, 0.3f, 0.35f));
            drift = Hold(safe, "DRIFT", new Vector2(-290, 60), 100, new Color(0.95f, 0.65f, 0.2f));
            sprint = Hold(safe, "RUN", new Vector2(-290, 60), 100, new Color(0.3f, 0.85f, 0.75f));
            contextButton = Tap(safe, "ENTER", new Vector2(-150, 220), 110, new Color(0.25f, 0.85f, 0.95f), () => Context?.Invoke(), out contextLabel);
            punchButton = Tap(safe, "PUNCH", new Vector2(-150, 70), 120, new Color(0.95f, 0.45f, 0.8f), () => Punch?.Invoke(), out _);
            // Round 9 movement: JUMP (its word follows what it would do: VAULT, CLIMB, PULL UP, ROLL...).
            jump = Hold(safe, "JUMP", new Vector2(-292, 196), 100, new Color(0.55f, 0.92f, 0.4f));
            jumpLabel = jump.GetComponentInChildren<Text>();
            buttons.Add(((RectTransform)jump.transform, ((RectTransform)jump.transform).anchoredPosition));
            foreach (var rt in new[] { (RectTransform)brake.transform, (RectTransform)drift.transform, (RectTransform)sprint.transform,
                                       (RectTransform)contextButton.transform, (RectTransform)punchButton.transform })
                buttons.Add((rt, rt.anchoredPosition));
        }

        /// <summary>Swaps the hands: stick on the right, buttons on the left (Settings).</summary>
        public void SetLeftHanded(bool on)
        {
            LeftHanded = on;
            stickZone.anchorMin = new Vector2(on ? 0.55f : 0, 0); stickZone.anchorMax = new Vector2(on ? 1 : 0.45f, 0.85f);
            lookZone.anchorMin = new Vector2(on ? 0 : 0.45f, 0); lookZone.anchorMax = new Vector2(on ? 0.55f : 1, 0.85f);
            stickZone.offsetMin = stickZone.offsetMax = lookZone.offsetMin = lookZone.offsetMax = Vector2.zero;
            stickComp.RightSide = on;
            PlaceButtons();
        }

        // Round 8 (phase 27): button size and opacity (Settings › Touch controls).
        public float ButtonScale { get; private set; } = 1f;
        public float ButtonOpacity { get; private set; } = 1f;

        /// <summary>Scales the buttons (and their distance from the corner, so they never overlap) and fades them.</summary>
        public void SetLayout(float scale, float opacity)
        {
            ButtonScale = Mathf.Clamp(scale, 0.5f, 2f);
            TouchControlsScale.Value = ButtonScale;
            ButtonOpacity = Mathf.Clamp(opacity, 0.1f, 1f);
            PlaceButtons();
            foreach (var (rt, _) in buttons)
            {
                var g = rt.GetComponent<CanvasGroup>();
                if (g == null) g = rt.gameObject.AddComponent<CanvasGroup>();
                g.alpha = ButtonOpacity;   // still tappable: only the look changes
            }
            stickComp.Opacity = ButtonOpacity;
        }

        // Round 10 (Driving/DriveLayout10.cs places the driving cluster from NeonCore.TouchLayout10).
        public RectTransform SafeRoot { get; private set; }
        public RectTransform BrakeRt => (RectTransform)brake.transform;
        public RectTransform DriftRt => (RectTransform)drift.transform;
        public RectTransform ContextRt => (RectTransform)contextButton.transform;
        public bool DrivingMode { get; private set; }
        /// <summary>Bumped whenever the buttons are put back at their own spots (the driving layout re-applies after).</summary>
        public int LayoutVersion { get; private set; }

        void PlaceButtons()
        {
            LayoutVersion++;
            bool on = LeftHanded;
            foreach (var (rt, pos) in buttons)
            {
                var p = pos * ButtonScale;
                rt.anchorMin = rt.anchorMax = new Vector2(on ? 0 : 1, 0);
                rt.anchoredPosition = on ? new Vector2(-p.x, p.y) : p;
                rt.localScale = Vector3.one * ButtonScale;
            }
        }

        /// <summary>Hides the controls (title, menus); a hidden stick lets go.</summary>
        public void SetVisible(bool on)
        {
            if (Canvas.enabled == on) return;
            Canvas.enabled = on;
            if (!on) { Stick = Vector2.zero; stickComp.Release(); brake.Clear(); drift.Clear(); sprint.Clear(); jump.Clear(); }
        }

        public void SetMode(bool driving, string context)
        {
            if (DrivingMode != driving) { DrivingMode = driving; PlaceButtons(); }   // round 10: back to the on-foot spots
            brake.gameObject.SetActive(driving);
            drift.gameObject.SetActive(driving);
            sprint.gameObject.SetActive(!driving);
            punchButton.gameObject.SetActive(!driving);
            jump.gameObject.SetActive(!driving);   // Round 9 movement
            contextButton.gameObject.SetActive(!string.IsNullOrEmpty(context));
            if (!string.IsNullOrEmpty(context)) contextLabel.text = Loc.T(context);
        }

        string jumpShown = "JUMP";

        /// <summary>Round 9 movement: the JUMP button's word (VAULT, CLIMB...). Only changes the text when it differs.</summary>
        public void SetJumpLabel(string word)
        {
            if (jumpLabel == null || ReferenceEquals(word, jumpShown) || word == jumpShown) return;
            jumpShown = word;
            jumpLabel.text = Loc.T(word);
        }

        /// <summary>Round 9: with a weapon out, FIRE (UI/CombatControls.cs) takes PUNCH's place.</summary>
        public void SetArmed(bool armed)
        {
            bool show = !armed && sprint.gameObject.activeSelf;
            if (punchButton.gameObject.activeSelf != show) punchButton.gameObject.SetActive(show);
            // Round 9 integration: the combat AIM button sits where JUMP rests, so JUMP steps up-left while armed
            // (keeping whichever side the layout mirrored it to).
            var jr = (RectTransform)jump.transform;
            float side = jr.anchoredPosition.x < 0 ? -1f : 1f;
            var want = armed ? new Vector2(440f * side, 320f) : new Vector2(292f * side, 196f);
            if ((jr.anchoredPosition - want).sqrMagnitude > 1f) jr.anchoredPosition = want;
        }

        static RectTransform Panel(string name, Transform parent, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            if (c.a > 0) go.AddComponent<Image>().color = c;
            return rt;
        }

        public static Sprite Circle => circle ??= MakeCircle();
        static Sprite circle;
        static Sprite MakeCircle()
        {
            int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01((1f - d) * 40f));
                }
            t.SetPixels(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        static Text Label(Transform parent, string text, int size)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var t = go.AddComponent<Text>();
            t.font = Font; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter;
            t.text = LocUi.Label(t, text);   // Round 8: BRAKE / FRENO...
            t.fontStyle = FontStyle.Bold; t.color = Color.white; t.raycastTarget = false;
            // Round 8: a longer word (DERRAPE, ATRACAR) shrinks to fit its round button instead of spilling out.
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = size; t.resizeTextMinSize = 14;
            return t;
        }

        static RectTransform Round(Transform parent, string name, Vector2 pos, float size, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1, 0);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(size, size);
            var img = go.AddComponent<Image>();
            img.sprite = Circle;
            img.color = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 0.55f);
            var ring = new GameObject("Ring", typeof(RectTransform));
            ring.transform.SetParent(rt, false);
            var rr = (RectTransform)ring.transform;
            rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one; rr.offsetMin = rr.offsetMax = Vector2.zero;
            var o = ring.AddComponent<Outline>();
            o.effectColor = c; o.effectDistance = new Vector2(2, 2);
            return rt;
        }

        static HoldButton Hold(Transform parent, string label, Vector2 pos, float size, Color c)
        {
            var rt = Round(parent, label, pos, size, c);
            Label(rt, label, 26).color = c;
            return rt.gameObject.AddComponent<HoldButton>();
        }

        static Button Tap(Transform parent, string label, Vector2 pos, float size, Color c, Action onTap, out Text text)
        {
            var rt = Round(parent, label, pos, size, c);
            text = Label(rt, label, 24);
            text.color = c;
            var b = rt.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => onTap());
            return b;
        }
    }

    public sealed class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public bool Held { get; private set; }
        /// <summary>Round 9: presses so far (a tap shorter than a sim step still registers).</summary>
        public int Presses { get; private set; }
        /// <summary>Round 8: the size the button rests at (Settings › Touch controls › Button size).</summary>
        float Rest => transform.parent != null && TouchControlsScale.Value > 0 ? TouchControlsScale.Value : 1f;
        public void OnPointerDown(PointerEventData e) { Held = true; Presses++; transform.localScale = Vector3.one * 0.92f * Rest; }
        public void OnPointerUp(PointerEventData e) { Held = false; transform.localScale = Vector3.one * Rest; }
        void OnDisable() => Clear();
        public void Clear() { Held = false; transform.localScale = Vector3.one * Rest; }
    }

    /// <summary>Round 8: the touch buttons' resting scale, shared with HoldButton's press animation.</summary>
    public static class TouchControlsScale { public static float Value = 1f; }

    public sealed class DragZone : MonoBehaviour, IDragHandler
    {
        public event Action<Vector2> Dragged;
        public void OnDrag(PointerEventData e) => Dragged?.Invoke(e.delta * 0.18f);
    }

    /// <summary>A floating stick: it appears where the thumb lands; output is -1..1 on each axis.</summary>
    public sealed class StickZone : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public event Action<Vector2> Changed;
        RectTransform baseRing, knob;
        const float Radius = 110f;
        Vector2 origin;
        /// <summary>The zone is on the right (left-handed layout): rest the stick near its right edge.</summary>
        public bool RightSide;
        /// <summary>Round 8: multiplies the stick's own transparency (Settings › Touch controls › Button opacity).</summary>
        public float Opacity = 1f;

        public void Release()
        {
            if (baseRing == null) return;
            Rest();
        }

        public void Build()
        {
            baseRing = new GameObject("StickBase", typeof(RectTransform)).GetComponent<RectTransform>();
            baseRing.SetParent(transform, false);
            baseRing.sizeDelta = new Vector2(Radius * 2, Radius * 2);
            var bi = baseRing.gameObject.AddComponent<Image>();
            bi.sprite = TouchControls.Circle; bi.color = new Color(1, 1, 1, 0.12f); bi.raycastTarget = false;
            knob = new GameObject("Knob", typeof(RectTransform)).GetComponent<RectTransform>();
            knob.SetParent(baseRing, false);
            knob.sizeDelta = new Vector2(90, 90);
            var ki = knob.gameObject.AddComponent<Image>();
            ki.sprite = TouchControls.Circle; ki.color = new Color(0.4f, 0.95f, 1f, 0.6f); ki.raycastTarget = false;
            baseRing.anchorMin = baseRing.anchorMax = new Vector2(0, 0);
            Rest();
        }

        void Rest()
        {
            float w = ((RectTransform)transform).rect.width;
            baseRing.anchoredPosition = new Vector2(RightSide && w > 0 ? w - 230 : 230, 200);
            knob.anchoredPosition = Vector2.zero;
            baseRing.GetComponent<Image>().color = new Color(1, 1, 1, 0.08f * Opacity);
            knob.GetComponent<Image>().color = new Color(0.4f, 0.95f, 1f, 0.6f * Opacity);
        }

        Vector2 Local(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var p);
            var r = ((RectTransform)transform).rect;
            return p - r.min;
        }

        public void OnPointerDown(PointerEventData e)
        {
            origin = Local(e);
            baseRing.anchoredPosition = origin;
            baseRing.GetComponent<Image>().color = new Color(1, 1, 1, 0.16f * Opacity);
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            var d = Vector2.ClampMagnitude(Local(e) - origin, Radius);
            knob.anchoredPosition = d;
            Changed?.Invoke(d / Radius);
        }

        public void OnPointerUp(PointerEventData e)
        {
            Rest();
            Changed?.Invoke(Vector2.zero);
        }
    }

    /// <summary>Keeps the controls inside the notch / home-indicator safe area.</summary>
    public sealed class SafeArea : MonoBehaviour
    {
        Rect last;
        void Update()
        {
            var s = Screen.safeArea;
            if (s == last || Screen.width == 0) return;
            last = s;
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(s.xMin / Screen.width, s.yMin / Screen.height);
            rt.anchorMax = new Vector2(s.xMax / Screen.width, s.yMax / Screen.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
