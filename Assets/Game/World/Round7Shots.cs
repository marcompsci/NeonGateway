using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 world previews (added to Shots.All): Brightwater Marina, the rented jet ski and speedboat underway with
    /// their wakes by day and by night, Paloma Canyon Road (a car on the hairpins, the headland from above) and the view
    /// from the Gull Point overlook, the Ember Hill tunnel inside and at its portal, the Satellite Diner and Pixel Pier
    /// Arcade interiors, and the beach pitch. Each view's estimated draw calls are logged by Shots.Render ("[NG Perf]").
    /// </summary>
    public static class Round7Shots
    {
        public static void Add(List<Shots.Shot> list)
        {
            list.Add(new Shots.Shot { Name = "r7_marina", Hour = 15.2f, Build = (root, sky) => Marina(root) });
            list.Add(new Shots.Shot { Name = "r7_boats_day", Hour = 14.5f, Build = (root, sky) => Boats(root) });
            list.Add(new Shots.Shot { Name = "r7_boats_night", Hour = 22.3f, Build = (root, sky) => Boats(root) });
            list.Add(new Shots.Shot { Name = "r7_canyon", Hour = 16.5f, Build = (root, sky) => CanyonRoad(root) });
            list.Add(new Shots.Shot { Name = "r7_canyon_aerial", Hour = 15f, Build = (root, sky) => CanyonAerial() });
            list.Add(new Shots.Shot { Name = "r7_overlook", Hour = 17.4f, Build = (root, sky) => Overlook(root) });
            list.Add(new Shots.Shot { Name = "r7_tunnel", Hour = 15f, Build = (root, sky) => TunnelInside(root) });
            list.Add(new Shots.Shot { Name = "r7_tunnel_portal", Hour = 15.5f, Build = (root, sky) => TunnelPortal(root) });
            list.Add(Sheet("r7_diner", 15f, root => Room(root, InteriorKind.Diner)));
            list.Add(Sheet("r7_arcade", 15f, root => Room(root, InteriorKind.Arcade)));
            list.Add(new Shots.Shot { Name = "r7_pitch", Hour = 16f, Build = (root, sky) => Pitch(root) });
        }

        static Shots.Shot Sheet(string name, float hour, Func<Transform, List<(Vector3, Vector3, float)>> build)
        {
            List<(Vector3, Vector3, float)> frames = null;
            var shot = new Shots.Shot { Name = name, Hour = hour };
            shot.Build = (root, sky) =>
            {
                frames = build(root);
                shot.Frames = frames.Count;
                sky.SetHour(hour);
                return frames[0];
            };
            shot.Frame = i => frames[Mathf.Clamp(i, 0, frames.Count - 1)];
            return shot;
        }

        static (Vector3, Vector3, float) Marina(Transform root)
        {
            var city = CityBuilder.Last;
            // A rented jet ski idling at the berth, the speedboat just leaving.
            var ski = new BoatView(VehicleID.JetSki, new Color(0.95f, 0.45f, 0.08f), root);
            var berth = Units.ToWorld(NeonCore.Marina.RentalDock.Berth);
            for (int k = 0; k < 20; k++) ski.Pose(berth, 180f, 0f, 0f, k / 30f, 1f / 30f);
            var boat = new BoatView(VehicleID.Speedboat, new Color(0.12f, 0.24f, 0.46f), root);
            for (int k = 0; k < 60; k++) boat.Pose(new Vector3(845f, 0f, 8f - k * 0.25f), 180f, 0.3f, 0.5f, k / 30f, 1f / 30f);
            Debug.Log($"[NG R7] marina: {city?.MarinaBoats} moored, {city?.Buoys} buoys, jet ski {ski.DrawCalls} draws, boat {boat.DrawCalls} draws");
            var at = city != null ? city.MarinaPoint : new Vector3(825f, 0f, 14f);
            Round8Shots.ScanLongEdges(new Vector3(840f, 0f, 5f), 40f, 25f);   // round 8: the stray line across the water
            return (new Vector3(852f, 5.5f, -12f), at + new Vector3(-3f, 0.5f, 12f), 50f);
        }

        /// <summary>Both craft running across the bay toward the camera, their wakes laid down over a few seconds.</summary>
        static (Vector3, Vector3, float) Boats(Transform root)
        {
            var ski = new BoatView(VehicleID.JetSki, new Color(0.95f, 0.45f, 0.08f), root);
            var boat = new BoatView(VehicleID.Speedboat, new Color(0.12f, 0.24f, 0.46f), root);
            var b0 = new Vector3(700f, 0f, -170f); var s0 = new Vector3(712f, 0f, -150f);
            float t = 0f;
            for (int k = 0; k < 120; k++)
            {
                t += 1f / 30f;
                // A gentle S-curve heading north-east, the jet ski carving across the boat's wake.
                float u = k / 119f;
                var bp = b0 + new Vector3(u * 70f, 0f, u * 95f);
                var sp = s0 + new Vector3(u * 55f + Mathf.Sin(u * 6f) * 9f, 0f, u * 100f);
                float by = Mathf.Atan2(70f, 95f) * Mathf.Rad2Deg;
                float sy = Mathf.Atan2(55f + Mathf.Cos(u * 6f) * 54f, 100f) * Mathf.Rad2Deg;
                boat.Pose(bp, by, 0.85f, 0.9f, t, 1f / 30f);
                ski.Pose(sp, sy, 0.9f, 1f, t, 1f / 30f);
            }
            Debug.Log($"[NG R7] boats: wake points boat {boat.WakePoints}, jet ski {ski.WakePoints}");
            var focus = (boat.Position + ski.Position) * 0.5f;
            // Round 8: closer and from the side, so the hulls fill the frame and the wakes run back from them.
            var dir = new Vector3(0.59f, 0f, 0.8f); var left = new Vector3(-0.8f, 0f, 0.59f);
            return (focus + dir * 13f + left * 15f + Vector3.up * 5f, focus - dir * 5f, 46f);
        }

        static (Vector3, Vector3, float) CanyonRoad(Transform root)
        {
            // A coupe coming down the cliff-side run toward the overlook hairpin; the camera on the bend's outside.
            var at = Canyon.PointAt(132, out double heading);
            var car = new VehicleView("kestrel", new Color(0.55f, 0.04f, 0.08f), root);
            var p = Units.ToWorld(at);
            for (int k = 0; k < 10; k++) car.Pose(p, Units.Yaw(heading), 8f, 0.1f, false, false, 1f / 30f);
            var car2 = new VehicleView("aerin", new Color(0.86f, 0.87f, 0.9f), root);
            var at2 = Canyon.PointAt(60, out double h2);
            for (int k = 0; k < 10; k++) car2.Pose(Units.ToWorld(at2 + new Vec2(0, -40)), Units.Yaw(h2), 6f, 0f, false, false, 1f / 30f);
            Debug.Log($"[NG R7] canyon: car lifted to {car.Root.transform.position.y:0.00} m, pitched {car.Root.transform.eulerAngles.x:0.0} deg at s=132; crest {Canyon.CrestHeight} m; length {Canyon.Length:0} m; {CityBuilder.Last?.CanyonQuads} quads, {CityBuilder.Last?.GuardrailMetres} m guardrail");
            // From the road behind and above, looking down the cliff-side run to the hairpin.
            var eye = Units.ToWorld(Canyon.PointAt(104, out _)) + new Vector3(-3f, 0f, 0f);
            eye.y = WorldGround.Height(Units.ToWorld(Canyon.PointAt(104, out _))) + 4.2f;
            return (eye, p + Vector3.up * 0.6f + new Vector3(0f, 0f, -14f), 55f);
        }

        static (Vector3, Vector3, float) CanyonAerial() =>
            (new Vector3(985f, 95f, 330f), new Vector3(1055f, 0f, 505f), 55f);

        static (Vector3, Vector3, float) Overlook(Transform root)
        {
            var city = CityBuilder.Last;
            var view = city != null ? city.OverlookView : new Vector3(1097f, 4.5f, 488f);
            // A parked car in a bay, and the view: down the coast to the pier and the wheel, the bay and the bridge.
            var car = new VehicleView("seabreeze", new Color(0.85f, 0.75f, 0.55f), root);
            var cp = new Vector3(1095f, 0f, 498f);
            for (int k = 0; k < 4; k++) car.Pose(cp, 90f, 0f, 0f, false, false, 1f / 30f);
            var eye = view + new Vector3(-6f, 0.4f, 9f);
            return (eye, new Vector3(1180f, -10f, -150f), 58f);
        }

        static (Vector3, Vector3, float) TunnelInside(Transform root)
        {
            var r = Round7Places.EmberTunnel;
            var c = Units.ToWorld(r.Center);
            float x0 = (float)(r.MinX / Units.PointsPerMetre);
            var car = new VehicleView("pipit", new Color(0.2f, 0.52f, 0.44f), root);
            for (int k = 0; k < 4; k++) car.Pose(new Vector3(c.x + 4f, 0f, c.z - 4.6f), 90f, 10f, 0f, false, true, 1f / 30f);
            var people = new List<PeopleShowcase.Spot>
            {
                new PeopleShowcase.Spot { Look = PeopleShowcase.LookFor(4401UL), Position = new Vector3(c.x - 6f, CityBuilder.Kerb, c.z + 15.5f), Yaw = 90f, Speed = 1.3f, Motion = HumanMotion.Walk },
            };
            PeopleShowcase.Group(root, people, 30, 1f / 30f, Shots.GroundAt);
            Debug.Log($"[NG R7] tunnel: {CityBuilder.Last?.TunnelLights} lights, echo lookup at the centre: {(Round7Places.InTunnel(r.Center) ? "tunnel" : "open")}");
            return (new Vector3(x0 + 3f, 1.7f, c.z + 12.5f), new Vector3(c.x + 22f, 2.2f, c.z - 2f), 62f);
        }

        static (Vector3, Vector3, float) TunnelPortal(Transform root)
        {
            var r = Round7Places.EmberTunnel;
            var c = Units.ToWorld(r.Center);
            float x0 = (float)(r.MinX / Units.PointsPerMetre);
            var car = new VehicleView("bastion", new Color(0.08f, 0.12f, 0.22f), root);
            for (int k = 0; k < 4; k++) car.Pose(new Vector3(x0 - 14f, 0f, c.z + 4.6f), -90f, 10f, 0f, false, false, 1f / 30f);
            return (new Vector3(x0 - 42f, 4.2f, c.z - 11f), new Vector3(x0, 4f, c.z), 52f);
        }

        static List<(Vector3, Vector3, float)> Room(Transform root, InteriorKind kind)
        {
            var anchor = new GameObject("Anchor " + kind).transform;
            anchor.SetParent(root, false);
            anchor.position = new Vector3(-120f, 0f, -90f);
            var info = Interiors.Build(kind, anchor);
            var size = Interiors.Size(kind);
            if (kind == InteriorKind.Arcade)
            {
                var g = new LaneDash(5);
                for (int k = 0; k < 240; k++) g.Step(1f / 60f, g.SuggestMove());
                ArcadeScreen.Shared.Draw(g, 4210, false, 1f / 60f);
            }
            Debug.Log($"[NG R7] interior {kind}: {info.DrawCalls} sub-meshes (draws), points {string.Join(", ", info.Points.Keys)}, seats {string.Join(", ", info.Seats.Keys)}");
            var a = anchor.position;
            var frames = new List<(Vector3, Vector3, float)>
            {
                (a + new Vector3(0.3f, 1.65f, 0.4f), a + new Vector3(-0.3f, 1.0f, size.z * 0.75f), 80f),
                (a + new Vector3(size.x * 0.32f, 1.7f, size.z * 0.25f), a + new Vector3(-size.x * 0.45f, 0.9f, size.z * 0.85f), 78f),
            };
            if (info.Point(kind == InteriorKind.Diner ? "counter" : "cabinet", out var p))
            {
                float yaw = info.Facing[kind == InteriorKind.Diner ? "counter" : "cabinet"];
                var fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                frames.Add((p + Vector3.up * 1.6f - fwd * 0.9f, p + Vector3.up * 1.2f + fwd * 1.2f, 60f));
            }
            if (kind == InteriorKind.Diner && info.Point("jukebox", out var j))
                frames.Add((j + new Vector3(1.4f, 1.5f, -1.2f), j + new Vector3(0f, 1.0f, 1.0f), 55f));
            return frames;
        }

        static (Vector3, Vector3, float) Pitch(Transform root)
        {
            var pts = Bootstrap.PitchPointsWorld;
            var c = pts["pitch_center"];
            var spots = new List<PeopleShowcase.Spot>();
            for (int i = 0; i < 4; i++)
                spots.Add(new PeopleShowcase.Spot
                {
                    Look = PeopleShowcase.LookFor(6101UL + (ulong)i * 977UL), Position = c + new Vector3(-8f + i * 5f, 0f, (i % 2 == 0 ? -3f : 3f)),
                    Yaw = i % 2 == 0 ? 80f : -100f, Speed = i == 1 ? 3f : 0f, Motion = i == 1 ? HumanMotion.Run : HumanMotion.Stand,
                });
            PeopleShowcase.Group(root, spots, 30, 1f / 30f, Shots.GroundAt);
            return (c + new Vector3(-10f, 7f, -24f), c + new Vector3(6f, 0f, 2f), 55f);
        }
    }
}
