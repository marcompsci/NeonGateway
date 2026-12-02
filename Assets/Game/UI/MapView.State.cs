using System;
using System.Collections.Generic;
using System.Threading;
using NeonCore;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: the maps over Solara State. The minimap draws a 1.3 km window of tiles around the player (Port Aurora's
    /// own colours in the city, the state's ground, roads and towns outside it), redrawn on a worker thread when the
    /// player nears its edge. The phone's map shows the whole state with geo north up (the street sim's -y): a
    /// painted state map (coast, mountains, desert, valley fields, towns, highways), region and town names by zoom,
    /// icons for the state's places (anchors), zoom buttons and drag to pan, the GPS route across the state, and the
    /// city in full detail when zoomed in. Update allocates nothing once the textures exist.
    /// </summary>
    public sealed partial class MapView
    {
        // MARK: Local tile window (minimap, and the phone map zoomed in outside Port Aurora)

        sealed class LocalTiles
        {
            public const int Tiles = 128, Px = 4, Size = Tiles * Px;
            public Texture2D Texture;
            public int Col0 = int.MinValue, Row0;          // sim tile of the window's north-west corner (row 0 = north)
            Color32[] filling;
            volatile bool ready, busy;
            int nextCol0, nextRow0;

            public bool Valid => Col0 != int.MinValue;

            public void Want(District d, int col, int row)
            {
                if (busy) return;
                if (Valid && Math.Abs(col - (Col0 + Tiles / 2)) < Tiles / 4 && Math.Abs(row - (Row0 + Tiles / 2)) < Tiles / 4) return;
                busy = true;
                nextCol0 = col - Tiles / 2; nextRow0 = row - Tiles / 2;
                filling ??= new Color32[Size * Size];
                int c0 = nextCol0, r0 = nextRow0;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { Paint(d, c0, r0, filling); ready = true; }
                    catch (Exception e) { CrashGuard.Capture("[NG Map] minimap: " + e.Message, e.StackTrace, LogType.Exception); busy = false; }
                });
            }

            /// <summary>Main thread: uploads a finished window. True when the window changed.</summary>
            public bool Poll()
            {
                if (!ready) return false;
                ready = false;
                if (Texture == null) Texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "minimap.state" };
                Texture.SetPixels32(filling);
                Texture.Apply(false);
                Col0 = nextCol0; Row0 = nextRow0;
                busy = false;
                return true;
            }

            static void Paint(District d, int c0, int r0, Color32[] px)
            {
                var tiles = d.Outer;
                for (int r = 0; r < Tiles; r++)
                    for (int c = 0; c < Tiles; c++)
                    {
                        var tc = new TileCoord(c0 + c, r0 + r);
                        Color32 col;
                        if (tc.Col >= 0 && tc.Row >= 0 && tc.Col < d.Cols && tc.Row < d.Rows) col = TileColour(d.Tile(tc), d.Landuse(tc));
                        else col = OuterColour(tiles, tc);
                        int y0 = (Tiles - 1 - r) * Px;
                        for (int dy = 0; dy < Px; dy++)
                            for (int dx = 0; dx < Px; dx++)
                                px[(y0 + dy) * Size + c * Px + dx] = col;
                    }
            }
        }

        /// <summary>A state tile's minimap colour (the neon map palette, by ground cover).</summary>
        static Color32 OuterColour(SolaraTiles tiles, TileCoord sim)
        {
            if (tiles == null) return new Color32(20, 16, 34, 255);
            int gc = SolaraFrame.GeoColOfSim(sim.Col), gr = SolaraFrame.GeoRowOfSim(sim.Row);
            if (!SolaraFrame.InState(gc, gr)) return new Color32(46, 38, 40, 255);
            var ch = tiles.Get(gc / StateChunk.N, gr / StateChunk.N);
            var k = ch.Tile(gc - ch.Col0, gr - ch.Row0);
            var bio = ch.BiomeOf(gc - ch.Col0, gr - ch.Row0);
            switch (k)
            {
                case TileKind.Highway: return new Color32(150, 110, 70, 255);
                case TileKind.Bridge: return new Color32(150, 110, 70, 255);
                case TileKind.Road: return new Color32(62, 64, 88, 255);
                case TileKind.Water: return bio == StateBiome.Lake || bio == StateBiome.River ? new Color32(20, 46, 96, 255) : new Color32(14, 34, 78, 255);
                case TileKind.Forest: return new Color32(22, 54, 34, 255);
                case TileKind.Rock: return new Color32(76, 70, 64, 255);
                case TileKind.Sand: return bio == StateBiome.Beach ? new Color32(196, 172, 120, 255) : new Color32(120, 100, 72, 255);
                case TileKind.Grass:
                    switch (bio)
                    {
                        case StateBiome.Farmland: return new Color32(52, 76, 40, 255);
                        case StateBiome.GoldenHills: return new Color32(86, 74, 44, 255);
                        case StateBiome.Snow: return new Color32(150, 150, 160, 255);
                        case StateBiome.Granite: return new Color32(82, 80, 78, 255);
                        default: return new Color32(40, 72, 46, 255);
                    }
                default: return TileColour(k, '.');
            }
        }

        LocalTiles local;
        RawImage localImage;
        /// <summary>The minimap's state window centre (sim tile), or null before it's drawn (the smoke test reads it).</summary>
        public TileCoord? StateTextureCentre => local != null && local.Valid ? new TileCoord(local.Col0 + LocalTiles.Tiles / 2, local.Row0 + LocalTiles.Tiles / 2) : (TileCoord?)null;

        /// <summary>Rotating minimap over the state: true when it placed the map itself (else the city texture is used).</summary>
        bool StateMinimap(Vec2 me, float cameraYaw)
        {
            if (!rotating || district == null || !district.HasOuter) return false;
            local ??= new LocalTiles();
            var c = district.Coord(me);
            local.Want(district, c.Col, c.Row);
            if (local.Poll()) { var raw = map.GetComponent<RawImage>(); raw.texture = local.Texture; }
            if (!local.Valid) return false;
            float side = LocalTiles.Tiles * (float)district.TileSize;
            double x0 = local.Col0 * district.TileSize, yTop = (district.Rows - local.Row0) * district.TileSize;
            map.anchorMin = map.anchorMax = new Vector2(0.5f, 0.5f);
            map.sizeDelta = new Vector2(side * scale, side * scale);
            map.pivot = new Vector2((float)((me.X - x0) / side), (float)((me.Y - (yTop - side)) / side));
            map.anchoredPosition = Vector2.zero;
            map.localEulerAngles = new Vector3(0, 0, cameraYaw);
            return true;
        }

        // MARK: The phone's state map

        static readonly float[] ZoomWidthKm = { 38f, 18f, 8f, 4f, 2f, 1.25f };
        bool stateView;
        int zoom = 5;
        Vec2 viewCentre;
        RawImage stateImage, detailImage;
        LocalTiles detail;
        static Texture2D stateTexture;
        static volatile Color32[] statePixels;
        static int stateW, stateH;
        static volatile bool statePainting;
        const double StateKmPerPx = 0.04;
        readonly List<(Text text, Vec2 at, int minZoom)> stateLabels = new List<(Text, Vec2, int)>();
        readonly List<(Image icon, Vec2 at, int minZoom)> anchorIcons = new List<(Image, Vec2, int)>();
        bool viewDirty = true;

        public int Zoom => zoom;
        public int LabelsShown { get; private set; }
        public int AnchorIconsShown { get; private set; }
        public string StateMapSize => stateTexture != null ? stateTexture.width + "×" + stateTexture.height : "none";

        void InitStateView(RawImage cityImage)
        {
            if (rotating || district == null || !district.HasOuter) return;
            stateView = true;
            Rt.gameObject.AddComponent<RectMask2D>();
            // The painted state under the city's own texture; the city texture turns half round (geo north up).
            var srt = Ui.Rect("StateMap", content);
            srt.SetAsFirstSibling();
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
            stateImage = srt.gameObject.AddComponent<RawImage>();
            stateImage.raycastTarget = true;
            stateImage.color = new Color(1, 1, 1, 0);
            srt.gameObject.AddComponent<MapTap>().View = this;
            srt.gameObject.AddComponent<MapDrag>().View = this;
            var drt = Ui.Rect("Detail", content);
            drt.SetSiblingIndex(1);
            drt.anchorMin = drt.anchorMax = new Vector2(0.5f, 0.5f);
            detailImage = drt.gameObject.AddComponent<RawImage>();
            detailImage.raycastTarget = false;
            detailImage.enabled = false;
            map.localEulerAngles = new Vector3(0, 0, 180f);
            PaintStateAsync();
            // Region and town names.
            foreach (var r in SolaraTowns.Regions) AddLabel(r.Name.ToUpperInvariant(), SolaraFrame.ToSim(r.X, r.Y), r.Rank == 1 ? 0 : r.Rank == 2 ? 1 : 2, r.Rank == 1 ? 15 : 12, new Color(1f, 0.95f, 0.85f, 0.85f));
            foreach (var t in SolaraTowns.All)
                if (t.HX * t.HY > 0.03 || t.Big || t.Kind == TownKind.MountainVillage || t.Kind == TownKind.DesertTown)
                    AddLabel(t.Name, SolaraFrame.ToSim(t.CX, t.CY), t.Big ? 1 : 3, t.Big ? 13 : 11, t.Big ? Ui.Gold : new Color(0.95f, 0.93f, 0.9f, 0.9f));
            foreach (var l in SolaraLandmarks.All) AddLabel(l.Name, SolaraFrame.ToSim(l.X, l.Y), 4, 10, new Color(1f, 0.7f, 0.9f, 0.9f));
            // The state's places.
            foreach (var a in StateAnchors.Everything())
            {
                if (District.PortAurora.Bounds.Contains(a.Position)) continue;
                var img = Icons.Add(content, IconFor(a.Kind), ColourFor(a.Kind), 22);
                img.gameObject.name = "StatePlace";
                img.raycastTarget = false;
                img.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
                img.rectTransform.SetSiblingIndex(3);
                img.gameObject.SetActive(false);
                anchorIcons.Add((img, a.Position, MinZoomFor(a.Kind)));
            }
            // Zoom buttons.
            var plus = Ui.Button(Rt, "+", Ui.Teal, () => ZoomTo(zoom + 1), 34, 64);
            Ui.Place(plus.Rt, new Vector2(1, 1), new Vector2(-12, -12), new Vector2(64, 64));
            var minus = Ui.Button(Rt, "−", Ui.Teal, () => ZoomTo(zoom - 1), 34, 64);
            Ui.Place(minus.Rt, new Vector2(1, 1), new Vector2(-12, -84), new Vector2(64, 64));
            var me = Ui.Button(Rt, "◎", Ui.Gold, () => { centreOnPlayer = true; viewDirty = true; }, 30, 64);
            Ui.Place(me.Rt, new Vector2(1, 1), new Vector2(-12, -156), new Vector2(64, 64));
            centreOnPlayer = true;
        }

        bool centreOnPlayer;

        void AddLabel(string text, Vec2 at, int minZoom, int size, Color colour)
        {
            var label = Ui.Label(content, text, size, colour, TextAnchor.MiddleCenter);
            label.rectTransform.sizeDelta = new Vector2(220, 22);
            label.raycastTarget = false;
            label.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.95f);
            label.gameObject.SetActive(false);
            stateLabels.Add((label, at, minZoom));
        }

        static Icons.Kind IconFor(AnchorKind k)
        {
            switch (k)
            {
                case AnchorKind.Mansion: case AnchorKind.House: case AnchorKind.MountainCabin: case AnchorKind.StashHouse: return Icons.Kind.House;
                case AnchorKind.Junkyard: case AnchorKind.ImpoundLot: case AnchorKind.Warehouse: return Icons.Kind.Garage;
                case AnchorKind.GunShop: case AnchorKind.Fence: return Icons.Kind.Shop;
                case AnchorKind.SideMission: return Icons.Kind.Jobs;
                case AnchorKind.Overlook: return Icons.Kind.Photo;
                case AnchorKind.Hospital: case AnchorKind.Jail: return Icons.Kind.Star;
                case AnchorKind.Airfield: case AnchorKind.Helipad: return Icons.Kind.Compass;
                default: return Icons.Kind.Dot;
            }
        }

        static Color ColourFor(AnchorKind k)
        {
            switch (k)
            {
                case AnchorKind.Hospital: return new Color(1f, 0.4f, 0.45f);
                case AnchorKind.Jail: return new Color(0.5f, 0.65f, 1f);
                case AnchorKind.GunShop: return new Color(1f, 0.55f, 0.2f);
                case AnchorKind.Fence: return new Color(0.9f, 0.75f, 1f);
                case AnchorKind.Hood: case AnchorKind.StashHouse: return Ui.Magenta;
                case AnchorKind.Mansion: return Ui.Gold;
                case AnchorKind.Airfield: case AnchorKind.Helipad: return Ui.Teal;
                case AnchorKind.SideMission: return Ui.Gold;
                case AnchorKind.Overlook: return new Color(0.6f, 1f, 0.7f);
                default: return new Color(0.85f, 0.85f, 0.9f);
            }
        }

        static int MinZoomFor(AnchorKind k)
        {
            switch (k)
            {
                case AnchorKind.Hospital: case AnchorKind.Airfield: case AnchorKind.SideMission: case AnchorKind.Overlook: return 1;
                case AnchorKind.Junkyard: case AnchorKind.ImpoundLot: case AnchorKind.GunShop: case AnchorKind.Fence: case AnchorKind.Jail: case AnchorKind.Hood: case AnchorKind.MountainCabin: return 2;
                default: return 3;
            }
        }

        public void ZoomTo(int z)
        {
            int nz = Mathf.Clamp(z, 0, ZoomWidthKm.Length - 1);
            if (nz == zoom && !viewDirty) return;
            zoom = nz;
            viewDirty = true;
        }

        /// <summary>Phone map: drag to pan (canvas units).</summary>
        internal void Pan(Vector2 delta)
        {
            if (!stateView) return;
            centreOnPlayer = false;
            viewCentre = new Vec2(viewCentre.X + delta.x / scale, viewCentre.Y + delta.y / scale);
            viewDirty = true;
        }

        /// <summary>Waits (bounded) for the state map texture (the smoke test).</summary>
        public bool StateMapReady(float seconds)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds)
            {
                if (PollStateTexture()) return true;
                Thread.Sleep(20);
            }
            return PollStateTexture();
        }

        static void PaintStateAsync()
        {
            if (stateTexture != null || statePainting) return;
            statePainting = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { statePixels = PaintState(); }
                catch (Exception e) { CrashGuard.Capture("[NG Map] state map: " + e.Message, e.StackTrace, LogType.Exception); }
            });
        }

        bool PollStateTexture()
        {
            if (stateTexture == null && statePixels != null)
            {
                stateTexture = new Texture2D(stateW, stateH, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, name = "map.state", anisoLevel = 2 };
                stateTexture.SetPixels32(statePixels);
                stateTexture.Apply(true, true);
                statePixels = null;
                viewDirty = true;
            }
            if (stateTexture != null && stateImage != null && stateImage.texture != stateTexture)
            {
                stateImage.texture = stateTexture;
                stateImage.color = Color.white;
            }
            return stateTexture != null;
        }

        /// <summary>The whole state painted at 40 m a pixel, geo north at the top (texture y up = north).</summary>
        static Color32[] PaintState()
        {
            int w = (int)Math.Ceiling((SolaraFrame.EastKm - SolaraFrame.WestKm) / StateKmPerPx);
            int h = (int)Math.Ceiling((SolaraFrame.NorthKm - SolaraFrame.SouthKm) / StateKmPerPx);
            var px = new Color32[w * h];
            const int B = 4;   // shore refinement blocks of 4 × 4 pixels
            for (int by = 0; by < h; by += B)
                for (int bx = 0; bx < w; bx += B)
                {
                    double cx = SolaraFrame.WestKm + (bx + B * 0.5) * StateKmPerPx, cy = SolaraFrame.SouthKm + (by + B * 0.5) * StateKmPerPx;
                    bool mixed = SolaraShape.ShoreDistance(cx, cy, 0.2) < 0.15 || SolaraShape.OutOfState(cx, cy) != SolaraShape.OutOfState(cx + 0.16, cy + 0.16);
                    var blockWater = mixed ? null : SolaraShape.WaterAt(cx, cy);
                    bool blockOut = !mixed && SolaraShape.OutOfState(cx, cy);
                    double hh = SolaraShape.Height(cx, cy);
                    var land = MapLand(cx, cy, hh);
                    for (int y = by; y < Math.Min(h, by + B); y++)
                        for (int x = bx; x < Math.Min(w, bx + B); x++)
                        {
                            double gx = SolaraFrame.WestKm + (x + 0.5) * StateKmPerPx, gy = SolaraFrame.SouthKm + (y + 0.5) * StateKmPerPx;
                            var water = mixed ? SolaraShape.WaterAt(gx, gy) : blockWater;
                            bool outside = mixed ? (water == null && SolaraShape.OutOfState(gx, gy)) : blockOut;
                            Color32 c;
                            if (outside) c = new Color32(52, 44, 46, 255);
                            else if (water != null) c = water == StateBiome.Ocean ? new Color32(14, 30, 70, 255) : new Color32(20, 44, 92, 255);
                            else
                            {
                                c = land;
                                var t = SolaraTowns.At(gx, gy);
                                if (t != null)
                                {
                                    bool street = SolaraTowns.Pattern(t, SolaraFrame.GeoCol(gx), SolaraFrame.GeoRow(gy)) == TileKind.Road || ((x + y) % 3 == 0);
                                    c = t.Kind == TownKind.Downtown ? new Color32(96, 70, 120, 255) : street ? new Color32(84, 72, 100, 255) : new Color32(70, 58, 84, 255);
                                }
                            }
                            px[y * w + x] = c;
                        }
                }
            // Roads on top: interstates thick, highways medium, roads fine.
            foreach (var r in SolaraRoads.Net.Roads)
            {
                if (r.Name.StartsWith("Section")) continue;
                var col = r.Kind == StateRoadKind.Interstate ? new Color32(255, 150, 70, 255) : r.Kind == StateRoadKind.Highway ? new Color32(250, 210, 110, 255) : new Color32(170, 160, 190, 255);
                int thick = r.Kind == StateRoadKind.Interstate ? 2 : r.Kind == StateRoadKind.Highway ? 1 : 0;
                var l = r.Line;
                for (double s = 0; s <= l.Length; s += StateKmPerPx * 0.5)
                {
                    var p = l.At(s, out _);
                    int x = (int)((p.X - SolaraFrame.WestKm) / StateKmPerPx), y = (int)((p.Y - SolaraFrame.SouthKm) / StateKmPerPx);
                    for (int dy = -thick; dy <= thick; dy++)
                        for (int dx = -thick; dx <= thick; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx >= 0 && yy >= 0 && xx < w && yy < h && Math.Abs(dx) + Math.Abs(dy) <= thick + (thick > 0 ? 1 : 0)) px[yy * w + xx] = col;
                        }
                }
            }
            stateW = w; stateH = h;
            return px;
        }

        static Color32 MapLand(double x, double y, double h)
        {
            var bio = SolaraShape.BiomeAt(x, y, h);
            float shade = Mathf.Clamp01((float)h / 1400f);
            Color c;
            switch (bio)
            {
                case StateBiome.Beach: c = new Color(0.78f, 0.68f, 0.46f); break;
                case StateBiome.Redwood: c = new Color(0.1f, 0.24f, 0.14f); break;
                case StateBiome.Pine: c = new Color(0.14f, 0.28f, 0.18f); break;
                case StateBiome.Oak: c = new Color(0.24f, 0.3f, 0.18f); break;
                case StateBiome.GoldenHills: c = new Color(0.42f, 0.36f, 0.2f); break;
                case StateBiome.Chaparral: c = new Color(0.3f, 0.32f, 0.2f); break;
                case StateBiome.Farmland: c = new Color(0.22f, 0.32f, 0.16f); break;
                case StateBiome.Marsh: c = new Color(0.2f, 0.3f, 0.22f); break;
                case StateBiome.Desert: c = new Color(0.5f, 0.42f, 0.3f); break;
                case StateBiome.DesertRange: c = new Color(0.46f, 0.32f, 0.24f); break;
                case StateBiome.SaltFlat: c = new Color(0.7f, 0.7f, 0.68f); break;
                case StateBiome.Granite: c = new Color(0.44f, 0.43f, 0.42f); break;
                case StateBiome.Snow: c = new Color(0.82f, 0.84f, 0.88f); break;
                default: c = new Color(0.3f, 0.3f, 0.24f); break;
            }
            c = Color.Lerp(c, new Color(0.6f, 0.58f, 0.62f), shade * 0.35f);
            return c;
        }

        /// <summary>Per frame on the phone's map: texture, centring, zoom, labels and icons.</summary>
        void UpdateStateView(Vec2 me)
        {
            if (!stateView) return;
            PollStateTexture();
            if (centreOnPlayer)
            {
                // In the city the map centres on Port Aurora (as it always did); out in the state, on the player.
                var paCentre = District.PortAurora.Bounds.Center;
                var want = District.PortAurora.Bounds.Contains(me) && zoom >= 4 ? paCentre : me;
                if ((want - viewCentre).Length > 1) { viewCentre = want; viewDirty = true; }
            }
            float newScale = size / (ZoomWidthKm[zoom] * 12800f);
            if (Math.Abs(newScale - scale) > 1e-9f) { scale = newScale; viewDirty = true; }
            // The detail window when zoomed in outside the city.
            bool wantDetail = zoom >= 3 && !District.PortAurora.Bounds.Contains(viewCentre);
            if (wantDetail)
            {
                detail ??= new LocalTiles();
                var c = district.Coord(viewCentre);
                detail.Want(district, c.Col, c.Row);
                if (detail.Poll()) { detailImage.texture = detail.Texture; viewDirty = true; }
            }
            bool showDetail = wantDetail && detail != null && detail.Valid;
            if (detailImage.enabled != showDetail) { detailImage.enabled = showDetail; viewDirty = true; }
            if (!viewDirty) return;
            viewDirty = false;
            // The painted state.
            double wKm = SolaraFrame.EastKm - SolaraFrame.WestKm, hKm = SolaraFrame.NorthKm - SolaraFrame.SouthKm;
            var stateCentre = SolaraFrame.ToSim(SolaraFrame.WestKm + wKm * 0.5, SolaraFrame.SouthKm + hKm * 0.5);
            var srt = stateImage.rectTransform;
            srt.sizeDelta = new Vector2((float)(wKm * 12800 * scale), (float)(hKm * 12800 * scale));
            srt.anchoredPosition = Local(stateCentre, Vec2.Zero, 1, 0);
            // The city's own texture (turned half round).
            float worldW = (float)(district.Cols * district.TileSize), worldH = (float)(district.Rows * district.TileSize);
            map.anchorMin = map.anchorMax = new Vector2(0.5f, 0.5f);
            map.pivot = new Vector2(0.5f, 0.5f);
            map.sizeDelta = new Vector2(worldW * scale, worldH * scale);
            map.anchoredPosition = Local(new Vec2(worldW / 2, worldH / 2), Vec2.Zero, 1, 0);
            map.gameObject.SetActive(zoom >= 2);
            if (showDetail)
            {
                float side = LocalTiles.Tiles * (float)district.TileSize;
                var drt = detailImage.rectTransform;
                drt.sizeDelta = new Vector2(side * scale, side * scale);
                var centre = new Vec2((detail.Col0 + LocalTiles.Tiles * 0.5) * district.TileSize, (district.Rows - detail.Row0 - LocalTiles.Tiles * 0.5) * district.TileSize);
                drt.anchoredPosition = Local(centre, Vec2.Zero, 1, 0);
                drt.localEulerAngles = new Vector3(0, 0, 180f);
            }
            // Names: by zoom, inside the frame.
            float half = size * 0.5f + 40f;
            LabelsShown = 0;
            for (int i = 0; i < stateLabels.Count; i++)
            {
                var (text, at, minZoom) = stateLabels[i];
                var p = Local(at, Vec2.Zero, 1, 0);
                bool on = zoom >= minZoom && zoom <= minZoom + 3 && Mathf.Abs(p.x) < half && Mathf.Abs(p.y) < half;
                if (text.gameObject.activeSelf != on) text.gameObject.SetActive(on);
                if (!on) continue;
                text.rectTransform.anchoredPosition = p;
                LabelsShown++;
            }
            AnchorIconsShown = 0;
            for (int i = 0; i < anchorIcons.Count; i++)
            {
                var (icon, at, minZoom) = anchorIcons[i];
                var p = Local(at, Vec2.Zero, 1, 0);
                bool on = zoom >= minZoom && Mathf.Abs(p.x) < half && Mathf.Abs(p.y) < half;
                if (icon.gameObject.activeSelf != on) icon.gameObject.SetActive(on);
                if (!on) continue;
                icon.rectTransform.anchoredPosition = p;
                AnchorIconsShown++;
            }
            for (int i = 0; i < cityLabels.Count; i++)
            {
                var (text, at) = cityLabels[i];
                bool on = zoom >= 4;
                if (text.gameObject.activeSelf != on) text.gameObject.SetActive(on);
                if (on) text.rectTransform.anchoredPosition = Local(at, Vec2.Zero, 1, 0);
            }
        }

        readonly List<(Text text, Vec2 at)> cityLabels = new List<(Text, Vec2)>();

        /// <summary>Phone map in state view: sim point → canvas (geo north up: sim -y is up, sim -x is right).</summary>
        Vector2 StateLocal(Vec2 p) => new Vector2((float)(-(p.X - viewCentre.X) * scale), (float)(-(p.Y - viewCentre.Y) * scale));

        /// <summary>Phone map in state view: canvas (relative to the map's centre) → sim point.</summary>
        Vec2 StateFromLocal(Vector2 local) => new Vec2(viewCentre.X - local.x / scale, viewCentre.Y - local.y / scale);
    }

    /// <summary>Round 9: drag to pan the phone's state map.</summary>
    public sealed class MapDrag : MonoBehaviour, IDragHandler
    {
        public MapView View;
        public void OnDrag(PointerEventData e) => View?.Pan(e.delta);
    }
}
