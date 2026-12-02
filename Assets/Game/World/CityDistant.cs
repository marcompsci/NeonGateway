using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 5, the distant world and the harbour: house and street lights twinkling over the far shore at night, a
    /// necklace of glows along the bridge cables and its deck lamps, red aircraft-warning lights blinking on the
    /// bridge towers and the container cranes, two streams of headlights (white one way, red the other) crossing the
    /// bridge, and the harbour: small boats moored by the wharf piers and tugs off the terminal, bobbing on the swell,
    /// plus a second container ship riding at anchor in the bay. Each group is one mesh and one draw call; the moving
    /// ones (traffic, boats) rewrite their vertices each frame (a few thousand at most).
    /// </summary>
    public sealed partial class CityBuilder
    {
        readonly List<Vector3> beaconPoints = new List<Vector3>();
        readonly List<Vector3> necklace = new List<Vector3>();
        readonly List<Vector3> deckLamps = new List<Vector3>();
        Vector3 bridgeA, bridgeDir, bridgeSide;
        float bridgeLen, bridgeDeckY;
        Material farLightsMat, beaconGlowMat, streamMat;
        Mesh streamMesh;
        Vector3[] streamVerts;
        DynamicGroup boats;
        /// <summary>For the notes: lights on the far shore, warning beacons, cars on the bridge, harbour boats.</summary>
        public int FarLights { get; private set; }
        public int Beacons => beaconPoints.Count;
        public int BridgeCars => StreamCars * 2;
        public int HarbourBoats { get; private set; }
        /// <summary>Where the first harbour boat is moored (for the preview shot).</summary>
        public Vector3 HarbourSpot { get; private set; }
        const int StreamCars = 70;

        static float FarShoreHeight(float x, float z)
        {
            float shore = -1700f - 120f * Fbm(x * 0.7f, 3f);
            if (z > shore) return -5f;
            float d = shore - z;
            return Mathf.Min(6f + d * 0.25f, 30f + 220f * Fbm(x + 500f, z)) * Mathf.Clamp01(d / 60f + 0.2f);
        }

        void Distant()
        {
            var tex = Textures.SoftDot();
            farLightsMat = Mats.Fx("d.farlights", new Color(1f, 1f, 1f, 0f), tex, -8);
            beaconGlowMat = Mats.Fx("d.beacons", new Color(1f, 0.1f, 0.08f, 0f), tex, -7);
            streamMat = Mats.Fx("d.stream", new Color(1f, 1f, 1f, 0f), tex, -6);

            // Far shore: lights clustered along the waterfront and climbing the lower slopes; the bridge glows.
            var b = new GlowBuilder();
            var rng = new System.Random(77);
            int n = 0;
            for (int i = 0; i < (StateAround ? 0 : 2600); i++)   // round 9: the state's own towns light the far shore
            {
                float x = -1600f + (float)rng.NextDouble() * (Width + 2800f);
                float depth = Mathf.Pow((float)rng.NextDouble(), 1.8f) * 700f;
                float shoreZ = -1700f - 120f * Fbm(x * 0.7f, 3f);
                float z = shoreZ - 15f - depth;
                float h = FarShoreHeight(x, z);
                if (h < 0f || h > 120f) continue;
                // Towns in clumps: thin the lights between them.
                if (Mathf.PerlinNoise(x * 0.004f + 3f, z * 0.004f + 9f) < 0.38f) continue;
                bool sodium = rng.NextDouble() < 0.55;
                var c = sodium ? new Color32(255, 170, 80, 255) : new Color32(255, 240, 215, 230);
                b.Cross(new Vector3(x, h + 2f, z), 3.2f + 2f * (float)rng.NextDouble(), c);
                n++;
            }
            foreach (var p in necklace) b.Cross(p, 3.6f, new Color32(255, 236, 190, 200));
            foreach (var p in deckLamps) b.Cross(p, 3f, new Color32(255, 200, 120, 220));
            FarLights = n;
            b.Bake("FarLights", backdropRoot, farLightsMat);

            // Warning beacons.
            var bb = new GlowBuilder();
            foreach (var p in beaconPoints) bb.Cross(p, 9f, new Color32(255, 40, 30, 255));
            bb.Bake("WarningBeacons", backdropRoot, beaconGlowMat);

            // Bridge traffic: a pair of lamps per car, crossed quads so they read from any side.
            if (bridgeLen > 0f)
            {
                var sb = new GlowBuilder();
                for (int i = 0; i < StreamCars * 2; i++)
                {
                    bool outbound = i < StreamCars;
                    var c = outbound ? new Color32(255, 30, 20, 255) : new Color32(255, 245, 220, 255);
                    sb.Cross(Vector3.zero, outbound ? 2.2f : 3.2f, c);
                    sb.Cross(Vector3.zero, outbound ? 2.2f : 3.2f, c);
                }
                var go = sb.Bake("BridgeTraffic", backdropRoot, streamMat);
                streamMesh = go.GetComponent<MeshFilter>().sharedMesh;
                streamMesh.MarkDynamic();
                streamVerts = streamMesh.vertices;
                streamBase = (Vector3[])streamVerts.Clone();
                var bounds = new Bounds(bridgeA, Vector3.zero);
                bounds.Encapsulate(bridgeA + bridgeDir * bridgeLen + Vector3.up * 120f);
                bounds.Expand(60f);
                streamMesh.bounds = bounds;
                PoseTraffic(0f);
            }
            Harbour();
            AnchoredShip();
        }

        Vector3[] streamBase;

        /// <summary>Moves the bridge's cars along the deck: inbound on one carriageway, outbound on the other.</summary>
        void PoseTraffic(float time)
        {
            if (streamMesh == null) return;
            const int vertsPerLamp = 8;
            for (int i = 0; i < StreamCars * 2; i++)
            {
                bool outbound = i < StreamCars;
                int k = outbound ? i : i - StreamCars;
                float speed = 24f + 6f * Hash(k, outbound ? 3 : 5);
                float t = (Hash(k, outbound ? 7 : 9) * bridgeLen + time * speed * (outbound ? 1f : -1f)) % bridgeLen;
                if (t < 0f) t += bridgeLen;
                float lane = outbound ? 4f + 3.5f * (k % 2) : -4f - 3.5f * (k % 2);
                var centre = bridgeA + bridgeDir * t + bridgeSide * lane + Vector3.up * (DeckHeight(t, bridgeLen, bridgeDeckY) + 1.4f);
                for (int lamp = 0; lamp < 2; lamp++)
                {
                    var off = bridgeSide * (lamp == 0 ? -0.8f : 0.8f);
                    int v0 = (i * 2 + lamp) * vertsPerLamp;
                    for (int q = 0; q < vertsPerLamp; q++) streamVerts[v0 + q] = streamBase[v0 + q] + centre + off;
                }
            }
            streamMesh.SetVertices(streamVerts);
        }

        // MARK: The harbour

        /// <summary>Small boats tied up beside the wharf piers and two tugs off the terminal, bobbing.</summary>
        void Harbour()
        {
            var spots = new List<(Vector3 at, float yaw, int kind)>();
            for (int r = 0; r < d.Rows && spots.Count < 12; r += 2)
                for (int c = 0; c < d.Cols && spots.Count < 12; c++)
                {
                    if (LU(c, r) != 'R' || K(c + 1, r) != NeonCore.TileKind.Water) continue;
                    if (c > 95) continue;                                   // leave the Sundial pier clear
                    Rect(c + 1, r, out float x0, out float z0, out _, out _);
                    spots.Add((new Vector3(x0 + 3.2f, WaterY, z0 + 5f), 0f, spots.Count % 3 == 0 ? 1 : 0));
                }
            float zTerm = (d.Rows - 1 - 59) * Tile - 70f;
            spots.Add((new Vector3(380f, WaterY, zTerm), 75f, 2));
            spots.Add((new Vector3(660f, WaterY, zTerm - 20f), -100f, 2));
            boats = new DynamicGroup();
            var hullW = Mats.Lit("h.hullwhite", new Color(0.9f, 0.9f, 0.88f), 0.6f);
            var hullB = Mats.Lit("h.hullblue", new Color(0.1f, 0.2f, 0.35f), 0.5f);
            var tugRed = Mats.Lit("h.tugred", new Color(0.62f, 0.14f, 0.1f), 0.4f);
            var tugBlack = Mats.Lit("h.tugblack", new Color(0.08f, 0.08f, 0.09f), 0.4f);
            var glassM = Mats.Lit("h.glass", new Color(0.08f, 0.1f, 0.13f), 0.9f);
            for (int i = 0; i < spots.Count; i++)
            {
                var (at, yaw, kind) = spots[i];
                var mb = boats.Begin(at, yaw);
                if (kind == 2)
                {
                    // Tug: a deep hull, a stepped wheelhouse with dark glass, a black fendered rim, a stack.
                    mb.OrientedBox(tugRed, tugBlack, new Vector3(0, -1.2f, 0), new Vector3(8f, 2.4f, 22f), 0f);
                    mb.OrientedBox(tugBlack, tugBlack, new Vector3(0, 1.0f, 0), new Vector3(8.4f, 0.5f, 22.4f), 0f);
                    mb.OrientedBox(hullW, hullW, new Vector3(0, 1.4f, 2f), new Vector3(6f, 2.6f, 8f), 0f);
                    mb.OrientedBox(glassM, hullW, new Vector3(0, 4.0f, 3f), new Vector3(5f, 1.6f, 4.5f), 0f);
                    mb.OrientedBox(tugBlack, tugBlack, new Vector3(0, 4.0f, -2f), new Vector3(1.4f, 3f, 1.4f), 0f);
                }
                else if (kind == 1)
                {
                    // Fishing boat: blue hull, white cabin forward, a mast and boom.
                    mb.OrientedBox(hullB, hullW, new Vector3(0, -0.8f, 0), new Vector3(3.6f, 1.8f, 11f), 0f);
                    mb.OrientedBox(hullW, hullW, new Vector3(0, 1.0f, 2f), new Vector3(2.6f, 1.8f, 3.2f), 0f);
                    mb.OrientedBox(glassM, glassM, new Vector3(0, 1.5f, 3.62f), new Vector3(2.2f, 0.7f, 0.05f), 0f);
                    mb.Cylinder(hullW, null, new Vector3(0, 1f, -1f), 0.08f, 7f, 5);
                    mb.Beam(hullW, new Vector3(0, 5f, -1f), new Vector3(0, 2f, -5f), 0.06f);
                }
                else
                {
                    // Runabout: a white hull with a blue boot stripe, windscreen and a bimini.
                    mb.OrientedBox(hullW, hullW, new Vector3(0, -0.5f, 0), new Vector3(2.5f, 1.2f, 7f), 0f);
                    mb.OrientedBox(hullB, hullB, new Vector3(0, -0.15f, 0), new Vector3(2.55f, 0.15f, 7.05f), 0f);
                    mb.OrientedBox(glassM, glassM, new Vector3(0, 0.6f, 0.8f), new Vector3(2.0f, 0.5f, 0.06f), 0f);
                    mb.OrientedBox(hullB, hullB, new Vector3(0, 1.7f, -0.8f), new Vector3(2.2f, 0.06f, 2.2f), 0f);
                    mb.Cylinder(hullW, null, new Vector3(-1f, 0.1f, -1.8f), 0.04f, 1.6f, 4);
                    mb.Cylinder(hullW, null, new Vector3(1f, 0.1f, -1.8f), 0.04f, 1.6f, 4);
                }
                boats.End();
            }
            HarbourBoats = spots.Count;
            if (spots.Count > 0) HarbourSpot = spots[0].at;
            boats.Bake("HarbourBoats", root);
            PoseBoats(0f);
        }

        void PoseBoats(float time) => boats?.Pose(time);

        /// <summary>A second container ship at anchor out in the bay, off the terminal (static, beyond reach).</summary>
        void AnchoredShip()
        {
            var b = new MeshBuilder();
            const float x0 = 760f, x1 = 980f, z0 = -330f, z1 = -300f, deck = 8f;
            b.Box(hullMat, deckMat, new Vector3(x0 + 10f, WaterY - 3f, z0), new Vector3(x1, deck, z1));
            b.Quad(hullMat, new Vector3(x0 + 10f, WaterY - 3f, z0), new Vector3(x0 + 10f, deck, z0), new Vector3(x0, deck, (z0 + z1) / 2), new Vector3(x0 + 4f, WaterY - 3f, (z0 + z1) / 2), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            b.Quad(hullMat, new Vector3(x0 + 4f, WaterY - 3f, (z0 + z1) / 2), new Vector3(x0, deck, (z0 + z1) / 2), new Vector3(x0 + 10f, deck, z1), new Vector3(x0 + 10f, WaterY - 3f, z1), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            b.Box(craneWhite, craneWhite, new Vector3(x1 - 26f, deck, z0 + 4f), new Vector3(x1 - 10f, 26f, z1 - 4f));
            for (float x = x0 + 16f; x < x1 - 30f; x += 12.6f)
            {
                int tiers = 1 + Mathf.FloorToInt(Hash((int)x, 11) * 4);
                for (int t = 0; t < tiers; t++)
                    for (int row = 0; row < 3; row++)
                    {
                        var m = containers[Mathf.FloorToInt(Hash((int)x + t, row * 5 + 1) * containers.Length) % containers.Length];
                        float zz = z0 + 2f + row * 8.6f;
                        b.Box(m, m, new Vector3(x, deck + t * 2.6f, zz), new Vector3(x + 12.2f, deck + (t + 1) * 2.6f - 0.05f, zz + 8.2f), uvScale: 0.5f);
                    }
            }
            b.Box(beacon, beacon, new Vector3(x1 - 19f, 26f, (z0 + z1) / 2 - 0.5f), new Vector3(x1 - 18f, 27f, (z0 + z1) / 2 + 0.5f));
            b.Bake("AnchoredShip", backdropRoot, shadows: false, keepReadable: false);
        }

        /// <summary>Per frame (from TickBackdrop): traffic, boats, beacons blinking, the far lights' night fade.</summary>
        void TickDistant(float time, float night)
        {
            float n = Mathf.Clamp01(night);
            if (farLightsMat != null)
            {
                // Twinkle as a whole a touch (heat shimmer over the water), HDR so it blooms.
                float tw = 1f + 0.08f * Mathf.Sin(time * 3.1f) * Mathf.Sin(time * 1.7f);
                farLightsMat.SetColor("_Color", new Color(1.6f * tw, 1.6f * tw, 1.6f * tw, n));
                streamMat.SetColor("_Color", new Color(2.6f, 2.6f, 2.6f, Mathf.Clamp01(n * 1.2f)));
                // Warning lights: a one-second blink, visible by day too (dimmer).
                bool on = (time % 1.6f) < 0.55f;
                beaconGlowMat.SetColor("_Color", on ? new Color(3f, 0.3f, 0.25f, 0.35f + 0.65f * n) : new Color(1f, 0.1f, 0.1f, 0f));
                if (beacon != null) beacon.SetColor("_EmissionColor", on ? new Color(4f, 0.25f, 0.2f) : new Color(0.15f, 0.01f, 0.01f));
            }
            if (n > 0.01f) PoseTraffic(time);
            PoseBoats(time);
        }

        /// <summary>Glow crosses (two quads at right angles, facing ±x and ±z) in one vertex-coloured mesh.</summary>
        sealed class GlowBuilder
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Color32> c = new List<Color32>();
            readonly List<int> t = new List<int>();

            public void Cross(Vector3 at, float size, Color32 col)
            {
                float h = size * 0.5f;
                Quad(at, new Vector3(h, 0, 0), new Vector3(0, h, 0), col);
                Quad(at, new Vector3(0, 0, h), new Vector3(0, h, 0), col);
            }

            void Quad(Vector3 at, Vector3 u, Vector3 w, Color32 col)
            {
                int i = v.Count;
                v.Add(at - u - w); v.Add(at - u + w); v.Add(at + u + w); v.Add(at + u - w);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
                for (int k = 0; k < 4; k++) c.Add(col);
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
                t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2);
            }

            public GameObject Bake(string name, Transform parent, Material m)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(c); mesh.SetTriangles(t, 0);
                mesh.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                return go;
            }
        }

        /// <summary>Several rigid parts (boats) in one mesh, each posed about its own pivot per frame on the CPU.</summary>
        sealed class DynamicGroup
        {
            readonly MeshBuilder mb = new MeshBuilder();
            readonly List<(Vector3 pivot, float yaw, int start, int end)> parts = new List<(Vector3, float, int, int)>();
            Vector3 pivot; float yaw; int start;
            Mesh mesh;
            Vector3[] local, work, nLocal, nWork;
            int[] owner;

            public MeshBuilder Begin(Vector3 at, float yawDeg) { pivot = at; yaw = yawDeg; start = mb.VertexCount; return mb; }
            public void End() => parts.Add((pivot, yaw, start, mb.VertexCount));

            public void Bake(string name, Transform parent)
            {
                if (parts.Count == 0) return;
                var go = mb.Bake(name, parent, shadows: true, keepReadable: true);
                mesh = go.GetComponent<MeshFilter>().sharedMesh;
                mesh.MarkDynamic();
                local = mesh.vertices; nLocal = mesh.normals;
                work = new Vector3[local.Length]; nWork = new Vector3[local.Length];
                owner = new int[local.Length];
                var bounds = new Bounds(parts[0].pivot, Vector3.zero);
                for (int p = 0; p < parts.Count; p++)
                {
                    for (int i = parts[p].start; i < parts[p].end; i++) owner[i] = p;
                    bounds.Encapsulate(parts[p].pivot);
                }
                bounds.Expand(40f);
                mesh.bounds = bounds;
            }

            /// <summary>Each part heaves, rolls and pitches on the swell (its own phase), no allocation.</summary>
            public void Pose(float time)
            {
                if (mesh == null) return;
                int last = -1;
                Quaternion q = Quaternion.identity; Vector3 o = Vector3.zero;
                for (int i = 0; i < local.Length; i++)
                {
                    int p = owner[i];
                    if (p != last)
                    {
                        last = p;
                        float ph = Hash(p, 13) * 6.28f;
                        float heave = Mathf.Sin(time * 0.9f + ph) * 0.18f;
                        var tilt = Quaternion.Euler(Mathf.Sin(time * 0.55f + ph * 0.7f) * 1.1f, 0f, Mathf.Sin(time * 0.7f + ph * 1.3f) * 2.2f);
                        q = Quaternion.Euler(0f, parts[p].yaw, 0f) * tilt;
                        o = parts[p].pivot + new Vector3(0f, heave, 0f);
                    }
                    work[i] = o + q * local[i];
                    nWork[i] = q * nLocal[i];
                }
                mesh.SetVertices(work);
                mesh.SetNormals(nWork);
            }
        }
    }
}
