using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Trees and plants, all cheap solid geometry (no alpha) merged into the chunk meshes, each with a one-blob stand-in
    /// in the far layer: Mexican fan palms lining Brisa Boulevard and Tidewater Drive, Canary date palms on the
    /// boardwalk and Aurora Plaza, eucalyptus and cypress in the hill parks, jacarandas and citrus in Paloma Hills,
    /// coast live oaks, wind-bent Monterey cypress on Gull Point, oleanders on the expressway, shrubs and hedges.
    /// </summary>
    public sealed partial class CityBuilder
    {
        Material palmTrunk, palmFrond, palmDead, dateTrunk, dateFrond, eucBark, eucLeaf, cypressMat, jacarandaMat, oakMat,
                 citrusMat, orangeMat, shrub, oleander, oleanderFlower, montereyMat, streetTree;

        void MakeNatureMaterials()
        {
            palmTrunk = Mats.Lit("v.palmtrunk", new Color(0.42f, 0.36f, 0.3f), 0.1f);
            palmFrond = Mats.Lit("v.palmfrond", new Color(0.32f, 0.44f, 0.16f), 0.25f);
            palmDead = Mats.Lit("v.palmdead", new Color(0.48f, 0.38f, 0.24f), 0.05f);
            dateTrunk = Mats.Lit("v.datetrunk", new Color(0.46f, 0.36f, 0.24f), 0.08f);
            dateFrond = Mats.Lit("v.datefrond", new Color(0.24f, 0.4f, 0.2f), 0.3f);
            eucBark = Mats.Lit("v.eucbark", new Color(0.78f, 0.74f, 0.66f), 0.15f);
            eucLeaf = Mats.Lit("v.eucleaf", new Color(0.36f, 0.44f, 0.32f), 0.2f);
            cypressMat = Mats.Lit("v.cypress", new Color(0.12f, 0.24f, 0.12f), 0.15f);
            jacarandaMat = Mats.Lit("v.jacaranda", new Color(0.55f, 0.42f, 0.8f), 0.2f);
            oakMat = Mats.Lit("v.oak", new Color(0.2f, 0.3f, 0.14f), 0.12f);
            citrusMat = Mats.Lit("v.citrus", new Color(0.16f, 0.34f, 0.12f), 0.4f);
            orangeMat = Mats.Lit("v.orange", new Color(0.95f, 0.55f, 0.08f), 0.5f);
            shrub = Mats.Lit("v.shrub", new Color(0.2f, 0.36f, 0.16f), 0.15f);
            oleander = Mats.Lit("v.oleander", new Color(0.18f, 0.32f, 0.16f), 0.3f);
            oleanderFlower = Mats.Lit("v.oleanderflower", new Color(0.92f, 0.5f, 0.66f), 0.2f);
            montereyMat = Mats.Lit("v.monterey", new Color(0.14f, 0.25f, 0.15f), 0.15f);
            streetTree = Mats.Lit("v.streettree", new Color(0.22f, 0.38f, 0.16f), 0.15f);
        }

        /// <summary>A double-sided quad strip along `pts`, `w[i]` wide at each point, across `side`.</summary>
        void Strip(MeshBuilder b, Material m, Vector3[] pts, float[] w, Vector3 side)
        {
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                var a0 = pts[i] - side * w[i]; var a1 = pts[i] + side * w[i];
                var b0 = pts[i + 1] - side * w[i + 1]; var b1 = pts[i + 1] + side * w[i + 1];
                b.Quad(m, a0, b0, b1, a1, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(m, a1, b1, b0, a0, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
        }

        static readonly Vector3[] frondPts = new Vector3[4];
        static readonly float[] frondW = new float[4];

        /// <summary>A Mexican fan palm: a tall slender trunk with a slight lean, a skirt of dead fronds, a tight crown.</summary>
        void FanPalm(Vector3 at, float scale, int seed)
        {
            var b = veg.At(at);
            at.y = Mathf.Max(at.y, Kerb);
            float h = (13f + 9f * Hash(seed, 31)) * scale;
            var lean = new Vector3(Hash(seed, 32) - 0.5f, 0, Hash(seed, 33) - 0.5f) * 1.2f;
            var p0 = at; var p1 = at + Vector3.up * (h * 0.5f) + lean * 0.3f; var top = at + Vector3.up * h + lean;
            b.Frustum(palmTrunk, null, p0, 0.32f * scale, 0.22f * scale, h * 0.5f + 0.05f, 6);
            Segment(b, palmTrunk, p1, top, 0.22f * scale, 0.19f * scale);
            // The skirt and the knob.
            b.Frustum(palmDead, null, top + Vector3.down * 1.8f * scale, 0.32f * scale, 0.75f * scale, 1.6f * scale, 7);
            b.Blob(palmDead, top + Vector3.up * 0.1f, new Vector3(0.55f, 0.45f, 0.55f) * scale);
            int fronds = 11;
            for (int k = 0; k < fronds; k++)
            {
                float a = (k + Hash(seed, k) * 0.5f) * Mathf.PI * 2f / fronds;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float lift = (k % 3 == 0 ? 0.5f : k % 3 == 1 ? 0.1f : -0.3f);
                var side = Vector3.Cross(dir, Vector3.up);
                for (int i = 0; i < 4; i++)
                {
                    float t = i / 3f;
                    frondPts[i] = top + (dir * (2.4f * t) + Vector3.up * (lift * 2.2f * t - 0.9f * t * t)) * scale;
                    frondW[i] = (i == 0 ? 0.08f : i == 1 ? 0.55f : i == 2 ? 0.75f : 0.35f) * scale;
                }
                Strip(b, palmFrond, frondPts, frondW, side);
            }
            far.At(at); // keep the same chunk index for the stand-in
            var fb = farVeg.At(at);
            fb.Beam(palmTrunk, at, top, 0.4f * scale);
            fb.Blob(palmFrond, top, new Vector3(2.2f, 1.0f, 2.2f) * scale);
        }

        void Segment(MeshBuilder b, Material m, Vector3 from, Vector3 to, float r0, float r1)
        {
            // A tapered six-sided tube between two points (a leaning trunk).
            var d = to - from;
            var f = d.normalized;
            var side = Vector3.Cross(f, Mathf.Abs(f.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            var up = Vector3.Cross(side, f);
            for (int i = 0; i < 6; i++)
            {
                float a0 = i * Mathf.PI / 3, a1 = (i + 1) * Mathf.PI / 3;
                var o0 = side * Mathf.Cos(a0) + up * Mathf.Sin(a0);
                var o1 = side * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                b.Quad(m, from + o0 * r0, to + o0 * r1, to + o1 * r1, from + o1 * r0, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
        }

        /// <summary>A Canary Island date palm: a thick trunk, a pineapple knob and a big arching crown.</summary>
        void DatePalm(Vector3 at, float scale, int seed)
        {
            var b = veg.At(at);
            at.y = Mathf.Max(at.y, Kerb);
            float h = (6f + 4f * Hash(seed, 41)) * scale;
            var top = at + Vector3.up * h;
            b.Frustum(dateTrunk, null, at, 0.55f * scale, 0.45f * scale, h, 7);
            // Leaf-base rings on the trunk.
            for (float y = 0.8f; y < h - 0.5f; y += 0.9f) b.Frustum(dateTrunk, null, at + Vector3.up * y, 0.5f * scale, 0.56f * scale, 0.3f, 7);
            b.Blob(dateTrunk, top + Vector3.up * 0.2f, new Vector3(0.75f, 0.7f, 0.75f) * scale);
            int fronds = 14;
            for (int k = 0; k < fronds; k++)
            {
                float a = (k + Hash(seed, k + 7) * 0.6f) * Mathf.PI * 2f / fronds;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float up = k % 2 == 0 ? 1.4f : 0.6f;
                var side = Vector3.Cross(dir, Vector3.up);
                for (int i = 0; i < 4; i++)
                {
                    float t = i / 3f;
                    frondPts[i] = top + (dir * (4.2f * t) + Vector3.up * (up * 2.4f * t - 2.8f * t * t)) * scale;
                    frondW[i] = (i == 0 ? 0.12f : i == 1 ? 0.65f : i == 2 ? 0.55f : 0.08f) * scale;
                }
                Strip(b, dateFrond, frondPts, frondW, side);
            }
            var fb = farVeg.At(at);
            fb.Beam(dateTrunk, at, top, 0.9f * scale);
            fb.Blob(dateFrond, top + Vector3.up * 0.3f, new Vector3(3.6f, 1.6f, 3.6f) * scale);
        }

        void Eucalyptus(Vector3 at, float scale, int seed)
        {
            var b = veg.At(at);
            float h = (16f + 10f * Hash(seed, 51)) * scale;
            var bend = new Vector3(Hash(seed, 52) - 0.5f, 0, Hash(seed, 53) - 0.5f) * 2.5f;
            var mid = at + Vector3.up * (h * 0.55f) + bend * 0.4f;
            var top = at + Vector3.up * h + bend;
            Segment(b, eucBark, at, mid, 0.45f * scale, 0.3f * scale);
            Segment(b, eucBark, mid, top, 0.3f * scale, 0.12f * scale);
            for (int k = 0; k < 6; k++)
            {
                float a = k * 1.1f + Hash(seed, k) * 2f;
                float y = h * (0.45f + 0.5f * Hash(seed, k + 11));
                var c = at + bend * (y / h) + Vector3.up * y + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (2.2f + 1.5f * Hash(seed, k + 3)) * scale;
                b.Beam(eucBark, at + bend * (y / h) + Vector3.up * (y - 2f), c, 0.12f * scale);
                b.Blob(eucLeaf, c + Vector3.down * 0.4f, new Vector3(2.4f, 1.6f, 2.2f) * scale * (0.7f + 0.4f * Hash(seed, k + 21)));
            }
            var fb = farVeg.At(at);
            fb.Beam(eucBark, at, top, 0.7f * scale);
            fb.Blob(eucLeaf, at + Vector3.up * (h * 0.75f) + bend * 0.7f, new Vector3(4.5f, h * 0.3f, 4.5f) * scale);
        }

        void ItalianCypress(Vector3 at, float scale)
        {
            float h = 9f * scale;
            veg.At(at).Blob(cypressMat, at + Vector3.up * (h * 0.55f), new Vector3(1.0f, h * 0.55f, 1.0f) * Mathf.Max(0.7f, scale));
            veg.At(at).Cylinder(trunk, null, at, 0.15f, 1.2f, 5);
            farVeg.At(at).Blob(cypressMat, at + Vector3.up * (h * 0.55f), new Vector3(1.0f, h * 0.55f, 1.0f));
        }

        void MontereyCypress(Vector3 at, int seed)
        {
            var b = veg.At(at);
            var lean = new Vector3(-2.5f, 0, 0.8f);
            var top = at + Vector3.up * 6f + lean;
            Segment(b, trunk, at, top, 0.5f, 0.3f);
            for (int k = 0; k < 4; k++)
            {
                var c = top + new Vector3(-1.5f + k * 1.6f - 2f, 0.6f + Hash(seed, k) * 1.2f, (Hash(seed, k + 4) - 0.5f) * 3f);
                b.Blob(montereyMat, c, new Vector3(3.4f, 1.1f, 2.6f));
            }
            farVeg.At(at).Blob(montereyMat, top + Vector3.up * 1f, new Vector3(6f, 1.8f, 4f));
        }

        void Jacaranda(Vector3 at, float scale, int seed)
        {
            var b = veg.At(at);
            at.y = Mathf.Max(at.y, Kerb);
            float h = 4.2f * scale;
            b.Frustum(trunk, null, at, 0.22f * scale, 0.15f * scale, h, 6);
            for (int k = 0; k < 4; k++)
            {
                float a = k * 1.57f + Hash(seed, k);
                var c = at + Vector3.up * (h + 0.6f + 0.6f * Hash(seed, k + 2)) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.6f * scale;
                b.Blob(k == 3 ? streetTree : jacarandaMat, c, new Vector3(2.2f, 1.3f, 2.2f) * scale);
            }
            farVeg.At(at).Blob(jacarandaMat, at + Vector3.up * (h + 1f), new Vector3(3.2f, 1.8f, 3.2f) * scale);
        }

        void CitrusTree(Vector3 at, int seed)
        {
            var b = veg.At(at);
            at.y = Mathf.Max(at.y, Kerb);
            b.Frustum(trunk, null, at, 0.12f, 0.1f, 1.0f, 5);
            var c = at + Vector3.up * 2.1f;
            b.Blob(citrusMat, c, new Vector3(1.5f, 1.3f, 1.5f));
            for (int k = 0; k < 6; k++)
            {
                float a = k * 1.05f + Hash(seed, k);
                b.Blob(orangeMat, c + new Vector3(Mathf.Cos(a) * 1.3f, (Hash(seed, k + 9) - 0.4f) * 1.4f, Mathf.Sin(a) * 1.3f), new Vector3(0.12f, 0.12f, 0.12f));
            }
        }

        void Oak(Vector3 at, float scale, int seed, bool farOnly = false)
        {
            if (!farOnly)
            {
                var b = veg.At(at);
                b.Frustum(trunk, null, at, 0.4f * scale, 0.28f * scale, 2.6f * scale, 6);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * 1.6f + Hash(seed, k);
                    var c = at + Vector3.up * (3.6f + Hash(seed, k + 5)) * scale + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 2.3f * scale;
                    b.Blob(oakMat, c, new Vector3(3.0f, 1.7f, 3.0f) * scale);
                }
            }
            farVeg.At(at).Blob(oakMat, at + Vector3.up * 4f * scale, new Vector3(4.6f, 2.4f, 4.6f) * scale);
        }

        /// <summary>A round street tree (the old Tree, kept for the docks plazas and some streets).</summary>
        void Tree(MeshBuilder b, float x, float z, float s)
        {
            int kind = Mathf.FloorToInt(Hash((int)(x * 7), (int)(z * 3)) * 3f) % 3;
            float trunkH = (kind == 2 ? 3.4f : 2.4f) * s;
            b.Cylinder(trunk, null, new Vector3(x, Kerb, z), 0.2f * s, trunkH * 0.55f, 6);
            b.Cylinder(trunk, trunk, new Vector3(x, Kerb + trunkH * 0.55f, z), 0.13f * s, trunkH * 0.5f, 6);
            float top = Kerb + trunkH;
            if (kind == 2)
            {
                b.Blob(streetTree, new Vector3(x, top + 1.2f * s, z), new Vector3(1.1f, 2.4f, 1.1f) * s);
                b.Blob(leavesDark, new Vector3(x + 0.2f * s, top + 2.6f * s, z - 0.1f * s), new Vector3(0.8f, 1.6f, 0.8f) * s);
                return;
            }
            float w = kind == 0 ? 1.0f : 1.25f;
            b.Blob(streetTree, new Vector3(x, top + 0.9f * s, z), new Vector3(1.9f * w, 1.4f, 1.9f * w) * s);
            b.Blob(leavesDark, new Vector3(x - 0.9f * s, top + 0.5f * s, z + 0.5f * s), new Vector3(1.2f * w, 1.0f, 1.2f * w) * s);
            b.Blob(leavesDark, new Vector3(x + 0.8f * s, top + 0.6f * s, z - 0.6f * s), new Vector3(1.1f * w, 1.0f, 1.1f * w) * s);
            b.Blob(streetTree, new Vector3(x + 0.2f * s, top + 1.9f * s, z + 0.1f * s), new Vector3(1.2f * w, 1.0f, 1.2f * w) * s);
            farVeg.At(x, z).Blob(streetTree, new Vector3(x, top + 1.2f * s, z), new Vector3(2.2f, 1.8f, 2.2f) * s);
        }

        /// <summary>Where the trees go: by street and by landuse.</summary>
        void Vegetation()
        {
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    var k = K(c, r);
                    char lu = LU(c, r);
                    if (Round7Places.InTunnelTile(c, r)) continue;   // round 7: no street trees under the tunnel roof
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    var centre = new Vector3((x0 + x1) / 2, Kerb, (z0 + z1) / 2);
                    int seed = c * 131 + r * 71;
                    float hv = Hash(c * 3 + 7, r * 11 + 1);
                    if (k == TileKind.Sidewalk)
                    {
                        // The kerb side and the street it faces.
                        TileCoord roadT; Vector3 toRoad;
                        if (Road(c, r + 1)) { roadT = new TileCoord(c, r + 1); toRoad = Vector3.back; }
                        else if (Road(c, r - 1)) { roadT = new TileCoord(c, r - 1); toRoad = Vector3.forward; }
                        else if (Road(c - 1, r)) { roadT = new TileCoord(c - 1, r); toRoad = Vector3.left; }
                        else if (Road(c + 1, r)) { roadT = new TileCoord(c + 1, r); toRoad = Vector3.right; }
                        else continue;
                        // Not at the corners (the signals and signs stand there).
                        if (RunH(roadT.Col, roadT.Row) > 2 && RunV(roadT.Col, roadT.Row) > 2) continue;
                        string street = d.StreetAt(roadT);
                        var at = centre + toRoad * 3.6f + Vector3.Cross(Vector3.up, toRoad) * 2.5f;
                        bool odd = (c + r) % 2 == 1;
                        if (street == "Brisa Boulevard" || street == "Tidewater Drive")
                        {
                            if (odd) FanPalm(at, 1.05f, seed);
                        }
                        else if (street == "Harbor Avenue" && c >= 36)
                        {
                            if (odd) { if (hv < 0.5f) DatePalm(at, 0.75f, seed); else Tree(veg.At(at), at.x, at.z, 1.1f); }
                        }
                        else if (street == "Calle Alba" || street == "Calle Lucero" || street == "Marisma Avenue" || street == "Ocaso Avenue")
                        {
                            if (odd && hv < 0.75f) { if (hv < 0.35f) Jacaranda(at, 1f, seed); else FanPalm(at, 0.95f, seed); }
                        }
                        else if (odd && hv < 0.4f && lu == '.')
                        {
                            char inner = LU(c - (int)toRoad.x, r + (int)toRoad.z);
                            if (inner == 'v' || inner == 'e') { if (hv < 0.15f) Tree(veg.At(at), at.x, at.z, 0.75f); }
                            else if (inner == 'm' || inner == 'k') { if (hv < 0.25f) Jacaranda(at, 0.9f, seed); else FanPalm(at, 0.9f, seed); }
                            else if (inner == 'T' || inner == 'D' || inner == 'o' || inner == 'n') { if (hv < 0.3f) Tree(veg.At(at), at.x, at.z, 0.8f); }
                        }
                        continue;
                    }
                    if (k == TileKind.Plaza)
                    {
                        if (lu == 'H')
                        {
                            // Hill parks: oaks, eucalyptus and the odd cypress on golden grass.
                            var p = centre + new Vector3((hv - 0.5f) * 5f, 0, (Hash(r, c) - 0.5f) * 5f);
                            if (hv < 0.35f) Eucalyptus(p, 0.9f + 0.3f * hv, seed);
                            else if (hv < 0.75f) Oak(p, 0.9f, seed);
                            else ItalianCypress(p, 1f);
                        }
                        else if (lu == 'Z')
                        {
                            if ((c + r) % 2 == 0) DatePalm(centre, 0.85f, seed);
                            else { CafeTable(centre + new Vector3(-2f, 0, 1.5f), seed); CafeTable(centre + new Vector3(2f, 0, -1.5f), seed + 1); }
                        }
                        else if (lu == 'K')
                        {
                            if (r % 3 == 0) DatePalm(centre + Vector3.right * 2.5f, 0.85f, seed);
                        }
                        else
                        {
                            Tree(veg.At(centre), x0 + Tile / 2 + (Hash(c, r) - 0.5f) * 4, z0 + Tile / 2 + (Hash(r, c) - 0.5f) * 4, 0.8f + 0.5f * Hash(c * 3, r));
                        }
                        continue;
                    }
                    if (k == TileKind.Grass && lu == 'H')
                    {
                        // Gull Point: wind-bent cypress near the cliffs, ice plant everywhere.
                        if (hv < 0.12f || (c >= 107 && hv < 0.3f)) MontereyCypress(centre + new Vector3((hv - 0.15f) * 8f, 0.05f, 0), seed);
                    }
                }
        }
    }
}
