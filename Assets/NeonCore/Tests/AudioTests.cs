using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Ports of the queue parts of Swift RadioTests, plus checks on the original Aurora FM tracks and the
    /// synthesizers (bounded, not silent, allocation-free shape).</summary>
    public sealed class RadioTests
    {
        public void TestStationHasOriginalTracksWithWellFormedPatterns()
        {
            Check.GreaterOrEqual(AuroraFM.Tracks.Count, 5);
            Check.Equal(AuroraFM.Tracks.Count, AuroraFM.Tracks.Select(t => t.Id).Distinct().Count());
            Check.Equal(AuroraFM.Tracks.Count, AuroraFM.Tracks.Select(t => t.Title).Distinct().Count());
            foreach (var t in AuroraFM.Tracks)
            {
                foreach (var p in new[] { t.Kick, t.Snare, t.Hats, t.Bass }) Check.Equal(16, p.Length, $"{t.Title}: {p}");
                Check.Equal(32, t.Lead.Length, t.Title);
                Check.Equal(4, t.Chords.Length, t.Title);
                Check.True(t.Chords.All(c => c >= 0 && c < 7), t.Title);
                Check.True(t.Bass.All(c => "01234567-.".IndexOf(c) >= 0), t.Title);
                Check.True(t.Hats.All(c => "xor.".IndexOf(c) >= 0), t.Title);
                Check.InRange(t.Bpm, 60, 110, t.Title);
                Check.InRange(t.Duration, 90, 240, $"{t.Title} is {t.Duration:0} s");
                Check.False(string.IsNullOrEmpty(t.Artist));
            }
            Check.True(AuroraFM.Tracks.Any(t => t.Mood == TrackMood.Bay && t.BassDrive >= 3), "some heavy Bay-style bass");
            Check.True(AuroraFM.Tracks.Any(t => t.Mood == TrackMood.Chill));
            Check.True(AuroraFM.Tracks.Any(t => t.Mood == TrackMood.Heavy));
            Check.True(AuroraFM.Tracks.Any(t => t.Mood == TrackMood.Cool));
        }

        public void TestEveryLoopPlaysEverySongOnce()
        {
            var q = new RadioQueue(7, 42);
            for (int loop = 0; loop < 5; loop++)
            {
                var heard = new List<int> { q.Current.Value };
                for (int i = 0; i < 6; i++) heard.Add(q.Next().Value);
                Check.True(new HashSet<int>(heard).SetEquals(Enumerable.Range(0, 7)));
                q.Next();
            }
            Check.Equal(5, q.Loop);
        }

        public void TestEachLoopIsANewOrderAndNeverRepeatsTheLastSong()
        {
            var q = new RadioQueue(7, 9);
            var orders = new List<string>();
            for (int n = 0; n < 20; n++)
            {
                var order = new List<int>(q.Order);
                orders.Add(string.Join(",", order));
                for (int i = 0; i < 6; i++) q.Next();
                var last = q.Current;
                q.Next();
                Check.False(q.Order.SequenceEqual(order), "a fresh shuffle each loop");
                Check.NotEqual(last, q.Current, "no song twice in a row across the reshuffle");
            }
            Check.Greater(orders.Distinct().Count(), 15, "orders vary loop to loop");
        }

        public void TestDifferentSeedsGiveDifferentFirstLoops()
        {
            var a = new RadioQueue(7, 1).Order;
            var b = new RadioQueue(7, 2).Order;
            Check.False(a.SequenceEqual(b));
            Check.False(a.SequenceEqual(Enumerable.Range(0, 7)), "actually shuffled");
        }

        public void TestPickingASongPlaysItNowWithoutRepeatsThisLoop()
        {
            var q = new RadioQueue(7, 5);
            int later = q.Order[4];
            q.Play(later);
            Check.Equal(later, q.Current.Value);
            var heard = q.Order.Take(q.Position + 1).ToList();
            while (q.Position < q.Count - 1) heard.Add(q.Next().Value);
            Check.Equal(7, heard.Count);
            Check.True(new HashSet<int>(heard).SetEquals(Enumerable.Range(0, 7)), "nothing skipped, nothing doubled");
        }

        public void TestPreviousGoesBack()
        {
            var q = new RadioQueue(7, 3);
            var first = q.Current;
            q.Next();
            Check.Equal(first, q.Previous());
            Check.Equal(first, q.Previous(), "stays on the first song");
        }

        public void TestArrangementHasEverySection()
        {
            var sections = Enumerable.Range(0, 56).Select(b => BeatMachine.Section(b, 56)).Distinct().ToList();
            foreach (int s in new[] { 0, 1, 2, 3, 4 }) Check.True(sections.Contains(s), $"section {s}");
            Check.Equal(0, BeatMachine.Section(0, 56));
            Check.Equal(4, BeatMachine.Section(55, 56));
        }
    }

    public sealed class SynthTests
    {
        public void TestEveryTrackRendersAudibleBoundedSound()
        {
            const int rate = 24000;
            var buffer = new float[1024 * 2];
            foreach (var t in AuroraFM.Tracks)
            {
                var m = new BeatMachine(rate);
                // Start in the first verse so the drums and bass are in.
                m.Load(t, 8 * 4 * 60.0 / t.Bpm);
                float peak = 0;
                double energy = 0;
                for (int b = 0; b < 2 * rate / 1024; b++)
                {
                    m.Render(buffer, 2, 1f);
                    for (int i = 0; i < buffer.Length; i++)
                    {
                        Check.False(float.IsNaN(buffer[i]) || float.IsInfinity(buffer[i]), t.Title);
                        energy += buffer[i] * buffer[i];
                    }
                    peak = Math.Max(peak, m.LastPeak);
                }
                Check.LessOrEqual(peak, 1.0, $"{t.Title} clips");
                Check.Greater(peak, 0.2, $"{t.Title} is too quiet");
                Check.Greater(energy / (2.0 * rate * 2), 0.001, $"{t.Title} is near silent");
                for (int i = 0; i < buffer.Length; i += 2) Check.Equal(buffer[i], buffer[i + 1], "both channels carry the mix");
            }
        }

        public void TestTracksEndAndGainScales()
        {
            var t = AuroraFM.Tracks[0];
            var m = new BeatMachine(8000);
            m.Load(t, t.Duration - 0.05);
            var buf = new float[800];
            m.Render(buf, 1, 1f);
            Check.True(m.Ended);
            var silent = new BeatMachine(8000);
            silent.Load(t, 20);
            silent.Render(buf, 1, 0f);
            Check.True(buf.All(x => x == 0), "gain 0 is silence");
        }

        public void TestEngineRevsClimbThroughTheGears()
        {
            double last = -1;
            int lastGear = 0, shifts = 0;
            for (int i = 1; i <= 100; i++)
            {
                double rpm = EngineModel.Rpm(i / 100.0, 1, out int gear);
                Check.InRange(rpm, 0, 1);
                if (gear != lastGear) { shifts++; Check.Less(rpm, last, "the revs drop on a shift"); }
                last = rpm;
                lastGear = gear;
            }
            Check.Equal(4, shifts);
            Check.Greater(EngineModel.Rpm(0, 1, out _), EngineModel.Rpm(0, 0, out _), "blipping at a standstill");
        }

        public void TestStreetSynthMixesEngineSquealAmbienceAndShots()
        {
            var s = new StreetSynth(24000) { EngineOn = true, Rpm = 0.6f, Throttle = 1, Slip = 1, Siren = 1, Harbour = 1 };
            var buf = new float[2048];
            s.Trigger(Cue.Crash, 1);
            s.Trigger(Cue.UiClick);
            float peak = 0;
            for (int i = 0; i < 20; i++)
            {
                s.Render(buf, 2, 1f);
                foreach (var x in buf)
                {
                    Check.False(float.IsNaN(x));
                    peak = Math.Max(peak, Math.Abs(x));
                }
            }
            Check.LessOrEqual(peak, 1.0);
            Check.Greater(peak, 0.05);
            // Every cue renders and finishes.
            foreach (Cue c in Enum.GetValues(typeof(Cue))) s.Trigger(c, 1);
            for (int i = 0; i < 40; i++) s.Render(buf, 2, 1f);
            Check.Equal(0, s.ActiveShots, "one-shots end");
            for (int i = 0; i < 100; i++) s.Trigger(Cue.Footstep);
            s.Render(buf, 2, 1f);
            Check.LessOrEqual(s.ActiveShots, 16, "the voice pool is bounded");
        }
    }
}
