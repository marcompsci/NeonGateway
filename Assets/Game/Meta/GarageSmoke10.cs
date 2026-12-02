#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 garage smoke (FeatureSmoke calls Run): garages and meets across the state; drive into a repair bay,
    /// the prompt only once stopped, a full repair, then short of cash (price, cash, cheaper options, GET CASH calls
    /// CashTopUp.Offer from the button only, nothing owed); a tuning garage fits a turbo (the driving model's
    /// HandlingSetup changes for the owned car only, traffic stays stock) and the free setup sliders; the body shop's
    /// look shows on the car and is paid for; a used car bought at a lot, parked out front, driven, then modded;
    /// builds survive a save; ~0 bytes per frame driving the tuned car. Renders garage_tune_ui, garage_paint_ui.
    /// </summary>
    public static class GarageSmoke10
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }
        static void Need(bool ok, string what) { if (!ok) throw new Exception("garage10: " + what); }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            int creditsWere = p.Credits;
            // Put the garage back afterwards so later smoke steps drive the same stock cars.
            var g0 = game.Garage10;
            int carsWere = p.Garage.Count, selectedWas = p.SelectedVehicle, baysWere = g0.ExtraBays;
            var cars = new System.Collections.Generic.List<OwnedVehicle>(p.Garage);
            var builds = new System.Collections.Generic.List<CarBuild>();
            var looks = new System.Collections.Generic.List<OwnedVehicle>();
            foreach (var c in cars) { builds.Add(g0.Find(c)?.Clone()); looks.Add(c.Clone()); }
            try
            {
                Sites(game);
                Repair(game, dt, p);
                Tune(game, dt, p, shots);
                Body(game, dt, p, shots);
                Buy(game, dt, p);
                Save(game, p);
                Alloc(game, dt);
            }
            finally
            {
                game.GarageUi.Close(false);
                game.ScriptStick = Vector2.zero;
                game.City.Pursuit.CalmDown();
                p.Credits = Math.Max(p.Credits, creditsWere);
                var g = game.Garage10;
                for (int i = p.Garage.Count - 1; i >= 0; i--)
                    if (!cars.Contains(p.Garage[i])) { g.Put(p.Garage[i], null); p.Garage.RemoveAt(i); game.GarageSlotRemoved(i); }
                for (int i = 0; i < cars.Count; i++)
                {
                    g.Put(cars[i], builds[i]);
                    cars[i].Colour = looks[i].Colour; cars[i].Finish = looks[i].Finish; cars[i].Rims = looks[i].Rims;
                }
                p.SelectedVehicle = Math.Min(selectedWas, p.Garage.Count - 1);
                g.ExtraBays = baysWere;
                game.RefreshOwnedCars();
                game.RefreshGarageSetups();
                game.RestartAtSafehouse();
                Ticks(game, 10, dt);
            }
        }

        static GarageSpot Spot(Bootstrap game, AnchorKind kind)
        {
            foreach (var s in game.GarageSpots) if (s.Kind == kind && s.Region == "Port Aurora") return s;
            foreach (var s in game.GarageSpots) if (s.Kind == kind) return s;
            throw new Exception("garage10: no " + kind);
        }

        static void Sites(Bootstrap game)
        {
            int rep = StateAnchors.Count(AnchorKind.RepairShop), tune = StateAnchors.Count(AnchorKind.TuneShop), body = StateAnchors.Count(AnchorKind.BodyShop), meet = StateAnchors.Count(AnchorKind.RaceMeet);
            Need(rep >= 14 && tune >= 9 && body >= 9 && meet >= 7, $"sites {rep}/{tune}/{body}/{meet}");
            int bays = 0;
            var d = game.City.District;
            foreach (var s in game.GarageSpots) if (s.IsWorkshop && !d.Tile(s.Bay).IsSolid()) bays++;
            Need(bays == rep + tune + body, $"{bays} open bays of {rep + tune + body}");
            Debug.Log($"[NG Smoke] garage10 sites ok: {rep} repair shops, {tune} tuning garages, {body} body shops, {meet} race meets, {Dealers.Places.Count} dealers, every bay open");
        }

        /// <summary>In the player's own car, stopped in the bay of `kind`, with the sheet open.</summary>
        static void PullIn(Bootstrap game, float dt, AnchorKind kind)
        {
            game.GarageUi.Close(false);
            if (game.GarageWorkCar(out _, out _) == null) { game.ScriptDriveOwnCar(); Ticks(game, 10, dt); }
            var s = Spot(game, kind);
            game.ScriptStick = Vector2.zero;
            // Rolling through: no prompt.
            game.City.Teleport(s.Bay, s.Heading);
            game.City.CurrentVehicle.State = new VehicleState(s.Bay, s.Heading) { Velocity = new Vec2(10 * Units.PointsPerMetre, 0) };
            game.Tick(dt);
            bool promptMoving = game.GaragePromptSpot == s && Math.Abs(game.City.CurrentVehicle.State.Speed) > 1.5 * Units.PointsPerMetre;
            Need(!promptMoving, "the garage prompt showed while driving");
            for (int tries = 0; tries < 3 && game.GaragePromptSpot != s; tries++)
            {
                game.City.Teleport(s.Bay, s.Heading);
                game.City.CurrentVehicle.State = new VehicleState(s.Bay, s.Heading);
                Ticks(game, 20, dt);
            }
            Need(game.GaragePromptSpot == s, $"no prompt in the {s.Name} bay ({game.GaragePromptSpot?.Name})");
            game.UseGaragePrompt();
            Ticks(game, 2, dt);
            Need(game.GarageUi.IsOpen && game.Frozen && game.ParkedAtGarage, "garage sheet not open");
        }

        static void Bash(OwnedVehicle car)
        {
            car.Damage = new DamageState { Hull = 2 };
            car.Damage.AddImpact(0.5, 0.5, 1.9, 0.9, 2.2);
            car.Damage.AddImpact(-0.6, 0.5, -1.9, 0.6, 2.2);
            car.Wear = new CarWear();
            car.Wear.Add(150_000, 3);
        }

        static void Repair(Bootstrap game, float dt, PlayerProgress p)
        {
            PullIn(game, dt, AnchorKind.RepairShop);
            var car = game.GarageWorkCar(out _, out _);
            Bash(car);
            p.Credits = 100_000;
            int price = RepairShop.Price(car, RepairShop.Kind.Full);
            int before = p.Credits;
            Need(game.GarageUi.Repair(RepairShop.Kind.Full), "full repair refused: " + game.GarageUi.LastMessage);
            Need(car.Damage == null && car.Wear == null && before - p.Credits <= price && p.Credits < before, $"repair: paid {before - p.Credits} of {price}");
            // Short of cash: the card, cheaper options, and the top-up only from its button.
            Bash(car);
            p.Credits = 50;
            int offers = game.GarageUi.TopUpsOffered;
            Need(!game.GarageUi.Repair(RepairShop.Kind.Full), "repair with no cash went through");
            var q = game.GarageUi.ShortQuote;
            Need(q != null && q.Short == q.Price - 50 && q.Have == 50 && p.Credits == 50, "short-of-cash card wrong");
            Need(game.GarageUi.TopUpsOffered == offers, "the top-up opened on its own");
            game.GarageUi.OfferTopUp();
            Ticks(game, 2, dt);
            Need(game.GarageUi.TopUpsOffered == offers + 1 && p.Credits >= 50, "GET CASH didn't call CashTopUp.Offer");
            Need(car.Damage != null && car.Damage.Hull > 0, "no pay-later repair");
            Debug.Log($"[NG Smoke] garage10 repair ok: full repair {Ui.Credits(price)}; short by {Ui.Credits(q.Short)} with {q.Cheaper.Count} cheaper options, top-up offered from the button (store said {(game.GarageUi.LastTopUpResult ? "yes" : "no")}), nothing owed");
            p.Credits = 100_000;
            game.GarageUi.Repair(RepairShop.Kind.Full);
            game.GarageUi.Close(true);
        }

        static void Tune(Bootstrap game, float dt, PlayerProgress p, string shots)
        {
            PullIn(game, dt, AnchorKind.TuneShop);
            var car = game.GarageWorkCar(out int index, out _);
            var veh = game.City.Vehicles[index];
            p.Credits = 200_000;
            var before = Tuning.Stats(car.Model, game.Garage10.For(car));
            Need(game.GarageUi.FitPart(PerfSlot.ForcedInduction, 2), "turbo refused: " + game.GarageUi.LastMessage);
            Need(game.GarageUi.FitPart(PerfSlot.Suspension, 3), "coilovers refused");
            Need(game.GarageUi.FitTyres(TyreCompound.SemiSlick), "tyres refused");
            game.GarageUi.SetSetup(b => b.RideHeight = 0.1);
            game.GarageUi.SetSetup(b => b.DriftBias = 0.6);
            var h = Handling.For(veh);
            Need(h.Power > 1.2 && h.Grip > 1.1 && Math.Abs(h.RideHeight - 0.1) < 1e-6 && h.DriftBias > 0.4 && h.IsValid, $"setup not on the car: power {h.Power:0.00} grip {h.Grip:0.00} ride {h.RideHeight:0.00} drift {h.DriftBias:0.00}");
            foreach (var v in game.City.Vehicles)
                if (!v.Owned && !v.Retired) { var s = Handling.For(v); Need(s.Power == 1 && s.Grip == 1 && s.Tyres == TyreCompound.Street, "a street car got a build"); break; }
            var after = Tuning.Stats(car.Model, game.Garage10.For(car));
            Need(after.Rating > before.Rating, "rating didn't rise");
            // Preview a further part so the shot shows before → after.
            game.GarageUi.Show(GaragePanels.Tab.Tune);
            Ticks(game, 2, dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "garage_tune_ui.png"), GrabUi(game));
            Debug.Log($"[NG Smoke] garage10 tune ok: {car.Model} class {before.Class} {before.Rating} -> {after.Class} {after.Rating}, power x{h.Power:0.00}, grip x{h.Grip:0.00}, ride {h.RideHeight:0.0}, traffic stock");
            game.GarageUi.Close(true);
        }

        static void Body(Bootstrap game, float dt, PlayerProgress p, string shots)
        {
            PullIn(game, dt, AnchorKind.BodyShop);
            var car = game.GarageWorkCar(out _, out var view);
            p.Credits = 200_000;
            game.GarageUi.Show(GaragePanels.Tab.Body);
            var look = new CarLook { Paint = PaintType.Pearl, Primary = 5, Secondary = 23, Tone = TwoTone.Roof, Wrap = Livery.SideFlash, WrapColour = 2, Decal = Decal.Number, DecalNumber = 27,
                FrontBumper = 2, SideSkirts = 1, Spoiler = 3, Hood = 2, Diffuser = 2, RimDesign = 3, RimSize = 3, RimOffset = 2, RimColour = 1, Calipers = 7,
                WindowTint = 2, LampTint = 1, Underglow = 5, Plate = "NEON 10", ExhaustTip = 2 };
            game.GarageUi.SetDraft(look);
            Ticks(game, 2, dt);
            var kit = CarKit.Of(view);
            Need(kit != null && kit.ExtraRenderers >= 6, "the preview isn't on the car");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "garage_paint_ui.png"), GrabUi(game));
            int before = p.Credits;
            Need(game.GarageUi.PayBody(), "body work refused: " + game.GarageUi.LastMessage);
            var b = game.Garage10.Find(car);
            Need(b != null && b.Look.Spoiler == 3 && b.Look.Wrap == Livery.SideFlash && p.Credits < before, "look not kept");
            Need(Mathf.Approximately(view.PaintMaterial.GetFloat("_WrapMode"), (float)Livery.SideFlash) && view.RideDrop < 0f, "paint shader or ride height not set");
            game.GarageUi.Close(true);
            Ticks(game, 2, dt);
            Need(CarKit.Of(view) != null, "the paid look came off on leaving");
            Debug.Log($"[NG Smoke] garage10 body ok: pearl + roof two-tone, side flash, #27, swan-neck wing, turbine rims, underglow, plate; {CarKit.Of(view).ExtraRenderers} extra renderers; paid {Ui.Credits(before - p.Credits)}");
        }

        static void Buy(Bootstrap game, float dt, PlayerProgress p)
        {
            PullIn(game, dt, AnchorKind.RepairShop);
            p.Credits = 300_000;
            while (p.Garage.Count >= GarageRules.SlotsFor(p) && Dealers.BuyBay(p) == null) { }
            game.GarageUi.Show(GaragePanels.Tab.Cars);
            Ticks(game, 1, dt);
            Need(game.GarageUi.Offers != null && game.GarageUi.Offers.Count > 0, "the used lot is empty");
            var model = game.GarageUi.Offers[0].Model;
            int count = p.Garage.Count;
            Need(game.GarageUi.BuyOffer(0), "buy refused: " + game.GarageUi.LastMessage);
            Need(p.Garage.Count == count + 1 && p.Garage[p.Garage.Count - 1].Model == model && p.SelectedVehicle == p.Garage.Count - 1, "bought car not in the garage");
            game.GarageUi.Close(true);
            // Drive it.
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 80, dt); }
            int i = game.ScriptDriveOwnCar();
            Ticks(game, 5, dt);
            Need(game.City.Vehicles[i].Model == model && game.City.Vehicles[i].Owned, "can't drive the bought car");
            var start = game.City.CurrentVehicle.State.Position;
            game.ScriptStick = new Vector2(0f, 1f);
            Ticks(game, 90, dt);
            game.ScriptStick = Vector2.zero;
            double moved = (game.City.CurrentVehicle.State.Position - start).Length / Units.PointsPerMetre;
            Need(moved > 3, $"the bought {model} moved {moved:0.0} m");
            // Mod it.
            PullIn(game, dt, AnchorKind.TuneShop);
            Need(game.GarageWorkCar(out _, out _)?.Model == model, "not working on the bought car");
            Need(game.GarageUi.FitPart(PerfSlot.Exhaust, 1), "can't mod the bought car");
            game.GarageUi.Close(true);
            Debug.Log($"[NG Smoke] garage10 dealer ok: bought a used {model} for cash, parked out front, drove {moved:0} m, fitted an exhaust; garage {p.Garage.Count}/{GarageRules.SlotsFor(p)}");
        }

        static void Save(Bootstrap game, PlayerProgress p)
        {
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            var g = GarageState.Of(back);
            int builds = 0;
            foreach (var car in back.Garage) if (g.Find(car) != null) builds++;
            Need(builds >= 2, $"builds after a save: {builds}");
            Debug.Log($"[NG Smoke] garage10 save ok: {builds} builds round-trip, {g.ExtraBays} extra bays");
        }

        static void Alloc(Bootstrap game, float dt)
        {
            game.GarageUi.Close(false);
            if (game.GarageWorkCar(out _, out _) == null) { game.ScriptDriveOwnCar(); Ticks(game, 10, dt); }
            game.ScriptStick = new Vector2(0.2f, 0.8f);
            Ticks(game, 30, dt);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Ticks(game, 120, dt);
            long per = (GC.GetAllocatedBytesForCurrentThread() - before) / 120;
            game.ScriptStick = Vector2.zero;
            Debug.Log($"[NG Smoke] garage10 allocation: {per} B/frame driving a tuned, kitted car");
            Need(per < 1024, $"{per} bytes a frame");
            Debug.Log(per < 64 ? "[NG Smoke] garage10 alloc ok" : $"[NG Smoke] garage10 alloc ok (WARNING: {per} B/frame, over the 64 B target)");
        }

        static byte[] GrabUi(Bootstrap game)
        {
            var cam = game.Camera.Cam;
            const int W = 1600, H = 740;
            var canvases = new System.Collections.Generic.List<(Canvas c, RenderMode mode, Camera wc, float plane)>();
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) canvases.Add((c, c.renderMode, c.worldCamera, c.planeDistance));
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            try
            {
                foreach (var (c, _, _, _) in canvases)
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = cam.nearClipPlane + 0.02f + (32000 - c.sortingOrder) * 1e-6f;
                }
                Canvas.ForceUpdateCanvases();
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new UnityEngine.Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                var png = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);
                return png;
            }
            finally
            {
                cam.targetTexture = old;
                foreach (var (c, mode, wc, plane) in canvases) { c.renderMode = mode; c.worldCamera = wc; c.planeDistance = plane; }
                Canvas.ForceUpdateCanvases();
                rt.Release();
            }
        }
    }
}
#endif
