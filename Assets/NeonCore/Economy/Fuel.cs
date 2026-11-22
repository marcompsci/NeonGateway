using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>How a car uses fuel: what a full tank (or charge) costs from empty and how far it goes.</summary>
    public readonly struct FuelSpec
    {
        public readonly int TankCost;
        public readonly double RangeKm;
        public readonly bool Electric;
        public FuelSpec(int tankCost, double rangeKm, bool electric = false) { TankCost = tankCost; RangeKm = rangeKm; Electric = electric; }
        /// <summary>Credits of fuel burned per kilometre.</summary>
        public double CostPerKm => TankCost / RangeKm;
    }

    /// <summary>A place to fill up (or plug in).</summary>
    public readonly struct FuelStation
    {
        public readonly string Name;
        public readonly Vec2 At;
        /// <summary>This station's price against the city's usual (1 = usual).</summary>
        public readonly double PriceFactor;
        public readonly bool Charger;
        public FuelStation(string name, Vec2 at, double price, bool charger) { Name = name; At = at; PriceFactor = price; Charger = charger; }
    }

    /// <summary>
    /// Round 7 phase 23: fuel for the player's own cars, tuned to be light. A full tank lasts a good half hour of driving
    /// (the game's distances are short, so ranges are scaled down to match); the HUD shows the level; filling up costs
    /// credits at a station. Running dry never strands anyone: the car crawls at a third of its speed ("limp mode") and a
    /// tow to the nearest station is offered (free if the player is broke). Electrics (the Volta range) charge instead.
    /// Borrowed street cars aren't tracked.
    /// </summary>
    public static class Fuel
    {
        /// <summary>Below this the HUD warns; at 0 the car limps at this share of its top speed.</summary>
        public const double Reserve = 0.15, LimpSpeedShare = 0.35;
        public const int TowFee = 90;
        public const double StationRadius = 140;

        static FuelSpec[] specs;

        /// <summary>Per model, looked up from a table built once (the per-step burn doesn't allocate).</summary>
        public static FuelSpec Spec(VehicleID model)
        {
            if (specs == null)
            {
                var all = VehicleIDExtensions.AllCases;
                int max = 0;
                foreach (var m in all) max = Math.Max(max, (int)m);
                var t = new FuelSpec[max + 1];
                foreach (var m in all) t[(int)m] = Make(m);
                specs = t;
            }
            int i = (int)model;
            return i >= 0 && i < specs.Length ? specs[i] : Make(model);
        }

        public static bool IsElectric(VehicleID model) => Spec(model).Electric;

        static FuelSpec Make(VehicleID model)
        {
            if (CarLineup.Brand(model) == CarBrand.Volta) return new FuelSpec(90, 32, true);
            switch (CarLineup.Style(model))
            {
                case BodyStyle.Bike: case BodyStyle.CruiserBike: return new FuelSpec(70, 40);
                case BodyStyle.Coupe: case BodyStyle.Sedan: return new FuelSpec(150, 34);
                case BodyStyle.Van: return new FuelSpec(220, 28);
                case BodyStyle.Suv: case BodyStyle.Truck: return new FuelSpec(240, 26);
                case BodyStyle.Muscle: return new FuelSpec(240, 24);
                case BodyStyle.Supercar: return new FuelSpec(280, 22);
                default: return new FuelSpec(200, 28);
            }
        }

        /// <summary>Burns fuel for `km` driven. Returns the credits' worth burned (what the drive really cost in fuel).</summary>
        public static double Burn(OwnedVehicle car, double km)
        {
            if (car == null || km <= 0) return 0;
            var s = Spec(car.Model);
            double used = Math.Min(car.Fuel, km / s.RangeKm);
            car.Fuel = Math.Max(0, car.Fuel - km / s.RangeKm);
            return used * s.TankCost;
        }

        public static bool Empty(OwnedVehicle car) => car != null && car.Fuel <= 0;
        public static bool Low(OwnedVehicle car) => car != null && car.Fuel < Reserve;

        /// <summary>Top-speed multiplier: limp mode on an empty tank.</summary>
        public static double SpeedScale(OwnedVehicle car) => Empty(car) ? LimpSpeedShare : 1;

        /// <summary>Kilometres left in the tank.</summary>
        public static double RangeLeft(OwnedVehicle car) => car == null ? 0 : car.Fuel * Spec(car.Model).RangeKm;

        public static int CostToFill(OwnedVehicle car, FuelStation station) =>
            car == null ? 0 : (int)Math.Ceiling(Spec(car.Model).TankCost * station.PriceFactor * (1 - car.Fuel) - 1e-9);

        // MARK: Stations

        static FuelStation[] stations;

        /// <summary>Sunburst Fuel on Tidewater Drive (the gas station), the Pier Row pumps in the docks and the Crest Road
        /// charge-and-fuel stop up in Lantern Heights: each on the road, so a car can pull in.</summary>
        public static IReadOnlyList<FuelStation> Stations
        {
            get
            {
                if (stations != null) return stations;
                var d = District.PortAurora;
                Vec2 Road(Vec2 near)
                {
                    var tiles = d.RoadTilesNear(near, 600);
                    Vec2 best = near; double bestD = double.MaxValue;
                    foreach (var t in tiles) { var c = d.Center(t); double dd = (c - near).Length; if (dd < bestD) { bestD = dd; best = c; } }
                    return best;
                }
                var sunburst = d.Zones.TryGetValue(ZoneID.SunburstFuel, out var z) ? z.Rect.Center : LifeSpots.P(94, 33);
                stations = new[]
                {
                    new FuelStation("Sunburst Fuel", Road(sunburst), 1.0, true),
                    new FuelStation("Pier Row pumps", Road(LifeSpots.P(16.5, 54.5)), 0.95, false),
                    new FuelStation("Crest Road charge & fuel", Road(LifeSpots.P(30.5, 2.5)), 1.08, true),
                };
                return stations;
            }
        }

        /// <summary>The station within `StationRadius` of a point (-1 none).</summary>
        public static int StationAt(Vec2 at)
        {
            var s = Stations;
            for (int i = 0; i < s.Count; i++) if ((s[i].At - at).Length <= StationRadius) return i;
            return -1;
        }

        public static int Nearest(Vec2 at)
        {
            var s = Stations;
            int best = 0; double bestD = double.MaxValue;
            for (int i = 0; i < s.Count; i++) { double dd = (s[i].At - at).Length; if (dd < bestD) { bestD = dd; best = i; } }
            return best;
        }

        public enum Refusal { NoSuchCar, AlreadyFull, NoCash, NotAtStation }

        /// <summary>Fills the car at a station, as far as the cash goes (never refuses a partial fill). Returns the
        /// credits paid via `paid`.</summary>
        public static Refusal? Refuel(PlayerProgress p, int slot, int station, out int paid, double now = 0)
        {
            paid = 0;
            if (slot < 0 || slot >= p.Garage.Count) return Refusal.NoSuchCar;
            if (station < 0 || station >= Stations.Count) return Refusal.NotAtStation;
            var car = p.Garage[slot];
            var st = Stations[station];
            int full = CostToFill(car, st);
            if (full <= 0 || car.Fuel >= 0.999) return Refusal.AlreadyFull;
            if (p.Credits <= 0) return Refusal.NoCash;
            paid = Math.Min(full, p.Credits);
            double unit = Spec(car.Model).TankCost * st.PriceFactor;
            car.Fuel = paid >= full ? 1 : Math.Min(1, car.Fuel + paid / unit);
            string what = Spec(car.Model).Electric ? "Charged" : "Filled up";
            p.Earn(-paid, LedgerCategory.Travel, $"{what} the {car.Model.Spec().DisplayName} at {st.Name}", now);
            p.Round7.Hustle.Refuels++;
            p.Round7.Hustle.FuelSpent += paid;
            return null;
        }

        /// <summary>The tow when a car runs dry: to the nearest station (the fee is waived if there's no cash; nobody is
        /// ever stuck). Returns the station and the fee charged.</summary>
        public static int Tow(PlayerProgress p, Vec2 from, out int fee, double now = 0)
        {
            int st = Nearest(from);
            fee = Math.Min(TowFee, Math.Max(0, p.Credits));
            if (fee > 0) p.Earn(-fee, LedgerCategory.Fines, $"Tow to {Stations[st].Name} (out of fuel)", now);
            p.Round7.Hustle.Tows++;
            return st;
        }

        // MARK: Wear as a running cost

        /// <summary>What a kilometre of driving wears off the car, at the mechanic's prices (oil, tyres, brakes, engine,
        /// suspension: the same rates `CarWear.Add` applies). A real cost even though it's paid later.</summary>
        public static double WearCostPerKm =>
            0.06 * CarPart.Oil.FullCost() + 0.035 * CarPart.Tires.FullCost() + 0.03 * CarPart.Brakes.FullCost()
            + 0.012 * CarPart.Engine.FullCost() + 0.015 * CarPart.Suspension.FullCost();
    }
}
