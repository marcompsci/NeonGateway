using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phase 17) weather touches beside WeatherView's rain: puddle splashes (tiny droplets kicked up off the wet
    /// street around the camera, more in a storm) and heatwave shimmer (a few faint, wobbling bands of warm haze lying low
    /// over the road ahead). One particle mesh and five quads; nothing allocates per frame.
    /// </summary>
    public sealed class FestivalWeather
    {
        readonly FxParticles splashes;
        readonly Transform[] bands = new Transform[5];
        readonly Material shimmerMat;
        readonly Transform rig;
        uint rng = 0xBEEF5u;
        float emit, time;
        public int SplashesAlive => splashes.Alive;
        public float ShimmerAlpha { get; private set; }

        float R() { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return (rng & 0xFFFFFF) / 16777216f; }

        public FestivalWeather(Transform parent)
        {
            rig = new GameObject("Round8Weather").transform;
            rig.SetParent(parent, false);
            splashes = new FxParticles(rig, "PuddleSplashes", 260, Mats.Fx("r8.splash", new Color(0.8f, 0.85f, 0.95f, 0.75f), Textures.Streak(), 11), 9.8f, 0.3f, true);
            shimmerMat = Mats.Fx("r8.shimmer", new Color(1f, 0.93f, 0.8f, 0f), BandTexture(), 3);
            var quad = QuadMesh();
            for (int i = 0; i < bands.Length; i++)
            {
                var go = new GameObject("Shimmer" + i);
                go.transform.SetParent(rig, false);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = shimmerMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                bands[i] = go.transform;
                go.SetActive(false);
            }
        }

        static Texture2D BandTexture()
        {
            const int W = 64, H = 32;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "r8.band", wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = (y + 0.5f) / H;
                    float edge = Mathf.Sin(v * Mathf.PI);                       // soft top and bottom
                    float ripple = 0.65f + 0.35f * Mathf.Sin((x / (float)W) * Mathf.PI * 6f + v * 9f);
                    px[y * W + x] = new Color32(255, 255, 255, (byte)(edge * edge * ripple * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        static Mesh QuadMesh()
        {
            var m = new Mesh { name = "shimmerQuad" };
            m.vertices = new[] { new Vector3(-0.5f, 0, 0), new Vector3(-0.5f, 1, 0), new Vector3(0.5f, 1, 0), new Vector3(0.5f, 0, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(3, 1), new Vector2(3, 0) };
            m.colors32 = new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            m.bounds = new Bounds(new Vector3(0, 0.5f, 0), new Vector3(1, 1, 0.2f));
            return m;
        }

        /// <summary>Per frame. `wet` 0…1 and raining; `storm` 0…1 (more splashes, blown sideways); `heat` 0…1.</summary>
        public void Tick(float dt, Camera cam, float wet, bool raining, float storm, float heat, bool reducedMotion)
        {
            time += dt;
            var cp = cam.transform.position;
            if (raining && wet > 0.5f && dt > 0f)
            {
                emit += dt * (40f + 90f * storm) * wet;
                var wind = new Vector3(storm * 2.5f, 0, storm * 1.0f);
                while (emit >= 1f)
                {
                    emit -= 1f;
                    float a = R() * Mathf.PI * 2f, d = 2f + R() * 14f;
                    var at = new Vector3(cp.x + Mathf.Cos(a) * d, 0.05f, cp.z + Mathf.Sin(a) * d);
                    at.y = 0.03f + WorldGround.Height(at) + (District.PortAurora.Tile(Units.ToSim(at)) is TileKind k && (k == TileKind.Sidewalk || k == TileKind.Plaza) ? CityBuilder.Kerb : 0f);
                    for (int j = 0; j < 2; j++)
                        splashes.Emit(at, new Vector3((R() - 0.5f) * 1.2f, 1.4f + R() * 1.3f, (R() - 0.5f) * 1.2f) + wind, 0.22f + R() * 0.1f, 0.025f, 0.015f, new Color(0.85f, 0.9f, 1f, 0.8f));
                }
            }
            splashes.Tick(dt, cam);

            // Shimmer: low bands 16-48 m ahead, wobbling; none with reduced motion's still bands... just fainter.
            float target = heat * 0.085f * (reducedMotion ? 0.6f : 1f);
            ShimmerAlpha = Mathf.MoveTowards(ShimmerAlpha, target, dt * 0.05f);
            bool show = ShimmerAlpha > 0.003f;
            var f = cam.transform.forward; f.y = 0;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            f.Normalize();
            for (int i = 0; i < bands.Length; i++)
            {
                if (bands[i].gameObject.activeSelf != show) bands[i].gameObject.SetActive(show);
                if (!show) continue;
                float dist = 16f + i * 8f;
                float wob = reducedMotion ? 0f : Mathf.Sin(time * (1.3f + i * 0.37f) + i) * 0.25f;
                var at = cp + f * dist + new Vector3(0, 0, 0);
                at.y = 0.15f + WorldGround.Height(at);
                bands[i].SetPositionAndRotation(at, Quaternion.LookRotation(f));
                bands[i].localScale = new Vector3(22f + i * 6f, 0.9f + 0.2f * i + wob, 1f);
            }
            if (show) shimmerMat.color = new Color(1f, 0.93f, 0.8f, ShimmerAlpha);
        }

        public void Clear()
        {
            splashes.Clear();
            ShimmerAlpha = 0f;
            for (int i = 0; i < bands.Length; i++) bands[i].gameObject.SetActive(false);
        }
    }
}
