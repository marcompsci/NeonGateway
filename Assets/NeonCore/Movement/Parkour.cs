using System;

namespace NeonCore
{
    /// <summary>What the body is doing (round 9 movement).</summary>
    public enum MoveState : byte
    {
        Ground, TurnInPlace, PlantTurn, Vault, Mantle, WallRun, Climb, Hang, PullUp, Air, Roll, Stumble, Slide, DodgeRoll, Swim,
    }

    /// <summary>Walk, jog, run, sprint (0 = standing).</summary>
    public enum MoveGear : byte { Still, Walk, Jog, Run, Sprint }

    /// <summary>What the JUMP button would do right now (the touch button's label).</summary>
    public enum MoveHint : byte { Jump, Vault, Climb, Mantle, Slide, Drop, PullUp, Roll, TooHigh, TooHeavy, Swim }

    public enum LandingKind : byte { None, Soft, Roll, Stumble, Water }

    /// <summary>One step's input for the body (the stick in world space, +y north).</summary>
    public struct MoveInput
    {
        public Vec2 Stick;
        public bool Sprint;
        /// <summary>JUMP held, and pressed this step.</summary>
        public bool Jump, JumpPressed;
        /// <summary>Face this point while moving (aim lock), if set.</summary>
        public Vec2? FaceAt;
    }

    /// <summary>A still vehicle the body can vault over (and is pushed out of).</summary>
    public struct MoveCar
    {
        public Vec2 Position;
        public double Radius, Speed;
        public int Index;
    }

    /// <summary>
    /// Round 9 movement (phases 14-16): weighty on-foot locomotion and parkour as a deterministic state machine on top
    /// of the 2D street sim. The body keeps the sim's 2D position (City.Foot) plus a height in metres; it vaults low
    /// walls, fences and parked cars, mantles ledges, runs up walls, climbs buildings (pipes, window ledges, balconies)
    /// to the roof, hangs and shimmies along ledges, jumps roof to roof with a roll on landing, slides under low
    /// overheads, takes fall damage and stumbles on bad landings, and swims if it lands in the water. Locomotion has
    /// gears (walk, jog, run, sprint with stamina), momentum and turning circles (plant-and-turn at speed, turn in
    /// place when still), and a carried load slows it.
    ///
    /// Units: positions and velocities in sim points (12.8 per metre) like the rest of NeonCore; heights, distances in
    /// the tuning constants and speeds in the constants are metres and m/s. No allocation per step.
    /// </summary>
    public sealed class Parkour
    {
        public const double M = 12.8;
        /// <summary>Body radius (m), height (m), step up (m).</summary>
        public const double Radius = 0.7, Tall = 1.75, StepUp = 0.5;
        public const double Gravity = 17.0;
        public const double WalkSpeed = 1.7, JogSpeed = 4.4, RunSpeed = 7.2, SprintSpeed = 10.0;
        /// <summary>Above this drop (m) a landing hurts; a roll takes most of it.</summary>
        public const double SafeDrop = 2.0, HurtDrop = 4.5;
        /// <summary>From the hands on a ledge to the feet while hanging (m).</summary>
        public const double HangReach = 2.05;
        public const double ClimbSpeed = 1.4, ShimmySpeed = 0.85;
        public const double HeavyKg = 20;

        public ClimbMap Map;
        /// <summary>Solid tiles, water and the map edge (null = open ground everywhere).</summary>
        public District District;
        public bool Enabled = true;

        // ---- state
        public MoveState State { get; private set; }
        public double T { get; private set; }
        public double Duration { get; private set; }
        public double Phase => Duration > 0 ? Math.Min(1, T / Duration) : 0;
        /// <summary>Feet height (metres, world y). While hanging and climbing it is where the feet are.</summary>
        public double Height { get; private set; }
        public double Vz { get; private set; }
        public double Peak { get; private set; }
        public MoveGear Gear { get; private set; }
        /// <summary>Ground speed (m/s).</summary>
        public double Speed { get; private set; }
        public bool Winded { get; private set; }
        public double CarryKg { get; private set; }
        public MoveHint Hint { get; private set; }
        public bool Evading => State == MoveState.DodgeRoll && T < 0.35 || State == MoveState.Roll && T < 0.3;

        /// <summary>The wall or ledge in use: the face point, its outward normal, the top (m), and the block.</summary>
        public Vec2 Edge { get; private set; }
        public Vec2 Normal { get; private set; }
        public double Top { get; private set; }
        public int WallBox { get; private set; } = -1;
        public bool OverCar { get; private set; }
        /// <summary>Metres climbed in the current climb (the reach cycle), and the shimmy direction (-1 left, +1 right).</summary>
        public double Climbed { get; private set; }
        public double Shimmy { get; private set; }
        /// <summary>The block stood on (-1 = the ground), its top, and the last landing.</summary>
        public int StandBox { get; private set; } = -1;
        public LandingKind LastLanding { get; private set; }
        public double LastDrop { get; private set; }
        public double LastLandingAt { get; private set; } = -9;
        /// <summary>Health to take off (the city applies it, then zeroes it).</summary>
        public double PendingDamage;
        /// <summary>Combat stance (fists up): the city sets it from recent punches; combat code may set it too.</summary>
        public bool FistsUp;
        /// <summary>A strike to throw from the move (vault-punch, flying knee): 1 = jab, 2 = knee. The city throws it.</summary>
        public int PendingStrike;
        /// <summary>Seconds since this body was made (the move clock).</summary>
        public double Clock { get; private set; }

        // ---- counters (tests, the smoke run, achievements)
        public int Vaults, Mantles, WallRuns, Climbs, Hangs, PullUps, Jumps, Rolls, Stumbles, Slides, DodgeRolls, Swims, TurnsInPlace, PlantTurns, RoofsCrossed, FlyingKnees;
        public double MaxHeight;

        // ---- scripted moves
        Vec2 from, contact, to, dir;
        double h0, h1, approach, exitSpeed;
        bool fenceHop, fromHang, fromWater;
        double jumpPressedAt = -9, pushHold;
        int lastRoof = -1;
        Vec2 vel;   // points/s
        double speedScaleNow = 1;

