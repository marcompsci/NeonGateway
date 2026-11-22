using System;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// The title: a neon "NEON GETAWAY" sign over the live city (the camera circles slowly), "TAP TO START",
    /// then Continue / New Game / Save slots / Settings. New Game over an existing save asks first. Round 6: SAVE SLOTS
    /// opens the slot picker (three local games).
    /// </summary>
    public sealed class TitleScreen
    {
        public readonly Fader Fader;
        public event Action Continue, NewGame, Settings, Slots;
        readonly Text neon, getaway, neonGlow, getawayGlow, tap, sub;
        readonly RectTransform menu, confirm;
        readonly NeonButton continueButton;
        float t, flicker, nextFlicker = 2.5f;
        bool menuShown;
        public bool MenuShown => menuShown;

        public TitleScreen(RectTransform parent)
        {
            var root = Ui.Rect("Title", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, Vector2.zero);
            // Darken the bottom so the buttons read over the street.
            var shade = Ui.Rect("Shade", root);
            Ui.Stretch(shade, -300, -300, 380, -300);
            var si = shade.gameObject.AddComponent<Image>();
            si.sprite = Ui.Glow; si.type = Image.Type.Sliced; si.color = new Color(0.02f, 0, 0.05f, 0.8f); si.raycastTarget = false;

            neonGlow = Logo(root, "NEON", 150, Ui.Magenta, new Vector2(0, -70), true);
            neon = Logo(root, "NEON", 150, new Color(1f, 0.82f, 0.95f), new Vector2(0, -70), false);
            getawayGlow = Logo(root, "GETAWAY", 112, Ui.Teal, new Vector2(0, -210), true);
            getaway = Logo(root, "GETAWAY", 112, new Color(0.85f, 1f, 1f), new Vector2(0, -210), false);
            sub = Ui.Label(root, "P O R T   A U R O R A", 30, Ui.Sunset, TextAnchor.UpperCenter);
            Ui.Place(sub.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -350), new Vector2(900, 44));

            tap = Ui.Label(root, "TAP TO START", 40, Ui.Cream, TextAnchor.MiddleCenter);
            Ui.Place(tap.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 110), new Vector2(800, 60));
            var foot = Ui.Label(root, "Offline · No ads · No accounts", 20, Ui.Dim, TextAnchor.LowerCenter, false);
            Ui.Place(foot.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(800, 30));

            // Tap anywhere (before the menu is up).
            var catcher = Ui.Rect("Tap", root);
            Ui.Stretch(catcher);
            catcher.SetSiblingIndex(1);
            var ci = catcher.gameObject.AddComponent<Image>();
            ci.color = new Color(0, 0, 0, 0.001f);
            var cb = catcher.gameObject.AddComponent<Button>();
            cb.transition = Selectable.Transition.None;
            cb.onClick.AddListener(() =>
            {
                if (menuShown) return;
                Ui.Clicked?.Invoke();
                // The very first launch goes straight to making a character.
                if (!hasSave) NewGame?.Invoke();
                else ShowMenu();
            });

            menu = Ui.Rect("Menu", root);
            Ui.Place(menu, new Vector2(0.5f, 0), new Vector2(0, 50), new Vector2(640, 300));
            Ui.Column(menu, 16);
            continueButton = Ui.Button(menu, "CONTINUE", Ui.Teal, () => Continue?.Invoke(), 34, 84);
            var pair = Ui.Row(menu, 84, 16);
            Ui.Size(Ui.Button(pair.transform, "NEW GAME", Ui.Magenta, AskNewGame, 30, 84).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(pair.transform, "SAVE SLOTS", Ui.Violet, () => Slots?.Invoke(), 30, 84).Rt, -1, -1, 1);
            Ui.Button(menu, "SETTINGS", Ui.Sunset, () => Settings?.Invoke(), 30, 76);
            menu.gameObject.SetActive(false);

            confirm = Ui.Rect("Confirm", root);
            Ui.Stretch(confirm);
            Ui.Dimmer(confirm, 0.7f);
            var box = Ui.Panel(confirm, "Box", Ui.Ink, Ui.Magenta);
            Ui.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 380));
            var q = Ui.Label(box.rectTransform, "Start a new game?", 44, Ui.Magenta, TextAnchor.UpperCenter);
            Ui.Stretch(q.rectTransform, 30, 30, 30, 280);
            var d = Ui.Label(box.rectTransform, "Your Neon Getaway progress on this phone starts over: cash, cars, jobs and businesses. (The old iPhone app's save is never changed.)", 26, Ui.Dim, TextAnchor.UpperCenter, false);
            Ui.Stretch(d.rectTransform, 50, 50, 100, 140);
            var yes = Ui.Button(box.rectTransform, "START OVER", Ui.Magenta, () => { confirm.gameObject.SetActive(false); NewGame?.Invoke(); }, 30);
            Ui.Place(yes.Rt, new Vector2(0, 0), new Vector2(50, 36), new Vector2(360, 80));
            var no = Ui.Button(box.rectTransform, "KEEP PLAYING", Ui.Teal, () => confirm.gameObject.SetActive(false), 30);
            Ui.Place(no.Rt, new Vector2(1, 0), new Vector2(-50, 36), new Vector2(360, 80));
            confirm.gameObject.SetActive(false);
        }

        static Text Logo(RectTransform root, string text, int size, Color c, Vector2 pos, bool glow)
        {
            var t = Ui.Label(root, text, size, c, TextAnchor.UpperCenter);
            Ui.Place(t.rectTransform, new Vector2(0.5f, 1), pos, new Vector2(1400, size + 40));
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (glow)
            {
                // Stacked outlines make a soft halo around the letters.
                foreach (float d in new[] { 3f, 7f, 12f })
                {
                    var o = t.gameObject.AddComponent<Outline>();
                    o.effectColor = new Color(c.r, c.g, c.b, 0.28f);
                    o.effectDistance = new Vector2(d, d);
                }
            }
            else t.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.5f);
            return t;
        }

        public void Open(bool hasSave)
        {
            continueButton.Enabled = hasSave;
            continueButton.SetLabel(hasSave ? "CONTINUE" : "CONTINUE (no save yet)");   // SetLabel translates (round 8)
            menuShown = false;
            menu.gameObject.SetActive(false);
            confirm.gameObject.SetActive(false);
            tap.gameObject.SetActive(true);
            this.hasSave = hasSave;
            Fader.Show(true);
        }

        bool hasSave;

        public void ShowMenu()
        {
            menuShown = true;
            tap.gameObject.SetActive(false);
            menu.gameObject.SetActive(true);
        }

        void AskNewGame()
        {
            if (hasSave) confirm.gameObject.SetActive(true);
            else NewGame?.Invoke();
        }

        public void Close() => Fader.Show(false);

        public void Tick(float dt)
        {
            Fader.Tick(dt);
            if (!Fader.Visible) return;
            t += dt;
            // Neon sign: a steady buzz with the odd flicker on "NEON".
            nextFlicker -= dt;
            if (nextFlicker <= 0) { flicker = 0.35f; nextFlicker = 2f + Mathf.Repeat(t * 7.31f, 4f); }
            flicker = Mathf.Max(0, flicker - dt);
            bool off = flicker > 0 && (Mathf.Repeat(flicker * 40f, 2f) < 1f);
            float hum = 0.85f + 0.15f * Mathf.Sin(t * 2.2f);
            neonGlow.color = new Color(Ui.Magenta.r, Ui.Magenta.g, Ui.Magenta.b, off ? 0.1f : hum);
            neon.color = new Color(1f, 0.82f, 0.95f, off ? 0.35f : 1f);
            getawayGlow.color = new Color(Ui.Teal.r, Ui.Teal.g, Ui.Teal.b, 0.75f + 0.25f * Mathf.Sin(t * 1.7f + 1));
            getaway.rectTransform.localScale = getawayGlow.rectTransform.localScale = Vector3.one * (1f + 0.01f * Mathf.Sin(t * 1.3f));
            if (!menuShown) tap.color = new Color(Ui.Cream.r, Ui.Cream.g, Ui.Cream.b, 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(t * 2.4f)));
            sub.color = new Color(Ui.Sunset.r, Ui.Sunset.g, Ui.Sunset.b, Mathf.Clamp01(t * 0.8f));
        }

        public void ScriptContinue() => Continue?.Invoke();
        public void ScriptSlots() => Slots?.Invoke();
        public void ScriptNewGame() => NewGame?.Invoke();
    }
}
