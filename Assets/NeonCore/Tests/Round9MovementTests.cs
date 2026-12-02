using System;
using System.Collections.Generic;

namespace NeonCore.Tests
{
    /// <summary>Round 9 movement: the climb map, parkour moves, fall damage, weighty locomotion, swimming, the city hook.</summary>
    public sealed class Round9MovementTests
    {
        const double dt = VehicleDynamics.FixedStep;
        const double M = Parkour.M;

        static Vec2 P(double x, double y) => new Vec2(x * M, y * M);
        static Rect R(double x0, double y0, double x1, double y1) => new Rect(x0 * M, y0 * M, (x1 - x0) * M, (y1 - y0) * M);

        sealed class Rig
        {
            public readonly Parkour Body;
            public VehicleState State;
            public double Stamina = 1;
            public Rig(ClimbMap map, Vec2 at, double heading, District d = null, double feet = 0)
            {
                Body = new Parkour(map, d);
                State = new VehicleState(at, heading);
                Body.Reset(at, feet);
            }

            public void Step(Vec2 stick, bool jump = false, bool sprint = false, bool held = false)
            {
                var input = new MoveInput { Stick = stick, JumpPressed = jump, Jump = jump || held, Sprint = sprint };
                Body.Step(ref State, input, dt, ref Stamina);
            }

            public void Run(double seconds, Vec2 stick, bool sprint = false)
            {
                int n = (int)Math.Round(seconds / dt);
                for (int i = 0; i < n; i++) Step(stick, false, sprint);
            }

            /// <summary>Runs with the stick until `until` holds (or time runs out); returns the seconds taken.</summary>
            public double RunUntil(Func<Rig, bool> until, Vec2 stick, double limit, bool sprint = false, Func<Rig, bool> jumpWhen = null)
            {
                double t = 0;
                bool jumped = false;
                while (t < limit && !until(this))
                {
                    bool j = !jumped && jumpWhen != null && jumpWhen(this);
                    if (j) jumped = true;
                    Step(stick, j, sprint);
                    t += dt;
                }
                return t;
            }

            public double X => State.Position.X / M;
            public double Y => State.Position.Y / M;
        }

        static readonly Vec2 East = new Vec2(1, 0), West = new Vec2(-1, 0), North = new Vec2(0, 1);

        // MARK: Phase 13: the climb map

        public void TestClassifyBoxesFromTheirShape()
        {
            Check.Equal(ClimbKind.Building, ClimbMap.Classify(10, 12, 0, 11));
            Check.Equal(ClimbKind.LowWall, ClimbMap.Classify(6, 0.4, 0, 1.0));
            Check.Equal(ClimbKind.Fence, ClimbMap.Classify(10, 0.08, 0, 2.4));
            Check.Equal(ClimbKind.Container, ClimbMap.Classify(7, 2.4, 0, 2.6));
            Check.Equal(ClimbKind.Overhead, ClimbMap.Classify(12, 8, 5, 5.8));
            Check.Equal(ClimbKind.Pole, ClimbMap.Classify(0.6, 0.6, 0, 8.2));
            Check.Equal(ClimbKind.Tower, ClimbMap.Classify(30, 30, 0, 80));
        }

        public void TestSurfacesProbesAndStreamedChunks()
        {
            var map = new ClimbMap();
            int roof = map.Add(R(10, -5, 20, 5), 0, 9, ClimbKind.Building);
            map.Add(R(30, -5, 40, 5), 0, 4, ClimbKind.Building, owner: 7);
            Check.Near(9, map.SurfaceAt(P(15, 0), 9.2), 1e-9, "stands on the roof from above");
            Check.Near(0, map.SurfaceAt(P(15, 0), 0), 1e-9, "the roof is not a step from the street");
            Check.Near(9, map.RoofAt(P(15, 0)), 1e-9);
            Check.True(map.Probe(P(5, 0), East, 8 * M, 0, 0.3, out var hit), "probe finds the wall");
            Check.Equal(roof, hit.Box);
            Check.Near(5, hit.Distance / M, 1e-6);
            Check.Near(-1, hit.Normal.X, 1e-9);
            Check.Near(10, hit.Depth / M, 1e-6);
            Check.Near(4, map.SurfaceAt(P(35, 0), 4.1), 1e-9);
            Check.Equal(1, map.RemoveOwner(7), "the chunk's block goes when it unloads");
            Check.Near(0, map.SurfaceAt(P(35, 0), 4.1), 1e-9);
            Check.Equal(1, map.Count);
            int again = map.Add(R(30, -5, 40, 5), 0, 6, ClimbKind.Building, owner: 8);
            Check.Near(6, map.SurfaceAt(P(35, 0), 6.1), 1e-9, "the freed slot is reused");
            Check.True(again >= 0);
        }

