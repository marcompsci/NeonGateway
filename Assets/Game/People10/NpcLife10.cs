using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 NPC life, the street side. Bootstrap hands every posed pedestrian to Drive (after CrowdDirector), and
    /// this gives each one a personality (NeonCore NpcPersona), a brain (habits, mood swings, surprises, reactions),
    /// a walking signature and acts on their animator, the occasional line in a speech bubble, comments on the
    /// player's outfit, and a reaction when the player stares at them too long. It also implements the crowd's
    /// pace hook, so someone can stop to tie a shoe or break into a jog for real in the simulation.
    /// Pooled per person, no allocation per frame (a line allocates its text once when it goes up).
    /// </summary>
    public sealed class NpcLife10 : ICrowdPace
    {
        /// <summary>What the street knows this frame (filled by Bootstrap).</summary>
        public struct Frame
        {
            public Vector3 CamPos, CamFwd, PlayerHead, PlayerFwd;
            public bool OnFoot, Playing, Combat, Festival, Music, Subtitles, HasOutfit;
            public float CarSpeed, Hour;
            public Vector3 CarPos;
            public LineCat CarKind;   // CarBus... CarBike, or None for an ordinary car
            public bool CarFancy, CarBeat;
            public WeatherFeel Weather;
            public Outfit Outfit;
            public int Day;
        }

        sealed class Npc
        {
            public int Id;
            public HumanView View;
            public HumanLook Look;
            public readonly NpcBrain Brain = new NpcBrain();
            public NpcRng Rng;
            public StareWatch Stare;
            public float Threshold, LastSeen, Hold, Jog, ChatCool, LookPlayer, ShyT, NosyCool, CompanyT, ReplyT, LeaveAfter;
            public int ReplyLine = -1, CompanyId = -1, CrashSeen;
            public bool Company, WasDodging, CarNear, PlayerNear;
            public NpcMood ShownMood;
            public WeatherFeel ShownWeather;
            public PropHeld Prop;
            public bool Applied;
        }

        readonly Dictionary<int, Npc> npcs = new Dictionary<int, Npc>(256);
        readonly Dictionary<HumanView, Npc> byView = new Dictionary<HumanView, Npc>(256);
        readonly Stack<Npc> spare = new Stack<Npc>(64);
        readonly List<int> stale = new List<int>(32);
        public readonly NpcChat Chat = new NpcChat();
        public readonly SpeechBubbles10 Bubbles;
        Frame f;
        NpcRng rng = NpcRng.Of(10, 10);
        float time, cleanT, outfitCool = 12f, carLineCool;
        int stareId = -1, candId = -1, crashSeq, lastOutfitHash, commentedHash;
        float candScore;
        Vector3 crashAt;
        int frameSeen = -1;

        // ---- for the smoke test and the performance overlay
        public int Tracked => npcs.Count;
        public int ActsStarted { get; private set; }
        public int Surprises { get; private set; }
        public int LinesSaid { get; private set; }
        public int OutfitComments { get; private set; }
        public int Glances { get; private set; }

        /// <summary>Distinct walking styles among the people being tracked (smoke and notes).</summary>
        public int DistinctGaits()
        {
            int mask = 0;
            foreach (var kv in npcs) mask |= 1 << (int)kv.Value.Brain.Persona.Gait;
            int n = 0;
            for (int i = 0; i < 16; i++) if ((mask & (1 << i)) != 0) n++;
            return n;
        }
        public int Asks { get; private set; }
        public int StareReactions { get; private set; }
        public int Dances { get; private set; }
        public int Holds { get; private set; }
        public string LastOutfitLine { get; private set; }
        public OutfitRemark LastOutfitKind { get; private set; }
        public StareReaction LastReaction { get; private set; }
        public int LastStareId { get; private set; } = -1;
        public LifeAct LastAct { get; private set; }
        /// <summary>Test hook: treat this pedestrian as the one being stared at (-1 = use the camera).</summary>
        public int StareOverride = -1;
        /// <summary>No chatter (allocation measurements; the line text is the only thing that allocates).</summary>
        public bool Quiet;
        /// <summary>Round 11: Settings › People (chatter on / fewer / off, outfit comments). Set by PeopleSettings11.</summary>
        public PeoplePrefs11 Prefs = new PeoplePrefs11();
        /// <summary>Round 11: lines and comments skipped because the speaker was out of sight behind a building.</summary>
        public int HiddenSkips { get; private set; }
        /// <summary>Round 11: stares not counted because a wall was in the way.</summary>
        public int StaresBlocked { get; private set; }
        /// <summary>Round 11: test hook - skip the sight-line checks (-1 = check).</summary>
        public bool IgnoreSight;
        public const float BaseGap = 2.4f;
        public const int BaseMaxUp = 3;
        /// <summary>The stare the camera found this frame (-1 none).</summary>
        public int StaredAt => stareId;

        public NpcLife10(SpeechBubbles10 bubbles)
        {
            Bubbles = bubbles;
            for (int i = 0; i < 64; i++) spare.Push(new Npc());   // pooled up front: people coming into view allocate nothing
        }

        public void Reset()
        {
            foreach (var kv in npcs) Release(kv.Value);
            npcs.Clear(); byView.Clear();
            Chat.Reset();
            Bubbles?.Clear();
            stareId = candId = -1; candScore = 0f; outfitCool = 12f; carLineCool = 0f;
        }

        void Release(Npc n)
        {
            if (n.View != null && n.View.Animator != null)
            {
                n.View.Animator.SetLife10(default);
                n.View.Animator.PlayAct10(LifeAct.None, 0f);
                n.View.Animator.ActTarget10 = null;
            }
            if (n.View != null) byView.Remove(n.View);
            n.View = null; n.Look = null;
            spare.Push(n);
        }

        /// <summary>Once a frame before Drive (Bootstrap calls it lazily from the first Drive).</summary>
        public void Begin(in Frame frame, float dt)
        {
            f = frame;
            time += dt;
            stareId = StareOverride >= 0 ? StareOverride : candId;
            candId = -1; candScore = 0f;
            if (outfitCool > 0f) outfitCool -= dt;
            if (carLineCool > 0f) carLineCool -= dt;
            Chat.Gap = Prefs.Gap(BaseGap);          // round 11: Settings › People
            Chat.MaxUp = Prefs.MaxUp(BaseMaxUp);
            Chat.Tick(dt, Bubbles != null ? Bubbles.Up : 0);
            int h = f.HasOutfit ? OutfitTalk.Hash(f.Outfit) : 0;
            if (h != lastOutfitHash) { if (lastOutfitHash != 0 && h != 0) { outfitCool = Mathf.Min(outfitCool, 6f); } lastOutfitHash = h; }
            cleanT -= dt;
            if (cleanT <= 0f)
            {
                cleanT = 2f;
                stale.Clear();
                foreach (var kv in npcs) if (time - kv.Value.LastSeen > 3f) stale.Add(kv.Key);
                for (int i = 0; i < stale.Count; i++) { var n = npcs[stale[i]]; npcs.Remove(stale[i]); Release(n); }
            }
        }

        /// <summary>A crash the street heard (Bootstrap, from the sim's events).</summary>
        public void Crash(Vector3 at)
        {
            crashAt = at; crashSeq++;
            Chat.Note(Gossip.Crash);
        }

        public double PaceScale(int id)
        {
            if (!npcs.TryGetValue(id, out var n)) return 1;
            if (n.Hold > 0f) return 0;
            if (n.Jog > 0f) return 2.4;
            return 1;
        }

        /// <summary>Test hook: hold a walker (0 = release).</summary>
        public void HoldForTest(int id, float seconds) { if (npcs.TryGetValue(id, out var n)) n.Hold = seconds; }

        public bool PersonaOf(HumanView v, out NpcPersona p, out NpcMood mood)
        {
            if (v != null && byView.TryGetValue(v, out var n)) { p = n.Brain.Persona; mood = n.Brain.Mood; return true; }
            p = default; mood = NpcMood.Neutral; return false;
        }

        public void NoteSpoken(HumanView v) { if (v != null && byView.TryGetValue(v, out var n)) n.ChatCool = Mathf.Max(n.ChatCool, 20f); }

        public void NoteReact(HumanView v, LifeAct act, float seconds, Vector3? lookAt)
        {
            if (v == null || !byView.TryGetValue(v, out var n)) { if (lookAt.HasValue && v != null) v.SetAttention(lookAt); return; }
            var info = Motion10.Info(act);
            float secs = seconds > 0f ? seconds : (info.MinSeconds + info.MaxSeconds) * 0.5f;
            n.Brain.Occupy(act, secs, info.Standing ? secs + 0.3f : 0f);
            if (info.Standing) n.Hold = Mathf.Max(n.Hold, secs + 0.3f);
            if (lookAt.HasValue) n.LookPlayer = Mathf.Max(n.LookPlayer, secs);
        }

        /// <summary>Per pedestrian, after CrowdDirector.Drive. `motion` is what the sim has them doing.</summary>
        public void Drive(int id, HumanView view, HumanMotion motion, float dt)
        {
            if (view == null || view.Animator == null) return;
            if (!npcs.TryGetValue(id, out var n))
            {
                n = spare.Count > 0 ? spare.Pop() : new Npc();
                n.Id = id; n.View = null; n.Applied = false;
                npcs[id] = n;
            }
            n.LastSeen = time;
            var anim = view.Animator;
            if (n.View != view || !ReferenceEquals(n.Look, view.Look)) Adopt(n, id, view);
            // Round 10 integration: a pooled view restarted under the same person (Restart clears the style) walks
            // with the default gait again: put this person's style back.
            else if (!view.Animator.Life10.On) ApplyStyle(n, view.Animator);

            var pos = view.DrawnPosition;
            var head = view.HeadPosition;
            float speed = anim.GroundSpeed;
            bool down = motion == HumanMotion.Down || motion == HumanMotion.Cower || view.DownAmount > 0.3f;
            bool flee = motion == HumanMotion.Flee;
            if (n.Hold > 0f) n.Hold -= dt;
            if (n.Jog > 0f) n.Jog -= dt;
            if (n.ChatCool > 0f) n.ChatCool -= dt;
            if (n.LookPlayer > 0f) n.LookPlayer -= dt;
            if (n.NosyCool > 0f) n.NosyCool -= dt;
            if (down || flee)
            {
                if (anim.Act10 != LifeAct.None) anim.PlayAct10(LifeAct.None, 0f);
                n.Hold = 0f; n.Jog = 0f; n.LookPlayer = 0f;
                Bubbles?.Hush(view);
                return;
            }

            // ---- what they sense
            var toPlayer = f.PlayerHead - head;
            float pd = toPlayer.magnitude;
            var ctx = new NpcContext
            {
                Standing = speed < 0.25f, Walking = speed > 0.5f, Hour = f.Hour, Weather = n.ShownWeather, Festival = f.Festival,
                PlayerDistance = pd, PlayerOnFoot = f.OnFoot, PlayerCarSpeed = f.CarSpeed, PlayerCarFancy = f.CarFancy, Prop = n.Prop,
            };
            if (f.Music && !f.OnFoot && f.CarSpeed < 8f)
            {
                float md = Vector3.Distance(pos, f.CarPos);
                if (md < 14f) ctx.MusicDistance = Mathf.Max(0.5f, md);
            }
            bool dodging = view.Dodging;
            if (dodging && !n.WasDodging) { ctx.NearMiss = true; Chat.Note(Gossip.NearMiss); }
            n.WasDodging = dodging;
            if (crashSeq != n.CrashSeen)
            {
                n.CrashSeen = crashSeq;
                if ((crashAt - pos).sqrMagnitude < 28f * 28f) ctx.Crash = true;
            }
            n.CompanyT -= dt;
            if (n.CompanyT <= 0f) { n.CompanyT = 0.5f + n.Rng.F() * 0.3f; FindCompany(n, pos); }
            ctx.Company = n.Company;
            bool speaking = Bubbles != null && Bubbles.IsSpeaking(view);
            ctx.Busy = n.Stare.Stage > 0 || n.LeaveAfter > 0f || (speaking && !ctx.NearMiss);

            // Mood and weather changes re-shape the walk.
            if (n.Brain.Mood != n.ShownMood) { n.ShownMood = n.Brain.Mood; ApplyStyle(n, anim); }

            // ---- the brain
            var it = n.Brain.Step(dt, ctx);
            if (it.Act != LifeAct.None)
            {
                anim.PlayAct10(it.Act, it.Seconds, n.Rng.Below(4));
                ActsStarted++; LastAct = it.Act;
                if (Motion10.Info(it.Act).Kind == ActKind.Dance) Dances++;
                if (it.Surprise) Surprises++;
                anim.ActTarget10 = it.AtPlayer ? (f.OnFoot ? f.PlayerHead : f.CarPos + Vector3.up * 0.8f) : (Vector3?)null;
                if (it.AtPlayer) n.LookPlayer = Mathf.Max(n.LookPlayer, it.Seconds);
                if (it.Hold > 0f) { n.Hold = Mathf.Min(12f, it.Hold); Holds++; }
                if (it.Say != LineCat.None)
                {
                    if (it.Say == LineCat.ArgueA) StartArgument(n, view);
                    else Speak(n, view, it.Say, it.AtPlayer || it.Say == LineCat.NearMiss || it.Say == LineCat.Crash);
                }
            }
            if (it.Jog > 0f) n.Jog = it.Jog;
            if (anim.Act10 != LifeAct.None && anim.ActTarget10.HasValue && (anim.Act10 == LifeAct.FilmCar || anim.Act10 == LifeAct.Point))
                anim.ActTarget10 = f.OnFoot ? f.PlayerHead : f.CarPos + Vector3.up * 0.8f;
            if (n.LeaveAfter > 0f) { n.LeaveAfter -= dt; if (n.LeaveAfter <= 0f) { n.Hold = 0f; n.Jog = 7f; } }

            // An argument reply due.
            if (n.ReplyLine >= 0)
            {
                n.ReplyT -= dt;
                if (n.ReplyT <= 0f)
                {
                    var l = NpcLines.Get(n.ReplyLine);
                    if (Bubbles != null && !Quiet && Prefs.Allows(LineCat.ArgueB) && Bubbles.Show(view, Loc.T(l.Text), l.Tone)) { Chat.Mark(n.ReplyLine); LinesSaid++; }
                    anim.PlayAct10(n.Rng.Chance(0.5f) ? LifeAct.WhatPalms : LifeAct.Argue, 3f);
                    n.Hold = Mathf.Max(n.Hold, 3.4f);
                    n.ReplyLine = -1;
                }
            }

            // ---- staring
            bool eligible = f.Playing && !f.Combat && (f.OnFoot || f.CarSpeed < 3f);
            if (eligible)
            {
                var dir = head - f.CamPos;
                float dc = dir.magnitude;
                if (dc > 0.1f)
                {
                    float dot = Vector3.Dot(f.CamFwd, dir / dc);
                    float dist = f.OnFoot ? pd : dc;
                    float sc = StareWatch.Looking(dot, dist) ? dot : 0f;
                    // The player's own face pointed at them counts too (first person, a still body).
                    if (sc <= 0f && f.OnFoot && pd > 0.3f)
                    {
                        float bdot = Vector3.Dot(f.PlayerFwd, -toPlayer / pd);
                        if (StareWatch.Looking(bdot, pd, 6f)) sc = bdot - 0.001f;
                    }
                    // Round 11: nobody feels a stare through a wall (eye to eye: the player's head, or the car's cabin).
                    if (sc > candScore)
                    {
                        var eye = f.OnFoot ? f.PlayerHead : f.CarPos + Vector3.up * 1.1f;
                        if (IgnoreSight || StareOverride == id || Sight11.Clear(eye, head)) { candScore = sc; candId = id; }
                        else StaresBlocked++;
                    }
                }
            }
            // They have to be able to see the player to feel stared at (not someone walking straight away).
            bool canSee = pd > 0.3f && Vector3.Dot(view.Root.transform.forward, toPlayer / pd) > -0.35f;
            var ev = n.Stare.Step(id == stareId && (canSee || StareOverride == id), eligible, dt, n.Threshold);
            if (ev != StareEvent.None) OnStare(n, view, ev);
            if (n.Stare.Stage > 0 && n.Stare.Stage < 3 && id == stareId) n.LookPlayer = Mathf.Max(n.LookPlayer, 0.3f);

            // ---- outfit comments, greetings and callbacks (on foot, close, facing the player)
            bool facing = pd > 0.3f && Vector3.Dot(view.Root.transform.forward, toPlayer / pd) > 0.25f;
            bool seen = Vector3.Dot(f.CamFwd, (head - f.CamPos).normalized) > 0.3f;
            if (f.Playing && f.OnFoot && !f.Combat && !ctx.Busy && anim.Act10 == LifeAct.None)
            {
                if (f.HasOutfit && Prefs.OutfitComments && outfitCool <= 0f && pd > 1.4f && pd < 6.5f && facing && seen)
                {
                    var p = n.Brain.Persona;
                    float chance = (0.03f + p.Nosiness * 0.05f + p.Vanity * 0.04f) * (lastOutfitHash != commentedHash ? 4f : 1f);
                    if (n.Rng.Chance(chance * dt) && SeesPlayer(head)) CommentOnOutfit(n, view);
                }
                bool near = pd < 3.6f && facing;
                if (near && !n.PlayerNear && n.ChatCool <= 0f && n.Rng.Chance(0.12f * Prefs.ChatScale) && SeesPlayer(head))
                {
                    var cb = Chat.Callback(ref n.Rng);
                    var cat = cb != LineCat.None && n.Rng.Chance(0.6f) ? cb : LineCat.Greeting;
                    if (Speak(n, view, cat, false)) Chat.Spend(cat);
                    n.LookPlayer = Mathf.Max(n.LookPlayer, 2f);
                }
                n.PlayerNear = near;
            }

            // ---- the player's car going past
            if (!f.OnFoot && f.Playing)
            {
                float cd = Vector3.Distance(pos, f.CarPos);
                bool close = cd < 12f;
                if (close && !n.CarNear && carLineCool <= 0f && n.ChatCool <= 0f)
                {
                    LineCat cat = LineCat.None;
                    if (f.CarSpeed > 14f) cat = f.CarKind != LineCat.None && n.Rng.Chance(0.5f) ? f.CarKind : LineCat.CarFast;
                    else if (f.CarSpeed < 6f && cd < 8f) cat = f.CarKind != LineCat.None ? f.CarKind : f.CarBeat ? LineCat.CarBeatUp : f.CarFancy ? LineCat.CarAdmire : LineCat.None;
                    if (cat != LineCat.None && n.Rng.Chance(0.3f * Prefs.ChatScale))
                    {
                        if (Speak(n, view, cat, true)) carLineCool = 6f + n.Rng.F() * 6f;
                        n.LookPlayer = Mathf.Max(n.LookPlayer, 2f);
                        if (f.CarFancy && cat == LineCat.CarAdmire && Motion10.Fits(LifeAct.Point, n.Prop, !ctx.Standing)) { anim.PlayAct10(LifeAct.Point, 1.8f); anim.ActTarget10 = f.CarPos; }
                    }
                }
                n.CarNear = close;
            }

            // ---- ambient chatter
            if (!Quiet && !ctx.Busy && n.ChatCool <= 0f && Chat.Open(false))
            {
                float camD = (head - f.CamPos).sqrMagnitude;
                if (camD < 16f * 16f)
                {
                    var p = n.Brain.Persona;
                    float chance = 0.012f * (0.5f + p.Humour + p.Warmth * 0.5f) * (anim.Act10 == LifeAct.PhoneCall ? 6f : 1f) * Prefs.ChatScale;
                    if (n.Rng.Chance(chance * dt))
                        Speak(n, view, NpcChat.Ambient(ctx, ref n.Rng, anim.Act10 == LifeAct.PhoneCall), false);
                }
            }

            // ---- where they look (the look style on top of CrowdDirector's glances)
            Attention(n, view, pd, dt);
        }

        /// <summary>Round 11: a clear line between this head and the player's (or their car's cabin).</summary>
        bool SeesPlayer(Vector3 head)
        {
            if (IgnoreSight) return true;
            var eye = f.OnFoot ? f.PlayerHead : f.CarPos + Vector3.up * 1.1f;
            if (Sight11.Clear(eye, head)) return true;
            HiddenSkips++;
            return false;
        }

        void Adopt(Npc n, int id, HumanView view)
        {
            if (n.View != null && n.View != view) byView.Remove(n.View);
            if (byView.TryGetValue(view, out var other) && other != n)
            {
                // The pool gave this body to someone new: the old owner lets go.
                other.View = null; other.Look = null;
            }
            n.View = view; n.Look = view.Look;
            byView[view] = n;
            var carry = view.Carry;
            n.Prop = carry == CarryKind.Coffee ? PropHeld.Coffee : carry == CarryKind.Bag ? PropHeld.Bag : carry == CarryKind.Phone ? PropHeld.Phone : PropHeld.None;
            int salt = (view.Look != null ? view.Look.Persona : 0) * 31 + f.Day * 7;
            n.Brain.Reset(id, n.Prop, salt);
            n.Rng = NpcRng.Of(id, salt + 3);
            n.Stare = default;
            n.Threshold = StareWatch.Threshold(n.Brain.Persona);
            n.Hold = n.Jog = n.ChatCool = n.LookPlayer = n.ShyT = n.NosyCool = n.ReplyT = n.LeaveAfter = 0f;
            n.ChatCool = n.Rng.Range(4f, 25f);
            n.ReplyLine = -1; n.CompanyId = -1; n.Company = false; n.CrashSeen = crashSeq;
            n.WasDodging = false; n.CarNear = false; n.PlayerNear = false;
            n.ShownMood = n.Brain.Mood;
            var p = n.Brain.Persona;
            // Some people don't feel the weather much (a fixed share, by person).
            n.ShownWeather = f.Weather != WeatherFeel.Mild && (id % 5) == 0 ? WeatherFeel.Mild : f.Weather;
            view.Animator.PlayAct10(LifeAct.None, 0f);
            ApplyStyle(n, view.Animator);
            n.Applied = true;
        }

        void ApplyStyle(Npc n, HumanAnimator anim)
        {
            var p = n.Brain.Persona;
            anim.SetLife10(new HumanAnimator.LifeStyle10
            {
                On = true, Gait = p.Gait, Mood = n.Brain.Mood, Carriage = Motion10.Fits(p.Carriage, n.Prop) ? p.Carriage : ArmCarriage.Natural,
                Weather = n.ShownWeather, Asym = p.Asym, LeftHanded = p.LeftHanded, Tempo = p.Tempo,
            });
        }

        /// <summary>The weather changed for everyone (re-shape walks; a fifth of people don't care).</summary>
        public void SetWeather(WeatherFeel w)
        {
            if (w == f.Weather) return;
            f.Weather = w;
            foreach (var kv in npcs)
            {
                var n = kv.Value;
                n.ShownWeather = w != WeatherFeel.Mild && (n.Id % 5) == 0 ? WeatherFeel.Mild : w;
                if (n.View != null && n.View.Animator != null) ApplyStyle(n, n.View.Animator);
            }
        }

        void FindCompany(Npc n, Vector3 pos)
        {
            n.Company = false; n.CompanyId = -1;
            float best = 2.6f * 2.6f;
            foreach (var kv in npcs)
            {
                var o = kv.Value;
                if (o == n || o.View == null) continue;
                float d = (o.View.DrawnPosition - pos).sqrMagnitude;
                if (d < best && o.View.Animator.GroundSpeed < 0.3f) { best = d; n.CompanyId = kv.Key; n.Company = true; }
            }
        }

        bool Speak(Npc n, HumanView view, LineCat cat, bool urgent)
        {
            if (Quiet || Bubbles == null || cat == LineCat.None) return false;
            if (!Prefs.Allows(cat)) return false;   // round 11: Settings › People
            if (!Chat.Open(urgent)) return false;
            if (!urgent && n.ChatCool > 0f) return false;
            // Round 11: a line from someone hidden behind a building would float over the roof: they keep it to themselves.
            if (!IgnoreSight && !Sight11.Clear(f.CamPos, view.HeadPosition)) { HiddenSkips++; return false; }
            int idx = Chat.Pick(cat, n.Brain.Persona, n.Brain.Mood, ref n.Rng);
            if (idx < 0) return false;
            var l = NpcLines.Get(idx);
            if (!Bubbles.Show(view, Loc.T(l.Text), l.Tone)) return false;
            Chat.Mark(idx);
            n.ChatCool = n.Rng.Range(28f, 70f);
            LinesSaid++;
            return true;
        }

        void StartArgument(Npc n, HumanView view)
        {
            if (Quiet || Bubbles == null || !Prefs.Allows(LineCat.ArgueA) || !Chat.Open(false) || n.CompanyId < 0 || !npcs.TryGetValue(n.CompanyId, out var mate) || mate.View == null) return;
            if (!IgnoreSight && !Sight11.Clear(f.CamPos, view.HeadPosition)) { HiddenSkips++; return; }
            int idx = Chat.Pick(LineCat.ArgueA, n.Brain.Persona, n.Brain.Mood, ref n.Rng);
            if (idx < 0) return;
            var l = NpcLines.Get(idx);
            if (!Bubbles.Show(view, Loc.T(l.Text), l.Tone)) return;
            Chat.Mark(idx);
            LinesSaid++;
            n.ChatCool = 40f;
            mate.ReplyLine = NpcLines.ArgueReply(idx);
            mate.ReplyT = NpcChat.ReadTime(l.Text) * 0.75f;
            mate.ChatCool = 40f;
            mate.Hold = Mathf.Max(mate.Hold, mate.ReplyT + 3.5f);
            // Face each other.
            view.SetAttention(mate.View.HeadPosition);
        }

        void CommentOnOutfit(Npc n, HumanView view)
        {
            if (Quiet || Bubbles == null || !Prefs.OutfitComments || !Chat.Open(true)) return;
            var line = OutfitTalk.Comment(f.Outfit, n.Brain.Persona, ref n.Rng, f.Weather, f.Hour, out var kind, out bool roast);
            line = Loc.T(line);
            var tone = roast ? (n.Brain.Persona.Temper > n.Brain.Persona.Humour ? NpcTone.Grumpy : NpcTone.Silly) : (n.Brain.Persona.Vanity > 0.7f ? NpcTone.Smug : NpcTone.Warm);
            if (!Bubbles.Show(view, line, tone)) return;
            if (commentedHash != 0 && commentedHash != lastOutfitHash) Chat.Note(Gossip.Outfit);
            commentedHash = lastOutfitHash;
            OutfitComments++; LinesSaid++;
            LastOutfitLine = line; LastOutfitKind = kind;
            outfitCool = n.Rng.Range(30f, 75f);
            n.ChatCool = 40f;
            n.LookPlayer = 3.5f;
            LifeAct a;
            if (roast) { float u = n.Rng.F(); a = u < 0.35f ? LifeAct.Laugh : u < 0.6f ? LifeAct.HeadShake : u < 0.8f ? LifeAct.Shrug : LifeAct.Facepalm; }
            else { float u = n.Rng.F(); a = u < 0.4f ? LifeAct.ThumbsUp : u < 0.6f ? LifeAct.Point : u < 0.8f ? LifeAct.Clap : LifeAct.Nod; }
            if (!Motion10.Fits(a, n.Prop, view.Animator.GroundSpeed > 0.5f)) a = roast ? LifeAct.HeadShake : LifeAct.Nod;
            view.Animator.PlayAct10(a, 0f);
            view.Animator.ActTarget10 = f.PlayerHead;
            n.Brain.Occupy(a, 2.5f);
            ActsStarted++; LastAct = a;
            // A short stop to say it to your face.
            n.Hold = Mathf.Max(n.Hold, 2.2f);
        }

        /// <summary>Test hook: the outfit comment from this pedestrian now (null when it can't speak).</summary>
        public string ForceOutfitComment(int id)
        {
            if (!npcs.TryGetValue(id, out var n) || n.View == null) return null;
            outfitCool = 0f;
            int before = OutfitComments;
            CommentOnOutfit(n, n.View);
            return OutfitComments > before ? LastOutfitLine : null;
        }

        void OnStare(Npc n, HumanView view, StareEvent ev)
        {
            var anim = view.Animator;
            var p = n.Brain.Persona;
            LastStareId = n.Id;
            switch (ev)
            {
                case StareEvent.Glance:
                    Glances++;
                    n.LookPlayer = Mathf.Max(n.LookPlayer, 1.6f);
                    if (p.Look == LookStyle.Nosy || n.Rng.Chance(0.35f)) { anim.PlayAct10(LifeAct.DoubleTake, 1.4f); n.Brain.Occupy(LifeAct.DoubleTake, 1.4f); }
                    if (n.Rng.Chance(0.45f)) Speak(n, view, LineCat.StareGlance, true);
                    break;
                case StareEvent.Ask:
                {
                    Asks++;
                    n.LookPlayer = Mathf.Max(n.LookPlayer, StareWatch.EscalateAfter + 1f);
                    n.Hold = Mathf.Max(n.Hold, StareWatch.EscalateAfter + 1.5f);
                    var a = p.Boldness > 0.55f ? (Motion10.Fits(LifeAct.HandsOnHips, n.Prop, false) ? LifeAct.HandsOnHips : LifeAct.WhatPalms) : LifeAct.Shrug;
                    if (!Motion10.Fits(a, n.Prop, false)) a = LifeAct.Nod;
                    anim.PlayAct10(a, StareWatch.EscalateAfter + 0.4f);
                    n.Brain.Occupy(a, StareWatch.EscalateAfter + 0.4f);
                    Speak(n, view, LineCat.StareAsk, true);
                    break;
                }
                case StareEvent.React:
                {
                    StareReactions++;
                    var r = StareWatch.Choose(p, ref n.Rng);
                    LastReaction = r;
                    var a = StareWatch.ActFor(r);
                    if (!Motion10.Fits(a, n.Prop, false)) a = r == StareReaction.Laugh ? LifeAct.Nod : LifeAct.HeadShake;
                    var info = Motion10.Info(a);
                    float secs = info.MaxSeconds;
                    anim.PlayAct10(a, secs);
                    anim.ActTarget10 = f.PlayerHead;
                    n.Brain.Occupy(a, secs);
                    n.LookPlayer = r == StareReaction.Flustered ? 0.4f : secs;
                    n.Hold = Mathf.Max(n.Hold, secs);
                    if (StareWatch.Leaves(r)) n.LeaveAfter = secs * 0.8f;
                    Speak(n, view, StareWatch.LineFor(r), true);
                    Chat.Note(Gossip.Stare);
                    break;
                }
                case StareEvent.Reset:
                    if (n.LeaveAfter <= 0f) n.Hold = Mathf.Min(n.Hold, 0.3f);
                    break;
            }
        }

        void Attention(Npc n, HumanView view, float pd, float dt)
        {
            var p = n.Brain.Persona;
            if (n.LookPlayer > 0f) { view.SetAttention(f.OnFoot ? f.PlayerHead : f.CarPos + Vector3.up * 0.9f); return; }
            var at = view.Attention;
            bool atPlayer = at.HasValue && (at.Value - f.PlayerHead).sqrMagnitude < 0.5f;
            switch (p.Look)
            {
                case LookStyle.Shy:
                    // A quick look, then eyes down and away.
                    if (atPlayer) { n.ShyT += dt; if (n.ShyT > 0.6f) view.SetAttention(null); }
                    else n.ShyT = 0f;
                    break;
                case LookStyle.Nosy:
                    if (pd < 8f && n.NosyCool <= 0f && n.Rng.Chance(0.004f))
                    {
                        n.LookPlayer = 2.5f + n.Rng.F() * 2f;
                        n.NosyCool = 9f + n.Rng.F() * 8f;
                    }
                    break;
                case LookStyle.Fixed:
                    if (atPlayer) view.SetAttention(null);
                    break;
            }
        }
    }
}
