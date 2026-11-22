using System.Collections.Generic;
using UnityEngine;
using Unity.Profiling;

namespace NeonGateway
{
    /// <summary>
    /// Round 5 performance measuring. Two sources, both logged as "[NG Perf]":
    ///  - Estimate(cam): walks the scene's renderers, keeps those in the camera's frustum (and, for LOD groups, only the
    ///    level the camera would pick), and counts one draw per sub-mesh plus their triangles. It ignores batching and
    ///    occlusion, so it is an upper bound for the opaque/transparent passes (shadow passes not included). Works in
    ///    the editor previews and the smoke test, where Unity's own counters stay empty without a player loop.
    ///  - Unity's render counters (ProfilerRecorder "Draw Calls Count", "Batches Count", "SetPass Calls Count",
    ///    "Triangles Count") read in a running game: Sample() logs them every 10 s in development builds.
    /// </summary>
    public static class RenderStats
    {
        public struct Counts
        {
            public int Renderers, Draws, Triangles, Shadowed;
            /// <summary>Round 6: draws from skinned meshes (people), included in Draws.</summary>
            public int Skinned;
            /// <summary>Round 6: empty sub-meshes skipped (round 5's estimate counted them as draws).</summary>
            public int Empty;
            public Dictionary<string, int> ByName;
            public override string ToString()
            {
                var top = "";
                if (ByName != null)
                {
                    var list = new List<KeyValuePair<string, int>>(ByName);
                    list.Sort((a, b) => b.Value.CompareTo(a.Value));
                    for (int i = 0; i < list.Count && i < 7; i++) top += (i == 0 ? "" : ", ") + list[i].Key + " " + list[i].Value;
                }
                return $"{Draws} draws (est.; round-5 measure {Draws - Skinned + Empty}: no skinned people, empty sub-meshes counted), {Triangles / 1000}k tris, {Renderers} renderers, {Shadowed} shadow casters [{top}]";
            }
        }

        static readonly Plane[] planes = new Plane[6];
        static readonly List<Renderer> scratch = new List<Renderer>();

        /// <summary>What `cam` would draw (an upper bound; see the class notes).</summary>
        public static Counts Estimate(Camera cam)
        {
            var c = new Counts { ByName = new Dictionary<string, int>() };
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            var inLod = new HashSet<Renderer>();
            var pos = cam.transform.position;
            float k = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!g.enabled || !g.gameObject.activeInHierarchy) continue;
                var lods = g.GetLODs();
                var world = g.transform.TransformPoint(g.localReferencePoint);
                float size = g.size * Mathf.Abs(g.transform.lossyScale.x);
                float dist = Mathf.Max(0.01f, Vector3.Distance(pos, world));
                float rel = size / (dist * k) * QualitySettings.lodBias;
                int pick = -1;
                for (int i = 0; i < lods.Length; i++) if (rel >= lods[i].screenRelativeTransitionHeight) { pick = i; break; }
                for (int i = 0; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers)
                    {
                        if (r == null) continue;
                        inLod.Add(r);
                        if (i == pick && r.enabled && r.gameObject.activeInHierarchy) Count(r, ref c);
                    }
            }
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (inLod.Contains(r) || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if ((cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                Count(r, ref c);
            }
            // Round 6: skinned meshes (people) count too - before this round they were left out of the estimate.
            foreach (var r in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                if ((cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                int before = c.Draws;
                Count(r, ref c);
                c.Skinned += c.Draws - before;
            }
            return c;
        }

        static void Count(Renderer r, ref Counts c)
        {
            if (r.forceRenderingOff || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return;
            if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) return;
            Mesh mesh;
            if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
            else { var mf = r.GetComponent<MeshFilter>(); mesh = mf != null ? mf.sharedMesh : null; }
            if (mesh == null) return;
            c.Renderers++;
            if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) c.Shadowed++;
            var mats = r.sharedMaterials;
            string key = Group(r.transform);
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (s < mats.Length && mats[s] == null) continue;
                // Round 6: sub-meshes without triangles draw nothing (round 5 counted them).
                if (mesh.GetIndexCount(s) == 0) { c.Empty++; continue; }
                c.Draws++;
                c.ByName.TryGetValue(key, out int n);
                c.ByName[key] = n + 1;
                c.Triangles += (int)(mesh.GetIndexCount(s) / 3);
            }
        }

        /// <summary>A label for what a renderer belongs to: the chunk layer, "vehicles", "people" or its own name.</summary>
        static string Group(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                if (p.name.StartsWith("Vehicle ")) return "vehicles";
                if (p.name.StartsWith("Human") || p.name.StartsWith("Person")) return "people";
            }
            return t.name;
        }

        // MARK: Runtime counters (development builds)

        static ProfilerRecorder draws, batches, setPass, tris;
        static bool started;
        static float nextLog;

        /// <summary>Per frame from StreetFx.Tick: in a development build, logs Unity's render counters every 10 s.</summary>
        public static void Sample()
        {
            if (!Debug.isDebugBuild || Application.isEditor) return;
            if (!started)
            {
                started = true;
                draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
                batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
                setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                nextLog = Time.realtimeSinceStartup + 10f;
            }
            if (Time.realtimeSinceStartup < nextLog) return;
            nextLog = Time.realtimeSinceStartup + 10f;
            Debug.Log($"[NG Perf] frame: {draws.LastValue} draw calls, {batches.LastValue} batches, {setPass.LastValue} set-pass, {tris.LastValue / 1000}k tris");
        }

        /// <summary>Boot clock: started when the first camera is made, logged on its first frame.</summary>
        static System.Diagnostics.Stopwatch boot;
        static bool bootLogged;
        public static void BootStarted() { if (boot == null) boot = System.Diagnostics.Stopwatch.StartNew(); }
        public static void FirstFrame()
        {
            if (bootLogged || boot == null) return;
            bootLogged = true;
            Debug.Log($"[NG Perf] boot: {boot.Elapsed.TotalSeconds:0.00} s from the camera's creation to its first frame (city build included)");
        }
    }
}
