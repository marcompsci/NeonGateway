using UnityEngine;

namespace NeonGateway
{
    /// <summary>What a person does with their hands while standing (CrowdDirector picks one).</summary>
    public enum IdleActivity { None, Phone, ArmsFolded, HandsInPockets, Talking, Leaning, LookAround }

    /// <summary>
    /// Procedural animation for one person: bones are Transforms rotated every frame.
    ///
    /// Walking and running: the stride length comes from the real ground speed, and in stance
    /// each foot moves back under the body at exactly that speed, so feet don't slide. The feet
    /// strike heel first (toes up), roll flat, then peel off the ball (heel up, toes bent), arc
    /// forward in swing, and the legs reach them with two-bone IK. The pelvis bobs, sways, rolls
    /// and twists; the chest counter-rotates; arms swing against the legs. Standing: breathing,
    /// slow weight shifts and glances round; turning on the spot steps the feet round instead of
    /// spinning them. Also sitting at a wheel, a jab, falling down and lying there, fleeing.
    /// Mirrors Tools/people/pose.py (same numbers).
    /// </summary>
    public sealed class HumanAnimator
    {
        readonly Transform root;
        readonly Transform[] bones;
        readonly Vector3[] bindLocal;
        readonly HumanLibrary.Skeleton skel;
        readonly float armOut, legOut, footX;
        readonly int iHips, iSpine, iChest, iNeck, iHead;
        readonly int[] clav = new int[2], upper = new int[2], fore = new int[2], hand = new int[2];
        readonly int[] thigh = new int[2], shin = new int[2], foot = new int[2], toe = new int[2];
        readonly int[,] fing = new int[2, 10];
        readonly Quaternion[] loco, special;
        readonly Vector3[] locoPos = new Vector3[1];

        float phase, time, moving, run, sitW, downW, punchT = -1f, turnRate, lastYaw;
        float lastSp, accel, exertion, breathPhase;

        // ---- personality of movement (phase 10), proportions (phase 1), attention (11), idles (12)
        public struct Gait
        {
            public float Stride, Arm, Bounce, Sway, Lean, Elbow, ToeOut, Shoulders, HeadTilt, Cadence;
        }
        Gait gait = new Gait { Stride = 1f, Arm = 1f, Bounce = 1f, Sway = 1f, Cadence = 1f };
        public Gait Style { get => gait; set => gait = value; }

        /// <summary>World point to look at (null = none). Head and neck turn smoothly, eyes lead (HumanFace).</summary>
        public Vector3? LookTarget;
        float lookYaw, lookPitch, lookYawV, lookPitchV, lookW;
        public float LookYaw => lookYaw;
        public float LookPitch => lookPitch;
        public float LookWeight => lookW;

        public IdleActivity Idle = IdleActivity.None;
        IdleActivity shownIdle = IdleActivity.None;
        float idleW;
        public IdleActivity ShownIdle => idleW > 0.5f ? shownIdle : IdleActivity.None;
        public float IdleWeight => idleW * (1f - moving);
        public Transform Phone;                              // shown in the hand during IdleActivity.Phone
        readonly Quaternion[] armSave = new Quaternion[8];
        readonly Vector3[] bindOriginal;
        float stepT = -1f; int stepFoot; Vector3 stepFrom, stepTo;
        readonly Vector3[] plant = new Vector3[2];
        bool started, lastPunch;
        HumanMotion motion;
        readonly float stride;                              // age: shorter, slower steps
        readonly float hunch;

        // Heel and ball of the shoe sole relative to the ankle joint (from the skeleton: the
        // soles are on the ground in the bind pose).
        readonly Vector3 Heel, Ball;
        static readonly string[] FingerNames = { "thumb", "index", "middle", "ring", "pinky" };

        public bool Fleeing => motion == HumanMotion.Flee;
        public bool Punching => punchT >= 0f;
        public HumanMotion Motion => motion;
        public float Moving => moving;
        public float RunAmount => run;
        public float DownAmount => Smooth(downW);
        public float SitAmount => Smooth(sitW);

