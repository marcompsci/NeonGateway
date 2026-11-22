using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 5 of the game, wired into the street loop (the hooks are called from GameFeatures.cs and Bootstrap.cs):
    /// the signals' phases on the city's lamps, red lights, Harbor Patrol's roadblocks / PIT / search cones and the heat
    /// status, hiding and the body-shop respray, car swaps, the lent delivery scooter and tow truck (with the hooked car),
    /// the race series' rival ghost, the Sundial skate plaza, the GPS route and ground arrow, taxi fast travel with a
    /// fade, discovering neighbourhoods and landmarks, and the radio host's captions. Everything new is saved in
    /// `PlayerProgress.Log`.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public GpsRoute Gps { get; private set; }
        public RadioHost Host { get; private set; }
        public SkatePlaza Skate { get; private set; }
        public StreetLifeViews LifeViews { get; private set; }
        /// <summary>The cab is on its way (the screen fades; the street waits).</summary>
        public bool TaxiRiding { get; private set; }
        /// <summary>Height of the rider above the plaza in a skate jump (metres) — for the player's pose.</summary>
        public float SkateAirHeight => Skate != null && Skate.Active ? (float)Skate.AirHeight : 0f;
        /// <summary>The street vehicle a job lent (scooter, tow truck), or -1.</summary>
        public int JobVehicle => jobVehicle;
        /// <summary>The broken-down car of a tow job is on the hook.</summary>
        public bool TowHooked => towView != null;
        public int Discovered { get; private set; }
        public int Resprayed { get; private set; }

        int jobVehicle = -1, brokenCar = -1, trickIndex;
        VehicleView towView;
        float discoverClock, resprayCooldown, seenWarnCooldown, skateOutside, taxiT, activityClock;
        Vec2 skatePrev, taxiTo;
        double taxiHeading;
        string taxiArea;
        RadioTrack hostTrack;
        ZoneID? gpsZone;
        float gpsRetry;
        Image taxiFade;
        int skateScoreShown = -1, skateSecondsShown = -1, skateCallsShown = -1;
        string skateLine;
        readonly List<string> found = new List<string>(4);
        static readonly SkateSession.Trick[] TrickOrder = { SkateSession.Trick.Ollie, SkateSession.Trick.Kickflip, SkateSession.Trick.Shuvit };

        const string StatusRoadblock = "ROADBLOCK AHEAD", StatusGarage = "IN THE GARAGE · COOLING FAST",
                     StatusHidden = "HIDDEN · COOLING FAST", StatusCooling = "OUT OF SIGHT · COOLING";

        void InitRound5()
        {
            Gps = new GpsRoute();
            Host = new RadioHost((ulong)Environment.TickCount);
            Skate = new SkatePlaza();
            LifeViews = new StreetLifeViews(world, District.PortAurora);
            var fade = Ui.Rect("TaxiFade", menus);
            Ui.Stretch(fade);
            taxiFade = fade.gameObject.AddComponent<Image>();
            taxiFade.color = new Color(0, 0, 0, 0);
            taxiFade.raycastTarget = false;
            fade.gameObject.SetActive(false);
            // The race rivals' lines take a moment to work out: do it off the main thread so the Jobs app doesn't hitch.
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { for (int i = 0; i < RaceSeries.Count; i++) RaceSeries.Def(i); }
                catch (Exception e) { Debug.LogWarning("[NG] race rivals: " + e.Message); }
            });
        }

        // MARK: Smoke-test hooks

        /// <summary>The punch button, pressed (a trick on the board).</summary>
        public void ScriptPunch() => wantStrike = Strike.Jab;

        /// <summary>Ends the skate line now and files it.</summary>
        public void ScriptEndSkate() => EndSkate(true);

        /// <summary>A new city: the waypoint comes back from the save.</summary>
        void CityBuiltRound5()
        {
            if (Gps == null) return;
            Gps.Clear();
            gpsZone = null;
            if (Session.Progress.Log.Waypoint is Vec2 w) Gps.Set(City.District, City.PlayerPosition, w);
        }

        void ResetRound5()
        {
            EndSkate(false);
            EndJobVehicle();
            TaxiRiding = false;
            if (taxiFade != null) taxiFade.gameObject.SetActive(false);
            Gps?.Clear();
            gpsZone = null;
        }

        void CloseRound5()
        {
            EndSkate(false);
            if (TaxiRiding) FinishTaxi();
        }

        // MARK: Per fixed step

        void StepRound5(List<CityEvent> events)
        {
            var p = Session.Progress;
            int trickPoints = 0;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case CityEventKind.RanRedLight:
                        p.Log.RedLights++;
                        if (e.Flag) { Hud.Toast("Ran a red in front of Harbor Patrol", Ui.Danger); Hud.Caption("[Siren whoop]"); }
                        break;
                    case CityEventKind.Roadblock:
                        p.Log.Roadblocks++;
                        Hud.Toast("ROADBLOCK AHEAD", Ui.Danger);
                        Hud.Caption("[Radio: units setting a roadblock]");
                        break;
                    case CityEventKind.PitManeuver:
                        Hud.Toast("PIT! Hold it straight", Ui.Danger);
                        Camera.Impact((float)Math.Max(0.4, e.Amount));
                        Haptics.Impact((float)e.Amount);
                        break;
                    case CityEventKind.SwitchedRide:
                        p.Log.CarSwitches++;
                        Hud.Toast("Quiet swap: they lost your description", Ui.Teal);
                        break;
                    case CityEventKind.BusStopped:
                        if (City.Life?.Line != null && (City.PlayerPosition - City.Life.Line.Stops[e.Id].Position).Length < 900) Hud.Caption("[Bus doors hiss]");
                        break;
                    case CityEventKind.TrickLanded:
                        trickPoints += e.Points;
                        break;
                    case CityEventKind.Exited:
                    case CityEventKind.Entered:
                        if (Skate.Active && e.Kind == CityEventKind.Entered) EndSkate(true);
                        break;
                }
            }
            // The skate line.
            if (Skate.Active)
            {
                var at = City.Foot.Position;
                Skate.Step(City.District, skatePrev, at, VehicleDynamics.FixedStep, trickPoints);
                skatePrev = at;
                if (Skate.Finished) EndSkate(true);
            }
        }

        SkateSession.Trick NextTrick()
        {
            var t = TrickOrder[trickIndex % TrickOrder.Length];
            trickIndex++;
            return t;
        }

        // MARK: While the street runs

        void StreetTickRound5(float dt)
        {
            if (State != Mode.Playing || City == null) return;
            var p = Session.Progress;
            var d = City.District;

            // Discovery (twice a second).
            discoverClock -= dt;
            if (discoverClock <= 0)
            {
                discoverClock = 0.5f;
                int paid = Discovery.Visit(p, d, City.PlayerPosition, found, Session.Now);
                if (paid > 0)
                {
                    Discovered += found.Count;
                    Hud.Toast(found.Count == 1 ? $"DISCOVERED: {found[0]}  +{Ui.Credits(paid)}" : $"DISCOVERED: {found[0]} and more  +{Ui.Credits(paid)}", Ui.Gold);
                    Hud.Caption("[Discovery chime]");
                    Audio.MenuCue(Cue.Checkpoint);
                    Session.Save();
                }
            }

            // GPS: the waypoint, or the job's next target when there's no waypoint.
            TickGps(dt);

            // The body shop: roll into the bay with heat and nobody watching.
            resprayCooldown -= dt;
            seenWarnCooldown -= dt;
            if (City.CurrentVehicle is CityVehicle car && resprayCooldown <= 0 && d.Zones.TryGetValue(ZoneID.PaintBay, out var bay) && bay.Rect.Contains(car.State.Position))
            {
                var why = Getaway.CanRespray(City, p);
                if (why == null && car.State.Speed < 60) Respray();
                else if (why == Getaway.Refusal.Seen && seenWarnCooldown <= 0) { seenWarnCooldown = 4; Hud.Toast(why.Value.Message(), Ui.Sunset); }
                else if (why == Getaway.Refusal.NoCash && seenWarnCooldown <= 0) { seenWarnCooldown = 6; Hud.Toast(why.Value.Message(), Ui.Sunset); }
            }

            // The skate plaza: step on the start pad on foot.
            skatePadCooldown -= dt;
            if (!Skate.Active && skatePadCooldown <= 0 && SkatePlaza.Has(d) && City.IsOnFoot && !Missions.Active && Recovering <= 0
                && SkatePlaza.StartPad(d).Contains(City.Foot.Position))
                StartSkate();
            if (Skate.Active)
            {
                skateOutside = SkatePlaza.Area(d).Contains(City.Foot.Position) ? 0 : skateOutside + dt;
                if (skateOutside > 4f || !City.IsOnFoot) EndSkate(true);
            }

            // Tow job: the car comes onto the hook once the first objective is done.
            if (Missions.Active && Missions.Def.Id == MissionID.TowJob && brokenCar >= 0 && Missions.Run.ObjectiveIndex >= 1) HookTow();

            // Heat status under the stars.
            var pursuit = City.Pursuit;
            if (pursuit.RoadblockUp) Hud.HeatStatus(StatusRoadblock, Ui.Danger);
            else if (pursuit.Cooling && pursuit.PlayerInGarage) Hud.HeatStatus(StatusGarage, Ui.Teal);
            else if (pursuit.Cooling && pursuit.PlayerHidden) Hud.HeatStatus(StatusHidden, Ui.Teal);
            else if (pursuit.Cooling) Hud.HeatStatus(StatusCooling, Ui.Cream);
            else Hud.HeatStatus(null, Ui.Cream);

            // The activity line.
            activityClock -= dt;
            if (Skate.Active && activityClock <= 0)
            {
                activityClock = 0.1f;
                int secs = Mathf.CeilToInt((float)Skate.TimeLeft);
                if (Skate.Score != skateScoreShown || secs != skateSecondsShown || Skate.Calls != skateCallsShown)
                {
                    skateScoreShown = Skate.Score; skateSecondsShown = secs; skateCallsShown = Skate.Calls;
                    skateLine = $"SKATE PLAZA  {Skate.Score:N0}  ·  {secs}s  ·  {Skate.LastCall}";
                }
                Hud.Activity(skateLine);
            }
            else if (!Skate.Active) Hud.Activity(null);
        }

        void TickGps(float dt)
        {
            var p = Session.Progress;
            var d = City.District;
            var pos = City.PlayerPosition;
            gpsRetry -= dt;
            if (p.Log.Waypoint is Vec2 w)
            {
                // (Re)route when switching from a job target, or now and then if there was no way there.
                if (gpsZone != null || (!Gps.Active && !Gps.Arrived && gpsRetry <= 0))
                {
                    gpsZone = null;
                    gpsRetry = 2f;
                    Gps.Set(d, pos, w);
                }
                Gps.Update(d, pos, dt);
                if (Gps.Arrived)
                {
                    p.Log.Waypoint = null;
                    Hud.Toast("You've arrived", Ui.Teal);
                    Session.Save();
                }
            }
            else if (Missions.Active)
            {
                // No waypoint: route to the nearest place the job wants you.
                var zones = Missions.ActiveZones();
                ZoneID? best = null;
                double bestD = double.MaxValue;
                for (int i = 0; i < zones.Count; i++)
                {
                    if (!d.Zones.TryGetValue(zones[i], out var z)) continue;
                    double dist = (z.Rect.Center - pos).Length;
                    if (dist < bestD) { bestD = dist; best = zones[i]; }
                }
                if (best != gpsZone)
                {
                    gpsZone = best;
                    if (best is ZoneID id) Gps.Set(d, pos, d.Zones[id].Rect.Center); else Gps.Clear();
                }
                if (bestD < GpsRoute.ArriveDistance) Gps.Clear();
                else Gps.Update(d, pos, dt);
            }
            else if (Gps.Active || gpsZone != null)
            {
                Gps.Clear();
                gpsZone = null;
            }
            Hud.Minimap.SetRoute(Gps, p.Log.Waypoint);
        }

        /// <summary>The phone's map was tapped: route there (and remember it).</summary>
        public void SetWaypoint(Vec2 at)
        {
            var snapped = GpsRoute.Snap(City.District, at);
            if (snapped == null) { Hud.Toast("Can't route there"); return; }
            Session.Progress.Log.Waypoint = snapped;
            gpsZone = null;
            Gps.Set(City.District, City.PlayerPosition, snapped.Value);
            Session.Save();
        }

        public void ClearWaypoint()
        {
            Session.Progress.Log.Waypoint = null;
            Gps.Clear();
            gpsZone = null;
            Session.Save();
        }

        /// <summary>Every frame, frozen or not: the signal lamps, the radio host, the cab ride.</summary>
        void TickRound5(float dt)
        {
            if (City?.Life?.Signals is TrafficSignals s && cityBuilder != null)
                cityBuilder.ShowSignals((int)s.Light(SignalAxis.NorthSouth), (int)s.Light(SignalAxis.EastWest));
            if (TaxiRiding) TickTaxi(dt);
            if (State == Mode.Playing && !Frozen && City != null)
            {
                var track = Audio.NowPlaying;
                bool changed = track != null && !ReferenceEquals(track, hostTrack);
                if (track != null) hostTrack = track;
                bool chased = false;
                for (int i = 0; i < City.Pursuit.Patrols.Count; i++) if (City.Pursuit.Patrols[i].Mode == PatrolMode.Chase) { chased = true; break; }
                var ctx = new RadioContext
                {
                    Station = Audio.Station, Audible = Audio.RadioAudible, TrackChanged = changed, Raining = Weather.Raining,
                    Stars = City.Pursuit.Heat.Stars, Chased = chased, Hour = hour, RoadblockUp = City.Pursuit.RoadblockUp,
                };
                var line = Host.Next(ctx, dt);
                if (line != null) Hud.HostLine(line);
            }
        }

        void LateRound5(float dt)
        {
            if (City == null || LifeViews == null) return;
            var playerPos = player != null ? player.Root.transform.position : Vector3.zero;
            LifeViews.Update(City, Gps, Skate, City.OnBoard && Skate.Active, playerPos, PlayerYaw, dt);
            if (towView != null && jobVehicle >= 0 && jobVehicle < carViews.Count && carViews[jobVehicle] != null)
            {
                var truck = City.Vehicles[jobVehicle].State;
                var tv = carViews[jobVehicle];
                var back = Units.Rotation(truck.Heading) * Vector3.back;
                var at = tv.Root.transform.position + back * (tv.Length * 0.5f + towView.Length * 0.5f + 0.4f);
                towView.Pose(at, Units.Yaw(truck.Heading), Units.Speed(truck.ForwardSpeed), 0, false, sky.Night > 0.35f, dt);
                // Front wheels up on the hook.
                towView.Root.transform.rotation = Quaternion.Euler(-6f, Units.Yaw(truck.Heading), 0f);
                towView.Root.transform.position = at + Vector3.up * 0.35f;
                LifeViews.TowLine(tv.Root.transform.position + back * (tv.Length * 0.5f) + Vector3.up * 0.9f, at + Vector3.up * 0.6f - back * (towView.Length * 0.45f));
            }
            else LifeViews.TowLine(null, null);
        }

        // MARK: Jobs

        /// <summary>After a job starts: the lent scooter or tow truck, and a tow job's broken-down car.</summary>
        void Round5JobStarted(MissionDef def)
        {
            if (!Missions.Active) return;
            def = Missions.Def;
            EndSkate(false);
            if (def.Vehicle is VehicleID model)
            {
                var at = City.PlayerPosition;
                Vec2 spot = at;
                double best = double.MaxValue, heading = City.Player.Heading;
                foreach (var t in City.District.RoadTilesNear(at, 500))
                {
                    var c = City.District.Center(t);
                    double dd = (c - at).Length;
                    if (dd < 40 || dd >= best) continue;
                    best = dd;
                    spot = c;
                }
                jobVehicle = City.LendVehicle(model, spot, heading);
                Hud.Toast(model == VehicleID.Scooter ? "Your delivery scooter" : model == VehicleID.TowTruck ? "Hookline lent you a truck" : "Your ride", Ui.Teal);
            }
            if (def.Id == MissionID.TowJob && def.Objectives.Count > 0 && City.District.Zones.TryGetValue(def.Objectives[0].Zones[0], out var z))
                brokenCar = City.ParkVehicle(VehicleID.Dorado, z.Rect.Center, Math.PI / 2);
        }

        void HookTow()
        {
            if (brokenCar < City.Vehicles.Count) City.RetireVehicle(brokenCar);
            brokenCar = -1;
            towView = new VehicleView(ModelFor(VehicleID.Dorado), new Color(0.32f, 0.36f, 0.42f), world);
            Hud.Toast("Hooked! Haul it to the Ironside tow yard", Ui.Gold);
            Hud.Caption("[Winch]");
            Haptics.Selection();
        }

        void Round5JobFinished(JobReport r)
        {
            EndJobVehicle();
            if (r.Success && r.Def.Id == MissionID.FoodDelivery && r.Extra != null) Hud.Toast(r.Extra, Ui.Good);
        }

        void EndJobVehicle()
        {
            if (City != null && jobVehicle >= 0 && jobVehicle < City.Vehicles.Count)
            {
                City.RetireVehicle(jobVehicle);
                damageOf.Remove(jobVehicle);
            }
            if (City != null && brokenCar >= 0 && brokenCar < City.Vehicles.Count) City.RetireVehicle(brokenCar);
            jobVehicle = brokenCar = -1;
            if (towView != null) { towView.Dispose(); towView = null; }
            LifeViews?.TowLine(null, null);
        }

        /// <summary>A race of the series (from the phone).</summary>
        public void StartRace(int i)
        {
            if (i < 0 || i >= RaceSeries.Count) return;
            StartJob(RaceSeries.Def(i));
        }

        // MARK: Getaways

        void Respray()
        {
            var p = Session.Progress;
            int index = City.CurrentVehicleIndex ?? -1;
            int slot = index >= 0 && ownedSlot.TryGetValue(index, out int s) ? s : -1;
            int colour = (int)((uint)(Environment.TickCount) % (uint)PaintShop.Colours.Count);
            var r = Getaway.Respray(City, p, slot, colour, Session.Now);
            resprayCooldown = 5f;
            if (r != null) return;
            Resprayed++;
            if (slot >= 0) RefreshOwnedPaint();
            else if (ViewOf(index) is VehicleView v) v.SetColour(Ui.ToColor(PaintShop.Colours[colour].Colour));
            Session.Save();
            Hud.Toast($"RESPRAYED: the description's wrong now. Heat gone  −{Ui.Credits(Getaway.ResprayCost)}", Ui.Teal);
            Hud.Caption("[Spray guns]");
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
        }

        // MARK: The skate plaza

        void StartSkate()
        {
            Skate.Start();
            skatePrev = City.Foot.Position;
            skateOutside = 0;
            City.SetBoard(true);
            skateScoreShown = -1;
            Hud.Toast("SKATE PLAZA: 60 s. Hit the ramps fast, grind the ledge, PUNCH for tricks", Ui.Gold);
            Audio.MenuCue(Cue.Checkpoint);
        }

        void EndSkate(bool record)
        {
            if (Skate == null || (!Skate.Active && !Skate.Finished)) return;
            int score = Skate.Score;
            bool done = Skate.Finished || record;
            Skate.Stop();
            if (City != null && City.OnBoard) City.SetBoard(false);
            Hud?.Activity(null);
            if (!done) return;
            var p = Session.Progress;
            bool best = SkatePlaza.Record(p, score, Session.Now);
            Session.Save();
            Hud.Toast(best ? $"NEW PLAZA BEST: {score:N0}  +{Ui.Credits(SkatePlaza.Reward(score))}" : $"Line over: {score:N0} (best {p.Log.SkateBest:N0})  +{Ui.Credits(SkatePlaza.Reward(score))}", Ui.Gold);
            Audio.MenuCue(best ? Cue.Success : Cue.Checkpoint);
            // Off the start pad, so it doesn't start again at once.
            skateOutside = 0;
            Skate = new SkatePlaza();
            skatePadCooldown = 3f;
        }

        float skatePadCooldown;

        // MARK: Taxi

        /// <summary>Calls a cab to a neighbourhood the player has found. Null when it's on its way, else why not.</summary>
        public string CallTaxi(string area)
        {
            var p = Session.Progress;
            int fare = TaxiService.Fare(City.District, City.PlayerPosition, area);
            var r = TaxiService.Ride(p, City.District, area, City.PlayerPosition, City.Pursuit.Heat.Stars, Missions.Active,
                                     City.CurrentVehicle != null, out var to, Session.Now);
            if (r != null) return r.Value.Message();
            EndSkate(false);
            Phone.Close();
            taxiTo = to;
            taxiArea = area;
            var toward = City.District.Neighborhoods.Count > 0 ? to - City.PlayerPosition : new Vec2(1, 0);
            taxiHeading = Math.Atan2(toward.Y, toward.X);
            taxiT = 0;
            TaxiRiding = true;
            taxiFade.gameObject.SetActive(true);
            taxiFade.transform.SetAsLastSibling();
            Controls.SetVisible(false);
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            Hud.Toast($"Cab to {area}  −{Ui.Credits(fare)}", Ui.Gold);
            return null;
        }

        void TickTaxi(float dt)
        {
            float before = taxiT;
            taxiT += dt;
            const float fadeIn = 0.6f, hold = 1.3f, fadeOut = 2.0f;
            if (before < fadeIn && taxiT >= fadeIn)
            {
                City.Teleport(taxiTo, taxiHeading);
                Gps.Update(City.District, taxiTo, GpsRoute.CheckEvery);
                Camera.Snap();
            }
            float a = taxiT < fadeIn ? taxiT / fadeIn : taxiT < hold ? 1f : Mathf.Clamp01(1f - (taxiT - hold) / (fadeOut - hold));
            if (ReducedMotion) a = taxiT < hold ? 1f : 0f;
            taxiFade.color = new Color(0, 0, 0, a);
            if (taxiT >= fadeOut) FinishTaxi();
        }

        void FinishTaxi()
        {
            if (taxiT < 0.6f) City.Teleport(taxiTo, taxiHeading);
            TaxiRiding = false;
            taxiFade.color = new Color(0, 0, 0, 0);
            taxiFade.gameObject.SetActive(false);
            if (State == Mode.Playing) Controls.SetVisible(true);
            Hud.Toast($"Welcome to {taxiArea}", Ui.Teal);
        }
    }
}
