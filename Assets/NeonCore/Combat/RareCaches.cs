using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A hidden case with a rare weapon in it.</summary>
    public readonly struct RareCache
    {
        public readonly string Id;
        public readonly WeaponID Weapon;
        public readonly Vec2 Position;
        public readonly string Hint;
        public RareCache(string id, WeaponID w, Vec2 p, string hint) { Id = id; Weapon = w; Position = p; Hint = hint; }
    }

    /// <summary>
    /// Round 9: where the five rare variants are (never in a shop). Two in the mansions, one in the mountain cabin, one in
    /// a secret spot (behind the abandoned warehouse), and one scattered: a street tile chosen with a fixed seed, the same
    /// in every game. Opening a cache marks it found in `CombatState.Found`.
    /// </summary>
    public static class RareCaches
    {
        public const ulong ScatterSeed = 0x5CA77E2DUL;
        /// <summary>How close (points) the player has to be to open one (~2 m).</summary>
        public const double Reach = 28;

        public static List<RareCache> All(District d)
        {
            var list = new List<RareCache>(5);
            var m0 = StateAnchors.Get(AnchorKind.Mansion, 0);
            list.Add(new RareCache("rare.mansion.0", WeaponID.Dawnbreaker, Walkable(d, m0.Position + new Vec2(40, -30)), "A display case in " + m0.Name));
            var m1 = StateAnchors.Get(AnchorKind.Mansion, StateAnchors.Count(AnchorKind.Mansion) > 1 ? 1 : 0);
            list.Add(new RareCache("rare.mansion.1", WeaponID.Starling, Walkable(d, m1.Position + new Vec2(-45, 35)), "A locked closet in " + m1.Name));
            var cabin = StateAnchors.Get(AnchorKind.MountainCabin, 0);
            list.Add(new RareCache("rare.cabin.0", WeaponID.Frostline, Walkable(d, cabin.Position + new Vec2(30, 30)), "Under the floor of " + cabin.Name));
            var wh = StateAnchors.Get(AnchorKind.Warehouse, 0);
            list.Add(new RareCache("rare.secret.0", WeaponID.Wraith, Walkable(d, wh.Position + new Vec2(-70, -60)), "Behind " + wh.Name + ", where nobody looks"));
            list.Add(new RareCache("rare.scatter.0", WeaponID.Cinderhorn, Scatter(d), "Somewhere on the street. Nobody knows where."));
            return list;
        }

        /// <summary>The scattered cache's spot: a seeded walkable tile (the same every game).</summary>
        public static Vec2 Scatter(District d)
        {
            var rng = new SplitMix64(ScatterSeed);
            for (int tries = 0; tries < 400; tries++)
            {
                int col = (int)(rng.Next() % (ulong)Math.Max(1, d.Cols));
                int row = (int)(rng.Next() % (ulong)Math.Max(1, d.Rows));
                var p = d.Center(new TileCoord(col, row));
                if (!d.Tile(p).IsSolid()) return p;
            }
            return d.Center(new TileCoord(d.Cols / 2, d.Rows / 2));
        }

        /// <summary>The nearest point that isn't inside a building (spiral search), so a cache can be reached.</summary>
        public static Vec2 Walkable(District d, Vec2 p)
        {
            if (!d.Tile(p).IsSolid()) return p;
            for (int ring = 1; ring < 44; ring++)
                for (int k = 0; k < 8 * ring; k++)
                {
                    double a = k * Math.PI * 2 / (8 * ring);
                    var q = p + Vec2.Unit(a) * (ring * d.TileSize * 0.5);
                    if (!d.Tile(q).IsSolid()) return q;
                }
            return p;
        }

        /// <summary>Opens a cache in reach that isn't found yet; returns it (null if none).</summary>
        public static RareCache? TryOpen(List<RareCache> caches, CombatState s, Vec2 player)
        {
            foreach (var c in caches)
            {
                if (s.Found.Contains(c.Id) || (c.Position - player).Length > Reach) continue;
                s.Found.Add(c.Id);
                s.Give(c.Weapon, Arms.Info(c.Weapon).IsMelee ? 0 : c.Weapon.Spec().AmmoPack * 2);
                return c;
            }
            return null;
        }
    }
}
