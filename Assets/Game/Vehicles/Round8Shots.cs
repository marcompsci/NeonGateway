using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 visual previews (added to Shots.All; contact sheets): the beach penalty in 3D (run-up, the ball's flight,
    /// the keeper's dive, the net's ripple), a Gullway rider getting in at the rear door, riding and getting out, a
    /// friend in the front passenger seat, hands on the jet ski's bars and the speedboat's wheel with spray, the
    /// Tacoluna taco van with its hatch open, and Ember Hill over the tunnel. Plus a diagnostic for the marina shot (long
    /// stray triangles near the water).
    /// </summary>
    public static class Round8Shots
    {
        public static void Add(List<Shots.Shot> list)
        {
            list.Add(Seq("soccer_shot", 16f, Soccer));
            list.Add(Seq("rider_pickup", 15.5f, Rider));
            list.Add(Seq("friend_passenger", 14.8f, Friend));
            list.Add(Seq("jetski_hands", 14.5f, Boats));
            list.Add(Seq("taco_livery", 12.5f, Taco));
            list.Add(Seq("tunnel_exterior", 15.5f, Tunnel));
            list.Add(Seq("marina_probe", 15.2f, MarinaProbe));
        }

        const float Step = 1f / 60f;

        /// <summary>A contact-sheet shot whose Frame(i) may advance the scene (time only moves forward).</summary>
        static Shots.Shot Seq(string name, float hour, Func<Transform, (int, Func<int, (Vector3, Vector3, float)>)> build)
        {
            Func<int, (Vector3, Vector3, float)> frame = null;
            var shot = new Shots.Shot { Name = name, Hour = hour };
            shot.Build = (root, sky) =>
            {
                var (n, f) = build(root);
                frame = f;
                shot.Frames = n;
                sky.SetHour(hour);
                return (Vector3.zero, Vector3.forward, 50f);
            };
            shot.Frame = i =>
            {
                foreach (var c in Camera.allCameras) c.nearClipPlane = 0.05f;
                var v = frame(i);
                VehicleView.CameraPosition = v.Item1;
                return v;
            };
            return shot;
        }

        static Vector3 Ahead(Vector3 eye, Vector3 at, float k) => eye + (at - eye) * k;

        // MARK: 9 - the penalty

        static (int, Func<int, (Vector3, Vector3, float)>) Soccer(Transform root)
        {
            var pts = Bootstrap.PitchPointsWorld;
            var shooter = new HumanView(PeopleShowcase.LookFor(2024UL), root, true);
            var look = PeopleShowcase.LookFor(77001UL);
            look.Top = TopKind.LongSleeve; look.TopColour = new Color(0.18f, 0.85f, 0.35f); look.TopPattern = ClothPattern.Solid; look.TopPrint = 0;
            look.Bottom = BottomKind.Shorts; look.BottomColour = new Color(0.08f, 0.08f, 0.1f); look.Bag = 0; look.Hat = HatKind.None; look.Jacket = false;
            var keeper = new HumanView(look, root, true);
            var net = CityBuilder.Last?.GoalNetA;
            var s = new Soccer3D(root, shooter, keeper, net, pts["goal_a"], pts["penalty_spot"]);
            for (int k = 0; k < 30; k++) s.Tick(Step);
            // Low into the shooter's left corner; the keeper guesses the same side but it's past him.
            s.Shoot(KickResult.Goal, -0.86, 0.62, 0.8, -1);
            float t = 0f;
            float[] times = { 0.25f, 0.66f, 0.8f, 0.92f, 1.1f, 1.45f, 2.2f, 2.9f };
            var goal = s.GoalCentre; var spot = s.Spot;
            var toGoal = (goal - spot).normalized; var across = Vector3.Cross(Vector3.up, toGoal).normalized;
            var behind = (spot - toGoal * 4.3f + across * 0.55f + Vector3.up * 1.85f, goal + Vector3.up * 0.95f + toGoal * 0.6f, 48f);
            var side = (goal - toGoal * 3.2f - across * 6.5f + Vector3.up * 1.7f, goal + toGoal * 0.5f + Vector3.up * 0.9f, 50f);
            var rear = (goal + toGoal * 3.6f - across * 2.6f + Vector3.up * 1.4f, goal + Vector3.up * 0.7f - across * 1.2f, 50f);
            return (times.Length, i =>
            {
                while (t < times[i] - 1e-4f) { s.Tick(Step); t += Step; }
                if (i == 0) Debug.Log($"[NG R8] soccer: keeper {keeper.DrawnPosition}, ball {s.BallPosition}");
                if (i == times.Length - 1) Debug.Log($"[NG R8] soccer: net hits {s.NetHits}, ripples {net?.Ripples}, keeper off his line {s.KeeperOffset:0.00} m, ball in net {s.BallInNet}");
                return i < 3 ? behind : i < 5 ? side : i < 7 ? rear : behind;
            });
        }

        // MARK: 10 - the Gullway rider

        static (int, Func<int, (Vector3, Vector3, float)>) Rider(Transform root)
        {
            var car = new VehicleView("meridian", new Color(0.86f, 0.87f, 0.9f), root);
            var carPos = new Vector3(46f, 0f, 118f);
            for (int k = 0; k < 10; k++) car.Pose(carPos, 90f, 0f, 0f, false, false, Step);
            var driver = new HumanView(HumanLook.Player(), root, true);
            var rider = new HumanView(PeopleShowcase.LookFor(5150UL), root, true);
            var move = new VehicleTransition();
            int door = car.DoorForSeat(2);
            var kerbDir = car.Root.transform.right * car.DoorSideOf(door);
            var from = car.DoorStandWorldOf(door) + kerbDir * 3.2f + car.Root.transform.forward * 1.5f;
            from.y = Shots.GroundAt(from);
            void PoseDriver()
            {
                driver.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                driver.SetVehicle(car, 0f, 0f);
                driver.Pose(car.SeatWorld, 90f, 0f, HumanMotion.Sit, Step);
            }
            for (int k = 0; k < 20; k++) { PoseDriver(); rider.SetIdle(IdleActivity.Phone); rider.Pose(from, Mathf.Atan2(-kerbDir.x, -kerbDir.z) * Mathf.Rad2Deg, 0f, HumanMotion.Stand, Step); }
            rider.SetIdle(IdleActivity.None);
            move.BeginEnter(car, from, Mathf.Atan2(-kerbDir.x, -kerbDir.z) * Mathf.Rad2Deg, 2);
            float total = move.Remaining;
            float t = 0f; int phase = 0; float exitAt = total + 1.2f; bool exiting = false;
            var outTo = car.DoorOutWorldOf(door) + kerbDir * 1.4f + car.Root.transform.forward * 0.8f;
            outTo.y = Shots.GroundAt(outTo);
            float[] times = { 0.5f, total * 0.45f, total * 0.62f, total * 0.8f, total + 0.6f, exitAt + 0.35f, exitAt + 0.9f, exitAt + 2.4f };
            var t0 = car.Root.transform;
            var kerbEye = carPos + kerbDir * 5.2f + t0.forward * -3.6f + Vector3.up * 1.55f;
            var kerbAt = car.SeatWorldOf(2) + Vector3.up * 0.2f;
            var inside = (car.SeatWorldOf(2) + kerbDir * 2.3f + t0.forward * 0.5f + Vector3.up * 0.62f, car.SeatWorldOf(2) + Vector3.up * 0.38f, 50f);
            return (times.Length, i =>
            {
                while (t < times[i] - 1e-4f)
                {
                    car.Pose(carPos, 90f, 0f, 0f, false, false, Step);
                    PoseDriver();
                    if (!exiting && t >= exitAt) { exiting = true; move.BeginExit(car, outTo, 90f, 2); }
                    if (move.Active) move.Pose(rider, Step, out _);
                    else if (!exiting)
                    {
                        rider.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                        rider.SetVehicle(car, 0f, 0f, true);
                        rider.SetAttention(car.SeatWorldOf(2) + kerbDir * 4f + Vector3.up * 0.5f);
                        rider.Pose(car.SeatWorldOf(2), 90f, 0f, HumanMotion.Sit, Step);
                    }
                    else
                    {
                        rider.Tilt = Quaternion.identity;
                        var at = rider.DrawnPosition + t0.forward * (1.35f * Step);
                        at.y = Shots.GroundAt(at);
                        rider.Pose(at, 90f, 1.35f, HumanMotion.Walk, Step);
                    }
                    t += Step;
                }
                phase = i;
                if (i == 4) Debug.Log($"[NG R8] rider: seated {Vector3.Distance(rider.DrawnPosition, car.SeatWorldOf(2)):0.00} m from the rear seat, door {door} at {car.GetDoor(door):0.00}");
                return i == 4 ? inside : (kerbEye, kerbAt, 46f);
            });
        }

        // MARK: 11 - the friend in the passenger seat

        static (int, Func<int, (Vector3, Vector3, float)>) Friend(Transform root)
        {
            var car = new VehicleView("bastion", new Color(0.1f, 0.2f, 0.42f), root);
            var carPos = new Vector3(46f, 0f, 118f);
            for (int k = 0; k < 10; k++) car.Pose(carPos, 90f, 0f, 0f, false, false, Step);
            var driver = new HumanView(HumanLook.Player(), root, true);
            var friend = new HumanView(FriendLooks.Of(FriendID.Juno), root, true);
            var move = new VehicleTransition();
            var kerbDir = car.Root.transform.right * car.DoorSideOf(1);
            var from = car.DoorStandWorldOf(1) + kerbDir * 2.5f - car.Root.transform.forward * 2f;
            from.y = Shots.GroundAt(from);
            move.BeginEnter(car, from, 90f, 1);
            float total = move.Remaining, t = 0f;
            float[] times = { total * 0.5f, total * 0.8f, total + 1.0f, total + 2.4f, total + 3.6f };
            var t0 = car.Root.transform;
            var b = car.Model.Bounds;
            return (times.Length, i =>
            {
                while (t < times[i] - 1e-4f)
                {
                    car.Pose(carPos, 90f, 0f, 0f, false, false, Step);
                    driver.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                    driver.SetVehicle(car, 0f, 0f);
                    driver.SetAttention(t > total + 2f ? friend.HeadPosition : (Vector3?)null);
                    driver.Pose(car.SeatWorld, 90f, 0f, HumanMotion.Sit, Step);
                    if (move.Active) move.Pose(friend, Step, out _);
                    else
                    {
                        friend.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                        friend.SetVehicle(car, 0f, 0f, true);
                        friend.Talk(t > total + 1.5f);
                        friend.SetAttention(t > total + 1.5f ? driver.HeadPosition : car.SeatWorldOf(1) + t0.forward * 10f + Vector3.up * 0.6f);
                        friend.Pose(car.SeatWorldOf(1), 90f, 0f, HumanMotion.Sit, Step);
                    }
                    t += Step;
                }
                if (i == 2) Debug.Log($"[NG R8] friend: seated {Vector3.Distance(friend.DrawnPosition, car.SeatWorldOf(1)):0.00} m from the passenger seat (side {Mathf.Sign(Vector3.Dot(friend.DrawnPosition - carPos, t0.right))}, driver side {car.DoorSide})");
                switch (i)
                {
                    case 0: case 1: return (carPos + kerbDir * 5.5f - t0.forward * 3.5f + Vector3.up * 1.6f, car.SeatWorldOf(1) + Vector3.up * 0.2f, 46f);
                    case 2: return (t0.TransformPoint(new Vector3(car.DoorSideOf(1) * 1.4f, 2.0f, b.max.z + 1.6f)), car.SeatWorldOf(1) * 0.5f + car.SeatWorld * 0.5f + Vector3.up * 0.5f, 40f);
                    case 3: return (car.SeatWorldOf(1) + kerbDir * 2.0f + t0.forward * 0.9f + Vector3.up * 0.6f, car.SeatWorldOf(1) * 0.6f + car.SeatWorld * 0.4f + Vector3.up * 0.45f, 56f);
                    default: return (t0.TransformPoint(car.SeatLocal(1) * 0f + new Vector3(0f, car.SeatLocal(1).y + 0.75f, car.SeatLocal(1).z + 0.75f)), (car.SeatWorldOf(1) + car.SeatWorld) * 0.5f + Vector3.up * 0.5f, 72f);
                }
            });
        }

        // MARK: 12 - hands on the jet ski and the boat

        static (int, Func<int, (Vector3, Vector3, float)>) Boats(Transform root)
        {
            var ski = new BoatView(VehicleID.JetSki, new Color(0.95f, 0.45f, 0.08f), root);
            var boat = new BoatView(VehicleID.Speedboat, new Color(0.12f, 0.24f, 0.46f), root);
            var rider = new HumanView(HumanLook.Player(), root, true);
            var skipper = new HumanView(PeopleShowcase.LookFor(9191UL), root, true);
            var s0 = new Vector3(700f, 0f, -150f); var b0 = new Vector3(760f, 0f, -170f);
            float t = 0f, syaw = 20f, byaw = 0f;
            Vector3 sp = s0, bp = b0;
            void Run(float until, float turn)
            {
                while (t < until - 1e-4f)
                {
                    t += Step;
                    syaw += turn * Step; byaw += turn * 0.5f * Step;
                    sp += Quaternion.Euler(0f, syaw, 0f) * Vector3.forward * (14f * Step);
                    bp += Quaternion.Euler(0f, byaw, 0f) * Vector3.forward * (11f * Step);
                    ski.Pose(sp, syaw, 0.85f, 0.9f, t, Step);
                    boat.Pose(bp, byaw, 0.75f, 0.85f, t, Step);
                    rider.SetBoat(ski, 0.8f);
                    rider.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, syaw, 0f)) * ski.SeatRotation;
                    rider.Pose(ski.SeatWorld, syaw, 0f, HumanMotion.Ride, Step);
                    skipper.SetBoat(boat, 0.7f);
                    skipper.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, byaw, 0f)) * boat.SeatRotation;
                    skipper.Pose(boat.SeatWorld, byaw, 0f, HumanMotion.Sit, Step);
                }
            }
            float[] until = { 2.5f, 4.2f, 5.4f, 6.6f };
            float[] turns = { 0f, 32f, -36f, 10f };
            return (until.Length, i =>
            {
                VehicleView.CameraPosition = sp + new Vector3(-6f, 3f, -6f);
                Run(until[i], turns[i]);
                var sf = Quaternion.Euler(0f, syaw, 0f);
                var bf = Quaternion.Euler(0f, byaw, 0f);
                if (i == 0) { ski.Grips(out var gl, out var gr); Debug.Log($"[NG R8] jet ski: spray {ski.SprayAlive}, wake {ski.WakePoints}, grips {gl} {gr}, rider seat {ski.SeatWorld}"); }
                switch (i)
                {
                    case 0: return (sp + sf * new Vector3(2.4f, 1.5f, 1.6f), ski.SeatWorld + sf * new Vector3(0f, 0.2f, 0.35f), 45f);
                    case 1: return (sp + sf * new Vector3(-2.2f, 1.9f, -4.6f), ski.SeatWorld + Vector3.up * 0.2f, 50f);
                    case 2: return (bp + bf * new Vector3(2.6f, 2.1f, 1.2f), boat.WheelWorld + Vector3.down * 0.1f, 46f);
                    default: return (sp + sf * new Vector3(5.5f, 2.2f, 6f), sp + Vector3.up * 0.6f, 48f);
                }
            });
        }

        // MARK: 13 - the taco van

        static (int, Func<int, (Vector3, Vector3, float)>) Taco(Transform root)
        {
            var van = new VehicleView("haulmark", new Color(0.97f, 0.96f, 0.93f), root);
            var at = new Vector3(46f, 0f, 118f);
            for (int k = 0; k < 6; k++) van.Pose(at, 90f, 0f, 0f, false, false, Step);
            van.SetTacoTruck(true);
            van.Taco.SetOpen(1f);
            var t0 = van.Root.transform;
            float kerb = -van.DoorSide;
            var kerbDir = t0.right * kerb;
            // A customer at the counter.
            var customer = new HumanView(PeopleShowcase.LookFor(31337UL), root, true);
            var cpos = t0.TransformPoint(new Vector3(kerb * 2.0f, 0f, -1.6f)); cpos.y = Shots.GroundAt(cpos);
            for (int k = 0; k < 30; k++) { customer.SetAttention(t0.TransformPoint(new Vector3(kerb * 1f, 1.9f, -1.6f))); customer.Pose(cpos, Mathf.Atan2(-kerbDir.x, -kerbDir.z) * Mathf.Rad2Deg, 0f, HumanMotion.Stand, Step); }
            Debug.Log($"[NG R8] taco van: livery {van.Taco.Livery.name} ({van.Taco.Livery.GetTexture("_BaseMap")?.width}px), hatch {van.Taco.HatchOpen:0.00}");
            return (4, i =>
            {
                switch (i)
                {
                    case 0: return (t0.TransformPoint(new Vector3(kerb * 6.2f, 2.1f, 2.6f)), t0.TransformPoint(new Vector3(kerb * 0.6f, 1.7f, -1.5f)), 46f);
                    case 1: return (t0.TransformPoint(new Vector3(kerb * 3.4f, 1.6f, -3.6f)), t0.TransformPoint(new Vector3(kerb * 0.9f, 1.85f, -1.5f)), 44f);
                    case 2: return (t0.TransformPoint(new Vector3(-kerb * 6.4f, 2.0f, -3.4f)), t0.TransformPoint(new Vector3(0f, 1.7f, -1.4f)), 46f);
                    default: return (t0.TransformPoint(new Vector3(kerb * 2.4f, 2.6f, -7.6f)), t0.TransformPoint(new Vector3(0f, 1.6f, -1.6f)), 46f);
                }
            });
        }

        // MARK: 14 - Ember Hill over the tunnel

        static (int, Func<int, (Vector3, Vector3, float)>) Tunnel(Transform root)
        {
            var r = Round7Places.EmberTunnel;
            var c = Units.ToWorld(r.Center);
            float x0 = (float)(r.MinX / Units.PointsPerMetre), x1 = (float)(r.MaxX / Units.PointsPerMetre);
            var car = new VehicleView("bastion", new Color(0.08f, 0.12f, 0.22f), root);
            for (int k = 0; k < 4; k++) car.Pose(new Vector3(x0 - 14f, 0f, c.z + 4.6f), -90f, 10f, 0f, false, false, Step);
            Debug.Log($"[NG R8] tunnel hill: {CityBuilder.Last?.TunnelHillQuads} quads, {CityBuilder.Last?.TunnelHillTrees} trees and shrubs");
            return (4, i =>
            {
                switch (i)
                {
                    case 0: return (new Vector3(x0 - 42f, 4.2f, c.z - 11f), new Vector3(x0, 6f, c.z), 52f);
                    case 1: return (new Vector3(x0 - 45f, 48f, c.z - 70f), new Vector3((x0 + x1) * 0.5f, 8f, c.z), 48f);
                    case 2: return (new Vector3(x1 + 38f, 3.2f, c.z + 9f), new Vector3(x1, 6.5f, c.z), 54f);
                    default: return (new Vector3(x0 - 8f, 1.7f, c.z - 3f), new Vector3(x0 + 10f, 4.5f, c.z + 1f), 64f);
                }
            });
        }

        // MARK: 15 - the marina's stray line, bracketed

        /// <summary>The r7_marina view three times: the city alone, then with the speedboat (posed as in that shot), then
        /// with the jet ski too - which frame first shows the line says what draws it.</summary>
        static (int, Func<int, (Vector3, Vector3, float)>) MarinaProbe(Transform root)
        {
            var city = CityBuilder.Last;
            var at = city != null ? city.MarinaPoint : new Vector3(825f, 0f, 14f);
            var view = (new Vector3(852f, 5.5f, -12f), at + new Vector3(-3f, 0.5f, 12f), 50f);
            return (3, i =>
            {
                if (i == 1)
                {
                    var boat = new BoatView(VehicleID.Speedboat, new Color(0.12f, 0.24f, 0.46f), root);
                    for (int k = 0; k < 60; k++) boat.Pose(new Vector3(845f, 0f, 8f - k * 0.25f), 180f, 0.3f, 0.5f, k / 30f, 1f / 30f);
                }
                if (i == 2)
                {
                    var ski = new BoatView(VehicleID.JetSki, new Color(0.95f, 0.45f, 0.08f), root);
                    var berth = Units.ToWorld(NeonCore.Marina.RentalDock.Berth);
                    for (int k = 0; k < 20; k++) ski.Pose(berth, 180f, 0f, 0f, k / 30f, 1f / 30f);
                    Debug.Log($"[NG R8] marina probe: berth {berth}");
                }
                return view;
            });
        }

        // MARK: Diagnostics

        /// <summary>Logs any triangle near `centre` (within `radius`, x/z) with an edge longer than `maxEdge` metres -
        /// a stray sliver across the view (the marina shot's line). Names the object and its material.</summary>
        public static void ScanLongEdges(Vector3 centre, float radius, float maxEdge)
        {
            int found = 0, unreadable = 0;
            var box = new Bounds(centre, new Vector3(radius * 2f, 200f, radius * 2f));
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                var mesh = mf.sharedMesh;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mesh == null || mr == null || !mr.enabled || !mf.gameObject.activeInHierarchy) continue;
                if (!mr.bounds.Intersects(box)) continue;
                if (!mesh.isReadable) { unreadable++; continue; }
                var v = mesh.vertices;
                var m = mf.transform.localToWorldMatrix;
                for (int sub = 0; sub < mesh.subMeshCount && found < 12; sub++)
                {
                    var tris = mesh.GetTriangles(sub);
                    for (int k = 0; k < tris.Length && found < 12; k += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(v[tris[k]]), b = m.MultiplyPoint3x4(v[tris[k + 1]]), cc = m.MultiplyPoint3x4(v[tris[k + 2]]);
                        float e = Mathf.Max((a - b).magnitude, Mathf.Max((b - cc).magnitude, (cc - a).magnitude));
                        if (e < maxEdge) continue;
                        // Only slivers: thin for their length (a big flat water or ground quad is fine).
                        float area = Vector3.Cross(b - a, cc - a).magnitude * 0.5f;
                        if (2f * area / e > 0.6f) continue;
                        bool near = false;
                        foreach (var p in new[] { a, b, cc }) near |= new Vector2(p.x - centre.x, p.z - centre.z).magnitude < radius;
                        if (!near) continue;
                        var mats = mr.sharedMaterials;
                        found++;
                        Debug.Log($"[NG R8] long edge: '{mf.name}' (parent '{mf.transform.parent?.name}') mat '{(sub < mats.Length && mats[sub] != null ? mats[sub].name : "?")}' {a} {b} {cc}");
                    }
                }
            }
            Debug.Log($"[NG R8] long-edge scan round {centre} ({radius} m, edges over {maxEdge} m): {found} found, {unreadable} meshes not readable");
        }
    }
}
