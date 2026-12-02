using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10: Port Aurora's three garages sit on open ground in the city (the state's have whole workshops built
    /// into their chunks by StateChunkBuilder): here each gets a drive-in canopy - two posts, a roof, a lit name board
    /// in the shop's colour and a strip light over the bay. Built once (three small meshes, shared materials).
    /// </summary>
    public static class GarageSiteProps
    {
        public static Color KindColour(AnchorKind k) => k == AnchorKind.RepairShop ? new Color(1f, 0.62f, 0.2f) : k == AnchorKind.TuneShop ? new Color(0.25f, 0.95f, 0.95f) : new Color(1f, 0.3f, 0.75f);

        public static Transform Build(Transform world, List<GarageSpot> spots)
        {
            var root = new GameObject("Garage10 canopies").transform;
            root.SetParent(world, false);
            var d = District.PortAurora;
            foreach (var s in spots)
            {
                if (!s.IsWorkshop || s.Region != "Port Aurora") continue;
                // Face the nearest road.
                var c = d.Coord(s.Bay);
                Vec2 toRoad = new Vec2(1, 0);
                double best = double.MaxValue;
                for (int dr = -4; dr <= 4; dr++)
                    for (int dc = -4; dc <= 4; dc++)
                    {
                        var t = new TileCoord(c.Col + dc, c.Row + dr);
                        if (!d.Tile(t).IsRoad()) continue;
                        var v = d.Center(t) - s.Bay;
                        double len = v.Length;
                        if (len > 1 && len < best) { best = len; toRoad = v * (1 / len); }
                    }
                var at = Units.ToWorld(s.Bay);
                at.y = WorldGround.Height(at);
                var fwd = new Vector3((float)toRoad.X, 0, (float)toRoad.Y).normalized;   // out toward the road
                Canopy(root, s, at, Quaternion.LookRotation(-fwd, Vector3.up));
            }
            return root;
        }

        static void Canopy(Transform root, GarageSpot s, Vector3 at, Quaternion rot)
        {
            var go = new GameObject("Canopy " + s.Name);
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(at, rot);
            var steel = Mats.Lit("g10.steel", new Color(0.22f, 0.23f, 0.26f), 0.5f, 0.6f);
            var roof = Mats.Lit("g10.roof", new Color(0.12f, 0.12f, 0.14f), 0.35f);
            var col = KindColour(s.Kind);
            var glow = Mats.Glow("g10.strip." + s.Kind, col, col * 2.2f, 0.6f);
            const float W = 3.6f, H = 4.4f, D = 3.2f;
            // Local +z points into the bay (away from the road).
            Part(go.transform, "PostL", new Vector3(-W, H * 0.5f, -D), new Vector3(0.22f, H, 0.22f), steel);
            Part(go.transform, "PostR", new Vector3(W, H * 0.5f, -D), new Vector3(0.22f, H, 0.22f), steel);
            Part(go.transform, "PostBL", new Vector3(-W, H * 0.5f, D), new Vector3(0.22f, H, 0.22f), steel);
            Part(go.transform, "PostBR", new Vector3(W, H * 0.5f, D), new Vector3(0.22f, H, 0.22f), steel);
            Part(go.transform, "Roof", new Vector3(0, H + 0.12f, 0), new Vector3(W * 2 + 0.6f, 0.24f, D * 2 + 0.6f), roof);
            Part(go.transform, "Strip", new Vector3(0, H - 0.04f, 0), new Vector3(W * 1.6f, 0.06f, 0.18f), glow);
            Part(go.transform, "Edge", new Vector3(0, H + 0.12f, -D - 0.32f), new Vector3(W * 2 + 0.6f, 0.28f, 0.05f), glow);
            // The name board on the roof's road edge.
            var board = Part(go.transform, "Board", new Vector3(0, H + 0.95f, -D - 0.2f), new Vector3(W * 1.9f, 1.2f, 0.12f), BoardMat(s.Name, col));
            board.transform.localRotation = Quaternion.Euler(0, 180f, 0);
            // A light over the bay at night.
            var lg = new GameObject("Bay light");
            lg.transform.SetParent(go.transform, false);
            lg.transform.localPosition = new Vector3(0, H - 0.3f, 0);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.range = 9f; l.intensity = 1.6f; l.color = Color.Lerp(Color.white, col, 0.35f); l.shadows = LightShadows.None;
        }

        static GameObject Part(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            var col = g.GetComponent<Collider>();
            if (Application.isPlaying) Object.Destroy(col); else Object.DestroyImmediate(col);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }

        static readonly Dictionary<string, Material> boards = new Dictionary<string, Material>();

        /// <summary>A lit board with the shop's name in the 5×7 sign font (cached by name).</summary>
        public static Material BoardMat(string name, Color col)
        {
            if (boards.TryGetValue(name, out var m)) return m;
            string text = name.ToUpperInvariant();
            int len = 0;
            foreach (var ch in text) len += SignAtlas.Glyph(ch) == null ? 4 : 6;
            int cell = 3, W = Mathf.Max(64, len * cell + 16), H = 7 * cell + 14;
            var albedo = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "g10.board", wrapMode = TextureWrapMode.Clamp };
            var emis = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "g10.board.e", wrapMode = TextureWrapMode.Clamp };
            var a = new Color32[W * H]; var e = new Color32[W * H];
            var bg = new Color32(16, 14, 22, 255); var ink = (Color32)col;
            for (int i = 0; i < a.Length; i++) { a[i] = bg; e[i] = new Color32(0, 0, 0, 255); }
            int x0 = (W - len * cell) / 2, yTop = H - 7;
            foreach (var ch in text)
            {
                var g = SignAtlas.Glyph(ch);
                if (g == null) { x0 += 4 * cell; continue; }
                for (int r = 0; r < 7; r++)
                    for (int c = 0; c < 5; c++)
                        if (g[r][c] == '#')
                            for (int dy = 0; dy < cell; dy++)
                                for (int dx = 0; dx < cell; dx++)
                                {
                                    int x = x0 + c * cell + dx, y = yTop - r * cell - dy;
                                    if (x >= 0 && x < W && y >= 0 && y < H) { a[y * W + x] = ink; e[y * W + x] = ink; }
                                }
                x0 += 6 * cell;
            }
            albedo.SetPixels32(a); albedo.Apply(false, true);
            emis.SetPixels32(e); emis.Apply(false, true);
            m = Mats.Mapped("g10.board." + name, albedo, emis, new Color(2.4f, 2.4f, 2.4f), 0.3f);
            boards[name] = m;
            return m;
        }
    }
}
