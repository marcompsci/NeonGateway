using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The waterfront and the coast: the bay and the Pacific (NGWater: waves, glints, surf running in to the sand),
    /// the beach sloping into the water, the boardwalk, the Sundial Pier on its piles with the wheel at the end,
    /// lifeguard towers and umbrellas, the bluffs of Gull Point, container cranes and a ship at Ironside Terminal,
    /// and the wharf piers.
    /// </summary>
    public sealed partial class CityBuilder
    {
        Material planks, pile, wheelSteel, wheelNeonA, wheelNeonB, lifeguard, hullMat, deckMat, craneMat, craneWhite, sailMat;
        Transform wheelRoot;
        /// <summary>Round 5: lantern posts along the pier's railings (for the notes and the smoke test).</summary>
        public int PierLamps { get; private set; }
        // The wheel turns (one turn in four minutes); its gondolas hang level (one mesh, moved per frame) and the
        // bulbs on its rims chase (vertex colours, one draw call).
        Mesh gondolaMesh, bulbMesh;
        Vector3[] gondolaBase, gondolaWork;
        int[] gondolaOf;
        Color32[] bulbCols;
        Material bulbMat;
        Vector3 wheelHub;
        const float WheelR = 15f, WheelDegPerSec = 1.5f;
        const int Gondolas = 16, BulbsPerRim = 64;
        /// <summary>The wheel's angle now (degrees) and its hub (world).</summary>
        public float WheelAngle { get; private set; }
        public Vector3 WheelHub => wheelHub;
        const float WaterY = -0.8f;

        void MakeCoastMaterials()
        {
            if (planks != null) return;
            planks = Mats.Lit("w.planks", new Color(0.5f, 0.4f, 0.3f), 0.15f);
            pile = Mats.Lit("w.pile", new Color(0.28f, 0.23f, 0.18f), 0.1f);
            wheelSteel = Mats.Lit("w.wheelsteel", new Color(0.92f, 0.92f, 0.9f), 0.5f, 0.4f);
            wheelNeonA = Mats.Glow("w.wheelA", new Color(1f, 0.4f, 0.7f), new Color(0.2f, 0.05f, 0.1f));
            wheelNeonB = Mats.Glow("w.wheelB", new Color(0.4f, 0.9f, 1f), new Color(0.05f, 0.15f, 0.2f));
            lifeguard = Mats.Lit("w.lifeguard", new Color(0.62f, 0.82f, 0.92f), 0.35f);
            hullMat = Mats.Lit("w.hull", new Color(0.12f, 0.2f, 0.32f), 0.4f, 0.3f);
            deckMat = Mats.Lit("w.deck", new Color(0.62f, 0.18f, 0.12f), 0.3f);
            craneMat = Mats.Lit("w.crane", new Color(0.78f, 0.2f, 0.14f), 0.4f, 0.4f);
            craneWhite = Mats.Lit("w.cranewhite", new Color(0.9f, 0.9f, 0.88f), 0.4f, 0.4f);
            sailMat = Mats.Lit("w.sail", new Color(0.95f, 0.95f, 0.93f), 0.3f);
        }

        // MARK: Ground tiles by the water

        void Boardwalk(MeshBuilder b, int c, int r, float x0, float z0, float x1, float z1)
        {
            MakeCoastMaterials();
            RaisedA(b, CityAtlas.Planks, W32, c, r, x0, z0, x1, z1, Kerb);
            // Railing on the sand side, posts every 2.5 m.
            if (K(c + 1, r) == TileKind.Sand)
            {
                var p = props.At(x1, z0 + 5);
                p.Box(planks, planks, new Vector3(x1 - 0.12f, Kerb + 0.95f, z0), new Vector3(x1 - 0.02f, Kerb + 1.05f, z1));
                for (float z = z0 + 1.25f; z < z1; z += 2.5f) p.Box(pile, pile, new Vector3(x1 - 0.14f, 0, z - 0.06f), new Vector3(x1, Kerb + 1.05f, z + 0.06f));
            }
        }

        void PierDeck(MeshBuilder b, int c, int r, float x0, float z0, float x1, float z1)
        {
            MakeCoastMaterials();
            const float top = 0.06f;
            b.AFloor(gnd, x0, z0, x1, z1, top, CityAtlas.Planks, W32);
            var p = props.At(x0 + 5, z0 + 5);
            bool overWater = false;
            // Edges: a thick deck beam where the pier meets water or sand; piles under it; a railing on the water side.
            void Edge(int nc, int nr, Vector3 a, Vector3 e)
            {
                var k = K(nc, nr);
                if (k == TileKind.Dock || k == TileKind.Landmark) return;
                bool water = k == TileKind.Water || k == TileKind.Sand;
                if (!water) return;
                overWater = true;
                var lo = Vector3.Min(a, e) + new Vector3(-0.15f, -0.9f, -0.15f);
                var hi = Vector3.Max(a, e) + new Vector3(0.15f, top, 0.15f);
                p.Box(pile, planks, lo, hi);
                var along = (e - a) / 4f;
                for (int i = 0; i <= 4; i++)
                {
                    var q = a + along * i;
                    p.Cylinder(pile, null, new Vector3(q.x, -6f, q.z), 0.22f, 6f, 6);
                }
                p.Box(planks, planks, Vector3.Min(a, e) + new Vector3(-0.05f, 1.0f, -0.05f), Vector3.Max(a, e) + new Vector3(0.05f, 1.1f, 0.05f));
                for (int i = 0; i <= 4; i++)
                {
                    var q = a + along * i;
                    p.Box(planks, planks, q + new Vector3(-0.06f, top, -0.06f), q + new Vector3(0.06f, 1.1f, 0.06f));
                }
                // Round 5: a middle rail, a lantern post on every other tile's water edge, benches facing the sea.
                p.Box(planks, planks, Vector3.Min(a, e) + new Vector3(-0.04f, 0.55f, -0.04f), Vector3.Max(a, e) + new Vector3(0.04f, 0.62f, 0.04f));
                var mid = (a + e) * 0.5f;
                var inward = (new Vector3((x0 + x1) * 0.5f, 0, (z0 + z1) * 0.5f) - mid).normalized;
                if ((c + r) % 2 == 0)
                {
                    var post = mid + inward * 0.35f;
                    p.Cylinder(lampPole, lampPole, new Vector3(post.x, top, post.z), 0.07f, 3.4f, 6);
                    p.Box(lampPole, lampPole, new Vector3(post.x - 0.16f, top + 3.4f, post.z - 0.16f), new Vector3(post.x + 0.16f, top + 3.48f, post.z + 0.16f));
                    p.Box(lampHead, lampHead, new Vector3(post.x - 0.13f, top + 3.48f, post.z - 0.13f), new Vector3(post.x + 0.13f, top + 3.85f, post.z + 0.13f));
                    p.Box(lampPole, lampPole, new Vector3(post.x - 0.17f, top + 3.85f, post.z - 0.17f), new Vector3(post.x + 0.17f, top + 3.93f, post.z + 0.17f));
                    LampPositions.Add(new Vector3(post.x, top + 3.6f, post.z));
                    PierLamps++;
                }
                else Bench(p, new Vector3(mid.x, top, mid.z) + inward * 1.1f, -inward);
            }
            Edge(c, r + 1, new Vector3(x0, 0, z0), new Vector3(x1, 0, z0));
            Edge(c, r - 1, new Vector3(x0, 0, z1), new Vector3(x1, 0, z1));
            Edge(c - 1, r, new Vector3(x0, 0, z0), new Vector3(x0, 0, z1));
            Edge(c + 1, r, new Vector3(x1, 0, z0), new Vector3(x1, 0, z1));
            // Piles under the middle of the deck too.
            if (K(c, r) != TileKind.Landmark)
                for (int i = 0; i < 2; i++) p.Cylinder(pile, null, new Vector3(x0 + 2.5f + i * 5f, -6f, (z0 + z1) / 2), 0.22f, 6f - 0.1f, 6);
            _ = overWater;
        }

        /// <summary>Rock tiles: the hill rising beyond the north edge, or Gull Point's cliffs dropping to the sea.</summary>
        void RockTile(MeshBuilder b, int c, int r, float x0, float z0, float x1, float z1)
        {
            if (LU(c, r) == 'c') return;   // round 7: the canyon's cut rock (CityRound7.CanyonTerrain)
            if (r == 0)
            {
                // The foot of the hills: a grassy slope climbing north to meet the backdrop terrain.
                var p0 = new Vector3(x0, 0.1f, z0); var p1 = new Vector3(x0, 9f, z1); var p2 = new Vector3(x1, 9f, z1); var p3 = new Vector3(x1, 0.1f, z0);
                QuadUp(b, gnd, p0, p1, p2, p3, CityAtlas.DryGrass, W32, Vector3.right, Vector3.forward);
                solids.Box(new Vector3(x0, 0, z0 + 2f), new Vector3(x1, 9f, z1));
                if (Hash(c, 17) < 0.3f) Oak(new Vector3((x0 + x1) / 2, 4f, (z0 + z1) / 2 + 2f), 0.8f, c * 7);
                return;
            }
            // A cliff: the bluff top at the land side, falling to the water at the sea side.
            bool seaEast = K(c + 1, r) == TileKind.Water;
            float xl = seaEast ? x0 : x1, xs = seaEast ? x1 : x0;
            var t0 = new Vector3(xl, 0.05f, z0); var t1 = new Vector3(xl, 0.05f, z1);
            var s0 = new Vector3(xs, -7f, z0); var s1 = new Vector3(xs, -7f, z1);
            var mid0 = Vector3.Lerp(t0, s0, 0.45f) + Vector3.up * 2.5f; var mid1 = Vector3.Lerp(t1, s1, 0.45f) + Vector3.up * 2.5f;
            var rock = C(0.62f, 0.52f, 0.42f);
            QuadUp(b, gnd, t0, t1, mid1, mid0, CityAtlas.DryGrass, W32, Vector3.forward, Vector3.right);
            QuadUp(b, gnd, mid0, mid1, s1, s0, CityAtlas.Block, rock, Vector3.forward, Vector3.right);
            for (int i = 0; i < 3; i++)
            {
                var at = Vector3.Lerp(mid0, s1, 0.3f + 0.25f * i) + new Vector3(0, -0.5f, (Hash(c + i, r) - 0.5f) * 6f);
                props.At(at).Blob(Mats.Lit("w.rock", new Color(0.46f, 0.4f, 0.34f), 0.1f), at, new Vector3(1.8f, 1.2f, 1.6f) * (0.7f + 0.6f * Hash(r, c + i)));
            }
        }

        // MARK: The coast

        void Coast()
        {
            MakeCoastMaterials();
            // Sand sloping down into the water where it meets the sea.
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (K(c, r) != TileKind.Sand) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    float H(int dc, int dr)
                    {
                        // Corner height: under water if any tile touching the corner is water.
                        for (int i = -1; i <= 0; i++)
                            for (int j = -1; j <= 0; j++)
                                if (K(c + (dc > 0 ? 1 + i : i), r + (dr > 0 ? 1 + j : j)) == TileKind.Water) return -1.4f;
                        return 0.05f;
                    }
                    float hSW = H(0, 1), hNW = H(0, 0), hNE = H(1, 0), hSE = H(1, 1);
                    if (hSW > 0 && hNW > 0 && hNE > 0 && hSE > 0) continue;
                    var b = ground.At(x0 + 5, z0 + 5);
                    // GroundTiles leaves these shoreline tiles to us.
                    // Wet, darker sand where it slopes under the water.
                    QuadUp(b, gnd, new Vector3(x0, hSW, z0), new Vector3(x0, hNW, z1), new Vector3(x1, hNE, z1), new Vector3(x1, hSE, z0), CityAtlas.Sand, C(0.86f, 0.8f, 0.74f), Vector3.right, Vector3.forward);
                }
            // Lifeguard towers, umbrellas and towels on the sand.
            foreach (var (c, r) in new[] { (107, 31), (107, 45), (106, 55) }) LifeguardTower(c, r);
            for (int i = 0; i < 18; i++)
            {
                int c = 103 + Mathf.FloorToInt(Hash(i, 3) * 6), r = 28 + Mathf.FloorToInt(Hash(i, 5) * 30);
                if (K(c, r) != TileKind.Sand) continue;
                Rect(c, r, out float x0, out float z0, out _, out _);
                var spot = new Vector3(x0 + Hash(i, 7) * 8f + 1f, 0.05f, z0 + Hash(i, 9) * 8f + 1f);
                if (Round7Places.OnPitchOrCourt(spot.x, spot.z, 3)) continue;   // round 7: keep the pitch clear
                BeachUmbrella(spot, i);
            }
            Volleyball(new Vector3(104 * Tile + 5f, 0.05f, (d.Rows - 1 - 50) * Tile + 5f));
            Wheel();
            Cranes();
            Ship();
            Sailboats();
        }

        void LifeguardTower(int c, int r)
        {
            Rect(c, r, out float x0, out float z0, out float x1, out float z1);
            var at = new Vector3((x0 + x1) / 2, 0.05f, (z0 + z1) / 2);
            var b = props.At(at);
            for (int i = 0; i < 4; i++)
            {
                var leg = at + new Vector3(i % 2 == 0 ? -1.1f : 1.1f, 0, i < 2 ? -1.1f : 1.1f);
                b.Box(craneWhite, craneWhite, leg + new Vector3(-0.08f, 0, -0.08f), leg + new Vector3(0.08f, 2.2f, 0.08f));
            }
            b.Box(craneWhite, craneWhite, at + new Vector3(-1.5f, 2.2f, -1.5f), at + new Vector3(1.5f, 2.35f, 1.5f));
            b.Box(lifeguard, lifeguard, at + new Vector3(-1.2f, 2.35f, -1.2f), at + new Vector3(1.2f, 4.3f, 1.2f));
            b.Box(glassDark, glassDark, at + new Vector3(1.21f, 3.2f, -0.9f), at + new Vector3(1.23f, 4.0f, 0.9f));
            b.Box(craneWhite, craneWhite, at + new Vector3(-1.5f, 4.3f, -1.5f), at + new Vector3(1.5f, 4.55f, 1.5f));
            // The ramp down to the sand and the rescue board.
            var top = at + new Vector3(-1.5f, 2.3f, 0f);
            b.Quad(craneWhite, top + new Vector3(0, 0, -0.5f), top + new Vector3(0, 0, 0.5f), at + new Vector3(-5f, 0.06f, 0.5f), at + new Vector3(-5f, 0.06f, -0.5f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            b.OrientedBox(Mats.Lit("w.rescue", new Color(0.85f, 0.12f, 0.1f), 0.5f), null, at + new Vector3(1.3f, 0.06f, 1.4f), new Vector3(0.5f, 2.6f, 0.08f), 15f);
            far.At(at).Box(lifeguard, lifeguard, at + new Vector3(-1.2f, 2.3f, -1.2f), at + new Vector3(1.2f, 4.4f, 1.2f));
        }

        void BeachUmbrella(Vector3 at, int seed)
        {
            var b = dress.At(at);
            b.Cylinder(metal, null, at, 0.03f, 2.1f, 5);
            var cols = new[] { awnings[0], awnings[1], awnings[2], awnings[4] };
            var top = at + Vector3.up * 2.4f;
            for (int k = 0; k < 8; k++)
            {
                float a0 = k * Mathf.PI / 4, a1 = (k + 1) * Mathf.PI / 4;
                var p0 = at + Vector3.up * 1.9f + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * 1.2f;
                var p1 = at + Vector3.up * 1.9f + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * 1.2f;
                var m = k % 2 == 0 ? cols[seed % cols.Length] : trim;
                QuadFacing(b, m, top, p1, p0, top, Vector3.up);
                QuadFacing(b, m, top, p1, p0, top, Vector3.down);
            }
            // A towel.
            var towel = awnings[(seed + 1) % awnings.Length];
            b.OrientedBox(towel, towel, at + new Vector3(1.4f, 0f, 0.3f), new Vector3(0.9f, 0.03f, 1.8f), seed * 37f);
        }

        void Volleyball(Vector3 at)
        {
            var b = props.At(at);
            b.Cylinder(metal, metal, at + Vector3.left * 4.5f, 0.06f, 2.5f, 6);
            b.Cylinder(metal, metal, at + Vector3.right * 4.5f, 0.06f, 2.5f, 6);
            b.Box(trim, trim, at + new Vector3(-4.5f, 2.2f, -0.02f), at + new Vector3(4.5f, 2.45f, 0.02f));
            b.Box(wire, null, at + new Vector3(-4.5f, 1.55f, -0.01f), at + new Vector3(4.5f, 2.2f, 0.01f));
        }

        /// <summary>The Sundial wheel on the pier platform: A-frame legs, a rim of lights that chase at night,
        /// spokes and gondolas. Faces the boulevard, so it closes the view down Brisa Boulevard.</summary>
        void Wheel()
        {
            int minC = int.MaxValue, maxC = int.MinValue, minR = int.MaxValue, maxR = int.MinValue;
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                    if (LU(c, r) == 'w') { minC = Mathf.Min(minC, c); maxC = Mathf.Max(maxC, c); minR = Mathf.Min(minR, r); maxR = Mathf.Max(maxR, r); }
            if (minC == int.MaxValue) return;
            Rect(minC, maxC, minR, maxR, out float x0, out float z0, out float x1, out float z1);
            var hub = new Vector3((x0 + x1) / 2, 18f, (z0 + z1) / 2);
            const float R = 15f;
            var b = props.At(hub);
            // Legs: two A-frames either side of the wheel (along x, the wheel's axle).
            foreach (float side in new[] { -2.2f, 2.2f })
            {
                var top = hub + Vector3.right * side;
                b.Beam(wheelSteel, top, top + new Vector3(side * 0.6f, -hub.y, -8f), 0.6f);
                b.Beam(wheelSteel, top, top + new Vector3(side * 0.6f, -hub.y, 8f), 0.6f);
                b.Beam(wheelSteel, top + new Vector3(side * 0.3f, -9f, -4f), top + new Vector3(side * 0.3f, -9f, 4f), 0.3f);
            }
            b.Beam(wheelSteel, hub + Vector3.left * 2.6f, hub + Vector3.right * 2.6f, 0.8f);
            // The wheel itself spins slowly (its own transform; gondolas swing level only in our imagination).
            var wheel = new MeshBuilder();
            for (int ring = -1; ring <= 1; ring += 2)
            {
                float x = ring * 1.0f;
                for (int k = 0; k < 32; k++)
                {
                    float a0 = k * Mathf.PI * 2 / 32, a1 = (k + 1) * Mathf.PI * 2 / 32;
                    var p0 = new Vector3(x, Mathf.Sin(a0) * R, Mathf.Cos(a0) * R);
                    var p1 = new Vector3(x, Mathf.Sin(a1) * R, Mathf.Cos(a1) * R);
                    wheel.Beam(wheelSteel, p0, p1, 0.35f);
                    wheel.Beam(k % 2 == 0 ? wheelNeonA : wheelNeonB, p0 * 1.02f + Vector3.right * ring * 0.2f, p1 * 1.02f + Vector3.right * ring * 0.2f, 0.12f);
                }
                for (int k = 0; k < 16; k++)
                {
                    float a = k * Mathf.PI * 2 / 16;
                    wheel.Beam(wheelSteel, new Vector3(x * 1.8f, 0, 0), new Vector3(x, Mathf.Sin(a) * R, Mathf.Cos(a) * R), 0.12f);
                }
            }
            var go = wheel.Bake("SundialWheel", root, shadows: true, keepReadable: false);
            go.transform.position = hub;
            wheelRoot = go.transform;
            wheelHub = hub;
            // Bulbs: small crosses round both rims (children of the wheel, so they turn with it).
            var bulbs = new List<Vector3>(); var bc = new List<Color32>(); var buv = new List<Vector2>(); var bt = new List<int>();
            for (int ring = -1; ring <= 1; ring += 2)
                for (int k = 0; k < BulbsPerRim; k++)
                {
                    float ang = k * Mathf.PI * 2 / BulbsPerRim;
                    var c = new Vector3(ring * 1.25f, Mathf.Sin(ang) * R * 1.03f, Mathf.Cos(ang) * R * 1.03f);
                    var radial = new Vector3(0, Mathf.Sin(ang), Mathf.Cos(ang));
                    var tang = new Vector3(0, Mathf.Cos(ang), -Mathf.Sin(ang));
                    const float hs = 0.24f;
                    foreach (var (u, w) in new[] { (radial, Vector3.right), (tang, Vector3.right), (radial, tang) })
                    {
                        int i0 = bulbs.Count;
                        bulbs.Add(c - u * hs - w * hs); bulbs.Add(c - u * hs + w * hs); bulbs.Add(c + u * hs + w * hs); bulbs.Add(c + u * hs - w * hs);
                        buv.Add(new Vector2(0, 0)); buv.Add(new Vector2(0, 1)); buv.Add(new Vector2(1, 1)); buv.Add(new Vector2(1, 0));
                        for (int q = 0; q < 4; q++) bc.Add(new Color32(255, 255, 255, 255));
                        bt.AddRange(new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3, i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
                    }
                }
            bulbMesh = new Mesh { name = "WheelBulbs" };
            bulbMesh.SetVertices(bulbs); bulbMesh.SetUVs(0, buv); bulbMesh.SetColors(bc); bulbMesh.SetTriangles(bt, 0);
            bulbMesh.RecalculateBounds();
            bulbMesh.MarkDynamic();
            bulbCols = bc.ToArray();
            bulbMat = Mats.Fx("w.wheelbulbs", new Color(1f, 1f, 1f, 0.2f), Textures.SoftDot(), 2);
            var bgo = new GameObject("WheelBulbs");
            bgo.transform.SetParent(wheelRoot, false);
            bgo.AddComponent<MeshFilter>().sharedMesh = bulbMesh;
            var br = bgo.AddComponent<MeshRenderer>();
            br.sharedMaterial = bulbMat;
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            br.receiveShadows = false;
            // Gondolas: built once in place (angle 0), then re-hung level about their pivots each frame.
            var gondolaCols = new[] { awnings[0], awnings[1], awnings[2], awnings[3], awnings[4] };
            var gb = new MeshBuilder();
            var ranges = new int[Gondolas + 1];
            for (int k = 0; k < Gondolas; k++)
            {
                ranges[k] = gb.VertexCount;
                float a = k * Mathf.PI * 2 / Gondolas;
                var at = new Vector3(0, Mathf.Sin(a) * R, Mathf.Cos(a) * R);
                gb.Beam(wheelSteel, at + Vector3.left * 1.0f, at + Vector3.right * 1.0f, 0.1f);
                gb.Beam(wheelSteel, at + Vector3.left * 0.85f, at + new Vector3(-0.85f, -0.6f, 0f), 0.06f);
                gb.Beam(wheelSteel, at + Vector3.right * 0.85f, at + new Vector3(0.85f, -0.6f, 0f), 0.06f);
                gb.Box(gondolaCols[k % gondolaCols.Length], trim, at + new Vector3(-0.9f, -2.4f, -0.9f), at + new Vector3(0.9f, -0.6f, 0.9f));
                gb.Box(trim, gondolaCols[k % gondolaCols.Length], at + new Vector3(-1.0f, -0.62f, -1.0f), at + new Vector3(1.0f, -0.45f, 1.0f));
            }
            ranges[Gondolas] = gb.VertexCount;
            var ggo = gb.Bake("WheelGondolas", root, shadows: true, keepReadable: true);
            ggo.transform.position = hub;
            gondolaMesh = ggo.GetComponent<MeshFilter>().sharedMesh;
            gondolaMesh.MarkDynamic();
            gondolaBase = gondolaMesh.vertices;
            gondolaWork = new Vector3[gondolaBase.Length];
            gondolaOf = new int[gondolaBase.Length];
            for (int k = 0; k < Gondolas; k++)
            {
                float a = k * Mathf.PI * 2 / Gondolas;
                var pivot = new Vector3(0, Mathf.Sin(a) * R, Mathf.Cos(a) * R);
                for (int i = ranges[k]; i < ranges[k + 1]; i++) { gondolaOf[i] = k; gondolaBase[i] -= pivot; }
            }
            // Wide bounds: the gondolas sweep the whole wheel.
            gondolaMesh.bounds = new Bounds(Vector3.zero, new Vector3(4f, 2f * R + 6f, 2f * R + 6f));
            PoseWheel(0f, 0f);
            solids.Box(new Vector3(hub.x - 3f, 0, hub.z - R), new Vector3(hub.x + 3f, hub.y + R, hub.z + R));
            far.At(hub).Beam(wheelSteel, hub + new Vector3(0, -R, 0), hub + new Vector3(0, R, 0), 2f);
        }

        /// <summary>Turns the wheel to the time (seconds), hangs the gondolas level and runs the bulbs' chase.
        /// `night` 0..1 brightens the bulbs (by day they read as white globes).</summary>
        public void PoseWheel(float time, float night)
        {
            if (wheelRoot == null) return;
            WheelAngle = time * WheelDegPerSec % 360f;
            wheelRoot.localRotation = Quaternion.Euler(WheelAngle, 0f, 0f);
            float rad = WheelAngle * Mathf.Deg2Rad;
            float cs = Mathf.Cos(rad), sn = Mathf.Sin(rad);
            for (int i = 0; i < gondolaBase.Length; i++)
            {
                int k = gondolaOf[i];
                float a = k * Mathf.PI * 2 / Gondolas;
                // The pivot turns with the wheel (rotation about x); the cab stays upright.
                float y0 = Mathf.Sin(a) * WheelR, z0 = Mathf.Cos(a) * WheelR;
                var pivot = new Vector3(0f, y0 * cs - z0 * sn, y0 * sn + z0 * cs);
                gondolaWork[i] = pivot + gondolaBase[i];
            }
            gondolaMesh.SetVertices(gondolaWork);
            // Chase: a band of four lit bulbs in eight runs round each rim, pink and cyan alternating per lap.
            float run = time * 14f;
            int lap = Mathf.FloorToInt(time / 6f);
            for (int ring = 0; ring < 2; ring++)
                for (int k = 0; k < BulbsPerRim; k++)
                {
                    float ph = ((k + (ring == 0 ? run : -run)) % 8f + 8f) % 8f;
                    bool lit = ph < 4f;
                    bool pink = ((k / 8) + lap + ring) % 2 == 0;
                    var on = pink ? new Color32(255, 90, 190, 255) : new Color32(90, 230, 255, 255);
                    var off = new Color32(110, 100, 120, 70);
                    var c = lit ? on : off;
                    int b0 = (ring * BulbsPerRim + k) * 12;
                    for (int q = 0; q < 12; q++) bulbCols[b0 + q] = c;
                }
            bulbMesh.colors32 = bulbCols;
            // HDR tint so the lit bulbs bloom at night; a pale glow by day.
            float n = Mathf.Clamp01(night);
            bulbMat.SetColor("_Color", new Color(1f + 1.1f * n, 1f + 1.1f * n, 1f + 1.1f * n, 0.35f + 0.65f * n));
        }

        /// <summary>Ship-to-shore cranes on the quay: legs straddling the apron, a boom out over the water.</summary>
        void Cranes()
        {
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (LU(c, r) != 'x') continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    var at = new Vector3((x0 + x1) / 2, 0, z0 + 2f);
                    var b = props.At(at);
                    var m = (c / 7) % 2 == 0 ? craneMat : craneWhite;
                    const float legH = 38f, span = 16f, gauge = 14f;
                    // Four legs, the portal beams, then the boom out over the water (south) and the back-reach.
                    for (int i = 0; i < 2; i++)
                        for (int j = 0; j < 2; j++)
                        {
                            var foot = at + new Vector3(i == 0 ? -gauge / 2 : gauge / 2, 0, j == 0 ? -1f : span - 1f);
                            b.Box(m, m, foot + new Vector3(-0.6f, 0, -0.6f), foot + new Vector3(0.6f, legH, 0.6f));
                        }
                    b.Box(m, m, at + new Vector3(-gauge / 2 - 0.6f, legH - 1.5f, -1.6f), at + new Vector3(gauge / 2 + 0.6f, legH, span - 0.4f));
                    b.Box(m, m, at + new Vector3(-gauge / 2 - 0.6f, 16f, -1.4f), at + new Vector3(gauge / 2 + 0.6f, 17.4f, -0.6f));
                    b.Box(m, m, at + new Vector3(-gauge / 2 - 0.6f, 16f, span - 1.4f), at + new Vector3(gauge / 2 + 0.6f, 17.4f, span - 0.6f));
                    var boom0 = at + new Vector3(0, legH + 1.5f, span + 18f);
                    var boom1 = at + new Vector3(0, legH + 1.5f, -48f);
                    b.Box(m, m, new Vector3(at.x - 1.8f, legH, boom1.z), new Vector3(at.x + 1.8f, legH + 2.6f, boom0.z));
                    var apex = at + new Vector3(0, legH + 22f, span * 0.4f);
                    b.Beam(m, apex, at + new Vector3(-gauge / 2, legH, -1f), 0.8f);
                    b.Beam(m, apex, at + new Vector3(gauge / 2, legH, -1f), 0.8f);
                    b.Beam(m, apex, at + new Vector3(0, legH + 2.6f, -44f), 0.25f);
                    b.Beam(m, apex, at + new Vector3(0, legH + 2.6f, span + 16f), 0.25f);
                    b.Box(craneWhite, craneWhite, at + new Vector3(-3f, legH + 2.6f, span - 6f), at + new Vector3(3f, legH + 6f, span + 2f));
                    b.Box(beacon, beacon, apex + new Vector3(-0.4f, 0, -0.4f), apex + new Vector3(0.4f, 0.6f, 0.4f));
                    beaconPoints.Add(apex + Vector3.up * 1f);
                    // The trolley and its spreader hanging over the ship.
                    b.Box(sigHousing, sigHousing, at + new Vector3(-1.5f, legH - 1.5f, -26f), at + new Vector3(1.5f, legH, -21f));
                    b.Beam(wire, at + new Vector3(0, legH - 1.5f, -23.5f), at + new Vector3(0, 14f, -23.5f), 0.08f);
                    b.Box(craneMat, craneMat, at + new Vector3(-6f, 13f, -25f), at + new Vector3(6f, 14f, -22f));
                    var fb = far.At(at);
                    fb.Box(m, m, at + new Vector3(-gauge / 2, 0, -1f), at + new Vector3(gauge / 2, legH, span - 1f));
                    fb.Box(m, m, new Vector3(at.x - 1.8f, legH, boom1.z), new Vector3(at.x + 1.8f, legH + 2.6f, boom0.z));
                }
        }

        /// <summary>A container ship at the terminal's berth (water only: nobody drives into it).</summary>
        void Ship()
        {
            float zTop = (d.Rows - 1 - 59) * Tile - 8f;
            float x0 = 395f, x1 = 640f;
            var b = new MeshBuilder();
            float z0 = zTop - 36f, z1 = zTop - 4f;
            b.Box(hullMat, deckMat, new Vector3(x0 + 12f, WaterY - 3f, z0), new Vector3(x1 - 6f, 9f, z1));
            // A raked bow and the deckhouse at the stern.
            b.Quad(hullMat, new Vector3(x0 + 12f, WaterY - 3f, z0), new Vector3(x0 + 12f, 9f, z0), new Vector3(x0, 9f, (z0 + z1) / 2), new Vector3(x0 + 4f, WaterY - 3f, (z0 + z1) / 2), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            b.Quad(hullMat, new Vector3(x0 + 4f, WaterY - 3f, (z0 + z1) / 2), new Vector3(x0, 9f, (z0 + z1) / 2), new Vector3(x0 + 12f, 9f, z1), new Vector3(x0 + 12f, WaterY - 3f, z1), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            b.Quad(deckMat, new Vector3(x0 + 12f, 9f, z0), new Vector3(x0 + 12f, 9f, z1), new Vector3(x0, 9f, (z0 + z1) / 2), new Vector3(x0, 9f, (z0 + z1) / 2), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            b.ABox(fac, CityAtlas.Concrete, C(0.95f, 0.95f, 0.95f), new Vector3(x1 - 34f, 9f, z0 + 6f), new Vector3(x1 - 14f, 32f, z1 - 6f), gnd, CityAtlas.RoofMembrane, C(0.8f, 0.8f, 0.8f));
            b.Box(hullMat, hullMat, new Vector3(x1 - 30f, 32f, (z0 + z1) / 2 - 2f), new Vector3(x1 - 24f, 40f, (z0 + z1) / 2 + 2f));
            // Container bays.
            for (float x = x0 + 18f; x < x1 - 40f; x += 13f)
            {
                int tiers = 2 + Mathf.FloorToInt(Hash((int)x, 3) * 4);
                for (int t = 0; t < tiers; t++)
                    for (int row = 0; row < 4; row++)
                    {
                        var m = containers[Mathf.FloorToInt(Hash((int)x + t, row * 7) * containers.Length) % containers.Length];
                        float zz = z0 + 3f + row * 7.4f;
                        b.Box(m, m, new Vector3(x, 9f + t * 2.6f, zz), new Vector3(x + 12.2f, 9f + (t + 1) * 2.6f - 0.05f, zz + 7.2f), uvScale: 0.5f);
                    }
            }
            b.Bake("Ship", root, shadows: true, keepReadable: false);
        }

        void Sailboats()
        {
            var b = new MeshBuilder();
            for (int i = 0; i < 7; i++)
            {
                var at = new Vector3(250f + i * 140f + Hash(i, 1) * 60f, WaterY, -80f - Hash(i, 2) * 260f);
                float yaw = Hash(i, 3) * 360f;
                b.OrientedBox(craneWhite, craneWhite, at + Vector3.down * 0.4f, new Vector3(2.6f, 1.4f, 8f), yaw);
                b.Cylinder(craneWhite, null, at + Vector3.up * 1f, 0.07f, 11f, 5);
                var q = Quaternion.Euler(0, yaw, 0);
                var s0 = at + Vector3.up * 1.8f; var s1 = at + Vector3.up * 11.5f; var s2 = at + Vector3.up * 1.8f + q * Vector3.back * 3.4f;
                b.Quad(sailMat, s0, s1, s2, s2, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(sailMat, s2, s2, s1, s0, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
            b.Bake("Sailboats", root, shadows: false, keepReadable: false);
        }

        // MARK: Water

        /// <summary>The bay and the ocean: a grid over the map (5 m cells, foam and shelf colours from the distance to
        /// the shore) and a coarse apron out to the horizon.</summary>
        void Water()
        {
            var mat = CityAtlas.Water;
            float W = Width, Hh = Depth;
            const float cell = 5f;
            int nx = Mathf.CeilToInt(W / cell), nz = Mathf.CeilToInt(Hh / cell);
            // Distance (in cells) from each water cell to land, by a two-pass chamfer over the half-tile grid.
            var dist = new float[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    float x = Mathf.Min(i * cell, W - 0.1f), z = Mathf.Min(j * cell, Hh - 0.1f);
                    var k = KAt(x, z);
                    int tc = Mathf.FloorToInt(x / Tile), tr = d.Rows - 1 - Mathf.FloorToInt(z / Tile);
                    bool land = k != TileKind.Water && !(k == TileKind.Dock && LU(tc, tr) == 'R') && k != TileKind.Landmark;
                    dist[i, j] = land ? 0 : 999;
                }
            for (int pass = 0; pass < 2; pass++)
                for (int i = pass == 0 ? 0 : nx; pass == 0 ? i <= nx : i >= 0; i += pass == 0 ? 1 : -1)
                    for (int j = pass == 0 ? 0 : nz; pass == 0 ? j <= nz : j >= 0; j += pass == 0 ? 1 : -1)
                    {
                        int di = pass == 0 ? -1 : 1, dj = pass == 0 ? -1 : 1;
                        float best = dist[i, j];
                        if (i + di >= 0 && i + di <= nx) best = Mathf.Min(best, dist[i + di, j] + 1);
                        if (j + dj >= 0 && j + dj <= nz) best = Mathf.Min(best, dist[i, j + dj] + 1);
                        if (i + di >= 0 && i + di <= nx && j + dj >= 0 && j + dj <= nz) best = Mathf.Min(best, dist[i + di, j + dj] + 1.41f);
                        dist[i, j] = best;
                    }
            // Distance to the pier and wharf decks too (piers are open water underneath, but their piles and edges lap).
            var pierDist = new float[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    float x = Mathf.Min(i * cell, W - 0.1f), z = Mathf.Min(j * cell, Hh - 0.1f);
                    int tc = Mathf.FloorToInt(x / Tile), tr = d.Rows - 1 - Mathf.FloorToInt(z / Tile);
                    pierDist[i, j] = KAt(x, z) == TileKind.Dock && LU(tc, tr) == 'R' ? 0 : 999;
                }
            for (int pass = 0; pass < 2; pass++)
                for (int i = pass == 0 ? 0 : nx; pass == 0 ? i <= nx : i >= 0; i += pass == 0 ? 1 : -1)
                    for (int j = pass == 0 ? 0 : nz; pass == 0 ? j <= nz : j >= 0; j += pass == 0 ? 1 : -1)
                    {
                        int di = pass == 0 ? -1 : 1, dj = pass == 0 ? -1 : 1;
                        float best = pierDist[i, j];
                        if (i + di >= 0 && i + di <= nx) best = Mathf.Min(best, pierDist[i + di, j] + 1);
                        if (j + dj >= 0 && j + dj <= nz) best = Mathf.Min(best, pierDist[i, j + dj] + 1);
                        pierDist[i, j] = best;
                    }
            Color32 Col(int i, int j)
            {
                // Round 7: the edges that meet the open-water apron match it (no seam line where the bay runs on south).
                if (j == 0 || i == nx || (i == 0 && j * cell < Hh * 0.1f + 30f)) return C(0, 0, 0);
                float dm = dist[Mathf.Clamp(i, 0, nx), Mathf.Clamp(j, 0, nz)] * cell;
                float x = i * cell, z = j * cell;
                bool surf = x > 1000f;      // the ocean side gets surf; the bay only laps
                float shore = Mathf.Clamp01(1f - dm / (surf ? 45f : 12f));
                float shallow = Mathf.Clamp01(1f - dm / (surf ? 90f : 25f));
                float pd = pierDist[Mathf.Clamp(i, 0, nx), Mathf.Clamp(j, 0, nz)] * cell;
                // Under a deck (0) the lap ring peaks just outside its edge and fades over ~8 m.
                float pier = pd <= 0f ? 0.55f : Mathf.Clamp01(1f - (pd - cell) / 8f);
                return C(surf ? shore : shore * 0.4f, shallow, pier);
            }
            var b = new MeshBuilder();
            var verts = new List<Vector3>();
            // Only cells that touch water.
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float x0 = i * cell, z0 = j * cell, x1 = x0 + cell, z1 = z0 + cell;
                    if (dist[i, j] == 0 && dist[i + 1, j] == 0 && dist[i, j + 1] == 0 && dist[i + 1, j + 1] == 0) continue;
                    b.Quad4(mat, new Vector3(x0, WaterY, z0), new Vector3(x0, WaterY, z1), new Vector3(x1, WaterY, z1), new Vector3(x1, WaterY, z0),
                            Col(i, j), Col(i, j + 1), Col(i + 1, j + 1), Col(i + 1, j));
                }
            // The apron: big quads all round out to 4 km (south and east are open water).
            void Apron(float ax0, float az0, float ax1, float az1)
            {
                const float step = 250f;
                for (float x = ax0; x < ax1; x += step)
                    for (float z = az0; z < az1; z += step)
                    {
                        var q0 = new Vector3(x, WaterY, z); var q1 = new Vector3(x, WaterY, z + step);
                        var q2 = new Vector3(x + step, WaterY, z + step); var q3 = new Vector3(x + step, WaterY, z);
                        if (!Seam(q0, q1) && !Seam(q1, q2) && !Seam(q2, q3) && !Seam(q3, q0))
                        {
                            b.Quad4(mat, q0, q1, q2, q3, C(0, 0, 0), C(0, 0, 0), C(0, 0, 0), C(0, 0, 0));
                            continue;
                        }
                        // Round 8: an edge against the 5 m water grid gets the grid's vertices (a fan from the centre), so
                        // the swell the shader adds moves both sides of the seam together. A plain 250 m edge there left a
                        // crack along the map's south edge that showed as a thin line across the marina.
                        var mid = (q0 + q2) * 0.5f;
                        FanEdge(q0, q1, mid); FanEdge(q1, q2, mid); FanEdge(q2, q3, mid); FanEdge(q3, q0, mid);
                    }
            }
            bool Seam(Vector3 p, Vector3 q) => (p.z == 0f && q.z == 0f) || ((p.x == 0f && q.x == 0f) || (p.x == W && q.x == W)) && Mathf.Max(p.z, q.z) > 0f;
            void FanEdge(Vector3 p, Vector3 q, Vector3 mid)
            {
                int n = Seam(p, q) ? Mathf.Max(1, Mathf.RoundToInt((q - p).magnitude / cell)) : 1;
                for (int k = 0; k < n; k++)
                {
                    var e0 = Vector3.Lerp(p, q, k / (float)n); var e1 = Vector3.Lerp(p, q, (k + 1) / (float)n);
                    b.Quad4(mat, e0, e1, mid, mid, C(0, 0, 0), C(0, 0, 0), C(0, 0, 0), C(0, 0, 0));
                }
            }
            Apron(-1500f, -4000f, W + 3000f, 0f);           // the bay and beyond to the south
            Apron(W, 0f, W + 3000f, Hh + 2500f);            // the open Pacific
            Apron(-1500f, 0f, 0f, Hh * 0.1f + 30f);         // the bay's western reach
            var go = b.Bake("Bay", root, shadows: false, keepReadable: false);
            go.GetComponent<MeshRenderer>().receiveShadows = true;
            Vertices += b.VertexCount;
        }
    }
}
