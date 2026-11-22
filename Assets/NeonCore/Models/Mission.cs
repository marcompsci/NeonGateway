using System;
using System.Collections.Generic;

namespace NeonCore
{
    // Port of Swift Models/Mission.swift (MissionID, MissionKind, Objective, MissionDef, MissionOutcome,
    // MissionRunState). `SpawnPoint` and `MissionAlarm` live in Support/Spawns.cs.
    // Unity additions: `TaxiFare` and `Courier` street work (Content/StreetWork.cs) and `MissionDef.StartsHere`.

    public enum MissionID
    {
        ColdCrate, TideLineRun, LanternSweep, DeepFreeze, GhostTide, LanternFestival, DoubleCross, StreetFlyers,
        /// <summary>The weekly time trial (not on the job ladder; its route changes every week).</summary>
        StreetChallenge,
        /// <summary>Unity: a taxi fare from the phone's job board (pick up, then drop off).</summary>
        TaxiFare,
        /// <summary>Unity: a short courier run from the phone's job board.</summary>
        Courier,
        // Round 5: story chapter 2 (Juno Calder's jobs across the new city).
        DinerRun, HillCourier, TerminalTail, LookoutDrop, BoardwalkLights, FuelStopSetup, LastCall,
        // Round 5 street work.
        /// <summary>Food delivery on a lent scooter: pick up at a kitchen, drop at the doors.</summary>
        FoodDelivery,
        /// <summary>Tow job: hook a broken-down car and haul it to the Ironside tow yard.</summary>
        TowJob,
        /// <summary>One race of the Port Aurora street race series (checkpoints across the neighbourhoods).</summary>
        StreetRace,
    }

    public static class MissionIDExtensions
    {
        public static readonly MissionID[] AllCases = (MissionID[])Enum.GetValues(typeof(MissionID));

        /// <summary>Jobs on the map (the story ladder: everything but the challenge and street work).</summary>
        public static readonly MissionID[] Jobs =
        {
            MissionID.ColdCrate, MissionID.TideLineRun, MissionID.LanternSweep, MissionID.DeepFreeze,
            MissionID.GhostTide, MissionID.LanternFestival, MissionID.DoubleCross, MissionID.StreetFlyers,
        };

        /// <summary>The Swift raw value ("coldCrate"), used as the save key so imported bests match.</summary>
        public static string RawValue(this MissionID id)
        {
            var s = id.ToString();
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        public static MissionID? FromRaw(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            foreach (var id in AllCases) if (id.RawValue() == raw) return id;
            return null;
        }
    }

    public enum MissionKind
    {
        TimedDelivery, Escape, PickupRun,
        /// <summary>A timed delivery that turns into an escape when the drop goes wrong.</summary>
        Double,
        /// <summary>Unity: pick a passenger up, then drop them off on the clock.</summary>
        Taxi,
        /// <summary>Round 5: food delivery (a kitchen, then the doors).</summary>
        Delivery,
        /// <summary>Round 5: tow a broken-down car to the yard.</summary>
        Tow,
        /// <summary>Round 5: checkpoints in order, against a rival.</summary>
        Race,
    }

    public static class MissionKindExtensions
    {
        public static string Label(this MissionKind k)
        {
            switch (k)
            {
                case MissionKind.TimedDelivery: return "Timed delivery";
                case MissionKind.Escape: return "Escape";
                case MissionKind.PickupRun: return "Pickup run";
                case MissionKind.Double: return "Delivery + escape";
                case MissionKind.Delivery: return "Food delivery";
                case MissionKind.Tow: return "Tow job";
                case MissionKind.Race: return "Street race";
                default: return "Taxi fare";
            }
        }

        /// <summary>Jobs that finish with a getaway count toward the escape streak.</summary>
        public static bool EndsInEscape(this MissionKind k) => k == MissionKind.Escape || k == MissionKind.Double;
    }

    public enum ObjectiveKind
    {
        /// <summary>Drive into a zone.</summary>
        Reach,
        /// <summary>Drive through every listed zone, in any order.</summary>
        Collect,
        /// <summary>Bring the car back to a zone (the Safehouse).</summary>
        ReturnTo,
        /// <summary>Drive into a zone with no heat (0 stars).</summary>
        ReachCalm,
    }

    public readonly struct Objective : IEquatable<Objective>
    {
        public readonly ObjectiveKind Kind;
        public readonly IReadOnlyList<ZoneID> Zones;

        Objective(ObjectiveKind kind, IReadOnlyList<ZoneID> zones) { Kind = kind; Zones = zones; }

        public static Objective Reach(ZoneID z) => new Objective(ObjectiveKind.Reach, new[] { z });
        public static Objective Collect(params ZoneID[] zs) => new Objective(ObjectiveKind.Collect, zs);
        public static Objective ReturnTo(ZoneID z) => new Objective(ObjectiveKind.ReturnTo, new[] { z });
        public static Objective ReachCalm(ZoneID z) => new Objective(ObjectiveKind.ReachCalm, new[] { z });

        public bool Equals(Objective o)
        {
            if (Kind != o.Kind || Zones.Count != o.Zones.Count) return false;
            for (int i = 0; i < Zones.Count; i++) if (Zones[i] != o.Zones[i]) return false;
            return true;
        }
        public override bool Equals(object obj) => obj is Objective o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, Zones.Count);
    }

