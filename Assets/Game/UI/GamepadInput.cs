using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace NeonGateway
{
    /// <summary>
    /// Game controllers through the Input System's generic Gamepad (MFi, Xbox- and PlayStation-style pads all map
    /// onto it): left stick drives or walks, right stick looks, triggers brake and drift/sprint, face buttons
    /// enter/exit, punch and change station, Start pauses, Select opens the phone; menus are navigated with the
    /// d-pad or stick (A / Cross picks, B / Circle goes back). Whichever was used last, pad or touch, decides
    /// which prompts show: the touch buttons, or a line of controller hints named for the pad that's connected.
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
        /// <summary>The use button's name on the connected pad ("RB", "R1").</summary>
        public string UseLabel { get; private set; } = "RB";
        string driving, onFoot, menus;
        float focusClock;

        /// <summary>Reads the pad once a frame (no allocation).</summary>
        public void Poll()
        {
            var pad = Gamepad.current;
            EnterExit = Punch = Pause = Phone = Radio = Back = Use = false;
            Move = Look = Vector2.zero;
            Brake = Drift = false;
            if (pad != null)
            {
                Move = Dead(pad.leftStick.ReadValue());
                Look = Dead(pad.rightStick.ReadValue());
                Brake = pad.leftTrigger.ReadValue() > 0.3f || pad.buttonEast.isPressed;
                Drift = pad.rightTrigger.ReadValue() > 0.3f;
                EnterExit = pad.buttonSouth.wasPressedThisFrame;
                Punch = pad.buttonWest.wasPressedThisFrame;
                Radio = pad.buttonNorth.wasPressedThisFrame;
                Pause = pad.startButton.wasPressedThisFrame;
                Phone = pad.selectButton.wasPressedThisFrame;
                Back = pad.buttonEast.wasPressedThisFrame;
                Use = pad.rightShoulder.wasPressedThisFrame;
                bool used = Move != Vector2.zero || Look != Vector2.zero || Brake || Drift || EnterExit || Punch || Radio || Pause || Phone || Use
                            || pad.dpad.ReadValue() != Vector2.zero;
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
            string a, b, x, y, lt, rt, start, select;
            if (Style == Family.PlayStation) { a = "CROSS"; b = "CIRCLE"; x = "SQUARE"; y = "TRIANGLE"; lt = "L2"; rt = "R2"; start = "OPTIONS"; select = "TOUCHPAD"; UseLabel = "R1"; }
            else if (Style == Family.Xbox) { a = "A"; b = "B"; x = "X"; y = "Y"; lt = "LT"; rt = "RT"; start = "MENU"; select = "VIEW"; UseLabel = "RB"; }
            else { a = "A"; b = "B"; x = "X"; y = "Y"; lt = "L2"; rt = "R2"; start = "MENU"; select = "OPTIONS"; UseLabel = "R1"; }
            driving = $"LEFT STICK drive   {lt} brake   {rt} drift   {a} get out   {y} radio   {start} pause   {select} phone";
            onFoot = $"LEFT STICK walk   {rt} run   {a} get in   {x} punch   {UseLabel} use place   RIGHT STICK look   {start} pause   {select} phone";
            menus = $"D-PAD choose   {a} select   {b} back";
        }

        /// <summary>The hint line for the current context, or null while touch is in use.</summary>
        public string Prompts(bool inCar, bool inMenu) => !Active ? null : inMenu ? menus : inCar ? driving : onFoot;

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
