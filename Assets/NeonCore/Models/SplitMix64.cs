namespace NeonCore
{
    /// <summary>Small seeded random generator so behaviour is repeatable in tests. A value type:
    /// pass it by `ref` where Swift passed `inout`.</summary>
    public struct SplitMix64
    {
        private ulong state;

        public SplitMix64(ulong seed) { state = seed; }

        public ulong Next()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
