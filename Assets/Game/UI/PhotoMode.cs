using System;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Photo mode (from the pause menu): the street stays frozen while a free camera orbits the player within
    /// limits (drag to turn it, sliders for distance, height, field of view and roll), a filter picks one of the
    /// grade presets, HIDE UI clears the screen (tap to bring it back), and CAPTURE saves a PNG into the in-app
    /// gallery. Nothing goes to the Photos library.
    /// </summary>
    public sealed class PhotoMode
    {
        public const float MaxDistance = 14f, MinDistance = 1.6f;
        public readonly Fader Fader;
        public event Action Closed, CaptureTapped;
        public event Action<int> FilterChanged;
        readonly RectTransform panel, showAgain;
        readonly NeonButton filterButton;
        readonly Text message;
        float messageTime;
        public float Yaw, Pitch = 14f, Distance = 6f, Height = 1.1f, Fov = 50f, Roll;
        public int Filter { get; private set; }
        public bool UiHidden { get; private set; }
        Vector3 focus;

        public bool IsOpen => Fader.Shown;

        public PhotoMode(RectTransform parent)
        {
            var root = Ui.Rect("PhotoMode", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, Vector2.zero);
            // Drag anywhere off the panel to swing the camera round.
            var drag = Ui.Rect("Drag", root);
            Ui.Stretch(drag, -400, -400, -400, -400);
            var hit = drag.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            drag.gameObject.AddComponent<DragZone>().Dragged += d => Orbit(d);

            var p = Ui.Panel(root, "Panel", Ui.Ink, Ui.Gold);
            panel = p.rectTransform;
            // 680 tall: inside the safe area of every landscape iPhone (the notch models leave ~700 units).
            Ui.Place(panel, new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(400, 680));
            var col = Ui.Rect("Controls", panel);
            Ui.Stretch(col, 22, 22, 14, 14);
            Ui.Column(col, 4);
            Ui.Heading(col, "PHOTO MODE", Ui.Gold, 28);
            Ui.Slider(col, "Distance", Distance, v => Distance = v, MinDistance, MaxDistance, " m");
            Ui.Slider(col, "Height", Height, v => Height = v, 0.3f, 4f, " m");
            Ui.Slider(col, "Field of view", Fov, v => Fov = v, 20f, 90f, "°");
            Ui.Slider(col, "Roll", Roll, v => Roll = v, -30f, 30f, "°");
            filterButton = Ui.Button(col, "FILTER: NORMAL", Ui.Violet, () => SetFilter((Filter + 1) % Atmosphere.GradeNames.Length), 22, 58);
            var row = Ui.Row(col, 60, 10);
            Ui.Size(Ui.Button(row.transform, "HIDE UI", Ui.Teal, () => HideUi(true), 22, 58).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, "DONE", Ui.Magenta, Close, 22, 58).Rt, -1, -1, 1);
            Ui.Button(col, "CAPTURE", Ui.Gold, () => CaptureTapped?.Invoke(), 30, 72);
            message = Ui.Label(root, "", 26, Ui.Gold, TextAnchor.UpperCenter);
            Ui.Place(message.rectTransform, new Vector2(0.5f, 1), new Vector2(-200, -24), new Vector2(800, 40));

            showAgain = Ui.Rect("ShowAgain", root);
            Ui.Stretch(showAgain, -400, -400, -400, -400);
            var si = showAgain.gameObject.AddComponent<Image>();
            si.color = new Color(0, 0, 0, 0.001f);
            var sb = showAgain.gameObject.AddComponent<Button>();
            sb.transition = Selectable.Transition.None;
            sb.onClick.AddListener(() => HideUi(false));
            showAgain.gameObject.SetActive(false);
        }

        public void Open(Vector3 focus, float yaw)
        {
            this.focus = focus;
            Yaw = yaw + 160f;
            Pitch = 14f;
            HideUi(false);
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
        }

        public void Close()
        {
            if (!Fader.Shown) return;
            SetFilter(0);
            Fader.Show(false);
            Closed?.Invoke();
        }

        public void SetFilter(int f)
        {
            Filter = f;
            filterButton.SetLabel("FILTER: " + Atmosphere.GradeNames[f].ToUpperInvariant());
            FilterChanged?.Invoke(f);
        }

        public void HideUi(bool hide)
        {
            UiHidden = hide;
            panel.gameObject.SetActive(!hide);
            message.gameObject.SetActive(!hide);
            showAgain.gameObject.SetActive(hide);
        }

        public void Orbit(Vector2 d)
        {
            Yaw += d.x;
            Pitch = Mathf.Clamp(Pitch - d.y * 0.5f, -10f, 75f);
        }

        public void Say(string s) { message.text = s; messageTime = 2.5f; }

        /// <summary>Places the camera (called every frame while open). Never below the street or far from the player.</summary>
        public void Drive(Camera cam)
        {
            var target = focus + Vector3.up * Height;
            var rot = Quaternion.Euler(Pitch, Yaw, 0);
            float dist = Mathf.Clamp(Distance, MinDistance, MaxDistance);
            var eye = target - rot * Vector3.forward * dist;
            if (eye.y < 0.3f) eye.y = 0.3f;
            // Keep out of buildings (the blocks have colliders).
            var dir = eye - target;
            if (Physics.Raycast(target, dir.normalized, out var hit, dir.magnitude, ~0, QueryTriggerInteraction.Ignore))
                eye = hit.point - dir.normalized * 0.3f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye) * Quaternion.Euler(0, 0, Roll));
            cam.fieldOfView = Fov;
        }

        public void Tick(float dt)
        {
            Fader.Tick(dt);
            if (messageTime > 0) { messageTime -= dt; if (messageTime <= 0) message.text = ""; }
        }
    }
}
