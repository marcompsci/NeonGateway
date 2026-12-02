using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore
{
    /// <summary>One everyday driver. Picks somewhere across town, drives there in the right-hand lane,
    /// stops for anything in front, and edges past after waiting a while.</summary>
    public sealed class TrafficCar
    {
        /// <summary>Index into `City.Vehicles`.</summary>
        public readonly int Vehicle;
        internal List<Vec2> Path = new List<Vec2>();
        internal int Index;
        internal Driver Driver = new Driver(TrafficRules.CruiseSpeed);
        /// <summary>Seconds spent waiting behind something.</summary>
        internal double Blocked;
        /// <summary>Seconds left of edging past whatever it was waiting for.</summary>
        internal double Nudge;
        /// <summary>Stopped or slowing for something ahead right now (brake lights).</summary>
        public bool Yielding { get; internal set; }
        /// <summary>Round 5: holding at a red or yellow light.</summary>
        public bool HeldBySignal { get; internal set; }
        /// <summary>Round 5: waiting in a queue behind a car that's held at a light (no edging past).</summary>
        public bool Queued { get; internal set; }
        /// <summary>Round 5: this car is a city bus on a line (null for everyday drivers).</summary>
        public BusRun Bus { get; internal set; }
        /// <summary>Round 5: seconds rolling without reaching the next lane point (a car circling one gives up on it).</summary>
        internal double Stall;

        internal TrafficCar(int vehicle) { Vehicle = vehicle; }

        /// <summary>The lane points it's following (read-only view for tests and debug drawing).</summary>
        public IReadOnlyList<Vec2> Route => Path;

        public TrafficCar Clone() => new TrafficCar(Vehicle)
        {
            Path = new List<Vec2>(Path), Index = Index, Driver = Driver, Blocked = Blocked, Nudge = Nudge,
            Yielding = Yielding, HeldBySignal = HeldBySignal, Queued = Queued, Bus = Bus?.Clone(), Stall = Stall,
        };
    }

    public static class TrafficRules
    {
        /// <summary>An easy town pace, below a patrol's cruise.</summary>
        public const double CruiseSpeed = 190.0;
        /// <summary>Distance from the road's centre line to the middle of the right-hand lane.</summary>
        public const double LaneOffset = 28.0;
        /// <summary>How far ahead a driver looks for something to stop for.</summary>
        public const double LookAhead = 130.0;
        /// <summary>Half-width of the cone a driver checks in front (radians).</summary>
        public const double Cone = 0.45;
        /// <summary>Waiting this long, a driver edges past instead.</summary>
        public const double Patience = 3.0;
        public const double NudgeSeconds = 1.5;
        /// <summary>Traffic left this far behind (a big map) reappears nearer the player.</summary>
        public const double StrayDistance = 2600.0;
        /// <summary>Traffic never appears closer than this to the player.</summary>
        public const double SpawnDistance = 500.0;
        /// <summary>Ordinary cars for the traffic.</summary>
        public static readonly VehicleID[] Models =
        {
            VehicleID.Dorado, VehicleID.Flicker, VehicleID.Ridgeback, VehicleID.Solace, VehicleID.Seabreeze,
            VehicleID.Vesper, VehicleID.Summit,
        };

        /// <summary>A route's tile centres pushed into the right-hand lane of the direction of travel.</summary>
        public static List<Vec2> Lane(IReadOnlyList<Vec2> points)
        {
            if (points.Count <= 1) return points.ToList();
            var output = new List<Vec2>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                var a = points[Math.Max(0, i - 1)];
                var b = points[Math.Min(points.Count - 1, i + 1)];
                var d = b - a;
                double len = d.Length;
                if (!(len > 0.001))
                {
                    output.Add(points[i]);
                    continue;
                }
                // Right of travel in a y-up world: (dy, -dx).
                var right = new Vec2(d.Y / len, -d.X / len);
                output.Add(points[i] + right * LaneOffset);
            }
            return output;
        }

        /// <summary>Round 5: whether `point` is ahead of `car` in its own lane (a narrow corridor, so cars parked at the
        /// kerb or passing the other way don't stop it).</summary>
        public static bool InLane(Vec2 point, VehicleState car, double range = LookAhead, double halfWidth = 30)
        {
            var delta = point - car.Position;
            double c = Math.Cos(car.Heading), s = Math.Sin(car.Heading);
            double along = delta.X * c + delta.Y * s;
            if (!(along > 1 && along < range)) return false;
            double side = delta.X * s - delta.Y * c;
            return Math.Abs(side) < halfWidth;
        }

        /// <summary>Whether `point` sits in front of `car`, inside the look-ahead cone.</summary>
        public static bool IsAhead(Vec2 point, VehicleState car, double range = LookAhead)
        {
            var delta = point - car.Position;
            double distance = delta.Length;
            if (!(distance > 1 && distance < range)) return false;
            double error = Math.IEEERemainder(Math.Atan2(delta.Y, delta.X) - car.Heading, 2 * Math.PI);
            return Math.Abs(error) < Cone;
        }
    }

    public sealed partial class City
    {
        /// <summary>The vehicle indices currently driven by traffic.</summary>
        public HashSet<int> TrafficVehicles => new HashSet<int>(Traffic.Select(t => t.Vehicle));

        /// <summary>Puts `count` traffic cars on roads around the player, out of sight.</summary>
        internal void SpawnTraffic(int count)
        {
            for (int n = 0; n < count; n++)
            {
                if (!(PatrolBrain.RandomRoadPoint(District, PlayerPosition, TrafficRules.SpawnDistance, ref Rng) is Vec2 spot))
                    continue;
                var model = TrafficRules.Models[n % TrafficRules.Models.Length];
                model = Round9Fleet.Street(model, spot, (uint)(n * 7919 + Vehicles.Count));   // round 9: rare exotics in rich areas
                int id = Vehicles.Count;
                Vehicles.Add(new CityVehicle(id, model, model.Spec(),
                                             new VehicleState(spot, (double)(Rng.Next() % 4) * Math.PI / 2), false));
                Traffic.Add(new TrafficCar(id));
            }
        }

        /// <summary>Stops traffic driving vehicle `i` (the player got in, or it's wrecked).</summary>
        internal void ReleaseTraffic(int i) => Traffic.RemoveAll(t => t.Vehicle == i);

        /// <summary>Drives every traffic car one step.</summary>
        internal void StepTraffic(double dt)
        {
            if (Traffic.Count == 0) return;
            if (Life != null) { StepStreetTraffic(dt); return; }
            int? current = CurrentVehicleIndex;
            Traffic.RemoveAll(t => Vehicles[t.Vehicle].IsWrecked || Vehicles[t.Vehicle].Retired || t.Vehicle == current);
            var me = Player;
            var others = Enumerable.Range(0, Vehicles.Count).Where(j => !Vehicles[j].Retired).ToList();
            foreach (var car in Traffic)
            {
                var v = Vehicles[car.Vehicle];

                // Left far behind on a big map: reappear somewhere nearer, out of sight.
                if (District.IsLarge && (v.State.Position - me.Position).Length > TrafficRules.StrayDistance
                    && PatrolBrain.RandomRoadPoint(District, me.Position, TrafficRules.SpawnDistance + 300, ref Rng) is Vec2 spot)
                {
                    v.State = new VehicleState(spot, v.State.Heading);
                    car.Path = new List<Vec2>();
                }

                if (car.Index >= car.Path.Count - 1) Plan(car, v.State.Position);
                while (car.Index < car.Path.Count - 1 && (car.Path[car.Index] - v.State.Position).Length < 70)
                    car.Index++;

                // Anything in front to stop for?
                var state = v.State;
                bool ahead = TrafficRules.IsAhead(me.Position, state);
                if (!ahead)
                    ahead = others.Any(j => j != car.Vehicle && TrafficRules.IsAhead(Vehicles[j].State.Position, state));
                if (!ahead) ahead = Pursuit.Patrols.Any(p => TrafficRules.IsAhead(p.Car.Position, state));
                if (!ahead) ahead = Crowd.People.Any(p => p.IsOut && TrafficRules.IsAhead(p.Position, state, 90));

                VehicleInput input;
                if (car.Path.Count == 0)
                    input = state.ForwardSpeed > 10 ? new VehicleInput(brake: 1) : VehicleInput.Idle;
                else
                    input = car.Driver.Steer(car.Path[car.Index], state, dt);
                car.Nudge = Math.Max(0, car.Nudge - dt);
                if (ahead && car.Nudge <= 0)
                {
                    car.Yielding = true;
                    car.Blocked += dt;
                    if (car.Blocked >= TrafficRules.Patience)
                    {
                        car.Blocked = 0;
                        car.Nudge = TrafficRules.NudgeSeconds;
                    }
                    else
                    {
                        // Brake while rolling; at a standstill just wait (holding brake would reverse).
                        input = state.ForwardSpeed > 10 ? new VehicleInput(brake: 1, steer: input.Steer) : VehicleInput.Idle;
                    }
                }
                else
                {
                    car.Yielding = false;
                    if (!ahead) car.Blocked = 0;
                    if (car.Nudge > 0) input = new VehicleInput(throttle: 0.5, steer: input.Steer);
                }

                v.State = VehicleDynamics.Step(state, input, v.Spec, dt);
                v.State = Collision.Resolve(v.State, v.Spec.Radius, District.Solids(v.State.Position, v.Spec.Radius)).State;
                // Don't drive through other cars: push apart.
                foreach (int j in others)
                {
                    if (j == car.Vehicle || j == CurrentVehicleIndex) continue;
                    if (!((Vehicles[j].State.Position - v.State.Position).Length < v.Spec.Radius + Vehicles[j].Spec.Radius))
                        continue;
                    var other = Vehicles[j].State;
                    Collision.Separate(ref v.State, ref other, (v.Spec.Radius + Vehicles[j].Spec.Radius) / 2);
                    Vehicles[j].State = other;
                }
                Vehicles[car.Vehicle] = v;
            }
        }

        /// <summary>Round 5 traffic: the same drivers, plus signals (stop on red and yellow, queue behind), lane-aware
        /// look-ahead (kerbside cars don't stop anyone), street-centred lanes and buses that pull in at their stops.
        /// No LINQ: this runs every step.</summary>
        void StepStreetTraffic(double dt)
        {
            int? current = CurrentVehicleIndex;
            for (int t = Traffic.Count - 1; t >= 0; t--)
            {
                var tv = Vehicles[Traffic[t].Vehicle];
                if (tv.IsWrecked || tv.Retired || Traffic[t].Vehicle == current) Traffic.RemoveAt(t);
            }
            var life = Life;
            if (life.TrafficOf.Length < Vehicles.Count) life.TrafficOf = new int[Vehicles.Count + 32];
            for (int i = 0; i < Vehicles.Count; i++) life.TrafficOf[i] = -1;
            for (int t = 0; t < Traffic.Count; t++) life.TrafficOf[Traffic[t].Vehicle] = t;
            var me = Player;
            var signals = life.Signals;
            busEvents.Clear();
            for (int t = 0; t < Traffic.Count; t++)
            {
                var car = Traffic[t];
                var v = Vehicles[car.Vehicle];
                bool bus = car.Bus != null;

                if (!bus && District.IsLarge && (v.State.Position - me.Position).Length > TrafficRules.StrayDistance
                    && PatrolBrain.RandomRoadPoint(District, me.Position, TrafficRules.SpawnDistance + 300, ref Rng) is Vec2 spot)
                {
                    v.State = new VehicleState(spot, v.State.Heading);
                    car.Path = new List<Vec2>();
                }

                if (bus)
                {
                    if (car.Bus.AtStop) car.Bus.Dwell = Math.Max(0, car.Bus.Dwell - dt);
                    bool arrived = !car.Bus.AtStop && car.Path.Count > 0 && car.Index >= car.Path.Count - 1
                                   && (car.Path[car.Path.Count - 1] - v.State.Position).Length < 46 && v.State.Speed < 90;
                    if (arrived) BusArrived(car);
                    if (car.Path.Count == 0 || (car.Bus.AtStop && car.Bus.Dwell <= 0)) PlanBus(car, v);
                }
                else if (car.Index >= car.Path.Count - 1) Plan(car, v.State.Position);
                int was = car.Index;
                while (car.Index < car.Path.Count - 1 && (car.Path[car.Index] - v.State.Position).Length < 70)
                    car.Index++;
                car.Stall = car.Index != was || v.State.Speed < 40 ? 0 : car.Stall + dt;
                if (car.Stall > 6 && car.Index < car.Path.Count - 1) { car.Index++; car.Stall = 0; }

                var state = v.State;
                int aheadVehicle = -1;
                bool ahead = TrafficRules.InLane(me.Position, state);
                if (!ahead)
                    for (int j = 0; j < Vehicles.Count; j++)
                    {
                        if (j == car.Vehicle || Vehicles[j].Retired) continue;
                        if (TrafficRules.InLane(Vehicles[j].State.Position, state)) { ahead = true; aheadVehicle = j; break; }
                    }
                if (!ahead)
                    for (int j = 0; j < Pursuit.Patrols.Count; j++)
                        if (TrafficRules.InLane(Pursuit.Patrols[j].Car.Position, state)) { ahead = true; break; }
                if (!ahead)
                    for (int j = 0; j < Crowd.People.Count; j++)
                    {
                        var p = Crowd.People[j];
                        if (p.IsOut && TrafficRules.IsAhead(p.Position, state, 90)) { ahead = true; break; }
                    }
                bool held = signals != null && signals.MustStop(state.Position, state.Heading, state.ForwardSpeed, v.Spec.BrakeForce, out _);
                bool queued = false;
                if (aheadVehicle >= 0 && life.TrafficOf[aheadVehicle] is int at && at >= 0)
                {
                    var front = Traffic[at];
                    queued = front.HeldBySignal || front.Queued;
                }
                if (held && !car.HeldBySignal) life.HeldAtRed++;
                car.HeldBySignal = held;
                car.Queued = queued && !held;

                VehicleInput input;
                bool dwelling = bus && car.Bus.AtStop;
                if (car.Path.Count == 0 || dwelling)
                    input = state.ForwardSpeed > 10 ? new VehicleInput(brake: 1) : VehicleInput.Idle;
                else
                {
                    input = car.Driver.Steer(car.Path[car.Index], state, dt);
                    if (bus && car.Index >= car.Path.Count - 1)
                    {
                        // Ease in to the stop.
                        double left = (car.Path[car.Index] - state.Position).Length;
                        if (state.ForwardSpeed > Math.Max(35, left * 1.1)) input = new VehicleInput(brake: 1, steer: input.Steer);
                    }
                }
                car.Nudge = Math.Max(0, car.Nudge - dt);
                if (held || (ahead && car.Nudge <= 0))
                {
                    car.Yielding = true;
                    car.Blocked = held || queued ? 0 : car.Blocked + dt;
                    if (!held && !queued && car.Blocked >= TrafficRules.Patience)
                    {
                        car.Blocked = 0;
                        car.Nudge = TrafficRules.NudgeSeconds;
                    }
                    else input = state.ForwardSpeed > 10 ? new VehicleInput(brake: 1, steer: input.Steer) : VehicleInput.Idle;
                }
                else
                {
                    car.Yielding = dwelling;
                    if (!ahead) car.Blocked = 0;
                    if (car.Nudge > 0) input = new VehicleInput(throttle: 0.5, steer: input.Steer);
                }

                v.State = VehicleDynamics.Step(state, input, v.Spec, dt);
                v.State = Collision.Resolve(v.State, v.Spec.Radius, District.SolidsNear(v.State.Position, v.Spec.Radius)).State;
                for (int j = 0; j < Vehicles.Count; j++)
                {
                    if (j == car.Vehicle || j == CurrentVehicleIndex || Vehicles[j].Retired) continue;
                    if (!((Vehicles[j].State.Position - v.State.Position).Length < v.Spec.Radius + Vehicles[j].Spec.Radius))
                        continue;
                    var other = Vehicles[j].State;
                    Collision.Separate(ref v.State, ref other, (v.Spec.Radius + Vehicles[j].Spec.Radius) / 2);
                    Vehicles[j].State = other;
                }
                Vehicles[car.Vehicle] = v;
            }
        }

        /// <summary>A new trip somewhere across town, in the right-hand lane.</summary>
        void Plan(TrafficCar car, Vec2 position)
        {
            car.Path = new List<Vec2>();
            car.Index = 0;
            for (int n = 0; n < 3; n++)
            {
                if (!(PatrolBrain.RandomRoadPoint(District, position, 600, ref Rng) is Vec2 target)) continue;
                var route = District.DrivingRoute(District.Coord(position), District.Coord(target));
                if (route == null || route.Count <= 1) continue;
                if (Life != null)
                {
                    car.Path = StreetLanes.Lane(District, route);
                    var at = Vehicles[car.Vehicle].State;
                    TrimBehind(car.Path, at);
                }
                else car.Path = TrafficRules.Lane(route.Select(District.Center).ToList());
                return;
            }
        }
    }
}
