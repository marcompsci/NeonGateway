using System;

namespace NeonCore
{
    /// <summary>
    /// Round 9: the frames the Solara State map is described in, and the conversions between them.
    ///
    /// <para><b>Geo</b> (map) coordinates are kilometres with north up, the way Omari's reference maps are drawn:
    /// `X` east, `Y` north, origin at Port Aurora's north-east corner. Port Aurora covers X -1.2…0, Y -0.64…0.</para>
    ///
    /// <para><b>Sim</b> points are the street simulation's plane (12.8 points a metre, Unity x = sim x, Unity z = sim y).
    /// Port Aurora was built with the ocean on +x and the bay on -y, which is San Francisco turned half way round, so
    /// the state is laid out the same way: <b>geo north is sim -y and geo east is sim -x</b> (a 180° turn, no mirror).
    /// Every existing Port Aurora position keeps its exact sim coordinates (no offset).</para>
    ///
    /// <para><b>Geo tiles</b> are 10 m cells over the whole state, row 0 at the north edge: <see cref="Cols"/> ×
    /// <see cref="Rows"/>. Sim tile (c, r) of the Port Aurora grid is geo tile (<see cref="PaCol"/> - c, <see cref="PaRow"/> - r);
    /// tiles outside Port Aurora's 120 × 64 come from the generated state (<see cref="SolaraTiles"/>).</para>
    ///
    /// Scale: Port Aurora is about 1:9 of the real city; the rest of the state is about 1:40, with the bay area
    /// drawn about 2.7 times larger than that around Port Aurora so it has room for the East Bay, the peninsula and the
    /// north bay. The state is 31 × 38 km: coast to the eastern border is 9-14 km (3-5 minutes at highway speed), the
    /// redwood coast to the southern border about 37 km (12-14 minutes).
    /// </summary>
    public static class SolaraFrame
    {
        /// <summary>Metres per geo tile (the same as a Port Aurora tile).</summary>
        public const double TileMetres = 10.0;
        public const double PointsPerMetre = 12.8;
        public const double TilePoints = 128.0;

        /// <summary>The state's west and north edges in geo km.</summary>
        public const double WestKm = -8.0, NorthKm = 18.0;
        public const int Cols = 3100, Rows = 3800;
        public const double EastKm = WestKm + Cols * TileMetres / 1000.0, SouthKm = NorthKm - Rows * TileMetres / 1000.0;

        /// <summary>Geo tile column/row of Port Aurora's sim tile (0, 0) is (PaCol, PaRow) - turned: c → PaCol - c.</summary>
        public const int PaCol = 799, PaRow = 1863;

        /// <summary>Chunk edge in geo tiles (640 m).</summary>
        public const int Chunk = 64;
        public static readonly int ChunkCols = (Cols + Chunk - 1) / Chunk, ChunkRows = (Rows + Chunk - 1) / Chunk;

        // Geo km <-> sim points.
        public static Vec2 ToSim(double xKm, double yKm) => new Vec2(-xKm * 1000.0 * PointsPerMetre, -yKm * 1000.0 * PointsPerMetre);
        public static Vec2 ToSim(Vec2 geoKm) => ToSim(geoKm.X, geoKm.Y);
        public static Vec2 ToGeo(Vec2 sim) => new Vec2(-sim.X / (1000.0 * PointsPerMetre), -sim.Y / (1000.0 * PointsPerMetre));

        // Geo tiles.
        public static int GeoCol(double xKm) => (int)Math.Floor((xKm - WestKm) * 100.0);
        public static int GeoRow(double yKm) => (int)Math.Floor((NorthKm - yKm) * 100.0);
        /// <summary>Centre of a geo tile in geo km.</summary>
        public static double TileX(int col) => WestKm + (col + 0.5) / 100.0;
        public static double TileY(int row) => NorthKm - (row + 0.5) / 100.0;
        public static bool InState(int col, int row) => col >= 0 && row >= 0 && col < Cols && row < Rows;

        // Sim tile (Port Aurora grid, may be outside 0..119 × 0..63) <-> geo tile.
        public static int GeoColOfSim(int simCol) => PaCol - simCol;
        public static int GeoRowOfSim(int simRow) => PaRow - simRow;
        public static TileCoord SimOfGeo(int geoCol, int geoRow) => new TileCoord(PaCol - geoCol, PaRow - geoRow);

        /// <summary>The sim tile under a geo point.</summary>
        public static TileCoord SimTile(double xKm, double yKm) => SimOfGeo(GeoCol(xKm), GeoRow(yKm));

        /// <summary>True inside Port Aurora's own 120 × 64 grid (sim tiles).</summary>
        public static bool InPortAurora(int simCol, int simRow) => simCol >= 0 && simRow >= 0 && simCol < 120 && simRow < 64;

        /// <summary>Port Aurora's rectangle in geo km.</summary>
        public const double PaWest = -1.2, PaEast = 0.0, PaSouth = -0.64, PaNorth = 0.0;

        public static bool InPortAuroraKm(double x, double y) => x > PaWest && x < PaEast && y > PaSouth && y < PaNorth;

        /// <summary>Distance (km) from a geo point to Port Aurora's rectangle (0 inside).</summary>
        public static double DistanceToPortAurora(double x, double y)
        {
            double dx = Math.Max(Math.Max(PaWest - x, 0), x - PaEast);
            double dy = Math.Max(Math.Max(PaSouth - y, 0), y - PaNorth);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>A sim heading (radians from +x, counter-clockwise) for a geo direction.</summary>
        public static double SimHeading(double dxKm, double dyKm) => Math.Atan2(-dyKm, -dxKm);
    }
}
