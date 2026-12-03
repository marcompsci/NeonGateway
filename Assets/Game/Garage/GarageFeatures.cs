using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>A garage or dealer the player can pull into: a repair, tuning or body shop (state sites have a drive-in
    /// bay; Port Aurora's sit on their anchor), or an airfield / helipad selling aircraft.</summary>
    public sealed class GarageSpot
    {
        public AnchorKind Kind;
        public int Index;
        public string Name, Region;
        /// <summary>Where the car stops (the bay) and the lot's gate (sim points).</summary>
        public Vec2 Bay, Gate;
        public double Heading;
        public readonly List<DealerPlace> Dealers = new List<DealerPlace>();
        public string Label;
        public bool IsWorkshop => Kind == AnchorKind.RepairShop || Kind == AnchorKind.TuneShop || Kind == AnchorKind.BodyShop;
    }

    /// <summary>
    /// Round 10 garages (phases 10-15), wired into the street loop through the partial hooks in GameFeatures.cs:
    /// repair shops, tuning garages and body shops across Solara State plus the dealers that share their lots;
    /// the drive-in prompt (only when the car has stopped in the bay - never while driving), the garage sheet
    /// (Garage/GaragePanels.cs), the owned-car builds on the street (CarKit looks, HandlingSetup for the driving
    /// model through <see cref="Handling.For"/>; every other car drives stock), buying at the lots and the
    /// short-of-cash card (CashTopUp.Offer only from a button on it).
    /// </summary>
    public sealed partial class Bootstrap
    {
        public GaragePanels GarageUi { get; private set; }
        public GarageState Garage10 => GarageState.Of(Session.Progress);
        public readonly List<GarageSpot> GarageSpots = new List<GarageSpot>();
        public GarageSpot GaragePromptSpot { get; private set; }
        public GarageSpot GarageOpenSpot { get; private set; }
        /// <summary>True while the garage sheet is open (the car is parked in the bay): the store may offer a top-up then.</summary>
        public bool ParkedAtGarage => GarageUi != null && GarageUi.IsOpen;
        bool Garage10Frozen => GarageUi != null && GarageUi.IsOpen;

        readonly Dictionary<CityVehicle, HandlingSetup> setupOf = new Dictionary<CityVehicle, HandlingSetup>();
        readonly List<int> garageScratch = new List<int>(8);
        float garagePromptClock, garageSetupClock, garageKitClock;
        Transform garageProps;

        partial void InitGarage10()
        {
            GarageUi = new GaragePanels(menus, this);
            Handling.For = HandlingFor;
            BuildGarageSpots();
            foreach (var s in GarageSpots)
            {
                var kind = s.Kind == AnchorKind.BodyShop ? PlaceKind.Paint : s.Kind == AnchorKind.Airfield || s.Kind == AnchorKind.Helipad ? PlaceKind.Shop : PlaceKind.Garage;
                if (s.Kind == AnchorKind.Airfield || s.Kind == AnchorKind.Helipad) continue;   // the flight work already marks these
                MapPlaces.Register(kind, s.Name, s.Gate, Detail(s));
            }
            foreach (var a in StateAnchors.All(AnchorKind.RaceMeet)) MapPlaces.Register(PlaceKind.CarMeet, a.Name, a.Position, "Late-night meet: crews, cars, races.");
            garageProps = GarageSiteProps.Build(world, GarageSpots);
            ParkOwnedAircraft();
        }

        static string Detail(GarageSpot s)
        {
            string d = s.Kind == AnchorKind.RepairShop ? "Repair shop: dents, lamps, worn parts, a wash. Used cars on the forecourt."
                : s.Kind == AnchorKind.TuneShop ? "Tuning garage: engine, gearbox, suspension, brakes, tyres, diff, nitro, setup. Bikes for sale."
                : "Body & paint: paint, wraps, decals, kits, wheels, tint, underglow, plates.";
            foreach (var dl in s.Dealers) if (dl.Kind == DealerKind.Showroom) d += " Prestige showroom.";
            return d;
        }

        partial void CloseGarage10()
        {
            GarageUi?.Close(false);
            GarageUi?.ShowPrompt(null);
        }

        partial void ResetGarage10()
        {
            setupOf.Clear();
            GarageUi?.Close(false);
            ParkOwnedAircraft();
        }

        /// <summary>Garages, then the airfields and helipads (aircraft sales); bay points from the site lots.</summary>
        void BuildGarageSpots()
        {
            GarageSpots.Clear();
            var sites = SolaraSites.All;
            foreach (var kind in new[] { AnchorKind.RepairShop, AnchorKind.TuneShop, AnchorKind.BodyShop, AnchorKind.Airfield, AnchorKind.Helipad })
                foreach (var a in StateAnchors.All(kind))
                {
                    var s = new GarageSpot { Kind = kind, Index = a.Index, Name = a.Name, Region = a.Region, Gate = a.Position, Bay = a.Position, Heading = a.Heading };
                    foreach (var site in sites)
                        if (site.Kind == kind && site.Index == a.Index) { s.Bay = site.BaySimPosition; break; }
                    var list = new List<DealerPlace>();
                    Dealers.At(kind, a.Index, list);
                    s.Dealers.AddRange(list);
                    string what = kind == AnchorKind.RepairShop ? "REPAIR" : kind == AnchorKind.TuneShop ? "TUNE" : kind == AnchorKind.BodyShop ? "BODY & PAINT" : "AIRCRAFT SALES";
                    s.Label = Loc.F("{0}: {1}", Loc.T(what), a.Name.ToUpperInvariant());
                    GarageSpots.Add(s);
                }
        }

        /// <summary>The setup the driving model uses: owned cars get their build, everything else stock.</summary>
        HandlingSetup HandlingFor(CityVehicle v)
        {
            if (v == null || !v.Owned) return HandlingSetup.Stock;
            return setupOf.TryGetValue(v, out var h) ? h : HandlingSetup.Stock;
        }

        /// <summary>The owned cars on the street with their builds' setups (once a second and after every garage job).</summary>
        public void RefreshGarageSetups()
        {
            setupOf.Clear();
            if (City == null) return;
            var g = Garage10;
            var garage = Session.Progress.Garage;
            foreach (var kv in ownedSlot)
            {
                if (kv.Key < 0 || kv.Key >= City.Vehicles.Count || kv.Value < 0 || kv.Value >= garage.Count) continue;
                var b = g.Find(garage[kv.Value]);
                if (b != null) setupOf[City.Vehicles[kv.Key]] = Tuning.Setup(b);
            }
        }

        /// <summary>From ApplyLook / ApplyPaint: dresses an owned car's view with its build (slot -1 = not owned: strip).</summary>
        partial void GarageLook(VehicleView view, int slot)
        {
            if (view == null) return;
            var garage = Session.Progress.Garage;
            if (slot < 0 || slot >= garage.Count) { CarKit.Strip(view); return; }
            var car = garage[slot];
            var b = Garage10.Find(car);
            if (b == null && CarKit.Of(view) == null) return;   // a factory car keeps the classic paint path
            // The phone's classic respray and rim fitting still work: the build follows them.
            if (b != null && car.Colour >= 0 && car.Colour != b.Look.Primary && b.Look.Primary < PaintShop.Colours.Count)
            {
                b.Look.Primary = car.Colour;
                b.Look.Paint = car.Finish == PaintFinish.Matte ? PaintType.Matte : car.Finish == PaintFinish.Metallic ? PaintType.Metallic : PaintType.Gloss;
            }
            if (b != null && car.Rims is RimSetup r && (BodyCatalog.StyleOf(b.Look.RimDesign) != r.Style || b.Look.RimColour != r.Color))
            {
                b.Look.RimColour = r.Color;
                b.Look.RimDesign = r.Style == RimStyle.Mesh ? 2 : r.Style == RimStyle.Turbofan ? 3 : r.Style == RimStyle.DeepDish ? 5 : r.Style == RimStyle.Wire ? 4 : r.Style == RimStyle.FiveSplit ? 6 : 0;
            }
            CarKit.Apply(view, car, b);
        }

        partial void StreetTickGarage10(float dt)
        {
            if (State != Mode.Playing || City == null) return;
            garageSetupClock -= dt;
            if (garageSetupClock <= 0f) { garageSetupClock = 1f; RefreshGarageSetups(); }
            garageKitClock -= dt;
            if (garageKitClock <= 0f) { garageKitClock = 0.25f; CarKit.TickAll(); }
            garagePromptClock -= dt;
            if (garagePromptClock <= 0f) { garagePromptClock = 0.25f; GaragePromptScan(); }
        }

        partial void TickGarage10(float dt)
        {
            if (GarageUi == null) return;
            bool show = State == Mode.Playing && City != null && !Frozen && GaragePromptSpot != null;
            GarageUi.ShowPrompt(show ? GaragePromptSpot.Label : null);
            GarageUi.Tick(dt);
        }

        /// <summary>The car you're sitting in, if it's yours (the one the garages work on).</summary>
        public OwnedVehicle GarageWorkCar(out int index, out VehicleView view)
        {
            index = -1; view = null;
            if (City == null || !(City.CurrentVehicleIndex is int i) || !ownedSlot.TryGetValue(i, out int slot)) return null;
            var garage = Session.Progress.Garage;
            if (slot < 0 || slot >= garage.Count) return null;
            index = i;
            view = i < carViews.Count ? carViews[i] : null;
            return garage[slot];
        }

        public int GarageWorkSlot => City != null && City.CurrentVehicleIndex is int i && ownedSlot.TryGetValue(i, out int s) ? s : -1;

        /// <summary>Four times a second: the nearest garage bay (in a stopped car) or dealer (on foot) within reach.</summary>
        void GaragePromptScan()
        {
            GaragePromptSpot = null;
            if (Missions.Active || TestDriving || FinalsRunning) return;
            var car = City.CurrentVehicle;
            var at = City.PlayerPosition;
            double best = double.MaxValue;
            foreach (var s in GarageSpots)
            {
                bool air = s.Kind == AnchorKind.Airfield || s.Kind == AnchorKind.Helipad;
                double reach;
                Vec2 p;
                if (car != null)
                {
                    if (air) continue;
                    if (Math.Abs(car.State.Speed) > 1.5 * Units.PointsPerMetre) continue;   // stop in the bay first
                    reach = 9 * Units.PointsPerMetre; p = s.Bay;
                }
                else { reach = (air ? 30 : 14) * Units.PointsPerMetre; p = air ? s.Gate : s.Bay; }
                double d = (p - at).Length;
                if (d < reach && d < best) { best = d; GaragePromptSpot = s; }
            }
        }

        /// <summary>The prompt was tapped: open the garage sheet for that place.</summary>
        public void UseGaragePrompt()
        {
            var s = GaragePromptSpot;
            if (s == null || Frozen) return;
            OpenGarage(s);
        }

        public void OpenGarage(GarageSpot s)
        {
            GarageOpenSpot = s;
            Audio.MenuCue(Cue.UiClick);
            Haptics.Selection();
            GarageUi.Open(s);
        }

        /// <summary>After any garage job: save, refresh the car on the street (look and handling).</summary>
        public void GarageChanged()
        {
            Session.Save();
            RefreshOwnedCars();
            RefreshGarageSetups();
        }

        /// <summary>The sheet closed: put the live preview back to what was paid for.</summary>
        public void GarageClosed()
        {
            GarageOpenSpot = null;
            RefreshOwnedCars();
            RefreshGarageSetups();
            Session.Save();
        }

        /// <summary>A sold or traded car leaves the street, and the street's slot numbers follow the garage list.</summary>
        public void GarageSlotRemoved(int removed)
        {
            garageScratch.Clear();
            foreach (var kv in ownedSlot) garageScratch.Add(kv.Key);
            foreach (var idx in garageScratch)
            {
                int s = ownedSlot[idx];
                if (s == removed)
                {
                    if (idx != City.CurrentVehicleIndex && idx < City.Vehicles.Count && !City.Vehicles[idx].Retired) City.RetireVehicle(idx);
                    ownedSlot.Remove(idx);
                }
                else if (s > removed) ownedSlot[idx] = s - 1;
            }
        }

        /// <summary>A bought car is parked on the road by the dealer (the old one, if you're on foot, goes home).</summary>
        public int DeliverBoughtCar(int slot)
        {
            var p = Session.Progress;
            if (slot < 0 || slot >= p.Garage.Count) return -1;
            var at = City.PlayerPosition;
            Vec2 spot = at;
            double best = double.MaxValue;
            foreach (var t in City.District.RoadTilesNear(at, 400))
            {
                var c = City.District.Center(t);
                double d = (c - at).Length;
                if (d < 6 * Units.PointsPerMetre || d >= best) continue;
                best = d; spot = c;
            }
            if (City.IsOnFoot) RetireOwnedCars(-1);
            int i = City.ParkVehicle(p.Garage[slot].Model, spot, City.Player.Heading);
            ownedSlot[i] = slot;
            PrepareOwned(i);
            RefreshGarageSetups();
            return i;
        }

        /// <summary>Owned aircraft wait at their field (beside the ones for hire).</summary>
        void ParkOwnedAircraft()
        {
            if (Session?.Progress == null) return;
            Hangar.RemoveAll(h => h.Place != null && h.Place.StartsWith("Yours: "));
            foreach (var (id, home) in Garage10.Aircraft)
            {
                StateAnchor? a = null;
                foreach (var k in new[] { AnchorKind.Airfield, AnchorKind.Helipad })
                    foreach (var x in StateAnchors.All(k)) if (x.Id == home) a = x;
                if (!(a is StateAnchor anchor)) anchor = StateAnchors.Get(id.IsHelicopter() ? AnchorKind.Helipad : AnchorKind.Airfield);
                var fwd = new Vector3((float)Math.Cos(anchor.Heading), 0f, (float)Math.Sin(anchor.Heading));
                var side = new Vector3(fwd.z, 0f, -fwd.x);
                var at = Units.ToWorld(anchor.Position) - side * 22f - fwd * 12f;
                Hangar.Add(new ParkedAircraft { Id = id, At = at, Yaw = Units.Yaw(anchor.Heading), Helipad = id.IsHelicopter(), Place = "Yours: " + anchor.Name });
            }
        }

        public void GarageAircraftBought() => ParkOwnedAircraft();
    }
}
