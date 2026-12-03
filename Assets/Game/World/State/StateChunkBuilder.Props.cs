using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Round 9: buildings, fences, trees, site dressing and landmarks for a state chunk (worker thread).</summary>
    public sealed partial class StateChunkBuilder
    {
        // MARK: Buildings

        void Buildings()
        {
            const int N = StateChunk.N;
            Array.Clear(used, 0, used.Length);
            if (anyPa) Array.Copy(pa, used, used.Length);   // never a state building inside Port Aurora
            for (int lr = 0; lr < N; lr++)
                for (int lc = 0; lc < N; lc++)
                {
                    if (used[lr * N + lc] || ch.Tile(lc, lr) != TileKind.Building) continue;
                    int c1 = lc;
                    while (c1 + 1 < N && c1 - lc < 7 && ch.Tile(c1 + 1, lr) == TileKind.Building && !used[lr * N + c1 + 1]) c1++;
                    int r1 = lr;
                    while (r1 + 1 < N && r1 - lr < 7)
                    {
                        bool full = true;
                        for (int c = lc; c <= c1 && full; c++) full = ch.Tile(c, r1 + 1) == TileKind.Building && !used[(r1 + 1) * N + c];
                        if (!full) break;
                        r1++;
                    }
                    for (int r = lr; r <= r1; r++) for (int c = lc; c <= c1; c++) used[r * N + c] = true;
                    Building(lc, lr, c1, r1);
                }
        }

        void Building(int lc0, int lr0, int lc1, int lr1)
        {
            const int N = StateChunk.N;
            double gx0 = GX(ch.Col0 + lc0), gx1 = GX(ch.Col0 + lc1 + 1), gy0 = GY(ch.Row0 + lr0), gy1 = GY(ch.Row0 + lr1 + 1);
            double cx = (gx0 + gx1) * 0.5, cy = (gy0 + gy1) * 0.5;
            int w = lc1 - lc0 + 1, d = lr1 - lr0 + 1;
            int seed = (ch.Col0 + lc0) * 7919 + (ch.Row0 + lr0) * 104729;
            float hsh = (float)Geo.Hash(ch.Col0 + lc0, ch.Row0 + lr0, 5), hsh2 = (float)Geo.Hash(ch.Col0 + lc0, ch.Row0 + lr0, 6);
            // Ground under the footprint.
            float hmin = float.MaxValue, hmax = float.MinValue;
            for (int r = lr0; r <= lr1 + 1; r++)
                for (int c = lc0; c <= lc1 + 1; c++)
                {
                    float h = (float)ch.HeightAt(Math.Min(N, c), Math.Min(N, r));
                    hmin = Math.Min(hmin, h); hmax = Math.Max(hmax, h);
                }
            int si = siteOf[lr0 * N + lc0];
            var site = si >= 0 ? SolaraSites.All[si] : null;
            var town = SolaraTowns.At(cx, cy);
            float inset = 1.2f;
            var min = U(gx1, gy0, hmin - 1.0); var max = U(gx0, gy1, hmax);
            min.x += inset; min.z += inset; max.x -= inset; max.z -= inset;
            if (max.x - min.x < 3 || max.z - min.z < 3) return;
            var paintCream = C(0.98f, 0.93f, 0.84f, hsh);
            Color32 Pastel(float t) => Color32.Lerp(Color32.Lerp(C(0.98f, 0.9f, 0.8f, hsh), C(0.86f, 0.92f, 0.95f, hsh), t), C(0.98f, 0.82f, 0.74f, hsh), hsh2 * 0.6f);
            if (site != null)
            {
                switch (site.Kind)
                {
                    case AnchorKind.Hospital:
                        Tower(min, max, 26f, Concrete, C(0.95f, 0.95f, 0.96f, hsh), RoofMembrane);
                        Cross(new Vector3((min.x + max.x) * 0.5f, max.y + 26f + 0.3f, (min.z + max.z) * 0.5f));
                        return;
                    case AnchorKind.Jail: Tower(min, max, 13f, Concrete, C(0.78f, 0.76f, 0.72f, 0.2f), RoofMembrane); return;
                    case AnchorKind.GunShop: Tower(min, max, 6.5f, Shopfront, C(0.55f, 0.52f, 0.5f, 0.9f), RoofMembrane); return;
                    case AnchorKind.Fence: Tower(min, max, 9f, Deco, C(0.25f, 0.22f, 0.2f, 0.9f), RoofMembrane); return;
                    case AnchorKind.Warehouse: Tower(min, max, 11f, Corrugated, C(0.62f, 0.55f, 0.5f, 0.05f), RoofMembrane); return;
                    case AnchorKind.ImpoundLot: Tower(min, max, 3.5f, Concrete, C(0.8f, 0.8f, 0.78f, 0.6f), RoofMembrane); return;
                    case AnchorKind.Mansion: House(min, max, 8.5f, StuccoArched, C(0.99f, 0.95f, 0.86f, hsh), Clay, true); return;
                    case AnchorKind.MountainCabin: House(min, max, 4.2f, Board, C(0.62f, 0.45f, 0.3f, hsh), Shingle, false); return;
                    case AnchorKind.House: case AnchorKind.StashHouse: House(min, max, 5f, hsh < 0.5f ? Clapboard : Stucco, Pastel(hsh2), hsh < 0.5f ? Shingle : Clay, false); return;
                    case AnchorKind.WatchHideout: Tower(min, max, 4f, Concrete, C(0.6f, 0.58f, 0.55f, 0f), RoofMembrane); return;
                    // Round 10 garages: a 7 m workshop around the drive-in bay (Garage/GarageFeatures.cs dresses the rest below).
                    case AnchorKind.RepairShop: Tower(min, max, 7f, Corrugated, C(0.72f, 0.74f, 0.78f, 0.1f), RoofMembrane); return;
                    case AnchorKind.TuneShop: Tower(min, max, 7f, Concrete, C(0.3f, 0.31f, 0.34f, 0.1f), RoofMembrane); return;
                    case AnchorKind.BodyShop: Tower(min, max, 7f, StuccoPlain, C(0.95f, 0.94f, 0.92f, 0.1f), RoofMembrane); return;
                }
            }
            var kind = town?.Kind ?? TownKind.FarmTown;
            switch (kind)
            {
                case TownKind.Downtown:
                {
                    // Taller near the middle of the big cities.
                    double near = town != null ? 1 - Math.Min(1, Math.Sqrt((cx - town.CX) * (cx - town.CX) / (town.HX * town.HX) + (cy - town.CY) * (cy - town.CY) / (town.HY * town.HY))) : 0;
                    float hgt = 14f + 26f * hsh + (town != null && town.Big ? (float)(near * near) * (40f + 100f * hsh2 * hsh2) : 0f);
                    var style = hsh2 < 0.35f ? Curtain : hsh2 < 0.55f ? Deco : hsh2 < 0.78f ? Brick : Concrete;
                    var tint = style.i == Curtain.i ? C(0.55f + 0.3f * hsh, 0.7f, 0.78f, hsh) : style.i == Brick.i ? C(0.85f, 0.62f, 0.52f, hsh) : paintCream;
                    Tower(min, max, hgt, style, tint, RoofMembrane);
                    if (hgt > 50) Tower(Shrink(min, max, 0.22f, max.y + hgt), Shrink2(min, max, 0.22f, max.y + hgt), hgt * 0.22f, style, tint, RoofMembrane);
                    return;
                }
                case TownKind.Hood:
                    Tower(min, max, 8f + 4f * hsh, hsh2 < 0.5f ? Brick : Clapboard, hsh2 < 0.5f ? C(0.8f, 0.6f, 0.5f, hsh) : Pastel(hsh), RoofMembrane);
                    return;
                case TownKind.Industrial:
                    Tower(min, max, 8f + 6f * hsh, Corrugated, C(0.7f + 0.2f * hsh2, 0.68f, 0.64f, 0.05f), RoofMembrane);
                    return;
                case TownKind.Tech:
                    Tower(min, max, 12f + 22f * hsh, Curtain, C(0.5f, 0.75f, 0.72f + 0.2f * hsh2, hsh), RoofMembrane);
                    return;
                case TownKind.Mansion:
                    House(min, max, 8.5f, StuccoArched, C(0.99f, 0.95f, 0.86f, hsh), Clay, true);
                    return;
                case TownKind.Resort:
                    House(min, max, 5.5f + 2f * hsh, Stucco, C(1.0f, 0.92f, 0.82f, hsh), Clay, false);
                    return;
                case TownKind.MountainVillage:
                    House(min, max, 4.5f, Board, C(0.6f, 0.44f, 0.3f, hsh), Shingle, false);
                    return;
                case TownKind.DesertTown:
                    Tower(min, max, 4.5f + 2f * hsh, hsh2 < 0.5f ? Motel : StuccoPlain, C(0.95f, 0.85f, 0.7f, hsh), RoofMembrane);
                    return;
                default:   // houses
                    if (w * d > 6) Tower(min, max, 6f + 4f * hsh, Shopfront, Pastel(hsh2), RoofMembrane);
                    else House(min, max, 3.8f + 2.4f * hsh, hsh2 < 0.45f ? Clapboard : Stucco, Pastel(hsh2), hsh < 0.5f ? Clay : Shingle, false);
                    return;
            }
        }

        static Vector3 Shrink(Vector3 min, Vector3 max, float f, float y) => new Vector3(min.x + (max.x - min.x) * f, y, min.z + (max.z - min.z) * f);
        static Vector3 Shrink2(Vector3 min, Vector3 max, float f, float y) => new Vector3(max.x - (max.x - min.x) * f, y, max.z - (max.z - min.z) * f);

        /// <summary>A flat-roofed block `height` above the highest ground under it.</summary>
        void Tower(Vector3 min, Vector3 max, float height, (int i, float w, float h) style, Color32 tint, int roofCell)
        {
            var top = new Vector3(max.x, max.y + height, max.z);
            m.Box(StateMeshData.Facade, style.i, style.w, style.h, tint, min, top, StateMeshData.Ground, roofCell, 6f, C(0.8f, 0.8f, 0.8f));
            m.AddClimb(min, top, ClimbMap.Classify(max.x - min.x, max.z - min.z, 0, top.y - min.y));   // round 11: climbable (StateWorld.Apply)
            // A parapet.
            if (height > 9 && Detail > 0)
            {
                var cap = C(0.72f, 0.7f, 0.66f);
                m.Block(new Vector3(min.x, top.y, min.z), new Vector3(max.x, top.y + 0.9f, min.z + 0.5f), cap);
                m.Block(new Vector3(min.x, top.y, max.z - 0.5f), new Vector3(max.x, top.y + 0.9f, max.z), cap);
            }
        }

        /// <summary>A house: walls and a gable roof along the longer side (big ones get a second wing).</summary>
        void House(Vector3 min, Vector3 max, float height, (int i, float w, float h) style, Color32 tint, int roofCell, bool big)
        {
            float wx = max.x - min.x, wz = max.z - min.z;
            if (!big)
            {
                // A house sits inside its 20 m lot with a yard around it.
                float sx = Math.Min(wx, 13f), sz = Math.Min(wz, 11f);
                float mx = (min.x + max.x) * 0.5f, mz = (min.z + max.z) * 0.5f;
                min.x = mx - sx * 0.5f; max.x = mx + sx * 0.5f; min.z = mz - sz * 0.5f; max.z = mz + sz * 0.5f;
            }
            var top = new Vector3(max.x, max.y + height, max.z);
            m.Box(StateMeshData.Facade, style.i, style.w, style.h, tint, min, top);
            HouseClimb(min, top, Math.Min(wx, wz) * 0.32f);   // round 11: climbable walls, eaves and ridge
            Roof(new Vector3(min.x - 0.5f, top.y, min.z - 0.5f), new Vector3(max.x + 0.5f, top.y, max.z + 0.5f), Math.Min(wx, wz) * 0.32f, roofCell);
            if (big && wx > 18 && wz > 18)
            {
                var wmin = new Vector3(min.x + wx * 0.55f, min.y, min.z - 0.01f); var wmax = new Vector3(max.x, top.y - 3.2f, min.z + wz * 0.45f);
                m.Box(StateMeshData.Facade, style.i, style.w, style.h, tint, wmin, wmax);
                m.AddClimb(wmin, wmax, ClimbKind.Building);
                Roof(new Vector3(wmin.x - 0.4f, wmax.y, wmin.z - 0.4f), new Vector3(wmax.x + 0.4f, wmax.y, wmax.z + 0.4f), 2.5f, roofCell);
            }
        }

        /// <summary>Round 11 (phase 16): a gabled house as climb blocks - the walls up to the eaves, then the roof as
        /// two steps (the lower half of the slope over the whole house, the ridge over its middle third), so a climber
        /// stands roughly on the tiles rather than inside the roof or floating over the eaves.</summary>
        void HouseClimb(Vector3 min, Vector3 top, float rise)
        {
            bool alongX = top.x - min.x >= top.z - min.z;
            m.AddClimb(min, new Vector3(top.x, top.y + rise * 0.3f, top.z), ClimbKind.Building);
            if (rise < 0.8f) return;
            float third = (alongX ? top.z - min.z : top.x - min.x) / 3f;
            var rmin = alongX ? new Vector3(min.x, top.y, min.z + third) : new Vector3(min.x + third, top.y, min.z);
            var rmax = alongX ? new Vector3(top.x, top.y + rise * 0.75f, top.z - third) : new Vector3(top.x - third, top.y + rise * 0.75f, top.z);
            m.AddClimb(rmin, rmax, ClimbKind.Building);
        }

        void Roof(Vector3 min, Vector3 max, float rise, int cell)
        {
            var col = C(1, 1, 1);
            float y = min.y;
            bool alongX = max.x - min.x >= max.z - min.z;
            var z = Vector3.zero;
            if (alongX)
            {
                float mz = (min.z + max.z) * 0.5f;
                var r0 = new Vector3(min.x, y + rise, mz); var r1 = new Vector3(max.x, y + rise, mz);
                RoofQuad(new Vector3(min.x, y, min.z), r0, r1, new Vector3(max.x, y, min.z), cell);
                RoofQuad(new Vector3(max.x, y, max.z), r1, r0, new Vector3(min.x, y, max.z), cell);
                m.Tri(StateMeshData.Plain, new Vector3(min.x, y, max.z), r0, new Vector3(min.x, y, min.z), z, z, z, C(0.85f, 0.82f, 0.76f));
                m.Tri(StateMeshData.Plain, new Vector3(max.x, y, min.z), r1, new Vector3(max.x, y, max.z), z, z, z, C(0.85f, 0.82f, 0.76f));
            }
            else
            {
                float mx = (min.x + max.x) * 0.5f;
                var r0 = new Vector3(mx, y + rise, min.z); var r1 = new Vector3(mx, y + rise, max.z);
                RoofQuad(new Vector3(max.x, y, min.z), r0, r1, new Vector3(max.x, y, max.z), cell);
                RoofQuad(new Vector3(min.x, y, max.z), r1, r0, new Vector3(min.x, y, min.z), cell);
                m.Tri(StateMeshData.Plain, new Vector3(min.x, y, min.z), r0, new Vector3(max.x, y, min.z), z, z, z, C(0.85f, 0.82f, 0.76f));
                m.Tri(StateMeshData.Plain, new Vector3(max.x, y, max.z), r1, new Vector3(min.x, y, max.z), z, z, z, C(0.85f, 0.82f, 0.76f));
            }
        }

        void RoofQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int cell)
        {
            float s = 1f / 2f;
            Vector3 Uv(Vector3 p) => new Vector3((p.x + p.z) * s, p.y * s * 1.4f, cell);
            // Face up whichever way the corners were listed.
            if (Vector3.Cross(b - a, c - a).y >= 0) m.Quad(StateMeshData.Ground, a, b, c, d, Uv(a), Uv(b), Uv(c), Uv(d), C(1, 1, 1));
            else m.Quad(StateMeshData.Ground, a, d, c, b, Uv(a), Uv(d), Uv(c), Uv(b), C(1, 1, 1));
        }

        void Cross(Vector3 at)
        {
            var red = C(0.85f, 0.1f, 0.12f);
            m.Block(at + new Vector3(-3, 0, -0.5f), at + new Vector3(3, 1.5f, 0.5f), red);
            m.Block(at + new Vector3(-0.75f, 0, -2.5f), at + new Vector3(0.75f, 1.5f, 2.5f), red);
        }

        // MARK: Fences and wrecks

        void Fences()
        {
            const int N = StateChunk.N;
            var wire = C(0.62f, 0.64f, 0.66f);
            for (int lr = 0; lr < N; lr++)
                for (int lc = 0; lc < N; lc++)
                {
                    if (pa[lr * N + lc]) continue;
                    var k = ch.Tile(lc, lr);
                    if (k != TileKind.Fence && k != TileKind.Container) continue;
                    double gx = GX(ch.Col0 + lc) + 0.005, gy = GY(ch.Row0 + lr) - 0.005;
                    var p = P(gx, gy);
                    if (k == TileKind.Fence)
                    {
                        bool ew = (lc > 0 && ch.Tile(lc - 1, lr) == TileKind.Fence) || (lc < N - 1 && ch.Tile(lc + 1, lr) == TileKind.Fence);
                        var size = ew ? new Vector3(10.2f, 2.4f, 0.12f) : new Vector3(0.12f, 2.4f, 10.2f);
                        var fmin = p - new Vector3(size.x * 0.5f, 0.3f, size.z * 0.5f); var fmax = p + new Vector3(size.x * 0.5f, size.y, size.z * 0.5f);
                        m.Block(fmin, fmax, wire);
                        m.AddClimb(fmin, fmax, ClimbKind.Fence);   // round 11: hop it
                    }
                    else if (Detail > 0)
                    {
                        // Wrecks: two or three flattened car bodies, rust and faded paint.
                        int seed = (ch.Col0 + lc) * 31 + (ch.Row0 + lr) * 17;
                        for (int s = 0; s < 3; s++)
                        {
                            float hh = (float)Geo.Hash(seed, s, 3);
                            var col = Color32.Lerp(C(0.45f, 0.28f, 0.18f), C(0.3f + hh * 0.5f, 0.32f, 0.4f - hh * 0.2f), hh);
                            float y = p.y + s * 1.3f;
                            m.OBox(StateMeshData.Plain, new Vector3(p.x + (hh - 0.5f) * 2, y, p.z), new Vector3(1.9f, 1.25f, 4.4f), hh * 40f - 20f, col);
                        }
                    }
                }
        }

        // MARK: Trees

        void Trees()
        {
            const int N = StateChunk.N;
            int stride = Detail >= 2 ? 1 : 3;
            for (int lr = 0; lr < N; lr++)
                for (int lc = 0; lc < N; lc++)
                {
                    int gc = ch.Col0 + lc, gr = ch.Row0 + lr;
                    if (stride > 1 && (gc + gr * 2) % stride != 0) continue;
                    if (pa[lr * N + lc]) continue;
                    var k = ch.Tile(lc, lr);
                    var bio = ch.BiomeOf(lc, lr);
                    double hs = Geo.Hash(gc, gr, 11);
                    double gx = GX(gc) + 0.002 + 0.006 * Geo.Hash(gc, gr, 12), gy = GY(gr) - 0.002 - 0.006 * Geo.Hash(gc, gr, 13);
                    bool forest = k == TileKind.Forest;
                    if (!forest)
                    {
                        if (k != TileKind.Grass && k != TileKind.Sand) continue;
                        double p;
                        switch (bio)
                        {
                            case StateBiome.Oak: p = 0.18; break;
                            case StateBiome.GoldenHills: p = 0.025; break;
                            case StateBiome.Chaparral: p = 0.1; break;
                            case StateBiome.Redwood: p = 0.25; break;
                            case StateBiome.Pine: p = 0.22; break;
                            case StateBiome.Granite: p = 0.04; break;
                            case StateBiome.Desert: p = SolaraShape.InDesert(gx, gy) && gy > -14.5 && gy < -9.0 ? 0.03 : 0.004; break;
                            case StateBiome.Farmland: p = OrchardAt(gx, gy) && (gc % 2 == 0) && (gr % 2 == 0) ? 0.95 : 0; break;
                            default: p = 0; break;
                        }
                        // Street trees and palms in town yards.
                        var town = p == 0 && k == TileKind.Grass ? SolaraTowns.At(gx, gy) : null;
                        if (town != null) p = town.Kind == TownKind.Resort || (town.Region == SolaraTowns.South && town.Kind != TownKind.Mansion) ? 0.12 : 0.15;
                        if (hs >= p) continue;
                    }
                    float h = (float)H(gx, gy);
                    var at = U(gx, gy, h - 0.3);
                    Tree(at, bio, gx, gy, (float)Geo.Hash(gc, gr, 14), forest);
                }
        }

        void Tree(Vector3 at, StateBiome bio, double gx, double gy, float r, bool forest)
        {
            var trunk = C(0.36f, 0.26f, 0.18f);
            var town = forest ? null : SolaraTowns.At(gx, gy);
            bool palm = town != null && (town.Kind == TownKind.Resort || town.Region == SolaraTowns.South || town.Kind == TownKind.DesertTown || town.Kind == TownKind.Beach);
            switch (bio)
            {
                case StateBiome.Redwood:
                {
                    float hgt = forest ? 30f + 18f * r : 18f + 10f * r;
                    m.Cone(StateMeshData.Plain, at, 1.1f, 0.6f, hgt * 0.35f, 5, C(0.42f, 0.22f, 0.14f), C(0.42f, 0.22f, 0.14f));
                    m.Cone(StateMeshData.Plain, at + new Vector3(0, hgt * 0.25f, 0), 3.4f + r, 0, hgt * 0.78f, 6, C(0.12f, 0.24f + 0.06f * r, 0.12f), C(0.2f, 0.32f, 0.16f));
                    return;
                }
                case StateBiome.Pine:
                case StateBiome.Granite:
                case StateBiome.Snow:
                {
                    float hgt = 12f + 10f * r;
                    m.Cone(StateMeshData.Plain, at + new Vector3(0, 1.2f, 0), 2.6f + r, 0, hgt, 6, C(0.16f, 0.3f + 0.08f * r, 0.16f), C(0.26f, 0.38f, 0.2f));
                    m.Cone(StateMeshData.Plain, at, 0.35f, 0.3f, 1.6f, 4, trunk, trunk);
                    return;
                }
                case StateBiome.Desert:
                case StateBiome.DesertRange:
                {
                    if (palm) { Palm(at, r); return; }
                    // A spiny desert tree: a stout trunk and two crooked arms with spiky tufts.
                    var bark = C(0.5f, 0.45f, 0.34f); var tuft = C(0.42f, 0.5f, 0.26f);
                    var top = at + new Vector3(0, 3.5f + 2f * r, 0);
                    m.Beam(StateMeshData.Plain, at, top, 0.5f, bark);
                    var a1 = top + new Vector3(1.6f, 1.4f, 0.4f); var a2 = top + new Vector3(-1.2f, 1.8f, -0.8f);
                    m.Beam(StateMeshData.Plain, top, a1, 0.35f, bark); m.Beam(StateMeshData.Plain, top, a2, 0.35f, bark);
                    m.Blob(StateMeshData.Plain, a1, new Vector3(0.8f, 0.7f, 0.8f), tuft, tuft);
                    m.Blob(StateMeshData.Plain, a2, new Vector3(0.8f, 0.7f, 0.8f), tuft, tuft);
                    return;
                }
                case StateBiome.Farmland:
                {
                    // Orchard rows: small round trees.
                    m.Cone(StateMeshData.Plain, at, 0.2f, 0.18f, 1.4f, 4, trunk, trunk);
                    m.Blob(StateMeshData.Plain, at + new Vector3(0, 2.4f, 0), new Vector3(2.2f, 1.6f, 2.2f), C(0.24f, 0.4f, 0.16f), C(0.36f, 0.5f, 0.2f));
                    return;
                }
                default:
                {
                    if (palm) { Palm(at, r); return; }
                    // Oaks: a short trunk under a wide crown.
                    float s = 0.8f + 0.5f * r;
                    m.Cone(StateMeshData.Plain, at, 0.35f * s, 0.3f * s, 2.6f * s, 4, trunk, trunk);
                    m.Blob(StateMeshData.Plain, at + new Vector3(0, 4.2f * s, 0), new Vector3(4.4f * s, 2.6f * s, 4.0f * s), C(0.22f, 0.32f, 0.14f), C(0.36f, 0.44f, 0.2f));
                    return;
                }
            }
        }

        void Palm(Vector3 at, float r)
        {
            float hgt = 9f + 7f * r;
            var bark = C(0.55f, 0.46f, 0.36f); var frond = C(0.3f, 0.45f, 0.18f);
            var top = at + new Vector3(0.6f * r, hgt, 0.3f);
            m.Beam(StateMeshData.Plain, at, top, 0.45f, bark);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f + r;
                var tip = top + new Vector3(Mathf.Cos(a) * 3.6f, -1.6f, Mathf.Sin(a) * 3.6f);
                m.Beam(StateMeshData.Plain, top, tip, 0.5f, frond);
            }
        }

        // MARK: Round 10 garages

        static Color32 GarageColour(AnchorKind k) => k == AnchorKind.RepairShop ? new Color32(255, 158, 51, 255) : k == AnchorKind.TuneShop ? new Color32(64, 242, 242, 255) : new Color32(255, 77, 191, 255);

        /// <summary>The drive-in bay: a roof over it, the roller door up, strip lights, a lit name board over the door
        /// in the 5×7 sign font, a pole sign by the gate and apron lights. Depths/sides are lot tiles from the gate.</summary>
        void GarageDressing(StateSite s, Func<double, double, double, Vector3> At, float yaw, double ax, double ay, double sx, double sy)
        {
            var glow = GarageColour(s.Kind);
            var dark = C(0.12f, 0.12f, 0.14f); var door = C(0.45f, 0.47f, 0.5f); var pole = C(0.28f, 0.29f, 0.31f);
            double front = StateSite.GarageApron - 0.5 + 0.12, back = StateSite.GarageApron + StateSite.GarageBayDepth - 0.5;
            double mid = (front + back) * 0.5, len = (back - front) * 10.0;
            const float H = 7f;
            m.OBox(StateMeshData.Plain, At(mid, 0, H - 0.35), new Vector3(12.6f, 0.5f, (float)len), yaw, dark);                 // bay roof
            m.OBox(StateMeshData.Plain, At(front + 0.02, 0, 5.4), new Vector3(11.6f, 1.25f, 0.35f), yaw, door);                 // the door, rolled up
            m.OBox(StateMeshData.Glow, At(mid, 0, H - 0.5), new Vector3(0.35f, 0.12f, (float)len - 2f), yaw, C(0.95f, 0.97f, 1f));   // bay strip light
            m.OBox(StateMeshData.Glow, At(front - 0.01, 0, H - 0.1), new Vector3(12.8f, 0.2f, 0.18f), yaw, glow);               // neon edge
            // Name board over the door, letters as lit cells facing the gate.
            string text = s.Name.ToUpperInvariant();
            const float cell = 0.24f;
            int cols = 0;
            foreach (var chr in text) cols += SignAtlas.Glyph(chr) == null ? 4 : 6;
            float width = Math.Min(cols * cell + 1.2f, 46f);
            float scale = Math.Min(1f, 44f / Math.Max(1f, cols * cell));
            float cs = cell * scale;
            m.OBox(StateMeshData.Plain, At(front - 0.02, 0, H), new Vector3(width * scale + 1.2f * (1 - scale), 7 * cs + 1.0f, 0.3f), yaw, dark);
            double faceDepth = front - 0.02 - 0.017;
            double start = cols * cs * 0.5 / 10.0;   // tiles, toward +side (the viewer's left)
            double x = start;
            float y0 = H + 0.5f;
            float g0 = At(front, 0, 0).y - 0.2f;
            var z = Vector3.zero;
            foreach (var chr in text)
            {
                var g = SignAtlas.Glyph(chr);
                if (g == null) { x -= 4 * cs / 10.0; continue; }
                for (int r = 0; r < 7; r++)
                    for (int c = 0; c < 5; c++)
                    {
                        if (g[r][c] != '#') continue;
                        double l = x - c * cs / 10.0, rr = l - cs * 0.9 / 10.0;
                        float yt = y0 + (6 - r) * cs, yb = yt + cs * 0.9f;
                        var a = At(faceDepth, l, 0); var b = At(faceDepth, rr, 0); var cc = At(faceDepth, rr, 0); var d = At(faceDepth, l, 0);
                        // One ground height for the whole board (the middle of the door), so the letters stay level on a slope.
                        a.y = g0 + yt; b.y = g0 + yt; cc.y = g0 + yb; d.y = g0 + yb;
                        m.Quad(StateMeshData.Glow, a, b, cc, d, z, z, z, z, glow);
                        m.Quad(StateMeshData.Glow, d, cc, b, a, z, z, z, z, glow);
                    }
                x -= 6 * cs / 10.0;
            }
            // Pole sign by the gate and two apron lights.
            var foot = At(0.2, s.Width * 0.5 - 1.2, 0);
            m.Beam(StateMeshData.Plain, foot, foot + new Vector3(0, 9, 0), 0.4f, pole);
            m.OBox(StateMeshData.Glow, foot + new Vector3(0, 8.2f, 0), new Vector3(3.2f, 1.8f, 0.5f), yaw + 90f, glow);
            for (int k = -1; k <= 1; k += 2)
            {
                var lf = At(1.2, k * (s.Width * 0.5 - 1.6), 0);
                m.Beam(StateMeshData.Plain, lf, lf + new Vector3(0, 7, 0), 0.25f, pole);
                m.OBox(StateMeshData.Glow, lf + new Vector3(0, 7, 0), new Vector3(1.4f, 0.25f, 0.6f), yaw, C(1f, 0.95f, 0.82f));
            }
        }

        // MARK: Site dressing

        void SiteDressing()
        {
            var sites = SolaraSites.All;
            foreach (int si in ch.Sites)
            {
                var s = sites[si];
                if (s.GateCol < ch.Col0 || s.GateCol >= ch.Col0 + StateChunk.N || s.GateRow < ch.Row0 || s.GateRow >= ch.Row0 + StateChunk.N) continue;
                s.Step(out int fc, out int fr);
                double gx = SolaraFrame.TileX(s.GateCol), gy = SolaraFrame.TileY(s.GateRow);
                // Along the lot's axis (geo km per tile) and across it.
                double ax = fc * 0.01, ay = -fr * 0.01, sx = -ay, sy = ax;
                Vector3 At(double depth, double side, double lift = 0.2) => P(gx + ax * depth + sx * side, gy + ay * depth + sy * side, lift);
                Vector3 At3(double depth, double side, double lift) => At(depth, side, lift);
                float yaw = Mathf.Atan2(-(float)ax, -(float)ay) * Mathf.Rad2Deg;   // Unity yaw of the lot's axis
                switch (s.Kind)
                {
                    case AnchorKind.Airfield:
                    {
                        var white = C(0.95f, 0.95f, 0.93f);
                        for (int k = 2; k < s.Depth - 2; k += 3)
                        {
                            var a = At(k, 0, 0.21); var b = At(k + 1.5, 0, 0.21);
                            m.Beam(StateMeshData.Plain, a, b, 0.9f, white);
                        }
                        for (int k = -2; k <= 2; k++) m.Beam(StateMeshData.Plain, At(1, k * 0.8, 0.21), At(2.2, k * 0.8, 0.21), 1.2f, white);
                        // A small terminal and a windsock pole beside the runway head.
                        var t = At(3, s.Width * 0.5 + 1.5, 0);
                        m.OBox(StateMeshData.Facade, t, new Vector3(24, 7, 12), yaw, C(0.9f, 0.9f, 0.92f, 0.5f));
                        m.Beam(StateMeshData.Plain, At(6, -s.Width * 0.5 - 1, 0), At(6, -s.Width * 0.5 - 1, 7), 0.2f, white);
                        break;
                    }
                    case AnchorKind.Helipad:
                    {
                        var white = C(0.95f, 0.95f, 0.93f); var yellow = C(0.95f, 0.78f, 0.15f);
                        var c = At(s.Depth * 0.5, 0, 0.22);
                        m.Beam(StateMeshData.Plain, c + new Vector3(-4, 0, -6), c + new Vector3(-4, 0, 6), 1.4f, white);
                        m.Beam(StateMeshData.Plain, c + new Vector3(4, 0, -6), c + new Vector3(4, 0, 6), 1.4f, white);
                        m.Beam(StateMeshData.Plain, c + new Vector3(-4, 0, 0), c + new Vector3(4, 0, 0), 1.4f, white);
                        for (int k = 0; k < 12; k++)
                        {
                            float a0 = k * Mathf.PI / 6f, a1 = (k + 1) * Mathf.PI / 6f;
                            m.Beam(StateMeshData.Plain, c + new Vector3(Mathf.Cos(a0) * 11, 0, Mathf.Sin(a0) * 11), c + new Vector3(Mathf.Cos(a1) * 11, 0, Mathf.Sin(a1) * 11), 0.8f, yellow);
                        }
                        break;
                    }
                    case AnchorKind.ImpoundLot:
                        for (int row = 2; row < s.Depth - 3; row += 2)
                            for (int k = -s.Width / 2 + 2; k <= s.Width / 2 - 2; k += 2)
                            {
                                float hh = (float)Geo.Hash(s.GateCol + k, s.GateRow + row, 4);
                                m.OBox(StateMeshData.Plain, At(row, k * 0.9, 0.15), new Vector3(1.9f, 1.4f, 4.5f), yaw, C(0.2f + hh * 0.7f, 0.25f + 0.3f * hh, 0.3f + 0.5f * (1 - hh)));
                            }
                        break;
                    case AnchorKind.Junkyard:
                    {
                        // A crane over the stacks.
                        var foot = At(s.Depth - 3, s.Width * 0.3, 0);
                        var top = foot + new Vector3(0, 16, 0);
                        var yellow = C(0.9f, 0.7f, 0.15f);
                        m.Beam(StateMeshData.Plain, foot, top, 0.8f, yellow);
                        m.Beam(StateMeshData.Plain, top, At(s.Depth * 0.4, -s.Width * 0.2, 14), 0.5f, yellow);
                        break;
                    }
                    case AnchorKind.Overlook:
                    {
                        var wood = C(0.55f, 0.4f, 0.28f); var steel = C(0.3f, 0.32f, 0.34f);
                        m.OBox(StateMeshData.Plain, At(s.Depth - 2, -1.5, 0), new Vector3(2.2f, 0.5f, 0.6f), yaw + 90, wood);
                        m.OBox(StateMeshData.Plain, At(s.Depth - 2, 1.5, 0), new Vector3(2.2f, 0.5f, 0.6f), yaw + 90, wood);
                        var v = At(s.Depth - 1.6, 0, 0);
                        m.Beam(StateMeshData.Plain, v, v + new Vector3(0, 1.2f, 0), 0.15f, steel);
                        m.Block(v + new Vector3(-0.3f, 1.2f, -0.2f), v + new Vector3(0.3f, 1.6f, 0.2f), steel);
                        break;
                    }
                    case AnchorKind.RepairShop:
                    case AnchorKind.TuneShop:
                    case AnchorKind.BodyShop:
                        GarageDressing(s, At3, yaw, ax, ay, sx, sy);
                        break;
                    case AnchorKind.RaceMeet:
                    {
                        // Round 10: tall lights round the lot, a painted start line and a few cones.
                        var pole = C(0.3f, 0.31f, 0.33f); var lamp = C(1f, 0.92f, 0.75f); var white = C(0.95f, 0.95f, 0.93f); var cone = C(1f, 0.45f, 0.08f);
                        for (int k = 0; k < 6; k++)
                        {
                            double dep = 1.5 + (k / 2) * (s.Depth - 3) / 2.0, sd = (k % 2 == 0 ? 1 : -1) * (s.Width * 0.5 - 0.8);
                            var foot = At(dep, sd, 0);
                            m.Beam(StateMeshData.Plain, foot, foot + new Vector3(0, 11, 0), 0.35f, pole);
                            m.OBox(StateMeshData.Glow, foot + new Vector3(0, 11, 0), new Vector3(2.2f, 0.4f, 1.0f), yaw, lamp);
                        }
                        m.Beam(StateMeshData.Plain, At(2, -s.Width * 0.3, 0.22), At(2, s.Width * 0.3, 0.22), 0.6f, white);
                        for (int k = -3; k <= 3; k++) m.Cone(StateMeshData.Plain, At(s.Depth * 0.6, k * 0.9, 0.2), 0.3f, 0.02f, 0.75f, 6, cone, white);
                        break;
                    }
                    case AnchorKind.Hood:
                    {
                        // A corner court: a hoop and benches.
                        var pole = C(0.3f, 0.3f, 0.32f);
                        var b = At(s.Depth - 1, 0, 0);
                        m.Beam(StateMeshData.Plain, b, b + new Vector3(0, 3.2f, 0), 0.15f, pole);
                        m.Block(b + new Vector3(-0.9f, 3.0f, -0.05f), b + new Vector3(0.9f, 4.1f, 0.05f), C(0.9f, 0.9f, 0.9f));
                        break;
                    }
                }
            }
        }
    }
}