        public void TestAStreamedChunkIsClimbableAndUnloads()
        {
            var map = new ClimbMap();
            map.Add(R(10, -8, 20, 8), 0, 6, ClimbKind.Building, owner: 42);
            var rig = new Rig(map, P(15, 0), 0, feet: 6);
            Check.Near(6, rig.Body.Height, 1e-9, "standing on the chunk's roof");
            rig.Run(0.2, new Vec2(0, 0));
            Check.Equal(1, map.RemoveOwner(42));
            rig.RunUntil(r => r.Body.State != MoveState.Air && r.Body.Height < 0.1, new Vec2(0, 0), 3);
            Check.Near(0, rig.Body.Height, 0.01, "the roof unloaded: down to the street");
        }

        public void TestDistrictFallbackCoversBuildingsAndFences()
        {
            var d = District.PortAurora;
            var map = new ClimbMap();
            int n = map.AddDistrict(d);
            Check.Greater(n, 500, "a block per building tile");
            int buildings = 0, fences = 0;
            for (int i = 0; i < map.Count; i++)
            {
                if (map[i].Kind == ClimbKind.Building) { buildings++; Check.True(map[i].Top >= 7 && map[i].Top <= 15); }
                if (map[i].Kind == ClimbKind.Fence) fences++;
            }
            Check.Greater(buildings, 400);
            var fencesOnly = new ClimbMap();
            fencesOnly.AddDistrict(d, buildings: false);
            for (int i = 0; i < fencesOnly.Count; i++) Check.Equal(ClimbKind.Fence, fencesOnly[i].Kind);
            Check.Equal(fences, fencesOnly.Count);
        }

        // MARK: Phase 14: parkour

        public void TestRunningVaultOverALowWall()
        {
            var map = new ClimbMap();
            map.Add(R(10, -5, 10.4, 5), 0, 1.0, ClimbKind.LowWall);
            var rig = new Rig(map, P(2, 0), 0);
            rig.Run(1.2, East);
            Check.Greater(rig.Body.Speed, 6.5, "up to a run");
            rig.RunUntil(r => r.Body.State == MoveState.Vault, East, 2, jumpWhen: r => r.X > 7.4);
            Check.Equal(MoveState.Vault, rig.Body.State);
            double top = 0;
            rig.RunUntil(r => { top = Math.Max(top, r.Body.Height); return r.Body.State != MoveState.Vault; }, East, 2);
            Check.Equal(1, rig.Body.Vaults);
            Check.Greater(top, 0.65, "up over the wall (the tucked feet clear it)");
            Check.Less(top, 1.0, "low enough for the planted hand");
            Check.Greater(rig.X, 11, "landed on the far side");
            Check.Near(0, rig.Body.Height, 0.01);
            Check.Greater(rig.Body.Speed, 3.5, "a vault keeps the run going");
        }

        public void TestVaultOverAParkedCar()
        {
            var map = new ClimbMap();
            var rig = new Rig(map, P(2, 0), 0);
            rig.Run(1.0, East);
            bool vaulted = false;
            for (int i = 0; i < 200 && !vaulted; i++)
            {
                rig.Body.ClearCars();
                rig.Body.AddCar(P(10, 0), 2.2 * M, 0, 3);
                rig.Step(East, rig.X > 5.8);
                vaulted = rig.Body.State == MoveState.Vault;
            }
            Check.True(vaulted && rig.Body.OverCar, "vaults the car");
            rig.RunUntil(r => r.Body.State != MoveState.Vault, East, 2);
            Check.Greater(rig.X, 12.5, "over the bonnet to the other side");
        }

