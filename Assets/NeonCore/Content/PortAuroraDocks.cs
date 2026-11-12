using System.Collections.Generic;

namespace NeonCore
{
    public sealed partial class District
    {
        /// <summary>Port Aurora Docks: the first district. 40 × 48 tiles of 128 points.
        /// North: Hillside up to Ridge Road with Overlook Park; the Alleys (west) and the Safehouse
        /// garage; a Downtown grid with Harbor Park and East Harbor beyond Neon Row; container rows,
        /// the fenced Customs Yard and three piers on the Docks.
        ///  `.` road  `,` sidewalk  `a` alley  `d` dock  `p` plaza  `S` safehouse
        ///  `B` building  `C` containers  `#` fence  `~` water</summary>
        public static readonly District PortAuroraDocks = BuildPortAuroraDocks();

        static District BuildPortAuroraDocks()
        {
            var map = new[]
            {
                "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB", //  0
                "B,..................................,BBB", //  1
                "B,..................................,BBB", //  2
                "B,..,,,,,,..,,,,,,..,,,,,,..,,,,,,..,,,B", //  3
                "B,..,BBBB,..,BBBB,..,BBBB,..,BBBB,..,BBB", //  4
                "B,..,BBBB,..,BBBB,..,BBBB,..,BBBB,..,BBB", //  5
                "B,..,BBBB,..,BBBB,..,BBBB,..,BBBB,..,BBB", //  6
                "B,..,BBBB,..,BBBB,..,BBBB,..,BBBB,..,BBB", //  7
                "B,..,,,,,,..,,,,,,..,,,,,,..,,,,,,..,,,B", //  8
                "B,..................................,BBB", //  9
                "B,..................................,BBB", // 10
                "B,..,,,,,,..,,,,,,..,,,,,,..,,,,,,..,,,B", // 11
                "B,..,BBBB,..,BBBB,..,pppp,..,BBBB,..,BBB", // 12
                "B,..,BBBB,..,BBBB,..,pppp,..,BBBB,..,BBB", // 13
                "B,..,BBBB,..,BBBB,..,pppp,..,BBBB,..,BBB", // 14
                "B,..,,,,,,..,,,,,,..,,,,,,..,,,,,,..,,,B", // 15
                "B,..BBBBBB..BBBBBB..BBBBB,..,BBBB,..,BBB", // 16
                "B,..BBaBBB..BBBBBB..BBBBB,..,BBBB,..,BBB", // 17
                "B,..aaaaaa..BBBBBB..SSSBB,..,BBBB,..,BBB", // 18
                "B,..BBaBBB..BBBBBB..SSSB,,..,,,,,,..,,,B", // 19
                "B...................................,BBB", // 20
                "B...................................,BBB", // 21
                "B,..BBBaBB..,,,,,,..,,,,,,..,,,,,,..,,,B", // 22
                "B,..BBBaBB..,BBBB,..,BBBB,..,BBBB,..,BBB", // 23
                "B,..aaaaaa..,BBBB,..,BBBB,..,BBBB,..,BBB", // 24
                "B,..BaBaBB..,BBBB,..,BBBB,..,BBBB,..,BBB", // 25
                "B,..BaBaBB..,BBBB,..,BBBB,..,BBBB,..,BBB", // 26
                "B,..BBBaBB..,,,,,,..,,,,,,..,,,,,,..,,,B", // 27
                "B...................................,BBB", // 28
                "B...................................,BBB", // 29
                "B,..,,,,,,..,,,,,,..,,,,,,..,,,,,,..,,,B", // 30
                "B,..,BBBB,..,pppp,..,BBBB,..,pppp,..,BBB", // 31
                "B,..,BBBB,..,pBBp,..,BBBB,..,pppp,..,BBB", // 32
                "B,..,BBBB,..,pppp,..,BBBB,..,pppp,..,BBB", // 33
                "B,..,,,,,,..,,,,,,..,,,,,,..,,,,,,..,,,B", // 34
                "B...................................,BBB", // 35
                "B...................................,BBB", // 36
                "B,..,,,,,,..,,,,,,..,,,,,,..,,,,,,..,,,B", // 37
                "BddddddddddddddddddddddddddddddddddddddB", // 38
                "BdddCCCCddddCCCCddd#dddBddddCCCCdddddddB", // 39
                "BdddCCCCddddCCCCddd#dddBddddCCCCdddddddB", // 40
                "Bdddddddddddddddddd#dddBdddddddddddddddB", // 41
                "BdddCCCCddddCCCCddd####BddddCCCCdddddddB", // 42
                "BddddddddddddddddddddddddddddddddddddddB", // 43
                "~~~~ddd~~~~~~~ddd~~~~~~~~~~~~~ddd~~~~~~~", // 44
                "~~~~ddd~~~~~~~ddd~~~~~~~~~~~~~ddd~~~~~~~", // 45
                "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~", // 46
                "~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~", // 47
            };
            // Zones are built against a bare grid first so tile → world maths is shared.
            var grid = new District("Port Aurora Docks", 128, map, new Zone[0], new Neighborhood[0]);
            var zones = new List<Zone>
            {
                new Zone(ZoneID.Pier4, "Pier 4", ZoneKind.Start, grid.RectOf(4, 6, 44, 45)),
                new Zone(ZoneID.Pier9, "Pier 9", ZoneKind.Start, grid.RectOf(14, 16, 44, 45)),
                new Zone(ZoneID.LanternAlleyDrop, "Lantern Alley drop", ZoneKind.DropOff, grid.RectOf(5, 5, 25, 26)),
                new Zone(ZoneID.Safehouse, "Safehouse", ZoneKind.Safehouse, grid.RectOf(20, 22, 18, 19)),
                new Zone(ZoneID.CustomsYard, "Customs Yard", ZoneKind.Restricted, grid.RectOf(20, 22, 38, 41)),
                new Zone(ZoneID.ParkLantern, "Harbor Park lantern", ZoneKind.Pickup, grid.RectOf(13, 16, 33, 33)),
                new Zone(ZoneID.ContainerLantern, "Container-row lantern", ZoneKind.Pickup, grid.RectOf(9, 10, 39, 40)),
                new Zone(ZoneID.AlleyLantern, "Back-alley lantern", ZoneKind.Pickup, grid.RectOf(8, 9, 24, 24)),
                new Zone(ZoneID.NeonRowBay, "Neon Row bay", ZoneKind.DropOff, grid.RectOf(20, 22, 22, 22)),
                new Zone(ZoneID.MarketLane, "Night-market lane", ZoneKind.DropOff, grid.RectOf(4, 5, 18, 18)),
                new Zone(ZoneID.SignalLantern, "Signal Street lantern", ZoneKind.Pickup, grid.RectOf(20, 22, 27, 27)),
                new Zone(ZoneID.TideLantern, "Tide Road lantern", ZoneKind.Pickup, grid.RectOf(5, 8, 37, 37)),
                new Zone(ZoneID.GunStore, "Bolt & Barrel", ZoneKind.Shop, grid.RectOf(14, 15, 30, 30)),
                new Zone(ZoneID.PrintShop, "Signal Street print shop", ZoneKind.DropOff, grid.RectOf(12, 13, 27, 27)),
                new Zone(ZoneID.FlyerHarbor, "Harbor Avenue storefront", ZoneKind.Pickup, grid.RectOf(13, 13, 22, 22)),
                new Zone(ZoneID.FlyerNeonRow, "Neon Row storefront", ZoneKind.Pickup, grid.RectOf(21, 21, 30, 30)),
                new Zone(ZoneID.FlyerTideRoad, "Tide Road storefront", ZoneKind.Pickup, grid.RectOf(5, 5, 34, 34)),
                new Zone(ZoneID.FlyerAlleys, "Alleys storefront", ZoneKind.Pickup, grid.RectOf(1, 1, 26, 26)),
                new Zone(ZoneID.OverlookGate, "Overlook Park gate", ZoneKind.DropOff, grid.RectOf(22, 23, 9, 10)),
                new Zone(ZoneID.Pier15, "Pier 15", ZoneKind.DropOff, grid.RectOf(30, 32, 44, 45)),
                new Zone(ZoneID.TagNorth, "Pine Street tag", ZoneKind.Pickup, grid.RectOf(28, 28, 22, 22)),
                new Zone(ZoneID.TagMiddle, "Neon Row east tag", ZoneKind.Pickup, grid.RectOf(36, 36, 30, 30)),
                new Zone(ZoneID.TagSouth, "Dock gate tag", ZoneKind.Pickup, grid.RectOf(33, 33, 37, 37)),
                new Zone(ZoneID.HeistVault, "Bonded warehouse", ZoneKind.Pickup, grid.RectOf(33, 34, 40, 41)),
                new Zone(ZoneID.HeistHideout, "Ridge Road lock-up", ZoneKind.DropOff, grid.RectOf(6, 7, 1, 2)),
                new Zone(ZoneID.NightMarket, "Night market", ZoneKind.DropOff, grid.RectOf(28, 33, 27, 27)),
            };
            var neighborhoods = new List<Neighborhood>
            {
                new Neighborhood("The Alleys", grid.RectOf(1, 9, 17, 27)),
                new Neighborhood("Safehouse Row", grid.RectOf(12, 22, 17, 19)),
                new Neighborhood("Customs Yard", grid.RectOf(20, 22, 38, 41)),
                new Neighborhood("The Docks", grid.RectOf(0, 39, 38, 47)),
                new Neighborhood("Hillside", grid.RectOf(0, 39, 0, 16)),
                new Neighborhood("East Harbor", grid.RectOf(24, 39, 17, 37)),
                new Neighborhood("Downtown", grid.RectOf(0, 23, 20, 37)),
            };
            return new District("Port Aurora Docks", 128, map, zones, neighborhoods);
        }
    }
}
