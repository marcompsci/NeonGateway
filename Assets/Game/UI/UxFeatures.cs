using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 (phases 21-29), wired into the street loop. Bootstrap.cs calls InitUx (end of Boot), UxBeforeStep /
    /// UxAfterStep around each City.Step, and UxLateTick after the street is drawn. Here: texts arriving and their job
    /// links, the map's places, retrying a failed job from a checkpoint or the start, difficulty and street density
    /// applied live, the instant replay (recording and playback), save slots from the title, the Help hub from the pause
    /// menu, and the radio's station picker. The per-frame and per-step parts allocate nothing.
    /// </summary>
    public sealed partial class Bootstrap
    {
        /// <summary>Every place on the maps (rebuilt when the city or the player's homes change).</summary>
        public List<MapPlace> Places { get; private set; } = new List<MapPlace>();
        public ReplayPanel ReplayUi { get; private set; }
        public readonly ReplayBuffer ReplayData = new ReplayBuffer();
        public SaveSlotsPanel Slots { get; private set; }
        public bool ReplayActive => ReplayUi != null && ReplayUi.IsOpen;
        /// <summary>Texts that arrived this session (the smoke test reads it).</summary>
        public int TextsArrived { get; private set; }
        public int RetriesStarted { get; private set; }
        /// <summary>Street traffic and people the density settings asked for last.</summary>
        public int TrafficWanted { get; private set; } = -1;
        public int PeopleWanted { get; private set; } = -1;

        City uxCity;
        float uxClock, textClock, areaClock, replaySince;
        int homesSeen = -1;
        double heatBefore, healthBefore, hullCarry;
        int hullBefore = -1, hullCar = -1;
        bool replayPhoto;
        readonly List<Pedestrian> stashed = new List<Pedestrian>(64);
        SplitMix64 uxRng = new SplitMix64(0x5EED_0006UL);
        // Replay scratch (nearest cars this sample).
        readonly int[] nearIndex = new int[ReplayBuffer.Tracks];
        readonly float[] nearDist = new float[ReplayBuffer.Tracks];

        void InitUx()
        {
            Audio.Listener = Camera.Cam.transform;
            ReplayUi = new ReplayPanel(menus);
            ReplayUi.Done += CloseReplay;
            ReplayUi.Snap += () =>
            {
                var path = PhotoGallery.Capture(Camera.Cam);
                if (path == null) { ReplayUi.Say("Gallery full: delete some in the phone's Gallery app."); return; }
                Session.Progress.Career.Photos += 1;
                Session.Save();
                Audio.MenuCue(Cue.Checkpoint);
                Haptics.Selection();
                ReplayUi.Say($"Saved to the Gallery ({PhotoGallery.List().Count}/{PhotoGallery.MaxPhotos})");
            };
            ReplayUi.PhotoMode += ReplayPhotoMode;
            Slots = new SaveSlotsPanel(menus, Session);
            Slots.Loaded += (slot, had) => AfterSlotChange(true);
            Slots.ActiveChanged += () => AfterSlotChange(false);
            Slots.Closed += () =>
            {
                if (State != Mode.Title) return;
                Title.Open(Session.HasSave);
                if (Session.HasSave) Title.ShowMenu();
            };
            Title.Slots += () => { Title.Close(); Slots.Open(); };
            Pause.Replay += OpenReplay;
            Pause.Help += () => { ClosePause(); OpenPhone(PhoneUI.App.Help); };
            Results.Retry += RetryJob;
            Results.Continue += () => Missions.ForgetRetry();
            Session.UxChanged += ApplyUx;
            RefreshPlaces();
            InitUx8();   // Round 8 (UI/UxFeatures8.cs): unlocks, notification centre, remapping, haptics, language
            ApplyUx();
        }

        void ApplyUx()
        {
            uxClock = 0;   // densities re-checked on the next tick
            Hud?.Minimap.SetPlaces(Places, Session.Ux.MapFilters);
            if (Remap != null) ApplyUx8();
        }

        void RefreshPlaces()
        {
            Places = MapPlaces.Build(City.District, Session.Progress);
            homesSeen = Session.Progress.Homes.Count;
            Hud.Minimap.SetPlaces(Places, Session.Ux.MapFilters);
            Phone.BigMap?.SetPlaces(Places, Session.Ux.MapFilters);
        }

        // MARK: Around each fixed step: difficulty

        void UxBeforeStep()
        {
            heatBefore = City.Pursuit.Heat.Points;
            healthBefore = City.Health;
            var car = City.CurrentVehicle;
            hullCar = City.CurrentVehicleIndex ?? -1;
            hullBefore = car != null ? car.Damage : -1;
        }

        void UxAfterStep()
        {
            var d = Session.Ux.Difficulty;
            if (d == Difficulty.Normal) return;
            double heat = City.Pursuit.Heat.Points;
            if (heat != heatBefore) City.Pursuit.Heat.Points = DifficultyRules.AdjustHeat(heatBefore, heat, d);
            double health = City.Health;
            if (health < healthBefore && health > 0) City.SetHealth(healthBefore - DifficultyRules.ScaleLoss(healthBefore - health, d));
            if (hullCar >= 0 && City.CurrentVehicleIndex == hullCar && hullCar < City.Vehicles.Count)
            {
                var v = City.Vehicles[hullCar];
                int hits = v.Damage - hullBefore;
                if (hits > 0 && hullBefore >= 0 && !v.IsWrecked)
                {
                    // Extra hits (Hard) never wreck the car by themselves: the sim's own next hit does, with its event.
                    int want = hullBefore + DifficultyRules.ScaleHits(hits, d, ref hullCarry);
                    if (want > v.Damage) want = Math.Max(v.Damage, Math.Min(want, v.Spec.MaxIntegrity - 1));
                    v.Damage = want;
                }
            }
        }

        // MARK: Per frame, after the street is drawn

        void UxLateTick(float dt, float realDt)
        {
            ReplayUi.Tick(realDt);
            Slots.Tick(realDt);
            Pad.Override = ReplayActive ? ReplayUi.Fader : Slots.IsOpen ? Slots.Fader : Remap.IsOpen ? Remap.Fader : null;
            if (Pad.Back) { if (ReplayActive) CloseReplay(); else if (Slots.IsOpen) Slots.Close(); else if (Remap.IsOpen) Remap.Close(); }
            if (City != uxCity)
            {
                // A new city (new game, slot loaded): forget the old city's stashed people and replay.
                uxCity = City;
                stashed.Clear();
                ReplayData.Clear();
                hullCarry = 0;
                RefreshPlaces();
            }
            // Round 8: unread texts plus unread notices (texts aren't counted twice).
            Hud.SetUnread(Inbox.Unread(Session.Slot) + NoticeRules.Unread(Session.Slot, "MESSAGES"));
            UxLateTick8(realDt);

            if (ReplayActive || replayPhoto) { PlayReplay(realDt); return; }
            if (State != Mode.Playing) return;
            if (!Frozen && dt > 0) RecordReplay(dt);

            uxClock -= realDt;
            if (uxClock <= 0) { uxClock = 1f; ApplyDensity(); if (Session.Progress.Homes.Count != homesSeen) RefreshPlaces(); }
            areaClock -= realDt;
            if (areaClock <= 0) { areaClock = 2f; Session.LastArea = City.District.NeighborhoodName(City.PlayerPosition) ?? "Port Aurora"; }
            if (!Frozen)
            {
                textClock -= realDt;
                if (textClock <= 0) { textClock = 0.5f; DeliverTexts(false); }
            }
        }

        // MARK: Messages (phase 21)

        /// <summary>Delivers the next text whose time has come (`force` skips the gap). Returns it, or null.</summary>
        public TextMessage DeliverTexts(bool force)
        {
            if (Session.Progress.Profile == null && !force) return null;
            var m = Inbox.Deliver(Session.Progress, Session.Slot, Session.Now, force);
            if (m == null) return null;
            TextsArrived++;
            var from = Inbox.ContactOf(m.From);
            Hud.Toast($"TEXT from {from.Name}  ·  phone > MESSAGES", Ui.Good);
            Hud.Caption("[Text message chime]");
            Audio.MenuCue(Cue.Pickup);
            Haptics.Selection();
            Session.Save();
            return m;
        }

        /// <summary>Why a text's link can't be followed now (null = it can).</summary>
        public string TextLinkProblem(TextMessage m)
        {
            switch (m.Link)
            {
                case LinkKind.StoryJob:
                case LinkKind.ChapterJob:
                case LinkKind.Race:
                case LinkKind.Delivery:
                case LinkKind.Tow:
                    var def = JobFor(m);
                    if (def == null) return "NOT AVAILABLE HERE";
                    return Missions.WhyNot(def);
                default: return null;
            }
        }

        MissionDef JobFor(TextMessage m)
        {
            switch (m.Link)
            {
                case LinkKind.StoryJob: return NeonCore.Missions.With(m.Job);
                case LinkKind.ChapterJob: return ChapterTwo.With(m.Job);
                case LinkKind.Race: return m.Race >= 0 && m.Race < RaceSeries.Count ? RaceSeries.Def(m.Race) : null;
                case LinkKind.Delivery:
                case LinkKind.Tow:
                {
                    var board = Missions.CityBoard(City);
                    var want = m.Link == LinkKind.Delivery ? MissionID.FoodDelivery : MissionID.TowJob;
                    foreach (var d in board) if (d.Id == want) return d;
                    return null;
                }
                default: return null;
            }
        }

        /// <summary>Follows a text's button: starts its job or opens its app. Returns a reason it couldn't, or null.</summary>
        public string FollowText(TextMessage m)
        {
            if (m == null || !m.HasLink) return null;
            switch (m.Link)
            {
                case LinkKind.OpenApp:
                    foreach (PhoneUI.App app in Enum.GetValues(typeof(PhoneUI.App)))
                        if (app.ToString().ToUpperInvariant() == m.App) { Phone.Open(app); return null; }
                    return "That app isn't on this phone.";
                case LinkKind.StreetWork:
                    Phone.Open(PhoneUI.App.Jobs);
                    return null;
                default:
                    var def = JobFor(m);
                    if (def == null) return "That job isn't available here.";
                    var why = Missions.WhyNot(def);
                    if (why != null) return why.Substring(0, 1) + why.Substring(1).ToLowerInvariant() + ".";
                    StartJob(def);
                    return null;
            }
        }

        /// <summary>The job a text links to, for the smoke test.</summary>
        public MissionDef ScriptJobFor(TextMessage m) => JobFor(m);

        // MARK: Radio (phase 26)

        public void TuneStation(int station)
        {
            Audio.SetStation(station);
            shownTrack = Audio.NowPlaying;
            Session.ChangeSettings(s => { s.RadioOn = true; s.RadioStation = Audio.Station; });
            Hud.NowPlaying(Audio.StationName, Audio.NowPlaying);
        }

        // MARK: Retries (phase 23)

        /// <summary>Starts the failed job again, free: from its last checkpoint, or from the start. No intro camera.</summary>
        public void RetryJob(bool fromCheckpoint)
        {
            var def = Missions.RetryDef;
            if (def == null || Missions.Active) return;
            JobCheckpoint cp = null;
            if (fromCheckpoint && Missions.Checkpoint.Valid)
            {
                cp = new JobCheckpoint();
                CheckpointRules.Take(cp, new MissionRunState { ObjectiveIndex = Missions.Checkpoint.ObjectiveIndex, Elapsed = Missions.Checkpoint.Elapsed, ClockElapsed = Missions.Checkpoint.ClockElapsed },
                                     Missions.Checkpoint.Position, Missions.Checkpoint.Heading, Missions.Checkpoint.InVehicle);
                cp.Collected.AddRange(Missions.Checkpoint.Collected);
            }
            Results.Close();
            Phone.Close();
            // A bust or knockout would wake the player at home in a moment: not now.
            Recovering = 0;
            accumulator = 0;
            EndTestDrive(false);
            EndJobVehicle();
            // Fresh at the job's start: on foot, full health, no heat.
            City.Respawn(def.Start);
            bool needsCar = def.StartsHere && def.Kind == MissionKind.Taxi;
            if (needsCar) LendOwnCar(def.Start.Position, def.Start.Heading);
            Missions.Start(def, City, (model, pos, heading) => LendOwnCar(pos, heading));
            Round5JobStarted(def);
            if (cp != null && Missions.Active)
            {
                Missions.RestoreCheckpoint(cp);
                if (cp.InVehicle && City.CurrentVehicle == null) LendOwnCar(cp.Position, cp.Heading);
                if (cp.InVehicle || City.CurrentVehicle != null) City.Teleport(cp.Position, cp.Heading);
                if (!cp.InVehicle && City.CurrentVehicle != null) City.Respawn(new SpawnPoint(cp.Position, cp.Heading));
                if (!cp.InVehicle && City.CurrentVehicle == null) City.Teleport(cp.Position, cp.Heading);
                City.Pursuit.ClearHeat();
                if (def.Id == MissionID.TowJob && cp.ObjectiveIndex >= 1 && !TowHooked) HookTow();
            }
            RetriesStarted++;
            Camera.Snap();
            Controls.SetVisible(true);
            Hud.SetVisible(true);
            Audio.MenuCue(Cue.Checkpoint);
            Hud.Toast(cp != null ? "RETRY FROM CHECKPOINT" : "RETRY", Ui.Gold);
        }

        int LendOwnCar(Vec2 pos, double heading)
        {
            RetireOwnedCars(-1);
            int i = City.LendVehicle(Session.Progress.SelectedModel, pos, heading);
            ownedSlot[i] = Session.Progress.SelectedVehicle;
            PrepareOwned(i);
            return i;
        }

        // MARK: Difficulty and density (phase 24)

        /// <summary>Brings traffic and pedestrians toward what the settings ask for: a few at a time, out of sight.</summary>
        void ApplyDensity()
        {
            var u = Session.Ux;
            TrafficWanted = DifficultyRules.TrafficTarget(u.Difficulty, u.TrafficDensity);
            int live = 0;
            for (int i = 0; i < City.Traffic.Count; i++) if (City.Traffic[i].Bus == null && !City.Vehicles[City.Traffic[i].Vehicle].Retired) live++;
            var me = City.PlayerPosition;
            var cam = Units.ToSim(Camera.Cam.transform.position);
            const double OutOfSight = 110 * Units.PointsPerMetre;
            if (live > TrafficWanted)
            {
                // Retire the farthest everyday drivers (never buses), two a second at most.
                for (int n = 0; n < 2 && live > TrafficWanted; n++)
                {
                    int far = -1;
                    double fd = OutOfSight;
                    for (int i = 0; i < City.Traffic.Count; i++)
                    {
                        var t = City.Traffic[i];
                        if (t.Bus != null || City.Vehicles[t.Vehicle].Retired) continue;
                        var at = City.Vehicles[t.Vehicle].State.Position;
                        double d = Math.Min((at - me).Length, (at - cam).Length);
                        if (d > fd) { fd = d; far = t.Vehicle; }
                    }
                    if (far < 0) break;
                    City.RetireVehicle(far);
                    live--;
                }
            }
            else if (live < TrafficWanted)
            {
                for (int n = 0; n < 2 && live < TrafficWanted; n++)
                {
                    if (!(PatrolBrain.RandomRoadPoint(City.District, me, TrafficRules.SpawnDistance, ref uxRng) is Vec2 spot)) break;
                    var model = TrafficRules.Models[(int)(uxRng.Next() % (ulong)TrafficRules.Models.Length)];
                    City.ScriptTraffic(model, spot, (double)(uxRng.Next() % 4) * Math.PI / 2, Array.Empty<Vec2>());
                    live++;
                }
            }

            // Pedestrians: walkers far from the camera step off the street (kept aside) or come back.
            var people = City.Crowd.People;
            int built = people.Count + stashed.Count;
            PeopleWanted = DifficultyRules.PeopleTarget(built, u.PeopleDensity);
            int moves = 0;
            for (int i = people.Count - 1; i >= 0 && people.Count > PeopleWanted && moves < 6; i--)
            {
                var p = people[i];
                if (p.Mode != PedestrianMode.Walk || p.Errand != PedestrianErrand.None) continue;
                if (Math.Min((p.Position - me).Length, (p.Position - cam).Length) < 70 * Units.PointsPerMetre) continue;
                stashed.Add(p);
                people.RemoveAt(i);
                moves++;
            }
            while (people.Count < PeopleWanted && stashed.Count > 0 && moves < 6)
            {
                var p = stashed[stashed.Count - 1];
                stashed.RemoveAt(stashed.Count - 1);
                people.Add(p);
                moves++;
            }
        }

        /// <summary>For the smoke test: apply the densities now (several passes).</summary>
        public void ScriptApplyDensity(int passes) { for (int i = 0; i < passes; i++) ApplyDensity(); }
        public int TrafficLive
        {
            get { int n = 0; for (int i = 0; i < City.Traffic.Count; i++) if (City.Traffic[i].Bus == null && !City.Vehicles[City.Traffic[i].Vehicle].Retired) n++; return n; }
        }

        // MARK: Instant replay (phase 27)

        /// <summary>Track keys: the player's body, the car they're driving (a pose only, for the cameras), street cars by
        /// index, patrols by id.</summary>
        /// Round 7: people (the player, nearby pedestrians and officers) are recorded with their pose state.
        const int KeyPlayer = 1, KeyMine = 2, KeyCar = 1000, KeyPatrol = 100000, KeyPed = 200000, KeyOfficer = 300000;

        // Replay scratch (nearest people this sample).
        readonly int[] nearPerson = new int[ReplayBuffer.PeopleSlots];
        readonly float[] nearPersonDist = new float[ReplayBuffer.PeopleSlots];
        float replayLastT = -1f;
        /// <summary>People re-posed by replay playback since the replay opened (smoke check).</summary>
        public int ReplayPeoplePosed { get; private set; }

        void PutPerson(int k, HumanView h) => ReplayData.PutPerson(k, h.LastPosition, h.Tilt, h.LastMotion, h.LastSpeed, h.LastYaw);

        void RecordReplay(float dt)
        {
            if (!ReplayData.Begin(dt, ref replaySince)) return;
            var pt = player.Root.transform;
            PutPerson(KeyPlayer, player);
            int mine = City.CurrentVehicleIndex ?? -1;
            if (mine >= 0 && mine < carViews.Count && carViews[mine] != null)
            {
                var ct = carViews[mine].Root.transform;
                ReplayData.Put(KeyMine, ct.position, ct.rotation);
                ReplayData.Put(KeyCar + mine, ct.position, ct.rotation);
            }
            // The nearest drawn cars and patrols (insertion into fixed arrays: no allocation).
            int slots = ReplayBuffer.CarSlots, n = 0;
            var focus = pt.position;
            for (int i = 0; i < carViews.Count; i++)
            {
                var v = carViews[i];
                if (i == mine || v == null || !v.Root.activeSelf) continue;
                float d = (v.Root.transform.position - focus).sqrMagnitude;
                if (d > 90f * 90f) continue;
                n = Insert(i, d, n, slots);
            }
            for (int k = 0; k < n; k++)
            {
                var t = carViews[nearIndex[k]].Root.transform;
                ReplayData.Put(KeyCar + nearIndex[k], t.position, t.rotation);
            }
            foreach (var kv in patrolViews)
            {
                var t = kv.Value.Root.transform;
                if ((t.position - focus).sqrMagnitude > 120f * 120f) continue;
                ReplayData.Put(KeyPatrol + kv.Key, t.position, t.rotation);
            }
            // The nearest people on foot within 40 m (pedestrians as KeyPed + id, officers as KeyOfficer + id).
            int np = 0;
            foreach (var kv in people)
            {
                if (kv.Value == null || !kv.Value.Root.activeSelf) continue;
                float d = (kv.Value.LastPosition - focus).sqrMagnitude;
                if (d < 40f * 40f) np = InsertPerson(KeyPed + kv.Key, d, np);
            }
            foreach (var kv in officerViews)
            {
                if (kv.Value == null || !kv.Value.Root.activeSelf) continue;
                float d = (kv.Value.LastPosition - focus).sqrMagnitude;
                if (d < 40f * 40f) np = InsertPerson(KeyOfficer + kv.Key, d, np);
            }
            for (int k = 0; k < np; k++)
            {
                var h = ReplayHuman(nearPerson[k]);
                if (h != null) PutPerson(nearPerson[k], h);
            }
            ReplayData.End();
        }

        int InsertPerson(int k, float d, int n)
        {
            int max = ReplayBuffer.PeopleSlots, at = n;
            while (at > 0 && nearPersonDist[at - 1] > d) at--;
            if (at >= max) return n;
            int end = Math.Min(n, max - 1);
            for (int j = end; j > at; j--) { nearPerson[j] = nearPerson[j - 1]; nearPersonDist[j] = nearPersonDist[j - 1]; }
            nearPerson[at] = k;
            nearPersonDist[at] = d;
            return Math.Min(n + 1, max);
        }

        HumanView ReplayHuman(int key)
        {
            if (key == KeyPlayer) return player;
            if (key >= KeyOfficer) return officerViews.TryGetValue(key - KeyOfficer, out var o) ? o : null;
            if (key >= KeyPed) return people.TryGetValue(key - KeyPed, out var p) ? p : null;
            return null;
        }

        int Insert(int index, float d, int n, int max)
        {
            int at = n;
            while (at > 0 && nearDist[at - 1] > d) at--;
            if (at >= max) return n;
            int end = Math.Min(n, max - 1);
            for (int j = end; j > at; j--) { nearIndex[j] = nearIndex[j - 1]; nearDist[j] = nearDist[j - 1]; }
            nearIndex[at] = index;
            nearDist[at] = d;
            return Math.Min(n + 1, max);
        }

        Transform ReplayTransform(int key)
        {
            if (key == KeyPlayer || key >= KeyPed) return null;       // people are posed, not moved
            if (key == KeyMine) return null;
            if (key >= KeyPatrol) return patrolViews.TryGetValue(key - KeyPatrol, out var pv) ? pv.Root.transform : null;
            int i = key - KeyCar;
            return i >= 0 && i < carViews.Count && carViews[i] != null ? carViews[i].Root.transform : null;
        }

        public void OpenReplay()
        {
            if (State != Mode.Playing || ReplayActive) return;
            if (ReplayData.Length < 1f) { Hud.Toast("Nothing to replay yet: drive for a few seconds", Ui.Sunset); return; }
            Pause.Close();
            Settings.Close();
            Phone.Close();
            Hud.SetVisible(false);
            Controls.SetVisible(false);
            replayCam = Camera.Cam.transform.position;
            replayLastT = -1f;
            ReplayPeoplePosed = 0;
            ReplayUi.Open(ReplayData.Length);
        }

        void CloseReplay()
        {
            if (!ReplayActive) return;
            ReplayUi.Close();
            Camera.Snap();
            Hud.SetVisible(true);
            OpenPause();
        }

        void ReplayPhotoMode()
        {
            if (!ReplayActive) return;
            ReplayUi.Hold();
            ReplayUi.Close();
            replayPhoto = true;
            ReplayData.PoseOf(KeyPlayer, ReplayUi.T, out var at, out var rot);
            Photo.Open(at, rot.eulerAngles.y);
        }

        Vector3 replayCam, trackside;
        float tracksideAt = -99f, heliAngle;

        /// <summary>Poses the scene from the buffer at the replay time, and (unless photo mode has it) the camera.</summary>
        void PlayReplay(float dt)
        {
            if (replayPhoto && !Photo.IsOpen)
            {
                // Photo mode closed (it went back to the pause menu): the replay is over.
                replayPhoto = false;
                return;
            }
            float t = ReplayUi.T;
            ReplayData.Find(t, out int a, out int b, out float blend);
            for (int i = 0; i < ReplayBuffer.Tracks; i++)
            {
                if (!ReplayData.Pose(a, b, blend, i, out int key, out var p, out var r)) continue;
                var tr = ReplayTransform(key);
                if (tr == null) continue;
                if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);
                tr.SetPositionAndRotation(p, r);
            }
            // People after the cars (a driver's hands follow the wheel of the car just placed): re-posed through
            // HumanView.Pose with the recorded motion, speed and yaw, animated by the replay clock (slow motion slows
            // them, a pause holds them).
            float rdt = replayLastT < 0f || t < replayLastT ? 0f : t - replayLastT;
            replayLastT = t;
            rdt = Mathf.Clamp(rdt, 1e-4f, 0.1f);
            for (int i = 0; i < ReplayBuffer.Tracks; i++)
            {
                if (!ReplayData.Person(a, b, blend, i, out var motion, out float spd, out float yaw)) continue;
                if (!ReplayData.Pose(a, b, blend, i, out int key, out var p, out var tilt)) continue;
                var h = ReplayHuman(key);
                if (h == null) continue;
                if (!h.Root.activeSelf) h.Root.SetActive(true);
                h.Tilt = tilt;
                if (key == KeyPlayer && (motion == HumanMotion.Sit || motion == HumanMotion.Ride))
                {
                    int ck = ReplayData.CarAt(a, KeyMine, KeyCar, KeyPatrol) - KeyCar;
                    h.SetVehicle(ck >= 0 && ck < carViews.Count ? carViews[ck] : null, 0f, 0f);
                }
                h.Pose(p, yaw, spd, motion, rdt);
                ReplayPeoplePosed++;
            }
            if (Photo.IsOpen) return;
            // The subject: the player's car if they were in one, else the player.
            if (!ReplayData.PoseOf(KeyMine, t, out var focus, out var facing) && !ReplayData.PoseOf(KeyPlayer, t, out focus, out facing)) return;
            var cam = Camera.Cam;
            Vector3 eye;
            var fwd = facing * Vector3.forward;
            switch (ReplayUi.Angle)
            {
                case 1:
                    // Trackside: a fixed spot beside the line, moved on every three seconds of replay.
                    if (Mathf.Abs(t - tracksideAt) > 3f)
                    {
                        tracksideAt = t;
                        var side = Vector3.Cross(Vector3.up, fwd).normalized;
                        trackside = focus + fwd * 14f + side * 7f + Vector3.up * 1.3f;
                    }
                    eye = trackside;
                    replayCam = eye;
                    break;
                case 2:
                    heliAngle += dt * 12f;
                    float h = heliAngle * Mathf.Deg2Rad;
                    eye = focus + new Vector3(Mathf.Sin(h) * 16f, 19f, Mathf.Cos(h) * 16f);
                    replayCam = Vector3.Lerp(replayCam, eye, 1f - Mathf.Exp(-dt * 4f));
                    eye = replayCam;
                    break;
                default:
                    var want = focus - fwd * 7.5f + Vector3.up * 2.8f;
                    replayCam = Vector3.Lerp(replayCam, want, 1f - Mathf.Exp(-dt * 6f));
                    eye = replayCam;
                    break;
            }
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus + Vector3.up * 1f - eye));
            cam.fieldOfView = ReplayUi.Angle == 1 ? 40f : 55f;
        }

        // MARK: Save slots (phase 28)

        /// <summary>A slot was loaded (or the slot in use was copied over or deleted): rebuild the street for it.</summary>
        void AfterSlotChange(bool play)
        {
            Missions.End(MissionOutcome.Quit);
            Missions.ForgetRetry();
            ResetCity();
            RefreshPlaces();
            if (!play) { if (State == Mode.Title && !Slots.IsOpen) Title.Open(Session.HasSave); return; }
            if (Session.Progress.Profile == null) EnterCreating();
            else
            {
                EnterPlaying();
                Hud.Toast($"Slot {Session.Ux.ActiveSlot}: welcome back, {Session.Progress.Profile.Name}");
            }
        }
    }
}
