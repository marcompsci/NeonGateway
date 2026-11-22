using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    public static partial class Shots
    {
        static partial void AddRound8(List<Shot> list) => FestivalShots.Add(list);
    }

    /// <summary>
    /// Round 8 event previews (added to Shots.All through its round-8 hook): the Tidelight Festival at night with its
    /// lanterns, stalls, people and fireworks over the bay; the Aurora Night Market's aisle; the police helicopter's
    /// searchlight on a car on Harbor Avenue; a car in the air off a stunt ramp; a neon tag glowing at night. Each view's
    /// estimated draw calls are logged by Shots.Render ("[NG Perf]").
    /// </summary>
    public static class FestivalShots
    {
        public static void Add(List<Shots.Shot> list)
        {
            list.Add(new Shots.Shot { Name = "festival_night", Hour = 21.6f, Build = (root, sky) => FestivalNight(root, sky) });
            list.Add(new Shots.Shot { Name = "night_market", Hour = 21.0f, Build = (root, sky) => Market(root, sky) });
            list.Add(new Shots.Shot { Name = "helicopter_search", Hour = 23.0f, Build = (root, sky) => Helicopter(root) });
            list.Add(new Shots.Shot { Name = "stunt_jump", Hour = 16.5f, Build = (root, sky) => StuntJump(root) });
            list.Add(new Shots.Shot { Name = "neon_tag", Hour = 22.4f, Build = (root, sky) => NeonTag(root, sky) });
        }

        /// <summary>A stand-in camera at the shot's eye (the particle and glow meshes face whatever camera they're given).</summary>
        static Camera TempCam(Transform root, Vector3 eye, Vector3 at, float fov)
        {
            var go = new GameObject("Round8ShotCam");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
            var c = go.AddComponent<Camera>();
            c.enabled = false;
            c.fieldOfView = fov;
            return c;
        }

        static void Crowd(Transform root, List<(Vec2 at, double heading)> spots, int count, ulong seed)
        {
            var list = new List<PeopleShowcase.Spot>();
            IdleActivity[] idles = { IdleActivity.Talking, IdleActivity.Phone, IdleActivity.LookAround, IdleActivity.ArmsFolded, IdleActivity.HandsInPockets };
            for (int i = 0; i < spots.Count && i < count; i++)
                list.Add(new PeopleShowcase.Spot
                {
                    Look = PeopleShowcase.LookFor(seed + (ulong)i * 7919UL),
                    Position = Units.ToWorld(spots[i].at),
                    Yaw = Units.Yaw(spots[i].heading),
                    Speed = 0f,
                    Motion = HumanMotion.Stand,
                    Idle = idles[i % idles.Length],
                });
            PeopleShowcase.Group(root, list, 30, 1f / 30f, p => EventsGround.Y(Units.ToSim(p)));
        }

        static (Vector3, Vector3, float) FestivalNight(Transform root, Atmosphere sky)
        {
            var dressing = new FestivalDressing(root);
            dressing.Show(true, false);
            var eye = EventsGround.At(EventPlaces.T(76.2, 35.5), 1.75f);
            var at = EventsGround.At(EventPlaces.T(97, 38.2), 9f);
            var cam = TempCam(root, eye, at, 62f);
            dressing.Tick(1f / 30f, cam, sky.Night, false);
            dressing.ShowBurstsForShot(cam, 8);
            var spots = new List<(Vec2, double)>();
            for (int i = 0; i < 4; i++) spots.Add((EventPlaces.T(Festival.StallColumns[4 + i] + 0.2, Festival.StallRow + 0.42 + (i % 2) * 0.12), EventPlaces.North));
            spots.Add((EventPlaces.T(79.6, 34.75), EventPlaces.East + 0.3));
            spots.Add((EventPlaces.T(79.9, 34.6), EventPlaces.West - 0.2));
            Crowd(root, spots, 6, 880011UL);
            Debug.Log($"[NG R8] festival: {dressing.StallCount} stalls, {dressing.FestivalBulbs} lights, {dressing.HalosDrawn} halos, {dressing.Bursts} bursts ({dressing.SparksAlive} sparks), {dressing.DrawCalls} draws");
            return (eye, at, 62f);
        }

        static (Vector3, Vector3, float) Market(Transform root, Atmosphere sky)
        {
            var dressing = new FestivalDressing(root);
            dressing.Show(false, true);
            var eye = EventsGround.At(EventPlaces.T(47.0, 34.9), 1.8f);
            var at = EventsGround.At(EventPlaces.T(47.0, 29.0), 1.6f);
            var cam = TempCam(root, eye, at, 56f);
            dressing.Tick(1f / 30f, cam, sky.Night, false);
            var spots = new List<(Vec2, double)>();
            for (int i = 0; i < NightMarket.Stalls.Length; i++)
            {
                var st = NightMarket.Stalls[i];
                var f = new Vec2(System.Math.Cos(st.heading), System.Math.Sin(st.heading));
                spots.Add((NightMarket.StallAt(i) - f * (0.2 * 12.8), st.heading));
                spots.Add((NightMarket.CounterAt(i), st.heading + System.Math.PI));
            }
            Crowd(root, spots, 10, 770013UL);
            Debug.Log($"[NG R8] night market: {NightMarket.Stalls.Length} stalls, {dressing.MarketBulbs} bulbs, {dressing.HalosDrawn} halos");
            return (eye, at, 56f);
        }

        static (Vector3, Vector3, float) Helicopter(Transform root)
        {
            var player = EventPlaces.T(58, 37.4);
            var heli = new PoliceHelicopter();
            heli.Step(player, 5, false, 0.1);
            for (int i = 0; i < 420; i++) heli.Step(player, 5, false, 1 / 30.0);
            var car = new VehicleView(Bootstrap.ModelFor(VehicleID.Kestrel), new Color(0.85f, 0.4f, 0.08f), root);
            for (int k = 0; k < 10; k++) car.Pose(Units.ToWorld(player), 70f, 0f, 0f, false, true, 1f / 30f);
            var view = new PoliceHeliView(root);
            var heliAt = Units.ToWorld(heli.Position, (float)PoliceHelicopter.Altitude);
            var eye = Units.ToWorld(player, 1.7f) + new Vector3(-34f, 0f, -6f);
            var at = Vector3.Lerp(Units.ToWorld(player, 1f), heliAt, 0.38f);
            var cam = TempCam(root, eye, at, 66f);
            view.Pose(heli, cam, 1f / 30f, true);
            Debug.Log($"[NG R8] helicopter: sees {heli.Sees}, spot {(heli.Spot - player).Length / 12.8:0.0} m off the car, cone {view.ConeLength:0} m, {view.DrawCalls} body draws");
            return (eye, at, 66f);
        }

        static (Vector3, Vector3, float) StuntJump(Transform root)
        {
            var view = new CollectiblesView(root);
            var r = StuntJumps.All[3];
            var f = EventsGround.Dir(r.Heading);
            var side = new Vector3(f.z, 0, -f.x);
            var lip = Units.ToWorld(r.Lip);
            var (air, peak, dist) = StuntJumps.Flight(r.MinSpeed + 4, r.Angle);
            float x = (float)dist * 0.42f;
            float t = x / (float)((r.MinSpeed + 4) * System.Math.Cos(r.Angle * System.Math.PI / 180));
            float vz = (float)((r.MinSpeed + 4) * System.Math.Sin(r.Angle * System.Math.PI / 180));
            float h = vz * t - 4.905f * t * t + (float)r.LipHeight * (1f - t / (float)air);
            var carPos = lip + f * x;
            var car = new VehicleView(Bootstrap.ModelFor(VehicleID.Kestrel), new Color(0.06f, 0.18f, 0.5f), root);
            float yaw = Units.Yaw(r.Heading);
            for (int k = 0; k < 10; k++) car.Pose(carPos, yaw, 26f, 0f, false, false, 1f / 30f);
            car.Root.transform.SetPositionAndRotation(carPos + Vector3.up * (0.02f + h), Quaternion.Euler(-(float)r.Angle * 0.4f, yaw, 0f));
            var eye = lip + side * 13f - f * 4f + Vector3.up * 1.6f;
            var at = lip + f * (x * 0.7f) + Vector3.up * 1.4f;
            Debug.Log($"[NG R8] stunt jump: {r.Name}, {dist:0.0} m at {(r.MinSpeed + 4) * 3.6:0} km/h, peak {peak:0.0} m, car at {h:0.0} m; ramps {view.RampDraws} draws, tags {view.TagDraws} draws");
            return (eye, at, 52f);
        }

        static (Vector3, Vector3, float) NeonTag(Transform root, Atmosphere sky)
        {
            var view = new CollectiblesView(root);
            view.Tick(sky.Night);
            var t = NeonTags.All[12];   // "Glass Tower Gull", Aurora Center
            var f = EventsGround.Dir(t.Facing);
            var board = EventsGround.At(t.At, 1.3f);
            var right = new Vector3(f.z, 0, -f.x);
            var eye = board + f * 6.5f + right * 2.2f + Vector3.up * 0.4f;
            var spots = new List<(Vec2, double)> { (t.At + new Vec2(System.Math.Cos(t.Facing), System.Math.Sin(t.Facing)) * (2.4 * 12.8) + new Vec2(f.z, -f.x) * (2.8 * 12.8), t.Facing + System.Math.PI + 0.5) };
            Crowd(root, spots, 1, 660017UL);
            Debug.Log($"[NG R8] neon tag: {t.Name} in {District.PortAurora.NeighborhoodName(t.At)}, motif {NeonTags.MotifNames[t.Motif]}, {NeonTags.PaletteNames[t.Palette]}");
            return (eye, board, 50f);
        }
    }
}
