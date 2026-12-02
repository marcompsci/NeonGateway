#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 visual gaps (phases 9-16) in the Editor smoke test (FeatureSmoke calls Run once): a penalty scored into the
    /// net with the keeper diving, the Gullway rider getting in and out, a friend seated in the front passenger seat and
    /// getting out with you, the rented boat's engine voice, and the Tacoluna livery on the taco van. One
    /// "[NG Smoke] ... ok" line each; anything wrong throws.
    /// </summary>
    public static class VisualSmoke8
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("visual8: " + what); }

        static void Shot(Bootstrap game, string shots, string name)
        {
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, name), Shots.Grab(game.Camera.Cam));
        }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            p.Credits += 50_000;
            Soccer(game, dt, shots);
            Rider(game, dt, shots);
            Friend(game, dt, shots);
            BoatVoice(game, dt, shots);
            Livery(game, dt, shots);
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
        }

        // 9. A penalty into the top corner: the ball flies, the keeper dives, the net takes it and ripples.
        static void Soccer(Bootstrap game, float dt, string shots)
        {
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 5, dt);
            game.City.Teleport(StreetSoccer.PenaltySpot, 0);
            for (int i = 0; i < 40 && game.HPrompt != Bootstrap.HustlePrompt.Pitch; i++) game.Tick(dt);
            Need(game.HPrompt == Bootstrap.HustlePrompt.Pitch, $"no pitch prompt ({game.HPrompt})");
            game.UseHustlePrompt();
            Ticks(game, 3, dt);
            Need(game.HustleUi.IsOpen && game.SoccerActive && game.Soccer.Keeper != null, "the 3D pitch didn't open");
            var net = CityBuilder.Last?.GoalNetA;
            Need(net != null, "no goal net");
            int ripples = net.Ripples, hits = game.Soccer.NetHits;
            game.CurrentShootout.Aim(-0.85, 0.85);
            var kick = game.Kick(0.7);
            Need(kick == KickResult.Goal, $"the top-corner penalty wasn't a goal ({kick})");
            // The keeper's guess comes from the sim; if he stayed put, a second, scripted goal has him dive the wrong way.
            if (game.CurrentShootout.LastDive == 0) game.Soccer.Shoot(KickResult.Goal, -0.85, 0.85, 0.7, 1);
            float maxOffset = 0f, maxBulge = 0f, maxBallY = 0f;
            for (int i = 0; i < 150; i++)
            {
                game.Tick(dt);
                maxOffset = Mathf.Max(maxOffset, Mathf.Abs(game.Soccer.KeeperOffset));
                maxBulge = Mathf.Max(maxBulge, net.Bulge);
                maxBallY = Mathf.Max(maxBallY, game.Soccer.BallPosition.y);
                if (i == 50) Shot(game, shots, "play_soccer_shot.png");
            }
            Need(game.Soccer.NetHits > hits && net.Ripples > ripples && maxBulge > 0.02f, $"the ball didn't hit the net (hits {game.Soccer.NetHits}, bulge {maxBulge:0.000})");
            Need(maxOffset > 0.5f, $"the keeper didn't dive ({maxOffset:0.00} m off his line)");
            Need(maxBallY > 0.8f, $"the ball never left the ground (top {maxBallY:0.00} m)");
            var cam = game.Camera.Cam.transform.position;
            Need(Vector3.Distance(cam, game.Soccer.Spot) < 8f && Vector3.Dot(game.Camera.Cam.transform.forward, game.Soccer.GoalCentre - cam) > 0f, $"the camera isn't behind the shooter (cam {cam}, spot {game.Soccer.Spot}, dist {Vector3.Distance(cam, game.Soccer.Spot):0.0}, facing {Vector3.Dot(game.Camera.Cam.transform.forward, game.Soccer.GoalCentre - cam):0.0})");
            Debug.Log($"[NG Smoke] soccer 3D ok: GOAL, ball up to {maxBallY:0.0} m, net bulge {maxBulge:0.00} m, keeper {maxOffset:0.0} m off his line ({game.Soccer.Dives} dives)");
            game.HustleUi.Close();
            Ticks(game, 3, dt);
            Need(!game.SoccerActive && !game.Frozen, "the 3D pitch didn't close");
        }

        // 10. A Gullway rider waits, walks to the rear door, rides in the back, and gets out at the drop-off.
        static void Rider(Bootstrap game, float dt, string shots)
        {
            var p = game.Session.Progress;
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 10, dt);
            p.ReputationXP = Math.Max(p.ReputationXP, 200_000);
            game.SetHour(12f);
            game.Session.SelectCar(0);
            game.ScriptDriveOwnCar();
            Ticks(game, 5, dt);
            game.City.Pursuit.CalmDown();
            var line = game.GoOnline();
            Need(game.Ride.Online, "couldn't go online: " + line);
            for (int i = 0; i < 60 * 30 && game.Ride.Now != RideShift.Stage.Offered; i++) game.Tick(dt);
            Need(game.Ride.Now == RideShift.Stage.Offered, $"no ride request ({game.Ride.Paused})");
            var req = game.Ride.Request;
            Need(game.AcceptRide(), "accept failed");
            int boarded = game.RidersBoarded, alighted = game.RidersAlighted;
            // Stop by the pickup and wait for them to get in.
            bool sawWaiting = false, sawDoor = false;
            for (int i = 0; i < 60 * 12 && game.RidersBoarded == boarded; i++)
            {
                game.ScriptPlaceCar(req.Pickup);
                game.Tick(dt);
                sawWaiting |= game.RiderView != null;
                var cv = game.ViewOf(game.City.CurrentVehicleIndex ?? -1);
                if (cv != null && (cv.GetDoor(3) > 0.5f || cv.GetDoor(1) > 0.5f)) { if (!sawDoor) Shot(game, shots, "play_rider_door.png"); sawDoor = true; }
            }
            Need(sawWaiting, "no rider waiting at the pickup");
            Need(game.RidersBoarded == boarded + 1 && game.RiderSeated, $"the rider didn't get in (stage {game.RiderStageName}, ride {game.Ride.Now})");
            Need(sawDoor, "the rider's door never opened");
            var car = game.ViewOf(game.City.CurrentVehicleIndex ?? -1);
            int seat = car.HasRearSeat ? 2 : 1;
            float off = Vector3.Distance(game.RiderView.Root.transform.position, car.SeatWorldOf(2));
            Need(off < 0.6f, $"the rider isn't in the back seat ({off:0.00} m off)");
            // Drive to the drop-off; they get out and walk away.
            for (int i = 0; i < 60 * 6 && game.Ride.Now == RideShift.Stage.Riding; i++) { game.ScriptPlaceCar(req.Drop); game.Tick(dt); }
            for (int i = 0; i < 60 * 10 && game.RidersAlighted == alighted; i++) { game.ScriptPlaceCar(req.Drop); game.Tick(dt); }
            Need(game.RidersAlighted == alighted + 1, $"the rider didn't get out (stage {game.RiderStageName}, ride {game.Ride.Now})");
            Shot(game, shots, "play_rider_out.png");
            Ticks(game, 60 * 7, dt);
            Need(game.RiderView == null, "the rider didn't walk off");
            game.GoOffline();
            Debug.Log($"[NG Smoke] rider ok: waited at {req.PickupName}, got in at the {(seat == 2 ? "rear" : "front passenger")} door of the {car.ModelName}, rode, got out at {req.DropName} and walked off");
        }

        // 11. A friend comes along: in the front passenger seat beside you, talking, and out again with you.
        static void Friend(Bootstrap game, float dt, string shots)
        {
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            game.ScriptClearEvent();
            Ticks(game, 10, dt);
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 90, dt); }
            game.SetHour(15f);
            game.EndHangoutNow();
            var reply = game.Phone.ScriptInvite(FriendID.Juno, HangoutKind.Hoops);
            game.Phone.Close();
            Need(game.ActiveHangout != null && game.FriendView != null, "invite not accepted: " + reply);
            for (int i = 0; i < 60 * 30 && game.ActiveHangout.Now == Hangout.Stage.Coming; i++) game.Tick(dt);
            Need(game.ActiveHangout.Now == Hangout.Stage.Together, "the friend never arrived");
            int boardings = game.FriendBoardings;
            int car = game.ScriptDriveOwnCar();
            for (int i = 0; i < 60 * 8 && !game.FriendSeated; i++) game.Tick(dt);
            Need(game.FriendSeated, "the friend didn't get in");
            Need(game.FriendBoardings == boardings + 1, "the friend didn't walk round and get in (no boarding)");
            var view = game.ViewOf(car);
            var at = game.FriendView.Root.transform.position;
            Need(Vector3.Distance(at, view.SeatWorldOf(1)) < 0.4f, $"the friend isn't in the passenger seat ({Vector3.Distance(at, view.SeatWorldOf(1)):0.00} m off)");
            float side = Vector3.Dot(at - view.Root.transform.position, view.Root.transform.right);
            Need(Mathf.Sign(side) == view.DoorSideOf(1) && Mathf.Sign(side) != view.DoorSide, "the friend is on the driver's side");
            bool looked = false;
            for (int i = 0; i < 60 * 8; i++) { game.Tick(dt); looked |= game.FriendView.Attention != null; }
            Need(looked, "the friend never turned to look");
            Shot(game, shots, "play_friend_passenger.png");
            for (int i = 0; i < 240 && game.City.CurrentVehicle != null; i++) { if (i % 30 == 0) game.ScriptEnterExit(); game.Tick(dt); }
            Need(game.City.IsOnFoot && !game.FriendSeated, "the player and friend didn't get out");
            Ticks(game, 60 * 4, dt);
            Need(game.FriendView != null && game.FriendView.Root.activeSelf && Vector3.Distance(game.FriendView.DrawnPosition, game.PlayerView.DrawnPosition) < 5f, "the friend didn't get out with the player");
            game.EndHangoutNow();
            Debug.Log($"[NG Smoke] friend passenger ok: Juno got in at the passenger door of the {view.ModelName}, sat beside you looking round and talking, and got out with you");
        }

        // 12. The rented jet ski: hands on the bars, the engine voice pitched up, spray at speed.
        static void BoatVoice(Bootstrap game, float dt, string shots)
        {
            var p = game.Session.Progress;
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 90, dt); }
            game.City.Teleport(Marina.RentalDock.Land, Math.PI / 2);
            Ticks(game, 5, dt);
            var why = game.RentBoat(VehicleID.JetSki);
            Need(why == null, "rental refused: " + why);
            game.ScriptStick = new Vector2(0.4f, 1f);
            int spray = 0;
            for (int i = 0; i < 200; i++) { game.Tick(dt); spray = Math.Max(spray, game.BoatView.SprayAlive); }
            game.ScriptStick = Vector2.zero;
            var slot = game.Audio.Spatial.Boat;
            Need(slot != null && slot.Voice.Active && slot.Voice.Gain > 0f, "no boat engine voice");
            Need(slot.Voice.Pitch > 1.3f, $"the jet ski voice isn't pitched up ({slot.Voice.Pitch:0.00})");
            var buf = new float[1024];
            for (int k = 0; k < 2; k++) { for (int i = 0; i < buf.Length; i++) buf[i] = 1f; slot.Voice.Render(buf, 2); }
            Need(slot.Voice.LastPeak > 0.005f, "the boat voice renders silence");
            Need(spray > 4, $"no spray at speed ({spray})");
            game.BoatView.Grips(out var gl, out var gr);
            var hand = game.PlayerView.Root.GetComponentsInChildren<Transform>();
            float best = 9f;
            foreach (var t in hand) if (t.name == "handR" || t.name == "handL") best = Mathf.Min(best, Mathf.Min(Vector3.Distance(t.position, gl), Vector3.Distance(t.position, gr)));
            Need(best < 0.25f, $"the rider's hands aren't on the bars ({best:0.00} m)");
            Shot(game, shots, "play_jetski_hands.png");
            Debug.Log($"[NG Smoke] boat voice ok: jet ski engine pitch x{slot.Voice.Pitch:0.00}, peak {slot.Voice.LastPeak:0.000}, {spray} spray drops, hands {best:0.00} m from the grips");
            game.Boat.State = new VehicleState(game.Boat.State.Position, game.Boat.State.Heading);
            game.ScriptReturnBoat();
            Ticks(game, 5, dt);
            Need(!game.Audio.Spatial.Boat.Voice.Active, "the boat voice kept playing ashore");
        }

        // 13. The taco van wears the Tacoluna livery; the hatch opens into an awning while selling.
        static void Livery(Bootstrap game, float dt, string shots)
        {
            var p = game.Session.Progress;
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
            if (Properties.Owned(PropertyID.TacoTruck, p) == null) Properties.Buy(PropertyID.TacoTruck, p, game.Session.Now);
            game.IssueTruck();
            int truck = FoodTruck.TruckSlot(p);
            Need(truck >= 0, "no van");
            game.Restock(20);
            game.Session.SelectCar(truck);
            int index = game.ScriptDriveOwnCar();
            Ticks(game, 5, dt);
            var view = game.ViewOf(index);
            Need(view != null && view.Taco != null && view.Taco.Livery != null, "the van has no Tacoluna kit");
            bool onVan = false;
            foreach (var r in view.Taco.Root.GetComponentsInChildren<MeshRenderer>())
                foreach (var m in r.sharedMaterials) onVan |= m == view.Taco.Livery;
            Need(onVan && view.Taco.Livery.GetTexture("_BaseMap") != null, "the livery material isn't on the van");
            game.SetHour(12f);
            var spot = FoodTruck.Spots[1];
            game.ScriptPlaceCar(spot.At);
            for (int i = 0; i < 40 && game.HPrompt != Bootstrap.HustlePrompt.Truck; i++) { game.ScriptPlaceCar(spot.At); game.Tick(dt); }
            game.UseHustlePrompt();
            for (int i = 0; i < 120; i++) { game.ScriptPlaceCar(spot.At); game.Tick(dt); }
            Need(game.Truck.Open && view.Taco.HatchOpen > 0.95f, $"the hatch didn't open (open {game.Truck.Open}, hatch {view.Taco.HatchOpen:0.00})");
            Shot(game, shots, "play_taco_livery.png");
            game.CloseTruck();
            for (int i = 0; i < 120; i++) { game.ScriptPlaceCar(spot.At); game.Tick(dt); }
            Need(view.Taco.HatchOpen < 0.05f, "the hatch didn't shut");
            game.Session.SelectCar(0);
            Debug.Log($"[NG Smoke] livery ok: {TacoTruckKit.Name} on the {view.ModelName}, hatch open while selling and shut after");
        }
    }
}
#endif