        public void TestMantleOntoAContainer()
        {
            var map = new ClimbMap();
            map.Add(R(10, -1.2, 16, 1.2), 0, 2.0, ClimbKind.Container);
            var rig = new Rig(map, P(8.6, 0), 0);
            rig.Step(East, jump: true);
            Check.Equal(MoveState.Mantle, rig.Body.State);
            rig.RunUntil(r => r.Body.State != MoveState.Mantle, East, 2);
            Check.Near(2.0, rig.Body.Height, 0.01, "standing on top");
            Check.Greater(rig.X, 10.3);
            rig.Run(1.0, East);
            Check.Near(2.0, rig.Body.Height, 0.01, "walking along the top");
        }

        public void TestClimbAHouseToTheRoofCrossTwoRoofsAndDropWithARoll()
        {
            var map = new ClimbMap();
            map.Add(R(10, -8, 20, 8), 0, 9, ClimbKind.Building);
            map.Add(R(22, -8, 32, 8), 0, 9, ClimbKind.Building);
            map.Add(R(34, -8, 44, 8), 0, 5.5, ClimbKind.Building);
            var rig = new Rig(map, P(9.2, 0), 0);
            rig.Step(East, jump: true);
            Check.Equal(MoveState.Climb, rig.Body.State, "a standing jump at a tall wall starts a climb");
            rig.RunUntil(r => r.Body.State == MoveState.Hang, East, 9);
            Check.Equal(MoveState.Hang, rig.Body.State, "up the wall to the ledge");
            Check.Near(9 - Parkour.HangReach, rig.Body.Height, 0.01);
            // Shimmy along the ledge, then pull up.
            double y0 = rig.Y;
            rig.Run(0.6, new Vec2(0, -1));
            Check.Greater(Math.Abs(rig.Y - y0), 0.3, "shimmied along the ledge");
            rig.RunUntil(r => r.Body.State == MoveState.Ground, East, 3);
            Check.Near(9, rig.Body.Height, 0.01, "on the roof");
            Check.Equal(1, rig.Body.PullUps);

            // Run and jump the gap to the next roof.
            rig.RunUntil(r => r.Body.State == MoveState.Ground && r.X > 23, East, 4, sprint: true, jumpWhen: r => r.X > 18.6);
            Check.Greater(rig.X, 22.2, "cleared the gap");
            Check.Near(9, rig.Body.Height, 0.01, "landed on the second roof");
            Check.Equal(2, rig.Body.RoofsCrossed);

            // Down to the lower roof: a running drop is rolled out.
            rig.RunUntil(r => r.Body.State != MoveState.Ground || r.X > 33, East, 4, jumpWhen: r => r.X > 30.8);
            rig.RunUntil(r => r.Body.State == MoveState.Ground && r.X > 35, East, 4);
            Check.Near(5.5, rig.Body.Height, 0.01);
            Check.Equal(1, rig.Body.Rolls, "rolled on the lower roof");
            Check.Near(0, rig.Body.PendingDamage, 1e-9, "a rolled drop doesn't hurt");

            // Off the far edge to the street with a timed roll (JUMP just before the feet touch).
            rig.RunUntil(r => r.Body.State == MoveState.Air, East, 4);
            rig.RunUntil(r => r.Body.Height < 0.6, East, 3);
            rig.Step(East, jump: true);
            rig.RunUntil(r => r.Body.State != MoveState.Air, East, 2);
            Check.Equal(MoveState.Roll, rig.Body.State);
            Check.Less(rig.Body.PendingDamage, 7, "the roll takes most of a 5.5 m drop (16.5 unrolled)");
        }

        public void TestFallDamageAndAStumbleOnABadLanding()
        {
            var map = new ClimbMap();
            map.Add(R(0, -5, 6, 5), 0, 10, ClimbKind.Building);
            var rig = new Rig(map, P(5, 0), 0, feet: 10);
            Check.Near(10, rig.Body.Height, 1e-9);
            rig.RunUntil(r => r.Body.State == MoveState.Stumble, new Vec2(0.3, 0), 6);
            Check.Equal(MoveState.Stumble, rig.Body.State, "a 10 m drop at a walk is a crash landing");
            Check.Near(66, rig.Body.PendingDamage, 2, "(10 - 4) × 11");
            Check.Near(10, rig.Body.LastDrop, 0.2);
            Check.Equal(LandingKind.Stumble, rig.Body.LastLanding);
        }

