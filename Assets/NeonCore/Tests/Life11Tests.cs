using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 11 street life: Settings › People rules, sight lines, callbacks resting, the shared robbery-line
    /// memory, the new lines' rules, the 30-minute variety check, the locked-doors time limit, racer voices (budget,
    /// pan, Doppler, allocation) and the meet crowd's reactions.</summary>
    public sealed class Life11Tests
    {
        // ------------------------------------------------------------ phase 11: Settings › People

        public void TestPeoplePrefsRulesAndSaveKey()
        {
            var p = new PeoplePrefs11();
            Check.Equal(ChatterLevel.On, p.Chatter);
            Check.True(p.OutfitComments && p.Bubbles == BubbleSize.FollowText, "defaults: everything on, bubbles follow the text size");
            Check.True(PeoplePrefs11.SaveKey.StartsWith("neon.unity.") && PeoplePrefs11.SaveKey != SaveCodec.SwiftSettingsKey && PeoplePrefs11.SaveKey != SaveCodec.SwiftProgressKey,
                       "its own Unity settings key, never a Swift key or the game save");

            var back = PeoplePrefs11.Decode(new PeoplePrefs11 { Chatter = ChatterLevel.Fewer, OutfitComments = false, Bubbles = BubbleSize.Larger }.Encode());
            Check.True(back.Chatter == ChatterLevel.Fewer && !back.OutfitComments && back.Bubbles == BubbleSize.Larger, "round trip");
            Check.Equal(ChatterLevel.On, PeoplePrefs11.Decode("{not json").Chatter, "damaged keeps defaults");
            Check.Equal(ChatterLevel.On, PeoplePrefs11.Decode("{\"chatter\":9,\"bubbles\":7}").Chatter, "out of range keeps defaults");
            Check.Equal(BubbleSize.FollowText, PeoplePrefs11.Decode("{\"chatter\":9,\"bubbles\":7}").Bubbles);
            Check.True(PeoplePrefs11.Decode(null).OutfitComments);

            var off = new PeoplePrefs11 { Chatter = ChatterLevel.Off };
            foreach (LineCat c in Enum.GetValues(typeof(LineCat)))
            {
                if (c == LineCat.None) { Check.False(off.Allows(c)); continue; }
                bool direct = c >= LineCat.StareGlance && c <= LineCat.StareLaugh;
                Check.Equal(direct, off.Allows(c), "Off: only answers to a stare (" + c + ")");
                Check.True(new PeoplePrefs11().Allows(c) && new PeoplePrefs11 { Chatter = ChatterLevel.Fewer }.Allows(c), "On / Fewer allow " + c);
            }
            Check.Equal(0f, off.ChatScale);
            var fewer = new PeoplePrefs11 { Chatter = ChatterLevel.Fewer };
            Check.True(fewer.ChatScale > 0.2f && fewer.ChatScale < 0.5f && fewer.Gap(2.4f) > 5f && fewer.MaxUp(3) == 2, "Fewer: a third, a longer gap, two bubbles");
            Check.True(new PeoplePrefs11().Gap(2.4f) == 2.4f && new PeoplePrefs11().MaxUp(3) == 3, "On: as designed");

            // The bubble follows the text size.
            Check.True(Math.Abs(p.BubbleScale(1.3f) - 1.3f) < 1e-5, "same as text");
            Check.True(new PeoplePrefs11 { Bubbles = BubbleSize.Smaller }.BubbleScale(1.3f) < 1.3f && new PeoplePrefs11 { Bubbles = BubbleSize.Larger }.BubbleScale(1.3f) > 1.3f);
            Check.True(p.BubbleScale(GameSettings.MaxTextScale) > p.BubbleScale(GameSettings.MinTextScale), "bigger text, bigger bubble");
            Check.True(p.BubbleScale(float.NaN) == 1f);
        }

        // ------------------------------------------------------------ phase 12: sight lines

        static (Vec2 a, Vec2 b) AcrossBuilding(District d)
        {
            for (int row = 2; row < d.Rows - 2; row++)
                for (int col = 2; col < d.Cols - 2; col++)
                {
                    var c = new TileCoord(col, row);
                    if (d.Tile(c) != TileKind.Building) continue;
                    var l = new TileCoord(col - 1, row); var r = new TileCoord(col + 1, row);
                    if (!d.Tile(l).IsSolid() && !d.Tile(r).IsSolid()) return (d.Center(l), d.Center(r));
                }
            throw new CheckFailed("no building with open ground either side");
        }

        static (Vec2 a, Vec2 b) AlongRoad(District d)
        {
            for (int row = 2; row < d.Rows - 2; row++)
                for (int col = 2; col < d.Cols - 6; col++)
                {
                    bool ok = true;
                    for (int k = 0; k < 4 && ok; k++) ok = d.Tile(new TileCoord(col + k, row)) == TileKind.Road;
                    if (ok) return (d.Center(new TileCoord(col, row)), d.Center(new TileCoord(col + 3, row)));
                }
            throw new CheckFailed("no straight road");
        }

        public void TestSightLineTilesAndBlocks()
        {
            var d = District.PortAurora;
            var (a, b) = AcrossBuilding(d);
            Check.False(SightLine.Clear(a, 1.6, b, 1.6, d, null), "a building tile blocks (no blocks registered)");
            var (r0, r1) = AlongRoad(d);
            Check.True(SightLine.Clear(r0, 1.6, r1, 1.6, d, null), "down an open road");

            // Registered blocks (metres up, sim points across) decide by height.
            var map = new ClimbMap();
            var mid = (r0 + r1) * 0.5;
            var box = new Rect(mid.X - 20, mid.Y - 60, 40, 120);
            int wall = map.Add(box, 0, 9, ClimbKind.Building);
            Check.False(SightLine.Clear(r0, 1.6, r1, 1.6, d, map), "a building block between two heads");
            Check.True(SightLine.Clear(r0, 12, r1, 12, d, map), "seen over its roof");
            map.RemoveOwner(0);
            map.Add(box, 0, 1.0, ClimbKind.LowWall);
            Check.True(SightLine.Clear(r0, 1.6, r1, 1.6, d, map), "a low wall doesn't hide a head");
            Check.False(SightLine.Clear(r0, 0.5, r1, 0.5, d, map), "but it hides someone crouching");
            map.RemoveOwner(0);
            map.Add(box, 3.2, 3.6, ClimbKind.Overhead);
            Check.True(SightLine.Clear(r0, 1.6, r1, 1.6, d, map), "under a canopy");
            map.RemoveOwner(0);
            map.Add(box, 0, 2.5, ClimbKind.Fence);
            Check.True(SightLine.Clear(r0, 1.6, r1, 1.6, d, map), "through a fence");
            // A registered building where the tiles say Building but the line passes over a lower roof: blocks only by height.
            map.RemoveOwner(0);
            var mb = (a + b) * 0.5;
            map.Add(new Rect(mb.X - 70, mb.Y - 70, 140, 140), 0, 6, ClimbKind.Building);
            Check.False(SightLine.Clear(a, 1.6, b, 1.6, d, map));
            Check.True(SightLine.Clear(a, 8, b, 8, d, map), "over a registered roof the tile doesn't block");
            Check.True(SightLine.Clear(a, 1.6, a + new Vec2(5, 0), 1.6, d, map), "very close: the ends are skipped");

            long before = GC.GetAllocatedBytesForCurrentThread();
            bool any = false;
            for (int i = 0; i < 2000; i++) any |= SightLine.Clear(a, 1.6, b, 1.6 + (i % 3), d, map);
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "sight lines allocate nothing");
        }

        // ------------------------------------------------------------ phase 15: callbacks rest, the street remembers robbery lines

        public void TestCallbacksRestAfterUse()
        {
            var chat = new NpcChat();
            var rng = NpcRng.Of(5);
            chat.Note(Gossip.Stare);
            chat.Tick(30f, 0);
            Check.Equal(LineCat.CallbackStare, chat.Callback(ref rng));
            chat.Spend(LineCat.CallbackStare);
            chat.Tick(10f, 0);
            Check.True(chat.Callback(ref rng) != LineCat.CallbackStare, "the street just brought it up");
            chat.Tick(NpcChat.CallbackRest, 0);
            Check.Equal(LineCat.CallbackStare, chat.Callback(ref rng), "fair game again later");
            chat.Spend(LineCat.CallbackStare);
            chat.Note(Gossip.Stare);
            chat.Tick(25f, 0);
            Check.Equal(LineCat.CallbackStare, chat.Callback(ref rng), "a new stare is new gossip");
        }

        public void TestStreetMemoryAcrossEncounters()
        {
            var keep = LineDeck.Street;
            try
            {
                LineDeck.Street = null;
                var a = new LineDeck(9); var b = new LineDeck(9);
                for (int i = 0; i < 6; i++) Check.Equal(a.Pick(RobLine.AfterCash), b.Pick(RobLine.AfterCash), "without the street memory a deck is its seed");
                LineDeck.Street = new RobLineMemory(48);
                int n = RobberyLines.Of(RobLine.AfterCash).Length;
                var said = new List<string>();
                for (int enc = 0; enc < n; enc++) { var d = new LineDeck((ulong)(enc * 7919 + 3)); said.Add(d.Pick(RobLine.AfterCash)); }
                Check.Equal(n, said.Distinct().Count(), "every victim says something different while the street remembers");
                long before = GC.GetAllocatedBytesForCurrentThread();
                var deck = new LineDeck(77);
                for (int i = 0; i < 500; i++) deck.Pick((RobLine)(i % 20));
                Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "no allocation per pick");
            }
            finally { LineDeck.Street = keep; }
        }

        // ------------------------------------------------------------ phase 15: the new lines keep the rules

        static readonly string[] Banned =
        {
            "fuck", "shit", "bitch", "bastard", "dick", "crap", "piss", "slut", "whore", "retard", "lunatic", "crazy", "insane",
            "gta", "rockstar", "need for speed", "ferrari", "porsche", "lamborghini", "toyota", "honda", "bmw", "nike", "adidas", "iphone", "instagram",
            "tiktok", "youtube", "uber", "starbucks", "sexy", "drug", "weed", "cocaine", "blind", "deaf",
        };

        static string Clean(string s) => " " + new string(s.ToLowerInvariant().Select(ch => char.IsLetter(ch) ? ch : ' ').ToArray()) + " ";

        public void TestNewLinesFollowTheRules()
        {
            Check.True(NpcLines.Count >= 523 + 150, $"street lines grew ({NpcLines.Count})");
            Check.True(RobberyLines.Total >= 382 + 43, $"robbery lines grew ({RobberyLines.Total})");
            Check.True(NpcLines.CountOf(LineCat.MeetCheer) >= 12 && NpcLines.CountOf(LineCat.MeetRev) >= 10, "the meet crowd has its own lines");
            Check.True(RobberyLines.Of(RobLine.CarLockGone).Length >= 6, "the stand-off's end has lines");
            Check.Equal(NpcLines.CountOf(LineCat.ArgueA), NpcLines.CountOf(LineCat.ArgueB), "every argument still has its answer");
            var all = NpcLines.All.Select(l => l.Text).Concat(Enum.GetValues(typeof(RobLine)).Cast<RobLine>().SelectMany(RobberyLines.Of)).ToList();
            var seen = new HashSet<string>();
            foreach (var t in all)
            {
                Check.True(!string.IsNullOrWhiteSpace(t) && t.Length <= 120, "length: " + t);
                var c = Clean(t);
                foreach (var w in Banned) Check.False(c.Contains(" " + w + " ") || (w.Contains(' ') && c.Contains(w)), $"'{w}' in: {t}");
            }
            foreach (LineCat cat in Enum.GetValues(typeof(LineCat)))
            {
                if (cat == LineCat.None) continue;
                var s = new HashSet<string>();
                for (int i = 0; i < NpcLines.CountOf(cat); i++) Check.True(s.Add(NpcLines.Get(NpcLines.Start(cat) + i).Text), "duplicate in " + cat);
            }
            foreach (RobLine k in Enum.GetValues(typeof(RobLine))) Check.Equal(RobberyLines.Of(k).Length, RobberyLines.Of(k).Distinct().Count(), "duplicate in " + k);
            // An argument opener added this round is answered by the reply added with it.
            int lastA = NpcLines.Start(LineCat.ArgueA) + NpcLines.CountOf(LineCat.ArgueA) - 1;
            Check.Equal("You've reversed into the same bin twice.", NpcLines.Get(NpcLines.ArgueReply(lastA)).Text);
        }

        public void TestThirtyMinutesWithoutRepeats()
        {
            int worst = 0, rworst = 0, three = 0;
            for (int seed = 1; seed <= 6; seed++)
            {
                var r = ChatterSim11.Run(seed, 30);
                Check.True(r.NpcSaid > 150 && r.RobSaid > 40, $"the sim talks ({r.NpcSaid}, {r.RobSaid})");
                worst = Math.Max(worst, r.MaxNpcRepeat); rworst = Math.Max(rworst, r.MaxRobRepeat); three += r.NpcAtLeast(3) + r.RobAtLeast(3);
            }
            Check.True(worst <= 3, $"a street line came round {worst} times in 30 minutes");
            Check.True(rworst <= 3, $"a robbery line came round {rworst} times in 30 minutes");
            Check.True(three <= 3, $"{three} lines said three times or more across six 30-minute sessions");
        }

        // ------------------------------------------------------------ phase 13: the locked-doors stand-off runs out

        static JackInput J(bool demand = false) => new JackInput { Dt = 0.1, Metres = 1.5, Demand = demand };

        public void TestLockedStandOffEndsWhenTheLightChanges()
        {
            for (ulong seed = 1; seed <= 12; seed++)
            {
                var j = new Carjack();
                j.Begin(JackResist.LocksDoors, RobArea.Ordinary, false, false, seed);
                double t = 0;
                var ev = new List<RobEvent>();
                for (int n = 0; n < 400 && j.Active; n++)
                {
                    j.Step(J());
                    if (j.Phase == JackPhase.Locked || !j.Active) t += 0.1;
                    for (int i = 0; i < j.EventCount; i++) ev.Add(j.Event(i));
                }
                Check.False(j.Active, "it ends on its own");
                Check.True(j.TimedOut && j.Outcome == JackOutcome.Escaped, "the light changed, they drove off");
                Check.True(t >= Carjack.LockMin - 0.05 && t <= Carjack.LockMax + 0.25, $"after 8-12 s ({t:0.0})");
                Check.True(ev.Any(e => e.Kind == RobEventKind.FloorIt), "they pull away");
                Check.True(ev.Any(e => e.Kind == RobEventKind.Say && RobberyLines.Of(RobLine.CarLockGone).Contains(e.Line)), "with a parting line");
            }
            // Smash it in time and the clock doesn't matter.
            var s = new Carjack();
            s.Begin(JackResist.LocksDoors, RobArea.Ordinary, false, false, 4);
            for (int n = 0; n < 20 && s.Phase != JackPhase.Locked; n++) s.Step(J());
            for (int n = 0; n < 60 && s.Active && !s.Smashed; n++) s.Step(J(demand: true));
            Check.True(s.Smashed && !s.TimedOut, "a smashed window isn't a timeout");
        }

        // ------------------------------------------------------------ phase 14: racer voices

        public void TestRacerVoicesBudgetPanDoppler()
        {
            var v = new RacerVoices11(48000);
            v.Begin(0, 0, 0, 0, 0, 0, 1, 0, 0);
            v.Add(1, (int)EngineVoice.BigV8, 30, 0, 5, 0, 0, 0, 0.3f, 0.5f);     // right, 30 m
            v.Add(2, (int)EngineVoice.V12Scream, -8, 0, 0, 0, 0, 0, 0.5f, 0.8f);  // left, 8 m
            v.Add(3, (int)EngineVoice.FlatSix, 0, 0, 50, 0, 0, -40, 0.7f, 1f);    // ahead, coming at 40 m/s
            v.Add(4, (int)EngineVoice.Car, 0, 0, -70, 0, 0, -40, 0.7f, 1f);       // behind, going away (4th nearest)
            v.Add(5, (int)EngineVoice.Car, 400, 0, 0, 0, 0, 0, 0.5f, 0.5f);       // out of range
            Check.Equal(4, v.Offered, "out of range isn't offered");
            v.End(1f);
            var bound = new HashSet<int>();
            for (int i = 0; i < RacerVoices11.Budget; i++) bound.Add(v.BoundId(i));
            Check.True(bound.SetEquals(new[] { 1, 2, 3 }), "the budget goes to the nearest three");
            int slot1 = -1, slot2 = -1, slot3 = -1;
            for (int i = 0; i < RacerVoices11.Budget; i++) { if (v.BoundId(i) == 1) slot1 = i; if (v.BoundId(i) == 2) slot2 = i; if (v.BoundId(i) == 3) slot3 = i; }
            Check.True(v.GainOf(slot2) > v.GainOf(slot1), "nearer is louder");
            Check.True(v.PitchOf(slot3) > 1.05f, "coming closer: pitch up");

            // Next frame: car 3 has passed and is going away; car 4 is gone; voices keep their cars.
            v.Begin(0, 0, 0, 0, 0, 0, 1, 0, 0);
            v.Add(1, (int)EngineVoice.BigV8, 30, 0, 5, 0, 0, 0, 0.3f, 0.5f);
            v.Add(2, (int)EngineVoice.V12Scream, -8, 0, 0, 0, 0, 0, 0.5f, 0.8f);
            v.Add(3, (int)EngineVoice.FlatSix, 0, 0, -20, 0, 0, -40, 0.7f, 1f);
            v.End(1f);
            Check.True(v.BoundId(slot1) == 1 && v.BoundId(slot2) == 2 && v.BoundId(slot3) == 3, "a voice keeps its car");
            Check.True(v.PitchOf(slot3) < 0.95f, "going away: pitch down");

            // Sound: stereo, the car on the left louder on the left; finite; no allocation.
            var buf = new float[2048];
            for (int k = 0; k < 30; k++) v.Render(buf, 2);
            double l = 0, r = 0;
            bool finite = true;
            for (int i = 0; i < buf.Length; i += 2) { l += Math.Abs(buf[i]); r += Math.Abs(buf[i + 1]); finite &= !float.IsNaN(buf[i]) && !float.IsNaN(buf[i + 1]); }
            Check.True(finite && l + r > 1, "it makes a sound");
            v.Begin(0, 0, 0, 0, 0, 0, 1, 0, 0);
            v.Add(2, (int)EngineVoice.V12Scream, -8, 0, 0, 0, 0, 0, 0.5f, 0.8f);
            v.End(1f);
            for (int k = 0; k < 80; k++) v.Render(buf, 2);
            l = r = 0;
            for (int i = 0; i < buf.Length; i += 2) { l += Math.Abs(buf[i]); r += Math.Abs(buf[i + 1]); }
            Check.True(l > r * 1.5, $"a car on the left is on the left ({l:0.0} vs {r:0.0})");

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 200; f++)
            {
                v.Begin(f * 0.1f, 0, 0, 1, 0, 0, 1, 0, 0);
                for (int c = 0; c < 10; c++) v.Add(c, c % 12, c * 9f, 0, 3, 0, 0, 20, 0.5f, 0.5f);
                v.End(0.9f);
                v.Render(buf, 2);
            }
            Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "racer voices allocate nothing");
            v.Stop();
            Check.Equal(0, v.Sounding);
        }

        // ------------------------------------------------------------ phase 14: the meet's crowd

        public void TestMeetCrowdReactions()
        {
            var cheer = new HashSet<LifeAct> { LifeAct.Clap, LifeAct.FistPump, LifeAct.DanceBounce, LifeAct.FilmCar, LifeAct.Point };
            var rev = new HashSet<LifeAct> { LifeAct.Gasp, LifeAct.Point, LifeAct.FistPump, LifeAct.Nod, LifeAct.Laugh, LifeAct.ThumbsUp };
            int film = 0, lines = 0, revLines = 0;
            var idleActs = new HashSet<LifeAct>();
            for (int id = 0; id < 300; id++)
            {
                var p = NpcPersona.Of(id * 31 + 7);
                var rng = NpcRng.Of(id, 11);
                var go = MeetCrowd11.React(p, MeetMoment.Go, ref rng);
                Check.True(cheer.Contains(go.Act) && go.Delay >= 0 && go.Delay < 0.8f && go.Seconds > 1f, "GO: " + go.Act);
                if (go.Film) { film++; Check.Equal(LifeAct.FilmCar, go.Act); }
                if (go.Say == LineCat.MeetCheer) lines++;
                var r = MeetCrowd11.React(p, MeetMoment.Rev, ref rng);
                Check.True(rev.Contains(r.Act), "rev: " + r.Act);
                if (r.Say == LineCat.MeetRev) revLines++;
                var idle = MeetCrowd11.React(p, MeetMoment.Idle, ref rng);
                Check.True(idle.Act != LifeAct.None && Motion10.Fits(idle.Act, PropHeld.None, false), "idle: " + idle.Act);
                idleActs.Add(idle.Act);
                var cd = MeetCrowd11.React(p, MeetMoment.Countdown, ref rng);
                Check.True(cd.Act != LifeAct.None);
            }
            Check.True(film > 20 && film < 200, $"some film the launch ({film}/300)");
            Check.True(lines > 30 && lines < 200 && revLines > 10, $"some shout ({lines} cheers, {revLines} at revs)");
            Check.True(idleActs.Count >= 5, $"between races they do different things ({idleActs.Count})");
            var a1 = NpcRng.Of(3, 3); var a2 = NpcRng.Of(3, 3);
            Check.Equal(MeetCrowd11.React(NpcPersona.Of(3), MeetMoment.Go, ref a1).Act, MeetCrowd11.React(NpcPersona.Of(3), MeetMoment.Go, ref a2).Act, "deterministic");
        }
    }
}
