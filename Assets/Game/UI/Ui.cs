using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// The neon UI kit every menu is built from (uGUI from code, Font = TouchControls.Font): rounded panels with a
    /// glowing rim, pill buttons with press feedback, sliders, switches, segmented pickers, swatches and scrolling
    /// lists. Sizes are in canvas units (reference 1600 × 740, matched on height), so type stays large on every
    /// landscape iPhone.
    /// </summary>
    public static class Ui
    {
        public static readonly Color Ink = new Color(0.035f, 0.03f, 0.075f, 0.94f);
        public static readonly Color InkSoft = new Color(0.08f, 0.07f, 0.15f, 0.92f);
        public static readonly Color Card = new Color(0.11f, 0.09f, 0.2f, 0.95f);
        public static readonly Color Magenta = new Color(1f, 0.25f, 0.68f);
        public static readonly Color Teal = new Color(0.25f, 0.96f, 0.93f);
        public static readonly Color Sunset = new Color(1f, 0.62f, 0.25f);
        public static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
        public static readonly Color Cream = new Color(0.98f, 0.95f, 0.88f);
        public static readonly Color Dim = new Color(0.98f, 0.95f, 0.88f, 0.6f);
        public static readonly Color Danger = new Color(1f, 0.33f, 0.38f);
        public static readonly Color Good = new Color(0.45f, 1f, 0.6f);
        public static readonly Color Violet = new Color(0.62f, 0.5f, 1f);

        /// <summary>Called on every button press (the audio director plugs its click in here).</summary>
        public static Action Clicked;

        // MARK: Accessibility

        /// <summary>Text size multiplier (Settings › Accessibility). New labels use it; `Rescale` updates existing ones.</summary>
        public static float TextScale = 1f;
        /// <summary>Colour-blind-safe marker palette (blue / orange / yellow instead of red / green / gold).</summary>
        public static bool ColourBlind;
        public static Color MarkerTarget => ColourBlind ? new Color(0.94f, 0.89f, 0.26f) : Gold;
        public static Color MarkerDanger => ColourBlind ? new Color(0.84f, 0.37f, 0f) : Danger;
        public static Color MarkerDangerAlt => ColourBlind ? new Color(0f, 0.45f, 0.7f) : new Color(0.3f, 0.5f, 1f);
        public static Color MarkerHome => ColourBlind ? new Color(0.34f, 0.71f, 0.91f) : Teal;
        public static Color HealthGood => ColourBlind ? new Color(0.34f, 0.71f, 0.91f) : Good;
        public static Color HealthMid => ColourBlind ? new Color(0.94f, 0.89f, 0.26f) : Sunset;
        public static Color HealthLow => ColourBlind ? new Color(0.84f, 0.37f, 0f) : Danger;

        /// <summary>Re-sizes every label under `root` to the current TextScale (labels remember their design size).</summary>
        public static void Rescale(Transform root)
        {
            if (root == null) return;
            foreach (var t in root.GetComponentsInChildren<Text>(true))
            {
                var mark = t.GetComponent<ScaledText>();
                if (mark == null) { mark = t.gameObject.AddComponent<ScaledText>(); mark.BaseSize = t.fontSize; mark.Applied = 1f; }
                if (Mathf.Approximately(mark.Applied, TextScale)) continue;
                t.fontSize = Mathf.RoundToInt(mark.BaseSize * TextScale);
                if (t.resizeTextForBestFit) FitButtonText(t);
                mark.Applied = TextScale;
            }
        }

        // MARK: Sprites (made once, at runtime)

        static Sprite rounded, ring, glow, softCircle;
        public static Sprite Rounded => rounded ??= MakeRounded(64, 22, false);
        public static Sprite Ring => ring ??= MakeRounded(64, 22, true);
        public static Sprite Glow => glow ??= MakeGlow(64);
        public static Sprite Circle => TouchControls.Circle;
        static Sprite circleRing;
        /// <summary>A thin circular outline (round buttons, the minimap rim).</summary>
        public static Sprite CircleRing => circleRing ??= MakeCircleRing(128, 5f);

        static Sprite MakeCircleRing(int n, float width)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "ui.circlering" };
            var px = new Color32[n * n];
            float r = n / 2f - 1;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    float a = Mathf.Clamp01(r - d + 0.5f) * Mathf.Clamp01(d - (r - width) + 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        static Sprite MakeRounded(int n, int radius, bool outline)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = outline ? "ui.ring" : "ui.rounded" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, n - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, n - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    if (outline) a *= Mathf.Clamp01(d - (radius - 3.5f) + 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        static Sprite MakeGlow(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "ui.glow" };
            var px = new Color32[n * n];
            int r = n / 2;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, r, n - r);
                    float cy = Mathf.Clamp(y + 0.5f, r, n - r);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy)) / r;
                    float a = Mathf.Clamp01(1 - d);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(r - 1, r - 1, r - 1, r - 1));
        }

        // MARK: Building blocks

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Stretch(RectTransform rt, float left = 0, float right = 0, float top = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static Image Panel(Transform parent, string name, Color fill, Color? rim = null, bool raycast = true)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Rounded;
            img.type = Image.Type.Sliced;
            img.color = fill;
            img.raycastTarget = raycast;
            if (rim is Color r)
            {
                var edge = Rect("Rim", rt);
                Stretch(edge);
                var e = edge.gameObject.AddComponent<Image>();
                e.sprite = Ring; e.type = Image.Type.Sliced; e.color = new Color(r.r, r.g, r.b, 0.75f); e.raycastTarget = false;
                // Decoration, not content: a layout group on the panel must skip it.
                edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                var halo = Rect("Halo", rt);
                Stretch(halo, -14, -14, -14, -14);
                halo.SetAsFirstSibling();
                var h = halo.gameObject.AddComponent<Image>();
                h.sprite = Glow; h.type = Image.Type.Sliced; h.color = new Color(r.r, r.g, r.b, 0.16f); h.raycastTarget = false;
                halo.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            }
            return img;
        }

        public static Image Dimmer(Transform parent, float alpha = 0.55f)
        {
            var rt = Rect("Dim", parent);
            Stretch(rt, -400, -400, -400, -400);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.01f, 0.0f, 0.03f, alpha);
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color colour, TextAnchor align = TextAnchor.MiddleLeft, bool bold = true)
        {
            var rt = Rect("Label", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = TouchControls.Font;
            t.text = LocUi.Label(t, text);   // Round 8: the current language (follows later language changes)
            t.fontSize = Mathf.RoundToInt(size * TextScale);
            var mark = rt.gameObject.AddComponent<ScaledText>();
            mark.BaseSize = size;
            mark.Applied = TextScale;
            t.color = colour;
            t.alignment = align;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.raycastTarget = false;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        public static LayoutElement Size(Component c, float height = -1, float width = -1, float flexW = -1)
        {
            // Not `??`: in the Editor a missing component is a fake-null object.
            var le = c.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            if (height >= 0) { le.minHeight = height; le.preferredHeight = height; }
            if (width >= 0) { le.minWidth = width; le.preferredWidth = width; }
            if (flexW >= 0) le.flexibleWidth = flexW;
            return le;
        }

        public static VerticalLayoutGroup Column(RectTransform rt, float spacing = 14, int pad = 0, TextAnchor align = TextAnchor.UpperLeft)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(pad, pad, pad, pad);
            v.childAlignment = align;
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup Row(Transform parent, float height, float spacing = 12, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = Rect("Row", parent);
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = align;
            h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = false; h.childForceExpandHeight = true;
            Size(h, height);
            return h;
        }

        /// <summary>A vertical scrolling list filling `parent`; returns the content to add rows to.</summary>
        public static RectTransform Scroll(RectTransform parent, float spacing = 14, int pad = 6)
        {
            var view = Rect("Scroll", parent);
            Stretch(view);
            view.gameObject.AddComponent<RectMask2D>();
            var hit = view.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 30;
            sr.decelerationRate = 0.12f;
            var content = Rect("Content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            Column(content, spacing, pad);
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = content;
            sr.viewport = view;
            return content;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var c = t.GetChild(i).gameObject;
                c.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(c); else UnityEngine.Object.DestroyImmediate(c);
            }
        }

        // MARK: Controls

        public static NeonButton Button(Transform parent, string label, Color colour, Action onClick, int fontSize = 30, float height = 78)
        {
            var b = new NeonButton(parent, label, colour, onClick, fontSize);
            Size(b.Rt, height);
            return b;
        }

        public static Text Heading(Transform parent, string text, Color colour, int size = 40)
        {
            var t = Label(parent, text, size, colour);
            Size(t, size + 16);
            t.gameObject.AddComponent<Shadow>().effectColor = new Color(colour.r, colour.g, colour.b, 0.35f);
            return t;
        }

        public static Text Body(Transform parent, string text, int size = 24, Color? colour = null)
        {
            // Inside a layout group the Text reports its own wrapped height.
            return Label(parent, text, size, colour ?? Dim, TextAnchor.UpperLeft, false);
        }

        /// <summary>A label on the left, a value on the right.</summary>
        public static Text Fact(Transform parent, string label, string value, Color? valueColour = null, int size = 26)
        {
            var row = Row(parent, size + 14, 10);
            var l = Label(row.transform, label, size, Dim, TextAnchor.MiddleLeft, false);
            Size(l, -1, -1, 1);
            var v = Label(row.transform, value, size, valueColour ?? Cream, TextAnchor.MiddleRight);
            Size(v, -1, 260, 0);
            return v;
        }

        public static NeonSlider Slider(Transform parent, string label, float value, Action<float> changed, float min = 0, float max = 1, string unit = null)
        {
            var s = new NeonSlider(parent, label, value, changed, min, max) { Unit = unit };
            s.Set(value);
            Size(s.Rt, 92);
            return s;
        }

        public static NeonSwitch Switch(Transform parent, string label, bool value, Action<bool> changed)
        {
            var s = new NeonSwitch(parent, label, value, changed);
            Size(s.Rt, 76);
            return s;
        }

        public static Segmented Choice(Transform parent, string label, string[] options, int index, Action<int> changed, Color? colour = null)
        {
            var s = new Segmented(parent, label, options, index, changed, colour ?? Teal);
            Size(s.Rt, label == null ? 70 : 118);
            return s;
        }

        /// <summary>Round colour chips; the chosen one gets a ring.</summary>
        public static Swatches Swatches(Transform parent, string label, Color[] colours, int index, Action<int> changed)
        {
            var s = new Swatches(parent, label, colours, index, changed);
            Size(s.Rt, NeonGateway.Swatches.HeightFor(colours.Length, label != null));
            return s;
        }

        public static Color ToColor(NeonCore.Rgb c) => new Color(c.R, c.G, c.B);

        /// <summary>A screen-space canvas over everything else with a safe-area child.</summary>
        public static RectTransform Canvas(Transform parent, string name, int order, out UnityEngine.Canvas canvas)
        {
            var go = new GameObject(name);
            go.layer = 5;
            go.transform.SetParent(parent, false);
            canvas = go.AddComponent<UnityEngine.Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 740);
            scaler.matchWidthOrHeight = 1f;
            go.AddComponent<GraphicRaycaster>();
            var safe = Rect("Safe", go.transform);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeArea>();
            return safe;
        }

        /// <summary>Round 8: a button label shrinks (down to 60%) rather than spill out of its button, which longer
        /// Spanish labels can do; it never grows past its design size.</summary>
        public static void FitButtonText(Text t)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMaxSize = t.fontSize;
            t.resizeTextMinSize = Mathf.Max(10, Mathf.RoundToInt(t.fontSize * 0.6f));
        }

        public static string Credits(int n) => n < 0 ? "-¢" + (-n).ToString("N0") : "¢" + n.ToString("N0");
        public static string Signed(int n) => n > 0 ? "+" + n.ToString("N0") : n < 0 ? "−" + (-n).ToString("N0") : "0";
    }

    /// <summary>A label's design size, so text-size changes scale from it rather than compounding.</summary>
    public sealed class ScaledText : MonoBehaviour
    {
        public int BaseSize;
        public float Applied = 1f;
    }

    /// <summary>The game-controller focus ring on a button: grows a little and brightens while selected.</summary>
    public sealed class PadFocus : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        public Image Rim;
        public bool Selected { get; private set; }
        Color rimWas;
        public void OnSelect(BaseEventData e)
        {
            Selected = true;
            transform.localScale = Vector3.one * 1.06f;
            if (Rim != null) { rimWas = Rim.color; Rim.color = Color.white; }
        }
        public void OnDeselect(BaseEventData e)
        {
            Selected = false;
            transform.localScale = Vector3.one;
            if (Rim != null) Rim.color = rimWas;
        }
        void OnDisable() { if (Selected) OnDeselect(null); }
    }

    /// <summary>Shrinks a little under the finger, springs back (works at runtime; harmless in the Editor).</summary>
    public sealed class PressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public void OnPointerDown(PointerEventData e) => transform.localScale = Vector3.one * 0.95f;
        public void OnPointerUp(PointerEventData e) => transform.localScale = Vector3.one;
        public void OnPointerExit(PointerEventData e) => transform.localScale = Vector3.one;
        void OnDisable() => transform.localScale = Vector3.one;
    }

    public sealed class NeonButton
    {
        public readonly RectTransform Rt;
        public readonly Button Button;
        public readonly Text Text;
        readonly Image fill, rim;
        Color colour;
        bool enabled = true;

        public NeonButton(Transform parent, string label, Color colour, Action onClick, int fontSize)
        {
            this.colour = colour;
            fill = Ui.Panel(parent, "Button " + label, Color.white, colour);
            Rt = fill.rectTransform;
            rim = Rt.Find("Rim").GetComponent<Image>();
            Text = Ui.Label(Rt, label, fontSize, colour, TextAnchor.MiddleCenter);
            Ui.Stretch(Text.rectTransform, 16, 16, 0, 0);
            Ui.FitButtonText(Text);
            Button = Rt.gameObject.AddComponent<Button>();
            Button.transition = Selectable.Transition.None;
            Button.targetGraphic = fill;
            Button.onClick.AddListener(() =>
            {
                if (!enabled) return;
                Ui.Clicked?.Invoke();
                onClick?.Invoke();
            });
            Rt.gameObject.AddComponent<PressScale>();
            Rt.gameObject.AddComponent<PadFocus>().Rim = rim;
            Paint();
        }

        void Paint()
        {
            float a = enabled ? 1f : 0.35f;
            fill.color = new Color(colour.r * 0.22f, colour.g * 0.22f, colour.b * 0.22f, 0.92f * (enabled ? 1 : 0.7f));
            rim.color = new Color(colour.r, colour.g, colour.b, 0.85f * a);
            Text.color = new Color(colour.r, colour.g, colour.b, a);
        }

        public bool Enabled
        {
            get => enabled;
            set { enabled = value; Button.interactable = value; Paint(); }
        }

        public void SetLabel(string s) => Text.text = Loc.T(s);
        public void SetColour(Color c) { colour = c; Paint(); }
        public void Click() => Button.onClick.Invoke();
        public bool Active { set => Rt.gameObject.SetActive(value); }
    }

    public sealed class NeonSlider
    {
        public readonly RectTransform Rt;
        public readonly Slider Slider;
        readonly Text value;
        readonly float min, max;

        public NeonSlider(Transform parent, string label, float v, Action<float> changed, float min, float max)
        {
            this.min = min; this.max = max;
            Rt = Ui.Rect("Slider " + label, parent);
            var l = Ui.Label(Rt, label, 26, Ui.Cream);
            Ui.Place(l.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(500, 38));
            value = Ui.Label(Rt, "", 26, Ui.Teal, TextAnchor.MiddleRight);
            Ui.Place(value.rectTransform, new Vector2(1, 1), Vector2.zero, new Vector2(160, 38));
            var track = Ui.Panel(Rt, "Track", new Color(1, 1, 1, 0.12f), null, true);
            track.rectTransform.anchorMin = new Vector2(0, 0); track.rectTransform.anchorMax = new Vector2(1, 0);
            track.rectTransform.pivot = new Vector2(0.5f, 0);
            track.rectTransform.anchoredPosition = new Vector2(0, 12);
            track.rectTransform.sizeDelta = new Vector2(-20, 22);
            var fillArea = Ui.Rect("Fill Area", track.rectTransform);
            Ui.Stretch(fillArea);
            var fill = Ui.Panel(fillArea, "Fill", Ui.Teal, null, false);
            fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = Ui.Rect("Handle Area", track.rectTransform);
            Ui.Stretch(handleArea);
            var handle = Ui.Rect("Handle", handleArea);
            handle.sizeDelta = new Vector2(46, 46);
            var hi = handle.gameObject.AddComponent<Image>();
            hi.sprite = Ui.Circle; hi.color = Ui.Cream;
            Slider = track.gameObject.AddComponent<Slider>();
            Slider.fillRect = fill.rectTransform;
            Slider.handleRect = handle;
            Slider.targetGraphic = hi;
            Slider.minValue = min; Slider.maxValue = max;
            Slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            Slider.SetValueWithoutNotify(v);
            Show(v);
            Slider.onValueChanged.AddListener(x => { Show(x); changed?.Invoke(x); });
        }

        /// <summary>Shown after a whole-number value instead of the default % / × display (e.g. "°").</summary>
        public string Unit;

        void Show(float v) => value.text = Unit != null ? Mathf.RoundToInt(v) + Unit : max <= 1.001f && min >= 0 ? Mathf.RoundToInt(v * 100) + "%" : v.ToString("0.00") + "×";
        public void Set(float v) { Slider.SetValueWithoutNotify(v); Show(v); }
    }

    public sealed class NeonSwitch
    {
        public readonly RectTransform Rt;
        readonly Image pill, knob;
        readonly Action<bool> changed;
        public bool Value { get; private set; }

        public NeonSwitch(Transform parent, string label, bool v, Action<bool> changed)
        {
            this.changed = changed;
            Rt = Ui.Rect("Switch " + label, parent);
            var l = Ui.Label(Rt, label, 26, Ui.Cream);
            Ui.Stretch(l.rectTransform, 0, 150, 0, 0);
            pill = Ui.Panel(Rt, "Pill", Color.white, null, true);
            Ui.Place(pill.rectTransform, new Vector2(1, 0.5f), Vector2.zero, new Vector2(116, 56));
            var kr = Ui.Rect("Knob", pill.rectTransform);
            kr.sizeDelta = new Vector2(44, 44);
            kr.anchorMin = kr.anchorMax = new Vector2(0, 0.5f);
            knob = kr.gameObject.AddComponent<Image>();
            knob.sprite = Ui.Circle;
            knob.raycastTarget = false;
            var b = pill.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => { Ui.Clicked?.Invoke(); Set(!Value); this.changed?.Invoke(Value); });
            pill.gameObject.AddComponent<PressScale>();
            Set(v);
        }

        public void Set(bool v)
        {
            Value = v;
            pill.color = v ? new Color(Ui.Teal.r * 0.5f, Ui.Teal.g * 0.5f, Ui.Teal.b * 0.5f, 1) : new Color(1, 1, 1, 0.14f);
            knob.color = v ? Ui.Teal : new Color(0.75f, 0.73f, 0.7f);
            knob.rectTransform.anchoredPosition = new Vector2(v ? 88 : 28, 0);
        }

        public void Toggle() { Set(!Value); changed?.Invoke(Value); }
    }

    public sealed class Segmented
    {
        public readonly RectTransform Rt;
        readonly List<NeonButton> buttons = new List<NeonButton>();
        readonly Color colour, off = new Color(0.75f, 0.72f, 0.8f);
        public int Index { get; private set; }

        public Segmented(Transform parent, string label, string[] options, int index, Action<int> changed, Color colour)
        {
            this.colour = colour;
            Rt = Ui.Rect("Choice " + label, parent);
            float top = 0;
            if (label != null)
            {
                var l = Ui.Label(Rt, label, 26, Ui.Cream);
                Ui.Place(l.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(700, 38));
                top = 46;
            }
            var row = Ui.Rect("Options", Rt);
            Ui.Stretch(row, 0, 0, top, 0);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            for (int i = 0; i < options.Length; i++)
            {
                int k = i;
                var b = new NeonButton(row, options[i], colour, () => { Set(k); changed?.Invoke(k); }, 24);
                buttons.Add(b);
            }
            Set(index);
        }

        public void Set(int i)
        {
            Index = Mathf.Clamp(i, 0, buttons.Count - 1);
            for (int k = 0; k < buttons.Count; k++) buttons[k].SetColour(k == Index ? colour : off * 0.8f);
        }

        public void Click(int i) => buttons[i].Click();
    }

    public sealed class Swatches
    {
        public const int PerRow = 10;
        public static float HeightFor(int count, bool label) => (label ? 46 : 0) + Mathf.Ceil(count / (float)PerRow) * 64;
        public readonly RectTransform Rt;
        readonly List<Image> rings = new List<Image>();
        readonly Action<int> changed;
        public int Index { get; private set; }

        public Swatches(Transform parent, string label, Color[] colours, int index, Action<int> changed)
        {
            this.changed = changed;
            Rt = Ui.Rect("Swatches " + label, parent);
            float top = 0;
            if (label != null)
            {
                var l = Ui.Label(Rt, label, 26, Ui.Cream);
                Ui.Place(l.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(700, 38));
                top = 46;
            }
            var row = Ui.Rect("Chips", Rt);
            Ui.Stretch(row, 0, 0, top, 0);
            var g = row.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(56, 56);
            g.spacing = new Vector2(10, 8);
            g.startCorner = GridLayoutGroup.Corner.UpperLeft;
            g.childAlignment = TextAnchor.UpperLeft;
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = PerRow;
            for (int i = 0; i < colours.Length; i++)
            {
                int k = i;
                var chip = Ui.Rect("Chip", row);
                var img = chip.gameObject.AddComponent<Image>();
                img.sprite = Ui.Circle;
                img.color = colours[i];
                var ring = Ui.Rect("Ring", chip);
                Ui.Stretch(ring, -6, -6, -6, -6);
                var ri = ring.gameObject.AddComponent<Image>();
                ri.sprite = Ui.Ring; ri.type = Image.Type.Sliced; ri.color = Ui.Cream; ri.raycastTarget = false;
                rings.Add(ri);
                var b = chip.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { Ui.Clicked?.Invoke(); Set(k); this.changed?.Invoke(k); });
                chip.gameObject.AddComponent<PressScale>();
            }
            Set(index);
        }

        public void Set(int i)
        {
            Index = i;
            for (int k = 0; k < rings.Count; k++) rings[k].enabled = k == i;
        }
    }

    /// <summary>
    /// Shows and hides a screen with a short fade and slide (driven by the game's Tick, so it also runs while
    /// the street is paused and in the Editor smoke test).
    /// </summary>
    public sealed class Fader
    {
        public readonly RectTransform Rt;
        readonly CanvasGroup group;
        readonly Vector2 from;
        float t;
        bool shown;
        public bool Shown => shown;
        public bool Visible => Rt.gameObject.activeSelf;

        public Fader(RectTransform rt, Vector2 slideFrom)
        {
            Rt = rt;
            from = slideFrom;
            group = rt.GetComponent<CanvasGroup>();
            if (group == null) group = rt.gameObject.AddComponent<CanvasGroup>();
            rt.gameObject.SetActive(false);
        }

        public void Show(bool on)
        {
            if (on == shown) return;
            shown = on;
            if (on) Rt.gameObject.SetActive(true);
            group.interactable = on;
            group.blocksRaycasts = on;
        }

        public void Snap()
        {
            t = shown ? 1 : 0;
            Apply();
            if (!shown) Rt.gameObject.SetActive(false);
        }

        public void Tick(float dt)
        {
            if (!Rt.gameObject.activeSelf) return;
            t = Mathf.MoveTowards(t, shown ? 1 : 0, dt * 5f);
            Apply();
            if (!shown && t <= 0) Rt.gameObject.SetActive(false);
        }

        /// <summary>Reduced motion: screens fade only (no slide, no zoom).</summary>
        public static bool ReducedMotion;

        void Apply()
        {
            float e = 1 - (1 - t) * (1 - t) * (1 - t);
            group.alpha = e;
            Rt.anchoredPosition = ReducedMotion ? Vector2.zero : Vector2.Lerp(from, Vector2.zero, e);
            Rt.localScale = ReducedMotion ? Vector3.one : Vector3.one * Mathf.Lerp(0.97f, 1f, e);
        }

        /// <summary>The first button inside, for the game controller to start on.</summary>
        public Selectable FirstSelectable()
        {
            foreach (var sel in Rt.GetComponentsInChildren<Selectable>(false))
                if (sel.interactable && sel.navigation.mode != Navigation.Mode.None && !(sel is Scrollbar)) return sel;
            return null;
        }
    }
}
