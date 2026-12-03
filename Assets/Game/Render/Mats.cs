using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Every material in the game is a clone of one of the base materials NGBuild.Setup saves in
    /// Resources/Materials (so their shader variants are always in the build). Cached by key.
    /// </summary>
    public static class Mats
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Material baseLit, baseEmissive, baseTransparent, baseMapped, baseUnlit, baseFx;

        static Material Base(ref Material slot, string name)
        {
            if (slot != null) return slot;
            slot = Resources.Load<Material>("Materials/" + name);
            if (slot == null)
            {
                // Editor before Setup ran: fall back to the shader directly.
                var sh = Shader.Find(name == "NGUnlit" ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
                slot = new Material(sh);
                if (name == "NGLitEmissive" || name == "NGLitMapped") slot.EnableKeyword("_EMISSION");
            }
            return slot;
        }

        public static Material Lit(string key, Color color, float smooth = 0.5f, float metal = 0f)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(Base(ref baseLit, "NGLit")) { name = key };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            cache[key] = m; Perf.Note(PerfCause.Material);
            // Matte-ish colours only: glossy paint and polished metal keep their own material (their highlights).
            if (smooth <= 0.62f && metal <= 0.85f) plain.Add(m);
            return m;
        }

        static readonly HashSet<Material> plain = new HashSet<Material>();
        static Material plainCity;

        /// <summary>Round 6: an untextured opaque colour from Lit() with smoothness up to 0.62 (satin metals included: they
        /// fold as matte paint of their apparent colour) - the city's chunk baker folds these into one
        /// vertex-coloured sub-mesh (PlainCity) so a chunk's props and dressing cost a few draws instead of dozens.</summary>
        public static bool IsPlain(Material m) => m != null && plain.Contains(m);

        /// <summary>The city shader with a white map, no glass and no shop windows, painted wholly by the vertex
        /// colour: what merged plain colours draw with (one material for every chunk).</summary>
        public static Material PlainCity()
        {
            if (plainCity != null) return plainCity;
            plainCity = City("c.plainmerged");
            plainCity.SetTexture("_BaseMap", Texture2D.whiteTexture);
            plainCity.SetTexture("_DetailMap", Texture2D.blackTexture);
            plainCity.SetFloat("_TintAll", 1f);
            plainCity.SetFloat("_Interior", 0f);
            plainCity.SetFloat("_WetAffects", 0.35f);
            plainCity.SetFloat("_Smooth", 1f);
            plainCity.SetFloat("_Cells", 4f);
            return plainCity;
        }

        static Material vertexGlow;

        /// <summary>Round 11: neon whose colour comes from the vertex colour (the city shader with `_VertexGlow`), so one
        /// material lights every sign and strip of a merged mesh in its own colour. Falls back to a white glow.</summary>
        public static Material VertexGlow()
        {
            if (vertexGlow != null) return vertexGlow;
            var m = City("c.vertexglow");
            if (!m.HasProperty("_VertexGlow")) { vertexGlow = Glow("c.vertexglow.fallback", Color.white, new Color(2.2f, 2.0f, 2.2f), 0.5f); return vertexGlow; }
            m.SetTexture("_BaseMap", Texture2D.whiteTexture);
            m.SetTexture("_DetailMap", Texture2D.blackTexture);
            m.SetFloat("_TintAll", 1f);
            m.SetFloat("_Interior", 0f);
            m.SetFloat("_WetAffects", 0f);
            m.SetFloat("_Smooth", 0.6f);
            m.SetFloat("_Cells", 4f);
            m.SetFloat("_VertexGlow", 1.15f);   // bright enough to bloom, low enough that the shop colour survives the tone curve
            vertexGlow = m;
            return m;
        }

        public static Material Glow(string key, Color color, Color emission, float smooth = 0.6f)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(Base(ref baseEmissive, "NGLitEmissive")) { name = key };
            m.SetColor("_BaseColor", color);
            m.SetColor("_EmissionColor", emission);
            m.SetFloat("_Smoothness", smooth);
            m.EnableKeyword("_EMISSION");
            cache[key] = m; Perf.Note(PerfCause.Material);
            return m;
        }

        public static Material Clear(string key, Color color, float smooth = 0.95f, float metal = 0f)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(Base(ref baseTransparent, "NGLitTransparent")) { name = key };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            cache[key] = m; Perf.Note(PerfCause.Material);
            return m;
        }

        /// <summary>Albedo + emission maps (building facades with lit windows).</summary>
        public static Material Mapped(string key, Texture2D albedo, Texture2D emission, Color emissionTint, float smooth = 0.4f)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(Base(ref baseMapped, "NGLitMapped")) { name = key };
            m.SetTexture("_BaseMap", albedo);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_EmissionMap", emission);
            m.SetColor("_EmissionColor", emissionTint);
            m.SetFloat("_Smoothness", smooth);
            m.EnableKeyword("_EMISSION");
            cache[key] = m; Perf.Note(PerfCause.Material);
            return m;
        }

        public static Material Flat(string key, Color color)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(Base(ref baseUnlit, "NGUnlit")) { name = key };
            m.SetColor("_BaseColor", color);
            cache[key] = m; Perf.Note(PerfCause.Material);
            return m;
        }

        static Material baseCity, baseWater;

        static Material Custom(ref Material slot, string resource, string shader, string fallback)
        {
            if (slot != null) return slot;
            slot = Resources.Load<Material>("Materials/" + resource);
            if (slot == null)
            {
                // Before NGBuild.Setup saved the base material (or a build without it): the shader itself, else Lit.
                var sh = Shader.Find(shader);
                if (sh == null || !sh.isSupported) sh = Shader.Find(fallback);
                slot = new Material(sh);
            }
            return slot;
        }

        /// <summary>The city atlas shader (NeonGetaway/City): walls, roofs, ground. Textures are set by CityAtlas.</summary>
        public static Material City(string key)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(Custom(ref baseCity, "NGCity", "NeonGetaway/City", "Universal Render Pipeline/Lit")) { name = key };
            cache[key] = m; Perf.Note(PerfCause.Material);
            return m;
        }

        /// <summary>The bay and the ocean (NeonGetaway/Water).</summary>
        public static Material WaterMat(string key)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(Custom(ref baseWater, "NGWater", "NeonGetaway/Water", "Universal Render Pipeline/Unlit")) { name = key };
            if (!m.HasProperty("_Deep")) m.SetColor("_BaseColor", new Color(0.03f, 0.1f, 0.14f));
            cache[key] = m; Perf.Note(PerfCause.Material);
            return m;
        }

        /// <summary>A cached material by key, or null (e.g. to make the city's roads wet).</summary>
        public static Material Find(string key) => cache.TryGetValue(key, out var m) ? m : null;

        /// <summary>
        /// Unlit, alpha-blended, vertex-coloured, depth-tested, no depth write: rain, smoke, sparks, skid marks, glows
        /// and light cones. A clone of the UI/Default material NGBuild.Setup saves (an always-included shader), with its
        /// GUI depth test switched to LessEqual so it sits in the 3D scene.
        /// </summary>
        public static Material Fx(string key, Color color, Texture texture = null, int queueOffset = 0)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            if (baseFx == null)
            {
                baseFx = Resources.Load<Material>("Materials/NGUI");
                if (baseFx == null) baseFx = new Material(Shader.Find("UI/Default"));
            }
            m = new Material(baseFx) { name = key };
            m.SetColor("_Color", color);
            if (texture != null) m.SetTexture("_MainTex", texture);
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            m.renderQueue = 3000 + queueOffset;
            cache[key] = m; Perf.Note(PerfCause.Material);
            return m;
        }

        static Material baseAtlas;

        /// <summary>Round 6: URP Lit drawing a swatch atlas - colour from `albedo`, metallic (R) and smoothness (A) from
        /// `metalGloss` (the vehicles' shared atlas: many plain parts, one draw). Cached by key.</summary>
        public static Material Atlas(string key, Texture2D albedo, Texture2D metalGloss)
        {
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(Base(ref baseAtlas, "NGLitAtlas")) { name = key };
            m.SetTexture("_BaseMap", albedo);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_MetallicGlossMap", metalGloss);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            cache[key] = m; Perf.Note(PerfCause.Material);
            return m;
        }

        static Material basePaint;

        /// <summary>A per-instance paint (cars have their own colours, so not cached by colour alone). Round 5: the
        /// NeonGetaway/Paint shader (clear coat, flake, pearl, dirt, rain beads); URP Lit if it's missing.</summary>
        public static Material Paint(Color color, float smooth = 0.72f, float metal = 0.06f)
        {
            var m = new Material(Custom(ref basePaint, "NGPaint", "NeonGetaway/Paint", "Universal Render Pipeline/Lit")) { name = "paint" };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }
    }
}
