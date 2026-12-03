#if UNITY_EDITOR
using System;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The round-10 NPC life part of the Editor smoke test (FeatureSmoke calls Run), through the live game loop: the
    /// crowd gets personalities and walking styles, people start acts on their own, a line goes up in a speech bubble
    /// over a head (NpcVoice), a reaction plays, an outfit comment names the player's clothes, a stare escalates from
    /// a glance to a question to a reaction, the crowd pace hook holds a walker in the simulation, and the NPC life
    /// code allocates nothing per frame. One "[NG Smoke] ... ok" line each; any failure throws.
    /// </summary>
    public static class NpcSmoke10
    {
        static void Need(bool ok, string what) { if (!ok) throw new Exception("npc10: " + what); }

        static void Ticks(Bootstrap g, int n, float dt) { for (int i = 0; i < n; i++) g.Tick(dt); }

        /// <summary>What the crowd around the player looks like (for a failure message).</summary>
        public static string CrowdReport(Bootstrap game)
        {
            var crowd = game.City.Crowd.People;
            int outN = 0, walk = 0, errand = 0, near = 0;
            var me = game.City.PlayerPosition;
            for (int i = 0; i < crowd.Count; i++)
            {
                var q = crowd[i];
                if (!q.IsOut) continue;
                outN++;
                if (q.Mode == PedestrianMode.Walk) walk++;
                if (q.Errand != PedestrianErrand.None) errand++;
                if ((q.Position - me).Length < 40 * Units.PointsPerMetre) near++;
            }
            return $"hour {game.Hour:0.0}, {crowd.Count} in the crowd, {outN} out, {walk} walking, {errand} on errands, {near} within 40 m, "
                + $"{game.Npc10?.Tracked ?? 0} tracked, on foot {game.City.IsOnFoot}, frozen {game.Frozen}, at {me.X / Units.PointsPerMetre:0},{me.Y / Units.PointsPerMetre:0} m";
        }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            float keepHour = game.Hour;
            try { RunAt(game, dt, shots); }
            finally { game.SetHour(keepHour); }
        }

        static void RunAt(Bootstrap game, float dt, string shots)
        {
            game.SetHour(13f);   // the daytime crowd, whatever hour the area before left
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 60, dt); }
            var life = game.Npc10;
            Need(life != null && game.Bubbles10 != null && NpcVoice.Bubbles == game.Bubbles10, "NPC life not set up");

            // 1. Personalities and walking styles on the people around.
            int n = 0;
            while (life.Tracked < 6 && n < 900) { game.Tick(dt); n++; }
            Need(life.Tracked >= 6, $"only {life.Tracked} people got a personality");
            Need(ReferenceEquals(game.City.Crowd.PaceHook, life), "the crowd's pace hook isn't the NPC life");
            int gaits = game.Npc10Gaits();
            Debug.Log($"[NG Smoke] npc10 crowd ok: {life.Tracked} people with personalities, {gaits} walking styles on screen so far ({Motion10.CountCombinations():N0} whole-body states in the vocabulary)");

            // 2. Habits and surprises on their own (40 s of street).
            int acts0 = life.ActsStarted;
            Ticks(game, Mathf.RoundToInt(40f / dt), dt);
            gaits = Mathf.Max(gaits, game.Npc10Gaits());
            // On screen depends on who's in view; the people around must still have varied styles.
            int known = game.Npc10KnownGaits();
            // Styles are given to the people drawn close by (the far crowd is a cheaper version), so how many show
            // depends on who walks past; the persona mix itself is unit-tested (Npc10Tests).
            Need(gaits >= 2, $"walking styles too uniform ({gaits} on screen, {known} among the people around; {CrowdReport(game)})");
            if (gaits < 3) Debug.Log($"[NG Smoke] npc10 note: only {gaits} walking styles in view this run");
            Need(life.ActsStarted - acts0 >= 3, $"people barely did anything ({life.ActsStarted - acts0} acts in 40 s)");
            Debug.Log($"[NG Smoke] npc10 acts ok: {life.ActsStarted - acts0} acts in 40 s ({life.Surprises} surprises, {life.Holds} stops, {life.Dances} dances, {life.LinesSaid} lines; last {life.LastAct})");

            // 3. A line in a bubble over someone's head, and a reaction (the public API).
            int tries = 0;
            HumanView view = null; int id = -1;
            while (!game.Npc10Nearest(out id, out view, 1.5f) && tries++ < 300) game.Tick(dt);
            Need(view != null, "nobody near enough to talk to");
            Need(NpcVoice.Say(view, "Smoke test. Please ignore the smoke.", NpcTone.Silly), "NpcVoice.Say refused");
            Ticks(game, 8, dt);
            Need(game.Bubbles10.TextOver(view) == "Smoke test. Please ignore the smoke.", "the bubble isn't over the speaker");
            Need(NpcVoice.React(view, LifeAct.Shrug, 1.6f), "NpcVoice.React refused");
            Ticks(game, 12, dt);
            Need(view.Animator.Act10 == LifeAct.Shrug && view.Animator.Act10Weight > 0.2f, $"the shrug isn't playing ({view.Animator.Act10}, {view.Animator.Act10Weight:0.00})");
            if (shots != null) { Directory.CreateDirectory(shots); File.WriteAllBytes(Path.Combine(shots, "play_npc_bubble.png"), Shots.Grab(game.Camera.Cam)); }
            NpcVoice.Hush(view);
            Debug.Log("[NG Smoke] npc10 voice ok: a line over a head, a shrug");

            // 4. An outfit comment.
            Ticks(game, 30, dt);
            string line = null;
            for (int k = 0; k < 120 && line == null; k++)
            {
                if (game.Npc10Nearest(out id, out view, 1.0f)) line = life.ForceOutfitComment(id);
                if (line == null) game.Tick(dt);
            }
            Need(!string.IsNullOrEmpty(line), "no outfit comment");
            Ticks(game, 6, dt);
            Need(game.Bubbles10.LastText == line, "the outfit comment isn't in a bubble");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_npc_outfit.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] npc10 outfit ok ({life.LastOutfitKind}): \"{line}\"");

            // 5. Staring: a glance, then a question, then a reaction (the camera's aim is unit-tested; here the stare
            //    target is forced so the whole chain runs in the live loop).
            Ticks(game, Mathf.RoundToInt(4f / dt), dt);
            Need(game.Npc10Nearest(out id, out view, 1.5f), "nobody to stare at");
            int g0 = life.Glances, a0 = life.Asks, r0 = life.StareReactions;
            life.StareOverride = id;
            life.HoldForTest(id, 14f);
            for (int k = 0; k < Mathf.RoundToInt(10f / dt) && life.StareReactions == r0; k++) game.Tick(dt);
            life.StareOverride = -1;
            Need(life.Glances > g0, "no glance back");
            Need(life.Asks > a0, "never asked what the player wants");
            Need(life.StareReactions > r0 && life.LastStareId == id, "no reaction to a long stare");
            Ticks(game, 20, dt);
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_npc_stare.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] npc10 stare ok: glance, \"can I help you\", then {life.LastReaction} ({view.Animator.Act10})");

            // 6. The pace hook holds a walker in the simulation itself.
            Vec2? p0 = null, p1 = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                // A walker who is dodging a car or fleeing moves whatever the hold says: try someone else.
                Need(game.Npc10Nearest(out id, out view, 1.0f), "nobody to hold");
                life.HoldForTest(id, 3f);
                game.Tick(dt);
                p0 = game.Npc10SimPosition(id);
                Ticks(game, Mathf.RoundToInt(1.5f / dt), dt);
                p1 = game.Npc10SimPosition(id);
                if (p0.HasValue && p1.HasValue && (p1.Value - p0.Value).Length < 0.5) break;
                Ticks(game, 30, dt);
            }
            Need(p0.HasValue && p1.HasValue && (p1.Value - p0.Value).Length < 0.5, "a held walker kept walking");
            life.HoldForTest(id, 0f);
            Debug.Log("[NG Smoke] npc10 pace hook ok: a walker stopped in the sim");

            // 7. Allocation of the NPC life code (chatter off: a new line's text is the one allocation, once per line).
            life.Quiet = true;
            Ticks(game, 60, dt);
            game.Npc10Allocated = 0;
            game.Npc10MeasureAlloc = true;
            Ticks(game, 300, dt);
            game.Npc10MeasureAlloc = false;
            life.Quiet = false;
            Need(game.Npc10Allocated == 0, $"NPC life allocated {game.Npc10Allocated} bytes over 300 frames");
            Debug.Log($"[NG Smoke] npc10 allocation ok: 0 B over 300 frames ({life.Tracked} people)");
        }
    }
}
#endif
