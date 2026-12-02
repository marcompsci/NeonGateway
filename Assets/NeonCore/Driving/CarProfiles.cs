using System;

namespace NeonCore
{
    /// <summary>
    /// Round 10: the physical side of a car the driving model needs and VehicleSpec doesn't carry: which wheels are
    /// driven, mass, wheelbase, weight split, centre-of-gravity height, the gearbox, and the engine's character (turbo,
    /// electric, a bike). Real-world numbers (metres, kilograms); the model scales forces to the compact city
    /// (see <see cref="DriveCore.WorldG"/>), so the ratios between cars are what matter.
    /// </summary>
    public struct CarProfile
    {
        public Drivetrain Drive;
        public double MassKg;
        /// <summary>Metres between the axles.</summary>
        public double Wheelbase;
        /// <summary>Share of the weight on the front axle at rest (0.40 rear-engined ... 0.62 front-heavy).</summary>
        public double FrontWeight;
        /// <summary>Centre of gravity height (metres): more height = more weight transfer.</summary>
        public double CgHeight;
        /// <summary>Forward gears.</summary>
        public int Gears;
        public bool Turbo, Electric, Bike;
        /// <summary>Red line in rpm (for the tachometer and the voice).</summary>
        public double Redline;

        public CarProfile(Drivetrain drive, double massKg, double wheelbase, double frontWeight, double cgHeight, int gears,
                          bool turbo = false, bool electric = false, bool bike = false, double redline = 7000)
        {
            Drive = drive; MassKg = massKg; Wheelbase = wheelbase; FrontWeight = frontWeight; CgHeight = cgHeight;
            Gears = gears; Turbo = turbo; Electric = electric; Bike = bike; Redline = redline;
        }

        public double IdleRpm => Electric ? 0 : Bike ? 1400 : 850;
    }

    /// <summary>The profile of every drivable model (invented cars; the numbers are plausible for their class).</summary>
    public static class CarProfiles
    {
        public static CarProfile For(VehicleID id)
        {
            const Drivetrain R = Drivetrain.Rear, F = Drivetrain.Front, A = Drivetrain.All;
            switch (id)
            {
                case VehicleID.Vesper: return new CarProfile(R, 1380, 2.60, 0.53, 0.50, 6, redline: 7200);
                case VehicleID.Dorado: return new CarProfile(F, 1450, 2.70, 0.61, 0.55, 5, redline: 6200);
                case VehicleID.Ridgeback: return new CarProfile(R, 2100, 3.20, 0.55, 0.80, 5, turbo: true, redline: 4800);
                case VehicleID.Kestrel: return new CarProfile(A, 1420, 2.62, 0.58, 0.50, 6, turbo: true, redline: 7500);
                case VehicleID.Bruiser: return new CarProfile(R, 1650, 2.75, 0.55, 0.52, 6, redline: 6500);
                case VehicleID.Solace: return new CarProfile(F, 1550, 2.80, 0.60, 0.55, 6, turbo: true, redline: 6300);
                case VehicleID.Summit: return new CarProfile(A, 1950, 2.85, 0.55, 0.72, 6, turbo: true, redline: 5600);
                case VehicleID.Arc: return new CarProfile(A, 1850, 2.88, 0.48, 0.45, 1, electric: true, redline: 16000);
                case VehicleID.Razor: return new CarProfile(R, 1480, 2.55, 0.47, 0.45, 7, redline: 7800);
                case VehicleID.RazorNoir: return new CarProfile(R, 1450, 2.55, 0.47, 0.44, 7, turbo: true, redline: 7800);
                case VehicleID.KestrelMidnight: return new CarProfile(A, 1400, 2.62, 0.58, 0.48, 6, turbo: true, redline: 7800);
                case VehicleID.Stormhawk: return new CarProfile(R, 1600, 2.80, 0.56, 0.55, 4, redline: 6000);
                case VehicleID.Seabreeze: return new CarProfile(R, 1700, 2.95, 0.56, 0.58, 3, redline: 5000);
                case VehicleID.Ombra: return new CarProfile(R, 1450, 2.50, 0.42, 0.48, 5, redline: 7500);
                case VehicleID.HarborPatrol: return new CarProfile(R, 1850, 2.95, 0.55, 0.58, 6, redline: 6000);
                case VehicleID.Hauler: return new CarProfile(R, 9000, 4.20, 0.45, 1.30, 10, turbo: true, redline: 2200);
                case VehicleID.Bus: return new CarProfile(R, 12000, 6.00, 0.40, 1.20, 6, turbo: true, redline: 2400);
                case VehicleID.TowTruck: return new CarProfile(R, 4200, 3.80, 0.55, 1.00, 6, turbo: true, redline: 3500);
                case VehicleID.FlatbedTow: return new CarProfile(R, 5200, 4.30, 0.52, 1.05, 6, turbo: true, redline: 3200);
                // Round 9 exotics.
                case VehicleID.Tempesta: return new CarProfile(A, 1550, 2.70, 0.42, 0.42, 7, redline: 9200);
                case VehicleID.Brezza: return new CarProfile(R, 1420, 2.65, 0.42, 0.42, 7, redline: 8500);
                case VehicleID.KreisR: return new CarProfile(R, 1430, 2.45, 0.38, 0.44, 7, redline: 9000);
                case VehicleID.Vierling: return new CarProfile(A, 2000, 2.95, 0.55, 0.52, 8, turbo: true, redline: 7000);
                case VehicleID.Sovereign: return new CarProfile(R, 1850, 2.85, 0.51, 0.50, 8, turbo: true, redline: 7000);
                case VehicleID.Regent: return new CarProfile(A, 2350, 3.10, 0.54, 0.58, 8, turbo: true, redline: 6500);
                case VehicleID.Raijin: return new CarProfile(A, 1600, 2.67, 0.43, 0.42, 7, turbo: true, redline: 8800);
                case VehicleID.KaitenR: return new CarProfile(R, 1250, 2.45, 0.51, 0.46, 6, redline: 9000);
                case VehicleID.Thunderline: return new CarProfile(R, 1520, 2.72, 0.41, 0.43, 7, redline: 8200);
                case VehicleID.Overdrive: return new CarProfile(R, 1900, 3.00, 0.56, 0.55, 8, turbo: true, redline: 6200);
                case VehicleID.VoltaraIon: return new CarProfile(A, 1950, 2.75, 0.45, 0.40, 1, electric: true, redline: 18000);
                case VehicleID.VoltaraLumen: return new CarProfile(A, 2200, 3.00, 0.50, 0.45, 1, electric: true, redline: 16000);
                default:
                    if (id.IsMotorcycle()) return new CarProfile(R, id == VehicleID.Scooter ? 120 : id == VehicleID.Drifter ? 340 : 210, 1.45, 0.50, 0.65, id == VehicleID.Scooter ? 1 : 6, bike: true, redline: id == VehicleID.Drifter ? 5500 : id == VehicleID.Scooter ? 8000 : 13000);
                    return new CarProfile(R, 1500, 2.7, 0.53, 0.52, 6);
            }
        }

        /// <summary>The drivetrain actually used: the garage's swap, else the car's own.</summary>
        public static Drivetrain DriveOf(CarProfile p, HandlingSetup s) => s.DriveOverride ?? p.Drive;
    }
}
