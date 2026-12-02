using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What covers the ground at a point (drives tile kinds, colours and trees).</summary>
    public enum StateBiome : byte
    {
        Ocean, Bay, Lake, River, Beach, Redwood, Pine, Oak, GoldenHills, Farmland, Marsh, Chaparral, Desert, DesertRange, Granite, Snow, SaltFlat,
    }

    /// <summary>
    /// Round 9: the shape of Solara State in geo km (see <see cref="SolaraFrame"/>): the coastline and borders traced
    /// from the reference map of the real state (bay area enlarged), Aurora Bay and its islands, lakes, rivers, the
    /// mountain ranges and the valley, as plain polygons, ellipses and polylines, plus the height and ground-cover
    /// functions built from them. Pure functions of position: the same on every device, no state.
    /// </summary>
    public static class SolaraShape
    {
        // MARK: Land and water

        /// <summary>The state's land (coast clockwise from the north-west, then the borders).</summary>
        public static readonly GeoPoly Outline = new GeoPoly("Solara State",
            -6.0, 17.6, 7.4, 17.6, 7.4, 7.2, 8.4, 6.2, 22.1, -10.2, 22.4, -12.5, 22.3, -15.1, 21.9, -18.4,
            15.5, -19.4, 15.3, -18.75, 15.0, -18.2, 14.6, -17.3, 13.9, -16.25, 13.4, -15.7, 12.9, -15.35, 12.5, -15.0,
            12.0, -14.6, 11.2, -14.4, 10.4, -14.2, 9.9, -13.9, 8.8, -13.5, 7.6, -13.1, 6.5, -13.0, 5.4, -13.1,
            5.1, -12.4, 5.3, -11.6, 5.25, -10.4, 4.7, -9.9, 4.2, -9.5, 3.3, -8.4, 2.5, -7.5, 2.1, -7.0, 1.9, -6.75,
            2.3, -6.6, 2.75, -6.25, 2.4, -5.9, 1.3, -6.0, 0.4, -5.2, -0.2, -4.25, -0.5, -3.6, -0.9, -2.8, -1.15, -2.0,
            -1.25, -1.3, -1.22, -0.64, -1.2, 0.0, -1.6, 0.5, -2.2, 1.6, -2.6, 2.0, -3.4, 2.6, -4.4, 3.6, -4.9, 4.4,
            -5.6, 5.2, -6.35, 6.6, -6.95, 9.3, -7.4, 10.8, -7.6, 12.0, -7.0, 13.4, -6.8, 14.0, -6.5, 14.8, -6.0, 15.8);

        /// <summary>The sea side: everything west and south of the coast (outside the outline here is ocean; elsewhere
        /// outside the outline is the out-of-state edge).</summary>
        public static readonly GeoPoly SeaSide = new GeoPoly("Sundown Ocean",
            -9.0, 18.5, -6.0, 18.5, -6.0, 15.8, -6.5, 14.8, -6.8, 14.0, -7.0, 13.4, -7.6, 12.0, -7.4, 10.8, -6.95, 9.3,
            -6.35, 6.6, -5.6, 5.2, -4.9, 4.4, -4.4, 3.6, -3.4, 2.6, -2.6, 2.0, -2.2, 1.6, -1.6, 0.5, -1.2, 0.0,
            -1.22, -0.64, -1.25, -1.3, -1.15, -2.0, -0.9, -2.8, -0.5, -3.6, -0.2, -4.25, 0.4, -5.2, 1.3, -6.0,
            2.4, -5.9, 2.75, -6.25, 2.3, -6.6, 1.9, -6.75, 2.1, -7.0, 2.5, -7.5, 3.3, -8.4, 4.2, -9.5, 4.7, -9.9,
            5.25, -10.4, 5.3, -11.6, 5.1, -12.4, 5.4, -13.1, 6.5, -13.0, 7.6, -13.1, 8.8, -13.5, 9.9, -13.9,
            10.4, -14.2, 11.2, -14.4, 12.0, -14.6, 12.5, -15.0, 12.9, -15.35, 13.4, -15.7, 13.9, -16.25, 14.6, -17.3,
            15.0, -18.2, 15.3, -18.75, 15.5, -19.4, 15.6, -21.0, -9.0, -21.0);

        /// <summary>Aurora Bay with the Dawnline Strait and Pelican Reach (the north bay).</summary>
        public static readonly GeoPoly Bay = new GeoPoly("Aurora Bay",
            -3.2, 0.3, -0.4, 0.0, 0.45, 0.0, 0.45, -0.64, 0.55, -1.4, 0.8, -2.2, 1.25, -2.3, 1.3, -3.4, 1.7, -4.4,
            2.3, -5.2, 3.1, -5.3, 3.4, -4.6, 3.0, -3.6, 2.7, -2.4, 2.4, -1.5, 2.25, -0.5, 2.3, 0.4, 2.15, 1.2,
            2.0, 1.9, 2.3, 2.6, 3.2, 3.0, 3.6, 3.6, 2.8, 4.2, 1.3, 4.1, 0.1, 3.6, -0.5, 3.0, -0.9, 2.3, -1.3, 2.0,
            -2.4, 1.85, -3.2, 1.7);

        /// <summary>Land inside the bay polygon: the bridge headland, the islands, the airport fill.</summary>
        public static readonly GeoEllipse[] BayLand =
        {
            new GeoEllipse("Gull Head", -1.29, 0.23, 0.30, 0.24),
            new GeoEllipse("Poplar Isle", 1.9, -1.1, 0.24, 0.40, 0.25),
            new GeoEllipse("Midbay Island", 1.2, -0.2, 0.18, 0.14),
            new GeoEllipse("Gannet Rock", -0.55, 0.62, 0.06, 0.045),
            new GeoEllipse("Heron Island", -0.6, 1.5, 0.26, 0.2),
            new GeoEllipse("Talon Headlands", -1.9, 2.15, 0.75, 0.32),
        };

        /// <summary>Bayshore International's runways, filled out into the bay.</summary>
        public static readonly GeoPoly AirportFill = new GeoPoly("Bayshore fill", 0.5, -2.0, 1.45, -2.0, 1.45, -3.0, 0.5, -3.0);

        public static readonly GeoEllipse[] Islands =
        {
            new GeoEllipse("Sentinel Isles", 6.8, -14.6, 0.9, 0.28, 0.08),
            new GeoEllipse("Sentinel Isles", 8.6, -14.85, 0.7, 0.25, 0.05),
            new GeoEllipse("Sentinel Isles", 10.15, -15.1, 0.45, 0.2),
            new GeoEllipse("Sentinel Isles", 5.7, -14.35, 0.35, 0.18),
            new GeoEllipse("Isla Coral", 12.6, -17.6, 1.0, 0.32, 0.45),
            new GeoEllipse("Seal Rock", -7.9, 11.2, 0.12, 0.1),
        };

        public readonly struct Lake
        {
            public readonly GeoEllipse Shape;
            public readonly double Level;
            public Lake(GeoEllipse shape, double level) { Shape = shape; Level = level; }
        }

        public static readonly Lake[] Lakes =
        {
            new Lake(new GeoEllipse("Mirrormere Lake", 7.7, 5.2, 0.45, 0.8), 520),
            new Lake(new GeoEllipse("Saltmere", 19.7, -16.5, 1.1, 0.6, -0.5), 2),
            new Lake(new GeoEllipse("Hesper Reservoir", 0.3, 14.8, 0.5, 0.3, 0.6), 260),
            new Lake(new GeoEllipse("Talon Reservoir", -1.9, 3.6, 0.18, 0.1, 0.3), 110),
            new Lake(new GeoEllipse("Corvo Reservoir", 6.0, -0.6, 0.25, 0.12, -0.4), 80),
            new Lake(new GeoEllipse("Granite Tarn", 12.3, 0.6, 0.12, 0.08), 980),
        };

        public readonly struct River
        {
            public readonly GeoLine Line;
            public readonly double HalfWidthKm;
            public River(GeoLine line, double hw) { Line = line; HalfWidthKm = hw; }
        }

        public static readonly River[] Rivers =
        {
            new River(new GeoLine("Kingsfork River", 3.5, 3.45, 4.4, 4.6, 4.25, 5.7, 3.4, 8.0, 2.0, 10.5, 0.6, 13.0, 0.25, 14.6), 0.035),
            new River(new GeoLine("Orchard River", 3.5, 3.45, 4.8, 3.2, 5.6, 1.2, 6.6, -1.0, 7.8, -3.2, 8.9, -5.4, 9.2, -7.0), 0.025),
            new River(new GeoLine("Carver Strait", 3.4, 3.2, 3.9, 3.35, 4.6, 3.3), 0.08),
            new River(new GeoLine("Rio Ocaso", 22.0, -10.35, 22.25, -12.5, 22.15, -15.1, 21.75, -18.3), 0.04),
        };

        /// <summary>The valley floor (farm grid, rivers): flattened, no ridges.</summary>
        public static readonly GeoPoly Valley = new GeoPoly("Harvest Valley",
            -1.2, 14.0, 0.6, 11.0, 2.0, 8.0, 2.6, 6.0, 3.6, 3.4, 4.6, 0.5, 5.6, -1.6, 7.0, -3.8, 8.0, -6.0, 8.4, -8.5,
            9.2, -10.4, 10.8, -10.6, 11.0, -8.4, 11.1, -6.2, 10.6, -4.0, 9.6, -2.2, 8.2, -0.2, 7.2, 2.0, 6.4, 4.4,
            5.6, 6.6, 4.4, 9.0, 2.6, 11.6, 0.6, 14.4);

        /// <summary>Sand and scrub: the Ember Desert, Furnace Basin and the Calima Desert.</summary>
        public static readonly GeoPoly Desert = new GeoPoly("Ember Desert",
            12.9, -1.8, 13.9, -0.4, 15.3, -1.4, 17.5, -3.0, 22.1, -10.2, 22.3, -15.1, 21.9, -18.4, 17.0, -19.2, 16.6, -16.8,
            17.2, -15.2, 15.8, -13.8, 13.6, -13.2, 12.2, -12.2, 11.6, -11.2, 12.4, -9.6, 14.2, -7.4, 14.3, -4.6);

        // MARK: Mountains

        public readonly struct Ridge
        {
            public readonly GeoLine Line;
            public readonly double Height, HalfWidth;
            /// <summary>Steeper on the east side (escarpments): the east half-width is multiplied by this.</summary>
            public readonly double EastScale;
            public Ridge(double h, double hw, double eastScale, params double[] xy)
            {
                Line = new GeoLine("ridge", xy); Height = h; HalfWidth = hw; EastScale = eastScale;
            }
        }

        public static readonly Ridge[] Ridges =
        {
            new Ridge(520, 2.0, 1, -4.0, 17.5, -4.5, 14.0, -5.0, 11.0, -4.5, 8.5, -3.3, 6.6),                // Titan Coast range
            new Ridge(720, 2.0, 1, -2.6, 17.4, -1.5, 15.8, 0.2, 16.6, 2.2, 17.2),                               // Hesper Highlands
            new Ridge(900, 2.0, 0.8, 3.6, 17.5, 4.8, 14.0, 5.8, 11.5),                                          // northern Grizzlies
            new Ridge(1150, 3.0, 0.45, 5.8, 11.5, 6.8, 8.8, 7.0, 7.2, 8.4, 4.0, 9.6, 2.4, 10.8, 0.4, 11.8, -1.6, 12.8, -3.4, 13.5, -5.2, 13.6, -7.2, 13.0, -9.0, 12.0, -10.6), // the Grizzly crest
            new Ridge(300, 0.85, 1, -2.8, 2.2, -1.9, 3.0, -2.5, 4.4, -3.4, 5.0),                                 // Marin hills
            new Ridge(340, 1.0, 1, -0.6, 5.4, 0.3, 7.4, 1.0, 9.6),                                               // Vinara west
            new Ridge(300, 0.8, 1, 1.7, 5.0, 2.4, 7.0, 2.7, 8.4),                                                // Vinara east
            new Ridge(260, 0.7, 1, -0.75, -1.25, -0.45, -2.1, 0.0, -3.2, 0.8, -4.7, 1.8, -5.5),                  // peninsula spine
            new Ridge(250, 0.55, 1, 2.9, 2.4, 3.3, 1.2, 3.45, -0.2, 3.7, -1.6, 4.0, -3.0, 4.4, -4.6),            // Corvo Hills (East Bay)
            new Ridge(380, 1.1, 1, 5.4, -0.4, 5.6, -2.6, 6.0, -4.6, 6.6, -6.8, 7.2, -9.0, 7.6, -11.0),           // inner coast range
            new Ridge(520, 1.0, 1, 2.9, -7.2, 4.0, -8.6, 5.0, -10.0, 5.6, -11.4),                                // Grand Sur
            new Ridge(300, 0.9, 1, 4.6, -5.8, 5.6, -7.6, 6.6, -9.4),                                             // inner Grand Sur
            new Ridge(820, 1.0, 1, 6.0, -12.2, 8.0, -12.35, 10.0, -12.5, 11.5, -12.75, 13.0, -12.85, 14.8, -13.2, 16.0, -14.0), // Starline ranges
            new Ridge(360, 0.42, 1, 9.6, -13.55, 11.0, -13.85, 12.25, -14.1),                                    // Velvet hills (the sign)
            new Ridge(620, 0.9, 1, 16.3, -16.1, 16.6, -17.2, 16.9, -18.8),                                       // south ranges
            new Ridge(600, 0.9, 1, 11.8, -10.6, 10.4, -11.5, 9.0, -12.0),                                        // Windgate
            new Ridge(380, 0.55, 1, 15.2, -8.5, 16.4, -9.4),
            new Ridge(420, 0.6, 1, 18.0, -11.0, 19.5, -12.4),
            new Ridge(360, 0.55, 1, 20.5, -14.0, 21.2, -15.8),
            new Ridge(600, 0.55, 1, 16.0, -4.8, 16.3, -6.2, 16.9, -7.6),                                         // Furnace range
            new Ridge(700, 0.6, 1, 15.4, -2.6, 15.7, -4.4),                                                      // White peaks
            new Ridge(320, 0.6, 1, 18.6, -5.4, 19.2, -7.0),
        };

        public readonly struct Peak
        {
            public readonly double X, Y, Height, Radius;
            public Peak(double x, double y, double h, double r) { X = x; Y = y; Height = h; Radius = r; }
        }

        public static readonly Peak[] Peaks =
        {
            new Peak(1.5, 15.6, 1500, 1.6),     // Mount Hesper (a volcano)
            new Peak(3.95, -0.55, 600, 0.8),    // Mount Corvo
            new Peak(-2.2, 3.2, 420, 0.7),      // Mount Talon
            new Peak(13.55, -5.2, 1420, 1.1),   // Mount Kodiak, the highest point
            new Peak(11.2, -0.45, 980, 0.5),    // Granite Crown (a dome over the valley)
            new Peak(-1.29, 0.23, 32, 0.32),    // Gull Head (the Dawnline Bridge's south end)
            new Peak(-1.95, 2.35, 62, 0.5),     // the Marin headlands at the bridge's north end
        };

        /// <summary>Basins pushed down: Furnace Basin below sea level, the Saltmere sink.</summary>
        public static readonly Peak[] Basins =
        {
            new Peak(17.1, -6.0, -60, 1.0),
            new Peak(19.7, -16.5, -20, 1.6),
        };

        // MARK: Queries

        /// <summary>Open water at a geo point: ocean, bay, lake or river (Port Aurora itself is not answered here).</summary>
        public static StateBiome? WaterAt(double x, double y)
        {
            bool inOutline = Outline.Contains(x, y);
            if (!inOutline)
            {
                if (SeaSide.Contains(x, y) && !IsIsland(x, y)) return StateBiome.Ocean;
                if (!SeaSide.Contains(x, y)) return null;   // out of state: not water
            }
            if (inOutline && Bay.Contains(x, y) && !IsBayLand(x, y)) return StateBiome.Bay;
            for (int i = 0; i < Lakes.Length; i++) if (Lakes[i].Shape.Contains(x, y)) return StateBiome.Lake;
            for (int i = 0; i < Rivers.Length; i++)
            {
                var r = Rivers[i];
                if (r.Line.BoxNear(x, y, r.HalfWidthKm) && r.Line.Distance(x, y, r.HalfWidthKm + 0.001) <= r.HalfWidthKm) return StateBiome.River;
            }
            return null;
        }

        static bool IsIsland(double x, double y)
        {
            for (int i = 0; i < Islands.Length; i++) if (Islands[i].Contains(x, y)) return true;
            return false;
        }

        static bool IsBayLand(double x, double y)
        {
            for (int i = 0; i < BayLand.Length; i++) if (BayLand[i].Contains(x, y)) return true;
            return AirportFill.Contains(x, y);
        }

        /// <summary>Outside the state on the land side (Nevada-like / the southern border): walled off.</summary>
        public static bool OutOfState(double x, double y) => !Outline.Contains(x, y) && !SeaSide.Contains(x, y);

        /// <summary>Land inside the state (islands included).</summary>
        public static bool IsLand(double x, double y) => !OutOfState(x, y) && WaterAt(x, y) == null;

        /// <summary>Distance (km, capped) to the nearest shoreline of any water (coast, bay, lakes, rivers, islands).</summary>
        public static double ShoreDistance(double x, double y, double cap = 3.0) => ShoreDistance(x, y, cap, true);

        /// <summary>Distance to the shore; `inland` false counts only the sea and the bay (for the coast's falloff).</summary>
        public static double ShoreDistance(double x, double y, double cap, bool inland)
        {
            double d = cap;
            // The coast: only the sea-side polygon's coastal edges matter (its far corners are off-map).
            d = Math.Min(d, SeaSide.EdgeDistance(x, y, d));
            d = Math.Min(d, Bay.EdgeDistance(x, y, d));
            for (int i = 0; i < BayLand.Length; i++) if (BayLand[i].Norm(x, y) < 1 + d / BayLand[i].RX + 0.5) d = Math.Min(d, BayLand[i].RimDistance(x, y));
            d = Math.Min(d, AirportFill.EdgeDistance(x, y, d));
            for (int i = 0; i < Islands.Length; i++) if (Islands[i].Norm(x, y) < 3) d = Math.Min(d, Islands[i].RimDistance(x, y));
            if (!inland) return d;
            for (int i = 0; i < Lakes.Length; i++) if (Lakes[i].Shape.Norm(x, y) < 3) d = Math.Min(d, Lakes[i].Shape.RimDistance(x, y));
            for (int i = 0; i < Rivers.Length; i++)
            {
                var r = Rivers[i];
                if (!r.Line.BoxNear(x, y, d + r.HalfWidthKm)) continue;
                d = Math.Min(d, Math.Abs(r.Line.Distance(x, y, d + r.HalfWidthKm) - r.HalfWidthKm));
            }
            return d;
        }

        /// <summary>How much of the valley floor a point is on, 0…1 (smooth over 0.7 km at its edge).</summary>
        public static double ValleyWeight(double x, double y)
        {
            if (!Valley.BoxNear(x, y, 0.8)) return 0;
            double e = Valley.EdgeDistance(x, y, 0.8);
            bool inside = Valley.Contains(x, y);
            return inside ? 0.5 + 0.5 * Geo.Smooth(0, 0.7, e) : 0.5 - 0.5 * Geo.Smooth(0, 0.7, e);
        }

        public static bool InDesert(double x, double y) => Desert.Contains(x, y);

        /// <summary>
        /// Ground height in metres (visual and for aircraft; the street sim is flat). Sea level 0, the sea bed below,
        /// lakes at their level. Smooth at road scale (ridges are 400 m+ wide, noise at 300 m+), so roads can lie on it.
        /// Port Aurora is at 0 and the ground eases down to meet it within 220 m of its edge.
        /// </summary>
        public static double Height(double x, double y)
        {
            if (OutOfState(x, y) && !SeaSide.Contains(x, y))
            {
                // Beyond the border: keep the landform going (seen from the air), a little lower.
                return Math.Max(6, Land(x, y, 3.0) * 0.85);
            }
            var water = WaterAt(x, y);
            double shore = ShoreDistance(x, y, 3.0, water != null);
            double h;
            if (water == StateBiome.Ocean || water == StateBiome.Bay)
                h = -2.0 - Math.Min(shore * 55.0, 40.0);
            else if (water == StateBiome.Lake)
            {
                double level = LakeLevel(x, y);
                h = level - 2.0 - Math.Min(shore * 40.0, 25.0);
            }
            else if (water == StateBiome.River)
                h = Land(x, y, 0) - 4.0;
            else
                h = Land(x, y, shore);
            // Port Aurora sits at street level; ease everything to 0 at its edge.
            double dpa = SolaraFrame.DistanceToPortAurora(x, y);
            if (dpa < 0.22) h *= Geo.Smooth(0.0, 0.22, dpa);
            return h;
        }

        public static double LakeLevel(double x, double y)
        {
            double best = 0, bestN = double.MaxValue;
            for (int i = 0; i < Lakes.Length; i++)
            {
                double n = Lakes[i].Shape.Norm(x, y);
                if (n < bestN) { bestN = n; best = Lakes[i].Level; }
            }
            return best;
        }

        /// <summary>Land height before Port Aurora's blend. `shore` is the distance to water (km).</summary>
        static double Land(double x, double y, double shore)
        {
            double valley = ValleyWeight(x, y);
            // Ridges: the highest one plus a little of the others; strength varies along them.
            double top = 0, sum = 0;
            for (int i = 0; i < Ridges.Length; i++)
            {
                var r = Ridges[i];
                double reach = r.HalfWidth * 1.05;
                if (!r.Line.BoxNear(x, y, reach)) continue;
                double d = r.Line.Distance(x, y, out double along, reach);
                if (d >= reach) continue;
                // Steeper escarpment on the east side: measure the east side with a shorter half-width.
                double hw = r.HalfWidth;
                if (r.EastScale != 1)
                {
                    var p = r.Line.At(along, out var dir);
                    double side = (x - p.X) * dir.Y - (y - p.Y) * dir.X;   // > 0: right of the line's direction
                    bool east = dir.Y < 0 ? side < 0 : side > 0;            // lines run north→south: right is west
                    if (east) hw *= r.EastScale;
                    if (d >= hw) continue;
                }
                double t = d / hw;
                double prof = Math.Pow(Math.Max(0, 1 - t * t), 1.6);
                double strength = 0.72 + 0.56 * Geo.Fbm(along * 1.4 + i * 3.1, i * 1.7, 11);
                double c = r.Height * prof * strength;
                sum += c;
                if (c > top) top = c;
            }
            double ridges = top + 0.22 * (sum - top);
            for (int i = 0; i < Peaks.Length; i++)
            {
                var p = Peaks[i];
                double dx = x - p.X, dy = y - p.Y;
                double d2 = (dx * dx + dy * dy) / (p.Radius * p.Radius);
                if (d2 >= 1) continue;
                double c = p.Height * Math.Pow(1 - d2, 1.5);
                if (c > ridges) ridges = c + 0.15 * ridges; else ridges += 0.15 * c;
            }
            // Crags on high ground.
            if (ridges > 250) ridges += (ridges - 250) * 0.22 * (Geo.Ridged(x * 2.4, y * 2.4, 21) - 0.45);
            ridges *= 1 - valley;
            // Rolling ground everywhere, gentler on the valley floor (which rises a little to its ends).
            double rolling = 22 * Geo.Fbm(x * 1.6, y * 1.6, 31) + 10 * Geo.Fbm(x * 4.3, y * 4.3, 37);
            double floor = 18 + 0.9 * Math.Abs(y + 1.5) + 8 * Geo.Fbm(x * 0.9, y * 0.9, 41);
            double h = Geo.Lerp(rolling + 6, floor, valley) + ridges;
            for (int i = 0; i < Basins.Length; i++)
            {
                var b = Basins[i];
                double dx = x - b.X, dy = y - b.Y;
                double d2 = (dx * dx + dy * dy) / (b.Radius * b.Radius);
                if (d2 < 1) h = Geo.Lerp(h, b.Height + 6, Math.Pow(1 - d2, 1.2) * 0.85);
            }
            // Lakes sit in their basins: the shore rises from the lake's level.
            for (int i = 0; i < Lakes.Length; i++)
            {
                var l = Lakes[i];
                double n = l.Shape.Norm(x, y);
                if (n < 2.2) h = Geo.Lerp(l.Level + 1.5 + (n - 1) * l.Shape.MaxR * 60, h, Geo.Smooth(1.0, 2.2, n));
            }
            // The coast: beaches and bluffs ease into the water.
            double coast = 1.2 + Math.Min(shore * 30.0, 6.0);
            h = Geo.Lerp(coast, h, Geo.Smooth(0.0, 0.35, shore));
            return h;
        }

        /// <summary>The ground cover at a point (land only; water returns its kind).</summary>
        public static StateBiome BiomeAt(double x, double y, double h)
        {
            var water = WaterAt(x, y);
            if (water != null) return water.Value;
            double shore = ShoreDistance(x, y, 0.1);
            bool ocean = shore < 0.06 && OceanNear(x, y);
            if (ocean && h < 6) return StateBiome.Beach;
            if (InDesert(x, y))
            {
                if (h > 900) return StateBiome.Granite;
                if (Lakes[1].Shape.Norm(x, y) < 1.25) return StateBiome.SaltFlat;
                if (Basins[0].X - 0.8 < x && x < Basins[0].X + 0.8 && Math.Abs(y - Basins[0].Y) < 1.0) return StateBiome.SaltFlat;
                return h > 330 ? StateBiome.DesertRange : StateBiome.Desert;
            }
            if (h > 1250) return StateBiome.Snow;
            if (h > 980) return StateBiome.Granite;
            double v = ValleyWeight(x, y);
            if (v > 0.55)
            {
                // The delta's marshes where the rivers meet the bay.
                if (x > 3.3 && x < 5.2 && y > 2.6 && y < 4.0) return StateBiome.Marsh;
                return StateBiome.Farmland;
            }
            // North coast: redwoods west of the coast range crest; pine in the mountains; oak and golden hills between.
            if (y > 4.8 && x < -2.6 && h < 650) return StateBiome.Redwood;
            if (h > 420 || (y > 12 && h > 250)) return StateBiome.Pine;
            if (y < -11.2) return StateBiome.Chaparral;
            return Geo.Fbm(x * 3.1, y * 3.1, 51) > 0.56 ? StateBiome.Oak : StateBiome.GoldenHills;
        }

        static bool OceanNear(double x, double y) =>
            WaterAt(x + 0.05, y) == StateBiome.Ocean || WaterAt(x - 0.05, y) == StateBiome.Ocean ||
            WaterAt(x, y + 0.05) == StateBiome.Ocean || WaterAt(x, y - 0.05) == StateBiome.Ocean;
    }
}
