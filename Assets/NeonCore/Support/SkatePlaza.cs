using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 5: the Sundial skate plaza, a timed trick line on the sand at Sundial Beach. Step on the start pad (on foot)
    /// and the board comes out: you have a minute to score from rolling, air off the ramps (hit them fast, leave over the
    /// lip), grinds along the ledge and board tricks (ollie, kickflip, shove-it). Chaining things inside a few seconds
    /// builds the combo multiplier. Pure rules; the scene draws the ramps and the board.
    /// </summary>
    public sealed class SkatePlaza
    {
        public const double SessionSeconds = 60;
        public const double ComboWindow = 3.0;
        public const double MaxMultiplier = 4.0;
        /// <summary>Points per metre rolled at a decent pace.</summary>
        public const double RollPerMetre = 2.0;
        public const double RollSpeed = 2.5 * 12.8;
        /// <summary>A ramp needs this much speed up its face to send you (4 m/s).</summary>
        public const double LaunchSpeed = 4.0 * 12.8;
        public const double GrindSpeed = 3.0 * 12.8;
        public const double GrindPerSecond = 160;

        public readonly struct Feature
        {
            public readonly string Name;
            public readonly Rect Area;
            /// <summary>Riding this way up the face sends you into the air (grinds: along the ledge either way).</summary>
            public readonly Vec2 Up;
            /// <summary>Lip height in metres (how much air it gives).</summary>
            public readonly double Height;
            public readonly bool Grind;

            public Feature(string name, Rect area, Vec2 up, double height, bool grind = false)
            {
                Name = name; Area = area; Up = up; Height = height; Grind = grind;
            }
        }

        static readonly Dictionary<District, Feature[]> features = new Dictionary<District, Feature[]>();

        public static bool Has(District d) => d.Zones.ContainsKey(ZoneID.SkatePlaza);
        public static Rect Area(District d) => d.Zones[ZoneID.SkatePlaza].Rect;

        /// <summary>The start pad: the plaza's west edge, by the boardwalk.</summary>
        public static Rect StartPad(District d)
        {
            var a = Area(d);
            return new Rect(a.MinX + 16, a.Center.Y - 64, 96, 128);
        }

        /// <summary>The plaza's ramps and ledge (points, laid out inside the zone).</summary>
        public static IReadOnlyList<Feature> Features(District d)
        {
            lock (features)
            {
                if (features.TryGetValue(d, out var f)) return f;
                var a = Area(d);
                double x0 = a.MinX, y0 = a.MinY;
                f = new[]
                {
                    new Feature("Kicker", new Rect(x0 + 250, y0 + 420, 70, 90), new Vec2(1, 0), 0.6),
                    new Feature("Funbox", new Rect(x0 + 380, y0 + 180, 120, 80), new Vec2(0, -1), 0.8),
                    new Feature("Quarter pipe", new Rect(x0 + 660, y0 + 300, 60, 200), new Vec2(1, 0), 1.4),
                    new Feature("Hip", new Rect(x0 + 470, y0 + 560, 80, 70), new Vec2(0, 1), 0.7),
                    new Feature("Ledge", new Rect(x0 + 300, y0 + 320, 260, 20), new Vec2(1, 0), 0.4, grind: true),
                };
                features[d] = f;
                return f;
            }
        }

        public bool Active { get; private set; }
        public bool Finished { get; private set; }
        public double TimeLeft { get; private set; }
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public double Multiplier => Math.Min(MaxMultiplier, 1 + 0.5 * Math.Max(0, Combo - 1));
        public int Airs { get; private set; }
        public int Grinds { get; private set; }
        public int Tricks { get; private set; }
        public double Metres { get; private set; }
        /// <summary>Seconds of air left, and the air this jump started with (for the hop).</summary>
        public double Air { get; private set; }
        double airStart, airHeight, comboTimer, rollCarry, grindTime;
        int grindIndex = -1;
        /// <summary>The last thing that scored ("Quarter pipe air +420 x2"), for the HUD; changes only on events.</summary>
        public string LastCall { get; private set; }
        public int Calls { get; private set; }

        public void Start()
        {
            Active = true;
            Finished = false;
            TimeLeft = SessionSeconds;
            Score = Combo = Airs = Grinds = Tricks = 0;
            Metres = Air = airStart = comboTimer = rollCarry = grindTime = 0;
            grindIndex = -1;
            LastCall = "Go!";
            Calls = 0;
        }

        public void Stop() { Active = false; Air = 0; }

        /// <summary>Visual height of the board and rider in the air (metres): a hop over the jump's time.</summary>
        public double AirHeight
        {
            get
            {
                if (Air <= 0 || airStart <= 0) return 0;
                double t = 1 - Air / airStart;
                return 4 * airHeight * t * (1 - t);
            }
        }

        public bool InAir => Air > 0;

        void Call(string what, int points)
        {
            LastCall = Combo > 1 ? $"{what} +{points} x{Multiplier:0.#}" : $"{what} +{points}";
            Calls++;
        }

        void Chain()
        {
            Combo = comboTimer > 0 ? Combo + 1 : 1;
            comboTimer = ComboWindow;
        }

        /// <summary>
        /// One step of the session with the rider's last and current position (points) and any board-trick points
        /// that landed this step. Returns the points scored this step.
        /// </summary>
        public int Step(District d, Vec2 previous, Vec2 position, double dt, int trickPoints = 0)
        {
            if (!Active) return 0;
            TimeLeft -= dt;
            if (TimeLeft <= 0)
            {
                TimeLeft = 0;
                Active = false;
                Finished = true;
                Air = 0;
                LastCall = $"Time! {Score:N0}";
                Calls++;
                return 0;
            }
            int before = Score;
            comboTimer = Math.Max(0, comboTimer - dt);
            if (comboTimer <= 0 && Air <= 0 && grindIndex < 0) Combo = 0;
            var area = Area(d);
            var move = position - previous;
            double speed = dt > 0 ? move.Length / dt : 0;
            bool inside = area.Contains(position);

            // In the air: points for hang time, then the landing chains the combo.
            if (Air > 0)
            {
                Air -= dt;
                if (Air <= 0)
                {
                    Air = 0;
                    int pts = (int)Math.Round((120 + airStart * 420) * Multiplier, MidpointRounding.AwayFromZero);
                    Score += pts;
                    Airs++;
                    Call("Air", pts);
                }
                return Score - before;
            }
            if (!inside) return 0;

            // Rolling.
            if (speed >= RollSpeed)
            {
                double m = move.Length / 12.8;
                Metres += m;
                rollCarry += m * RollPerMetre;
                int whole = (int)rollCarry;
                if (whole > 0) { Score += whole; rollCarry -= whole; }
            }

            var fs = Features(d);
            // Grinding the ledge: along it, fast enough.
            int onGrind = -1;
            for (int i = 0; i < fs.Count; i++)
            {
                var f = fs[i];
                if (!f.Grind || !f.Area.Contains(position)) continue;
                double along = Math.Abs(move.Dot(f.Up)) / Math.Max(1e-6, dt);
                if (along >= GrindSpeed) onGrind = i;
            }
            if (onGrind >= 0)
            {
                if (grindIndex < 0) { grindIndex = onGrind; grindTime = 0; }
                grindTime += dt;
            }
            else if (grindIndex >= 0)
            {
                if (grindTime > 0.25)
                {
                    Chain();
                    int pts = (int)Math.Round(GrindPerSecond * grindTime * Multiplier, MidpointRounding.AwayFromZero);
                    Score += pts;
                    Grinds++;
                    Call($"{fs[grindIndex].Name} grind", pts);
                }
                grindIndex = -1;
            }

            // Off a ramp's lip at speed: air.
            for (int i = 0; i < fs.Count; i++)
            {
                var f = fs[i];
                if (f.Grind || !f.Area.Contains(previous) || f.Area.Contains(position)) continue;
                double up = move.Dot(f.Up) / Math.Max(1e-6, dt);
                bool overLip = f.Up.X > 0 ? position.X > f.Area.MaxX : f.Up.X < 0 ? position.X < f.Area.MinX
                             : f.Up.Y > 0 ? position.Y > f.Area.MaxY : position.Y < f.Area.MinY;
                if (!overLip || up < LaunchSpeed) continue;
                Chain();
                airStart = Math.Min(1.2, Math.Max(0.35, 0.2 + up / 12.8 * 0.05 + f.Height * 0.3));
                airHeight = Math.Min(2.2, 0.3 + f.Height * 0.8 + up / 12.8 * 0.04);
                Air = airStart;
                LastCall = f.Name + "!";
                Calls++;
                break;
            }

            // Board tricks landed here.
            if (trickPoints > 0)
            {
                Chain();
                int pts = (int)Math.Round(trickPoints * Multiplier, MidpointRounding.AwayFromZero);
                Score += pts;
                Tricks++;
                Call("Trick", pts);
            }
            return Score - before;
        }

        /// <summary>Credits a finished line pays.</summary>
        public static int Reward(int score) => Math.Min(500, score / 20);

        /// <summary>Files a finished session. True when it's a new plaza best.</summary>
        public static bool Record(PlayerProgress p, int score, double now = 0)
        {
            p.Log.SkateSessions++;
            int pay = Reward(score);
            if (pay > 0) p.Earn(pay, LedgerCategory.Prizes, "Sundial skate plaza", now);
            if (score <= p.Log.SkateBest) return false;
            p.Log.SkateBest = score;
            return true;
        }
    }
}
