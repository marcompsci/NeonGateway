using System;

namespace NeonCore
{
    // Minimal pieces of Swift Online/NetProtocol.swift that City needs. Messages, codecs and remote
    // tracks are not ported yet.

    /// <summary>A gun lying in the street that came from another player.</summary>
    public struct NetDrop : IEquatable<NetDrop>
    {
        public string Id;
        /// <summary>Who dropped it (and decides who gets it).</summary>
        public string Owner;
        public WeaponID Weapon;
        public int Ammo;
        public double X;
        public double Y;

        public NetDrop(string id, string owner, WeaponID weapon, int ammo, double x, double y)
        {
            Id = id;
            Owner = owner;
            Weapon = weapon;
            Ammo = ammo;
            X = x;
            Y = y;
        }

        public bool Equals(NetDrop o) =>
            Id == o.Id && Owner == o.Owner && Weapon == o.Weapon && Ammo == o.Ammo && X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is NetDrop o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, Owner, Weapon, Ammo, X, Y);
    }

    /// <summary>PvP tuning.</summary>
    public static class PvP
    {
        public const int MaxPlayers = 4;
        /// <summary>Health lost per point of weapon damage.</summary>
        public const int HealthPerDamage = 12;
        /// <summary>A hit is ignored if the shooter was further than this from the target (range + lag slack).</summary>
        public const double RangeSlack = 160.0;
        public const double SnapshotsPerSecond = 10.0;
        public const double InterpolationDelay = 0.15;
        public const double Timeout = 6.0;

        /// <summary>Whether a reported hit is believable from where the shooter and target are.</summary>
        public static bool Plausible(Vec2 shooter, Vec2 target, WeaponID? weapon, int damage)
        {
            double reach = weapon?.Spec().Range ?? 80;
            int strongest = weapon is WeaponID w ? w.Spec().Damage * 2 : City.RunOverDamage;
            return (shooter - target).Length <= reach + RangeSlack && damage > 0 && damage <= strongest;
        }

        public static double Health(int damage) => Math.Max(0, damage) * HealthPerDamage;
    }
}
