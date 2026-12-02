using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 movement previews (Logs/shots/parkour_*.png, locomotion_turn.png): 12-frame contact sheets of the real
    /// parkour sim (NeonCore.Parkour on the city builder's climb map) posing the player's body: a running vault over a
    /// low wall, climbing a house to the roof, crossing two roofs and dropping to the street with a roll, the fists-out
    /// moves (dodge roll, vault-punch, barge, flying knee), and weighty turning (plant-and-turn, stop, turn in place).
    /// Each frame advances the scripted run until its moment (a state, a height, a time) - not keyframed.
    /// </summary>
    public static class MoveShots9
    {
        const int Cols = 4, TileW = 480, TileH = 360;
        const double M = ClimbMap.M;

        public static void Add(List<Shots.Shot> list)
        {
            list.Add(Seq("parkour_vault", 16.5f, Vault));
            list.Add(Seq("parkour_climb_house", 15.5f, ClimbHouse));
            list.Add(Seq("parkour_rooftops", 16f, Rooftops));
            list.Add(Seq("parkour_fists", 16.5f, Fists));
            list.Add(Seq("locomotion_turn", 16.5f, Turn));
        }

        static Shots.Shot Seq(string name, float hour, Func<Transform, Func<int, (Vector3, Vector3, float)>> setup)
        {
            var shot = new Shots.Shot { Name = name, Hour = hour, Frames = 12 };
            shot.Build = (root, sky) =>
            {
                shot.Frame = setup(root);
                return shot.Frame(-1);
            };
            return shot;
        }

        static Vec2 Sim(Vector3 w) => Units.ToSim(w);
        /// <summary>The Victorian rows on the hill (world_victorians looks at them).</summary>
        static readonly Vector3 Victorians = new Vector3(165f, 0f, 570f);
        static Vec2 Dir(double heading) => Vec2.Unit(heading);

        /// <summary>A rig on the shot city's climb map (ground = the shot's kerbs), its body the player's look.</summary>
        static MoveRig Rig(Transform root, Vec2 at, double heading, double feet = 0)
        {
            var map = ClimbMap.Current ?? new ClimbMap();
            map.Ground = p => Shots.GroundAt(Units.ToWorld(p));
            var view = new HumanView(HumanLook.Player(), root, true);
            var rig = new MoveRig(map, District.PortAurora, view, at, heading, feet);
            HumanView.GroundHeight = rig.Ground;
            for (int i = 0; i < 20; i++) rig.Pose(MoveRig.Step);
            return rig;
        }

        /// <summary>A low concrete wall (a planter edge) drawn and registered as a climb block.</summary>
        static void LowWall(Transform root, Vector3 centre, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "MoveShotWall";
            go.transform.SetParent(root, false);
            go.transform.position = centre + Vector3.up * size.y * 0.5f;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = Mats.Lit("m9.wall", new Color(0.66f, 0.64f, 0.6f), 0.2f);
            var min = centre - new Vector3(size.x, 0f, size.z) * 0.5f;
            var max = centre + new Vector3(size.x * 0.5f, size.y, size.z * 0.5f);
            (ClimbMap.Current ??= new ClimbMap()).AddWorldBox(min.x, centre.y, min.z, max.x, centre.y + size.y, max.z, 900);
        }

        /// <summary>Advances until `until` holds (or `limit` seconds pass) with the input `drive` gives each step.</summary>
        static void Until(MoveRig r, Func<MoveRig, bool> until, Action<MoveRig> drive, float limit = 6f)
        {
            float t0 = r.Time;
            while (!until(r) && r.Time - t0 < limit) drive(r);
        }

        static (Vector3, Vector3, float) Side(MoveRig r, Vector3 along, float dist = 6.5f, float up = 0.8f, float back = 1.2f, float fov = 42f)
        {
            var at = r.Position + Vector3.up * 1.0f;
            var side = new Vector3(along.z, 0f, -along.x);
            return (at + side * dist + Vector3.up * up - along * back, at, fov);
        }

        // ------------------------------------------------------------ a running vault

        static Func<int, (Vector3, Vector3, float)> Vault(Transform root)
        {
            var wallAt = Shots.Plaza + new Vector3(-2f, 0f, -3f);
            wallAt.y = Shots.GroundAt(wallAt);
            LowWall(root, wallAt, new Vector3(0.45f, 1.0f, 5f));
            var r = Rig(root, Sim(wallAt + new Vector3(-11f, 0f, 0f)), 0);
            var east = new Vec2(1, 0);
            bool jumped = false;
            void Run(MoveRig x) { bool j = !jumped && x.X > Sim(wallAt).X / M - 2.4f; if (j) jumped = true; x.Tick(east, j); }
            Func<MoveRig, bool>[] at =
            {
                x => x.Time > 0.8f,
                x => x.Time > 1.15f,
                x => x.Body.State == MoveState.Vault,
                x => x.Body.State == MoveState.Vault && x.Body.Phase > 0.25,
                x => x.Body.State == MoveState.Vault && x.Body.Phase > 0.42,
                x => x.Body.State == MoveState.Vault && x.Body.Phase > 0.58,
                x => x.Body.State == MoveState.Vault && x.Body.Phase > 0.72,
                x => x.Body.State == MoveState.Vault && x.Body.Phase > 0.86,
                x => x.Body.Vaults > 0 && x.Body.State != MoveState.Vault,
                x => x.Body.Vaults > 0 && x.Time > 0.15f + Landed,
                x => x.Body.Vaults > 0 && x.Time > 0.35f + Landed,
                x => x.Body.Vaults > 0 && x.Time > 0.6f + Landed,
            };
            return i =>
            {
                if (i >= 0)
                {
                    Until(r, at[i], Run, 4f);
                    if (i == 8) Landed = r.Time;
                }
                return Side(r, Vector3.right, 5.6f, 0.4f, 0.6f, 44f);
            };
        }

        static float Landed;

        // ------------------------------------------------------------ up a house to the roof

        static Func<int, (Vector3, Vector3, float)> ClimbHouse(Transform root)
        {
            var map = ClimbMap.Current ?? new ClimbMap();
            map.Ground = p => Shots.GroundAt(Units.ToWorld(p));
            // A row house (a narrow front) by the Victorians; any building front if there is none.
            if (!ClimbSpots.Wall(map, District.PortAurora, 6.5, 13.5, Sim(Victorians), 2.4, out var start, out var heading, out _, maxFace: 12.5))
                ClimbSpots.Wall(map, District.PortAurora, 4.5, 20, Sim(Shots.Plaza), 2.4, out start, out heading, out _);
            var baseEye = Units.ToWorld(start, Shots.GroundAt(Units.ToWorld(start)));
            var r = Rig(root, start, heading);
            var toWall = Dir(heading);
            var n = new Vector3(-(float)toWall.X, 0f, -(float)toWall.Y);
            var right = new Vector3(-n.z, 0f, n.x);
            float t0 = 0f;
            bool pressed = false;
            void Climb(MoveRig x)
            {
                bool j = !pressed;
                pressed = true;
                var st = x.Body.State;
                // Shimmy right for a moment on the ledge, then pull up; on the roof walk on in.
                Vec2 stick = toWall;
                if (st == MoveState.Hang && x.Time - t0 < 0.7f) stick = new Vec2(right.x, right.z);
                x.Tick(stick, j);
                if (st != MoveState.Hang && x.Body.State == MoveState.Hang) t0 = x.Time;
            }
            Func<MoveRig, bool>[] at =
            {
                x => x.Time > 0.05f,
                x => x.Body.State == MoveState.Climb && x.Time > 0.3f,
                x => x.Body.Height > 1.6,
                x => x.Body.Height > 3.2,
                x => x.Body.Height > 4.6 || x.Body.State == MoveState.Hang,
                x => x.Body.State == MoveState.Hang && x.Time - t0 > 0.15f,
                x => x.Body.State == MoveState.Hang && x.Time - t0 > 0.55f || x.Body.State == MoveState.PullUp,
                x => x.Body.State == MoveState.PullUp && x.Body.Phase > 0.3,
                x => x.Body.State == MoveState.PullUp && x.Body.Phase > 0.62,
                x => x.Body.PullUps > 0 && x.Body.State == MoveState.Ground,
                x => x.Body.PullUps > 0 && x.Body.State == MoveState.Ground && x.Time - t0 > 2.4f,
                x => x.Body.PullUps > 0 && x.Time - t0 > 3.3f,
            };
            return i =>
            {
                if (i >= 0) Until(r, at[i], Climb, 12f);
                // From across the pavement, rising with the climber (a little above on the roof).
                var focus = r.Position + Vector3.up * 1.0f;
                float h = Mathf.Max(0f, r.Position.y - baseEye.y);
                var eye = baseEye + n * 7.5f + right * 3.5f + Vector3.up * (1.7f + 0.9f * h);
                return (eye, focus, 50f);
            };
        }

        // ------------------------------------------------------------ two roofs and a rolled drop

        static Func<int, (Vector3, Vector3, float)> Rooftops(Transform root)
        {
            var map = ClimbMap.Current ?? new ClimbMap();
            map.Ground = p => Shots.GroundAt(Units.ToWorld(p));
            // Flat roofs (above the pitched bungalows) with a real gap; row houses side by side if there is none.
            bool found = ClimbSpots.RoofGap(map, 7.5, 14, 1.0, 3.4, Sim(Victorians), out var start, out var heading, out int a, out int b)
                      || ClimbSpots.RoofGap(map, 7.5, 14, 0.15, 1.0, Sim(Victorians), out start, out heading, out a, out b);
            double top = found ? map[a].Top : 0;
            var r = Rig(root, start, heading, top + 0.1);
            var d = Dir(heading);
            var along = new Vector3((float)d.X, 0f, (float)d.Y);
            double edgeA = found ? (heading == 0 ? map[a].Area.MaxX : map[a].Area.MaxY) / M : 0;
            bool jumpedA = false, rolled = false;
            float landT = 0f;
            void Run(MoveRig x)
            {
                double pos = heading == 0 ? x.X : x.Z;
                bool j = false;
                if (!jumpedA && pos > edgeA - 1.0) { j = true; jumpedA = true; }
                // Off B's far edge: JUMP just before the feet touch (the roll).
                if (jumpedA && !rolled && x.Body.State == MoveState.Air && x.Body.Peak - x.Body.Height > 3 && x.Body.Height - x.Body.Map.SurfaceAt(x.State.Position, x.Body.Height, 0.05) < 0.8) { j = true; rolled = true; }
                bool was = x.Body.State == MoveState.Air;
                x.Tick(d, j, sprint: true);
                if (was && x.Body.State != MoveState.Air) landT = x.Time;
            }
            Func<MoveRig, bool>[] at =
            {
                x => x.Time > 0.4f,
                x => x.Body.Jumps > 0,
                x => x.Body.Jumps > 0 && x.Body.Vz < 0.5,
                x => x.Body.RoofsCrossed >= 2 || x.Body.Jumps > 0 && x.Body.State != MoveState.Air,
                x => x.Time - landT > 0.4f,
                x => x.Body.State == MoveState.Air && x.Body.Peak - x.Body.Height > 0.5,
                x => x.Body.State == MoveState.Air && x.Body.Peak - x.Body.Height > 3,
                x => x.Body.State != MoveState.Air && x.Time - landT < 0.2f && x.Body.Rolls + x.Body.Stumbles > 0,
                x => x.Body.Phase > 0.35,
                x => x.Body.Phase > 0.6,
                x => x.Body.State == MoveState.Ground && x.Body.Height < 1,
                x => x.Time - landT > 1.4f,
            };
            return i =>
            {
                if (i >= 0) Until(r, at[i], Run, 6f);
                var focus = r.Position + Vector3.up * 0.9f;
                var side = new Vector3(along.z, 0f, -along.x);
                var eye = focus + side * 7.5f + Vector3.up * 2.4f - along * 2.5f;
                return (eye, focus, 50f);
            };
        }

        // ------------------------------------------------------------ fists out: dodge roll, vault-punch, barge, knee

        static Func<int, (Vector3, Vector3, float)> Fists(Transform root)
        {
            var wallAt = Shots.Plaza + new Vector3(-1f, 0f, -3f);
            wallAt.y = Shots.GroundAt(wallAt);
            LowWall(root, wallAt, new Vector3(0.45f, 0.95f, 5f));
            var target = new HumanView(HumanLook.Random(9031), root, true);
            var tAt = wallAt + new Vector3(2.6f, 0f, 0.3f);
            tAt.y = Shots.GroundAt(tAt);
            for (int k = 0; k < 20; k++) target.Pose(tAt, -90f, 0f, HumanMotion.Stand, MoveRig.Step);
            var r = Rig(root, Sim(wallAt + new Vector3(-9f, 0f, 0f)), 0);
            r.Body.FistsUp = true;
            var east = new Vec2(1, 0);
            bool dodged = false, vaulted = false, kneed = false;
            float phaseT = 0f;
            void Drive(MoveRig x)
            {
                x.Body.FistsUp = true;
                Vec2 stick = east;
                bool j = false;
                float t = x.Time;
                if (t < 0.6f) stick = new Vec2(0.5, 0.45);                       // squared up, strafing
                else if (!dodged) { stick = new Vec2(0, -1); j = true; dodged = true; }   // a dodge roll to the side
                else if (x.Body.State == MoveState.DodgeRoll) stick = new Vec2(0, -1);
                else if (!vaulted && x.X > Sim(wallAt).X / M - 2.3f) { j = true; vaulted = true; }
                else if (vaulted && x.Body.Vaults > 0 && x.Body.State == MoveState.Ground && x.Body.PendingStrike == 0 && !kneed && x.Time - phaseT > 0.5f)
                {
                    // Up and a flying knee.
                    j = true; kneed = true; phaseT = x.Time;
                }
                if (kneed && x.Body.State == MoveState.Air && x.Body.PendingStrike == 0) x.Body.PendingStrike = 2;
                x.Tick(stick, j, sprint: vaulted && !kneed);
                if (vaulted && x.Body.State == MoveState.Ground && x.Body.Vaults > 0 && phaseT == 0f) phaseT = x.Time;
                for (int k = 0; k < 1; k++) target.Pose(tAt, -90f, 0f, HumanMotion.Stand, MoveRig.Step);
            }
            Func<MoveRig, bool>[] at =
            {
                x => x.Time > 0.3f,
                x => x.Body.State == MoveState.DodgeRoll && x.Body.Phase > 0.15,
                x => x.Body.State == MoveState.DodgeRoll && x.Body.Phase > 0.45,
                x => x.Body.DodgeRolls > 0 && x.Body.State == MoveState.Ground && x.Time > 1.4f,
                x => x.Body.State == MoveState.Vault && x.Body.Phase > 0.3,
                x => x.Body.State == MoveState.Vault && x.Body.Phase > 0.6,
                x => x.Body.State == MoveState.Vault && x.Body.Phase > 0.8,
                x => x.Body.Vaults > 0 && x.Body.State == MoveState.Ground,
                x => x.Body.Vaults > 0 && x.Time - phaseT > 0.25f && phaseT > 0f,
                x => kneed && x.Body.State == MoveState.Air,
                x => kneed && x.Body.State == MoveState.Air && x.Body.Vz < 1.5,
                x => kneed && x.Body.State != MoveState.Air,
            };
            return i =>
            {
                if (i >= 0) Until(r, at[i], Drive, 4f);
                return Side(r, Vector3.right, 6f, 0.5f, 0.2f, 46f);
            };
        }

        // ------------------------------------------------------------ plant-and-turn, stop, turn in place

        static Func<int, (Vector3, Vector3, float)> Turn(Transform root)
        {
            var from = Shots.Plaza + new Vector3(-12f, 0f, -2f);
            var r = Rig(root, Sim(from), 0);
            var east = new Vec2(1, 0); var west = new Vec2(-1, 0); var north = new Vec2(0, 1);
            int stage = 0;
            float stageT = 0f;
            void Drive(MoveRig x)
            {
                Vec2 stick = Vec2.Zero;
                bool sprint = false;
                switch (stage)
                {
                    case 0: stick = east; sprint = true; if (x.Body.Speed > 8.8) { stage = 1; stageT = x.Time; } break;
                    case 1: stick = west; sprint = true; if (x.Body.PlantTurns > 0 && x.Body.State == MoveState.Ground && x.Time - stageT > 0.7f) { stage = 2; stageT = x.Time; } break;
                    case 2: stick = Vec2.Zero; if (x.Body.Speed < 0.05 && x.Time - stageT > 0.8f) { stage = 3; stageT = x.Time; } break;
                    case 3: stick = north * 0.35; if (x.Body.State == MoveState.Ground && x.Body.TurnsInPlace > 0 && x.Time - stageT > 0.6f) { stage = 4; stageT = x.Time; } break;
                    default: stick = north * 0.35; break;
                }
                x.Tick(stick, false, sprint);
            }
            Func<MoveRig, bool>[] at =
            {
                x => x.Time > 0.4f,
                x => x.Body.Speed > 7.5,
                x => stage == 1,
                x => x.Body.State == MoveState.PlantTurn && x.Body.Phase > 0.35,
                x => x.Body.State == MoveState.PlantTurn && x.Body.Phase > 0.8,
                x => stage == 1 && x.Time - stageT > 0.6f,
                x => stage == 2 && x.Time - stageT > 0.3f,
                x => stage == 2 && x.Time - stageT > 0.75f,
                x => stage == 3 && x.Body.State == MoveState.TurnInPlace,
                x => stage == 3 && x.Time - stageT > 0.18f,
                x => stage >= 3 && x.Time - stageT > 0.4f,
                x => stage == 4 && x.Time - stageT > 0.6f,
            };
            return i =>
            {
                if (i >= 0) Until(r, at[i], Drive, 5f);
                var focus = r.Position + Vector3.up * 0.95f;
                return (focus + new Vector3(1.5f, 1.4f, -7.5f), focus, 42f);
            };
        }
    }
}
