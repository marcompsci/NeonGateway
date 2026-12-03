using System;

namespace NeonCore
{
    public enum JackPhase : byte { None, Reacting, Locked, Arguing, Dragging, Aftermath, Over }

    public enum JackOutcome : byte { None, Jacked, Escaped, Dragged, BackedOff, Interrupted }

    public struct JackInput
    {
        public double Dt;
        /// <summary>Metres from the player to the driver's door.</summary>
        public double Metres;
        public bool Armed, Aimed;
        /// <summary>The enter/DEMAND button this step.</summary>
        public bool Demand;
        /// <summary>The car's speed (points per second): a light changing ends a stand-off.</summary>
        public double CarSpeed;
    }

    /// <summary>
    /// Round 10: pulling a driver out (at a light, in traffic, after a crash) as a small state machine. Drivers comply,
    /// lock the doors (until the window goes), floor it, drag you along by the door, argue, leave to come back with a
    /// friend, or chase the car on foot. Escalates with every DEMAND (a gun at the window counts double).
    /// </summary>
    public sealed class Carjack
    {
        public const double ReactSeconds = 0.6, DemandGap = 0.5, DragSeconds = 1.6, LeaveMetres = 8, DriveOffSpeed = 40,
                            RevengeMin = 25, RevengeMax = 40;
        /// <summary>Round 11: how long a locked-doors stand-off lasts before the light changes and they pull away.</summary>
        public const double LockMin = 8, LockMax = 12;

        public JackResist Resist { get; private set; }
        public RobArea Area { get; private set; }
        public bool Dazed { get; private set; }
        public JackPhase Phase { get; private set; }
        public JackOutcome Outcome { get; private set; }
        public int Threat { get; private set; }
        public bool Smashed { get; private set; }
        /// <summary>Seconds until the driver comes back with a friend (BringsFriend; 0 = not coming).</summary>
        public double RevengeIn { get; private set; }
        public bool Chasing { get; private set; }
        /// <summary>Round 11: the stand-off ran out - the light changed and they drove off (FloorIt with no hit).</summary>
        public bool TimedOut { get; private set; }
        /// <summary>Round 11: seconds left before the light changes in a locked stand-off (0 when not locked).</summary>
        public double LockLeft => Phase == JackPhase.Locked ? Math.Max(0, lockLimit - lockClock) : 0;
        public string LastLine { get; private set; }
        public bool Active => Phase != JackPhase.None && Phase != JackPhase.Over;
        /// <summary>The player is hanging on the door.</summary>
        public bool Dragging => Phase == JackPhase.Dragging;

        readonly RobEvent[] events = new RobEvent[6];
        public int EventCount { get; private set; }
        public RobEvent Event(int i) => events[i];

        LineDeck deck;
        double timer, sinceDemand, sinceLine, lockClock, lockLimit;
        bool afterSaid, complained;

        public void Begin(JackResist resist, RobArea area, bool dazed, bool armed, ulong seed)
        {
            Resist = resist; Area = area; Dazed = dazed;
            deck = new LineDeck(seed);
            Phase = JackPhase.Reacting;
            Outcome = JackOutcome.None;
            Threat = 0; Smashed = false; RevengeIn = 0; Chasing = false; TimedOut = false; lockClock = 0; lockLimit = LockMax;
            timer = ReactSeconds; sinceDemand = 9; sinceLine = 0; afterSaid = complained = false;
            EventCount = 0;
            LastLine = null;
            if (dazed) Say(RobLine.CarDazed);
        }

        public void Abort()
        {
            if (!Active) return;
            if (Outcome == JackOutcome.None) Outcome = JackOutcome.Interrupted;
            Phase = JackPhase.Over;
        }

        void Emit(RobEventKind k, string line = null, float amount = 0)
        {
            if (EventCount >= events.Length) return;
            events[EventCount++] = new RobEvent { Kind = k, Line = line, Amount = amount };
        }

        void Say(RobLine k)
        {
            var line = deck.Pick(k);
            LastLine = line;
            sinceLine = 0;
            Emit(RobEventKind.Say, line);
        }

        void Out(RobLine line, JackOutcome o = JackOutcome.Jacked)
        {
            Say(line);
            Emit(RobEventKind.DriverOut);
            Outcome = o;
            Phase = JackPhase.Aftermath;
            timer = 0;
        }

        void Floor()
        {
            Say(RobLine.CarFloor);
            Emit(RobEventKind.FloorIt);
            Outcome = JackOutcome.Escaped;
            Phase = JackPhase.Over;
        }

