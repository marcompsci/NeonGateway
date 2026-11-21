using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Places the player can live: the Safehouse garage (always theirs) and four more to buy.</summary>
    public enum HomeID { SafehouseRow, HillsideLoft, EastHarborFlat, DocksLockup, AlleysWalkup }

    public sealed class HomeSpec
    {
        public readonly HomeID Id;
        public readonly string Name;
        /// <summary>Matches `District.NeighborhoodName` at the spawn.</summary>
        public readonly string Neighbourhood;
        public readonly string Blurb;
        public readonly int Price;
        public readonly int RequiredRepLevel;
        /// <summary>Road tile the player wakes up on, and the heading.</summary>
        public readonly TileCoord SpawnTile;
        public readonly double Heading;
        /// <summary>Road tile where the player's car waits.</summary>
        public readonly TileCoord ParkTile;

        public HomeSpec(HomeID id, string name, string neighbourhood, string blurb, int price, int rep, TileCoord spawn, double heading, TileCoord park)
        {
            Id = id; Name = name; Neighbourhood = neighbourhood; Blurb = blurb; Price = price; RequiredRepLevel = rep;
            SpawnTile = spawn; Heading = heading; ParkTile = park;
        }
    }

    /// <summary>
    /// Homes in other neighbourhoods (Unity build; modelled on Swift Economy/Properties.swift's buying rules: a price,
    /// a reputation gate, the purchase filed as an investment in the books). A bust, a knockout or "restart" puts
    /// the player at the nearest home they own, with their car parked outside.
    /// </summary>
    public static class Homes
    {
        public static readonly HomeID[] AllCases = (HomeID[])Enum.GetValues(typeof(HomeID));
        /// <summary>Resale value share, like the businesses.</summary>
        public const double ValueShare = 0.6;

        static readonly Dictionary<HomeID, HomeSpec> Specs = new Dictionary<HomeID, HomeSpec>
        {
            [HomeID.SafehouseRow] = new HomeSpec(HomeID.SafehouseRow, "The Safehouse", "Safehouse Row",
                "Your garage off Harbor Avenue. Where it all started.", 0, 0, new TileCoord(19, 18), -Math.PI / 2, new TileCoord(18, 18)),
            [HomeID.AlleysWalkup] = new HomeSpec(HomeID.AlleysWalkup, "Lantern Walk-up", "The Alleys",
                "A third-floor walk-up over a noodle bar. Cheap, loud, close to everything west.", 4_500, 0, new TileCoord(2, 23), -Math.PI / 2, new TileCoord(3, 25)),
            [HomeID.DocksLockup] = new HomeSpec(HomeID.DocksLockup, "Pier Row Lock-up", "The Docks",
                "A roller-door lock-up between the container rows. Smells of salt and diesel.", 6_000, 0, new TileCoord(12, 41), 0, new TileCoord(14, 41)),
            [HomeID.EastHarborFlat] = new HomeSpec(HomeID.EastHarborFlat, "Beacon Street Flat", "East Harbor",
                "A corner flat above a laundromat with a view of the night market.", 9_000, 1, new TileCoord(30, 28), 0, new TileCoord(32, 28)),
            [HomeID.HillsideLoft] = new HomeSpec(HomeID.HillsideLoft, "Ridgeview Loft", "Hillside",
                "A glass-fronted loft up on the hill. The whole bay lights up below you at night.", 12_000, 2, new TileCoord(10, 9), 0, new TileCoord(8, 9)),
        };

        /// <summary>The homes that can be bought (all but the Safehouse).</summary>
        public static readonly IReadOnlyList<HomeID> ForSale = new[] { HomeID.AlleysWalkup, HomeID.DocksLockup, HomeID.EastHarborFlat, HomeID.HillsideLoft };

        public static HomeSpec Spec(this HomeID id) => Specs[id];

        public static string RawValue(this HomeID id)
        {
            var s = id.ToString();
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        public static HomeID? FromRaw(string raw)
        {
            foreach (var h in AllCases) if (h.RawValue() == raw) return h;
            return null;
        }

        public static bool Owns(HomeID id, PlayerProgress p) => id == HomeID.SafehouseRow || p.Homes.Contains(id.RawValue());

        public enum RefusalKind { AlreadyOwned, Locked, NotEnoughCredits, NotForSale }

        public readonly struct Refusal : IEquatable<Refusal>
        {
            public readonly RefusalKind Kind;
            public readonly int Amount;
            public Refusal(RefusalKind kind, int amount = 0) { Kind = kind; Amount = amount; }
            public bool Equals(Refusal o) => Kind == o.Kind && Amount == o.Amount;
            public override bool Equals(object obj) => obj is Refusal o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(Kind, Amount);
            public override string ToString() => $"{Kind}({Amount})";

            public string Message()
            {
                switch (Kind)
                {
                    case RefusalKind.AlreadyOwned: return "It's already yours.";
                    case RefusalKind.Locked: return $"Needs rep level {Amount}.";
                    case RefusalKind.NotEnoughCredits: return $"You're ¢{Amount:N0} short.";
                    default: return "That one isn't for sale.";
                }
            }
        }

        public static Refusal? Buy(HomeID id, PlayerProgress p, double now = 0)
        {
            if (id == HomeID.SafehouseRow) return new Refusal(RefusalKind.NotForSale);
            if (Owns(id, p)) return new Refusal(RefusalKind.AlreadyOwned);
            var spec = id.Spec();
            if (ProgressionRules.Level(p.ReputationXP) < spec.RequiredRepLevel) return new Refusal(RefusalKind.Locked, spec.RequiredRepLevel);
            if (p.Credits < spec.Price) return new Refusal(RefusalKind.NotEnoughCredits, spec.Price - p.Credits);
            p.Credits -= spec.Price;
            p.Homes.Add(id.RawValue());
            p.Books.Record(-spec.Price, LedgerCategory.Investments, $"Bought the {spec.Name}", now);
            return null;
        }

        /// <summary>Homes the player owns, the Safehouse first.</summary>
        public static List<HomeID> Owned(PlayerProgress p)
        {
            var list = new List<HomeID>();
            foreach (var h in AllCases) if (Owns(h, p)) list.Add(h);
            return list;
        }

        public static SpawnPoint Spawn(HomeID id, District d) => new SpawnPoint(d.Center(id.Spec().SpawnTile), id.Spec().Heading);
        public static Vec2 Parking(HomeID id, District d) => d.Center(id.Spec().ParkTile);

        /// <summary>The owned home closest to `position` (ties go to the earlier one, the Safehouse first).</summary>
        public static HomeID Nearest(PlayerProgress p, District d, Vec2 position)
        {
            var best = HomeID.SafehouseRow;
            double bestD = double.MaxValue;
            foreach (var h in AllCases)
            {
                if (!Owns(h, p)) continue;
                double dist = (d.Center(h.Spec().SpawnTile) - position).Length;
                if (dist < bestD) { bestD = dist; best = h; }
            }
            return best;
        }

        /// <summary>What the homes the player bought are worth (net worth).</summary>
        public static int AssetValue(PlayerProgress p)
        {
            int v = 0;
            foreach (var raw in p.Homes)
                if (FromRaw(raw) is HomeID h) v += (int)Math.Round(h.Spec().Price * ValueShare, MidpointRounding.AwayFromZero);
            return v;
        }
    }
}
