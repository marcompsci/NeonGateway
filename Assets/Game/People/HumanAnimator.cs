using System;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>What a person does with their hands while standing (CrowdDirector picks one).</summary>
    public enum IdleActivity { None, Phone, ArmsFolded, HandsInPockets, Talking, Leaning, LookAround }

    /// <summary>Something carried in the hand while walking (CrowdDirector picks one).</summary>
    public enum CarryKind { None, Coffee, Bag, Phone }

    /// <summary>The punches the brawl animation throws (the sim's strike is one fist; the look varies).</summary>
    public enum StrikeMove { Jab, Cross, LeadHook, RearHook, Uppercut }

    /// <summary>
    /// Procedural animation for one person: bones are Transforms rotated every frame (no clips).
    ///
    /// Round 4 (animation realism). Locomotion: stride length and cadence follow the real ground
    /// speed through walk, jog, run and sprint; each foot is planted in the world for its whole
    /// stance (heel strike, roll, toe-off) and swings along a world-space arc to a landing point
    /// ahead, so feet never slide; starts lift the trailing foot first, stops take one or two
    /// settling steps, and turning on the spot steps the feet round (pivot steps). The body leans
    /// into turns and accelerations through damped springs. Ground: each foot finds the ground
    /// under it (kerbs, steps) and the pelvis drops so the lower foot can reach. On top of that:
    /// a driver at a real steering wheel and a rider on a bike, getting into and out of seats,
    /// reactions (flinch, dodge, hit, stagger), a ragdoll-lite fall, lying and getting up, a boxing
    /// guard and punch combos, cowering, surrendering, sitting on benches, carrying things, and
    /// idles. See HumanAnimatorPoses.cs and HumanAnimatorActions.cs for those parts.
    /// </summary>
    public sealed partial class HumanAnimator
    {
        readonly Transform root;
        readonly Transform[] bones;
        readonly Vector3[] bindLocal;
        readonly HumanLibrary.Skeleton skel;
        readonly float armOut, legOut, footX, thighLen, shinLen, upperLen, foreLen;
        readonly int iHips, iSpine, iChest, iNeck, iHead;
        readonly int[] clav = new int[2], upper = new int[2], fore = new int[2], hand = new int[2];
        readonly int[] thigh = new int[2], shin = new int[2], foot = new int[2], toe = new int[2];
        readonly int[,] fing = new int[2, 10];
        readonly int[] legSide;                              // -1 not a leg bone, 0 left, 1 right
        readonly Quaternion[] loco, special;
        readonly Quaternion[] fingKeep = new Quaternion[10];
        readonly Vector3[] locoPos = new Vector3[1];

        float phase, time, moving, run, sprint, sitW, rideW, seatW, cowerW, surrenderW, punchT = -1f, turnRate, lastYaw;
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
        /// <summary>How fast the head is turning (deg/s): the eyes lead big turns (HumanFace).</summary>
        public float LookYawVelocity => lookYawV;

        public IdleActivity Idle = IdleActivity.None;
        IdleActivity shownIdle = IdleActivity.None;
        float idleW;
        public IdleActivity ShownIdle => idleW > 0.5f ? shownIdle : IdleActivity.None;
        public float IdleWeight => idleW * (1f - moving);
        public Transform Phone;                              // shown in the hand during IdleActivity.Phone
        /// <summary>Talking idle: speaking (gestures) or listening (nods). Turn-taking is CrowdDirector's.</summary>
        public bool Speaking = true;
        /// <summary>Something carried while walking (cup, bag or phone): arm held, swing damped.</summary>
        public CarryKind Carry = CarryKind.None;
        /// <summary>Walking with someone and talking: an occasional hand gesture while walking.</summary>
        public float WalkTalk;
        readonly float[] bindHipsY = new float[1];
        bool started, lastPunch;
        HumanMotion motion;
        readonly float stride;                              // age: shorter, slower steps
        readonly float hunch;

        // Heel and ball of the shoe sole relative to the ankle joint (from the skeleton: the
        // soles are on the ground in the bind pose).
        readonly Vector3 Heel, Ball;
        static readonly string[] FingerNames = { "thumb", "index", "middle", "ring", "pinky" };

        public bool Fleeing => motion == HumanMotion.Flee;
        public bool Punching => strikeT >= 0f;
        public HumanMotion Motion => motion;
        public float Moving => moving;
        public float RunAmount => run;
        public float SprintAmount => sprint;
        public float DownAmount => Mathf.Max(lieW, fallW);
        public float SitAmount => Smooth(Mathf.Max(sitW, Mathf.Max(rideW, seatW)));
        /// <summary>Ground speed the animation is using (m/s, world).</summary>
        public float GroundSpeed => spUsed * Mathf.Max(0.01f, root.lossyScale.y);
        /// <summary>Gait cycle (radians) - walking partners nudge theirs together (CrowdDirector).</summary>
        public float Phase => phase;
        /// <summary>The trust flag: when false the ground speed is measured from how the body really moved.</summary>
        public bool TrustSpeed = true;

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
            legSide = new int[bones.Length];
            for (int i = 0; i < legSide.Length; i++) legSide[i] = -1;
            for (int s = 0; s < 2; s++)
            {
                string t = s == 0 ? "L" : "R";
                clav[s] = skel["clav" + t]; upper[s] = skel["upperArm" + t]; fore[s] = skel["forearm" + t]; hand[s] = skel["hand" + t];
                thigh[s] = skel["thigh" + t]; shin[s] = skel["shin" + t]; foot[s] = skel["foot" + t]; toe[s] = skel["toe" + t];
                legSide[thigh[s]] = s; legSide[shin[s]] = s; legSide[foot[s]] = s; legSide[toe[s]] = s;
                for (int f = 0; f < 5; f++)
                {
                    fing[s, f * 2] = skel[FingerNames[f] + "1" + t];
                    fing[s, f * 2 + 1] = skel[FingerNames[f] + "2" + t];
                }
            }
            footX = Mathf.Abs(skel.Bind[thigh[1]].x) + 0.012f;
            thighLen = (skel.Bind[shin[1]] - skel.Bind[thigh[1]]).magnitude;
            shinLen = (skel.Bind[foot[1]] - skel.Bind[shin[1]]).magnitude;
            upperLen = (skel.Bind[fore[1]] - skel.Bind[upper[1]]).magnitude;
            foreLen = (skel.Bind[hand[1]] - skel.Bind[fore[1]]).magnitude;
            bindHipsY[0] = skel.Bind[iHips].y;
            var ank = skel.Bind[foot[1]];
            var toeJ = skel.Bind[toe[1]];
            Heel = new Vector3(0f, -ank.y, -0.05f);
            Ball = new Vector3(0f, -ank.y, Mathf.Max(0.08f, toeJ.z - ank.z));
            loco = new Quaternion[bones.Length];
            special = new Quaternion[bones.Length];
            phase = (seed % 97) / 97f * Mathf.PI * 2f;
            time = (seed % 13) * 1.7f;
            rng = (uint)(seed * 2654435761UL) | 1u;
            stride = Mathf.Lerp(1f, 0.85f, Mathf.Clamp01((age - 55f) / 25f));
            hunch = Mathf.Clamp01((age - 55f) / 25f) * 8f;
        }

        readonly Vector3[] bindOriginal;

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
            accel = 0f; exertion = 0f; stepFoot = -1; punchT = -1f;
            Carry = CarryKind.None; WalkTalk = 0f; Speaking = true; TrustSpeed = true;
            ResetActions();
            ResetParkour();   // Round 9 movement
            ResetGun();   // Round 9
            ResetLife10();   // Round 10
            Controls = HumanControls.None;
            Drive = default;
        }

        // ------------------------------------------------------------ helpers

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static Quaternion Ax(float deg, Vector3 axis) => Quaternion.AngleAxis(deg, axis);
        static readonly Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
        uint rng;
        float Rand() { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return (rng & 0xFFFFFF) / 16777216f; }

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

        static readonly float[] CurlK = { 0.85f, 1f, 1.05f, 1.1f };

        void Curl(int s, float c)
        {
            float side = s == 0 ? -1f : 1f;
            for (int f = 1; f < 5; f++)
            {
                Rot(fing[s, f * 2], Ax(-side * c * CurlK[f - 1] * Mathf.Rad2Deg * 0.9f, Z));
                Rot(fing[s, f * 2 + 1], Ax(-side * c * CurlK[f - 1] * Mathf.Rad2Deg * 1.1f, Z));
            }
            float g = Mathf.Clamp01((c - 0.3f) / 1.0f);
            Rot(fing[s, 0], Ax(-side * (8f + 22f * g), Z) * Ax(side * 10f * g, Y));
            Rot(fing[s, 1], Ax(-side * (10f + 30f * g), Z));
        }

        /// <summary>Fingers to a fresh curl `c` (replacing whatever they had), blended by w.</summary>
        void SetCurl(int s, float c, float w)
        {
            if (w <= 0.001f) return;
            for (int f = 0; f < 10; f++) fingKeep[f] = bones[fing[s, f]].localRotation;
            for (int f = 0; f < 10; f++) bones[fing[s, f]].localRotation = Quaternion.identity;
            Curl(s, c);
            if (w < 0.999f)
                for (int f = 0; f < 10; f++) bones[fing[s, f]].localRotation = Quaternion.Slerp(fingKeep[f], bones[fing[s, f]].localRotation, w);
        }

        Vector3 ToWorld(Vector3 local) => root.TransformPoint(local);
        float Scale => Mathf.Max(0.01f, root.lossyScale.y);

        /// <summary>Ground height (world y) under a world point: the city's kerbs and steps, or flat at the feet.</summary>
        float G(Vector3 w) => Ground != null && !Cheap ? Ground(w) : root.position.y;

        /// <summary>Ground height lookup (set by HumanView from HumanView.GroundHeight); null = flat.</summary>
        public Func<Vector3, float> Ground;
        /// <summary>Far crowd level of detail: skip the ground probes and finger work.</summary>
        public bool Cheap;

        // ------------------------------------------------------------ per frame

        float spUsed;
        Vector3 lastRootPos, moveDirL = Vector3.forward;
        HumanMotion lastMotion;

        public void Update(float speed, HumanMotion m, float dt, Vector3 lookDir)
        {
            float scale = Scale;
            bool fresh = !started;
            bool first = fresh;
            started = true;
            time += dt;

            // Ground velocity from how the root really moved (teleports re-plant everything).
            var rp = root.position;
            Vector3 vel = Vector3.zero;
            if (!first && dt > 1e-5f)
            {
                var d = rp - lastRootPos; d.y = 0f;
                float lim = 2.5f + Mathf.Max(0f, speed) * dt * 4f;
                if (d.magnitude > lim) first = true;
                else vel = d / dt;
            }
            lastRootPos = rp;
            float measured = vel.magnitude / scale;
            if (first) measSp = Mathf.Max(0f, speed) / scale;
            else measSp += (measured - measSp) * (1f - Mathf.Exp(-dt * 12f));
            if (measured > 0.2f)
            {
                var dl = Quaternion.Inverse(Quaternion.Euler(0f, root.eulerAngles.y, 0f)) * (vel / (measured * scale));
                dl.y = 0f;
                moveDirL = first ? dl.normalized : Vector3.Slerp(moveDirL, dl.normalized, 1f - Mathf.Exp(-dt * 10f));
            }
            else moveDirL = Vector3.Slerp(moveDirL, Vector3.forward, 1f - Mathf.Exp(-dt * 3f));
            float sp = TrustSpeed ? Mathf.Max(0f, speed) / scale : measSp;
            spUsed = sp;

            // Motion changes: falling down, getting up, a punch each time Punch starts.
            // (A teleport re-plants the feet but keeps what the body is doing: a knocked-out player
            // put back at the safehouse gets up there.)
            if (m == HumanMotion.Down)
            {
                if (lastMotion != HumanMotion.Down || fresh) StartFall(fresh);
            }
            else if (lastMotion == HumanMotion.Down && !fresh) StartGetUp();
            else if (fresh) { lieW = 0f; fallT = -1f; getUpT = -1f; }
            lastMotion = m;
            bool punch = m == HumanMotion.Punch;
            if (punch && !lastPunch) StartStrike();
            lastPunch = punch;
            motion = punch ? HumanMotion.Stand : m;

            // Turning rate (for leaning into turns and stepping round on the spot).
            float yaw = root.eulerAngles.y;
            if (!first && dt > 0f) turnRate = Mathf.Lerp(turnRate, Mathf.DeltaAngle(lastYaw, yaw) / dt, 1f - Mathf.Exp(-dt * 8f));
            lastYaw = yaw;

            bool loc = motion == HumanMotion.Walk || motion == HumanMotion.Run || motion == HumanMotion.Flee || motion == HumanMotion.Stand;
            float wantMove = loc ? Smooth((sp - 0.12f) / 0.55f) : 0f;
            float wantRun = Smooth((sp - 2.2f) / 1.6f);
            if (motion == HumanMotion.Flee && sp > 0.5f) wantRun = Mathf.Max(wantRun, 0.45f);
            float wantSprint = Smooth((sp - 7.2f) / 2.0f);
            float k = first ? 1f : 1f - Mathf.Exp(-dt * 7f);
            moving += (wantMove - moving) * k;
            run += (wantRun - run) * k;
            sprint += (wantSprint - sprint) * k;
            float ks = first ? 1f : 1f - Mathf.Exp(-dt * 6f);
            if (Controls.Sit >= 0f) sitW = Controls.Sit;
            else sitW += ((motion == HumanMotion.Sit ? 1f : 0f) - sitW) * ks;
            if (Controls.Ride >= 0f) rideW = Controls.Ride;
            else rideW += ((motion == HumanMotion.Ride ? 1f : 0f) - rideW) * ks;
            seatW += ((motion == HumanMotion.Seated ? 1f : 0f) - seatW) * (first ? 1f : 1f - Mathf.Exp(-dt * 4f));
            cowerW = first ? (motion == HumanMotion.Cower ? 1f : 0f) : Mathf.MoveTowards(cowerW, motion == HumanMotion.Cower ? 1f : 0f, dt / 0.35f);
            surrenderW = first ? (motion == HumanMotion.Surrender ? 1f : 0f) : Mathf.MoveTowards(surrenderW, motion == HumanMotion.Surrender ? 1f : 0f, dt / 1.1f);

            // Acceleration (lean into starts, settle back on stops) and exertion (breathing).
            if (!first && dt > 0f) accel = Mathf.Lerp(accel, (sp - lastSp) / dt, 1f - Mathf.Exp(-dt * 6f));
            lastSp = sp;
            exertion = Mathf.Clamp01(exertion + dt * (run * moving * 0.12f + sprint * 0.1f - 0.03f));
            breathPhase += dt * Mathf.Lerp(1.6f, 4.2f, exertion) * gait.Cadence;

            // Idle activity cross-fade (only while standing or sitting on a bench).
            if (Idle != shownIdle)
            {
                idleW = Mathf.MoveTowards(idleW, 0f, dt * 2.5f);
                if (idleW <= 0f) shownIdle = Idle;
            }
            else idleW = Mathf.MoveTowards(idleW, shownIdle == IdleActivity.None ? 0f : 1f, dt * 1.6f);

            TickActions(dt);

            // Locomotion (always computed; the special poses blend over it).
            Locomotion(sp, dt, first);
            Capture();

            float sitBlend = Smooth(sitW), rideBlend = Smooth(rideW), seatBlend = Smooth(seatW);
            if (sitBlend > 0.001f)
            {
                Sit();
                float lead = Controls.Sit >= 0f ? Controls.LeadLeg : -1;
                if (lead >= 0 && Controls.Sit < 1f)
                {
                    // Getting in or out: the leading leg goes first, the other follows.
                    float u = Controls.Sit;
                    float wl = Smooth(u / 0.6f), wt = Smooth((u - 0.4f) / 0.6f);
                    Blend(sitBlend, lead == 0 ? wl : wt, lead == 0 ? wt : wl);
                }
                else Blend(sitBlend, sitBlend, sitBlend);
                Capture();
            }
            if (rideBlend > 0.001f)
            {
                Ride(dt);
                float lead = Controls.Ride >= 0f ? Controls.LeadLeg : -1;
                if (lead >= 0 && Controls.Ride < 1f)
                {
                    // Mounting: the far leg swings over last.
                    float u = Controls.Ride;
                    float wl = Smooth(u / 0.45f), wt = Smooth((u - 0.35f) / 0.65f);
                    Blend(rideBlend, lead == 0 ? wl : wt, lead == 0 ? wt : wl);
                }
                else Blend(rideBlend, rideBlend, rideBlend);
                Capture();
            }
            if (seatBlend > 0.001f) { Seated(); Blend(seatBlend, seatBlend, seatBlend); Capture(); }
            float cw = Smooth(cowerW);
            if (cw > 0.001f) { CowerPose(); Blend(cw, cw, cw); Capture(); }
            float sw = Smooth(surrenderW);
            if (sw > 0.001f) { SurrenderPose(Mathf.Clamp01(surrenderW * 1.6f), Smooth((surrenderW - 0.35f) / 0.65f)); Blend(sw, sw, sw); Capture(); }
            float gw = GroundPoseWeight();
            if (gw > 0.001f) { GroundPose(dt); Blend(gw, gw, gw); }
            else if (getUpT >= 0f)
            {
                // The last moments of getting up have faded the ground pose out completely, so
                // GroundPose isn't run: finish the get-up clock here or it would never complete.
                getUpT += dt;
                if (getUpT >= KUpTimes[KUpTimes.Length - 1]) { getUpT = -1f; GetUpsCompleted++; }
            }

            ParkourLayer(dt, first);   // Round 9 movement (HumanAnimatorParkour.cs)

            // Idles over whatever the body is doing (standing or on a bench), then reactions.
            float iw = Smooth(idleW) * (1f - Smooth(moving * 1.6f)) * (1f - sitBlend) * (1f - rideBlend) * (1f - gw) * (1f - cw) * (1f - sw) * (1f - Smooth(guardW)) * (1f - parkW) * (1f - LifeIdleBlock10);
            if (iw > 0.001f && strikeT < 0f) IdlePose(shownIdle, iw, seatBlend > 0.5f);
            LifeLayer10(dt);   // Round 10 (People10/HumanAnimatorLife10.cs): walking styles, moods, habits, reactions, dances
            if (Phone != null) Phone.gameObject.SetActive((shownIdle == IdleActivity.Phone && iw > 0.4f) || (Carry == CarryKind.Phone && moving > 0.3f && rideBlend < 0.1f && sitBlend < 0.1f) || LifePhone10);
            Reactions(dt, gw);
            HandOverrides();
            CombatPose(dt, gw);   // Round 9 (HumanAnimatorCombat.cs): weapons in the hands, aim, recoil, reload, swing
            Attention(dt, first, gw);
        }

        void Capture()
        {
            for (int i = 0; i < bones.Length; i++) loco[i] = bones[i].localRotation;
            locoPos[0] = bones[iHips].localPosition;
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

        /// <summary>Under-damped spring (zeta &lt; 1): settles with a little overshoot, like weight.</summary>
        static float Wobble(float x, ref float v, float target, float omega, float zeta, float dt)
        {
            float a = -omega * omega * (x - target) - 2f * zeta * omega * v;
            v += a * dt;
            return x + v * dt;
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
                if (Mathf.Abs(yawT) < 125f) wantW = 1f;
                yawT = Mathf.Clamp(yawT, -80f, 80f);
                pitchT = Mathf.Clamp(pitchT, -35f, 30f);
                if (motion == HumanMotion.Sit || motion == HumanMotion.Ride) { yawT *= 0.6f; pitchT *= 0.5f; }
            }
            float omega = 8.5f;
            if (first) { lookYaw = yawT * wantW; lookPitch = pitchT * wantW; lookW = wantW; }
            lookW = Mathf.MoveTowards(lookW, wantW, dt * 2f);
            lookYaw = Spring(lookYaw, ref lookYawV, yawT * wantW, omega, dt);
            lookPitch = Spring(lookPitch, ref lookPitchV, pitchT * wantW, omega, dt);
            float y = lookYaw, p = lookPitch;
            if (Mathf.Abs(y) < 0.01f && Mathf.Abs(p) < 0.01f) return;
            // Big turns bring the chest round too (watching a crash over the shoulder).
            float chest = Mathf.Abs(y) > 45f ? 0.18f + 0.12f * Mathf.Clamp01((Mathf.Abs(y) - 45f) / 35f) : 0.18f;
            Rot(iSpine, Ax(y * (chest - 0.18f), Y));
            Rot(iChest, Ax(y * 0.18f, Y));
            Rot(iNeck, Ax(y * 0.34f, Y) * Ax(-p * 0.4f, X));
            Rot(iHead, Ax(y * 0.48f, Y) * Ax(-p * 0.6f, X));
        }

        // ------------------------------------------------------------ idle activities

        void ArmIK(int s, Vector3 local, Vector3 pole, float w, float curl)
        {
            ArmIKWorld(s, ToWorld(local), root.rotation * pole, w, curl);
        }

        void ArmIKWorld(int s, Vector3 world, Vector3 poleWorld, float w, float curl)
        {
            if (w <= 0.001f) return;
            int a = upper[s], b = fore[s], c = hand[s];
            var qa = bones[a].localRotation; var qb = bones[b].localRotation; var qc = bones[c].localRotation;
            SolveTwoBone(a, b, c, world, poleWorld);
            if (w < 0.999f)
            {
                bones[a].localRotation = Quaternion.Slerp(qa, bones[a].localRotation, w);
                bones[b].localRotation = Quaternion.Slerp(qb, bones[b].localRotation, w);
            }
            bones[c].localRotation = qc;
            if (curl >= 0f && !Cheap) SetCurl(s, curl, w);
        }

        void IdlePose(IdleActivity a, float w, bool seated)
        {
            float t = time;
            // Targets are for a standing body; follow the hips when they are lower (benches, dips).
            var o = bones[iHips].localPosition - bindLocal[iHips];
            if (seated) o += new Vector3(0f, 0f, 0.06f);
            switch (a)
            {
                case IdleActivity.Phone:
                {
                    // Phone held in the right hand at chest height, thumb scrolling, head down.
                    ArmIK(1, o + new Vector3(0.05f, 1.17f + 0.005f * Mathf.Sin(t * 0.7f), 0.24f), new Vector3(1f, -1.2f, -0.6f), w, 0.9f);
                    ArmIK(0, o + new Vector3(-0.02f, 1.11f, 0.2f), new Vector3(-1f, -1.2f, -0.5f), w * 0.75f, 0.6f);
                    Rot(fing[1, 1], Ax(-18f * Mathf.Max(0f, Mathf.Sin(t * 3.1f)) * w, Z));
                    Rot(iNeck, Ax(12f * w, X));
                    Rot(iHead, Ax(20f * w, X) * Ax(-4f * w, Y));
                    break;
                }
                case IdleActivity.ArmsFolded:
                    ArmIK(1, o + new Vector3(-0.09f, 1.205f, 0.13f), new Vector3(1f, -0.5f, 0.1f), w, 0.9f);
                    ArmIK(0, o + new Vector3(0.1f, 1.185f, 0.15f), new Vector3(-1f, -0.5f, 0.1f), w, 1.0f);
                    Rot(iChest, Ax(-2f * w, X));
                    Rot(iHead, Ax(-3f * w, X));
                    break;
                case IdleActivity.HandsInPockets:
                    for (int s = 0; s < 2; s++)
                    {
                        float side = s == 0 ? -1f : 1f;
                        // Seated: hands rest on the thighs instead.
                        var tgt = seated ? o + new Vector3(side * 0.15f, 0.99f, 0.3f) : o + new Vector3(side * 0.165f, 0.93f, 0.045f);
                        ArmIK(s, tgt, seated ? new Vector3(side * 1f, 0f, -0.6f) : new Vector3(side * 0.6f, 0f, -1f), w, seated ? 0.5f : 1.1f);
                    }
                    if (!seated) { Rot(clav[0], Ax(-3f * w, Z)); Rot(clav[1], Ax(3f * w, Z)); }
                    break;
                case IdleActivity.Talking:
                {
                    // Speaking: hands punctuate the phrases; listening: hands lower, a nod now and then.
                    float g = Speaking ? 1f : 0.35f;
                    for (int s = 0; s < 2; s++)
                    {
                        float side = s == 0 ? -1f : 1f;
                        float g1 = Mathf.Sin(t * 2.3f + s * 1.9f), g2 = Mathf.Sin(t * 1.3f + s * 0.7f);
                        float up = Mathf.Max(0f, Mathf.Sin(t * 0.8f + s * 2.6f)) * g;
                        var tgt = o + new Vector3(side * (0.14f + 0.04f * g2 * g), 1.0f + 0.08f * up + 0.03f * g1 * g, 0.2f + 0.05f * up);
                        ArmIK(s, tgt, new Vector3(side * 1f, -1f, -0.4f), w * (0.55f + 0.45f * up), 0.35f + 0.3f * Mathf.Max(0f, g1));
                    }
                    float nod = Speaking ? 0f : Mathf.Max(0f, Mathf.Sin(t * 1.7f) - 0.6f) * 22f;
                    Rot(iHead, Ax((3f * Mathf.Sin(t * 2.7f) * g + nod) * w, X) * Ax(5f * Mathf.Sin(t * 0.9f) * w, Y));
                    break;
                }
                case IdleActivity.Leaning:
                {
                    if (seated)
                    {
                        // On a bench: sit back, one arm along the backrest.
                        Rot(iSpine, Ax(-6f * w, X));
                        ArmIK(1, o + new Vector3(0.38f, 1.28f, -0.12f), new Vector3(1f, -0.5f, -0.4f), w, 0.4f);
                        break;
                    }
                    // Hip-shot stance: weight on the right leg, hip out, hand on the hip.
                    bones[iHips].localPosition += new Vector3(0.035f * w, -0.012f * w, 0f);
                    Rot(iHips, Ax(-5f * w, Z));
                    Rot(iSpine, Ax(3f * w, Z));
                    Rot(iChest, Ax(3f * w, Z));
                    Rot(iHead, Ax(-3f * w, Z));
                    ArmIK(1, o + new Vector3(0.19f, 1.0f, -0.01f), new Vector3(1f, 0.2f, -0.6f), w, 0.7f);
                    break;
                }
                case IdleActivity.LookAround:
                    Rot(iNeck, Ax(18f * Mathf.Sin(t * 0.37f) * w, Y));
                    Rot(iHead, Ax(14f * Mathf.Sin(t * 0.37f + 0.4f) * w, Y) * Ax(-4f * Mathf.Sin(t * 0.23f) * w, X));
                    break;
            }
        }

        /// <summary>Blend the captured pose (loco) towards the pose just built (special): w for the body, wl/wr per leg.</summary>
        void Blend(float w, float wl, float wr)
        {
            for (int i = 0; i < bones.Length; i++) special[i] = bones[i].localRotation;
            var hp = bones[iHips].localPosition;
            for (int i = 0; i < bones.Length; i++)
            {
                int ls = legSide[i];
                float bw = ls < 0 ? w : ls == 0 ? wl : wr;
                bones[i].localPosition = bindLocal[i];
                bones[i].localRotation = Quaternion.Slerp(loco[i], special[i], bw);
            }
            bones[iHips].localPosition = Vector3.Lerp(locoPos[0], hp, w);
        }

        // ------------------------------------------------------------ locomotion

        struct Foot
        {
            public Vector3 Lock;        // world ground point (ankle projection) while planted
            public float LockYaw;       // world yaw of the planted foot
            public bool Planted;
            public Vector3 From;        // where the swing started (world ground point)
            public float FromYaw, FromLift;
            public Vector3 Cur;         // this frame's world ground point
            public float CurYaw, CurLift, CurA, CurToe;
        }

        readonly Foot[] feet = new Foot[2];
        bool standing = true;
        int stepFoot = -1;
        float stepT, stepDur;
        Vector3 stepFrom, stepTo;
        float stepYawFrom, stepYawTo, stepLift0;
        float measSp, groundRef, groundRefV, reachDrop, reachDropV, leanF, leanFV, leanS, leanSV;
        float airT = -1f, airDur;

        /// <summary>Step length (m) for a ground speed: short steps when ambling, ~0.73 m walking at
        /// 1.4 m/s, ~1.15 m jogging at 3 m/s, ~1.9 m running at 7 m/s, ~2.2 m sprinting at 10 m/s.</summary>
        static float StepLength(float sp)
        {
            float s = 0.33f * sp + 0.27f * Smooth(sp / 1.2f) - 0.0135f * sp * sp;
            return Mathf.Clamp(s, 0.22f, 2.25f);
        }

        /// <summary>Where a standing foot belongs, in body space: under the hip, or a boxer's stance in guard.</summary>
        Vector3 RestFoot(int s)
        {
            float side = s == 0 ? -1f : 1f;
            float g = Smooth(guardW);
            float z = g * (s == 0 ? 0.15f : -0.13f);
            return new Vector3(side * (footX + 0.035f * g), 0f, z);
        }

        float FootYawRest(int s, float rootYaw) => rootYaw + (s == 0 ? -1f : 1f) * gait.ToeOut + Smooth(guardW) * (s == 0 ? 8f : 28f);

        /// <summary>Put a foot down at a world point (vehicle transitions place the feet).</summary>
        public void PlantFoot(int s, Vector3 world, float yaw)
        {
            if (s < 0 || s > 1) return;
            world.y = G(world);
            feet[s].Lock = world; feet[s].LockYaw = yaw; feet[s].Planted = true;
            feet[s].Cur = world; feet[s].CurYaw = yaw; feet[s].CurLift = 0f;
            if (stepFoot == s) stepFoot = -1;
            standing = true;
        }

        void PlantAtRest(int s, float rootYaw)
        {
            var w = ToWorld(RestFoot(s));
            w.y = G(w);
            feet[s].Lock = w; feet[s].LockYaw = FootYawRest(s, rootYaw); feet[s].Planted = true;
            feet[s].Cur = w; feet[s].CurYaw = feet[s].LockYaw; feet[s].CurLift = 0f; feet[s].CurA = 0f; feet[s].CurToe = 0f;
        }

        void StartCycle(float stance, float rootYaw)
        {
            if (stepFoot >= 0)
            {
                feet[stepFoot].Lock = feet[stepFoot].Cur; feet[stepFoot].Lock.y = G(feet[stepFoot].Lock);
                feet[stepFoot].LockYaw = feet[stepFoot].CurYaw; feet[stepFoot].Planted = true;
                stepFoot = -1;
            }
            // The foot further behind (along the way the body moves) lifts first.
            float zl = Vector3.Dot(root.InverseTransformPoint(feet[0].Lock), moveDirL);
            float zr = Vector3.Dot(root.InverseTransformPoint(feet[1].Lock), moveDirL);
            int lifter = zl <= zr ? 0 : 1;
            phase = Mathf.Repeat(stance * Mathf.PI * 2f - (lifter == 0 ? 0f : Mathf.PI) - 0.02f, Mathf.PI * 2f);
            for (int s = 0; s < 2; s++) { feet[s].Planted = true; feet[s].CurLift = 0f; }
            standing = false;
        }

        void StopCycle(float rootYaw)
        {
            standing = true;
            // A foot in the air finishes its step beside the planted one: the stopping step.
            for (int s = 0; s < 2; s++)
            {
                if (feet[s].Planted) continue;
                int o = 1 - s;
                var rest = RestFoot(s);
                if (feet[o].Planted)
                {
                    float oz = root.InverseTransformPoint(feet[o].Lock).z;
                    rest.z += Mathf.Clamp(oz, -0.2f, 0.3f);
                }
                var to = ToWorld(rest); to.y = G(to);
                stepFoot = s; stepT = 0f;
                stepFrom = feet[s].Cur; stepTo = to;
                stepYawFrom = feet[s].CurYaw; stepYawTo = FootYawRest(s, rootYaw);
                stepLift0 = feet[s].CurLift;
                stepDur = Mathf.Lerp(0.2f, 0.3f, Mathf.Clamp01(Vector3.Distance(stepFrom, stepTo) / 0.6f));
                if (!feet[o].Planted) { feet[o].Lock = feet[o].Cur; feet[o].Lock.y = G(feet[o].Lock); feet[o].LockYaw = feet[o].CurYaw; feet[o].Planted = true; }
                break;
            }
        }

        void Locomotion(float sp, float dt, bool first)
        {
            Rest();
            float scale = Scale;
            float mv = moving, rn = run, spr = sprint;
            float stepLen = StepLength(sp) * stride * gait.Stride;
            float stance = Mathf.Lerp(Mathf.Lerp(0.62f, 0.38f, rn), 0.28f, spr);
            float D = stance * 2f * stepLen;
            bool flee = motion == HumanMotion.Flee;
            float rootYaw = root.eulerAngles.y;
            float special = Mathf.Max(Mathf.Max(sitW, rideW), Mathf.Max(seatW, Mathf.Max(GroundPoseWeight(), Mathf.Max(cowerW, Mathf.Max(surrenderW, ParkourHold)))));
            bool hold = Controls.Hold;

            // ---- feet, pass 1: where each foot is on the ground this frame (world).
            if (first || (special > 0.95f && !hold))
            {
                PlantAtRest(0, rootYaw); PlantAtRest(1, rootYaw);
                standing = true; stepFoot = -1;
                if (first) { groundRef = root.position.y; groundRefV = 0f; reachDrop = 0f; }
            }
            else if (airT >= 0f)
            {
                // Airborne (a dodge hop): feet tucked under the body, landing re-plants them.
                for (int s = 0; s < 2; s++)
                {
                    var w = ToWorld(RestFoot(s)); w.y = G(w);
                    feet[s].Cur = w; feet[s].CurYaw = FootYawRest(s, rootYaw);
                    feet[s].CurLift = airLift * (s == 0 ? 1f : 0.8f); feet[s].CurA = 0f; feet[s].CurToe = 0f; feet[s].Planted = false;
                }
            }
            else
            {
                bool loc = motion == HumanMotion.Walk || motion == HumanMotion.Run || motion == HumanMotion.Flee || motion == HumanMotion.Stand;
                if (standing && sp > 0.45f && loc && !hold) StartCycle(stance, rootYaw);
                else if (!standing && (sp < 0.28f || hold || !loc)) StopCycle(rootYaw);
                if (!standing) phase = Mathf.Repeat(phase + Mathf.PI * sp * dt / stepLen, Mathf.PI * 2f);

                float thS = Mathf.Lerp(14f, 8f, rn), thT = Mathf.Lerp(32f, 42f, rn);
                float liftH = (Mathf.Lerp(0.075f, 0.22f, rn) + 0.16f * spr) * Mathf.Lerp(1f, 0.7f, hunch / 8f);
                float land = D * 0.5f - 0.05f * rn - 0.1f * spr;
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    ref var f = ref feet[s];
                    if (standing)
                    {
                        if (stepFoot == s)
                        {
                            stepT += dt / stepDur;
                            float e = Smooth(stepT);
                            f.Cur = Vector3.Lerp(stepFrom, stepTo, e);
                            f.CurLift = Mathf.Lerp(stepLift0, 0f, e) + 0.055f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(stepT));
                            f.CurYaw = Mathf.LerpAngle(stepYawFrom, stepYawTo, e);
                            f.CurA = -10f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(stepT * 1.3f)) * (1f - e);
                            f.CurToe = f.CurA * 0.5f;
                            if (stepT >= 1f)
                            {
                                f.Lock = stepTo; f.LockYaw = stepYawTo; f.Planted = true; stepFoot = -1;
                                f.CurLift = 0f; f.CurA = 0f; f.CurToe = 0f;
                            }
                        }
                        else
                        {
                            f.Cur = f.Lock; f.CurYaw = f.LockYaw; f.CurLift = 0f; f.CurA = 0f; f.CurToe = 0f; f.Planted = true;
                        }
                        continue;
                    }
                    float p = Mathf.Repeat((phase + (s == 0 ? 0f : Mathf.PI)) / (Mathf.PI * 2f), 1f);
                    if (p < stance)
                    {
                        if (!f.Planted)
                        {
                            // Touchdown: this point stays put in the world until the foot lifts.
                            f.Planted = true;
                            f.Lock = f.Cur; f.Lock.y = G(f.Lock);
                            f.LockYaw = f.CurYaw;
                        }
                        float u = p / stance;
                        f.Cur = f.Lock; f.CurYaw = f.LockYaw; f.CurLift = 0f;
                        f.CurA = thS * (1f - Smooth(u / 0.16f)) - thT * Smooth((u - 0.55f) / 0.45f);
                        f.CurToe = Mathf.Min(0f, f.CurA);
                    }
                    else
                    {
                        if (f.Planted)
                        {
                            f.Planted = false;
                            f.From = f.Lock; f.FromYaw = f.LockYaw; f.FromLift = 0f;
                        }
                        float u = (p - stance) / (1f - stance);
                        float e = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * u);
                        var landing = ToWorld(RestFoot(s) + moveDirL * land);
                        landing.y = G(landing);
                        var cur = Vector3.Lerp(f.From, landing, e);
                        float k = Mathf.Lerp(1f, 0.65f, rn);
                        float arc = Mathf.Sin(Mathf.PI * Mathf.Pow(u, k));
                        // Stepping up: clear the kerb edge on the way.
                        float up = Mathf.Max(0f, landing.y - f.From.y);
                        f.Cur = cur;
                        f.CurLift = Mathf.Lerp(f.FromLift, 0f, e) + liftH * Mathf.Pow(Mathf.Max(0f, arc), 0.8f) * Mathf.Clamp01(mv * 1.5f) + up * Mathf.Sin(Mathf.PI * Mathf.Min(1f, u * 1.4f)) * 0.8f;
                        f.CurYaw = Mathf.LerpAngle(f.FromYaw, FootYawRest(s, rootYaw), e);
                        f.CurA = Mathf.Lerp(-thT, thS, Smooth((u - 0.1f) / 0.85f));
                        f.CurToe = 0.3f * Mathf.Min(0f, f.CurA);
                    }
                    f.CurA *= Mathf.Clamp01(mv * 1.4f);
                    f.CurToe *= Mathf.Clamp01(mv * 1.4f);
                }

                // Standing: a foot that has drifted from where it belongs (the body turned or moved)
                // steps back under the body, one at a time; turning on the spot steps round.
                if (standing && stepFoot < 0 && !hold && loc)
                {
                    int best = -1; float bestScore = 1f;
                    for (int s = 0; s < 2; s++)
                    {
                        float side = s == 0 ? -1f : 1f;
                        var want = ToWorld(RestFoot(s));
                        float d = new Vector2(feet[s].Lock.x - want.x, feet[s].Lock.z - want.z).magnitude / scale;
                        float yawErr = Mathf.Abs(Mathf.DeltaAngle(feet[s].LockYaw, FootYawRest(s, rootYaw)));
                        float score = Mathf.Max(d / 0.12f, yawErr / 32f);
                        if (turnRate * side > 30f) score *= 1.25f;      // the foot on the turning side leads
                        if (score > bestScore) { bestScore = score; best = s; }
                    }
                    if (best >= 0)
                    {
                        float ahead = Mathf.Clamp(turnRate * 0.12f, -30f, 30f);
                        var restL = RestFoot(best);
                        var to = ToWorld(Quaternion.Euler(0f, ahead, 0f) * restL);
                        to.y = G(to);
                        stepFoot = best; stepT = 0f;
                        stepFrom = feet[best].Lock; stepTo = to;
                        stepYawFrom = feet[best].LockYaw; stepYawTo = FootYawRest(best, rootYaw) + ahead;
                        stepLift0 = 0f;
                        stepDur = Mathf.Abs(turnRate) > 120f ? 0.2f : Mathf.Lerp(0.22f, 0.32f, Mathf.Clamp01(Vector3.Distance(stepFrom, stepTo) / 0.5f));
                        feet[best].Planted = false;
                    }
                }
            }

            // ---- the pelvis: height follows the ground under the feet, then bob, sway, roll, twist.
            float ph = phase;
            float gl = feet[0].Cur.y, gr = feet[1].Cur.y;
            float gTarget;
            if (standing || airT >= 0f) gTarget = Mathf.Min(gl, gr) + 0.3f * Mathf.Abs(gl - gr);
            else
            {
                float wl = feet[0].Planted ? 1f : 0.3f, wr = feet[1].Planted ? 1f : 0.3f;
                gTarget = (gl * wl + gr * wr) / (wl + wr);
            }
            if (first) { groundRef = gTarget; groundRefV = 0f; }
            else groundRef = Spring(groundRef, ref groundRefV, gTarget, 11f, dt);
            float gOff = (groundRef - root.position.y) / scale;

            float drop = mv * Mathf.Lerp(0.035f, 0.06f, rn) + 0.03f * spr;
            float bob = mv * gait.Bounce * Mathf.Lerp(0.016f * Mathf.Cos(2f * (ph - 0.6f * Mathf.PI)), 0.035f * Mathf.Cos(2f * (ph - 0.86f * Mathf.PI)), rn);
            if (standing) bob *= Mathf.Clamp01(sp);
            float breath = Mathf.Sin(breathPhase);
            float idle = 1f - mv;
            float shift = idle * 0.022f * Mathf.Sin(time * 0.37f + 1.1f);
            // Weight over the standing foot while the other steps.
            if (stepFoot >= 0) shift += (stepFoot == 0 ? 0.028f : -0.028f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(stepT));
            float sway = mv * -0.012f * gait.Sway * Mathf.Sin(ph) * (1f - rn);
            if (standing) sway *= Mathf.Clamp01(sp);

            // Leaning into turns (lateral acceleration v x yaw rate) and into speed changes.
            float latA = sp * scale * turnRate * Mathf.Deg2Rad;
            float sideTarget = Mathf.Clamp(Mathf.Atan2(latA, 9.81f) * Mathf.Rad2Deg * 0.55f, -16f, 16f) * Mathf.Clamp01(mv * 2f);
            float fwdTarget = Mathf.Clamp(accel * 1.3f, -9f, 11f) * Mathf.Max(mv, 0.3f);
            if (first) { leanS = sideTarget; leanF = fwdTarget; leanSV = leanFV = 0f; }
            else
            {
                leanS = Wobble(leanS, ref leanSV, sideTarget, 9f, 0.75f, dt);
                leanF = Wobble(leanF, ref leanFV, fwdTarget, 7f, 0.55f, dt);
            }
            float g = Smooth(guardW);
            bones[iHips].localPosition = bindLocal[iHips] + new Vector3(shift + sway + Mathf.Sin(leanS * Mathf.Deg2Rad) * 0.25f, -drop + bob - idle * 0.012f + gOff - 0.045f * g, 0f);
            float pyaw = mv * 6f * Mathf.Lerp(1f, gait.Sway, 0.6f) * Mathf.Cos(ph) * (1f - 0.4f * rn) * (standing ? Mathf.Clamp01(sp) : 1f);
            float proll = mv * -4f * gait.Sway * Mathf.Sin(ph) * (1f - 0.5f * rn) * (standing ? Mathf.Clamp01(sp) : 1f) - idle * shift * 60f;
            // Pelvis drops towards the lower foot when they stand at different heights.
            if (standing) proll += Mathf.Clamp(Mathf.Atan2(gr - gl, 2f * footX * scale) * Mathf.Rad2Deg * 0.35f, -6f, 6f);
            Rot(iHips, Ax(pyaw + g * 14f, Y) * Ax(proll - leanS, Z));
            float lean = mv * Mathf.Lerp(3f, 11f, rn) + 7f * spr + hunch + gait.Lean + leanF + g * 6f;
            Rot(iSpine, Ax(lean * 0.6f, X) * Ax(-proll * 0.6f + leanS * 0.35f, Z));
            float breathAmp = Mathf.Lerp(1.2f, 3.2f, exertion) * (1f - 0.5f * mv);
            Rot(iChest, Ax(-pyaw * (1.6f + 0.6f * spr) - g * 10f, Y) * Ax(lean * 0.4f - breathAmp * breath, X));
            // Looking: a slow idle glance, into turns when moving; fleeing glances back.
            float look = idle * (1f - lookW) * 22f * Mathf.Sin(time * 0.23f) * Mathf.Sin(time * 0.11f + 0.7f) + Mathf.Clamp(turnRate * 0.12f, -25f, 25f);
            if (flee) look += FleeGlance();
            Rot(iNeck, Ax(pyaw * 0.5f + look * 0.4f - g * 2f, Y) * Ax(-lean * 0.15f, X));
            Rot(iHead, Ax(look * 0.6f, Y) * Ax(-lean * 0.6f + idle * 3f * Mathf.Sin(time * 0.3f) + hunch * 0.3f + g * 6f, X) * Ax(gait.HeadTilt - leanS * 0.3f, Z));
            float cb = breathAmp * 0.8f * breath;
            Rot(clav[0], Ax(-(mv * 1.5f * Mathf.Cos(ph) + cb + g * 4f), Z) * Ax(gait.Shoulders, Y));
            Rot(clav[1], Ax(mv * 1.5f * Mathf.Cos(ph) + cb + g * 4f, Z) * Ax(-gait.Shoulders, Y));

            // ---- arms swing against the legs; elbows bend more running; fists when running.
            float A = mv * Mathf.Lerp(Mathf.Lerp(16f * gait.Arm, 42f, rn), 58f, spr) * (flee ? 1.2f : 1f);
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                float amp = A * CarrySwing(s);
                float sw = side * -amp * Mathf.Cos(ph);
                float outA = side * Mathf.Lerp(7f, 12f, rn) + (flee ? side * 10f : 0f);
                Rot(upper[s], Ax(sw, X) * Ax(outA, Z));
                float fwd = amp > 0.001f ? Mathf.Max(0f, -sw) / amp : 0f;
                float elbow = Mathf.Lerp(12f + gait.Elbow + 14f * fwd * mv, 88f + 10f * fwd, rn * (flee ? 0.6f : 1f)) + idle * 3f * breath + spr * 6f;
                Rot(fore[s], Ax(-elbow, X));
                Rot(hand[s], Ax(-6f, X));
                if (!Cheap) Curl(s, Mathf.Lerp(0.35f, 1.25f, rn) + 0.04f * Mathf.Sin(time * 0.9f + s));
            }
            CarryArms();
            FleeArms();
            WalkGesture();
            GuardAndStrike();

            // ---- feet, pass 2: ankles from the ground points (heel strike / roll / toe-off), the
            // pelvis lowered when a foot is out of reach (kerbs, long strides), then leg IK.
            for (int s = 0; s < 2; s++)
            {
                ref var f = ref feet[s];
                var gp = f.Cur; gp.y += f.CurLift * scale;
                var gl2 = root.InverseTransformPoint(gp);
                float ga = f.CurA;
                var qy = Ax(Mathf.DeltaAngle(rootYaw, f.CurYaw), Y);
                var ra = Ax(-ga, X);
                var heel = Heel * fs; var ball = Ball * fs;
                var ankle = ga >= 0f ? gl2 + qy * (new Vector3(0f, 0f, heel.z) + ra * -heel)
                                     : gl2 + qy * (new Vector3(0f, 0f, ball.z) + ra * -ball);
                ankleT[s] = ToWorld(ankle);
            }
            float need = 0f;
            float L = (thighLen + shinLen) * scale * 0.992f;
            for (int s = 0; s < 2; s++)
            {
                var hp = bones[thigh[s]].position;
                var t = ankleT[s];
                float dxz = new Vector2(t.x - hp.x, t.z - hp.z).magnitude;
                float dy = hp.y - t.y;
                float d = dxz >= L ? 0.3f * scale : dy - Mathf.Sqrt(L * L - dxz * dxz);
                need = Mathf.Max(need, d);
            }
            need = Mathf.Clamp(need, 0f, 0.3f * scale);
            if (first) { reachDrop = need; reachDropV = 0f; }
            else if (need > reachDrop) reachDrop = Spring(reachDrop, ref reachDropV, need, 30f, dt);
            else reachDrop = Spring(reachDrop, ref reachDropV, need, 7f, dt);
            if (reachDrop > 0.0005f) bones[iHips].position -= Vector3.up * reachDrop;
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                ref var f = ref feet[s];
                var pole = Quaternion.Euler(0f, f.CurYaw, 0f) * new Vector3(side * 0.15f, 0f, 1f);
                SolveTwoBone(thigh[s], shin[s], foot[s], ankleT[s], pole);
                bones[foot[s]].rotation = Quaternion.Euler(0f, f.CurYaw, 0f) * Ax(-f.CurA, X);
                bones[toe[s]].localRotation = Ax(f.CurToe, X);
            }
        }

        readonly Vector3[] ankleT = new Vector3[2];

        /// <summary>Walking partners keep in step: nudge this gait cycle towards another's (radians per second).</summary>
        public void NudgePhase(float target, float rate, float dt)
        {
            if (standing) return;
            float d = Mathf.DeltaAngle(phase * Mathf.Rad2Deg, target * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            phase = Mathf.Repeat(phase + Mathf.Clamp(d, -rate * dt, rate * dt), Mathf.PI * 2f);
        }
    }
}
