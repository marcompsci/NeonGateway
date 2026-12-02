using System;
using System.Collections.Generic;
using NeonCore;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 (phase 29): the Game Center block of the save (Round9State key "gamecenter"). It holds the bests and
    /// counters fed by GameCenterHooks for systems whose own saved state doesn't keep them (cash found in stashes,
    /// cabins, jet landings, the coast run, five-star survival, jumps), and what was last
    /// confirmed by Game Center for each ID so a relaunch doesn't send everything again. All of it is kept whether or
    /// not the player is signed in: signing in later sends it then. Nothing here is sent anywhere by itself.
    /// </summary>
    public sealed class GameCenterState : Round9Block
    {
        public const string Key = "gamecenter";

        public long StashCash;
        public int CabinsFound, CabinTotal;
        public int JetLandings;
        /// <summary>Tenths of a metre.</summary>
        public long BestJumpDm;
        /// <summary>Hundredths of a second; 0 = never finished.</summary>
        public long BestCoastRunCs;
        public long BestFiveStarSeconds;
        /// <summary>Full Game Center ID → the last value Game Center confirmed (a score, or an achievement's percent x100).</summary>
        public Dictionary<string, long> Reported = new Dictionary<string, long>();

        public static GameCenterState Of(PlayerProgress p) => Round9State.Of<GameCenterState>(p, Key);

        public override Round9Block CloneBlock()
        {
            var c = (GameCenterState)MemberwiseClone();
            c.Reported = new Dictionary<string, long>(Reported);
            return c;
        }

        public override Dictionary<string, object> Encode()
        {
            var rep = new Dictionary<string, object>();
            foreach (var kv in Reported) rep[kv.Key] = kv.Value;
            return new Dictionary<string, object>
            {
                ["stashCash"] = StashCash, ["cabins"] = (long)CabinsFound, ["cabinTotal"] = (long)CabinTotal,
                ["jetLandings"] = (long)JetLandings, ["jumpDm"] = BestJumpDm, ["coastCs"] = BestCoastRunCs,
["fiveStarS"] = BestFiveStarSeconds, ["reported"] = rep,
            };
        }

        public override void Decode(Dictionary<string, object> d)
        {
            if (d == null) return;
            StashCash = L(d, "stashCash"); CabinsFound = I(d, "cabins"); CabinTotal = I(d, "cabinTotal");
            JetLandings = I(d, "jetLandings"); BestJumpDm = L(d, "jumpDm"); BestCoastRunCs = L(d, "coastCs");
BestFiveStarSeconds = L(d, "fiveStarS");
            Reported = new Dictionary<string, long>();
            if (d.TryGetValue("reported", out var r) && r is Dictionary<string, object> rd)
                foreach (var kv in rd)
                {
                    long v = Num(kv.Value);
                    if (v > 0 && kv.Key.StartsWith("com.phoronomicstudios.neongetaway.", StringComparison.Ordinal)) Reported[kv.Key] = v;
                }
        }

        static long Num(object o)
        {
            switch (o)
            {
                case long l: return l;
                case int i: return i;
                case double x when !double.IsNaN(x) && !double.IsInfinity(x): return (long)Math.Max(long.MinValue / 2, Math.Min(long.MaxValue / 2, x));
                default: return 0;
            }
        }

        static long L(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var o) ? Math.Max(0, Num(o)) : 0;
        static int I(Dictionary<string, object> d, string k) => (int)Math.Min(int.MaxValue, L(d, k));
    }
}
