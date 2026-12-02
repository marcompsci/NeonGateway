using System;
using System.Collections.Generic;

namespace NeonCore
{
    // Phase 27: rare watches. Two invented makers with their own design languages (nothing here copies a real brand,
    // logo or model): Aubervane, an old-school maker of divers and dress watches whose signature is an open triangle at
    // twelve and a wave-cut "tide ring" chapter ring; and Kairovant, an avant-garde sports-luxury house known for its
    // asymmetric shield case with the crown at four and a split, lightning-cut seconds hand.

    public enum WatchMaker { Aubervane, Kairovant }
    public enum WatchCase { Round, Cushion, Tonneau, Shield, Barrel }
    public enum WatchMetal { Steel, RoseGold, YellowGold, Titanium, BlackCeramic, Platinum }
    public enum DialFinish { Sunburst, TideWave, Stone, Lacquer, OpenWork, Grain }
    public enum HandStyle { Leaf, Spear, Lantern, Needle, Arrow }
    public enum MarkerStyle { Dots, Bars, Numerals, Arrows, Diamonds }
    public enum BezelStyle { Plain, DiveTicks, Stepped, TideRing }
    public enum StrapStyle { Leather, Rubber, Mesh, Link }
    public enum Complication { None, Moonphase, Chrono, BigDate, Orbital, PowerReserve }

    public enum WatchMissionKind
    {
        /// <summary>A rumour in the texts and the news: a collector's piece in a mansion vault (the code's clue is in the room).</summary>
        Rumour,
        /// <summary>A collector's riddle naming a hidden spot: search it.</summary>
        Riddle,
        /// <summary>A trail of three hidden spots, each with part of a mansion vault's code.</summary>
        Trail,
        /// <summary>A mansion vault whose code is on a photo hidden at another spot.</summary>
        Vault,
    }

    public sealed class WatchDef
    {
        public string Id;
        public WatchMaker Maker;
        public string Model;
        public int Value;
        public WatchCase Case;
        public WatchMetal Metal;
        public Rgb Dial;
        public DialFinish Finish;
        public HandStyle Hands;
        public MarkerStyle Markers;
        public BezelStyle Bezel;
        public StrapStyle Strap;
        public Rgb StrapColour;
        public Complication Complication;
        /// <summary>Case diameter, millimetres.</summary>
        public int Size;
        public int Year;
        public WatchMissionKind Mission;
        public string Blurb;

        public string MakerName => Watches.MakerName(Maker);
        public string FullName => MakerName + " " + Model;
        public LootItem Item => new LootItem(LootKind.Watch, Id, FullName, Value);
    }

    /// <summary>One step of a watch mission: go to an anchor and search (or open the mansion vault there).</summary>
    public struct WatchStep
    {
        public AnchorKind Place;
        public int Index;
        /// <summary>Shown while this step is next.</summary>
        public string Hint;
        /// <summary>The mansion vault (open it with the code) rather than a search.</summary>
        public bool Vault;
        /// <summary>What searching here reveals (the next clue, part of a code).</summary>
        public string Reveal;
    }

    public sealed class WatchMission
    {
        public WatchDef Watch;
        public WatchMissionKind Kind;
        public string Title;
        /// <summary>The text/news line that starts it.</summary>
        public string Intro;
        public readonly List<WatchStep> Steps = new List<WatchStep>();
        /// <summary>The vault (Rumour, Trail, Vault kinds), else null.</summary>
        public SafeDef VaultSafe;
    }

    public static class Watches
    {
        /// <summary>How many watch missions are open at once (the next opens when one is finished).</summary>
        public const int OpenAtOnce = 2;
        /// <summary>Metres from a hidden spot's anchor at which it can be searched.</summary>
        public const double SearchRadiusMetres = 12;
        public const double FenceShare = 0.70;

        public static string MakerName(WatchMaker m) => m == WatchMaker.Aubervane ? "Aubervane" : "Kairovant";

