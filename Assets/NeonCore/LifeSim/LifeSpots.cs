using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Where round 6's places are in Port Aurora (sim points). Each is on open ground the player can walk to.</summary>
    public static class LifeSpots
    {
        static District D => District.PortAurora;

        /// <summary>A point in continuous tile coordinates (column, row from the north edge): `P(c + 0.5, r + 0.5)` is a tile's centre.</summary>
        public static Vec2 P(double col, double row) => new Vec2(col * D.TileSize, (D.Rows - row) * D.TileSize);

        /// <summary>How close to stand (on foot) to use a place.</summary>
        public const double UseRadius = 64;

        /// <summary>Loom &amp; Lantern's door on Harbor Avenue (Aurora Center).</summary>
        public static Vec2 ClothingDoor => P(54.5, 35.4);
        /// <summary>Gull Point Clippers' door, a block east.</summary>
        public static Vec2 BarberDoor => P(62.5, 35.4);
        /// <summary>The beachside outdoor gym on Sundial Beach (pull-up bars, a box, a bench).</summary>
        public static Vec2 Gym => P(105.5, 53.5);
        /// <summary>The Ember Hill rec park half-court: the hoop at the north end, the free-throw line and a wing three.</summary>
        public static Vec2 Hoop => P(63.0, 4.3);
        public static Vec2 FreeThrowSpot => P(63.0, 4.75);
        public static Vec2 ThreeSpot => P(63.5, 4.8);
        public static Vec2 Court => P(63.0, 4.8);
        /// <summary>The end of Sundial Pier, looking out to sea (east), and the bait shop where the pier starts.</summary>
        public static Vec2 FishingSpot => P(118.3, 38.0);
        public static Vec2 BaitShop => P(102.6, 37.3);
        /// <summary>The night car meet: the Ironside waterfront lot, five bays facing the bay.</summary>
        public static Vec2 MeetLot => P(54.5, 59.4);
        public static readonly IReadOnlyList<Vec2> MeetBays = new[] { P(50.5, 59.4), P(52.5, 59.4), P(54.5, 59.4), P(56.5, 59.4), P(58.5, 59.4) };
        public const double MeetBayRadius = 90;
        /// <summary>The meet is on from this hour to `MeetEnds` (the night).</summary>
        public const float MeetStarts = 20f, MeetEnds = 4f;

        public static bool MeetHours(float hour) => hour >= MeetStarts || hour < MeetEnds;

        /// <summary>Where street-event deliveries and lost tourists get dropped: well-known places.</summary>
        public static readonly IReadOnlyList<(string name, Vec2 at)> DropPoints = new[]
        {
            ("the Satellite Diner", Zone(ZoneID.SatelliteDiner)), ("the Driftwood Motel", Zone(ZoneID.DriftwoodMotel)),
            ("Casa Paloma", Zone(ZoneID.PalomaCourt)), ("the Ember Hill steps", Zone(ZoneID.EmberSteps)),
            ("the fish market", Zone(ZoneID.WharfMarket)), ("the boardwalk", Zone(ZoneID.Boardwalk)),
            ("the Gull Point lookout", Zone(ZoneID.GullLookout)), ("Lantern Heights Park", Zone(ZoneID.HeightsPark)),
            ("Aurora Plaza", Zone(ZoneID.AuroraPlaza)),
        };

        static Vec2 Zone(ZoneID id) => D.Zones[id].Rect.Center;

        /// <summary>All the fixed places (for tests and the map).</summary>
        public static IEnumerable<(string name, Vec2 at)> All()
        {
            yield return (Wardrobe.StoreName, ClothingDoor);
            yield return (Barber.ShopName, BarberDoor);
            yield return ("Beach gym", Gym);
            yield return ("Half-court", Court);
            yield return ("Free-throw line", FreeThrowSpot);
            yield return ("Three-point spot", ThreeSpot);
            yield return ("Pier end", FishingSpot);
            yield return (Fishing.ShopName, BaitShop);
            for (int i = 0; i < MeetBays.Count; i++) yield return ($"Meet bay {i + 1}", MeetBays[i]);
            foreach (var v in Food.Vendors) yield return (v.Name, v.At);
        }

        public static bool Near(Vec2 a, Vec2 b, double radius = UseRadius) => (a - b).Length <= radius;
    }
}

namespace NeonCore
{
    /// <summary>Uniform doubles from the shared generator (round 6 helpers).</summary>
    public static class LifeRandom
    {
        /// <summary>[0, 1).</summary>
        public static double Unit(ref SplitMix64 rng) => (rng.Next() >> 11) * (1.0 / 9007199254740992.0);

        public static int Below(ref SplitMix64 rng, int n) => n <= 0 ? 0 : (int)(rng.Next() % (ulong)n);
    }
}
