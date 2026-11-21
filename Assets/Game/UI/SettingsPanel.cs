using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Settings: volumes, haptics, camera, graphics, units and hand. Every change is saved at once (own key,
    /// "neon.unity.settings.v1") and applied live through GameSession.SettingsChanged.
    /// </summary>
    public sealed class SettingsPanel
    {
        public readonly Fader Fader;
        public event Action Closed;
        readonly GameSession session;
        NeonSlider master, music, sfx, sensitivity;
        NeonSwitch haptics, invert, radio;
        Segmented graphics, fps, units, hand;

        public SettingsPanel(RectTransform parent, GameSession session)
        {
            this.session = session;
            var root = Ui.Rect("Settings", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -40));
            Ui.Dimmer(root, 0.6f);
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Teal);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980, 680));
            var title = Ui.Label(panel.rectTransform, "SETTINGS", 46, Ui.Teal);
            Ui.Place(title.rectTransform, new Vector2(0, 1), new Vector2(40, -22), new Vector2(500, 60));
            var done = Ui.Button(panel.rectTransform, "DONE", Ui.Teal, Close, 28);
            Ui.Place(done.Rt, new Vector2(1, 1), new Vector2(-30, -20), new Vector2(180, 66));
            var body = Ui.Rect("Body", panel.rectTransform);
            Ui.Stretch(body, 40, 40, 100, 24);
            var list = Ui.Scroll(body, 16, 4);
            var s = session.Settings;

            Ui.Heading(list, "Sound", Ui.Magenta, 32);
            master = Ui.Slider(list, "Master volume", s.MasterVolume, v => session.ChangeSettings(x => x.MasterVolume = v));
            music = Ui.Slider(list, "Radio volume", s.MusicVolume, v => session.ChangeSettings(x => x.MusicVolume = v));
            sfx = Ui.Slider(list, "Effects volume", s.SfxVolume, v => session.ChangeSettings(x => x.SfxVolume = v));
            radio = Ui.Switch(list, "Radio in cars", s.RadioOn, v => session.ChangeSettings(x => x.RadioOn = v));
            haptics = Ui.Switch(list, "Haptics (vibration)", s.Haptics, v => session.ChangeSettings(x => x.Haptics = v));

            Ui.Heading(list, "Camera and controls", Ui.Magenta, 32);
            sensitivity = Ui.Slider(list, "Camera sensitivity", s.CameraSensitivity, v => session.ChangeSettings(x => x.CameraSensitivity = v), 0.3f, 2f);
            invert = Ui.Switch(list, "Invert look (up/down)", s.InvertLook, v => session.ChangeSettings(x => x.InvertLook = v));
            hand = Ui.Choice(list, "Stick on the", new[] { "Left (default)", "Right" }, s.LeftHanded ? 1 : 0, i => session.ChangeSettings(x => x.LeftHanded = i == 1));

            Ui.Heading(list, "Graphics", Ui.Magenta, 32);
            graphics = Ui.Choice(list, "Graphics", new[] { "Performance", "Quality" }, (int)s.Graphics, i => session.ChangeSettings(x => x.Graphics = (GraphicsQuality)i));
            Ui.Body(list, "Performance draws at 75% resolution with shorter shadows: cooler phone, longer battery. Quality is full resolution.", 22);
            fps = Ui.Choice(list, "Frame rate", new[] { "30 fps (battery)", "60 fps (smooth)" }, s.FrameRate <= 30 ? 0 : 1, i => session.ChangeSettings(x => x.FrameRate = i == 0 ? 30 : 60));
            units = Ui.Choice(list, "Speed in", new[] { "km/h", "mph" }, s.UseMph ? 1 : 0, i => session.ChangeSettings(x => x.UseMph = i == 1));

            Ui.Heading(list, "About", Ui.Magenta, 32);
            Ui.Body(list, "Neon Getaway is played offline. No accounts, no ads, nothing leaves your phone. Your progress is saved on this device.", 22);
        }

        public void Open()
        {
            var s = session.Settings;
            master.Set(s.MasterVolume); music.Set(s.MusicVolume); sfx.Set(s.SfxVolume); sensitivity.Set(s.CameraSensitivity);
            haptics.Set(s.Haptics); invert.Set(s.InvertLook); radio.Set(s.RadioOn);
            graphics.Set((int)s.Graphics); fps.Set(s.FrameRate <= 30 ? 0 : 1); units.Set(s.UseMph ? 1 : 0); hand.Set(s.LeftHanded ? 1 : 0);
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
        }

        public void Close()
        {
            if (!Fader.Shown) return;
            Fader.Show(false);
            Closed?.Invoke();
        }

        public bool IsOpen => Fader.Shown;
        public void Tick(float dt) => Fader.Tick(dt);

        /// <summary>For the smoke test: flip a switch and a choice the way a tap would.</summary>
        public void ScriptToggleHaptics() => haptics.Toggle();
        public void ScriptChooseUnits(int i) => units.Click(i);
    }
}
