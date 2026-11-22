using System;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Paused: Resume, Instant replay and Photo mode, Settings and Help, Restart at the nearest home, Quit to title.
    /// The street and its sound stop.</summary>
    public sealed class PauseMenu
    {
        public readonly Fader Fader;
        public event Action Resume, Settings, Restart, Quit, Photo;
        /// <summary>Round 6: the instant replay and the Help hub.</summary>
        public event Action Replay, Help;
        readonly UnityEngine.UI.Text detail;

        public PauseMenu(RectTransform parent)
        {
            var root = Ui.Rect("Pause", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -30));
            Ui.Dimmer(root, 0.65f);
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Magenta);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 660));
            var title = Ui.Label(panel.rectTransform, "PAUSED", 60, Ui.Magenta, TextAnchor.UpperCenter);
            Ui.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(560, 76));
            detail = Ui.Label(panel.rectTransform, "", 24, Ui.Dim, TextAnchor.UpperCenter, false);
            Ui.Place(detail.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -104), new Vector2(560, 40));
            var col = Ui.Rect("Buttons", panel.rectTransform);
            Ui.Stretch(col, 60, 60, 150, 30);
            Ui.Column(col, 14);
            Ui.Button(col, "RESUME", Ui.Teal, () => Resume?.Invoke(), 34, 80);
            var media = Ui.Row(col, 70, 14);
            Ui.Size(Ui.Button(media.transform, "INSTANT REPLAY", Ui.Magenta, () => Replay?.Invoke(), 24, 70).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(media.transform, "PHOTO MODE", Ui.Gold, () => Photo?.Invoke(), 24, 70).Rt, -1, -1, 1);
            var more = Ui.Row(col, 70, 14);
            Ui.Size(Ui.Button(more.transform, "SETTINGS", Ui.Sunset, () => Settings?.Invoke(), 26, 70).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(more.transform, "HELP", new Color(1f, 0.95f, 0.6f), () => Help?.Invoke(), 26, 70).Rt, -1, -1, 1);
            Ui.Button(col, "RESTART AT NEAREST HOME", Ui.Violet, () => Restart?.Invoke(), 26, 70);
            Ui.Button(col, "QUIT TO TITLE", Ui.Magenta, () => Quit?.Invoke(), 26, 70);
        }

        public void Open(string where)
        {
            // Round 8: "rep level" in the player's language (the line is built by the game in English).
            detail.text = Loc.Code == Loc.English || where == null ? where : where.Replace("rep level", Loc.T("rep level"));
            Fader.Show(true);
        }

        public void Close() => Fader.Show(false);
        public bool IsOpen => Fader.Shown;
        public void Tick(float dt) => Fader.Tick(dt);

        public void ScriptReplay() => Replay?.Invoke();
        public void ScriptHelp() => Help?.Invoke();
    }
}
