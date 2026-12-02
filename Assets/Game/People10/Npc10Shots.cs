using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 NPC life previews (NGBuild.RenderShots through Shots): a varied crowd, two contact sheets of acts
    /// (habits, weather, social; dances and reactions), walkers in different styles, a speech bubble, an outfit
    /// comment, and a stare escalating over 12 frames. Bubbles are the game's own world-space bubbles.
    /// </summary>
    public static class Npc10Shots
    {
        const float Dt = 1f / 30f;

        public static void Add(List<Shots.Shot> list)
        {
            list.Add(new Shots.Shot { Name = "people_npc_crowd", Hour = 16.2f, Build = (root, sky) => Crowd(root) });
            list.Add(new Shots.Shot { Name = "people_npc_walkers", Hour = 15.4f, Build = (root, sky) => Walkers(root) });
            list.Add(new Shots.Shot { Name = "people_npc_bubble", Hour = 17.4f, Build = (root, sky) => Bubble(root) });
            list.Add(new Shots.Shot { Name = "people_npc_outfit", Hour = 14.6f, Build = (root, sky) => Outfit(root) });
            list.Add(Sheet("anim_npc_acts", 15.8f, ActsA));
            list.Add(Sheet("anim_npc_acts2", 15.8f, ActsB));
            list.Add(Sheet("anim_npc_stare", 16.4f, Stare));
        }

        static Shots.Shot Sheet(string name, float hour, Func<Transform, Func<int, (Vector3, Vector3, float)>> setup)
        {
            var shot = new Shots.Shot { Name = name, Hour = hour, Frames = 12 };
            shot.Build = (root, sky) => { shot.Frame = setup(root); return shot.Frame(-1); };
            return shot;
        }

        static Vector3 P(float x, float z) { var p = Shots.Plaza + new Vector3(x, 0f, z); p.y = Shots.GroundAt(p); return p; }

        static HumanAnimator.LifeStyle10 Style(int i, NpcMood mood = NpcMood.Neutral, WeatherFeel w = WeatherFeel.Mild)
        {
            var p = NpcPersona.Of(9000 + i * 37);
            return new HumanAnimator.LifeStyle10
            {
                On = true, Gait = (GaitStyle)(i % Motion10.Gaits), Mood = mood, Carriage = (ArmCarriage)(i % Motion10.Carriages),
                Weather = w, Asym = (Asymmetry)(i % 4), LeftHanded = false, Tempo = p.Tempo,
            };
        }

        sealed class Actor
        {
            public HumanView View;
            public Vector3 Pos;
            public float Yaw, Speed;
            public HumanMotion Motion = HumanMotion.Stand;
        }

        static Actor Make(Transform root, ulong seed, Vector3 pos, float yaw, HumanAnimator.LifeStyle10 style, CarryKind carry = CarryKind.None)
        {
            var v = new HumanView(HumanLook.Random(seed), root, true);
            if (carry != CarryKind.None) v.SetCarry(carry);
            v.Animator.SetLife10(style);
            return new Actor { View = v, Pos = pos, Yaw = yaw };
        }

        static void Step(List<Actor> actors, float dt)
        {
            HumanAnimator.NewFrame10();
            foreach (var a in actors)
            {
                if (a.Speed > 0f) a.Pos += Quaternion.Euler(0f, a.Yaw, 0f) * Vector3.forward * a.Speed * dt;
                var p = a.Pos; p.y = Shots.GroundAt(p);
                a.View.Pose(p, a.Yaw, a.Speed, a.Speed > 0f ? HumanMotion.Walk : a.Motion, dt);
            }
        }

        static void Settle(List<Actor> actors, float seconds) { for (float t = 0f; t < seconds; t += Dt) Step(actors, Dt); }

        // ------------------------------------------------------------ a crowd, all different

        static (Vector3, Vector3, float) Crowd(Transform root)
        {
            HumanAnimator.CarriageBudget = int.MaxValue;
            var actors = new List<Actor>();
            var acts = new[] { LifeAct.PhoneCall, LifeAct.DanceBounce, LifeAct.TieShoe, LifeAct.Laugh, LifeAct.Argue, LifeAct.Argue, LifeAct.Shiver, LifeAct.Selfie, LifeAct.WaveFriend, LifeAct.Stretch };
            var spots = new[] { (-3.4f, 0.4f, 30f), (-2.2f, -0.6f, 10f), (-1.1f, 0.5f, -15f), (0.1f, -0.4f, 160f), (1.2f, 0.3f, -80f), (2.1f, 0.4f, 100f), (3.2f, -0.5f, -20f), (-0.6f, -1.6f, 20f), (1.6f, -1.7f, -35f), (3.6f, -1.6f, 10f) };
            for (int i = 0; i < acts.Length; i++)
            {
                var (x, z, yaw) = spots[i];
                var a = Make(root, 7700UL + (ulong)i * 977UL, P(x, z), yaw, Style(i, (NpcMood)(i % 5), i == 6 ? WeatherFeel.Cold : WeatherFeel.Mild));
                actors.Add(a);
            }
            // Two walkers passing through, one with a coffee.
            var w1 = Make(root, 8811UL, P(-4.5f, 1.6f), 90f, Style(2, NpcMood.Cheerful), CarryKind.Coffee); w1.Speed = 1.35f; actors.Add(w1);
            var w2 = Make(root, 8812UL, P(4.6f, 1.9f), -90f, Style(7, NpcMood.Grumpy)); w2.Speed = 1.5f; actors.Add(w2);
            Settle(actors, 0.5f);
            for (int i = 0; i < acts.Length; i++) actors[i].View.Animator.PlayAct10(acts[i], 20f, i);
            actors[4].View.SetAttention(actors[5].View.HeadPosition);
            actors[5].View.SetAttention(actors[4].View.HeadPosition);
            Settle(actors, 1.6f);
            var eye = Shots.Plaza + new Vector3(0.4f, 1.75f, 7.4f);
            var bubbles = new SpeechBubbles10(root, 3);
            bubbles.Show(actors[4].View, NpcLines.Get(NpcLines.Start(LineCat.ArgueA) + 2).Text, NpcTone.Smug, 20f);
            bubbles.Show(actors[3].View, NpcLines.Get(NpcLines.Start(LineCat.Laugh)).Text, NpcTone.Silly, 20f);
            var at = Shots.Plaza + new Vector3(0f, 0.95f, -0.4f);
            bubbles.TickAt(0.6f, eye, at - eye);
            Canvas.ForceUpdateCanvases();
            return (eye, at, 50f);
        }

        // ------------------------------------------------------------ walking styles

        static (Vector3, Vector3, float) Walkers(Transform root)
        {
            HumanAnimator.CarriageBudget = int.MaxValue;
            var actors = new List<Actor>();
            var gaits = new[] { GaitStyle.Swagger, GaitStyle.Shuffle, GaitStyle.March, GaitStyle.Weary, GaitStyle.Bouncy, GaitStyle.Hunched, GaitStyle.Proud, GaitStyle.Glide };
            var carriages = new[] { ArmCarriage.WideSwing, ArmCarriage.Pockets, ArmCarriage.Natural, ArmCarriage.BehindBack, ArmCarriage.StrapHold, ArmCarriage.Tight, ArmCarriage.Clasped, ArmCarriage.OnePocket };
            var moods = new[] { NpcMood.Cheerful, NpcMood.Tired, NpcMood.Grumpy, NpcMood.Tired, NpcMood.Cheerful, NpcMood.Anxious, NpcMood.Neutral, NpcMood.Neutral };
            for (int i = 0; i < gaits.Length; i++)
            {
                var s = Style(i, moods[i]);
                s.Gait = gaits[i]; s.Carriage = carriages[i]; s.Asym = (Asymmetry)(i % 4);
                var a = Make(root, 6600UL + (ulong)i * 1013UL, P(-3.5f + i * 1.0f, -1.5f + (i % 2) * 0.9f), 0f, s);
                a.Speed = 1.25f + 0.05f * i;
                actors.Add(a);
            }
            Settle(actors, 1.4f);
            return (Shots.Plaza + new Vector3(0.3f, 1.5f, 6.2f), Shots.Plaza + new Vector3(0f, 0.9f, 0.4f), 48f);
        }

        // ------------------------------------------------------------ a speech bubble

        static (Vector3, Vector3, float) Bubble(Transform root)
        {
            HumanAnimator.CarriageBudget = int.MaxValue;
            var actors = new List<Actor>();
            var a = Make(root, 5151UL, P(-0.45f, 0f), 60f, Style(3, NpcMood.Cheerful));
            var b = Make(root, 5152UL, P(0.55f, 0.2f), -110f, Style(8, NpcMood.Neutral));
            actors.Add(a); actors.Add(b);
            Settle(actors, 0.5f);
            a.View.Animator.PlayAct10(LifeAct.Shrug, 20f);
            b.View.Animator.PlayAct10(LifeAct.Laugh, 20f);
            a.View.SetAttention(b.View.HeadPosition);
            b.View.SetAttention(a.View.HeadPosition);
            Settle(actors, 0.9f);
            var eye = Shots.Plaza + new Vector3(0.2f, 1.75f, 3.6f);
            var bubbles = new SpeechBubbles10(root, 2);
            bubbles.Show(a.View, "My horoscope said 'avoid big decisions.' So I had cereal for dinner. Nailed it.", NpcTone.Silly, 20f);
            var at = Shots.Plaza + new Vector3(0f, 1.45f, 0f);
            bubbles.TickAt(0.6f, eye, at - eye);
            Canvas.ForceUpdateCanvases();
            return (eye, at, 44f);
        }

        // ------------------------------------------------------------ an outfit comment

        static (Vector3, Vector3, float) Outfit(Transform root)
        {
            HumanAnimator.CarriageBudget = int.MaxValue;
            var actors = new List<Actor>();
            var look = HumanLook.Player();
            look.Top = TopKind.Tank; look.TopColour = new Color(0.9f, 0.16f, 0.55f);
            look.Jacket = false;
            look.Hat = HatKind.None;
            look.Bottom = BottomKind.BoardShorts; look.BottomColour = new Color(0.14f, 0.2f, 0.34f);
            var player = new HumanView(look, root, true);
            var pa = new Actor { View = player, Pos = P(0.7f, -0.2f), Yaw = -100f };
            var npc = Make(root, 4242UL, P(-0.7f, 0.05f), 75f, Style(5, NpcMood.Cheerful));
            actors.Add(pa); actors.Add(npc);
            Settle(actors, 0.5f);
            npc.View.Animator.PlayAct10(LifeAct.ThumbsUp, 20f);
            npc.View.SetAttention(player.HeadPosition);
            player.SetAttention(npc.View.HeadPosition);
            Settle(actors, 0.8f);
            // The comment the game makes for this outfit (magenta tank top, board shorts): a colour remark, picked by seed.
            var o = new NeonCore.Outfit { Top = 3, TopColour = 0, Bottom = 3, BottomColour = 9, Shoes = 0, ShoeColour = 8, Hat = 0 };
            var persona = NpcPersona.Of(4242); persona.Humour = 0.2f; persona.Warmth = 0.95f; persona.Temper = 0.05f;
            string line = null;
            for (int s = 0; s < 200 && line == null; s++)
            {
                var rng = NpcRng.Of(s);
                line = OutfitTalk.Comment(o, persona, ref rng, WeatherFeel.Mild, 14.6f, out var kind, out bool roast);
                if (kind != OutfitRemark.Colour || roast) line = null;
            }
            line ??= "That magenta is LOUD. In a good way. Like a fire alarm with taste.";
            var eye = Shots.Plaza + new Vector3(0.1f, 1.7f, 3.4f);
            var bubbles = new SpeechBubbles10(root, 2);
            bubbles.Show(npc.View, line, NpcTone.Silly, 20f);
            var at = Shots.Plaza + new Vector3(0f, 1.35f, -0.1f);
            bubbles.TickAt(0.6f, eye, at - eye);
            Canvas.ForceUpdateCanvases();
            return (eye, at, 44f);
        }

        // ------------------------------------------------------------ acts, one per tile

        static Func<int, (Vector3, Vector3, float)> Acts(Transform root, LifeAct[] acts, float[] at)
        {
            HumanAnimator.CarriageBudget = int.MaxValue;
            var actors = new List<Actor>();
            for (int i = 0; i < acts.Length; i++)
            {
                var s = Style(i, NpcMood.Neutral, acts[i] == LifeAct.Shiver ? WeatherFeel.Cold : acts[i] == LifeAct.FanFace ? WeatherFeel.Hot : WeatherFeel.Mild);
                s.Carriage = ArmCarriage.Natural;
                var a = Make(root, 3300UL + (ulong)i * 389UL, P(-16f + i * 3f, 0f), 15f, s, acts[i] == LifeAct.PhoneCall || acts[i] == LifeAct.Selfie || acts[i] == LifeAct.FilmCar ? CarryKind.Phone : CarryKind.None);
                actors.Add(a);
            }
            Settle(actors, 0.4f);
            for (int i = 0; i < acts.Length; i++)
            {
                var info = Motion10.Info(acts[i]);
                actors[i].View.Animator.PlayAct10(acts[i], info.MaxSeconds, 0);
                actors[i].View.Animator.ActTarget10 = actors[i].Pos + new Vector3(3f, 1.2f, 4f);
                if (actors[i].View.Carry == CarryKind.Phone) actors[i].View.SetCarry(CarryKind.None);
            }
            // Each person to the moment that shows their act best.
            var times = new float[acts.Length];
            for (float t = 0f; t < 6f; t += Dt)
            {
                HumanAnimator.NewFrame10();
                for (int i = 0; i < actors.Count; i++)
                {
                    float want = at[i] * Motion10.Info(acts[i]).MaxSeconds;
                    if (times[i] >= want) continue;
                    var a = actors[i];
                    a.View.Pose(a.Pos, a.Yaw, 0f, HumanMotion.Stand, Dt);
                    times[i] += Dt;
                }
            }
            return i =>
            {
                int k = Mathf.Clamp(i, 0, acts.Length - 1);
                var c = actors[k].Pos + Vector3.up * 0.95f;
                var eye = c + Quaternion.Euler(0f, actors[k].Yaw - 25f, 0f) * new Vector3(0f, 0.35f, 3.1f);
                return (eye, c, 42f);
            };
        }

        static Func<int, (Vector3, Vector3, float)> ActsA(Transform root) => Acts(root,
            new[] { LifeAct.TieShoe, LifeAct.Stretch, LifeAct.PhoneCall, LifeAct.Selfie, LifeAct.FilmCar, LifeAct.CheckWatch, LifeAct.PocketSearch, LifeAct.DropAndPick, LifeAct.Shiver, LifeAct.FanFace, LifeAct.Laugh, LifeAct.Argue },
            new[] { 0.5f, 0.3f, 0.4f, 0.3f, 0.5f, 0.5f, 0.3f, 0.42f, 0.5f, 0.5f, 0.35f, 0.4f });

        static Func<int, (Vector3, Vector3, float)> ActsB(Transform root) => Acts(root,
            new[] { LifeAct.DanceBounce, LifeAct.DanceShimmy, LifeAct.DanceArms, LifeAct.DanceTwoStep, LifeAct.WaveFriend, LifeAct.Shrug, LifeAct.Facepalm, LifeAct.Flustered, LifeAct.Flattered, LifeAct.CreepedOut, LifeAct.StareBack, LifeAct.Gasp },
            new[] { 0.4f, 0.4f, 0.4f, 0.4f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.35f });

        // ------------------------------------------------------------ a stare, start to finish

        static Func<int, (Vector3, Vector3, float)> Stare(Transform root)
        {
            HumanAnimator.CarriageBudget = int.MaxValue;
            var player = new HumanView(HumanLook.Player(), root, true);
            var pp = P(1.2f, 0.3f);
            var npcA = Make(root, 2468UL, P(-1.0f, 0f), 80f, Style(4, NpcMood.Neutral));
            var persona = NpcPersona.Of(2468); persona.Temper = 0.95f; persona.Boldness = 0.8f; persona.Vanity = 0.05f; persona.Humour = 0.1f;
            var watch = new StareWatch();
            float th = StareWatch.Threshold(persona);
            var bubbles = new SpeechBubbles10(root, 2);
            var chat = new NpcChat();
            var rng = NpcRng.Of(2468);
            float t = 0f;
            Vector3 eye = Shots.Plaza + new Vector3(1.9f, 1.75f, 2.3f);
            Vector3 stareAt = Shots.Plaza + new Vector3(-0.7f, 1.45f, 0f);
            void Tick(float dt)
            {
                HumanAnimator.NewFrame10();
                player.SetAttention(npcA.View.HeadPosition);
                player.Pose(pp, -95f, 0f, HumanMotion.Stand, dt);
                var ev = watch.Step(true, true, dt, th);
                var a = npcA.View.Animator;
                if (ev == StareEvent.Glance) { a.PlayAct10(LifeAct.DoubleTake, 1.4f); bubbles.Show(npcA.View, "Hm?", NpcTone.Dry, 1.4f); }
                if (ev == StareEvent.Ask) { a.PlayAct10(LifeAct.HandsOnHips, StareWatch.EscalateAfter + 0.4f); bubbles.Show(npcA.View, "You need directions, or a hobby?", NpcTone.Grumpy, 2.6f); }
                if (ev == StareEvent.React)
                {
                    var r = StareWatch.Choose(persona, ref rng);
                    a.PlayAct10(StareWatch.ActFor(r), 4f);
                    int idx = chat.Pick(StareWatch.LineFor(r), persona, NpcMood.Grumpy, ref rng);
                    bubbles.Show(npcA.View, NpcLines.Get(idx).Text, NpcLines.Get(idx).Tone, 4f);
                }
                if (watch.Stage >= 1) npcA.View.SetAttention(player.HeadPosition);
                npcA.View.Pose(npcA.Pos, npcA.Yaw, 0f, HumanMotion.Stand, dt);
                bubbles.TickAt(dt, eye, stareAt - eye);
            }
            float[] times = { 0.6f, 1.2f, 1.6f, 2.4f, 3.4f, th + 0.2f, th + 0.9f, th + 1.8f, th + 2.8f, th + 3.4f, th + 4.4f, th + 5.6f };
            return i =>
            {
                if (i >= 0) { while (t < times[i] - 1e-4f) { Tick(Dt); t += Dt; } }
                else Tick(Dt);
                Canvas.ForceUpdateCanvases();
                return (eye, stareAt, 40f);
            };
        }
    }
}
