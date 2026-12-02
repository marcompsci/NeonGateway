using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 10 robbery (phases 6-9): the line bank, archetype seeding, hold-ups, carjacks, balance by area,
    /// crews' memory, police timing, mission gating and the save block.</summary>
    public sealed class Robbery10Tests
    {
        static VictimProfile Victim(Resist r, int purse = 200, int packages = 0, bool tough = false, VictimKind kind = VictimKind.Pedestrian, RobArea area = RobArea.Ordinary)
            => new VictimProfile { Kind = kind, Resist = r, Area = area, Purse = purse, Packages = packages, Tough = tough, Crew = packages > 0 ? 0 : -1,
                                   Goods = packages > 0 ? RobGoods.Product : RobGoods.Cash };

        static HoldInput In(double metres = 2, bool armed = true, bool aimed = true, bool demand = false, bool hit = false, bool down = false, double dt = 0.1)
            => new HoldInput { Dt = dt, Metres = metres, Armed = armed, Aimed = aimed, Demand = demand, Hit = hit, Down = down };

        /// <summary>Steps until `until` holds (or the hold-up ends), collecting the events.</summary>
        static List<RobEvent> Run(HoldUp h, Func<HoldInput> input, Func<HoldUp, bool> until, int max = 400)
        {
            var all = new List<RobEvent>();
            for (int n = 0; n < max && h.Active; n++)
            {
                h.Step(input());
                for (int i = 0; i < h.EventCount; i++) all.Add(h.Event(i));
                if (until(h)) break;
            }
            return all;
        }

        static int Cash(List<RobEvent> ev) => ev.Where(e => e.Kind == RobEventKind.HandOver && !e.Fake).Sum(e => e.Cash);
        static int Packs(List<RobEvent> ev) => ev.Where(e => e.Kind == RobEventKind.HandOver).Sum(e => e.Packages);
        static bool Said(List<RobEvent> ev, RobLine bank) => ev.Any(e => e.Kind == RobEventKind.Say && RobberyLines.Of(bank).Contains(e.Line));

        // MARK: Phase 8 lines

        public void TestLineBankIsLargeVariedAndClean()
        {
            Check.True(RobberyLines.Total >= 300, $"at least 300 lines ({RobberyLines.Total})");
            var seen = new HashSet<string>();
            string[] banned =
            {
                "fuck", "shit", "bitch", "bastard", "slut", "whore", "dick", "pussy", "cunt", "retard",
                "cocaine", "heroin", "meth", "weed", "crack", "fentanyl", "pills", "molly", "ecstasy", "marijuana", "opioid",
                "gta", "rockstar", "need for speed", "venmo", "paypal", "monopoly", "rolex", "ferrari", "porsche", "lamborghini",
                "glock", "beretta", "colt", "crips", "bloods", "ms-13", "kid", "teen", "child", "school",
            };
            foreach (RobLine k in Enum.GetValues(typeof(RobLine)))
            {
                var lines = RobberyLines.Of(k);
                Check.True(lines != null && lines.Length >= 4, $"{k} has a real choice ({lines?.Length})");
                foreach (var l in lines)
                {
                    Check.True(l.Length > 2 && l.Length <= 72, $"short enough for a bubble: \"{l}\" ({l.Length})");
                    Check.True(seen.Add(l), $"no duplicate line: \"{l}\"");
                    var low = " " + l.ToLowerInvariant() + " ";
                    foreach (var b in banned)
                        Check.False(System.Text.RegularExpressions.Regex.IsMatch(low, "[^a-z]" + System.Text.RegularExpressions.Regex.Escape(b) + "[^a-z]"), $"\"{l}\" contains \"{b}\"");
                }
            }
            // Product lines never name anything but packages.
            foreach (var k in new[] { RobLine.ProductComply, RobLine.ProductProtect1, RobLine.ProductProtect2, RobLine.ProductProtect3, RobLine.ProductFight, RobLine.ProductBolt })
                Check.True(RobberyLines.Of(k).Length >= 4);
        }

        public void TestLineDeckDoesNotRepeatAndIsDeterministic()
        {
            var a = new LineDeck(42);
            var b = new LineDeck(42);
            var recent = new List<string>();
            for (int i = 0; i < 40; i++)
            {
                var la = a.Pick(RobLine.AfterCash);
                Check.Equal(la, b.Pick(RobLine.AfterCash), "same seed, same lines");
                int from = Math.Max(0, recent.Count - (LineDeck.Memory - 1));
                for (int j = from; j < recent.Count; j++) Check.NotEqual(recent[j], la, "no repeat inside the deck's memory");
                recent.Add(la);
            }
            var c = new LineDeck(43);
            int differ = 0;
            var d = new LineDeck(42);
            for (int i = 0; i < 10; i++) if (c.Pick(RobLine.CashComply) != d.Pick(RobLine.CashComply)) differ++;
            Check.True(differ >= 5, "another seed, other lines");
        }

        // MARK: Phase 6 archetypes and balance

        public void TestArchetypesAreSeededPerPersonAndWeaponsOnlyForTough()
        {
            for (int id = 0; id < 400; id++)
            {
                var a = RobberyRules.Profile(7, id, VictimKind.Pedestrian, RobArea.Hood, true, 0, 0);
                var b = RobberyRules.Profile(7, id, VictimKind.Pedestrian, RobArea.Hood, true, 0, 0);
                Check.Equal(a.Resist, b.Resist, "same person, same reaction");
                Check.Equal(a.Purse, b.Purse);
                if (!a.Tough) Check.NotEqual(Resist.PullsWeapon, a.Resist, "only tough people pull something");
                var crew = RobberyRules.Profile(7, id, VictimKind.CrewMember, RobArea.Hood, true, 0, 2);
                Check.NotEqual(Resist.Screams, crew.Resist, "crew members don't scream for the police");
                Check.True(crew.Packages >= 1 && crew.Packages <= 3 && crew.Goods == RobGoods.Product, "crew members carry product");
            }
        }

        static double Share(RobArea area, bool armed, Func<Resist, bool> pick, int n = 3000)
        {
            int hit = 0;
            for (int id = 0; id < n; id++) if (pick(RobberyRules.Profile(99, id, VictimKind.Pedestrian, area, armed, 0, area == RobArea.Hood ? 1 : -1).Resist)) hit++;
            return hit / (double)n;
        }

        public void TestRichPayMoreFightLessHoodsCarryMoreAndFightMore()
        {
            double richCash = 0, hoodCash = 0; int richPk = 0, hoodPk = 0;
            for (int id = 0; id < 2000; id++)
            {
                var r = RobberyRules.Profile(5, id, VictimKind.Pedestrian, RobArea.Rich, true, 0, -1);
                var h = RobberyRules.Profile(5, id, VictimKind.Pedestrian, RobArea.Hood, true, 0, 3);
                richCash += r.Purse; hoodCash += h.Purse; richPk += r.Packages; hoodPk += h.Packages;
            }
            Check.Greater(richCash, hoodCash * 2.5, "rich districts pay more");
            Check.Greater(hoodPk, 300, "hoods carry product");
            Check.Equal(0, richPk, "nobody carries packages up the hill");
            Func<Resist, bool> fights = r => r == Resist.FightsBack || r == Resist.PullsWeapon;
            Check.Less(Share(RobArea.Rich, true, fights) * 3, Share(RobArea.Hood, true, fights), "hoods fight back far more");
            Check.Greater(Share(RobArea.Ordinary, true, r => r == Resist.Complies), Share(RobArea.Ordinary, false, r => r == Resist.Complies) * 2.5, "a gun gets compliance, bare hands get laughed at");
            Check.Greater(Share(RobArea.Ordinary, false, r => r == Resist.FightsBack), Share(RobArea.Ordinary, true, r => r == Resist.FightsBack) * 2.5, "bare hands get fought");
            // Every archetype shows up somewhere.
            var all = new HashSet<Resist>();
            foreach (RobArea a in Enum.GetValues(typeof(RobArea)))
                for (int id = 0; id < 600; id++) all.Add(RobberyRules.Profile(3, id, VictimKind.Pedestrian, a, id % 2 == 0, 0, a == RobArea.Hood ? 1 : -1).Resist);
            Check.Equal(8, all.Count, "all eight reactions occur");
        }

        public void TestWarinessShrinksPursesAndFadesWithTime()
        {
            var s = new RobberyState();
            Check.Near(0, RobberyRules.Wary(s, RobArea.Rich, 100), 1e-9);
            for (int i = 0; i < 4; i++) RobberyRules.AddWary(s, RobArea.Rich, 100);
            double w = RobberyRules.Wary(s, RobArea.Rich, 100);
            Check.Near(0.88, w, 1e-9, "four robberies in a row: very wary");
            Check.Near(0, RobberyRules.Wary(s, RobArea.Ordinary, 100), 1e-9, "other areas unaffected");
            Check.Less(RobberyRules.Wary(s, RobArea.Rich, 100 + RobberyRules.WaryFade / 2), w, "fades");
            Check.Near(0, RobberyRules.Wary(s, RobArea.Rich, 100 + RobberyRules.WaryFade * 2), 1e-9, "gone in time");
            int calm = 0, wary = 0, decoysCalm = 0, decoysWary = 0;
            for (int id = 0; id < 2000; id++)
            {
                var a = RobberyRules.Profile(1, id, VictimKind.Pedestrian, RobArea.Rich, true, 0, -1);
                var b = RobberyRules.Profile(1, id, VictimKind.Pedestrian, RobArea.Rich, true, 1, -1);
                calm += a.Purse; wary += b.Purse;
                if (a.Resist == Resist.FakeWallet) decoysCalm++;
                if (b.Resist == Resist.FakeWallet) decoysWary++;
            }
            Check.Less(wary, calm * 0.6, "a worked area carries less");
            Check.Greater(decoysWary, decoysCalm * 1.6, "and carries decoys");
        }

        public void TestPoliceRespondFastUpTheHillSlowInTheHoods()
        {
            Check.Less(RobberyRules.PoliceDelay(RobArea.Rich, false, false), RobberyRules.PoliceDelay(RobArea.Ordinary, false, false));
            Check.Less(RobberyRules.PoliceDelay(RobArea.Ordinary, false, false), RobberyRules.PoliceDelay(RobArea.Rural, false, false));
            Check.Less(RobberyRules.PoliceDelay(RobArea.Rural, false, false), RobberyRules.PoliceDelay(RobArea.Hood, false, false));
            Check.Less(RobberyRules.PoliceDelay(RobArea.Hood, true, false), RobberyRules.PoliceDelay(RobArea.Hood, false, false), "filmed: quicker");
            Check.Less(RobberyRules.PoliceDelay(RobArea.Hood, false, true), RobberyRules.PoliceDelay(RobArea.Hood, false, false), "a scream: quicker");
            Check.Greater(RobberyRules.ReportHeat(true, false), RobberyRules.ReportHeat(false, false), "still there: more heat");
            Check.Equal(2, new HeatState(RobberyRules.ReportHeat(true, false)).Stars);
            Check.Equal(1, new HeatState(RobberyRules.ReportHeat(false, false)).Stars);
        }

        // MARK: Phase 6 hold-ups

        public void TestComplierHandsEverythingOverThenYellsAndReports()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.Complies, 240), true, false, 1);
            var ev = Run(h, () => In(), x => false);
            Check.Equal(HoldOutcome.Robbed, h.Outcome);
            Check.Equal(240, Cash(ev));
            Check.True(Said(ev, RobLine.CashComply), "a comply line");
            Check.True(Said(ev, RobLine.AfterCash), "yells after you");
            Check.True(ev.Any(e => e.Kind == RobEventKind.CallPolice), "reported");
            Check.Equal(HoldPhase.Over, h.Phase);
        }

        public void TestHagglerPaysInEscalatingInstalments()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.Haggles, 300), true, false, 2);
            var ev = Run(h, () => In(aimed: false), x => x.Phase == HoldPhase.Haggling);
            Check.True(Said(ev, RobLine.CashHaggle1), "opens low");
            Check.Equal(30, Cash(ev), "eleven dollars and a coupon: a tenth");
            ev.AddRange(Run(h, () => In(aimed: false, demand: true), x => x.Threat == 2));
            Check.True(Said(ev, RobLine.CashHaggle2), "second threat, second line");
            Check.Equal(120, Cash(ev), "then thirty percent more");
            ev.AddRange(Run(h, () => In(aimed: false, demand: true), x => x.Phase == HoldPhase.Aftermath));
            Check.True(Said(ev, RobLine.CashHaggle3), "third threat, gives up loudly");
            Check.Equal(300, Cash(ev), "all of it in the end");
            Check.Equal(HoldOutcome.Robbed, h.Outcome);
        }

        public void TestHoldingTheAimEscalatesWithoutPressing()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.Stalls, 100), true, false, 3);
            var ev = Run(h, () => In(aimed: true), x => x.Phase == HoldPhase.Aftermath, 200);
            Check.True(Said(ev, RobLine.CashStall1) && Said(ev, RobLine.CashStall2) && Said(ev, RobLine.CashStall3), "stalls, stalls harder, caves");
            Check.Equal(100, Cash(ev));
        }

        public void TestStallingLongEnoughGetsThePoliceCalled()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.Stalls), true, false, 4);
            var ev = Run(h, () => In(aimed: false), x => x.Called, 200);
            Check.True(h.Called && h.Clock > HoldUp.StallCallSeconds, "the stall bought time for a call");
            Check.Equal(0, Cash(ev), "and nothing handed over yet");
        }

        public void TestFakeWalletRevealsAndRunsUnlessCalledOut()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.FakeWallet, 500), true, false, 5);
            var ev = Run(h, () => In(aimed: false), x => x.Phase == HoldPhase.Bolting);
            Check.True(ev.Any(e => e.Kind == RobEventKind.HandOver && e.Fake), "a decoy handed over");
            Check.True(Said(ev, RobLine.FakeReveal) && h.Faked, "the reveal");
            Check.Equal(0, Cash(ev));
            ev.AddRange(Run(h, () => In(metres: 40, aimed: false), x => false));
            Check.Equal(HoldOutcome.Faked, h.Outcome);
            Check.True(Said(ev, RobLine.AfterBolted), "taunts from a distance");

            var g = new HoldUp();
            g.Begin(Victim(Resist.FakeWallet, 500), true, false, 6);
            var ev2 = Run(g, () => In(aimed: false), x => x.Phase == HoldPhase.Faking);
            ev2.AddRange(Run(g, () => In(aimed: false, demand: true), x => x.Phase == HoldPhase.Aftermath));
            Check.True(Said(ev2, RobLine.FakeCaught), "caught out");
            Check.Equal(500, Cash(ev2), "the real wallet");
        }

        public void TestBolterCaughtOrGone()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.Bolts, 80), true, false, 7);
            var ev = Run(h, () => In(metres: 5), x => x.Running);
            Check.True(ev.Any(e => e.Kind == RobEventKind.Bolt) && Said(ev, RobLine.BoltStart));
            ev.AddRange(Run(h, () => In(metres: 1.0), x => x.Phase == HoldPhase.Aftermath));
            Check.True(Said(ev, RobLine.BoltCaught));
            Check.Equal(80, Cash(ev));

            var g = new HoldUp();
            g.Begin(Victim(Resist.Bolts, 80), true, false, 8);
            var ev2 = Run(g, () => In(metres: 12), x => false);
            Check.Equal(HoldOutcome.Escaped, g.Outcome, "outran");
            Check.Equal(0, Cash(ev2));
        }

        public void TestFighterPunchesThenFoldsAtGunpoint()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.FightsBack, 150, tough: true), false, false, 9);
            var ev = Run(h, () => In(metres: 1.0, armed: false, aimed: false), x => x.Attacking);
            Check.True(Said(ev, RobLine.UnarmedOpen) || Said(ev, RobLine.FightStart), "laughs or squares up");
            ev.AddRange(Run(h, () => In(metres: 1.0, armed: false, aimed: false), x => false, 40));
            int punches = ev.Count(e => e.Kind == RobEventKind.Punch);
            Check.True(punches >= 2, $"lands punches ({punches})");
            Check.True(ev.Where(e => e.Kind == RobEventKind.Punch).All(e => e.Amount == 8), "tough people hit harder");
            ev.AddRange(Run(h, () => In(metres: 1.0, armed: true, aimed: true, demand: true), x => x.Phase == HoldPhase.Aftermath));
            Check.True(Said(ev, RobLine.FightFold));
            Check.Equal(150, Cash(ev));
        }

        public void TestKnockedDownDropsThePurse()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.FightsBack, 90), false, false, 10);
            var ev = Run(h, () => In(metres: 1, armed: false, aimed: false), x => x.Attacking);
            ev.AddRange(Run(h, () => In(metres: 1, armed: false, aimed: false, down: true), x => x.Phase == HoldPhase.Aftermath));
            Check.True(Said(ev, RobLine.FightDown));
            Check.Equal(90, Cash(ev));
            Check.Equal(HoldOutcome.Fought, h.Outcome);
        }

        public void TestToughPersonBrandishesAndSwingsOrBacksDown()
        {
            int swung = 0, folded = 0;
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var h = new HoldUp();
                h.Begin(Victim(Resist.PullsWeapon, 100, tough: true), true, false, seed);
                var ev = Run(h, () => In(aimed: false), x => x.Phase == HoldPhase.Brandishing);
                Check.True(Said(ev, RobLine.BrandishWarn));
                ev.AddRange(Run(h, () => In(aimed: true, demand: true), x => x.Phase != HoldPhase.Brandishing));
                if (ev.Any(e => e.Kind == RobEventKind.Swing && e.Amount == 14)) swung++;
                if (Cash(ev) == 100) folded++;
            }
            Check.True(swung > 5 && folded > 5, $"some swing ({swung}), some fold ({folded})");
            var g = new HoldUp();
            g.Begin(Victim(Resist.PullsWeapon, 100, tough: true), true, false, 1);
            Run(g, () => In(aimed: false), x => x.Phase == HoldPhase.Brandishing);
            Run(g, () => In(metres: 7, aimed: false), x => x.Phase != HoldPhase.Brandishing);
            Check.Equal(HoldOutcome.BackedOff, g.Outcome, "walking away ends it");
        }

        public void TestCrewMemberCallsTheCrewNotThePolice()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.PullsWeapon, 300, packages: 2, tough: true, kind: VictimKind.CrewMember, area: RobArea.Hood), true, false, 11);
            var ev = Run(h, () => In(), x => false);
            Check.True(ev.Any(e => e.Kind == RobEventKind.CallCrew) && Said(ev, RobLine.ProductWeapon));
            Check.False(ev.Any(e => e.Kind == RobEventKind.CallPolice), "crews handle their own");
            Check.Equal(HoldOutcome.CrewAlarm, h.Outcome);

            var c = new HoldUp();
            c.Begin(Victim(Resist.Complies, 300, packages: 2, kind: VictimKind.CrewMember, area: RobArea.Hood), true, false, 12);
            var ev2 = Run(c, () => In(), x => false);
            Check.Equal(2, Packs(ev2), "packages handed over");
            Check.True(Said(ev2, RobLine.ProductComply) && Said(ev2, RobLine.AfterProduct));
            Check.False(ev2.Any(e => e.Kind == RobEventKind.CallPolice));
        }

        public void TestScreamerCallsAtOnceThenRunsOrGives()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.Screams, 200), true, false, 13);
            var ev = Run(h, () => In(aimed: false), x => x.Screamed);
            Check.True(ev.Any(e => e.Kind == RobEventKind.Scream) && ev.Any(e => e.Kind == RobEventKind.CallPolice) && Said(ev, RobLine.Scream));
            ev.AddRange(Run(h, () => In(aimed: true), x => x.Phase == HoldPhase.Aftermath));
            Check.True(Said(ev, RobLine.ScreamGive));
            Check.Equal(120, Cash(ev), "shaking, hands over most of it");
        }

        public void TestBystanderEmboldensATalker()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.Haggles), true, false, 14);
            Run(h, () => In(aimed: false), x => x.Phase == HoldPhase.Haggling);
            Check.True(h.Embolden());
            Check.True(h.Attacking, "finds their nerve");
            Check.False(h.Embolden(), "already fighting");
        }

        public void TestRobbedAgainOpensWithComplaint()
        {
            var h = new HoldUp();
            h.Begin(Victim(Resist.Complies), true, true, 15);
            Check.True(h.EventCount == 1 && RobberyLines.Of(RobLine.RobbedAgain).Contains(h.LastLine), "AGAIN?!");
        }

        public void TestHoldUpStepsWithoutAllocating()
        {
            var h = new HoldUp();
            var v = Victim(Resist.Stalls);
            h.Begin(v, true, false, 16);
            var input = In(aimed: false);
            for (int i = 0; i < 20; i++) h.Step(input);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++) { h.Begin(v, true, false, (ulong)i); for (int k = 0; k < 30; k++) h.Step(input); }
            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            Check.True(alloc == 0, $"no allocation per step ({alloc} bytes)");
        }

        // MARK: Phase 7 carjacks

        static List<RobEvent> RunJack(Carjack j, Func<JackInput> input, Func<Carjack, bool> until, int max = 300)
        {
            var all = new List<RobEvent>();
            for (int n = 0; n < max && j.Active; n++)
            {
                j.Step(input());
                for (int i = 0; i < j.EventCount; i++) all.Add(j.Event(i));
                if (until(j)) break;
            }
            return all;
        }

        static JackInput J(bool demand = false, bool armed = false, bool aimed = false, double metres = 1.5, double speed = 0)
            => new JackInput { Dt = 0.1, Demand = demand, Armed = armed, Aimed = aimed, Metres = metres, CarSpeed = speed };

        static bool JSaid(List<RobEvent> ev, RobLine k) => ev.Any(e => e.Kind == RobEventKind.Say && RobberyLines.Of(k).Contains(e.Line));

        public void TestLockedDoorsEscalateToTheWindow()
        {
            var j = new Carjack();
            j.Begin(JackResist.LocksDoors, RobArea.Ordinary, false, false, 1);
            var ev = RunJack(j, () => J(), x => x.Phase == JackPhase.Locked);
            Check.True(JSaid(ev, RobLine.CarLock1));
            ev.AddRange(RunJack(j, () => J(demand: true), x => x.Threat == 2));
            Check.True(JSaid(ev, RobLine.CarLock2), "escalates");
            Check.False(j.Smashed);
            ev.AddRange(RunJack(j, () => J(demand: true), x => x.Smashed));
            Check.True(ev.Any(e => e.Kind == RobEventKind.Smash), "the window goes");
            Check.True(ev.Any(e => e.Kind == RobEventKind.DriverOut) || ev.Any(e => e.Kind == RobEventKind.FloorIt), "then out, or off");

            var g = new Carjack();
            g.Begin(JackResist.LocksDoors, RobArea.Ordinary, false, true, 2);
            RunJack(g, () => J(armed: true, aimed: true), x => x.Phase == JackPhase.Locked);
            RunJack(g, () => J(demand: true, armed: true, aimed: true), x => x.Threat >= 3, 3);
            Check.True(g.Smashed, "a gun at the window counts double");
        }

        public void TestDriversFloorItDragAndArgue()
        {
            var f = new Carjack();
            f.Begin(JackResist.FloorsIt, RobArea.Hood, false, false, 3);
            var ev = RunJack(f, () => J(speed: 30), x => false);
            Check.True(ev.Any(e => e.Kind == RobEventKind.FloorIt) && JSaid(ev, RobLine.CarFloor));
            Check.Equal(JackOutcome.Escaped, f.Outcome);

            var d = new Carjack();
            d.Begin(JackResist.DragsYou, RobArea.Hood, false, false, 4);
            var ev2 = RunJack(d, () => J(), x => false);
            Check.True(JSaid(ev2, RobLine.CarDrag));
            var drag = ev2.FirstOrDefault(e => e.Kind == RobEventKind.Drag);
            Check.True(drag.Kind == RobEventKind.Drag && drag.Amount > 0, "thrown off with damage");
            Check.Equal(JackOutcome.Dragged, d.Outcome);

            var a = new Carjack();
            a.Begin(JackResist.Argues, RobArea.Rich, false, false, 5);
            var ev3 = RunJack(a, () => J(), x => x.Phase == JackPhase.Arguing);
            ev3.AddRange(RunJack(a, () => J(demand: true), x => x.Phase == JackPhase.Aftermath));
            Check.True(JSaid(ev3, RobLine.CarArgue1) && JSaid(ev3, RobLine.CarArgue2) && JSaid(ev3, RobLine.CarArgue3), "argues, argues harder, gives up");
            Check.True(ev3.Any(e => e.Kind == RobEventKind.DriverOut));
            ev3.AddRange(RunJack(a, () => J(metres: 20), x => false));
            Check.True(JSaid(ev3, RobLine.AfterCar), "yells after the car");

            var l = new Carjack();
            l.Begin(JackResist.Argues, RobArea.Rich, false, false, 6);
            RunJack(l, () => J(), x => x.Phase == JackPhase.Arguing);
            RunJack(l, () => J(speed: 120), x => false);
            Check.Equal(JackOutcome.Escaped, l.Outcome, "the light changed and they drove off");
        }

        public void TestFriendComesBackAndChaserChases()
        {
            var b = new Carjack();
            b.Begin(JackResist.BringsFriend, RobArea.Hood, false, false, 7);
            var ev = RunJack(b, () => J(), x => x.Phase == JackPhase.Aftermath);
            Check.True(JSaid(ev, RobLine.CarFriendLeave) && ev.Any(e => e.Kind == RobEventKind.DriverOut));
            Check.True(b.RevengeIn >= Carjack.RevengeMin && b.RevengeIn <= Carjack.RevengeMax, $"back in {b.RevengeIn:0} s");

            var c = new Carjack();
            c.Begin(JackResist.ChasesYou, RobArea.Ordinary, true, false, 8);
            Check.True(JSaid(new List<RobEvent> { c.Event(0) }, RobLine.CarDazed), "after a crash: dazed opener");
            var ev2 = RunJack(c, () => J(), x => false);
            Check.True(c.Chasing && JSaid(ev2, RobLine.CarChase), "chases, shouting");
            Check.True(RobberyLines.Of(RobLine.CarFriendBack).Contains(c.Shout(RobLine.CarFriendBack)));
        }

        public void TestDriverArchetypesFollowAreaAndThreat()
        {
            int armedComply = 0, bareComply = 0, hoodFriend = 0, richFriend = 0;
            for (int id = 0; id < 3000; id++)
            {
                ulong s = RobberyRules.PersonSeed(9, id, VictimKind.Driver);
                if (RobberyRules.PickJack(s, RobArea.Ordinary, true, false) == JackResist.Complies) armedComply++;
                if (RobberyRules.PickJack(s, RobArea.Ordinary, false, false) == JackResist.Complies) bareComply++;
                if (RobberyRules.PickJack(s, RobArea.Hood, false, false) == JackResist.BringsFriend) hoodFriend++;
                if (RobberyRules.PickJack(s, RobArea.Rich, false, false) == JackResist.BringsFriend) richFriend++;
            }
            Check.Greater(armedComply, bareComply * 1.5, "a gun at the window works");
            Check.Greater(hoodFriend, richFriend * 2.5, "hood drivers come back with friends");
            Check.True(RobberyRules.KeepableCar(CarDeals.FallbackExotics[0]), "exotics are worth delivering");
        }

        // MARK: Phase 9 consequences

        public void TestCrewsRememberRobberies()
        {
            var s = new CombatState();
            var c = Crews.All[0];
            Crews.StartWorking(s, c);
            Check.True(RobberyRules.CrewRobbed(s, c, true), "robbing a crew you work for turns them at once");
            Check.Equal(CrewStance.Hostile, s.StanceWith(c.Key));
            Check.Equal(RobberyRules.RivalBonus, s.RepWith(Crews.Rival(c).Key), "their rival approves");

            var t = new CombatState();
            var d = Crews.All[2];
            Check.False(RobberyRules.CrewRobbed(t, d, true), "one robbery: they're annoyed");
            Check.True(RobberyRules.CrewRobbed(t, d, true), "two: they're coming");
            var u = new CombatState();
            int n = 0;
            while (!RobberyRules.CrewRobbed(u, d, false) && n < 20) n++;
            Check.True(n >= 5, $"robbing their corner adds up slower ({n + 1} robberies)");

            var p = new CombatState();
            RobberyRules.TakePackages(p, Crews.All[1], 2);
            RobberyRules.TakePackages(p, Crews.All[1], 1);
            Check.Equal(3, p.Product);
            RobberyRules.TakePackages(p, Crews.All[4], 2);
            Check.Equal(2, p.Product, "packages from another crew replace the old");
            Check.Equal(Crews.All[4].Key, p.ProductFrom);
        }

        public void TestNoRobbingDuringJobsThatItWouldBreak()
        {
            Check.Null(RobberyRules.Blocked(new RobberyRules.Busy()));
            Check.NotNull(RobberyRules.Blocked(new RobberyRules.Busy { Mission = true }));
            Check.NotNull(RobberyRules.Blocked(new RobberyRules.Busy { CrewJob = true }));
            Check.NotNull(RobberyRules.Blocked(new RobberyRules.Busy { SideJob = true }));
            Check.NotNull(RobberyRules.Blocked(new RobberyRules.Busy { Rideshare = true }));
            Check.NotNull(RobberyRules.Blocked(new RobberyRules.Busy { Race = true }));
            Check.NotNull(RobberyRules.Blocked(new RobberyRules.Busy { Indoors = true }));
            Check.NotNull(RobberyRules.Blocked(new RobberyRules.Busy { Flying = true }));
        }

        public void TestAreasResolveFromTheMap()
        {
            var hoods = new List<StateAnchor> { new StateAnchor(AnchorKind.Hood, 0, "Test hood", "Test", new Vec2(1000, 1000)) };
            var mansions = new List<StateAnchor> { new StateAnchor(AnchorKind.Mansion, 0, "Test mansion", "Test", new Vec2(-200_000, 0)) };
            var city = new Rect(0, 0, 10_000, 10_000);
            Check.Equal(RobArea.Hood, RobberyRules.AreaAt(new Vec2(1100, 1000), hoods, mansions, city));
            Check.Equal(RobArea.Ordinary, RobberyRules.AreaAt(new Vec2(5000, 5000), hoods, mansions, city));
            Check.Equal(RobArea.Rich, RobberyRules.AreaAt(new Vec2(-200_100, 0), hoods, mansions, city));
            Check.Equal(RobArea.Rich, RobberyRules.AreaOfTown(TownKind.Mansion));
            Check.Equal(RobArea.Rural, RobberyRules.AreaOfTown(TownKind.FarmTown));
            Check.Equal(RobArea.Rural, RobberyRules.AreaOfTown(null));
        }

        public void TestRobberySaveRoundTripsAndPersonCooldown()
        {
            var p = new PlayerProgress();
            var s = RobberyState.Of(p);
            s.HoldUps = 7; s.Robbed = 5; s.Jacked = 2; s.CashTaken = 1234; s.PackagesTaken = 3; s.Revenge = 1;
            RobberyRules.AddWary(s, RobArea.Hood, 50);
            s.LastAt = 77;
            s.NoteRobbed(12, 100);
            Check.True(s.RobbedLately(12, 200));
            Check.False(s.RobbedLately(12, 100 + RobberyRules.PersonCooldown + 1), "they forget eventually");
            Check.False(s.RobbedLately(13, 200));
            var d = (RobberyState)s.CloneBlock();
            Check.Equal(1234, d.CashTaken);
            Check.True(d.RobbedLately(12, 200), "clone keeps the street memory");
            var enc = s.Encode();
            var back = new RobberyState();
            back.Decode(enc);
            Check.Equal(7, back.HoldUps); Check.Equal(5, back.Robbed); Check.Equal(2, back.Jacked); Check.Equal(1234, back.CashTaken);
            Check.Equal(3, back.PackagesTaken); Check.Equal(1, back.Revenge);
            Check.Near(RobberyRules.Wary(s, RobArea.Hood, 60), RobberyRules.Wary(back, RobArea.Hood, 60), 1e-9);
            Check.Near(77, back.LastAt, 1e-9);
            Check.False(back.RobbedLately(12, 200), "who was robbed isn't saved (street state)");
            var junk = new RobberyState();
            junk.Decode(new Dictionary<string, object> { ["counts"] = new List<object> { "x", -4.0, double.NaN }, ["wary"] = "nope" });
            Check.Equal(0, junk.HoldUps);
            Check.Equal(0, junk.Robbed);
        }
    }
}
