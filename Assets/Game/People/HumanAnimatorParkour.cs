using UnityEngine;

namespace NeonGateway
{
    /// <summary>Round 9 movement: the parkour moves the animator can pose (the sim's MoveState, mapped by the game).</summary>
    public enum ParkourMove : byte
    {
        None, Vault, FenceHop, Mantle, PullUp, WallRun, Climb, Hang, Air, Knee, Roll, DodgeRoll, Stumble, Slide, Swim, PlantTurn, Land,
    }

    /// <summary>One frame's parkour input for the animator (set by the game before Pose).</summary>
    public struct ParkourPose
    {
        public ParkourMove Move;
        /// <summary>Phase through the move 0..1 (open-ended moves use Cycle instead).</summary>
        public float U;
        /// <summary>Seconds into the move's approach still to go (blends the reach in), 0 once at the wall.</summary>
        public float Approach;
        /// <summary>World ledge points for the hands and how much they hold them (0..1).</summary>
        public Vector3 HandL, HandR;
        public float HandW;
        /// <summary>One hand only (the right, a speed vault).</summary>
        public bool OneHand;
        /// <summary>Climb / shimmy / swim cycle (metres climbed, metres shimmied, seconds swum) and the shimmy direction.</summary>
        public float Cycle, Side;
        /// <summary>Vertical speed (m/s) in the air, and the drop so far (m).</summary>
        public float Vz, Fall;
        /// <summary>Fists up (combat stance): punches out of a vault, a guard in the air.</summary>
        public float Fists;
        /// <summary>A roll's direction relative to the body (degrees about up), for dodge rolls.</summary>
        public float Psi;
        /// <summary>A shoulder barge (0..1) on top of whatever else.</summary>
        public float Barge;
        /// <summary>How hard the last landing was (0..1), for the soft-landing dip.</summary>
        public float Impact;
    }

    /// <summary>
    /// Round 9 (phases 14-16): parkour poses in the same procedural style as the falls and get-ups (key poses,
    /// two-bone IK), driven by the sim's move phase: speed and fence vaults with a hand planted on the obstacle,
    /// mantles and pull-ups with both hands on the ledge, a wall run, climbing with hands and feet on the wall,
    /// hanging and shimmying, jumping, falling and a flying knee, landing rolls, dodge rolls, a hard landing, a
    /// slide, swimming, plant-and-turn and a soft landing dip. Moves cross-fade (0.12 s) into each other and into and
    /// out of locomotion, so stance and parkour hand over without pops; while a move holds, the feet are planted
    /// under the body, so locomotion resumes from where the body is.
    /// </summary>
    public sealed partial class HumanAnimator
    {
        /// <summary>The parkour move to show (the game sets it every frame; None fades back to locomotion).</summary>
        public ParkourPose Parkour;
        /// <summary>How much of the body the parkour layer has (0..1).</summary>
        public float ParkourWeight => parkW;
        public int ParkourFrames { get; private set; }

        float parkW, switchT = 1f;
        ParkourMove shownMove;
        Key lastKey, fromKey;
        Vector3 lastHandL, lastHandR, fromHandL, fromHandR;
        float lastHandW, fromHandW, lastPsi;
        bool haveLast;

        static Key K(Vector3 hips, float pitch, float spine, Vector3 fl, Vector3 fr, Vector3 hl, Vector3 hr, float curl = 0.4f)
        {
            return new Key
            {
                Hips = hips, HipsPitch = pitch, Spine = spine, FootL = fl, FootR = fr,
                KneeL = new Vector3(-0.15f, 0f, 1f), KneeR = new Vector3(0.15f, 0f, 1f), FootFlat = 1f,
                HandL = hl, HandR = hr, ElbowL = new Vector3(-0.6f, 0f, -1f), ElbowR = new Vector3(0.6f, 0f, -1f), Curl = curl,
            };
        }

