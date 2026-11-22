using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>What a finished job did, for the results screen.</summary>
    public sealed class JobReport
    {
        public MissionDef Def;
        public MissionOutcome Outcome;
        public double Elapsed;
        public ProgressionRules.Update Update;
        public int CreditsBefore, CreditsAfter;
        /// <summary>Street Challenge: medal and the time to beat.</summary>
        public StreetChallenge.Outcome? Challenge;
        public double RivalTime;
        /// <summary>Round 5: a street race's result (beat the rival, bonus, series).</summary>
        public RaceSeries.Result? Race;
        public int RaceIndex = -1;
        /// <summary>Round 5: what a chapter-2 job unlocked, a delivery tip, ...</summary>
        public string Extra;
        /// <summary>Round 6: the job can be retried (it failed, not dropped) and a mid-job checkpoint exists.</summary>
        public bool CanRetry, HasCheckpoint;
        public bool Success => Outcome == MissionOutcome.Success;
    }

    /// <summary>
    /// Runs the job the player took: puts them at its start (story jobs) or starts it where they are (street
    /// work), adds the starting heat, advances NeonCore's MissionRunner every fixed step with the player's
    /// position and stars, raises pickup heat and mid-job alarms, and on the finish pays out through
    /// ProgressionRules (and the Street Challenge medal rules), saves, and reports for the results screen.
    /// </summary>
    public sealed class MissionDirector
    {
        public MissionDef Def { get; private set; }
        public MissionRunState Run { get; private set; }
        public bool Active => Def != null && Run != null && !Run.IsFinished;
        public JobReport LastReport { get; private set; }
        public event Action<JobReport> Finished;
        /// <summary>Short HUD lines (a pickup, an alarm).</summary>
        public event Action<string> Notice;
        public event Action<Cue> Sound;

        readonly GameSession session;
        readonly List<MissionEvent> events = new List<MissionEvent>(8);
        readonly List<ZoneID> active = new List<ZoneID>(8);
        int hitsAtStart, week, raceIndex = -1;
        double driftAtStart, rivalTime;
        City city;
        GhostRecorder recorder;

        /// <summary>Street Challenge: Nova's run for this week's route (shown as a ghost car), and the player's best
        /// ghost for the week if there is one.</summary>
        public Ghost RivalGhost { get; private set; }
        public Ghost BestGhost { get; private set; }
        /// <summary>The run being recorded right now (Street Challenge only).</summary>
        public Ghost Recording => recorder?.Ghost;
        /// <summary>The last finished challenge run replaced the saved ghost.</summary>
        public bool GhostSaved { get; private set; }

        public MissionDirector(GameSession session) { this.session = session; }

        // MARK: Round 6: difficulty, checkpoints and retries

        /// <summary>The job as it was offered (before the difficulty scaled its clock): what a retry starts again.</summary>
        public MissionDef RetryDef { get; private set; }
        /// <summary>The last checkpoint of the current (or just failed) job.</summary>
        public readonly JobCheckpoint Checkpoint = new JobCheckpoint();
        /// <summary>Checkpoints taken this run (the smoke test reads it).</summary>
        public int CheckpointsTaken { get; private set; }
        double sinceCheckpoint;

        /// <summary>Drops the retry offer (another job started, the player moved on).</summary>
        public void ForgetRetry() { RetryDef = null; Checkpoint.Clear(); }

        /// <summary>Continues a fresh run of the same job from `cp` (call right after Start).</summary>
        public void RestoreCheckpoint(JobCheckpoint cp)
        {
            if (!Active || cp == null || !cp.Valid) return;
            CheckpointRules.Restore(cp, Run);
            Checkpoint.Clear();
            CheckpointRules.Take(Checkpoint, Run, cp.Position, cp.Heading, cp.InVehicle);
            CheckpointsTaken = Math.Max(CheckpointsTaken, 1);
            sinceCheckpoint = 0;
            if (Run.ObjectiveIndex < Def.ObjectiveLines.Count) Notice?.Invoke("CHECKPOINT: " + Def.ObjectiveLines[Run.ObjectiveIndex]);
        }

        void TakeCheckpoint()
        {
            CheckpointRules.Take(Checkpoint, Run, city.PlayerPosition, city.Player.Heading, city.CurrentVehicle != null);
            CheckpointsTaken++;
            sinceCheckpoint = 0;
        }

        /// <summary>The street work on offer right now, from where the player stands.</summary>
        public List<MissionDef> Board(City c) => StreetWork.Board((ulong)Math.Max(1, session.Progress.JobBoardSeed), c.PlayerPosition, c.District);

        /// <summary>Round 5 street work from where the player stands: a food delivery, and a tow job once unlocked.</summary>
        public List<MissionDef> CityBoard(City c)
        {
            var list = new List<MissionDef>(2);
            ulong seed = (ulong)Math.Max(1, session.Progress.JobBoardSeed);
            if (c.District.Zones.ContainsKey(ZoneID.TowYard))
            {
                list.Add(CityWork.Delivery(seed, c.PlayerPosition, c.District));
                list.Add(CityWork.Tow(seed, c.PlayerPosition, c.District));
            }
            return list;
        }

        /// <summary>Why a job can't be taken now (null = it can).</summary>
        public string WhyNot(MissionDef def)
        {
            var p = session.Progress;
            if (Active) return "FINISH YOUR JOB FIRST";
            if (!ProgressionRules.IsUnlocked(def, p)) return $"NEEDS REP LEVEL {def.RequiredRepLevel}";
            if (ChapterTwo.IsChapterTwo(def.Id) && !ChapterTwo.IsUnlocked(def, p)) return ChapterTwo.LockReason(def, p);
            if (def.Id == MissionID.StreetRace && !RaceSeries.IsUnlocked(p)) return "FINISH \"HILL COURIER\" FIRST";
            if (def.Id == MissionID.TowJob && !p.Log.Has("towJobs")) return "FINISH \"LOOKOUT DROP\" FIRST";
            return null;
        }

        public bool CanStart(MissionDef def) => WhyNot(def) == null;

        /// <summary>Begins a job. `lendCar` puts the player in a car at a story job's start (their selected garage
        /// car); it returns the vehicle index it created, or -1.</summary>
        public int Start(MissionDef def, City c, Func<VehicleID, Vec2, double, int> lendCar)
        {
            city = c;
            // Round 6: remember the job for a retry and scale its clock for the difficulty.
            RetryDef = def;
            Checkpoint.Clear();
            CheckpointsTaken = 0;
            sinceCheckpoint = 0;
            def = DifficultyRules.Scaled(def, session.Ux.Difficulty);
            int lent = -1;
            if (def.StartsHere)
            {
                var p = c.Player;
                def = StreetWork.StartingAt(def, p.Position, p.Heading);
            }
            else
            {
                // Story jobs begin at their own spot: on foot, or in your own car.
                c.Respawn(def.Start);
                if (!def.StartsOnFoot) lent = lendCar(session.Progress.SelectedModel, def.Start.Position, def.Start.Heading);
            }
            if (def.StartingHeat > 0) c.Pursuit.RaiseAlarm(def.StartingHeat, def.Start.Position);
            Def = def;
            Run = new MissionRunState();
            hitsAtStart = c.Hits;
            driftAtStart = TotalDrift(c);
            rivalTime = 0;
            RivalGhost = BestGhost = null;
            recorder = null;
            GhostSaved = false;
            raceIndex = RaceSeries.IndexOf(def);
            if (raceIndex >= 0)
            {
                RivalGhost = RaceSeries.RivalGhost(raceIndex);
                rivalTime = RivalGhost.Duration;
            }
            if (def.Id == MissionID.StreetChallenge)
            {
                week = StreetChallenge.Week(DateTime.UtcNow);
                RivalGhost = StreetChallenge.Rival(def, c.District);
                rivalTime = RivalGhost.Duration;
                var state = StreetChallenge.State(week, session.Progress);
                BestGhost = state.Ghost;
                recorder = new GhostRecorder(c.CurrentVehicle?.Model ?? session.Progress.SelectedModel);
            }
            LastReport = null;
            if (CheckpointRules.IsLong(def)) TakeCheckpoint();
            CheckpointsTaken = 0;
            Notice?.Invoke(def.Title.ToUpperInvariant());
            return lent;
        }

        static double TotalDrift(City c)
        {
            double sum = 0;
            for (int i = 0; i < c.Vehicles.Count; i++) sum += c.Vehicles[i].State.DriftScore;
            return sum;
        }

        /// <summary>One fixed step, after City.Step.</summary>
        public void Step(double dt)
        {
            if (!Active || city == null) return;
            events.Clear();
            int stars = city.Pursuit.Heat.Stars;
            int objBefore = Run.ObjectiveIndex;
            recorder?.Record(Run.Elapsed, city.PlayerPosition, city.Player.Heading);
            MissionRunner.Advance(Run, Def, city.District, city.PlayerPosition, stars, dt, events);
            // Round 6: long jobs also save a checkpoint every so often while nobody's after the player.
            sinceCheckpoint += dt;
            if (sinceCheckpoint >= CheckpointRules.Every && stars == 0 && !Run.IsFinished && CheckpointRules.IsLong(Def)) TakeCheckpoint();
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case MissionEventKind.Collected:
                        if (Def.PickupHeat > 0) city.Pursuit.Add(HeatEvent.MissionEvent(Def.PickupHeat));
                        var obj = Def.Objectives[Math.Min(objBefore, Def.Objectives.Count - 1)];
                        Notice?.Invoke($"{Def.CollectLabel} {CountCollected(obj)}/{obj.Zones.Count}");
                        Sound?.Invoke(Cue.Pickup);
                        break;
                    case MissionEventKind.ObjectiveComplete:
                        Sound?.Invoke(Cue.Checkpoint);
                        // Round 6: a checkpoint for a retry (the runner has already moved on to the next objective; a retry
                        // starts with no heat, so taking it before this objective's alarm is fair).
                        if (CheckpointRules.IsLong(Def) && e.Index + 1 < Def.Objectives.Count) TakeCheckpoint();
                        if (Def.Alarm is MissionAlarm alarm && alarm.AfterObjective == e.Index)
                        {
                            city.Pursuit.RaiseAlarm(alarm.Heat, city.PlayerPosition);
                            Notice?.Invoke(alarm.Notice);
                            Sound?.Invoke(Cue.Spotted);
                        }
                        else if (e.Index + 1 < Def.Objectives.Count) Notice?.Invoke(Def.ObjectiveLines[e.Index + 1]);
                        break;
                    case MissionEventKind.Finished:
                        Complete();
                        return;
                }
            }
        }

        int CountCollected(Objective o)
        {
            int n = 0;
            for (int i = 0; i < o.Zones.Count; i++) if (Run.Collected.Contains(o.Zones[i])) n++;
            return n;
        }

        /// <summary>The run ended outside the runner (bust, knockout, wreck, quit).</summary>
        public void End(MissionOutcome outcome)
        {
            if (!Active) return;
            Run.Outcome = outcome;
            Complete();
        }

        void Complete()
        {
            var p = session.Progress;
            int before = p.Credits;
            int hits = Math.Max(0, city.Hits - hitsAtStart);
            double drift = Math.Max(0, TotalDrift(city) - driftAtStart);
            var result = MissionResult.From(Def, Run, hits, drift);
            var report = new JobReport { Def = Def, Outcome = result.Outcome, Elapsed = Run.Elapsed, CreditsBefore = before, RivalTime = rivalTime };
            report.CanRetry = RetryDef != null && CheckpointRules.CanRetry(result.Outcome);
            report.HasCheckpoint = report.CanRetry && Checkpoint.Valid && CheckpointsTaken > 0;
            if (!report.CanRetry) ForgetRetry();
            report.Update = ProgressionRules.Apply(result, Def, p, session.Now);
            if (Def.Id == MissionID.StreetChallenge)
            {
                if (result.Outcome == MissionOutcome.Success)
                {
                    report.Challenge = StreetChallenge.Record(Run.Elapsed, rivalTime, week, p, session.Now);
                    if (recorder != null)
                    {
                        recorder.Finish(Run.Elapsed, city.PlayerPosition, city.Player.Heading);
                        GhostSaved = StreetChallenge.KeepGhost(recorder.Ghost, Run.Elapsed, week, p);
                    }
                }
                else StreetChallenge.RecordAttempt(week, p);
                recorder = null;
            }
            // Round 5: races, deliveries, tows and chapter 2.
            if (result.Outcome == MissionOutcome.Success)
            {
                if (raceIndex >= 0)
                {
                    report.Race = RaceSeries.Record(raceIndex, Run.Elapsed, p, session.Now);
                    report.RaceIndex = raceIndex;
                }
                else if (Def.Id == MissionID.FoodDelivery)
                {
                    p.Log.Deliveries++;
                    // A quick, clean ride is a good tip.
                    int tip = Def.TimeLimit is double lim && Run.ClockElapsed < lim * 0.6 && hits == 0 ? 30 : hits <= 1 ? 15 : 0;
                    if (tip > 0) { p.Earn(tip, LedgerCategory.Bonuses, "Delivery tip", session.Now); report.Extra = $"Tip: +{tip}"; }
                }
                else if (Def.Id == MissionID.TowJob) p.Log.Tows++;
                else if (ChapterTwo.IsChapterTwo(Def.Id)) report.Extra = ChapterTwo.Reward(Def.Id, p, session.Now);
            }
            raceIndex = -1;
            if (result.Outcome != MissionOutcome.Quit) p.JobBoardSeed++;
            report.CreditsAfter = p.Credits;
            session.Save();
            LastReport = report;
            var def = Def;
            Def = null;
            Run = null;
            Sound?.Invoke(report.Success ? Cue.Success : Cue.Failure);
            if (report.Success) Haptics.Success(); else Haptics.Failure();
            Debug.Log($"[NG Job] {def.Title}: {report.Outcome} in {report.Elapsed:0.0}s, paid {report.CreditsAfter - report.CreditsBefore}");
            Finished?.Invoke(report);
        }

        /// <summary>Zones to mark now (allocation-free; the list is reused).</summary>
        public List<ZoneID> ActiveZones()
        {
            active.Clear();
            if (Active) MissionRunner.ActiveZones(Run, Def, active);
            return active;
        }

        /// <summary>Seconds into the job now (ghosts are posed at this time).</summary>
        public double ElapsedNow => Active ? Run.Elapsed : 0;

        public string ObjectiveLine => Active && Run.ObjectiveIndex < Def.ObjectiveLines.Count ? Def.ObjectiveLines[Run.ObjectiveIndex] : "";
        public double? TimeLeft => Active ? MissionRunner.TimeRemaining(Run, Def) : null;

        public bool WaitingForCalm => Active && MissionRunner.IsWaitingForCalm(Run, Def, city.District, city.PlayerPosition, city.Pursuit.Heat.Stars);

        /// <summary>The city was rebuilt or the player respawned outside a job.</summary>
        public void Attach(City c) => city = c;
    }
}
