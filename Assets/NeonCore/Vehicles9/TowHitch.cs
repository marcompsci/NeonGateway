using System;

namespace NeonCore
{
    /// <summary>How a car is carried: up on a flatbed's deck, front wheels up on a wheel-lift, or on a pickup's ball hitch.</summary>
    public enum TowKind { None, Flatbed, WheelLift, Hitch }

    public enum TowRefusal { None, NotATower, NothingBehind, TooFast, AlreadyHooked, CantTowThat }

    /// <summary>
    /// Round 9: towing. The player's tow truck (flatbed: <see cref="VehicleID.FlatbedTow"/>, wheel-lift:
    /// <see cref="VehicleID.TowTruck"/>) or a pickup (<see cref="VehicleID.Ridgeback"/> or a Haulmark-bodied truck: ball hitch)
    /// backs up to a car - any wreck or parked car, the player's own included - and hooks it. A flatbed carries it on the
    /// deck (riding with the truck); the wheel-lift and the hitch trail it: the towed car's hitch point follows the
    /// truck's tow point at a fixed bar length (follow-the-leader, like a trailer), its heading turns toward the truck,
    /// and the bar can't fold past ~75 degrees (it drags round instead of jackknifing). Unhooking lowers it behind
    /// the truck, at rest. Events fire on hook, unhook and on delivery at a destination (the loot agent's junkyard runs).
    ///
    /// Positions are sim points. One instance per game (Bootstrap.Tow); allocation-free per step.
    /// </summary>
    public sealed class TowHitch
    {
        public const double HookReach = 110;      // points behind the truck's rear
        public const double HookMaxSpeed = 25;    // points/s
        public const double MaxFold = 1.3;        // radians between the truck and the towed car

        public TowKind Kind { get; private set; }
        /// <summary>Street vehicle indices (City.Vehicles), -1 when not hooked.</summary>
        public int Tower { get; private set; } = -1;
        public int Towed { get; private set; } = -1;
        public bool Hooked => Towed >= 0;
        /// <summary>The towed car's model (for the junkyard's books).</summary>
        public VehicleID TowedModel { get; private set; }
        public double DistanceTowed { get; private set; }

        /// <summary>(tower, towed) once hooked.</summary>
        public event Action<int, int> HookedCar;
        /// <summary>(towed, where) once unhooked.</summary>
        public event Action<int, Vec2> Unhooked;
        /// <summary>(towed, destination name) when unhooked inside a destination set with <see cref="SetDestination"/>.</summary>
        public event Action<int, string> Delivered;

        Vec2? destination;
        double destinationRadius;
        string destinationName;

        public static TowKind KindOf(VehicleID tower)
        {
            switch (tower)
            {
                case VehicleID.FlatbedTow: return TowKind.Flatbed;
                case VehicleID.TowTruck: return TowKind.WheelLift;
                case VehicleID.Ridgeback: return TowKind.Hitch;
                default: return TowKind.None;
            }
        }

        /// <summary>The truck's tow point behind its rear (sim points from the centre).</summary>
        public static double TowPointBack(TowKind k) => k == TowKind.Flatbed ? 0 : k == TowKind.WheelLift ? 62 : 52;
        /// <summary>Bar length from the tow point to the towed car's centre.</summary>
        public static double BarLength(TowKind k) => k == TowKind.Hitch ? 70 : 48;

        public void SetDestination(Vec2 at, double radius, string name)
        {
            destination = at;
            destinationRadius = radius;
            destinationName = name;
        }

        public void ClearDestination() => destination = null;

