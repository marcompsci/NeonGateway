#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The round-6 (phases 21-29) part of the Editor smoke test (FeatureSmoke.Run calls it after the round-5 part): a
    /// text arrives and its button starts the job, map filters hide and show places and a tapped place sets the GPS, a
    /// failed job retries from its checkpoint (and from the start) for free, a difficulty change scales the job clock
    /// and the street density, a 3D voice follows an approaching car with doppler, each new station plays a track,
    /// the instant replay records and plays back 2 s (with slow motion and a snapshot), a save slot save / copy / load /
    /// delete round trip, and the Help app opens from the pause menu and searches. One "[NG Smoke] ... ok" line each;
    /// any failure throws.
    /// </summary>
    public static class UxSmoke
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("round 6: " + what); }

        public static void Run(Bootstrap game, float dt)
        {
            var p = game.Session.Progress;
            p.Profile ??= new PlayerProfile { Name = "Smoke Test" };
            p.ReputationXP = Math.Max(p.ReputationXP, 1000);
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 10, dt);

            Messages(game, dt);
            MapFilters(game, dt);
            Retry(game, dt);
            DifficultyLive(game, dt);
            Spatial(game, dt);
            Stations(game, dt);
            Replay(game, dt);
            SaveSlotsRoundTrip(game, dt);
            Help(game, dt);
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
        }

        // 21. A text arrives (badge on the HUD), the thread opens and reads it, its button starts the job.
        static void Messages(Bootstrap game, float dt)
        {
            var slot = game.Session.Slot;
            slot.Arrived.Clear(); slot.ArrivedAt.Clear(); slot.Read.Clear();
            TextMessage linked = null;
            for (int i = 0; i < Inbox.All.Count && linked == null; i++)
            {
                var m = game.DeliverTexts(true);
                if (m == null) break;
                if (m.HasLink && m.Link != LinkKind.OpenApp && m.Link != LinkKind.StreetWork && game.TextLinkProblem(m) == null) linked = m;
            }
            Need(linked != null, $"no text with a job link arrived ({slot.Arrived.Count} arrived)");
            Ticks(game, 3, dt);
            Need(game.Hud.UnreadShown >= 1, "no unread badge on the phone button");
            game.Phone.OpenMessages(linked.From);
            Ticks(game, 3, dt);
            Need(game.Phone.IsOpen && game.Phone.Current == PhoneUI.App.Messages && game.Phone.OpenThread == linked.From, "the thread didn't open");
            Need(Inbox.UnreadFrom(slot, linked.From) == 0, "opening the thread didn't read it");
            var def = game.ScriptJobFor(linked);
            Need(def != null, "the link has no job");
            var why = game.FollowText(linked);
            Ticks(game, 3, dt);
            Need(why == null && game.Missions.Active && game.Missions.Def.Id == def.Id && !game.Phone.IsOpen, $"the text's button didn't start {def.Title} ({why})");
            game.QuitJob();
            game.Results.Close();
            Ticks(game, 5, dt);
            Debug.Log($"[NG Smoke] messages ok: {slot.Arrived.Count} texts, \"{linked.Id}\" from {Inbox.ContactOf(linked.From).Name} started {def.Title}, badge {game.Hud.UnreadShown}");
        }

        // 22. Filters hide and show a kind of place; a tapped icon shows its card and SET GPS makes a route.
        static void MapFilters(Bootstrap game, float dt)
        {
            game.Session.ChangeUx(u => u.MapFilters = MapPlaces.AllFilters);
            game.OpenPhone(PhoneUI.App.Map);
            Ticks(game, 3, dt);
            var map = game.Phone.BigMap;
            Need(map != null, "no phone map");
            int all = map.PlacesShown;
            foreach (var k in MapPlaces.Kinds) Need(game.Places.Any(x => x.Kind == k), "no place of kind " + k);
            int food = game.Places.Count(x => x.Kind == PlaceKind.Food);
            Need(all == game.Places.Count && food > 0, $"places shown {all} of {game.Places.Count}");
            game.Phone.ScriptToggleFilter(PlaceKind.Food);
            Ticks(game, 3, dt);
            Need(map.PlacesShown == all - food && !MapPlaces.Shown(game.Session.Ux.MapFilters, PlaceKind.Food), $"food filter: {map.PlacesShown} shown");
            Need(game.Hud.Minimap.PlacesShown <= map.PlacesShown, "minimap ignores the filter");
            game.Phone.ScriptToggleFilter(PlaceKind.Food);
            Ticks(game, 3, dt);
            Need(map.PlacesShown == all, "food came back");
            int gi = game.Places.FindIndex(x => x.Kind == PlaceKind.Garage);
            game.Phone.ScriptTapPlace(gi);
            Need(game.Phone.PlaceShown == game.Places[gi].Name, "no place card");
            game.Phone.ScriptSetGps();
            Ticks(game, 5, dt);
            Need(game.Session.Progress.Log.Waypoint != null && game.Gps.Active, "SET GPS made no route");
            game.ClearWaypoint();
            game.Phone.Close();
            Ticks(game, 5, dt);
            Debug.Log($"[NG Smoke] map filters ok: {all} places, food filter hid {food}, \"{game.Places[gi].Name}\" GPS set");
        }

        // 23. A long job saves a checkpoint after its first objective; after a failure it retries from there, free.
        static void Retry(Bootstrap game, float dt)
        {
            var def = NeonCore.Missions.LanternSweep;
            var d = game.City.District;
            foreach (var z in def.Objectives[0].Zones) Need(d.Zones.ContainsKey(z), "no zone " + z);
            game.StartJob(def);
            Ticks(game, 3, dt);
            Need(game.Missions.Active, "lantern sweep didn't start");
            foreach (var z in def.Objectives[0].Zones)
            {
                for (int i = 0; i < 20 && !game.Missions.Run.Collected.Contains(z); i++)
                {
                    game.City.Teleport(d.Zones[z].Rect.Center, 0);
                    game.City.Pursuit.CalmDown();
                    game.Tick(dt);
                }
            }
            Ticks(game, 3, dt);
            Need(game.Missions.Active && game.Missions.Run.ObjectiveIndex == 1, $"objective 1 not reached ({game.Missions.Run?.ObjectiveIndex})");
            Need(game.Missions.CheckpointsTaken >= 1 && game.Missions.Checkpoint.ObjectiveIndex == 1, "no checkpoint after the first objective");
            int credits = game.Session.Progress.Credits;
            game.Missions.End(MissionOutcome.TimeUp);
            Ticks(game, 3, dt);
            Need(game.Results.IsOpen && game.Results.Report.CanRetry && game.Results.OffersCheckpoint, "the results don't offer a checkpoint retry");
            int retries = game.RetriesStarted;
            game.Results.ScriptRetry(true);
            Ticks(game, 3, dt);
            Need(game.RetriesStarted == retries + 1 && game.Missions.Active && game.Missions.Run.ObjectiveIndex == 1 && game.Missions.Run.Collected.Count == 3,
                 $"didn't resume at the checkpoint (objective {game.Missions.Run?.ObjectiveIndex}, collected {game.Missions.Run?.Collected.Count})");
            Need(!game.JobCam.Active && !game.Results.IsOpen, "the retry played the intro or left the results up");
            Need(game.Session.Progress.Credits == credits, "a retry cost credits");
            game.Missions.End(MissionOutcome.Wrecked);
            Ticks(game, 3, dt);
            game.Results.ScriptRetry(false);
            Ticks(game, 3, dt);
            Need(game.Missions.Active && game.Missions.Run.ObjectiveIndex == 0 && game.Missions.Run.Collected.Count == 0, "retry from the start didn't start over");
            game.QuitJob();
            game.Results.Close();
            Ticks(game, 5, dt);
            Need(!game.Missions.Active && game.Recovering <= 0, "job still running");
            Debug.Log($"[NG Smoke] retry ok: checkpoint at objective 1 ({game.Missions.CheckpointsTaken} taken), retried from it and from the start, free");
        }

        // 24. Difficulty and density change live: the job clock, the traffic wanted and the people on the street.
        static void DifficultyLive(Bootstrap game, float dt)
        {
            game.OpenSettings();
            game.Settings.ScriptChooseDifficulty((int)Difficulty.Hard);
            Need(game.Session.Ux.Difficulty == Difficulty.Hard, "difficulty didn't change");
            Need(NeonGateway.UxPrefs.FromSettings(SaveBridge.Read(SaveCodec.UnitySettingsKey)).Difficulty == Difficulty.Hard, "difficulty wasn't saved");
            game.Settings.Close();
            Ticks(game, 70, dt);
            Need(game.TrafficWanted == DifficultyRules.TrafficTarget(Difficulty.Hard, game.Session.Ux.TrafficDensity) && game.TrafficWanted > DifficultyRules.BaseTraffic, $"traffic target {game.TrafficWanted}");
            var job = NeonCore.Missions.LanternSweep;
            game.StartJob(job);
            Ticks(game, 2, dt);
            Need(game.Missions.Active && game.Missions.Def.TimeLimit < job.TimeLimit, $"hard clock {game.Missions.Def?.TimeLimit} vs {job.TimeLimit}");
            game.QuitJob();
            game.Results.Close();
            Ticks(game, 3, dt);
            // Thin the streets out, then back.
            int peopleBefore = game.City.Crowd.People.Count, trafficBefore = game.TrafficLive;
            game.Session.ChangeUx(u => { u.TrafficDensity = 0.25f; u.PeopleDensity = 0.5f; });
            game.ScriptApplyDensity(30);
            int peopleThin = game.City.Crowd.People.Count, trafficThin = game.TrafficLive;
            Need(peopleThin < peopleBefore && peopleThin >= game.PeopleWanted, $"people {peopleBefore} -> {peopleThin} (want {game.PeopleWanted})");
            Need(trafficThin < trafficBefore, $"traffic {trafficBefore} -> {trafficThin} (want {game.TrafficWanted})");
            game.Session.ChangeUx(u => { u.Difficulty = Difficulty.Normal; u.TrafficDensity = 1f; u.PeopleDensity = 1f; });
            game.ScriptApplyDensity(30);
            Ticks(game, 5, dt);
            Need(game.City.Crowd.People.Count == peopleBefore, $"people didn't come back ({game.City.Crowd.People.Count}/{peopleBefore})");
            Need(game.TrafficLive >= Math.Min(trafficBefore, game.TrafficWanted) - 1, $"traffic didn't come back ({game.TrafficLive})");
            Debug.Log($"[NG Smoke] difficulty ok: hard clock {job.TimeLimit:0}->{DifficultyRules.Scaled(job, Difficulty.Hard).TimeLimit:0} s, traffic {trafficBefore}->{trafficThin}->{game.TrafficLive}, people {peopleBefore}->{peopleThin}->{game.City.Crowd.People.Count}");
        }

        // 25. A car driving at the camera gets an engine voice whose pitch is raised (doppler); the echo follows the space.
        static void Spatial(Bootstrap game, float dt)
        {
            var sp = game.Audio.Spatial;
            Need(sp != null && game.Audio.Listener == game.Camera.Cam.transform, "no spatial audio listener");
            var cam = game.Camera.Cam.transform.position;
            var flat = game.Camera.Cam.transform.forward; flat.y = 0; flat.Normalize();
            var at = cam + flat * 30f;
            var toward = -flat;
            double heading = Math.Atan2(toward.z, toward.x);
            int car = game.City.ScriptTraffic(VehicleID.Dorado, Units.ToSim(at), heading, Array.Empty<Vec2>());
            SpatialAudio.Slot slot = null;
            float pitch = 1;
            for (int i = 0; i < 6; i++)
            {
                var v = game.City.Vehicles[car];
                v.State = new VehicleState(Units.ToSim(at), heading) { Velocity = new Vec2(toward.x, toward.z) * (16 * Units.PointsPerMetre) };
                game.Tick(dt);
                slot = sp.Slots.FirstOrDefault(s => s.Voice.Kind == VoiceKind.Engine && s.Bound == car);
                if (slot != null) pitch = slot.Voice.Pitch;
            }
            Need(slot != null && slot.Voice.Active, $"no engine voice on the approaching car ({sp.ActiveCount} voices)");
            Need(pitch > 1.01f, $"no doppler rise (pitch {pitch:0.000})");
            var buf = new float[1024];
            for (int i = 0; i < buf.Length; i++) buf[i] = 1f;
            slot.Voice.Render(buf, 2);
            for (int i = 0; i < buf.Length; i++) buf[i] = 1f;
            slot.Voice.Render(buf, 2);
            Need(slot.Voice.LastPeak > 0.01f, "the voice renders silence");
            float dist = slot.Distance;
            sp.ForcedSpace = EchoSpace.Tunnel;
            Ticks(game, 20, dt);
            Need(sp.Space == EchoSpace.Tunnel && game.Audio.Echo.Space == (int)EchoSpace.Tunnel, "the echo didn't follow the space");
            Need(Array.TrueForAll(sp.Slots, sl => sl.Echo.Space == (int)EchoSpace.Tunnel), "the positional voices' echo didn't follow the space");
            sp.ForcedSpace = null;
            Ticks(game, 20, dt);
            game.City.RetireVehicle(car);
            Ticks(game, 3, dt);
            Debug.Log($"[NG Smoke] spatial audio ok: engine voice {dist:0} m away, doppler x{pitch:0.000}, {sp.ActiveCount} voices, echo space {sp.Space}");
        }

        // 26. Each new station tunes in, plays one of its own tracks, renders sound, and its host speaks.
        static void Stations(Bootstrap game, float dt)
        {
            var buf = new float[2048];
            string played = "";
            for (int s = 2; s < AuroraFM.Stations.Count; s++)
            {
                game.TuneStation(s);
                Ticks(game, 3, dt);
                var t = game.Audio.NowPlaying;
                Need(game.Audio.Station == s && game.Audio.RadioOn && t != null && Array.IndexOf(AuroraFM.Stations[s].Tracks, AuroraFM.Tracks.ToList().IndexOf(t)) >= 0, $"station {s} isn't playing its track");
                Need(game.Session.Settings.RadioStation == s, "station not saved");
                var m = new BeatMachine(24000);
                m.Load(t, 8 * 4 * 60.0 / t.Bpm);
                float peak = 0;
                for (int i = 0; i < 12; i++) { m.Render(buf, 2, 1f); peak = Math.Max(peak, m.LastPeak); }
                Need(peak > 0.1f && peak <= 1f, $"{t.Title} renders {peak:0.00}");
                var line = new RadioHost(3).Next(new RadioContext { Station = s, Audible = true, TrackChanged = true, Hour = 21 }, 1);
                Need(line != null && line.StartsWith(RadioHost.HostOf(s)), "no host line");
                played += $"{AuroraFM.Stations[s].Name}: \"{t.Title}\" ({t.Mood}, peak {peak:0.00}); ";
            }
            game.TuneStation(0);
            Debug.Log($"[NG Smoke] stations ok: {played}");
        }

        // 27. The replay holds the last seconds, plays 2 s back (chase, then trackside at half speed), snaps a photo.
        static void Replay(Bootstrap game, float dt)
        {
            // Only this drive in the buffer (earlier steps stood still), so the replay has something moving.
            game.ReplayData.Clear();
            game.ScriptDriveOwnCar();
            game.ScriptStick = new Vector2(0, 1);
            Ticks(game, 200, dt);
            game.ScriptStick = Vector2.zero;
            Ticks(game, 20, dt);
            Need(game.ReplayData.Length >= 2.5f, $"only {game.ReplayData.Length:0.0} s recorded");
            game.OpenPause();
            Ticks(game, 3, dt);
            game.Pause.ScriptReplay();
            Ticks(game, 1, dt);
            Need(game.ReplayActive && game.Frozen && !game.Pause.IsOpen, "the replay didn't open");
            var camStart = game.Camera.Cam.transform.position;
            Ticks(game, 120, dt);
            Need(game.ReplayUi.T >= 1.9f, $"replay time {game.ReplayUi.T:0.00} after 2 s");
            Need((game.Camera.Cam.transform.position - camStart).sqrMagnitude > 0.01f, "the replay camera didn't move");
            Need(game.ReplayPeoplePosed >= 100, $"the replay re-posed people only {game.ReplayPeoplePosed} times in 2 s");
            game.ReplayUi.SetAngle(1);
            game.ReplayUi.SetSpeed(1);
            float t0 = game.ReplayUi.T;
            Ticks(game, 30, dt);
            float slow = game.ReplayUi.T - t0;
            Need(slow > 0.15f && slow < 0.35f || game.ReplayUi.T < t0, $"half speed moved {slow:0.00} s in 0.5 s");
            var folder = Path.Combine("Logs", "smoke_replay_photos");
            var old = PhotoGallery.FolderOverride;
            PhotoGallery.FolderOverride = folder;
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                game.ReplayUi.ScriptSnap();
                Need(PhotoGallery.List().Count == 1, "the replay snapshot wasn't saved");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                PhotoGallery.FolderOverride = old;
            }
            game.ReplayUi.SetSpeed(0);
            game.ReplayUi.SetAngle(0);
            game.ReplayUi.ScriptDone();
            Ticks(game, 3, dt);
            Need(!game.ReplayActive && game.Pause.IsOpen, "done didn't go back to the pause menu");
            game.ClosePause();
            Ticks(game, 10, dt);
            Need(!game.Frozen, "street still frozen after the replay");
            Debug.Log($"[NG Smoke] replay ok: {game.ReplayData.Length:0.0} s held, played 2 s, half speed {slow:0.00} s per 0.5 s, snapshot saved, {game.ReplayPeoplePosed} people poses played back");
        }

        // 28. Save slots: save, copy to another slot, load it (and back), delete with the confirm.
        static void SaveSlotsRoundTrip(Bootstrap game, float dt)
        {
            var s = game.Session;
            Need(s.Ux.SlotsReady, "save slots not set up");
            int a = s.Ux.ActiveSlot, b = a == 1 ? 2 : 1;
            s.Save();
            var info = s.SlotInfo(a);
            Need(info != null && info.Credits == s.Progress.Credits && !string.IsNullOrEmpty(info.Area), "the active slot has no save");
            int credits = s.Progress.Credits;
            Need(s.CopySlot(a, b) && s.SlotInfo(b)?.Credits == credits, "copy failed");
            s.Progress.Credits += 777;
            s.Save();
            game.Slots.Load(b);
            Ticks(game, 5, dt);
            Need(s.Ux.ActiveSlot == b && s.Progress.Credits == credits && game.State == Bootstrap.Mode.Playing, $"slot {b} didn't load ({s.Progress.Credits})");
            game.Slots.Load(a);
            Ticks(game, 5, dt);
            Need(s.Ux.ActiveSlot == a && s.Progress.Credits == credits + 777, "back to the first slot");
            game.Slots.Open();
            game.Slots.Delete(b);
            Need(game.Slots.Asking, "delete didn't ask first");
            game.Slots.ScriptConfirm(true);
            Need(s.SlotInfo(b) == null && s.SlotInfo(a) != null, "delete removed the wrong slot");
            game.Slots.Close();
            Ticks(game, 5, dt);
            Need(!SaveBridge.Memory.ContainsKey(SaveCodec.SwiftProgressKey) && !SaveBridge.Memory.ContainsKey(SaveCodec.SwiftSettingsKey), "a Swift key was written");
            s.Progress.Credits = credits;
            s.Save();
            Debug.Log($"[NG Smoke] save slots ok: slot {a} saved, copied to {b}, loaded {b} and {a} again, {b} deleted after a confirm");
        }

        // 29. Help opens from the pause menu, lists every topic and searches.
        static void Help(Bootstrap game, float dt)
        {
            game.OpenPause();
            Ticks(game, 3, dt);
            game.Pause.ScriptHelp();
            Ticks(game, 3, dt);
            Need(game.Phone.IsOpen && game.Phone.Current == PhoneUI.App.Help && !game.Pause.IsOpen, "Help didn't open from the pause menu");
            Need(game.Phone.HelpShown == HelpHub.Topics.Count, $"Help lists {game.Phone.HelpShown} of {HelpHub.Topics.Count}");
            game.Phone.ScriptHelpSearch("heat");
            Ticks(game, 2, dt);
            int heat = game.Phone.HelpShown;
            Need(heat > 0 && heat < HelpHub.Topics.Count, $"search found {heat}");
            game.Phone.ScriptHelpSearch("");
            game.Phone.Close();
            Ticks(game, 10, dt);
            Debug.Log($"[NG Smoke] help ok: {HelpHub.Topics.Count} topics, \"heat\" finds {heat}");
        }
    }
}
#endif
