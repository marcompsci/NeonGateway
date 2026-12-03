using System;
using System.Collections.Generic;
using System.Text;

namespace NeonCore
{
    /// <summary>
    /// Round 11 (phase 15): how often lines repeat in play. Thirty minutes of street chatter are replayed through the real
    /// picker (<see cref="NpcChat"/>: gap, bubble cap, recent ring, tone weighting by a random passer-by) with the trigger
    /// rates the Unity side produces (read off NpcLife10: ambient chances per person in earshot, greetings and callbacks
    /// on foot, car comments and near misses while driving, a stare every couple of minutes, arguments, music and the
    /// night meet), across a session that walks, drives, changes weather and ends at a meet. Robbery lines go through
    /// the real <see cref="HoldUp"/> / <see cref="Carjack"/> state machines with a busy player (a hold-up or a carjack
    /// every ~90 s). The result counts each line and each category, so thin categories show as lines said again and
    /// again. Allocates (a test and tuning tool, never called in play).
    /// </summary>
    public static class ChatterSim11
    {
        public sealed class Result
        {
            public int Minutes;
            /// <summary>Times each NPC line (NpcLines index) was said.</summary>
            public int[] Npc;
            /// <summary>Times each robbery line text was said.</summary>
            public readonly Dictionary<string, int> Rob = new Dictionary<string, int>();
            public readonly Dictionary<string, RobLine> RobBank = new Dictionary<string, RobLine>();
            public int NpcSaid, RobSaid;

            public int MaxNpcRepeat { get { int m = 0; foreach (var c in Npc) m = Math.Max(m, c); return m; } }
            public int MaxRobRepeat { get { int m = 0; foreach (var kv in Rob) m = Math.Max(m, kv.Value); return m; } }

            /// <summary>Lines said at least `times` times.</summary>
            public int NpcAtLeast(int times) { int n = 0; foreach (var c in Npc) if (c >= times) n++; return n; }
            public int RobAtLeast(int times) { int n = 0; foreach (var kv in Rob) if (kv.Value >= times) n++; return n; }

            /// <summary>Picks per line in a category (said / lines): above ~1.5 the same lines come round again.</summary>
            public double Pressure(LineCat c)
            {
                int n = NpcLines.CountOf(c), s = NpcLines.Start(c), said = 0;
                for (int i = 0; i < n; i++) said += Npc[s + i];
                return n > 0 ? (double)said / n : 0;
            }

            public int SaidIn(LineCat c)
            {
                int n = NpcLines.CountOf(c), s = NpcLines.Start(c), said = 0;
                for (int i = 0; i < n; i++) said += Npc[s + i];
                return said;
            }

            public int SaidIn(RobLine k) { int n = 0; foreach (var l in RobberyLines.Of(k)) if (Rob.TryGetValue(l, out var c)) n += c; return n; }
            public double Pressure(RobLine k) => (double)SaidIn(k) / Math.Max(1, RobberyLines.Of(k).Length);

            public string Report()
            {
                var sb = new StringBuilder();
                sb.AppendLine($"{Minutes} min: {NpcSaid} street lines (max repeat {MaxNpcRepeat}, {NpcAtLeast(3)} said 3+ times), {RobSaid} robbery lines (max repeat {MaxRobRepeat}, {RobAtLeast(3)} said 3+ times)");
                foreach (LineCat c in Enum.GetValues(typeof(LineCat)))
                    if (c != LineCat.None && SaidIn(c) > 0) sb.Append($"{c} {SaidIn(c)}/{NpcLines.CountOf(c)}; ");
                sb.AppendLine();
                foreach (RobLine k in Enum.GetValues(typeof(RobLine)))
                    if (SaidIn(k) > 0) sb.Append($"{k} {SaidIn(k)}/{RobberyLines.Of(k).Length}; ");
                sb.AppendLine();
                return sb.ToString();
            }
        }

        struct Seg { public float Minutes, Hour; public bool Foot, Festival, Meet; public WeatherFeel Weather; }

        /// <summary>The session: day on foot, fog, a rainy drive, a night drive, the festival at night, then a meet.</summary>
        static readonly Seg[] Session =
        {
            new Seg { Minutes = 6, Hour = 13, Foot = true, Weather = WeatherFeel.Mild },
            new Seg { Minutes = 4, Hour = 8, Foot = true, Weather = WeatherFeel.Cold },
            new Seg { Minutes = 7, Hour = 17, Foot = false, Weather = WeatherFeel.Wet },
            new Seg { Minutes = 5, Hour = 22, Foot = false, Weather = WeatherFeel.Mild },
            new Seg { Minutes = 4, Hour = 21, Foot = true, Festival = true, Weather = WeatherFeel.Hot },
            new Seg { Minutes = 4, Hour = 23, Foot = false, Meet = true, Weather = WeatherFeel.Windy },
        };

