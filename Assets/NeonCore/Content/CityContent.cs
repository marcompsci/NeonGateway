using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A car or bike waiting at the kerb when a run starts. Anyone can get in.</summary>
    public readonly struct ParkedSpawn : IEquatable<ParkedSpawn>
    {
        public readonly VehicleID Model;
        public readonly TileCoord Tile;
        /// <summary>Radians, 0 = east, π/2 = north.</summary>
        public readonly double Heading;

        /// <summary>From the tile centre, in points (a bay in a car park). Zero on the docks map.</summary>
        public readonly Vec2 Offset;

        public ParkedSpawn(VehicleID model, TileCoord tile, double heading)
        {
            Model = model;
            Tile = tile;
            Heading = heading;
            Offset = Vec2.Zero;
        }

        public ParkedSpawn(VehicleID model, TileCoord tile, double heading, Vec2 offset)
        {
            Model = model;
            Tile = tile;
            Heading = heading;
            Offset = offset;
        }

        public bool Equals(ParkedSpawn o) => Model == o.Model && Tile == o.Tile && Heading == o.Heading && Offset == o.Offset;
        public override bool Equals(object obj) => obj is ParkedSpawn o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Model, Tile, Heading, Offset);
    }

    /// <summary>A weapon lying somewhere in the district. It comes back a while after it's taken.</summary>
    public readonly struct PickupSpawn : IEquatable<PickupSpawn>
    {
        public readonly WeaponID Weapon;
        public readonly int Ammo;
        public readonly TileCoord Tile;

        public PickupSpawn(WeaponID weapon, int ammo, TileCoord tile)
        {
            Weapon = weapon;
            Ammo = ammo;
            Tile = tile;
        }

        public bool Equals(PickupSpawn o) => Weapon == o.Weapon && Ammo == o.Ammo && Tile == o.Tile;
        public override bool Equals(object obj) => obj is PickupSpawn o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Weapon, Ammo, Tile);
    }

    public sealed partial class District
    {
        /// <summary>Vehicles parked on the sidewalks of Port Aurora Docks, all off the roads.</summary>
        public static readonly IReadOnlyList<ParkedSpawn> DocksParked = new[]
        {
            new ParkedSpawn(VehicleID.Dorado, new TileCoord(1, 24), Math.PI / 2),
            new ParkedSpawn(VehicleID.Ridgeback, new TileCoord(12, 25), Math.PI / 2),
            new ParkedSpawn(VehicleID.Flicker, new TileCoord(17, 24), Math.PI / 2),
            new ParkedSpawn(VehicleID.Dorado, new TileCoord(20, 25), -Math.PI / 2),
            new ParkedSpawn(VehicleID.Flicker, new TileCoord(6, 30), 0),
            new ParkedSpawn(VehicleID.Dorado, new TileCoord(12, 32), Math.PI / 2),
            new ParkedSpawn(VehicleID.Ridgeback, new TileCoord(2, 41), Math.PI / 2),
            new ParkedSpawn(VehicleID.Flicker, new TileCoord(17, 43), Math.PI),
            new ParkedSpawn(VehicleID.Dorado, new TileCoord(21, 34), 0),
            new ParkedSpawn(VehicleID.Dorado, new TileCoord(9, 37), 0),
            // Up the hill and out east.
            new ParkedSpawn(VehicleID.Ridgeback, new TileCoord(1, 6), Math.PI / 2),
            new ParkedSpawn(VehicleID.Flicker, new TileCoord(25, 5), Math.PI / 2),
            new ParkedSpawn(VehicleID.Dorado, new TileCoord(36, 24), -Math.PI / 2),
        };

        /// <summary>Where the alley dealer stands: the back end of the night-market lane.</summary>
        public static readonly TileCoord DocksDealer = new TileCoord(8, 18);

        /// <summary>Weapons lying around the district.</summary>
        public static readonly IReadOnlyList<PickupSpawn> DocksPickups = new[]
        {
            new PickupSpawn(WeaponID.Pistol, 24, new TileCoord(7, 25)),
            new PickupSpawn(WeaponID.Pistol, 24, new TileCoord(13, 31)),
            new PickupSpawn(WeaponID.Smg, 60, new TileCoord(10, 41)),
            new PickupSpawn(WeaponID.Shotgun, 8, new TileCoord(22, 43)),
            new PickupSpawn(WeaponID.Pistol, 24, new TileCoord(22, 13)),      // Overlook Park
        };
    }
}
