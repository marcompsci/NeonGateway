using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a finished race paid and changed (for the results screen).</summary>
    public sealed class RacePayout
    {
        public int Place, Of;
        /// <summary>Cash credited after the race (stake back + winnings + purse share + sponsor / escort pay).</summary>
        public int CashBack;
        /// <summary>What the player put up at the start (stake + entry fee).</summary>
        public int Staked;
        public int Net => CashBack - Staked;
        public int WagerWon, PurseShare, SponsorPay, EscortPay;
        public int PointsDelta;
        public int RegionRankBefore, RegionRankAfter;
        public bool NewBest;
        public bool SponsorMissed;
        public string SponsorNote;
        public bool Title;
        public readonly List<string> Lines = new List<string>();
    }

    /// <summary>A side mission on today's board.</summary>
    public sealed class SideOffer
    {
        public string Id = "";
        public SideRaceKind Kind;
        public string Title = "", Detail = "";
        public int Pay;
        /// <summary>The RaceMeet anchor it starts from, and the race kind there (sponsor / grudge).</summary>
        public int Meet;
        public RaceKind Race = RaceKind.Sprint;
        public string RivalId;
        public string Sponsor;
        public int MaxHits = -1;
        public int Wager;
        /// <summary>Escort: destination meet anchor index and the client's car.</summary>
        public int ToMeet = -1;
        public VehicleID Client = VehicleID.Seabreeze;
    }

    /// <summary>
    /// Round 10 stakes (phase 24): wagers in in-game cash only (never a pink slip, never real money), purses, status
    /// points on a ladder per region and a state ladder, rivals who remember you, the daily side-mission board (sponsor
    /// runs, grudge matches, escorts across the state), challenge rules and the State Race invitation rule.
    /// </summary>
    public static class RaceStakes
    {
        public static readonly int[] WagerSteps = { 250, 500, 1000, 2500, 5000, 10000, 20000 };
        public static readonly string[] Sponsors = { "Voltline Energy", "Moonrun Coffee", "Gridlock Apparel", "Brightspark Batteries", "Kinetic Kola", "Halo Lubricants" };

        /// <summary>The wager a racer of `skill` offers a player holding `cash`: never more than 40% of it. 0 = can't cover a bet.</summary>
        public static int OfferWager(double skill, int cash)
        {
            int want = 500 + (int)(skill * 6000);
            int cap = (int)(cash * 0.4);
            int best = 0;
            foreach (int w in WagerSteps) if (w <= want && w <= cap) best = w;
            return best;
        }

        /// <summary>The cash a racer puts up at the start: stake + entry fee (escrowed; paid back on settling).</summary>
        public static int StakeOf(RaceDef def) => (def.Stake == RaceStake.Cash ? def.Wager : 0) + def.EntryFee;

        /// <summary>Ladder points for beating a racer (more for a better one, more if they're above you on the ladder).</summary>
        public static int GainFor(RacerProfile beaten, int theirPoints, int myPoints) =>
            (int)Math.Round(14 + 22 * beaten.Skill + (theirPoints > myPoints ? 8 : 0));

        /// <summary>The player's rank (1 = top) on a region ladder.</summary>
        public static int RegionRank(RaceRecord rec, int region)
        {
            int mine = rec.PointsIn(region), rank = 1;
            foreach (var r in RaceRoster.All) if (r.Region == region && rec.AiPoints(r) > mine) rank++;
            return rank;
        }

        /// <summary>The player's state ladder entry: their best region plus 300 per State Race win.</summary>
        public static int StatePoints(RaceRecord rec)
        {
            int best = 0;
            for (int i = 0; i < rec.Points.Length; i++) best = Math.Max(best, rec.Points[i]);
            return best + rec.StateRaceWins * 300;
        }

        public static int StateRank(RaceRecord rec)
        {
            int mine = StatePoints(rec), rank = 1;
            foreach (var r in RaceRoster.All) if (rec.AiPoints(r) > mine) rank++;
            return rank;
        }

        /// <summary>A region's ladder, best first: (name, points, is the player).</summary>
        public static List<(string name, int points, bool you)> Ladder(RaceRecord rec, int region, string playerName)
        {
            var list = new List<(string, int, bool)>();
            foreach (var r in RaceRoster.All) if (r.Region == region) list.Add((r.Display, rec.AiPoints(r), false));
            list.Add((playerName ?? "You", rec.PointsIn(region), true));
            list.Sort((a, b) => b.Item2 != a.Item2 ? b.Item2.CompareTo(a.Item2) : a.Item3.CompareTo(b.Item3));
            return list;
        }

        /// <summary>
        /// Settles a finished (or abandoned) race into the record: cash back, wagers, purse, sponsor or escort pay, ladder
        /// points, rivals, bests, the title. `staked` = what was taken from the player at the start. Pure: the caller credits
        /// <see cref="RacePayout.CashBack"/>.
        /// </summary>
        public static RacePayout Settle(RaceRecord rec, RaceSession s, int staked)
        {
            var def = s.Def;
            var pay = new RacePayout { Staked = staked };
            var me = s.Player;
            bool finished = s.Phase == RacePhase.Finished && !me.Dnf;
            int region = def.Region;
            pay.RegionRankBefore = RegionRank(rec, region);
            rec.Races++;
            if (def.Side == SideRaceKind.Escort)
            {
                if (finished)
                {
                    pay.EscortPay = def.Purse;
                    pay.CashBack = def.Purse + staked;
                    rec.SideMissions++;
                    pay.Lines.Add("Delivered. The client's happy.");
                }
                else { rec.Dnfs++; pay.Lines.Add(s.EndReason ?? "The job's off."); }
                pay.Place = finished ? 1 : 0;
                pay.Of = 1;
                rec.CashNet += pay.Net;
                pay.RegionRankAfter = RegionRank(rec, region);
                return pay;
            }

            int racers = 0;
            for (int i = 0; i < s.Entrants.Count; i++) if (!s.Entrants[i].IsClient && !s.Entrants[i].IsChaser) racers++;
            pay.Of = racers;
            pay.Place = finished ? me.Place : 0;
            if (!finished)
            {
                rec.Dnfs++;
                pay.CashBack = 0;   // a DNF forfeits the stake
                pay.Lines.Add(me.DnfReason ?? s.EndReason ?? "Did not finish");
            }
            else
            {
                if (pay.Place == 1) rec.Wins++;
                if (pay.Place <= 3) rec.Podiums++;
                // Wagers: everyone staked the same; 1st takes 70% of the pot (all of it 1-on-1), 2nd 30%.
                if (def.Stake == RaceStake.Cash && def.Wager > 0)
                {
                    int pot = def.Wager * racers;
                    if (racers <= 2) pay.WagerWon = pay.Place == 1 ? pot : 0;
                    else pay.WagerWon = pay.Place == 1 ? pot * 7 / 10 : pay.Place == 2 ? pot * 3 / 10 : 0;
                }
                if (def.Purse > 0) pay.PurseShare = pay.Place == 1 ? def.Purse * 60 / 100 : pay.Place == 2 ? def.Purse * 25 / 100 : pay.Place == 3 ? def.Purse * 15 / 100 : 0;
                if (def.Side == SideRaceKind.Sponsor || def.SponsorPay > 0)
                {
                    bool clean = def.MaxHits < 0 || s.PlayerHits <= def.MaxHits;
                    if (pay.Place == 1 && clean) { pay.SponsorPay = def.SponsorPay; rec.SideMissions++; pay.SponsorNote = def.Sponsor + " pays up."; }
                    else { pay.SponsorMissed = true; pay.SponsorNote = pay.Place != 1 ? def.Sponsor + " only pays winners." : def.Sponsor + ": too many knocks (" + s.PlayerHits + ")."; }
                }
                if (def.Side == SideRaceKind.Grudge && pay.Place == 1) rec.SideMissions++;
                pay.CashBack = pay.WagerWon + pay.PurseShare + pay.SponsorPay;
            }

            // Ladder points and rivals.
            int mult = def.Stake == RaceStake.Status ? 2 : def.Stake == RaceStake.Fun ? 1 : 1;
            int delta = 0;
            for (int i = 1; i < s.Entrants.Count; i++)
            {
                var e = s.Entrants[i];
                if (e.Profile == null || e.IsClient || e.IsChaser) continue;
                var rival = rec.Rival(e.Profile.Id);
                rival.LastRoad = def.Road ?? "";
                int theirs = rec.AiPoints(e.Profile);
                bool beat = finished && (e.Dnf || me.Place < e.Place);
                if (beat)
                {
                    int g = GainFor(e.Profile, theirs, rec.PointsIn(region)) * mult;
                    delta += g;
                    Bump(rec, e.Profile.Id, -g / 2);
                    rival.YouWon++;
                    rival.Grudge = Math.Min(5, rival.Grudge + 1);
                }
                else
                {
                    delta -= 3 * mult;
                    Bump(rec, e.Profile.Id, 6 * mult);
                    rival.TheyWon++;
                    rival.Grudge = Math.Max(0, rival.Grudge - 1);
                }
            }
            if (def.Kind == RaceKind.StateRace)
            {
                rec.StateRaceEntries++;
                if (finished && pay.Place == 1)
                {
                    rec.StateRaceWins++;
                    rec.Champion = true;
                    pay.Title = true;
                    delta += 150;
                    pay.Lines.Add("Solara's Best Driver.");
                }
            }
            if (region >= 0 && region < rec.Points.Length) rec.Points[region] = Math.Max(0, rec.Points[region] + delta);
            pay.PointsDelta = delta;

            // Bests.
            if (finished)
            {
                if (def.Kind == RaceKind.Drift) { if (me.Score > rec.BestDrift) { rec.BestDrift = (long)me.Score; pay.NewBest = true; } }
                else pay.NewBest = rec.NoteBest(BestId(def), me.FinishTime);
            }
            pay.CashBack = Math.Max(0, pay.CashBack);
            rec.CashNet += pay.Net;
            rec.BiggestWin = Math.Max(rec.BiggestWin, pay.Net);
            pay.RegionRankAfter = RegionRank(rec, region);
            return pay;
        }

        static void Bump(RaceRecord rec, string id, int by)
        {
            rec.AiDelta.TryGetValue(id, out int d);
            rec.AiDelta[id] = Math.Max(-900, Math.Min(2000, d + by));
        }

        /// <summary>The key a race's best time is kept under.</summary>
        public static string BestId(RaceDef def)
        {
            switch (def.Kind)
            {
                case RaceKind.CoastRun: return "coastrun";
                case RaceKind.MountainPass: return def.Id;
                case RaceKind.StateRace: return "staterace";
                case RaceKind.Drag: return "drag";
                default: return def.Kind.ToString().ToLowerInvariant() + "." + RaceRegions.All[Math.Max(0, Math.Min(5, def.Region))].Key + (def.Id == "challenge" ? "" : "." + def.Id);
            }
        }

        // MARK: Challenges

        /// <summary>
        /// Whether a racer may pull alongside now: driving, moving (25%+ of top speed), no race, no wanted stars, a while
        /// since the last offer. `roll` 0..1 is this check's dice; nights are busier.
        /// </summary>
        public static bool ShouldChallenge(bool driving, double speedFrac, bool busy, int stars, double sinceLast, bool night, double roll)
        {
            if (!driving || busy || stars > 0 || speedFrac < 0.25 || sinceLast < 70) return false;
            return roll < (night ? 0.35 : 0.18);
        }

        /// <summary>Who challenges: a racer of the region near the player's car tier (rivals with a grudge first).</summary>
        public static RacerProfile PickChallenger(RaceRecord rec, int region, int playerTier, ulong seed)
        {
            var list = new List<RacerProfile>();
            RaceRoster.OfRegion(region, list);
            RacerProfile best = null;
            double bestScore = double.MaxValue;
            var rng = new SplitMix64(seed);
            foreach (var r in list)
            {
                double score = Math.Abs(RaceRoster.TierOf(r.Spec) - playerTier) + RaceMath.Next01(ref rng) * 1.5;
                if (rec.Rivals.TryGetValue(r.Id, out var m)) score -= m.Grudge * 0.6;
                if (score < bestScore) { bestScore = score; best = r; }
            }
            return best;
        }

        /// <summary>What a challenge is for: cash most of the time (if the player can cover it), else fun or status.</summary>
        public static RaceStake PickStake(double roll, int wager) => wager <= 0 ? (roll < 0.5 ? RaceStake.Fun : RaceStake.Status)
            : roll < 0.6 ? RaceStake.Cash : roll < 0.8 ? RaceStake.Status : RaceStake.Fun;

        // MARK: The State Race invitation

        /// <summary>Top of a region ladder, or top of the Game Center board (`gcRank` == 1; 0 = unknown).</summary>
        public static bool AtTheTop(RaceRecord rec, int gcRank)
        {
            if (gcRank == 1) return true;
            for (int r = 0; r < RaceRegions.All.Length; r++) if (rec.Points[r] > 0 && RegionRank(rec, r) == 1) return true;
            return false;
        }

        /// <summary>
        /// A random call inviting the player to the State Race: only at the top, never during a race, a chase or with the
        /// phone open, at most once every 5 minutes of play (10 after a decline), and then by chance (`roll`).
        /// </summary>
        public static bool ShouldInvite(RaceRecord rec, int gcRank, double now, bool busy, double roll)
        {
            if (busy || rec.InvitePending || !AtTheTop(rec, gcRank)) return false;
            if (now - rec.LastInviteAt < 300) return false;
            return roll < 0.15;
        }

        // MARK: The side-mission board

        /// <summary>Today's three big-money side missions (the same for a day; done ones drop off).</summary>
        public static List<SideOffer> Board(RaceRecord rec, int day, int meets)
        {
            var list = new List<SideOffer>();
            meets = Math.Max(1, meets);
            var rng = new SplitMix64((ulong)(day + 1) * 0x51DEUL);
            // Sponsor run.
            {
                string sponsor = Sponsors[(int)(rng.Next() % (ulong)Sponsors.Length)];
                int meet = (int)(rng.Next() % (ulong)meets);
                var kind = new[] { RaceKind.Sprint, RaceKind.Circuit, RaceKind.Highway, RaceKind.Drag }[(int)(rng.Next() % 4)];
                int hits = 1 + (int)(rng.Next() % 3);
                int pay = 8000 + (int)(rng.Next() % 13) * 1000;
                list.Add(new SideOffer
                {
                    Id = "sponsor." + day, Kind = SideRaceKind.Sponsor, Sponsor = sponsor, Meet = meet, Race = kind, MaxHits = hits, Pay = pay,
                    Title = sponsor + " sponsor run",
                    Detail = $"Win a {RacePlanner.KindName(kind).ToLowerInvariant()} with {hits} knock{(hits == 1 ? "" : "s")} or fewer. Their decals, your driving.",
                });
            }
            // Grudge match: the rival who wants it most.
            {
                string id = null; int g = 1;
                foreach (var kv in rec.Rivals) if (kv.Value.Grudge > g) { g = kv.Value.Grudge; id = kv.Key; }
                var r = id != null ? RaceRoster.ById(id) : null;
                if (r != null)
                {
                    int wager = 5000 + g * 2000;
                    int meet = (int)(rng.Next() % (ulong)meets);
                    list.Add(new SideOffer
                    {
                        Id = "grudge." + day + "." + r.Id, Kind = SideRaceKind.Grudge, RivalId = r.Id, Meet = meet, Race = RaceKind.Sprint, Wager = wager,
                        Pay = wager * 2 + 4000, Title = "Grudge match: " + r.Display,
                        Detail = $"{r.Handle} wants a rematch, one on one, {wager:N0} each and a {4000:N0} side bet from the crowd.",
                    });
                }
            }
            // Escort across the state.
            if (meets > 1)
            {
                int a = (int)(rng.Next() % (ulong)meets);
                int b = (a + 1 + (int)(rng.Next() % (ulong)(meets - 1))) % meets;
                var cars = new[] { VehicleID.Seabreeze, VehicleID.Stormhawk, VehicleID.Tempesta, VehicleID.VoltaraIon };
                var car = cars[(int)(rng.Next() % (ulong)cars.Length)];
                list.Add(new SideOffer
                {
                    Id = "escort." + day, Kind = SideRaceKind.Escort, Meet = a, ToMeet = b, Client = car, Pay = 15000 + (int)(rng.Next() % 16) * 1000,
                    Title = "Escort run", Detail = "A collector's car has to get across the state in one piece. Rival crews want it scratched. Stay close, keep them off it.",
                });
            }
            list.RemoveAll(o => rec.SideDone.TryGetValue(o.Id, out var dd) && dd == day);
            return list;
        }

        /// <summary>Escort pay scales with the road: at least the offer, more for a long trip.</summary>
        public static int EscortPay(SideOffer o, double km) => Math.Max(o.Pay, 5000 + (int)(km * 1200));
    }
}