        public static string MakerBlurb(WatchMaker m) => m == WatchMaker.Aubervane
            ? "Aubervane: divers and dress watches since 1891, from a workshop above a lake town. Signature: an open triangle at twelve and the wave-cut tide ring."
            : "Kairovant: the young house that builds watches like race cars. Signature: the shield case with its crown at four and the split seconds hand.";

        static Rgb C(float r, float g, float b) => new Rgb(r, g, b);

        static WatchDef W(string id, WatchMaker mk, string model, int value, WatchCase cs, WatchMetal metal, Rgb dial, DialFinish fin, HandStyle hands,
                          MarkerStyle marks, BezelStyle bezel, StrapStyle strap, Rgb strapCol, Complication comp, int size, int year, WatchMissionKind mission, string blurb) =>
            new WatchDef
            {
                Id = id, Maker = mk, Model = model, Value = value, Case = cs, Metal = metal, Dial = dial, Finish = fin, Hands = hands, Markers = marks,
                Bezel = bezel, Strap = strap, StrapColour = strapCol, Complication = comp, Size = size, Year = year, Mission = mission, Blurb = blurb,
            };

        public static readonly IReadOnlyList<WatchDef> All = new[]
        {
            // Aubervane: classic divers and dress pieces.
            W("aub.abyssal", WatchMaker.Aubervane, "Abyssal 300", 128_000, WatchCase.Round, WatchMetal.Steel, C(0.05f, 0.16f, 0.32f), DialFinish.TideWave, HandStyle.Lantern, MarkerStyle.Dots, BezelStyle.DiveTicks, StrapStyle.Rubber, C(0.08f, 0.1f, 0.14f), Complication.None, 41, 1968, WatchMissionKind.Rumour,
              "A 1968 diver with a deep-sea blue tide dial and lantern hands that glow like a harbour buoy."),
            W("aub.soiree", WatchMaker.Aubervane, "Soirée Plate", 142_000, WatchCase.Round, WatchMetal.RoseGold, C(0.93f, 0.9f, 0.84f), DialFinish.Lacquer, HandStyle.Leaf, MarkerStyle.Bars, BezelStyle.Plain, StrapStyle.Leather, C(0.24f, 0.13f, 0.07f), Complication.None, 38, 1974, WatchMissionKind.Riddle,
              "Barely thicker than a coin: cream lacquer, rose-gold leaf hands and a chocolate strap."),
            W("aub.lune", WatchMaker.Aubervane, "Lune Calme", 236_000, WatchCase.Round, WatchMetal.YellowGold, C(0.06f, 0.08f, 0.2f), DialFinish.Sunburst, HandStyle.Leaf, MarkerStyle.Numerals, BezelStyle.Stepped, StrapStyle.Leather, C(0.08f, 0.08f, 0.1f), Complication.Moonphase, 39, 1981, WatchMissionKind.Trail,
              "A midnight sunburst dial with a gold moon rising over a painted bay at six."),
            W("aub.regate", WatchMaker.Aubervane, "Régate Chrono", 188_000, WatchCase.Round, WatchMetal.Steel, C(0.92f, 0.92f, 0.9f), DialFinish.Grain, HandStyle.Spear, MarkerStyle.Arrows, BezelStyle.Stepped, StrapStyle.Link, C(0.6f, 0.62f, 0.64f), Complication.Chrono, 40, 1972, WatchMissionKind.Vault,
              "Built for sailing races: a silver grain dial, three sub-dials and a ten-minute countdown in orange."),
            W("aub.tidemark", WatchMaker.Aubervane, "Tidemark GMT", 164_000, WatchCase.Round, WatchMetal.Steel, C(0.1f, 0.3f, 0.28f), DialFinish.TideWave, HandStyle.Arrow, MarkerStyle.Dots, BezelStyle.TideRing, StrapStyle.Link, C(0.6f, 0.62f, 0.64f), Complication.BigDate, 40, 1990, WatchMissionKind.Rumour,
              "Sea-glass green, an arrow hand for a second time zone and the big double-window date."),
            W("aub.vieuxport", WatchMaker.Aubervane, "Vieux Port", 112_000, WatchCase.Cushion, WatchMetal.Steel, C(0.95f, 0.93f, 0.86f), DialFinish.Grain, HandStyle.Needle, MarkerStyle.Numerals, BezelStyle.Plain, StrapStyle.Leather, C(0.4f, 0.26f, 0.12f), Complication.None, 37, 1956, WatchMissionKind.Riddle,
              "A cushion-cased harbourmaster's watch with big painted numerals you can read in the fog."),
            W("aub.cendre", WatchMaker.Aubervane, "Cendre", 154_000, WatchCase.Tonneau, WatchMetal.Platinum, C(0.36f, 0.37f, 0.4f), DialFinish.Stone, HandStyle.Needle, MarkerStyle.Bars, BezelStyle.Plain, StrapStyle.Leather, C(0.12f, 0.12f, 0.13f), Complication.None, 36, 1999, WatchMissionKind.Vault,
              "A barrel-shaped platinum case and a dial cut from grey volcanic stone. No two are alike."),
            W("aub.brume", WatchMaker.Aubervane, "Brume Perpétuelle", 412_000, WatchCase.Round, WatchMetal.Platinum, C(0.78f, 0.82f, 0.86f), DialFinish.Sunburst, HandStyle.Leaf, MarkerStyle.Diamonds, BezelStyle.TideRing, StrapStyle.Leather, C(0.1f, 0.14f, 0.26f), Complication.Moonphase, 40, 2008, WatchMissionKind.Trail,
              "Aubervane's masterpiece: a fog-grey dial, diamond markers and a calendar that knows every leap year."),
            W("aub.phare", WatchMaker.Aubervane, "Phare Night Diver", 176_000, WatchCase.Round, WatchMetal.Titanium, C(0.04f, 0.04f, 0.05f), DialFinish.Grain, HandStyle.Lantern, MarkerStyle.Arrows, BezelStyle.DiveTicks, StrapStyle.Rubber, C(0.95f, 0.45f, 0.1f), Complication.PowerReserve, 43, 2014, WatchMissionKind.Rumour,
              "A lighthouse-keeper's diver: matte black, huge lume and a power-reserve gauge shaped like a beam."),
            W("aub.etoile", WatchMaker.Aubervane, "Étoile du Soir", 268_000, WatchCase.Cushion, WatchMetal.RoseGold, C(0.32f, 0.08f, 0.12f), DialFinish.Lacquer, HandStyle.Spear, MarkerStyle.Diamonds, BezelStyle.Stepped, StrapStyle.Leather, C(0.16f, 0.05f, 0.06f), Complication.None, 38, 1988, WatchMissionKind.Riddle,
              "Oxblood lacquer and rose gold, made for one evening in 1988 and worn twice."),
            W("aub.marin", WatchMaker.Aubervane, "Marin Chronomètre", 318_000, WatchCase.Round, WatchMetal.YellowGold, C(0.96f, 0.94f, 0.88f), DialFinish.Lacquer, HandStyle.Spear, MarkerStyle.Numerals, BezelStyle.Plain, StrapStyle.Leather, C(0.06f, 0.07f, 0.12f), Complication.PowerReserve, 42, 1962, WatchMissionKind.Vault,
              "A deck chronometer shrunk to the wrist: enamel dial, blued spear hands, two days of power."),
            // Kairovant: avant-garde sports luxury.
            W("kai.vortex", WatchMaker.Kairovant, "Vortex SK-1", 224_000, WatchCase.Shield, WatchMetal.Titanium, C(0.08f, 0.08f, 0.09f), DialFinish.OpenWork, HandStyle.Needle, MarkerStyle.Bars, BezelStyle.Plain, StrapStyle.Rubber, C(0.9f, 0.2f, 0.55f), Complication.None, 44, 2016, WatchMissionKind.Trail,
              "Skeletonised so you can see every wheel spin, in a titanium shield with a magenta strap."),
            W("kai.shard", WatchMaker.Kairovant, "Shard Carbon", 196_000, WatchCase.Shield, WatchMetal.BlackCeramic, C(0.12f, 0.12f, 0.13f), DialFinish.Grain, HandStyle.Arrow, MarkerStyle.Arrows, BezelStyle.Stepped, StrapStyle.Rubber, C(0.1f, 0.1f, 0.1f), Complication.Chrono, 45, 2019, WatchMissionKind.Rumour,
              "Forged carbon and black ceramic, with a chronograph that resets in one hard snap."),
            W("kai.orbital", WatchMaker.Kairovant, "Orbital Zero", 488_000, WatchCase.Round, WatchMetal.Platinum, C(0.05f, 0.06f, 0.1f), DialFinish.OpenWork, HandStyle.Needle, MarkerStyle.Dots, BezelStyle.Stepped, StrapStyle.Leather, C(0.05f, 0.05f, 0.08f), Complication.Orbital, 43, 2021, WatchMissionKind.Trail,
              "No hands at all: three tiny satellites orbit the dial and the one at the top tells the hour. Nine made."),
            W("kai.fault", WatchMaker.Kairovant, "Fault Line", 248_000, WatchCase.Shield, WatchMetal.RoseGold, C(0.18f, 0.16f, 0.15f), DialFinish.Stone, HandStyle.Arrow, MarkerStyle.Bars, BezelStyle.Plain, StrapStyle.Rubber, C(0.3f, 0.2f, 0.15f), Complication.BigDate, 42, 2020, WatchMissionKind.Vault,
              "A slate dial split by a rose-gold seam, like the hills after a quake."),
            W("kai.ion", WatchMaker.Kairovant, "Ion Racer", 136_000, WatchCase.Barrel, WatchMetal.Steel, C(0.1f, 0.55f, 0.95f), DialFinish.Sunburst, HandStyle.Arrow, MarkerStyle.Numerals, BezelStyle.Stepped, StrapStyle.Rubber, C(0.1f, 0.4f, 0.9f), Complication.Chrono, 41, 2017, WatchMissionKind.Riddle,
              "Electric-blue sunburst, a barrel case and a lap counter for the Harborline circuit."),
            W("kai.monolith", WatchMaker.Kairovant, "Monolith", 302_000, WatchCase.Barrel, WatchMetal.BlackCeramic, C(0.02f, 0.02f, 0.02f), DialFinish.Lacquer, HandStyle.Needle, MarkerStyle.Dots, BezelStyle.Plain, StrapStyle.Rubber, C(0.02f, 0.02f, 0.02f), Complication.None, 44, 2022, WatchMissionKind.Rumour,
              "Black on black on black. You read it by the light catching the hands."),
            W("kai.prism", WatchMaker.Kairovant, "Prism Sapphire", 456_000, WatchCase.Shield, WatchMetal.Titanium, C(0.7f, 0.85f, 0.95f), DialFinish.OpenWork, HandStyle.Needle, MarkerStyle.Diamonds, BezelStyle.Plain, StrapStyle.Rubber, C(0.85f, 0.9f, 0.95f), Complication.Orbital, 43, 2024, WatchMissionKind.Vault,
              "A case milled from one clear sapphire crystal. The whole movement floats in it."),
            W("kai.halo", WatchMaker.Kairovant, "Halo Skeleton", 214_000, WatchCase.Round, WatchMetal.RoseGold, C(0.2f, 0.12f, 0.1f), DialFinish.OpenWork, HandStyle.Spear, MarkerStyle.Dots, BezelStyle.TideRing, StrapStyle.Leather, C(0.3f, 0.15f, 0.08f), Complication.PowerReserve, 41, 2018, WatchMissionKind.Riddle,
              "A rose-gold ring holds the movement in mid-air: the 'halo' that started a fashion."),
            W("kai.rally", WatchMaker.Kairovant, "Rally Grid", 118_000, WatchCase.Barrel, WatchMetal.Steel, C(0.95f, 0.85f, 0.2f), DialFinish.Grain, HandStyle.Arrow, MarkerStyle.Numerals, BezelStyle.Stepped, StrapStyle.Rubber, C(0.12f, 0.12f, 0.12f), Complication.Chrono, 40, 2015, WatchMissionKind.Rumour,
              "Taxi-yellow grain dial and a chequered seconds track. Loud on purpose."),
            W("kai.tempest", WatchMaker.Kairovant, "Tempest Cage", 372_000, WatchCase.Shield, WatchMetal.Platinum, C(0.25f, 0.3f, 0.38f), DialFinish.TideWave, HandStyle.Needle, MarkerStyle.Bars, BezelStyle.Plain, StrapStyle.Mesh, C(0.7f, 0.72f, 0.75f), Complication.Orbital, 44, 2023, WatchMissionKind.Trail,
              "A storm-grey wave dial over a balance that swings in a cage of its own, no cage needed."),
            W("kai.zerog", WatchMaker.Kairovant, "Zero Gravity One", 500_000, WatchCase.Shield, WatchMetal.BlackCeramic, C(0.06f, 0.05f, 0.12f), DialFinish.OpenWork, HandStyle.Needle, MarkerStyle.Diamonds, BezelStyle.Stepped, StrapStyle.Rubber, C(0.35f, 0.15f, 0.7f), Complication.Orbital, 45, 2025, WatchMissionKind.Vault,
              "The one collectors whisper about: a single piece, violet and black, with satellites that drift like they're in space."),
        };

