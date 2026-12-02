using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum StashSpot { Mattress, Freezer, Vent, Floorboard, CookieJar, Toolbox, Couch, Boot }

    public readonly struct StashDef
    {
        public readonly string Id;
        public readonly AnchorKind Place;
        public readonly int AnchorIndex;
        public readonly StashSpot Spot;
        public readonly int Amount;

        public StashDef(string id, AnchorKind place, int index, StashSpot spot, int amount) { Id = id; Place = place; AnchorIndex = index; Spot = spot; Amount = amount; }
    }

    /// <summary>
    /// Phase 24: cash stashes in ordinary houses, mansions, abandoned warehouses, stash houses and cabins - under the
    /// mattress, in the freezer, behind a vent... Each building has two or three spots (fixed per save); amounts scale
    /// with the property; an emptied spot fills again after <see cref="RespawnSeconds"/> of play. Spots glow faintly
    /// only when the player is close AND looking at them (<see cref="Glow"/>).
    /// </summary>
    public static class Stashes
    {
        public const double RespawnSeconds = 45 * 60;
        /// <summary>Metres within which a spot can glow and be searched.</summary>
        public const double SeeMetres = 2.6;
        /// <summary>Half-angle (degrees) of "looking at it".</summary>
        public const double LookDegrees = 38;
        public const double SearchMetres = 1.4;

        public static readonly AnchorKind[] Places = { AnchorKind.House, AnchorKind.Mansion, AnchorKind.Warehouse, AnchorKind.StashHouse, AnchorKind.MountainCabin };

        public static string Name(StashSpot s) => s switch
        {
            StashSpot.Mattress => "under the mattress",
            StashSpot.Freezer => "in the freezer",
            StashSpot.Vent => "behind the vent cover",
            StashSpot.Floorboard => "under a loose floorboard",
            StashSpot.CookieJar => "in the cookie jar",
            StashSpot.Toolbox => "in the toolbox",
            StashSpot.Couch => "inside the couch cushions",
            _ => "in an old boot",
        };

        /// <summary>The verb on the prompt.</summary>
        public static string Verb(StashSpot s) => s switch
        {
            StashSpot.Mattress => "LIFT THE MATTRESS",
            StashSpot.Freezer => "CHECK THE FREEZER",
            StashSpot.Vent => "PRY THE VENT",
            StashSpot.Floorboard => "LIFT THE FLOORBOARD",
            StashSpot.CookieJar => "OPEN THE JAR",
            StashSpot.Toolbox => "OPEN THE TOOLBOX",
            StashSpot.Couch => "SEARCH THE COUCH",
            _ => "CHECK THE BOOT",
        };

        /// <summary>Which spots each kind of building can have (the room builder places them).</summary>
        public static StashSpot[] SpotsFor(AnchorKind place) => place switch
        {
            AnchorKind.House => new[] { StashSpot.Mattress, StashSpot.CookieJar, StashSpot.Floorboard, StashSpot.Couch },
            AnchorKind.Mansion => new[] { StashSpot.Mattress, StashSpot.Vent, StashSpot.Floorboard, StashSpot.Freezer },
            AnchorKind.Warehouse => new[] { StashSpot.Vent, StashSpot.Toolbox, StashSpot.Boot, StashSpot.Floorboard },
            AnchorKind.StashHouse => new[] { StashSpot.Freezer, StashSpot.Vent, StashSpot.Couch, StashSpot.Mattress },
            _ => new[] { StashSpot.Floorboard, StashSpot.Boot, StashSpot.CookieJar, StashSpot.Mattress },
        };

        static (int lo, int hi) Range(AnchorKind place) => place switch
        {
            AnchorKind.House => (150, 900),
            AnchorKind.Mansion => (1_500, 6_000),
            AnchorKind.Warehouse => (80, 600),
            AnchorKind.StashHouse => (600, 2_500),
            _ => (200, 1_200),
        };

        public static string IdOf(AnchorKind place, int index, StashSpot spot) => "stash." + place.ToString().ToLowerInvariant() + "." + index + "." + spot.ToString().ToLowerInvariant();

        /// <summary>The stash spots in a building (2 or 3, fixed for this save). The amount depends on how many times
        /// that spot has been emptied, so a refill isn't the same sum.</summary>
        public static List<StashDef> In(LootState s, AnchorKind place, int index, List<StashDef> into = null)
        {
            into ??= new List<StashDef>();
            into.Clear();
            var spots = SpotsFor(place);
            var rng = new SplitMix64(Safes.Mix(s.Seed, "stashes." + place + "." + index, 0));
            int count = 2 + (int)(rng.Next() % 2);
            int skip = (int)(rng.Next() % (ulong)spots.Length);
            var (lo, hi) = Range(place);
            for (int i = 0; i < spots.Length && into.Count < count; i++)
            {
                if (i == skip && spots.Length - 1 >= count) continue;
                var spot = spots[i];
                var id = IdOf(place, index, spot);
                int refills = s.StashTaken.TryGetValue(id, out double at) ? (int)(at / RespawnSeconds) + 1 : 0;
                var r = new SplitMix64(Safes.Mix(s.Seed, id, refills));
                int amount = (lo + (int)(r.Next() % (ulong)(hi - lo + 1))) / 10 * 10;
                into.Add(new StashDef(id, place, index, spot, amount));
            }
            return into;
        }

        public static bool Available(LootState s, StashDef d, double now) =>
            !s.StashTaken.TryGetValue(d.Id, out double at) || now - at >= RespawnSeconds;

        /// <summary>Empties a stash into a carried cash bag. Returns the cash, or 0 if it was already empty.</summary>
        public static int Take(LootState s, StashDef d, double now)
        {
            if (!Available(s, d, now)) return 0;
            s.StashTaken[d.Id] = now;
            s.StashesFound++;
            s.Carried.Add(new LootItem(LootKind.CashBag, d.Id + "." + (long)now, "Cash " + Name(d.Spot), d.Amount));
            return d.Amount;
        }

        /// <summary>How brightly a spot glows (0...1): only inside <see cref="SeeMetres"/> and within
        /// <see cref="LookDegrees"/> of where the player is looking; brighter closer and more square-on.</summary>
        public static double Glow(double distanceMetres, double lookCos)
        {
            if (distanceMetres >= SeeMetres || distanceMetres < 0) return 0;
            double edge = Math.Cos(LookDegrees * Math.PI / 180);
            if (lookCos <= edge) return 0;
            double near = 1 - distanceMetres / SeeMetres;
            double aim = (lookCos - edge) / (1 - edge);
            aim = aim * aim * (3 - 2 * aim);
            return Math.Min(1, near * 1.4) * aim * 0.6;   // faint: never more than 60%
        }
    }
}
