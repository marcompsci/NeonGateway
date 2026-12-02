using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 8: compile shaders and build GPU pipeline states behind the loading screen, so the first sight of rain,
    /// neon, a room interior or a boat doesn't stall a frame. Metal builds a pipeline state the first time a shader
    /// variant is drawn with a given mesh layout and render target; that is what the device's unexplained hitches
    /// usually are. Three layers, cheapest first, each one step per frame of the staged boot:
    ///  1. The pipeline states this phone recorded in earlier sessions (a GraphicsStateCollection traced while playing
    ///     and saved to Application.persistentDataPath/ng_pso.graphicsstate on pause and every few minutes) are
    ///     warmed up progressively. The trace continues through the session, so each session covers what the last
    ///     one saw (night, rain, the marina...). Player only.
    ///  2. The ShaderVariantCollection NGBuild.Setup builds from the game's base materials and their keyword sets
    ///     (Resources/NGShaderVariants) compiles those variants.
    ///  3. A draw rig: one tiny copy of every distinct material (shader + keywords + blend state) the boot has made -
    ///     the city, cars, a person, every room interior and both boats are built first - drawn with a real mesh in
    ///     front of the real camera for a few frames (one with an extra point light, for the lamp-lit night variants),
    ///     so real pipeline states are built for the real render targets. The loading screen covers it.
    /// </summary>
    public static class ShaderPrewarm
    {
        public const string TraceFile = "ng_pso.graphicsstate";
        public static bool Ran { get; private set; }
        public static int Materials { get; private set; }
        public static int Draws { get; private set; }
        public static int SvcVariants { get; private set; }
        public static int TraceStates { get; private set; }
        public static int TraceWarmed { get; private set; }
        public static double Ms { get; private set; }
        public static string TraceNote { get; private set; } = "not started";
        static GraphicsStateCollection trace;
        static int savedStates;
        static bool reported;

        public static string TracePath => Path.Combine(Application.persistentDataPath, TraceFile);

        struct Item { public Mesh Mesh; public int Sub; public Material Mat; }

        /// <summary>The boot steps (one frame each). `scratch`: a parent for the warm-up light.</summary>
        public static IEnumerable<string> Steps(Camera cam, Transform scratch)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (!reported) { reported = true; PerfLog.Sections += Report; }

            // 1. Pipeline states recorded on this phone.
            if (!Application.isEditor)
            {
                trace = new GraphicsStateCollection();
                bool loaded = false;
                try { loaded = File.Exists(TracePath) && trace.LoadFromFile(TracePath); }
                catch (System.Exception e) { TraceNote = "load failed: " + e.Message; }
                if (loaded)
                {
                    TraceStates = trace.totalGraphicsStateCount;
                    var start = clock.Elapsed.TotalSeconds;
                    while (!trace.isWarmedUp && clock.Elapsed.TotalSeconds - start < 6.0)
                    {
                        var h = trace.WarmUpProgressively(48, default);
                        Perf.Note(PerfCause.ShaderWarm);
                        yield return "Warming up shaders";
                        h.Complete();
                    }
                    TraceWarmed = trace.completedWarmupCount;
                    TraceNote = $"warmed {TraceWarmed}/{TraceStates} recorded states{(trace.isWarmedUp ? "" : " (stopped at the time limit)")}";
                }
                else TraceNote = "no recorded states yet (first session on this phone)";
            }
            else TraceNote = "editor (not recorded)";

            // 2. The variants NGBuild collected.
            // Round 10 fix: not on Metal. A variant collection warms pipelines without knowing the render target, so
            // Metal builds them with no pixel formats: the iOS simulator's always-on validation aborts the app at boot
            // ("No valid pixelFormats set"), and on a phone those pipelines are never the ones the game uses. Steps 1 and
            // 3 warm real pipeline states on Metal.
            var svc = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Metal ? null : Resources.Load<ShaderVariantCollection>("NGShaderVariants");
            if (svc != null)
            {
                SvcVariants = svc.variantCount;
                var start = clock.Elapsed.TotalSeconds;
                while (!svc.WarmUpProgressively(24) && clock.Elapsed.TotalSeconds - start < 4.0)
                {
                    Perf.Note(PerfCause.ShaderWarm);
                    yield return "Warming up shaders";
                }
            }

            // 3. Draw every distinct material once with a real mesh, in front of the camera.
            var items = Collect();
            Materials = items.Count;
            Light extra = null;
            if (scratch != null)
            {
                var go = new GameObject("PrewarmLight");
                go.transform.SetParent(scratch, false);
                extra = go.AddComponent<Light>();
                extra.type = LightType.Point;
                extra.range = 6f;
                extra.intensity = 1f;
                extra.shadows = LightShadows.None;
                extra.enabled = false;
            }
            for (int frame = 0; frame < 3; frame++)
            {
                if (extra != null && cam != null)
                {
                    extra.transform.position = cam.transform.position + cam.transform.forward * 3f;
                    extra.enabled = frame == 1;
                }
                DrawAll(items, cam);
                Perf.Note(PerfCause.ShaderWarm);
                yield return "Warming up shaders";
            }
            if (extra != null) { if (Application.isPlaying) Object.Destroy(extra.gameObject); else Object.DestroyImmediate(extra.gameObject); }
            Ran = true;
            Ms = clock.Elapsed.TotalMilliseconds;
            Debug.Log($"[NG Perf] shader prewarm: {Materials} materials drawn ({Draws} draws), {SvcVariants} collection variants, trace {TraceNote}, {Ms:0} ms");
        }

        /// <summary>Begins (or continues) recording the pipeline states this session uses. Player only.</summary>
        public static void BeginTrace()
        {
            if (Application.isEditor) return;
            try
            {
                trace ??= new GraphicsStateCollection();
                if (!trace.isTracing && !trace.BeginTrace()) TraceNote += "; tracing unavailable";
            }
            catch (System.Exception e) { TraceNote += "; trace failed: " + e.Message; }
        }

        /// <summary>Saves the recorded states if there are new ones (pause, quit, every few minutes).</summary>
        public static void SaveTrace()
        {
            if (trace == null || Application.isEditor) return;
            try
            {
                int n = trace.totalGraphicsStateCount;
                if (n <= savedStates) return;
                if (trace.SaveToFile(TracePath)) savedStates = n;
                Perf.Note(PerfCause.FileWrite);
            }
            catch (System.Exception e) { Debug.LogWarning("[NG Perf] could not save the shader trace: " + e.Message); }
        }

        static bool Skip(Shader s)
        {
            if (s == null || !s.isSupported) return true;
            var n = s.name;
            return n.StartsWith("UI/") || n.StartsWith("Hidden/") || n.StartsWith("Sprites/") || n.StartsWith("GUI/")
                || n.StartsWith("Legacy") || n.StartsWith("TextMeshPro") || n.StartsWith("Skybox/");
        }

        /// <summary>What makes two materials need different pipeline states: shader, keywords, queue and blend/cull/z.</summary>
        static string KeyOf(Material m)
        {
            var sb = new StringBuilder(96);
            sb.Append(m.shader.name).Append('|').Append(m.renderQueue);
            foreach (var k in m.shaderKeywords) sb.Append('|').Append(k);
            foreach (var p in BlendProps) if (m.HasProperty(p)) sb.Append('|').Append(m.GetFloat(p));
            return sb.ToString();
        }
        static readonly string[] BlendProps = { "_SrcBlend", "_DstBlend", "_ZWrite", "_Cull", "_Surface", "_AlphaClip" };

        static readonly List<Material> mats = new List<Material>();

        static List<Item> Collect()
        {
            var seen = new HashSet<string>();
            var items = new List<Item>();
            // Every renderer the boot made (inactive ones too: rooms, pooled spares, boats), with its own mesh.
            foreach (var r in Resources.FindObjectsOfTypeAll<Renderer>())
            {
                if (r == null || !r.gameObject.scene.IsValid()) continue;   // assets and previews aren't drawn
                Mesh mesh = r is MeshRenderer mr ? mr.GetComponent<MeshFilter>()?.sharedMesh
                          : r is SkinnedMeshRenderer sk ? sk.sharedMesh : null;
                if (mesh == null) continue;
                mats.Clear();
                r.GetSharedMaterials(mats);
                for (int i = 0; i < mats.Count; i++)
                {
                    var m = mats[i];
                    if (m == null || Skip(m.shader)) continue;
                    if (!seen.Add(KeyOf(m) + (r is SkinnedMeshRenderer ? "|skin" : ""))) continue;
                    items.Add(new Item { Mesh = mesh, Sub = Mathf.Min(i, mesh.subMeshCount - 1), Mat = m });
                }
            }
            // Materials made but not on a renderer yet: drawn on a cube.
            Mesh cube = null;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || Skip(m.shader) || !seen.Add(KeyOf(m))) continue;
                if (cube == null) cube = Cube();
                items.Add(new Item { Mesh = cube, Sub = 0, Mat = m });
            }
            return items;
        }

        static Mesh cubeMesh;
        static Mesh Cube()
        {
            if (cubeMesh != null) return cubeMesh;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cubeMesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return cubeMesh;
        }

        static void DrawAll(List<Item> items, Camera cam)
        {
            if (cam == null) return;
            var t = cam.transform;
            var origin = t.position + t.forward * 4f;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                // A tiny copy on a small grid in the middle of the view (the loading screen is drawn over it).
                var at = origin + t.right * ((i % 16) - 7.5f) * 0.05f + t.up * ((i / 16 % 16) - 7.5f) * 0.05f;
                var b = it.Mesh.bounds;
                float s = 0.02f / Mathf.Max(0.01f, b.size.magnitude);
                var matrix = Matrix4x4.TRS(at - t.rotation * (b.center * s), t.rotation, Vector3.one * s);
                var rp = new RenderParams(it.Mat)
                {
                    camera = cam,
                    layer = 0,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                    worldBounds = new Bounds(at, Vector3.one),
                };
                try { Graphics.RenderMesh(rp, it.Mesh, it.Sub, matrix); Draws++; }
                catch (System.Exception) { }
            }
        }

        static void Report(StringBuilder r)
        {
            r.AppendLine();
            r.AppendLine(Ran ? $"Shader prewarm: {Materials} distinct materials drawn ({Draws} draws over 3 frames), {SvcVariants} collection variants, recorded states: {TraceNote}; {Ms:0} ms at boot"
                             : "Shader prewarm: did not run");
            if (trace != null)
                r.AppendLine($"  trace now {trace.totalGraphicsStateCount} states ({(trace.isTracing ? "recording" : "not recording")}), {savedStates} saved to {TraceFile}");
        }
    }
}