        // ---- vault: plant, legs swing over to the left, land running
        static readonly Key KVault0 = new Key
        {
            Hips = new Vector3(0f, 0.86f, 0.06f), HipsPitch = 30f, Spine = 18f, Chest = 8f, Head = -12f,
            FootL = new Vector3(-0.13f, 0.1f, -0.05f), FootR = new Vector3(0.14f, 0.24f, -0.38f), FootPitchR = 30f, FootFlat = 0.5f,
            KneeL = new Vector3(-0.1f, 0f, 1f), KneeR = new Vector3(0.1f, 0f, 1f),
            HandL = new Vector3(-0.5f, 1.0f, 0.2f), HandR = new Vector3(0.2f, 0.75f, 0.55f),
            ElbowL = new Vector3(-1f, 0f, -0.3f), ElbowR = new Vector3(1f, -0.3f, -0.6f), Curl = 0.3f,
        };
        // Over the top: weight on the planted right hand, hips low over the obstacle, knees tucked and swung left.
        static readonly Key KVault1 = new Key
        {
            Hips = new Vector3(0.1f, 0.56f, 0.04f), HipsPitch = 26f, HipsRoll = 20f, HipsYaw = -22f, Spine = 16f, SpineRoll = -10f, Chest = 6f, Head = -6f,
            FootL = new Vector3(-0.5f, 0.42f, 0.28f), FootR = new Vector3(-0.32f, 0.5f, 0.02f), FootPitchL = -10f, FootFlat = 0f,
            KneeL = new Vector3(-1f, 0.4f, 0.6f), KneeR = new Vector3(-0.8f, 0.5f, 0.8f),
            HandL = new Vector3(-0.66f, 1.0f, 0.2f), HandR = new Vector3(0.22f, 0.25f, 0.08f),
            ElbowL = new Vector3(-1f, -0.3f, 0f), ElbowR = new Vector3(1f, 0f, -0.5f), Curl = 0.3f,
        };
        static readonly Key KVault2 = new Key
        {
            Hips = new Vector3(0f, 0.86f, 0.02f), HipsPitch = 14f, Spine = 8f,
            FootL = new Vector3(-0.12f, 0.1f, 0.25f), FootR = new Vector3(0.16f, 0.3f, -0.38f), FootPitchR = 35f, FootFlat = 0.6f,
            KneeL = new Vector3(-0.1f, 0f, 1f), KneeR = new Vector3(0.1f, -0.2f, 1f),
            HandL = new Vector3(-0.3f, 0.95f, 0.3f), HandR = new Vector3(0.3f, 0.85f, -0.15f),
            ElbowL = new Vector3(-0.6f, 0f, -1f), ElbowR = new Vector3(0.6f, 0f, -1f), Curl = 0.4f,
        };
        // ---- fence hop: both hands on the top, knees tucked under
        static readonly Key KHop1 = new Key
        {
            Hips = new Vector3(0f, 0.7f, 0.08f), HipsPitch = 35f, Spine = 18f, Chest = 8f, Head = -6f,
            FootL = new Vector3(-0.15f, 0.48f, 0.12f), FootR = new Vector3(0.15f, 0.52f, 0.16f), FootFlat = 0.4f,
            KneeL = new Vector3(-0.3f, 0.5f, 1f), KneeR = new Vector3(0.3f, 0.5f, 1f),
            HandL = new Vector3(-0.22f, 0.25f, 0.35f), HandR = new Vector3(0.22f, 0.25f, 0.35f),
            ElbowL = new Vector3(-1f, 0f, -0.4f), ElbowR = new Vector3(1f, 0f, -0.4f), Curl = 0.8f,
        };
        // ---- mantle / pull-up: reach, chest to the ledge with a foot on the wall, arms locked and a knee up, stand
        static readonly Key KMantle0 = new Key
        {
            Hips = new Vector3(0f, 0.93f, -0.02f), HipsPitch = 4f, Spine = -4f, Neck = -6f, Head = -14f,
            FootL = new Vector3(-0.12f, 0.1f, 0.02f), FootR = new Vector3(0.13f, 0.1f, -0.05f), FootFlat = 1f,
            KneeL = new Vector3(-0.15f, 0f, 1f), KneeR = new Vector3(0.15f, 0f, 1f),
            HandL = new Vector3(-0.22f, 2.0f, 0.3f), HandR = new Vector3(0.22f, 2.0f, 0.3f),
            ElbowL = new Vector3(-1f, -0.2f, -0.2f), ElbowR = new Vector3(1f, -0.2f, -0.2f), Curl = 0.9f,
        };
        static readonly Key KMantle1 = new Key
        {
            Hips = new Vector3(0f, 0.9f, 0.1f), HipsPitch = 14f, Spine = 10f, Chest = 8f, Head = -6f,
            FootL = new Vector3(-0.12f, 0.06f, 0.0f), FootR = new Vector3(0.12f, 0.48f, 0.3f), FootPitchL = 30f, FootFlat = 0f,
            KneeL = new Vector3(-0.1f, -0.2f, 1f), KneeR = new Vector3(0.25f, 0.3f, 1f),
            HandL = new Vector3(-0.22f, 1.25f, 0.32f), HandR = new Vector3(0.22f, 1.25f, 0.32f),
            ElbowL = new Vector3(-0.8f, -0.4f, -1f), ElbowR = new Vector3(0.8f, -0.4f, -1f), Curl = 0.9f,
        };
        static readonly Key KMantle2 = new Key
        {
            Hips = new Vector3(0f, 0.78f, 0.2f), HipsPitch = 36f, Spine = 22f, Chest = 10f, Head = 4f,
            FootL = new Vector3(-0.12f, 0.08f, -0.18f), FootR = new Vector3(0.12f, 0.36f, 0.4f), FootPitchL = 40f, FootFlat = 0.2f,
            KneeL = new Vector3(-0.1f, -0.3f, 1f), KneeR = new Vector3(0.2f, 0.4f, 1f),
            HandL = new Vector3(-0.24f, 0.3f, 0.34f), HandR = new Vector3(0.24f, 0.3f, 0.34f),
            ElbowL = new Vector3(-1f, 0f, -0.6f), ElbowR = new Vector3(1f, 0f, -0.6f), Curl = 0.7f,
        };
        static readonly Key KMantle3 = new Key
        {
            Hips = new Vector3(0f, 0.9f, 0.03f), HipsPitch = 12f, Spine = 6f,
            FootL = new Vector3(-0.12f, 0.098f, 0.08f), FootR = new Vector3(0.13f, 0.098f, -0.04f), FootFlat = 1f,
            KneeL = new Vector3(-0.15f, 0f, 1f), KneeR = new Vector3(0.15f, 0f, 1f),
            HandL = new Vector3(-0.22f, 0.88f, 0.12f), HandR = new Vector3(0.22f, 0.88f, 0.1f),
            ElbowL = new Vector3(-0.4f, 0f, -1f), ElbowR = new Vector3(0.4f, 0f, -1f), Curl = 0.4f,
        };
        // ---- hanging from a ledge (the feet against the wall)
        static readonly Key KHang = new Key
        {
            Hips = new Vector3(0f, 1.0f, -0.02f), HipsPitch = -2f, Spine = -6f, Chest = -4f, Neck = -4f, Head = -10f,
            FootL = new Vector3(-0.11f, 0.1f, 0.14f), FootR = new Vector3(0.11f, 0.13f, 0.16f), FootPitchL = 25f, FootPitchR = 25f, FootFlat = 0f,
            KneeL = new Vector3(-0.1f, 0f, 1f), KneeR = new Vector3(0.1f, 0f, 1f),
            HandL = new Vector3(-0.22f, 2.05f, 0.38f), HandR = new Vector3(0.22f, 2.05f, 0.38f),
            ElbowL = new Vector3(-1f, 0f, -0.2f), ElbowR = new Vector3(1f, 0f, -0.2f), Curl = 1f,
        };
        // ---- on the wall
        static readonly Key KClimb = new Key
        {
            Hips = new Vector3(0f, 0.98f, 0.08f), HipsPitch = 6f, Spine = 4f, Neck = -6f, Head = -12f,
            FootL = new Vector3(-0.15f, 0.4f, 0.3f), FootR = new Vector3(0.15f, 0.4f, 0.3f), FootPitchL = -10f, FootPitchR = -10f, FootFlat = 0f,
            KneeL = new Vector3(-0.7f, 0.2f, 1f), KneeR = new Vector3(0.7f, 0.2f, 1f),
            HandL = new Vector3(-0.24f, 1.85f, 0.36f), HandR = new Vector3(0.24f, 1.85f, 0.36f),
            ElbowL = new Vector3(-1f, -0.5f, -0.2f), ElbowR = new Vector3(1f, -0.5f, -0.2f), Curl = 1f,
        };
        // ---- in the air: stride up, reach down falling, a flying knee
        static readonly Key KJump = new Key
        {
            Hips = new Vector3(0f, 0.95f, 0f), HipsPitch = 8f, Spine = 6f, Head = -4f,
            FootL = new Vector3(-0.12f, 0.5f, 0.32f), FootR = new Vector3(0.13f, 0.3f, -0.42f), FootPitchL = -10f, FootPitchR = 40f, FootFlat = 0f,
            KneeL = new Vector3(0f, 0.3f, 1f), KneeR = new Vector3(0.1f, -0.3f, 1f),
            HandL = new Vector3(-0.25f, 1.35f, 0.35f), HandR = new Vector3(0.35f, 0.95f, -0.25f),
            ElbowL = new Vector3(-1f, -0.3f, -0.5f), ElbowR = new Vector3(1f, 0f, -0.6f), Curl = 0.4f,
        };
        static readonly Key KFall = new Key
        {
            Hips = new Vector3(0f, 0.95f, 0f), HipsPitch = -4f, Spine = -6f, Head = 6f,
            FootL = new Vector3(-0.16f, 0.12f, 0.12f), FootR = new Vector3(0.15f, 0.22f, -0.12f), FootPitchR = 20f, FootFlat = 0.4f,
            KneeL = new Vector3(-0.2f, 0f, 1f), KneeR = new Vector3(0.2f, 0f, 1f),
            HandL = new Vector3(-0.55f, 1.35f, 0.1f), HandR = new Vector3(0.55f, 1.4f, 0.05f),
            ElbowL = new Vector3(-1f, -0.5f, 0f), ElbowR = new Vector3(1f, -0.5f, 0f), Curl = 0.2f,
        };
        static readonly Key KKnee = new Key
        {
            Hips = new Vector3(0f, 0.95f, 0.02f), HipsPitch = -6f, Spine = 10f, Chest = 6f, Head = -4f,
            FootL = new Vector3(-0.12f, 0.15f, -0.35f), FootR = new Vector3(0.1f, 0.72f, 0.4f), FootPitchL = 30f, FootPitchR = 50f, FootFlat = 0f,
            KneeL = new Vector3(-0.1f, 0f, 1f), KneeR = new Vector3(0.1f, 0.6f, 1f),
            HandL = new Vector3(-0.15f, 1.45f, 0.28f), HandR = new Vector3(0.18f, 1.45f, 0.26f),
            ElbowL = new Vector3(-1f, -0.4f, -0.3f), ElbowR = new Vector3(1f, -0.4f, -0.3f), Curl = 1f,
        };
        // ---- rolls (the tuck, rotated about a pivot), the hard landing, the slide, the plant
        static readonly Key KTuck = new Key
        {
            Hips = new Vector3(0f, 0.5f, 0f), HipsPitch = 30f, Spine = 42f, Chest = 24f, Neck = 28f, Head = 20f,
            FootL = new Vector3(-0.12f, 0.12f, 0.2f), FootR = new Vector3(0.12f, 0.12f, 0.22f), FootFlat = 0.3f,
            KneeL = new Vector3(-0.2f, 1f, 0.5f), KneeR = new Vector3(0.2f, 1f, 0.5f),
            HandL = new Vector3(-0.24f, 0.42f, 0.42f), HandR = new Vector3(0.24f, 0.44f, 0.4f),
            ElbowL = new Vector3(-1f, 0f, -0.3f), ElbowR = new Vector3(1f, 0f, -0.3f), Curl = 0.6f,
        };
        static readonly Key KHard = new Key
        {
            Hips = new Vector3(0f, 0.5f, -0.06f), HipsPitch = 38f, Spine = 26f, Chest = 10f, Neck = -8f, Head = -14f,
            FootL = new Vector3(-0.17f, 0.1f, 0.2f), FootR = new Vector3(0.16f, 0.1f, -0.12f), FootFlat = 1f,
            KneeL = new Vector3(-0.4f, 0.2f, 1f), KneeR = new Vector3(0.4f, 0.2f, 1f),
            HandL = new Vector3(-0.38f, 0.75f, 0.12f), HandR = new Vector3(0.3f, 0.07f, 0.42f),
            ElbowL = new Vector3(-1f, 0f, -0.4f), ElbowR = new Vector3(1f, 0f, -0.2f), Curl = 0.3f,
        };
        static readonly Key KSlide = new Key
        {
            Hips = new Vector3(0f, 0.3f, -0.05f), HipsPitch = -50f, Spine = 26f, Chest = 10f, Neck = 6f, Head = 6f,
            FootL = new Vector3(-0.08f, 0.12f, 0.92f), FootR = new Vector3(0.24f, 0.08f, 0.22f), FootPitchL = -20f, FootFlat = 0f,
            KneeL = new Vector3(0f, 1f, 0.2f), KneeR = new Vector3(1f, 0.2f, 0.3f),
            HandL = new Vector3(-0.25f, 0.55f, 0.45f), HandR = new Vector3(0.42f, 0.06f, -0.22f),
            ElbowL = new Vector3(-1f, 0f, -0.4f), ElbowR = new Vector3(1f, 0f, 0f), Curl = 0.4f,
        };
        static readonly Key KPlant = new Key
        {
            Hips = new Vector3(0f, 0.84f, -0.08f), HipsPitch = -8f, Spine = -6f, Head = 2f,
            FootL = new Vector3(-0.2f, 0.098f, 0.3f), FootR = new Vector3(0.2f, 0.098f, -0.12f), FootFlat = 1f,
            KneeL = new Vector3(-0.3f, 0f, 1f), KneeR = new Vector3(0.3f, 0f, 1f),
            HandL = new Vector3(-0.42f, 1.0f, 0.15f), HandR = new Vector3(0.42f, 1.05f, 0.05f),
            ElbowL = new Vector3(-1f, -0.2f, -0.3f), ElbowR = new Vector3(1f, -0.2f, -0.3f), Curl = 0.3f,
        };
        static readonly Key KCrouch = new Key
        {
            Hips = new Vector3(0f, 0.76f, -0.03f), HipsPitch = 16f, Spine = 10f, Head = -6f,
            FootL = new Vector3(-0.14f, 0.098f, 0.06f), FootR = new Vector3(0.14f, 0.098f, -0.04f), FootFlat = 1f,
            KneeL = new Vector3(-0.25f, 0f, 1f), KneeR = new Vector3(0.25f, 0f, 1f),
            HandL = new Vector3(-0.32f, 0.85f, 0.3f), HandR = new Vector3(0.32f, 0.85f, 0.28f),
            ElbowL = new Vector3(-0.8f, 0f, -0.6f), ElbowR = new Vector3(0.8f, 0f, -0.6f), Curl = 0.4f,
        };

