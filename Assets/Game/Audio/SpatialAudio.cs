using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Plays a NeonCore.SpatialVoice: the AudioSource's clip is all ones and the voice multiplies its sound, with
    /// the distance fall-off and pan worked out in SpatialAudio, into those samples.</summary>
    public sealed class VoiceFilter : MonoBehaviour
    {
        public SpatialVoice Voice;
        /// <summary>Round 7: the voice's own copy of the street echo (tunnels, garages, under the bridge), so engines,
        /// sirens, chatter and car radios ring in the same space as the 2D street sound. Idle (an early return) in the open.</summary>
        public StreetEcho Echo;

        void OnAudioFilterRead(float[] data, int channels)
        {
            var v = Voice;
            if (v == null) { Array.Clear(data, 0, data.Length); return; }
            v.Render(data, channels);
            Echo?.Process(data, channels);
        }
    }

    /// <summary>
    /// Round 6 (phase 25): positional street sound. A fixed pool of 3D voices is handed each frame to what's nearest the
    /// camera: three passing cars' engines, two chasing patrols' sirens (with doppler from their speed against the
    /// camera's), people talking and walking near you, and the radio thumping out of a nearby car. Distance fall-off and
    /// equal-power panning are computed here from the camera (the sources are 2D, so the result doesn't depend on how
    /// Unity orders filters and 3D panning). Buildings between the camera and a voice muffle it (one throttled
    /// line-cast per frame, round robin). The street echo (tunnels, parking garages, under the bridge) is chosen here
    /// four times a second and applied by AudioDirector's street source. Tick allocates nothing.
    /// </summary>
    public sealed class SpatialAudio
    {
        public const int Engines = 3, Sirens = 2, Crowds = 1, Radios = 1;
        const float EngineRange = 70f, SirenRange = 260f, CrowdRange = 26f, RadioRange = 34f;

        public sealed class Slot
        {
            public SpatialVoice Voice;
            /// <summary>Round 7: this voice's echo (its space follows SpatialAudio.Space).</summary>
            public StreetEcho Echo;
            public AudioSource Source;
            public Transform T;
            /// <summary>Vehicle index, patrol id or pedestrian id it follows (-1 = free).</summary>
            public int Bound = -1;
            public float MuffleTarget, Distance, MinDistance, MaxDistance;
            /// <summary>The distance fall-off (0...1) applied last.</summary>
            public float Falloff;
            public Vector3 Velocity;
        }

        public readonly Slot[] Slots;
        readonly AudioClip ones;
        readonly int rate;
        int occlusionNext;
        float spaceClock;
        Vector3 lastListener;
        Vector3 listenerVel;
        bool haveListener;
        /// <summary>The echo space chosen last (the smoke test reads it).</summary>
        public EchoSpace Space { get; private set; }
        /// <summary>Doppler strength (1 = physical).</summary>
        public float DopplerScale = 1f;
        /// <summary>The space can be forced (smoke test); null = worked out from where the camera is.</summary>
        public EchoSpace? ForcedSpace;

        public SpatialAudio(Transform parent, int sampleRate)
        {
            rate = sampleRate;
            var root = new GameObject("Spatial").transform;
            root.SetParent(parent, false);
            ones = AudioClip.Create("spatial.ones", rate, 1, rate, false);
            Perf.Note(PerfCause.AudioClip);   // Round 8: hitch journal
            var data = new float[rate];
            for (int i = 0; i < data.Length; i++) data[i] = 1f;
            ones.SetData(data, 0);
            Slots = new Slot[Engines + Sirens + Crowds + Radios + 1];
            int k = 0;
            for (int i = 0; i < Engines; i++) Slots[k++] = Make(root, VoiceKind.Engine, 3f, EngineRange, (uint)(i + 1));
            for (int i = 0; i < Sirens; i++) Slots[k++] = Make(root, VoiceKind.Siren, 6f, SirenRange, (uint)(i + 11));
            for (int i = 0; i < Crowds; i++) Slots[k++] = Make(root, VoiceKind.Crowd, 2f, CrowdRange, (uint)(i + 21));
            for (int i = 0; i < Radios; i++) Slots[k++] = Make(root, VoiceKind.CarRadio, 3f, RadioRange, (uint)(i + 31));
            // Round 8: the player's rented boat (an engine voice tuned per craft: SetBoat).
            Slots[k++] = Boat = Make(root, VoiceKind.Engine, 4f, BoatRange, 41u);
        }

        // MARK: Round 8 - the boat engine

        const float BoatRange = 90f;
        /// <summary>The rented boat's engine voice (the last slot).</summary>
        public readonly Slot Boat;
        bool boatOn, boatJetSki;
        Vector3 boatAt, boatVel;
        float boatRpm;

        /// <summary>Where the rented boat is and how hard it's running (rpm 0..1); off ashore. A jet ski is a high, buzzy
        /// two-stroke whine (the engine voice pitched up ~1.9x), the speedboat's outboard a deep burble (~0.7x).</summary>
        public void SetBoat(bool on, Vector3 at, Vector3 velocity, float rpm, bool jetSki)
        {
            boatOn = on; boatAt = at; boatVel = velocity; boatRpm = Mathf.Clamp01(rpm); boatJetSki = jetSki;
        }

        /// <summary>The boat voice's pitch factor for a craft (before doppler).</summary>
        public static float BoatPitch(bool jetSki, float rpm) => jetSki ? 1.55f + 0.4f * rpm : 0.62f + 0.18f * rpm;

        void TickBoat(Vector3 lp, float sfx)
        {
            var s = Boat;
            if (!boatOn) { s.Voice.Active = false; s.Bound = -1; return; }
            s.Bound = 0;
            Place(s, boatAt, boatVel, lp);
            s.Voice.Rpm = boatRpm;
            s.Voice.Pitch *= BoatPitch(boatJetSki, boatRpm);
            s.Voice.Gain = (boatJetSki ? 0.3f + 0.45f * boatRpm : 0.38f + 0.42f * boatRpm) * sfx * s.Falloff;
            s.Voice.Active = true;
        }

        Slot Make(Transform root, VoiceKind kind, float min, float max, uint seed)
        {
            var go = new GameObject("Voice " + kind);
            go.transform.SetParent(root, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = ones;
            src.loop = true;
            src.playOnAwake = false;
            // 2D: the voice applies distance, pan and doppler itself (the clip is a constant, so Unity's would do nothing).
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.volume = 1f;
            var voice = new SpatialVoice(kind, rate, seed);
            var echo = new StreetEcho(rate);
            var filter = go.AddComponent<VoiceFilter>();
            filter.Voice = voice;
            filter.Echo = echo;
            if (Application.isPlaying) src.Play();
            return new Slot { Voice = voice, Echo = echo, Source = src, T = go.transform, MinDistance = min, MaxDistance = max };
        }

        public void EnsurePlaying()
        {
            if (!Application.isPlaying) return;
            foreach (var s in Slots) if (!s.Source.isPlaying) s.Source.Play();
        }

        /// <summary>Voices sounding right now (the smoke test).</summary>
        public int ActiveCount
        {
            get { int n = 0; foreach (var s in Slots) if (s.Voice.Active) n++; return n; }
        }

        public Slot FirstOf(VoiceKind k)
        {
            foreach (var s in Slots) if (s.Voice.Kind == k) return s;
            return null;
        }

        static Vector3 W(Vec2 p, float y) => Units.ToWorld(p, y);
        static Vector3 V(Vec2 v) => new Vector3((float)v.X * Units.Metre, 0, (float)v.Y * Units.Metre);

        /// <summary>Per frame. `live`: the street is running (paused / title = everything fades out).</summary>
        public void Tick(float dt, City city, Transform listener, bool live, float sfx, float music)
        {
            if (listener == null || city == null || !live || dt <= 0)
            {
                for (int i = 0; i < Slots.Length; i++) { Slots[i].Voice.Active = false; Slots[i].Echo.Space = 0; }
                haveListener = false;
                return;
            }
            var lp = listener.position;
            listenerRight = listener.right;
            if (haveListener) listenerVel = Vector3.Lerp(listenerVel, (lp - lastListener) / dt, 0.25f);
            lastListener = lp;
            haveListener = true;
            int mine = city.CurrentVehicleIndex ?? -1;

            // Engines: the nearest moving cars that aren't the player's (theirs is the 2D street engine).
            int e0 = 0;
            AssignNearestCars(city, lp, mine, e0, Engines, EngineRange, false);
            for (int i = e0; i < e0 + Engines; i++)
            {
                var s = Slots[i];
                if (s.Bound < 0) { s.Voice.Active = false; continue; }
                var v = city.Vehicles[s.Bound];
                float speed = Mathf.Abs(Units.Speed(v.State.ForwardSpeed));
                Place(s, W(v.State.Position, 0.6f), V(v.State.Velocity), lp);
                s.Voice.Rpm = Mathf.Clamp01(speed / 22f);
                s.Voice.Gain = (0.25f + 0.5f * s.Voice.Rpm) * sfx * s.Falloff;
                s.Voice.Active = true;
            }

            // Sirens: the nearest chasing patrols.
            int s0 = Engines;
            for (int i = s0; i < s0 + Sirens; i++) Slots[i].Bound = -1;
            var patrols = city.Pursuit.Patrols;
            for (int pi = 0; pi < patrols.Count; pi++)
            {
                var p = patrols[pi];
                if (p.Mode != PatrolMode.Chase && !p.Parked) continue;
                float d = Vector3.Distance(W(p.Car.Position, 1f), lp);
                if (d > SirenRange) continue;
                // Insert by distance.
                for (int i = s0; i < s0 + Sirens; i++)
                {
                    var slot = Slots[i];
                    if (slot.Bound >= 0 && slot.Distance <= d) continue;
                    for (int j = s0 + Sirens - 1; j > i; j--) { Slots[j].Bound = Slots[j - 1].Bound; Slots[j].Distance = Slots[j - 1].Distance; }
                    slot.Bound = pi;
                    slot.Distance = d;
                    break;
                }
            }
            for (int i = s0; i < s0 + Sirens; i++)
            {
                var s = Slots[i];
                if (s.Bound < 0 || s.Bound >= patrols.Count) { s.Voice.Active = false; s.Bound = -1; continue; }
                var p = patrols[s.Bound];
                Place(s, W(p.Car.Position, 1.6f), V(p.Car.Velocity), lp);
                s.Voice.Gain = 0.75f * sfx * s.Falloff;
                s.Voice.Active = true;
            }

            // People: the nearest walker, talking and walking.
            int c0 = Engines + Sirens;
            {
                var s = Slots[c0];
                int best = -1;
                float bd = CrowdRange * CrowdRange;
                var people = city.Crowd.People;
                for (int i = 0; i < people.Count; i++)
                {
                    var q = people[i];
                    if (!q.IsOut) continue;
                    var at = W(q.Position, 1.5f);
                    float d2 = (at - lp).sqrMagnitude;
                    if (d2 < bd) { bd = d2; best = i; }
                }
                if (best < 0) { s.Voice.Active = false; s.Bound = -1; }
                else
                {
                    var q = people[best];
                    s.Bound = q.Id;
                    Place(s, W(q.Position, 1.5f), Vector3.zero, lp);
                    s.Voice.Gain = (city.IsOnFoot ? 0.32f : 0.12f) * sfx * s.Falloff;
                    s.Voice.Active = true;
                }
            }

            // Another car's radio: the nearest slow car whose driver has it on (one in three).
            int r0 = Engines + Sirens + Crowds;
            AssignNearestCars(city, lp, mine, r0, Radios, RadioRange, true);
            for (int i = r0; i < r0 + Radios; i++)
            {
                var s = Slots[i];
                if (s.Bound < 0) { s.Voice.Active = false; continue; }
                var v = city.Vehicles[s.Bound];
                Place(s, W(v.State.Position, 0.9f), V(v.State.Velocity), lp);
                s.Voice.Gain = 0.45f * music * s.Falloff;
                s.Voice.Active = music > 0.01f;
            }

            TickBoat(lp, sfx);

            Occlusion(lp);
            for (int i = 0; i < Slots.Length; i++)
            {
                var s = Slots[i];
                s.Voice.Muffle = Mathf.MoveTowards(s.Voice.Muffle, s.MuffleTarget, dt * 3f);
            }

            spaceClock -= dt;
            if (spaceClock <= 0)
            {
                spaceClock = 0.25f;
                Space = ForcedSpace ?? Classify(city, lp);
                // Round 7: the positional voices echo in the same space as the street sound.
                for (int i = 0; i < Slots.Length; i++) Slots[i].Echo.Space = (int)Space;
            }
        }

        /// <summary>Hands `count` slots from `first` to the nearest cars in range (allocation-free insertion).</summary>
        void AssignNearestCars(City city, Vector3 lp, int mine, int first, int count, float range, bool radio)
        {
            for (int i = first; i < first + count; i++) { Slots[i].Bound = -1; Slots[i].Distance = float.MaxValue; }
            var vs = city.Vehicles;
            for (int vi = 0; vi < vs.Count; vi++)
            {
                if (vi == mine) continue;
                var v = vs[vi];
                if (v.Retired || v.IsWrecked) continue;
                float speed = Mathf.Abs(Units.Speed(v.State.ForwardSpeed));
                if (radio) { if (v.Id % 3 != 0 || speed > 9f) continue; }
                else if (speed < 0.8f || SkipEngine != null && SkipEngine(vi)) continue;
                float d = Vector3.Distance(W(v.State.Position, 0.6f), lp);
                if (d > range) continue;
                for (int i = first; i < first + count; i++)
                {
                    if (Slots[i].Bound >= 0 && Slots[i].Distance <= d) continue;
                    for (int j = first + count - 1; j > i; j--) { Slots[j].Bound = Slots[j - 1].Bound; Slots[j].Distance = Slots[j - 1].Distance; }
                    Slots[i].Bound = vi;
                    Slots[i].Distance = d;
                    break;
                }
            }
        }

        Vector3 listenerRight = Vector3.right;
        /// <summary>Round 11 (People10/StreetLife11.cs): cars whose engine another system plays (the racers' own voices).</summary>
        public static System.Predicate<int> SkipEngine;

        void Place(Slot s, Vector3 at, Vector3 vel, Vector3 lp)
        {
            s.T.position = at;
            s.Velocity = vel;
            s.Distance = Vector3.Distance(at, lp);
            // Fall-off: full inside MinDistance, then an inverse-square-ish curve to silence at MaxDistance.
            float x = Mathf.Clamp01((s.Distance - s.MinDistance) / Mathf.Max(0.01f, s.MaxDistance - s.MinDistance));
            s.Falloff = (1f - x) * (1f - x);
            // Equal-power pan from where it is to the camera's right.
            var dir = s.Distance > 0.01f ? (at - lp) / s.Distance : Vector3.forward;
            float pan = Mathf.Clamp(Vector3.Dot(dir, listenerRight), -1f, 1f);
            float ang = (pan + 1f) * Mathf.PI * 0.25f;
            s.Voice.Left = Mathf.Cos(ang);
            s.Voice.Right = Mathf.Sin(ang);
            s.Voice.Pitch = (float)Doppler.Factor(lp.x, lp.y, lp.z, listenerVel.x, listenerVel.y, listenerVel.z,
                                                  at.x, at.y, at.z, vel.x, vel.y, vel.z, DopplerScale);
        }

        /// <summary>One line-cast per frame, round robin: a building between the camera and a voice muffles it.</summary>
        void Occlusion(Vector3 lp)
        {
            for (int tries = 0; tries < Slots.Length; tries++)
            {
                var s = Slots[occlusionNext];
                occlusionNext = (occlusionNext + 1) % Slots.Length;
                if (!s.Voice.Active) { s.MuffleTarget = 0; continue; }
                var to = s.T.position;
                var dir = to - lp;
                float len = dir.magnitude;
                // Ignore the last metre and a half: the source's own car or the person standing there.
                s.MuffleTarget = len > 2f && Physics.Raycast(lp, dir / len, len - 1.5f, ~0, QueryTriggerInteraction.Ignore) ? 1f : 0f;
                return;
            }
        }

        /// <summary>Tunnel / garage / under the bridge / open, from the map and a look straight up.</summary>
        EchoSpace Classify(City city, Vector3 lp)
        {
            var d = city.District;
            var at = Units.ToSim(lp);
            if (Round7Places.InTunnel(at)) return EchoSpace.Tunnel;   // round 7: the Ember Hill tunnel (and any tunnel listed there)
            foreach (var id in GarageZones)
                if (d.Zones.TryGetValue(id, out var z) && z.Rect.Contains(at)) return EchoSpace.Garage;
            bool covered = Physics.Raycast(lp + Vector3.up * 0.2f, Vector3.up, 28f, ~0, QueryTriggerInteraction.Ignore);
            var tile = d.Coord(at);
            var here = d.Tile(at);
            bool nearBridge = false;
            for (int dr = -2; dr <= 2 && !nearBridge; dr++)
                for (int dc = -2; dc <= 2 && !nearBridge; dc++)
                    nearBridge = d.Tile(new TileCoord(tile.Col + dc, tile.Row + dr)) == TileKind.Bridge;
            if (nearBridge && here != TileKind.Bridge && covered) return EchoSpace.UnderBridge;
            if (covered && here.IsRoad()) return EchoSpace.Tunnel;
            return EchoSpace.Open;
        }

        static readonly ZoneID[] GarageZones = { ZoneID.GarageBrisa, ZoneID.GarageWharf };
    }
}
