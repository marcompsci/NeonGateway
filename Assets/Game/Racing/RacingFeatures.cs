using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 street racing in the game (phases 21-26). GameFeatures.cs calls the hooks: InitRacing10, CloseRacing10,
    /// ResetRacing10, StreetTickRacing10, StepRacing10 (after every City.Step), TickRacing10 and LateRacing10.
    ///
    /// * Challenges: while free-driving, an NPC racer (NeonCore RaceRoster: name, crew, attitude, tuned car) comes up
    ///   from behind, pulls alongside, flashes their lights and revs: RACE on the banner (or the pad's Use) accepts, driving
    ///   off declines. A rolling 3-2-1 and it's a sprint (or a highway run) to somewhere a few km on.
    /// * Night meets at every RaceMeet anchor (crowd, parked tuned cars, neon): sprints, circuits, highway runs, drag,
    ///   drift battles, the mountain pass and the coast run; big-money side missions (sponsor runs, grudge matches,
    ///   escorts across the state).
    /// * The race itself is NeonCore.RaceSession: the AI drives the same model as the player, gates, laps, places, the
    ///   start lights, police interest on high-heat races. Stakes settle through RaceStakes into the RaceRecord block.
    /// * The State Race: at the top of a region ladder (or #1 on Game Center's driver-points board) the phone rings.
    /// No real money anywhere: wagers are in-game cash only, never a car.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public RaceSession Race { get; private set; }
        public RacePanels RaceUi { get; private set; }
        RaceViews raceViews;
        public RaceRecord RaceSave => RaceRecord.Of(Session.Progress);
        /// <summary>A race is counting down or running.</summary>
        public bool Racing => Race != null && (Race.Phase == RacePhase.Countdown || Race.Phase == RacePhase.Racing);
        public bool RaceFrozen => RaceUi != null && RaceUi.SheetOpen;
        public RacePayout LastRacePayout { get; private set; }
        public int RacesFinished { get; private set; }
        public int ChallengesOffered { get; private set; }
        public int CallsRung { get; private set; }

        readonly GpsRoute raceGps = new GpsRoute();
        int raceStaked;
        bool raceSettled;
        ulong raceSerial = 1;
        float afterRace;
        bool dragManualWas;
        readonly List<int> raceCars = new List<int>();

        // Challenges.
        sealed class Challenger
        {
            public RacerProfile Who;
            public int Car;
            public RaceDriver Driver;
            public RaceCarPhysics Physics;
            public RaceStake Stake;
            public int Wager;
            public string Line;
            public float Clock, Alongside, Away;
            public bool Offered, Leaving, Accepting;
            public float LeaveClock;
        }
        Challenger challenger;
        float challengeCheck;
        double lastChallengeAt = -999;
        public bool ChallengeOffered => challenger != null && challenger.Offered && !challenger.Leaving;

        // Round 11: route planning (the real roads: tile A* and the state graph, 5-300 ms) runs on a worker thread so START /
        // RACE don't hitch; District.PrivateRouteTables keeps its search tables off the simulation's. Batch-mode checks
        // (the editor smoke) plan inline so their scripted steps stay synchronous.
        public bool PlanInBackground;
        System.Threading.Tasks.Task<RaceDef> planTask;
        Action<RaceDef> planThen;
        float planStarted;
        public bool Planning => planTask != null;
        /// <summary>Milliseconds the last plan took (main thread time when inline; wall time when in the background).</summary>
        public float LastPlanMs { get; private set; }
        public int PlansInBackground { get; private set; }

        void Plan(Func<RaceDef> plan, Action<RaceDef> then)
        {
            if (planTask != null) return;
            if (!PlanInBackground)
            {
                float t0 = Time.realtimeSinceStartup;
                RaceDef def = null;
                try { def = plan(); } catch (Exception e) { Debug.LogWarning("[NG] race planning: " + e.Message); }
                LastPlanMs = (Time.realtimeSinceStartup - t0) * 1000f;
                then(def);
                return;
            }
            planStarted = Time.realtimeSinceStartup;
            planThen = then;
            PlansInBackground++;
            planTask = System.Threading.Tasks.Task.Run(() =>
            {
                District.PrivateRouteTables = true;
                return plan();
            });
        }

        void TickPlan()
        {
            var t = planTask;
            if (t == null || !t.IsCompleted) return;
            planTask = null;
            LastPlanMs = (Time.realtimeSinceStartup - planStarted) * 1000f;
            RaceDef def = null;
            if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) def = t.Result;
            else if (t.Exception != null) Debug.LogWarning("[NG] race planning: " + t.Exception.GetBaseException().Message);
            var then = planThen;
            planThen = null;
            then?.Invoke(def);
        }
        public string ChallengeLine => challenger?.Line;
        public RacerProfile Challenging => challenger?.Who;
        /// <summary>The smoke test: the next check offers a challenge.</summary>
        public bool ScriptForceChallenge;

        // Waiting for the player to reach a start line (far starts, the State Race, side missions away from here).
        RaceDef pending;
        SideOffer pendingSide;
        public RaceDef PendingRace => pending;

        // Night meets.
        int raceMeetAt = -1;
        readonly List<int> raceMeetCars = new List<int>();
        public int MeetShown => raceMeetAt;
        public bool MeetOpen { get; private set; }
        public bool ScriptForceNight;
        readonly List<RaceKind> raceMeetKinds = new List<RaceKind>();

        // The State Race call.
        float callCheck, gcRankClock;
        int gcRank;
        public bool CallRinging { get; private set; }
        public bool ScriptForceCall;
        /// <summary>Smoke: drop any challenger that's offering or pulling alongside (so a forced call isn't "busy").</summary>
        public void ScriptDropChallenge() { EndChallenge(true); pending = null; RaceUi?.ShowChallenge(null); }
        /// <summary>Smoke: why the phone would count as busy for the State Race call right now (null = free).</summary>
        public string CallBusyReason => Racing ? "racing" : pending != null ? "a race pending" : challenger != null ? "a challenger" :
            Phone.IsOpen ? "phone open" : City.Pursuit.Heat.Stars > 0 ? "heat" : RaceBlocked ? $"blocked (missions {Missions.Active}, water {OnWater}, flying {Flying}, taxi {TaxiRiding}, indoors {Indoors}, life {LifeBusy}, hustle {HustleBusy})" : null;

        partial void InitRacing10()
        {
            RaceUi = new RacePanels(Hud.Root, menus, this);
            PlanInBackground = !Application.isBatchMode;   // round 11
            raceViews = new RaceViews(world);
            AppUnlocks.Register("RACING", (p, slot) => p.PlaytimeSeconds >= 60 || RaceRecord.Of(p).Races > 0);
            foreach (var pre in new[] { "RACE", "STATE RACE", "SPONSOR", "GRUDGE", "ESCORT" }) NoticeRules.AddPrefix(pre, NoticeKind.Event, "RACING");
        }

        partial void CloseRacing10()
        {
            if (Racing) QuitRace(false);
            EndChallenge(true);
            ClearRaceMeet();
            RaceUi?.HideAll();
            raceViews?.Clear();
            CallRinging = false;
        }

        partial void ResetRacing10()
        {
            // The city is rebuilt: every car index we held is gone.
            if (Race != null && Racing) RestoreDrag();
            Race = null;
            challenger = null;
            pending = null;
            pendingSide = null;
            planTask = null; planThen = null;   // round 11: a plan for the old city is dropped
            raceCars.Clear();
            raceMeetCars.Clear();
            raceMeetAt = -1;
            MeetOpen = false;
            RaceUi?.HideAll();
            raceViews?.Clear();
            driveFx11?.Clear();   // round 11: the old city's tyre marks (Driving/DriveFx11.cs)
        }

        bool RaceBlocked => State != Mode.Playing || Missions.Active || OnWater || Flying || TaxiRiding || Indoors || LifeBusy || HustleBusy;
        bool Night => ScriptForceNight || hour >= 20f || hour < 4.5f;

        // MARK: Fixed steps

        partial void StepRacing10(List<CityEvent> events)
        {
            double dt = VehicleDynamics.FixedStep;
            for (int i = 0; i < events.Count; i++)
            {
                var k = events[i].Kind;
                if ((k == CityEventKind.Busted || k == CityEventKind.KnockedOut) && Racing) Race.Abort(k == CityEventKind.Busted ? "Busted" : "Knocked out");
            }
            if (Race != null)
            {
                Race.PlayerModel = Arcade;
                Race.Step(City, inputSteerThrottle, dt);
                RaceEvents();
                if (!raceSettled && (Race.Phase == RacePhase.Finished || Race.Phase == RacePhase.Aborted)) FinishRace();
            }
            if (challenger != null) StepChallenger(dt);
        }

        void RaceEvents()
        {
            var evs = Race.Events;
            for (int i = 0; i < evs.Count; i++)
            {
                var e = evs[i];
                switch (e.Kind)
                {
                    case RaceEventKind.Light: Audio.Sfx(Cue.Checkpoint, 0.6f); Haptics.Selection(); break;
                    case RaceEventKind.Go:
                        Audio.Sfx(Cue.Success);
                        Haptics.Success();
                        RaceUi.Flash(Loc.T("GO!"), Ui.Good);
                        Hud.Caption("[Engines roar]");
                        break;
                    case RaceEventKind.JumpStart: RaceUi.Flash(Loc.F("JUMP START  +{0} s", e.Value), Ui.Danger); break;
                    case RaceEventKind.Checkpoint: if (e.Entrant == 0) { Audio.Sfx(Cue.Checkpoint); RaceUi.Flash(Loc.T("CHECKPOINT"), Ui.Teal, 0.8f); } break;
                    case RaceEventKind.Lap: if (e.Entrant == 0) { Audio.Sfx(Cue.Checkpoint); RaceUi.Flash(Loc.F("LAP {0}", Race.PlayerLap), Ui.Gold); } break;
                    case RaceEventKind.MissedGate: if (e.Entrant == 0) { Audio.Sfx(Cue.Failure); RaceUi.Flash(Loc.F("MISSED GATE  +{0} s", e.Value), Ui.Danger); } break;
                    case RaceEventKind.Overtook: RaceUi.Flash(Loc.T("OVERTAKE"), Ui.Good, 0.7f); Haptics.Selection(); break;
                    case RaceEventKind.Overtaken: RaceUi.Flash(Loc.T("OVERTAKEN"), Ui.Sunset, 0.7f); break;
                    case RaceEventKind.Reset: if (e.Entrant == 0) RaceUi.Flash(Loc.F("RESET  +{0} s", e.Value), Ui.Sunset); break;
                    case RaceEventKind.ClientHit: RaceUi.Flash(Loc.T("THE CLIENT'S BEING HIT"), Ui.Danger, 0.8f); break;
                    case RaceEventKind.Heat: Hud.Caption("[Siren in the distance]"); break;
                    case RaceEventKind.Shift:
                        var kind = (DragBox.Shift)(int)e.Value;
                        RaceUi.Flash(Loc.T(kind == DragBox.Shift.Perfect ? "PERFECT SHIFT" : kind == DragBox.Shift.Good ? "GOOD SHIFT" : kind == DragBox.Shift.Early ? "EARLY SHIFT" : "LATE SHIFT"),
                            kind == DragBox.Shift.Perfect ? Ui.Good : kind == DragBox.Shift.Good ? Ui.Teal : Ui.Sunset, 0.6f);
                        if (kind == DragBox.Shift.Perfect) Haptics.Success();
                        break;
                }
            }
        }

        // MARK: Starting and finishing

        /// <summary>Starts `def` now from where the player is (they must be driving). `stake` / `wager` as agreed.</summary>
        public bool StartRace(RaceDef def, int existingCar = -1)
        {
            if (def == null || def.Route == null) return false;
            if (City.CurrentVehicleIndex is not int mine) { Hud.Toast(Loc.T("Get in a car first"), Ui.Sunset); return false; }
            var p = Session.Progress;
            int stake = RaceStakes.StakeOf(def);
            if (stake > p.Credits) { Hud.Toast(Loc.F("You need {0} to race for that", Ui.Credits(stake)), Ui.Sunset); return false; }
            CloseMeetSheet();
            raceStaked = stake;
            if (stake > 0) p.Earn(-stake, LedgerCategory.Prizes, "Race stake: " + def.Name, Session.Now);
            raceSerial++;
            if (pending != null) Session.Progress.Log.Waypoint = null;
            raceSettled = false;
            Race = RaceSession.Start(City, def, mine, raceSerial * 7919UL + (ulong)p.PlaytimeSeconds, true, existingCar);
            Race.PlayerModel = Arcade;
            raceCars.Clear();
            for (int i = 1; i < Race.Entrants.Count; i++) if (Race.Entrants[i].Car >= 0) raceCars.Add(Race.Entrants[i].Car);
            if (def.Kind == RaceKind.Drag && Arcade != null) { dragManualWas = Arcade.ManualGearbox; Arcade.ManualGearbox = true; }
            raceGps.Clear();
            raceGps.Set(City.District, City.PlayerPosition, def.Route.PointAt(Math.Min(def.Route.Length, 2000)));
            pending = null;
            afterRace = 0;
            RaceUi.ShowRace(true);
            Camera.Snap();
            Hud.Toast(Loc.F("{0}  ·  {1}", def.Name, StakeText(def)), Ui.Gold);
            Session.Save();
            return true;
        }

        public static string StakeText(RaceDef def)
        {
            if (def.Side == SideRaceKind.Escort) return Loc.F("pays {0}", Ui.Credits(def.Purse));
            if (def.Kind == RaceKind.StateRace) return Loc.T("for the title");
            string s = def.Stake == RaceStake.Cash && def.Wager > 0 ? Loc.F("{0} each", Ui.Credits(def.Wager)) : def.Stake == RaceStake.Status ? Loc.T("for the ladder") : Loc.T("for fun");
            if (def.Purse > 0) s += "  ·  " + Loc.F("purse {0}", Ui.Credits(def.Purse));
            if (def.SponsorPay > 0) s += "  ·  " + Loc.F("{0} pays {1}", def.Sponsor, Ui.Credits(def.SponsorPay));
            return s;
        }

        void FinishRace()
        {
            if (raceSettled) return;
            raceSettled = true;
            var def = Race.Def;
            RestoreDrag();
            var rec = RaceSave;
            var pay = RaceStakes.Settle(rec, Race, raceStaked);
            var p = Session.Progress;
            if (pay.CashBack > 0) p.Earn(pay.CashBack, LedgerCategory.Prizes, "Race: " + def.Name, Session.Now);
            if (pendingSide != null) { rec.SideDone[pendingSide.Id] = RaceDay; pendingSide = null; }
            LastRacePayout = pay;
            RacesFinished++;
            afterRace = 0.01f;
            // Rival lines: the best-placed NPC talks.
            for (int i = 0; i < Race.Order.Length; i++)
            {
                var e = Race.Entrants[Race.Order[i]];
                if (e.Profile == null || e.IsClient || e.IsChaser) continue;
                bool beatMe = Race.Player.Dnf || e.Place < Race.Player.Place;
                pay.Lines.Add(e.Profile.Handle + ": \"" + (beatMe ? RaceLines.WinLine(e.Profile, RacesFinished) : RaceLines.LoseLine(e.Profile, RacesFinished)) + "\"");
                break;
            }
            ReportGameCenter(def, pay);
            bool won = Race.Phase == RacePhase.Finished && Race.Player.Place == 1 && !Race.Player.Dnf;
            if (won) { Audio.Sfx(Cue.Success); Haptics.Success(); raceViews.Celebrate(City.CurrentVehicle != null ? Units.ToWorld(City.CurrentVehicle.State.Position) : Camera.Cam.transform.position, pay.Title); Hud.Caption("[Crowd cheers]"); }
            else if (Race.Player.Dnf) Audio.Sfx(Cue.Failure);
            RaceUi.ShowResults(Race, pay);
            if (pay.Title) Notify(NoticeKind.Event, Loc.T("STATE RACE: you're Solara's Best Driver"), "RACING", false);
            Session.Save();
        }

        void RestoreDrag()
        {
            if (Race != null && Race.Def.Kind == RaceKind.Drag && Arcade != null) Arcade.ManualGearbox = dragManualWas;
        }

        void ReportGameCenter(RaceDef def, RacePayout pay)
        {
            var rec = RaceSave;
            GameCenterHooks.DriverPoints(rec.DriverPoints);
            if (Race.Phase != RacePhase.Finished || Race.Player.Dnf) return;
            double t = Race.Player.FinishTime;
            string region = RaceRegions.All[Mathf.Clamp(def.Region, 0, RaceRegions.All.Length - 1)].Key;
            switch (def.Kind)
            {
                case RaceKind.CoastRun: GameCenterHooks.CoastRun(t); break;
                case RaceKind.Sprint: case RaceKind.Highway: case RaceKind.MountainPass: GameCenterHooks.SprintFinished(region, t); break;
                case RaceKind.Circuit: GameCenterHooks.CircuitFinished(region, t); break;
                case RaceKind.Drift: GameCenterHooks.DriftScore((long)Race.Player.Score); break;
            }
            if (pay.Title) GameCenterHooks.StateRaceWon();
        }

        /// <summary>QUIT on the race HUD (or leaving for the title): a DNF, the stake is lost.</summary>
        public void QuitRace(bool settle = true)
        {
            if (!Racing) return;
            Race.Abort("Quit");
            if (settle) FinishRace();
            else { RestoreDrag(); Race = null; }
        }

        /// <summary>RESET on the race HUD: back on the road, +2 s.</summary>
        public void RaceReset()
        {
            if (Race != null && Race.ResetPlayer(City)) Camera.Snap();
        }

        /// <summary>SHIFT (drag races).</summary>
        public void RaceShift()
        {
            if (Race == null) return;
            Race.PlayerShift(VehicleDynamics.FixedStep);
        }

        /// <summary>The results card's CONTINUE.</summary>
        public void CloseRaceResults()
        {
            RaceUi.HideResults();
            RaceUi.ShowRace(false);
        }

        /// <summary>After a race: the NPC cars drive on; they leave the street out of sight (or after 45 s).</summary>
        void TickAfterRace(float dt)
        {
            if (afterRace <= 0 || Race == null) return;
            afterRace += dt;
            var cam = Units.ToSim(Camera.Cam.transform.position);
            bool all = true;
            for (int k = raceCars.Count - 1; k >= 0; k--)
            {
                int i = raceCars[k];
                if (i < 0 || i >= City.Vehicles.Count || City.Vehicles[i].Retired || City.CurrentVehicleIndex == i) { raceCars.RemoveAt(k); continue; }
                double d = (City.Vehicles[i].State.Position - cam).Length;
                if (d > 19200 || afterRace > 45f) { City.RetireVehicle(i); raceCars.RemoveAt(k); continue; }
                all = false;
            }
            if (all && !RaceUi.ResultsOpen) { Race = null; afterRace = 0; raceGps.Clear(); }
        }

        // MARK: Challenges (phase 21)

        void TickChallenges(float dt)
        {
            challengeCheck -= dt;
            if (challengeCheck > 0 && !ScriptForceChallenge) return;
            challengeCheck = 5f;
            if (challenger != null || Race != null || pending != null) return;
            var car = City.CurrentVehicle;
            double frac = car != null ? car.State.Speed / Math.Max(1, car.Spec.MaxSpeed) : 0;
            double now = Session.Now;
            float roll = UnityEngine.Random.value;
            bool go = ScriptForceChallenge ? car != null && !RaceBlocked
                : RaceStakes.ShouldChallenge(car != null, frac, RaceBlocked || CallRinging, City.Pursuit.Heat.Stars, now - lastChallengeAt, Night, roll);
            if (!go) return;
            ScriptForceChallenge = false;
            SpawnChallenger(car);
        }

        bool SpawnChallenger(CityVehicle me)
        {
            var rec = RaceSave;
            var region = RaceRegions.At(me.State.Position);
            int tier = RaceRoster.TierOf(me.Spec);
            var who = RaceStakes.PickChallenger(rec, region.Index, tier, raceSerial++ * 31UL + (ulong)Session.Now);
            if (who == null) return false;
            // From behind, in the next lane, rolling at the player's speed.
            var st = me.State;
            // Round 11: on road, with nothing parked or queued between the challenger and the player (NeonCore picks it).
            Vec2? at = RacePlanner.ChallengerSpot(City.District, City.Vehicles, st, City.CurrentVehicleIndex ?? -1);
            if (at == null) return false;
            int idx = City.ParkVehicle(who.Car, at.Value, st.Heading);
            var car = City.Vehicles[idx];
            car.Owned = false;
            car.Scripted = true;
            car.Spec = who.Spec;
            car.State = new VehicleState(at.Value, st.Heading, st.Forward * Math.Max(st.ForwardSpeed, 200));
            var phys = new RaceCarPhysics();
            phys.Reset();
            phys.TuneFor(who);
            int wager = RaceStakes.OfferWager(who.Skill, Session.Progress.Credits);
            var stake = RaceStakes.PickStake(UnityEngine.Random.value, wager);
            challenger = new Challenger
            {
                Who = who, Car = idx, Physics = phys, Stake = stake, Wager = stake == RaceStake.Cash ? wager : 0,
                Driver = new RaceDriver(who, who.Skill, raceSerial) { Mode = DriverMode.Alongside, Target = City.CurrentVehicleIndex ?? -1, Side = -1, Car = idx, Streets = City.District },
            };
            string stakeLine = challenger.Wager > 0 ? Ui.Credits(challenger.Wager) : null;
            var mem = rec.Rivals.TryGetValue(who.Id, out var m) ? m : null;
            challenger.Line = mem != null && mem.YouWon + mem.TheyWon > 0 && mem.Grudge >= 2 ? RaceLines.GrudgeLine((int)raceSerial, mem.YouWon, mem.TheyWon)
                : RaceLines.OfferLine(who, (int)raceSerial, stakeLine);
            lastChallengeAt = Session.Now;
            ChallengesOffered++;
            return true;
        }

        void StepChallenger(double dt)
        {
            var c = challenger;
            if (c.Car < 0 || c.Car >= City.Vehicles.Count || City.Vehicles[c.Car].Retired) { challenger = null; RaceUi.ShowChallenge(null); return; }
            if (City.CurrentVehicleIndex == c.Car) { challenger = null; RaceUi.ShowChallenge(null); return; }   // the player took their car
            var car = City.Vehicles[c.Car];
            if (Race != null && Race.Entrants.Count > 1 && Race.Entrants[1].Car == c.Car) { challenger = null; return; }
            var me = City.CurrentVehicle;
            if (me == null && !c.Leaving) { EndChallenge(false); return; }
            if (me != null) c.Driver.Target = City.CurrentVehicleIndex.Value;
            var input = c.Driver.Think(null, car, c.Physics.Drive, City.Vehicles, dt);
            c.Physics.Step(car, input, City.District, City.Weather, dt);
            c.Clock += (float)dt;
            if (c.Leaving) { c.LeaveClock += (float)dt; return; }
            var rel = car.State.Position - me.State.Position;
            double along = rel.Dot(me.State.Forward), across = Math.Abs(rel.Dot(me.State.Right));
            bool beside = Math.Abs(along) < 140 && across < 160 && me.State.Speed > 60;
            c.Alongside = beside ? c.Alongside + (float)dt : Math.Max(0, c.Alongside - (float)dt);
            if (!c.Offered && c.Alongside > 0.6f)
            {
                c.Offered = true;
                c.Clock = 0;
                raceViews.Flash(c.Car);
                Hud.Caption("[Engine revs]");
                Haptics.Selection();
                RaceUi.ShowChallenge(ChallengeText(c));
            }
            if (!c.Offered && c.Clock > 25f) { EndChallenge(false); return; }
            if (c.Offered)
            {
                c.Away = rel.Length > 900 ? c.Away + (float)dt : 0;
                if (!c.Accepting && (c.Away > 1.5f || c.Clock > 16f)) { Declined(); }
            }
        }

        string ChallengeText(Challenger c)
        {
            string stake = c.Stake == RaceStake.Cash ? Loc.F("{0} on it", Ui.Credits(c.Wager)) : c.Stake == RaceStake.Status ? Loc.T("for the ladder") : Loc.T("just for fun");
            return Loc.F("{0} · {1} · {2}\n\"{3}\"  ({4})", c.Who.Display, c.Who.Crew, c.Who.Spec.DisplayName, c.Line, stake);
        }

        void Declined()
        {
            var c = challenger;
            if (c == null || c.Leaving) return;
            RaceSave.ChallengesDeclined++;
            Hud.Toast(c.Who.Handle + ": \"" + RaceLines.DeclineLine((int)raceSerial) + "\"", Ui.Dim);
            EndChallenge(false);
        }

        void EndChallenge(bool now)
        {
            var c = challenger;
            RaceUi?.ShowChallenge(null);
            if (c == null) return;
            if (now) { if (c.Car >= 0 && c.Car < City.Vehicles.Count && City.CurrentVehicleIndex != c.Car) City.RetireVehicle(c.Car); challenger = null; return; }
            c.Leaving = true;
            c.Driver.Mode = DriverMode.Leave;
            c.LeaveClock = 0;
        }

        void TickChallengerLeaving()
        {
            var c = challenger;
            if (c == null || !c.Leaving) return;
            var cam = Units.ToSim(Camera.Cam.transform.position);
            if (c.Car >= City.Vehicles.Count) { challenger = null; return; }
            if ((City.Vehicles[c.Car].State.Position - cam).Length > 2500 || c.LeaveClock > 30f)
            {
                if (City.CurrentVehicleIndex != c.Car) City.RetireVehicle(c.Car);
                challenger = null;
            }
        }

        /// <summary>RACE on the challenge banner. Round 11: the road is planned in the background (the challenger keeps
        /// pace alongside meanwhile), starting where the cars will be at GO.</summary>
        public void AcceptChallenge()
        {
            var c = challenger;
            if (c == null || !c.Offered || c.Leaving || c.Accepting || City.CurrentVehicle == null || Planning) return;
            var me = City.CurrentVehicle;
            c.Accepting = true;
            RaceUi.ShowChallenge(null);
            RaceUi.Flash(Loc.T("ROLLING START"), Ui.Teal, 0.9f);
            var district = City.District;
            var pos = me.State.Position;
            double heading = me.State.Heading;
            ulong seed = raceSerial * 977UL;
            // The road starts where GO will be: the countdown's roll plus the planning moment.
            double lead = Math.Max(0, me.State.ForwardSpeed) * (RaceSession.CountdownSeconds + (PlanInBackground ? 0.25 : 0));
            int region = RaceRegions.At(pos).Index;
            Plan(() => RacePlanner.Challenge(district, pos, heading, seed, lead), def =>
            {
                if (challenger != c || c.Leaving || City.CurrentVehicle == null || c.Car < 0 || c.Car >= City.Vehicles.Count || City.Vehicles[c.Car].Retired)
                { if (challenger == c) { c.Accepting = false; EndChallenge(false); } return; }
                if (def == null) { Hud.Toast(Loc.T("No good road from here. Another time."), Ui.Sunset); c.Accepting = false; EndChallenge(false); return; }
                def.Field.Add(c.Who);
                def.Stake = c.Stake;
                def.Wager = c.Wager;
                def.RivalId = c.Who.Id;
                def.Region = region;
                int car = c.Car;
                challenger = null;
                if (!StartRace(def, car)) { City.RetireVehicle(car); return; }
                RaceSave.ChallengesTaken++;
            });
        }

        // MARK: Night meets (phase 21)

        void TickMeets(float dt)
        {
            var me = City.PlayerPosition;
            int near = -1;
            double best = 900 * 12.8;
            var meets = StateAnchors.All(AnchorKind.RaceMeet);
            if (Night && !RaceBlocked)
                for (int i = 0; i < meets.Count; i++)
                {
                    double d = (meets[i].Position - me).Length;
                    if (d < best) { best = d; near = i; }
                }
            if (near != raceMeetAt)
            {
                ClearRaceMeet();
                if (near >= 0) SpawnMeet(near, meets[near]);
            }
        }

        void SpawnMeet(int index, StateAnchor a)
        {
            raceMeetAt = index;
            var region = RaceRegions.ForName(a.Region);
            var list = new List<RacerProfile>();
            RaceRoster.OfRegion(region.Index, list);
            var f = Vec2.Unit(a.Heading);
            var r = new Vec2(f.Y, -f.X);
            for (int i = 0; i < list.Count && i < 5; i++)
            {
                // A row of parked tuned cars facing the crowd, nose in.
                var p = a.Position + f * (260 + (i % 2) * 40) + r * ((i - 2) * 72);
                if (City.District.SolidsNear(p, 22).Count > 0) continue;
                int idx = City.ParkVehicle(list[i].Car, p, a.Heading + Math.PI / 2);
                City.Vehicles[idx].Owned = false;
                City.Vehicles[idx].Spec = list[i].Spec;
                raceMeetCars.Add(idx);
                raceViews.PaintCar(idx, list[i]);
            }
            raceViews.ShowMeet(Units.ToWorld(a.Position), Units.Yaw(a.Heading), a.Index * 7919 + RaceDay, a.Position, City.District, humanPool);
            raceMeetKinds.Clear();
            raceMeetKinds.Add(RaceKind.Sprint);
            raceMeetKinds.Add(RaceKind.Circuit);
            raceMeetKinds.Add(RaceKind.Highway);
            raceMeetKinds.Add(RaceKind.Drag);
            raceMeetKinds.Add(RaceKind.Drift);
            if (region.Key == "mountains") raceMeetKinds.Add(RaceKind.MountainPass);
            if (region.Key == "coast" || region.Key == "portAurora" || region.Key == "bay") raceMeetKinds.Add(RaceKind.CoastRun);
        }

        void ClearRaceMeet()
        {
            for (int i = 0; i < raceMeetCars.Count; i++)
            {
                int idx = raceMeetCars[i];
                if (idx < City.Vehicles.Count && !City.Vehicles[idx].Retired && City.CurrentVehicleIndex != idx) City.RetireVehicle(idx);
            }
            raceMeetCars.Clear();
            raceViews?.HideMeet();
            raceMeetAt = -1;
            CloseMeetSheet();
        }

        public IReadOnlyList<RaceKind> MeetKinds => raceMeetKinds;
        public StateAnchor? MeetAnchor => raceMeetAt >= 0 ? StateAnchors.Get(AnchorKind.RaceMeet, raceMeetAt) : (StateAnchor?)null;

        /// <summary>The RACE MEET prompt.</summary>
        public void OpenMeetSheet()
        {
            if (raceMeetAt < 0) return;
            MeetOpen = true;
            RaceUi.OpenMeet();
        }

        public void CloseMeetSheet()
        {
            if (!MeetOpen) return;
            MeetOpen = false;
            RaceUi?.CloseSheet();
        }

        /// <summary>The meet's field for a race kind (three racers from this region, near the player's ladder place).</summary>
        public List<RacerProfile> MeetField(int count)
        {
            var a = MeetAnchor;
            int region = a != null ? RaceRegions.ForName(a.Value.Region).Index : 0;
            var list = new List<RacerProfile>();
            RaceRoster.OfRegion(region, list);
            int rank = RaceStakes.RegionRank(RaceSave, region);
            int from = Mathf.Clamp(rank - 3, 0, Math.Max(0, list.Count - count));
            return list.GetRange(from, Math.Min(count, list.Count - from));
        }

        /// <summary>START on the meet sheet: plans the race (once: it reads the real roads) and starts it, or sets the GPS to
        /// a start that's elsewhere (the coast run, the pass).</summary>
        public bool StartMeetRace(RaceKind kind, RaceStake stake, SideOffer side = null)
        {
            var a = MeetAnchor;
            if (a == null || Planning) return false;
            var district = City.District;
            var anchor = a.Value;
            ulong seed = (ulong)(RaceDay * 131 + anchor.Index * 17 + (int)kind);
            bool started = false;
            if (PlanInBackground) RaceUi.Flash(Loc.T("MAPPING THE ROUTE"), Ui.Teal, 0.8f);
            Plan(() => RacePlanner.AtMeet(district, anchor, kind, seed), def =>
            {
                if (def == null) { Hud.Toast(Loc.T("No road for that one tonight. Try another."), Ui.Sunset); return; }
                if (Racing) return;
                def.Stake = stake;
                int field = kind == RaceKind.Drag ? 1 : kind == RaceKind.Drift ? 2 : 3;
                foreach (var r in MeetField(field)) def.Field.Add(r);
                def.EntryFee = 200;
                def.Purse = kind == RaceKind.CoastRun || kind == RaceKind.MountainPass ? 8000 : 2500 + 500 * def.Field.Count;
                if (stake == RaceStake.Cash) def.Wager = Math.Max(250, RaceStakes.OfferWager(0.6, Session.Progress.Credits));
                if (side != null) ApplySide(def, side);
                started = BeginOrPend(def, side);
            });
            // Inline planning answers now; in the background the race starts (or the GPS is set) when the plan lands.
            return PlanInBackground ? Planning : started;
        }

        void ApplySide(RaceDef def, SideOffer side)
        {
            def.Side = side.Kind;
            switch (side.Kind)
            {
                case SideRaceKind.Sponsor:
                    def.Sponsor = side.Sponsor; def.SponsorPay = side.Pay; def.MaxHits = side.MaxHits;
                    def.Name = side.Sponsor + ": " + def.Name;
                    break;
                case SideRaceKind.Grudge:
                    var r = RaceRoster.ById(side.RivalId);
                    def.Field.Clear();
                    if (r != null) def.Field.Add(r);
                    def.Stake = RaceStake.Cash;
                    def.Wager = Math.Min(side.Wager, Math.Max(0, Session.Progress.Credits));
                    def.Purse = 4000;
                    def.RivalId = side.RivalId;
                    def.Name = "Grudge match: " + (r?.Handle ?? "?");
                    break;
            }
        }

        bool BeginOrPend(RaceDef def, SideOffer side)
        {
            pendingSide = side;
            double away = (def.Route.Start - City.PlayerPosition).Length;
            if (away < 400 * 12.8 && City.CurrentVehicle != null && (def.Kind != RaceKind.CoastRun && def.Kind != RaceKind.MountainPass || away < 300)) return StartRace(def);
            pending = def;
            CloseMeetSheet();
            SetRaceWaypoint(def.Route.Start);
            Hud.Toast(Loc.F("{0}: drive to the start ({1:0.0} km). GPS set.", def.Name, away / 12800.0), Ui.Teal);
            return true;
        }

        void SetRaceWaypoint(Vec2 at)
        {
            var snapped = GpsRoute.Snap(City.District, at);
            if (snapped == null) return;
            Session.Progress.Log.Waypoint = snapped;
            Gps.Set(City.District, City.PlayerPosition, snapped.Value);
        }

        /// <summary>A side mission from the board (phone or meet).</summary>
        public void StartSide(SideOffer o)
        {
            var meets = StateAnchors.All(AnchorKind.RaceMeet);
            if (meets.Count == 0) return;
            var from = meets[Mathf.Clamp(o.Meet, 0, meets.Count - 1)];
            RaceDef def;
            if (o.Kind == SideRaceKind.Escort)
            {
                var to = meets[Mathf.Clamp(o.ToMeet, 0, meets.Count - 1)];
                def = RacePlanner.Escort(City.District, from, to, o.Client);
                if (def == null) { Hud.Toast(Loc.T("The client can't get a route today."), Ui.Sunset); return; }
                def.Purse = RaceStakes.EscortPay(o, def.KmLength);
                var list = new List<RacerProfile>();
                RaceRoster.OfRegion(RaceRegions.ForName(from.Region).Index, list);
                def.Field.Add(list[Math.Min(2, list.Count - 1)]);
                def.Field.Add(list[Math.Min(4, list.Count - 1)]);
            }
            else
            {
                def = RacePlanner.AtMeet(City.District, from, o.Race, (ulong)(RaceDay * 131 + o.Meet));
                if (def == null) { Hud.Toast(Loc.T("No road for that one today."), Ui.Sunset); return; }
                var list = new List<RacerProfile>();
                RaceRoster.OfRegion(RaceRegions.ForName(from.Region).Index, list);
                for (int i = 1; i < 4 && i < list.Count; i++) def.Field.Add(list[i]);
                def.Stake = RaceStake.Status;
                ApplySide(def, o);
            }
            BeginOrPend(def, o);
        }

        int RaceDay => (int)(Session.Progress.PlaytimeSeconds / DaySeconds);

        void TickPending(float dt)
        {
            if (pending == null || Race != null) return;
            var car = City.CurrentVehicle;
            double d = (pending.Route.Start - City.PlayerPosition).Length;
            RaceUi.ShowPrompt(d < 600 && car != null ? Loc.T("START: ") + pending.Name : null, () => { var def = pending; StartRace(def); });
        }

        /// <summary>Cancels a race you were driving to.</summary>
        public void CancelPending()
        {
            pending = null;
            pendingSide = null;
            Session.Progress.Log.Waypoint = null;
            RaceUi.ShowPrompt(null, null);
        }

        // MARK: The State Race call (phase 25)

        void TickCall(float dt)
        {
            gcRankClock -= dt;
            if (gcRankClock <= 0)
            {
                gcRankClock = 180f;
                GameCenterService.LocalRank("driverPoints", r => gcRank = (int)Math.Min(int.MaxValue, Math.Max(0, r.Rank)));
            }
            callCheck -= dt;
            if (callCheck > 0 && !ScriptForceCall) return;
            callCheck = 20f;
            if (CallRinging) return;
            var rec = RaceSave;
            bool busy = Racing || pending != null || challenger != null || Phone.IsOpen || City.Pursuit.Heat.Stars > 0 || RaceBlocked;
            bool ring = ScriptForceCall ? !busy : RaceStakes.ShouldInvite(rec, gcRank, Session.Now, busy, UnityEngine.Random.value);
            if (!ring) return;
            ScriptForceCall = false;
            rec.InvitePending = true;
            rec.Invites++;
            rec.LastInviteAt = Session.Now;
            CallRinging = true;
            CallsRung++;
            Haptics.Success();
            Audio.MenuCue(Cue.Pickup);
            Hud.Caption("[Phone rings]");
            RaceUi.ShowCall(rec.Champion);
        }

        /// <summary>ANSWER / DECLINE on the incoming call, then ACCEPT / NOT NOW on what Rae says.</summary>
        public void AnswerCall(bool accept)
        {
            if (!CallRinging) return;
            CallRinging = false;
            var rec = RaceSave;
            rec.InvitePending = false;
            RaceUi.HideCall();
            if (!accept) { Hud.Toast(Loc.T("STATE RACE: Rae will call again."), Ui.Dim); Session.Save(); return; }
            var def = RacePlanner.StateRace(City.District);
            if (def == null) { Hud.Toast(Loc.T("STATE RACE: the route's closed tonight."), Ui.Sunset); return; }
            pending = def;
            pendingSide = null;
            SetRaceWaypoint(def.Route.Start);
            Notify(NoticeKind.Event, Loc.F("STATE RACE: be at {0}. The best driver in every region will be there.", StateAnchors.Get(AnchorKind.RaceMeet, 0).Name), "RACING", true);
            Session.Save();
        }

        // MARK: Ticks

        partial void StreetTickRacing10(float dt)
        {
            if (State != Mode.Playing) return;
            TickPlan();   // round 11: a route planned in the background has landed
            TickChallenges(dt);
            TickChallengerLeaving();
            TickMeets(dt);
            TickPending(dt);
            TickCall(dt);
            TickAfterRace(dt);
        }

        partial void TickRacing10(float dt)
        {
            if (RaceUi == null) return;
            // The pad: Use accepts a challenge / uses the race prompt; the keyboard's Q shifts in a drag.
            if (State == Mode.Playing && !Frozen)
            {
                if (Pad.Use && ChallengeOffered) AcceptChallenge();
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && kb.qKey.wasPressedThisFrame) RaceShift();
                if (kb != null && kb.rKey.wasPressedThisFrame && ChallengeOffered) AcceptChallenge();
            }
            // Meet prompt (on foot or in a car, slow, near the anchor) unless a race prompt is up.
            if (pending == null && raceMeetAt >= 0 && !Racing && Race == null)
            {
                var a = StateAnchors.Get(AnchorKind.RaceMeet, raceMeetAt);
                bool near = (a.Position - City.PlayerPosition).Length < 520 && City.Player.Speed < 140 && !MeetOpen;
                bool others = (LifeUi != null && LifeUi.PromptShown != null) || (HustleUi != null && HustleUi.PromptShown != null) || (LootUi != null && LootUi.PromptShown != null);
                RaceUi.ShowPrompt(near && !others ? Loc.F("RACE MEET: {0}", a.Name) : null, OpenMeetSheet);
            }
            else if (pending == null) RaceUi.ShowPrompt(null, null);
            // The minimap follows the race road (after the street GPS set its route this frame, before the HUD draws).
            if (Racing && City.CurrentVehicle != null)
            {
                FillRaceGps();
                Hud.Minimap.SetRoute(raceGps, Race.NextGate(0));
            }
            RaceUi.Tick(dt);
        }

        partial void LateRacing10(float dt, float realDt)
        {
            MapView.QuietAreas = Racing;   // round 11 integration
            if (raceViews == null) return;
            // Racers' paint and underglow, gates, the meet, flashes, confetti.
            for (int i = 0; i < raceCars.Count; i++)
            {
                var e = Race != null ? EntrantOfCar(raceCars[i]) : null;
                if (e?.Profile != null) raceViews.PaintCar(raceCars[i], e.Profile);
            }
            if (challenger != null) raceViews.PaintCar(challenger.Car, challenger.Who);
            raceViews.Tick(this, carViews, dt, realDt);
            if (Racing)
            {
                var g0 = Race.NextGate(0);
                var g1 = Race.NextGate(1);
                raceViews.Gates(g0, Race.GateHeading(0), g1, Race.GateHeading(1), Race.Def.Route.HalfWidth, Race.Player.NextCheckpoint + 1 >= Race.Def.TotalCheckpoints);
                // A little more speed in the picture while racing.
                if (!ReducedMotion && City.CurrentVehicle != null && Race.Phase == RacePhase.Racing)
                    Camera.Cam.fieldOfView = Mathf.Clamp(Camera.Cam.fieldOfView + 2.5f, 30f, 98f);
            }
            else raceViews.Gates(null, 0, null, 0, 0, false);
        }

        RaceEntrant EntrantOfCar(int car)
        {
            for (int i = 1; i < Race.Entrants.Count; i++) if (Race.Entrants[i].Car == car) return Race.Entrants[i];
            return null;
        }

        float gpsFill;
        void FillRaceGps()
        {
            gpsFill -= Time.unscaledDeltaTime;
            if (gpsFill > 0 && raceGps.Points.Count > 0) return;
            gpsFill = 0.25f;
            var route = Race.Def.Route;
            if (!raceGps.Active) raceGps.Set(City.District, City.PlayerPosition, route.PointAt(Math.Min(route.Length, 2000)));
            raceGps.Points.Clear();
            double from = route.Norm(Race.Player.Progress);
            double total = Race.Def.TotalLength;
            for (double s = 0; s < 25600 && Race.Player.Progress + s < total; s += 128) raceGps.Points.Add(route.PointAt(from + s));
        }

        // MARK: The smoke test

        /// <summary>Script: a challenger right now (the player must be driving).</summary>
        public bool ScriptChallenge()
        {
            if (City.CurrentVehicle == null) return false;
            if (challenger != null) EndChallenge(true);
            return SpawnChallenger(City.CurrentVehicle);
        }

        public int ChallengerCar => challenger?.Car ?? -1;

        /// <summary>Script: put the challenger beside the player so the offer shows.</summary>
        public void ScriptPullAlongside()
        {
            var c = challenger;
            var me = City.CurrentVehicle;
            if (c == null || me == null) return;
            var car = City.Vehicles[c.Car];
            car.State = new VehicleState(me.State.Position + me.State.Right * 62, me.State.Heading, me.State.Velocity);
        }

        public int MeetCarsShown => raceMeetCars.Count;
        /// <summary>Round 11 (People10/StreetLife11.cs): the parked meet cars, for their idle engines.</summary>
        public List<int> MeetCars => raceMeetCars;
        public void ScriptMeetAt(int index) { ClearRaceMeet(); SpawnMeet(index, StateAnchors.Get(AnchorKind.RaceMeet, index)); }
        public int RaceCarsOut => raceCars.Count;

        /// <summary>Script: the clock (night meets, renders).</summary>
        public void ScriptHour(float h) { hour = Mathf.Repeat(h, 24f); sky.SetHour(hour); }
        public float HourNow => hour;

        /// <summary>Script: end the running race now with the player in `place` (0 = did not finish) and settle it.</summary>
        public bool ScriptFinishRace(int place)
        {
            if (!Racing) return false;
            Race.ScriptFinish(place);
            FinishRace();
            return true;
        }

        public RaceViews RaceViews => raceViews;
    }
}
