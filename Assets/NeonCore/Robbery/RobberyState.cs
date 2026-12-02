using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 10 robbery save block ("robbery10" inside "round9"): lifetime counts (for the trophies and the stats page),
    /// how wary each kind of area is (fades with play time), and when the last hold-up happened. Who was robbed lately
    /// is street state (people come and go), kept in <see cref="Recent"/> and never saved.
    /// </summary>
    public sealed class RobberyState : Round9Block
    {
        public const string Key = "robbery10";

        public static RobberyState Of(PlayerProgress p) => Round9State.Of<RobberyState>(p, Key);

        public int HoldUps, Robbed, Escaped, FoughtBack, Faked, Screamed, Filmed;
        public int Carjacks, Jacked, Locked, Floored, Dragged, Revenge;
        public int CashTaken, PackagesTaken, CarsKeepable;
        public readonly double[] Wary = new double[4];
        public readonly double[] WaryAt = new double[4];
        public double LastAt = -1e9;

        /// <summary>Person id → play time robbed (street only; capped).</summary>
        public readonly Dictionary<int, double> Recent = new Dictionary<int, double>();

        public bool RobbedLately(int id, double now) => Recent.TryGetValue(id, out var t) && now - t < RobberyRules.PersonCooldown;

        public void NoteRobbed(int id, double now)
        {
            if (Recent.Count > 64)
            {
                // Forget the oldest (rare; the street only holds a few dozen people).
                int oldest = 0; double ot = double.MaxValue;
                foreach (var kv in Recent) if (kv.Value < ot) { ot = kv.Value; oldest = kv.Key; }
                Recent.Remove(oldest);
            }
            Recent[id] = now;
        }

        public override Round9Block CloneBlock()
        {
            var n = new RobberyState
            {
                HoldUps = HoldUps, Robbed = Robbed, Escaped = Escaped, FoughtBack = FoughtBack, Faked = Faked, Screamed = Screamed, Filmed = Filmed,
                Carjacks = Carjacks, Jacked = Jacked, Locked = Locked, Floored = Floored, Dragged = Dragged, Revenge = Revenge,
                CashTaken = CashTaken, PackagesTaken = PackagesTaken, CarsKeepable = CarsKeepable, LastAt = LastAt,
            };
            Array.Copy(Wary, n.Wary, 4);
            Array.Copy(WaryAt, n.WaryAt, 4);
            foreach (var kv in Recent) n.Recent[kv.Key] = kv.Value;
            return n;
        }

        public override Dictionary<string, object> Encode()
        {
            var counts = new List<object>
            {
                (long)HoldUps, (long)Robbed, (long)Escaped, (long)FoughtBack, (long)Faked, (long)Screamed, (long)Filmed,
                (long)Carjacks, (long)Jacked, (long)Locked, (long)Floored, (long)Dragged, (long)Revenge,
                (long)CashTaken, (long)PackagesTaken, (long)CarsKeepable,
            };
            var wary = new List<object>();
            for (int i = 0; i < 4; i++) { wary.Add(Wary[i]); wary.Add(WaryAt[i]); }
            return new Dictionary<string, object> { ["counts"] = counts, ["wary"] = wary, ["last"] = LastAt };
        }

        static double Num(object o) => o is double d && !double.IsNaN(d) && !double.IsInfinity(d) ? d : o is long l ? l : 0;

        public override void Decode(Dictionary<string, object> d)
        {
            if (d == null) return;
            if (d.Arr("counts") is List<object> n)
            {
                int At(int i) => i < n.Count ? Math.Max(0, (int)Num(n[i])) : 0;
                HoldUps = At(0); Robbed = At(1); Escaped = At(2); FoughtBack = At(3); Faked = At(4); Screamed = At(5); Filmed = At(6);
                Carjacks = At(7); Jacked = At(8); Locked = At(9); Floored = At(10); Dragged = At(11); Revenge = At(12);
                CashTaken = At(13); PackagesTaken = At(14); CarsKeepable = At(15);
            }
            if (d.Arr("wary") is List<object> w)
                for (int i = 0; i < 4 && 2 * i + 1 < w.Count; i++)
                {
                    Wary[i] = Math.Max(0, Math.Min(1, Num(w[2 * i])));
                    WaryAt[i] = Num(w[2 * i + 1]);
                }
            if (d.TryGetValue("last", out var last)) LastAt = Num(last);
        }
    }
}