        public static WatchDef Find(string id)
        {
            foreach (var w in All) if (w.Id == id) return w;
            return null;
        }

        static int R(ref SplitMix64 rng, int n) => (int)(rng.Next() % (ulong)Math.Max(1, n));

        static readonly string[] Collectors = { "an old collector in the hills", "a jeweller who owes the wrong people", "a retired harbour pilot", "a film producer's estate", "a racing team's former owner" };
        static readonly string[] RiddleLines =
        {
            "Where the fog arrives first and the gulls keep watch, look under what faces home.",
            "Climb until the city is a postcard; the time waits beside the highest bench.",
            "Iron sleeps here in rows of rust. Find the one door that still locks.",
            "Pine smoke and quiet: the cabin's woodpile hides more than wood.",
            "Lanterns on the water, a boardwalk that creaks: count the planks to the end.",
        };

        /// <summary>The mission for a watch in this save (positions by anchor; the vault's code from the seed).</summary>
        public static WatchMission MissionFor(LootState s, WatchDef w)
        {
            var rng = new SplitMix64(Safes.Mix(s.Seed, "watch." + w.Id, 0));
            var m = new WatchMission { Watch = w, Kind = w.Mission };
            string who = Collectors[R(ref rng, Collectors.Length)];
            int hideouts = Math.Max(1, StateAnchors.Count(AnchorKind.WatchHideout));
            int mansions = Math.Max(1, StateAnchors.Count(AnchorKind.Mansion));
            int h0 = R(ref rng, hideouts), mansion = R(ref rng, mansions);
            string vaultId = "vault." + w.Id;
            switch (w.Mission)
            {
                case WatchMissionKind.Rumour:
                {
                    m.Title = "Rumour: the " + w.FullName;
                    var place = StateAnchors.Get(AnchorKind.Mansion, mansion);
                    m.Intro = $"Word on the street: {who} keeps a {w.FullName} in a wall vault at the {place.Name}. The code is somewhere in that room.";
                    m.VaultSafe = Safes.Make(s.Seed, vaultId, AnchorKind.Mansion, mansion, 0, SafeCodeKind.Digits6, w.Id);
                    m.Steps.Add(new WatchStep { Place = AnchorKind.Mansion, Index = mansion, Vault = true, Hint = $"Get into the {place.Name} and open the vault. Its code is written down in that room." });
                    break;
                }
                case WatchMissionKind.Riddle:
                {
                    m.Title = "Collector's riddle: the " + w.FullName;
                    var spot = StateAnchors.Get(AnchorKind.WatchHideout, h0);
                    string line = RiddleLines[R(ref rng, RiddleLines.Length)];
                    m.Intro = $"A collector's riddle, posted in the Tidewire classifieds: \"{line}\" Somewhere in {spot.Region}.";
                    m.Steps.Add(new WatchStep { Place = AnchorKind.WatchHideout, Index = h0, Hint = $"\"{line}\" ({spot.Region}). Search the spot it means.", Reveal = $"Wrapped in oilcloth: the {w.FullName}." });
                    break;
                }
                case WatchMissionKind.Trail:
                case WatchMissionKind.Vault:
                {
                    var place = StateAnchors.Get(AnchorKind.Mansion, mansion);
                    var vault = Safes.Make(s.Seed, vaultId, AnchorKind.Mansion, mansion, 0, SafeCodeKind.Digits6, w.Id);
                    // The code lives away from the room: on the trail (two digits per spot) or on one hidden photo.
                    vault.Clue = ClueKind.PhotoBack;
                    vault.ClueSpot = null;
                    vault.ClueTitle = "Found on the trail";
                    m.VaultSafe = vault;
                    if (w.Mission == WatchMissionKind.Trail)
                    {
                        m.Title = "The trail of the " + w.FullName;
                        m.Intro = $"A text from an unknown number: \"The {w.FullName} is in a vault at the {place.Name}. Three of us each hid a piece of the code. Start where the gulls watch.\"";
                        vault.ClueLines = new[] { "Three pieces:", vault.Code.Substring(0, 2), vault.Code.Substring(2, 2), vault.Code.Substring(4, 2) };
                        for (int i = 0; i < 3; i++)
                        {
                            var spot = StateAnchors.Get(AnchorKind.WatchHideout, h0 + i);
                            string part = vault.Code.Substring(i * 2, 2);
                            string next = i < 2 ? " Another piece is hidden at the next spot on your LOOT app." : $" That's all three: the vault at the {place.Name} is next.";
                            m.Steps.Add(new WatchStep { Place = AnchorKind.WatchHideout, Index = h0 + i, Hint = $"Piece {i + 1} of 3 is hidden near the {spot.Name}.",
                                                        Reveal = $"A tin with a card inside: piece {i + 1} of the code is \"{part}\".{next}" });
                        }
                    }
                    else
                    {
                        m.Title = "The vault of the " + w.FullName;
                        var spot = StateAnchors.Get(AnchorKind.WatchHideout, h0);
                        m.Intro = $"The news says the {place.Name} changed hands, but the old owner never emptied the vault. He kept its code on a photo, hidden near the {spot.Name}.";
                        vault.ClueLines = new[] { "On the back of the photo:", vault.Code };
                        m.Steps.Add(new WatchStep { Place = AnchorKind.WatchHideout, Index = h0, Hint = $"Find the old owner's photo near the {spot.Name}.",
                                                    Reveal = $"A photo of the {place.Name} in summer. On the back, in pencil: {vault.Code}" });
                    }
                    m.Steps.Add(new WatchStep { Place = AnchorKind.Mansion, Index = mansion, Vault = true, Hint = $"Open the vault at the {place.Name} with the code you found." });
                    break;
                }
            }
            return m;
        }

