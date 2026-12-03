using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Round 9: the city builder leaves out its painted hills and far shore when Solara State is built around it.</summary>
    public sealed partial class CityBuilder
    {
        /// <summary>Set before Build: the state's terrain replaces the backdrop hills, the far shore and its lights.</summary>
        public static bool StateAround;
    }

    /// <summary>
    /// Round 9 (map): Solara State in the live game. Bootstrap builds the streamed world after the city and ticks it
    /// with the camera; the sim runs on <see cref="District.Solara"/> (Port Aurora with the state around it). This file
    /// holds the Bootstrap side: boot, the per-frame focus, and what the smoke test and the other systems read.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public StateWorld State9 { get; private set; }
        /// <summary>Round 11: night lights at the nearest state garage.</summary>
        public StateGarageLights GarageLights11 { get; private set; }

        void BuildState()
        {
            if (!StateWorld.Enabled) return;
            State9 = new StateWorld(world);
            SkyLayers.UseFallbackTerrain = false;   // round 9 integration: the state's far terrain fills the view now
            Debug.Log($"[NG State] Solara State: {SolaraRoads.Net.Roads.Count} roads, {SolaraRoads.Net.Nodes.Count} junctions, {SolaraTowns.All.Length} towns, {SolaraSites.All.Count} sites, {SolaraLandmarks.All.Length} landmarks");
        }

        /// <summary>The point the world streams around: the camera's ground point, pushed ahead when it's high up.</summary>
        public Vector3 StateFocus
        {
            get
            {
                var cam = Camera != null ? Camera.Cam.transform : null;
                if (cam == null) return Vector3.zero;
                // Round 9 integration: on the ground the world streams around the player (the camera can lag or be
                // pushed ahead over low ground and leave the player's own chunk out); in the air it leads the camera.
                Vector3? me = null;
                if (!Flying && City != null) { var m = Units.ToWorld(City.PlayerPosition); m.y = 0; me = m; }
                var p = cam.position;
                var fwd = cam.forward; fwd.y = 0;
                float alt = Mathf.Max(0f, p.y - StateWorld.GroundSim(Units.ToSim(p)));
                if (fwd.sqrMagnitude > 1e-4f) p += fwd.normalized * Mathf.Min(alt * 0.6f, 900f);
                p.y = 0;
                if (me is Vector3 at && (at - p).sqrMagnitude > 300f * 300f) return at;
                return p;
            }
        }

        void StateTick(float dt)
        {
            if (State9 == null) return;
            State9.Tick(StateFocus);
            StateLife11Tick();   // round 11: state-town parking, arrivals (World/State/StateLife11.cs)
            // Round 11: the out-of-state ring only from high up (past ~400 m the far terrain's edge can come into view).
            if (Camera != null) State9.Far.ShowOuter(Camera.Cam.transform.position.y > 400f);
            if (GarageLights11 == null) GarageLights11 = new StateGarageLights(State9.Root);
            if (sky != null) GarageLights11.Tick(StateFocus, sky.Night, dt);   // the game clock (Time.deltaTime is ~0 in the editor smoke)
        }
    }
}
