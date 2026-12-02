using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Facial animation through the head's blend shapes (and the beard's, which carries the same
    /// shapes): blinks at natural random intervals (now and then a double blink), quick eye
    /// saccades between fixation points with the eyeballs turning, and expressions from what the
    /// body is doing.
    ///
    /// Round 4: speech is phrases of syllables with pauses between them, each syllable a mouth
    /// shape (open, wide, rounded, closed lips, lip-to-teeth) with the jaw leading; listeners
    /// smile and raise their brows. Expressions follow the moment: fear when fleeing, dodging or
    /// startled, a wince when hit, a scowl squared up or punching, effort running, focus driving
    /// fast, a smile idling or chatting, eyes shut when down. The eyes jump ahead of quick head
    /// turns and often blink as they do.
    /// </summary>
    public sealed class HumanFace
    {
        static readonly string[] Names = { "blinkL", "blinkR", "smile", "frown", "browUp", "browDown", "jawOpen", "pucker", "wide", "squint" };
        const int BlinkL = 0, BlinkR = 1, Smile = 2, Frown = 3, BrowUp = 4, BrowDown = 5, Jaw = 6, Pucker = 7, Wide = 8, Squint = 9;

        readonly SkinnedMeshRenderer[] targets;
        readonly int[][] index;
        readonly float[] weight = new float[Names.Length];
        readonly float[] want = new float[Names.Length];
        readonly Transform eyeL, eyeR;
        float time, nextBlink, blinkT = -1f, nextSaccade;
        bool doubleBlink;
        Vector2 gaze, gazeTarget;
        uint rng;
        public bool Talking;
        /// <summary>In a conversation: speaking (mouth moves) or listening (the partner speaks).</summary>
        public bool Speaking = true;
        /// <summary>Chatting while walking along with someone.</summary>
        public bool WalkTalk;
        // Speech: phrase / pause timing and the current syllable's mouth shape.
        float phraseLeft, pauseLeft, sylT, sylDur = 0.18f, sylJaw, sylWide, sylRound, sylPress;
        bool turnBlinked;
        /// <summary>World point the eyes should fixate (null = wander). Set by HumanView.SetAttention.</summary>
        public Vector3? Target;
        Vector3? lastTarget;
        readonly float[] rest = new float[Names.Length];        // per-person resting asymmetry

        /// <summary>Small per-person asymmetries: one lid a touch lower, a resting brow and mouth set.</summary>
        public void SetCharacter(int marks)
        {
            uint h = (uint)marks * 2654435761u + 12345u;
            float R() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return (h & 0xFFFF) / 65535f; }
            rest[BlinkL] = R() * 5f; rest[BlinkR] = R() * 5f;
            rest[Smile] = R() * 8f; rest[BrowUp] = R() * 10f; rest[Squint] = R() * 8f; rest[Frown] = R() * 6f;
            rest[Wide] = 30f + R() * 12f;      // the base mesh's lids sit low (heavy-lidded): open them (round 5: more)
        }

        public HumanFace(SkinnedMeshRenderer[] faces, Transform eyeL, Transform eyeR, ulong seed)
        {
            targets = faces;
            index = new int[faces.Length][];
            for (int f = 0; f < faces.Length; f++)
            {
                index[f] = new int[Names.Length];
                var mesh = faces[f] != null ? faces[f].sharedMesh : null;
                for (int i = 0; i < Names.Length; i++) index[f][i] = mesh != null ? mesh.GetBlendShapeIndex(Names[i]) : -1;
            }
            this.eyeL = eyeL; this.eyeR = eyeR;
            rng = (uint)(seed * 2654435761UL) | 1u;
            nextBlink = 0.5f + Rand() * 3f;
            nextSaccade = Rand();
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        float Rand()
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
            return (rng & 0xFFFFFF) / 16777216f;
        }

        public void Update(float dt, HumanAnimator anim, float turnLook)
        {
            time += dt;
            for (int i = 0; i < want.Length; i++) want[i] = rest[i];
            var m = anim.Motion;
            bool down = m == HumanMotion.Down;

            // Mood, strongest first.
            float fear = anim.Fear, wince = anim.Wince, anger = anim.Anger, focus = anim.Focus, effort = anim.Effort;
            bool talkingNow = (Talking || WalkTalk) && !down;
            if (wince > 0.05f)
            {
                // A blow: eyes screwed up, teeth clenched, mouth stretched.
                want[Squint] = 85f * wince; want[Frown] = 60f * wince; want[BrowDown] = 70f * wince; want[Wide] = 45f * wince;
                want[BlinkL] = Mathf.Max(want[BlinkL], 55f * wince); want[BlinkR] = Mathf.Max(want[BlinkR], 65f * wince);
            }
            if (fear > 0.05f)
            {
                want[BrowUp] = Mathf.Max(want[BrowUp], 85f * fear); want[Wide] = Mathf.Max(want[Wide], 40f * fear);
                want[Jaw] = Mathf.Max(want[Jaw], 30f * fear); want[Frown] = Mathf.Max(want[Frown], 25f * fear);
                want[Smile] = 0f;
            }
            else if (anger > 0.05f)
            {
                want[BrowDown] = Mathf.Max(want[BrowDown], 90f * anger); want[Squint] = Mathf.Max(want[Squint], 50f * anger);
                want[Frown] = Mathf.Max(want[Frown], 35f * anger); want[Wide] = Mathf.Max(want[Wide], 22f * anger);
                want[Smile] = 0f;
            }
            else if (m == HumanMotion.Sit || m == HumanMotion.Ride)
            {
                // Driving: relaxed, focused as the speed climbs.
                want[BrowDown] = 10f + 35f * focus; want[Squint] = 8f + 30f * focus;
                want[Smile] = Mathf.Max(0f, Mathf.Sin(time * 0.11f + (rng % 5u)) - 0.5f) * 30f * (1f - focus);
            }
            else if (wince < 0.05f)
            {
                float rest = Mathf.Max(0f, Mathf.Sin(time * 0.13f + (rng % 7u)) - 0.2f) * 45f;
                want[Smile] = rest * (1f - anim.RunAmount);
                want[Jaw] = effort * (12f + 8f * Mathf.Sin(time * 9f));   // breathing hard
                want[BrowDown] = Mathf.Max(want[BrowDown], 25f * effort);
                want[Squint] = Mathf.Max(want[Squint], 18f * effort);
                want[BrowUp] = Mathf.Max(0f, Mathf.Sin(time * 0.31f + 1.7f) - 0.7f) * 60f;
                if (talkingNow) want[Smile] = Mathf.Max(want[Smile], Speaking ? 22f : 38f);
            }

            anim.ApplyFace10(want, Smile, Frown, BrowUp, BrowDown, Squint, Jaw, Wide, Pucker, BlinkL, BlinkR);   // Round 10: the life layer's face

            // Speech: phrases of syllables with pauses; each syllable a mouth shape, the jaw leading.
            if (talkingNow && Speaking && fear < 0.5f)
            {
                if (pauseLeft > 0f)
                {
                    pauseLeft -= dt;
                    if (pauseLeft <= 0f) { phraseLeft = 0.7f + Rand() * 2.1f; sylT = sylDur; }
                }
                else
                {
                    phraseLeft -= dt;
                    sylT += dt;
                    if (sylT >= sylDur)
                    {
                        sylT = 0f;
                        sylDur = 0.11f + Rand() * 0.13f;
                        float r = Rand();
                        // open "ah", wide "ee", rounded "oo", closed "m/b/p", lip-teeth "f/v", neutral
                        if (r < 0.3f) { sylJaw = 50f + Rand() * 20f; sylWide = 8f; sylRound = 0f; sylPress = 0f; }
                        else if (r < 0.5f) { sylJaw = 20f; sylWide = 55f; sylRound = 0f; sylPress = 0f; }
                        else if (r < 0.66f) { sylJaw = 28f; sylWide = 0f; sylRound = 70f; sylPress = 0f; }
                        else if (r < 0.78f) { sylJaw = 0f; sylWide = 10f; sylRound = 12f; sylPress = 1f; }
                        else if (r < 0.88f) { sylJaw = 10f; sylWide = 20f; sylRound = 0f; sylPress = 0.5f; }
                        else { sylJaw = 26f; sylWide = 22f; sylRound = 18f; sylPress = 0f; }
                    }
                    if (phraseLeft <= 0f) pauseLeft = 0.25f + Rand() * 0.7f;
                }
                float u = sylT / Mathf.Max(0.05f, sylDur);
                float env = pauseLeft > 0f ? 0f : (u < 0.35f ? u / 0.35f : 1f - 0.55f * Smooth((u - 0.35f) / 0.65f));
                want[Jaw] = Mathf.Max(want[Jaw] * 0.4f, sylJaw * env);
                want[Wide] = Mathf.Max(want[Wide] * 0.5f, sylWide * env);
                want[Pucker] = sylRound * env + 15f * sylPress * env;
                want[Frown] = Mathf.Max(want[Frown], 12f * sylPress * env);
                // Brows lift on stressed syllables.
                want[BrowUp] = Mathf.Max(want[BrowUp], (sylJaw > 45f ? 30f : 10f) * env);
            }
            else if (talkingNow && !Speaking)
            {
                // Listening: an interested face, brows going up now and then.
                want[BrowUp] = Mathf.Max(want[BrowUp], Mathf.Max(0f, Mathf.Sin(time * 0.9f + 0.6f) - 0.4f) * 45f);
            }

            // Blinks.
            float blink = 0f;
            if (down) blink = 100f;
            else
            {
                if (blinkT < 0f && time >= nextBlink) { blinkT = 0f; doubleBlink = Rand() < 0.12f; }
                if (blinkT >= 0f)
                {
                    blinkT += dt;
                    float b = blinkT / 0.17f;
                    blink = b < 0.4f ? b / 0.4f : Mathf.Clamp01(1f - (b - 0.4f) / 0.6f);
                    blink *= 100f;
                    if (blinkT > 0.17f)
                    {
                        if (doubleBlink) { doubleBlink = false; blinkT = 0f; }
                        else blinkT = -1f;
                        nextBlink = time + 1.8f + Rand() * (anim.Fleeing ? 1.5f : 4.2f);
                    }
                }
            }
            float screw = 60f * anim.Wince + 20f * anim.Effort * anim.Moving;
            want[BlinkL] = Mathf.Max(Mathf.Max(blink, rest[BlinkL]), screw * 0.9f); want[BlinkR] = Mathf.Max(Mathf.Max(blink, rest[BlinkR]), screw);
            // Looking down lowers the upper lids with the gaze.
            float lidFollow = Mathf.Clamp01(-gaze.y / 25f) * 24f;
            want[BlinkL] = Mathf.Max(want[BlinkL], lidFollow); want[BlinkR] = Mathf.Max(want[BlinkR], lidFollow);

            float k = 1f - Mathf.Exp(-dt * 14f);
            for (int i = 0; i < weight.Length; i++)
                weight[i] = i <= BlinkR ? want[i] : weight[i] + (want[i] - weight[i]) * k;
            // The resting lid lift gives way while the lids close (blinks reach fully shut).
            float wideNow = weight[Wide] * (1f - Mathf.Clamp01(Mathf.Max(weight[BlinkL], weight[BlinkR]) / 100f) * 0.95f);
            for (int f = 0; f < targets.Length; f++)
            {
                if (targets[f] == null) continue;
                for (int i = 0; i < Names.Length; i++)
                    if (index[f][i] >= 0) targets[f].SetBlendShapeWeight(index[f][i], i == Wide ? wideNow : weight[i]);
            }

            // Eyes: fixations with quick saccades between them, leading head turns. With an
            // attention target the eyes jump to it first (the head follows more slowly), with
            // small fixational saccades around it; a big jump often comes with a blink.
            if (eyeL != null)
            {
                if (Target.HasValue && !down)
                {
                    var head = eyeL.parent;
                    var mid = (eyeL.position + eyeR.position) * 0.5f;
                    var dir = head.InverseTransformDirection(Target.Value - mid);
                    float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    float pitch = Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg;
                    var goal2 = new Vector2(Mathf.Clamp(yaw, -32f, 32f), Mathf.Clamp(pitch, -25f, 20f));
                    bool newTarget = !lastTarget.HasValue || (lastTarget.Value - Target.Value).sqrMagnitude > 0.25f;
                    if (newTarget || time >= nextSaccade)
                    {
                        var jitter = new Vector2((Rand() - 0.5f) * 2.4f, (Rand() - 0.5f) * 1.6f);
                        var next = goal2 + jitter;
                        if ((next - gazeTarget).magnitude > 18f && blinkT < 0f && Rand() < 0.65f) { blinkT = 0f; doubleBlink = false; }
                        gazeTarget = next;
                        nextSaccade = time + 0.25f + Rand() * 0.9f;
                    }
                    else gazeTarget = Vector2.Lerp(gazeTarget, goal2, 1f - Mathf.Exp(-dt * 3f));
                    lastTarget = Target;
                }
                else lastTarget = null;
                if (!Target.HasValue && time >= nextSaccade)
                {
                    float range = anim.Fleeing ? 18f : 10f;
                    gazeTarget = new Vector2((Rand() - 0.5f) * 2f * range, (Rand() - 0.5f) * range * 0.6f);
                    if (Rand() < 0.4f) gazeTarget = Vector2.zero;
                    nextSaccade = time + 0.35f + Rand() * (anim.Fleeing ? 0.6f : 2.2f);
                }
                // Quick head turns: the eyes jump ahead in the direction of the turn, often with a blink.
                float hv = anim.LookYawVelocity;
                float lead = Mathf.Clamp(hv * 0.12f, -18f, 18f);
                if (Mathf.Abs(hv) > 140f)
                {
                    if (!turnBlinked && blinkT < 0f && Rand() < 0.55f) { blinkT = 0f; doubleBlink = false; }
                    turnBlinked = true;
                }
                else if (Mathf.Abs(hv) < 40f) turnBlinked = false;
                var goal = gazeTarget + new Vector2(Mathf.Clamp(turnLook + lead, -24f, 24f), 0f);
                gaze = Vector2.Lerp(gaze, goal, 1f - Mathf.Exp(-dt * 30f));
                var q = Quaternion.Euler(-gaze.y, gaze.x, 0f);
                eyeL.localRotation = q;
                eyeR.localRotation = q;
            }
        }
    }
}
