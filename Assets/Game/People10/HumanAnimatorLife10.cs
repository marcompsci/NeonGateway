using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Round 10: a face the life layer asks for (blend-shape weights 0..100), read by HumanFace.</summary>
    public struct FaceHint10
    {
        public float Smile, Frown, BrowUp, BrowDown, Squint, Jaw, Wide, Pucker, Blink;
    }

    /// <summary>
    /// Round 10 NPC life (phase 1): a layered, procedural animation vocabulary on top of everything the animator
    /// already does. Three layers, all bone rotations and two-bone IK (no clips):
    ///   signature  every frame: the walking style (12 gaits, applied through the existing Gait numbers), the mood's
    ///              posture (chest, head, shoulders, pace), the weather's (hunched in the cold, loose in the heat), a
    ///              lopsidedness of their own, and what the free hands do while walking (pockets, behind the back,
    ///              on the straps, clasped, a wide swing, held tight);
    ///   moment     one act at a time from NeonCore.LifeAct (46 of them): habits (watch, stretch, tie a shoe, phone
    ///              call, selfie, filming a car, patting pockets, picking something up), weather (shiver, fan, wipe
    ///              the brow, rub hands), social (wave, laugh, argue, shrug, facepalm, clap, thumbs up, point, nod),
    ///              four dances on a per-person tempo, and reactions (double take, wave off, "what?", flustered,
    ///              flattered, creeped out, annoyed, stare back, gasp, a tip of the hat);
    ///   face       a hint HumanFace blends in (smile, frown, brows, jaw).
    /// Acts that use the legs (crouching, dancing, tapping a foot) only run standing and re-solve the legs to the
    /// planted feet so knees bend instead of feet sinking. Far away (Cheap) the finger work is skipped, and the
    /// walking-hands IK is budgeted per frame. Nothing here allocates.
    /// </summary>
    public sealed partial class HumanAnimator
    {
        // ---- the signature (set by NpcLife10 / NpcVoice; zeroes = off, so the player and friends are unchanged)
        public struct LifeStyle10
        {
            public bool On;
            public GaitStyle Gait;
            public NpcMood Mood;
            public ArmCarriage Carriage;
            public WeatherFeel Weather;
            public Asymmetry Asym;
            public bool LeftHanded;
            public float Tempo;
        }

        LifeStyle10 life;
        Gait lifeBase;
        bool lifeBaseSet;
        LifeAct act10 = LifeAct.None;
        ActInfo act10Info;
        float act10T, act10Dur, act10W, carriageW;
        int act10Variant;
        /// <summary>A world point an act aims at (the car being filmed, whoever is pointed at). Null = straight ahead.</summary>
        public Vector3? ActTarget10;
        public FaceHint10 Face10;
        public float Face10W;
        public LifeAct Act10 => act10;
        public float Act10Weight => act10W;
        public float Act10Progress => act10Dur > 0f ? Mathf.Clamp01(act10T / act10Dur) : 0f;
        public LifeStyle10 Life10 => life;
        /// <summary>How many acts this body has played (the smoke test reads it).</summary>
        public int Acts10Played { get; private set; }
        /// <summary>The phone is in the hand for this act (HumanView shows the phone prop).</summary>
        public bool LifePhone10 => act10 != LifeAct.None && act10Info.Phone && act10W > 0.3f;
        /// <summary>The act owns the hands or legs: the standing idles step aside.</summary>
        float LifeIdleBlock10 => act10 != LifeAct.None && (act10Info.Hands != HandUse.None || act10Info.Standing) ? act10W : 0f;

        static int budgetUsed;
        /// <summary>Walking-hands IK solves per frame across the whole crowd (the rest swing their arms normally).</summary>
        public static int CarriageBudget = 28;
        /// <summary>Acts evaluated this frame / since start (performance overlay, smoke).</summary>
        public static int ActsThisFrame10 { get; private set; }

        /// <summary>A new frame for the walking-hands budget (Bootstrap calls it once a frame).</summary>
        public static void NewFrame10() { budgetUsed = 0; ActsThisFrame10 = 0; }

        void ResetLife10()
        {
            life = default; lifeBaseSet = false;
            act10 = LifeAct.None; act10T = act10Dur = act10W = carriageW = 0f; act10Variant = 0;
            ActTarget10 = null; Face10 = default; Face10W = 0f;
        }

        /// <summary>Apply a walking signature (gait, mood, carriage, weather, asymmetry). Cheap; call when it changes.</summary>
        public void SetLife10(LifeStyle10 s)
        {
            if (!lifeBaseSet) { lifeBase = gait; lifeBaseSet = true; }
            life = s;
            if (!s.On) { gait = lifeBase; return; }
            var g = Motion10.Gait(s.Gait);
            var m = Motion10.Mood(s.Mood);
            float wx = s.Weather == WeatherFeel.Hot ? 0.9f : s.Weather == WeatherFeel.Wet ? 1.08f : s.Weather == WeatherFeel.Cold ? 1.04f : 1f;
            var b = lifeBase;
            gait = new Gait
            {
                Stride = b.Stride * g.Stride * m.Stride * (s.Weather == WeatherFeel.Hot ? 0.94f : 1f),
                Arm = b.Arm * g.Arm * m.Arm * (s.Weather == WeatherFeel.Cold ? 0.7f : 1f),
                Bounce = b.Bounce * g.Bounce * m.Bounce,
                Sway = b.Sway * g.Sway * m.Sway,
                Cadence = b.Cadence * g.Cadence * m.Cadence * wx,
                Lean = b.Lean + g.Lean + m.Lean + (s.Weather == WeatherFeel.Wet || s.Weather == WeatherFeel.Cold ? 4f : s.Weather == WeatherFeel.Windy ? 5f : 0f),
                Elbow = b.Elbow + g.Elbow + m.Elbow + (s.Weather == WeatherFeel.Cold ? 18f : 0f),
                ToeOut = b.ToeOut + g.ToeOut + m.ToeOut,
                Shoulders = b.Shoulders + g.Shoulders + m.Shoulders + (s.Weather == WeatherFeel.Cold ? -4f : 0f),
                HeadTilt = b.HeadTilt + (s.Asym == Asymmetry.HeadTilted ? 6f * (s.LeftHanded ? -1f : 1f) : 0f),
            };
        }

        /// <summary>Start an act (replacing any running one). False when it can't be shown right now.</summary>
        public bool PlayAct10(LifeAct a, float seconds, int variant = 0)
        {
            if (a == LifeAct.None) { if (act10 != LifeAct.None) act10Dur = Mathf.Min(act10Dur, act10T + 0.35f); return true; }
            var info = Motion10.Info(a);
            act10 = a; act10Info = info;
            act10T = 0f;
            act10Dur = seconds > 0f ? seconds : (info.MinSeconds + info.MaxSeconds) * 0.5f;
            act10Variant = variant;
            Acts10Played++;
            return true;
        }

        /// <summary>Called from Update after the idles (HumanAnimator.cs, one line). `block` is how much a special
        /// pose (sitting, riding, lying, cowering, guard, parkour, a weapon) owns the body.</summary>
        void LifeLayer10(float dt)
        {
            float block = Mathf.Max(Mathf.Max(Smooth(sitW), Smooth(rideW)), Mathf.Max(GroundPoseWeight(), Mathf.Max(Smooth(cowerW), Smooth(surrenderW))));
            block = Mathf.Max(block, Mathf.Max(Smooth(guardW), Mathf.Max(parkW, gunW)));
            if (strikeT >= 0f) block = 1f;
            float free = 1f - block;

            // ---- the act clock and its weight
            if (act10 != LifeAct.None)
            {
                act10T += dt;
                if (act10T >= act10Dur) { act10 = LifeAct.None; act10W = 0f; }
            }
            float actW = 0f;
            if (act10 != LifeAct.None)
            {
                float env = Smooth(act10T / 0.3f) * Smooth((act10Dur - act10T) / 0.35f);
                float legs = act10Info.Standing ? 1f - Smooth(moving * 1.6f) : 1f;
                actW = env * legs * free;
            }
            act10W = actW;

            // ---- the face (mood baseline, the act's own on top)
            var face = default(FaceHint10);
            float faceW = 0f;
            if (life.On)
            {
                faceW = 0.6f;
                switch (life.Mood)
                {
                    case NpcMood.Cheerful: face.Smile = 22f; break;
                    case NpcMood.Grumpy: face.BrowDown = 30f; face.Frown = 18f; break;
                    case NpcMood.Anxious: face.BrowUp = 30f; face.Frown = 8f; break;
                    case NpcMood.Tired: face.Squint = 28f; face.Blink = 18f; break;
                }
                if (life.Weather == WeatherFeel.Windy || life.Weather == WeatherFeel.Wet) face.Squint = Mathf.Max(face.Squint, 30f);
                if (life.Weather == WeatherFeel.Hot) { face.Squint = Mathf.Max(face.Squint, 22f); face.Jaw = 6f; }
            }

            if (life.On && free > 0.01f) Signature10(dt, free * (1f - actW * (act10Info.Hands == HandUse.Both ? 1f : 0.5f)));
            if (actW > 0.001f)
            {
                ActsThisFrame10++;
                ActPose10(actW, ref face);
                faceW = Mathf.Max(faceW, actW);
            }
            Face10 = face;
            Face10W = faceW * (1f - Smooth(GroundPoseWeight()));
        }

        // ------------------------------------------------------------ signature

        void Signature10(float dt, float w)
        {
            var m = Motion10.Mood(life.Mood);
            var g = Motion10.Gait(life.Gait);
            float mv = moving;
            float t = time;
            // Posture: chest lift and head pitch from gait and mood; weather on top.
            float chest = (g.Chest + m.Chest) * w;
            float head = (g.HeadPitch + m.HeadPitch) * w;
            float shrug = 0f;
            switch (life.Weather)
            {
                case WeatherFeel.Cold: chest -= 3f * w; head += 6f * w; shrug = 7f + 1.2f * Mathf.Sin(t * 31f) * (1f - mv); break;
                case WeatherFeel.Wet: chest -= 4f * w; head += 8f * w; shrug = 4f; break;
                case WeatherFeel.Hot: head -= 3f * w; break;
                case WeatherFeel.Windy: head += 5f * w; shrug = 3f; break;
            }
            Rot(iChest, Ax(-chest, X));
            Rot(iHead, Ax(head * 0.7f, X));
            Rot(iNeck, Ax(head * 0.3f, X));
            // Lopsidedness: one shoulder lower, the hips carried to that side when standing.
            float side = life.Asym == Asymmetry.LeftHeavy ? -1f : life.Asym == Asymmetry.RightHeavy ? 1f : 0f;
            if (side != 0f)
            {
                Rot(side < 0f ? clav[0] : clav[1], Ax((side < 0f ? 4f : -4f) * w, Z));
                Rot(iSpine, Ax(-side * 2.5f * w, Z));
                if (mv < 0.5f) bones[iHips].localPosition += new Vector3(side * 0.018f * (1f - mv * 2f) * w, 0f, 0f);
            }
            if (shrug > 0f) { Rot(clav[0], Ax(-shrug * w, Z)); Rot(clav[1], Ax(shrug * w, Z)); }
            // Micro-life standing: an uneven breath, a slow weight drift that isn't the same for everyone.
            if (mv < 0.5f)
            {
                float k = (1f - mv * 2f) * w;
                float drift = Mathf.Sin(t * (0.21f + life.Tempo * 0.0007f) + life.Tempo) * Mathf.Sin(t * 0.13f);
                Rot(iSpine, Ax(drift * 1.6f * k, Z));
                Rot(iHead, Ax(Mathf.Sin(t * 0.47f + 1.3f) * 1.5f * k, Y));
            }

            // Hands while walking.
            float wantCarry = Smooth((mv - 0.25f) / 0.5f) * (1f - run) * w;
            carriageW = Mathf.MoveTowards(carriageW, wantCarry, dt * 3f);
            float cw = carriageW;
            if (cw < 0.01f) return;
            var free = Motion10.CarriageHands(life.Carriage);
            if (Carry != CarryKind.None) free &= ~Motion10.PropHands(Carry == CarryKind.Bag ? PropHeld.Bag : Carry == CarryKind.Coffee ? PropHeld.Coffee : PropHeld.Phone);
            float ph = phase;
            switch (life.Carriage)
            {
                case ArmCarriage.WideSwing:
                    for (int s = 0; s < 2; s++)
                    {
                        float sd = s == 0 ? -1f : 1f;
                        Rot(upper[s], Ax(sd * -14f * Mathf.Cos(ph) * cw, X) * Ax(sd * 4f * cw, Z));
                    }
                    return;
                case ArmCarriage.Tight:
                    for (int s = 0; s < 2; s++)
                    {
                        float sd = s == 0 ? -1f : 1f;
                        Rot(upper[s], Ax(sd * 9f * Mathf.Cos(ph) * cw, X) * Ax(-sd * 5f * cw, Z));
                        Rot(fore[s], Ax(-14f * cw, X));
                    }
                    return;
                case ArmCarriage.Natural:
                    return;
            }
            if (free == HandUse.None) return;
            if (budgetUsed >= CarriageBudget || Cheap)
            {
                // Over budget or far: a rotation-only hint (arms in, swing damped) instead of IK.
                for (int s = 0; s < 2; s++)
                {
                    if ((free & (s == 0 ? HandUse.Left : HandUse.Right)) == 0) continue;
                    float sd = s == 0 ? -1f : 1f;
                    Rot(upper[s], Ax(sd * 12f * Mathf.Cos(ph) * cw, X));
                    Rot(fore[s], Ax(-25f * cw, X));
                }
                return;
            }
            budgetUsed++;
            var o = bones[iHips].localPosition - bindLocal[iHips];
            float bob = 0.012f * Mathf.Cos(ph);
            for (int s = 0; s < 2; s++)
            {
                var hb = s == 0 ? HandUse.Left : HandUse.Right;
                if ((free & hb) == 0) continue;
                float sd = s == 0 ? -1f : 1f;
                switch (life.Carriage)
                {
                    case ArmCarriage.Pockets:
                    case ArmCarriage.OnePocket:
                        ArmIK(s, o + new Vector3(sd * 0.168f, 0.935f + bob * 0.4f, 0.05f + sd * 0.01f * Mathf.Cos(ph)), new Vector3(sd * 0.6f, 0f, -1f), cw, 1.1f);
                        break;
                    case ArmCarriage.BehindBack:
                        ArmIK(s, o + new Vector3(sd * 0.035f, 0.99f, -0.16f), new Vector3(sd * 1f, -0.2f, -0.4f), cw, 0.8f);
                        break;
                    case ArmCarriage.StrapHold:
                        ArmIK(s, o + new Vector3(sd * 0.12f, 1.3f + bob, 0.11f), new Vector3(sd * 1f, -1f, -0.3f), cw, 1.15f);
                        break;
                    case ArmCarriage.Clasped:
                        ArmIK(s, o + new Vector3(sd * 0.025f, 0.98f + bob, 0.17f), new Vector3(sd * 1f, -0.6f, -0.5f), cw, 0.7f);
                        break;
                }
            }
        }

        // ------------------------------------------------------------ the acts

        /// <summary>Hand to a body-space point (follows the hips), mirrored for the left-handed when `mirror`.</summary>
        void H(int s, Vector3 o, float x, float y, float z, Vector3 pole, float w, float curl, bool mirror = false)
        {
            if (mirror) { s = 1 - s; x = -x; pole.x = -pole.x; }
            ArmIK(s, o + new Vector3(x, y, z), pole, w, Cheap ? -1f : curl);
        }

        /// <summary>The legs to the planted feet again after the hips moved (crouch, dance, weight shift).</summary>
        void ReLegs10()
        {
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                var yaw = Quaternion.Euler(0f, feet[s].CurYaw, 0f);
                SolveTwoBone(thigh[s], shin[s], foot[s], ankleT[s], yaw * new Vector3(side * 0.15f, 0f, 1f));
                bones[foot[s]].rotation = yaw * Ax(-feet[s].CurA, X);
                bones[toe[s]].localRotation = Ax(feet[s].CurToe, X);
            }
        }

        void Shrug10(float k) { Rot(clav[0], Ax(-k, Z)); Rot(clav[1], Ax(k, Z)); }

        /// <summary>Straighten the thumb (thumbs up) or the index (pointing) after a fist.</summary>
        void Unbend10(int s, int finger, float w)
        {
            if (Cheap) return;
            int a = fing[s, finger * 2], b = fing[s, finger * 2 + 1];
            bones[a].localRotation = Quaternion.Slerp(bones[a].localRotation, Quaternion.identity, w);
            bones[b].localRotation = Quaternion.Slerp(bones[b].localRotation, Quaternion.identity, w);
        }

        Vector3 TargetLocal10(Vector3 fallback)
        {
            if (!ActTarget10.HasValue) return fallback;
            return root.InverseTransformPoint(ActTarget10.Value);
        }

        void ActPose10(float w, ref FaceHint10 f)
        {
            float t = act10T, u = Act10Progress;
            bool mir = life.LeftHanded && (act10Info.Hands == HandUse.Right) && (Carry == CarryKind.None || Carry == CarryKind.Phone && !act10Info.Phone);
            float beat = t * (life.Tempo > 1f ? life.Tempo : 110f) / 60f * Mathf.PI * 2f;
            Vector3 o;
            switch (act10)
            {
                // ---------------- habits
                case LifeAct.WeightShift:
                {
                    float s = Mathf.Sin(t * 1.4f) * 0.045f;
                    bones[iHips].localPosition += new Vector3(s * w, -0.008f * w, 0f);
                    Rot(iHips, Ax(-s * 90f * w, Z));
                    Rot(iSpine, Ax(s * 60f * w, Z));
                    Rot(iHead, Ax(-s * 30f * w, Z));
                    ReLegs10();
                    break;
                }
                case LifeAct.TapFoot:
                {
                    ReLegs10();
                    float tap = Mathf.Max(0f, Mathf.Sin(t * 10f));
                    var yaw = Quaternion.Euler(0f, feet[1].CurYaw, 0f);
                    bones[foot[1]].rotation = yaw * Ax(-16f * tap * w, X);
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    H(0, o, -0.09f, 1.205f, 0.13f, new Vector3(1f, -0.5f, 0.1f), w, 0.9f);
                    H(1, o, 0.1f, 1.185f, 0.15f, new Vector3(-1f, -0.5f, 0.1f), w, 1f);
                    Rot(iHead, Ax(Mathf.Sin(t * 0.9f) * 8f * w, Y));
                    f.BrowDown = 40f; f.Frown = 20f;
                    break;
                }
                case LifeAct.HandsOnHips:
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    Rot(iChest, Ax(-4f * w, X));
                    H(0, o, -0.2f, 1.0f, -0.01f, new Vector3(-1f, 0.2f, -0.6f), w, 0.7f);
                    H(1, o, 0.2f, 1.0f, -0.01f, new Vector3(1f, 0.2f, -0.6f), w, 0.7f);
                    Rot(iHead, Ax(Mathf.Sin(t * 0.6f) * 10f * w, Y));
                    f.BrowDown = 20f;
                    break;
                case LifeAct.CheckWatch:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float up = Smooth(u / 0.25f) * Smooth((1f - u) / 0.2f);
                    H(0, o, -0.03f, 1.2f, 0.29f, new Vector3(-1f, -1f, -0.3f), w * up, 0.5f, mir);
                    Rot(mir ? hand[1] : hand[0], Ax((mir ? -1f : 1f) * 70f * w * up, Z));
                    Rot(iNeck, Ax(12f * w * up, X));
                    Rot(iHead, Ax(14f * w * up, X) * Ax((mir ? 10f : -10f) * w * up, Y));
                    f.BrowUp = 25f * up; f.Frown = u > 0.6f ? 25f : 0f;
                    break;
                }
                case LifeAct.Stretch:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float upW = Smooth(u / 0.2f) * Smooth((0.85f - u) / 0.15f);
                    float bend = Mathf.Sin(Mathf.Clamp01((u - 0.35f) / 0.45f) * Mathf.PI * 2f);
                    Rot(iSpine, Ax(-6f * upW * w, X) * Ax(10f * bend * upW * w, Z));
                    Rot(iChest, Ax(-6f * upW * w, X) * Ax(6f * bend * upW * w, Z));
                    H(0, o, -0.09f, 1.98f, 0.02f, new Vector3(-1f, 0f, -0.3f), w * upW, 0.25f);
                    H(1, o, 0.09f, 1.98f, 0.02f, new Vector3(1f, 0f, -0.3f), w * upW, 0.25f);
                    Rot(iHead, Ax(-10f * upW * w, X));
                    f.Squint = 60f * upW; f.Jaw = 35f * upW;
                    break;
                }
                case LifeAct.NeckRoll:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float a = t * 2.4f;
                    Rot(iNeck, Ax(10f * Mathf.Sin(a) * w, X) * Ax(12f * Mathf.Cos(a) * w, Z));
                    Rot(iHead, Ax(8f * Mathf.Sin(a) * w, X) * Ax(10f * Mathf.Cos(a) * w, Z));
                    H(1, o, 0.04f, 1.52f, -0.09f, new Vector3(1f, 1f, 0f), w, 0.4f, mir);
                    f.Squint = 45f; f.Frown = 15f;
                    break;
                }
                case LifeAct.TieShoe:
                {
                    float down = Smooth(u / 0.18f) * Smooth((1f - u) / 0.15f);
                    bones[iHips].localPosition += new Vector3(0.02f, -0.4f * down * w, -0.13f * down * w);
                    ReLegs10();
                    Rot(iSpine, Ax(34f * down * w, X));
                    Rot(iChest, Ax(16f * down * w, X));
                    Rot(iNeck, Ax(10f * down * w, X));
                    Rot(iHead, Ax(14f * down * w, X));
                    var ank = root.InverseTransformPoint(ankleT[1]);
                    float fid = 0.012f * Mathf.Sin(t * 13f);
                    ArmIK(1, ank + new Vector3(0.015f + fid, 0.07f, 0.09f), new Vector3(1f, 0.4f, 0.2f), w * down, Cheap ? -1f : 0.55f + 0.3f * Mathf.Sin(t * 11f));
                    ArmIK(0, ank + new Vector3(-0.06f - fid, 0.08f, 0.1f), new Vector3(-1f, 0.4f, 0.2f), w * down, Cheap ? -1f : 0.6f + 0.3f * Mathf.Sin(t * 9f));
                    break;
                }
                case LifeAct.PhoneCall:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    H(1, o, 0.1f, 1.62f, 0.02f, new Vector3(1f, -0.6f, -0.3f), w, 0.95f);
                    Rot(iHead, Ax(-6f * w, Z) * Ax(Mathf.Sin(t * 0.7f) * 12f * w, Y));
                    // The free hand talks along (or rests in a pocket between phrases).
                    float talk = Mathf.Max(0f, Mathf.Sin(t * 1.1f));
                    if (Carry != CarryKind.Bag)
                        H(0, o, -0.2f - 0.04f * Mathf.Sin(t * 2.3f), 1.02f + 0.08f * talk, 0.2f * talk + 0.04f, new Vector3(-1f, -1f, -0.4f), w * (0.35f + 0.65f * talk), 0.3f + 0.3f * talk);
                    f.Jaw = 10f + 14f * Mathf.Max(0f, Mathf.Sin(t * 9f)) * talk; f.BrowUp = 18f * talk;
                    break;
                }
                case LifeAct.PhoneLaugh:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float shake = Mathf.Sin(t * 15f) * Mathf.Max(0f, Mathf.Sin(t * 2.2f));
                    H(1, o, 0.05f, 1.18f, 0.25f, new Vector3(1f, -1.2f, -0.6f), w, 0.9f);
                    H(0, o, -0.02f, 1.12f, 0.21f, new Vector3(-1f, -1.2f, -0.5f), w * 0.8f, 0.6f);
                    Rot(iChest, Ax((6f + 4f * shake) * w, X));
                    Rot(iHead, Ax((16f - 6f * shake) * w, X));
                    Shrug10(3f * shake * w);
                    f.Smile = 85f; f.Jaw = 30f + 20f * shake; f.Squint = 45f;
                    break;
                }
                case LifeAct.Yawn:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float k = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
                    H(0, o, -0.22f, 1.62f + 0.1f * k, 0.02f, new Vector3(-1f, -0.3f, -0.6f), w * k, 0.4f);
                    H(1, o, 0.22f, 1.62f + 0.1f * k, 0.02f, new Vector3(1f, -0.3f, -0.6f), w * k, 0.4f);
                    Rot(iChest, Ax(-6f * k * w, X));
                    Rot(iHead, Ax(-14f * k * w, X));
                    f.Jaw = 95f * k; f.Squint = 70f * k; f.BrowUp = 30f * k;
                    break;
                }
                case LifeAct.ScratchHead:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float j = 0.012f * Mathf.Sin(t * 18f);
                    H(1, o, 0.05f + j, 1.76f, 0.0f, new Vector3(1f, 0.3f, -0.2f), w, 0.55f + 0.2f * Mathf.Sin(t * 18f), mir);
                    Rot(iHead, Ax((mir ? -8f : 8f) * w, Z) * Ax(4f * w, X));
                    f.Frown = 30f; f.BrowUp = 35f; f.Pucker = 20f;
                    break;
                }
                case LifeAct.AdjustHat:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float k = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
                    H(0, o, -0.09f, 1.78f, 0.05f, new Vector3(-1f, 0.2f, -0.2f), w * k, 0.5f);
                    H(1, o, 0.09f, 1.78f, 0.05f, new Vector3(1f, 0.2f, -0.2f), w * k, 0.5f);
                    Rot(iHead, Ax(6f * k * w, X) * Ax(4f * Mathf.Sin(t * 6f) * k * w, Z));
                    break;
                }
                case LifeAct.Selfie:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    bool peace = (int)(t / 1.6f) % 2 == 0;
                    H(1, o, 0.28f, 1.72f, 0.5f, new Vector3(1f, -1f, 0f), w, 0.95f);
                    Rot(iHead, Ax(9f * w, Z) * Ax(16f * w, Y) * Ax(-6f * w, X));
                    if (peace)
                    {
                        H(0, o, -0.14f, 1.6f, 0.2f, new Vector3(-1f, -1f, 0f), w, 1.25f);
                        Unbend10(0, 1, w); Unbend10(0, 2, w);
                    }
                    else H(0, o, -0.2f, 1.0f, 0.02f, new Vector3(-0.6f, 0.2f, -0.6f), w * 0.8f, 0.7f);
                    if (peace) f.Smile = 85f; else f.Pucker = 70f;
                    f.Squint = 25f;
                    break;
                }
                case LifeAct.FilmCar:
                {
                    var tl = TargetLocal10(new Vector3(0.6f, 1.2f, 6f));
                    float yaw = Mathf.Clamp(Mathf.Atan2(tl.x, tl.z) * Mathf.Rad2Deg, -75f, 75f);
                    Rot(iSpine, Ax(yaw * 0.3f * w, Y));
                    Rot(iChest, Ax(yaw * 0.3f * w, Y));
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    var q = Quaternion.Euler(0f, yaw * 0.6f, 0f);
                    var c = o + q * new Vector3(0f, 1.45f, 0.36f);
                    ArmIK(1, c + q * new Vector3(0.07f, 0f, 0f), q * new Vector3(1f, -1f, -0.2f), w, Cheap ? -1f : 0.9f);
                    ArmIK(0, c + q * new Vector3(-0.07f, 0f, 0f), q * new Vector3(-1f, -1f, -0.2f), w, Cheap ? -1f : 0.7f);
                    f.BrowUp = 35f; f.Smile = 25f;
                    break;
                }
                case LifeAct.LookBehind:
                {
                    float k = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
                    float dir = act10Variant % 2 == 0 ? 1f : -1f;
                    Rot(iSpine, Ax(dir * 18f * k * w, Y));
                    Rot(iChest, Ax(dir * 26f * k * w, Y));
                    Rot(iNeck, Ax(dir * 26f * k * w, Y));
                    Rot(iHead, Ax(dir * 30f * k * w, Y));
                    f.BrowUp = 25f * k;
                    break;
                }
                case LifeAct.PocketSearch:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float relief = Smooth((u - 0.78f) / 0.1f);
                    int spot = (int)(t / 0.55f) % 3;
                    float pat = 0.012f * Mathf.Sin(t * 22f);
                    float ww = w * (1f - relief);
                    for (int s = 0; s < 2; s++)
                    {
                        float sd = s == 0 ? -1f : 1f;
                        var p = spot == 0 ? new Vector3(sd * 0.175f, 0.95f, 0.06f) : spot == 1 ? new Vector3(sd * 0.1f, 1.3f, 0.14f) : new Vector3(sd * 0.12f, 0.96f, -0.13f);
                        H(s, o, p.x, p.y + pat, p.z, new Vector3(sd * 1f, 0f, spot == 2 ? -0.2f : -0.8f), ww, 0.2f);
                    }
                    Rot(iHead, Ax(16f * ww, X) * Ax(Mathf.Sin(t * 3f) * 10f * ww, Y));
                    // Found them: keys held up, relief.
                    if (relief > 0f) H(1, o, 0.12f, 1.42f, 0.3f, new Vector3(1f, -1f, 0f), w * relief, 0.9f);
                    f.BrowUp = 60f * (1f - relief); f.Frown = 30f * (1f - relief); f.Smile = 60f * relief;
                    break;
                }
                case LifeAct.DropAndPick:
                {
                    float bend = Smooth((u - 0.12f) / 0.22f) * Smooth((0.68f - u) / 0.18f);
                    bones[iHips].localPosition += new Vector3(0f, -0.26f * bend * w, -0.14f * bend * w);
                    ReLegs10();
                    Rot(iSpine, Ax(42f * bend * w, X));
                    Rot(iChest, Ax(14f * bend * w, X));
                    Rot(iHead, Ax(10f * bend * w, X));
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    var rootLocalGround = new Vector3(0.12f, 0.09f, 0.42f);
                    ArmIK(1, rootLocalGround, new Vector3(1f, 0.3f, 0.2f), w * bend, Cheap ? -1f : 0.9f);
                    // Dusting off afterwards.
                    float dust = Smooth((u - 0.72f) / 0.08f) * Smooth((1f - u) / 0.08f);
                    if (dust > 0f)
                    {
                        H(1, o, 0.12f + 0.03f * Mathf.Sin(t * 20f), 0.86f, 0.12f, new Vector3(1f, 0f, -0.6f), w * dust, 0.1f);
                        H(0, o, -0.12f - 0.03f * Mathf.Sin(t * 20f + 1f), 0.86f, 0.12f, new Vector3(-1f, 0f, -0.6f), w * dust, 0.1f);
                    }
                    f.BrowUp = 40f * (1f - bend); f.Frown = 25f * bend;
                    break;
                }

                // ---------------- weather
                case LifeAct.Shiver:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float tr = Mathf.Sin(t * 37f);
                    H(1, o, -0.15f, 1.31f, 0.11f, new Vector3(1f, -0.6f, -0.2f), w, 0.8f);
                    H(0, o, 0.15f, 1.27f, 0.13f, new Vector3(-1f, -0.6f, -0.2f), w, 0.8f);
                    Shrug10((9f + 1.5f * tr) * w);
                    Rot(iChest, Ax(5f * w, X) * Ax(1.6f * tr * w, Y));
                    Rot(iHead, Ax(8f * w, X));
                    bones[iHips].localPosition += new Vector3(0f, 0.004f * Mathf.Abs(Mathf.Sin(t * 5f)) * w, 0f);
                    f.Squint = 40f; f.Frown = 30f; f.Jaw = 6f + 6f * Mathf.Abs(Mathf.Sin(t * 28f));
                    break;
                }
                case LifeAct.FanFace:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float fan = Mathf.Sin(t * 12f);
                    H(1, o, 0.13f + 0.05f * fan, 1.55f, 0.22f, new Vector3(1f, -1f, -0.4f), w, 0.05f, mir);
                    Rot(mir ? hand[0] : hand[1], Ax(25f * fan * w, Y));
                    if (Carry != CarryKind.Bag) H(0, o, -0.2f, 1.0f, -0.01f, new Vector3(-1f, 0.2f, -0.6f), w * 0.8f, 0.7f, mir);
                    Rot(iHead, Ax(-8f * w, X));
                    f.Squint = 40f; f.Jaw = 25f; f.BrowUp = 20f;
                    break;
                }
                case LifeAct.WipeBrow:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float k = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI), sweep = Mathf.Clamp01((u - 0.25f) / 0.5f);
                    H(1, o, Mathf.Lerp(-0.06f, 0.14f, sweep), 1.73f, 0.12f, new Vector3(1f, -0.2f, -0.2f), w * k, 0.2f, mir);
                    Rot(iHead, Ax(8f * k * w, X));
                    f.Squint = 50f * k; f.Jaw = 15f * k;
                    break;
                }
                case LifeAct.RubHands:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float blow = Smooth((u - 0.6f) / 0.12f);
                    float rub = 0.035f * Mathf.Sin(t * 14f);
                    float y = Mathf.Lerp(1.2f, 1.53f, blow), z = Mathf.Lerp(0.26f, 0.15f, blow);
                    H(0, o, -0.02f, y, z + rub * (1f - blow), new Vector3(-1f, -1f, -0.3f), w, 0.3f);
                    H(1, o, 0.02f, y, z - rub * (1f - blow), new Vector3(1f, -1f, -0.3f), w, 0.3f);
                    Shrug10(6f * w);
                    Rot(iHead, Ax((10f - 6f * blow) * w, X));
                    f.Pucker = 70f * blow; f.Squint = 30f;
                    break;
                }

                // ---------------- social
                case LifeAct.WaveFriend:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    bool big = act10Variant % 2 == 0;
                    float wv = Mathf.Sin(t * 9f);
                    if (big) H(1, o, 0.3f + 0.1f * wv, 1.8f, 0.12f, new Vector3(1f, -0.4f, -0.3f), w, 0.05f, mir);
                    else H(1, o, 0.22f + 0.05f * wv, 1.45f, 0.24f, new Vector3(1f, -1f, -0.2f), w, 0.05f, mir);
                    Rot(iHead, Ax(-6f * w, X));
                    if (big) bones[iHips].localPosition += new Vector3(0f, 0.02f * Mathf.Max(0f, Mathf.Sin(t * 4.5f)) * w, 0f);
                    f.Smile = 80f; f.BrowUp = 45f;
                    break;
                }
                case LifeAct.Laugh:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float burst = Mathf.Max(0f, Mathf.Sin(t * 2.6f));
                    float shake = Mathf.Sin(t * 16f) * burst;
                    Rot(iSpine, Ax((6f + 10f * burst) * w, X));
                    Rot(iChest, Ax((4f + 5f * shake) * w, X));
                    Rot(iHead, Ax((-12f + 14f * burst) * w, X));
                    Shrug10(4f * shake * w);
                    H(1, o, 0.05f, 1.1f, 0.2f, new Vector3(1f, -1f, -0.5f), w, 0.4f);
                    float slap = Mathf.Max(0f, Mathf.Sin(t * 5.2f));
                    if (Carry != CarryKind.Bag) H(0, o, -0.2f, 0.82f + 0.08f * slap, 0.1f, new Vector3(-1f, -0.2f, -0.6f), w, 0.2f);
                    f.Smile = 90f; f.Jaw = 35f + 30f * burst; f.Squint = 60f;
                    break;
                }
                case LifeAct.Argue:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float jab = Mathf.Max(0f, Mathf.Sin(t * 5f));
                    float phrase = Mathf.Max(0f, Mathf.Sin(t * 1.3f));
                    Rot(iSpine, Ax(7f * w, X));
                    Rot(iNeck, Ax(10f * w, X));
                    Rot(iHead, Ax((-10f + 4f * jab) * w, X) * Ax(Mathf.Sin(t * 3f) * 6f * w, Y));
                    H(1, o, 0.12f, 1.36f, 0.4f + 0.07f * jab * phrase, new Vector3(1f, -1f, 0f), w, 1.2f, mir);
                    Unbend10(mir ? 0 : 1, 1, w * phrase);
                    H(0, o, -0.3f, 1.08f + 0.06f * (1f - phrase), 0.24f, new Vector3(-1f, -1f, -0.3f), w, 0.1f, mir);
                    f.BrowDown = 70f; f.Frown = 40f; f.Jaw = 15f + 25f * Mathf.Max(0f, Mathf.Sin(t * 10f)) * phrase;
                    break;
                }
                case LifeAct.Shrug:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float k = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
                    Shrug10(15f * k * w);
                    H(0, o, -0.3f, 1.0f, 0.18f, new Vector3(-1f, -1f, -0.2f), w * k, 0.15f);
                    H(1, o, 0.3f, 1.0f, 0.18f, new Vector3(1f, -1f, -0.2f), w * k, 0.15f);
                    Rot(hand[0], Ax(-60f * k * w, Z)); Rot(hand[1], Ax(60f * k * w, Z));
                    Rot(iHead, Ax(9f * k * w, Z));
                    f.BrowUp = 70f * k; f.Frown = 25f * k;
                    break;
                }
                case LifeAct.Facepalm:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float k = Smooth(u / 0.25f) * Smooth((1f - u) / 0.25f);
                    Rot(iNeck, Ax(8f * k * w, X));
                    Rot(iHead, Ax(14f * k * w, X));
                    H(1, o, 0.03f, 1.6f, 0.15f, new Vector3(1f, -1f, 0f), w * k, 0.2f, mir);
                    Shrug10(-4f * k * w);
                    f.Frown = 50f * k; f.Squint = 60f * k;
                    break;
                }
                case LifeAct.Clap:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float d = 0.03f + 0.08f * (0.5f + 0.5f * Mathf.Sin(t * 15f));
                    H(0, o, -d, 1.22f, 0.32f, new Vector3(-1f, -1f, -0.2f), w, 0.15f);
                    H(1, o, d, 1.22f, 0.32f, new Vector3(1f, -1f, -0.2f), w, 0.15f);
                    f.Smile = 75f; f.BrowUp = 40f;
                    break;
                }
                case LifeAct.ThumbsUp:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    H(1, o, 0.18f, 1.32f, 0.38f, new Vector3(1f, -1f, 0f), w, 1.3f, mir);
                    Unbend10(mir ? 0 : 1, 0, w);
                    Rot(mir ? hand[0] : hand[1], Ax((mir ? 1f : -1f) * 70f * w, Z));
                    Rot(iHead, Ax(Mathf.Max(0f, Mathf.Sin(t * 6f)) * 8f * w, X));
                    f.Smile = 70f; f.BrowUp = 30f;
                    break;
                }
                case LifeAct.Point:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    var tl = TargetLocal10(new Vector3(1.5f, 1.4f, 5f));
                    var sh = new Vector3(mir ? -0.17f : 0.17f, 1.42f, 0f) + o;
                    var dir = (tl - sh); dir.y = Mathf.Clamp(dir.y, -1f, 1.5f);
                    if (dir.z < 0.2f) dir.z = 0.2f;
                    var tgt = sh + dir.normalized * 0.6f;
                    ArmIK(mir ? 0 : 1, tgt, new Vector3(mir ? -1f : 1f, -1f, 0f), w, Cheap ? -1f : 1.2f);
                    Unbend10(mir ? 0 : 1, 1, w);
                    f.BrowUp = 50f; f.Jaw = 20f;
                    break;
                }
                case LifeAct.FistPump:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float p = Mathf.Max(0f, Mathf.Sin(t * 7f));
                    H(1, o, 0.2f, 1.3f + 0.5f * p, 0.18f - 0.1f * p, new Vector3(1f, -1f, -0.3f), w, 1.35f, mir);
                    Rot(iChest, Ax(-5f * p * w, X));
                    f.Smile = 80f; f.Jaw = 40f * p;
                    break;
                }
                case LifeAct.Nod:
                    Rot(iHead, Ax(Mathf.Max(0f, Mathf.Sin(t * 7f)) * 14f * w, X));
                    f.Smile = 25f;
                    break;
                case LifeAct.HeadShake:
                    Rot(iNeck, Ax(Mathf.Sin(t * 8f) * 8f * w, Y));
                    Rot(iHead, Ax(Mathf.Sin(t * 8f) * 12f * w, Y));
                    f.Frown = 40f; f.BrowDown = 30f;
                    break;

                // ---------------- dances (beat from the person's tempo)
                case LifeAct.DanceBounce:
                {
                    float b = 0.5f + 0.5f * Mathf.Cos(beat);
                    bones[iHips].localPosition += new Vector3(0.03f * Mathf.Sin(beat * 0.5f) * w, -0.06f * b * w, 0f);
                    ReLegs10();
                    Rot(iSpine, Ax(5f * w, X) * Ax(4f * Mathf.Sin(beat * 0.5f) * w, Z));
                    Rot(iHead, Ax(8f * Mathf.Sin(beat) * w, X));
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    for (int s = 0; s < 2; s++)
                    {
                        float sd = s == 0 ? -1f : 1f;
                        H(s, o, sd * 0.24f, 1.08f + 0.07f * Mathf.Sin(beat + s * Mathf.PI), 0.2f, new Vector3(sd * 1f, -1f, -0.3f), w, 1.0f);
                    }
                    f.Smile = 60f; f.Squint = 20f;
                    break;
                }
                case LifeAct.DanceShimmy:
                {
                    float sh = Mathf.Sin(beat * 2f);
                    bones[iHips].localPosition += new Vector3(0f, -0.03f * (0.5f + 0.5f * Mathf.Cos(beat)) * w, 0f);
                    ReLegs10();
                    Rot(iChest, Ax(13f * sh * w, Y));
                    Rot(clav[0], Ax(-6f * Mathf.Max(0f, sh) * w, Z)); Rot(clav[1], Ax(6f * Mathf.Max(0f, -sh) * w, Z));
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    H(0, o, -0.2f, 1.22f + 0.03f * sh, 0.24f, new Vector3(-1f, -1f, -0.2f), w, 0.6f);
                    H(1, o, 0.2f, 1.22f - 0.03f * sh, 0.24f, new Vector3(1f, -1f, -0.2f), w, 0.6f);
                    Rot(iHead, Ax(-6f * w, X) * Ax(-6f * sh * w, Y));
                    f.Smile = 70f; f.Pucker = 25f;
                    break;
                }
                case LifeAct.DanceArms:
                {
                    float b = 0.5f + 0.5f * Mathf.Cos(beat);
                    bones[iHips].localPosition += new Vector3(0f, -0.045f * b * w, 0f);
                    ReLegs10();
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float push = Mathf.Max(0f, Mathf.Sin(beat));
                    H(0, o, -0.22f, 1.62f + 0.18f * push, 0.08f, new Vector3(-1f, -0.4f, -0.4f), w, 0.15f);
                    H(1, o, 0.22f, 1.62f + 0.18f * push, 0.08f, new Vector3(1f, -0.4f, -0.4f), w, 0.15f);
                    Rot(hand[0], Ax(-70f * w, Z)); Rot(hand[1], Ax(70f * w, Z));
                    Rot(iHead, Ax(-8f * push * w, X));
                    f.Smile = 75f; f.Jaw = 30f * push;
                    break;
                }
                case LifeAct.DanceTwoStep:
                {
                    float sway = Mathf.Sin(beat * 0.5f);
                    float dip = 0.5f + 0.5f * Mathf.Cos(beat);
                    bones[iHips].localPosition += new Vector3(0.065f * sway * w, -0.05f * dip * w, 0f);
                    Rot(iHips, Ax(-8f * sway * w, Z));
                    ReLegs10();
                    Rot(iSpine, Ax(6f * sway * w, Z));
                    Rot(iChest, Ax(-6f * sway * w, Y));
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float snap = Mathf.Max(0f, Mathf.Sin(beat));
                    H(0, o, -0.25f, 1.08f + 0.12f * (sway < 0f ? snap : 0f), 0.16f, new Vector3(-1f, -1f, -0.3f), w, 0.5f + 0.6f * snap);
                    H(1, o, 0.25f, 1.08f + 0.12f * (sway > 0f ? snap : 0f), 0.16f, new Vector3(1f, -1f, -0.3f), w, 0.5f + 0.6f * snap);
                    Rot(iHead, Ax(5f * Mathf.Sin(beat) * w, X) * Ax(-5f * sway * w, Z));
                    f.Smile = 65f;
                    break;
                }

                // ---------------- reactions
                case LifeAct.DoubleTake:
                {
                    float away = Smooth(u / 0.2f) * Smooth((0.4f - u) / 0.1f);
                    float snap = Smooth((u - 0.38f) / 0.08f);
                    Rot(iHead, Ax(-28f * away * w, Y) * Ax(-6f * snap * w, X));
                    Rot(iChest, Ax(-4f * snap * w, X));
                    f.BrowUp = 85f * snap; f.Wide = 50f * snap; f.Jaw = 20f * snap;
                    break;
                }
                case LifeAct.WaveOff:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float flick = Smooth((u - 0.2f) / 0.25f);
                    float k = Smooth(u / 0.15f) * Smooth((1f - u) / 0.25f);
                    H(1, o, Mathf.Lerp(0.12f, 0.34f, flick), 1.28f - 0.08f * flick, Mathf.Lerp(0.28f, 0.16f, flick), new Vector3(1f, -1f, -0.4f), w * k, 0.1f, mir);
                    Rot(iHead, Ax(-28f * flick * w, Y) * Ax(6f * flick * w, X));
                    f.Frown = 45f; f.BrowDown = 35f; f.Squint = 25f;
                    break;
                }
                case LifeAct.WhatPalms:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float k = Smooth(u / 0.2f) * Smooth((1f - u) / 0.25f);
                    float pump = 0.03f * Mathf.Sin(t * 8f);
                    H(0, o, -0.33f, 1.12f + pump, 0.24f, new Vector3(-1f, -1f, -0.2f), w * k, 0.1f);
                    H(1, o, 0.33f, 1.12f + pump, 0.24f, new Vector3(1f, -1f, -0.2f), w * k, 0.1f);
                    Rot(hand[0], Ax(-60f * k * w, Z)); Rot(hand[1], Ax(60f * k * w, Z));
                    Shrug10(10f * k * w);
                    Rot(iNeck, Ax(-8f * k * w, X)); Rot(iHead, Ax(-4f * k * w, X));
                    f.BrowUp = 70f; f.Frown = 40f; f.Jaw = 30f;
                    break;
                }
                case LifeAct.Flustered:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    Rot(iNeck, Ax(10f * w, X));
                    Rot(iHead, Ax(12f * w, X) * Ax(-24f * w, Y) * Ax(5f * w, Z));
                    Rot(clav[0], Ax(4f * w, Y)); Rot(clav[1], Ax(-4f * w, Y));
                    H(1, o, 0.09f, 1.55f, 0.1f, new Vector3(1f, -1f, 0f), w, 0.3f);
                    if (Carry != CarryKind.Bag) H(0, o, 0.06f, 1.12f, 0.16f, new Vector3(-1f, -1f, -0.3f), w * 0.9f, 0.6f);
                    f.Smile = 45f; f.BrowUp = 50f; f.Blink = 25f;
                    break;
                }
                case LifeAct.Flattered:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float flick = Smooth((u - 0.35f) / 0.15f) * Smooth((0.75f - u) / 0.15f);
                    bones[iHips].localPosition += new Vector3(0.03f * w, -0.01f * w, 0f);
                    Rot(iHips, Ax(-5f * w, Z));
                    Rot(iChest, Ax(-6f * w, X));
                    Rot(iHead, Ax(-10f * w, X) * Ax(-6f * w, Z));
                    H(1, o, -0.03f, 1.31f, 0.17f, new Vector3(1f, -1f, -0.2f), w, 0.1f);
                    if (Carry != CarryKind.Bag) H(0, o, -0.13f, 1.7f, -0.03f, new Vector3(-1f, 0.4f, -0.2f), w * flick, 0.4f);
                    f.Smile = 75f; f.Squint = 25f; f.BrowUp = 20f;
                    break;
                }
                case LifeAct.CreepedOut:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    bones[iHips].localPosition += new Vector3(0f, 0f, -0.05f * w);
                    Rot(iSpine, Ax(-9f * w, X));
                    Rot(iNeck, Ax(-6f * w, X));
                    Rot(iHead, Ax(-6f * w, X) * Ax(-10f * w, Y) * Ax(6f * w, Z));
                    H(1, o, -0.1f, 1.28f, 0.12f, new Vector3(1f, -0.5f, 0.1f), w, 0.9f);
                    H(0, o, 0.1f, 1.26f, 0.14f, new Vector3(-1f, -0.5f, 0.1f), w, 1f);
                    Shrug10(6f * w);
                    f.BrowUp = 55f; f.Frown = 55f; f.Wide = 30f;
                    break;
                }
                case LifeAct.Annoyed:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    bones[iHips].localPosition += new Vector3(-0.03f * w, -0.008f * w, 0f);
                    H(1, o, -0.09f, 1.205f, 0.13f, new Vector3(1f, -0.5f, 0.1f), w, 0.9f);
                    H(0, o, 0.1f, 1.185f, 0.15f, new Vector3(-1f, -0.5f, 0.1f), w, 1f);
                    Rot(iHead, Ax(Mathf.Sin(t * 5f) * 7f * Smooth((u - 0.4f) / 0.2f) * w, Y) * Ax(-4f * w, X));
                    f.BrowDown = 65f; f.Frown = 45f; f.Squint = 30f;
                    break;
                }
                case LifeAct.StareBack:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    Rot(iSpine, Ax(6f * w, X));
                    Rot(iNeck, Ax(8f * w, X));
                    Rot(iHead, Ax(-8f * w, X));
                    H(0, o, -0.2f, 1.0f, -0.01f, new Vector3(-1f, 0.2f, -0.6f), w, 0.7f);
                    H(1, o, 0.2f, 1.0f, -0.01f, new Vector3(1f, 0.2f, -0.6f), w, 0.7f);
                    f.Squint = 75f; f.BrowDown = 55f; f.Blink = 0f;
                    break;
                }
                case LifeAct.Gasp:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float k = Smooth(u / 0.12f) * Smooth((1f - u) / 0.3f);
                    Rot(iSpine, Ax(-8f * k * w, X));
                    Rot(iHead, Ax(-6f * k * w, X));
                    H(1, o, 0.02f, 1.56f, 0.14f, new Vector3(1f, -1f, 0f), w * k, 0.25f, mir);
                    Shrug10(8f * k * w);
                    f.Wide = 65f; f.BrowUp = 90f; f.Jaw = 35f;
                    break;
                }
                case LifeAct.TipSalute:
                {
                    o = bones[iHips].localPosition - bindLocal[iHips];
                    float k = Smooth(u / 0.2f) * Smooth((1f - u) / 0.2f);
                    float flick = Smooth((u - 0.45f) / 0.2f);
                    H(1, o, Mathf.Lerp(0.1f, 0.34f, flick), 1.73f - 0.03f * flick, Mathf.Lerp(0.1f, 0.26f, flick), new Vector3(1f, -0.3f, -0.2f), w * k, 0.15f, mir);
                    Rot(iHead, Ax(4f * k * w, X));
                    f.Smile = 60f; f.Squint = 15f;
                    break;
                }
            }
        }

        /// <summary>HumanFace calls this after its own mood (round-10 hook): the life layer's face, unless fear or a blow wins.</summary>
        public void ApplyFace10(float[] want, int smile, int frown, int browUp, int browDown, int squint, int jaw, int wide, int pucker, int blinkL, int blinkR)
        {
            float k = Face10W * (1f - Mathf.Clamp01(Fear * 2f)) * (1f - Mathf.Clamp01(Wince * 10f));
            if (k <= 0.01f) return;
            var f = Face10;
            want[smile] = Mathf.Lerp(want[smile], Mathf.Max(want[smile] * 0.5f, f.Smile), k);
            want[frown] = Mathf.Lerp(want[frown], Mathf.Max(want[frown], f.Frown), k);
            want[browUp] = Mathf.Lerp(want[browUp], Mathf.Max(want[browUp], f.BrowUp), k);
            want[browDown] = Mathf.Lerp(want[browDown], Mathf.Max(want[browDown], f.BrowDown), k);
            want[squint] = Mathf.Lerp(want[squint], Mathf.Max(want[squint], f.Squint), k);
            want[jaw] = Mathf.Max(want[jaw], f.Jaw * k);
            want[wide] = Mathf.Max(want[wide], f.Wide * k);
            want[pucker] = Mathf.Max(want[pucker], f.Pucker * k);
            want[blinkL] = Mathf.Max(want[blinkL], f.Blink * k);
            want[blinkR] = Mathf.Max(want[blinkR], f.Blink * k);
        }
    }
}