        public HumanAnimator(Transform root, Transform[] bones, HumanLibrary.Skeleton skel, ulong seed, float age)
        {
            this.root = root; this.bones = bones; this.skel = skel;
            bindLocal = new Vector3[bones.Length];
            bindOriginal = new Vector3[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                int p = skel.Parents[i];
                bindLocal[i] = skel.Bind[i] - (p >= 0 ? skel.Bind[p] : Vector3.zero);
                bindOriginal[i] = bindLocal[i];
            }
            armOut = skel.ArmOut * Mathf.Rad2Deg;
            legOut = skel.LegOut * Mathf.Rad2Deg;
            iHips = skel["hips"]; iSpine = skel["spine"]; iChest = skel["chest"]; iNeck = skel["neck"]; iHead = skel["head"];
            for (int s = 0; s < 2; s++)
            {
                string t = s == 0 ? "L" : "R";
                clav[s] = skel["clav" + t]; upper[s] = skel["upperArm" + t]; fore[s] = skel["forearm" + t]; hand[s] = skel["hand" + t];
                thigh[s] = skel["thigh" + t]; shin[s] = skel["shin" + t]; foot[s] = skel["foot" + t]; toe[s] = skel["toe" + t];
                for (int f = 0; f < 5; f++)
                {
                    fing[s, f * 2] = skel[FingerNames[f] + "1" + t];
                    fing[s, f * 2 + 1] = skel[FingerNames[f] + "2" + t];
                }
            }
            footX = Mathf.Abs(skel.Bind[thigh[1]].x) + 0.012f;
            var ank = skel.Bind[foot[1]];
            var toeJ = skel.Bind[toe[1]];
            Heel = new Vector3(0f, -ank.y, -0.05f);
            Ball = new Vector3(0f, -ank.y, Mathf.Max(0.08f, toeJ.z - ank.z));
            loco = new Quaternion[bones.Length];
            special = new Quaternion[bones.Length];
            phase = (seed % 97) / 97f * Mathf.PI * 2f;
            time = (seed % 13) * 1.7f;
            stride = Mathf.Lerp(1f, 0.85f, Mathf.Clamp01((age - 55f) / 25f));
            hunch = Mathf.Clamp01((age - 55f) / 25f) * 8f;
        }

        /// <summary>
        /// Realistic adult proportions on the shared skeleton: a smaller head (about 1/7.5 of the
        /// height instead of ~1/7), a longer neck, shoulder width, hand and foot size per person.
        /// Bone offsets and scales only; every mesh follows through skinning.
        /// </summary>
        public void SetProportions(float headScale, float neckLift, float shoulderWiden, float handScale, float footScale)
        {
            for (int i = 0; i < bones.Length; i++) { bindLocal[i] = bindOriginal[i]; bones[i].localScale = Vector3.one; }
            bindLocal[iHead] += new Vector3(0f, neckLift, 0f);
            bones[iHead].localScale = Vector3.one * headScale;
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                bindLocal[upper[s]] += new Vector3(side * shoulderWiden, 0f, 0f);
                bones[hand[s]].localScale = Vector3.one * handScale;
                bones[foot[s]].localScale = Vector3.one * footScale;
            }
            fs = footScale;
        }

        float fs = 1f;

        /// <summary>Forget the previous body's state (pooled views are reused for new people elsewhere).</summary>
        public void Restart()
        {
            started = false;
            Idle = IdleActivity.None; shownIdle = IdleActivity.None; idleW = 0f;
            LookTarget = null; lookYaw = lookPitch = lookYawV = lookPitchV = lookW = 0f;
            accel = 0f; exertion = 0f; stepT = -1f; punchT = -1f;
        }

        // ------------------------------------------------------------ helpers

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static Quaternion Ax(float deg, Vector3 axis) => Quaternion.AngleAxis(deg, axis);
        static readonly Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;

