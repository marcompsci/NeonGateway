using System;

namespace NeonCore
{
    /// <summary>What a robbery moment asks the game to do.</summary>
    public enum RobEventKind : byte
    {
        /// <summary>The person says `Line` (a speech bubble).</summary>
        Say,
        /// <summary>Handed over `Cash` and `Packages` (`Fake`: a decoy - worth nothing).</summary>
        HandOver,
        /// <summary>They run for it.</summary>
        Bolt,
        /// <summary>A punch that lands on the player (`Amount` damage).</summary>
        Punch,
        /// <summary>A swing with what they pulled (`Amount` damage).</summary>
        Swing,
        /// <summary>A scream: people nearby scatter.</summary>
        Scream,
        /// <summary>Someone reports it: start the police clock.</summary>
        CallPolice,
        /// <summary>A crew member calls their crew: the hood turns on the player (the firefight takes over).</summary>
        CallCrew,
        /// <summary>Car: the driver gets out (the player can take the car).</summary>
        DriverOut,
        /// <summary>Car: the driver floors it.</summary>
        FloorIt,
        /// <summary>Car: the player is dragged along by the door (`Amount` damage when thrown off).</summary>
        Drag,
        /// <summary>Car: the player smashes the window.</summary>
        Smash,
    }

    public struct RobEvent
    {
        public RobEventKind Kind;
        public string Line;
        public int Cash, Packages;
        public bool Fake;
        public float Amount;
    }

    public enum HoldPhase : byte { None, Reacting, Haggling, Stalling, Faking, Bolting, Fighting, Brandishing, Screaming, Aftermath, Over }

    public enum HoldOutcome : byte { None, Robbed, Faked, Escaped, Fought, BackedOff, CrewAlarm, Interrupted }

    /// <summary>The player's side of a hold-up step.</summary>
    public struct HoldInput
    {
        public double Dt;
        /// <summary>Metres between the player and the person.</summary>
        public double Metres;
        /// <summary>A weapon is out; `Aimed`: pointed at this person.</summary>
        public bool Armed, Aimed;
        /// <summary>DEMAND pressed this step.</summary>
        public bool Demand;
        /// <summary>The player hit them this step (a punch or a swing).</summary>
        public bool Hit;
        /// <summary>They're down (knocked over).</summary>
        public bool Down;
    }

    /// <summary>
    /// Round 10: one hold-up on foot, as a small state machine with no allocation per step. The person reacts by their
    /// <see cref="Resist"/> (complies, haggles in instalments, stalls you, hands over a decoy, bolts, fights back, pulls
    /// a weapon, screams), escalates with every threat (DEMAND, or keeping the weapon on them), and yells after you when
    /// it's over. The game reads <see cref="Events"/> after each step.
    /// </summary>
    public sealed class HoldUp
    {
        public const double ReactSeconds = 0.7, DemandGap = 0.6, AimDemandSeconds = 2.6, LeaveMetres = 9, CatchMetres = 1.5,
                            EscapeMetres = 32, BoltSeconds = 12, FightSeconds = 14, PunchReach = 1.5, PunchGap = 1.1,
                            StallCallSeconds = 7, FakeWindow = 2.2;

        public VictimProfile Victim;
        public HoldPhase Phase { get; private set; }
        public HoldOutcome Outcome { get; private set; }
        public int Threat { get; private set; }
        public int TakenCash { get; private set; }
        public int TakenPackages { get; private set; }
        public bool Faked { get; private set; }
        public bool Called { get; private set; }
        public bool Screamed { get; private set; }
        public int Hits { get; private set; }
        /// <summary>The person is swinging right now (0..1 through the punch), -1 not.</summary>
        public float Swing { get; private set; } = -1f;
        public double Clock { get; private set; }
        public bool Active => Phase != HoldPhase.None && Phase != HoldPhase.Over;
        /// <summary>Running away (the game moves them).</summary>
        public bool Running => Phase == HoldPhase.Bolting;
        /// <summary>Coming at the player (the game moves them).</summary>
        public bool Attacking => Phase == HoldPhase.Fighting;
        /// <summary>The last thing they said (for the bubble).</summary>
        public string LastLine { get; private set; }

        readonly RobEvent[] events = new RobEvent[8];
        public int EventCount { get; private set; }
        public RobEvent Event(int i) => events[i];

