using System;
using System.Collections.Generic;
using System.Threading;
using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: Solara State around Port Aurora, streamed. The 640 m chunks around the camera's ground point are
    /// generated and turned into mesh data on a worker thread (<see cref="SolaraTiles"/>, <see cref="StateChunkBuilder"/>),
    /// then copied into pooled meshes on the main thread a few per frame under a time budget; chunks that fall
    /// behind are put back in the pool. Always drawn: a low-poly whole-state terrain (<see cref="StateFar"/>) with the
    /// loaded chunks cut out of it, and the sea. Nothing per frame allocates once the pools are warm.
    /// </summary>
    public sealed class StateWorld
    {
        /// <summary>Set false to run the game on Port Aurora alone (no state, the old backdrop).</summary>
        public static bool Enabled = true;
        /// <summary>The live world (null before boot or when disabled).</summary>
        public static StateWorld Current { get; private set; }

        public readonly Transform Root;
        readonly Material[] slotMats = new Material[StateMeshData.Slots];
        readonly Dictionary<int, Material[]> matsByMask = new Dictionary<int, Material[]>();
        readonly Dictionary<int, View> loaded = new Dictionary<int, View>();
        readonly Stack<View> pool = new Stack<View>();
        readonly HashSet<int> pending = new HashSet<int>();
        readonly List<int> scratchKeys = new List<int>();
        public readonly StateFar Far;
        Transform seaRoot;

        /// <summary>Chunks drawn in detail within this many chunk rings of the focus (2 = a 5 × 5 square, about 1.6 km).</summary>
        public int Rings = 2;
        /// <summary>Main-thread milliseconds per frame for copying finished chunks into meshes.</summary>
        public float BudgetMs = 2.5f;

        // Stats for the perf notes and the smoke test.
        public int Loaded => loaded.Count;
        public int Pending { get { lock (gate) return pending.Count; } }
        public int Built { get; private set; }
        public int Unloaded { get; private set; }
        public float WorstApplyMs { get; private set; }
        public int Triangles { get; private set; }
        public int FocusChunkX { get; private set; } = -1;
        public int FocusChunkY { get; private set; } = -1;

        sealed class View
        {
            public GameObject Go;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public int Key;
            public int Tris;
            // Round 11 (phase 16): this chunk's climb blocks (copied from its mesh data) and how many are registered.
            public readonly List<Vector3> Climb = new List<Vector3>(256);
            public readonly List<ClimbKind> Kinds = new List<ClimbKind>(128);
            public int ClimbAdded;
            public bool ClimbQueued, ClimbIn;
        }

        // The worker: requests in, mesh data out.
        readonly object gate = new object();
        readonly List<(int key, int detail)> requests = new List<(int, int)>();
        readonly Queue<StateMeshData> done = new Queue<StateMeshData>();
        readonly Stack<StateMeshData> dataPool = new Stack<StateMeshData>();
        Thread worker;
        volatile bool stopping;
        int focusX, focusY;
        public static int WorkerFailures;

        public StateWorld(Transform parent)
        {
            Root = new GameObject("Solara State").transform;
            Root.SetParent(parent, false);
            slotMats[StateMeshData.Terrain] = CityAtlas.Terrain;
            slotMats[StateMeshData.Ground] = CityAtlas.Ground;
            slotMats[StateMeshData.Facade] = CityAtlas.Facade;
            slotMats[StateMeshData.Plain] = Mats.PlainCity();
            slotMats[StateMeshData.Water] = CityAtlas.Water;
            // Round 11: the neon takes its vertex colour (the garages' signs were white in round 10).
            slotMats[StateMeshData.Glow] = Mats.VertexGlow();
            Far = new StateFar(Root);
            Sea();
            Current = this;
        }

        // MARK: The sea

        /// <summary>The ocean and the bay outside Port Aurora's own water (its aprons): 2 km quads at the city's water level.</summary>
        void Sea()
        {
            seaRoot = new GameObject("Sea").transform;
            seaRoot.SetParent(Root, false);
            var b = new MeshBuilder();
            var mat = CityAtlas.Water;
            float W = 1200f, Hh = 640f;
            float px0 = -1500f, px1 = W + 3000f, pz0 = -4000f, pz1 = Hh + 2500f;   // Port Aurora's water mesh (CityCoast.Water)
            float x0 = (float)(-SolaraFrame.EastKm * 1000) - 12000f, x1 = (float)(-SolaraFrame.WestKm * 1000) + 30000f;
            float z0 = (float)(-SolaraFrame.NorthKm * 1000) - 12000f, z1 = (float)(-SolaraFrame.SouthKm * 1000) + 30000f;
            const float step = 2000f, y = -0.8f;
            var black = new Color32(0, 0, 0, 255);
            for (float x = x0; x < x1; x += step)
                for (float z = z0; z < z1; z += step)
                {
                    float ax = x, az = z, bx = Mathf.Min(x + step, x1), bz = Mathf.Min(z + step, z1);
                    // Clip the cell against Port Aurora's water rectangle (split into up to four pieces).
                    if (bx <= px0 || ax >= px1 || bz <= pz0 || az >= pz1) { SeaQuad(b, mat, ax, az, bx, bz, y, black); continue; }
                    if (ax < px0) SeaQuad(b, mat, ax, az, px0, bz, y, black);
                    if (bx > px1) SeaQuad(b, mat, px1, az, bx, bz, y, black);
                    float cx0 = Mathf.Max(ax, px0), cx1 = Mathf.Min(bx, px1);
                    if (az < pz0) SeaQuad(b, mat, cx0, az, cx1, pz0, y, black);
                    if (bz > pz1) SeaQuad(b, mat, cx0, pz1, cx1, bz, y, black);
                }
            // Round 11: an outer frame of 10 km quads out to ~75 km, so the ocean reaches the horizon from high up
            // (the far terrain's out-of-state ring covers it on the land side).
            float ox0 = x0 - 64000f, ox1 = x1 + 46000f, oz0 = z0 - 64000f, oz1 = z1 + 46000f;
            const float big = 10000f;
            for (float x = ox0; x < ox1; x += big)
                for (float z = oz0; z < oz1; z += big)
                {
                    float ax = x, az = z, bx = Mathf.Min(x + big, ox1), bz = Mathf.Min(z + big, oz1);
                    if (bx <= x0 || ax >= x1 || bz <= z0 || az >= z1) { SeaQuad(b, mat, ax, az, bx, bz, y - 0.2f, black); continue; }
                    if (ax < x0) SeaQuad(b, mat, ax, az, x0, bz, y - 0.2f, black);
                    if (bx > x1) SeaQuad(b, mat, x1, az, bx, bz, y - 0.2f, black);
                    float cx0 = Mathf.Max(ax, x0), cx1 = Mathf.Min(bx, x1);
                    if (az < z0) SeaQuad(b, mat, cx0, az, cx1, z0, y - 0.2f, black);
                    if (bz > z1) SeaQuad(b, mat, cx0, z1, cx1, bz, y - 0.2f, black);
                }
            var go = b.Bake("Sea", seaRoot, shadows: false, keepReadable: false);
            go.GetComponent<MeshRenderer>().receiveShadows = true;
        }

        static void SeaQuad(MeshBuilder b, Material mat, float x0, float z0, float x1, float z1, float y, Color32 c)
        {
            if (x1 - x0 < 0.01f || z1 - z0 < 0.01f) return;
            b.Quad4(mat, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0), c, c, c, c);
        }

        // MARK: Streaming

        /// <summary>The chunk under a Unity point (may be outside the state).</summary>
        public static void ChunkOf(Vector3 world, out int cx, out int cy)
        {
            double xKm = -world.x / 1000.0, yKm = -world.z / 1000.0;
            cx = (int)Math.Floor((xKm - SolaraFrame.WestKm) * 100.0 / StateChunk.N);
            cy = (int)Math.Floor((SolaraFrame.NorthKm - yKm) * 100.0 / StateChunk.N);
        }

        /// <summary>Per frame: keep the chunks around `focus` (the camera's ground point) loaded; apply finished ones.</summary>
        public void Tick(Vector3 focus)
        {
            ChunkOf(focus, out int fx, out int fy);
            if (fx != FocusChunkX || fy != FocusChunkY)
            {
                FocusChunkX = fx; FocusChunkY = fy;
                Refocus(fx, fy);
            }
            ApplyFinished(BudgetMs);
            RegisterClimb(ClimbBudgetMs);
            Far.Tick();
        }

        void Refocus(int fx, int fy)
        {
            // Unload what fell outside the rings (plus one of hysteresis).
            scratchKeys.Clear();
            foreach (var kv in loaded)
            {
                int cx = kv.Key % SolaraFrame.ChunkCols, cy = kv.Key / SolaraFrame.ChunkCols;
                if (Math.Abs(cx - fx) > Rings + 1 || Math.Abs(cy - fy) > Rings + 1) scratchKeys.Add(kv.Key);
            }
            foreach (int k in scratchKeys) Unload(k);
            lock (gate)
            {
                focusX = fx; focusY = fy;
                foreach (var r in requests) pending.Remove(r.key);
                requests.Clear();
                for (int r = 0; r <= Rings; r++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                            int cx = fx + dx, cy = fy + dy;
                            if (!SolaraTiles.ValidChunk(cx, cy) || OnlyPortAurora(cx, cy)) continue;
                            int key = cy * SolaraFrame.ChunkCols + cx;
                            if (loaded.ContainsKey(key) || pending.Contains(key)) continue;
                            requests.Add((key, r <= 1 ? 2 : 1));
                            pending.Add(key);
                        }
                Monitor.PulseAll(gate);
            }
            EnsureWorker();
        }

        /// <summary>A chunk wholly inside Port Aurora's grid has nothing to draw.</summary>
        static bool OnlyPortAurora(int cx, int cy)
        {
            for (int k = 0; k < 4; k++)
            {
                int gc = cx * StateChunk.N + (k % 2) * (StateChunk.N - 1), gr = cy * StateChunk.N + (k / 2) * (StateChunk.N - 1);
                var s = SolaraFrame.SimOfGeo(gc, gr);
                if (!SolaraFrame.InPortAurora(s.Col, s.Row)) return false;
            }
            return true;
        }

        void EnsureWorker()
        {
            if (worker != null && worker.IsAlive) return;
            try
            {
                worker = new Thread(Work) { IsBackground = true, Name = "NG State", Priority = System.Threading.ThreadPriority.BelowNormal };
                worker.Start();
            }
            catch (Exception) { worker = null; }
        }

        void Work()
        {
            var builder = new StateChunkBuilder();
            while (!stopping)
            {
                int key, detail;
                StateMeshData data;
                lock (gate)
                {
                    while (requests.Count == 0 && !stopping) Monitor.Wait(gate);
                    if (stopping) return;
                    key = requests[0].key; detail = requests[0].detail;
                    requests.RemoveAt(0);
                    data = dataPool.Count > 0 ? dataPool.Pop() : new StateMeshData();
                }
                try
                {
                    var chunk = SolaraTiles.Instance.Get(key % SolaraFrame.ChunkCols, key / SolaraFrame.ChunkCols);
                    builder.Detail = detail;
                    builder.Build(chunk, data);
                }
                catch (Exception e)
                {
                    Interlocked.Increment(ref WorkerFailures);
                    CrashGuard.Capture("[NG State] chunk " + key + ": " + e.Message, e.StackTrace, LogType.Exception);
                    data.Clear();
                    data.Key = key;
                }
                lock (gate) done.Enqueue(data);
            }
        }

        void ApplyFinished(float budgetMs)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            long limit = (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            int applied = 0;
            while (true)
            {
                StateMeshData data;
                lock (gate)
                {
                    if (done.Count == 0) return;
                    if (applied > 0 && System.Diagnostics.Stopwatch.GetTimestamp() - start > limit) return;
                    data = done.Dequeue();
                    pending.Remove(data.Key);
                }
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Apply(data);
                float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency;
                if (ms > WorstApplyMs) WorstApplyMs = ms;
                applied++;
                lock (gate) dataPool.Push(data);
            }
        }

        void Apply(StateMeshData data)
        {
            int cx = data.Key % SolaraFrame.ChunkCols, cy = data.Key / SolaraFrame.ChunkCols;
            // Too far by now: drop it.
            if (Math.Abs(cx - FocusChunkX) > Rings + 1 || Math.Abs(cy - FocusChunkY) > Rings + 1 || data.Count == 0) return;
            if (!loaded.TryGetValue(data.Key, out var v))
            {
                v = pool.Count > 0 ? pool.Pop() : NewView();
                v.Key = data.Key;
                loaded[data.Key] = v;
                v.Go.SetActive(true);
                Far.SetLoaded(cx, cy, true);
            }
            v.Go.transform.localPosition = data.Origin;
            data.Apply(v.Mesh);
            TakeClimb(v, data);
            v.Renderer.sharedMaterials = MaterialsFor(data.Mask);
            Triangles += data.Triangles - v.Tris;
            v.Tris = data.Triangles;
            Built++;
        }

        View NewView()
        {
            var go = new GameObject("StateChunk");
            go.transform.SetParent(Root, false);
            var mesh = new Mesh { name = "state.chunk" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
            return new View { Go = go, Mesh = mesh, Renderer = r };
        }

        Material[] MaterialsFor(int mask)
        {
            if (matsByMask.TryGetValue(mask, out var arr)) return arr;
            var list = new List<Material>();
            for (int i = 0; i < StateMeshData.Slots; i++) if ((mask & (1 << i)) != 0) list.Add(slotMats[i]);
            arr = list.ToArray();
            matsByMask[mask] = arr;
            return arr;
        }

        void Unload(int key)
        {
            if (!loaded.TryGetValue(key, out var v)) return;
            loaded.Remove(key);
            Far.SetLoaded(key % SolaraFrame.ChunkCols, key / SolaraFrame.ChunkCols, false);
            Far.Tick();   // close the hole before the chunk goes
            DropClimb(v);
            v.Go.SetActive(false);
            v.Mesh.Clear();
            Triangles -= v.Tris;
            v.Tris = 0;
            pool.Push(v);
            Unloaded++;
        }

        /// <summary>Builds every chunk within `rings` of a point now, on this thread (editor renders and tests).</summary>
        public void BuildNow(Vector3 focus, int rings, int detail = 2)
        {
            ChunkOf(focus, out int fx, out int fy);
            FocusChunkX = fx; FocusChunkY = fy;
            int keep = Rings;
            Rings = Math.Max(Rings, rings);
            var builder = new StateChunkBuilder { Detail = detail };
            var data = new StateMeshData();
            for (int dy = -rings; dy <= rings; dy++)
                for (int dx = -rings; dx <= rings; dx++)
                {
                    int cx = fx + dx, cy = fy + dy;
                    if (!SolaraTiles.ValidChunk(cx, cy) || OnlyPortAurora(cx, cy)) continue;
                    int key = cy * SolaraFrame.ChunkCols + cx;
                    if (loaded.ContainsKey(key)) continue;
                    builder.Detail = Math.Max(Math.Abs(dx), Math.Abs(dy)) <= 1 ? detail : Math.Min(detail, 1);
                    builder.Build(SolaraTiles.Instance.Get(cx, cy), data);
                    Apply(data);
                }
            Far.Tick();
            FlushClimb();
            Rings = keep;
        }

        // MARK: Round 11 (phase 16) - climbable state towns

        /// <summary>Main-thread milliseconds per frame for putting loaded chunks' buildings into the climb map.</summary>
        public float ClimbBudgetMs = 0.8f;
        /// <summary>Climb blocks the loaded chunks have in the climb map now, and the worst frame spent adding them.</summary>
        public int ClimbBlocks { get; private set; }
        public float WorstClimbMs { get; private set; }
        /// <summary>Chunks whose blocks are still waiting to go in.</summary>
        public int ClimbQueue => climbQueue.Count;
        readonly List<View> climbQueue = new List<View>(32);
        ClimbMap climbMap;

        /// <summary>The climb-map owner id of a state chunk (0 is the city, -1 the tile fallback, small numbers the shots).</summary>
        public static int ClimbOwner(int key) => 1000000 + key;

        void TakeClimb(View v, StateMeshData data)
        {
            DropClimb(v);
            v.Climb.Clear(); v.Climb.AddRange(data.Climb);
            v.Kinds.Clear(); v.Kinds.AddRange(data.ClimbKinds);
            v.ClimbAdded = 0;
            if (v.Kinds.Count > 0 && !v.ClimbQueued) { v.ClimbQueued = true; climbQueue.Add(v); }
        }

        void DropClimb(View v)
        {
            if (v.ClimbIn && climbMap != null) ClimbBlocks -= climbMap.RemoveOwner(ClimbOwner(v.Key));
            v.ClimbIn = false;
            v.ClimbAdded = 0;
            if (v.ClimbQueued) { v.ClimbQueued = false; climbQueue.Remove(v); }
        }

        /// <summary>Adds queued chunks' blocks a slice at a time (nearest chunk first). A new climb map (a rebuilt city)
        /// gets every loaded chunk again.</summary>
        void RegisterClimb(float budgetMs)
        {
            var map = ClimbMap.Current;
            if (map == null) return;
            if (!ReferenceEquals(map, climbMap))
            {
                climbMap = map;
                ClimbBlocks = 0;
                foreach (var kv in loaded)
                {
                    var v = kv.Value;
                    v.ClimbIn = false; v.ClimbAdded = 0;
                    if (v.Kinds.Count > 0 && !v.ClimbQueued) { v.ClimbQueued = true; climbQueue.Add(v); }
                }
            }
            if (climbQueue.Count == 0) return;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            long limit = (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            while (climbQueue.Count > 0)
            {
                // The chunk nearest the focus first (the one the player stands in).
                int best = 0, bestD = int.MaxValue;
                for (int i = 0; i < climbQueue.Count; i++)
                {
                    int k = climbQueue[i].Key;
                    int d = Math.Max(Math.Abs(k % SolaraFrame.ChunkCols - FocusChunkX), Math.Abs(k / SolaraFrame.ChunkCols - FocusChunkY));
                    if (d < bestD) { bestD = d; best = i; }
                }
                var v = climbQueue[best];
                int owner = ClimbOwner(v.Key);
                while (v.ClimbAdded < v.Kinds.Count)
                {
                    int i = v.ClimbAdded++;
                    var a = v.Climb[i * 2]; var b = v.Climb[i * 2 + 1];
                    double x0 = Math.Min(a.x, b.x), x1 = Math.Max(a.x, b.x), z0 = Math.Min(a.z, b.z), z1 = Math.Max(a.z, b.z);
                    var area = new NeonCore.Rect(x0 * ClimbMap.M, z0 * ClimbMap.M, (x1 - x0) * ClimbMap.M, (z1 - z0) * ClimbMap.M);
                    if (map.Add(area, Math.Min(a.y, b.y), Math.Max(a.y, b.y), v.Kinds[i], owner) >= 0) ClimbBlocks++;
                    v.ClimbIn = true;
                    if ((i & 15) == 15 && System.Diagnostics.Stopwatch.GetTimestamp() - start > limit) break;
                }
                if (v.ClimbAdded >= v.Kinds.Count) { v.ClimbQueued = false; climbQueue.RemoveAt(best); }
                if (System.Diagnostics.Stopwatch.GetTimestamp() - start > limit) break;
            }
            float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000f / System.Diagnostics.Stopwatch.Frequency;
            if (ms > WorstClimbMs) WorstClimbMs = ms;
        }

        /// <summary>Puts every queued chunk's blocks in now (editor renders, the smoke test).</summary>
        public void FlushClimb() => RegisterClimb(10000f);

        /// <summary>Waits (bounded) for the worker to finish what's queued and applies it all (the smoke test).</summary>
        public bool Drain(float seconds)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds)
            {
                ApplyFinished(1000f);
                lock (gate) if (pending.Count == 0 && done.Count == 0) { Far.Tick(); FlushClimb(); return true; }
                Thread.Sleep(5);
            }
            return false;
        }

        public bool IsLoaded(int cx, int cy) => loaded.ContainsKey(cy * SolaraFrame.ChunkCols + cx);

        public void Stop()
        {
            stopping = true;
            lock (gate) Monitor.PulseAll(gate);
            if (Current == this) Current = null;
        }

        // MARK: Heights for the views

        /// <summary>Ground height (m) under a sim point: 0 in Port Aurora, the terrain or a bridge deck outside it.</summary>
        public static float GroundSim(Vec2 sim)
        {
            if (Current == null) return 0f;
            var b = District.PortAurora.Bounds;
            if (sim.X >= b.MinX && sim.X <= b.MaxX && sim.Y >= b.MinY && sim.Y <= b.MaxY) return 0f;
            return (float)SolaraTiles.Instance.GroundHeight(sim);
        }
    }
}