        public void Step(in JackInput i)
        {
            EventCount = 0;
            if (!Active) return;
            double dt = i.Dt;
            sinceDemand += dt;
            sinceLine += dt;
            bool demand = i.Demand && sinceDemand >= DemandGap;
            if (demand) sinceDemand = 0;
            int push = demand ? (i.Armed && i.Aimed ? 2 : 1) : 0;

            switch (Phase)
            {
                case JackPhase.Reacting:
                    timer -= dt;
                    if (timer > 0 && push == 0) break;
                    Enter(i);
                    break;

                case JackPhase.Locked:
                    if (i.CarSpeed > DriveOffSpeed) { Outcome = JackOutcome.Escaped; Phase = JackPhase.Over; break; }
                    lockClock += dt;
                    if (lockClock >= lockLimit && !Smashed)
                    {
                        // Round 11: the light changes; they pull away (no lurch at the player, just gone).
                        Say(RobLine.CarLockGone);
                        Emit(RobEventKind.FloorIt);
                        TimedOut = true;
                        Outcome = JackOutcome.Escaped;
                        Phase = JackPhase.Over;
                        break;
                    }
                    if (i.Metres > LeaveMetres) { Outcome = JackOutcome.BackedOff; Phase = JackPhase.Over; break; }
                    if (push > 0)
                    {
                        Threat += push;
                        if (Threat < 3) Say(RobLine.CarLock2);
                        else
                        {
                            Smashed = true;
                            Emit(RobEventKind.Smash);
                            if (deck.Roll() < 0.6) Out(RobLine.CarSmash);
                            else Floor();
                        }
                    }
                    else if (sinceLine > 4) Say(Threat >= 2 ? RobLine.CarLock2 : RobLine.CarLock1);
                    break;

                case JackPhase.Arguing:
                    if (i.CarSpeed > DriveOffSpeed) { Outcome = JackOutcome.Escaped; Phase = JackPhase.Over; break; }
                    if (i.Metres > LeaveMetres) { Outcome = JackOutcome.BackedOff; Phase = JackPhase.Over; break; }
                    if (push > 0)
                    {
                        Threat += push;
                        if (Threat < 3) Say(RobLine.CarArgue2);
                        else Out(RobLine.CarArgue3);
                    }
                    else if (sinceLine > 4.5) Say(Threat >= 2 ? RobLine.CarArgue2 : RobLine.CarArgue1);
                    break;

                case JackPhase.Dragging:
                    timer -= dt;
                    if (timer > 0) break;
                    Emit(RobEventKind.Drag, amount: 9);
                    Outcome = JackOutcome.Dragged;
                    Phase = JackPhase.Over;
                    break;

                case JackPhase.Aftermath:
                    timer += dt;
                    if (!afterSaid && timer >= 1.6)
                    {
                        afterSaid = true;
                        Say(Resist == JackResist.ChasesYou ? RobLine.CarChase : RobLine.AfterCar);
                    }
                    if (!complained && timer >= 4.6)
                    {
                        complained = true;
                        if (Resist != JackResist.ChasesYou && deck.Roll() < 0.4) Say(RobLine.AfterComplaint);
                    }
                    if (timer >= 7) Phase = JackPhase.Over;
                    break;
            }
        }

        void Enter(in JackInput i)
        {
            Threat = 1;
            bool gun = i.Armed && i.Aimed;
            switch (Resist)
            {
                case JackResist.Complies:
                    Out(gun ? RobLine.CarFold : RobLine.CarComply);
                    break;
                case JackResist.LocksDoors:
                    Say(RobLine.CarLock1);
                    Lock();
                    break;
                case JackResist.FloorsIt:
                    if (i.CarSpeed < 1 && deck.Roll() < 0.25) { Say(RobLine.CarLock1); Lock(); break; }   // boxed in: locks up instead
                    Floor();
                    break;
                case JackResist.DragsYou:
                    Say(RobLine.CarDrag);
                    Emit(RobEventKind.FloorIt);
                    Phase = JackPhase.Dragging;
                    timer = DragSeconds;
                    break;
                case JackResist.Argues:
                    if (gun) { Threat = 2; Say(RobLine.CarArgue2); }
                    else Say(RobLine.CarArgue1);
                    Phase = JackPhase.Arguing;
                    break;
                case JackResist.BringsFriend:
                    Out(RobLine.CarFriendLeave);
                    RevengeIn = RevengeMin + deck.Roll() * (RevengeMax - RevengeMin);
                    break;
                case JackResist.ChasesYou:
                    Out(gun ? RobLine.CarFold : RobLine.CarComply);
                    Chasing = true;
                    break;
            }
        }

        /// <summary>Doors locked: the stand-off lasts until the light changes (8-12 s).</summary>
        void Lock()
        {
            Phase = JackPhase.Locked;
            lockClock = 0;
            lockLimit = LockMin + deck.Roll() * (LockMax - LockMin);
        }

        /// <summary>A line for the driver while they chase or come back (the game asks when it wants one).</summary>
        public string Shout(RobLine k)
        {
            LastLine = deck.Pick(k);
            return LastLine;
        }
    }
}