        public static Result Run(int seed = 11, int minutes = 30)
        {
            var r = new Result { Minutes = minutes, Npc = new int[NpcLines.Count] };
            var chat = new NpcChat();
            var rng = NpcRng.Of(seed, 1111);
            const float dt = 0.1f;
            float total = minutes * 60f, t = 0f;
            float segStart = 0f, sessionLen = 0f;
            foreach (var s in Session) sessionLen += s.Minutes * 60f;
            var bubbleEnds = new float[8];
            float stareNext = 40f, argueNext = 90f, robNext = 45f;
            int robCount = 0;
            var actorDeck = new LineDeck((ulong)seed * 977 + 5);
            var keepStreet = LineDeck.Street;
            LineDeck.Street = new RobLineMemory();   // as in the game (Bootstrap sets one)
            while (t < total)
            {
                // Which part of the session (it loops if asked for more than ~30 minutes).
                float st = (t - segStart) % sessionLen, acc = 0f;
                var seg = Session[0];
                foreach (var s in Session) { if (st < acc + s.Minutes * 60f) { seg = s; break; } acc += s.Minutes * 60f; }
                int up = 0;
                for (int i = 0; i < bubbleEnds.Length; i++) if (bubbleEnds[i] > t) up++;
                chat.Tick(dt, up);
                var ctx = new NpcContext { Hour = seg.Hour, Weather = seg.Weather, Festival = seg.Festival, PlayerOnFoot = seg.Foot };

                // Small talk from the people in earshot: ~10 on foot, ~4 from a car; each at NpcLife10's chance.
                float people = seg.Foot ? 10f : seg.Meet ? 8f : 4f;
                float ambient = 0.012f * 1.3f * people * 0.55f;   // 0.55: people still cooling off from their last line
                if (rng.Chance(ambient * dt)) Say(r, chat, ref rng, NpcChat.Ambient(ctx, ref rng, rng.Chance(0.12f)), false, bubbleEnds, t);
                if (seg.Foot)
                {
                    // Someone close, facing you: a greeting or a callback (~ every 25 s), an outfit comment is separate.
                    if (rng.Chance(0.04f * dt))
                    {
                        var cb = chat.Callback(ref rng);
                        var said = cb != LineCat.None && rng.Chance(0.6f) ? cb : LineCat.Greeting;
                        if (Say(r, chat, ref rng, said, false, bubbleEnds, t) >= 0) chat.Spend(said);
                    }
                    if (t >= stareNext)
                    {
                        stareNext = t + rng.Range(90f, 150f);
                        if (rng.Chance(0.45f)) Say(r, chat, ref rng, LineCat.StareGlance, true, bubbleEnds, t);
                        Say(r, chat, ref rng, LineCat.StareAsk, true, bubbleEnds, t + 2f);
                        var who = NpcPersona.Of(rng.Below(100000));
                        var react = StareWatch.Choose(who, ref rng);
                        Say(r, chat, ref rng, StareWatch.LineFor(react), true, bubbleEnds, t + 4f);
                        chat.Note(Gossip.Stare);
                    }
                    if (t >= argueNext)
                    {
                        argueNext = t + rng.Range(150f, 260f);
                        int a = Say(r, chat, ref rng, LineCat.ArgueA, false, bubbleEnds, t);
                        if (a >= 0) { int b = NpcLines.ArgueReply(a); if (b >= 0) { r.Npc[b]++; r.NpcSaid++; chat.Mark(b); } }
                    }
                    if (seg.Festival && rng.Chance(0.01f * dt)) Say(r, chat, ref rng, rng.Chance(0.5f) ? LineCat.Dance : LineCat.Laugh, false, bubbleEnds, t);
                }
                else
                {
                    // Driving past people: a comment on the car every ~16 s, near misses, crashes, music at lights.
                    if (rng.Chance(0.06f * dt))
                    {
                        float u = rng.F();
                        var cat = u < 0.45f ? LineCat.CarFast : u < 0.62f ? LineCat.CarAdmire : u < 0.72f ? LineCat.CarBeatUp
                                : u < 0.78f ? LineCat.CarBike : u < 0.84f ? LineCat.CarPolice : u < 0.9f ? LineCat.CarVan : u < 0.95f ? LineCat.CarTow : LineCat.CarScooter;
                        Say(r, chat, ref rng, cat, true, bubbleEnds, t);
                    }
                    if (rng.Chance(0.03f * dt)) { Say(r, chat, ref rng, LineCat.NearMiss, true, bubbleEnds, t); chat.Note(Gossip.NearMiss); }
                    if (rng.Chance(0.008f * dt)) { Say(r, chat, ref rng, LineCat.Crash, true, bubbleEnds, t); chat.Note(Gossip.Crash); }
                    if (rng.Chance(0.012f * dt)) Say(r, chat, ref rng, LineCat.Music, false, bubbleEnds, t);
                    if (seg.Meet && rng.Chance(0.09f * dt)) Say(r, chat, ref rng, rng.Chance(0.6f) ? LineCat.MeetCheer : LineCat.MeetRev, true, bubbleEnds, t);
                }

                // Robbery: a busy player - a hold-up or a carjack every ~90 s.
                if (t >= robNext)
                {
                    robNext = t + rng.Range(60f, 120f);
                    robCount++;
                    ulong s = (ulong)(seed * 7919 + robCount * 104729);
                    if (robCount % 3 == 0) RunJack(r, s, ref rng);
                    else RunHold(r, s, ref rng, ref actorDeck);
                }
                t += dt;
            }
            LineDeck.Street = keepStreet;
            return r;
        }

