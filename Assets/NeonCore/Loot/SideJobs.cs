using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum SideKind
    {
        /// <summary>Pick up a parcel and get it across town before the clock runs out.</summary>
        Delivery,
        /// <summary>Someone's stolen item is at a warehouse: find it and bring it back.</summary>
        Retrieve,
        /// <summary>A client wants a photo of a place: go and take it.</summary>
        Photo,
        /// <summary>Drive a nervous client somewhere without wrecking the car.</summary>
        Escort,
        /// <summary>Put cash on a street race against the clock: win and it comes back doubled.</summary>
        RaceWager,
        /// <summary>Collect a debt by talking, not hurting: any kill fails the job.</summary>
        DebtCollection,
    }

    public enum LegAction { Arrive, Search, Photo, Talk }

    public struct SideLeg
    {
        public Vec2 At;
        public string Place;
        public LegAction Action;
        /// <summary>Must be in a vehicle to count (escort, race).</summary>
        public bool InVehicle;
        public string Line;
    }

    public enum SideStep { Running, LegDone, Done, Failed }

    /// <summary>
    /// Phase 24 side missions: free-play jobs with cash rewards that start at SideMission anchors or from a text. A job is
    /// a list of legs (go there; maybe search, photograph or talk) with optional rules - a clock, a damage limit, a
    /// wager, no kills - and is stepped on plain inputs, allocation-free.
    /// </summary>
    public sealed class SideJob
    {
        public string Id;
        public SideKind Kind;
        public string Client;
        public string Title;
        /// <summary>The text that offers it.</summary>
        public string Text;
        public int Reward;
        /// <summary>Race wagers: what's staked (taken at the start, paid back doubled on a win).</summary>
        public int Wager;
        /// <summary>Seconds for the whole job (0 = none).</summary>
        public double TimeLimit;
        /// <summary>Escorts: the most hull damage the car may take (-1 = no limit).</summary>
        public double MaxDamage = -1;
        public bool NoKills;
        /// <summary>The clock starts once this many legs are done (a delivery's clock starts at the pickup, a race's on the line).</summary>
        public int ClockFromLeg;
        public readonly List<SideLeg> Legs = new List<SideLeg>();

        // Run state.
        public int Leg;
        public double Elapsed;
        public bool Started, Finished, Failed;
        public string FailReason;
        public double DamageAtStart;

        public SideLeg Current => Legs[Math.Min(Leg, Legs.Count - 1)];
        public double TimeLeft => TimeLimit > 0 ? Math.Max(0, TimeLimit - Elapsed) : double.PositiveInfinity;
        public bool NeedsAction => !Finished && !Failed && Current.Action != LegAction.Arrive;
        /// <summary>What finishing pays (a won wager pays the stake back doubled on top of the reward).</summary>
        public int Payout => Reward + Wager * 2;

        public const double ReachMetres = 9;

        public bool InReach(Vec2 player) => (Current.At - player).Length <= ReachMetres * Records.PointsPerMetre;

        /// <summary>Starts it (takes a wager). False if the player can't cover the wager.</summary>
        public bool Start(PlayerProgress p, double damageNow, double now = 0)
        {
            if (Started) return true;
            if (Wager > 0)
            {
                if (p.Credits < Wager) return false;
                p.Credits -= Wager;
                p.Books.Record(-Wager, LedgerCategory.SideHustle, "Race wager: " + Title, now);
            }
            Started = true;
            DamageAtStart = damageNow;
            return true;
        }

        /// <summary>One tick. `kills` is the number of people killed since the last tick (from the combat side).</summary>
        public SideStep Step(double dt, Vec2 player, bool inVehicle, double damage, int kills)
        {
            if (!Started || Finished || Failed) return Finished ? SideStep.Done : Failed ? SideStep.Failed : SideStep.Running;
            if (Leg >= ClockFromLeg) Elapsed += dt;
            if (NoKills && kills > 0) return Fail("Someone got killed. The client wanted it clean.");
            if (TimeLimit > 0 && Elapsed > TimeLimit) return Fail(Kind == SideKind.RaceWager ? "Too slow. The wager's gone." : "Out of time.");
            if (MaxDamage >= 0 && damage - DamageAtStart > MaxDamage) return Fail("Too many knocks: the client got out and walked.");
            var leg = Current;
            if (leg.Action == LegAction.Arrive && InReach(player) && (!leg.InVehicle || inVehicle)) return Advance();
            return SideStep.Running;
        }

        /// <summary>The player used the prompt at a search / photo / talk leg.</summary>
        public SideStep Act(Vec2 player)
        {
            if (!Started || Finished || Failed || Current.Action == LegAction.Arrive || !InReach(player)) return SideStep.Running;
            return Advance();
        }

        SideStep Advance()
        {
            Leg++;
            if (Leg >= Legs.Count) { Finished = true; return SideStep.Done; }
            return SideStep.LegDone;
        }

        SideStep Fail(string why)
        {
            Failed = true;
            FailReason = why;
            return SideStep.Failed;
        }

        /// <summary>Pays a finished job into credits (once). Returns what was paid.</summary>
        public int Collect(PlayerProgress p, LootState s, double now = 0)
        {
            if (!Finished || Reward < 0) return 0;
            int pay = Payout;
            p.Earn(pay, LedgerCategory.SideHustle, "Side job: " + Title, now);
            s.SideJobsDone++;
            Reward = -1;   // collected
            return pay;
        }
    }

    public static class SideJobs
    {
        public const int OffersPerDay = 3;
        static readonly string[] Clients = { "Dez", "Mina", "Old Haskell", "Priya", "Coach Banks", "Lou the florist", "Tamsin", "Big Ray", "Odette", "Kofi" };
        static readonly string[] Parcels = { "a cake for a wedding", "a box of vinyl records", "a lost passport", "a set of keys", "medicine for a neighbour", "a guitar" };
        static readonly string[] Stolen = { "a signed jersey", "grandma's ring", "a laptop full of tax records", "a trophy from the bowling league", "a camera" };
        static readonly AnchorKind[] Destinations = { AnchorKind.House, AnchorKind.Mansion, AnchorKind.Hospital, AnchorKind.Fence, AnchorKind.Overlook, AnchorKind.Junkyard, AnchorKind.GunShop, AnchorKind.Jail };

        static int R(ref SplitMix64 rng, int n) => (int)(rng.Next() % (ulong)Math.Max(1, n));

        static StateAnchor Pick(ref SplitMix64 rng, AnchorKind kind) => StateAnchors.Get(kind, R(ref rng, Math.Max(1, StateAnchors.Count(kind))));

        static StateAnchor Elsewhere(ref SplitMix64 rng, Vec2 from)
        {
            StateAnchor best = default;
            double bestD = -1;
            for (int i = 0; i < 3; i++)
            {
                var a = Pick(ref rng, Destinations[R(ref rng, Destinations.Length)]);
                double d = (a.Position - from).Length;
                if (d > bestD) { bestD = d; best = a; }
            }
            return best;
        }

        static double Metres(Vec2 a, Vec2 b) => (a - b).Length / Records.PointsPerMetre;

        /// <summary>The day's three offers (the same all day in this save; `serial` moves on after each finished job).</summary>
        public static List<SideJob> Board(LootState s, int day, List<SideJob> into = null)
        {
            into ??= new List<SideJob>();
            into.Clear();
            for (int i = 0; i < OffersPerDay; i++) into.Add(Make(s.Seed, day, s.SideSerial + i));
            return into;
        }

        /// <summary>One job, drawn from the seed (pure).</summary>
        public static SideJob Make(ulong seed, int day, int serial)
        {
            var rng = new SplitMix64(Safes.Mix(seed, "side." + day, serial));
            var kind = (SideKind)R(ref rng, 6);
            var start = Pick(ref rng, AnchorKind.SideMission);
            var job = new SideJob { Id = $"side.{day}.{serial}", Kind = kind, Client = Clients[R(ref rng, Clients.Length)] };
            void Leg(StateAnchor a, LegAction act, string line, bool car = false) =>
                job.Legs.Add(new SideLeg { At = a.Position, Place = a.Name, Action = act, Line = line, InVehicle = car });
            switch (kind)
            {
                case SideKind.Delivery:
                {
                    var to = Elsewhere(ref rng, start.Position);
                    string what = Parcels[R(ref rng, Parcels.Length)];
                    double m = Metres(start.Position, to.Position);
                    job.Title = "Delivery: " + what;
                    job.TimeLimit = Math.Round(30 + m / 16.0 * 1.5);
                    job.ClockFromLeg = 1;
                    job.Reward = 600 + (int)(m * 1.2) / 10 * 10;
                    job.Text = $"{job.Client}: Can you run {what} from {start.Name} to the {to.Name}? You'll have {job.TimeLimit:0} s once it's in your hands.";
                    Leg(start, LegAction.Search, "Pick up the parcel");
                    Leg(to, LegAction.Arrive, "Deliver it");
                    break;
                }
                case SideKind.Retrieve:
                {
                    var wh = Pick(ref rng, AnchorKind.Warehouse);
                    string what = Stolen[R(ref rng, Stolen.Length)];
                    job.Title = "Retrieve " + what;
                    job.Reward = 1_400 + R(ref rng, 12) * 100;
                    job.Text = $"{job.Client}: Somebody lifted {what} and stashed it at the {wh.Name}. Bring it back to me at {start.Name}?";
                    Leg(wh, LegAction.Search, "Find " + what);
                    Leg(start, LegAction.Arrive, "Bring it back");
                    break;
                }
                case SideKind.Photo:
                {
                    var spot = Pick(ref rng, R(ref rng, 2) == 0 ? AnchorKind.Overlook : AnchorKind.Mansion);
                    job.Title = "Photo job: the " + spot.Name;
                    job.Reward = 700 + R(ref rng, 8) * 100;
                    job.Text = $"{job.Client}: Need a clean shot of the {spot.Name} for a client's brochure. Just stand where it looks good and take it.";
                    Leg(spot, LegAction.Photo, "Take the photo");
                    break;
                }
                case SideKind.Escort:
                {
                    var to = Elsewhere(ref rng, start.Position);
                    job.Title = "Escort " + job.Client;
                    job.MaxDamage = 2;
                    job.Reward = 1_000 + (int)(Metres(start.Position, to.Position) * 1.5) / 10 * 10;
                    job.Text = $"{job.Client}: I need a ride to the {to.Name} and I hate bumpy drivers. Pick me up at {start.Name}.";
                    Leg(start, LegAction.Arrive, "Pick up " + job.Client, true);
                    Leg(to, LegAction.Arrive, "Drop " + job.Client + " off gently", true);
                    break;
                }
                case SideKind.RaceWager:
                {
                    job.Title = "Street race wager";
                    job.Wager = (2 + R(ref rng, 5)) * 500;
                    job.Reward = 0;
                    var a = Elsewhere(ref rng, start.Position);
                    var b = Elsewhere(ref rng, a.Position);
                    double m = Metres(start.Position, a.Position) + Metres(a.Position, b.Position) + Metres(b.Position, start.Position);
                    job.TimeLimit = Math.Round(m / 24.0 * 1.35 + 20);
                    job.ClockFromLeg = 1;
                    job.Text = $"{job.Client}: Race you. {Ui(job.Wager)} says you can't hit the {a.Name}, the {b.Name} and back to {start.Name} in {job.TimeLimit:0} s.";
                    Leg(start, LegAction.Arrive, "Line up at the start", true);
                    Leg(a, LegAction.Arrive, "Checkpoint: " + a.Name, true);
                    Leg(b, LegAction.Arrive, "Checkpoint: " + b.Name, true);
                    Leg(start, LegAction.Arrive, "Back to the finish", true);
                    break;
                }
                default:
                {
                    var house = Pick(ref rng, AnchorKind.House);
                    job.Title = "Collect a debt";
                    job.NoKills = true;
                    job.Reward = 1_200 + R(ref rng, 14) * 100;
                    job.Text = $"{job.Client}: My cousin at the {house.Name} owes me. Talk him round - nobody gets hurt, you hear? Bring it to {start.Name}.";
                    Leg(house, LegAction.Talk, "Talk him into paying");
                    Leg(start, LegAction.Arrive, "Bring the money back");
                    break;
                }
            }
            return job;
        }

        static string Ui(int n) => "¢" + n.ToString("N0");
    }
}
