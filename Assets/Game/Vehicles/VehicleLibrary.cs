using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Loads the vehicle models made by Tools/vehicles/vehicles.py (Resources/Vehicles/*.bytes, NGV1
    /// format) into Unity meshes with one submesh per material slot, plus the rig: wheel centres,
    /// steering wheel, seat and handlebar positions.
    /// </summary>
    public static class VehicleLibrary
    {
        /// <summary>Material slots (Tools/vehicles/mesh.py). Round 5 added interior trim, gauge faces, stitching, fleet
        /// liveries, LED daytime strips, reverse lamps, the right indicator (Indicator is the left), lit signs and mirror glass.</summary>
        public enum Slot { Paint, Glass, Trim, Chrome, Head, Tail, Well, Tyre, Rim, Disc, Caliper, Carbon, Seat, Plate, Indicator,
                           Dash, Gauge, Stitch, Livery, Drl, Reverse, IndicatorR, Sign, Livery2, Mirror }

        /// <summary>Parts only seen from inside or through the glass (left out of the parked-scenery copies).</summary>
        public static bool IsInterior(Slot s) => s == Slot.Dash || s == Slot.Gauge || s == Slot.Stitch || s == Slot.Seat;

        /// <summary>What the lamps are doing (one car, this frame).</summary>
        public struct Lamps
        {
            public bool On, Brake, Reverse, IndLeft, IndRight, Night;
            public bool Same(Lamps o) => On == o.On && Brake == o.Brake && Reverse == o.Reverse && IndLeft == o.IndLeft && IndRight == o.IndRight && Night == o.Night;
        }

        public struct RigPoint
        {
            public int Kind;          // 0 wheel, 1 steering wheel, 2 seat, 3 handlebar, 4 eye (cockpit camera), 5 speedometer, 6 rev counter
            public Vector3 Position;
            public float Radius, Width;
            public bool Front, Left;
            public int WheelMesh;
        }

        public sealed class Model
        {
            public string Name;
            public Mesh Mesh;
            public Slot[] Slots;
            public List<RigPoint> Rig = new List<RigPoint>();
            public Mesh[] Wheels;
            public Slot[][] WheelSlots;
            /// <summary>Round 5 distance versions (traffic beyond ~24 m): the body without its interior and plates,
            /// wheels with only the tyre and the rim - about 20 fewer draw calls a car.</summary>
            public Mesh FarMesh;
            public Slot[] FarSlots;
            public Mesh[] FarWheels;
            public Slot[][] FarWheelSlots;
            public Bounds Bounds => Mesh.bounds;
            /// <summary>Lamp centres (model space; from the Head and Tail parts), left = -x.</summary>
            public Vector3 HeadLeft, HeadRight, TailLeft, TailRight;
            public bool HasHeads, HasTails;
            /// <summary>Fleet colours for the Livery / Livery2 slots (taxi, bus, tow truck, delivery box).</summary>
            public Color Livery = new Color(0.95f, 0.68f, 0.08f), Livery2 = new Color(0.04f, 0.42f, 0.45f);
        }

        static readonly Dictionary<string, Model> cache = new Dictionary<string, Model>();

        /// <summary>The round 1-4 models (Bootstrap.ModelFor's fallback picks from the first four).</summary>
        public static readonly string[] Names = { "kestrel", "razor", "meridian", "haulmark", "atlas", "vexa" };
        /// <summary>Round 5: hatchback, SUV, taxi, city bus, tow truck, delivery scooter, classic convertible, electric saloon.</summary>
        public static readonly string[] Round5 = { "pipit", "bastion", "metrocab", "tidebus", "hookline", "zipp", "seabreeze", "aerin" };
        public static readonly string[] All = { "kestrel", "razor", "meridian", "haulmark", "atlas", "vexa", "pipit", "bastion", "metrocab", "tidebus", "hookline", "zipp", "seabreeze", "aerin" };

        static readonly Dictionary<string, (Color a, Color b)> liveries = new Dictionary<string, (Color, Color)>
        {
            ["metrocab"] = (new Color(0.95f, 0.68f, 0.08f), new Color(0.04f, 0.42f, 0.45f)),
            ["tidebus"] = (new Color(0.93f, 0.94f, 0.95f), new Color(0.05f, 0.36f, 0.55f)),
            ["hookline"] = (new Color(0.98f, 0.55f, 0.05f), new Color(0.15f, 0.15f, 0.16f)),
            ["zipp"] = (new Color(0.85f, 0.15f, 0.12f), new Color(0.97f, 0.97f, 0.95f)),
        };

        public static Model Load(string name)
        {
            if (cache.TryGetValue(name, out var m)) return m;
            var asset = Resources.Load<TextAsset>("Vehicles/" + name);
            if (asset == null) throw new Exception("missing vehicle " + name);
            m = new Model { Name = name };
            Parse(asset.bytes, out m.Mesh, out m.Slots, m.Rig, name);
            var wheels = new List<Mesh>();
            var wslots = new List<Slot[]>();
            for (int i = 0; ; i++)
            {
                var w = Resources.Load<TextAsset>($"Vehicles/{name}_w{i}");
                if (w == null) break;
                Parse(w.bytes, out var mesh, out var slots, null, $"{name}_w{i}");
                wheels.Add(mesh);
                wslots.Add(slots);
            }
            m.Wheels = wheels.ToArray();
            m.WheelSlots = wslots.ToArray();
            m.FarMesh = Reduce(m.Mesh, m.Slots, s => !IsInterior(s) && s != Slot.Plate && s != Slot.Mirror, out m.FarSlots);
            m.FarWheels = new Mesh[m.Wheels.Length];
            m.FarWheelSlots = new Slot[m.Wheels.Length][];
            for (int i = 0; i < m.Wheels.Length; i++)
                m.FarWheels[i] = Reduce(m.Wheels[i], m.WheelSlots[i], s => s == Slot.Tyre || s == Slot.Rim, out m.FarWheelSlots[i]);
            FindLamps(m);
            if (liveries.TryGetValue(name, out var lv)) { m.Livery = lv.a; m.Livery2 = lv.b; }
            cache[name] = m;
            return m;
        }

        public static void Parse(byte[] data, out Mesh mesh, out Slot[] slots, List<RigPoint> rig, string name)
        {
            using var r = new BinaryReader(new MemoryStream(data));
            var magic = new string(r.ReadChars(4));
            if (magic != "NGV1") throw new Exception("bad vehicle file " + name);
            int vcount = (int)r.ReadUInt32();
            int parts = (int)r.ReadUInt32();
            var subs = new List<int[]>();
            var sl = new List<Slot>();
            for (int p = 0; p < parts; p++)
            {
                sl.Add((Slot)r.ReadByte());
                int n = (int)r.ReadUInt32();
                var idx = new int[n];
                for (int i = 0; i < n; i++) idx[i] = (int)r.ReadUInt32();
                // The generator winds counter-clockwise seen from outside (right-handed);
                // Unity is left-handed with clockwise front faces, so flip x below and keep order.
                subs.Add(idx);
            }
            var pos = new Vector3[vcount];
            var nrm = new Vector3[vcount];
            var uv = new Vector2[vcount];
            // Generator: right-handed, nose +z, x to the car's left when looking from behind? No:
            // it is x right, y up, z forward (right-handed). Unity is left-handed with the same
            // axes, so mirroring x keeps left/right correct and flips the winding the right way.
            for (int i = 0; i < vcount; i++) pos[i] = new Vector3(-r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            // The generator's normals point into the body (its winding convention is reversed), so
            // mirror x like the positions and then turn them round: x keeps its sign, y and z flip.
            for (int i = 0; i < vcount; i++) { float nx = r.ReadSingle(), ny = r.ReadSingle(), nz = r.ReadSingle(); nrm[i] = new Vector3(nx, -ny, -nz); }
            for (int i = 0; i < vcount; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            mesh = new Mesh { name = name, indexFormat = vcount > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.vertices = pos;
            mesh.normals = nrm;
            mesh.uv = uv;
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            slots = sl.ToArray();
            if (rig == null || r.BaseStream.Position >= r.BaseStream.Length) return;
            int count = (int)r.ReadUInt32();
            for (int i = 0; i < count; i++)
            {
                int kind = r.ReadByte();
                var p = new Vector3(-r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                float rad = r.ReadSingle(), wid = r.ReadSingle();
                int flags = r.ReadByte();
                rig.Add(new RigPoint
                {
                    Kind = kind, Position = p, Radius = rad, Width = wid,
                    Front = (flags & 1) != 0,
                    // The generator's "left" flag was for -x; after the mirror that is +x... the
                    // side is simply the sign of x now.
                    Left = p.x < 0,
                    WheelMesh = (flags >> 2) & 7,
                });
            }
        }

        /// <summary>A copy of the mesh keeping only the sub-meshes whose slot passes (same vertices).</summary>
        static Mesh Reduce(Mesh src, Slot[] slots, System.Func<Slot, bool> keep, out Slot[] kept)
        {
            var subs = new List<int>();
            for (int s = 0; s < slots.Length; s++) if (keep(slots[s])) subs.Add(s);
            kept = new Slot[subs.Count];
            var mesh = new Mesh { name = src.name + " (far)", indexFormat = src.indexFormat };
            mesh.vertices = src.vertices;
            mesh.normals = src.normals;
            mesh.uv = src.uv;
            mesh.subMeshCount = subs.Count;
            for (int k = 0; k < subs.Count; k++) { kept[k] = slots[subs[k]]; mesh.SetTriangles(src.GetTriangles(subs[k]), k); }
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>Averages the Head and Tail parts' vertices on each side: where the glow sprites and beams go.</summary>
        static void FindLamps(Model m)
        {
            var verts = m.Mesh.vertices;
            for (int s = 0; s < m.Slots.Length; s++)
            {
                if (m.Slots[s] != Slot.Head && m.Slots[s] != Slot.Tail) continue;
                var idx = m.Mesh.GetIndices(s);
                Vector3 l = Vector3.zero, r = Vector3.zero;
                int nl = 0, nr = 0;
                foreach (var i in idx)
                {
                    var v = verts[i];
                    if (v.x < 0) { l += v; nl++; } else { r += v; nr++; }
                }
                if (nl == 0 && nr == 0) continue;
                // A bike's single lamp sits on the centre line: use it for both sides.
                if (nl == 0) l = r / nr; else l /= nl;
                if (nr == 0) r = l; else r /= nr;
                if (m.Slots[s] == Slot.Head) { m.HeadLeft = l; m.HeadRight = r; m.HasHeads = true; }
                else { m.TailLeft = l; m.TailRight = r; m.HasTails = true; }
            }
            var b = m.Mesh.bounds;
            if (!m.HasHeads) { m.HeadLeft = new Vector3(b.min.x * 0.7f, b.center.y, b.max.z); m.HeadRight = new Vector3(b.max.x * 0.7f, b.center.y, b.max.z); }
            if (!m.HasTails) { m.TailLeft = new Vector3(b.min.x * 0.7f, b.center.y + b.extents.y * 0.2f, b.min.z); m.TailRight = new Vector3(b.max.x * 0.7f, b.center.y + b.extents.y * 0.2f, b.min.z); }
        }

        /// <summary>The materials for a model's slots; paint is the car's own colour. Cracked lamps stay dark.</summary>
        public static Material[] Materials(Slot[] slots, Material paint, bool lightsOn = false, bool braking = false, bool brokenHead = false, bool brokenTail = false, Material rim = null)
        {
            var mats = new Material[slots.Length];
            Fill(mats, slots, paint, new Lamps { On = lightsOn, Brake = braking }, brokenHead, brokenTail, rim, null, false);
            return mats;
        }

        /// <summary>Fills `mats` in place (no allocation): lamps per their state, liveries per the model, and with
        /// `scenery` opaque glass (parked copies baked into the city).</summary>
        public static void Fill(Material[] mats, Slot[] slots, Material paint, Lamps l, bool brokenHead, bool brokenTail, Material rim, Model model, bool scenery)
        {
            for (int i = 0; i < slots.Length && i < mats.Length; i++)
            {
                var s = slots[i];
                if (s == Slot.Head && brokenHead) mats[i] = l.On ? Mats.Glow("v.head.cracked.on", new Color(0.35f, 0.34f, 0.3f), new Color(0.7f, 0.6f, 0.45f), 0.3f) : Mats.Lit("v.head.cracked", new Color(0.22f, 0.22f, 0.22f), 0.25f);
                else if (s == Slot.Tail && brokenTail) mats[i] = Mats.Lit("v.tail.cracked", new Color(0.18f, 0.02f, 0.02f), 0.25f);
                else if (s == Slot.Rim && rim != null) mats[i] = rim;
                else if (s == Slot.Glass && scenery) mats[i] = Mats.Lit("v.glass.opaque", new Color(0.04f, 0.05f, 0.07f), 0.96f, 0.1f);
                else if ((s == Slot.Livery || s == Slot.Livery2) && model != null)
                {
                    var c = s == Slot.Livery ? model.Livery : model.Livery2;
                    mats[i] = Mats.Lit($"v.livery.{model.Name}.{(int)s}", c, 0.8f, 0.05f);
                }
                else mats[i] = SlotMaterial(s, paint, l);
            }
        }

        /// <summary>Aftermarket rims: the colour, and a finish per style (the spoke shape stays the model's own).</summary>
        public static Material RimMaterial(NeonCore.RimSetup setup)
        {
            uint hex = NeonCore.RimColors.Hex[Mathf.Clamp(setup.Color, 0, NeonCore.RimColors.Hex.Length - 1)];
            var c = new Color(((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f);
            float smooth, metal;
            switch (setup.Style)
            {
                case NeonCore.RimStyle.Stock: smooth = 0.45f; metal = 0.3f; break;
                case NeonCore.RimStyle.Mesh: smooth = 0.75f; metal = 0.85f; break;
                case NeonCore.RimStyle.DeepDish: smooth = 0.95f; metal = 1f; break;
                case NeonCore.RimStyle.Wire: smooth = 0.92f; metal = 1f; break;
                case NeonCore.RimStyle.Turbofan: smooth = 0.6f; metal = 0.6f; break;
                default: smooth = 0.82f; metal = 0.9f; break;
            }
            return Mats.Lit($"v.rim.{setup.Style}.{setup.Color}", c, smooth, metal);
        }

        public static Material SlotMaterial(Slot s, Material paint, bool lightsOn, bool braking) => SlotMaterial(s, paint, new Lamps { On = lightsOn, Brake = braking });

        /// <summary>Round 5 lamps: projector heads, LED daytime strips (always on, brighter at night), tail lamps with a
        /// brake level well above them, reverse lamps, amber indicators per side, gauges lit at night.</summary>
        public static Material SlotMaterial(Slot s, Material paint, Lamps l)
        {
            bool lightsOn = l.On, braking = l.Brake;
            switch (s)
            {
                case Slot.Paint: return paint;
                case Slot.Glass: return Mats.Clear("v.glass", new Color(0.05f, 0.065f, 0.08f, 0.42f), 0.97f, 0.1f);
                case Slot.Trim: return Mats.Lit("v.trim", new Color(0.03f, 0.03f, 0.035f), 0.35f);
                case Slot.Chrome: return Mats.Lit("v.chrome", new Color(0.85f, 0.86f, 0.88f), 0.92f, 1f);
                case Slot.Head:
                    return lightsOn ? Mats.Glow("v.head.on", new Color(0.95f, 0.95f, 0.9f), new Color(4f, 3.9f, 3.4f), 0.9f)
                                    : Mats.Glow("v.head.off", new Color(0.8f, 0.82f, 0.85f), new Color(0.15f, 0.15f, 0.15f), 0.95f);
                case Slot.Tail:
                    return braking ? Mats.Glow("v.tail.brake", new Color(0.6f, 0.02f, 0.02f), new Color(7f, 0.2f, 0.12f), 0.9f)
                         : lightsOn ? Mats.Glow("v.tail.on", new Color(0.5f, 0.02f, 0.02f), new Color(1.5f, 0.05f, 0.03f), 0.9f)
                                    : Mats.Glow("v.tail.off", new Color(0.45f, 0.02f, 0.03f), new Color(0.1f, 0.0f, 0.0f), 0.9f);
                case Slot.Well: return Mats.Lit("v.well", new Color(0.015f, 0.015f, 0.015f), 0.1f);
                case Slot.Tyre: return Mats.Lit("v.tyre", new Color(0.035f, 0.035f, 0.038f), 0.22f);
                case Slot.Rim: return Mats.Lit("v.rim", new Color(0.62f, 0.63f, 0.66f), 0.8f, 0.9f);
                case Slot.Disc: return Mats.Lit("v.disc", new Color(0.4f, 0.4f, 0.41f), 0.6f, 0.9f);
                case Slot.Caliper: return Mats.Lit("v.caliper", new Color(0.75f, 0.08f, 0.05f), 0.7f, 0.2f);
                case Slot.Carbon: return Mats.Lit("v.carbon", new Color(0.05f, 0.05f, 0.055f), 0.75f, 0.2f);
                case Slot.Seat: return Mats.Lit("v.seat", new Color(0.09f, 0.07f, 0.06f), 0.35f);
                case Slot.Plate: return Mats.Lit("v.plate", new Color(0.88f, 0.88f, 0.84f), 0.5f);
                case Slot.Dash: return Mats.Lit("v.dash", new Color(0.06f, 0.06f, 0.065f), 0.25f);
                case Slot.Gauge:
                    return lightsOn || l.Night ? Mats.Glow("v.gauge.on", new Color(0.03f, 0.05f, 0.06f), new Color(0.12f, 0.4f, 0.65f), 0.9f)
                                               : Mats.Glow("v.gauge.day", new Color(0.03f, 0.04f, 0.05f), new Color(0.015f, 0.045f, 0.07f), 0.9f);
                case Slot.Stitch: return Mats.Lit("v.stitch", new Color(0.72f, 0.58f, 0.4f), 0.3f);
                case Slot.Livery: return Mats.Lit("v.livery", new Color(0.95f, 0.68f, 0.08f), 0.8f, 0.05f);
                case Slot.Livery2: return Mats.Lit("v.livery2", new Color(0.04f, 0.42f, 0.45f), 0.8f, 0.05f);
                case Slot.Drl:
                    return lightsOn ? Mats.Glow("v.drl.night", new Color(0.9f, 0.95f, 1f), new Color(3.2f, 3.5f, 4f), 0.9f)
                                    : Mats.Glow("v.drl.day", new Color(0.9f, 0.95f, 1f), new Color(2.2f, 2.4f, 2.8f), 0.9f);
                case Slot.Reverse:
                    return l.Reverse ? Mats.Glow("v.rev.on", new Color(0.95f, 0.95f, 0.95f), new Color(4f, 4f, 3.8f), 0.9f)
                                     : Mats.Glow("v.rev.off", new Color(0.8f, 0.8f, 0.82f), new Color(0.04f, 0.04f, 0.04f), 0.95f);
                case Slot.Indicator: return Amber(l.IndLeft);
                case Slot.IndicatorR: return Amber(l.IndRight);
                case Slot.Sign:
                    return lightsOn || l.Night ? Mats.Glow("v.sign.on", new Color(1f, 0.85f, 0.45f), new Color(2.6f, 1.9f, 0.7f), 0.8f)
                                               : Mats.Glow("v.sign.day", new Color(1f, 0.85f, 0.45f), new Color(0.6f, 0.42f, 0.15f), 0.8f);
                case Slot.Mirror: return Mats.Lit("v.mirror", new Color(0.55f, 0.58f, 0.62f), 0.98f, 1f);
                default: return Amber(false);
            }
        }

        static Material Amber(bool on) => on ? Mats.Glow("v.ind.on", new Color(1f, 0.55f, 0.05f), new Color(6f, 2.6f, 0.2f), 0.9f)
                                             : Mats.Glow("v.ind.off", new Color(0.9f, 0.5f, 0.05f), new Color(0.15f, 0.07f, 0f), 0.9f);
    }
}
