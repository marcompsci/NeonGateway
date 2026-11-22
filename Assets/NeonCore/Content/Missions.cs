using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Port of Swift Content/Missions.swift. The C# docks map has Hillside added to the north (16 rows),
    /// so every Swift start row is +16 here (Cold Crate's (16, 29) is (16, 45)); columns are unchanged.
    /// Round 4: the jobs run in the Port Aurora region (`District.PortAurora`, which holds the docks map at the same
    /// world positions); Deep Freeze now delivers to Brisa Boulevard and Ghost Tide ends at the Sundial Pier.
    /// </summary>
    public static class Missions
    {
        static readonly District D = District.PortAuroraDocks;
        static SpawnPoint At(int col, int row, double heading) => new SpawnPoint(D.Center(new TileCoord(col, row)), heading);

        /// <summary>Job 1: a refrigerated crate from Pier 9 to a back door in Lantern Alley.</summary>
        public static readonly MissionDef ColdCrate = new MissionDef(
            MissionID.ColdCrate, "Cold Crate",
            "A sealed cooler crate is waiting on Pier 9. Get it to the back door in Lantern Alley before the ice melts. No questions asked.",
            MissionKind.TimedDelivery, 0, At(16, 45, Math.PI / 2),
            new[] { Objective.Reach(ZoneID.LanternAlleyDrop) }, 35, 200, 60,
            new[] { "Deliver the crate to Lantern Alley" });

        /// <summary>Job 2: start inside the Customs Yard with heat, shake the patrols, slip away from Pier 4.</summary>
        public static readonly MissionDef TideLineRun = new MissionDef(
            MissionID.TideLineRun, "Tide Line Run",
            "Customs flagged your plates mid-pickup. Get out of the yard, lose every patrol, then roll onto Pier 4 when nobody's watching. The boat won't wait for a tail.",
            MissionKind.Escape, 0, At(21, 41, Math.PI / 2),
            new[] { Objective.ReachCalm(ZoneID.Pier4) }, null, 260, 80,
            new[] { "Lose the heat, then reach Pier 4" }, startingHeat: 35);

        /// <summary>Job 3: three lanterns hide envelopes. Grab them all, then get home to the Safehouse.</summary>
        public static readonly MissionDef LanternSweep = new MissionDef(
            MissionID.LanternSweep, "Lantern Sweep",
            "Three paper lanterns around the district hide envelopes for the night-market crew. Grab all three in any order and bring them home to the Safehouse. Every grab turns heads.",
            MissionKind.PickupRun, 0, GameCoreSpawns.SafehouseRoad,
            new[] { Objective.Collect(ZoneID.ParkLantern, ZoneID.ContainerLantern, ZoneID.AlleyLantern), Objective.ReturnTo(ZoneID.Safehouse) },
            60, 320, 90, new[] { "Grab the three lanterns", "Bring the envelopes to the Safehouse" }, pickupHeat: 12);

        /// <summary>Rep 1, harder delivery: across the city (the docks to Brisa Boulevard) on a tight clock, already noticed.</summary>
        public static readonly MissionDef DeepFreeze = new MissionDef(
            MissionID.DeepFreeze, "Deep Freeze",
            "A dockhand saw you load the freezer case on Pier 4 and made a call. Get it across town to the kitchen door of the Satellite Diner on Brisa Boulevard before it thaws, with Harbor Patrol already looking. The expressway is quickest.",
            MissionKind.TimedDelivery, 1, At(5, 45, Math.PI / 2),
            new[] { Objective.Reach(ZoneID.SatelliteDiner) }, 62, 380, 120,
            new[] { "Deliver the case to the Satellite Diner" }, startingHeat: 12);

        /// <summary>Rep 2, harder escape: three stars at the top of Downtown, and the boat is out at the Sundial Pier.</summary>
        public static readonly MissionDef GhostTide = new MissionDef(
            MissionID.GhostTide, "Ghost Tide",
            "The meet on Harbor Avenue was a trap and every unit in Port Aurora heard about it. Lose them all, then slip out to the end of the Sundial Pier, where the boat is waiting under the wheel.",
            MissionKind.Escape, 2, At(8, 21, 0),
            new[] { Objective.ReachCalm(ZoneID.SundialPier) }, null, 460, 160,
            new[] { "Lose the heat, then reach the Sundial Pier" }, startingHeat: 55);

        /// <summary>Rep 3, harder pickup run: five lanterns, each one hotter, then home.</summary>
        public static readonly MissionDef LanternFestival = new MissionDef(
            MissionID.LanternFestival, "Lantern Festival",
            "Festival night: five lanterns, five envelopes, from the back alleys to the container rows. Every grab turns more heads than the last. Bring it all home to the Safehouse.",
            MissionKind.PickupRun, 3, At(14, 20, 0),
            new[] { Objective.Collect(ZoneID.ParkLantern, ZoneID.ContainerLantern, ZoneID.AlleyLantern, ZoneID.SignalLantern, ZoneID.TideLantern),
                    Objective.ReturnTo(ZoneID.Safehouse) },
            80, 520, 180, new[] { "Grab the five lanterns", "Bring the envelopes to the Safehouse" }, pickupHeat: 14);

        /// <summary>Rep 4, the double: a timed drop at Pier 9 that turns out to be a setup, then a getaway.</summary>
        public static readonly MissionDef DoubleCross = new MissionDef(
            MissionID.DoubleCross, "Double Cross",
            "A buyer on Pier 9 wants the case fast. Something about it feels wrong. If it goes bad, lose the heat and disappear into the night-market lane.",
            MissionKind.Double, 4, At(19, 22, -Math.PI / 2),
            new[] { Objective.Reach(ZoneID.Pier9), Objective.ReachCalm(ZoneID.MarketLane) }, 20, 650, 220,
            new[] { "Deliver the case to Pier 9", "Lose the heat, reach the night-market lane" },
            clockedObjectives: 1, alarm: new MissionAlarm(0, 55, "It's a setup! Get out of there"));

        /// <summary>On foot: a side hustle for the print shop. Paid per job, no car needed (but allowed).</summary>
        public static readonly MissionDef StreetFlyers = new MissionDef(
            MissionID.StreetFlyers, "Street Flyers",
            "The print shop on Signal Street pays cash to get its flyers into four storefronts before the lunch rush. It's a side hustle: small pay, no boss, no car needed. Run them out and come back for your money.",
            MissionKind.PickupRun, 0, At(13, 27, Math.PI / 2),
            new[] { Objective.Collect(ZoneID.FlyerHarbor, ZoneID.FlyerNeonRow, ZoneID.FlyerTideRoad, ZoneID.FlyerAlleys), Objective.ReturnTo(ZoneID.PrintShop) },
            90, 180, 50, new[] { "Drop flyers at four storefronts", "Collect your pay at the print shop" },
            startsOnFoot: true, collectLabel: "FLYERS");

        /// <summary>Jobs in map order: the starters, one harder job per reputation level, the side hustle.</summary>
        public static readonly IReadOnlyList<MissionDef> All = new[]
        {
            ColdCrate, TideLineRun, LanternSweep, DeepFreeze, GhostTide, LanternFestival, DoubleCross, StreetFlyers,
        };

        public static MissionDef With(MissionID id, DateTime? now = null)
        {
            if (id == MissionID.StreetChallenge) return StreetChallenge.Current(now ?? DateTime.UtcNow);
            foreach (var d in All) if (d.Id == id) return d;
            return ChapterTwo.With(id);
        }
    }
}
