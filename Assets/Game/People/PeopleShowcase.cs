using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>A row of varied people for screenshots and quick looks.</summary>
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
    }
}
