using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Facial animation through the head's blend shapes (and the beard's, which carries the same
    /// shapes): blinks at natural random intervals (now and then a double blink), quick eye
    /// saccades between fixation points with the eyeballs turning, a talking mouth (jaw, rounded
    /// and stretched lips in syllable rhythm) and expressions from what the body is doing:
    /// fear when fleeing, a scowl when punching, effort when running, a resting half-smile now
    /// and then, eyes shut when down.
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
        /// <summary>World point the eyes should fixate (null = wander). Set by HumanView.SetAttention.</summary>
        public Vector3? Target;
        Vector3? lastTarget;
        readonly float[] rest = new float[Names.Length];        // per-person resting asymmetry

        /// <summary>Small per-person asymmetries: one lid a touch lower, a resting brow and mouth set.</summary>
        public void SetCharacter(int marks)
        {
            uint h = (uint)marks * 2654435761u + 12345u;
            float R() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return (h & 0xFFFF) / 65535f; }
            rest[BlinkL] = R() * 9f; rest[BlinkR] = R() * 9f;
            rest[Smile] = R() * 8f; rest[BrowUp] = R() * 10f; rest[Squint] = R() * 8f; rest[Frown] = R() * 6f;
            rest[Wide] = 28f + R() * 18f;      // the base mesh's lids sit a little low: open them a touch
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

            // Mood.
            if (anim.Fleeing)
            {
                want[BrowUp] = 85f; want[Wide] = 35f; want[Jaw] = 28f; want[Frown] = 25f;
            }
            else if (anim.Punching)
            {
                want[BrowDown] = 95f; want[Squint] = 55f; want[Frown] = 35f; want[Wide] = 20f;
            }
            else if (m == HumanMotion.Sit)
            {
                want[BrowDown] = 12f; want[Squint] = 10f;
            }
            else
            {
                float rest = Mathf.Max(0f, Mathf.Sin(time * 0.13f + (rng % 7u)) - 0.2f) * 45f;
                want[Smile] = rest * (1f - anim.RunAmount);
                want[Jaw] = anim.RunAmount * anim.Moving * (12f + 8f * Mathf.Sin(time * 9f));   // breathing hard
                want[BrowUp] = Mathf.Max(0f, Mathf.Sin(time * 0.31f + 1.7f) - 0.7f) * 60f;
            }

            // Talking: syllables at ~4-5 per second, alternating open, rounded and wide shapes.
            if (Talking && !down)
            {
                float s1 = Mathf.Abs(Mathf.Sin(time * 13.7f)) * (0.55f + 0.45f * Mathf.Sin(time * 3.1f));
                float s2 = Mathf.Max(0f, Mathf.Sin(time * 5.3f + 1f));
                float s3 = Mathf.Max(0f, Mathf.Sin(time * 7.9f + 2f));
                want[Jaw] = Mathf.Max(want[Jaw], 15f + 45f * s1);
                want[Pucker] = 45f * s2 * (1f - s1 * 0.5f);
                want[Wide] = Mathf.Max(want[Wide], 40f * s3);
                want[BrowUp] = Mathf.Max(want[BrowUp], 25f * Mathf.Max(0f, Mathf.Sin(time * 1.3f)));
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
            want[BlinkL] = Mathf.Max(blink, rest[BlinkL]); want[BlinkR] = Mathf.Max(blink, rest[BlinkR]);
            // Looking down lowers the upper lids with the gaze.
            float lidFollow = Mathf.Clamp01(-gaze.y / 25f) * 35f;
            want[BlinkL] = Mathf.Max(want[BlinkL], lidFollow); want[BlinkR] = Mathf.Max(want[BlinkR], lidFollow);

            float k = 1f - Mathf.Exp(-dt * 14f);
            for (int i = 0; i < weight.Length; i++)
                weight[i] = i <= BlinkR ? want[i] : weight[i] + (want[i] - weight[i]) * k;
            for (int f = 0; f < targets.Length; f++)
            {
                if (targets[f] == null) continue;
                for (int i = 0; i < Names.Length; i++)
                    if (index[f][i] >= 0) targets[f].SetBlendShapeWeight(index[f][i], weight[i]);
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
                var goal = gazeTarget + new Vector2(Mathf.Clamp(turnLook, -20f, 20f), 0f);
                gaze = Vector2.Lerp(gaze, goal, 1f - Mathf.Exp(-dt * 30f));
                var q = Quaternion.Euler(-gaze.y, gaze.x, 0f);
                eyeL.localRotation = q;
                eyeR.localRotation = q;
            }
        }
    }
}
