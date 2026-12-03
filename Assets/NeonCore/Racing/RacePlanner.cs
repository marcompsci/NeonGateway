using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Side missions with big money (round 10 phase 24).</summary>
    public enum SideRaceKind { None, Sponsor, Grudge, Escort }

    /// <summary>One race, ready to run: road, field, stakes.</summary>
    public sealed class RaceDef
    {
        public string Id = "";
        public RaceKind Kind;
        public string Name = "";
        /// <summary>RaceRegions index.</summary>
        public int Region;
        /// <summary>The state road it mostly runs on ("Coastline Highway"...), or the town.</summary>
        public string Road = "";
        public RaceRoute Route;
        public int Laps = 1;
        public RaceStake Stake = RaceStake.Cash;
        /// <summary>Each racer's stake (in-game cash only).</summary>
        public int Wager;
        public int EntryFee;
        /// <summary>Paid by the meet / sponsor on top of the wagers (1st 60%, 2nd 25%, 3rd 15%).</summary>
        public int Purse;
        public bool StandingStart = true;
        /// <summary>Police take an interest (highway runs, big wagers, the State Race).</summary>
        public bool Heat;
        public SideRaceKind Side;
        public string Sponsor;
        /// <summary>Sponsor condition: at most this many hard hits (-1 = none), or must win.</summary>
        public int MaxHits = -1;
        public int SponsorPay;
        /// <summary>Escort: the client's car.</summary>
        public VehicleID ClientCar = VehicleID.Seabreeze;
        public readonly List<RacerProfile> Field = new List<RacerProfile>();
        /// <summary>A rival this race is about (grudge / challenge).</summary>
        public string RivalId;

        public int TotalCheckpoints => Route == null ? 0 : Route.Checkpoints.Count * Math.Max(1, Laps);
        public double TotalLength => Route == null ? 0 : Route.Length * Math.Max(1, Laps);
        public bool ScoredByDrift => Kind == RaceKind.Drift;
        public double KmLength => TotalLength / (1000 * 12.8);
    }

    /// <summary>Makes race definitions from the real state roads and anchors. Deterministic for a seed.</summary>
    public static class RacePlanner
    {
        public const double PointsPerKm = 12800;
        /// <summary>A drag strip: a quarter mile.</summary>
        public const double DragLength = 402 * 12.8;
        /// <summary>The coast run (GameCenter "coastRun"): this stretch of the Coastline Highway (km along the road).</summary>
        public const double CoastFromKm = 2.0, CoastToKm = 8.5;

        public static string KindName(RaceKind k)
        {
            switch (k)
            {
                case RaceKind.Sprint: return "Sprint";
                case RaceKind.Circuit: return "Circuit";
                case RaceKind.Highway: return "Highway run";
                case RaceKind.Drag: return "Drag";
                case RaceKind.Drift: return "Drift battle";
                case RaceKind.MountainPass: return "Mountain pass";
                case RaceKind.CoastRun: return "Coast run";
                case RaceKind.StateRace: return "State Race";
                case RaceKind.Escort: return "Escort run";
            }
            return k.ToString();
        }

        static double HalfWidthFor(RaceKind k) => k == RaceKind.Highway || k == RaceKind.CoastRun || k == RaceKind.StateRace || k == RaceKind.Drag ? 110 : 60;

        static RaceDef Make(RaceKind kind, int region, List<Vec2> pts, bool loop, string road, string id)
        {
            if (pts == null || pts.Count < 2) return null;
            var def = new RaceDef { Kind = kind, Region = region, Road = road ?? "", Id = id };
            def.Route = new RaceRoute(pts, loop, kind == RaceKind.Drag ? 1e9 : kind == RaceKind.StateRace ? 14000 : 5200);
            def.Route.HalfWidth = HalfWidthFor(kind);
            if (def.Route.Length < 1000) return null;
            // No doubling back on itself (a waypoint at a dead end): racers would meet head-on.
            bool realRoad = kind == RaceKind.CoastRun || kind == RaceKind.MountainPass || kind == RaceKind.Drag;
            if (!realRoad && def.Route.MaxTurn(260) > 2.4) return null;
            def.Name = KindName(kind) + (string.IsNullOrEmpty(road) ? "" : ": " + road);
            return def;
        }

        /// <summary>
        /// A challenge from a racer who pulled alongside: from where the player is, a sprint (or a highway run on a
        /// highway) to somewhere 2-6 km on along the way they're heading. Null if no road fits.
        /// </summary>
        /// <param name="leadIn">Round 11: how far the cars will roll during the countdown (points). The race starts with a
        /// straight run up the street that far (as far as the road goes), so the first corner isn't already behind them at
        /// GO - a corner planned at the spot where RACE was pressed was ~50 m back by the time the lights went green.</param>
        public static RaceDef Challenge(District d, Vec2 from, double heading, ulong seed, double leadIn = 0)
        {
            var origin = from;
            double run = 0;
            var fw = Vec2.Unit(heading);
            for (double x = 64; x <= leadIn; x += 64) { if (!Drivable(d.Tile(origin + fw * x))) break; run = x; }
            from = origin + fw * run;
            // Off the road (a lot, a forecourt) any way out is fine; on a street the race must leave the way we face.
            bool onRoad = Drivable(d.Tile(origin));
            var rng = new SplitMix64(seed + 0xC4A1UL);
            bool onHighway = d.Tile(from) == TileKind.Highway || d.Tile(from) == TileKind.Bridge;
            int region = RaceRegions.At(from).Index;
            bool inCity = District.PortAurora.Bounds.Contains(from);
            for (int attempt = 0; attempt < 12; attempt++)
            {
                double km = inCity ? 1.4 + RaceMath.Next01(ref rng) * 1.2 : 2.5 + RaceMath.Next01(ref rng) * 3.5;
                double turn = (attempt % 2 == 0 ? 1 : -1) * (attempt / 2) * 0.45 + (RaceMath.Next01(ref rng) - 0.5) * 0.3;
                var to = from + Vec2.Unit(heading + turn) * (km * PointsPerKm);
                var snapped = GpsRoute.Snap(d, to);
                if (snapped == null) continue;
                var pts = LeadIn(RaceRoutes.Between(d, from, snapped.Value), origin, run);
                if (pts == null) continue;
                double len = StateGps.Length(pts);
                if (len < 0.9 * PointsPerKm || len > 9 * PointsPerKm) continue;
                var def = Make(onHighway ? RaceKind.Highway : RaceKind.Sprint, region, pts, false, d.NeighborhoodName(snapped.Value), "challenge");
                if (def == null || (onRoad && !StartsAhead(def.Route, heading))) continue;
                def.Name = (onHighway ? "Highway run to " : "Sprint to ") + (d.NeighborhoodName(snapped.Value) ?? "the next town");
                def.StandingStart = false;
                def.Heat = onHighway;
                return def;
            }
            // Round 10 integration: Port Aurora is only ~1.2 × 0.6 km, so a 1.4 km+ finish straight ahead usually lands
            // off the map or across the bay. Before giving up, try shorter sprints in any direction.
            for (int attempt = 0; attempt < 16; attempt++)
            {
                double km = 0.6 + RaceMath.Next01(ref rng) * 0.6;
                double ang = heading + attempt * (Math.PI * 2 / 16) + (RaceMath.Next01(ref rng) - 0.5) * 0.3;
                var to = from + Vec2.Unit(ang) * (km * PointsPerKm);
                var snapped = GpsRoute.Snap(d, to);
                if (snapped == null) continue;
                var pts = LeadIn(RaceRoutes.Between(d, from, snapped.Value), origin, run);
                if (pts == null) continue;
                double len = StateGps.Length(pts);
                if (len < 0.5 * PointsPerKm || len > 9 * PointsPerKm) continue;
                var def = Make(RaceKind.Sprint, region, pts, false, d.NeighborhoodName(snapped.Value), "challenge");
                if (def == null || (onRoad && !StartsAhead(def.Route, heading))) continue;
                def.Name = "Sprint to " + (d.NeighborhoodName(snapped.Value) ?? "the next block");
                def.StandingStart = false;
                def.Heat = false;
                return def;
            }
            // Round 11: still nothing that leaves the way we're facing - go through a point up the street ahead first (the
            // tile router likes to turn round at once when the finish is behind a block).
            Vec2? ahead = null;
            for (int k = 6; k >= 2 && ahead == null; k--)
            {
                var q = from + Vec2.Unit(heading) * (k * d.TileSize);
                bool road = true;
                for (int j = 1; j <= k && road; j++) road = Drivable(d.Tile(from + Vec2.Unit(heading) * (j * d.TileSize)));
                if (road) ahead = d.Center(d.Coord(q));
            }
            if (ahead == null || !onRoad) return null;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                double km = 0.7 + RaceMath.Next01(ref rng) * 1.0;
                double ang = heading + (attempt % 2 == 0 ? 1 : -1) * (attempt / 2) * (Math.PI / 8);
                var snapped = GpsRoute.Snap(d, from + Vec2.Unit(ang) * (km * PointsPerKm));
                if (snapped == null) continue;
                var pts = LeadIn(RaceRoutes.Through(d, new[] { from, ahead.Value, snapped.Value }), origin, run);
                if (pts == null) continue;
                double len = StateGps.Length(pts);
                if (len < 0.5 * PointsPerKm || len > 9 * PointsPerKm) continue;
                var def = Make(RaceKind.Sprint, region, pts, false, d.NeighborhoodName(snapped.Value), "challenge");
                if (def == null || (onRoad && !StartsAhead(def.Route, heading))) continue;
                def.Name = "Sprint to " + (d.NeighborhoodName(snapped.Value) ?? "the next block");
                def.StandingStart = false;
                def.Heat = false;
                return def;
            }
            return null;
        }

        /// <summary>
        /// Round 11: a rolling start only works if the road leaves the way both cars are already going. A route that began
        /// with a U-turn (the any-direction fallback often picked one) left the AI racer three-point-turning against the
        /// kerb at GO (~60 m in 14 s in game). True when the first ~25 m run within ~55° of `heading` and never against it.
        /// </summary>
        public static bool StartsAhead(RaceRoute route, double heading)
        {
            if (route == null || route.Length < 200) return false;
            var f = Vec2.Unit(heading);
            var p0 = route.PointAt(0);
            var lead = route.PointAt(Math.Min(route.Length, 320)) - p0;
            if (lead.Length < 1 || lead.Dot(f) / lead.Length < 0.57) return false;
            for (double a = 64; a <= 320 && a < route.Length; a += 64) if (route.DirAt(a).Dot(f) < 0) return false;
            return true;
        }

        /// <summary>
        /// Round 11: where a challenger appears - behind the player (30-65 m back), in the next lane or the player's own,
        /// on road (not grass or a pavement it would have to bump off), with nothing parked or queued between there and
        /// the player's car. Null when nowhere fits (the game tries again later).
        /// </summary>
        public static Vec2? ChallengerSpot(District d, IReadOnlyList<CityVehicle> vehicles, VehicleState me, int mine)
        {
            var f = me.Forward;
            var r = me.Right;
            for (int k = 0; k < 6; k++)
                foreach (double lane in LaneOffsets)
                {
                    var p = me.Position - f * (380 + k * 90) + r * lane;
                    if (!Drivable(d.Tile(p)) || d.SolidsNear(p, 24).Count > 0) continue;
                    bool clear = true;
                    // The run up to the player: road all the way, no car within a lane's width of the line.
                    for (double t = 0; t <= 1 && clear; t += 0.125)
                    {
                        var q = p + (me.Position + r * lane - p) * t;
                        if (!Drivable(d.Tile(q))) clear = false;
                    }
                    for (int i = 0; i < vehicles.Count && clear; i++)
                    {
                        if (i == mine || vehicles[i].Retired) continue;
                        var rel = vehicles[i].State.Position - p;
                        double along = rel.Dot(f), across = rel.Dot(r);
                        if (along > -90 && along < (me.Position - p).Dot(f) + 60 && Math.Abs(across) < 44) clear = false;
                    }
                    if (clear) return p;
                }
            return null;
        }

        static List<Vec2> LeadIn(List<Vec2> pts, Vec2 origin, double run)
        {
            if (pts == null || pts.Count == 0 || run < 64) return pts;
            pts.Insert(0, origin);
            return pts;
        }

        static readonly double[] LaneOffsets = { 62, 0, -62 };
        static bool Drivable(TileKind k) => k == TileKind.Road || k == TileKind.Highway || k == TileKind.Bridge;

        /// <summary>A race at a meet anchor (night meets list three or four of these).</summary>
        public static RaceDef AtMeet(District d, StateAnchor meet, RaceKind kind, ulong seed)
        {
            var rng = new SplitMix64(seed * 31 + (ulong)kind * 977 + 5);
            int region = RaceRegions.ForName(meet.Region).Index;
            var start = meet.Position;
            string id = "meet." + meet.Index + "." + kind.ToString().ToLowerInvariant();
            switch (kind)
            {
                case RaceKind.CoastRun:
                {
                    var pts = RaceRoutes.AlongRoad("Coastline Highway", CoastFromKm, CoastToKm);
                    var def = Make(kind, RaceRegions.ByKey("coast").Index, pts, false, "Coastline Highway", "coastrun");
                    if (def != null) { def.Name = "The Coast Run"; def.Heat = true; }
                    return def;
                }
                case RaceKind.MountainPass:
                {
                    string road = RaceMath.Next01(ref rng) < 0.5 ? "Grizzly Pass Highway" : "Granite Pass Road";
                    var pts = RaceRoutes.AlongRoad(road, 0, RaceRoutes.RoadLengthKm(road));
                    var def = Make(kind, RaceRegions.ByKey("mountains").Index, pts, false, road, "pass." + (road == "Grizzly Pass Highway" ? "grizzly" : "granite"));
                    return def;
                }
                case RaceKind.Drag:
                {
                    var strip = FindStraight(start, 0.45, 4.0);
                    if (strip == null) return null;
                    var def = Make(kind, region, strip.Value.pts, false, strip.Value.road, id);
                    if (def != null) def.Name = "Drag: " + strip.Value.road;
                    return def;
                }
                case RaceKind.Highway:
                {
                    var hw = NearestHighway(start, 4.0, out string road, out double alongKm);
                    if (hw == null) return null;
                    double len = hw.Line.Length;
                    double a = alongKm, b = alongKm + 6.0 > len ? Math.Max(0, alongKm - 6.0) : alongKm + 6.0;
                    var section = RaceRoutes.AlongRoad(road, a, b);
                    var lead = RaceRoutes.Between(d, start, section[0]);
                    if (lead != null && lead.Count > 1) { lead.RemoveAt(lead.Count - 1); lead.AddRange(section); section = lead; }
                    var def = Make(kind, region, section, false, road, id);
                    if (def != null) def.Heat = true;
                    return def;
                }
                case RaceKind.Circuit:
                case RaceKind.Drift:
                {
                    // A loop through two points about a kilometre out (drift battles are one lap, circuits two), starting on
                    // the road outside the meet (not in its lot: in and out of one gate would be a U-turn).
                    var onRoad = RoadNear(d, start);
                    if (onRoad != null) start = onRoad.Value;
                    double baseAng = RaceMath.Next01(ref rng) * Math.PI * 2;
                    for (int attempt = 0; attempt < 24; attempt++)
                    {
                        double ang = baseAng + attempt * 0.55;
                        double r = (kind == RaceKind.Drift ? 0.55 : 0.9) * PointsPerKm * (0.8 + 0.4 * RaceMath.Next01(ref rng));
                        var p1 = GpsRoute.Snap(d, start + Vec2.Unit(ang) * r);
                        var p2 = GpsRoute.Snap(d, start + Vec2.Unit(ang + 1.6) * r);
                        if (p1 == null || p2 == null) continue;
                        var pts = RaceRoutes.Through(d, new[] { start, p1.Value, p2.Value, start });
                        if (pts == null) continue;
                        double len = StateGps.Length(pts);
                        if (len < 1.2 * PointsPerKm || len > 8 * PointsPerKm) continue;
                        var def = Make(kind, region, pts, true, meet.Name, id);
                        if (def == null) continue;
                        def.Laps = kind == RaceKind.Circuit ? 2 : 1;
                        def.Name = KindName(kind) + ": " + meet.Name;
                        return def;
                    }
                    return null;
                }
                default:
                {
                    // Sprint: to another named place 1.5-6 km away (straight line), at most 9 km by road.
                    var places = StateAnchors.Everything();
                    var near = new List<StateAnchor>();
                    foreach (var pl in places)
                    {
                        double dist = (pl.Position - start).Length;
                        if (dist >= 1.5 * PointsPerKm && dist <= 6 * PointsPerKm) near.Add(pl);
                    }
                    for (int attempt = 0; attempt < 10 && near.Count > 0; attempt++)
                    {
                        int pick = (int)(rng.Next() % (ulong)near.Count);
                        var to = near[pick];
                        near.RemoveAt(pick);
                        var pts = RaceRoutes.Between(d, start, to.Position);
                        if (pts == null) continue;
                        double len = StateGps.Length(pts);
                        if (len > 9 * PointsPerKm) continue;
                        var def = Make(RaceKind.Sprint, region, pts, false, to.Name, id);
                        if (def == null) continue;
                        def.Name = "Sprint to " + to.Name;
                        return def;
                    }
                    return null;
                }
            }
        }

        /// <summary>The State Race: from Port Aurora's meet across the bay, up the East Bay, through the valley and over the
        /// Grizzly Pass. Its field is the best racer of every region.</summary>
        public static RaceDef StateRace(District d)
        {
            var start = StateAnchors.Get(AnchorKind.RaceMeet, 0).Position;
            var stops = new List<Vec2>
            {
                start,
                SolaraFrame.ToSim(2.45, -0.19),   // over the Tidegate Bridge
                SolaraFrame.ToSim(3.2, 2.8),      // up the Eastshore Freeway
                SolaraFrame.ToSim(4.3, 5.6),      // into the valley
                SolaraFrame.ToSim(7.7, 6.2),      // the Grizzly Pass
                SolaraFrame.ToSim(8.42, 5.35),
            };
            var pts = RaceRoutes.Through(d, stops);
            var def = Make(RaceKind.StateRace, RaceRegions.ByKey("mountains").Index, pts, false, "Solara", "staterace");
            if (def == null) return null;
            def.Name = "The State Race";
            def.Heat = true;
            def.Stake = RaceStake.Status;
            def.Purse = 60000;
            def.StandingStart = true;
            def.Field.Clear();
            foreach (var r in StateField()) def.Field.Add(r);
            return def;
        }

        /// <summary>The best racer of each region (the State Race field).</summary>
        public static List<RacerProfile> StateField()
        {
            var list = new List<RacerProfile>();
            var tmp = new List<RacerProfile>();
            for (int r = 0; r < RaceRegions.All.Length; r++)
            {
                RaceRoster.OfRegion(r, tmp);
                if (tmp.Count > 0) list.Add(tmp[0]);
            }
            return list;
        }

        /// <summary>An escort run: from one meet to a meet in another region.</summary>
        public static RaceDef Escort(District d, StateAnchor from, StateAnchor to, VehicleID client)
        {
            var pts = RaceRoutes.Between(d, from.Position, to.Position);
            var def = Make(RaceKind.Escort, RaceRegions.ForName(from.Region).Index, pts, false, to.Name, "escort." + from.Index + "." + to.Index);
            if (def == null) return null;
            def.Name = "Escort to " + to.Name;
            def.Side = SideRaceKind.Escort;
            def.ClientCar = client;
            def.Stake = RaceStake.Cash;
            def.StandingStart = false;
            return def;
        }

        /// <summary>The nearest road or highway tile centre to `p` (within ~60 m), or null.</summary>
        public static Vec2? RoadNear(District d, Vec2 p)
        {
            var c = d.Coord(p);
            for (int r = 0; r <= 6; r++)
            {
                Vec2? best = null; double bd = double.MaxValue;
                for (int dr = -r; dr <= r; dr++)
                    for (int dc = -r; dc <= r; dc++)
                    {
                        if (Math.Abs(dr) != r && Math.Abs(dc) != r) continue;
                        var tc = new TileCoord(c.Col + dc, c.Row + dr);
                        var k = d.Tile(tc);
                        if (k != TileKind.Road && k != TileKind.Highway && k != TileKind.Bridge) continue;
                        var q = d.Center(tc);
                        double dist = (q - p).Length;
                        if (dist < bd) { bd = dist; best = q; }
                    }
                if (best != null) return best;
            }
            return null;
        }

        /// <summary>The nearest highway / interstate within `capKm` of a sim point.</summary>
        public static StateRoad NearestHighway(Vec2 sim, double capKm, out string name, out double alongKm)
        {
            name = null; alongKm = 0;
            var g = SolaraFrame.ToGeo(sim);
            StateRoad best = null; double bd = double.MaxValue;
            foreach (var r in SolaraRoads.Net.Roads)
            {
                if (!r.IsHighway || r.Line.Length < 3 || !r.Line.BoxNear(g.X, g.Y, capKm)) continue;
                double dist = r.Line.Distance(g.X, g.Y, out double along, capKm);
                if (dist < bd) { bd = dist; best = r; alongKm = along; }
            }
            if (best != null) name = best.Name;
            return best;
        }

        /// <summary>A straight stretch of `lengthKm` on any state road within `capKm` (for drag strips), nearest first.</summary>
        public static (List<Vec2> pts, string road)? FindStraight(Vec2 sim, double lengthKm, double capKm)
        {
            var g = SolaraFrame.ToGeo(sim);
            double bd = double.MaxValue;
            StateRoad bestRoad = null; double bestS = 0;
            foreach (var r in SolaraRoads.Net.Roads)
            {
                if (r.Line.Length < lengthKm + 0.1 || !r.Line.BoxNear(g.X, g.Y, capKm)) continue;
                if (r.Name.StartsWith("Section Road", StringComparison.Ordinal) && r.Line.Length < 1) continue;
                for (double s0 = 0.05; s0 + lengthKm < r.Line.Length - 0.02; s0 += 0.05)
                {
                    var a = r.Line.At(s0, out var da);
                    double dist = Math.Sqrt((a.X - g.X) * (a.X - g.X) + (a.Y - g.Y) * (a.Y - g.Y));
                    if (dist > capKm || dist >= bd) continue;
                    bool straight = true;
                    for (double k = 0.05; k <= lengthKm + 1e-9 && straight; k += 0.05)
                    {
                        r.Line.At(s0 + k, out var dk);
                        double cross = da.X * dk.Y - da.Y * dk.X;
                        if (Math.Abs(cross) > 0.03 || da.X * dk.X + da.Y * dk.Y < 0.99) straight = false;
                    }
                    if (!straight) continue;
                    bd = dist; bestRoad = r; bestS = s0;
                }
            }
            if (bestRoad == null) return null;
            return (RaceRoutes.AlongRoad(bestRoad.Name, bestS, bestS + Math.Min(lengthKm, DragLength / PointsPerKm)), bestRoad.Name);
        }

        /// <summary>A car can sit `offset` off the line at `along` and pull away straight ahead for ~25 m.</summary>
        static bool Clear(District d, RaceRoute route, double along, double offset)
        {
            for (double k = 0; k <= 320; k += 40)
            {
                var dir = route.DirAt(along + k);
                var p = route.PointAt(along + k) + new Vec2(-dir.Y, dir.X) * offset;
                if (d.SolidsNear(p, 24).Count > 0) return false;
            }
            return true;
        }

        /// <summary>Grid slot `i` of `count`: two abreast on the road itself, 9 m between rows, the front row at the start.
        /// With a district, a slot that would touch a wall moves toward the middle of the road (or back along it).</summary>
        public static VehicleState GridSlot(RaceRoute route, int i, int count, District d = null)
        {
            int rows = (Math.Max(1, count) + 1) / 2;
            int row = i / 2;
            double along = (rows - 1 - row) * 115 + 30;
            double sign = i % 2 == 0 ? 1 : -1;
            double wide = Math.Min(48, route.HalfWidth * 0.6);
            for (int back = 0; back < 8; back++)
            {
                double a = along + back * 45 * (back % 2 == 0 ? 1 : -1);
                var dir = route.DirAt(a);
                var left = new Vec2(-dir.Y, dir.X);
                foreach (double f in new[] { 1.0, 0.6, 0.25, 0.0 })
                {
                    var p = route.PointAt(a) + left * (sign * wide * f);
                    if (d == null || Clear(d, route, a, sign * wide * f)) return new VehicleState(p, Math.Atan2(dir.Y, dir.X));
                }
                if (d == null) break;
            }
            var d0 = route.DirAt(along);
            return new VehicleState(route.PointAt(along) + new Vec2(-d0.Y, d0.X) * (sign * wide), Math.Atan2(d0.Y, d0.X));
        }
    }
}
