using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 movement: turns the sim's parkour body (NeonCore.Parkour) into what the 3D body shows - where the root
    /// goes (the feet height; a little closer to the wall while climbing; the shadow left on the ground under a jump),
    /// and the animator's ParkourPose (the move, its phase, the hands' ledge points). Shared by the game and the
    /// preview renders, so both pose the same way. No allocation.
    /// </summary>
    public static class MovePoser
    {
        /// <summary>How far the climbing body sits in from the sim's contact point (m): hands and feet reach the wall.</summary>
        public const float WallIn = 0.3f;

        static float S01(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3f - 2f * x); }

        /// <summary>The animator input for this frame; `pos` comes in at the sim position (any y) and leaves where the
        /// root goes; `lift` is how far the body is above the ground under it (for the shadow).</summary>
        public static ParkourPose Pose(Parkour mv, VehicleState foot, ref Vector3 pos, out float lift, float bargeT = 0f)
        {
            var p = new ParkourPose();
            lift = 0f;
            if (mv == null) return p;
            float h = (float)mv.Height;
            var n = new Vector3((float)mv.Normal.X, 0f, (float)mv.Normal.Y);
            float t = (float)mv.T, dur = (float)mv.Duration, app = (float)mv.MoveApproach;
            float after = dur > app ? Mathf.Clamp01((t - app) / (dur - app)) : (float)mv.Phase;
            p.Approach = t < app ? app - t : 0f;
            p.Fists = mv.FistsUp ? 1f : 0f;
            p.HandL = Units.ToWorld(mv.HandPoint(0), (float)mv.Top);
            p.HandR = Units.ToWorld(mv.HandPoint(1), (float)mv.Top);
            pos.y = h;
            switch (mv.State)
            {
                case MoveState.Ground:
                case MoveState.TurnInPlace:
                {
                    double since = mv.Clock - mv.LastLandingAt;
                    if (mv.LastLanding == LandingKind.Soft && since < 0.28 && mv.LastDrop > 0.6)
                    {
                        p.Move = ParkourMove.Land;
                        p.U = (float)(since / 0.28);
                        p.Impact = Mathf.Clamp01((float)mv.LastDrop / 2.2f);
                    }
                    if (bargeT > 0f || mv.FistsUp && mv.Gear == MoveGear.Sprint) p.Barge = Mathf.Max(bargeT, mv.FistsUp && mv.Gear == MoveGear.Sprint ? 0.55f : 0f);
                    break;
                }
                case MoveState.PlantTurn:
                    p.Move = ParkourMove.PlantTurn; p.U = (float)mv.Phase; break;
                case MoveState.Vault:
                {
                    p.Move = mv.FenceHop ? ParkourMove.FenceHop : ParkourMove.Vault;
                    p.U = after;
                    p.OneHand = !mv.FenceHop;
                    p.HandW = 1f;
                    // The plant is on the obstacle's top, just past its near edge.
                    var edge = Units.ToWorld(mv.Edge, (float)mv.Top);
                    var right = new Vector3(-n.z, 0f, n.x);
                    var into = -n * 0.12f;
                    p.HandR = edge + into + right * (mv.FenceHop ? 0.22f : 0.05f);
                    p.HandL = edge + into - right * 0.22f;
                    float under = (float)mv.Map.SurfaceAt(foot.Position, mv.Height + 0.02, 0.02);
                    lift = Mathf.Max(0f, h - under);
                    break;
                }
                case MoveState.Mantle:
                    p.Move = ParkourMove.Mantle; p.U = after; p.HandW = 1f;
                    pos -= n * (WallIn * (1f - S01(0.5f, 1f, after)) * (p.Approach > 0f ? 1f - Mathf.Clamp01(p.Approach / 0.25f) : 1f));
                    break;
                case MoveState.PullUp:
                    p.Move = ParkourMove.PullUp; p.U = after; p.HandW = 1f; break;
                case MoveState.WallRun:
                    p.Move = ParkourMove.WallRun; p.U = after;
                    p.HandW = mv.Top - mv.Height < 3.9 ? 1f : 0f;
                    pos -= n * (WallIn * (p.Approach > 0f ? 1f - Mathf.Clamp01(p.Approach / 0.2f) : 1f));
                    break;
                case MoveState.Climb:
                    p.Move = ParkourMove.Climb; p.Cycle = (float)mv.Climbed;
                    pos -= n * (WallIn * (p.Approach > 0f ? 1f - Mathf.Clamp01(p.Approach / 0.3f) : 1f));
                    break;
                case MoveState.Hang:
                    p.Move = ParkourMove.Hang; p.Cycle = (float)mv.Climbed; p.Side = (float)mv.Shimmy; p.HandW = 1f;
                    // The leading hand reaches along the ledge while shimmying.
                    if (mv.Shimmy != 0)
                    {
                        var along = new Vector3(-n.z, 0f, n.x) * (float)mv.Shimmy;
                        float reach = 0.12f * (0.5f + 0.5f * Mathf.Sin(p.Cycle / 0.3f * Mathf.PI));
                        if (mv.Shimmy > 0) p.HandR += along * reach; else p.HandL -= along * -reach;
                    }
                    break;
                case MoveState.Air:
                {
                    p.Move = mv.PendingStrike == 2 ? ParkourMove.Knee : ParkourMove.Air;
                    p.Vz = (float)mv.Vz;
                    p.Fall = (float)(mv.Peak - mv.Height);
                    float under = (float)mv.Map.SurfaceAt(foot.Position, mv.Height + 0.02, 0.02);
                    lift = Mathf.Max(0f, h - under);
                    break;
                }
                case MoveState.Roll:
                    p.Move = ParkourMove.Roll; p.U = (float)mv.Phase; break;
                case MoveState.DodgeRoll:
                {
                    p.Move = ParkourMove.DodgeRoll; p.U = (float)mv.Phase;
                    var d = mv.MoveDir;
                    p.Psi = Mathf.DeltaAngle(Units.Yaw(foot.Heading), Units.Yaw(System.Math.Atan2(d.Y, d.X)));
                    break;
                }
                case MoveState.Stumble:
                    p.Move = ParkourMove.Stumble; p.U = (float)mv.Phase; break;
                case MoveState.Slide:
                    p.Move = ParkourMove.Slide; p.U = Mathf.Clamp01((float)(mv.T / System.Math.Max(0.7, mv.Duration))); break;
                case MoveState.Swim:
                    p.Move = ParkourMove.Swim; p.Cycle = (float)mv.Clock;
                    pos.y = BoatView.WaterLevel - 0.1f;
                    break;
            }
            return p;
        }

        /// <summary>The JUMP button's word for what it would do.</summary>
        public static string Label(MoveHint h)
        {
            switch (h)
            {
                case MoveHint.Vault: return "VAULT";
                case MoveHint.Climb:
                case MoveHint.Mantle: return "CLIMB";
                case MoveHint.Slide: return "SLIDE";
                case MoveHint.PullUp: return "PULL UP";
                case MoveHint.Roll: return "ROLL";
                case MoveHint.Swim: return "SWIM";
                default: return "JUMP";
            }
        }

        /// <summary>The motion the locomotion layer runs under a move (none of it shows while the move holds).</summary>
        public static HumanMotion Motion(Parkour mv, float speed)
        {
            if (mv == null) return speed > 2.6f ? HumanMotion.Run : speed > 0.2f ? HumanMotion.Walk : HumanMotion.Stand;
            switch (mv.State)
            {
                case MoveState.Climb:
                case MoveState.Hang:
                case MoveState.Mantle:
                case MoveState.PullUp:
                case MoveState.WallRun:
                    return HumanMotion.Stand;
                default:
                    return speed > 2.6f ? HumanMotion.Run : speed > 0.2f ? HumanMotion.Walk : HumanMotion.Stand;
            }
        }
    }
}