        static float S01(float a, float b, float x) => Smooth((x - a) / (b - a));

        /// <summary>A forward roll: the tuck turned `deg` about a pivot near the hips.</summary>
        static Key Rolled(in Key k, float deg)
        {
            var q = Ax(deg, X);
            var piv = new Vector3(0f, 0.42f, 0.08f);
            var r = k;
            r.Hips = piv + q * (k.Hips - piv);
            r.FootL = piv + q * (k.FootL - piv); r.FootR = piv + q * (k.FootR - piv);
            r.HandL = piv + q * (k.HandL - piv); r.HandR = piv + q * (k.HandR - piv);
            r.KneeL = q * k.KneeL; r.KneeR = q * k.KneeR;
            r.ElbowL = q * k.ElbowL; r.ElbowR = q * k.ElbowR;
            r.HipsPitch = k.HipsPitch + deg;
            r.FootFlat = 0f;
            return r;
        }

        /// <summary>The key for this frame's move, the hand hold and the turn about the root.</summary>
        Key ParkourKey(in ParkourPose p, out float handW, out float psi)
        {
            float u = Mathf.Clamp01(p.U);
            handW = 0f;
            psi = 0f;
            switch (p.Move)
            {
                case ParkourMove.Vault:
                {
                    Key k = u < 0.45f ? Key.Lerp(KVault0, KVault1, S01(0f, 0.45f, u))
                          : u < 0.85f ? Key.Lerp(KVault1, KVault2, S01(0.45f, 0.85f, u)) : Key.Lerp(KVault2, KStand, S01(0.85f, 1f, u));
                    if (p.Approach > 0f) k = Key.Lerp(KStand, KVault0, 1f - Mathf.Clamp01(p.Approach / 0.25f));
                    handW = S01(0f, 0.12f, u) * (1f - S01(0.45f, 0.65f, u));
                    if (p.Fists > 0.5f && u > 0.62f)
                    {
                        // Vault-punch: the right fist goes out as the feet land.
                        float pw = S01(0.62f, 0.78f, u) * (1f - S01(0.9f, 1f, u));
                        k.HandR = Vector3.Lerp(k.HandR, new Vector3(0.08f, 1.38f, 0.62f), pw);
                        k.ElbowR = Vector3.Lerp(k.ElbowR, new Vector3(1f, -0.3f, -0.2f), pw);
                        k.HandL = Vector3.Lerp(k.HandL, new Vector3(-0.12f, 1.35f, 0.22f), pw);
                        k.Curl = Mathf.Lerp(k.Curl, 1.1f, pw);
                        k.Spine += 8f * pw; k.HipsYaw -= 14f * pw;
                    }
                    return k;
                }
                case ParkourMove.FenceHop:
                {
                    Key k = u < 0.5f ? Key.Lerp(KMantle0, KHop1, S01(0f, 0.5f, u))
                          : u < 0.85f ? Key.Lerp(KHop1, KVault2, S01(0.5f, 0.85f, u)) : Key.Lerp(KVault2, KStand, S01(0.85f, 1f, u));
                    if (p.Approach > 0f) k = Key.Lerp(KStand, KMantle0, 1f - Mathf.Clamp01(p.Approach / 0.25f));
                    handW = S01(0f, 0.12f, u) * (1f - S01(0.55f, 0.72f, u));
                    return k;
                }
                case ParkourMove.Mantle:
                case ParkourMove.PullUp:
                {
                    bool pull = p.Move == ParkourMove.PullUp;
                    var k0 = pull ? KHang : KMantle0;
                    float a = pull ? 0.4f : 0.35f, b = pull ? 0.7f : 0.65f;
                    Key k = u < a ? Key.Lerp(k0, KMantle1, S01(0f, a, u))
                          : u < b ? Key.Lerp(KMantle1, KMantle2, S01(a, b, u)) : Key.Lerp(KMantle2, KMantle3, S01(b, 1f, u));
                    if (p.Approach > 0f) k = Key.Lerp(KStand, KMantle0, 1f - Mathf.Clamp01(p.Approach / 0.25f));
                    handW = (p.Approach > 0f ? 1f - Mathf.Clamp01(p.Approach / 0.2f) : 1f) * (1f - S01(0.72f, 0.9f, u));
                    return k;
                }
                case ParkourMove.WallRun:
                {
                    // Two quick steps up the wall, the body leaning out, then the reach.
                    var k = KClimb;
                    float st = u * 2f;
                    float lead = Mathf.Sin(Mathf.PI * Mathf.Clamp01(st)), trail = Mathf.Sin(Mathf.PI * Mathf.Clamp01(st - 1f));
                    k.HipsPitch = -6f; k.Spine = -2f; k.Head = -18f;
                    k.FootR = new Vector3(0.13f, 0.25f + 0.5f * Mathf.Clamp01(st), 0.36f - 0.25f * trail);
                    k.FootL = new Vector3(-0.13f, 0.1f + 0.75f * Mathf.Clamp01(st - 0.6f), 0.36f - 0.3f * lead);
                    k.FootFlat = 0f; k.FootPitchL = k.FootPitchR = -20f;
                    k.HandL = Vector3.Lerp(new Vector3(-0.3f, 1.1f, 0.2f), new Vector3(-0.22f, 2.05f, 0.36f), S01(0.4f, 1f, u));
                    k.HandR = Vector3.Lerp(new Vector3(0.32f, 0.95f, -0.15f), new Vector3(0.22f, 2.05f, 0.36f), S01(0.55f, 1f, u));
                    if (p.Approach > 0f) k = Key.Lerp(KStand, k, 1f - Mathf.Clamp01(p.Approach / 0.2f));
                    handW = S01(0.7f, 1f, u) * 0.6f;
                    return k;
                }
                case ParkourMove.Climb:
                {
                    // Hand over hand: each hand reaches as the opposite foot pushes (0.55 m a reach).
                    var k = KClimb;
                    float ph = p.Cycle / 0.55f * Mathf.PI;
                    float sL = Mathf.Sin(ph), sR = -sL;
                    k.HandL.y = 1.82f + 0.26f * sL; k.HandR.y = 1.82f + 0.26f * sR;
                    k.HandL.z = 0.36f - 0.06f * Mathf.Max(0f, Mathf.Cos(ph)); k.HandR.z = 0.36f - 0.06f * Mathf.Max(0f, -Mathf.Cos(ph));
                    k.FootL.y = 0.42f - 0.22f * sL; k.FootR.y = 0.42f - 0.22f * sR;
                    k.Hips.y = 0.98f + 0.03f * Mathf.Abs(sL);
                    k.Hips.x = 0.04f * sL;
                    k.HipsRoll = 4f * sL;
                    k.Head = -12f + 4f * Mathf.Abs(sL);
                    if (p.Approach > 0f) k = Key.Lerp(KStand, k, 1f - Mathf.Clamp01(p.Approach / 0.3f));
                    return k;
                }
                case ParkourMove.Hang:
                {
                    var k = KHang;
                    float ph = p.Cycle / 0.3f * Mathf.PI;
                    k.Hips.x = 0.05f * Mathf.Sin(ph) * Mathf.Abs(p.Side);
                    k.HipsRoll = 5f * Mathf.Sin(ph) * p.Side;
                    k.FootL.x -= 0.04f * Mathf.Sin(ph) * p.Side;
                    k.FootR.x -= 0.04f * Mathf.Sin(ph) * p.Side;
                    // A slow sway when still.
                    k.Hips.z += 0.02f * Mathf.Sin(time * 1.7f);
                    handW = 1f;
                    return k;
                }
                case ParkourMove.Air:
                {
                    float fall = Smooth((-p.Vz + 1f) / 6f);
                    var k = Key.Lerp(KJump, KFall, fall);
                    if (p.Fall > 3f)
                    {
                        // A long drop: arms wheel.
                        float w = Smooth((p.Fall - 3f) / 3f);
                        k.HandL += new Vector3(0f, 0.18f * Mathf.Sin(time * 9f), 0.18f * Mathf.Cos(time * 9f)) * w;
                        k.HandR += new Vector3(0f, -0.18f * Mathf.Sin(time * 9f + 1f), 0.18f * Mathf.Cos(time * 9f + 1f)) * w;
                    }
                    if (p.Fists > 0.5f) { k.HandL = Vector3.Lerp(k.HandL, new Vector3(-0.12f, 1.38f, 0.24f), 0.7f); k.HandR = Vector3.Lerp(k.HandR, new Vector3(0.14f, 1.36f, 0.2f), 0.7f); k.Curl = 1f; }
                    return k;
                }
                case ParkourMove.Knee:
                    return KKnee;
                case ParkourMove.Roll:
                case ParkourMove.DodgeRoll:
                {
                    psi = p.Move == ParkourMove.DodgeRoll ? p.Psi : 0f;
                    if (u < 0.12f) return Key.Lerp(KCrouch, KTuck, S01(0f, 0.12f, u));
                    if (u < 0.75f) return Rolled(KTuck, 360f * S01(0.12f, 0.75f, u));
                    return Key.Lerp(KTuck, KStand, S01(0.75f, 1f, u));
                }
                case ParkourMove.Stumble:
                {
                    if (u < 0.12f) return Key.Lerp(KCrouch, KHard, S01(0f, 0.12f, u));
                    var k = Key.Lerp(KHard, KStand, S01(0.55f, 1f, u));
                    k.Hips.x += 0.05f * Mathf.Sin(u * 14f) * (1f - u);
                    return k;
                }
                case ParkourMove.Slide:
                    if (u < 0.15f) return Key.Lerp(KCrouch, KSlide, S01(0f, 0.15f, u));
                    if (u < 0.82f) return KSlide;
                    return Key.Lerp(KSlide, KCrouch, S01(0.82f, 1f, u));
                case ParkourMove.Swim:
                {
                    var k = KFall;
                    k.Hips = new Vector3(0f, 0.12f, -0.35f); k.HipsPitch = 78f; k.Spine = 4f; k.Chest = 0f; k.Neck = -34f; k.Head = -22f;
                    float c = p.Cycle * 5.2f;
                    k.FootL = new Vector3(-0.12f, 0.06f + 0.08f * Mathf.Sin(c * 1.7f), -1.2f);
                    k.FootR = new Vector3(0.12f, 0.06f - 0.08f * Mathf.Sin(c * 1.7f), -1.2f);
                    k.FootPitchL = k.FootPitchR = 70f; k.FootFlat = 0f;
                    k.KneeL = new Vector3(-0.1f, -1f, 0f); k.KneeR = new Vector3(0.1f, -1f, 0f);
                    float aL = c, aR = c + Mathf.PI;
                    k.HandL = new Vector3(-0.22f, 0.12f + 0.28f * Mathf.Sin(aL), 0.38f + 0.48f * Mathf.Cos(aL));
                    k.HandR = new Vector3(0.22f, 0.12f + 0.28f * Mathf.Sin(aR), 0.38f + 0.48f * Mathf.Cos(aR));
                    k.ElbowL = new Vector3(-1f, 0.6f, 0f); k.ElbowR = new Vector3(1f, 0.6f, 0f);
                    k.Curl = 0.2f;
                    return k;
                }
                case ParkourMove.PlantTurn:
                    return Key.Lerp(KStand, KPlant, Mathf.Sin(Mathf.PI * u));
                case ParkourMove.Land:
                    return Key.Lerp(KStand, KCrouch, Mathf.Sin(Mathf.PI * u) * p.Impact);
            }
            return KStand;
        }

