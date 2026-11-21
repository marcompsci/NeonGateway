using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Holds the frame rate: the frame time is averaged over a rolling window (90 frames); if it stays more than
    /// 15% over budget for two seconds the quality steps down one level (render scale, shadow distance and how
    /// far away people are drawn), and if it stays under 80% of budget for eight seconds it steps back up.
    /// Allocation-free; levels change at most every three seconds.
    /// </summary>
    public sealed class AdaptiveQuality
    {
        public const int Levels = 4;
        static readonly float[] Render = { 1f, 0.9f, 0.8f, 0.7f };
        static readonly float[] Shadows = { 1f, 0.75f, 0.5f, 0.3f };
        static readonly float[] Crowd = { 1f, 0.85f, 0.7f, 0.55f };

        readonly float[] window = new float[90];
        int index, count;
        float sum, over, under, cooldown;

        public int Level { get; private set; }
        public int StepsDown { get; private set; }
        public int StepsUp { get; private set; }
        public float AverageMs => count == 0 ? 0 : sum / count * 1000f;
        public float Fps => AverageMs > 0 ? 1000f / AverageMs : 0;
        public float RenderScale => Render[Level];
        public float ShadowScale => Shadows[Level];
        public float CrowdScale => Crowd[Level];

        public void Reset()
        {
            Level = 0; index = count = 0; sum = over = under = cooldown = 0;
            for (int i = 0; i < window.Length; i++) window[i] = 0;
        }

        /// <summary>One frame. True when the level changed (the caller re-applies render settings).</summary>
        public bool Tick(float unscaledDt, int targetFps, bool enabled)
        {
            if (unscaledDt <= 0 || unscaledDt > 0.5f) return false;   // a hitch (loading, the app coming back) isn't a trend
            sum -= window[index];
            window[index] = unscaledDt;
            sum += unscaledDt;
            index = (index + 1) % window.Length;
            if (count < window.Length) count++;
            if (!enabled)
            {
                if (Level == 0) return false;
                Level = 0;
                return true;
            }
            cooldown -= unscaledDt;
            if (count < 30) return false;
            float budget = 1f / Mathf.Max(15, targetFps);
            float avg = sum / count;
            over = avg > budget * 1.15f ? over + unscaledDt : 0;
            under = avg < budget * 0.8f ? under + unscaledDt : 0;
            if (cooldown > 0) return false;
            if (over > 2f && Level < Levels - 1) { Level++; StepsDown++; over = 0; cooldown = 3f; return true; }
            if (under > 8f && Level > 0) { Level--; StepsUp++; under = 0; cooldown = 3f; return true; }
            return false;
        }
    }
}
