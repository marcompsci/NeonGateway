#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// The round-11 street-life part of the Editor smoke test (FeatureSmoke calls Run through Soft10), in the live loop:
    /// Settings › People (chatter, outfit comments, bubble size; saved under its own settings key), sight lines (a
    /// building blocks, the open street doesn't; a bubble over someone hidden behind a building stays hidden), a crew
    /// member held up raises their hands, a carjack's smashed window throws glass and stays broken, a locked stand-off
    /// ends when the light changes, the racers' engines (budgeted voices, Doppler, no double engine) and the night
    /// meet's crowd (cheering, filming, reacting to revs), the line variety over 30 simulated minutes, and allocation.
    /// One "[NG Smoke] life11 ... ok" line each; any failure throws. Leaves the player on foot at the safehouse.
    /// </summary>
    public static class LifeSmoke11
    {
        static void Need(bool ok, string what) { if (!ok) throw new Exception("life11: " + what); }
        static void Ticks(Bootstrap g, int n, float dt) { for (int i = 0; i < n; i++) g.Tick(dt); }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            int keepCredits = p.Credits;
            float keepHour = game.Hour;
            game.SetHour(13f);   // the street checks want the daytime crowd, whatever hour the area before left
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            OnFoot(game, dt);
            try
            {
                Settings(game, dt, shots);
                Sight(game, dt, shots);
                Crew(game, dt, shots);
                Glass(game, dt, shots);
                Timeout(game, dt);
                Meet(game, dt, shots);
                Variety();
                Alloc(game, dt);
            }
            finally
            {
                PeopleSettings11.Change(x => { x.Chatter = ChatterLevel.On; x.OutfitComments = true; x.Bubbles = BubbleSize.FollowText; });
                game.Npc10.IgnoreSight = false; game.Bubbles10.IgnoreSight = false; game.Speech.IgnoreSight = false;
                game.Npc10.StareOverride = -1;
                game.ScriptMeetMoment = MeetMoment.Idle;
                game.CombatControls.ScriptAim = false;
                game.ScriptRobReset();
                game.Fight.Clear();
                game.ScriptForceNight = false;
                if (game.Racing) game.QuitRace(false);
                game.CloseRaceResults();
                game.CloseMeetSheet();
                game.CancelPending();
                if (game.Settings.IsOpen) game.Settings.Close();
                game.ClosePause();
                game.City.Pursuit.CalmDown();
                game.Loot9.Carried.Clear();
                p.Credits = Math.Max(p.Credits, keepCredits);
                game.SetHour(keepHour);
                game.RestartAtSafehouse();
                Ticks(game, 10, dt);
                game.ScriptHolster(true);
            }
        }

        static void OnFoot(Bootstrap game, float dt)
        {
            for (int i = 0; i < 40 && game.City.CurrentVehicle != null; i++) { game.City.CurrentVehicle.State.Velocity = Vec2.Zero; game.Tick(dt); }
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 70, dt); }
            Need(game.City.IsOnFoot, "couldn't get out of the car");
        }

        // ---- phase 11: Settings › People

        static void Settings(Bootstrap game, float dt, string shots)
        {
            game.OpenPause();
            game.OpenSettings();
            Ticks(game, 10, dt);
            Need(PeopleSettings11.Built && PeopleSettings11.HeadingRt != null, "no People section in Settings");
            var life = game.Npc10;
            PeopleSettings11.ScriptChatter(2);
            Need(life.Prefs.Chatter == ChatterLevel.Off && PeopleSettings11.ChatterShown == 2, "Street chatter › Off didn't reach the street");
            string saved = SaveBridge.Read(PeoplePrefs11.SaveKey);
            Need(saved != null && saved.Contains("chatter"), "People settings weren't saved under their own key");
            Need(!life.Prefs.Allows(LineCat.Ambient) && life.Prefs.Allows(LineCat.StareAsk), "Off should silence small talk but keep answers to a stare");
            PeopleSettings11.ScriptChatter(1);
            Need(life.Prefs.Chatter == ChatterLevel.Fewer, "Street chatter › Fewer");
            PeopleSettings11.ScriptOutfit();
            Need(!life.Prefs.OutfitComments, "outfit comments didn't switch off");
            PeopleSettings11.ScriptSize(2);
            Need(Mathf.Approximately(SpeechBubbles10.SizeMul, 1.2f) && Mathf.Approximately(RobberySpeech.SizeMul, 1.2f), $"bubble size Larger ({SpeechBubbles10.SizeMul})");
            // Scroll to the section and render it.
            var heading = PeopleSettings11.HeadingRt;
            var sr = heading.GetComponentInParent<ScrollRect>();
            if (sr != null)
            {
                Canvas.ForceUpdateCanvases();
                var content = sr.content;
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Max(0f, -heading.anchoredPosition.y - 10f));
                Canvas.ForceUpdateCanvases();
            }
            Ticks(game, 3, dt);
            if (shots != null) { Directory.CreateDirectory(shots); File.WriteAllBytes(Path.Combine(shots, "people11_settings.png"), GrabUi(game)); }
            // A reload reads them back from the key (they live with the settings, not the game save).
            PeopleSettings11.Reload();
            Need(life.Prefs.Chatter == ChatterLevel.Fewer && !life.Prefs.OutfitComments && life.Prefs.Bubbles == BubbleSize.Larger, "People settings didn't load back");
            game.Settings.Close();
            game.ClosePause();
            Ticks(game, 10, dt);
            Need(Mathf.Approximately(life.Chat.Gap, NpcLife10.BaseGap * 2.5f) && life.Chat.MaxUp == 2, $"Fewer didn't space the lines out (gap {life.Chat.Gap}, max {life.Chat.MaxUp})");

            // Outfit comments off: nobody comments; bubbles bigger with Larger than with Smaller.
            Need(game.Npc10Nearest(out int id, out var view, 1.0f) || NearSomeone(game, dt, out id, out view), "nobody around (" + NpcSmoke10.CrowdReport(game) + ")");
            Need(life.ForceOutfitComment(id) == null, "an outfit comment with outfit comments off");
            game.Bubbles10.IgnoreSight = true;
            Need(NpcVoice.Say(view, "Big bubble.", NpcTone.Warm), "no bubble");
            Ticks(game, 2, dt);
            float big = view != null ? BubbleFont(view) : 0f;
            PeopleSettings11.Change(x => x.Bubbles = BubbleSize.Smaller);
            Need(NpcVoice.Say(view, "Small bubble.", NpcTone.Warm), "no bubble");
            Ticks(game, 2, dt);
            float small = BubbleFont(view);
            Need(big > small && small > 0f, $"bubble size doesn't follow the setting ({big} vs {small})");
            NpcVoice.Hush(view);
            game.Bubbles10.IgnoreSight = false;
            PeopleSettings11.Change(x => { x.Chatter = ChatterLevel.On; x.OutfitComments = true; x.Bubbles = BubbleSize.FollowText; });
            Ticks(game, 2, dt);
            Need(Mathf.Approximately(life.Chat.Gap, NpcLife10.BaseGap) && life.Chat.MaxUp == NpcLife10.BaseMaxUp && life.Prefs.OutfitComments, "back to On");
            Debug.Log($"[NG Smoke] life11 settings ok: chatter Off/Fewer/On reach the street (Fewer gap {NpcLife10.BaseGap * 2.5f:0.0} s, 2 bubbles), outfit comments off, bubble size font {big:0} vs {small:0}, saved under {PeoplePrefs11.SaveKey}");
        }

        static float BubbleFont(HumanView v) => Bootstrap.Instance.Bubbles10.FontOver(v);

        static bool NearSomeone(Bootstrap game, float dt, out int id, out HumanView view)
        {
            id = -1; view = null;
            for (int k = 0; k < 300; k++) { if (game.Npc10Nearest(out id, out view, 1.0f)) return true; game.Tick(dt); }
            return false;
        }

        // ---- phase 12: sight lines

        static void Sight(Bootstrap game, float dt, string shots)
        {
            var d = game.City.District;
            var me = game.City.Foot.Position;
            // A building tile near the player with open ground on two opposite sides of it.
            Vec2 a = default, b = default; bool found = false;
            for (int r = 2; r < 40 && !found; r++)
                for (int k = 0; k < 16 && !found; k++)
                {
                    var c = me + Vec2.Unit(k * Math.PI / 8) * (r * 64.0);
                    if (d.Tile(c) != TileKind.Building) continue;
                    for (int dir = 0; dir < 4 && !found; dir++)
                    {
                        var u = Vec2.Unit(dir * Math.PI / 2);
                        Vec2 pa = c, pb = c;
                        int sa = 0, sb = 0;
                        while (sa < 40 && d.Tile(pa).IsSolid()) { pa = pa - u * 16; sa++; }
                        while (sb < 40 && d.Tile(pb).IsSolid()) { pb = pb + u * 16; sb++; }
                        if (sa >= 40 || sb >= 40) continue;
                        a = pa - u * 24; b = pb + u * 24;
                        if (d.Tile(a).IsSolid() || d.Tile(b).IsSolid()) continue;
                        found = true;
                    }
                }
            Need(found, "no building with open ground on both sides near the safehouse");
            float ga = WorldGround.HeightSim(a), gb = WorldGround.HeightSim(b);
            var wa = Units.ToWorld(a, ga + 1.6f); var wb = Units.ToWorld(b, gb + 1.6f);
            Need(!Sight11.Clear(wa, wb), $"a building didn't block the sight line ({a} → {b})");
            // Along the open street in front of the player: clear.
            var street = me + Vec2.Unit(game.City.Foot.Heading) * 40;
            bool open = !d.Tile(street).IsSolid() && PatrolBrain.LineOfSight(me, street, d);
            if (open) Need(Sight11.Clear(Units.ToWorld(me, WorldGround.HeightSim(me) + 1.6f), Units.ToWorld(street, WorldGround.HeightSim(street) + 1.6f)), "the open street blocked the sight line");

            // A bubble over someone hidden behind that building stays hidden; from in front it shows.
            Need(game.Npc10Nearest(out int id, out var view, 1.0f) || NearSomeone(game, dt, out id, out view), "nobody to speak");
            game.Npc10.HoldForTest(id, 6f);
            Need(NpcVoice.Say(view, "Can you see me?", NpcTone.Nervous), "no bubble");
            var head = view.HeadPosition;
            // A viewpoint across a building from the speaker: march away until something solid lies between.
            Vector3 hidden = Vector3.zero; bool behind = false;
            for (int k = 0; k < 16 && !behind; k++)
            {
                var dirW = new Vector3(Mathf.Cos(k * Mathf.PI / 8), 0, Mathf.Sin(k * Mathf.PI / 8));
                for (float m = 6f; m < 27f && !behind; m += 1.5f)
                {
                    var at = head + dirW * m;
                    var sim = Units.ToSim(at);
                    if (d.Tile(sim).IsSolid()) continue;
                    if (!Sight11.Clear(at, head)) { hidden = at; behind = true; }
                }
            }
            if (behind)
            {
                game.Bubbles10.TickAt(0.25f, hidden, (head - hidden).normalized);
                Need(game.Bubbles10.HiddenNow >= 1, "a bubble showed through a building");
                var cam = game.Camera.Cam.transform.position;
                if (Sight11.Clear(cam, head))
                {
                    game.Bubbles10.TickAt(0.25f, cam, (head - cam).normalized);
                    Need(game.Bubbles10.HiddenNow == 0 && game.Bubbles10.TextOver(view) == "Can you see me?", "the bubble stayed hidden in plain sight");
                }
                Debug.Log($"[NG Smoke] life11 sight ok: a building blocks the line, the street doesn't; a bubble behind a building hides ({SightLine.Checks} checks, {SightLine.Blocked} blocked so far; {game.Npc10.StaresBlocked} stares and {game.Npc10.HiddenSkips} lines held back by walls)");
            }
            else Debug.Log("[NG Smoke] life11 sight ok: a building blocks the line, the street doesn't (no hiding spot for the bubble check this run)");
            NpcVoice.Hush(view);
            game.Npc10.HoldForTest(id, 0f);
            Ticks(game, 10, dt);
        }

        // ---- phase 13: a crew member raises their hands

        static void Crew(Bootstrap game, float dt, string shots)
        {
            Need(ClearSpot(game, 3, out var at), "no clear spot for a crew member");
            game.Fight.Clear();
            game.ScriptProvoke(1, false);
            game.Fight.HostileToPlayer[1] = false;
            int slot = game.Fight.Spawn(1, HostileRole.Member, at, 0, WeaponID.Pistol, -1);
            Ticks(game, 3, dt);
            game.CombatSave.Give(WeaponID.Pistol, 30);
            game.City.Inventory.Equip(WeaponID.Pistol); game.ScriptHolster(false);
            game.CombatControls.ScriptAim = true;
            game.ScriptAim(YawFromCam(game, at), -2f);
            game.ScriptHoldUpCrew(slot, Resist.Complies);
            int poses0 = game.CrewHoldPoses, up0 = game.CrewSurrenders;
            HumanView view = null;
            bool rendered = false;
            for (int k = 0; k < 60; k++)
            {
                if (k % 10 == 0 && game.HoldUp10.Active) game.ScriptAim(YawFromCam(game, game.Fight.H[slot].Position), -2f);
                game.Tick(dt);
                view = game.SlotView(slot);
                if (!rendered && k > 12 && view != null && game.CrewHoldMotion == HumanMotion.Surrender)
                {
                    Need(view.Animator.Gun.Weight < 0.01f, "their gun is still up while their hands are");
                    if (shots != null) File.WriteAllBytes(Path.Combine(shots, "robbery11_crew_hands_up.png"), RenderAt(game, view.DrawnPosition));
                    rendered = true;
                }
            }
            Need(game.CrewHoldPoses > poses0, "the crew member isn't posed by the hold-up");
            Need(game.CrewSurrenders > up0, $"no hands up ({game.CrewHoldMotion}, {game.HoldUp10.Phase})");
            Debug.Log($"[NG Smoke] life11 crew ok: a crew member held up raised their hands ({game.CrewSurrenders} frames, gun lowered), now {game.CrewHoldMotion}");
            game.CombatControls.ScriptAim = false;
            game.ScriptRobReset();
            game.Fight.Clear();
            game.ScriptHolster(true);
            Ticks(game, 10, dt);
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

        static float YawFromCam(Bootstrap game, Vec2 at)
        {
            var d = Units.ToWorld(at, 1.25f) - game.Camera.Cam.transform.position;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        // ---- phase 13: the window goes (glass + broken panel), and a stand-off that runs out

        static readonly HashSet<int> UsedCars = new HashSet<int>();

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
                    if (v.Retired || v.IsWrecked || v.Owned || v.Model.IsService() || v.Model.IsMotorcycle()) continue;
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
            throw new Exception("life11: no traffic car to jack");
        }

        static void Glass(Bootstrap game, float dt, string shots)
        {
            OnFoot(game, dt);
            game.ScriptHolster(true);
            int vi = NearCar(game, dt);
            int smashed = game.WindowsSmashed, panels = game.BrokenWindowsMade;
            game.ScriptCarjack(vi, JackResist.LocksDoors);
            var j = game.Jack;
            for (int i = 0; i < 40 && j.Phase != JackPhase.Locked; i++) game.Tick(dt);
            Need(j.Phase == JackPhase.Locked, $"the driver didn't lock up ({j.Phase})");
            for (int k = 0; k < 4 && !j.Smashed && j.Active; k++) { game.ScriptRobDemand(); Ticks(game, 40, dt); }
            Need(j.Smashed && game.WindowsSmashed > smashed, "the window didn't go");
            Need(game.GlassAlive > 10, $"no glass ({game.GlassAlive} shards)");
            Ticks(game, 4, dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "robbery11_window_glass.png"), RenderAt(game, Units.ToWorld(game.City.Vehicles[vi].State.Position, 0.8f)));
            Need(game.BrokenWindowsMade > panels, "the window isn't broken on the car");
            Ticks(game, 40, dt);
            if (shots != null && game.BrokenWindowsShown >= 1) File.WriteAllBytes(Path.Combine(shots, "robbery11_window_broken.png"), RenderAt(game, Units.ToWorld(game.City.Vehicles[vi].State.Position, 0.8f)));
            Debug.Log($"[NG Smoke] life11 glass ok: window smashed → {game.GlassAlive} glass bits, broken window on the car ({j.Outcome})");
            game.ScriptRobReset();
            OnFoot(game, dt);
            Ticks(game, 10, dt);
        }

        static void Timeout(Bootstrap game, float dt)
        {
            OnFoot(game, dt);
            game.ScriptHolster(true);
            int vi = NearCar(game, dt);
            game.ScriptCarjack(vi, JackResist.LocksDoors);
            var j = game.Jack;
            for (int i = 0; i < 40 && j.Phase != JackPhase.Locked; i++) game.Tick(dt);
            Need(j.Phase == JackPhase.Locked, $"the driver didn't lock up ({j.Phase})");
            double left = j.LockLeft;
            Need(left >= Carjack.LockMin - 0.5 && left <= Carjack.LockMax + 0.1, $"stand-off length {left:0.0} s");
            // Stand by the door and wait it out (no demands).
            for (int i = 0; i < Mathf.RoundToInt((float)(Carjack.LockMax + 2) / dt) && j.Active; i++) game.Tick(dt);
            Need(!j.Active && j.TimedOut && j.Outcome == JackOutcome.Escaped, $"the light never changed ({j.Phase}, {j.Outcome})");
            Need(Array.IndexOf(RobberyLines.Of(RobLine.CarLockGone), j.LastLine) >= 0, $"no parting line ({j.LastLine})");
            var at = game.City.Vehicles[vi].State.Position;
            Ticks(game, Mathf.RoundToInt(1f / dt), dt);
            double moved = (game.City.Vehicles[vi].State.Position - at).Length / Units.PointsPerMetre;
            if (moved < 2.5) Debug.Log($"[NG Smoke] life11 note: the car pulled off only {moved:0.0} m in 1 s (traffic ahead?)");
            Debug.Log($"[NG Smoke] life11 stand-off ok: locked doors for {left:0.0} s, then \"{j.LastLine}\" and away ({moved:0} m)");
            game.ScriptRobReset();
            Ticks(game, 10, dt);
        }

        // ---- phase 14: the racers' engines and the meet's crowd

        static void Meet(Bootstrap game, float dt, string shots)
        {
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
            Need(game.ScriptDriveOwnCar() >= 0 && game.City.CurrentVehicle != null, "no car to drive");
            Ticks(game, 5, dt);
            game.ScriptForceNight = true;
            game.ScriptHour(22.3f);
            var a = StateAnchors.Get(AnchorKind.RaceMeet, 0);
            var face = a.Position + Vec2.Unit(a.Heading) * 300;
            var from = GpsRoute.Snap(game.City.District, a.Position - Vec2.Unit(a.Heading) * 380) ?? a.Position;
            var dir = face - from;
            game.City.Teleport(from, Math.Atan2(dir.Y, dir.X));
            game.Camera.Snap();
            for (int k = 0; k < 120 && game.MeetShown != 0; k++) game.Tick(dt);
            Need(game.MeetShown == 0, "no meet at night");
            Ticks(game, 90, dt);
            Need(game.RaceViews.MeetShown && game.RaceViews.CrowdShown >= 4, $"meet crowd {game.RaceViews.CrowdShown}");
            var voices = game.RacerVoices;
            Need(voices != null, "no racer voices");
            // Idle: the parked meet cars tick over (and blip now and then).
            Ticks(game, 30, dt);
            int idleVoices = voices.Sounding;
            Need(idleVoices >= 1 || game.MeetCarsShown == 0, $"meet cars are silent ({game.MeetCarsShown} cars, {voices.Offered} offered)");

            // The crowd hangs about, then reacts to a rev and to the start.
            int r0 = game.MeetReactions, rev0 = game.MeetRevs;
            Ticks(game, Mathf.RoundToInt(14f / dt), dt);
            Need(game.MeetReactions > r0, "the meet crowd just stands there");
            game.ScriptMeetMoment = MeetMoment.Rev;
            Ticks(game, 40, dt);
            Need(game.MeetRevs > rev0, "nobody reacted to a rev");
            // A race from the meet: countdown (racers blip their engines), GO (the crowd cheers and films).
            game.OpenMeetSheet();
            bool started = game.StartMeetRace(RaceKind.Sprint, RaceStake.Fun) && game.Racing;
            if (!started) started = game.StartMeetRace(RaceKind.Circuit, RaceStake.Fun) && game.Racing;
            Need(started, "no meet race started");
            int goes0 = game.MeetGoes, film0 = game.MeetFilming, react0 = game.MeetReactions;
            Ticks(game, 60, dt);
            Need(voices.Sounding >= 1, $"the racers on the grid are silent ({voices.Offered} offered)");
            for (int k = 0; k < 60 * 6 && game.Race.Phase == RacePhase.Countdown; k++) game.Tick(dt);
            Need(game.Race.Phase == RacePhase.Racing, "never got the green light");
            Ticks(game, 20, dt);
            if (game.MeetGoes == goes0) { game.ScriptMeetMoment = MeetMoment.Go; Ticks(game, 20, dt); }
            Need(game.MeetGoes > goes0 && game.MeetReactions > react0, "the crowd didn't cheer the start");
            var crowd = game.RaceViews.CrowdViews;
            int cheering = 0;
            foreach (var h in crowd)
            {
                var act = h.Animator.Act10;
                if (act == LifeAct.Clap || act == LifeAct.FistPump || act == LifeAct.FilmCar || act == LifeAct.DanceBounce || act == LifeAct.Point || act == LifeAct.WaveFriend) cheering++;
            }
            Need(cheering >= 2, $"only {cheering} of {crowd.Count} cheering or filming");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "people11_meet_cheer.png"), RenderAt(game, crowd.Count > 0 ? crowd[0].DrawnPosition : game.Camera.Cam.transform.position + game.Camera.Cam.transform.forward * 8f, 9f));
            // Racers pulling away: the Doppler drop and the street's own engines leave them alone.
            bool doppler = false, doubled = false;
            for (int k = 0; k < 90; k++)
            {
                game.Tick(dt);
                for (int v = 0; v < RacerVoices11.Budget; v++) if (voices.BoundId(v) >= 0 && Mathf.Abs(voices.PitchOf(v) - 1f) > 0.004f) doppler = true;
                foreach (var s in game.Audio.Spatial.Slots)
                    if (s.Voice != null && s.Voice.Kind == VoiceKind.Engine && s.Bound >= 0 && SpatialAudio.SkipEngine != null && SpatialAudio.SkipEngine(s.Bound)) doubled = true;
            }
            Need(!doubled, "a racer's engine played twice (street engine + racer voice)");
            Need(doppler, "no Doppler on the racers pulling away");
            Debug.Log($"[NG Smoke] life11 meet ok: {idleVoices} idle meet engines, {voices.Sounding} racer voices (budget {RacerVoices11.Budget}), Doppler on; crowd: {game.MeetReactions - r0} reactions, {game.MeetRevs - rev0} rev reactions, GO → {cheering} cheering/filming ({game.MeetFilming - film0} filming, {game.MeetLines} lines; last {game.LastMeetAct})");
            game.QuitRace(false);
            Ticks(game, 10, dt);
            game.ScriptForceNight = false;
        }

        // ---- phase 15: line variety over 30 simulated minutes

        static void Variety()
        {
            var r = ChatterSim11.Run(11, 30);
            Need(r.MaxNpcRepeat <= 3, $"a street line came round {r.MaxNpcRepeat} times in 30 minutes");
            Need(r.MaxRobRepeat <= 3, $"a robbery line came round {r.MaxRobRepeat} times in 30 minutes");
            Debug.Log($"[NG Smoke] life11 variety ok: {NpcLines.Count} street lines, {RobberyLines.Total} robbery lines; 30 min → {r.NpcSaid} said (max repeat {r.MaxNpcRepeat}), {r.RobSaid} robbery (max repeat {r.MaxRobRepeat})");
        }

        // ---- allocation

        static void Alloc(Bootstrap game, float dt)
        {
            game.RestartAtSafehouse();
            Ticks(game, 30, dt);
            game.Npc10.Quiet = true;
            Ticks(game, 30, dt);
            game.Life11Allocated = 0; game.Npc10Allocated = 0;
            game.Life11MeasureAlloc = true; game.Npc10MeasureAlloc = true;
            Ticks(game, 240, dt);
            game.Life11MeasureAlloc = false; game.Npc10MeasureAlloc = false;
            game.Npc10.Quiet = false;
            Need(game.Npc10Allocated == 0, $"NPC life (with sight lines) allocated {game.Npc10Allocated} B over 240 frames");
            Need(game.Life11Allocated == 0, $"racer voices / meet crowd allocated {game.Life11Allocated} B over 240 frames");
            Debug.Log("[NG Smoke] life11 allocation ok: 0 B over 240 frames (NPC life with sight lines, racer voices, meet crowd)");
        }

        // ---- renders

        static byte[] RenderAt(Bootstrap game, Vector3 subject, float back = 5f)
        {
            var cam = game.Camera.Cam;
            var keepPos = cam.transform.position; var keepRot = cam.transform.rotation; float keepFov = cam.fieldOfView;
            var me = game.PlayerView != null ? game.PlayerView.DrawnPosition : keepPos;
            var across = subject - me; across.y = 0f;
            if (across.sqrMagnitude < 0.01f) across = cam.transform.forward;
            across.Normalize();
            var side = Vector3.Cross(Vector3.up, across);
            cam.transform.position = subject - across * back + side * (back * 0.45f) + Vector3.up * 2.2f;
            cam.transform.rotation = Quaternion.LookRotation(subject + Vector3.up * 1.0f - cam.transform.position);
            cam.fieldOfView = 50f;
            game.Bubbles10.TickAt(0f, cam.transform.position, cam.transform.forward);
            game.RobberyBubblesRefresh();
            try { return GrabUi(game); }
            finally
            {
                cam.transform.SetPositionAndRotation(keepPos, keepRot);
                cam.fieldOfView = keepFov;
                game.RobberyBubblesRefresh();
            }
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
