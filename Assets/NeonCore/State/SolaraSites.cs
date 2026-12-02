using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// A place built for the content (a junkyard, a mansion, a cabin, a hospital...): a lot beside a road, joined to
    /// it by a short drive. The anchor point is the lot's gate - always a drivable tile connected to the road network.
    /// </summary>
    public sealed class StateSite
    {
        public readonly AnchorKind Kind;
        public readonly int Index;
        public readonly string Name, Region;
        /// <summary>The gate (anchor) in geo km, and the road point the drive starts from.</summary>
        public readonly double GateX, GateY, RoadX, RoadY;
        /// <summary>Axis the lot extends along from the gate: 0 east, 1 north, 2 west, 3 south (geo).</summary>
        public readonly int Facing;
        /// <summary>Lot size in tiles: Width across the facing axis, Depth along it.</summary>
        public readonly int Width, Depth;
        /// <summary>Geo tile of the gate.</summary>
        public readonly int GateCol, GateRow;

        public StateSite(AnchorKind kind, int index, string name, string region, double gx, double gy, double rx, double ry, int facing, int width, int depth)
        {
            Kind = kind; Index = index; Name = name; Region = region; GateX = gx; GateY = gy; RoadX = rx; RoadY = ry;
            Facing = facing; Width = width; Depth = depth;
            GateCol = SolaraFrame.GeoCol(gx); GateRow = SolaraFrame.GeoRow(gy);
        }

        /// <summary>Round 10 garages: apron tiles in front of the workshop and how deep the drive-in bay goes.</summary>
        public const int GarageApron = 3, GarageBayDepth = 2;

        /// <summary>Round 10: true for the repair, tuning and body shops (lots with a drive-in bay).</summary>
        public bool IsGarage => Kind == AnchorKind.RepairShop || Kind == AnchorKind.TuneShop || Kind == AnchorKind.BodyShop;

        /// <summary>Round 10: the middle of a garage's drive-in bay in sim points (the gate for other sites).</summary>
        public Vec2 BaySimPosition
        {
            get
            {
                if (!IsGarage) return SimPosition;
                Step(out int dc, out int dr);
                int c = GateCol + dc * (GarageApron + GarageBayDepth / 2), r = GateRow + dr * (GarageApron + GarageBayDepth / 2);
                var s = SolaraFrame.SimOfGeo(c, r);
                return new Vec2((s.Col + 0.5) * SolaraFrame.TilePoints, (63 - s.Row + 0.5) * SolaraFrame.TilePoints);
            }
        }

        /// <summary>Unit step (geo tiles: +col east, +row south) of the facing axis.</summary>
        public void Step(out int dc, out int dr)
        {
            dc = Facing == 0 ? 1 : Facing == 2 ? -1 : 0;
            dr = Facing == 1 ? -1 : Facing == 3 ? 1 : 0;
        }

        /// <summary>The lot's tile bounds (inclusive).</summary>
        public void Bounds(out int c0, out int r0, out int c1, out int r1)
        {
            Step(out int dc, out int dr);
            int half = Width / 2;
            int ac = GateCol, ar = GateRow;
            int bc = GateCol + dc * (Depth - 1), br = GateRow + dr * (Depth - 1);
            if (dc != 0) { c0 = Math.Min(ac, bc); c1 = Math.Max(ac, bc); r0 = GateRow - half; r1 = r0 + Width - 1; }
            else { r0 = Math.Min(ar, br); r1 = Math.Max(ar, br); c0 = GateCol - half; c1 = c0 + Width - 1; }
        }

        /// <summary>Sim position of the gate (the anchor) and the heading into the lot.</summary>
        public Vec2 SimPosition
        {
            get
            {
                var c = SolaraFrame.SimOfGeo(GateCol, GateRow);
                return new Vec2((c.Col + 0.5) * SolaraFrame.TilePoints, (63 - c.Row + 0.5) * SolaraFrame.TilePoints);
            }
        }

        public double SimHeading
        {
            get
            {
                Step(out int dc, out int dr);
                return SolaraFrame.SimHeading(dc, -dr);
            }
        }

        /// <summary>The tile a site puts at geo tile (col, row) inside its lot (`depth` from the gate, `side` across).</summary>
        public TileKind LotTile(int depth, int side)
        {
            int w = Width, d = Depth;
            bool edge = side == 0 || side == w - 1 || depth == d - 1;
            int mid = w / 2;
            switch (Kind)
            {
                case AnchorKind.Junkyard:
                    if (depth == 0) return TileKind.Dock;
                    if (edge) return TileKind.Fence;
                    if (depth >= 2 && (side % 3 == 1) && depth < d - 2 && side != mid) return TileKind.Container;   // wreck stacks
                    return TileKind.Dock;
                case AnchorKind.ImpoundLot:
                    if (depth == 0) return TileKind.Plaza;
                    if (edge) return TileKind.Fence;
                    if (depth == d - 2 && side >= 1 && side <= 3) return TileKind.Building;                         // the booth
                    return TileKind.Plaza;
                case AnchorKind.Mansion:
                    if (depth <= 1 || side == mid) return TileKind.Plaza;                                           // gate and drive
                    if (depth >= d - 6 && depth <= d - 2 && side >= 1 && side <= w - 2 && Math.Abs(side - mid) > 1) return TileKind.Building;
                    return TileKind.Grass;
                case AnchorKind.House:
                case AnchorKind.StashHouse:
                    if (depth == 0 || side == mid) return TileKind.Plaza;
                    if (depth >= d - 3 && depth <= d - 2 && side >= 1 && side <= w - 2 && side != mid) return TileKind.Building;
                    return TileKind.Grass;
                case AnchorKind.MountainCabin:
                    if (depth <= 1 || side == mid) return TileKind.Grass;
                    if (depth >= d - 3 && depth <= d - 2 && Math.Abs(side - mid) == 1) return TileKind.Building;
                    return TileKind.Grass;
                case AnchorKind.Warehouse:
                    if (depth <= 1) return TileKind.Dock;
                    if (edge) return TileKind.Fence;
                    if (depth >= 3 && depth <= d - 2 && side >= 1 && side <= w - 2 && side != mid) return TileKind.Building;
                    return TileKind.Dock;
                case AnchorKind.Hood:
                case AnchorKind.SideMission:
                    return TileKind.Plaza;
                case AnchorKind.Airfield:
                    return side >= mid - 2 && side <= mid + 2 ? TileKind.Plaza : TileKind.Grass;                      // the runway
                case AnchorKind.Helipad:
                    return TileKind.Plaza;
                case AnchorKind.WatchHideout:
                    if (depth == d - 1 || ((side == 0 || side == w - 1) && depth >= 1)) return TileKind.Building;   // a walled nook
                    return TileKind.Alley;
                case AnchorKind.Hospital:
                case AnchorKind.Jail:
                    if (depth <= 1) return TileKind.Plaza;
                    if (Kind == AnchorKind.Jail && edge) return TileKind.Fence;
                    if (depth >= 3 && side >= 1 && side <= w - 2 && depth <= d - 2) return TileKind.Building;
                    return TileKind.Plaza;
                case AnchorKind.GunShop:
                case AnchorKind.Fence:
                    if (depth == 0) return TileKind.Sidewalk;
                    if (depth >= 1 && depth <= d - 1 && side >= 1 && side <= w - 2) return TileKind.Building;
                    return TileKind.Sidewalk;
                case AnchorKind.Overlook:
                    if (depth == d - 1) return TileKind.Fence;
                    return TileKind.Plaza;
                case AnchorKind.RepairShop:
                case AnchorKind.TuneShop:
                case AnchorKind.BodyShop:
                    // Round 10 garages: an apron, then a U-shaped workshop whose middle is the drive-in bay (open
                    // ground two tiles deep under the roller door); grass round the back.
                    if (depth < GarageApron) return TileKind.Plaza;
                    if (depth >= d - 1 || side == 0 || side == w - 1) return TileKind.Grass;
                    if (side == mid && depth < GarageApron + GarageBayDepth) return TileKind.Plaza;
                    return TileKind.Building;
                case AnchorKind.RaceMeet:
                    // Round 10: a big open lot (late-night meets): fenced at the back and the sides past the entrance.
                    if (depth == d - 1 || ((side == 0 || side == w - 1) && depth >= 2)) return TileKind.Fence;
                    return TileKind.Dock;
                default:
                    return TileKind.Plaza;
            }
        }
    }

    /// <summary>Round 9: every content site on the state map (the anchors registered in <see cref="StateAnchors"/>).</summary>
    public static class SolaraSites
    {
        static readonly Lazy<List<StateSite>> all = new Lazy<List<StateSite>>(Build);
        public static IReadOnlyList<StateSite> All => all.Value;

        /// <summary>(kind, name, region, x, y, road or null for the nearest, lot width, depth) - x/y is roughly where
        /// the lot should be; it is set beside the named road on that side.</summary>
        static readonly (AnchorKind kind, string name, string region, double x, double y, string road, int w, int d)[] Specs =
        {
            // Junkyards (≥4 across the state).
            (AnchorKind.Junkyard, "Ironside Salvage", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Junkyard, "Crusher's Yard", "East Bay", 2.95, -0.75, "Eastshore Freeway", 14, 12),
            (AnchorKind.Junkyard, "Dustbowl Wreckers", "Harvest Valley", 8.25, -5.3, "Orchard Highway", 14, 12),
            (AnchorKind.Junkyard, "Bone Orchard Auto", "Ember Desert", 15.1, -11.6, "Dust Road", 16, 14),
            (AnchorKind.Junkyard, "Longshore Scrap", "Starline Basin", 14.15, -16.2, "Citrine Freeway", 14, 12),
            (AnchorKind.Junkyard, "Cinnabar Pick-a-Part", "Hesper Highlands", -0.05, 13.75, "Valley Interstate", 14, 12),
            // Impound lots: one per big city.
            (AnchorKind.ImpoundLot, "Port Aurora Police Impound", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.ImpoundLot, "Ironoak Police Impound", "East Bay", 2.15, 0.05, "Eastshore Freeway", 12, 12),
            (AnchorKind.ImpoundLot, "San Lumen Tow Lot", "Lumen Valley", 3.75, -5.65, "Eastshore Freeway", 12, 12),
            (AnchorKind.ImpoundLot, "Kingsfork County Impound", "Harvest Valley", 3.8, 5.2, "Valley Interstate", 12, 12),
            (AnchorKind.ImpoundLot, "Ashgrove City Impound", "Harvest Valley", 9.05, -5.35, "Orchard Highway", 12, 12),
            (AnchorKind.ImpoundLot, "Starline Police Impound", "Starline Basin", 13.65, -14.45, "Sunbelt Interstate", 12, 12),
            // Mansions.
            (AnchorKind.Mansion, "Paloma Hills estate", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Mansion, "Atherleigh Manor", "The Peninsula", 0.36, -4.05, "Atherleigh Avenue", 13, 16),
            (AnchorKind.Mansion, "Whitcombe House", "The Peninsula", 0.66, -4.45, "Atherleigh Avenue", 13, 16),
            (AnchorKind.Mansion, "Cypress Bluff Villa", "The Peninsula", 0.2, -4.35, "Atherleigh Boulevard", 13, 16),
            (AnchorKind.Mansion, "Velvet Crest", "Starline Basin", 11.95, -13.98, "Velvet Hills Avenue", 13, 16),
            (AnchorKind.Mansion, "Casa Estrella", "Starline Basin", 12.28, -14.16, "Velvet Hills Boulevard", 13, 16),
            (AnchorKind.Mansion, "Skyline Glass House", "Starline Basin", 12.35, -13.93, "Velvet Drive", 13, 16),
            (AnchorKind.Mansion, "Cielo Point House", "Starline Basin", 10.75, -14.16, "Cielo Cliffs Boulevard", 13, 14),
            (AnchorKind.Mansion, "Seacliff Modern", "Starline Basin", 11.3, -14.2, "Coastline Highway", 13, 14),
            (AnchorKind.Mansion, "Marisol Ranch House", "Grand Sur Coast", 7.4, -12.55, "Marisol Hills Boulevard", 13, 16),
            (AnchorKind.Mansion, "Willow Cove Waterhouse", "North Bay", -1.3, 2.7, "Willow Cove Boulevard", 13, 14),
            (AnchorKind.Mansion, "Wildwood Estate", "Harvest Valley", 9.6, -3.6, "Wildwood Boulevard", 13, 16),
            (AnchorKind.Mansion, "Calima Desert Villa", "Ember Desert", 17.75, -15.7, "Calima Springs Boulevard", 13, 14),
            // Ordinary houses.
            (AnchorKind.House, "Lantern Heights row house", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.House, "Fogcrest bungalow", "The Peninsula", -0.65, -1.7, "Fogcrest Avenue", 9, 9),
            (AnchorKind.House, "Bayshore duplex", "The Peninsula", 0.08, -1.88, "Bayshore Heights Avenue", 9, 9),
            (AnchorKind.House, "Cerezo ranch house", "East Bay", 3.12, -2.36, "Cerezo Avenue", 9, 9),
            (AnchorKind.House, "Wardhaven split-level", "East Bay", 3.38, -3.3, "Wardhaven Avenue", 9, 9),
            (AnchorKind.House, "Carillon craftsman", "East Bay", 2.65, 0.95, "Carillon Heights Avenue", 9, 9),
            (AnchorKind.House, "Almond Creek tract house", "East Bay", 4.5, 0.5, "Almond Creek Avenue", 9, 9),
            (AnchorKind.House, "Rosalind cottage", "North Bay", -2.35, 5.65, "Rosalind Avenue", 9, 9),
            (AnchorKind.House, "Kingsfork bungalow", "Harvest Valley", 5.0, 6.05, "Kingsfork Gardens Avenue", 9, 9),
            (AnchorKind.House, "Marquee District bungalow", "Harvest Valley", 9.25, -3.9, "Marquee District Avenue", 9, 9),
            (AnchorKind.House, "Clover ranch house", "Harvest Valley", 10.35, -4.25, "Clover Avenue", 9, 9),
            (AnchorKind.House, "Modestia farmhouse", "Harvest Valley", 6.8, -1.15, "Modestia Avenue", 9, 9),
            (AnchorKind.House, "Derrickton shotgun house", "Harvest Valley", 9.9, -9.35, "Derrickton Avenue", 9, 9),
            (AnchorKind.House, "Orangewood stucco house", "Starline Basin", 13.95, -14.55, "Orangewood Avenue", 9, 9),
            (AnchorKind.House, "Sunfield Valley ranch", "Starline Basin", 11.7, -13.2, "Sunfield Valley Avenue", 9, 9),
            (AnchorKind.House, "Citrine townhouse", "Starline Basin", 14.5, -16.95, "Citrine Avenue", 9, 9),
            (AnchorKind.House, "Santa Brisa surf shack", "Grand Sur Coast", 1.35, -5.7, "Santa Brisa Avenue", 9, 9),
            (AnchorKind.House, "Mission Oaks adobe", "Grand Sur Coast", 5.8, -10.3, "Mission Oaks Avenue", 9, 9),
            // Grizzly Mountains cabins (≥6).
            (AnchorKind.MountainCabin, "Cedar Notch cabin", "Grizzly Mountains", 6.4, 6.08, "Grizzly Pass Highway", 9, 10),
            (AnchorKind.MountainCabin, "Mirrormere boathouse", "Grizzly Mountains", 7.05, 5.0, "Mirrormere Loop", 9, 10),
            (AnchorKind.MountainCabin, "Bearpaw trapper's cabin", "Grizzly Mountains", 9.6, -1.05, "Granite Pass Road", 9, 10),
            (AnchorKind.MountainCabin, "Granite Crown hut", "Grizzly Mountains", 11.45, -0.7, "Granite Pass Road", 9, 10),
            (AnchorKind.MountainCabin, "Titan Grove ranger cabin", "Grizzly Mountains", 11.95, -4.05, "Titan Grove Road", 9, 10),
            (AnchorKind.MountainCabin, "Silverpine line shack", "Grizzly Mountains", 10.05, 2.75, "Silverpine Highway", 9, 10),
            (AnchorKind.MountainCabin, "Tusk Ridge chalet", "Grizzly Mountains", 13.4, -1.3, "Silverpine Highway", 9, 10),
            (AnchorKind.MountainCabin, "Hesper lookout cabin", "Hesper Highlands", 1.15, 16.05, "Hesper Road", 9, 10),
            // Abandoned warehouses.
            (AnchorKind.Warehouse, "Old Ironside warehouse", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Warehouse, "Clocktower cannery", "Aurora Bay", 0.32, -0.5, "Clocktower Flats Avenue", 12, 14),
            (AnchorKind.Warehouse, "Shipwright dry store", "East Bay", 2.55, 1.85, "Shipwright Boulevard", 12, 14),
            (AnchorKind.Warehouse, "Deltaport grain shed", "Harvest Valley", 5.5, 1.05, "Deltaport Boulevard", 12, 14),
            (AnchorKind.Warehouse, "Inland Reach depot", "Starline Basin", 14.6, -14.1, "Inland Reach Avenue", 12, 14),
            (AnchorKind.Warehouse, "Longshore bonded store", "Starline Basin", 13.8, -15.9, "Longshore Avenue", 12, 14),
            (AnchorKind.Warehouse, "Cinder Flats freight barn", "Ember Desert", 14.95, -11.05, "Cinder Flats Boulevard", 12, 14),
            // Hoods (centres) and their stash houses.
            (AnchorKind.Hood, "Cinder Row", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Hood, "Anchor Point", "Aurora Bay", 0.27, -1.2, "Anchor Point Avenue", 6, 6),
            (AnchorKind.Hood, "Foundry Flats", "East Bay", 2.9, -0.95, "Foundry Flats Avenue", 6, 6),
            (AnchorKind.Hood, "Deltaport Eastside", "Harvest Valley", 5.4, 1.15, "Deltaport Avenue", 6, 6),
            (AnchorKind.Hood, "Ashgrove Westside", "Harvest Valley", 8.65, -4.8, "Ashgrove Westside Avenue", 6, 6),
            (AnchorKind.Hood, "Low Flats", "Starline Basin", 13.4, -15.1, "Low Flats Avenue", 6, 6),
            (AnchorKind.StashHouse, "Cinder Row stash house", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.StashHouse, "Anchor Point stash house", "Aurora Bay", 0.17, -1.35, "Anchor Point Avenue", 9, 9),
            (AnchorKind.StashHouse, "Foundry Flats stash house", "East Bay", 2.8, -1.1, "Foundry Flats Avenue", 9, 9),
            (AnchorKind.StashHouse, "Deltaport stash house", "Harvest Valley", 5.25, 1.25, "Deltaport Avenue", 9, 9),
            (AnchorKind.StashHouse, "Westside stash house", "Harvest Valley", 8.55, -4.95, "Ashgrove Westside Avenue", 9, 9),
            (AnchorKind.StashHouse, "Low Flats stash house", "Starline Basin", 13.3, -15.25, "Low Flats Avenue", 9, 9),
            // Airfields (runway starts) and helipads.
            (AnchorKind.Airfield, "Bayshore International", "The Peninsula", 0.95, -2.62, "Bayline Freeway", 12, 90),
            (AnchorKind.Airfield, "Ashgrove Air Terminal", "Harvest Valley", 10.0, -5.3, "Clover Road", 10, 80),
            (AnchorKind.Airfield, "Kingsfork Executive", "Harvest Valley", 3.65, 6.4, "Valley Interstate", 10, 70),
            (AnchorKind.Airfield, "Calima Desert Strip", "Ember Desert", 18.4, -15.0, "Sunbelt Interstate", 10, 70),
            (AnchorKind.Airfield, "Cinder Flats Airstrip", "Ember Desert", 15.4, -10.6, "Dust Road", 10, 60),
            (AnchorKind.Airfield, "Starline Field", "Starline Basin", 13.4, -14.75, "Citrine Freeway", 12, 80),
            (AnchorKind.Helipad, "Aurora Center helipad", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Helipad, "San Lumen Tower pad", "Lumen Valley", 3.2, -5.95, "San Lumen Avenue", 5, 5),
            (AnchorKind.Helipad, "Ironoak Harbor pad", "East Bay", 2.62, -0.35, "Ironoak Boulevard", 5, 5),
            (AnchorKind.Helipad, "Starline Plaza pad", "Starline Basin", 13.05, -14.35, "Starline Avenue", 5, 5),
            (AnchorKind.Helipad, "Ashgrove General pad", "Harvest Valley", 9.4, -4.5, "Ashgrove Avenue", 5, 5),
            (AnchorKind.Helipad, "Mirrormere rescue pad", "Grizzly Mountains", 7.95, 6.35, "Grizzly Pass Highway", 5, 5),
            (AnchorKind.Helipad, "Calima Springs pad", "Ember Desert", 17.4, -15.45, "Calima Springs Avenue", 5, 5),
            // Watch hideouts (hidden nooks).
            (AnchorKind.WatchHideout, "Gull Point lookout", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.WatchHideout, "Under the Tidegate", "Aurora Bay", 0.38, -0.24, "Tidegate Bridge", 4, 5),
            (AnchorKind.WatchHideout, "Fogcrest culvert", "The Peninsula", -1.0, -2.6, "Coastline Highway", 4, 5),
            (AnchorKind.WatchHideout, "Vinara wine cave", "Vinara Valley", 0.75, 6.6, "Vinara Road", 4, 5),
            (AnchorKind.WatchHideout, "Hollow Gardens grotto", "Harvest Valley", 8.95, -4.25, "Ashgrove Avenue", 4, 5),
            (AnchorKind.WatchHideout, "Kodiak ice hollow", "Grizzly Mountains", 12.95, -4.35, "Titan Grove Road", 4, 5),
            (AnchorKind.WatchHideout, "Starline sign service shed", "Starline Basin", 12.25, -13.78, "Starline Sign Road", 4, 5),
            (AnchorKind.WatchHideout, "Furnace Wells mine adit", "Furnace Basin", 17.2, -5.9, "Furnace Road", 4, 5),
            (AnchorKind.WatchHideout, "Redwood Hollow burl", "Titan Coast", -6.15, 14.15, "Coastline Highway North", 4, 5),
            // Hospitals.
            (AnchorKind.Hospital, "Aurora General", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Hospital, "Ironoak Mercy", "East Bay", 2.7, -0.15, "Ironoak Avenue", 12, 12),
            (AnchorKind.Hospital, "San Lumen Medical Center", "Lumen Valley", 3.45, -6.15, "San Lumen Avenue", 12, 12),
            (AnchorKind.Hospital, "Kingsfork Capitol Hospital", "Harvest Valley", 4.4, 5.5, "Kingsfork Avenue", 12, 12),
            (AnchorKind.Hospital, "Ashgrove Community General", "Harvest Valley", 9.45, -4.55, "Ashgrove Boulevard", 12, 12),
            (AnchorKind.Hospital, "Starline Saints Hospital", "Starline Basin", 12.8, -14.5, "Starline Boulevard", 12, 12),
            (AnchorKind.Hospital, "Puerto Sol Bayside", "Starline Basin", 15.15, -18.35, "Puerto Sol Avenue", 12, 12),
            (AnchorKind.Hospital, "Cinnabar Valley Clinic", "Hesper Highlands", -0.4, 14.1, "Cinnabar Avenue", 10, 10),
            (AnchorKind.Hospital, "Calima Desert Clinic", "Ember Desert", 17.65, -15.45, "Calima Springs Avenue", 10, 10),
            // Jails / police headquarters.
            (AnchorKind.Jail, "Port Aurora Central Station", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Jail, "Ironoak Police Headquarters", "East Bay", 2.95, -0.4, "Ironoak Boulevard", 12, 12),
            (AnchorKind.Jail, "Kingsfork County Jail", "Harvest Valley", 4.15, 5.75, "Kingsfork Boulevard", 12, 12),
            (AnchorKind.Jail, "Ashgrove County Jail", "Harvest Valley", 9.15, -4.7, "Ashgrove Boulevard", 12, 12),
            (AnchorKind.Jail, "Starline Men's Central", "Starline Basin", 13.1, -14.55, "Starline Boulevard", 12, 12),
            // Gun shops.
            (AnchorKind.GunShop, "Harbor Arms", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.GunShop, "Foundry Firearms", "East Bay", 2.75, -0.9, "Foundry Flats Boulevard", 6, 6),
            (AnchorKind.GunShop, "Delta Sporting Arms", "Harvest Valley", 5.35, 0.95, "Deltaport Boulevard", 6, 6),
            (AnchorKind.GunShop, "Valley Range & Supply", "Harvest Valley", 9.35, -4.75, "Ashgrove Avenue", 6, 6),
            (AnchorKind.GunShop, "Lowrider Arms", "Starline Basin", 13.45, -15.0, "Low Flats Boulevard", 6, 6),
            (AnchorKind.GunShop, "Desert Bullseye", "Ember Desert", 14.75, -10.95, "Cinder Flats Avenue", 6, 6),
            (AnchorKind.GunShop, "Silverpine Outfitters", "Grizzly Mountains", 15.05, -3.35, "Silverpine Highway", 6, 6),
            // Fences (luxury buyers).
            (AnchorKind.Fence, "Crown & Dial Exchange", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Fence, "Velvet Vault Jewelers", "Starline Basin", 12.95, -14.3, "Starline Avenue", 6, 6),
            (AnchorKind.Fence, "Pino Alto Timepieces", "The Peninsula", 1.4, -4.5, "Pino Alto Boulevard", 6, 6),
            (AnchorKind.Fence, "Marisol Estate Buyers", "Grand Sur Coast", 7.7, -12.95, "Santa Marisol Avenue", 6, 6),
            (AnchorKind.Fence, "Calima Gold & Gem", "Ember Desert", 17.5, -15.65, "Calima Springs Avenue", 6, 6),
            // Side-mission starts.
            (AnchorKind.SideMission, "Aurora Plaza", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.SideMission, "Ironoak Jack's Landing", "East Bay", 2.5, -0.4, "Tidegate Bridge", 5, 5),
            (AnchorKind.SideMission, "Pino Alto campus green", "The Peninsula", 1.25, -4.6, "Pino Alto Avenue", 5, 5),
            (AnchorKind.SideMission, "Kingsfork Capitol steps", "Harvest Valley", 4.35, 5.65, "Kingsfork Avenue", 5, 5),
            (AnchorKind.SideMission, "Ashgrove Fountain Walk", "Harvest Valley", 9.3, -4.55, "Ashgrove Avenue", 5, 5),
            (AnchorKind.SideMission, "Raisin Bowl lot", "Harvest Valley", 9.5, -4.7, "Ashgrove Boulevard", 5, 5),
            (AnchorKind.SideMission, "Mirrormere marina", "Grizzly Mountains", 7.5, 6.3, "Grizzly Pass Highway", 5, 5),
            (AnchorKind.SideMission, "Starline Pier", "Starline Basin", 12.3, -14.7, "Starline Beach Avenue", 5, 5),
            (AnchorKind.SideMission, "Glow Tower strip", "Ember Desert", 17.6, -15.5, "Calima Springs Boulevard", 5, 5),
            (AnchorKind.SideMission, "Sunstone Arches trailhead", "Ember Desert", 21.0, -13.5, "Mesa Road", 5, 5),
            (AnchorKind.SideMission, "Redwood Hollow mill", "Titan Coast", -6.2, 13.9, "Coastline Highway North", 5, 5),
            // Overlooks.
            (AnchorKind.Overlook, "Gull Point overlook", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.Overlook, "Span Vista", "North Bay", -2.05, 2.25, "Coastline Highway North", 8, 6),
            (AnchorKind.Overlook, "Mount Talon summit", "North Bay", -2.25, 3.25, "Talon Road", 8, 6),
            (AnchorKind.Overlook, "Mount Corvo summit", "Corvo Hills", 4.0, -0.45, "Corvo Summit Road", 8, 6),
            (AnchorKind.Overlook, "Granite Crown point", "Grizzly Mountains", 11.25, -0.75, "Granite Pass Road", 8, 6),
            (AnchorKind.Overlook, "Starline sign overlook", "Starline Basin", 12.3, -13.8, "Starline Sign Road", 8, 6),
            (AnchorKind.Overlook, "Grand Sur bluff", "Grand Sur Coast", 3.25, -8.35, "Coastline Highway", 8, 6),
            (AnchorKind.Overlook, "Hesper shoulder", "Hesper Highlands", 2.05, 16.5, "Hesper Road", 8, 6),
            (AnchorKind.Overlook, "Mirrormere vista", "Grizzly Mountains", 6.85, 6.05, "Grizzly Pass Highway", 8, 6),
            // Round 10 (the garage and racing work adds the state's own; these are Port Aurora's).
            (AnchorKind.RepairShop, "Kettle Street Auto Repair", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.TuneShop, "Signal Tune Works", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.BodyShop, "Ember Hill Body & Paint", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            (AnchorKind.RaceMeet, "Pier 9 night meet", "Port Aurora", double.NaN, double.NaN, null, 0, 0),
            // Round 10 (garage work): repair shops in every region with towns.
            (AnchorKind.RepairShop, "Anchor Point Auto Care", "Aurora Bay", 0.33, -1.05, "Anchor Point Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Fogcrest Garage", "The Peninsula", -0.7, -1.45, "Fogcrest Boulevard", 7, 7),
            (AnchorKind.RepairShop, "San Lumen Motor Works", "Lumen Valley", 3.1, -5.85, "San Lumen Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Wardhaven Auto Repair", "East Bay", 3.35, -3.45, "Wardhaven Boulevard", 7, 7),
            (AnchorKind.RepairShop, "San Raimundo Garage", "North Bay", -1.05, 3.5, "San Raimundo Avenue", 7, 7),
            (AnchorKind.RepairShop, "Steamvale Fix-It", "Vinara Valley", 0.65, 6.35, "Steamvale Avenue", 7, 7),
            (AnchorKind.RepairShop, "Santa Brisa Surf & Service", "Grand Sur Coast", 1.25, -5.75, "Santa Brisa Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Santa Marisol Auto Repair", "Grand Sur Coast", 7.75, -12.95, "Santa Marisol Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Redwood Hollow Garage", "Titan Coast", -6.25, 14.05, "Redwood Hollow Avenue", 7, 7),
            (AnchorKind.RepairShop, "Cinnabar Auto Repair", "Hesper Highlands", -0.55, 13.95, "Cinnabar Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Kingsfork Gardens Auto", "Harvest Valley", 4.95, 6.15, "Kingsfork Gardens Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Marquee District Auto Repair", "Harvest Valley", 9.1, -3.95, "Marquee District Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Derrickton Garage", "Harvest Valley", 9.75, -9.55, "Derrickton Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Bearpaw Mountain Garage", "Grizzly Mountains", 9.4, -1.25, "Bearpaw Avenue", 7, 7),
            (AnchorKind.RepairShop, "Orangewood Auto Repair", "Starline Basin", 13.85, -14.6, "Orangewood Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Puerto Sol Garage", "Starline Basin", 15.0, -18.35, "Puerto Sol Boulevard", 7, 7),
            (AnchorKind.RepairShop, "Mesa Rojo Radiator & Repair", "Ember Desert", 21.4, -14.3, "Mesa Rojo Avenue", 7, 7),
            (AnchorKind.RepairShop, "Furnace Wells Last-Chance Garage", "Furnace Basin", 16.6, -6.15, "Furnace Road", 7, 7),
            // Tuning garages in the bigger cities.
            (AnchorKind.TuneShop, "Carillon Boost Lab", "East Bay", 2.8, 0.85, "Carillon Heights Boulevard", 7, 7),
            (AnchorKind.TuneShop, "Almond Creek Dyno Hall", "East Bay", 4.3, 0.7, "Almond Creek Boulevard", 7, 7),
            (AnchorKind.TuneShop, "Lumen Gardens Torque Shop", "Lumen Valley", 4.15, -6.1, "Lumen Gardens Avenue", 7, 7),
            (AnchorKind.TuneShop, "Kingsfork Speed Hall", "Harvest Valley", 4.55, 5.35, "Kingsfork Boulevard", 7, 7),
            (AnchorKind.TuneShop, "Westside Speed Shop", "Harvest Valley", 8.55, -4.55, "Ashgrove Westside Boulevard", 7, 7),
            (AnchorKind.TuneShop, "Clover Street Tuning", "Harvest Valley", 10.3, -4.35, "Clover Boulevard", 7, 7),
            (AnchorKind.TuneShop, "Inland Reach Boost Works", "Starline Basin", 14.3, -13.85, "Inland Reach Boulevard", 7, 7),
            (AnchorKind.TuneShop, "Longshore Torque House", "Starline Basin", 13.95, -15.8, "Longshore Boulevard", 7, 7),
            (AnchorKind.TuneShop, "Citrine Performance", "Starline Basin", 14.4, -16.95, "Citrine Boulevard", 7, 7),
            (AnchorKind.TuneShop, "Calima Dyno Works", "Ember Desert", 17.9, -16.55, "Calima Road", 7, 7),
            // Body and paint shops in the bigger cities.
            (AnchorKind.BodyShop, "Clocktower Paint & Body", "Aurora Bay", 0.25, -0.3, "Clocktower Flats Boulevard", 7, 7),
            (AnchorKind.BodyShop, "Bayshore Body Works", "The Peninsula", -0.1, -2.05, "Bayshore Heights Boulevard", 7, 7),
            (AnchorKind.BodyShop, "Poplar Isle Custom Paint", "East Bay", 1.9, -1.05, "Poplar Isle Boulevard", 7, 7),
            (AnchorKind.BodyShop, "Mision Alta Colour Lab", "East Bay", 3.75, -4.7, "Misión Alta Boulevard", 7, 7),
            (AnchorKind.BodyShop, "Kingsfork Paint Booth", "Harvest Valley", 4.1, 5.35, "Kingsfork Boulevard", 7, 7),
            (AnchorKind.BodyShop, "Ashgrove Candy & Chrome", "Harvest Valley", 9.15, -4.4, "Ashgrove Boulevard", 7, 7),
            (AnchorKind.BodyShop, "Sunfield Wrap Studio", "Starline Basin", 11.35, -13.3, "Sunfield Valley Boulevard", 7, 7),
            (AnchorKind.BodyShop, "Low Flats Kandy Kolor", "Starline Basin", 13.35, -15.15, "Low Flats Boulevard", 7, 7),
            (AnchorKind.BodyShop, "Santa Marisol Body & Paint", "Grand Sur Coast", 7.55, -12.9, "Santa Marisol Avenue", 7, 7),
            (AnchorKind.BodyShop, "Calima Springs Wraps", "Ember Desert", 17.55, -15.55, "Calima Springs Avenue", 7, 7),
            // Late-night race meets: the piers, industrial lots, the valley, the southern megacity, a mountain pass pull-out.
            (AnchorKind.RaceMeet, "Clocktower pier lot", "Aurora Bay", 0.15, -0.2, "Clocktower Flats Avenue", 12, 10),
            (AnchorKind.RaceMeet, "Shipwright dock yard", "East Bay", 2.65, 1.95, "Shipwright Avenue", 12, 10),
            (AnchorKind.RaceMeet, "Orchard Highway truck stop", "Harvest Valley", 7.2, -2.0, "Orchard Highway", 12, 10),
            (AnchorKind.RaceMeet, "Kingsfork river lot", "Harvest Valley", 4.8, 4.2, "Valley Interstate", 12, 10),
            (AnchorKind.RaceMeet, "Starline after-hours lot", "Starline Basin", 13.2, -14.2, null, 12, 10),
            (AnchorKind.RaceMeet, "Longshore container lot", "Starline Basin", 14.1, -15.7, "Longshore Avenue", 12, 10),
            (AnchorKind.RaceMeet, "Granite Pass pull-out", "Grizzly Mountains", 10.55, -0.9, "Granite Pass Road", 10, 8),
            (AnchorKind.RaceMeet, "Dust Road dry lake", "Ember Desert", 16.8, -9.7, "Dust Road", 12, 10),
        };

        static List<StateSite> Build()
        {
            var net = SolaraRoads.Net;
            var output = new List<StateSite>();
            var counts = new Dictionary<AnchorKind, int>();
            foreach (var s in Specs)
            {
                counts.TryGetValue(s.kind, out int index);
                counts[s.kind] = index + 1;
                if (double.IsNaN(s.x)) continue;   // Port Aurora's own places stay where content already has them
                StateRoad road = null;
                if (s.road != null) foreach (var r in net.Roads) if (r.Name == s.road) { road = r; break; }
                double along;
                if (road == null) road = net.Nearest(s.x, s.y, out along, out _, 2.0);
                if (road == null) continue;
                road.Line.Distance(s.x, s.y, out along);
                var p = road.Line.At(along, out var dir);
                // Side: toward the requested point (or the left if it's on the line).
                double cross = dir.X * (s.y - p.Y) - dir.Y * (s.x - p.X);
                var n = cross >= 0 ? new Vec2(-dir.Y, dir.X) : new Vec2(dir.Y, -dir.X);
                double off = road.HalfWidth + 0.012;
                var gate = p + n * off;
                // Lot axis: the compass direction nearest the side normal.
                int facing = Math.Abs(n.X) >= Math.Abs(n.Y) ? (n.X > 0 ? 0 : 2) : (n.Y > 0 ? 1 : 3);
                output.Add(new StateSite(s.kind, index, s.name, s.region, gate.X, gate.Y, p.X, p.Y, facing, s.w, s.d));
            }
            return output;
        }

        /// <summary>The Port Aurora places (index in their kind) kept from the round-9 fallbacks.</summary>
        public static IEnumerable<(AnchorKind kind, int index, string name)> PortAuroraSpecs()
        {
            var counts = new Dictionary<AnchorKind, int>();
            foreach (var s in Specs)
            {
                counts.TryGetValue(s.kind, out int index);
                counts[s.kind] = index + 1;
                if (double.IsNaN(s.x)) yield return (s.kind, index, s.name);
            }
        }
    }
}
