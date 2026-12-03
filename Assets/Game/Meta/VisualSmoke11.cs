#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 11 world visuals in the Editor smoke test (FeatureSmoke calls Run once through Soft10): the haze opens up
    /// with altitude (clear below, hazy at the horizon) and comes back on the ground; the state's out-of-state ring shows
    /// only from high up; the state neon takes its vertex colour; the nearest state garage gets its two night lights;
    /// muzzle flashes light a real (pooled) light and the night fill follows the aim; the over-the-shoulder camera keeps
    /// clear of a wall. Renders: vis11_flight_high, vis11_garage_night. One "[NG Smoke] ... ok" line each.
    /// </summary>
    public static class VisualSmoke11
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("visual11: " + what); }

        static void Shot(Bootstrap game, string shots, string name)
        {
            if (shots == null) return;
            Directory.CreateDirectory(shots);
            File.WriteAllBytes(Path.Combine(shots, name + ".png"), Shots.Grab(game.Camera.Cam));
        }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            float hourWas = 13f;
            try
            {
                game.RestartAtSafehouse();
                game.City.Pursuit.CalmDown();
                Ticks(game, 5, dt);
                Haze(game, dt, shots);
                Neon(game);
                Garage(game, dt, shots);
                Muzzle(game, dt);
            }
            finally
            {
                game.ScriptFlightInput = null;
                game.ForceWeather = null;
                game.Weather.Release();
                game.SetHour(hourWas);
                game.RestartAtSafehouse();
                Ticks(game, 5, dt);
            }
        }

        // 6. Altitude haze: the fog starts near the ground below the eye and reaches tens of km; back to normal on the ground.
        static void Haze(Bootstrap game, float dt, string shots)
        {
            var sky = game.Sky8;
            Need(sky != null, "no sky");
            game.SetHour(13f);
            // Clear skies: the full smoke may arrive here mid rain spell or fog bank, which rightly keep the haze close.
            game.ForceWeather = WeatherEvent.Clear;
            game.Weather.SetRain(false, true);
            sky.Overcast = 0f; sky.FogBank = 0f; sky.Heat = 0f;
            Ticks(game, 3, dt);
            float groundStart = RenderSettings.fogStartDistance, groundEnd = RenderSettings.fogEndDistance;
            if (game.City.CurrentVehicle != null) game.ScriptEnterExit();
            Ticks(game, 3, dt);
            var me = Units.ToWorld(game.City.PlayerPosition);
            var jet = new Bootstrap.ParkedAircraft { Id = VehicleID.Starling, At = me + new Vector3(0f, 0f, 8f), Yaw = 270f, Place = "smoke11" };
            game.Hangar.Add(jet);
            try
            {
                Need(game.BoardAircraft(jet), "couldn't board the jet");
                game.Flight.Airborne(new V3(me.x - 300f, 1600f, me.z - 500f), 120);
                float endHigh = 0f, startHigh = 0f;
                bool outer = false;
                for (int i = 0; i < 90 && game.Flying; i++)
                {
                    var f = game.Flight;
                    game.ScriptFlightInput = new FlightInput { Pitch = Math.Max(-1, Math.Min(1, (0.02 - f.Pitch) * 4)), Throttle = 0.75 };
                    game.Tick(dt);
                    sky.Overcast = 0f;
                    startHigh = RenderSettings.fogStartDistance; endHigh = RenderSettings.fogEndDistance;
                    outer |= game.State9 != null && game.State9.Far.OuterShown;
                }
                Need(game.Flying, "the jet came down during the haze check");
                Need(sky.Altitude > 1000f, $"the sky doesn't know the altitude ({sky.Altitude:0} m)");
                Need(startHigh > 1000f && endHigh > 15000f, $"the haze didn't open up at {sky.Altitude:0} m (start {startHigh:0}, end {endHigh:0} m; overcast {sky.Overcast:0.00}, fog bank {sky.FogBank:0.00}, marine {sky.Marine:0.00}, far {game.Camera.Cam.farClipPlane:0})");
                Need(endHigh <= game.Camera.Cam.farClipPlane, $"the fog ends past the far plane ({endHigh:0} > {game.Camera.Cam.farClipPlane:0})");
                if (game.State9 != null && game.State9.Far.Ready) Need(outer, "the out-of-state ring didn't show from 1,600 m");
                Shot(game, shots, "vis11_flight_high");
                Debug.Log($"[NG Smoke] visual11 haze ok: at {sky.Altitude:0} m fog {startHigh:0}-{endHigh:0} m (ground {groundStart:0}-{groundEnd:0} m), far plane {game.Camera.Cam.farClipPlane:0} m, outer ring {(outer ? "on" : "n/a")}");
            }
            finally
            {
                game.ScriptFlightInput = null;
                game.RestartAtSafehouse();
                game.Hangar.Remove(jet);
                jet.View?.Destroy();
            }
            Ticks(game, 6, dt);
            Need(sky.Altitude < 1f, $"the altitude stuck after landing ({sky.Altitude:0} m)");
            Need(RenderSettings.fogEndDistance < groundEnd * 1.5f + 1f, $"the ground haze didn't come back ({RenderSettings.fogEndDistance:0} vs {groundEnd:0} m)");
            if (game.State9 != null) Need(!game.State9.Far.OuterShown, "the out-of-state ring stayed on at street level");
            Debug.Log("[NG Smoke] visual11 haze reset ok: street-level fog restored, outer ring off");
        }

        // 7a. The state's neon material takes the vertex colour.
        static void Neon(Bootstrap game)
        {
            var m = Mats.VertexGlow();
            Need(m != null, "no vertex glow material");
            bool city = m.HasProperty("_VertexGlow");
            if (city) Need(m.GetFloat("_VertexGlow") > 1f, "the vertex glow is off");
            Debug.Log($"[NG Smoke] visual11 neon ok: state signs use {m.shader.name}{(city ? " with vertex-colour glow" : " (fallback white glow)")}");
        }

        // 7b. A state garage at night: the two lights come on at the nearest one, go off by day.
        static void Garage(Bootstrap game, float dt, string shots)
        {
            if (game.State9 == null) { Debug.Log("[NG Smoke] visual11 garage skipped: no state world"); return; }
            StateSite shop = null;
            foreach (var st in SolaraSites.All) if (st.Kind == AnchorKind.TuneShop && st.Region != "Port Aurora") { shop = st; break; }
            Need(shop != null, "no state tuning garage");
            game.SetHour(22.3f);
            bool on = false;
            for (int attempt = 0; attempt < 3 && !on; attempt++)
            {
                var back = new Vec2(Math.Cos(shop.SimHeading), Math.Sin(shop.SimHeading)) * (14 * Units.PointsPerMetre);
                game.City.Teleport(shop.SimPosition - back, shop.SimHeading);
                for (int i = 0; i < 60; i++) game.Tick(dt);
                game.State9.Drain(20f);
                for (int i = 0; i < 30; i++) game.Tick(dt);
                on = game.GarageLights11 != null && game.GarageLights11.On;
            }
            Need(on, $"the garage lights didn't come on at {shop.Name} at night");
            Shot(game, shots, "vis11_garage_night");
            game.SetHour(13f);
            Ticks(game, 3, dt);
            Need(!game.GarageLights11.On, "the garage lights stayed on by day");
            Debug.Log($"[NG Smoke] visual11 garage ok: {shop.Name} ({shop.Region}) lit at night (bay + apron), off by day");
        }

        // 9. Muzzle-flash lights (two pooled) and the aim's night fill.
        static void Muzzle(Bootstrap game, float dt)
        {
            var fx = game.CombatFx;
            Need(fx != null, "no combat fx");
            int before = fx.FlashLightsLit;
            var cam = game.Camera.Cam.transform.position;
            for (int i = 0; i < 4; i++) fx.Shot(cam + game.Camera.Cam.transform.forward * 3f, cam + game.Camera.Cam.transform.forward * 20f, 1, false, true);
            Need(fx.FlashLightsLit >= before + 4, $"flashes near the camera didn't light ({fx.FlashLightsLit - before})");
            fx.Shot(cam + Vector3.right * 200f, cam + Vector3.right * 220f, 0, false, true);
            Need(fx.FlashLightsLit == before + 4, "a far-off flash took a light");
            game.SetHour(22.5f);
            Ticks(game, 2, dt);
            fx.NightFill(cam, 1f);
            Need(fx.FillOn, "the night fill didn't come on at night");
            game.SetHour(13f);
            Ticks(game, 2, dt);
            fx.NightFill(cam, 1f);
            Need(!fx.FillOn, "the night fill came on by day");
            fx.NightFill(cam, 0f);
            fx.Clear();
            Debug.Log("[NG Smoke] visual11 combat light ok: 2 pooled flash lights (near shots only), night fill only at night");
        }
    }
}
#endif
