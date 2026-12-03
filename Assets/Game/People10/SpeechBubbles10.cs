using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 (phase 3): speech bubbles over people's heads. A small pool of world-space canvases (a rounded panel, a
    /// tail and a line of text) that follow the speaker's head, turn to the camera and keep a readable size with
    /// distance. Text follows the player's text-size setting; high contrast makes the panel opaque with an outlined
    /// font; reduced motion drops the pop and float. With Subtitles on, the nearest line is also put in the caption
    /// bar. The mouth moves while the bubble is up. Showing a line builds its text mesh once; following, fading and
    /// facing the camera allocate nothing.
    /// </summary>
    public sealed class SpeechBubbles10
    {
        sealed class Bubble
        {
            public GameObject Go;
            public RectTransform Rt, BackRt, TailRt;
            public Image Back, Rim, Tail;
            public Text Text;
            public Outline Outline;
            public HumanView View;
            public float Left, Total, Age, Scale, SightT;
            public bool Talking, Hidden;
        }

        readonly Bubble[] pool;
        readonly Transform parent;
        const float Px = 0.0034f;          // metres per canvas pixel at the reference distance
        const float MaxDistance = 30f;
        public int Shown { get; private set; }
        public string LastText { get; private set; }
        public NpcTone LastTone { get; private set; }
        public HumanView LastSpeaker { get; private set; }
        /// <summary>Hud for subtitles (optional), the settings it follows.</summary>
        public Hud Hud;
        public bool HighContrast, ReducedMotion;
        /// <summary>Round 11: Settings › People bubble size on top of the text size (1 = follow the text size).</summary>
        public static float SizeMul = 1f;
        /// <summary>Round 11: bubbles hidden right now because their speaker is behind a building.</summary>
        public int HiddenNow { get; private set; }
        /// <summary>Round 11: test hook - skip the sight-line check.</summary>
        public bool IgnoreSight;
        Vector3 lastCam;
        int sightTurn;

        public SpeechBubbles10(Transform parent, int count = 5)
        {
            this.parent = parent;
            pool = new Bubble[count];
            for (int i = 0; i < count; i++) pool[i] = Make(i);
        }

        Bubble Make(int i)
        {
            var b = new Bubble();
            b.Go = new GameObject("SpeechBubble10_" + i);
            b.Go.transform.SetParent(parent, false);
            var canvas = b.Go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 20;
            b.Rt = b.Go.GetComponent<RectTransform>();
            b.Rt.sizeDelta = new Vector2(520, 200);
            b.Rt.pivot = new Vector2(0.5f, 0f);

            b.BackRt = Ui.Rect("Back", b.Rt);
            b.BackRt.anchorMin = b.BackRt.anchorMax = new Vector2(0.5f, 0f);
            b.BackRt.pivot = new Vector2(0.5f, 0f);
            b.Back = b.BackRt.gameObject.AddComponent<Image>();
            b.Back.sprite = Ui.Rounded; b.Back.type = Image.Type.Sliced; b.Back.raycastTarget = false;
            var rimRt = Ui.Rect("Rim", b.BackRt); Ui.Stretch(rimRt);
            b.Rim = rimRt.gameObject.AddComponent<Image>();
            b.Rim.sprite = Ui.Ring; b.Rim.type = Image.Type.Sliced; b.Rim.raycastTarget = false;

            b.TailRt = Ui.Rect("Tail", b.Rt);
            b.TailRt.anchorMin = b.TailRt.anchorMax = new Vector2(0.5f, 0f);
            b.TailRt.sizeDelta = new Vector2(30, 30);
            b.TailRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            b.Tail = b.TailRt.gameObject.AddComponent<Image>();
            b.Tail.raycastTarget = false;

            var textRt = Ui.Rect("Line", b.BackRt);
            Ui.Stretch(textRt, 22, 22, 12, 14);
            b.Text = textRt.gameObject.AddComponent<Text>();
            b.Text.font = TouchControls.Font;
            b.Text.alignment = TextAnchor.MiddleCenter;
            b.Text.horizontalOverflow = HorizontalWrapMode.Wrap;
            b.Text.verticalOverflow = VerticalWrapMode.Overflow;
            b.Text.raycastTarget = false;
            b.Text.supportRichText = false;
            b.Outline = textRt.gameObject.AddComponent<Outline>();
            b.Outline.effectColor = Color.black; b.Outline.effectDistance = new Vector2(2, -2);
            b.Go.SetActive(false);
            return b;
        }

        public static Color ToneColour(NpcTone t)
        {
            switch (t)
            {
                case NpcTone.Warm: return Ui.Teal;
                case NpcTone.Grumpy: return Ui.Danger;
                case NpcTone.Silly: return Ui.Gold;
                case NpcTone.Nervous: return Ui.Violet;
                case NpcTone.Smug: return Ui.Magenta;
                default: return Ui.Cream;
            }
        }

        /// <summary>Bubbles up right now.</summary>
        public int Up
        {
            get { int n = 0; foreach (var b in pool) if (b.Left > 0f) n++; return n; }
        }

        public bool IsSpeaking(HumanView v)
        {
            foreach (var b in pool) if (b.Left > 0f && b.View == v) return true;
            return false;
        }

        /// <summary>The text up over `v` (null when none).</summary>
        public string TextOver(HumanView v)
        {
            foreach (var b in pool) if (b.Left > 0f && b.View == v) return b.Text.text;
            return null;
        }

        /// <summary>Put `text` over `view` for `seconds` (0 = time to read it). Replaces that person's bubble, or
        /// the oldest one when all are up. False when there's no one to speak.</summary>
        public bool Show(HumanView view, string text, NpcTone tone, float seconds = 0f)
        {
            if (view == null || view.Root == null || string.IsNullOrEmpty(text)) return false;
            Bubble use = null;
            foreach (var b in pool) if (b.Left > 0f && b.View == view) { use = b; break; }
            if (use == null) foreach (var b in pool) if (b.Left <= 0f) { use = b; break; }
            if (use == null)
            {
                use = pool[0];
                foreach (var b in pool) if (b.Age > use.Age) use = b;
            }
            if (use.Talking && use.View != null && use.View != view && use.View.Root != null) use.View.Talk(false);
            use.View = view;
            use.Total = use.Left = seconds > 0f ? seconds : NpcChat.ReadTime(text);
            use.Age = 0f;
            // Size: a comfortable line length, wrapped to as many lines as it needs.
            float ts = Mathf.Clamp(Ui.TextScale * SizeMul, 0.7f, 1.8f);   // round 11: Settings › People bubble size
            int size = Mathf.RoundToInt(30 * ts);
            use.Text.fontSize = size;
            use.Text.fontStyle = FontStyle.Bold;
            float width = Mathf.Clamp(text.Length * size * 0.52f + 50f, 170f, 470f * Mathf.Clamp(ts, 1f, 1.5f));
            use.BackRt.sizeDelta = new Vector2(width, 100f);
            use.Text.text = text;
            float h = Mathf.Max(size * 1.3f, use.Text.preferredHeight) + 28f;
            use.BackRt.sizeDelta = new Vector2(width, h);
            use.BackRt.anchoredPosition = new Vector2(0f, 14f);
            use.TailRt.anchoredPosition = new Vector2(-width * 0.18f, 16f);
            var rim = ToneColour(tone);
            use.Back.color = HighContrast ? new Color(0f, 0f, 0f, 1f) : new Color(0.04f, 0.03f, 0.08f, 0.9f);
            use.Tail.color = use.Back.color;
            use.Rim.color = new Color(rim.r, rim.g, rim.b, 0.95f);
            use.Text.color = HighContrast ? Color.white : Ui.Cream;
            use.Outline.enabled = HighContrast;
            // Round 11: someone behind a building keeps their bubble out of sight until they come into view.
            use.Hidden = !IgnoreSight && lastCam != Vector3.zero && !Sight11.Clear(lastCam, view.HeadPosition + Vector3.up * 0.3f);
            use.SightT = 0.2f;
            use.Go.SetActive(!use.Hidden);
            use.Talking = true;
            view.Talk(true);
            Shown++;
            LastText = text; LastTone = tone; LastSpeaker = view;
            // Subtitles: lines from people close to the camera also go in the caption bar.
            if (Hud != null && Hud.Subtitles && !use.Hidden && (view.HeadPosition - lastCam).sqrMagnitude < 14f * 14f) Hud.Caption("\u201C" + text + "\u201D");
            return true;
        }

        /// <summary>Round 11: the font size of the bubble over `v` (0 when none) - the smoke test checks the size setting.</summary>
        public int FontOver(HumanView v)
        {
            foreach (var b in pool) if (b.Left > 0f && b.View == v) return b.Text.fontSize;
            return 0;
        }

        public void Hush(HumanView v)
        {
            foreach (var b in pool) if (b.View == v && b.Left > 0f) b.Left = Mathf.Min(b.Left, 0.25f);
        }

        public void Clear()
        {
            foreach (var b in pool)
            {
                if (b.Talking && b.View != null && b.View.Root != null) b.View.Talk(false);
                b.Talking = false; b.Left = 0f; b.View = null;
                if (b.Go != null) b.Go.SetActive(false);
            }
        }

        /// <summary>Follow heads, face the camera, fade out. Call once a frame after people are posed.</summary>
        public void Tick(float dt, Camera cam)
        {
            if (cam == null) return;
            TickAt(dt, cam.transform.position, cam.transform.forward);
        }

        /// <summary>Tick for a viewer at `camPos` looking along `camFwd` (previews call this before their camera exists).</summary>
        public void TickAt(float dt, Vector3 camPos, Vector3 camFwd)
        {
            lastCam = camPos;
            HiddenNow = 0;
            sightTurn++;
            foreach (var b in pool)
            {
                if (b.Left <= 0f) continue;
                b.Left -= dt; b.Age += dt;
                bool gone = b.View == null || b.View.Root == null || !b.View.Root.activeInHierarchy;
                if (b.Left <= 0f || gone)
                {
                    b.Left = 0f;
                    if (b.Talking && !gone) b.View.Talk(false);
                    b.Talking = false;
                    b.View = null;
                    b.Go.SetActive(false);
                    continue;
                }
                // Mouth stops a little before the bubble goes.
                if (b.Talking && b.Left < 0.4f) { b.View.Talk(false); b.Talking = false; }
                float scale = Mathf.Max(0.5f, b.View.Root.transform.lossyScale.y);
                var head = b.View.HeadPosition + Vector3.up * (0.3f * scale);
                float pop = ReducedMotion ? 1f : Mathf.Min(1f, 0.6f + b.Age * 4f) * (1f + 0.08f * Mathf.Sin(Mathf.Min(1f, b.Age * 5f) * Mathf.PI));
                if (!ReducedMotion) head.y += 0.025f * Mathf.Sin(b.Age * 2.1f);
                float dist = Vector3.Distance(camPos, head);
                // Round 11: re-check the sight line a few times a second (staggered across bubbles).
                b.SightT -= dt;
                if (b.SightT <= 0f)
                {
                    b.SightT = 0.18f + 0.02f * (sightTurn % 3);
                    b.Hidden = !IgnoreSight && dist < MaxDistance && !Sight11.Clear(camPos, head);
                }
                if (b.Hidden) HiddenNow++;
                bool show = dist < MaxDistance && !b.Hidden;
                if (b.Go.activeSelf != show) b.Go.SetActive(show);
                if (!show) continue;
                b.Go.transform.position = head;
                var toward = head - camPos;
                if (toward.sqrMagnitude > 1e-4f) b.Go.transform.rotation = Quaternion.LookRotation(toward, Vector3.up);
                float k = Px * Mathf.Clamp(dist / 5f, 0.75f, 2.6f) * pop;
                b.Go.transform.localScale = new Vector3(k, k, k);
                b.Scale = k;
            }
            Separate(camPos, camFwd);
        }

        /// <summary>Bubbles that would overlap on screen stack upwards instead (nearest stays put).</summary>
        void Separate(Vector3 camPos, Vector3 camFwd)
        {
            if (camFwd.sqrMagnitude < 1e-6f) return;
            camFwd.Normalize();
            var right = Vector3.Cross(Vector3.up, camFwd);
            if (right.sqrMagnitude < 1e-6f) return;
            right.Normalize();
            var up = Vector3.Cross(camFwd, right);
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < pool.Length; i++)
                {
                    var a = pool[i];
                    if (a.Left <= 0f || !a.Go.activeSelf) continue;
                    for (int j = 0; j < pool.Length; j++)
                    {
                        var b = pool[j];
                        if (j == i || b.Left <= 0f || !b.Go.activeSelf) continue;
                        var da = a.Go.transform.position - camPos; var db = b.Go.transform.position - camPos;
                        float za = Vector3.Dot(da, camFwd), zb = Vector3.Dot(db, camFwd);
                        if (za < 0.3f || zb < 0.3f || zb < za) continue;   // only the further one moves
                        float ua = Vector3.Dot(da, right) / za, ub = Vector3.Dot(db, right) / zb;
                        float va = Vector3.Dot(da, up) / za, vb = Vector3.Dot(db, up) / zb;
                        var sa = a.BackRt.sizeDelta * a.Scale; var sb = b.BackRt.sizeDelta * b.Scale;
                        float wa = sa.x / za, wb = sb.x / zb, ha = (sa.y + 20f * a.Scale) / za, hb = (sb.y + 20f * b.Scale) / zb;
                        if (Mathf.Abs(ua - ub) > (wa + wb) * 0.5f) continue;
                        // b's bottom must clear a's top: both anchors are at the bottom of the panel.
                        float need = va + ha - vb;
                        if (need <= 0f || vb + hb < va) continue;
                        b.Go.transform.position += up * (need * zb + 0.03f);
                    }
                }
        }
    }
}