        public void TestJumpAtAWallTooTallRefuses()
        {
            var map = new ClimbMap();
            map.Add(R(10, -8, 40, 8), 0, 60, ClimbKind.Tower);
            var rig = new Rig(map, P(9.2, 0), 0);
            rig.Step(East);
            Check.Equal(MoveHint.TooHigh, rig.Body.Hint);
            rig.Step(East, jump: true);
            Check.Equal(0, rig.Body.Climbs);
        }

        public void TestSlideUnderALowOverhead()
        {
            var map = new ClimbMap();
            map.Add(R(10, -5, 14, 5), 1.1, 2.0, ClimbKind.Overhead);
            var rig = new Rig(map, P(2, 0), 0);
            rig.Run(1.2, East, sprint: true);
            rig.RunUntil(r => r.Body.State == MoveState.Slide, East, 2, sprint: true, jumpWhen: r => r.X > 7.5);
            Check.Equal(MoveState.Slide, rig.Body.State);
            rig.RunUntil(r => r.Body.State == MoveState.Ground, East, 3, sprint: true);
            Check.Greater(rig.X, 14.5, "slid through");
        }

        public void TestLedgeGrabFromAShortJump()
        {
            var map = new ClimbMap();
            map.Add(R(0, -5, 10, 5), 0, 6, ClimbKind.Building);
            map.Add(R(13, -5, 24, 5), 0, 8.5, ClimbKind.Building);
            var rig = new Rig(map, P(2, 0), 0, feet: 6);
            rig.RunUntil(r => r.Body.State == MoveState.Hang || r.Body.State == MoveState.Mantle || r.Body.Height < 1, East, 4, sprint: true, jumpWhen: r => r.X > 9.0);
            Check.True(rig.Body.State == MoveState.Hang || rig.Body.State == MoveState.Mantle, $"caught the higher ledge ({rig.Body.State}, {rig.Body.Height:0.0} m)");
        }

        // MARK: Phase 15: fists out

        public void TestDodgeRollWithFistsUp()
        {
            var map = new ClimbMap();
            var rig = new Rig(map, P(0, 0), 0);
            rig.Body.FistsUp = true;
            rig.Step(North, jump: true);
            Check.Equal(MoveState.DodgeRoll, rig.Body.State, "sideways with fists up: a dodge roll, not a jump");
            Check.True(rig.Body.Evading);
            rig.Run(0.6, North);
            Check.Greater(rig.Y, 1.8, "rolled out of the way");
            Check.Equal(MoveState.Ground, rig.Body.State);
        }

        public void TestVaultPunchQueuesAStrike()
        {
            var map = new ClimbMap();
            map.Add(R(10, -5, 10.4, 5), 0, 1.0, ClimbKind.LowWall);
            var rig = new Rig(map, P(4, 0), 0);
            rig.Body.FistsUp = true;
            rig.Run(0.8, East);
            bool punched = false;
            rig.RunUntil(r => r.Body.State == MoveState.Vault, East, 2, jumpWhen: r => r.X > 7.6);
            Check.Equal(MoveState.Vault, rig.Body.State);
            rig.RunUntil(r => { punched |= r.Body.PendingStrike == 1; return r.Body.State != MoveState.Vault; }, East, 2);
            Check.True(punched, "the punch comes as the feet land");
        }

        // MARK: Phase 16: weighty locomotion

        public void TestTurnInPlaceWhenStill()
        {
            var rig = new Rig(new ClimbMap(), P(0, 0), 0);
            rig.Step(West);
            Check.Equal(MoveState.TurnInPlace, rig.Body.State);
            rig.Run(0.6, West);
            Check.Less(Math.Abs(Math.IEEERemainder(rig.State.Heading - Math.PI, 2 * Math.PI)), 0.35);
            Check.Equal(1, rig.Body.TurnsInPlace);
            Check.Less(Math.Abs(rig.X), 0.6, "turned on the spot");
        }

