using System;
using System.Collections.Generic;
using System.Text;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 performance wiring on the game itself (the rest lives in Render/: PerfLog, ShaderPrewarm, PowerMode,
    /// FrameBudget, BackgroundWork, and Core/CrashGuard):
    ///  - the last boot steps behind the loading screen: every room interior is built (hidden), the vehicle pool gets
    ///    one spare of every model, the people pool a few spare bodies, both boats are made for a moment, then the
    ///    shader warm-up draws all of it once; the pipeline-state trace then starts recording,
    ///  - once a frame: the spawn budget resets, the hitch counters that can be read off the pools, rooms and camera
    ///    are updated, the screen name for the journal is set, and the power manager runs,
    ///  - a save repaired at load is announced once the street is up.
    /// </summary>
    public sealed partial class Bootstrap
    {
        int perfBuilt, perfReused, perfRooms;
        Vector3 perfCam;
        bool perfCamSet, perfRecoveryShown;
        string perfMenu;

        IEnumerable<(float progress, string next)> PerfBootSteps()
        {
            PowerMode.Load();
            PowerMode.Changed -= OnPowerChanged;
            PowerMode.Changed += OnPowerChanged;
            if (!perfReported) { perfReported = true; PerfLog.Sections += PerfReport; }

            // Rooms are built once and kept; building them now means walking in never builds one.
            foreach (InteriorKind k in Enum.GetValues(typeof(InteriorKind)))
            {
                RoomFor(k);
                yield return (0.91f, "Furnishing the rooms");
            }

            // One spare of every vehicle model (and the police kit), a few spare bodies: first sights cost nothing.
            var models = new HashSet<string>();
            foreach (VehicleID id in Enum.GetValues(typeof(VehicleID)))
            {
                string m = ModelFor(id);
                if (!models.Add(m)) continue;
                vehiclePool.Release(vehiclePool.Get(m, new Color(0.5f, 0.5f, 0.55f)));
                yield return (0.92f, "Parking the cars");
            }
            vehiclePool.Release(vehiclePool.Get("meridian", new Color(0.92f, 0.93f, 0.95f), true));
            var spares = new List<HumanView>();
            for (int i = 0; i < 4; i++)
            {
                spares.Add(humanPool.Get(HumanLook.Random((ulong)(i * 7919 + 424242))));
                yield return (0.93f, "Waking the city up");
            }
            foreach (var h in spares) humanPool.Release(h);

            // Both boats, just for the warm-up to see their materials.
            var ski = new BoatView(VehicleID.JetSki, new Color(0.95f, 0.45f, 0.08f), world);
            var boat = new BoatView(VehicleID.Speedboat, new Color(0.12f, 0.24f, 0.46f), world);
            foreach (var step in ShaderPrewarm.Steps(Camera.Cam, world)) yield return (0.96f, step);
            ski.Destroy();
            boat.Destroy();
            ShaderPrewarm.BeginTrace();
            perfBuilt = humanPool.Created + vehiclePool.Created;
            perfReused = humanPool.Reused;
            perfRooms = rooms.Count;
        }
        bool perfReported;

        void OnPowerChanged()
        {
            if (Session != null) ApplySettings();
        }

        /// <summary>Once a frame, before anything else in Tick.</summary>
        void PerfFrame(float dt)
        {
            FrameBudget.NewFrame();
            int built = humanPool.Created + vehiclePool.Created;
            if (built > perfBuilt) Perf.Note(PerfCause.Instantiate, built - perfBuilt);
            perfBuilt = built;
            int reused = humanPool.Reused;
            if (reused > perfReused) Perf.Note(PerfCause.Reskin, reused - perfReused);
            perfReused = reused;
            if (rooms.Count > perfRooms) Perf.Note(PerfCause.RoomBuild, rooms.Count - perfRooms);
            perfRooms = rooms.Count;
            var cam = Camera.Cam.transform.position;
            if (perfCamSet && (cam - perfCam).sqrMagnitude > 400f) Perf.Note(PerfCause.CameraCut);
            perfCam = cam;
            perfCamSet = true;

            // The screen, for the journal (constant strings: no allocation).
            string menu = Pause.IsOpen ? "pause" : Phone.IsOpen ? "phone" : Settings.IsOpen ? "settings" : Results.IsOpen ? "results"
                        : Photo.IsOpen ? "photo" : LifeFrozen ? "room" : State == Mode.Title ? "title" : State == Mode.Creating ? "create" : null;
            if (!ReferenceEquals(menu, perfMenu)) { Perf.Note(PerfCause.UiOpen); perfMenu = menu; }
            Perf.Context = menu ?? (OnWater ? "water" : City.CurrentVehicle != null ? "driving" : "on foot");

            PowerMode.Tick(Time.unscaledDeltaTime, Application.targetFrameRate > 0 ? Application.targetFrameRate : 60, Quality.Level >= AdaptiveQuality.Levels - 1);

            if (!perfRecoveryShown && State == Mode.Playing)
            {
                perfRecoveryShown = true;
                string note = null;
                lock (SaveBridge.Recovered) if (SaveBridge.Recovered.Count > 0) note = string.Join("; ", SaveBridge.Recovered);
                if (note != null) Hud.Toast(note + ".", Ui.Sunset);
            }
        }

        /// <summary>A person's look, from their id (the same body every time they come out).</summary>
        static HumanLook PedestrianLook(Pedestrian p) => HumanLook.Random((ulong)(p.Id * 7919 + p.Look * 31 + 1));

        /// <summary>Builds a body for someone just beyond the draw distance, hidden until they're close (a quiet frame's work).</summary>
        HumanView PrebuildPerson(Pedestrian p)
        {
            long t0 = FrameBudget.Begin();
            var h = humanPool.Get(PedestrianLook(p));
            h.Root.SetActive(false);
            people[p.Id] = h;
            FrameBudget.End(t0, true);
            return h;
        }

        void PerfReport(StringBuilder r)
        {
            r.AppendLine();
            r.AppendLine($"Streaming: {FrameBudget.Built} bodies/cars built or re-dressed in-frame ({FrameBudget.BuiltAhead} ahead of need), {FrameBudget.Deferred} held to a later frame by the {FrameBudget.SpawnMs:0} ms budget; pools: people {humanPool.Created} built / {humanPool.Reused} reused, cars {vehiclePool.Created} built / {vehiclePool.Reused} reused; {rooms.Count} rooms built");
            r.AppendLine($"Saves: {GameSession.SaveCount} saves, {(GameSession.SaveCount > 0 ? GameSession.SaveMs / GameSession.SaveCount : 0):0.00} ms each on the main thread; {SaveBridge.Writes} key writes verified ({SaveBridge.AverageWriteMs:0.00} ms each, {(SaveBridge.Async ? "background worker" : "main thread")}), {SaveBridge.Failures} refused/failed{(SaveBridge.LastError != null ? " (last: " + SaveBridge.LastError + ")" : "")}, {SaveVault.Recoveries} recovered at load");
            r.AppendLine($"Errors: {CrashGuard.Captured} captured this session (errors.txt); background jobs {BackgroundWork.Completed} done, {BackgroundWork.Failed} failed");
        }
    }
}
