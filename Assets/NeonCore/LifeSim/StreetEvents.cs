using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum StreetEventKind { StalledCar, PurseSnatcher, LostTourist, VendorDelivery }

    /// <summary>A short thing happening near the player. The game places it (`Spot`, `Goal`, `Target`) and feeds `Step`.</summary>
    public sealed class StreetEvent
    {
        public enum Stage { Active, Carrying, Done, Failed }

        public StreetEventKind Kind;
        public Stage Now = Stage.Active;
        /// <summary>Where it is (the stalled car, the tourist, the vendor's pickup, where the snatch happened).</summary>
        public Vec2 Spot;
        /// <summary>Where to take it (the landmark, the delivery address); unused for the car and the snatcher.</summary>
        public Vec2 Goal;
        public string GoalName;
        public double TimeLeft;
        /// <summary>The stalled car: seconds of pushing done. Others: unused.</summary>
        public double Progress;
        /// <summary>The stalled car's street index or the snatcher's pedestrian id (-1 none).</summary>
        public int Target = -1;
        public int Reward;
        public string Why;

        public bool Over => Now == Stage.Done || Now == Stage.Failed;
        public string Title => StreetEvents.Title(Kind);

        /// <summary>Where the player should head now (for the map ping and the beacon).</summary>
        public Vec2 PingAt(Vec2 target) => Now == Stage.Carrying ? Goal : Kind == StreetEventKind.PurseSnatcher || Kind == StreetEventKind.StalledCar ? target : Spot;
    }

    /// <summary>What the game sees this step, for `StreetEvents.Step`.</summary>
    public struct StreetEventInput
    {
        public Vec2 Player;
        public bool OnFoot;
        /// <summary>Player's speed (points/s) in or out of a car.</summary>
        public double Speed;
        /// <summary>Where the stalled car or the snatcher is now.</summary>
        public Vec2 TargetAt;
        /// <summary>The snatcher has been knocked down / the target is gone.</summary>
        public bool TargetDown, TargetGone;
        /// <summary>The player's car is touching the stalled car.</summary>
        public bool Touching;
    }

    /// <summary>
    /// Round 6 street events: a stalled car to push to the kerb, a bag snatcher to chase down and stop with a punch, a
    /// lost tourist to drive to a landmark, a vendor's order to deliver. One at a time, a short cooldown between them and
    /// a longer one per kind, small rewards, and a time limit (running out just ends it; nothing is lost).
    /// </summary>
    public static class StreetEvents
    {
        public const int KindCount = 4;
        public static readonly StreetEventKind[] AllCases = { StreetEventKind.StalledCar, StreetEventKind.PurseSnatcher, StreetEventKind.LostTourist, StreetEventKind.VendorDelivery };
        /// <summary>Seconds of play between any two events, and before the same kind comes again.</summary>
        public const double Gap = 75, KindGap = 200;
        /// <summary>How often the city rolls for an event, and the chance it happens then.</summary>
        public const double RollEvery = 10, Chance = 0.35;
        public const double PushSeconds = 3.5, PushRange = 90, PushMoved = 60, TouchSpeed = 8;
        public const double PickupRange = 120, PickupSpeed = 40, DropRange = 260, DeliverRange = 110, LostRange = 1500;

        public static string Title(StreetEventKind k)
        {
            switch (k)
            {
                case StreetEventKind.StalledCar: return "Stalled car";
                case StreetEventKind.PurseSnatcher: return "Bag snatcher";
                case StreetEventKind.LostTourist: return "Lost tourist";
                default: return "Vendor delivery";
            }
        }

        public static string Brief(StreetEvent e)
        {
            switch (e.Kind)
            {
                case StreetEventKind.StalledCar: return "A car's died in the lane. Push it to the kerb: stand behind it, or nudge it with your car.";
                case StreetEventKind.PurseSnatcher: return "Someone just grabbed a bag and ran. Catch them and stop them with a punch.";
                case StreetEventKind.LostTourist: return $"A visitor's lost. Pick them up in a car and drop them at {e.GoalName}.";
                default: return $"A vendor needs an order taken to {e.GoalName}. Grab it, then deliver.";
            }
        }

        public static int BaseReward(StreetEventKind k) => k == StreetEventKind.StalledCar ? 90 : k == StreetEventKind.PurseSnatcher ? 140 : k == StreetEventKind.LostTourist ? 110 : 100;
        public static double TimeLimit(StreetEventKind k) => k == StreetEventKind.StalledCar ? 90 : k == StreetEventKind.PurseSnatcher ? 40 : k == StreetEventKind.LostTourist ? 160 : 130;

        /// <summary>Whether a kind may start now (the cooldowns).</summary>
        public static bool Ready(LifeState life, StreetEventKind k, double now) =>
            now - life.EventAny >= Gap && now - life.EventLast[(int)k] >= KindGap;

        /// <summary>The kinds that may start now, in a rolled order (into `into`).</summary>
        public static void ReadyKinds(LifeState life, double now, ref SplitMix64 rng, List<StreetEventKind> into)
        {
            into.Clear();
            foreach (var k in AllCases) if (Ready(life, k, now)) into.Add(k);
            for (int i = into.Count - 1; i > 0; i--)
            {
                int j = LifeRandom.Below(ref rng, i + 1);
                var t = into[i]; into[i] = into[j]; into[j] = t;
            }
        }

        /// <summary>A new event (the game fills in where). The reward grows a little with the distance to the goal.</summary>
        public static StreetEvent Make(StreetEventKind k, Vec2 spot, Vec2 goal, string goalName, int target, double now, LifeState life)
        {
            int reward = BaseReward(k);
            if (k == StreetEventKind.LostTourist || k == StreetEventKind.VendorDelivery)
                reward += (int)Math.Min(80, (goal - spot).Length / 40);
            life.EventAny = now;
            life.EventLast[(int)k] = now;
            return new StreetEvent { Kind = k, Spot = spot, Goal = goal, GoalName = goalName, Target = target, TimeLeft = TimeLimit(k), Reward = reward };
        }

        /// <summary>Advances an event. Returns true when it just finished (done or failed).</summary>
        public static bool Step(StreetEvent e, in StreetEventInput i, double dt)
        {
            if (e.Over) return false;
            e.TimeLeft -= dt;
            switch (e.Kind)
            {
                case StreetEventKind.StalledCar:
                    if (i.TargetGone) return Fail(e, "The car got towed away.");
                    bool pushing = (i.OnFoot && (i.Player - i.TargetAt).Length <= PushRange) || (!i.OnFoot && i.Touching && i.Speed > TouchSpeed);
                    if (pushing) e.Progress += dt;
                    if (e.Progress >= PushSeconds || (i.TargetAt - e.Spot).Length >= PushMoved) e.Now = StreetEvent.Stage.Done;
                    break;
                case StreetEventKind.PurseSnatcher:
                    if (i.TargetDown) e.Now = StreetEvent.Stage.Done;
                    else if (i.TargetGone || (i.Player - i.TargetAt).Length > LostRange) return Fail(e, "They got away.");
                    break;
                case StreetEventKind.LostTourist:
                    if (e.Now == StreetEvent.Stage.Active)
                    {
                        if (!i.OnFoot && (i.Player - e.Spot).Length <= PickupRange && i.Speed < PickupSpeed) e.Now = StreetEvent.Stage.Carrying;
                    }
                    else if (!i.OnFoot && (i.Player - e.Goal).Length <= DropRange) e.Now = StreetEvent.Stage.Done;
                    break;
                default:
                    if (e.Now == StreetEvent.Stage.Active)
                    {
                        if ((i.Player - e.Spot).Length <= DeliverRange) e.Now = StreetEvent.Stage.Carrying;
                    }
                    else if ((i.Player - e.Goal).Length <= DeliverRange) e.Now = StreetEvent.Stage.Done;
                    break;
            }
            if (e.Now == StreetEvent.Stage.Done) return true;
            if (e.TimeLeft <= 0) return Fail(e, "Out of time. Someone else helped.");
            return false;
        }

        static bool Fail(StreetEvent e, string why)
        {
            e.Now = StreetEvent.Stage.Failed;
            e.Why = why;
            return true;
        }

        /// <summary>Pays a finished event (a quick finish adds up to 30%) and counts it. Returns the credits.</summary>
        public static int Complete(PlayerProgress p, StreetEvent e, double now)
        {
            if (e.Now != StreetEvent.Stage.Done) return 0;
            double quick = Math.Max(0, e.TimeLeft) / TimeLimit(e.Kind);
            int pay = (int)Math.Round(e.Reward * (1 + 0.3 * quick), MidpointRounding.AwayFromZero);
            p.Earn(pay, LedgerCategory.SideHustle, $"Helped out: {Title(e.Kind).ToLowerInvariant()}", now);
            p.Life.EventsDone[(int)e.Kind]++;
            p.Life.EventAny = now;
            p.ReputationXP += 10;
            return pay;
        }

        public static int Done(LifeState life)
        {
            int n = 0;
            foreach (var c in life.EventsDone) n += c;
            return n;
        }
    }
}
