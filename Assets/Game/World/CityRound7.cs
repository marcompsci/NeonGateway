using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The ground's height where it isn't flat (round 7: Paloma Canyon Road and the Gull Point overlook), for the views:
    /// VehicleView lifts and pitches a car on it, Bootstrap lifts the player. 0 everywhere else (a cheap box test).
    /// </summary>
    public static class WorldGround
    {
        /// <summary>Off: everything sits at street level (the old behaviour).</summary>
        public static bool Enabled = true;

        public static float Height(Vector3 world) => HeightSim(Units.ToSim(world));

        /// <summary>Round 9: plus Solara State's terrain and bridge decks outside Port Aurora (0 inside it).</summary>
        public static float HeightSim(Vec2 sim) => Enabled ? (float)Canyon.HeightAt(sim) + StateWorld.GroundSim(sim) : 0f;

        /// <summary>The canyon road alone (people get the state's ground through Bootstrap.KerbAt).</summary>
        public static float CanyonSim(Vec2 sim) => Enabled ? (float)Canyon.HeightAt(sim) : 0f;
    }

    /// <summary>
    /// Round 7 world (phases 11 and 12): Paloma Canyon Road through the Gull Point headland - a two-lane serpentine with
    /// its rise and fall (Canyon.HeightAt), cut rock slopes between the bends, a ridge above Tidewater Drive, a verge
    /// falling to the cliffs with guardrails, curve signs, and the overlook car park on the cliff edge (retaining wall,
    /// parapet, viewers, benches) looking down the coast to the pier, the bay and the Dawnline Bridge - and the Ember
    /// Hill tunnel over Ridge Road (a lit cut-and-cover box with portals and a park on its roof). Everything is baked
    /// into the city's chunk layers (shared materials), so it adds almost no draw calls.
    /// The marina, the bay buoys, the beach pitch and the arcade front are in CityRound7Coast.cs.
    /// </summary>
    public sealed partial class CityBuilder
    {
        /// <summary>For the notes and the smoke test.</summary>
        public int CanyonQuads { get; private set; }
        public int GuardrailMetres { get; private set; }
        public float Round7Seconds { get; private set; }
        /// <summary>Where the overlook's viewers stand (world), for the preview shot.</summary>
        public Vector3 OverlookView { get; private set; }

        static float CH(float x, float z) => (float)Canyon.HeightAt(new Vec2(x * Units.PointsPerMetre, z * Units.PointsPerMetre));

        /// <summary>The height sampled a hair inside the tile whose centre is (cx, cz): shared corners agree, and a corner
        /// on the street side doesn't pick up the street's 0.</summary>
        static float HIn(float x, float z, float cx, float cz) => CH(Mathf.Lerp(x, cx, 0.01f), Mathf.Lerp(z, cz, 0.01f));

        bool CanyonDrive(int c, int r) => Canyon.IsRoadTile(c, r) || Canyon.IsOverlookTile(c, r);

        void Round7()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            MakeCoastMaterials();
            CanyonRoad();
            CanyonTerrain();
            CanyonRails();
            Overlook();
            Tunnel();
            Round7Coast();
            Round7Seconds = (float)clock.Elapsed.TotalSeconds;
            Debug.Log($"[NG World] round 7: canyon {CanyonQuads} quads, {GuardrailMetres} m of guardrail; tunnel; marina; pitch; arcade - {Round7Seconds * 1000f:0} ms");
        }

        // MARK: Paloma Canyon Road

        void CanyonRoad()
        {
            for (int r = 0; r < d.Rows; r++)
                for (int c = 96; c < d.Cols; c++)
                {
                    if (!CanyonDrive(c, r)) continue;
                    bool lot = Canyon.IsOverlookTile(c, r);
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
                    var b = ground.At(cx, cz);
                    float hv = Hash(c * 7 + 1, r * 13 + 5);
                    var tone = C(0.94f + 0.12f * hv, 0.94f + 0.12f * hv, 0.94f + 0.12f * hv);
                    var cell = lot ? CityAtlas.LotAsphalt : hv < 0.3f ? CityAtlas.AsphaltPatched : CityAtlas.Asphalt;
                    // Two by two quads per tile, following the road's height.
                    for (int i = 0; i < 2; i++)
                        for (int j = 0; j < 2; j++)
                        {
                            float ax = x0 + i * 5f, bx = ax + 5f, az = z0 + j * 5f, bz = az + 5f;
                            var p0 = new Vector3(ax, HIn(ax, az, cx, cz), az); var p1 = new Vector3(ax, HIn(ax, bz, cx, cz), bz);
                            var p2 = new Vector3(bx, HIn(bx, bz, cx, cz), bz); var p3 = new Vector3(bx, HIn(bx, az, cx, cz), az);
                            QuadUp(b, gnd, p0, p1, p2, p3, cell, tone, Vector3.right, Vector3.forward);
                            CanyonQuads++;
                        }
                    // Where the road meets the cut rock or the drop: a skirt down from the edge (no gaps under the verge).
                    void Skirt(int nc, int nr, Vector3 a, Vector3 e)
                    {
                        if (CanyonDrive(nc, nr) || !Canyon.IsRockTile(nc, nr)) return;
                        float ha = HIn(a.x, a.z, cx, cz), he = HIn(e.x, e.z, cx, cz);
                        var lo = Mathf.Min(ha, he) - 6f;
                        VQuad(b, gnd, new Vector3(a.x, lo, a.z), new Vector3(a.x, ha, a.z), new Vector3(e.x, he, e.z), new Vector3(e.x, lo, e.z), CityAtlas.Sand, C(0.58f, 0.5f, 0.42f));
                    }
                    Skirt(c, r + 1, new Vector3(x0, 0, z0), new Vector3(x1, 0, z0));
                    Skirt(c, r - 1, new Vector3(x1, 0, z1), new Vector3(x0, 0, z1));
                    Skirt(c - 1, r, new Vector3(x0, 0, z1), new Vector3(x0, 0, z0));
                    Skirt(c + 1, r, new Vector3(x1, 0, z0), new Vector3(x1, 0, z1));
                    // Edge lines half a metre in from wherever the road ends (not across the junctions or the car park).
                    if (lot) continue;
                    var m = marks.At(cx, cz);
                    void Edge(int nc, int nr, Vector3 a, Vector3 e, Vector3 inward)
                    {
                        if (CanyonDrive(nc, nr) || K(nc, nr).IsRoad()) return;
                        var pa = a + inward * 0.55f; var pe = e + inward * 0.55f;
                        StripOnRoad(m, line, pa, pe, 0.09f, cx, cz);
                    }
                    Edge(c, r + 1, new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), Vector3.forward);
                    Edge(c, r - 1, new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), Vector3.back);
                    Edge(c - 1, r, new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), Vector3.right);
                    Edge(c + 1, r, new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), Vector3.left);
                }
            // The centre line: a double yellow following the road round its bends.
            var pts = CanyonCentre(6f, 1f);
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var e = pts[i];
                var dir = e - a; dir.y = 0f;
                if (dir.sqrMagnitude < 1e-4f) continue;
                var side = Vector3.Cross(Vector3.up, dir.normalized);
                var m = marks.At((a + e) * 0.5f);
                foreach (float s in new[] { -0.17f, 0.17f })
                    StripOnRoad(m, yellow, a + side * s, e + side * s, 0.06f, float.NaN, 0f);
            }
            // The name at the top, curve warnings on the hairpins.
            CanyonSigns(pts);
        }

        /// <summary>A thin painted strip from a to e (y ignored) laid on the road's height, `halfW` either side.</summary>
        void StripOnRoad(MeshBuilder b, Material mat, Vector3 a, Vector3 e, float halfW, float cx, float cz)
        {
            var dir = e - a; dir.y = 0f;
            float len = dir.magnitude;
            if (len < 1e-3f) return;
            dir /= len;
            var side = Vector3.Cross(Vector3.up, dir) * halfW;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 2.5f));
            for (int k = 0; k < n; k++)
            {
                var p = a + (e - a) * (k / (float)n); var q = a + (e - a) * ((k + 1) / (float)n);
                float H(Vector3 v) => (float.IsNaN(cx) ? CH(v.x, v.z) : HIn(v.x, v.z, cx, cz)) + 0.025f;
                Vector3 P(Vector3 v) => new Vector3(v.x, H(v), v.z);
                var p0 = P(p - side); var p1 = P(q - side); var p2 = P(q + side); var p3 = P(p + side);
                if (Vector3.Cross(p1 - p0, p2 - p0).y < 0) b.Quad(mat, p0, p3, p2, p1, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                else b.Quad(mat, p0, p1, p2, p3, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
        }

        /// <summary>The road's centre line in world metres (heights on the road), corners rounded with radius `r`, a point
        /// every `step` metres.</summary>
        public static List<Vector3> CanyonCentre(float r, float step)
        {
            var line = new List<Vector3>();
            foreach (var p in Canyon.Line) line.Add(new Vector3((float)p.c * Tile, 0f, (float)(64 - p.r) * Tile));
            var outPts = new List<Vector3>();
            void Add(Vector3 v) { v.y = CH(v.x, v.z); outPts.Add(v); }
            Add(line[0]);
            for (int i = 1; i < line.Count; i++)
            {
                var a = line[i - 1]; var v = line[i];
                bool corner = i < line.Count - 1;
                var din = (v - a).normalized;
                var start = i == 1 ? a : a + din * r;
                var end = corner ? v - din * r : v;
                float len = Vector3.Distance(start, end);
                for (float t = step; t < len; t += step) Add(Vector3.Lerp(start, end, t / len));
                Add(end);
                if (!corner) continue;
                var dout = (line[i + 1] - v).normalized;
                var to = v + dout * r;
                // A quadratic curve through the corner.
                for (int k = 1; k <= 8; k++)
                {
                    float t = k / 8f;
                    Add((1 - t) * (1 - t) * end + 2 * (1 - t) * t * v + t * t * to);
                }
            }
            return outPts;
        }

        void CanyonSigns(List<Vector3> centre)
        {
            // "PALOMA CANYON RD" on a post at the top junction, facing Tidewater Drive; and at the bottom.
            foreach (var (c, r, face) in new[] { (100, 3, Vector3.left), (100, 24, Vector3.left) })
            {
                Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                var at = new Vector3(x0 + 2.2f, Kerb, r == 3 ? z1 - 1.2f : z0 + 1.2f);
                var b = props.At(at);
                b.Box(metal, metal, at + new Vector3(-0.06f, 0f, -0.06f), at + new Vector3(0.06f, 3.1f, 0.06f));
                BigSign(b, at + Vector3.up * 3.0f + face * 0.08f, face, "PALOMA CANYON RD", 0.7f);
                BigSign(b, at + Vector3.up * 3.0f - face * 0.08f, -face, "PALOMA CANYON RD", 0.7f);
            }
            // Yellow curve boards on the outside of each hairpin (the line's interior corners).
            var line = Canyon.Line;
            for (int i = 1; i < line.Length - 1; i++)
            {
                var v = new Vector3((float)line[i].c * Tile, 0f, (float)(64 - line[i].r) * Tile);
                var a = new Vector3((float)line[i - 1].c * Tile, 0f, (float)(64 - line[i - 1].r) * Tile);
                var e = new Vector3((float)line[i + 1].c * Tile, 0f, (float)(64 - line[i + 1].r) * Tile);
                var outward = ((v - a).normalized - (e - v).normalized).normalized;
                var at = v + outward * 10.6f;
                at.y = CH(v.x, v.z);
                var b = props.At(at);
                var face = -(v - a).normalized;                     // facing the traffic coming into the bend
                b.Box(metal, metal, at + new Vector3(-0.05f, 0f, -0.05f), at + new Vector3(0.05f, 1.7f, 0.05f));
                PropKit.SignPanel(b, Matrix4x4.identity, PropKit.Boards, "canyon.curve", at + Vector3.up * 1.45f + face * 0.06f, face, 0.6f, true);
            }
            _ = centre;
        }

        /// <summary>A wall-like quad a0-a1-e1-e0 (a0/e0 at the foot) facing the way Wall faces (right of a to e, seen from
        /// above: south for a run going east), UVs in metres along and up.</summary>
        static void VQuad(MeshBuilder b, Material m, Vector3 a0, Vector3 a1, Vector3 e1, Vector3 e0, CityAtlas.CellInfo cell, Color32 tint)
        {
            float len = new Vector2(e0.x - a0.x, e0.z - a0.z).magnitude;
            b.AQuad(m, a0, a1, e1, e0, new Vector2(0f, a0.y / cell.Height), new Vector2(0f, a1.y / cell.Height),
                    new Vector2(len / cell.Width, e1.y / cell.Height), new Vector2(len / cell.Width, e0.y / cell.Height), cell.Index, tint);
        }

        // MARK: The cut slopes

        /// <summary>Metres from (x, z) to the nearest canyon road or car park tile (0 inside one).</summary>
        float DistToCanyon(float x, float z)
        {
            int c0 = Mathf.FloorToInt(x / Tile), r0 = d.Rows - 1 - Mathf.FloorToInt(z / Tile);
            float best = 99f;
            for (int dr = -3; dr <= 3; dr++)
                for (int dc = -3; dc <= 3; dc++)
                {
                    int c = c0 + dc, r = r0 + dr;
                    if (!CanyonDrive(c, r)) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    float dx = Mathf.Max(x0 - x, 0f, x - x1), dz = Mathf.Max(z0 - z, 0f, z - z1);
                    best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz));
                }
            return best;
        }

        /// <summary>The headland's ground height (metres) at (x, z) on the rock: the road's height at its edge, cut slopes
        /// rising away from it, a steep ridge above Tidewater Drive, and the verge falling to the cliffs.</summary>
        float CanyonGround(float x, float z)
        {
            float baseH = CH(x, z);
            float dist = DistToCanyon(x, z);
            float rise = 1.55f * Mathf.Min(dist, 3.5f) + 0.55f * Mathf.Max(0f, dist - 3.5f);
            rise += (Mathf.PerlinNoise(x * 0.07f + 3.1f, z * 0.07f + 1.7f) - 0.5f) * 2.2f * Mathf.Clamp01(dist / 5f);
            float h = baseH + rise;
            // The ridge above the footpath along Tidewater Drive.
            if (x < 1024f) h = Mathf.Min(h, 0.15f + Mathf.Max(0f, x - 1010f) * 2.1f);
            // Down to the bluff top by the sea (the cliffs start at 0.05 m at x = 1100).
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1080f, 1100f, x));
            h = Mathf.Lerp(h, 0.05f, w);
            // Meet the foot of the hills along the north edge and the beach along the south.
            if (z > 628f) h = Mathf.Lerp(h, 0.1f, Mathf.InverseLerp(628f, 630f, z));
            if (z < 372f) h = Mathf.Lerp(h, 0.12f, Mathf.InverseLerp(372f, 370f, z));
            return h;
        }

        void CanyonTerrain()
        {
            const float S = 2.5f;
            float X0 = 101 * Tile, X1 = 110 * Tile, Z0 = (d.Rows - 1 - 26) * Tile, Z1 = (d.Rows - 1) * Tile;
            int nx = Mathf.RoundToInt((X1 - X0) / S), nz = Mathf.RoundToInt((Z1 - Z0) / S);
            var hs = new float[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                    hs[i, j] = CanyonGround(X0 + i * S, Z0 + j * S);
            var rock = C(0.7f, 0.6f, 0.5f);
            var rockDark = C(0.58f, 0.5f, 0.42f);
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float ax = X0 + i * S, az = Z0 + j * S;
                    int c = Mathf.FloorToInt((ax + S * 0.5f) / Tile), r = d.Rows - 1 - Mathf.FloorToInt((az + S * 0.5f) / Tile);
                    if (!Canyon.IsRockTile(c, r)) continue;
                    var p0 = new Vector3(ax, hs[i, j], az); var p1 = new Vector3(ax, hs[i, j + 1], az + S);
                    var p2 = new Vector3(ax + S, hs[i + 1, j + 1], az + S); var p3 = new Vector3(ax + S, hs[i + 1, j], az);
                    float lo = Mathf.Min(Mathf.Min(p0.y, p1.y), Mathf.Min(p2.y, p3.y)), hi = Mathf.Max(Mathf.Max(p0.y, p1.y), Mathf.Max(p2.y, p3.y));
                    bool steep = hi - lo > 1.8f;
                    float hv = Hash(i * 3 + 1, j * 5 + 2);
                    var b = ground.At(ax + S * 0.5f, az + S * 0.5f);
                    if (steep) QuadUp(b, gnd, p0, p1, p2, p3, CityAtlas.Sand, hv < 0.5f ? rock : rockDark, Vector3.right, Vector3.up);
                    else QuadUp(b, gnd, p0, p1, p2, p3, ax > 1082f && hv < 0.6f ? CityAtlas.IcePlant : CityAtlas.DryGrass, W32, Vector3.right, Vector3.forward);
                    CanyonQuads++;
                }
            // Wind-bent cypress and oaks up on the slopes, a few boulders at the foot of the cuts.
            for (int r = 1; r <= 26; r++)
                for (int c = 101; c <= 109; c++)
                {
                    if (!Canyon.IsRockTile(c, r)) continue;
                    Rect(c, r, out float x0, out float z0, out _, out _);
                    float hv = Hash(c * 17 + 3, r * 29 + 1);
                    var at = new Vector3(x0 + 2f + Hash(r, c) * 6f, 0f, z0 + 2f + Hash(c, r * 3) * 6f);
                    float dist = DistToCanyon(at.x, at.z);
                    at.y = CanyonGround(at.x, at.z) - 0.2f;
                    if (dist > 6f && hv < 0.3f) { if (c >= 106 || hv < 0.12f) MontereyCypress(at, c * 131 + r); else Oak(at, 0.85f, c * 131 + r); }
                    else if (dist > 1.2f && dist < 3f && hv > 0.82f)
                        props.At(at).Blob(Mats.Lit("w.rock", new Color(0.46f, 0.4f, 0.34f), 0.1f), at + Vector3.up * 0.3f, new Vector3(1.3f, 0.8f, 1.1f) * (0.7f + 0.5f * hv));
                }
        }

        void CanyonRails()
        {
            // Guardrails on the cliff side of the road (columns 108-109 fall away to the sea) and along the car park's
            // edges; posts every two metres, a W-beam at 0.7 m, following the road's height.
            for (int r = 0; r < d.Rows; r++)
                for (int c = 96; c < d.Cols; c++)
                {
                    if (!CanyonDrive(c, r)) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
                    bool lot = Canyon.IsOverlookTile(c, r);
                    void Rail(int nc, int nr, Vector3 a, Vector3 e, Vector3 inward)
                    {
                        if (CanyonDrive(nc, nr) || !Canyon.IsRockTile(nc, nr)) return;
                        if (!lot && nc < 108) return;
                        RailRun(a + inward * 0.45f, e + inward * 0.45f, cx, cz);
                    }
                    Rail(c, r + 1, new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), Vector3.forward);
                    Rail(c, r - 1, new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), Vector3.back);
                    Rail(c - 1, r, new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), Vector3.right);
                    Rail(c + 1, r, new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), Vector3.left);
                }
        }

        void RailRun(Vector3 a, Vector3 e, float cx, float cz)
        {
            var b = props.At((a + e) * 0.5f);
            float len = Vector3.Distance(new Vector3(a.x, 0, a.z), new Vector3(e.x, 0, e.z));
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 2f));
            Vector3 prev = default;
            for (int k = 0; k <= n; k++)
            {
                var p = Vector3.Lerp(a, e, k / (float)n);
                p.y = HIn(p.x, p.z, cx, cz);
                b.Box(guardrail, guardrail, p + new Vector3(-0.07f, -0.3f, -0.07f), p + new Vector3(0.07f, 0.78f, 0.07f));
                var top = p + Vector3.up * 0.7f;
                if (k > 0) { b.Beam(guardrail, prev, top, 0.16f); GuardrailMetres += 2; }
                prev = top;
            }
        }

        // MARK: The overlook

        void Overlook()
        {
            var o = Canyon.Overlook;
            Rect(o.c0, o.c1, o.r0, o.r1, out float x0, out float z0, out float x1, out float z1);
            float h = (float)Canyon.OverlookHeight;
            var b = props.At((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
            // The retaining wall down to the bluff, a stone parapet and a rail along the cliff edge.
            var wallTint = C(0.7f, 0.66f, 0.58f);
            VQuad(ground.At(x1, (z0 + z1) * 0.5f), gnd, new Vector3(x1, -1f, z0), new Vector3(x1, h, z0), new Vector3(x1, h, z1), new Vector3(x1, -1f, z1), CityAtlas.Block, wallTint);
            b.ABox(gnd, CityAtlas.Block, C(0.82f, 0.79f, 0.72f), new Vector3(x1 - 0.5f, h, z0), new Vector3(x1, h + 0.75f, z1), gnd, CityAtlas.Quay, C(0.85f, 0.82f, 0.76f));
            for (float z = z0 + 1f; z < z1; z += 2f)
                b.Box(guardrail, guardrail, new Vector3(x1 - 0.3f, h + 0.75f, z - 0.04f), new Vector3(x1 - 0.2f, h + 1.15f, z + 0.04f));
            b.Box(guardrail, guardrail, new Vector3(x1 - 0.32f, h + 1.1f, z0), new Vector3(x1 - 0.18f, h + 1.18f, z1));
            // Bays painted along the inland side, nose to the view.
            for (float z = z0 + 1.5f; z < z1 - 1f; z += 3f)
                StripOnRoad(marks.At(x1 - 4f, z), line, new Vector3(x1 - 7.5f, 0f, z), new Vector3(x1 - 1.6f, 0f, z), 0.06f, (x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
            // Coin viewers on posts and two benches at the parapet, a lamp, the sign.
            var viewer = Mats.Lit("r7.viewer", new Color(0.16f, 0.42f, 0.36f), 0.5f, 0.3f);
            foreach (float z in new[] { z0 + 8f, z0 + 22f })
            {
                var at = new Vector3(x1 - 1.4f, h, z);
                b.Cylinder(metal, metal, at, 0.07f, 1.05f, 8);
                b.OrientedBox(viewer, viewer, at + Vector3.up * 1.05f, new Vector3(0.36f, 0.3f, 0.5f), 90f);
                b.OrientedBox(metal, metal, at + new Vector3(0.28f, 1.12f, -0.08f), new Vector3(0.12f, 0.12f, 0.06f), 90f);
                b.OrientedBox(metal, metal, at + new Vector3(0.28f, 1.12f, 0.08f), new Vector3(0.12f, 0.12f, 0.06f), 90f);
            }
            OverlookView = new Vector3(x1 - 2.2f, h + 1.6f, z0 + 8f);
            Bench(b, new Vector3(x1 - 1.6f, h, z0 + 15f), Vector3.left);
            Bench(b, new Vector3(x1 - 1.6f, h, z0 + 4f), Vector3.left);
            var lampAt = new Vector3(x0 + 8f, h, z1 - 1f);
            b.Frustum(lampPole, lampPole, lampAt, 0.11f, 0.07f, 6.8f, 6);
            b.Box(lampHead, lampHead, lampAt + new Vector3(-0.25f, 6.8f, -0.25f), lampAt + new Vector3(0.25f, 7.1f, 0.25f));
            LampPositions.Add(lampAt + Vector3.up * 6.6f);
            var signAt = new Vector3(x0 + 1.5f, h, z1 - 1.2f);
            b.Box(metal, metal, signAt + new Vector3(-0.06f, 0f, -0.06f), signAt + new Vector3(0.06f, 2.9f, 0.06f));
            BigSign(b, signAt + new Vector3(0f, 2.75f, 0.08f), Vector3.forward, "GULL POINT OVERLOOK", 0.65f);
            BigSign(b, signAt + new Vector3(0f, 2.75f, -0.08f), Vector3.back, "GULL POINT OVERLOOK", 0.65f);
            FarBox(x0, z0, x1, z1, Mathf.Max(0.3f, h), CityAtlas.Block, wallTint, CityAtlas.LotAsphalt);
        }

        // MARK: The Ember Hill tunnel

        /// <summary>The tunnel's lights (point lights, no shadows) - for the smoke test.</summary>
        public int TunnelLights { get; private set; }

        void Tunnel()
        {
            Rect(Round7Places.TunnelCol0, Round7Places.TunnelCol1, Round7Places.TunnelRow0, Round7Places.TunnelRow1, out float x0, out float z0, out float x1, out float z1);
            const float H = 7.2f, Slab = 1.1f;
            float zc = (z0 + z1) * 0.5f;
            var b = blocks.At((x0 + x1) * 0.5f, zc);
            var wallTile = C(0.86f, 0.86f, 0.82f);
            var concreteT = C(0.74f, 0.73f, 0.7f);
            // Side walls along the outer edges of the two footpaths: tiled inside, concrete outside.
            b.Wall(gnd, new Vector3(x1, 0f, z0 + 0.31f), new Vector3(x0, 0f, z0 + 0.31f), 0f, H, CityAtlas.Sidewalk, wallTile);
            b.Wall(gnd, new Vector3(x0, 0f, z1 - 0.31f), new Vector3(x1, 0f, z1 - 0.31f), 0f, H, CityAtlas.Sidewalk, wallTile);
            b.ABox(gnd, CityAtlas.Block, concreteT, new Vector3(x0, 0f, z0 - 0.2f), new Vector3(x1, H + Slab, z0 + 0.3f), gnd, CityAtlas.Lawn, W32);
            b.ABox(gnd, CityAtlas.Block, concreteT, new Vector3(x0, 0f, z1 - 0.3f), new Vector3(x1, H + Slab, z1 + 0.2f), gnd, CityAtlas.Lawn, W32);
            // The roof slab: a dark soffit underneath with cross beams, a lawn deck on top (a small park over the road).
            var soffit = Mats.Lit("r7.soffit", new Color(0.3f, 0.3f, 0.31f), 0.2f);
            b.Quad(soffit, new Vector3(x0, H, z0), new Vector3(x1, H, z0), new Vector3(x1, H, z1), new Vector3(x0, H, z1), Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
            QuadUp(b, gnd, new Vector3(x0, H + Slab, z0), new Vector3(x0, H + Slab, z1), new Vector3(x1, H + Slab, z1), new Vector3(x1, H + Slab, z0), CityAtlas.Lawn, W32, Vector3.right, Vector3.forward);
            for (float x = x0 + 5f; x < x1; x += 10f)
                b.Box(soffit, soffit, new Vector3(x - 0.35f, H - 0.7f, z0 + 0.3f), new Vector3(x + 0.35f, H, z1 - 0.3f));
            // Portals (round 8: cut into the hill): a deep concrete collar round each opening with pilasters and a cornice,
            // the name, lamps under the lintel, and stepped wing walls falling away along the footpaths, holding the earth.
            var collar = C(0.8f, 0.78f, 0.74f);
            var lamp = PropKit.Glow("r8.tunnel.portal", new Color(1f, 0.92f, 0.75f), new Color(3.4f, 3f, 2.4f), new Color(3.4f, 3f, 2.4f));
            var amberHead = PropKit.Glow("r8.tunnel.amber2", new Color(1f, 0.62f, 0.12f), new Color(2.6f, 1.4f, 0.2f), new Color(2.6f, 1.4f, 0.2f));
            foreach (var (x, outward) in new[] { (x0, -1f), (x1, 1f) })
            {
                b.ABox(gnd, CityAtlas.Block, collar, new Vector3(x - 0.45f, H - 0.9f, z0 - 0.4f), new Vector3(x + 0.45f, H + Slab + 0.7f, z1 + 0.4f), gnd, CityAtlas.Quay, C(0.8f, 0.8f, 0.78f));
                // The collar standing proud of the headwall, its pilasters down to the footpaths, a cornice on top.
                float xo = x + outward * 0.9f;
                b.ABox(gnd, CityAtlas.Block, collar, new Vector3(Mathf.Min(x, xo), H - 0.55f, z0 + 0.3f), new Vector3(Mathf.Max(x, xo), H + 0.25f, z1 - 0.3f), gnd, CityAtlas.Quay, collar);
                foreach (float z in new[] { z0 + 0.3f, z1 - 1.5f })
                    b.ABox(gnd, CityAtlas.Block, collar, new Vector3(Mathf.Min(x, xo), 0f, z), new Vector3(Mathf.Max(x, xo), H - 0.55f, z + 1.2f), gnd, CityAtlas.Quay, collar);
                b.ABox(gnd, CityAtlas.Block, C(0.7f, 0.68f, 0.64f), new Vector3(Mathf.Min(x, x + outward * 1.15f), H + Slab + 0.55f, z0 - 0.5f), new Vector3(Mathf.Max(x, x + outward * 1.15f), H + Slab + 0.85f, z1 + 0.5f), gnd, CityAtlas.Quay, C(0.7f, 0.68f, 0.64f));
                BigSign(props.At(x, zc), new Vector3(xo + outward * 0.05f, H - 0.15f, zc), new Vector3(outward, 0f, 0f), "EMBER HILL TUNNEL", 0.9f);
                // Lamps under the lintel (lit day and night) and an amber light on each pilaster.
                var lb0 = props.At(x, zc);
                for (float z = z0 + 4f; z < z1 - 3f; z += 6.5f)
                    lb0.Box(lamp, lamp, new Vector3(Mathf.Min(xo, xo - outward * 0.5f), H - 0.62f, z - 0.5f), new Vector3(Mathf.Max(xo, xo - outward * 0.5f), H - 0.55f, z + 0.5f));
                foreach (float z in new[] { z0 + 0.9f, z1 - 0.9f })
                    lb0.Box(amberHead, amberHead, new Vector3(xo + outward * 0.02f - 0.08f, 3.4f, z - 0.16f), new Vector3(xo + outward * 0.02f + 0.08f, 3.72f, z + 0.16f));
                // Wing walls: stepped down from the hill to the pavement along both footpaths.
                foreach (float z in new[] { z0, z1 })
                {
                    float sgn = z == z0 ? -1f : 1f;
                    var wb = props.At(x, z);
                    for (int k = 0; k < 4; k++)
                    {
                        float xa = x + outward * (0.9f + k * 1.4f), xb2 = x + outward * (0.9f + (k + 1) * 1.4f);
                        float top = Mathf.Lerp(H + Slab + 0.4f, 1.4f, (k + 1) / 4f);
                        wb.ABox(gnd, CityAtlas.Block, concreteT, new Vector3(Mathf.Min(xa, xb2), 0f, z - 0.3f * sgn - 0.3f), new Vector3(Mathf.Max(xa, xb2), top, z - 0.3f * sgn + 0.3f), gnd, CityAtlas.Quay, concreteT);
                    }
                }
            }
            // Railings between the footpaths and the road inside.
            foreach (float z in new[] { z0 + Tile, z1 - Tile })
            {
                var pb = props.At((x0 + x1) * 0.5f, z);
                for (float x = x0 + 1f; x <= x1 - 1f; x += 2.5f) pb.Box(guardrail, guardrail, new Vector3(x - 0.04f, Kerb, z - 0.04f), new Vector3(x + 0.04f, Kerb + 1.0f, z + 0.04f));
                pb.Box(guardrail, guardrail, new Vector3(x0 + 1f, Kerb + 0.95f, z - 0.05f), new Vector3(x1 - 1f, Kerb + 1.02f, z + 0.05f));
            }
            // Light strips along each lane (on day and night: the tunnel is lit), and amber marker lights low on the walls.
            var strip = PropKit.Glow("r7.tunnel.strip", new Color(1f, 0.95f, 0.85f), new Color(3.2f, 3f, 2.6f), new Color(3.2f, 3f, 2.6f));
            var amber = PropKit.Glow("r7.tunnel.amber", new Color(1f, 0.6f, 0.15f), new Color(2.2f, 1.2f, 0.2f), new Color(2.2f, 1.2f, 0.2f));
            var lb = props.At((x0 + x1) * 0.5f, zc);
            foreach (float z in new[] { zc - 6.5f, zc - 2f, zc + 2f, zc + 6.5f, z0 + 5f, z1 - 5f })
                for (float x = x0 + 1.5f; x < x1 - 1f; x += 4f)
                    lb.Box(strip, strip, new Vector3(x, H - 0.72f, z - 0.12f), new Vector3(x + 2.6f, H - 0.68f, z + 0.12f));
            foreach (float z in new[] { z0 + 0.32f, z1 - 0.32f })
                for (float x = x0 + 3f; x < x1; x += 6f)
                    lb.Box(amber, amber, new Vector3(x - 0.15f, 0.9f, z - 0.02f), new Vector3(x + 0.15f, 1.0f, z + 0.02f));
            TunnelHill(x0, z0, x1, z1, H + Slab);
            // Point lights inside so the walls and people read (no shadows; a few metres of range each).
            var lights = new GameObject("TunnelLights").transform;
            lights.SetParent(root, false);
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("TunnelLight");
                go.transform.SetParent(lights, false);
                go.transform.position = new Vector3(x0 + 10f + i * 20f, H - 1.2f, zc);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.93f, 0.82f);
                l.intensity = 2.4f;
                l.range = 24f;
                l.shadows = LightShadows.None;
                TunnelLights++;
            }
            // A roof the audio's look straight up can hit (the street echo), and the far version of the box.
            solids.Box(new Vector3(x0, H, z0), new Vector3(x1, H + Slab, z1));
            var fb = far.At((x0 + x1) * 0.5f, zc);
            fb.ABox(gnd, CityAtlas.Block, concreteT, new Vector3(x0, 0, z0), new Vector3(x1, H + Slab, z1), null, default, null, 0f);
            // The far hill: the same height function on a coarse grid.
            const float FS = 10f;
            for (float x = x0; x < x1 - 0.1f; x += FS)
                for (float z = z0; z < z1 - 0.1f; z += FS)
                {
                    float xa = x, xb = Mathf.Min(x1, x + FS), za = z, zb = Mathf.Min(z1, z + FS);
                    QuadUp(fb, gnd, new Vector3(xa, HillH(xa, za, x0, z0, x1, z1, H + Slab), za), new Vector3(xa, HillH(xa, zb, x0, z0, x1, z1, H + Slab), zb),
                           new Vector3(xb, HillH(xb, zb, x0, z0, x1, z1, H + Slab), zb), new Vector3(xb, HillH(xb, za, x0, z0, x1, z1, H + Slab), za), CityAtlas.DryGrass, C(0.8f, 0.85f, 0.7f), Vector3.right, Vector3.forward);
                }
        }

        // MARK: Round 8 - the hill over the tunnel

        /// <summary>For the notes and the smoke test: the hill's quads, trees and retaining-wall metres.</summary>
        public int TunnelHillQuads { get; private set; }
        public int TunnelHillTrees { get; private set; }

        /// <summary>Ember Hill over the tunnel (metres above the street): level with the portal cornices at both ends,
        /// rising to a rounded crown about 16 m up in the middle, a little lower along its flanks, with some lumps.</summary>
        static float HillH(float x, float z, float x0, float z0, float x1, float z1, float roof)
        {
            float dp = Mathf.Min(x - x0, x1 - x);                        // metres from the nearer portal
            float sx = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((dp - 0.6f) / 17f));
            float zc = (z0 + z1) * 0.5f, hz = (z1 - z0) * 0.5f;
            float wz = Mathf.Clamp01(Mathf.Abs(z - zc) / hz);
            float sz = 1f - 0.42f * wz * wz;
            float lumps = (Mathf.PerlinNoise(x * 0.09f + 7.3f, z * 0.09f + 2.1f) - 0.5f) * 2.4f + (Mathf.PerlinNoise(x * 0.27f, z * 0.27f + 5f) - 0.5f) * 0.6f;
            return roof + 0.75f + sx * (7.2f * sz + lumps);
        }

        /// <summary>Round 8 (phase 14): the tunnel reads as a bore through Ember Hill rather than a box over the road -
        /// a grassy hill with rock where it's steep, rubble-stone retaining walls along its flanks (holding it back from the
        /// houses either side), boulders at the portals' shoulders, oaks, cypresses and shrubs on top.</summary>
        void TunnelHill(float x0, float z0, float x1, float z1, float roof)
        {
            const float S = 2.5f;
            int nx = Mathf.RoundToInt((x1 - x0) / S), nz = Mathf.RoundToInt((z1 - z0) / S);
            var hs = new float[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                    hs[i, j] = HillH(x0 + i * S, z0 + j * S, x0, z0, x1, z1, roof);
            var rock = C(0.5f, 0.48f, 0.45f);
            var rockDark = C(0.4f, 0.38f, 0.36f);
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float ax = x0 + i * S, az = z0 + j * S;
                    var p0 = new Vector3(ax, hs[i, j], az); var p1 = new Vector3(ax, hs[i, j + 1], az + S);
                    var p2 = new Vector3(ax + S, hs[i + 1, j + 1], az + S); var p3 = new Vector3(ax + S, hs[i + 1, j], az);
                    float lo = Mathf.Min(Mathf.Min(p0.y, p1.y), Mathf.Min(p2.y, p3.y)), hi = Mathf.Max(Mathf.Max(p0.y, p1.y), Mathf.Max(p2.y, p3.y));
                    float hv = Hash(i * 7 + 3, j * 11 + 5);
                    var gb = ground.At(ax + S * 0.5f, az + S * 0.5f);
                    if (hi - lo > 1.7f) QuadUp(gb, gnd, p0, p1, p2, p3, CityAtlas.Sand, (Mathf.PerlinNoise(ax * 0.1f, az * 0.1f) < 0.5f) ? rock : rockDark, Vector3.right, Vector3.up);
                    else
                    {
                        // Patches of dry grass by a smooth noise (not quad by quad: that read as a chequerboard).
                        bool dry = Mathf.PerlinNoise(ax * 0.06f + 3.7f, az * 0.06f + 8.1f) > 0.62f;
                        QuadUp(gb, gnd, p0, p1, p2, p3, dry ? CityAtlas.DryGrass : CityAtlas.Lawn, dry ? W32 : C(0.86f, 0.95f, 0.82f), Vector3.right, Vector3.forward);
                    }
                    TunnelHillQuads++;
                }
            // Retaining walls along both flanks: rubble stone from the tunnel's walls up to the hill's edge, a coping on top.
            var stone = C(0.66f, 0.6f, 0.52f);
            foreach (var (z, j) in new[] { (z0, 0), (z1, nz) })
            {
                float face = z == z0 ? -1f : 1f;
                var wb = props.At((x0 + x1) * 0.5f, z);
                for (int i = 0; i < nx; i++)
                {
                    float xa = x0 + i * S, xb = xa + S;
                    var a0 = new Vector3(face < 0 ? xb : xa, roof - 0.4f, z + face * 0.21f);
                    var e0 = new Vector3(face < 0 ? xa : xb, roof - 0.4f, z + face * 0.21f);
                    var a1 = new Vector3(a0.x, (face < 0 ? hs[i + 1, j] : hs[i, j]) + 0.35f, a0.z);
                    var e1 = new Vector3(e0.x, (face < 0 ? hs[i, j] : hs[i + 1, j]) + 0.35f, e0.z);
                    VQuad(wb, gnd, a0, a1, e1, e0, CityAtlas.Block, stone);
                    // Coping: a narrow cap along the top of the wall.
                    wb.ABox(gnd, CityAtlas.Quay, C(0.75f, 0.72f, 0.66f), new Vector3(xa, Mathf.Min(a1.y, e1.y) - 0.05f, z + face * 0.21f - 0.22f), new Vector3(xb, Mathf.Max(a1.y, e1.y) + 0.08f, z + face * 0.21f + 0.22f), gnd, CityAtlas.Quay, C(0.75f, 0.72f, 0.66f));
                }
            }
            // Boulders where the hill meets the portals, the odd one up the slope.
            var boulder = Mats.Lit("w.rock", new Color(0.46f, 0.4f, 0.34f), 0.1f);
            foreach (float x in new[] { x0, x1 })
            {
                float inward = x == x0 ? 1f : -1f;
                for (int k = 0; k < 5; k++)
                {
                    float z = Mathf.Lerp(z0 + 3f, z1 - 3f, k / 4f) + (Hash(k, (int)x) - 0.5f) * 3f;
                    float xx = x + inward * (1.2f + Hash(k + 3, (int)x) * 3f);
                    float y = HillH(xx, z, x0, z0, x1, z1, roof);
                    props.At(xx, z).Blob(boulder, new Vector3(xx, y + 0.25f, z), new Vector3(1.5f, 0.9f, 1.3f) * (0.7f + 0.6f * Hash(k * 5, (int)z)));
                }
            }
            // Trees and shrubs on top, kept off the portal faces.
            var shrub = Mats.Lit("r7.shrub", new Color(0.2f, 0.34f, 0.16f), 0.15f);
            for (int k = 0; k < 16; k++)
            {
                float hx = Hash(k * 13 + 1, 77), hz = Hash(k * 7 + 3, 91);
                float x = Mathf.Lerp(x0 + 9f, x1 - 9f, hx), z = Mathf.Lerp(z0 + 3.5f, z1 - 3.5f, hz);
                float y = HillH(x, z, x0, z0, x1, z1, roof) - 0.2f;
                var at = new Vector3(x, y, z);
                if (k % 4 == 3) MontereyCypress(at, 6100 + k * 17);
                else if (k < 10) Oak(at, 0.7f + 0.3f * Hash(k, 5), 6200 + k * 31);
                else props.At(at).Blob(shrub, at + Vector3.up * 0.5f, new Vector3(1.6f, 0.9f, 1.3f) * (0.8f + 0.5f * Hash(k, 9)));
                TunnelHillTrees++;
            }
        }
    }
}
