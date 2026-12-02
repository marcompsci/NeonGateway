using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum TownKind : byte
    {
        /// <summary>Towers and blocks on a tight grid.</summary>
        Downtown,
        /// <summary>Houses with yards.</summary>
        Suburb,
        /// <summary>Big lots, big houses, hedges, long drives.</summary>
        Mansion,
        /// <summary>Tight blocks, walk-ups and alleys: a crew's hood.</summary>
        Hood,
        /// <summary>Warehouses, yards and fences.</summary>
        Industrial,
        /// <summary>A valley farm town: low, spread out.</summary>
        FarmTown,
        /// <summary>A beach town.</summary>
        Beach,
        /// <summary>Campuses and parking.</summary>
        Tech,
        /// <summary>Villas, greens and palms in the desert.</summary>
        Resort,
        /// <summary>A few streets in the sand.</summary>
        DesertTown,
        /// <summary>Cabins in the trees along the road.</summary>
        MountainVillage,
        /// <summary>A small coastal or valley village.</summary>
        Village,
    }

    /// <summary>A town (or a district of a city) on the state map: a grid of streets in a rounded rectangle.</summary>
    public sealed class StateTown
    {
        public readonly string Name, Region;
        public readonly TownKind Kind;
        /// <summary>Centre and half sizes in geo km.</summary>
        public readonly double CX, CY, HX, HY;
        /// <summary>Street period in tiles (two road tiles, then the block).</summary>
        public readonly int Period;
        /// <summary>Geo tile of the grid's north-west corner.</summary>
        public readonly int Col0, Row0;
        /// <summary>The avenue's centre line (km), along a grid street near the middle.</summary>
        public readonly double AvenueX, AvenueY;
        /// <summary>Taller towers (the downtown cores of the big cities).</summary>
        public readonly bool Big;

        public StateTown(string name, string region, TownKind kind, double cx, double cy, double hx, double hy, bool big = false)
        {
            Name = name; Region = region; Kind = kind; CX = cx; CY = cy; HX = hx; HY = hy; Big = big;
            Period = PeriodOf(kind);
            Col0 = SolaraFrame.GeoCol(cx - hx);
            Row0 = SolaraFrame.GeoRow(cy + hy);
            int mx = (int)Math.Round(hx * 100.0 / Period), my = (int)Math.Round(hy * 100.0 / Period);
            AvenueX = SolaraFrame.WestKm + (Col0 + Period * mx + 1) / 100.0;
            AvenueY = SolaraFrame.NorthKm - (Row0 + Period * my + 1) / 100.0;
        }

        static int PeriodOf(TownKind k)
        {
            switch (k)
            {
                case TownKind.Downtown: return 10;
                case TownKind.Hood: return 9;
                case TownKind.Mansion: return 16;
                case TownKind.Industrial: return 14;
                case TownKind.Tech: return 13;
                case TownKind.Resort: return 13;
                case TownKind.MountainVillage: return 12;
                default: return 10;
            }
        }

        public bool BoxNear(double x, double y, double margin) =>
            Math.Abs(x - CX) <= HX + margin && Math.Abs(y - CY) <= HY + margin;

        /// <summary>Inside the town's rounded outline (a superellipse with a ragged edge).</summary>
        public bool Contains(double x, double y)
        {
            double dx = Math.Abs(x - CX) / HX, dy = Math.Abs(y - CY) / HY;
            if (dx > 1.08 || dy > 1.08) return false;
            double e = dx * dx * dx * dx + dy * dy * dy * dy;
            return e <= 0.86 + 0.18 * Geo.Noise(x * 9, y * 9, Name.Length);
        }
    }

    /// <summary>A named area of the state for labels and the HUD (when not inside a town).</summary>
    public readonly struct StateRegion
    {
        public readonly string Name;
        public readonly double X, Y;
        /// <summary>Label size on the map (1 = big).</summary>
        public readonly int Rank;
        public StateRegion(string name, double x, double y, int rank) { Name = name; X = x; Y = y; Rank = rank; }
    }

    /// <summary>
    /// Round 9: every town and city district of Solara State (names invented), and the big regions. Ashgrove, the
    /// valley city, is the Fresno-like one: Omari grew up there, so it gets the full treatment - a real downtown, the
    /// Marquee District, Palm Row Boulevard, the Raisin Bowl, Hollow Gardens and the old water tower.
    /// </summary>
    public static class SolaraTowns
    {
        const TownKind D = TownKind.Downtown, S = TownKind.Suburb, M = TownKind.Mansion, Ho = TownKind.Hood, In = TownKind.Industrial,
            F = TownKind.FarmTown, B = TownKind.Beach, T = TownKind.Tech, R = TownKind.Resort, De = TownKind.DesertTown,
            Mv = TownKind.MountainVillage, V = TownKind.Village;

        public const string BayArea = "Aurora Bay", Peninsula = "The Peninsula", EastBay = "East Bay", NorthBay = "North Bay",
            Valley = "Harvest Valley", Grizzly = "Grizzly Mountains", NorthCoast = "Titan Coast", Highlands = "Hesper Highlands",
            CentralCoast = "Grand Sur Coast", South = "Starline Basin", DesertR = "Ember Desert", Vinara = "Vinara Valley";

        public static readonly StateTown[] All =
        {
            // Around Port Aurora.
            new StateTown("Clocktower Flats", BayArea, In, 0.22, -0.33, 0.2, 0.3),
            new StateTown("Anchor Point", BayArea, Ho, 0.22, -1.22, 0.2, 0.32),
            new StateTown("Fogcrest", Peninsula, S, -0.78, -1.62, 0.32, 0.5),
            new StateTown("Bayshore Heights", Peninsula, S, 0.02, -1.95, 0.24, 0.2),
            new StateTown("Atherleigh", Peninsula, M, 0.5, -4.25, 0.35, 0.3),
            new StateTown("Pino Alto", Peninsula, T, 1.3, -4.55, 0.42, 0.32),
            new StateTown("San Lumen", "Lumen Valley", D, 3.25, -6.0, 0.55, 0.38, true),
            new StateTown("Lumen Gardens", "Lumen Valley", S, 4.15, -6.05, 0.35, 0.45),
            new StateTown("Misión Alta", EastBay, S, 3.75, -4.7, 0.28, 0.32),
            new StateTown("Wardhaven", EastBay, S, 3.3, -3.35, 0.3, 0.35),
            new StateTown("Cerezo", EastBay, S, 3.05, -2.3, 0.25, 0.3),
            new StateTown("Poplar Isle", EastBay, S, 1.9, -1.1, 0.16, 0.3),
            new StateTown("Ironoak", EastBay, D, 2.8, -0.25, 0.35, 0.38, true),
            new StateTown("Foundry Flats", EastBay, Ho, 2.85, -0.98, 0.28, 0.25),
            new StateTown("Carillon Heights", EastBay, S, 2.75, 0.9, 0.3, 0.35),
            new StateTown("Shipwright", EastBay, In, 2.6, 1.9, 0.28, 0.25),
            new StateTown("Almond Creek", EastBay, S, 4.4, 0.55, 0.32, 0.32),
            new StateTown("Pleasance", EastBay, S, 4.85, -2.25, 0.32, 0.28),
            new StateTown("Willow Cove", NorthBay, M, -1.25, 2.6, 0.18, 0.16),
            new StateTown("San Raimundo", NorthBay, S, -1.0, 3.45, 0.28, 0.28),
            new StateTown("Novella", NorthBay, S, -0.85, 4.4, 0.24, 0.22),
            new StateTown("Rosalind", NorthBay, S, -2.45, 5.6, 0.33, 0.32),
            new StateTown("Steamvale", Vinara, V, 0.6, 6.4, 0.22, 0.22),
            new StateTown("Quarter Moon Bay", Peninsula, B, -0.3, -4.15, 0.2, 0.24),
            new StateTown("Santa Brisa", CentralCoast, B, 1.3, -5.72, 0.3, 0.18),
            new StateTown("Montecielo", CentralCoast, B, 2.2, -6.5, 0.18, 0.16),
            // The north.
            new StateTown("Redwood Hollow", NorthCoast, V, -6.3, 14.0, 0.3, 0.3),
            new StateTown("Cinnabar", Highlands, S, -0.5, 14.0, 0.34, 0.34),
            new StateTown("Kingsfork", Valley, D, 4.3, 5.6, 0.5, 0.45, true),
            new StateTown("Kingsfork Gardens", Valley, S, 4.95, 6.1, 0.3, 0.3),
            new StateTown("Deltaport", Valley, Ho, 5.3, 1.1, 0.38, 0.32),
            new StateTown("Cedar Notch", Grizzly, Mv, 6.2, 6.0, 0.16, 0.15),
            new StateTown("Mirrormere", Grizzly, Mv, 7.7, 6.25, 0.28, 0.12),
            // The valley: Ashgrove and its neighbours.
            new StateTown("Modestia", Valley, F, 6.7, -1.2, 0.3, 0.3),
            new StateTown("Ashgrove", Valley, D, 9.28, -4.6, 0.45, 0.4, true),
            new StateTown("Marquee District", Valley, S, 9.15, -3.95, 0.35, 0.22),
            new StateTown("Ashgrove Westside", Valley, Ho, 8.6, -4.85, 0.25, 0.32),
            new StateTown("Clover", Valley, S, 10.25, -4.3, 0.3, 0.32),
            new StateTown("Wildwood", Valley, M, 9.75, -3.65, 0.3, 0.2),
            new StateTown("Bearpaw", Grizzly, Mv, 9.4, -1.2, 0.16, 0.14),
            new StateTown("Granite Crown Lodge", Grizzly, Mv, 10.85, -0.95, 0.2, 0.1),
            new StateTown("Derrickton", Valley, F, 9.8, -9.4, 0.4, 0.35),
            new StateTown("Mission Oaks", CentralCoast, S, 5.75, -10.35, 0.25, 0.25),
            // The south coast.
            new StateTown("Santa Marisol", CentralCoast, B, 7.6, -12.95, 0.4, 0.13),
            new StateTown("Marisol Hills", CentralCoast, M, 7.6, -12.63, 0.32, 0.16),
            new StateTown("Ventosa", South, B, 9.9, -13.68, 0.28, 0.16),
            new StateTown("Cielo Cliffs", South, M, 11.0, -14.18, 0.38, 0.1),
            new StateTown("Starline", South, D, 12.95, -14.42, 0.5, 0.34, true),
            new StateTown("Velvet Hills", South, M, 12.1, -14.08, 0.32, 0.16),
            new StateTown("Starline Beach", South, B, 12.25, -14.72, 0.26, 0.14),
            new StateTown("Low Flats", South, Ho, 13.35, -15.12, 0.38, 0.28),
            new StateTown("Longshore", South, In, 13.9, -15.85, 0.32, 0.26),
            new StateTown("Orangewood", South, S, 13.9, -14.6, 0.4, 0.22),
            new StateTown("Sunfield Valley", South, S, 11.6, -13.25, 0.6, 0.18),
            new StateTown("Inland Reach", South, In, 14.5, -14.0, 0.35, 0.22),
            new StateTown("Citrine", South, S, 14.45, -17.0, 0.32, 0.32),
            new StateTown("Puerto Sol", South, D, 15.05, -18.4, 0.32, 0.3, true),
            // The desert.
            new StateTown("Calima Springs", DesertR, R, 17.55, -15.55, 0.45, 0.28),
            new StateTown("Cinder Flats", DesertR, De, 14.8, -11.0, 0.3, 0.24),
            new StateTown("Mesa Rojo", DesertR, De, 21.45, -14.25, 0.24, 0.18),
            new StateTown("Silverpine", Grizzly, Mv, 15.0, -3.4, 0.2, 0.25),
            new StateTown("Tusk Ridge", Grizzly, Mv, 13.75, -1.45, 0.2, 0.14),
            new StateTown("Furnace Wells", "Furnace Basin", De, 16.9, -6.05, 0.1, 0.07),
        };

        public static readonly StateRegion[] Regions =
        {
            new StateRegion("Sundown Ocean", -6.5, -6.0, 1),
            new StateRegion("Aurora Bay", 1.4, 0.9, 2),
            new StateRegion("Dawnline Strait", -2.4, 1.1, 3),
            new StateRegion("Pelican Reach", 1.8, 3.4, 3),
            new StateRegion("Titan Coast", -5.4, 10.5, 1),
            new StateRegion("Hesper Highlands", 1.8, 14.6, 1),
            new StateRegion("Vinara Valley", 0.8, 7.2, 2),
            new StateRegion("Harvest Valley", 6.6, -1.8, 1),
            new StateRegion("Reedwater Delta", 4.6, 3.6, 3),
            new StateRegion("Grizzly Mountains", 10.2, 1.8, 1),
            new StateRegion("Corvo Hills", 4.0, -0.9, 3),
            new StateRegion("The Peninsula", -0.2, -2.8, 2),
            new StateRegion("East Bay", 3.4, -1.6, 2),
            new StateRegion("North Bay", -1.4, 4.0, 2),
            new StateRegion("Grand Sur Coast", 3.6, -8.8, 1),
            new StateRegion("Starline Basin", 13.2, -13.9, 1),
            new StateRegion("Ember Desert", 17.6, -10.4, 1),
            new StateRegion("Furnace Basin", 17.2, -5.4, 2),
            new StateRegion("Calima Desert", 19.4, -15.8, 2),
            new StateRegion("Sentinel Isles", 8.2, -14.4, 3),
            new StateRegion("Isla Coral", 12.6, -17.2, 3),
            new StateRegion("Mirrormere Lake", 7.7, 5.2, 3),
            new StateRegion("Saltmere", 19.7, -16.5, 3),
        };

        /// <summary>The town (or district) covering a geo point, or null. Later entries win where two overlap.</summary>
        public static StateTown At(double x, double y)
        {
            for (int i = All.Length - 1; i >= 0; i--)
            {
                var t = All[i];
                if (t.BoxNear(x, y, 0.1) && t.Contains(x, y)) return t;
            }
            return null;
        }

        /// <summary>The nearest big region name to a geo point (for the HUD outside towns).</summary>
        public static string RegionAt(double x, double y)
        {
            if (SolaraShape.WaterAt(x, y) is StateBiome w)
            {
                if (w == StateBiome.Ocean) return "Sundown Ocean";
                if (w == StateBiome.Bay) return y > 2.6 && x > 0.5 ? "Pelican Reach" : x < -0.9 && y > 0.2 ? "Dawnline Strait" : "Aurora Bay";
            }
            if (SolaraShape.InDesert(x, y)) return x > 16.0 && y > -8.0 && y < -4.0 ? "Furnace Basin" : y < -14.6 ? "Calima Desert" : "Ember Desert";
            if (SolaraShape.ValleyWeight(x, y) > 0.5) return y > 2.6 && y < 4.2 && x > 3.4 ? "Reedwater Delta" : "Harvest Valley";
            double h = SolaraShape.Height(x, y);
            string best = "Solara State"; double bd = double.MaxValue;
            foreach (var r in Regions)
            {
                if (r.Rank == 3 && r.Name != "Corvo Hills") continue;
                if (r.Name == "Sundown Ocean" || r.Name == "Aurora Bay" || r.Name == "Harvest Valley" || r.Name.EndsWith("Desert")) continue;
                double d = (r.X - x) * (r.X - x) + (r.Y - y) * (r.Y - y);
                if (r.Name == "Grizzly Mountains") d *= h > 300 ? 0.15 : 4;
                if (d < bd) { bd = d; best = r.Name; }
            }
            return best;
        }

        /// <summary>
        /// The tile a town puts at geo tile (col, row), or null outside every town. Streets are two tiles wide every
        /// `Period` tiles; blocks are filled by the town's kind.
        /// </summary>
        public static TileKind? TileAt(int col, int row, out StateTown town)
        {
            double x = SolaraFrame.TileX(col), y = SolaraFrame.TileY(row);
            town = At(x, y);
            if (town == null) return null;
            return Pattern(town, col, row);
        }

        static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        public static TileKind Pattern(StateTown t, int col, int row)
        {
            int P = t.Period;
            int lc = Mod(col - t.Col0, P), lr = Mod(row - t.Row0, P);
            if (lc < 2 || lr < 2) return TileKind.Road;
            int bi = (col - t.Col0) / P, bj = (row - t.Row0) / P;
            int ic = lc - 2, ir = lr - 2, n = P - 2;          // position inside the block, block size n × n
            double hb = Geo.Hash(bi, bj, t.Name.Length * 31 + (int)t.Kind);
            bool ring = ic == 0 || ir == 0 || ic == n - 1 || ir == n - 1;
            switch (t.Kind)
            {
                case TownKind.Downtown:
                    if (hb < 0.09) return ring ? TileKind.Sidewalk : TileKind.Plaza;      // a square
                    if (hb < 0.15) return ring ? TileKind.Sidewalk : (ic % 3 == 1 ? TileKind.Grass : TileKind.Plaza);   // a park
                    return ring ? TileKind.Sidewalk : TileKind.Building;
                case TownKind.Hood:
                    if (ring) return TileKind.Sidewalk;
                    if (ic == n / 2 || ir == n / 2) return TileKind.Alley;
                    if (hb < 0.12) return TileKind.Plaza;                                  // a court / lot
                    return TileKind.Building;
                case TownKind.Industrial:
                    if (ring) return Geo.Hash(col, row, 7) < 0.85 ? TileKind.Fence : TileKind.Dock;
                    if (ic >= 2 && ic < n - 2 && ir >= 2 && ir < n - 3 && hb > 0.15) return TileKind.Building;
                    return TileKind.Dock;
                case TownKind.Mansion:
                {
                    if (ring) return TileKind.Grass;
                    // One big house per block with a drive to the street (west side), lawn and a pool deck.
                    int h0 = n / 2 - 3, h1 = n / 2 + 2;
                    if (ic >= h0 && ic <= h1 && ir >= h0 && ir <= h1) return TileKind.Building;
                    if (ir == n / 2 && ic < h0) return TileKind.Plaza;
                    if (ic > h1 && ic <= h1 + 2 && ir >= h0 && ir <= h0 + 2) return TileKind.Plaza;
                    return TileKind.Grass;
                }
                case TownKind.Tech:
                    if (ring) return TileKind.Sidewalk;
                    if (hb < 0.3) return ic > 1 && ic < n - 2 && ir > 1 && ir < n - 2 ? TileKind.Plaza : TileKind.Grass;   // parking
                    return ic >= 2 && ic <= n - 3 && ir >= 3 && ir <= n - 4 ? TileKind.Building : TileKind.Grass;
                case TownKind.Resort:
                    if (hb < 0.35) return TileKind.Grass;                                   // greens
                    if (ring) return TileKind.Sidewalk;
                    return (ic % 5 < 3 && ir % 5 < 3) ? TileKind.Building : TileKind.Plaza;
                case TownKind.MountainVillage:
                    if (hb < 0.45) return TileKind.Grass;
                    return (ic % 5 >= 1 && ic % 5 <= 2 && ir % 5 >= 1 && ir % 5 <= 2) ? TileKind.Building : TileKind.Grass;
                case TownKind.DesertTown:
                    if (hb < 0.4) return TileKind.Sand;
                    if (ring) return TileKind.Sidewalk;
                    return ic % 4 < 2 && ir % 4 < 2 ? TileKind.Building : TileKind.Sand;
                case TownKind.FarmTown:
                case TownKind.Village:
                    if (hb < 0.35) return TileKind.Grass;
                    if (ring) return TileKind.Sidewalk;
                    return ic % 3 < 2 && ir % 3 < 2 && Geo.Hash(col / 3, row / 3, 3) > 0.25 ? TileKind.Building : TileKind.Grass;
                default:   // Suburb, Beach
                    if (ring) return TileKind.Sidewalk;
                    if (hb < 0.08) return TileKind.Grass;                                   // a pocket park
                    return ic % 3 < 2 && ir % 3 < 2 ? TileKind.Building : TileKind.Grass;
            }
        }
    }
}
