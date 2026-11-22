using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Unity addition, in the spirit of Swift's StateJobs board: quick street work on the phone's job board.
    /// Taxi fares (drive to a pickup, then to the drop-off) and courier runs (one parcel, one door), both on the
    /// clock, paid by distance. They start wherever the player is. The board changes after every finished job.
    /// </summary>
    public static class StreetWork
    {
        /// <summary>Stops a car can reach (the docks ones, then the region's; a district uses those it has).</summary>
        public static readonly ZoneID[] Stops =
        {
            ZoneID.Pier4, ZoneID.Pier9, ZoneID.LanternAlleyDrop, ZoneID.ParkLantern, ZoneID.ContainerLantern,
            ZoneID.AlleyLantern, ZoneID.NeonRowBay, ZoneID.MarketLane, ZoneID.SignalLantern, ZoneID.TideLantern,
            ZoneID.PrintShop, ZoneID.OverlookGate, ZoneID.Pier15, ZoneID.NightMarket,
            ZoneID.HeightsPark, ZoneID.EmberSteps, ZoneID.PalomaCourt, ZoneID.AuroraPlaza, ZoneID.SatelliteDiner,
            ZoneID.DriftwoodMotel, ZoneID.SunburstFuel, ZoneID.IronsideGate, ZoneID.WharfMarket, ZoneID.SundialPier,
            ZoneID.GullLookout, ZoneID.Boardwalk,
        };

        /// <summary>On a big map a fare or parcel goes no further than this (points), so jobs stay a few minutes long.</summary>
        public const double LargeMapReach = 7000.0;

        static readonly string[] Riders =
        {
            "Mara, a night-shift nurse", "Theo with two guitar cases", "A chef late for service", "Ines, off to a job interview",
            "Two dockhands after a double", "A tourist with a paper map", "Coach Dell and a bag of balls", "Priya, running a pop-up stall",
        };
        static readonly string[] Parcels =
        {
            "A box of fresh prints", "Spare bike parts", "A sealed envelope", "Vinyl records", "A birthday cake (careful)",
            "Neon tubes", "Camera gear", "A tray of dumplings",
        };

        /// <summary>Points per second the clock assumes (a decent town pace) and the slack on top.</summary>
        public const double AssumedSpeed = 230.0;
        public const double Slack = 36.0;   // roomy: a phone driver is slower than the test autopilot

        public static double Limit(double distance) => Math.Round(distance / AssumedSpeed + Slack, MidpointRounding.AwayFromZero);

        /// <summary>Driving distance between two points along the roads (tile steps), or 1.4 × the straight line.</summary>
        public static double RoadDistance(District d, Vec2 a, Vec2 b)
        {
            var steps = d.PathLength(d.Coord(a), d.Coord(b));
            return steps is int n ? Math.Max(n * d.TileSize, (b - a).Length) * 1.1 : (b - a).Length * 1.4;
        }

        /// <summary>Two taxi fares and a courier run, stable for a seed.</summary>
        public static List<MissionDef> Board(ulong seed, Vec2 from, District district = null)
        {
            district ??= District.PortAuroraDocks;
            var rng = new SplitMix64(unchecked(seed * 0x9E3779B97F4A7C15UL + 0x51));
            var stops = new List<ZoneID>();
            foreach (var s in Stops) if (district.Zones.ContainsKey(s)) stops.Add(s);
            Vec2 C(ZoneID z) => district.Zones[z].Rect.Center;
            // Nearest stops first, so a fare's pickup is never across the map.
            stops.Sort((a, b) => (C(a) - from).Length.CompareTo((C(b) - from).Length));
            var jobs = new List<MissionDef>();
            var start = new SpawnPoint(from, Math.PI / 2);
            for (int f = 0; f < 2; f++)
            {
                var pickup = stops[(int)(rng.Next() % (ulong)Math.Min(5, stops.Count))];
                var far = stops.FindAll(z => z != pickup && (C(z) - C(pickup)).Length > 1100
                                             && (!district.IsLarge || (C(z) - C(pickup)).Length < LargeMapReach));
                if (far.Count == 0) far = stops.FindAll(z => z != pickup);
                var drop = far[(int)(rng.Next() % (ulong)far.Count)];
                string rider = Riders[(int)(rng.Next() % (ulong)Riders.Length)];
                double toPickup = RoadDistance(district, from, C(pickup));
                double ride = RoadDistance(district, C(pickup), C(drop));
                int pay = (int)((120 + ride * 0.06 + toPickup * 0.015) / 10) * 10;
                string pickName = district.Zones[pickup].Name, dropName = district.Zones[drop].Name;
                jobs.Add(new MissionDef(MissionID.TaxiFare, $"Fare: {pickName} to {dropName}",
                    $"{rider} needs a ride from {pickName} to {dropName}. Pick them up, then get them there on time. A smooth ride is a good tip.",
                    MissionKind.Taxi, 0, start, new[] { Objective.Reach(pickup), Objective.Reach(drop) },
                    Limit(toPickup + ride), pay, Math.Max(20, pay / 10),
                    new[] { $"Pick up at {pickName}", $"Drop off at {dropName}" }, collectLabel: "TAXI", startsHere: true));
            }
            {
                var far = stops.FindAll(z => (C(z) - from).Length > 900 && (!district.IsLarge || (C(z) - from).Length < LargeMapReach));
                if (far.Count == 0) far = stops;
                var to = far[(int)(rng.Next() % (ulong)far.Count)];
                string cargo = Parcels[(int)(rng.Next() % (ulong)Parcels.Length)];
                double distance = RoadDistance(district, from, C(to));
                int pay = (int)((90 + distance * 0.05) / 10) * 10;
                string name = district.Zones[to].Name;
                jobs.Add(new MissionDef(MissionID.Courier, $"Courier: {cargo} to {name}",
                    $"{cargo}, wanted at {name}. Short, simple and paid on arrival.",
                    MissionKind.TimedDelivery, 0, start, new[] { Objective.Reach(to) }, Limit(distance), pay, Math.Max(15, pay / 12),
                    new[] { $"Deliver to {name}" }, collectLabel: "DROP", startsHere: true));
            }
            return jobs;
        }

        /// <summary>The same job, started from where the player actually is when they take it.</summary>
        public static MissionDef StartingAt(MissionDef def, Vec2 position, double heading) =>
            new MissionDef(def.Id, def.Title, def.Brief, def.Kind, def.RequiredRepLevel, new SpawnPoint(position, heading),
                def.Objectives, def.TimeLimit, def.BaseReward, def.BaseRepXP, def.ObjectiveLines, def.StartingHeat,
                def.PickupHeat, def.ClockedObjectives, def.Alarm, def.StartsOnFoot, def.CollectLabel, def.StartsHere, def.Vehicle);
    }
}
