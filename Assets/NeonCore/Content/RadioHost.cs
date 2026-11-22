using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What's going on in the street, for the radio host.</summary>
    public struct RadioContext
    {
        public int Station;
        public bool Audible;
        /// <summary>A new track just started.</summary>
        public bool TrackChanged;
        public string TrackTitle;
        public bool Raining;
        public int Stars;
        public bool Chased;
        public float Hour;
        public string Area;
        public bool RoadblockUp;
    }

    /// <summary>
    /// Round 5: the stations' hosts. Original lines only, shown as captions (no voice): a station ID or a little chatter
    /// between tracks, and a line when something happens (rain coming in, a chase on the scanner, a roadblock, the heat
    /// cooling off, night falling, sunrise). Deterministic from a seed; `Next` allocates nothing unless it speaks.
    /// </summary>
    public sealed class RadioHost
    {
        public static readonly string[] Hosts = { "Kai Nightjar", "Della Moon" };

        static readonly string[][] Ids =
        {
            new[]
            {
                "Aurora FM. Heavy hitters, harbour bounce, all night.",
                "You're locked to Aurora FM, Port Aurora's loudest frequency.",
                "Aurora FM. If your mirrors aren't rattling, turn it up.",
                "This is Kai Nightjar on Aurora FM. The bass is the weather report.",
            },
            new[]
            {
                "Low Tide 88.1. Keys, rain and the night shift.",
                "Della Moon here, Low Tide 88.1. Slow it down a little.",
                "Low Tide 88.1: music for the long way home.",
                "You found Low Tide. Windows down, voices low.",
            },
        };

        static readonly string[][] Chatter =
        {
            new[]
            {
                "That one goes out to the forklift crew at Ironside. Lift with your legs.",
                "Somebody on Brisa just honked in rhythm. I heard you. Respect.",
                "Shout out to the Satellite Diner. Juno, save me a slice.",
                "If you're on the Harborline right now: lights on, eyes up.",
                "The wheel's lit up on Sundial Pier. Go see it before the fog does.",
                "Lantern Heights, I see your porch lights. Keep them on.",
                "Next one's for the skaters at the plaza. Land it clean.",
                "Bass check. Ember Hill, you still with me?",
            },
            new[]
            {
                "That was for the nurses heading home along Tide Road.",
                "Gull Point's foggy tonight. Take the curves gentle.",
                "Somebody's cooking on Calle Lucero and the whole block smells like it. Lucky block.",
                "Low and slow for the bus drivers on the Harbor Loop.",
                "If you can hear the waves from where you are, that's the right track.",
                "Paloma Hills, those tiles look good in the rain.",
                "Breathe in. Breathe out. Red lights are free meditation.",
                "This next one's for anyone still at their desk in Aurora Center. Go home.",
            },
        };

        static readonly string[][] Rain =
        {
            new[] { "Rain rolling in off the bay. Roads get slick, so do I.", "It's coming down. Wipers on, bass up." },
            new[] { "Here comes the rain. Perfect. Leave it on.", "Wet roads, soft keys. Take it easy out there." },
        };
        static readonly string[][] Chase =
        {
            new[] { "Scanner's lit up: somebody's got Harbor Patrol on their bumper. Not you, right?", "Sirens on the east side. Whoever you are: this one's for you." },
            new[] { "Lot of sirens tonight. Stay out of trouble, sweethearts.", "Someone's having a busy night with Harbor Patrol. Deep breaths." },
        };
        static readonly string[][] Roadblock =
        {
            new[] { "Heads up: word is Harbor Patrol's blocking streets ahead. Plan a detour." },
            new[] { "Listeners say there's a roadblock up. The long way round is prettier anyway." },
        };
        static readonly string[][] Cooled =
        {
            new[] { "Scanner's gone quiet. Whatever that was, it's over." },
            new[] { "And the sirens fade. Peace returns to Port Aurora. For now." },
        };
        static readonly string[][] Night =
        {
            new[] { "Sun's down, neon's up. This is the good part." },
            new[] { "Night shift, this hour's yours. Low Tide's got you." },
        };
        static readonly string[][] Morning =
        {
            new[] { "Sunrise over the harbour. Still awake? Same." },
            new[] { "Morning, Port Aurora. Coffee first, then everything else." },
        };

        /// <summary>Seconds between event lines (the first one waits too).</summary>
        public const double EventGap = 30;

        SplitMix64 rng;
        double sinceLine = 10;
        bool wasRaining, wasChased, wasRoadblock;
        int lastStars;
        float lastHour = -1;
        int betweenCount;
        // Things that happened and haven't been talked about yet (seconds left to mention them).
        double pendRain, pendChase, pendRoadblock, pendCooled, pendNight, pendMorning;
        /// <summary>How long a happening stays worth a mention.</summary>
        public const double MentionWindow = 60;
        /// <summary>Lines spoken (the smoke test reads it).</summary>
        public int Spoken { get; private set; }
        public string Last { get; private set; }

        public RadioHost(ulong seed = 1) { rng = new SplitMix64(seed ^ 0xFA17_0DD5UL); }

        static string Pick(string[][] set, int station, ref SplitMix64 r)
        {
            var lines = set[Math.Max(0, Math.Min(set.Length - 1, station))];
            return lines[(int)(r.Next() % (ulong)lines.Length)];
        }

        /// <summary>The host's name on a station.</summary>
        public static string HostOf(int station) => Hosts[Math.Max(0, Math.Min(Hosts.Length - 1, station))];

        /// <summary>Advances the host. Returns a caption line to show (with the host's name), or null.</summary>
        public string Next(in RadioContext c, double dt)
        {
            sinceLine += dt;
            bool chased = c.Chased && c.Stars >= 2;
            // Note what changed.
            if (c.Raining && !wasRaining) pendRain = MentionWindow;
            if (chased && !wasChased) pendChase = MentionWindow;
            if (c.RoadblockUp && !wasRoadblock) pendRoadblock = MentionWindow;
            if (c.Stars == 0 && lastStars >= 2) pendCooled = MentionWindow;
            if (lastHour >= 0 && Crossed(lastHour, c.Hour, 20f)) pendNight = MentionWindow;
            if (lastHour >= 0 && Crossed(lastHour, c.Hour, 6f)) pendMorning = MentionWindow;
            if (!c.Raining) pendRain = 0;
            if (!chased) pendChase = 0;
            if (!c.RoadblockUp) pendRoadblock = 0;
            if (c.Stars > 0) pendCooled = 0;
            pendRain -= dt; pendChase -= dt; pendRoadblock -= dt; pendCooled -= dt; pendNight -= dt; pendMorning -= dt;
            wasRaining = c.Raining;
            wasChased = chased;
            wasRoadblock = c.RoadblockUp;
            lastStars = c.Stars;
            lastHour = c.Hour;
            if (!c.Audible) return null;
            string line = null;
            if (c.TrackChanged)
            {
                // Every other track: a station ID, otherwise chatter.
                line = (betweenCount++ % 2 == 0) ? Pick(Ids, c.Station, ref rng) : Pick(Chatter, c.Station, ref rng);
            }
            else if (sinceLine > EventGap)
            {
                if (pendChase > 0) { line = Pick(Chase, c.Station, ref rng); pendChase = 0; }
                else if (pendRoadblock > 0) { line = Pick(Roadblock, c.Station, ref rng); pendRoadblock = 0; }
                else if (pendRain > 0) { line = Pick(Rain, c.Station, ref rng); pendRain = 0; }
                else if (pendCooled > 0) { line = Pick(Cooled, c.Station, ref rng); pendCooled = 0; }
                else if (pendNight > 0) { line = Pick(Night, c.Station, ref rng); pendNight = 0; }
                else if (pendMorning > 0) { line = Pick(Morning, c.Station, ref rng); pendMorning = 0; }
            }
            if (line == null) return null;
            sinceLine = 0;
            Spoken++;
            Last = $"{HostOf(c.Station)}: {line}";
            return Last;
        }

        static bool Crossed(float from, float to, float at) =>
            from <= to ? from < at && to >= at : (from < at || to >= at);

        /// <summary>Every line a station can say (content checks).</summary>
        public static IEnumerable<string> AllLines(int station)
        {
            foreach (var set in new[] { Ids, Chatter, Rain, Chase, Roadblock, Cooled, Night, Morning })
                foreach (var l in set[station]) yield return l;
        }
    }
}
