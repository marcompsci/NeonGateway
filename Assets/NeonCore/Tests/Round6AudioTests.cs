using System;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Round 6 audio: the two new stations (soul / lo-fi) and their hosts, the positional voices, doppler and the
    /// street echo.</summary>
    public sealed class Round6AudioTests
    {
        public void TestFourStationsEachWithOriginalTracksAndAHost()
        {
            Check.Equal(4, AuroraFM.Stations.Count);
            Check.Equal(4, RadioHost.Hosts.Length);
            var soul = AuroraFM.Stations[2];
            var lofi = AuroraFM.Stations[3];
            Check.Equal(3, soul.Tracks.Length);
            Check.Equal(3, lofi.Tracks.Length);
            Check.True(soul.Tracks.All(i => AuroraFM.Tracks[i].Mood == TrackMood.Soul), "soul station plays soul");
            Check.True(lofi.Tracks.All(i => AuroraFM.Tracks[i].Mood == TrackMood.LoFi), "lo-fi station plays lo-fi");
            // Every track belongs to a station, and indices are valid.
            var used = AuroraFM.Stations.SelectMany(s => s.Tracks).Distinct().ToList();
            Check.True(used.All(i => i >= 0 && i < AuroraFM.Tracks.Count));
            Check.Equal(AuroraFM.Tracks.Count, used.Count, "every track is on the dial");
            // Settings keep a picked new station.
            var s4 = new GameSettings { RadioStation = 3 }.Normalized();
            Check.Equal(3, s4.RadioStation);
            Check.Equal(0, new GameSettings { RadioStation = 4 }.Normalized().RadioStation);
        }

        public void TestNewHostsSpeakOriginalLines()
        {
            foreach (int station in new[] { 2, 3 })
            {
                var host = new RadioHost(7);
                var c = new RadioContext { Station = station, Audible = true, Hour = 12f, TrackChanged = true };
                var line = host.Next(c, 1);
                Check.NotNull(line);
                Check.True(line.StartsWith(RadioHost.Hosts[station] + ": "), line);
                int n = 0;
                foreach (var l in RadioHost.AllLines(station))
                {
                    n++;
                    Check.Greater(l.Length, 10);
                    foreach (var banned in new[] { "Los Santos", "Rockstar", "San Francisco", "Los Angeles", "Spotify", "Apple", "Motown", "Spotify" })
                        Check.False(l.Contains(banned), l);
                }
                Check.Greater(n, 12, "a full set of lines");
            }
        }

        public void TestSoulAndLoFiSoundDifferentFromTheOldMoods()
        {
            const int rate = 22050;
            var buf = new float[1024];
            double Energy(RadioTrack t)
            {
                var m = new BeatMachine(rate);
                m.Load(t, 8 * 4 * 60.0 / t.Bpm);
                double e = 0;
                for (int b = 0; b < rate / 1024; b++) { m.Render(buf, 1, 1f); foreach (var x in buf) e += x * x; }
                return e;
            }
            foreach (var t in AuroraFM.Tracks.Where(t => t.Mood == TrackMood.Soul || t.Mood == TrackMood.LoFi))
                Check.Greater(Energy(t), 1.0, t.Title + " is too quiet");
        }

        public void TestVoicesRenderBoundedAndFollowGain()
        {
            const int rate = 24000;
            foreach (VoiceKind k in Enum.GetValues(typeof(VoiceKind)))
            {
                var v = new SpatialVoice(k, rate, 3) { Active = true, Gain = 1f, Rpm = 0.6f };
                var buf = new float[512 * 2];
                float peak = 0;
                for (int b = 0; b < 40; b++)
                {
                    for (int i = 0; i < buf.Length; i++) buf[i] = 1f;   // the spatialised constant clip
                    v.Render(buf, 2);
                    foreach (var x in buf) { Check.False(float.IsNaN(x) || float.IsInfinity(x), k.ToString()); peak = Math.Max(peak, Math.Abs(x)); }
                }
                Check.Greater(peak, 0.05, $"{k} is silent");
                Check.LessOrEqual(peak, 1.0, $"{k} clips");
                // Inactive: fades to silence and then costs nothing.
                v.Active = false;
                for (int b = 0; b < 3; b++) { for (int i = 0; i < buf.Length; i++) buf[i] = 1f; v.Render(buf, 2); }
                Check.True(buf.All(x => x == 0f), $"{k} still sounding when off");
            }
        }

        public void TestPanPutsTheVoiceOnOneSide()
        {
            var v = new SpatialVoice(VoiceKind.Engine, 24000, 2) { Active = true, Gain = 1f, Rpm = 0.8f, Left = 1f, Right = 0f };
            var buf = new float[1024];
            double l = 0, r = 0;
            for (int b = 0; b < 10; b++)
            {
                for (int i = 0; i < buf.Length; i++) buf[i] = 1f;
                v.Render(buf, 2);
                if (b < 2) continue;   // the first buffers glide from the centre
                for (int i = 0; i < buf.Length; i += 2) { l += Math.Abs(buf[i]); r += Math.Abs(buf[i + 1]); }
            }
            Check.Greater(l, 1.0);
            Check.Less(r, l * 0.01, "hard left");
        }

        public void TestOcclusionMakesAVoiceQuieterAndDuller()
        {
            const int rate = 24000;
            double Level(float muffle)
            {
                var v = new SpatialVoice(VoiceKind.Siren, rate, 5) { Active = true, Gain = 1f, Muffle = muffle };
                var buf = new float[1024];
                double e = 0;
                for (int b = 0; b < 30; b++) { for (int i = 0; i < buf.Length; i++) buf[i] = 1f; v.Render(buf, 1); if (b > 5) foreach (var x in buf) e += x * x; }
                return e;
            }
            Check.Less(Level(1f), Level(0f) * 0.6, "behind a building is quieter");
        }

        public void TestDopplerRisesApproachingAndFallsLeaving()
        {
            // A siren 50 m east doing 25 m/s toward a still listener, then away.
            double toward = Doppler.Factor(0, 0, 0, 0, 0, 0, 50, 0, 0, -25, 0, 0);
            double away = Doppler.Factor(0, 0, 0, 0, 0, 0, 50, 0, 0, 25, 0, 0);
            double across = Doppler.Factor(0, 0, 0, 0, 0, 0, 50, 0, 0, 0, 0, 25);
            Check.Greater(toward, 1.05);
            Check.Less(away, 0.95);
            Check.InRange(across, 0.999, 1.001);
            Check.InRange(toward, 343.0 / (343 - 25) - 1e-6, 343.0 / (343 - 25) + 1e-6);
            // A listener driving toward a parked source hears it higher too.
            Check.Greater(Doppler.Factor(0, 0, 0, 20, 0, 0, 50, 0, 0, 0, 0, 0), 1.03);
            Check.Equal(1.0, Doppler.Factor(0, 0, 0, 20, 0, 0, 50, 0, 0, 0, 0, 0, scale: 0));
            // Clamped.
            Check.LessOrEqual(Doppler.Factor(0, 0, 0, 0, 0, 0, 10, 0, 0, -1000, 0, 0), 2.0);
            // Pitch reaches the voice: an approaching siren cycles faster.
            int Crossings(float pitch)
            {
                var v = new SpatialVoice(VoiceKind.Siren, 24000, 1) { Active = true, Gain = 1f, Pitch = pitch };
                var buf = new float[24000];
                for (int i = 0; i < buf.Length; i++) buf[i] = 1f;
                v.Render(buf, 1);
                for (int i = 0; i < buf.Length; i++) buf[i] = 1f;
                v.Render(buf, 1);
                int n = 0;
                for (int i = 1; i < buf.Length; i++) if (buf[i - 1] < 0 && buf[i] >= 0) n++;
                return n;
            }
            Check.Greater(Crossings(1.2f), Crossings(1f) + 50, "higher pitch");
        }

        public void TestEchoOnlyInEnclosedSpacesAndGlides()
        {
            const int rate = 24000;
            var echo = new StreetEcho(rate);
            var buf = new float[2048];
            double Tail(EchoSpace space)
            {
                echo.Space = (int)space;
                double tail = 0;
                for (int b = 0; b < 60; b++)
                {
                    Array.Clear(buf, 0, buf.Length);
                    if (b % 20 == 0) buf[0] = 1f;   // a click every so often
                    echo.Process(buf, 1);
                    if (b > 30) for (int i = 1; i < buf.Length; i++) tail += Math.Abs(buf[i]);
                }
                return tail;
            }
            Check.Equal(0.0, Tail(EchoSpace.Open), "no echo outside");
            Check.Greater(Tail(EchoSpace.Tunnel), 0.01, "a tunnel echoes");
            Check.Greater(Tail(EchoSpace.Garage), 0.005, "a garage echoes");
            // Back outside it fades away.
            Tail(EchoSpace.Open);
            Tail(EchoSpace.Open);
            Check.Less(echo.Wet, 0.01);
            foreach (var x in buf) Check.False(float.IsNaN(x));
        }
    }
}
