using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 10 tuning garage: the performance parts a car can carry. Each slot has a level, 0 = stock.</summary>
    public enum PerfSlot
    {
        Intake, Exhaust, Ecu, ForcedInduction, Gearbox, Suspension, Brakes, Differential, WeightReduction, Nitro, AngleKit,
    }

    /// <summary>One level of one part: an invented name, the price and a plain-words effect.</summary>
    public readonly struct PartLevel
    {
        public readonly string Name;
        public readonly int Price;
        public readonly string Effect;
        public PartLevel(string name, int price, string effect) { Name = name; Price = price; Effect = effect; }
    }

    /// <summary>The tuning garage's parts list (invented part names; no real makers). Prices are for a ¢10,000 car
    /// and scale gently with the car's value (<see cref="Tuning.PriceFactor"/>).</summary>
    public static class PerfParts
    {
        public static readonly PerfSlot[] Slots = (PerfSlot[])Enum.GetValues(typeof(PerfSlot));

        static readonly Dictionary<PerfSlot, PartLevel[]> levels = new Dictionary<PerfSlot, PartLevel[]>
        {
            [PerfSlot.Intake] = new[]
            {
                new PartLevel("Stock airbox", 0, "As it left the factory"),
                new PartLevel("Cold-air intake", 450, "+3% power"),
                new PartLevel("Velocity stacks", 900, "+6% power"),
                new PartLevel("Ram-air plenum", 1600, "+9% power"),
            },
            [PerfSlot.Exhaust] = new[]
            {
                new PartLevel("Stock exhaust", 0, "Quiet and legal"),
                new PartLevel("Cat-back exhaust", 500, "+3% power, a deeper note"),
                new PartLevel("Tuned headers", 1100, "+6% power"),
                new PartLevel("Full straight-through", 1900, "+9% power, loud"),
            },
            [PerfSlot.Ecu] = new[]
            {
                new PartLevel("Factory map", 0, "Mild and smooth"),
                new PartLevel("Street remap", 700, "+4% power"),
                new PartLevel("Track remap", 1400, "+8% power, +1% top speed"),
                new PartLevel("Standalone ECU", 2600, "+12% power, +2% top speed"),
            },
            [PerfSlot.ForcedInduction] = new[]
            {
                new PartLevel("None (stock)", 0, "Whatever the car came with"),
                new PartLevel("Street turbo kit", 3200, "+12% power"),
                new PartLevel("Big single turbo", 6200, "+24% power"),
                new PartLevel("Twin-charger kit", 10500, "+38% power"),
            },
            [PerfSlot.Gearbox] = new[]
            {
                new PartLevel("Stock gearbox", 0, "Factory ratios"),
                new PartLevel("Short-shift kit", 800, "+2% top speed, quicker shifts"),
                new PartLevel("Close-ratio box", 2200, "+4% top speed, unlocks the final-drive slider"),
                new PartLevel("Sequential box", 4800, "+7% top speed, final-drive slider"),
            },
            [PerfSlot.Suspension] = new[]
            {
                new PartLevel("Stock springs", 0, "Soft and comfy"),
                new PartLevel("Lowering springs", 900, "+3% grip, sits lower"),
                new PartLevel("Sport dampers", 1800, "+6% grip"),
                new PartLevel("Adjustable coilovers", 3400, "+8% grip, unlocks stiffness and ride height"),
            },
            [PerfSlot.Brakes] = new[]
            {
                new PartLevel("Stock brakes", 0, "Fine for the school run"),
                new PartLevel("Sport pads and lines", 600, "+12% stopping"),
                new PartLevel("Four-piston kit", 1700, "+24% stopping"),
                new PartLevel("Six-piston big brake kit", 3600, "+36% stopping"),
            },
            [PerfSlot.Differential] = new[]
            {
                new PartLevel("Stock differential", 0, "Mostly open"),
                new PartLevel("Limited-slip diff", 1500, "Puts power down out of corners"),
                new PartLevel("Adjustable plate diff", 3200, "Unlocks the diff-lock slider (grip or slide)"),
            },
            [PerfSlot.WeightReduction] = new[]
            {
                new PartLevel("Full interior", 0, "Every comfort"),
                new PartLevel("Lightweight seats", 700, "-4% weight"),
                new PartLevel("Stripped interior", 1600, "-8% weight"),
                new PartLevel("Carbon panels", 4400, "-14% weight"),
            },
            [PerfSlot.Nitro] = new[]
            {
                new PartLevel("Stock bottle", 0, "One small shot"),
                new PartLevel("Twin bottles", 900, "+25% nitro"),
                new PartLevel("Big tank", 1900, "+50% nitro"),
                new PartLevel("Race tank", 3600, "Double nitro"),
            },
            [PerfSlot.AngleKit] = new[]
            {
                new PartLevel("Stock steering", 0, "Normal lock"),
                new PartLevel("Steering knuckles", 800, "Steering lock up to +25%"),
                new PartLevel("Full angle kit", 2100, "Steering lock up to +50% (drift)"),
            },
        };

        public static PartLevel[] Levels(PerfSlot s) => levels[s];
        public static int MaxLevel(PerfSlot s) => levels[s].Length - 1;

        public static string Label(PerfSlot s)
        {
            switch (s)
            {
                case PerfSlot.Ecu: return "ECU";
                case PerfSlot.ForcedInduction: return "Forced induction";
                case PerfSlot.WeightReduction: return "Weight reduction";
                case PerfSlot.AngleKit: return "Steering angle";
                default: return s.ToString();
            }
        }

        /// <summary>Tyre compounds: invented names, price, grip and how readily the car slides.</summary>
        public static string TyreName(TyreCompound t)
        {
            switch (t)
            {
                case TyreCompound.Sport: return "Sport radials";
                case TyreCompound.SemiSlick: return "Semi-slicks";
                case TyreCompound.Drift: return "Hard drift compound";
                case TyreCompound.AllTerrain: return "All-terrain";
                default: return "Street tyres";
            }
        }

        public static int TyrePrice(TyreCompound t) => t == TyreCompound.Street ? 300 : t == TyreCompound.Sport ? 700 : t == TyreCompound.SemiSlick ? 1500 : t == TyreCompound.Drift ? 600 : 800;
        public static double TyreGrip(TyreCompound t) => t == TyreCompound.Sport ? 1.08 : t == TyreCompound.SemiSlick ? 1.18 : t == TyreCompound.Drift ? 0.9 : t == TyreCompound.AllTerrain ? 0.96 : 1.0;
        public static readonly TyreCompound[] Tyres = { TyreCompound.Street, TyreCompound.Sport, TyreCompound.SemiSlick, TyreCompound.Drift, TyreCompound.AllTerrain };

        public const int DrivetrainSwapPrice = 9000;
    }

    /// <summary>The handling sliders on the setup screen (free to change at a tuning garage).
    /// Ranges are 0..1 / -1..1; some only move with the part that unlocks them.</summary>
    public struct SetupSliders : IEquatable<SetupSliders>
    {
        /// <summary>-1 all grip ... +1 all drift.</summary>
        public double DriftBias;
        /// <summary>Front share of braking 0.4 ... 0.8.</summary>
        public double BrakeBias;
        /// <summary>0 open ... 1 locked (needs the adjustable diff).</summary>
        public double DiffLock;
        /// <summary>0 soft ... 1 stiff (needs coilovers).</summary>
        public double Stiffness;
        /// <summary>0 slammed ... 1 lifted (needs coilovers).</summary>
        public double RideHeight;
        /// <summary>Steering lock multiplier 0.9 ... the angle kit's cap.</summary>
        public double SteerLock;
        /// <summary>-1 short (acceleration) ... +1 long (top speed); needs a close-ratio box.</summary>
        public double FinalDrive;

        public static SetupSliders Neutral => new SetupSliders { DriftBias = 0, BrakeBias = 0.6, DiffLock = 0.3, Stiffness = 0.5, RideHeight = 0.5, SteerLock = 1, FinalDrive = 0 };

        public bool Equals(SetupSliders o) => DriftBias == o.DriftBias && BrakeBias == o.BrakeBias && DiffLock == o.DiffLock && Stiffness == o.Stiffness
            && RideHeight == o.RideHeight && SteerLock == o.SteerLock && FinalDrive == o.FinalDrive;
        public override bool Equals(object obj) => obj is SetupSliders o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(DriftBias, BrakeBias, DiffLock, Stiffness, RideHeight, SteerLock, FinalDrive);
    }
}
