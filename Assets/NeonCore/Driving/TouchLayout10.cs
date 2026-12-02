using System;

namespace NeonCore
{
    /// <summary>The driving controls and read-outs the round-10 layout places.</summary>
    public enum DriveControl { Brake, Drift, Exit, Nitro, GearDown, GearUp, Hook, Dash, AssistChip }

    /// <summary>
    /// Round 10: one layout for the bottom-right driving cluster (the driving agent owns it), in canvas units of the
    /// 1600x740-reference touch canvas (height-matched, so 740 units = the screen height), measured inside the safe
    /// area from its bottom corner on the buttons' side. Thumb arcs from the corner:
    ///   row 1 (bottom):  BRAKE (corner) · DRIFT · [GEAR −]
    ///   row 2:           EXIT over BRAKE · NITRO over DRIFT · [GEAR +] over GEAR − · [HOOK] over the dash
    ///   the dash (bottom up: nitro bar · speed + gear box · fuel gauge · assist label: read-outs, no touch) sits left of
    ///   row 1, clear of the stick;
    ///   every touch target stays out of the stick's zone (the inner 45% of the screen).
    /// Sizes and the columns grow with Settings › Touch button size; the gaps don't shrink (≥ <see cref="Gap"/>
    /// units, 24 pt on a 402-pt-tall screen and more on smaller ones). Pure geometry, so tests can check every case.
    /// </summary>
    public static class TouchLayout10
    {
        public const double Margin = 28, Gap = 48;
        public const double BrakeSize = 124, DriftSize = 104, ExitSize = 92, NitroSize = 96, GearSize = 80, HookSize = 92;
        public const double DashWidth = 280, DashHeight = 150, ChipHeight = 26;
        /// <summary>The canvas is height-matched to this many units.</summary>
        public const double CanvasHeight = 740;

        public static double BaseSize(DriveControl c)
        {
            switch (c)
            {
                case DriveControl.Brake: return BrakeSize;
                case DriveControl.Drift: return DriftSize;
                case DriveControl.Exit: return ExitSize;
                case DriveControl.Nitro: return NitroSize;
                case DriveControl.GearDown: case DriveControl.GearUp: return GearSize;
                case DriveControl.Hook: return HookSize;
                default: return 0;
            }
        }

        /// <summary>
        /// Rectangle of `c` at button scale `scale`: X = distance of its centre from the safe area's side edge (inward),
        /// Y = height of its centre above the safe area's bottom, W / H its size. Mirror X to the other side for the
        /// left-handed layout (the caller anchors to the other corner).
        /// </summary>
        public static Rect Place(DriveControl c, double scale)
        {
            double s = Math.Max(0.5, Math.Min(2, scale));
            double b = BrakeSize * s, d = DriftSize * s, g = GearSize * s;
            double col1 = Margin + b / 2;
            double col2 = Margin + b + Gap + d / 2;
            double col3 = Margin + b + Gap + d + Gap + g / 2;
            double row1W = Margin + b + Gap + d + Gap + g;          // the cluster's bottom row, gear column reserved
            double dashRight = row1W + Gap;
            switch (c)
            {
                case DriveControl.Brake: return Centered(col1, Margin + b / 2, b);
                case DriveControl.Drift: return Centered(col2, Margin + d / 2, d);
                case DriveControl.GearDown: return Centered(col3, Margin + g / 2, g);
                case DriveControl.Exit: { double e = ExitSize * s; return Centered(col1, Margin + b + Gap + e / 2, e); }
                case DriveControl.Nitro: { double n = NitroSize * s; return Centered(col2, Margin + d + Gap + n / 2, n); }
                case DriveControl.GearUp: return Centered(col3, Margin + g + Gap + g / 2, g);
                case DriveControl.Dash: return new Rect(dashRight, Margin, DashWidth, DashHeight);   // MinX = inner edge distance
                case DriveControl.AssistChip: return new Rect(dashRight, Margin + DashHeight - ChipHeight, DashWidth, ChipHeight);   // the dash's top strip (a label)
                case DriveControl.Hook:
                {
                    double h = HookSize * s;
                    double top = Margin + DashHeight;
                    return Centered(dashRight + h / 2, top + Gap + h / 2, h);
                }
            }
            return default;
        }

        /// <summary>The dash and chip are given as (MinX = distance of their near edge from the side, MinY = bottom);
        /// this turns any control's rectangle into plain from-the-corner bounds: [near, far] x [bottom, top].</summary>
        public static (double near, double far, double bottom, double top) Bounds(DriveControl c, double scale)
        {
            var r = Place(c, scale);
            if (c == DriveControl.Dash || c == DriveControl.AssistChip) return (r.MinX, r.MinX + r.Width, r.MinY, r.MinY + r.Height);
            return (r.MinX - r.Width / 2, r.MinX + r.Width / 2, r.MinY - r.Height / 2, r.MinY + r.Height / 2);
        }

        static Rect Centered(double x, double y, double size) => new Rect(x, y, size, size);

        /// <summary>Gap between two from-the-corner boxes (negative = overlap): the larger of the x and y separations.</summary>
        public static double Separation((double near, double far, double bottom, double top) a, (double near, double far, double bottom, double top) b)
        {
            double dx = Math.Max(b.near - a.far, a.near - b.far);
            double dy = Math.Max(b.bottom - a.top, a.bottom - b.top);
            return Math.Max(dx, dy);
        }

        /// <summary>Canvas size (units) of the safe area for a screen of `pointsW` x `pointsH` iOS points with these insets.</summary>
        public static (double w, double h) SafeCanvas(double pointsW, double pointsH, double insetLeft, double insetRight, double insetBottom, double insetTop = 0)
        {
            double k = CanvasHeight / pointsH;
            return ((pointsW - insetLeft - insetRight) * k, (pointsH - insetBottom - insetTop) * k);
        }

        /// <summary>The canvas units a 24-pt gap needs on a screen `pointsH` points tall.</summary>
        public static double UnitsFor24pt(double pointsH) => 24 * CanvasHeight / pointsH;
    }
}
