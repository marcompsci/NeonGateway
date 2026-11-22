using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 8 tile-space helpers (continuous column/row on the Port Aurora region map: tile c spans c...c+1).</summary>
    public static class EventPlaces
    {
        static readonly District D = District.PortAurora;
        public static Vec2 T(double col, double row) => new Vec2(col * D.TileSize, (D.Rows - row) * D.TileSize);
        public static double Col(Vec2 p) => p.X / D.TileSize;
        public static double Row(Vec2 p) => D.Rows - p.Y / D.TileSize;
        /// <summary>Inside columns c0...c1, rows r0...r1 (continuous, inclusive of the edges).</summary>
        public static bool In(Vec2 p, double c0, double c1, double r0, double r1)
        {
            double c = Col(p), r = Row(p);
            return c >= c0 && c <= c1 && r >= r0 && r <= r1;
        }
        /// <summary>Sim heading pointing down the map (south, toward the bay): rows increase.</summary>
        public const double South = -Math.PI / 2, North = Math.PI / 2, East = 0, West = Math.PI;
    }

    /// <summary>
    /// Round 8 (phase 18): the Tidelight Festival, Port Aurora's own harbour lights celebration. Three days every city
    /// year (`EventCalendar`): paper lanterns and string lights across Brisa Boulevard and along Sundial Pier, food
    /// stalls on the boulevard's north side, crowds, fireworks over the bay at 9 PM, two festival jobs that pay half
    /// again, and festival-week trade: while it runs the market week is `MarketKind.FestivalWeek` (BusinessWeek: tacos and
    /// the food truck +40%, the arcade +15%), put back when it ends.
    /// </summary>
    public static class Festival
    {
        public const string Name = "Tidelight Festival";
        public const double JobPayBoost = 1.5;
        public const string JobPrefix = "Tidelight: ";

        static readonly District D = District.PortAurora;
        static Vec2 T(double c, double r) => EventPlaces.T(c, r);

        /// <summary>String lights across Brisa Boulevard: from the north kerb pole to the south one (columns clear of the
        /// side streets).</summary>
        public static readonly double[] StringColumns = { 69, 72, 77, 80, 85, 88, 93, 96 };
        public const double NorthPoleRow = 34.72, SouthPoleRow = 39.28;

        /// <summary>The festival's food stalls on the boulevard's north sidewalk, facing the road.</summary>
        public static readonly double[] StallColumns = { 70.4, 72.9, 78.4, 80.9, 86.4, 88.9, 94.4, 96.9 };
        public const double StallRow = 34.32;
        public static readonly string[] StallNames =
        {
            "Lantern Dumplings", "Salt & Ember Corn", "Tidepool Skewers", "Glow Lemonade", "Paper Boat Crêpes", "Harbor Kettle Popcorn",
            "Bayline Bao", "Sunset Shaved Ice",
        };

        /// <summary>Lantern posts along Sundial Pier's walkway (both edges) and around the pier head.</summary>
        public static List<Vec2> PierLanterns()
        {
            var list = new List<Vec2>();
            void Add(Vec2 p) { if (D.Tile(p) == TileKind.Dock) list.Add(p); }   // (not on the big wheel's footing)
            for (double c = 101.6; c <= 110.6; c += 1.5) { Add(T(c, 37.08)); Add(T(c, 38.92)); }
            for (double r = 34.2; r <= 41.8; r += 1.6) { Add(T(112.1, r)); Add(T(118.9, r)); }
            for (double c = 113.6; c <= 117.6; c += 1.6) { Add(T(c, 34.1)); Add(T(c, 41.9)); }
            return list;
        }

        /// <summary>Over the bay off the pier: where the fireworks go up (sim position) and how high they burst (metres).</summary>
        public static Vec2 FireworksAt => T(114.5, 50);
        public const double BurstLow = 55, BurstHigh = 85;

        /// <summary>The festival grounds: the boulevard, the boardwalk and the pier.</summary>
        public static bool InFestival(Vec2 p) => EventPlaces.In(p, 66, 119, 33.5, 42.5);
        public static Vec2 Centre => T(84, 36.8);

        /// <summary>Where the festival crowd stands: by the stalls and along the pier.</summary>
        public static List<(Vec2 at, double heading)> CrowdSpots()
        {
            var list = new List<(Vec2, double)>();
            for (int i = 0; i < StallColumns.Length; i++) list.Add((T(StallColumns[i] + 0.15, StallRow + 0.42), EventPlaces.North));
            for (int i = 0; i < StallColumns.Length; i += 2) list.Add((T(StallColumns[i] + 0.9, StallRow + 0.55), EventPlaces.West + 0.4));
            list.Add((T(112.3, 37.5), EventPlaces.East)); list.Add((T(113.8, 39.6), EventPlaces.South + 0.3));
            list.Add((T(116.2, 40.9), EventPlaces.South)); list.Add((T(105.5, 37.4), EventPlaces.South));
            return list;
        }

        /// <summary>Counts a visit to the grounds once per festival. Returns true on the first visit.</summary>
        public static bool Visit(EventsState s, int day, float hour, Vec2 at)
        {
            int fd = EventCalendar.FestivalDayNow(day, hour);
            if (fd < 0 || !InFestival(at)) return false;
            int first = EventCalendar.FestivalFirstDay(fd);
            if (s.LastFestivalVisit == first) return false;
            s.LastFestivalVisit = first;
            s.FestivalsVisited++;
            return true;
        }

        /// <summary>Counts fireworks seen tonight (near the bay, the boulevard or the beach). True on the first time.</summary>
        public static bool SawFireworks(EventsState s, int day, float hour, Vec2 at)
        {
            if (!EventCalendar.FireworksOn(day, hour) || s.LastFireworksDay == day) return false;
            if ((at - FireworksAt).Length > 520 * CityWeather.PointsPerMetre && !InFestival(at)) return false;
            s.LastFireworksDay = day;
            s.FireworksSeen++;
            return true;
        }

        /// <summary>Festival week for the businesses while the festival runs; the week's own market back when it ends.
        /// Returns true when it changed the market.</summary>
        public static bool ApplyMarket(PlayerProgress p, EventsState s, bool on, double now)
        {
            var life = p.Life;
            if (on)
            {
                if (life.MarketWeek < 0) BusinessWeek.Advance(p, now);
                if (life.Market == MarketKind.FestivalWeek) return false;
                // (Tills aren't emptied: what's waiting is paid at festival rates, a small gift from the crowds.)
                life.Market = MarketKind.FestivalWeek;
                s.MarketForced = true;
                return true;
            }
            if (!s.MarketForced) return false;
            s.MarketForced = false;
            if (life.MarketWeek < 0) return false;
            var natural = BusinessWeek.ConditionFor(life.MarketWeek);
            if (life.Market == natural) return false;
            life.Market = natural;
            return true;
        }

        static Vec2 Z(District d, ZoneID z) => d.Zones[z].Rect.Center;

        /// <summary>The two festival jobs (they start where the player stands): lantern crates from the fish market to
        /// the pier, and the fireworks crew from the terminal gate to the boardwalk. Paid half again.</summary>
        public static List<MissionDef> Jobs(District d, Vec2 from, double heading)
        {
            var jobs = new List<MissionDef>(2);
            var start = new SpawnPoint(from, heading);
            if (d.Zones.ContainsKey(ZoneID.WharfMarket) && d.Zones.ContainsKey(ZoneID.SundialPier))
            {
                double run = StreetWork.RoadDistance(d, from, Z(d, ZoneID.WharfMarket)) + StreetWork.RoadDistance(d, Z(d, ZoneID.WharfMarket), Z(d, ZoneID.SundialPier));
                int pay = (int)(Math.Round((110 + run * 0.06) * JobPayBoost / 10) * 10);
                jobs.Add(new MissionDef(MissionID.Courier, JobPrefix + "lantern crates to the pier",
                    "The lantern crew's short of paper lanterns: pick up the crates at the Brightwater fish market and get them to Sundial Pier before dusk. Festival rates.",
                    MissionKind.TimedDelivery, 0, start, new[] { Objective.Reach(ZoneID.WharfMarket), Objective.Reach(ZoneID.SundialPier) },
                    StreetWork.Limit(run) + 15, pay, Math.Max(20, pay / 10), new[] { "Pick up the crates at the fish market", "Deliver to Sundial Pier" },
                    collectLabel: "LANTERNS", startsHere: true));
            }
            if (d.Zones.ContainsKey(ZoneID.IronsideGate) && d.Zones.ContainsKey(ZoneID.Boardwalk))
            {
                double run = StreetWork.RoadDistance(d, from, Z(d, ZoneID.IronsideGate)) + StreetWork.RoadDistance(d, Z(d, ZoneID.IronsideGate), Z(d, ZoneID.Boardwalk));
                int pay = (int)(Math.Round((130 + run * 0.06) * JobPayBoost / 10) * 10);
                jobs.Add(new MissionDef(MissionID.TaxiFare, JobPrefix + "fireworks crew to the boardwalk",
                    "The fireworks crew finish their shift at the terminal gate and the barge leaves from the boardwalk. Smooth driving: they're carrying the fuses.",
                    MissionKind.Taxi, 0, start, new[] { Objective.Reach(ZoneID.IronsideGate), Objective.Reach(ZoneID.Boardwalk) },
                    StreetWork.Limit(run) + 15, pay, Math.Max(20, pay / 10), new[] { "Pick up the crew at the terminal gate", "Drop them at the boardwalk" },
                    collectLabel: "TAXI", startsHere: true));
            }
            return jobs;
        }

        public static bool IsFestivalJob(MissionDef def) => def != null && def.Title != null && def.Title.StartsWith(JobPrefix, StringComparison.Ordinal);
    }

    // MARK: Night market (phase 19)

    public enum StallKind { Food, Crafts, Parts }

    public readonly struct MarketItem
    {
        public readonly string Id, Name;
        public readonly StallKind Stall;
        public readonly int Price;
        /// <summary>Food: health back and a sprint boost (seconds, scale), like the street food vendors.</summary>
        public readonly double Heal, BoostSeconds, BoostScale;
        /// <summary>Parts: the event paint it unlocks (`EventPaints`).</summary>
        public readonly string Unlock;

        public MarketItem(string id, string name, StallKind stall, int price, double heal = 0, double boostSeconds = 0, double boostScale = 1, string unlock = null)
        {
            Id = id; Name = name; Stall = stall; Price = price; Heal = heal; BoostSeconds = boostSeconds; BoostScale = boostScale; Unlock = unlock;
        }
    }

    /// <summary>
    /// The Aurora Night Market: Friday and Saturday nights in Aurora Plaza (6 PM to 2 AM). Six stalls in two rows: food
    /// (health and a sprint boost), crafts (souvenirs to collect, each once) and the Second Gear Swap used-parts stall
    /// (three rare paints sold nowhere else, and one used rim set a week at under half the shop price, fitted to the car
    /// you have selected).
    /// </summary>
    public static class NightMarket
    {
        public const string Name = "Aurora Night Market";
        public const string RimDealId = "rimDeal";
        public static readonly string[] StallNames = { "Tide Pot Kitchen", "Lantern & Loom Crafts", "Second Gear Swap" };
        public static string StallName(StallKind k) => StallNames[(int)k];

        public static readonly MarketItem[] Items =
        {
            new MarketItem("garlicNoodles", "Garlic noodle cup", StallKind.Food, 14, heal: 25, boostSeconds: 60, boostScale: 1.15),
            new MarketItem("charredCorn", "Charred chilli corn", StallKind.Food, 9, heal: 15),
            new MarketItem("mangoIce", "Mango shaved ice", StallKind.Food, 12, heal: 10, boostSeconds: 90, boostScale: 1.1),
            new MarketItem("tideLantern", "Paper tide lantern", StallKind.Crafts, 60),
            new MarketItem("bayMap", "Hand-printed bay map", StallKind.Crafts, 80),
            new MarketItem("driftGull", "Driftwood gull", StallKind.Crafts, 45),
            new MarketItem("glassFloat", "Glass float keyring", StallKind.Crafts, 35),
            new MarketItem("neonPostcards", "Neon postcard set", StallKind.Crafts, 25),
            new MarketItem("marketTote", "Woven market tote", StallKind.Crafts, 50),
            new MarketItem("paintCopper", "Rare paint: Market Copper", StallKind.Parts, 900, unlock: EventPaints.Copper),
            new MarketItem("paintFogline", "Rare paint: Fogline Silver", StallKind.Parts, 900, unlock: EventPaints.Fogline),
            new MarketItem("paintEmber", "Rare paint: Ember Glow", StallKind.Parts, 1_100, unlock: EventPaints.Ember),
            new MarketItem(RimDealId, "Used rim set (this week's find)", StallKind.Parts, 0),
        };

        public static MarketItem? Find(string id)
        {
            for (int i = 0; i < Items.Length; i++) if (Items[i].Id == id) return Items[i];
            return null;
        }

        public static int Souvenirs
        {
            get { int n = 0; foreach (var it in Items) if (it.Stall == StallKind.Crafts) n++; return n; }
        }

        static Vec2 T(double c, double r) => EventPlaces.T(c, r);

        /// <summary>Aurora Plaza (columns 45-48, rows 28-34).</summary>
        public static bool InMarket(Vec2 p) => EventPlaces.In(p, 44.6, 49.4, 27.6, 35.4);
        public static Vec2 Centre => T(47, 31.5);

        /// <summary>The six stalls: two rows facing the middle aisle (west row looks east, east row looks west).</summary>
        public static readonly (double col, double row, double heading, StallKind kind)[] Stalls =
        {
            (45.75, 29.2, EventPlaces.East, StallKind.Food), (45.75, 31.4, EventPlaces.East, StallKind.Crafts), (45.75, 33.6, EventPlaces.East, StallKind.Food),
            (48.25, 29.2, EventPlaces.West, StallKind.Parts), (48.25, 31.4, EventPlaces.West, StallKind.Food), (48.25, 33.6, EventPlaces.West, StallKind.Crafts),
        };

        public static Vec2 StallAt(int i) => T(Stalls[i].col, Stalls[i].row);
        /// <summary>Where a shopper stands to use stall `i` (1.6 m in front of it, in the aisle).</summary>
        public static Vec2 CounterAt(int i)
        {
            double h = Stalls[i].heading;
            return StallAt(i) + new Vec2(Math.Cos(h), Math.Sin(h)) * (1.9 * CityWeather.PointsPerMetre);
        }

        /// <summary>The stall within reach (`reach` points of a counter), or -1.</summary>
        public static int StallNear(Vec2 at, double reach = 2.2 * 12.8)
        {
            int best = -1;
            double bd = reach;
            for (int i = 0; i < Stalls.Length; i++)
            {
                double dd = (CounterAt(i) - at).Length;
                if (dd < bd) { bd = dd; best = i; }
            }
            return best;
        }

        /// <summary>This week's used rim set: never stock, a colour that suits it.</summary>
        public static RimSetup RimDeal(int week)
        {
            var rng = new SplitMix64(unchecked((ulong)(week + 1) * 0xA24BAED4963EE407UL));
            var style = (RimStyle)(1 + LifeRandom.Below(ref rng, 5));
            int colour = LifeRandom.Below(ref rng, RimColors.Names.Length);
            return new RimSetup(style, colour);
        }

        /// <summary>45% of what the set costs new (style + colour), to the nearest 10.</summary>
        public static int RimDealPrice(int week)
        {
            var r = RimDeal(week);
            return (int)Math.Round((r.Style.Price() + RimColors.Price) * 0.45 / 10, MidpointRounding.AwayFromZero) * 10;
        }

        public static int PriceOf(MarketItem item, int week) => item.Id == RimDealId ? RimDealPrice(week) : item.Price;

        public enum Refusal { Closed, Unknown, AlreadyOwned, SoldOut, NoCar, NotEnoughCredits }

        public static string Message(this Refusal r)
        {
            switch (r)
            {
                case Refusal.Closed: return "The market's closed. Friday and Saturday nights from 6 PM.";
                case Refusal.AlreadyOwned: return "You've already got that one.";
                case Refusal.SoldOut: return "Sold: this week's rims are gone. A new set turns up next week.";
                case Refusal.NoCar: return "You need a car of your own to fit rims to.";
                case Refusal.NotEnoughCredits: return "Not enough cash for that.";
                default: return "They don't sell that here.";
            }
        }

        /// <summary>Counts a visit once per market night. True on the first visit of the night.</summary>
        public static bool Visit(EventsState s, int day, float hour, Vec2 at)
        {
            int night = EventCalendar.MarketNightNow(day, hour);
            if (night < 0 || !InMarket(at) || s.LastMarketVisit == night) return false;
            s.LastMarketVisit = night;
            s.MarketsVisited++;
            return true;
        }

        /// <summary>
        /// Buys at the market (open nights only). Food is eaten at once (health, sprint boost); crafts are kept (once each);
        /// rare paints unlock in every body shop; the rim deal is fitted to the selected garage car. The ledger gets a
        /// Lifestyle entry (food, crafts) or a Mods entry (parts).
        /// </summary>
        public static Refusal? Buy(PlayerProgress p, string id, int day, float hour, double now, City city = null)
        {
            if (!EventCalendar.MarketOn(day, hour)) return Refusal.Closed;
            if (!(Find(id) is MarketItem item)) return Refusal.Unknown;
            var s = Round8State.Of(p);
            int week = EventCalendar.Week(EventCalendar.MarketNightNow(day, hour));
            int price = PriceOf(item, week);
            switch (item.Stall)
            {
                case StallKind.Crafts:
                    if (s.Souvenirs.Contains(item.Id)) return Refusal.AlreadyOwned;
                    break;
                case StallKind.Parts:
                    if (item.Unlock != null && s.Has(item.Unlock)) return Refusal.AlreadyOwned;
                    if (item.Id == RimDealId)
                    {
                        if (s.RimDealWeek == week) return Refusal.SoldOut;
                        if (p.Garage.Count == 0) return Refusal.NoCar;
                    }
                    break;
            }
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            p.Credits -= price;
            s.MarketBuys++;
            switch (item.Stall)
            {
                case StallKind.Food:
                {
                    p.Books.Record(-price, LedgerCategory.Lifestyle, $"{StallName(StallKind.Food)}: {item.Name.ToLowerInvariant()}", now);
                    s.Snacks++;
                    var life = p.Life;
                    life.Meals++;
                    if (city != null && item.Heal > 0) city.SetHealth(city.Health + item.Heal);
                    if (item.BoostSeconds > 0)
                    {
                        bool running = life.BoostUntil > now;
                        life.BoostScale = running ? Math.Max(life.BoostScale, item.BoostScale) : item.BoostScale;
                        life.BoostUntil = now + item.BoostSeconds;
                    }
                    break;
                }
                case StallKind.Crafts:
                    p.Books.Record(-price, LedgerCategory.Lifestyle, $"{StallName(StallKind.Crafts)}: {item.Name.ToLowerInvariant()}", now);
                    s.Souvenirs.Add(item.Id);
                    break;
                default:
                    if (item.Id == RimDealId)
                    {
                        int slot = Math.Max(0, Math.Min(p.Garage.Count - 1, p.SelectedVehicle));
                        var deal = RimDeal(week);
                        p.Garage[slot].Rims = deal;
                        s.RimDealWeek = week;
                        p.Books.Record(-price, LedgerCategory.Mods, $"{StallName(StallKind.Parts)}: used {deal.Style.Name().ToLowerInvariant()} rims ({RimColors.Names[deal.Color].ToLowerInvariant()})", now);
                    }
                    else
                    {
                        s.Unlock(item.Unlock);
                        p.Books.Record(-price, LedgerCategory.Mods, $"{StallName(StallKind.Parts)}: {item.Name.ToLowerInvariant()}", now);
                    }
                    break;
            }
            return null;
        }
    }

    /// <summary>
    /// Round 8 paints (PaintShop.Colours after the three meet paints): three rare colours sold only at the night market's
    /// used-parts stall, and Finals Flare, the race league champion's own colour.
    /// </summary>
    public static class EventPaints
    {
        public const string Copper = "r8.paint.copper", Fogline = "r8.paint.fogline", Ember = "r8.paint.ember", Finals = "r8.paint.finals";
        public static readonly string[] Tags = { Copper, Fogline, Ember, Finals };
        /// <summary>The first event paint's index in PaintShop.Colours.</summary>
        public const int First = PaintShop.BaseColourCount + 3;
        public static int Count => Tags.Length;
        public static int ColourOf(string tag) => Array.IndexOf(Tags, tag) is int i && i >= 0 ? First + i : -1;
        /// <summary>The unlock a colour index needs (null when it isn't an event paint).</summary>
        public static string TagOf(int colour) => colour >= First && colour < First + Tags.Length ? Tags[colour - First] : null;
        public static string Hint(int colour) =>
            TagOf(colour) == Finals ? "Finals Flare: win the race league finals to earn it." : "A rare paint: find it at the night market's Second Gear Swap stall.";
    }
}
