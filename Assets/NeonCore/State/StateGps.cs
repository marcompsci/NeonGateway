using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 9: GPS routes across Solara State. Short trips (both ends in Port Aurora, or close together) keep the
    /// tile route the GPS always used; longer ones go street → nearest junction (a tile route) → the state road graph
    /// (A*, <see cref="SolaraRoads.Route"/>) → the junction nearest the target → street (a tile route). Allocates only
    /// when it plans (like the old recompute).
    /// </summary>
    public static class StateGps
    {
        /// <summary>Trips shorter than this (points, about 1.2 km) inside the city use the plain tile route.</summary>
        public const double LocalReach = 15000;

        /// <summary>Fills `points` (sim) with a route from `from` to `to` over the state network. False to let the
        /// caller use the plain tile route (short trips, or no state around this district).</summary>
        public static bool Fill(District d, Vec2 from, Vec2 to, List<Vec2> points)
        {
            if (d == null || !d.HasOuter) return false;
            var b = d.Bounds;
            bool bothInCity = b.Contains(from) && b.Contains(to);
            if (bothInCity || (from - to).Length < LocalReach) return false;
            var route = Plan(d, from, to);
            if (route == null || route.Count < 2) return false;
            points.Clear();
            points.AddRange(route);
            return true;
        }

        /// <summary>The whole route in sim points, or null.</summary>
        public static List<Vec2> Plan(District d, Vec2 from, Vec2 to)
        {
            var net = SolaraRoads.Net;
            var gFrom = SolaraFrame.ToGeo(from);
            var gTo = SolaraFrame.ToGeo(to);
            var mid = net.Route(gFrom, gTo, out _);
            if (mid == null || mid.Count == 0) return null;
            var output = new List<Vec2>(mid.Count + 256);
            // Street to the first junction.
            var first = SolaraFrame.ToSim(mid[0]);
            AppendLocal(d, from, first, output);
            for (int i = 0; i < mid.Count; i++) output.Add(SolaraFrame.ToSim(mid[i]));
            // Last junction to the target.
            var last = SolaraFrame.ToSim(mid[mid.Count - 1]);
            var tail = new List<Vec2>();
            AppendLocal(d, last, to, tail);
            if (tail.Count > 0) tail.RemoveAt(0);
            output.AddRange(tail);
            output.Add(to);
            Thin(output);
            return output;
        }

        /// <summary>A tile route between two nearby points (capped search); a straight line when there is none.</summary>
        static void AppendLocal(District d, Vec2 a, Vec2 b, List<Vec2> into)
        {
            var ta = Near(d, a); var tb = Near(d, b);
            List<TileCoord> tiles = null;
            if ((a - b).Length < 40000 && ta is TileCoord ca && tb is TileCoord cb) tiles = d.DrivingRoute(ca, cb);
            if (tiles != null && tiles.Count > 0)
            {
                into.Add(a);
                for (int i = 0; i < tiles.Count; i++) into.Add(d.Center(tiles[i]));
                return;
            }
            int n = Math.Max(1, (int)((b - a).Length / 128));
            for (int i = 0; i <= n; i++) into.Add(a + (b - a) * (i / (double)n));
        }

        static TileCoord? Near(District d, Vec2 p)
        {
            var s = GpsRoute.Snap(d, p);
            return s == null ? (TileCoord?)null : d.Coord(s.Value);
        }

        /// <summary>Drops points closer than 6 m to the previous one (keeps the ends).</summary>
        static void Thin(List<Vec2> pts)
        {
            if (pts.Count < 3) return;
            int w = 1;
            for (int i = 1; i < pts.Count - 1; i++)
                if ((pts[i] - pts[w - 1]).Length >= 77) pts[w++] = pts[i];
            pts[w++] = pts[pts.Count - 1];
            pts.RemoveRange(w, pts.Count - w);
        }

        /// <summary>Road length of a route (points).</summary>
        public static double Length(List<Vec2> pts)
        {
            double s = 0;
            for (int i = 1; i < pts.Count; i++) s += (pts[i] - pts[i - 1]).Length;
            return s;
        }
    }

    /// <summary>What a region's streets look like: how busy, which cars, how many walkers.</summary>
    public readonly struct RegionMix
    {
        public readonly string Region;
        /// <summary>Traffic and pedestrians, 0…1 of the city's.</summary>
        public readonly double Traffic, Walkers, Parked;
        /// <summary>Vehicles to draw from (traffic and parked), most common first.</summary>
        public readonly VehicleID[] Cars;
        public RegionMix(string region, double traffic, double walkers, double parked, params VehicleID[] cars)
        {
            Region = region; Traffic = traffic; Walkers = walkers; Parked = parked; Cars = cars;
        }
    }

    /// <summary>
    /// Round 9: state-scale density. Ambient traffic, walkers and parked cars only exist near the player; this says
    /// how many and which, by what kind of place the player is in (farm trucks in the valley, pickups in the
    /// mountains, exotics in the mansion hills, nobody on the desert floor).
    /// </summary>
    public static class StateDensity
    {
        static readonly VehicleID[] City = { VehicleID.Seabreeze, VehicleID.Summit, VehicleID.Dorado, VehicleID.Solace, VehicleID.Vesper, VehicleID.Flicker };
        // Work vans and SUVs stand in for farm trucks and pickups until the fleet has them. The round-9 exotics are
        // looked up by name so this builds with or without them.
        static VehicleID Id(string name, VehicleID fallback) => Enum.TryParse(name, out VehicleID v) ? v : fallback;
        static readonly VehicleID[] Farm = { VehicleID.Ridgeback, VehicleID.Summit, VehicleID.Ridgeback, VehicleID.Dorado, Id("FlatbedTow", VehicleID.Ridgeback) };
        static readonly VehicleID[] Mountain = { VehicleID.Summit, VehicleID.Ridgeback, VehicleID.Summit, Id("DirtBike", VehicleID.Flicker) };
        static readonly VehicleID[] Rich = { Id("Tempesta", VehicleID.Vesper), Id("Sovereign", VehicleID.Solace), Id("Brezza", VehicleID.Vesper), Id("Regent", VehicleID.Solace), Id("Raijin", VehicleID.Flicker), VehicleID.Solace, Id("Vierling", VehicleID.Dorado) };
        static readonly VehicleID[] Desert = { VehicleID.Ridgeback, VehicleID.Dorado, VehicleID.Summit, Id("Drifter", VehicleID.Flicker) };

        public static RegionMix At(Vec2 sim)
        {
            var b = District.PortAurora.Bounds;
            if (b.Contains(sim)) return new RegionMix("Port Aurora", 1, 1, 1, City);
            var g = SolaraFrame.ToGeo(sim);
            var t = SolaraTowns.At(g.X, g.Y);
            if (t != null)
            {
                switch (t.Kind)
                {
                    case TownKind.Downtown: return new RegionMix(t.Name, 1, 1, 1, City);
                    case TownKind.Mansion: return new RegionMix(t.Name, 0.45, 0.25, 0.8, Rich);
                    case TownKind.Hood: return new RegionMix(t.Name, 0.7, 0.9, 1, City);
                    case TownKind.Industrial: return new RegionMix(t.Name, 0.6, 0.3, 0.7, Farm);
                    case TownKind.FarmTown: return new RegionMix(t.Name, 0.45, 0.4, 0.6, Farm);
                    case TownKind.MountainVillage: return new RegionMix(t.Name, 0.3, 0.3, 0.5, Mountain);
                    case TownKind.DesertTown: return new RegionMix(t.Name, 0.3, 0.2, 0.4, Desert);
                    case TownKind.Resort: return new RegionMix(t.Name, 0.6, 0.6, 0.9, Rich);
                    case TownKind.Tech: return new RegionMix(t.Name, 0.8, 0.6, 0.9, City);
                    default: return new RegionMix(t.Name, 0.7, 0.6, 0.9, City);
                }
            }
            string region = SolaraTowns.RegionAt(g.X, g.Y);
            if (region == "Harvest Valley" || region == "Reedwater Delta") return new RegionMix(region, 0.35, 0.03, 0.15, Farm);
            if (region == "Grizzly Mountains" || region == "Hesper Highlands" || region == "Titan Coast") return new RegionMix(region, 0.25, 0.02, 0.1, Mountain);
            if (region.Contains("Desert") || region == "Furnace Basin") return new RegionMix(region, 0.2, 0, 0.05, Desert);
            return new RegionMix(region, 0.4, 0.05, 0.2, City);
        }

        /// <summary>How many of the city's `cityCount` ambient cars to keep around the player here.</summary>
        public static int TrafficCount(Vec2 sim, int cityCount) => Math.Max(0, (int)Math.Round(cityCount * At(sim).Traffic));

        /// <summary>The model for the n-th car spawned at a place (deterministic).</summary>
        public static VehicleID CarFor(Vec2 sim, int n)
        {
            var cars = At(sim).Cars;
            return cars[Math.Abs(n) % cars.Length];
        }
    }
}