        public void TestPlantAndTurnAtASprintAndWideCircles()
        {
            var rig = new Rig(new ClimbMap(), P(0, 0), 0);
            rig.Run(1.8, East, sprint: true);
            Check.Greater(rig.Body.Speed, 8.5);
            Check.Equal(MoveGear.Sprint, rig.Body.Gear);
            rig.Step(West, sprint: true);
            rig.Step(West, sprint: true);
            Check.Equal(MoveState.PlantTurn, rig.Body.State);
            Check.Equal(1, rig.Body.PlantTurns);

            // A quarter turn takes longer at a sprint than at a walk.
            double TimeToTurn(bool fast)
            {
                var r = new Rig(new ClimbMap(), P(0, 0), 0);
                r.Run(1.8, fast ? East : East * 0.3, sprint: fast);
                return r.RunUntil(x => Math.Abs(Math.IEEERemainder(x.State.Heading - Math.PI / 2, 2 * Math.PI)) < 0.1, fast ? North : North * 0.3, 3, sprint: fast);
            }
            Check.Greater(TimeToTurn(true), TimeToTurn(false) * 1.5);
        }

        public void TestGearsStaminaAndWinded()
        {
            var rig = new Rig(new ClimbMap(), P(0, 0), 0);
            rig.Run(1, East * 0.3);
            Check.Equal(MoveGear.Walk, rig.Body.Gear);
            Check.Near(Parkour.WalkSpeed, rig.Body.Speed, 0.1);
            rig.Run(1, East * 0.6);
            Check.Equal(MoveGear.Jog, rig.Body.Gear);
            rig.Run(1, East);
            Check.Equal(MoveGear.Run, rig.Body.Gear);
            rig.Run(3.5, East, sprint: true);
            Check.True(rig.Body.Winded, "out of breath after a long sprint");
            Check.Less(rig.Stamina, 0.2);
            Check.Equal(MoveGear.Run, rig.Body.Gear, "winded: no sprint");
            rig.Run(2, East * 0.3);
            Check.Greater(rig.Stamina, 0.3);
        }

        public void TestCarryLoadSlowsAndStopsClimbing()
        {
            var map = new ClimbMap();
            map.Add(R(10, -8, 20, 8), 0, 9, ClimbKind.Building);
            var light = new Rig(map, P(0, 6.5), 0);
            light.Run(2, North);
            var heavy = new Rig(map, P(0, 6.5), 0);
            heavy.Body.SetCarryLoad(30);
            heavy.Run(2, North);
            Check.Less(heavy.Body.Speed, light.Body.Speed * 0.75, "a heavy bag slows the run");
            var climber = new Rig(map, P(9.2, 0), 0);
            climber.Body.SetCarryLoad(30);
            climber.Step(East);
            Check.Equal(MoveHint.TooHeavy, climber.Body.Hint);
            climber.Step(East, jump: true);
            Check.Equal(0, climber.Body.Climbs);
            Movement.SetCarryLoad(12);
            Check.Near(12, Movement.CarryLoad, 1e-9);
            Movement.SetCarryLoad(0);
        }

        public void TestJumpIntoTheWaterSwimAndClimbOut()
        {
            var d = new District("Quay", 128, new[] { "~~~~~~", "~~~~~~", "~~~~~~", "dddddd", "dddddd" }, new Zone[0], new Neighborhood[0]);
            var map = new ClimbMap();
            var rig = new Rig(map, d.Center(new TileCoord(2, 3)), Math.PI / 2, d);
            // Walk to the edge: the quay stops feet.
            rig.Run(2, North);
            Check.Equal(MoveState.Ground, rig.Body.State, "feet stop at the water's edge");
            Check.Equal(TileKind.Dock, d.Tile(rig.State.Position));
            rig.Step(North, jump: true);
            rig.RunUntil(r => r.Body.State == MoveState.Swim, North, 3);
            Check.Equal(MoveState.Swim, rig.Body.State, "in the water");
            Check.Equal(TileKind.Water, d.Tile(rig.State.Position));
            rig.Run(1, North);
            Check.Equal(TileKind.Water, d.Tile(rig.State.Position), "swam out");
            rig.RunUntil(r => r.Body.State == MoveState.Ground, new Vec2(0, -1), 12);
            Check.Equal(MoveState.Ground, rig.Body.State, "climbed out onto the quay");
            Check.Equal(TileKind.Dock, d.Tile(rig.State.Position));
        }

