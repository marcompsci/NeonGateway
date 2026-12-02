using System;
using System.Collections.Generic;
using System.Text;

namespace NeonCore
{
    public enum SafeCodeKind { Digits4, Digits5, Digits6, Word }

    /// <summary>How a safe's code is written down somewhere in the same room.</summary>
    public enum ClueKind
    {
        /// <summary>A folded note in a desk drawer.</summary>
        Note,
        /// <summary>A wall calendar with days circled in red: the circled dates, in order, are the code.</summary>
        Calendar,
        /// <summary>A framed photo with numbers pencilled on the back.</summary>
        PhotoBack,
        /// <summary>A sticky note stuck under the desk lamp's base.</summary>
        StickyNote,
        /// <summary>A word painted small in the corner of a painting (letter-dial safes).</summary>
        Painting,
        /// <summary>One book pulled forward on the shelf: its spine is the word (letter-dial safes).</summary>
        BookSpine,
    }

    /// <summary>What is in a safe when it's opened.</summary>
    public sealed class SafeContents
    {
        public int Cash;
        public readonly List<LootItem> Items = new List<LootItem>();
        /// <summary>A rare weapon (handed to the combat side's hook when it's there).</summary>
        public bool Weapon;
        /// <summary>The keys to the car in this building's garage or drive (no theft heat when it's taken).</summary>
        public bool CarKeys;
        /// <summary>A watch (a watch mission's vault): its catalogue id.</summary>
        public string WatchId;
    }

    /// <summary>One safe: where it is, its code for this round, the clue that gives the code away, and what's inside.</summary>
    public sealed class SafeDef
    {
        public string Id;
        public AnchorKind Place;
        public int AnchorIndex;
        public int Round;
        public SafeCodeKind CodeKind;
        /// <summary>Digits ("4719") or an upper-case word ("EMBER").</summary>
        public string Code;
        public ClueKind Clue;
        /// <summary>Where the clue sits in the room: "desk", "lamp", "wall", "mantel", "painting", "shelf".</summary>
        public string ClueSpot;
        /// <summary>Short heading for the close-up ("Wall calendar", "Back of a photo"...).</summary>
        public string ClueTitle;
        /// <summary>What's written (for the calendar: the month name then the circled days).</summary>
        public string[] ClueLines;
        /// <summary>Calendar clues: the circled days, in order (empty otherwise).</summary>
        public int[] Circled = Array.Empty<int>();
        public SafeContents Contents;

        public int Length => Code.Length;
        public bool IsWord => CodeKind == SafeCodeKind.Word;
        /// <summary>The key a read clue is remembered by (one per round).</summary>
        public string ClueKey => Id + "/" + Round;
    }

    public enum SafeTry { Opened, Wrong, Alarm, AlreadyOpen, Invalid }

    /// <summary>
    /// Phase 23: safes in mansions, houses, warehouses, stash houses and mountain cabins. Each code is drawn from the
    /// save's seed, the safe's id and how many times it has been emptied, so it is the same every time you look (and
    /// different in another save slot). The clue that gives it away is in the same room. Three wrong tries trip the
    /// alarm (the police come after <see cref="AlarmDelay"/> seconds); the counter starts again after that.
    /// </summary>
    public static class Safes
    {
        public const int TriesBeforeAlarm = 3;
        /// <summary>Seconds from the alarm to the police arriving at the building.</summary>
        public const double AlarmDelay = 25;
        /// <summary>Heat the alarm brings (three stars).</summary>
        public const double AlarmHeat = 52;
        /// <summary>Play seconds before an emptied safe is restocked (with a new code).</summary>
        public const double RefillSeconds = 2 * 3600;

        /// <summary>Building kinds that have a safe.</summary>
        public static readonly AnchorKind[] Places = { AnchorKind.Mansion, AnchorKind.House, AnchorKind.Warehouse, AnchorKind.StashHouse, AnchorKind.MountainCabin };

        /// <summary>Invented words for letter-dial safes (5 or 6 letters).</summary>
        public static readonly string[] Words =
        {
            "TIDES", "EMBER", "CORAL", "GULLS", "AURORA", "CINDER", "SOLARA", "MARLIN", "BEACON", "PALOMA",
            "RIVET", "ORCHID", "HARBOR", "VESPER", "BRISA", "COMET", "AMBER", "QUARTZ", "ZEPHYR", "MOSAIC",
        };

