using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a state landmark is, so the world view knows how to draw it (all original designs).</summary>
    public enum StateLandmarkKind : byte
    {
        /// <summary>Giant letters on a hillside: the city's name, our own sign.</summary>
        HillSign,
        /// <summary>A domed hilltop observatory.</summary>
        Observatory,
        /// <summary>A pier with a big wheel.</summary>
        PierWheel,
        /// <summary>A neon tower on the desert strip.</summary>
        GlowTower,
        /// <summary>Red sandstone arches.</summary>
        Arches,
        /// <summary>A geyser.</summary>
        Geyser,
        /// <summary>A grove of giant trees.</summary>
        GiantTrees,
        /// <summary>A domed capitol.</summary>
        Capitol,
        /// <summary>An old water tower (Ashgrove's).</summary>
        WaterTower,
        /// <summary>A theatre with a lit spire (Ashgrove's Marquee District).</summary>
        MarqueeTheatre,
        /// <summary>A ballpark.</summary>
        Stadium,
        /// <summary>Oil derricks.</summary>
        Derricks,
        /// <summary>A wind farm on the pass.</summary>
        WindFarm,
        /// <summary>A lighthouse.</summary>
        Lighthouse,
        /// <summary>A castle on the coast.</summary>
        CliffCastle,
        /// <summary>An adobe mission with a bell wall.</summary>
        Mission,
        /// <summary>Sunken gardens (Ashgrove's Hollow Gardens).</summary>
        SunkenGardens,
        /// <summary>A tall glass tower (a city's tallest).</summary>
        SkyTower,
        /// <summary>A volcano's summit cone, snow-capped.</summary>
        Summit,
    }

    public readonly struct StateLandmark
    {
        public readonly string Name;
        public readonly StateLandmarkKind Kind;
        public readonly double X, Y;
        /// <summary>Footprint radius (km) made solid in the sim (0 = drawn only).</summary>
        public readonly double SolidKm;
        /// <summary>One line for the map.</summary>
        public readonly string Blurb;
        public StateLandmark(string name, StateLandmarkKind kind, double x, double y, double solidKm, string blurb)
        {
            Name = name; Kind = kind; X = x; Y = y; SolidKm = solidKm; Blurb = blurb;
        }
    }

    /// <summary>Round 9: Solara State's landmarks (names and designs invented).</summary>
    public static class SolaraLandmarks
    {
        public static readonly StateLandmark[] All =
        {
            new StateLandmark("STARLINE sign", StateLandmarkKind.HillSign, 12.2, -13.88, 0, "Nine white letters on the Velvet hills"),
            new StateLandmark("Starline Observatory", StateLandmarkKind.Observatory, 12.45, -13.83, 0.018, "Copper domes over the basin"),
            new StateLandmark("Starline Pier", StateLandmarkKind.PierWheel, 12.2, -14.86, 0, "A wheel at the end of the pier"),
            new StateLandmark("Glow Tower", StateLandmarkKind.GlowTower, 17.62, -15.42, 0.012, "Neon needle of Calima Springs"),
            new StateLandmark("Sunstone Arches", StateLandmarkKind.Arches, 20.85, -13.25, 0.03, "Red rock arches by Mesa Rojo"),
            new StateLandmark("Old Steady", StateLandmarkKind.Geyser, 0.75, 6.55, 0.01, "Steamvale's geyser, on the hour"),
            new StateLandmark("Titan Grove", StateLandmarkKind.GiantTrees, 11.85, -4.35, 0, "The biggest trees in the state"),
            new StateLandmark("Redwood Hollow Giants", StateLandmarkKind.GiantTrees, -5.8, 13.6, 0, "Old growth on the Titan Coast"),
            new StateLandmark("Kingsfork Capitol", StateLandmarkKind.Capitol, 4.42, 5.62, 0.03, "The state house dome"),
            new StateLandmark("Ashgrove Water Tower", StateLandmarkKind.WaterTower, 9.22, -4.48, 0.006, "Ashgrove's old water tower"),
            new StateLandmark("The Marquee", StateLandmarkKind.MarqueeTheatre, 9.12, -3.92, 0, "The Marquee District's theatre spire"),
            new StateLandmark("Raisin Bowl", StateLandmarkKind.Stadium, 9.48, -4.82, 0.045, "Ashgrove's ballpark"),
            new StateLandmark("Hollow Gardens", StateLandmarkKind.SunkenGardens, 8.95, -4.3, 0, "Rooms and courtyards dug under the orchards"),
            new StateLandmark("Derrickton Oil Field", StateLandmarkKind.Derricks, 10.2, -9.0, 0, "Nodding pumps at work"),
            new StateLandmark("Windgate Wind Farm", StateLandmarkKind.WindFarm, 11.4, -10.35, 0, "Turbines on the pass"),
            new StateLandmark("Point Vigil Light", StateLandmarkKind.Lighthouse, 5.33, -13.05, 0.006, "The lighthouse at the turn of the coast"),
            new StateLandmark("Cliff Castle", StateLandmarkKind.CliffCastle, 4.35, -9.2, 0.03, "A tycoon's castle over the Grand Sur"),
            new StateLandmark("Mission Oaks Mission", StateLandmarkKind.Mission, 5.62, -10.45, 0.012, "Adobe walls and a bell wall"),
            new StateLandmark("Lumen Spire", StateLandmarkKind.SkyTower, 3.32, -5.93, 0, "San Lumen's tallest tower"),
            new StateLandmark("Starline Crown", StateLandmarkKind.SkyTower, 12.98, -14.38, 0, "The tallest tower in the south"),
            new StateLandmark("Mount Hesper", StateLandmarkKind.Summit, 1.5, 15.6, 0, "The old volcano, snow on its cone"),
        };
    }
}
