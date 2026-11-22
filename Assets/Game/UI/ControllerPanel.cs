using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phase 27): Settings › Camera and controls › REMAP CONTROLLER BUTTONS (opens over the settings panel). One row per action, grouped by where it works
    /// (driving, on foot, menus, everywhere). Tap a row's button: with a controller connected it waits for the next
    /// button you press (6 seconds); without one it steps to the next button. Putting an action on a button another
    /// action in the same context uses swaps the two; a clash that can't be swapped shows in red. RESET puts every button
    /// back. Saved with the settings (key "neon.unity.settings.v1", under "round8"). The sticks and the menu select
    /// button (A / Cross) don't move.
    /// </summary>
    public sealed class ControllerPanel
    {
        public readonly Fader Fader;
        public event Action Closed;
        readonly Bootstrap game;
        readonly RectTransform list;
        readonly Text status;
        readonly List<(PadAction action, NeonButton button, Text clash)> rows = new List<(PadAction, NeonButton, Text)>();
        PadAction? listening;
        float listenLeft, ignoreClicksUntil;
        int listenFrame;

        public ControllerPanel(RectTransform parent, Bootstrap game)
        {
            this.game = game;
            var root = Ui.Rect("Remap", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -40));
            Ui.Dimmer(root, 0.6f);
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Teal);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060, 690));
            var title = Ui.Label(panel.rectTransform, "CONTROLLER BUTTONS", 40, Ui.Teal);
            Ui.Place(title.rectTransform, new Vector2(0, 1), new Vector2(36, -22), new Vector2(560, 60));
            var reset = Ui.Button(panel.rectTransform, "RESET ALL", Ui.Sunset, ResetAll, 24);
            Ui.Place(reset.Rt, new Vector2(1, 1), new Vector2(-226, -20), new Vector2(220, 66));
            var done = Ui.Button(panel.rectTransform, "DONE", Ui.Teal, Close, 28);
            Ui.Place(done.Rt, new Vector2(1, 1), new Vector2(-24, -20), new Vector2(190, 66));
            status = Ui.Label(panel.rectTransform, "", 22, Ui.Dim, TextAnchor.UpperLeft, false);
            Ui.Place(status.rectTransform, new Vector2(0, 1), new Vector2(36, -92), new Vector2(990, 60));
            var body = Ui.Rect("Body", panel.rectTransform);
            Ui.Stretch(body, 36, 36, 160, 20);
            list = Ui.Scroll(body, 10, 4);

            PadContext? section = null;
            foreach (var a in PadMapRules.Actions)
            {
                var ctx = PadMapRules.Context(a);
                if (section != ctx) { section = ctx; Ui.Heading(list, PadMapRules.ContextLabel(ctx), Ui.Magenta, 28); }
                var action = a;
                var row = Ui.Row(list, 66, 12);
                var label = Ui.Label(row.transform, PadMapRules.ActionLabel(a), 24, Ui.Cream, TextAnchor.MiddleLeft, false);
                Ui.Size(label, -1, -1, 1);
                var clash = Ui.Label(row.transform, "", 19, Ui.Danger, TextAnchor.MiddleRight, false);
                Ui.Size(clash, -1, 300, 0);
                var b = Ui.Button(row.transform, "", Ui.Teal, () => Tapped(action), 22, 60);
                Ui.Size(b.Rt, -1, 250, 0);
                rows.Add((a, b, clash));
            }
            Ui.Body(list, "The sticks and the menu select button stay where they are. Touch the screen any time to go back to touch controls.", 20);
        }

        public bool IsOpen => Fader.Shown;
        /// <summary>The action waiting for a button press (smoke test).</summary>
        public PadAction? Listening => listening;

        public void Open()
        {
            listening = null;
            game.Pad.Listening = false;
            Paint();
            status.text = Loc.T(game.Pad.Connected ? "Tap an action, then press the button you want for it." : "No controller connected: tap an action to step through the buttons.");
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
        }

        public void Close()
        {
            if (!Fader.Shown) return;
            StopListening();
            Fader.Show(false);
            Closed?.Invoke();
        }

        void Paint()
        {
            var map = game.Session.Ux.PadMap;
            foreach (var (action, button, clash) in rows)
            {
                bool wait = listening == action;
                button.SetLabel(wait ? Loc.T("PRESS A BUTTON...") : game.Pad.ButtonName(PadMapRules.Get(map, action)));
                var other = PadMapRules.ClashOf(map, action);
                clash.text = other is PadAction o ? Loc.F("clashes with {0}", Loc.T(PadMapRules.ActionLabel(o))) : "";
                button.SetColour(wait ? Ui.Gold : other != null ? Ui.Danger : Ui.Teal);
            }
        }

        void Tapped(PadAction a)
        {
            if (Time.unscaledTime < ignoreClicksUntil || listening != null) return;
            if (game.Pad.Connected)
            {
                listening = a;
                listenLeft = 6f;
                listenFrame = Time.frameCount;
                game.Pad.Listening = true;
                status.text = Loc.F("Press the button for: {0}", Loc.T(PadMapRules.ActionLabel(a)));
                Paint();
                return;
            }
            // No controller: step to the next button this action may use.
            var map = game.Session.Ux.PadMap;
            int cur = (int)PadMapRules.Get(map, a);
            for (int k = 1; k <= PadMapRules.Buttons.Length; k++)
            {
                var b = PadMapRules.Buttons[(cur + k) % PadMapRules.Buttons.Length];
                if (!PadMapRules.Allowed(a, b)) continue;
                Assign(a, b);
                break;
            }
        }

        void StopListening()
        {
            listening = null;
            game.Pad.Listening = false;
        }

        /// <summary>Puts `a` on `b` (saved at once) and says what happened. Returns the result.</summary>
        public PadMapRules.AssignResult Assign(PadAction a, PadButton b)
        {
            var result = PadMapRules.AssignResult.Same;
            PadAction? other = null;
            game.Session.ChangeUx(u => result = PadMapRules.Assign(u.PadMap, a, b, out other));
            string name = Loc.T(PadMapRules.ActionLabel(a)), button = game.Pad.ButtonName(b);
            switch (result)
            {
                case PadMapRules.AssignResult.Set: status.text = Loc.F("{0}: {1}", name, button); break;
                case PadMapRules.AssignResult.Swapped:
                    status.text = Loc.F("{0}: {1}. Swapped with {2}, now on {3}.", name, button, Loc.T(PadMapRules.ActionLabel(other.Value)),
                                        game.Pad.ButtonName(PadMapRules.Get(game.Session.Ux.PadMap, other.Value)));
                    break;
                case PadMapRules.AssignResult.Clash: status.text = Loc.F("{0} clashes with {1}: pick another button for one of them.", name, Loc.T(PadMapRules.ActionLabel(other.Value))); break;
                case PadMapRules.AssignResult.NotAllowed: status.text = Loc.F("{0} can't go on {1}: the menus use that button.", name, button); break;
                default: status.text = Loc.F("{0}: {1}", name, button); break;
            }
            LastResult = result;
            Paint();
            return result;
        }

        public PadMapRules.AssignResult LastResult { get; private set; }

        public void ResetAll()
        {
            StopListening();
            game.Session.ChangeUx(u => PadMapRules.Reset(u.PadMap));
            status.text = Loc.T("Every button is back where it started.");
            Paint();
        }

        public void Tick(float dt)
        {
            Fader.Tick(dt);
            if (!Fader.Shown || listening == null) return;
            listenLeft -= dt;
            if (listenLeft <= 0)
            {
                StopListening();
                status.text = Loc.T("No button pressed: nothing changed.");
                Paint();
                return;
            }
            // The press that started listening (A on the row) doesn't count.
            if (Time.frameCount <= listenFrame || !(game.Pad.Pressed is PadButton pressed)) return;
            var a = listening.Value;
            StopListening();
            ignoreClicksUntil = Time.unscaledTime + 0.4f;
            Assign(a, pressed);
        }
    }
}
