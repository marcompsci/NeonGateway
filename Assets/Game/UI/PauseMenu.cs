using System;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Paused: Resume, Settings, Restart at the Safehouse, Quit to title. The street and its sound stop.</summary>
    public sealed class PauseMenu
    {
        public readonly Fader Fader;
        public event Action Resume, Settings, Restart, Quit;
        readonly UnityEngine.UI.Text detail;

        public PauseMenu(RectTransform parent)
        {
            var root = Ui.Rect("Pause", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -30));
            Ui.Dimmer(root, 0.65f);
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Magenta);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 620));
            var title = Ui.Label(panel.rectTransform, "PAUSED", 60, Ui.Magenta, TextAnchor.UpperCenter);
            Ui.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(560, 76));
            detail = Ui.Label(panel.rectTransform, "", 24, Ui.Dim, TextAnchor.UpperCenter, false);
            Ui.Place(detail.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -104), new Vector2(560, 40));
            var col = Ui.Rect("Buttons", panel.rectTransform);
            Ui.Stretch(col, 60, 60, 160, 40);
            Ui.Column(col, 18);
            Ui.Button(col, "RESUME", Ui.Teal, () => Resume?.Invoke(), 34, 86);
            Ui.Button(col, "SETTINGS", Ui.Sunset, () => Settings?.Invoke(), 30, 78);
            Ui.Button(col, "RESTART AT SAFEHOUSE", Ui.Violet, () => Restart?.Invoke(), 28, 78);
            Ui.Button(col, "QUIT TO TITLE", Ui.Magenta, () => Quit?.Invoke(), 28, 78);
        }

        public void Open(string where)
        {
            detail.text = where;
            Fader.Show(true);
        }

        public void Close() => Fader.Show(false);
        public bool IsOpen => Fader.Shown;
        public void Tick(float dt) => Fader.Tick(dt);
    }
}
