using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 7 phases 25-28 (saved in the schema-5 "round7" block under "social"): friendships, the dog, the challenge
    /// board and a few tallies the challenges and trophies read. The hangout in progress is not saved.
    /// </summary>
    public sealed class SocialState
    {
        public const int FriendCount = 5, KindCount = 5;

        // Friends (`FriendID` order).
        public int[] FriendXp = new int[FriendCount];
        public int[] Hangouts = new int[FriendCount];
        public int[] LastHangoutDay = { int.MinValue, int.MinValue, int.MinValue, int.MinValue, int.MinValue };
        /// <summary>Hangouts by kind (`HangoutKind` order).</summary>
        public int[] KindsDone = new int[KindCount];
        public int Invites;
        /// <summary>Benny's free meal and Marisol's boost: the calendar day each was last used.</summary>
        public int FreeMealDay = int.MinValue, BoostDay = int.MinValue;
        public int FreeMeals;
        /// <summary>The hangout in progress (not saved).</summary>
        public Hangout Active;

        // The dog.
        public bool HasDog;
        public string DogName;
        public DogBreed Breed;
        public DogCoat Coat;
        public int DogBond, DogPats, DogRides;
        public int PatDay = int.MinValue, PatsToday;
        /// <summary>Left at home (it waits by the nearest home's door) instead of following.</summary>
        public bool DogAtHome;
        /// <summary>0 = front passenger seat, 1 = back seat.</summary>
        public int DogSeat;
        public double AdoptedAt;

        // Challenges.
        public ChallengeBoard Board = new ChallengeBoard();

        // Tallies.
        public int RacesWon, StickersPlaced, DecoratedPhotos;

        public SocialState Clone()
        {
            var c = (SocialState)MemberwiseClone();
            c.FriendXp = (int[])FriendXp.Clone();
            c.Hangouts = (int[])Hangouts.Clone();
            c.LastHangoutDay = (int[])LastHangoutDay.Clone();
            c.KindsDone = (int[])KindsDone.Clone();
            c.Active = null;
            c.Board = Board.Clone();
            return c;
        }

        /// <summary>The player's social state (inside the round-7 block).</summary>
        public static SocialState Of(PlayerProgress p)
        {
            var r = p.Round7 ??= new Round7State();
            return r.Social ??= new SocialState();
        }
    }

    // MARK: Round 7 block hooks (Hustle/Round7State.cs)

    public sealed partial class Round7State
    {
        /// <summary>Friends, the dog and the challenge board (Social/SocialState.cs).</summary>
        public SocialState Social = new SocialState();

        partial void CloneExtra(Round7State c) => c.Social = (Social ?? new SocialState()).Clone();
    }

    public static partial class Round7Codec
    {
        static partial void EncodeExtra(Round7State r, Dictionary<string, object> d) => d["social"] = SocialCodec.Encode(r.Social ?? new SocialState());

        static partial void DecodeExtra(Dictionary<string, object> d, Round7State r) => r.Social = SocialCodec.Decode(d.Obj("social")) ?? new SocialState();

        static partial void MigrateExtra(PlayerProgress p) => p.Round7.Social ??= new SocialState();
    }

    /// <summary>The "social" block. Decoding never throws: bad values are dropped, missing ones keep their defaults.</summary>
    public static class SocialCodec
    {
        static double R(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

        static Dictionary<string, object> Slot(ChallengeSlot s) => new Dictionary<string, object>
        {
            ["id"] = s.Def >= 0 && s.Def < Challenges.All.Count ? Challenges.All[s.Def].Id : "", ["base"] = R(s.Base), ["done"] = s.Done,
        };

        static ChallengeSlot SlotFrom(Dictionary<string, object> d, bool weekly)
        {
            if (d == null) return new ChallengeSlot { Def = -1, Done = true };
            int def = Challenges.IndexOf(d.Str("id", ""));
            if (def >= 0 && Challenges.All[def].Weekly != weekly) def = -1;
            double b = d.Double("base");
            if (double.IsNaN(b) || double.IsInfinity(b)) b = 0;
            return new ChallengeSlot { Def = def, Base = b, Done = def < 0 || d.Bool("done", false) };
        }

        public static Dictionary<string, object> Encode(SocialState s)
        {
            var b = s.Board;
            var daily = new List<object>();
            for (int i = 0; i < ChallengeBoard.DailyCount; i++) daily.Add(Slot(b.Daily[i]));
            var lastDay = new List<object>();
            foreach (var x in s.LastHangoutDay) lastDay.Add(x == int.MinValue ? -1 : x);
            return new Dictionary<string, object>
            {
                ["friendXp"] = (int[])s.FriendXp.Clone(), ["hangouts"] = (int[])s.Hangouts.Clone(), ["lastHangoutDay"] = lastDay,
                ["kinds"] = (int[])s.KindsDone.Clone(), ["invites"] = s.Invites,
                ["freeMealDay"] = s.FreeMealDay == int.MinValue ? -1 : s.FreeMealDay, ["boostDay"] = s.BoostDay == int.MinValue ? -1 : s.BoostDay, ["freeMeals"] = s.FreeMeals,
                ["dog"] = s.HasDog ? new Dictionary<string, object>
                {
                    ["name"] = s.DogName ?? "", ["breed"] = (int)s.Breed, ["coat"] = (int)s.Coat, ["bond"] = s.DogBond, ["pats"] = s.DogPats, ["rides"] = s.DogRides,
                    ["patDay"] = s.PatDay == int.MinValue ? -1 : s.PatDay, ["patsToday"] = s.PatsToday, ["atHome"] = s.DogAtHome, ["seat"] = s.DogSeat, ["adoptedAt"] = R(s.AdoptedAt),
                } : null,
                ["board"] = new Dictionary<string, object>
                {
                    ["day"] = b.Day == int.MinValue ? -1 : b.Day, ["week"] = b.Week == int.MinValue ? -1 : b.Week, ["daily"] = daily, ["weekly"] = Slot(b.Weekly),
                    ["streak"] = b.Streak, ["bestStreak"] = b.BestStreak, ["lastStreakDay"] = b.LastStreakDay == int.MinValue ? -1 : b.LastStreakDay,
                    ["restDays"] = b.RestDays, ["dailiesDone"] = b.DailiesDone, ["weekliesDone"] = b.WeekliesDone, ["perfectDays"] = b.PerfectDays,
                    ["paid"] = b.Paid, ["milestones"] = b.MilestonesPaid, ["allThreePaid"] = b.AllThreePaid,
                },
                ["races"] = s.RacesWon, ["stickers"] = s.StickersPlaced, ["decorated"] = s.DecoratedPhotos,
            };
        }

        static void Ints(List<object> list, int[] into, int min = 0)
        {
            if (list == null) return;
            for (int i = 0; i < into.Length && i < list.Count; i++)
                if (list[i] is double v && !double.IsNaN(v)) into[i] = (int)Math.Max(min, Math.Min(int.MaxValue / 2, v));
        }

        static int Day(Dictionary<string, object> d, string key)
        {
            int v = d.Int(key, -1);
            return v < 0 ? int.MinValue : v;
        }

        /// <summary>Null when the block is missing.</summary>
        public static SocialState Decode(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var s = new SocialState();
            Ints(d.Arr("friendXp"), s.FriendXp);
            Ints(d.Arr("hangouts"), s.Hangouts);
            Ints(d.Arr("kinds"), s.KindsDone);
            if (d.Arr("lastHangoutDay") is List<object> ld)
                for (int i = 0; i < s.LastHangoutDay.Length && i < ld.Count; i++)
                    if (ld[i] is double v && v >= 0) s.LastHangoutDay[i] = (int)v;
            s.Invites = Math.Max(0, d.Int("invites"));
            s.FreeMealDay = Day(d, "freeMealDay");
            s.BoostDay = Day(d, "boostDay");
            s.FreeMeals = Math.Max(0, d.Int("freeMeals"));
            if (d.Obj("dog") is Dictionary<string, object> dog)
            {
                var name = Pets.CleanName(dog.Str("name", ""));
                if (name != null)
                {
                    s.HasDog = true;
                    s.DogName = name;
                    s.Breed = (DogBreed)Math.Max(0, Math.Min(Pets.Shapes.Count - 1, dog.Int("breed")));
                    s.Coat = (DogCoat)Math.Max(0, Math.Min(Pets.Coats.Count - 1, dog.Int("coat")));
                    s.DogBond = Math.Max(0, Math.Min(Pets.MaxBond, dog.Int("bond")));
                    s.DogPats = Math.Max(0, dog.Int("pats"));
                    s.DogRides = Math.Max(0, dog.Int("rides"));
                    s.PatDay = Day(dog, "patDay");
                    s.PatsToday = Math.Max(0, Math.Min(Pets.PatsPerDay, dog.Int("patsToday")));
                    s.DogAtHome = dog.Bool("atHome", false);
                    s.DogSeat = dog.Int("seat") == 1 ? 1 : 0;
                    s.AdoptedAt = Math.Max(0, dog.Double("adoptedAt"));
                }
            }
            if (d.Obj("board") is Dictionary<string, object> b)
            {
                var board = s.Board;
                board.Day = Day(b, "day");
                board.Week = Day(b, "week");
                var daily = b.Arr("daily");
                for (int i = 0; i < ChallengeBoard.DailyCount; i++)
                    board.Daily[i] = SlotFrom(daily != null && i < daily.Count ? daily[i] as Dictionary<string, object> : null, false);
                board.Weekly = SlotFrom(b.Obj("weekly"), true);
                // A board that lost its challenges is drawn again on the next refresh.
                if (board.Daily[0].Def < 0 && board.Daily[1].Def < 0 && board.Daily[2].Def < 0) board.Day = int.MinValue;
                if (board.Weekly.Def < 0) board.Week = int.MinValue;
                board.Streak = Math.Max(0, b.Int("streak"));
                board.BestStreak = Math.Max(board.Streak, b.Int("bestStreak"));
                board.LastStreakDay = Day(b, "lastStreakDay");
                board.RestDays = Math.Max(0, Math.Min(Challenges.MaxRestDays, b.Int("restDays", 1)));
                board.DailiesDone = Math.Max(0, b.Int("dailiesDone"));
                board.WeekliesDone = Math.Max(0, b.Int("weekliesDone"));
                board.PerfectDays = Math.Max(0, b.Int("perfectDays"));
                board.Paid = Math.Max(0, b.Int("paid"));
                board.MilestonesPaid = Math.Max(0, b.Int("milestones")) & 0xF;
                board.AllThreePaid = b.Bool("allThreePaid", false);
            }
            s.RacesWon = Math.Max(0, d.Int("races"));
            s.StickersPlaced = Math.Max(0, d.Int("stickers"));
            s.DecoratedPhotos = Math.Max(0, d.Int("decorated"));
            return s;
        }
    }
}
