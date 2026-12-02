using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 10 street racing: the kinds of race in Solara State.</summary>
    public enum RaceKind
    {
        /// <summary>Point to point through town streets.</summary>
        Sprint,
        /// <summary>Laps of a loop.</summary>
        Circuit,
        /// <summary>Point to point on a freeway / interstate.</summary>
        Highway,
        /// <summary>A straight quarter mile; shift timing matters.</summary>
        Drag,
        /// <summary>Scored on angle, speed and line, not time.</summary>
        Drift,
        /// <summary>A mountain pass road (Grizzly Mountains).</summary>
        MountainPass,
        /// <summary>The coast highway run (feeds the Game Center coast-run board).</summary>
        CoastRun,
        /// <summary>The long multi-region final for the title "Solara's Best Driver".</summary>
        StateRace,
        /// <summary>Side mission: keep a client's car safe across the state.</summary>
        Escort,
    }

    /// <summary>What a race is for.</summary>
    public enum RaceStake { Fun, Cash, Status }

    /// <summary>How an NPC racer talks and drives.</summary>
    public enum RacerAttitude { Cocky, Cool, Hothead, Veteran, Showoff, Rookie }

    /// <summary>A ladder region: the six race regions the Game Center race boards use too.</summary>
    public readonly struct RaceRegion
    {
        /// <summary>Same keys as GameCenterCatalog.RaceRegions: "portAurora", "bay", "coast", "valley", "mountains", "desert".</summary>
        public readonly string Key;
        public readonly string Name;
        public readonly int Index;
        public RaceRegion(int index, string key, string name) { Index = index; Key = key; Name = name; }
    }

    public static class RaceRegions
    {
        public static readonly RaceRegion[] All =
        {
            new RaceRegion(0, "portAurora", "Port Aurora"),
            new RaceRegion(1, "bay", "The Bay"),
            new RaceRegion(2, "coast", "The Coast"),
            new RaceRegion(3, "valley", "The Valley"),
            new RaceRegion(4, "mountains", "Grizzly Mountains"),
            new RaceRegion(5, "desert", "The Desert"),
        };

        public static RaceRegion ByKey(string key)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return All[i];
            return All[0];
        }

        /// <summary>The ladder region for a HUD / anchor region name ("East Bay", "Grizzly Mountains", "Port Aurora"...).</summary>
        public static RaceRegion ForName(string region)
        {
            switch (region)
            {
                case null: case "": case "Port Aurora": case "Aurora Bay": return All[0];
                case "East Bay": case "The Peninsula": case "North Bay": case "Lumen Valley": case "Dawnline Strait": case "Pelican Reach":
                    return All[1];
                case "Grand Sur Coast": case "Titan Coast": case "Sundown Ocean": case "Sentinel Isles": case "Isla Coral": case "Starline Basin":
                    return All[2];
                case "Harvest Valley": case "Vinara Valley": case "Reedwater Delta": case "Corvo Hills":
                    return All[3];
                case "Grizzly Mountains": case "Hesper Highlands": case "Mirrormere Lake":
                    return All[4];
                case "Ember Desert": case "Furnace Basin": case "Calima Desert": case "Saltmere":
                    return All[5];
            }
            return All[0];
        }

        /// <summary>The ladder region at a sim point of District.Solara.</summary>
        public static RaceRegion At(Vec2 sim)
        {
            if (District.PortAurora.Bounds.Contains(sim)) return All[0];
            var g = SolaraFrame.ToGeo(sim);
            var town = SolaraTowns.At(g.X, g.Y);
            return ForName(town != null ? town.Region : SolaraTowns.RegionAt(g.X, g.Y));
        }
    }

    /// <summary>An NPC street racer (all invented, all adults).</summary>
    public sealed class RacerProfile
    {
        /// <summary>Stable id for saves ("r.3.2" = region 3, ladder slot 2; "state.0"...).</summary>
        public readonly string Id;
        public readonly string Name;
        /// <summary>The handle the scene calls them by.</summary>
        public readonly string Handle;
        public readonly string Crew;
        public readonly RacerAttitude Attitude;
        public readonly VehicleID Car;
        /// <summary>0 (rookie) .. 1 (the best in the state).</summary>
        public readonly double Skill;
        public readonly int Region;
        /// <summary>Paint (0xRRGGBB) and underglow (0xRRGGBB) of their tuned car.</summary>
        public readonly uint Paint, Glow;
        /// <summary>Upgrade levels of their tuned car (same shop rules as the player's).</summary>
        public readonly UpgradeLevels Tune;
        /// <summary>Ladder points they start the save with.</summary>
        public readonly int BasePoints;

        public RacerProfile(string id, string name, string handle, string crew, RacerAttitude attitude, VehicleID car, double skill,
                            int region, uint paint, uint glow, UpgradeLevels tune, int basePoints)
        {
            Id = id; Name = name; Handle = handle; Crew = crew; Attitude = attitude; Car = car; Skill = skill; Region = region;
            Paint = paint; Glow = glow; Tune = tune; BasePoints = basePoints;
        }

        public string Display => Name + " \"" + Handle + "\"";
        /// <summary>The handling their car races with.</summary>
        public VehicleSpec Spec => UpgradeShop.Spec(Car.Spec(), Tune);
    }

    /// <summary>
    /// Every NPC racer in the state, made the same way for every save: six per region ladder (slot 0 is the region's
    /// best) plus crews. Names, handles and crews are invented.
    /// </summary>
    public static class RaceRoster
    {
        public const int PerRegion = 6;

        static readonly string[] First =
        {
            "Dax", "Mira", "Teo", "Juniper", "Rook", "Sable", "Calla", "Idris", "Wren", "Nico", "Petra", "Ozzie", "Lena", "Brick",
            "Tamsin", "Hollis", "Vesna", "Kit", "Arlo", "Quinn", "Imani", "Soren", "Della", "Ruben", "Yara", "Fitz", "Noor", "Gideon",
            "Pip", "Marisol", "Callum", "Thea", "Bo", "Esme", "Lazlo", "Ines",
        };
        static readonly string[] Last =
        {
            "Vance", "Okoro", "Hale", "Marchetti", "Lindqvist", "Ashby", "Corrigan", "Delacroix", "Pryce", "Tanaka", "Moreau",
            "Whitlock", "Abara", "Kestler", "Rourke", "Santos", "Fairweather", "Nakamura", "Holloway", "Ivers", "Castellane", "Dunmore",
            "Kovac", "Sorensen", "Blackwood", "Quill", "Ferreira", "Osei", "Halvorsen", "Lark", "Mendez", "Strand", "Wilde", "Achterberg",
            "Beaumont", "Rask",
        };
        static readonly string[] Handles =
        {
            "Switchback", "Lowkey", "Halogen", "Ghostline", "Apex", "Feather", "Slipknot", "Static", "Redshift", "Hairpin", "Overcast",
            "Brake Check", "Clutch", "Mirage", "Night Owl", "Tailwind", "Sidestep", "Dropout", "Lantern", "Quarter Mile", "Afterburn",
            "Lucky Gear", "Gravel", "Neon Saint", "Smoke Signal", "Two Tone", "Wiper", "Paper Cut", "Fuse", "Northbound", "Shortcut",
            "Velvet", "Ricochet", "Daybreak", "Cold Start", "Torque",
        };
        /// <summary>Two crews per region (invented car clubs, not gangs).</summary>
        static readonly string[] Crews =
        {
            "Pier Nine Social", "Halogen Club", "Copper Mile", "Static Bloom", "Tidebreak Motor Club", "Paper Lanterns",
            "Ninth Gear", "Afterglow Union", "Switchback Society", "Ironbark Run", "Mirage Motor Club", "Dry Lake Drifters",
        };
        static readonly uint[] Paints = { 0xFF2D95, 0x2EF2E8, 0xFFB23E, 0x8F6BFF, 0x3DFF7A, 0xFF4B4B, 0xF2F2F2, 0x1A1A24, 0xFFD54A, 0x2E6BFF };
        static readonly uint[] Glows = { 0xFF2DD4, 0x2EF2FF, 0xFF8A1E, 0x9F7BFF, 0x3DFF9A, 0xFF3355 };

        /// <summary>Cars by tier (weaker first); higher skill picks from higher tiers.</summary>
        static readonly VehicleID[][] Tiers =
        {
            new[] { VehicleID.Kestrel, VehicleID.Dorado, VehicleID.Solace, VehicleID.Vesper },
            new[] { VehicleID.Bruiser, VehicleID.Arc, VehicleID.Seabreeze, VehicleID.Kestrel },
            new[] { VehicleID.KestrelMidnight, VehicleID.Stormhawk, VehicleID.Ombra, VehicleID.Razor },
            new[] { VehicleID.RazorNoir, VehicleID.KaitenR, VehicleID.Raijin, VehicleID.KreisR },
            new[] { VehicleID.Thunderline, VehicleID.Overdrive, VehicleID.Raijin, VehicleID.KaitenR },
        };

        static List<RacerProfile> all;
        static readonly object gate = new object();

        public static IReadOnlyList<RacerProfile> All
        {
            get
            {
                lock (gate) return all ??= Build();
            }
        }

        static List<RacerProfile> Build()
        {
            var list = new List<RacerProfile>();
            var rng = new SplitMix64(0x5A1A_2A10UL);
            var usedNames = new HashSet<string>();
            var usedHandles = new HashSet<string>();
            int serial = 0;
            for (int r = 0; r < RaceRegions.All.Length; r++)
            {
                // Mountains and the desert run quicker fields; Port Aurora's ladder is where everyone starts.
                double regionBase = r == 0 ? 0.30 : r == 4 || r == 5 ? 0.45 : 0.38;
                for (int slot = 0; slot < PerRegion; slot++)
                {
                    double skill = Math.Min(0.97, regionBase + (PerRegion - 1 - slot) * 0.1 + Rand(ref rng) * 0.04);
                    string first, last, handle;
                    do { first = First[(int)(rng.Next() % (ulong)First.Length)]; last = Last[(int)(rng.Next() % (ulong)Last.Length)]; }
                    while (!usedNames.Add(first + " " + last));
                    do handle = Handles[(int)(rng.Next() % (ulong)Handles.Length)]; while (!usedHandles.Add(handle) && usedHandles.Count < Handles.Length);
                    var attitude = (RacerAttitude)((serial * 7 + slot * 3 + r) % 6);
                    if (slot == 0 && attitude == RacerAttitude.Rookie) attitude = RacerAttitude.Veteran;
                    if (slot == PerRegion - 1 && attitude == RacerAttitude.Veteran) attitude = RacerAttitude.Rookie;
                    int tier = Math.Min(Tiers.Length - 1, (int)(skill * Tiers.Length));
                    var car = Tiers[tier][(int)(rng.Next() % (ulong)Tiers[tier].Length)];
                    int lvl = Math.Min(UpgradeShop.MaxLevel, (int)Math.Round(skill * 4));
                    var tune = new UpgradeLevels(lvl, Math.Max(0, lvl - (slot % 2)), Math.Min(UpgradeShop.MaxLevel, 1 + lvl / 2));
                    list.Add(new RacerProfile($"r.{r}.{slot}", first + " " + last, handle, Crews[r * 2 + slot % 2], attitude, car, skill, r,
                        Paints[(serial * 3 + 1) % Paints.Length], Glows[(serial + r) % Glows.Length], tune, 1000 - slot * 140 + (r == 4 || r == 5 ? 60 : 0)));
                    serial++;
                }
            }
            return list;
        }

        static double Rand(ref SplitMix64 r) => (r.Next() >> 11) * (1.0 / (1UL << 53));

        public static RacerProfile ById(string id)
        {
            var a = All;
            for (int i = 0; i < a.Count; i++) if (a[i].Id == id) return a[i];
            return null;
        }

        /// <summary>The region's racers, best first (ladder slot order).</summary>
        public static void OfRegion(int region, List<RacerProfile> into)
        {
            into.Clear();
            var a = All;
            for (int i = 0; i < a.Count; i++) if (a[i].Region == region) into.Add(a[i]);
        }

        /// <summary>Car tier 0..4 of a model (by top speed), for fair match-ups.</summary>
        public static int TierOf(VehicleSpec spec)
        {
            double v = spec.MaxSpeed;
            return v < 520 ? 0 : v < 570 ? 1 : v < 630 ? 2 : v < 700 ? 3 : 4;
        }
    }

    /// <summary>What NPC racers say (original lines; mild language only).</summary>
    public static class RaceLines
    {
        static readonly string[][] Offer =
        {
            new[] { "That's cute. You drive it, or just park it nice?", "I've got {0} that says you're a rear-view ornament.", "Race me. I could use a warm-up." },
            new[] { "Nice night for it. You in?", "No speeches. Just the road. {0}?", "Lights are green somewhere. Let's find them." },
            new[] { "You cut me off three blocks back. Settle it.", "Next light, we go. {0}. Don't flinch.", "You looking at my car? Race it, then." },
            new[] { "I was racing these streets before they had paint on them. Show me something.", "Old car, old driver, old tricks. Want to learn one?", "Easy pace, then all of it. {0}?" },
            new[] { "Smile, my followers are watching. Race?", "I need content, you need a lesson. Let's go.", "{0}, and I film the whole thing." },
            new[] { "Um. Hey. Do you... want to race? I mean: race me!", "First real race tonight. Go easy? Kidding. Don't.", "My cousin says I'm fast. Prove him wrong?" },
        };
        static readonly string[][] TheyWon =
        {
            new[] { "Told you. Rear-view ornament.", "Don't feel bad. Feel slow." },
            new[] { "Good run. Not good enough.", "Respect. Come back sharper." },
            new[] { "That's what you get!", "Stay in your lane. Literally." },
            new[] { "Patience beats horsepower. Write that down.", "Brake later, lift sooner. You'll get there." },
            new[] { "Clip that. Clip that right now.", "Thumbnail: your face. Title: nope." },
            new[] { "Wait, I WON? I mean, yeah. Obviously.", "Did that just happen? It did. Wow." },
        };
        static readonly string[][] TheyLost =
        {
            new[] { "My tyres were cold. That's the story and I'm sticking to it.", "Enjoy it. It won't happen twice." },
            new[] { "Clean driving. I'll remember that line.", "You earned that one." },
            new[] { "Rematch. Now. No? Later. Soon.", "That doesn't count, I had a bug on the windshield." },
            new[] { "Ha. You brake later than I did at your age. Careful.", "Well driven. Don't let it go to your head." },
            new[] { "We're not posting that one.", "Okay, delete. Delete everything." },
            new[] { "Okay. Okay. I'm learning. Same time next week?", "You're really good. That's annoying." },
        };
        static readonly string[] Decline = { "Another time, then.", "Your loss.", "Scared of the dark?", "Fine. Keep the paint pretty." };
        static readonly string[] Grudge =
        {
            "You again. Last time was luck.", "I still owe you one.", "{0} between us. Let's fix that.", "Been waiting for you to show up.",
        };

        static string Pick(string[] lines, int seed) => lines[(int)((uint)seed % (uint)lines.Length)];

        public static string OfferLine(RacerProfile r, int seed, string wager) => string.Format(Pick(Offer[(int)r.Attitude], seed), wager ?? "a race");
        public static string WinLine(RacerProfile r, int seed) => Pick(TheyWon[(int)r.Attitude], seed);
        public static string LoseLine(RacerProfile r, int seed) => Pick(TheyLost[(int)r.Attitude], seed);
        public static string DeclineLine(int seed) => Pick(Decline, seed);
        public static string GrudgeLine(int seed, int myWins, int theirWins) => string.Format(Pick(Grudge, seed), myWins + "-" + theirWins);

        /// <summary>Every line (the content checks scan them for banned words).</summary>
        public static IEnumerable<string> Everything()
        {
            foreach (var set in new[] { Offer, TheyWon, TheyLost }) foreach (var a in set) foreach (var s in a) yield return s;
            foreach (var s in Decline) yield return s;
            foreach (var s in Grudge) yield return s;
        }
    }
}