        // MARK: The city hook

        public void TestCityClimbsAPortAuroraBuilding()
        {
            var d = District.PortAurora;
            // A street tile with a building tile right to the east.
            TileCoord street = default, wall = default;
            bool found = false;
            for (int r = 20; r < d.Rows - 20 && !found; r++)
                for (int c = 20; c < d.Cols - 20 && !found; c++)
                {
                    var k = d.Tile(new TileCoord(c, r));
                    if ((k == TileKind.Sidewalk || k == TileKind.Road) && d.Tile(new TileCoord(c + 1, r)) == TileKind.Building
                        && d.Tile(new TileCoord(c + 2, r)) == TileKind.Building && d.Tile(new TileCoord(c + 1, r - 1)) == TileKind.Building && d.Tile(new TileCoord(c + 1, r + 1)) == TileKind.Building)
                    { street = new TileCoord(c, r); wall = new TileCoord(c + 1, r); found = true; }
                }
            Check.True(found, "a street beside a building");
            var city = new City(d, new SpawnPoint(d.Center(street), 0), null, inventory: new Inventory(), seed: 7, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            Check.True(city.IsOnFoot);
            var moves = city.EnableMovement();
            Check.True(ReferenceEquals(moves, Movement.Body));
            var east = new VehicleInput(move: new Vec2(1, 0));
            for (int i = 0; i < 60; i++) city.Step(east, default, dt);
            city.MoveIn.JumpPressed = true;
            city.Step(east, default, dt);
            Check.True(moves.State == MoveState.Climb || moves.State == MoveState.WallRun, $"climbing ({moves.State})");
            for (int i = 0; i < 60 * 14 && !(moves.State == MoveState.Ground && moves.Height > 5); i++) city.Step(east, default, dt);
            Check.Equal(MoveState.Ground, moves.State);
            Check.Greater(city.PlayerElevation, 6.9, "up on the roof");
            Check.True(d.RectOf(wall).Contains(city.Foot.Position) || d.Tile(city.Foot.Position) == TileKind.Building, "over the building");
            Check.Greater(city.Health, City.MaxHealth - 0.01);

            // Off the back of the roof: a long drop hurts.
            double before = city.Health;
            var west = new VehicleInput(move: new Vec2(-0.3, 0));
            for (int i = 0; i < 60 * 10 && moves.State != MoveState.Stumble && moves.State != MoveState.Roll; i++) city.Step(west, default, dt);
            Check.Less(city.Health, before, "the fall hurt");
        }

        public void TestCityWalkUnchangedWithoutMovement()
        {
            var d = District.PortAuroraDocks;
            var a = new City(d, new SpawnPoint(d.Center(new TileCoord(4, 20)), 0), null, inventory: new Inventory(), seed: 7, parked: new ParkedSpawn[0], pickups: new PickupSpawn[0]);
            for (int i = 0; i < 120; i++) a.Step(new VehicleInput(move: new Vec2(1, 0)), default, dt);
            Check.True(a.Moves == null);
            Check.Greater(a.Foot.Speed, FootDynamics.RunSpeed * 0.9, "the original walk");
        }

        public void TestParkourStepAllocatesNothing()
        {
            var map = new ClimbMap();
            map.AddDistrict(District.PortAurora);
            map.Add(R(10, -8, 20, 8), 0, 9, ClimbKind.Building);
            var rig = new Rig(map, P(9.2, 0), 0);
            for (int i = 0; i < 120; i++) rig.Step(East, i == 1);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1200; i++) rig.Step(i % 400 < 300 ? East : North, i % 97 == 0, i % 200 < 100);
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            Check.Equal(0L, used, "bytes allocated over 1200 steps");
        }
    }
}
