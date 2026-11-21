using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum MissionEventKind { ObjectiveComplete, Collected, Finished }

    public readonly struct MissionEvent : IEquatable<MissionEvent>
    {
        public readonly MissionEventKind Kind;
        public readonly int Index;
        public readonly ZoneID Zone;
        public readonly MissionOutcome Outcome;

        MissionEvent(MissionEventKind kind, int index = 0, ZoneID zone = default, MissionOutcome outcome = default)
        {
            Kind = kind; Index = index; Zone = zone; Outcome = outcome;
        }

        public static MissionEvent ObjectiveComplete(int index) => new MissionEvent(MissionEventKind.ObjectiveComplete, index: index);
        public static MissionEvent Collected(ZoneID z) => new MissionEvent(MissionEventKind.Collected, zone: z);
        public static MissionEvent Finished(MissionOutcome o) => new MissionEvent(MissionEventKind.Finished, outcome: o);

        public bool Equals(MissionEvent o) => Kind == o.Kind && Index == o.Index && Zone == o.Zone && Outcome == o.Outcome;
        public override bool Equals(object obj) => obj is MissionEvent o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, Index, Zone, Outcome);
        public override string ToString() => Kind == MissionEventKind.Finished ? $"Finished({Outcome})"
            : Kind == MissionEventKind.Collected ? $"Collected({Zone})" : $"ObjectiveComplete({Index})";
    }

    /// <summary>Port of Swift `MissionRunner`: advances a mission one step. Pure: the input state is not changed.</summary>
    public static class MissionRunner
    {
        public static (MissionRunState state, List<MissionEvent> events) Step(MissionRunState state, MissionDef def,
            District district, Vec2 carPosition, int heatStars = 0, double dt = VehicleDynamics.FixedStep)
        {
            var events = new List<MissionEvent>();
            if (state.IsFinished) return (state, events);
            var s = state.Clone();
            Advance(s, def, district, carPosition, heatStars, dt, events);
            return (s, events);
        }

        /// <summary>`Step` in place, for the game's fixed-step loop: changes `s` and appends to `events` (no
        /// allocations once the collections have grown).</summary>
        public static void Advance(MissionRunState s, MissionDef def, District district, Vec2 carPosition, int heatStars,
                                   double dt, List<MissionEvent> events)
        {
            if (s.IsFinished) return;
            bool clocked = def.IsClocked(s.ObjectiveIndex);
            s.Elapsed += dt;
            if (clocked) s.ClockElapsed += dt;

            if (s.ObjectiveIndex < def.Objectives.Count)
            {
                var objective = def.Objectives[s.ObjectiveIndex];
                bool done = false;
                switch (objective.Kind)
                {
                    case ObjectiveKind.Reach:
                    case ObjectiveKind.ReturnTo:
                        done = In(district, objective.Zones[0], carPosition);
                        break;
                    case ObjectiveKind.ReachCalm:
                        done = heatStars == 0 && In(district, objective.Zones[0], carPosition);
                        break;
                    case ObjectiveKind.Collect:
                        for (int k = 0; k < objective.Zones.Count; k++)
                        {
                            var id = objective.Zones[k];
                            if (s.Collected.Contains(id)) continue;
                            if (In(district, id, carPosition))
                            {
                                s.Collected.Add(id);
                                events.Add(MissionEvent.Collected(id));
                            }
                        }
                        done = true;
                        for (int k = 0; k < objective.Zones.Count; k++) if (!s.Collected.Contains(objective.Zones[k])) { done = false; break; }
                        break;
                }
                if (done)
                {
                    events.Add(MissionEvent.ObjectiveComplete(s.ObjectiveIndex));
                    s.ObjectiveIndex += 1;
                }
            }

            if (s.ObjectiveIndex >= def.Objectives.Count)
            {
                s.Outcome = MissionOutcome.Success;
                events.Add(MissionEvent.Finished(MissionOutcome.Success));
            }
            else if (clocked && def.TimeLimit is double limit && s.ClockElapsed >= limit && def.IsClocked(s.ObjectiveIndex))
            {
                // Time up only if the objective that was on the clock didn't finish this step.
                s.Elapsed -= s.ClockElapsed - limit;
                s.ClockElapsed = limit;
                s.Outcome = MissionOutcome.TimeUp;
                events.Add(MissionEvent.Finished(MissionOutcome.TimeUp));
            }
        }

        static bool In(District d, ZoneID id, Vec2 p) => d.Zones.TryGetValue(id, out var z) && z.Rect.Contains(p);

        /// <summary>Ends a run early (pause → quit, bust, wreck). Does nothing if already finished.</summary>
        public static MissionRunState End(MissionRunState state, MissionOutcome outcome)
        {
            if (state.IsFinished) return state;
            var s = state.Clone();
            s.Outcome = outcome;
            return s;
        }

        /// <summary>Seconds left, or null for untimed jobs and once the clocked part is done.</summary>
        public static double? TimeRemaining(MissionRunState state, MissionDef def)
        {
            if (!(def.IsClocked(state.ObjectiveIndex) || state.Outcome == MissionOutcome.TimeUp)) return null;
            return def.TimeLimit is double l ? Math.Max(0, l - state.ClockElapsed) : (double?)null;
        }

        /// <summary>True when the player is in the target zone of a calm-only objective but still has heat.</summary>
        public static bool IsWaitingForCalm(MissionRunState state, MissionDef def, District district, Vec2 carPosition, int heatStars)
        {
            if (heatStars <= 0 || state.ObjectiveIndex >= def.Objectives.Count) return false;
            var o = def.Objectives[state.ObjectiveIndex];
            return o.Kind == ObjectiveKind.ReachCalm && In(district, o.Zones[0], carPosition);
        }

        /// <summary>Zones the HUD should point at now: the current objective's unfinished zones.</summary>
        public static List<ZoneID> ActiveZones(MissionRunState state, MissionDef def)
        {
            var list = new List<ZoneID>();
            ActiveZones(state, def, list);
            return list;
        }

        /// <summary>Allocation-free version for per-frame use.</summary>
        public static void ActiveZones(MissionRunState state, MissionDef def, List<ZoneID> into)
        {
            into.Clear();
            if (state.ObjectiveIndex >= def.Objectives.Count) return;
            var zones = def.Objectives[state.ObjectiveIndex].Zones;
            for (int i = 0; i < zones.Count; i++)
                if (!state.Collected.Contains(zones[i])) into.Add(zones[i]);
        }
    }
}
