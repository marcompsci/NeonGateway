using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 10: puts the driving cluster where NeonCore.TouchLayout10 says (BRAKE in the corner, DRIFT beside it,
    /// EXIT over BRAKE, NITRO over DRIFT, the gear paddles in their own column, HOOK over the dash) and fills the dash
    /// (gear + speed + nitro meter + assist label) left of it. Re-applied only when something it depends on changes
    /// (button size, hand, mode, manual box, hook, screen size, or TouchControls re-placing its own buttons), so it
    /// costs nothing per frame. On foot the touch controls keep their own spots.
    /// </summary>
    public sealed class DriveLayout10
    {
        float lastScale = -1f;
        bool lastLeft, lastDriving, lastManual, lastHook, contextShrunk;
        int lastVersion = -1, lastW, lastH;
        public int Applied { get; private set; }

        public void Apply(Bootstrap game, Vehicles9Ui v9, bool drivingMode, bool manual, bool hook)
        {
            var c = game.Controls;
            float scale = c.ButtonScale;
            bool left = c.LeftHanded;
            if (scale == lastScale && left == lastLeft && drivingMode == lastDriving && manual == lastManual && hook == lastHook
                && c.LayoutVersion == lastVersion && Screen.width == lastW && Screen.height == lastH) return;
            lastScale = scale; lastLeft = left; lastDriving = drivingMode; lastManual = manual; lastHook = hook;
            lastW = Screen.width; lastH = Screen.height;
            Applied++;
            if (!drivingMode)
            {
                if (contextShrunk) { c.ContextRt.sizeDelta = new Vector2(110, 110); contextShrunk = false; }
                lastVersion = c.LayoutVersion;
                return;
            }
            Button(c.BrakeRt, DriveControl.Brake, scale, left);
            Button(c.DriftRt, DriveControl.Drift, scale, left);
            Button(c.ContextRt, DriveControl.Exit, scale, left);
            contextShrunk = true;
            if (v9 != null)
            {
                Button(v9.NitroRt, DriveControl.Nitro, scale, left);
                Button(v9.HookRt, DriveControl.Hook, scale, left);
            }
            var hud = game.DriveHud;
            if (hud != null)
            {
                Button(hud.GearDownRt, DriveControl.GearDown, scale, left);
                Button(hud.GearUpRt, DriveControl.GearUp, scale, left);
            }
            // The dash, bottom up (near side = the buttons' side):
            //   0..18    nitro bar, full width
            //   26..92   [speed .......... km/h][gear box]
            //   98..122  fuel gauge (text + bar), on the near side
            //   124..150 assist label
            var dash = TouchLayout10.Place(DriveControl.Dash, scale);   // it moves out as the buttons grow
            double near = dash.MinX, bottom = dash.MinY;
            float w = (float)TouchLayout10.DashWidth;
            if (hud != null) Box(hud.GearBoxRt, near, bottom + 26, 64, 64, left);
            // Round 11: RECENTRE (tilt only) just above the assist label; past HOOK (which sits over the dash) when towing.
            if (hud != null) Box(hud.RecentreRt, hook ? near + TouchLayout10.HookSize * scale + TouchLayout10.Gap : near, bottom + TouchLayout10.DashHeight + 10, 150, 44, left);
            var speed = game.Hud.SpeedRt;
            Box(speed, near + 76, bottom + 24, w - 76, 70, left);
            var st = speed.GetComponent<Text>();
            if (st != null) st.alignment = left ? TextAnchor.LowerLeft : TextAnchor.LowerRight;
            var fuel = game.HustleUi != null ? game.HustleUi.GaugeRt : null;
            Box(fuel, near, bottom + 98, 240, 24, left);
            if (v9 != null)
            {
                Box(v9.MeterRt, near, bottom, w, 18, left);
                v9.ChipText.raycastTarget = false;   // a read-out now (Settings › Driving changes the assist)
                v9.ChipText.fontSize = 16;
                Box(v9.ChipRt, near, bottom + TouchLayout10.DashHeight - TouchLayout10.ChipHeight, w, (float)TouchLayout10.ChipHeight, left);
            }
            lastVersion = c.LayoutVersion;
        }

        static void Button(RectTransform rt, DriveControl what, float scale, bool left)
        {
            if (rt == null) return;
            var r = TouchLayout10.Place(what, scale);
            float size = (float)TouchLayout10.BaseSize(what);
            rt.anchorMin = rt.anchorMax = new Vector2(left ? 0f : 1f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.localScale = Vector3.one * scale;
            rt.anchoredPosition = new Vector2(left ? (float)r.MinX : -(float)r.MinX, (float)r.MinY);
        }

        /// <summary>A box `near` units in from the side, `bottom` up, of size w x h (pivot at its near-bottom corner).</summary>
        static void Box(RectTransform rt, double near, double bottom, float w, float h, bool left)
        {
            if (rt == null) return;
            var side = new Vector2(left ? 0f : 1f, 0f);
            rt.anchorMin = rt.anchorMax = side;
            rt.pivot = side;
            rt.localScale = Vector3.one;
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(left ? (float)near : -(float)near, (float)bottom);
        }
    }
}
