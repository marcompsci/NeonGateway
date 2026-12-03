using System;
using System.Threading;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 11 (phase 18): generates Solara State's tiles around a point on a background thread, nearest chunk first,
    /// so a fast-travel arrival never makes the sim generate a chunk on the main thread (each one is ~10-40 ms on an
    /// iPhone; the first steps after a cross-state teleport used to generate 5-18 of them in one frame). Thread-safe
    /// because <see cref="SolaraTiles.Get"/> is (one lock per chunk); the streamer's worker may make the same chunk.
    /// </summary>
    public static class StatePrefetch
    {
        static readonly object gate = new object();
        static Thread thread;
        static int wantCx = -1, wantCy = -1, wantRings, serial, doneSerial;
        public static int Requests { get; private set; }

        /// <summary>The chunk under a sim point.</summary>
        public static void ChunkOf(Vec2 sim, out int cx, out int cy)
        {
            var g = SolaraFrame.ToGeo(sim);
            cx = (int)Math.Floor((g.X - SolaraFrame.WestKm) * 100.0 / StateChunk.N);
            cy = (int)Math.Floor((SolaraFrame.NorthKm - g.Y) * 100.0 / StateChunk.N);
        }

        /// <summary>Every chunk within `rings` of the point is generated already.</summary>
        public static bool Ready(Vec2 sim, int rings)
        {
            ChunkOf(sim, out int fx, out int fy);
            for (int dy = -rings; dy <= rings; dy++)
                for (int dx = -rings; dx <= rings; dx++)
                    if (SolaraTiles.ValidChunk(fx + dx, fy + dy) && SolaraTiles.Instance.Peek(fx + dx, fy + dy) == null) return false;
            return true;
        }

        /// <summary>Asks the worker for the chunks within `rings` of a point (replaces any earlier request).</summary>
        public static void Request(Vec2 sim, int rings)
        {
            ChunkOf(sim, out int cx, out int cy);
            lock (gate)
            {
                wantCx = cx; wantCy = cy; wantRings = rings;
                serial++;
                Requests++;
                Monitor.PulseAll(gate);
            }
            if (thread != null && thread.IsAlive) return;
            try
            {
                thread = new Thread(Loop) { IsBackground = true, Name = "NG State prefetch", Priority = System.Threading.ThreadPriority.BelowNormal };
                thread.Start();
            }
            catch (Exception)
            {
                thread = null;   // no threads: the streamer and the sim make them as before
            }
        }

        static void Loop()
        {
            while (true)
            {
                int cx, cy, rings, mine;
                lock (gate)
                {
                    while (doneSerial == serial) Monitor.Wait(gate);
                    cx = wantCx; cy = wantCy; rings = wantRings; mine = serial;
                }
                try
                {
                    for (int r = 0; r <= rings; r++)
                    {
                        for (int dy = -r; dy <= r; dy++)
                            for (int dx = -r; dx <= r; dx++)
                            {
                                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r || !SolaraTiles.ValidChunk(cx + dx, cy + dy)) continue;
                                SolaraTiles.Instance.Get(cx + dx, cy + dy);
                            }
                        lock (gate) if (serial != mine) break;   // a newer request: start over from its middle
                    }
                }
                catch (Exception e) { CrashGuard.Capture("[NG State] prefetch: " + e.Message, e.StackTrace, LogType.Exception); }
                lock (gate) if (serial == mine) doneSerial = mine;
            }
        }
    }

    /// <summary>
    /// Round 11 state life in the game: state-town parking (phase 17, NeonCore <see cref="StateParking"/>), car views
    /// rebuilt when a respawn changed a traffic car's model, and arrivals (phase 18): fast travel across the state fades
    /// to an "Arriving in …" card while the destination's tiles are made off the main thread and its detail chunks
    /// stream in, so no frame waits on generation.
    /// </summary>
    public sealed partial class Bootstrap
    {
        // MARK: Phase 17 - car views follow a model change

        int[] viewModel11 = new int[256];

        /// <summary>The view at index i was built for another model (a respawn or a re-park changed it).</summary>
        bool Model11Changed(int i, CityVehicle v) => i < viewModel11.Length && viewModel11[i] != 0 && viewModel11[i] != (int)v.Model + 1;

        void Model11Built(int i, CityVehicle v)
        {
            if (i >= viewModel11.Length) Array.Resize(ref viewModel11, Math.Max(i + 1, viewModel11.Length * 2));
            viewModel11[i] = (int)v.Model + 1;
        }

        void StateLife11Tick()
        {
            if (City == null) return;
            if (City.StateParked == null && City.District.HasOuter) City.EnableStateParking();
            if (State == Mode.Playing && !Frozen) City.StepStateParking();
            TickArrival11(Time.unscaledDeltaTime);
        }

        // MARK: Phase 18 - arrivals

        /// <summary>Rings of chunks generated before the teleport (the sim reads up to two rings out on arrival).</summary>
        public const int ArrivalRings = 2;
        /// <summary>Longest an arrival waits for tiles / for the detail chunks before going ahead anyway (seconds).</summary>
        public const float ArrivalTileCap = 8f, ArrivalStreamCap = 5f;

        enum Arrive { None, FadeOut, Tiles, Stream, FadeIn }
        Arrive arrive11;
        float arriveT, arriveAlpha;
        Vec2 arriveTo;
        double arriveHeading;
        Action arriveDone;
        Image arriveFade;
        Text arriveCard;
        /// <summary>Arrivals made / the slowest one's wait for tiles (seconds; the smoke and the perf notes).</summary>
        public int Arrivals11 { get; private set; }
        public float ArrivalWorstWait { get; private set; }

        /// <summary>An arrival is under way (the sim is frozen behind the card).</summary>
        public bool Arriving => arrive11 != Arrive.None;
        /// <summary>For <see cref="Frozen"/>: the sim holds still while the screen is faded for an arrival.</summary>
        public bool Arrival11Frozen => arrive11 == Arrive.Tiles || arrive11 == Arrive.Stream || arrive11 == Arrive.FadeOut && arriveAlpha > 0.5f;

        /// <summary>
        /// Fast travel to a sim point: on foot or with the current vehicle. When the destination's tiles are all made and
        /// its chunks are loaded it is an instant teleport; otherwise the screen fades to "Arriving in {place}" while a
        /// worker makes the tiles, the player moves, and the detail chunks stream in; then it fades back. `arrived` runs
        /// right after the teleport.
        /// </summary>
        public void ArriveAt(Vec2 to, double heading, string place, Action arrived = null)
        {
            bool inState = City.District.HasOuter && !City.District.Bounds.Contains(to);
            if (!inState || !StateWorld.Enabled || State9 == null)
            {
                City.Teleport(to, heading);
                Camera.Snap();
                arrived?.Invoke();
                Arrivals11++;
                return;
            }
            StatePrefetch.Request(to, ArrivalRings + 1);
            arriveTo = to; arriveHeading = heading; arriveDone = arrived;
            arriveT = 0f;
            EnsureArrivalUi();
            arriveCard.text = Loc.F("Arriving in {0}", string.IsNullOrEmpty(place) ? City.District.NeighborhoodName(to) : place);
            arriveFade.gameObject.SetActive(true);
            arriveFade.transform.SetAsLastSibling();
            arrive11 = Arrive.FadeOut;
            Controls.SetVisible(false);
        }

        void EnsureArrivalUi()
        {
            if (arriveFade != null) return;
            var fade = Ui.Rect("ArrivalFade", menus);
            Ui.Stretch(fade);
            arriveFade = fade.gameObject.AddComponent<Image>();
            arriveFade.color = new Color(0.01f, 0.0f, 0.03f, 0f);
            arriveFade.raycastTarget = true;   // no taps through to the game underneath
            arriveCard = Ui.Label(fade, "", 30, new Color(1f, 1f, 1f, 0f), TextAnchor.MiddleCenter);
            Ui.Stretch((RectTransform)arriveCard.transform, 40, 40, 0, 0);
            fade.gameObject.SetActive(false);
        }

        void TickArrival11(float dt)
        {
            if (arrive11 == Arrive.None) return;
            dt = Mathf.Clamp(dt, 1f / 120f, 0.1f);   // a long frame (or the editor's synchronous smoke loop) doesn't skip the fades
            arriveT += dt;
            bool reduced = ReducedMotion;
            switch (arrive11)
            {
                case Arrive.FadeOut:
                    arriveAlpha = reduced ? 1f : Mathf.Clamp01(arriveT / 0.3f);
                    if (arriveAlpha >= 1f) { arrive11 = Arrive.Tiles; arriveT = 0f; }
                    break;
                case Arrive.Tiles:
                    if (StatePrefetch.Ready(arriveTo, ArrivalRings) || arriveT > ArrivalTileCap)
                    {
                        ArrivalWorstWait = Mathf.Max(ArrivalWorstWait, arriveT);
                        City.Teleport(arriveTo, arriveHeading);
                        Camera.Snap();
                        try { arriveDone?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
                        arriveDone = null;
                        arrive11 = Arrive.Stream; arriveT = 0f;
                    }
                    break;
                case Arrive.Stream:
                {
                    var w = State9;
                    bool loaded = w == null || w.Pending == 0 && w.ClimbQueue == 0 && w.FocusChunkX >= 0;
                    if (loaded && arriveT > 0.5f || arriveT > ArrivalStreamCap)
                    {
                        arrive11 = Arrive.FadeIn; arriveT = 0f;
                        Arrivals11++;
                        Controls.SetVisible(true);
                    }
                    break;
                }
                case Arrive.FadeIn:
                    arriveAlpha = reduced ? 0f : 1f - Mathf.Clamp01(arriveT / 0.4f);
                    if (arriveAlpha <= 0f) { arrive11 = Arrive.None; arriveFade.gameObject.SetActive(false); }
                    break;
            }
            arriveFade.color = new Color(0.01f, 0.0f, 0.03f, arriveAlpha);
            var c = arriveCard.color; c.a = arriveAlpha; arriveCard.color = c;
        }
    }
}
