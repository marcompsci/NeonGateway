using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 movement: a parkour body (NeonCore.Parkour) driving a HumanView outside the game loop - the preview
    /// renders step it at 60 Hz with scripted input and pose it exactly as the game does (MovePoser).
    /// </summary>
    public sealed class MoveRig
    {
        public const float Step = 1f / 60f;
        public readonly Parkour Body;
        public readonly HumanView View;
        public VehicleState State;
        public double Stamina = 1;
        public float Time;
        public float BargeT;
        /// <summary>Strikes the moves threw (the game's city throws them; here they're counted).</summary>
        public int Strikes;
        readonly ClimbMap map;
        readonly System.Func<Vector3, float> baseGround;

        public MoveRig(ClimbMap map, District d, HumanView view, Vec2 at, double heading, double feet = 0)
        {
            this.map = map;
            Body = new Parkour(map, d);
            View = view;
            State = new VehicleState(at, heading);
            Body.Reset(at, feet);
            baseGround = HumanView.GroundHeight;
            view.SmoothYaw = true;
        }

        /// <summary>The ground for the body's feet: the street's, or the roof it stands on.</summary>
        public float Ground(Vector3 w)
        {
            float g = baseGround != null ? baseGround(w) : 0f;
            if (Body.Height < 0.6) return g;
            var at = View.Root.transform.position;
            float dx = w.x - at.x, dz = w.z - at.z;
            if (dx * dx + dz * dz > 6.25f) return g;
            return Mathf.Max(g, (float)map.SurfaceAt(Units.ToSim(w), Body.Height + 0.35, 0.7));
        }

        public Vector3 Position => View.DrawnPosition;
        public float X => (float)(State.Position.X / ClimbMap.M);
        public float Z => (float)(State.Position.Y / ClimbMap.M);

        /// <summary>One sim step with this input, then the pose.</summary>
        public void Tick(Vec2 stick, bool jump = false, bool sprint = false, bool held = false)
        {
            var input = new MoveInput { Stick = stick, JumpPressed = jump, Jump = jump || held, Sprint = sprint };
            Body.Step(ref State, input, Step, ref Stamina);
            if (Body.PendingStrike == 1 || Body.PendingStrike == 3) { Strikes++; Body.PendingStrike = 0; }
            Time += Step;
            BargeT = Mathf.Max(0f, BargeT - Step);
            Pose(Step);
        }

        public void Pose(float dt)
        {
            var pos = Units.ToWorld(State.Position, 0f);
            var pose = MovePoser.Pose(Body, State, ref pos, out float lift, BargeT > 0f ? 1f : 0f);
            View.AirLift = 0f;
            if (lift > 0.01f) { pos.y -= lift; View.AirLift = lift; }
            View.Animator.Parkour = pose;
            float speed = (float)(State.Speed / ClimbMap.M);
            View.Pose(pos, Units.Yaw(State.Heading), speed, MovePoser.Motion(Body, speed), dt);
        }
    }
}
