using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Street life for the crowd's HumanViews (presentation only; the simulation still decides
    /// where people go). Each frame Bootstrap tells it where the player and the cars are, then
    /// hands it every pedestrian after posing them:
    ///   attention  people glance at the player when he comes close in front of them, follow a
    ///              fast car going past, look at whoever they are talking to; they hold a look for
    ///              a few seconds and then lose interest for a while (no crowd of staring heads).
    ///   idles      when someone stands still they pick something to do - check their phone,
    ///              fold their arms, hands in pockets, talk with gestures (when someone else is
    ///              standing near), a hip-shot lean, look around - and change it now and then.
    /// Deterministic per person (seeded by id).
    /// </summary>
    public sealed class CrowdDirector
    {
        sealed class Person
        {
            public uint Rng;
            public float Still, NextIdle, Attn, Cool, Seen;
            public IdleActivity Idle;
            public int TargetKind;          // 0 none, 1 player, 2 car, 3 partner
            public int CarIndex = -1;
            public Vector3 Pos;
            public bool Standing;

            public float R() { Rng ^= Rng << 13; Rng ^= Rng >> 17; Rng ^= Rng << 5; return (Rng & 0xFFFFFF) / 16777216f; }
        }

        readonly Dictionary<int, Person> people = new Dictionary<int, Person>();
        readonly List<(Vector3 pos, Vector3 vel)> cars = new List<(Vector3, Vector3)>();
        Vector3 player;
        bool playerOnFoot;
        float time;

        /// <summary>Call once per frame before Drive: the player's head-height point and the cars (position, velocity m/s).</summary>
        public void Begin(Vector3 playerPosition, bool onFoot, IEnumerable<(Vector3 pos, Vector3 vel)> vehicles, float dt)
        {
            time += dt;
            player = playerPosition;
            playerOnFoot = onFoot;
            cars.Clear();
            if (vehicles != null) cars.AddRange(vehicles);
        }

        /// <summary>Choose and apply this person's attention and idle activity. `speed` m/s on the ground.</summary>
        public void Drive(int id, HumanView view, float speed, HumanMotion motion, float dt)
        {
            if (view == null) return;
            if (!people.TryGetValue(id, out var p))
            {
                p = new Person { Rng = (uint)(id * 2654435761u) | 1u };
                p.Cool = p.R() * 3f;
                people[id] = p;
            }
            var pos = view.Root.transform.position;
            p.Pos = pos;
            var fwd = view.Root.transform.forward;
            var head = pos + Vector3.up * 1.62f * view.Root.transform.localScale.y;

            // ---- idles
            bool still = speed < 0.2f && (motion == HumanMotion.Stand || motion == HumanMotion.Walk);
            p.Still = still ? p.Still + dt : 0f;
            p.Standing = p.Still > 0.6f;
            if (!p.Standing) { if (p.Idle != IdleActivity.None) { p.Idle = IdleActivity.None; view.SetIdle(IdleActivity.None); } }
            else if (p.Idle == IdleActivity.None || time > p.NextIdle)
            {
                p.Idle = PickIdle(p, id);
                p.NextIdle = time + 8f + p.R() * 12f;
                view.SetIdle(p.Idle);
            }

            // ---- attention
            if (motion == HumanMotion.Down) { p.TargetKind = 0; view.SetAttention(null); return; }
            p.Attn -= dt; p.Cool -= dt;
            Vector3? target = null;
            if (p.TargetKind == 1 && p.Attn > 0f) target = player;
            else if (p.TargetKind == 2 && p.Attn > 0f && p.CarIndex >= 0 && p.CarIndex < cars.Count) target = cars[p.CarIndex].pos + Vector3.up * 0.9f;
            else if (p.TargetKind == 3)
            {
                var partner = Partner(id, p);
                if (p.Idle == IdleActivity.Talking && partner != null) target = partner.Pos + Vector3.up * 1.6f;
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
            if (p.TargetKind != 0 && p.Attn <= 0f && p.TargetKind != 3)
            {
                p.TargetKind = 0;
                p.Cool = 3f + p.R() * 6f;
            }
            view.SetAttention(target);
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

        /// <summary>Drop a person who left the street.</summary>
        public void Forget(int id) => people.Remove(id);
    }
}
