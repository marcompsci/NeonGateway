using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>The five Messages contacts as friends (same order as the game's `ContactID`).</summary>
    public enum FriendID { Juno, Tavi, Marisol, Rook, Benny }

    /// <summary>What you can do together. Each happens at a round-6 place (the diner is the Satellite Diner's front).</summary>
    public enum HangoutKind { Hoops, Gym, Fishing, Diner, CarMeet }

    public sealed class FriendProfile
    {
        public readonly FriendID Id;
        public readonly string Name, First;
        public readonly HangoutKind Favourite;
        /// <summary>Free for a hangout from this hour to `FreeTo` (wraps past midnight when `FreeTo` &lt; `FreeFrom`).</summary>
        public readonly float FreeFrom, FreeTo;
        /// <summary>What they're doing when they can't come (their work).</summary>
        public readonly string BusyWith;
        public FriendProfile(FriendID id, string name, HangoutKind favourite, float from, float to, string busyWith)
        {
            Id = id; Name = name; First = name.Split(' ')[0]; Favourite = favourite; FreeFrom = from; FreeTo = to; BusyWith = busyWith;
        }
    }

    /// <summary>A hangout in progress (not saved: a relaunch simply ends it).</summary>
    public sealed class Hangout
    {
        public enum Stage { Coming, Together, Activity, Done }
        public FriendID Friend;
        public HangoutKind Kind;
        public Stage Now;
        public double StartedAt;
        /// <summary>0...1: how well the activity went (baskets made, beats hit, a fish landed...).</summary>
        public double Quality;
    }

    /// <summary>What finishing a hangout gave.</summary>
    public struct HangoutResult
    {
        public FriendID Friend;
        public int Xp, LevelBefore, LevelAfter;
        /// <summary>Credits from a perk paid at the end (Marisol's business boost), 0 if none.</summary>
        public int Paid;
        public bool LevelledUp => LevelAfter > LevelBefore;
    }

    /// <summary>
    /// Round 7 phase 25: friendships with the five contacts. Invite one through Messages to shoot hoops, train at the
    /// beach gym, fish off the pier, eat at the Satellite Diner or go to the night car meet; they walk over, join in,
    /// and the friendship grows (levels 0-5). Levels unlock perks. Friendships are platonic: mates, mentors and crew.
    /// Pure rules: the game passes the hour and the calendar day in.
    /// </summary>
    public static class Friends
    {
        public const int MaxLevel = 5;
        /// <summary>Friendship points needed for levels 1...5.</summary>
        public static readonly int[] Thresholds = { 80, 200, 380, 620, 920 };
        public const int HangoutXp = 60, FavouriteBonus = 25, QualityXp = 35;
        /// <summary>A second (third...) hangout with the same friend on the same day counts this much.</summary>
        public const double RepeatScale = 0.35;
        /// <summary>The diner hangout's bill (each; Benny's perk makes it free).</summary>
        public const int DinerPrice = 24;
        public const double DinerHeal = 40;

        public static readonly IReadOnlyList<FriendProfile> All = new[]
        {
            new FriendProfile(FriendID.Juno, ChapterTwo.Contact, HangoutKind.Diner, 9f, 19f, "running the Satellite Diner's night window"),
            new FriendProfile(FriendID.Tavi, "Tavi Brandt", HangoutKind.CarMeet, 17f, 2f, "under a car at Low Tide Body & Paint"),
            new FriendProfile(FriendID.Marisol, "Marisol Achebe", HangoutKind.Gym, 7f, 21f, "doing the books for the Brisa shops"),
            new FriendProfile(FriendID.Rook, "Rook Ashby", HangoutKind.Hoops, 15f, 4f, "asleep after a late race night"),
            new FriendProfile(FriendID.Benny, "Benny Quan", HangoutKind.Fishing, 13f, 23f, "on the lunch rush at the taco truck"),
        };

        public static readonly HangoutKind[] Kinds = { HangoutKind.Hoops, HangoutKind.Gym, HangoutKind.Fishing, HangoutKind.Diner, HangoutKind.CarMeet };
        public static readonly FriendID[] Ids = { FriendID.Juno, FriendID.Tavi, FriendID.Marisol, FriendID.Rook, FriendID.Benny };

        public static FriendProfile Of(FriendID f) => All[(int)f];

        public static string Label(this HangoutKind k)
        {
            switch (k)
            {
                case HangoutKind.Hoops: return "Shoot hoops";
                case HangoutKind.Gym: return "Gym session";
                case HangoutKind.Fishing: return "Go fishing";
                case HangoutKind.Diner: return "Eat at the diner";
                default: return "Car meet";
            }
        }

        public static string Where(this HangoutKind k)
        {
            switch (k)
            {
                case HangoutKind.Hoops: return "the Ember Hill half-court";
                case HangoutKind.Gym: return "the Sundial beach gym";
                case HangoutKind.Fishing: return "the end of Sundial Pier";
                case HangoutKind.Diner: return "the Satellite Diner";
                default: return "the Ironside car meet";
            }
        }

        /// <summary>Where the two of you meet (sim points). The diner is the walkable tile nearest its front.</summary>
        public static Vec2 Spot(HangoutKind k)
        {
            switch (k)
            {
                case HangoutKind.Hoops: return LifeSpots.Court;
                case HangoutKind.Gym: return LifeSpots.Gym;
                case HangoutKind.Fishing: return LifeSpots.FishingSpot;
                case HangoutKind.Diner: return SocialSpots.Diner;
                default: return LifeSpots.MeetLot;
            }
        }

        // MARK: Levels

        public static int Level(int xp)
        {
            int l = 0;
            while (l < MaxLevel && xp >= Thresholds[l]) l++;
            return l;
        }

        public static int Level(SocialState s, FriendID f) => Level(s.FriendXp[(int)f]);

        /// <summary>Points into the current level and the points it needs (null at the top).</summary>
        public static (int into, int need)? Next(SocialState s, FriendID f)
        {
            int xp = s.FriendXp[(int)f], l = Level(xp);
            if (l >= MaxLevel) return null;
            int from = l == 0 ? 0 : Thresholds[l - 1];
            return (xp - from, Thresholds[l] - from);
        }

        static readonly string[] Titles = { "Contact", "Friendly", "Friend", "Good friend", "Close friend", "Best mates" };
        public static string Title(int level) => Titles[Math.Max(0, Math.Min(MaxLevel, level))];

        // MARK: Invites

        public enum Refusal { NoProfile, Busy, WrongTime, AlreadyOut }

        public static bool FreeAt(FriendID f, float hour)
        {
            var p = Of(f);
            hour = ((hour % 24f) + 24f) % 24f;
            return p.FreeFrom <= p.FreeTo ? hour >= p.FreeFrom && hour < p.FreeTo : hour >= p.FreeFrom || hour < p.FreeTo;
        }

        /// <summary>The car meet only runs at night; the rest is open all day.</summary>
        public static bool KindOpen(HangoutKind k, float hour) => k != HangoutKind.CarMeet || LifeSpots.MeetHours(hour);

        public static Refusal? CanInvite(SocialState s, PlayerProgress p, FriendID f, HangoutKind k, float hour)
        {
            if (p?.Profile == null) return Refusal.NoProfile;
            if (s.Active != null) return Refusal.AlreadyOut;
            if (!KindOpen(k, hour)) return Refusal.WrongTime;
            if (!FreeAt(f, hour)) return Refusal.Busy;
            return null;
        }

        static string Hour(float h)
        {
            int hh = (int)h % 24;
            return hh == 0 ? "midnight" : hh == 12 ? "noon" : hh < 12 ? $"{hh} am" : $"{hh - 12} pm";
        }

        /// <summary>The friend's text back (yes, or why not and when they're free).</summary>
        public static string Reply(FriendID f, HangoutKind k, Refusal? r)
        {
            var p = Of(f);
            if (r == null)
            {
                if (k == p.Favourite) return f == FriendID.Juno ? "The diner? My own booth, my treat to myself. Coming!"
                                     : f == FriendID.Tavi ? "A meet? I'll bring the good torch. See you in the lot!"
                                     : f == FriendID.Marisol ? "A workout is the best meeting there is. On my way."
                                     : f == FriendID.Rook ? "Hoops? You're on. Loser buys the cold brews."
                                     : "Fishing! Best thing about this town. I'll bring snacks.";
                return $"Sounds good! Meet you at {k.Where()}.";
            }
            switch (r.Value)
            {
                case Refusal.Busy: return $"Can't right now, I'm {p.BusyWith}. I'm free from {Hour(p.FreeFrom)} to {Hour(p.FreeTo)}.";
                case Refusal.WrongTime: return "The meet only starts after 8 pm. Ask me again tonight?";
                case Refusal.AlreadyOut: return "You're already out with someone. Next time!";
                default: return "Make your player first.";
            }
        }

        /// <summary>Sends the invite: the friend is on their way (`Hangout.Stage.Coming`).</summary>
        public static Refusal? Invite(SocialState s, PlayerProgress p, FriendID f, HangoutKind k, float hour, double now)
        {
            var r = CanInvite(s, p, f, k, hour);
            if (r != null) return r;
            s.Active = new Hangout { Friend = f, Kind = k, Now = Hangout.Stage.Coming, StartedAt = now };
            s.Invites++;
            return null;
        }

        public static void Cancel(SocialState s) => s.Active = null;

        /// <summary>The friendship points a hangout is worth (before the same-day repeat scale).</summary>
        public static int XpFor(FriendID f, HangoutKind k, double quality)
        {
            double q = double.IsNaN(quality) ? 0 : Math.Max(0, Math.Min(1, quality));
            return HangoutXp + (k == Of(f).Favourite ? FavouriteBonus : 0) + (int)Math.Round(QualityXp * q, MidpointRounding.AwayFromZero);
        }

        /// <summary>Ends the active hangout after the activity: points (less for a repeat the same day), the tallies, and
        /// Marisol's boost when it's due. `waiting` is the profit in the player's tills (for the boost). Null if none active.</summary>
        public static HangoutResult? Finish(SocialState s, PlayerProgress p, double quality, int day, double now, int waiting = 0)
        {
            var h = s.Active;
            if (h == null) return null;
            int i = (int)h.Friend;
            var res = new HangoutResult { Friend = h.Friend, LevelBefore = Level(s.FriendXp[i]) };
            int xp = XpFor(h.Friend, h.Kind, quality);
            if (s.LastHangoutDay[i] == day) xp = (int)Math.Round(xp * RepeatScale, MidpointRounding.AwayFromZero);
            s.FriendXp[i] = Math.Min(Thresholds[MaxLevel - 1] + 500, s.FriendXp[i] + xp);
            s.LastHangoutDay[i] = day;
            s.Hangouts[i]++;
            s.KindsDone[(int)h.Kind]++;
            res.Xp = xp;
            res.LevelAfter = Level(s.FriendXp[i]);
            if (h.Friend == FriendID.Marisol)
            {
                int boost = BusinessBoost(s, waiting, day);
                if (boost > 0)
                {
                    s.BoostDay = day;
                    p.Earn(boost, LedgerCategory.Bonuses, "Marisol's advice: a better week for the shops", now);
                    res.Paid = boost;
                }
            }
            h.Now = Hangout.Stage.Done;
            s.Active = null;
            return res;
        }

        public static int TotalHangouts(SocialState s)
        {
            int n = 0;
            for (int i = 0; i < s.Hangouts.Length; i++) n += s.Hangouts[i];
            return n;
        }

        public static int BestLevel(SocialState s)
        {
            int b = 0;
            for (int i = 0; i < s.FriendXp.Length; i++) b = Math.Max(b, Level(s.FriendXp[i]));
            return b;
        }

        /// <summary>How many friends are at `level` or above.</summary>
        public static int AtLeast(SocialState s, int level)
        {
            int n = 0;
            for (int i = 0; i < s.FriendXp.Length; i++) if (Level(s.FriendXp[i]) >= level) n++;
            return n;
        }

        // MARK: Perks

        /// <summary>Tavi: a mate's rate on repairs at Low Tide (share of the bill knocked off).</summary>
        public static double RepairDiscount(SocialState s)
        {
            int l = Level(s, FriendID.Tavi);
            return l >= 5 ? 0.20 : l >= 3 ? 0.12 : l >= 1 ? 0.05 : 0;
        }

        /// <summary>The discounted part of a repair bill (whole credits, rounded down).</summary>
        public static int RepairRebate(SocialState s, int bill) => bill <= 0 ? 0 : (int)Math.Floor(bill * RepairDiscount(s));

        /// <summary>Juno: regulars tip the driver she recommends (share added to job pay).</summary>
        public static double JobBonus(SocialState s)
        {
            int l = Level(s, FriendID.Juno);
            return l >= 4 ? 0.10 : l >= 2 ? 0.05 : 0;
        }

        public static int JobTip(SocialState s, int pay) => pay <= 0 ? 0 : (int)Math.Floor(pay * JobBonus(s));

        /// <summary>Rook: race intel (the rival's time and where they're slow) from level 1.</summary>
        public static bool RaceIntel(SocialState s) => Level(s, FriendID.Rook) >= 1;

        /// <summary>Rook: a bonus on top of a won race's prize from level 3.</summary>
        public static double RaceBonus(SocialState s)
        {
            int l = Level(s, FriendID.Rook);
            return l >= 5 ? 0.25 : l >= 3 ? 0.10 : 0;
        }

        /// <summary>The intel line for race `i` (the rival and the time to beat; checkpoints in order).</summary>
        public static string Intel(int race)
        {
            if (race < 0 || race >= RaceSeries.Count) return null;
            var rival = RaceSeries.Rivals[race];
            double t = RaceSeries.RivalTime(race);
            return $"Rook's intel: {rival.Name} runs {t:0.0} s. Brake early for the tight turns, then floor it on the straights: that's where the time is.";
        }

        /// <summary>Benny: one free meal a day at his truck from level 1 (and the diner bill from level 3).</summary>
        public static bool FreeMealReady(SocialState s, int day) => Level(s, FriendID.Benny) >= 1 && s.FreeMealDay != day;
        public static bool FreeDiner(SocialState s) => Level(s, FriendID.Benny) >= 3;

        public static void UseFreeMeal(SocialState s, int day) => s.FreeMealDay = day;

        /// <summary>Marisol: a hangout with her from level 2 pays a "consulting" boost once a day: a share of the profit
        /// waiting in your tills (at least a small floor once you own a business), capped.</summary>
        public static int BusinessBoost(SocialState s, int waiting, int day)
        {
            int l = Level(s, FriendID.Marisol);
            if (l < 2 || s.BoostDay == day) return 0;
            double share = l >= 4 ? 0.15 : 0.10;
            int cap = l >= 4 ? 1200 : 600;
            return Math.Min(cap, Math.Max(waiting > 0 ? 50 : 0, (int)Math.Floor(Math.Max(0, waiting) * share)));
        }

        /// <summary>The perks a friend gives, by level (for the Friends app).</summary>
        public static IReadOnlyList<(int level, string text)> Perks(FriendID f)
        {
            switch (f)
            {
                case FriendID.Tavi: return new[] { (1, "5% off repairs"), (3, "12% off repairs"), (5, "20% off repairs") };
                case FriendID.Marisol: return new[] { (2, "Business tip + a 10% boost on what's in your tills, once a day"), (4, "The boost is 15% (up to ¢1,200)") };
                case FriendID.Rook: return new[] { (1, "Race intel before every race"), (3, "+10% on race prizes"), (5, "+25% on race prizes") };
                case FriendID.Benny: return new[] { (1, "A free meal a day at the Tacoluna Truck"), (3, "Diner hangouts are on Benny") };
                default: return new[] { (2, "+5% pay on jobs"), (4, "+10% pay on jobs") };
            }
        }

        /// <summary>Marisol's business tips (one per boost; cycles).</summary>
        public static readonly string[] Tips =
        {
            "Price for the customer you want, not the one you have.",
            "A helper costs wages, but frees your time. Your time has a price too.",
            "Collect often. Cash in the till does nothing; cash in the bank earns.",
            "Marketing is a bet: try it in a quiet week and see if the numbers move.",
            "Know your break-even: costs divided by margin per sale.",
            "Write everything down. The books never forget, even when you do.",
        };

        public static string Tip(SocialState s) => Tips[Math.Abs(s.Hangouts[(int)FriendID.Marisol]) % Tips.Length];
    }

    /// <summary>Round 7 places that aren't round-6 places: the dog shelter and the diner's front.</summary>
    public static class SocialSpots
    {
        static District D => District.PortAurora;

        /// <summary>The walkable tile centre nearest a point (sidewalk or plaza), searching outwards.</summary>
        public static Vec2 Walkable(Vec2 at)
        {
            var d = D;
            var c0 = d.Coord(at);
            for (int ring = 0; ring < 8; ring++)
            {
                Vec2 best = at;
                double bd = double.MaxValue;
                for (int dr = -ring; dr <= ring; dr++)
                    for (int dc = -ring; dc <= ring; dc++)
                    {
                        if (Math.Max(Math.Abs(dr), Math.Abs(dc)) != ring) continue;
                        int r = c0.Row + dr, c = c0.Col + dc;
                        if (r < 0 || c < 0 || r >= d.Rows || c >= d.Cols) continue;
                        var t = new TileCoord(c, r);
                        var k = d.Tile(t);
                        if (k != TileKind.Sidewalk && k != TileKind.Plaza) continue;
                        var centre = d.Center(t);
                        double dd = (centre - at).Length;
                        if (dd < bd) { bd = dd; best = centre; }
                    }
                if (bd < double.MaxValue) return best;
            }
            return at;
        }

        static Vec2? diner;
        /// <summary>The Satellite Diner's front (where diner hangouts happen).</summary>
        public static Vec2 Diner => diner ??= Walkable(Round7Places.DinerDoor);

        static Vec2? shelter;
        /// <summary>The Tidewag Rescue House's door, on the Harbor Avenue sidewalk west of the clothing store.</summary>
        public static Vec2 Shelter => shelter ??= Walkable(LifeSpots.P(49.5, 35.4));
    }
}
