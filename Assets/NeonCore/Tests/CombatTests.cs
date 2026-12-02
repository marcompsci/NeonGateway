using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 9 combat rules: the arsenal, the gun shop, handling, aim assist, Heartline, crews, the hood alarm,
    /// firefights, police escalation and the death/bust penalties.</summary>
    public sealed class CombatTests
    {
        readonly District district = District.PortAuroraDocks;
        Vec2 At(int col, int row) => district.Center(new TileCoord(col, row + 16));

        City Street(Inventory inv = null)
        {
            var city = new City(district, new SpawnPoint(At(12, 4), 0), null, inventory: inv ?? new Inventory(), seed: 9,
                                parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            city.Crowd.People = new List<Pedestrian>();
            return city;
        }

        public void TestArsenalHasFourteenStandardAndFiveRares()
        {
            Check.Equal(14, Arms.Standard.Length);
            Check.Equal(5, Arms.Rares.Length);
            Check.Equal(19, WeaponIDExtensions.AllCases.Length);
            var raw = new HashSet<string>();
            var classes = new HashSet<WeaponClass>();
            foreach (var w in WeaponIDExtensions.AllCases)
            {
                Check.True(raw.Add(w.RawValue()), "raw values are unique");
                Check.Equal(w, WeaponIDExtensions.FromRaw(w.RawValue()).Value);
                Check.Equal(w, Arms.Info(w).Id);
                Check.Equal(w, w.Spec().Id);
                classes.Add(Arms.Info(w).Class);
            }
            foreach (var w in Arms.Rares) Check.True(Arms.Info(w).IsRare, w + " is rare");
            foreach (var w in Arms.Standard) Check.False(Arms.Info(w).IsRare, w + " is standard");
            Check.Equal(7, classes.Count);   // melee, pistol, revolver, SMG, shotgun, rifle, marksman
            // The Swift originals keep their raw values and stats.
            Check.Equal("pistol", WeaponID.Pistol.RawValue());
            Check.Equal("Ember 9 pistol", WeaponID.Pistol.Spec().Name);
            Check.Equal(0.35, WeaponID.Pistol.Spec().FireInterval);
            Check.Null(WeaponIDExtensions.FromRaw("laser"));
        }

        public void TestShopNeedsPermitAndNeverSellsRares()
        {
            var p = new PlayerProgress { Credits = 10000 };
            var s = new CombatState();
            Check.Equal(GunShopRules.Result.NeedPermit, GunShopRules.BuyWeapon(p, s, WeaponID.Carbine));
            Check.Equal(GunShopRules.Result.Ok, GunShopRules.BuyWeapon(p, s, WeaponID.Bat), "melee needs no permit");
            Check.Equal(GunShopRules.Result.Ok, GunShopRules.BuyPermit(p, s));
            Check.Equal(10000 - 120 - GunShopRules.PermitPrice, p.Credits);
            Check.Equal(GunShopRules.Result.AlreadyOwned, GunShopRules.BuyPermit(p, s));
            Check.Equal(GunShopRules.Result.Ok, GunShopRules.BuyWeapon(p, s, WeaponID.Carbine));
            Check.True(s.Owns(WeaponID.Carbine) && s.AmmoOf(WeaponID.Carbine) > 0);
            Check.Equal(GunShopRules.Result.NotSold, GunShopRules.BuyWeapon(p, s, WeaponID.Frostline));
            Check.Equal(GunShopRules.Result.Ok, GunShopRules.BuyAttachment(p, s, WeaponID.Carbine, Attachment.Scope));
            Check.Equal(GunShopRules.Result.AlreadyOwned, GunShopRules.BuyAttachment(p, s, WeaponID.Carbine, Attachment.Scope));
            Check.Equal(GunShopRules.Result.DoesNotFit, GunShopRules.BuyAttachment(p, s, WeaponID.Bat, Attachment.Scope));
            int cap = s.AmmoCap(WeaponID.Carbine);
            Check.Equal(GunShopRules.Result.Ok, GunShopRules.BuyAttachment(p, s, WeaponID.Carbine, Attachment.ExtendedMag));
            Check.Greater(s.AmmoCap(WeaponID.Carbine), cap);
            var poor = new PlayerProgress { Credits = 10 };
            Check.Equal(GunShopRules.Result.TooPoor, GunShopRules.BuyPermit(poor, new CombatState()));
        }

        public void TestAttachmentsChangeHandling()
        {
            var b = Arms.Info(WeaponID.Carbine);
            var all = Arms.With(WeaponID.Carbine, Attachment.Scope | Attachment.Grip | Attachment.ExtendedMag | Attachment.Suppressor);
            Check.Less(all.AdsZoom, b.AdsZoom);
            Check.Less(all.AdsSpread, b.AdsSpread);
            Check.Less(all.KickPitch, b.KickPitch);
            Check.Equal(45, all.Magazine);
            Check.Less(all.Damage, b.Damage);
            Check.Equal(0.4, Arms.Loudness(WeaponID.Carbine, Attachment.Suppressor));
            Check.Equal(1.0, Arms.Loudness(WeaponID.Carbine, Attachment.None));
        }

        public void TestMagazineReloadBloomAndRecoil()
        {
            var a = Arms.Info(WeaponID.Pistol);
            var g = new GunHandling(WeaponID.Pistol, a.Magazine, 5);
            var yaw = new float[GunHandling.MaxPellets];
            var pitch = new float[GunHandling.MaxPellets];
            Check.Equal(1, g.Fire(a, 0.35f, false, 0, 0, yaw, pitch));
            Check.Equal(a.Magazine - 1, g.InMag);
            Check.Greater(g.KickPitch, 0);
            Check.Greater(g.Bloom, 0);
            Check.Equal(0, g.Fire(a, 0.35f, false, 0, 0, yaw, pitch), "fire-rate clock");
            float kick = g.KickPitch;
            for (int i = 0; i < 30; i++) g.Step(1f / 60f, a, 100);
            Check.Less(g.KickPitch, kick * 0.5, "recoil recovers");
            // Empty the magazine; reload takes its time and fills from the reserve.
            while (g.InMag > 0) { g.Cooldown = 0; g.Fire(a, 0.35f, false, 0, 0, yaw, pitch); }
            Check.Equal(0, g.Fire(a, 0.35f, false, 0, 0, yaw, pitch));
            Check.True(g.StartReload(a, 9));
            Check.False(g.Step(a.ReloadSeconds * 0.5f, a, 9));
            Check.Equal(0, g.InMag);
            Check.True(g.Step(a.ReloadSeconds, a, 9));
            Check.Equal(9, g.InMag, "only what's in reserve");
            // Spread: aimed is tighter than hip; moving widens it.
            var fresh = new GunHandling(WeaponID.Carbine, 30, 1);
            var c = Arms.Info(WeaponID.Carbine);
            Check.Less(fresh.Spread(c, true, 0), fresh.Spread(c, false, 0));
            Check.Greater(fresh.Spread(c, false, 1), fresh.Spread(c, false, 0));
        }

        public void TestShotgunPelletsStayInsideTheCone()
        {
            var a = Arms.Info(WeaponID.Shotgun);
            var g = new GunHandling(WeaponID.Shotgun, a.Magazine, 77);
            var yaw = new float[GunHandling.MaxPellets];
            var pitch = new float[GunHandling.MaxPellets];
            float spread = g.Spread(a, false, 0);
            int n = g.Fire(a, 0.85f, false, 0, 0, yaw, pitch);
            Check.Equal(8, n);
            for (int i = 0; i < n; i++) Check.LessOrEqual(Math.Sqrt(yaw[i] * yaw[i] + pitch[i] * pitch[i]), spread + 1e-3);
        }

        public void TestAimAssistSoftLockAndSnap()
        {
            var t = new AimTarget[3];
            t[0] = new AimTarget { Yaw = 4, Pitch = 0, Distance = 20, Threat = true, Visible = true, Id = 1 };
            t[1] = new AimTarget { Yaw = 2, Pitch = 0, Distance = 10, Threat = false, Visible = true, Id = 2 };   // a bystander
            t[2] = new AimTarget { Yaw = -15, Pitch = 1, Distance = 15, Threat = true, Visible = true, Id = 3 };
            Check.Equal(-1, AimLock.Soft(0, 0, t, 3, AssistLevel.Off, false, 0.1f, out _, out _));
            int i = AimLock.Soft(0, 0, t, 3, AssistLevel.Medium, false, 0.1f, out float dy, out float dp);
            Check.Equal(0, i, "the threat, not the bystander");
            Check.Greater(dy, 0);
            Check.Less(dy, 4);
            Check.Equal(-1, AimLock.Soft(0, 0, t, 3, AssistLevel.Low, false, 0.1f, out _, out _), "4 degrees is outside the low cone");
            Check.Equal(-1, AimLock.Soft(-2, 0, t, 3, AssistLevel.Low, true, 0.1f, out _, out _));
            Check.Equal(0, AimLock.Snap(-2, 0, t, 3, AssistLevel.Low), "snap reaches further than the soft lock");
            t[0].Visible = false;
            Check.Equal(2, AimLock.Snap(-6, 0, t, 3, AssistLevel.High));
            Check.True(AimLock.OnTarget(-15, 1, t, 3, 1f));
            // Angles wrap.
            t[2].Yaw = 179;
            Check.Equal(2, AimLock.Nearest(-179, 1, t, 3, 5));
        }

        public void TestHeartlineSlowsDrainsTagsAndRefills()
        {
            var h = new Heartline(0);
            Check.Equal(6f, h.Max);
            Check.True(h.Begin());
            for (int i = 0; i < 30; i++) h.Step(1f / 60f);
            Check.Greater(h.Amount, 0.9f);
            Check.Less(h.TimeScale, 0.35f);
            Check.Less(h.Meter, 6f);
            Check.True(h.TagTarget(10));
            Check.False(h.TagTarget(10), "once each");
            Check.True(h.TagTarget(11));
            Check.True(h.TagTarget(12));
            Check.False(h.TagTarget(13), "three tags at level 0");
            Check.Equal(3, h.End());
            Check.Equal(11, h.Tag(1));
            // Runs dry.
            var dry = new Heartline(0);
            dry.Begin();
            bool ranDry = false;
            for (int i = 0; i < 60 * 7 && !ranDry; i++) ranDry = dry.Step(1f / 60f);
            Check.True(ranDry && !dry.Active);
            Check.False(dry.Begin(), "needs a second in the meter");
            for (int i = 0; i < 60 * 6; i++) dry.Step(1f / 60f);
            Check.Greater(dry.Meter, 1f, "refills after the pause");
            // Upgrades: longer meter, more tags.
            var p = new PlayerProgress { Credits = 2000 };
            var s = new CombatState();
            Check.True(HeartlineRules.Upgrade(p, s));
            Check.Equal(1, s.HeartlineLevel);
            Check.Equal(500, p.Credits);
            Check.False(HeartlineRules.Upgrade(p, s), "can't afford level 2");
            Check.Equal(8f, HeartlineRules.Seconds(1));
            Check.Equal(4, HeartlineRules.Tags(1));
        }

        public void TestCrewWorkPaysAndRobbingTurnsThemHostile()
        {
            var p = new PlayerProgress { Credits = 0 };
            var s = new CombatState();
            var tide = Crews.All[0];
            var copper = Crews.Rival(tide);
            Check.Equal("copperline", copper.Key);
            Check.True(Crews.StartWorking(s, tide));
            Check.Equal(CrewStance.Working, s.StanceWith(tide.Key));
            int pay = Crews.CompleteJob(p, s, tide, CrewJobKind.Courier);
            Check.Equal(600, pay);
            Check.Equal(600, p.Credits);
            Check.Equal(40, s.RepWith(tide.Key));
            // Rob the rival's stash instead.
            var stash = new StateAnchor(AnchorKind.StashHouse, 3, "Test stash", "Test", new Vec2(100, 100));
            Check.True(Crews.CanRaid(s, stash, 0));
            var haul = Crews.Raid(p, s, stash, copper, 10);
            Check.InRange(haul.Cash, 1500, 3000);
            Check.InRange(haul.Packages, 2, 4);
            Check.Equal(CrewStance.Hostile, s.StanceWith(copper.Key));
            Check.Equal(haul.Packages, s.Product);
            Check.True(haul.Weapon != null && s.Owns(haul.Weapon.Value));
            Check.False(Crews.CanRaid(s, stash, 100), "cooldown");
            Check.True(Crews.CanRaid(s, stash, 10 + Crews.RaidCooldown));
            Check.False(Crews.StartWorking(s, copper), "a hostile crew won't hire you");
            // Product only sells to the rival of the crew it came from.
            Check.Equal(0, Crews.SellProduct(p, s, Crews.All[2]));
            int before = p.Credits;
            int paid = Crews.SellProduct(p, s, tide);
            Check.Equal(haul.Packages * Crews.PackagePrice, paid);
            Check.Equal(before + paid, p.Credits);
            Check.Equal(0, s.Product);
            // Peace costs money.
            p.Credits = 100000;
            Check.True(Crews.MakePeace(p, s, copper));
            Check.Equal(CrewStance.Neutral, s.StanceWith(copper.Key));
        }

        public void TestCrewPostsAreStableAndInsideTheTurf()
        {
            var hood = new StateAnchor(AnchorKind.Hood, 0, "Test hood", "Test", new Vec2(5000, 5000));
            var a = new CrewPost[Crews.MembersPerHood];
            var b = new CrewPost[Crews.MembersPerHood];
            Crews.Posts(hood, a);
            Crews.Posts(hood, b);
            int lookouts = 0, contacts = 0;
            for (int i = 0; i < a.Length; i++)
            {
                Check.Equal(a[i].Position, b[i].Position);
                if (a[i].Role == 1) lookouts++;
                if (a[i].Role == 2) contacts++;
                if (a[i].Role != 3) Check.LessOrEqual((a[i].Position - hood.Position).Length, Crews.TurfRadius);
            }
            Check.Equal(2, lookouts);
            Check.Equal(1, contacts);
        }

        public void TestHoodAlarmCallsPoliceAfterTwoToThreeMinutes()
        {
            for (ulong seed = 1; seed < 40; seed++)
            {
                var alarm = new HoodAlarm(seed);
                Check.True(alarm.Trigger(0, new Vec2(10, 10)));
                Check.InRange(alarm.Left, 120, 180);
                Check.False(alarm.Trigger(0, new Vec2(10, 10)), "doesn't restart");
                double t = 0;
                bool called = false;
                while (!called && t < 200) { called = alarm.Step(0.5); t += 0.5; }
                Check.True(called);
                Check.InRange(t, 120, 180.5);
                Check.False(alarm.Running);
            }
            Check.Equal(2, HeatRules.Stars(HoodAlarm.CallHeat(true)));
            Check.Equal(1, HeatRules.Stars(HoodAlarm.CallHeat(false)));
        }

        public void TestFirefightCrewShootsBackAndGoesDown()
        {
            var city = Street();
            var fight = new Firefight(3);
            var player = city.Foot.Position;
            int slot = fight.Spawn(0, HostileRole.Member, player + new Vec2(180, 0), Math.PI, WeaponID.Pistol, 0);
            // Neutral crew: ignores the player.
            for (int i = 0; i < 120; i++) fight.Step(1.0 / 60, city, player, true, 0, false);
            Check.Equal(City.MaxHealth, city.Health, "a neutral crew doesn't shoot");
            fight.Alarm(0, player);
            for (int i = 0; i < 60 * 8; i++) fight.Step(1.0 / 60, city, player, true, 0, false);
            Check.Less(city.Health, City.MaxHealth, "a hostile crew shoots back");
            // The player's rounds put them down.
            var a = Arms.Info(WeaponID.Carbine);
            int shots = 0;
            while (!fight.H[slot].IsDown && shots < 20)
            {
                var to = fight.H[slot].Position - player;
                var o = city.FireRound(fight, player, Math.Atan2(to.Y, to.X), 600, a.Damage, 2, WeaponID.Carbine);
                Check.Equal(City.ShotHitKind.Hostile, o.Kind);
                shots++;
            }
            Check.True(fight.H[slot].IsDown);
            Check.InRange(shots, 3, 5);
            Check.Equal(1, fight.Downed);
        }

        public void TestFirefightStepDoesNotAllocate()
        {
            var city = Street();
            var fight = new Firefight(5);
            var player = city.Foot.Position;
            for (int i = 0; i < 6; i++) fight.Spawn(i % 2, HostileRole.Member, player + new Vec2(150 + i * 20, (i - 3) * 30), Math.PI, WeaponID.Smg, 0);
            fight.Alarm(0, player);
            fight.Feuding[0] = true;
            for (int i = 0; i < 30; i++) fight.Step(1.0 / 60, city, player, true, 0.3f, false);
            city.Health = City.MaxHealth;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++)
            {
                fight.Step(1.0 / 60, city, player, true, 0.3f, false);
                city.Health = City.MaxHealth;
                fight.Raycast(player, 0, 500, out _);
            }
            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Check.Equal(0L, alloc, "firefight step allocated");
        }

        public void TestPoliceEscalationAndKillHeat()
        {
            Check.Equal(PoliceResponse.Tier.Patrol, PoliceResponse.TierFor(1));
            Check.Equal(PoliceResponse.Tier.Armed, PoliceResponse.TierFor(3));
            Check.Equal(PoliceResponse.Tier.Air, PoliceResponse.TierFor(5));
            Check.Greater(PoliceResponse.DamageScale(4), PoliceResponse.DamageScale(2));
            Check.Equal(0, PoliceResponse.HeavyUnits(3));
            Check.Equal(2, PoliceResponse.HeavyUnits(4));
            Check.Equal(WeaponID.Pistol, PoliceResponse.OfficerWeapon(2, 1));
            // Putting a heavy unit down raises heat sharply.
            var city = Street();
            var fight = new Firefight(1);
            var player = city.Foot.Position;
            int slot = fight.Spawn(Firefight.PoliceTeam, HostileRole.Heavy, player + new Vec2(160, 0), Math.PI, WeaponID.Carbine, -1, 40, 0);
            double heat = city.Pursuit.Heat.Points;
            var o = city.FireRound(fight, player, 0, 600, 60, 3, WeaponID.Rifle);
            Check.True(o.Down);
            Check.Equal(1, city.PoliceDowned);
            Check.GreaterOrEqual(city.Pursuit.Heat.Points - heat, PoliceResponse.KillHeat);
            Check.True(fight.H[slot].IsDown);
        }

        public void TestDeathAndBustPenaltiesAreExact()
        {
            var p = new PlayerProgress { Credits = 5000 };
            var s = new CombatState { Product = 3, ProductFrom = "tidewater" };
            s.Give(WeaponID.Carbine, 60);
            OutcomeInfo seen = default;
            Action<OutcomeInfo> hook = i => seen = i;
            CombatOutcome.OnKilled += hook;
            try
            {
                var k = CombatOutcome.Apply(p, s, OutcomeKind.Killed, Vec2.Zero);
                Check.Equal(4000, p.Credits);
                Check.Equal(1000, k.Fee);
                Check.Equal(0, k.Bail);
                Check.Equal(3, k.ProductLost);
                Check.Equal(0, s.Product);
                Check.True(s.Owns(WeaponID.Carbine), "weapons are kept");
                Check.Equal(AnchorKind.Hospital, k.Place.Kind);
                Check.Equal(OutcomeKind.Killed, seen.Kind);
            }
            finally { CombatOutcome.OnKilled -= hook; }
            var b = CombatOutcome.Apply(p, s, OutcomeKind.Busted, Vec2.Zero);
            Check.Equal(500, p.Credits);
            Check.Equal(3500, b.Total);
            Check.Equal(AnchorKind.Jail, b.Place.Kind);
            // Never below zero.
            p.Credits = 1800;
            var poor = CombatOutcome.Apply(p, s, OutcomeKind.Busted, Vec2.Zero);
            Check.Equal(0, p.Credits);
            Check.Equal(1000, poor.Fee);
            Check.Equal(800, poor.Bail);
            var broke = CombatOutcome.Apply(p, s, OutcomeKind.Killed, Vec2.Zero);
            Check.Equal(0, broke.Fee);
            Check.Equal(0, p.Credits);
        }

        public void TestCombatStateRoundTripsThroughTheSave()
        {
            var p = new PlayerProgress();
            var s = Round9State.Of<CombatState>(p, CombatState.Key);
            s.Permit = true;
            s.Give(WeaponID.Revolver, 30);
            s.SetAttachments(WeaponID.Revolver, Attachment.Scope);
            s.Found.Add("rare.mansion.0");
            s.HeartlineLevel = 2;
            s.Armor = 60;
            s.SetStance("copperline", CrewStance.Hostile);
            s.AddRep("tidewater", 120);
            s.Product = 2; s.ProductFrom = "copperline";
            s.Raided["stashhouse.0"] = 123.5;
            var back = Round9State.Of<CombatState>(SaveCodec.Decode(SaveCodec.Encode(p)), CombatState.Key);
            Check.True(back.Permit);
            Check.Equal(30, back.AmmoOf(WeaponID.Revolver));
            Check.Equal(Attachment.Scope, back.AttachmentsOf(WeaponID.Revolver));
            Check.True(back.Found.Contains("rare.mansion.0"));
            Check.Equal(2, back.HeartlineLevel);
            Check.Equal(60, back.Armor);
            Check.Equal(CrewStance.Hostile, back.StanceWith("copperline"));
            Check.Equal(120, back.RepWith("tidewater"));
            Check.Equal(2, back.Product);
            Check.Near(123.5, back.Raided["stashhouse.0"], 1e-9);
            // Into the street's inventory and back.
            var inv = new Inventory();
            back.Fill(inv);
            Check.True(inv.Owns(WeaponID.Revolver));
            Check.Equal(60, inv.Armor);
            inv.Ammo["revolver"] = 12;
            back.Absorb(inv);
            Check.Equal(12, back.AmmoOf(WeaponID.Revolver));
        }

        public void TestAimPrefsRoundTripAndRemap()
        {
            var a = new AimPrefs { HipSensitivity = 1.7f, AdsSensitivity = 0.4f, Assist = AssistLevel.High, Snap = false, AutoFire = true,
                                   InvertY = true, Crosshair = CrosshairStyle.Circle, CrosshairColour = 3, AdsToggle = true, RecoilShake = 0.5f,
                                   Gyro = true, HapticFire = false };
            a.Remap(CombatPadAction.Fire, AimPrefs.PadLT);   // swaps with Aim
            var b = AimPrefs.Decode(a.Encode());
            Check.Near(1.7, b.HipSensitivity, 1e-4);
            Check.Equal(AssistLevel.High, b.Assist);
            Check.False(b.Snap);
            Check.True(b.AutoFire && b.InvertY && b.AdsToggle && b.Gyro);
            Check.False(b.HapticFire);
            Check.Equal(CrosshairStyle.Circle, b.Crosshair);
            Check.Equal(3, b.CrosshairColour);
            Check.Equal(AimPrefs.PadLT, b.Pad[(int)CombatPadAction.Fire]);
            Check.Equal(AimPrefs.PadRT, b.Pad[(int)CombatPadAction.Aim]);
            var junk = AimPrefs.Decode("{\"hip\": 99, \"assist\": 42, \"pad\": [1]}");
            Check.Equal(AimPrefs.MaxSensitivity, junk.HipSensitivity);
            Check.Equal(AssistLevel.Medium, junk.Assist);
            Check.Equal(6, junk.Pad.Length);
            Check.Equal(AssistLevel.Medium, AimPrefs.Decode("not json").Assist);
        }

        public void TestRareCachesAreFixedAndOpenOnce()
        {
            var d = District.PortAurora;   // the anchors may lie on the wider state map: reachability is checked inside this grid only
            var a = RareCaches.All(d);
            var b = RareCaches.All(d);
            Check.Equal(5, a.Count);
            var weapons = new HashSet<WeaponID>();
            for (int i = 0; i < a.Count; i++)
            {
                Check.Equal(a[i].Position, b[i].Position, "deterministic");
                bool inside = a[i].Position.X >= 0 && a[i].Position.Y >= 0 && a[i].Position.X < d.Cols * d.TileSize && a[i].Position.Y < d.Rows * d.TileSize;
                if (inside) Check.False(d.Tile(a[i].Position).IsSolid(), a[i].Id + " is reachable");
                Check.True(Arms.Info(a[i].Weapon).IsRare);
                weapons.Add(a[i].Weapon);
            }
            Check.Equal(5, weapons.Count);
            var s = new CombatState();
            Check.Null(RareCaches.TryOpen(a, s, a[0].Position + new Vec2(500, 0)));
            var got = RareCaches.TryOpen(a, s, a[0].Position);
            Check.True(got != null && s.Owns(a[0].Weapon));
            Check.Null(RareCaches.TryOpen(a, s, a[0].Position), "only once");
        }
    }
}
