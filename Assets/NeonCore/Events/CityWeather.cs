using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 8 (phase 17): what the weather events do to the street, kept light. Marine fog sits thickest over the bay
    /// neighbourhoods; a heatwave sends people walking for the shade of the park trees and fills the beach; a
    /// thunderstorm brings the rain (the sim's wet grip) and slows everyday traffic a little.
    /// </summary>
    public static class CityWeather
    {
        /// <summary>The neighbourhoods on the water, where the fog bank sits.</summary>
        public static readonly string[] BayAreas =
        {
            "Brightwater Wharf", "Ironside Terminal", "Sundial Beach", "Harborline Expressway", "Brisa Boulevard", "Gull Point",
        };

        /// <summary>How much of the fog reaches the hills.</summary>
        public const double HillFog = 0.35;
        /// <summary>Everyday traffic's top speed in a full storm (share of the usual cruise).</summary>
        public const double StormTraffic = 0.78;

        public static bool IsBayArea(string name)
        {
            for (int i = 0; i < BayAreas.Length; i++) if (BayAreas[i] == name) return true;
            return false;
        }

        /// <summary>Fog thickness at a place for a fog night of `strength`.</summary>
        public static double FogAt(District d, Vec2 p, double strength) =>
            strength <= 0 ? 0 : IsBayArea(d.NeighborhoodName(p)) ? strength : strength * HillFog;

        public static double TrafficScale(WeatherEvent k, double strength) =>
            k == WeatherEvent.Thunderstorm ? 1 - (1 - StormTraffic) * Math.Max(0, Math.Min(1, strength)) : 1;

        /// <summary>The storm's rain: on once the storm has properly arrived.</summary>
        public static bool Raining(WeatherEvent k, double strength) => k == WeatherEvent.Thunderstorm && strength > 0.2;

        /// <summary>Caps everyday drivers' cruise speed (1 = normal). Returns how many cars it set.</summary>
        public static int PaceTraffic(City city, double scale)
        {
            if (city == null) return 0;
            double cap = TrafficRules.CruiseSpeed * Math.Max(0.3, Math.Min(1, scale));
            int n = 0;
            var list = city.Traffic;
            for (int i = 0; i < list.Count; i++)
            {
                var car = list[i];
                if (car.Driver.SpeedCap != cap) { car.Driver.SpeedCap = cap; n++; }
            }
            return n;
        }

        /// <summary>How many everyday cars are capped below cruising speed right now.</summary>
        public static int CappedCars(City city)
        {
            if (city == null) return 0;
            int n = 0;
            var list = city.Traffic;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Driver.SpeedCap is double c && c < TrafficRules.CruiseSpeed) n++;
            return n;
        }

        static bool Shady(TileKind k) => k == TileKind.Plaza || k == TileKind.Forest;

        /// <summary>The nearest shade (a park's trees, a plaza) within `maxDistance` that can be walked to in a straight
        /// line, or null.</summary>
        public static Vec2? Shade(District d, Vec2 from, double maxDistance)
        {
            var c = d.Coord(from);
            int reach = (int)Math.Ceiling(maxDistance / d.TileSize);
            Vec2? best = null;
            double bestD = maxDistance;
            for (int dr = -reach; dr <= reach; dr++)
                for (int dc = -reach; dc <= reach; dc++)
                {
                    var t = new TileCoord(c.Col + dc, c.Row + dr);
                    if (!Shady(d.Tile(t))) continue;
                    var at = d.Center(t);
                    double dist = (at - from).Length;
                    if (dist >= bestD || !ClearLine(d, from, at)) continue;
                    bestD = dist;
                    best = at;
                }
            return best;
        }

        /// <summary>No building, fence or water between two points (sampled every quarter tile).</summary>
        public static bool ClearLine(District d, Vec2 a, Vec2 b)
        {
            var delta = b - a;
            int n = Math.Max(1, (int)Math.Ceiling(delta.Length / (d.TileSize * 0.25)));
            for (int i = 1; i <= n; i++)
                if (d.Tile(a + delta * ((double)i / n)).IsSolid()) return false;
            return true;
        }

        /// <summary>A heatwave nudge: a few of the people strolling near the player turn for the nearest shade. Returns
        /// how many turned. Only people on a plain walk (no crossing, bus or door errand) are touched.</summary>
        public static int SeekShade(Crowd crowd, District d, Vec2 player, double radius, int max, ref SplitMix64 rng)
        {
            if (crowd == null || max <= 0) return 0;
            int turned = 0;
            var people = crowd.People;
            for (int i = 0; i < people.Count && turned < max; i++)
            {
                var p = people[i];
                if (p.Mode != PedestrianMode.Walk || p.Errand != PedestrianErrand.None) continue;
                if ((p.Position - player).Length > radius) continue;
                if (Shady(d.Tile(p.Target)) || Shady(d.Tile(p.Position))) continue;
                if (LifeRandom.Unit(ref rng) > 0.5) continue;
                if (!(Shade(d, p.Position, 70 * PointsPerMetre) is Vec2 shade)) continue;
                // Somewhere in the shade, not all on the same spot.
                var jitter = new Vec2((LifeRandom.Unit(ref rng) - 0.5) * 80, (LifeRandom.Unit(ref rng) - 0.5) * 80);
                p.Target = d.Tile(shade + jitter).IsSolid() ? shade : shade + jitter;
                p.Pace = Math.Min(p.Pace > 0 ? p.Pace : Crowd.WalkSpeed, Crowd.WalkSpeed) * 0.85;   // too hot to hurry
                people[i] = p;
                turned++;
            }
            return turned;
        }

        public const double PointsPerMetre = 12.8;

        /// <summary>Sundial Beach's sand (between the boardwalk and the water): where the heatwave's extra beachgoers
        /// lie and stand. `count` deterministic spots.</summary>
        public static List<Vec2> BeachSpots(District d, int count, ulong seed)
        {
            var list = new List<Vec2>(count);
            var rng = new SplitMix64(seed | 1);
            for (int tries = 0; list.Count < count && tries < count * 40; tries++)
            {
                double col = 103 + LifeRandom.Unit(ref rng) * 6.6, row = 28 + LifeRandom.Unit(ref rng) * 22;
                var at = new Vec2(col * d.TileSize, (d.Rows - row) * d.TileSize);
                if (d.Tile(at) != TileKind.Sand) continue;
                bool apart = true;
                foreach (var o in list) if ((o - at).Length < 3 * PointsPerMetre) { apart = false; break; }
                if (apart) list.Add(at);
            }
            return list;
        }
    }
}
