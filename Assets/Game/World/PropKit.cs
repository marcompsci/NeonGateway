using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 6: modelled street props for the gameplay features (they replace round 5's grey boxes in StreetLifeViews):
    /// skate plaza features (kicker, funbox, quarter pipe with coping and deck, hip, ledge with steel edges), multi-level
    /// concrete parking garages (decks, columns, parapets, a ramp, a stair core, lights under every deck that come on at
    /// night, signs), bus shelters (glass, roof, bench, a route flag with invented route and stop names, a lit ad panel),
    /// the Low Tide Body &amp; Paint spray booth (panel walls, roof filter boxes, a stack, booth lights, sign, drums), police
    /// sawhorse barricades with striped boards and a flasher, roadblock cones, and the tow hook.
    ///
    /// Everything is built into MeshBuilders and baked into one object per structure. Concrete, asphalt and wood use the
    /// city's ground atlas (CityAtlas.Terrain, tinted by vertex colour); plain matte colours fold into the shared
    /// vertex-coloured material (Mats.PlainCity); polished steel, glass, lights and sign faces keep their own - so a
    /// structure costs 3-6 draw calls. All names and words are invented for Port Aurora.
    /// </summary>
    public static class PropKit
    {
        // MARK: Materials

        public static Material Terrain => CityAtlas.Terrain;
        public static Material Steel => Mats.Lit("p.steel", new Color(0.62f, 0.64f, 0.67f), 0.72f, 0.85f);
        public static Material Dark => Mats.Lit("p.dark", new Color(0.07f, 0.07f, 0.075f), 0.35f);
        public static Material White => Mats.Lit("p.white", new Color(0.9f, 0.9f, 0.88f), 0.4f);
        public static Material Orange => Mats.Lit("p.orange", new Color(0.95f, 0.38f, 0.05f), 0.45f);
        public static Material Yellow => Mats.Lit("p.yellow", new Color(0.95f, 0.75f, 0.1f), 0.45f);
        public static Material Teal => Mats.Lit("p.teal", new Color(0.06f, 0.42f, 0.45f), 0.4f);
        public static Material Wood => Mats.Lit("p.wood", new Color(0.5f, 0.33f, 0.18f), 0.3f);
        public static Material Panel => Mats.Lit("p.panel", new Color(0.82f, 0.83f, 0.82f), 0.35f);
        public static Material Rubber => Mats.Lit("p.rubber", new Color(0.03f, 0.03f, 0.03f), 0.2f);
        public static Material Grey => Mats.Lit("p.grey", new Color(0.42f, 0.43f, 0.45f), 0.3f);
        public static Material Glass => Mats.Clear("p.glass", new Color(0.55f, 0.66f, 0.7f, 0.25f), 0.95f);

        static readonly Dictionary<string, Material> glows = new Dictionary<string, Material>();
        static readonly List<(Material, Color, Color)> nightList = new List<(Material, Color, Color)>();
        static CityBuilder registered;

        /// <summary>An emissive colour that brightens at night (registered with the city's day/night glow list).</summary>
        public static Material Glow(string key, Color colour, Color day, Color night)
        {
            Reregister();
            if (glows.TryGetValue(key, out var m)) return m;
            m = Mats.Glow(key, colour, day);
            glows[key] = m;
            NightGlow(m, day, night);
            return m;
        }

        static void NightGlow(Material m, Color day, Color night)
        {
            nightList.Add((m, day, night));
            CityBuilder.Last?.NightGlow.Add((m, day, night));
        }

        /// <summary>A new city (a new glow list): hand it every prop glow made so far.</summary>
        static void Reregister()
        {
            var city = CityBuilder.Last;
            if (city == null || city == registered) return;
            registered = city;
            foreach (var e in nightList) if (!city.NightGlow.Contains(e)) city.NightGlow.Add(e);
        }

        /// <summary>Forget the painted boards (the stop names changed): they are drawn again on next use.</summary>
        public static void ResetBoards() { boards = null; signMat = null; }

        public static Material LampWarm => Glow("p.lamp.warm", new Color(1f, 0.92f, 0.75f), new Color(0.25f, 0.23f, 0.18f), new Color(4.5f, 4f, 3f));
        public static Material LampCool => Glow("p.lamp.cool", new Color(0.9f, 0.95f, 1f), new Color(0.25f, 0.27f, 0.3f), new Color(3.6f, 4f, 4.6f));
        /// <summary>A deck's underside: concrete by day, washed by its strip lights at night.</summary>
        public static Material Soffit => Glow("p.soffit", new Color(0.55f, 0.55f, 0.53f), new Color(0f, 0f, 0f), new Color(0.27f, 0.28f, 0.29f));
        public static Material Amber => Glow("p.amber", new Color(1f, 0.6f, 0.1f), new Color(0.6f, 0.3f, 0.02f), new Color(5f, 2.4f, 0.3f));

        static TextBoards boards;
        static Material signMat, stripeMat;

        /// <summary>The props' painted boards (route flags, garage and body-shop signs), one texture.</summary>
        public static TextBoards Boards
        {
            get
            {
                if (boards != null) return boards;
                var white = new Color32(245, 245, 240, 255);
                var list = new List<TextBoards.Board>
                {
                    new TextBoards.Board { Key = "park", Lines = new[] { "P" }, Scales = new[] { 8 }, Top = new Color32(20, 70, 160, 255), Bottom = new Color32(20, 70, 160, 255), Text = white, W = 64, H = 64, Motif = 1 },
                    new TextBoards.Board { Key = "park.blade", Lines = new[] { "PARK" }, Scales = new[] { 5 }, Top = new Color32(20, 70, 160, 255), Bottom = new Color32(14, 52, 125, 255), Text = white, W = 150, H = 54, Motif = 1 },
                    new TextBoards.Board { Key = "lvl1", Lines = new[] { "LEVEL 1" }, Scales = new[] { 3 }, Top = new Color32(235, 190, 30, 255), Bottom = new Color32(235, 190, 30, 255), Text = new Color32(20, 20, 20, 255), W = 120, H = 34 },
                    new TextBoards.Board { Key = "lvl2", Lines = new[] { "LEVEL 2" }, Scales = new[] { 3 }, Top = new Color32(235, 190, 30, 255), Bottom = new Color32(235, 190, 30, 255), Text = new Color32(20, 20, 20, 255), W = 120, H = 34 },
                    new TextBoards.Board { Key = "lvl3", Lines = new[] { "ROOF" }, Scales = new[] { 3 }, Top = new Color32(235, 190, 30, 255), Bottom = new Color32(235, 190, 30, 255), Text = new Color32(20, 20, 20, 255), W = 120, H = 34 },
                    new TextBoards.Board { Key = "exit", Lines = new[] { "EXIT" }, Scales = new[] { 3 }, Top = new Color32(30, 140, 60, 255), Bottom = new Color32(30, 140, 60, 255), Text = white, W = 80, H = 34 },
                    new TextBoards.Board { Key = "lowtide", Lines = new[] { "LOW TIDE", "BODY & PAINT" }, Scales = new[] { 5, 3 }, Top = new Color32(18, 40, 60, 255), Bottom = new Color32(10, 24, 38, 255), Text = new Color32(120, 230, 235, 255), Accent = new Color32(240, 110, 60, 255), W = 330, H = 110, Motif = 3 },
                    new TextBoards.Board { Key = "booth", Lines = new[] { "SPRAY BOOTH", "DOORS CLOSED WHEN SPRAYING" }, Scales = new[] { 3, 1 }, Top = new Color32(245, 245, 240, 255), Bottom = new Color32(245, 245, 240, 255), Text = new Color32(180, 30, 20, 255), W = 200, H = 50, Motif = 0 },
                    new TextBoards.Board { Key = "ad.shelter", Lines = new[] { "SUNDIAL", "SODA", "ICE COLD" }, Scales = new[] { 4, 4, 2 }, Top = new Color32(250, 150, 60, 255), Bottom = new Color32(230, 60, 90, 255), Text = white, Accent = new Color32(255, 230, 120, 255), W = 120, H = 220, Motif = 0 },
                    new TextBoards.Board { Key = "harbor", Lines = new[] { "POLICE LINE" }, Scales = new[] { 3 }, Top = new Color32(20, 30, 60, 255), Bottom = new Color32(20, 30, 60, 255), Text = white, W = 140, H = 30 },
                    // interiors (Interiors.cs)
                    new TextBoards.Board { Key = "store", Lines = new[] { "LOOM & LANTERN", "CLOTHING" }, Scales = new[] { 4, 2 }, Top = new Color32(30, 30, 34, 255), Bottom = new Color32(30, 30, 34, 255), Text = white, W = 200, H = 70, Motif = 0 },
                    new TextBoards.Board { Key = "barber", Lines = new[] { "GULL POINT", "CLIPPERS" }, Scales = new[] { 3, 2 }, Top = new Color32(120, 20, 24, 255), Bottom = new Color32(90, 14, 18, 255), Text = white, Accent = new Color32(245, 220, 150, 255), W = 220, H = 70, Motif = 1 },
                    // Round 7: curve warnings on Paloma Canyon Road; the diner's and the arcade's boards (Interiors.cs).
                    new TextBoards.Board { Key = "canyon.curve", Lines = new[] { "SHARP", "CURVE", "15" }, Scales = new[] { 3, 3, 4 }, Top = new Color32(240, 190, 20, 255), Bottom = new Color32(240, 190, 20, 255), Text = new Color32(20, 20, 20, 255), W = 90, H = 110, Motif = 1 },
                    new TextBoards.Board { Key = "diner.menu", Lines = new[] { "SATELLITE DINER", "BURGER  6", "PANCAKES  5", "MILKSHAKE  4", "PIE  3" }, Scales = new[] { 2, 2, 2, 2, 2 }, Top = new Color32(20, 20, 24, 255), Bottom = new Color32(20, 20, 24, 255), Text = new Color32(245, 240, 220, 255), Accent = new Color32(90, 220, 210, 255), W = 210, H = 120, Motif = 1 },
                    new TextBoards.Board { Key = "diner.sign", Lines = new[] { "SATELLITE", "DINER" }, Scales = new[] { 4, 3 }, Top = new Color32(18, 90, 96, 255), Bottom = new Color32(10, 60, 66, 255), Text = white, Accent = new Color32(255, 120, 170, 255), W = 210, H = 76, Motif = 2 },
                    new TextBoards.Board { Key = "arcade.sign", Lines = new[] { "PIXEL PIER", "ARCADE" }, Scales = new[] { 4, 3 }, Top = new Color32(40, 10, 70, 255), Bottom = new Color32(16, 4, 34, 255), Text = new Color32(255, 120, 230, 255), Accent = new Color32(90, 240, 255, 255), W = 220, H = 76, Motif = 5 },
                    new TextBoards.Board { Key = "arcade.prizes", Lines = new[] { "PRIZES", "TICKETS" }, Scales = new[] { 3, 2 }, Top = new Color32(250, 200, 40, 255), Bottom = new Color32(240, 120, 30, 255), Text = new Color32(30, 10, 40, 255), W = 120, H = 60, Motif = 1 },
                    new TextBoards.Board { Key = "arcade.dash", Lines = new[] { "NEON", "LANE DASH" }, Scales = new[] { 2, 2 }, Top = new Color32(10, 10, 30, 255), Bottom = new Color32(30, 0, 50, 255), Text = new Color32(90, 240, 255, 255), Accent = new Color32(255, 90, 200, 255), W = 110, H = 44, Motif = 0 },
                    new TextBoards.Board { Key = "arcade.cab", Lines = new[] { "TIDE", "TOWERS" }, Scales = new[] { 2, 2 }, Top = new Color32(10, 30, 10, 255), Bottom = new Color32(0, 50, 30, 255), Text = new Color32(140, 255, 120, 255), W = 110, H = 44, Motif = 0 },
                    new TextBoards.Board { Key = "arcade.cab2", Lines = new[] { "GULL", "RACER" }, Scales = new[] { 2, 2 }, Top = new Color32(40, 10, 0, 255), Bottom = new Color32(60, 20, 0, 255), Text = new Color32(255, 170, 60, 255), W = 110, H = 44, Motif = 0 },
                };
                foreach (var stop in StopNames)
                    list.Add(new TextBoards.Board
                    {
                        Key = "stop." + stop, Lines = new[] { "HARBOR LOOP", "ROUTE 7  .  ROUTE 22", stop.ToUpperInvariant() }, Scales = new[] { 2, 1, 2 },
                        Top = new Color32(8, 110, 120, 255), Bottom = new Color32(6, 80, 90, 255), Text = white, W = 170, H = 70, Motif = 1,
                    });
                boards = new TextBoards("props.boards", 1024, 1024, list);   // round 7: taller (the new boards filled 512)
                return boards;
            }
        }

        /// <summary>Stop names on the route flags (BusLines' stops; others fall back to a generic flag).</summary>
        public static readonly List<string> StopNames = new List<string>();

        public static Material Signs
        {
            get
            {
                Reregister();
                if (signMat != null) return signMat;
                signMat = new Material(Mats.Mapped("p.signs.base", Boards.Texture, Boards.Texture, new Color(0.25f, 0.25f, 0.25f), 0.5f)) { name = "p.signs" };
                signMat.SetTexture("_BaseMap", Boards.Texture);
                signMat.SetTexture("_EmissionMap", Boards.Texture);
                NightGlow(signMat, new Color(0.12f, 0.12f, 0.12f), new Color(1.3f, 1.3f, 1.3f));
                return signMat;
            }
        }

        /// <summary>Diagonal orange-and-white reflective stripes (barricade boards).</summary>
        public static Material Stripes
        {
            get
            {
                if (stripeMat != null) return stripeMat;
                const int W = 128, H = 32;
                var px = new Color32[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        bool o = ((x + y) / 16) % 2 == 0;
                        bool edge = y < 2 || y >= H - 2;
                        px[y * W + x] = edge ? new Color32(40, 40, 40, 255) : o ? new Color32(245, 100, 20, 255) : new Color32(245, 245, 240, 255);
                    }
                var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "p.stripes", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
                t.SetPixels32(px);
                t.Apply(true, true);
                stripeMat = Mats.Mapped("p.stripes", t, Texture2D.blackTexture, Color.black, 0.55f);
                return stripeMat;
            }
        }

        // MARK: Geometry helpers (local space through a matrix)

        /// <summary>A quad a-b-c-d, wound to face `towards` (local direction), UVs from the face plane in metres.</summary>
        public static void Q(MeshBuilder b, Matrix4x4 m, Material mat, Vector3 a, Vector3 bb, Vector3 c, Vector3 d, Vector3 towards, Color? tint = null)
        {
            Vector3 A = m.MultiplyPoint3x4(a), B = m.MultiplyPoint3x4(bb), C = m.MultiplyPoint3x4(c), D = m.MultiplyPoint3x4(d);
            var n = m.MultiplyVector(towards);
            if (Vector3.Dot(Vector3.Cross(B - A, C - A) + Vector3.Cross(C - A, D - A), n) < 0f) { var t = B; B = D; D = t; }
            Plane(n, out var u, out var v);
            b.Quad(mat, A, B, C, D, new Vector2(Vector3.Dot(A, u), Vector3.Dot(A, v)), new Vector2(Vector3.Dot(B, u), Vector3.Dot(B, v)),
                   new Vector2(Vector3.Dot(C, u), Vector3.Dot(C, v)), new Vector2(Vector3.Dot(D, u), Vector3.Dot(D, v)), tint);
        }

        /// <summary>The same with atlas UVs: `cell` tiled in metres over the face, tinted.</summary>
        public static void AQ(MeshBuilder b, Matrix4x4 m, CityAtlas.CellInfo cell, Color32 tint, Vector3 a, Vector3 bb, Vector3 c, Vector3 d, Vector3 towards)
        {
            Vector3 A = m.MultiplyPoint3x4(a), B = m.MultiplyPoint3x4(bb), C = m.MultiplyPoint3x4(c), D = m.MultiplyPoint3x4(d);
            var n = m.MultiplyVector(towards);
            if (Vector3.Dot(Vector3.Cross(B - A, C - A) + Vector3.Cross(C - A, D - A), n) < 0f) { var t = B; B = D; D = t; }
            Plane(n, out var u, out var v);
            Vector2 U(Vector3 p) => new Vector2(Vector3.Dot(p, u) / cell.Width, Vector3.Dot(p, v) / cell.Height);
            b.AQuad(Terrain, A, B, C, D, U(A), U(B), U(C), U(D), cell.Index, tint);
        }

        static void Plane(Vector3 n, out Vector3 u, out Vector3 v)
        {
            n = n.normalized;
            if (Mathf.Abs(n.y) > 0.7f) { u = Vector3.right; v = Vector3.forward; return; }
            u = Vector3.Cross(Vector3.up, n).normalized;
            v = Vector3.up;
        }

        /// <summary>A local box (all six faces) in `mat`.</summary>
        public static void Box(MeshBuilder b, Matrix4x4 m, Material mat, Vector3 min, Vector3 max, Color? tint = null, bool bottom = false)
        {
            var lo = Vector3.Min(min, max); max = Vector3.Max(min, max); min = lo;
            Vector3 P(int x, int y, int z) => new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
            Q(b, m, mat, P(0, 0, 0), P(1, 0, 0), P(1, 1, 0), P(0, 1, 0), Vector3.back, tint);
            Q(b, m, mat, P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), Vector3.forward, tint);
            Q(b, m, mat, P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0), Vector3.left, tint);
            Q(b, m, mat, P(1, 0, 0), P(1, 0, 1), P(1, 1, 1), P(1, 1, 0), Vector3.right, tint);
            Q(b, m, mat, P(0, 1, 0), P(1, 1, 0), P(1, 1, 1), P(0, 1, 1), Vector3.up, tint);
            if (bottom) Q(b, m, mat, P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1), Vector3.down, tint);
        }

        /// <summary>A local box in the ground atlas (concrete, asphalt, planks).</summary>
        public static void ABox(MeshBuilder b, Matrix4x4 m, CityAtlas.CellInfo cell, Color32 tint, Vector3 min, Vector3 max, bool bottom = false)
        {
            var lo = Vector3.Min(min, max); max = Vector3.Max(min, max); min = lo;
            Vector3 P(int x, int y, int z) => new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
            AQ(b, m, cell, tint, P(0, 0, 0), P(1, 0, 0), P(1, 1, 0), P(0, 1, 0), Vector3.back);
            AQ(b, m, cell, tint, P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), Vector3.forward);
            AQ(b, m, cell, tint, P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0), Vector3.left);
            AQ(b, m, cell, tint, P(1, 0, 0), P(1, 0, 1), P(1, 1, 1), P(1, 1, 0), Vector3.right);
            AQ(b, m, cell, tint, P(0, 1, 0), P(1, 1, 0), P(1, 1, 1), P(0, 1, 1), Vector3.up);
            if (bottom) AQ(b, m, cell, tint, P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1), Vector3.down);
        }

        /// <summary>A round bar from a to b (local), `sides` facets.</summary>
        public static void Bar(MeshBuilder b, Matrix4x4 m, Material mat, Vector3 a, Vector3 e, float r, int sides = 8, Color? tint = null, bool caps = false)
        {
            var d = e - a;
            if (d.sqrMagnitude < 1e-8f) return;
            var f = d.normalized;
            var s0 = Vector3.Cross(f, Mathf.Abs(f.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            var s1 = Vector3.Cross(f, s0);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var o0 = (s0 * Mathf.Cos(a0) + s1 * Mathf.Sin(a0)) * r;
                var o1 = (s0 * Mathf.Cos(a1) + s1 * Mathf.Sin(a1)) * r;
                Q(b, m, mat, a + o0, e + o0, e + o1, a + o1, (o0 + o1), tint);
            }
            if (!caps) return;
            for (int i = 0; i < sides; i += 2)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides, a2 = (i + 2) * Mathf.PI * 2f / sides;
                Vector3 O(float t) => (s0 * Mathf.Cos(t) + s1 * Mathf.Sin(t)) * r;
                Q(b, m, mat, e, e + O(a0), e + O(a1), e + O(a2), f, tint);
                Q(b, m, mat, a, a + O(a0), a + O(a1), a + O(a2), -f, tint);
            }
        }

        /// <summary>An upright tapered prism (cones, drums, stacks): radius r0 at y0, r1 at y1, capped on top.</summary>
        public static void Cone(MeshBuilder b, Matrix4x4 m, Material mat, Vector3 c, float r0, float r1, float y0, float y1, int sides = 12, bool cap = true, Color? tint = null)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)); var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Q(b, m, mat, c + d0 * r0 + Vector3.up * y0, c + d0 * r1 + Vector3.up * y1, c + d1 * r1 + Vector3.up * y1, c + d1 * r0 + Vector3.up * y0, d0 + d1, tint);
                if (cap && r1 > 0.001f) Q(b, m, mat, c + Vector3.up * y1, c + d0 * r1 + Vector3.up * y1, c + d1 * r1 + Vector3.up * y1, c + Vector3.up * y1, Vector3.up, tint);
            }
        }

        /// <summary>A profile in the local (z, y) plane extruded across x from -w/2 to w/2: the faces between profile
        /// points (facing away from `inside`) plus the two side walls (filled from the profile to y = 0).</summary>
        public static void Extrude(MeshBuilder b, Matrix4x4 m, CityAtlas.CellInfo cell, Color32 tint, IList<Vector2> zy, float w, Vector2 inside, bool sides = true)
        {
            float x0 = -w * 0.5f, x1 = w * 0.5f;
            for (int i = 0; i + 1 < zy.Count; i++)
            {
                var p = zy[i]; var q = zy[i + 1];
                var mid = (p + q) * 0.5f;
                var seg = q - p;
                var n2 = new Vector2(-seg.y, seg.x);
                if (Vector2.Dot(n2, mid - inside) < 0f) n2 = -n2;
                var n = new Vector3(0f, n2.y, n2.x);
                AQ(b, m, cell, tint, new Vector3(x0, p.y, p.x), new Vector3(x1, p.y, p.x), new Vector3(x1, q.y, q.x), new Vector3(x0, q.y, q.x), n);
                if (!sides) continue;
                // side walls: a strip from the profile segment down to the ground
                AQ(b, m, cell, tint, new Vector3(x0, 0f, p.x), new Vector3(x0, p.y, p.x), new Vector3(x0, q.y, q.x), new Vector3(x0, 0f, q.x), Vector3.left);
                AQ(b, m, cell, tint, new Vector3(x1, 0f, p.x), new Vector3(x1, p.y, p.x), new Vector3(x1, q.y, q.x), new Vector3(x1, 0f, q.x), Vector3.right);
            }
        }

        /// <summary>Bakes a builder into one object (plain colours folded into the shared material).</summary>
        public static GameObject Bake(MeshBuilder b, string name, Transform parent, bool shadows = true)
        {
            b.MergePlain(Mats.PlainCity());
            return b.Bake(name, parent, shadows, true);
        }

        static readonly Color32 ConcreteTint = new Color32(232, 228, 220, 255);
        static readonly Color32 ConcreteDark = new Color32(190, 186, 180, 255);
        static readonly Color32 SkateTint = new Color32(240, 238, 232, 255);

        // MARK: Skate plaza

        /// <summary>A launch ramp along +z (the lip at z = len/2), `w` wide, `h` high: a curved face, sides, a steel
        /// lip plate and the open back framed in.</summary>
        public static void Kicker(MeshBuilder b, Matrix4x4 m, float w, float len, float h)
        {
            var prof = new List<Vector2>();
            int n = 8;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                // concave transition: y = h * t^1.6
                prof.Add(new Vector2(-len * 0.5f + len * t, 0.02f + h * Mathf.Pow(t, 1.6f)));
            }
            prof.Add(new Vector2(len * 0.5f, 0.02f));
            Extrude(b, m, CityAtlas.Sidewalk, SkateTint, prof, w, new Vector2(len * 0.1f, 0f));
            // steel lip plate and a flat bar along the lip
            Box(b, m, Steel, new Vector3(-w * 0.5f, h - 0.005f, len * 0.5f - 0.18f), new Vector3(w * 0.5f, h + 0.012f, len * 0.5f));
            Bar(b, m, Steel, new Vector3(-w * 0.5f, h + 0.02f, len * 0.5f - 0.02f), new Vector3(w * 0.5f, h + 0.02f, len * 0.5f - 0.02f), 0.03f, 8);
            // bottom transition plate
            Box(b, m, Steel, new Vector3(-w * 0.5f, 0.0f, -len * 0.5f - 0.12f), new Vector3(w * 0.5f, 0.03f, -len * 0.5f + 0.05f));
        }

        /// <summary>A funbox along z: banks up at both ends, a flat deck, steel edges on the deck.</summary>
        public static void Funbox(MeshBuilder b, Matrix4x4 m, float w, float len, float h)
        {
            float bank = Mathf.Min(len * 0.3f, h * 2.6f);
            var prof = new List<Vector2>
            {
                new Vector2(-len * 0.5f, 0.02f), new Vector2(-len * 0.5f + bank, h), new Vector2(len * 0.5f - bank, h), new Vector2(len * 0.5f, 0.02f),
            };
            Extrude(b, m, CityAtlas.Sidewalk, SkateTint, prof, w, new Vector2(0f, 0f));
            foreach (float s in new[] { -1f, 1f })
            {
                // steel edging where the banks meet the deck
                float z = s * (len * 0.5f - bank);
                Bar(b, m, Steel, new Vector3(-w * 0.5f, h + 0.01f, z), new Vector3(w * 0.5f, h + 0.01f, z), 0.025f, 6);
                // angle iron along the deck's long edges
                Box(b, m, Steel, new Vector3(s * w * 0.5f - (s > 0 ? 0.05f : 0f), h - 0.05f, -len * 0.5f + bank), new Vector3(s * w * 0.5f + (s < 0 ? 0.05f : 0f), h + 0.008f, len * 0.5f - bank));
            }
        }

        /// <summary>A quarter pipe rising toward +z: a curved transition up to vertical, coping pipe, a deck with a
        /// railing behind it, and the framed back.</summary>
        public static void QuarterPipe(MeshBuilder b, Matrix4x4 m, float w, float len, float h)
        {
            float r = h * 1.15f;                     // transition radius (vert at the top lip)
            float deck = Mathf.Max(0.9f, len - r - 0.2f);
            float z0 = -len * 0.5f, zl = z0 + r;    // the lip's z
            var prof = new List<Vector2>();
            int n = 10;
            for (int i = 0; i <= n; i++)
            {
                float a = i / (float)n * Mathf.Asin(Mathf.Min(1f, h / r));
                prof.Add(new Vector2(z0 + Mathf.Sin(a) * r, 0.02f + (1f - Mathf.Cos(a)) * r));
            }
            float top = prof[prof.Count - 1].y;
            prof.Add(new Vector2(prof[prof.Count - 1].x + 0.01f, top));
            prof.Add(new Vector2(zl + deck, top));
            prof.Add(new Vector2(zl + deck, 0.02f));
            Extrude(b, m, CityAtlas.Sidewalk, SkateTint, prof, w, new Vector2(z0 + r * 0.7f, 0f));
            float zc = prof[n].x;
            // coping: a steel pipe along the lip
            Bar(b, m, Steel, new Vector3(-w * 0.5f, top + 0.02f, zc + 0.03f), new Vector3(w * 0.5f, top + 0.02f, zc + 0.03f), 0.032f, 10);
            // deck railing at the back edge: posts and a top rail
            float zr = zl + deck - 0.08f;
            for (float x = -w * 0.5f + 0.1f; x <= w * 0.5f; x += Mathf.Max(1.2f, w / 8f))
                Bar(b, m, Steel, new Vector3(x, top, zr), new Vector3(x, top + 0.95f, zr), 0.025f, 6);
            Bar(b, m, Steel, new Vector3(-w * 0.5f + 0.1f, top + 0.95f, zr), new Vector3(w * 0.5f - 0.1f, top + 0.95f, zr), 0.03f, 6);
            Bar(b, m, Steel, new Vector3(-w * 0.5f + 0.1f, top + 0.5f, zr), new Vector3(w * 0.5f - 0.1f, top + 0.5f, zr), 0.022f, 6);
            // bottom plate where the curve meets the ground
            Box(b, m, Steel, new Vector3(-w * 0.5f, 0f, z0 - 0.15f), new Vector3(w * 0.5f, 0.03f, z0 + 0.06f));
        }

        /// <summary>A hip: two kickers meeting at a ridge along +z (lip at +z).</summary>
        public static void Hip(MeshBuilder b, Matrix4x4 m, float w, float len, float h)
        {
            float hw = w * 0.5f;
            var t = SkateTint;
            Vector3 ridge0 = new Vector3(0f, 0.02f, -len * 0.5f), ridge1 = new Vector3(0f, h, len * 0.5f);
            // two faces sloping down to the sides from the ridge (each also rises toward the lip)
            AQ(b, m, CityAtlas.Sidewalk, t, ridge0, ridge1, new Vector3(-hw, h * 0.55f, len * 0.5f), new Vector3(-hw, 0.02f, -len * 0.5f), new Vector3(-0.4f, 1f, -0.3f));
            AQ(b, m, CityAtlas.Sidewalk, t, ridge0, ridge1, new Vector3(hw, h * 0.55f, len * 0.5f), new Vector3(hw, 0.02f, -len * 0.5f), new Vector3(0.4f, 1f, -0.3f));
            // the back (lip) wall
            AQ(b, m, CityAtlas.Sidewalk, t, new Vector3(-hw, 0f, len * 0.5f), new Vector3(-hw, h * 0.55f, len * 0.5f), ridge1, new Vector3(0f, 0f, len * 0.5f), Vector3.forward);
            AQ(b, m, CityAtlas.Sidewalk, t, new Vector3(hw, 0f, len * 0.5f), new Vector3(hw, h * 0.55f, len * 0.5f), ridge1, new Vector3(0f, 0f, len * 0.5f), Vector3.forward);
            // side skirts
            AQ(b, m, CityAtlas.Sidewalk, t, new Vector3(-hw, 0f, -len * 0.5f), new Vector3(-hw, 0.02f, -len * 0.5f), new Vector3(-hw, h * 0.55f, len * 0.5f), new Vector3(-hw, 0f, len * 0.5f), Vector3.left);
            AQ(b, m, CityAtlas.Sidewalk, t, new Vector3(hw, 0f, -len * 0.5f), new Vector3(hw, 0.02f, -len * 0.5f), new Vector3(hw, h * 0.55f, len * 0.5f), new Vector3(hw, 0f, len * 0.5f), Vector3.right);
            // steel ridge and lip edges
            Bar(b, m, Steel, ridge1 + Vector3.up * 0.015f, new Vector3(-hw, h * 0.55f + 0.015f, len * 0.5f), 0.022f, 6);
            Bar(b, m, Steel, ridge1 + Vector3.up * 0.015f, new Vector3(hw, h * 0.55f + 0.015f, len * 0.5f), 0.022f, 6);
            Bar(b, m, Steel, ridge0 + Vector3.up * 0.02f, ridge1 + Vector3.up * 0.02f, 0.02f, 6);
        }

        /// <summary>A grind ledge along x: a concrete block with chamfered steel angle on both top edges and a
        /// skate-stopper-free top; `len` long, `depth` deep, `h` high.</summary>
        public static void Ledge(MeshBuilder b, Matrix4x4 m, float len, float depth, float h)
        {
            ABox(b, m, CityAtlas.Block, ConcreteTint, new Vector3(-len * 0.5f, 0f, -depth * 0.5f), new Vector3(len * 0.5f, h - 0.01f, depth * 0.5f));
            foreach (float s in new[] { -1f, 1f })
            {
                float z = s * depth * 0.5f;
                Box(b, m, Steel, new Vector3(-len * 0.5f, h - 0.05f, z - (s > 0 ? 0.008f : 0f)), new Vector3(len * 0.5f, h + 0.004f, z + (s < 0 ? 0.008f : 0f)));
                Box(b, m, Steel, new Vector3(-len * 0.5f, h - 0.01f, z - (s > 0 ? 0.06f : 0f)), new Vector3(len * 0.5f, h + 0.004f, z + (s < 0 ? 0.06f : 0f)));
            }
            // end caps darker (worn)
            AQ(b, m, CityAtlas.Block, ConcreteDark, new Vector3(-len * 0.5f - 0.005f, 0f, -depth * 0.5f), new Vector3(-len * 0.5f - 0.005f, h, -depth * 0.5f), new Vector3(-len * 0.5f - 0.005f, h, depth * 0.5f), new Vector3(-len * 0.5f - 0.005f, 0f, depth * 0.5f), Vector3.left);
            AQ(b, m, CityAtlas.Block, ConcreteDark, new Vector3(len * 0.5f + 0.005f, 0f, -depth * 0.5f), new Vector3(len * 0.5f + 0.005f, h, -depth * 0.5f), new Vector3(len * 0.5f + 0.005f, h, depth * 0.5f), new Vector3(len * 0.5f + 0.005f, 0f, depth * 0.5f), Vector3.right);
        }

        // MARK: Parking garage

        /// <summary>
        /// A three-level open concrete parking garage over a `w` x `d` footprint (local, centred, ground at y = 0, the
        /// street entrance on -z): two decks and a roof deck on perimeter columns (no columns inside, so cars on the
        /// ground floor never drive through one), parapets with a gap band, a ramp slab along the back, a stair core in
        /// a back corner, a strip of lights under every deck (on at night), level signs, a PARK blade and an entrance sign.
        /// </summary>
        public static void Garage(MeshBuilder b, Matrix4x4 m, float w, float d, string name)
        {
            const float Storey = 3.3f, Slab = 0.38f;
            int levels = 3;
            float hw = w * 0.5f, hd = d * 0.5f;
            var c = ConcreteTint;
            for (int l = 1; l <= levels; l++)
            {
                float y = l * Storey;
                // deck slab with a darker underside (soffit)
                ABox(b, m, CityAtlas.Quay, ConcreteDark, new Vector3(-hw, y - Slab, -hd), new Vector3(hw, y, hd), bottom: true);
                // drive lane on the deck: asphalt with lines
                AQ(b, m, CityAtlas.LotAsphalt, new Color32(200, 200, 205, 255), new Vector3(-hw + 0.3f, y + 0.005f, -hd + 0.3f), new Vector3(hw - 0.3f, y + 0.005f, -hd + 0.3f),
                   new Vector3(hw - 0.3f, y + 0.005f, hd - 0.3f), new Vector3(-hw + 0.3f, y + 0.005f, hd - 0.3f), Vector3.up);
                for (float x = -hw + 2.8f; x < hw - 1f; x += 2.6f)
                {
                    Q(b, m, White, new Vector3(x - 0.05f, y + 0.01f, -hd + 0.4f), new Vector3(x + 0.05f, y + 0.01f, -hd + 0.4f), new Vector3(x + 0.05f, y + 0.01f, -hd + 5.2f), new Vector3(x - 0.05f, y + 0.01f, -hd + 5.2f), Vector3.up);
                    Q(b, m, White, new Vector3(x - 0.05f, y + 0.01f, hd - 0.4f), new Vector3(x + 0.05f, y + 0.01f, hd - 0.4f), new Vector3(x + 0.05f, y + 0.01f, hd - 5.2f), new Vector3(x - 0.05f, y + 0.01f, hd - 5.2f), Vector3.up);
                }
                // parapets: a solid upstand with a steel cable rail above it, all round except the ramp gap
                float py = y + 0.85f;
                foreach (var (a, e, n) in new[] {
                    (new Vector3(-hw, y, -hd), new Vector3(hw, y, -hd), Vector3.back), (new Vector3(-hw, y, hd), new Vector3(hw, y, hd), Vector3.forward),
                    (new Vector3(-hw, y, -hd), new Vector3(-hw, y, hd), Vector3.left), (new Vector3(hw, y, -hd), new Vector3(hw, y, hd), Vector3.right) })
                {
                    var inward = -n * 0.22f;
                    ABox(b, m, CityAtlas.Concrete, c, Vector3.Min(a, e + inward) + new Vector3(0f, 0f, 0f), Vector3.Max(a, e + inward) + new Vector3(0f, 0.85f, 0f));
                    Bar(b, m, Steel, a + Vector3.up * 1.12f + inward * 0.5f, e + Vector3.up * 1.12f + inward * 0.5f, 0.018f, 5);
                    // light strip under the deck above this edge (ground level too)
                }
                // level sign on the front parapet
                SignPanel(b, m, Boards, "lvl" + l, new Vector3(-hw + 2.2f, y + 0.45f, -hd - 0.01f), Vector3.back, 0.36f);
            }
            // light strips under each deck: three runs along the length, and the soffit round them washed with
            // their light at night (an emissive that only comes up after dark - no real lights needed)
            for (int l = 1; l <= levels; l++)
            {
                float y = l * Storey - Slab - 0.006f;
                Q(b, m, Soffit, new Vector3(-hw + 0.3f, y, -hd + 0.3f), new Vector3(hw - 0.3f, y, -hd + 0.3f), new Vector3(hw - 0.3f, y, hd - 0.3f), new Vector3(-hw + 0.3f, y, hd - 0.3f), Vector3.down);
                foreach (float z in new[] { -hd * 0.55f, 0f, hd * 0.55f })
                    for (float x = -hw + 1.5f; x < hw - 1.5f; x += 3.2f)
                        Q(b, m, LampCool, new Vector3(x, y - 0.012f, z - 0.09f), new Vector3(x + 1.25f, y - 0.012f, z - 0.09f), new Vector3(x + 1.25f, y - 0.012f, z + 0.09f), new Vector3(x, y - 0.012f, z + 0.09f), Vector3.down);
            }
            // roof lamp posts
            float roof = levels * Storey;
            foreach (var (x, z) in new[] { (-hw + 1f, -hd + 1f), (hw - 1f, hd - 1f), (hw - 1f, -hd + 1f) })
            {
                Bar(b, m, Grey, new Vector3(x, roof, z), new Vector3(x, roof + 4.2f, z), 0.06f, 6);
                Box(b, m, Dark, new Vector3(x - 0.3f, roof + 4.1f, z - 0.15f), new Vector3(x + 0.3f, roof + 4.3f, z + 0.15f));
                Q(b, m, LampWarm, new Vector3(x - 0.26f, roof + 4.09f, z - 0.12f), new Vector3(x + 0.26f, roof + 4.09f, z - 0.12f), new Vector3(x + 0.26f, roof + 4.09f, z + 0.12f), new Vector3(x - 0.26f, roof + 4.09f, z + 0.12f), Vector3.down);
            }
            // perimeter columns (ground to the roof deck)
            float step = Mathf.Max(5f, (w - 1.2f) / Mathf.Max(1, Mathf.Round((w - 1.2f) / 7.5f)));
            for (float x = -hw + 0.3f; x <= hw - 0.29f; x += step)
                foreach (float z in new[] { -hd + 0.3f, hd - 0.3f })
                    ABox(b, m, CityAtlas.Concrete, c, new Vector3(x - 0.3f, 0f, z - 0.3f), new Vector3(x + 0.3f, roof - Slab, z + 0.3f));
            float stepZ = Mathf.Max(5f, (d - 1.2f) / Mathf.Max(1, Mathf.Round((d - 1.2f) / 7.5f)));
            for (float z = -hd + 0.3f + stepZ; z < hd - 0.3f - 1f; z += stepZ)
                foreach (float x in new[] { -hw + 0.3f, hw - 0.3f })
                    ABox(b, m, CityAtlas.Concrete, c, new Vector3(x - 0.3f, 0f, z - 0.3f), new Vector3(x + 0.3f, roof - Slab, z + 0.3f));
            // the ramp: a sloped slab along the back edge from each level to the next (visual), with a kerb
            for (int l = 0; l < levels; l++)
            {
                float y0 = l * Storey, y1 = (l + 1) * Storey - Slab;
                float xa = (l % 2 == 0) ? -hw + 1.5f : hw - 1.5f, xb = (l % 2 == 0) ? hw - 6f : -hw + 6f;
                if (l == 0) continue;                       // the ground floor stays clear for driving in
                var a0 = new Vector3(xa, y0 + 0.02f, hd - 3.6f); var a1 = new Vector3(xb, y1 + Slab + 0.02f, hd - 3.6f);
                AQ(b, m, CityAtlas.LotAsphalt, new Color32(180, 180, 185, 255), a0, a1, a1 + new Vector3(0f, 0f, 3f), a0 + new Vector3(0f, 0f, 3f), Vector3.up);
                AQ(b, m, CityAtlas.Concrete, c, a0 + new Vector3(0f, -0.3f, 0f), a1 + new Vector3(0f, -0.3f, 0f), a1, a0, Vector3.back);
            }
            // stair core in the back-left corner, rising above the roof
            ABox(b, m, CityAtlas.Concrete, new Color32(215, 205, 190, 255), new Vector3(-hw - 2.6f, 0f, hd - 4.2f), new Vector3(-hw + 0.05f, roof + 3f, hd));
            for (int l = 0; l <= levels; l++)
            {
                float y = l * Storey + 0.1f;
                Box(b, m, Teal, new Vector3(-hw - 1.9f, y, hd - 4.21f), new Vector3(-hw - 0.9f, y + 2.1f, hd - 4.19f));       // door
                Q(b, m, LampWarm, new Vector3(-hw - 1.6f, y + 2.3f, hd - 4.22f), new Vector3(-hw - 1.2f, y + 2.3f, hd - 4.22f), new Vector3(-hw - 1.2f, y + 2.45f, hd - 4.22f), new Vector3(-hw - 1.6f, y + 2.45f, hd - 4.22f), Vector3.back);
            }
            // signs: a PARK blade on the corner, an entrance board over the drive-in, EXIT
            SignPanel(b, m, Boards, "park.blade", new Vector3(hw + 0.15f, Storey * 1.6f, -hd + 0.6f), Vector3.right, 0.95f);
            SignPanel(b, m, Boards, "park.blade", new Vector3(hw + 0.15f, Storey * 1.6f, -hd + 0.6f), Vector3.back, 0.95f);
            SignPanel(b, m, Boards, "park", new Vector3(0f, Storey - Slab - 0.55f, -hd - 0.02f), Vector3.back, 0.9f);
            SignPanel(b, m, Boards, "exit", new Vector3(hw - 2.2f, Storey - Slab - 0.45f, -hd - 0.02f), Vector3.back, 0.4f);
            // a height bar over the drive-in (yellow), hung from the first deck
            float bw = Mathf.Min(3.4f, hw - 0.8f);
            Bar(b, m, Yellow, new Vector3(-bw, 2.35f, -hd - 0.4f), new Vector3(bw, 2.35f, -hd - 0.4f), 0.07f, 8);
            foreach (float x in new[] { -bw + 0.2f, bw - 0.2f }) Bar(b, m, Dark, new Vector3(x, 2.35f, -hd - 0.4f), new Vector3(x, Storey - Slab, -hd - 0.4f), 0.015f, 5);
        }

        /// <summary>A board from `Boards` as a flat panel (both sides when `twoSided`), `h` metres tall.</summary>
        public static void SignPanel(MeshBuilder b, Matrix4x4 m, TextBoards boards, string key, Vector3 centre, Vector3 facing, float h, bool twoSided = false)
        {
            var r = boards.Uv(key);
            float w = h * boards.Aspect(key);
            var n = facing.normalized;
            var right = Vector3.Cross(Vector3.up, n).normalized * (w * 0.5f);
            var up = Vector3.up * (h * 0.5f);
            Vector3 A = m.MultiplyPoint3x4(centre - right - up), B = m.MultiplyPoint3x4(centre - right + up), C = m.MultiplyPoint3x4(centre + right + up), D = m.MultiplyPoint3x4(centre + right - up);
            var nn = m.MultiplyVector(n);
            // Panel UVs: left edge xMin; make sure the text reads left-to-right from the front.
            if (Vector3.Dot(Vector3.Cross(B - A, C - A), nn) < 0f)
            {
                b.Quad(Signs, D, C, B, A, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin));
            }
            else b.Quad(Signs, A, B, C, D, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin));
            // backing plate behind the face
            var rim = Vector3.Cross(Vector3.up, n).normalized * 0.03f;
            Box(b, m, Dark, centre - right - rim - up * 1.06f - n * 0.045f, centre + right + rim + up * 1.06f - n * 0.006f);
        }

        // MARK: Bus shelter

        /// <summary>A bus shelter on the kerb (local: road toward -x, the kerb line at x = 0, the bus driving +z): steel
        /// frame, glass back and end panels, a roof with a fascia, a slatted bench, a lit ad panel at one end and a
        /// route flag at the kerb with the line, routes and stop name.</summary>
        public static void Shelter(MeshBuilder b, Matrix4x4 m, string stop)
        {
            float x0 = 0.9f, x1 = 2.25f, z0 = -1.7f, z1 = 1.7f, top = 2.45f;
            // posts
            foreach (var (x, z) in new[] { (x1, z0), (x1, z1), (x0, z0), (x0, z1) })
                Box(b, m, Steel, new Vector3(x - 0.04f, 0f, z - 0.04f), new Vector3(x + 0.04f, top, z + 0.04f));
            // roof: a thin slab overhanging toward the road, fascia band in the line colour
            Box(b, m, Grey, new Vector3(x0 - 0.45f, top, z0 - 0.15f), new Vector3(x1 + 0.1f, top + 0.08f, z1 + 0.15f), bottom: true);
            Box(b, m, Teal, new Vector3(x0 - 0.47f, top - 0.12f, z0 - 0.17f), new Vector3(x0 - 0.4f, top + 0.1f, z1 + 0.17f));
            // glass: the back wall and one end, framed
            Q(b, m, Glass, new Vector3(x1 - 0.01f, 0.25f, z0 + 0.05f), new Vector3(x1 - 0.01f, top - 0.1f, z0 + 0.05f), new Vector3(x1 - 0.01f, top - 0.1f, z1 - 0.05f), new Vector3(x1 - 0.01f, 0.25f, z1 - 0.05f), Vector3.left);
            Q(b, m, Glass, new Vector3(x1 - 0.01f, 0.25f, z0 + 0.05f), new Vector3(x1 - 0.01f, top - 0.1f, z0 + 0.05f), new Vector3(x1 - 0.01f, top - 0.1f, z1 - 0.05f), new Vector3(x1 - 0.01f, 0.25f, z1 - 0.05f), Vector3.right);
            Q(b, m, Glass, new Vector3(x0 + 0.05f, 0.25f, z1 - 0.01f), new Vector3(x0 + 0.05f, top - 0.1f, z1 - 0.01f), new Vector3(x1 - 0.05f, top - 0.1f, z1 - 0.01f), new Vector3(x1 - 0.05f, 0.25f, z1 - 0.01f), Vector3.back);
            Q(b, m, Glass, new Vector3(x0 + 0.05f, 0.25f, z1 - 0.01f), new Vector3(x0 + 0.05f, top - 0.1f, z1 - 0.01f), new Vector3(x1 - 0.05f, top - 0.1f, z1 - 0.01f), new Vector3(x1 - 0.05f, 0.25f, z1 - 0.01f), Vector3.forward);
            Box(b, m, Steel, new Vector3(x1 - 0.03f, 0.22f, z0), new Vector3(x1 + 0.01f, 0.27f, z1));
            Box(b, m, Steel, new Vector3(x1 - 0.03f, 1.15f, z0), new Vector3(x1 + 0.01f, 1.19f, z1));
            // bench: steel legs and four wooden slats
            foreach (float z in new[] { z0 + 0.4f, 0f, z1 - 0.9f }) Box(b, m, Dark, new Vector3(x1 - 0.5f, 0f, z - 0.03f), new Vector3(x1 - 0.1f, 0.44f, z + 0.03f));
            for (int i = 0; i < 4; i++)
            {
                float x = x1 - 0.5f + i * 0.1f;
                Box(b, m, Wood, new Vector3(x, 0.44f, z0 + 0.25f), new Vector3(x + 0.085f, 0.475f, z1 - 0.75f));
            }
            // a lit ad panel standing at the downstream end (both faces)
            Box(b, m, Dark, new Vector3(x0 + 0.05f, 0.1f, z1 + 0.12f), new Vector3(x1 - 0.05f, 2.25f, z1 + 0.28f));
            SignPanel(b, m, Boards, "ad.shelter", new Vector3((x0 + x1) * 0.5f, 1.2f, z1 + 0.29f), Vector3.forward, 1.9f);
            // route flag on a pole at the kerb
            Bar(b, m, Steel, new Vector3(0.35f, 0f, z0 - 0.6f), new Vector3(0.35f, 2.9f, z0 - 0.6f), 0.035f, 8, caps: true);
            string key = Boards.Has("stop." + stop) ? "stop." + stop : "bus.generic";
            if (key == "bus.generic") key = StopNames.Count > 0 ? "stop." + StopNames[0] : "park";
            SignPanel(b, m, Boards, key, new Vector3(0.35f, 2.55f, z0 - 0.6f - 0.05f), Vector3.back, 0.55f);
            SignPanel(b, m, Boards, key, new Vector3(0.35f, 2.55f, z0 - 0.6f + 0.05f), Vector3.forward, 0.55f);
            // a lamp under the roof
            Q(b, m, LampCool, new Vector3(x0 + 0.3f, top - 0.005f, z0 + 0.3f), new Vector3(x1 - 0.3f, top - 0.005f, z0 + 0.3f), new Vector3(x1 - 0.3f, top - 0.005f, z1 - 0.3f), new Vector3(x0 + 0.3f, top - 0.005f, z1 - 0.3f), Vector3.down);
        }

        // MARK: Spray booth

        /// <summary>The Low Tide Body &amp; Paint spray booth over a `w` (x) by `d` (z) bay, open at both ends of z (drive
        /// through): insulated panel walls on the long sides, a roof with intake filter boxes and an exhaust stack, light
        /// panels along the wall tops inside, the sign over the front, drums and a cart.</summary>
        public static void SprayBooth(MeshBuilder b, Matrix4x4 m, float w, float d)
        {
            float hw = Mathf.Min(w * 0.5f, 3.4f), hd = Mathf.Min(d * 0.5f, 5.5f), h = 4.0f;
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * hw;
                // wall: panels with seams
                Box(b, m, Panel, new Vector3(x - 0.08f, 0f, -hd), new Vector3(x + 0.08f, h, hd));
                for (float z = -hd + 1.2f; z < hd; z += 1.2f)
                    Box(b, m, Grey, new Vector3(x - 0.1f * s - 0.012f, 0.05f, z - 0.015f), new Vector3(x - 0.1f * s + 0.012f, h - 0.05f, z + 0.015f));
                // inside: lit panels along the top of the wall, angled down
                Q(b, m, LampCool, new Vector3(x - s * 0.1f, h - 0.9f, -hd + 0.5f), new Vector3(x - s * 0.1f, h - 0.3f, -hd + 0.5f), new Vector3(x - s * 0.1f, h - 0.3f, hd - 0.5f), new Vector3(x - s * 0.1f, h - 0.9f, hd - 0.5f), new Vector3(-s, 0f, 0f));
                // base kick plate
                Box(b, m, Dark, new Vector3(x - 0.1f, 0f, -hd), new Vector3(x + 0.1f, 0.3f, hd));
            }
            // roof slab and filter plenum boxes
            Box(b, m, Panel, new Vector3(-hw - 0.15f, h, -hd - 0.2f), new Vector3(hw + 0.15f, h + 0.25f, hd + 0.2f), bottom: true);
            for (int i = 0; i < 3; i++)
            {
                float z = -hd + 1.4f + i * (2f * hd - 2.8f) / 2f;
                Box(b, m, Grey, new Vector3(-hw + 0.5f, h + 0.25f, z - 0.8f), new Vector3(hw - 0.5f, h + 1.0f, z + 0.8f));
                Box(b, m, Dark, new Vector3(-hw + 0.6f, h + 0.4f, z - 0.81f), new Vector3(hw - 0.6f, h + 0.85f, z - 0.8f));
            }
            // ceiling filter grid inside (white) and the exhaust stack
            Q(b, m, White, new Vector3(-hw + 0.1f, h - 0.01f, -hd), new Vector3(hw - 0.1f, h - 0.01f, -hd), new Vector3(hw - 0.1f, h - 0.01f, hd), new Vector3(-hw + 0.1f, h - 0.01f, hd), Vector3.down);
            Cone(b, m, Steel, new Vector3(hw - 1.0f, 0f, hd - 1.0f), 0.32f, 0.32f, h + 0.25f, h + 2.6f, 10);
            Cone(b, m, Steel, new Vector3(hw - 1.0f, 0f, hd - 1.0f), 0.42f, 0.36f, h + 2.6f, h + 2.8f, 10);
            // front fascia with the sign, and the booth warning board
            Box(b, m, Teal, new Vector3(-hw - 0.15f, h - 0.5f, -hd - 0.25f), new Vector3(hw + 0.15f, h + 0.25f, -hd - 0.15f));
            SignPanel(b, m, Boards, "lowtide", new Vector3(0f, h + 0.85f, -hd - 0.2f), Vector3.back, 1.15f);
            SignPanel(b, m, Boards, "booth", new Vector3(-hw + 0.7f, 2.0f, -hd + 0.02f), Vector3.back, 0.35f);
            // roll-up door housings at both ends
            foreach (float s in new[] { -1f, 1f })
                Box(b, m, Grey, new Vector3(-hw, h - 0.45f, s * hd - 0.18f), new Vector3(hw, h - 0.05f, s * hd + 0.18f), bottom: true);
            // paint drums and a cart outside the wall
            for (int i = 0; i < 3; i++)
                Cone(b, m, i == 1 ? Orange : Teal, new Vector3(hw + 0.55f, 0f, -hd + 0.7f + i * 0.65f), 0.29f, 0.29f, 0f, 0.88f, 12);
            Box(b, m, Orange, new Vector3(hw + 0.3f, 0.6f, hd - 2.2f), new Vector3(hw + 1.0f, 0.9f, hd - 1.2f));
            foreach (var (x, z) in new[] { (hw + 0.35f, hd - 2.15f), (hw + 0.95f, hd - 2.15f), (hw + 0.35f, hd - 1.25f), (hw + 0.95f, hd - 1.25f) })
                Box(b, m, Dark, new Vector3(x - 0.02f, 0f, z - 0.02f), new Vector3(x + 0.02f, 0.6f, z + 0.02f));
        }

        // MARK: Roadblock

        /// <summary>A police sawhorse barricade along x (2.4 m), striped boards on both faces, an amber flasher on
        /// top, plus `cones` traffic cones in front of it (toward -z).</summary>
        public static void Barricade(MeshBuilder b, Matrix4x4 m, int cones)
        {
            float hw = 1.2f;
            foreach (float y in new[] { 0.72f, 0.98f })
            {
                // stripe boards: a white core, the striped faces
                Box(b, m, White, new Vector3(-hw, y - 0.1f, -0.02f), new Vector3(hw, y + 0.1f, 0.02f));
                StripeFace(b, m, new Vector3(-hw, y - 0.1f, -0.025f), new Vector3(hw, y + 0.1f, -0.025f), Vector3.back);
                StripeFace(b, m, new Vector3(-hw, y - 0.1f, 0.025f), new Vector3(hw, y + 0.1f, 0.025f), Vector3.forward);
            }
            foreach (float x in new[] { -hw + 0.18f, hw - 0.18f })
            {
                // A-frame legs and a spreader
                Bar(b, m, White, new Vector3(x, 0f, -0.35f), new Vector3(x, 1.08f, -0.03f), 0.03f, 6);
                Bar(b, m, White, new Vector3(x, 0f, 0.35f), new Vector3(x, 1.08f, 0.03f), 0.03f, 6);
                Bar(b, m, Grey, new Vector3(x, 0.3f, -0.26f), new Vector3(x, 0.3f, 0.26f), 0.015f, 5);
                Box(b, m, Rubber, new Vector3(x - 0.06f, 0f, -0.4f), new Vector3(x + 0.06f, 0.04f, -0.3f));
                Box(b, m, Rubber, new Vector3(x - 0.06f, 0f, 0.3f), new Vector3(x + 0.06f, 0.04f, 0.4f));
            }
            // flasher
            Box(b, m, Dark, new Vector3(-hw + 0.1f, 1.08f, -0.04f), new Vector3(-hw + 0.26f, 1.12f, 0.04f));
            Cone(b, m, Amber, new Vector3(-hw + 0.18f, 0f, 0f), 0.06f, 0.055f, 1.12f, 1.24f, 10);
            for (int i = 0; i < cones; i++)
                TrafficCone(b, m, new Vector3(-hw + 0.3f + i * (2f * hw - 0.6f) / Mathf.Max(1, cones - 1), 0f, -1.1f - (i % 2) * 0.15f));
        }

        static void StripeFace(MeshBuilder b, Matrix4x4 m, Vector3 lo, Vector3 hi, Vector3 n)
        {
            Vector3 A = m.MultiplyPoint3x4(new Vector3(lo.x, lo.y, lo.z)), B = m.MultiplyPoint3x4(new Vector3(lo.x, hi.y, lo.z));
            Vector3 C = m.MultiplyPoint3x4(new Vector3(hi.x, hi.y, lo.z)), D = m.MultiplyPoint3x4(new Vector3(hi.x, lo.y, lo.z));
            float len = (hi.x - lo.x) / 0.8f;
            var nn = m.MultiplyVector(n);
            if (Vector3.Dot(Vector3.Cross(B - A, C - A), nn) < 0f)
                b.Quad(Stripes, D, C, B, A, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(len, 1f), new Vector2(len, 0f));
            else b.Quad(Stripes, A, B, C, D, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(len, 1f), new Vector2(len, 0f));
        }

        /// <summary>A 70 cm traffic cone: a square black base, an orange cone with two white reflective bands.</summary>
        public static void TrafficCone(MeshBuilder b, Matrix4x4 m, Vector3 at)
        {
            Box(b, m, Rubber, at + new Vector3(-0.19f, 0f, -0.19f), at + new Vector3(0.19f, 0.035f, 0.19f));
            float r0 = 0.15f, r1 = 0.025f, y0 = 0.035f, y1 = 0.72f;
            float R(float y) => Mathf.Lerp(r0, r1, (y - y0) / (y1 - y0));
            Cone(b, m, Orange, at, R(y0), R(0.3f), y0, 0.3f, 12, false);
            Cone(b, m, White, at, R(0.3f) + 0.002f, R(0.4f) + 0.002f, 0.3f, 0.4f, 12, false);
            Cone(b, m, Orange, at, R(0.4f), R(0.47f), 0.4f, 0.47f, 12, false);
            Cone(b, m, White, at, R(0.47f) + 0.002f, R(0.54f) + 0.002f, 0.47f, 0.54f, 12, false);
            Cone(b, m, Orange, at, R(0.54f), r1, 0.54f, y1, 12, true);
        }

        // MARK: Tow hook

        /// <summary>A tow hook hanging from a swivel block (local: the cable comes in from +y, the hook below).</summary>
        public static void Hook(MeshBuilder b, Matrix4x4 m)
        {
            var steel = Steel;
            // swivel block and shackle
            Box(b, m, Orange, new Vector3(-0.06f, 0.0f, -0.045f), new Vector3(0.06f, 0.16f, 0.045f));
            Bar(b, m, steel, new Vector3(0f, 0.16f, 0f), new Vector3(0f, 0.24f, 0f), 0.018f, 8);
            Bar(b, m, steel, new Vector3(0f, -0.06f, 0f), new Vector3(0f, 0f, 0f), 0.022f, 8);
            // the J: a shank down, then an arc round and up to a point, with a safety latch
            // an arc under the shank, opening toward +z
            var pts = new List<Vector3>();
            pts.Add(new Vector3(0f, -0.06f, 0f));
            pts.Add(new Vector3(0f, -0.18f, 0f));
            for (int i = 0; i <= 9; i++)
            {
                float a = Mathf.PI * (i / 9f);
                pts.Add(new Vector3(0f, -0.18f - Mathf.Sin(a) * 0.07f, 0.07f - Mathf.Cos(a) * 0.07f));
            }
            pts.Add(new Vector3(0f, -0.12f, 0.15f));
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                float r = Mathf.Lerp(0.024f, 0.012f, i / (float)(pts.Count - 1));
                Bar(b, m, steel, pts[i], pts[i + 1], r, 8);
            }
            Bar(b, m, Orange, new Vector3(0f, -0.1f, 0.005f), new Vector3(0f, -0.125f, 0.14f), 0.006f, 4);
        }
    }
}
