using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// A fixed-size CPU particle system drawn as one mesh (one draw call): camera-facing puffs (smoke) or
    /// velocity-stretched streaks (sparks). Vertex arrays are made once; Tick rewrites them in place and collapses
    /// dead particles to a point, so it never allocates. The renderer switches off when nothing is alive.
    /// </summary>
    public sealed class FxParticles
    {
        struct P
        {
            public Vector3 Pos, Vel;
            public float Age, Life, Size0, Size1;
            public Color32 Colour;
        }

        readonly P[] ps;
        int alive;
        readonly Vector3[] verts;
        readonly Color32[] cols;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly float gravity, drag;
        readonly bool streaks;
        int next;

        public int Alive => alive;
        public int Capacity => ps.Length;

        public FxParticles(Transform parent, string name, int capacity, Material material, float gravity, float drag, bool streaks)
        {
            ps = new P[capacity];
            this.gravity = gravity;
            this.drag = drag;
            this.streaks = streaks;
            verts = new Vector3[capacity * 4];
            cols = new Color32[capacity * 4];
            var uvs = new Vector2[capacity * 4];
            var tris = new int[capacity * 6];
            for (int i = 0; i < capacity; i++)
            {
                uvs[i * 4] = new Vector2(0, 0); uvs[i * 4 + 1] = new Vector2(0, 1); uvs[i * 4 + 2] = new Vector2(1, 1); uvs[i * 4 + 3] = new Vector2(1, 0);
                tris[i * 6] = i * 4; tris[i * 6 + 1] = i * 4 + 1; tris[i * 6 + 2] = i * 4 + 2;
                tris[i * 6 + 3] = i * 4; tris[i * 6 + 4] = i * 4 + 2; tris[i * 6 + 5] = i * 4 + 3;
            }
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors32 = cols;
            mesh.triangles = tris;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
        }

        public void Emit(Vector3 pos, Vector3 vel, float life, float size0, float size1, Color colour)
        {
            // Overwrite round-robin once full (the oldest are usually the faintest).
            int i;
            if (alive < ps.Length) { i = alive; alive++; }
            else { i = next; next = (next + 1) % ps.Length; }
            ps[i] = new P { Pos = pos, Vel = vel, Age = 0, Life = Mathf.Max(0.05f, life), Size0 = size0, Size1 = size1, Colour = colour };
        }

        public void Clear()
        {
            alive = 0;
            renderer.enabled = false;
        }

        static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        public void Tick(float dt, Camera cam)
        {
            if (alive == 0) { if (renderer.enabled) renderer.enabled = false; return; }
            var ct = cam.transform;
            Vector3 right = ct.right, up = ct.up, camPos = ct.position;
            float damp = Mathf.Exp(-drag * dt);
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < alive; i++)
            {
                var p = ps[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    // Swap in the last live one.
                    alive--;
                    ps[i] = ps[alive];
                    i--;
                    continue;
                }
                p.Vel.y -= gravity * dt;
                p.Vel *= damp;
                p.Pos += p.Vel * dt;
                if (!Finite(p.Pos) || !Finite(p.Vel))
                {
                    // A bad emit (a NaN speed or position) would poison the mesh bounds: drop the particle.
                    alive--;
                    ps[i] = ps[alive];
                    i--;
                    continue;
                }
                ps[i] = p;
            }
            // Round 10 fix: when the last particle dies this step the bounds below would be +/-infinity
            // ("abnormal mesh bounds" errors on every phone session); hide the mesh instead.
            if (alive == 0) { if (renderer.enabled) renderer.enabled = false; return; }
            for (int i = 0; i < ps.Length; i++)
            {
                int v = i * 4;
                if (i >= alive)
                {
                    verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = Vector3.zero;
                    continue;
                }
                var p = ps[i];
                float t = p.Age / p.Life;
                float size = Mathf.Lerp(p.Size0, p.Size1, t);
                var c = p.Colour;
                c.a = (byte)(c.a * (1 - t) * Mathf.Clamp01(t * 8f + 0.2f));
                cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = c;
                if (streaks)
                {
                    // A thin quad from the spark back along its velocity, turned to face the camera.
                    var tail = p.Pos - p.Vel * 0.04f;
                    var along = p.Pos - tail;
                    var side = Vector3.Cross(along, p.Pos - camPos);
                    float len = side.magnitude;
                    side = len > 1e-5f ? side * (size * 0.5f / len) : right * size * 0.5f;
                    verts[v] = tail - side; verts[v + 1] = p.Pos - side; verts[v + 2] = p.Pos + side; verts[v + 3] = tail + side;
                }
                else
                {
                    var r = right * (size * 0.5f);
                    var u = up * (size * 0.5f);
                    verts[v] = p.Pos - r - u; verts[v + 1] = p.Pos - r + u; verts[v + 2] = p.Pos + r + u; verts[v + 3] = p.Pos + r - u;
                }
                min = Vector3.Min(min, p.Pos);
                max = Vector3.Max(max, p.Pos);
            }
            mesh.SetVertices(verts, 0, verts.Length);
            mesh.SetColors(cols, 0, cols.Length);
            var b = new Bounds();
            b.SetMinMax(min - Vector3.one * 3f, max + Vector3.one * 3f);
            mesh.bounds = b;
            if (!renderer.enabled) renderer.enabled = true;
        }
    }

    /// <summary>
    /// Camera-facing glow sprites rebuilt every frame in one mesh (tail lights, headlight flares, lamp halos):
    /// Begin, Add per sprite, End. Allocation-free.
    /// </summary>
    public sealed class GlowSprites
    {
        readonly Vector3[] verts;
        readonly Color32[] cols;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        Vector3 right, up;
        int count, lastCount;
        Vector3 min, max;

        public int Count => count;

        public GlowSprites(Transform parent, string name, int capacity, Material material)
        {
            verts = new Vector3[capacity * 4];
            cols = new Color32[capacity * 4];
            var uvs = new Vector2[capacity * 4];
            var tris = new int[capacity * 6];
            for (int i = 0; i < capacity; i++)
            {
                uvs[i * 4] = new Vector2(0, 0); uvs[i * 4 + 1] = new Vector2(0, 1); uvs[i * 4 + 2] = new Vector2(1, 1); uvs[i * 4 + 3] = new Vector2(1, 0);
                tris[i * 6] = i * 4; tris[i * 6 + 1] = i * 4 + 1; tris[i * 6 + 2] = i * 4 + 2;
                tris[i * 6 + 3] = i * 4; tris[i * 6 + 4] = i * 4 + 2; tris[i * 6 + 5] = i * 4 + 3;
            }
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors32 = cols;
            mesh.triangles = tris;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
        }

        public void Begin(Camera cam)
        {
            right = cam.transform.right;
            up = cam.transform.up;
            count = 0;
            min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        }

        public void Add(Vector3 pos, float size, Color32 colour)
        {
            if (count * 4 >= verts.Length) return;
            if (float.IsNaN(pos.x + pos.y + pos.z + size) || float.IsInfinity(pos.x + pos.y + pos.z + size)) return;
            int v = count * 4;
            var r = right * (size * 0.5f);
            var u = up * (size * 0.5f);
            verts[v] = pos - r - u; verts[v + 1] = pos - r + u; verts[v + 2] = pos + r + u; verts[v + 3] = pos + r - u;
            cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = colour;
            min = Vector3.Min(min, pos);
            max = Vector3.Max(max, pos);
            count++;
        }

        public void End()
        {
            for (int i = count * 4; i < lastCount * 4; i++) verts[i] = Vector3.zero;
            bool changed = lastCount != count;
            lastCount = count;
            if (count == 0)
            {
                if (changed) mesh.SetVertices(verts, 0, verts.Length);
                if (renderer.enabled) renderer.enabled = false;
                return;
            }
            mesh.SetVertices(verts, 0, verts.Length);
            mesh.SetColors(cols, 0, cols.Length);
            var b = new Bounds();
            b.SetMinMax(min - Vector3.one * 2f, max + Vector3.one * 2f);
            mesh.bounds = b;
            if (!renderer.enabled) renderer.enabled = true;
        }
    }
}
