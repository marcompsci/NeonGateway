using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 vehicle previews (added to Shots.All): the twelve invented exotics by day and at night, a Voltara close-up
    /// (butterfly door up, wing raised), the six bikes (one on its back wheel), a drift on nitro (flames, smoke), the
    /// five aircraft on the apron, flying above the clouds at golden hour, the overlook camera, and a tow hook-up
    /// (flatbed deck down, a car on the deck, the wheel-lift with a car up).
    /// </summary>
    public static class Round9VehicleShots
    {
        public static void Add(List<Shots.Shot> list)
        {
            list.Add(new Shots.Shot { Name = "supercar_lineup_day", Hour = 15.2f, Build = (root, sky) => Lineup(root, false) });
            list.Add(new Shots.Shot { Name = "supercar_lineup_night", Hour = 22.4f, Build = (root, sky) => Lineup(root, true) });
            list.Add(Seq("voltara_closeup", 16.4f, Voltara));
            list.Add(new Shots.Shot { Name = "superbike_lineup", Hour = 15.8f, Build = (root, sky) => Bikes(root) });
            list.Add(Seq("drift_nitro", 19.2f, Drift));
            list.Add(new Shots.Shot { Name = "aircraft_lineup", Hour = 16.0f, Build = (root, sky) => Aircraft(root) });
            list.Add(Seq("flight_above_clouds", 18.5f, AboveClouds));
            list.Add(Seq("flight_overlook", 17.9f, OverlookShot));
            list.Add(Seq("tow_hookup", 14.5f, TowHookup));
        }

        static Atmosphere skyNow;
        static float hourNow;

        static Shots.Shot Seq(string name, float hour, Func<Transform, (int, Func<int, (Vector3, Vector3, float)>)> build)
        {
            Func<int, (Vector3, Vector3, float)> frame = null;
            var shot = new Shots.Shot { Name = name, Hour = hour };
            shot.Build = (root, sky) =>
            {
                skyNow = sky; hourNow = hour;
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

        static Color PaintOf(VehicleID id)
        {
            var p = Round9Fleet.Paint(id);
            return new Color(((p.hex >> 16) & 0xFF) / 255f, ((p.hex >> 8) & 0xFF) / 255f, (p.hex & 0xFF) / 255f);
        }

        static VehicleView Car(Transform root, VehicleID id)
        {
            var v = new VehicleView(Round9Fleet.Model(id), PaintOf(id), root);
            var p = Round9Fleet.Paint(id);
            v.SetPaint(PaintOf(id), p.smooth, p.metal);
            return v;
        }

        static Camera TempCam(Transform root, Vector3 eye, Vector3 at, float fov)
        {
            var go = new GameObject("R9ShotCam");
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
            var c = go.AddComponent<Camera>();
            c.enabled = false;
            c.fieldOfView = fov;
            c.farClipPlane = 9000f;
            return c;
        }

        /// <summary>The twelve exotics in two rows along the avenue, noses right; at night with their lamps on.</summary>
        static (Vector3, Vector3, float) Lineup(Transform root, bool night)
        {
            // Round 11: an echelon (two rows, every car turned 35° toward the camera, evenly spaced) seen from high
            // enough to clear the corner's signal arms; at night two showroom floods light the rows.
            var ids = Round9Fleet.Cars;
            const float pitch = 4.0f, x0 = 14f;
            for (int i = 0; i < ids.Length; i++)
            {
                bool back = i >= 6;
                int k = back ? i - 6 : i;
                var v = Car(root, ids[i]);
                v.Pose(new Vector3(x0 + k * pitch + (back ? pitch * 0.5f : 0f), 0, back ? 125.2f : 118.6f), 125f, 0, 0.3f, false, night, 0);
                v.Exotic?.Snap(0f, i % 2 == 0 ? 1f : 0f, 0f);
            }
            float mid = x0 + pitch * 2.75f;
            if (night)
            {
                foreach (var (dx, dz) in new[] { (-6f, 112f), (6f, 112f), (0f, 131f) })
                {
                    var lg = new GameObject("ShowroomFlood");
                    lg.transform.SetParent(root, false);
                    lg.transform.position = new Vector3(mid + dx, 6f, dz);
                    var l = lg.AddComponent<Light>();
                    l.type = LightType.Point; l.range = 24f; l.intensity = 170f; l.color = new Color(1f, 0.94f, 0.86f); l.shadows = LightShadows.None;
                }
            }
            return (new Vector3(mid, 13.5f, 107.5f), new Vector3(mid, 0.2f, 122.2f), 50f);
        }

        static (int, Func<int, (Vector3, Vector3, float)>) Voltara(Transform root)
        {
            var ion = Car(root, VehicleID.VoltaraIon);
            var ionAt = new Vector3(30f, 0f, 120f);
            ion.Pose(ionAt, 70f, 0, 0.2f, false, true, 0);
            ion.SetDoor(0, 1f);
            ion.Exotic?.Snap(0f, 1f, 0f);
            var lumen = Car(root, VehicleID.VoltaraLumen);
            var lumenAt = new Vector3(39f, 0f, 120f);
            lumen.Pose(lumenAt, 110f, 0, 0f, false, true, 0);
            var frames = new (Vector3, Vector3, float)[]
            {
                (ionAt + new Vector3(4.2f, 1.3f, -3.6f), ionAt + new Vector3(0.6f, 0.6f, 0.4f), 40f),
                (ionAt + new Vector3(-4.6f, 1.1f, 2.4f), ionAt + new Vector3(0f, 0.6f, 0f), 40f),
                (lumenAt + new Vector3(4.5f, 1.2f, -3.5f), lumenAt + new Vector3(0f, 0.7f, 0.4f), 40f),
                (lumenAt + new Vector3(-5.2f, 1.6f, -1.5f), lumenAt + new Vector3(0f, 0.7f, 0f), 42f),
            };
            return (frames.Length, i => frames[i]);
        }

        /// <summary>The four superbikes, the dirt bike and the cruiser; the Kiba up on its back wheel.</summary>
        static (Vector3, Vector3, float) Bikes(Transform root)
        {
            var ids = Round9Fleet.Bikes;
            for (int i = 0; i < ids.Length; i++)
            {
                var v = Car(root, ids[i]);
                v.HasRider = false;
                if (ids[i] == VehicleID.Kiba) { v.HasRider = true; v.Wheelie = 32f; }
                v.Pose(new Vector3(18f + i * 1.75f, 0f, 120.5f), 128f, 0, 0f, false, false, 0);
            }
            // Round 11: closer and lower, a 3/4 front view down the row (the bikes were small in round 9).
            return (new Vector3(22.6f, 1.55f, 114.6f), new Vector3(22.4f, 0.62f, 120.5f), 46f);
        }

        /// <summary>A Tempesta sideways on nitro: flames out of the tail, tyre smoke, the wing up.</summary>
        static (int, Func<int, (Vector3, Vector3, float)>) Drift(Transform root)
        {
            var car = Car(root, VehicleID.Tempesta);
            var at = new Vector3(40f, 0f, 121f);
            float travel = 90f, slip = 38f;
            car.Pose(at, travel - slip, 0f, -0.8f, false, true, 0);
            car.Exotic?.Snap(0f, 1f, 0f);
            var smoke = new FxParticles(root, "DriftSmoke", 160, Mats.Fx("fx.smoke9", new Color(0.85f, 0.85f, 0.88f, 1f), Textures.SoftDot(), 5), -0.3f, 1.2f, false);
            var rng = new System.Random(4);
            var back = Quaternion.Euler(0f, travel, 0f) * Vector3.back;
            for (int k = 0; k < 70; k++)
            {
                float t = k / 70f;
                // A trail from the rear tyres back along the line the car came in on.
                var p = at + back * (2f + t * 16f) + new Vector3(((float)rng.NextDouble() - 0.5f) * 2.4f, 0.25f + t * 0.9f, ((float)rng.NextDouble() - 0.5f) * 1.5f);
                smoke.Emit(p, Vector3.up * 0.1f, 6f, 0.6f + t * 1.6f, 0.6f + t * 2.4f, new Color(0.85f, 0.85f, 0.88f, 0.32f * (1f - t * 0.7f)));
            }
            var flames = new NitroFx(root);
            var frames = new (Vector3, Vector3, float)[]
            {
                (at + new Vector3(8.5f, 2.2f, -6.5f), at + new Vector3(-1f, 0.6f, 0f), 44f),
                (at + new Vector3(-3.5f, 1.3f, -8.5f), at + new Vector3(-0.5f, 0.6f, 0f), 46f),
            };
            return (frames.Length, i =>
            {
                var cam = TempCam(root, frames[i].Item1, frames[i].Item2, frames[i].Item3);
                smoke.Tick(1f / 60f, cam);
                flames.Tick(cam, car, 1f, 1f / 60f);
                return frames[i];
            });
        }

        /// <summary>The five aircraft on the apron (a street-side stand-in until the airfield exists).</summary>
        static (Vector3, Vector3, float) Aircraft(Transform root)
        {
            float x = 10f;
            foreach (var id in Round9Fleet.Aircraft)
            {
                var v = new AircraftView(id, root);
                float span = id == VehicleID.Altair ? 16f : id == VehicleID.Aurelia ? 13f : id == VehicleID.Firefly ? 9f : 12f;
                v.Park(new Vector3(x + span / 2f, 0f, 121f), 180f, 0f);
                x += span + 2f;
            }
            return (new Vector3(36f, 9f, 92f), new Vector3(36f, 1.5f, 121f), 58f);
        }

        /// <summary>The air-show jet above a layer of cloud at golden hour, the coast far below.</summary>
        static (int, Func<int, (Vector3, Vector3, float)>) AboveClouds(Transform root)
        {
            var jet = new AircraftView(VehicleID.Starling, root);
            var f = new Flight(VehicleID.Starling, new V3(500, 0, 200), 0.3, 0);
            f.Airborne(new V3(500, 760, 200), 110);
            f.Roll = 0.35;
            jet.Pose(f, 1f, 0f);
            var layers = new SkyLayers(root);
            var at = jet.Position;
            var fwd = jet.Root.transform.forward;
            var frames = new (Vector3, Vector3, float)[]
            {
                (at - fwd * 16f + Vector3.up * 4f + jet.Root.transform.right * 6f, at + fwd * 10f, 55f),
                (at + fwd * 14f + Vector3.up * 2f - jet.Root.transform.right * 12f, at, 50f),
                (at - fwd * 60f + Vector3.up * 30f, at + fwd * 200f - Vector3.up * 120f, 60f),
            };
            return (frames.Length, i =>
            {
                var cam = TempCam(root, frames[i].Item1, frames[i].Item2, frames[i].Item3);
                foreach (var c in Camera.allCameras) c.farClipPlane = 9000f;
                layers.Tick(cam, skyNow, true, hourNow, 1f / 60f);
                return frames[i];
            });
        }

        /// <summary>The overlook camera: sweeping high round a helicopter with Port Aurora and the coast below.</summary>
        static (int, Func<int, (Vector3, Vector3, float)>) OverlookShot(Transform root)
        {
            var heli = new AircraftView(VehicleID.Aurelia, root);
            var f = new Flight(VehicleID.Aurelia, new V3(600, 0, 320), 0.8, 0);
            f.Airborne(new V3(600, 250, 320), 20);
            heli.Pose(f, 1f, 0f);
            var layers = new SkyLayers(root);
            var at = heli.Position;
            var frames = new (Vector3, Vector3, float)[4];
            for (int i = 0; i < frames.Length; i++)
            {
                float a = (35f + i * 80f) * Mathf.Deg2Rad;
                frames[i] = (at + new Vector3(Mathf.Sin(a) * 300f, 120f, Mathf.Cos(a) * 300f), at - Vector3.up * 60f, 50f);
            }
            return (frames.Length, i =>
            {
                var cam = TempCam(root, frames[i].Item1, frames[i].Item2, frames[i].Item3);
                foreach (var c in Camera.allCameras) c.farClipPlane = 9000f;
                layers.Tick(cam, skyNow, true, hourNow, 1f / 60f);
                return frames[i];
            });
        }

        /// <summary>Towing: the flatbed's deck down with a car on the ramp, the car up on the deck, the wheel-lift with a car up.</summary>
        static (int, Func<int, (Vector3, Vector3, float)>) TowHookup(Transform root)
        {
            var flat = new VehicleView("deckhand", PaintOf(VehicleID.FlatbedTow), root);
            var flatAt = new Vector3(24f, 0f, 120.5f);
            flat.Pose(flatAt, 90f, 0, 0, false, false, 0);
            flat.Exotic?.Snap(1f, 0f, 0f);
            // Round 11: halfway up the lowered deck (its tail on the road 5.6 m behind the truck, 14° up).
            var onRamp = new VehicleView("kestrel", new Color(0.55f, 0.04f, 0.08f), root);
            onRamp.Pose(flatAt + new Vector3(-3.5f, 0.72f, 0f), 90f, 0, 0, false, false, 0);
            onRamp.Root.transform.rotation = Quaternion.Euler(-14f, 90f, 0f);

            var flat2 = new VehicleView("deckhand", PaintOf(VehicleID.FlatbedTow), root);
            var flat2At = new Vector3(48f, 0f, 120.5f);
            flat2.Pose(flat2At, 90f, 0, 0, false, false, 0);
            var carried = Car(root, VehicleID.Brezza);
            carried.Pose(flat2At + new Vector3(-1.5f, 1.25f, 0f), 90f, 0, 0, false, false, 0);   // round 11: on the deck top, behind the headboard

            var lift = new VehicleView("hookline", new Color(0.1f, 0.12f, 0.16f), root);
            var liftAt = new Vector3(72f, 0f, 120.5f);
            lift.Pose(liftAt, 90f, 0, 0, false, false, 0);
            var lifted = new VehicleView("meridian", new Color(0.12f, 0.16f, 0.24f), root);
            lifted.Pose(liftAt + new Vector3(-7.4f, 0.25f, 0f), -90f, 0, 0, false, false, 0);
            lifted.Root.transform.rotation = Quaternion.Euler(6f, -90f, 0f);
            var frames = new (Vector3, Vector3, float)[]
            {
                (flatAt + new Vector3(-10f, 2.4f, -6.5f), flatAt + new Vector3(-3.2f, 0.9f, 0f), 42f),
                (flat2At + new Vector3(-5f, 3.0f, -7.2f), flat2At + new Vector3(-1f, 1.5f, 0f), 42f),
                (liftAt + new Vector3(-10.5f, 2.4f, -5.8f), liftAt + new Vector3(-4.5f, 0.9f, 0f), 42f),
            };
            return (frames.Length, i => frames[i]);
        }
    }
}
