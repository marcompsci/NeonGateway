using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// What the player wears, as indices: `Top` / `Jacket` / `Bottom` / `Shoes` / `Hat` are the game's TopKind /
    /// JacketKind / BottomKind / ShoeKind / HatKind (in that enum order; Hat 0 = none), colours index
    /// `PlayerProfile.ClothColours`.
    /// </summary>
    public struct Outfit : IEquatable<Outfit>
    {
        public int Top, TopColour;
        public bool Jacket;
        public int JacketKind, JacketColour;
        public int Bottom, BottomColour;
        public int Shoes, ShoeColour;
        public int Hat, HatColour;

        public bool Equals(Outfit o) =>
            Top == o.Top && TopColour == o.TopColour && Jacket == o.Jacket && JacketKind == o.JacketKind && JacketColour == o.JacketColour &&
            Bottom == o.Bottom && BottomColour == o.BottomColour && Shoes == o.Shoes && ShoeColour == o.ShoeColour && Hat == o.Hat && HatColour == o.HatColour;
        public override bool Equals(object obj) => obj is Outfit o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Top, TopColour, Jacket, JacketKind, Bottom, BottomColour, Shoes, Hat);
    }

    /// <summary>One fish in the bag (not sold yet).</summary>
    public struct FishCatch : IEquatable<FishCatch>
    {
        public string Species;
        /// <summary>Centimetres, one decimal.</summary>
        public double Size;
        public FishCatch(string species, double size) { Species = species; Size = size; }
        public bool Equals(FishCatch o) => Species == o.Species && Size == o.Size;
        public override bool Equals(object obj) => obj is FishCatch o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Species, Size);
    }

    /// <summary>The catch log for one species.</summary>
    public struct FishRecord
    {
        public int Count;
        public double Best;
    }

    /// <summary>A headline in the in-world news app.</summary>
    public sealed class NewsItem
    {
        public int Id;
        /// <summary>Play-time seconds.</summary>
        public double Time;
        public string Headline, Body;
        /// <summary>"you" (the player's doings), "city", "business", "sports".</summary>
        public string Tag;
        public NewsItem Clone() => (NewsItem)MemberwiseClone();
    }

    /// <summary>
    /// Round 6 life in the city (saved under "life", schema 4): clothes owned and worn, the four player stats, food
    /// boosts, home and gym visits, the street court, the pier's catch, car-meet rep, street events, the week's
    /// business market and decisions, and the news feed.
    /// </summary>
    public sealed class LifeState
    {
        /// <summary>In-game days passed (the clock wrapping past midnight, or a night's sleep).</summary>
        public int Day;

        // Clothes.
        /// <summary>Owned clothing, "itemId/colour" (see `Wardrobe`).</summary>
        public List<string> Owned = new List<string>();
        public bool HasOutfit;
        public Outfit Worn;
        public int OutfitsBought, Haircuts;

        // Stats (`LifeStat` order).
        public double[] Xp = new double[LifeStats.Count];

        // Food.
        public int Meals;
        /// <summary>Play time the food sprint boost runs out, and how big it is (sprint time multiplier).</summary>
        public double BoostUntil, BoostScale = 1;

        // Home and gym.
        public int Sleeps, HomeVisits;
        public int Workouts, BestWorkout;
        public double LastWorkout = -1e9;

        // Street court.
        public int CourtDay = -1, CourtDailyBest, CourtBest, Baskets, Shots, CourtPaidToday;

        // Pier.
        public List<FishCatch> Bag = new List<FishCatch>();
        public Dictionary<string, FishRecord> FishLog = new Dictionary<string, FishRecord>();
        public int FishSold, FishEarned;

        // Car meets.
        public int MeetRep, MeetBest, Meets;
        public int LastMeetDay = -1;
        /// <summary>The best score shown on the night `LastMeetDay`.</summary>
        public int MeetTonight;
        public string MeetBestCar;

        // Street events (`StreetEventKind` order).
        public int[] EventsDone = new int[StreetEvents.KindCount];
        public double[] EventLast = { -1e9, -1e9, -1e9, -1e9 };
        public double EventAny = -1e9;

        // Business week.
        public int MarketWeek = -1;
        public MarketKind Market = MarketKind.Steady;
        /// <summary>The decision on offer this week (-1 none) and which business it's about.</summary>
        public int Offer = -1;
        public PropertyID OfferFor;
        /// <summary>Decisions taken this week: a price change (+0.15 / -0.15), a helper, a marketing push.</summary>
        public double PriceChange;
        public bool Helper, Marketing;
        public PropertyID DecisionFor;
        public int Decisions;
        /// <summary>Business lessons the player has seen (`BusinessWeek` lesson ids).</summary>
        public List<string> Lessons = new List<string>();

        // News.
        public List<NewsItem> News = new List<NewsItem>();
        public int NextNewsId = 1;
        /// <summary>Milestones already in the news (so they're reported once).</summary>
        public List<string> Reported = new List<string>();
        public int LastCityNewsDay = -1;

        /// <summary>Unlock tags ("meet.candy", "meet.rare", ...).</summary>
        public List<string> Unlocks = new List<string>();

        public bool Has(string tag) => Unlocks.Contains(tag);
        public void Unlock(string tag) { if (!string.IsNullOrEmpty(tag) && !Unlocks.Contains(tag)) Unlocks.Add(tag); }

        public LifeState Clone()
        {
            var c = (LifeState)MemberwiseClone();
            c.Owned = new List<string>(Owned);
            c.Xp = (double[])Xp.Clone();
            c.Bag = new List<FishCatch>(Bag);
            c.FishLog = new Dictionary<string, FishRecord>(FishLog);
            c.EventsDone = (int[])EventsDone.Clone();
            c.EventLast = (double[])EventLast.Clone();
            c.Lessons = new List<string>(Lessons);
            c.News = News.ConvertAll(n => n.Clone());
            c.Reported = new List<string>(Reported);
            c.Unlocks = new List<string>(Unlocks);
            return c;
        }
    }
}
