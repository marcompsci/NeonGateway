using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    // Minimal pieces of Swift Economy/Creative.swift (PaintDesign) and Content/Mechanic.swift (CarWear)
    // that City needs. Templates, the body shop and the mechanic's quotes are not ported yet.

    /// <summary>A car paint design: a 12 × 20 pixel grid laid over any car's body. Cell 0 keeps the
    /// car's own colour; 1...`ColorCount` are palette colours.</summary>
    public sealed class PaintDesign : IEquatable<PaintDesign>
    {
        public const int Width = 12;
        public const int Height = 20;
        public const int ColorCount = 11;

        public string Id;
        public string Name;
        public string Creator;
        /// <summary>Row-major, top (the car's nose) first, `Width * Height` cells.</summary>
        public byte[] Cells;
        /// <summary>Asking price in the body shop.</summary>
        public int Price;

        public PaintDesign(string id, string name, string creator, byte[] cells, int price)
        {
            Id = id;
            Name = name;
            Creator = creator;
            Cells = cells;
            Price = price;
        }

        public PaintDesign Clone() => new PaintDesign(Id, Name, Creator, (byte[])Cells.Clone(), Price);

        public static byte[] Blank => new byte[Width * Height];

        public byte Cell(int col, int row)
        {
            if (col < 0 || col >= Width || row < 0 || row >= Height) return 0;
            return Cells[row * Width + col];
        }

        /// <summary>The design's colour at a point on a car, both as 0...1 fractions (0,0 = nose-left).</summary>
        public byte Sample(double u, double v)
        {
            int col = Math.Min(Width - 1, Math.Max(0, (int)(u * Width)));
            int row = Math.Min(Height - 1, Math.Max(0, (int)(v * Height)));
            return Cell(col, row);
        }

        public bool IsValid => Cells.Length == Width * Height && Cells.All(c => c <= ColorCount);

        public bool Equals(PaintDesign o) =>
            o != null && Id == o.Id && Name == o.Name && Creator == o.Creator && Price == o.Price
            && Cells.SequenceEqual(o.Cells);
        public override bool Equals(object obj) => obj is PaintDesign o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, Name, Price);
    }

    /// <summary>The parts the mechanic checks.</summary>
    public enum CarPart { Oil, Tires, Brakes, Engine, Suspension, Body }

    public static class CarPartExtensions
    {
        /// <summary>Swift raw value, used as the wear key.</summary>
        public static string RawValue(this CarPart p)
        {
            switch (p)
            {
                case CarPart.Oil: return "oil";
                case CarPart.Tires: return "tires";
                case CarPart.Brakes: return "brakes";
                case CarPart.Engine: return "engine";
                case CarPart.Suspension: return "suspension";
                default: return "body";
            }
        }
    }

    /// <summary>Wear on each part: 0 = new, 1 = worn out.</summary>
    public sealed class CarWear : IEquatable<CarWear>
    {
        public Dictionary<string, double> Parts = new Dictionary<string, double>();

        public CarWear Clone() => new CarWear { Parts = new Dictionary<string, double>(Parts) };

        public double Wear(CarPart part) => Parts.TryGetValue(part.RawValue(), out var w) ? w : 0;

        /// <summary>After a drive: distance in points, knocks taken in this car, drift seconds.</summary>
        public void Add(double driven, int knocks, double drifting = 0)
        {
            double km = driven / 12_800;   // points per km
            void Bump(CarPart part, double amount) => Parts[part.RawValue()] = Math.Min(1, Wear(part) + amount);
            Bump(CarPart.Oil, km * 0.06);
            Bump(CarPart.Tires, km * 0.035 + drifting * 0.004);
            Bump(CarPart.Brakes, km * 0.03);
            Bump(CarPart.Engine, km * 0.012 + Wear(CarPart.Oil) * km * 0.03);   // dirty oil wears the engine faster
            Bump(CarPart.Suspension, km * 0.015 + knocks * 0.02);
            Bump(CarPart.Body, knocks * 0.05);
            // Road grime: about 20 km from clean to filthy.
            Dirt = Math.Min(1, Dirt + km * 0.05 + knocks * 0.01);
        }

        /// <summary>How dirty the car is: 0 = just washed, 1 = filthy. Kept with the parts.</summary>
        public double Dirt
        {
            get => Parts.TryGetValue("dirt", out var d) ? d : 0;
            set
            {
                if (value > 0.001) Parts["dirt"] = Math.Min(1, value);
                else Parts.Remove("dirt");
            }
        }

        public void Fix(CarPart part) => Parts.Remove(part.RawValue());

        /// <summary>How worn parts change the way the car drives (applied on top of upgrades).</summary>
        public VehicleSpec Apply(VehicleSpec spec)
        {
            var s = spec;
            s.MaxSpeed *= 1 - 0.12 * Wear(CarPart.Engine) - 0.04 * Wear(CarPart.Oil);
            s.Acceleration *= 1 - 0.18 * Wear(CarPart.Engine) - 0.06 * Wear(CarPart.Oil);
            s.BrakeForce *= 1 - 0.3 * Wear(CarPart.Brakes);
            s.LateralRetention = Math.Min(0.95, s.LateralRetention + 0.12 * Wear(CarPart.Tires) + 0.06 * Wear(CarPart.Suspension));
            s.TurnRate *= 1 - 0.1 * Wear(CarPart.Suspension);
            s.MaxIntegrity = Math.Max(2, s.MaxIntegrity
                - (int)Math.Round(s.MaxIntegrity * 0.4 * Wear(CarPart.Body), MidpointRounding.AwayFromZero));
            return s;
        }

        public bool Equals(CarWear o) =>
            o != null && Parts.Count == o.Parts.Count && Parts.All(kv => o.Parts.TryGetValue(kv.Key, out var v) && v == kv.Value);
        public override bool Equals(object obj) => obj is CarWear o && Equals(o);
        public override int GetHashCode() => Parts.Count;
    }
}