        public static int StepOf(LootState s, WatchDef w) => s.WatchSteps.TryGetValue(w.Id, out int n) ? n : 0;
        public static bool Done(LootState s, WatchDef w) => s.WatchesFound.Contains(w.Id);

        /// <summary>The watch missions open now: the first not-yet-found ones in catalogue order.</summary>
        public static List<WatchDef> Open(LootState s, List<WatchDef> into = null)
        {
            into ??= new List<WatchDef>();
            into.Clear();
            foreach (var w in All)
            {
                if (Done(s, w)) continue;
                into.Add(w);
                if (into.Count >= OpenAtOnce) break;
            }
            return into;
        }

        public static bool IsOpen(LootState s, WatchDef w)
        {
            int n = 0;
            foreach (var x in All)
            {
                if (Done(s, x)) continue;
                if (x == w) return true;
                if (++n >= OpenAtOnce) return false;
            }
            return false;
        }

        public enum SearchResult { NotHere, Revealed, Found }

        /// <summary>Searching a hidden spot (a non-vault step) for an open mission: moves it on; the last step of a riddle
        /// puts the watch in the player's hands (carried).</summary>
        public static SearchResult Search(LootState s, WatchMission m, AnchorKind place, int index)
        {
            if (!IsOpen(s, m.Watch)) return SearchResult.NotHere;
            int step = StepOf(s, m.Watch);
            if (step >= m.Steps.Count) return SearchResult.NotHere;
            var st = m.Steps[step];
            int count = Math.Max(1, StateAnchors.Count(st.Place));
            if (st.Vault || st.Place != place || ((st.Index % count) + count) % count != ((index % count) + count) % count) return SearchResult.NotHere;
            s.WatchSteps[m.Watch.Id] = step + 1;
            if (step + 1 >= m.Steps.Count)
            {
                s.WatchesFound.Add(m.Watch.Id);
                s.Carried.Add(m.Watch.Item);
                return SearchResult.Found;
            }
            return SearchResult.Revealed;
        }

