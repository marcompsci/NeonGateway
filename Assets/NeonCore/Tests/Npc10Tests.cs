using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 10 NPC life: the animation vocabulary and its combination count, personas, the brain (habits,
    /// surprises, reactions, determinism), the line bank, outfit comments, staring, the chat picker, the crowd pace hook.</summary>
    public sealed class Npc10Tests
    {
        // ------------------------------------------------------------ phase 1: vocabulary

        public void TestDistinctAnimationCombinationsExceed100k()
        {
            long total = Motion10.CountCombinations(out long sigs);
            // Brute force, independent of the formula.
            long brute = 0, bruteSig = 0;
            for (int g = 0; g < Motion10.Gaits; g++)
            for (int m = 0; m < Motion10.Moods; m++)
            for (int c = 0; c < Motion10.Carriages; c++)
            for (int p = 0; p < Motion10.Props; p++)
            {
                if (!Motion10.Fits((ArmCarriage)c, (PropHeld)p)) continue;
                for (int w = 0; w < Motion10.Weathers; w++)
                for (int a = 0; a < Motion10.Asyms; a++)
                for (int l = 0; l < Motion10.Looks; l++)
                {
                    bruteSig++;
                    for (int walking = 0; walking < 2; walking++)
                    {
                        brute++;   // no act
                        for (int act = 1; act < Motion10.Acts; act++)
                            if (Motion10.Fits((LifeAct)act, (PropHeld)p, walking == 1)) brute++;
                    }
                }
            }
            Check.Equal(bruteSig, sigs, "signatures");
            Check.Equal(brute, total, "combinations");
            Check.True(sigs >= 100_000, $"walking signatures alone: {sigs}");
            Check.True(total >= 1_000_000, $"whole-body states: {total}");
            Console.WriteLine($"    Npc10: {sigs:N0} walking signatures, {total:N0} whole-body animation states");
        }

        public void TestEveryAxisValueIsReallyDifferent()
        {
            // Gaits and moods: every pair differs clearly in at least one number the animator uses.
            for (int i = 0; i < Motion10.Gaits; i++)
                for (int j = i + 1; j < Motion10.Gaits; j++)
                    Check.True(Distance(Motion10.Gait((GaitStyle)i).ToArray(), Motion10.Gait((GaitStyle)j).ToArray()) > 0.25f, $"gaits {(GaitStyle)i} and {(GaitStyle)j} too alike");
            for (int i = 0; i < Motion10.Moods; i++)
                for (int j = i + 1; j < Motion10.Moods; j++)
                    Check.True(Distance(Motion10.Mood((NpcMood)i).ToArray(), Motion10.Mood((NpcMood)j).ToArray()) > 0.25f, $"moods {i},{j}");
            // The act table lines up with the enum and every act has a duration.
            for (int a = 0; a < Motion10.Acts; a++)
            {
                var info = Motion10.Info((LifeAct)a);
                Check.Equal((LifeAct)a, info.Act, "table order");
                if (a > 0) Check.True(info.MinSeconds > 0.5f && info.MaxSeconds >= info.MinSeconds, info.Act.ToString());
            }
            Check.Equal(Enum.GetValues(typeof(LifeAct)).Length, Motion10.Acts, "every act in the table");
            Check.True(Motion10.Acts >= 45, "at least 44 acts");
        }

        static float Distance(float[] a, float[] b)
        {
            float d = 0f;
            for (int i = 0; i < a.Length; i++)
            {
                float scale = i < 5 ? 10f : 0.5f;   // multipliers vs degrees
                d = Math.Max(d, Math.Abs(a[i] - b[i]) * scale);
            }
            return d;
        }

        public void TestCarriageAndActsNeverFightThePropForAHand()
        {
            for (int c = 0; c < Motion10.Carriages; c++)
                for (int p = 0; p < Motion10.Props; p++)
                    if (Motion10.Fits((ArmCarriage)c, (PropHeld)p))
                        Check.Equal(HandUse.None, Motion10.CarriageHands((ArmCarriage)c) & Motion10.PropHands((PropHeld)p));
            Check.False(Motion10.Fits(LifeAct.Clap, PropHeld.Coffee, false), "clapping with a coffee");
            Check.True(Motion10.Fits(LifeAct.CheckWatch, PropHeld.Coffee, true), "a watch glance with a coffee, walking");
            Check.False(Motion10.Fits(LifeAct.TieShoe, PropHeld.None, true), "tying a shoe while walking");
            Check.True(Motion10.Fits(LifeAct.PhoneCall, PropHeld.Phone, true), "a call while walking with the phone");
            for (int id = 1; id < 3000; id++)
                for (int p = 0; p < Motion10.Props; p++)
                    Check.True(Motion10.Fits(NpcPersona.Of(id, (PropHeld)p).Carriage, (PropHeld)p), "persona carriage vs prop");
        }

        // ------------------------------------------------------------ phase 2: personas and the brain

        public void TestPersonasAreSeededAndVaried()
        {
            var a = NpcPersona.Of(4242); var b = NpcPersona.Of(4242);
            Check.Equal(a.Gait, b.Gait); Check.Equal(a.Boldness, b.Boldness); Check.Equal(a.Routine, b.Routine);
            var gaits = new HashSet<GaitStyle>(); var carriages = new HashSet<ArmCarriage>(); var moods = new HashSet<NpcMood>();
            var routines = new HashSet<NpcRoutine>(); var looks = new HashSet<LookStyle>(); var asyms = new HashSet<Asymmetry>();
            var sigs = new HashSet<MotionSignature>();
            for (int id = 1; id <= 3000; id++)
            {
                var p = NpcPersona.Of(id);
                gaits.Add(p.Gait); carriages.Add(p.Carriage); moods.Add(p.BaseMood); routines.Add(p.Routine); looks.Add(p.Look); asyms.Add(p.Asym);
                sigs.Add(p.Signature(p.BaseMood, (WeatherFeel)(id % 5), (PropHeld)(id % 4)));
                Check.True(p.Boldness >= 0f && p.Boldness <= 1f && p.Tempo >= 90f && p.Tempo <= 130f);
            }
            Check.Equal(Motion10.Gaits, gaits.Count, "every gait shows up");
            var share = new int[Motion10.Gaits];
            for (int id = 1; id <= 3000; id++) share[(int)NpcPersona.Of(id).Gait]++;
            Console.WriteLine("    Npc10 gait shares: " + string.Join(", ", share.Select((n, g) => $"{(GaitStyle)g} {n * 100 / 3000}%")));
            Check.True(share.Max() < 3000 * 0.2, "no walking style should dominate a crowd");
            Check.Equal(Motion10.Carriages, carriages.Count, "every carriage");
            Check.Equal(Motion10.Moods, moods.Count, "every resting mood");
            Check.Equal(7, routines.Count, "every routine");
            Check.Equal(Motion10.Looks, looks.Count, "every look style");
            Check.Equal(Motion10.Asyms, asyms.Count, "every asymmetry");
            Check.True(sigs.Count > 1500, $"3000 people should mostly walk differently ({sigs.Count} signatures)");
        }

        static NpcContext Street(float hour, bool walking = true, WeatherFeel w = WeatherFeel.Mild) => new NpcContext
        {
            Walking = walking, Standing = !walking, Hour = hour, Weather = w, PlayerDistance = 20f, PlayerOnFoot = true,
        };

        static List<NpcIntent> Run(int id, float seconds, Func<float, NpcContext> ctx, int salt = 0)
        {
            var brain = new NpcBrain();
            brain.Reset(id, PropHeld.None, salt);
            var list = new List<NpcIntent>();
            for (float t = 0f; t < seconds; t += 0.1f)
            {
                var it = brain.Step(0.1f, ctx(t));
                if (it.Act != LifeAct.None || it.Jog > 0f) list.Add(it);
            }
            return list;
        }

        public void TestBrainIsDeterministicPerSeedButDiffersBetweenPeople()
        {
            var a = Run(77, 600f, t => Street(12f, (int)(t / 20f) % 2 == 0));
            var b = Run(77, 600f, t => Street(12f, (int)(t / 20f) % 2 == 0));
            Check.Equal(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Check.Equal(a[i].Act, b[i].Act); Check.Equal(a[i].Seconds, b[i].Seconds); }
            var c = Run(78, 600f, t => Street(12f, (int)(t / 20f) % 2 == 0));
            bool differ = a.Count != c.Count;
            for (int i = 0; i < Math.Min(a.Count, c.Count) && !differ; i++) differ = a[i].Act != c[i].Act;
            Check.True(differ, "two people shouldn't live the same ten minutes");
            var d = Run(77, 600f, t => Street(12f, (int)(t / 20f) % 2 == 0), salt: 5);
            bool differSalt = a.Count != d.Count;
            for (int i = 0; i < Math.Min(a.Count, d.Count) && !differSalt; i++) differSalt = a[i].Act != d[i].Act;
            Check.True(differSalt, "a new day's seed changes the same person's choices");
        }

        public void TestHabitsSurprisesAndVariety()
        {
            var acts = new HashSet<LifeAct>();
            int surprises = 0, total = 0, holds = 0, jogs = 0;
            for (int id = 1; id <= 200; id++)
                foreach (var it in Run(id, 600f, t => Street((8f + t / 60f) % 24f, (int)(t / 15f) % 3 != 0)))
                {
                    if (it.Act != LifeAct.None) acts.Add(it.Act);
                    total++;
                    if (it.Surprise) surprises++;
                    if (it.Hold > 0f) holds++;
                    if (it.Jog > 0f) jogs++;
                }
            Check.True(total > 200 * 20, $"people should do things ({total} acts in 200 x 10 min)");
            Check.True(acts.Count >= 30, $"variety: {acts.Count} different acts");
            float share = surprises / (float)total;
            Check.True(share > 0.01f && share < 0.15f, $"surprises should be occasional ({share:P1})");
            Check.True(holds > 0 && jogs > 0, "some stop to do things, some break into a jog");
        }

        public void TestWeatherAndMoodShapeHabits()
        {
            int shiver = 0, fan = 0;
            for (int id = 1; id <= 80; id++)
            {
                foreach (var it in Run(id, 300f, t => Street(13f, false, WeatherFeel.Cold))) if (it.Act == LifeAct.Shiver || it.Act == LifeAct.RubHands) shiver++;
                foreach (var it in Run(id, 300f, t => Street(13f, false, WeatherFeel.Hot))) if (it.Act == LifeAct.FanFace || it.Act == LifeAct.WipeBrow) fan++;
            }
            Check.True(shiver > 40, $"cold makes people shiver ({shiver})");
            Check.True(fan > 40, $"heat makes people fan themselves ({fan})");
            int mild = 0;
            for (int id = 1; id <= 80; id++) foreach (var it in Run(id, 300f, t => Street(13f, false))) if (it.Act == LifeAct.Shiver || it.Act == LifeAct.FanFace) mild++;
            Check.True(mild < shiver / 2, "and mild weather doesn't");
        }

        public void TestBrainReactsToNearMissesCrashesAndMusic()
        {
            var brain = new NpcBrain();
            brain.Reset(12, PropHeld.None);
            var c = Street(14f);
            for (int i = 0; i < 5; i++) brain.Step(0.1f, c);
            c.NearMiss = true;
            var it = brain.Step(0.1f, c);
            Check.True(it.Act != LifeAct.None && it.Say == LineCat.NearMiss && it.AtPlayer, "a near miss gets a reaction and a line");
            var react = new[] { LifeAct.Gasp, LifeAct.WhatPalms, LifeAct.Point, LifeAct.Facepalm, LifeAct.Shrug, LifeAct.HeadShake, LifeAct.Laugh };
            Check.True(react.Contains(it.Act), it.Act.ToString());

            int dancers = 0;
            for (int id = 1; id <= 100; id++)
            {
                var b = new NpcBrain(); b.Reset(id, PropHeld.None);
                var m = Street(22f, false); m.MusicDistance = 6f;
                for (int k = 0; k < 300; k++)
                {
                    var x = b.Step(0.1f, m);
                    if (Motion10.Info(x.Act).Kind == ActKind.Dance) { dancers++; break; }
                }
            }
            Check.True(dancers > 15 && dancers < 95, $"car music makes some people dance, not everyone ({dancers}/100)");
        }

        // ------------------------------------------------------------ phase 3: lines

        static readonly string[] Banned =
        {
            // other games, studios and real brands / places
            "Los Santos", "Rockstar", "San Francisco", "Los Angeles", "Need for Speed", "Asphalt", "Spotify", "Apple", "iPhone",
            "Uber", "Lyft", "Instagram", "TikTok", "Starbucks", "Ferrari", "Lamborghini", "Porsche", "Tesla", "Nike", "Adidas", "Gucci",
            // crude words (mild "damn"/"hell" are allowed)
            "shit", "fuck", "bitch", "ass ", "crap", "piss", "bastard",
            // never address by gender, never talk about bodies
            " dude", " bro", " sir", "ma'am", " lady", "girl", "boy", " fat", "skinny", "ugly", "sexy", "body", "weight", "belly",
            // drugs only as product/packages (nothing here)
            "drug", "weed", "cocaine",
        };

        static System.Text.RegularExpressions.Regex[] bannedRx;

        static void Clean(string line)
        {
            if (bannedRx == null)
                bannedRx = Banned.Select(b => new System.Text.RegularExpressions.Regex(@"\b" + System.Text.RegularExpressions.Regex.Escape(b.Trim()) + @"\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToArray();
            for (int i = 0; i < bannedRx.Length; i++) Check.False(bannedRx[i].IsMatch(line), $"'{Banned[i]}' in: {line}");
            Check.True(line.Length <= 120, $"too long for a bubble ({line.Length}): {line}");
        }

        public void TestLineBankIsBigCleanAndUnique()
        {
            var all = NpcLines.All;
            Check.True(all.Length >= 400, $"at least 400 lines ({all.Length})");
            var seen = new HashSet<string>();
            foreach (var l in all)
            {
                Check.True(seen.Add(l.Text), "duplicate: " + l.Text);
                Clean(l.Text);
            }
            foreach (LineCat cat in Enum.GetValues(typeof(LineCat)))
                if (cat != LineCat.None) Check.True(NpcLines.CountOf(cat) > 0, "empty category " + cat);
            Check.Equal(NpcLines.CountOf(LineCat.ArgueA), NpcLines.CountOf(LineCat.ArgueB), "every argument has an answer");
            Check.True(NpcLines.ArgueReply(NpcLines.Start(LineCat.ArgueA) + 2) == NpcLines.Start(LineCat.ArgueB) + 2);
            // Every tone is used, so personalities really do sound different.
            foreach (NpcTone t in Enum.GetValues(typeof(NpcTone))) Check.True(all.Count(l => l.Tone == t) >= 20, "tone " + t);
            int outfit = OutfitTalk.FixedLines().Count();
            foreach (var l in OutfitTalk.FixedLines()) Clean(l);
            Console.WriteLine($"    Npc10: {all.Length} lines in the bank + {outfit} fixed outfit lines (plus generated colour/combination lines)");
        }

        public void TestPickerFollowsToneAndAvoidsRepeats()
        {
            var chat = new NpcChat();
            var grump = NpcPersona.Of(1); grump.Temper = 1f; grump.Warmth = 0f; grump.Humour = 0f; grump.Boldness = 1f; grump.Vanity = 0f;
            var sweet = NpcPersona.Of(2); sweet.Temper = 0f; sweet.Warmth = 1f; sweet.Humour = 0.3f; sweet.Boldness = 1f; sweet.Vanity = 0f;
            var rng = NpcRng.Of(9);
            int gG = 0, gW = 0, sG = 0, sW = 0;
            for (int i = 0; i < 400; i++)
            {
                var a = NpcLines.Get(chat.Pick(LineCat.Ambient, grump, NpcMood.Grumpy, ref rng));
                var b = NpcLines.Get(chat.Pick(LineCat.Ambient, sweet, NpcMood.Cheerful, ref rng));
                if (a.Tone == NpcTone.Grumpy) gG++; if (a.Tone == NpcTone.Warm) gW++;
                if (b.Tone == NpcTone.Grumpy) sG++; if (b.Tone == NpcTone.Warm) sW++;
            }
            Check.True(gG > sG * 2, $"grumpy people say grumpy things ({gG} vs {sG})");
            Check.True(sW > gW * 2, $"warm people say warm things ({sW} vs {gW})");
            // No repeats inside the recent window.
            var said = new List<int>();
            for (int i = 0; i < 60; i++) { int k = chat.Pick(LineCat.Ambient, sweet, NpcMood.Neutral, ref rng); said.Add(k); chat.Mark(k); }
            Check.Equal(said.Count, said.Distinct().Count(), "no line twice in a row of 60");
            // Gap and cap.
            chat.Tick(0.1f, 0);
            Check.False(chat.Open(false), "a gap after a line");
            Check.True(chat.Open(true), "urgent lines skip the gap");
            chat.Tick(0.1f, 3);
            Check.False(chat.Open(true), "but never more than three bubbles");
            chat.Tick(3f, 0);
            Check.True(chat.Open(false));
        }

        public void TestCallbacksRememberWhatHappened()
        {
            var chat = new NpcChat();
            var rng = NpcRng.Of(3);
            chat.Note(Gossip.NearMiss);
            Check.Equal(LineCat.None, chat.Callback(ref rng), "not straight away");
            chat.Tick(45f, 0);
            Check.Equal(LineCat.CallbackNearMiss, chat.Callback(ref rng));
            chat.Note(Gossip.Crash);
            chat.Tick(30f, 0);
            Check.Equal(LineCat.CallbackCrash, chat.Callback(ref rng), "the latest thing wins");
            chat.Tick(700f, 0);
            Check.True(chat.Callback(ref rng) != LineCat.CallbackCrash, "and it's forgotten after ten minutes");
        }

        // ------------------------------------------------------------ phase 4: outfits

        public void TestOutfitCommentsAreSpecificAndClean()
        {
            var rng = NpcRng.Of(21);
            var kinds = new HashSet<OutfitRemark>();
            var lines = new HashSet<string>();
            int roasts = 0, n = 0;
            for (int i = 0; i < 4000; i++)
            {
                var o = new Outfit
                {
                    Top = rng.Below(6), TopColour = rng.Below(14), Jacket = rng.Chance(0.5f), JacketKind = rng.Below(5), JacketColour = rng.Below(14),
                    Bottom = rng.Below(4), BottomColour = rng.Below(14), Shoes = rng.Below(4), ShoeColour = rng.Below(14), Hat = rng.Below(5), HatColour = rng.Below(14),
                };
                var p = NpcPersona.Of(i);
                var w = (WeatherFeel)rng.Below(5);
                string s = OutfitTalk.Comment(o, p, ref rng, w, rng.Range(0f, 24f), out var kind, out bool roast);
                Check.True(!string.IsNullOrWhiteSpace(s) && s.Length > 8, "empty comment");
                Clean(s);
                kinds.Add(kind); lines.Add(s);
                if (roast) roasts++;
                n++;
            }
            Check.Equal(Enum.GetValues(typeof(OutfitRemark)).Length, kinds.Count, "every kind of remark comes up");
            Check.True(lines.Count > 120, $"varied ({lines.Count} different comments)");
            Check.True(roasts > n / 5 && roasts < n * 4 / 5, $"a mix of compliments and roasts ({roasts}/{n})");
        }

        public void TestOutfitCommentsNoticeTheRightThings()
        {
            var p = NpcPersona.Of(5);
            int hits = 0;
            for (int s = 0; s < 40; s++)
            {
                var rng = NpcRng.Of(s);
                var tank = new Outfit { Top = 3, TopColour = 2, Bottom = 0, BottomColour = 9, Shoes = 0, ShoeColour = 8 };
                OutfitTalk.Comment(tank, p, ref rng, WeatherFeel.Cold, 13f, out var k, out _);
                if (k == OutfitRemark.WeatherMismatch) hits++;
            }
            Check.True(hits > 15, $"a tank top in the fog gets noticed ({hits}/40)");
            int match = 0;
            for (int s = 0; s < 40; s++)
            {
                var rng = NpcRng.Of(100 + s);
                var mono = new Outfit { Top = 0, TopColour = 1, Bottom = 0, BottomColour = 1, Shoes = 0, ShoeColour = 1 };
                var line = OutfitTalk.Comment(mono, p, ref rng, WeatherFeel.Mild, 13f, out var k, out _);
                if (k == OutfitRemark.Matching) { match++; Check.True(line.Contains("teal"), line); }
            }
            Check.True(match > 15, $"head-to-toe teal gets called out by name ({match}/40)");
            var warm = NpcPersona.Of(6); warm.Warmth = 1f; warm.Humour = 0f; warm.Temper = 0f;
            var mean = NpcPersona.Of(7); mean.Warmth = 0f; mean.Humour = 1f; mean.Temper = 1f;
            int wr = 0, mr = 0;
            for (int s = 0; s < 200; s++)
            {
                var r1 = NpcRng.Of(s); var r2 = NpcRng.Of(s);
                var o = new Outfit { Top = 4, TopColour = 5, Bottom = 1, BottomColour = 0 };
                OutfitTalk.Comment(o, warm, ref r1, WeatherFeel.Mild, 12f, out _, out bool a); if (a) wr++;
                OutfitTalk.Comment(o, mean, ref r2, WeatherFeel.Mild, 12f, out _, out bool b); if (b) mr++;
            }
            Check.True(mr > wr * 3, $"funny, cranky people roast; warm ones compliment ({mr} vs {wr})");
        }

        // ------------------------------------------------------------ phase 5: staring

        public void TestStaringEscalatesByPersonality()
        {
            var p = NpcPersona.Of(31);
            float th = StareWatch.Threshold(p);
            Check.True(th >= 3f && th <= 5f, "threshold 3-5 s");
            var w = new StareWatch();
            var events = new List<(float t, StareEvent e)>();
            for (float t = 0f; t < 12f; t += 0.05f)
            {
                var e = w.Step(true, true, 0.05f, th);
                if (e != StareEvent.None) events.Add((t, e));
            }
            Check.Equal(3, events.Count, "glance, ask, react");
            Check.Equal(StareEvent.Glance, events[0].e); Check.True(Math.Abs(events[0].t - StareWatch.GlanceAt) < 0.12f);
            Check.Equal(StareEvent.Ask, events[1].e); Check.True(Math.Abs(events[1].t - th) < 0.12f);
            Check.Equal(StareEvent.React, events[2].e);
            // Cooldown: ignored for a while, then back to normal.
            int more = 0;
            for (float t = 0f; t < StareWatch.CoolDown - 8f; t += 0.1f) if (w.Step(true, true, 0.1f, th) == StareEvent.Glance) more++;
            Check.Equal(0, more, "no new glance during the cooldown");

            // Bold, nosy people notice sooner than shy, incurious ones.
            var nosy = p; nosy.Nosiness = 1f; nosy.Boldness = 1f;
            var shy = p; shy.Nosiness = 0f; shy.Boldness = 0f;
            Check.True(StareWatch.Threshold(nosy) < StareWatch.Threshold(shy));

            // Looking away forgives; not eligible (driving fast, fighting) never escalates.
            var w2 = new StareWatch();
            for (int i = 0; i < 30; i++) w2.Step(true, true, 0.1f, th);
            Check.Equal((byte)1, w2.Stage);
            for (int i = 0; i < 40; i++) w2.Step(false, true, 0.1f, th);
            Check.Equal((byte)0, w2.Stage, "looked away long enough: forgotten");
            var w3 = new StareWatch();
            for (int i = 0; i < 200; i++) Check.Equal(StareEvent.None, w3.Step(true, false, 0.1f, th), "not while driving fast or fighting");
        }

        public void TestStareReactionsFollowPersonality()
        {
            var counts = new Dictionary<StareReaction, int>();
            var vain = NpcPersona.Of(1); vain.Vanity = 1f; vain.Temper = 0f; vain.Humour = 0f; vain.Boldness = 0.6f; vain.Warmth = 0.5f;
            var hot = NpcPersona.Of(2); hot.Vanity = 0f; hot.Temper = 1f; hot.Humour = 0f; hot.Boldness = 0.9f;
            var shy = NpcPersona.Of(3); shy.Vanity = 0f; shy.Temper = 0f; shy.Humour = 0f; shy.Boldness = 0f; shy.Warmth = 0.8f;
            int Count(NpcPersona p, StareReaction r)
            {
                int n = 0; var rng = NpcRng.Of(p.Seed);
                for (int i = 0; i < 500; i++) if (StareWatch.Choose(p, ref rng) == r) n++;
                return n;
            }
            Check.True(Count(vain, StareReaction.Flattered) > 150, "vain people are flattered");
            Check.True(Count(hot, StareReaction.Annoyed) + Count(hot, StareReaction.StareBack) > 250, "hot-tempered people get annoyed or stare back");
            Check.True(Count(shy, StareReaction.Flustered) + Count(shy, StareReaction.Creeped) > 250, "shy people get flustered or creeped out");
            Check.True(StareWatch.Looking(0.999f, 3f) && !StareWatch.Looking(0.9f, 3f) && !StareWatch.Looking(1f, 12f), "the look cone");
            foreach (StareReaction r in Enum.GetValues(typeof(StareReaction)))
                Check.True(NpcLines.CountOf(StareWatch.LineFor(r)) >= 6 && StareWatch.ActFor(r) != LifeAct.None, r.ToString());
        }

        // ------------------------------------------------------------ the crowd hook and allocation

        sealed class Pace : ICrowdPace
        {
            public int Id; public double K;
            public double PaceScale(int id) => id == Id ? K : 1;
        }

        public void TestPaceHookStopsAndHurriesOneWalker()
        {
            var d = District.PortAurora;
            var crowd = new Crowd(d, 12, Vec2.Zero, 7);
            int who = -1;
            for (int i = 0; i < crowd.People.Count; i++) if (crowd.People[i].Mode == PedestrianMode.Walk) { who = i; break; }
            Check.True(who >= 0);
            var hook = new Pace { Id = crowd.People[who].Id, K = 0 };
            crowd.PaceHook = hook;
            var at = crowd.People[who].Position;
            for (int i = 0; i < 60; i++) crowd.Step(1.0 / 60, crowd.People[who].Position);
            Check.True((crowd.People[who].Position - at).Length < 1e-6, "held walkers stand still");
            hook.K = 2.3;
            at = crowd.People[who].Position;
            for (int i = 0; i < 30; i++) crowd.Step(1.0 / 60, crowd.People[who].Position);
            double hurried = (crowd.People[who].Position - at).Length;
            hook.K = 1;
            at = crowd.People[who].Position;
            for (int i = 0; i < 30; i++) crowd.Step(1.0 / 60, crowd.People[who].Position);
            double normal = (crowd.People[who].Position - at).Length;
            Check.True(hurried > normal * 1.6, $"a jog burst covers more ground ({hurried:0.0} vs {normal:0.0})");
        }

        public void TestSteadyStateAllocatesNothing()
        {
            var brains = new NpcBrain[40];
            for (int i = 0; i < brains.Length; i++) { brains[i] = new NpcBrain(); brains[i].Reset(i + 1, (PropHeld)(i % 4)); }
            var chat = new NpcChat();
            var watches = new StareWatch[40];
            var rng = NpcRng.Of(1);
            var c = Street(18f);
            void Frame(int f)
            {
                chat.Tick(1f / 60f, 0);
                for (int i = 0; i < brains.Length; i++)
                {
                    c.Prop = (PropHeld)(i % 4);
                    c.Walking = ((f / 200) + i) % 2 == 0;
                    var it = brains[i].Step(1f / 60f, c);
                    watches[i].Step(i == 3, true, 1f / 60f, 4f);
                    if (it.Say != LineCat.None && chat.Open(false)) chat.Mark(chat.Pick(it.Say, brains[i].Persona, brains[i].Mood, ref rng));
                }
            }
            for (int f = 0; f < 600; f++) Frame(f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 600; f < 3600; f++) Frame(f);
            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Check.Equal(0L, alloc, "brains, stares and the picker allocate nothing per frame");
        }
    }
}