        /// <summary>The nearest car the truck at `tower` could hook (behind it, near, not moving), or -1.</summary>
        public static int Candidate(City city, int tower)
        {
            if (tower < 0 || tower >= city.Vehicles.Count) return -1;
            var t = city.Vehicles[tower].State;
            var back = t.Position - t.Forward * 45;
            int best = -1;
            double bestD = HookReach;
            for (int i = 0; i < city.Vehicles.Count; i++)
            {
                if (i == tower) continue;
                var v = city.Vehicles[i];
                if (v.Retired || v.Model.IsAircraft() || v.Model.IsWatercraft() || v.Model == VehicleID.Hauler || v.Model == VehicleID.Bus) continue;
                if (v.State.Speed > HookMaxSpeed && !v.IsWrecked) continue;
                var rel = v.State.Position - back;
                if (rel.Dot(t.Forward) > 20) continue;     // must be behind
                double d = rel.Length;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public TowRefusal CanHook(City city, int tower)
        {
            if (Hooked) return TowRefusal.AlreadyHooked;
            if (tower < 0 || tower >= city.Vehicles.Count || KindOf(city.Vehicles[tower].Model) == TowKind.None) return TowRefusal.NotATower;
            if (city.Vehicles[tower].State.Speed > HookMaxSpeed) return TowRefusal.TooFast;
            int c = Candidate(city, tower);
            if (c < 0) return TowRefusal.NothingBehind;
            if (city.Vehicles[c].Model.IsMotorcycle() && KindOf(city.Vehicles[tower].Model) == TowKind.Hitch) return TowRefusal.CantTowThat;
            return TowRefusal.None;
        }

        /// <summary>Hooks the car behind the truck at `tower`. Returns the towed index or -1.</summary>
        public int Hook(City city, int tower)
        {
            if (CanHook(city, tower) != TowRefusal.None) return -1;
            int c = Candidate(city, tower);
            Kind = KindOf(city.Vehicles[tower].Model);
            Tower = tower;
            Towed = c;
            TowedModel = city.Vehicles[c].Model;
            DistanceTowed = 0;
            city.Carried = c;
            var t = city.Vehicles[tower].State;
            var v = city.Vehicles[c];
            // Snap onto the deck / bar.
            if (Kind == TowKind.Flatbed) v.State = new VehicleState(t.Position - t.Forward * 6, t.Heading);
            else
            {
                var hitch = t.Position - t.Forward * TowPointBack(Kind);
                var dir = (hitch - v.State.Position);
                double h = dir.Length > 1 ? Math.Atan2(dir.Y, dir.X) : t.Heading;
                // A wheel-lift picks the car up by whichever end faces it: the towed car points at the truck.
                v.State = new VehicleState(hitch - Vec2.Unit(h) * BarLength(Kind), h);
            }
            HookedCar?.Invoke(tower, c);
            return c;
        }

        /// <summary>After each street step: the towed car follows. Allocation-free.</summary>
        public void Step(City city, double dt)
        {
            if (!Hooked) return;
            if (Tower >= city.Vehicles.Count || Towed >= city.Vehicles.Count || city.Vehicles[Tower].Retired || city.Vehicles[Towed].Retired)
            {
                Drop(city);
                return;
            }
            var t = city.Vehicles[Tower].State;
            var v = city.Vehicles[Towed];
            var before = v.State.Position;
            if (Kind == TowKind.Flatbed)
            {
                v.State.Position = t.Position - t.Forward * 6;
                v.State.Heading = t.Heading;
            }
            else
            {
                var hitch = t.Position - t.Forward * TowPointBack(Kind);
                var dir = hitch - v.State.Position;
                double len = dir.Length;
                double h = len > 0.5 ? Math.Atan2(dir.Y, dir.X) : v.State.Heading;
                // No folding past MaxFold: the towed car is dragged round instead.
                double fold = VehicleDynamics.Normalized(h - t.Heading);
                if (Math.Abs(fold) > MaxFold) h = t.Heading + Math.Sign(fold) * MaxFold;
                v.State.Heading = VehicleDynamics.Normalized(h);
                v.State.Position = hitch - Vec2.Unit(v.State.Heading) * BarLength(Kind);
            }
            v.State.Velocity = dt > 0 ? (v.State.Position - before) * (1 / dt) : Vec2.Zero;
            v.State.IsDrifting = false;
            DistanceTowed += (v.State.Position - before).Length;
        }

        /// <summary>Lets the car down behind the truck, at rest. Returns its index (or -1 if nothing was hooked).</summary>
        public int Unhook(City city)
        {
            if (!Hooked) return -1;
            int c = Towed;
            var t = city.Vehicles[Tower].State;
            var v = city.Vehicles[c];
            if (Kind == TowKind.Flatbed) v.State = new VehicleState(t.Position - t.Forward * 95, t.Heading);
            v.State.Velocity = Vec2.Zero;
            var at = v.State.Position;
            Drop(city);
            Unhooked?.Invoke(c, at);
            if (destination is Vec2 d && (at - d).Length <= destinationRadius) Delivered?.Invoke(c, destinationName);
            return c;
        }

        void Drop(City city)
        {
            if (city.Carried == Towed) city.Carried = -1;
            Towed = -1;
            Tower = -1;
            Kind = TowKind.None;
        }

        /// <summary>A new city: forget the hook without events.</summary>
        public void Reset(City city)
        {
            if (city != null && city.Carried == Towed) city.Carried = -1;
            Towed = Tower = -1;
            Kind = TowKind.None;
        }
    }
}
