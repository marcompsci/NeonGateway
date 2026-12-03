using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 garage renders (added to Shots.All): a car before and after the garages (stock beside tuned and kitted),
    /// three custom builds side by side at dusk (underglow on), a repair shop's drive-in bay out in the state with a car
    /// in it, a tuning garage at night, and Port Aurora's drive-in canopy.
    /// </summary>
    public static class GarageShots
    {
        public static void Add(List<Shots.Shot> list)
        {
            list.Add(new Shots.Shot { Name = "garage_before_after", Hour = 15.6f, Build = (root, sky) => BeforeAfter(root) });
            list.Add(new Shots.Shot { Name = "garage_three_builds", Hour = 19.9f, Build = (root, sky) => ThreeBuilds(root) });
            list.Add(new Shots.Shot { Name = "garage_wheels_closeup", Hour = 16.2f, Build = (root, sky) => Wheels(root) });
            list.Add(State("garage_repair_bay", 16.8f, AnchorKind.RepairShop, "Marquee District Auto Repair", false));
            list.Add(State("garage_tune_night", 22.2f, AnchorKind.TuneShop, "Clover Street Tuning", true));
            list.Add(new Shots.Shot { Name = "garage_pa_canopy", Hour = 19.4f, Build = (root, sky) => Canopy(root) });
        }

        static VehicleView Car(Transform root, VehicleID id, CarLook look, int[] parts = null, double ride = 0.5)
        {
            var v = new VehicleView(Bootstrap.ModelFor(id), Color.red, root);
            var car = new OwnedVehicle(id);
            var b = new CarBuild { Look = look ?? new CarLook() };
            if (parts != null) for (int i = 0; i < parts.Length && i < b.Levels.Length; i++) b.Levels[i] = parts[i];
            if (ride != 0.5) { b.Levels[(int)PerfSlot.Suspension] = 3; b.Setup = new SetupSliders { DriftBias = 0, BrakeBias = 0.6, DiffLock = 0.3, Stiffness = 0.7, RideHeight = ride, SteerLock = 1 }; }
            CarKit.Apply(v, car, b);
            return v;
        }

        static (Vector3, Vector3, float) BeforeAfter(Transform root)
        {
            var stock = Car(root, VehicleID.Kestrel, new CarLook { Primary = 4 });
            stock.Pose(new Vector3(20f, 0f, 120.5f), 120f, 0, 0.2f, false, false, 0);
            var tuned = Car(root, VehicleID.Kestrel, new CarLook
            {
                Paint = PaintType.Metallic, Primary = 4, Secondary = 23, Tone = TwoTone.Roof, Wrap = Livery.TwinStripes, WrapColour = 19,
                Decal = Decal.Number, DecalNumber = 10, DecalColour = 19, FrontBumper = 2, SideSkirts = 2, Spoiler = 4, Hood = 3, Diffuser = 2,
                RimDesign = 6, RimSize = 4, RimOffset = 4, RimColour = 2, Calipers = 7, WindowTint = 2, LampTint = 1, Plate = "TUNED", ExhaustTip = 2,
            }, new[] { 2, 2, 2, 2, 2, 3, 3, 2, 2, 2, 1 }, 0.1);
            tuned.Pose(new Vector3(26.5f, 0f, 120.5f), 120f, 0, 0.2f, false, false, 0);
            return (new Vector3(23.2f, 2.1f, 112.6f), new Vector3(23.3f, 0.6f, 120.5f), 44f);
        }

        static (Vector3, Vector3, float) ThreeBuilds(Transform root)
        {
            var drift = Car(root, VehicleID.KaitenR, new CarLook
            {
                Paint = PaintType.ColourShift, Primary = 10, Secondary = 24, Wrap = Livery.EmberLick, WrapColour = 6, Decal = Decal.Wings, DecalColour = 2,
                FrontBumper = 3, SideSkirts = 1, Spoiler = 3, Diffuser = 1, RimDesign = 5, RimSize = 2, RimOffset = 4, RimColour = 5, Calipers = 25,
                WindowTint = 3, Underglow = 30, Plate = "SIDEWAYS", ExhaustTip = 3,
            }, null, 0.05);
            var grip = Car(root, VehicleID.Razor, new CarLook
            {
                Paint = PaintType.Matte, Primary = 20, Secondary = 7, Tone = TwoTone.Lower, Wrap = Livery.Checker, WrapColour = 2, Decal = Decal.Number, DecalNumber = 88, DecalColour = 7,
                FrontBumper = 2, SideSkirts = 2, Spoiler = 4, Hood = 3, Diffuser = 2, RimDesign = 7, RimSize = 4, RimColour = 2, Calipers = 22,
                LampTint = 1, Underglow = 22, Plate = "APEX", ExhaustTip = 4,
            }, null, 0.2);
            var muscle = Car(root, VehicleID.Bruiser, new CarLook
            {
                Paint = PaintType.Pearl, Primary = 9, Secondary = 2, Tone = TwoTone.Shoulder, Wrap = Livery.Pinstripe, WrapColour = 7, Decal = Decal.Crown, DecalColour = 7,
                Hood = 2, Spoiler = 1, RimDesign = 4, RimSize = 3, RimColour = 3, Calipers = 0, WindowTint = 2, Underglow = 10, Plate = "HUSTLE", ExhaustTip = 1,
            });
            drift.Pose(new Vector3(17f, 0f, 120.5f), 125f, 0, 0.5f, false, true, 0);
            grip.Pose(new Vector3(24f, 0f, 120.5f), 125f, 0, 0.2f, false, true, 0);
            muscle.Pose(new Vector3(31f, 0f, 120.5f), 125f, 0, 0.1f, false, true, 0);
            return (new Vector3(24f, 3.4f, 110.5f), new Vector3(24f, 0.6f, 120.5f), 52f);
        }

        static (Vector3, Vector3, float) Wheels(Transform root)
        {
            for (int i = 1; i < BodyCatalog.RimDesigns.Length; i++)
            {
                var v = Car(root, VehicleID.Vesper, new CarLook { Primary = 1, RimDesign = i, RimSize = i % 5, RimColour = i % RimColors.Hex.Length, Calipers = 6 + i, RimOffset = 2 });
                v.Pose(new Vector3(6f + i * 5.2f, 0f, 120.5f), 90f, 0, 0f, false, false, 0);
            }
            return (new Vector3(24f, 1.1f, 115.2f), new Vector3(24f, 0.45f, 120.5f), 62f);
        }

        static StateWorld last;

        static Shots.Shot State(string name, float hour, AnchorKind kind, string siteName, bool night)
        {
            return new Shots.Shot
            {
                Name = name, Hour = hour, FarClip = 6000f,
                Build = (root, sky) =>
                {
                    last?.Stop();
                    StateSite site = null;
                    foreach (var s in SolaraSites.All) if (s.Kind == kind && s.Name == siteName) site = s;
                    if (site == null) foreach (var s in SolaraSites.All) if (s.Kind == kind) { site = s; break; }
                    foreach (var n in new[] { "HillsNorth", "HillsWest", "Headland", "FarShore", "FarSkyline", "FarLights" })
                        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) t.gameObject.SetActive(false);
                    var world = new StateWorld(root);
                    last = world;
                    world.Far.BuildNow();
                    var bay = site.BaySimPosition;
                    var gate = site.SimPosition;
                    var bayW = Units.ToWorld(bay, StateWorld.GroundSim(bay));
                    world.BuildNow(bayW, 1, 2);
                    sky.FogScale = 2f;
                    if (night) StateGarageLights.ForShot(root, site);   // round 11 (World/State/StateGarageLights.cs)
                    // A kitted car parked in the bay, nose in.
                    var car = Car(root, kind == AnchorKind.TuneShop ? VehicleID.Brezza : VehicleID.Vesper, kind == AnchorKind.TuneShop
                        ? new CarLook { Paint = PaintType.Metallic, Primary = 7, Wrap = Livery.SideFlash, WrapColour = 1, Spoiler = 2, RimDesign = 3, Underglow = 5 }
                        : new CarLook { Primary = 0 });
                    var into = bay - gate;
                    double hd = System.Math.Atan2(into.Y, into.X);
                    car.Pose(Units.ToWorld(bay - into * 0.1), Units.Yaw(hd), 0, 0f, false, night, 0);
                    var gateW = Units.ToWorld(gate, StateWorld.GroundSim(gate));
                    var dir = (bayW - gateW).normalized;
                    var side = Vector3.Cross(Vector3.up, dir).normalized;
                    var eye = gateW - dir * 22f + side * 14f + Vector3.up * 6f;
                    Debug.Log($"[NG Garage] shot {name}: {site.Name} ({site.Region}), {world.Loaded} chunks");
                    return (eye, bayW + Vector3.up * 4f, 55f);
                }
            };
        }

        static (Vector3, Vector3, float) Canopy(Transform root)
        {
            var spots = new List<GarageSpot>();
            foreach (var kind in new[] { AnchorKind.RepairShop, AnchorKind.TuneShop, AnchorKind.BodyShop })
            {
                var a = StateAnchors.Get(kind, 0);
                spots.Add(new GarageSpot { Kind = kind, Index = 0, Name = a.Name, Region = a.Region, Bay = a.Position, Gate = a.Position });
            }
            var props = GarageSiteProps.Build(root, spots);
            var s = spots[0];
            var at = Units.ToWorld(s.Bay);
            at.y = WorldGround.Height(at);
            var canopy = props.childCount > 0 ? props.GetChild(0) : null;
            var fwd = canopy != null ? -canopy.forward : Vector3.forward;   // toward the road
            var car = Car(root, VehicleID.Vesper, new CarLook { Paint = PaintType.Pearl, Primary = 3, Underglow = 25 });
            car.Pose(new Vector3(at.x, 0f, at.z), canopy != null ? canopy.eulerAngles.y : 0f, 0, 0f, false, true, 0);
            var eye = at + fwd * 13f + Vector3.up * 3.2f + Vector3.Cross(Vector3.up, fwd) * 5f;
            return (eye, at + Vector3.up * 2.2f, 56f);
        }
    }
}
