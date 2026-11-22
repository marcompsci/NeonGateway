using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>A named street on the map: a road two (or four) tiles wide along a row or a column.</summary>
    public readonly struct StreetName
    {
        public readonly string Name;
        /// <summary>True: runs east-west along rows `Index`..`Index + Width - 1`; false: north-south along columns.</summary>
        public readonly bool Horizontal;
        public readonly int Index;
        public readonly int Width;
        /// <summary>First and last column (horizontal) or row (vertical) it is called this.</summary>
        public readonly int From, To;

        public StreetName(string name, bool horizontal, int index, int from, int to, int width = 2)
        {
            Name = name; Horizontal = horizontal; Index = index; From = from; To = to; Width = width;
        }

        public bool Covers(TileCoord c) => Horizontal
            ? c.Row >= Index && c.Row < Index + Width && c.Col >= From && c.Col <= To
            : c.Col >= Index && c.Col < Index + Width && c.Row >= From && c.Row <= To;
    }

    public sealed partial class District
    {
        /// <summary>Rows the docks map is moved down by inside the region (the hills were added above it).</summary>
        public const int RegionRowOffset = 16;

        sbyte[] flow;
        string[] landuse;
        StreetName[] streets = Array.Empty<StreetName>();

        /// <summary>The name of a smaller district this one contains at the same world positions (the region holds
        /// Port Aurora Docks), or null. Its building doors work here too.</summary>
        public string Embeds { get; private set; }

        /// <summary>Divided-road direction of a tile: -1 westbound, +1 eastbound, 0 two-way.</summary>
        public int Flow(TileCoord c)
        {
            if (flow == null || c.Col < 0 || c.Col >= Cols || c.Row < 0 || c.Row >= Rows) return 0;
            return flow[c.Row * Cols + c.Col];
        }

        /// <summary>What stands on a tile (architecture or ground use; see RegionLanduse), '.' if unknown.</summary>
        public char Landuse(TileCoord c)
        {
            if (landuse == null || c.Col < 0 || c.Col >= Cols || c.Row < 0 || c.Row >= Rows) return '.';
            return landuse[c.Row][c.Col];
        }

        public bool HasLanduse => landuse != null;

        /// <summary>Street names (for the signs and the map).</summary>
        public IReadOnlyList<StreetName> Streets => streets;

        /// <summary>The street a road tile belongs to (the first that covers it), or null.</summary>
        public string StreetAt(TileCoord c)
        {
            foreach (var s in streets) if (s.Covers(c)) return s.Name;
            return null;
        }

        /// <summary>Extra route cost for driving against a divided road's flow.</summary>
        public const int WrongWayCost = 12;

        bool WrongWay(TileCoord to, int dc) => flow != null && dc != 0 && Flow(to) * dc < 0;

        static readonly Lazy<District> region = new Lazy<District>(BuildPortAurora);

        /// <summary>
        /// Port Aurora: the whole city, 120 × 64 tiles (1.2 × 0.64 km). The docks map sits unchanged in its south-west
        /// (columns 0-35, rows 16-63, the same world positions), with the north hills above it, Ember Hill, Aurora Center
        /// and Brisa Boulevard to the east, the Harborline Expressway, Ironside Terminal and Brightwater Wharf along the
        /// bay, and Tidewater Drive, Gull Point and Sundial Beach on the ocean. Map: Tools/world/gen_region.py.
        /// </summary>
        public static District PortAurora => region.Value;

        /// <summary>A docks-map tile in region coordinates.</summary>
        public static TileCoord FromDocks(TileCoord c) => new TileCoord(c.Col, c.Row + RegionRowOffset);
        public static TileCoord FromDocks(int col, int row) => new TileCoord(col, row + RegionRowOffset);

        static District BuildPortAurora()
        {
            var docks = PortAuroraDocks;
            var grid = new District("Port Aurora", 128, RegionMap, new Zone[0], new Neighborhood[0]);
            var zones = new List<Zone>();
            // Every docks zone keeps its world rectangle.
            foreach (var z in docks.Zones.Values) zones.Add(z);
            Zone Z(ZoneID id, string name, ZoneKind kind, int c0, int c1, int r0, int r1) => new Zone(id, name, kind, grid.RectOf(c0, c1, r0, r1));
            zones.Add(Z(ZoneID.HeightsPark, "Lantern Heights Park", ZoneKind.DropOff, 22, 23, 5, 6));
            zones.Add(Z(ZoneID.EmberSteps, "Ember Hill steps", ZoneKind.DropOff, 52, 52, 20, 21));
            zones.Add(Z(ZoneID.PalomaCourt, "Casa Paloma courtyard", ZoneKind.DropOff, 81, 81, 5, 6));
            zones.Add(Z(ZoneID.AuroraPlaza, "Aurora Plaza", ZoneKind.DropOff, 46, 47, 30, 31));
            zones.Add(Z(ZoneID.SatelliteDiner, "Satellite Diner", ZoneKind.DropOff, 87, 88, 32, 33));
            zones.Add(Z(ZoneID.DriftwoodMotel, "Driftwood Motel", ZoneKind.DropOff, 77, 79, 32, 33));
            zones.Add(Z(ZoneID.SunburstFuel, "Sunburst Fuel", ZoneKind.DropOff, 93, 94, 32, 33));
            zones.Add(Z(ZoneID.IronsideGate, "Ironside Terminal gate", ZoneKind.DropOff, 60, 61, 54, 55));
            zones.Add(Z(ZoneID.WharfMarket, "Brightwater fish market", ZoneKind.DropOff, 80, 82, 57, 58));
            zones.Add(Z(ZoneID.SundialPier, "Sundial Pier", ZoneKind.DropOff, 108, 110, 37, 38));
            // Round 7: the lookout moved to the overlook car park on the cliff edge (Paloma Canyon Road).
            zones.Add(Z(ZoneID.GullLookout, "Gull Point lookout", ZoneKind.DropOff, 105, 106, 12, 13));
            zones.Add(Z(ZoneID.Boardwalk, "Sundial boardwalk", ZoneKind.DropOff, 102, 102, 52, 53));
            // Round 5.
            zones.Add(Z(ZoneID.GarageBrisa, "Brisa park-and-shop garage", ZoneKind.Hideout, 69, 72, 32, 33));
            zones.Add(Z(ZoneID.GarageWharf, "Brightwater parking garage", ZoneKind.Hideout, 95, 101, 54, 57));
            zones.Add(Z(ZoneID.PaintBay, "Low Tide Body & Paint", ZoneKind.DropOff, 77, 80, 40, 40));
            zones.Add(Z(ZoneID.SkatePlaza, "Sundial skate plaza", ZoneKind.DropOff, 103, 108, 43, 48));
            zones.Add(Z(ZoneID.TowYard, "Ironside tow yard", ZoneKind.DropOff, 64, 67, 58, 59));
            zones.Add(Z(ZoneID.LuceroTaqueria, "Lucero Taqueria", ZoneKind.DropOff, 70, 71, 34, 34));
            zones.Add(Z(ZoneID.EmberNoodles, "Ember Noodle Bar", ZoneKind.DropOff, 54, 55, 16, 16));
            zones.Add(Z(ZoneID.DoorPaloma, "Paloma Terrace", ZoneKind.DropOff, 77, 78, 8, 8));
            zones.Add(Z(ZoneID.DoorHeights, "Heights walk-up", ZoneKind.DropOff, 14, 15, 11, 11));
            zones.Add(Z(ZoneID.DoorCinder, "Cinder Street lofts", ZoneKind.DropOff, 46, 47, 8, 8));
            zones.Add(Z(ZoneID.DoorGull, "Gull Point cottages", ZoneKind.DropOff, 100, 100, 20, 21));
            zones.Add(Z(ZoneID.DoorWharf, "Wharf flats", ZoneKind.DropOff, 86, 87, 53, 53));
            zones.Add(Z(ZoneID.DoorEmber, "Ember courts", ZoneKind.DropOff, 62, 63, 24, 24));
            zones.Add(Z(ZoneID.DoorBrisa, "Brisa bungalows", ZoneKind.DropOff, 86, 87, 19, 19));
            zones.Add(Z(ZoneID.DoorBeach, "Sundial beach house", ZoneKind.DropOff, 100, 100, 46, 47));
            zones.Add(Z(ZoneID.BreakdownRidge, "Ridge Road shoulder", ZoneKind.Pickup, 60, 60, 18, 18));
            zones.Add(Z(ZoneID.BreakdownAlba, "Calle Alba kerb", ZoneKind.Pickup, 67, 67, 13, 13));
            zones.Add(Z(ZoneID.BreakdownTide, "Tide Road kerb", ZoneKind.Pickup, 75, 75, 52, 52));
            zones.Add(Z(ZoneID.BreakdownCrest, "Crest Road shoulder", ZoneKind.Pickup, 30, 30, 1, 1));
            // Race checkpoints: across both lanes.
            zones.Add(Z(ZoneID.Cp1, "Crest Road checkpoint", ZoneKind.DropOff, 24, 24, 1, 2));
            zones.Add(Z(ZoneID.Cp2, "Wick Street checkpoint", ZoneKind.DropOff, 50, 51, 12, 12));
            zones.Add(Z(ZoneID.Cp3, "Cinder Street checkpoint", ZoneKind.DropOff, 66, 66, 9, 10));
            zones.Add(Z(ZoneID.Cp4, "Ridge Road finish", ZoneKind.DropOff, 88, 88, 17, 18));
            zones.Add(Z(ZoneID.Cp5, "Harbor Avenue checkpoint", ZoneKind.DropOff, 56, 56, 36, 37));
            zones.Add(Z(ZoneID.Cp6, "Brisa Boulevard checkpoint", ZoneKind.DropOff, 80, 80, 35, 38));
            zones.Add(Z(ZoneID.Cp7, "Tidewater Drive checkpoint", ZoneKind.DropOff, 98, 99, 30, 30));
            zones.Add(Z(ZoneID.Cp8, "Tide Road finish", ZoneKind.DropOff, 90, 90, 51, 52));
            zones.Add(Z(ZoneID.Cp9, "Harborline checkpoint west", ZoneKind.DropOff, 60, 60, 47, 48));
            zones.Add(Z(ZoneID.Cp10, "Harborline checkpoint east", ZoneKind.DropOff, 88, 88, 47, 48));
            zones.Add(Z(ZoneID.Cp11, "Tidewater Drive south checkpoint", ZoneKind.DropOff, 98, 99, 40, 40));
            zones.Add(Z(ZoneID.Cp12, "Gull Point finish", ZoneKind.DropOff, 98, 99, 14, 14));

            Neighborhood N(string name, int c0, int c1, int r0, int r1) => new Neighborhood(name, grid.RectOf(c0, c1, r0, r1));
            int o = RegionRowOffset;
            var neighborhoods = new List<Neighborhood>
            {
                // The docks neighbourhoods first (same world rectangles, clipped where the new city begins).
                N("The Alleys", 1, 9, 17 + o, 27 + o),
                N("Safehouse Row", 12, 22, 17 + o, 19 + o),
                N("Customs Yard", 20, 22, 38 + o, 41 + o),
                N("The Docks", 0, 35, 38 + o, 47 + o),
                N("Hillside", 0, 35, 0 + o, 16 + o),
                N("East Harbor", 24, 35, 17 + o, 37 + o),
                N("Downtown", 0, 23, 20 + o, 37 + o),
                // The new city.
                N("Lantern Heights", 0, 41, 0, 15),
                N("Ember Hill", 42, 73, 0, 15),
                N("Ember Hill", 36, 65, 16, 26),
                N("Paloma Hills", 74, 97, 0, 15),
                N("Paloma Hills", 66, 97, 16, 33),
                N("Aurora Center", 36, 65, 27, 43),
                N("Brisa Boulevard", 66, 97, 34, 43),
                N("Harborline Expressway", 36, 97, 44, 49),
                N("Ironside Terminal", 36, 69, 50, 63),
                N("Brightwater Wharf", 70, 97, 50, 63),
                N("Gull Point", 98, 119, 0, 26),
                N("Sundial Beach", 98, 119, 27, 63),
            };

            var d = new District("Port Aurora", 128, RegionMap, zones, neighborhoods);
            d.Embeds = docks.Name;
            d.landuse = RegionLanduse;
            // The expressway's carriageways: westbound on the north side, eastbound on the south (drive on the right).
            d.flow = new sbyte[d.Cols * d.Rows];
            for (int c = 42; c <= 95; c++)
            {
                foreach (int r in new[] { 44, 45 }) if (d.Tile(new TileCoord(c, r)) == TileKind.Highway) d.flow[r * d.Cols + c] = -1;
                foreach (int r in new[] { 47, 48 }) if (d.Tile(new TileCoord(c, r)) == TileKind.Highway) d.flow[r * d.Cols + c] = 1;
            }
            d.streets = new[]
            {
                // East-west.
                new StreetName("Crest Road", true, 1, 1, 97),
                new StreetName("Cinder Street", true, 9, 1, 97),
                new StreetName("Ridge Road", true, 17, 2, 97),
                new StreetName("Overlook Street", true, 25, 2, 97),
                new StreetName("Harbor Avenue", true, 36, 1, 65),
                new StreetName("Brisa Boulevard", true, 35, 66, 97, 4),
                new StreetName("Signal Street", true, 44, 1, 35),
                new StreetName("Harborline Expressway", true, 44, 36, 97, 5),
                new StreetName("Tide Road", true, 51, 1, 99),
                // North-south.
                new StreetName("Kettle Street", false, 2, 1, 52),
                new StreetName("Marlin Street", false, 10, 1, 52),
                new StreetName("Neon Row", false, 18, 1, 52),
                new StreetName("Pine Street", false, 26, 1, 52),
                new StreetName("Beacon Street", false, 34, 1, 52),
                new StreetName("Gaslight Street", false, 42, 1, 42),
                new StreetName("Wick Street", false, 50, 1, 43),
                new StreetName("Zenith Avenue", false, 58, 1, 52),
                new StreetName("Calle Alba", false, 66, 1, 50),
                new StreetName("Calle Lucero", false, 74, 1, 43),
                new StreetName("Ocaso Avenue", false, 82, 1, 52),
                new StreetName("Marisma Avenue", false, 90, 1, 50),
                new StreetName("Tidewater Drive", false, 98, 1, 52),
            };
            // Round 7: Paloma Canyon Road's straight runs (Content/PortAuroraRound7.cs).
            var named = new List<StreetName>(d.streets);
            named.AddRange(Canyon.StreetNames());
            d.streets = named.ToArray();
            return d;
        }

        static readonly Lazy<IReadOnlyList<ParkedSpawn>> regionParked = new Lazy<IReadOnlyList<ParkedSpawn>>(() =>
        {
            var list = new List<ParkedSpawn>();
            foreach (var p in DocksParked) list.Add(new ParkedSpawn(p.Model, FromDocks(p.Tile), p.Heading));
            const double N = Math.PI / 2, S = -Math.PI / 2;
            // Car parks: nose in to the bays (offsets in points from the tile centre).
            void Bay(VehicleID m, int c, int r, double heading, double dx = 0, double dy = 0) =>
                list.Add(new ParkedSpawn(m, new TileCoord(c, r), heading, new Vec2(dx, dy)));
            Bay(VehicleID.Seabreeze, 70, 33, N, 0, -30);        // Brisa strip mall
            Bay(VehicleID.Summit, 72, 33, N, 0, -30);
            Bay(VehicleID.Dorado, 77, 32, S, 0, 30);            // Driftwood Motel
            Bay(VehicleID.Solace, 79, 33, N, 0, -30);
            Bay(VehicleID.Flicker, 88, 30, 0);                  // Satellite Diner
            Bay(VehicleID.Ridgeback, 95, 32, N);                // Sunburst Fuel, at a pump
            Bay(VehicleID.Vesper, 78, 40, S, 0, 28);            // the south strip
            Bay(VehicleID.Seabreeze, 86, 40, S, 0, 28);
            Bay(VehicleID.Summit, 94, 40, S, 0, 28);
            Bay(VehicleID.Dorado, 99, 55, 0);                   // the beach car park
            Bay(VehicleID.Flicker, 101, 56, N);
            Bay(VehicleID.Solace, 109, 13, 0);                 // Gull Point overlook, nose to the view (round 7)
            Bay(VehicleID.Ridgeback, 96, 55, N);                // the wharf car park
            Bay(VehicleID.Vesper, 65, 22, N);                   // up on Ember Hill
            Bay(VehicleID.Dorado, 20, 3, 0);                    // Lantern Heights
            return list;
        });

        /// <summary>Vehicles waiting around the region: the docks ones plus car parks across the new city.</summary>
        public static IReadOnlyList<ParkedSpawn> RegionParked => regionParked.Value;

        /// <summary>The alley dealer, at the same spot as on the docks map.</summary>
        public static TileCoord RegionDealer => FromDocks(DocksDealer);

        static readonly Lazy<IReadOnlyList<PickupSpawn>> regionPickups = new Lazy<IReadOnlyList<PickupSpawn>>(() =>
        {
            var list = new List<PickupSpawn>();
            foreach (var p in DocksPickups) list.Add(new PickupSpawn(p.Weapon, p.Ammo, FromDocks(p.Tile)));
            list.Add(new PickupSpawn(WeaponID.Pistol, 24, new TileCoord(104, 14)));   // Gull Point overlook (round 7)
            list.Add(new PickupSpawn(WeaponID.Smg, 60, new TileCoord(66, 57)));       // behind the terminal office
            return list;
        });

        /// <summary>Weapons lying around the region.</summary>
        public static IReadOnlyList<PickupSpawn> RegionPickups => regionPickups.Value;
    }
}