    public sealed class MissionDef
    {
        public readonly MissionID Id;
        public readonly string Title;
        public readonly string Brief;
        public readonly MissionKind Kind;
        public readonly int RequiredRepLevel;
        public readonly SpawnPoint Start;
        public readonly IReadOnlyList<Objective> Objectives;
        /// <summary>Seconds; null = no clock.</summary>
        public readonly double? TimeLimit;
        public readonly int BaseReward;
        public readonly int BaseRepXP;
        /// <summary>Objective text shown in the HUD, one per objective.</summary>
        public readonly IReadOnlyList<string> ObjectiveLines;
        /// <summary>Heat points the job starts with (escape jobs start hot).</summary>
        public readonly double StartingHeat;
        /// <summary>Heat added each time a pickup is grabbed.</summary>
        public readonly double PickupHeat;
        /// <summary>How many objectives the clock covers, from the first; null = the whole job.</summary>
        public readonly int? ClockedObjectives;
        public readonly MissionAlarm? Alarm;
        public readonly bool StartsOnFoot;
        /// <summary>Word painted on this job's collect spots ("LANTERN", "FLYERS").</summary>
        public readonly string CollectLabel;
        /// <summary>Unity: begins wherever the player is (street work), instead of at `Start`.</summary>
        public readonly bool StartsHere;
        /// <summary>Round 5: the job lends this vehicle (a delivery scooter, a tow truck) instead of the player's car.</summary>
        public readonly VehicleID? Vehicle;

        public MissionDef(MissionID id, string title, string brief, MissionKind kind, int requiredRepLevel,
                          SpawnPoint start, IReadOnlyList<Objective> objectives, double? timeLimit, int baseReward,
                          int baseRepXP, IReadOnlyList<string> objectiveLines, double startingHeat = 0,
                          double pickupHeat = 0, int? clockedObjectives = null, MissionAlarm? alarm = null,
                          bool startsOnFoot = false, string collectLabel = "LANTERN", bool startsHere = false,
                          VehicleID? vehicle = null)
        {
            if (objectives.Count != objectiveLines.Count) throw new ArgumentException("one HUD line per objective");
            if (clockedObjectives is int c && (c < 1 || c > objectives.Count)) throw new ArgumentException("clock covers 1...count");
            if (alarm is MissionAlarm a && a.AfterObjective >= objectives.Count) throw new ArgumentException("alarm after a real objective");
            Id = id; Title = title; Brief = brief; Kind = kind; RequiredRepLevel = requiredRepLevel; Start = start;
            Objectives = objectives; TimeLimit = timeLimit; BaseReward = baseReward; BaseRepXP = baseRepXP;
            ObjectiveLines = objectiveLines; StartingHeat = startingHeat; PickupHeat = pickupHeat;
            ClockedObjectives = clockedObjectives; Alarm = alarm; StartsOnFoot = startsOnFoot;
            CollectLabel = collectLabel; StartsHere = startsHere; Vehicle = vehicle;
        }

        /// <summary>True while the clock is still running for this objective index.</summary>
        public bool IsClocked(int objectiveIndex)
        {
            if (TimeLimit == null) return false;
            return objectiveIndex < (ClockedObjectives ?? Objectives.Count);
        }
    }

    public enum MissionOutcome
    {
        Success, TimeUp, Busted, Wrecked, Quit,
        /// <summary>Health ran out on foot. Cartoon rules: knocked out, not killed.</summary>
        KnockedOut,
    }

    /// <summary>Per-run state, advanced by `MissionRunner` (a Swift struct holding a set → class with Clone).</summary>
    public sealed class MissionRunState
    {
        public double Elapsed;
        /// <summary>Seconds the job clock has run. Equals `Elapsed` unless the clock stopped part-way.</summary>
        public double ClockElapsed;
        public int ObjectiveIndex;
        public HashSet<ZoneID> Collected = new HashSet<ZoneID>();
        public int Collisions;
        public MissionOutcome? Outcome;

        public bool IsFinished => Outcome != null;

        public MissionRunState Clone() => new MissionRunState
        {
            Elapsed = Elapsed, ClockElapsed = ClockElapsed, ObjectiveIndex = ObjectiveIndex,
            Collected = new HashSet<ZoneID>(Collected), Collisions = Collisions, Outcome = Outcome,
        };

        public bool SameAs(MissionRunState o) =>
            Elapsed == o.Elapsed && ClockElapsed == o.ClockElapsed && ObjectiveIndex == o.ObjectiveIndex &&
            Collected.SetEquals(o.Collected) && Collisions == o.Collisions && Outcome == o.Outcome;
    }
}
