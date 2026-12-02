using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a rival remembers about you.</summary>
    public sealed class RivalMemory
    {
        public int YouWon, TheyWon;
        /// <summary>0..5: how badly they want a rematch (beating them, or knocking them about, raises it).</summary>
        public int Grudge;
        public string LastRoad = "";
        public RivalMemory Clone() => (RivalMemory)MemberwiseClone();
    }

    /// <summary>
    /// Round 10: the player's driving record (Round9State key "race10"): races, wins, ladder points per region, rivals,
    /// best times and drift scores, the State Race and its title, side missions done. Read by the RACING phone app,
    /// Game Center (driver points, sprint / circuit / coast-run times, drift score, State Race won) and the State Race
    /// invitation.
    /// </summary>
    public sealed class RaceRecord : Round9Block
    {
        public const string Key = "race10";

        public int Races, Wins, Podiums, Dnfs;
        public int ChallengesTaken, ChallengesDeclined;
        /// <summary>Net cash from racing (wagers, purses, sponsors, escorts; minus stakes and entry fees lost).</summary>
        public long CashNet;
        public int BiggestWin;
        /// <summary>The player's ladder points per race region (RaceRegions index).</summary>
        public int[] Points = new int[RaceRegions.All.Length];
        /// <summary>NPC racers' ladder point changes from their base (racer id → delta).</summary>
        public Dictionary<string, int> AiDelta = new Dictionary<string, int>();
        public Dictionary<string, RivalMemory> Rivals = new Dictionary<string, RivalMemory>();
        /// <summary>Best times by race id (hundredths of a second): "coastrun", "pass.grizzly", "drag", "sprint.{region}"...</summary>
        public Dictionary<string, long> Bests = new Dictionary<string, long>();
        public long BestDrift;
        public int StateRaceWins, StateRaceEntries, Invites;
        public bool Champion;
        public bool InvitePending;
        public double LastInviteAt = -1e9;
        /// <summary>Side mission id → the day it was done (each id once a day).</summary>
        public Dictionary<string, int> SideDone = new Dictionary<string, int>();
        public int SideMissions;

        public static RaceRecord Of(PlayerProgress p) => Round9State.Of<RaceRecord>(p, Key);

        public int PointsIn(int region) => region >= 0 && region < Points.Length ? Points[region] : 0;

        /// <summary>Driver points for Game Center: every region's ladder points plus 250 per State Race win.</summary>
        public long DriverPoints
        {
            get { long s = 0; for (int i = 0; i < Points.Length; i++) s += Points[i]; return s + StateRaceWins * 250L; }
        }

        public RivalMemory Rival(string id)
        {
            if (!Rivals.TryGetValue(id, out var m)) { m = new RivalMemory(); Rivals[id] = m; }
            return m;
        }

        public int AiPoints(RacerProfile r) => r.BasePoints + (AiDelta.TryGetValue(r.Id, out var d) ? d : 0);

        /// <summary>Keeps a best time (lower is better). Returns true when it's a new best.</summary>
        public bool NoteBest(string id, double seconds)
        {
            if (seconds <= 0 || double.IsInfinity(seconds) || double.IsNaN(seconds)) return false;
            long cs = (long)Math.Round(seconds * 100);
            if (Bests.TryGetValue(id, out var old) && old > 0 && old <= cs) return false;
            Bests[id] = cs;
            return true;
        }

        public override Round9Block CloneBlock()
        {
            var c = (RaceRecord)MemberwiseClone();
            c.Points = (int[])Points.Clone();
            c.AiDelta = new Dictionary<string, int>(AiDelta);
            c.Bests = new Dictionary<string, long>(Bests);
            c.SideDone = new Dictionary<string, int>(SideDone);
            c.Rivals = new Dictionary<string, RivalMemory>();
            foreach (var kv in Rivals) c.Rivals[kv.Key] = kv.Value.Clone();
            return c;
        }

        public override Dictionary<string, object> Encode()
        {
            var pts = new List<object>();
            for (int i = 0; i < Points.Length; i++) pts.Add((long)Points[i]);
            var ai = new Dictionary<string, object>();
            foreach (var kv in AiDelta) ai[kv.Key] = (long)kv.Value;
            var bests = new Dictionary<string, object>();
            foreach (var kv in Bests) bests[kv.Key] = kv.Value;
            var side = new Dictionary<string, object>();
            foreach (var kv in SideDone) side[kv.Key] = (long)kv.Value;
            var rivals = new Dictionary<string, object>();
            foreach (var kv in Rivals)
                rivals[kv.Key] = new Dictionary<string, object>
                {
                    ["you"] = (long)kv.Value.YouWon, ["them"] = (long)kv.Value.TheyWon, ["grudge"] = (long)kv.Value.Grudge, ["road"] = kv.Value.LastRoad ?? "",
                };
            return new Dictionary<string, object>
            {
                ["races"] = (long)Races, ["wins"] = (long)Wins, ["podiums"] = (long)Podiums, ["dnfs"] = (long)Dnfs,
                ["taken"] = (long)ChallengesTaken, ["declined"] = (long)ChallengesDeclined, ["cash"] = CashNet, ["bigWin"] = (long)BiggestWin,
                ["points"] = pts, ["ai"] = ai, ["rivals"] = rivals, ["bests"] = bests, ["drift"] = BestDrift,
                ["stateWins"] = (long)StateRaceWins, ["stateEntries"] = (long)StateRaceEntries, ["invites"] = (long)Invites,
                ["champion"] = Champion, ["invitePending"] = InvitePending, ["lastInvite"] = LastInviteAt,
                ["side"] = side, ["sideCount"] = (long)SideMissions,
            };
        }

        public override void Decode(Dictionary<string, object> d)
        {
            if (d == null) return;
            Races = I(d, "races"); Wins = I(d, "wins"); Podiums = I(d, "podiums"); Dnfs = I(d, "dnfs");
            ChallengesTaken = I(d, "taken"); ChallengesDeclined = I(d, "declined"); CashNet = L(d, "cash"); BiggestWin = I(d, "bigWin");
            BestDrift = Math.Max(0, L(d, "drift"));
            StateRaceWins = I(d, "stateWins"); StateRaceEntries = I(d, "stateEntries"); Invites = I(d, "invites");
            Champion = d.TryGetValue("champion", out var ch) && ch is bool cb && cb;
            InvitePending = d.TryGetValue("invitePending", out var ip) && ip is bool ib && ib;
            LastInviteAt = d.TryGetValue("lastInvite", out var li) ? Dbl(li, -1e9) : -1e9;
            SideMissions = I(d, "sideCount");
            Points = new int[RaceRegions.All.Length];
            if (d.TryGetValue("points", out var po) && po is List<object> pl)
                for (int i = 0; i < pl.Count && i < Points.Length; i++) Points[i] = (int)Math.Max(0, Math.Min(1_000_000, Num(pl[i])));
            AiDelta = new Dictionary<string, int>();
            if (d.TryGetValue("ai", out var a) && a is Dictionary<string, object> ad)
                foreach (var kv in ad) if (RaceRoster.ById(kv.Key) != null) AiDelta[kv.Key] = (int)Math.Max(-5000, Math.Min(5000, Num(kv.Value)));
            Bests = new Dictionary<string, long>();
            if (d.TryGetValue("bests", out var b) && b is Dictionary<string, object> bd)
                foreach (var kv in bd) { long v = Num(kv.Value); if (v > 0) Bests[kv.Key] = v; }
            SideDone = new Dictionary<string, int>();
            if (d.TryGetValue("side", out var sd) && sd is Dictionary<string, object> sdd)
                foreach (var kv in sdd) SideDone[kv.Key] = (int)Num(kv.Value);
            Rivals = new Dictionary<string, RivalMemory>();
            if (d.TryGetValue("rivals", out var rv) && rv is Dictionary<string, object> rd)
                foreach (var kv in rd)
                {
                    if (!(kv.Value is Dictionary<string, object> m) || RaceRoster.ById(kv.Key) == null) continue;
                    Rivals[kv.Key] = new RivalMemory
                    {
                        YouWon = I(m, "you"), TheyWon = I(m, "them"), Grudge = Math.Max(0, Math.Min(5, I(m, "grudge"))),
                        LastRoad = m.TryGetValue("road", out var r) && r is string rs ? rs : "",
                    };
                }
        }

        static long Num(object o)
        {
            switch (o)
            {
                case long l: return l;
                case int i: return i;
                case double x when !double.IsNaN(x) && !double.IsInfinity(x): return (long)Math.Round(x);
                default: return 0;
            }
        }

        static double Dbl(object o, double fallback)
        {
            switch (o)
            {
                case double x when !double.IsNaN(x) && !double.IsInfinity(x): return x;
                case long l: return l;
                case int i: return i;
                default: return fallback;
            }
        }

        static long L(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? Num(v) : 0;
        static int I(Dictionary<string, object> d, string k) => (int)Math.Max(0, Math.Min(int.MaxValue, L(d, k)));
    }
}
