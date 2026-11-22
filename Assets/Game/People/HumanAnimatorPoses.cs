using UnityEngine;

namespace NeonGateway
{
    /// <summary>What the body knows about the vehicle it sits in (HumanView fills it from VehicleView each frame).</summary>
    public struct DriveInput
    {
        /// <summary>Hands on a steering wheel (cars).</summary>
        public bool Wheel;
        public Vector3 WheelCentre, WheelAxis, WheelUp;      // world; axis points forward through the column
        public float WheelRadius, WheelAngle;                 // degrees, + = turned clockwise (right) as the driver sees it
        /// <summary>m/s² sideways (+ = turning right) and forwards (+ = speeding up); m/s; deg/s (+ = right).</summary>
        public float LatAccel, LonAccel, Speed, YawRate, Throttle, Brake;
        /// <summary>Riding a bike: hands on the grips, feet on the pegs.</summary>
        public bool Bars;
        public Vector3 GripL, GripR, PegL, PegR;              // world
        /// <summary>The bike's lean, degrees (+ = leaning left, like Unity's z roll).</summary>
        public float Lean;
        /// <summary>Stopped on a bike: the left foot goes down to the road here (world).</summary>
        public bool FootDown;
        public Vector3 FootDownAt;
        /// <summary>Round 8: a passenger - hands rest on the thighs, feet still, no mirror glances.</summary>
        public bool Passenger;
    }

    public sealed partial class HumanAnimator
    {
        public DriveInput Drive;
        float drRoll, drRollV, drPitch, drPitchV, mirrorT = 3f, mirrorYaw, mirrorPitch, mirrorW, footDownW;

        // ------------------------------------------------------------ driving

