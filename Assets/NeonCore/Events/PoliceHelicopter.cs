using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum HeliEventKind { None, Arrived, Spotted, LostSight, Left }

    /// <summary>
    /// Round 8 (phase 21): Harbor Patrol's helicopter. It comes out at five stars, flies to where the player was last
    /// seen and circles it, sweeping a searchlight. The light swings across the ground at about 22 m/s (a car flat out can
    /// outrun it); while it is on the player and nothing is overhead the helicopter sees them and tells the
    /// patrols. Cover breaks its line of sight: the Ember Hill tunnel, the parking garages and the dense trees of the
    /// hill parks. It goes home when the heat drops to three stars or fewer. Pure rules on plain inputs; no allocation.
    /// </summary>
    public sealed class PoliceHelicopter
    {
        public const int ArriveStars = 5, LeaveStars = 3;
        const double M = CityWeather.PointsPerMetre;
        public const double Altitude = 48;               // metres
        public const double OrbitRadius = 38 * M;
        public const double Speed = 34 * M;              // flying
        public const double SpotSpeed = 22 * M;          // the light swinging across the ground
        public const double SpotRadius = 7 * M;          // the lit circle
        public const double SearchRadius = 26 * M;       // the sweep around the last sighting
        public const double ChaseRadius = 60 * M;        // the light swings onto anyone this close to it
        public const double SpawnDistance = 320 * M, LeaveDistance = 420 * M;

        public bool Active { get; private set; }
        public bool Leaving { get; private set; }
        public Vec2 Position;
        public double Heading;
        /// <summary>Where the searchlight hits the ground.</summary>
        public Vec2 Spot;
        public Vec2 LastSeen;
        /// <summary>It can see the player this step.</summary>
        public bool Sees { get; private set; }
        public double SinceSeen { get; private set; }
        public int Arrivals { get; private set; }
        double orbit, sweep, leaveT;

        /// <summary>Under something the helicopter can't see through: the Ember Hill tunnel, a parking garage (a Hideout
        /// zone) or the trees of Lantern Heights Park and Ember Hill park (and any forest).</summary>
        public static bool Covered(District d, Vec2 p)
        {
            if (Round7Places.InTunnel(p)) return true;
            foreach (var z in d.Zones.Values) if (z.Kind == ZoneKind.Hideout && z.Rect.Contains(p)) return true;
            if (d.Tile(p) == TileKind.Forest) return true;
            for (int i = 0; i < TreeCover.Length; i++)
            {
                var (c0, c1, r0, r1) = TreeCover[i];
                if (EventPlaces.In(p, c0, c1, r0, r1)) return true;
            }
            return false;
        }

        /// <summary>The hill parks' groves (continuous columns/rows).</summary>
        public static readonly (double c0, double c1, double r0, double r1)[] TreeCover = { (21, 25, 4, 8), (61, 65, 4, 8) };

        public void Reset()
        {
            Active = Leaving = Sees = false;
            SinceSeen = 0;
        }

        /// <summary>One step. `stars` is the heat; `covered` is `Covered(d, player)`. Returns what changed.</summary>
        public HeliEventKind Step(Vec2 player, int stars, bool covered, double dt)
        {
            if (!Active)
            {
                if (stars < ArriveStars) return HeliEventKind.None;
                Active = true;
                Leaving = false;
                Arrivals++;
                LastSeen = player;
                // In from the bay side (south-east of the player), already at altitude.
                Position = player + new Vec2(0.6, -0.8) * SpawnDistance;
                Spot = player + new Vec2(0.6, -0.8) * (SearchRadius * 2);
                orbit = Math.Atan2(Position.Y - player.Y, Position.X - player.X);
                SinceSeen = 0;
                Sees = false;
                return HeliEventKind.Arrived;
            }

            if (Leaving)
            {
                leaveT += dt;
                var away = Position - LastSeen;
                double l = away.Length;
                var dir = l > 1e-6 ? away * (1 / l) : new Vec2(0, -1);
                Position += dir * Speed * dt;
                Heading = Math.Atan2(dir.Y, dir.X);
                Spot = Position;
                Sees = false;
                if (l > LeaveDistance || leaveT > 14) { Active = false; Leaving = false; return HeliEventKind.Left; }
                return HeliEventKind.None;
            }
            if (stars <= LeaveStars)
            {
                Leaving = true;
                leaveT = 0;
                bool was = Sees;
                Sees = false;
                return was ? HeliEventKind.LostSight : HeliEventKind.None;
            }

            // Fly the circle round the last sighting.
            orbit += dt * (Speed * 0.55 / OrbitRadius);
            var want = LastSeen + new Vec2(Math.Cos(orbit), Math.Sin(orbit)) * OrbitRadius;
            var to = want - Position;
            double dist = to.Length;
            if (dist > 1e-6)
            {
                double step = Math.Min(dist, Speed * dt);
                Position += to * (step / dist);
                Heading = Math.Atan2(to.Y, to.X);
            }

            // The light: on the player while it can see them, else sweeping round the last sighting.
            bool inRange = (player - LastSeen).Length < SearchRadius * 2.2 && (player - Position).Length < 160 * M;
            Vec2 aim;
            if (!covered && inRange && (Sees || (Spot - player).Length < ChaseRadius)) aim = player;
            else
            {
                sweep += dt * 0.9;
                aim = LastSeen + new Vec2(Math.Cos(sweep) * SearchRadius, Math.Sin(sweep * 1.37) * SearchRadius * 0.7);
            }
            var ds = aim - Spot;
            double dl = ds.Length;
            if (dl > 1e-6) Spot += ds * (Math.Min(dl, SpotSpeed * dt) / dl);

            bool was2 = Sees;
            Sees = !covered && inRange && (Spot - player).Length <= SpotRadius * 1.6;
            if (Sees) { LastSeen = player; SinceSeen = 0; }
            else SinceSeen += dt;
            if (Sees && !was2) return HeliEventKind.Spotted;
            if (!Sees && was2) return HeliEventKind.LostSight;
            return HeliEventKind.None;
        }
    }
}
