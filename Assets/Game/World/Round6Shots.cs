using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 previews (added to Shots.All): the cockpit view with the driver's head hidden, the opened driver's door
    /// (jambs, sill, door edges) on four cars from outside and in, the modelled street props by day and by night, the
    /// three interiors, plain garments up close, and the hair fixes (crop, afro, long) from the front and above.
    /// Also a self-test of the frame-time recorder (PerfLog): no allocation while recording, a written report.
    /// </summary>
    public static class Round6Shots
    {
        public static void Add(List<Shots.Shot> list)
        {
            CityBuilder.MaterialCensus = new Dictionary<string, int>();
            list.Add(new Shots.Shot { Name = "r6_cockpit", Hour = 15.5f, Build = (root, sky) => Cockpit(root) });
            list.Add(HandsSheet());
            list.Add(Sheet("r6_doors", 15.5f, Doors));
            list.Add(new Shots.Shot { Name = "r6_door_out", Hour = 15.5f, Build = (root, sky) => DoorClose(root, false) });
            list.Add(new Shots.Shot { Name = "r6_door_in", Hour = 15.5f, Build = (root, sky) => DoorClose(root, true) });
            list.Add(Sheet("r6_props", 14.5f, Props));
            list.Add(Sheet("r6_props_night", 22.5f, Props));
            list.Add(Sheet("r6_interiors", 15f, InteriorFrames));
            list.Add(new Shots.Shot { Name = "people_clothes", Hour = 15.5f, Build = (root, sky) => Clothes(root, false) });
            list.Add(new Shots.Shot { Name = "people_clothes_back", Hour = 15.5f, Build = (root, sky) => Clothes(root, true) });
            list.Add(new Shots.Shot { Name = "people_hair_fix", Hour = 15.5f, Build = (root, sky) => HairFix(root, 0) });
            list.Add(new Shots.Shot { Name = "people_hair_top", Hour = 15.5f, Build = (root, sky) => HairFix(root, 1) });
            PerfSelfTest();
        }

        static Shots.Shot Sheet(string name, float hour, Func<Transform, List<(Vector3, Vector3, float)>> build)
        {
            List<(Vector3, Vector3, float)> frames = null;
            var shot = new Shots.Shot { Name = name, Hour = hour };
            shot.Build = (root, sky) =>
            {
                frames = build(root);
                shot.Frames = frames.Count;
                sky.SetHour(hour);            // props made after the city register their night glow late
                return frames[0];
            };
            shot.Frame = i => frames[Mathf.Clamp(i, 0, frames.Count - 1)];
            return shot;
        }

        static float G(Vector3 p) => Shots.GroundAt(p);

        // MARK: Cockpit (phase 1)

        /// <summary>The player seated in the coupe, seen from their own eyes: the head and hair are hidden, the hands
        /// on the wheel stay. Logs what is hidden.</summary>
        static (Vector3, Vector3, float) Cockpit(Transform root)
        {
            var car = new VehicleView("kestrel", new Color(0.55f, 0.04f, 0.08f), root);
            var carPos = new Vector3(46f, 0f, 118f);
            car.Pose(carPos, 90f, 0f, 0f, false, false, 1f / 30f);
            car.PrepareInterior();
            var look = HumanLook.Player();
            look.Hair = HairStyle.Locs;                    // long hanging hair: the worst case for strands in view
            var body = new HumanView(look, root, true);
            var eye = car.CockpitEyeWorld + car.BodyForward * 0.1f;
            VehicleView.CameraPosition = eye;
            for (int k = 0; k < 40; k++)
            {
                car.Pose(carPos, 90f, 0f, 0.15f, false, false, 1f / 30f);
                body.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                body.SetVehicle(car, 0f, 0f);
                body.Pose(car.SeatWorld, 90f, 0f, HumanMotion.Sit, 1f / 30f);
            }
            if (CityBuilder.MaterialCensus != null)
            {
                var top = new List<KeyValuePair<string, int>>(CityBuilder.MaterialCensus);
                top.Sort((x, y) => y.Value.CompareTo(x.Value));
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < top.Count && i < 60; i++) sb.Append(top[i].Key).Append('x').Append(top[i].Value).Append(", ");
                Debug.Log($"[NG R6] chunk materials ({top.Count} layer/material pairs): {sb}");
            }
            Debug.Log($"[NG R6] cockpit: head parts hidden {body.FirstPersonHidden} ({HumanView.FirstPersonRadius:0.00} m radius), camera {Vector3.Distance(eye, body.HeadPosition):0.00} m from the head bone");
            var at = eye + Quaternion.Euler(5f, 0f, 0f) * car.BodyForward * 5f + Vector3.down * 0.45f;
            return (eye, at, 66f);
        }

        /// <summary>Diagnostic sheet: the hands on the wheel from the driver's eyes, zoomed on the left hand, with parts
        /// switched off in turn (all / body only / all but the body / no jacket or top) to see what the wrist spikes are.</summary>
        static Shots.Shot HandsSheet()
        {
            var shot = new Shots.Shot { Name = "r6_hands", Hour = 15.5f, Frames = 4 };
            HumanView body = null;
            (Vector3, Vector3, float) view = default, wide = default;
            shot.Build = (root, sky) =>
            {
                var car = new VehicleView("kestrel", new Color(0.55f, 0.04f, 0.08f), root);
                var carPos = new Vector3(46f, 0f, 118f);
                car.Pose(carPos, 90f, 0f, 0f, false, false, 1f / 30f);
                car.PrepareInterior();
                body = new HumanView(HumanLook.Player(), root, true);
                var eye = car.CockpitEyeWorld + car.BodyForward * 0.1f;
                VehicleView.CameraPosition = eye;
                for (int k = 0; k < 40; k++)
                {
                    car.Pose(carPos, 90f, 0f, 0.15f, false, false, 1f / 30f);
                    body.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                    body.SetVehicle(car, 0f, 0f);
                    body.Pose(car.SeatWorld, 90f, 0f, HumanMotion.Sit, 1f / 30f);
                }
                var t = car.Root.transform;
                var sw = car.SteeringWheelWorld;
                view = (eye, sw + (t.right * -car.DoorSide) * 0.0f, 34f);
                wide = (eye, sw, 34f);
                var names = new List<string>();
                foreach (var r in body.Root.GetComponentsInChildren<Renderer>(true)) names.Add(r.name + (r.enabled ? "" : "(off)") + (r is SkinnedMeshRenderer ? "[s]" : ""));
                Debug.Log("[NG R6] driver parts: " + string.Join(", ", names));
                return view;
            };
            shot.Frame = i =>
            {
                if (body != null)
                    foreach (var r in body.Root.GetComponentsInChildren<Renderer>(true))
                    {
                        bool isBody = r.name == "Body";
                        bool cloth = r.name == "Jacket" || r.name == "Top";
                        r.enabled = i <= 0 || (i == 1 ? isBody : i == 2 ? !isBody : !cloth);
                    }
                return view;
            };
            return shot;
        }

        /// <summary>The seated driver from outside the car (through the open door, over the bonnet, above) and from the
        /// cockpit: arms, wrists and hands on the wheel.</summary>
        static List<(Vector3, Vector3, float)> Driver(Transform root)
        {
            var car = new VehicleView("kestrel", new Color(0.55f, 0.04f, 0.08f), root);
            var carPos = new Vector3(46f, 0f, 118f);
            car.Pose(carPos, 90f, 0f, 0f, false, false, 1f / 30f);
            car.DoorOpen = 1f;
            car.PrepareInterior();
            var body = new HumanView(HumanLook.Player(), root, true);
            VehicleView.CameraPosition = new Vector3(1e6f, 0f, 0f);
            for (int k = 0; k < 40; k++)
            {
                car.Pose(carPos, 90f, 0f, 0.15f, false, false, 1f / 30f);
                body.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, 90f, 0f)) * car.SeatRotation;
                body.SetVehicle(car, 0f, 0f);
                body.Pose(car.SeatWorld, 90f, 0f, HumanMotion.Sit, 1f / 30f);
            }
            var t = car.Root.transform;
            var sw = car.SteeringWheelWorld;
            float side = car.DoorSide;
            var frames = new List<(Vector3, Vector3, float)>
            {
                (t.TransformPoint(new Vector3(side * 1.9f, 1.3f, car.Seat.z + 0.6f)), sw, 32f),
                (t.TransformPoint(new Vector3(side * 0.2f, 1.6f, car.Seat.z + 2.2f)), sw + Vector3.down * 0.1f, 34f),
                (t.TransformPoint(new Vector3(side * 0.9f, 1.5f, car.Seat.z + 0.2f)), sw, 40f),
                (car.CockpitEyeWorld + car.BodyForward * 0.1f, sw + Vector3.down * 0.12f, 50f),
            };
            return frames;
        }

        /// <summary>One car's opened door large: from outside onto the opening, or from the passenger seat.</summary>
        static (Vector3, Vector3, float) DoorClose(Transform root, bool inside)
        {
            var v = new VehicleView("kestrel", new Color(0.55f, 0.04f, 0.08f), root);
            var p = new Vector3(46f, 0f, 118f);
            v.Pose(p, 90f, 0f, 0f, false, false, 0f);
            v.DoorOpen = 1f;
            v.Pose(p, 90f, 0f, 0f, false, false, 1f / 30f);
            var b = v.Model.Bounds;
            float side = v.DoorSide;
            var t = v.Root.transform;
            if (!inside)
                return (t.TransformPoint(new Vector3(side * (b.extents.x + 1.6f), 1.15f, v.Seat.z - 1.7f)), t.TransformPoint(new Vector3(side * (b.extents.x - 0.2f), 0.6f, v.Seat.z + 0.15f)), 50f);
            return (t.TransformPoint(new Vector3(-side * 0.4f, v.Seat.y + 0.78f, v.Seat.z + 0.05f)), t.TransformPoint(new Vector3(side * (b.extents.x + 0.4f), v.Seat.y - 0.2f, v.Seat.z + 0.25f)), 74f);
        }

        // MARK: Doors (phase 5)

        static List<(Vector3, Vector3, float)> Doors(Transform root)
        {
            var frames = new List<(Vector3, Vector3, float)>();
            var names = new[] { "kestrel", "pipit", "bastion", "meridian" };
            var colours = new[] { new Color(0.55f, 0.04f, 0.08f), new Color(0.2f, 0.52f, 0.44f), new Color(0.86f, 0.87f, 0.9f), new Color(0.08f, 0.12f, 0.22f) };
            for (int i = 0; i < names.Length; i++)
            {
                var v = new VehicleView(names[i], colours[i], root);
                var p = new Vector3(30f + i * 12f, 0f, 118f);
                v.Pose(p, 90f, 0f, 0f, false, false, 0f);
                v.DoorOpen = 1f;
                v.Pose(p, 90f, 0f, 0f, false, false, 1f / 30f);
                var b = v.Model.Bounds;
                float side = v.DoorSide;
                // outside: from behind the open door, low three-quarter onto the opening
                var outEye = v.Root.transform.TransformPoint(new Vector3(side * (b.extents.x + 1.9f), 1.25f, v.Seat.z - 2.0f));
                var target = v.Root.transform.TransformPoint(new Vector3(side * (b.extents.x - 0.25f), 0.65f, v.Seat.z + 0.2f));
                frames.Add((outEye, target, 46f));
                // inside: from the passenger seat toward the open door (sill, pillars, door edge and card)
                var inEye = v.Root.transform.TransformPoint(new Vector3(-side * b.extents.x * 0.35f, v.Seat.y + 0.75f, v.Seat.z - 0.1f));
                var inAt = v.Root.transform.TransformPoint(new Vector3(side * (b.extents.x + 0.6f), v.Seat.y - 0.1f, v.Seat.z + 0.35f));
                frames.Add((inEye, inAt, 70f));
            }
            return frames;
        }

        // MARK: Props (phase 4)

        static List<(Vector3, Vector3, float)> Props(Transform root)
        {
            var frames = new List<(Vector3, Vector3, float)>();
            var d = District.PortAurora;
            var views = new StreetLifeViews(root, d);
            Debug.Log($"[NG R6] props: {views.RampsBuilt} skate features, {views.StopSignsBuilt} shelters, {PropStats(root)}");
            // skate plaza: overview, quarter pipe and ledge close
            if (SkatePlaza.Has(d))
            {
                var area = SkatePlaza.Area(d);
                var c = Units.ToWorld(area.Center);
                float aw = (float)area.Width * Units.Metre, ah = (float)area.Height * Units.Metre;
                frames.Add((c + new Vector3(-aw * 0.55f, 6f, -ah * 0.65f), c + new Vector3(0f, 0.5f, 0f), 55f));
                foreach (var f in SkatePlaza.Features(d))
                {
                    if (f.Name != "Quarter pipe" && f.Name != "Kicker") continue;
                    var fc = Units.ToWorld(f.Area.Center);
                    var up = new Vector3((float)f.Up.X, 0f, (float)f.Up.Y);
                    var side = Vector3.Cross(up, Vector3.up);
                    frames.Add((fc - up * 6f + side * 3.5f + Vector3.up * 1.8f, fc + Vector3.up * 0.6f, 50f));
                }
            }
            // a garage: a high three-quarter overview and a low view from the street corner
            foreach (var z in d.Zones.Values)
            {
                if (z.Kind != ZoneKind.Hideout) continue;
                var c = Units.ToWorld(z.Rect.Center);
                frames.Add((c + new Vector3(-17f, 9f, -21f), c + new Vector3(0f, 4f, 0f), 55f));
                frames.Add((c + new Vector3(15f, 1.7f, -16f), c + new Vector3(0f, 3.5f, 0f), 58f));
                break;
            }
            // the body shop
            if (d.Zones.TryGetValue(ZoneID.PaintBay, out var bay))
            {
                var c = Units.ToWorld(bay.Rect.Center);
                frames.Add((c + new Vector3(-9f, 3.5f, -11f), c + new Vector3(0f, 2.5f, 0f), 50f));
            }
            // a bus shelter
            var line = BusLines.HarborLoop(d);
            if (line != null && line.Stops.Count > 0)
            {
                var s = line.Stops[0];
                var at = Units.ToWorld(s.Door, CityBuilder.Kerb);
                var rot = Units.Rotation(s.Heading);
                frames.Add((at + rot * new Vector3(-3.5f, 1.7f, -4.5f), at + rot * new Vector3(1.4f, 1.3f, 0f), 50f));
            }
            // the roadblock barricades and cones, and the tow hook on its line
            var a = new Vector3(60f, 0f, 117.5f); var b2 = new Vector3(60f, 0f, 124f);
            views.ShowBarriersForShot(a, b2);
            frames.Add(((a + b2) * 0.5f + new Vector3(-8f, 2.2f, -2.5f), (a + b2) * 0.5f + new Vector3(0f, 0.6f, 0f), 45f));
            var hookTop = new Vector3(70f, 2.3f, 112f);
            views.TowLine(hookTop, hookTop + new Vector3(0.6f, -1.6f, 0.4f));
            frames.Add((hookTop + new Vector3(-1.2f, -1.1f, -1.4f), hookTop + new Vector3(0.6f, -1.75f, 0.4f), 35f));
            return frames;
        }

        static string PropStats(Transform root)
        {
            var t = root.Find("Round5Props");
            if (t == null) return "no props root";
            int objects = 0, subs = 0, tris = 0;
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                objects++; subs += mf.sharedMesh.subMeshCount;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += (int)mf.sharedMesh.GetIndexCount(s) / 3;
            }
            return $"{objects} objects, {subs} sub-meshes (draws), {tris / 1000}k triangles";
        }

        // MARK: Interiors (phase 8)

        static List<(Vector3, Vector3, float)> InteriorFrames(Transform root)
        {
            var frames = new List<(Vector3, Vector3, float)>();
            int i = 0;
            foreach (InteriorKind k in Enum.GetValues(typeof(InteriorKind)))
            {
                var anchor = new GameObject("Anchor " + k).transform;
                anchor.SetParent(root, false);
                anchor.position = new Vector3(-60f - i * 20f, 0f, -60f);
                var info = Interiors.Build(k, anchor);
                var size = Interiors.Size(k);
                Debug.Log($"[NG R6] interior {k}: {info.DrawCalls} sub-meshes (draws), points {string.Join(", ", info.Points.Keys)}, seats {string.Join(", ", info.Seats.Keys)}");
                var a = anchor.position;
                // from the door looking in, and from the back corner looking toward the door side
                frames.Add((a + new Vector3(0.4f, 1.65f, 0.35f), a + new Vector3(-0.5f, 0.9f, size.z * 0.7f), 78f));
                frames.Add((a + new Vector3(size.x * 0.12f, 1.7f, size.z * 0.42f), a + new Vector3(-size.x * 0.5f, 0.9f, size.z * 0.95f), 80f));
                i++;
            }
            return frames;
        }

        // MARK: People (phases 2 and 3)

        /// <summary>Plain garments up close (no prints, mid colours): tee, long sleeve, shirt, hoodie, tank, dress.</summary>
        static (Vector3, Vector3, float) Clothes(Transform root, bool back)
        {
            var tops = new[] { TopKind.Tee, TopKind.LongSleeve, TopKind.Shirt, TopKind.Hoodie, TopKind.Tank, TopKind.Dress };
            var cols = new[] { new Color(0.55f, 0.62f, 0.7f), new Color(0.75f, 0.72f, 0.66f), new Color(0.35f, 0.42f, 0.3f), new Color(0.62f, 0.2f, 0.18f), new Color(0.85f, 0.85f, 0.82f), new Color(0.2f, 0.3f, 0.5f) };
            var spots = new List<PeopleShowcase.Spot>();
            var eye = Shots.Plaza + new Vector3(0f, 1.45f, back ? 3.2f : -3.2f);
            for (int i = 0; i < tops.Length; i++)
            {
                var look = HumanLook.Random(70001UL + (ulong)i * 7919UL);
                look.Top = tops[i]; look.TopColour = cols[i]; look.TopPattern = ClothPattern.Solid; look.TopPrint = 0;
                look.Jacket = false; look.Hat = HatKind.None; look.Glasses = GlassesKind.None; look.Bag = 0; look.Chain = 0;
                look.Frame = i % 2; look.Height = 1f;
                if (tops[i] == TopKind.Dress) look.Frame = 1;
                if (look.Frame == 1) look.Beard = BeardStyle.None;
                look.Bottom = BottomKind.Trousers; look.BottomColour = new Color(0.12f, 0.13f, 0.16f); look.BottomPattern = ClothPattern.Solid;
                var pos = Shots.Plaza + new Vector3((i - 2.5f) * 0.62f, 0f, 0f);
                spots.Add(new PeopleShowcase.Spot { Look = look, Position = pos, Yaw = back ? 0f : 180f, Motion = HumanMotion.Stand });
            }
            PeopleShowcase.Group(root, spots, 30, 1f / 30f, G);
            return (eye, Shots.Plaza + new Vector3(0f, 1.2f, 0f), 44f);
        }

        /// <summary>The hair fixes: female crop (front, three-quarter), afro (male, female), long (female, male).
        /// view 0: eye level from the front; 1: from above and behind (partings, strays over the crown).</summary>
        static (Vector3, Vector3, float) HairFix(Transform root, int view)
        {
            var styles = new[] { (HairStyle.Crop, 1), (HairStyle.Crop, 1), (HairStyle.Afro, 0), (HairStyle.Afro, 1), (HairStyle.Long, 1), (HairStyle.Long, 0) };
            var spots = new List<PeopleShowcase.Spot>();
            var eye = view == 0 ? Shots.Plaza + new Vector3(0f, 1.72f, -1.9f) : Shots.Plaza + new Vector3(0f, 2.75f, 1.1f);
            for (int i = 0; i < styles.Length; i++)
            {
                var look = HumanLook.Random(812001UL + (ulong)i * 7919UL);
                look.Hair = styles[i].Item1; look.Frame = styles[i].Item2; look.Hat = HatKind.None; look.Glasses = GlassesKind.None; look.Beard = BeardStyle.None;
                look.Height = 1f; look.Age = 28f;
                look.HairColour = i % 2 == 0 ? new Color(0.36f, 0.22f, 0.12f) : new Color(0.1f, 0.07f, 0.05f);
                var pos = Shots.Plaza + new Vector3((i - 2.5f) * 0.42f, 0f, 0f);
                float yaw = view == 0 ? (i == 1 ? 140f : 180f) : 180f;
                spots.Add(new PeopleShowcase.Spot { Look = look, Position = pos, Yaw = yaw, Motion = HumanMotion.Stand, LookAt = view == 0 ? eye : (Vector3?)null });
            }
            PeopleShowcase.Group(root, spots, 30, 1f / 30f, G);
            return view == 0 ? (eye, Shots.Plaza + new Vector3(0f, 1.62f, 0f), 36f) : (eye, Shots.Plaza + new Vector3(0f, 1.6f, 0f), 42f);
        }

        // MARK: Phase 7 self-test

        static void PerfSelfTest()
        {
            var host = new GameObject("PerfLog test");
            try
            {
                var p = PerfLog.CreateForTest(host.transform);
                for (int i = 0; i < 700; i++) p.Record(14f + (i % 10), 1f / 60f);       // warm up (first refreshes build the builder)
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 600; i++) p.Record(15f + (i % 7) * 0.5f + (i % 97 == 0 ? 30f : 0f), 0f);
                long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
                p.Refresh();
                var path = p.Write();
                Debug.Log($"[NG Perf] perflog self-test: {alloc} bytes allocated over 600 recorded frames, avg {PerfLog.AverageMs:0.00} ms, p95 {PerfLog.P95Ms:0.00} ms, overlay \"{PerfLog.Overlay}\", report {(path != null && System.IO.File.Exists(path) ? "written to " + path : "NOT written")}");
            }
            catch (Exception e) { Debug.LogWarning("[NG Perf] perflog self-test failed: " + e.Message); }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
    }
}
