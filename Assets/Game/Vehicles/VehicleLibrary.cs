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
        public enum Slot { Paint, Glass, Trim, Chrome, Head, Tail, Well, Tyre, Rim, Disc, Caliper, Carbon, Seat, Plate, Indicator }

        public struct RigPoint
        {
            public int Kind;          // 0 wheel, 1 steering wheel, 2 seat, 3 handlebar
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
            public Bounds Bounds => Mesh.bounds;
        }

        static readonly Dictionary<string, Model> cache = new Dictionary<string, Model>();

        public static readonly string[] Names = { "kestrel", "razor", "meridian", "haulmark", "atlas", "vexa" };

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

        /// <summary>The materials for a model's slots; paint is the car's own colour.</summary>
        public static Material[] Materials(Slot[] slots, Material paint, bool lightsOn = false, bool braking = false)
        {
            var mats = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++) mats[i] = SlotMaterial(slots[i], paint, lightsOn, braking);
            return mats;
        }

        public static Material SlotMaterial(Slot s, Material paint, bool lightsOn, bool braking)
        {
            switch (s)
            {
                case Slot.Paint: return paint;
                case Slot.Glass: return Mats.Lit("v.glass", new Color(0.04f, 0.05f, 0.07f), 0.96f, 0.1f);
                case Slot.Trim: return Mats.Lit("v.trim", new Color(0.03f, 0.03f, 0.035f), 0.35f);
                case Slot.Chrome: return Mats.Lit("v.chrome", new Color(0.85f, 0.86f, 0.88f), 0.92f, 1f);
                case Slot.Head:
                    return lightsOn ? Mats.Glow("v.head.on", new Color(0.95f, 0.95f, 0.9f), new Color(4f, 3.9f, 3.4f), 0.9f)
                                    : Mats.Glow("v.head.off", new Color(0.8f, 0.82f, 0.85f), new Color(0.15f, 0.15f, 0.15f), 0.95f);
                case Slot.Tail:
                    return braking ? Mats.Glow("v.tail.brake", new Color(0.6f, 0.02f, 0.02f), new Color(5f, 0.15f, 0.1f), 0.9f)
                         : lightsOn ? Mats.Glow("v.tail.on", new Color(0.5f, 0.02f, 0.02f), new Color(1.6f, 0.05f, 0.03f), 0.9f)
                                    : Mats.Glow("v.tail.off", new Color(0.45f, 0.02f, 0.03f), new Color(0.12f, 0.0f, 0.0f), 0.9f);
                case Slot.Well: return Mats.Lit("v.well", new Color(0.015f, 0.015f, 0.015f), 0.1f);
                case Slot.Tyre: return Mats.Lit("v.tyre", new Color(0.035f, 0.035f, 0.038f), 0.22f);
                case Slot.Rim: return Mats.Lit("v.rim", new Color(0.62f, 0.63f, 0.66f), 0.8f, 0.9f);
                case Slot.Disc: return Mats.Lit("v.disc", new Color(0.4f, 0.4f, 0.41f), 0.6f, 0.9f);
                case Slot.Caliper: return Mats.Lit("v.caliper", new Color(0.75f, 0.08f, 0.05f), 0.7f, 0.2f);
                case Slot.Carbon: return Mats.Lit("v.carbon", new Color(0.05f, 0.05f, 0.055f), 0.75f, 0.2f);
                case Slot.Seat: return Mats.Lit("v.seat", new Color(0.09f, 0.07f, 0.06f), 0.35f);
                case Slot.Plate: return Mats.Lit("v.plate", new Color(0.88f, 0.88f, 0.84f), 0.5f);
                default: return Mats.Glow("v.ind", new Color(0.9f, 0.5f, 0.05f), new Color(0.2f, 0.1f, 0f), 0.9f);
            }
        }
    }
}