        LineDeck deck;
        double timer, aimHeld, sinceDemand, sinceLine, fightClock;
        bool armedAtStart, again, aftermathSaid, complained;

        public void Begin(in VictimProfile v, bool armed, bool robbedAgain, ulong seed)
        {
            Victim = v;
            deck = new LineDeck(seed);
            Phase = HoldPhase.Reacting;
            Outcome = HoldOutcome.None;
            Threat = 0; TakenCash = 0; TakenPackages = 0; Hits = 0; Swing = -1f;
            Faked = Called = Screamed = false;
            timer = ReactSeconds; aimHeld = 0; sinceDemand = 9; sinceLine = 0; fightClock = 0; Clock = 0;
            armedAtStart = armed; again = robbedAgain; aftermathSaid = complained = false;
            EventCount = 0;
            LastLine = null;
            if (again) Say(RobLine.RobbedAgain);
            else if (!armed && v.Resist != Resist.Complies) Say(RobLine.UnarmedOpen);
        }

        /// <summary>Stops it where it is (the player was busted, got in a car, the person left the street).</summary>
        public void Abort()
        {
            if (!Active) return;
            if (Outcome == HoldOutcome.None) Outcome = HoldOutcome.Interrupted;
            Phase = HoldPhase.Over;
        }

        /// <summary>A bystander stepped in: someone who was talking or haggling finds their nerve and fights.</summary>
        public bool Embolden()
        {
            if (Phase != HoldPhase.Haggling && Phase != HoldPhase.Stalling && Phase != HoldPhase.Reacting && Phase != HoldPhase.Screaming) return false;
            StartFight();
            return true;
        }

        bool Product => Victim.Goods == RobGoods.Product;
        int Left => Math.Max(0, Victim.Purse - TakenCash);

        void Emit(RobEventKind k, string line = null, int cash = 0, int packages = 0, bool fake = false, float amount = 0)
        {
            if (EventCount >= events.Length) return;
            events[EventCount++] = new RobEvent { Kind = k, Line = line, Cash = cash, Packages = packages, Fake = fake, Amount = amount };
        }

        void Say(RobLine k)
        {
            var line = deck.Pick(k);
            LastLine = line;
            sinceLine = 0;
            Emit(RobEventKind.Say, line);
        }

        /// <summary>Hands over a share (0..1) of what's left; the packages go with the last of the cash.</summary>
        void Hand(double share)
        {
            int cash = share >= 1 ? Left : Math.Min(Left, Math.Max(1, (int)Math.Round(Victim.Purse * share, MidpointRounding.AwayFromZero)));
            int packs = share >= 1 ? Victim.Packages - TakenPackages : 0;
            TakenCash += cash;
            TakenPackages += packs;
            Emit(RobEventKind.HandOver, cash: cash, packages: packs);
        }

        void Finish(HoldOutcome o)
        {
            Outcome = o;
            Phase = HoldPhase.Aftermath;
            timer = 0;
            Swing = -1f;
        }

        void StartFight()
        {
            Say(Product ? RobLine.ProductFight : RobLine.FightStart);
            Phase = HoldPhase.Fighting;
            timer = 0.8;
            fightClock = 0;
        }

        void StartBolt()
        {
            Say(Product ? RobLine.ProductBolt : RobLine.BoltStart);
            Emit(RobEventKind.Bolt);
            Phase = HoldPhase.Bolting;
            timer = 0;
        }

        void Police()
        {
            if (Called || Victim.Kind == VictimKind.CrewMember) return;
            Called = true;
            Emit(RobEventKind.CallPolice);
        }

