using System;
using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    public class PursuitTests
    {
        readonly District district = District.PortAuroraDocks;
        const double dt = VehicleDynamics.FixedStep;

        /// <summary>Harbor Avenue (row 20) is a long straight east–west road with nothing in the way.</summary>
        Vec2 Avenue(int col) => district.Center(new TileCoord(col, 20));

        // MARK: Vision

        public void TestPatrolSeesAheadButNotBehind()
        {
            var patrol = new VehicleState(Avenue(5), 0);   // facing east
            Check.True(PatrolBrain.CanSee(patrol, Avenue(8), district));
            Check.False(PatrolBrain.CanSee(patrol, Avenue(1) + new Vec2(-400, 0), district));
            Check.False(PatrolBrain.CanSee(new VehicleState(Avenue(12), 0), Avenue(9), district), "behind, 384 pt away");
        }

        public void TestCloseTargetsAreNoticedFromAnyAngle()
        {
            var patrol = new VehicleState(Avenue(10), 0);
            Check.True(PatrolBrain.CanSee(patrol, Avenue(10) + new Vec2(-100, 0), district));
        }

        public void TestFarTargetsAreOutOfRange()
        {
            var patrol = new VehicleState(Avenue(2), 0);
            Check.False(PatrolBrain.CanSee(patrol, Avenue(10), district), "1024 pt away");
        }

        public void TestWallsBlockSight()
        {
            var inAlley = district.Center(new TileCoord(8, 18));
            var onAvenue = new VehicleState(district.Center(new TileCoord(8, 21)), Math.PI / 2);
            Check.False(PatrolBrain.LineOfSight(onAvenue.Position, inAlley, district));
            Check.False(PatrolBrain.CanSee(onAvenue, inAlley, district));
        }

        // MARK: Patrol modes

        Patrol MakePatrol(Vec2 p, double heading, PatrolMode mode = PatrolMode.Cruise) =>
            new Patrol(0, new VehicleState(p, heading)) { Mode = mode };

        public void TestCruiserIgnoresAPlayerWithNoHeat()
        {
            var patrol = MakePatrol(Avenue(5), 0);
            var rng = new SplitMix64(3);
            var player = new VehicleState(Avenue(8));
            bool saw = PatrolBrain.Step(patrol, player, 0, district, ref rng, dt);
            Check.True(saw);
            Check.Equal(PatrolMode.Cruise, patrol.Mode);
        }

        public void TestCruiserChasesAWantedPlayerItSees()
        {
            var patrol = MakePatrol(Avenue(5), 0);
            var rng = new SplitMix64(3);
            var player = new VehicleState(Avenue(8));
            PatrolBrain.Step(patrol, player, 1, district, ref rng, dt);
            Check.Equal(PatrolMode.Chase, patrol.Mode);
            Check.Equal((Vec2?)player.Position, patrol.LastSeen);
        }

        public void TestChaseTurnsIntoSearchThenCruiseOnceThePlayerIsGone()
        {
            var patrol = MakePatrol(Avenue(5), 0, PatrolMode.Chase);
            patrol.LastSeen = Avenue(6);
            var rng = new SplitMix64(3);
            // Player hidden in the alley behind buildings.
            var hidden = new VehicleState(district.Center(new TileCoord(8, 18)));
            var sawModes = new HashSet<PatrolMode>();
            for (int n = 0; n < 60 * 10; n++)
            {
                PatrolBrain.Step(patrol, hidden, 2, district, ref rng, dt);
                sawModes.Add(patrol.Mode);
            }
            Check.True(sawModes.Contains(PatrolMode.Search));
            Check.Equal(PatrolMode.Cruise, patrol.Mode, "gives up after searching the last-seen spot");
        }

        public void TestChasingPatrolDropsTheChaseWhenHeatIsGone()
        {
            var patrol = MakePatrol(Avenue(5), 0, PatrolMode.Chase);
            var rng = new SplitMix64(3);
            PatrolBrain.Step(patrol, new VehicleState(Avenue(8)), 0, district, ref rng, dt);
            Check.Equal(PatrolMode.Cruise, patrol.Mode);
        }

        public void TestAChasingPatrolClosesTheGap()
        {
            var patrol = MakePatrol(Avenue(3), 0, PatrolMode.Chase);
            var rng = new SplitMix64(3);
            var player = new VehicleState(Avenue(9));
            double before = (patrol.Car.Position - player.Position).Length;
            // Round 10: cruisers launch like interceptors (Patrol.Drive), so give them 2.5 s instead of 1.5 s.
            for (int n = 0; n < 150; n++) PatrolBrain.Step(patrol, player, 2, district, ref rng, dt);
            Check.Less((patrol.Car.Position - player.Position).Length, before - 250);
        }

        public void TestCruisersStayOnDrivableGround()
        {
            var pursuit = new Pursuit(district, new VehicleState(Avenue(12)), seed: 9);
            var player = new VehicleState(Avenue(12));
            for (int n = 0; n < 60 * 30; n++) pursuit.Step(ref player, dt);
            foreach (var p in pursuit.Patrols)
                Check.False(district.Tile(p.Car.Position).IsSolid(), $"patrol {p.Id} drove into a wall");
        }

        // MARK: Pursuit

        public void TestCalmDistrictHasTwoCruisers()
        {
            var pursuit = new Pursuit(district, new VehicleState(Avenue(12)), seed: 1);
            Check.Equal(2, pursuit.Patrols.Count);
            Check.True(pursuit.Patrols.All(p => p.Mode == PatrolMode.Cruise));
            foreach (var p in pursuit.Patrols)
                Check.GreaterOrEqual((p.Car.Position - Avenue(12)).Length, Pursuit.SpawnMinDistance);
        }

        public void TestHotStartSendsUnitsToThePlayer()
        {
            var start = new VehicleState(Avenue(12));
            var pursuit = new Pursuit(district, start, 55, 1);   // 3 stars
            Check.Equal(3, pursuit.Patrols.Count);
            Check.True(pursuit.Patrols.All(p => p.Mode == PatrolMode.Search && p.LastSeen == start.Position));
            Check.Equal(Pursuit.HotStartDispatch, pursuit.DispatchTime);
        }

        public void TestDispatchTracksTheLivePlayerAndHoldsTheHeat()
        {
            var player = new VehicleState(Avenue(12));
            var pursuit = new Pursuit(district, player, 35, 1);
            // The player drives off somewhere else; dispatch keeps feeding the new position.
            player.Position = district.Center(new TileCoord(2, 35));
            for (int n = 0; n < 60 * 8; n++) pursuit.Step(ref player, dt);
            Check.GreaterOrEqual(pursuit.Heat.Points, 35, "heat can't cool during a dispatch fix");
            var p0 = player.Position;
            Check.True(pursuit.Patrols.All(p => p.Mode == PatrolMode.Chase && p.LastSeen == p0));
        }

        public void TestAHotEscapeCantBeWonQuickly()
        {
            // Fastest possible cool-down from the escape's start (MissionDef.tideLineRun.startingHeat = 35,
            // inlined until missions are ported), never seen after dispatch.
            const double tideLineRunStartingHeat = 35;
            var heat = new HeatState(tideLineRunStartingHeat);
            double t = 0.0;
            while (heat.Stars > 0)
            {
                bool dispatching = t < Pursuit.HotStartDispatch;
                heat = HeatSystem.Step(heat, dt, dispatching, false, false);
                t += dt;
            }
            Check.Greater(t, 17);
        }

        public void TestGainingAStarCallsInABriefDispatch()
        {
            var player = new VehicleState(Avenue(12));
            var pursuit = new Pursuit(district, player, seed: 6);
            Check.Equal(0.0, pursuit.DispatchTime);
            pursuit.Add(HeatEvent.MissionEvent(12));
            Check.Equal(Pursuit.NewStarDispatch, pursuit.DispatchTime);
            pursuit.Step(ref player, dt);
            Check.True(pursuit.Patrols.All(p => p.Mode == PatrolMode.Chase));
        }

        public void TestMoreStarsBringMoreUnitsUpToFive()
        {
            var player = new VehicleState(Avenue(12));
            var pursuit = new Pursuit(district, player, seed: 4);
            for (int n = 0; n < 60 * 6; n++)
            {
                pursuit.Heat.Points = 95;   // hold 5 stars
                pursuit.Step(ref player, dt);
            }
            Check.Equal(Pursuit.MaxPatrols, pursuit.Patrols.Count);
        }

        public void TestStoppingNextToAChasingPatrolGetsYouBusted()
        {
            var player = new VehicleState(Avenue(12));
            var pursuit = new Pursuit(district, player, 35, 2);
            var cop = new Patrol(99, new VehicleState(Avenue(12) + new Vec2(-60, 0), 0)) { Mode = PatrolMode.Chase };
            pursuit.Patrols = new List<Patrol> { cop };
            var events = new List<PursuitEvent>();
            double t = 0.0;
            while (!pursuit.IsBusted && t < 10)
            {
                events.AddRange(pursuit.Step(ref player, dt));
                player.Velocity = Vec2.Zero;   // the player isn't moving
                t += dt;
            }
            Check.True(pursuit.IsBusted);
            Check.True(events.Contains(PursuitEvent.Busted));
            Check.Near(Pursuit.BustSeconds, t, 0.5);
        }

        public void TestDrivingAwayDrainsTheBustMeter()
        {
            var player = new VehicleState(Avenue(12));
            var pursuit = new Pursuit(district, player, 35, 2);
            var cop = new Patrol(99, new VehicleState(Avenue(12) + new Vec2(-60, 0), 0)) { Mode = PatrolMode.Chase };
            pursuit.Patrols = new List<Patrol> { cop };
            for (int n = 0; n < 60; n++)
            {
                pursuit.Step(ref player, dt);
                player.Velocity = Vec2.Zero;
            }
            Check.Greater(pursuit.BustProgress, 0.5);
            // Now it pulls away fast.
            player.Position = Avenue(20);
            for (int n = 0; n < 60; n++)
            {
                player.Velocity = new Vec2(400, 0);
                pursuit.Step(ref player, dt);
            }
            Check.Near(0, pursuit.BustProgress, 0.01);
            Check.False(pursuit.IsBusted);
        }

        public void TestRammingAPatrolAddsHeat()
        {
            var player = new VehicleState(Avenue(12), Math.PI, new Vec2(-300, 0));
            var pursuit = new Pursuit(district, player, seed: 5);
            pursuit.Patrols = new List<Patrol> { new Patrol(7, new VehicleState(Avenue(12) + new Vec2(-25, 0), 0)) };
            var events = pursuit.Step(ref player, dt);
            Check.True(events.Any(IsContact));
            Check.GreaterOrEqual(pursuit.Heat.Points, HeatRules.PatrolHit);
            Check.Equal(PatrolMode.Chase, pursuit.Patrols[0].Mode);
        }

        public void TestBeingRammedByAPatrolAddsNoHeat()
        {
            var player = new VehicleState(Avenue(12));
            var pursuit = new Pursuit(district, player, seed: 5);
            // Patrol driving into a stationary player.
            pursuit.Patrols = new List<Patrol>
            {
                new Patrol(7, new VehicleState(Avenue(12) + new Vec2(-25, 0), 0, new Vec2(300, 0))),
            };
            var events = pursuit.Step(ref player, dt);
            Check.True(events.Any(IsContact));
            Check.Equal(0.0, pursuit.Heat.Points);
        }

        public void TestChasersPinAStoppedPlayerInsteadOfRammingIt()
        {
            var player = new VehicleState(Avenue(14));
            var pursuit = new Pursuit(district, player, 35, 3);
            var cop = new Patrol(1, new VehicleState(Avenue(8), 0)) { Mode = PatrolMode.Chase };
            pursuit.Patrols = new List<Patrol> { cop };
            double hardest = 0.0;
            for (int n = 0; n < 60 * 4; n++)
            {
                if (pursuit.IsBusted) continue;
                foreach (var e in pursuit.Step(ref player, dt))
                    if (e.Kind == PursuitEventKind.PatrolContact) hardest = Math.Max(hardest, e.Impact);
                player.Velocity = Vec2.Zero;
            }
            Check.Less(hardest, 150, "a stopped player gets pinned, not rammed");
            Check.Less((pursuit.Patrols[0].Car.Position - player.Position).Length, Pursuit.BustDistance);
        }

        static bool IsContact(PursuitEvent e) => e.Kind == PursuitEventKind.PatrolContact;

        public void TestStarsChangedIsReported()
        {
            var player = new VehicleState(Avenue(12));
            var pursuit = new Pursuit(district, player, seed: 6);
            var first = pursuit.Add(HeatEvent.MissionEvent(12));
            Check.True(first.SequenceEqual(new[] { PursuitEvent.StarsChanged(0, 1) }));
            Check.Equal(0, pursuit.Add(HeatEvent.WallHit).Count);
            pursuit.Step(ref player, dt);
        }

        public void TestSafehouseWipesHeatAndEndsTheChase()
        {
            var safe = district.Zones[ZoneID.Safehouse].Rect.Center;
            var player = new VehicleState(safe);
            var pursuit = new Pursuit(district, player, 80, 8);
            var events = pursuit.Step(ref player, dt);
            Check.Equal(0, pursuit.Heat.Stars);
            Check.True(events.Contains(PursuitEvent.StarsChanged(4, 0)));
        }
    }
}
