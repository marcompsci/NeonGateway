using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A ride offered in the app: who, from where to where, how far, and the up-front fare estimate.</summary>
    public struct RideRequest
    {
        public string Rider;
        public Vec2 Pickup, Drop;
        public string PickupName, DropName, FromArea, ToArea;
        /// <summary>Road distance pickup → drop-off (km), the time the app expects it to take (s), the surge on it.</summary>
        public double Km, Eta, Surge;
        public int Fare;
    }

    /// <summary>What riders notice (bit flags on a finished ride).</summary>
    [Flags]
    public enum RideNotes { None = 0, Crash = 1, Bumpy = 2, Harsh = 4, Speeding = 8, Late = 16, Dirty = 32, Filthy = 64, Smooth = 128 }

    /// <summary>How a ride was driven, from pickup to drop-off.</summary>
    public struct RideConduct
    {
        public int Crashes, Bumps, Harsh;
        /// <summary>Points per second, seconds taken, seconds the app expected.</summary>
        public double TopSpeed, Seconds, Eta;
        /// <summary>The car's dirt 0...1 (CarWear.Dirt).</summary>
        public double Dirt;
    }

    /// <summary>One step's inputs from the street (plain values: the game fills it, tests make their own).</summary>
    public struct RideInput
    {
        public Vec2 Position;
        /// <summary>Points per second.</summary>
        public double Speed, Dt;
        /// <summary>Points driven this step in one of the player's own cars (0 on foot or in a borrowed car).</summary>
        public double Driven;
        /// <summary>The hardest knock this step (0...1, `CityEventKind.Impact` amounts).</summary>
        public double Impact;
        public bool InOwnCar;
        /// <summary>On a job (riders wait until it's done).</summary>
        public bool Busy;
        public int HeatStars;
        public float Hour;
        public int Day;
        public bool Raining;
        public double Dirt;
        /// <summary>Fuel cost per km of the car being driven (`Fuel.Spec(model).CostPerKm`).</summary>
        public double FuelPerKm;
    }

    /// <summary>
    /// Round 7 phase 17: Gullway, Port Aurora's ride-hail app (an invented app; the game's own). Go online in one of your
    /// own cars, accept requests, pick riders up and drop them across neighbourhoods. The fare is set up front from the
    /// distance and expected time, times the surge (evenings, weekends, rain). Gullway keeps a fee; riders rate the ride
    /// (smooth driving, a sensible pace, no crashes, a clean car) and good rides get tipped. Every shift ends with the
    /// whole picture: fares + tips − the app's fee − fuel burned − wear on the car = take-home, and take-home per hour.
    /// The point it teaches: gross pay isn't what you keep, and the car's running costs are real even when you pay them
    /// later at the pump and the mechanic. (Real platforms set their own fees and pay rules; these are the game's.)
    /// </summary>
    public static class Rideshare
    {
        public const string AppName = "Gullway";
        public const int BaseFare = 30, PerKm = 300, PerMinute = 25, MinFare = 60;
        /// <summary>The app's cut of each fare (not of tips: tips go to the driver).</summary>
        public const double FeeShare = 0.25;
        public const int RatingsKept = 20;
        /// <summary>Seconds to accept a request, to stop at a pickup, and to show the rating.</summary>
        public const double OfferSeconds = 15, BoardSeconds = 1.5, RatedSeconds = 4;
        public const double StopRadius = 120, StopSpeed = 40;
        /// <summary>Impacts at least this hard count as a crash; lighter ones as bumps.</summary>
        public const double CrashImpact = 0.35, BumpImpact = 0.08;
        /// <summary>Speed changes faster than this (points/s²: about 1.6 g) feel harsh to a rider.</summary>
        public const double HarshAccel = 200;
        /// <summary>Riders get nervous above about 115 km/h.</summary>
        public const double NervousSpeed = 32 * 12.8;
        public const double PointsPerKm = 12_800;

        static readonly string[] Riders =
        {
            "Odile, heading to a late shift", "Bram and a guitar case", "Sefa, running late for a viewing", "Two nurses off a double",
            "Marisol with a cake box", "Kit, first week in town", "Professor Anand", "Juno's cousin Tavi", "A pastry chef, still floury",
            "Lio, off to a gig", "Ama and her toddler", "A wedding guest in heels", "Rhett with three plants", "Wren, phone at 2%",
        };

        public static bool Weekend(int day) => ((day % 7) + 7) % 7 >= 5;

        /// <summary>Surge multiplier: busy evenings (5-10 pm) ×1.4, weekend nights ×1.3 more after 10 pm, weekends ×1.2, rain ×1.3;
        /// capped at ×2, rounded to a tenth.</summary>
        public static double Surge(float hour, int day, bool raining)
        {
            double s = 1;
            bool evening = hour >= 17f && hour < 22f;
            bool lateNight = hour >= 22f || hour < 2f;
            if (evening) s *= 1.4;
            if (Weekend(day)) { s *= 1.2; if (lateNight) s *= 1.3; }
            if (raining) s *= 1.3;
            s = Math.Min(2.0, s);
            return Math.Round(s, 1, MidpointRounding.AwayFromZero);
        }

        public static string SurgeWhy(float hour, int day, bool raining)
        {
            var parts = new List<string>(3);
            if (hour >= 17f && hour < 22f) parts.Add("evening rush");
            if (Weekend(day)) parts.Add(hour >= 22f || hour < 2f ? "weekend night" : "weekend");
            if (raining) parts.Add("rain");
            return parts.Count == 0 ? "normal demand" : string.Join(" + ", parts);
        }

        /// <summary>The up-front fare: base + per km + per expected minute, times the surge, at least the minimum.</summary>
        public static int Fare(double km, double etaSeconds, double surge)
        {
            double raw = (BaseFare + PerKm * Math.Max(0, km) + PerMinute * Math.Max(0, etaSeconds) / 60.0) * Math.Max(1, surge);
            return Math.Max(MinFare, (int)Math.Round(raw, MidpointRounding.AwayFromZero));
        }

        public static int Fee(int fare) => (int)Math.Round(fare * FeeShare, MidpointRounding.AwayFromZero);

        /// <summary>Share of the fare riders tip after a ride of this many stars.</summary>
        public static double TipShare(int stars) => stars >= 5 ? 0.15 : stars == 4 ? 0.07 : 0;

        /// <summary>The tip: a share of the fare that depends on the stars, a little more or less by rider (from `seed`).</summary>
        public static int Tip(int fare, int stars, ulong seed)
        {
            double share = TipShare(stars);
            if (share <= 0) return 0;
            var rng = new SplitMix64(seed * 0x9E3779B97F4A7C15UL + 17);
            double k = 0.6 + 0.8 * LifeRandom.Unit(ref rng);
            return (int)Math.Round(fare * share * k, MidpointRounding.AwayFromZero);
        }

        /// <summary>The stars a rider gives (1...5) and what they noticed.</summary>
        public static int Stars(RideConduct c, out RideNotes notes)
        {
            notes = RideNotes.None;
            double s = 5;
            if (c.Crashes > 0) { s -= Math.Min(2, c.Crashes); notes |= RideNotes.Crash; }
            if (c.Bumps >= 2) { s -= 0.5; notes |= RideNotes.Bumpy; }
            if (c.Harsh >= 3) { s -= 0.5; notes |= RideNotes.Harsh; }
            if (c.TopSpeed > NervousSpeed) { s -= 0.5; notes |= RideNotes.Speeding; }
            if (c.Eta > 0 && c.Seconds > c.Eta * 1.6) { s -= 1; notes |= RideNotes.Late; }
            else if (c.Eta > 0 && c.Seconds > c.Eta * 1.25) { s -= 0.5; notes |= RideNotes.Late; }
            if (c.Dirt > 0.85) { s -= 1; notes |= RideNotes.Filthy; }
            else if (c.Dirt > 0.6) { s -= 0.5; notes |= RideNotes.Dirty; }
            if (notes == RideNotes.None) notes = RideNotes.Smooth;
            return Math.Min(5, Math.Max(1, (int)Math.Round(s, MidpointRounding.AwayFromZero)));
        }

        public static string Explain(RideNotes n)
        {
            if ((n & RideNotes.Smooth) != 0) return "Smooth, on time, clean car.";
            var parts = new List<string>(4);
            if ((n & RideNotes.Crash) != 0) parts.Add("you crashed");
            if ((n & RideNotes.Bumpy) != 0) parts.Add("a bumpy ride");
            if ((n & RideNotes.Harsh) != 0) parts.Add("harsh braking and acceleration");
            if ((n & RideNotes.Speeding) != 0) parts.Add("too fast for comfort");
            if ((n & RideNotes.Late) != 0) parts.Add("it took much longer than the app said");
            if ((n & RideNotes.Filthy) != 0) parts.Add("a filthy car");
            else if ((n & RideNotes.Dirty) != 0) parts.Add("a dirty car");
            return char.ToUpperInvariant(parts[0][0]) + string.Join(", ", parts).Substring(1) + ".";
        }

        /// <summary>Seconds between requests: quicker for a well-rated driver (riders and the app favour good ratings).</summary>
        public static double WaitFor(double rating) => 6 + Math.Max(0, 5 - rating) * 6;

        // MARK: Requests

        static Vec2 Stop(District d, ZoneID z) => d.Zones[z].Rect.Center;

        /// <summary>
        /// A request near `from`: the pickup is one of the three nearest stops (not right on top of the driver), the
        /// drop-off a stop in another neighbourhood, far enough to be worth it and short enough to stay a ride of a
        /// minute or two. Deterministic for a seed. Null when the district has no stops.
        /// </summary>
        public static RideRequest? Request(District d, Vec2 from, ulong seed, double surge)
        {
            var stops = new List<ZoneID>(StreetWork.Stops.Length);
            foreach (var z in StreetWork.Stops) if (d.Zones.ContainsKey(z)) stops.Add(z);
            if (stops.Count < 2) return null;
            stops.Sort((a, b) => (Stop(d, a) - from).Length.CompareTo((Stop(d, b) - from).Length));
            var near = new List<ZoneID>(3);
            foreach (var z in stops) { if ((Stop(d, z) - from).Length < 250) continue; near.Add(z); if (near.Count == 3) break; }
            if (near.Count == 0) near.Add(stops[0]);
            var rng = new SplitMix64(seed * 0xD1B54A32D192ED03UL + 7);
            var pick = near[LifeRandom.Below(ref rng, near.Count)];
            var a = Stop(d, pick);
            string fromArea = d.NeighborhoodName(a) ?? "Port Aurora";
            var drops = new List<ZoneID>();
            foreach (var z in stops)
            {
                if (z == pick) continue;
                var b = Stop(d, z);
                double dist = (b - a).Length;
                if (dist < 1500 || dist > StreetWork.LargeMapReach) continue;
                if ((d.NeighborhoodName(b) ?? "") == fromArea) continue;
                drops.Add(z);
            }
            if (drops.Count == 0) foreach (var z in stops) if (z != pick && (Stop(d, z) - a).Length >= 600) drops.Add(z);
            if (drops.Count == 0) return null;
            var drop = drops[LifeRandom.Below(ref rng, drops.Count)];
            var bpos = Stop(d, drop);
            double road = StreetWork.RoadDistance(d, a, bpos);
            double eta = Math.Round(road / StreetWork.AssumedSpeed + 12, MidpointRounding.AwayFromZero);
            double km = road / PointsPerKm;
            return new RideRequest
            {
                Rider = Riders[LifeRandom.Below(ref rng, Riders.Length)],
                Pickup = a, Drop = bpos, PickupName = d.Zones[pick].Name, DropName = d.Zones[drop].Name,
                FromArea = fromArea, ToArea = d.NeighborhoodName(bpos) ?? "Port Aurora",
                Km = km, Eta = eta, Surge = surge, Fare = Fare(km, eta, surge),
            };
        }
    }

    /// <summary>
    /// A Gullway shift in progress: online, waiting for a request, deciding, driving to the pickup, the rider getting in,
    /// the ride, the rating. `Step` runs on plain inputs every fixed step without allocating (except the moment a new
    /// request is made or a ride is paid). Money is paid to the player as each ride ends; the shift's totals (with fuel and
    /// wear costed per km driven while online) are filed into the save after every ride and when going offline.
    /// </summary>
    public sealed class RideShift
    {
        public enum Stage { Offline, Waiting, Offered, ToPickup, Boarding, Riding, Rated }
        public enum Event { None, NewRequest, Expired, Arrived, PickedUp, Dropped, Cancelled }

        public Stage Now { get; private set; } = Stage.Offline;
        public RideRequest Request { get; private set; }
        public ShiftTotals Totals;
        public double Timer { get; private set; }
        public RideConduct Conduct;
        /// <summary>The last finished ride.</summary>
        public int LastFare, LastTip, LastFee, LastStars, LastTakeHome;
        public RideNotes LastNotes;
        /// <summary>Why no requests come (null when they do): not in your own car, the police on your tail.</summary>
        public string Paused { get; private set; }
        public bool Online => Now != Stage.Offline;
        public int Serial { get; private set; }

        ulong seed;
        double fuelCost, wearCost, kmSinceDrop, fuelSinceDrop, lastSpeed, harshCool;
        ShiftTotals filed;

        public void GoOnline(ulong seed)
        {
            this.seed = seed;
            Now = Stage.Waiting;
            Timer = 3;
            Totals = default;
            filed = default;
            fuelCost = wearCost = kmSinceDrop = fuelSinceDrop = 0;
            Serial = 0;
            Paused = null;
        }

        /// <summary>Ends the shift: files the totals. A ride in progress is dropped without a fare.</summary>
        public ShiftTotals GoOffline(PlayerProgress p)
        {
            if (!Online) return Totals;
            if (Now == Stage.Riding || Now == Stage.Boarding || Now == Stage.ToPickup) Cancel(p);
            Now = Stage.Offline;
            File(p);
            p.Round7.Hustle.Shifts++;
            return Totals;
        }

        public bool Accept()
        {
            if (Now != Stage.Offered) return false;
            Now = Stage.ToPickup;
            Timer = 0;
            return true;
        }

        public bool Decline()
        {
            if (Now != Stage.Offered) return false;
            Now = Stage.Waiting;
            Timer = 4;
            return true;
        }

        /// <summary>Cancels the ride on the way to the rider (no fare) or with them aboard (no fare, one star).</summary>
        public void Cancel(PlayerProgress p)
        {
            if (Now == Stage.Riding || Now == Stage.Boarding)
            {
                LastStars = 1; LastFare = LastTip = LastFee = 0; LastNotes = RideNotes.Late;
                Rate(p.Round7.Hustle, 1);
                Totals.Stars += 1;
                Totals.Rides += 1;
            }
            if (Now == Stage.ToPickup || Now == Stage.Riding || Now == Stage.Boarding) { Now = Stage.Waiting; Timer = 6; }
        }

        static void Rate(HustleState h, int stars)
        {
            h.Ratings.Add(stars);
            if (h.Ratings.Count > Rideshare.RatingsKept) h.Ratings.RemoveAt(0);
        }

        /// <summary>The target the GPS should point at (pickup or drop-off), if any.</summary>
        public Vec2? Target => Now == Stage.ToPickup || Now == Stage.Boarding ? Request.Pickup : Now == Stage.Riding ? Request.Drop : (Vec2?)null;

        public Event Step(PlayerProgress p, District d, in RideInput input, double now)
        {
            if (!Online) return Event.None;
            double dt = input.Dt;
            Totals.Seconds += dt;
            if (input.InOwnCar && input.Driven > 0)
            {
                double km = input.Driven / Rideshare.PointsPerKm;
                Totals.Km += km;
                kmSinceDrop += km;
                fuelCost += km * input.FuelPerKm;
                fuelSinceDrop += km * input.FuelPerKm;
                wearCost += km * Fuel.WearCostPerKm;
            }
            switch (Now)
            {
                case Stage.Waiting:
                    Paused = !input.InOwnCar ? "Get in one of your own cars to take rides." : input.HeatStars > 0 ? "No riders while the police are after you."
                           : input.Busy ? "Finish the job you're on first." : null;
                    if (Paused != null) return Event.None;
                    Timer -= dt;
                    if (Timer > 0) return Event.None;
                    Serial++;
                    var surge = Rideshare.Surge(input.Hour, input.Day, input.Raining);
                    if (Rideshare.Request(d, input.Position, unchecked(seed + (ulong)Serial * 7919UL), surge) is RideRequest r)
                    {
                        Request = r;
                        Now = Stage.Offered;
                        Timer = Rideshare.OfferSeconds;
                        return Event.NewRequest;
                    }
                    Timer = 5;
                    return Event.None;
                case Stage.Offered:
                    Timer -= dt;
                    if (Timer > 0) return Event.None;
                    Now = Stage.Waiting;
                    Timer = Rideshare.WaitFor(p.Round7.Hustle.DriverRating);
                    return Event.Expired;
                case Stage.ToPickup:
                    if ((input.Position - Request.Pickup).Length <= Rideshare.StopRadius && input.Speed < Rideshare.StopSpeed && input.InOwnCar)
                    {
                        Now = Stage.Boarding;
                        Timer = Rideshare.BoardSeconds;
                        return Event.Arrived;
                    }
                    return Event.None;
                case Stage.Boarding:
                    if ((input.Position - Request.Pickup).Length > Rideshare.StopRadius * 1.5 || input.Speed > Rideshare.StopSpeed * 1.5) { Now = Stage.ToPickup; return Event.None; }
                    Timer -= dt;
                    if (Timer > 0) return Event.None;
                    Now = Stage.Riding;
                    Conduct = new RideConduct { Eta = Request.Eta };
                    lastSpeed = input.Speed;
                    harshCool = 0;
                    return Event.PickedUp;
                case Stage.Riding:
                    Conduct.Seconds += dt;
                    if (input.Speed > Conduct.TopSpeed) Conduct.TopSpeed = input.Speed;
                    if (input.Impact >= Rideshare.CrashImpact) Conduct.Crashes++;
                    else if (input.Impact >= Rideshare.BumpImpact) Conduct.Bumps++;
                    harshCool = Math.Max(0, harshCool - dt);
                    if (dt > 0 && Math.Abs(input.Speed - lastSpeed) / dt > Rideshare.HarshAccel && harshCool <= 0) { Conduct.Harsh++; harshCool = 1; }
                    lastSpeed = input.Speed;
                    if ((input.Position - Request.Drop).Length <= Rideshare.StopRadius && input.Speed < Rideshare.StopSpeed)
                    {
                        Conduct.Dirt = input.Dirt;
                        Finish(p, now);
                        return Event.Dropped;
                    }
                    return Event.None;
                case Stage.Rated:
                    Timer -= dt;
                    if (Timer <= 0) { Now = Stage.Waiting; Timer = Rideshare.WaitFor(p.Round7.Hustle.DriverRating); }
                    return Event.None;
            }
            return Event.None;
        }

        void Finish(PlayerProgress p, double now)
        {
            var h = p.Round7.Hustle;
            int stars = Rideshare.Stars(Conduct, out var notes);
            int fare = Request.Fare;
            int fee = Rideshare.Fee(fare);
            int tip = Rideshare.Tip(fare, stars, unchecked(seed + (ulong)Serial));
            LastFare = fare; LastFee = fee; LastTip = tip; LastStars = stars; LastNotes = notes;
            Totals.Rides++; Totals.Fares += fare; Totals.Fee += fee; Totals.Tips += tip; Totals.Stars += stars;
            Rate(h, stars);
            int paid = fare - fee + tip;
            p.Earn(paid, LedgerCategory.SideHustle, $"{Rideshare.AppName}: {Request.FromArea} to {Request.ToArea} ({stars}★)", now);
            int costs = (int)Math.Round(fuelSinceDrop + kmSinceDrop * Fuel.WearCostPerKm, MidpointRounding.AwayFromZero);
            LastTakeHome = paid - costs;
            Dashboard.AddHustle(p, HustleKind.Rideshare, LastTakeHome);
            kmSinceDrop = fuelSinceDrop = 0;
            Now = Stage.Rated;
            Timer = Rideshare.RatedSeconds;
            File(p);
        }

        /// <summary>Files what's new since the last filing into the lifetime totals; the shift so far becomes "last shift".</summary>
        void File(PlayerProgress p)
        {
            Totals.Fuel = (int)Math.Round(fuelCost, MidpointRounding.AwayFromZero);
            Totals.Wear = (int)Math.Round(wearCost, MidpointRounding.AwayFromZero);
            var h = p.Round7.Hustle;
            var delta = Totals;
            delta.Rides -= filed.Rides; delta.Fares -= filed.Fares; delta.Tips -= filed.Tips; delta.Fee -= filed.Fee;
            delta.Fuel -= filed.Fuel; delta.Wear -= filed.Wear; delta.Seconds -= filed.Seconds; delta.Km -= filed.Km; delta.Stars -= filed.Stars;
            h.RideLifetime.Add(delta);
            filed = Totals;
            h.LastShift = Totals;
        }
    }
}
