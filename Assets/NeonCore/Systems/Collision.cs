using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Circle-vs-rectangle contact for the car against walls and blocks.</summary>
    public static class Collision
    {
        public readonly struct Result : IEquatable<Result>
        {
            public readonly VehicleState State;
            /// <summary>Speed lost into the wall this step (points/s). 0 = no contact.</summary>
            public readonly double ImpactSpeed;

            public Result(VehicleState state, double impactSpeed)
            {
                State = state;
                ImpactSpeed = impactSpeed;
            }

            public bool Hit => ImpactSpeed > 0;

            public bool Equals(Result o) => State == o.State && ImpactSpeed == o.ImpactSpeed;
            public override bool Equals(object obj) => obj is Result o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(State, ImpactSpeed);
        }

        /// <summary>Pushes the car out of every overlapping rect and reflects the velocity part that went
        /// into the wall, scaled by `restitution` (0 = stop dead, 1 = perfect bounce).</summary>
        public static Result Resolve(VehicleState state, double radius, IReadOnlyList<Rect> solids,
                                     double restitution = 0.35)
        {
            var s = state;
            double impact = 0;
            // An index loop: foreach over the interface would box an enumerator every call (round 8 allocation pass).
            for (int k = 0; k < solids.Count; k++)
            {
                var rect = solids[k];
                var closest = new Vec2(Math.Min(Math.Max(s.Position.X, rect.MinX), rect.MaxX),
                                       Math.Min(Math.Max(s.Position.Y, rect.MinY), rect.MaxY));
                var delta = s.Position - closest;
                double distance = delta.Length;
                if (!(distance < radius)) continue;

                if (distance == 0)
                {
                    // Centre is inside the rect: push out along the shortest side.
                    var pushes = new (double, Vec2)[]
                    {
                        (s.Position.X - rect.MinX, new Vec2(-1, 0)),
                        (rect.MaxX - s.Position.X, new Vec2(1, 0)),
                        (s.Position.Y - rect.MinY, new Vec2(0, -1)),
                        (rect.MaxY - s.Position.Y, new Vec2(0, 1)),
                    };
                    var best = pushes[0];
                    for (int i = 1; i < pushes.Length; i++) if (pushes[i].Item1 < best.Item1) best = pushes[i];
                    delta = best.Item2;
                    s.Position = s.Position + best.Item2 * (best.Item1 + radius);
                }
                else
                {
                    delta = delta * (1 / distance);
                    s.Position = closest + delta * radius;
                }

                double into = s.Velocity.Dot(delta);
                if (into < 0)
                {
                    s.Velocity = s.Velocity - delta * (into * (1 + restitution));
                    impact = Math.Max(impact, -into);
                }
            }
            return new Result(s, impact);
        }

        /// <summary>Pushes two cars apart if they overlap and trades the speed along the line between them.
        /// Returns the closing speed at contact (0 = not touching or moving apart).</summary>
        public static double Separate(ref VehicleState a, ref VehicleState b, double radius)
        {
            var delta = a.Position - b.Position;
            double distance = delta.Length;
            double minDistance = radius * 2;
            if (!(distance < minDistance)) return 0;
            if (distance < 0.001)
            {
                delta = new Vec2(1, 0);
                distance = 0.001;
            }
            var normal = delta * (1 / distance);
            double push = (minDistance - distance) / 2;
            a.Position = a.Position + normal * push;
            b.Position = b.Position - normal * push;
            double closing = (b.Velocity - a.Velocity).Dot(normal);
            if (!(closing > 0)) return 0;
            // Equal-mass bump with a little energy lost.
            double impulse = closing * 0.8;
            a.Velocity = a.Velocity + normal * impulse;
            b.Velocity = b.Velocity - normal * impulse;
            return closing;
        }

        /// <summary>The four walls around a rectangular arena, `thickness` points thick, outside `bounds`.</summary>
        public static List<Rect> Walls(Rect bounds, double thickness = 200)
        {
            return new List<Rect>
            {
                new Rect(bounds.MinX - thickness, bounds.MinY - thickness, bounds.Width + 2 * thickness, thickness),
                new Rect(bounds.MinX - thickness, bounds.MaxY, bounds.Width + 2 * thickness, thickness),
                new Rect(bounds.MinX - thickness, bounds.MinY, thickness, bounds.Height),
                new Rect(bounds.MaxX, bounds.MinY, thickness, bounds.Height),
            };
        }
    }

    /// <summary>Phase 2's empty practice lot (used by the collision tests).</summary>
    public sealed class TestLot
    {
        public readonly Rect Bounds;
        public readonly IReadOnlyList<Rect> Blocks;
        public readonly Vec2 Spawn;

        public TestLot(Rect bounds, IReadOnlyList<Rect> blocks, Vec2 spawn)
        {
            Bounds = bounds;
            Blocks = blocks;
            Spawn = spawn;
        }

        public static readonly TestLot Standard = new TestLot(
            new Rect(0, 0, 2048, 2432),
            new[]
            {
                new Rect(400, 620, 260, 140),
                new Rect(1388, 620, 260, 140),
                new Rect(894, 1086, 260, 260),
                new Rect(400, 1672, 260, 140),
                new Rect(1388, 1672, 260, 140),
            },
            new Vec2(1024, 300));

        public List<Rect> Solids
        {
            get
            {
                var all = Collision.Walls(Bounds);
                all.AddRange(Blocks);
                return all;
            }
        }
    }
}
