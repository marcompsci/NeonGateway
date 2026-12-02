using System;

namespace NeonCore
{
    /// <summary>Tyre compounds a tuning garage can fit (invented names are shown in the UI; these are the kinds).</summary>
    public enum TyreCompound { Street, Sport, SemiSlick, Drift, AllTerrain }

    /// <summary>Which wheels are driven (a garage swap can change it).</summary>
    public enum Drivetrain { Rear, Front, All }

    /// <summary>
    /// Round 10 contract between the tuning garage (writes it: parts and setup sliders, per owned car) and the driving
    /// model (reads it every step). 1.0 / 0.5 / 0 are "stock" for every field, so a default-constructed setup must drive
    /// exactly like the car's VehicleSpec. The driving agent owns this file and may ADD fields (never rename/remove);
    /// the garage agent maps parts onto these numbers.
    /// </summary>
    public struct HandlingSetup
    {
        /// <summary>Engine output multiplier (intake, exhaust, ECU, turbo...). Stock 1.</summary>
        public double Power;
        /// <summary>Top speed multiplier (gearing/final drive, aero). Stock 1.</summary>
        public double TopSpeed;
        /// <summary>Mass multiplier (weight reduction &lt; 1). Stock 1.</summary>
        public double Mass;
        /// <summary>Overall tyre grip multiplier (compound + width). Stock 1.</summary>
        public double Grip;
        /// <summary>Brake force multiplier. Stock 1.</summary>
        public double Brakes;
        /// <summary>Front share of braking 0..1 (higher = more front bias = rear steps out easier on brake-to-drift). Stock 0.6.</summary>
        public double BrakeBias;
        /// <summary>Limited-slip lock 0 (open) .. 1 (welded). Stock 0.3.</summary>
        public double DiffLock;
        /// <summary>Suspension stiffness 0 (soft) .. 1 (stiff). Stock 0.5.</summary>
        public double Stiffness;
        /// <summary>Ride height 0 (slammed) .. 1 (lifted). Stock 0.5. Visual + a little stability.</summary>
        public double RideHeight;
        /// <summary>Handling bias -1 (all grip / race) .. +1 (all drift). Stock 0.</summary>
        public double DriftBias;
        /// <summary>Steering lock multiplier (angle kits). Stock 1.</summary>
        public double SteerLock;
        /// <summary>Nitro tank multiplier. Stock 1.</summary>
        public double NitroTank;
        public TyreCompound Tyres;
        /// <summary>Null keeps the car's own drivetrain.</summary>
        public Drivetrain? DriveOverride;

        public static HandlingSetup Stock => new HandlingSetup
        {
            Power = 1, TopSpeed = 1, Mass = 1, Grip = 1, Brakes = 1, BrakeBias = 0.6, DiffLock = 0.3, Stiffness = 0.5,
            RideHeight = 0.5, DriftBias = 0, SteerLock = 1, NitroTank = 1, Tyres = TyreCompound.Street, DriveOverride = null,
        };

        /// <summary>True when every number is in its allowed range (garage UIs and save decoding clamp to this).</summary>
        public bool IsValid =>
            In(Power, 0.5, 2.5) && In(TopSpeed, 0.7, 1.5) && In(Mass, 0.6, 1.3) && In(Grip, 0.6, 1.6) && In(Brakes, 0.6, 1.8)
            && In(BrakeBias, 0.3, 0.8) && In(DiffLock, 0, 1) && In(Stiffness, 0, 1) && In(RideHeight, 0, 1)
            && In(DriftBias, -1, 1) && In(SteerLock, 0.8, 1.6) && In(NitroTank, 0.5, 2);

        static bool In(double v, double lo, double hi) => !double.IsNaN(v) && v >= lo && v <= hi;

        /// <summary>Round 10 (driving agent): what the driving model uses - a default-constructed (all zero) setup reads
        /// as stock, every number is clamped into its range (NaN → stock).</summary>
        public HandlingSetup Sane()
        {
            if (Power == 0 && TopSpeed == 0 && Mass == 0 && Grip == 0) return Stock;
            var st = Stock;
            return new HandlingSetup
            {
                Power = C(Power, 0.5, 2.5, st.Power), TopSpeed = C(TopSpeed, 0.7, 1.5, st.TopSpeed), Mass = C(Mass, 0.6, 1.3, st.Mass),
                Grip = C(Grip, 0.6, 1.6, st.Grip), Brakes = C(Brakes, 0.6, 1.8, st.Brakes), BrakeBias = C(BrakeBias, 0.3, 0.8, st.BrakeBias),
                DiffLock = C(DiffLock, 0, 1, st.DiffLock), Stiffness = C(Stiffness, 0, 1, st.Stiffness), RideHeight = C(RideHeight, 0, 1, st.RideHeight),
                DriftBias = C(DriftBias, -1, 1, 0), SteerLock = C(SteerLock, 0.8, 1.6, 1), NitroTank = C(NitroTank, 0.5, 2, 1),
                Tyres = Tyres, DriveOverride = DriveOverride,
            };
        }

        static double C(double v, double lo, double hi, double fallback) => double.IsNaN(v) || double.IsInfinity(v) ? fallback : v < lo ? lo : v > hi ? hi : v;
    }

    /// <summary>Where the driving model asks for the setup of the car being driven (the garage registers the provider).</summary>
    public static class Handling
    {
        /// <summary>Set by the garage system: owned car id (VehicleID + garage slot are the garage's business) → setup.
        /// Null or a stock answer for cars the player doesn't own.</summary>
        public static Func<CityVehicle, HandlingSetup> For = _ => HandlingSetup.Stock;
    }
}
