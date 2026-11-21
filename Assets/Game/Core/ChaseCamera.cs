using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Third-person camera. Driving: low behind the car, looks ahead into the turn, pulls back and
    /// widens the field of view with speed. On foot: over-the-shoulder and closer. A one-finger drag
    /// on the right half of the screen orbits it; it drifts back behind the target when let go.
    /// Keeps out of buildings by pulling in along a ray (the city has colliders on the blocks).
    ///
    /// Round 4 (camera feel): a faint handheld drift on foot (a little more running), a road
    /// buzz at speed; impacts add trauma that shakes the view (rotation, scaled by the crash's
    /// force, decaying); the chase distance stretches as the car pulls away and closes in under
    /// braking; a sprint widens the view a touch; getting in or out of a car glides between the
    /// two framings instead of snapping. With reduced motion on there is no drift, no shake and
    /// no speed zoom.
    /// </summary>
    public sealed class ChaseCamera
    {
        public readonly Camera Cam;
        Vector3 pos, look;
        float yaw, orbit, orbitHold, pitchOffset;
        bool first = true, lastOnFoot, haveMode;
        float trauma, noiseT, modeBlend = 1f, lastSpeed, stretch, stretchV;
        /// <summary>Current shake trauma 0..1 (for tests and the HUD).</summary>
        public float Trauma => trauma;
        static bool Reduced => Fader.ReducedMotion;

        /// <summary>A hit: amount 0..1 (a bump ~0.2, a big crash ~0.8+).</summary>
        public void Impact(float amount)
        {
            if (Reduced) return;
            trauma = Mathf.Clamp01(trauma + Mathf.Clamp01(amount) * 0.75f);
        }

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

        public void Snap() { first = true; trauma = 0f; }

        public void Follow(Vector3 target, float targetYaw, float speed, bool onFoot, float vehicleLength, float dt)
        {
            if (first) { yaw = targetYaw; modeBlend = 1f; stretch = stretchV = 0f; }
            else if (haveMode && onFoot != lastOnFoot) modeBlend = 0f;      // in or out of a car: glide over
            lastOnFoot = onFoot; haveMode = true;
            modeBlend = Mathf.MoveTowards(modeBlend, 1f, dt / 0.9f);
            float glide = Mathf.Lerp(0.22f, 1f, modeBlend * modeBlend * (3f - 2f * modeBlend));
            float accel = dt > 0f ? (speed - lastSpeed) / dt : 0f;
            lastSpeed = speed;
            // Follow the heading with lag (more lag when slow so turning on the spot doesn't whip).
            float follow = onFoot ? 2.5f : Mathf.Lerp(2f, 5f, Mathf.Clamp01(Mathf.Abs(speed) / 20f));
            yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-dt * follow));
            orbitHold -= dt;
            if (orbitHold <= 0) { orbit = Mathf.Lerp(orbit, 0, 1f - Mathf.Exp(-dt * 2f)); pitchOffset = Mathf.Lerp(pitchOffset, 0, 1f - Mathf.Exp(-dt * 2f)); }

            float s = Mathf.Clamp01(Mathf.Abs(speed) / 45f);
            // The chase distance stretches as the car pulls away and closes in when it brakes (springy).
            if (!onFoot && dt > 0f)
            {
                float pull = Mathf.Clamp(accel * 0.06f, -0.6f, 0.9f);
                const float w = 3.5f;
                stretchV += (w * w * (pull - stretch) - 2f * 0.8f * w * stretchV) * dt;
                stretch += stretchV * dt;
            }
            else stretch = Mathf.MoveTowards(stretch, 0f, dt * 2f);
            float dist = onFoot ? 4.2f : Mathf.Max(5.5f, vehicleLength * 1.25f) + 2.5f * s + stretch;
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
            float k = 1f - Mathf.Exp(-dt * (onFoot ? 10f : 8f) * glide);
            pos = Vector3.Lerp(pos, want, k);
            look = Vector3.Lerp(look, aim, 1f - Mathf.Exp(-dt * 14f * glide));
            var view = Quaternion.LookRotation(look - pos);
            var shown = pos;
            float sprint = onFoot ? Mathf.Clamp01((speed - 5f) / 4f) : 0f;
            if (!Reduced)
            {
                // Handheld drift on foot (a little more running), a faint road buzz in the car,
                // and the shake from any recent impact.
                noiseT += dt;
                float hand = onFoot ? 0.32f + 0.35f * Mathf.Clamp01(speed / 7f) : 0.05f + 0.12f * s;
                float f = onFoot ? 0.33f : 0.9f + 3f * s;
                float px = (Mathf.PerlinNoise(noiseT * f, 3.7f) - 0.5f) * 2f * hand;
                float py = (Mathf.PerlinNoise(11.1f, noiseT * f) - 0.5f) * 2f * hand;
                float pr = (Mathf.PerlinNoise(noiseT * f * 0.7f, 23.3f) - 0.5f) * 1.2f * hand;
                float sh = trauma * trauma;
                if (sh > 0.0001f)
                {
                    px += (Mathf.PerlinNoise(noiseT * 17f, 51.2f) - 0.5f) * 2f * 2.6f * sh;
                    py += (Mathf.PerlinNoise(77.7f, noiseT * 17f) - 0.5f) * 2f * 2.6f * sh;
                    pr += (Mathf.PerlinNoise(noiseT * 15f, 91.9f) - 0.5f) * 2f * 2f * sh;
                    shown += view * new Vector3((Mathf.PerlinNoise(noiseT * 13f, 5.5f) - 0.5f) * 0.12f * sh, (Mathf.PerlinNoise(8.8f, noiseT * 13f) - 0.5f) * 0.08f * sh, 0f);
                }
                view *= Quaternion.Euler(px, py, pr);
                trauma = Mathf.MoveTowards(trauma, 0f, dt * 1.4f);
                Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, (onFoot ? 55f + 6f * sprint : 58f) + 12f * s, k);
            }
            else
            {
                trauma = 0f;
                Cam.fieldOfView = Mathf.Lerp(Cam.fieldOfView, onFoot ? 55f : 58f, k);
            }
            Cam.transform.SetPositionAndRotation(shown, view);
        }
    }
}
