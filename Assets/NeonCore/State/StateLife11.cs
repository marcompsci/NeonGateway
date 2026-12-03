using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 11 (phase 17): which car a region puts on its roads. Far traffic that respawns near the player outside
    /// Port Aurora takes the place's mix (<see cref="StateDensity"/>): farm trucks and vans in the valley, exotics in
    /// the rich hills, off-roaders and dirt bikes in the mountains. A car already of the local mix keeps its model (no
    /// pointless view rebuilds); Port Aurora keeps the city's own traffic.
    /// </summary>
    public static class RegionalTraffic
    {
        /// <summary>The model a car respawning at `spot` should be (`current` when it already fits or in Port Aurora).</summary>
        public static VehicleID ModelFor(RegionMix mix, VehicleID current, uint salt)
        {
            if (mix.Cars == null || mix.Cars.Length == 0 || mix.Region == "Port Aurora") return current;
            var cars = mix.Cars;
            for (int i = 0; i < cars.Length; i++) if (cars[i] == current) return current;
            uint h = salt * 2654435761u ^ 0x9e3779b9u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            return cars[(int)(h % (uint)cars.Length)];
        }

        /// <summary>The model a car respawning at `spot` should be.</summary>
        public static VehicleID ModelFor(Vec2 spot, VehicleID current, uint salt)
        {
            var b = District.PortAurora.Bounds;
            if (b.Contains(spot)) return current;
            return ModelFor(StateDensity.At(spot), current, salt);
        }
    }

    /// <summary>
    /// Round 11 (phase 17): scenery cars parked along the streets of the state's towns. A small pool (at most
    /// <see cref="MaxCars"/> real, stealable street cars) is kept around the player: kerbside road tiles next to a
    /// sidewalk are found a slice at a time (only in chunks already generated: never makes the main thread build one),
    /// a hashed share of them is used (the region's parked fraction), and the far cars are moved up to new slots. Port
    /// Aurora keeps its own kerbside parking (StreetLife). No allocation per step once the pool is full.
    /// </summary>
    public sealed class StateParking
    {
        public const int MaxCars = 12;
        /// <summary>Tiles looked at per step (the scan is time-sliced).</summary>
        public const int TilesPerStep = 240;
        /// <summary>Scan half-width in tiles (a 23 × 23 tile square: 230 m across).</summary>
        public const int ScanTiles = 11;
        /// <summary>Sim points: new cars appear between these distances from the player (out of the way), and cars
        /// further than <see cref="RecycleDistance"/> are moved up.</summary>
        public const double MinSpawn = 600, MaxSpawn = 1400, RecycleDistance = 1800;
        /// <summary>A parked car pushed this far off its slot (sim points) is left as an ordinary street car.</summary>
        public const double Moved = 48;

        internal struct Spot { public int Vehicle; public int Col, Row; public Vec2 At; }
        internal readonly Spot[] Active = new Spot[MaxCars];
        internal int Count;
        int cursor, centreCol = int.MinValue, centreRow;
        RegionMix mix;
        bool hasMix;
        Vec2 mixAt = new Vec2(double.MaxValue, 0);

        /// <summary>Cars parked by the state now / ever placed / moved up / swapped to the local mix (the smoke reads these).</summary>
        public int Parked => Count;
        public int Placed { get; private set; }
        public int Recycled { get; private set; }
        public int Slots { get; private set; }

        public bool IsParked(int vehicle)
        {
            for (int i = 0; i < Count; i++) if (Active[i].Vehicle == vehicle) return true;
            return false;
        }

        /// <summary>Vehicle index of the n-th parked car (the smoke test).</summary>
        public int VehicleAt(int n) => n >= 0 && n < Count ? Active[n].Vehicle : -1;

        internal RegionMix MixNear(Vec2 p)
        {
            if (!hasMix || (p - mixAt).Length > 640)
            {
                mix = StateDensity.At(p);
                hasMix = true;
                mixAt = p;
            }
            return mix;
        }

        /// <summary>A kerbside slot on sim tile (c, r): a plain road tile outside Port Aurora with a sidewalk beside it,
        /// used if its hash falls under `share`. The car sits 2.6 m from the kerb, along the street.</summary>
        public static bool SlotAt(District d, int c, int r, double share, out Vec2 at, out double heading)
        {
            at = Vec2.Zero; heading = 0;
            if (SolaraFrame.InPortAurora(c, r)) return false;
            if (Peek(c, r) != TileKind.Road) return false;
            if (Hash(c, r, 311) >= share) return false;
            int side = -1;
            // Sim neighbours: (0,-1) north on the sim grid, (0,1), (-1,0), (1,0).
            if (Peek(c, r - 1) == TileKind.Sidewalk) side = 0;
            else if (Peek(c, r + 1) == TileKind.Sidewalk) side = 1;
            else if (Peek(c - 1, r) == TileKind.Sidewalk) side = 2;
            else if (Peek(c + 1, r) == TileKind.Sidewalk) side = 3;
            if (side < 0) return false;
            var rect = d.RectOf(new TileCoord(c, r));
            var centre = rect.Center;
            double off = d.TileSize * 0.5 - 2.6 * SolaraFrame.PointsPerMetre;
            bool flip = Hash(c, r, 313) < 0.5;
            switch (side)
            {
                case 0: at = centre + new Vec2(0, -off); heading = flip ? Math.PI : 0; break;
                case 1: at = centre + new Vec2(0, off); heading = flip ? Math.PI : 0; break;
                case 2: at = centre + new Vec2(-off, 0); heading = flip ? -Math.PI / 2 : Math.PI / 2; break;
                default: at = centre + new Vec2(off, 0); heading = flip ? -Math.PI / 2 : Math.PI / 2; break;
            }
            return true;
        }

        /// <summary>A state tile without generating anything (Rock when its chunk isn't made yet).</summary>
        public static TileKind Peek(int simCol, int simRow)
        {
            int gc = SolaraFrame.GeoColOfSim(simCol), gr = SolaraFrame.GeoRowOfSim(simRow);
            if (!SolaraFrame.InState(gc, gr)) return TileKind.Rock;
            var ch = SolaraTiles.Instance.Peek(gc / StateChunk.N, gr / StateChunk.N);
            return ch == null ? TileKind.Rock : ch.Tile(gc - ch.Col0, gr - ch.Row0);
        }

        static double Hash(int a, int b, int salt)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093 ^ b * 19349663 ^ salt * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xFFFF) / 65536.0;
            }
        }

        internal bool Taken(int c, int r)
        {
            for (int i = 0; i < Count; i++) if (Active[i].Col == c && Active[i].Row == r) return true;
            return false;
        }

        /// <summary>The next tile of the scan square around the player's tile (re-centred when the player moves on).</summary>
        internal bool NextTile(TileCoord me, out int c, out int r)
        {
            if (Math.Abs(me.Col - centreCol) > 3 || Math.Abs(me.Row - centreRow) > 3)
            {
                centreCol = me.Col; centreRow = me.Row;
            }
            int side = ScanTiles * 2 + 1;
            int n = cursor;
            cursor = (cursor + 1) % (side * side);
            c = centreCol - ScanTiles + n % side;
            r = centreRow - ScanTiles + n / side;
            return true;
        }

        internal void Counted(bool recycled) { Placed++; if (recycled) Recycled++; }
        internal void SlotSeen() => Slots++;
    }

    public sealed partial class City
    {
        /// <summary>Round 11: far traffic respawned with the local region's car (the smoke and the notes read it).</summary>
        public int RegionalSwaps { get; private set; }
        /// <summary>Round 11: state-town parking (null until <see cref="EnableStateParking"/>).</summary>
        public StateParking StateParked { get; private set; }

        /// <summary>Round 11 (phase 17): a traffic car left far behind comes back at `spot`; outside Port Aurora it comes
        /// back as one of the region's cars (a new vehicle record at the same index when the model changes).</summary>
        internal CityVehicle RegionalRespawn(TrafficCar car, CityVehicle v, Vec2 spot)
        {
            car.Path = new List<Vec2>();
            var model = RegionalTraffic.ModelFor(spot, v.Model, (uint)(car.Vehicle * 7919 + RegionalSwaps * 31 + 17));
            if (model == v.Model)
            {
                v.State = new VehicleState(spot, v.State.Heading);
                return v;
            }
            var nv = new CityVehicle(v.Id, model, model.Spec(), new VehicleState(spot, v.State.Heading), false);
            Vehicles[car.Vehicle] = nv;
            RegionalSwaps++;
            return nv;
        }

        /// <summary>Turns on state-town parking (the game calls it once; Port Aurora's own parking is unchanged).</summary>
        public void EnableStateParking() { if (StateParked == null) StateParked = new StateParking(); }

        /// <summary>Round 11 (phase 17): one slice of the state-town parking: releases cars that were taken or shoved,
        /// looks at <see cref="StateParking.TilesPerStep"/> tiles, and parks at most one car.</summary>
        public void StepStateParking()
        {
            var k = StateParked;
            if (k == null || !District.HasOuter) return;
            var me = PlayerPosition;
            // Cars that left their slot (driven off, shoved, wrecked) are ordinary street cars now.
            for (int i = k.Count - 1; i >= 0; i--)
            {
                int vi = k.Active[i].Vehicle;
                var v = vi < Vehicles.Count ? Vehicles[vi] : null;
                bool gone = v == null || v.Retired || v.Owned || v.IsWrecked || CurrentVehicleIndex == vi
                            || (v.State.Position - k.Active[i].At).Length > StateParking.Moved || IsTrafficCar(vi);
                if (!gone) continue;
                k.Active[i] = k.Active[k.Count - 1];
                k.Count--;
            }
            var b = District.PortAurora.Bounds;
            if (b.Contains(me)) return;
            var meTile = District.Coord(me);
            var mix = k.MixNear(me);
            double share = Math.Min(0.6, 0.45 * mix.Parked);
            for (int n = 0; n < StateParking.TilesPerStep; n++)
            {
                k.NextTile(meTile, out int c, out int r);
                if (!StateParking.SlotAt(District, c, r, share, out var at, out double heading)) continue;
                k.SlotSeen();
                double d = (at - me).Length;
                if (d < StateParking.MinSpawn || d > StateParking.MaxSpawn || k.Taken(c, r)) continue;
                if (!ClearOfVehicles(at, 40)) continue;
                ParkAt(k, c, r, at, heading, mix);
                return;   // one car a step at most
            }
        }

        bool IsTrafficCar(int vi)
        {
            for (int t = 0; t < Traffic.Count; t++) if (Traffic[t].Vehicle == vi) return true;
            return false;
        }

        void ParkAt(StateParking k, int c, int r, Vec2 at, double heading, RegionMix mix)
        {
            var me = PlayerPosition;
            uint salt = (uint)(c * 92821 ^ r * 68917);
            var want = mix.Cars[(int)(salt % (uint)mix.Cars.Length)];
            int slot;
            bool recycled = false;
            if (k.Count < StateParking.MaxCars) slot = k.Count++;
            else
            {
                // Move up the farthest one, if it's well out of the way.
                slot = -1;
                double far = StateParking.RecycleDistance;
                for (int i = 0; i < k.Count; i++)
                {
                    double fd = (Vehicles[k.Active[i].Vehicle].State.Position - me).Length;
                    if (fd > far) { far = fd; slot = i; }
                }
                if (slot < 0) return;
                recycled = true;
            }
            int vi;
            if (recycled)
            {
                vi = k.Active[slot].Vehicle;
                var old = Vehicles[vi];
                if (RegionalTraffic.ModelFor(mix, old.Model, salt) == old.Model) old.State = new VehicleState(at, heading);
                else Vehicles[vi] = new CityVehicle(old.Id, want, want.Spec(), new VehicleState(at, heading), false);
            }
            else
            {
                vi = Vehicles.Count;
                Vehicles.Add(new CityVehicle(nextVehicleID++, want, want.Spec(), new VehicleState(at, heading), false));
            }
            k.Active[slot] = new StateParking.Spot { Vehicle = vi, Col = c, Row = r, At = at };
            k.Counted(recycled);
        }
    }
}
