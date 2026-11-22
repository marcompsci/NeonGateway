using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 phase 27: stickers, text labels, frames and extra filters in photo mode. The decorations are drawn on a
    /// canvas in the photo camera's own space (ScreenSpaceCamera, just past the near plane), so the camera renders them
    /// into the captured PNG with the street, and the photo goes into the in-app gallery exactly as before: nothing new
    /// is written anywhere and no permission is needed. The controls (a DECORATE panel on the left, and an invisible
    /// drag handle over each sticker) are on an overlay canvas, which the capture never includes. Stickers are drawn by
    /// the game from simple shapes (original art).
    /// </summary>
    public sealed class SocialPhoto
    {
        public readonly PhotoLayout Layout = new PhotoLayout();
        readonly PhotoMode photo;
        readonly Bootstrap game;
        readonly Canvas decorCanvas;
        readonly RectTransform decorRoot, itemsRoot, frameRoot, overlayRoot;
        readonly RectTransform uiRoot, handlesRoot, panel, panelContent, toggle;
        readonly Text info;
        readonly List<View> views = new List<View>(PhotoLayout.MaxItems);
        DecorItem selected;
        int tab;
        bool shown, panelOpen;
        int builtFrame = -1, builtOverlay = -1;

        sealed class View
        {
            public DecorItem Item;
            public RectTransform Visual, Handle;
            public Graphic Graphic;
            public Image Ring;
        }

        public SocialPhoto(Transform parent, PhotoMode photo, Bootstrap game)
        {
            this.photo = photo;
            this.game = game;
            // The decorations: in the camera's space so captures include them.
            var go = new GameObject("PhotoDecor");
            go.layer = 5;
            go.transform.SetParent(parent, false);
            decorCanvas = go.AddComponent<Canvas>();
            decorCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            decorCanvas.sortingOrder = 5;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 740);
            scaler.matchWidthOrHeight = 1f;
            decorRoot = (RectTransform)go.transform;
            overlayRoot = Ui.Stretch(Ui.Rect("Overlay", decorRoot));
            frameRoot = Ui.Stretch(Ui.Rect("Frame", decorRoot));
            itemsRoot = Ui.Stretch(Ui.Rect("Items", decorRoot));
            go.SetActive(false);

            // The controls: an overlay above the photo-mode panel.
            var safe = Ui.Canvas(parent, "PhotoDecorUi", 21, out _);
            uiRoot = (RectTransform)safe.parent;
            handlesRoot = Ui.Stretch(Ui.Rect("Handles", uiRoot));
            var tg = Ui.Button(safe, "DECORATE", Ui.Good, () => OpenPanel(!panelOpen), 22, 60);
            toggle = tg.Rt;
            Ui.Place(toggle, new Vector2(0, 1), new Vector2(16, -16), new Vector2(220, 60));
            var p = Ui.Panel(safe, "DecorPanel", Ui.Ink, Ui.Good);
            panel = p.rectTransform;
            Ui.Place(panel, new Vector2(0, 0.5f), new Vector2(16, -30), new Vector2(430, 600));
            var page = Ui.Rect("Page", panel);
            Ui.Stretch(page, 16, 16, 14, 64);
            panelContent = Ui.Scroll(page, 8, 4);
            info = Ui.Label(panel, "", 20, Ui.Dim, TextAnchor.MiddleCenter, false);
            info.rectTransform.anchorMin = new Vector2(0, 0); info.rectTransform.anchorMax = new Vector2(1, 0);
            info.rectTransform.pivot = new Vector2(0.5f, 0);
            info.rectTransform.sizeDelta = new Vector2(-20, 56);
            info.rectTransform.anchoredPosition = new Vector2(0, 4);
            panel.gameObject.SetActive(false);
            uiRoot.gameObject.SetActive(false);
            photo.Closed += Hide;
            PhotoGallery.BeforeRender += () => { if (shown) Canvas.ForceUpdateCanvases(); };
        }

        public bool Shown => shown;
        public bool PanelOpen => panelOpen;
        public DecorItem Selected => selected;

        // MARK: Showing

        public void Tick(float dt)
        {
            if (photo.IsOpen != shown) { if (photo.IsOpen) Show(); else Hide(); }
            if (!shown) return;
            bool ui = !photo.UiHidden;
            if (uiRoot.gameObject.activeSelf != ui) uiRoot.gameObject.SetActive(ui);
            var cam = game.Camera.Cam;
            float plane = cam.nearClipPlane + 0.04f;
            if (!ReferenceEquals(decorCanvas.worldCamera, cam)) decorCanvas.worldCamera = cam;
            if (Mathf.Abs(decorCanvas.planeDistance - plane) > 1e-4f) decorCanvas.planeDistance = plane;
        }

        void Show()
        {
            shown = true;
            decorCanvas.worldCamera = game.Camera.Cam;
            decorCanvas.planeDistance = game.Camera.Cam.nearClipPlane + 0.04f;
            decorRoot.gameObject.SetActive(true);
            uiRoot.gameObject.SetActive(true);
            OpenPanel(false);
            RebuildFrame();
        }

        void Hide()
        {
            shown = false;
            decorRoot.gameObject.SetActive(false);
            uiRoot.gameObject.SetActive(false);
            Select(null);
        }

        /// <summary>Leaving for the title: the decorations go.</summary>
        public void Close()
        {
            Hide();
            ClearAll();
        }

        public void OpenPanel(bool open)
        {
            panelOpen = open;
            panel.gameObject.SetActive(open);
            toggle.GetComponentInChildren<Text>().text = open ? "CLOSE" : "DECORATE";
            if (open) BuildPanel();
        }

        // MARK: The panel

        static readonly string[] Tabs = { "STICKERS", "TEXT", "FRAME", "FILTER" };

        void BuildPanel()
        {
            Ui.Clear(panelContent);
            Ui.Heading(panelContent, "DECORATE", Ui.Good, 26);
            Ui.Choice(panelContent, null, Tabs, tab, i => { tab = i; BuildPanel(); }, Ui.Good);
            var gridRt = Ui.Rect("Grid", panelContent);
            var grid = gridRt.gameObject.AddComponent<GridLayoutGroup>();
            grid.spacing = new Vector2(8, 8);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            int count;
            if (tab == 0)
            {
                grid.cellSize = new Vector2(88, 78); grid.constraintCount = 4;
                count = PhotoDecor.Stickers.Length;
                for (int i = 0; i < count; i++)
                {
                    int k = i;
                    var b = new NeonButton(gridRt, "", Ui.Good, () => AddSticker(k), 18);
                    var img = Ui.Rect("Icon", b.Rt).gameObject.AddComponent<Image>();
                    img.sprite = StickerSprite(i);
                    img.color = Ui.ToColor(PhotoDecor.Colours[PhotoDecor.DefaultColour(i)].colour);
                    img.raycastTarget = false;
                    Ui.Stretch(img.rectTransform, 12, 12, 6, 6);
                    img.preserveAspect = true;
                }
                Ui.Size(gridRt.gameObject.AddComponent<LayoutElement>(), Mathf.Ceil(count / 4f) * 86);
            }
            else
            {
                grid.cellSize = new Vector2(190, 54); grid.constraintCount = 2;
                string[] names = tab == 1 ? Labels() : tab == 2 ? PhotoDecor.Frames : PhotoDecor.Overlays;
                count = names.Length;
                int current = tab == 2 ? Layout.Frame : tab == 3 ? Layout.Overlay : -1;
                for (int i = 0; i < count; i++)
                {
                    int k = i;
                    new NeonButton(gridRt, names[i].ToUpperInvariant(), i == current ? Ui.Gold : Ui.Good, () =>
                    {
                        if (tab == 1) AddLabel(k);
                        else if (tab == 2) SetFrame(k);
                        else SetOverlay(k);
                        BuildPanel();
                    }, 18);
                }
                Ui.Size(gridRt.gameObject.AddComponent<LayoutElement>(), Mathf.Ceil(count / 2f) * 62);
            }
            if (selected != null)
            {
                Ui.Heading(panelContent, selected.Kind == DecorKind.Sticker ? PhotoDecor.Stickers[selected.Index].ToUpperInvariant() : "TEXT", Ui.Gold, 22);
                Ui.Slider(panelContent, "Size", (float)selected.Scale, v => { Layout.Resize(selected, v); Refresh(selected); }, (float)PhotoLayout.MinScale, (float)PhotoLayout.MaxScale, "x");
                Ui.Slider(panelContent, "Turn", (float)selected.Rotation, v => { Layout.Turn(selected, v); Refresh(selected); }, -(float)PhotoLayout.MaxTurn, (float)PhotoLayout.MaxTurn, "°");
                var row = Ui.Row(panelContent, 56, 8);
                Ui.Size(Ui.Button(row.transform, "COLOUR", Ui.Violet, () => { Layout.Recolour(selected, selected.Colour + 1); Refresh(selected); }, 18, 52).Rt, -1, -1, 1);
                Ui.Size(Ui.Button(row.transform, "REMOVE", Ui.Danger, () => { Remove(selected); BuildPanel(); }, 18, 52).Rt, -1, -1, 1);
            }
            Ui.Button(panelContent, "CLEAR ALL", Ui.Dim, () => { ClearAll(); BuildPanel(); }, 18, 52);
            info.text = Layout.Items.Count == 0 ? "Tap one to add it, then drag it into place." : $"{Layout.Items.Count}/{PhotoLayout.MaxItems} on the photo. Drag to move; tap to pick.";
        }

        string[] Labels()
        {
            var a = new string[PhotoDecor.Labels.Length];
            var s = game.Social;
            for (int i = 0; i < a.Length; i++) a[i] = PhotoDecor.LabelText(i, game.Session.Progress.Profile?.Name, s.HasDog ? s.DogName : null);
            return a;
        }

        // MARK: Editing (public for the smoke test)

        public DecorItem AddSticker(int index) => AddItem(DecorKind.Sticker, index);
        public DecorItem AddLabel(int index) => AddItem(DecorKind.Label, index);

        DecorItem AddItem(DecorKind kind, int index)
        {
            var item = Layout.Add(kind, index);
            if (item == null) { info.text = "That's the most a photo can hold."; return null; }
            game.Social.StickersPlaced++;
            views.Add(MakeView(item));
            Select(item);
            if (panelOpen) BuildPanel();
            Ui.Clicked?.Invoke();
            return item;
        }

        public void Move(DecorItem item, double x, double y)
        {
            Layout.Move(item, x, y);
            Refresh(item);
        }

        public void SetFrame(int f) { Layout.SetFrame(f); RebuildFrame(); }
        public void SetOverlay(int o) { Layout.SetOverlay(o); RebuildFrame(); }

        void Remove(DecorItem item)
        {
            if (item == null) return;
            for (int i = 0; i < views.Count; i++)
            {
                if (!ReferenceEquals(views[i].Item, item)) continue;
                HumanLibrary.Kill(views[i].Visual.gameObject);
                HumanLibrary.Kill(views[i].Handle.gameObject);
                views.RemoveAt(i);
                break;
            }
            Layout.Remove(item);
            if (ReferenceEquals(selected, item)) selected = null;
        }

        public void ClearAll()
        {
            while (views.Count > 0) Remove(views[views.Count - 1].Item);
            Layout.Clear();
            RebuildFrame();
            selected = null;
        }

        void Select(DecorItem item)
        {
            selected = item;
            foreach (var v in views) v.Ring.enabled = ReferenceEquals(v.Item, item);
        }

        /// <summary>After a capture: a decorated photo counts for the scrapbook trophy and the challenge.</summary>
        public void Captured()
        {
            if (shown && Layout.IsDecorated) game.Social.DecoratedPhotos++;
        }

        // MARK: Views

        View MakeView(DecorItem item)
        {
            var v = new View { Item = item };
            v.Visual = Ui.Rect("Decor", itemsRoot);
            if (item.Kind == DecorKind.Sticker)
            {
                var img = v.Visual.gameObject.AddComponent<Image>();
                img.sprite = StickerSprite(item.Index);
                img.raycastTarget = false;
                v.Graphic = img;
                v.Visual.sizeDelta = new Vector2(120, 120);
            }
            else
            {
                var s = game.Social;
                var t = Ui.Label(v.Visual, PhotoDecor.LabelText(item.Index, game.Session.Progress.Profile?.Name, s.HasDog ? s.DogName : null), 54, Color.white, TextAnchor.MiddleCenter);
                Ui.Stretch(t.rectTransform);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.raycastTarget = false;
                var o = t.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0, 0, 0, 0.85f);
                o.effectDistance = new Vector2(3, -3);
                var sh = t.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.5f);
                sh.effectDistance = new Vector2(5, -6);
                v.Graphic = t;
                v.Visual.sizeDelta = new Vector2(560, 90);
            }
            v.Handle = Ui.Rect("Handle", handlesRoot);
            var hit = v.Handle.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var ring = Ui.Rect("Ring", v.Handle).gameObject.AddComponent<Image>();
            ring.sprite = Ui.Ring;
            ring.type = Image.Type.Sliced;
            ring.color = new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.8f);
            ring.raycastTarget = false;
            Ui.Stretch(ring.rectTransform, -6, -6, -6, -6);
            v.Ring = ring;
            var drag = v.Handle.gameObject.AddComponent<DecorHandle>();
            var item0 = item;
            drag.Pressed += () => { Select(item0); if (panelOpen) BuildPanel(); };
            drag.Dragged += screen => Move(item0, screen.x / Mathf.Max(1, Screen.width), screen.y / Mathf.Max(1, Screen.height));
            Refresh(item);
            return v;
        }

        void Refresh(DecorItem item)
        {
            foreach (var v in views)
            {
                if (!ReferenceEquals(v.Item, item)) continue;
                var at = new Vector2((float)item.X, (float)item.Y);
                var rot = Quaternion.Euler(0, 0, (float)item.Rotation);
                var scale = Vector3.one * (float)item.Scale;
                v.Visual.anchorMin = v.Visual.anchorMax = at;
                v.Visual.anchoredPosition = Vector2.zero;
                v.Visual.localRotation = rot;
                v.Visual.localScale = scale;
                v.Graphic.color = Ui.ToColor(PhotoDecor.Colours[item.Colour].colour);
                v.Handle.anchorMin = v.Handle.anchorMax = at;
                v.Handle.anchoredPosition = Vector2.zero;
                v.Handle.sizeDelta = v.Visual.sizeDelta;
                v.Handle.localRotation = rot;
                v.Handle.localScale = scale;
                return;
            }
        }

        /// <summary>Where an item's visual is drawn on screen, 0...1 (the smoke test samples the capture there).</summary>
        public Vector2 ScreenSpot(DecorItem item) => new Vector2((float)item.X, (float)item.Y);

        // MARK: Frames and filters (built from plain shapes)

        void RebuildFrame()
        {
            if (builtFrame == Layout.Frame && builtOverlay == Layout.Overlay) return;
            builtFrame = Layout.Frame;
            builtOverlay = Layout.Overlay;
            Ui.Clear(frameRoot);
            Ui.Clear(overlayRoot);
            switch (Layout.Overlay)
            {
                case 1: Tex(overlayRoot, Vignette(false), new Color(0, 0, 0, 0.85f)); break;
                case 2:
                {
                    var raw = Ui.Rect("Scanlines", overlayRoot).gameObject.AddComponent<RawImage>();
                    Ui.Stretch(raw.rectTransform);
                    raw.texture = Scanlines();
                    raw.uvRect = new UnityEngine.Rect(0, 0, 1, 740f / 3f);
                    raw.raycastTarget = false;
                    break;
                }
                case 3: Fill(overlayRoot, new Color(1f, 0.55f, 0.22f, 0.16f)); Tex(overlayRoot, Vignette(false), new Color(0.45f, 0.15f, 0f, 0.35f)); break;
                case 4: Fill(overlayRoot, new Color(0.2f, 0.35f, 1f, 0.18f)); Tex(overlayRoot, Vignette(false), new Color(0f, 0.02f, 0.12f, 0.6f)); break;
                case 5: Fill(overlayRoot, new Color(1f, 0.6f, 0.85f, 0.08f)); Tex(overlayRoot, Vignette(false), new Color(1f, 0.95f, 1f, 0.55f)); break;
            }
            const float W = 1600, H = 740;
            switch (Layout.Frame)
            {
                case 1:   // neon rim
                    Border(frameRoot, 12, Ui.Magenta);
                    Border(frameRoot, 4, Ui.Teal, 22);
                    break;
                case 2:   // snapshot
                {
                    var white = new Color(0.97f, 0.96f, 0.93f);
                    Bar(frameRoot, 0, 1, 1, 1, 0, -26, white);
                    Bar(frameRoot, 0, 0, 0, 1, 26, 0, white);
                    Bar(frameRoot, 1, 0, 1, 1, -26, 0, white);
                    Bar(frameRoot, 0, 0, 1, 0, 0, 92, white);
                    var t = Ui.Label(frameRoot, "PORT AURORA  ·  " + DateTime.Now.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant(), 28, new Color(0.25f, 0.22f, 0.3f), TextAnchor.MiddleRight);
                    Ui.Place(t.rectTransform, new Vector2(1, 0), new Vector2(-50, 46), new Vector2(900, 50));
                    t.rectTransform.pivot = new Vector2(1, 0.5f);
                    break;
                }
                case 3:   // film strip
                {
                    var black = new Color(0.04f, 0.04f, 0.05f);
                    Bar(frameRoot, 0, 1, 1, 1, 0, -64, black);
                    Bar(frameRoot, 0, 0, 1, 0, 0, 64, black);
                    var hole = new Color(0.92f, 0.9f, 0.85f);
                    for (int i = 0; i < 40; i++)
                    {
                        float x = 0.0125f + i * 0.025f;
                        Hole(frameRoot, new Vector2(x, 1), new Vector2(0, -32), hole);
                        Hole(frameRoot, new Vector2(x, 0), new Vector2(0, 32), hole);
                    }
                    break;
                }
                case 4:   // postcard
                {
                    var cream = new Color(0.96f, 0.92f, 0.82f);
                    Border(frameRoot, 30, cream);
                    var stamp = Ui.Panel(frameRoot, "Stamp", new Color(0.95f, 0.4f, 0.3f), Color.white, false);
                    Ui.Place(stamp.rectTransform, new Vector2(1, 1), new Vector2(-60, -60), new Vector2(110, 130));
                    stamp.rectTransform.pivot = new Vector2(1, 1);
                    var sun = Ui.Rect("Sun", stamp.rectTransform).gameObject.AddComponent<Image>();
                    sun.sprite = StickerSprite(6); sun.color = Ui.Gold; sun.raycastTarget = false;
                    Ui.Stretch(sun.rectTransform, 14, 14, 18, 18);
                    var t = Ui.Label(frameRoot, "GREETINGS FROM PORT AURORA", 50, Color.white, TextAnchor.MiddleLeft);
                    Ui.Place(t.rectTransform, new Vector2(0, 0), new Vector2(60, 90), new Vector2(1100, 80));
                    t.rectTransform.pivot = new Vector2(0, 0.5f);
                    var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.9f, 0.25f, 0.5f); o.effectDistance = new Vector2(4, -4);
                    break;
                }
                case 5:   // arcade
                {
                    var gold = Ui.Gold;
                    for (int c = 0; c < 4; c++)
                    {
                        var corner = new Vector2(c % 2, c / 2);
                        var sx = c % 2 == 0 ? 1 : -1; var sy = c / 2 == 0 ? 1 : -1;
                        var h = Ui.Rect("CornerH", frameRoot).gameObject.AddComponent<Image>();
                        h.color = gold; h.raycastTarget = false;
                        h.rectTransform.anchorMin = h.rectTransform.anchorMax = corner; h.rectTransform.pivot = corner;
                        h.rectTransform.sizeDelta = new Vector2(140, 14); h.rectTransform.anchoredPosition = new Vector2(sx * 24, sy * 24);
                        var v = Ui.Rect("CornerV", frameRoot).gameObject.AddComponent<Image>();
                        v.color = gold; v.raycastTarget = false;
                        v.rectTransform.anchorMin = v.rectTransform.anchorMax = corner; v.rectTransform.pivot = corner;
                        v.rectTransform.sizeDelta = new Vector2(14, 140); v.rectTransform.anchoredPosition = new Vector2(sx * 24, sy * 24);
                    }
                    var score = Ui.Label(frameRoot, "1UP  " + Math.Min(999999, game.Session.Progress.Credits).ToString("000000") + "      HI-SCORE  NEON", 30, Ui.Teal, TextAnchor.MiddleCenter);
                    Ui.Place(score.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(1000, 44));
                    var press = Ui.Label(frameRoot, "INSERT COIN", 28, Ui.Magenta, TextAnchor.MiddleCenter);
                    Ui.Place(press.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(600, 40));
                    break;
                }
            }
        }

        static void Fill(RectTransform parent, Color c)
        {
            var img = Ui.Rect("Tint", parent).gameObject.AddComponent<Image>();
            Ui.Stretch(img.rectTransform);
            img.color = c;
            img.raycastTarget = false;
        }

        static void Tex(RectTransform parent, Texture2D tex, Color c)
        {
            var raw = Ui.Rect("Vignette", parent).gameObject.AddComponent<RawImage>();
            Ui.Stretch(raw.rectTransform);
            raw.texture = tex;
            raw.color = c;
            raw.raycastTarget = false;
        }

        static void Bar(RectTransform parent, float minX, float minY, float maxX, float maxY, float w, float h, Color c)
        {
            var img = Ui.Rect("Bar", parent).gameObject.AddComponent<Image>();
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(minX, minY); rt.anchorMax = new Vector2(maxX, maxY);
            rt.pivot = new Vector2(minX == maxX ? minX : 0.5f, minY == maxY ? minY : 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(minX == maxX ? Mathf.Abs(w) : 0, minY == maxY ? Mathf.Abs(h) : 0);
            img.color = c;
            img.raycastTarget = false;
        }

        static void Border(RectTransform parent, float thick, Color c, float inset = 0)
        {
            var holder = Ui.Rect("Border", parent);
            Ui.Stretch(holder, inset, inset, inset, inset);
            Bar(holder, 0, 1, 1, 1, 0, thick, c);
            Bar(holder, 0, 0, 1, 0, 0, thick, c);
            Bar(holder, 0, 0, 0, 1, thick, 0, c);
            Bar(holder, 1, 0, 1, 1, thick, 0, c);
        }

        static void Hole(RectTransform parent, Vector2 anchor, Vector2 pos, Color c)
        {
            var img = Ui.Rect("Hole", parent).gameObject.AddComponent<Image>();
            img.sprite = Ui.Rounded;
            img.type = Image.Type.Sliced;
            img.color = c;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = new Vector2(22, 30);
            rt.anchoredPosition = pos;
        }

        static Texture2D vignette, scan;

        static Texture2D Vignette(bool unused)
        {
            if (vignette != null) return vignette;
            const int N = 64;
            vignette = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "photo.vignette", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1;
                    float d = Mathf.Sqrt(u * u * 0.8f + v * v);
                    float a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 1.35f, d));
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            vignette.SetPixels32(px);
            vignette.Apply(false, true);
            return vignette;
        }

        static Texture2D Scanlines()
        {
            if (scan != null) return scan;
            scan = new Texture2D(1, 4, TextureFormat.RGBA32, false) { name = "photo.scan", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            scan.SetPixels32(new[] { new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 70), new Color32(0, 0, 0, 70) });
            scan.Apply(false, true);
            return scan;
        }

        // MARK: Sticker art (drawn once from shapes; white fill tinted by the colour, a dark outline)

        static readonly Sprite[] stickers = new Sprite[PhotoDecor.Stickers.Length];

        public static Sprite StickerSprite(int index)
        {
            index = Mathf.Clamp(index, 0, stickers.Length - 1);
            if (stickers[index] != null) return stickers[index];
            const int N = 96;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "sticker." + PhotoDecor.Stickers[index], wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color32[N * N];
            Func<float, float, bool> shape = Shape(index);
            const float outline = 0.075f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int fill = 0, edge = 0;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                        {
                            float u = ((x + (sx + 0.5f) / 2) / N) * 2.3f - 1.15f, v = ((y + (sy + 0.5f) / 2) / N) * 2.3f - 1.15f;
                            if (shape(u, v)) { fill++; continue; }
                            for (int k = 0; k < 8; k++)
                            {
                                float a = k * Mathf.PI / 4;
                                if (shape(u + Mathf.Cos(a) * outline, v + Mathf.Sin(a) * outline)) { edge++; break; }
                            }
                        }
                    float f = fill / 4f, e = edge / 4f;
                    byte c = (byte)(255 * (f / Mathf.Max(1e-3f, f + e)));
                    px[y * N + x] = new Color32(c, c, c, (byte)(255 * Mathf.Clamp01(f + e)));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            stickers[index] = Sprite.Create(t, new UnityEngine.Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100);
            return stickers[index];
        }

        static bool InPoly(float x, float y, float[] p)
        {
            bool inside = false;
            for (int i = 0, j = p.Length - 2; i < p.Length; j = i, i += 2)
                if ((p[i + 1] > y) != (p[j + 1] > y) && x < (p[j] - p[i]) * (y - p[i + 1]) / (p[j + 1] - p[i + 1]) + p[i]) inside = !inside;
            return inside;
        }

        static bool Disc(float x, float y, float cx, float cy, float r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;

        static float[] starPts, boltPts, crownPts;

        static Func<float, float, bool> Shape(int i)
        {
            switch (i)
            {
                case 0:   // star
                    if (starPts == null)
                    {
                        starPts = new float[20];
                        for (int k = 0; k < 10; k++)
                        {
                            float a = Mathf.PI / 2 + k * Mathf.PI / 5, r = k % 2 == 0 ? 0.95f : 0.4f;
                            starPts[k * 2] = Mathf.Cos(a) * r; starPts[k * 2 + 1] = Mathf.Sin(a) * r - 0.05f;
                        }
                    }
                    return (x, y) => InPoly(x, y, starPts);
                case 1:   // heart
                    return (x, y) => { float X = x * 1.15f, Y = (y + 0.1f) * 1.15f; float q = X * X + Y * Y - 1; return q * q * q - X * X * Y * Y * Y <= 0; };
                case 2:   // bolt
                    boltPts ??= new[] { 0.2f, 0.95f, -0.55f, -0.05f, -0.05f, -0.05f, -0.25f, -0.95f, 0.55f, 0.15f, 0.05f, 0.15f };
                    return (x, y) => InPoly(x, y, boltPts);
                case 3:   // flame
                    return (x, y) =>
                    {
                        if (Disc(x, y, 0, -0.38f, 0.52f)) return true;
                        float top = 0.95f, w = 0.52f * Mathf.Clamp01((top - y) / (top + 0.38f));
                        return y > -0.38f && y < top && Mathf.Abs(x - 0.12f * Mathf.Sin(y * 5f)) < w;
                    };
                case 4:   // sparkle
                    return (x, y) => Mathf.Sqrt(Mathf.Abs(x)) + Mathf.Sqrt(Mathf.Abs(y)) <= 0.98f;
                case 5:   // wave
                    return (x, y) => Mathf.Abs(x) < 0.95f && y > -0.6f && y < 0.15f + 0.3f * Mathf.Sin(x * 3.2f + 1f) && !(Disc(x, y, 0.35f, 0.3f, 0.32f) && y < 0.45f && x > 0.2f);
                case 6:   // sun
                    return (x, y) =>
                    {
                        float r = Mathf.Sqrt(x * x + y * y);
                        if (r <= 0.48f) return true;
                        float a = Mathf.Atan2(y, x), m = Mathf.Repeat(a / (Mathf.PI / 4), 1f);
                        return r < 0.95f && r > 0.56f && Mathf.Abs(m - 0.5f) < 0.18f * (0.95f - r) / 0.39f + 0.03f;
                    };
                case 7:   // paw
                    return (x, y) => Disc(x * 0.9f, y, 0, -0.35f, 0.42f) || Disc(x, y, -0.55f, 0.15f, 0.2f) || Disc(x, y, -0.2f, 0.5f, 0.21f) || Disc(x, y, 0.2f, 0.5f, 0.21f) || Disc(x, y, 0.55f, 0.15f, 0.2f);
                case 8:   // crown
                    crownPts ??= new[] { -0.85f, -0.55f, 0.85f, -0.55f, 0.95f, 0.6f, 0.45f, 0.05f, 0f, 0.8f, -0.45f, 0.05f, -0.95f, 0.6f };
                    return (x, y) => InPoly(x, y, crownPts) || Disc(x, y, 0, 0.85f, 0.12f) || Disc(x, y, -0.95f, 0.65f, 0.11f) || Disc(x, y, 0.95f, 0.65f, 0.11f);
                case 9:   // note
                    return (x, y) => Disc(x * 0.8f, y, -0.45f, -0.55f, 0.25f) || Disc(x * 0.8f, y, 0.35f, -0.4f, 0.25f)
                                     || (x > -0.25f && x < -0.13f && y > -0.55f && y < 0.75f) || (x > 0.55f && x < 0.67f && y > -0.4f && y < 0.9f)
                                     || (x > -0.25f && x < 0.67f && y > 0.75f - (x + 0.25f) * 0.16f && y < 0.95f - (x + 0.25f) * 0.16f);
                case 10:  // palm
                    return (x, y) =>
                    {
                        float tx = 0.15f * Mathf.Sin((y + 1) * 1.6f);
                        if (y < 0.35f && y > -0.95f && Mathf.Abs(x - tx) < 0.1f + (0.35f - y) * 0.03f) return true;
                        for (int k = 0; k < 5; k++)
                        {
                            float a = Mathf.PI * (0.1f + k * 0.2f);
                            float cx = Mathf.Cos(a) * 0.5f, cy = 0.45f + Mathf.Sin(a) * 0.32f;
                            float dx = x - cx, dy = y - cy, ca = Mathf.Cos(-a), sa = Mathf.Sin(-a);
                            float rx = dx * ca - dy * sa, ry = dx * sa + dy * ca;
                            if (rx * rx / 0.25f + ry * ry / 0.012f <= 1) return true;
                        }
                        return false;
                    };
                default:  // smile
                    return (x, y) =>
                    {
                        if (!Disc(x, y, 0, 0, 0.92f)) return false;
                        if (Disc(x, y, -0.32f, 0.25f, 0.13f) || Disc(x, y, 0.32f, 0.25f, 0.13f)) return false;
                        float r = Mathf.Sqrt(x * x + (y - 0.05f) * (y - 0.05f));
                        return !(y < -0.1f && r > 0.45f && r < 0.6f && Mathf.Abs(x) < 0.5f);
                    };
            }
        }
    }

    /// <summary>A sticker's drag handle (on the overlay canvas): a press picks it, a drag moves it (screen pixels).</summary>
    public sealed class DecorHandle : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public event Action Pressed;
        public event Action<Vector2> Dragged;
        public void OnPointerDown(PointerEventData e) => Pressed?.Invoke();
        public void OnDrag(PointerEventData e) => Dragged?.Invoke(e.position);
    }
}