        readonly MoveCar[] cars = new MoveCar[24];
        int carCount;
        readonly System.Collections.Generic.List<Rect> tiles = new System.Collections.Generic.List<Rect>(16);

        public Parkour(ClimbMap map, District district = null)
        {
            Map = map;
            District = district;
        }

        // MARK: Setup

        /// <summary>Back on the ground at `p` (a teleport, a respawn, out of a car).</summary>
        public void Reset(Vec2 p) => Reset(p, 0);

        /// <summary>Back on the surface at `p` nearest below `feet` metres (a roof, if `feet` is up there).</summary>
        public void Reset(Vec2 p, double feet)
        {
            Height = Map != null ? Map.SurfaceAt(p, feet, 0.3) : 0;
            Vz = 0; Peak = Height; vel = Vec2.Zero; Speed = 0; Gear = MoveGear.Still;
            Enter(MoveState.Ground, 0);
            WallBox = -1; StandBox = -1; lastRoof = -1; PendingDamage = 0; PendingStrike = 0;
        }

        /// <summary>Loot carried (kg): slower, wider turns, more stamina, no climbing above <see cref="HeavyKg"/>.</summary>
        public void SetCarryLoad(double kg) => CarryKg = Math.Max(0, Math.Min(80, kg));

        public double CarryFactor => 1 - Math.Min(0.4, CarryKg / 75);

        public void ClearCars() => carCount = 0;

        public void AddCar(Vec2 p, double radius, double speed, int index)
        {
            if (carCount >= cars.Length) return;
            cars[carCount++] = new MoveCar { Position = p, Radius = radius, Speed = speed, Index = index };
        }

        void Enter(MoveState s, double duration)
        {
            State = s; T = 0; Duration = duration;
        }

