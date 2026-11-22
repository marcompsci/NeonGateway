using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 5 progress (saved under "cityLog", schema 3): the neighbourhoods and landmarks found, the street race series,
    /// the skate plaza best, food deliveries, tows, taxi rides and getaways, story chapter 2 unlocks and the GPS waypoint.
    /// </summary>
    public sealed class CityLog
    {
        /// <summary>Neighbourhood names visited (they're the taxi's destinations).</summary>
        public List<string> Areas = new List<string>();
        /// <summary>Landmark ids seen.</summary>
        public List<string> Landmarks = new List<string>();
        public int Deliveries, Tows, TaxiRides, Resprays, CarSwitches, RedLights, Roadblocks;
        public int SkateBest, SkateSessions;
        /// <summary>Best time per race id.</summary>
        public Dictionary<string, double> RaceBest = new Dictionary<string, double>();
        /// <summary>Races where the rival was beaten.</summary>
        public List<string> RaceWins = new List<string>();
        /// <summary>Unlock tags ("raceSeries", "towJobs", "chapterTwo").</summary>
        public List<string> Unlocks = new List<string>();
        /// <summary>A waypoint set on the phone's map (sim points), or none.</summary>
        public bool HasWaypoint;
        public double WaypointX, WaypointY;
        /// <summary>The Port Aurora completion bonus has been paid.</summary>
        public bool CompletionPaid;

        public CityLog Clone()
        {
            var c = (CityLog)MemberwiseClone();
            c.Areas = new List<string>(Areas);
            c.Landmarks = new List<string>(Landmarks);
            c.RaceBest = new Dictionary<string, double>(RaceBest);
            c.RaceWins = new List<string>(RaceWins);
            c.Unlocks = new List<string>(Unlocks);
            return c;
        }

        public bool Has(string unlock) => Unlocks.Contains(unlock);

        public void Unlock(string tag)
        {
            if (!string.IsNullOrEmpty(tag) && !Unlocks.Contains(tag)) Unlocks.Add(tag);
        }

        public Vec2? Waypoint
        {
            get => HasWaypoint ? new Vec2(WaypointX, WaypointY) : (Vec2?)null;
            set
            {
                HasWaypoint = value != null;
                WaypointX = value?.X ?? 0;
                WaypointY = value?.Y ?? 0;
            }
        }
    }

    /// <summary>Round 5 escapes the player pays for: a respray at the body shop drops the heat.</summary>
    public static class Getaway
    {
        public enum Refusal { NoHeat, Seen, NoCash, NotHere }

        /// <summary>A heat-clearing respray costs the body shop's standard respray.</summary>
        public static int ResprayCost => PaintShop.Price(PaintFinish.Gloss);

        /// <summary>Whether a respray would work now (at the body shop, with heat, nobody watching, enough cash).</summary>
        public static Refusal? CanRespray(City city, PlayerProgress p)
        {
            if (!city.District.Zones.TryGetValue(ZoneID.PaintBay, out var bay) || !bay.Rect.Contains(city.PlayerPosition) || city.CurrentVehicle == null)
                return Refusal.NotHere;
            if (city.Pursuit.Heat.Stars == 0 && city.Pursuit.Heat.Points <= 0) return Refusal.NoHeat;
            if (city.Pursuit.IsSeen) return Refusal.Seen;
            if (p.Credits < ResprayCost) return Refusal.NoCash;
            return null;
        }

        /// <summary>
        /// Resprays the car the player is in and clears the heat. An owned car is resprayed through PaintShop (its garage
        /// colour changes, `colour` index); a street car just gets new paint here. Returns the refusal, or null when done.
        /// </summary>
        public static Refusal? Respray(City city, PlayerProgress p, int garageSlot, int colour, double now = 0)
        {
            var r = CanRespray(city, p);
            if (r != null) return r;
            bool owned = city.CurrentVehicle.Owned && garageSlot >= 0 && garageSlot < p.Garage.Count;
            if (owned)
            {
                var car = p.Garage[garageSlot];
                int current = car.Colour < 0 ? 0 : car.Colour;
                colour = ((colour % PaintShop.Colours.Count) + PaintShop.Colours.Count) % PaintShop.Colours.Count;
                if (colour == current && car.Finish == PaintFinish.Gloss) colour = (colour + 1) % PaintShop.Colours.Count;
                var pr = PaintShop.Respray(p, garageSlot, colour, PaintFinish.Gloss, now);
                if (pr != null) return Refusal.NoCash;
            }
            else
            {
                p.Credits -= ResprayCost;
                p.Books.Record(-ResprayCost, LedgerCategory.Paint, "Respray (heat)", now);
            }
            city.Pursuit.ClearHeat();
            city.Reports.Clear();
            p.Log.Resprays++;
            return null;
        }

        public static string Message(this Refusal r)
        {
            switch (r)
            {
                case Refusal.NoHeat: return "No heat on you: nothing to hide.";
                case Refusal.Seen: return "Not with a patrol watching. Lose them first.";
                case Refusal.NoCash: return $"A respray costs {ResprayCost:N0}.";
                default: return "Drive into the body shop bay first.";
            }
        }
    }
}
