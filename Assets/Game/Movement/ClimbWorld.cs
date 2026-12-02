using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 movement (phase 13): the bridge from the world builders to the climb map. Every collision box the city
    /// builder makes for the camera (buildings, houses, walls, containers, kiosks, slabs; CityChunks.ColliderBoxes)
    /// is also a climbable block in <see cref="ClimbMap.Current"/>, classified by its shape.
    ///
    /// Streamed chunks (the state map): wrap a chunk's build in <see cref="BeginChunk"/> / <see cref="EndChunk"/> so
    /// its boxes carry the chunk id, and call <see cref="UnloadChunk"/> when it goes; or add blocks directly with
    /// <c>ClimbMap.Current.Add(rect, bottom, top, kind, chunkId)</c>. Without any registered block the sim falls
    /// back to Port Aurora's tiles.
    /// </summary>
    public static class ClimbWorld
    {
        /// <summary>Owner id stamped on boxes registered now (0 = the main city).</summary>
        public static int Owner;
        /// <summary>Boxes registered since the city started (for the notes and the smoke test).</summary>
        public static int Registered { get; private set; }

        /// <summary>A city build starts: a fresh map (the old city's blocks go with it).</summary>
        public static void BeginCity()
        {
            ClimbMap.Current = new ClimbMap();
            Owner = 0;
            Registered = 0;
        }

        static bool skipNext;

        /// <summary>A row house: its flat roof at `roof` and the front parapet (a 0.6 m strip up to `parapetTop`) as two
        /// blocks, in place of the single collision box the builder makes next (which reaches the parapet's top).</summary>
        public static void House(Vector3 min, Vector3 max, Vector3 frontA, Vector3 frontE, Vector3 outward, float roof, float parapetTop)
        {
            var map = ClimbMap.Current ??= new ClimbMap();
            if (map.AddWorldBox(min.x, 0, min.z, max.x, roof, max.z, Owner) >= 0) Registered++;
            var inA = frontA - outward * 0.6f;
            var inE = frontE - outward * 0.6f;
            var lo = Vector3.Min(Vector3.Min(frontA, frontE), Vector3.Min(inA, inE));
            var hi = Vector3.Max(Vector3.Max(frontA, frontE), Vector3.Max(inA, inE));
            if (map.AddWorldBox(lo.x, 0, lo.z, hi.x, parapetTop, hi.z, Owner) >= 0) Registered++;
            skipNext = true;
        }

        /// <summary>One world box (metres) from a builder.</summary>
        public static void Box(Vector3 min, Vector3 max)
        {
            if (skipNext) { skipNext = false; return; }
            var map = ClimbMap.Current ??= new ClimbMap();
            if (map.AddWorldBox(min.x, min.y, min.z, max.x, max.y, max.z, Owner) >= 0) Registered++;
        }

        public static void BeginChunk(int id) => Owner = id;
        public static void EndChunk() => Owner = 0;
        public static int UnloadChunk(int id) => ClimbMap.Current?.RemoveOwner(id) ?? 0;
    }
}
