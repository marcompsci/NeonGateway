using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Street life for the crowd's HumanViews (presentation only; the simulation still decides
    /// where people go). Each frame Bootstrap tells it where the player and the cars are (and any
    /// loud events), then hands it every pedestrian after posing them:
    ///   attention  people glance at the player when he comes close in front of them, follow a
    ///              fast car going past, look at whoever they are talking to; they hold a look for
    ///              a few seconds and then lose interest for a while (no crowd of staring heads).
    ///   idles      when someone stands still they pick something to do - check their phone,
    ///              fold their arms, hands in pockets, talk with gestures (when someone else is
    ///              standing near), a hip-shot lean, look around - and change it now and then.
    /// Round 4 (reactions and social life):
    ///   near misses  a car about to pass within a couple of metres makes them jump clear, hands up.
    ///   noises       a crash, a shot, a siren close by: a startle (shoulders up, head ducked), then
    ///              everyone within sight turns to look at it for a few seconds, after a human
    ///              reaction delay that differs per person.
    ///   pairs        two people walking the same way side by side fall into step and chat, taking
    ///              turns to speak (the other listens, nods); standing talkers take turns too.
    ///   carrying     some carry a takeaway cup, a shopping bag, or walk texting.
    ///   seats        the world can register benches and ledges (RegisterSeat) for ambient sitters.
    /// Deterministic per person (seeded by id). No allocation per frame.
    /// </summary>
    public sealed class CrowdDirector
    {
        sealed class Person
        {
            public uint Rng;
            public float Still, NextIdle, Attn, Cool, Seen, DodgeCool, React = -1f;
            public IdleActivity Idle;
            public int TargetKind;          // 0 none, 1 player, 2 car, 3 partner, 4 an event
            public int CarIndex = -1, Partner = -1, NoiseSeen;
            public Vector3 Pos, Fwd, EventPos;
            public float ReactStrength, PhaseNow;
            public bool Standing, Walking, CarryChosen;

            public float R() { Rng ^= Rng << 13; Rng ^= Rng >> 17; Rng ^= Rng << 5; return (Rng & 0xFFFFFF) / 16777216f; }
        }

        struct Sound { public Vector3 Pos; public float Loud; public float Age; public int Seq; }

        /// <summary>A place to sit (a bench, a low wall): where the hips go, which way the sitter faces, seat height.</summary>
        public struct SeatSpot { public Vector3 Position; public float Yaw; public float Height; }

        readonly Dictionary<int, Person> people = new Dictionary<int, Person>();
        readonly List<(Vector3 pos, Vector3 vel)> cars = new List<(Vector3, Vector3)>();
        readonly Sound[] noises = new Sound[8];
        readonly List<SeatSpot> seats = new List<SeatSpot>();
        int noiseSeq;
        Vector3 player;
        bool playerOnFoot;
        float time;
        public int Dodges { get; private set; }
        public int Startles { get; private set; }

        /// <summary>Benches and ledges registered by the world (ambient sitters use them).</summary>
        public IReadOnlyList<SeatSpot> Seats => seats;

        /// <summary>For the world: a seat at `position` (the seat surface), sitter facing `yaw`, `height` above the ground.</summary>
        public void RegisterSeat(Vector3 position, float yaw, float height = 0.45f)
        {
            seats.Add(new SeatSpot { Position = position, Yaw = yaw, Height = Mathf.Clamp(height, 0.25f, 0.75f) });
        }

        public void ClearSeats() => seats.Clear();

        /// <summary>Call once per frame before Drive: the player's head-height point and the cars (position, velocity m/s).</summary>
        public void Begin(Vector3 playerPosition, bool onFoot, IEnumerable<(Vector3 pos, Vector3 vel)> vehicles, float dt)
        {
            time += dt;
            player = playerPosition;
            playerOnFoot = onFoot;
            cars.Clear();
            if (vehicles is List<(Vector3, Vector3)> list) { for (int i = 0; i < list.Count; i++) cars.Add(list[i]); }
            else if (vehicles != null) cars.AddRange(vehicles);
            for (int i = 0; i < noises.Length; i++) if (noises[i].Loud > 0f) { noises[i].Age += dt; if (noises[i].Age > 0.6f) noises[i].Loud = 0f; }
        }

        /// <summary>Something loud at `position`: loudness ~0.3 a bump, 0.6 a crash, 1 a big crash or gunfire.</summary>
        public void Noise(Vector3 position, float loudness)
        {
            int slot = 0; float oldest = -1f;
            for (int i = 0; i < noises.Length; i++)
            {
                if (noises[i].Loud <= 0f) { slot = i; oldest = float.MaxValue; break; }
                if (noises[i].Age > oldest) { oldest = noises[i].Age; slot = i; }
            }
            noises[slot] = new Sound { Pos = position, Loud = Mathf.Clamp01(loudness), Age = 0f, Seq = ++noiseSeq };
        }

        /// <summary>Choose and apply this person's attention, idle, reactions and company. `speed` m/s on the ground.</summary>
        public void Drive(int id, HumanView view, float speed, HumanMotion motion, float dt)
        {
            if (view == null) return;
            if (!people.TryGetValue(id, out var p))
            {
                p = new Person { Rng = (uint)(id * 2654435761u) | 1u, NoiseSeen = noiseSeq };
                p.Cool = p.R() * 3f;
                people[id] = p;
            }
            var pos = view.Root.transform.position;
            p.Pos = pos;
            var fwd = view.Root.transform.forward;
            p.Fwd = fwd;
            var head = pos + Vector3.up * 1.62f * view.Root.transform.localScale.y;
            float real = view.Animator != null ? view.Animator.GroundSpeed : speed;
            p.PhaseNow = view.Animator != null ? view.Animator.Phase : 0f;

            // ---- something to carry (decided once per person)
            if (!p.CarryChosen)
            {
                p.CarryChosen = true;
                float r = p.R();
                view.SetCarry(r < 0.1f ? CarryKind.Coffee : r < 0.18f ? CarryKind.Bag : r < 0.26f ? CarryKind.Phone : CarryKind.None);
            }

            // ---- idles (from how the body really moves: the sim's walkers can be stopped by a wall)
            bool down = motion == HumanMotion.Down;
            bool still = real < 0.2f && (motion == HumanMotion.Stand || motion == HumanMotion.Walk);
            p.Walking = !down && real > 0.6f && (motion == HumanMotion.Walk || motion == HumanMotion.Stand);
            p.Still = still ? p.Still + dt : 0f;
            p.Standing = p.Still > 0.6f;
            if (!p.Standing) { if (p.Idle != IdleActivity.None) { p.Idle = IdleActivity.None; view.SetIdle(IdleActivity.None); } }
            else if (p.Idle == IdleActivity.None || time > p.NextIdle)
            {
                p.Idle = PickIdle(p, id);
                p.NextIdle = time + 8f + p.R() * 12f;
                view.SetIdle(p.Idle);
            }

            if (down) { p.TargetKind = 0; p.Partner = -1; view.WalkTalk = 0f; view.SetAttention(null); return; }

            // ---- near misses: a car that will pass within ~2 m in the next moment
            p.DodgeCool -= dt;
            if (p.DodgeCool <= 0f)
            {
                for (int i = 0; i < cars.Count; i++)
                {
                    var c = cars[i];
                    var v = c.vel; v.y = 0f;
                    float vv = v.sqrMagnitude;
                    if (vv < 16f) continue;
                    var rel = pos - c.pos; rel.y = 0f;
                    if (rel.sqrMagnitude > 14f * 14f) continue;
                    float t = Vector3.Dot(rel, v) / vv;
                    if (t <= 0.05f || t > 0.9f) continue;
                    float miss = (rel - v * t).magnitude;
                    if (miss > 2.4f) continue;
                    float sp = Mathf.Sqrt(vv);
                    float strength = Mathf.Clamp01(sp / 14f * (1.25f - miss / 2.4f) + 0.25f);
                    if (view.Dodge(c.pos, v, strength))
                    {
                        Dodges++;
                        p.DodgeCool = 3f;
                        p.TargetKind = 2; p.CarIndex = i; p.Attn = 2f + p.R(); p.Cool = 0f;
                    }
                    else p.DodgeCool = 0.5f;
                    break;
                }
            }

            // ---- loud events: a startle up close, a look from further away, after a reaction delay
            for (int i = 0; i < noises.Length; i++)
            {
                var n = noises[i];
                if (n.Loud <= 0f || n.Seq <= p.NoiseSeen) continue;
                p.NoiseSeen = Mathf.Max(p.NoiseSeen, n.Seq);
                float d = Vector3.Distance(n.Pos, pos);
                if (d > 8f + 32f * n.Loud) continue;
                p.React = 0.08f + p.R() * 0.35f + d * 0.006f;
                p.ReactStrength = Mathf.Clamp01(n.Loud * (1.2f - d / (10f * Mathf.Max(0.3f, n.Loud))));
                p.EventPos = n.Pos + Vector3.up * 0.8f;
            }
            if (p.React >= 0f)
            {
                p.React -= dt;
                if (p.React < 0f)
                {
                    if (p.ReactStrength > 0.15f) { view.Flinch(p.EventPos, p.ReactStrength); Startles++; }
                    p.TargetKind = 4; p.Attn = 2.5f + p.R() * 2.5f; p.Cool = 0f;
                }
            }

            // ---- walking side by side with someone going the same way: in step, chatting
            p.Partner = p.Walking ? WalkPartner(id, p) : -1;
            if (p.Partner >= 0 && people.TryGetValue(p.Partner, out var mate))
            {
                if (view.Animator != null) view.Animator.NudgePhase(mate.PhaseNow, 1.2f, dt);
                bool speaking = Speaker(id, p.Partner);
                view.SetSpeaking(speaking);
                view.WalkTalk = Mathf.MoveTowards(view.WalkTalk, 1f, dt);
                if (p.TargetKind == 0 && p.Cool <= 0f && p.R() < dt * 0.6f) { p.TargetKind = 3; p.Attn = 1.2f + p.R() * 1.5f; }
            }
            else if (view.WalkTalk > 0f) view.WalkTalk = Mathf.MoveTowards(view.WalkTalk, 0f, dt * 2f);

            // ---- attention
            p.Attn -= dt; p.Cool -= dt;
            Vector3? target = null;
            if (p.TargetKind == 1 && p.Attn > 0f) target = player;
            else if (p.TargetKind == 2 && p.Attn > 0f && p.CarIndex >= 0 && p.CarIndex < cars.Count) target = cars[p.CarIndex].pos + Vector3.up * 0.9f;
            else if (p.TargetKind == 4 && p.Attn > 0f) target = p.EventPos;
            else if (p.TargetKind == 3)
            {
                var partner = p.Partner >= 0 && people.TryGetValue(p.Partner, out var wp) ? wp : Partner(id, p);
                if (partner != null && (p.Idle == IdleActivity.Talking || p.Partner >= 0) && (p.Partner < 0 || p.Attn > 0f)) target = partner.Pos + Vector3.up * 1.6f;
                else p.TargetKind = 0;
            }
            else p.TargetKind = 0;

            if (p.TargetKind == 0 && p.Cool <= 0f)
            {
                // Something worth a look?
                var toPlayer = player - head;
                float dp = toPlayer.magnitude;
                bool inFront = Vector3.Dot(fwd, toPlayer.normalized) > -0.1f;
                if (playerOnFoot && dp < 7f && inFront && p.R() < dt * (motion == HumanMotion.Flee ? 6f : 1.5f))
                {
                    p.TargetKind = 1; p.Attn = 1.2f + p.R() * 2.8f;
                }
                else
                {
                    for (int i = 0; i < cars.Count; i++)
                    {
                        var c = cars[i];
                        var to = c.pos - pos;
                        if (to.sqrMagnitude > 14f * 14f || c.vel.sqrMagnitude < 36f) continue;
                        if (Vector3.Dot(fwd, to.normalized) < -0.3f) continue;
                        if (p.R() < dt * 2.5f) { p.TargetKind = 2; p.CarIndex = i; p.Attn = 1f + p.R() * 1.5f; break; }
                    }
                }
                if (p.TargetKind == 0 && p.Idle == IdleActivity.Talking && Partner(id, p) != null) p.TargetKind = 3;
            }
            if (p.TargetKind != 0 && p.Attn <= 0f && !(p.TargetKind == 3 && p.Partner < 0))
            {
                p.TargetKind = 0;
                p.Cool = 3f + p.R() * 6f;
            }
            // Standing talkers take turns too.
            if (p.Idle == IdleActivity.Talking)
            {
                int other = PartnerId(id, p);
                view.SetSpeaking(other < 0 || Speaker(id, other));
            }
            view.SetAttention(target);
        }

        /// <summary>Who speaks in a pair right now: turns of 2.5-5 s, the same answer from both sides.</summary>
        bool Speaker(int a, int b)
        {
            int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
            uint h = (uint)(lo * 73856093) ^ (uint)(hi * 19349663);
            float period = 2.5f + (h % 1000u) / 1000f * 2.5f;
            int turn = (int)((time + (h % 97u) * 0.13f) / period);
            bool loSpeaks = (turn & 1) == 0;
            return a == lo ? loSpeaks : !loSpeaks;
        }

        IdleActivity PickIdle(Person p, int id)
        {
            bool someone = Partner(id, p) != null;
            float r = p.R();
            if (someone && r < 0.6f) return IdleActivity.Talking;
            r = p.R();
            if (r < 0.3f) return IdleActivity.Phone;
            if (r < 0.5f) return IdleActivity.HandsInPockets;
            if (r < 0.65f) return IdleActivity.ArmsFolded;
            if (r < 0.82f) return IdleActivity.Leaning;
            return IdleActivity.LookAround;
        }

        Person Partner(int id, Person self)
        {
            foreach (var kv in people)
            {
                if (kv.Key == id || !kv.Value.Standing) continue;
                if ((kv.Value.Pos - self.Pos).sqrMagnitude < 2.5f * 2.5f) return kv.Value;
            }
            return null;
        }

        int PartnerId(int id, Person self)
        {
            foreach (var kv in people)
            {
                if (kv.Key == id || !kv.Value.Standing) continue;
                if ((kv.Value.Pos - self.Pos).sqrMagnitude < 2.5f * 2.5f) return kv.Key;
            }
            return -1;
        }

        /// <summary>Someone walking within ~1.8 m beside us, the same way.</summary>
        int WalkPartner(int id, Person self)
        {
            int best = -1; float bestD = 1.8f * 1.8f;
            foreach (var kv in people)
            {
                var o = kv.Value;
                if (kv.Key == id || !o.Walking) continue;
                float d = (o.Pos - self.Pos).sqrMagnitude;
                if (d > bestD || Vector3.Dot(o.Fwd, self.Fwd) < 0.85f) continue;
                best = kv.Key; bestD = d;
            }
            return best;
        }

        /// <summary>Drop a person who left the street.</summary>
        public void Forget(int id) => people.Remove(id);
    }
}
