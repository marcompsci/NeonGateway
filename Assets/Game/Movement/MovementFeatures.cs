using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 movement (phases 13-16) in the game. Bootstrap.cs calls four hooks: InitMovement at boot (the JUMP
    /// button, the feet's ground on roofs), EnableMovement9 for each new city (the builders' climb map, the kerbs and
    /// hills as its ground), MovementInput at the start of each sim step (JUMP from the touch button, the controller
    /// or the space bar; a punch in the air becomes a flying knee), and MovementPose while the player is on foot
    /// (height, the parkour pose, the camera on climbs, landing shakes, idle fidgets, the button's label).
    /// </summary>
    public sealed partial class Bootstrap
    {
        /// <summary>Scripted input (the smoke test): press JUMP on the next step, hold fists up.</summary>
        public bool ScriptJump, ScriptFists;
        /// <summary>The fight code's guard: the body moves fists-up while it is set.</summary>
        public bool CombatStance;
        public Parkour Moves => City?.Moves;
        public int ParkourFrames => player?.Animator?.ParkourFrames ?? 0;

        Func<Vector3, float> groundBase;
        Func<Vec2, double> climbGround;
        bool jumpHeldLast;
        int jumpPressesSeen, bargesSeen;
        float idleClock, idleNext = 4f, bargeT, camPitch, camDist, camLift;
        int idleIndex;
        double landingSeen = -9;
        static readonly IdleActivity[] Fidgets = { IdleActivity.LookAround, IdleActivity.HandsInPockets, IdleActivity.None, IdleActivity.ArmsFolded, IdleActivity.LookAround, IdleActivity.None };

        /// <summary>At boot (after the animation hooks): feet find roofs near the player, the JUMP button counts taps.</summary>
        void InitMovement()
        {
            groundBase = HumanView.GroundHeight;
            HumanView.GroundHeight = MoveGround;
            jumpPressesSeen = Controls.JumpPresses;
        }

        /// <summary>Each new city: the round-9 body on the climb map the city builder filled.</summary>
        void EnableMovement9()
        {
            var map = ClimbMap.Current;
            if (map != null) map.Ground = climbGround ??= ClimbGround;
            City.EnableMovement(map);
            bargesSeen = City.Barges;
        }

        /// <summary>The ground (metres) under a sim point for the climb map: kerbs, building pads and the canyon road.</summary>
        double ClimbGround(Vec2 p)
        {
            var d = City?.District;
            float kerb = 0f;
            if (d != null)
            {
                var k = d.Tile(p);
                if (k == TileKind.Sidewalk || k == TileKind.Plaza || k == TileKind.Building) kerb = CityBuilder.Kerb;
            }
            return kerb + WorldGround.HeightSim(p);
        }

        /// <summary>The feet's ground: the street's, or a roof/wall top the player is up on (near the player only).</summary>
        float MoveGround(Vector3 w)
        {
            float g = groundBase != null ? groundBase(w) : 0f;
            var mv = City?.Moves;
            if (mv == null || player == null || !City.IsOnFoot || mv.Height < 0.6) return g;
            var at = player.Root.transform.position;
            float dx = w.x - at.x, dz = w.z - at.z;
            if (dx * dx + dz * dz > 6.25f) return g;
            return Mathf.Max(g, (float)mv.Map.SurfaceAt(Units.ToSim(w), mv.Height + 0.35, 0.7));
        }

        /// <summary>Start of each sim step: JUMP held and pressed (sticky until the body reads it), the stance, knees.</summary>
        void MovementInput()
        {
            if (City?.Moves == null) return;
            if (!City.IsOnFoot && player?.Animator != null && player.Animator.Parkour.Move != ParkourMove.None) MovementOffFoot();
            // No getting into a car from up a wall or a roof.
            if (City.IsOnFoot && (City.Moves.Elevated || City.Moves.State != MoveState.Ground)) wantEnterExit = false;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool live = State == Mode.Playing && !Frozen && City.IsOnFoot;
            bool held = live && (Controls.JumpHeld || Pad.Jump || kb != null && kb.spaceKey.isPressed);
            int presses = Controls.JumpPresses;
            bool pressed = held && !jumpHeldLast || live && presses != jumpPressesSeen;
            jumpPressesSeen = presses;
            jumpHeldLast = held;
            City.MoveIn.Jump = held;
            if (pressed || ScriptJump) City.MoveIn.JumpPressed = true;
            ScriptJump = false;
            City.MoveStance = ScriptFists || CombatStance;
            // A punch while airborne or hanging is a flying knee (the body throws it on landing).
            if (wantStrike != null && live && City.QueueAirStrike()) wantStrike = null;
        }

        /// <summary>While on foot: the root's height and the parkour pose; returns where the root goes.</summary>
        Vector3 MovementPose(Vector3 pos, float dt)
        {
            var mv = City.Moves;
            if (mv == null || player == null) return pos;
            var anim = player.Animator;
            if (City.Barges != bargesSeen) { bargesSeen = City.Barges; bargeT = 0.4f; }
            bargeT = Mathf.Max(0f, bargeT - dt);
            var pose = MovePoser.Pose(mv, City.Foot, ref pos, out float lift, bargeT > 0f ? 1f : 0f);
            if (lift > 0.01f) { pos.y -= lift; player.AirLift += lift; }   // the shadow stays on the ground under a jump
            if (anim != null) anim.Parkour = pose;

            // Idle fidgets after standing a while (look round, hands in pockets, arms folded).
            if (anim != null)
            {
                bool still = mv.State == MoveState.Ground && mv.Speed < 0.1 && !mv.FistsUp && pose.Move == ParkourMove.None;
                if (!still) { idleClock = 0f; idleNext = 4f; idleIndex = 0; if (anim.Idle != IdleActivity.None) anim.Idle = IdleActivity.None; }
                else
                {
                    idleClock += dt;
                    if (idleClock > idleNext)
                    {
                        anim.Idle = Fidgets[idleIndex % Fidgets.Length];
                        idleIndex++;
                        idleNext = idleClock + 5f + 3f * Mathf.PerlinNoise(idleClock * 0.37f, 2.1f);
                    }
                }
            }

            // The camera: back and lower on a wall to see what's above; up and back on a roof to see the gaps.
            var st = mv.State;
            bool onWall = st == MoveState.Climb || st == MoveState.Hang || st == MoveState.WallRun || st == MoveState.PullUp;
            float wantPitch = onWall ? -7f : mv.Elevated ? 5f : 0f;
            float wantDist = onWall ? 1.6f : mv.Elevated ? 0.9f : 0f;
            float wantLift = onWall ? 0.5f : mv.Elevated ? 0.4f : 0f;
            float k = 1f - Mathf.Exp(-dt * 3f);
            camPitch += (wantPitch - camPitch) * k;
            camDist += (wantDist - camDist) * k;
            camLift += (wantLift - camLift) * k;
            ChaseCamera.FootPitchBias = camPitch;
            ChaseCamera.FootDistBias = camDist;
            ChaseCamera.FootLiftBias = camLift;

            // A hard landing shakes the camera.
            if (mv.LastLandingAt != landingSeen)
            {
                landingSeen = mv.LastLandingAt;
                if (mv.LastLanding == LandingKind.Stumble) { Camera.Impact(Mathf.Clamp((float)mv.LastDrop / 10f, 0.25f, 0.8f)); Haptics.Impact(Mathf.Clamp01((float)mv.LastDrop / 8f)); }
                else if (mv.LastLanding == LandingKind.Roll) Camera.Impact(0.12f);
            }
            Controls.SetJumpLabel(MovePoser.Label(mv.Hint));
            return pos;
        }

        /// <summary>Leaving the street (a car, the title): the camera's climb framing goes.</summary>
        void MovementOffFoot()
        {
            ChaseCamera.FootPitchBias = ChaseCamera.FootDistBias = ChaseCamera.FootLiftBias = 0f;
            camPitch = camDist = camLift = 0f;
            if (player?.Animator != null) player.Animator.Parkour = default;
        }
    }
}
