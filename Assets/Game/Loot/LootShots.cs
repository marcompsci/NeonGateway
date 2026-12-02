using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 loot previews (added to Shots.All): a cash stash glowing faintly as the player looks at it, a junkyard
    /// tow (the tow truck with a wreck on its wheel-lift), the rebuild stages of one car (wreck, frame, engine, body,
    /// paint), the watch case at home, and close-ups of the invented watches. The safe/clue and keep-or-sell renders
    /// include the UI, so the smoke test (Meta/LootSmoke9.cs) takes those from the running game.
    /// </summary>
    public static class LootShots
    {
        const float Step = 1f / 60f;

        public static void Add(List<Shots.Shot> list)
        {
            list.Add(new Shots.Shot { Name = "cash_stash_glow", Hour = 21.5f, Build = (root, sky) => StashGlow(root) });
            list.Add(new Shots.Shot { Name = "junkyard_tow", Hour = 16.2f, Build = (root, sky) => Tow(root) });
            list.Add(Seq("rebuild_stages", 15.5f, Rebuild));
            list.Add(new Shots.Shot { Name = "watch_case_home", Hour = 20.5f, Build = (root, sky) => CaseHome(root) });
            list.Add(Seq("watch_closeups", 14f, Closeups));
        }

        static Shots.Shot Seq(string name, float hour, Func<Transform, (int, Func<int, (Vector3, Vector3, float)>)> build)
        {
            Func<int, (Vector3, Vector3, float)> frame = null;
            var shot = new Shots.Shot { Name = name, Hour = hour };
            shot.Build = (root, sky) =>
            {
                var (n, f) = build(root);
                frame = f;
                shot.Frames = n;
                sky.SetHour(hour);
                return (Vector3.zero, Vector3.forward, 50f);
            };
            shot.Frame = i =>
            {
                foreach (var c in Camera.allCameras) c.nearClipPlane = 0.01f;
                return frame(i);
            };
            return shot;
        }

        static LootState Demo(ulong seed)
        {
            var s = new LootState { Seed = seed };
            return s;
        }

        // MARK: Cash stash glow

        static (Vector3, Vector3, float) StashGlow(Transform root)
        {
            var holder = new GameObject("StashRoom").transform;
            holder.SetParent(root, false);
            holder.localPosition = new Vector3(0, -300f, 0);
            var s = Demo(0x57A54);
            var stashes = Stashes.In(s, AnchorKind.House, 0);
            // Make sure the mattress is one of them (it's what the frame looks at).
            if (stashes.FindIndex(d => d.Spot == StashSpot.Mattress) < 0) stashes[0] = new StashDef(Stashes.IdOf(AnchorKind.House, 0, StashSpot.Mattress), AnchorKind.House, 0, StashSpot.Mattress, 640);
            var room = LootRooms.Build(holder, AnchorKind.House, 0, Safes.For(s, AnchorKind.House, 0), null, stashes);
            int k = stashes.FindIndex(d => d.Spot == StashSpot.Mattress);
            var stand = room.Stand["stash" + k];
            var target = room.Target["stash" + k];
            // The player standing at the bed, looking at it: the glow is as bright as it gets (faint by design).
            var dir = target - stand; dir.y = 0;
            float cos = 1f;
            float glow = (float)Stashes.Glow(dir.magnitude * 0.9f, cos);
            for (int i = 0; i < room.Glows.Count; i++) { var c = room.Glows[i].color; c.a = i == k ? glow : 0f; room.Glows[i].color = c; }
            var me = new HumanView(HumanLook.Player(), root, true);
            var at = room.World(stand + dir.normalized * 0.25f);
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            me.Animator.Ground = null;
            for (int i = 0; i < 20; i++) me.Pose(at, yaw, 0, HumanMotion.Stand, Step);
            Debug.Log($"[NG R9] stash glow: {stashes[k].Spot} alpha {glow:0.00}, {stashes.Count} spots");
            var eye = room.World(stand + new Vector3(1.1f, 1.7f, -1.4f));
            return (eye, room.World(target + Vector3.up * 0.1f), 56f);
        }

        // MARK: Junkyard tow

        static (Vector3, Vector3, float) Tow(Transform root)
        {
            var at = new Vector3(52f, 0f, 124f);
            var truck = new VehicleView(Bootstrap.ModelFor(VehicleID.TowTruck), new Color(0.95f, 0.62f, 0.12f), root);
            var wreck = new VehicleView(Bootstrap.ModelFor(VehicleID.Bruiser), new Color(0.32f, 0.18f, 0.12f), root);
            float yaw = 90f;
            var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            float back = (float)(TowHitch.TowPointBack(TowKind.WheelLift) + TowHitch.BarLength(TowKind.WheelLift)) * Units.Metre;
            for (int k = 0; k < 6; k++) { truck.Pose(at, yaw, 2f, 0f, false, false, Step); wreck.Pose(at - fwd * back, yaw, 2f, 0f, false, false, Step); }
            // Front wheels up on the lift.
            wreck.Root.transform.rotation = Quaternion.Euler(-6f, yaw, 0f);
            wreck.Root.transform.position += Vector3.up * 0.25f;
            var dmg = new DamageState();
            for (int k = 0; k < 8; k++) dmg.AddImpact((k % 2 == 0 ? -1 : 1) * 0.85, 0.5 + 0.1 * (k % 3), -1.8 + k * 0.5, 1.0, 2.3);
            dmg.Hull = 5;
            wreck.ShowDamage(dmg);
            wreck.SetPaint(new Color(0.36f, 0.22f, 0.15f), 0.12f, 0.2f);
            // A couple of crushed cars and a chain-link fence: the yard.
            var b = new MeshBuilder();
            var rust = Mats.Lit("loot.rust", new Color(0.42f, 0.22f, 0.12f), 0.15f);
            var blue = Mats.Lit("loot.crush.blue", new Color(0.18f, 0.25f, 0.4f), 0.2f);
            var m = Matrix4x4.TRS(at + new Vector3(-6f, 0, 7f), Quaternion.identity, Vector3.one);
            PropKit.Box(b, m, rust, new Vector3(0, 0, 0), new Vector3(3.6f, 1.1f, 1.7f));
            PropKit.Box(b, m, blue, new Vector3(0.2f, 1.1f, 0.1f), new Vector3(3.4f, 2.0f, 1.6f));
            PropKit.Box(b, m, rust, new Vector3(4f, 0, -0.2f), new Vector3(7.4f, 1.2f, 1.6f));
            for (int i = 0; i < 9; i++) PropKit.Bar(b, m, PropKit.Steel, new Vector3(-2f + i * 2f, 0, 2.6f), new Vector3(-2f + i * 2f, 2.4f, 2.6f), 0.04f, 6);
            PropKit.Q(b, m, Mats.Lit("loot.chain", new Color(0.55f, 0.57f, 0.6f), 0.3f), new Vector3(-2f, 0, 2.6f), new Vector3(14f, 0, 2.6f), new Vector3(14f, 2.4f, 2.6f), new Vector3(-2f, 2.4f, 2.6f), Vector3.back);
            b.MergePlain(Mats.PlainCity());
            b.Bake("Yard", root, true, true);
            var side = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            return (at - fwd * 2.5f - side * 9f + Vector3.up * 2.4f, at - fwd * 3.2f + Vector3.up * 0.8f, 48f);
        }

        // MARK: Rebuild stages

        static (int, Func<int, (Vector3, Vector3, float)>) Rebuild(Transform root)
        {
            var at = new Vector3(46f, 0f, 118f);
            var car = new VehicleView(Bootstrap.ModelFor(VehicleID.Arc), new Color(0.4f, 0.4f, 0.42f), root);
            for (int k = 0; k < 6; k++) car.Pose(at, 60f, 0f, 0f, false, false, Step);
            var eye = at + new Vector3(-5.2f, 2.2f, -3.4f);
            var look = at + Vector3.up * 0.6f;
            return (5, i =>
            {
                // 0 wreck (rust, dents) → 1 frame straightened → 2 engine in → 3 body panels (primer) → 4 paint.
                var d = new DamageState();
                int dents = i == 0 ? 9 : i == 1 ? 6 : i == 2 ? 4 : 0;
                for (int k = 0; k < dents; k++) d.AddImpact((k % 2 == 0 ? -1 : 1) * 0.85, 0.45 + 0.08 * (k % 4), -1.9 + k * 0.45, 0.95, 2.3);
                d.Hull = dents / 2;
                car.ShowDamage(d);
                if (i == 0) car.SetPaint(new Color(0.38f, 0.22f, 0.14f), 0.1f, 0.2f);
                else if (i < 3) car.SetPaint(new Color(0.34f, 0.34f, 0.36f), 0.15f, 0.3f);
                else if (i == 3) car.SetPaint(new Color(0.62f, 0.62f, 0.6f), 0.2f, 0f);
                else car.SetPaint(new Color(0.05f, 0.55f, 0.62f), 0.85f, 0.25f);
                Debug.Log($"[NG R9] rebuild stage {i}: {(i == 0 ? "wreck" : Junkyards.StageName((RebuildStage)(i - 1)))}");
                return (eye, look, 42f);
            });
        }

        // MARK: Watch case at home

        static (Vector3, Vector3, float) CaseHome(Transform root)
        {
            var holder = new GameObject("Home").transform;
            holder.SetParent(root, false);
            holder.localPosition = new Vector3(0, -300f, 0);
            var info = Interiors.Build(InteriorKind.Home, holder);
            var s = Demo(7);
            for (int i = 0; i < 12 && i < Watches.All.Count; i++) s.Stored.Add(Watches.All[i * 2 % Watches.All.Count].Item);
            var caseGo = LootRooms.WatchCase(info.Root.transform, s);
            caseGo.transform.localPosition = new Vector3(Interiors.Size(InteriorKind.Home).x * 0.5f - 0.35f, 0, 1.6f);
            caseGo.transform.localRotation = Quaternion.Euler(0, -90f, 0);
            var c = caseGo.transform;
            var eye = c.TransformPoint(new Vector3(0.15f, 1.75f, -1.15f));
            return (eye, c.TransformPoint(new Vector3(0, 0.9f, 0)), 46f);
        }

        // MARK: Watch close-ups

        static (int, Func<int, (Vector3, Vector3, float)>) Closeups(Transform root)
        {
            var studio = new GameObject("WatchStudio").transform;
            studio.SetParent(root, false);
            studio.localPosition = new Vector3(0, -260f, 0);
            var b = new MeshBuilder();
            PropKit.Box(b, Matrix4x4.identity, Mats.Lit("loot.studio", new Color(0.08f, 0.07f, 0.1f), 0.3f), new Vector3(-3, -0.05f, -3), new Vector3(3, 0, 3));
            PropKit.Box(b, Matrix4x4.identity, Mats.Lit("loot.studio.wall", new Color(0.12f, 0.1f, 0.15f), 0.2f), new Vector3(-3, 0, 2.9f), new Vector3(3, 3, 3));
            b.MergePlain(Mats.PlainCity());
            b.Bake("Studio", studio, false, true);
            int[] pick = { 0, 2, 7, 11, 13, 17, 18, 21 };
            var spots = new Vector3[pick.Length];
            for (int i = 0; i < pick.Length; i++)
            {
                var w = Watches.All[pick[i] % Watches.All.Count];
                var holder = new GameObject("W" + i).transform;
                holder.SetParent(studio, false);
                holder.localPosition = new Vector3(-2.1f + (i % 4) * 1.4f, 0.01f, -1f + (i / 4) * 1.6f);
                holder.localScale = Vector3.one * 6f;
                WatchModels.Build(w, holder);
                spots[i] = holder.position;
                Debug.Log($"[NG R9] watch {w.FullName}: {w.Case} {w.Metal}, {w.Complication}, ¢{w.Value:N0}");
            }
            foreach (var (pos, col, inten) in new[] { (new Vector3(0, 2.4f, -1.6f), new Color(1f, 0.95f, 0.88f), 2.4f), (new Vector3(-2.5f, 1.4f, 1.5f), new Color(0.7f, 0.8f, 1f), 1.2f), (new Vector3(2.5f, 1.2f, 0.5f), new Color(1f, 0.8f, 0.7f), 1.0f) })
            {
                var l = new GameObject("Key").AddComponent<Light>();
                l.transform.SetParent(studio, false);
                l.transform.localPosition = pos;
                l.type = LightType.Point; l.color = col; l.intensity = inten; l.range = 8f; l.shadows = LightShadows.None;
            }
            return (pick.Length, i =>
            {
                var at = spots[i];
                return (at + new Vector3(0.06f, 0.42f, -0.2f), at + new Vector3(0, 0.02f, 0.01f), 34f);
            });
        }
    }
}
