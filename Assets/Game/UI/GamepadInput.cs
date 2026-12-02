using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace NeonGateway
{
    /// <summary>
    /// Game controllers through the Input System's generic Gamepad (MFi, Xbox- and PlayStation-style pads all map
    /// onto it): left stick drives or walks, right stick looks, triggers brake and drift/sprint, face buttons
    /// enter/exit, punch and change station, Start pauses, Select opens the phone; menus are navigated with the
    /// d-pad or stick (A / Cross picks, B / Circle goes back). Whichever was used last, pad or touch, decides
    /// which prompts show: the touch buttons, or a line of controller hints named for the pad that's connected.
    /// Round 8 (phase 27): every button action is remappable per context (driving, on foot, menus; Pause and Phone work
    /// everywhere) through `Map` (PadMapRules, saved with the settings); the prompts follow the map. The sticks and the
    /// menu select button (A / Cross, the UI module's submit) stay fixed.
    /// </summary>
    public sealed class GamepadInput
    {
        public enum Family { Generic, Xbox, PlayStation }

        public bool Active { get; private set; }
        public bool Connected => Gamepad.current != null;
        public Family Style { get; private set; }
        public Vector2 Move { get; private set; }
        public Vector2 Look { get; private set; }
        public bool Brake { get; private set; }
        public bool Drift { get; private set; }
        public bool EnterExit { get; private set; }
        public bool Punch { get; private set; }
        public bool Pause { get; private set; }
        public bool Phone { get; private set; }
        public bool Radio { get; private set; }
        public bool Back { get; private set; }
        /// <summary>Round 7: use the place you're at (life-sim prompts: go inside, eat, work out, shoot hoops, fish,
        /// show your car) - the right shoulder button, free on foot and at the wheel.</summary>
        public bool Use { get; private set; }
        /// <summary>Round 9 movement: JUMP held on foot (vault, climb, roll on landing).</summary>
        public bool Jump { get; private set; }
        /// <summary>The use button's name on the connected pad ("RB", "R1").</summary>
        public string UseLabel { get; private set; } = "RB";
        string driving, onFoot, menus;
        float focusClock;
        int promptsVersion = -1, promptsMap = -1;

        // Round 8: remapping.
        /// <summary>Button per PadAction (PadMapRules). Replace through SetMap so the prompts rebuild.</summary>
        public int[] Map { get; private set; } = PadMapRules.Defaults();
        int mapSerial;
        /// <summary>The context the actions read from (set each frame from the HUD's prompt call).</summary>
        public bool InCar;
        /// <summary>The remap screen is waiting for a button: actions are held back and the press is reported instead.</summary>
        public bool Listening;
        /// <summary>Round 9: buttons (bit per PadButton) the combat map uses while a gun is out on foot (0 = none).</summary>
        public int CombatMask;
        /// <summary>The first button pressed this frame, or null.</summary>
        public PadButton? Pressed { get; private set; }

        public void SetMap(int[] map)
        {
            Map = PadMapRules.Normalize(map);
            mapSerial++;
        }

        static ButtonControl Control(Gamepad pad, PadButton b)
        {
            switch (b)
            {
                case PadButton.South: return pad.buttonSouth;
                case PadButton.East: return pad.buttonEast;
                case PadButton.West: return pad.buttonWest;
                case PadButton.North: return pad.buttonNorth;
                case PadButton.LeftShoulder: return pad.leftShoulder;
                case PadButton.RightShoulder: return pad.rightShoulder;
                case PadButton.LeftTrigger: return pad.leftTrigger;
                case PadButton.RightTrigger: return pad.rightTrigger;
                case PadButton.Start: return pad.startButton;
                case PadButton.Select: return pad.selectButton;
                case PadButton.LeftStick: return pad.leftStickButton;
                case PadButton.RightStick: return pad.rightStickButton;
                case PadButton.DpadUp: return pad.dpad.up;
                case PadButton.DpadDown: return pad.dpad.down;
                case PadButton.DpadLeft: return pad.dpad.left;
                default: return pad.dpad.right;
            }
        }

        static bool IsTrigger(PadButton b) => b == PadButton.LeftTrigger || b == PadButton.RightTrigger;

        bool Held(Gamepad pad, PadAction a)
        {
            var b = PadMapRules.Get(Map, a);
            var c = Control(pad, b);
            return IsTrigger(b) ? c.ReadValue() > 0.3f : c.isPressed;
        }

        bool Down(Gamepad pad, PadAction a) => Control(pad, PadMapRules.Get(Map, a)).wasPressedThisFrame;

        /// <summary>Reads the pad once a frame (no allocation).</summary>
        public void Poll()
        {
            var pad = Gamepad.current;
            EnterExit = Punch = Pause = Phone = Radio = Back = Use = false;
            Move = Look = Vector2.zero;
            Brake = Drift = Jump = false;
            Pressed = null;
            if (pad != null)
            {
                for (int i = 0; i < PadMapRules.Buttons.Length; i++)
                    if (Control(pad, PadMapRules.Buttons[i]).wasPressedThisFrame) { Pressed = PadMapRules.Buttons[i]; break; }
                Move = Dead(pad.leftStick.ReadValue());
                Look = Dead(pad.rightStick.ReadValue());
                if (!Listening)
                {
                    bool car = InCar;
                    Brake = Held(pad, PadAction.DriveBrake) || Held(pad, PadAction.DriveBrakeAlt);
                    Drift = car ? Held(pad, PadAction.DriveDrift) : Held(pad, PadAction.FootRun);
                    EnterExit = Down(pad, car ? PadAction.DriveExit : PadAction.FootEnter);
                    Punch = !car && Down(pad, PadAction.FootPunch);
                    Jump = !car && Held(pad, PadAction.FootJump);   // Round 9 movement
                    Radio = Down(pad, car ? PadAction.DriveRadio : PadAction.FootRadio);
                    Use = Down(pad, car ? PadAction.DriveUse : PadAction.FootUse);
                    Pause = Down(pad, PadAction.Pause);
                    Phone = Down(pad, PadAction.Phone);
                    Back = Down(pad, PadAction.MenuBack);
                    // Round 9: a gun out on foot: the combat buttons (Settings › Aiming) win over run and punch.
                    if (!car && CombatMask != 0)
                    {
                        if ((CombatMask & (1 << (int)PadMapRules.Get(Map, PadAction.FootRun))) != 0) Drift = false;
                        if ((CombatMask & (1 << (int)PadMapRules.Get(Map, PadAction.FootPunch))) != 0) Punch = false;
                    }
                }
                bool used = Move != Vector2.zero || Look != Vector2.zero || Pressed != null || Brake || Drift;
                if (used && !Active) { Active = true; Labels(pad); }
            }
            // A touch (or the mouse, in the Editor) hands the screen back to the touch controls.
            var touch = Touchscreen.current;
            if (Active && (pad == null || touch != null && touch.primaryTouch.press.wasPressedThisFrame)) Active = false;
        }

        static Vector2 Dead(Vector2 v) => v.sqrMagnitude < 0.04f ? Vector2.zero : v;

        void Labels(Gamepad pad)
        {
            var name = (pad.displayName ?? "") + " " + (pad.description.product ?? "") + " " + (pad.description.manufacturer ?? "");
            Style = name.Contains("DualShock") || name.Contains("DualSense") || name.Contains("PlayStation") || name.Contains("Sony") ? Family.PlayStation
                  : name.Contains("Xbox") || name.Contains("XInput") || name.Contains("Microsoft") ? Family.Xbox : Family.Generic;
            promptsVersion = -1;
            BuildPrompts();
        }

        /// <summary>A button's name on the connected pad's family ("A", "CROSS", "LT", "L2", "D-PAD UP").</summary>
        public string ButtonName(PadButton b)
        {
            bool ps = Style == Family.PlayStation, xb = Style == Family.Xbox;
            switch (b)
            {
                case PadButton.South: return ps ? "CROSS" : "A";
                case PadButton.East: return ps ? "CIRCLE" : "B";
                case PadButton.West: return ps ? "SQUARE" : "X";
                case PadButton.North: return ps ? "TRIANGLE" : "Y";
                case PadButton.LeftShoulder: return xb ? "LB" : "L1";
                case PadButton.RightShoulder: return xb ? "RB" : "R1";
                case PadButton.LeftTrigger: return xb ? "LT" : "L2";
                case PadButton.RightTrigger: return xb ? "RT" : "R2";
                case PadButton.Start: return ps ? "OPTIONS" : "MENU";
                case PadButton.Select: return ps ? "TOUCHPAD" : xb ? "VIEW" : "OPTIONS";
                case PadButton.LeftStick: return xb ? "LS" : "L3";
                case PadButton.RightStick: return xb ? "RS" : "R3";
                case PadButton.DpadUp: return Loc.T("D-PAD UP");
                case PadButton.DpadDown: return Loc.T("D-PAD DOWN");
                case PadButton.DpadLeft: return Loc.T("D-PAD LEFT");
                default: return Loc.T("D-PAD RIGHT");
            }
        }

        string N(PadAction a) => ButtonName(PadMapRules.Get(Map, a));

        void BuildPrompts()
        {
            if (promptsVersion == Loc.Version && promptsMap == mapSerial && driving != null) return;
            promptsVersion = Loc.Version;
            promptsMap = mapSerial;
            UseLabel = N(PadAction.FootUse);
            driving = Loc.F("LEFT STICK drive   {0} brake   {1} drift   {2} get out   {3} radio   {4} pause   {5} phone",
                            N(PadAction.DriveBrake), N(PadAction.DriveDrift), N(PadAction.DriveExit), N(PadAction.DriveRadio), N(PadAction.Pause), N(PadAction.Phone));
            onFoot = Loc.F("LEFT STICK walk   {0} run   {1} get in   {2} punch   {3} use place   RIGHT STICK look   {4} pause   {5} phone",
                           N(PadAction.FootRun), N(PadAction.FootEnter), N(PadAction.FootPunch), N(PadAction.FootUse), N(PadAction.Pause), N(PadAction.Phone))
                     + "   " + Loc.F("{0} jump / climb", N(PadAction.FootJump));   // Round 9 movement
            menus = Loc.F("D-PAD choose   {0} select   {1} back", ButtonName(PadButton.South), N(PadAction.MenuBack));
        }

        /// <summary>The hint line for the current context, or null while touch is in use. Also tells the actions which
        /// context they're in. Allocates only when the language or the map changed.</summary>
        public string Prompts(bool inCar, bool inMenu)
        {
            InCar = inCar;
            if (!Active) return null;
            BuildPrompts();
            return inMenu ? menus : inCar ? driving : onFoot;
        }

        /// <summary>Round 6: an open screen that should hold the controller focus instead (null = the usual menu).</summary>
        public Fader Override;

        /// <summary>Keeps a button selected inside the open menu so the d-pad has somewhere to start.</summary>
        public void KeepFocus(Fader menu, float dt)
        {
            // Round 6: a screen the game's menu order doesn't know about (replay, save slots) takes the focus.
            if (Override != null && Override.Shown) menu = Override;
            if (!Active || menu == null) return;
            focusClock -= dt;
            if (focusClock > 0) return;
            focusClock = 0.25f;
            var es = EventSystem.current;
            if (es == null) return;
            var sel = es.currentSelectedGameObject;
            if (sel != null && sel.activeInHierarchy && sel.transform.IsChildOf(menu.Rt)) return;
            var first = menu.FirstSelectable();
            if (first != null) es.SetSelectedGameObject(first.gameObject);
        }
    }
}
