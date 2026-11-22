using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 8 (phase 20): the street race series becomes a league. A season is a city week (Friday to Thursday): every
    /// run of one of the three series races scores league points (best per race counts), `QualifyPoints` gets you into
    /// the Thursday finals: one run from the top of Paloma Canyon Road over the crest, down the hairpins, south on
    /// Tidewater Drive and west along the Harborline Expressway, against all three rivals at once (each a little quicker
    /// than in their own race). Placing pays prize money once a season; winning is a trophy, a title and the Finals Flare
    /// paint, the champion's own colour.
    /// </summary>
    public static class RaceLeague
    {
        public const string FinalsName = "Harborline League Finals";
        public const int WinPoints = 10, ClosePoints = 7, NearPoints = 4, FinishPoints = 2, MaxRacePoints = WinPoints;
        public const int QualifyPoints = 14;
        /// <summary>Places 1-4: prize (once a season, the best placing pays) and finals points.</summary>
        public static readonly int[] PlacePrize = { 2_500, 1_200, 600, 0 };
        public static readonly int[] PlacePoints = { 25, 18, 15, 12 };
        /// <summary>The rivals' finals pace against the reference line (under 1 = quicker than it).</summary>
        public static readonly double[] FinalsPace = { 1.07, 1.03, 0.99 };

        /// <summary>Points for a series run: beat the rival 10, within 5% of them 7, within 15% 4, any finish 2.</summary>
        public static int Score(double time, double rivalTime)
        {
            if (time <= 0 || rivalTime <= 0) return 0;
            if (time <= rivalTime) return WinPoints;
            if (time <= rivalTime * 1.05) return ClosePoints;
            if (time <= rivalTime * 1.15) return NearPoints;
            return FinishPoints;
        }

        /// <summary>A new season wipes the points and the finals placing.</summary>
        public static void Roll(EventsState s, int day)
        {
            int season = EventCalendar.Season(day);
            if (s.Season == season) return;
            s.Season = season;
            Array.Clear(s.Points, 0, s.Points.Length);
            s.FinalsPlace = 0;
        }

        /// <summary>Files a finished series race for the league. Returns the points it scored (the season keeps the best).</summary>
        public static int Record(EventsState s, int day, int race, double time, double rivalTime)
        {
            if (race < 0 || race >= s.Points.Length) return 0;
            Roll(s, day);
            int pts = Score(time, rivalTime);
            if (pts > s.Points[race]) s.Points[race] = pts;
            return pts;
        }

        public static bool Qualified(EventsState s, int day) => s.Season == EventCalendar.Season(day) && s.SeasonPoints >= QualifyPoints;

        public enum Refusal { SeriesLocked, NotFinalsDay, NotQualified }

        public static string Message(this Refusal r)
        {
            switch (r)
            {
                case Refusal.SeriesLocked: return "Rook's race series isn't open to you yet.";
                case Refusal.NotFinalsDay: return "The finals run on Thursdays. Check the Calendar.";
                default: return $"Not qualified: {QualifyPoints} league points from this week's series races get you in.";
            }
        }

        public static Refusal? CanRace(PlayerProgress p, int day)
        {
            if (!RaceSeries.IsUnlocked(p)) return Refusal.SeriesLocked;
            if (!EventCalendar.IsFinalsDay(day)) return Refusal.NotFinalsDay;
            var s = Round8State.Of(p);
            Roll(s, day);
            if (!Qualified(s, day)) return Refusal.NotQualified;
            return null;
        }

        // MARK: The finals route

        static readonly District D = District.PortAurora;
        static Vec2 T(double c, double r) => EventPlaces.T(c, r);
        const double M = CityWeather.PointsPerMetre;

        static List<Vec2> line;
        static CourseGate[] gates;
        static double[] lineS, speeds;
        static readonly Ghost[] ghosts = new Ghost[3];
        static double referenceTime;

        /// <summary>The finals' centre line (sim points, about every 2 m, corners rounded).</summary>
        public static IReadOnlyList<Vec2> Line { get { Build(); return line; } }
        public static IReadOnlyList<CourseGate> Gates { get { Build(); return gates; } }
        /// <summary>A clean flat-out run along the line (seconds).</summary>
        public static double ReferenceTime { get { Build(); return referenceTime; } }
        public static double Length { get { Build(); return lineS[lineS.Length - 1] / M; } }
        public static SpawnPoint Start { get { Build(); var a = line[0]; var b = line[3]; return new SpawnPoint(a, Math.Atan2(b.Y - a.Y, b.X - a.X)); } }

        static readonly object gate = new object();

        static void Build()
        {
            lock (gate)
            {
                if (line != null) return;
                // The canyon road from just past Crest Road to its foot, then Tidewater Drive south and the expressway west.
                var raw = new List<Vec2>();
                for (double s = 4; s < Canyon.Length - 1; s += 2) raw.Add(Canyon.PointAt(s, out _));
                raw.Add(Canyon.PointAt(Canyon.Length, out _));
                AddRun(raw, T(99.0, 26.0), T(99.0, 45.0));
                AddRun(raw, T(99.0, 45.0), T(42.0, 45.0));
                // Round the corners (Chaikin, twice), keeping the ends.
                var pts = raw;
                for (int k = 0; k < 2; k++) pts = Chaikin(pts);
                line = pts;
                lineS = new double[line.Count];
                for (int i = 1; i < line.Count; i++) lineS[i] = lineS[i - 1] + (line[i] - line[i - 1]).Length;
                speeds = SpeedProfile(line, lineS);
                referenceTime = 0;
                for (int i = 1; i < line.Count; i++) referenceTime += (lineS[i] - lineS[i - 1]) / (0.5 * (speeds[i] + speeds[i - 1]));

                double L = lineS[lineS.Length - 1];
                var g = new List<CourseGate>
                {
                    new CourseGate("Start: Crest Road", line[0], 1.3 * D.TileSize),
                    new CourseGate("The crest", At(Canyon.CrestAlong * M + 8 * M), 1.3 * D.TileSize),
                    new CourseGate("Middle hairpin", At(290 * M), 1.3 * D.TileSize),
                    new CourseGate("Foot of the canyon", At((Canyon.Length - 20) * M), 1.3 * D.TileSize),
                    new CourseGate("Tidewater Drive", T(99.0, 36.0), 1.3 * D.TileSize),
                    new CourseGate("Harborline on-ramp", T(94.0, 45.0), 1.4 * D.TileSize),
                    new CourseGate("Harborline west", T(68.0, 45.0), 1.4 * D.TileSize),
                    new CourseGate("Finish: Aurora Center exit", line[line.Count - 1], 1.4 * D.TileSize),
                };
                gates = g.ToArray();
            }
        }

        static Vec2 At(double s)
        {
            int i = Array.BinarySearch(lineS, s);
            if (i < 0) i = ~i;
            i = Math.Max(1, Math.Min(line.Count - 1, i));
            double t = (s - lineS[i - 1]) / Math.Max(1e-6, lineS[i] - lineS[i - 1]);
            return line[i - 1] + (line[i] - line[i - 1]) * Math.Max(0, Math.Min(1, t));
        }

        static void AddRun(List<Vec2> into, Vec2 a, Vec2 b)
        {
            int n = Math.Max(1, (int)Math.Ceiling((b - a).Length / (2 * M)));
            for (int i = 0; i <= n; i++) into.Add(a + (b - a) * ((double)i / n));
        }

        static List<Vec2> Chaikin(List<Vec2> p)
        {
            var o = new List<Vec2>(p.Count * 2) { p[0] };
            for (int i = 0; i < p.Count - 1; i++)
            {
                var a = p[i]; var b = p[i + 1];
                if ((b - a).Length < 1e-6) continue;
                o.Add(a * 0.75 + b * 0.25);
                o.Add(a * 0.25 + b * 0.75);
            }
            o.Add(p[p.Count - 1]);
            return o;
        }

        /// <summary>Flat-out pace: capped by the bends (lateral grip), accelerating and braking at sane rates.</summary>
        static double[] SpeedProfile(List<Vec2> pts, double[] s)
        {
            const double vMax = 36 * M, aLat = 7.5 * M, aGo = 4.5 * M, aStop = 8 * M;
            int n = pts.Count;
            var v = new double[n];
            for (int i = 0; i < n; i++)
            {
                if (i == 0 || i == n - 1) { v[i] = vMax; continue; }
                // Radius from the turn between neighbours a few points apart.
                int a = Math.Max(0, i - 3), b = Math.Min(n - 1, i + 3);
                var u = pts[i] - pts[a]; var w = pts[b] - pts[i];
                double lu = u.Length, lw = w.Length;
                if (lu < 1e-6 || lw < 1e-6) { v[i] = vMax; continue; }
                double ang = Math.Abs(Math.IEEERemainder(Math.Atan2(w.Y, w.X) - Math.Atan2(u.Y, u.X), 2 * Math.PI));
                double r = ang < 1e-4 ? double.MaxValue : 0.5 * (lu + lw) / ang;
                v[i] = Math.Min(vMax, Math.Sqrt(aLat * r));
            }
            v[0] = 0;   // a standing start
            for (int i = 1; i < n; i++) v[i] = Math.Min(v[i], Math.Sqrt(v[i - 1] * v[i - 1] + 2 * aGo * (s[i] - s[i - 1])));
            for (int i = n - 2; i >= 0; i--) v[i] = Math.Min(v[i], Math.Sqrt(v[i + 1] * v[i + 1] + 2 * aStop * (s[i + 1] - s[i])));
            v[0] = Math.Max(v[0], 1);
            return v;
        }

        /// <summary>Rival `i`'s finals run as a ghost (the reference line at their pace), cached.</summary>
        public static Ghost RivalGhost(int i)
        {
            Build();
            lock (ghosts)
            {
                if (ghosts[i] != null) return ghosts[i];
                var g = new Ghost { Vehicle = i == 0 ? VehicleID.Kestrel : i == 1 ? VehicleID.Bruiser : VehicleID.Arc };
                double t = 0, next = 0;
                for (int k = 0; k < line.Count; k++)
                {
                    if (k > 0) t += (lineS[k] - lineS[k - 1]) / (0.5 * (speeds[k] + speeds[k - 1])) * FinalsPace[i];
                    if (t + 1e-9 < next && k < line.Count - 1) continue;
                    int a = Math.Max(0, k - 1), b = Math.Min(line.Count - 1, k + 1);
                    double h = Math.Atan2(line[b].Y - line[a].Y, line[b].X - line[a].X);
                    g.Frames.Add(new GhostFrame(t, line[k].X, line[k].Y, h));
                    next = t + Ghost.Interval;
                }
                return ghosts[i] = g;
            }
        }

        public static double RivalTime(int i) => RivalGhost(i).Duration;

        /// <summary>The finals as a timed course (gates in order, no loop; a generous clock).</summary>
        public static TimedCourse Course(double? best = null) => new TimedCourse(FinalsName, Gates, false, Math.Ceiling(ReferenceTime * 2.2 + 20), best);

        // MARK: Results

        public struct Result
        {
            public int Place, Prize, Points;
            public bool NewBest, Champion, FirstTitle, PaintUnlocked, Paid;
        }

        /// <summary>Where a finals time finishes against the three rivals (1-4).</summary>
        public static int PlaceOf(double time)
        {
            int place = 1;
            for (int i = 0; i < FinalsPace.Length; i++) if (RivalTime(i) < time) place++;
            return place;
        }

        /// <summary>Files a finished finals run: the placing, the season's prize (the best placing pays the difference,
        /// once), the title and the Finals Flare paint for a win.</summary>
        public static Result Finish(PlayerProgress p, int day, double time, double now)
        {
            var s = Round8State.Of(p);
            Roll(s, day);
            var r = new Result { Place = PlaceOf(time) };
            r.Points = PlacePoints[r.Place - 1];
            s.FinalsRuns++;
            if (s.FinalsBest <= 0 || time < s.FinalsBest) { s.FinalsBest = time; r.NewBest = true; }
            int before = s.FinalsPlace;
            if (before == 0 || r.Place < before)
            {
                int paidAlready = before == 0 ? 0 : PlacePrize[before - 1];
                int prize = Math.Max(0, PlacePrize[r.Place - 1] - paidAlready);
                s.FinalsPlace = r.Place;
                if (r.Place <= 3 && (before == 0 || before > 3)) s.Podiums++;
                if (r.Place == 1)
                {
                    s.Championships++;
                    r.Champion = true;
                    r.FirstTitle = s.Championships == 1;
                    if (!s.Has(EventPaints.Finals)) { s.Unlock(EventPaints.Finals); r.PaintUnlocked = true; }
                }
                if (prize > 0)
                {
                    p.Earn(prize, LedgerCategory.Prizes, r.Place == 1 ? $"{FinalsName}: champion" : $"{FinalsName}: P{r.Place}", now);
                    r.Prize = prize;
                    r.Paid = true;
                    s.FinalsPaidSeason = s.Season;
                }
            }
            return r;
        }
    }
}
