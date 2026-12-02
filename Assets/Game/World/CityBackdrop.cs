using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Everything beyond the streets: golden hills rolling up behind the city (dry grass with dark oak in the folds),
    /// blue mountains further out, the far shore across the bay with its own skyline, and the Dawnline Bridge, an
    /// original long suspension bridge (two stepped towers with a single diamond brace, verdigris-grey steel, a
    /// truss deck, a necklace of lights at night) spanning from a headland south of Sundial Beach to the far shore.
    /// Also the marine layer: low fog banks over the bay and the ocean that come in at dawn and burn off by noon.
    /// </summary>
    public sealed partial class CityBuilder
    {
        Material bridgeSteel, bridgeDeck, bridgeLights, farCity, fogMat;
        readonly List<Transform> fogBanks = new List<Transform>();
        Transform backdropRoot;

        /// <summary>Morning marine layer, 0 (clear) … 1 (thick), set by Atmosphere from the hour.</summary>
        public static float MarineLayer;

        static float Noise(float x, float z) => Mathf.PerlinNoise(x * 0.0021f + 17.3f, z * 0.0021f + 5.1f);
        static float Fbm(float x, float z)
        {
            return 0.55f * Mathf.PerlinNoise(x * 0.0016f + 3.1f, z * 0.0016f + 7.7f)
                 + 0.3f * Mathf.PerlinNoise(x * 0.0045f + 11.2f, z * 0.0045f + 2.3f)
                 + 0.15f * Mathf.PerlinNoise(x * 0.012f + 1.7f, z * 0.012f + 9.4f);
        }

        void Backdrop()
        {
            MakeCoastMaterials();
            backdropRoot = new GameObject("Backdrop").transform;
            backdropRoot.SetParent(root, false);
            bridgeSteel = Mats.Lit("b.bridge", new Color(0.44f, 0.56f, 0.54f), 0.45f, 0.5f);
            bridgeDeck = Mats.Lit("b.deck", new Color(0.3f, 0.33f, 0.34f), 0.3f, 0.4f);
            bridgeLights = Mats.Glow("b.lights", new Color(1f, 0.95f, 0.8f), new Color(0.05f, 0.05f, 0.04f));
            NightGlow.Add((bridgeLights, new Color(0.05f, 0.05f, 0.04f), new Color(7f, 6.2f, 4.5f)));
            if (!StateAround) Hills();   // round 9: Solara State's terrain replaces the painted hills
            Bridge();
            if (!StateAround) FarShore();
            FogBanks();
            Distant();
        }

        /// <summary>A heightfield patch over [x0, x1] × [z0, z1] with `step` metre cells; height(x, z) &lt; -2 leaves a hole.</summary>
        void Terrain(string name, float x0, float z0, float x1, float z1, float step, System.Func<float, float, float> height, System.Func<float, float, float, Color32> colour)
        {
            int nx = Mathf.CeilToInt((x1 - x0) / step), nz = Mathf.CeilToInt((z1 - z0) / step);
            var hs = new float[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                    hs[i, j] = height(x0 + i * step, z0 + j * step);
            var b = new MeshBuilder();
            var mat = CityAtlas.Terrain;
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float h00 = hs[i, j], h01 = hs[i, j + 1], h11 = hs[i + 1, j + 1], h10 = hs[i + 1, j];
                    if (h00 < -2 && h01 < -2 && h11 < -2 && h10 < -2) continue;
                    float ax = x0 + i * step, az = z0 + j * step;
                    var p00 = new Vector3(ax, h00, az); var p01 = new Vector3(ax, h01, az + step);
                    var p11 = new Vector3(ax + step, h11, az + step); var p10 = new Vector3(ax + step, h10, az);
                    var cell = CityAtlas.DryGrass;
                    float us = 1f / (cell.Width * 6f);
                    // Two triangles with per-corner colours (oak in the folds, gold on the slopes).
                    b.Tri(mat, p00, p01, p11, new Vector2(p00.x, p00.z) * us, new Vector2(p01.x, p01.z) * us, new Vector2(p11.x, p11.z) * us, cell.Index, colour(p00.x, p00.y, p00.z));
                    b.Tri(mat, p00, p11, p10, new Vector2(p00.x, p00.z) * us, new Vector2(p11.x, p11.z) * us, new Vector2(p10.x, p10.z) * us, cell.Index, colour(p11.x, p11.y, p11.z));
                }
            b.Bake(name, backdropRoot, shadows: false, keepReadable: false);
            Vertices += b.VertexCount;
            Triangles += b.TriangleCount;
        }

        static Color32 HillColour(float x, float y, float z)
        {
            // Golden dry grass; darker oak woodland in the folds and on north-facing slopes; a hazier blue far off.
            float oak = Mathf.Clamp01((Mathf.PerlinNoise(x * 0.008f + 3f, z * 0.008f + 1f) - 0.58f) * 3.5f);
            float fold = Mathf.Clamp01((Noise(x * 3f, z * 3f) - 0.5f) * 2f);
            var gold = new Color(1.02f, 0.86f, 0.55f);
            var tan = new Color(0.86f, 0.72f, 0.48f);
            var oakC = new Color(0.36f, 0.42f, 0.26f);
            var c = Color.Lerp(gold, tan, fold);
            c = Color.Lerp(c, oakC, oak);
            return C(c.r, c.g, c.b, 1f);
        }

        void Hills()
        {
            float W = Width, D = Depth;
            // North: the hills climb from the edge of the city to ridges 150-250 m up, then the mountains.
            Terrain("HillsNorth", -1600f, D - 5f, W + 120f, D + 2600f, 40f, (x, z) =>
            {
                float zz = z - D;
                if (x > W - 40f && zz < 300f) return -5f;
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(zz / 900f));
                float h = 9f + rise * (110f + 160f * Fbm(x, z)) + Mathf.Clamp01((zz - 1300f) / 900f) * (260f + 340f * Fbm(x * 1.7f, z));
                // Ease the toe down to the city's edge (9 m at the rock row).
                if (zz < 40f) h = Mathf.Lerp(9f, h, zz / 40f);
                // The coast: the hills drop into the ocean east of the city.
                if (x > W - 60f) h -= (x - (W - 60f)) * 1.2f;
                return h;
            }, HillColour);
            // West: hills beyond the city's west edge, lower toward the bay.
            Terrain("HillsWest", -1600f, -40f, 0f, D + 5f, 40f, (x, z) =>
            {
                float xx = -x;
                float h = 8f + Mathf.SmoothStep(0, 1, Mathf.Clamp01(xx / 700f)) * (70f + 130f * Fbm(x, z));
                if (z < 90f) h -= (90f - z) * 0.8f;
                return h;
            }, HillColour);
            // The headland south of the beach, where the bridge lands.
            Terrain("Headland", W - 140f, -420f, W + 330f, -20f, 20f, (x, z) =>
            {
                float dx = (x - (W + 90f)) / 230f, dz = (z + 230f) / 190f;
                float r = Mathf.Sqrt(dx * dx + dz * dz);
                if (r > 1.15f) return -5f;
                return Mathf.Lerp(-4f, 38f + 18f * Fbm(x, z), Mathf.Clamp01((1.1f - r) * 2.2f));
            }, HillColour);
        }

        void FarShore()
        {
            float W = Width;
            // Hills along the far shore of the bay, with a low skyline at their feet.
            Terrain("FarShore", -1800f, -3400f, W + 1400f, -1650f, 60f, (x, z) =>
            {
                float shore = -1700f - 120f * Fbm(x * 0.7f, 3f);
                if (z > shore) return -5f;
                float d = shore - z;
                return Mathf.Min(6f + d * 0.25f, 30f + 220f * Fbm(x + 500f, z)) * Mathf.Clamp01(d / 60f + 0.2f);
            }, HillColour);
            var b = new MeshBuilder();
            for (int i = 0; i < 90; i++)
            {
                float x = -600f + i * 22f + Hash(i, 7) * 14f;
                float z = -1760f - Hash(i, 3) * 90f;
                float h = 12f + 70f * Mathf.Pow(Hash(i, 11), 2.4f) * (x > 200f && x < 900f ? 1.6f : 0.7f);
                float w = 10f + 16f * Hash(i, 13);
                var cell = Hash(i, 17) < 0.4f ? CityAtlas.Curtain : CityAtlas.Concrete;
                b.ABox(fac, cell, C(0.75f, 0.78f, 0.82f, Hash(i, 19)), new Vector3(x, 0, z - w), new Vector3(x + w, h, z), gnd, CityAtlas.RoofMembrane, C(0.6f, 0.6f, 0.6f));
            }
            b.Bake("FarSkyline", backdropRoot, shadows: false, keepReadable: false);
        }

        /// <summary>The Dawnline Bridge: original design, about 1.9 km, two 165 m towers.</summary>
        void Bridge()
        {
            float W = Width;
            var a = new Vector3(W + 110f, 0f, -330f);        // on the headland
            var e = new Vector3(W + 520f, 0f, -2050f);       // on the far shore
            var dir = (e - a); float len = dir.magnitude; dir /= len;
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            const float deckY = 62f, towerH = 165f, halfW = 14f;
            var b = new MeshBuilder();
            float yaw = Quaternion.LookRotation(dir).eulerAngles.y;
            // Deck: a stiffening truss under a roadway, approach viaducts on piers at both ends.
            for (float t = 0; t < len; t += 25f)
            {
                var p = a + dir * t;
                float y = DeckHeight(t, len, deckY);
                var q = a + dir * Mathf.Min(len, t + 25f);
                float y2 = DeckHeight(Mathf.Min(len, t + 25f), len, deckY);
                var mid = (p + q) * 0.5f + Vector3.up * ((y + y2) * 0.5f);
                b.OrientedBox(bridgeDeck, bridgeDeck, mid + Vector3.down * 7.5f, new Vector3(halfW * 2f, 7.5f, 25.2f), yaw);
                b.OrientedBox(bridgeSteel, bridgeDeck, mid, new Vector3(halfW * 2f + 1f, 1.2f, 25.2f), yaw);
                // Truss diagonals on both faces.
                foreach (float s in new[] { -1f, 1f })
                    b.Beam(bridgeSteel, p + side * (s * halfW) + Vector3.up * (y - 7.5f), q + side * (s * halfW) + Vector3.up * y2, 0.5f);
                // Approach piers outside the towers.
                float f = t / len;
                if ((f < 0.2f || f > 0.8f) && ((int)(t / 25f)) % 3 == 0)
                    b.OrientedBox(bridgeSteel, bridgeSteel, p + Vector3.down * 4f, new Vector3(halfW * 1.6f, y - 3.5f, 4f), yaw);
            }
            // Towers at 22% and 78%: twin legs stepping in at three struts, a diamond brace above the deck.
            float[] towerAt = { 0.22f, 0.78f };
            foreach (float f in towerAt)
            {
                var basePt = a + dir * (len * f);
                b.OrientedBox(concrete, concrete, basePt + Vector3.down * 8f, new Vector3(halfW * 2.8f, 10f, 18f), yaw);
                foreach (float s in new[] { -1f, 1f })
                {
                    float y0 = 0f;
                    float[] stepsH = { 0f, 70f, 118f, towerH };
                    float[] widths = { 9f, 7.5f, 6f };
                    for (int k = 0; k < 3; k++)
                    {
                        var c = basePt + side * (s * (halfW + 2f - k * 0.8f)) + Vector3.up * stepsH[k];
                        b.OrientedBox(bridgeSteel, bridgeSteel, c, new Vector3(widths[k], stepsH[k + 1] - stepsH[k], 11f - k * 1.5f), yaw);
                        y0 = stepsH[k + 1];
                    }
                    b.Box(beacon, beacon, basePt + side * (s * (halfW + 0.4f)) + new Vector3(-1f, towerH, -1f), basePt + side * (s * (halfW + 0.4f)) + new Vector3(1f, towerH + 1.5f, 1f));
                    beaconPoints.Add(basePt + side * (s * (halfW + 0.4f)) + Vector3.up * (towerH + 2.2f));
                }
                foreach (float y in new[] { 40f, 100f, 150f })
                    b.OrientedBox(bridgeSteel, bridgeSteel, basePt + Vector3.up * y, new Vector3(halfW * 2f + 4f, 5f, 6f), yaw);
                // The diamond brace between the deck and the middle strut.
                var d0 = basePt + Vector3.up * (deckY + 6f);
                var d1 = basePt + Vector3.up * 100f;
                b.Beam(bridgeSteel, d0 + side * (halfW + 1f), (d0 + d1) * 0.5f, 2.2f);
                b.Beam(bridgeSteel, d0 - side * (halfW + 1f), (d0 + d1) * 0.5f, 2.2f);
                b.Beam(bridgeSteel, (d0 + d1) * 0.5f, d1 + side * (halfW + 1f), 2.2f);
                b.Beam(bridgeSteel, (d0 + d1) * 0.5f, d1 - side * (halfW + 1f), 2.2f);
            }
            // Main cables (catenary between the towers, straight backstays to the anchorages) and suspenders.
            var anchorA = a + dir * (len * 0.04f); var anchorE = a + dir * (len * 0.96f);
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 CableAt(float t)
                {
                    float f = t / len;
                    var p = a + dir * t + side * (s * (halfW + 0.5f));
                    float t0 = towerAt[0], t1 = towerAt[1];
                    float y;
                    if (f < t0) y = Mathf.Lerp(deckY - 2f, towerH, (f - 0.04f) / (t0 - 0.04f));
                    else if (f > t1) y = Mathf.Lerp(towerH, deckY - 2f, (f - t1) / (0.96f - t1));
                    else { float u = (f - t0) / (t1 - t0); y = towerH - (towerH - deckY - 4f) * 4f * u * (1f - u); }
                    return p + Vector3.up * y;
                }
                Vector3 prev = CableAt(len * 0.04f);
                for (float t = len * 0.04f + 20f; t <= len * 0.96f; t += 20f)
                {
                    var pt = CableAt(t);
                    b.Beam(bridgeSteel, prev, pt, 1.1f);
                    float f = t / len;
                    if (f > towerAt[0] && f < towerAt[1])
                        b.Beam(bridgeSteel, pt, a + dir * t + side * (s * (halfW + 0.5f)) + Vector3.up * (DeckHeight(t, len, deckY) + 0.6f), 0.25f);
                    // A light on every other panel point: the necklace.
                    if (((int)(t / 20f)) % 2 == 0) { b.Box(bridgeLights, bridgeLights, pt + new Vector3(-0.6f, 0.4f, -0.6f), pt + new Vector3(0.6f, 1.6f, 0.6f)); necklace.Add(pt + Vector3.up * 1f); }
                    prev = pt;
                }
                b.OrientedBox(concrete, concrete, anchorA + side * (s * (halfW + 0.5f)), new Vector3(10f, deckY - 6f, 26f), yaw);
                b.OrientedBox(concrete, concrete, anchorE + side * (s * (halfW + 0.5f)), new Vector3(10f, deckY - 6f, 26f), yaw);
            }
            // Deck lights.
            for (float t = 0; t < len; t += 50f)
                foreach (float s in new[] { -1f, 1f })
                {
                    var p = a + dir * t + side * (s * (halfW - 1f)) + Vector3.up * (DeckHeight(t, len, deckY) + 7f);
                    b.Box(bridgeLights, bridgeLights, p + new Vector3(-0.3f, 0, -0.3f), p + new Vector3(0.3f, 0.4f, 0.3f));
                    deckLamps.Add(p + Vector3.up * 0.3f);
                }
            bridgeA = a; bridgeDir = dir; bridgeSide = side; bridgeLen = len; bridgeDeckY = deckY;
            b.Bake("DawnlineBridge", backdropRoot, shadows: false, keepReadable: false);
            Vertices += b.VertexCount;
        }

        static float DeckHeight(float t, float len, float deckY)
        {
            // Ramps down to the shore at both ends.
            float f = t / len;
            if (f < 0.08f) return Mathf.Lerp(30f, deckY, f / 0.08f);
            if (f > 0.92f) return Mathf.Lerp(deckY, 30f, (f - 0.92f) / 0.08f);
            return deckY + 6f * Mathf.Sin(f * Mathf.PI);
        }

        static Texture2D fogTex;

        static Texture2D FogTexture()
        {
            if (fogTex != null) return fogTex;
            const int N = 128;
            fogTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "fx.fog", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    // Tileable soft cloud: wrapped Perlin octaves, fading to the square's edges.
                    float u = x / (float)N, v = y / (float)N;
                    float n = 0f, amp = 0.55f, f = 2f;
                    for (int o = 0; o < 4; o++)
                    {
                        float a = Mathf.PerlinNoise(Mathf.Cos(u * Mathf.PI * 2) * f + 10, Mathf.Sin(u * Mathf.PI * 2) * f + 10 + v * 0.0f) * 0.5f
                                + Mathf.PerlinNoise(Mathf.Cos(v * Mathf.PI * 2) * f + 30, Mathf.Sin(v * Mathf.PI * 2) * f + 30) * 0.5f;
                        n += a * amp; amp *= 0.5f; f *= 2f;
                    }
                    float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v)) * 5f);
                    byte alpha = (byte)(Mathf.Clamp01((n - 0.35f) * 2.2f) * edge * 255);
                    px[y * N + x] = new Color32(255, 255, 255, alpha);
                }
            fogTex.SetPixels32(px);
            fogTex.Apply(true, true);
            return fogTex;
        }

        /// <summary>Low fog banks over the bay, the ocean and the beach: shown by the morning marine layer.</summary>
        void FogBanks()
        {
            fogMat = Mats.Fx("b.fog", new Color(0.9f, 0.92f, 0.95f, 0f), FogTexture(), -20);
            var spots = new[]
            {
                new Vector3(300f, 14f, -250f), new Vector3(700f, 22f, -420f), new Vector3(1150f, 18f, 150f), new Vector3(1350f, 30f, 420f),
                new Vector3(1250f, 12f, -120f), new Vector3(-200f, 25f, -150f), new Vector3(950f, 40f, -900f), new Vector3(1500f, 45f, -600f),
                new Vector3(520f, 60f, 900f), new Vector3(-300f, 70f, 950f),
            };
            for (int i = 0; i < spots.Length; i++)
            {
                var b = new MeshBuilder();
                float s = 260f + 120f * Hash(i, 3);
                for (int layer = 0; layer < 3; layer++)
                {
                    float y = layer * 6f;
                    float o = layer * 40f;
                    b.Quad(fogMat, new Vector3(-s + o, y, -s), new Vector3(-s + o, y, s), new Vector3(s + o, y, s), new Vector3(s + o, y, -s), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                }
                var go = b.Bake("FogBank", backdropRoot, shadows: false, receive: false, keepReadable: false);
                go.transform.position = spots[i];
                go.transform.rotation = Quaternion.Euler(0, Hash(i, 5) * 360f, 0);
                fogBanks.Add(go.transform);
                go.SetActive(false);
            }
        }

        /// <summary>Per frame: the fog banks drift and fade with the marine layer; the wheel's lights chase.</summary>
        void TickBackdrop(float time, float night)
        {
            float fog = MarineLayer;
            if (fogMat != null)
            {
                fogMat.SetColor("_Color", new Color(0.92f, 0.93f, 0.95f, 0.55f * fog));
                for (int i = 0; i < fogBanks.Count; i++)
                {
                    var t = fogBanks[i];
                    bool on = fog > 0.02f;
                    if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
                    if (!on) continue;
                    var p = t.position;
                    p.x += Mathf.Sin(time * 0.02f + i) * 0.02f;
                    t.position = p;
                }
            }
            if (wheelNeonA != null)
            {
                bool phase = Mathf.FloorToInt(time * 2f) % 2 == 0;
                var on = new Color(5f, 1.4f, 3f) * night;
                var on2 = new Color(1.2f, 4f, 5f) * night;
                wheelNeonA.SetColor("_EmissionColor", phase ? on : on * 0.2f);
                wheelNeonB.SetColor("_EmissionColor", phase ? on2 * 0.2f : on2);
            }
            // Round 5: the wheel turns with its gondolas hanging level, and the rim bulbs chase.
            PoseWheel(time, night);
            TickDistant(time, night);
        }
    }
}
