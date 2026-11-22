using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 world features wired into the street loop (phases 9-15): renting a jet ski or a speedboat at Brightwater
    /// Marina and driving it on the water only (NeonCore Boat / BayWater / Marina), stepping off at any dock (billed by
    /// the minute), the Brightwater Bay boat course and the Paloma Canyon descent (timed, best times kept), the Pixel
    /// Pier Arcade cabinet (Neon Lane Dash, high score kept), the diner's jukebox, and the beach pitch's points for the
    /// street-soccer game. Bootstrap calls BoatPreStep (first thing each fixed step), PoseBoat (in Sync) and the ticks;
    /// GameFeatures calls Init/Close/Reset. The records are their own little save (WorldRecords.Key).
    /// </summary>
    public sealed partial class Bootstrap
    {
        /// <summary>The rented boat on the water (null ashore) and its view.</summary>
        public Boat Boat { get; private set; }
        public BoatView BoatView { get; private set; }
        public bool OnWater => Boat != null;
        public WorldRecords Records7 { get; private set; } = new WorldRecords();
        public TimedCourse BayCourse { get; private set; }
        public TimedCourse CanyonTrial { get; private set; }
        /// <summary>The last course event (for the smoke test).</summary>
        public CourseEvent LastCourseEvent { get; private set; }
        public int LastRentalBill { get; private set; }
        public string LastWorldNotice { get; private set; }

        bool World7Frozen => rentals != null && rentals.activeSelf || arcadeOpen;

        double rentalStart;
        float boatClock;
        int anchorClock;
        GameObject rentals;
        Text rentalsBody;

        void InitWorld7()
        {
            Records7 = WorldRecords.Decode(SaveBridge.Read(WorldRecords.Key));
            BayCourse = WaterCourses.NewBayCourse(Records7.BoatBest);
            CanyonTrial = WaterCourses.NewCanyonTrial(Records7.CanyonBest);
            MapPlaces.Register(PlaceKind.Shop, Marina.Name, Marina.RentalDock.Land, "Rent a jet ski or a speedboat by the minute; hand it back at any dock. The bay loop starts at the buoys off the marina.");
            MapPlaces.Register(PlaceKind.Shop, Round7Places.ArcadeName, Round7Places.ArcadeDoor, "Play Neon Lane Dash. Beat the high score.");
            MapPlaces.Register(PlaceKind.Court, "Sundial Beach pitch", Round7Places.PitchPoints["pitch_center"], "A small-sided pitch and a volleyball court on the sand.");
            MapPlaces.Register(PlaceKind.Job, Canyon.OverlookName, Units.ToSim(new Vector3(1095f, 0f, 495f)), "The view down the coast. Paloma Canyon Road's timed descent starts just past the crest.");
        }

        void CloseWorld7()
        {
            if (OnWater) ReturnBoatAt(Marina.RentalDock, true);
            CloseRentals();
            CloseArcade();
            BayCourse?.Cancel();
            CanyonTrial?.Cancel();
        }

        void ResetWorld7()
        {
            if (OnWater) ReturnBoatAt(Marina.RentalDock, false);
            CloseRentals();
            CloseArcade();
            BayCourse?.Cancel();
            CanyonTrial?.Cancel();
        }

        void SaveRecords7() => SaveBridge.Write(WorldRecords.Key, Records7.Encode());

        /// <summary>A course time: "1:23.4" (or "42.7 s").</summary>
        static string T7(double s) => s >= 60 ? $"{(int)(s / 60)}:{s % 60:00.0}" : $"{s:0.0} s";

        // MARK: The fixed step

        /// <summary>First thing in each fixed step: drives the boat (the street then steps with the player standing
        /// still ashore), or turns a context press at the marina / the arcade door into opening their panels.</summary>
        void BoatPreStep()
        {
            if (State != Mode.Playing) return;
            if (Boat != null)
            {
                bool exit = wantEnterExit;
                wantEnterExit = false;
                wantStrike = null;
                var vin = AnimHoldsInput ? new VehicleInput(brake: 1) : stick.Input(StickWorld(), Braking, Controls.Drift || keyShift || Pad.Drift, Boat.State, Boat.Spec);
                Boat.Step(vin, City.District, VehicleDynamics.FixedStep);
                boatThrottle = (float)vin.Throttle;
                CourseStep(BayCourse, Boat.State.Position, true, VehicleDynamics.FixedStep, false);
                if (++anchorClock >= 30) { anchorClock = 0; AnchorFoot(); }
                if (exit) { var why = StepOffBoat(); if (why != null) Hud.Toast(why, Ui.Sunset); }
                return;
            }
            if (!wantEnterExit || !City.IsOnFoot || City.EnterableVehicle != null) return;
            if (Marina.DockOnFoot(City.Foot.Position) is DockSpot d && d.Rentals) { wantEnterExit = false; OpenRentals(); }
            else if (NearArcadeDoor) { wantEnterExit = false; OpenArcade(); }
        }

        float boatThrottle;

        bool NearArcadeDoor => City.IsOnFoot && (City.Foot.Position - Round7Places.ArcadeDoor).Length < 90;

        /// <summary>The street's idea of where the player is follows the boat along the shore (the map, traffic and
        /// people stay round them), on the nearest walkable tile.</summary>
        void AnchorFoot()
        {
            var d = City.District;
            var p = Boat.State.Position;
            var c = d.Coord(p);
            c = new TileCoord(Mathf.Clamp(c.Col, 0, d.Cols - 1), Mathf.Clamp(c.Row, 0, d.Rows - 1));
            double best = double.MaxValue;
            Vec2 spot = City.Foot.Position;
            for (int r = -8; r <= 8; r++)
                for (int k = -8; k <= 8; k++)
                {
                    var t = new TileCoord(c.Col + k, c.Row + r);
                    var kind = d.Tile(t);
                    if (kind.IsSolid() || kind.IsRoad()) continue;
                    var at = d.Center(t);
                    double dist = (at - p).Length;
                    if (dist < best) { best = dist; spot = at; }
                }
            if ((spot - City.Foot.Position).Length > 1) City.Teleport(spot, City.Foot.Heading);
        }

        void CourseStep(TimedCourse course, Vec2 at, bool eligible, double dt, bool canyon)
        {
            if (course == null) return;
            var e = course.Step(at, eligible, dt);
            if (e.Kind == CourseEventKind.None) return;
            LastCourseEvent = e;
            switch (e.Kind)
            {
                case CourseEventKind.Started:
                    Hud.Toast($"{course.Name}: GO! {(course.Best is double b ? "Best " + T7(b) : "")}", Ui.Teal);
                    Audio.MenuCue(Cue.Checkpoint);
                    break;
                case CourseEventKind.Checkpoint:
                    Hud.Toast($"{course.Gates[e.Gate].Name}  {T7(e.Time)}  ({e.Gate}/{course.GatesToFinish})", Ui.Cream);
                    Audio.MenuCue(Cue.Checkpoint);
                    Hud.Caption("[Checkpoint chime]");
                    break;
                case CourseEventKind.Finished:
                    if (canyon) Records7.CanyonBest = course.Best; else Records7.BoatBest = course.Best;
                    SaveRecords7();
                    Hud.Toast($"{course.Name}: {T7(e.Time)}{(e.NewBest ? "  NEW BEST!" : $"  (best {T7(course.Best ?? e.Time)})")}", e.NewBest ? Ui.Gold : Ui.Teal);
                    Audio.MenuCue(Cue.Success);
                    if (e.NewBest) Haptics.Success();
                    break;
                case CourseEventKind.Abandoned:
                    Hud.Toast($"{course.Name}: run dropped", Ui.Dim);
                    break;
            }
        }

        // MARK: Renting

        /// <summary>Rents `model` at the marina where the player stands: null when they're on the water, else why not.</summary>
        public string RentBoat(VehicleID model)
        {
            int stars = City.Pursuit.Heat.Stars;
            var r = Marina.CanRent(Session.Progress, City.Foot.Position, model, stars, !City.IsOnFoot, OnWater);
            if (r != null) return r.Value.Message();
            var dock = Marina.DockOnFoot(City.Foot.Position).Value;
            CloseRentals();
            Boat = new Boat(model, dock.Berth, dock.Heading);
            BoatView = new BoatView(model, model == VehicleID.JetSki ? new Color(0.95f, 0.45f, 0.08f) : new Color(0.12f, 0.24f, 0.46f), world);
            rentalStart = Session.Now;
            boatClock = 0;
            anchorClock = 0;
            Records7.BoatRentals++;
            SaveRecords7();
            Camera.Snap();
            Controls.SetVisible(true);
            LastWorldNotice = $"Your {Marina.Label(model)}: {Ui.Credits(Marina.RatePerMinute(model))} a minute. Hand it back at any dock.";
            Hud.Toast(LastWorldNotice, Ui.Teal);
            Hud.Caption("[Engine starts]");
            Audio.MenuCue(Cue.Checkpoint);
            return null;
        }

        /// <summary>Steps off at the dock the boat is beside (and pays): null when done, else why not.</summary>
        public string StepOffBoat()
        {
            if (Boat == null) return "You're not on a boat.";
            if (Boat.State.Speed > Marina.StepOffSpeed) return "Slow down to come alongside.";
            if (!(Marina.DockByBoat(Boat.State.Position) is DockSpot dock)) return "Bring it alongside a dock to step off.";
            ReturnBoatAt(dock, true);
            return null;
        }

        /// <summary>Hands the boat back at the rental dock at once (the smoke test).</summary>
        public void ScriptReturnBoat() => ReturnBoatAt(Marina.RentalDock, false);

        void ReturnBoatAt(DockSpot dock, bool say)
        {
            if (Boat == null) return;
            double secs = Math.Max(0, Session.Now - rentalStart);
            var model = Boat.Model;
            LastRentalBill = Marina.Settle(Session.Progress, model, secs, Session.Now);
            Records7.MinutesOnWater += Math.Max(1, (int)Math.Ceiling(secs / 60.0 - 1e-9));
            SaveRecords7();
            BayCourse?.Cancel();
            BoatView?.Destroy();
            BoatView = null;
            Boat = null;
            Audio?.Spatial.SetBoat(false, Vector3.zero, Vector3.zero, 0f, false);
            var toLand = dock.Land - dock.Berth;
            City.Teleport(dock.Land, Math.Atan2(toLand.Y, toLand.X));
            Camera.Snap();
            Session.Save();
            if (!say) return;
            LastWorldNotice = $"{Marina.Label(model)} back at {dock.Name}: {Ui.Credits(LastRentalBill)} for {Math.Max(1, (int)Math.Ceiling(secs / 60.0 - 1e-9))} min";
            Hud.Toast(LastWorldNotice, Ui.Cream);
            Audio.MenuCue(Cue.Cash);
        }

        // MARK: Ticks

        void StreetTickWorld7(float dt)
        {
            // Off the boat if the street needs the player back (a job started, a bust, a knockout).
            if (OnWater && (Missions.Active || Recovering > 0)) ReturnBoatAt(Marina.RentalDock, true);
            if (State == Mode.Playing && !OnWater)
            {
                var car = City.CurrentVehicle;
                CourseStep(CanyonTrial, City.PlayerPosition, car != null && !car.Model.IsWatercraft(), dt, true);
            }
        }

        void TickWorld7(float dt)
        {
            if (arcadeOpen) ArcadeTick(dt);
        }

        void LateWorld7(float dt)
        {
            if (State != Mode.Playing || Frozen || OnWater) return;
            if (!City.IsOnFoot || City.EnterableVehicle != null) return;
            if (Marina.DockOnFoot(City.Foot.Position) is DockSpot d && d.Rentals) Controls.SetMode(false, "BOATS");
            else if (NearArcadeDoor) Controls.SetMode(false, "PLAY");
        }

        /// <summary>In Sync: the boat on the swell, the rider aboard, the camera behind. False when ashore.</summary>
        bool PoseBoat(float dt, float realDt)
        {
            if (Boat == null || BoatView == null) return false;
            boatClock += dt;
            var at = Units.ToWorld(Boat.State.Position);
            float yaw = Units.Yaw(Boat.State.Heading);
            float frac = (float)Math.Min(1.2, Boat.State.Speed / Boat.Spec.MaxSpeed);
            BoatView.Pose(at, yaw, frac, (float)Boat.Wake, boatClock, dt);
            player.AirLift = 0f;
            // Round 8: hands on the jet ski's bars or the boat's wheel, leaning with the hull.
            player.SetVehicle(null, 0f, 0f);
            player.SetBoat(BoatView, boatThrottle);
            player.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * BoatView.SeatRotation;
            player.Pose(BoatView.SeatWorld, yaw, 0f, BoatView.Straddle ? HumanMotion.Ride : HumanMotion.Sit, dt);
            // Round 8: the engine through the spatial voice pool (pitched per craft), the revs from speed and throttle.
            var vel = Units.Rotation(Boat.State.Heading) * Vector3.forward * Units.Speed(Boat.State.ForwardSpeed);
            Audio.Spatial.SetBoat(dt > 0f, BoatView.Position + Vector3.up * 0.4f - BoatView.Root.transform.forward * (BoatView.Length * 0.45f), vel,
                                  Mathf.Clamp01(0.15f + 0.55f * frac + 0.3f * Mathf.Abs(boatThrottle)), BoatView.Straddle);
            Camera.Follow(BoatView.Position + Vector3.up * 0.5f, yaw, Units.Speed(Boat.State.ForwardSpeed), false, BoatView.Length + 1.5f, Mathf.Max(dt, 0.0001f));
            Fx.PlayerCar(null, null, false, 0, sky.Night > 0.35f, null, dt, reducedMotion);
            Controls.SetMode(true, Marina.DockByBoat(Boat.State.Position) != null && Boat.State.Speed <= Marina.StepOffSpeed ? "DOCK" : "");
            Audio.SetThrottle(boatThrottle);
            return true;
        }

        // MARK: The marina's panel

        public bool RentalsOpen => rentals != null && rentals.activeSelf;

        public void OpenRentals()
        {
            if (State != Mode.Playing || OnWater) return;
            if (rentals == null) BuildRentals();
            rentals.SetActive(true);
            rentals.transform.SetAsLastSibling();
            Controls.SetVisible(false);
            var best = BayCourse?.Best;
            rentalsBody.text = $"Jet ski {Ui.Credits(Marina.RatePerMinute(VehicleID.JetSki))}/min  ·  speedboat {Ui.Credits(Marina.RatePerMinute(VehicleID.Speedboat))}/min.\n" +
                               $"Pay when you hand it back at any dock (the marina, the fish market pier, the end of Sundial Pier, the old Ironside pier).\n" +
                               $"The {WaterCourses.BayCourseName} starts at the green-flagged buoys off the marina. Best: {(best is double b ? T7(b) : "none yet")}.";
        }

        public void CloseRentals()
        {
            if (rentals == null || !rentals.activeSelf) return;
            rentals.SetActive(false);
            if (State == Mode.Playing && !Frozen) Controls.SetVisible(true);
        }

        void BuildRentals()
        {
            var root = Ui.Rect("MarinaRentals", menus);
            Ui.Stretch(root);
            rentals = root.gameObject;
            Ui.Dimmer(root, 0.5f);
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Teal);
            var prt = Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 560));
            Ui.Column(prt, 16, 34, TextAnchor.UpperCenter);
            Ui.Heading(prt, Marina.Name.ToUpperInvariant(), Ui.Teal);
            rentalsBody = Ui.Body(prt, "", 24, Ui.Cream);
            Ui.Size(rentalsBody, 190);
            foreach (var model in new[] { VehicleID.JetSki, VehicleID.Speedboat })
            {
                var m = model;
                Ui.Button(prt, $"{(m == VehicleID.JetSki ? "Jet ski" : "Speedboat")}  ·  {Ui.Credits(Marina.RatePerMinute(m))}/min", m == VehicleID.JetSki ? Ui.Sunset : Ui.Teal, () =>
                {
                    var why = RentBoat(m);
                    if (why != null) { rentalsBody.text = why; Audio.MenuCue(Cue.Failure); }
                });
            }
            Ui.Button(prt, "Not now", Ui.Dim, CloseRentals, 26, 66);
            rentals.SetActive(false);
        }

        // MARK: Pixel Pier Arcade

        public bool ArcadeOpen => arcadeOpen;
        public LaneDash ArcadeGame { get; private set; }
        bool arcadeOpen;
        GameObject arcadeUi;
        Text arcadeLabel;
        int arcadeMove;
        bool arcadeNewBest;

        public void OpenArcade()
        {
            if (State != Mode.Playing || OnWater || arcadeOpen) return;
            if (arcadeUi == null) BuildArcade();
            arcadeOpen = true;
            arcadeUi.SetActive(true);
            arcadeUi.transform.SetAsLastSibling();
            Controls.SetVisible(false);
            ArcadeGame = new LaneDash((ulong)(Session.Progress.PlaytimeSeconds * 1000) | 1UL);
            arcadeNewBest = false;
            arcadeLabel.text = $"{LaneDash.Title}\nHop lanes with < and >  ·  dodge the blocks, grab the coins\nHigh score {Records7.ArcadeBest}";
            ArcadeScreen.Shared.Draw(ArcadeGame, Records7.ArcadeBest, false);
            Audio.MenuCue(Cue.Checkpoint);
        }

        public void CloseArcade()
        {
            if (!arcadeOpen) return;
            arcadeOpen = false;
            arcadeUi.SetActive(false);
            if (State == Mode.Playing && !Frozen) Controls.SetVisible(true);
        }

        /// <summary>A press on the cabinet: -1 left, +1 right (also the arrow keys / A, D).</summary>
        public void ArcadeMove(int dir) => arcadeMove = Math.Sign(dir);

        public void ArcadeRestart()
        {
            if (ArcadeGame == null) return;
            ArcadeGame.Reset((ulong)(Time.frameCount * 977) | 1UL);
            arcadeNewBest = false;
        }

        void ArcadeTick(float dt)
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) arcadeMove = -1;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) arcadeMove = 1;
                if (kb.escapeKey.wasPressedThisFrame) { CloseArcade(); return; }
            }
            if (Pad.Back) { CloseArcade(); return; }
            if (Pad.Move.x < -0.6f && lastPadX >= -0.6f) arcadeMove = -1;
            if (Pad.Move.x > 0.6f && lastPadX <= 0.6f) arcadeMove = 1;
            lastPadX = Pad.Move.x;
            var g = ArcadeGame;
            if (g == null) return;
            bool wasAlive = g.Alive;
            var ev = g.Step(Mathf.Min(dt, 0.05f), arcadeMove);
            arcadeMove = 0;
            if (ev == LaneDash.EventKind.Coin) Audio.MenuCue(Cue.Pickup);
            if (wasAlive && !g.Alive)
            {
                Audio.MenuCue(Cue.Failure);
                if (g.Score > Records7.ArcadeBest)
                {
                    Records7.ArcadeBest = g.Score;
                    Records7.ArcadeBestName = Session.Progress.Profile?.Name ?? "";
                    SaveRecords7();
                    arcadeNewBest = true;
                    Haptics.Success();
                }
                arcadeLabel.text = $"GAME OVER  ·  {g.Score}{(arcadeNewBest ? "  NEW HIGH SCORE!" : $"  ·  high score {Records7.ArcadeBest}")}";
            }
            ArcadeScreen.Shared.Draw(g, Records7.ArcadeBest, false, dt);
        }

        float lastPadX;

        void BuildArcade()
        {
            var root = Ui.Rect("ArcadeCabinet", menus);
            Ui.Stretch(root);
            arcadeUi = root.gameObject;
            Ui.Dimmer(root, 0.82f);
            var panel = Ui.Panel(root, "Cabinet", new Color(0.05f, 0.02f, 0.1f, 0.97f), Ui.Magenta);
            var prt = Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 720));
            var screen = Ui.Rect("Screen", prt);
            Ui.Place(screen, new Vector2(0.5f, 0.5f), new Vector2(0, 30), new Vector2(ArcadeScreen.W * 4.4f, ArcadeScreen.H * 4.4f));
            var raw = screen.gameObject.AddComponent<RawImage>();
            raw.texture = ArcadeScreen.Shared.Texture;
            raw.raycastTarget = false;
            arcadeLabel = Ui.Label(prt, "", 24, Ui.Cream, TextAnchor.UpperCenter);
            Ui.Place(arcadeLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 20), new Vector2(1100, 90));
            NeonButton Big(string label, Vector2 anchor, Vector2 pos, Vector2 size, Color c, Action click)
            {
                var b = Ui.Button(prt, label, c, click, 54, size.y);
                Ui.Place(b.Rt, anchor, pos, size);
                return b;
            }
            Big("<", new Vector2(0f, 0.5f), new Vector2(40, 30), new Vector2(300, 300), Ui.Teal, () => ArcadeMove(-1));
            Big(">", new Vector2(1f, 0.5f), new Vector2(-40, 30), new Vector2(300, 300), Ui.Teal, () => ArcadeMove(1));
            var again = Ui.Button(prt, "Play again", Ui.Gold, ArcadeRestart, 26, 64);
            Ui.Place(again.Rt, new Vector2(0f, 1f), new Vector2(40, -30), new Vector2(260, 64));
            var leave = Ui.Button(prt, "Leave", Ui.Dim, CloseArcade, 26, 64);
            Ui.Place(leave.Rt, new Vector2(1f, 1f), new Vector2(-40, -30), new Vector2(220, 64));
            arcadeUi.SetActive(false);
        }

        // MARK: The diner and the pitch (for the life-sim and street-soccer games)

        /// <summary>The diner's jukebox: the next radio station (and says which).</summary>
        public void DinerJukebox()
        {
            CycleStation();
            LastWorldNotice = $"Jukebox: {Audio.StationName}";
            Hud.Toast(LastWorldNotice, Ui.Gold);
            Hud.Caption("[Jukebox clicks]");
        }

        /// <summary>The beach pitch's points in world space (feet on the sand): see Round7Places.PitchPoints.</summary>
        public static IReadOnlyDictionary<string, Vector3> PitchPointsWorld
        {
            get
            {
                if (pitchWorld != null) return pitchWorld;
                var d = new Dictionary<string, Vector3>();
                foreach (var kv in Round7Places.PitchPoints) d[kv.Key] = Units.ToWorld(kv.Value, 0.05f);
                return pitchWorld = d;
            }
        }
        static Dictionary<string, Vector3> pitchWorld;
    }
}
