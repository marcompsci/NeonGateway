using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 11 (phase 12): sight lines in the world. A clear line between two world points past the city's buildings,
    /// containers and walls (NeonCore <see cref="SightLine"/> on the sim tiles and <see cref="ClimbMap.Current"/>).
    /// Used for stares (nobody feels one through a wall), outfit comments and greetings, and speech bubbles (nobody's
    /// line floats over a roof). Static, no allocation; true when there's no city (previews).
    /// </summary>
    public static class Sight11
    {
        public static bool Clear(Vector3 a, Vector3 b)
        {
            var g = Bootstrap.Instance;
            var city = g != null ? g.City : null;
            if (city == null) return true;
            return SightLine.Clear(Units.ToSim(a), a.y, Units.ToSim(b), b.y, city.District, ClimbMap.Current);
        }
    }

    /// <summary>
    /// Round 11 street life on the Unity side (phases 11 and 14): applies Settings › People to the street, gives the
    /// other racers their engines (NeonCore <see cref="RacerVoices11"/> on its own synth source: three budgeted voices
    /// with distance, pan and Doppler, the model's round-9 engine voice) and brings the night meet's crowd to life
    /// (<see cref="MeetCrowd11"/>: idle filming and selfies, reactions to revs, the countdown, GO and the finish).
    /// Called from BootstrapNpc10 (InitNpc10 / ResetNpc10 / LateNpc10). No allocation per frame.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public RacerVoices11 RacerVoices { get; private set; }
        AudioSource racerSource;
        Vector3 racerLastCam, racerCamVel;
        bool racerHaveCam;
        // Meet cars' idle blips (by car index; small fixed arrays).
        const int MeetCarSlots = 8;
        readonly float[] meetBlipT = new float[MeetCarSlots], meetBlipLeft = new float[MeetCarSlots];
        // The meet's crowd.
        const int CrowdSlots = 16;
        readonly float[] crowdIdle = new float[CrowdSlots], crowdDelay = new float[CrowdSlots];
        readonly MeetReaction[] crowdPending = new MeetReaction[CrowdSlots];
        readonly bool[] crowdHas = new bool[CrowdSlots];
        NpcRng crowdRng = NpcRng.Of(11, 1414);
        RacePhase crowdLastPhase = RacePhase.Aborted;
        bool crowdRaceSeen;
        float crowdRevCool, playerRevT;
        int crowdSeed = -1;
        // For the smoke test and the notes.
        public int MeetReactions { get; private set; }
        public int MeetRevs { get; private set; }
        public int MeetGoes { get; private set; }
        public int MeetFilming { get; private set; }
        public int MeetLines { get; private set; }
        public LifeAct LastMeetAct { get; private set; }
        /// <summary>Test hook: a meet moment to play next frame (Idle = none).</summary>
        public MeetMoment ScriptMeetMoment = MeetMoment.Idle;

        void InitLife11()
        {
            // The street's shared memory of robbery lines (one victim's comeback isn't the next victim's).
            LineDeck.Street = new RobLineMemory();
            PeopleSettings11.Apply(this);
            if (racerSource != null || Audio == null) return;
            RacerVoices = new RacerVoices11(Audio.SampleRate);
            var go = new GameObject("RacerVoices11");
            go.transform.SetParent(transform, false);
            racerSource = go.AddComponent<AudioSource>();
            int rate = Audio.SampleRate;
            racerSource.clip = AudioClip.Create("racers11.silence", rate, 1, rate, false);
            racerSource.loop = true;
            racerSource.spatialBlend = 0f;
            racerSource.playOnAwake = false;
            var voices = RacerVoices;
            go.AddComponent<SynthSource>().Render = voices.Render;
            if (Application.isPlaying) racerSource.Play();
            // The street's own positional engines leave racer cars to these voices (no double engine).
            SpatialAudio.SkipEngine = IsRacerCar11;
        }

        void ResetLife11()
        {
            RacerVoices?.Stop();
            for (int i = 0; i < CrowdSlots; i++) { crowdHas[i] = false; crowdIdle[i] = 0f; }
            crowdSeed = -1; crowdRaceSeen = false; crowdLastPhase = RacePhase.Aborted;
            LineDeck.Street?.Clear();
        }

        /// <summary>Is vehicle `vi` a racer whose engine these voices play?</summary>
        bool IsRacerCar11(int vi)
        {
            if (vi < 0) return false;
            if (vi == ChallengerCar) return true;
            if (Race != null)
                for (int i = 1; i < Race.Entrants.Count; i++) if (Race.Entrants[i].Car == vi) return true;
            var meet = MeetCars;
            if (meet != null) for (int i = 0; i < meet.Count; i++) if (meet[i] == vi) return true;
            return false;
        }

        /// <summary>Allocation measurement of the round-11 street-life tick (the smoke test).</summary>
        public bool Life11MeasureAlloc;
        public long Life11Allocated;

        void LateLife11(float dt, float realDt)
        {
            long a0 = Life11MeasureAlloc ? System.GC.GetAllocatedBytesForCurrentThread() : 0L;
            var cam = Camera != null ? Camera.Cam : null;
            bool live = State == Mode.Playing && !Frozen && cam != null && City != null;
            TickRacerVoices(live, cam, realDt);
            TickMeetCrowd(live, dt);
            if (Life11MeasureAlloc) Life11Allocated += System.GC.GetAllocatedBytesForCurrentThread() - a0;
        }

        // ------------------------------------------------------------ racers' engines (phase 14)

        void TickRacerVoices(bool live, Camera cam, float realDt)
        {
            if (RacerVoices == null) return;
            if (!live || realDt <= 0f) { RacerVoices.Stop(); racerHaveCam = false; return; }
            var t = cam.transform;
            var lp = t.position;
            if (racerHaveCam) racerCamVel = Vector3.Lerp(racerCamVel, (lp - racerLastCam) / realDt, 0.25f);
            racerLastCam = lp; racerHaveCam = true;
            var r = t.right;
            RacerVoices.Begin(lp.x, lp.y, lp.z, racerCamVel.x, racerCamVel.y, racerCamVel.z, r.x, r.y, r.z);
            int mine = City.CurrentVehicleIndex ?? -1;
            if (Race != null && Race.Phase != RacePhase.Aborted)
            {
                bool countdown = Race.Phase == RacePhase.Countdown;
                for (int i = 1; i < Race.Entrants.Count; i++)
                {
                    var e = Race.Entrants[i];
                    if (e.Car < 0 || e.Car == mine || e.Car >= City.Vehicles.Count) continue;
                    double rpm = -1, thr = 0.5;
                    var phys = e.Physics;
                    if (phys != null && phys.Drive != null) { rpm = phys.Drive.Core.RpmFraction; thr = phys.Drive.ThrottleUsed; }
                    if (countdown)
                    {
                        // On the line: blipping the throttle while the lights count down.
                        float blip = Mathf.PingPong(Time.time * (1.3f + 0.17f * i) + i * 0.37f, 1f);
                        rpm = 0.25f + 0.45f * blip * blip; thr = blip;
                    }
                    OfferCar(e.Car, rpm, thr);
                }
            }
            int ch = ChallengerCar;
            if (ch >= 0 && ch != mine && ch < City.Vehicles.Count) OfferCar(ch, -1, 0.6);
            var meet = MeetCars;
            if (meet != null)
                for (int i = 0; i < meet.Count; i++)
                {
                    int vi = meet[i];
                    if (vi == mine || vi < 0 || vi >= City.Vehicles.Count || IsRaceEntrant(vi)) continue;
                    // Parked at the meet: idling, with a blip of the throttle now and then (the crowd hears it).
                    int k = i % MeetCarSlots;
                    meetBlipT[k] -= realDt;
                    if (meetBlipLeft[k] > 0f) meetBlipLeft[k] -= realDt;
                    if (meetBlipT[k] <= 0f)
                    {
                        meetBlipT[k] = 7f + crowdRng.F() * 12f;
                        meetBlipLeft[k] = 0.7f;
                        NoteMeetRev();
                    }
                    float b = meetBlipLeft[k] > 0f ? Mathf.Sin(Mathf.Clamp01(1f - meetBlipLeft[k] / 0.7f) * Mathf.PI) : 0f;
                    OfferCar(vi, 0.1f + 0.65f * b, b);
                }
            RacerVoices.End(Session != null && Session.Settings != null ? Session.Settings.SfxVolume : 0.9f);
        }

        bool IsRaceEntrant(int vi)
        {
            if (Race == null || Race.Phase == RacePhase.Aborted) return false;
            for (int i = 1; i < Race.Entrants.Count; i++) if (Race.Entrants[i].Car == vi) return true;
            return false;
        }

        void OfferCar(int vi, double rpm, double throttle)
        {
            var car = City.Vehicles[vi];
            if (car.Retired || car.IsWrecked) return;
            var at = Units.ToWorld(car.State.Position, 0.6f);
            var v = car.State.Velocity;
            float vx = (float)v.X * Units.Metre, vz = (float)v.Y * Units.Metre;
            if (rpm < 0)
            {
                double top = Mathf.Max(1f, (float)car.Spec.MaxSpeed);
                rpm = EngineModel.Rpm(car.State.Speed / top, throttle, out _);
            }
            RacerVoices.Add(car.Id, (int)Round9Fleet.Voice(car.Model), at.x, at.y, at.z, vx, 0f, vz, (float)rpm, (float)throttle);
        }

        // ------------------------------------------------------------ the meet's crowd (phase 14)

        void NoteMeetRev()
        {
            if (crowdRevCool > 0f) return;
            crowdRevCool = 2.5f;
            if (raceViews != null && raceViews.MeetShown) CrowdMoment(MeetMoment.Rev);
        }

        void TickMeetCrowd(bool live, float dt)
        {
            var rv = raceViews;
            if (crowdRevCool > 0f) crowdRevCool -= dt;
            if (rv == null || !rv.MeetShown || !live) { if (rv == null || !rv.MeetShown) crowdSeed = -1; return; }
            var crowd = rv.CrowdViews;
            if (crowd == null || crowd.Count == 0) return;
            if (crowdSeed != MeetShown)
            {
                // A new meet: everyone starts at a different point in their fidgets.
                crowdSeed = MeetShown;
                for (int i = 0; i < CrowdSlots; i++) { crowdHas[i] = false; crowdIdle[i] = 0.5f + crowdRng.F() * MeetCrowd11.IdleMax; }
                crowdLastPhase = Race != null ? Race.Phase : RacePhase.Aborted;
            }
            var meetAt = MeetAnchor;
            bool near = meetAt.HasValue && (meetAt.Value.Position - City.PlayerPosition).Length < 220 * Units.PointsPerMetre;
            // The race: the countdown, GO and the finish (only for a race starting at / near the meet).
            if (Race != null)
            {
                var ph = Race.Phase;
                if (ph != crowdLastPhase && near)
                {
                    if (ph == RacePhase.Countdown) CrowdMoment(MeetMoment.Countdown);
                    else if (ph == RacePhase.Racing) { CrowdMoment(MeetMoment.Go); MeetGoes++; }
                    else if (ph == RacePhase.Finished) CrowdMoment(MeetMoment.Finish);
                }
                crowdLastPhase = ph;
            }
            else crowdLastPhase = RacePhase.Aborted;
            // The player revving at the meet (in a car, nearly still, high revs).
            if (!City.IsOnFoot && near && City.CurrentVehicle != null && Mathf.Abs(Units.Speed(City.CurrentVehicle.State.ForwardSpeed)) < 2f && Audio != null && Audio.DriveRpm > 0.55f)
            {
                playerRevT += dt;
                if (playerRevT > 0.25f) { NoteMeetRev(); playerRevT = 0f; }
            }
            else playerRevT = 0f;
            if (ScriptMeetMoment != MeetMoment.Idle)
            {
                var m = ScriptMeetMoment;
                ScriptMeetMoment = MeetMoment.Idle;
                if (m == MeetMoment.Rev) { crowdRevCool = 0f; NoteMeetRev(); }
                else { CrowdMoment(m); if (m == MeetMoment.Go) MeetGoes++; }
            }

            var focus = City.CurrentVehicle != null ? Units.ToWorld(City.CurrentVehicle.State.Position, 0.9f) : player.HeadPosition;
            int n = Mathf.Min(crowd.Count, CrowdSlots);
            for (int i = 0; i < n; i++)
            {
                var h = crowd[i];
                if (h == null || h.Root == null || h.Animator == null) continue;
                if (crowdHas[i])
                {
                    crowdDelay[i] -= dt;
                    if (crowdDelay[i] <= 0f) { crowdHas[i] = false; PlayCrowd(i, h, crowdPending[i], focus); }
                    continue;
                }
                crowdIdle[i] -= dt;
                if (crowdIdle[i] <= 0f && h.Animator.Act10 == LifeAct.None)
                {
                    var p = NpcPersona.Of(CrowdPerson(i));
                    crowdIdle[i] = MeetCrowd11.IdleMin + crowdRng.F() * (MeetCrowd11.IdleMax - MeetCrowd11.IdleMin) * (1.3f - p.Energy * 0.6f);
                    PlayCrowd(i, h, MeetCrowd11.React(p, MeetMoment.Idle, ref crowdRng), focus);
                }
            }
        }

        int CrowdPerson(int i) => MeetShown * 7919 + i * 104729 + 11;

        void CrowdMoment(MeetMoment m)
        {
            var rv = raceViews;
            var crowd = rv != null ? rv.CrowdViews : null;
            if (crowd == null) return;
            if (m == MeetMoment.Rev) MeetRevs++;
            int n = Mathf.Min(crowd.Count, CrowdSlots);
            for (int i = 0; i < n; i++)
            {
                var p = NpcPersona.Of(CrowdPerson(i));
                // Not everyone turns round for a rev.
                if (m == MeetMoment.Rev && crowdRng.F() > 0.45f + p.Nosiness * 0.3f) continue;
                crowdPending[i] = MeetCrowd11.React(p, m, ref crowdRng);
                crowdDelay[i] = crowdPending[i].Delay;
                crowdHas[i] = true;
                crowdIdle[i] = Mathf.Max(crowdIdle[i], crowdPending[i].Seconds + 1.5f);
            }
        }

        void PlayCrowd(int i, HumanView h, MeetReaction r, Vector3 focus)
        {
            if (r.Act == LifeAct.None) return;
            h.Animator.PlayAct10(r.Act, r.Seconds, crowdRng.Below(4));
            h.Animator.ActTarget10 = r.Film || r.Act == LifeAct.Point ? focus : (Vector3?)null;
            MeetReactions++;
            LastMeetAct = r.Act;
            if (r.Film) MeetFilming++;
            if (r.Say != LineCat.None && Npc10 != null && Npc10.Prefs.Allows(r.Say) && Npc10.Chat.Open(true)
                && crowdRng.Chance(Npc10.Prefs.ChatScale) && Sight11.Clear(Camera.Cam.transform.position, h.HeadPosition)
                && NpcVoice.Say(h, r.Say, CrowdPerson(i)))
                MeetLines++;
        }
    }
}
