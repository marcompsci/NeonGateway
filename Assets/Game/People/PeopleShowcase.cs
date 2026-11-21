using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Rows and groups of varied people for screenshots and quick looks.</summary>
    public static class PeopleShowcase
    {
        /// <summary>
        /// `count` people from `seed`, 1.2 m apart along x at z = 0, facing the camera side (+z),
        /// caught mid-walk (each at a different point of the stride). The first one wears the
        /// player's look. Returns their root GameObjects.
        /// </summary>
        public static List<GameObject> Line(Transform parent, int count, ulong seed)
        {
            var list = new List<GameObject>();
            float start = -(count - 1) * 0.6f;
            for (int i = 0; i < count; i++)
            {
                var look = i == 0 && seed == 5 ? HumanLook.Player() : HumanLook.Random(seed * 1000003UL + (ulong)i * 7919UL + 1UL);
                var view = new HumanView(look, parent, true);
                var pos = new Vector3(start + i * 1.2f, 0f, 0f);
                if (parent != null) pos = parent.TransformPoint(pos);
                // One pose with a time step: the stride phase is seeded per person, so the row
                // shows different moments of the walk.
                view.Pose(pos, 0f, i % 4 == 3 ? 0f : 1.4f, i % 4 == 3 ? HumanMotion.Stand : HumanMotion.Walk, 0.05f);
                list.Add(view.Root);
            }
            return list;
        }

        /// <summary>One person in a group shot.</summary>
        public struct Spot
        {
            public HumanLook Look;
            public Vector3 Position;
            public float Yaw, Speed;
            public HumanMotion Motion;
            public IdleActivity Idle;
            public Vector3? LookAt;
        }

        /// <summary>
        /// Builds and settles a group: each person is posed for `frames` steps of `dt` so idle
        /// activities, head turns and eye fixations have blended in. Returns the views.
        /// </summary>
        public static List<HumanView> Group(Transform parent, IList<Spot> spots, int frames = 45, float dt = 1f / 30f, System.Func<Vector3, float> ground = null)
        {
            if (ground != null)
                for (int i = 0; i < spots.Count; i++) { var sp = spots[i]; sp.Position.y += ground(sp.Position); spots[i] = sp; }
            var views = new List<HumanView>();
            foreach (var s in spots)
            {
                var v = new HumanView(s.Look, parent, true);
                v.SetIdle(s.Idle);
                v.SetAttention(s.LookAt);
                views.Add(v);
            }
            for (int f = 0; f < frames; f++)
                for (int i = 0; i < views.Count; i++)
                {
                    var s = spots[i];
                    var pos = s.Position + (s.Motion == HumanMotion.Walk || s.Motion == HumanMotion.Run ? Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.forward * s.Speed * dt * (f - frames) : Vector3.zero);
                    views[i].Pose(pos, s.Yaw, s.Speed, s.Motion, dt);
                }
            return views;
        }

        /// <summary>A look from a seed (the player's look for seed 0).</summary>
        public static HumanLook LookFor(ulong seed) => seed == 0 ? HumanLook.Player() : HumanLook.Random(seed);
    }
}