        static readonly string[] Months = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
        static readonly string[] Places5 = { "Sundial Pier", "Gull Point", "Ember Hill", "Paloma Hills", "the Grizzly Mountains", "Lantern Heights", "Brisa Boulevard", "the old marina" };
        static readonly string[] Signers = { "R.", "M.", "D.", "Lou", "Big T", "June", "Pop", "K." };
        static readonly string[] Painters = { "I. Varga", "Odalys Prieto", "T. Mbeki-Rhys", "Noor Hallett", "Ansel Quist", "Wren Okafor" };

        public static string IdOf(AnchorKind place, int index) => "safe." + place.ToString().ToLowerInvariant() + "." + index;

        public static ulong Mix(ulong seed, string id, int round)
        {
            unchecked
            {
                ulong h = 1469598103934665603UL;
                foreach (char c in id) { h ^= c; h *= 1099511628211UL; }
                var r = new SplitMix64(seed ^ h ^ ((ulong)(uint)round * 0x9E3779B97F4A7C15UL));
                return r.Next();
            }
        }

        static int R(ref SplitMix64 rng, int n) => (int)(rng.Next() % (ulong)Math.Max(1, n));

        /// <summary>The code kind for a building (every kind appears across the city).</summary>
        public static SafeCodeKind KindFor(AnchorKind place, int index) => place switch
        {
            AnchorKind.House => SafeCodeKind.Digits4,
            AnchorKind.StashHouse => index % 2 == 0 ? SafeCodeKind.Digits4 : SafeCodeKind.Digits5,
            AnchorKind.Warehouse => SafeCodeKind.Digits5,
            AnchorKind.MountainCabin => SafeCodeKind.Word,
            AnchorKind.Mansion => index % 2 == 0 ? SafeCodeKind.Digits6 : SafeCodeKind.Word,
            _ => SafeCodeKind.Digits4,
        };

        public static int Round(LootState s, string id) => s.SafeRound.TryGetValue(id, out int r) ? r : 0;

        /// <summary>The safe in building `index` of `place` as it is now.</summary>
        public static SafeDef For(LootState s, AnchorKind place, int index) =>
            Make(s.Seed, IdOf(place, index), place, index, Round(s, IdOf(place, index)), KindFor(place, index));

