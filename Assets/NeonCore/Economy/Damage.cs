using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>One dent: a point on the car in car-local metres (x right, y up, z forward) and how deep it is (m).</summary>
    public struct Dent : IEquatable<Dent>
    {
        public double X, Y, Z, Depth;
        public Dent(double x, double y, double z, double depth) { X = x; Y = y; Z = z; Depth = depth; }
        public bool Equals(Dent o) => X == o.X && Y == o.Y && Z == o.Z && Depth == o.Depth;
        public override bool Equals(object obj) => obj is Dent o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z, Depth);
    }

    /// <summary>
    /// How battered a car looks and how close it is to wrecked (Unity build). Hull points mirror
    /// `CityVehicle.Damage`; dents and broken lamps are what the 3D car shows. Kept on the player's own cars.
    /// </summary>
    public sealed class DamageState
    {
        public const int MaxDents = 10;
        /// <summary>Dents closer than this (m) merge into one deeper dent.</summary>
        public const double MergeDistance = 0.55;
        public const double MaxDepth = 0.16;
        /// <summary>Hits at least this hard (0...1) can break the lamp nearest the impact.</summary>
        public const double LampBreakStrength = 0.35;

        [Flags] public enum Lamp { None = 0, HeadLeft = 1, HeadRight = 2, TailLeft = 4, TailRight = 8 }

        public int Hull;
        public List<Dent> Dents = new List<Dent>();
        public Lamp Broken;

        public DamageState Clone() => new DamageState { Hull = Hull, Dents = new List<Dent>(Dents), Broken = Broken };

        public bool IsClear => Hull == 0 && Dents.Count == 0 && Broken == Lamp.None;

        /// <summary>A hit at a car-local point. `strength` 0...1; `halfLength` is half the car's length (m).
        /// Returns true if a lamp broke.</summary>
        public bool AddImpact(double x, double y, double z, double strength, double halfLength)
        {
            strength = Math.Min(1, Math.Max(0, strength));
            if (strength < 0.05) return false;
            double depth = MaxDepth * (0.25 + 0.75 * strength);
            int near = -1;
            double nearD = MergeDistance;
            for (int i = 0; i < Dents.Count; i++)
            {
                var d = Dents[i];
                double dist = Math.Sqrt((d.X - x) * (d.X - x) + (d.Y - y) * (d.Y - y) + (d.Z - z) * (d.Z - z));
                if (dist < nearD) { nearD = dist; near = i; }
            }
            if (near >= 0)
            {
                var d = Dents[near];
                d.Depth = Math.Min(MaxDepth * 1.6, d.Depth + depth * 0.5);
                Dents[near] = d;
            }
            else
            {
                if (Dents.Count >= MaxDents)
                {
                    // Keep the deepest ones.
                    int shallow = 0;
                    for (int i = 1; i < Dents.Count; i++) if (Dents[i].Depth < Dents[shallow].Depth) shallow = i;
                    if (Dents[shallow].Depth > depth) return BreakLamp(x, z, strength, halfLength);
                    Dents.RemoveAt(shallow);
                }
                Dents.Add(new Dent(x, y, z, depth));
            }
            return BreakLamp(x, z, strength, halfLength);
        }

        bool BreakLamp(double x, double z, double strength, double halfLength)
        {
            if (strength < LampBreakStrength || Math.Abs(z) < halfLength * 0.45) return false;
            Lamp lamp = z > 0 ? (x < 0 ? Lamp.HeadLeft : Lamp.HeadRight) : (x < 0 ? Lamp.TailLeft : Lamp.TailRight);
            if ((Broken & lamp) != 0) return false;
            Broken |= lamp;
            return true;
        }

        /// <summary>0 (new) ... 1 (about to be wrecked).</summary>
        public double Severity(int maxIntegrity) => maxIntegrity <= 0 ? 0 : Math.Min(1, (double)Hull / maxIntegrity);
        /// <summary>The hood smokes from half way to wrecked.</summary>
        public bool Smoking(int maxIntegrity) => Severity(maxIntegrity) >= 0.5;
        /// <summary>Sparks fly from the underside near the end (no fire).</summary>
        public bool Sparking(int maxIntegrity) => Severity(maxIntegrity) >= 0.75;
    }

    /// <summary>The garage's collision repair: hull, dents and lamps, for credits.</summary>
    public static class CollisionRepair
    {
        public const int CallOut = 60;
        public const int PerHullPoint = 140;
        public const int PerLamp = 45;
        /// <summary>Panel beating, per metre of dent depth.</summary>
        public const int PerDentMetre = 900;

        static int Lamps(DamageState.Lamp l)
        {
            int n = 0;
            for (int b = (int)l; b != 0; b &= b - 1) n++;
            return n;
        }

        /// <summary>0 when there's nothing to fix. Rounded to tens.</summary>
        public static int Cost(DamageState d)
        {
            if (d == null || d.IsClear) return 0;
            double depth = 0;
            foreach (var dent in d.Dents) depth += dent.Depth;
            double raw = CallOut + d.Hull * PerHullPoint + Lamps(d.Broken) * PerLamp + depth * PerDentMetre;
            return (int)Math.Round(raw / 10, MidpointRounding.AwayFromZero) * 10;
        }

        public enum Refusal { NoSuchCar, NothingToFix, NotEnoughCredits }

        public static Refusal? Repair(PlayerProgress p, int slot, double now = 0)
        {
            if (slot < 0 || slot >= p.Garage.Count) return Refusal.NoSuchCar;
            var car = p.Garage[slot];
            int cost = Cost(car.Damage);
            if (cost <= 0) return Refusal.NothingToFix;
            if (p.Credits < cost) return Refusal.NotEnoughCredits;
            p.Credits -= cost;
            p.Books.Record(-cost, LedgerCategory.Upgrades, $"Collision repair on the {car.Model.Spec().DisplayName}", now);
            car.Damage = null;
            p.Career.Repairs += 1;
            return null;
        }
    }
}
