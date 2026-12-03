using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 flying (partial Bootstrap). Aircraft wait at the airfields (planes and the jets, lined up along the
    /// runway's start, anchor kind Airfield) and on helipads (the helicopters, kind Helipad). Walk up and press ENTER to
    /// climb in (they're club aircraft: free to take out, nobody minds); press EXIT on the ground, stopped, to get out
    /// there - the aircraft stays where you left it.
    ///
    /// The flight itself is NeonCore.Flight (stepped at the street's fixed 1/60 s in <see cref="FlightPreStep"/>; the
    /// street then steps with the player standing still, moved along under the aircraft so traffic and people stay
    /// round them). Controls: the left stick pitches and rolls (helicopters: tilts), a THROTTLE slider (collective on a
    /// helicopter), YAW ◀ ▶ buttons, GEAR, and VIEW for the sweeping overlook camera; BRAKE holds the wheel brakes. On a
    /// pad: left stick, triggers for throttle down / up, the remappable yaw / gear / view actions (Controller settings,
    /// "Flying"). Keyboard (Editor): arrows / WASD pitch-roll, R / F throttle, Z / C yaw, G gear, V view.
    ///
    /// Buildings are solid (a ray along the flight path against the city's colliders). A crash wrecks the aircraft
    /// (smoke, scattered pieces, no explosion) and puts you on the ground beside it a moment later.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public sealed class ParkedAircraft
        {
            public VehicleID Id;
            public Vector3 At;
            public float Yaw;
            public AircraftView View;
            public bool Helipad;
            public string Place;
        }

        public readonly List<ParkedAircraft> Hangar = new List<ParkedAircraft>();
        /// <summary>The flight in progress (null on the ground).</summary>
        public Flight Flight { get; private set; }
        public AircraftView FlightView { get; private set; }
        public bool Flying => Flight != null;
        public SkyLayers Sky9 { get; private set; }
        /// <summary>The sweeping camera at altitude (VIEW).</summary>
        public bool Overlook { get; set; }
        public FlightEvent LastFlightEvent { get; private set; }
        /// <summary>The smoke test's inputs (null = the player's).</summary>
        public FlightInput? ScriptFlightInput;

        ParkedAircraft flyingFrom;
        FlightUi flightUi;
        float throttleSet, crashClock, overlookAngle, flightClock;
        int footClock;
        bool keyGear, keyView;
        Vector3 flightCamPos;
        Quaternion flightCamRot = Quaternion.identity;
        static readonly RaycastHit[] flightHits = new RaycastHit[4];

        void InitFlight()
        {
            Sky9 = new SkyLayers(world);
            flightUi = new FlightUi(Controls.Root);
            flightUi.GearTapped += () => ToggleGear();
            flightUi.ViewTapped += () => Overlook = !Overlook;
            flightUi.Moved += v => throttleSet = v;
            PlaceHangar();
        }

        /// <summary>The aircraft at their anchors (planes on airfields, helicopters on helipads).</summary>
        void PlaceHangar()
        {
            foreach (var p in Hangar) p.View?.Destroy();
            Hangar.Clear();
            var fields = StateAnchors.All(AnchorKind.Airfield);
            var pads = StateAnchors.All(AnchorKind.Helipad);
            VehicleID[] planes = { VehicleID.Wren, VehicleID.Starling, VehicleID.Altair };
            for (int f = 0; f < fields.Count; f++)
            {
                var a = fields[f];
                var fwd = new Vector3((float)Math.Cos(a.Heading), 0f, (float)Math.Sin(a.Heading));
                var side = new Vector3(fwd.z, 0f, -fwd.x);
                for (int k = 0; k < planes.Length; k++)
                {
                    var at = Units.ToWorld(a.Position) + side * (18f + 22f * k) - fwd * 10f;
                    Hangar.Add(new ParkedAircraft { Id = planes[(k + f) % planes.Length], At = at, Yaw = Units.Yaw(a.Heading), Place = a.Name });
                }
            }
            VehicleID[] helis = { VehicleID.Firefly, VehicleID.Aurelia };
            for (int h = 0; h < pads.Count; h++)
            {
                var a = pads[h];
                Hangar.Add(new ParkedAircraft { Id = helis[h % helis.Length], At = Units.ToWorld(a.Position), Yaw = Units.Yaw(a.Heading), Helipad = true, Place = a.Name });
            }
        }

        void CloseFlight()
        {
            if (Flying) EndFlight(false);
            Overlook = false;
        }

        void ResetFlight()
        {
            if (Flying) EndFlight(false);
            PlaceHangar();
        }

        /// <summary>Ground (or roof / pad) height under a world point, metres, and whether it's water.</summary>
        float GroundUnder(Vector3 p, out bool water)
        {
            water = false;
            var sim = Units.ToSim(p);
            var d = City.District;
            var c = d.Coord(sim);
            bool inside = c.Col >= 0 && c.Row >= 0 && c.Col < d.Cols && c.Row < d.Rows;
            if (!inside)
            {
                float h = SkyLayers.FallbackHeight(p.x, p.z);
                water = SkyLayers.FallbackIsSea(p.x, p.z);
                return Mathf.Max(0f, h);
            }
            var k = d.Tile(sim);
            water = k == TileKind.Water;
            float g = WorldGround.Height(p);
            // Rooftops and helipads: a ray down onto the city's colliders.
            if (Physics.Raycast(new Vector3(p.x, p.y + 1f, p.z), Vector3.down, out var hit, 400f, ~0, QueryTriggerInteraction.Ignore))
                g = Mathf.Max(g, hit.point.y);
            return g;
        }

        /// <summary>The nearest parked aircraft within reach of the player on foot, or null.</summary>
        public ParkedAircraft AircraftInReach()
        {
            if (!City.IsOnFoot) return null;
            var me = Units.ToWorld(City.Foot.Position);
            ParkedAircraft best = null;
            float bd = 0f;
            foreach (var p in Hangar)
            {
                if (p.View != null && p.View.Wrecked) continue;
                float reach = p.Id == VehicleID.Altair || p.Id == VehicleID.Aurelia ? 10f : 7f;
                var flat = new Vector3(p.At.x - me.x, 0f, p.At.z - me.z);
                float dd = flat.magnitude;
                if (dd < reach && (best == null || dd < bd)) { best = p; bd = dd; }
            }
            return best;
        }

        /// <summary>Climb into a parked aircraft (the smoke test calls it directly).</summary>
        public bool BoardAircraft(ParkedAircraft p)
        {
            if (p == null || Flying || State != Mode.Playing) return false;
            flyingFrom = p;
            p.View ??= new AircraftView(p.Id, world);
            FlightView = p.View;
            float ground = GroundUnder(p.At + Vector3.up * 2f, out _);
            double heading = (90.0 - p.Yaw) * Math.PI / 180.0;
            Flight = new Flight(p.Id, new V3(p.At.x, 0, p.At.z), heading, ground);
            throttleSet = 0f;
            crashClock = 0f;
            flightClock = 0f;
            Overlook = false;
            Hud.Toast(Loc.T("Flying the ") + p.Id.Spec().DisplayName, Ui.Teal);
            Camera.Snap();
            return true;
        }

        /// <summary>Out of the aircraft: on the ground beside it; it stays parked there.</summary>
        void EndFlight(bool say)
        {
            if (Flight == null) return;
            var f = Flight;
            var at = new Vector3((float)f.Position.X, 0f, (float)f.Position.Z);
            var side = Quaternion.Euler(0f, Units.Yaw(f.Heading) + 90f, 0f) * Vector3.forward;
            var stand = at - side * (FlightView != null ? 2.5f + FlightView.Length * 0.12f : 3f);
            if (flyingFrom != null)
            {
                flyingFrom.At = new Vector3(at.x, (float)(f.Position.Y - f.Spec.GearHeight), at.z);
                flyingFrom.Yaw = Units.Yaw(f.Heading);
            }
            var b = Vehicles9;
            b.FlightSeconds += f.AirTime;
            b.Takeoffs += f.Takeoffs;
            b.Landings += f.Landings;
            Flight = null;
            FlightView = null;
            flyingFrom = null;
            Overlook = false;
            Audio.FlightEngine = false;
            City.Teleport(Units.ToSim(stand), f.Heading);
            Camera.Snap();
            if (say) Hud.Toast(Loc.T("Out of the aircraft"), Ui.Cream);
        }

        public void ToggleGear()
        {
            if (Flight == null) return;
            var e = Flight.ToggleGear();
            if (e == FlightEvent.GearUp) Hud.Toast(Loc.T("Gear up"), Ui.Dim);
            else if (e == FlightEvent.GearDown) Hud.Toast(Loc.T("Gear down"), Ui.Dim);
        }

        /// <summary>The throttle / collective slider position (the smoke test may set it).</summary>
        public float FlightThrottle { get => throttleSet; set { throttleSet = Mathf.Clamp01(value); flightUi?.SetThrottle(throttleSet); } }

        /// <summary>First thing each fixed step: the aircraft flies; ENTER near one boards it.</summary>
        void FlightPreStep()
        {
            if (State != Mode.Playing) return;
            if (Flight == null)
            {
                if (wantEnterExit && City.IsOnFoot && City.EnterableVehicle == null && AircraftInReach() is ParkedAircraft p)
                {
                    wantEnterExit = false;
                    BoardAircraft(p);
                }
                return;
            }
            bool exit = wantEnterExit;
            wantEnterExit = false;
            wantStrike = null;
            const double dt = VehicleDynamics.FixedStep;
            var input = ScriptFlightInput ?? ReadFlightInput();
            var f = Flight;
            var pos = new Vector3((float)f.Position.X, (float)f.Position.Y, (float)f.Position.Z);
            float ground = GroundUnder(pos, out bool water);
            var e = f.Step(input, ground, dt, water);
            // Buildings and terrain in the way.
            if (!f.Crashed && !f.OnGround)
            {
                var vel = new Vector3((float)f.Velocity.X, (float)f.Velocity.Y, (float)f.Velocity.Z);
                float step = vel.magnitude * (float)dt + 1.5f;
                if (step > 0.01f && Physics.RaycastNonAlloc(pos, vel.normalized, flightHits, step, ~0, QueryTriggerInteraction.Ignore) > 0) { f.Crash(); e = FlightEvent.Crashed; }
            }
            if (e != FlightEvent.None) OnFlightEvent(e);
            if (f.Crashed)
            {
                crashClock += (float)dt;
                if (crashClock > 2.5f) EndFlight(false);
                return;
            }
            if (++footClock >= 30) { footClock = 0; AnchorFootUnder(f); }
            if (exit)
            {
                if (f.OnGround && f.Velocity.Length < 1.5) EndFlight(true);
                else Hud.Toast(Loc.T(f.OnGround ? "Stop first" : "Land first"), Ui.Sunset);
            }
        }

        void OnFlightEvent(FlightEvent e)
        {
            LastFlightEvent = e;
            switch (e)
            {
                case FlightEvent.TookOff: Hud.Toast(Loc.T("Airborne"), Ui.Teal); break;
                case FlightEvent.Stalled: Hud.Toast(Loc.T("STALL - nose down, power up"), Ui.Danger); Haptics.Impact(0.4f); break;
                case FlightEvent.Landed:
                    bool pad = Flight.Spec.IsHelicopter && NearHelipad(Flight);
                    if (pad) Vehicles9.HelipadLandings++;
                    Hud.Toast(Loc.T(pad ? "Landed on the pad" : "Touchdown"), Ui.Good);
                    if (Flight.Spec.Id == VehicleID.Altair || Flight.Spec.Id == VehicleID.Starling) NeonGateway.GameCenterHooks.JetLanded();
                    Haptics.Impact(0.3f);
                    break;
                case FlightEvent.Crashed:
                    FlightView?.Wreck();
                    Hud.Toast(Loc.T("CRASHED"), Ui.Danger);
                    Haptics.Impact(1f);
                    Camera.Impact(1f);
                    break;
            }
        }

        bool NearHelipad(Flight f)
        {
            var at = new Vec2(f.Position.X * Units.PointsPerMetre, f.Position.Z * Units.PointsPerMetre);
            foreach (var a in StateAnchors.All(AnchorKind.Helipad)) if ((a.Position - at).Length < 25 * Units.PointsPerMetre) return true;
            return false;
        }

        /// <summary>The street's idea of where the player is: under the aircraft (clamped to the map).</summary>
        void AnchorFootUnder(Flight f)
        {
            var d = City.District;
            var sim = new Vec2(f.Position.X * Units.PointsPerMetre, f.Position.Z * Units.PointsPerMetre);
            var c = d.Coord(sim);
            c = new TileCoord(Mathf.Clamp(c.Col, 1, d.Cols - 2), Mathf.Clamp(c.Row, 1, d.Rows - 2));
            var spot = d.Center(c);
            if ((spot - City.Foot.Position).Length > 1) City.Teleport(spot, City.Foot.Heading);
        }

        FlightInput ReadFlightInput()
        {
            var stick = Controls.Stick + keys + Pad.Move;
            if (stick.sqrMagnitude > 1f) stick.Normalize();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            float dt = (float)VehicleDynamics.FixedStep;
            if (kb != null)
            {
                if (kb.rKey.isPressed) FlightThrottle = throttleSet + dt * 0.6f;
                if (kb.fKey.isPressed) FlightThrottle = throttleSet - dt * 0.6f;
            }
            if (pad != null && !Pad.Listening)
            {
                float up = pad.rightTrigger.ReadValue(), down = pad.leftTrigger.ReadValue();
                if (up > 0.1f) FlightThrottle = throttleSet + dt * 0.7f * up;
                if (down > 0.1f) FlightThrottle = throttleSet - dt * 0.7f * down;
            }
            float yaw = flightUi.Yaw;
            if (kb != null) { if (kb.zKey.isPressed) yaw -= 1f; if (kb.cKey.isPressed) yaw += 1f; }
            if (PadHeld(PadAction.FlyYawLeft)) yaw -= 1f;
            if (PadHeld(PadAction.FlyYawRight)) yaw += 1f;
            bool heli = Flight.Spec.IsHelicopter;
            return new FlightInput
            {
                Pitch = heli ? stick.y : -stick.y,
                Roll = stick.x,
                Yaw = Mathf.Clamp(yaw, -1f, 1f),
                Throttle = throttleSet,
                Brake = Braking,
            };
        }

        void TickFlightUi(float dt)
        {
            if (Flight == null) { keyGear = keyView = false; return; }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool g = kb != null && kb.gKey.isPressed, v = kb != null && kb.vKey.isPressed;
            if (g && !keyGear) ToggleGear();
            if (v && !keyView) Overlook = !Overlook;
            keyGear = g; keyView = v;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            if (pad != null && !Pad.Listening)
            {
                if (Pad9.Down(pad, PadMapRules.Get(Pad.Map, PadAction.FlyGear), 20)) ToggleGear();
                if (Pad9.Down(pad, PadMapRules.Get(Pad.Map, PadAction.FlyView), 21)) Overlook = !Overlook;
            }
        }

        /// <summary>In Sync: the aircraft, the pilot in their seat, the chase / overlook camera. False when not flying.</summary>
        bool PoseFlight(float dt, float realDt)
        {
            // Parked aircraft near the camera (built when first seen; hidden when far).
            var cam = Camera.Cam.transform.position;
            foreach (var p in Hangar)
            {
                if (p == flyingFrom) continue;
                float d = (p.At - cam).magnitude;
                if (d > 600f) { p.View?.SetVisible(false); continue; }
                if (p.View == null)
                {
                    if (!FrameBudget.TrySpawn(d < 120f)) continue;
                    long t = FrameBudget.Begin();
                    p.View = new AircraftView(p.Id, world);
                    FrameBudget.End(t);
                }
                p.View.SetVisible(true);
                p.View.Park(p.At, p.Yaw, dt);
            }
            if (Flight == null || FlightView == null) return false;
            if (FlightView.Root == null)
            {
                // Round 11 integration: the aircraft's view went with its scene (a restart or rebuild) while a flight
                // was still set: drop the flight instead of posing a destroyed object every frame.
                Flight = null; FlightView = null;
                return false;
            }
            var f = Flight;
            flightClock += dt;
            float power = f.Spec.IsHelicopter ? Mathf.Max(0.35f, (float)f.Throttle) : (float)f.Throttle;
            FlightView.Pose(f, f.Crashed ? 0f : power, dt);
            player.AirLift = 0f;
            player.SetVehicle(null, 0f, 0f);
            player.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, Units.Yaw(f.Heading), 0f)) * FlightView.Rotation;
            player.Pose(FlightView.SeatWorld, Units.Yaw(f.Heading), 0f, HumanMotion.Sit, dt);
            FlightCamera(f, realDt);
            Fx.PlayerCar(null, null, false, 0, sky.Night > 0.35f, null, dt, reducedMotion);
            Controls.SetMode(true, f.OnGround && f.Velocity.Length < 1.5 ? "EXIT" : "");
            // The engine voice and the wind with height and speed.
            Audio.FlightEngine = !f.Crashed;
            Audio.FlightKind = (int)Round9Fleet.Voice(f.Spec.Id);
            Audio.FlightRpm = Mathf.Clamp01(0.2f + 0.8f * (float)f.Throttle);
            Audio.FlightThrottle = (float)f.Throttle;
            return true;
        }

        void FlightCamera(Flight f, float dt)
        {
            var at = FlightView.Position + Vector3.up * (f.Spec.IsHelicopter ? 1.6f : 1.8f);
            Vector3 want;
            Quaternion look;
            if (Overlook)
            {
                // A slow sweep around and above: the whole region below.
                overlookAngle += dt * 6f;
                float r = 260f + FlightView.Length * 8f;
                float a = overlookAngle * Mathf.Deg2Rad;
                want = at + new Vector3(Mathf.Sin(a) * r, 120f + (float)Math.Max(0, f.Agl) * 0.25f, Mathf.Cos(a) * r);
                look = Quaternion.LookRotation(at - want);
                Camera.Cam.fieldOfView = Mathf.Lerp(Camera.Cam.fieldOfView, 46f, 1f - Mathf.Exp(-dt * 2f));
            }
            else
            {
                var vel = new Vector3((float)f.Velocity.X, (float)f.Velocity.Y, (float)f.Velocity.Z);
                var fwd = Quaternion.Euler(0f, Units.Yaw(f.Heading), 0f) * Vector3.forward;
                var dir = vel.magnitude > 8f && !f.Spec.IsHelicopter ? Vector3.Lerp(fwd, vel.normalized, 0.6f).normalized : fwd;
                float dist = FlightView.Length * 1.5f + 6f + (float)f.Airspeed * 0.06f;
                want = at - dir * dist + Vector3.up * (FlightView.Length * 0.28f + 2.5f);
                look = Quaternion.LookRotation(at + dir * 10f - want) * Quaternion.Euler(0f, 0f, reducedMotion ? 0f : -(float)(f.Roll * Mathf.Rad2Deg) * 0.35f);
                Camera.Cam.fieldOfView = Mathf.Lerp(Camera.Cam.fieldOfView, 58f + (reducedMotion ? 0f : Mathf.Clamp01((float)f.Airspeed / 120f) * 10f), 1f - Mathf.Exp(-dt * 3f));
            }
            float ground = GroundUnder(want, out _);
            want.y = Mathf.Max(want.y, ground + 1.5f);
            if (flightClock < 0.05f) { flightCamPos = want; flightCamRot = look; }
            flightCamPos = Vector3.Lerp(flightCamPos, want, 1f - Mathf.Exp(-dt * (Overlook ? 1.5f : 6f)));
            flightCamRot = Quaternion.Slerp(flightCamRot, look, 1f - Mathf.Exp(-dt * (Overlook ? 2f : 8f)));
            Camera.Cam.transform.SetPositionAndRotation(flightCamPos, flightCamRot);
        }

        /// <summary>After the camera: clouds, haze, glare, wind; the flight HUD.</summary>
        void LateFlight(float dt, float realDt)
        {
            bool playing = State == Mode.Playing && !Frozen;
            bool sky9 = Flying || Camera.Cam.transform.position.y > 60f;
            Sky9.Tick(Camera.Cam, sky, sky9, hour, realDt);
            float alt = Camera.Cam.transform.position.y;
            Audio.Wind = Flying ? Mathf.Clamp01(alt / 500f) * 0.6f + Mathf.Clamp01((float)(Flight.Airspeed / 90.0)) * 0.4f : 0f;
            flightUi.SetVisible(playing && Flying);
            if (Flying)
                flightUi.Tick(realDt, Flight, throttleSet, Overlook);
            if (playing && !Flying && City.IsOnFoot && City.EnterableVehicle == null && AircraftInReach() != null) Controls.SetMode(false, "FLY");
        }

        /// <summary>The flight HUD: a throttle slider, yaw buttons, GEAR and VIEW, altitude / speed / vertical speed.</summary>
        public sealed class FlightUi
        {
            readonly RectTransform root, slider, knob, yawL, yawR;
            readonly HoldButton left, right;
            readonly Text readout, gearText, warn;
            public event Action GearTapped, ViewTapped;
            float set;
            public float Yaw => (right.Held ? 1f : 0f) - (left.Held ? 1f : 0f);

            public FlightUi(RectTransform controlsRoot)
            {
                root = Ui.Rect("Flight", controlsRoot);
                Ui.Stretch(root);
                // Throttle: a vertical slider at the right edge; drag the knob.
                slider = Ui.Rect("Throttle", root);
                Ui.Place(slider, new Vector2(1f, 0f), new Vector2(-40f, 300f), new Vector2(56f, 300f));
                Ui.Panel(slider, "Track", new Color(0.05f, 0.04f, 0.1f, 0.6f), Ui.Teal, true);
                knob = Ui.Rect("Knob", slider);
                knob.anchorMin = knob.anchorMax = new Vector2(0.5f, 0f);
                knob.sizeDelta = new Vector2(70f, 34f);
                Ui.Panel(knob, "KnobFill", Ui.Teal, null, false);
                var lab = Ui.Label(slider, Loc.T("THROTTLE"), 14, Ui.Cream, TextAnchor.UpperCenter);
                ((RectTransform)lab.transform).anchoredPosition = new Vector2(0f, 26f);
                slider.gameObject.AddComponent<ThrottleDrag>().Moved += v => { set = v; Moved?.Invoke(v); };
                yawL = Round(root, "◀ YAW", new Vector2(-560f, 70f), 92f, Ui.Violet);
                left = yawL.gameObject.AddComponent<HoldButton>();
                yawR = Round(root, "YAW ▶", new Vector2(-440f, 70f), 92f, Ui.Violet);
                right = yawR.gameObject.AddComponent<HoldButton>();
                var gear = Round(root, "GEAR", new Vector2(-290f, 200f), 86f, Ui.Gold);
                gearText = gear.GetComponentInChildren<Text>();
                gear.gameObject.AddComponent<Button>().onClick.AddListener(() => GearTapped?.Invoke());
                var view = Round(root, "VIEW", new Vector2(-420f, 200f), 86f, Ui.Cream);
                view.gameObject.AddComponent<Button>().onClick.AddListener(() => ViewTapped?.Invoke());
                var panel = Ui.Rect("Readout", root);
                Ui.Place(panel, new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(560f, 40f));
                readout = Ui.Label(panel, "", 22, Ui.Cream, TextAnchor.MiddleCenter);
                Ui.Stretch((RectTransform)readout.transform);
                var wp = Ui.Rect("Warn", root);
                Ui.Place(wp, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(560f, 36f));
                warn = Ui.Label(wp, "", 24, Ui.Danger, TextAnchor.MiddleCenter);
                Ui.Stretch((RectTransform)warn.transform);
                root.gameObject.SetActive(false);
            }

            public event Action<float> Moved;

            static RectTransform Round(Transform parent, string label, Vector2 pos, float size, Color c)
            {
                var go = new GameObject(label, typeof(RectTransform));
                go.transform.SetParent(parent, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(1, 0);
                rt.anchoredPosition = pos;
                rt.sizeDelta = new Vector2(size, size);
                var img = go.AddComponent<Image>();
                img.sprite = TouchControls.Circle;
                img.color = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 0.55f);
                go.AddComponent<Outline>().effectColor = c;
                var t = Ui.Label(rt, Loc.T(label), 20, c, TextAnchor.MiddleCenter);
                Ui.Stretch((RectTransform)t.transform);
                t.raycastTarget = false;
                t.resizeTextForBestFit = true; t.resizeTextMaxSize = 20; t.resizeTextMinSize = 11;
                return rt;
            }

            public void SetVisible(bool on) { if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on); }

            public void SetThrottle(float v) { set = v; }

            int shownAlt = int.MinValue, shownSpd = int.MinValue, shownVs = int.MinValue;
            bool shownStall;

            public void Tick(float dt, Flight f, float throttle, bool overlook)
            {
                set = throttle;
                knob.anchoredPosition = new Vector2(0f, Mathf.Lerp(17f, 283f, set));
                int alt = Mathf.RoundToInt((float)Math.Max(0, f.Agl)), spd = Mathf.RoundToInt((float)f.Airspeed * 3.6f), vs = Mathf.RoundToInt((float)f.Velocity.Y);
                if (alt != shownAlt || spd != shownSpd || vs != shownVs)
                {
                    shownAlt = alt; shownSpd = spd; shownVs = vs;
                    readout.text = Loc.F("ALT {0} m   SPD {1} km/h   V/S {2:+0;-0;0} m/s", alt, spd, vs);
                }
                bool stall = f.Stalled && !f.OnGround;
                if (stall != shownStall) { shownStall = stall; warn.text = stall ? Loc.T("STALL") : ""; }
                gearText.color = f.GearDown ? Ui.Gold : Ui.Dim;
            }
        }

        /// <summary>Drag on the throttle track: 0 at the bottom, 1 at the top.</summary>
        public sealed class ThrottleDrag : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IDragHandler
        {
            public event Action<float> Moved;
            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) => Set(e);
            public void OnDrag(UnityEngine.EventSystems.PointerEventData e) => Set(e);
            void Set(UnityEngine.EventSystems.PointerEventData e)
            {
                var rt = (RectTransform)transform;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var local))
                    Moved?.Invoke(Mathf.Clamp01((local.y - rt.rect.yMin) / rt.rect.height));
            }
        }
    }
}
