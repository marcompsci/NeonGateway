using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The buildings, lot by lot. Each connected block of building tiles is split by its landuse (see
    /// District.Landuse) into rectangles, and each rectangle is built in its style: Victorian and Edwardian rows that
    /// step up the hills, Spanish-revival bungalows and courtyard apartments, glass towers with setbacks, Art Deco
    /// tiers, brick lofts, neon mid-rises, strip malls, a gas station, a diner, motels, a car wash, warehouses, the
    /// terminal office, wharf sheds and beach shacks. Every building also drops a plain box into the chunk's far
    /// layer (LOD1) and a collision box for the camera.
    /// </summary>
    public sealed partial class CityBuilder
    {
        Material trim, doorWood, ironRail, glassDark, neonPink, neonTeal, neonGold, signalPole;

        static readonly Color[] Victorian =
        {
            new Color(0.93f, 0.74f, 0.77f), new Color(0.71f, 0.86f, 0.78f), new Color(0.96f, 0.88f, 0.62f), new Color(0.67f, 0.79f, 0.91f),
            new Color(0.79f, 0.72f, 0.87f), new Color(0.75f, 0.81f, 0.66f), new Color(0.98f, 0.8f, 0.66f), new Color(0.93f, 0.91f, 0.86f),
            new Color(0.56f, 0.64f, 0.72f), new Color(0.86f, 0.56f, 0.46f), new Color(0.98f, 0.95f, 0.9f), new Color(0.6f, 0.75f, 0.74f),
        };
        static readonly Color[] Edwardian =
        {
            new Color(0.95f, 0.94f, 0.9f), new Color(0.9f, 0.88f, 0.82f), new Color(0.86f, 0.87f, 0.86f), new Color(0.96f, 0.9f, 0.76f),
            new Color(0.82f, 0.86f, 0.9f), new Color(0.92f, 0.84f, 0.8f), new Color(0.78f, 0.8f, 0.74f),
        };
        static readonly Color[] Spanish =
        {
            new Color(0.97f, 0.95f, 0.9f), new Color(0.95f, 0.9f, 0.8f), new Color(0.92f, 0.83f, 0.68f), new Color(0.97f, 0.82f, 0.7f),
            new Color(0.92f, 0.73f, 0.64f), new Color(0.97f, 0.92f, 0.72f), new Color(0.88f, 0.86f, 0.8f),
        };
        static readonly Color[] MidCentury =
        {
            new Color(0.97f, 0.96f, 0.93f), new Color(0.62f, 0.86f, 0.83f), new Color(0.96f, 0.64f, 0.54f), new Color(0.95f, 0.82f, 0.45f),
            new Color(0.75f, 0.85f, 0.93f),
        };
        static readonly Color[] GlassTints =
        {
            new Color(0.42f, 0.58f, 0.74f), new Color(0.44f, 0.68f, 0.64f), new Color(0.72f, 0.6f, 0.46f), new Color(0.66f, 0.68f, 0.72f),
            new Color(0.36f, 0.48f, 0.62f),
        };
        static readonly Color[] Stone = { new Color(0.97f, 0.94f, 0.88f), new Color(0.95f, 0.86f, 0.82f), new Color(0.88f, 0.88f, 0.86f), new Color(0.98f, 0.9f, 0.78f) };
        static readonly Color[] Industrial = { new Color(0.62f, 0.64f, 0.66f), new Color(0.7f, 0.42f, 0.32f), new Color(0.45f, 0.58f, 0.7f), new Color(0.55f, 0.66f, 0.55f), new Color(0.85f, 0.84f, 0.8f) };
        static readonly Color[] Beach = { new Color(0.4f, 0.8f, 0.82f), new Color(0.98f, 0.82f, 0.4f), new Color(0.98f, 0.6f, 0.52f), new Color(0.98f, 0.97f, 0.94f), new Color(0.55f, 0.75f, 0.95f) };

        static Color32 Pick(Color[] set, int a, int b, float shade = 1f)
        {
            var c = set[Mathf.FloorToInt(Hash(a, b) * set.Length) % set.Length] * shade;
            return C(c.r, c.g, c.b, Hash(b * 3 + 1, a * 5 + 2));
        }

        void MakeWorldMaterials()
        {
            trim = Mats.Lit("c.trim", new Color(0.93f, 0.92f, 0.88f), 0.35f);
            doorWood = Mats.Lit("c.doorwood", new Color(0.26f, 0.15f, 0.09f), 0.4f);
            ironRail = Mats.Lit("c.iron", new Color(0.07f, 0.07f, 0.075f), 0.4f, 0.3f);
            glassDark = Mats.Lit("c.glassdark", new Color(0.08f, 0.1f, 0.12f), 0.9f);
            neonPink = Mats.Glow("c.neonpink", new Color(1f, 0.3f, 0.6f), new Color(0.3f, 0.06f, 0.15f));
            NightGlow.Add((neonPink, new Color(0.3f, 0.06f, 0.15f), new Color(5f, 1.1f, 2.6f)));
            neonTeal = Mats.Glow("c.neonteal", new Color(0.3f, 0.95f, 0.9f), new Color(0.05f, 0.25f, 0.25f));
            NightGlow.Add((neonTeal, new Color(0.05f, 0.25f, 0.25f), new Color(0.9f, 4.5f, 4.2f)));
            neonGold = Mats.Glow("c.neongold", new Color(1f, 0.8f, 0.35f), new Color(0.3f, 0.2f, 0.05f));
            NightGlow.Add((neonGold, new Color(0.3f, 0.2f, 0.05f), new Color(5f, 3.4f, 1.1f)));
            signalPole = Mats.Lit("c.signalpole", new Color(0.42f, 0.44f, 0.4f), 0.45f, 0.5f);
            MakeStreetMaterials();
            MakeNatureMaterials();
        }

        // MARK: Lots

        /// <summary>Each block of building tiles, split by landuse into rectangles, built in its style.</summary>
        void Buildings()
        {
            var seen = new bool[d.Cols, d.Rows];
            var set = new HashSet<(int, int)>();
            var q = new Queue<(int, int)>();
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (seen[c, r] || K(c, r) != TileKind.Building) continue;
                    char lu = LU(c, r);
                    set.Clear();
                    q.Enqueue((c, r)); seen[c, r] = true;
                    while (q.Count > 0)
                    {
                        var (cc, rr) = q.Dequeue();
                        set.Add((cc, rr));
                        foreach (var (dc, dr) in Steps4)
                        {
                            int nc = cc + dc, nr = rr + dr;
                            if (In(nc, nr) && !seen[nc, nr] && K(nc, nr) == TileKind.Building && LU(nc, nr) == lu) { seen[nc, nr] = true; q.Enqueue((nc, nr)); }
                        }
                    }
                    // Greedy rectangles: the top-left tile, as wide as it goes, then as deep as that row runs.
                    while (set.Count > 0)
                    {
                        int bc = int.MaxValue, br = int.MaxValue;
                        foreach (var (tc, tr) in set) if (tr < br || (tr == br && tc < bc)) { bc = tc; br = tr; }
                        int ec = bc; while (set.Contains((ec + 1, br))) ec++;
                        int er = br;
                        while (true)
                        {
                            bool full = true;
                            for (int x = bc; x <= ec; x++) if (!set.Contains((x, er + 1))) { full = false; break; }
                            if (!full) break;
                            er++;
                        }
                        for (int y = br; y <= er; y++) for (int x = bc; x <= ec; x++) set.Remove((x, y));
                        Lot(bc, ec, br, er, lu == '.' ? 'n' : lu);
                    }
                }
        }

        static readonly (int, int)[] Steps4 = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        /// <summary>Which sides of a lot face open ground (street, sidewalk, plaza, car park): S, N, W, E.</summary>
        bool[] OpenSides(int c0, int c1, int r0, int r1)
        {
            bool Open(int cc, int rr) => K(cc, rr) != TileKind.Building && !(K(cc, rr) == TileKind.Water && !In(cc, rr));
            int s = 0, n = 0, w = 0, e = 0;
            for (int c = c0; c <= c1; c++) { if (Open(c, r1 + 1)) s++; if (Open(c, r0 - 1)) n++; }
            for (int r = r0; r <= r1; r++) { if (Open(c0 - 1, r)) w++; if (Open(c1 + 1, r)) e++; }
            int wide = c1 - c0 + 1, deep = r1 - r0 + 1;
            return new[] { s * 2 >= wide, n * 2 >= wide, w * 2 >= deep, e * 2 >= deep };
        }

        void Lot(int c0, int c1, int r0, int r1, char lu)
        {
            var open = OpenSides(c0, c1, r0, r1);
            switch (lu)
            {
                case 'v': RowLot(c0, c1, r0, r1, open, true); break;
                case 'e': RowLot(c0, c1, r0, r1, open, false); break;
                case 'm': BungalowLot(c0, c1, r0, r1, open); break;
                case 'k': CourtyardLot(c0, c1, r0, r1, open); break;
                case 'T': TowerLot(c0, c1, r0, r1); break;
                case 'D': DecoLot(c0, c1, r0, r1); break;
                case 'o': MidriseLot(c0, c1, r0, r1, 1); break;
                case 'S': StripMall(c0, c1, r0, r1, open); break;
                case 'G': GasKiosk(c0, c1, r0, r1, open); break;
                case 'N': Diner(c0, c1, r0, r1, open); break;
                case 'O': Motel(c0, c1, r0, r1, open); break;
                case 'W': CarWash(c0, c1, r0, r1, open); break;
                case 'I': Warehouse(c0, c1, r0, r1, open); break;
                case 'Q': MidriseLot(c0, c1, r0, r1, 2); break;
                case 'F': WharfShed(c0, c1, r0, r1, open); break;
                case 'b': BeachShack(c0, c1, r0, r1, open); break;
                default: MidriseLot(c0, c1, r0, r1, 0); break;
            }
        }

        // MARK: Shared pieces

        /// <summary>The ends of side `s` of a rectangle, left to right as seen from outside, and its outward normal.</summary>
        static void Side(float x0, float z0, float x1, float z1, int s, out Vector3 a, out Vector3 e, out Vector3 n)
        {
            switch (s)
            {
                case 0: a = new Vector3(x0, 0, z0); e = new Vector3(x1, 0, z0); n = Vector3.back; break;
                case 1: a = new Vector3(x1, 0, z1); e = new Vector3(x0, 0, z1); n = Vector3.forward; break;
                case 2: a = new Vector3(x0, 0, z1); e = new Vector3(x0, 0, z0); n = Vector3.left; break;
                default: a = new Vector3(x1, 0, z0); e = new Vector3(x1, 0, z1); n = Vector3.right; break;
            }
        }

        /// <summary>A wall with its modules centred along it.</summary>
        void WallC(MeshBuilder b, Vector3 a, Vector3 e, float y0, float y1, CityAtlas.CellInfo cell, Color32 tint, float vBase)
        {
            float len = new Vector2(e.x - a.x, e.z - a.z).magnitude;
            float start = cell.Width * 0.5f - len * 0.5f;
            b.Wall(fac, a, e, y0, y1, cell, tint, start, vBase);
        }

        /// <summary>A rectangular mass: four walls (front cell on side `front`, `other` elsewhere) and a flat roof.</summary>
        void Mass(MeshBuilder b, float x0, float z0, float x1, float z1, float y0, float y1, CityAtlas.CellInfo frontCell, int front,
                  CityAtlas.CellInfo other, Color32 tint, float vBase, CityAtlas.CellInfo roofCell, Color32 roofTint, bool roofOn = true)
        {
            for (int s = 0; s < 4; s++)
            {
                Side(x0, z0, x1, z1, s, out var a, out var e, out _);
                WallC(b, a, e, y0, y1, s == front || front == -1 ? frontCell : other, tint, vBase);
            }
            if (roofOn) b.AFloor(gnd, x0, z0, x1, z1, y1, roofCell, roofTint);
        }

        void FarBox(float x0, float z0, float x1, float z1, float h, CityAtlas.CellInfo cell, Color32 tint, CityAtlas.CellInfo roofCell)
        {
            far.At((x0 + x1) / 2, (z0 + z1) / 2).ABox(fac, cell, tint, new Vector3(x0, 0, z0), new Vector3(x1, h, z1), gnd, roofCell, C(0.85f, 0.85f, 0.85f), 0f);
        }

        /// <summary>A parapet (a low wall round a flat roof).</summary>
        void Parapet(MeshBuilder b, float x0, float z0, float x1, float z1, float top, float h, Material m)
        {
            const float t = 0.3f;
            b.Box(m, m, new Vector3(x0, top, z0), new Vector3(x1, top + h, z0 + t));
            b.Box(m, m, new Vector3(x0, top, z1 - t), new Vector3(x1, top + h, z1));
            b.Box(m, m, new Vector3(x0, top, z0), new Vector3(x0 + t, top + h, z1));
            b.Box(m, m, new Vector3(x1 - t, top, z0), new Vector3(x1, top + h, z1));
        }

        /// <summary>A quad emitted so that it faces upward (roof planes).</summary>
        void QuadUp(MeshBuilder b, Material m, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, CityAtlas.CellInfo cell, Color32 tint, Vector3 uAxis, Vector3 slopeAxis)
        {
            Vector2 U(Vector3 p) => new Vector2(Vector3.Dot(p, uAxis) / cell.Width, Vector3.Dot(p, slopeAxis) / cell.Height);
            if (Vector3.Cross(p1 - p0, p2 - p0).y >= 0) b.AQuad(m, p0, p1, p2, p3, U(p0), U(p1), U(p2), U(p3), cell.Index, tint);
            else b.AQuad(m, p0, p3, p2, p1, U(p0), U(p3), U(p2), U(p1), cell.Index, tint);
        }

        void TriUp(MeshBuilder b, Material m, Vector3 p0, Vector3 p1, Vector3 p2, CityAtlas.CellInfo cell, Color32 tint, Vector3 uAxis, Vector3 slopeAxis)
        {
            Vector2 U(Vector3 p) => new Vector2(Vector3.Dot(p, uAxis) / cell.Width, Vector3.Dot(p, slopeAxis) / cell.Height);
            if (Vector3.Cross(p1 - p0, p2 - p0).y >= 0) b.Tri(m, p0, p1, p2, U(p0), U(p1), U(p2), cell.Index, tint);
            else b.Tri(m, p0, p2, p1, U(p0), U(p2), U(p1), cell.Index, tint);
        }

        /// <summary>A hip roof over the rectangle (corners in order round it), eaves at `eave`, rising `rise`.</summary>
        void HipRoof(MeshBuilder b, Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3, float eave, float rise, CityAtlas.CellInfo cell, Color32 tint, float overhang = 0.5f)
        {
            var mid = (c0 + c1 + c2 + c3) * 0.25f;
            // Push the eaves out.
            Vector3 O(Vector3 p) { var d = p - mid; d.y = 0; return p + d.normalized * overhang * 1.41f; }
            c0 = O(c0); c1 = O(c1); c2 = O(c2); c3 = O(c3);
            c0.y = c1.y = c2.y = c3.y = eave;
            var ab = c1 - c0; var bc = c2 - c1;
            bool alongAB = ab.magnitude >= bc.magnitude;
            float half = (alongAB ? bc.magnitude : ab.magnitude) * 0.5f;
            var axis = (alongAB ? ab : bc).normalized;
            float len = (alongAB ? ab : bc).magnitude;
            var centre = (c0 + c1 + c2 + c3) * 0.25f;
            float ridgeHalf = Mathf.Max(0f, len * 0.5f - half);
            var r0 = centre - axis * ridgeHalf + Vector3.up * rise;
            var r1 = centre + axis * ridgeHalf + Vector3.up * rise;
            var slope = Vector3.Cross(axis, Vector3.up);
            if (alongAB)
            {
                QuadUp(b, gnd, c0, c1, r1, r0, cell, tint, axis, slope);
                QuadUp(b, gnd, c2, c3, r0, r1, cell, tint, axis, slope);
                TriUp(b, gnd, c3, c0, r0, cell, tint, slope, axis);
                TriUp(b, gnd, c1, c2, r1, cell, tint, slope, axis);
            }
            else
            {
                QuadUp(b, gnd, c1, c2, r1, r0, cell, tint, axis, slope);
                QuadUp(b, gnd, c3, c0, r0, r1, cell, tint, axis, slope);
                TriUp(b, gnd, c0, c1, r0, cell, tint, slope, axis);
                TriUp(b, gnd, c2, c3, r1, cell, tint, slope, axis);
            }
            // The soffit under the overhang.
            b.Quad(trim, c0, c3, c2, c1, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, (Color)tint * 0.9f);
        }

        /// <summary>A gable roof along `axis` over corners c0..c3 (c0→c1 runs along the ridge).</summary>
        void GableRoof(MeshBuilder b, Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3, float eave, float rise, CityAtlas.CellInfo cell, Color32 tint, CityAtlas.CellInfo gableCell, Color32 gableTint)
        {
            c0.y = c1.y = c2.y = c3.y = eave;
            var axis = (c1 - c0).normalized;
            var m0 = (c0 + c3) * 0.5f + Vector3.up * rise;
            var m1 = (c1 + c2) * 0.5f + Vector3.up * rise;
            var slope = Vector3.Cross(axis, Vector3.up);
            QuadUp(b, gnd, c0, c1, m1, m0, cell, tint, axis, slope);
            QuadUp(b, gnd, c2, c3, m0, m1, cell, tint, axis, slope);
            // Gable ends (walls), facing out.
            void Gable(Vector3 p, Vector3 q, Vector3 top, Vector3 outward)
            {
                var nrm = Vector3.Cross(q - p, top - p);
                if (Vector3.Dot(nrm, outward) < 0) { var t = p; p = q; q = t; }
                var along = (q - p).normalized;
                Vector2 U(Vector3 x) => new Vector2(Vector3.Dot(x, along) / gableCell.Width, (x.y - eave) / gableCell.Height);
                b.Tri(fac, p, top, q, U(p), U(top), U(q), gableCell.Index, gableTint);
            }
            Gable(c3, c0, m0, -axis);
            Gable(c1, c2, m1, axis);
        }

        // MARK: Victorian and Edwardian rows

        /// <summary>Houses along every open side of the block, the hill rows stepping up toward the north.</summary>
        void RowLot(int c0, int c1, int r0, int r1, bool[] open, bool victorian)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            // Back gardens in the middle of the block.
            b.AFloor(gnd, x0 + 0.1f, z0 + 0.1f, x1 - 0.1f, z1 - 0.1f, Kerb + 0.01f, CityAtlas.Lawn, C(0.85f, 0.9f, 0.8f));
            float depth = Mathf.Min(victorian ? 13f : 15f, Mathf.Min(x1 - x0, z1 - z0) * 0.5f);
            bool any = open[0] || open[1] || open[2] || open[3];
            if (!any) { open = new[] { true, true, false, false }; }
            bool hill = c0 < 36 ? r1 <= 32 : r1 <= 26;
            for (int s = 0; s < 4; s++)
            {
                if (!open[s]) continue;
                Side(x0, z0, x1, z1, s, out var a, out var e, out var n);
                var t = (e - a).normalized;
                float len = (e - a).magnitude;
                float start = 0f, end = len;
                if (s >= 2)
                {
                    // West and east rows fit between the north and south rows.
                    // Along t: west side runs north→south (a at z1), east side south→north (a at z0).
                    bool fromNorth = s == 2;
                    float cutA = (fromNorth ? open[1] : open[0]) ? depth : 0f;
                    float cutE = (fromNorth ? open[0] : open[1]) ? depth : 0f;
                    start = cutA; end = len - cutE;
                }
                float span = end - start;
                if (span < 6f) continue;
                float lotW = victorian ? 7.6f : 11f;
                int count = Mathf.Max(1, Mathf.RoundToInt(span / lotW));
                float w = span / count;
                for (int i = 0; i < count; i++)
                {
                    var fl = a + t * (start + i * w);
                    var fr = fl + t * w;
                    int seedA = Mathf.RoundToInt(fl.x * 3 + fl.z * 7);
                    // Hill rows climb north: along a north-south street each house steps up from its southern neighbour.
                    float step = 0f;
                    if (hill && s >= 2) step = Mathf.Clamp((((fl.z + fr.z) * 0.5f) - z0) / (z1 - z0), 0f, 1f) * Mathf.Min(2.4f, (z1 - z0) * 0.04f);
                    else if (hill) step = Hash(seedA, 7) * 0.5f;
                    int floors = victorian ? (Hash(seedA, 3) < 0.6f ? 2 : 3) : (Hash(seedA, 3) < 0.5f ? 3 : 4);
                    House(b, fl, fr, -n, depth, floors, step, victorian, seedA);
                }
            }
        }

        void House(MeshBuilder b, Vector3 fl, Vector3 fr, Vector3 inward, float depth, int floors, float step, bool victorian, int seed)
        {
            var t = (fr - fl).normalized;
            var n = -inward;
            float w = (fr - fl).magnitude;
            var paint = victorian ? Pick(Victorian, seed, 11) : Pick(Edwardian, seed, 13);
            float setback = victorian ? 1.8f : 0.4f;
            float gap = 0.12f;
            var a = fl + t * gap + inward * setback;
            var e = fr - t * gap + inward * setback;
            var ba = a + inward * (depth - setback);
            var be = e + inward * (depth - setback);
            float podium = (victorian ? 1.3f : 3.0f) + step;
            float floorH = 3.4f;
            float top = podium + floors * floorH;
            float parapet = 1.0f;
            var bodyCell = victorian ? CityAtlas.Clapboard : CityAtlas.Stucco;
            var plainCell = victorian ? CityAtlas.ClapboardPlain : CityAtlas.StuccoPlain;

            // Street level: a raised basement (Victorian) or the garage and front door (Edwardian).
            if (victorian)
            {
                var basement = new Color32((byte)(paint.r * 0.78f), (byte)(paint.g * 0.78f), (byte)(paint.b * 0.78f), paint.a);
                b.Wall(fac, a, e, 0f, podium, CityAtlas.StuccoPlain, basement, 0, 0);
            }
            else
            {
                var garage = new CityAtlas.CellInfo(CityAtlas.Garage.Index, w - 2 * gap, podium);
                b.Wall(fac, a, e, 0f, podium, garage, paint, 0, 0);
            }
            // The front above, its modules centred; sides and back.
            WallC(b, a, e, podium, top + parapet, bodyCell, paint, podium);
            WallC(b, e, be, 0f, top, plainCell, paint, 0f);
            WallC(b, ba, a, 0f, top, plainCell, paint, 0f);
            WallC(b, be, ba, 0f, top, bodyCell, paint, podium);
            QuadUp(b, gnd, new Vector3(a.x, top, a.z), new Vector3(e.x, top, e.z), new Vector3(be.x, top, be.z), new Vector3(ba.x, top, ba.z), CityAtlas.RoofMembrane, C(0.8f, 0.8f, 0.8f), t, inward);
            // Belt course over the street level, cornice with brackets at the top.
            var tdir = Quaternion.LookRotation(n).eulerAngles.y;
            var mid = (a + e) * 0.5f;
            b.OrientedBox(trim, trim, mid + n * 0.08f + Vector3.up * (podium - 0.05f), new Vector3(w, 0.22f, 0.3f), tdir);
            b.OrientedBox(trim, trim, mid + n * 0.3f + Vector3.up * (top + 0.15f), new Vector3(w + 0.2f, 0.75f, 0.75f), tdir);
            b.OrientedBox(trim, trim, mid + n * 0.12f + Vector3.up * (top - 0.25f), new Vector3(w, 0.35f, 0.4f), tdir);
            for (float u = 0.4f; u < w - 0.2f; u += victorian ? 0.75f : 1.2f)
            {
                var p = a + t * u + n * 0.25f + Vector3.up * (top - 0.45f);
                b.OrientedBox(trim, trim, p, new Vector3(0.16f, 0.55f, 0.45f), tdir);
            }
            // Bay window(s).
            float bw = victorian ? 3.0f : 3.4f;
            if (w > bw + 1.6f)
            {
                Bay(b, a + t * 0.5f, t, n, bw, podium + 0.25f, top - 0.35f, bodyCell, paint, podium, !victorian);
                if (!victorian && w > 2 * bw + 2.5f) Bay(b, e - t * (0.5f + bw), t, n, bw, podium + 0.25f, top - 0.35f, bodyCell, paint, podium, true);
            }
            if (victorian)
            {
                // Front door up a stoop on the right.
                var door = e - t * 1.1f;
                b.OrientedBox(trim, trim, door + n * 0.02f + Vector3.up * podium, new Vector3(1.6f, 2.9f, 0.12f), tdir);
                b.OrientedBox(doorWood, doorWood, door + n * 0.06f + Vector3.up * (podium + 0.05f), new Vector3(1.05f, 2.35f, 0.12f), tdir);
                b.OrientedBox(trim, trim, door + n * 0.4f + Vector3.up * (podium + 2.9f), new Vector3(1.9f, 0.25f, 0.8f), tdir);
                int steps = Mathf.Max(2, Mathf.CeilToInt((podium - Kerb) / 0.19f));
                float run = Mathf.Min(setback - 0.1f, steps * 0.26f);
                float rise = (podium - Kerb) / steps;
                for (int k = 0; k < steps; k++)
                {
                    float out_ = (k + 1) * run / steps;
                    var p = door + n * (out_ * 0.5f) + Vector3.up * Kerb;
                    float hgt = podium - Kerb - k * rise;
                    b.OrientedBox(Mats.Lit("c.step", new Color(0.72f, 0.7f, 0.66f), 0.2f), trim, p, new Vector3(1.4f, hgt, out_), tdir);
                }
                // Iron railings beside the steps and a planter in the front garden.
                var rl = door - t * 0.75f; var rr = door + t * 0.75f;
                b.Beam(ironRail, rl + Vector3.up * (podium + 0.9f), rl + n * run + Vector3.up * (Kerb + 0.9f), 0.05f);
                b.Beam(ironRail, rr + Vector3.up * (podium + 0.9f), rr + n * run + Vector3.up * (Kerb + 0.9f), 0.05f);
                var garden = a + t * (w * 0.35f) + n * (setback * 0.5f);
                veg.At(garden).Blob(shrub, garden + Vector3.up * 0.6f, new Vector3(1.2f, 0.6f, 0.7f));
                b.Beam(ironRail, fl + t * 0.3f + n * 0.05f + Vector3.up * 1.0f, door - t * 0.9f + n * (setback - 0.05f) + Vector3.up * 1.0f, 0.04f);
            }
            // Far version and the camera's collision box.
            var fmin = Vector3.Min(Vector3.Min(a, e), Vector3.Min(ba, be));
            var fmax = Vector3.Max(Vector3.Max(a, e), Vector3.Max(ba, be));
            far.At(mid).ABox(fac, plainCell, paint, new Vector3(fmin.x, 0, fmin.z), new Vector3(fmax.x, top + parapet, fmax.z), gnd, CityAtlas.RoofMembrane, C(0.8f, 0.8f, 0.8f), 0f);
            ClimbWorld.House(fmin, fmax, a, e, n, top, top + parapet);   // Round 9 movement: the flat roof and the front parapet to climb
            solids.Box(new Vector3(fmin.x, 0, fmin.z), new Vector3(fmax.x, top + parapet, fmax.z));
        }

        /// <summary>A bay window: three-sided (Victorian) or a box (Edwardian), standing out from the wall.</summary>
        void Bay(MeshBuilder b, Vector3 p0, Vector3 t, Vector3 n, float width, float y0, float y1, CityAtlas.CellInfo cell, Color32 paint, float vBase, bool box)
        {
            float depth = 0.85f, chamfer = box ? 0f : 0.6f;
            var p3 = p0 + t * width;
            var p1 = p0 + t * chamfer + n * depth;
            var p2 = p3 - t * chamfer + n * depth;
            void Face(Vector3 a, Vector3 e)
            {
                float len = (e - a).magnitude;
                b.Wall(fac, a, e, y0, y1, cell, paint, cell.Width * 0.5f - len * 0.5f, vBase);
            }
            Face(p0, p1); Face(p1, p2); Face(p2, p3);
            // Cap and soffit.
            var c0 = new Vector3(p0.x, y1, p0.z); var c1 = new Vector3(p1.x, y1, p1.z); var c2 = new Vector3(p2.x, y1, p2.z); var c3 = new Vector3(p3.x, y1, p3.z);
            QuadUp(b, gnd, c0, c1, c2, c3, CityAtlas.RoofMembrane, C(0.7f, 0.7f, 0.7f), t, n);
            var d0 = new Vector3(p0.x, y0, p0.z); var d1 = new Vector3(p1.x, y0, p1.z); var d2 = new Vector3(p2.x, y0, p2.z); var d3 = new Vector3(p3.x, y0, p3.z);
            if (Vector3.Cross(d1 - d0, d2 - d0).y < 0) b.Quad(trim, d0, d1, d2, d3, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            else b.Quad(trim, d0, d3, d2, d1, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            var yaw = Quaternion.LookRotation(n).eulerAngles.y;
            var mid = (p1 + p2) * 0.5f;
            b.OrientedBox(trim, trim, mid + n * 0.12f + Vector3.up * (y1 - 0.1f), new Vector3((p2 - p1).magnitude + 0.3f, 0.35f, 0.4f), yaw);
            // A panel between the floors.
            for (float y = vBase + 3.4f; y < y1 - 0.5f; y += 3.4f)
                b.OrientedBox(trim, trim, mid + n * 0.02f + Vector3.up * (y - 0.12f), new Vector3((p2 - p1).magnitude, 0.24f, 0.12f), yaw);
        }

        // MARK: Spanish revival

        void BungalowLot(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            b.AFloor(gnd, x0 + 0.05f, z0 + 0.05f, x1 - 0.05f, z1 - 0.05f, Kerb + 0.01f, CityAtlas.Lawn, C(0.92f, 0.9f, 0.78f));
            float depth = Mathf.Min(17f, Mathf.Min(x1 - x0, z1 - z0) * 0.5f);
            if (!(open[0] || open[1] || open[2] || open[3])) open = new[] { true, false, false, false };
            for (int s = 0; s < 4; s++)
            {
                if (!open[s]) continue;
                Side(x0, z0, x1, z1, s, out var a, out var e, out var n);
                var t = (e - a).normalized;
                float len = (e - a).magnitude, start = 0f, end = len;
                if (s >= 2)
                {
                    bool fromNorth = s == 2;
                    start = (fromNorth ? open[1] : open[0]) ? depth : 0f;
                    end = len - ((fromNorth ? open[0] : open[1]) ? depth : 0f);
                }
                float span = end - start;
                if (span < 9f) continue;
                int count = Mathf.Max(1, Mathf.RoundToInt(span / 13.5f));
                float w = span / count;
                for (int i = 0; i < count; i++)
                {
                    var fl = a + t * (start + i * w);
                    Bungalow(b, fl, t, n, w, depth, Mathf.RoundToInt(fl.x * 5 + fl.z * 3));
                }
            }
        }

        void Bungalow(MeshBuilder b, Vector3 fl, Vector3 t, Vector3 n, float w, float depth, int seed)
        {
            var inward = -n;
            var paint = Pick(Spanish, seed, 5);
            float yaw = Quaternion.LookRotation(n).eulerAngles.y;
            float setback = Mathf.Min(4.5f, depth * 0.3f);
            float houseW = Mathf.Min(w - 4.2f, 9.5f), houseD = Mathf.Min(depth - setback - 1f, 10f);
            bool drivewayRight = Hash(seed, 2) < 0.5f;
            float side = drivewayRight ? 0.8f : (w - houseW - 0.8f);
            var a = fl + t * side + inward * setback;
            var e = a + t * houseW;
            var ba = a + inward * houseD;
            var be = e + inward * houseD;
            const float wallH = 3.4f;
            var front = Hash(seed, 9) < 0.5f ? CityAtlas.StuccoArched : CityAtlas.Stucco;
            WallC(b, a, e, 0f, wallH, front, paint, 0.2f);
            WallC(b, e, be, 0f, wallH, CityAtlas.Stucco, paint, 0.2f);
            WallC(b, ba, a, 0f, wallH, CityAtlas.Stucco, paint, 0.2f);
            WallC(b, be, ba, 0f, wallH, CityAtlas.StuccoPlain, paint, 0.2f);
            var roofTint = C(0.95f + 0.1f * Hash(seed, 4), 0.95f, 0.95f);
            if (Hash(seed, 6) < 0.7f)
                HipRoof(b, new Vector3(a.x, 0, a.z), new Vector3(e.x, 0, e.z), new Vector3(be.x, 0, be.z), new Vector3(ba.x, 0, ba.z), wallH, 2.0f, CityAtlas.Clay, roofTint, 0.55f);
            else
                GableRoof(b, new Vector3(a.x, 0, a.z) - t * 0.4f, new Vector3(e.x, 0, e.z) + t * 0.4f, new Vector3(be.x, 0, be.z) + t * 0.4f, new Vector3(ba.x, 0, ba.z) - t * 0.4f,
                          wallH, 2.2f, CityAtlas.Clay, roofTint, CityAtlas.StuccoPlain, paint);
            // A porch: an arched front wall standing proud of the house with a little tile roof.
            var pa = a + t * (houseW * 0.15f) + n * 2.2f;
            var pe = pa + t * (houseW * 0.45f);
            var archCell = new CityAtlas.CellInfo(CityAtlas.Arcade.Index, (pe - pa).magnitude / Mathf.Max(1, Mathf.Round((pe - pa).magnitude / 3.2f)), 3.4f);
            b.Wall(fac, pa, pe, 0f, 3.0f, archCell, paint, 0f, 0f);
            b.Wall(fac, pe, pa, 0f, 3.0f, CityAtlas.StuccoPlain, paint, 0f, 0f);
            QuadUp(b, gnd, new Vector3(pa.x, 3.0f, pa.z), new Vector3(pe.x, 3.0f, pe.z), new Vector3(pe.x, 3.4f, pe.z) - n * 2.2f, new Vector3(pa.x, 3.4f, pa.z) - n * 2.2f, CityAtlas.Clay, roofTint, t, n);
            // Chimney.
            var ch = ba + t * (houseW * 0.8f) + n * 1.2f;
            b.Box(Mats.Lit("c.chimney", new Color(0.86f, 0.82f, 0.76f), 0.2f), trim, new Vector3(ch.x - 0.45f, 0, ch.z - 0.45f), new Vector3(ch.x + 0.45f, wallH + 3.0f, ch.z + 0.45f));
            // The driveway, a garage at the back, a parked car.
            var dwA = fl + t * (drivewayRight ? (w - 3.4f) : 0.4f);
            var dwB = dwA + t * 3.0f;
            var p0 = dwA + Vector3.up * (Kerb + 0.02f); var p1 = dwB + Vector3.up * (Kerb + 0.02f);
            var q0 = p0 + inward * (depth - 0.5f); var q1 = p1 + inward * (depth - 0.5f);
            QuadUp(b, gnd, p0, p1, q1, q0, CityAtlas.Sidewalk, C(1.05f, 1.03f, 1f), t, inward);
            var gA = dwA - t * 0.3f + inward * (depth - 6.5f);
            var gE = gA + t * 3.6f;
            WallC(b, gA, gE, 0f, 2.9f, new CityAtlas.CellInfo(CityAtlas.Garage.Index, 6.0f * 3.6f / 2.6f, 3.0f), paint, 0f);
            HipRoof(b, gA, gE, gE + inward * 5.8f, gA + inward * 5.8f, 2.9f, 1.2f, CityAtlas.Clay, roofTint, 0.3f);
            if (Hash(seed, 12) < 0.75f) StaticCar(dwA + t * 1.5f + inward * (setback + 2.5f), Quaternion.LookRotation(n).eulerAngles.y + (Hash(seed, 13) < 0.5f ? 0f : 180f), seed);
            // A low stucco wall along the front with gaps for the path and the driveway; a tree and shrubs.
            var wallT = C(paint.r / 255f, paint.g / 255f, paint.b / 255f);
            float pathAt = side + houseW * 0.4f;
            void LowWall(float u0, float u1)
            {
                if (u1 - u0 < 0.3f) return;
                var m = fl + t * ((u0 + u1) * 0.5f) + inward * 0.25f;
                b.OrientedBox(Mats.Lit("c.lowwall" + (seed % 4), new Color(paint.r / 255f, paint.g / 255f, paint.b / 255f) * 0.95f, 0.15f), trim, m, new Vector3(u1 - u0, 0.75f, 0.3f), yaw);
            }
            float dw0 = drivewayRight ? w - 3.5f : 0.3f, dw1 = dw0 + 3.2f;
            float pa0 = pathAt - 0.7f, pa1 = pathAt + 0.7f;
            var cuts = new List<(float, float)> { (dw0, dw1), (pa0, pa1) };
            cuts.Sort((x, y) => x.Item1.CompareTo(y.Item1));
            float u = 0.1f;
            foreach (var (c0, c1) in cuts) { LowWall(u, c0); u = Mathf.Max(u, c1); }
            LowWall(u, w - 0.1f);
            var treeAt = fl + t * (drivewayRight ? 2.0f : w - 2.0f) + inward * 2.4f;
            float pick = Hash(seed, 21);
            if (pick < 0.3f) FanPalm(treeAt, 0.8f + 0.3f * Hash(seed, 22), seed);
            else if (pick < 0.55f) Jacaranda(treeAt, 0.8f, seed);
            else if (pick < 0.8f) CitrusTree(treeAt, seed);
            else { var ice = treeAt + Vector3.up * (Kerb + 0.02f); QuadUp(b, gnd, ice - t * 1.5f - n * 1.5f, ice + t * 1.5f - n * 1.5f, ice + t * 1.5f + n * 1.5f, ice - t * 1.5f + n * 1.5f, CityAtlas.IcePlant, W32, t, n); }
            veg.At(a).Blob(shrub, a - t * 0.2f + n * 0.7f + Vector3.up * 0.5f, new Vector3(0.9f, 0.6f, 0.7f));
            veg.At(e).Blob(shrub, e + n * 0.7f + Vector3.up * 0.5f, new Vector3(0.8f, 0.5f, 0.7f));
            var fmin = Vector3.Min(Vector3.Min(a, e), Vector3.Min(ba, be));
            var fmax = Vector3.Max(Vector3.Max(a, e), Vector3.Max(ba, be));
            var fb = far.At(a);
            fb.ABox(fac, CityAtlas.StuccoPlain, paint, new Vector3(fmin.x, 0, fmin.z), new Vector3(fmax.x, wallH, fmax.z), null, default, null, 0f);
            HipRoof(fb, new Vector3(a.x, 0, a.z), new Vector3(e.x, 0, e.z), new Vector3(be.x, 0, be.z), new Vector3(ba.x, 0, ba.z), wallH, 2.0f, CityAtlas.Clay, roofTint, 0.4f);
            solids.Box(new Vector3(fmin.x, 0, fmin.z), new Vector3(fmax.x, wallH + 2f, fmax.z));
        }

        void CourtyardLot(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int front = 0;
            for (int s = 0; s < 4; s++) if (open[s]) { front = s; break; }
            Side(x0, z0, x1, z1, front, out var a, out var e, out var n);
            var t = (e - a).normalized;
            var inward = -n;
            float w = (e - a).magnitude;
            float deep = (front < 2 ? z1 - z0 : x1 - x0);
            int seed = c0 * 31 + r0 * 7;
            var paint = Pick(Spanish, seed, 3);
            var roofTint = C(1f, 0.95f, 0.92f);
            const float wing = 9f, h = 6.8f;
            float yaw = Quaternion.LookRotation(n).eulerAngles.y;
            // Courtyard paving, fountain and a palm.
            b.AFloor(gnd, x0 + 0.05f, z0 + 0.05f, x1 - 0.05f, z1 - 0.05f, Kerb + 0.01f, CityAtlas.Pavers, C(1f, 0.95f, 0.9f));
            var court = a + t * (w * 0.5f) + inward * (deep * 0.45f);
            b.Cylinder(trim, Mats.Lit("c.fountainwater", new Color(0.2f, 0.4f, 0.45f), 0.95f), court + Vector3.up * Kerb, 1.6f, 0.55f, 12);
            b.Cylinder(trim, trim, court + Vector3.up * Kerb, 0.25f, 1.4f, 8);
            DatePalm(court + t * 4.5f, 0.9f, seed);
            FanPalm(court - t * 5f + inward * 2f, 0.9f, seed + 1);
            // Three wings: left, right and back. Inner walls: arcade below, arched windows above.
            void Wing(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
            {
                // p0→p1 is the courtyard face (faces into the court), p2→p3 the outer face.
                WallC(b, p0, p1, 0f, 3.4f, CityAtlas.Arcade, paint, 0f);
                WallC(b, p0, p1, 3.4f, h, CityAtlas.StuccoArched, paint, 3.4f);
                WallC(b, p1, p2, 0f, h, CityAtlas.Stucco, paint, 0.2f);
                WallC(b, p2, p3, 0f, h, CityAtlas.Stucco, paint, 0.2f);
                WallC(b, p3, p0, 0f, h, CityAtlas.Stucco, paint, 0.2f);
                HipRoof(b, new Vector3(p0.x, 0, p0.z), new Vector3(p1.x, 0, p1.z), new Vector3(p2.x, 0, p2.z), new Vector3(p3.x, 0, p3.z), h, 2.0f, CityAtlas.Clay, roofTint, 0.5f);
                var mn = Vector3.Min(Vector3.Min(p0, p1), Vector3.Min(p2, p3)); var mx = Vector3.Max(Vector3.Max(p0, p1), Vector3.Max(p2, p3));
                FarBox(mn.x, mn.z, mx.x, mx.z, h + 1f, CityAtlas.Stucco, paint, CityAtlas.Clay);
                solids.Box(new Vector3(mn.x, 0, mn.z), new Vector3(mx.x, h + 2f, mx.z));
            }
            var A = a + inward * 1f; var E = e + inward * 1f;
            var Ab = a + inward * (deep - 0.5f); var Eb = e + inward * (deep - 0.5f);
            // Left wing (along the left side), the court is to its right (+t).
            Wing(A + t * wing, Ab + t * wing - inward * wing, Ab, A);
            // Right wing.
            Wing(Eb - t * wing - inward * wing, E - t * wing, E, Eb);
            // Back wing.
            Wing(Ab + t * wing - inward * wing, Eb - t * wing - inward * wing, Eb - t * wing, Ab + t * wing);
            // The gateway: two piers and an arch beam in the front wall.
            var g0 = a + t * (w * 0.5f - 2f) + inward * 0.3f;
            var g1 = a + t * (w * 0.5f + 2f) + inward * 0.3f;
            var wallMat = Mats.Lit("c.courtwall", new Color(paint.r / 255f, paint.g / 255f, paint.b / 255f), 0.15f);
            b.OrientedBox(wallMat, trim, g0, new Vector3(0.6f, 3.4f, 0.6f), yaw);
            b.OrientedBox(wallMat, trim, g1, new Vector3(0.6f, 3.4f, 0.6f), yaw);
            b.OrientedBox(wallMat, Mats.Lit("c.claycap", new Color(0.7f, 0.33f, 0.2f), 0.3f), (g0 + g1) * 0.5f + Vector3.up * 2.9f, new Vector3(4.6f, 0.6f, 0.65f), yaw);
            b.OrientedBox(wallMat, trim, a + t * (wing + 0.5f + (w * 0.5f - 2.3f - wing) * 0.5f) + inward * 0.3f, new Vector3(Mathf.Max(0.1f, w * 0.5f - 2.3f - wing - 1f), 1.2f, 0.3f), yaw);
            b.OrientedBox(wallMat, trim, e - t * (wing + 0.5f + (w * 0.5f - 2.3f - wing) * 0.5f) + inward * 0.3f, new Vector3(Mathf.Max(0.1f, w * 0.5f - 2.3f - wing - 1f), 1.2f, 0.3f), yaw);
            BigSign(dress.At(a), (g0 + g1) * 0.5f + Vector3.up * 3.75f + n * 0.35f, n, "CASA PALOMA", 0.55f);
        }

        // MARK: Downtown

        void TowerLot(int c0, int c1, int r0, int r1)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int seed = c0 * 13 + r0 * 29;
            float hs = Hash(c0, r0 * 3);
            float height = 55f + 85f * hs * hs + (c0 == 53 && r0 == 28 ? 50f : 0f);
            var glass = Pick(GlassTints, seed, 1);
            var stone = Pick(Stone, seed, 2);
            const float inset = 0.8f, podiumH = 11.6f;
            float px0 = x0 + inset, pz0 = z0 + inset, px1 = x1 - inset, pz1 = z1 - inset;
            // Podium: shopfronts and two floors of concrete.
            for (int s = 0; s < 4; s++)
            {
                Side(px0, pz0, px1, pz1, s, out var a, out var e, out _);
                WallC(b, a, e, 0f, 5f, CityAtlas.Shopfront, stone, 0f);
                WallC(b, a, e, 5f, podiumH, CityAtlas.Concrete, stone, 5f);
            }
            b.AFloor(gnd, px0, pz0, px1, pz1, podiumH, CityAtlas.RoofMembrane, C(0.75f, 0.76f, 0.75f));
            Parapet(b, px0, pz0, px1, pz1, podiumH, 1.1f, trim);
            // The tower: a setback halfway up, a mechanical crown and a mast with a red light.
            float m = Mathf.Min(px1 - px0, pz1 - pz0);
            float tin = Mathf.Max(3f, m * 0.12f);
            float tx0 = px0 + tin, tz0 = pz0 + tin, tx1 = px1 - tin, tz1 = pz1 - tin;
            float split = podiumH + (height - podiumH) * (0.55f + 0.2f * Hash(seed, 3));
            Mass(b, tx0, tz0, tx1, tz1, podiumH, split, CityAtlas.Curtain, -1, CityAtlas.Curtain, glass, podiumH, CityAtlas.RoofMembrane, C(0.7f, 0.7f, 0.7f));
            float s2 = Mathf.Min(tx1 - tx0, tz1 - tz0) * 0.14f;
            Mass(b, tx0 + s2, tz0 + s2, tx1 - s2, tz1 - s2, split, height, CityAtlas.Curtain, -1, CityAtlas.Curtain, glass, podiumH, CityAtlas.RoofMembrane, C(0.7f, 0.7f, 0.7f));
            // Spandrel fins at the corners.
            foreach (var (fx, fz) in new[] { (tx0, tz0), (tx1, tz0), (tx0, tz1), (tx1, tz1) })
                b.Box(trim, trim, new Vector3(fx - 0.25f, podiumH, fz - 0.25f), new Vector3(fx + 0.25f, split + 0.6f, fz + 0.25f));
            float cx = (tx0 + tx1) / 2, cz = (tz0 + tz1) / 2;
            b.Box(roofPlant, roof, new Vector3(cx - 4f, height, cz - 3f), new Vector3(cx + 4f, height + 4.5f, cz + 3f));
            b.Box(metal, metal, new Vector3(cx - 0.2f, height + 4.5f, cz - 0.2f), new Vector3(cx + 0.2f, height + 16f, cz + 0.2f));
            b.Box(beacon, beacon, new Vector3(cx - 0.35f, height + 16f, cz - 0.35f), new Vector3(cx + 0.35f, height + 16.6f, cz + 0.35f));
            Parapet(b, tx0 + s2, tz0 + s2, tx1 - s2, tz1 - s2, height, 1.6f, metal);
            Frontage(dress.At(cx, cz), px0, pz0, px1, pz1, 5f, podiumH, true, seed);
            FarBox(px0, pz0, px1, pz1, podiumH, CityAtlas.Concrete, stone, CityAtlas.RoofMembrane);
            FarBox(tx0, tz0, tx1, tz1, height, CityAtlas.Curtain, glass, CityAtlas.RoofMembrane);
            solids.Box(new Vector3(px0, 0, pz0), new Vector3(px1, podiumH, pz1));
            solids.Box(new Vector3(tx0, podiumH, tz0), new Vector3(tx1, height, tz1));
        }

        void DecoLot(int c0, int c1, int r0, int r1)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int seed = c0 * 17 + r0 * 23;
            var stone = Pick(Stone, seed, 4);
            float h1 = 22f + 22f * Hash(seed, 5);
            if (c0 < 36) h1 *= 0.7f;
            const float inset = 0.6f;
            float ax0 = x0 + inset, az0 = z0 + inset, ax1 = x1 - inset, az1 = z1 - inset;
            // Ground floor shops, then three stepped tiers of limestone.
            for (int s = 0; s < 4; s++)
            {
                Side(ax0, az0, ax1, az1, s, out var a, out var e, out _);
                WallC(b, a, e, 0f, 5f, CityAtlas.Shopfront, stone, 0f);
            }
            Mass(b, ax0, az0, ax1, az1, 5f, h1, CityAtlas.Deco, -1, CityAtlas.Deco, stone, 5f, CityAtlas.RoofMembrane, C(0.7f, 0.7f, 0.7f));
            b.Box(trim, trim, new Vector3(ax0 - 0.3f, 4.8f, az0 - 0.3f), new Vector3(ax1 + 0.3f, 5.4f, az1 + 0.3f));
            float span = Mathf.Min(ax1 - ax0, az1 - az0);
            float top = h1;
            int tiers = span > 25f ? 3 : 2;
            for (int k = 1; k <= tiers; k++)
            {
                float i = span * 0.12f * k;
                float th = 8f + 4f * Hash(seed, k);
                Mass(b, ax0 + i, az0 + i, ax1 - i, az1 - i, top, top + th, CityAtlas.Deco, -1, CityAtlas.Deco, stone, 5f, CityAtlas.RoofMembrane, C(0.7f, 0.7f, 0.7f));
                // Crenellated parapet blocks at each step.
                for (float x = ax0 + i - (k - 1) * 0f; x < ax1 - i; x += 2f)
                {
                    b.Box(trim, trim, new Vector3(x, top, az0 + i - 0.6f + span * 0.12f * 0f), new Vector3(x + 0.8f, top + 1.2f, az0 + i - 0.1f));
                    b.Box(trim, trim, new Vector3(x, top, az1 - i + 0.1f), new Vector3(x + 0.8f, top + 1.2f, az1 - i + 0.6f));
                }
                top += th;
            }
            // Vertical fins and a spire.
            float cx = (ax0 + ax1) / 2, cz = (az0 + az1) / 2;
            float ii = span * 0.12f * (tiers + 1);
            for (int k = -2; k <= 2; k++)
                b.Box(trim, trim, new Vector3(cx + k * 1.6f - 0.2f, top - 6f, az0 + ii - 0.5f), new Vector3(cx + k * 1.6f + 0.2f, top + 3f + (2 - Mathf.Abs(k)) * 1.5f, az0 + ii));
            b.Box(metal, metal, new Vector3(cx - 0.3f, top, cz - 0.3f), new Vector3(cx + 0.3f, top + 12f, cz + 0.3f));
            b.Box(beacon, beacon, new Vector3(cx - 0.3f, top + 12f, cz - 0.3f), new Vector3(cx + 0.3f, top + 12.5f, cz + 0.3f));
            Frontage(dress.At(cx, cz), ax0, az0, ax1, az1, 5f, h1, false, seed);
            FarBox(ax0, az0, ax1, az1, h1, CityAtlas.Deco, stone, CityAtlas.RoofMembrane);
            FarBox(ax0 + span * 0.12f, az0 + span * 0.12f, ax1 - span * 0.12f, az1 - span * 0.12f, top, CityAtlas.Deco, stone, CityAtlas.RoofMembrane);
            solids.Box(new Vector3(ax0, 0, az0), new Vector3(ax1, h1, az1));
        }

        /// <summary>Mid-rise: 0 the neon blocks (concrete, stucco or brick), 1 brick lofts, 2 the terminal office.</summary>
        void MidriseLot(int c0, int c1, int r0, int r1, int kind)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            bool edge = c0 == 0 || r0 <= 1;
            float seed = Hash(c0 * 31 + c1, r0 * 17 + r1);
            float height = kind == 2 ? 12f : edge ? 18f + 10f * seed : kind == 1 ? 16f + 10f * seed : 14f + 18f * seed;
            int w = c1 - c0 + 1;
            int parts = (w >= 4 && !edge) ? 2 : 1;
            for (int p = 0; p < parts; p++)
            {
                int pc0 = c0 + p * w / parts, pc1 = c0 + (p + 1) * w / parts - 1;
                Rect(pc0, pc1, r0, r1, out float ax0, out float az0, out float ax1, out float az1);
                const float inset = 0.6f;
                ax0 += inset; az0 += inset; ax1 -= inset; az1 -= inset;
                float hh = height * (p == 0 ? 1f : 0.65f + 0.5f * Hash(pc0, r0));
                int s = Mathf.RoundToInt(ax0 * 3 + az0);
                CityAtlas.CellInfo cell;
                Color32 tint;
                if (kind == 1) { cell = CityAtlas.Brick; tint = Pick(Stone, s, 3); }
                else if (kind == 2) { cell = CityAtlas.Concrete; tint = C(0.9f, 0.9f, 0.88f); }
                else
                {
                    float k = Hash(s, 4);
                    cell = k < 0.35f ? CityAtlas.Concrete : k < 0.7f ? CityAtlas.Stucco : CityAtlas.Brick;
                    tint = cell.Index == CityAtlas.Stucco.Index ? Pick(MidCentury, s, 5, 0.92f) : Pick(Stone, s, 6);
                }
                const float shopH = 4.5f;
                for (int side = 0; side < 4; side++)
                {
                    Side(ax0, az0, ax1, az1, side, out var a, out var e, out _);
                    WallC(b, a, e, 0f, shopH, CityAtlas.Shopfront, tint, 0f);
                }
                b.Box(curb, curb, new Vector3(ax0 - 0.4f, shopH, az0 - 0.4f), new Vector3(ax1 + 0.4f, shopH + 0.35f, az1 + 0.4f));
                Mass(b, ax0, az0, ax1, az1, shopH + 0.35f, hh, cell, -1, cell, tint, shopH + 0.35f, CityAtlas.RoofMembrane, C(0.65f, 0.65f, 0.65f));
                Parapet(b, ax0, az0, ax1, az1, hh, 1.1f, kind == 1 ? Mats.Lit("c.cornice", new Color(0.24f, 0.22f, 0.2f), 0.3f) : roof);
                float cx = ax0 + (ax1 - ax0) * (0.3f + 0.4f * Hash(pc0, r0)), cz = az0 + (az1 - az0) * 0.4f;
                b.Box(roofPlant, roofPlant, new Vector3(cx - 1.5f, hh, cz - 1f), new Vector3(cx + 1.5f, hh + 1.6f, cz + 1f));
                Rooftop(dress.At(cx, cz), ax0, az0, ax1, az1, hh, pc0, r0);
                Frontage(dress.At(cx, cz), ax0, az0, ax1, az1, shopH, hh, false, pc0 * 31 + r0);
                if (kind == 2) BigSign(dress.At(cx, cz), new Vector3((ax0 + ax1) / 2, hh + 1.2f, az1 + 0.2f), Vector3.forward, "IRONSIDE TERMINAL", 1.8f);
                FarBox(ax0, az0, ax1, az1, hh, cell, tint, CityAtlas.RoofMembrane);
                solids.Box(new Vector3(ax0, 0, az0), new Vector3(ax1, hh, az1));
            }
        }

        // MARK: Roadside and commercial

        /// <summary>The side facing the car park (or the street) for single-storey commercial lots.</summary>
        int FrontOf(int c0, int c1, int r0, int r1, bool[] open)
        {
            // Prefer a side whose neighbour is a car park or forecourt, then any open side.
            for (int s = 0; s < 4; s++)
            {
                int cc = s == 2 ? c0 - 1 : s == 3 ? c1 + 1 : (c0 + c1) / 2;
                int rr = s == 0 ? r1 + 1 : s == 1 ? r0 - 1 : (r0 + r1) / 2;
                if (K(cc, rr) == TileKind.Alley) return s;
            }
            for (int s = 0; s < 4; s++) if (open[s]) return s;
            return 0;
        }

        void StripMall(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int front = FrontOf(c0, c1, r0, r1, open);
            int seed = c0 * 7 + r0 * 3;
            var tint = Pick(MidCentury, seed, 8);
            const float inset = 0.4f, hgt = 5.6f, walk = 2.8f;
            float ax0 = x0 + inset, az0 = z0 + inset, ax1 = x1 - inset, az1 = z1 - inset;
            // Set the shops back under a covered walk.
            Side(ax0, az0, ax1, az1, front, out var fa, out var fe, out var n);
            var t = (fe - fa).normalized;
            var inw = -n;
            var sa = fa + inw * walk; var se = fe + inw * walk;
            Side(ax0, az0, ax1, az1, (front ^ 1), out var ba, out var be, out _);
            WallC(b, sa, se, 0f, 4.5f, CityAtlas.Shopfront, tint, 0f);
            var fascia = C(tint.r / 255f * 0.9f, tint.g / 255f * 0.9f, tint.b / 255f * 0.9f, tint.a / 255f);
            b.Wall(fac, sa, se, 4.5f, hgt, CityAtlas.StuccoPlain, fascia, 0f, 0f);
            WallC(b, ba, be, 0f, hgt, CityAtlas.StuccoPlain, tint, 0f);
            // Side walls from the shopfront line to the back.
            Vector3 Lft = sa, Rgt = se;
            Vector3 LftB = Lft + inw * ((front < 2 ? (az1 - az0) : (ax1 - ax0)) - walk);
            Vector3 RgtB = Rgt + inw * ((front < 2 ? (az1 - az0) : (ax1 - ax0)) - walk);
            WallC(b, Rgt, RgtB, 0f, hgt, CityAtlas.StuccoPlain, tint, 0f);
            WallC(b, LftB, Lft, 0f, hgt, CityAtlas.StuccoPlain, tint, 0f);
            QuadUp(b, gnd, new Vector3(Lft.x, hgt, Lft.z), new Vector3(Rgt.x, hgt, Rgt.z), new Vector3(RgtB.x, hgt, RgtB.z), new Vector3(LftB.x, hgt, LftB.z), CityAtlas.RoofMembrane, C(0.8f, 0.8f, 0.8f), t, inw);
            // The canopy over the walk on slim posts, the fascia band above it carries the shop signs.
            float yaw = Quaternion.LookRotation(n).eulerAngles.y;
            float len = (fe - fa).magnitude;
            var mid = (fa + fe) * 0.5f + inw * (walk * 0.5f);
            b.OrientedBox(trim, trim, mid + Vector3.up * 3.6f, new Vector3(len, 0.35f, walk + 0.3f), yaw);
            for (float u = 0.4f; u < len; u += 5f)
                b.Box(metal, metal, fa + t * u - n * 0.0f + Vector3.up * 0f + new Vector3(-0.08f, 0, -0.08f) + n * 0.2f, fa + t * u + n * 0.2f + new Vector3(0.08f, 3.6f, 0.08f));
            var signsB = dress.At(mid);
            int shops = Mathf.Max(1, Mathf.RoundToInt(len / 9f));
            string[] names = { "TAQUERIA LUNA", "DONUT GALAXY", "SUDS LAUNDRY", "PHO CORNER", "NAILS & CO", "LIQUOR MART", "BOBA BLISS", "SUN CLEANERS", "VIDEO VAULT", "BURRITO KING", "CELL SPOT", "THRIFT TIDE" };
            for (int i = 0; i < shops; i++)
            {
                var at = sa + t * ((i + 0.5f) * len / shops) + n * 0.06f + Vector3.up * 5.05f;
                BigSign(signsB, at, n, names[(seed + i) % names.Length], 0.75f);
                // Shop dividers.
                if (i > 0) b.OrientedBox(trim, trim, sa + t * (i * len / shops) + n * 0.1f, new Vector3(0.3f, 4.5f, 0.25f), yaw);
            }
            // Carts under the walk and a pole sign at the car park entrance.
            for (int i = 0; i < 3; i++) Cart(sa + t * (len * 0.15f + i * 0.9f) + n * 1.2f + Vector3.up * Kerb, yaw + 90f);
            PoleSign(fa + n * 9.5f - t * 1.5f, front, seed % 2 == 0 ? "BRISA PLAZA" : "SUNSET CENTER");
            CarParkLines(c0, c1, r0, r1, front);
            FarBox(Mathf.Min(LftB.x, Rgt.x), Mathf.Min(LftB.z, Rgt.z), Mathf.Max(LftB.x, Rgt.x), Mathf.Max(LftB.z, Rgt.z), hgt, CityAtlas.StuccoPlain, tint, CityAtlas.RoofMembrane);
            solids.Box(new Vector3(ax0, 0, az0), new Vector3(ax1, hgt, az1));
        }

        void GasKiosk(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int front = FrontOf(c0, c1, r0, r1, open);
            Side(x0 + 0.5f, z0 + 0.5f, x1 - 0.5f, z1 - 0.5f, front, out var fa, out var fe, out var n);
            var t = (fe - fa).normalized; var inw = -n;
            float len = (fe - fa).magnitude;
            // A mini-mart along the back half of the lot.
            var ka = fa + t * (len * 0.1f); var ke = fe - t * (len * 0.1f);
            float deep = 8f;
            var kab = ka + inw * deep; var keb = ke + inw * deep;
            var white = C(0.97f, 0.96f, 0.94f, 0.4f);
            WallC(b, ka, ke, 0f, 4.2f, CityAtlas.Shopfront, white, 0f);
            WallC(b, ke, keb, 0f, 4.6f, CityAtlas.StuccoPlain, white, 0f);
            WallC(b, keb, kab, 0f, 4.6f, CityAtlas.StuccoPlain, white, 0f);
            WallC(b, kab, ka, 0f, 4.6f, CityAtlas.StuccoPlain, white, 0f);
            b.Wall(fac, ka, ke, 4.2f, 4.6f, CityAtlas.StuccoPlain, C(0.9f, 0.35f, 0.15f), 0f, 0f);
            QuadUp(b, gnd, new Vector3(ka.x, 4.6f, ka.z), new Vector3(ke.x, 4.6f, ke.z), new Vector3(keb.x, 4.6f, keb.z), new Vector3(kab.x, 4.6f, kab.z), CityAtlas.RoofMembrane, C(0.8f, 0.8f, 0.8f), t, inw);
            BigSign(dress.At(ka), (ka + ke) * 0.5f + n * 0.08f + Vector3.up * 4.9f, n, "SUNBURST MART", 0.7f);
            solids.Box(Vector3.Min(Vector3.Min(ka, ke), Vector3.Min(kab, keb)), Vector3.Max(Vector3.Max(ka, ke), Vector3.Max(kab, keb)) + Vector3.up * 4.6f);
            FarBox(Mathf.Min(ka.x, keb.x), Mathf.Min(ka.z, keb.z), Mathf.Max(ka.x, keb.x), Mathf.Max(ka.z, keb.z), 4.6f, CityAtlas.StuccoPlain, white, CityAtlas.RoofMembrane);
            // The forecourt canopy and pumps over the open tiles in front.
            float cDepth = 0f;
            for (int k = 1; k <= 4; k++)
            {
                int cc = front == 2 ? c0 - k : front == 3 ? c1 + k : (c0 + c1) / 2;
                int rr = front == 0 ? r1 + k : front == 1 ? r0 - k : (r0 + r1) / 2;
                if (LU(cc, rr) == 'G' && K(cc, rr) == TileKind.Alley) cDepth = k * Tile; else break;
            }
            if (cDepth > 0)
            {
                var ca = fa + n * 1.5f; var ce = fe + n * 1.5f;
                var ctr = (ca + ce) * 0.5f + n * (cDepth * 0.5f - 1.5f);
                float yaw = Quaternion.LookRotation(n).eulerAngles.y;
                var canopy = Mats.Lit("c.canopy", new Color(0.97f, 0.97f, 0.96f), 0.4f);
                var band = Mats.Glow("c.canopyband", new Color(0.95f, 0.35f, 0.1f), new Color(0.25f, 0.08f, 0.02f));
                NightGlow.Add((band, new Color(0.25f, 0.08f, 0.02f), new Color(3.5f, 1.1f, 0.3f)));
                b.OrientedBox(canopy, canopy, ctr + Vector3.up * 5.0f, new Vector3(len - 4f, 0.9f, cDepth - 4f), yaw);
                b.OrientedBox(band, band, ctr + Vector3.up * 5.3f, new Vector3(len - 3.8f, 0.45f, cDepth - 3.8f), yaw);
                var under = Mats.Glow("c.canopylights", new Color(0.95f, 0.95f, 0.9f), new Color(0.2f, 0.2f, 0.2f));
                NightGlow.Add((under, new Color(0.2f, 0.2f, 0.2f), new Color(3f, 3f, 2.8f)));
                for (int i = -1; i <= 1; i += 2)
                    for (int j = -1; j <= 1; j += 2)
                        b.OrientedBox(under, under, ctr + t * (i * (len - 8f) * 0.3f) + n * (j * (cDepth - 6f) * 0.3f) + Vector3.up * 4.95f, new Vector3(1.2f, 0.05f, 1.2f), yaw);
                for (int i = -1; i <= 1; i += 2)
                {
                    var col = ctr + t * (i * (len - 8f) * 0.32f);
                    b.Cylinder(canopy, null, col + Vector3.up * 0f, 0.35f, 5f, 10);
                    // Pump island: a kerbed plinth and two pumps.
                    b.OrientedBox(curb, curb, col + Vector3.up * 0f, new Vector3(1.4f, 0.22f, 6.5f), yaw);
                    for (int j = -1; j <= 1; j += 2)
                    {
                        var p = col + n * (j * 1.8f) + Vector3.up * 0.22f;
                        b.OrientedBox(Mats.Lit("c.pump", new Color(0.92f, 0.9f, 0.86f), 0.5f), Mats.Lit("c.pumptop", new Color(0.9f, 0.3f, 0.12f), 0.5f), p, new Vector3(0.9f, 1.75f, 0.6f), yaw);
                        b.OrientedBox(glassDark, glassDark, p + t * 0.46f + Vector3.up * 1.0f, new Vector3(0.02f, 0.35f, 0.4f), yaw);
                    }
                }
            }
            // The price sign at the corner.
            PriceSign(fa + n * (cDepth > 0 ? cDepth + 0.5f : 9f) + t * 1f, Quaternion.LookRotation(n).eulerAngles.y);
        }

        void Diner(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int front = FrontOf(c0, c1, r0, r1, open);
            Side(x0 + 1f, z0 + 1f, x1 - 1f, z1 - 1f, front, out var fa, out var fe, out var n);
            var t = (fe - fa).normalized; var inw = -n;
            float len = (fe - fa).magnitude;
            var a = fa + t * 1.5f + inw * 2.5f; var e = fe - t * 1.5f + inw * 2.5f;
            float deep = 11f;
            var ab = a + inw * deep; var eb = e + inw * deep;
            var paint = C(0.95f, 0.95f, 0.93f, 0.5f);
            // Glass all round the front, chrome bands, a boomerang roof that sweeps up over the street side.
            WallC(b, a, e, 0.4f, 4.0f, CityAtlas.Shopfront, paint, 0.4f);
            WallC(b, e, eb, 0.4f, 4.0f, CityAtlas.Shopfront, paint, 0.4f);
            WallC(b, ab, a, 0.4f, 4.0f, CityAtlas.Shopfront, paint, 0.4f);
            WallC(b, eb, ab, 0f, 4.2f, CityAtlas.StuccoPlain, C(0.95f, 0.62f, 0.52f), 0f);
            var chrome = Mats.Lit("c.chrome", new Color(0.8f, 0.82f, 0.84f), 0.92f, 0.95f);
            var teal = Mats.Lit("c.dinerteal", new Color(0.36f, 0.78f, 0.74f), 0.6f);
            float yaw = Quaternion.LookRotation(n).eulerAngles.y;
            var mid = (a + e) * 0.5f + inw * (deep * 0.5f);
            b.OrientedBox(teal, teal, mid, new Vector3(len - 2.8f, 0.4f, deep + 0.2f), yaw);
            b.OrientedBox(chrome, chrome, mid + Vector3.up * 0.4f, new Vector3(len - 2.8f, 0.12f, deep + 0.25f), yaw);
            // The roof slab: low at the back (4.2 m), soaring to 7 m over the front with a 3 m overhang.
            var r0p = ab - t * 0.6f + Vector3.up * 4.2f; var r1p = eb + t * 0.6f + Vector3.up * 4.2f;
            var r2p = e + t * 1.2f + n * 3f + Vector3.up * 7f; var r3p = a - t * 1.2f + n * 3f + Vector3.up * 7f;
            var roofMat = Mats.Lit("c.dinerroof", new Color(0.96f, 0.95f, 0.92f), 0.4f);
            b.Quad(roofMat, r3p, r2p, r1p, r0p, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            b.Quad(roofMat, r0p + Vector3.down * 0.3f, r1p + Vector3.down * 0.3f, r2p + Vector3.down * 0.3f, r3p + Vector3.down * 0.3f, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            b.Quad(neonTeal, r3p + Vector3.down * 0.3f, r3p, r2p, r2p + Vector3.down * 0.3f, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            // Fill the gap between the walls and the sloping roof.
            QuadUp(b, gnd, a + Vector3.up * 4.0f, e + Vector3.up * 4.0f, eb + Vector3.up * 4.0f, ab + Vector3.up * 4.0f, CityAtlas.RoofMembrane, C(0.7f, 0.7f, 0.7f), t, inw);
            b.Box(chrome, chrome, Vector3.Min(a, e) + new Vector3(-0.1f, 4.0f, -0.1f), Vector3.Max(a, e) + new Vector3(0.1f, 4.25f, 0.1f));
            // The sign: a pylon with a starburst and the name in neon.
            var pole = fa + t * (len - 1f) + n * 0.5f;
            Pylon(pole, 13f, "SATELLITE DINER", true, yaw, neonTeal);
            for (int i = 0; i < 2; i++) CafeTable(fa + t * (2f + i * 2.6f) + inw * 1.1f + Vector3.up * Kerb, i);
            CarParkLines(c0, c1, r0, r1, front);
            FarBox(Mathf.Min(a.x, eb.x), Mathf.Min(a.z, eb.z), Mathf.Max(a.x, eb.x), Mathf.Max(a.z, eb.z), 5f, CityAtlas.Shopfront, paint, CityAtlas.RoofMembrane);
            solids.Box(Vector3.Min(Vector3.Min(a, e), Vector3.Min(ab, eb)), Vector3.Max(Vector3.Max(a, e), Vector3.Max(ab, eb)) + Vector3.up * 7f);
        }

        void Motel(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int front = FrontOf(c0, c1, r0, r1, open);
            Side(x0 + 0.4f, z0 + 0.4f, x1 - 0.4f, z1 - 0.4f, front, out var fa, out var fe, out var n);
            var t = (fe - fa).normalized; var inw = -n;
            float len = (fe - fa).magnitude;
            float lotDeep = front < 2 ? (z1 - z0) : (x1 - x0);
            float deep = Mathf.Min(10f, lotDeep - 2.4f);
            var a = fa + inw * 2.2f; var e = fe + inw * 2.2f;
            var ab = a + inw * deep; var eb = e + inw * deep;
            int seed = c0 * 11 + r0;
            var paint = Pick(MidCentury, seed, 2);
            float yaw = Quaternion.LookRotation(n).eulerAngles.y;
            // Two floors of rooms facing the car park, a walkway along the upper floor, stairs at the end.
            WallC(b, a, e, 0f, 3.1f, CityAtlas.Motel, paint, 0f);
            WallC(b, a, e, 3.1f, 6.4f, CityAtlas.Motel, paint, 3.1f);
            WallC(b, e, eb, 0f, 6.4f, CityAtlas.StuccoPlain, paint, 0f);
            WallC(b, eb, ab, 0f, 6.4f, CityAtlas.StuccoPlain, paint, 0f);
            WallC(b, ab, a, 0f, 6.4f, CityAtlas.StuccoPlain, paint, 0f);
            var mid = (a + e) * 0.5f;
            var slab = Mats.Lit("c.motelslab", new Color(0.9f, 0.9f, 0.88f), 0.3f);
            b.OrientedBox(slab, slab, mid + n * 0.8f + Vector3.up * 3.0f, new Vector3(len, 0.25f, 1.7f), yaw);
            b.OrientedBox(slab, slab, mid + n * 0.9f + Vector3.up * 6.4f, new Vector3(len + 0.6f, 0.35f, 2.2f), yaw);
            QuadUp(b, gnd, a + Vector3.up * 6.4f, e + Vector3.up * 6.4f, eb + Vector3.up * 6.4f, ab + Vector3.up * 6.4f, CityAtlas.RoofMembrane, C(0.8f, 0.8f, 0.8f), t, inw);
            var rail = Mats.Lit("c.motelrail", new Color(0.95f, 0.95f, 0.93f), 0.4f);
            b.Beam(rail, a + n * 1.6f + Vector3.up * 4.25f, e + n * 1.6f + Vector3.up * 4.25f, 0.06f);
            for (float u = 0f; u <= len; u += 2.4f)
            {
                var p = a + t * u + n * 1.6f;
                b.Beam(rail, p + Vector3.up * 3.25f, p + Vector3.up * 4.25f, 0.04f);
                if (u % 4.8f < 0.01f) b.Beam(slab, p + Vector3.up * 0f, p + Vector3.up * 3.0f, 0.18f);
            }
            for (int k = 0; k < 12; k++)
            {
                float u = len - 0.6f - k * 0.28f, hgt = 3.1f - k * 0.26f;
                b.OrientedBox(slab, slab, a + t * u + n * 2.3f, new Vector3(0.28f, Mathf.Max(0.1f, hgt), 1.1f), yaw);
            }
            // A pool in the corner of the lot and the tall sign by the boulevard.
            var poolAt = fa + t * 3f + n * 0f;
            Pylon(fa + t * 1.2f + n * 0.4f, 11f, seed % 2 == 0 ? "DRIFTWOOD MOTEL" : "SAND DOLLAR INN", false, yaw, neonPink);
            _ = poolAt;
            CarParkLines(c0, c1, r0, r1, front);
            FarBox(Mathf.Min(a.x, eb.x), Mathf.Min(a.z, eb.z), Mathf.Max(a.x, eb.x), Mathf.Max(a.z, eb.z), 6.4f, CityAtlas.Motel, paint, CityAtlas.RoofMembrane);
            solids.Box(Vector3.Min(Vector3.Min(a, e), Vector3.Min(ab, eb)), Vector3.Max(Vector3.Max(a, e), Vector3.Max(ab, eb)) + Vector3.up * 6.4f);
        }

        void CarWash(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int front = FrontOf(c0, c1, r0, r1, open);
            Side(x0 + 0.5f, z0 + 0.5f, x1 - 0.5f, z1 - 0.5f, front, out var fa, out var fe, out var n);
            var t = (fe - fa).normalized; var inw = -n;
            float len = (fe - fa).magnitude;
            var paint = C(0.55f, 0.82f, 0.9f, 0.3f);
            // A long open tunnel: walls on its long sides, open at the ends (on the lot's axis).
            var a = fa + inw * 0.5f; var e = fe + inw * 0.5f;
            var ab = a + inw * 8.5f; var eb = e + inw * 8.5f;
            WallC(b, a, e, 0f, 4.6f, CityAtlas.Corrugated, paint, 0f);
            WallC(b, eb, ab, 0f, 4.6f, CityAtlas.Corrugated, paint, 0f);
            b.Wall(fac, e, a, 0f, 4.6f, CityAtlas.StuccoPlain, paint, 0f, 0f);
            QuadUp(b, gnd, a + Vector3.up * 4.6f, e + Vector3.up * 4.6f, eb + Vector3.up * 4.6f, ab + Vector3.up * 4.6f, CityAtlas.RoofMembrane, C(0.8f, 0.8f, 0.8f), t, inw);
            float yaw = Quaternion.LookRotation(n).eulerAngles.y;
            // Brushes (blue blobs) inside and a wave-shaped sign on the roof.
            for (int i = 1; i <= 3; i++) b.Cylinder(Mats.Lit("c.brush", new Color(0.2f, 0.35f, 0.85f), 0.2f), null, a + t * (len * i / 4f) + inw * 4.25f, 0.8f, 3.5f, 8);
            BigSign(dress.At(a), (a + e) * 0.5f + n * 0.06f + Vector3.up * 5.4f, n, "WAVE WASH", 1.3f);
            for (float u = 2f; u < len - 1f; u += 6f) b.Cylinder(metal, metal, fa + t * u + n * 9f, 0.1f, 2.2f, 6);
            FarBox(Mathf.Min(a.x, eb.x), Mathf.Min(a.z, eb.z), Mathf.Max(a.x, eb.x), Mathf.Max(a.z, eb.z), 4.6f, CityAtlas.Corrugated, paint, CityAtlas.RoofMembrane);
            solids.Box(Vector3.Min(Vector3.Min(a, e), Vector3.Min(ab, eb)), Vector3.Max(Vector3.Max(a, e), Vector3.Max(ab, eb)) + Vector3.up * 4.6f);
            // Round 5: where a car gets washed - the tunnel and its apron (a car waiting at the entrance counts too).
            var wash = new Bounds((a + eb) * 0.5f + Vector3.up * 2f, Vector3.zero);
            wash.Encapsulate(Vector3.Min(Vector3.Min(a, e), Vector3.Min(ab, eb)));
            wash.Encapsulate(Vector3.Max(Vector3.Max(a, e), Vector3.Max(ab, eb)) + Vector3.up * 4.6f);
            wash.Expand(new Vector3(14f, 0f, 14f));
            CarWashes.Add(wash);
            _ = yaw;
        }

        void Warehouse(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int seed = c0 * 19 + r0 * 5;
            var paint = Pick(Industrial, seed, 1);
            float h = 8f + 5f * Hash(seed, 2);
            const float inset = 0.5f;
            float ax0 = x0 + inset, az0 = z0 + inset, ax1 = x1 - inset, az1 = z1 - inset;
            for (int s = 0; s < 4; s++)
            {
                Side(ax0, az0, ax1, az1, s, out var a, out var e, out _);
                if (open[s])
                {
                    WallC(b, a, e, 0f, 4f, CityAtlas.Rollup, C(0.95f, 0.95f, 0.95f), 0f);
                    WallC(b, a, e, 4f, h, CityAtlas.Corrugated, paint, 0f);
                }
                else WallC(b, a, e, 0f, h, CityAtlas.Corrugated, paint, 0f);
            }
            // A low-pitched gable roof along the long side.
            bool alongX = ax1 - ax0 >= az1 - az0;
            var c00 = new Vector3(ax0, 0, az0); var c10 = new Vector3(ax1, 0, az0); var c11 = new Vector3(ax1, 0, az1); var c01 = new Vector3(ax0, 0, az1);
            if (alongX) GableRoof(b, c00, c10, c11, c01, h, 1.8f, CityAtlas.Corrugated, C(0.7f, 0.72f, 0.74f), CityAtlas.Corrugated, paint);
            else GableRoof(b, c10, c11, c01, c00, h, 1.8f, CityAtlas.Corrugated, C(0.7f, 0.72f, 0.74f), CityAtlas.Corrugated, paint);
            FarBox(ax0, az0, ax1, az1, h, CityAtlas.Corrugated, paint, CityAtlas.Corrugated);
            solids.Box(new Vector3(ax0, 0, az0), new Vector3(ax1, h + 1.8f, az1));
        }

        void WharfShed(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            int seed = c0 * 7 + r0;
            var paint = new[] { C(0.72f, 0.3f, 0.24f, 0.4f), C(0.95f, 0.94f, 0.9f, 0.6f), C(0.36f, 0.58f, 0.6f, 0.3f), C(0.9f, 0.78f, 0.5f, 0.5f) }[seed % 4];
            const float inset = 0.5f, h = 7f;
            float ax0 = x0 + inset, az0 = z0 + inset, ax1 = x1 - inset, az1 = z1 - inset;
            for (int s = 0; s < 4; s++)
            {
                Side(ax0, az0, ax1, az1, s, out var a, out var e, out _);
                WallC(b, a, e, 0f, h, s == 0 ? CityAtlas.Shopfront : CityAtlas.Board, paint, 0f);
            }
            // Gable facing the bay (north-south ridge).
            GableRoof(b, new Vector3(ax0, 0, az0), new Vector3(ax0, 0, az1), new Vector3(ax1, 0, az1), new Vector3(ax1, 0, az0), h, 3.5f, CityAtlas.Corrugated, C(0.6f, 0.62f, 0.64f), CityAtlas.Board, paint);
            string[] names = { "BRIGHTWATER FISH CO", "CRAB SHACK", "OYSTER BAR", "BAIT & TACKLE", "SALT HOUSE" };
            BigSign(dress.At(ax0, az0), new Vector3((ax0 + ax1) / 2, h - 1.2f, az0 - 0.08f), Vector3.back, names[seed % names.Length], 1.0f);
            BigSign(dress.At(ax0, az1), new Vector3((ax0 + ax1) / 2, h - 1.2f, az1 + 0.08f), Vector3.forward, names[(seed + 2) % names.Length], 1.0f);
            FarBox(ax0, az0, ax1, az1, h + 1.5f, CityAtlas.Board, paint, CityAtlas.Corrugated);
            solids.Box(new Vector3(ax0, 0, az0), new Vector3(ax1, h + 3.5f, az1));
        }

        void BeachShack(int c0, int c1, int r0, int r1, bool[] open)
        {
            Rect(c0, c1, r0, r1, out float x0, out float z0, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            string[] names = { "SURF SHACK", "TACOS PLAYA", "ICE CREAM", "BIKE RENTALS", "SUNDIAL SNACKS", "SHAVE ICE", "BEACH GEAR", "FISH TACOS" };
            int count = Mathf.Max(1, r1 - r0 + 1);
            for (int i = 0; i < count; i++)
            {
                if (Round7Places.IsArcadeTile(c0, r1 - i)) continue;   // round 7: Pixel Pier Arcade stands here (CityRound7Coast)
                float sz0 = z0 + i * Tile + 0.8f, sz1 = sz0 + Tile - 1.6f;
                int seed = c0 * 13 + r0 + i;
                var paint = Pick(Beach, seed, 4);
                float h = 3.6f + Hash(seed, 1) * 0.8f;
                float sx0 = x0 + 0.8f, sx1 = x1 - 0.4f;
                for (int s = 0; s < 4; s++)
                {
                    Side(sx0, sz0, sx1, sz1, s, out var a, out var e, out _);
                    WallC(b, a, e, 0f, h, s == 3 ? CityAtlas.Shopfront : CityAtlas.Board, paint, 0f);
                }
                b.AFloor(gnd, sx0 - 0.3f, sz0 - 0.3f, sx1 + 0.3f, sz1 + 0.3f, h, CityAtlas.RoofMembrane, C(0.85f, 0.85f, 0.85f));
                var awn = awnings[seed % awnings.Length];
                Awning(dress.At(sx1, sz0), awn, new Vector3(sx1, 0, (sz0 + sz1) * 0.5f), Vector3.forward, Vector3.right, sz1 - sz0 - 0.6f, h - 0.6f);
                BigSign(dress.At(sx1, sz0), new Vector3(sx1 + 0.06f, h + 0.5f, (sz0 + sz1) * 0.5f), Vector3.right, names[seed % names.Length], 0.75f);
                FarBox(sx0, sz0, sx1, sz1, h, CityAtlas.Board, paint, CityAtlas.RoofMembrane);
                solids.Box(new Vector3(sx0, 0, sz0), new Vector3(sx1, h, sz1));
            }
        }

        // MARK: Containers, fences, the Safehouse

        void Containers(MeshBuilder b, int c, int r, float x0, float z0)
        {
            // Two rows of 6 m boxes, stacked one to three high.
            for (int row = 0; row < 2; row++)
            {
                int stack = 1 + Mathf.FloorToInt(Hash(c * 5 + row, r) * 2.99f);
                for (int s = 0; s < stack; s++)
                {
                    var m = containers[Mathf.FloorToInt(Hash(c + s * 13, r * 7 + row) * containers.Length) % containers.Length];
                    float zz = z0 + 1.2f + row * 3.0f + 1.8f;
                    float xx = x0 + 2f + Hash(r, c + s) * 1.0f;
                    b.Box(m, m, new Vector3(xx, s * 2.6f, zz), new Vector3(xx + 6.06f, (s + 1) * 2.6f - 0.02f, zz + 2.44f), uvScale: 0.5f);
                }
                solids.Box(new Vector3(x0 + 2f, 0, z0 + 3f + row * 3f), new Vector3(x0 + 9f, stack * 2.6f, z0 + 5.4f + row * 3f));
            }
            far.At(x0 + 5, z0 + 5).Box(containers[(c + r) % containers.Length], containers[(c + r) % containers.Length], new Vector3(x0 + 2f, 0, z0 + 3f), new Vector3(x0 + 8f, 5.2f, z0 + 8.5f), uvScale: 0.5f);
        }

        void FenceTile(MeshBuilder b, int c, int r, float x0, float z0, float x1, float z1)
        {
            bool ns = K(c, r - 1) == TileKind.Fence || K(c, r + 1) == TileKind.Fence;
            float mx = (x0 + x1) / 2, mz = (z0 + z1) / 2;
            if (ns) b.Box(fence, fence, new Vector3(mx - 0.04f, 0, z0), new Vector3(mx + 0.04f, 2.4f, z1));
            else b.Box(fence, fence, new Vector3(x0, 0, mz - 0.04f), new Vector3(x1, 2.4f, mz + 0.04f));
        }

        void Safehouse()
        {
            int minC = int.MaxValue, maxC = int.MinValue, minR = int.MaxValue, maxR = int.MinValue;
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                    if (K(c, r) == TileKind.Safehouse) { minC = Mathf.Min(minC, c); maxC = Mathf.Max(maxC, c); minR = Mathf.Min(minR, r); maxR = Mathf.Max(maxR, r); }
            if (minC == int.MaxValue) return;
            Rect(minC, maxR, out float x0, out float z0, out _, out _);
            Rect(maxC, minR, out _, out _, out float x1, out float z1);
            var b = blocks.At((x0 + x1) / 2, (z0 + z1) / 2);
            // A garage canopy: posts and a flat roof, open to the street.
            foreach (var x in new[] { x0 + 0.3f, x1 - 0.6f })
                foreach (var z in new[] { z0 + 0.3f, z1 - 0.6f })
                    b.Box(curb, curb, new Vector3(x, 0, z), new Vector3(x + 0.3f, 5f, z + 0.3f));
            b.ABox(fac, CityAtlas.Concrete, C(0.8f, 0.8f, 0.82f), new Vector3(x0, 5f, z0), new Vector3(x1, 5.8f, z1), gnd, CityAtlas.RoofMembrane, C(0.7f, 0.7f, 0.7f));
            b.Box(roof, roof, new Vector3(x0, 4.98f, z0), new Vector3(x1, 5.0f, z1), bottom: true, bottomMat: roof);
            var sign = Mats.Glow("c.safesign", new Color(0.1f, 0.9f, 0.8f), new Color(0.2f, 2.4f, 2.2f));
            b.Box(sign, sign, new Vector3(x0 + 2f, 5.8f, z0 - 0.05f), new Vector3(x1 - 2f, 6.5f, z0 + 0.1f));
        }
    }
}
