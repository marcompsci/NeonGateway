using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A place worth finding in Port Aurora.</summary>
    public readonly struct Landmark
    {
        public readonly string Id, Name, Blurb;
        public readonly Vec2 Position;
        /// <summary>Found by coming this close (points).</summary>
        public readonly double Radius;

        public Landmark(string id, string name, string blurb, Vec2 position, double radius)
        {
            Id = id; Name = name; Blurb = blurb; Position = position; Radius = radius;
        }
    }

    /// <summary>
    /// Round 5 discovery: neighbourhoods count as found the first time the player is in one, landmarks when they come
    /// close. Each pays a little; finding everything pays the Port Aurora completion bonus. The phone's Aurora app lists
    /// it all; the taxi only goes to neighbourhoods already found.
    /// </summary>
    public static class Discovery
    {
        public const int AreaReward = 50, LandmarkReward = 100, CompletionReward = 1_500;

        static readonly District D = District.PortAurora;
        static Vec2 T(int c, int r) => D.Center(new TileCoord(c, r));

        public static readonly IReadOnlyList<Landmark> Landmarks = new[]
        {
            new Landmark("wheel", "The Sundial Wheel", "The big wheel at the end of Sundial Pier, lit every night.", T(114, 35), 520),
            new Landmark("pier", "Sundial Pier", "Planks, gulls and the best sunsets in town.", T(109, 37), 300),
            new Landmark("plaza", "Aurora Plaza", "The fountains and the glass towers of Aurora Center.", T(46, 31), 320),
            new Landmark("heightsPark", "Lantern Heights Park", "Lanterns in the trees and the whole bay below.", T(22, 6), 320),
            new Landmark("lookout", "Gull Point Lookout", "Cliffs, wind and the lighthouse beam.", T(102, 13), 320),
            new Landmark("fishMarket", "Brightwater Fish Market", "Ice, shouting and the morning catch.", T(81, 58), 320),
            new Landmark("cranes", "Ironside Cranes", "The container cranes that never sleep.", T(47, 59), 380),
            new Landmark("casaPaloma", "Casa Paloma", "A courtyard of tiles and bougainvillea.", T(81, 5), 300),
            new Landmark("satellite", "The Satellite Diner", "Chrome, neon and Juno's night window.", T(87, 33), 300),
            new Landmark("skatePlaza", "Sundial Skate Plaza", "Ramps on the sand. Bring a board.", T(105, 45), 320),
        };

        static readonly Dictionary<District, List<string>> areas = new Dictionary<District, List<string>>();

        /// <summary>The district's neighbourhood names, each once, in map order.</summary>
        public static IReadOnlyList<string> Areas(District d)
        {
            lock (areas)
            {
                if (areas.TryGetValue(d, out var list)) return list;
                list = new List<string>();
                foreach (var n in d.Neighborhoods) if (!list.Contains(n.Name)) list.Add(n.Name);
                areas[d] = list;
                return list;
            }
        }

        public static int AreasFound(PlayerProgress p, District d)
        {
            int n = 0;
            var list = Areas(d);
            for (int i = 0; i < list.Count; i++) if (p.Log.Areas.Contains(list[i])) n++;
            return n;
        }

        public static int LandmarksFound(PlayerProgress p)
        {
            int n = 0;
            for (int i = 0; i < Landmarks.Count; i++) if (p.Log.Landmarks.Contains(Landmarks[i].Id)) n++;
            return n;
        }

        public static int Total(District d) => Areas(d).Count + Landmarks.Count;
        public static int Found(PlayerProgress p, District d) => AreasFound(p, d) + LandmarksFound(p);
        public static double Completion(PlayerProgress p, District d) => (double)Found(p, d) / Math.Max(1, Total(d));
        public static bool Complete(PlayerProgress p, District d) => Found(p, d) >= Total(d);

        /// <summary>
        /// The player is at `position`: anything new is filed, paid and added to `found` (names, for the toasts). Returns
        /// the credits paid (0 most frames). Allocation-free when there's nothing new.
        /// </summary>
        public static int Visit(PlayerProgress p, District d, Vec2 position, List<string> found, double now = 0)
        {
            found?.Clear();
            int paid = 0;
            var log = p.Log;
            string area = d.NeighborhoodName(position);
            if (!ReferenceEquals(area, d.Name) && area != d.Name && !log.Areas.Contains(area))
            {
                log.Areas.Add(area);
                found?.Add(area);
                paid += AreaReward;
            }
            for (int i = 0; i < Landmarks.Count; i++)
            {
                var l = Landmarks[i];
                if ((l.Position - position).Length > l.Radius || log.Landmarks.Contains(l.Id)) continue;
                log.Landmarks.Add(l.Id);
                found?.Add(l.Name);
                paid += LandmarkReward;
            }
            if (paid > 0 && !log.CompletionPaid && Complete(p, d))
            {
                log.CompletionPaid = true;
                paid += CompletionReward;
                found?.Add("Port Aurora: every neighbourhood and landmark");
            }
            if (paid > 0) p.Earn(paid, LedgerCategory.Prizes, "Exploring Port Aurora", now);
            return paid;
        }
    }

    /// <summary>Round 5 taxi: from the phone, a cab to any neighbourhood the player has found, for a fare.</summary>
    public static class TaxiService
    {
        public const int BaseFare = 40;
        /// <summary>Fare per tile of straight-line distance.</summary>
        public const double PerTile = 3.0;

        public enum Refusal { NotFound, Wanted, OnJob, InVehicle, NoCash, AlreadyThere }

        static readonly Dictionary<(District, string), Vec2> ranks = new Dictionary<(District, string), Vec2>();

        /// <summary>Where the cab drops off in a neighbourhood: a footpath beside a road, nearest the middle of its
        /// first (largest) area.</summary>
        public static Vec2 Rank(District d, string area)
        {
            lock (ranks)
            {
                if (ranks.TryGetValue((d, area), out var v)) return v;
                Rect? rect = null;
                foreach (var n in d.Neighborhoods) if (n.Name == area) { rect = n.Rect; break; }
                var centre = rect?.Center ?? d.Bounds.Center;
                var c = d.Coord(centre);
                Vec2? Search(bool insideOnly)
                {
                    Vec2? found = null;
                    double bestD = double.MaxValue;
                    for (int dr = -14; dr <= 14; dr++)
                        for (int dc = -14; dc <= 14; dc++)
                        {
                            var t = new TileCoord(c.Col + dc, c.Row + dr);
                            var k = d.Tile(t);
                            if (k.IsSolid() || k.IsRoad() || k.IsOffRoad()) continue;
                            var p = d.Center(t);
                            if (insideOnly && rect is Rect r && !r.Contains(p)) continue;
                            bool byRoad = d.Tile(new TileCoord(t.Col + 1, t.Row)) == TileKind.Road || d.Tile(new TileCoord(t.Col - 1, t.Row)) == TileKind.Road
                                       || d.Tile(new TileCoord(t.Col, t.Row + 1)) == TileKind.Road || d.Tile(new TileCoord(t.Col, t.Row - 1)) == TileKind.Road;
                            if (!byRoad) continue;
                            double dist = (p - centre).Length + (k == TileKind.Sidewalk ? 0 : 200);
                            if (dist < bestD) { bestD = dist; found = p; }
                        }
                    return found;
                }
                var best = Search(true) ?? Search(false) ?? GpsRoute.Snap(d, centre) ?? centre;
                ranks[(d, area)] = best;
                return best;
            }
        }

        public static int Fare(District d, Vec2 from, string area)
        {
            double tiles = (Rank(d, area) - from).Length / d.TileSize;
            return (int)(Math.Round((BaseFare + tiles * PerTile) / 5, MidpointRounding.AwayFromZero) * 5);
        }

        public static Refusal? Check(PlayerProgress p, District d, string area, Vec2 from, int stars, bool onJob, bool inVehicle)
        {
            if (!p.Log.Areas.Contains(area)) return Refusal.NotFound;
            if (stars > 0) return Refusal.Wanted;
            if (onJob) return Refusal.OnJob;
            if (inVehicle) return Refusal.InVehicle;
            if ((Rank(d, area) - from).Length < 300) return Refusal.AlreadyThere;
            if (p.Credits < Fare(d, from, area)) return Refusal.NoCash;
            return null;
        }

        /// <summary>Pays the fare and counts the ride. `to` is where the player gets out. Null when it went ahead.</summary>
        public static Refusal? Ride(PlayerProgress p, District d, string area, Vec2 from, int stars, bool onJob, bool inVehicle,
                                    out Vec2 to, double now = 0)
        {
            to = from;
            var r = Check(p, d, area, from, stars, onJob, inVehicle);
            if (r != null) return r;
            int fare = Fare(d, from, area);
            p.Credits -= fare;
            p.Books.Record(-fare, LedgerCategory.Travel, $"Cab to {area}", now);
            p.Log.TaxiRides++;
            to = Rank(d, area);
            return null;
        }

        public static string Message(this Refusal r)
        {
            switch (r)
            {
                case Refusal.NotFound: return "The cab only goes where you've been. Explore it first.";
                case Refusal.Wanted: return "No cab will stop for you with Harbor Patrol on your tail.";
                case Refusal.OnJob: return "Finish your job first.";
                case Refusal.InVehicle: return "Step out of the vehicle to call a cab.";
                case Refusal.AlreadyThere: return "You're already there.";
                default: return "Not enough cash for the fare.";
            }
        }
    }
}
