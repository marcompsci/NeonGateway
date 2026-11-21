using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Secondary motion: spring-damped pendulums for things that hang off the body - long hair,
    /// ponytails, braids and locs (a spring bone behind the head that the lower hair is skinned
    /// to), jacket/skirt/dress hems (a spring bone at the waist), bags, backpacks and chains.
    /// Each spring is driven by the acceleration of its anchor (it lags behind starts, stops and
    /// turns, then swings back) and by the body's bounce, and is damped so it settles. Runs after
    /// the animator each frame; costs a few vector operations per spring.
    /// </summary>
    public sealed class HumanSecondary
    {
        sealed class Spring
        {
            public Transform T;
            public Quaternion Rest;
            public Vector3 Pivot;          // world position last frame
            public Vector3 Vel;            // world velocity last frame
            public Vector2 Angle, AngVel;   // pitch (about local x), roll (about local z), degrees
            public float Stiffness, Damping, Gain, Limit;
            public bool Started;
        }

        readonly List<Spring> springs = new List<Spring>();

        /// <summary>
        /// Adds a spring on `t` (which the animator resets each frame, or which keeps `rest`).
        /// stiffness ~ how fast it returns (1/s^2), damping (1/s), gain how much acceleration moves
        /// it (degrees per m/s^2), limit the largest swing.
        /// </summary>
        public void Add(Transform t, float stiffness, float damping, float gain, float limit)
        {
            if (t == null) return;
            springs.Add(new Spring { T = t, Rest = t.localRotation, Stiffness = stiffness, Damping = damping, Gain = gain, Limit = limit });
        }

        public void Clear() => springs.Clear();

        public void Update(float dt, bool resetRest)
        {
            if (dt <= 0f) return;
            foreach (var s in springs)
            {
                if (s.T == null) continue;
                if (resetRest) s.Rest = s.T.localRotation;
                var p = s.T.position;
                if (!s.Started) { s.Pivot = p; s.Vel = Vector3.zero; s.Started = true; }
                var v = (p - s.Pivot) / dt;
                var a = (v - s.Vel) / dt;
                s.Pivot = p; s.Vel = v;
                if (a.sqrMagnitude > 2500f) a = a.normalized * 50f;               // teleports
                // Inertia: the hanging part lags behind the acceleration, in the parent's frame.
                var parent = s.T.parent;
                var la = parent != null ? parent.InverseTransformDirection(a) : a;
                // Forward acceleration swings the hanging end back (+pitch), sideways rolls it; the
                // up-and-down of a run or a landing gives it a little flick too (round 4).
                var force = new Vector2(la.z + Mathf.Abs(la.y) * 0.25f * Mathf.Sign(s.Angle.x + 0.001f), -la.x) * s.Gain;
                var acc = -s.Stiffness * s.Angle - s.Damping * s.AngVel + force;
                s.AngVel += acc * dt;
                s.Angle += s.AngVel * dt;
                s.Angle = Vector2.ClampMagnitude(s.Angle, s.Limit);
                s.T.localRotation = s.Rest * Quaternion.Euler(s.Angle.x, 0f, s.Angle.y);
            }
        }
    }
}