        /// <summary>One step; read <see cref="Events"/> afterwards.</summary>
        public void Step(in HoldInput i)
        {
            EventCount = 0;
            if (!Active) return;
            double dt = i.Dt;
            Clock += dt;
            sinceDemand += dt;
            sinceLine += dt;
            if (Swing >= 0) { Swing += (float)(dt / 0.45); if (Swing > 1f) Swing = -1f; }

            // Aiming at someone and holding it counts as a demand every few seconds.
            bool demand = i.Demand;
            if (i.Aimed && Phase != HoldPhase.Aftermath) { aimHeld += dt; if (aimHeld >= AimDemandSeconds) { aimHeld = 0; demand = true; } }
            else aimHeld = 0;
            if (demand && sinceDemand < DemandGap) demand = false;
            if (demand) sinceDemand = 0;
            if (i.Hit) Hits++;

            if (Phase == HoldPhase.Aftermath) { Aftermath(i, dt); return; }

            // Knocked over: what's left falls out of their pocket.
            if (i.Down)
            {
                Say(RobLine.FightDown);
                if (Left > 0 || TakenPackages < Victim.Packages) Hand(1);
                Finish(HoldOutcome.Fought);
                aftermathSaid = true;   // no yelling from the ground
                return;
            }

            switch (Phase)
            {
                case HoldPhase.Reacting:
                    timer -= dt;
                    if (timer > 0 && !demand && !i.Hit) break;
                    Enter(i);
                    break;

                case HoldPhase.Haggling:
                    if (i.Hit) { if (Victim.Tough) StartFight(); else { Say(RobLine.FightFold); Hand(1); Finish(HoldOutcome.Robbed); } break; }
                    if (i.Metres > LeaveMetres) { Finish(TakenCash > 0 ? HoldOutcome.Robbed : HoldOutcome.BackedOff); break; }
                    if (!demand) break;
                    Threat++;
                    if (Threat == 2) { Say(Product ? RobLine.ProductProtect2 : RobLine.CashHaggle2); Hand(0.3); }
                    else { Say(Product ? RobLine.ProductProtect3 : RobLine.CashHaggle3); Hand(1); Finish(HoldOutcome.Robbed); }
                    break;

                case HoldPhase.Stalling:
                    timer += dt;
                    if (i.Hit) { if (Victim.Tough) StartFight(); else { Say(RobLine.FightFold); Hand(1); Finish(HoldOutcome.Robbed); } break; }
                    if (i.Metres > LeaveMetres) { Finish(HoldOutcome.BackedOff); break; }
                    // The stall works: someone noticed and called it in.
                    if (timer > StallCallSeconds) Police();
                    if (demand)
                    {
                        Threat++;
                        if (Threat == 2) Say(Product ? RobLine.ProductProtect2 : RobLine.CashStall2);
                        else { Say(Product ? RobLine.ProductProtect3 : RobLine.CashStall3); Hand(1); Finish(HoldOutcome.Robbed); }
                    }
                    else if (sinceLine > 3.6) Say(Threat >= 2 ? (Product ? RobLine.ProductProtect2 : RobLine.CashStall2) : (Product ? RobLine.ProductProtect1 : RobLine.CashStall1));
                    break;

                case HoldPhase.Faking:
                    timer -= dt;
                    if (demand || i.Hit)
                    {
                        Say(RobLine.FakeCaught);
                        Hand(1);
                        Finish(HoldOutcome.Robbed);
                        break;
                    }
                    if (timer > 0) break;
                    Faked = true;
                    Say(Product ? RobLine.ProductFakeReveal : RobLine.FakeReveal);
                    Emit(RobEventKind.Bolt);
                    Phase = HoldPhase.Bolting;
                    timer = 0;
                    break;

                case HoldPhase.Bolting:
                    timer += dt;
                    if (i.Metres < CatchMetres && timer > 0.4)
                    {
                        Say(RobLine.BoltCaught);
                        Hand(1);
                        Finish(HoldOutcome.Robbed);
                        break;
                    }
                    if (i.Metres > EscapeMetres || timer > BoltSeconds) Finish(Faked ? HoldOutcome.Faked : HoldOutcome.Escaped);
                    break;

                case HoldPhase.Fighting:
                    fightClock += dt;
                    timer -= dt;
                    // A gun in their face (or a beating) settles it.
                    if ((demand && i.Aimed) || Hits >= 3)
                    {
                        Say(RobLine.FightFold);
                        Hand(1);
                        Finish(HoldOutcome.Robbed);
                        break;
                    }
                    if (i.Metres < PunchReach && timer <= 0)
                    {
                        timer = PunchGap;
                        Swing = 0f;
                        Emit(RobEventKind.Punch, amount: Victim.Tough ? 8 : 5);
                        if (sinceLine > 2.2) Say(RobLine.FightPunch);
                    }
                    if (fightClock > FightSeconds || i.Metres > LeaveMetres * 2.5) Finish(HoldOutcome.Fought);
                    break;

                case HoldPhase.Brandishing:
                    timer += dt;
                    if (i.Metres > 6) { Finish(HoldOutcome.BackedOff); break; }
                    if (demand || i.Hit)
                    {
                        Threat++;
                        // Staring down a gun with a tyre iron: about half think better of it.
                        if (i.Aimed && Threat >= 2 && deck.Roll() < 0.5)
                        {
                            Say(RobLine.FightFold);
                            Hand(1);
                            Finish(HoldOutcome.Robbed);
                            break;
                        }
                        Say(RobLine.BrandishSwing);
                        Swing = 0f;
                        Emit(RobEventKind.Swing, amount: 14);
                        Phase = HoldPhase.Fighting;
                        timer = PunchGap;
                        fightClock = 0;
                        break;
                    }
                    if (timer > 6) Finish(HoldOutcome.BackedOff);
                    else if (sinceLine > 3) Say(RobLine.BrandishWarn);
                    break;

                case HoldPhase.Screaming:
                    timer -= dt;
                    if (timer > 0 && !demand) break;
                    if (i.Armed && (i.Aimed || demand))
                    {
                        Say(RobLine.ScreamGive);
                        Hand(0.6);
                        Finish(HoldOutcome.Robbed);
                    }
                    else StartBolt();
                    break;
            }
        }

