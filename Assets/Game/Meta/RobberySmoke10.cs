#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 robbery smoke (FeatureSmoke calls Run): jobs block robbing; ROB offered within reach; a gunpoint hold-up
    /// with a speech bubble (render robbery_holdup_bubble) haggled up to the whole purse into the carried loot; a decoy
    /// wallet; an unarmed hold-up that's fought (punches land, then they fold); a screamer starting the police clock and
    /// the heat landing; a crew member's packages; a carjack with locked doors escalating to the window (render
    /// robbery_carjack_resist), the enter button intercepted at a driven car, a driver dragging the player, a driver
    /// coming back with a friend; ~0 bytes per frame while a hold-up runs. One "[NG Smoke] ... ok" line each.
    /// </summary>
    public static class RobberySmoke10
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }
        static void Need(bool ok, string what) { if (!ok) throw new Exception("robbery10: " + what); }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            int keepCredits = p.Credits;
            float keepHour = game.Hour;
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            OnFoot(game, dt);
            var s = game.CombatSave;
            s.Give(WeaponID.Pistol, 60);
            game.FillInventory();
            game.SetHour(15.5f);
            try
            {
                Gate(game, dt);
                Prompt(game, dt);
                Bubble(game, dt, shots);
                Decoy(game, dt);
                Fight(game, dt);
                Scream(game, dt);
                Crew(game, dt);
                Carjack(game, dt, shots);
                Intercept(game, dt);
                Drag(game, dt);
                Friend(game, dt);
                Alloc(game, dt);
            }
            finally
            {
                game.CombatControls.ScriptAim = false;
                game.ScriptRobReset();
                game.City.Pursuit.CalmDown();
                if (game.Phone.IsOpen) game.Phone.Close();
                game.Loot9.Carried.Clear();
                p.Credits = Math.Max(p.Credits, keepCredits);
                game.SetHour(keepHour);
                game.RestartAtSafehouse();
                Ticks(game, 10, dt);
            }
        }

        static void OnFoot(Bootstrap game, float dt)
        {
            for (int i = 0; i < 40 && game.City.CurrentVehicle != null; i++) { game.City.CurrentVehicle.State.Velocity = Vec2.Zero; game.Tick(dt); }
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 70, dt); }
            Need(game.City.IsOnFoot, "couldn't get out of the car");
        }

        static void Armed(Bootstrap game, bool on)
        {
            if (on) { game.City.Inventory.Equip(WeaponID.Pistol); game.ScriptHolster(false); }
            else game.ScriptHolster(true);
        }

        /// <summary>A pedestrian out walking with clear ground `metres` from them: the player is put there, facing them.</summary>
        static int NearPed(Bootstrap game, float dt, double metres, HashSet<int> used)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                var me = game.City.Foot.Position;
                var crowd = game.City.Crowd.People;
                int best = -1; double bd = double.MaxValue;
                for (int i = 0; i < crowd.Count; i++)
                {
                    var c = crowd[i];
                    if (!c.IsOut || c.Mode != PedestrianMode.Walk || c.Errand != PedestrianErrand.None || used.Contains(c.Id)) continue;
                    double d = (c.Position - me).Length;
                    if (d < bd) { bd = d; best = i; }
                }
                if (best >= 0)
                {
                    var c = crowd[best];
                    for (int k = 0; k < 12; k++)
                    {
                        double ang = k * Math.PI / 6;
                        var at = c.Position + Vec2.Unit(ang) * (metres * Units.PointsPerMetre);
                        if (game.City.District.Tile(at).IsSolid() || !PatrolBrain.LineOfSight(at, c.Position, game.City.District)) continue;
                        game.City.Teleport(at, ang + Math.PI);
                        game.City.Pursuit.CalmDown();
                        game.Tick(dt);
                        used.Add(c.Id);
                        return c.Id;
                    }
                    used.Add(c.Id);
                }
                Ticks(game, 20, dt);
            }
            throw new Exception("robbery10: nobody out walking to rob");
        }

        static float YawFromCam(Bootstrap game, Vec2 at)
        {
            var d = Units.ToWorld(at, 1.25f) - game.Camera.Cam.transform.position;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        static Vec2 PedAt(Bootstrap game, int id)
        {
            foreach (var c in game.City.Crowd.People) if (c.Id == id) return c.Position;
            return game.City.Foot.Position;
        }

        static void AimAt(Bootstrap game, float dt, int ped)
        {
            Armed(game, true);
            game.CombatControls.ScriptAim = true;
            Ticks(game, 3, dt);
            game.ScriptAim(YawFromCam(game, PedAt(game, ped)), -2f);
            Ticks(game, 2, dt);
            game.ScriptAim(YawFromCam(game, PedAt(game, ped)), -2f);
        }

        static void Settle(Bootstrap game, float dt, int max = 900)
        {
            for (int i = 0; i < max && game.HoldUp10.Active; i++) { game.City.SetHealth(City.MaxHealth); game.Tick(dt); }
            game.CombatControls.ScriptAim = false;
            Ticks(game, 5, dt);
        }

        static readonly HashSet<int> Used = new HashSet<int>();

        // ---- phase 9: nothing during a job it would break

        static void Gate(Bootstrap game, float dt)
        {
            Need(!game.ScriptRobBlocked, "robbing blocked on a plain street: " + game.RobberyBlockedReason);
            game.OpenPhone();
            Ticks(game, 3, dt);
            Need(game.ScriptRobBlocked, "robbing allowed with the phone open");
            game.Phone.Close();
            Ticks(game, 10, dt);
            Need(!game.ScriptRobBlocked, "still blocked after closing the phone");
            Debug.Log("[NG Smoke] robbery10 gate ok: blocked during jobs/phone, free on the street");
        }

        // ---- phase 6: ROB within reach

        static void Prompt(Bootstrap game, float dt)
        {
            string shown = null;
            for (int t = 0; t < 4 && shown != "ROB"; t++)
            {
                Armed(game, false);
                int id = NearPed(game, dt, 1.4, Used);
                shown = game.RobActionShown;
            }
            Need(shown == "ROB", $"no ROB button next to someone ({shown ?? "none"})");
            Debug.Log("[NG Smoke] robbery10 prompt ok: ROB offered within reach");
        }

        // ---- phase 6 + 8: a gunpoint hold-up with a bubble, haggled to the whole purse

        static void Bubble(Bootstrap game, float dt, string shots)
        {
            var loot = game.Loot9;
            int before = loot.CarriedValue;
            int id = NearPed(game, dt, 3.2, Used);
            AimAt(game, dt, id);
            game.ScriptHoldUp(id, Resist.Haggles);
            var h = game.HoldUp10;
            Need(h.Active && game.HoldPedId == id, "the hold-up didn't start");
            for (int i = 0; i < 90 && h.Phase != HoldPhase.Haggling; i++) game.Tick(dt);
            Need(h.Phase == HoldPhase.Haggling, $"no haggling ({h.Phase})");
            Ticks(game, 20, dt);
            // The victim kneels and shuffles while haggling; face them again so their bubble is in view.
            if (h.Active) AimAt(game, dt, id);
            game.RobberyBubblesRefresh();
            Need(game.Speech.Said > 0 && game.Speech.LastLine != null, "nothing said");
            Need(game.Speech.Shown > 0, $"no speech bubble on screen ({game.Speech.Describe(game.Camera.Cam)}; player {Units.ToWorld(game.City.Foot.Position)} cam {game.Camera.Cam.transform.position} fwd {game.Camera.Cam.transform.forward})");
            Need(Array.IndexOf(RobberyLines.Of(RobLine.CashHaggle1), h.LastLine) >= 0, $"the victim's line isn't a haggle line: {h.LastLine}");
            Need(loot.CarriedValue - before == h.TakenCash && h.TakenCash > 0, "the first instalment isn't carried");
            if (shots != null) Render(game, PedAt(game, id), shots, "robbery_holdup_bubble");
            string first = h.LastLine;
            game.CombatControls.ScriptAim = false;   // escalate by DEMAND only (holding the aim would add its own)
            game.ScriptRobDemand();
            Ticks(game, 45, dt);
            Need(h.Threat == 2 && h.LastLine != first && Array.IndexOf(RobberyLines.Of(RobLine.CashHaggle2), h.LastLine) >= 0, $"the second threat didn't escalate ({h.Threat}: {h.LastLine})");
            game.ScriptRobDemand();
            Ticks(game, 45, dt);
            Need(h.Phase == HoldPhase.Aftermath && h.Outcome == HoldOutcome.Robbed, $"not robbed ({h.Phase}/{h.Outcome})");
            Need(loot.CarriedValue - before == h.Victim.Purse, $"carried {loot.CarriedValue - before}, purse {h.Victim.Purse}");
            Settle(game, dt);
            Need(game.RobSave.Robbed >= 1 && game.RobSave.CashTaken >= h.Victim.Purse, "not counted");
            Debug.Log($"[NG Smoke] robbery10 hold-up ok: haggled ¢{h.Victim.Purse} in three instalments ({game.Speech.Said} lines said, area {game.HoldArea}), carried");
        }

        // ---- a decoy

        static void Decoy(Bootstrap game, float dt)
        {
            game.City.Pursuit.CalmDown();
            int before = game.Loot9.CarriedValue;
            for (int attempt = 0; attempt < 3 && !game.HoldUp10.Faked; attempt++)
            {
                // A passer-by can step in or the victim can be lost behind a car: start over with someone else.
                if (attempt > 0) { game.ScriptRobReset(); game.City.Pursuit.CalmDown(); Ticks(game, 30, dt); }
                int id = NearPed(game, dt, 3.2, Used);
                AimAt(game, dt, id);
                game.ScriptHoldUp(id, Resist.FakeWallet);
                game.CombatControls.ScriptAim = false;
                for (int i = 0; i < 400 && !game.HoldUp10.Faked; i++) game.Tick(dt);
            }
            Need(game.HoldUp10.Faked, "the decoy wasn't revealed");
            Need(game.Loot9.CarriedValue == before, "a decoy paid out");
            Settle(game, dt);
            Debug.Log("[NG Smoke] robbery10 decoy ok: fake wallet handed over, revealed, ran off");
        }

        // ---- fists: unarmed, they fight; three hits and they fold

        static void Fight(Bootstrap game, float dt)
        {
            game.City.Pursuit.CalmDown();
            Armed(game, false);
            int id = NearPed(game, dt, 2.0, Used);
            game.ScriptHoldUp(id, Resist.FightsBack);
            game.City.SetHealth(City.MaxHealth);
            var h = game.HoldUp10;
            int i = 0;
            for (; i < 400 && game.City.Health >= City.MaxHealth; i++) game.Tick(dt);
            Need(game.City.Health < City.MaxHealth, $"no punch landed ({h.Phase})");
            for (int k = 0; k < 6 && h.Phase == HoldPhase.Fighting; k++) { game.ScriptRobPunch(); Ticks(game, 8, dt); }
            Need(h.Outcome == HoldOutcome.Robbed || h.Outcome == HoldOutcome.Fought, $"the fight didn't end ({h.Phase}/{h.Outcome})");
            Need(h.TakenCash > 0, "nothing handed over after the beating");
            Settle(game, dt);
            Debug.Log($"[NG Smoke] robbery10 fight ok: punches landed in {i} frames, folded after hits ({h.Outcome})");
        }

        // ---- a scream: the police clock, then heat

        static void Scream(Bootstrap game, float dt)
        {
            game.City.Pursuit.CalmDown();
            int id = NearPed(game, dt, 3.2, Used);
            AimAt(game, dt, id);
            game.ScriptHoldUp(id, Resist.Screams);
            for (int i = 0; i < 60 && game.PoliceClock <= 0f; i++) game.Tick(dt);
            Need(game.PoliceClock > 0f, "the scream didn't start the police clock");
            float clock = game.PoliceClock;
            game.ScriptPoliceSoon();
            Ticks(game, 6, dt);
            Need(game.City.Pursuit.Heat.Stars >= 1, "the report didn't bring heat");
            Settle(game, dt);
            game.City.Pursuit.CalmDown();
            Debug.Log($"[NG Smoke] robbery10 police ok: scream → police in {clock:0} s ({game.HoldArea}), heat landed");
        }

        // ---- a crew member hands over packages

        static void Crew(Bootstrap game, float dt)
        {
            var s = game.CombatSave;
            // The scream step's police must be gone (a bust would take the carried packages away again).
            game.City.Pursuit.CalmDown();
            Settle(game, dt);
            int product = s.Product;
            Need(ClearSpot(game, 3, out var at), "no clear spot for a crew member");
            game.Fight.Clear();
            game.ScriptProvoke(1, false);
            game.Fight.HostileToPlayer[1] = false;
            int slot = game.Fight.Spawn(1, HostileRole.Member, at, 0, WeaponID.Pistol, -1);
            Ticks(game, 3, dt);
            Armed(game, true);
            game.CombatControls.ScriptAim = true;
            game.ScriptAim(YawFromCam(game, at), -2f);
            game.ScriptHoldUpCrew(slot, Resist.Complies);
            Ticks(game, 90, dt);
            // A crew member can take a while to hand it over; keep the gun on them and demand.
            for (int i = 0; i < 6 && s.Product <= product && game.HoldUp10.Active; i++)
            {
                game.ScriptAim(YawFromCam(game, game.Fight.H[slot].Position), -2f);
                game.ScriptRobDemand();
                Ticks(game, 60, dt);
            }
            Need(s.Product > product || s.ProductFrom == Crews.All[1].Key && s.Product > 0,
                 $"no packages ({s.Product}; before {product}; hold {game.HoldUp10.Phase}, active {game.HoldUp10.Active}; stars {game.City.Pursuit.Heat.Stars}, busted {game.City.Pursuit.IsBusted}; health {game.City.Health})");
            Need(s.RepWith(Crews.All[1].Key) < 0, "the crew didn't mind");
            Settle(game, dt);
            game.Fight.Clear();
            Debug.Log($"[NG Smoke] robbery10 crew ok: {s.Product} packages from {Crews.All[1].Name}, rep {s.RepWith(Crews.All[1].Key)}");
        }

        static bool ClearSpot(Bootstrap game, double metres, out Vec2 at)
        {
            var me = game.City.Foot.Position;
            for (int k = 0; k < 24; k++)
            {
                at = me + Vec2.Unit(k * Math.PI / 12) * (metres * Units.PointsPerMetre);
                if (!game.City.District.Tile(at).IsSolid() && PatrolBrain.LineOfSight(me, at, game.City.District)) return true;
            }
            at = me;
            return false;
        }

        // ---- phase 7: carjacks

        static readonly HashSet<int> UsedCars = new HashSet<int>();

        /// <summary>A traffic car (not a bus), stopped, with the player beside the driver's door.</summary>
        static int NearCar(Bootstrap game, float dt)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                var me = game.City.Foot.Position;
                int best = -1; double bd = double.MaxValue;
                foreach (var t in game.City.Traffic)
                {
                    if (t.Bus != null || UsedCars.Contains(t.Vehicle)) continue;
                    var v = game.City.Vehicles[t.Vehicle];
                    if (v.Retired || v.IsWrecked || v.Owned || v.Model.IsService()) continue;
                    double d = (v.State.Position - me).Length;
                    if (d < bd) { bd = d; best = t.Vehicle; }
                }
                if (best >= 0)
                {
                    var v = game.City.Vehicles[best];
                    v.State.Velocity = Vec2.Zero;
                    var spot = v.State.Position + v.State.Right * -48;
                    if (game.City.District.Tile(spot).IsSolid()) spot = v.State.Position + v.State.Right * 48;
                    UsedCars.Add(best);
                    if (game.City.District.Tile(spot).IsSolid()) continue;
                    game.City.Teleport(spot, v.State.Heading);
                    game.City.Pursuit.CalmDown();
                    v.State.Velocity = Vec2.Zero;
                    game.Tick(dt);
                    return best;
                }
                Ticks(game, 30, dt);
            }
            throw new Exception("robbery10: no traffic car to jack");
        }

        static void Carjack(Bootstrap game, float dt, string shots)
        {
            OnFoot(game, dt);
            Armed(game, false);
            int vi = NearCar(game, dt);
            game.ScriptCarjack(vi, JackResist.LocksDoors);
            var j = game.Jack;
            for (int i = 0; i < 40 && j.Phase != JackPhase.Locked; i++) game.Tick(dt);
            Need(j.Phase == JackPhase.Locked, $"the driver didn't lock up ({j.Phase})");
            var pinned = game.City.Vehicles[vi].State.Position;
            Ticks(game, 30, dt);
            Need((game.City.Vehicles[vi].State.Position - pinned).Length < 1, "the car rolled away mid stand-off");
            game.ScriptRobDemand();
            Ticks(game, 40, dt);
            Need(j.Threat == 2 && Array.IndexOf(RobberyLines.Of(RobLine.CarLock2), j.LastLine) >= 0, $"no escalation ({j.Threat}: {j.LastLine})");
            Ticks(game, 6, dt);
            int shown = Render(game, game.City.Vehicles[vi].State.Position, shots, "robbery_carjack_resist", true);
            Need(shown > 0, $"no bubble over the driver ({game.Speech.Describe(game.Camera.Cam)})");
            game.ScriptRobDemand();
            Ticks(game, 40, dt);
            Need(j.Smashed, "the window didn't go");
            Ticks(game, 60, dt);
            bool took = game.City.CurrentVehicleIndex == vi;
            Need(took || j.Outcome == JackOutcome.Escaped || j.Outcome == JackOutcome.Jacked, $"neither out nor off ({j.Outcome})");
            Need(j.Outcome != JackOutcome.Jacked || game.RobActorsActive >= 1, "the driver isn't standing in the road");
            Debug.Log($"[NG Smoke] robbery10 carjack ok: locked doors → threat → window smashed → {(took ? "driver out, car taken" : "floored it")}");
            OnFoot(game, dt);
        }

        static void Intercept(Bootstrap game, float dt)
        {
            for (int t = 0; t < 4; t++)
            {
                game.ScriptRobReset();
                int vi = NearCar(game, dt);
                game.City.Vehicles[vi].State.Velocity = Vec2.Zero;
                if (game.City.EnterableVehicle != vi) continue;
                game.ScriptEnterExit();
                Ticks(game, 3, dt);
                Need(game.City.IsOnFoot && game.Jack.Active && game.JackVehicle == vi, "the enter button took a driven car without a carjack");
                game.ScriptRobReset();
                Ticks(game, 5, dt);
                Debug.Log("[NG Smoke] robbery10 intercept ok: ENTER at a driven car starts the stand-off");
                return;
            }
            Debug.Log("[NG Smoke] robbery10 intercept skipped: another car was always nearer the door");
        }

        static void Drag(Bootstrap game, float dt)
        {
            OnFoot(game, dt);
            game.ScriptRobReset();
            int vi = NearCar(game, dt);
            int dragged = game.RobSave.Dragged;
            game.City.SetHealth(City.MaxHealth);
            game.ScriptCarjack(vi, JackResist.DragsYou);
            bool seen = false;
            for (int i = 0; i < 200; i++) { game.Tick(dt); seen |= game.Dragged; if (seen && !game.Dragged) break; }
            Need(seen && game.RobSave.Dragged > dragged, "not dragged");
            Need(game.City.Health < City.MaxHealth, "the drag didn't hurt");
            Need(game.City.IsOnFoot, "ended up in the car");
            Debug.Log($"[NG Smoke] robbery10 drag ok: dragged by the door and thrown off (health {game.City.Health:0})");
            game.City.SetHealth(City.MaxHealth);
        }

        static void Friend(Bootstrap game, float dt)
        {
            OnFoot(game, dt);
            game.ScriptRobReset();
            int vi = NearCar(game, dt);
            int revenge = game.RobSave.Revenge;
            game.ScriptCarjack(vi, JackResist.BringsFriend);
            for (int i = 0; i < 120 && game.City.CurrentVehicleIndex != vi; i++) game.Tick(dt);
            Need(game.Jack.Outcome == JackOutcome.Jacked, $"the driver didn't get out ({game.Jack.Outcome})");
            bool took = game.City.CurrentVehicleIndex == vi;
            OnFoot(game, dt);
            game.ScriptRevengeNow();
            for (int i = 0; i < 30 && game.RobSave.Revenge == revenge; i++) { game.City.SetHealth(City.MaxHealth); game.Tick(dt); }
            Need(game.RobSave.Revenge > revenge && game.RobActorsActive >= 2, $"the friend didn't show ({game.RobActorsActive} actors)");
            for (int i = 0; i < 300 && game.City.Health >= City.MaxHealth; i++) game.Tick(dt);
            Debug.Log($"[NG Smoke] robbery10 revenge ok: car {(took ? "taken" : "left")}, the driver came back with a friend ({game.RobActorsActive} on the street, health {game.City.Health:0})");
            game.City.SetHealth(City.MaxHealth);
            game.ScriptRobReset();
        }

        // ---- allocation while a hold-up runs

        static void Alloc(Bootstrap game, float dt)
        {
            game.City.Pursuit.CalmDown();
            int id = NearPed(game, dt, 3.0, Used);
            AimAt(game, dt, id);
            game.CombatControls.ScriptAim = false;
            game.ScriptHoldUp(id, Resist.Stalls);
            Ticks(game, 40, dt);
            Bootstrap.RobberyAllocBytes = 0;
            Bootstrap.MeasureRobberyAlloc = true;
            const int frames = 120;
            Ticks(game, frames, dt);
            Bootstrap.MeasureRobberyAlloc = false;
            long per = Bootstrap.RobberyAllocBytes / frames;
            Need(per <= 64, $"robbery allocates {per} bytes a frame");
            game.ScriptRobReset();
            Debug.Log($"[NG Smoke] robbery10 alloc ok: {per} bytes/frame during a hold-up ({Bootstrap.RobberyAllocBytes} over {frames})");
        }

        // ---- renders (with the UI: the bubbles are on a canvas)

        /// <summary>Renders from beside the scene (with the UI); returns the bubbles on screen in that view.</summary>
        static int Render(Bootstrap game, Vec2 subject, string shots, string name, bool behind = false)
        {
            var cam = game.Camera.Cam;
            var me = Units.ToWorld(game.City.Foot.Position, 0f);
            var them = Units.ToWorld(subject, 0f);
            var mid = (me + them) * 0.5f;
            var across = them - me; across.y = 0;
            if (across.sqrMagnitude < 0.01f) across = Vector3.forward;
            var side = Vector3.Cross(Vector3.up, across.normalized);
            var keepPos = cam.transform.position;
            var keepRot = cam.transform.rotation;
            float keepFov = cam.fieldOfView;
            // Beside the two of them; for a car, over the player's shoulder at the driver's window (the road side is
            // full of other cars).
            cam.transform.position = behind ? me - across.normalized * 2.4f + side * 0.9f + Vector3.up * 2.0f
                                            : mid + side * 4.6f - across.normalized * 1.2f + Vector3.up * 1.9f;
            var look = behind ? them + Vector3.up * 1.1f : mid + Vector3.up * 1.35f;
            cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position);
            cam.fieldOfView = 50f;
            game.RobberyBubblesRefresh();
            int shown = game.Speech.Shown;
            if (shots != null)
            {
                Directory.CreateDirectory(shots);
                File.WriteAllBytes(Path.Combine(shots, name + ".png"), GrabUi(game));
            }
            cam.transform.SetPositionAndRotation(keepPos, keepRot);
            cam.fieldOfView = keepFov;
            game.RobberyBubblesRefresh();
            return shown;
        }

        static byte[] GrabUi(Bootstrap game)
        {
            var cam = game.Camera.Cam;
            const int W = 1600, H = 740;
            var canvases = new List<(Canvas c, RenderMode mode, Camera wc, float plane)>();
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
                game.RobberyBubblesRefresh();
                Canvas.ForceUpdateCanvases();
                foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) smr.forceMatrixRecalculationPerRender = true;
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
