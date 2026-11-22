using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>The kinds of side hustle the business dashboard charts.</summary>
    public enum HustleKind { Rideshare, Soccer, Coaching, SkateComps, Flips }

    public static class HustleKindExtensions
    {
        public const int Count = 5;
        public static readonly HustleKind[] AllCases = (HustleKind[])Enum.GetValues(typeof(HustleKind));

        public static string Label(this HustleKind k)
        {
            switch (k)
            {
                case HustleKind.Rideshare: return Rideshare.AppName + " rides";
                case HustleKind.Soccer: return "Street soccer prizes";
                case HustleKind.Coaching: return "Pickup clinics";
                case HustleKind.SkateComps: return "Skate comps";
                default: return "House flips";
            }
        }
    }

    /// <summary>Money totals for rideshare driving: one shift, or a lifetime. All credits, except time and distance.</summary>
    public struct ShiftTotals : IEquatable<ShiftTotals>
    {
        public int Rides, Fares, Tips, Fee, Fuel, Wear;
        /// <summary>Seconds online (play time) and kilometres driven while online (to pickups and with riders).</summary>
        public double Seconds, Km;
        public int Stars;

        /// <summary>What the driver keeps: fares + tips − the app's fee − fuel burned − wear put on the car.</summary>
        public int TakeHome => Fares + Tips - Fee - Fuel - Wear;
        /// <summary>What was paid out on the spot (fares − fee + tips); fuel and wear are paid later at the pump and the mechanic.</summary>
        public int PaidOut => Fares - Fee + Tips;
        public double Hours => Seconds / Properties.SecondsPerHour;
        /// <summary>Take-home per business hour (one minute of play), or 0 before a minute has passed.</summary>
        public double PerHour => Seconds >= 1 ? TakeHome / Hours : 0;
        public double Rating => Rides > 0 ? (double)Stars / Rides : 0;

        public void Add(ShiftTotals o)
        {
            Rides += o.Rides; Fares += o.Fares; Tips += o.Tips; Fee += o.Fee; Fuel += o.Fuel; Wear += o.Wear;
            Seconds += o.Seconds; Km += o.Km; Stars += o.Stars;
        }

        public bool Equals(ShiftTotals o) => Rides == o.Rides && Fares == o.Fares && Tips == o.Tips && Fee == o.Fee && Fuel == o.Fuel && Wear == o.Wear
                                             && Seconds == o.Seconds && Km == o.Km && Stars == o.Stars;
        public override bool Equals(object obj) => obj is ShiftTotals o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Rides, Fares, Tips, Fee, Fuel, Wear, Stars);
    }

    /// <summary>A house the player owns to flip (see `Flips`).</summary>
    public sealed class FlipHouse
    {
        /// <summary>The listing's house id (`Flips.Houses`).</summary>
        public string House;
        public int BoughtFor;
        /// <summary>Play time it was bought (holding costs run from here).</summary>
        public double BoughtAt;
        /// <summary>Renovations finished (bit per `Renovation`).</summary>
        public int Done;
        /// <summary>The renovation under way (-1 none) and the play time it finishes.</summary>
        public int Working = -1;
        public double WorkEnds;
        /// <summary>Credits spent on renovations so far.</summary>
        public int RenoSpent;
        /// <summary>Condition 0 (wreck) ... 1 (like new) when bought, and whether the roof leaked.</summary>
        public double Condition;
        public bool BadRoof;

        public FlipHouse Clone() => (FlipHouse)MemberwiseClone();
    }

    /// <summary>A sold flip, for the history list.</summary>
    public struct FlipRecord : IEquatable<FlipRecord>
    {
        public string House;
        public int Profit, CashIn;
        public bool Equals(FlipRecord o) => House == o.House && Profit == o.Profit && CashIn == o.CashIn;
        public override bool Equals(object obj) => obj is FlipRecord o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(House, Profit, CashIn);
    }

    /// <summary>Someone working at one of the player's businesses (see `Staffing`).</summary>
    public sealed class StaffMember
    {
        public PropertyID Business;
        /// <summary>Index into `Staffing.Names`.</summary>
        public int Name;
        /// <summary>0 below the going rate, 1 the going rate, 2 above it.</summary>
        public int Pay = 1;
        /// <summary>0...1.</summary>
        public double Morale = Staffing.StartMorale;

        public StaffMember Clone() => (StaffMember)MemberwiseClone();
    }

    /// <summary>
    /// Round 7 side hustles (saved under round7.hustle): rideshare driving, street soccer and pickup clinics, the weekly
    /// skate comp, house flips, staff at the businesses, the food truck's events, fuel, and the dashboard's day books.
    /// </summary>
    public sealed class HustleState
    {
        // Rideshare (phase 17).
        /// <summary>The last ratings riders gave (1...5 stars), newest last; the driver rating is their average.</summary>
        public List<int> Ratings = new List<int>();
        public ShiftTotals RideLifetime;
        public ShiftTotals LastShift;
        public int Shifts;

        // Street soccer and the pickup clinic (phase 18).
        public int SoccerDay = -1, PenaltyDailyBest, PenaltyBest, JuggleDailyBest, JuggleBest, SoccerPaidToday, Goals, Kicks;
        public int ClinicDay = -1, Clinics, ClinicEarned;
        /// <summary>Word of mouth, 0...100: more people come to the next clinic after a good one.</summary>
        public int ClinicRep = 30;

        // Skate comp (phase 19).
        /// <summary>The comp week entered (-1 never) and the runs judged in it (0...3).</summary>
        public int CompWeek = -1, CompRuns;
        public double[] CompScores = new double[SkateComp.Runs];
        /// <summary>The entered comp's result was filed (place and prize).</summary>
        public bool CompFiled;
        public int CompPlace, SeasonPoints, CompsEntered, CompWins, CompPodiums, CompPrizes;
        public double CompBestRun;

        // House flips (phase 20).
        public List<FlipHouse> Flips = new List<FlipHouse>();
        /// <summary>Listings already bought this week ("week.house").</summary>
        public List<string> FlipsTaken = new List<string>();
        public List<FlipRecord> FlipHistory = new List<FlipRecord>();
        public int FlipsSold, FlipProfit;

        // Staff (phase 21).
        public List<StaffMember> Staff = new List<StaffMember>();
        /// <summary>Play time morale was last moved toward where pay and workload put it.</summary>
        public double MoraleAt;
        public int Hires;

        // The food truck (phase 22).
        /// <summary>Portions on the truck, ready to sell.</summary>
        public int TruckStock;
        /// <summary>The taco truck business's van has been put in the garage.</summary>
        public bool TruckIssued;
        public int TruckEvents, TruckSold, TruckRevenue, TruckFoodCost;

        // Fuel (phase 23; the level itself is on each `OwnedVehicle`).
        public int Refuels, FuelSpent, Tows;

        // The dashboard (phase 24): the last `Dashboard.Days` business days, a ring buffer indexed by day % Days.
        public int[] DashDay = Dashboard.EmptyDays();
        /// <summary>[slot * businesses + business]: revenue and costs (positive numbers).</summary>
        public int[] DashIncome = new int[Dashboard.Days * Dashboard.Businesses];
        public int[] DashCosts = new int[Dashboard.Days * Dashboard.Businesses];
        /// <summary>[slot * hustle kinds + kind]: take-home from each kind of hustle.</summary>
        public int[] DashHustle = new int[Dashboard.Days * HustleKindExtensions.Count];
        /// <summary>Lifetime take-home per hustle kind.</summary>
        public int[] HustleTotals = new int[HustleKindExtensions.Count];

        public double DriverRating
        {
            get
            {
                if (Ratings.Count == 0) return 5;
                int s = 0;
                for (int i = 0; i < Ratings.Count; i++) s += Ratings[i];
                return (double)s / Ratings.Count;
            }
        }

        public HustleState Clone()
        {
            var c = (HustleState)MemberwiseClone();
            c.Ratings = new List<int>(Ratings);
            c.CompScores = (double[])CompScores.Clone();
            c.Flips = Flips.ConvertAll(f => f.Clone());
            c.FlipsTaken = new List<string>(FlipsTaken);
            c.FlipHistory = new List<FlipRecord>(FlipHistory);
            c.Staff = Staff.ConvertAll(s => s.Clone());
            c.DashDay = (int[])DashDay.Clone();
            c.DashIncome = (int[])DashIncome.Clone();
            c.DashCosts = (int[])DashCosts.Clone();
            c.DashHustle = (int[])DashHustle.Clone();
            c.HustleTotals = (int[])HustleTotals.Clone();
            return c;
        }
    }

    /// <summary>round7.hustle in the save. Decoding never throws; bad values are dropped or clamped.</summary>
    public static class HustleCodec
    {
        static double R(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
        static int NonNeg(Dictionary<string, object> d, string key) => Math.Max(0, d.Int(key));

        static Dictionary<string, object> EncodeShift(ShiftTotals s) => new Dictionary<string, object>
        {
            ["rides"] = s.Rides, ["fares"] = s.Fares, ["tips"] = s.Tips, ["fee"] = s.Fee, ["fuel"] = s.Fuel, ["wear"] = s.Wear,
            ["seconds"] = R(s.Seconds), ["km"] = R(s.Km), ["stars"] = s.Stars,
        };

        static ShiftTotals DecodeShift(Dictionary<string, object> d)
        {
            if (d == null) return default;
            return new ShiftTotals
            {
                Rides = NonNeg(d, "rides"), Fares = NonNeg(d, "fares"), Tips = NonNeg(d, "tips"), Fee = NonNeg(d, "fee"),
                Fuel = NonNeg(d, "fuel"), Wear = NonNeg(d, "wear"), Seconds = Math.Max(0, d.Double("seconds")), Km = Math.Max(0, d.Double("km")),
                Stars = NonNeg(d, "stars"),
            };
        }

        static List<object> Ints(int[] a) { var l = new List<object>(a.Length); foreach (var v in a) l.Add(v); return l; }

        static void ReadInts(List<object> src, int[] dst, int min = 0, int fallback = 0)
        {
            for (int i = 0; i < dst.Length; i++)
                dst[i] = src != null && i < src.Count && src[i] is double n && !double.IsNaN(n) && !double.IsInfinity(n) ? Math.Max(min, (int)n) : fallback;
        }

        public static Dictionary<string, object> Encode(HustleState h)
        {
            h ??= new HustleState();
            var flips = new List<object>();
            foreach (var f in h.Flips)
                flips.Add(new Dictionary<string, object>
                {
                    ["house"] = f.House, ["boughtFor"] = f.BoughtFor, ["boughtAt"] = R(f.BoughtAt), ["done"] = f.Done, ["working"] = f.Working,
                    ["workEnds"] = R(f.WorkEnds), ["renoSpent"] = f.RenoSpent, ["condition"] = R(f.Condition), ["badRoof"] = f.BadRoof,
                });
            var history = new List<object>();
            foreach (var r in h.FlipHistory) history.Add(new Dictionary<string, object> { ["house"] = r.House, ["profit"] = r.Profit, ["cashIn"] = r.CashIn });
            var staff = new List<object>();
            foreach (var s in h.Staff)
                staff.Add(new Dictionary<string, object> { ["business"] = s.Business.RawValue(), ["name"] = s.Name, ["pay"] = s.Pay, ["morale"] = R(s.Morale) });
            var ratings = new List<object>();
            foreach (var r in h.Ratings) ratings.Add(r);
            var scores = new List<object>();
            foreach (var s in h.CompScores) scores.Add(R(s));
            return new Dictionary<string, object>
            {
                ["ride"] = new Dictionary<string, object>
                {
                    ["ratings"] = ratings, ["lifetime"] = EncodeShift(h.RideLifetime), ["last"] = EncodeShift(h.LastShift), ["shifts"] = h.Shifts,
                },
                ["soccer"] = new Dictionary<string, object>
                {
                    ["day"] = h.SoccerDay, ["penaltyDailyBest"] = h.PenaltyDailyBest, ["penaltyBest"] = h.PenaltyBest, ["juggleDailyBest"] = h.JuggleDailyBest,
                    ["juggleBest"] = h.JuggleBest, ["paidToday"] = h.SoccerPaidToday, ["goals"] = h.Goals, ["kicks"] = h.Kicks,
                    ["clinicDay"] = h.ClinicDay, ["clinics"] = h.Clinics, ["clinicEarned"] = h.ClinicEarned, ["clinicRep"] = h.ClinicRep,
                },
                ["comp"] = new Dictionary<string, object>
                {
                    ["week"] = h.CompWeek, ["runs"] = h.CompRuns, ["scores"] = scores, ["filed"] = h.CompFiled, ["place"] = h.CompPlace,
                    ["seasonPoints"] = h.SeasonPoints, ["entered"] = h.CompsEntered, ["wins"] = h.CompWins, ["podiums"] = h.CompPodiums,
                    ["prizes"] = h.CompPrizes, ["bestRun"] = R(h.CompBestRun),
                },
                ["flips"] = new Dictionary<string, object>
                {
                    ["owned"] = flips, ["taken"] = new List<string>(h.FlipsTaken), ["history"] = history, ["sold"] = h.FlipsSold, ["profit"] = h.FlipProfit,
                },
                ["staff"] = new Dictionary<string, object> { ["people"] = staff, ["moraleAt"] = R(h.MoraleAt), ["hires"] = h.Hires },
                ["truck"] = new Dictionary<string, object>
                {
                    ["stock"] = h.TruckStock, ["issued"] = h.TruckIssued, ["events"] = h.TruckEvents, ["sold"] = h.TruckSold,
                    ["revenue"] = h.TruckRevenue, ["foodCost"] = h.TruckFoodCost,
                },
                ["fuel"] = new Dictionary<string, object> { ["refuels"] = h.Refuels, ["spent"] = h.FuelSpent, ["tows"] = h.Tows },
                ["dash"] = new Dictionary<string, object>
                {
                    ["days"] = Ints(h.DashDay), ["income"] = Ints(h.DashIncome), ["costs"] = Ints(h.DashCosts), ["hustle"] = Ints(h.DashHustle),
                    ["totals"] = Ints(h.HustleTotals),
                },
            };
        }

        /// <summary>Null when the block is missing.</summary>
        public static HustleState Decode(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var h = new HustleState();
            if (d.Obj("ride") is Dictionary<string, object> ride)
            {
                foreach (var x in ride.Arr("ratings") ?? new List<object>())
                    if (x is double n && n >= 1 && n <= 5 && h.Ratings.Count < Rideshare.RatingsKept) h.Ratings.Add((int)n);
                h.RideLifetime = DecodeShift(ride.Obj("lifetime"));
                h.LastShift = DecodeShift(ride.Obj("last"));
                h.Shifts = NonNeg(ride, "shifts");
            }
            if (d.Obj("soccer") is Dictionary<string, object> s)
            {
                h.SoccerDay = s.Int("day", -1); h.PenaltyDailyBest = NonNeg(s, "penaltyDailyBest"); h.PenaltyBest = NonNeg(s, "penaltyBest");
                h.JuggleDailyBest = NonNeg(s, "juggleDailyBest"); h.JuggleBest = NonNeg(s, "juggleBest");
                h.SoccerPaidToday = Math.Min(StreetSoccer.DailyCap, NonNeg(s, "paidToday")); h.Goals = NonNeg(s, "goals"); h.Kicks = NonNeg(s, "kicks");
                h.ClinicDay = s.Int("clinicDay", -1); h.Clinics = NonNeg(s, "clinics"); h.ClinicEarned = s.Int("clinicEarned");
                h.ClinicRep = Math.Min(100, NonNeg(s, "clinicRep"));
            }
            if (d.Obj("comp") is Dictionary<string, object> c)
            {
                h.CompWeek = c.Int("week", -1); h.CompRuns = Math.Min(SkateComp.Runs, NonNeg(c, "runs"));
                var sc = c.Arr("scores");
                for (int i = 0; i < SkateComp.Runs; i++)
                    h.CompScores[i] = sc != null && i < sc.Count && sc[i] is double v && !double.IsNaN(v) ? Math.Min(100, Math.Max(0, v)) : 0;
                h.CompFiled = c.Bool("filed"); h.CompPlace = NonNeg(c, "place"); h.SeasonPoints = NonNeg(c, "seasonPoints");
                h.CompsEntered = NonNeg(c, "entered"); h.CompWins = NonNeg(c, "wins"); h.CompPodiums = NonNeg(c, "podiums");
                h.CompPrizes = NonNeg(c, "prizes"); h.CompBestRun = Math.Min(100, Math.Max(0, c.Double("bestRun")));
            }
            if (d.Obj("flips") is Dictionary<string, object> f)
            {
                foreach (var x in f.Arr("owned") ?? new List<object>())
                {
                    if (!(x is Dictionary<string, object> o) || !(Flips.Find(o.Str("house")) is FlipListing house)) continue;
                    if (h.Flips.Count >= Flips.MaxOwned || h.Flips.Exists(e => e.House == house.Id)) continue;
                    int working = o.Int("working", -1);
                    h.Flips.Add(new FlipHouse
                    {
                        House = house.Id, BoughtFor = NonNeg(o, "boughtFor"), BoughtAt = o.Double("boughtAt"), Done = o.Int("done") & Flips.AllDone,
                        Working = working >= 0 && working < Flips.RenovationCount ? working : -1, WorkEnds = o.Double("workEnds"),
                        RenoSpent = NonNeg(o, "renoSpent"), Condition = Math.Min(1, Math.Max(0, o.Double("condition", 0.5))), BadRoof = o.Bool("badRoof"),
                    });
                }
                foreach (var x in f.Arr("taken") ?? new List<object>()) if (x is string t && t.Length < 40 && h.FlipsTaken.Count < 64) h.FlipsTaken.Add(t);
                foreach (var x in f.Arr("history") ?? new List<object>())
                    if (x is Dictionary<string, object> r && Flips.Find(r.Str("house")) is FlipListing hh && h.FlipHistory.Count < Flips.HistoryKept)
                        h.FlipHistory.Add(new FlipRecord { House = hh.Id, Profit = r.Int("profit"), CashIn = NonNeg(r, "cashIn") });
                h.FlipsSold = NonNeg(f, "sold"); h.FlipProfit = f.Int("profit");
            }
            if (d.Obj("staff") is Dictionary<string, object> st)
            {
                foreach (var x in st.Arr("people") ?? new List<object>())
                {
                    if (!(x is Dictionary<string, object> o) || !(PropertyIDExtensions.FromRaw(o.Str("business")) is PropertyID b)) continue;
                    if (Staffing.Count(h, b) >= Staffing.MaxPerBusiness) continue;
                    h.Staff.Add(new StaffMember
                    {
                        Business = b, Name = Math.Min(Staffing.Names.Length - 1, NonNeg(o, "name")), Pay = Math.Min(2, NonNeg(o, "pay")),
                        Morale = Math.Min(1, Math.Max(0, o.Double("morale", Staffing.StartMorale))),
                    });
                }
                h.MoraleAt = st.Double("moraleAt"); h.Hires = NonNeg(st, "hires");
            }
            if (d.Obj("truck") is Dictionary<string, object> tr)
            {
                h.TruckStock = Math.Min(FoodTruck.MaxStock, NonNeg(tr, "stock")); h.TruckIssued = tr.Bool("issued"); h.TruckEvents = NonNeg(tr, "events");
                h.TruckSold = NonNeg(tr, "sold"); h.TruckRevenue = NonNeg(tr, "revenue"); h.TruckFoodCost = NonNeg(tr, "foodCost");
            }
            if (d.Obj("fuel") is Dictionary<string, object> fu) { h.Refuels = NonNeg(fu, "refuels"); h.FuelSpent = NonNeg(fu, "spent"); h.Tows = NonNeg(fu, "tows"); }
            if (d.Obj("dash") is Dictionary<string, object> da)
            {
                ReadInts(da.Arr("days"), h.DashDay, -1, -1);
                ReadInts(da.Arr("income"), h.DashIncome);
                ReadInts(da.Arr("costs"), h.DashCosts);
                ReadInts(da.Arr("hustle"), h.DashHustle, int.MinValue / 2);
                ReadInts(da.Arr("totals"), h.HustleTotals, int.MinValue / 2);
            }
            return h;
        }

        /// <summary>Schema ≤ 4: every car starts with a full tank (the default), and an owner of the taco truck business
        /// already has its van in the garage (or gets it the first time they ask in the Hustle app).</summary>
        public static void Migrate(PlayerProgress p)
        {
            var h = p.Round7.Hustle ??= new HustleState();
            foreach (var car in p.Garage) if (double.IsNaN(car.Fuel) || car.Fuel <= 0) car.Fuel = 1;
            if (!h.TruckIssued && Properties.Owned(PropertyID.TacoTruck, p) != null && FoodTruck.TruckSlot(p) >= 0) h.TruckIssued = true;
        }
    }
}
