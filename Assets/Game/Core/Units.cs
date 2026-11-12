using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The simulation works in game points on a y-up plane (one tile = 128 points ≈ 10 m). Unity
    /// works in metres with y up: sim (x, y) → Unity (x, 0, z). Headings are radians from +x
    /// counter-clockwise in the sim; in Unity that is a yaw of 90° − heading.
    /// </summary>
    public static class Units
    {
        public const float PointsPerMetre = 12.8f;
        public const float Metre = 1f / PointsPerMetre;

        public static Vector3 ToWorld(Vec2 p, float y = 0f) => new Vector3((float)p.X * Metre, y, (float)p.Y * Metre);
        public static Vec2 ToSim(Vector3 w) => new Vec2(w.x * PointsPerMetre, w.z * PointsPerMetre);
        public static float Yaw(double heading) => 90f - (float)(heading * Mathf.Rad2Deg);
        public static Quaternion Rotation(double heading) => Quaternion.Euler(0f, Yaw(heading), 0f);
        public static float Speed(double pointsPerSecond) => (float)pointsPerSecond * Metre;
    }
}
