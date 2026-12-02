using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Reuses pedestrian views: a person who goes indoors hands their body back and the next person to step out
    /// wears it with a new look (HumanView.SetLook), instead of building a new GameObject tree each time.
    /// </summary>
    public sealed class HumanPool
    {
        readonly Transform parent;
        readonly Stack<HumanView> free = new Stack<HumanView>();
        public int Created { get; private set; }
        public int Reused { get; private set; }
        public int Spare => free.Count;

        public HumanPool(Transform parent) { this.parent = parent; }

        public HumanView Get(HumanLook look)
        {
            if (free.Count > 0)
            {
                var h = free.Pop();
                h.SetLook(look);
                h.Root.SetActive(true);
                Reused++;
                return h;
            }
            Created++;
            return new HumanView(look, parent, false);
        }

        public void Release(HumanView h)
        {
            if (h == null || h.Root == null) return;   // destroyed with its scene: nothing to keep
            h.Root.SetActive(false);
            free.Push(h);
        }

        public void Trim()
        {
            while (free.Count > 0) free.Pop().Destroy();
        }
    }
}
