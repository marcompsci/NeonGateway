using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Reuses vehicle views by model (building one loads meshes and materials), hidden while parked here.</summary>
    public sealed class VehiclePool
    {
        readonly Transform parent;
        readonly Dictionary<string, Stack<VehicleView>> free = new Dictionary<string, Stack<VehicleView>>();
        public int Created { get; private set; }
        public int Reused { get; private set; }

        public VehiclePool(Transform parent) { this.parent = parent; }

        public VehicleView Get(string model, Color colour, bool police = false)
        {
            string key = police ? model + "#police" : model;
            if (free.TryGetValue(key, out var stack) && stack.Count > 0)
            {
                var v = stack.Pop();
                v.SetPaint(colour, 0.72f, 0.06f);
                v.SetVisible(true);
                Reused++;
                return v;
            }
            Created++;
            var view = new VehicleView(model, colour, parent);
            if (police) view.AddPoliceKit();
            return view;
        }

        public void Release(VehicleView v)
        {
            if (v == null) return;
            v.SetVisible(false);
            v.SetSiren(false, false, 0);
            string key = v.IsPolice ? v.ModelName + "#police" : v.ModelName;
            if (!free.TryGetValue(key, out var stack)) free[key] = stack = new Stack<VehicleView>();
            stack.Push(v);
        }

        /// <summary>Low memory: drop the spares.</summary>
        public void Trim()
        {
            foreach (var kv in free)
                while (kv.Value.Count > 0)
                {
                    var v = kv.Value.Pop();
                    if (Application.isPlaying) Object.Destroy(v.Root); else Object.DestroyImmediate(v.Root);
                }
        }
    }
}
