using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 7 places in Port Aurora (region map, Tools/world/gen_region.py): Paloma Canyon Road and the Gull Point
    /// overlook, the Ember Hill tunnel, the Satellite Diner and Pixel Pier Arcade doors, and the Sundial Beach pitch.
    /// Positions are sim points unless a name says metres. Tile coordinates here are continuous: tile (c, r) spans
    /// columns c..c+1 and rows r..r+1 (rows count from the north edge), so `At(c + 0.5, r + 0.5)` is a tile's centre.
    /// Every name is invented for the game.
    /// </summary>
    public static class Round7Places
    {
        static District D => District.PortAurora;

        /// <summary>A point from continuous tile coordinates (column, row from the north edge).</summary>
        public static Vec2 At(double col, double row) => new Vec2(col * D.TileSize, (D.Rows - row) * D.TileSize);

        /// <summary>A point from world metres (x east, z north), as Unity places things.</summary>
        public static Vec2 Metres(double x, double z) => new Vec2(x * PointsPerMetre, z * PointsPerMetre);

        public const double PointsPerMetre = 12.8;

        // MARK: Ember Hill tunnel

        /// <summary>The Ember Hill tunnel: Ridge Road between Wick Street and Zenith Avenue (columns 52-57) runs under
        /// the hill, its two footpaths (rows 16 and 19) inside with it. A cut-and-cover shell, lit, with a portal at
        /// each end; the street echo treats the whole box as a tunnel.</summary>
        public const int TunnelCol0 = 52, TunnelCol1 = 57, TunnelRow0 = 16, TunnelRow1 = 19;
        public const string TunnelName = "Ember Hill tunnel";

        public static Rect EmberTunnel => D.RectOf(TunnelCol0, TunnelCol1, TunnelRow0, TunnelRow1);

        /// <summary>Every tunnel's footprint (sim points), for the street echo's lookup.</summary>
        public static IReadOnlyList<Rect> EchoTunnels => echoTunnels ??= new[] { EmberTunnel };
        static Rect[] echoTunnels;

        public static bool InTunnel(Vec2 p)
        {
            var list = EchoTunnels;
            for (int i = 0; i < list.Count; i++) if (list[i].Contains(p)) return true;
            return false;
        }

        public static bool InTunnelTile(int col, int row) => col >= TunnelCol0 && col <= TunnelCol1 && row >= TunnelRow0 && row <= TunnelRow1;

        // MARK: Diner and arcade

        public const string DinerName = "Satellite Diner";
        /// <summary>The Satellite Diner's door, on its car-park side (Brisa Boulevard).</summary>
        public static Vec2 DinerDoor => At(87.15, 32.5);
        /// <summary>Eating in at the diner heals this much more than the same food from a street vendor.</summary>
        public const double DinerEatInHealMultiplier = 1.5;

        public const string ArcadeName = "Pixel Pier Arcade";
        /// <summary>The arcade's beach shack fronts (column 101) and its door on the Sundial boardwalk.</summary>
        public const int ArcadeCol = 101, ArcadeRow0 = 44, ArcadeRow1 = 45;
        public static Vec2 ArcadeDoor => At(102.1, 45.0);

        public static bool IsArcadeTile(int col, int row) => col == ArcadeCol && row >= ArcadeRow0 && row <= ArcadeRow1;

        // MARK: Sundial Beach pitch

        /// <summary>The small-sided pitch on the sand between the pier and the skate plaza (32 x 18 m, goals at the west
        /// and east ends), and a beach volleyball court beside it. World metres: x 1035-1067, z 221-239.</summary>
        public const double PitchX0 = 1035, PitchX1 = 1067, PitchZ0 = 221, PitchZ1 = 239;
        public const double VolleyX0 = 1072, VolleyX1 = 1088, VolleyZ0 = 226, VolleyZ1 = 234;
        public const double GoalWidthMetres = 5.0, GoalHeightMetres = 2.0;

        public static Rect Pitch => new Rect(PitchX0 * PointsPerMetre, PitchZ0 * PointsPerMetre, (PitchX1 - PitchX0) * PointsPerMetre, (PitchZ1 - PitchZ0) * PointsPerMetre);
        public static Rect VolleyCourt => new Rect(VolleyX0 * PointsPerMetre, VolleyZ0 * PointsPerMetre, (VolleyX1 - VolleyX0) * PointsPerMetre, (VolleyZ1 - VolleyZ0) * PointsPerMetre);

        /// <summary>Named points for the street-soccer game (sim points, on the sand): "pitch_center", "goal_a" (west goal
        /// mouth), "goal_b" (east), "penalty_spot" (in front of goal_a), "penalty_spot_b", "corner_a1", "corner_a2",
        /// "corner_b1", "corner_b2", and the volleyball court's "volley_net", "volley_a", "volley_b".</summary>
        public static IReadOnlyDictionary<string, Vec2> PitchPoints => pitchPoints ??= MakePitchPoints();
        static Dictionary<string, Vec2> pitchPoints;

        static Dictionary<string, Vec2> MakePitchPoints()
        {
            double zc = (PitchZ0 + PitchZ1) * 0.5, vz = (VolleyZ0 + VolleyZ1) * 0.5;
            return new Dictionary<string, Vec2>
            {
                ["pitch_center"] = Metres((PitchX0 + PitchX1) * 0.5, zc),
                ["goal_a"] = Metres(PitchX0, zc),
                ["goal_b"] = Metres(PitchX1, zc),
                ["penalty_spot"] = Metres(PitchX0 + 6, zc),
                ["penalty_spot_b"] = Metres(PitchX1 - 6, zc),
                ["corner_a1"] = Metres(PitchX0, PitchZ0), ["corner_a2"] = Metres(PitchX0, PitchZ1),
                ["corner_b1"] = Metres(PitchX1, PitchZ0), ["corner_b2"] = Metres(PitchX1, PitchZ1),
                ["volley_net"] = Metres((VolleyX0 + VolleyX1) * 0.5, vz),
                ["volley_a"] = Metres(VolleyX0 + 3, vz),
                ["volley_b"] = Metres(VolleyX1 - 3, vz),
            };
        }

        public static bool OnPitchOrCourt(double xMetres, double zMetres, double margin = 1.5) =>
            xMetres > PitchX0 - margin && xMetres < VolleyX1 + margin && zMetres > Math.Min(PitchZ0, VolleyZ0) - margin && zMetres < Math.Max(PitchZ1, VolleyZ1) + margin;
    }

    /// <summary>
    /// Paloma Canyon Road: a two-lane serpentine that leaves the east end of Crest Road, climbs onto the Gull Point
    /// headland and winds down past the overlook car park to Tidewater Drive at Overlook Street. The sim is flat, so
    /// the road's rise and fall is a height the views add (`HeightAt`, metres): 0 at both ends, a 4.5 m crest early on,
    /// then a long descent through the hairpins (the downhill time trial).
    /// </summary>
    public static class Canyon
    {
        public const string Name = "Paloma Canyon Road";
        public const string OverlookName = "Gull Point overlook";
        public const string TrialName = "Paloma Canyon descent";

        /// <summary>The road's tile blocks (columns c0..c1, rows r0..r1), in driving order; the same as gen_region.py.</summary>
        public static readonly (int c0, int c1, int r0, int r1)[] Segments =
        {
            (100, 107, 1, 2), (106, 107, 1, 10), (102, 107, 9, 10), (102, 103, 9, 18),
            (102, 107, 17, 18), (106, 107, 17, 26), (100, 107, 25, 26),
        };

        /// <summary>The overlook car park on the cliff edge (columns 104-109, rows 12-14).</summary>
        public static readonly (int c0, int c1, int r0, int r1) Overlook = (104, 109, 12, 14);

        /// <summary>The centre line, in continuous tile coordinates (column, row), from Crest Road to Tidewater Drive.</summary>
        public static readonly (double c, double r)[] Line =
        {
            (100, 2), (107, 2), (107, 10), (103, 10), (103, 18), (107, 18), (107, 26), (100, 26),
        };

        public const double CrestHeight = 4.5;      // metres
        public const double CrestAlong = 85;        // metres along the line
        /// <summary>Both ends stay flat for this long (metres) so the road meets the streets level.</summary>
        public const double FlatEnds = 10;

        static double[] lineS;

        /// <summary>Metres along the line at each vertex.</summary>
        static double[] LineS
        {
            get
            {
                if (lineS != null) return lineS;
                var s = new double[Line.Length];
                for (int i = 1; i < Line.Length; i++)
                    s[i] = s[i - 1] + Math.Sqrt(Sq(Line[i].c - Line[i - 1].c) + Sq(Line[i].r - Line[i - 1].r)) * 10.0;
                return lineS = s;
            }
        }

        static double Sq(double x) => x * x;

        /// <summary>The road's length along its centre line (metres).</summary>
        public static double Length => LineS[LineS.Length - 1];

        static double Smooth(double t) { t = Math.Min(1, Math.Max(0, t)); return t * t * (3 - 2 * t); }

        /// <summary>The road's height (metres) at `s` metres along the line.</summary>
        public static double HeightAlong(double s)
        {
            double L = Length;
            if (s <= FlatEnds || s >= L - FlatEnds) return 0;
            if (s <= CrestAlong) return CrestHeight * Smooth((s - FlatEnds) / (CrestAlong - FlatEnds));
            return CrestHeight * (1 - Smooth((s - CrestAlong) / (L - FlatEnds - CrestAlong)));
        }

        /// <summary>Metres along the line of the centre-line point nearest (col, row).</summary>
        public static double Along(double col, double row)
        {
            var s = LineS;
            double best = double.MaxValue, bestS = 0;
            for (int i = 1; i < Line.Length; i++)
            {
                double ax = Line[i - 1].c, ay = Line[i - 1].r, bx = Line[i].c, by = Line[i].r;
                double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
                double t = len2 > 0 ? Math.Min(1, Math.Max(0, ((col - ax) * dx + (row - ay) * dy) / len2)) : 0;
                double px = ax + dx * t, py = ay + dy * t;
                double dd = Sq(col - px) + Sq(row - py);
                if (dd < best - 1e-9) { best = dd; bestS = s[i - 1] + (s[i] - s[i - 1]) * t; }
            }
            return bestS;
        }

        /// <summary>The centre-line point (sim) and heading (radians, sim) `s` metres along the line.</summary>
        public static Vec2 PointAt(double s, out double heading)
        {
            var ls = LineS;
            s = Math.Min(Length, Math.Max(0, s));
            for (int i = 1; i < Line.Length; i++)
            {
                if (s > ls[i] && i < Line.Length - 1) continue;
                double t = ls[i] > ls[i - 1] ? (s - ls[i - 1]) / (ls[i] - ls[i - 1]) : 0;
                double c = Line[i - 1].c + (Line[i].c - Line[i - 1].c) * t, r = Line[i - 1].r + (Line[i].r - Line[i - 1].r) * t;
                // Rows grow southward, sim y northward.
                heading = Math.Atan2(-(Line[i].r - Line[i - 1].r), Line[i].c - Line[i - 1].c);
                return Round7Places.At(c, r);
            }
            heading = 0;
            return Round7Places.At(Line[0].c, Line[0].r);
        }

        public static bool IsRoadTile(int col, int row)
        {
            foreach (var g in Segments) if (col >= g.c0 && col <= g.c1 && row >= g.r0 && row <= g.r1) return true;
            return false;
        }

        public static bool IsOverlookTile(int col, int row) => col >= Overlook.c0 && col <= Overlook.c1 && row >= Overlook.r0 && row <= Overlook.r1;

        /// <summary>The headland's cut rock (solid; drawn as slopes by the canyon renderer): columns 101-109, rows 1-26.</summary>
        public static bool IsRockTile(int col, int row) => col >= 101 && col <= 109 && row >= 1 && row <= 26 && !IsRoadTile(col, row) && !IsOverlookTile(col, row);

        // Tile heights for a box round the headland (columns 96-111, rows 0-27): the road and the car park by the
        // line, the rock by its nearest road tile (so a car's corners blend at the edge), everything else 0.
        const int BoxC0 = 96, BoxC1 = 111, BoxR0 = 0, BoxR1 = 27;
        static double[] tileH;
        static bool[] tileCanyon;

        static void EnsureTiles()
        {
            if (tileH != null) return;
            int w = BoxC1 - BoxC0 + 1, h = BoxR1 - BoxR0 + 1;
            var hh = new double[w * h];
            var can = new bool[w * h];
            double lot = HeightAlong(Along(103.0, (Overlook.r0 + Overlook.r1 + 1) * 0.5));
            for (int r = BoxR0; r <= BoxR1; r++)
                for (int c = BoxC0; c <= BoxC1; c++)
                {
                    int i = (r - BoxR0) * w + (c - BoxC0);
                    if (IsRoadTile(c, r)) { hh[i] = HeightAlong(Along(c + 0.5, r + 0.5)); can[i] = true; }
                    else if (IsOverlookTile(c, r)) { hh[i] = lot; can[i] = true; }
                }
            // Rock: the nearest road or car-park tile's height.
            for (int r = BoxR0; r <= BoxR1; r++)
                for (int c = BoxC0; c <= BoxC1; c++)
                {
                    if (!IsRockTile(c, r)) continue;
                    double best = double.MaxValue, val = 0;
                    for (int rr = BoxR0; rr <= BoxR1; rr++)
                        for (int cc = BoxC0; cc <= BoxC1; cc++)
                        {
                            int j = (rr - BoxR0) * w + (cc - BoxC0);
                            if (!can[j]) continue;
                            double dd = Sq(cc - c) + Sq(rr - r);
                            if (dd < best) { best = dd; val = hh[j]; }
                        }
                    hh[(r - BoxR0) * w + (c - BoxC0)] = val;
                }
            tileCanyon = can;
            tileH = hh;
        }

        static double TileH(int c, int r)
        {
            if (c < BoxC0 || c > BoxC1 || r < BoxR0 || r > BoxR1) return 0;
            EnsureTiles();
            return tileH[(r - BoxR0) * (BoxC1 - BoxC0 + 1) + (c - BoxC0)];
        }

        /// <summary>The overlook car park's height (metres).</summary>
        public static double OverlookHeight => TileH(Overlook.c0, Overlook.r0);

        /// <summary>
        /// The ground's height (metres) under a sim point on the canyon road or the overlook (smooth across tiles); 0
        /// anywhere else. Vehicles and people on the road are drawn this much higher.
        /// </summary>
        public static double HeightAt(Vec2 p, District d = null)
        {
            d ??= District.PortAurora;
            double u = p.X / d.TileSize, v = d.Rows - p.Y / d.TileSize;
            // Quick reject: outside the headland box.
            if (u < 99 || u > 111 || v < 0 || v > 27) return 0;
            int tc = (int)Math.Floor(u), tr = (int)Math.Floor(v);
            if (!IsRoadTile(tc, tr) && !IsOverlookTile(tc, tr) && !IsRockTile(tc, tr)) return 0;
            double cu = u - 0.5, cv = v - 0.5;
            int i0 = (int)Math.Floor(cu), j0 = (int)Math.Floor(cv);
            double fx = cu - i0, fy = cv - j0;
            double h00 = TileH(i0, j0), h10 = TileH(i0 + 1, j0), h01 = TileH(i0, j0 + 1), h11 = TileH(i0 + 1, j0 + 1);
            return (h00 * (1 - fx) + h10 * fx) * (1 - fy) + (h01 * (1 - fx) + h11 * fx) * fy;
        }

        /// <summary>The downhill time trial's gates: the start just past the crest, five checkpoints down the hairpins,
        /// the finish before Tidewater Drive. Each spans the road (radius 1.3 tiles).</summary>
        public static IReadOnlyList<CourseGate> TrialGates => trialGates ??= MakeGates();
        static CourseGate[] trialGates;

        static CourseGate[] MakeGates()
        {
            double[] s = { CrestAlong + 12, 170, 230, 290, 350, 400, Length - 18 };
            string[] names = { "Start", "Cliff hairpin", "Overlook bend", "Middle hairpin", "Sea wall", "Last bend", "Finish" };
            var g = new CourseGate[s.Length];
            for (int i = 0; i < s.Length; i++) g[i] = new CourseGate(names[i], PointAt(s[i], out _), 1.3 * 128);
            return g;
        }

        /// <summary>Street names for the straight runs (StreetName covers rows or columns), all "Paloma Canyon Road".</summary>
        public static IEnumerable<StreetName> StreetNames()
        {
            foreach (var g in Segments)
            {
                bool horizontal = g.r1 - g.r0 == 1 && g.c1 - g.c0 > 1;
                if (horizontal) yield return new StreetName(Name, true, g.r0, g.c0, g.c1);
                else yield return new StreetName(Name, false, g.c0, g.r0, g.r1);
            }
        }
    }
}
