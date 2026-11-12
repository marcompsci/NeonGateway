using System;

namespace NeonCore
{
    // Minimal pieces of Swift Models/Mission.swift and Content/Missions.swift. MissionDef, objectives and
    // the mission runner are not ported yet.

    public readonly struct SpawnPoint : IEquatable<SpawnPoint>
    {
        public readonly Vec2 Position;
        /// <summary>Radians, 0 = +x, π/2 = north.</summary>
        public readonly double Heading;

        public SpawnPoint(Vec2 position, double heading)
        {
            Position = position;
            Heading = heading;
        }

        public bool Equals(SpawnPoint o) => Position == o.Position && Heading == o.Heading;
        public override bool Equals(object obj) => obj is SpawnPoint o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Position, Heading);
    }

    /// <summary>A job event that brings Harbor Patrol in hard (see `Pursuit.RaiseAlarm`).</summary>
    public readonly struct MissionAlarm : IEquatable<MissionAlarm>
    {
        /// <summary>The alarm goes off when this objective (0-based) is completed.</summary>
        public readonly int AfterObjective;
        /// <summary>Heat points added.</summary>
        public readonly double Heat;
        /// <summary>One line for the HUD while it happens.</summary>
        public readonly string Notice;

        public MissionAlarm(int afterObjective, double heat, string notice)
        {
            AfterObjective = afterObjective;
            Heat = heat;
            Notice = notice;
        }

        public bool Equals(MissionAlarm o) => AfterObjective == o.AfterObjective && Heat == o.Heat && Notice == o.Notice;
        public override bool Equals(object obj) => obj is MissionAlarm o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(AfterObjective, Heat, Notice);
    }

    /// <summary>Shared spawn points.</summary>
    public static class GameCoreSpawns
    {
        /// <summary>The road in front of the Safehouse garage, facing south toward the city.</summary>
        public static readonly SpawnPoint SafehouseRoad =
            new SpawnPoint(District.PortAuroraDocks.Center(new TileCoord(19, 18)), -Math.PI / 2);
    }
}
