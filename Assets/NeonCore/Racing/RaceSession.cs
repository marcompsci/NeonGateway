using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum RacePhase { Countdown, Racing, Finished, Aborted }

    public enum RaceEventKind { Light, Go, JumpStart, Checkpoint, MissedGate, Lap, Overtook, Overtaken, Finished, PlayerFinished, Dnf, Shift, Reset, ClientHit, Heat }

    public readonly struct RaceEvent
    {
        public readonly RaceEventKind Kind;
        /// <summary>Entrant index (0 = the player).</summary>
        public readonly int Entrant;
        public readonly double Value;
        public RaceEvent(RaceEventKind kind, int entrant, double value) { Kind = kind; Entrant = entrant; Value = value; }
    }

    /// <summary>One car in a race (the player is entrant 0).</summary>
    public sealed class RaceEntrant
    {
        public readonly RacerProfile Profile;
        public bool IsPlayer => Profile == null;
        public bool IsClient, IsChaser;
        public int Car;
        public RaceDriver Driver;
        public RaceCarPhysics Physics;
        public readonly DriftJudge Drift = new DriftJudge();
        public readonly DragBox Box = new DragBox();
        /// <summary>Distance along the race (laps unrolled), points.</summary>
        public double Progress;
        public int Hint;
        public double Lateral;
        public int NextCheckpoint;
        public bool Finished, Dnf;
        public string DnfReason;
        public double FinishTime;
        public double Penalty;
        public int Place;
        public double OffRoute;
        public double TopSpeed;
        public bool Far;
        internal double lastAlong;
        internal int lap;
        internal double farSpeed;
        internal bool started;
        internal double stuckRef, stuckClock;
        internal Vec2 lastVel;
        internal bool hasLastVel;

        public RaceEntrant(RacerProfile profile) { Profile = profile; }
        public string Name => Profile == null ? "You" : Profile.Handle;
        /// <summary>Time (finished) or estimate (still running) used for the results.</summary>
        public double ResultTime;
        public double Score => Drift.Total;
        /// <summary>Drift battles: the score used for the result (an unfinished AI run scaled to the full course).</summary>
        public double ProjectedScore;
    }

    /// <summary>
    /// Round 10: a running street race. The game builds it (RaceSession.Start puts the NPC cars into the city), then calls
    /// Step after every City.Step: countdown and start lights, the AI racers (same driving model and collisions as the
    /// player), checkpoints (a gate missed costs 5 s), laps, places, gaps, drift scoring, drag shifting, light police
    /// interest on high-heat races, finish and results. Off-screen racers far from the player follow the road at their
    /// pace without collision checks (cheap, and nothing streams in for them). Allocation-free per step.
    /// </summary>
    public sealed class RaceSession
    {
        public const double CountdownSeconds = 4.0;
        public const double MissPenalty = 5, ResetPenalty = 2, JumpStartPenalty = 2;
        public const double FarDistance = 15000;
        public const double OffRouteLimit = 25;

        public readonly RaceDef Def;
        public RacePhase Phase { get; private set; } = RacePhase.Countdown;
        public double Clock { get; private set; }
        public double CountdownLeft { get; private set; } = CountdownSeconds;
        public readonly List<RaceEntrant> Entrants = new List<RaceEntrant>();
        public RaceEntrant Player => Entrants[0];
        public readonly List<RaceEvent> Events = new List<RaceEvent>(16);
        /// <summary>Entrant indices in race order (leader first).</summary>
        public readonly int[] Order;
        public int Lights { get; private set; }
        public string EndReason { get; private set; }
        /// <summary>Escort: the client entrant (or -1).</summary>
        public int Client { get; private set; } = -1;
        public double ClientAway { get; private set; }
        public int PlayerHits { get; private set; }
        /// <summary>The player's driving model (the game sets VehicleDynamics.Arcade): drag shifts read its gearbox.</summary>
        public ArcadeDrive PlayerModel;

        double heatClock, playerLaunchClock = -1;
        bool launched;
        int prevPlace;

        RaceSession(RaceDef def, int n)
        {
            Def = def;
            Order = new int[n];
        }

        /// <summary>
        /// Puts the field into `city` (NPC cars appended to City.Vehicles, scripted, not the player's) and the player's car
        /// on the grid (standing start) or keeps it rolling (a challenge). `playerCar` = the player's vehicle index.
        /// </summary>
        public static RaceSession Start(City city, RaceDef def, int playerCar, ulong seed, bool placePlayer = true, int existingCar = -1)
        {
            int n = 1 + def.Field.Count + (def.Kind == RaceKind.Escort ? 1 : 0);
            var s = new RaceSession(def, n);
            var me = new RaceEntrant(null) { Car = playerCar, Physics = null };
            s.Entrants.Add(me);
            var route = def.Route;
            int slots = n;
            int playerSlot = Math.Min(1, n - 1);
            var pcar = city.Vehicles[playerCar];
            if (def.StandingStart && placePlayer)
            {
                var g = RacePlanner.GridSlot(route, playerSlot, slots, city.District);
                pcar.State = g;
            }
            int slot = 0;
            if (def.Kind == RaceKind.Escort)
            {
                // The client starts just ahead of the player.
                var cs = RacePlanner.GridSlot(route, 0, 2, city.District);
                var client = new RacerProfile("client", "Client", "Client", "", RacerAttitude.Cool, def.ClientCar, 0.7, def.Region, 0xE8E2D0, 0xFFFFFF, default, 0);
                var e = s.AddCar(city, client, cs, seed + 99);
                e.IsClient = true;
                e.Driver.Mode = DriverMode.Cruise;
                s.Client = s.Entrants.Count - 1;
            }
            for (int i = 0; i < def.Field.Count; i++)
            {
                if (slot == playerSlot) slot++;
                VehicleState st;
                if (def.Kind == RaceKind.Escort)
                {
                    // Chasers start well back and come after the client.
                    st = RacePlanner.GridSlot(route, 0, 2, city.District);
                    st.Position = st.Position - route.DirAt(0) * (900 + i * 160);
                }
                else if (def.StandingStart) st = RacePlanner.GridSlot(route, slot, slots, city.District);
                else
                {
                    // Rolling: beside the player.
                    st = pcar.State;
                    st.Position = st.Position + st.Right * (i % 2 == 0 ? 62 : -62) - st.Forward * (i / 2) * 120;
                }
                var e = s.AddCar(city, def.Field[i], st, seed + (ulong)i * 7919, i == 0 ? existingCar : -1);
                if (def.Kind == RaceKind.Escort)
                {
                    e.IsChaser = true;
                    e.Driver.Mode = DriverMode.Hunt;
                    e.Driver.Target = s.Entrants[s.Client].Car;
                }
                else e.Driver.Mode = def.StandingStart ? DriverMode.Hold : DriverMode.Alongside;
                e.Driver.Target = def.Kind == RaceKind.Escort ? e.Driver.Target : playerCar;
                e.Driver.Side = i % 2 == 0 ? -1 : 1;
                slot++;
            }
            for (int i = 0; i < s.Entrants.Count; i++)
            {
                var e = s.Entrants[i];
                var p = city.Vehicles[e.Car].State.Position;
                e.Hint = route.NearestIndex(p);
                e.lastAlong = route.Project(p, ref e.Hint, out e.Lateral);
                if (route.Loop && e.lastAlong > route.Length * 0.5) e.lap = -1;   // just behind the line of a loop
                e.Progress = Math.Max(0, e.lap * route.Length + e.lastAlong);
                s.Order[i] = i;
            }
            s.Lights = 0;
            return s;
        }

        RaceEntrant AddCar(City city, RacerProfile r, VehicleState st, ulong seed, int existing = -1)
        {
            // A challenger who pulled alongside keeps their car (and where it is).
            bool reuse = existing >= 0 && existing < city.Vehicles.Count && !city.Vehicles[existing].Retired;
            int idx = reuse ? existing : city.ParkVehicle(r.Car, st.Position, st.Heading);
            var car = city.Vehicles[idx];
            car.Owned = false;
            car.Scripted = true;
            car.Spec = r.Spec;
            if (!reuse) car.State = st;
            var e = new RaceEntrant(r)
            {
                Car = idx,
                Physics = new RaceCarPhysics(),
                Driver = new RaceDriver(r, r.Skill, seed) { Car = idx, Streets = city.District },
            };
            e.Physics.Reset();
            e.Physics.TuneFor(r.Id == "client" ? null : r);
            if (Def.Kind == RaceKind.Drag) e.Physics.Drive.ManualGearbox = true;
            Entrants.Add(e);
            return e;
        }

        /// <summary>Call after every City.Step (fixed step). `playerThrottle` = the player's throttle input this step.</summary>
        public void Step(City city, double playerThrottle, double dt)
        {
            Events.Clear();
            if (Phase == RacePhase.Finished || Phase == RacePhase.Aborted) { StepLeaving(city, dt); return; }
            var route = Def.Route;
            var vehicles = city.Vehicles;
            var me = Player;
            var myCar = me.Car >= 0 && me.Car < vehicles.Count ? vehicles[me.Car] : null;

            if (Phase == RacePhase.Countdown)
            {
                CountdownLeft -= dt;
                int lights = Math.Min(4, (int)Math.Floor((CountdownSeconds - CountdownLeft) / (CountdownSeconds / 4)) + 0);
                if (lights > Lights) { Lights = lights; Events.Add(new RaceEvent(RaceEventKind.Light, 0, lights)); }
                if (Def.StandingStart && myCar != null)
                {
                    // The grid holds: the player's car waits on its slot (revving is fine).
                    myCar.State.Velocity = Vec2.Zero;
                }
                StepAi(city, dt, false);
                if (CountdownLeft <= 0)
                {
                    Phase = RacePhase.Racing;
                    Clock = 0;
                    Events.Add(new RaceEvent(RaceEventKind.Go, 0, 0));
                    for (int i = 1; i < Entrants.Count; i++)
                    {
                        var e = Entrants[i];
                        if (e.IsClient) e.Driver.Mode = DriverMode.Cruise;
                        else if (e.IsChaser) e.Driver.Mode = DriverMode.Hunt;
                        else e.Driver.Mode = Def.Kind == RaceKind.Drift ? DriverMode.Drift : Def.Kind == RaceKind.Drag ? DriverMode.Drag : DriverMode.Race;
                        if (!Def.StandingStart) e.Driver.Reaction = Math.Min(e.Driver.Reaction, 0.15);
                    }
                    playerLaunchClock = 0;
                    // Rolling start: more than 60 m clear ahead at GO is a jump start.
                    if (!Def.StandingStart && myCar != null)
                    {
                        double lead = 0;
                        for (int i = 1; i < Entrants.Count; i++)
                        {
                            var o = vehicles[Entrants[i].Car].State.Position;
                            lead = Math.Max(lead, (myCar.State.Position - o).Dot(myCar.State.Forward));
                        }
                        if (lead > 770) { me.Penalty += JumpStartPenalty; Events.Add(new RaceEvent(RaceEventKind.JumpStart, 0, JumpStartPenalty)); }
                    }
                }
                return;
            }

            Clock += dt;
            // The player's launch and drag gearbox.
            if (myCar != null)
            {
                if (!launched && playerLaunchClock >= 0)
                {
                    playerLaunchClock += dt;
                    if (playerThrottle > 0.5) { launched = true; if (Def.Kind == RaceKind.Drag) me.Box.Launch(playerLaunchClock); }
                }
                if (Def.Kind == RaceKind.Drag)
                {
                    if (PlayerModel != null && PlayerModel.ManualGearbox) me.Box.Sync(PlayerModel.Core, dt);
                    me.Box.Apply(ref myCar.State, myCar.Spec, playerThrottle, dt);
                }
                me.TopSpeed = Math.Max(me.TopSpeed, myCar.State.Speed);
            }

            StepAi(city, dt, true);
            // Racers bump each other and the player like any two cars.
            for (int i = 0; i < Entrants.Count; i++)
            {
                if (Entrants[i].Car < 0) continue;
                for (int j = i + 1; j < Entrants.Count; j++)
                {
                    if (Entrants[j].Car < 0 || (Entrants[i].Far && Entrants[j].Far)) continue;
                    if (i == 0 && city.CurrentVehicleIndex != me.Car) continue;
                    double hit = RaceCarPhysics.Bump(vehicles[Entrants[i].Car], vehicles[Entrants[j].Car]);
                    if (hit > 90)
                    {
                        if (i == 0) PlayerHits++;
                        if (Entrants[j].IsClient && Entrants[i].IsChaser || Entrants[i].IsClient && Entrants[j].IsChaser)
                            Events.Add(new RaceEvent(RaceEventKind.ClientHit, Client, hit));
                    }
                }
            }

            // Progress, gates, laps, finish.
            for (int i = 0; i < Entrants.Count; i++) Track(city, i, dt);

            // Escort: the client is the race.
            if (Def.Kind == RaceKind.Escort && Client >= 0)
            {
                var c = Entrants[Client];
                var cv = vehicles[c.Car];
                if (cv.IsWrecked) { End(RacePhase.Aborted, "The client's car was wrecked"); return; }
                double away = myCar == null || city.CurrentVehicleIndex != me.Car ? 1e9 : (myCar.State.Position - cv.State.Position).Length;
                ClientAway = away > 3000 ? ClientAway + dt : 0;
                if (ClientAway > 30) { End(RacePhase.Aborted, "You left the client behind"); return; }
                if (c.Finished) { me.Finished = true; me.FinishTime = Clock; End(RacePhase.Finished, "Delivered"); return; }
            }

            // Police: a high-heat race seen by a patrol turns up the heat.
            if (Def.Heat && myCar != null)
            {
                heatClock += dt;
                if (heatClock >= 1)
                {
                    heatClock = 0;
                    if (city.Pursuit.IsSeen && myCar.State.Speed > myCar.Spec.MaxSpeed * 0.5)
                    {
                        city.Pursuit.Add(HeatEvent.MissionEvent(Def.Kind == RaceKind.StateRace ? 6 : 4));
                        Events.Add(new RaceEvent(RaceEventKind.Heat, 0, 0));
                    }
                }
            }

            SortOrder();
            int place = Player.Place;
            if (prevPlace != 0 && place != prevPlace && Def.Kind != RaceKind.Escort && Def.Kind != RaceKind.Drift)
                Events.Add(new RaceEvent(place < prevPlace ? RaceEventKind.Overtook : RaceEventKind.Overtaken, 0, place));
            prevPlace = place;

            if (me.Finished && Def.Kind != RaceKind.Escort) { End(RacePhase.Finished, "Finished"); return; }
            if (me.Dnf) End(RacePhase.Aborted, me.DnfReason);
        }

        void StepAi(City city, double dt, bool racing)
        {
            var route = Def.Route;
            var vehicles = city.Vehicles;
            var me = Player;
            var myPos = me.Car >= 0 && me.Car < vehicles.Count ? vehicles[me.Car].State.Position : city.PlayerPosition;
            for (int i = 1; i < Entrants.Count; i++)
            {
                var e = Entrants[i];
                if (e.Car < 0 || e.Car >= vehicles.Count) continue;
                var car = vehicles[e.Car];
                if (car.Retired) continue;
                if (city.CurrentVehicleIndex == e.Car) { e.Dnf = true; e.DnfReason = "lost their car"; e.Car = -1; continue; }
                if (e.Finished || e.Dnf)
                {
                    // Over the line: roll on and ease off.
                    car.State.Velocity = car.State.Velocity * Math.Pow(0.6, dt);
                    car.State.Position += car.State.Velocity * dt;
                    continue;
                }
                // Knocked by the player or by traffic since our last step (their moves shove us): hull damage, the same
                // rule the player's car has for hard hits.
                if (e.hasLastVel && !e.Far)
                {
                    double dv = (car.State.Velocity - e.lastVel).Length;
                    if (dv > City.HardHitSpeed * 0.5) { car.Damage += 1; e.Physics.Hits++; e.Physics.Drive.NotifyImpact(); }
                }
                e.Driver.LeadOverPlayer = (e.Progress - me.Progress) / 12.8;
                double dist = (car.State.Position - myPos).Length;
                e.Far = racing && dist > FarDistance && !e.IsClient && Def.Kind != RaceKind.Drag;
                if (e.Far) { StepFar(e, car, dt); continue; }
                if (e.farSpeed > 0) { e.farSpeed = 0; e.Driver.ClearStuck(); }
                VehicleInput input;
                if (racing && !e.started)
                {
                    if (Clock >= e.Driver.Reaction) { e.started = true; if (Def.Kind == RaceKind.Drag) e.Box.Launch(e.Driver.Reaction); }
                }
                bool hold = racing && !e.started && Def.StandingStart;
                input = hold ? new VehicleInput() : e.Driver.Think(route, car, e.Physics.Drive, vehicles, dt);
                if (!racing && Def.StandingStart) { input = new VehicleInput(); car.State.Velocity = Vec2.Zero; }
                e.Physics.Step(car, input, city.District, city.Weather, dt);
                if (Def.Kind == RaceKind.Drag && racing && e.started)
                {
                    // Shift at the driver's point (a real manual gearbox).
                    double jitter = (Math.Sin(Clock * 3.1 + i * 1.7) + Math.Sin(Clock * 7.3 + i)) * 0.5;
                    e.Box.Sync(e.Physics.Drive.Core, dt);
                    if (e.Box.CanShift && e.Box.Rpm >= DragBox.AiShiftAt(e.Driver.Skill, jitter)) { e.Box.Up(); e.Physics.Drive.ShiftUp(); }
                    e.Box.Apply(ref car.State, car.Spec, input.Throttle, dt);
                }
                e.Physics.Drive.Sense(car.State, car.Spec, vehicles, e.Car, dt);
                e.lastVel = car.State.Velocity;
                e.hasLastVel = true;
                e.TopSpeed = Math.Max(e.TopSpeed, car.State.Speed);
                if (car.IsWrecked) { e.Dnf = true; e.DnfReason = "wrecked"; Events.Add(new RaceEvent(RaceEventKind.Dnf, i, 0)); }
            }
        }

        /// <summary>Off-screen: along the road at the racer's pace (corner speeds, skill), no collision checks.</summary>
        void StepFar(RaceEntrant e, CityVehicle car, double dt)
        {
            var route = Def.Route;
            double along = route.Norm(e.Progress);
            double radius = route.RadiusAt(along + 200, 260);
            double max = car.Spec.MaxSpeed * e.Driver.SpeedCap;
            double target = Math.Min(max * 0.97, RaceDriver.CornerSpeed(car.Spec, radius, 0.78 + 0.17 * e.Driver.Skill));
            if (e.IsChaser) target = max * 0.9;
            double v = e.farSpeed > 0 ? e.farSpeed : Math.Max(100, car.State.Speed);
            v = v < target ? Math.Min(target, v + car.Spec.Acceleration * 0.7 * dt) : Math.Max(target, v - car.Spec.BrakeForce * 0.6 * dt);
            e.farSpeed = v;
            double next = along + v * dt;
            var dir = route.DirAt(next);
            car.State = new VehicleState(route.PointAt(next), Math.Atan2(dir.Y, dir.X), dir * v);
            e.Hint = route.IndexAt(next);
        }

        void Track(City city, int i, double dt)
        {
            var e = Entrants[i];
            if (e.Finished || e.Dnf || e.Car < 0) return;
            var route = Def.Route;
            var vehicles = city.Vehicles;
            if (e.Car >= vehicles.Count) return;
            var car = vehicles[e.Car];
            bool inCar = !e.IsPlayer || city.CurrentVehicleIndex == e.Car;
            var pos = inCar ? car.State.Position : city.PlayerPosition;
            double along = route.Project(pos, ref e.Hint, out e.Lateral);
            if (route.Loop)
            {
                if (along - e.lastAlong < -route.Length * 0.5) e.lap++;
                else if (along - e.lastAlong > route.Length * 0.5) e.lap--;
            }
            e.lastAlong = along;
            double progress = e.lap * route.Length + along;
            double gained = progress - e.Progress;
            if (gained > -2000) e.Progress = Math.Max(e.Progress, progress);
            if (!e.IsPlayer) e.Driver.NoteProgress(Math.Max(0, gained), dt);

            // Gates.
            int perLap = route.Checkpoints.Count;
            int total = perLap * Math.Max(1, Def.Laps);
            while (e.NextCheckpoint < total)
            {
                int lapIdx = e.NextCheckpoint / perLap;
                double cp = lapIdx * route.Length + route.Checkpoints[e.NextCheckpoint % perLap];
                if (e.Progress < cp) break;
                var gate = route.PointAt(route.Checkpoints[e.NextCheckpoint % perLap]);
                bool missed = !e.Far && (pos - gate).Length > route.GateRadius && e.NextCheckpoint % perLap != perLap - 1;
                e.NextCheckpoint++;
                if (missed && Def.Kind != RaceKind.Escort) { e.Penalty += MissPenalty; Events.Add(new RaceEvent(RaceEventKind.MissedGate, i, MissPenalty)); }
                else if (e.NextCheckpoint < total) Events.Add(new RaceEvent(e.NextCheckpoint % perLap == 0 ? RaceEventKind.Lap : RaceEventKind.Checkpoint, i, e.NextCheckpoint));
            }
            if (e.NextCheckpoint >= total)
            {
                e.Finished = true;
                e.FinishTime = Clock + e.Penalty;
                e.Drift.Bank();
                Events.Add(new RaceEvent(e.IsPlayer ? RaceEventKind.PlayerFinished : RaceEventKind.Finished, i, e.FinishTime));
                return;
            }

            // Drift scoring.
            if (Def.Kind == RaceKind.Drift && inCar)
            {
                double slip = e.IsPlayer ? (VehicleDynamics.Arcade != null ? VehicleDynamics.Arcade.SlipAngle : SlipOf(car.State)) : e.Physics.Drive.SlipAngle;
                bool hit = e.IsPlayer ? false : e.Physics.LastImpact > 120;
                e.Drift.Step(slip, car.State.Speed / Math.Max(1, car.Spec.MaxSpeed), e.Lateral, hit, dt);
            }

            // The player: off the route, or out of the car, for too long ends it.
            if (e.IsPlayer)
            {
                bool off = !inCar || Math.Abs(e.Lateral) > 1100;
                e.OffRoute = off ? e.OffRoute + dt : Math.Max(0, e.OffRoute - dt * 2);
                if (e.OffRoute > OffRouteLimit) { e.Dnf = true; e.DnfReason = inCar ? "Lost the route" : "Left the car"; }
                if (inCar && car.IsWrecked) { e.Dnf = true; e.DnfReason = "Wrecked"; }
            }
            else if (!e.IsChaser && Stuck(e, dt))
            {
                Place(car, route, route.Norm(e.Progress));
                e.Driver.ClearStuck();
                e.Penalty += ResetPenalty;
                Events.Add(new RaceEvent(RaceEventKind.Reset, i, ResetPenalty));
            }
        }

        /// <summary>No real progress (8 m) in 6 seconds.</summary>
        static bool Stuck(RaceEntrant e, double dt)
        {
            if (e.Progress > e.stuckRef + 100) { e.stuckRef = e.Progress; e.stuckClock = 0; return false; }
            e.stuckClock += dt;
            if (e.stuckClock < 6) return false;
            e.stuckClock = 0;
            e.stuckRef = e.Progress;
            return true;
        }

        static double SlipOf(VehicleState s) => Math.Atan2(s.SidewaysSpeed, Math.Max(Math.Abs(s.ForwardSpeed), 1));

        /// <summary>The SHIFT button in a drag: judges the shift (and shifts the player's gearbox when it is in manual).</summary>
        public DragBox.Shift PlayerShift(double dt = 0)
        {
            if (Def.Kind != RaceKind.Drag || Phase != RacePhase.Racing) return DragBox.Shift.None;
            var box = Player.Box;
            if (PlayerModel != null && PlayerModel.ManualGearbox) box.Sync(PlayerModel.Core, dt);
            if (!box.CanShift) return DragBox.Shift.None;
            var k = box.Up();
            if (PlayerModel != null && PlayerModel.ManualGearbox) PlayerModel.ShiftUp();
            Events.Add(new RaceEvent(RaceEventKind.Shift, 0, (int)k));
            return k;
        }

        /// <summary>The RESET button (and stuck AI): back on the road where you are on the route, stopped, facing the right way, +2 s.</summary>
        public bool ResetPlayer(City city)
        {
            if (Phase != RacePhase.Racing) return false;
            var e = Player;
            if (city.CurrentVehicleIndex != e.Car) return false;
            Place(city.Vehicles[e.Car], Def.Route, Def.Route.Norm(e.Progress));
            e.Penalty += ResetPenalty;
            e.OffRoute = 0;
            Events.Add(new RaceEvent(RaceEventKind.Reset, 0, ResetPenalty));
            return true;
        }

        static void Place(CityVehicle car, RaceRoute route, double along)
        {
            var dir = route.DirAt(along);
            car.State = new VehicleState(route.PointAt(along), Math.Atan2(dir.Y, dir.X));
        }

        /// <summary>Puts a stuck AI racer back on the road (the same reset the player has).</summary>
        public void ResetRacer(City city, int i)
        {
            var e = Entrants[i];
            if (e.IsPlayer || e.Car < 0) return;
            Place(city.Vehicles[e.Car], Def.Route, Def.Route.Norm(e.Progress));
            e.Driver.ClearStuck();
        }

        void SortOrder()
        {
            int n = Entrants.Count;
            for (int i = 0; i < n; i++) Order[i] = i;
            // Insertion sort (n ≤ 9): finished first by time, then by score (drift) or progress.
            for (int i = 1; i < n; i++)
            {
                int k = Order[i];
                int j = i - 1;
                while (j >= 0 && Ahead(k, Order[j])) { Order[j + 1] = Order[j]; j--; }
                Order[j + 1] = k;
            }
            for (int i = 0; i < n; i++) Entrants[Order[i]].Place = i + 1;
        }

        bool Ahead(int a, int b)
        {
            var x = Entrants[a];
            var y = Entrants[b];
            if (x.IsClient != y.IsClient) return y.IsClient;
            if (x.Dnf != y.Dnf) return !x.Dnf;
            if (Def.ScoredByDrift && Phase != RacePhase.Countdown) return x.Score > y.Score;
            if (x.Finished && y.Finished) return x.FinishTime < y.FinishTime;
            if (x.Finished != y.Finished) return x.Finished;
            return x.Progress - x.Penalty * 300 > y.Progress - y.Penalty * 300;
        }

        /// <summary>Gap in seconds to the car one place ahead (negative = to the car behind when leading).</summary>
        public double GapAhead()
        {
            var me = Player;
            int idx = -1;
            for (int i = 0; i < Order.Length; i++) if (Order[i] == 0) { idx = i; break; }
            if (idx < 0) return 0;
            int other = idx > 0 ? Order[idx - 1] : (Order.Length > 1 ? Order[1] : 0);
            if (other == 0) return 0;
            double pace = Math.Max(250, me.Progress / Math.Max(1, Clock));
            double gap = (Entrants[other].Progress - me.Progress) / pace + (me.Penalty - Entrants[other].Penalty);
            return idx > 0 ? Math.Max(0, gap) : Math.Min(0, gap);
        }

        public int RacersCount
        {
            get { int n = 0; for (int i = 0; i < Entrants.Count; i++) if (!Entrants[i].IsClient && !Entrants[i].IsChaser) n++; return n; }
        }

        /// <summary>The lap the player is on (1-based).</summary>
        public int PlayerLap => Math.Min(Math.Max(1, Def.Laps), 1 + Player.NextCheckpoint / Math.Max(1, Def.Route.Checkpoints.Count));

        /// <summary>The player's next gate point (for the gate marker / GPS), or null when done.</summary>
        public Vec2? NextGate(int ahead = 0)
        {
            var route = Def.Route;
            int perLap = route.Checkpoints.Count;
            int idx = Player.NextCheckpoint + ahead;
            if (perLap == 0 || idx >= perLap * Math.Max(1, Def.Laps)) return null;
            return route.PointAt(route.Checkpoints[idx % perLap]);
        }

        public double GateHeading(int ahead = 0)
        {
            var route = Def.Route;
            int perLap = route.Checkpoints.Count;
            int idx = Player.NextCheckpoint + ahead;
            return perLap == 0 ? 0 : route.HeadingAt(route.Checkpoints[idx % perLap] - 1);
        }

        /// <summary>Gives up (the player quit, got busted...).</summary>
        public void Abort(string reason)
        {
            if (Phase == RacePhase.Finished || Phase == RacePhase.Aborted) return;
            Player.Dnf = true;
            Player.DnfReason = reason;
            End(RacePhase.Aborted, reason);
        }

        void End(RacePhase phase, string reason)
        {
            Phase = phase;
            EndReason = reason;
            // Everyone still running gets an estimated time from their pace (or drift score extrapolated).
            double total = Def.TotalLength;
            for (int i = 0; i < Entrants.Count; i++)
            {
                var e = Entrants[i];
                if (e.Finished) { e.ResultTime = e.FinishTime; continue; }
                double pace = Math.Max(220, e.Progress / Math.Max(1, Clock));
                e.ResultTime = e.Dnf ? double.PositiveInfinity : Clock + Math.Max(0, total - e.Progress) / pace + e.Penalty;
                if (Def.ScoredByDrift && !e.Dnf && e.Progress > 0) e.Drift.Bank();
            }
            if (Def.ScoredByDrift)
            {
                // Unfinished AI scores scale to the full course.
                for (int i = 1; i < Entrants.Count; i++)
                {
                    var e = Entrants[i];
                    if (!e.Finished && !e.Dnf && e.Progress > 0 && total > 0) e.ProjectedScore = e.Score * Math.Min(3, total / e.Progress);
                    else e.ProjectedScore = e.Score;
                }
                Player.ProjectedScore = Player.Score;
            }
            // Final order on result times.
            int n = Entrants.Count;
            for (int i = 0; i < n; i++) Order[i] = i;
            for (int i = 1; i < n; i++)
            {
                int k = Order[i];
                int j = i - 1;
                while (j >= 0 && FinalAhead(k, Order[j])) { Order[j + 1] = Order[j]; j--; }
                Order[j + 1] = k;
            }
            for (int i = 0; i < n; i++) Entrants[Order[i]].Place = i + 1;
            Events.Add(new RaceEvent(RaceEventKind.Finished, 0, phase == RacePhase.Finished ? 1 : 0));
            for (int i = 1; i < Entrants.Count; i++) if (Entrants[i].Driver != null && !Entrants[i].IsClient) { Entrants[i].Driver.Mode = DriverMode.Leave; }
        }

        bool FinalAhead(int a, int b)
        {
            var x = Entrants[a];
            var y = Entrants[b];
            if (x.IsClient != y.IsClient) return y.IsClient;
            if (x.IsChaser != y.IsChaser) return y.IsChaser;
            if (x.Dnf != y.Dnf) return !x.Dnf;
            if (Def.ScoredByDrift) return x.ProjectedScore > y.ProjectedScore;
            return x.ResultTime < y.ResultTime;
        }

        /// <summary>After the finish: the NPC cars drive on and away (the game retires them out of sight).</summary>
        void StepLeaving(City city, double dt)
        {
            var vehicles = city.Vehicles;
            for (int i = 1; i < Entrants.Count; i++)
            {
                var e = Entrants[i];
                if (e.Car < 0 || e.Car >= vehicles.Count) continue;
                var car = vehicles[e.Car];
                if (car.Retired || city.CurrentVehicleIndex == e.Car) continue;
                if (car.IsWrecked) { car.State.Velocity = car.State.Velocity * Math.Pow(0.3, dt); car.State.Position += car.State.Velocity * dt; continue; }
                var input = e.Driver.Think(Def.Route, car, e.Physics.Drive, vehicles, dt);
                if (e.Finished || e.Progress >= Def.TotalLength - 50) input = new VehicleInput(brake: car.State.Speed > 30 ? 0.6 : 0, steer: input.Steer);
                e.Physics.Step(car, input, city.District, city.Weather, dt);
            }
        }

        /// <summary>Scripts / tests: end the race now with the player in `playerPlace` (0 = did not finish) and the NPC racers
        /// filling the other places in field order.</summary>
        public void ScriptFinish(int playerPlace)
        {
            if (playerPlace <= 0) { Abort("Did not finish"); return; }
            Phase = RacePhase.Racing;
            Clock = 100;
            int k = 1;
            for (int i = 0; i < Entrants.Count; i++)
            {
                var e = Entrants[i];
                e.Finished = true;
                e.Progress = Def.TotalLength;
                if (e.IsPlayer) e.FinishTime = 100 + playerPlace;
                else { if (k == playerPlace) k++; e.FinishTime = 100 + k; k++; }
            }
            End(RacePhase.Finished, "Finished");
        }

        public bool PlayerWon => Phase == RacePhase.Finished && Player.Place == 1;
    }
}
