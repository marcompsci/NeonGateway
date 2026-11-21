using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The identity shapes of the people heads (Tools/people/face.py) and how much of each a
    /// person gets. Ancestry is a continuous blend of three averaged shape sets, only loosely
    /// correlated with skin tone (every tone shows every kind of face); age and build shape the
    /// face; and a few feature axes (nose, jaw, chin, lips, eyes, cheeks, brows, ears) are picked
    /// per person from their face seed, so faces in a crowd differ the way real faces do.
    /// </summary>
    public static class FaceShape
    {
        public static readonly string[] Names =
        {
            "id_african", "id_asian", "id_caucasian", "id_old", "id_teen", "id_slim", "id_athletic", "id_heavy",
            "id_noseWide", "id_noseNarrow", "id_noseLong", "id_noseSmall", "id_jawWide", "id_jawNarrow", "id_chinStrong", "id_chinSoft",
            "id_lipsFull", "id_lipsThin", "id_mouthWide", "id_eyesHooded", "id_eyesAlmond", "id_eyesOpen", "id_cheekHigh", "id_cheekFull",
            "id_browHeavy", "id_browHigh", "id_earsOut", "id_earsSmall",
        };

        static System.Collections.Generic.Dictionary<string, int> index;

        public static int Index(string name)
        {
            if (index == null)
            {
                index = new System.Collections.Generic.Dictionary<string, int>();
                for (int i = 0; i < Names.Length; i++) index[Names[i]] = i;
            }
            return index.TryGetValue(name, out int k) ? k : -1;
        }

        const int Features = 8;     // first feature axis
        // Opposing pairs (never both on one face).
        static readonly int[] Opposite = { 9, 8, 11, 10, 13, 12, 15, 14, 17, 16, -1, 21, -1, 19, 23, 22, 25, 24, 27, 26 };

        /// <summary>Identity weights for a look and a cache key (weights quantised: finer for
        /// close-up people, coarser for the crowd so they share meshes).</summary>
        public static float[] Weights(HumanLook l, bool hi, out string key)
        {
            var w = new float[Names.Length];
            uint h = (uint)l.Marks * 2654435761u + 0x9E3779B9u;
            float R() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return (h & 0xFFFFFF) / 16777216f; }
            // Ancestry blend: a broad, overlapping spread around a tone-dependent centre.
            int tone = Mathf.Clamp(l.SkinTone, 0, 9);
            float af = Mathf.Lerp(0.05f, 0.75f, Mathf.InverseLerp(3f, 9f, tone));
            float asn = tone <= 6 ? Mathf.Lerp(0.2f, 0.35f, 1f - Mathf.Abs(tone - 3.5f) / 3.5f) : 0.08f;
            float ca = Mathf.Max(0.05f, 1f - af - asn);
            af *= 0.4f + 1.2f * R(); asn *= 0.2f + 1.6f * R(); ca *= 0.4f + 1.2f * R();
            float sum = af + asn + ca;
            w[0] = af / sum; w[1] = asn / sum; w[2] = ca / sum;
            // Age and build.
            w[3] = Mathf.Clamp01((l.Age - 32f) / 42f);
            w[4] = Mathf.Clamp01((20f - l.Age) / 4.5f);
            w[5] = l.Build == 0 ? 0.8f + 0.2f * R() : 0f;
            w[6] = l.Build == 2 ? 0.7f + 0.3f * R() : 0f;
            w[7] = l.Build == 3 ? 0.6f + 0.4f * R() : 0f;
            // A handful of features.
            int count = 3 + (int)(R() * 4f);
            for (int i = 0; i < count; i++)
            {
                int f = Features + (int)(R() * (Names.Length - Features));
                if (f >= Names.Length) f = Names.Length - 1;
                int opp = Opposite[f - Features];
                if (opp >= 0 && w[opp] > 0f) continue;
                w[f] = Mathf.Max(w[f], 0.35f + 0.65f * R());
            }
            float q = hi ? 20f : 4f;
            var sb = new System.Text.StringBuilder(Names.Length * 2);
            for (int i = 0; i < w.Length; i++)
            {
                w[i] = Mathf.Round(w[i] * q) / q;
                sb.Append((char)('a' + (int)Mathf.Round(w[i] * 20f)));
            }
            key = sb.ToString();
            return w;
        }
    }
}