        static int Say(Result r, NpcChat chat, ref NpcRng rng, LineCat cat, bool urgent, float[] ends, float t)
        {
            if (cat == LineCat.None || !chat.Open(urgent)) return -1;
            var who = NpcPersona.Of(rng.Below(100000));
            var mood = (NpcMood)rng.Below(5);
            int idx = chat.Pick(cat, who, mood, ref rng);
            if (idx < 0) return -1;
            chat.Mark(idx);
            r.Npc[idx]++;
            r.NpcSaid++;
            for (int i = 0; i < ends.Length; i++)
                if (ends[i] <= t) { ends[i] = t + NpcChat.ReadTime(NpcLines.Get(idx).Text); break; }
            return idx;
        }

        static void NoteRob(Result r, string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            r.Rob.TryGetValue(line, out int c);
            r.Rob[line] = c + 1;
            r.RobSaid++;
        }

        static void RunHold(Result r, ulong seed, ref NpcRng rng, ref LineDeck actors)
        {
            var area = (RobArea)rng.Below(4);
            var kind = rng.Chance(0.2f) ? VictimKind.CrewMember : VictimKind.Pedestrian;
            var v = RobberyRules.Profile(seed, rng.Below(100000), kind, area, true, 0, kind == VictimKind.CrewMember ? 1 : -1);
            var h = new HoldUp();
            h.Begin(v, true, rng.Chance(0.1f), seed);
            for (int k = 0; k < h.EventCount; k++) if (h.Event(k).Kind == RobEventKind.Say) NoteRob(r, h.Event(k).Line);
            float demandIn = rng.Range(1f, 2.5f);
            bool hit = false;
            for (int n = 0; n < 400 && h.Active; n++)
            {
                demandIn -= 0.1f;
                bool demand = demandIn <= 0f;
                if (demand) demandIn = rng.Range(1.2f, 3f);
                bool punch = h.Phase == HoldPhase.Fighting && !hit && rng.Chance(0.05f);
                if (punch) hit = true;
                h.Step(new HoldInput { Dt = 0.1, Metres = h.Running ? 6 + n * 0.05 : 2.5, Armed = true, Aimed = true, Demand = demand, Hit = punch });
                for (int k = 0; k < h.EventCount; k++) if (h.Event(k).Kind == RobEventKind.Say) NoteRob(r, h.Event(k).Line);
            }
            // Bystanders: about one line per hold-up from the shared actor deck.
            float u = rng.F();
            if (u < 0.45f) NoteRob(r, actors.Pick(RobLine.Film));
            else if (u < 0.7f) { NoteRob(r, actors.Pick(RobLine.Intervene)); if (rng.Chance(0.5f)) NoteRob(r, actors.Pick(RobLine.InterveneBackOff)); }
        }

        static void RunJack(Result r, ulong seed, ref NpcRng rng)
        {
            var area = (RobArea)rng.Below(4);
            bool armed = rng.Chance(0.6f);
            var j = new Carjack();
            j.Begin(RobberyRules.PickJack(seed, area, armed, rng.Chance(0.15f)), area, false, armed, seed);
            for (int k = 0; k < j.EventCount; k++) if (j.Event(k).Kind == RobEventKind.Say) NoteRob(r, j.Event(k).Line);
            float demandIn = rng.Range(1f, 2f);
            for (int n = 0; n < 300 && j.Active; n++)
            {
                demandIn -= 0.1f;
                bool demand = demandIn <= 0f;
                if (demand) demandIn = rng.Range(1.5f, 3.5f);
                j.Step(new JackInput { Dt = 0.1, Metres = 1.5, Armed = armed, Aimed = armed, Demand = demand });
                for (int k = 0; k < j.EventCount; k++) if (j.Event(k).Kind == RobEventKind.Say) NoteRob(r, j.Event(k).Line);
            }
            if (j.Resist == JackResist.BringsFriend) NoteRob(r, j.Shout(RobLine.CarFriendBack));
            if (j.Chasing) for (int i = 0; i < 3; i++) NoteRob(r, j.Shout(RobLine.CarChase));
        }
    }
}
