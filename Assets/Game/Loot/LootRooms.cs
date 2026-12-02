using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>A loot room that was built: where things are (local to the room's root) and the bits that move or glow.</summary>
    public sealed class LootRoom
    {
        public GameObject Root;
        public AnchorKind Place;
        public int AnchorIndex;
        /// <summary>Inside bounds (local, metres), for the walk and the camera.</summary>
        public Bounds Inside;
        public Vector3 Spawn;
        /// <summary>Where to stand to use a thing ("exit", "clue", "safe", "vault", "stash0".."stash2").</summary>
        public readonly Dictionary<string, Vector3> Stand = new Dictionary<string, Vector3>();
        /// <summary>The thing itself (what "looking at it" aims for).</summary>
        public readonly Dictionary<string, Vector3> Target = new Dictionary<string, Vector3>();
        /// <summary>Spot names in a fixed order (no allocation when walking them).</summary>
        public readonly List<string> Spots = new List<string>(8);
        public readonly List<StashDef> Stashes = new List<StashDef>(3);
        /// <summary>One glow per stash (same order), alpha set every frame.</summary>
        public readonly List<Material> Glows = new List<Material>(3);
        public readonly List<GameObject> StashProps = new List<GameObject>(3);
        public Transform SafeDoor, VaultDoor;
        public SafeDef Safe, Vault;
        public WatchMission VaultMission;
        public Texture2D ClueTexture;
        /// <summary>A rumour vault's own clue (pinned by the vault door), or null.</summary>
        public Texture2D VaultClueTexture;

        public Vector3 World(Vector3 local) => Root.transform.TransformPoint(local);
        public Vector3 Local(Vector3 world) => Root.transform.InverseTransformPoint(world);
    }

    /// <summary>
    /// Round 9 (phases 23-24): the inside of a building you break into - a mansion study, a house's front room, an
    /// abandoned warehouse office, a stash house, a mountain cabin - one 9 × 7 m room per visit with a bed, a couch, a
    /// desk and lamp, a bookshelf, a sideboard, a painting, a freezer, a vent and a toolbox, so every stash spot and
    /// every clue has a home. The safe (a wall safe in a mansion, a floor safe elsewhere), a mansion's round vault door
    /// when a watch mission points here, the clue (its texture from ClueTex) and faint glows over the stash spots.
    /// One baked mesh (a few draws) plus small doors and glow quads; built at the door, destroyed on the way out.
    /// </summary>
    public static class LootRooms
    {
        public const float W = 9f, D = 7f, H = 3f;
        static readonly Dictionary<string, Texture2D> clueCache = new Dictionary<string, Texture2D>();

        static Material L(string key, Color c, float smooth = 0.35f) => Mats.Lit("loot." + key, c, Mathf.Min(smooth, 0.6f));
        static void Box(MeshBuilder b, Material mat, float x0, float y0, float z0, float x1, float y1, float z1) =>
            PropKit.Box(b, Matrix4x4.identity, mat, new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));
        static void Q(MeshBuilder b, Material mat, Vector3 a, Vector3 bb, Vector3 c, Vector3 d, Vector3 n) => PropKit.Q(b, Matrix4x4.identity, mat, a, bb, c, d, n);

        struct Palette { public Color Wall, Floor, Trim, Accent, Light; }

        static Palette For(AnchorKind p) => p switch
        {
            AnchorKind.Mansion => new Palette { Wall = new Color(0.14f, 0.26f, 0.21f), Floor = new Color(0.25f, 0.14f, 0.08f), Trim = new Color(0.36f, 0.22f, 0.12f), Accent = new Color(0.55f, 0.1f, 0.12f), Light = new Color(1f, 0.85f, 0.65f) },
            AnchorKind.Warehouse => new Palette { Wall = new Color(0.45f, 0.45f, 0.46f), Floor = new Color(0.33f, 0.33f, 0.34f), Trim = new Color(0.25f, 0.3f, 0.35f), Accent = new Color(0.7f, 0.5f, 0.1f), Light = new Color(0.85f, 0.92f, 1f) },
            AnchorKind.StashHouse => new Palette { Wall = new Color(0.5f, 0.47f, 0.38f), Floor = new Color(0.3f, 0.26f, 0.21f), Trim = new Color(0.32f, 0.28f, 0.22f), Accent = new Color(0.3f, 0.4f, 0.25f), Light = new Color(1f, 0.8f, 0.55f) },
            AnchorKind.MountainCabin => new Palette { Wall = new Color(0.47f, 0.31f, 0.17f), Floor = new Color(0.55f, 0.4f, 0.24f), Trim = new Color(0.32f, 0.2f, 0.1f), Accent = new Color(0.6f, 0.15f, 0.12f), Light = new Color(1f, 0.78f, 0.5f) },
            _ => new Palette { Wall = new Color(0.78f, 0.7f, 0.58f), Floor = new Color(0.5f, 0.36f, 0.22f), Trim = new Color(0.9f, 0.88f, 0.82f), Accent = new Color(0.2f, 0.4f, 0.6f), Light = new Color(1f, 0.9f, 0.75f) },
        };

        static string Title(AnchorKind p) => p.ToString().ToLowerInvariant();

        /// <summary>Stand/target points for each kind of clue spot and stash spot (local).</summary>
        static void SpotFor(string spot, out Vector3 stand, out Vector3 target)
        {
            switch (spot)
            {
                case "desk": stand = new Vector3(-2.6f, 0, 4.8f); target = new Vector3(-2.5f, 0.8f, 5.9f); return;
                case "lamp": stand = new Vector3(-3.1f, 0, 4.9f); target = new Vector3(-3.3f, 0.8f, 6.05f); return;
                case "wall": stand = new Vector3(3.3f, 0, 3.0f); target = new Vector3(4.45f, 1.5f, 3.0f); return;
                case "mantel": stand = new Vector3(2.4f, 0, 5.5f); target = new Vector3(2.5f, 0.95f, 6.6f); return;
                case "painting": stand = new Vector3(0f, 0, 5.3f); target = new Vector3(0f, 1.7f, 6.95f); return;
                default: stand = new Vector3(-3.2f, 0, 3.2f); target = new Vector3(-4.1f, 1.25f, 3.2f); return;   // shelf
            }
        }

        static void StashSpotFor(StashSpot s, out Vector3 stand, out Vector3 target)
        {
            switch (s)
            {
                case StashSpot.Mattress: stand = new Vector3(-2.1f, 0, 1.6f); target = new Vector3(-3.5f, 0.5f, 1.6f); return;
                case StashSpot.Freezer: stand = new Vector3(3.2f, 0, 1.9f); target = new Vector3(3.2f, 0.9f, 0.75f); return;
                case StashSpot.Vent: stand = new Vector3(-3.5f, 0, 5.0f); target = new Vector3(-4.45f, 0.35f, 5.0f); return;
                case StashSpot.Floorboard: stand = new Vector3(-1.2f, 0, 2.6f); target = new Vector3(-1.2f, 0.05f, 3.6f); return;
                case StashSpot.CookieJar: stand = new Vector3(3.3f, 0, 5.6f); target = new Vector3(3.3f, 1.05f, 6.65f); return;
                case StashSpot.Toolbox: stand = new Vector3(1.2f, 0, 1.9f); target = new Vector3(1.2f, 0.2f, 0.9f); return;
                case StashSpot.Couch: stand = new Vector3(0.6f, 0, 2.1f); target = new Vector3(0.6f, 0.5f, 3.15f); return;
                default: stand = new Vector3(-1.3f, 0, 1.4f); target = new Vector3(-1.3f, 0.12f, 0.5f); return;   // boot
            }
        }

        /// <summary>The clue's picture (cached per clue and round).</summary>
        public static Texture2D ClueTexture(SafeDef s)
        {
            if (clueCache.TryGetValue(s.ClueKey, out var t) && t != null) return t;
            t = ClueTex.Make(s);
            clueCache[s.ClueKey] = t;
            return t;
        }

        public static LootRoom Build(Transform parent, AnchorKind place, int index, SafeDef safe, WatchMission vault, List<StashDef> stashes)
        {
            var root = new GameObject("LootRoom " + place + " " + index).transform;
            root.SetParent(parent, false);
            var room = new LootRoom { Root = root.gameObject, Place = place, AnchorIndex = index, Safe = safe, VaultMission = vault, Vault = vault?.VaultSafe };
            var pal = For(place);
            var b = new MeshBuilder();
            string k = Title(place);
            var wall = L(k + ".wall", pal.Wall, 0.25f);
            var floor = L(k + ".floor", pal.Floor, 0.45f);
            var trim = L(k + ".trim", pal.Trim, 0.4f);
            var accent = L(k + ".accent", pal.Accent, 0.2f);
            var wood = L("wood", new Color(0.36f, 0.22f, 0.12f), 0.4f);
            var darkWood = L("wood.dark", new Color(0.2f, 0.12f, 0.07f), 0.45f);
            var steel = PropKit.Steel;
            var dark = PropKit.Dark;
            var fabric = L(k + ".fabric", Color.Lerp(pal.Accent, new Color(0.3f, 0.3f, 0.32f), 0.5f), 0.15f);
            var sheet = L("sheet", new Color(0.9f, 0.9f, 0.87f), 0.15f);
            float hw = W * 0.5f;

            // Shell: floor, ceiling, four walls facing in, a skirting board, the door.
            Q(b, floor, new Vector3(-hw, 0, 0), new Vector3(hw, 0, 0), new Vector3(hw, 0, D), new Vector3(-hw, 0, D), Vector3.up);
            Q(b, L("ceiling", new Color(0.86f, 0.85f, 0.82f), 0.2f), new Vector3(-hw, H, 0), new Vector3(hw, H, 0), new Vector3(hw, H, D), new Vector3(-hw, H, D), Vector3.down);
            Q(b, wall, new Vector3(-hw, 0, D), new Vector3(hw, 0, D), new Vector3(hw, H, D), new Vector3(-hw, H, D), Vector3.back);
            Q(b, wall, new Vector3(-hw, 0, 0), new Vector3(hw, 0, 0), new Vector3(hw, H, 0), new Vector3(-hw, H, 0), Vector3.forward);
            Q(b, wall, new Vector3(-hw, 0, 0), new Vector3(-hw, 0, D), new Vector3(-hw, H, D), new Vector3(-hw, H, 0), Vector3.right);
            Q(b, wall, new Vector3(hw, 0, 0), new Vector3(hw, 0, D), new Vector3(hw, H, D), new Vector3(hw, H, 0), Vector3.left);
            Box(b, trim, -hw, 0, D - 0.04f, hw, 0.14f, D);
            Box(b, trim, -hw, 0, 0, -hw + 0.04f, 0.14f, D);
            Box(b, trim, hw - 0.04f, 0, 0, hw, 0.14f, D);
            if (place == AnchorKind.Mansion) { Box(b, darkWood, -hw, 0, D - 0.05f, hw, 1.0f, D); Box(b, trim, -hw, 1.0f, D - 0.07f, hw, 1.05f, D); }
            if (place == AnchorKind.MountainCabin)
                for (float y = 0.25f; y < H; y += 0.32f) { Box(b, trim, -hw, y, D - 0.06f, hw, y + 0.05f, D); Box(b, trim, -hw, y, 0, -hw + 0.06f, y + 0.05f, D); Box(b, trim, hw - 0.06f, y, 0, hw, y + 0.05f, D); }
            if (place == AnchorKind.Warehouse)
                for (float x = -hw + 1.5f; x < hw; x += 1.5f) Box(b, L("girder", new Color(0.3f, 0.32f, 0.36f), 0.4f), x - 0.08f, H - 0.3f, 0, x + 0.08f, H, D);
            Box(b, darkWood, -0.55f, 0, 0, 0.55f, 2.1f, 0.05f);   // the door
            Box(b, steel, 0.35f, 1.0f, 0.05f, 0.45f, 1.05f, 0.09f);
            // Windows that glow faintly (night outside), left wall.
            var window = Mats.Glow("loot.window", new Color(0.1f, 0.13f, 0.2f), new Color(0.05f, 0.08f, 0.16f), 0.9f);
            Q(b, window, new Vector3(-hw + 0.01f, 1.0f, 0.9f), new Vector3(-hw + 0.01f, 1.0f, 1.9f), new Vector3(-hw + 0.01f, 2.2f, 1.9f), new Vector3(-hw + 0.01f, 2.2f, 0.9f), Vector3.right);
            // A rug.
            if (place != AnchorKind.Warehouse) Q(b, accent, new Vector3(-1.6f, 0.005f, 2.2f), new Vector3(2.2f, 0.005f, 2.2f), new Vector3(2.2f, 0.005f, 4.6f), new Vector3(-1.6f, 0.005f, 4.6f), Vector3.up);

            // Bed (front left): the mattress stash.
            Box(b, darkWood, -4.45f, 0, 0.6f, -2.6f, 0.32f, 2.6f);
            Box(b, place == AnchorKind.StashHouse || place == AnchorKind.Warehouse ? L("mattress.old", new Color(0.62f, 0.58f, 0.48f), 0.1f) : sheet, -4.4f, 0.32f, 0.65f, -2.65f, 0.55f, 2.55f);
            if (place != AnchorKind.Warehouse && place != AnchorKind.StashHouse) Box(b, fabric, -4.42f, 0.53f, 0.62f, -2.62f, 0.6f, 2.0f);
            Box(b, darkWood, -4.45f, 0, 2.5f, -2.6f, 1.0f, 2.6f);   // headboard
            // Couch (middle): the cushions stash.
            Box(b, fabric, -0.6f, 0.1f, 3.0f, 1.8f, 0.45f, 3.7f);
            Box(b, fabric, -0.6f, 0.45f, 3.5f, 1.8f, 0.9f, 3.7f);
            Box(b, fabric, -0.6f, 0.45f, 3.0f, -0.4f, 0.62f, 3.7f);
            Box(b, fabric, 1.6f, 0.45f, 3.0f, 1.8f, 0.62f, 3.7f);
            // Desk and lamp (back left): notes and sticky notes.
            Box(b, wood, -3.7f, 0.72f, 5.55f, -1.7f, 0.78f, 6.45f);
            foreach (float x in new[] { -3.65f, -1.8f }) foreach (float z in new[] { 5.6f, 6.35f }) Box(b, wood, x, 0, z, x + 0.06f, 0.72f, z + 0.06f);
            Box(b, wood, -2.9f, 0.45f, 5.6f, -2.0f, 0.72f, 6.4f);   // drawer block
            PropKit.Cone(b, Matrix4x4.identity, steel, new Vector3(-3.3f, 0.78f, 6.05f), 0.09f, 0.08f, 0f, 0.03f, 10);
            PropKit.Bar(b, Matrix4x4.identity, steel, new Vector3(-3.3f, 0.8f, 6.05f), new Vector3(-3.3f, 1.2f, 6.05f), 0.012f, 6);
            PropKit.Cone(b, Matrix4x4.identity, PropKit.LampWarm, new Vector3(-3.3f, 1.12f, 6.05f), 0.16f, 0.08f, 0f, 0.16f, 12);
            Box(b, darkWood, -2.9f, 0, 4.7f, -2.4f, 0.45f, 5.1f);   // chair
            Box(b, darkWood, -2.9f, 0.45f, 4.65f, -2.4f, 0.95f, 4.7f);
            // Bookshelf (left wall).
            Box(b, wood, -4.5f, 0, 2.2f, -4.1f, 2.1f, 2.26f);
            Box(b, wood, -4.5f, 0, 4.14f, -4.1f, 2.1f, 4.2f);
            for (int s = 0; s < 4; s++)
            {
                float y = 0.1f + s * 0.5f;
                Box(b, wood, -4.5f, y, 2.2f, -4.1f, y + 0.04f, 4.2f);
                // Books (not the clue row).
                for (int i = 0; i < 9; i++)
                {
                    float z = 2.3f + i * 0.2f;
                    var bc = new Color(0.2f + 0.5f * ((i * 37 + s * 11) % 10) / 10f, 0.15f + 0.3f * ((i * 17 + s * 5) % 7) / 7f, 0.2f + 0.4f * ((i * 23) % 9) / 9f);
                    if (s == 2 && safe != null && safe.Clue == ClueKind.BookSpine) continue;
                    Box(b, L("book." + ((i + s) % 6), bc, 0.3f), -4.45f, y + 0.04f, z, -4.18f, y + 0.04f + 0.28f + 0.08f * (i % 3) / 2f, z + 0.15f);
                }
            }
            // Sideboard (back right): the framed photo and the cookie jar.
            Box(b, darkWood, 1.6f, 0, 6.4f, 3.7f, 0.9f, 6.95f);
            Box(b, trim, 1.6f, 0.88f, 6.38f, 3.7f, 0.92f, 6.95f);
            PropKit.Cone(b, Matrix4x4.identity, L("jar", new Color(0.75f, 0.85f, 0.88f), 0.5f), new Vector3(3.3f, 0.92f, 6.65f), 0.1f, 0.09f, 0f, 0.22f, 12);
            // Painting (back wall): frame.
            Box(b, L("frame", new Color(0.55f, 0.42f, 0.18f), 0.5f), -0.78f, 1.12f, D - 0.06f, 0.78f, 2.28f, D - 0.02f);
            // Freezer (front right), toolbox, boot, vent grille, a floorboard patch.
            Box(b, L("freezer", new Color(0.92f, 0.93f, 0.94f), 0.5f), 2.6f, 0, 0.35f, 3.8f, 0.85f, 1.15f);
            Box(b, steel, 2.65f, 0.6f, 1.15f, 3.75f, 0.64f, 1.18f);
            Box(b, L("toolbox", new Color(0.75f, 0.12f, 0.1f), 0.4f), 0.95f, 0, 0.75f, 1.45f, 0.24f, 1.05f);
            Box(b, L("boot", new Color(0.22f, 0.15f, 0.1f), 0.2f), -1.45f, 0, 0.35f, -1.15f, 0.22f, 0.65f);
            Box(b, steel, -4.5f, 0.15f, 4.75f, -4.46f, 0.55f, 5.25f);
            for (int i = 0; i < 5; i++) Box(b, dark, -4.46f, 0.2f + i * 0.075f, 4.8f, -4.44f, 0.23f + i * 0.075f, 5.2f);
            Box(b, L("plank", Color.Lerp(pal.Floor, Color.black, 0.25f), 0.4f), -1.5f, 0.002f, 3.35f, -0.9f, 0.008f, 3.85f);

            // The safe.
            if (safe != null)
            {
                Vector3 safeStand, safeTarget;
                if (place == AnchorKind.Mansion)
                {
                    safeStand = new Vector3(1.25f, 0, 5.8f); safeTarget = new Vector3(1.25f, 1.2f, D - 0.05f);
                    Box(b, L("safe.body", new Color(0.18f, 0.19f, 0.21f), 0.55f), 0.95f, 0.9f, D - 0.12f, 1.55f, 1.5f, D);
                }
                else
                {
                    safeStand = new Vector3(3.1f, 0, 4.6f); safeTarget = new Vector3(4.15f, 0.4f, 4.6f);
                    Box(b, L("safe.body", new Color(0.18f, 0.19f, 0.21f), 0.55f), 3.85f, 0, 4.25f, 4.48f, 0.7f, 4.95f);
                }
                room.Stand["safe"] = safeStand; room.Target["safe"] = safeTarget; room.Spots.Add("safe");
                room.SafeDoor = Door(root, place == AnchorKind.Mansion ? new Vector3(0.97f, 0.92f, D - 0.125f) : new Vector3(3.84f, 0.03f, 4.93f),
                                     place == AnchorKind.Mansion ? new Vector3(0.56f, 0.56f, 0.03f) : new Vector3(0.03f, 0.64f, 0.66f), place == AnchorKind.Mansion);
            }
            // A watch vault (mansion, when a mission points here).
            if (vault != null)
            {
                var vaultSteel = Mats.Lit("loot.vault", new Color(0.6f, 0.62f, 0.66f), 0.75f, 0.9f);
                PropKit.Bar(b, Matrix4x4.identity, L("vault.frame", new Color(0.25f, 0.26f, 0.28f), 0.5f), new Vector3(W * 0.5f, 1.25f, 5.6f), new Vector3(W * 0.5f - 0.06f, 1.25f, 5.6f), 1.0f, 24, null, true);
                room.VaultDoor = new GameObject("VaultDoor").transform;
                room.VaultDoor.SetParent(root, false);
                room.VaultDoor.localPosition = new Vector3(W * 0.5f - 0.06f, 1.25f, 4.7f);   // hinge on the front edge
                var vb = new MeshBuilder();
                var c = new Vector3(0, 0, 0.9f);
                PropKit.Bar(vb, Matrix4x4.identity, vaultSteel, c, c + new Vector3(-0.14f, 0, 0), 0.88f, 24, null, true);
                for (int s = 0; s < 3; s++)
                {
                    float a = s * Mathf.PI / 3f;
                    var d = new Vector3(0, Mathf.Sin(a), Mathf.Cos(a)) * 0.5f;
                    PropKit.Bar(vb, Matrix4x4.identity, steel, c + new Vector3(-0.16f, 0, 0) - d, c + new Vector3(-0.16f, 0, 0) + d, 0.035f, 6);
                }
                PropKit.Bar(vb, Matrix4x4.identity, dark, c + new Vector3(-0.14f, 0, 0), c + new Vector3(-0.2f, 0, 0), 0.14f, 16, null, true);
                vb.MergePlain(Mats.PlainCity());
                vb.Bake("Vault", room.VaultDoor, false, true);
                room.Stand["vault"] = new Vector3(3.3f, 0, 5.6f); room.Target["vault"] = new Vector3(W * 0.5f - 0.1f, 1.25f, 5.6f); room.Spots.Add("vault");
            }

            b.MergePlain(Mats.PlainCity());
            b.Bake("Room", root, true, true);

            // The clue, textured (its own little mesh: one draw).
            if (safe != null && safe.ClueSpot != null)
            {
                room.ClueTexture = ClueTexture(safe);
                var mat = Mats.Mapped("loot.clue." + safe.ClueKey, room.ClueTexture, room.ClueTexture, new Color(0.35f, 0.35f, 0.35f), 0.2f);
                var cb = new MeshBuilder();
                ClueQuad(cb, mat, safe.Clue);
                cb.Bake("Clue", root, false, true);
                SpotFor(safe.ClueSpot, out var st, out var tg);
                room.Stand["clue"] = st; room.Target["clue"] = tg; room.Spots.Add("clue");
            }

            // A rumour vault's clue: its code is written down in this room too, pinned up beside the vault door.
            if (vault?.VaultSafe != null && vault.VaultSafe.ClueSpot != null)
            {
                room.VaultClueTexture = ClueTexture(vault.VaultSafe);
                var mat = Mats.Mapped("loot.clue." + vault.VaultSafe.ClueKey, room.VaultClueTexture, room.VaultClueTexture, new Color(0.35f, 0.35f, 0.35f), 0.2f);
                var cb = new MeshBuilder();
                float x = W * 0.5f - 0.012f;
                cb.Quad(mat, new Vector3(x, 1.35f, 4.35f), new Vector3(x, 1.85f, 4.35f), new Vector3(x, 1.85f, 3.85f), new Vector3(x, 1.35f, 3.85f),
                        new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                cb.Bake("VaultClue", root, false, true);
                room.Stand["clue2"] = new Vector3(3.4f, 0, 4.1f); room.Target["clue2"] = new Vector3(W * 0.5f - 0.02f, 1.6f, 4.1f); room.Spots.Add("clue2");
            }

            // Stash spots, each with a glow.
            room.Stashes.AddRange(stashes);
            for (int i = 0; i < stashes.Count; i++)
            {
                StashSpotFor(stashes[i].Spot, out var st, out var tg);
                string name = "stash" + i;
                room.Stand[name] = st; room.Target[name] = tg; room.Spots.Add(name);
                var glow = Mats.Fx("loot.glow." + i, new Color(1f, 0.85f, 0.45f, 0f), Ui.Glow.texture, 5);
                room.Glows.Add(glow);
                var gb = new MeshBuilder();
                var toStand = st - tg; toStand.y = 0;
                var n = toStand.sqrMagnitude > 0.01f ? toStand.normalized : Vector3.back;
                gb.Panel(glow, tg + n * 0.12f, n, 0.9f, 0.7f, new UnityEngine.Rect(0, 0, 1, 1));
                var g = gb.Bake("Glow" + i, root, false, false);
                room.StashProps.Add(g);
            }
            room.Stand["exit"] = new Vector3(0, 0, 0.6f); room.Target["exit"] = new Vector3(0, 1.0f, 0f); room.Spots.Add("exit");

            // Lights.
            Light(root, new Vector3(0, H - 0.5f, D * 0.45f), pal.Light, place == AnchorKind.StashHouse ? 1.6f : 2.2f, 9f);
            Light(root, new Vector3(-2.8f, 1.6f, 5.8f), new Color(1f, 0.85f, 0.6f), 0.9f, 4f);   // the desk lamp
            Light(root, new Vector3(2.8f, 2.2f, 2.0f), Color.Lerp(pal.Light, Color.white, 0.4f), 1.0f, 6f);
            room.Spawn = new Vector3(0, 0, 1.0f);
            room.Inside = new Bounds(new Vector3(0, H * 0.5f, D * 0.5f), new Vector3(W - 0.9f, H, D - 0.9f));
            return room;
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

        /// <summary>A safe door on its own pivot (hinge at the pivot), so it can swing open. Dial and handle on the front.</summary>
        static Transform Door(Transform root, Vector3 hinge, Vector3 size, bool wall)
        {
            var t = new GameObject("SafeDoor").transform;
            t.SetParent(root, false);
            t.localPosition = hinge;
            var b = new MeshBuilder();
            var body = Mats.Lit("loot.safe.door", new Color(0.26f, 0.27f, 0.3f), 0.6f, 0.6f);
            var brass = Mats.Lit("loot.brass", new Color(0.8f, 0.62f, 0.3f), 0.75f, 0.9f);
            if (wall)
            {
                PropKit.Box(b, Matrix4x4.identity, body, Vector3.zero, new Vector3(size.x, size.y, -size.z));
                var face = new Vector3(size.x * 0.5f, size.y * 0.5f, -size.z);
                PropKit.Bar(b, Matrix4x4.identity, brass, face, face + new Vector3(0, 0, -0.04f), 0.09f, 20, null, true);
                PropKit.Bar(b, Matrix4x4.identity, PropKit.Steel, face + new Vector3(0.18f, -0.12f, 0), face + new Vector3(0.18f, -0.12f, -0.07f), 0.018f, 6, null, true);
            }
            else
            {
                PropKit.Box(b, Matrix4x4.identity, body, Vector3.zero, new Vector3(-size.x, size.y, -size.z));
                var face = new Vector3(-size.x, size.y * 0.6f, -size.z * 0.5f);
                PropKit.Bar(b, Matrix4x4.identity, brass, face, face + new Vector3(-0.04f, 0, 0), 0.08f, 20, null, true);
                PropKit.Bar(b, Matrix4x4.identity, PropKit.Steel, face + new Vector3(0, -0.2f, 0.15f), face + new Vector3(-0.07f, -0.2f, 0.15f), 0.018f, 6, null, true);
            }
            b.Bake("Door", t, false, true);
            return t;
        }

        /// <summary>The clue's quad where its kind lives in the room (UVs 0..1 over the clue texture).</summary>
        static void ClueQuad(MeshBuilder b, Material mat, ClueKind kind)
        {
            Vector2 u0 = new Vector2(0, 0), u1 = new Vector2(0, 1), u2 = new Vector2(1, 1), u3 = new Vector2(1, 0);
            switch (kind)
            {
                case ClueKind.Note:   // flat on the desk, a little crooked
                {
                    var c = new Vector3(-2.45f, 0.785f, 5.9f);
                    var r = Quaternion.Euler(0, 12f, 0);
                    Vector3 P(float x, float z) => c + r * new Vector3(x, 0, z);
                    b.Quad(mat, P(-0.12f, -0.15f), P(-0.12f, 0.15f), P(0.12f, 0.15f), P(0.12f, -0.15f), u0, u1, u2, u3);
                    break;
                }
                case ClueKind.StickyNote:   // peeking out from under the lamp's base
                {
                    var c = new Vector3(-3.24f, 0.782f, 5.96f);
                    b.Quad(mat, c + new Vector3(-0.045f, 0, -0.045f), c + new Vector3(-0.045f, 0, 0.045f), c + new Vector3(0.045f, 0, 0.045f), c + new Vector3(0.045f, 0, -0.045f), u0, u1, u2, u3);
                    break;
                }
                case ClueKind.PhotoBack:   // a frame lying face down on the sideboard, its back up
                {
                    var c = new Vector3(2.5f, 0.925f, 6.62f);
                    b.Quad(mat, c + new Vector3(-0.12f, 0, -0.15f), c + new Vector3(-0.12f, 0, 0.15f), c + new Vector3(0.12f, 0, 0.15f), c + new Vector3(0.12f, 0, -0.15f), u0, u1, u2, u3);
                    break;
                }
                case ClueKind.Calendar:   // on the right wall
                {
                    float x = W * 0.5f - 0.012f;
                    b.Quad(mat, new Vector3(x, 1.2f, 3.25f), new Vector3(x, 1.8f, 3.25f), new Vector3(x, 1.8f, 2.75f), new Vector3(x, 1.2f, 2.75f), u0, u1, u2, u3);
                    break;
                }
                case ClueKind.Painting:   // the canvas in the frame on the back wall
                {
                    float z = D - 0.065f;
                    b.Quad(mat, new Vector3(0.7f, 1.18f, z), new Vector3(0.7f, 2.22f, z), new Vector3(-0.7f, 2.22f, z), new Vector3(-0.7f, 1.18f, z), u0, u1, u2, u3);
                    break;
                }
                default:   // a row of spines on the third shelf, facing into the room
                {
                    float x = -4.17f;
                    b.Quad(mat, new Vector3(x, 1.14f, 2.3f), new Vector3(x, 1.5f, 2.3f), new Vector3(x, 1.5f, 4.1f), new Vector3(x, 1.14f, 4.1f), u0, u1, u2, u3);
                    break;
                }
            }
        }

        /// <summary>Removes a room (on the way out).</summary>
        public static void Destroy(LootRoom room)
        {
            if (room?.Root != null) Object.Destroy(room.Root);
        }

        // MARK: Home display (phase 28)

        /// <summary>The watch display case and the cash safe for a home's living room: a glass-topped cabinet on legs with
        /// up to 24 watches on velvet (each one a WatchModels mesh, scaled up 2.2× so they read), and a floor safe beside it.
        /// Built under `parent` at its origin (the case is 1.6 m wide along x, 0.6 m deep, the front toward -z).</summary>
        public static GameObject WatchCase(Transform parent, LootState s)
        {
            var root = new GameObject("WatchCase").transform;
            root.SetParent(parent, false);
            var b = new MeshBuilder();
            var wood = L("case.wood", new Color(0.18f, 0.1f, 0.06f), 0.55f);
            var velvet = L("case.velvet", new Color(0.12f, 0.05f, 0.18f), 0.05f);
            var brass = Mats.Lit("loot.brass", new Color(0.8f, 0.62f, 0.3f), 0.75f, 0.9f);
            Box(b, wood, -0.8f, 0, -0.3f, 0.8f, 0.85f, 0.3f);
            Box(b, velvet, -0.76f, 0.85f, -0.26f, 0.76f, 0.87f, 0.26f);
            Box(b, wood, -0.8f, 0.85f, -0.3f, -0.76f, 1.0f, 0.3f);
            Box(b, wood, 0.76f, 0.85f, -0.3f, 0.8f, 1.0f, 0.3f);
            Box(b, wood, -0.8f, 0.85f, 0.26f, 0.8f, 1.0f, 0.3f);
            Box(b, wood, -0.8f, 0.85f, -0.3f, 0.8f, 1.0f, -0.26f);
            Box(b, brass, -0.62f, 0.4f, -0.31f, -0.56f, 0.46f, -0.3f);
            // The cash safe beside it.
            Box(b, L("safe.body", new Color(0.18f, 0.19f, 0.21f), 0.55f), 1.0f, 0, -0.3f, 1.6f, 0.62f, 0.3f);
            PropKit.Bar(b, Matrix4x4.identity, brass, new Vector3(1.3f, 0.36f, -0.3f), new Vector3(1.3f, 0.36f, -0.34f), 0.07f, 16, null, true);
            b.MergePlain(Mats.PlainCity());
            b.Bake("Cabinet", root, true, true);
            // Glass top.
            var gb = new MeshBuilder();
            gb.Quad(PropKit.Glass, new Vector3(-0.78f, 1.0f, -0.28f), new Vector3(-0.78f, 1.0f, 0.28f), new Vector3(0.78f, 1.0f, 0.28f), new Vector3(0.78f, 1.0f, -0.28f),
                    Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            gb.Bake("Glass", root, false, false);
            // Watches in rows of 8.
            int n = 0;
            foreach (var it in s.Stored)
            {
                if (it.Kind != LootKind.Watch || !(Watches.Find(it.Id) is WatchDef w)) continue;
                if (n >= 24) break;
                int col = n % 8, row = n / 8;
                var holder = new GameObject("W" + n).transform;
                holder.SetParent(root, false);
                holder.localPosition = new Vector3(-0.63f + col * 0.18f, 0.872f, 0.16f - row * 0.16f);
                holder.localScale = Vector3.one * 2.2f;
                WatchModels.Build(w, holder);
                n++;
            }
            return root.gameObject;
        }
    }
}
