using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 10: everything the garages did to one owned car - performance parts, the handling setup and the
    /// looks. A new build is the factory car (<see cref="Tuning.Setup"/> returns HandlingSetup.Stock).</summary>
    public sealed class CarBuild
    {
        public readonly int[] Levels = new int[PerfParts.Slots.Length];
        public TyreCompound Tyres = TyreCompound.Street;
        /// <summary>Null keeps the car's own drivetrain.</summary>
        public Drivetrain? Swap;
        public SetupSliders Setup = SetupSliders.Neutral;
        public CarLook Look = new CarLook();

        public int Level(PerfSlot s) => Levels[(int)s];

        public CarBuild Clone()
        {
            var c = new CarBuild { Tyres = Tyres, Swap = Swap, Setup = Setup, Look = Look.Clone() };
            Array.Copy(Levels, c.Levels, Levels.Length);
            return c;
        }

        public bool IsStockPerformance
        {
            get
            {
                foreach (var l in Levels) if (l != 0) return false;
                return Tyres == TyreCompound.Street && Swap == null && Setup.Equals(SetupSliders.Neutral);
            }
        }

        public Dictionary<string, object> Encode()
        {
            var lv = new List<object>();
            foreach (var l in Levels) lv.Add((long)l);
            var d = new Dictionary<string, object>
            {
                ["parts"] = lv, ["tyres"] = (long)Tyres,
                ["setup"] = new List<object> { Setup.DriftBias, Setup.BrakeBias, Setup.DiffLock, Setup.Stiffness, Setup.RideHeight, Setup.SteerLock, Setup.FinalDrive },
                ["look"] = EncodeLook(Look),
            };
            if (Swap is Drivetrain dt) d["swap"] = (long)dt;
            return d;
        }

        public static CarBuild Decode(Dictionary<string, object> d)
        {
            var b = new CarBuild();
            if (d == null) return b;
            if (d.TryGetValue("parts", out var pv) && pv is List<object> parts)
                for (int i = 0; i < parts.Count && i < b.Levels.Length; i++)
                    b.Levels[i] = Math.Max(0, Math.Min(PerfParts.MaxLevel((PerfSlot)i), (int)Num(parts[i], 0)));
            int t = (int)Num(d.TryGetValue("tyres", out var tv) ? tv : null, 0);
            b.Tyres = Enum.IsDefined(typeof(TyreCompound), t) ? (TyreCompound)t : TyreCompound.Street;
            if (d.TryGetValue("swap", out var sv) && sv != null)
            {
                int s = (int)Num(sv, -1);
                if (Enum.IsDefined(typeof(Drivetrain), s)) b.Swap = (Drivetrain)s;
            }
            if (d.TryGetValue("setup", out var st) && st is List<object> l && l.Count >= 7)
                b.Setup = new SetupSliders
                {
                    DriftBias = Num(l[0], 0), BrakeBias = Num(l[1], 0.6), DiffLock = Num(l[2], 0.3), Stiffness = Num(l[3], 0.5),
                    RideHeight = Num(l[4], 0.5), SteerLock = Num(l[5], 1), FinalDrive = Num(l[6], 0),
                };
            b.Setup = Tuning.ClampSetup(b, b.Setup);
            if (d.TryGetValue("look", out var lk) && lk is Dictionary<string, object> look) b.Look = DecodeLook(look);
            return b;
        }

        static Dictionary<string, object> EncodeLook(CarLook k) => new Dictionary<string, object>
        {
            ["paint"] = (long)k.Paint, ["c1"] = (long)k.Primary, ["c2"] = (long)k.Secondary, ["tone"] = (long)k.Tone, ["rimc"] = (long)k.RimColour,
            ["cal"] = (long)k.Calipers, ["wrap"] = (long)k.Wrap, ["wrapc"] = (long)k.WrapColour, ["decal"] = (long)k.Decal,
            ["decalc"] = (long)k.DecalColour, ["num"] = (long)k.DecalNumber, ["kit"] = new List<object> { (long)k.FrontBumper, (long)k.SideSkirts, (long)k.Spoiler, (long)k.Hood, (long)k.Diffuser },
            ["wheel"] = new List<object> { (long)k.RimDesign, (long)k.RimSize, (long)k.RimOffset }, ["tint"] = (long)k.WindowTint,
            ["lamps"] = (long)k.LampTint, ["glow"] = (long)k.Underglow, ["plate"] = k.Plate ?? "", ["tip"] = (long)k.ExhaustTip,
        };

        static CarLook DecodeLook(Dictionary<string, object> d)
        {
            int I(string key, int def) => d.TryGetValue(key, out var v) ? (int)Num(v, def) : def;
            var k = new CarLook
            {
                Paint = (PaintType)I("paint", 0), Primary = I("c1", -1), Secondary = I("c2", 1), Tone = (TwoTone)I("tone", 0), RimColour = I("rimc", 0),
                Calipers = I("cal", -1), Wrap = (Livery)I("wrap", 0), WrapColour = I("wrapc", 2), Decal = (Decal)I("decal", 0),
                DecalColour = I("decalc", 7), DecalNumber = I("num", 7), WindowTint = I("tint", 0), LampTint = I("lamps", 0),
                Underglow = I("glow", -1), Plate = d.TryGetValue("plate", out var p) ? p as string ?? "" : "", ExhaustTip = I("tip", 0),
            };
            if (d.TryGetValue("kit", out var kv) && kv is List<object> kit && kit.Count >= 5)
            { k.FrontBumper = (int)Num(kit[0], 0); k.SideSkirts = (int)Num(kit[1], 0); k.Spoiler = (int)Num(kit[2], 0); k.Hood = (int)Num(kit[3], 0); k.Diffuser = (int)Num(kit[4], 0); }
            if (d.TryGetValue("wheel", out var wv) && wv is List<object> w && w.Count >= 3)
            { k.RimDesign = (int)Num(w[0], 0); k.RimSize = (int)Num(w[1], 0); k.RimOffset = (int)Num(w[2], 0); }
            k.Clamp();
            return k;
        }

        internal static double Num(object o, double def)
        {
            switch (o)
            {
                case long l: return l;
                case int i: return i;
                case double x: return double.IsNaN(x) || double.IsInfinity(x) ? def : x;
                default: return def;
            }
        }
    }

    /// <summary>A car's numbers as the tuning screen shows them (before/after).</summary>
    public readonly struct PerfStats
    {
        public readonly double TopKmh, ZeroTo100, Grip, BrakeMetres;
        public readonly int Rating;
        public PerfStats(double top, double zero, double grip, double brake, int rating) { TopKmh = top; ZeroTo100 = zero; Grip = grip; BrakeMetres = brake; Rating = rating; }
        /// <summary>Invented performance classes by rating.</summary>
        public string Class => Rating < 300 ? "D" : Rating < 400 ? "C" : Rating < 500 ? "B" : Rating < 600 ? "A" : Rating < 750 ? "S" : "X";
    }

    /// <summary>Round 10 tuning rules: parts and sliders → the driving model's <see cref="HandlingSetup"/>; prices;
    /// the performance rating and before/after stats. Pure functions; the garage state keeps the builds.</summary>
    public static class Tuning
    {
        static readonly double[] FiPower = { 0, 0.12, 0.24, 0.38 };
        static readonly double[] GearTop = { 0, 0.02, 0.04, 0.07 };
        static readonly double[] EcuTop = { 0, 0, 0.01, 0.02 };
        static readonly double[] SuspGrip = { 1, 1.03, 1.06, 1.08 };
        static readonly double[] MassOf = { 1, 0.96, 0.92, 0.86 };
        static readonly double[] NitroOf = { 1, 1.25, 1.5, 2 };
        static readonly double[] LockCap = { 1.0, 1.25, 1.5 };

        /// <summary>The drivetrain each car leaves the factory with.</summary>
        public static Drivetrain StockDrive(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Dorado: return Drivetrain.Front;
                case VehicleID.Summit: case VehicleID.Arc: case VehicleID.Tempesta: case VehicleID.Vierling: case VehicleID.Regent:
                case VehicleID.Raijin: case VehicleID.VoltaraIon: case VehicleID.VoltaraLumen: return Drivetrain.All;
                default: return Drivetrain.Rear;
            }
        }

        /// <summary>Drivetrain swaps: cars only (no bikes, vans or electrics, whose motors sit on the axles).</summary>
        public static bool CanSwap(VehicleID id) => !id.IsMotorcycle() && id != VehicleID.Ridgeback && id != VehicleID.Arc
            && id != VehicleID.VoltaraIon && id != VehicleID.VoltaraLumen && !id.IsService() && !id.IsTruck() && !id.IsAircraft();

        /// <summary>Bikes take engine, brakes, tyres, nitro and weight parts; not diffs, gearbox swaps or angle kits.</summary>
        public static bool Fits(VehicleID id, PerfSlot s) => !id.IsMotorcycle() || !(s == PerfSlot.Differential || s == PerfSlot.AngleKit);

        /// <summary>Price multiplier: parts for a supercar cost more than for a hatchback (0.8 ... 3).</summary>
        public static double PriceFactor(VehicleID id) => Math.Max(0.8, Math.Min(3.0, 0.8 + id.MarketValue() / 50000.0));

        public static int PartPrice(VehicleID id, PerfSlot s, int level)
        {
            if (level <= 0 || level > PerfParts.MaxLevel(s)) return 0;
            return Round10(PerfParts.Levels(s)[level].Price * PriceFactor(id));
        }

        public static int TyrePrice(VehicleID id, TyreCompound t) => Round10(PerfParts.TyrePrice(t) * PriceFactor(id));
        public static int SwapPrice(VehicleID id) => Round10(PerfParts.DrivetrainSwapPrice * PriceFactor(id));

        static int Round10(double v) => (int)Math.Round(v / 10, MidpointRounding.AwayFromZero) * 10;

        /// <summary>The sliders kept inside what the fitted parts allow.</summary>
        public static SetupSliders ClampSetup(CarBuild b, SetupSliders s)
        {
            s.DriftBias = Cl(s.DriftBias, -1, 1, 0);
            s.BrakeBias = Cl(s.BrakeBias, 0.4, 0.8, 0.6);
            s.DiffLock = b.Level(PerfSlot.Differential) >= 2 ? Cl(s.DiffLock, 0, 1, 0.3) : 0.3;
            bool coil = b.Level(PerfSlot.Suspension) >= 3;
            s.Stiffness = coil ? Cl(s.Stiffness, 0, 1, 0.5) : 0.5;
            s.RideHeight = coil ? Cl(s.RideHeight, 0, 1, 0.5) : 0.5;
            s.SteerLock = Cl(s.SteerLock, 0.9, LockCap[b.Level(PerfSlot.AngleKit)], 1);
            s.FinalDrive = b.Level(PerfSlot.Gearbox) >= 2 ? Cl(s.FinalDrive, -1, 1, 0) : 0;
            return s;
        }

        static double Cl(double v, double lo, double hi, double def) => double.IsNaN(v) ? def : Math.Max(lo, Math.Min(hi, v));

        /// <summary>What the driving model gets for this build (always valid; a new build is exactly Stock).</summary>
        public static HandlingSetup Setup(CarBuild b)
        {
            if (b == null) return HandlingSetup.Stock;
            var s = ClampSetup(b, b.Setup);
            var h = HandlingSetup.Stock;
            double fd = s.FinalDrive;
            h.Power = (1 + 0.03 * b.Level(PerfSlot.Intake)) * (1 + 0.03 * b.Level(PerfSlot.Exhaust)) * (1 + 0.04 * b.Level(PerfSlot.Ecu))
                      * (1 + FiPower[b.Level(PerfSlot.ForcedInduction)]) * (fd < 0 ? 1 - 0.07 * fd : 1 - 0.03 * fd);
            h.TopSpeed = (1 + EcuTop[b.Level(PerfSlot.Ecu)] + GearTop[b.Level(PerfSlot.Gearbox)]) * (fd > 0 ? 1 + 0.05 * fd : 1 + 0.03 * fd);
            h.Mass = MassOf[b.Level(PerfSlot.WeightReduction)];
            h.Grip = SuspGrip[b.Level(PerfSlot.Suspension)] * PerfParts.TyreGrip(b.Tyres);
            h.Brakes = 1 + 0.12 * b.Level(PerfSlot.Brakes);
            h.BrakeBias = s.BrakeBias;
            int diff = b.Level(PerfSlot.Differential);
            h.DiffLock = diff == 0 ? 0.3 : diff == 1 ? 0.55 : s.DiffLock;
            int susp = b.Level(PerfSlot.Suspension);
            h.Stiffness = susp == 0 ? 0.5 : susp == 1 ? 0.55 : susp == 2 ? 0.7 : s.Stiffness;
            h.RideHeight = susp == 0 ? 0.5 : susp == 1 ? 0.32 : susp == 2 ? 0.4 : s.RideHeight;
            h.DriftBias = Math.Max(-1, Math.Min(1, s.DriftBias + (b.Tyres == TyreCompound.Drift ? 0.3 : b.Tyres == TyreCompound.SemiSlick ? -0.15 : 0)));
            h.SteerLock = s.SteerLock;
            h.NitroTank = NitroOf[b.Level(PerfSlot.Nitro)];
            h.Tyres = b.Tyres;
            h.DriveOverride = b.Swap;
            // Keep it inside the contract's ranges whatever the parts add up to.
            h.Power = Math.Max(0.5, Math.Min(2.5, h.Power)); h.TopSpeed = Math.Max(0.7, Math.Min(1.5, h.TopSpeed));
            h.Grip = Math.Max(0.6, Math.Min(1.6, h.Grip)); h.Brakes = Math.Max(0.6, Math.Min(1.8, h.Brakes));
            if (b.IsStockPerformance) return HandlingSetup.Stock;
            return h;
        }

        /// <summary>The numbers for the before/after panel (spec = the car's own spec with the old upgrades and wear).</summary>
        /// <summary>Display scale: the street sim's arcade acceleration and braking are quicker than real cars, so the
        /// screen shows them as road-car figures (same ratios, so every change moves the numbers honestly).</summary>
        const double AccelShow = 5.4, BrakeShow = 7.0;

        public static PerfStats Stats(VehicleSpec spec, HandlingSetup h)
        {
            const double ppm = 12.8;
            double top = spec.MaxSpeed * h.TopSpeed / ppm * 3.6;
            double acc = spec.Acceleration * h.Power / h.Mass / ppm;           // m/s² in the sim
            double zero = top < 100 ? double.PositiveInfinity : 27.78 / Math.Max(0.1, acc) * AccelShow * (1 + 0.35 * 100 / top) / 1.35;
            double baseGrip = 0.55 + (1 - spec.LateralRetention) * 0.9;
            double grip = baseGrip * h.Grip * (1 + 0.06 * (h.Stiffness - 0.5)) * (1 - 0.08 * Math.Max(0, h.DriftBias));
            double brake = spec.BrakeForce * h.Brakes / h.Mass / ppm;
            double metres = 27.78 * 27.78 / (2 * Math.Max(0.5, brake)) * BrakeShow;
            double zPart = double.IsInfinity(zero) ? 0 : (10 - Math.Min(10, zero)) * 25;
            int rating = (int)Math.Round(100 + (top - 100) * 2.2 + zPart + (grip - 0.8) * 600 + (45 - metres) * 4);
            return new PerfStats(top, zero, grip, metres, Math.Max(100, Math.Min(999, rating)));
        }

        public static PerfStats Stats(VehicleID id, CarBuild b, VehicleSpec? spec = null) => Stats(spec ?? id.Spec(), Setup(b));

        // MARK: Fitting parts (a garage job)

        public enum Refusal { NoSuchCar, DoesNotFit, AlreadyFitted, NotEnoughCredits, NoSuchLevel }

        /// <summary>The price of fitting `level` of `slot` (0 = take it back to stock: free).</summary>
        public static int Quote(OwnedVehicle car, CarBuild b, PerfSlot slot, int level) =>
            level == b.Level(slot) ? 0 : PartPrice(car.Model, slot, level);

        public static Refusal? Fit(PlayerProgress p, OwnedVehicle car, CarBuild b, PerfSlot slot, int level, double now = 0)
        {
            if (car == null || b == null) return Refusal.NoSuchCar;
            if (level < 0 || level > PerfParts.MaxLevel(slot)) return Refusal.NoSuchLevel;
            if (!Fits(car.Model, slot)) return Refusal.DoesNotFit;
            if (level == b.Level(slot)) return Refusal.AlreadyFitted;
            int price = PartPrice(car.Model, slot, level);
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            if (price > 0)
            {
                p.Credits -= price;
                p.Books.Record(-price, LedgerCategory.Mods, $"{PerfParts.Levels(slot)[level].Name} on the {car.Model.Spec().DisplayName}", now);
                p.Career.UpgradesBought += 1;
            }
            b.Levels[(int)slot] = level;
            b.Setup = ClampSetup(b, b.Setup);
            return null;
        }

        public static Refusal? FitTyres(PlayerProgress p, OwnedVehicle car, CarBuild b, TyreCompound t, double now = 0)
        {
            if (car == null || b == null) return Refusal.NoSuchCar;
            if (t == b.Tyres) return Refusal.AlreadyFitted;
            int price = TyrePrice(car.Model, t);
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            p.Credits -= price;
            p.Books.Record(-price, LedgerCategory.Mods, $"{PerfParts.TyreName(t)} on the {car.Model.Spec().DisplayName}", now);
            b.Tyres = t;
            return null;
        }

        /// <summary>Swap the drivetrain (null = back to the factory layout, free).</summary>
        public static Refusal? SwapDrive(PlayerProgress p, OwnedVehicle car, CarBuild b, Drivetrain? to, double now = 0)
        {
            if (car == null || b == null) return Refusal.NoSuchCar;
            if (to == StockDrive(car.Model)) to = null;
            if (to == b.Swap) return Refusal.AlreadyFitted;
            if (to != null && !CanSwap(car.Model)) return Refusal.DoesNotFit;
            int price = to == null ? 0 : SwapPrice(car.Model);
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            if (price > 0)
            {
                p.Credits -= price;
                p.Books.Record(-price, LedgerCategory.Mods, $"{to} drive swap on the {car.Model.Spec().DisplayName}", now);
            }
            b.Swap = to;
            return null;
        }

        /// <summary>The setup screen's sliders are free (it's your own garage time).</summary>
        public static void SaveSetup(CarBuild b, SetupSliders s) => b.Setup = ClampSetup(b, s);
    }
}
