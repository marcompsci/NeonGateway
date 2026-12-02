using System;

namespace NeonCore
{
    /// <summary>
    /// Round 9: the engine voices StreetSynth plays for <see cref="EngineVoice"/> 3 and up. Combustion voices reshape the
    /// synth's own pulse engine (firing-rate range, pulse sharpness, sub-octave weight, brightness); the electric motor and
    /// the aircraft replace the waveform (<see cref="Special"/>). Audio thread, no allocation.
    /// </summary>
    public static class EngineVoices
    {
        const float TwoPi = (float)(Math.PI * 2);

        public static void Shape(int kind, ref float idle, ref float range, ref float pulse, ref float sub, ref float bright)
        {
            switch ((EngineVoice)kind)
            {
                case EngineVoice.V12Scream: idle = 46f; range = 330f; pulse = 0.3f; sub = 0.35f; bright = 0.3f; break;
                case EngineVoice.FlatSix: idle = 38f; range = 240f; pulse = 0.65f; sub = 0.45f; bright = 0.22f; break;
                case EngineVoice.GrandV12: idle = 34f; range = 210f; pulse = 0.25f; sub = 0.7f; bright = 0.08f; break;
                case EngineVoice.HighRev: idle = 44f; range = 300f; pulse = 0.55f; sub = 0.3f; bright = 0.25f; break;
                case EngineVoice.BigV8: idle = 22f; range = 120f; pulse = 0.85f; sub = 1.0f; bright = 0f; break;
                case EngineVoice.SuperbikeFour: idle = 50f; range = 360f; pulse = 0.5f; sub = 0.3f; bright = 0.3f; break;
                case EngineVoice.VTwin: idle = 16f; range = 75f; pulse = 1.0f; sub = 0.9f; bright = 0f; break;
                case EngineVoice.Single: idle = 30f; range = 150f; pulse = 1.1f; sub = 0.5f; bright = 0.12f; break;
                case EngineVoice.Electric: idle = 60f; range = 900f; break;
                case EngineVoice.Prop: idle = 40f; range = 70f; break;
                case EngineVoice.Jet: idle = 400f; range = 1800f; break;
                case EngineVoice.Rotor: idle = 300f; range = 500f; break;
            }
        }

        /// <summary>One sample of the electric whine or an aircraft (before the synth's low-pass and gain).</summary>
        public static float Special(int kind, ref float p1, ref float p2, float freq, float rpm, float throttle, float noise, float dt)
        {
            switch ((EngineVoice)kind)
            {
                case EngineVoice.Electric:
                {
                    // Inverter whine: a clean tone and a fifth above it, a faint gear hum under.
                    p1 += freq * dt; if (p1 > 1) p1 -= 1;
                    p2 += freq * 0.25f * dt; if (p2 > 1) p2 -= 1;
                    return (float)Math.Sin(p1 * TwoPi) * (0.25f + 0.2f * throttle) + (float)Math.Sin(p1 * TwoPi * 1.5f) * 0.12f
                         + (float)Math.Sin(p2 * TwoPi) * 0.15f + noise * 0.02f;
                }
                case EngineVoice.Prop:
                {
                    // Engine drone with the blade beat on top.
                    p1 += freq * 2.2f * dt; if (p1 > 1) p1 -= 1;
                    p2 += freq * 0.5f * dt; if (p2 > 1) p2 -= 1;
                    float beat = 0.6f + 0.4f * (float)Math.Sin(p2 * TwoPi);
                    return ((p1 * 2 - 1) * 0.45f + noise * 0.25f) * beat;
                }
                case EngineVoice.Jet:
                {
                    // Roar (noise) under a rising turbine whistle.
                    p1 += freq * dt; if (p1 > 1) p1 -= 1;
                    return noise * (0.5f + 0.5f * throttle) + (float)Math.Sin(p1 * TwoPi) * (0.12f + 0.1f * rpm);
                }
                default:
                {
                    // Rotor: turbine whine plus a blade slap (pulsed noise, 4-7 times a second).
                    p1 += freq * dt; if (p1 > 1) p1 -= 1;
                    p2 += (4f + 3f * rpm) * dt; if (p2 > 1) p2 -= 1;
                    float slap = p2 < 0.12f ? 1f - p2 / 0.12f : 0f;
                    return (float)Math.Sin(p1 * TwoPi) * 0.1f + noise * (0.15f + 0.8f * slap * (0.5f + 0.5f * throttle));
                }
            }
        }
    }
}
