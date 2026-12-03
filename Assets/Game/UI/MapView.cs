using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// A map of the district, drawn once from its tiles into a small texture. Two uses: the HUD minimap (a
    /// circle that turns with the camera, player arrow fixed in the middle) and the phone's Map app (north up,
    /// the whole district). Markers: the player arrow, job targets (gold diamonds, pinned to the rim when off the
    /// minimap), patrol cars (flashing red/blue dots) and the Safehouse. Update() allocates nothing.
    /// Round 4: the tiles are coloured by what stands on them (hill houses, downtown, the boulevard's lots, parks,
    /// sand, the expressway); the phone's map names the neighbourhoods; driving into a neighbourhood shows its name
    /// across the top of the screen for a few seconds (the minimap does this, as it sees the player every frame).
    /// Round 5: the GPS route as a dotted line, the waypoint flag, Harbor Patrol's search cones (units sweeping the last
    /// place they saw you), and on the phone's map a tap sets the waypoint. Round 6 (MapView.Places.cs): icons for every
    /// kind of place, filtered, tappable on the phone's map.
    /// </summary>
    public sealed partial class MapView
    {
        public const int PixelsPerTile = 4;
        static Texture2D texture;
        static District textureFor;

        public readonly RectTransform Rt;
        readonly RectTransform map, arrow, safehouse, content;
        readonly bool rotating;
        readonly float size;
        /// <summary>Canvas units per sim point.</summary>
        float scale;
        readonly District district;
        readonly List<RectTransform> jobs = new List<RectTransform>();
        readonly List<Image> patrols = new List<Image>();
        float blink;

        public static Texture2D Texture(District d)
        {
            if (texture != null && textureFor == d) return texture;
            int w = d.Cols * PixelsPerTile, h = d.Rows * PixelsPerTile;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "minimap" };
            var px = new Color32[w * h];
            for (int row = 0; row < d.Rows; row++)
                for (int col = 0; col < d.Cols; col++)
                {
                    var kind = d.Tile(new TileCoord(col, row));
                    var c = TileColour(kind, d.Landuse(new TileCoord(col, row)));
                    // Texture y is up (north up): row 0 (north) is the top.
                    int y0 = (d.Rows - 1 - row) * PixelsPerTile;
                    for (int dy = 0; dy < PixelsPerTile; dy++)
                        for (int dx = 0; dx < PixelsPerTile; dx++)
                        {
                            var cc = c;
                            // A faint glowing edge where roads meet buildings, for the neon look.
                            bool edge = (dx == 0 || dy == 0) && kind == TileKind.Building && IsOpen(d, col, row, dx, dy);
                            if (edge) cc = new Color32(120, 60, 170, 255);
                            px[(y0 + dy) * w + col * PixelsPerTile + dx] = cc;
                        }
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            texture = t;
            textureFor = d;
            return t;
        }

        static bool IsOpen(District d, int col, int row, int dx, int dy)
        {
            var n = dx == 0 ? d.Tile(new TileCoord(col - 1, row)) : d.Tile(new TileCoord(col, row + 1));
            return n == TileKind.Road || n == TileKind.Sidewalk || n == TileKind.Alley || n == TileKind.Plaza;
        }

        static Color32 TileColour(TileKind k, char lu)
        {
            switch (lu)
            {
                case 'Y': return new Color32(196, 172, 120, 255);          // sand
                case 'H': return new Color32(118, 120, 62, 255);           // hill parks, the bluff
                case 'Z': return new Color32(120, 96, 84, 255);            // the plaza
                case 'K': case 'R': return new Color32(120, 96, 70, 255);  // boardwalk and piers
                case 'P': case 'G': case 'W': return new Color32(74, 74, 92, 255);   // car parks and forecourts
                case 's': return new Color32(64, 92, 58, 255);             // the expressway's verges
                case 'v': case 'e': return new Color32(58, 38, 66, 255);   // the hill rows
                case 'k': return new Color32(70, 42, 50, 255);             // Spanish courtyards
                case 'T': case 'D': return new Color32(30, 26, 60, 255);   // downtown
                case 'S': case 'N': case 'O': return new Color32(78, 40, 74, 255);   // the boulevard's lots
                case 'w': return new Color32(220, 90, 160, 255);           // the wheel
            }
            if (k == TileKind.Fence && lu == 'm') return new Color32(64, 92, 58, 255);   // the median
            if (k == TileKind.Highway) return new Color32(96, 92, 110, 255);
            if (k == TileKind.Building && lu == 'm') return new Color32(72, 44, 52, 255);
            switch (k)
            {
                case TileKind.Road: case TileKind.Highway: case TileKind.Bridge: return new Color32(62, 64, 88, 255);
                case TileKind.Sidewalk: return new Color32(92, 92, 118, 255);
                case TileKind.Alley: return new Color32(70, 56, 86, 255);
                case TileKind.Dock: return new Color32(84, 74, 66, 255);
                case TileKind.Plaza: return new Color32(46, 98, 80, 255);
                case TileKind.Safehouse: return new Color32(40, 160, 160, 255);
                case TileKind.Container: return new Color32(120, 52, 70, 255);
                case TileKind.Fence: return new Color32(150, 150, 160, 255);
                case TileKind.Water: return new Color32(14, 34, 78, 255);
                case TileKind.Grass: return new Color32(40, 80, 50, 255);
                case TileKind.Sand: return new Color32(196, 172, 120, 255);
                case TileKind.Rock: return new Color32(70, 62, 50, 255);
                case TileKind.Landmark: return new Color32(220, 90, 160, 255);
                default: return new Color32(20, 16, 34, 255);
            }
        }

        static Sprite arrowSprite, diamondSprite, coneSprite;
        static Sprite ConeSprite => coneSprite ??= MakeCone();

        /// <summary>A soft 90° wedge, apex at the bottom centre, pointing up.</summary>
        static Sprite MakeCone()
        {
            int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, name = "ui.cone", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n - 0.5f, v = (y + 0.5f) / n;
                    bool inside = Mathf.Abs(u) <= v * 0.5f + 0.001f && v <= 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = inside ? Mathf.Clamp01(1f - r) * 0.85f + 0.1f : 0f;
                    if (r > 1f) a = 0;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0f));
        }
        public static Sprite ArrowSprite => arrowSprite ??= MakeArrow();
        static Sprite DiamondSprite => diamondSprite ??= MakeDiamond();

        static Sprite MakeArrow()
        {
            int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, name = "ui.arrow" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // An arrowhead pointing up, notched at the back.
                    float u = (x + 0.5f) / n - 0.5f, v = (y + 0.5f) / n;
                    float half = (1 - v) * 0.45f;
                    float notch = v < 0.28f ? (0.28f - v) * 1.3f : 0;
                    bool inside = Mathf.Abs(u) < half && Mathf.Abs(u) > notch - 0.001f && v > 0.05f && v < 0.95f;
                    px[y * n + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        static Sprite MakeDiamond()
        {
            int n = 48;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, name = "ui.diamond" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Abs(x + 0.5f - n / 2f) + Mathf.Abs(y + 0.5f - n / 2f);
                    float a = Mathf.Clamp01(n / 2f - 2 - d);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return Sprite.Create(t, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        /// <param name="viewRadius">Rotating minimap: how many sim points from the centre to the rim.</param>
        public MapView(Transform parent, District district, float size, bool rotating, float viewRadius = 900f)
        {
            this.district = district;
            this.rotating = rotating;
            this.size = size;
            Rt = Ui.Rect(rotating ? "Minimap" : "Map", parent);
            Rt.sizeDelta = new Vector2(size, size);
            float worldW = (float)(district.Cols * district.TileSize), worldH = (float)(district.Rows * district.TileSize);
            if (rotating)
            {
                // Ring and dark disc behind the map, then the round mask.
                var halo = Ui.Rect("Halo", Rt);
                Ui.Stretch(halo, -16, -16, -16, -16);
                var hi = halo.gameObject.AddComponent<Image>();
                hi.sprite = Ui.Glow; hi.type = Image.Type.Simple; hi.color = new Color(Ui.Magenta.r, Ui.Magenta.g, Ui.Magenta.b, 0.28f); hi.raycastTarget = false;
                var discRt = Ui.Rect("Disc", Rt);
                Ui.Stretch(discRt);
                var disc = discRt.gameObject.AddComponent<Image>();
                disc.sprite = Ui.Circle; disc.color = new Color(0.03f, 0.02f, 0.06f, 0.85f); disc.raycastTarget = false;
                discRt.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                content = discRt;
                scale = size * 0.5f / viewRadius;
            }
            else
            {
                content = Rt;
                scale = Mathf.Min(size / worldW, size / worldH);
            }
            map = Ui.Rect("Tiles", content);
            map.sizeDelta = new Vector2(worldW * scale, worldH * scale);
            var raw = map.gameObject.AddComponent<RawImage>();
            raw.texture = Texture(district);
            raw.raycastTarget = false;
            raw.color = rotating ? new Color(1, 1, 1, 0.92f) : Color.white;
            if (!rotating)
            {
                map.anchorMin = map.anchorMax = new Vector2(0.5f, 0.5f);
                map.pivot = new Vector2(0.5f, 0.5f);
                map.anchoredPosition = Vector2.zero;
            }

            safehouse = Ui.Rect("Safehouse", content);
            safehouse.sizeDelta = new Vector2(26, 26);
            var si = safehouse.gameObject.AddComponent<Image>();
            si.sprite = Ui.Rounded; si.type = Image.Type.Sliced; si.color = Ui.Teal; si.raycastTarget = false;
            var sl = Ui.Label(safehouse, "S", 20, new Color(0.02f, 0.05f, 0.08f), TextAnchor.MiddleCenter);
            Ui.Stretch(sl.rectTransform);
            safehouse.gameObject.SetActive(false);
            // Homes the player owns (the Safehouse is always one): house markers.
            for (int i = 0; i < 8; i++)
            {
                var h = Icons.Add(content, Icons.Kind.House, Ui.MarkerHome, rotating ? 26 : 30);
                h.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.7f);
                h.gameObject.SetActive(false);
                homes.Add(h);
            }

            for (int i = 0; i < 6; i++)
            {
                var j = Ui.Rect("Job", content);
                j.sizeDelta = new Vector2(30, 30);
                var ji = j.gameObject.AddComponent<Image>();
                ji.sprite = DiamondSprite; ji.color = Ui.Gold; ji.raycastTarget = false;
                j.gameObject.SetActive(false);
                jobs.Add(j);
                jobImages.Add(ji);
            }
            for (int i = 0; i < 6; i++)
            {
                var p = Ui.Rect("Patrol", content);
                p.sizeDelta = new Vector2(18, 18);
                var pi = p.gameObject.AddComponent<Image>();
                pi.sprite = Ui.Circle; pi.color = Ui.Danger; pi.raycastTarget = false;
                p.gameObject.SetActive(false);
                patrols.Add(pi);
            }
            // Round 5: search cones under everything else, then the GPS dots and the waypoint flag.
            for (int i = 0; i < 6; i++)
            {
                var c = Ui.Rect("SearchCone", content);
                c.pivot = new Vector2(0.5f, 0f);
                var ci = c.gameObject.AddComponent<Image>();
                ci.sprite = ConeSprite; ci.color = new Color(1f, 0.55f, 0.2f, 0.32f); ci.raycastTarget = false;
                c.gameObject.SetActive(false);
                cones.Add(ci);
            }
            for (int i = 0; i < RouteDots; i++)
            {
                var d = Ui.Rect("Route", content);
                d.sizeDelta = rotating ? new Vector2(9, 9) : new Vector2(7, 7);
                var di = d.gameObject.AddComponent<Image>();
                di.sprite = Ui.Circle; di.color = new Color(0.35f, 0.85f, 1f, 0.95f); di.raycastTarget = false;
                d.gameObject.SetActive(false);
                dots.Add(di);
            }
            flag = Ui.Rect("Waypoint", content);
            flag.sizeDelta = new Vector2(30, 30);
            var fi = flag.gameObject.AddComponent<Image>();
            fi.sprite = DiamondSprite; fi.color = new Color(0.35f, 0.85f, 1f); fi.raycastTarget = false;
            flag.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.7f);
            flag.gameObject.SetActive(false);
            if (!rotating)
            {
                raw.raycastTarget = true;
                map.gameObject.AddComponent<MapTap>().View = this;
                map.gameObject.AddComponent<MapDrag>().View = this;
            }
            InitStateView(raw);   // round 9: the phone's map over Solara State (MapView.State.cs)
            arrow = Ui.Rect("Player", content);
            arrow.sizeDelta = new Vector2(34, 34);
            var ai = arrow.gameObject.AddComponent<Image>();
            ai.sprite = ArrowSprite; ai.color = Ui.Cream; ai.raycastTarget = false;
            arrow.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.6f);
            if (!rotating) NameNeighbourhoods();
            else AreaTitle(parent);
            if (rotating)
            {
                var rim = Ui.Rect("Rim", Rt);
                Ui.Stretch(rim);
                var ri = rim.gameObject.AddComponent<Image>();
                ri.sprite = Ui.CircleRing; ri.color = new Color(Ui.Magenta.r, Ui.Magenta.g, Ui.Magenta.b, 0.9f); ri.raycastTarget = false;
            }
        }

        /// <summary>Neighbourhood names on the phone's map, at the middle of each one's first (largest) rectangle.</summary>
        void NameNeighbourhoods()
        {
            var done = new HashSet<string>();
            foreach (var n in district.Neighborhoods)
            {
                if (done.Contains(n.Name)) continue;
                done.Add(n.Name);
                if (n.Rect.Width * n.Rect.Height < 40 * 128 * 128) continue;   // the Safehouse Row, the Customs Yard
                var label = Ui.Label(content, n.Name.ToUpperInvariant(), 12, new Color(1f, 0.96f, 0.88f, 0.78f), TextAnchor.MiddleCenter);
                label.rectTransform.sizeDelta = new Vector2(150, 20);
                label.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.9f);
                label.rectTransform.anchoredPosition = Local(n.Rect.Center, Vec2.Zero, 1, 0);
                cityLabels.Add((label, n.Rect.Center));
            }
        }

        // The neighbourhood title: shown when the player crosses into a new neighbourhood (rotating minimap only).
        Text areaTitle, areaSub;
        CanvasGroup areaGroup;
        string areaNow, areaPending;
        float areaPendingFor, areaShown = 99f;

        void AreaTitle(Transform parent)
        {
            var rt = Ui.Rect("AreaTitle", parent);
            // Round 10: below the toast line (-128), so "DISCOVERED: ..." never prints over the area name.
            Ui.Place(rt, new Vector2(0.5f, 1f), new Vector2(0, -184), new Vector2(900, 110));
            areaGroup = rt.gameObject.AddComponent<CanvasGroup>();
            areaGroup.alpha = 0;
            areaGroup.blocksRaycasts = false;
            areaTitle = Ui.Label(rt, "", 54, Ui.Cream, TextAnchor.UpperCenter);
            Ui.Stretch(areaTitle.rectTransform);
            areaTitle.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.85f);
            areaSub = Ui.Label(rt, "PORT AURORA", 20, Ui.Gold, TextAnchor.LowerCenter);
            Ui.Stretch(areaSub.rectTransform);
            areaSub.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.85f);
        }

        /// <summary>The neighbourhood shown last (the smoke test reads it).</summary>
        public string AreaShown => areaNow;

        /// <summary>Round 11 integration: no "you're entering" banner mid-race (it sat on top of the race banners).</summary>
        public static bool QuietAreas;

        void TickArea(Vec2 me, float dt)
        {
            if (areaGroup == null) return;
            string here = district.NeighborhoodName(me);
            if (areaNow == null) { areaNow = here; areaShown = 99f; }
            if (here != areaNow)
            {
                if (here != areaPending) { areaPending = here; areaPendingFor = 0; }
                areaPendingFor += dt;
                if (areaPendingFor > 0.8f)
                {
                    areaNow = here;
                    areaPending = null;
                    areaTitle.text = here;
                    // Round 10: Port Aurora's own streets say PORT AURORA; everywhere else is the state.
                    var tc = district.Coord(me);
                    bool inCity = tc.Col >= 0 && tc.Row >= 0 && tc.Col < District.PortAurora.Cols && tc.Row < District.PortAurora.Rows;
                    areaSub.text = inCity ? "PORT AURORA" : "SOLARA STATE";
                    areaShown = 0;
                }
            }
            else areaPending = null;
            areaShown += dt;
            float a = areaShown < 0.4f ? areaShown / 0.4f : areaShown < 3.2f ? 1f : Mathf.Clamp01(1f - (areaShown - 3.2f) / 0.8f);
            if (QuietAreas) a = 0f;
            if (Mathf.Abs(areaGroup.alpha - a) > 0.004f) areaGroup.alpha = a;
        }

        // Round 5.
        const int RouteDots = 44;
        readonly List<Image> cones = new List<Image>();
        readonly List<Image> dots = new List<Image>();
        RectTransform flag;
        GpsRoute route;
        Vec2? waypoint;
        /// <summary>Phone map: a tap on the map, in sim points.</summary>
        public event Action<Vec2> Tapped;
        public int RouteDotsShown { get; private set; }
        public int ConesShown { get; private set; }

        /// <summary>The GPS route to draw (null = none) and the waypoint flag.</summary>
        public void SetRoute(GpsRoute gps, Vec2? flagAt)
        {
            route = gps;
            waypoint = flagAt;
        }

        /// <summary>A screen tap on the phone's map (MapTap calls this).</summary>
        internal void Tap(PointerEventData e)
        {
            if (stateView)
            {
                // Round 9: anywhere on the state map (geo north up).
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(content, e.position, e.pressEventCamera, out var cl)) return;
                Tapped?.Invoke(StateFromLocal(cl - content.rect.center));
                return;
            }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(map, e.position, e.pressEventCamera, out var local)) return;
            float w = (float)(district.Cols * district.TileSize), h = (float)(district.Rows * district.TileSize);
            var r = map.rect;
            // Local is relative to the map's pivot (its centre).
            float sx = (local.x - r.center.x) / scale + w / 2, sy = (local.y - r.center.y) / scale + h / 2;
            if (sx < 0 || sy < 0 || sx > w || sy > h) return;
            Tapped?.Invoke(new Vec2(sx, sy));
        }

        /// <summary>Simulates a tap at a sim point (the smoke test).</summary>
        public void ScriptTap(Vec2 p) => Tapped?.Invoke(p);

        void UpdateRound5(City city, Vec2 me, float cos, float sin, float cameraYaw)
        {
            float r = size * 0.5f;
            // GPS dots, every other route point from where the player is.
            RouteDotsShown = 0;
            int n = 0;
            if (route != null && route.Active)
            {
                var pts = route.Points;
                for (int i = route.Progress + 1; i < pts.Count && n < dots.Count; i += rotating ? 1 : 2)
                {
                    var at = Local(pts[i], me, cos, sin);
                    if (rotating && at.sqrMagnitude > (r - 6) * (r - 6)) break;
                    var go = dots[n].gameObject;
                    if (!go.activeSelf) go.SetActive(true);
                    dots[n].rectTransform.anchoredPosition = at;
                    n++;
                }
            }
            RouteDotsShown = n;
            for (int i = n; i < dots.Count; i++) if (dots[i].gameObject.activeSelf) dots[i].gameObject.SetActive(false);
            bool showFlag = waypoint != null;
            if (flag.gameObject.activeSelf != showFlag) flag.gameObject.SetActive(showFlag);
            if (showFlag) flag.anchoredPosition = Clamp(Local(waypoint.Value, me, cos, sin), 16);

            // Search cones: units sweeping the last sighting.
            ConesShown = 0;
            var list = city.Pursuit.Patrols;
            int k = 0;
            float len = (float)PatrolBrain.VisionRange * scale;
            for (int i = 0; i < list.Count && k < cones.Count; i++)
            {
                var p = list[i];
                if (p.Mode != PatrolMode.Search || p.Parked) continue;
                var at = Local(p.Car.Position, me, cos, sin);
                if (rotating && at.sqrMagnitude > r * r) continue;
                var c = cones[k++];
                if (!c.gameObject.activeSelf) c.gameObject.SetActive(true);
                var rt = c.rectTransform;
                rt.anchoredPosition = at;
                rt.sizeDelta = new Vector2(len * 2f, len);
                float yaw = Units.Yaw(p.Car.Heading);
                rt.localEulerAngles = new Vector3(0, 0, rotating ? cameraYaw - yaw : (stateView ? 180f : 0f) - yaw);
            }
            ConesShown = k;
            for (int i = k; i < cones.Count; i++) if (cones[i].gameObject.activeSelf) cones[i].gameObject.SetActive(false);
        }

        readonly List<Image> homes = new List<Image>();
        readonly List<Image> jobImages = new List<Image>();
        readonly List<Vec2> homeSpots = new List<Vec2>();

        /// <summary>Where the player's homes are (sim points); markers update on the next Update.</summary>
        public void SetHomes(List<Vec2> spots)
        {
            homeSpots.Clear();
            if (spots != null) homeSpots.AddRange(spots);
        }

        public int HomesShown { get; private set; }

        /// <summary>Sim point → map-local canvas units, relative to the map centre (north-up) or the player (rotating).</summary>
        Vector2 Local(Vec2 p, Vec2 player, float cos, float sin)
        {
            if (!rotating)
            {
                if (stateView) return StateLocal(p);   // round 9: geo north up over the state
                float w = (float)(district.Cols * district.TileSize), h = (float)(district.Rows * district.TileSize);
                return new Vector2(((float)p.X - w / 2) * scale, ((float)p.Y - h / 2) * scale);
            }
            float dx = (float)(p.X - player.X) * scale, dy = (float)(p.Y - player.Y) * scale;
            return new Vector2(dx * cos - dy * sin, dx * sin + dy * cos);
        }

        Vector2 Clamp(Vector2 v, float inset)
        {
            if (!rotating) return v;
            float r = size * 0.5f - inset;
            return v.sqrMagnitude > r * r ? v.normalized * r : v;
        }

        /// <param name="cameraYaw">Unity yaw of the camera (degrees): the rotating map turns so it points up.</param>
        /// <param name="playerYaw">Unity yaw of the player (degrees).</param>
        public void Update(City city, float cameraYaw, float playerYaw, List<ZoneID> targets, float dt)
        {
            if (city == null) return;
            blink += dt;
            var me = city.PlayerPosition;
            TickArea(me, dt);
            UpdateStateView(me);   // round 9 (MapView.State.cs)
            float rad = (rotating ? cameraYaw : 0) * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            if (rotating)
            {
                if (!StateMinimap(me, cameraYaw))   // round 9: a tile window around the player over Solara State
                {
                    float w = (float)(district.Cols * district.TileSize), h = (float)(district.Rows * district.TileSize);
                    map.anchorMin = map.anchorMax = new Vector2(0.5f, 0.5f);
                    map.pivot = new Vector2((float)me.X / w, (float)me.Y / h);
                    map.anchoredPosition = Vector2.zero;
                    map.localEulerAngles = new Vector3(0, 0, cameraYaw);
                }
                arrow.anchoredPosition = Vector2.zero;
                arrow.localEulerAngles = new Vector3(0, 0, cameraYaw - playerYaw);
            }
            else
            {
                arrow.anchoredPosition = Local(me, me, 1, 0);
                arrow.localEulerAngles = new Vector3(0, 0, (stateView ? 180f : 0f) - playerYaw);
            }
            if (district.Zones.TryGetValue(ZoneID.Safehouse, out var safe))
                safehouse.anchoredPosition = Clamp(Local(safe.Rect.Center, me, cos, sin), 14);
            var spots = homeSpots;
            if (spots.Count == 0 && district.Zones.TryGetValue(ZoneID.Safehouse, out var sz)) { homeSpots.Add(sz.Rect.Center); }
            HomesShown = 0;
            for (int i = 0; i < homes.Count; i++)
            {
                bool on = i < homeSpots.Count;
                if (homes[i].gameObject.activeSelf != on) homes[i].gameObject.SetActive(on);
                if (!on) continue;
                homes[i].rectTransform.anchoredPosition = Clamp(Local(homeSpots[i], me, cos, sin), 14);
                homes[i].rectTransform.localEulerAngles = rotating ? new Vector3(0, 0, 0) : Vector3.zero;
                homes[i].color = Ui.MarkerHome;
                HomesShown++;
            }

            float pulse = 1f + 0.15f * Mathf.Sin(blink * 6f);
            for (int i = 0; i < jobs.Count; i++)
            {
                bool on = targets != null && i < targets.Count && district.Zones.ContainsKey(targets[i]);
                if (jobs[i].gameObject.activeSelf != on) jobs[i].gameObject.SetActive(on);
                if (!on) continue;
                jobs[i].anchoredPosition = Clamp(Local(district.Zones[targets[i]].Rect.Center, me, cos, sin), 16);
                jobs[i].localScale = Vector3.one * pulse;
                jobImages[i].color = Ui.MarkerTarget;
            }
            UpdateRound5(city, me, cos, sin, cameraYaw);
            UpdatePlaces(me, cos, sin);
            var list = city.Pursuit.Patrols;
            bool red = (blink % 0.5f) < 0.25f;
            float r = size * 0.5f;
            for (int i = 0; i < patrols.Count; i++)
            {
                bool on = i < list.Count;
                Vector2 at = Vector2.zero;
                if (on)
                {
                    at = Local(list[i].Car.Position, me, cos, sin);
                    if (rotating && at.sqrMagnitude > r * r) on = false;
                }
                var go = patrols[i].gameObject;
                if (go.activeSelf != on) go.SetActive(on);
                if (!on) continue;
                patrols[i].rectTransform.anchoredPosition = at;
                bool chasing = list[i].Mode == PatrolMode.Chase;
                patrols[i].color = chasing ? (red ? Ui.MarkerDanger : Ui.MarkerDangerAlt) : new Color(0.75f, 0.78f, 0.9f);
            }
        }
    }

    /// <summary>Round 5: forwards taps on the phone's map to its MapView (sets the GPS waypoint).</summary>
    public sealed class MapTap : MonoBehaviour, IPointerClickHandler
    {
        public MapView View;
        public void OnPointerClick(PointerEventData e) => View?.Tap(e);
    }
}
