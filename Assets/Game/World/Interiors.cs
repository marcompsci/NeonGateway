using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>What can be built (see Interiors.Build).</summary>
    public enum InteriorKind { Home, ClothingStore, BarberShop }

    /// <summary>
    /// An interior that was built: its root, where the player appears and leaves, and named interaction points.
    /// Positions are world space at the moment of building (they follow the root if it is moved: use Point()).
    /// </summary>
    public sealed class InteriorInfo
    {
        public InteriorKind Kind;
        /// <summary>The room's root object (under the parent given to Build): move it, hide it or destroy it.</summary>
        public GameObject Root;
        public Transform Transform => Root != null ? Root.transform : null;
        /// <summary>Just inside the door, facing into the room (feet on the floor).</summary>
        public Vector3 Spawn;
        public float SpawnYaw;
        /// <summary>The door: walking here (within ~0.8 m) means leaving.</summary>
        public Vector3 Exit;
        /// <summary>Interaction points by name: where to stand (on the floor) to use the thing. Every kind has "exit".
        /// Home: "wardrobe", "mirror", "bed", "tv", "sofa", "kitchen", "fridge", "counter". Clothing store: "rack",
        /// "rack2" (also "wardrobe": the try-on rail), "rack3", "shelf", "mirror", "changing", "counter". Barber shop: "chair" (= "chair1"), "chair2",
        /// "chair3", "mirror", "counter", "waiting", "sink".</summary>
        public readonly Dictionary<string, Vector3> Points = new Dictionary<string, Vector3>();
        /// <summary>The yaw (degrees, Unity) to face the thing from its point.</summary>
        public readonly Dictionary<string, float> Facing = new Dictionary<string, float>();
        /// <summary>Seat positions (hips) for "sofa", "bed" and the barber chairs, where a HumanView can Sit.</summary>
        public readonly Dictionary<string, Vector3> Seats = new Dictionary<string, Vector3>();
        /// <summary>The room's inside (world bounds): keep the camera within it.</summary>
        public Bounds Bounds;
        public int DrawCalls;

        /// <summary>A point by name, following the root if it moved since it was built (world). False if unknown.</summary>
        public bool Point(string name, out Vector3 world)
        {
            world = default;
            if (Root == null || !localPoints.TryGetValue(name, out var l)) return false;
            world = Root.transform.TransformPoint(l);
            return true;
        }

        internal readonly Dictionary<string, Vector3> localPoints = new Dictionary<string, Vector3>();
    }

    /// <summary>
    /// Round 6: cheap enterable-looking interiors for the gameplay side - a home (living room with sofa, rug, coffee
    /// table and TV, a bed area, a wardrobe with a mirror, a kitchen corner) and two shops (a clothing store with
    /// racks, shelves, mannequins, a mirror, a changing booth and a counter; a barber shop with three chairs, a mirror
    /// wall, a striped pole, a sink and a waiting bench). Each is one baked mesh (about 6-8 draw calls) plus two point
    /// lights, closed on every side so the sun stays out, with windows that glow like daylight (brighter at night as
    /// lamps). Build places the room's door at the parent's origin, the room extending along the parent's +z.
    ///
    ///     var info = Interiors.Build(InteriorKind.Home, someParent);
    ///     player.Teleport(info.Spawn, info.SpawnYaw);
    ///     if (info.Point("wardrobe", out var p) && Vector3.Distance(player, p) < 1f) ... open the wardrobe
    ///
    /// Everything is generated (no third-party assets); signs use the built-in pixel font with invented names.
    /// </summary>
    public static class Interiors
    {
        /// <summary>Room sizes (inside, metres): width (x) and depth (z), ceiling height.</summary>
        public static Vector3 Size(InteriorKind k) => k == InteriorKind.Home ? new Vector3(8f, 2.8f, 6.5f) : k == InteriorKind.ClothingStore ? new Vector3(8f, 3.2f, 6f) : new Vector3(6.5f, 3f, 5.5f);

        public static InteriorInfo Build(InteriorKind kind, Transform parent)
        {
            var root = new GameObject("Interior " + kind).transform;
            root.SetParent(parent, false);
            var info = new InteriorInfo { Kind = kind, Root = root.gameObject };
            var b = new MeshBuilder();
            var size = Size(kind);
            float W = size.x, H = size.y, D = size.z;
            // local: x from -W/2..W/2, z from 0 (door wall) to D
            var m = Matrix4x4.identity;
            Shell(b, m, kind, W, H, D);
            switch (kind)
            {
                case InteriorKind.Home: Home(b, m, info, W, H, D); break;
                case InteriorKind.ClothingStore: Clothing(b, m, info, W, H, D); break;
                default: Barber(b, m, info, W, H, D); break;
            }
            b.MergePlain(Mats.PlainCity());
            var go = b.Bake("Room", root, true, true);
            info.DrawCalls = go.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
            // Lights: a warm key over the middle and a fill near the back (additional lights, no shadows).
            Light(root, new Vector3(0f, H - 0.75f, D * 0.45f), kind == InteriorKind.BarberShop ? new Color(1f, 0.97f, 0.92f) : new Color(1f, 0.88f, 0.72f), 2.2f, Mathf.Max(W, D) * 0.95f);
            Light(root, new Vector3(-W * 0.25f, H - 0.8f, D * 0.85f), new Color(0.95f, 0.9f, 0.85f), 1.2f, Mathf.Max(W, D) * 0.7f);
            // door: spawn just inside, exit at the door
            Add(info, "exit", new Vector3(0f, 0f, 0.35f), 180f);
            info.Spawn = root.TransformPoint(new Vector3(0f, 0f, 0.9f));
            info.SpawnYaw = root.eulerAngles.y;
            info.Exit = root.TransformPoint(new Vector3(0f, 0f, 0.3f));
            var bc = root.TransformPoint(new Vector3(0f, H * 0.5f, D * 0.5f));
            info.Bounds = new Bounds(bc, new Vector3(W - 0.2f, H - 0.1f, D - 0.2f));
            return info;
        }

        static void Light(Transform root, Vector3 at, Color c, float intensity, float range)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(root, false);
            go.transform.localPosition = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        static void Add(InteriorInfo info, string name, Vector3 local, float yawLocal, Vector3? seat = null)
        {
            info.localPoints[name] = local;
            var t = info.Root.transform;
            info.Points[name] = t.TransformPoint(local);
            info.Facing[name] = t.eulerAngles.y + yawLocal;
            if (seat is Vector3 s) info.Seats[name] = t.TransformPoint(s);
        }

        // MARK: Materials and helpers

        // (smoothness kept at 0.6 or less: plain colours then fold into one shared material - fewer draw calls)
        static Material P(string key, Color c, float smooth = 0.35f) => Mats.Lit("i." + key, c, Mathf.Min(smooth, 0.6f));
        static Material Mirror => Mats.Lit("i.mirror", new Color(0.62f, 0.66f, 0.7f), 0.8f, 0.45f);    // soft reflections: reads as a mirror, not a window
        static Material Chrome => PropKit.Steel;
        static Material Window => PropKit.Glow("i.window", new Color(0.85f, 0.92f, 1f), new Color(1.6f, 1.75f, 1.9f), new Color(0.35f, 0.4f, 0.55f));
        static Material Screen => Mats.Glow("i.screen", new Color(0.02f, 0.03f, 0.04f), new Color(0.05f, 0.25f, 0.45f), 0.95f);
        static Material Bulb => Mats.Glow("i.bulb", new Color(1f, 0.95f, 0.85f), new Color(3f, 2.7f, 2.2f), 0.6f);

        static void Box(MeshBuilder b, Matrix4x4 m, Material mat, float x0, float y0, float z0, float x1, float y1, float z1) =>
            PropKit.Box(b, m, mat, new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));

        /// <summary>Floor, walls (inside faces), skirting, ceiling with light panels, windows, the door.</summary>
        static void Shell(MeshBuilder b, Matrix4x4 m, InteriorKind kind, float W, float H, float D)
        {
            float hw = W * 0.5f;
            // floor
            if (kind == InteriorKind.BarberShop)
            {
                // black and white checks
                var black = P("tile.black", new Color(0.06f, 0.06f, 0.07f), 0.7f);
                var white = P("tile.white", new Color(0.86f, 0.86f, 0.84f), 0.6f);
                const float T = 0.5f;
                for (float x = -hw; x < hw - 0.01f; x += T)
                    for (float z = 0f; z < D - 0.01f; z += T)
                    {
                        bool dark = (Mathf.RoundToInt((x + hw) / T) + Mathf.RoundToInt(z / T)) % 2 == 0;
                        PropKit.Q(b, m, dark ? black : white, new Vector3(x, 0f, z), new Vector3(Mathf.Min(x + T, hw), 0f, z), new Vector3(Mathf.Min(x + T, hw), 0f, Mathf.Min(z + T, D)), new Vector3(x, 0f, Mathf.Min(z + T, D)), Vector3.up);
                    }
            }
            else
            {
                var cell = kind == InteriorKind.Home ? CityAtlas.Planks : CityAtlas.Pavers;
                var tint = kind == InteriorKind.Home ? new Color32(205, 160, 120, 255) : new Color32(235, 232, 226, 255);
                PropKit.AQ(b, m, cell, tint, new Vector3(-hw, 0f, 0f), new Vector3(hw, 0f, 0f), new Vector3(hw, 0f, D), new Vector3(-hw, 0f, D), Vector3.up);
            }
            // walls
            var wall = kind == InteriorKind.Home ? P("wall.home", new Color(0.86f, 0.82f, 0.74f), 0.2f)
                     : kind == InteriorKind.ClothingStore ? P("wall.store", new Color(0.93f, 0.92f, 0.9f), 0.2f)
                     : P("wall.barber", new Color(0.32f, 0.45f, 0.42f), 0.25f);
            var skirt = P("skirt", new Color(0.95f, 0.95f, 0.93f), 0.4f);
            PropKit.Q(b, m, wall, new Vector3(-hw, 0f, D), new Vector3(hw, 0f, D), new Vector3(hw, H, D), new Vector3(-hw, H, D), Vector3.back);
            PropKit.Q(b, m, wall, new Vector3(-hw, 0f, 0f), new Vector3(-hw, 0f, D), new Vector3(-hw, H, D), new Vector3(-hw, H, 0f), Vector3.right);
            PropKit.Q(b, m, wall, new Vector3(hw, 0f, 0f), new Vector3(hw, 0f, D), new Vector3(hw, H, D), new Vector3(hw, H, 0f), Vector3.left);
            // the door wall: two pieces and a lintel round a 1.0 x 2.1 m door
            PropKit.Q(b, m, wall, new Vector3(-hw, 0f, 0f), new Vector3(-0.55f, 0f, 0f), new Vector3(-0.55f, H, 0f), new Vector3(-hw, H, 0f), Vector3.forward);
            PropKit.Q(b, m, wall, new Vector3(0.55f, 0f, 0f), new Vector3(hw, 0f, 0f), new Vector3(hw, H, 0f), new Vector3(0.55f, H, 0f), Vector3.forward);
            PropKit.Q(b, m, wall, new Vector3(-0.55f, 2.15f, 0f), new Vector3(0.55f, 2.15f, 0f), new Vector3(0.55f, H, 0f), new Vector3(-0.55f, H, 0f), Vector3.forward);
            // the door itself (shut, panelled) and its frame
            var doorMat = kind == InteriorKind.Home ? P("door.home", new Color(0.42f, 0.26f, 0.15f), 0.4f) : P("door.shop", new Color(0.12f, 0.13f, 0.14f), 0.5f);
            Box(b, m, doorMat, -0.5f, 0f, -0.06f, 0.5f, 2.1f, -0.01f);
            Box(b, m, skirt, -0.6f, 0f, -0.02f, -0.5f, 2.2f, 0.03f);
            Box(b, m, skirt, 0.5f, 0f, -0.02f, 0.6f, 2.2f, 0.03f);
            Box(b, m, skirt, -0.6f, 2.1f, -0.02f, 0.6f, 2.2f, 0.03f);
            Box(b, m, Chrome, 0.32f, 0.98f, 0.0f, 0.42f, 1.02f, 0.05f);
            if (kind != InteriorKind.Home)
            {
                // shop door: a glass panel showing the street light
                PropKit.Q(b, m, Window, new Vector3(-0.38f, 0.9f, -0.005f), new Vector3(0.38f, 0.9f, -0.005f), new Vector3(0.38f, 1.95f, -0.005f), new Vector3(-0.38f, 1.95f, -0.005f), Vector3.forward);
            }
            // skirting boards
            Box(b, m, skirt, -hw, 0f, D - 0.02f, hw, 0.1f, D);
            Box(b, m, skirt, -hw, 0f, 0f, -hw + 0.02f, 0.1f, D);
            Box(b, m, skirt, hw - 0.02f, 0f, 0f, hw, 0.1f, D);
            // ceiling (cast shadows from above) with light panels
            var ceil = P("ceiling", new Color(0.95f, 0.95f, 0.94f), 0.1f);
            PropKit.Q(b, m, ceil, new Vector3(-hw, H, 0f), new Vector3(hw, H, 0f), new Vector3(hw, H, D), new Vector3(-hw, H, D), Vector3.down);
            PropKit.Q(b, m, ceil, new Vector3(-hw, H + 0.01f, 0f), new Vector3(hw, H + 0.01f, 0f), new Vector3(hw, H + 0.01f, D), new Vector3(-hw, H + 0.01f, D), Vector3.up);
            // outside of the walls (so the room reads as a box from outside and blocks the sun)
            var shellOut = P("outside", new Color(0.3f, 0.3f, 0.32f), 0.1f);
            PropKit.Q(b, m, shellOut, new Vector3(-hw, 0f, D + 0.01f), new Vector3(hw, 0f, D + 0.01f), new Vector3(hw, H, D + 0.01f), new Vector3(-hw, H, D + 0.01f), Vector3.forward);
            PropKit.Q(b, m, shellOut, new Vector3(-hw - 0.01f, 0f, 0f), new Vector3(-hw - 0.01f, 0f, D), new Vector3(-hw - 0.01f, H, D), new Vector3(-hw - 0.01f, H, 0f), Vector3.left);
            PropKit.Q(b, m, shellOut, new Vector3(hw + 0.01f, 0f, 0f), new Vector3(hw + 0.01f, 0f, D), new Vector3(hw + 0.01f, H, D), new Vector3(hw + 0.01f, H, 0f), Vector3.right);
            PropKit.Q(b, m, shellOut, new Vector3(-hw, 0f, -0.07f), new Vector3(hw, 0f, -0.07f), new Vector3(hw, H, -0.07f), new Vector3(-hw, H, -0.07f), Vector3.back);
            int panels = Mathf.Max(2, Mathf.RoundToInt(D / 2.2f));
            for (int i = 0; i < panels; i++)
            {
                float z = D * (i + 0.5f) / panels;
                float pw = kind == InteriorKind.Home ? 0.22f : 0.55f;
                PropKit.Q(b, m, Bulb, new Vector3(-pw, H - 0.01f, z - 0.25f), new Vector3(pw, H - 0.01f, z - 0.25f), new Vector3(pw, H - 0.01f, z + 0.25f), new Vector3(-pw, H - 0.01f, z + 0.25f), Vector3.down);
            }
            // windows on the side walls: framed glowing panes (daylight)
            foreach (float s in new[] { -1f, 1f })
            {
                if (kind == InteriorKind.BarberShop && s < 0f) continue;        // the mirror wall
                float x = s * (hw - 0.005f);
                float z0 = D * 0.3f, z1 = D * 0.3f + 1.4f;
                if (kind == InteriorKind.Home && s > 0f) { z0 = D * 0.55f; z1 = z0 + 1.2f; }
                PropKit.Q(b, m, Window, new Vector3(x, 1.0f, z0), new Vector3(x, 2.1f, z0), new Vector3(x, 2.1f, z1), new Vector3(x, 1.0f, z1), new Vector3(-s, 0f, 0f));
                float fx = s * (hw - 0.04f);
                Box(b, m, skirt, fx - 0.03f, 0.95f, z0 - 0.06f, fx + 0.03f, 2.15f, z0);
                Box(b, m, skirt, fx - 0.03f, 0.95f, z1, fx + 0.03f, 2.15f, z1 + 0.06f);
                Box(b, m, skirt, fx - 0.05f, 0.95f, z0, fx + 0.05f, 1.0f, z1);
                Box(b, m, skirt, fx - 0.03f, 2.1f, z0, fx + 0.03f, 2.15f, z1);
                Box(b, m, skirt, fx - 0.03f, 1.53f, z0, fx + 0.03f, 1.57f, z1);
            }
        }

        // MARK: Home

        static void Home(MeshBuilder b, Matrix4x4 m, InteriorInfo info, float W, float H, float D)
        {
            float hw = W * 0.5f;
            // --- living area (front left): rug, sofa facing the TV on the left wall
            var rug = P("rug", new Color(0.55f, 0.18f, 0.16f), 0.1f);
            var rugEdge = P("rug.edge", new Color(0.85f, 0.75f, 0.55f), 0.1f);
            PropKit.Q(b, m, rugEdge, new Vector3(-hw + 1.2f, 0.004f, 0.9f), new Vector3(-hw + 3.6f, 0.004f, 0.9f), new Vector3(-hw + 3.6f, 0.004f, 2.9f), new Vector3(-hw + 1.2f, 0.004f, 2.9f), Vector3.up);
            PropKit.Q(b, m, rug, new Vector3(-hw + 1.3f, 0.008f, 1.0f), new Vector3(-hw + 3.5f, 0.008f, 1.0f), new Vector3(-hw + 3.5f, 0.008f, 2.8f), new Vector3(-hw + 1.3f, 0.008f, 2.8f), Vector3.up);
            // sofa along x = -hw+3.9 facing -x (toward the TV wall)
            var fabric = P("sofa", new Color(0.22f, 0.32f, 0.42f), 0.15f);
            var cushion = P("cushion", new Color(0.26f, 0.37f, 0.48f), 0.15f);
            var wood = P("wood", new Color(0.36f, 0.22f, 0.12f), 0.35f);
            float sx = -hw + 3.9f;
            Box(b, m, fabric, sx, 0.08f, 0.8f, sx + 0.9f, 0.42f, 3.0f);                    // base
            Box(b, m, fabric, sx + 0.65f, 0.42f, 0.8f, sx + 0.9f, 0.85f, 3.0f);            // back
            Box(b, m, fabric, sx, 0.42f, 0.8f, sx + 0.9f, 0.62f, 0.98f);                   // arms
            Box(b, m, fabric, sx, 0.42f, 2.82f, sx + 0.9f, 0.62f, 3.0f);
            for (int i = 0; i < 3; i++)
            {
                float z = 0.99f + i * 0.61f;
                Box(b, m, cushion, sx + 0.02f, 0.42f, z, sx + 0.66f, 0.54f, z + 0.59f);      // seat cushions
                Box(b, m, cushion, sx + 0.52f, 0.54f, z + 0.03f, sx + 0.66f, 0.82f, z + 0.56f); // back cushions
            }
            foreach (float z in new[] { 0.85f, 2.9f }) foreach (float x in new[] { sx + 0.05f, sx + 0.8f }) Box(b, m, wood, x, 0f, z, x + 0.06f, 0.08f, z + 0.06f);
            Add(info, "sofa", new Vector3(sx - 0.25f, 0f, 1.9f), 90f, new Vector3(sx + 0.35f, 0.45f, 1.9f));
            // coffee table
            Box(b, m, wood, sx - 1.25f, 0.38f, 1.4f, sx - 0.45f, 0.43f, 2.4f);
            foreach (float z in new[] { 1.45f, 2.3f }) foreach (float x in new[] { sx - 1.2f, sx - 0.55f }) Box(b, m, wood, x, 0f, z, x + 0.05f, 0.38f, z + 0.05f);
            Box(b, m, P("book", new Color(0.8f, 0.3f, 0.2f)), sx - 1.0f, 0.43f, 1.6f, sx - 0.75f, 0.47f, 1.95f);
            // TV on a low cabinet against the left wall
            float tx = -hw;
            Box(b, m, wood, tx + 0.02f, 0f, 1.1f, tx + 0.47f, 0.5f, 2.7f);
            foreach (float z in new[] { 1.5f, 2.3f }) Box(b, m, Chrome, tx + 0.47f, 0.24f, z - 0.08f, tx + 0.48f, 0.27f, z + 0.08f);
            var black = P("tv", new Color(0.02f, 0.02f, 0.025f), 0.7f);
            Box(b, m, black, tx + 0.15f, 0.5f, 1.85f, tx + 0.3f, 0.55f, 1.95f);
            Box(b, m, black, tx + 0.2f, 0.55f, 1.88f, tx + 0.24f, 0.75f, 1.92f);
            Box(b, m, black, tx + 0.2f, 0.75f, 1.2f, tx + 0.26f, 1.5f, 2.6f);
            PropKit.Q(b, m, Screen, new Vector3(tx + 0.265f, 0.78f, 1.24f), new Vector3(tx + 0.265f, 1.47f, 1.24f), new Vector3(tx + 0.265f, 1.47f, 2.56f), new Vector3(tx + 0.265f, 0.78f, 2.56f), Vector3.right);
            Add(info, "tv", new Vector3(tx + 1.2f, 0f, 1.9f), -90f);
            // a floor lamp and a plant
            PropKit.Cone(b, m, Chrome, new Vector3(sx + 0.45f, 0f, 3.35f), 0.15f, 0.15f, 0f, 0.03f, 10);
            PropKit.Bar(b, m, Chrome, new Vector3(sx + 0.45f, 0f, 3.35f), new Vector3(sx + 0.45f, 1.45f, 3.35f), 0.015f, 6);
            PropKit.Cone(b, m, P("shade", new Color(0.95f, 0.9f, 0.78f), 0.1f), new Vector3(sx + 0.45f, 0f, 3.35f), 0.2f, 0.13f, 1.35f, 1.65f, 12);
            PropKit.Cone(b, m, P("pot", new Color(0.7f, 0.42f, 0.28f)), new Vector3(-hw + 0.4f, 0f, 0.5f), 0.18f, 0.22f, 0f, 0.42f, 10);
            b.Blob(P("leaves", new Color(0.18f, 0.4f, 0.16f), 0.2f), new Vector3(-hw + 0.4f, 0.85f, 0.5f), new Vector3(0.38f, 0.5f, 0.38f));

            // --- bed area (back left)
            var frame = P("bed.frame", new Color(0.3f, 0.2f, 0.13f), 0.4f);
            var sheet = P("bed.sheet", new Color(0.93f, 0.93f, 0.9f), 0.15f);
            var blanket = P("bed.blanket", new Color(0.62f, 0.48f, 0.3f), 0.1f);
            float bx0 = -hw + 0.05f, bx1 = -hw + 2.05f, bz0 = D - 2.15f, bz1 = D - 0.05f;
            Box(b, m, frame, bx0, 0f, bz0, bx1, 0.32f, bz1);
            Box(b, m, frame, bx0, 0f, bz1 - 0.08f, bx1, 1.05f, bz1);                      // headboard
            Box(b, m, sheet, bx0 + 0.05f, 0.32f, bz0 + 0.05f, bx1 - 0.05f, 0.52f, bz1 - 0.1f);
            Box(b, m, blanket, bx0 + 0.02f, 0.5f, bz0 + 0.02f, bx1 - 0.02f, 0.56f, bz1 - 0.7f);
            Box(b, m, blanket, bx0 + 0.0f, 0.2f, bz0 + 0.0f, bx1 - 0.0f, 0.56f, bz0 + 0.03f);
            foreach (float x in new[] { bx0 + 0.15f, bx0 + 1.05f }) Box(b, m, sheet, x, 0.52f, bz1 - 0.6f, x + 0.8f, 0.66f, bz1 - 0.15f);  // pillows
            // bedside table and lamp
            Box(b, m, wood, bx1 + 0.08f, 0f, bz1 - 0.5f, bx1 + 0.55f, 0.5f, bz1 - 0.05f);
            PropKit.Cone(b, m, P("shade2", new Color(0.9f, 0.85f, 0.7f), 0.1f), new Vector3(bx1 + 0.31f, 0.5f, bz1 - 0.28f), 0.11f, 0.08f, 0.15f, 0.35f, 10);
            Add(info, "bed", new Vector3(bx1 + 0.4f, 0f, bz0 + 0.9f), -90f, new Vector3(bx1 - 0.5f, 0.55f, bz0 + 0.9f));

            // --- wardrobe (back wall, middle) with a full-length mirror on its door
            float wx0 = -hw + 2.9f, wx1 = wx0 + 1.6f, wz1 = D - 0.02f, wz0 = wz1 - 0.6f;
            var wardrobe = P("wardrobe", new Color(0.82f, 0.78f, 0.7f), 0.35f);
            Box(b, m, wardrobe, wx0, 0f, wz0, wx1, 2.1f, wz1);
            Box(b, m, wood, wx0 - 0.02f, 2.08f, wz0 - 0.02f, wx1 + 0.02f, 2.14f, wz1);
            Box(b, m, wood, (wx0 + wx1) * 0.5f - 0.005f, 0.1f, wz0 - 0.01f, (wx0 + wx1) * 0.5f + 0.005f, 2.05f, wz0);
            foreach (float x in new[] { (wx0 + wx1) * 0.5f - 0.08f, (wx0 + wx1) * 0.5f + 0.06f }) Box(b, m, Chrome, x, 0.95f, wz0 - 0.04f, x + 0.02f, 1.25f, wz0 - 0.01f);
            PropKit.Q(b, m, Mirror, new Vector3(wx0 + 0.1f, 0.25f, wz0 - 0.012f), new Vector3((wx0 + wx1) * 0.5f - 0.15f, 0.25f, wz0 - 0.012f), new Vector3((wx0 + wx1) * 0.5f - 0.15f, 1.95f, wz0 - 0.012f), new Vector3(wx0 + 0.1f, 1.95f, wz0 - 0.012f), Vector3.back);
            Add(info, "wardrobe", new Vector3((wx0 + wx1) * 0.5f + 0.3f, 0f, wz0 - 0.75f), 0f);
            Add(info, "mirror", new Vector3((wx0 + wx1) * 0.5f - 0.4f, 0f, wz0 - 1.0f), 0f);

            // --- kitchen corner (right side): L counters with cabinets, sink, hob, fridge, upper cabinets
            var cab = P("cabinet", new Color(0.92f, 0.92f, 0.9f), 0.45f);
            var top = P("worktop", new Color(0.18f, 0.18f, 0.2f), 0.7f);
            float kx = hw - 0.62f;
            Box(b, m, cab, kx, 0.1f, D - 3.4f, hw - 0.02f, 0.88f, D - 0.62f);              // along the right wall
            Box(b, m, top, kx - 0.03f, 0.88f, D - 3.43f, hw, 0.92f, D - 0.6f);
            Box(b, m, cab, hw - 2.6f, 0.1f, D - 0.62f, hw - 0.02f, 0.88f, D - 0.02f);       // along the back wall
            Box(b, m, top, hw - 2.63f, 0.88f, D - 0.65f, hw, 0.92f, D);
            Box(b, m, P("kick", new Color(0.2f, 0.2f, 0.2f)), kx + 0.05f, 0f, D - 3.4f, hw - 0.02f, 0.1f, D - 0.62f);
            for (float z = D - 3.4f + 0.6f; z < D - 0.7f; z += 0.6f) Box(b, m, top, kx - 0.005f, 0.12f, z - 0.004f, kx, 0.86f, z + 0.004f);   // door seams
            for (float z = D - 3.4f + 0.3f; z < D - 0.7f; z += 0.6f) Box(b, m, Chrome, kx - 0.03f, 0.7f, z - 0.08f, kx - 0.005f, 0.72f, z + 0.08f);   // handles
            // sink (a steel tray set in the worktop) and tap
            Box(b, m, Chrome, kx + 0.05f, 0.86f, D - 2.6f, hw - 0.1f, 0.925f, D - 2.0f);
            Box(b, m, P("sinkhole", new Color(0.12f, 0.12f, 0.13f), 0.8f), kx + 0.1f, 0.925f, D - 2.55f, hw - 0.15f, 0.93f, D - 2.05f);
            PropKit.Bar(b, m, Chrome, new Vector3(hw - 0.12f, 0.92f, D - 2.3f), new Vector3(hw - 0.12f, 1.2f, D - 2.3f), 0.015f, 6);
            PropKit.Bar(b, m, Chrome, new Vector3(hw - 0.12f, 1.2f, D - 2.3f), new Vector3(hw - 0.3f, 1.15f, D - 2.3f), 0.013f, 6);
            // hob on the back counter
            Box(b, m, P("hob", new Color(0.03f, 0.03f, 0.035f), 0.85f), hw - 1.6f, 0.92f, D - 0.58f, hw - 1.0f, 0.93f, D - 0.06f);
            // fridge at the front end of the right-hand run
            Box(b, m, cab, kx - 0.05f, 0f, D - 4.15f, hw - 0.02f, 1.95f, D - 3.45f);
            Box(b, m, top, kx - 0.06f, 1.25f, D - 4.15f, kx - 0.05f, 1.27f, D - 3.45f);
            Box(b, m, Chrome, kx - 0.09f, 1.35f, D - 3.6f, kx - 0.06f, 1.75f, D - 3.57f);
            Box(b, m, Chrome, kx - 0.09f, 0.6f, D - 3.6f, kx - 0.06f, 1.15f, D - 3.57f);
            // upper cabinets
            Box(b, m, cab, hw - 0.35f, 1.45f, D - 3.4f, hw - 0.02f, 2.15f, D - 0.4f);
            Box(b, m, cab, hw - 2.6f, 1.45f, D - 0.35f, hw - 0.4f, 2.15f, D - 0.02f);
            Add(info, "kitchen", new Vector3(kx - 0.6f, 0f, D - 2.3f), 90f);
            Add(info, "counter", new Vector3(hw - 1.3f, 0f, D - 1.3f), 0f);
            Add(info, "fridge", new Vector3(kx - 0.75f, 0f, D - 3.8f), 90f);
            // a small dining table and two stools by the kitchen
            Box(b, m, wood, 0.6f, 0.72f, D - 3.0f, 1.5f, 0.76f, D - 2.2f);
            PropKit.Bar(b, m, Chrome, new Vector3(1.05f, 0f, D - 2.6f), new Vector3(1.05f, 0.72f, D - 2.6f), 0.03f, 8);
            foreach (float z in new[] { D - 3.3f, D - 1.9f })
            {
                PropKit.Cone(b, m, wood, new Vector3(1.05f, 0f, z), 0.17f, 0.17f, 0.45f, 0.5f, 10);
                PropKit.Bar(b, m, Chrome, new Vector3(1.05f, 0f, z), new Vector3(1.05f, 0.45f, z), 0.02f, 6);
            }
            // a framed picture over the sofa and a shelf
            Box(b, m, wood, -hw + 0.01f, 1.4f, 3.3f, -hw + 0.04f, 1.95f, 4.1f);
            Box(b, m, P("art", new Color(0.95f, 0.6f, 0.25f), 0.3f), -hw + 0.04f, 1.45f, 3.35f, -hw + 0.045f, 1.9f, 4.05f);
        }

        // MARK: Clothing store

        static void Clothing(MeshBuilder b, Matrix4x4 m, InteriorInfo info, float W, float H, float D)
        {
            float hw = W * 0.5f;
            var cols = new[] { new Color(0.85f, 0.2f, 0.2f), new Color(0.15f, 0.3f, 0.6f), new Color(0.95f, 0.95f, 0.92f), new Color(0.1f, 0.1f, 0.12f),
                               new Color(0.35f, 0.55f, 0.3f), new Color(0.9f, 0.75f, 0.3f), new Color(0.55f, 0.35f, 0.55f), new Color(0.6f, 0.45f, 0.3f) };
            Material Cloth(int i) => P("cloth" + (i % cols.Length), cols[i % cols.Length], 0.15f);
            // three rolling racks across the floor, each with hanging garments
            for (int r = 0; r < 3; r++)
            {
                float x0 = -hw + 1.1f + r * 2.1f, x1 = x0 + 1.5f, z = 2.4f + (r % 2) * 0.8f;
                foreach (float x in new[] { x0, x1 })
                {
                    PropKit.Bar(b, m, Chrome, new Vector3(x, 0.05f, z), new Vector3(x, 1.55f, z), 0.016f, 6);
                    PropKit.Bar(b, m, Chrome, new Vector3(x, 0.05f, z - 0.3f), new Vector3(x, 0.05f, z + 0.3f), 0.018f, 6);
                }
                PropKit.Bar(b, m, Chrome, new Vector3(x0, 1.55f, z), new Vector3(x1, 1.55f, z), 0.014f, 6);
                for (int k = 0; k < 9; k++)
                {
                    float x = x0 + 0.12f + k * (x1 - x0 - 0.24f) / 8f;
                    var c = Cloth(r * 3 + k / 3);
                    // a hanger hook and the garment (a thin shirt shape: shoulders and body)
                    PropKit.Bar(b, m, Chrome, new Vector3(x, 1.55f, z), new Vector3(x, 1.5f, z), 0.004f, 4);
                    Box(b, m, c, x - 0.012f, 0.82f, z - 0.24f, x + 0.012f, 1.48f, z + 0.24f);
                    Box(b, m, c, x - 0.011f, 1.25f, z - 0.3f, x + 0.011f, 1.47f, z + 0.3f);
                }
                Add(info, r == 0 ? "rack" : "rack" + (r + 1), new Vector3((x0 + x1) * 0.5f, 0f, z - 0.75f), 0f);
                if (r == 1) Add(info, "wardrobe", new Vector3((x0 + x1) * 0.5f, 0f, z - 0.75f), 0f);     // the try-on rail
            }
            // wall shelves with folded stacks (left wall)
            var shelf = P("shelf", new Color(0.88f, 0.85f, 0.8f), 0.35f);
            for (int s = 0; s < 4; s++)
            {
                float y = 0.5f + s * 0.45f;
                Box(b, m, shelf, -hw + 0.02f, y, 1.4f, -hw + 0.42f, y + 0.03f, D - 0.6f);
                for (float z = 1.5f; z < D - 0.9f; z += 0.42f)
                {
                    int k = Mathf.RoundToInt(z * 7f + s * 3f);
                    for (int f = 0; f < 3; f++) Box(b, m, Cloth(k + f), -hw + 0.08f, y + 0.03f + f * 0.07f, z, -hw + 0.38f, y + 0.09f + f * 0.07f, z + 0.32f);
                }
            }
            Box(b, m, shelf, -hw + 0.02f, 0f, 1.4f, -hw + 0.42f, 0.5f, D - 0.6f);
            Add(info, "shelf", new Vector3(-hw + 1.1f, 0f, D * 0.5f), -90f);
            // mannequins by the door: a stand, a torso in a garment
            foreach (var (x, i) in new[] { (-hw + 0.9f, 0), (hw - 0.9f, 4) })
            {
                PropKit.Cone(b, m, P("dark", new Color(0.1f, 0.1f, 0.1f), 0.6f), new Vector3(x, 0f, 0.8f), 0.2f, 0.2f, 0f, 0.03f, 12);
                PropKit.Bar(b, m, Chrome, new Vector3(x, 0.03f, 0.8f), new Vector3(x, 1.0f, 0.8f), 0.012f, 6);
                PropKit.Cone(b, m, Cloth(i), new Vector3(x, 0f, 0.8f), 0.13f, 0.17f, 1.0f, 1.42f, 12);
                PropKit.Cone(b, m, Cloth(i), new Vector3(x, 0f, 0.8f), 0.17f, 0.06f, 1.42f, 1.5f, 12);
                b.Blob(P("mannequin", new Color(0.92f, 0.9f, 0.86f), 0.5f), new Vector3(x, 1.62f, 0.8f), new Vector3(0.09f, 0.12f, 0.1f));
            }
            // mirror (right wall) and the changing booth with a curtain (back right)
            PropKit.Q(b, m, Mirror, new Vector3(hw - 0.02f, 0.15f, 2.2f), new Vector3(hw - 0.02f, 2.1f, 2.2f), new Vector3(hw - 0.02f, 2.1f, 3.1f), new Vector3(hw - 0.02f, 0.15f, 3.1f), Vector3.left);
            Box(b, m, P("mirror.frame", new Color(0.75f, 0.6f, 0.3f), 0.6f), hw - 0.03f, 0.1f, 2.15f, hw - 0.01f, 2.15f, 3.15f);
            Add(info, "mirror", new Vector3(hw - 1.1f, 0f, 2.65f), 90f);
            float cz0 = D - 1.4f;
            var booth = P("booth", new Color(0.3f, 0.3f, 0.33f), 0.3f);
            Box(b, m, booth, hw - 1.5f, 0f, cz0, hw - 1.45f, 2.2f, D);
            var curtain = P("curtain", new Color(0.55f, 0.12f, 0.2f), 0.1f);
            for (int i = 0; i < 6; i++)
            {
                float x = hw - 1.45f + i * 0.24f;
                Box(b, m, curtain, x, 0.12f, cz0 - 0.03f - (i % 2) * 0.04f, x + 0.24f, 2.1f, cz0 - (i % 2) * 0.04f);
            }
            PropKit.Bar(b, m, Chrome, new Vector3(hw - 1.45f, 2.12f, cz0 - 0.03f), new Vector3(hw, 2.12f, cz0 - 0.03f), 0.012f, 6);
            Add(info, "changing", new Vector3(hw - 0.75f, 0f, cz0 - 0.6f), 0f);
            // counter with a register (front right)
            var counter = P("counter", new Color(0.18f, 0.16f, 0.15f), 0.5f);
            Box(b, m, counter, hw - 2.6f, 0f, 0.9f, hw - 0.9f, 1.0f, 1.5f);
            Box(b, m, P("countertop", new Color(0.9f, 0.88f, 0.85f), 0.7f), hw - 2.65f, 1.0f, 0.85f, hw - 0.85f, 1.04f, 1.55f);
            Box(b, m, P("register", new Color(0.08f, 0.08f, 0.09f), 0.6f), hw - 1.5f, 1.04f, 1.1f, hw - 1.1f, 1.12f, 1.4f);
            Box(b, m, P("register", new Color(0.08f, 0.08f, 0.09f), 0.6f), hw - 1.35f, 1.12f, 1.3f, hw - 1.2f, 1.35f, 1.33f);
            PropKit.Q(b, m, Screen, new Vector3(hw - 1.48f, 1.2f, 1.295f), new Vector3(hw - 1.12f, 1.2f, 1.295f), new Vector3(hw - 1.12f, 1.4f, 1.295f), new Vector3(hw - 1.48f, 1.4f, 1.295f), Vector3.back);
            Add(info, "counter", new Vector3(hw - 1.75f, 0f, 0.45f), 0f);
            // a store sign on the back wall
            PropKit.SignPanel(b, m, PropKit.Boards, "store", new Vector3(-0.6f, H - 0.55f, D - 0.03f), Vector3.back, 0.5f);
        }

        // MARK: Barber shop

        static void Barber(MeshBuilder b, Matrix4x4 m, InteriorInfo info, float W, float H, float D)
        {
            float hw = W * 0.5f;
            // the mirror wall (left): one long mirror over a counter shelf with products, a lamp strip above
            PropKit.Q(b, m, Mirror, new Vector3(-hw + 0.02f, 1.0f, 1.0f), new Vector3(-hw + 0.02f, 2.2f, 1.0f), new Vector3(-hw + 0.02f, 2.2f, D - 0.8f), new Vector3(-hw + 0.02f, 1.0f, D - 0.8f), Vector3.right);
            var frame = P("barber.frame", new Color(0.12f, 0.1f, 0.09f), 0.5f);
            Box(b, m, frame, -hw + 0.01f, 0.97f, 0.95f, -hw + 0.04f, 2.25f, 1.0f);
            Box(b, m, frame, -hw + 0.01f, 0.97f, D - 0.8f, -hw + 0.04f, 2.25f, D - 0.75f);
            Box(b, m, frame, -hw + 0.01f, 2.2f, 0.95f, -hw + 0.05f, 2.25f, D - 0.75f);
            var counter = P("barber.counter", new Color(0.4f, 0.26f, 0.16f), 0.5f);
            Box(b, m, counter, -hw + 0.02f, 0f, 1.0f, -hw + 0.5f, 0.9f, D - 0.8f);
            Box(b, m, P("barber.top", new Color(0.9f, 0.9f, 0.88f), 0.75f), -hw + 0.02f, 0.9f, 0.98f, -hw + 0.55f, 0.94f, D - 0.78f);
            PropKit.Q(b, m, Bulb, new Vector3(-hw + 0.06f, 2.32f, 1.0f), new Vector3(-hw + 0.06f, 2.4f, 1.0f), new Vector3(-hw + 0.06f, 2.4f, D - 0.8f), new Vector3(-hw + 0.06f, 2.32f, D - 0.8f), Vector3.right);
            var bottles = new[] { new Color(0.2f, 0.5f, 0.7f), new Color(0.8f, 0.6f, 0.2f), new Color(0.15f, 0.6f, 0.35f), new Color(0.9f, 0.9f, 0.9f) };
            for (int i = 0; i < 12; i++)
            {
                float z = 1.15f + i * (D - 2.1f) / 11f;
                PropKit.Cone(b, m, P("bottle" + (i % 4), bottles[i % 4], 0.8f), new Vector3(-hw + 0.25f, 0f, z), 0.03f, 0.03f, 0.94f, 1.1f + (i % 3) * 0.03f, 8);
            }
            // three barber chairs facing the mirror (yaw -90: looking toward -x)
            var leather = P("barber.leather", new Color(0.45f, 0.08f, 0.08f), 0.65f);
            for (int i = 0; i < 3; i++)
            {
                float z = 1.6f + i * (D - 2.6f) / 2f;
                float cx = -hw + 1.35f;
                PropKit.Cone(b, m, Chrome, new Vector3(cx, 0f, z), 0.3f, 0.3f, 0f, 0.04f, 14);      // base
                PropKit.Cone(b, m, Chrome, new Vector3(cx, 0f, z), 0.07f, 0.07f, 0.04f, 0.42f, 10);   // column
                Box(b, m, leather, cx - 0.26f, 0.42f, z - 0.26f, cx + 0.26f, 0.56f, z + 0.26f);       // seat
                Box(b, m, leather, cx + 0.2f, 0.56f, z - 0.25f, cx + 0.32f, 1.2f, z + 0.25f);          // back
                Box(b, m, leather, cx + 0.24f, 1.22f, z - 0.12f, cx + 0.34f, 1.42f, z + 0.12f);        // headrest
                foreach (float s in new[] { -1f, 1f })
                {
                    Box(b, m, Chrome, cx - 0.24f, 0.56f, z + s * 0.3f - 0.03f, cx + 0.2f, 0.6f, z + s * 0.3f + 0.03f);   // armrests
                    Box(b, m, leather, cx - 0.24f, 0.6f, z + s * 0.3f - 0.04f, cx + 0.18f, 0.66f, z + s * 0.3f + 0.04f);
                    PropKit.Bar(b, m, Chrome, new Vector3(cx - 0.2f, 0.42f, z + s * 0.28f), new Vector3(cx - 0.2f, 0.58f, z + s * 0.3f), 0.012f, 5);
                }
                Box(b, m, Chrome, cx - 0.55f, 0.18f, z - 0.2f, cx - 0.3f, 0.21f, z + 0.2f);            // footrest
                PropKit.Bar(b, m, Chrome, new Vector3(cx - 0.26f, 0.42f, z), new Vector3(cx - 0.45f, 0.21f, z), 0.015f, 6);
                string name = i == 0 ? "chair" : "chair" + (i + 1);
                Add(info, name, new Vector3(cx + 0.7f, 0f, z), -90f, new Vector3(cx, 0.6f, z));
                if (i == 0) Add(info, "chair1", new Vector3(cx + 0.7f, 0f, z), -90f, new Vector3(cx, 0.6f, z));
            }
            Add(info, "mirror", new Vector3(-hw + 0.9f, 0f, D * 0.5f), -90f);
            // a wash basin at the back
            Box(b, m, counter, -hw + 0.6f, 0f, D - 0.6f, -hw + 1.6f, 0.85f, D - 0.02f);
            Box(b, m, P("basin", new Color(0.95f, 0.95f, 0.95f), 0.85f), -hw + 0.75f, 0.85f, D - 0.5f, -hw + 1.45f, 0.95f, D - 0.1f);
            PropKit.Bar(b, m, Chrome, new Vector3(-hw + 1.1f, 0.95f, D - 0.1f), new Vector3(-hw + 1.1f, 1.2f, D - 0.1f), 0.014f, 6);
            Add(info, "sink", new Vector3(-hw + 1.1f, 0f, D - 1.1f), 0f);
            // waiting bench along the right wall, a magazine table, a coat stand
            var bench = P("bench", new Color(0.2f, 0.18f, 0.16f), 0.5f);
            Box(b, m, bench, hw - 0.55f, 0.42f, 1.2f, hw - 0.05f, 0.5f, 3.6f);
            Box(b, m, bench, hw - 0.12f, 0.5f, 1.2f, hw - 0.05f, 0.95f, 3.6f);
            foreach (float z in new[] { 1.3f, 3.45f }) Box(b, m, Chrome, hw - 0.5f, 0f, z, hw - 0.45f, 0.42f, z + 0.05f);
            Add(info, "waiting", new Vector3(hw - 1.0f, 0f, 2.4f), 90f, new Vector3(hw - 0.3f, 0.5f, 2.4f));
            Box(b, m, counter, hw - 0.75f, 0.4f, 3.75f, hw - 0.25f, 0.44f, 4.25f);
            PropKit.Bar(b, m, Chrome, new Vector3(hw - 0.5f, 0f, 4.0f), new Vector3(hw - 0.5f, 0.4f, 4.0f), 0.02f, 6);
            // the striped pole by the door (geometry stripes: red, white and blue bands spiralling)
            Pole(b, m, new Vector3(hw - 0.35f, 0.9f, 0.35f), 0.07f, 1.0f);
            // reception counter by the door
            Box(b, m, counter, 0.9f, 0f, 0.6f, 2.1f, 1.0f, 1.1f);
            Box(b, m, P("barber.top", new Color(0.9f, 0.9f, 0.88f), 0.75f), 0.85f, 1.0f, 0.55f, 2.15f, 1.04f, 1.15f);
            Add(info, "counter", new Vector3(1.5f, 0f, 1.6f), 180f);
            PropKit.SignPanel(b, m, PropKit.Boards, "barber", new Vector3(1.4f, H - 0.5f, D - 0.03f), Vector3.back, 0.55f);
        }

        /// <summary>A barber's pole: a cylinder of spiral red/white/blue bands with chrome caps, `len` tall from `at`.</summary>
        static void Pole(MeshBuilder b, Matrix4x4 m, Vector3 at, float r, float len)
        {
            var red = P("pole.red", new Color(0.85f, 0.08f, 0.08f), 0.8f);
            var white = P("pole.white", new Color(0.95f, 0.95f, 0.95f), 0.8f);
            var blue = P("pole.blue", new Color(0.1f, 0.2f, 0.7f), 0.8f);
            const int Sides = 16, Rows = 24;
            for (int j = 0; j < Rows; j++)
                for (int i = 0; i < Sides; i++)
                {
                    float a0 = i * Mathf.PI * 2f / Sides, a1 = (i + 1) * Mathf.PI * 2f / Sides;
                    float y0 = at.y + len * j / Rows, y1 = at.y + len * (j + 1) / Rows;
                    // the band index runs along a helix: angle plus height
                    int band = Mathf.FloorToInt((i / (float)Sides + j / 8f) * 3f) % 3;
                    var mat = band == 0 ? red : band == 1 ? white : blue;
                    var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)); var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    PropKit.Q(b, m, mat, new Vector3(at.x, y0, at.z) + d0 * r, new Vector3(at.x, y1, at.z) + d0 * r, new Vector3(at.x, y1, at.z) + d1 * r, new Vector3(at.x, y0, at.z) + d1 * r, d0 + d1);
                }
            PropKit.Cone(b, m, Chrome, new Vector3(at.x, 0f, at.z), r + 0.02f, r + 0.02f, at.y - 0.08f, at.y, 12);
            PropKit.Cone(b, m, Chrome, new Vector3(at.x, 0f, at.z), r + 0.02f, 0.02f, at.y + len, at.y + len + 0.1f, 12);
            Box(b, m, Chrome, at.x + r, at.y + len * 0.5f - 0.03f, at.z - 0.02f, at.x + r + 0.33f, at.y + len * 0.5f + 0.03f, at.z + 0.02f);
        }
    }
}
