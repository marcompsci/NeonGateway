using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 robbery in the street (phases 6-9). Hold-ups on foot: aim at someone (or walk up and ROB them) and they
    /// react the way they're built - comply, haggle in instalments, stall you, hand over a decoy, bolt, fight back, pull a
    /// tyre iron (tough people) or call their crew (crew members), scream for help - with a speech bubble for every line,
    /// escalating as you DEMAND or keep the weapon on them, and yelling after you when it's over. Bystanders film,
    /// step in or scatter. Carjacks: the enter button at a traffic car's door starts a stand-off with the driver (locked
    /// doors and a window to smash, flooring it, dragging you along, arguing, coming back later with a friend, chasing
    /// the car). Cash goes into the carried loot (lost on death or bust, kept once stored at home), packages into
    /// combat's product, a valuable car becomes the loot system's stolen car, witnesses start a police clock whose
    /// length depends on the area, crews remember. Nothing during a job it would break. No allocation per frame.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public RobberyState RobSave => RobberyState.Of(Session.Progress);
        public HoldUp HoldUp10 { get; private set; }
        public Carjack Jack { get; private set; }
        public RobberySpeech Speech { get; private set; }
        public int HoldPedId => holdPed;
        public int HoldCrewSlot => holdSlot;
        public RobArea HoldArea => holdArea;
        public int JackVehicle => jackVehicle;
        public float PoliceClock => policeLeft;
        public bool PoliceFilmed => robFilmed;
        public int BystandersActive { get { int n = 0; for (int i = 0; i < byId.Length; i++) if (byId[i] >= 0) n++; return n; } }
        public int RobActorsActive { get { int n = 0; for (int i = 0; i < actors.Length; i++) if (actors[i].Role != ActorRole.None) n++; return n; } }
        public bool Dragged => dragLeft > 0f;
        public static bool MeasureRobberyAlloc;
        public static long RobberyAllocBytes;

        const int VictimKey = 1, DriverKey = 2, ByKey0 = 10, ActorKey0 = 20;
        const double HoldReachMetres = 14, RobReachMetres = 2.2;

        City robCity;
        ulong robSeed;
        List<StateAnchor> robHoods = new List<StateAnchor>(), robMansions = new List<StateAnchor>();
        float robAnchorClock, aimOnPerson, holdSpeed, robClock;
        int aimPerson = int.MinValue;
        bool robDemand, robStruck, holdSettled, holdFakedSeen, robFilmed;
        // The person held up: a pedestrian id, or a firefight slot (a crew member).
        int holdPed = -1, holdSlot = -1, holdSlotId, holdPersonId;
        Vec2 holdSpot;
        double holdHeading;
        RobArea holdArea;
        int holdCrew = -1;
        WeaponProps holdProps;
        HumanView holdPropsOn;
        // Bystanders.
        readonly int[] byId = { -1, -1 };
        readonly BystanderAct[] byAct = new BystanderAct[2];
        readonly float[] byT = new float[2];
        readonly Vec2[] bySpot = new Vec2[2];
        readonly bool[] bySaid = new bool[2], byGone = new bool[2];
        // The carjack.
        int jackVehicle = -1, jackAllowEnter = -1, jackDriverLook;
        float jackAllowClock;
        Vec2 jackPos;
        double jackHeading;
        bool jackDemand, jackPinned;
        float dragLeft;
        // Police clock.
        float policeLeft = -1f;
        Vec2 policeScene;
        bool policeScreamed;
        // Revenge (a driver back with a friend).
        float revengeLeft = -1f;
        int revengeLook, revengeTries;

        enum ActorRole : byte { None, Driver, Chaser, Brawler }

        struct RobActor
        {
            public ActorRole Role;
            public HumanView View;
            public int Look;
            public Vec2 Pos;
            public double Heading;
            public float Life, Say, Swing, PunchT, Speed;
            public int Hits;
            public bool Leaving, Down;
        }

        readonly RobActor[] actors = new RobActor[4];
        LineDeck actorDeck = new LineDeck(0xAC70);

        void InitRobbery()
        {
            HoldUp10 = new HoldUp();
            Jack = new Carjack();
            Speech = new RobberySpeech(transform);
        }

        void RobReset()
        {
            robCity = City;
            if (HoldUp10.Active) HoldUp10.Abort();
            if (Jack.Active) Jack.Abort();
            ReleaseHold();
            jackVehicle = -1; jackAllowEnter = -1; jackPinned = false; dragLeft = 0f;
            policeLeft = -1f; revengeLeft = -1f;
            for (int i = 0; i < actors.Length; i++) ReleaseActor(i);
            Speech.Clear();
            robAnchorClock = 0f;
            ResetGlass11();   // round 11
        }

        // ------------------------------------------------------------ the tick (GameFeatures.FeaturesTick)

        void RobberyTick10(float dt)
        {
            if (City == null || Session?.Progress == null) return;
            if (HoldUp10 == null) InitRobbery();
            long a0 = MeasureRobberyAlloc ? System.GC.GetAllocatedBytesForCurrentThread() : 0;
            RobberyTickInner(dt);
            if (MeasureRobberyAlloc) RobberyAllocBytes += System.GC.GetAllocatedBytesForCurrentThread() - a0;
        }

        void RobberyTickInner(float dt)
        {
            if (!ReferenceEquals(robCity, City)) RobReset();
            if (State != Mode.Playing) { if (HoldUp10.Active || Jack.Active || RobActorsActive > 0) RobReset(); return; }
            if (Frozen || Recovering > 0f || dt <= 0f) { robDemand = robStruck = jackDemand = false; return; }
            robClock += dt;
            robAnchorClock -= dt;
            if (robAnchorClock <= 0f && !HoldUp10.Active && !Jack.Active)
            {
                robAnchorClock = 30f;
                robHoods = StateAnchors.All(AnchorKind.Hood);
                robMansions = StateAnchors.All(AnchorKind.Mansion);
                robSeed = Loot9.Seed;
            }
            string blocked = RobberyBlockedReason;
            if (blocked != null && (HoldUp10.Active || Jack.Active))
            {
                HoldUp10.Abort(); ReleaseHold();
                if (Jack.Active) { Jack.Abort(); EndJack(); }
            }
            if (!City.IsOnFoot && HoldUp10.Active && holdSlot < 0) { HoldUp10.Abort(); ReleaseHold(); }

            // Aiming at someone starts a hold-up (a beat of aim, so sweeping past people doesn't).
            if (blocked == null && !HoldUp10.Active && !Jack.Active && Drawn && Aiming && City.IsOnFoot && Session.Now - RobSave.LastAt > RobberyRules.GlobalCooldown)
            {
                int who = AimedPerson(out bool crew);
                if (who != int.MinValue && who == aimPerson) aimOnPerson += dt;
                else { aimPerson = who; aimOnPerson = 0f; }
                if (who != int.MinValue && aimOnPerson > 0.35f) { aimOnPerson = 0f; if (crew) BeginHoldCrew(who); else BeginHold(who); }
            }
            else { aimPerson = int.MinValue; aimOnPerson = 0f; }

            if (HoldUp10.Active) StepHold(dt);
            else if (holdPed >= 0 || holdSlot >= 0) ReleaseHold();
            if (Jack.Active || dragLeft > 0f) StepJack(dt);
            StepActors(dt);
            StepRobPolice(dt);
            StepRevenge(dt);
            robDemand = robStruck = jackDemand = false;
        }

        /// <summary>Why a robbery can't start right now (null = it can).</summary>
        public string RobberyBlockedReason
        {
            get
            {
                var sj = SideJobNow;
                var b = new RobberyRules.Busy
                {
                    Mission = Missions != null && Missions.Active,
                    CrewJob = CrewJobActive,
                    SideJob = sj != null && sj.Started && !sj.Finished && !sj.Failed,
                    Rideshare = Ride != null && Ride.Now != RideShift.Stage.Offline,
                    Race = FinalsRunning,
                    Flying = Flying,
                    OnWater = OnWater,
                    Indoors = Indoors,
                    LootRoom = InLootRoom,
                    Phone = Phone != null && Phone.IsOpen,
                };
                return RobberyRules.Blocked(b);
            }
        }

        // ------------------------------------------------------------ who's in the sights

        /// <summary>The world yaw from the camera to a sim point (Unity degrees) - the same frame as the aim's yaw.</summary>
        float YawToSim(Vec2 at)
        {
            var d = Units.ToWorld(at, 1.25f) - Camera.Cam.transform.position;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        bool AimedAtSim(Vec2 at, double metres)
        {
            if (!Drawn || !Aiming || metres > HoldReachMetres || metres < 0.2) return false;
            float cone = Mathf.Atan2(0.55f, (float)metres) * Mathf.Rad2Deg + 5f;
            return Mathf.Abs(Mathf.DeltaAngle(AimYaw, YawToSim(at))) < cone;
        }

        /// <summary>The person in the aim: a pedestrian id, or a crew member's firefight slot (`crew`). MinValue: none.</summary>
        int AimedPerson(out bool crew)
        {
            crew = false;
            var me = City.Foot.Position;
            int best = int.MinValue;
            float bestErr = 999f;
            var people_ = City.Crowd.People;
            for (int i = 0; i < people_.Count; i++)
            {
                var p = people_[i];
                if (!p.IsOut || p.Mode == PedestrianMode.Down || p.Errand == PedestrianErrand.Riding || p.Errand == PedestrianErrand.Boarding) continue;
                double m = (p.Position - me).Length / Units.PointsPerMetre;
                if (m > HoldReachMetres || m < 0.3) continue;
                float err = Mathf.Abs(Mathf.DeltaAngle(AimYaw, YawToSim(p.Position)));
                float cone = Mathf.Atan2(0.55f, (float)m) * Mathf.Rad2Deg + 5f;
                if (err < cone && err < bestErr && PatrolBrain.LineOfSight(me, p.Position, City.District)) { bestErr = err; best = p.Id; }
            }
            for (int i = 0; i < Fight.Count; i++)
            {
                ref var h = ref Fight.H[i];
                if (!h.Used || h.IsDown || h.IsPolice || h.Team >= Crews.All.Length || Fight.HostileToPlayer[h.Team]) continue;
                double m = (h.Position - me).Length / Units.PointsPerMetre;
                if (m > HoldReachMetres || m < 0.3) continue;
                float err = Mathf.Abs(Mathf.DeltaAngle(AimYaw, YawToSim(h.Position)));
                float cone = Mathf.Atan2(0.55f, (float)m) * Mathf.Rad2Deg + 5f;
                if (err < cone && err < bestErr) { bestErr = err; best = i; crew = true; }
            }
            return best;
        }

        /// <summary>The nearest pedestrian within reach in front of the player (for ROB without aiming). -1: none.</summary>
        int PersonInReach()
        {
            var me = City.Foot.Position;
            var fwd = Vec2.Unit(City.Foot.Heading);
            int best = -1; double bd = RobReachMetres * Units.PointsPerMetre;
            var people_ = City.Crowd.People;
            for (int i = 0; i < people_.Count; i++)
            {
                var p = people_[i];
                if (!p.IsOut || p.Mode == PedestrianMode.Down || p.Errand == PedestrianErrand.Riding || p.Errand == PedestrianErrand.Boarding) continue;
                var d = p.Position - me;
                double len = d.Length;
                if (len > bd || len < 1) continue;
                if (d.Dot(fwd) / len < 0.2) continue;
                bd = len; best = p.Id;
            }
            return best;
        }

        int PedIndex(int id)
        {
            var people_ = City.Crowd.People;
            for (int i = 0; i < people_.Count; i++) if (people_[i].Id == id) return i;
            return -1;
        }

        // ------------------------------------------------------------ starting a hold-up

        RobArea AreaHere(Vec2 p) => RobberyRules.AreaAt(p, robHoods, robMansions, District.PortAurora.Bounds);

        void BeginHold(int pedId, Resist? force = null)
        {
            int idx = PedIndex(pedId);
            if (idx < 0) return;
            var p = City.Crowd.People[idx];
            holdPed = pedId; holdSlot = -1;
            holdSpot = p.Position;
            holdArea = AreaHere(p.Position);
            int hood = Crews.HoodAt(robHoods, p.Position);
            holdCrew = hood >= 0 ? Crews.ForHood(hood).Index : -1;
            holdPersonId = pedId;
            StartHold(VictimKind.Pedestrian, force);
            // They stop where they are: no more walking, crossing or bus errands.
            p.Mode = PedestrianMode.Walk; p.Timer = 0; p.Errand = PedestrianErrand.None; p.Crosswalk = -1; p.Target = p.Position;
            City.Crowd.People[idx] = p;
            PickBystanders();
        }

        void BeginHoldCrew(int slot, Resist? force = null)
        {
            ref var h = ref Fight.H[slot];
            holdSlot = slot; holdSlotId = h.Id; holdPed = -1;
            holdSpot = h.Position;
            holdArea = RobArea.Hood;
            holdCrew = h.Team;
            holdPersonId = 100_000 + h.Id;
            StartHold(VictimKind.CrewMember, force);
        }

        void StartHold(VictimKind kind, Resist? force)
        {
            var s = RobSave;
            double now = Session.Now;
            bool armed = Drawn && Aiming;
            var v = RobberyRules.Profile(robSeed, holdPersonId, kind, holdArea, armed, RobberyRules.Wary(s, holdArea, now), holdCrew);
            if (force is Resist r) v.Resist = r;
            bool again = s.RobbedLately(holdPersonId, now);
            if (again) { v.Purse = Mathf.Min(v.Purse, 6); v.Packages = 0; v.Goods = RobGoods.Cash; }
            HoldUp10.Begin(v, armed, again, RobberyRules.PersonSeed(robSeed ^ (ulong)s.HoldUps, holdPersonId, kind));
            s.HoldUps++;
            s.LastAt = now;
            holdSettled = false; holdFakedSeen = false; robFilmed = false; policeScreamed = false;
            holdHeading = System.Math.Atan2(City.Foot.Position.Y - holdSpot.Y, City.Foot.Position.X - holdSpot.X);
            holdSpeed = 0f;
            Haptics.Selection();
            ApplyHoldEvents();
        }

        void PickBystanders()
        {
            for (int n = 0; n < 2; n++) { byId[n] = -1; bySaid[n] = false; byGone[n] = false; byT[n] = 0f; }
            var people_ = City.Crowd.People;
            ulong seed = RobberyRules.PersonSeed(robSeed, holdPersonId, VictimKind.Pedestrian) ^ (ulong)RobSave.HoldUps;
            int n2 = 0;
            for (int i = 0; i < people_.Count && n2 < 2; i++)
            {
                var p = people_[i];
                if (p.Id == holdPed || !p.IsOut || p.Mode != PedestrianMode.Walk || p.Errand == PedestrianErrand.Riding || p.Errand == PedestrianErrand.Boarding) continue;
                if ((p.Position - holdSpot).Length > 16 * Units.PointsPerMetre) continue;
                var act = RobberyRules.Bystander(seed, holdArea, n2);
                if (act == BystanderAct.None) { n2++; continue; }
                byId[n2] = p.Id; byAct[n2] = act; bySpot[n2] = p.Position;
                if (act == BystanderAct.Flees)
                {
                    p.Mode = PedestrianMode.Flee; p.Timer = 6; p.Target = holdSpot; p.Errand = PedestrianErrand.None; p.Crosswalk = -1;
                    people_[i] = p;
                    byGone[n2] = true;
                }
                n2++;
            }
        }

        // ------------------------------------------------------------ stepping a hold-up

        void StepHold(float dt)
        {
            var me = City.Foot.Position;
            int idx = -1;
            bool down = false;
            if (holdSlot >= 0)
            {
                if (holdSlot >= Fight.Count || !Fight.H[holdSlot].Used || Fight.H[holdSlot].Id != holdSlotId) { HoldUp10.Abort(); ReleaseHold(); return; }
                down = Fight.H[holdSlot].IsDown;
            }
            else
            {
                idx = PedIndex(holdPed);
                if (idx < 0) { HoldUp10.Abort(); ReleaseHold(); return; }
                down = City.Crowd.People[idx].Mode == PedestrianMode.Down;
            }
            double metres = (holdSpot - me).Length / Units.PointsPerMetre;
            bool struck = robStruck && metres < 2.0;
            var input = new HoldInput
            {
                Dt = dt, Metres = metres, Armed = Drawn, Aimed = AimedAtSim(holdSpot, metres), Demand = robDemand, Hit = struck, Down = down,
            };
            HoldUp10.Step(input);
            ApplyHoldEvents();
            if (HoldUp10.Faked && !holdFakedSeen) { holdFakedSeen = true; Hud.Toast(Loc.T("DECOY: the wallet was a fake"), Ui.Sunset); }
            if (!holdSettled && (HoldUp10.Phase == HoldPhase.Aftermath || HoldUp10.Phase == HoldPhase.Over)) SettleHold();
            if (HoldUp10.Outcome == HoldOutcome.CrewAlarm) { ReleaseHold(); return; }
            MoveVictim(dt, idx, down);
            StepBystanders(dt);
            if (!HoldUp10.Active) ReleaseHold();
        }

        void ApplyHoldEvents()
        {
            for (int k = 0; k < HoldUp10.EventCount; k++)
            {
                var e = HoldUp10.Event(k);
                switch (e.Kind)
                {
                    case RobEventKind.Say:
                        Speech.Say(VictimKey, VictimView(), Units.ToWorld(holdSpot, 2.05f), e.Line);
                        break;
                    case RobEventKind.HandOver:
                        if (e.Fake) { Audio.Sfx(Cue.Pickup, 0.6f); break; }
                        TakeCash(e.Cash);
                        if (e.Packages > 0 && holdCrew >= 0)
                        {
                            RobberyRules.TakePackages(CombatSave, Crews.All[holdCrew], e.Packages);
                            RobSave.PackagesTaken += e.Packages;
                            Hud.Toast(Loc.F("+{0} packages (sell to their rival's contact)", e.Packages), Ui.Gold);
                        }
                        break;
                    case RobEventKind.Punch:
                    case RobEventKind.Swing:
                        City.Hurt(e.Amount);
                        CombatHud.Hurt(e.Amount);
                        player.Flinch(Units.ToWorld(holdSpot, 1.3f), e.Kind == RobEventKind.Swing ? 0.9f : 0.6f);
                        Haptics.Impact(e.Kind == RobEventKind.Swing ? 0.6f : 0.4f, HapticCategory.Crashes);
                        Audio.Sfx(Cue.PunchHit, e.Kind == RobEventKind.Swing ? 1f : 0.7f);
                        break;
                    case RobEventKind.Scream:
                        City.Crowd.Scare(holdSpot, 30 * Units.PointsPerMetre);
                        RobSave.Screamed++;
                        policeScreamed = true;
                        break;
                    case RobEventKind.CallPolice:
                        StartRobPolice(holdSpot);
                        break;
                    case RobEventKind.CallCrew:
                        if (holdSlot >= 0 && holdSlot < Fight.Count)
                        {
                            int team = Fight.H[holdSlot].Team;
                            var crew = Crews.All[Mathf.Clamp(team, 0, Crews.All.Length - 1)];
                            Crews.Provoke(CombatSave, crew);
                            provoked[crew.Index] = true;
                            Fight.Alarm(team, City.Foot.Position);
                            HoodAlarm.Trigger(Fight.H[holdSlot].Hood, City.Foot.Position);
                            Hud.Toast(Loc.F("{0} are coming for you", crew.Name), Ui.Danger);
                            RobSave.FoughtBack++;
                        }
                        break;
                }
            }
        }

        /// <summary>Cash handed over joins the carried loot (one street-cash bag; lost on death or bust, yours once stored).</summary>
        void TakeCash(int cash)
        {
            if (cash <= 0) return;
            var l = Loot9;
            int at = -1;
            for (int i = 0; i < l.Carried.Count; i++) if (l.Carried[i].Kind == LootKind.CashBag && l.Carried[i].Id == "rob.street") { at = i; break; }
            if (at >= 0) { var it = l.Carried[at]; it.Value += cash; l.Carried[at] = it; }
            else l.Carried.Add(new LootItem(LootKind.CashBag, "rob.street", "Street cash", cash));
            RobSave.CashTaken += cash;
            Audio.Sfx(Cue.Cash, 0.7f);
            Hud.Toast(Loc.F("+{0} carried (store it at home to keep it)", Ui.Credits(cash)), Ui.Gold);
        }

        void SettleHold()
        {
            holdSettled = true;
            var s = RobSave;
            double now = Session.Now;
            bool took = HoldUp10.TakenCash > 0 || HoldUp10.TakenPackages > 0;
            if (took)
            {
                s.Robbed++;
                RobberyRules.AddWary(s, holdArea, now);
                s.NoteRobbed(holdPersonId, now);
                if (holdCrew >= 0 && RobberyRules.CrewRobbed(CombatSave, Crews.All[holdCrew], holdSlot >= 0))
                {
                    provoked[holdCrew] = true;
                    Hud.Toast(Loc.F("{0} won't forget this", Crews.All[holdCrew].Name), Ui.Danger);
                }
            }
            if (HoldUp10.Outcome == HoldOutcome.Escaped) s.Escaped++;
            if (HoldUp10.Outcome == HoldOutcome.Faked) s.Faked++;
            if (HoldUp10.Outcome == HoldOutcome.Fought) s.FoughtBack++;
        }

        /// <summary>Keeps the person where the hold-up has them: pinned and facing you, running off, or coming at you.</summary>
        void MoveVictim(float dt, int idx, bool down)
        {
            if (down) { holdSpeed = 0f; return; }
            var me = City.Foot.Position;
            var away = holdSpot - me;
            double len = away.Length;
            var before = holdSpot;
            bool running = HoldUp10.Running || (HoldUp10.Phase == HoldPhase.Aftermath && (HoldUp10.Outcome == HoldOutcome.Escaped || HoldUp10.Outcome == HoldOutcome.Faked));
            if (running)
            {
                var dir = len > 1 ? away * (1 / len) : Vec2.Unit(holdHeading);
                double speed = (HoldUp10.Clock < 4 ? 95 : 72) * dt;
                holdSpot = Slide(holdSpot, dir, speed);
                holdHeading = System.Math.Atan2(dir.Y, dir.X);
            }
            else if (HoldUp10.Attacking)
            {
                if (len > 1.1 * Units.PointsPerMetre) holdSpot = Slide(holdSpot, away * (-1 / len), 52 * dt);
                holdHeading = System.Math.Atan2(-away.Y, -away.X);
            }
            else if (len > 1) holdHeading = System.Math.Atan2(-away.Y, -away.X);
            holdSpeed = dt > 0 ? (float)((holdSpot - before).Length / Units.PointsPerMetre / dt) : 0f;
            if (holdSlot >= 0)
            {
                ref var h = ref Fight.H[holdSlot];
                h.Position = holdSpot; h.Heading = holdHeading; h.Home = holdSpot;
            }
            else if (idx >= 0)
            {
                var p = City.Crowd.People[idx];
                p.Position = holdSpot; p.Heading = holdHeading; p.Mode = PedestrianMode.Walk; p.Timer = 0; p.Target = holdSpot;
                p.Errand = PedestrianErrand.None;
                City.Crowd.People[idx] = p;
            }
        }

        /// <summary>A step along `dir` that slides along walls.</summary>
        Vec2 Slide(Vec2 from, Vec2 dir, double step)
        {
            var next = from + dir * step;
            var map = City.District;
            if (!map.Tile(next).IsSolid()) return next;
            var nx = new Vec2(next.X, from.Y);
            if (!map.Tile(nx).IsSolid()) return nx;
            var ny = new Vec2(from.X, next.Y);
            if (!map.Tile(ny).IsSolid()) return ny;
            return from;
        }

        void StepBystanders(float dt)
        {
            var me = City.Foot.Position;
            for (int n = 0; n < 2; n++)
            {
                if (byId[n] < 0 || byGone[n]) continue;
                int idx = PedIndex(byId[n]);
                if (idx < 0) { byId[n] = -1; continue; }
                var p = City.Crowd.People[idx];
                if (p.Mode == PedestrianMode.Down) { byGone[n] = true; continue; }
                byT[n] += dt;
                var at = bySpot[n];
                if (byAct[n] == BystanderAct.Films)
                {
                    if (!bySaid[n] && byT[n] > 0.9f)
                    {
                        bySaid[n] = true;
                        robFilmed = true;
                        RobSave.Filmed++;
                        Speech.Say(ByKey0 + n, PersonView(byId[n]), Units.ToWorld(at, 2.05f), actorDeck.Pick(RobLine.Film));
                        if (policeLeft > 0f) policeLeft *= 0.6f;
                    }
                    if (byT[n] > 14f) { Release(idx, n); continue; }
                }
                else if (byAct[n] == BystanderAct.Intervenes)
                {
                    double metres = (at - me).Length / Units.PointsPerMetre;
                    if (AimedAtSim(at, metres) && bySaid[n])
                    {
                        Speech.Say(ByKey0 + n, PersonView(byId[n]), Units.ToWorld(at, 2.05f), actorDeck.Pick(RobLine.InterveneBackOff));
                        p.Mode = PedestrianMode.Flee; p.Timer = 6; p.Target = me;
                        City.Crowd.People[idx] = p;
                        byGone[n] = true;
                        continue;
                    }
                    if (metres > 2.4) at = Slide(at, (me - at) * (1 / Mathf.Max(1f, (float)(me - at).Length)), 34 * dt);
                    if (!bySaid[n] && (metres < 3 || byT[n] > 2.2f))
                    {
                        bySaid[n] = true;
                        Speech.Say(ByKey0 + n, PersonView(byId[n]), Units.ToWorld(at, 2.05f), actorDeck.Pick(RobLine.Intervene));
                        HoldUp10.Embolden();
                        ApplyHoldEvents();
                    }
                    if (byT[n] > 9f) { Release(idx, n); continue; }
                }
                bySpot[n] = at;
                var face = (byAct[n] == BystanderAct.Films ? holdSpot : me) - at;
                p.Position = at; p.Heading = System.Math.Atan2(face.Y, face.X); p.Mode = PedestrianMode.Walk; p.Timer = 0; p.Target = at; p.Errand = PedestrianErrand.None;
                City.Crowd.People[idx] = p;
            }
        }

        void Release(int idx, int n)
        {
            var p = City.Crowd.People[idx];
            var away = p.Position - holdSpot;
            double len = away.Length;
            p.Target = p.Position + (len > 1 ? away * (400 / len) : new Vec2(400, 0));
            City.Crowd.People[idx] = p;
            byGone[n] = true;
        }

        void ReleaseHold()
        {
            if (holdPed >= 0)
            {
                int idx = PedIndex(holdPed);
                if (idx >= 0)
                {
                    var p = City.Crowd.People[idx];
                    if (p.Mode != PedestrianMode.Down)
                    {
                        var away = p.Position - City.Foot.Position;
                        double len = away.Length;
                        p.Target = p.Position + (len > 1 ? away * (500 / len) : new Vec2(500, 0));
                        City.Crowd.People[idx] = p;
                    }
                }
                var v = PersonView(holdPed);
                if (v != null) { v.SetIdle(IdleActivity.None); v.Talk(false); v.SetAttention(null); }
            }
            for (int n = 0; n < 2; n++)
            {
                if (byId[n] >= 0 && !byGone[n]) { int idx = PedIndex(byId[n]); if (idx >= 0) Release(idx, n); }
                var bv = byId[n] >= 0 ? PersonView(byId[n]) : null;
                if (bv != null) { bv.SetIdle(IdleActivity.None); bv.Talk(false); bv.SetAttention(null); }
                byId[n] = -1;
            }
            HideHoldProp();
            holdPed = -1; holdSlot = -1;
        }

        void HideHoldProp()
        {
            if (holdProps == null) return;
            holdProps.Hide();
            if (holdPropsOn != null) holdPropsOn.Animator.Gun = GunPose.None;
            holdPropsOn = null;
        }

        HumanView PersonView(int pedId) => people.TryGetValue(pedId, out var h) && h != null && h.Root != null && h.Root.activeSelf ? h : null;

        HumanView VictimView()
        {
            if (holdSlot >= 0) return slotViews[holdSlot];
            return holdPed >= 0 ? PersonView(holdPed) : null;
        }

        // ------------------------------------------------------------ posing (BootstrapAnimation.PosePedestrian asks first)

        /// <summary>Poses a pedestrian the robbery is using (the victim, a bystander). False: not ours, pose as usual.</summary>
        bool RobberyPosesPerson10(Pedestrian p, HumanView h, float dt)
        {
            if (HoldUp10 == null || (!HoldUp10.Active && holdPed < 0)) return false;
            int by = p.Id == byId[0] && !byGone[0] ? 0 : p.Id == byId[1] && !byGone[1] ? 1 : -1;
            if (p.Id != holdPed && by < 0) return false;
            if (p.Mode == PedestrianMode.Down) return false;
            h.AbsorbPushes = true;
            h.TrustSpeed = false;
            var meWorld = player.DrawnPosition + Vector3.up * 1.6f;
            var at = Units.ToWorld(p.Position, CityBuilder.Kerb * KerbAt(p.Position));
            if (by >= 0)
            {
                bool filming = byAct[by] == BystanderAct.Films;
                h.SetIdle(filming ? IdleActivity.Phone : IdleActivity.None);
                h.SetAttention(filming ? Units.ToWorld(holdSpot, 1.4f) : meWorld);
                h.Talk(Speech.SpeakingKey(ByKey0 + by));
                h.Pose(at, Units.Yaw(p.Heading), 0f, HumanMotion.Stand, dt);
                return true;
            }
            var motion = HumanMotion.Stand;
            float speed = holdSpeed;
            // A weapon out and on them (or near enough): hands up.
            bool aimedAt = Drawn && (Aiming || (holdSpot - City.Foot.Position).Length < 6 * Units.PointsPerMetre);
            switch (HoldUp10.Phase)
            {
                case HoldPhase.Bolting: motion = HumanMotion.Run; break;
                case HoldPhase.Fighting:
                    motion = HoldUp10.Swing >= 0f ? HumanMotion.Punch : speed > 0.4f ? HumanMotion.Run : HumanMotion.Stand;
                    h.RaiseGuard(0.3f);
                    break;
                case HoldPhase.Brandishing: motion = HumanMotion.Stand; break;
                case HoldPhase.Screaming: motion = aimedAt ? HumanMotion.Cower : HumanMotion.Stand; break;
                case HoldPhase.Aftermath: motion = speed > 0.4f ? HumanMotion.Run : HumanMotion.Stand; break;
                default: motion = aimedAt ? HumanMotion.Surrender : HumanMotion.Stand; break;
            }
            // A tough person's tyre iron, up while they square off.
            bool iron = HoldUp10.Phase == HoldPhase.Brandishing || (HoldUp10.Phase == HoldPhase.Fighting && HoldUp10.Victim.Resist == Resist.PullsWeapon);
            if (iron)
            {
                if (holdProps == null || !holdProps.Alive || !ReferenceEquals(holdPropsOn, h)) { HideHoldProp(); holdProps = new WeaponProps(h, false); holdPropsOn = h; }
                holdProps.Set(WeaponID.TireIron, true, Attachment.None);
                var g = h.Animator.Gun;
                g.Weapon = holdProps.Weapon; g.Support = holdProps.Support; g.TwoHanded = false; g.Melee = true; g.Weight = 1f; g.Ads = 0f;
                g.Dir = (meWorld - (h.DrawnPosition + Vector3.up * 1.45f)).normalized;
                g.Swing = HoldUp10.Swing; g.Reload = -1f;
                h.Animator.Gun = g;
            }
            else if (ReferenceEquals(holdPropsOn, h)) HideHoldProp();
            h.SetAttention(meWorld);
            h.Talk(Speech.SpeakingKey(VictimKey));
            h.Pose(at, Units.Yaw(p.Heading), speed, motion, dt);
            return true;
        }

        // ------------------------------------------------------------ the action button (CombatFeatures.ResolveAction asks)

        /// <summary>`active`: only claim the button for a hold-up or carjack in progress (DEMAND); otherwise offer ROB for
        /// someone in reach when nothing else wants the button.</summary>
        bool RobberyAction10(bool active)
        {
            if (HoldUp10 == null) return false;
            bool holding = HoldUp10.Active && HoldUp10.Phase != HoldPhase.Aftermath && HoldUp10.Phase != HoldPhase.Bolting;
            bool jacking = Jack.Active && (Jack.Phase == JackPhase.Reacting || Jack.Phase == JackPhase.Locked || Jack.Phase == JackPhase.Arguing);
            if (holding || jacking)
            {
                ActionShown = jacking && Jack.Phase == JackPhase.Locked && Jack.Threat >= 2 ? "SMASH THE WINDOW" : "DEMAND";
                actionKind = 90; actionIndex = -1;
                return true;
            }
            if (active || ActionShown != null || HoldUp10.Active || Jack.Active) return false;
            if (RobberyBlockedReason != null || Session.Now - RobSave.LastAt <= RobberyRules.GlobalCooldown) return false;
            int who = PersonInReach();
            if (who < 0) return false;
            ActionShown = "ROB";
            actionKind = 91; actionIndex = who;
            return true;
        }

        void RobberyDo10(int kind, int index)
        {
            if (kind == 90) { robDemand = true; jackDemand = true; return; }
            if (kind == 91 && !HoldUp10.Active && RobberyBlockedReason == null) BeginHold(index);
        }

        // ------------------------------------------------------------ carjacks (Bootstrap.Step asks before the sim step)

        /// <summary>The enter button at a traffic car with someone at the wheel starts a carjack instead of a free car.</summary>
        void RobberyBeforeStep10()
        {
            if (HoldUp10 == null || State != Mode.Playing) return;
            if (jackAllowEnter >= 0)
            {
                // The driver's out: the next enter takes this car (only this one; give up if it's out of reach).
                jackAllowClock += (float)VehicleDynamics.FixedStep;
                if (City.IsOnFoot && City.EnterableVehicle == jackAllowEnter) wantEnterExit = true;
                else if (jackAllowClock > 2f) { jackAllowEnter = -1; jackVehicle = -1; }
                return;
            }
            if (!wantEnterExit || !City.IsOnFoot) return;
            if (Jack.Active) { wantEnterExit = false; jackDemand = true; return; }
            if (RobberyBlockedReason != null) return;
            if (!(City.EnterableVehicle is int vi) || City.Vehicles[vi].Owned || !Driven(vi)) return;
            wantEnterExit = false;
            BeginJack(vi);
        }

        /// <summary>A traffic car (not a bus) - someone's at the wheel.</summary>
        bool Driven(int vi)
        {
            var t = City.Traffic;
            for (int k = 0; k < t.Count; k++) if (t[k].Vehicle == vi) return t[k].Bus == null && !City.Vehicles[vi].Model.IsService();
            return false;
        }

        void BeginJack(int vi, JackResist? force = null)
        {
            var car = City.Vehicles[vi];
            jackVehicle = vi;
            jackPos = car.State.Position;
            jackHeading = car.State.Heading;
            jackPinned = true;
            jackDriverLook = vi;
            var area = AreaHere(jackPos);
            bool gun = Drawn && Aiming;
            bool dazed = car.Damage > 0;
            ulong seed = RobberyRules.PersonSeed(robSeed, 200_000 + car.Id, VictimKind.Driver);
            var r = force ?? RobberyRules.PickJack(seed, area, gun || Drawn, dazed);
            Jack.Begin(r, area, dazed, gun, seed ^ (ulong)RobSave.Carjacks);
            RobSave.Carjacks++;
            RobSave.LastAt = Session.Now;
            car.State.Velocity = Vec2.Zero;
            Haptics.Selection();
            ApplyJackEvents();
        }

        Vector3 DriverHead()
        {
            var v = CarView(jackVehicle);
            return v != null ? v.SeatWorld + Vector3.up * 0.95f : Units.ToWorld(jackPos, 1.9f);
        }

        HumanView DriverView() => drivers.TryGetValue(jackVehicle, out var h) ? h : null;

        void StepJack(float dt)
        {
            if (jackVehicle < 0 || jackVehicle >= City.Vehicles.Count) { Jack.Abort(); EndJack(); return; }
            var car = City.Vehicles[jackVehicle];
            if (dragLeft > 0f)
            {
                // Hanging on the door: the car lurches off with the player alongside.
                dragLeft -= dt;
                var fwd = Vec2.Unit(car.State.Heading);
                car.State.Velocity = fwd * 150;
                City.Foot.Position = car.State.Position + car.State.Right * -30;
                City.Foot.Heading = car.State.Heading;
                if (dragLeft <= 0f) EndDrag(car);
            }
            if (!Jack.Active) { if (dragLeft <= 0f) EndJack(); return; }
            if (car.Retired || car.IsWrecked || City.CurrentVehicleIndex == jackVehicle && jackAllowEnter < 0) { Jack.Abort(); EndJack(); return; }
            double metres = (car.State.Position - City.Foot.Position).Length / Units.PointsPerMetre;
            var input = new JackInput
            {
                Dt = dt, Metres = metres, Armed = Drawn, Aimed = Drawn && Aiming && AimedAtSim(car.State.Position, metres),
                Demand = jackDemand, CarSpeed = jackPinned ? 0 : car.State.Speed,
            };
            Jack.Step(input);
            ApplyJackEvents();
            if (jackPinned && Jack.Active)
            {
                car.State.Position = jackPos; car.State.Heading = jackHeading; car.State.Velocity = Vec2.Zero;
            }
            Speech.Move(DriverKey, DriverHead());
            if (!Jack.Active && dragLeft <= 0f) EndJack();
        }

        void ApplyJackEvents()
        {
            var car = jackVehicle >= 0 && jackVehicle < City.Vehicles.Count ? City.Vehicles[jackVehicle] : null;
            for (int k = 0; k < Jack.EventCount; k++)
            {
                var e = Jack.Event(k);
                switch (e.Kind)
                {
                    case RobEventKind.Say:
                    {
                        // Once out of the car, the driver is an actor on the street.
                        int a = FindActor(ActorRole.Driver);
                        if (a < 0) a = FindActor(ActorRole.Chaser);
                        if (a >= 0) Speech.Say(ActorKey0 + a, actors[a].View, Units.ToWorld(actors[a].Pos, 2.05f), e.Line);
                        else Speech.Say(DriverKey, DriverView(), DriverHead(), e.Line);
                        break;
                    }
                    case RobEventKind.Smash:
                        Audio.Sfx(Cue.Crash, 0.55f);
                        Haptics.Impact(0.5f, HapticCategory.Crashes);
                        NotePunch();
                        SmashWindow11(jackVehicle);   // round 11: glass, and the window stays broken
                        break;
                    case RobEventKind.DriverOut:
                        if (car == null) break;
                        RobSave.Jacked++;
                        jackPinned = false;
                        SpawnActor(Jack.Resist == JackResist.ChasesYou ? ActorRole.Chaser : ActorRole.Driver, jackDriverLook,
                                   car.State.Position + car.State.Right * -46 + Vec2.Unit(car.State.Heading) * -6, car.State.Heading + System.Math.PI / 2);
                        jackAllowEnter = jackVehicle;
                        jackAllowClock = 0f;
                        if (Jack.Resist == JackResist.BringsFriend) { revengeLeft = (float)Jack.RevengeIn; revengeLook = jackDriverLook; revengeTries = 0; }
                        break;
                    case RobEventKind.FloorIt:
                        if (car == null) break;
                        jackPinned = false;
                        if (Jack.TimedOut)
                        {
                            // Round 11: the light changed - they pull away (briskly, not at the player).
                            car.State.Velocity = Vec2.Unit(car.State.Heading) * 190;
                            Hud.Toast(Loc.T("The light changed. They drove off."), Ui.Sunset);
                            break;
                        }
                        car.State.Velocity = Vec2.Unit(car.State.Heading) * 300;
                        if (Jack.Resist == JackResist.DragsYou) { dragLeft = (float)Carjack.DragSeconds; RobSave.Dragged++; }
                        else
                        {
                            RobSave.Floored++;
                            player.Flinch(Units.ToWorld(car.State.Position, 1f), 0.5f);
                        }
                        break;
                    case RobEventKind.Drag:
                        break;   // the throw happens when the drag clock runs out (EndDrag)
                }
            }
            if (Jack.Phase == JackPhase.Locked && Jack.Threat == 1 && Jack.EventCount > 0) RobSave.Locked++;
        }

        void EndDrag(CityVehicle car)
        {
            dragLeft = 0f;
            City.Hurt(9);
            CombatHud.Hurt(9);
            var side = car.State.Right * -60;
            City.Foot.Position = Slide(City.Foot.Position, side * (1 / 60.0), 40);
            player.Knock(Units.Rotation(car.State.Heading) * Vector3.right * -1f, 0.8f, true);
            Haptics.Impact(0.7f, HapticCategory.Crashes);
            Audio.Sfx(Cue.WallThud, 0.8f);
            car.State.Velocity = Vec2.Unit(car.State.Heading) * 280;
        }

        void EndJack()
        {
            jackPinned = false;
            if (dragLeft > 0f) return;
            if (jackAllowEnter < 0) jackVehicle = -1;
        }

        // ------------------------------------------------------------ after each sim step (GameFeatures.AfterStep)

        void StepRobbery10(List<CityEvent> events)
        {
            if (HoldUp10 == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case CityEventKind.Punch:
                    case CityEventKind.Swing:
                        robStruck = true;
                        StrikeActors();
                        break;
                    case CityEventKind.Entered:
                        if (e.Id == jackAllowEnter)
                        {
                            var car = City.Vehicles[e.Id];
                            if (RobberyRules.KeepableCar(car.Model))
                            {
                                Loot9.CarriedCar = new StolenCar(car.Model, "carjack." + Jack.Area.ToString().ToLowerInvariant(), CarDeals.ValueOf(car.Model), e.Id);
                                RobSave.CarsKeepable++;
                                Hud.Toast(Loc.F("Jacked the {0}: get it home to keep it or sell it", car.Model.Spec().DisplayName), Ui.Gold);
                            }
                            jackAllowEnter = -1;
                            jackVehicle = -1;
                        }
                        break;
                    case CityEventKind.Busted:
                    case CityEventKind.KnockedOut:
                        if (HoldUp10.Active) { HoldUp10.Abort(); ReleaseHold(); }
                        if (Jack.Active) Jack.Abort();
                        jackAllowEnter = -1; jackVehicle = -1; dragLeft = 0f; jackPinned = false;
                        policeLeft = -1f;
                        break;
                }
            }
            if (jackAllowEnter >= 0 && !City.IsOnFoot) { jackAllowEnter = -1; jackVehicle = -1; }
        }

        // ------------------------------------------------------------ the police clock

        void StartRobPolice(Vec2 scene)
        {
            if (policeLeft > 0f) return;
            policeScene = scene;
            policeLeft = (float)RobberyRules.PoliceDelay(holdArea, robFilmed, policeScreamed);
        }

        void StepRobPolice(float dt)
        {
            if (policeLeft < 0f) return;
            policeLeft -= dt;
            if (policeLeft > 0f) return;
            policeLeft = -1f;
            bool near = (City.PlayerPosition - policeScene).Length < 60 * Units.PointsPerMetre;
            City.Pursuit.RaiseAlarm(RobberyRules.ReportHeat(near, robFilmed), policeScene);
            Hud.Toast(Loc.T(robFilmed ? "The robbery's online: police on the way" : "Someone reported the robbery"), Ui.Sunset);
        }

        // ------------------------------------------------------------ actors: drivers out of their cars, chasers, the friend

        int FindActor(ActorRole r)
        {
            for (int i = 0; i < actors.Length; i++) if (actors[i].Role == r && !actors[i].Leaving) return i;
            return -1;
        }

        int SpawnActor(ActorRole role, int look, Vec2 at, double heading)
        {
            int slot = -1;
            for (int i = 0; i < actors.Length; i++) if (actors[i].Role == ActorRole.None) { slot = i; break; }
            if (slot < 0) return -1;
            ref var a = ref actors[slot];
            a = new RobActor { Role = role, Look = look, Pos = at, Heading = heading, Life = role == ActorRole.Chaser ? 9f : role == ActorRole.Brawler ? 16f : 7f, Swing = -1f, Say = 2.2f };
            return slot;
        }

        void ReleaseActor(int i)
        {
            ref var a = ref actors[i];
            if (a.View != null) { Speech.Forget(a.View); a.View.Talk(false); a.View.SetAttention(null); humanPool.Release(a.View); }
            a = default;
        }

        void StepActors(float dt)
        {
            var me = City.PlayerPosition;
            for (int i = 0; i < actors.Length; i++)
            {
                ref var a = ref actors[i];
                if (a.Role == ActorRole.None) continue;
                a.Life -= dt;
                a.Say -= dt;
                if (a.Swing >= 0f) { a.Swing += dt / 0.45f; if (a.Swing > 1f) a.Swing = -1f; }
                var to = me - a.Pos;
                double len = to.Length;
                double metres = len / Units.PointsPerMetre;
                var before = a.Pos;
                if (a.Down) { a.Speed = 0f; if (a.Life <= 0f) ReleaseActor(i); continue; }
                if (a.Role == ActorRole.Brawler && !a.Leaving && AimedAtSim(a.Pos, metres))
                {
                    // A gun in their face: the friend reconsiders.
                    a.Leaving = true;
                    a.Life = Mathf.Min(a.Life, 6f);
                    Speech.Say(ActorKey0 + i, a.View, Units.ToWorld(a.Pos, 2.05f), actorDeck.Pick(RobLine.InterveneBackOff));
                }
                if (a.Leaving || a.Life <= 0f && a.Role != ActorRole.Driver)
                {
                    a.Leaving = true;
                    if (len > 1) { a.Pos = Slide(a.Pos, to * (-1 / len), 70 * dt); a.Heading = System.Math.Atan2(-to.Y, -to.X); }
                    if (a.Life <= -6f || metres > 70) { ReleaseActor(i); continue; }
                }
                else switch (a.Role)
                {
                    case ActorRole.Driver:
                        // Stands in the road yelling after the car, then walks off.
                        if (len > 1) a.Heading = System.Math.Atan2(to.Y, to.X);
                        if (a.Life <= 0f) a.Leaving = true;
                        break;
                    case ActorRole.Chaser:
                        if (len > 1) { a.Pos = Slide(a.Pos, to * (1 / len), 82 * dt); a.Heading = System.Math.Atan2(to.Y, to.X); }
                        if (a.Say <= 0f) { a.Say = 2.4f; Speech.Say(ActorKey0 + i, a.View, Units.ToWorld(a.Pos, 2.05f), actorDeck.Pick(RobLine.CarChase)); }
                        break;
                    case ActorRole.Brawler:
                        if (metres > 1.2) { a.Pos = Slide(a.Pos, to * (1 / len), 70 * dt); }
                        if (len > 1) a.Heading = System.Math.Atan2(to.Y, to.X);
                        a.PunchT -= dt;
                        if (metres < 1.5 && a.PunchT <= 0f && City.IsOnFoot)
                        {
                            a.PunchT = 1.3f;
                            a.Swing = 0f;
                            City.Hurt(4);
                            CombatHud.Hurt(4);
                            player.Flinch(Units.ToWorld(a.Pos, 1.3f), 0.5f);
                            Audio.Sfx(Cue.PunchHit, 0.6f);
                        }
                        if (a.Say <= 0f && metres < 8) { a.Say = 3.2f; Speech.Say(ActorKey0 + i, a.View, Units.ToWorld(a.Pos, 2.05f), actorDeck.Pick(RobLine.FightPunch)); }
                        break;
                }
                a.Speed = dt > 0 ? (float)((a.Pos - before).Length / Units.PointsPerMetre / dt) : 0f;
                Speech.Move(ActorKey0 + i, Units.ToWorld(a.Pos, 2.05f));
            }
        }

        /// <summary>The player threw a punch: a brawler within reach in front takes it (three and they're down).</summary>
        void StrikeActors()
        {
            var me = City.Foot.Position;
            var fwd = Vec2.Unit(City.Foot.Heading);
            for (int i = 0; i < actors.Length; i++)
            {
                ref var a = ref actors[i];
                if (a.Role != ActorRole.Brawler || a.Down) continue;
                var d = a.Pos - me;
                double len = d.Length;
                if (len > 1.8 * Units.PointsPerMetre || len < 1 || d.Dot(fwd) / len < 0.3) continue;
                a.Hits++;
                if (a.View != null) a.View.Flinch(player.DrawnPosition + Vector3.up * 1.4f, 0.8f);
                if (a.Hits >= 3)
                {
                    a.Down = true;
                    a.Life = 5f;
                    if (a.View != null) a.View.Knock(Units.ToWorld(d) * (1f / Mathf.Max(0.01f, (float)len)), 0.8f, true);
                }
                break;
            }
        }

        void StepRevenge(float dt)
        {
            if (revengeLeft < 0f) return;
            revengeLeft -= dt;
            if (revengeLeft > 0f) return;
            // They only find you on foot, out on the street.
            if (!City.IsOnFoot || RobberyBlockedReason != null)
            {
                revengeTries++;
                revengeLeft = revengeTries < 4 ? 10f : -1f;
                return;
            }
            revengeLeft = -1f;
            var me = City.Foot.Position;
            int made = 0;
            for (int k = 0; k < 12 && made < 2; k++)
            {
                var at = me + Vec2.Unit(City.Foot.Heading + System.Math.PI + (k - 6) * 0.3) * (16 * Units.PointsPerMetre + made * 20);
                if (City.District.Tile(at).IsSolid() || !PatrolBrain.LineOfSight(me, at, City.District)) continue;
                int slot = SpawnActor(ActorRole.Brawler, made == 0 ? revengeLook : revengeLook * 31 + 17, at, 0);
                if (slot < 0) break;
                if (made == 0) Speech.Say(ActorKey0 + slot, null, Units.ToWorld(at, 2.05f), actorDeck.Pick(RobLine.CarFriendBack));
                made++;
            }
            if (made > 0) { RobSave.Revenge++; Hud.Toast(Loc.T("The driver came back with a friend"), Ui.Sunset); }
        }

        // ------------------------------------------------------------ after the views (GameFeatures.FeaturesLateTick)

        void RobberyLate10(float dt, float realDt)
        {
            if (HoldUp10 == null) return;
            long a0 = MeasureRobberyAlloc ? System.GC.GetAllocatedBytesForCurrentThread() : 0;
            PoseActors(dt);
            GlassLate11(realDt);   // round 11: glass shards and broken windows
            Speech.Tick(Camera.Cam, realDt, State == Mode.Playing && !Frozen);
            if (MeasureRobberyAlloc) RobberyAllocBytes += System.GC.GetAllocatedBytesForCurrentThread() - a0;
        }

        /// <summary>Re-places the bubbles for the current camera (renders move the camera after the frame).</summary>
        public void RobberyBubblesRefresh() { if (Speech != null) Speech.Tick(Camera.Cam, 0f, true); }

        void PoseActors(float dt)
        {
            var camPos = Camera.Cam.transform.position;
            var meWorld = player.DrawnPosition + Vector3.up * 1.6f;
            for (int i = 0; i < actors.Length; i++)
            {
                ref var a = ref actors[i];
                if (a.Role == ActorRole.None) continue;
                var at = Units.ToWorld(a.Pos, CityBuilder.Kerb * KerbAt(a.Pos));
                bool far = (at - camPos).sqrMagnitude > 70f * 70f;
                if (far) { if (a.View != null) { Speech.Forget(a.View); humanPool.Release(a.View); a.View = null; } continue; }
                if (a.View == null)
                {
                    var look = HumanLook.Random((ulong)(a.Look * 7919 + 104729));
                    look.Age = Mathf.Clamp(look.Age, 21f, 70f);
                    a.View = humanPool.Get(look);
                    a.View.AbsorbPushes = true;
                    a.View.TrustSpeed = false;
                }
                var motion = a.Down ? HumanMotion.Down : a.Swing >= 0f ? HumanMotion.Punch : a.Speed > 2.2f ? HumanMotion.Run : a.Speed > 0.3f ? HumanMotion.Walk : HumanMotion.Stand;
                if (a.Role == ActorRole.Brawler && !a.Down && !a.Leaving) a.View.RaiseGuard(0.3f);
                a.View.SetAttention(a.Down ? (Vector3?)null : meWorld);
                a.View.Talk(Speech.SpeakingKey(ActorKey0 + i));
                a.View.Pose(at, Units.Yaw(a.Heading), a.Speed, motion, dt);
            }
        }

        // ------------------------------------------------------------ scripting (the smoke test)

        public void ScriptHoldUp(int pedId, Resist force) { if (HoldUp10 == null) InitRobbery(); BeginHold(pedId, force); }
        public void ScriptHoldUpCrew(int slot, Resist force) { if (HoldUp10 == null) InitRobbery(); BeginHoldCrew(slot, force); }
        public void ScriptCarjack(int vehicle, JackResist force) { if (HoldUp10 == null) InitRobbery(); BeginJack(vehicle, force); }
        public void ScriptRobDemand() { robDemand = true; jackDemand = true; }
        public void ScriptRobPunch() { robStruck = true; StrikeActors(); }
        public void ScriptRevengeNow() { if (revengeLeft > 0f) revengeLeft = 0.01f; }
        public void ScriptPoliceSoon() { if (policeLeft > 0f) policeLeft = 0.05f; }
        public void ScriptRobReset() { if (HoldUp10 != null) RobReset(); }
        public bool ScriptRobBlocked => RobberyBlockedReason != null;
        public string RobActionShown => HoldUp10 != null && RobberyActionPreview() ? robPreview : null;
        string robPreview;

        bool RobberyActionPreview()
        {
            var keep = ActionShown; int k = actionKind, ix = actionIndex;
            ActionShown = null;
            bool got = RobberyAction10(false);
            robPreview = ActionShown;
            ActionShown = keep; actionKind = k; actionIndex = ix;
            return got;
        }
    }
}