        static double Wrap(double a) => Math.IEEERemainder(a, 2 * Math.PI);
        static double Smooth(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
        static Vec2 Lerp(Vec2 a, Vec2 b, double t) => a + (b - a) * t;

        public static double GearSpeed(MoveGear g) =>
            g == MoveGear.Walk ? WalkSpeed : g == MoveGear.Jog ? JogSpeed : g == MoveGear.Run ? RunSpeed : g == MoveGear.Sprint ? SprintSpeed : 0;

        double GroundAt(Vec2 p) => Map != null ? Map.SurfaceAt(p, -50, 0) : 0;

        /// <summary>Inside the world: the district, or open ground of the state around it (round 9 map). Off the
        /// district a "building" tile is the void (no state map) or a state building - neither is climbable unless a
        /// streamed chunk registered a block there.</summary>
        bool OnMap(Vec2 p)
        {
            if (District == null) return true;
            var c = District.Coord(p);
            if (c.Col >= 0 && c.Col < District.Cols && c.Row >= 0 && c.Row < District.Rows) return true;
            return District.Tile(c) != TileKind.Building || Map != null && Map.RoofAt(p) > GroundAt(p) + 0.3;
        }

        TileKind TileAt(Vec2 p) => District == null ? TileKind.Plaza : District.Tile(p);

        /// <summary>Off the street's rules: up on something, or down inside a block of building tiles.</summary>
        bool Free(Vec2 p) => Height > GroundAt(p) + 0.6 || District != null && TileAt(p).IsSolid() && TileAt(p) != TileKind.Water;

        /// <summary>Metres above the ground under the body (0 on the street; a roof's height up top).</summary>
        public double Above { get; private set; }
        /// <summary>Up on something (a roof, a wall, a ledge) rather than on the street.</summary>
        public bool Elevated => Above > 0.6 && State != MoveState.Swim;

        // MARK: Step

        /// <summary>Advances the body by `dt`. `body` is the 2D state (position, heading, velocity in points/s).</summary>
        public void Step(ref VehicleState body, in MoveInput input, double dt, ref double stamina, double speedScale = 1)
        {
            Clock += dt;
            T += dt;
            speedScaleNow = speedScale;
            if (input.JumpPressed) jumpPressedAt = Clock;
            vel = body.Velocity;
            var s = body;
            switch (State)
            {
                case MoveState.Ground:
                case MoveState.TurnInPlace:
                case MoveState.PlantTurn:
                    Locomote(ref s, input, dt, ref stamina, speedScale);
                    break;
                case MoveState.Vault: StepVault(ref s, input, dt); break;
                case MoveState.Mantle:
                case MoveState.PullUp: StepMantle(ref s, input, dt); break;
                case MoveState.WallRun: StepWallRun(ref s, input, dt, ref stamina); break;
                case MoveState.Climb: StepClimb(ref s, input, dt, ref stamina); break;
                case MoveState.Hang: StepHang(ref s, input, dt); break;
                case MoveState.Air: StepAir(ref s, input, dt); break;
                case MoveState.Roll:
                case MoveState.Stumble:
                case MoveState.Slide:
                case MoveState.DodgeRoll: StepRecover(ref s, input, dt, ref stamina, speedScale); break;
                case MoveState.Swim: StepSwim(ref s, input, dt, ref stamina); break;
            }
            MaxHeight = Math.Max(MaxHeight, Height);
            Above = State == MoveState.Swim ? 0 : Height - GroundAt(s.Position);
            if (State == MoveState.Ground && StandBox != lastRoof)
            {
                if (StandBox >= 0 && Map[StandBox].Top >= 3) RoofsCrossed++;
                lastRoof = StandBox;
            }
            Speed = s.Velocity.Length / M;
            body = s;
            vel = s.Velocity;
            UpdateHint(s, input);
        }

        // MARK: Locomotion (phase 16)

        void Locomote(ref VehicleState s, in MoveInput input, double dt, ref double stamina, double speedScale)
        {
            double push = Math.Min(1, input.Stick.Length);
            double wanted = push > 0.01 ? Math.Atan2(input.Stick.Y, input.Stick.X) : s.Heading;
            double error = Wrap(wanted - s.Heading);
            double speed = s.Velocity.Length / M;
            double carry = CarryFactor;

            // Gears with a little hysteresis around the push thresholds.
            MoveGear g;
            if (push < 0.14) g = MoveGear.Still;
            else if (push < (Gear >= MoveGear.Jog ? 0.4 : 0.48)) g = MoveGear.Walk;
            else if (push < (Gear >= MoveGear.Run ? 0.74 : 0.82)) g = MoveGear.Jog;
            else g = MoveGear.Run;
            if (stamina <= 0.001) Winded = true;
            else if (stamina > 0.3) Winded = false;
            if (input.Sprint && push > 0.5 && !Winded && stamina > 0) g = MoveGear.Sprint;
            Gear = g;
            bool stance = FistsUp || input.FaceAt.HasValue;
            double top = GearSpeed(g) * speedScale * carry * (stance && g >= MoveGear.Run ? 0.82 : 1);

            if (g == MoveGear.Sprint) stamina = Math.Max(0, stamina - dt / 3.2 * (1 + CarryKg / 30));
            else stamina = Math.Min(1, stamina + dt / (g <= MoveGear.Walk ? 3.4 : 4.5));

            if (input.JumpPressed && TryAction(ref s, input, speed, push, wanted, ref stamina)) return;

            if (State == MoveState.PlantTurn)
            {
                // Feet planted: brake hard and swing round, then drive out the other way.
                double k = Math.Min(1, T / Duration);
                double rate = Math.Abs(error) / Math.Max(dt, Duration - T + dt);
                s.Heading = Wrap(s.Heading + Math.Sign(error) * Math.Min(Math.Abs(error), rate * dt * 1.6));
                speed = Math.Max(0, speed - 24 * dt);
                s.Velocity = s.Velocity.Length > 1e-6 ? s.Velocity * (speed * M / s.Velocity.Length) : Vec2.Zero;
                if (k >= 1) Enter(MoveState.Ground, 0);
            }
            else if (stance && push >= 0.14)
            {
                // Fists up: light on the feet - strafe the way the stick points, face the target (or the stick).
                double face = input.FaceAt is Vec2 f && (f - s.Position).Length > 1 ? Math.Atan2((f - s.Position).Y, (f - s.Position).X) : wanted;
                double fe = Wrap(face - s.Heading), turn = 14 * dt;
                s.Heading = Wrap(Math.Abs(fe) <= turn ? face : s.Heading + Math.Sign(fe) * turn);
                var target = Vec2.Unit(wanted) * (top * M * Math.Max(0.35, Math.Min(1, (push - 0.14) / 0.66)));
                var delta = target - s.Velocity;
                double change = 26 * M * dt, gap = delta.Length;
                s.Velocity = gap <= change ? target : s.Velocity + delta * (change / gap);
                if (State != MoveState.Ground) Enter(MoveState.Ground, 0);
            }
            else if (push < 0.14)
            {
                // Letting go: a stop takes a step or two (13 m/s² of braking).
                speed = Math.Max(0, speed - 13 * dt);
                s.Velocity = s.Velocity.Length > 1e-6 ? s.Velocity * (speed * M / s.Velocity.Length) : Vec2.Zero;
                if (input.FaceAt is Vec2 f2) s.Heading = TurnToward(s.Heading, Math.Atan2((f2 - s.Position).Y, (f2 - s.Position).X), 12 * dt);
                if (State != MoveState.Ground) Enter(MoveState.Ground, 0);
            }
            else if (State == MoveState.TurnInPlace || speed < 0.6 && Math.Abs(error) > 0.8)
            {
                // Standing: turn on the spot (the feet step round) before setting off.
                if (State != MoveState.TurnInPlace) { Enter(MoveState.TurnInPlace, 0); TurnsInPlace++; }
                s.Heading = TurnToward(s.Heading, wanted, 7.5 * dt * carry);
                speed = Math.Max(0, speed - 10 * dt);
                s.Velocity = Vec2.Unit(s.Heading) * (speed * M);
                if (Math.Abs(Wrap(wanted - s.Heading)) < 0.3) Enter(MoveState.Ground, 0);
            }
            else if (speed > 5.5 && Math.Abs(error) > 2.0)
            {
                Enter(MoveState.PlantTurn, 0.34);
                PlantTurns++;
            }
            else
            {
                // Momentum: the body turns at a rate that falls with speed (a sprint carves a wide circle) and its
                // velocity follows the body, so it leans into the turn instead of side-stepping.
                double w = (11 - 8.4 * Math.Max(0, Math.Min(1, (speed - 1.5) / 8.5))) * (0.6 + 0.4 * carry);
                s.Heading = TurnToward(s.Heading, wanted, w * dt);
                double lean = Math.Abs(Wrap(wanted - s.Heading));
                double want = top * Math.Max(0.5, Math.Cos(Math.Min(lean, 1.2)));
                double up = (speed < 1.5 ? 6.5 : 9.0) * (0.55 + 0.45 * carry), down = 13;
                speed = want > speed ? Math.Min(want, speed + up * dt) : Math.Max(want, speed - down * dt);
                s.Velocity = Vec2.Unit(s.Heading) * (speed * M);
            }

            s.Position += s.Velocity * dt;
            Collide(ref s, Height, Tall, StepUp);
            FollowSurface(ref s, dt);
        }

        static double TurnToward(double heading, double wanted, double step)
        {
            double e = Wrap(wanted - heading);
            return Wrap(Math.Abs(e) <= step ? wanted : heading + Math.Sign(e) * step);
        }

        /// <summary>Feet onto the surface underfoot: step up kerbs and stairs, down small drops, fall off ledges.</summary>
        void FollowSurface(ref VehicleState s, double dt)
        {
            if (Map == null) { Height = 0; return; }
            double surf = Map.SurfaceAt(s.Position, Height, StepUp, Radius * M * 0.4, out int box);
            StandBox = box;
            if (surf < Height - 0.6)
            {
                // Off the edge.
                Enter(MoveState.Air, 0);
                Vz = 0;
                Peak = Height;
                return;
            }
            Height = surf > Height ? Math.Min(surf, Height + 6 * dt) : Math.Max(surf, Height - 5 * dt);
            if (District != null && !fromWater && Height <= GroundAt(s.Position) + 0.05 && TileAt(s.Position) == TileKind.Water && OnMap(s.Position))
                StartSwim(ref s);
        }

        // MARK: Collision

        /// <summary>Walls at this height: climb blocks always, plus the street's tiles when on the street (and the hard
        /// ground - rock, forest, landmarks, the map edge - always), and still vehicles at ground height.</summary>
        void Collide(ref VehicleState s, double feet, double tall, double stepUp, double slim = 1)
        {
            double r = Radius * M;
            if (District != null)
            {
                bool free = Free(s.Position);
                tiles.Clear();
                var near = District.SolidsNear(s.Position, r);
                for (int i = 0; i < near.Count; i++)
                {
                    var c = near[i].Center;
                    var k = District.Tile(c);
                    bool edge = !OnMap(c);
                    if (State == MoveState.Swim) continue;
                    // Water only stops feet on the quay: a jump or a vault can go into it.
                    bool wet = k == TileKind.Water && (State == MoveState.Air || State == MoveState.Vault);
                    if (edge || k == TileKind.Rock || k == TileKind.Forest || k == TileKind.Landmark || !free && !wet)
                        tiles.Add(near[i]);
                }
                if (tiles.Count > 0) s = Collision.Resolve(s, r, tiles, 0).State;
            }
            if (Map != null) Map.Resolve(ref s, r * slim, feet, tall, stepUp, out _, out _);
            if (feet < GroundAt(s.Position) + 1.2)
            {
                for (int i = 0; i < carCount; i++)
                {
                    var gap = s.Position - cars[i].Position;
                    double min = cars[i].Radius + r, d = gap.Length;
                    if (d < min && d > 0.001) s.Position = cars[i].Position + gap * (min / d);
                }
            }
        }

        // MARK: Choosing a move (phase 14)

        /// <summary>The nearest thing ahead: a block from the climb map or a still car.</summary>
        bool Look(Vec2 p, Vec2 d, double speed, out ClimbHit hit)
        {
            double reach = Math.Min(3.8, Math.Max(2.9, 1.3 + 0.22 * speed)) * M;
            hit = default;
            hit.Box = -1;
            bool found = Map != null && Map.Probe(p, d, reach, Height, 0.3, out hit);
            if (!found) { hit = default; hit.Box = -1; }
            if (Height > GroundAt(p) + 1.0) return found;
            for (int i = 0; i < carCount; i++)
            {
                var c = cars[i];
                if (c.Speed > 1.5 * M) continue;
                var rel = c.Position - p;
                double along = rel.Dot(d);
                if (along <= 0) continue;
                double side = Math.Abs(rel.X * d.Y - rel.Y * d.X);
                if (side > c.Radius * 0.8) continue;
                double dist = along - c.Radius;
                if (dist > reach || found && dist >= hit.Distance) continue;
                found = true;
                hit = new ClimbHit { Box = c.Index, Car = true, Distance = Math.Max(0, dist), Depth = c.Radius * 2, Edge = p + d * Math.Max(0, dist), Normal = d * -1, Top = Height + 1.15, Bottom = Height, Kind = ClimbKind.LowWall };
            }
            return found;
        }

        bool TryAction(ref VehicleState s, in MoveInput input, double speed, double push, double wanted, ref double stamina)
        {
            var d = speed > 1 ? Vec2.Unit(s.Heading) : push > 0.3 ? Vec2.Unit(wanted) : Vec2.Unit(s.Heading);
            bool heavy = CarryKg > HeavyKg;
            if (Look(s.Position, d, speed, out var hit))
            {
                double rise = hit.Top - Height;
                bool overhead = hit.Bottom >= Height + 0.3 && hit.Bottom < Height + 1.75 && !hit.Car;
                if (overhead)
                {
                    if (speed > 3) { StartSlide(ref s, d, speed); return true; }
                }
                else if (hit.Car || rise <= 1.35 && (hit.Depth <= 1.6 * M || hit.Kind == ClimbKind.Fence || hit.Kind == ClimbKind.LowWall))
                {
                    if (StartVault(ref s, d, hit, speed, false)) { stamina = Math.Max(0, stamina - 0.04); return true; }
                }
                else if (hit.Kind == ClimbKind.Fence && rise <= 2.7)
                {
                    if (StartVault(ref s, d, hit, speed, true)) { stamina = Math.Max(0, stamina - 0.08); return true; }
                }
                else if (rise <= 1.35)
                {
                    StartMantle(ref s, hit, speed, true); return true;
                }
                else if (rise <= 2.4 && hit.Kind != ClimbKind.Fence && hit.Kind != ClimbKind.Pole)
                {
                    StartMantle(ref s, hit, speed, false); stamina = Math.Max(0, stamina - 0.06); return true;
                }
                else if ((hit.Kind == ClimbKind.Building || hit.Kind == ClimbKind.Container) && hit.Top - Height <= ClimbMap.MaxClimb + 0.01)   // from the feet: state towns stand on terrain (absolute heights)
                {
                    if (heavy) return false;
                    if (speed > 4) { StartWallRun(ref s, hit); stamina = Math.Max(0, stamina - 0.1); return true; }
                    StartClimb(ref s, hit, Height);
                    return true;
                }
                return false;
            }
            // Open ground: in a fight a sideways or backward push is a dodge roll; otherwise a jump.
            if (FistsUp && push > 0.3 && Math.Abs(Wrap(wanted - s.Heading)) > 1.2)
            {
                Enter(MoveState.DodgeRoll, 0.5);
                dir = Vec2.Unit(wanted);
                exitSpeed = 1.5;
                s.Velocity = dir * (6.4 * M);
                DodgeRolls++;
                stamina = Math.Max(0, stamina - 0.05);
                return true;
            }
            Enter(MoveState.Air, 0);
            Vz = speed > 3 ? 5.2 : 4.0;
            // A standing jump goes the way the stick points.
            if (speed < 2.5 && push > 0.3) s.Velocity = Vec2.Unit(wanted) * (2.8 * M);
            if (CarryKg > HeavyKg) Vz *= 0.8;
            Peak = Height;
            Jumps++;
            return true;
        }

        // MARK: Vault (low walls, fences, cars)

        bool StartVault(ref VehicleState s, Vec2 d, ClimbHit hit, double speed, bool hop)
        {
            double r = Radius * M;
            var c = hit.Edge - d * r;
            var far = hit.Edge + d * (hit.Depth + r + 0.3 * M);
            double land = Map != null ? Map.SurfaceAt(far, Math.Max(Height, hit.Top), 0.05) : 0;
            // The far side must be clear at the landing height.
            var probe = new VehicleState(far, s.Heading);
            if (Map != null && Map.Resolve(ref probe, r, land, Tall, StepUp, out _, out _) && (probe.Position - far).Length > 0.25 * M)
            {
                if (hit.Kind == ClimbKind.Fence || hit.Car) return false;
                StartMantle(ref s, hit, speed, true);
                return true;
            }
            from = s.Position; contact = c; to = far; dir = d;
            h0 = Height; h1 = land; Top = hit.Top;
            Edge = hit.Edge; Normal = hit.Normal; WallBox = hit.Box; OverCar = hit.Car;
            approach = Math.Min(0.3, Math.Max(0, (hit.Distance - r) / M) / Math.Max(speed, 3.5));
            fenceHop = hop;
            exitSpeed = Math.Max(speed, hop ? 2.5 : 3.8) * (hop ? 0.7 : 1);
            double over = hop ? 0.9 : speed > 4 ? 0.44 : 0.58;
            if (CarryKg > 10) over *= 1.25;
            Enter(MoveState.Vault, approach + over);
            Vaults++;
            if (FistsUp) PendingStrike = 0;   // a vault-punch is thrown as the feet land (StepVault)
            return true;
        }

        void StepVault(ref VehicleState s, in MoveInput input, double dt)
        {
            if (T < approach)
            {
                s.Position = Lerp(from, contact, Smooth(T / Math.Max(approach, 1e-6)));
                Height = h0;
            }
            else
            {
                double u = Math.Min(1, (T - approach) / Math.Max(1e-6, Duration - approach));
                s.Position = Lerp(contact, to, fenceHop ? Smooth(u) : u);
                double baseH = h0 + (h1 - h0) * u;
                // The feet tuck up under the hips, so the body (feet height) only rises to just under the top:
                // the tucked feet clear it, and the planted hand can reach it.
                double clear = Top - (fenceHop ? 0.4 : 0.3) - (h0 + (h1 - h0) * 0.5);
                Height = baseH + Math.Max(0, clear) * Math.Sin(Math.PI * u);
            }
            s.Heading = Math.Atan2(dir.Y, dir.X);
            s.Velocity = dir * (exitSpeed * M);
            if (FistsUp && PendingStrike == 0 && T >= Duration * 0.72 && T - dt < Duration * 0.72) PendingStrike = 1;
            if (T >= Duration)
            {
                Height = h1;
                s.Position = to;
                Enter(MoveState.Ground, 0);
                if (Map != null && Map.SurfaceAt(s.Position, Height, StepUp) < Height - 0.6) { Enter(MoveState.Air, 0); Vz = 0; Peak = Height; }
            }
        }

        // MARK: Mantle, pull-up, step-up

        void StartMantle(ref VehicleState s, ClimbHit hit, double speed, bool quick)
        {
            double r = Radius * M;
            var d = hit.Normal * -1;
            from = s.Position;
            contact = hit.Edge + hit.Normal * r;
            to = hit.Edge + d * (0.6 * M);
            dir = d;
            h0 = Height; Top = hit.Top; h1 = hit.Top;
            Edge = hit.Edge; Normal = hit.Normal; WallBox = hit.Box; OverCar = false;
            approach = Math.Min(0.3, Math.Max(0, (hit.Distance - r) / M) / Math.Max(speed, 3.0));
            double climb = quick ? 0.38 : 0.8;
            if (CarryKg > 10) climb *= 1.3;
            fromHang = false;
            exitSpeed = quick ? Math.Max(2, speed * 0.6) : 0.5;
            Enter(MoveState.Mantle, approach + climb);
            Mantles++;
        }

        void StartPullUp(ref VehicleState s)
        {
            from = s.Position;
            contact = s.Position;
            to = Edge - Normal * (0.6 * M);
            dir = Normal * -1;
            h0 = Height; h1 = Top;
            approach = 0;
            fromHang = true;
            exitSpeed = 0.5;
            Enter(MoveState.PullUp, CarryKg > 10 ? 1.1 : 0.85);
            PullUps++;
        }

        void StepMantle(ref VehicleState s, in MoveInput input, double dt)
        {
            if (T < approach)
            {
                s.Position = Lerp(from, contact, Smooth(T / Math.Max(approach, 1e-6)));
                Height = h0;
            }
            else
            {
                double u = Math.Min(1, (T - approach) / Math.Max(1e-6, Duration - approach));
                // Up first (hands on the ledge, the chest over it), then the knee and the step forward.
                Height = h0 + (h1 - h0) * Smooth(u / 0.72);
                s.Position = u < 0.5 ? contact : Lerp(contact, to, Smooth((u - 0.5) / 0.5));
            }
            s.Heading = Math.Atan2(dir.Y, dir.X);
            s.Velocity = Vec2.Zero;
            if (T >= Duration)
            {
                Height = h1;
                s.Position = to;
                s.Velocity = dir * (exitSpeed * M);
                StandBox = WallBox;
                Enter(MoveState.Ground, 0);
            }
        }

        // MARK: Wall run, climb, hang (houses to the roof)

        void StartWallRun(ref VehicleState s, ClimbHit hit)
        {
            double r = Radius * M;
            from = s.Position;
            contact = hit.Edge + hit.Normal * r;
            dir = hit.Normal * -1;
            h0 = Height; Top = hit.Top;
            Edge = hit.Edge; Normal = hit.Normal; WallBox = hit.Box; OverCar = false;
            approach = Math.Min(0.25, Math.Max(0, (hit.Distance - r) / M) / 5.0);
            h1 = Math.Min(Height + 1.7, Top - HangReach);
            Enter(MoveState.WallRun, approach + 0.46);
            WallRuns++;
        }

        void StepWallRun(ref VehicleState s, in MoveInput input, double dt, ref double stamina)
        {
            if (T < approach) { s.Position = Lerp(from, contact, Smooth(T / Math.Max(approach, 1e-6))); Height = h0; }
            else
            {
                double u = Math.Min(1, (T - approach) / (Duration - approach));
                s.Position = contact;
                Height = h0 + (h1 - h0) * Math.Sin(u * Math.PI * 0.5);
            }
            s.Heading = Math.Atan2(dir.Y, dir.X);
            s.Velocity = Vec2.Zero;
            if (T >= Duration)
            {
                Height = h1;
                if (Height >= Top - HangReach - 0.01) { EnterHang(ref s); if (Toward(input.Stick) > -0.2) StartPullUp(ref s); }
                else { approach = 0; from = contact; Enter(MoveState.Climb, 0); Climbs++; Climbed = 0; }
            }
        }

        void StartClimb(ref VehicleState s, ClimbHit hit, double feet)
        {
            double r = Radius * M;
            Edge = hit.Edge; Normal = hit.Normal; WallBox = hit.Box; Top = hit.Top; OverCar = false;
            from = s.Position;
            contact = hit.Edge + hit.Normal * r;
            dir = hit.Normal * -1;
            approach = Math.Min(0.35, Math.Max(0, (hit.Distance - r) / M) / 3.0);
            Height = feet;
            Climbed = 0;
            Enter(MoveState.Climb, 0);
            Climbs++;
        }

        double Toward(Vec2 stick) => stick.Dot(Normal * -1);
        double Sideways(Vec2 stick) => stick.Dot(ClimbMap.RightOf(Normal));

        void StepClimb(ref VehicleState s, in MoveInput input, double dt, ref double stamina)
        {
            s.Heading = Math.Atan2(-Normal.Y, -Normal.X);
            s.Velocity = Vec2.Zero;
            if (T < approach)
            {
                s.Position = Lerp(from, contact, Smooth(T / approach));
                return;
            }
            double toward = Toward(input.Stick), side = Sideways(input.Stick);
            double tired = stamina > 0 ? 1 : 0.5;
            double ground = GroundAt(s.Position);
            if (toward < -0.55 || input.JumpPressed && toward < -0.2)
            {
                // Let go and push off the wall.
                Enter(MoveState.Air, 0);
                Vz = 0.5;
                Peak = Height;
                s.Velocity = Normal * (1.6 * M);
                return;
            }
            if (input.JumpPressed)
            {
                // A lunge up to the next hold.
                Height += 0.9;
                Climbed += 0.9;
                stamina = Math.Max(0, stamina - 0.12);
            }
            if (toward > 0.3)
            {
                double up = ClimbSpeed * tired * (0.6 + 0.4 * CarryFactor) * dt;
                Height += up;
                Climbed += up;
                stamina = Math.Max(0, stamina - dt * 0.05);
            }
            else if (toward < -0.25)
            {
                Height -= 1.1 * dt;
                Climbed += 1.1 * dt;
            }
            if (Math.Abs(side) > 0.35)
            {
                Map.FaceSpan(WallBox, s.Position, Normal, Radius * M * 0.5, out double left, out double right);
                double step = Math.Sign(side) * 0.7 * M * dt;
                step = Math.Max(-left, Math.Min(right, step));
                s.Position += ClimbMap.RightOf(Normal) * step;
                Edge += ClimbMap.RightOf(Normal) * step;
                Climbed += Math.Abs(step) / M;
            }
            if (Height <= ground)
            {
                Height = ground;
                Enter(MoveState.Ground, 0);
                return;
            }
            if (Height >= Top - HangReach) { Height = Top - HangReach; EnterHang(ref s); }
        }

        void EnterHang(ref VehicleState s)
        {
            Height = Top - HangReach;
            s.Position = Edge + Normal * (Radius * M * 0.55);
            Shimmy = 0;
            Enter(MoveState.Hang, 0);
            Hangs++;
        }

        void StepHang(ref VehicleState s, in MoveInput input, double dt)
        {
            s.Heading = Math.Atan2(-Normal.Y, -Normal.X);
            s.Velocity = Vec2.Zero;
            double toward = Toward(input.Stick), side = Sideways(input.Stick);
            if (PendingStrike == 2 || toward < -0.5 || input.JumpPressed && toward < -0.2)
            {
                // Drop (or drop into a flying knee: the city queued the strike).
                Enter(MoveState.Air, 0);
                Vz = PendingStrike == 2 ? 2.2 : 0;
                Peak = Height;
                s.Velocity = Normal * ((PendingStrike == 2 ? 3.2 : 0.9) * M);
                return;
            }
            if (T > 0.25 && (toward > 0.35 || input.JumpPressed)) { StartPullUp(ref s); return; }
            Shimmy = 0;
            if (Math.Abs(side) > 0.35)
            {
                Map.FaceSpan(WallBox, s.Position, Normal, Radius * M * 0.5, out double left, out double right);
                double step = Math.Sign(side) * ShimmySpeed * M * dt;
                step = Math.Max(-left, Math.Min(right, step));
                s.Position += ClimbMap.RightOf(Normal) * step;
                Edge += ClimbMap.RightOf(Normal) * step;
                Shimmy = step == 0 ? 0 : Math.Sign(step);
                Climbed += Math.Abs(step) / M;
            }
        }

        // MARK: In the air, landing, fall damage

        void StepAir(ref VehicleState s, in MoveInput input, double dt)
        {
            double prevH = Height;
            Vz -= Gravity * dt;
            Height += Vz * dt;
            Peak = Math.Max(Peak, Height);
            // A little air control: the stick bends the flight, a standing hop drifts the way it points.
            double push = Math.Min(1, input.Stick.Length);
            if (push > 0.14)
            {
                var want = input.Stick * (1 / Math.Max(push, 1e-6));
                double sp = s.Velocity.Length;
                if (sp < 2.5 * M) s.Velocity += want * (4 * M * dt);
                else
                {
                    double h = Math.Atan2(s.Velocity.Y, s.Velocity.X);
                    double turned = TurnToward(h, Math.Atan2(want.Y, want.X), 1.1 * dt);
                    s.Velocity = Vec2.Unit(turned) * sp;
                }
            }
            if (s.Velocity.Length > 1 * M) s.Heading = TurnToward(s.Heading, Math.Atan2(s.Velocity.Y, s.Velocity.X), 8 * dt);
            s.Position += s.Velocity * dt;
            // Landing: on anything whose top the feet passed this step.
            if (Vz <= 0 && Map != null)
            {
                double under = Map.SurfaceAt(s.Position, prevH, 0.08, Radius * M * 0.3, out int on);
                if (Height <= under) { Collide(ref s, under, Tall, StepUp); Land(ref s, under, on); return; }
            }
            // Into a wall: catch the ledge if it is in reach, else slide down it.
            if (Map != null)
            {
                // Tucked in the air: a slimmer body, so stepping off an edge doesn't snag on it.
                var probe = s;
                var approachV = s.Velocity;
                if (Map.Resolve(ref probe, Radius * M * 0.45, Height, Tall, 0.05, out var n, out int box) && approachV.Dot(n) < -0.5 * M)
                {
                    var b = Map[box];
                    double rise = b.Top - Height;
                    if (b.Standable && rise <= 1.25 && rise > -0.1 && Vz < 3)
                    {
                        var hit = new ClimbHit { Box = box, Edge = probe.Position - n * (Radius * M * 0.45), Normal = n, Top = b.Top, Kind = b.Kind, Distance = Radius * M };
                        s = probe;
                        StartMantle(ref s, hit, 3, true);
                        return;
                    }
                    if (b.Climbable && rise > 1.25 && rise <= HangReach + 0.3 && CarryKg <= HeavyKg)
                    {
                        s = probe;
                        Edge = probe.Position - n * (Radius * M * 0.45);
                        Normal = n; Top = b.Top; WallBox = box;
                        EnterHang(ref s);
                        return;
                    }
                    probe.Velocity = probe.Velocity * 0.6;
                }
                s = probe;
            }
            Collide(ref s, Height, Tall, 0.05, 0.45);
            // Landing.
            int stand = -1;
            double surf = Map != null ? Map.SurfaceAt(s.Position, Height, 0.08, Radius * M * 0.3, out stand) : 0;
            if (Height <= surf && Vz <= 0) Land(ref s, surf, stand);
        }

        void Land(ref VehicleState s, double surf, int stand)
        {
            double drop = Peak - surf;
            Height = surf;
            Vz = 0;
            StandBox = stand;
            LastDrop = drop;
            LastLandingAt = Clock;
            double hs = s.Velocity.Length / M;
            bool rollAsked = Clock - jumpPressedAt < 0.4 && Clock - jumpPressedAt >= 0;
            if (District != null && surf <= GroundAt(s.Position) + 0.05 && TileAt(s.Position) == TileKind.Water && OnMap(s.Position))
            {
                LastLanding = LandingKind.Water;
                StartSwim(ref s);
                return;
            }
            if (PendingStrike == 2) PendingStrike = 3;   // the knee lands with the body
            if (drop < SafeDrop)
            {
                LastLanding = LandingKind.Soft;
                s.Velocity = s.Velocity * (drop > 1 ? 0.8 : 0.95);
                Enter(MoveState.Ground, 0);
                return;
            }
            if (drop < HurtDrop)
            {
                if (hs > 3 || rollAsked) { StartRoll(ref s, hs); return; }
                PendingDamage += (drop - SafeDrop) * 3;
                StartStumble(ref s, 0.55);
                return;
            }
            double dmg = (drop - 4) * 11;
            if (rollAsked) { PendingDamage += dmg * 0.35; StartRoll(ref s, Math.Max(hs, 3)); }
            else { PendingDamage += dmg; StartStumble(ref s, drop > 8 ? 1.2 : 0.9); }
        }

        void StartRoll(ref VehicleState s, double hs)
        {
            LastLanding = LandingKind.Roll;
            dir = s.Velocity.Length > 1 ? s.Velocity * (1 / s.Velocity.Length) : Vec2.Unit(s.Heading);
            exitSpeed = Math.Max(3.2, Math.Min(hs * 0.8, 7));
            s.Velocity = dir * (exitSpeed * M);
            Enter(MoveState.Roll, 0.72);
            Rolls++;
        }

        void StartStumble(ref VehicleState s, double seconds)
        {
            LastLanding = LandingKind.Stumble;
            dir = Vec2.Unit(s.Heading);
            exitSpeed = 0;
            Enter(MoveState.Stumble, seconds);
            Stumbles++;
        }

        void StartSlide(ref VehicleState s, Vec2 d, double speed)
        {
            dir = d;
            exitSpeed = Math.Max(speed, 6);
            s.Velocity = d * (exitSpeed * M);
            Enter(MoveState.Slide, 0.7);
            Slides++;
        }

        /// <summary>Rolls, stumbles, slides, dodge rolls: scripted ground moves that hand back to the stick.</summary>
        void StepRecover(ref VehicleState s, in MoveInput input, double dt, ref double stamina, double speedScale)
        {
            double sp = s.Velocity.Length / M;
            double tall = Tall;
            switch (State)
            {
                case MoveState.Roll: sp = Math.Max(exitSpeed * 0.75, sp - 2.5 * dt); break;
                case MoveState.Stumble: sp = Math.Max(0, sp - 9 * dt); break;
                case MoveState.Slide: sp = Math.Max(2.5, sp - 5 * dt); tall = 0.85; break;
                case MoveState.DodgeRoll: sp = Math.Max(exitSpeed, sp - 11 * dt); break;
            }
            if (State == MoveState.Roll) tall = 0.9;
            s.Velocity = dir * (sp * M);
            s.Heading = State == MoveState.DodgeRoll ? s.Heading : TurnToward(s.Heading, Math.Atan2(dir.Y, dir.X), 10 * dt);
            s.Position += s.Velocity * dt;
            Collide(ref s, Height, tall, StepUp);
            FollowSurface(ref s, dt);
            if (State == MoveState.Air || State == MoveState.Swim) return;
            if (T >= Duration)
            {
                // Still under something low: keep sliding until clear.
                if (State == MoveState.Slide && Map != null)
                {
                    var probe = s;
                    if (Map.Resolve(ref probe, Radius * M, Height, Tall, StepUp, out _, out int low) && low >= 0 && Map[low].Bottom > Height + 0.3) { Duration += 0.05; return; }
                }
                Enter(MoveState.Ground, 0);
            }
        }

        // MARK: Water

        void StartSwim(ref VehicleState s)
        {
            Height = GroundAt(s.Position) - 1.0;
            Vz = 0;
            s.Velocity = s.Velocity * 0.3;
            pushHold = 0;
            Enter(MoveState.Swim, 0);
            Swims++;
        }

        void StepSwim(ref VehicleState s, in MoveInput input, double dt, ref double stamina)
        {
            fromWater = true;
            double push = Math.Min(1, input.Stick.Length);
            bool fast = input.Sprint && stamina > 0 && push > 0.5;
            if (fast) stamina = Math.Max(0, stamina - dt / 5);
            else stamina = Math.Min(1, stamina + dt / 8);
            double top = (fast ? 2.3 : 1.5) * Math.Min(1, push * 1.3) * CarryFactor;
            double wanted = push > 0.1 ? Math.Atan2(input.Stick.Y, input.Stick.X) : s.Heading;
            s.Heading = TurnToward(s.Heading, wanted, 3.2 * dt);
            double sp = s.Velocity.Length / M;
            sp = top > sp ? Math.Min(top, sp + 2 * dt) : Math.Max(top, sp - 2.5 * dt);
            s.Velocity = Vec2.Unit(s.Heading) * (sp * M);
            var next = s.Position + s.Velocity * dt;
            // Only water holds a swimmer: the quay edge stops them, and pushing at it climbs out.
            if (District != null && (TileAt(next) != TileKind.Water || !OnMap(next)))
            {
                if (push > 0.4 && OnMap(next) && !TileAt(next).IsSolid()) pushHold += dt; else pushHold = 0;
                if (pushHold > 0.35 || input.JumpPressed && OnMap(next) && !TileAt(next).IsSolid())
                {
                    var d = Vec2.Unit(s.Heading);
                    double top2 = GroundAt(next);
                    var hit = new ClimbHit { Box = -1, Edge = s.Position + d * (Radius * M), Normal = d * -1, Top = top2 + 0.15, Kind = ClimbKind.LowWall, Distance = Radius * M };
                    fromWater = false;
                    StartMantle(ref s, hit, 1, false);
                    h1 = top2;
                    return;
                }
                s.Velocity = Vec2.Zero;
            }
            else
            {
                s.Position = next;
                pushHold = 0;
            }
            Height = GroundAt(s.Position) - 1.0;
        }

        // MARK: The button's label

        void UpdateHint(VehicleState s, in MoveInput input)
        {
            switch (State)
            {
                case MoveState.Hang: Hint = MoveHint.PullUp; return;
                case MoveState.Climb: Hint = MoveHint.Climb; return;
                case MoveState.Air: Hint = Peak - Height > SafeDrop - 0.3 ? MoveHint.Roll : MoveHint.Jump; return;
                case MoveState.Swim: Hint = MoveHint.Swim; return;
                case MoveState.Ground:
                case MoveState.TurnInPlace:
                case MoveState.PlantTurn:
                    break;
                default: return;
            }
            double sp = s.Velocity.Length / M;
            var d = sp > 1 ? Vec2.Unit(s.Heading) : input.Stick.Length > 0.3 ? input.Stick * (1 / input.Stick.Length) : Vec2.Unit(s.Heading);
            if (!Look(s.Position, d, sp, out var hit)) { Hint = MoveHint.Jump; return; }
            double rise = hit.Top - Height;
            if (hit.Bottom >= Height + 0.3 && hit.Bottom < Height + 1.75 && !hit.Car) Hint = MoveHint.Slide;
            else if (hit.Car || rise <= 1.35 && (hit.Depth <= 1.6 * M || hit.Kind == ClimbKind.Fence || hit.Kind == ClimbKind.LowWall)) Hint = MoveHint.Vault;
            else if (hit.Kind == ClimbKind.Fence && rise <= 2.7) Hint = MoveHint.Vault;
            else if (rise <= 2.4 && hit.Kind != ClimbKind.Fence) Hint = MoveHint.Mantle;
            else if ((hit.Kind == ClimbKind.Building || hit.Kind == ClimbKind.Container) && hit.Top - Height <= ClimbMap.MaxClimb + 0.01)   // from the feet: state towns stand on terrain (absolute heights)
                Hint = CarryKg > HeavyKg ? MoveHint.TooHeavy : MoveHint.Climb;
            else Hint = MoveHint.TooHigh;
        }

        /// <summary>The hands' ledge points (sim) while hanging, pulling up or mantling: either side of the edge.</summary>
        public Vec2 HandPoint(int side, double spread = 0.22)
        {
            var r = ClimbMap.RightOf(Normal);
            return Edge + r * ((side == 0 ? -spread : spread) * M) - Normal * (0.06 * M);
        }

        /// <summary>The scripted move's direction and end points (the animator reads these).</summary>
        public Vec2 MoveDir => dir;
        public Vec2 MoveFrom => from;
        public Vec2 MoveTo => to;
        public double MoveApproach => approach;
        public bool FenceHop => fenceHop;
        public bool FromHang => fromHang;
    }
}
