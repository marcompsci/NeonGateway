using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 9: <see cref="Solara"/> - the district the game runs on. It is Port Aurora (the same 120 × 64 tiles,
    /// zones, neighbourhoods, streets, flow and landuse, at the same positions) with the rest of Solara State around
    /// it: any tile outside Port Aurora's grid comes from <see cref="SolaraTiles"/> (generated on demand). Port
    /// Aurora's edge is opened in four places: Signal Street runs east onto the Tidegate Bridge, Kettle Street and
    /// Zenith Avenue run south down the peninsula, and a causeway at the south end of Sundial Beach climbs Gull Head
    /// to the Dawnline Bridge. `District.PortAurora` itself is unchanged (walled), so every test of it still holds.
    /// </summary>
    public sealed partial class District
    {
        SolaraTiles outer;

        /// <summary>The generated state around this district (only <see cref="Solara"/> has one).</summary>
        public SolaraTiles Outer => outer;
        public bool HasOuter => outer != null;

        /// <summary>Searches on the open state stop after this many tiles (a route there falls back to the road graph).</summary>
        public const int OuterSearchCap = 60000;

        static readonly Lazy<District> solara = new Lazy<District>(BuildSolara, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);

        /// <summary>Port Aurora inside Solara State (the live game's district).</summary>
        public static District Solara => solara.Value;

        /// <summary>The Port Aurora tiles opened to the state (sim coords) and what they become.</summary>
        public static readonly (int col, int row, TileKind kind)[] SolaraGates = BuildGates();

        static (int, int, TileKind)[] BuildGates()
        {
            var g = new List<(int, int, TileKind)>
            {
                (0, 44, TileKind.Road), (0, 45, TileKind.Road),          // Signal Street → Tidegate Bridge
                (2, 0, TileKind.Road), (3, 0, TileKind.Road),            // Kettle Street → Kettle Road
                (58, 0, TileKind.Road), (59, 0, TileKind.Road),          // Zenith Avenue → Bayline Freeway
            };
            for (int c = 103; c <= 106; c++) { g.Add((c, 62, TileKind.Sand)); g.Add((c, 63, TileKind.Sand)); }   // the causeway
            return g.ToArray();
        }

        static District BuildSolara()
        {
            var pa = PortAurora;
            var kinds = new TileKind[pa.Cols * pa.Rows];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = pa.Tiles[i];
            var lu = (string[])pa.landuse.Clone();
            foreach (var (c, r, k) in SolaraGates)
            {
                kinds[r * pa.Cols + c] = k;
                var row = lu[r].ToCharArray();
                row[c] = '.';
                lu[r] = new string(row);
            }
            var zones = new List<Zone>(pa.Zones.Values);
            var d = new District(pa.Name, pa.TileSize, pa.Cols, pa.Rows, kinds, zones, pa.Neighborhoods);
            d.Embeds = pa.Embeds;
            d.landuse = lu;
            d.flow = pa.flow;
            d.streets = pa.streets;
            d.outer = SolaraTiles.Instance;
            return d;
        }

        /// <summary>The tile outside this district's grid: the state around Port Aurora, or a wall.</summary>
        TileKind OuterTile(TileCoord c) => outer != null ? outer.SimTile(c.Col, c.Row) : TileKind.Building;

        /// <summary>Footpath tiles (sidewalks, plazas, alleys) of the generated state near a point (generated chunks only).</summary>
        public void AddOuterFootpathsNear(Vec2 p, double radius, List<TileCoord> into)
        {
            if (outer != null) outer.AddFootTilesNear(p, radius, into);
        }
    }
}
