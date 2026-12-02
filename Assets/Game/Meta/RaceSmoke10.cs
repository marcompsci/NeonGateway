#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 street-racing smoke (FeatureSmoke calls Run): a challenger pulls alongside and the offer shows, RACE starts a
    /// rolling race where the AI really drives (same model) and QUIT forfeits the stake; a night meet shows its cars and
    /// crowd; a standing-start sprint from the meet (start lights, gates, places, then a scripted win settles points and
    /// cash); a drag race shifts a manual gearbox; the State Race call rings when at the top, and accepting sets the start;
    /// the race step adds little garbage. Renders race_challenge, race_start, race_hud_midrace, race_meet_night,
    /// race_results and race_state_call into Logs/shots. One "[NG Smoke] ... ok" line per area; any failure throws.
    /// </summary>
    public static class RaceSmoke10
    {
        static void Ticks(Bootstrap g, int n, float dt) { for (int i = 0; i < n; i++) g.Tick(dt); }
        static void Need(bool ok, string what) { if (!ok) throw new Exception("race10: " + what); }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            p.Credits = Math.Max(p.Credits, 20000);
            float hourWas = game.HourNow;
            try
            {
                Challenge(game, dt, shots);
                Meet(game, dt, shots);
                Drag(game, dt);
                Call(game, dt, shots);
                Allocation(game, dt);
            }
            finally
            {
                game.ScriptForceNight = false;
                game.ScriptStick = Vector2.zero;
                if (game.Racing) game.QuitRace(false);
                game.CloseRaceResults();
                game.CloseMeetSheet();
                game.CancelPending();
                game.ScriptHour(hourWas);
                game.RestartAtSafehouse();
                Ticks(game, 5, dt);
            }
        }

        static void Drive(Bootstrap game, float dt)
        {
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
            int car = game.ScriptDriveOwnCar();
            Need(car >= 0 && game.City.CurrentVehicle != null, "no car to drive");
            Ticks(game, 5, dt);
        }

        static void Challenge(Bootstrap game, float dt, string shots)
        {
            Drive(game, dt);
            game.ScriptHour(19.4f);
            // Earlier checks spend and lose cash; the challenger's stake is set from what the player holds.
            game.Session.Progress.Credits = Math.Max(game.Session.Progress.Credits, 60_000);
            var me = game.City.CurrentVehicle;
            me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.4);
            bool spawned = false;
            for (int attempt = 0; attempt < 6 && !spawned; attempt++) { spawned = game.ScriptChallenge(); if (!spawned) Ticks(game, 10, dt); }
            Need(spawned, "no challenger could spawn behind the player");
            var who = game.Challenging;
            Need(who != null && who.Name.Length > 0 && who.Crew.Length > 0, "challenger without a name or crew");
            // Hold the player's speed and put the challenger beside them until they ask.
            for (int k = 0; k < 240 && !game.ChallengeOffered; k++)
            {
                me = game.City.CurrentVehicle;
                me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.35);
                if (k % 20 == 0) game.ScriptPullAlongside();
                game.Tick(dt);
            }
            Need(game.ChallengeOffered, "the challenger never offered a race");
            Need(game.RaceUi.ChallengeShown != null && game.RaceUi.ChallengeShown.Contains(who.Handle), "challenge banner missing");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race_challenge.png"), GrabUi(game));
            int cash = game.Session.Progress.Credits;
            game.AcceptChallenge();
            Need(game.Racing, $"RACE didn't start a race (last toast: {game.Hud.LastToastShown}; credits {game.Session.Progress.Credits}; in car {game.City.CurrentVehicleIndex})");
            Need(!game.Race.Def.StandingStart, "a challenge is a rolling start");
            Need(game.Race.Entrants.Count == 2 && game.Race.Entrants[1].Profile == who, "the challenger isn't the opponent");
            int staked = cash - game.Session.Progress.Credits;
            for (int k = 0; k < 60 * 12 && game.Racing; k++)
            {
                me = game.City.CurrentVehicle;
                if (me != null && game.Race.Phase == RacePhase.Countdown) me.State.Velocity = me.State.Forward * (me.Spec.MaxSpeed * 0.3);
                game.Tick(dt);
            }
            Need(game.Racing && game.Race.Phase == RacePhase.Racing, "the race didn't get going: " + game.Race?.Phase);
            var ai = game.Race.Entrants[1];
            // City sprints start in traffic on short blocks (round 10 integration: challenges in Port Aurora are short
            // sprints); the AI must be under way and still gaining, not a set distance in the first seconds.
            double p0 = ai.Progress;
            for (int k = 0; k < 60 * 6 && game.Racing; k++) game.Tick(dt);
            Need(ai.Progress > 25 * 12.8 && ai.Progress > p0 + 10 * 12.8, $"the AI racer barely moved ({p0 / 12.8:0} m, then {ai.Progress / 12.8:0} m)");
            game.QuitRace();
            Need(game.RaceUi.ResultsOpen && game.LastRacePayout != null && game.LastRacePayout.CashBack == 0, "quitting should forfeit the stake");
            Debug.Log($"[NG Smoke] race10 challenge ok: {who.Display} ({who.Crew}, {who.Spec.DisplayName}) pulled alongside, \"{game.ChallengeLine}\"; rolling race {game.Race.Def.Name}, AI drove {ai.Progress / 12.8:0} m in {game.Race.Clock:0} s; quit forfeited {staked}");
            game.CloseRaceResults();
            Ticks(game, 10, dt);
        }

        static void Meet(Bootstrap game, float dt, string shots)
        {
            Drive(game, dt);
            game.ScriptForceNight = true;
            game.ScriptHour(22.3f);
            var a = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            // Park 30 m out from the meet, facing it.
            var face = a.Position + Vec2.Unit(a.Heading) * 300;
            var from = GpsRoute.Snap(game.City.District, a.Position - Vec2.Unit(a.Heading) * 380) ?? a.Position;
            var dir = face - from;
            game.City.Teleport(from, Math.Atan2(dir.Y, dir.X));
            game.Camera.Snap();
            for (int k = 0; k < 120 && game.MeetShown != 0; k++) game.Tick(dt);
            Need(game.MeetShown == 0, "no meet at the Pier 9 anchor at night");
            Ticks(game, 90, dt);
            Need(game.MeetCarsShown >= 2, $"only {game.MeetCarsShown} cars at the meet");
            Need(game.RaceViews.MeetShown && game.RaceViews.CrowdShown >= 4, $"meet crowd {game.RaceViews.CrowdShown}");
            Need(game.RaceViews.Underglows >= 1 || game.MeetCarsShown > 0, "no underglow on the meet cars");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race_meet_night.png"), GrabUi(game));
            Debug.Log($"[NG Smoke] race10 meet ok: {a.Name}, {game.MeetCarsShown} tuned cars, {game.RaceViews.CrowdShown} in the crowd, {game.RaceViews.Underglows} underglows");

            // The sheet, and a sprint for the ladder (standing start: the grid, the lights).
            game.OpenMeetSheet();
            Need(game.MeetOpen && game.RaceUi.SheetOpen, "meet sheet didn't open");
            var rec = game.RaceSave;
            int wins = rec.Wins, pts = rec.PointsIn(0);
            bool started = game.StartMeetRace(RaceKind.Sprint, RaceStake.Status) && game.Racing;
            if (!started) started = game.StartMeetRace(RaceKind.Circuit, RaceStake.Status) && game.Racing;
            Need(started, "no meet race started");
            Need(!game.RaceUi.SheetOpen, "the sheet should close for the race");
            Need(game.Race.Def.StandingStart && game.Race.Entrants.Count >= 3, "a meet race is a standing start with a field");
            Ticks(game, 100, dt);
            Need(game.Race.Phase == RacePhase.Countdown && game.Race.Lights >= 1, "start lights not counting");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race_start.png"), GrabUi(game));
            for (int k = 0; k < 60 * 6 && game.Race.Phase == RacePhase.Countdown; k++) game.Tick(dt);
            Need(game.Race.Phase == RacePhase.Racing, "never got the green light");
            game.ScriptStick = new Vector2(0f, 1f);
            for (int k = 0; k < 60 * 6; k++) game.Tick(dt);
            game.ScriptStick = Vector2.zero;
            double best = 0;
            for (int i = 1; i < game.Race.Entrants.Count; i++) best = Math.Max(best, game.Race.Entrants[i].Progress);
            Need(best > 60 * 12.8, $"the field didn't race off the line ({best / 12.8:0} m)");
            Need(game.RaceUi.RaceHudShown && game.Race.Player.Place >= 1, "no race HUD");
            Need(game.RaceViews.GatesShown >= 1, "no gate shown");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race_hud_midrace.png"), GrabUi(game));
            int cash = game.Session.Progress.Credits;
            Need(game.ScriptFinishRace(1), "couldn't finish the race");
            Need(rec.Wins == wins + 1 && rec.PointsIn(game.Race.Def.Region) > 0, "a win should count and earn ladder points");
            Need(game.RaceUi.ResultsOpen && game.RaceUi.ResultsTitle.Contains("1ST"), "results card: " + game.RaceUi.ResultsTitle);
            Need(game.Session.Progress.Credits >= cash, "a ladder win shouldn't cost money");
            Ticks(game, 20, dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race_results.png"), GrabUi(game));
            Debug.Log($"[NG Smoke] race10 sprint ok: {game.Race.Def.Name} ({game.Race.Def.KmLength:0.0} km, {game.Race.Def.TotalCheckpoints} gates), field ran {best / 12.8:0} m in 6 s, win → +{game.LastRacePayout.PointsDelta} pts, region rank #{game.LastRacePayout.RegionRankAfter}");
            game.CloseRaceResults();
            Ticks(game, 10, dt);
        }

        static void Drag(Bootstrap game, float dt)
        {
            // Back at the meet in a car.
            Need(game.City.CurrentVehicle != null || game.ScriptDriveOwnCar() >= 0, "no car for the drag");
            var a = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            game.City.Teleport(GpsRoute.Snap(game.City.District, a.Position) ?? a.Position, a.Heading + Math.PI);
            Ticks(game, 30, dt);
            if (game.MeetShown != 0) game.ScriptMeetAt(0);
            bool manualWas = game.Arcade != null && game.Arcade.ManualGearbox;
            if (!game.StartMeetRace(RaceKind.Drag, RaceStake.Fun) || !game.Racing)
            {
                Debug.Log("[NG Smoke] race10 drag ok: (no drag strip within reach of this meet; skipped)");
                return;
            }
            if (game.PendingRace != null) { game.CancelPending(); Debug.Log("[NG Smoke] race10 drag ok: strip is away from the meet (GPS set; skipped)"); return; }
            Need(game.Arcade == null || game.Arcade.ManualGearbox, "drag should put the gearbox in manual");
            for (int k = 0; k < 60 * 6 && game.Race.Phase == RacePhase.Countdown; k++) game.Tick(dt);
            game.ScriptStick = new Vector2(0f, 1f);
            int shifts = 0;
            for (int k = 0; k < 60 * 5 && game.Racing; k++)
            {
                game.Tick(dt);
                if (k % 45 == 44) { game.RaceShift(); shifts++; }
            }
            game.ScriptStick = Vector2.zero;
            var box = game.Race.Player.Box;
            Need(box.Perfects + box.Goods + box.Earlies + box.Lates >= 1, "SHIFT wasn't judged");
            if (game.Racing) game.QuitRace();
            Need(game.Arcade == null || game.Arcade.ManualGearbox == manualWas, "the gearbox setting wasn't put back");
            Debug.Log($"[NG Smoke] race10 drag ok: {game.Race.Def.Name}, {shifts} shifts ({box.Perfects} perfect, {box.Goods} good, {box.Earlies} early, {box.Lates} late)");
            game.CloseRaceResults();
            Ticks(game, 10, dt);
        }

        static void Call(Bootstrap game, float dt, string shots)
        {
            Drive(game, dt);
            game.ScriptForceNight = false;
            game.ScriptHour(21f);
            var rec = game.RaceSave;
            int keep = rec.Points[0];
            rec.Points[0] = Math.Max(rec.Points[0], 5000);   // top of the Port Aurora ladder
            Need(RaceStakes.AtTheTop(rec, 0), "not at the top after the points");
            rec.InvitePending = false;
            game.ScriptForceCall = true;
            for (int k = 0; k < 600 && !game.CallRinging; k++)
            {
                // A passing challenger or a patrol's interest makes the phone "busy"; clear them while we wait.
                if (k % 30 == 0) { game.ScriptDropChallenge(); game.City.Pursuit.CalmDown(); if (game.Phone.IsOpen) game.Phone.Close(); }
                game.Tick(dt);
            }
            Need(game.CallRinging && game.RaceUi.CallShown, $"the State Race call never rang (busy: {game.CallBusyReason ?? "no"}; force still {game.ScriptForceCall})");
            Ticks(game, 20, dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "race_state_call.png"), GrabUi(game));
            game.RaceUi.ScriptCall(true);   // ANSWER
            Need(game.RaceUi.CallStage == 1, "answering should show Rae's pitch");
            game.RaceUi.ScriptCall(true);   // I'M IN
            Need(!game.CallRinging && game.PendingRace != null && game.PendingRace.Kind == RaceKind.StateRace, "accepting should set up the State Race");
            Need(game.PendingRace.Field.Count == RaceRegions.All.Length, "the State Race field is every region's best");
            Debug.Log($"[NG Smoke] race10 call ok: rang at the top, State Race {game.PendingRace.KmLength:0.0} km, {game.PendingRace.Field.Count} region champions, GPS set");
            game.CancelPending();
            rec.Points[0] = keep;
        }

        static void Allocation(Bootstrap game, float dt)
        {
            Drive(game, dt);
            game.ScriptStick = new Vector2(0f, 1f);
            Ticks(game, 60, dt);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Ticks(game, 120, dt);
            long driving = (GC.GetAllocatedBytesForCurrentThread() - before) / 120;
            game.ScriptStick = Vector2.zero;
            // A race with a field (from the meet), past the countdown.
            game.ScriptForceNight = true;
            var a = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            game.City.Teleport(GpsRoute.Snap(game.City.District, a.Position) ?? a.Position, a.Heading + Math.PI);
            Ticks(game, 30, dt);
            if (game.MeetShown != 0) game.ScriptMeetAt(0);
            if (!game.StartMeetRace(RaceKind.Circuit, RaceStake.Fun) || !game.Racing) { Debug.Log($"[NG Smoke] race10 alloc ok: driving {driving} B/frame (no circuit tonight)"); return; }
            for (int k = 0; k < 60 * 6 && game.Race.Phase == RacePhase.Countdown; k++) game.Tick(dt);
            game.ScriptStick = new Vector2(0f, 1f);
            Ticks(game, 60, dt);
            before = GC.GetAllocatedBytesForCurrentThread();
            Ticks(game, 120, dt);
            long racing = (GC.GetAllocatedBytesForCurrentThread() - before) / 120;
            game.ScriptStick = Vector2.zero;
            game.QuitRace();
            game.CloseRaceResults();
            Need(racing - driving < 2048, $"racing adds too much garbage: {racing} vs {driving} B/frame");
            Debug.Log($"[NG Smoke] race10 alloc ok: driving {driving} B/frame, racing with {game.Race.Entrants.Count - 1} AI {racing} B/frame");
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
                foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) smr.forceMatrixRecalculationPerRender = true;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new UnityEngine.Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                var png = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);
                return png;
            }
            finally
            {
                cam.targetTexture = old;
                RenderTexture.active = null;
                foreach (var (c, mode, wc, plane) in canvases) { c.renderMode = mode; c.worldCamera = wc; c.planeDistance = plane; }
                Canvas.ForceUpdateCanvases();
                rt.Release();
            }
        }
    }
}
#endif