        /// <summary>In a car seat: hips at the root, hands on the real steering wheel turning with it,
        /// the body swaying with the cornering and braking forces, the head into the corner and
        /// glancing at the mirrors, the right foot on the pedals.</summary>
        void Sit()
        {
            Rest();
            bones[iHips].localPosition = Vector3.zero;
            float lat = Mathf.Clamp(Drive.LatAccel, -10f, 10f), lon = Mathf.Clamp(Drive.LonAccel, -10f, 10f);
            float breath = Mathf.Sin(breathPhase);
            // Body pushed outwards in a corner and forwards under braking, with a little lag and overshoot.
            float dt = Mathf.Max(lastDt, 1e-4f);
            drRoll = Wobble(drRoll, ref drRollV, lat * 0.75f, 8f, 0.6f, dt);
            drPitch = Wobble(drPitch, ref drPitchV, -lon * 0.55f, 8f, 0.6f, dt);
            Rot(iSpine, Ax(-12f + drPitch * 0.6f, X) * Ax(drRoll * 0.6f, Z));
            Rot(iChest, Ax(2f - breath + drPitch * 0.4f, X) * Ax(drRoll * 0.4f, Z));
            // Head: level against the sway, into the corner, the odd glance at a mirror.
            float into = Mathf.Clamp(Drive.YawRate * 0.22f + Drive.WheelAngle * 0.08f, -32f, 32f);
            float yawH = into * (1f - mirrorW) + mirrorYaw * mirrorW;
            float pitchH = mirrorPitch * mirrorW;
            Rot(iNeck, Ax(yawH * 0.4f, Y) * Ax(-drRoll * 0.6f, Z));
            Rot(iHead, Ax(8f - drPitch * 0.4f - pitchH, X) * Ax(yawH * 0.6f, Y) * Ax(-drRoll * 0.4f, Z));
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                Rot(thigh[s], Ax(-82f, X) * Ax(side * 4f, Z));
                Rot(shin[s], Ax(75f, X));
                Rot(foot[s], Ax(-8f, X));
            }
            // Right foot: on the throttle (ankle down), across to the brake.
            float thr = Drive.Passenger ? 0f : Mathf.Clamp01(Drive.Throttle), brk = Drive.Passenger ? 0f : Mathf.Clamp01(Drive.Brake);
            Rot(thigh[1], Ax(-3f * brk, X) * Ax(-6f * brk, Y));
            Rot(foot[1], Ax(14f * thr + 8f * brk, X));
            Rot(foot[0], Ax(4f, X));
            if (Drive.Wheel && Drive.WheelRadius > 0.01f)
            {
                var up = Drive.WheelUp; var ax = Drive.WheelAxis;
                var right = Vector3.Cross(up, ax).normalized;
                float a = Mathf.Clamp(Drive.WheelAngle, -115f, 115f);
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    float ang = (side * 62f + a) * Mathf.Deg2Rad;
                    var rim = Drive.WheelCentre + (right * Mathf.Sin(ang) + up * Mathf.Cos(ang)) * Drive.WheelRadius;
                    var wrist = rim - ax * 0.055f + (rim - Drive.WheelCentre).normalized * 0.02f;
                    var pole = root.rotation * new Vector3(side * 0.8f, -1f, -0.25f);
                    SolveTwoBone(upper[s], fore[s], hand[s], wrist, pole);
                    // Fingers round the rim towards the hub, the wrist following the forearm half way.
                    var grip = Quaternion.LookRotation(ax, rim - Drive.WheelCentre);
                    bones[hand[s]].rotation = Quaternion.Slerp(bones[hand[s]].rotation, grip, 0.5f);
                    // Round 6: keep the wrist within 35 degrees of the forearm's line (bend and twist together): past
                    // that, linear skinning pinches the wrist into spikes of skin - what showed round the hands on the
                    // wheel in the cockpit view. The palm still faces the rim; the forearm takes the rest.
                    ClampTwist(hand[s], 30f);
                    ClampBend(hand[s], 35f);
                    if (!Cheap) Curl(s, 1.25f);
                }
            }
            else if (Drive.Passenger)
            {
                // Round 8: a passenger's hands rest on the thighs, swaying a little with the car.
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    var tgt = ToWorld(new Vector3(side * 0.13f + drRoll * 0.002f, 0.07f, 0.3f));
                    var pole = root.rotation * new Vector3(side * 1f, -0.4f, -0.5f);
                    SolveTwoBone(upper[s], fore[s], hand[s], tgt, pole);
                    ClampBend(hand[s], 30f);
                    if (!Cheap) Curl(s, 0.5f);
                }
            }
            else
            {
                float steer = Mathf.Clamp(turnRate * 0.004f, -0.06f, 0.06f);
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    var tgt = ToWorld(new Vector3(side * 0.17f, 0.27f + side * -steer, 0.43f));
                    var pole = root.rotation * new Vector3(side * 0.8f, -1f, -0.2f);
                    SolveTwoBone(upper[s], fore[s], hand[s], tgt, pole);
                    if (!Cheap) Curl(s, 1.2f);
                }
            }
        }

        /// <summary>Limits a bone's twist about its own length (the axis from its parent joint to it) to ±maxDeg,
        /// keeping the swing (round 6).</summary>
        void ClampTwist(int bone, float maxDeg)
        {
            var t = bones[bone];
            var axis = t.localPosition;
            if (axis.sqrMagnitude < 1e-10f) return;
            axis.Normalize();
            var q = t.localRotation;
            var v = new Vector3(q.x, q.y, q.z);
            var proj = axis * Vector3.Dot(v, axis);
            var twist = new Quaternion(proj.x, proj.y, proj.z, q.w);
            float mag = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (mag < 1e-6f) return;
            twist = new Quaternion(twist.x / mag, twist.y / mag, twist.z / mag, twist.w / mag);
            twist.ToAngleAxis(out float ang, out var tAxis);
            if (ang > 180f) ang -= 360f;
            if (Mathf.Abs(ang) <= maxDeg) return;
            var swing = q * Quaternion.Inverse(twist);
            t.localRotation = swing * Quaternion.AngleAxis(Mathf.Sign(ang) * maxDeg, tAxis);
        }

        /// <summary>Limits a bone's whole rotation relative to its parent to maxDeg (round 6).</summary>
        void ClampBend(int bone, float maxDeg)
        {
            var t = bones[bone];
            var q = t.localRotation;
            float ang = Quaternion.Angle(Quaternion.identity, q);
            if (ang <= maxDeg) return;
            t.localRotation = Quaternion.Slerp(Quaternion.identity, q, maxDeg / ang);
        }

        float lastDt = 1f / 60f;

        void TickDriving(float dt)
        {
            // Mirror glances when the road is straight.
            mirrorT -= dt;
            if (mirrorT <= 0f)
            {
                if (mirrorW <= 0.01f && Mathf.Abs(Drive.YawRate) < 15f && Drive.Wheel)
                {
                    float r = Rand();
                    // Rear-view mirror (up, towards the middle) or a door mirror.
                    if (r < 0.45f) { mirrorYaw = -22f; mirrorPitch = 8f; }
                    else if (r < 0.75f) { mirrorYaw = -48f; mirrorPitch = -2f; }
                    else { mirrorYaw = 42f; mirrorPitch = -2f; }
                    mirrorT = 0.75f;
                    mirrorOn = true;
                }
                else { mirrorOn = false; mirrorT = 4.5f + Rand() * 6f; }
            }
            mirrorW = Mathf.MoveTowards(mirrorW, mirrorOn ? 1f : 0f, dt / 0.16f);
            footDownW = Mathf.MoveTowards(footDownW, Drive.FootDown ? 1f : 0f, dt / 0.3f);
        }

        bool mirrorOn;

        // ------------------------------------------------------------ riding

        /// <summary>On a bike: hips on the seat, hands on the grips, feet on the pegs. The rider leans
        /// with the bike (counter-leaning a little at low speed), tucks in at speed with the head
        /// up, looks into the turn, and puts the left foot down when stopped.</summary>
        void Ride(float dt)
        {
            Rest();
            bones[iHips].localPosition = new Vector3(0f, 0.02f, 0f);
            float speed = Drive.Speed;
            float tuck = Smooth((speed - 12f) / 14f);
            float lean = Drive.Lean;
            float counter = Mathf.Lerp(-0.35f, 0.1f, Smooth(speed / 9f)) * lean;
            float breath = Mathf.Sin(breathPhase);
            float look = Mathf.Clamp(Drive.YawRate * 0.18f, -30f, 30f);
            Rot(iHips, Ax(16f + 8f * tuck, X) * Ax(counter * 0.4f, Z));
            Rot(iSpine, Ax(14f + 10f * tuck, X) * Ax(counter * 0.4f, Z));
            Rot(iChest, Ax(6f + 8f * tuck - breath, X) * Ax(counter * 0.2f, Z));
            Rot(iNeck, Ax(-14f - 14f * tuck, X) * Ax(look * 0.4f, Y) * Ax(-lean * 0.25f - counter * 0.5f, Z));
            Rot(iHead, Ax(-10f - 12f * tuck, X) * Ax(look * 0.6f, Y) * Ax(-lean * 0.2f, Z));
            if (Drive.Bars)
            {
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    var grip = s == 0 ? Drive.GripL : Drive.GripR;
                    var pole = root.rotation * new Vector3(side * 1f, -0.7f - 0.5f * tuck, -0.4f);
                    SolveTwoBone(upper[s], fore[s], hand[s], grip, pole);
                    if (!Cheap) Curl(s, 1.2f);
                    var peg = s == 0 ? Drive.PegL : Drive.PegR;
                    if (s == 0 && footDownW > 0.001f)
                    {
                        // Stopped: the left foot reaches down to the road.
                        var g = Drive.FootDownAt;
                        g.y = G(g) + 0.098f * Scale;
                        peg = Vector3.Lerp(peg, g, Smooth(footDownW));
                    }
                    var kp = root.rotation * new Vector3(side * 0.45f, 0.15f, 1f);
                    SolveTwoBone(thigh[s], shin[s], foot[s], peg, kp);
                    bones[foot[s]].rotation = root.rotation * Ax(12f * (1f - (s == 0 ? footDownW : 0f)), X);
                }
            }
        }

        // ------------------------------------------------------------ benches and ledges

        /// <summary>Sitting on a bench or ledge: the root is the seat (hip-joint height), feet on the ground.</summary>
        void Seated()
        {
            Rest();
            bones[iHips].localPosition = new Vector3(0f, 0f, 0f);
            float breath = Mathf.Sin(breathPhase);
            Rot(iHips, Ax(-10f, X));
            Rot(iSpine, Ax(6f, X));
            Rot(iChest, Ax(4f - breath, X));
            Rot(iHead, Ax(4f, X));
            float yg = (G(root.position) - root.position.y) / Scale;
            yg = Mathf.Clamp(yg, -0.75f, -0.25f);
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                var ankle = new Vector3(side * 0.15f, yg + 0.098f, 0.5f + yg * 0.05f);
                SolveTwoBone(thigh[s], shin[s], foot[s], ToWorld(ankle), root.rotation * new Vector3(side * 0.2f, 0.3f, 1f));
                bones[foot[s]].rotation = root.rotation * Ax(side * 6f, Y);
                // Resting hands on the thighs.
                var o = bones[iHips].localPosition - bindLocal[iHips];
                ArmIK(s, o + new Vector3(side * 0.15f, 0.99f, 0.3f), new Vector3(side * 1f, 0f, -0.6f), 1f, 0.5f);
            }
        }

        // ------------------------------------------------------------ key poses (falls, lying, getting up, cowering, surrender)

        struct Key
        {
            public Vector3 Hips;
            public float HipsPitch, HipsYaw, HipsRoll, Spine, SpineRoll, Chest, Neck, Head, HeadYaw;
            public Vector3 FootL, FootR, KneeL, KneeR;
            public float FootPitchL, FootPitchR, FootFlat;
            public Vector3 HandL, HandR, ElbowL, ElbowR, HeadHandL, HeadHandR;
            public float HeadRel, Curl;

            public static Key Lerp(in Key a, in Key b, float t)
            {
                return new Key
                {
                    Hips = Vector3.Lerp(a.Hips, b.Hips, t),
                    HipsPitch = Mathf.Lerp(a.HipsPitch, b.HipsPitch, t), HipsYaw = Mathf.Lerp(a.HipsYaw, b.HipsYaw, t),
                    HipsRoll = Mathf.Lerp(a.HipsRoll, b.HipsRoll, t), Spine = Mathf.Lerp(a.Spine, b.Spine, t),
                    SpineRoll = Mathf.Lerp(a.SpineRoll, b.SpineRoll, t), Chest = Mathf.Lerp(a.Chest, b.Chest, t),
                    Neck = Mathf.Lerp(a.Neck, b.Neck, t), Head = Mathf.Lerp(a.Head, b.Head, t), HeadYaw = Mathf.Lerp(a.HeadYaw, b.HeadYaw, t),
                    FootL = Vector3.Lerp(a.FootL, b.FootL, t), FootR = Vector3.Lerp(a.FootR, b.FootR, t),
                    KneeL = Vector3.Lerp(a.KneeL, b.KneeL, t), KneeR = Vector3.Lerp(a.KneeR, b.KneeR, t),
                    FootPitchL = Mathf.Lerp(a.FootPitchL, b.FootPitchL, t), FootPitchR = Mathf.Lerp(a.FootPitchR, b.FootPitchR, t),
                    FootFlat = Mathf.Lerp(a.FootFlat, b.FootFlat, t),
                    HandL = Vector3.Lerp(a.HandL, b.HandL, t), HandR = Vector3.Lerp(a.HandR, b.HandR, t),
                    ElbowL = Vector3.Lerp(a.ElbowL, b.ElbowL, t), ElbowR = Vector3.Lerp(a.ElbowR, b.ElbowR, t),
                    HeadHandL = Vector3.Lerp(a.HeadHandL, b.HeadHandL, t), HeadHandR = Vector3.Lerp(a.HeadHandR, b.HeadHandR, t),
                    HeadRel = Mathf.Lerp(a.HeadRel, b.HeadRel, t), Curl = Mathf.Lerp(a.Curl, b.Curl, t),
                };
            }
        }

        // Standing, as a key (the end of getting up and the start of a fall).
        static readonly Key KStand = new Key
        {
            Hips = new Vector3(0f, 0.975f, -0.005f), FootL = new Vector3(-0.12f, 0.098f, 0f), FootR = new Vector3(0.12f, 0.098f, 0f),
            KneeL = new Vector3(-0.15f, 0f, 1f), KneeR = new Vector3(0.15f, 0f, 1f), FootFlat = 1f,
            HandL = new Vector3(-0.2f, 0.9f, 0.03f), HandR = new Vector3(0.2f, 0.9f, 0.03f),
            ElbowL = new Vector3(-0.3f, 0f, -1f), ElbowR = new Vector3(0.3f, 0f, -1f), Curl = 0.35f,
        };

        // On the back, head away from the feet (-z), one knee up, arms loose.
        static readonly Key KBackLie = new Key
        {
            Hips = new Vector3(0f, 0.11f, -0.9f), HipsPitch = -88f, HipsRoll = 3f, Spine = 2f, Chest = -2f, Head = -8f, HeadYaw = 25f,
            FootL = new Vector3(-0.15f, 0.1f, -0.03f), FootR = new Vector3(0.16f, 0.1f, -0.3f),
            KneeL = new Vector3(-0.1f, 1f, 0f), KneeR = new Vector3(0.15f, 1f, 0.3f), FootPitchL = 25f, FootPitchR = 30f,
            HandL = new Vector3(-0.42f, 0.06f, -0.78f), HandR = new Vector3(0.46f, 0.06f, -0.58f),
            ElbowL = new Vector3(-1f, -0.5f, 0f), ElbowR = new Vector3(1f, -0.5f, 0f), Curl = 0.55f,
        };

        // Face down, head towards +z, turned to one side, one arm up by the head.
        static readonly Key KFrontLie = new Key
        {
            Hips = new Vector3(0f, 0.12f, 0.9f), HipsPitch = 88f, HipsRoll = -3f, Spine = -3f, Chest = 0f, Neck = -12f, Head = -8f, HeadYaw = 55f,
            FootL = new Vector3(-0.14f, 0.08f, 0.04f), FootR = new Vector3(0.17f, 0.08f, 0.1f),
            KneeL = new Vector3(0f, -1f, 0f), KneeR = new Vector3(0.1f, -1f, 0f), FootPitchL = 10f, FootPitchR = 15f,
            HandL = new Vector3(-0.34f, 0.06f, 1.55f), HandR = new Vector3(0.3f, 0.06f, 0.95f),
            ElbowL = new Vector3(-1f, 0.3f, 0f), ElbowR = new Vector3(1f, 0.3f, 0f), Curl = 0.5f,
        };

        // Getting up from the back: sit up on the hands, roll onto a knee, rise, stand.
        static readonly Key[] KUpBack =
        {
            KBackLie,
            new Key
            {
                Hips = new Vector3(0f, 0.13f, -0.78f), HipsPitch = -38f, Spine = 26f, Chest = 12f, Neck = 6f, Head = 6f,
                FootL = new Vector3(-0.15f, 0.1f, -0.16f), FootR = new Vector3(0.16f, 0.1f, -0.3f),
                KneeL = new Vector3(-0.2f, 1f, 0.6f), KneeR = new Vector3(0.2f, 1f, 0.6f), FootPitchL = 30f, FootPitchR = 30f,
                HandL = new Vector3(-0.3f, 0.05f, -1.0f), HandR = new Vector3(0.32f, 0.05f, -0.97f),
                ElbowL = new Vector3(-0.6f, 0f, -1f), ElbowR = new Vector3(0.6f, 0f, -1f), Curl = 0.3f,
            },
            new Key
            {
                Hips = new Vector3(0.05f, 0.44f, -0.46f), HipsPitch = 20f, HipsYaw = -20f, Spine = 24f, Chest = 10f, Neck = -6f, Head = -4f,
                FootL = new Vector3(-0.16f, 0.1f, -0.06f), FootR = new Vector3(0.2f, 0.12f, -0.86f),
                KneeL = new Vector3(-0.1f, 0.4f, 1f), KneeR = new Vector3(0.1f, -1f, 0.6f), FootPitchL = 0f, FootPitchR = 50f, FootFlat = 0.5f,
                HandL = new Vector3(-0.15f, 0.55f, -0.06f), HandR = new Vector3(0.34f, 0.05f, -0.3f),
                ElbowL = new Vector3(-1f, 0f, -0.3f), ElbowR = new Vector3(1f, 0f, -0.5f), Curl = 0.5f,
            },
            new Key
            {
                Hips = new Vector3(0f, 0.74f, -0.12f), HipsPitch = 28f, HipsYaw = -6f, Spine = 18f, Chest = 8f, Neck = -10f, Head = -8f,
                FootL = new Vector3(-0.14f, 0.098f, 0.02f), FootR = new Vector3(0.14f, 0.098f, -0.2f),
                KneeL = new Vector3(-0.1f, 0f, 1f), KneeR = new Vector3(0.1f, 0f, 1f), FootFlat = 1f,
                HandL = new Vector3(-0.16f, 0.62f, 0.12f), HandR = new Vector3(0.17f, 0.6f, 0.02f),
                ElbowL = new Vector3(-1f, 0f, -0.4f), ElbowR = new Vector3(1f, 0f, -0.4f), Curl = 0.5f,
            },
            KStand,
        };

        // Getting up from the front: push up, kneel, one foot forward, stand.
        static readonly Key[] KUpFront =
        {
            KFrontLie,
            new Key
            {
                Hips = new Vector3(0f, 0.32f, 0.55f), HipsPitch = 72f, Spine = -10f, Chest = -6f, Neck = -26f, Head = -10f,
                FootL = new Vector3(-0.13f, 0.09f, -0.15f), FootR = new Vector3(0.15f, 0.09f, -0.12f),
                KneeL = new Vector3(0f, -1f, 0.5f), KneeR = new Vector3(0f, -1f, 0.5f), FootPitchL = 40f, FootPitchR = 40f,
                HandL = new Vector3(-0.23f, 0.05f, 0.98f), HandR = new Vector3(0.23f, 0.05f, 0.96f),
                ElbowL = new Vector3(-1f, 0f, -0.8f), ElbowR = new Vector3(1f, 0f, -0.8f), Curl = 0.2f,
            },
            new Key
            {
                Hips = new Vector3(0f, 0.52f, 0.0f), HipsPitch = 48f, Spine = 14f, Chest = 4f, Neck = -22f, Head = -6f,
                FootL = new Vector3(-0.13f, 0.1f, -0.42f), FootR = new Vector3(0.14f, 0.1f, -0.4f),
                KneeL = new Vector3(0f, -1f, 1f), KneeR = new Vector3(0f, -1f, 1f), FootPitchL = 55f, FootPitchR = 55f,
                HandL = new Vector3(-0.22f, 0.05f, 0.5f), HandR = new Vector3(0.22f, 0.05f, 0.47f),
                ElbowL = new Vector3(-1f, 0f, -0.6f), ElbowR = new Vector3(1f, 0f, -0.6f), Curl = 0.3f,
            },
            new Key
            {
                Hips = new Vector3(0f, 0.6f, -0.06f), HipsPitch = 30f, Spine = 16f, Chest = 6f, Neck = -14f, Head = -6f,
                FootL = new Vector3(-0.15f, 0.098f, 0.34f), FootR = new Vector3(0.14f, 0.12f, -0.46f),
                KneeL = new Vector3(-0.1f, 0.3f, 1f), KneeR = new Vector3(0f, -1f, 1f), FootPitchL = 0f, FootPitchR = 55f, FootFlat = 0.5f,
                HandL = new Vector3(-0.15f, 0.56f, 0.32f), HandR = new Vector3(0.26f, 0.05f, 0.3f),
                ElbowL = new Vector3(-1f, 0f, -0.3f), ElbowR = new Vector3(1f, 0f, -0.5f), Curl = 0.5f,
            },
            KStand,
        };

        static readonly float[] KUpTimes = { 0f, 0.42f, 0.85f, 1.2f, 1.55f };

        // Crouched against the danger, hands over the head.
        static readonly Key KCower = new Key
        {
            Hips = new Vector3(0f, 0.43f, -0.14f), HipsPitch = 38f, Spine = 30f, Chest = 16f, Neck = 16f, Head = 18f,
            FootL = new Vector3(-0.16f, 0.098f, 0.12f), FootR = new Vector3(0.16f, 0.098f, 0.1f),
            KneeL = new Vector3(-0.4f, 0.3f, 1f), KneeR = new Vector3(0.4f, 0.3f, 1f), FootFlat = 1f,
            HeadRel = 1f, HeadHandL = new Vector3(-0.07f, 0.11f, 0.03f), HeadHandR = new Vector3(0.07f, 0.12f, 0.05f),
            ElbowL = new Vector3(-0.6f, 0.2f, 1f), ElbowR = new Vector3(0.6f, 0.2f, 1f), Curl = 0.6f,
        };

        // Hands up, then down on the knees with the hands on the head.
        static readonly Key KHandsUp = new Key
        {
            Hips = new Vector3(0f, 0.975f, -0.005f), Spine = -2f, Head = -3f, FootL = new Vector3(-0.13f, 0.098f, 0f), FootR = new Vector3(0.13f, 0.098f, 0f),
            KneeL = new Vector3(-0.15f, 0f, 1f), KneeR = new Vector3(0.15f, 0f, 1f), FootFlat = 1f,
            HandL = new Vector3(-0.33f, 1.72f, 0.06f), HandR = new Vector3(0.33f, 1.72f, 0.06f),
            ElbowL = new Vector3(-1f, -0.4f, 0f), ElbowR = new Vector3(1f, -0.4f, 0f), Curl = 0.1f,
        };

        static readonly Key KKneel = new Key
        {
            Hips = new Vector3(0f, 0.53f, 0.02f), HipsPitch = -3f, Spine = 2f, Head = 6f,
            FootL = new Vector3(-0.13f, 0.1f, -0.42f), FootR = new Vector3(0.13f, 0.1f, -0.42f),
            KneeL = new Vector3(0f, -0.2f, 1f), KneeR = new Vector3(0f, -0.2f, 1f), FootPitchL = 10f, FootPitchR = 10f,
            HeadRel = 1f, HeadHandL = new Vector3(-0.1f, 0.12f, -0.04f), HeadHandR = new Vector3(0.1f, 0.12f, -0.04f),
            ElbowL = new Vector3(-1f, 0.3f, -0.1f), ElbowR = new Vector3(1f, 0.3f, -0.1f), Curl = 0.4f,
        };

        /// <summary>Poses the whole body from a key, turned by psi degrees about the root.</summary>
        void Apply(in Key k, float psi, float gOff)
        {
            Rest();
            var q = Ax(psi, Y);
            var up = new Vector3(0f, gOff, 0f);
            bones[iHips].localPosition = q * k.Hips + up;
            bones[iHips].localRotation = q * Ax(k.HipsYaw, Y) * Ax(k.HipsPitch, X) * Ax(k.HipsRoll, Z);
            Rot(iSpine, Ax(k.Spine, X) * Ax(k.SpineRoll, Z));
            Rot(iChest, Ax(k.Chest, X));
            Rot(iNeck, Ax(k.Neck, X));
            Rot(iHead, Ax(k.HeadYaw, Y) * Ax(k.Head, X));
            var rq = root.rotation * q;
            for (int s = 0; s < 2; s++)
            {
                var ft = s == 0 ? k.FootL : k.FootR;
                SolveTwoBone(thigh[s], shin[s], foot[s], ToWorld(q * ft + up), rq * (s == 0 ? k.KneeL : k.KneeR));
                var rel = Ax(s == 0 ? k.FootPitchL : k.FootPitchR, X);
                if (k.FootFlat > 0.001f)
                {
                    var keepLocal = bones[foot[s]].localRotation * rel;
                    bones[foot[s]].rotation = rq * Ax(s == 0 ? -gait.ToeOut : gait.ToeOut, Y);
                    if (k.FootFlat < 0.999f) bones[foot[s]].localRotation = Quaternion.Slerp(keepLocal, bones[foot[s]].localRotation, k.FootFlat);
                }
                else bones[foot[s]].localRotation = rel;
            }
            var head = bones[iHead].position;
            float sc = Scale;
            for (int s = 0; s < 2; s++)
            {
                var abs = ToWorld(q * (s == 0 ? k.HandL : k.HandR) + up);
                var rel = head + rq * (s == 0 ? k.HeadHandL : k.HeadHandR) * sc;
                var tgt = k.HeadRel <= 0.001f ? abs : k.HeadRel >= 0.999f ? rel : Vector3.Lerp(abs, rel, k.HeadRel);
                SolveTwoBone(upper[s], fore[s], hand[s], tgt, rq * (s == 0 ? k.ElbowL : k.ElbowR));
                if (!Cheap) Curl(s, k.Curl);
            }
        }

        // ------------------------------------------------------------ falling, lying, getting up

        float fallT = -1f, fallTh, fallThV, fallPsi, fallStrength, fallW, lieW, getUpT = -1f, getUpPsi;
        bool fallFront, lyingFront;
        /// <summary>Set by HumanView.Knock: which way (body space) the next fall goes, and how hard.</summary>
        Vector3 pendingFall; float pendingStrength;
        public bool Lying => lieW > 0.99f;
        public bool GettingUp => getUpT >= 0f;
        public bool Falling => fallT >= 0f;
        /// <summary>Lying direction (degrees about the root) - the shadow follows the body.</summary>
        public float DownYaw => fallT >= 0f || lieW > 0f ? fallPsi : getUpPsi;
        public bool DownFront => lyingFront;
        /// <summary>Counts for the smoke test.</summary>
        public int FallsCompleted { get; private set; }
        public int GetUpsCompleted { get; private set; }

        public void SetFall(Vector3 localDir, float strength)
        {
            localDir.y = 0f;
            pendingFall = localDir.sqrMagnitude > 1e-4f ? localDir.normalized : Vector3.zero;
            pendingStrength = strength;
        }

        void StartFall(bool snap)
        {
            var d = pendingFall;
            if (d == Vector3.zero) d = Quaternion.Euler(0f, (Rand() - 0.5f) * 50f, 0f) * Vector3.back;
            fallFront = d.z > 0.35f;
            fallPsi = fallFront ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
            fallStrength = Mathf.Clamp01(pendingStrength <= 0f ? 0.4f : pendingStrength);
            pendingFall = Vector3.zero; pendingStrength = 0f;
            getUpT = -1f;
            if (snap)
            {
                fallT = -1f; lieW = 1f; fallW = 0f; lyingFront = fallFront;
                return;
            }
            fallT = 0f; fallTh = 0.04f; fallThV = 1.0f + 2.6f * fallStrength; fallW = 0f;
            lyingFront = fallFront;
        }

        void StartGetUp()
        {
            getUpT = 0f;
            getUpPsi = fallPsi;
            fallT = -1f;
        }

        float GroundPoseWeight()
        {
            if (fallT >= 0f) return fallW;
            if (getUpT >= 0f) return 1f - Smooth((getUpT - (KUpTimes[4] - 0.2f)) / 0.2f);
            return lieW;
        }

        void GroundPose(float dt)
        {
            float gOff = (G(root.position) - root.position.y) / Scale;
            if (fallT >= 0f)
            {
                // Ragdoll-lite: the body tips about the feet like a falling plank (gravity torque),
                // the knees buckle on the way, the arms fly out, it hits the ground, bounces once and settles.
                fallT += dt;
                float th = fallTh;
                float acc = 13f * Mathf.Sin(Mathf.Max(th, 0.05f));
                fallThV += acc * dt;
                th += fallThV * dt;
                float lim = Mathf.PI * 0.5f;
                if (th >= lim)
                {
                    th = lim;
                    if (fallThV > 0.6f) fallThV = -fallThV * 0.18f;      // the bounce on landing
                    else fallThV = 0f;
                }
                fallTh = th;
                float deg = th * Mathf.Rad2Deg;
                float w = Smooth((deg - 25f) / 60f);
                var lie = fallFront ? KFrontLie : KBackLie;
                var k = Key.Lerp(KStand, lie, w);
                // The plank about a pivot at the feet; the knees fold a little mid-fall.
                float buckle = Mathf.Sin(th * 2f) * (0.12f + 0.1f * (1f - fallStrength));
                var pivot = new Vector3(0f, 0.04f, fallFront ? 0.05f : -0.05f);
                var hs = KStand.Hips - new Vector3(0f, buckle, 0f) - pivot;
                var rot = Ax(fallFront ? deg : -deg, X);
                var hp = pivot + rot * hs;
                hp.y = Mathf.Max(hp.y, lie.Hips.y * w);
                k.Hips = Vector3.Lerp(hp, lie.Hips, Smooth((deg - 72f) / 18f));
                k.HipsPitch = Mathf.Lerp(fallFront ? deg : -deg, lie.HipsPitch, Smooth((deg - 70f) / 20f));
                // Arms out to break the fall.
                float fl = Mathf.Sin(Mathf.Clamp01(deg / 90f) * Mathf.PI);
                k.HandL += new Vector3(-0.25f, 0.35f, fallFront ? 0.3f : 0.1f) * fl;
                k.HandR += new Vector3(0.25f, 0.4f, fallFront ? 0.3f : 0.1f) * fl;
                k.Spine += (fallFront ? -8f : 12f) * fl;
                k.Neck += (fallFront ? -10f : 14f) * fl;     // the chin tucks falling backwards
                Apply(k, fallPsi, gOff);
                if (deg >= 89.9f && Mathf.Abs(fallThV) < 0.01f && fallT > 0.35f)
                {
                    fallT = -1f; lieW = 1f; fallW = 0f; FallsCompleted++;
                }
                return;
            }
            if (getUpT >= 0f)
            {
                getUpT += dt;
                var keys = lyingFront ? KUpFront : KUpBack;
                float t = getUpT;
                int i = 0;
                while (i < KUpTimes.Length - 2 && t > KUpTimes[i + 1]) i++;
                float u = Smooth((t - KUpTimes[i]) / (KUpTimes[i + 1] - KUpTimes[i]));
                var k = Key.Lerp(keys[i], keys[i + 1], u);
                // Turn to face the way the body is facing by the time they stand.
                float psi = Mathf.LerpAngle(getUpPsi, 0f, Smooth((t - 0.45f) / 1.0f));
                fallPsi = psi;
                Apply(k, psi, gOff);
                lieW = 0f;
                if (t >= KUpTimes[KUpTimes.Length - 1]) { getUpT = -1f; GetUpsCompleted++; }
                return;
            }
            // Lying still: breathing, the odd twitch of a hand.
            var l = lyingFront ? KFrontLie : KBackLie;
            Apply(l, fallPsi, gOff);
            Rot(iChest, Ax(-1.5f * Mathf.Sin(breathPhase), X));
        }

        // ------------------------------------------------------------ cowering, surrendering

        void CowerPose()
        {
            float gOff = (G(root.position) - root.position.y) / Scale;
            Apply(KCower, 0f, gOff);
            // Trembling.
            Rot(iSpine, Ax(1.2f * Mathf.Sin(time * 23f), X) * Ax(0.8f * Mathf.Sin(time * 17f), Z));
        }

        void SurrenderPose(float handsUp, float kneel)
        {
            float gOff = (G(root.position) - root.position.y) / Scale;
            var a = Key.Lerp(KStand, KHandsUp, Smooth(handsUp));
            var k = Key.Lerp(a, KKneel, kneel);
            Apply(k, 0f, gOff);
        }
    }
}