        /// <summary>A safe drawn from a seed (pure: same inputs, same safe).</summary>
        public static SafeDef Make(ulong seed, string id, AnchorKind place, int index, int round, SafeCodeKind kind, string watchId = null)
        {
            var rng = new SplitMix64(Mix(seed, id, round));
            var safe = new SafeDef { Id = id, Place = place, AnchorIndex = index, Round = round, CodeKind = kind };
            if (kind == SafeCodeKind.Word)
            {
                safe.Code = Words[R(ref rng, Words.Length)];
                safe.Clue = R(ref rng, 2) == 0 ? ClueKind.Painting : ClueKind.BookSpine;
            }
            else
            {
                int len = kind == SafeCodeKind.Digits4 ? 4 : kind == SafeCodeKind.Digits5 ? 5 : 6;
                // Which way it's written down (a calendar needs the code to be made of dates, so it is built from them).
                ClueKind[] options = len == 4 ? new[] { ClueKind.Note, ClueKind.StickyNote, ClueKind.PhotoBack, ClueKind.Calendar }
                                   : len == 5 ? new[] { ClueKind.Note, ClueKind.PhotoBack, ClueKind.Calendar, ClueKind.StickyNote }
                                   : new[] { ClueKind.Calendar, ClueKind.PhotoBack, ClueKind.Note };
                safe.Clue = options[R(ref rng, options.Length)];
                if (safe.Clue == ClueKind.Calendar)
                {
                    safe.Circled = CalendarDays(ref rng, len);
                    var sb = new StringBuilder();
                    foreach (var d in safe.Circled) sb.Append(d);
                    safe.Code = sb.ToString();
                }
                else
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < len; i++) sb.Append((char)('0' + R(ref rng, 10)));
                    safe.Code = sb.ToString();
                }
            }
            WriteClue(safe, ref rng);
            safe.Contents = Fill(place, ref rng, id, round, watchId);
            return safe;
        }

        /// <summary>Circled dates whose digits, read in calendar order, make a code of `len` digits.</summary>
        static int[] CalendarDays(ref SplitMix64 rng, int len)
        {
            // 4 → two dates 10..28; 5 → one date 1..9 then two dates 10..28; 6 → three dates 10..28. Ascending, distinct.
            var days = new List<int>();
            if (len == 5) days.Add(1 + R(ref rng, 9));
            int twoDigit = len == 5 ? 2 : len / 2;
            var picked = new SortedSet<int>();
            while (picked.Count < twoDigit) picked.Add(10 + R(ref rng, 19));
            days.AddRange(picked);
            return days.ToArray();
        }

        static string Spaced(string code)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < code.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(code[i]); }
            return sb.ToString();
        }

        static void WriteClue(SafeDef s, ref SplitMix64 rng)
        {
            string who = Signers[R(ref rng, Signers.Length)];
            switch (s.Clue)
            {
                case ClueKind.Note:
                    s.ClueSpot = "desk";
                    s.ClueTitle = "A folded note in the desk drawer";
                    s.ClueLines = s.IsWord
                        ? new[] { "Changed the dial again.", $"It's the word: {s.Code}", "Burn this.  -" + who }
                        : new[] { "New combination for the safe -", Spaced(s.Code), "Don't write it anywhere else.  -" + who };
                    break;
                case ClueKind.StickyNote:
                    s.ClueSpot = "lamp";
                    s.ClueTitle = "A sticky note under the desk lamp";
                    s.ClueLines = new[] { s.Code, "(the box)" };
                    break;
                case ClueKind.PhotoBack:
                    s.ClueSpot = "mantel";
                    s.ClueTitle = "Pencil on the back of a framed photo";
                    s.ClueLines = new[] { Places5[R(ref rng, Places5.Length)] + ", one summer", Spaced(s.Code) };
                    break;
                case ClueKind.Calendar:
                {
                    s.ClueSpot = "wall";
                    s.ClueTitle = "A wall calendar with days circled in red";
                    string month = Months[R(ref rng, Months.Length)];
                    var lines = new List<string> { month };
                    foreach (var d in s.Circled) lines.Add(d.ToString());
                    lines.Add("(circled in red, in order)");
                    s.ClueLines = lines.ToArray();
                    break;
                }
                case ClueKind.Painting:
                    s.ClueSpot = "painting";
                    s.ClueTitle = "A painting of the bay: a word in the corner";
                    s.ClueLines = new[] { s.Code, Painters[R(ref rng, Painters.Length)] };
                    break;
                default:
                    s.ClueSpot = "shelf";
                    s.ClueTitle = "One book pulled forward on the shelf";
                    s.ClueLines = new[] { s.Code, "a novel by " + Painters[R(ref rng, Painters.Length)] };
                    break;
            }
        }

        /// <summary>What's inside, scaled to the building.</summary>
        static SafeContents Fill(AnchorKind place, ref SplitMix64 rng, string id, int round, string watchId)
        {
            var c = new SafeContents { WatchId = watchId };
            int Between(ref SplitMix64 r, int lo, int hi) => lo + R(ref r, hi - lo + 1);
            string Tag(string what) => id + "." + round + "." + what;
            switch (place)
            {
                case AnchorKind.House:
                    c.Cash = Between(ref rng, 8, 30) * 100;
                    if (R(ref rng, 3) == 0) c.Items.Add(Jewels.Make(ref rng, Tag("j"), 1));
                    break;
                case AnchorKind.StashHouse:
                    c.Cash = Between(ref rng, 30, 90) * 100;
                    c.Items.Add(new LootItem(LootKind.Package, Tag("pkg"), "Sealed package (product)", Between(ref rng, 15, 40) * 100));
                    break;
                case AnchorKind.Warehouse:
                    c.Cash = Between(ref rng, 20, 60) * 100;
                    if (R(ref rng, 2) == 0) c.Items.Add(Jewels.MakeArt(ref rng, Tag("a"), 1));
                    break;
                case AnchorKind.MountainCabin:
                    c.Cash = Between(ref rng, 15, 50) * 100;
                    c.Weapon = R(ref rng, 2) == 0;
                    break;
                case AnchorKind.Mansion:
                    c.Cash = Between(ref rng, 80, 250) * 100;
                    c.Items.Add(Jewels.Make(ref rng, Tag("j"), 3));
                    if (R(ref rng, 2) == 0) c.Items.Add(Jewels.MakeArt(ref rng, Tag("a"), 3));
                    c.CarKeys = true;
                    break;
                default:
                    c.Cash = Between(ref rng, 5, 20) * 100;
                    break;
            }
            return c;
        }

        // MARK: Trying a code

        /// <summary>Digits only, or letters only (upper case), at the safe's length; else null.</summary>
        public static string Normalise(SafeDef safe, string entry)
        {
            if (entry == null) return null;
            var sb = new StringBuilder(safe.Length);
            foreach (char ch in entry)
            {
                if (safe.IsWord && char.IsLetter(ch)) sb.Append(char.ToUpperInvariant(ch));
                else if (!safe.IsWord && ch >= '0' && ch <= '9') sb.Append(ch);
            }
            return sb.Length == safe.Length ? sb.ToString() : null;
        }

        public static bool IsOpen(LootState s, SafeDef safe, double now) =>
            s.SafeOpenedAt.TryGetValue(safe.Id, out double at) && at >= 0 && now - at < RefillSeconds;

        /// <summary>A refilled safe moves to its next round (new code). Call when the building is entered.</summary>
        public static bool Restock(LootState s, string id, double now)
        {
            if (!s.SafeOpenedAt.TryGetValue(id, out double at) || at < 0 || now - at < RefillSeconds) return false;
            s.SafeOpenedAt.Remove(id);
            s.SafeRound[id] = Round(s, id) + 1;
            s.SafeTries.Remove(id);
            return true;
        }

        public static int Tries(LootState s, SafeDef safe) => s.SafeTries.TryGetValue(safe.Id, out int n) ? n : 0;

        /// <summary>Tries `entry` on the safe. Opened: the safe is marked empty (the caller hands out the contents with
        /// <see cref="Loot"/>). Wrong: one try used. Alarm: the third wrong try (the counter restarts).</summary>
        public static SafeTry Try(LootState s, SafeDef safe, string entry, double now)
        {
            if (IsOpen(s, safe, now)) return SafeTry.AlreadyOpen;
            var code = Normalise(safe, entry);
            if (code == null) return SafeTry.Invalid;
            if (code == safe.Code)
            {
                s.SafeOpenedAt[safe.Id] = now;
                s.SafeTries.Remove(safe.Id);
                s.SafesCracked++;
                return SafeTry.Opened;
            }
            int n = Tries(s, safe) + 1;
            if (n >= TriesBeforeAlarm)
            {
                s.SafeTries.Remove(safe.Id);
                s.AlarmsTripped++;
                return SafeTry.Alarm;
            }
            s.SafeTries[safe.Id] = n;
            return SafeTry.Wrong;
        }

        /// <summary>Puts an opened safe's contents in the player's hands (carried: cash goes in a bag). Returns the cash.</summary>
        public static int Loot(LootState s, SafeDef safe)
        {
            var c = safe.Contents;
            if (c.Cash > 0) s.Carried.Add(new LootItem(LootKind.CashBag, safe.Id + "." + safe.Round + ".cash", "Cash from a safe", c.Cash));
            foreach (var it in c.Items) s.Carried.Add(it);
            if (c.WatchId != null && Watches.Find(c.WatchId) is WatchDef w && !s.WatchesFound.Contains(w.Id))
            {
                s.WatchesFound.Add(w.Id);
                s.Carried.Add(w.Item);
            }
            return c.Cash;
        }
    }

    /// <summary>Lesser loot: jewellery and art (all invented pieces and painters).</summary>
    public static class Jewels
    {
        static readonly string[] Pieces = { "Sapphire tide pendant", "Pearl drop earrings", "Rose-gold cuff", "Emerald cocktail ring", "Diamond tennis bracelet", "Opal brooch", "Black-pearl choker", "Platinum signet ring" };
        static readonly string[] Works = { "\"Fog over the Narrows\" (oil)", "\"Neon Rain No. 4\" (print)", "\"Gulls at Dawn\" (watercolour)", "\"Paloma Orchard\" (oil)", "\"Night Shift\" (charcoal)", "\"Ember Hill in July\" (oil)", "\"Harbor Lights\" (photograph)" };

        public static LootItem Make(ref SplitMix64 rng, string id, int tier)
        {
            string name = Pieces[(int)(rng.Next() % (ulong)Pieces.Length)];
            int value = (int)(2_000 + rng.Next() % 4_000UL) * tier;
            return new LootItem(LootKind.Jewellery, id, name, value / 100 * 100);
        }

        public static LootItem MakeArt(ref SplitMix64 rng, string id, int tier)
        {
            string name = Works[(int)(rng.Next() % (ulong)Works.Length)];
            int value = (int)(5_000 + rng.Next() % 9_000UL) * tier;
            return new LootItem(LootKind.Art, id, name, value / 100 * 100);
        }
    }
}