        /// <summary>Weight a move wants (a plant-and-turn and a soft landing only nudge the run).</summary>
        static float MoveWeight(in ParkourPose p)
        {
            switch (p.Move)
            {
                case ParkourMove.None: return 0f;
                case ParkourMove.PlantTurn: return 0.75f;
                case ParkourMove.Land: return 0.85f;
                default: return 1f;
            }
        }

        /// <summary>Round 9: the parkour layer over the captured pose (HumanAnimator.Update calls it).</summary>
        void ParkourLayer(float dt, bool first)
        {
            var p = Parkour;
            float want = MoveWeight(p);
            if (p.Move != ParkourMove.None)
            {
                if (p.Move != shownMove)
                {
                    // A new move: cross-fade from the pose shown last.
                    if (haveLast && parkW > 0.01f) { fromKey = lastKey; fromHandL = lastHandL; fromHandR = lastHandR; fromHandW = lastHandW; switchT = 0f; }
                    else switchT = 1f;
                    shownMove = p.Move;
                }
            }
            float rate = want > parkW ? 1f / 0.1f : 1f / 0.18f;
            parkW = first ? want : Mathf.MoveTowards(parkW, want, dt * rate);
            bargeW = Mathf.MoveTowards(bargeW, p.Barge, dt / 0.15f);
            if (parkW <= 0.001f) { haveLast = false; shownMove = ParkourMove.None; BargeLayer(); return; }
            ParkourFrames++;

            Key k;
            float handW, psi;
            Vector3 hl, hr;
            if (p.Move == ParkourMove.None && haveLast)
            {
                // Fading back to locomotion: hold the last pose.
                k = lastKey; handW = lastHandW * parkW; psi = lastPsi; hl = lastHandL; hr = lastHandR;
            }
            else
            {
                k = ParkourKey(p, out handW, out psi);
                handW *= Mathf.Clamp01(p.HandW);
                hl = p.HandL; hr = p.HandR;
                if (switchT < 1f)
                {
                    switchT = Mathf.Min(1f, switchT + dt / 0.12f);
                    float e = Smooth(switchT);
                    k = Key.Lerp(fromKey, k, e);
                    handW = Mathf.Lerp(fromHandW, handW, e);
                    if (fromHandW > 0.01f) { hl = Vector3.Lerp(fromHandL, hl, e); hr = Vector3.Lerp(fromHandR, hr, e); }
                }
                lastKey = k; lastHandW = handW; lastHandL = hl; lastHandR = hr; lastPsi = psi; haveLast = true;
            }

            Capture();
            Apply(k, psi, 0f);
            if (handW > 0.001f)
            {
                // Hands on the ledge (or the vault's obstacle), wherever the body is.
                var rq = root.rotation;
                if (!p.OneHand) ArmIKWorld(0, hl, rq * new Vector3(-1f, -0.4f, -0.4f), handW, 1f);
                ArmIKWorld(1, hr, rq * new Vector3(1f, -0.4f, -0.4f), handW, 1f);
            }
            Blend(parkW, parkW, parkW);
            Capture();
            BargeLayer();
        }

        float bargeW;

        /// <summary>Shoulder first, forearms up: a barge at a sprint with fists up (on top of the run).</summary>
        void BargeLayer()
        {
            if (bargeW <= 0.001f) return;
            float b = Smooth(bargeW);
            var o = bones[iHips].localPosition - bindLocal[iHips];
            Rot(iSpine, Ax(-16f * b, Y) * Ax(8f * b, X));
            Rot(iChest, Ax(-12f * b, Y));
            ArmIK(0, o + new Vector3(-0.05f, 1.33f, 0.3f), new Vector3(-1f, -0.6f, 0.2f), b, 1f);
            ArmIK(1, o + new Vector3(0.18f, 1.28f, 0.12f), new Vector3(1f, -0.6f, -0.3f), b, 1f);
        }

        void ResetParkour()
        {
            Parkour = default; parkW = 0f; bargeW = 0f; switchT = 1f; shownMove = ParkourMove.None; haveLast = false;
        }

        /// <summary>The parkour layer holds the body: the feet stay planted under it (Locomotion reads this).</summary>
        float ParkourHold => parkW > 0.5f && Parkour.Move != ParkourMove.PlantTurn && Parkour.Move != ParkourMove.Land ? parkW : 0f;
    }
}
