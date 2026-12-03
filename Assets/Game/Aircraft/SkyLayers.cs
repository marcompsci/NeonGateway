using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: the sky at altitude.
    /// * Clouds: three layers (≈260 m, 430 m, 680 m) of soft billboard puffs (one batched mesh, one draw), laid out on
    ///   a world grid so they stay put as you fly; each cell holds a small cluster, lit from above (bright crowns, grey
    ///   bellies), warm at golden hour. Fly into one and the view whites out; above them they're a floor of cotton.
    /// * Haze: atmospheric perspective that thins with height (fog pushed far out and tinted to the horizon colour), the
    ///   far clip opened up so the whole region is visible below.
    /// * Sun glare: a warm bloom sprite on the sun and a few faint ghosts toward the screen centre when you look near it.
    /// * Far terrain: until the map work's far terrain exists (<see cref="UseFallbackTerrain"/>), a large low-poly
    ///   coast - ocean to the west, rolling hills to the east rising into a snowy range - around Port Aurora, flattened
    ///   under the city; shown only from the air.
    /// Everything is built once; the per-frame work is the cloud batch (≤ 480 quads), no allocation.
    /// </summary>
    public sealed class SkyLayers
    {
        /// <summary>The map work turns this off once its far terrain covers the state.</summary>
        public static bool UseFallbackTerrain = true;

        readonly Transform root;
        readonly GlowSprites clouds, glare;
        readonly GameObject terrain, sea;
        public float Altitude { get; private set; }
        /// <summary>0..1: how far inside a cloud the camera is (white-out).</summary>
        public float InCloud { get; private set; }
        public int CloudsDrawn { get; private set; }
        public bool Active { get; private set; }
        float savedView = -1f, savedFog = 1f;
        float savedFar = -1f;

        static readonly float[] LayerY = { 260f, 430f, 680f };
        static readonly float[] LayerCell = { 230f, 300f, 380f };
        const int Reach = 4;   // cells each way

        public SkyLayers(Transform parent)
        {
            root = new GameObject("SkyLayers").transform;
            root.SetParent(parent, false);
            clouds = new GlowSprites(root, "Clouds", 480, Mats.Fx("fx.cloud", Color.white, CloudTexture(), 1));
            glare = new GlowSprites(root, "SunGlare", 6, Mats.Fx("fx.glare", Color.white, Textures.SoftDot(), 9));
            terrain = BuildTerrain(root);
            sea = BuildSea(root);
            terrain.SetActive(false);
            sea.SetActive(false);
        }

        static Texture2D cloudTex;

        /// <summary>A puffy cloud: overlapping soft blobs, lit from the top-left, alpha soft at the rim.</summary>
        public static Texture2D CloudTexture()
        {
            if (cloudTex != null) return cloudTex;
            const int N = 128;
            cloudTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "fx.cloud", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            var blobs = new Vector3[] { new Vector3(0.5f, 0.45f, 0.3f), new Vector3(0.32f, 0.42f, 0.22f), new Vector3(0.68f, 0.43f, 0.24f),
                                        new Vector3(0.42f, 0.6f, 0.2f), new Vector3(0.6f, 0.62f, 0.18f), new Vector3(0.22f, 0.36f, 0.15f), new Vector3(0.8f, 0.36f, 0.14f) };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                    float d = 0f, top = 0f;
                    foreach (var b in blobs)
                    {
                        float k = 1f - Mathf.Sqrt((u - b.x) * (u - b.x) + (v - b.y) * (v - b.y) * 1.4f) / b.z;
                        if (k > 0f) { d = Mathf.Max(d, k); top = Mathf.Max(top, (v - b.y) / b.z); }
                    }
                    float a = Mathf.Clamp01(d * 2.2f);
                    a *= Mathf.Clamp01(v * 3f);        // flat-ish base
                    float shade = Mathf.Lerp(0.68f, 1f, Mathf.Clamp01(0.5f + top * 0.8f));
                    float n = Mathf.PerlinNoise(u * 9f, v * 9f) * 0.12f;
                    px[y * N + x] = new Color32((byte)(255 * Mathf.Clamp01(shade + n * 0.3f)), (byte)(255 * Mathf.Clamp01(shade + n * 0.3f)),
                                                (byte)(255 * Mathf.Clamp01(shade * 1.03f + n * 0.3f)), (byte)(255 * a * (0.85f + n)));
                }
            cloudTex.SetPixels32(px);
            cloudTex.Apply(true, true);
            return cloudTex;
        }

        // MARK: Fallback far terrain

        /// <summary>Port Aurora's extent in metres (x east, z north).</summary>
        static UnityEngine.Rect City => new UnityEngine.Rect(-200f, -200f, District.PortAurora.Cols * 10f + 400f, District.PortAurora.Rows * 10f + 400f);

        static bool SeaNear(float x, float z) => FallbackIsSea(x - 250f, z);

        /// <summary>Open sea on the fallback map (west of the coast line).</summary>
        public static bool FallbackIsSea(float x, float z) => x < -400f + 260f * Mathf.Sin(z * 0.0009f) + 120f * Mathf.Sin(z * 0.0031f + 1.3f);

        /// <summary>The fallback land's height (metres; below zero is sea).</summary>
        public static float FallbackHeight(float x, float z)
        {
            // Coastline: ocean west of x ≈ -400 (wiggling), land east; a bay notch to the north-east of the city.
            float coast = -400f + 260f * Mathf.Sin(z * 0.0009f) + 120f * Mathf.Sin(z * 0.0031f + 1.3f);
            float land = (x - coast) / 600f;
            if (land < 0f) return -8f;
            float hills = 40f * Mathf.PerlinNoise(x * 0.0007f + 3.1f, z * 0.0007f + 7.4f) + 25f * Mathf.PerlinNoise(x * 0.002f, z * 0.002f);
            float range = Mathf.Clamp01((x - 9000f) / 5000f);
            float mountains = range * (700f * Mathf.PerlinNoise(x * 0.00045f + 11f, z * 0.0006f + 2f) + 400f);
            float h = Mathf.Min(1f, land) * (hills + mountains);
            // Flat (and under the street) around the city.
            var c = City;
            float dx = Mathf.Max(c.xMin - x, 0f, x - c.xMax), dz = Mathf.Max(c.yMin - z, 0f, z - c.yMax);
            float near = Mathf.Sqrt(dx * dx + dz * dz);
            if (near < 600f) h = Mathf.Lerp(-3f, h, Mathf.Clamp01(near / 600f));
            return h;
        }

        static GameObject BuildTerrain(Transform parent)
        {
            const int N = 96;
            const float Size = 36000f;
            var origin = new Vector3(600f - Size * 0.35f, 0f, 320f - Size * 0.5f);
            var verts = new Vector3[(N + 1) * (N + 1)];
            var uvs = new Vector2[verts.Length];
            for (int j = 0; j <= N; j++)
                for (int i = 0; i <= N; i++)
                {
                    float x = origin.x + Size * i / N, z = origin.z + Size * j / N;
                    float h = FallbackHeight(x, z);
                    verts[j * (N + 1) + i] = new Vector3(x, h < 0f ? h - 4f : h, z);
                    uvs[j * (N + 1) + i] = new Vector2((float)i / N, (float)j / N);
                }
            var tris = new int[N * N * 6];
            int t = 0;
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int a = j * (N + 1) + i, b = a + 1, c = a + N + 1, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            var mesh = new Mesh { name = "FarTerrain(fallback)", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = verts; mesh.uv = uvs; mesh.triangles = tris;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            // Colour map: beach, dry grass, oak hills, rock, snow.
            const int T = 256;
            var tex = new Texture2D(T, T, TextureFormat.RGBA32, true) { name = "farterrain.colour", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[T * T];
            for (int j = 0; j < T; j++)
                for (int i = 0; i < T; i++)
                {
                    float x = origin.x + Size * (i + 0.5f) / T, z = origin.z + Size * (j + 0.5f) / T;
                    float h = FallbackHeight(x, z);
                    float n = Mathf.PerlinNoise(x * 0.004f, z * 0.004f);
                    Color c = h < 0f ? new Color(0.05f, 0.18f, 0.25f)
                            : h < 6f && SeaNear(x, z) ? new Color(0.78f, 0.72f, 0.56f)
                            : h < 6f ? Color.Lerp(new Color(0.5f, 0.52f, 0.3f), new Color(0.36f, 0.42f, 0.24f), n)
                            : h < 120f ? Color.Lerp(new Color(0.62f, 0.56f, 0.32f), new Color(0.3f, 0.36f, 0.2f), n)
                            : h < 520f ? Color.Lerp(new Color(0.26f, 0.32f, 0.2f), new Color(0.45f, 0.42f, 0.38f), Mathf.Clamp01((h - 120f) / 400f))
                            : Color.Lerp(new Color(0.55f, 0.53f, 0.5f), new Color(0.93f, 0.94f, 0.96f), Mathf.Clamp01((h - 520f) / 250f));
                    px[j * T + i] = c;
                }
            tex.SetPixels32(px); tex.Apply(true, true);
            var go = new GameObject("FarTerrain(fallback)");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mat = Mats.Lit("farterrain", Color.white, 0.1f, 0f);
            mat.SetTexture("_BaseMap", tex);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        static GameObject BuildSea(Transform parent)
        {
            var go = new GameObject("FarSea(fallback)");
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = "FarSea" };
            const float R = 40000f;
            mesh.vertices = new[] { new Vector3(-R, -0.6f, -R), new Vector3(-R, -0.6f, R), new Vector3(R, -0.6f, R), new Vector3(R, -0.6f, -R) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.Lit("farsea", new Color(0.04f, 0.16f, 0.24f), 0.92f, 0f);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // MARK: Per frame

        static float Hash(int x, int z, int k)
        {
            uint h = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(k * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xFFFF) / 65535f;
        }

        /// <summary>Call after the camera is placed. `on` shows the sky layers (flying, the overlook, a sky shot).</summary>
        public void Tick(Camera cam, Atmosphere sky, bool on, float hour, float dt)
        {
            var at = cam.transform.position;
            Altitude = at.y;
            Active = on;
            bool show = on && Altitude > 25f;
            bool land = show && UseFallbackTerrain;
            if (terrain.activeSelf != land) terrain.SetActive(land);
            if (sea.activeSelf != land) sea.SetActive(land);
            if (!show)
            {
                clouds.Begin(cam); clouds.End();
                glare.Begin(cam); glare.End();
                InCloud = 0f;
                CloudsDrawn = 0;
                if (savedFar > 0f) { cam.farClipPlane = savedFar; savedFar = -1f; }
                if (savedView > 0f && sky != null) { sky.ViewDistance = savedView; sky.FogScale = savedFog; savedView = -1f; }
                if (sky != null) sky.Altitude = 0f;
                return;
            }
            if (savedFar < 0f) savedFar = cam.farClipPlane;
            // Round 11: see further the higher you fly (the whole state is low-poly far terrain; the haze hides the edge).
            cam.farClipPlane = Mathf.Max(savedFar, Mathf.Min(9000f + Altitude * 10f, 25000f));
            // Round 9 integration: let the fog open up with height so the state below is visible.
            if (sky != null)
            {
                if (savedView < 0f) { savedView = sky.ViewDistance; savedFog = sky.FogScale; }
                sky.ViewDistance = cam.farClipPlane;
                sky.FogScale = savedFog * Mathf.Lerp(1f, 4f, Mathf.Clamp01((Altitude - 25f) / 600f));
                sky.Altitude = Altitude;
            }
            float night = sky != null ? sky.Night : 0f;
            float golden = Mathf.Clamp01(1f - Mathf.Abs(hour - 18.6f) / 1.6f) + Mathf.Clamp01(1f - Mathf.Abs(hour - 6.6f) / 1.4f);
            var lit = Color.Lerp(new Color(1f, 1f, 1f), new Color(1f, 0.8f, 0.6f), golden);
            lit = Color.Lerp(lit, new Color(0.22f, 0.24f, 0.32f), night);
            // Clouds.
            clouds.Begin(cam);
            InCloud = 0f;
            int drawn = 0;
            for (int l = 0; l < LayerY.Length; l++)
            {
                float cell = LayerCell[l];
                int cx = Mathf.FloorToInt(at.x / cell), cz = Mathf.FloorToInt(at.z / cell);
                for (int j = -Reach; j <= Reach; j++)
                    for (int i = -Reach; i <= Reach; i++)
                    {
                        int gx = cx + i, gz = cz + j;
                        float cover = Hash(gx, gz, l);
                        if (cover < 0.35f) continue;   // gaps between the clouds
                        int puffs = 2 + (int)(cover * 3f);
                        for (int k = 0; k < puffs; k++)
                        {
                            float ox = (Hash(gx, gz, l * 10 + k + 1) - 0.5f) * cell * 0.7f;
                            float oz = (Hash(gz, gx, l * 10 + k + 5) - 0.5f) * cell * 0.7f;
                            float size = cell * (0.35f + 0.35f * Hash(gx + k, gz - k, l + 9));
                            var p = new Vector3(gx * cell + cell * 0.5f + ox, LayerY[l] + (Hash(gx, gz + k, l + 3) - 0.5f) * 40f + k * 6f, gz * cell + cell * 0.5f + oz);
                            float d = (p - at).magnitude;
                            float fade = Mathf.Clamp01((cell * Reach - d) / (cell * 1.2f));
                            if (fade <= 0f) continue;
                            if (d < size * 0.45f) InCloud = Mathf.Max(InCloud, 1f - d / (size * 0.45f));
                            float near = Mathf.Clamp01((d - size * 0.3f) / (size * 0.6f));   // thin out right up close
                            var c = lit * (0.92f + 0.08f * k / puffs);
                            c.a = 0.82f * fade * near;
                            clouds.Add(p, size, c);
                            drawn++;
                        }
                    }
            }
            clouds.End();
            CloudsDrawn = drawn;
            // Haze: thinner with height; white-out inside a cloud.
            // Round 11 integration: the sky (Atmosphere) now sets the altitude haze itself (clear below, tens of km to the
            // horizon); this older round-9 haze is only a floor when there's no sky, so it no longer caps the view at 9.5 km.
            if (sky == null || sky.Altitude <= 40f)
            {
                float alt01 = Mathf.Clamp01(Altitude / 600f);
                RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, 400f + 900f * alt01, alt01);
                RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, 3500f + 6000f * alt01, alt01);
            }
            if (InCloud > 0f)
            {
                RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, lit * 0.95f, InCloud);
                RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, 0f, InCloud);
                RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, 40f, InCloud);
            }
            // Sun glare.
            glare.Begin(cam);
            if (sky != null && sky.Sun != null && night < 0.6f)
            {
                var toSun = -sky.Sun.transform.forward;
                float facing = Vector3.Dot(cam.transform.forward, toSun);
                if (toSun.y > -0.05f && facing > 0.2f)
                {
                    float k = Mathf.Pow(Mathf.Clamp01((facing - 0.2f) / 0.8f), 3f) * (1f - InCloud);
                    var warm = Color.Lerp(new Color(1f, 0.95f, 0.85f), new Color(1f, 0.7f, 0.4f), golden);
                    var sunAt = at + toSun * 1500f;
                    glare.Add(sunAt, 420f, new Color(warm.r, warm.g, warm.b, 0.55f * k));
                    var centre = at + cam.transform.forward * 1500f;
                    for (int g = 1; g <= 4; g++)
                    {
                        var p = Vector3.Lerp(sunAt, centre, g * 0.35f);
                        glare.Add(p, 40f + 30f * g, new Color(warm.r, warm.g * 0.9f, warm.b, 0.08f * k));
                    }
                }
            }
            glare.End();
        }
    }
}
