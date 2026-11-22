using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>One of the 30 neon tags: an original glowing mural on a wall-mounted board.</summary>
    public readonly struct NeonTag
    {
        public readonly string Id, Name;
        /// <summary>The board's face (sim points, on the walkable side of the wall) and the way it faces (sim heading).</summary>
        public readonly Vec2 At;
        public readonly double Facing;
        /// <summary>Artwork: motif 0-5 (gull, wave, wheel, lantern, moon, bolt) and palette 0-4.</summary>
        public readonly int Motif, Palette;

        public NeonTag(string id, string name, Vec2 at, double facing, int motif, int palette)
        {
            Id = id; Name = name; At = at; Facing = facing; Motif = motif; Palette = palette;
        }
    }

    /// <summary>
    /// Round 8 (phase 23): 30 hidden neon tags - original murals that glow at night - on walls in every part of town.
    /// Walking or driving up to one (within `CollectRadius`) collects it. Every ten pays a reward and reveals more on the
    /// map: after 10 the phone shows how many are left in each neighbourhood, after 20 where the rest are.
    /// </summary>
    public static class NeonTags
    {
        public const double M = CityWeather.PointsPerMetre;
        public const double CollectRadius = 6 * M;
        public const int RewardEvery = 10;
        public static readonly int[] Rewards = { 750, 1_500, 3_000 };
        public static readonly string[] MotifNames = { "gull", "wave", "wheel", "lantern", "moon", "bolt" };
        public static readonly string[] PaletteNames = { "magenta", "teal", "gold", "violet", "tangerine" };

        /// <summary>A board against the wall on side `face` of tile (col,row): 'N' faces north (the wall is to the south) etc.</summary>
        static NeonTag Tag(int n, string name, int col, int row, char face, int motif, int palette)
        {
            const double inset = 0.035;   // 0.35 m off the wall
            double c = col + 0.5, r = row + 0.5, h;
            switch (face)
            {
                case 'S': r = row + inset; h = EventPlaces.South; break;
                case 'N': r = row + 1 - inset; h = EventPlaces.North; break;
                case 'E': c = col + inset; h = EventPlaces.East; break;
                default: c = col + 1 - inset; h = EventPlaces.West; break;
            }
            return new NeonTag("tag" + n.ToString("00"), name, EventPlaces.T(c, r), h, motif, palette);
        }

        public static readonly NeonTag[] All =
        {
            // Lantern Heights
            Tag(1, "Edge of the Map", 1, 3, 'E', 2, 1),
            Tag(2, "Crest Road Gull", 31, 3, 'N', 0, 0),
            Tag(3, "Hillside Moonrise", 5, 8, 'S', 4, 3),
            Tag(4, "Lantern Walk", 38, 11, 'N', 3, 2),
            // Ember Hill
            Tag(5, "Ember Bolt", 52, 22, 'W', 5, 4),
            Tag(6, "Noodle Steam Wave", 60, 21, 'W', 1, 1),
            Tag(7, "Cinder Wheel", 52, 4, 'W', 2, 4),
            Tag(8, "Two Gulls Talking", 44, 7, 'W', 0, 3),
            // Paloma Hills
            Tag(9, "Paloma Lantern", 78, 3, 'N', 3, 0),
            Tag(10, "Calle Alba Moon", 70, 27, 'N', 4, 1),
            Tag(11, "Terrace Tide", 87, 8, 'S', 1, 2),
            Tag(12, "Ridge Road Bolt", 89, 28, 'E', 5, 0),
            // Aurora Center
            Tag(13, "Glass Tower Gull", 57, 34, 'E', 0, 1),
            Tag(14, "Underpass Wave", 38, 43, 'S', 1, 3),
            Tag(15, "Plaza Wheel", 41, 28, 'E', 2, 2),
            Tag(16, "Night Market Lantern", 49, 39, 'E', 3, 4),
            // Brisa Boulevard
            Tag(17, "Boulevard Moon", 92, 42, 'W', 4, 0),
            Tag(18, "Overpass Bolt", 76, 42, 'N', 5, 2),
            Tag(19, "Brisa Wave", 86, 34, 'S', 1, 4),
            // Harborline Expressway
            Tag(20, "Fast Lane Gull", 41, 49, 'W', 0, 2),
            // Ironside Terminal
            Tag(21, "Container Moon", 36, 55, 'W', 4, 2),
            Tag(22, "Crane Wheel", 59, 55, 'E', 2, 0),
            Tag(23, "Stacked Lanterns", 53, 58, 'E', 3, 1),
            // Brightwater Wharf
            Tag(24, "Fish Market Gull", 87, 57, 'S', 0, 4),
            Tag(25, "Wharf Wave", 84, 50, 'S', 1, 0),
            Tag(26, "Tow Yard Bolt", 74, 50, 'S', 5, 3),
            // Sundial Beach
            Tag(27, "Boardwalk Wheel", 102, 45, 'E', 2, 3),
            Tag(28, "Lifeguard Lantern", 100, 29, 'W', 3, 3),
            // Gull Point
            Tag(29, "Overlook Moon", 109, 13, 'W', 4, 4),
            Tag(30, "Lighthouse Bolt", 100, 19, 'W', 5, 1),
        };

        public static int Count => All.Length;

        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Id == id) return i;
            return -1;
        }

        public static bool Found(EventsState s, int i) => i >= 0 && i < All.Length && s.Tags.Contains(All[i].Id);

        /// <summary>The nearest tag not yet found within `radius`, else -1. Allocation-free.</summary>
        public static int Near(EventsState s, Vec2 at, double radius = CollectRadius)
        {
            int best = -1;
            double bd = radius;
            for (int i = 0; i < All.Length; i++)
            {
                double d = (All[i].At - at).Length;
                if (d < bd && !s.Tags.Contains(All[i].Id)) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>Collects tag `i`. Returns the reward paid (each tenth tag pays), or -1 when it was already found.</summary>
        public static int Collect(PlayerProgress p, int i, double now)
        {
            var s = Round8State.Of(p);
            if (i < 0 || i >= All.Length || s.Tags.Contains(All[i].Id)) return -1;
            s.Tags.Add(All[i].Id);
            int paid = 0;
            while (s.TagRewards < Rewards.Length && s.Tags.Count >= (s.TagRewards + 1) * RewardEvery)
            {
                int r = Rewards[s.TagRewards];
                s.TagRewards++;
                paid += r;
                p.Earn(r, LedgerCategory.Prizes, $"Neon tags: {s.TagRewards * RewardEvery} found", now);
            }
            return paid;
        }

        /// <summary>The map shows a tag: found, or every remaining tag once 20 are found.</summary>
        public static bool OnMap(EventsState s, int i) => Found(s, i) || s.TagRewards >= 2;

        /// <summary>After 10 are found: how many are left in a neighbourhood (else -1, not revealed yet).</summary>
        public static int LeftIn(EventsState s, District d, string area)
        {
            if (s.TagRewards < 1) return -1;
            int n = 0;
            for (int i = 0; i < All.Length; i++) if (!Found(s, i) && d.NeighborhoodName(All[i].At) == area) n++;
            return n;
        }
    }

    /// <summary>
    /// Round 8 (phase 23): the landmark photo hunt. Snap each of the ten Port Aurora landmarks in photo mode: a photo
    /// counts when the camera is near enough and looking at the landmark (it's in the middle of the frame). Each pays a
    /// little; all ten pay a bonus.
    /// </summary>
    public static class PhotoHunt
    {
        public readonly struct Target
        {
            public readonly string Id, Name;
            public readonly Vec2 At;
            /// <summary>Height of what to frame (metres) and the farthest a photo of it counts from.</summary>
            public readonly double Height, MaxDistance;

            public Target(string id, string name, Vec2 at, double height, double maxDistance)
            {
                Id = id; Name = name; At = at; Height = height; MaxDistance = maxDistance;
            }
        }

        public const double MinDistance = 5, MaxAngle = 20;
        public const int PhotoReward = 120, AllBonus = 1_500;
        const double M = CityWeather.PointsPerMetre;

        static double HeightOf(string id)
        {
            switch (id)
            {
                case "wheel": return 16;
                case "cranes": return 22;
                case "plaza": return 6;
                case "lookout": return 4;
                case "pier": case "skatePlaza": return 1.5;
                default: return 3;
            }
        }

        static Target[] all;

        /// <summary>The ten landmarks (Discovery's), with what to frame.</summary>
        public static IReadOnlyList<Target> All
        {
            get
            {
                if (all != null) return all;
                var l = Discovery.Landmarks;
                var a = new Target[l.Count];
                for (int i = 0; i < l.Count; i++)
                    a[i] = new Target(l[i].Id, l[i].Name, l[i].Position, HeightOf(l[i].Id), Math.Max(60, l[i].Radius / M * 3));
                return all = a;
            }
        }

        public static int Count => All.Count;

        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].Id == id) return i;
            return -1;
        }

        /// <summary>The landmark a photo shows (camera position and forward in world metres, y up), or -1. The closest
        /// match to the middle of the frame wins.</summary>
        public static int Verify(double x, double y, double z, double fx, double fy, double fz, double fovDegrees = 55)
        {
            double fl = Math.Sqrt(fx * fx + fy * fy + fz * fz);
            if (fl < 1e-6) return -1;
            fx /= fl; fy /= fl; fz /= fl;
            double limit = Math.Min(MaxAngle, Math.Max(8, fovDegrees * 0.45));
            int best = -1;
            double bestAngle = limit;
            for (int i = 0; i < All.Count; i++)
            {
                var t = All[i];
                double dx = t.At.X / M - x, dy = t.Height - y, dz = t.At.Y / M - z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (dist < MinDistance || dist > t.MaxDistance) continue;
                double cos = (dx * fx + dy * fy + dz * fz) / dist;
                double angle = Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
                if (angle <= bestAngle) { bestAngle = angle; best = i; }
            }
            return best;
        }

        /// <summary>Files a verified photo. Returns credits paid, or -1 when that landmark was already snapped.</summary>
        public static int Snap(PlayerProgress p, int i, double now)
        {
            var s = Round8State.Of(p);
            if (i < 0 || i >= All.Count || s.Photos.Contains(All[i].Id)) return -1;
            s.Photos.Add(All[i].Id);
            int paid = PhotoReward;
            p.Earn(PhotoReward, LedgerCategory.Prizes, $"Photo hunt: {All[i].Name}", now);
            if (!s.PhotoBonusPaid && s.Photos.Count >= All.Count)
            {
                s.PhotoBonusPaid = true;
                paid += AllBonus;
                p.Earn(AllBonus, LedgerCategory.Prizes, "Photo hunt: every landmark", now);
            }
            return paid;
        }
    }
}
