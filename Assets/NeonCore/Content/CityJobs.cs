using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 5 story, chapter 2: "East Side Lights". Juno Calder runs the night window at the Satellite Diner on Brisa
    /// Boulevard and knows every back road from Lantern Heights to the beach. Seven jobs across the new neighbourhoods,
    /// one after another; finishing some opens other things (the race series, tow work) and the last pays a bonus.
    /// </summary>
    public static class ChapterTwo
    {
        public const string Contact = "Juno Calder";
        public const string ContactRole = "night window, Satellite Diner";
        public const string Title = "Chapter 2: East Side Lights";
        /// <summary>Chapter 2 opens at this rep level.</summary>
        public const int OpensAtLevel = 1;
        public const int FinaleBonus = 1_500;

        static readonly District D = District.PortAurora;
        static SpawnPoint At(int col, int row, double heading) => new SpawnPoint(D.Center(new TileCoord(col, row)), heading);
        const double E = 0, N = Math.PI / 2, W = Math.PI, S = -Math.PI / 2;

        public static readonly MissionDef DinerRun = new MissionDef(
            MissionID.DinerRun, "Diner Run",
            "Juno: \"Kitchen's slammed and the Ember Hill steps crew ordered for twelve. Take it up the hill while it's hot. Mind the lights on Ridge Road.\"",
            MissionKind.TimedDelivery, OpensAtLevel, At(87, 36, W),
            new[] { Objective.Reach(ZoneID.EmberSteps) }, 50, 380, 110,
            new[] { "Get the order up to the Ember Hill steps" });

        public static readonly MissionDef HillCourier = new MissionDef(
            MissionID.HillCourier, "Hill Courier",
            "Juno: \"Three envelopes, three addresses up in the hills: the park in Lantern Heights, Casa Paloma, the lofts on Cinder Street. Any order. Bring the receipts back to the diner.\"",
            MissionKind.PickupRun, OpensAtLevel, At(68, 25, W),
            new[] { Objective.Collect(ZoneID.HeightsPark, ZoneID.PalomaCourt, ZoneID.DoorCinder), Objective.ReturnTo(ZoneID.SatelliteDiner) },
            135, 520, 150, new[] { "Drop the three envelopes", "Bring the receipts to the Satellite Diner" }, pickupHeat: 8,
            collectLabel: "DROP");

        public static readonly MissionDef TerminalTail = new MissionDef(
            MissionID.TerminalTail, "Terminal Tail",
            "Juno: \"Customs at Ironside spotted the van. You've got a tail before you've left the gate. Shake them, then roll into the fish market like nothing happened. Alleys and garages are your friends.\"",
            MissionKind.Escape, OpensAtLevel, At(58, 52, E),
            new[] { Objective.ReachCalm(ZoneID.WharfMarket) }, null, 560, 170,
            new[] { "Lose the heat, then reach the Brightwater fish market" }, startingHeat: 35);

        public static readonly MissionDef LookoutDrop = new MissionDef(
            MissionID.LookoutDrop, "Lookout Drop",
            "Juno: \"A photographer's waiting at the Gull Point lookout for a lens that should've been there an hour ago. Up Tidewater Drive, fast and clean.\"",
            MissionKind.TimedDelivery, OpensAtLevel, At(72, 37, E),
            new[] { Objective.Reach(ZoneID.GullLookout) }, 45, 600, 170,
            new[] { "Get the lens to the Gull Point lookout" });

        public static readonly MissionDef BoardwalkLights = new MissionDef(
            MissionID.BoardwalkLights, "Boardwalk Lights",
            "Juno: \"The boardwalk vendors pay their light bill through me. Collect from the boardwalk, the end of Sundial Pier and the beach house, then bring it to the Driftwood Motel.\"",
            MissionKind.PickupRun, OpensAtLevel, At(98, 44, S),
            new[] { Objective.Collect(ZoneID.Boardwalk, ZoneID.SundialPier, ZoneID.DoorBeach), Objective.ReturnTo(ZoneID.DriftwoodMotel) },
            80, 660, 190, new[] { "Collect from the three vendors", "Bring it to the Driftwood Motel" }, pickupHeat: 10,
            collectLabel: "CASH");

        public static readonly MissionDef FuelStopSetup = new MissionDef(
            MissionID.FuelStopSetup, "Fuel Stop Setup",
            "Juno: \"Meet a buyer at Sunburst Fuel. If it smells wrong, it is wrong: lose them and hide in the Brisa park-and-shop garage until it cools.\"",
            MissionKind.Double, OpensAtLevel, At(82, 28, S),
            new[] { Objective.Reach(ZoneID.SunburstFuel), Objective.ReachCalm(ZoneID.GarageBrisa) }, 30, 780, 220,
            new[] { "Meet the buyer at Sunburst Fuel", "Lose the heat, hide in the Brisa garage" },
            clockedObjectives: 1, alarm: new MissionAlarm(0, 55, "It's a setup! Lose them, then get into the garage"));

        public static readonly MissionDef LastCall = new MissionDef(
            MissionID.LastCall, "Last Call",
            "Juno: \"Last one tonight, and it's the big one. A case is waiting at the top of Lantern Heights and it goes to my back door before close. Patrol's already curious. Do this and you're family.\"",
            MissionKind.TimedDelivery, OpensAtLevel, At(20, 9, E),
            new[] { Objective.Reach(ZoneID.SatelliteDiner) }, 75, 900, 260,
            new[] { "Get the case to the Satellite Diner's back door" }, startingHeat: 12);

        public static readonly IReadOnlyList<MissionDef> All = new[]
        {
            DinerRun, HillCourier, TerminalTail, LookoutDrop, BoardwalkLights, FuelStopSetup, LastCall,
        };

        public static MissionDef With(MissionID id)
        {
            foreach (var d in All) if (d.Id == id) return d;
            return null;
        }

        public static int IndexOf(MissionID id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].Id == id) return i;
            return -1;
        }

        public static bool IsChapterTwo(MissionID id) => IndexOf(id) >= 0;

        static readonly Dictionary<MissionID, string> raw = new Dictionary<MissionID, string>();

        static string Raw(MissionID id)
        {
            lock (raw)
            {
                if (!raw.TryGetValue(id, out var s)) raw[id] = s = id.RawValue();
                return s;
            }
        }

        public static bool Done(MissionID id, PlayerProgress p) => p.MissionBests.ContainsKey(Raw(id));

        /// <summary>Rep level 1 opens the chapter; each job after the first needs the one before it.</summary>
        public static bool IsUnlocked(MissionDef def, PlayerProgress p)
        {
            int i = IndexOf(def.Id);
            if (i < 0) return true;
            if (ProgressionRules.Level(p.ReputationXP) < OpensAtLevel) return false;
            return i == 0 || Done(All[i - 1].Id, p);
        }

        /// <summary>Why a chapter-2 job is locked, for the phone.</summary>
        public static string LockReason(MissionDef def, PlayerProgress p)
        {
            int i = IndexOf(def.Id);
            if (ProgressionRules.Level(p.ReputationXP) < OpensAtLevel) return $"NEEDS REP LEVEL {OpensAtLevel}";
            return i > 0 ? $"FINISH \"{All[i - 1].Title.ToUpperInvariant()}\" FIRST" : "LOCKED";
        }

        public static int Finished(PlayerProgress p)
        {
            int n = 0;
            for (int i = 0; i < All.Count; i++) if (Done(All[i].Id, p)) n++;
            return n;
        }

        /// <summary>The unlock a job gives the first time it's done, and what the phone says about it.</summary>
        public static (string tag, string text)? UnlockFor(MissionID id)
        {
            switch (id)
            {
                case MissionID.HillCourier: return ("raceSeries", "The street race series: three rivals wait on the phone's Jobs app");
                case MissionID.LookoutDrop: return ("towJobs", "Tow work: Hookline Towing will lend you a truck");
                case MissionID.LastCall: return ("chapterTwo", $"Chapter 2 complete: +{FinaleBonus:N0} from Juno");
                default: return null;
            }
        }

        /// <summary>After a chapter-2 success: unlocks and the finale bonus (once). Returns the line to show, or null.</summary>
        public static string Reward(MissionID id, PlayerProgress p, double now = 0)
        {
            if (!(UnlockFor(id) is (string tag, string text)) || p.Log.Has(tag)) return null;
            p.Log.Unlock(tag);
            if (tag == "chapterTwo") p.Earn(FinaleBonus, LedgerCategory.Bonuses, "Chapter 2 bonus from Juno", now);
            return text;
        }
    }

    /// <summary>Round 5 street work: food deliveries on a lent scooter, and tow jobs in a lent truck.</summary>
    public static class CityWork
    {
        public static readonly ZoneID[] Kitchens = { ZoneID.SatelliteDiner, ZoneID.WharfMarket, ZoneID.LuceroTaqueria, ZoneID.EmberNoodles };
        public static readonly ZoneID[] Doors =
        {
            ZoneID.DoorPaloma, ZoneID.DoorHeights, ZoneID.DoorCinder, ZoneID.DoorGull, ZoneID.DoorWharf, ZoneID.DoorEmber,
            ZoneID.DoorBrisa, ZoneID.DoorBeach,
        };
        public static readonly ZoneID[] Breakdowns = { ZoneID.BreakdownRidge, ZoneID.BreakdownAlba, ZoneID.BreakdownTide, ZoneID.BreakdownCrest };

        static readonly string[] Orders =
        {
            "Two plates of carnitas", "A family noodle box", "Fish tacos for four", "Breakfast-for-dinner specials", "A tray of dumplings",
            "Three milkshakes (no spills)", "A birthday cake order", "Late-night pho",
        };
        static readonly string[] Breakdowns_ =
        {
            "a hatchback with a dead battery", "a minivan with a flat it can't fix", "a coupe that boiled over", "a pickup out of fuel",
        };

        /// <summary>Scooter pace the clock assumes (points/s) and the slack on top.</summary>
        public const double ScooterSpeed = 175, TruckSpeed = 190, DeliverySlack = 40, TowSlack = 45;

        static Vec2 C(District d, ZoneID z) => d.Zones[z].Rect.Center;

        /// <summary>A food delivery from where the player stands: a nearby kitchen, then two doors.</summary>
        public static MissionDef Delivery(ulong seed, Vec2 from, District d)
        {
            var rng = new SplitMix64(unchecked(seed * 0x2545F4914F6CDD1DUL + 0x77));
            var kitchens = new List<ZoneID>();
            foreach (var k in Kitchens) if (d.Zones.ContainsKey(k)) kitchens.Add(k);
            kitchens.Sort((a, b) => (C(d, a) - from).Length.CompareTo((C(d, b) - from).Length));
            var kitchen = kitchens[(int)(rng.Next() % (ulong)Math.Min(2, kitchens.Count))];
            var doors = new List<ZoneID>();
            foreach (var z in Doors)
            {
                if (!d.Zones.ContainsKey(z)) continue;
                double dist = (C(d, z) - C(d, kitchen)).Length;
                if (dist > 500 && dist < 5200) doors.Add(z);
            }
            var a = doors[(int)(rng.Next() % (ulong)doors.Count)];
            doors.Remove(a);
            doors.Sort((x, y) => (C(d, x) - C(d, a)).Length.CompareTo((C(d, y) - C(d, a)).Length));
            var b = doors[(int)(rng.Next() % (ulong)Math.Min(3, doors.Count))];
            string order = Orders[(int)(rng.Next() % (ulong)Orders.Length)];
            double toKitchen = StreetWork.RoadDistance(d, from, C(d, kitchen));
            double run = StreetWork.RoadDistance(d, C(d, kitchen), C(d, a)) + StreetWork.RoadDistance(d, C(d, a), C(d, b));
            int pay = (int)((80 + run * 0.05 + toKitchen * 0.012) / 10) * 10;
            string kn = d.Zones[kitchen].Name, an = d.Zones[a].Name, bn = d.Zones[b].Name;
            double limit = Math.Round((toKitchen + run) / ScooterSpeed + DeliverySlack, MidpointRounding.AwayFromZero);
            return new MissionDef(MissionID.FoodDelivery, $"Delivery: {kn}",
                $"{order} from {kn}, for {an} and {bn}. The scooter's outside. Hot food, happy tips.",
                MissionKind.Delivery, 0, new SpawnPoint(from, Math.PI / 2),
                new[] { Objective.Reach(kitchen), Objective.Collect(a, b) }, limit, pay, Math.Max(15, pay / 12),
                new[] { $"Pick up the order at {kn}", $"Deliver to {an} and {bn}" },
                collectLabel: "FOOD", startsHere: true, vehicle: VehicleID.Scooter);
        }

        /// <summary>A tow job from where the player stands: a broken-down car nearby, to the Ironside tow yard.</summary>
        public static MissionDef Tow(ulong seed, Vec2 from, District d)
        {
            var rng = new SplitMix64(unchecked(seed * 0x9E3779B97F4A7C15UL + 0x70));
            var spots = new List<ZoneID>();
            foreach (var z in Breakdowns) if (d.Zones.ContainsKey(z)) spots.Add(z);
            spots.Sort((a, b) => (C(d, a) - from).Length.CompareTo((C(d, b) - from).Length));
            var spot = spots[(int)(rng.Next() % (ulong)Math.Min(2, spots.Count))];
            int which = Array.IndexOf(Breakdowns, spot);
            string what = Breakdowns_[Math.Max(0, which) % Breakdowns_.Length];
            double there = StreetWork.RoadDistance(d, from, C(d, spot));
            double haul = StreetWork.RoadDistance(d, C(d, spot), C(d, ZoneID.TowYard));
            int pay = (int)((140 + haul * 0.06 + there * 0.01) / 10) * 10;
            string sn = d.Zones[spot].Name;
            double limit = Math.Round((there + haul) / TruckSpeed + TowSlack, MidpointRounding.AwayFromZero);
            return new MissionDef(MissionID.TowJob, $"Tow: {sn}",
                $"Hookline Towing: {what} on the {sn}. Back up to it to hook it, then haul it to the Ironside tow yard.",
                MissionKind.Tow, 0, new SpawnPoint(from, Math.PI / 2),
                new[] { Objective.Reach(spot), Objective.Reach(ZoneID.TowYard) }, limit, pay, Math.Max(20, pay / 10),
                new[] { $"Hook the car on the {sn}", "Tow it to the Ironside tow yard" },
                collectLabel: "TOW", startsHere: true, vehicle: VehicleID.TowTruck);
        }
    }

    /// <summary>A rival in the street race series.</summary>
    public readonly struct Rival
    {
        public readonly string Name, Blurb;
        /// <summary>Their time as a share of the reference line (under 1 = quicker).</summary>
        public readonly double Pace;
        public Rival(string name, string blurb, double pace) { Name = name; Blurb = blurb; Pace = pace; }
    }

    /// <summary>Round 5: the Port Aurora street race series. Three races across the neighbourhoods, each against its own
    /// rival (a see-through ghost car). Beat all three to win the series.</summary>
    public static class RaceSeries
    {
        public const string Unlock = "raceSeries";
        public static readonly string[] Ids = { "heights", "boulevard", "harborline" };
        public static readonly Rival[] Rivals =
        {
            // Paces are against the reference line (a clean, flat-out autopilot run with no traffic): each rival is a
            // little quicker than the last.
            new Rival("Wren Calloway", "Grew up on the Lantern Heights switchbacks. Knows every crest.", 1.18),
            new Rival("Dash Okoro", "Runs the tyre shop on Brisa Boulevard and never pays for his own rubber.", 1.1),
            new Rival("Mina Torrez", "Night courier. Times every light on the Harborline to the second.", 1.04),
        };
        public static readonly int[] WinBonus = { 250, 400, 600 };
        public const int SeriesBonus = 1_000;

        static readonly District D = District.PortAurora;
        static SpawnPoint At(int col, int row, double heading) => new SpawnPoint(D.Center(new TileCoord(col, row)), heading);

        static MissionDef Race(int i, string title, SpawnPoint start, ZoneID[] cps, int reward, int xp)
        {
            var objectives = new Objective[cps.Length];
            var lines = new string[cps.Length];
            for (int k = 0; k < cps.Length; k++)
            {
                objectives[k] = Objective.Reach(cps[k]);
                lines[k] = k == cps.Length - 1 ? $"Finish: {D.Zones[cps[k]].Name}" : $"Checkpoint {k + 1}/{cps.Length - 1}: {D.Zones[cps[k]].Name}";
            }
            return new MissionDef(MissionID.StreetRace, title,
                $"{Rivals[i].Name}: {Rivals[i].Blurb} Checkpoints in order, first to the line wins.",
                MissionKind.Race, 1, start, objectives, 999, reward, xp, lines, collectLabel: "RACE");
        }

        static readonly MissionDef[] defs =
        {
            Race(0, "Race: Heights Sprint", At(6, 2, 0), new[] { ZoneID.Cp1, ZoneID.Cp2, ZoneID.Cp3, ZoneID.Cp4 }, 300, 90),
            Race(1, "Race: Boulevard Run", At(40, 37, 0), new[] { ZoneID.Cp5, ZoneID.Cp6, ZoneID.Cp7, ZoneID.Cp8 }, 400, 110),
            Race(2, "Race: Harborline Dash", At(30, 45, 0), new[] { ZoneID.Cp9, ZoneID.Cp10, ZoneID.Cp11, ZoneID.Cp12 }, 500, 130),
        };

        static readonly Ghost[] ghosts = new Ghost[3];
        static readonly MissionDef[] timed = new MissionDef[3];

        /// <summary>The rival's run (the reference autopilot line at their pace), cached.</summary>
        public static Ghost RivalGhost(int i)
        {
            lock (ghosts)
            {
                if (ghosts[i] != null) return ghosts[i];
                var line = StreetChallenge.Rival(defs[i], D);
                var g = new Ghost { Vehicle = VehicleID.Kestrel };
                foreach (var f in line.Frames) g.Frames.Add(new GhostFrame(f.T * Rivals[i].Pace, f.X, f.Y, f.Heading));
                ghosts[i] = g;
                return g;
            }
        }

        public static double RivalTime(int i) => RivalGhost(i).Duration;

        public static int Count => defs.Length;

        /// <summary>Race `i`, with a clock long enough to finish (beating the rival is the goal, not the clock).</summary>
        public static MissionDef Def(int i)
        {
            lock (timed)
            {
                if (timed[i] != null) return timed[i];
                var d = defs[i];
                double limit = Math.Ceiling(RivalTime(i) * 1.6 + 10);
                timed[i] = new MissionDef(d.Id, d.Title, d.Brief, d.Kind, d.RequiredRepLevel, d.Start, d.Objectives, limit, d.BaseReward,
                    d.BaseRepXP, d.ObjectiveLines, collectLabel: d.CollectLabel);
                return timed[i];
            }
        }

        /// <summary>Which race a def is (by title), or -1.</summary>
        public static int IndexOf(MissionDef def)
        {
            if (def == null || def.Id != MissionID.StreetRace) return -1;
            for (int i = 0; i < defs.Length; i++) if (defs[i].Title == def.Title) return i;
            return -1;
        }

        public static bool IsUnlocked(PlayerProgress p) => p.Log.Has(Unlock);

        public struct Result
        {
            public bool Won, NewBest, FirstWin, Series;
            public int Bonus;
            public double RivalTime;
        }

        /// <summary>Files a finished race: best time, a win (first one pays its bonus), and the series when all three are won.</summary>
        public static Result Record(int i, double time, PlayerProgress p, double now = 0)
        {
            var log = p.Log;
            var r = new Result { RivalTime = RivalTime(i) };
            string id = Ids[i];
            if (!log.RaceBest.TryGetValue(id, out double best) || time < best) { log.RaceBest[id] = time; r.NewBest = true; }
            r.Won = time <= r.RivalTime;
            if (r.Won && !log.RaceWins.Contains(id))
            {
                log.RaceWins.Add(id);
                r.FirstWin = true;
                r.Bonus = WinBonus[i];
                if (log.RaceWins.Count == Ids.Length) { r.Series = true; r.Bonus += SeriesBonus; }
                p.Earn(r.Bonus, LedgerCategory.Prizes, r.Series ? "Street race series champion" : $"Beat {Rivals[i].Name}", now);
            }
            return r;
        }

        public static bool Champion(PlayerProgress p) => p.Log.RaceWins.Count >= Ids.Length;
    }
}
