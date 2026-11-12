using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Third-person camera. Driving: low behind the car, looks ahead into the turn, pulls back and
    /// widens the field of view with speed. On foot: over-the-shoulder and closer. A one-finger drag
    /// on the right half of the screen orbits it; it drifts back behind the target when let go.
    /// Keeps out of buildings by pulling in along a ray (the city has colliders on the blocks).
    /// </summary>
    public sealed class ChaseCamera
    {
        public readonly Camera Cam;
        Vector3 pos, look;
        float yaw, orbit, orbitHold, pitchOffset;
        bool first = true;

        public ChaseCamera(Transform parent)
        {
            var go = new GameObject("Camera");
            go.transform.SetParent(parent, false);
            go.tag = "MainCamera";
            Cam = go.AddComponent<Camera>();
            Cam.nearClipPlane = 0.2f;
            Cam.farClipPlane = 900f;
            Cam.fieldOfView = 58f;
            Cam.allowHDR = true;
            Cam.allowMSAA = true;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;
            go.AddComponent<AudioListener>();
        }

        /// <summary>Drag input in degrees (from the touch layer).</summary>
        public void Orbit(float dx, float dy)
        {
            orbit = Mathf.Clamp(orbit + dx, -180f, 180f);
            pitchOffset = Mathf.Clamp(pitchOffset + dy, -12f, 25f);
            orbitHold = 1.5f;
        }

        public void Snap() => first = true;

        public void Follow(Vector3 target, float targetYaw, float speed, bool onFoot, float vehicleLength, float dt)
        {
            if (first) { yaw = targetYaw; }
            // Follow the heading with lag (more lag when slow so turning on the spot doesn't whip).
            float follow = onFoot ? 2.5f : Mathf.Lerp(2f, 5f, Mathf.Clamp01(Mathf.Abs(speed) / 20f));
            yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-dt * follow));
            orbitHold -= dt;
            if (orbitHold <= 0) { orbit = Mathf.Lerp(orbit, 0, 1f - Mathf.Exp(-dt * 2f)); pitchOffset = Mathf.Lerp(pitchOffset, 0, 1f - Mathf.Exp(-dt * 2f)); }

            float s = Mathf.Clamp01(Mathf.Abs(speed) / 45f);
            float dist = onFoot ? 4.2f : Mathf.Max(5.5f, vehicleLength * 1.25f) + 2.5f * s;
            float height = onFoot ? 1.9f : 1.45f + vehicleLength * 0.1f + 0.3f * s;
            float pitch = (onFoot ? 10f : 6.5f) + pitchOffset;
            var rot = Quaternion.Euler(pitch, yaw + orbit, 0);
            var aim = target + Vector3.up * (onFoot ? 1.55f : 1.0f) + (onFoot ? rot * Vector3.right * 0.55f : Vector3.zero);
            // Look ahead in the direction of travel.
            if (!onFoot) aim += Quaternion.Euler(0, targetYaw, 0) * Vector3.forward * (2f + 6f * s);
            var want = aim - rot * Vector3.forward * dist + Vector3.up * (height - 1.0f);
            // Keep out of walls.
            var dir = want - aim;
            if (Physics.Raycast(aim, dir.normalized, out var hit, dir.magnitude, ~0, QueryTriggerInteraction.Ignore))
                want = hit.point - dir.normalized * 0.3f;
            if (first) { pos = want; look = aim; first = false; }
            float k = 1f - Mathf.Exp(-dt * (onFoot ? 10f : 8f));
            pos = Vector3.Lerp(pos, want, k);
            look = Vector3.Lerp(look, aim, 1f - Mathf.Exp(-dt * 14f));
            Cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, (onFoot ? 55f : 58f) + 12f * s, k);
        }
    }
}
