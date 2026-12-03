using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>What one map tile is. Solid tiles stop the car; everything else can be driven on.</summary>
    public enum TileKind
    {
        Road, Sidewalk, Alley, Dock, Plaza, Safehouse, Building, Container, Fence, Water,
        /// <summary>A divided highway (Solara State).</summary>
        Highway,
        /// <summary>Highway deck over water.</summary>
        Bridge,
        /// <summary>Open grassland. Drivable off-road.</summary>
        Grass,
        /// <summary>Desert sand and scrub. Drivable off-road.</summary>
        Sand,
        /// <summary>Dense forest: the trees block cars.</summary>
        Forest,
        /// <summary>Mountain rock and canyon walls.</summary>
        Rock,
        /// <summary>A landmark's footprint: solid.</summary>
        Landmark,
    }

    public static class TileKindExtensions
    {
        public static readonly TileKind[] AllCases = (TileKind[])Enum.GetValues(typeof(TileKind));

        /// <summary>The map-string character (Swift raw value).</summary>
        public static char Char(this TileKind k)
        {
            switch (k)
            {
                case TileKind.Road: return '.';
                case TileKind.Sidewalk: return ',';
                case TileKind.Alley: return 'a';
                case TileKind.Dock: return 'd';
                case TileKind.Plaza: return 'p';
                case TileKind.Safehouse: return 'S';
                case TileKind.Building: return 'B';
                case TileKind.Container: return 'C';
                case TileKind.Fence: return '#';
                case TileKind.Water: return '~';
                case TileKind.Highway: return 'h';
                case TileKind.Bridge: return '=';
                case TileKind.Grass: return 'g';
                case TileKind.Sand: return 's';
                case TileKind.Forest: return 'f';
                case TileKind.Rock: return 'r';
                default: return 'L';
            }
        }

        /// <summary>The kind for a map character, or null if unknown.</summary>
        public static TileKind? FromChar(char ch)
        {
            foreach (var k in AllCases) if (k.Char() == ch) return k;
            return null;
        }

        public static bool IsSolid(this TileKind k)
        {
            switch (k)
            {
                case TileKind.Building:
                case TileKind.Container:
                case TileKind.Fence:
                case TileKind.Water:
                case TileKind.Forest:
                case TileKind.Rock:
                case TileKind.Landmark:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Paved roads traffic and patrols use.</summary>
        public static bool IsRoad(this TileKind k) => k == TileKind.Road || k == TileKind.Highway || k == TileKind.Bridge;

        /// <summary>Off-road ground: drivable but rough.</summary>
        public static bool IsOffRoad(this TileKind k) => k == TileKind.Grass || k == TileKind.Sand;
    }

    /// <summary>A grid cell. `Row` counts from the top (north) like the map strings; `Col` from the left.</summary>
    public struct TileCoord : IEquatable<TileCoord>
    {
        public int Col;
        public int Row;

        public TileCoord(int col, int row)
        {
            Col = col;
            Row = row;
        }

        public bool Equals(TileCoord o) => Col == o.Col && Row == o.Row;
        public override bool Equals(object obj) => obj is TileCoord o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Col, Row);
        public static bool operator ==(TileCoord a, TileCoord b) => a.Equals(b);
        public static bool operator !=(TileCoord a, TileCoord b) => !a.Equals(b);
        public override string ToString() => $"TileCoord(col: {Col}, row: {Row})";
    }

    public enum ZoneID
    {
        Pier4, Pier9, LanternAlleyDrop, Safehouse, CustomsYard, ParkLantern, ContainerLantern, AlleyLantern,
        NeonRowBay, MarketLane, SignalLantern, TideLantern, GunStore, PrintShop, FlyerHarbor, FlyerNeonRow,
        FlyerTideRoad, FlyerAlleys,
        // Hillside and East Harbor jobs.
        OverlookGate, Pier15, TagNorth, TagMiddle, TagSouth,
        // Game modes.
        HeistVault, HeistHideout, NightMarket,
        // Solara State depots (one per city).
        DepotAurora, DepotStarline, DepotRedwood, DepotCinder, DepotMesa, DepotSteamvale,
        // Solara State landmark stops.
        SpanVista, GraniteCrown, TitanGrove, GlowTower, SunstoneArches, OldSteady, StarlineObservatory,
        SunsetPier, AuroraNeedle, MirrorLake,
        /// <summary>A spot the player picked on the phone's Map.</summary>
        Waypoint,
        // The Port Aurora region (round 4): the new neighbourhoods.
        HeightsPark, EmberSteps, PalomaCourt, AuroraPlaza, SatelliteDiner, DriftwoodMotel, SunburstFuel, IronsideGate,
        WharfMarket, SundialPier, GullLookout, Boardwalk,
        // Round 5: hideouts, the body shop, the skate plaza, the tow yard, kitchens, doors, breakdowns, race checkpoints.
        GarageBrisa, GarageWharf, PaintBay, SkatePlaza, TowYard,
        LuceroTaqueria, EmberNoodles,
        DoorPaloma, DoorHeights, DoorCinder, DoorGull, DoorWharf, DoorEmber, DoorBrisa, DoorBeach,
        BreakdownRidge, BreakdownAlba, BreakdownTide, BreakdownCrest,
        Cp1, Cp2, Cp3, Cp4, Cp5, Cp6, Cp7, Cp8, Cp9, Cp10, Cp11, Cp12,
    }

    public static class ZoneIDExtensions
    {
        public static readonly ZoneID[] StateDepots =
        {
            ZoneID.DepotAurora, ZoneID.DepotStarline, ZoneID.DepotRedwood, ZoneID.DepotCinder, ZoneID.DepotMesa,
            ZoneID.DepotSteamvale,
        };

        public static readonly ZoneID[] StateLandmarks =
        {
            ZoneID.SpanVista, ZoneID.GraniteCrown, ZoneID.TitanGrove, ZoneID.GlowTower, ZoneID.SunstoneArches,
            ZoneID.OldSteady, ZoneID.StarlineObservatory, ZoneID.SunsetPier, ZoneID.AuroraNeedle, ZoneID.MirrorLake,
        };

        static readonly HashSet<ZoneID> StateZones = new HashSet<ZoneID>(StateDepots.Concat(StateLandmarks));

        /// <summary>Zones that belong to Solara State rather than Port Aurora Docks.</summary>
        public static bool IsState(this ZoneID z) => StateZones.Contains(z);
    }

    public enum ZoneKind
    {
        DropOff, Pickup, Safehouse, Restricted, Start,
        /// <summary>A store the player walks into (on foot) to buy things.</summary>
        Shop,
        /// <summary>Solara State: a freight depot with a job board.</summary>
        Depot,
        /// <summary>Solara State: a landmark or national park visitor stop.</summary>
        Landmark,
        /// <summary>Round 5: somewhere to hide (a parking garage): patrols barely see in and heat cools fast.</summary>
        Hideout,
    }

    public readonly struct Zone : IEquatable<Zone>
    {
        public readonly ZoneID Id;
        public readonly string Name;
        public readonly ZoneKind Kind;
        public readonly Rect Rect;

        public Zone(ZoneID id, string name, ZoneKind kind, Rect rect)
        {
            Id = id;
            Name = name;
            Kind = kind;
            Rect = rect;
        }

        public bool Equals(Zone o) => Id == o.Id && Name == o.Name && Kind == o.Kind && Rect == o.Rect;
        public override bool Equals(object obj) => obj is Zone o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, Name, Kind, Rect);
    }

    /// <summary>A named area of the district, used for HUD labels ("Downtown", "The Alleys").</summary>
    public readonly struct Neighborhood : IEquatable<Neighborhood>
    {
        public readonly string Name;
        public readonly Rect Rect;

        public Neighborhood(string name, Rect rect)
        {
            Name = name;
            Rect = rect;
        }

        public bool Equals(Neighborhood o) => Name == o.Name && Rect == o.Rect;
        public override bool Equals(object obj) => obj is Neighborhood o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Name, Rect);
    }

    /// <summary>One district: a tile grid plus named zones. World origin is the lower-left corner;
    /// map strings are written top row first. Immutable, so it is shared rather than cloned.</summary>
    public sealed partial class District
    {
        public readonly string Name;
        public readonly double TileSize;
        public readonly int Cols;
        public readonly int Rows;
        /// <summary>Row-major, row 0 = top (north).</summary>
        public readonly IReadOnlyList<TileKind> Tiles;
        public readonly IReadOnlyDictionary<ZoneID, Zone> Zones;
        public readonly IReadOnlyList<Neighborhood> Neighborhoods;
        /// <summary>All road tiles (streets, highways, bridges).</summary>
        public readonly IReadOnlyList<TileCoord> RoadTiles;
        /// <summary>Road tiles grouped into 16 × 16-tile buckets.</summary>
        readonly Dictionary<int, List<TileCoord>> roadBuckets;

        /// <summary>Bucket size (tiles) for the spatial lookups.</summary>
        public const int BucketSize = 16;

        /// <summary>Maps bigger than this many tiles keep traffic, walkers and patrols near the player.</summary>
        public bool IsLarge => Cols * Rows > 4000;

        public District(string name, double tileSize, IReadOnlyList<string> map, IEnumerable<Zone> zones,
                        IEnumerable<Neighborhood> neighborhoods)
            : this(name, tileSize, MapWidth(map), map.Count, ParseMap(map), zones, neighborhoods)
        {
        }

        static int MapWidth(IReadOnlyList<string> map)
        {
            if (map.Count == 0) throw new ArgumentException("map needs at least one row");
            int width = map[0].Length;
            if (map.Any(r => r.Length != width)) throw new ArgumentException("every map row must be the same width");
            return width;
        }

        static TileKind[] ParseMap(IReadOnlyList<string> map)
        {
            var kinds = new List<TileKind>();
            foreach (var row in map)
            {
                foreach (var ch in row)
                {
                    var kind = TileKindExtensions.FromChar(ch);
                    if (kind == null) throw new ArgumentException($"unknown map character {ch}");
                    kinds.Add(kind.Value);
                }
            }
            return kinds.ToArray();
        }

        /// <summary>A district from a ready-made tile array (row-major, row 0 = north).</summary>
        public District(string name, double tileSize, int cols, int rows, IReadOnlyList<TileKind> kinds,
                        IEnumerable<Zone> zones, IEnumerable<Neighborhood> neighborhoods)
        {
            if (kinds.Count != cols * rows) throw new ArgumentException("tile count must be cols × rows");
            Name = name;
            TileSize = tileSize;
            Cols = cols;
            Rows = rows;
            Tiles = kinds.ToArray();
            var zoneMap = new Dictionary<ZoneID, Zone>();
            foreach (var z in zones) zoneMap.Add(z.Id, z);
            Zones = zoneMap;
            Neighborhoods = neighborhoods.ToArray();
            var roads = new List<TileCoord>();
            var buckets = new Dictionary<int, List<TileCoord>>();
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    if (!kinds[r * cols + c].IsRoad()) continue;
                    var coord = new TileCoord(c, r);
                    roads.Add(coord);
                    int key = BucketKey(c, r);
                    if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<TileCoord>();
                    list.Add(coord);
                }
            }
            RoadTiles = roads;
            roadBuckets = buckets;
        }

        public static int BucketKey(int col, int row) => (row / BucketSize) * 10_000 + (col / BucketSize);

        /// <summary>Road tiles in the buckets within `radius` points of `p` (Swift `roadTiles(near:radius:)`).</summary>
        public List<TileCoord> RoadTilesNear(Vec2 p, double radius)
        {
            var c = Coord(p);
            int span = (int)Math.Ceiling(radius / TileSize / BucketSize);
            int bc = c.Col / BucketSize, br = c.Row / BucketSize;
            var output = new List<TileCoord>();
            for (int dr = -span; dr <= span; dr++)
            {
                for (int dc = -span; dc <= span; dc++)
                {
                    if (!(br + dr >= 0 && bc + dc >= 0)) continue;
                    if (roadBuckets.TryGetValue((br + dr) * 10_000 + (bc + dc), out var list)) output.AddRange(list);
                }
            }
            outer?.AddRoadTilesNear(p, radius, output);   // round 9: roads of the state around Port Aurora
            return output;
        }

        public Rect Bounds => new Rect(0, 0, Cols * TileSize, Rows * TileSize);

        public TileKind Tile(TileCoord c)
        {
            if (c.Col < 0 || c.Col >= Cols || c.Row < 0 || c.Row >= Rows) return OuterTile(c);   // round 9: the state around Port Aurora
            return Tiles[c.Row * Cols + c.Col];
        }

        public TileCoord Coord(Vec2 p) =>
            new TileCoord((int)Math.Floor(p.X / TileSize), Rows - 1 - (int)Math.Floor(p.Y / TileSize));

        public TileKind Tile(Vec2 p) => Tile(Coord(p));

        /// <summary>World rectangle covered by a tile (Swift `rect(of:)`).</summary>
        public Rect RectOf(TileCoord c) =>
            new Rect(c.Col * TileSize, (Rows - 1 - c.Row) * TileSize, TileSize, TileSize);

        /// <summary>Centre of a tile in world points.</summary>
        public Vec2 Center(TileCoord c) => RectOf(c).Center;

        /// <summary>World rectangle covering columns c0...c1 and rows r0...r1, inclusive
        /// (Swift `rect(cols:_:rows:_:)`).</summary>
        public Rect RectOf(int c0, int c1, int r0, int r1) =>
            new Rect(c0 * TileSize, (Rows - 1 - r1) * TileSize, (c1 - c0 + 1) * TileSize, (r1 - r0 + 1) * TileSize);

        /// <summary>Round 8: `Solids` into one list this district reuses - for the per-step collision checks, which use
        /// the result at once (valid until the next call; the simulation's thread only). Saves a list per car per step.</summary>
        public List<Rect> SolidsNear(Vec2 p, double radius)
        {
            solidsScratch.Clear();
            return FillSolids(p, radius, solidsScratch);
        }
        readonly List<Rect> solidsScratch = new List<Rect>(16);

        /// <summary>Round 8: the zones as an array (looping the dictionary's values through its interface allocates).</summary>
        public Zone[] ZoneArray => zoneArray ??= System.Linq.Enumerable.ToArray(Zones.Values);
        Zone[] zoneArray;

        /// <summary>Solid tile rects a circle at `p` with `radius` could touch, plus the map edge.</summary>
        public List<Rect> Solids(Vec2 p, double radius) => FillSolids(p, radius, new List<Rect>());

        List<Rect> FillSolids(Vec2 p, double radius, List<Rect> result)
        {
            int minCol = (int)Math.Floor((p.X - radius) / TileSize);
            int maxCol = (int)Math.Floor((p.X + radius) / TileSize);
            int minYIndex = (int)Math.Floor((p.Y - radius) / TileSize);
            int maxYIndex = (int)Math.Floor((p.Y + radius) / TileSize);
            for (int col = minCol; col <= maxCol; col++)
            {
                for (int yIndex = minYIndex; yIndex <= maxYIndex; yIndex++)
                {
                    var c = new TileCoord(col, Rows - 1 - yIndex);
                    // Off-map tiles count as solid, which walls the district in.
                    if (Tile(c).IsSolid())
                        result.Add(new Rect(col * TileSize, yIndex * TileSize, TileSize, TileSize));
                }
            }
            return result;
        }

        /// <summary>The neighbourhood name at `p`, or the district name (Swift `neighborhood(at:)`).</summary>
        public string NeighborhoodName(Vec2 p)
        {
            // An index loop: the HUD asks every frame and an interface foreach would allocate.
            for (int i = 0; i < Neighborhoods.Count; i++) if (Neighborhoods[i].Rect.Contains(p)) return Neighborhoods[i].Name;
            if (outer != null && !Bounds.Contains(p)) return outer.PlaceName(p);   // round 9: towns and regions of the state
            return Name;
        }

        static readonly (int, int)[] Steps = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        /// <summary>Every drivable tile reachable from `start` by 4-way moves.</summary>
        public HashSet<TileCoord> Reachable(TileCoord start)
        {
            if (Tile(start).IsSolid()) return new HashSet<TileCoord>();
            var seen = new HashSet<TileCoord> { start };
            var queue = new List<TileCoord> { start };
            int index = 0;
            while (index < queue.Count)
            {
                var c = queue[index];
                index++;
                if (outer != null && index > OuterSearchCap) break;   // round 9: the open state
                foreach (var (dc, dr) in Steps)
                {
                    var n = new TileCoord(c.Col + dc, c.Row + dr);
                    if (!seen.Contains(n) && !Tile(n).IsSolid())
                    {
                        seen.Add(n);
                        queue.Add(n);
                    }
                }
            }
            return seen;
        }

        /// <summary>Shortest drivable path between two tiles (both ends included), or null if none.</summary>
        public List<TileCoord> Path(TileCoord a, TileCoord b)
        {
            if (Tile(a).IsSolid() || Tile(b).IsSolid()) return null;
            var previous = new Dictionary<TileCoord, TileCoord>();
            var seen = new HashSet<TileCoord> { a };
            var queue = new List<TileCoord> { a };
            int index = 0;
            while (index < queue.Count)
            {
                var c = queue[index];
                index++;
                if (outer != null && index > OuterSearchCap) return null;   // round 9: the open state
                if (c == b)
                {
                    var route = new List<TileCoord> { b };
                    var step = b;
                    while (previous.TryGetValue(step, out var p))
                    {
                        route.Add(p);
                        step = p;
                    }
                    route.Reverse();
                    return route;
                }
                foreach (var (dc, dr) in Steps)
                {
                    var n = new TileCoord(c.Col + dc, c.Row + dr);
                    if (!seen.Contains(n) && !Tile(n).IsSolid())
                    {
                        seen.Add(n);
                        previous[n] = c;
                        queue.Add(n);
                    }
                }
            }
            return null;
        }

        /// <summary>A comfortable driving route: like `Path`, but steps next to a wall cost 3 and off-road
        /// costs 2; driving against a divided road's flow (the region's expressway) costs `WrongWayCost` more.
        /// Dijkstra on a binary heap; ties break on (cost, column, row).</summary>
        public List<TileCoord> DrivingRoute(TileCoord a, TileCoord b)
        {
            if (Tile(a).IsSolid() || Tile(b).IsSolid()) return null;
            int StepCost(TileCoord c)
            {
                // A divided highway's barriers (fence tiles beside it) don't count as walls: its lanes are built for them.
                bool highway = Tile(c) == TileKind.Highway;
                for (int dc = -1; dc <= 1; dc++)
                    for (int dr = -1; dr <= 1; dr++)
                    {
                        var k = Tile(new TileCoord(c.Col + dc, c.Row + dr));
                        if (k.IsSolid() && !(highway && k == TileKind.Fence)) return 3;
                    }
                return Tile(c).IsOffRoad() ? 2 : 1;
            }
            // Round 8: the search's tables are kept and cleared (traffic replans all the time; each new set of
            // tables was most of the street's garbage). The simulation's thread only.
            // Round 11: a worker thread planning a race (RacePlanner off the main thread) uses its own tables.
            bool own = PrivateRouteTables;
            var cost = own ? new Dictionary<TileCoord, int>() : routeCost; cost.Clear(); cost[a] = 0;
            var previous = own ? new Dictionary<TileCoord, TileCoord>() : routePrevious; previous.Clear();
            var done = own ? new HashSet<TileCoord>() : routeDone; done.Clear();
            var heap = own ? new RouteHeap() : routeHeap; heap.Clear();
            heap.Push(new RouteHeap.Entry(0, a.Col, a.Row));
            while (heap.Pop() is RouteHeap.Entry top)
            {
                var current = new TileCoord(top.Col, top.Row);
                if (done.Contains(current) || !cost.TryGetValue(current, out var known) || top.Cost != known) continue;
                done.Add(current);
                if (current == b) break;
                if (outer != null && done.Count > OuterSearchCap) break;   // round 9: the open state
                foreach (var (dc, dr) in Steps)
                {
                    var n = new TileCoord(current.Col + dc, current.Row + dr);
                    if (Tile(n).IsSolid() || done.Contains(n)) continue;
                    int candidate = top.Cost + StepCost(n) + (WrongWay(n, dc) ? WrongWayCost : 0);
                    int existing = cost.TryGetValue(n, out var e) ? e : int.MaxValue;
                    if (candidate < existing)
                    {
                        cost[n] = candidate;
                        previous[n] = current;
                        heap.Push(new RouteHeap.Entry(candidate, n.Col, n.Row));
                    }
                }
            }
            if (!cost.ContainsKey(b)) return null;
            var route = new List<TileCoord> { b };
            var step = b;
            while (previous.TryGetValue(step, out var p))
            {
                route.Add(p);
                step = p;
            }
            route.Reverse();
            return route;
        }

        /// <summary>Round 11: set on a worker thread that plans routes (DrivingRoute then allocates its own search tables
        /// instead of the simulation thread's shared ones).</summary>
        [ThreadStatic] public static bool PrivateRouteTables;
        readonly Dictionary<TileCoord, int> routeCost = new Dictionary<TileCoord, int>();
        readonly Dictionary<TileCoord, TileCoord> routePrevious = new Dictionary<TileCoord, TileCoord>();
        readonly HashSet<TileCoord> routeDone = new HashSet<TileCoord>();
        readonly RouteHeap routeHeap = new RouteHeap();

        /// <summary>Shortest drivable path length in tile steps, or null if none.</summary>
        public int? PathLength(TileCoord a, TileCoord b)
        {
            var p = Path(a, b);
            return p == null ? (int?)null : p.Count - 1;
        }
    }

    /// <summary>Min-heap ordered by (cost, column, row) for `DrivingRoute`.</summary>
    internal sealed class RouteHeap
    {
        public readonly struct Entry
        {
            public readonly int Cost;
            public readonly int Col;
            public readonly int Row;

            public Entry(int cost, int col, int row)
            {
                Cost = cost;
                Col = col;
                Row = row;
            }

            public bool Less(Entry o)
            {
                if (Cost != o.Cost) return Cost < o.Cost;
                if (Col != o.Col) return Col < o.Col;
                return Row < o.Row;
            }
        }

        readonly List<Entry> items = new List<Entry>();
        public void Clear() => items.Clear();

        void Swap(int i, int j)
        {
            var t = items[i];
            items[i] = items[j];
            items[j] = t;
        }

        public void Push(Entry e)
        {
            items.Add(e);
            int i = items.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (!items[i].Less(items[parent])) break;
                Swap(i, parent);
                i = parent;
            }
        }

        public Entry? Pop()
        {
            if (items.Count == 0) return null;
            var top = items[0];
            var last = items[items.Count - 1];
            items.RemoveAt(items.Count - 1);
            if (items.Count > 0)
            {
                items[0] = last;
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1;
                    int m = i;
                    if (l < items.Count && items[l].Less(items[m])) m = l;
                    if (r < items.Count && items[r].Less(items[m])) m = r;
                    if (m == i) break;
                    Swap(i, m);
                    i = m;
                }
            }
            return top;
        }
    }
}
