using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Per-frame overrides for scripted moments (getting into and out of vehicles): forced seat
    /// blends with a leading leg, ducking under the door frame, a hand reaching for a handle, and
    /// feet that stay where they were put.
    /// </summary>
    public struct HumanControls
    {
        /// <summary>-1: follow the motion. 0..1: blend into the car seat (getting in/out).</summary>
        public float Sit;
        /// <summary>-1: follow the motion. 0..1: blend onto the bike (mounting).</summary>
        public float Ride;
        /// <summary>Which leg goes in (or out, or over) first: 0 left, 1 right.</summary>
        public int LeadLeg;
        /// <summary>Head and back bent under a door frame, 0..1, and which way (-1 left, +1 right).</summary>
        public float Duck, DuckSide;
        /// <summary>A hand reaching (0 left, 1 right, -1 none) for a world point.</summary>
        public int Hand;
        public Vector3 HandTarget;
        public float HandWeight;
        /// <summary>Feet stay planted where they are (no automatic steps).</summary>
        public bool Hold;
        /// <summary>A foot (0 left, 1 right, -1 none) placed at a world point (a leg swung over a bike seat).</summary>
        public int Leg;
        public Vector3 LegTarget;
        public float LegWeight;

        public static HumanControls None => new HumanControls { Sit = -1f, Ride = -1f, Hand = -1, Leg = -1 };
    }

    public sealed partial class HumanAnimator
    {
        public HumanControls Controls = HumanControls.None;

        // ---- strikes and guard
        float strikeT = -1f, strikeDur, strikeContact, guardW, guardHold, lastStrikeEnd = -9f;
        int combo;
        StrikeMove move;
        static readonly StrikeMove[] Combo = { StrikeMove.Jab, StrikeMove.Cross, StrikeMove.LeadHook, StrikeMove.Cross, StrikeMove.Uppercut, StrikeMove.RearHook };
        public StrikeMove CurrentMove => move;
        /// <summary>Seconds from the start of the current punch to the fist landing.</summary>
        public float ContactTime => strikeContact;
        public bool Guarding => guardW > 0.5f;
        public int StrikesThrown { get; private set; }

        // ---- reactions
        Vector3 hitAng, hitVel, headAng, headVel;
        float hitArms, wince;
        float flinchT = -1f, flinchS; Vector3 flinchDir;
        float dodgeT = -1f, dodgeS; Vector3 dodgeAway, dodgeThreat;
        float airLift, fleeT, glanceT = 2f, glanceW;
        public int DodgesStarted { get; private set; }
        public int HitsTaken { get; private set; }
        public bool Dodging => dodgeT >= 0f;
        public bool Flinching => flinchT >= 0f;

        // ---- for the face
        public float Fear { get; private set; }
        public float Wince => wince;
        public float Anger => Mathf.Max(guardW * 0.6f, strikeT >= 0f ? 1f : 0f);
        public float Focus => (sitW > 0.5f || rideW > 0.5f) ? Smooth((Drive.Speed - 15f) / 20f) : 0f;
        public float Effort => Mathf.Max(run * moving * 0.6f, sprint);

        void ResetActions()
        {
            strikeT = -1f; guardW = 0f; guardHold = 0f; combo = 0;
            hitAng = hitVel = headAng = headVel = Vector3.zero; hitArms = 0f; wince = 0f;
            flinchT = -1f; dodgeT = -1f; airT = -1f; airLift = 0f; fleeT = 0f; glanceW = 0f;
            fallT = -1f; lieW = 0f; fallW = 0f; getUpT = -1f; pendingFall = Vector3.zero;
            mirrorW = 0f; footDownW = 0f; drRoll = drRollV = drPitch = drPitchV = 0f;
            sitW = rideW = seatW = cowerW = surrenderW = 0f;
            lastMotion = HumanMotion.Stand;
        }

        void TickActions(float dt)
        {
            lastDt = dt;
            if (fallT >= 0f) fallW = Mathf.Min(1f, fallW + dt / 0.1f);
            if (strikeT >= 0f)
            {
                strikeT += dt;
                if (strikeT > strikeDur) { strikeT = -1f; lastStrikeEnd = time; }
            }
            guardHold -= dt;
            float gWant = guardHold > 0f || strikeT >= 0f ? 1f : 0f;
            guardW = Mathf.MoveTowards(guardW, gWant, dt / (gWant > guardW ? 0.1f : 0.45f));

            if (flinchT >= 0f) { flinchT += dt; if (flinchT > 0.85f) flinchT = -1f; }
            if (dodgeT >= 0f) { dodgeT += dt; if (dodgeT > 1.1f) dodgeT = -1f; }
            if (airT >= 0f)
            {
                airT += dt;
                airLift = 0.13f * dodgeS * Mathf.Sin(Mathf.PI * Mathf.Clamp01(airT / airDur));
                if (airT >= airDur)
                {
                    // Landing: the feet are planted where they came down.
                    airT = -1f; airLift = 0f;
                    for (int s = 0; s < 2; s++) PlantFoot(s, feet[s].Cur, feet[s].CurYaw);
                }
            }
            fleeT = motion == HumanMotion.Flee ? fleeT + dt : 0f;
            glanceT -= dt;
            if (glanceT <= 0f) { glanceT = glanceW > 0.5f ? 1.4f + Rand() * 1.8f : 0.55f; }
            glanceW = Mathf.MoveTowards(glanceW, motion == HumanMotion.Flee && glanceT < 0.55f && fleeT > 1f ? 1f : 0f, dt / 0.18f);
            wince = Mathf.MoveTowards(wince, 0f, dt / 0.7f);

            float fear = motion == HumanMotion.Flee ? 0.8f : 0f;
            if (motion == HumanMotion.Cower) fear = 1f;
            if (dodgeT >= 0f) fear = Mathf.Max(fear, DodgeEnv());
            if (flinchT >= 0f) fear = Mathf.Max(fear, FlinchEnv() * 0.8f * flinchS);
            Fear = Mathf.MoveTowards(Fear, fear, dt / 0.15f);
            TickDriving(dt);
        }

        // ------------------------------------------------------------ brawling

        void StartStrike()
        {
            bool chain = strikeT >= 0f ? strikeT > strikeContact : time - lastStrikeEnd < 0.7f;
            combo = chain ? combo + 1 : 0;
            move = Combo[combo % Combo.Length];
            strikeContact = move == StrikeMove.Jab ? 0.11f : move == StrikeMove.Cross ? 0.15f : 0.18f;
            strikeDur = strikeContact + (move == StrikeMove.Jab ? 0.24f : 0.3f);
            strikeT = 0f;
            guardHold = 2.6f;
            StrikesThrown++;
        }

        /// <summary>Raise the guard without punching (squaring up).</summary>
        public void RaiseGuard(float seconds) => guardHold = Mathf.Max(guardHold, seconds);

        void GuardAndStrike()
        {
            float g = Smooth(guardW);
            if (g < 0.001f) return;
            var o = bones[iHips].localPosition - bindLocal[iHips];
            o.x = 0f;
            // Bob and weave a little while squared up.
            float weave = strikeT < 0f ? Mathf.Sin(time * 2.1f) : 0f;
            var guardL = o + new Vector3(-0.1f + 0.02f * weave, 1.4f, 0.27f);
            var guardR = o + new Vector3(0.11f + 0.02f * weave, 1.37f, 0.19f);
            Rot(iSpine, Ax(3f * weave * g, Z));
            Rot(iHead, Ax(5f * g, X));
            var tL = guardL; var tR = guardR;
            var poleL = new Vector3(-1f, -0.7f, -0.5f); var poleR = new Vector3(1f, -0.7f, -0.5f);
            if (strikeT >= 0f)
            {
                float c = strikeContact, t = strikeT;
                float j;
                if (t < 0.3f * c) j = -0.15f * Smooth(t / (0.3f * c));
                else if (t < c) j = Mathf.Lerp(-0.15f, 1f, Smooth((t - 0.3f * c) / (0.7f * c)));
                else if (t < c + 0.05f) j = 1f;
                else j = 1f - Smooth((t - c - 0.05f) / Mathf.Max(0.05f, strikeDur - c - 0.05f));
                float jp = Mathf.Max(0f, j);
                switch (move)
                {
                    case StrikeMove.Jab:
                        tL = Vector3.LerpUnclamped(guardL, o + new Vector3(-0.03f, 1.42f, 0.66f), j);
                        Rot(iChest, Ax(12f * jp, Y));
                        break;
                    case StrikeMove.Cross:
                        tR = Vector3.LerpUnclamped(guardR, o + new Vector3(0.0f, 1.43f, 0.66f), j);
                        Rot(iHips, Ax(-16f * jp, Y));
                        Rot(iChest, Ax(-30f * jp, Y));
                        break;
                    case StrikeMove.LeadHook:
                    {
                        // Round from the side at head height, elbow up.
                        float a = Mathf.Lerp(-0.6f, 0.9f, jp);
                        var hook = o + new Vector3(-0.32f * Mathf.Cos(a * 1.3f) + 0.04f, 1.39f, 0.3f + 0.2f * Mathf.Sin(Mathf.Max(0f, a)));
                        tL = Vector3.Lerp(guardL, hook, Smooth(jp * 1.5f));
                        poleL = Vector3.Lerp(poleL, new Vector3(-1f, 0.9f, -0.2f), jp);
                        Rot(iChest, Ax(Mathf.Lerp(-12f, 34f, jp) * g, Y));
                        Rot(iHips, Ax(Mathf.Lerp(-4f, 14f, jp) * g, Y));
                        break;
                    }
                    case StrikeMove.RearHook:
                    {
                        float a = Mathf.Lerp(-0.6f, 0.9f, jp);
                        var hook = o + new Vector3(0.33f * Mathf.Cos(a * 1.3f) - 0.04f, 1.39f, 0.3f + 0.2f * Mathf.Sin(Mathf.Max(0f, a)));
                        tR = Vector3.Lerp(guardR, hook, Smooth(jp * 1.5f));
                        poleR = Vector3.Lerp(poleR, new Vector3(1f, 0.9f, -0.2f), jp);
                        Rot(iChest, Ax(Mathf.Lerp(12f, -38f, jp) * g, Y));
                        Rot(iHips, Ax(Mathf.Lerp(4f, -16f, jp) * g, Y));
                        break;
                    }
                    case StrikeMove.Uppercut:
                    {
                        // Dip, then drive up through the chin.
                        var low = o + new Vector3(0.12f, 1.12f, 0.25f);
                        var top = o + new Vector3(0.02f, 1.52f, 0.42f);
                        tR = j < 0.35f ? Vector3.Lerp(guardR, low, Smooth(j / 0.35f)) : Vector3.Lerp(low, top, Smooth((j - 0.35f) / 0.65f));
                        if (j < 0f) tR = Vector3.Lerp(guardR, low, -j * 4f);
                        poleR = new Vector3(1f, -1f, -0.2f);
                        Rot(iChest, Ax(-20f * jp, Y) * Ax(-8f * jp, X));
                        break;
                    }
                }
                // Weight goes into the punch: over the front foot, knees giving a little.
                bones[iHips].localPosition += new Vector3(0f, -0.025f * jp, 0.05f * jp) * g;
                Rot(iSpine, Ax(6f * jp * g, X));
            }
            ArmIK(0, tL, poleL, g, -1f);
            ArmIK(1, tR, poleR, g, -1f);
            if (!Cheap) { SetCurl(0, 1.55f, g); SetCurl(1, 1.55f, g); }
        }

        // ------------------------------------------------------------ carrying, fleeing, talking on the move

        float CarrySwing(int s)
        {
            switch (Carry)
            {
                case CarryKind.Coffee: return s == 1 ? 0.2f : 1f;
                case CarryKind.Bag: return s == 0 ? 0.5f : 1f;
                case CarryKind.Phone: return 0.1f;
                default: return 1f;
            }
        }

        void CarryArms()
        {
            if (Carry == CarryKind.None || guardW > 0.5f) return;
            var o = bones[iHips].localPosition - bindLocal[iHips];
            o.x = 0f;
            float bounce = Mathf.Sin(phase * 2f) * 0.006f * moving;
            switch (Carry)
            {
                case CarryKind.Coffee:
                    // Cup held at the waist, forearm level, kept steady.
                    ArmIK(1, o + new Vector3(0.2f, 1.07f + bounce, 0.2f), new Vector3(1f, -1f, -0.4f), 1f, 0.95f);
                    break;
                case CarryKind.Bag:
                    // Bag hanging from the left hand, arm a little out to clear it.
                    Rot(upper[0], Ax(-6f, Z));
                    if (!Cheap) SetCurl(0, 1.15f, 1f);
                    break;
                case CarryKind.Phone:
                    // Texting on the move: both hands at the chest, head down.
                    ArmIK(1, o + new Vector3(0.05f, 1.16f + bounce, 0.25f), new Vector3(1f, -1.2f, -0.6f), 1f, 0.9f);
                    ArmIK(0, o + new Vector3(-0.03f, 1.12f + bounce, 0.22f), new Vector3(-1f, -1.2f, -0.5f), 0.85f, 0.6f);
                    Rot(iNeck, Ax(10f, X));
                    Rot(iHead, Ax(16f, X));
                    break;
            }
        }

        void FleeArms()
        {
            if (motion != HumanMotion.Flee || fleeT > 1.3f) return;
            // The first second of running away: hands up by the head.
            float w = 1f - Smooth((fleeT - 0.6f) / 0.7f);
            var o = bones[iHips].localPosition - bindLocal[iHips];
            o.x = 0f;
            ArmIK(0, o + new Vector3(-0.15f, 1.6f, 0.12f), new Vector3(-1f, -0.3f, -0.6f), w, 0.6f);
            ArmIK(1, o + new Vector3(0.15f, 1.6f, 0.1f), new Vector3(1f, -0.3f, -0.6f), w, 0.6f);
            Rot(iNeck, Ax(8f * w, X));
        }

        float FleeGlance() => glanceW * (Mathf.Sin(time * 0.37f) > 0f ? 1f : -1f) * 55f;

        void WalkGesture()
        {
            if (WalkTalk <= 0.01f || Carry == CarryKind.Phone || guardW > 0.1f) return;
            float gest = WalkTalk * (Speaking ? 1f : 0.2f) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(time * 1.7f)), 2f);
            Rot(upper[1], Ax(-14f * gest, X));
            Rot(fore[1], Ax(-38f * gest, X) * Ax(25f * gest, Y));
        }

        // ------------------------------------------------------------ reactions

        /// <summary>A blow landing: localDir is the way the blow travels (body space), strength 0..1.</summary>
        public void Hit(Vector3 localDir, float strength, bool head)
        {
            localDir.y = 0f;
            if (localDir.sqrMagnitude < 1e-4f) localDir = Vector3.back;
            localDir.Normalize();
            float k = 260f * Mathf.Clamp(strength, 0.1f, 1.5f);
            headVel.x += localDir.z * k * (head ? 1.5f : 0.5f);
            headVel.y += localDir.x * k * (head ? 1.2f : 0.3f);
            headVel.z -= localDir.x * k * 0.6f;
            hitVel.x += localDir.z * k * 0.6f;
            hitVel.y += localDir.x * k * 0.25f;
            hitVel.z -= localDir.x * k * 0.5f;
            hitArms = Mathf.Max(hitArms, Mathf.Clamp01(strength));
            wince = 1f;
            HitsTaken++;
        }

        /// <summary>A startle at something sudden (sourceLocal: direction of the noise, body space).</summary>
        public void Flinch(Vector3 sourceLocal, float strength)
        {
            sourceLocal.y = 0f;
            flinchDir = sourceLocal.sqrMagnitude > 1e-4f ? sourceLocal.normalized : Vector3.forward;
            flinchS = Mathf.Clamp01(strength);
            flinchT = 0f;
        }

        /// <summary>Jumping out of the way: awayLocal where to go, threatLocal where it comes from (body space).</summary>
        public void Dodge(Vector3 awayLocal, Vector3 threatLocal, float strength)
        {
            awayLocal.y = 0f; threatLocal.y = 0f;
            dodgeAway = awayLocal.sqrMagnitude > 1e-4f ? awayLocal.normalized : Vector3.left;
            dodgeThreat = threatLocal.sqrMagnitude > 1e-4f ? threatLocal.normalized : Vector3.forward;
            dodgeS = Mathf.Clamp01(strength);
            dodgeT = 0f;
            DodgesStarted++;
            if (dodgeS > 0.35f && airT < 0f && sitW < 0.1f && seatW < 0.1f)
            {
                airT = 0f;
                airDur = 0.18f + 0.14f * dodgeS;
            }
        }

        float FlinchEnv()
        {
            float t = flinchT;
            if (t < 0f) return 0f;
            return t < 0.07f ? t / 0.07f : t < 0.3f ? 1f : 1f - Smooth((t - 0.3f) / 0.55f);
        }

        float DodgeEnv()
        {
            float t = dodgeT;
            if (t < 0f) return 0f;
            return t < 0.08f ? t / 0.08f : t < 0.55f ? 1f : 1f - Smooth((t - 0.55f) / 0.55f);
        }

        void Reactions(float dt, float ground)
        {
            // Springs for hits: the head snaps away and comes back with a little overshoot.
            const float om = 11f, ze = 0.5f;
            hitAng.x = Wobble(hitAng.x, ref hitVel.x, 0f, om, ze, dt);
            hitAng.y = Wobble(hitAng.y, ref hitVel.y, 0f, om, ze, dt);
            hitAng.z = Wobble(hitAng.z, ref hitVel.z, 0f, om, ze, dt);
            headAng.x = Wobble(headAng.x, ref headVel.x, 0f, 14f, 0.45f, dt);
            headAng.y = Wobble(headAng.y, ref headVel.y, 0f, 14f, 0.45f, dt);
            headAng.z = Wobble(headAng.z, ref headVel.z, 0f, 14f, 0.45f, dt);
            hitAng = Vector3.ClampMagnitude(hitAng, 30f);
            headAng = Vector3.ClampMagnitude(headAng, 45f);
            hitArms = Mathf.MoveTowards(hitArms, 0f, dt / 0.5f);
            float live = 1f - ground;
            if (hitAng.sqrMagnitude + headAng.sqrMagnitude > 0.01f)
            {
                Rot(iSpine, Ax(hitAng.x * 0.35f * live, X) * Ax(hitAng.z * 0.35f * live, Z) * Ax(hitAng.y * 0.3f * live, Y));
                Rot(iChest, Ax(hitAng.x * 0.4f * live, X) * Ax(hitAng.z * 0.4f * live, Z));
                Rot(iNeck, Ax(headAng.x * 0.4f, X) * Ax(headAng.y * 0.4f, Y) * Ax(headAng.z * 0.4f, Z));
                Rot(iHead, Ax(headAng.x * 0.6f, X) * Ax(headAng.y * 0.6f, Y) * Ax(headAng.z * 0.6f, Z));
            }
            if (hitArms > 0.01f && live > 0.5f)
            {
                float a = Smooth(hitArms);
                for (int s = 0; s < 2; s++)
                {
                    float side = s == 0 ? -1f : 1f;
                    Rot(upper[s], Ax(-28f * a, X) * Ax(side * 22f * a, Z));
                    Rot(fore[s], Ax(-30f * a, X));
                }
            }

            var o = bones[iHips].localPosition - bindLocal[iHips];
            o.x = 0f;
            float fe = FlinchEnv() * live;
            if (fe > 0.001f)
            {
                float s = flinchS * fe;
                // Shoulders up, head down and away, the body shying away from the noise.
                Rot(clav[0], Ax(-11f * s, Z)); Rot(clav[1], Ax(11f * s, Z));
                Rot(iSpine, Ax(6f * s, X) * Ax(flinchDir.x * 9f * s, Z) * Ax(-flinchDir.x * 6f * s, Y));
                Rot(iNeck, Ax(6f * s, X));
                Rot(iHead, Ax(10f * s, X) * Ax(-Mathf.Sign(flinchDir.x) * 16f * s, Y));
                if (flinchS > 0.45f)
                {
                    float aw = fe * Mathf.Clamp01((flinchS - 0.45f) * 2.5f);
                    ArmIK(0, o + new Vector3(-0.09f, 1.46f, 0.24f), new Vector3(-1f, -0.6f, -0.3f), aw, 0.7f);
                    ArmIK(1, o + new Vector3(0.09f, 1.48f, 0.22f), new Vector3(1f, -0.6f, -0.3f), aw, 0.7f);
                }
            }
            float de = DodgeEnv() * live;
            if (de > 0.001f)
            {
                float s = de * Mathf.Max(0.5f, dodgeS);
                // Lean away from the car, hands up and spread towards it.
                var axis = Vector3.Cross(Vector3.up, dodgeAway);
                Rot(iSpine, Quaternion.AngleAxis(16f * s, axis));
                Rot(iChest, Quaternion.AngleAxis(6f * s, axis));
                Rot(clav[0], Ax(-8f * s, Z)); Rot(clav[1], Ax(8f * s, Z));
                var t = dodgeThreat;
                var perp = new Vector3(t.z, 0f, -t.x);
                for (int k = 0; k < 2; k++)
                {
                    float side = k == 0 ? -1f : 1f;
                    var tgt = o + new Vector3(0f, 1.32f, 0f) + t * 0.32f + perp * (0.17f * side * (Vector3.Dot(perp, Vector3.right) >= 0f ? 1f : -1f));
                    ArmIK(k, tgt, new Vector3(side * 1f, -0.8f, -0.3f), de, 0.15f);
                }
            }
        }

        /// <summary>Scripted hand reach and ducking (vehicle transitions).</summary>
        void HandOverrides()
        {
            var c = Controls;
            if (c.Duck > 0.001f)
            {
                float d = Smooth(c.Duck);
                Rot(iSpine, Ax(18f * d, X) * Ax(c.DuckSide * 8f * d, Z));
                Rot(iChest, Ax(10f * d, X));
                Rot(iNeck, Ax(16f * d, X) * Ax(c.DuckSide * 6f * d, Z));
                Rot(iHead, Ax(8f * d, X));
            }
            if (c.Hand >= 0 && c.HandWeight > 0.001f)
            {
                float side = c.Hand == 0 ? -1f : 1f;
                ArmIKWorld(c.Hand, c.HandTarget, root.rotation * new Vector3(side * 1f, -0.6f, -0.4f), Smooth(c.HandWeight), 0.95f);
            }
            if (c.Leg >= 0 && c.LegWeight > 0.001f)
            {
                int s = c.Leg;
                float side = s == 0 ? -1f : 1f;
                var qa = bones[thigh[s]].localRotation; var qb = bones[shin[s]].localRotation;
                SolveTwoBone(thigh[s], shin[s], foot[s], c.LegTarget, root.rotation * new Vector3(side * 0.4f, 0.5f, 1f));
                float w = Smooth(c.LegWeight);
                bones[thigh[s]].localRotation = Quaternion.Slerp(qa, bones[thigh[s]].localRotation, w);
                bones[shin[s]].localRotation = Quaternion.Slerp(qb, bones[shin[s]].localRotation, w);
            }
        }
    }
}
