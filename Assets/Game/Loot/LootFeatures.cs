using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 loot and economy (phases 23-28), wired into the street loop through the partial hooks in GameFeatures.cs:
    /// breaking into mansions, houses, warehouses, stash houses and cabins (a room per visit: walk it, read the clue,
    /// crack the safe, search the glowing stash spots, trip the alarm if you guess); side jobs from texts and SideMission
    /// anchors; supercars parked in mansion drives and on the impound lot (deliver home: keep for papers &amp; plates or
    /// chop); junkyard wrecks towed home and rebuilt in stages; the watch missions (rumours, riddles, trails, vaults);
    /// the fence; and "keep it home": carried loot is only yours once stored at a home, which saves.
    /// Rules are in NeonCore/Loot; everything is saved in the "loot" round-9 block.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public enum LootPrompt { None, Enter, Junkyard, Impound, Fence, SideBoard, SideAct, Hideout, StoreHome, HomeStash, KeepSell, TowDeliver, RoomSpot }

        public LootState Loot9 => LootState.Of(Session.Progress);
        public LootPanels LootUi { get; private set; }
        public LootRoom LootRoomNow => lootRoom;
        public bool InLootRoom => lootRoom != null;
        public string LootSpot => lootSpot;
        public LootPrompt LootPromptNow => lootPrompt;
        public int LootPromptIndex => lootPromptIndex;
        public float AlarmLeft => alarmLeft;
        public bool AlarmRunning => alarmLeft >= 0f;
        public SideJob SideJobNow => sideJob;
        public int LootCarIndex(string anchorId) => lootCars.TryGetValue(anchorId, out int i) ? i : -1;
        public int TowTruckIndex => towTruck;
        public int TowWreckIndex => towWreck;
        public string LastLootNotice { get; private set; }
        public int LootLostEvents { get; private set; }
        bool LootFrozen => lootRoom != null || (LootUi != null && LootUi.IsOpen);

        Transform lootHolder;
        LootRoom lootRoom;
        Vector3 lootPos;
        float lootYaw, lootWalkSpeed;
        string lootSpot;
        LootPrompt lootPrompt;
        int lootPromptIndex = -1;
        AnchorKind lootPromptKind;
        float lootClock, lootSlowClock;
        float alarmLeft = -1f;
        Vec2 alarmAt;
        double lastCarry = -1;
        // Street loot cars: anchor id → street vehicle index.
        readonly Dictionary<string, int> lootCars = new Dictionary<string, int>();
        readonly List<string> lootCarKeys = new List<string>(8);
        readonly HashSet<string> keysFound = new HashSet<string>();
        readonly List<StashDef> stashScratch = new List<StashDef>(4);
        readonly List<SideJob> sideBoard = new List<SideJob>(3);
        readonly List<WatchDef> openWatches = new List<WatchDef>(2);
        readonly List<WreckOffer> wreckScratch = new List<WreckOffer>(3);
        readonly List<VehicleID> lotScratch = new List<VehicleID>(4);
        SideJob sideJob;
        int sideKillsAt;
        int sideBoardDay = -1;
        // Junkyard tow runs.
        TowHitch lootTow;
        int towTruck = -1, towWreck = -1;
        string towProject;
        // Impound raid.
        float raidNotice = -1f;
        bool raidOpen;
        int lastOwnedSlotDriven = -1;
        // Home display case (inside the life-sim home).
        GameObject homeCase;
        int homeCaseWatches = -1;
        string promptLabel;

        // Cached prompt labels and anchors (the street prompt runs four times a second without allocating).
        static readonly string[] SpotVerbs = { "READ THE CLUE", "OPEN THE SAFE", "OPEN THE VAULT", "LEAVE" };
        readonly Dictionary<(AnchorKind, int), string> labelCache = new Dictionary<(AnchorKind, int), string>();
        readonly Dictionary<AnchorKind, List<StateAnchor>> anchorCache = new Dictionary<AnchorKind, List<StateAnchor>>();
        readonly List<WatchMission> openMissions = new List<WatchMission>(2);
        float lootAnchorClock;

        List<StateAnchor> Anchors(AnchorKind kind)
        {
            if (!anchorCache.TryGetValue(kind, out var l)) anchorCache[kind] = l = StateAnchors.All(kind);
            return l;
        }

        int labelCacheLoc = -1;
        string PlaceLabel(AnchorKind kind, int index)
        {
            if (labelCacheLoc != Loc.Version) { labelCache.Clear(); labelCacheLoc = Loc.Version; }   // round 11: follows the language
            if (labelCache.TryGetValue((kind, index), out var s)) return s;
            var a = StateAnchors.Get(kind, index);
            switch (kind)
            {
                case AnchorKind.Warehouse: case AnchorKind.MountainCabin: s = Loc.F("GO INSIDE: {0}", a.Name.ToUpperInvariant()); break;
                case AnchorKind.Fence: s = Loc.F("SELL TO {0}", a.Name.ToUpperInvariant()); break;
                case AnchorKind.Junkyard: s = a.Name.ToUpperInvariant(); break;
                default: s = Loc.F("BREAK IN: {0}", a.Name.ToUpperInvariant()); break;
            }
            labelCache[(kind, index)] = s;
            return s;
        }

        /// <summary>The open watch missions (rebuilt once a second, only when the open set changes).</summary>
        void RefreshMissions(LootState s)
        {
            Watches.Open(s, openWatches);
            bool same = openMissions.Count == openWatches.Count;
            for (int i = 0; same && i < openWatches.Count; i++) same = openMissions[i].Watch == openWatches[i];
            if (same) return;
            openMissions.Clear();
            foreach (var w in openWatches) openMissions.Add(Watches.MissionFor(s, w));
        }

        partial void InitLoot()
        {
            LootLinks.Hook(this);
            LootState.NewSeed = () => (ulong)DateTime.UtcNow.Ticks ^ ((ulong)Session.Ux.ActiveSlot * 0x9E3779B97F4A7C15UL) ^ 0x5EEDUL;
            lootHolder = new GameObject("LootRooms").transform;
            lootHolder.SetParent(world, false);
            lootHolder.localPosition = new Vector3(0, -700f, 0);
            LootUi = new LootPanels(menus, this);
            lootTow = new TowHitch();
            foreach (var a in StateAnchors.All(AnchorKind.Junkyard)) MapPlaces.Register(PlaceKind.Garage, a.Name, a.Position, "Junkyard: wrecks to rebuild, parts, the chop crew.");
            foreach (var a in StateAnchors.All(AnchorKind.ImpoundLot)) MapPlaces.Register(PlaceKind.Garage, a.Name, a.Position, "Police impound: pay to get your car back. Or don't.");
            foreach (var a in StateAnchors.All(AnchorKind.Fence)) MapPlaces.Register(PlaceKind.Shop, a.Name, a.Position, "Buys watches, jewellery and art. No questions.");
            foreach (var a in StateAnchors.All(AnchorKind.SideMission)) MapPlaces.Register(PlaceKind.Job, "Side jobs: " + a.Name, a.Position, "Deliveries, retrievals, photo jobs, escorts, race wagers, debt collection.");
            AppUnlocks.Register("LOOT", (p, slot) => p.PlaytimeSeconds >= 120 || LootState.Of(p).Carried.Count > 0 || LootState.Of(p).SafesCracked > 0);
            foreach (var pre in new[] { "TEXT FROM", "RUMOUR", "RIDDLE", "SIDE JOB" }) NoticeRules.AddPrefix(pre, NoticeKind.Text, "LOOT");
        }

        partial void CloseLoot()
        {
            if (lootRoom != null) LeaveLootRoom(true);
            LootUi?.CloseSheet();
            LootUi?.ShowPrompt(null);
            DropSideJob(false);
            EndTow(false);
            ReleaseLootCars();
            alarmLeft = -1f;
            raidOpen = false;
            raidNotice = -1f;
        }

        partial void ResetLoot()
        {
            CloseLoot();
            lootCars.Clear();
            keysFound.Clear();
            if (homeCase != null) { UnityEngine.Object.Destroy(homeCase); homeCase = null; homeCaseWatches = -1; }
            sideBoardDay = -1;
            lastCarry = -1;
            anchorCache.Clear();
            labelCache.Clear();
            openMissions.Clear();
        }

        // MARK: Every frame

        partial void TickLoot(float dt)
        {
            if (LootUi == null) return;
            LootUi.Tick(dt);
            if (State != Mode.Playing || City == null) { LootUi.ShowPrompt(null); LootUi.Line(null); return; }
            if (lootRoom != null) { RoomTick(dt); return; }
            if (alarmLeft >= 0f && !Frozen) AlarmTick(dt);
            HomeCaseTick();
            if (Frozen) { LootUi.ShowPrompt(null); return; }
            lootClock -= dt;
            if (lootClock <= 0f) { lootClock = 0.25f; StreetPrompt(); }
            LootUi.ShowPrompt(lootPrompt == LootPrompt.None ? null : promptLabel);
            LootUi.Line(LootLine());
        }

        /// <summary>The small HUD line: an active side job, the alarm, what you're carrying.</summary>
        string LootLine()
        {
            if (sideJob != null && sideJob.Started && !sideJob.Finished && !sideJob.Failed)
            {
                int secs = sideJob.TimeLimit > 0 ? (int)Math.Ceiling(sideJob.TimeLeft) : -1;
                return LootUi.SideLine(sideJob.Current.Line, secs);
            }
            if (alarmLeft >= 0f) return LootUi.AlarmLine(Mathf.CeilToInt(alarmLeft));
            if (Racing) return null;   // round 11 integration: mid-race the carry note sat on top of the race banners
            var s = Loot9;
            if (s.Carried.Count > 0 || s.CarriedCar != null) return LootUi.CarryLine(s.CarriedValue + (s.CarriedCar is StolenCar c ? c.Value : 0), s.Carried.Count + (s.CarriedCar != null ? 1 : 0));
            if (towWreck >= 0) return LootUi.TowLine();
            return null;
        }

        // MARK: Only while the street runs

        partial void StreetTickLoot(float dt)
        {
            if (State != Mode.Playing || City == null) return;
            var s = Loot9;
            lootSlowClock -= dt;
            if (lootSlowClock <= 0f)
            {
                lootSlowClock = 1f;
                SlowLootTick(s);
            }
            if (lootTow.Hooked) lootTow.Step(City, dt);
            if (raidNotice >= 0f)
            {
                raidNotice -= dt;
                if (raidNotice < 0f) { var lot = StateAnchors.Get(AnchorKind.ImpoundLot); City.Pursuit.RaiseAlarm(Impound.RaidHeat(Impound.Entry.CutFence), lot.Position); Hud.Toast("IMPOUND ALARM: the lot is crawling with patrols", Ui.Danger); Haptics.Warning(); }
            }
            if (sideJob != null) SideTick(dt);
            if (City.CurrentVehicleIndex is int ci && ownedSlot.TryGetValue(ci, out int slot)) lastOwnedSlotDriven = slot;
            else if (City.CurrentVehicleIndex == null) lastOwnedSlotDriven = -1;
        }

        void SlowLootTick(LootState s)
        {
            double now = Session.Now;
            lootAnchorClock -= 1f;
            if (lootAnchorClock <= 0f) { lootAnchorClock = 5f; anchorCache.Clear(); }   // the map work may register anchors later
            RefreshMissions(s);
            if (Junkyards.Step(s, now) > 0) { Hud.Toast("GARAGE: a rebuild stage is finished (LOOT app)", Ui.Teal); Session.Save(); }
            // The day's side-job board, by text.
            int day = Events8.Day;
            if (day != sideBoardDay)
            {
                sideBoardDay = day;
                SideJobs.Board(s, day, sideBoard);
                if (s.SideBoardDay != day)
                {
                    s.SideBoardDay = day;
                    var j = sideBoard[0];
                    TextLoot($"TEXT FROM {j.Client.ToUpperInvariant()}: {j.Text.Substring(j.Client.Length + 2)}");
                }
            }
            // Watch rumours: announce each mission once, when it opens.
            foreach (var m in openMissions)
            {
                var w = m.Watch;
                string key = "intro." + w.Id;
                if (s.CluesRead.Contains(key)) continue;
                s.CluesRead.Add(key);
                TextLoot((w.Mission == WatchMissionKind.Riddle ? "RIDDLE: " : "RUMOUR: ") + m.Intro);
                if (w.Mission == WatchMissionKind.Rumour || w.Mission == WatchMissionKind.Vault)
                    try { News.Once(Session.Progress.Life, "watch." + w.Id, $"Collectors buzz over a missing {w.FullName}", m.Intro, "loot", Session.Now); } catch (Exception) { }
            }
            // Loot cars near the player: mansion drives, warehouses, the impound lot.
            KeepLootCars(s);
            // Carry load for the walk.
            double kg = s.CarriedWeight;
            if (Math.Abs(kg - lastCarry) > 0.01) { lastCarry = kg; LootLinks.CarryLoad(kg); }
            // A stolen car left far behind is just a street car again.
            if (s.CarriedCar is StolenCar sc && City.CurrentVehicleIndex != sc.Index && sc.Index >= 0 && sc.Index < City.Vehicles.Count
                && (City.Vehicles[sc.Index].State.Position - City.PlayerPosition).Length > 250 * Units.PointsPerMetre)
            {
                s.CarriedCar = null;
                Say9("Left the stolen car behind");
            }
        }

        void Say9(string line) => LastLootNotice = line;

        void TextLoot(string line)
        {
            Loot9.AddText(line);
            Notify(NoticeKind.Text, line, "LOOT", true);
            Say9(line);
        }

        // MARK: Street prompts

        static double Metres(Vec2 a, Vec2 b) => (a - b).Length / Units.PointsPerMetre;

        bool Near(AnchorKind kind, double metres, out int index)
        {
            index = -1;
            double best = metres;
            var at = City.PlayerPosition;
            var all = Anchors(kind);
            for (int i = 0; i < all.Count; i++)
            {
                double d = Metres(all[i].Position, at);
                if (d <= best) { best = d; index = i; }
            }
            return index >= 0;
        }

        void SetPrompt(LootPrompt p, int index, string label, AnchorKind kind = AnchorKind.House)
        {
            lootPrompt = p;
            lootPromptIndex = index;
            lootPromptKind = kind;
            promptLabel = label;
        }

        void StreetPrompt()
        {
            var s = Loot9;
            bool onFoot = City.IsOnFoot;
            var at = City.PlayerPosition;
            SetPrompt(LootPrompt.None, -1, null);
            // A side job's search / photo / talk leg.
            if (sideJob != null && sideJob.Started && sideJob.NeedsAction && sideJob.InReach(at))
            {
                var act = sideJob.Current.Action;
                SetPrompt(LootPrompt.SideAct, 0, act == LegAction.Photo ? "TAKE THE PHOTO" : act == LegAction.Talk ? "TALK HIM ROUND" : "SEARCH");
                return;
            }
            // Driving the stolen car, at home.
            if (s.CarriedCar is StolenCar car && City.CurrentVehicleIndex == car.Index && LootRules.HomeAt(Session.Progress, at) != null && City.CurrentVehicle.State.Speed < 60)
            { SetPrompt(LootPrompt.KeepSell, 0, "KEEP OR SELL IT"); return; }
            // Towing a wreck home.
            if (towWreck >= 0 && lootTow.Hooked && City.CurrentVehicleIndex == towTruck && LootRules.HomeAt(Session.Progress, at) != null)
            { SetPrompt(LootPrompt.TowDeliver, 0, "DROP THE WRECK IN YOUR GARAGE"); return; }
            if (onFoot)
            {
                // A watch mission's hidden spot.
                for (int k = 0; k < openMissions.Count; k++)
                {
                    var m = openMissions[k];
                    int step = Watches.StepOf(s, m.Watch);
                    if (step >= m.Steps.Count || m.Steps[step].Vault) continue;
                    var hide = Anchors(m.Steps[step].Place);
                    if (hide.Count == 0) continue;
                    int hi = ((m.Steps[step].Index % hide.Count) + hide.Count) % hide.Count;
                    if (Metres(hide[hi].Position, at) <= Watches.SearchRadiusMetres) { SetPrompt(LootPrompt.Hideout, k, "SEARCH THE SPOT"); return; }
                }
                // At home.
                if (LootRules.HomeAt(Session.Progress, at) is HomeID)
                {
                    if (s.Carried.Count > 0) { SetPrompt(LootPrompt.StoreHome, 0, "STORE YOUR LOOT"); return; }
                    if (s.Stored.Count > 0 || s.Rebuilds.Count > 0 || s.Impounded.Count > 0) SetPrompt(LootPrompt.HomeStash, 0, "YOUR STASH & GARAGE");
                }
                // Buildings to break into.
                for (int k = 0; k < Safes.Places.Length; k++)
                {
                    var kind = Safes.Places[k];
                    if (Near(kind, 9, out int bi)) { SetPrompt(LootPrompt.Enter, bi, PlaceLabel(kind, bi), kind); return; }
                }
                if (lootPrompt != LootPrompt.None) return;
                if (Near(AnchorKind.Fence, 10, out int fi)) { SetPrompt(LootPrompt.Fence, fi, PlaceLabel(AnchorKind.Fence, fi)); return; }
                if (sideJob == null && Near(AnchorKind.SideMission, 10, out int si)) { SetPrompt(LootPrompt.SideBoard, si, "SIDE JOBS"); return; }
            }
            if (Near(AnchorKind.Junkyard, 18, out int ji)) { SetPrompt(LootPrompt.Junkyard, ji, PlaceLabel(AnchorKind.Junkyard, ji)); return; }
            if (Near(AnchorKind.ImpoundLot, 18, out int ii)) { SetPrompt(LootPrompt.Impound, ii, "IMPOUND LOT"); return; }
        }

        /// <summary>The place prompt was tapped (or the controller's use button).</summary>
        public void UseLootPrompt()
        {
            var s = Loot9;
            switch (lootPrompt)
            {
                case LootPrompt.Enter: EnterLootRoom(lootPromptKind, lootPromptIndex); break;
                case LootPrompt.Junkyard: LootUi.OpenJunkyard(lootPromptIndex); break;
                case LootPrompt.Impound: LootUi.OpenImpound(); break;
                case LootPrompt.Fence: LootUi.OpenFence(); break;
                case LootPrompt.SideBoard: OpenPhone(PhoneUI.App.Loot); break;
                case LootPrompt.SideAct: SideAct(); break;
                case LootPrompt.Hideout: SearchHideout(); break;
                case LootPrompt.StoreHome: LootUi.OpenHome(StoreLoot()); break;
                case LootPrompt.HomeStash: LootUi.OpenHome(null); break;
                case LootPrompt.KeepSell: LootUi.OpenKeepSell(); break;
                case LootPrompt.TowDeliver: TowDelivered(); break;
                case LootPrompt.RoomSpot: UseRoomSpot(); break;
            }
        }

        // MARK: Phase 23-24: rooms

        /// <summary>Break into (or walk into) building `index` of `kind`: the street waits while you're inside.</summary>
        public bool EnterLootRoom(AnchorKind kind, int index)
        {
            if (State != Mode.Playing || lootRoom != null || City.CurrentVehicle != null || Indoors) return false;
            var s = Loot9;
            double now = Session.Now;
            Safes.Restock(s, Safes.IdOf(kind, index), now);
            var safe = Safes.For(s, kind, index);
            Stashes.In(s, kind, index, stashScratch);
            var vault = kind == AnchorKind.Mansion ? Watches.VaultAt(s, index) : null;
            lootRoom = LootRooms.Build(lootHolder, kind, index, safe, vault, stashScratch);
            if (kind == AnchorKind.MountainCabin && s.CluesRead.Add("visit/" + Safes.IdOf(kind, index)))
            {
                // Round 9 integration: first visit to a cabin (kept in the saved CluesRead set under "visit/").
                int seen = 0;
                foreach (var c in s.CluesRead) if (c.StartsWith("visit/safe.mountaincabin.", System.StringComparison.Ordinal)) seen++;
                NeonGateway.GameCenterHooks.Cabins(seen, StateAnchors.Count(AnchorKind.MountainCabin));
            }
            lootRoom.Root.transform.localPosition = new Vector3(((int)kind) * 40f, 0, 0);
            if (Safes.IsOpen(s, safe, now) && lootRoom.SafeDoor != null) OpenDoor(lootRoom.SafeDoor, kind == AnchorKind.Mansion);
            lootPos = lootRoom.Spawn;
            lootYaw = 0f;
            lootSpot = null;
            Controls.SetVisible(true);
            Hud.SetVisible(false);
            Hud.Caption("[Door creaks]");
            Audio.MenuCue(Cue.Door);
            if (player?.Animator != null) player.Animator.Ground = null;
            var name = StateAnchors.Get(kind, index).Name;
            LootUi.EnterRoom(name);
            Camera.Snap();
            Say9("Inside " + name);
            return true;
        }

        public void LeaveLootRoom(bool quiet = false)
        {
            if (lootRoom == null) return;
            var at = StateAnchors.Get(lootRoom.Place, lootRoom.AnchorIndex);
            LootRooms.Destroy(lootRoom);
            lootRoom = null;
            lootSpot = null;
            LootUi.LeaveRoom();
            if (player?.Animator != null) player.Animator.Ground = HumanView.GroundHeight;
            if (quiet) return;
            Hud.SetVisible(true);
            Controls.SetVisible(true);
            // Out on the street a few metres from the door.
            City.Teleport(at.Position + new Vec2(0, -3 * Units.PointsPerMetre), -Math.PI / 2);
            Camera.Snap();
            Hud.Caption("[Door]");
        }

        static void OpenDoor(Transform door, bool wall) => door.localRotation = Quaternion.Euler(0, wall ? -100f : 100f, 0);

        void RoomTick(float dt)
        {
            if (alarmLeft >= 0f) AlarmTick(dt);
            if (lootRoom == null) return;
            if (LootUi.IsOpen || Phone.IsOpen || Pause.IsOpen) { LootUi.ShowPrompt(null); return; }
            // Walk: the stick (or keys) moves the player in the room, the camera follows behind.
            var stick = Controls.Stick + keys + Pad.Move;
            if (stick.sqrMagnitude > 1f) stick.Normalize();
            var camF = Camera.Cam.transform.forward; camF.y = 0;
            if (camF.sqrMagnitude < 1e-4f) camF = Vector3.forward;
            camF.Normalize();
            var camR = new Vector3(camF.z, 0, -camF.x);
            var worldMove = camR * stick.x + camF * stick.y;
            var localMove = lootRoom.Root.transform.InverseTransformDirection(worldMove);
            float speed = 1.6f * Mathf.Clamp01(stick.magnitude);
            lootWalkSpeed = speed;
            if (speed > 0.05f)
            {
                lootPos += localMove.normalized * speed * dt;
                lootYaw = Mathf.MoveTowardsAngle(lootYaw, Mathf.Atan2(localMove.x, localMove.z) * Mathf.Rad2Deg, 540f * dt);
            }
            var b = lootRoom.Inside;
            lootPos.x = Mathf.Clamp(lootPos.x, b.min.x, b.max.x);
            lootPos.z = Mathf.Clamp(lootPos.z, b.min.z, b.max.z);
            lootPos.y = 0;
            UpdateRoomFocus(dt);
            LootUi.ShowPrompt(lootSpot != null ? promptLabel : null);
            LootUi.Line(alarmLeft >= 0f ? LootUi.AlarmLine(Mathf.CeilToInt(alarmLeft)) : null);
        }

        /// <summary>Which thing the player is close to and facing; the stash glows; the prompt label.</summary>
        void UpdateRoomFocus(float dt)
        {
            var s = Loot9;
            double now = Session.Now;
            var fwd = new Vector3(Mathf.Sin(lootYaw * Mathf.Deg2Rad), 0, Mathf.Cos(lootYaw * Mathf.Deg2Rad));
            string best = null;
            float bestScore = 0f;
            for (int i = 0; i < lootRoom.Spots.Count; i++)
            {
                string spot = lootRoom.Spots[i];
                var tg = lootRoom.Target[spot];
                var d = tg - lootPos; d.y = 0;
                float dist = d.magnitude;
                float cos = dist > 0.01f ? Vector3.Dot(fwd, d / dist) : 1f;
                if (spot.StartsWith("stash", StringComparison.Ordinal))
                {
                    int k = spot[5] - '0';
                    bool there = k < lootRoom.Stashes.Count && Stashes.Available(s, lootRoom.Stashes[k], now);
                    float glow = there ? (float)Stashes.Glow(dist, cos) : 0f;
                    var mat = lootRoom.Glows[k];
                    var col = mat.color;
                    col.a = Mathf.MoveTowards(col.a, glow, dt * 2f);
                    mat.color = col;
                    if (!there || dist > Stashes.SearchMetres + 0.6f || cos < 0.6f) continue;
                }
                else if (dist > 1.9f || cos < 0.55f) continue;
                float score = cos / (0.5f + dist);
                if (score > bestScore) { bestScore = score; best = spot; }
            }
            if (!ReferenceEquals(best, lootSpot))
            {
                lootSpot = best;
                promptLabel = best == null ? null : RoomLabel(best);
                lootPrompt = best == null ? LootPrompt.None : LootPrompt.RoomSpot;
            }
        }

        string RoomLabel(string spot)
        {
            if (spot == "exit") return SpotVerbs[3];
            if (spot == "safe") return SpotVerbs[1];
            if (spot == "vault") return SpotVerbs[2];
            if (spot == "clue" || spot == "clue2")
                switch ((spot == "clue" ? lootRoom.Safe : lootRoom.Vault).Clue)
                {
                    case ClueKind.Note: return "READ THE NOTE";
                    case ClueKind.StickyNote: return "LOOK UNDER THE LAMP";
                    case ClueKind.PhotoBack: return "TURN THE PHOTO OVER";
                    case ClueKind.Calendar: return "LOOK AT THE CALENDAR";
                    case ClueKind.Painting: return "LOOK AT THE PAINTING";
                    default: return "LOOK AT THE BOOKS";
                }
            int k = spot[5] - '0';
            return Stashes.Verb(lootRoom.Stashes[k].Spot);
        }

        void UseRoomSpot()
        {
            if (lootRoom == null || lootSpot == null) return;
            var s = Loot9;
            switch (lootSpot)
            {
                case "exit": LeaveLootRoom(); break;
                case "clue":
                    s.CluesRead.Add(lootRoom.Safe.ClueKey);
                    LootUi.OpenClue(lootRoom.Safe, lootRoom.ClueTexture);
                    Haptics.Selection();
                    break;
                case "safe":
                    if (Safes.IsOpen(s, lootRoom.Safe, Session.Now)) { LootUi.Banner("Empty. Someone got here first (it'll be restocked).", Ui.Dim); break; }
                    LootUi.OpenSafe(lootRoom.Safe, false);
                    break;
                case "clue2":
                    s.CluesRead.Add(lootRoom.Vault.ClueKey);
                    LootUi.OpenClue(lootRoom.Vault, lootRoom.VaultClueTexture);
                    Haptics.Selection();
                    break;
                case "vault":
                    if (lootRoom.VaultMission != null && Watches.Done(s, lootRoom.VaultMission.Watch)) { LootUi.Banner("The vault's empty now.", Ui.Dim); break; }
                    LootUi.OpenSafe(lootRoom.Vault, true);
                    break;
                default:
                {
                    int k = lootSpot[5] - '0';
                    var d = lootRoom.Stashes[k];
                    int cash = Stashes.Take(s, d, Session.Now);
                    if (cash > 0)
                    {
                        LootUi.Banner(Loc.F("+{0} {1}: carry it home", Ui.Credits(cash), Stashes.Name(d.Spot)), Ui.Gold);
                        Audio.MenuCue(Cue.Pickup);
                        Haptics.Success();
                        Hud.Caption("[Rustle - cash found]");
                        NeonGateway.GameCenterHooks.StashFound(cash);
                    }
                    lootSpot = null;
                    break;
                }
            }
        }

        /// <summary>The safe sheet's ENTER. Returns the result (the sheet shows it).</summary>
        public SafeTry TrySafe(SafeDef safe, string entry, bool vault)
        {
            var s = Loot9;
            var r = Safes.Try(s, safe, entry, Session.Now);
            switch (r)
            {
                case SafeTry.Opened:
                {
                    int cash = Safes.Loot(s, safe);
                    if (vault && lootRoom?.VaultMission != null) Watches.VaultOpened(s, lootRoom.VaultMission);
                    var c = safe.Contents;
                    if (c.CarKeys && lootRoom != null) keysFound.Add(StateAnchors.Get(lootRoom.Place, lootRoom.AnchorIndex).Id);
                    string weapon = c.Weapon ? LootHooks.RareWeapon?.Invoke(Session.Progress, Safes.Mix(s.Seed, safe.Id, safe.Round)) : null;
                    if (c.Weapon && weapon == null && cash > 0) Say9("A gun case, empty");
                    if (lootRoom != null) { var door = vault ? lootRoom.VaultDoor : lootRoom.SafeDoor; if (door != null) OpenDoor(door, lootRoom.Place == AnchorKind.Mansion || vault); }
                    Audio.MenuCue(Cue.Success);
                    Haptics.Impact(0.8f, HapticCategory.Events);
                    Hud.Caption("[Safe clicks open]");
                    LootUi.Banner(SafeHaul(safe, cash, weapon), Ui.Gold, 4.5f);
                    break;
                }
                case SafeTry.Wrong:
                    Audio.MenuCue(Cue.Failure);
                    Haptics.Failure();
                    Hud.Caption("[Buzz]");
                    break;
                case SafeTry.Alarm:
                    Audio.MenuCue(Cue.Spotted);
                    Haptics.Warning();
                    Hud.Caption("[Alarm ringing]");
                    var a = lootRoom != null ? StateAnchors.Get(lootRoom.Place, lootRoom.AnchorIndex) : default;
                    StartAlarm(lootRoom != null ? a.Position : City.PlayerPosition);
                    break;
            }
            return r;
        }

        static string SafeHaul(SafeDef safe, int cash, string weapon)
        {
            var c = safe.Contents;
            var parts = new List<string>(4);
            if (cash > 0) parts.Add(Ui.Credits(cash));
            foreach (var it in c.Items) parts.Add(it.Name);
            if (c.WatchId != null && Watches.Find(c.WatchId) is WatchDef w) parts.Add("the " + w.FullName);
            if (weapon != null) parts.Add(weapon);
            if (c.CarKeys) parts.Add("car keys");
            return "OPEN: " + string.Join(", ", parts) + ". Get it home.";
        }

        void StartAlarm(Vec2 at)
        {
            alarmAt = at;
            alarmLeft = (float)Safes.AlarmDelay;
            Say9("Alarm tripped");
        }

        void AlarmTick(float dt)
        {
            alarmLeft -= dt;
            if (alarmLeft > 0f) return;
            alarmLeft = -1f;
            if (lootRoom != null) { LootUi.CloseSheet(); LeaveLootRoom(); Hud.Toast("POLICE ARE OUTSIDE: the alarm brought them", Ui.Danger); }
            City.Pursuit.RaiseAlarm(Safes.AlarmHeat, alarmAt);
            Haptics.Warning();
        }

        // MARK: Poses (Sync calls this before the life sim's)

        /// <summary>True when the loot room posed the player and the camera this frame.</summary>
        bool PoseLoot(float realDt)
        {
            if (lootRoom == null) return false;
            var at = lootRoom.World(lootPos);
            float yaw = lootRoom.Root.transform.eulerAngles.y + lootYaw;
            player.AirLift = 0;
            player.Tilt = Quaternion.identity;
            player.Pose(at, yaw, lootWalkSpeed, lootWalkSpeed > 0.1f ? HumanMotion.Walk : HumanMotion.Stand, realDt);
            // Over the shoulder, kept inside the room.
            var back = Quaternion.Euler(0, yaw, 0) * Vector3.back;
            var from = at + back * 2.1f + Vector3.up * 1.75f + Quaternion.Euler(0, yaw, 0) * Vector3.right * 0.35f;
            var inside = lootRoom.Inside;
            var lf = lootRoom.Local(from);
            lf.x = Mathf.Clamp(lf.x, inside.min.x + 0.1f, inside.max.x - 0.1f);
            lf.z = Mathf.Clamp(lf.z, inside.min.z - 0.3f, inside.max.z + 0.3f);
            lf.y = Mathf.Clamp(lf.y, 0.6f, LootRooms.H - 0.2f);
            from = lootRoom.World(lf);
            var look = at + Vector3.up * 1.2f + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 1.4f;
            Camera.Cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(look - from));
            Camera.Cam.fieldOfView = 62f;
            return true;
        }

        // MARK: Phase 24: side jobs

        public List<SideJob> SideBoardNow()
        {
            SideJobs.Board(Loot9, Events8.Day, sideBoard);
            return sideBoard;
        }

        public string AcceptSideJob(SideJob job)
        {
            if (sideJob != null) return "Finish (or drop) the side job you're on first.";
            if (Missions.Active) return "Finish your job first.";
            double hull = City.CurrentVehicle?.Damage ?? 0;
            if (!job.Start(Session.Progress, hull, Session.Now)) return $"You need {Ui.Credits(job.Wager)} to cover the wager.";
            sideJob = job;
            sideKillsAt = LootLinks.Kills(Session.Progress);
            SetWaypoint(job.Current.At);
            Hud.Toast("SIDE JOB: " + job.Title, Ui.Teal);
            Say9("Side job: " + job.Title);
            return "On it: " + job.Current.Line + ".";
        }

        public void DropSideJob(bool say = true)
        {
            if (sideJob == null) return;
            sideJob = null;
            if (say) Hud.Toast("Side job dropped", Ui.Dim);
        }

        void SideTick(float dt)
        {
            var j = sideJob;
            int kills = LootLinks.Kills(Session.Progress);
            int newKills = kills - sideKillsAt;
            sideKillsAt = kills;
            var car = City.CurrentVehicle;
            var r = j.Step(dt, City.PlayerPosition, car != null, car?.Damage ?? 0, newKills);
            SideResult(r);
        }

        void SideAct()
        {
            if (sideJob == null) return;
            var r = sideJob.Act(City.PlayerPosition);
            if (r != SideStep.Running) { Audio.MenuCue(Cue.Checkpoint); Haptics.Selection(); }
            SideResult(r);
        }

        void SideResult(SideStep r)
        {
            var j = sideJob;
            if (j == null) return;
            switch (r)
            {
                case SideStep.LegDone:
                    SetWaypoint(j.Current.At);
                    Hud.Toast(j.Current.Line, Ui.Teal);
                    break;
                case SideStep.Done:
                {
                    int paid = j.Collect(Session.Progress, Loot9, Session.Now);
                    Loot9.SideSerial++;
                    sideJob = null;
                    ClearWaypoint();
                    Audio.MenuCue(Cue.Cash);
                    Haptics.Success();
                    LootUi.Banner(Loc.F("SIDE JOB DONE  +{0}", Ui.Credits(paid)), Ui.Gold);
                    Session.Save();
                    Say9("Side job paid " + paid);
                    break;
                }
                case SideStep.Failed:
                    LootUi.Banner(Loc.F("SIDE JOB FAILED: {0}", Loc.Toast(j.FailReason)), Ui.Danger);
                    Audio.MenuCue(Cue.Failure);
                    sideJob = null;
                    ClearWaypoint();
                    Say9("Side job failed: " + j.FailReason);
                    break;
            }
        }

        // MARK: Phase 25: loot cars in drives and on the impound lot

        static readonly AnchorKind[] CarPlaces = { AnchorKind.Mansion, AnchorKind.Warehouse };

        void KeepLootCars(LootState s)
        {
            var at = City.PlayerPosition;
            double now = Session.Now;
            int week = Events8.Day / 7;
            // Mansion drives (and warehouses): one exotic each, back a while after it's taken.
            foreach (var kind in CarPlaces)
            {
                var all = Anchors(kind);
                for (int i = 0; i < all.Count; i++)
                {
                    var a = all[i];
                    bool near = Metres(a.Position, at) < 220;
                    bool had = lootCars.TryGetValue(a.Id, out int idx);
                    if (near && !had)
                    {
                        string takenKey = "car." + a.Id;
                        if (s.StashTaken.TryGetValue(takenKey, out double t) && now - t < Stashes.RespawnSeconds * 2) continue;
                        var ex = CarDeals.Exotics;
                        var model = ex[(int)(Safes.Mix(s.Seed, takenKey, week) % (ulong)ex.Count)];
                        var spot = a.Position + new Vec2(6 * Units.PointsPerMetre, -4 * Units.PointsPerMetre);
                        idx = City.ParkVehicle(model, spot, a.Heading + Math.PI / 2);
                        City.Vehicles[idx].Owned = keysFound.Contains(a.Id);   // with the keys, it isn't theft
                        lootCars[a.Id] = idx;
                    }
                    else if (!near && had && City.CurrentVehicleIndex != idx && !(s.CarriedCar is StolenCar sc && sc.Index == idx))
                    {
                        if (idx < City.Vehicles.Count && !City.Vehicles[idx].Retired) City.RetireVehicle(idx);
                        lootCars.Remove(a.Id);
                    }
                }
            }
            // The impound lot's seized cars.
            var lotA = StateAnchors.Get(AnchorKind.ImpoundLot);
            bool lotNear = Metres(lotA.Position, at) < 220;
            if (lotNear && !lootCars.ContainsKey("impound.0"))
            {
                Impound.Lot(s, week, lotScratch);
                for (int i = 0; i < lotScratch.Count; i++)
                {
                    var spot = lotA.Position + new Vec2((-9 + i * 6) * Units.PointsPerMetre, 8 * Units.PointsPerMetre);
                    int idx = City.ParkVehicle(lotScratch[i], spot, Math.PI / 2);
                    City.Vehicles[idx].Owned = false;
                    lootCars["impound." + i] = idx;
                }
            }
            else if (!lotNear && lootCars.ContainsKey("impound.0")) ReleaseLootCars("impound.");
        }

        void ReleaseLootCars(string prefix = null)
        {
            lootCarKeys.Clear();
            foreach (var kv in lootCars) if (prefix == null || kv.Key.StartsWith(prefix, StringComparison.Ordinal)) lootCarKeys.Add(kv.Key);
            var s = Session != null ? Loot9 : null;
            foreach (var k in lootCarKeys)
            {
                int idx = lootCars[k];
                bool carried = s?.CarriedCar is StolenCar sc && sc.Index == idx;
                if (City != null && idx < City.Vehicles.Count && City.CurrentVehicleIndex != idx && !carried && !City.Vehicles[idx].Retired) City.RetireVehicle(idx);
                lootCars.Remove(k);
            }
        }

        string LootCarSource(int index)
        {
            foreach (var kv in lootCars) if (kv.Value == index) return kv.Key;
            return null;
        }

        /// <summary>Called after each street step with its events (GameFeatures.AfterStep).</summary>
        partial void StepLoot(List<CityEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case CityEventKind.Entered:
                    {
                        var src = LootCarSource(e.Id);
                        if (src == null) break;
                        var s = Loot9;
                        if (s.CarriedCar is StolenCar have && have.Index == e.Id) break;
                        var model = City.Vehicles[e.Id].Model;
                        bool impound = src.StartsWith("impound.", StringComparison.Ordinal);
                        string source = impound ? "impoundlot.0" : src;
                        s.CarriedCar = new StolenCar(model, source, CarDeals.ValueOf(model), e.Id);
                        if (impound)
                        {
                            s.ImpoundRaids++;
                            if (!raidOpen) City.Pursuit.RaiseAlarm(Impound.RaidHeat(Impound.Entry.Smash), City.PlayerPosition);
                            else City.Pursuit.RaiseAlarm(Impound.RaidHeat(Impound.Entry.CutFence), City.PlayerPosition);
                            raidOpen = false;
                            raidNotice = -1f;
                            Hud.Toast("YOU'RE DRIVING OUT OF THE IMPOUND: every patrol in the city wants it back", Ui.Danger);
                        }
                        else if (!keysFound.Contains(src))
                        {
                            City.Pursuit.RaiseAlarm(28, City.PlayerPosition);
                            Hud.Toast($"CAR ALARM: the {model.Spec().DisplayName}. Get it to your garage.", Ui.Sunset);
                        }
                        else Hud.Toast($"You had the keys: the {model.Spec().DisplayName} starts quietly. Get it home.", Ui.Teal);
                        StateAnchors_MarkTaken(src);
                        Say9("Took the " + model.Spec().DisplayName);
                        break;
                    }
                    case CityEventKind.Busted:
                        if (lastOwnedSlotDriven > 0)
                        {
                            var p = Session.Progress;
                            var model = lastOwnedSlotDriven < p.Garage.Count ? p.Garage[lastOwnedSlotDriven].Model : VehicleID.Vesper;
                            if (City.CurrentVehicleIndex is int ci && ownedSlot.ContainsKey(ci)) { City.RetireVehicle(ci); ownedSlot.Remove(ci); }
                            if (Impound.Seize(p, Loot9, lastOwnedSlotDriven))
                            {
                                Hud.Toast($"Your {model.Spec().DisplayName} was impounded: release it at the lot", Ui.Danger);
                                RetireOwnedCars(-1);
                            }
                            lastOwnedSlotDriven = -1;
                        }
                        LootLost(true);
                        break;
                    case CityEventKind.KnockedOut:
                        LootLost(false);
                        break;
                }
            }
        }

        void StateAnchors_MarkTaken(string src)
        {
            if (src.StartsWith("impound.", StringComparison.Ordinal)) return;
            Loot9.StashTaken["car." + src] = Session.Now;
        }

        /// <summary>Killed or busted (the combat side's event, or the street's): carried loot is gone.</summary>
        public void LootLost(bool busted)
        {
            if (Session == null) return;
            var s = Loot9;
            if (s.Carried.Count == 0 && s.CarriedCar == null) { DropSideJob(false); return; }
            int lost = LootRules.LoseCarried(s);
            LootLostEvents++;
            lastCarry = -1;
            DropSideJob(false);
            if (lost > 0) Hud.Toast($"{(busted ? "SEIZED" : "LOST")}: the loot you were carrying ({Ui.Credits(lost)})", Ui.Danger);
            Say9("Carried loot lost: " + lost);
        }

        // MARK: Phase 25: keep or sell

        public string KeepStolenCar()
        {
            var s = Loot9;
            if (!(s.CarriedCar is StolenCar car)) return "No stolen car delivered.";
            var r = CarDeals.Keep(Session.Progress, s, Session.Now);
            if (r == CarDeals.Refusal.NotEnoughCredits) return $"You're {Ui.Credits(CarDeals.Shortfall(Session.Progress, s))} short. Sell something below to make it up.";
            if (r == CarDeals.Refusal.GarageFull) return "Your garage is full: sell one of your cars first.";
            if (r != null) return "Nothing to keep.";
            // The car on the street becomes one of yours.
            int slot = Session.Progress.Garage.Count - 1;
            if (car.Index >= 0 && car.Index < City.Vehicles.Count) { ownedSlot[car.Index] = slot; City.Vehicles[car.Index].Owned = true; PrepareOwned(car.Index); }
            RemoveLootCarIndex(car.Index);
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            return $"Papers and plates done: the {car.Model.Spec().DisplayName} is yours.";
        }

        public string SellStolenCar()
        {
            var s = Loot9;
            if (!(s.CarriedCar is StolenCar car)) return "No stolen car delivered.";
            int paid = CarDeals.Sell(Session.Progress, s, Session.Now) ?? 0;
            if (car.Index >= 0 && car.Index < City.Vehicles.Count) City.RetireVehicle(car.Index);
            RemoveLootCarIndex(car.Index);
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            Camera.Snap();
            return $"The chop crew took the {car.Model.Spec().DisplayName}: +{Ui.Credits(paid)}.";
        }

        void RemoveLootCarIndex(int idx)
        {
            var key = LootCarSource(idx);
            if (key != null) lootCars.Remove(key);
        }

        public string SellOwnCar(int slot)
        {
            if (slot <= 0 || slot >= Session.Progress.Garage.Count) return "Can't sell that one.";
            var model = Session.Progress.Garage[slot].Model;
            RetireOwnedCars(City.CurrentVehicleIndex ?? -1);
            var v = CarDeals.SellOwned(Session.Progress, slot, Session.Now);
            if (v == null) return "Can't sell that one.";
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            return $"Sold your {model.Spec().DisplayName} for {Ui.Credits(v.Value)}.";
        }

        // MARK: Phase 28: store at home

        /// <summary>Stores everything carried at the home you're at, then saves. Returns what was stored.</summary>
        public StoreResult StoreLoot()
        {
            var s = Loot9;
            var r = LootRules.StoreAll(Session.Progress, s, Session.Now);
            Session.Save();
            lastCarry = -1;
            if (r.Total > 0)
            {
                Audio.MenuCue(Cue.Cash);
                Haptics.Success();
                Hud.Toast($"STORED AT HOME AND SAVED: {(r.Watches > 0 ? r.Watches + " watch" + (r.Watches > 1 ? "es, " : ", ") : "")}{(r.Items + r.Packages > 0 ? r.Items + r.Packages + " item(s), " : "")}{Ui.Credits(r.Cash)} cash", Ui.Gold);
            }
            if (homeCase != null) homeCaseWatches = -1;   // rebuild the display case
            Say9("Stored at home");
            return r;
        }

        public string SellToFence(int index, bool carried)
        {
            var s = Loot9;
            var list = carried ? s.Carried : s.Stored;
            if (index < 0 || index >= list.Count) return "Nothing there.";
            var name = list[index].Name;
            var pay = Fence.Sell(Session.Progress, s, index, carried, Session.Now);
            if (pay == null) return "The fence doesn't take that.";
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            if (homeCase != null) homeCaseWatches = -1;
            return $"Sold {name} for {Ui.Credits(pay.Value)}.";
        }

        /// <summary>The watch case and cash safe in the life-sim home's living room (built when you're in, kept current).</summary>
        void HomeCaseTick()
        {
            bool home = Indoors && RoomKind == InteriorKind.Home && room?.Root != null;
            if (!home) { if (homeCase != null && homeCase.activeSelf) homeCase.SetActive(false); return; }
            var s = Loot9;
            int n = s.StoredCount(LootKind.Watch);
            if (homeCase == null || homeCaseWatches != n || homeCase.transform.parent != room.Root.transform)
            {
                if (homeCase != null) UnityEngine.Object.Destroy(homeCase);
                homeCase = LootRooms.WatchCase(room.Root.transform, s);
                // Against the right wall of the living room, front of the kitchen, facing into the room.
                homeCase.transform.localPosition = new Vector3(Interiors.Size(InteriorKind.Home).x * 0.5f - 0.35f, 0, 1.6f);
                homeCase.transform.localRotation = Quaternion.Euler(0, -90f, 0);
                homeCaseWatches = n;
            }
            if (!homeCase.activeSelf) homeCase.SetActive(true);
        }

        // MARK: Phase 26: junkyard, tow, rebuild, impound

        public List<WreckOffer> WrecksAt(int yard)
        {
            Junkyards.Wrecks(Loot9, yard, Events8.Day / 7, wreckScratch);
            return wreckScratch;
        }

        public string BuyWreck(WreckOffer w)
        {
            var r = Junkyards.Buy(Session.Progress, Loot9, w, Session.Now);
            if (r == Junkyards.Refusal.NotEnoughCredits) return $"You need {Ui.Credits(w.Price)}.";
            if (r == Junkyards.Refusal.TooManyProjects) return $"Your garage can only hold {Junkyards.MaxProjects} projects.";
            if (r != null) return "Already yours.";
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            return $"The {w.Model.Spec().DisplayName} wreck is yours. TOW IT HOME to start the rebuild.";
        }

        /// <summary>Puts the player in a tow truck at the yard with the wreck hooked behind; deliver it to a home.</summary>
        public string StartTow(string projectId, int yard)
        {
            var s = Loot9;
            RebuildProject proj = null;
            foreach (var r in s.Rebuilds) if (r.Id == projectId) proj = r;
            if (proj == null || proj.AtHome) return "Nothing to tow.";
            if (towWreck >= 0) return "You're already towing one.";
            LootUi.CloseSheet();
            var a = StateAnchors.Get(AnchorKind.Junkyard, yard);
            var spot = a.Position + new Vec2(0, -10 * Units.PointsPerMetre);
            // The wreck first (behind), then the truck in front of it, facing away.
            double heading = Math.PI / 2;
            var dir = new Vec2(Math.Cos(heading), Math.Sin(heading));
            towWreck = City.ParkVehicle(proj.Model, spot, heading);
            var wreck = City.Vehicles[towWreck];
            wreck.Damage = Math.Max(0, wreck.Spec.MaxIntegrity - 2);
            wreck.Dirt = 1;
            var dmg = new DamageState();
            for (int k = 0; k < 6; k++) dmg.AddImpact((k % 2 == 0 ? -1 : 1) * 0.8, 0.5, -1.5 + k * 0.6, 0.9, 2.2);
            damageOf[towWreck] = dmg;
            towTruck = City.LendVehicle(VehicleID.TowTruck, spot + dir * (TowHitch.TowPointBack(TowKind.WheelLift) + TowHitch.BarLength(TowKind.WheelLift)), heading);
            towProject = proj.Id;
            int hooked = lootTow.Hook(City, towTruck);
            if (hooked < 0) { EndTow(false); return "The wreck wouldn't hook up. Try again."; }
            var home = HomeNow;
            lootTow.SetDestination(Homes.Parking(home, City.District), LootRules.HomeMetres * Units.PointsPerMetre, home.Spec().Name);
            SetWaypoint(Homes.Parking(home, City.District));
            Camera.Snap();
            Hud.Toast($"TOW IT HOME: the {proj.Model.Spec().DisplayName} wreck to the {home.Spec().Name}", Ui.Teal);
            return null;
        }

        /// <summary>At home with the wreck in tow: let it down in the garage.</summary>
        public bool TowDelivered()
        {
            if (towProject == null || LootRules.HomeAt(Session.Progress, City.PlayerPosition) == null) return false;
            var s = Loot9;
            if (lootTow.Hooked) lootTow.Unhook(City);
            Junkyards.Delivered(s, towProject);
            Session.Save();
            LootUi.Banner("WRECK DELIVERED: start the rebuild from your stash or the LOOT app", Ui.Teal);
            Audio.MenuCue(Cue.Checkpoint);
            EndTow(true);
            ClearWaypoint();
            return true;
        }

        void EndTow(bool say)
        {
            if (lootTow != null && lootTow.Hooked && City != null) lootTow.Unhook(City);
            lootTow?.ClearDestination();
            if (City != null)
            {
                if (towWreck >= 0 && towWreck < City.Vehicles.Count) { City.RetireVehicle(towWreck); damageOf.Remove(towWreck); }
                if (towTruck >= 0 && towTruck < City.Vehicles.Count) City.RetireVehicle(towTruck);
            }
            towWreck = towTruck = -1;
            towProject = null;
            if (say) Camera.Snap();
        }

        public string StartRebuildStage(RebuildProject r, bool delivered)
        {
            var res = Junkyards.StartStage(Session.Progress, r, Session.Now, delivered);
            if (res == Junkyards.Refusal.NotEnoughCredits) return $"Parts cost {Ui.Credits(Junkyards.PartsCost(r.Model, r.Stage, delivered))}.";
            if (res == Junkyards.Refusal.NotHome) return "Tow it home first.";
            if (res == Junkyards.Refusal.Busy) return "The crew's still on the last stage.";
            if (res != null) return "It's finished.";
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            return $"{Junkyards.PartsName(r.Stage)} fitted: {Junkyards.StageName(r.Stage).ToLowerInvariant()} work takes {Junkyards.StageSeconds[(int)r.Stage] / 60:0} min of play.";
        }

        public string FinishRebuild(RebuildProject r, bool keep)
        {
            var res = keep ? Junkyards.KeepFinished(Session.Progress, Loot9, r) : Junkyards.SellFinished(Session.Progress, Loot9, r, Session.Now);
            if (res == Junkyards.Refusal.GarageFull) return "Your garage is full.";
            if (res != null) return "Not finished yet.";
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            Haptics.Success();
            return keep ? $"The rebuilt {r.Model.Spec().DisplayName} is in your garage." : $"Sold the rebuilt {r.Model.Spec().DisplayName} for {Ui.Credits(Junkyards.RebuiltValue(r.Model))}.";
        }

        public string ReleaseImpounded(int index)
        {
            var r = Impound.Release(Session.Progress, Loot9, index, Session.Now);
            if (r == Impound.Refusal.NotEnoughCredits) return "Not enough cash for the fee.";
            if (r == Impound.Refusal.GarageFull) return "Your garage is full.";
            if (r != null) return "Nothing to release.";
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            return "Released: it's back in your garage.";
        }

        /// <summary>Cut the impound fence: you're in quietly, for a few seconds.</summary>
        public string CutImpoundFence()
        {
            raidOpen = true;
            raidNotice = (float)Impound.NoticeDelay(Impound.Entry.CutFence);
            LootUi.CloseSheet();
            Hud.Caption("[Bolt cutters]");
            Haptics.Impact(0.4f, HapticCategory.Events);
            return "Fence cut. Pick a car and go - they'll notice in seconds.";
        }

        // MARK: Phase 27: watch hideouts

        void SearchHideout()
        {
            var s = Loot9;
            if (lootPromptIndex < 0 || lootPromptIndex >= openMissions.Count) return;
            var m = openMissions[lootPromptIndex];
            int step = Watches.StepOf(s, m.Watch);
            if (step >= m.Steps.Count) return;
            var st = m.Steps[step];
            var r = Watches.Search(s, m, st.Place, st.Index);
            if (r == Watches.SearchResult.NotHere) return;
            Audio.MenuCue(Cue.Pickup);
            Haptics.Success();
            LootUi.Banner(st.Reveal ?? "Found something.", Ui.Gold, 5f);
            TextLoot((r == Watches.SearchResult.Found ? "FOUND: " : "CLUE: ") + st.Reveal);
            lastCarry = -1;
            Session.Save();
        }

        /// <summary>GPS to a watch mission's next spot (not for riddles: working out where is the point).</summary>
        public string RouteToWatch(WatchDef w)
        {
            var s = Loot9;
            var m = Watches.MissionFor(s, w);
            int step = Watches.StepOf(s, w);
            if (step >= m.Steps.Count) return "Already found.";
            if (w.Mission == WatchMissionKind.Riddle) return "Solve the riddle: no GPS for that one.";
            SetWaypoint(StateAnchors.Get(m.Steps[step].Place, m.Steps[step].Index).Position);
            return "GPS set.";
        }

        // MARK: Smoke and preview hooks

        /// <summary>Stand at a room spot facing it (the smoke test walks this way).</summary>
        public bool ScriptLootWalkTo(string spot)
        {
            if (lootRoom == null || !lootRoom.Stand.TryGetValue(spot, out var st)) return false;
            lootPos = st;
            var d = lootRoom.Target[spot] - st; d.y = 0;
            lootYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            lootSpot = null;
            UpdateRoomFocus(0f);
            return lootSpot == spot;
        }

        /// <summary>Stand in the middle of the room facing away from `spot` (to check it doesn't glow).</summary>
        public void ScriptLootFaceAway(string spot)
        {
            if (lootRoom == null || !lootRoom.Stand.TryGetValue(spot, out var st)) return;
            lootPos = st;
            var d = lootRoom.Target[spot] - st; d.y = 0;
            lootYaw = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
            UpdateRoomFocus(0f);
        }

        /// <summary>One frame of the loot code on its own (the allocation check).</summary>
        public void ScriptLootFrame(float dt)
        {
            if (lootRoom != null) { RoomTick(dt); PoseLoot(dt); }
            else { StreetPrompt(); LootLine(); }
        }

        public void ScriptAlarmNow() { if (alarmLeft >= 0f) alarmLeft = 0.0001f; }
        public float StashGlow(int i) => lootRoom != null && i < lootRoom.Glows.Count ? lootRoom.Glows[i].color.a : 0f;
        public GameObject HomeCaseObject => homeCase;
        public TowHitch LootTow => lootTow;
    }
}
