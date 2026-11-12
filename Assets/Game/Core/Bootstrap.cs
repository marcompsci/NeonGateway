using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The game's entry point (the only object in Main.unity). Builds Port Aurora, the sky and the
    /// camera, then runs the shared street simulation (NeonCore.City, the same rules as the Swift
    /// game) at a fixed 60 Hz and mirrors it into the 3D scene every frame.
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        public static Bootstrap Instance { get; private set; }
        public City City { get; private set; }
        public ChaseCamera Camera { get; private set; }
        public TouchControls Controls { get; private set; }
        public Hud Hud { get; private set; }
        Atmosphere sky;
        Transform world;
        readonly Dictionary<int, VehicleView> cars = new Dictionary<int, VehicleView>();
        readonly Dictionary<int, HumanView> people = new Dictionary<int, HumanView>();
        HumanView player;
        StickDriver stick;
        double accumulator;
        bool wantEnterExit;
        Strike? wantStrike;
        float hour = 17.6f;
        float lampTimer;
        const float DaySeconds = 13f * 60f;

        void Awake() => Boot();

        void Update() => Tick(Mathf.Min(Time.deltaTime, 0.1f));

        /// <summary>Scripted input for the editor smoke test (NGBuild.Smoke).</summary>
        public Vector2 ScriptStick;
        public void ScriptEnterExit() => wantEnterExit = true;

        public void Boot()
        {
            Instance = this;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            world = new GameObject("World").transform;

            var builder = new CityBuilder(District.PortAuroraDocks, world);
            builder.Build();
            sky = new Atmosphere(world, builder.NightGlow, builder.LampPositions);
            Camera = new ChaseCamera(world);
            Controls = new TouchControls(transform);
            Hud = new Hud(Controls.Root);
            Controls.Context += () => wantEnterExit = true;
            Controls.Punch += () => wantStrike = Strike.Jab;
            Controls.Look += d => Camera.Orbit(d.x, -d.y * 0.5f);

            City = new City(District.PortAuroraDocks, GameCoreSpawns.SafehouseRoad, VehicleID.Vesper, seed: 7, traffic: 14);
            player = new HumanView(HumanLook.Player(), world, true);
            sky.SetHour(hour);
        }

        /// <summary>Seconds left on the "Busted" / "Knocked out" pause before the player is put back.</summary>
        public float Recovering { get; private set; }

        public void Tick(float dt)
        {
            ReadKeyboard();
            if (Recovering > 0)
            {
                // The street keeps still for a beat, then the player wakes up outside the safehouse.
                Recovering -= dt;
                if (Recovering <= 0) Recover();
                accumulator = 0;
            }
            else accumulator += dt;
            int steps = 0;
            while (accumulator >= VehicleDynamics.FixedStep && steps < 6 && Recovering <= 0)
            {
                Step();
                accumulator -= VehicleDynamics.FixedStep;
                steps++;
            }
            if (steps == 6) accumulator = 0;

            hour = (hour + dt * 24f / DaySeconds) % 24f;
            sky.SetHour(hour);
            Sync(dt);
            lampTimer -= dt;
            if (lampTimer <= 0) { lampTimer = 0.5f; sky.UpdateLamps(Camera.Cam.transform.position); }
        }

        /// <summary>Editor convenience: WASD / arrows, space brake, shift drift/run, E enter, F punch.</summary>
        Vector2 keys;
        bool keyBrake, keyShift;
        void ReadKeyboard()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            keys = Vector2.zero; keyBrake = keyShift = false;
            if (kb == null) return;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) keys.y += 1;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) keys.y -= 1;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) keys.x -= 1;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) keys.x += 1;
            keyBrake = kb.spaceKey.isPressed;
            keyShift = kb.leftShiftKey.isPressed;
            if (kb.eKey.wasPressedThisFrame) wantEnterExit = true;
            if (kb.fKey.wasPressedThisFrame) wantStrike = Strike.Jab;
        }

        /// <summary>The stick in sim space: up on the stick is "away from the camera".</summary>
        Vec2 StickWorld()
        {
            var s = Controls.Stick + keys + ScriptStick;
            if (s.sqrMagnitude > 1) s.Normalize();
            var f = Camera.Cam.transform.forward; f.y = 0; f.Normalize();
            var r = new Vector3(f.z, 0, -f.x);
            var w = r * s.x + f * s.y;
            return new Vec2(w.x, w.z);
        }

        void Step()
        {
            var actions = new CityActions(enterExit: wantEnterExit, strike: wantStrike);
            wantEnterExit = false;
            wantStrike = null;
            VehicleInput input;
            var car = City.CurrentVehicle;
            if (car != null)
                input = stick.Input(StickWorld(), Controls.Brake || keyBrake, Controls.Drift || keyShift, car.State, car.Spec);
            else
            {
                var m = StickWorld();
                input = new VehicleInput(move: m, sprint: Controls.Sprint || keyShift);
            }
            inputSteer = (float)input.Steer;
            if (actions.Strike != null) punchTimer = 0.35f;
            var events = City.Step(input, actions, VehicleDynamics.FixedStep);
            Hud.Events(events);
            foreach (var e in events)
            {
                if (e.Kind == CityEventKind.Busted) { Hud.Toast("BUSTED"); Recovering = 2.5f; break; }
                if (e.Kind == CityEventKind.KnockedOut) { Hud.Toast("KNOCKED OUT"); Recovering = 2.5f; break; }
            }
        }

        /// <summary>
        /// Back on your feet outside the safehouse with full health and no heat. Without this a bust or
        /// a knockout left the street frozen (the sim stops stepping while busted) with no way out.
        /// </summary>
        void Recover()
        {
            Recovering = 0;
            City.Respawn(GameCoreSpawns.SafehouseRoad);
            Camera.Snap();
            Hud.Toast("Back at the safehouse");
        }

        public static string ModelFor(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Vesper: return "kestrel";
                case VehicleID.Kestrel: return "kestrel";
                case VehicleID.RazorNoir: return "razor";
                case VehicleID.Stormhawk: return "razor";
                case VehicleID.Dorado: return "meridian";
                case VehicleID.HarborPatrol: return "meridian";
                case VehicleID.Ridgeback: return "haulmark";
                case VehicleID.Flicker: return "vexa";
                case VehicleID.Hauler: return "atlas";
                default:
                    var n = VehicleLibrary.Names;
                    return n[((int)id * 7 + 3) % (n.Length - 2)];
            }
        }

        static Color ColourFor(CityVehicle v)
        {
            if (v.Model == VehicleID.HarborPatrol) return new Color(0.92f, 0.93f, 0.95f);
            if (v.Owned) return new Color(0.55f, 0.04f, 0.08f);
            var palette = new[] {
                new Color(0.08f, 0.09f, 0.1f), new Color(0.85f, 0.86f, 0.88f), new Color(0.5f, 0.52f, 0.55f),
                new Color(0.1f, 0.2f, 0.42f), new Color(0.55f, 0.08f, 0.06f), new Color(0.2f, 0.3f, 0.22f),
                new Color(0.75f, 0.6f, 0.35f), new Color(0.9f, 0.45f, 0.05f), new Color(0.25f, 0.12f, 0.3f) };
            return palette[(int)(unchecked((uint)v.Id * 2654435761u) % (uint)palette.Length)];
        }

        void Sync(float dt)
        {
            bool lightsOn = sky.Night > 0.35f;
            var seen = new HashSet<int>();
            for (int i = 0; i < City.Vehicles.Count; i++)
            {
                var v = City.Vehicles[i];
                if (v.Retired) continue;
                seen.Add(i);
                if (!cars.TryGetValue(i, out var view))
                {
                    view = new VehicleView(ModelFor(v.Model), ColourFor(v), world);
                    cars[i] = view;
                }
                float speed = Units.Speed(v.State.ForwardSpeed);
                bool mine = City.CurrentVehicleIndex == i;
                float steer = mine ? lastSteer : 0f;
                bool braking = mine ? (Controls.Brake || keyBrake) : speed < 1f && speed > -1f;
                view.Pose(Units.ToWorld(v.State.Position), Units.Yaw(v.State.Heading), speed, steer, braking, lightsOn || braking && mine, dt);
            }
            foreach (var k in new List<int>(cars.Keys))
                if (!seen.Contains(k)) { Kill(cars[k].Root); cars.Remove(k); }

            // Pedestrians.
            var alive = new HashSet<int>();
            foreach (var p in City.Crowd.People)
            {
                if (!p.IsOut && p.Mode != PedestrianMode.Down) continue;
                alive.Add(p.Id);
                if (!people.TryGetValue(p.Id, out var h))
                {
                    h = new HumanView(HumanLook.Random((ulong)(p.Id * 7919 + p.Look * 31 + 1)), world, false);
                    people[p.Id] = h;
                }
                var motion = p.Mode == PedestrianMode.Down ? HumanMotion.Down : p.Mode == PedestrianMode.Flee ? HumanMotion.Flee : HumanMotion.Walk;
                float speed = Units.Speed(motion == HumanMotion.Flee ? Crowd.FleeSpeed : Crowd.WalkSpeed);
                h.Pose(Units.ToWorld(p.Position, CityBuilder.Kerb * KerbAt(p.Position)), Units.Yaw(p.Heading), speed, motion, dt);
            }
            foreach (var k in new List<int>(people.Keys))
                if (!alive.Contains(k)) { people[k].Destroy(); people.Remove(k); }

            // The player: walking, or sat at the wheel.
            var car = City.CurrentVehicle;
            if (car != null)
            {
                var view = cars[City.CurrentVehicleIndex.Value];
                var seatWorld = view.Root.transform.TransformPoint(view.Seat);
                player.Pose(seatWorld, view.Root.transform.eulerAngles.y, 0, HumanMotion.Sit, dt);
                lastSteer = Mathf.Lerp(lastSteer, inputSteer, 0.3f);
                Camera.Follow(view.Root.transform.position, view.Root.transform.eulerAngles.y, Units.Speed(car.State.ForwardSpeed), false, view.Length, dt);
                Controls.SetMode(true, City.CanExit ? "EXIT" : "");
                Hud.Show(car, hour, City);
            }
            else
            {
                var f = City.Foot;
                float speed = Units.Speed(f.Speed);
                var motion = speed > 2.6f ? HumanMotion.Run : speed > 0.2f ? HumanMotion.Walk : HumanMotion.Stand;
                if (punchTimer > 0) motion = HumanMotion.Punch;
                var pos = Units.ToWorld(f.Position, CityBuilder.Kerb * KerbAt(f.Position));
                player.Pose(pos, Units.Yaw(f.Heading), speed, motion, dt);
                Camera.Follow(pos, Units.Yaw(f.Heading), speed, true, 0, dt);
                Controls.SetMode(false, City.EnterableVehicle != null ? "ENTER" : "");
                Hud.Show(null, hour, City);
            }
            punchTimer -= dt;
        }

        float lastSteer, punchTimer, inputSteer;

        /// <summary>1 on raised ground (sidewalk, plaza), 0 on the road.</summary>
        float KerbAt(Vec2 p)
        {
            var k = City.District.Tile(p);
            return k == TileKind.Sidewalk || k == TileKind.Plaza ? 1f : 0f;
        }

        public void NotePunch() => punchTimer = 0.35f;

        static void Kill(GameObject g)
        {
            if (Application.isPlaying) Destroy(g); else DestroyImmediate(g);
        }
    }
}
