using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 7: "Neon Lane Dash", the playable cabinet at Pixel Pier Arcade (an original game made for Port Aurora).
    /// A little neon car runs up a three-lane road at night; blocks drop down the lanes and the player hops left or
    /// right to dodge them and pick up coins. It speeds up the longer you last. One hit ends the run.
    /// Field units: x by lane (0..2), y from 0 (top of the screen) to 1 (bottom); the car rides at `CarY`.
    /// Deterministic for a seed (SplitMix64), pure C#, no engine: the views draw `Items`, `CarX` and `Score`.
    /// </summary>
    public sealed class LaneDash
    {
        public const string Title = "NEON LANE DASH";
        public const int Lanes = 3;
        public const double CarY = 0.86, HitHalf = 0.055, ItemHalf = 0.045;
        public const double StartSpeed = 0.42, TopSpeed = 1.35, SpeedUp = 0.018;
        public const int CoinPoints = 50;

        public enum ItemKind { Block, Coin }

        public struct Item
        {
            public int Lane;
            public double Y;
            public ItemKind Kind;
            public bool Taken;
        }

        public enum EventKind { None, Coin, Crash, Lane }

        public readonly List<Item> Items = new List<Item>(32);
        public int Lane { get; private set; } = 1;
        /// <summary>The car's drawn lane position (eases toward `Lane`).</summary>
        public double CarX { get; private set; } = 1;
        public double Speed { get; private set; } = StartSpeed;
        public double Distance { get; private set; }
        public int Coins { get; private set; }
        public bool Alive { get; private set; } = true;
        public double Time { get; private set; }
        public int Score => (int)Math.Floor(Distance * 100) + Coins * CoinPoints;

        SplitMix64 rng;
        double untilRow;
        int lastGap = 1;

        public LaneDash(ulong seed = 1) => Reset(seed);

        public void Reset(ulong seed)
        {
            rng = new SplitMix64(seed | 1UL);
            Items.Clear();
            Lane = 1; CarX = 1; Speed = StartSpeed; Distance = 0; Coins = 0; Alive = true; Time = 0;
            untilRow = 0.35;
            lastGap = 1;
        }

        double Unit() => (rng.Next() >> 11) * (1.0 / 9007199254740992.0);

        /// <summary>One frame: `move` -1 (left), 0, +1 (right) - a press, not a hold. Returns what happened.</summary>
        public EventKind Step(double dt, int move)
        {
            if (!Alive || dt <= 0) return EventKind.None;
            var ev = EventKind.None;
            if (move != 0)
            {
                int to = Math.Min(Lanes - 1, Math.Max(0, Lane + Math.Sign(move)));
                if (to != Lane) { Lane = to; ev = EventKind.Lane; }
            }
            CarX += (Lane - CarX) * Math.Min(1, dt * 18);
            Time += dt;
            Speed = Math.Min(TopSpeed, StartSpeed + SpeedUp * Time);
            double dy = Speed * dt;
            Distance += dy;
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                var it = Items[i];
                it.Y += dy;
                if (it.Y > 1.1) { Items.RemoveAt(i); continue; }
                Items[i] = it;
            }
            // New rows: each blocks one or two lanes, never the lane the last row left open and its neighbour both.
            untilRow -= dy;
            if (untilRow <= 0)
            {
                // Rows come at least ~0.55 s apart however fast it runs, so there is always time to hop.
                untilRow += Speed * Math.Max(0.55, 0.85 - Time * 0.004);
                int gap = Unit() < 0.5 ? lastGap : (int)(Unit() * Lanes) % Lanes;
                if (Math.Abs(gap - lastGap) > 1) gap = 1;      // reachable from the last gap in one hop
                bool two = Unit() < Math.Min(0.6, 0.15 + Time * 0.01);
                int single = (gap + 1 + (int)(Unit() * 2)) % Lanes;
                for (int l = 0; l < Lanes; l++)
                {
                    if (l == gap || (!two && l != single)) continue;
                    Items.Add(new Item { Lane = l, Y = -0.06, Kind = ItemKind.Block });
                }
                if (Unit() < 0.45) Items.Add(new Item { Lane = gap, Y = -0.06, Kind = ItemKind.Coin });
                lastGap = gap;
            }
            // Hits: the car is in its lane once it is most of the way there.
            int carLane = (int)Math.Round(CarX);
            for (int i = 0; i < Items.Count; i++)
            {
                var it = Items[i];
                if (it.Taken || it.Lane != carLane || Math.Abs(it.Y - CarY) > HitHalf + ItemHalf * 0.5) continue;
                if (it.Kind == ItemKind.Coin)
                {
                    it.Taken = true;
                    Items[i] = it;
                    Coins++;
                    ev = EventKind.Coin;
                }
                else
                {
                    Alive = false;
                    return EventKind.Crash;
                }
            }
            return ev;
        }

        /// <summary>A simple player for attract mode and tests: when a block is coming down its lane, hop to a neighbour
        /// lane that is clear now and stays clear longer; wait a moment if the neighbour is still beside a block.</summary>
        public int SuggestMove()
        {
            const double Behind = HitHalf + ItemHalf;
            double Danger(int lane)
            {
                double nearest = 9;
                foreach (var it in Items)
                    if (!it.Taken && it.Kind == ItemKind.Block && it.Lane == lane && it.Y < CarY + Behind && CarY - it.Y < 0.5)
                        nearest = Math.Min(nearest, CarY - it.Y);
                return nearest;
            }
            double here = Danger(Lane);
            if (here > 0.45) return 0;
            // Head for the lane that stays clear longest, one hop at a time, waiting while the next lane is beside a block.
            int target = Lane;
            double bestD = here;
            for (int l = 0; l < Lanes; l++)
            {
                double dd = Danger(l);
                if (dd > bestD + 1e-9 || (Math.Abs(dd - bestD) < 1e-9 && Math.Abs(l - Lane) < Math.Abs(target - Lane))) { bestD = dd; target = l; }
            }
            if (target == Lane) return 0;
            int step = Math.Sign(target - Lane);
            int best = Danger(Lane + step) > 0.12 ? Lane + step : Lane;
            return Math.Sign(best - Lane);
        }
    }
}
