using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Feeds a synthesizer into Unity's mixer: an AudioSource plays a silent looping clip and this filter
    /// overwrites the samples with whatever `Render` makes (on the audio thread).
    /// </summary>
    public sealed class SynthSource : MonoBehaviour
    {
        public Action<float[], int> Render;

        void OnAudioFilterRead(float[] data, int channels)
        {
            var r = Render;
            if (r == null) { Array.Clear(data, 0, data.Length); return; }
            r(data, channels);
        }
    }

    /// <summary>
    /// All the game's sound, synthesized on the device (no audio files): the street (engine, tyres, siren,
    /// ambience, one-shots) from NeonCore.StreetSynth, the radio (Aurora FM, Low Tide 88.1 and, since round 6, Velvet
    /// Hour 94.7 and Driftwood Lo-Fi) from NeonCore.BeatMachine, and the menu clicks on their own source so they still
    /// play while the game is paused. Round 6: positional voices (other cars, sirens with doppler, people, other cars'
    /// radios; Audio/SpatialAudio.cs) and an echo on the street sound in tunnels, garages and under the bridge.
    /// Volumes come from the settings; the master volume is the AudioListener's.
    /// </summary>
    public sealed class AudioDirector
    {
        public readonly StreetSynth Street;
        public readonly StreetSynth Menu;
        readonly AudioSource streetSource, musicSource, menuSource;
        readonly int rate;
        volatile BeatMachine music;
        float musicGain, musicTarget, sfxGain = 0.9f, musicVolume = 0.7f;
        readonly RadioQueue[] queues;
        public int Station { get; private set; }
        public bool RadioOn { get; private set; } = true;
        /// <summary>True while the radio would play (in a car, not paused).</summary>
        public bool RadioAudible { get; private set; }
        float footAccum, punchCooldown;
        bool paused;
        /// <summary>Round 6: the positional street voices and the street echo. `Listener` is the camera.</summary>
        public readonly SpatialAudio Spatial;
        public readonly StreetEcho Echo;
        public Transform Listener;
        public int SampleRate => rate;

        public AudioDirector(Transform parent)
        {
            rate = Mathf.Max(8000, AudioSettings.outputSampleRate);
            Street = new StreetSynth(rate);
            Menu = new StreetSynth(rate) { Ambience = 0 };
            var root = new GameObject("Audio");
            root.transform.SetParent(parent, false);
            Echo = new StreetEcho(rate);
            streetSource = MakeSource(root.transform, "Street", (d, c) => { Street.Render(d, c, sfxGain); Echo.Process(d, c); }, false);
            musicSource = MakeSource(root.transform, "Radio", RenderMusic, false);
            menuSource = MakeSource(root.transform, "Menu", (d, c) => Menu.Render(d, c, Mathf.Max(0.35f, sfxGain)), true);
            queues = new RadioQueue[AuroraFM.Stations.Count];
            ulong seed = (ulong)DateTime.UtcNow.Ticks;
            for (int i = 0; i < queues.Length; i++) queues[i] = new RadioQueue(AuroraFM.Stations[i].Tracks.Length, seed + (ulong)i * 977);
            Ui.Clicked = () => Menu.Trigger(Cue.UiClick);
            Spatial = new SpatialAudio(root.transform, rate);
        }

        AudioSource MakeSource(Transform parent, string name, Action<float[], int> render, bool ignorePause)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var src = go.AddComponent<AudioSource>();
            var silence = AudioClip.Create(name + ".silence", rate, 1, rate, false);
            Perf.Note(PerfCause.AudioClip);   // Round 8: hitch journal
            src.clip = silence;
            src.loop = true;
            src.spatialBlend = 0;
            src.playOnAwake = false;
            src.ignoreListenerPause = ignorePause;
            go.AddComponent<SynthSource>().Render = render;
            if (Application.isPlaying) src.Play();
            return src;
        }

        void RenderMusic(float[] data, int channels)
        {
            var m = music;
            if (m == null || musicGain <= 0.0005f) { Array.Clear(data, 0, data.Length); return; }
            m.Render(data, channels, musicGain);
        }

        public void Apply(GameSettings s)
        {
            AudioListener.volume = s.MasterVolume;
            sfxGain = s.SfxVolume;
            musicVolume = s.MusicVolume;
            RadioOn = s.RadioOn;
            Station = Mathf.Clamp(s.RadioStation, 0, AuroraFM.Stations.Count - 1);
        }

        public void Pause(bool on)
        {
            paused = on;
            AudioListener.pause = on;
        }

        // MARK: Radio

        public RadioTrack NowPlaying => music?.Track;
        public double TrackProgress => music == null || music.Duration <= 0 ? 0 : music.Seconds / music.Duration;
        public string StationName => RadioOn ? AuroraFM.Stations[Station].Name : "Radio off";

        RadioTrack TrackAt(int station, int? slot) => slot is int s ? AuroraFM.Tracks[AuroraFM.Stations[station].Tracks[s]] : null;

        void Load(RadioTrack t)
        {
            if (t == null) return;
            var m = new BeatMachine(rate);
            m.Load(t);
            music = m;
        }

        public void NextTrack() => Load(TrackAt(Station, queues[Station].Next()));
        public void PreviousTrack() => Load(TrackAt(Station, queues[Station].Previous()));

        /// <summary>Plays a track (index into AuroraFM.Tracks), switching to the station that has it.</summary>
        public void Play(int track)
        {
            for (int s = 0; s < AuroraFM.Stations.Count; s++)
            {
                int slot = Array.IndexOf(AuroraFM.Stations[s].Tracks, track);
                if (slot < 0) continue;
                Station = s;
                RadioOn = true;
                Load(TrackAt(s, queues[s].Play(slot)));
                return;
            }
        }

        /// <summary>Round 6: tunes straight to a station (the Radio app's station picker).</summary>
        public void SetStation(int station)
        {
            Station = Mathf.Clamp(station, 0, AuroraFM.Stations.Count - 1);
            RadioOn = true;
            Load(TrackAt(Station, queues[Station].Current));
        }

        /// <summary>The HUD's station button: through every station, then off, then the first again. Returns the new state.</summary>
        public void CycleStation(out bool on, out int station)
        {
            if (!RadioOn) { RadioOn = true; Station = 0; }
            else if (Station + 1 < AuroraFM.Stations.Count) Station++;
            else RadioOn = false;
            if (RadioOn) Load(TrackAt(Station, queues[Station].Current));
            on = RadioOn;
            station = Station;
        }

        public void SetRadio(bool on)
        {
            RadioOn = on;
            if (on && music == null) Load(TrackAt(Station, queues[Station].Current));
        }

        // MARK: Per frame

        /// <summary>Engine, tyres, siren, ambience and footsteps from the street; the radio fades in when driving.</summary>
        public void Tick(float dt, City city, bool live, bool titleRadio = false)
        {
            punchCooldown -= dt;
            var car = city?.CurrentVehicle;
            bool driving = car != null && live;
            Street.EngineOn = driving;
            if (driving)
            {
                double top = Math.Max(1, car.Spec.MaxSpeed);
                float throttle = Mathf.Clamp01(Mathf.Abs(lastThrottle));
                Street.Rpm = DriveRpm >= 0f ? DriveRpm : (float)EngineModel.Rpm(car.State.Speed / top, throttle, out _);   // round 10: the gearbox's revs
                Street.Throttle = throttle;
                Street.EngineKind = (int)Round9Fleet.Voice(car.Model);   // round 9: a voice per brand (0 car, 1 bike, 2 heavy as before)
                // Sideways speed is the squeal.
                var s = car.State;
                var fwd = new Vec2(Math.Cos(s.Heading), Math.Sin(s.Heading));
                double side = Math.Abs(s.Velocity.X * -fwd.Y + s.Velocity.Y * fwd.X);
                Street.Slip = DriveSlip >= 0f ? DriveSlip : Mathf.Clamp01((float)((side - 60) / 160));   // round 10: tyre slip from the model
            }
            else Street.Slip = 0;
            // Round 9: an aircraft's engine (the street's player is on foot below it), and the wind at height.
            if (FlightEngine && live)
            {
                Street.EngineOn = true;
                Street.Rpm = FlightRpm;
                Street.Throttle = FlightThrottle;
                Street.EngineKind = FlightKind;
            }
            Street.Wind = live ? Wind : 0f;
            float siren = 0;
            bool spatialSirens = Listener != null;
            if (city != null && live)
            {
                var me = city.PlayerPosition;
                for (int i = 0; i < city.Pursuit.Patrols.Count; i++)
                {
                    var p = city.Pursuit.Patrols[i];
                    if (p.Mode != PatrolMode.Chase || spatialSirens) continue;
                    double d = (p.Car.Position - me).Length / Units.PointsPerMetre;
                    siren = Mathf.Max(siren, Mathf.Clamp01(1f - (float)d / 140f));
                }
                // The harbour is the docks' quay line (same world position on the old docks map and
                // inside the bigger Port Aurora region).
                const double dockY = 1280;
                Street.Harbour = Mathf.Clamp01((float)((dockY + 400 - me.Y) / 800));
                Street.Ambience = 1;
            }
            Street.Siren = siren;
            // Round 6: positional voices (sirens among them, when there's a listener) and the street's echo space.
            Spatial.Tick(dt, city, Listener, live, sfxGain, musicVolume);
            Echo.Space = live ? (int)Spatial.Space : 0;

            // Footsteps from the distance walked.
            if (city != null && live && city.IsOnFoot)
            {
                float speed = Units.Speed(city.Foot.Speed);
                footAccum += speed * dt;
                float stride = speed > 3 ? 1.5f : 0.75f;
                if (speed > 0.3f && footAccum > stride) { footAccum = 0; Street.Trigger(Cue.Footstep, speed > 3 ? 0.9f : 0.5f); }
            }

            // Radio: plays in a car (also while the phone is open) and over the title; off on foot and when paused.
            RadioAudible = RadioOn && !paused && (car != null || titleRadio);
            musicTarget = RadioAudible ? musicVolume : 0f;
            musicGain = Mathf.MoveTowards(musicGain, musicTarget, dt * 0.8f);
            if (RadioAudible && music == null) Load(TrackAt(Station, queues[Station].Current));
            if (music != null && music.Ended) NextTrack();
        }

        float lastThrottle;
        public void SetThrottle(float t) => lastThrottle = t;
        /// <summary>Round 10 (Driving/DrivingFeatures10.cs): revs 0..1 and tyre squeal 0..1 from the driving model; -1 = the old estimate.</summary>
        public float DriveRpm = -1f, DriveSlip = -1f;

        /// <summary>Round 9 (Aircraft/FlightFeatures.cs): the aircraft's engine voice while flying, and the wind (0..1).</summary>
        public bool FlightEngine;
        public int FlightKind;
        public float FlightRpm, FlightThrottle, Wind;

        /// <summary>Sounds and taps for what just happened on the street.</summary>
        public void Events(List<CityEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case CityEventKind.Impact:
                        if (e.Amount > 0.05) { Street.Trigger(e.Amount > 0.45 ? Cue.Crash : Cue.WallThud, (float)e.Amount + 0.3f); Haptics.Impact((float)e.Amount); }
                        break;
                    case CityEventKind.Swing:
                    case CityEventKind.Punch:
                        if (punchCooldown > 0) break;
                        punchCooldown = 0.1f;
                        Street.Trigger(e.Hit ? Cue.PunchHit : Cue.Punch, 1);
                        if (e.Hit) Haptics.Punch();   // Round 8: its own haptics category
                        break;
                    case CityEventKind.Entered:
                    case CityEventKind.Exited:
                        Street.Trigger(Cue.Door, 1);
                        Haptics.Selection();
                        break;
                    case CityEventKind.Spotted:
                        Street.Trigger(Cue.Spotted, 0.8f);
                        Haptics.Warning();
                        break;
                    case CityEventKind.Busted:
                        Street.Trigger(Cue.Busted, 1);
                        Haptics.Failure();
                        break;
                    case CityEventKind.KnockedOut:
                        Street.Trigger(Cue.Failure, 1);
                        Haptics.Failure();
                        break;
                    case CityEventKind.Wrecked:
                        Street.Trigger(Cue.Crash, 1.3f);
                        Haptics.Impact(1);
                        break;
                    case CityEventKind.PickedUp:
                        Street.Trigger(Cue.Pickup, 1);
                        break;
                    case CityEventKind.Ticketed:
                        Street.Trigger(Cue.Failure, 0.6f);
                        Haptics.Warning();
                        break;
                }
            }
        }

        public void Sfx(Cue c, float strength = 1) => (paused ? Menu : Street).Trigger(c, strength);
        public void MenuCue(Cue c) => Menu.Trigger(c);

        /// <summary>Starts the sources (Boot runs before play mode is live in some Editor paths).</summary>
        public void EnsurePlaying()
        {
            if (!Application.isPlaying) return;
            if (!streetSource.isPlaying) streetSource.Play();
            if (!musicSource.isPlaying) musicSource.Play();
            if (!menuSource.isPlaying) menuSource.Play();
            Spatial.EnsurePlaying();
        }
    }
}
