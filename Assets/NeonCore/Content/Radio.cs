using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>How a track feels; decides the instruments the beat machine uses.</summary>
    public enum TrackMood
    {
        /// <summary>Slow, dark, distorted 808s and double-time hats.</summary>
        Heavy,
        /// <summary>Mid-tempo, plucky keys, clean bass.</summary>
        Cool,
        /// <summary>Lazy swing, electric piano, vinyl hiss.</summary>
        Chill,
        /// <summary>Bouncy, whistle lead, the biggest sliding 808 on the dial.</summary>
        Bay,
        /// <summary>Round 6: smooth R&amp;B and soul: warm tremolo keys, a round clean bass, a sung-sounding lead.</summary>
        Soul,
        /// <summary>Round 6: lo-fi jazzy beats: dusty, low-passed drums, tape-wobbled keys, vinyl.</summary>
        LoFi,
    }

    public enum KeysSound { ElectricPiano, DarkPad, Pluck, Bells }

    /// <summary>
    /// One instrumental on Aurora FM. Everything on the station is original and synthesized on the device from
    /// these patterns by `BeatMachine` (no audio files, no streaming). Artists and titles are invented.
    /// Patterns are 16 steps (one bar of 16ths): kick/snare 'x' hit; hats 'x' closed, 'o' open, 'r' roll, '.' rest;
    /// bass digits '0'...'7' are degrees of the natural minor scale ('7' = the octave), '-' holds, '.' rests;
    /// the lead is 32 steps (two bars) in the same notation, played on the hook.
    /// </summary>
    public sealed class RadioTrack
    {
        public string Id, Title, Artist;
        public TrackMood Mood;
        public double Bpm;
        /// <summary>MIDI note of the key's root (the bass plays it an octave or two down).</summary>
        public int Root;
        /// <summary>0...0.35 of a step: how late the off-beat 16ths land.</summary>
        public double Swing;
        public string Kick, Snare, Hats, Bass, Lead;
        /// <summary>Scale degree each bar's chord is built on (four bars, repeating).</summary>
        public int[] Chords;
        public KeysSound Keys;
        /// <summary>808 saturation (1 clean ... 4 filthy) and how long a note rings (seconds).</summary>
        public double BassDrive, BassDecay;
        /// <summary>Clap instead of a snare.</summary>
        public bool Clap;
        public int Bars = 56;

        public double Duration => Bars * 4 * 60.0 / Bpm;
        public string Credit => Artist;
    }

    /// <summary>Aurora FM: Port Aurora's station. Original hip-hop instrumentals made on the phone.</summary>
    public static class AuroraFM
    {
        public const string Name = "Aurora FM";
        public const string Tagline = "Port Aurora after dark";

        /// <summary>The dial: Aurora FM (heavy and Bay bounce), its late-night sister (chill and cool), and since round 6
        /// Velvet Hour (smooth R&amp;B and soul) and Driftwood Lo-Fi (jazzy lo-fi beats).</summary>
        public static readonly IReadOnlyList<RadioStation> Stations = new[]
        {
            new RadioStation { Name = "Aurora FM", Tagline = "Heavy hitters and harbour bounce", Tracks = new[] { 0, 2, 4, 3 } },
            new RadioStation { Name = "Low Tide 88.1", Tagline = "Chill keys for the night shift", Tracks = new[] { 1, 5, 3 } },
            new RadioStation { Name = "Velvet Hour 94.7", Tagline = "Smooth soul and slow-burn R&B", Tracks = new[] { 6, 7, 8 } },
            new RadioStation { Name = "Driftwood Lo-Fi", Tagline = "Dusty beats to drive slow to", Tracks = new[] { 9, 10, 11 } },
        };

        public static readonly IReadOnlyList<RadioTrack> Tracks = new[]
        {
            new RadioTrack
            {
                Id = "fogLineBounce", Title = "Fog Line Bounce", Artist = "Kilo Tide", Mood = TrackMood.Bay, Bpm = 98, Root = 41, Swing = 0.12,
                Kick  = "x..x..x...x.x...", Snare = "....x.......x...", Hats = "x.x.x.xox.x.x.xr",
                Bass  = "0--.0-.3-.5-3-.2", Lead = "7.5.3...5.3.0...7.5.3...2.3.5...",
                Chords = new[] { 0, 5, 3, 4 }, Keys = KeysSound.Pluck, BassDrive = 3.2, BassDecay = 0.9, Clap = true,
            },
            new RadioTrack
            {
                Id = "harborLights3am", Title = "Harbor Lights at 3 AM", Artist = "Saint Lowtide", Mood = TrackMood.Chill, Bpm = 78, Root = 45, Swing = 0.28,
                Kick  = "x......x..x.....", Snare = "....x.......x..x", Hats = "x.x.x.x.x.x.x.x.",
                Bass  = "0---...0..3-....", Lead = "4...3.2.0.......4...5.4.2.......",
                Chords = new[] { 0, 3, 5, 4 }, Keys = KeysSound.ElectricPiano, BassDrive = 1.3, BassDecay = 0.7,
            },
            new RadioTrack
            {
                Id = "concreteHalo", Title = "Concrete Halo", Artist = "Marrow & Mint", Mood = TrackMood.Heavy, Bpm = 70, Root = 38, Swing = 0.0,
                Kick  = "x.....x...x..x..", Snare = "........x.......", Hats = "xxxrxxxxxrxxxxrx",
                Bass  = "0-----.0--5-3-2-", Lead = "0.......2.3.....0.......5.3.2...",
                Chords = new[] { 0, 5, 6, 4 }, Keys = KeysSound.DarkPad, BassDrive = 3.8, BassDecay = 1.4,
            },
            new RadioTrack
            {
                Id = "slowRollSignal", Title = "Slow Roll on Signal Street", Artist = "Velvet Nickel", Mood = TrackMood.Cool, Bpm = 88, Root = 43, Swing = 0.18,
                Kick  = "x...x.....x.x...", Snare = "....x.......x...", Hats = "x.xox.x.x.xox.x.",
                Bass  = "0.0...3.5.....3.", Lead = "7...5...4.3.....7...5...3.4.5...",
                Chords = new[] { 0, 2, 5, 4 }, Keys = KeysSound.Pluck, BassDrive = 1.6, BassDecay = 0.5,
            },
            new RadioTrack
            {
                Id = "pierNineKnock", Title = "Pier Nine Knock", Artist = "Big Ox Ferris", Mood = TrackMood.Bay, Bpm = 94, Root = 40, Swing = 0.1,
                Kick  = "x.x...x..x..x...", Snare = "....x.......x...", Hats = "x.x.x.x.x.x.xrx.",
                Bass  = "0-.0-.0-3-.5-7-.", Lead = "3.3.5...7...5.3.3.3.5...2...0...",
                Chords = new[] { 0, 6, 5, 4 }, Keys = KeysSound.Bells, BassDrive = 3.5, BassDecay = 1.1, Clap = true,
            },
            new RadioTrack
            {
                Id = "nightMarketDrift", Title = "Night Market Drift", Artist = "Luma Vale", Mood = TrackMood.Chill, Bpm = 84, Root = 47, Swing = 0.24,
                Kick  = "x.......x.x.....", Snare = "....x.......x...", Hats = "x.x.x.x.x.x.x.xo",
                Bass  = "0-..2-..3-..4-..", Lead = "2.3.4.......0...2.3.5.....4.3...",
                Chords = new[] { 0, 5, 2, 6 }, Keys = KeysSound.ElectricPiano, BassDrive = 1.2, BassDecay = 0.6,
            },
            // Round 6: Velvet Hour 94.7 (soul / R&B).
            new RadioTrack
            {
                Id = "porchlightPromise", Title = "Porchlight Promise", Artist = "June Avery & the Low Lights", Mood = TrackMood.Soul, Bpm = 82, Root = 46, Swing = 0.16,
                Kick  = "x......x..x.....", Snare = "....x.......x...", Hats = "x.x.x.x.x.x.x.xo",
                Bass  = "0-..0.3-4-..3.2-", Lead = "4.5.4.2.0.......2.4.5.7.5.......",
                Chords = new[] { 0, 3, 6, 4 }, Keys = KeysSound.ElectricPiano, BassDrive = 1.1, BassDecay = 0.8, Clap = true,
            },
            new RadioTrack
            {
                Id = "slowDanceTideRoad", Title = "Slow Dance on Tide Road", Artist = "Calvin Rue", Mood = TrackMood.Soul, Bpm = 74, Root = 43, Swing = 0.2,
                Kick  = "x.........x..x..", Snare = "....x.......x...", Hats = "x...x.x.x...x.x.",
                Bass  = "0---..5.3---..2.", Lead = "7...5.4.3...2...4...5...7.5.4...",
                Chords = new[] { 0, 5, 3, 4 }, Keys = KeysSound.ElectricPiano, BassDrive = 1.0, BassDecay = 1.0,
            },
            new RadioTrack
            {
                Id = "sundayGold", Title = "Sunday Gold", Artist = "The Marigold Hours", Mood = TrackMood.Soul, Bpm = 90, Root = 48, Swing = 0.12,
                Kick  = "x..x....x.x.....", Snare = "....x.......x..x", Hats = "x.xox.x.x.xox.x.",
                Bass  = "0.0.3.4.5...4.3.", Lead = "0.2.3.5.4...2...0.2.3.2.0.......",
                Chords = new[] { 0, 6, 5, 3 }, Keys = KeysSound.Bells, BassDrive = 1.2, BassDecay = 0.55, Clap = true,
            },
            // Round 6: Driftwood Lo-Fi (jazzy lo-fi beats).
            new RadioTrack
            {
                Id = "rainFerryGlass", Title = "Rain on the Ferry Glass", Artist = "Moss Radio", Mood = TrackMood.LoFi, Bpm = 72, Root = 45, Swing = 0.3,
                Kick  = "x.......x.x.....", Snare = "....x.......x...", Hats = "x.x.x.x.x.x.x.x.",
                Bass  = "0--.....3--.2...", Lead = "2...4...3.2.0...5...4...2.......",
                Chords = new[] { 0, 3, 5, 6 }, Keys = KeysSound.ElectricPiano, BassDrive = 1.1, BassDecay = 0.9,
            },
            new RadioTrack
            {
                Id = "libraryStepsLoop", Title = "Library Steps", Artist = "Pallet Cat", Mood = TrackMood.LoFi, Bpm = 80, Root = 47, Swing = 0.26,
                Kick  = "x......x.x......", Snare = "....x.......x...", Hats = "x.xox.x.x.x.x.xo",
                Bass  = "0-..2-..3-..5-..", Lead = "4.3.2...0.......4.5.4.2.........",
                Chords = new[] { 0, 2, 5, 4 }, Keys = KeysSound.Pluck, BassDrive = 1.0, BassDecay = 0.6,
            },
            new RadioTrack
            {
                Id = "cornerStore2am", Title = "Corner Store, 2 AM", Artist = "Kettle & Fern", Mood = TrackMood.LoFi, Bpm = 68, Root = 41, Swing = 0.22,
                Kick  = "x.....x...x.....", Snare = "....x.......x...", Hats = "x.x.x.x.xrx.x.x.",
                Bass  = "0---..0.5---3...", Lead = "7.....5.4.......3.....2.0.......",
                Chords = new[] { 0, 5, 6, 3 }, Keys = KeysSound.Bells, BassDrive = 1.2, BassDecay = 1.1,
            },
        };
    }

    /// <summary>A station: a name and the tracks it plays (indices into `AuroraFM.Tracks`).</summary>
    public sealed class RadioStation
    {
        public string Name, Tagline;
        public int[] Tracks;
    }

    /// <summary>Port of Swift `RadioQueue`: every song once in a shuffled order, then a fresh shuffle. A new loop
    /// never repeats the old order and never opens with the song that just played.</summary>
    public sealed class RadioQueue
    {
        public List<int> Order { get; private set; }
        public int Position { get; private set; }
        public int Loop { get; private set; }
        ulong seed;

        public RadioQueue(int count, ulong seed)
        {
            this.seed = seed;
            Order = Shuffled(count, seed, null);
        }

        public int Count => Order.Count;
        public int? Current => Position >= 0 && Position < Order.Count ? Order[Position] : (int?)null;

        public int? Next()
        {
            if (Order.Count == 0) return null;
            if (Position + 1 < Order.Count) Position += 1;
            else
            {
                Loop += 1;
                seed = unchecked(seed * 6364136223846793005UL + 1442695040888963407UL);
                Order = Shuffled(Order.Count, seed, Order);
                Position = 0;
            }
            return Current;
        }

        public int? Previous()
        {
            if (Position > 0) Position -= 1;
            return Current;
        }

        /// <summary>The player picked a song: it plays now, and the loop carries on with the songs not yet heard.</summary>
        public int? Play(int track)
        {
            int at = Order.IndexOf(track);
            if (at < 0) return Current;
            if (at > Position)
            {
                Order.RemoveAt(at);
                Order.Insert(Position + 1, track);
                Position += 1;
            }
            else Position = at;
            return Current;
        }

        static bool Same(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static List<int> Shuffled(int count, ulong seed, List<int> previous)
        {
            var identity = new List<int>();
            for (int i = 0; i < count; i++) identity.Add(i);
            if (count <= 1) return identity;
            var rng = new SplitMix64(seed);
            var best = identity;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                var order = new List<int>(identity);
                for (int i = count - 1; i > 0; i--)
                {
                    int j = (int)(rng.Next() % (ulong)(i + 1));
                    (order[i], order[j]) = (order[j], order[i]);
                }
                best = order;
                if (previous == null) break;
                if (!Same(order, previous) && order[0] != previous[previous.Count - 1]) break;
            }
            if (previous != null && best[0] == previous[previous.Count - 1])
                (best[0], best[count - 1]) = (best[count - 1], best[0]);
            return best;
        }
    }
}
