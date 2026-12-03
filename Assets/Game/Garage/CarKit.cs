using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10: puts a garage build on a car view, all of it visible - the paint type (clear coat, flake, pearl,
    /// matte, satin, chrome, colour-shift), two-tone, the wrap/livery and the door decal (paint shader), the body kit
    /// (bumper lip/splitter, skirts, spoiler/wing, hood, diffuser, exhaust tips: one combined mesh, three sub-meshes),
    /// rim faces with their own designs, size and offset, caliper colour, window and lamp tint (material swaps through
    /// VehicleView.AfterFill), underglow, the plate and the ride height. Meshes are cached per model + kit choice;
    /// materials are shared per colour. A view loses its kit when it goes back to the pool (VehicleView.LookReset).
    /// </summary>
    public sealed class CarKit
    {
        static readonly Dictionary<VehicleView, CarKit> kits = new Dictionary<VehicleView, CarKit>();
        static bool hooked;

        readonly VehicleView view;
        GameObject kitGo, glowGo, plateGo;
        MeshFilter kitFilter;
        MeshRenderer kitRenderer;
        readonly List<GameObject> rimGos = new List<GameObject>(4);
        readonly List<GameObject> caliperGos = new List<GameObject>(4);
        CarLook look;
        Material glassMat, headMat, tailMat;
        int lampTint;
        bool detailsOn = true;

        CarKit(VehicleView v) { view = v; }

        /// <summary>The kit on a view (null if none).</summary>
        public static CarKit Of(VehicleView v) => v != null && kits.TryGetValue(v, out var k) ? k : null;
        public static int Count => kits.Count;
        public CarLook Look => look;
        public int ExtraRenderers => (kitGo != null && kitGo.activeSelf ? 1 : 0) + (glowGo != null && glowGo.activeSelf ? 1 : 0) + (plateGo != null && plateGo.activeSelf ? 1 : 0) + rimGos.Count + caliperGos.Count;

        /// <summary>Dresses `v` as `car` with `build` (null build = the factory look plus the classic paint).</summary>
        public static CarKit Apply(VehicleView v, OwnedVehicle car, CarBuild build)
        {
            if (v == null) return null;
            if (!hooked) { hooked = true; VehicleView.LookReset += Strip; }
            if (!kits.TryGetValue(v, out var k)) kits[v] = k = new CarKit(v);
            k.Set(car, build);
            return k;
        }

        /// <summary>Takes the kit off (the view becomes a plain car again).</summary>
        public static void Strip(VehicleView v)
        {
            if (v == null || !kits.TryGetValue(v, out var k)) return;
            k.Clear();
            kits.Remove(v);
        }

        void Clear()
        {
            Kill(ref kitGo); Kill(ref glowGo); Kill(ref plateGo);
            foreach (var g in rimGos) if (g != null) Gone(g);
            foreach (var g in caliperGos) if (g != null) Gone(g);
            rimGos.Clear(); caliperGos.Clear();
            if (view.Root != null)
            {
                for (int i = 0; i < view.WheelCount; i++) view.WheelPivot(i).localPosition = view.WheelRigPosition(i);
                view.RideDrop = 0f;
                view.AfterFill = null;
                var p = view.PaintMaterial;
                if (p != null) { p.SetFloat("_ToneMode", 0); p.SetFloat("_WrapMode", 0); p.SetFloat("_DecalMode", 0); }
                view.RefreshMaterials();
            }
            look = null;
        }

        static void Gone(Object o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        static void Kill(ref GameObject g) { if (g != null) { if (Application.isPlaying) Object.Destroy(g); else Object.DestroyImmediate(g); } g = null; }

        void Set(OwnedVehicle car, CarBuild build)
        {
            var k = build?.Look ?? new CarLook();
            look = k.Clone();
            var b = view.Model.Bounds;
            // Paint.
            var baseCol = k.Primary >= 0 ? Ui.ToColor(BodyCatalog.Colour(k.Primary)) : car != null ? Ui.ToColor(PaintShop.ColourOf(car)) : view.PaintMaterial.GetColor("_BaseColor");
            var second = Ui.ToColor(BodyCatalog.Colour(k.Secondary));
            PaintTo(view, k.Paint, baseCol, second);
            var pm = view.PaintMaterial;
            pm.SetColor("_Color2", second);
            pm.SetFloat("_ToneMode", (float)k.Tone);
            pm.SetFloat("_WrapMode", (float)k.Wrap);
            pm.SetColor("_WrapColor", Ui.ToColor(BodyCatalog.Colour(k.WrapColour)));
            pm.SetFloat("_DecalMode", (float)k.Decal);
            pm.SetColor("_DecalColor", Ui.ToColor(BodyCatalog.Colour(k.DecalColour)));
            pm.SetFloat("_DecalNum", k.DecalNumber);
            pm.SetVector("_BodyMin", new Vector4(b.min.x, b.min.y, b.min.z, 0));
            pm.SetVector("_BodyMax", new Vector4(b.max.x, b.max.y, b.max.z, 0));
            // Ride height from the setup (slammed -6 cm ... lifted +6 cm).
            var h = build != null ? Tuning.Setup(build) : HandlingSetup.Stock;
            view.RideDrop = view.IsBike ? 0f : (float)(h.RideHeight - 0.5) * 0.12f;
            // Body kit mesh.
            BuildKit(k);
            // Wheels: offset, rim faces, calipers.
            Wheels(k);
            // Glass and lamps.
            glassMat = k.WindowTint == 0 ? null : Mats.Clear("g10.glass." + k.WindowTint, new Color(0.02f, 0.025f, 0.03f, k.WindowTint == 1 ? 0.62f : k.WindowTint == 2 ? 0.82f : 0.94f), 0.97f, 0.1f);
            lampTint = k.LampTint;
            view.AfterFill = glassMat != null || lampTint > 0 ? (System.Action<Material[], VehicleLibrary.Slot[]>)Override : null;
            view.RefreshMaterials();
            // Underglow and plate.
            Glow(k);
            Plate(k);
            detailsOn = true;
        }

        /// <summary>The paint type as shader numbers (also used by the body shop's live preview).</summary>
        public static void PaintTo(VehicleView v, PaintType t, Color c, Color second)
        {
            switch (t)
            {
                case PaintType.Metallic: v.SetPaint(c, 0.86f, 0.7f); v.SetFinish(1f, 1f, 0f); break;
                case PaintType.Pearl:
                {
                    Color.RGBToHSV(c, out float hh, out float ss, out float vv);
                    v.SetPaint(c, 0.84f, 0.3f); v.SetFinish(1f, 0.5f, 1f, Color.HSVToRGB((hh + 0.12f) % 1f, Mathf.Max(0.25f, ss * 0.6f), Mathf.Max(0.8f, vv)));
                    break;
                }
                case PaintType.Matte: v.SetPaint(c, 0.16f, 0f); v.SetFinish(0f, 0f, 0f); break;
                case PaintType.Satin: v.SetPaint(c, 0.45f, 0.15f); v.SetFinish(0.3f, 0.2f, 0f); break;
                case PaintType.Chrome: v.SetPaint(Color.Lerp(c, Color.white, 0.35f), 0.97f, 1f); v.SetFinish(1f, 0f, 0f); break;
                case PaintType.ColourShift: v.SetPaint(c, 0.86f, 0.5f); v.SetFinish(1f, 0.6f, 1f, second); break;
                default: v.SetPaint(c, 0.74f, 0.05f); v.SetFinish(1f, 0f, 0f); break;
            }
        }

        static readonly Dictionary<Material, Material> smoked = new Dictionary<Material, Material>(), blacked = new Dictionary<Material, Material>();

        void Override(Material[] mats, VehicleLibrary.Slot[] slots)
        {
            for (int i = 0; i < mats.Length && i < slots.Length; i++)
            {
                var s = slots[i];
                if (s == VehicleLibrary.Slot.Glass && glassMat != null) mats[i] = glassMat;
                else if (lampTint > 0 && (s == VehicleLibrary.Slot.Head || s == VehicleLibrary.Slot.Tail || s == VehicleLibrary.Slot.Drl)) mats[i] = Tinted(mats[i], lampTint);
            }
        }

        static Material Tinted(Material m, int tint)
        {
            if (m == null) return null;
            var cache = tint == 1 ? smoked : blacked;
            if (cache.TryGetValue(m, out var t)) return t;
            t = new Material(m) { name = m.name + (tint == 1 ? ".smoked" : ".blacked") };
            float k = tint == 1 ? 0.45f : 0.16f;
            if (t.HasProperty("_BaseColor")) t.SetColor("_BaseColor", t.GetColor("_BaseColor") * k);
            if (t.HasProperty("_EmissionColor")) t.SetColor("_EmissionColor", t.GetColor("_EmissionColor") * (tint == 1 ? 0.6f : 0.35f));
            cache[m] = t;
            return t;
        }

        /// <summary>Far away the small parts switch off (rims, calipers, plate): the body kit and glow stay.</summary>
        public static void TickAll()
        {
            foreach (var kv in kits)
            {
                var k = kv.Value;
                bool on = kv.Key.Root != null && kv.Key.Root.activeInHierarchy && !kv.Key.FarLook;
                if (on == k.detailsOn) continue;
                k.detailsOn = on;
                foreach (var g in k.rimGos) if (g != null) g.SetActive(on);
                foreach (var g in k.caliperGos) if (g != null) g.SetActive(on);
                if (k.plateGo != null) k.plateGo.SetActive(on);
            }
        }

        // MARK: Body kit

        static readonly Dictionary<string, Mesh> kitMeshes = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, (float deck, float hood, Vector3 plate, bool hasPlate, float nose, float tail)> shapes = new Dictionary<string, (float, float, Vector3, bool, float, float)>();

        /// <summary>Heights read off the model once: the rear deck at the tail, the hood near the front, the rear plate.</summary>
        static (float deck, float hood, Vector3 plate, bool hasPlate, float nose, float tail) Shape(VehicleLibrary.Model m)
        {
            if (shapes.TryGetValue(m.Name, out var s)) return s;
            var b = m.Bounds;
            var v = m.Mesh.vertices;
            var uv = m.Mesh.uv;
            float deck = b.min.y + b.size.y * 0.55f, hood = deck;
            float deckBest = float.MinValue, hoodBest = float.MinValue;
            var plate = Vector3.zero; int plates = 0;
            float nose = float.MinValue, tail = float.MaxValue;
            for (int sub = 0; sub < m.Slots.Length; sub++)
            {
                var slot = m.Slots[sub];
                bool paint = slot == VehicleLibrary.Slot.Paint;
                bool atlas = slot == VehicleLibrary.Slot.Atlas;
                if (!paint && !atlas) continue;
                foreach (var i in m.Mesh.GetTriangles(sub))
                {
                    var p = v[i];
                    if (paint)
                    {
                        // The painted bumpers low down (bounds can reach past them: mirrors, plates, tow hooks).
                        if (p.y < b.min.y + b.size.y * 0.35f && Mathf.Abs(p.x) < b.extents.x * 0.6f) { nose = Mathf.Max(nose, p.z); tail = Mathf.Min(tail, p.z); }
                        if (Mathf.Abs(p.x) < b.extents.x * 0.5f)
                        {
                            if (p.z < b.min.z + b.size.z * 0.1f) deckBest = Mathf.Max(deckBest, p.y);
                            if (p.z > b.max.z - b.size.z * 0.22f && p.z < b.max.z - b.size.z * 0.12f) hoodBest = Mathf.Max(hoodBest, p.y);
                        }
                    }
                    else if (i < uv.Length && VehicleLibrary.AtlasSlotOf(uv[i]) == VehicleLibrary.Slot.Plate && p.z < b.center.z) { plate += p; plates++; }
                }
            }
            if (deckBest > float.MinValue) deck = deckBest;
            if (hoodBest > float.MinValue) hood = hoodBest;
            s = (deck, hood, plates > 0 ? plate / plates : new Vector3(0, b.min.y + b.size.y * 0.3f, b.min.z), plates > 0, nose > float.MinValue ? nose : b.max.z, tail < float.MaxValue ? tail : b.min.z);
            shapes[m.Name] = s;
            return s;
        }

        void BuildKit(CarLook k)
        {
            bool any = k.FrontBumper + k.SideSkirts + k.Spoiler + k.Hood + k.Diffuser + k.ExhaustTip > 0 && !view.IsBike;
            if (!any) { Kill(ref kitGo); return; }
            string key = $"{view.ModelName}.{k.FrontBumper}{k.SideSkirts}{k.Spoiler}{k.Hood}{k.Diffuser}{k.ExhaustTip}";
            if (!kitMeshes.TryGetValue(key, out var mesh)) kitMeshes[key] = mesh = KitMesh(view.Model, k);
            if (kitGo == null)
            {
                kitGo = new GameObject("Garage10 kit");
                kitGo.transform.SetParent(view.BodyTransform, false);
                kitFilter = kitGo.AddComponent<MeshFilter>();
                kitRenderer = kitGo.AddComponent<MeshRenderer>();
            }
            kitFilter.sharedMesh = mesh;
            kitRenderer.sharedMaterials = new[] { view.PaintMaterial, Mats.Lit("g10.carbon", new Color(0.035f, 0.035f, 0.04f), 0.7f, 0.2f), Mats.Lit("v.chrome", new Color(0.85f, 0.86f, 0.88f), 0.92f, 1f) };
        }

        sealed class MB
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<int>[] T = { new List<int>(), new List<int>(), new List<int>() };

            public void Quad2(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Quad(sub, a, b, c, d); Quad(sub, d, c, b, a); }

            void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var n = Vector3.Cross(b - a, c - a).normalized;
                int s = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                N.Add(n); N.Add(n); N.Add(n); N.Add(n);
                T[sub].Add(s); T[sub].Add(s + 1); T[sub].Add(s + 2); T[sub].Add(s); T[sub].Add(s + 2); T[sub].Add(s + 3);
            }

            /// <summary>A box at `c` (half sizes `h`), turned `pitch` degrees about x and `yaw` about y.</summary>
            public void Box(int sub, Vector3 c, Vector3 h, float pitch = 0f, float yaw = 0f)
            {
                var r = Quaternion.Euler(pitch, yaw, 0f);
                Vector3 P(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
                // Clockwise seen from outside (Unity front faces).
                Quad(sub, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));      // top
                Quad(sub, P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1));  // bottom
                Quad(sub, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));      // front (+z)
                Quad(sub, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1));  // back
                Quad(sub, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1));      // right (+x)
                Quad(sub, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));  // left
            }

            /// <summary>A tube along -z from `c` (radius r, length len), open at the back end.</summary>
            public void Tube(int sub, Vector3 c, float r, float len, int seg = 12)
            {
                for (int i = 0; i < seg; i++)
                {
                    float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                    var o0 = new Vector3(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, 0f); var o1 = new Vector3(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, 0f);
                    var f = new Vector3(0, 0, len);
                    Quad2(sub, c + o1 + f, c + o0 + f, c + o0, c + o1);                     // outside
                    Quad2(sub, c + o0 * 0.82f + f, c + o1 * 0.82f + f, c + o1 * 0.82f, c + o0 * 0.82f);   // inside
                    Quad2(sub, c + o0, c + o0 * 0.82f, c + o1 * 0.82f, c + o1);            // lip
                }
            }

            public Mesh Bake(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V); m.SetNormals(N);
                m.subMeshCount = 3;
                for (int i = 0; i < 3; i++) m.SetTriangles(T[i], i);
                m.RecalculateBounds();
                return m;
            }
        }

        const int PaintSub = 0, Dark = 1, Chrome = 2;

        static Mesh KitMesh(VehicleLibrary.Model m, CarLook k)
        {
            var b = m.Bounds;
            var s = Shape(m);
            var mb = new MB();
            float w = b.extents.x, L = b.size.z, y0 = b.min.y;
            b.max = new Vector3(b.max.x, b.max.y, Mathf.Min(b.max.z, s.nose + 0.02f));
            b.min = new Vector3(b.min.x, b.min.y, Mathf.Max(b.min.z, s.tail - 0.02f));
            // Front: a lip, a wide splitter, canards.
            if (k.FrontBumper >= 1)
                mb.Box(Dark, new Vector3(0, y0 + 0.09f, b.max.z - 0.14f + 0.02f * k.FrontBumper), new Vector3(w * (0.78f + 0.03f * k.FrontBumper), 0.014f, 0.07f + 0.02f * k.FrontBumper));
            if (k.FrontBumper >= 2)
                for (int sd = -1; sd <= 1; sd += 2)
                    mb.Box(Dark, new Vector3(sd * w * 0.8f, y0 + 0.14f, b.max.z - 0.14f), new Vector3(0.01f, 0.05f, 0.1f));
            if (k.FrontBumper >= 3)
                for (int sd = -1; sd <= 1; sd += 2)
                    for (int c = 0; c < 2; c++)
                        mb.Box(Dark, new Vector3(sd * (w * 0.86f), y0 + 0.26f + c * 0.09f, b.max.z - 0.2f), new Vector3(0.07f, 0.006f, 0.05f), -8f, sd * 20f);
            // Sides: skirts (painted), wide-body adds flares over the arches' bottoms.
            if (k.SideSkirts >= 1)
            {
                float t = k.SideSkirts == 1 ? 0.02f : 0.035f, hgt = k.SideSkirts == 1 ? 0.045f : 0.06f;
                for (int sd = -1; sd <= 1; sd += 2)
                    mb.Box(PaintSub, new Vector3(sd * (w * 0.93f - t), y0 + 0.13f, b.center.z), new Vector3(t, hgt, L * 0.2f));
            }
            // Rear: spoiler / wings on the deck.
            float deck = s.deck, rearZ = b.min.z + L * 0.07f;
            // Round 11: the wings stand on the boot lid where their uprights actually are (the deck height above was the
            // highest painted point of the last tenth of the car, so on fastbacks and ducktails the wings floated).
            if (k.Spoiler >= 2) deck = SurfaceAt(m, rearZ - (k.Spoiler == 4 ? 0.05f : 0f), w * (k.Spoiler == 4 ? 0.98f : k.Spoiler == 3 ? 0.86f : 0.82f) * 0.55f, deck);
            switch (k.Spoiler)
            {
                case 1:   // ducktail: a painted lip
                    mb.Box(PaintSub, new Vector3(0, deck + 0.02f, b.min.z + 0.08f), new Vector3(w * 0.82f, 0.025f, 0.09f), -14f);
                    break;
                case 2:   // low wing
                    WingOn(mb, deck, rearZ, w * 0.82f, 0.12f, 0.16f, false, PaintSub);
                    break;
                case 3:   // swan neck
                    WingOn(mb, deck, rearZ, w * 0.86f, 0.24f, 0.2f, true, Dark);
                    break;
                case 4:   // big GT wing with end plates
                    WingOn(mb, deck, rearZ - 0.05f, w * 0.98f, 0.34f, 0.26f, false, Dark);
                    for (int sd = -1; sd <= 1; sd += 2) mb.Box(Dark, new Vector3(sd * w * 0.98f, deck + 0.36f, rearZ - 0.05f), new Vector3(0.008f, 0.09f, 0.16f));
                    break;
            }
            // Hood.
            float hz = b.max.z - L * 0.2f;
            if (k.Hood == 1) for (int sd = -1; sd <= 1; sd += 2) for (int r = 0; r < 4; r++) mb.Box(Dark, new Vector3(sd * w * 0.3f, s.hood + 0.008f, hz + r * 0.07f - 0.1f), new Vector3(w * 0.14f, 0.008f, 0.012f));
            if (k.Hood == 2) { mb.Box(PaintSub, new Vector3(0, s.hood + 0.045f, hz), new Vector3(w * 0.22f, 0.045f, 0.2f), 4f); mb.Box(Dark, new Vector3(0, s.hood + 0.06f, hz + 0.2f), new Vector3(w * 0.16f, 0.028f, 0.008f)); }
            if (k.Hood == 3) mb.Box(Dark, new Vector3(0, s.hood + 0.006f, hz), new Vector3(w * 0.55f, 0.006f, L * 0.1f), 6f);
            // Diffuser fins.
            if (k.Diffuser >= 1)
            {
                mb.Box(Dark, new Vector3(0, y0 + 0.1f, b.min.z + 0.16f), new Vector3(w * 0.66f, 0.01f, 0.1f), 10f);
                int fins = k.Diffuser == 1 ? 3 : 6;
                for (int f = 0; f < fins; f++)
                {
                    float x = (f - (fins - 1) * 0.5f) * w * 1.2f / fins;
                    mb.Box(Dark, new Vector3(x, y0 + 0.13f, b.min.z + 0.14f), new Vector3(0.008f, 0.05f + 0.015f * k.Diffuser, 0.09f));
                }
            }
            // Exhaust tips.
            float ey = y0 + 0.17f, ez = b.min.z - 0.03f;
            switch (k.ExhaustTip)
            {
                case 1: mb.Tube(Chrome, new Vector3(-w * 0.55f, ey, ez), 0.045f, 0.12f); mb.Tube(Chrome, new Vector3(w * 0.55f, ey, ez), 0.045f, 0.12f); break;
                case 2: foreach (float x in new[] { -0.62f, -0.45f, 0.45f, 0.62f }) mb.Tube(Chrome, new Vector3(w * x, ey, ez), 0.04f, 0.12f); break;
                case 3: mb.Tube(Chrome, new Vector3(w * 0.5f, ey, ez), 0.075f, 0.14f); break;
                case 4: mb.Tube(Chrome, new Vector3(-0.07f, ey + 0.02f, ez), 0.05f, 0.12f); mb.Tube(Chrome, new Vector3(0.07f, ey + 0.02f, ez), 0.05f, 0.12f); break;
            }
            return mb.Bake("garage10 kit " + m.Name);
        }

        /// <summary>Round 11: the top of the painted body at (±x, z) - the highest paint vertex within 14 cm of that spot on
        /// either side - or `fallback` when the mesh has none there.</summary>
        static float SurfaceAt(VehicleLibrary.Model m, float z, float x, float fallback)
        {
            var v = m.Mesh.vertices;
            float best = float.MinValue;
            for (int sub = 0; sub < m.Slots.Length; sub++)
            {
                if (m.Slots[sub] != VehicleLibrary.Slot.Paint) continue;
                foreach (var i in m.Mesh.GetTriangles(sub))
                {
                    var p = v[i];
                    if (Mathf.Abs(p.z - z) < 0.14f && Mathf.Abs(Mathf.Abs(p.x) - x) < 0.14f) best = Mathf.Max(best, p.y);
                }
            }
            return best > float.MinValue ? best : fallback;
        }

        static void WingOn(MB mb, float deck, float z, float halfW, float height, float chord, bool swan, int sub)
        {
            deck -= 0.03f;   // round 11: uprights sink a little into the lid (no hairline gap)
            height += 0.03f;
            float top = deck + height;
            mb.Box(sub, new Vector3(0, top, z), new Vector3(halfW, 0.012f, chord * 0.5f), -7f);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                float x = sd * halfW * 0.55f;
                if (swan) mb.Box(Dark, new Vector3(x, top - height * 0.35f, z + chord * 0.25f), new Vector3(0.012f, height * 0.6f, 0.05f), 18f);
                else mb.Box(Dark, new Vector3(x, deck + height * 0.5f, z), new Vector3(0.012f, height * 0.5f, 0.05f));
            }
        }

        // MARK: Wheels

        static readonly Dictionary<string, Mesh> rimMeshes = new Dictionary<string, Mesh>();
        static Mesh caliperMesh;

        void Wheels(CarLook k)
        {
            foreach (var g in rimGos) if (g != null) Gone(g);
            foreach (var g in caliperGos) if (g != null) Gone(g);
            rimGos.Clear(); caliperGos.Clear();
            float offset = k.RimOffset * 0.016f;
            var rimMat = VehicleLibrary.RimMaterial(new RimSetup(BodyCatalog.StyleOf(k.RimDesign), k.RimColour));
            var calMat = k.Calipers >= 0 ? Mats.Lit("g10.cal." + k.Calipers, Ui.ToColor(BodyCatalog.Colour(k.Calipers)), 0.65f, 0.25f) : null;
            for (int i = 0; i < view.WheelCount; i++)
            {
                var pivot = view.WheelPivot(i);
                var rig = view.WheelRigPosition(i);
                pivot.localPosition = view.IsBike ? rig : rig + new Vector3(Mathf.Sign(rig.x) * offset, 0f, 0f);
                float r = view.WheelRadius(i), wd = view.WheelWidth(i);
                if (k.RimDesign > 0)
                {
                    string key = k.RimDesign + "." + k.RimSize + "." + Mathf.RoundToInt(r * 100);
                    if (!rimMeshes.TryGetValue(key, out var mesh)) rimMeshes[key] = mesh = RimFace(k.RimDesign, r * (0.6f + 0.045f * k.RimSize));
                    var g = new GameObject("Garage10 rim");
                    g.transform.SetParent(view.WheelSpinner(i), false);
                    // The spinner is mirrored for right-hand wheels, so its local -x is the outer face on both sides.
                    g.transform.localPosition = new Vector3(-(wd * 0.5f + 0.006f), 0f, 0f);
                    g.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = g.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = rimMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rimGos.Add(g);
                }
                if (calMat != null && !view.IsBike)
                {
                    caliperMesh ??= CaliperMesh();
                    var g = new GameObject("Garage10 caliper");
                    g.transform.SetParent(pivot, false);
                    // Behind the spokes, at the top-rear of the disc, inside the outer face.
                    bool left = rig.x < 0f;
                    g.transform.localPosition = new Vector3((left ? -1f : 1f) * wd * 0.1f, r * 0.32f, -r * 0.32f);
                    g.transform.localScale = Vector3.one * (r / 0.38f);
                    g.AddComponent<MeshFilter>().sharedMesh = caliperMesh;
                    var mr = g.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = calMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    caliperGos.Add(g);
                }
            }
        }

        static Mesh CaliperMesh()
        {
            var mb = new MB();
            mb.Box(0, Vector3.zero, new Vector3(0.035f, 0.1f, 0.06f), 0f, 0f);
            var m = mb.Bake("garage10 caliper");
            m.subMeshCount = 1;
            m.SetTriangles(mb.T[0], 0);
            return m;
        }

        /// <summary>A rim face in the y-z plane facing +x (both sides drawn): hub, spokes per design, an outer lip.</summary>
        static Mesh RimFace(int design, float radius)
        {
            var V = new List<Vector3>(); var N = new List<Vector3>(); var T = new List<int>();
            void Tri2(Vector3 a, Vector3 b, Vector3 c)
            {
                int s = V.Count;
                var n = Vector3.Cross(b - a, c - a).normalized;
                V.Add(a); V.Add(b); V.Add(c); V.Add(a); V.Add(c); V.Add(b);
                for (int i = 0; i < 3; i++) N.Add(n);
                for (int i = 0; i < 3; i++) N.Add(-n);
                T.Add(s); T.Add(s + 1); T.Add(s + 2); T.Add(s + 3); T.Add(s + 4); T.Add(s + 5);
            }
            void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri2(a, b, c); Tri2(a, c, d); }
            Vector3 At(float ang, float rr, float x = 0f) => new Vector3(x, Mathf.Sin(ang) * rr, Mathf.Cos(ang) * rr);
            const int seg = 28;
            // Outer lip (a ring) and hub.
            float lipIn = radius * (design == 5 ? 0.78f : 0.88f);
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2 / seg, a1 = (i + 1) * Mathf.PI * 2 / seg;
                Q(At(a0, lipIn, 0.01f), At(a0, radius), At(a1, radius), At(a1, lipIn, 0.01f));
                Tri2(new Vector3(0.025f, 0, 0), At(a0, radius * 0.2f, 0.02f), At(a1, radius * 0.2f, 0.02f));
            }
            int spokes = BodyCatalog.RimSpokes[Mathf.Clamp(design, 0, BodyCatalog.RimSpokes.Length - 1)];
            for (int sp = 0; sp < spokes; sp++)
            {
                float a = sp * Mathf.PI * 2 / spokes;
                switch (design)
                {
                    case 2:   // mesh: thin crossing spokes
                    {
                        float tw = 0.35f;
                        Q(At(a - 0.05f, radius * 0.2f, 0.018f), At(a + tw - 0.03f, lipIn), At(a + tw + 0.03f, lipIn), At(a + 0.05f, radius * 0.2f, 0.018f));
                        Q(At(a + 0.05f, radius * 0.2f, 0.016f), At(a - tw + 0.03f, lipIn), At(a - tw - 0.03f, lipIn), At(a - 0.05f, radius * 0.2f, 0.016f));
                        break;
                    }
                    case 3:   // turbine fan: curved blades
                    {
                        float a2 = a + 0.42f;
                        Q(At(a - 0.06f, radius * 0.22f, 0.02f), At(a2 - 0.1f, lipIn), At(a2 + 0.08f, lipIn), At(a + 0.08f, radius * 0.22f, 0.02f));
                        break;
                    }
                    case 5:   // deep dish twin: pairs of slim spokes, dished (hub forward)
                    {
                        for (int t = -1; t <= 1; t += 2)
                            Q(At(a + t * 0.08f - 0.03f, radius * 0.2f, 0.03f), At(a + t * 0.11f - 0.03f, lipIn, -0.02f), At(a + t * 0.11f + 0.03f, lipIn, -0.02f), At(a + t * 0.08f + 0.03f, radius * 0.2f, 0.03f));
                        break;
                    }
                    case 6:   // blade five: wide tapering blades
                        Q(At(a - 0.2f, radius * 0.2f, 0.02f), At(a - 0.11f, lipIn), At(a + 0.11f, lipIn), At(a + 0.2f, radius * 0.2f, 0.02f));
                        break;
                    case 7:   // monoblock Y: a spoke that forks
                    {
                        Q(At(a - 0.1f, radius * 0.2f, 0.02f), At(a - 0.05f, radius * 0.55f, 0.012f), At(a + 0.05f, radius * 0.55f, 0.012f), At(a + 0.1f, radius * 0.2f, 0.02f));
                        Q(At(a - 0.05f, radius * 0.55f, 0.012f), At(a - 0.22f, lipIn), At(a - 0.13f, lipIn), At(a, radius * 0.6f, 0.012f));
                        Q(At(a, radius * 0.6f, 0.012f), At(a + 0.13f, lipIn), At(a + 0.22f, lipIn), At(a + 0.05f, radius * 0.55f, 0.012f));
                        break;
                    }
                    default:  // straight spokes (halo six, starburst ten)
                    {
                        float hw = design == 4 ? 0.05f : 0.09f;
                        Q(At(a - hw * 1.6f, radius * 0.2f, 0.02f), At(a - hw, lipIn), At(a + hw, lipIn), At(a + hw * 1.6f, radius * 0.2f, 0.02f));
                        break;
                    }
                }
            }
            var m = new Mesh { name = "garage10 rim " + design };
            m.SetVertices(V); m.SetNormals(N); m.SetTriangles(T, 0);
            m.RecalculateBounds();
            return m;
        }

        // MARK: Underglow and the plate

        static Texture2D glowTex;

        void Glow(CarLook k)
        {
            if (k.Underglow < 0 || view.IsBike) { Kill(ref glowGo); return; }
            if (glowTex == null)
            {
                glowTex = new Texture2D(32, 64, TextureFormat.RGBA32, false) { name = "g10.glow", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[32 * 64];
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 32; x++)
                    {
                        float dx = Mathf.Abs(x - 15.5f) / 16f, dy = Mathf.Abs(y - 31.5f) / 32f;
                        float d = Mathf.Max(dx * 0.9f, dy * 0.7f + dx * 0.3f);
                        byte a = (byte)(Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d) * 255f);
                        px[y * 32 + x] = new Color32(255, 255, 255, a);
                    }
                glowTex.SetPixels32(px); glowTex.Apply(false, true);
            }
            var b = view.Model.Bounds;
            if (glowGo == null)
            {
                glowGo = new GameObject("Garage10 underglow");
                glowGo.transform.SetParent(view.Root.transform, false);
                var mesh = new Mesh { name = "g10.glow" };
                float hx = b.extents.x * 1.45f, hz = b.extents.z * 1.2f;
                mesh.SetVertices(new List<Vector3> { new Vector3(-hx, 0, -hz), new Vector3(-hx, 0, hz), new Vector3(hx, 0, hz), new Vector3(hx, 0, -hz) });
                mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
                mesh.SetColors(new List<Color> { Color.white, Color.white, Color.white, Color.white });
                mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
                mesh.RecalculateBounds();
                glowGo.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = glowGo.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            glowGo.transform.localPosition = new Vector3(0f, 0.04f, b.center.z);
            var c = Ui.ToColor(BodyCatalog.Colour(k.Underglow));
            glowGo.GetComponent<MeshRenderer>().sharedMaterial = Mats.Fx("g10.glow." + k.Underglow, new Color(c.r * 1.4f, c.g * 1.4f, c.b * 1.4f, 0.85f), glowTex, 1);
        }

        static readonly Dictionary<string, Material> plateMats = new Dictionary<string, Material>();

        void Plate(CarLook k)
        {
            if (string.IsNullOrEmpty(k.Plate)) { Kill(ref plateGo); return; }
            var s = Shape(view.Model);
            var b = view.Model.Bounds;
            if (!plateMats.TryGetValue(k.Plate, out var mat))
            {
                const int W = 96, H = 24;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "g10.plate." + k.Plate, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[W * H];
                var bg = new Color32(236, 236, 228, 255); var ink = new Color32(20, 30, 70, 255); var rim = new Color32(40, 40, 46, 255);
                for (int i = 0; i < px.Length; i++) { int x = i % W, y = i / W; px[i] = x == 0 || y == 0 || x == W - 1 || y == H - 1 ? rim : bg; }
                int cell = 2, len = 0;
                foreach (var ch in k.Plate) len += SignAtlas.Glyph(ch) == null ? 4 : 6;
                int x0 = Mathf.Max(2, (W - len * cell) / 2), yTop = H - 5;
                foreach (var ch in k.Plate)
                {
                    var g = SignAtlas.Glyph(ch);
                    if (g == null) { x0 += 4 * cell; continue; }
                    for (int r = 0; r < 7; r++)
                        for (int c = 0; c < 5; c++)
                            if (g[r][c] == '#')
                                for (int dy = 0; dy < cell; dy++)
                                    for (int dx = 0; dx < cell; dx++)
                                    {
                                        int x = x0 + c * cell + dx, y = yTop - r * cell - dy;
                                        if (x >= 0 && x < W && y >= 0 && y < H) px[y * W + x] = ink;
                                    }
                    x0 += 6 * cell;
                }
                tex.SetPixels32(px); tex.Apply(false, true);
                mat = Mats.Mapped("g10.plate." + k.Plate, tex, Texture2D.blackTexture, Color.black, 0.5f);
                plateMats[k.Plate] = mat;
            }
            if (plateGo == null)
            {
                plateGo = new GameObject("Garage10 plate");
                plateGo.transform.SetParent(view.BodyTransform, false);
                var mesh = new Mesh { name = "g10.plate" };
                const float hw = 0.26f, hh = 0.065f;
                // Facing -z (out of the back of the car).
                mesh.SetVertices(new List<Vector3> { new Vector3(hw, -hh, 0), new Vector3(hw, hh, 0), new Vector3(-hw, hh, 0), new Vector3(-hw, -hh, 0) });
                mesh.SetNormals(new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
                mesh.SetUVs(0, new List<Vector2> { new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0) });
                mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                mesh.RecalculateBounds();
                plateGo.AddComponent<MeshFilter>().sharedMesh = mesh;
                plateGo.AddComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var at = s.hasPlate ? s.plate : new Vector3(0, b.min.y + b.size.y * 0.3f, b.min.z);
            plateGo.transform.localPosition = at + new Vector3(0, 0, -0.012f);
            plateGo.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
            plateGo.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }
    }
}