        void Rest()
        {
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localPosition = bindLocal[i];
                bones[i].localRotation = Quaternion.identity;
            }
            bones[upper[0]].localRotation = Ax(armOut, Z);
            bones[upper[1]].localRotation = Ax(-armOut, Z);
            bones[thigh[0]].localRotation = Ax(legOut, Z);
            bones[thigh[1]].localRotation = Ax(-legOut, Z);
        }

        /// <summary>Apply q after the bone's current local rotation (in the parent's frame).</summary>
        void Rot(int i, Quaternion q) => bones[i].localRotation = q * bones[i].localRotation;

        void SolveTwoBone(int a, int b, int c, Vector3 target, Vector3 pole)
        {
            Vector3 pa = bones[a].position, pb = bones[b].position, pc = bones[c].position;
            float lab = (pb - pa).magnitude, lbc = (pc - pb).magnitude;
            Vector3 to = target - pa;
            float d = Mathf.Clamp(to.magnitude, 0.01f, (lab + lbc) * 0.9995f);
            Vector3 dir = to.sqrMagnitude > 1e-8f ? to.normalized : Vector3.down;
            Vector3 pd = pole - dir * Vector3.Dot(pole, dir);
            pd = pd.sqrMagnitude > 1e-8f ? pd.normalized : root.forward;
            float cosA = Mathf.Clamp((lab * lab + d * d - lbc * lbc) / (2f * lab * d), -1f, 1f);
            Vector3 knee = pa + dir * (cosA * lab) + pd * (Mathf.Sqrt(1f - cosA * cosA) * lab);
            bones[a].rotation = Quaternion.FromToRotation(pb - pa, knee - pa) * bones[a].rotation;
            pb = bones[b].position; pc = bones[c].position;
            bones[b].rotation = Quaternion.FromToRotation(pc - pb, target - pb) * bones[b].rotation;
        }

        void Curl(int s, float c)
        {
            float side = s == 0 ? -1f : 1f;
            float[] k = { 0.85f, 1f, 1.05f, 1.1f };
            for (int f = 1; f < 5; f++)
            {
                Rot(fing[s, f * 2], Ax(-side * c * k[f - 1] * Mathf.Rad2Deg * 0.9f, Z));
                Rot(fing[s, f * 2 + 1], Ax(-side * c * k[f - 1] * Mathf.Rad2Deg * 1.1f, Z));
            }
            float g = Mathf.Clamp01((c - 0.3f) / 1.0f);
            Rot(fing[s, 0], Ax(-side * (8f + 22f * g), Z) * Ax(side * 10f * g, Y));
            Rot(fing[s, 1], Ax(-side * (10f + 30f * g), Z));
        }

        Vector3 ToWorld(Vector3 local) => root.TransformPoint(local);

        // ------------------------------------------------------------ per frame

        public void Update(float speed, HumanMotion m, float dt, Vector3 lookDir)
        {
            float scale = Mathf.Max(0.01f, root.lossyScale.y);
            float sp = Mathf.Max(0f, speed) / scale;          // skeleton metres per second
            bool first = !started;
            started = true;
            // A jab plays once each time Punch starts, then the body returns to standing.
            bool punch = m == HumanMotion.Punch;
            if (punch && !lastPunch) punchT = 0f;
            lastPunch = punch;
            motion = punch ? HumanMotion.Stand : m;
            if (punchT >= 0f) { punchT += dt; if (punchT > 0.45f) punchT = -1f; }
            time += dt;

            // Turning rate (for leaning into turns and stepping round on the spot).
            float yaw = root.eulerAngles.y;
            if (!first && dt > 0f) turnRate = Mathf.Lerp(turnRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, 1f - Mathf.Exp(-dt * 8f));
            lastYaw = yaw;

            bool loc = motion == HumanMotion.Walk || motion == HumanMotion.Run || motion == HumanMotion.Flee || motion == HumanMotion.Stand;
            float wantMove = loc ? Smooth((sp - 0.1f) / 0.5f) : 0f;
            float wantRun = motion == HumanMotion.Run || motion == HumanMotion.Flee ? Mathf.Max(Smooth((sp - 2.3f) / 1.4f), 0.35f) : Smooth((sp - 2.3f) / 1.4f);
            float k = first ? 1f : 1f - Mathf.Exp(-dt * 7f);
            moving += (wantMove - moving) * k;
            run += (wantRun - run) * k;
            sitW += ((motion == HumanMotion.Sit ? 1f : 0f) - sitW) * (first ? 1f : 1f - Mathf.Exp(-dt * 6f));
            float downTarget = motion == HumanMotion.Down ? 1f : 0f;
            downW = first ? downTarget : Mathf.MoveTowards(downW, downTarget, dt / (downTarget > downW ? 0.55f : 0.9f));

            // Acceleration (lean into starts, settle back on stops) and exertion (breathing).
            if (!first && dt > 0f) accel = Mathf.Lerp(accel, (sp - lastSp) / dt, 1f - Mathf.Exp(-dt * 6f));
            lastSp = sp;
            exertion = Mathf.Clamp01(exertion + dt * (run * moving * 0.12f - 0.03f));
            breathPhase += dt * Mathf.Lerp(1.6f, 4.2f, exertion) * gait.Cadence;

            // Idle activity cross-fade (only while standing).
            if (Idle != shownIdle)
            {
                idleW = Mathf.MoveTowards(idleW, 0f, dt * 2.5f);
                if (idleW <= 0f) shownIdle = Idle;
            }
            else idleW = Mathf.MoveTowards(idleW, shownIdle == IdleActivity.None ? 0f : 1f, dt * 1.6f);

            // Locomotion (always computed; the special poses blend over it).
            Locomotion(sp, dt, first);
            float iw = Smooth(idleW) * (1f - Smooth(moving * 1.6f)) * (1f - sitW) * (1f - downW);
            if (iw > 0.001f && punchT < 0f) IdlePose(shownIdle, iw);
            if (Phone != null) Phone.gameObject.SetActive(shownIdle == IdleActivity.Phone && iw > 0.4f);
            for (int i = 0; i < bones.Length; i++) loco[i] = bones[i].localRotation;
            locoPos[0] = bones[iHips].localPosition;

            float sitBlend = Smooth(sitW), downBlend = Smooth(downW);
            if (sitBlend > 0.001f)
            {
                Sit();
                Blend(sitBlend);
                for (int i = 0; i < bones.Length; i++) loco[i] = bones[i].localRotation;
                locoPos[0] = bones[iHips].localPosition;
            }
            if (downBlend > 0.001f)
            {
                Down();
                Blend(downBlend);
            }
            Attention(dt, first, downBlend);
        }

        // ------------------------------------------------------------ attention

        static float Spring(float x, ref float v, float target, float omega, float dt)
        {
            // Critically damped spring: quick, no overshoot (a head turn takes ~0.3 s).
            float f = 1f + 2f * dt * omega, oo = omega * omega, hoo = dt * oo, hhoo = dt * hoo;
            float det = 1f / (f + hhoo);
            float x2 = (f * x + dt * v + hhoo * target) * det;
            v = (v + hoo * (target - x)) * det;
            return x2;
        }

        void Attention(float dt, bool first, float down)
        {
            float wantW = 0f, yawT = 0f, pitchT = 0f;
            if (LookTarget.HasValue && down < 0.5f)
            {
                var hp = bones[iHead].position;
                var d = Quaternion.Inverse(root.rotation) * (LookTarget.Value - hp);
                float flat = new Vector2(d.x, d.z).magnitude;
                yawT = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                pitchT = Mathf.Atan2(d.y, Mathf.Max(0.05f, flat)) * Mathf.Rad2Deg;
                // Behind the shoulder: lose interest rather than snap the neck round.
                if (Mathf.Abs(yawT) < 115f) wantW = 1f;
                yawT = Mathf.Clamp(yawT, -75f, 75f);
                pitchT = Mathf.Clamp(pitchT, -35f, 30f);
                if (motion == HumanMotion.Sit) { yawT *= 0.6f; pitchT *= 0.5f; }
            }
            float omega = 8.5f;
            if (first) { lookYaw = yawT * wantW; lookPitch = pitchT * wantW; lookW = wantW; }
            lookW = Mathf.MoveTowards(lookW, wantW, dt * 2f);
            lookYaw = Spring(lookYaw, ref lookYawV, yawT * wantW, omega, dt);
            lookPitch = Spring(lookPitch, ref lookPitchV, pitchT * wantW, omega, dt);
            float y = lookYaw, p = lookPitch;
            if (Mathf.Abs(y) < 0.01f && Mathf.Abs(p) < 0.01f) return;
            Rot(iChest, Ax(y * 0.18f, Y));
            Rot(iNeck, Ax(y * 0.34f, Y) * Ax(-p * 0.4f, X));
            Rot(iHead, Ax(y * 0.48f, Y) * Ax(-p * 0.6f, X));
        }

        // ------------------------------------------------------------ idle activities

        void ArmIK(int s, Vector3 local, Vector3 pole, float w, float curl)
        {
            int a = upper[s], b = fore[s], c = hand[s];
            var qa = bones[a].localRotation; var qb = bones[b].localRotation; var qc = bones[c].localRotation;
            SolveTwoBone(a, b, c, ToWorld(local), root.rotation * pole);
            bones[a].localRotation = Quaternion.Slerp(qa, bones[a].localRotation, w);
            bones[b].localRotation = Quaternion.Slerp(qb, bones[b].localRotation, w);
            bones[c].localRotation = qc;
            if (curl >= 0f)
            {
                var keep = new Quaternion[10];
                for (int f = 0; f < 10; f++) keep[f] = bones[fing[s, f]].localRotation;
                for (int f = 0; f < 10; f++) bones[fing[s, f]].localRotation = Quaternion.identity;
                Curl(s, curl);
                for (int f = 0; f < 10; f++) bones[fing[s, f]].localRotation = Quaternion.Slerp(keep[f], bones[fing[s, f]].localRotation, w);
            }
        }

        void IdlePose(IdleActivity a, float w)
        {
            float t = time;
            switch (a)
            {
                case IdleActivity.Phone:
                {
                    // Phone held in the right hand at chest height, thumb scrolling, head down.
                    ArmIK(1, new Vector3(0.05f, 1.17f + 0.005f * Mathf.Sin(t * 0.7f), 0.24f), new Vector3(1f, -1.2f, -0.6f), w, 0.9f);
                    ArmIK(0, new Vector3(-0.02f, 1.11f, 0.2f), new Vector3(-1f, -1.2f, -0.5f), w * 0.75f, 0.6f);
                    Rot(fing[1, 1], Ax(-18f * Mathf.Max(0f, Mathf.Sin(t * 3.1f)) * w, Z));
                    Rot(iNeck, Ax(12f * w, X));
                    Rot(iHead, Ax(20f * w, X) * Ax(-4f * w, Y));
                    break;
                }
                case IdleActivity.ArmsFolded:
                    ArmIK(1, new Vector3(-0.09f, 1.205f, 0.13f), new Vector3(1f, -0.5f, 0.1f), w, 0.9f);
                    ArmIK(0, new Vector3(0.1f, 1.185f, 0.15f), new Vector3(-1f, -0.5f, 0.1f), w, 1.0f);
                    Rot(iChest, Ax(-2f * w, X));
                    Rot(iHead, Ax(-3f * w, X));
                    break;
                case IdleActivity.HandsInPockets:
                    for (int s = 0; s < 2; s++)
                    {
                        float side = s == 0 ? -1f : 1f;
                        ArmIK(s, new Vector3(side * 0.165f, 0.93f, 0.045f), new Vector3(side * 0.6f, 0f, -1f), w, 1.1f);
                    }
                    Rot(clav[0], Ax(-3f * w, Z)); Rot(clav[1], Ax(3f * w, Z));
                    break;
                case IdleActivity.Talking:
                    for (int s = 0; s < 2; s++)
                    {
                        float side = s == 0 ? -1f : 1f;
                        float g1 = Mathf.Sin(t * 2.3f + s * 1.9f), g2 = Mathf.Sin(t * 1.3f + s * 0.7f);
                        float up = Mathf.Max(0f, Mathf.Sin(t * 0.8f + s * 2.6f));
                        var tgt = new Vector3(side * (0.14f + 0.04f * g2), 1.0f + 0.08f * up + 0.03f * g1, 0.2f + 0.05f * up);
                        ArmIK(s, tgt, new Vector3(side * 1f, -1f, -0.4f), w * (0.55f + 0.45f * up), 0.35f + 0.3f * Mathf.Max(0f, g1));
                    }
                    Rot(iHead, Ax(3f * Mathf.Sin(t * 2.7f) * w, X) * Ax(5f * Mathf.Sin(t * 0.9f) * w, Y));
                    break;
                case IdleActivity.Leaning:
                {
                    // Hip-shot stance: weight on the right leg, hip out, hand on the hip.
                    bones[iHips].localPosition += new Vector3(0.035f * w, -0.012f * w, 0f);
                    Rot(iHips, Ax(-5f * w, Z));
                    Rot(iSpine, Ax(3f * w, Z));
                    Rot(iChest, Ax(3f * w, Z));
                    Rot(iHead, Ax(-3f * w, Z));
                    ArmIK(1, new Vector3(0.19f, 1.0f, -0.01f), new Vector3(1f, 0.2f, -0.6f), w, 0.7f);
                    break;
                }
                case IdleActivity.LookAround:
                    Rot(iNeck, Ax(18f * Mathf.Sin(t * 0.37f) * w, Y));
                    Rot(iHead, Ax(14f * Mathf.Sin(t * 0.37f + 0.4f) * w, Y) * Ax(-4f * Mathf.Sin(t * 0.23f) * w, X));
                    break;
            }
        }

        void Blend(float w)
        {
            for (int i = 0; i < bones.Length; i++) special[i] = bones[i].localRotation;
            var hp = bones[iHips].localPosition;
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localPosition = bindLocal[i];
                bones[i].localRotation = Quaternion.Slerp(loco[i], special[i], w);
            }
            bones[iHips].localPosition = Vector3.Lerp(locoPos[0], hp, w);
        }

        void Locomotion(float sp, float dt, bool first)
        {
            Rest();
            float mv = moving, rn = run;
            float step = Mathf.Clamp(0.32f + 0.30f * sp, 0.42f, 1.6f) * stride * gait.Stride;
            if (sp > 0.05f) phase += Mathf.PI * sp * dt / step;
            phase = Mathf.Repeat(phase, Mathf.PI * 2f);
            float ph = phase;
            float stance = Mathf.Lerp(0.62f, 0.36f, rn);
            float D = stance * 2f * step * Mathf.Min(1f, sp / Mathf.Max(0.3f, sp)) * mv;
            float lift = Mathf.Lerp(0.075f, 0.20f, rn) * mv;
            float thS = Mathf.Lerp(14f, 8f, rn), thT = Mathf.Lerp(32f, 40f, rn);
            bool flee = motion == HumanMotion.Flee;

            // Pelvis: lower with speed, bob, sway, roll and twist; weight shifts when idle.
            float drop = mv * Mathf.Lerp(0.035f, 0.055f, rn);
            float bob = mv * gait.Bounce * Mathf.Lerp(0.016f * Mathf.Cos(2f * (ph - 0.6f * Mathf.PI)), 0.035f * Mathf.Cos(2f * (ph - 0.86f * Mathf.PI)), rn);
            float breath = Mathf.Sin(breathPhase);
            float idle = 1f - mv;
            float shift = idle * 0.022f * Mathf.Sin(time * 0.37f + 1.1f);
            float sway = mv * -0.012f * gait.Sway * Mathf.Sin(ph) * (1f - rn);
            bones[iHips].localPosition = bindLocal[iHips] + new Vector3(shift + sway, -drop + bob - idle * 0.012f, 0f);
            float pyaw = mv * 6f * Mathf.Lerp(1f, gait.Sway, 0.6f) * Mathf.Cos(ph) * (1f - 0.4f * rn);
            float proll = mv * -4f * gait.Sway * Mathf.Sin(ph) * (1f - 0.5f * rn) - idle * shift * 60f;
            float turnLean = Mathf.Clamp(-turnRate * 0.05f * mv * (0.4f + 0.6f * rn), -10f, 10f);
            Rot(iHips, Ax(pyaw, Y) * Ax(proll + turnLean, Z));
            float startLean = Mathf.Clamp(accel * 2.2f, -5f, 7f) * Mathf.Max(mv, 0.3f);
            float lean = mv * Mathf.Lerp(3f, 11f, rn) + hunch + gait.Lean + startLean;
            Rot(iSpine, Ax(lean * 0.6f, X) * Ax(-proll * 0.6f, Z));
            float breathAmp = Mathf.Lerp(1.2f, 3.2f, exertion) * (1f - 0.5f * mv);
            Rot(iChest, Ax(-pyaw * 1.6f, Y) * Ax(lean * 0.4f - breathAmp * breath, X));
            // Looking: a slow idle glance, into turns when moving.
            float look = idle * (1f - lookW) * 22f * Mathf.Sin(time * 0.23f) * Mathf.Sin(time * 0.11f + 0.7f) + Mathf.Clamp(turnRate * 0.12f, -25f, 25f);
            Rot(iNeck, Ax(pyaw * 0.5f + look * 0.4f, Y));
            Rot(iHead, Ax(look * 0.6f, Y) * Ax(-lean * 0.7f + idle * 3f * Mathf.Sin(time * 0.3f) + hunch * 0.3f, X) * Ax(gait.HeadTilt, Z));
            float cb = breathAmp * 0.8f * breath;
            Rot(clav[0], Ax(-(mv * 1.5f * Mathf.Cos(ph) + cb), Z) * Ax(gait.Shoulders, Y));
            Rot(clav[1], Ax(mv * 1.5f * Mathf.Cos(ph) + cb, Z) * Ax(-gait.Shoulders, Y));

            // Arms swing against the legs; elbows bend more running; fists when running.
            float A = mv * Mathf.Lerp(16f * gait.Arm, 42f, rn) * (flee ? 1.25f : 1f);
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                float sw = side * -A * Mathf.Cos(ph);
                float outA = side * Mathf.Lerp(7f, 12f, rn) + (flee ? side * 10f : 0f);
                Rot(upper[s], Ax(sw, X) * Ax(outA, Z));
                float fwd = A > 0.001f ? Mathf.Max(0f, -sw) / A : 0f;
                float elbow = Mathf.Lerp(12f + gait.Elbow + 14f * fwd * mv, 88f + 10f * fwd, rn * (flee ? 0.6f : 1f)) + idle * 3f * breath;
                Rot(fore[s], Ax(-elbow, X));
                Rot(hand[s], Ax(-6f, X));
                float c = Mathf.Lerp(0.35f, 1.25f, rn) + 0.04f * Mathf.Sin(time * 0.9f + s);
                Curl(s, c);
            }

            // Punch: guard up, then the right hand snaps out and back.
            if (punchT >= 0f)
            {
                float g = Mathf.Sin(Mathf.PI * Mathf.Clamp01(punchT / 0.45f));
                float j = Mathf.Sin(Mathf.PI * Mathf.Clamp01((punchT - 0.06f) / 0.26f));
                var ur = Ax(-(52f + 36f * j), X) * Ax(-armOut + 6f, Z);
                var ul = Ax(-58f, X) * Ax(armOut - 4f, Z) * Ax(-12f, Y);
                bones[upper[1]].localRotation = Quaternion.Slerp(bones[upper[1]].localRotation, ur, g);
                bones[upper[0]].localRotation = Quaternion.Slerp(bones[upper[0]].localRotation, ul, g);
                bones[fore[1]].localRotation = Quaternion.Slerp(bones[fore[1]].localRotation, Ax(-(115f * (1f - j) + 6f), X), g);
                bones[fore[0]].localRotation = Quaternion.Slerp(bones[fore[0]].localRotation, Ax(-118f, X), g);
                Rot(iChest, Ax(-16f * j * g, Y));
                Rot(iHips, Ax(-6f * j * g, Y));
                for (int s = 0; s < 2; s++)
                {
                    for (int f = 0; f < 10; f++) bones[fing[s, f]].localRotation = Quaternion.identity;
                    Curl(s, Mathf.Lerp(0.6f, 1.55f, g));
                }
            }

            // Feet. In stance a foot's ground point moves back at the walking speed exactly; in
            // swing it arcs forward. Standing, feet stay planted in the world and step round when
            // the body turns or drifts away from them.
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                float p = Mathf.Repeat((ph + (s == 0 ? 0f : Mathf.PI)) / (Mathf.PI * 2f), 1f);
                float z, y, a;
                if (p < stance)
                {
                    float u = p / stance;
                    z = D / 2f - D * u;
                    y = 0f;
                    a = thS * (1f - Smooth(u / 0.16f)) - thT * Smooth((u - 0.55f) / 0.45f);
                }
                else
                {
                    float u = (p - stance) / (1f - stance);
                    float e = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * u);
                    z = -D / 2f + D * e;
                    y = lift * Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.8f);
                    a = Mathf.Lerp(-thT, thS, Smooth((u - 0.1f) / 0.85f));
                }
                a *= mv;
                var cycle = new Vector3(side * footX, y, z);
                // Planted (idle) target, in body space.
                var rest = new Vector3(side * footX, 0f, 0f);
                if (first || mv > 0.6f || motion == HumanMotion.Sit || motion == HumanMotion.Down)
                {
                    plant[s] = ToWorld(new Vector3(cycle.x, 0f, cycle.z));
                }
                var planted = root.InverseTransformPoint(plant[s]);
                planted.y = 0f;
                float stepLift = 0f;
                if (stepT >= 0f && stepFoot == s)
                {
                    stepT += dt / 0.3f;
                    float e = Smooth(stepT);
                    plant[s] = Vector3.Lerp(stepFrom, stepTo, e);
                    planted = root.InverseTransformPoint(plant[s]);
                    planted.y = 0f;
                    stepLift = 0.06f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(stepT));
                    if (stepT >= 1f) stepT = -1f;
                }
                var target = Vector3.Lerp(new Vector3(planted.x, stepLift, planted.z), cycle, mv);
                float ga = a;
                Vector3 ankle;
                var ground = target;
                var ra = Ax(-ga, X);
                var heel = Heel * fs; var ball = Ball * fs;
                ankle = ga >= 0f ? new Vector3(ground.x, ground.y, ground.z + heel.z) + ra * -heel
                                 : new Vector3(ground.x, ground.y, ground.z + ball.z) + ra * -ball;
                var tgt = ToWorld(ankle);
                var pole = root.rotation * new Vector3(side * 0.15f, 0f, 1f);
                SolveTwoBone(thigh[s], shin[s], foot[s], tgt, pole);
                bones[foot[s]].rotation = root.rotation * Ax(side * gait.ToeOut, Y) * Ax(-ga, X);
                float toeA = p < stance ? Mathf.Min(0f, ga) : 0.3f * Mathf.Min(0f, ga);
                bones[toe[s]].localRotation = Ax(toeA, X);
            }
            // Idle: if a planted foot has drifted from where it belongs (the body turned or
            // moved), step it back under the body, one foot at a time.
            if (mv < 0.4f && stepT < 0f && motion != HumanMotion.Sit && motion != HumanMotion.Down)
            {
                int worst = -1; float worstD = 0.13f;
                for (int s = 0; s < 2; s++)
                {
                    var want = ToWorld(new Vector3((s == 0 ? -1f : 1f) * footX, 0f, 0f));
                    float d = Vector3.Distance(new Vector3(plant[s].x, 0f, plant[s].z), new Vector3(want.x, 0f, want.z));
                    if (d > worstD) { worstD = d; worst = s; }
                }
                if (worst >= 0)
                {
                    stepFoot = worst; stepT = 0f;
                    stepFrom = plant[worst];
                    stepTo = ToWorld(new Vector3((worst == 0 ? -1f : 1f) * footX, 0f, 0f));
                }
            }
        }

        /// <summary>In a car seat: hips at the root, knees forward, hands on the wheel ~0.45 m
        /// ahead and 0.25 m up.</summary>
        void Sit()
        {
            Rest();
            bones[iHips].localPosition = Vector3.zero;
            Rot(iSpine, Ax(-12f, X));
            Rot(iChest, Ax(2f, X));
            float breath = Mathf.Sin(breathPhase);
            Rot(iChest, Ax(-1f * breath, X));
            Rot(iNeck, Ax(Mathf.Clamp(turnRate * 0.15f, -30f, 30f), Y));
            Rot(iHead, Ax(8f, X));
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                Rot(thigh[s], Ax(-82f, X) * Ax(side * 4f, Z));
                Rot(shin[s], Ax(75f, X));
                Rot(foot[s], Ax(-8f, X));
            }
            float steer = Mathf.Clamp(turnRate * 0.004f, -0.06f, 0.06f);
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                var tgt = ToWorld(new Vector3(side * 0.17f, 0.27f + side * -steer, 0.43f));
                var pole = root.rotation * new Vector3(side * 0.8f, -1f, -0.2f);
                SolveTwoBone(upper[s], fore[s], hand[s], tgt, pole);
                Curl(s, 1.2f);
            }
        }

        /// <summary>Lying on the back on the ground, limbs loose.</summary>
        void Down()
        {
            Rest();
            bones[iHips].localPosition = new Vector3(0f, 0.11f, 0f);
            Rot(iHips, Ax(-88f, X) * Ax(4f, Z));
            Rot(iSpine, Ax(2f, X));
            Rot(iHead, Ax(-6f, X) * Ax(24f, Y));
            Rot(upper[0], Ax(-8f, X) * Ax(-35f, Z));
            Rot(upper[1], Ax(-12f, X) * Ax(30f, Z));
            Rot(fore[0], Ax(-25f, X));
            Rot(fore[1], Ax(-40f, X));
            Rot(thigh[0], Ax(-8f, X) * Ax(-6f, Z));
            Rot(thigh[1], Ax(-28f, X) * Ax(5f, Z));
            Rot(shin[0], Ax(10f, X));
            Rot(shin[1], Ax(48f, X));
            Rot(foot[0], Ax(30f, X));
            Rot(foot[1], Ax(20f, X));
            Curl(0, 0.5f); Curl(1, 0.6f);
        }
    }
}
