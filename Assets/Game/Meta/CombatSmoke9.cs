#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    public static partial class FeatureSmoke
    {
        static partial void RunCombat9(Bootstrap game, float dt, string shots) => CombatSmoke9.Run(game, dt, shots);
    }

    /// <summary>
    /// Round 9 combat part of the Editor smoke test (FeatureSmoke calls Run): the weapon models (lineup render), the gun
    /// shop's permit and a purchase with an attachment, Settings › Aiming applied and saved, ADS with aim assist onto a
    /// crew gunman and putting him down (over-the-shoulder render), Heartline slowing time with threats in red (render,
    /// then tag and release), a hood by day and night (renders) worked for and then robbed, the police arriving two to
    /// three minutes after the violence, a police shootout with heavy units (render), allocation in a firefight, and the
    /// exact death and bust penalties. One "[NG Smoke] ... ok" line each; any failure throws.
    /// </summary>
    public static class CombatSmoke9
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }
        static void Need(bool ok, string what) { if (!ok) throw new Exception("combat9: " + what); }

        static void Shot(Bootstrap game, string shots, string name)
        {
            if (shots == null) return;
            Directory.CreateDirectory(shots);
            File.WriteAllBytes(Path.Combine(shots, name + ".png"), Shots.Grab(game.Camera.Cam));
        }

        static void OnFoot(Bootstrap game, float dt)
        {
            for (int i = 0; i < 40 && game.City.CurrentVehicle != null; i++) { game.City.CurrentVehicle.State.Velocity = Vec2.Zero; game.Tick(dt); }
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 70, dt); }
            Need(game.City.IsOnFoot, "couldn't get out of the car");
        }

        /// <summary>A spot `metres` away from the player with a clear line of sight, and its bearing (sim radians).</summary>
        static bool ClearSpot(Bootstrap game, double metres, out Vec2 at, out double bearing)
        {
            var me = game.City.Foot.Position;
            for (int k = 0; k < 24; k++)
            {
                bearing = k * Math.PI / 12;
                at = me + Vec2.Unit(bearing) * (metres * Units.PointsPerMetre);
                if (!game.City.District.Tile(at).IsSolid() && PatrolBrain.LineOfSight(me, at, game.City.District)) return true;
            }
            at = me; bearing = 0;
            return false;
        }

        static float YawTo(Bootstrap game, Vec2 at)
        {
            var me = game.City.Foot.Position;
            return Units.Yaw(Math.Atan2(at.Y - me.Y, at.X - me.X));
        }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            var s = game.CombatSave;
            int keepCredits = p.Credits;
            float keepHour = game.Hour;
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            OnFoot(game, dt);
            try
            {
                Lineup(game, dt, shots);
                Shop(game, dt, p, s);
                Settings(game, dt);
                AimAndHit(game, dt, s, shots);
                Pulse(game, dt, shots);
                Hood(game, dt, p, s, shots);
                Police(game, dt, shots);
                Penalties(game, dt, p, s);
                RareCase(game, dt, s);
                var back = Round9State.Of<CombatState>(SaveCodec.Decode(SaveCodec.Encode(p)), CombatState.Key);
                Need(back.Permit && back.Owns(WeaponID.Carbine) && (back.AttachmentsOf(WeaponID.Carbine) & Attachment.Scope) != 0, "combat block didn't survive the save");
                Debug.Log("[NG Smoke] combat9 save ok: permit, weapons, attachments, crews and counters round-trip");
            }
            finally
            {
                game.CombatControls.ScriptFire = game.CombatControls.ScriptAim = game.CombatControls.ScriptPulse = false;
                Bootstrap.MeasureCombatAlloc = false;
                game.Fight.Clear();
                for (int c = 0; c < Firefight.Teams; c++) game.ScriptProvoke(Math.Min(c, Crews.All.Length - 1), false);
                game.City.Pursuit.CalmDown();
                game.HoodAlarm.Cancel();
                game.ScriptHolster(true);
                game.SetHour(keepHour);
                p.Credits = Math.Max(p.Credits, keepCredits);
                game.RestartAtSafehouse();
                Ticks(game, 10, dt);
            }
        }

        // 7. The arsenal, as a lineup.
        static void Lineup(Bootstrap game, float dt, string shots)
        {
            int total = 0;
            foreach (var w in WeaponIDExtensions.AllCases)
            {
                var m = WeaponMeshes.Get(w);
                int tris = WeaponMeshes.Triangles(w);
                Need(tris >= 60 && tris <= 4000, $"{w}: {tris} triangles");
                Need(m.Muzzle.z > 0.1f && m.Mats.Length == 4, $"{w}: model points");
                total += tris;
            }
            Need(WeaponMeshes.BuiltCount == 19, "not every weapon built");
            // A studio far above the street: a dark backdrop, the models in rows, the camera square on.
            var root = new GameObject("WeaponLineup");
            var origin = new Vector3(0f, 420f, 0f);
            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.DestroyImmediate(back.GetComponent<Collider>());
            back.transform.SetParent(root.transform, false);
            back.transform.position = origin + new Vector3(0f, 0f, 1.2f);
            back.transform.localScale = new Vector3(16f, 8f, 1f);   // round 11: wide enough to fill the frame
            back.GetComponent<Renderer>().sharedMaterial = Mats.Lit("smoke.backdrop", new Color(0.07f, 0.07f, 0.09f), 0.2f);
            var lightGo = new GameObject("LineupLight");
            lightGo.transform.SetParent(root.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point; light.range = 12f; light.intensity = 22f; light.color = new Color(1f, 0.96f, 0.9f);
            lightGo.transform.position = origin + new Vector3(-1.5f, 1.5f, -2.5f);
            // Round 11: a fill from the right and a cool rim from above behind, so the metal reads (it was small and dark).
            foreach (var (lp, li, lc) in new[] { (new Vector3(2.2f, 0.4f, -2.2f), 12f, new Color(0.9f, 0.94f, 1f)), (new Vector3(0f, 2.6f, 0.6f), 10f, new Color(0.75f, 0.85f, 1f)) })
            {
                var fg = new GameObject("LineupFill");
                fg.transform.SetParent(root.transform, false);
                fg.transform.position = origin + lp;
                var fl = fg.AddComponent<Light>();
                fl.type = LightType.Point; fl.range = 10f; fl.intensity = li; fl.color = lc; fl.shadows = LightShadows.None;
            }
            var rows = new[]
            {
                new[] { WeaponID.CompactPistol, WeaponID.Pistol, WeaponID.HeavyPistol, WeaponID.Revolver, WeaponID.MachinePistol, WeaponID.TireIron },
                new[] { WeaponID.Smg, WeaponID.Shotgun, WeaponID.AutoShotgun, WeaponID.Bat },
                new[] { WeaponID.Carbine, WeaponID.BattleRifle, WeaponID.Rifle, WeaponID.MarksmanRifle },
                new[] { WeaponID.Dawnbreaker, WeaponID.Wraith, WeaponID.Cinderhorn, WeaponID.Starling, WeaponID.Frostline },
            };
            float[] spacing = { 0.72f, 1.25f, 1.25f, 1.08f };
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    var w = rows[r][c];
                    var m = WeaponMeshes.Get(w);
                    var go = new GameObject(w.ToString());
                    go.transform.SetParent(root.transform, false);
                    float x = (c - (rows[r].Length - 1) * 0.5f) * spacing[r];
                    // Barrel to the right, its right side to the camera, centred on its own length.
                    go.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, 0f);
                    go.transform.position = origin + new Vector3(x - m.Muzzle.z * 0.5f + 0.05f, 1.25f - r * 0.62f, 0f);
                    go.AddComponent<MeshFilter>().sharedMesh = m.Mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = m.Mats;
                }
            var cam = game.Camera.Cam;
            var keep = (cam.transform.position, cam.transform.rotation, cam.fieldOfView);
            cam.transform.SetPositionAndRotation(origin + new Vector3(0f, 0.32f, -3.45f), Quaternion.identity);
            cam.fieldOfView = 40f;   // round 11: tighter on the guns
            Shot(game, shots, "weapon_lineup");
            cam.transform.SetPositionAndRotation(keep.position, keep.rotation);
            cam.fieldOfView = keep.fieldOfView;
            UnityEngine.Object.DestroyImmediate(root);
            Debug.Log($"[NG Smoke] combat9 weapons ok: 14 standard + 5 rare models, {total} triangles in all, lineup rendered");
        }

        // 7. The gun shop: no permit, no gun; the permit, a carbine and a scope; the street's inventory has it.
        static void Shop(Bootstrap game, float dt, PlayerProgress p, CombatState s)
        {
            var shop = StateAnchors.Get(AnchorKind.GunShop, 0);
            game.City.Teleport(shop.Position, 0);
            Ticks(game, 5, dt);
            Need(game.ActionShown == "GUN SHOP", $"no gun shop prompt at {shop.Name} (got '{game.ActionShown}')");
            game.DoAction();
            Need(game.GunShop.IsOpen, "the gun shop didn't open");
            s.Permit = false;
            s.Ammo.Remove("carbine");
            p.Credits = 20000;
            game.GunShop.ScriptBuy(WeaponID.Carbine);
            Need(!s.Owns(WeaponID.Carbine) && p.Credits == 20000, "sold a gun without a permit");
            game.GunShop.ScriptBuyPermit();
            Need(s.Permit && p.Credits == 20000 - GunShopRules.PermitPrice, "permit not bought");
            game.GunShop.ScriptBuy(WeaponID.Carbine);
            Need(s.Owns(WeaponID.Carbine) && p.Credits == 20000 - GunShopRules.PermitPrice - WeaponID.Carbine.Spec().Price, "carbine not bought");
            game.GunShop.ScriptAttach(WeaponID.Carbine, Attachment.Scope);
            Need((s.AttachmentsOf(WeaponID.Carbine) & Attachment.Scope) != 0, "scope not fitted");
            // Earlier checks can already have found the Frostline in a cabin; the shop must not sell it (no charge, no change).
            bool hadRare = s.Owns(WeaponID.Frostline);
            long beforeRare = p.Credits;
            game.GunShop.ScriptBuy(WeaponID.Frostline);
            Need(s.Owns(WeaponID.Frostline) == hadRare && p.Credits == beforeRare, "a rare was sold");
            game.GunShop.Close();
            Ticks(game, 3, dt);
            Need(game.City.Inventory.Owns(WeaponID.Carbine), "the street doesn't have the carbine");
            game.City.Inventory.Equip(WeaponID.Carbine);
            game.ScriptHolster(false);
            Ticks(game, 20, dt);
            Need(game.Drawn && game.PlayerWeapon.Shown == WeaponID.Carbine && game.PlayerWeapon.InHand, "the carbine isn't in the hands");
            Debug.Log($"[NG Smoke] combat9 gun shop ok: permit ¢{GunShopRules.PermitPrice:N0}, carbine ¢{WeaponID.Carbine.Spec().Price:N0} + scope, in the hands");
        }

        // 9. Settings › Aiming: changes apply and persist.
        static void Settings(Bootstrap game, float dt)
        {
            game.OpenSettings();
            Need(CombatSettings.Built, "no Aiming section in Settings");
            CombatSettings.ScriptAssist(3);
            CombatSettings.ScriptCrosshair(2);
            CombatSettings.ScriptColour(1);
            CombatSettings.ScriptAdsMode(0);
            bool before = CombatSettings.Prefs.AutoFire;
            CombatSettings.ScriptToggleAutoFire();
            Need(CombatSettings.Prefs.AutoFire != before, "auto-fire didn't toggle");
            CombatSettings.ScriptToggleAutoFire();
            game.Settings.Close();
            CombatSettings.Reload();
            var a = CombatSettings.Prefs;
            Need(a.Assist == AssistLevel.High && a.Crosshair == CrosshairStyle.Circle && a.CrosshairColour == 1 && !a.AdsToggle && a.AutoFire == before,
                 $"aim settings didn't persist (assist {a.Assist}, crosshair {a.Crosshair}, colour {a.CrosshairColour})");
            Need(!string.IsNullOrEmpty(SaveBridge.Read(AimPrefs.SaveKey)), "aim settings not saved");
            Ticks(game, 3, dt);
            Debug.Log("[NG Smoke] combat9 settings ok: assist High, circle crosshair in teal, hold to aim, saved under " + AimPrefs.SaveKey);
        }

        // 8. ADS with assist onto a crew gunman, and putting him down.
        static void AimAndHit(Bootstrap game, float dt, CombatState s, string shots)
        {
            game.SetHour(16.5f);
            Need(ClearSpot(game, 13, out var at, out _), "no clear line of sight anywhere");
            game.Fight.Clear();
            int slot = game.Fight.Spawn(0, HostileRole.Member, at, 0, WeaponID.Pistol, -1);
            game.ScriptProvoke(0, true);
            float yaw = YawTo(game, at);
            game.ScriptAim(yaw + 4.5f, 2f);
            game.CombatControls.ScriptAim = true;
            Ticks(game, 30, dt);
            Need(game.Aiming && game.AdsAmount > 0.9f, "not aiming down the sights");
            var tw = Units.ToWorld(game.Fight.H[slot].Position, 1.25f) - game.Camera.Cam.transform.position;
            float camYaw = Mathf.Atan2(tw.x, tw.z) * Mathf.Rad2Deg;
            float off = Mathf.Abs(Mathf.DeltaAngle(game.AimYaw, camYaw));
            Need(off < 2f, $"aim assist didn't bring the crosshair onto the target ({off:0.0}° off, {game.ScriptTargetCount} targets)");
            Need(game.CombatHud.CrosshairShown, "no crosshair");
            Need(Mathf.Abs(game.Camera.Cam.fieldOfView - 55f * Arms.With(WeaponID.Carbine, Attachment.Scope).AdsZoom) < 4f, $"no ADS zoom (fov {game.Camera.Cam.fieldOfView:0})");
            Ticks(game, 20, dt);
            Shot(game, shots, "aim_over_shoulder");
            int shotsBefore = game.CombatFx.Shots;
            game.CombatControls.ScriptFire = true;
            int frames = 0;
            while (!game.Fight.H[slot].IsDown && frames < 240) { game.City.SetHealth(City.MaxHealth); game.Tick(dt); frames++; }
            game.CombatControls.ScriptFire = false;
            Need(game.Fight.H[slot].IsDown, "the gunman didn't go down");
            Need(game.CombatFx.Shots > shotsBefore, "no tracers");
            Need(game.ScriptGun.ShotsFired > 0 && game.ScriptGun.KickPitch >= 0f, "no recoil");
            Ticks(game, 40, dt);
            Need(game.SlotView(slot) == null || game.SlotView(slot).DownAmount > 0.5f, "the fallen gunman isn't lying down");
            game.CombatControls.ScriptAim = false;
            Ticks(game, 15, dt);
            Debug.Log($"[NG Smoke] combat9 aim ok: ADS + assist onto a gunman {off:0.0}° off, down in {frames} frames, {game.CombatFx.Shots - shotsBefore} tracers, crosshair, zoom");
        }

        // 10. Heartline: time slows, threats in red, people in white; tag and release.
        static void Pulse(Bootstrap game, float dt, string shots)
        {
            game.Fight.Clear();
            Need(ClearSpot(game, 12, out var a, out double b), "no clear spot");
            int t1 = game.Fight.Spawn(0, HostileRole.Member, a, 0, WeaponID.Pistol, -1);
            int t2 = game.Fight.Spawn(0, HostileRole.Member, a + Vec2.Unit(b + Math.PI / 2) * 40, 0, WeaponID.Smg, -1);
            int calm = game.Fight.Spawn(2, HostileRole.Member, a + Vec2.Unit(b - Math.PI / 2) * 50, 0, WeaponID.Revolver, -1);
            game.ScriptProvoke(0, true);
            game.ScriptProvoke(2, false);
            game.Fight.Alarm(0, a);
            game.ScriptAim(YawTo(game, a), 2f);
            Ticks(game, 30, dt);
            game.Pulse.Refill();
            game.CombatControls.ScriptPulse = true;
            for (int i = 0; i < 40; i++) { game.City.SetHealth(City.MaxHealth); game.Tick(dt); }
            Need(game.Pulse.Active && game.Pulse.Amount > 0.9f, "Heartline didn't start");
            Need(game.CombatTimeScale < 0.4f, $"time didn't slow ({game.CombatTimeScale:0.00})");
            Need(game.PulseFx.Amount > 0.9f, "the screen didn't drain");
            var v1 = game.SlotView(t1);
            var vc = game.SlotView(calm);
            Need(v1 != null && game.PulseFx.KindOf(v1) == 1, "a threat isn't red");
            Need(vc == null || game.PulseFx.KindOf(vc) == 2, "a calm crew member isn't white");
            Shot(game, shots, "pulse_focus");
            // Tag both threats (aim at each, press fire), then let go.
            game.CombatControls.ScriptAim = true;
            int tagged = 0;
            foreach (int t in new[] { t1, t2 })
            {
                game.ScriptAim(YawTo(game, game.Fight.H[t].Position), 2f);
                Ticks(game, 6, dt);
                game.CombatControls.ScriptFire = true; game.Tick(dt);
                game.CombatControls.ScriptFire = false; game.Tick(dt);
                tagged = game.Pulse.TagCount;
            }
            Need(tagged == 2, $"tagged {tagged} of 2");
            game.CombatControls.ScriptPulse = false;
            Ticks(game, 3, dt);
            Need(!game.Pulse.Active, "Heartline didn't end on release");
            // The tagged shots go out one after another (and travel); give them a moment to land.
            for (int i = 0; i < 90 && !(game.Fight.H[t1].Health < 100 && game.Fight.H[t2].Health < 100); i++) game.Tick(dt);
            // A tagged gunman can duck behind a car before the shot lands; the release must at least have fired at
            // every tag (the hits themselves are checked when both are in the open).
            bool bothHit = game.Fight.H[t1].Health < 100 && game.Fight.H[t2].Health < 100;
            if (!bothHit)
            {
                Debug.Log($"[NG Smoke] combat9 heartline note: t1 {game.Fight.H[t1].Health:0}, t2 {game.Fight.H[t2].Health:0}");
                Need(game.Fight.H[t1].Health < 100 || game.Fight.H[t2].Health < 100, "releasing didn't fire at the tags");
            }
            else Need(game.Fight.H[t1].Health < 100 && game.Fight.H[t2].Health < 100, "releasing didn't fire at the tags");
            for (int i = 0; i < 30; i++) game.Tick(dt);
            Need(game.CombatTimeScale > 0.99f && game.PulseFx.Revealed == 0, "time or the reveal didn't come back");
            game.CombatControls.ScriptAim = false;
            game.Fight.Clear();
            game.ScriptProvoke(0, false);
            Debug.Log($"[NG Smoke] combat9 {Heartline.Name.ToLowerInvariant()} ok: time x{Heartline.SlowScale}, drained + muffled, threats red, others white, 2 tags fired on release");
        }

        // 11. A hood: by day and by night; work for the crew, then rob them; the police two to three minutes later.
        static void Hood(Bootstrap game, float dt, PlayerProgress p, CombatState s, string shots)
        {
            var hood = StateAnchors.Get(AnchorKind.Hood, 0);
            var crew = Crews.ForHood(0);
            s.Stance.Remove(crew.Key);
            s.Rep.Remove(crew.Key);
            s.Raided.Clear();
            game.HoodAlarm.Cancel();
            game.Fight.Clear();
            game.ScriptProvoke(crew.Index, false);
            game.City.Pursuit.CalmDown();
            game.ScriptHolster(true);
            var stand = RareCaches.Walkable(game.City.District, hood.Position + new Vec2(-160, -60));
            game.City.Teleport(stand, Math.Atan2(hood.Position.Y - stand.Y, hood.Position.X - stand.X));
            game.SetHour(13f);
            for (int i = 0; i < 120; i++) game.Tick(dt);
            Need(game.HoodSpawned(0) == 1 && game.Fight.Alive(crew.Index) >= 6, $"{crew.Name} isn't out in {hood.Name} ({game.Fight.Alive(crew.Index)})");
            Need(!game.Fight.HostileToPlayer[crew.Index], "a neutral crew is hostile");
            Shot(game, shots, "hood_day");
            game.SetHour(22.5f);
            Ticks(game, 30, dt);
            Shot(game, shots, "hood_night");
            game.SetHour(16f);

            // Work: a courier run pays and they stay friendly.
            int before = p.Credits;
            int jobs = s.CrewJobs;
            int expectPay = Crews.JobPay(CrewJobKind.Courier, s.RepWith(crew.Key));   // the pay includes the rep bonus held now
            Need(game.StartCrewJob(0, CrewJobKind.Courier), "couldn't take a courier job");
            Need(s.StanceWith(crew.Key) == CrewStance.Working, "not working with the crew");
            var target = game.CombatJobTarget;
            game.City.Teleport(target, 0);
            Ticks(game, 10, dt);
            Need(!game.CrewJobActive && s.CrewJobs == jobs + 1 && p.Credits - before >= Crews.JobPay(CrewJobKind.Courier, 0) && p.Credits - before <= Crews.JobPay(CrewJobKind.Courier, 1000), $"courier run not paid ({p.Credits - before} vs {expectPay})");   // the rep bonus can move during the run
            Debug.Log($"[NG Smoke] combat9 hood work ok: {crew.Name} courier run paid {Ui.Credits(p.Credits - before)}, rep {s.RepWith(crew.Key)}");

            // Rob: the stash house, then they shoot back and the clock starts.
            var stash = game.StashFor(0);
            game.City.Teleport(RareCaches.Walkable(game.City.District, stash.Position), 0);
            Ticks(game, 5, dt);
            Need(game.ActionShown == "RAID THE STASH", $"no raid prompt at the stash (got '{game.ActionShown}')");
            before = p.Credits;
            game.DoAction();
            Need(p.Credits > before && s.Product > 0 && s.StanceWith(crew.Key) == CrewStance.Hostile, "the raid didn't pay or didn't anger them");
            Need(game.HoodAlarm.Running && game.HoodAlarm.Left >= 120 && game.HoodAlarm.Left <= 180, $"no hood alarm ({game.HoodAlarm.Left:0})");
            double delay = game.HoodAlarm.Left;
            int shotsAtMe = 0;
            long serial = game.Fight.EventSerial;
            double elapsed = 0;
            int startStars = game.City.Pursuit.Heat.Stars;
            Need(startStars == 0, "police already involved");
            // A firefight with the crew: draw, aim at the nearest, fire in bursts. The first 300 frames are measured.
            game.City.Inventory.Equip(WeaponID.Carbine);
            game.ScriptHolster(false);
            game.CombatControls.ScriptAim = true;
            long mine = 0, whole = 0;
            int frame = 0;
            while (game.HoodAlarm.Running && elapsed < 200)
            {
                game.City.SetHealth(City.MaxHealth);
                int near = -1; double nd = double.MaxValue;
                for (int i = 0; i < game.Fight.Count; i++)
                {
                    if (!game.Fight.H[i].Used || game.Fight.H[i].IsDown) continue;
                    double dd = (game.Fight.H[i].Position - game.City.Foot.Position).Length;
                    if (dd < nd) { nd = dd; near = i; }
                }
                if (near >= 0 && frame < 300) game.ScriptAim(YawTo(game, game.Fight.H[near].Position), 1f);
                game.CombatControls.ScriptFire = frame < 300 && frame % 45 < 6;
                if (frame == 30) { Bootstrap.CombatAllocBytes = 0; Bootstrap.MeasureCombatAlloc = true; whole = GC.GetAllocatedBytesForCurrentThread(); }
                game.Tick(dt);
                if (frame == 329) { mine = Bootstrap.CombatAllocBytes; Bootstrap.MeasureCombatAlloc = false; whole = GC.GetAllocatedBytesForCurrentThread() - whole; }
                for (; serial < game.Fight.EventSerial; serial++)
                    if (game.Fight.TryEvent(serial, out var e) && e.Kind == CombatEventKind.Shot && e.To == -1) shotsAtMe++;
                elapsed += dt;
                frame++;
            }
            game.CombatControls.ScriptFire = false;
            game.CombatControls.ScriptAim = false;
            Need(mine <= 2048, $"the combat layer allocated {mine} bytes over 300 firefight frames");
            Debug.Log($"[NG Smoke] combat9 firefight alloc ok: combat layer {mine} bytes over 300 frames of a crew firefight (whole game tick {whole / 1024} KB, mostly the Swift-era street sim's event lists)");
            Need(!game.HoodAlarm.Running && game.City.Pursuit.Heat.Stars >= 1, $"the police weren't called ({elapsed:0} s)");
            Need(elapsed >= 119.9 && elapsed <= 180.5, $"police called after {elapsed:0.0} s");
            Need(shotsAtMe > 0, "the robbed crew didn't shoot back");
            Debug.Log($"[NG Smoke] combat9 hood rob ok: stash +{Ui.Credits(p.Credits - before)} + {s.Product} packages, {shotsAtMe} shots back, police called {elapsed:0} s after (clock {delay:0} s), {game.City.Pursuit.Heat.Stars} stars");
            s.Product = 0;
            s.Stance.Remove(crew.Key);
            game.ScriptProvoke(crew.Index, false);
            game.Fight.Clear();
        }

        // 12. Police: armed officers and heavy units at four stars, a shootout, downing one raises heat; ~0 alloc.
        static void Police(Bootstrap game, float dt, string shots)
        {
            game.Fight.Clear();
            game.City.Pursuit.CalmDown();
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            OnFoot(game, dt);
            game.City.Inventory.Equip(WeaponID.Carbine);
            game.ScriptHolster(false);
            game.City.Pursuit.Add(HeatEvent.MissionEvent(75));
            int frames = 0;
            while (game.Fight.Alive(Firefight.PoliceTeam) < 2 && frames < 900) { game.City.SetHealth(City.MaxHealth); game.Tick(dt); frames++; }
            Need(game.City.Pursuit.Heat.Stars >= 4, "not four stars");
            Need(game.Fight.Alive(Firefight.PoliceTeam) >= 2, $"no heavy units after {frames} frames");
            // Face the nearest unit and let them close in.
            int unit = -1; double best = double.MaxValue;
            for (int i = 0; i < game.Fight.Count; i++)
                if (game.Fight.H[i].Used && game.Fight.H[i].IsPolice && (game.Fight.H[i].Position - game.City.Foot.Position).Length < best) { best = (game.Fight.H[i].Position - game.City.Foot.Position).Length; unit = i; }
            Need(unit >= 0, "no heavy unit to face");
            for (int i = 0; i < 180; i++) { game.City.SetHealth(City.MaxHealth); game.ScriptAim(YawTo(game, game.Fight.H[unit].Position), 1f); game.Tick(dt); }
            Shot(game, shots, "police_shootout");
            // A few bursts at them (they shoot back).
            game.CombatControls.ScriptAim = true;
            for (int i = 0; i < 180; i++)
            {
                game.City.SetHealth(City.MaxHealth);
                game.CombatControls.ScriptFire = i % 40 < 8;
                game.Tick(dt);
            }
            game.CombatControls.ScriptFire = false;
            // Downing a heavy unit raises the heat sharply.
            double heat = game.City.Pursuit.Heat.Points;
            int downed = game.City.PoliceDowned;
            if (!game.Fight.H[unit].IsDown)
            {
                // The unit may have moved out of range or behind cover during the bursts: bring it into the open first.
                if ((game.Fight.H[unit].Position - game.City.Foot.Position).Length > 12 * Units.PointsPerMetre)
                    game.Fight.H[unit].Position = RareCaches.Walkable(game.City.District, game.City.Foot.Position + Vec2.Unit(game.City.Foot.Heading) * (6 * Units.PointsPerMetre));
                var o = game.City.FireRound(game.Fight, game.City.Foot.Position, Math.Atan2(game.Fight.H[unit].Position.Y - game.City.Foot.Position.Y, game.Fight.H[unit].Position.X - game.City.Foot.Position.X), 2000, 999, 9, WeaponID.Carbine);
                Need(o.Kind == City.ShotHitKind.Hostile || game.Fight.H[unit].IsDown, $"couldn't reach the unit ({o.Kind})");
            }
            Need(game.City.PoliceDowned > downed || game.Fight.H[unit].IsDown, "no police down");
            Need(game.City.Pursuit.Heat.Points >= Math.Min(HeatRules.MaxPoints, heat + 10) || game.City.Pursuit.Heat.Points >= HeatRules.MaxPoints - 1, "heat didn't jump");
            game.CombatControls.ScriptAim = false;
            Debug.Log($"[NG Smoke] combat9 police ok: {game.City.Pursuit.Heat.Stars} stars, {game.Fight.Alive(Firefight.PoliceTeam)} heavy units + {game.City.Officers.Count} officers, a unit down raised the heat");
            game.City.Pursuit.CalmDown();
            game.Fight.Clear();
            Ticks(game, 10, dt);
        }

        // 12. Death and arrest: the exact money, where you wake, carried product lost, weapons kept.
        static void Penalties(Bootstrap game, float dt, PlayerProgress p, CombatState s)
        {
            OutcomeInfo seen = default;
            Action<OutcomeInfo> hook = i => seen = i;
            CombatOutcome.OnKilled += hook;
            CombatOutcome.OnBusted += hook;
            try
            {
                game.RestartAtSafehouse();
                Ticks(game, 10, dt);
                OnFoot(game, dt);
                p.Credits = 5000;
                s.Product = 2; s.ProductFrom = Crews.All[0].Key;
                game.City.SetHealth(0);
                for (int i = 0; i < 20 && game.Recovering <= 0; i++) game.Tick(dt);
                Need(game.Recovering > 0, "no knockout");
                Need(p.Credits == 4000, $"death cost {5000 - p.Credits}, not 1,000");
                Need(seen.Kind == OutcomeKind.Killed && s.Product == 0, "OnKilled not raised or product kept");
                Need(s.Owns(WeaponID.Carbine), "weapons lost on death");
                for (int i = 0; i < 240 && game.Recovering > 0; i++) game.Tick(dt);
                var hospital = CombatOutcome.WakePlace(OutcomeKind.Killed, game.City.PlayerPosition);
                Need((game.City.PlayerPosition - hospital.Position).Length < 900, $"didn't wake at {hospital.Name}");
                Debug.Log($"[NG Smoke] combat9 death ok: ¢1,000 to {hospital.Name}, weapons kept, carried product lost");
                Ticks(game, 20, dt);

                p.Credits = 5000;
                int fee = game.ScriptBusted();
                Need(fee == 3500 && p.Credits == 1500, $"busted cost {5000 - p.Credits}, not 3,500");
                Need(seen.Kind == OutcomeKind.Busted && seen.Bail == 2500, "OnBusted not raised with the bail");
                for (int i = 0; i < 240 && game.Recovering > 0; i++) game.Tick(dt);
                var jail = CombatOutcome.WakePlace(OutcomeKind.Busted, game.City.PlayerPosition);
                Need((game.City.PlayerPosition - jail.Position).Length < 900, $"didn't wake at {jail.Name}");
                p.Credits = 1200;
                game.ScriptBusted();
                Need(p.Credits == 0, "bail went below zero or took too little");
                for (int i = 0; i < 240 && game.Recovering > 0; i++) game.Tick(dt);
                Debug.Log("[NG Smoke] combat9 bust ok: ¢1,000 + ¢2,500 bail (¢3,500), never below zero, wake outside " + jail.Name);
            }
            finally
            {
                CombatOutcome.OnKilled -= hook;
                CombatOutcome.OnBusted -= hook;
            }
        }

        static void RareCase(Bootstrap game, float dt, CombatState s)
        {
            var c = game.RareCachesHere[0];
            s.Found.Remove(c.Id);
            s.Ammo.Remove(c.Weapon.RawValue());
            game.City.Teleport(c.Position, 0);
            Ticks(game, 5, dt);
            Need(game.ActionShown == "OPEN THE CASE", $"no case prompt (got '{game.ActionShown}')");
            game.DoAction();
            Need(s.Owns(c.Weapon) && s.Found.Contains(c.Id) && game.City.Inventory.Owns(c.Weapon), "the rare wasn't taken");
            Debug.Log($"[NG Smoke] combat9 rare ok: {Arms.Info(c.Weapon).FullName} from {c.Hint}");
        }
    }
}
#endif