        /// <summary>The end of the reaction: what this person does.</summary>
        void Enter(in HoldInput i)
        {
            Threat = 1;
            switch (Victim.Resist)
            {
                case Resist.Complies:
                    Say(Product ? RobLine.ProductComply : RobLine.CashComply);
                    Hand(1);
                    Finish(HoldOutcome.Robbed);
                    break;
                case Resist.Haggles:
                    Say(Product ? RobLine.ProductProtect1 : RobLine.CashHaggle1);
                    if (!Product) Hand(0.1);
                    Phase = HoldPhase.Haggling;
                    break;
                case Resist.Stalls:
                    Say(Product ? RobLine.ProductProtect1 : RobLine.CashStall1);
                    Phase = HoldPhase.Stalling;
                    timer = 0;
                    break;
                case Resist.FakeWallet:
                    Say(RobLine.FakeHandOver);
                    Emit(RobEventKind.HandOver, fake: true);
                    Phase = HoldPhase.Faking;
                    timer = FakeWindow;
                    break;
                case Resist.Bolts:
                    StartBolt();
                    break;
                case Resist.FightsBack:
                    StartFight();
                    break;
                case Resist.PullsWeapon:
                    if (Victim.Kind == VictimKind.CrewMember)
                    {
                        Say(RobLine.ProductWeapon);
                        Emit(RobEventKind.CallCrew);
                        Outcome = HoldOutcome.CrewAlarm;
                        Phase = HoldPhase.Over;
                    }
                    else
                    {
                        Say(RobLine.BrandishWarn);
                        Phase = HoldPhase.Brandishing;
                        timer = 0;
                    }
                    break;
                case Resist.Screams:
                    Say(RobLine.Scream);
                    Screamed = true;
                    Emit(RobEventKind.Scream);
                    Police();
                    Phase = HoldPhase.Screaming;
                    timer = 1.6;
                    break;
            }
        }

        void Aftermath(in HoldInput i, double dt)
        {
            timer += dt;
            if (!aftermathSaid && timer >= 1.1)
            {
                aftermathSaid = true;
                var k = Outcome == HoldOutcome.Escaped ? RobLine.AfterBolted
                      : Outcome == HoldOutcome.Faked ? RobLine.AfterBolted
                      : Product ? RobLine.AfterProduct : RobLine.AfterCash;
                if (Outcome != HoldOutcome.BackedOff || TakenCash > 0) Say(k);
                // Robbed and still standing: someone reports it (unless it's a crew's own business).
                if (Outcome == HoldOutcome.Robbed || Outcome == HoldOutcome.Fought) Police();
            }
            if (!complained && timer >= 4.2)
            {
                complained = true;
                if (Outcome != HoldOutcome.Fought && Victim.Kind != VictimKind.CrewMember && deck.Roll() < 0.5) Say(RobLine.AfterComplaint);
            }
            if (timer >= 7) Phase = HoldPhase.Over;
        }
    }
}
