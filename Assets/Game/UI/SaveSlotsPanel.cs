using System;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 (phase 28): the title screen's save slots. Three cards (name, play time, credits, last neighbourhood,
    /// when it was saved), each with LOAD (or START NEW on an empty slot), COPY TO another slot and DELETE; copying over
    /// a save and deleting both ask first. Everything is local (the app's own UserDefaults keys
    /// "neon.unity.slot1-3.v1"); the old Swift app's save is never touched.
    /// </summary>
    public sealed class SaveSlotsPanel
    {
        public readonly Fader Fader;
        /// <summary>A slot was loaded (slot, whether it held a save).</summary>
        public event Action<int, bool> Loaded;
        /// <summary>Copy or delete changed the slot in use (the game rebuilds the street).</summary>
        public event Action ActiveChanged;
        public event Action Closed;
        readonly GameSession session;
        readonly RectTransform cards, confirm;
        readonly Text confirmText, status;
        Action confirmed;

        public SaveSlotsPanel(RectTransform parent, GameSession session)
        {
            this.session = session;
            var root = Ui.Rect("SaveSlots", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -40));
            Ui.Dimmer(root, 0.7f);
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Teal);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1280, 660));
            var title = Ui.Label(panel.rectTransform, "SAVE SLOTS", 46, Ui.Teal);
            Ui.Place(title.rectTransform, new Vector2(0, 1), new Vector2(40, -22), new Vector2(600, 60));
            var done = Ui.Button(panel.rectTransform, "BACK", Ui.Teal, Close, 28);
            Ui.Place(done.Rt, new Vector2(1, 1), new Vector2(-30, -20), new Vector2(180, 66));
            status = Ui.Label(panel.rectTransform, "", 22, Ui.Dim, TextAnchor.LowerCenter, false);
            Ui.Stretch(status.rectTransform, 40, 40, 600, 16);
            cards = Ui.Rect("Cards", panel.rectTransform);
            Ui.Stretch(cards, 30, 30, 100, 60);
            var h = cards.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 20; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = true;

            confirm = Ui.Rect("Confirm", root);
            Ui.Stretch(confirm);
            Ui.Dimmer(confirm, 0.7f);
            var box = Ui.Panel(confirm, "Box", Ui.Ink, Ui.Magenta);
            Ui.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 340));
            confirmText = Ui.Label(box.rectTransform, "", 30, Ui.Cream, TextAnchor.UpperCenter, false);
            Ui.Stretch(confirmText.rectTransform, 40, 40, 36, 130);
            var yes = Ui.Button(box.rectTransform, "YES", Ui.Magenta, () => { confirm.gameObject.SetActive(false); var a = confirmed; confirmed = null; a?.Invoke(); }, 30);
            Ui.Place(yes.Rt, new Vector2(0, 0), new Vector2(50, 36), new Vector2(330, 80));
            var no = Ui.Button(box.rectTransform, "NO", Ui.Teal, () => { confirm.gameObject.SetActive(false); confirmed = null; }, 30);
            Ui.Place(no.Rt, new Vector2(1, 0), new Vector2(-50, 36), new Vector2(330, 80));
            confirm.gameObject.SetActive(false);
        }

        public bool IsOpen => Fader.Shown;

        public void Open()
        {
            status.text = "Three games on this phone. Everything is saved on the device only.";
            Build();
            confirm.gameObject.SetActive(false);
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
        }

        public void Close()
        {
            if (!Fader.Shown) return;
            Fader.Show(false);
            Closed?.Invoke();
        }

        public void Tick(float dt) => Fader.Tick(dt);

        void Ask(string question, Action yes)
        {
            confirmText.text = question;
            confirmed = yes;
            confirm.gameObject.SetActive(true);
            confirm.SetAsLastSibling();
        }

        void Build()
        {
            Ui.Clear(cards);
            for (int n = 1; n <= SaveSlots.Count; n++)
            {
                int slot = n;
                var info = session.SlotInfo(slot);
                bool active = session.Ux.ActiveSlot == slot;
                var card = Ui.Panel(cards, "Slot " + slot, Ui.Card, active ? Ui.Gold : info != null ? Ui.Teal : Ui.Dim);
                Ui.Column(card.rectTransform, 8, 20);
                Ui.Heading(card.rectTransform, $"SLOT {slot}" + (active ? "  ·  IN USE" : ""), active ? Ui.Gold : Ui.Cream, 30);
                if (info != null)
                {
                    Ui.Heading(card.rectTransform, info.Name, Ui.Teal, 28);
                    Ui.Fact(card.rectTransform, "Played", SaveSlots.Playtime(info.Playtime), Ui.Cream, 22);
                    Ui.Fact(card.rectTransform, "Cash", Ui.Credits(info.Credits), Ui.Gold, 22);
                    Ui.Fact(card.rectTransform, "Last seen", string.IsNullOrEmpty(info.Area) ? "—" : info.Area, Ui.Cream, 22);
                    Ui.Body(card.rectTransform, "Saved " + info.SavedAt, 19);
                }
                else Ui.Body(card.rectTransform, "Empty slot.", 24, Ui.Dim);
                var spacer = Ui.Rect("Space", card.rectTransform);
                spacer.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
                Ui.Button(card.rectTransform, info != null ? (active ? "CONTINUE" : "LOAD") : "START NEW HERE", Ui.Teal, () => Load(slot), 24, 62);
                if (info != null)
                {
                    var row = Ui.Row(card.rectTransform, 58, 8);
                    for (int t = 1; t <= SaveSlots.Count; t++)
                    {
                        if (t == slot) continue;
                        int to = t;
                        Ui.Size(Ui.Button(row.transform, $"COPY TO {to}", Ui.Violet, () => Copy(slot, to), 18, 54).Rt, -1, -1, 1);
                    }
                    Ui.Button(card.rectTransform, "DELETE", Ui.Danger, () => Delete(slot), 22, 56);
                }
            }
        }

        public void Load(int slot)
        {
            bool had = session.LoadSlot(slot);
            Fader.Show(false);
            Loaded?.Invoke(slot, had);
        }

        public void Copy(int from, int to)
        {
            void Do()
            {
                bool ok = session.CopySlot(from, to);
                status.text = ok ? $"Slot {from} copied to slot {to}." : "Couldn't copy that slot.";
                if (ok && to == session.Ux.ActiveSlot) ActiveChanged?.Invoke();
                Build();
            }
            if (session.SlotInfo(to) != null) Ask($"Copy slot {from} over slot {to}?\nSlot {to}'s game will be replaced.", Do);
            else Do();
        }

        public void Delete(int slot)
        {
            Ask($"Delete slot {slot}?\nThat game can't be brought back.", () =>
            {
                bool active = slot == session.Ux.ActiveSlot;
                bool ok = session.DeleteSlot(slot);
                status.text = ok ? $"Slot {slot} deleted." : "Couldn't delete that slot.";
                if (ok && active) ActiveChanged?.Invoke();
                Build();
            });
        }

        /// <summary>For the smoke test: answer the open question.</summary>
        public void ScriptConfirm(bool yes)
        {
            if (!confirm.gameObject.activeSelf) return;
            confirm.gameObject.SetActive(false);
            var a = confirmed;
            confirmed = null;
            if (yes) a?.Invoke();
        }

        public bool Asking => confirm.gameObject.activeSelf;
    }
}