        /// <summary>The vault safe to show in a mansion now (an open mission whose next step is that mansion's vault).</summary>
        public static WatchMission VaultAt(LootState s, int mansionIndex)
        {
            int count = Math.Max(1, StateAnchors.Count(AnchorKind.Mansion));
            foreach (var w in All)
            {
                if (!IsOpen(s, w)) continue;
                var m = MissionFor(s, w);
                int step = StepOf(s, w);
                if (step < m.Steps.Count && m.Steps[step].Vault && m.Steps[step].Index % count == mansionIndex % count) return m;
            }
            return null;
        }

        /// <summary>After the vault is opened and looted (Safes.Loot adds the watch): the mission is finished.</summary>
        public static void VaultOpened(LootState s, WatchMission m) => s.WatchSteps[m.Watch.Id] = m.Steps.Count;
    }

    /// <summary>The fence (Crown &amp; Dial style buyer at Fence anchors): what it pays for loot.</summary>
    public static class Fence
    {
        public static double ShareFor(LootKind k) => k switch
        {
            LootKind.Watch => Watches.FenceShare,
            LootKind.Jewellery => 0.5,
            LootKind.Art => 0.55,
            LootKind.Package => 0.6,
            _ => 1.0,
        };

        public static int Offer(LootItem it) => (int)Math.Round(it.Value * ShareFor(it.Kind), MidpointRounding.AwayFromZero);

        /// <summary>Sells a stored item (index into Stored) or a carried one (carried = true). Returns the cash paid.</summary>
        public static int? Sell(PlayerProgress p, LootState s, int index, bool carried, double now = 0)
        {
            var list = carried ? s.Carried : s.Stored;
            if (index < 0 || index >= list.Count || list[index].Kind == LootKind.CashBag) return null;
            var it = list[index];
            list.RemoveAt(index);
            int pay = Offer(it);
            p.Earn(pay, LedgerCategory.SideHustle, "Sold to the fence: " + it.Name, now);
            s.FencedTotal += pay;
            return pay;
        }
    }
}
