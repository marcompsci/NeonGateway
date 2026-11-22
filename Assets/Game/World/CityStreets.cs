using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Street details: green street-name blades at every corner, mast-arm traffic signals on the main streets (they
    /// change every 20 s) and all-way stop signs on the residential ones, red / white / yellow kerb zones, bike lanes
    /// (markings), wooden utility poles with sagging wires on the hills, bus stops, parking meters and newspaper boxes
    /// downtown, billboards with invented ads, and the expressway's guardrails, oleander median, sound walls, lights
    /// and overhead guide signs. Also the roadside pieces the lots use: pole signs, pylons, the price sign, painted
    /// car-park bays, shopping carts and café tables.
    /// </summary>
    public sealed partial class CityBuilder
    {
        Material busSign, kerbRed, kerbWhite, kerbYellow, kerbBlue, boards, poleWood, wire, guardrail, concrete, sigHousing,
                 sigRedA, sigGreenA, sigRedB, sigGreenB, sigAmber, sigAmberB, meterMat, cartMat;
        Material[] newsBox;
        TextBoards board;
        readonly Color sigRedOn = new Color(6f, 0.25f, 0.15f), sigGreenOn = new Color(0.25f, 5.5f, 2.2f), sigOff = new Color(0.04f, 0.04f, 0.04f);

        static readonly string[] Ads = { "ad.fm", "ad.pier", "ad.cola", "ad.dental", "ad.sun", "ad.taco", "ad.realty", "ad.surf" };

        void MakeStreetMaterials()
        {
            busSign = Mats.Lit("c.bussign", new Color(0.15f, 0.35f, 0.75f), 0.5f);
            kerbRed = Mats.Lit("c.kerbred", new Color(0.72f, 0.12f, 0.1f), 0.35f);
            kerbWhite = Mats.Lit("c.kerbwhite", new Color(0.9f, 0.9f, 0.88f), 0.35f);
            kerbYellow = Mats.Lit("c.kerbyellow", new Color(0.88f, 0.72f, 0.12f), 0.35f);
            kerbBlue = Mats.Lit("c.kerbblue", new Color(0.12f, 0.3f, 0.72f), 0.35f);
            poleWood = Mats.Lit("c.polewood", new Color(0.3f, 0.23f, 0.16f), 0.15f);
            wire = Mats.Lit("c.wire", new Color(0.05f, 0.05f, 0.05f), 0.3f);
            guardrail = Mats.Lit("c.guardrail", new Color(0.66f, 0.68f, 0.7f), 0.6f, 0.8f);
            concrete = Mats.Lit("c.concrete", new Color(0.7f, 0.69f, 0.66f), 0.15f);
            sigHousing = Mats.Lit("c.sighousing", new Color(0.12f, 0.12f, 0.1f), 0.45f);
            sigAmber = Mats.Glow("c.sig.amber", new Color(0.4f, 0.28f, 0.05f), sigOff);
            sigAmberB = Mats.Glow("c.sig.amberB", new Color(0.4f, 0.28f, 0.05f), sigOff);
            sigRedA = Mats.Glow("c.sig.redA", new Color(0.5f, 0.05f, 0.04f), sigRedOn);
            sigGreenA = Mats.Glow("c.sig.greenA", new Color(0.05f, 0.4f, 0.2f), sigOff);
            sigRedB = Mats.Glow("c.sig.redB", new Color(0.5f, 0.05f, 0.04f), sigOff);
            sigGreenB = Mats.Glow("c.sig.greenB", new Color(0.05f, 0.4f, 0.2f), sigGreenOn);
            meterMat = Mats.Lit("c.meter", new Color(0.25f, 0.27f, 0.3f), 0.6f, 0.6f);
            cartMat = Mats.Lit("c.cart", new Color(0.7f, 0.72f, 0.74f), 0.7f, 0.9f);
            newsBox = new[]
            {
                Mats.Lit("c.news0", new Color(0.75f, 0.12f, 0.1f), 0.5f), Mats.Lit("c.news1", new Color(0.12f, 0.3f, 0.65f), 0.5f),
                Mats.Lit("c.news2", new Color(0.92f, 0.9f, 0.86f), 0.5f), Mats.Lit("c.news3", new Color(0.95f, 0.7f, 0.1f), 0.5f),
            };

            var list = new List<TextBoards.Board>();
            var green = new Color32(0, 104, 58, 255);
            var white = new Color32(245, 245, 240, 255);
            foreach (var s in d.Streets)
            {
                if (list.Exists(x => x.Key == "st." + s.Name)) continue;
                string label = s.Name.ToUpperInvariant().Replace("EXPRESSWAY", "EXPWY").Replace("BOULEVARD", "BLVD").Replace("AVENUE", "AVE").Replace("STREET", "ST");
                int w = 0; foreach (var ch in label) w += SignAtlas.Glyph(ch) == null ? 4 : 6;
                list.Add(new TextBoards.Board { Key = "st." + s.Name, Lines = new[] { label }, Scales = new[] { 2 }, Top = green, Bottom = green, Text = white, W = w * 2 + 20, H = 28, Motif = 1 });
            }
            list.Add(new TextBoards.Board { Key = "stop", Lines = new[] { "STOP" }, Scales = new[] { 3 }, Top = new Color32(190, 22, 22, 255), Bottom = new Color32(170, 16, 16, 255), Text = white, W = 72, H = 72, Motif = 6 });
            list.Add(new TextBoards.Board { Key = "limit", Lines = new[] { "SPEED", "LIMIT", "30" }, Scales = new[] { 2, 2, 4 }, Top = white, Bottom = white, Text = new Color32(20, 20, 20, 255), W = 70, H = 96, Motif = 1 });
            void Guide(string key, params string[] lines)
            {
                var sc = new int[lines.Length];
                int w = 0;
                for (int i = 0; i < lines.Length; i++) { sc[i] = i == 0 ? 3 : 2; int lw = 0; foreach (var ch in lines[i]) lw += 6; w = Mathf.Max(w, lw * sc[i]); }
                list.Add(new TextBoards.Board { Key = key, Lines = lines, Scales = sc, Top = green, Bottom = new Color32(0, 92, 50, 255), Text = white, W = w + 40, H = 30 + lines.Length * 26, Motif = 1 });
            }
            Guide("g.west", "HARBORLINE EXPWY", "WEST", "DOCKS - DOWNTOWN");
            Guide("g.east", "HARBORLINE EXPWY", "EAST", "SUNDIAL BEACH");
            Guide("g.lucero", "EXIT", "CALLE LUCERO", "BRISA BLVD");
            Guide("g.alba", "EXIT", "CALLE ALBA", "BRIGHTWATER WHARF");
            Guide("g.marisma", "EXIT", "MARISMA AVE", "TIDE ROAD");
            Guide("g.wick", "EXIT", "WICK ST", "AURORA CENTER");
            void Ad(string key, string a, string b, Color32 top, Color32 bottom, Color32 text, Color32 accent, int motif)
                => list.Add(new TextBoards.Board { Key = key, Lines = new[] { a, b }, Scales = new[] { 6, 3 }, Top = top, Bottom = bottom, Text = text, Accent = accent, W = 500, H = 180, Motif = motif });
            Ad("ad.fm", "AURORA FM", "THE SOUND OF THE CITY", new Color32(70, 30, 120, 255), new Color32(220, 70, 130, 255), white, new Color32(255, 190, 60, 255), 2);
            Ad("ad.pier", "SUNDIAL PIER", "RIDE THE WHEEL TONIGHT", new Color32(120, 190, 235, 255), new Color32(250, 235, 200, 255), new Color32(30, 50, 90, 255), new Color32(230, 80, 70, 255), 4);
            Ad("ad.cola", "LUMEN COLA", "ICE COLD SINCE 1952", new Color32(200, 20, 30, 255), new Color32(150, 10, 20, 255), white, white, 5);
            Ad("ad.dental", "PALOMA DENTAL", "SMILE, PORT AURORA", new Color32(240, 250, 250, 255), new Color32(170, 225, 225, 255), new Color32(20, 90, 100, 255), new Color32(20, 140, 150, 255), 3);
            Ad("ad.sun", "HALO SUNSCREEN", "SPF 50 - BEACH READY", new Color32(255, 200, 70, 255), new Color32(240, 110, 40, 255), new Color32(60, 20, 10, 255), new Color32(255, 240, 200, 255), 2);
            Ad("ad.taco", "TACO TEMPO", "OPEN LATE ON BRISA", new Color32(255, 220, 60, 255), new Color32(250, 180, 30, 255), new Color32(120, 20, 20, 255), new Color32(30, 140, 70, 255), 5);
            Ad("ad.realty", "SKYLINE REALTY", "YOUR VIEW IS WAITING", new Color32(20, 30, 70, 255), new Color32(40, 70, 130, 255), white, new Color32(240, 200, 90, 255), 1);
            Ad("ad.surf", "TIDEWATER SURF", "BOARDS - WETSUITS - LESSONS", new Color32(30, 150, 170, 255), new Color32(10, 80, 120, 255), white, white, 3);
            list.Add(new TextBoards.Board { Key = "price", Lines = new[] { "SUNBURST", "REG  4.79", "PLUS 4.99", "DSL  5.49" }, Scales = new[] { 3, 2, 2, 2 }, Top = new Color32(235, 90, 30, 255), Bottom = new Color32(30, 30, 30, 255), Text = white, W = 150, H = 150, Motif = 0 });
            list.Add(new TextBoards.Board { Key = "bus", Lines = new[] { "BUS", "STOP" }, Scales = new[] { 3, 2 }, Top = new Color32(30, 80, 170, 255), Bottom = new Color32(30, 80, 170, 255), Text = white, W = 70, H = 64, Motif = 1 });
            board = new TextBoards("boards", 1024, 1536, list);
            boards = Mats.Mapped("c.boards", board.Texture, board.Texture, Color.black, 0.45f);
            NightGlow.Add((boards, new Color(0.0f, 0.0f, 0.0f), new Color(0.6f, 0.6f, 0.6f)));
        }

        /// <summary>A double-sided board panel (signs on poles are seen from both sides).</summary>
        void Board(MeshBuilder b, string key, Vector3 centre, Vector3 normal, float height, bool twoSided = true)
        {
            if (!board.Has(key)) return;
            float w = height * board.Aspect(key);
            b.Panel(boards, centre, normal, w, height, board.Uv(key));
            if (twoSided)
            {
                b.Panel(signalPole, centre - normal.normalized * 0.02f, -normal, w, height, new UnityEngine.Rect(0, 0, 1, 1));
            }
            SignCount++;
        }

        /// <summary>The kerb face colour: red at the corners (no stopping), the odd white, yellow or blue zone on the busy streets.</summary>
        Material KerbMat(int c, int r, int nc, int nr)
        {
            if (!Road(nc, nr)) return curb;
            bool corner = RunH(nc, nr) > 2 && RunV(nc, nr) > 2;
            if (corner) return kerbRed;
            // Next to a corner (one tile further along the kerb).
            bool alongX = nr != r;
            int ax = alongX ? 1 : 0, az = alongX ? 0 : 1;
            if ((Road(nc + ax, nr + az) && RunH(nc + ax, nr + az) > 2 && RunV(nc + ax, nr + az) > 2) ||
                (Road(nc - ax, nr - az) && RunH(nc - ax, nr - az) > 2 && RunV(nc - ax, nr - az) > 2)) return kerbRed;
            char lu = LU(c + (c - nc), r + (r - nr));
            bool busy = lu == 'T' || lu == 'D' || lu == 'o' || lu == 'n' || lu == 'S';
            if (!busy) return curb;
            float h = Hash(c * 41 + 3, r * 17 + 9);
            return h < 0.12f ? kerbWhite : h < 0.24f ? kerbYellow : h < 0.28f ? kerbBlue : curb;
        }

        static readonly HashSet<string> Major = new HashSet<string>
        {
            "Harbor Avenue", "Brisa Boulevard", "Tide Road", "Overlook Street", "Ridge Road", "Zenith Avenue", "Ocaso Avenue",
            "Beacon Street", "Neon Row", "Tidewater Drive", "Harborline Expressway", "Signal Street",
        };

        void StreetDetails()
        {
            // Intersections: every horizontal street against every vertical one.
            foreach (var h in d.Streets)
            {
                if (!h.Horizontal) continue;
                foreach (var v in d.Streets)
                {
                    if (v.Horizontal) continue;
                    if (h.Name == Canyon.Name || v.Name == Canyon.Name) continue;   // round 7: its bends aren't junctions
                    if (v.Index < h.From || v.Index > h.To || h.Index < v.From - 1 || h.Index > v.To + 1) continue;
                    int ri0 = h.Index, ri1 = h.Index + h.Width - 1, ci0 = v.Index, ci1 = v.Index + v.Width - 1;
                    if (h.Name == "Harborline Expressway") { ri0 = 44; ri1 = 48; }
                    if (!Road(ci0, ri0) || !Road(ci1, ri1)) continue;
                    if (h.Name == "Harborline Expressway" && (ci0 != 58 && ci0 != 82)) continue;
                    bool signal = Major.Contains(h.Name) || Major.Contains(v.Name);
                    Intersection(h, v, ri0, ri1, ci0, ci1, signal);
                }
            }
            UtilityLines();
            Downtown();
            Expressway();
        }

        Vector3 CornerPoint(int c, int r, int dc, int dr)
        {
            // The corner of tile (c, r) nearest the intersection, `dc`/`dr` pointing toward it.
            Rect(c, r, out float x0, out float z0, out float x1, out float z1);
            float x = dc > 0 ? x1 - 1.3f : x0 + 1.3f;
            float z = dr > 0 ? z0 + 1.3f : z1 - 1.3f;   // dr > 0: the intersection is south (higher rows)
            return new Vector3(x, Kerb, z);
        }

        void Intersection(StreetName h, StreetName v, int ri0, int ri1, int ci0, int ci1, bool signal)
        {
            // Corners: NE (ci1+1, ri0-1), NW (ci0-1, ri0-1), SE (ci1+1, ri1+1), SW (ci0-1, ri1+1).
            var ne = CornerPoint(ci1 + 1, ri0 - 1, -1, 1);
            var nw = CornerPoint(ci0 - 1, ri0 - 1, 1, 1);
            var se = CornerPoint(ci1 + 1, ri1 + 1, -1, -1);
            var sw = CornerPoint(ci0 - 1, ri1 + 1, 1, -1);
            float roadW = (ci1 - ci0 + 1) * Tile, roadH = (ri1 - ri0 + 1) * Tile;
            var b = props.At(ne);
            if (signal)
            {
                // Each approach sees its signal on the far right corner, on an arm over its lanes.
                SignalPole(ne, Vector3.left, Vector3.back, roadW * 0.6f, true, h, v);      // northbound
                SignalPole(sw, Vector3.right, Vector3.forward, roadW * 0.6f, true, null, null);   // southbound
                SignalPole(se, Vector3.forward, Vector3.left, roadH * 0.6f, false, null, null);   // eastbound
                SignalPole(nw, Vector3.back, Vector3.right, roadH * 0.6f, false, null, null);    // westbound
            }
            else
            {
                if (K(ci1 + 1, ri1 + 1) == TileKind.Sidewalk) StopSign(se, Vector3.back);
                if (K(ci0 - 1, ri0 - 1) == TileKind.Sidewalk) StopSign(nw, Vector3.forward);
                if (K(ci0 - 1, ri1 + 1) == TileKind.Sidewalk) StopSign(sw, Vector3.left);
                if (K(ci1 + 1, ri0 - 1) == TileKind.Sidewalk)
                {
                    StopSign(ne, Vector3.right);
                    // Street-name blades on the stop sign's pole (residential corners).
                    Blades(props.At(ne), ne + Vector3.up * 3.1f, h.Name, v.Name);
                }
            }
            _ = b;
        }

        void Blades(MeshBuilder b, Vector3 at, string ew, string ns)
        {
            Board(b, "st." + ew, at + Vector3.up * 0.0f, Vector3.back, 0.32f);
            Board(b, "st." + ew, at + Vector3.up * 0.0f + Vector3.forward * 0.03f, Vector3.forward, 0.32f, false);
            Board(b, "st." + ns, at + Vector3.up * 0.36f, Vector3.left, 0.32f);
            Board(b, "st." + ns, at + Vector3.up * 0.36f + Vector3.right * 0.03f, Vector3.right, 0.32f, false);
        }

        void StopSign(Vector3 at, Vector3 facing)
        {
            if (K(Mathf.FloorToInt(at.x / Tile), d.Rows - 1 - Mathf.FloorToInt(at.z / Tile)) != TileKind.Sidewalk) return;
            var b = props.At(at);
            b.Frustum(signalPole, signalPole, at, 0.05f, 0.05f, 2.9f, 6);
            Board(b, "stop", at + Vector3.up * 2.45f + facing * 0.06f, facing, 0.75f);
        }

        void SignalPole(Vector3 at, Vector3 armDir, Vector3 facing, float armLen, bool ns, StreetName? h, StreetName? v)
        {
            var b = props.At(at);
            b.Frustum(signalPole, signalPole, at, 0.2f, 0.14f, 6.6f, 8);
            var root0 = at + Vector3.up * 6.0f;
            var tip = root0 + armDir * armLen + Vector3.up * 0.5f;
            b.Beam(signalPole, root0, tip, 0.16f);
            b.Beam(signalPole, at + Vector3.up * 6.55f, root0 + armDir * (armLen * 0.45f) + Vector3.up * 0.2f, 0.05f);
            var red = ns ? sigRedA : sigRedB;
            var green = ns ? sigGreenA : sigGreenB;
            float yaw = Quaternion.LookRotation(facing).eulerAngles.y;
            foreach (float f in new[] { 0.55f, 0.95f })
            {
                var hp = root0 + armDir * (armLen * f) + Vector3.up * (0.5f * f) + Vector3.down * 0.65f;
                b.OrientedBox(sigHousing, sigHousing, hp, new Vector3(0.4f, 1.15f, 0.3f), yaw);
                b.OrientedBox(sigHousing, sigHousing, hp + facing * 0.15f + Vector3.down * 0.1f, new Vector3(0.75f, 1.35f, 0.03f), yaw);
                b.OrientedBox(red, red, hp + facing * 0.17f + Vector3.up * 0.8f, new Vector3(0.24f, 0.24f, 0.04f), yaw);
                var amber = ns ? sigAmber : sigAmberB;
                b.OrientedBox(amber, amber, hp + facing * 0.17f + Vector3.up * 0.48f, new Vector3(0.24f, 0.24f, 0.04f), yaw);
                b.OrientedBox(green, green, hp + facing * 0.17f + Vector3.up * 0.16f, new Vector3(0.24f, 0.24f, 0.04f), yaw);
            }
            // A pole-mounted head for the near lanes, and the illuminated street names on the arm.
            var ph = at + Vector3.up * 3.0f + facing * 0.25f;
            b.OrientedBox(sigHousing, sigHousing, ph, new Vector3(0.36f, 1.05f, 0.28f), yaw);
            b.OrientedBox(red, red, ph + facing * 0.15f + Vector3.up * 0.75f, new Vector3(0.22f, 0.22f, 0.04f), yaw);
            b.OrientedBox(green, green, ph + facing * 0.15f + Vector3.up * 0.15f, new Vector3(0.22f, 0.22f, 0.04f), yaw);
            if (h is StreetName hs && v is StreetName vs)
            {
                Board(b, "st." + vs.Name, root0 + armDir * (armLen * 0.28f) + Vector3.down * 0.45f + facing * 0.1f, facing, 0.5f);
                Blades(b, at + Vector3.up * 3.9f, hs.Name, vs.Name);
            }
        }

        float lastSwap = -100f;
        // Round 5: the simulation's signal phases drive the lamps (Bootstrap calls ShowSignals every frame).
        bool signalsLinked;
        int shownNs = -1, shownEw = -1;
        readonly Color sigAmberOn = new Color(5.5f, 3.2f, 0.2f);

        /// <summary>Lights the north-south (A) and east-west (B) heads from the simulation: 0 green, 1 yellow, 2 red.</summary>
        public void ShowSignals(int ns, int ew)
        {
            signalsLinked = true;
            if (sigRedA == null || (ns == shownNs && ew == shownEw)) return;
            shownNs = ns; shownEw = ew;
            sigGreenA.SetColor("_EmissionColor", ns == 0 ? sigGreenOn : sigOff);
            sigAmber.SetColor("_EmissionColor", ns == 1 ? sigAmberOn : sigOff);
            sigRedA.SetColor("_EmissionColor", ns == 2 ? sigRedOn : sigOff);
            sigGreenB.SetColor("_EmissionColor", ew == 0 ? sigGreenOn : sigOff);
            sigAmberB.SetColor("_EmissionColor", ew == 1 ? sigAmberOn : sigOff);
            sigRedB.SetColor("_EmissionColor", ew == 2 ? sigRedOn : sigOff);
        }

        /// <summary>What the north-south and east-west heads show now (the smoke test reads it).</summary>
        public int SignalsShownNs => shownNs;
        public int SignalsShownEw => shownEw;

        void TickSignals(float time)
        {
            if (sigRedA == null || signalsLinked) return;
            if (time - lastSwap < 20f && time >= lastSwap) return;
            lastSwap = time;
            signalPhase = !signalPhase;
            sigRedA.SetColor("_EmissionColor", signalPhase ? sigRedOn : sigOff);
            sigGreenA.SetColor("_EmissionColor", signalPhase ? sigOff : sigGreenOn);
            sigRedB.SetColor("_EmissionColor", signalPhase ? sigOff : sigRedOn);
            sigGreenB.SetColor("_EmissionColor", signalPhase ? sigGreenOn : sigOff);
        }

        /// <summary>Wooden poles along the north (or west) sidewalk of the residential streets, wires sagging between.</summary>
        void UtilityLines()
        {
            bool Residential(char lu) => lu == 'v' || lu == 'e' || lu == 'm' || lu == 'k';
            foreach (var s in d.Streets)
            {
                Vector3? last = null;
                for (int k = s.From; k <= s.To; k++)
                {
                    int c = s.Horizontal ? k : s.Index - 1;
                    int r = s.Horizontal ? s.Index - 1 : k;
                    if (K(c, r) != TileKind.Sidewalk || Round7Places.InTunnelTile(c, r)) { last = null; continue; }
                    char lu = s.Horizontal ? LU(c, r - 1) : LU(c - 1, r);
                    if (!Residential(lu)) { last = null; continue; }
                    if (k % 3 != 0) continue;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    var p = s.Horizontal ? new Vector3((x0 + x1) / 2, Kerb, z0 + 0.8f) : new Vector3(x1 - 0.8f, Kerb, (z0 + z1) / 2);
                    var b = props.At(p);
                    b.Frustum(poleWood, poleWood, p, 0.16f, 0.12f, 11f, 6);
                    var across = s.Horizontal ? Vector3.forward : Vector3.right;
                    var arm0 = p + Vector3.up * 10.3f;
                    b.Box(poleWood, poleWood, arm0 - Vector3.Cross(across, Vector3.up) * 0.05f - across * 1.2f + Vector3.down * 0.06f, arm0 + Vector3.Cross(across, Vector3.up) * 0.05f + across * 1.2f + Vector3.up * 0.06f);
                    if (Hash(c, r * 3) < 0.2f) b.Cylinder(Mats.Lit("c.transformer", new Color(0.5f, 0.52f, 0.5f), 0.4f), roof, p + Vector3.up * 8.2f + Vector3.Cross(Vector3.up, across) * 0.35f, 0.3f, 1.1f, 8);
                    if (last is Vector3 q && (q - p).magnitude < 40f)
                        for (int wi = -1; wi <= 1; wi++)
                        {
                            var a = q + Vector3.up * 10.42f + across * (wi * 1.0f);
                            var e = p + Vector3.up * 10.42f + across * (wi * 1.0f);
                            Vector3 prev = a;
                            for (int sgm = 1; sgm <= 5; sgm++)
                            {
                                float t = sgm / 5f;
                                var pt = Vector3.Lerp(a, e, t) + Vector3.down * (4f * t * (1 - t) * 0.6f);
                                dress.At(pt).Beam(wire, prev, pt, 0.035f);
                                prev = pt;
                            }
                        }
                    last = p;
                }
            }
        }

        /// <summary>Parking meters along the downtown kerbs and newspaper boxes at the corners.</summary>
        void Downtown()
        {
            for (int r = 0; r < d.Rows; r++)
                for (int c = 0; c < d.Cols; c++)
                {
                    if (K(c, r) != TileKind.Sidewalk) continue;
                    char inner = '.';
                    Vector3 kerb = Vector3.zero, toRoad = Vector3.zero;
                    Rect(c, r, out float x0, out float z0, out float x1, out float z1);
                    if (Road(c, r + 1)) { kerb = new Vector3((x0 + x1) / 2, Kerb, z0); toRoad = Vector3.back; inner = LU(c, r - 1); }
                    else if (Road(c, r - 1)) { kerb = new Vector3((x0 + x1) / 2, Kerb, z1); toRoad = Vector3.forward; inner = LU(c, r + 1); }
                    else if (Road(c - 1, r)) { kerb = new Vector3(x0, Kerb, (z0 + z1) / 2); toRoad = Vector3.left; inner = LU(c + 1, r); }
                    else if (Road(c + 1, r)) { kerb = new Vector3(x1, Kerb, (z0 + z1) / 2); toRoad = Vector3.right; inner = LU(c - 1, r); }
                    else continue;
                    bool downtown = inner == 'T' || inner == 'D' || inner == 'o' || inner == 'n';
                    if (!downtown) continue;
                    var along = Vector3.Cross(Vector3.up, toRoad);
                    var b = dress.At(kerb);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        var m = kerb - toRoad * 0.55f + along * (i * 3f);
                        b.Cylinder(meterMat, meterMat, m, 0.045f, 1.1f, 6);
                        b.Box(meterMat, meterMat, m + new Vector3(-0.12f, 1.1f, -0.1f), m + new Vector3(0.12f, 1.45f, 0.1f));
                    }
                    if (Hash(c * 5, r * 7) < 0.15f)
                    {
                        var nb = kerb - toRoad * 1.0f + along * 4.2f;
                        for (int i = 0; i < 3; i++)
                        {
                            var m = newsBox[(c + r + i) % newsBox.Length];
                            var p = nb + along * (i * 0.55f);
                            b.Box(m, m, p + new Vector3(-0.23f, 0, -0.2f), p + new Vector3(0.23f, 1.05f, 0.2f));
                        }
                    }
                }
        }

        // MARK: The expressway

        /// <summary>A verge or median tile: guardrails along the carriageway, ice plant and oleanders, and on the
        /// outer verges a sound wall in split-face block.</summary>
        void Verge(MeshBuilder b, int c, int r, float x0, float z0, float x1, float z1, bool median)
        {
            b.AFloor(gnd, x0, z0, x1, z1, 0.12f, median ? CityAtlas.Mulch : CityAtlas.IcePlant, W32);
            var p = props.At(x0 + 5, z0 + 5);
            var vg = veg.At(x0 + 5, z0 + 5);
            void Rail(float z, Vector3 facing)
            {
                p.Box(guardrail, guardrail, new Vector3(x0, 0.45f, z - 0.05f), new Vector3(x1, 0.78f, z + 0.05f));
                for (float x = x0 + 0.5f; x < x1; x += 2f) p.Box(poleWood, poleWood, new Vector3(x - 0.08f, 0, z - 0.08f - facing.z * 0.15f), new Vector3(x + 0.08f, 0.7f, z + 0.08f - facing.z * 0.15f));
            }
            bool hwyN = K(c, r - 1) == TileKind.Highway, hwyS = K(c, r + 1) == TileKind.Highway;
            if (hwyN) Rail(z1 - 0.4f, Vector3.forward);
            if (hwyS) Rail(z0 + 0.4f, Vector3.back);
            if (median)
            {
                for (int i = 0; i < 3; i++)
                {
                    var at = new Vector3(x0 + 1.8f + i * 3.3f, 0.12f, (z0 + z1) / 2 + (Hash(c + i, r) - 0.5f) * 2f);
                    vg.Blob(oleander, at + Vector3.up * 1.2f, new Vector3(1.5f, 1.3f, 1.4f));
                    vg.Blob(oleanderFlower, at + Vector3.up * 1.9f + new Vector3(0.3f, 0, 0.2f), new Vector3(0.9f, 0.5f, 0.8f));
                }
                farVeg.At(x0 + 5, z0 + 5).Box(oleander, oleander, new Vector3(x0, 0, (z0 + z1) / 2 - 1.3f), new Vector3(x1, 2.2f, (z0 + z1) / 2 + 1.3f));
                // Median lights every 40 m: one pole, an arm and a head over each carriageway.
                if (c % 4 == 0)
                {
                    var pole = new Vector3(x0 + 5f, 0.12f, (z0 + z1) / 2);
                    p.Frustum(lampPole, lampPole, pole, 0.18f, 0.1f, 12f, 6);
                    foreach (var dir in new[] { Vector3.forward, Vector3.back })
                    {
                        var head = pole + Vector3.up * 12.2f + dir * 3.2f;
                        p.Beam(lampPole, pole + Vector3.up * 11.8f, head, 0.1f);
                        p.OrientedBox(lampHead, lampPole, head + Vector3.down * 0.15f, new Vector3(0.4f, 0.2f, 0.9f), Quaternion.LookRotation(dir).eulerAngles.y);
                        LampPositions.Add(head + Vector3.down * 0.4f);
                    }
                }
                return;
            }
            // The sound wall stands on the edge away from the expressway.
            bool wallNorth = hwyS;
            float wz = wallNorth ? z1 - 0.35f : z0 + 0.35f;
            var a = new Vector3(x0, 0, wz); var e = new Vector3(x1, 0, wz);
            if (wallNorth) { b.Wall(gnd, a, e, 0f, 4.4f, CityAtlas.Block, C(0.95f, 0.93f, 0.88f), x0, 0f); b.Wall(gnd, e + Vector3.forward * 0.35f, a + Vector3.forward * 0.35f, 0f, 4.4f, CityAtlas.Block, C(0.95f, 0.93f, 0.88f), -x1, 0f); }
            else { b.Wall(gnd, e, a, 0f, 4.4f, CityAtlas.Block, C(0.95f, 0.93f, 0.88f), -x1, 0f); b.Wall(gnd, a + Vector3.back * 0.35f, e + Vector3.back * 0.35f, 0f, 4.4f, CityAtlas.Block, C(0.95f, 0.93f, 0.88f), x0, 0f); }
            p.Box(concrete, concrete, new Vector3(x0, 4.4f, Mathf.Min(wz, wz + (wallNorth ? 0.35f : -0.35f)) - 0.05f), new Vector3(x1, 4.6f, Mathf.Max(wz, wz + (wallNorth ? 0.35f : -0.35f)) + 0.05f));
            solids.Box(new Vector3(x0, 0, Mathf.Min(wz, wz + (wallNorth ? 0.35f : -0.35f))), new Vector3(x1, 4.6f, Mathf.Max(wz, wz + (wallNorth ? 0.35f : -0.35f))));
            far.At(x0 + 5, z0 + 5).Wall(gnd, wallNorth ? a : e, wallNorth ? e : a, 0f, 4.4f, CityAtlas.Block, C(0.95f, 0.93f, 0.88f), 0f, 0f);
            for (int i = 0; i < 2; i++)
            {
                var at = new Vector3(x0 + 2.5f + i * 5f, 0.12f, wallNorth ? z1 - 2.6f : z0 + 2.6f);
                vg.Blob(oleander, at + Vector3.up * 1.4f, new Vector3(1.6f, 1.5f, 1.3f));
                if ((c + i) % 2 == 0) vg.Blob(oleanderFlower, at + Vector3.up * 2.2f, new Vector3(1.0f, 0.5f, 0.8f));
            }
        }

        void Expressway()
        {
            // Overhead guide signs on truss gantries, facing the traffic.
            Gantry(86, true, "g.west", "g.lucero");
            Gantry(55, true, "g.wick", null);
            Gantry(46, false, "g.east", "g.alba");
            Gantry(78, false, "g.marisma", null);
            // Billboards on the south verge, angled to the traffic.
            int ad = 0;
            for (int c = 44; c <= 94; c += 13)
            {
                if (K(c, 49) != TileKind.Fence) continue;
                Rect(c, 49, out float x0, out float z0, out _, out _);
                Billboard(new Vector3(x0 + 5f, 0, z0 + 3f), (ad % 2 == 0) ? -160f : 160f, Ads[ad % Ads.Length]);
                ad++;
            }
            // And two over the boulevard's car parks.
            // And two on the strip malls' roofs, facing the expressway.
            Billboard(new Vector3(790f, 5.6f, (d.Rows - 42) * Tile + 2f), 180f, Ads[(ad + 1) % Ads.Length]);
            Billboard(new Vector3(870f, 5.6f, (d.Rows - 42) * Tile + 2f), 180f, Ads[(ad + 3) % Ads.Length]);
        }

        void Gantry(int col, bool westbound, string main, string exit)
        {
            // Westbound carriageway rows 44-45 (traffic heads -x, signs face +x), eastbound rows 47-48 (signs face -x).
            int rTop = westbound ? 43 : 46, rBot = westbound ? 46 : 49;
            float x = col * Tile + 5f;
            // Posts on the verge and the median, just off the carriageway.
            float zN = (d.Rows - 1 - rTop) * Tile + 2f, zS = (d.Rows - rBot) * Tile - 2f;
            var b = props.At(x, (zN + zS) / 2);
            var post = Mats.Lit("c.gantry", new Color(0.62f, 0.64f, 0.66f), 0.5f, 0.7f);
            b.Box(post, post, new Vector3(x - 0.3f, 0, zN - 0.3f), new Vector3(x + 0.3f, 8.2f, zN + 0.3f));
            b.Box(post, post, new Vector3(x - 0.3f, 0, zS - 0.3f), new Vector3(x + 0.3f, 8.2f, zS + 0.3f));
            b.Box(post, post, new Vector3(x - 0.5f, 7.0f, zS), new Vector3(x + 0.5f, 7.3f, zN));
            b.Box(post, post, new Vector3(x - 0.5f, 8.0f, zS), new Vector3(x + 0.5f, 8.3f, zN));
            for (float z = zS; z < zN; z += 1.2f) b.Beam(post, new Vector3(x, 7.15f, z), new Vector3(x, 8.15f, z + 0.6f), 0.06f);
            var facing = westbound ? Vector3.right : Vector3.left;
            float signH = 3.0f;
            float mid = (zN + zS) / 2;
            Board(b, main, new Vector3(x + facing.x * 0.55f, 7.6f, mid + (exit != null ? (westbound ? 4f : -4f) : 0f)), facing, signH, false);
            if (exit != null) Board(b, exit, new Vector3(x + facing.x * 0.55f, 7.6f, mid + (westbound ? -6f : 6f)), facing, signH, false);
            solids.Box(new Vector3(x - 0.3f, 0, zN - 0.3f), new Vector3(x + 0.3f, 8.2f, zN + 0.3f));
        }

        void Billboard(Vector3 at, float yaw, string ad)
        {
            var b = props.At(at);
            var steel = Mats.Lit("c.billsteel", new Color(0.35f, 0.36f, 0.37f), 0.4f, 0.6f);
            var q = Quaternion.Euler(0, yaw, 0);
            var fwd = q * Vector3.forward;
            var right = q * Vector3.right;
            float y0 = at.y + 9f, w = 13f, h = w / board.Aspect(ad);
            b.Frustum(steel, steel, at, 0.45f, 0.35f, y0 + 1f, 8);
            b.OrientedBox(steel, steel, at + Vector3.up * (y0 - 0.4f) - fwd * 0.4f, new Vector3(w + 0.6f, 0.3f, 1.4f), yaw);
            b.OrientedBox(steel, steel, at + Vector3.up * (y0 - 0.2f) - fwd * 0.3f, new Vector3(w + 0.4f, h + 0.6f, 0.25f), yaw);
            b.Panel(boards, at + Vector3.up * (y0 + h * 0.5f + 0.1f) - fwd * 0.15f, fwd, w, h, board.Uv(ad));
            b.Panel(boards, at + Vector3.up * (y0 + h * 0.5f + 0.1f) - fwd * 0.45f, -fwd, w, h, board.Uv(Ads[(System.Array.IndexOf(Ads, ad) + 4) % Ads.Length]));
            // Two floodlights on arms.
            for (int i = -1; i <= 1; i += 2)
            {
                var arm = at + Vector3.up * (y0 - 0.4f) + right * (i * w * 0.3f);
                b.Beam(steel, arm, arm + fwd * 1.6f + Vector3.down * 0.2f, 0.06f);
                b.OrientedBox(lampHead, steel, arm + fwd * 1.6f + Vector3.down * 0.3f, new Vector3(0.5f, 0.2f, 0.3f), yaw);
            }
            far.At(at).Panel(boards, at + Vector3.up * (y0 + h * 0.5f + 0.1f) - fwd * 0.15f, fwd, w, h, board.Uv(ad));
            SignCount++;
        }

        // MARK: Roadside pieces the lots use

        /// <summary>The car park's painted bays (white stripes) on the lot's open tiles next to `front`.</summary>
        void CarParkLines(int c0, int c1, int r0, int r1, int front)
        {
            const float y = 0.035f;
            for (int k = 1; k <= 3; k++)
            {
                for (int c = c0; c <= c1; c++)
                    for (int r = r0; r <= r1; r++)
                    {
                        int cc = front == 2 ? c0 - k : front == 3 ? c1 + k : c;
                        int rr = front == 0 ? r1 + k : front == 1 ? r0 - k : r;
                        if (front < 2 && r != r0) continue;
                        if (front >= 2 && c != c0) continue;
                        if (K(cc, rr) != TileKind.Alley || LU(cc, rr) != 'P') continue;
                        Rect(cc, rr, out float x0, out float z0, out float x1, out float z1);
                        var b = marks.At(x0 + 5, z0 + 5);
                        // Bays 2.6 m wide, 5.5 m deep, nose to the building; a wheel stop in each.
                        bool alongX = front < 2;
                        if (k != 1) continue;
                        for (float u = 0f; u <= Tile + 0.01f; u += 2.5f)
                        {
                            if (alongX)
                            {
                                float zb = front == 0 ? z1 : z0, zf = front == 0 ? z1 - 5.5f : z0 + 5.5f;
                                b.Floor(line, x0 + u - 0.06f, Mathf.Min(zb, zf), x0 + u + 0.06f, Mathf.Max(zb, zf), y);
                                if (u + 1.25f < Tile) props.At(x0 + u, zb).Box(concrete, concrete, new Vector3(x0 + u + 0.5f, 0.02f, (front == 0 ? z1 - 0.9f : z0 + 0.7f)), new Vector3(x0 + u + 2.0f, 0.15f, (front == 0 ? z1 - 0.7f : z0 + 0.9f)));
                            }
                            else
                            {
                                float xb = front == 3 ? x0 : x1, xf = front == 3 ? x0 + 5.5f : x1 - 5.5f;
                                b.Floor(line, Mathf.Min(xb, xf), z0 + u - 0.06f, Mathf.Max(xb, xf), z0 + u + 0.06f, y);
                            }
                        }
                    }
            }
        }

        void PoleSign(Vector3 at, int front, string name)
        {
            var b = props.At(at);
            var steel = Mats.Lit("c.signsteel", new Color(0.85f, 0.85f, 0.83f), 0.4f);
            b.Box(steel, steel, at + new Vector3(-0.2f, 0, -0.2f), at + new Vector3(0.2f, 7.5f, 0.2f));
            var n = front == 0 ? Vector3.back : front == 1 ? Vector3.forward : front == 2 ? Vector3.left : Vector3.right;
            var side = Vector3.Cross(Vector3.up, n);
            BigSign(b, at + Vector3.up * 7.2f + side * 0.15f, side, name, 1.1f);
            BigSign(b, at + Vector3.up * 7.2f - side * 0.15f, -side, name, 1.1f);
            string[] tenants = { "TAQUERIA LUNA", "DONUT GALAXY", "BOBA BLISS", "SUN CLEANERS" };
            for (int i = 0; i < 2; i++)
            {
                BigSign(b, at + Vector3.up * (5.9f - i * 0.75f) + side * 0.15f, side, tenants[(name.Length + i) % tenants.Length], 0.6f);
                BigSign(b, at + Vector3.up * (5.9f - i * 0.75f) - side * 0.15f, -side, tenants[(name.Length + i + 2) % tenants.Length], 0.6f);
            }
        }

        /// <summary>A tall roadside pylon: name in neon, a starburst (diners) or an arrow and VACANCY (motels).</summary>
        void Pylon(Vector3 at, float height, string name, bool starburst, float yaw, Material neon)
        {
            var b = props.At(at);
            var paint = Mats.Lit("c.pylon", new Color(0.95f, 0.94f, 0.9f), 0.4f);
            b.Box(paint, paint, at + new Vector3(-0.25f, 0, -0.25f), at + new Vector3(0.25f, height, 0.25f));
            var side = Quaternion.Euler(0, yaw + 90f, 0) * Vector3.forward;
            var top = at + Vector3.up * (height - 2.2f);
            BigSign(b, top + side * 0.2f, side, name, 1.3f, flicker: !starburst);
            BigSign(b, top - side * 0.2f, -side, name, 1.3f);
            if (starburst)
            {
                var c = at + Vector3.up * (height + 1.5f);
                for (int k = 0; k < 12; k++)
                {
                    float a = k * Mathf.PI / 6f;
                    var dir = new Vector3(Mathf.Cos(a) * side.x, Mathf.Sin(a), Mathf.Cos(a) * side.z);
                    b.Beam(neon, c, c + dir * (k % 2 == 0 ? 2.2f : 1.4f), 0.12f);
                }
                b.Blob(neon, c, new Vector3(0.5f, 0.5f, 0.5f));
            }
            else
            {
                // An arrow pointing at the lot and the VACANCY panel.
                var p0 = at + Vector3.up * (height - 4.2f);
                b.Beam(neon, p0 + side * 0.25f - Vector3.Cross(Vector3.up, side) * 2.6f, p0 + side * 0.25f + Vector3.Cross(Vector3.up, side) * 0.8f, 0.25f);
                b.Beam(neon, p0 + side * 0.25f + Vector3.Cross(Vector3.up, side) * 0.8f, p0 + side * 0.25f + Vector3.Cross(Vector3.up, side) * 0.1f + Vector3.up * 0.7f, 0.22f);
                b.Beam(neon, p0 + side * 0.25f + Vector3.Cross(Vector3.up, side) * 0.8f, p0 + side * 0.25f + Vector3.Cross(Vector3.up, side) * 0.1f + Vector3.down * 0.7f, 0.22f);
                BigSign(b, at + Vector3.up * (height - 5.6f) + side * 0.2f, side, "VACANCY", 0.7f, flicker: true);
            }
        }

        void PriceSign(Vector3 at, float yaw)
        {
            var b = props.At(at);
            var steel = Mats.Lit("c.signsteel", new Color(0.85f, 0.85f, 0.83f), 0.4f);
            b.Box(steel, steel, at + new Vector3(-0.15f, 0, -0.15f), at + new Vector3(0.15f, 5.5f, 0.15f));
            var side = Quaternion.Euler(0, yaw + 90f, 0) * Vector3.forward;
            Board(b, "price", at + Vector3.up * 5.2f + side * 0.15f, side, 2.6f, false);
            Board(b, "price", at + Vector3.up * 5.2f - side * 0.15f, -side, 2.6f, false);
        }

        void Cart(Vector3 at, float yaw, bool skip = false)
        {
            if (skip) return;
            var b = dress.At(at);
            var q = Quaternion.Euler(0, yaw, 0);
            var f = q * Vector3.forward; var r = q * Vector3.right;
            var basket = at + Vector3.up * 0.55f;
            // Basket frame (wire edges), handle and four little wheels.
            Vector3 P(float x, float y, float z) => basket + r * x + Vector3.up * y + f * z;
            void E(Vector3 a, Vector3 e2) => b.Beam(cartMat, a, e2, 0.025f);
            E(P(-0.28f, 0, -0.45f), P(0.28f, 0, -0.45f)); E(P(-0.28f, 0, 0.4f), P(0.28f, 0, 0.4f));
            E(P(-0.28f, 0, -0.45f), P(-0.28f, 0, 0.4f)); E(P(0.28f, 0, -0.45f), P(0.28f, 0, 0.4f));
            E(P(-0.3f, 0.45f, -0.5f), P(0.3f, 0.45f, -0.5f)); E(P(-0.3f, 0.45f, 0.5f), P(0.3f, 0.45f, 0.5f));
            E(P(-0.3f, 0.45f, -0.5f), P(-0.3f, 0.45f, 0.5f)); E(P(0.3f, 0.45f, -0.5f), P(0.3f, 0.45f, 0.5f));
            for (int i = -1; i <= 1; i += 2) for (int j = -1; j <= 1; j += 2) E(P(i * 0.28f, 0, j * 0.42f), P(i * 0.3f, 0.45f, j * 0.48f));
            E(P(-0.3f, 0.6f, -0.62f), P(0.3f, 0.6f, -0.62f));
            for (int i = -1; i <= 1; i += 2) for (int j = -1; j <= 1; j += 2) { E(P(i * 0.25f, 0, j * 0.4f), P(i * 0.25f, -0.45f, j * 0.4f)); b.Cylinder(sigHousing, null, P(i * 0.25f, -0.55f, j * 0.4f), 0.06f, 0.05f, 6); }
        }

        void CafeTable(Vector3 at, int seed)
        {
            var b = dress.At(at);
            b.Cylinder(metal, metal, at, 0.04f, 0.72f, 6);
            b.Cylinder(Mats.Lit("c.tabletop", new Color(0.85f, 0.84f, 0.8f), 0.5f), metal, at + Vector3.up * 0.72f, 0.4f, 0.04f, 10);
            for (int i = 0; i < 2; i++)
            {
                var c = at + new Vector3(i == 0 ? -0.65f : 0.65f, 0, 0.1f);
                b.Box(metal, metal, c + new Vector3(-0.2f, 0.42f, -0.2f), c + new Vector3(0.2f, 0.46f, 0.2f));
                b.Box(metal, metal, c + new Vector3(i == 0 ? -0.22f : 0.18f, 0.46f, -0.2f), c + new Vector3(i == 0 ? -0.18f : 0.22f, 0.9f, 0.2f));
                for (int k = 0; k < 4; k++) b.Box(metal, null, c + new Vector3(k % 2 == 0 ? -0.18f : 0.16f, 0, k < 2 ? -0.18f : 0.16f), c + new Vector3(k % 2 == 0 ? -0.16f : 0.18f, 0.42f, k < 2 ? -0.16f : 0.18f));
            }
            // A parasol over some of them.
            if (seed % 2 == 0)
            {
                b.Cylinder(metal, null, at + Vector3.up * 0.72f, 0.02f, 1.6f, 6);
                var umb = awnings[seed % awnings.Length];
                var top = at + Vector3.up * 2.4f;
                for (int k = 0; k < 8; k++)
                {
                    float a0 = k * Mathf.PI / 4, a1 = (k + 1) * Mathf.PI / 4;
                    var p0 = at + Vector3.up * 2.0f + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * 1.3f;
                    var p1 = at + Vector3.up * 2.0f + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * 1.3f;
                    QuadFacing(b, umb, top, p1, p0, top, Vector3.up);
                    QuadFacing(b, umb, top, p1, p0, top, Vector3.down);
                }
            }
        }
    }
}
