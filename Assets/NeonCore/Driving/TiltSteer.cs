using System;

namespace NeonCore
{
    /// <summary>Which way up the phone is (the game rotates between the two landscapes).</summary>
    public enum TiltOrientation { LandscapeLeft, LandscapeRight, Portrait }

    /// <summary>
    /// Round 11: tilt steering from the accelerometer, Unity-free so the sign can be tested. Round 10 read
    /// <c>±acceleration.y / 0.42</c>: right only if the readings are in the device's own (portrait) axes, and it scaled with
    /// how far back the phone was tipped. Here gravity is first put into SCREEN axes (x right, y up, as the player sees the
    /// landscape screen): the Input System may already have done that (its "compensate for screen orientation" setting),
    /// otherwise it's rotated by the orientation. The steering is the ROLL of gravity in the screen plane (turning the phone
    /// like a wheel, clockwise = right), measured from a calibrated centre, with a dead zone and full lock at
    /// <see cref="FullAngle"/>; how far the phone is tipped back doesn't change it. Calibrate when tilt is switched on,
    /// when driving starts and on RECENTRE.
    /// </summary>
    public sealed class TiltSteer
    {
        /// <summary>Roll (radians) inside which the car goes straight (~3°), and the roll for full lock (~24°).</summary>
        public double DeadZone = 0.05, FullAngle = 0.42;
        /// <summary>The roll treated as straight ahead (radians).</summary>
        public double Centre { get; private set; }
        public bool Calibrated { get; private set; }
        /// <summary>The last roll read (radians, + = turned clockwise = right).</summary>
        public double Roll { get; private set; }
        /// <summary>A recentre is due with the next reading (switching tilt on, getting in, RECENTRE).</summary>
        public bool RecentrePending { get; private set; } = true;

        public void RequestRecentre() => RecentrePending = true;

        /// <summary>Gravity (as the accelerometer reports it, in g) → screen axes: x to the screen's right, y to its top.</summary>
        public static void ToScreen(double gx, double gy, TiltOrientation o, bool alreadyScreenAxes, out double sx, out double sy)
        {
            if (alreadyScreenAxes || o == TiltOrientation.Portrait) { sx = gx; sy = gy; return; }
            // Device axes (portrait: x right, y top). LandscapeLeft = the device's top is on the player's left:
            // screen right = device -y, screen up = device +x. LandscapeRight is the mirror.
            if (o == TiltOrientation.LandscapeLeft) { sx = -gy; sy = gx; }
            else { sx = gy; sy = -gx; }
        }

        /// <summary>Roll of gravity in the screen plane: 0 held level, + turned clockwise (the right edge lower).</summary>
        public static double RollOf(double sx, double sy) => Math.Atan2(sx, -sy);

        /// <summary>One reading → steer (-1 left .. 1 right). Allocation-free.</summary>
        public double Steer(double gx, double gy, TiltOrientation o, bool alreadyScreenAxes)
        {
            ToScreen(gx, gy, o, alreadyScreenAxes, out double sx, out double sy);
            if (sx * sx + sy * sy < 0.04) return 0;   // flat on its back: no roll to read
            Roll = RollOf(sx, sy);
            if (RecentrePending || !Calibrated)
            {
                // Only a sane hold calibrates (within ~35° of level); otherwise keep the old centre (or level).
                Centre = Math.Abs(Roll) < 0.6 ? Roll : Calibrated ? Centre : 0;
                Calibrated = true;
                RecentrePending = false;
            }
            double d = Roll - Centre;
            if (d > Math.PI) d -= 2 * Math.PI; else if (d < -Math.PI) d += 2 * Math.PI;
            double a = Math.Abs(d);
            if (a <= DeadZone) return 0;
            double t = Math.Min(1, (a - DeadZone) / Math.Max(0.05, FullAngle - DeadZone));
            // A gentle start (precise small corrections), linear to full lock.
            double shaped = t < 0.5 ? t * (0.6 + 0.8 * t) : t;
            return Math.Sign(d) * Math.Min(1, shaped);
        }
    }
}
