using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Dog shapes, "breeds in spirit": original body plans, not real breeds.</summary>
    public enum DogBreed { DockRunner, PierPup, BoardwalkFluff, HillHound }

    public enum DogCoat { Sandy, Cocoa, Midnight, Cream, Ginger, Pepper }

    /// <summary>A body plan for the procedural dog (metres; the view builds the mesh and rig from these).</summary>
    public sealed class DogShape
    {
        public readonly DogBreed Breed;
        public readonly string Name, Blurb;
        /// <summary>Shoulder height, body length (chest to hips), chest depth, neck length, head size, snout length.</summary>
        public readonly float Shoulder, Body, Chest, Neck, Head, Snout;
        /// <summary>0 pricked ears ... 1 long floppy ears; ear length.</summary>
        public readonly float Floppy, Ear;
        /// <summary>0 straight tail ... 1 curled over the back; tail length.</summary>
        public readonly float Curl, Tail;
        /// <summary>Coat volume (a fluffy dog is rounder).</summary>
        public readonly float Fluff;
        public DogShape(DogBreed b, string name, string blurb, float shoulder, float body, float chest, float neck, float head, float snout,
                        float floppy, float ear, float curl, float tail, float fluff)
        {
            Breed = b; Name = name; Blurb = blurb; Shoulder = shoulder; Body = body; Chest = chest; Neck = neck; Head = head; Snout = snout;
            Floppy = floppy; Ear = ear; Curl = curl; Tail = tail; Fluff = fluff;
        }
    }

    public readonly struct CoatColours
    {
        public readonly string Name;
        public readonly Rgb Main, Accent;
        public CoatColours(string name, Rgb main, Rgb accent) { Name = name; Main = main; Accent = accent; }
    }

    /// <summary>
    /// Round 7 phase 26: the dog. Adopted at the Tidewag Rescue House (an original shelter on Harbor Avenue) for a small
    /// fee in credits; it follows on foot, rides in the car, can be petted and waits at home. Everything here is pure:
    /// the shapes and colours, the adoption, and the follow brain the view poses from.
    /// </summary>
    public static class Pets
    {
        public const string ShelterName = "Tidewag Rescue House";
        public const int AdoptionFee = 120;
        public const int MaxNameLength = 12;
        /// <summary>Bond points: a pat, a car ride, a walk.</summary>
        public const int PatBond = 2, RideBond = 3, MaxBond = 500;
        /// <summary>Pats that count for bond in one calendar day.</summary>
        public const int PatsPerDay = 15;

        public static readonly IReadOnlyList<DogShape> Shapes = new[]
        {
            new DogShape(DogBreed.DockRunner, "Dock runner", "Lean and quick, pricked ears, loves a long walk.", 0.56f, 0.62f, 0.26f, 0.2f, 0.17f, 0.13f, 0.1f, 0.11f, 0.1f, 0.38f, 0.0f),
            new DogShape(DogBreed.PierPup, "Pier pup", "Stocky and steady, soft folded ears, naps anywhere.", 0.42f, 0.5f, 0.27f, 0.13f, 0.18f, 0.09f, 0.65f, 0.09f, 0.0f, 0.26f, 0.15f),
            new DogShape(DogBreed.BoardwalkFluff, "Boardwalk fluff", "Small and fluffy, curled tail, everyone's friend.", 0.34f, 0.4f, 0.2f, 0.1f, 0.16f, 0.07f, 0.0f, 0.08f, 1.0f, 0.24f, 0.55f),
            new DogShape(DogBreed.HillHound, "Hill hound", "Long legs, long ears, a nose for every smell.", 0.6f, 0.66f, 0.27f, 0.22f, 0.17f, 0.16f, 1.0f, 0.17f, 0.2f, 0.45f, 0.05f),
        };

        public static readonly IReadOnlyList<CoatColours> Coats = new[]
        {
            new CoatColours("Sandy", new Rgb(0.78f, 0.6f, 0.38f), new Rgb(0.95f, 0.88f, 0.74f)),
            new CoatColours("Cocoa", new Rgb(0.33f, 0.2f, 0.12f), new Rgb(0.62f, 0.45f, 0.3f)),
            new CoatColours("Midnight", new Rgb(0.08f, 0.075f, 0.08f), new Rgb(0.55f, 0.42f, 0.3f)),
            new CoatColours("Cream", new Rgb(0.93f, 0.88f, 0.78f), new Rgb(0.99f, 0.97f, 0.93f)),
            new CoatColours("Ginger", new Rgb(0.72f, 0.36f, 0.14f), new Rgb(0.96f, 0.9f, 0.8f)),
            new CoatColours("Pepper", new Rgb(0.42f, 0.42f, 0.43f), new Rgb(0.8f, 0.8f, 0.8f)),
        };

        public static DogShape Shape(DogBreed b) => Shapes[Math.Max(0, Math.Min(Shapes.Count - 1, (int)b))];
        public static CoatColours Coat(DogCoat c) => Coats[Math.Max(0, Math.Min(Coats.Count - 1, (int)c))];

        /// <summary>The dogs waiting at the shelter: a shape, a coat and the name the staff gave them (yours to change).</summary>
        public static readonly IReadOnlyList<(DogBreed breed, DogCoat coat, string name)> Residents = new[]
        {
            (DogBreed.DockRunner, DogCoat.Sandy, "Biscuit"),
            (DogBreed.PierPup, DogCoat.Midnight, "Pepper"),
            (DogBreed.BoardwalkFluff, DogCoat.Cream, "Mochi"),
            (DogBreed.HillHound, DogCoat.Ginger, "Rusty"),
        };

        public enum Refusal { NoProfile, AlreadyHaveDog, NotEnoughCredits, BadName }

        public static string Message(this Refusal r)
        {
            switch (r)
            {
                case Refusal.AlreadyHaveDog: return "You already have a dog: one is plenty of love to go round.";
                case Refusal.NotEnoughCredits: return $"The adoption fee is ¢{AdoptionFee} (it goes to the shelter).";
                case Refusal.BadName: return "Give them a name: 1-12 letters (spaces, hyphens and apostrophes are fine).";
                default: return "Make your player first.";
            }
        }

        /// <summary>A tidy dog name or null: 1-12 letters, digits, spaces, hyphens or apostrophes; spaces squeezed.</summary>
        public static string CleanName(string raw)
        {
            if (raw == null) return null;
            var parts = raw.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var s = string.Join(" ", parts);
            if (s.Length < 1 || s.Length > MaxNameLength) return null;
            bool letter = false;
            foreach (var ch in s)
            {
                if (char.IsLetter(ch)) { letter = true; continue; }
                if (char.IsDigit(ch) || ch == ' ' || ch == '-' || ch == '\'') continue;
                return null;
            }
            return letter ? s : null;
        }

        public static Refusal? Adopt(SocialState s, PlayerProgress p, DogBreed breed, DogCoat coat, string name, double now)
        {
            if (p?.Profile == null) return Refusal.NoProfile;
            if (s.HasDog) return Refusal.AlreadyHaveDog;
            var clean = CleanName(name);
            if (clean == null) return Refusal.BadName;
            if (p.Credits < AdoptionFee) return Refusal.NotEnoughCredits;
            p.Credits -= AdoptionFee;
            p.Books.Record(-AdoptionFee, LedgerCategory.Lifestyle, $"{ShelterName}: adoption fee for {clean}", now);
            s.HasDog = true;
            s.DogName = clean;
            s.Breed = breed;
            s.Coat = coat;
            s.DogAtHome = false;
            s.AdoptedAt = now;
            s.DogBond = 10;
            return null;
        }

        /// <summary>A pat: bond grows (up to `PatsPerDay` a day count). Returns true when it counted for bond.</summary>
        public static bool Pat(SocialState s, int day)
        {
            if (!s.HasDog) return false;
            s.DogPats++;
            if (s.PatDay != day) { s.PatDay = day; s.PatsToday = 0; }
            if (s.PatsToday >= PatsPerDay) return false;
            s.PatsToday++;
            s.DogBond = Math.Min(MaxBond, s.DogBond + PatBond);
            return true;
        }

        public static void Ride(SocialState s)
        {
            if (!s.HasDog) return;
            s.DogRides++;
            s.DogBond = Math.Min(MaxBond, s.DogBond + RideBond);
        }

        static readonly string[] BondTitles = { "Getting to know you", "Buddy", "Best buddy", "Inseparable" };
        public static string BondTitle(int bond) => BondTitles[bond >= 250 ? 3 : bond >= 100 ? 2 : bond >= 40 ? 1 : 0];
    }

    // MARK: Following

    /// <summary>
    /// The owner's recent footsteps (a fixed ring of points a set spacing apart, no allocation): followers walk the
    /// path the player walked, so they never cut through a wall the player went round.
    /// </summary>
    public sealed class Trail
    {
        public const int Size = 48;
        /// <summary>Points between stored footsteps (about 0.5 m).</summary>
        public const double Spacing = 6.5;
        readonly Vec2[] points = new Vec2[Size];
        int head = -1, count;

        public int Count => count;

        public void Reset(Vec2 at)
        {
            head = 0;
            count = 1;
            points[0] = at;
        }

        /// <summary>Adds the owner's position when they've moved a footstep from the last one.</summary>
        public void Add(Vec2 at)
        {
            if (count == 0) { Reset(at); return; }
            if ((at - points[head]).Length < Spacing) return;
            head = (head + 1) % Size;
            points[head] = at;
            if (count < Size) count++;
        }

        public Vec2 Newest => count == 0 ? Vec2.Zero : points[head];

        /// <summary>The point `distance` back along the trail from `owner` (the oldest point if the trail is shorter).</summary>
        public Vec2 Behind(Vec2 owner, double distance)
        {
            if (count == 0) return owner;
            double left = distance;
            var prev = owner;
            for (int k = 0; k < count; k++)
            {
                var p = points[((head - k) % Size + Size) % Size];
                double seg = (p - prev).Length;
                if (seg >= left && seg > 1e-9) return prev + (p - prev) * (left / seg);
                left -= seg;
                prev = p;
            }
            return prev;
        }
    }

    public enum DogMode { Follow, Sit, Sniff, Petted, InCar, AtHome }

    /// <summary>The dog's state on the street (sim points; the view turns it into a gait).</summary>
    public struct DogSim
    {
        public Vec2 Position;
        public double Heading, Speed;
        public DogMode Mode;
        /// <summary>Seconds in the current mode; seconds the owner has stood still.</summary>
        public double Timer, OwnerStill;
        /// <summary>Seconds until the next sniff can start.</summary>
        public double SniffIn;
        public Vec2 SniffAt;
        /// <summary>Distance walked (the gait's phase), points.</summary>
        public double Walked;
    }

    /// <summary>
    /// How the dog moves: it trots along the owner's trail to a spot a little behind them, speeds up (to a run) when it
    /// falls back, sits when the owner stands still, wanders off to sniff something now and then when things are calm,
    /// stops for a pat, and jumps to the owner's side if it's ever left far behind. Allocation-free.
    /// </summary>
    public static class DogBrain
    {
        public const double PPM = 12.8;
        /// <summary>Where it walks: this far back along the trail.</summary>
        public const double Gap = 1.5 * PPM;
        /// <summary>Within this of its spot it's "there".</summary>
        public const double Arrive = 0.35 * PPM;
        public const double TrotSpeed = 2.2 * PPM, RunSpeed = 8.5 * PPM, MaxSpeed = 11.5 * PPM;
        public const double Accel = 9 * PPM, TurnRate = 5.5;
        /// <summary>Left further behind than this (a taxi, a teleport), it's put beside the owner.</summary>
        public const double Leash = 28 * PPM;
        public const double SitAfter = 1.6, PetSeconds = 2.4, SniffSeconds = 2.6;

        static double Unit(ref SplitMix64 rng) => LifeRandom.Unit(ref rng);

        public static void Place(ref DogSim d, Vec2 at, double heading)
        {
            d.Position = at;
            d.Heading = heading;
            d.Speed = 0;
            d.Mode = DogMode.Follow;
            d.Timer = 0;
            d.SniffIn = 6;
        }

        public static void StartPat(ref DogSim d, Vec2 owner)
        {
            if (d.Mode == DogMode.InCar || d.Mode == DogMode.AtHome) return;
            d.Mode = DogMode.Petted;
            d.Timer = 0;
            d.Speed = 0;
            var to = owner - d.Position;
            if (to.Length > 1) d.Heading = Math.Atan2(to.Y, to.X);
        }

        /// <summary>One step on foot. `ownerSpeed` in points per second. The trail must hold the owner's path.</summary>
        public static void Step(ref DogSim d, Trail trail, Vec2 owner, double ownerSpeed, double dt, ref SplitMix64 rng)
        {
            if (dt <= 0) return;
            if (d.Mode == DogMode.InCar || d.Mode == DogMode.AtHome) return;
            d.Timer += dt;
            d.OwnerStill = ownerSpeed < 0.25 * PPM ? d.OwnerStill + dt : 0;
            double toOwner = (owner - d.Position).Length;
            if (toOwner > Leash)
            {
                Place(ref d, trail.Behind(owner, Gap), d.Heading);
                return;
            }
            var spot = trail.Behind(owner, Gap);
            switch (d.Mode)
            {
                case DogMode.Petted:
                    Brake(ref d, dt);
                    if (d.Timer >= PetSeconds) { d.Mode = DogMode.Sit; d.Timer = 0; }
                    return;
                case DogMode.Sit:
                    Brake(ref d, dt);
                    if (toOwner > Gap + 1.2 * PPM || ownerSpeed > 0.6 * PPM) { d.Mode = DogMode.Follow; d.Timer = 0; }
                    else if (d.Timer > 5 && d.SniffIn <= 0 && Unit(ref rng) < dt * 0.25) StartSniff(ref d, ref rng);
                    d.SniffIn -= dt;
                    return;
                case DogMode.Sniff:
                    if ((d.SniffAt - d.Position).Length > Arrive) MoveTo(ref d, d.SniffAt, TrotSpeed * 0.7, dt);
                    else Brake(ref d, dt);
                    // Done sniffing, or the owner is heading off: back to them.
                    if (d.Timer >= SniffSeconds + 1.5 || toOwner > Gap + 3 * PPM || ownerSpeed > 2.5 * PPM) { d.Mode = DogMode.Follow; d.Timer = 0; d.SniffIn = 7 + Unit(ref rng) * 8; }
                    return;
                default:
                {
                    double gap = (spot - d.Position).Length;
                    // Keep pace with the owner, faster when behind.
                    double want = gap <= Arrive ? 0 : Math.Min(MaxSpeed, Math.Max(0.6 * PPM, ownerSpeed * (gap > 3 * PPM ? 1.35 : 1.0) + (gap - Arrive) * 1.5));
                    if (gap <= Arrive) Brake(ref d, dt); else MoveTo(ref d, spot, want, dt);
                    d.SniffIn -= dt;
                    if (d.OwnerStill > SitAfter && gap < Arrive * 3 && d.Speed < 0.5 * PPM)
                    {
                        // Face the owner and sit.
                        var to = owner - d.Position;
                        if (to.Length > 1) d.Heading = TurnTowards(d.Heading, Math.Atan2(to.Y, to.X), TurnRate * dt * 3);
                        d.Mode = DogMode.Sit;
                        d.Timer = 0;
                    }
                    else if (d.SniffIn <= 0 && ownerSpeed < 1.6 * PPM && gap < 2 * PPM && Unit(ref rng) < dt * 0.3) StartSniff(ref d, ref rng);
                    return;
                }
            }
        }

        static void StartSniff(ref DogSim d, ref SplitMix64 rng)
        {
            double a = Unit(ref rng) * Math.PI * 2, r = (0.6 + Unit(ref rng) * 0.9) * PPM;
            d.SniffAt = d.Position + new Vec2(Math.Cos(a) * r, Math.Sin(a) * r);
            d.Mode = DogMode.Sniff;
            d.Timer = 0;
        }

        static void Brake(ref DogSim d, double dt) => d.Speed = Math.Max(0, d.Speed - Accel * 1.5 * dt);

        static void MoveTo(ref DogSim d, Vec2 target, double want, double dt)
        {
            var to = target - d.Position;
            double dist = to.Length;
            if (dist < 1e-6) { Brake(ref d, dt); return; }
            d.Heading = TurnTowards(d.Heading, Math.Atan2(to.Y, to.X), TurnRate * dt * (1 + d.Speed / TrotSpeed * 0.3));
            double ds = want - d.Speed;
            d.Speed += Math.Max(-Accel * 1.5 * dt, Math.Min(Accel * dt, ds));
            // Walk forward along the heading, but never overshoot the target.
            double step = Math.Min(d.Speed * dt, dist);
            var dir = new Vec2(Math.Cos(d.Heading), Math.Sin(d.Heading));
            // Mostly along the heading; a little straight at the target so tight turns don't orbit.
            var move = dir * (step * 0.85) + to * (step * 0.15 / dist);
            d.Position += move;
            d.Walked += move.Length;
            // What it really covered (the gait is driven by this, so the paws never skate).
            d.Speed = Math.Min(d.Speed, move.Length / dt);
        }

        public static double TurnTowards(double from, double to, double maxStep)
        {
            double diff = Math.IEEERemainder(to - from, Math.PI * 2);
            if (Math.Abs(diff) <= maxStep) return to;
            return from + Math.Sign(diff) * maxStep;
        }

        /// <summary>Gets in with the owner (the view seats it).</summary>
        public static void Board(ref DogSim d)
        {
            d.Mode = DogMode.InCar;
            d.Speed = 0;
            d.Timer = 0;
        }

        /// <summary>Out of the car next to the owner.</summary>
        public static void Alight(ref DogSim d, Vec2 at, double heading)
        {
            Place(ref d, at, heading);
            d.Mode = DogMode.Sit;
        }

        public static void StayHome(ref DogSim d, Vec2 home)
        {
            Place(ref d, home, -Math.PI / 2);
            d.Mode = DogMode.AtHome;
        }
    }

    /// <summary>A friend walking with the player (the same trail as the dog, a bit further back and to the side).</summary>
    public struct WalkerSim
    {
        public Vec2 Position;
        public double Heading, Speed, Walked;
        public bool Arrived;
    }

    public static class Walker
    {
        public const double PPM = DogBrain.PPM;
        public const double Gap = 1.9 * PPM, Side = 0.7 * PPM, Arrive = 0.3 * PPM;
        public const double WalkSpeed = 1.45 * PPM, MaxSpeed = 7.5 * PPM, Accel = 6 * PPM;

        /// <summary>Heads for `target` (another point when coming over, or beside the owner on the trail when together).</summary>
        public static void Step(ref WalkerSim w, Vec2 target, double ownerSpeed, double dt)
        {
            if (dt <= 0) return;
            var to = target - w.Position;
            double dist = to.Length;
            w.Arrived = dist <= Arrive;
            double want = w.Arrived ? 0 : Math.Min(MaxSpeed, Math.Max(WalkSpeed, ownerSpeed) + Math.Max(0, dist - Arrive) * 0.9);
            double ds = want - w.Speed;
            w.Speed = Math.Max(0, w.Speed + Math.Max(-Accel * 1.6 * dt, Math.Min(Accel * dt, ds)));
            if (dist > 1e-6)
            {
                if (w.Speed > 0.05 * PPM) w.Heading = DogBrain.TurnTowards(w.Heading, Math.Atan2(to.Y, to.X), 6 * dt);
                double step = Math.Min(w.Speed * dt, dist);
                w.Position += to * (step / dist);
                w.Walked += step;
            }
        }

        /// <summary>Beside the owner: the trail point behind them, shifted to their right.</summary>
        public static Vec2 Beside(Trail trail, Vec2 owner, double ownerHeading)
        {
            var back = trail.Behind(owner, Gap);
            var right = new Vec2(Math.Sin(ownerHeading), -Math.Cos(ownerHeading));
            return back + right * Side;
        }
    }
}
