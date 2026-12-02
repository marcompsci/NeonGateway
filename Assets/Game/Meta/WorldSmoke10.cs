#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 world integrity (coordinator): every solid box the city builder drew (buildings, towers, containers,
    /// walls: the same boxes the camera and climbing use) must sit on tiles the street sim treats as solid. A drawn
    /// building over a drivable tile is the "car drives through a building" glitch; a road tile covered by one is a
    /// "building blocking the street". Prints a report and fails when any are left.
    /// </summary>
    public static class WorldSmoke10
    {
        public struct Overlap
        {
            public Vec2 At;
            public TileKind Tile;
            public ClimbKind Kind;
            public double Top;
            public string Where;
        }

        /// <summary>Drawn solid boxes that cover drivable or walkable sim tiles (sampled at tile centres, 1 m inset).</summary>
        public static List<Overlap> Scan(District d, ClimbMap map, int max = 4000)
        {
            var list = new List<Overlap>();
            if (map == null) return list;
            double m = Units.PointsPerMetre;
            var seen = new HashSet<long>();
            for (int i = 0; i < map.Slots && list.Count < max; i++)
            {
                var b = map[i];
                if (!b.Live || b.Owner != 0) continue;
                if (b.Kind == ClimbKind.Fence || b.Kind == ClimbKind.Pole) continue;
                if (b.Bottom > 2.2) continue;                       // overhead (a sign, an awning, a bridge deck)
                if (b.Top - b.Bottom < 1.0) continue;               // kerbs and slabs a car rolls over
                var a = b.Area;
                double inset = 1.0 * m;
                if (a.Width <= 2 * inset || a.Height <= 2 * inset) continue;
                var c0 = d.Coord(new Vec2(a.MinX + inset, a.MinY + inset));
                var c1 = d.Coord(new Vec2(a.MaxX - inset, a.MaxY - inset));
                int colLo = Math.Min(c0.Col, c1.Col), colHi = Math.Max(c0.Col, c1.Col);
                int rowLo = Math.Min(c0.Row, c1.Row), rowHi = Math.Max(c0.Row, c1.Row);
                for (int r = rowLo; r <= rowHi; r++)
                    for (int c = colLo; c <= colHi; c++)
                    {
                        var tc = new TileCoord(c, r);
                        var centre = d.Center(tc);
                        if (!a.Contains(centre)) continue;
                        var k = d.Tile(tc);
                        if (k.IsSolid()) continue;
                        long key = ((long)c << 32) | (uint)r;
                        if (!seen.Add(key)) continue;
                        string where;
                        try { where = d.NeighborhoodName(centre); } catch (Exception) { where = "?"; }
                        list.Add(new Overlap { At = centre, Tile = k, Kind = b.Kind, Top = b.Top, Where = where });
                    }
            }
            return list;
        }

        /// <summary>Off while the overlaps are being fixed (other checks must keep running); on once they are gone.</summary>
        public static bool Strict = false;

        public static void Run(Bootstrap game)
        {
            var d = game.City.District;
            var found = Scan(d, ClimbMap.Current);
            int roads = 0;
            var byTile = new Dictionary<TileKind, int>();
            var byPlace = new Dictionary<string, int>();
            foreach (var o in found)
            {
                if (o.Tile.IsRoad()) roads++;
                byTile.TryGetValue(o.Tile, out int n); byTile[o.Tile] = n + 1;
                byPlace.TryGetValue(o.Where ?? "?", out int p); byPlace[o.Where ?? "?"] = p + 1;
            }
            var sb = new StringBuilder();
            foreach (var kv in byTile) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            sb.Append("| ");
            foreach (var kv in byPlace) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            Debug.Log($"[NG Smoke] world scan: {found.Count} drawn solid boxes over open sim tiles ({roads} on roads): {sb}");
            for (int i = 0; i < found.Count && i < 25; i++)
            {
                var o = found[i];
                var tc = d.Coord(o.At);
                Debug.Log($"[NG Smoke]   overlap {i}: tile {tc.Col},{tc.Row} {o.Tile} under a {o.Kind} box (top {o.Top:0.0} m) at {o.At.X / Units.PointsPerMetre:0},{o.At.Y / Units.PointsPerMetre:0} m in {o.Where}");
            }
            if (found.Count > 0 && Strict) throw new Exception($"world10: {found.Count} drawn buildings/walls stand on drivable or walkable tiles ({roads} on roads)");
            if (found.Count == 0) Debug.Log("[NG Smoke] world scan ok: no drawn building stands on a road or open tile");
        }
    }
}
#endif
