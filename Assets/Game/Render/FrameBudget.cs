using System.Diagnostics;

namespace NeonGateway
{
    /// <summary>
    /// Round 8: a per-frame budget for building and re-dressing pooled bodies and cars. The first spawn in a frame is
    /// always allowed; more are allowed while the spawns so far took less than `SpawnMs` (measured with a Stopwatch,
    /// no allocation). Anything over waits a frame - it's at the edge of the draw distance, so a frame later is
    /// invisible - instead of five people stepping out of a shop costing one long frame. Spawns close to the camera
    /// are "urgent" and never wait. `Ahead` lets the street build bodies for people just beyond the draw distance on
    /// frames that built nothing else.
    /// </summary>
    public static class FrameBudget
    {
        public static float SpawnMs = 3f;
        static int spawns;
        static long spent;
        static readonly long budgetTicksPerMs = Stopwatch.Frequency / 1000;

        public static int SpawnsThisFrame => spawns;
        public static int Deferred { get; private set; }
        public static int Built { get; private set; }
        public static int BuiltAhead { get; private set; }

        public static void NewFrame() { spawns = 0; spent = 0; }

        /// <summary>May one more body or car be built this frame?</summary>
        public static bool TrySpawn(bool urgent)
        {
            if (urgent || spawns == 0 || spent < (long)(SpawnMs * budgetTicksPerMs)) return true;
            Deferred++;
            Perf.Note(PerfCause.SpawnDeferred);
            return false;
        }

        /// <summary>A quiet frame (nothing built yet) for building ahead of need.</summary>
        public static bool Ahead() => spawns == 0;

        public static long Begin() => Stopwatch.GetTimestamp();

        public static void End(long started, bool ahead = false)
        {
            spawns++;
            spent += Stopwatch.GetTimestamp() - started;
            Built++;
            if (ahead) BuiltAhead++;
        }
    }
}
