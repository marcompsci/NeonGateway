using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 7: the boot screen. Shown on the very first frame (before the city exists) with its own clearing camera,
    /// so launch goes from the launch storyboard's colour straight to this - never a black frame. A neon NEON GETAWAY
    /// mark, a progress bar the boot steps feed (it glides toward each step's value instead of jumping), what is being
    /// built, and a rotating gameplay tip. When the boot is done it fades over the title/street and removes itself.
    /// Nothing here runs per frame after that.
    /// </summary>
    public sealed class LoadingScreen
    {
        /// <summary>The background (also the launch screen / splash colour set by NGBuild.Setup).</summary>
        public static readonly Color Background = new Color(0.035f, 0.024f, 0.075f, 1f);

        public static readonly string[] Tips =
        {
            "Hold the drift trigger through a corner and steer into the slide to keep it going.",
            "Pause and pick INSTANT REPLAY to watch the last twelve seconds from the chase cam, trackside or the helicopter.",
            "The replay has slow motion and a photo mode: line up the shot, then save it to the phone's Gallery.",
            "Walk up to a place and its prompt appears: go inside your home, grab food, work out, shoot hoops or fish.",
            "Sell your catch at " + Fishing.ShopName + " down by the water.",
            "Car meets run late at night: roll into a meet bay in a car you own and show it off.",
            "New clothes at " + Wardrobe.StoreName + ", a fresh cut at " + Barber.ShopName + ".",
            "Change the station on Aurora FM from the radio button while you drive.",
            "Your phone holds the map, jobs, your garage and the Gallery.",
            "Three save slots: start a second life in Port Aurora without losing the first.",
            "A controller works too: the shoulder button uses the place prompt on screen.",
            "Buildings muffle the street, and tunnels, garages and the bridge echo.",
        };

        GameObject root;
        readonly GameObject cameraGo;
        readonly CanvasGroup group;
        readonly Image fill;
        readonly Text status, tip, percent;
        float target, shown, tipClock, fade = -1f;
        int tipIndex;

        public bool Visible => root != null;
        /// <summary>The bar's value right now (0..1, smoothed).</summary>
        public float Shown => shown;
        public string Tip => tip != null ? tip.text : "";

        public LoadingScreen(Transform parent)
        {
            // A camera that clears to the background (no city camera exists yet; nothing culled, so it costs a clear).
            cameraGo = new GameObject("LoadingCamera");
            cameraGo.transform.SetParent(parent, false);
            var cam = cameraGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Background;
            cam.cullingMask = 0;
            cam.depth = 100;
            cam.allowHDR = false;
            cam.allowMSAA = false;

            var safe = Ui.Canvas(parent, "Loading", 900, out var canvas);
            root = canvas.gameObject;
            group = root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = true;
            // Full-bleed background (outside the safe area), a soft magenta glow behind the mark.
            var bg = Ui.Rect("Background", root.transform);
            Ui.Stretch(bg);
            bg.SetAsFirstSibling();
            bg.gameObject.AddComponent<Image>().color = Background;
            var glow = Ui.Rect("Glow", safe);
            Ui.Place(glow, new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1300, 420));
            var gi = glow.gameObject.AddComponent<Image>();
            gi.sprite = Ui.Glow; gi.type = Image.Type.Sliced; gi.color = new Color(Ui.Magenta.r, Ui.Magenta.g, Ui.Magenta.b, 0.12f); gi.raycastTarget = false;

            Mark(safe, "NEON", 128, Ui.Magenta, new Color(1f, 0.82f, 0.95f), new Vector2(0, 205));
            Mark(safe, "GETAWAY", 96, Ui.Teal, new Color(0.85f, 1f, 1f), new Vector2(0, 85));
            var sub = Ui.Label(safe, "P O R T   A U R O R A", 26, Ui.Sunset, TextAnchor.MiddleCenter);
            Ui.Place(sub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 5), new Vector2(900, 40));

            // Progress bar.
            var track = Ui.Panel(safe, "Track", new Color(1f, 1f, 1f, 0.08f), Ui.Magenta, false);
            Ui.Place(track.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -105), new Vector2(900, 22));
            var fr = Ui.Rect("Fill", track.rectTransform);
            Ui.Stretch(fr, 4, 4, 4, 4);
            fill = fr.gameObject.AddComponent<Image>();
            fill.sprite = Ui.Rounded; fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal;
            fill.color = Ui.Magenta; fill.fillAmount = 0f; fill.raycastTarget = false;
            status = Ui.Label(safe, "Waking up the city", 24, Ui.Cream, TextAnchor.MiddleLeft, false);
            Ui.Place(status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-450 + 360, -150), new Vector2(720, 36));
            status.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            percent = Ui.Label(safe, "0%", 24, Ui.Gold, TextAnchor.MiddleRight);
            Ui.Place(percent.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(450 - 80, -150), new Vector2(160, 36));
            percent.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            // Tip card at the bottom.
            var card = Ui.Panel(safe, "Tip", Ui.Ink, Ui.Teal, false);
            Ui.Place(card.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(1180, 112));
            var head = Ui.Label(card.rectTransform, "TIP", 22, Ui.Teal, TextAnchor.UpperLeft);
            Ui.Stretch(head.rectTransform, 28, 28, 14, 60);
            tip = Ui.Label(card.rectTransform, "", 26, Ui.Cream, TextAnchor.UpperLeft, false);
            Ui.Stretch(tip.rectTransform, 28, 28, 44, 10);
            tip.horizontalOverflow = HorizontalWrapMode.Wrap;
            tip.verticalOverflow = VerticalWrapMode.Truncate;
            tipIndex = (int)((ulong)System.DateTime.Now.Ticks / 10000000UL % (ulong)Tips.Length);
            tip.text = Tips[tipIndex];
            // The first frame must already show all of this (no layout pass waits for an Update).
            Canvas.ForceUpdateCanvases();
        }

        static void Mark(RectTransform parent, string text, int size, Color glow, Color core, Vector2 pos)
        {
            for (int k = 0; k < 2; k++)
            {
                var t = Ui.Label(parent, text, size, k == 0 ? glow : core, TextAnchor.MiddleCenter);
                Ui.Place(t.rectTransform, new Vector2(0.5f, 0.5f), pos, new Vector2(1400, size + 40));
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.raycastTarget = false;
                if (k == 0)
                    foreach (float d in new[] { 3f, 7f, 12f })
                    {
                        var o = t.gameObject.AddComponent<Outline>();
                        o.effectColor = new Color(glow.r, glow.g, glow.b, 0.28f);
                        o.effectDistance = new Vector2(d, d);
                    }
                else t.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.5f);
            }
        }

        /// <summary>A boot step finished: the bar heads for `progress` (0..1); `what` is the next thing being built.</summary>
        public void Step(float progress, string what)
        {
            target = Mathf.Clamp01(Mathf.Max(target, progress));
            if (what != null && status != null) status.text = Loc.T(what);   // Round 8
        }

        /// <summary>Per frame while visible (real time). Returns false once it has faded out and removed itself.</summary>
        public bool Tick(float dt)
        {
            if (root == null) return false;
            dt = Mathf.Clamp(dt, 0f, 0.25f);
            // Boot frames are long (whole steps), so glide a good part of the way each frame.
            shown = Mathf.MoveTowards(shown, target, Mathf.Max(dt * 1.5f, (target - shown) * 0.6f));
            fill.fillAmount = shown;
            percent.text = Mathf.RoundToInt(shown * 100f) + "%";
            tipClock += dt;
            if (tipClock > 4f) { tipClock = 0f; tipIndex = (tipIndex + 1) % Tips.Length; tip.text = Tips[tipIndex]; }
            if (fade >= 0f)
            {
                fade += dt;
                group.alpha = 1f - Mathf.Clamp01(fade / 0.45f);
                // The city camera is up by now: drop the loading camera so the street shows through the fade.
                Kill(cameraGo);
                if (fade >= 0.45f) { Kill(root); root = null; return false; }
            }
            return true;
        }

        /// <summary>The boot is done: fill the bar and fade out (Tick keeps running until it's gone).</summary>
        public void Finish()
        {
            target = 1f;
            shown = 1f;
            fill.fillAmount = 1f;
            percent.text = "100%";
            status.text = Loc.T("Ready");
            group.blocksRaycasts = false;
            fade = 0f;
        }

        /// <summary>Removes it at once (tests, or a boot that never shows it).</summary>
        public void Destroy()
        {
            Kill(cameraGo);
            Kill(root);
            root = null;
        }

        static void Kill(GameObject g)
        {
            if (g == null) return;
            if (Application.isPlaying) Object.Destroy(g); else Object.DestroyImmediate(g);
        }
    }
}
