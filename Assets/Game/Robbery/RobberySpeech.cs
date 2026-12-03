using System;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 10: speech bubbles over the people you rob. This is an adapter: when the NPC work's bubble API lands
    /// (agent npc10, Assets/Game/People10), set <see cref="External"/> at integration and every robbery line goes
    /// through it instead; until then these pooled screen-space bubbles are used. No allocation per frame (text only
    /// changes when a new line is said).
    /// </summary>
    public sealed class RobberySpeech
    {
        /// <summary>Integration hook: (speaker's body, line, seconds) → true if the NPC bubble system showed it.</summary>
        public static Func<HumanView, string, float, bool> External;

        sealed class Bubble
        {
            public RectTransform Rt;
            public Image Back, Tail, Rim;
            public Text Text;
            public CanvasGroup Group;
            public int Key = int.MinValue;
            public HumanView View;
            public Vector3 Anchor;
            public float Left, Age, Height, Width = RobberySpeech.Width, SightT;
            public bool Loud, Hidden;
        }

        public const int Capacity = 6;
        /// <summary>Round 11: Settings › People bubble size on top of the text size (1 = follow the text size).</summary>
        public static float SizeMul = 1f;
        /// <summary>Round 11: test hook - skip the sight-line check.</summary>
        public bool IgnoreSight;
        /// <summary>Round 11: bubbles held back right now because the speaker is behind a building.</summary>
        public int HiddenNow { get; private set; }
        const float Width = 330f, Pad = 14f;
        readonly Bubble[] pool = new Bubble[Capacity];
        readonly RectTransform root;
        readonly Canvas canvas;

        /// <summary>Lines said so far (smoke) and the last one.</summary>
        public int Said { get; private set; }
        public string LastLine { get; private set; }
        /// <summary>Bubbles on screen right now.</summary>
        public int Shown { get; private set; }

        public RobberySpeech(Transform parent)
        {
            // Bubbles go on the canvas itself, not its safe-area child: they follow screen points.
            root = (RectTransform)Ui.Canvas(parent, "RobberyBubbles", 11, out canvas).parent;
            for (int i = 0; i < Capacity; i++)
            {
                var b = new Bubble();
                b.Rt = Ui.Rect("Bubble", root);
                b.Rt.anchorMin = b.Rt.anchorMax = Vector2.zero;
                b.Rt.pivot = new Vector2(0.5f, 0f);
                b.Group = b.Rt.gameObject.AddComponent<CanvasGroup>();
                b.Group.blocksRaycasts = false;
                b.Group.interactable = false;
                // The tail: a small square turned 45 degrees, under the panel.
                var tail = Ui.Rect("Tail", b.Rt);
                tail.anchorMin = tail.anchorMax = new Vector2(0.5f, 0f);
                tail.pivot = new Vector2(0.5f, 0.5f);
                tail.sizeDelta = new Vector2(22, 22);
                tail.anchoredPosition = new Vector2(0, 2);
                tail.localRotation = Quaternion.Euler(0, 0, 45);
                b.Tail = tail.gameObject.AddComponent<Image>();
                b.Tail.raycastTarget = false;
                b.Back = Ui.Panel(b.Rt, "Back", Ui.Cream, null, false);
                Ui.Stretch(b.Back.rectTransform);
                var rim = Ui.Rect("Rim", b.Back.rectTransform);
                Ui.Stretch(rim);
                b.Rim = rim.gameObject.AddComponent<Image>();
                b.Rim.sprite = Ui.Ring; b.Rim.type = Image.Type.Sliced; b.Rim.raycastTarget = false;
                b.Text = Ui.Label(b.Back.rectTransform, "", 23, Ui.Ink, TextAnchor.MiddleCenter, true);
                Ui.Stretch(b.Text.rectTransform, Pad, Pad, Pad * 0.7f, Pad * 0.7f);
                b.Rt.gameObject.SetActive(false);
                pool[i] = b;
            }
        }

        /// <summary>Seconds a line stays up: longer lines read for longer.</summary>
        public static float SecondsFor(string line) => Mathf.Clamp(1.6f + line.Length * 0.055f, 2.2f, 5.2f);

        /// <summary>
        /// `key` identifies the speaker (a new line from them replaces their bubble). `view` is their body if it's
        /// drawn (null = use `anchor`, a world point at head height, updated with <see cref="Move"/>).
        /// </summary>
        public void Say(int key, HumanView view, Vector3 anchor, string line, float seconds = 0)
        {
            if (string.IsNullOrEmpty(line)) return;
            Said++;
            LastLine = line;
            if (seconds <= 0) seconds = SecondsFor(line);
            if (External != null && view != null)
            {
                try { if (External(view, line, seconds)) return; } catch (Exception) { }
            }
            Bubble b = null;
            for (int i = 0; i < Capacity; i++) if (pool[i].Key == key && pool[i].Left > 0) { b = pool[i]; break; }
            if (b == null)
            {
                float oldest = float.MaxValue;
                for (int i = 0; i < Capacity; i++)
                {
                    if (pool[i].Left <= 0) { b = pool[i]; break; }
                    if (pool[i].Left < oldest) { oldest = pool[i].Left; b = pool[i]; }
                }
            }
            b.Key = key;
            b.View = view;
            b.Anchor = anchor;
            b.Left = seconds;
            b.Age = 0;
            b.Loud = IsLoud(line);
            b.Text.text = Loc.T(line);
            // Round 11: the bubble follows the text size (Settings › People can take it a step down or up).
            float ts = Mathf.Clamp(Ui.TextScale * SizeMul, 0.7f, 1.8f);
            b.Text.fontSize = Mathf.RoundToInt((b.Loud ? 26 : 24) * ts);
            b.Width = Width * Mathf.Clamp(ts, 0.85f, 1.5f);
            // Size to the text (only when the line changes): the width first, then the wrapped height in canvas units.
            b.Rt.sizeDelta = new Vector2(b.Width, 200f);
            float h = b.Text.preferredHeight;
            b.Height = Mathf.Max(48f * ts, h + Pad * 1.8f + 4f);
            b.Rt.sizeDelta = new Vector2(b.Width, b.Height);
            b.SightT = 0f;
            var fill = b.Loud ? new Color(1f, 0.93f, 0.9f, 0.97f) : new Color(0.98f, 0.96f, 0.9f, 0.96f);
            b.Back.color = fill;
            b.Tail.color = fill;
            b.Rim.color = b.Loud ? new Color(Ui.Danger.r, Ui.Danger.g, Ui.Danger.b, 0.9f) : new Color(Ui.Magenta.r, Ui.Magenta.g, Ui.Magenta.b, 0.55f);
            b.Rt.gameObject.SetActive(true);
        }

        /// <summary>Shouting: mostly capitals, or ends with "!".</summary>
        static bool IsLoud(string s)
        {
            int up = 0, letters = 0;
            for (int i = 0; i < s.Length; i++) { char c = s[i]; if (char.IsLetter(c)) { letters++; if (char.IsUpper(c)) up++; } }
            return letters > 0 && up > letters * 0.6f;
        }

        /// <summary>Moves a speaker's anchor (for someone not drawn as a body).</summary>
        public void Move(int key, Vector3 anchor)
        {
            for (int i = 0; i < Capacity; i++) if (pool[i].Key == key) pool[i].Anchor = anchor;
        }

        public bool Speaking(HumanView v)
        {
            if (v == null) return false;
            for (int i = 0; i < Capacity; i++) if (pool[i].Left > 0 && ReferenceEquals(pool[i].View, v)) return true;
            return false;
        }

        public bool SpeakingKey(int key)
        {
            for (int i = 0; i < Capacity; i++) if (pool[i].Left > 0 && pool[i].Key == key) return true;
            return false;
        }

        /// <summary>A speaker's body went away (returned to the pool): the bubble stays at the last place.</summary>
        public void Forget(HumanView v)
        {
            for (int i = 0; i < Capacity; i++)
                if (ReferenceEquals(pool[i].View, v)) { pool[i].Anchor = v.DrawnPosition + Vector3.up * 2.05f; pool[i].View = null; }
        }

        /// <summary>The state of the live bubbles (smoke diagnostics; allocates).</summary>
        public string Describe(Camera cam)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"canvas {(canvas.enabled ? "on" : "off")} root {root.rect.width:0}x{root.rect.height:0} cam {(cam != null ? cam.pixelWidth + "x" + cam.pixelHeight : "none")};");
            for (int i = 0; i < Capacity; i++)
            {
                var b = pool[i];
                if (b.Left <= 0) continue;
                var head = b.View != null && b.View.Root != null ? b.View.DrawnPosition + Vector3.up * 2.02f : b.Anchor;
                var sp = cam != null ? cam.WorldToScreenPoint(head) : Vector3.zero;
                sb.Append($" [{b.Key} left {b.Left:0.0} view {(b.View != null)} active {b.Rt.gameObject.activeSelf} head {head} screen {sp} at {b.Rt.anchoredPosition}]");
            }
            return sb.ToString();
        }

        public void Clear()
        {
            for (int i = 0; i < Capacity; i++) { pool[i].Left = 0; pool[i].Key = int.MinValue; pool[i].View = null; pool[i].Rt.gameObject.SetActive(false); }
            Shown = 0;
        }

        /// <summary>Places every bubble over its speaker's head (after the people are posed). `dt` 0 = just place.</summary>
        public void Tick(Camera cam, float dt, bool visible)
        {
            canvas.enabled = visible;
            Shown = 0;
            HiddenNow = 0;
            if (cam == null) return;
            float scale = root.rect.height > 1 ? root.rect.height / Mathf.Max(1, cam.pixelHeight) : 1f;
            for (int i = 0; i < Capacity; i++)
            {
                var b = pool[i];
                if (b.Left <= 0) { if (b.Rt.gameObject.activeSelf) b.Rt.gameObject.SetActive(false); continue; }
                b.Left -= dt;
                b.Age += dt;
                if (b.Left <= 0) { b.Rt.gameObject.SetActive(false); b.Key = int.MinValue; b.View = null; continue; }
                Vector3 head;
                if (b.View != null && b.View.Root != null && b.View.Root.activeInHierarchy)
                    head = b.View.DrawnPosition + Vector3.up * (2.02f * b.View.Root.transform.localScale.y);
                else head = b.Anchor;
                var sp = cam.WorldToScreenPoint(head);
                float dist = sp.z;
                bool onScreen = sp.z > 0.3f && sp.x > -200 && sp.x < cam.pixelWidth + 200 && sp.y > -200 && sp.y < cam.pixelHeight + 200 && dist < 60f;
                // Round 11: a speaker behind a building keeps the bubble out of sight (checked a few times a second).
                b.SightT -= dt;
                if (onScreen && (b.SightT <= 0f || dt <= 0f))
                {
                    b.SightT = 0.2f;
                    b.Hidden = !IgnoreSight && !Sight11.Clear(cam.transform.position, head);
                }
                if (onScreen && b.Hidden) { HiddenNow++; onScreen = false; }
                if (!onScreen) { if (b.Rt.gameObject.activeSelf) b.Rt.gameObject.SetActive(false); continue; }
                if (!b.Rt.gameObject.activeSelf) b.Rt.gameObject.SetActive(true);
                // Pop in, fade out; far bubbles shrink a little; stacked bubbles nudge up.
                float pop = Mathf.Clamp01(b.Age / 0.12f);
                float s = Mathf.Lerp(1.05f, 0.72f, Mathf.InverseLerp(4f, 40f, dist)) * Mathf.Lerp(0.6f, 1f, pop);
                b.Rt.localScale = new Vector3(s, s, 1);
                b.Group.alpha = Mathf.Clamp01(b.Left / 0.35f);
                var pos = new Vector2(sp.x * scale, sp.y * scale + 14f);
                for (int j = 0; j < i; j++)
                {
                    var o = pool[j];
                    if (o.Left <= 0 || !o.Rt.gameObject.activeSelf) continue;
                    var op = o.Rt.anchoredPosition;
                    if (Mathf.Abs(op.x - pos.x) < (o.Width + b.Width) * 0.4f && Mathf.Abs(op.y - pos.y) < o.Height * 0.9f) pos.y = op.y + o.Height * o.Rt.localScale.y + 8f;
                }
                b.Rt.anchoredPosition = pos;
                Shown++;
            }
        }
    }
}
