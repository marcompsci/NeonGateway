using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: an aircraft on screen - the body from Tools/vehicles/round9.py (Resources/Vehicles/&lt;name&gt;.bytes, atlas
    /// merged like the cars), its propeller / rotors (rig kind 7, `_r&lt;i&gt;` parts) spinning with the power, the retractable
    /// gear (`_gear`, kind 8) folding away, nav lights (the SIGN / TAIL lamps) blinking, and the wreck state: smoke from the
    /// fuselage, the paint scorched dark, the rotors stopped and a few pieces lying about (no explosion).
    /// </summary>
    public sealed class AircraftView
    {
        public readonly GameObject Root;
        public readonly VehicleID Id;
        public readonly string ModelName;
        readonly Transform body;
        readonly Material paint;
        readonly Material[] mats;
        readonly MeshRenderer renderer;
        readonly List<(Transform t, int axis, float radius)> rotors = new List<(Transform, int, float)>();
        Transform gear;
        float spin, gearShown = 1f, blink;
        readonly Vector3 seat, eye;
        readonly float gearHeight;
        public bool Wrecked { get; private set; }
        FxParticles smoke;
        readonly List<GameObject> debris = new List<GameObject>();
        float smokeClock;

        static readonly Dictionary<string, (Mesh m, VehicleLibrary.Slot[] s)> parts = new Dictionary<string, (Mesh, VehicleLibrary.Slot[])>();

        public float Length { get; }
        public Vector3 Position => Root.transform.position;
        public Vector3 SeatWorld => body.TransformPoint(seat);
        public Vector3 EyeWorld => body.TransformPoint(eye);
        public Quaternion Rotation => body.rotation;
        public bool GearShown => gearShown > 0.5f;
        public float RotorSpin => spin;

        public AircraftView(VehicleID id, Transform parent)
        {
            Id = id;
            ModelName = Round9Fleet.Model(id);
            var model = VehicleLibrary.Load(ModelName);
            gearHeight = (float)FlightSpec.Of(id).GearHeight;
            Root = new GameObject("Aircraft " + ModelName);
            Root.transform.SetParent(parent, false);
            body = new GameObject("Body").transform;
            body.SetParent(Root.transform, false);
            body.gameObject.AddComponent<MeshFilter>().sharedMesh = model.Mesh;
            renderer = body.gameObject.AddComponent<MeshRenderer>();
            var p = Round9Fleet.Paint(id);
            var colour = new Color(((p.hex >> 16) & 0xFF) / 255f, ((p.hex >> 8) & 0xFF) / 255f, (p.hex & 0xFF) / 255f);
            paint = Mats.Paint(colour, p.smooth, p.metal);
            mats = new Material[model.Slots.Length];
            VehicleLibrary.Fill(mats, model.Slots, paint, new VehicleLibrary.Lamps { On = true }, false, false, null, model, false);
            renderer.sharedMaterials = mats;
            Length = model.Bounds.size.z;
            foreach (var r in model.Rig)
            {
                if (r.Kind == 2) seat = r.Position;
                if (r.Kind == 4) eye = r.Position;
                if (r.Kind == 7)
                {
                    int idx = r.WheelMesh;
                    var t = AddPart(ModelName + "_r" + idx, r.Position, model);
                    if (t != null) rotors.Add((t, Mathf.RoundToInt(r.Width), r.Radius));
                }
                if (r.Kind == 8) gear = AddPart(ModelName + "_gear", r.Position, model);
            }
            if (eye == Vector3.zero) eye = seat + new Vector3(0f, 0.7f, 0f);
        }

        Transform AddPart(string name, Vector3 at, VehicleLibrary.Model model)
        {
            if (!parts.TryGetValue(name, out var pm))
            {
                var asset = Resources.Load<TextAsset>("Vehicles/" + name);
                Mesh mesh = null; VehicleLibrary.Slot[] slots = null;
                if (asset != null) VehicleLibrary.Parse(asset.bytes, out mesh, out slots, null, name);
                parts[name] = pm = (mesh, slots);
            }
            if (pm.m == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(body, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = pm.m;
            var mr = go.AddComponent<MeshRenderer>();
            var pmats = new Material[pm.s.Length];
            VehicleLibrary.Fill(pmats, pm.s, paint, default, false, false, null, model, false);
            mr.sharedMaterials = pmats;
            return go.transform;
        }

        /// <summary>From the flight state (metres). `power` 0..1 spins the rotors (they wind down when it drops).</summary>
        public void Pose(Flight f, float power, float dt)
        {
            var pos = new Vector3((float)f.Position.X, (float)(f.Position.Y - gearHeight), (float)f.Position.Z);
            var rot = Quaternion.Euler(-(float)(f.Pitch * Mathf.Rad2Deg), Units.Yaw(f.Heading), -(float)(f.Roll * Mathf.Rad2Deg));
            Root.transform.SetPositionAndRotation(pos, rot);
            Animate(f.GearDown || !f.Spec.RetractableGear, f.Crashed ? 0f : power, dt);
        }

        /// <summary>Parked (no flight running): on the ground at `at`, facing `yaw` degrees.</summary>
        public void Park(Vector3 at, float yaw, float dt)
        {
            Root.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            Animate(true, 0f, dt);
        }

        void Animate(bool gearDown, float power, float dt)
        {
            float rate = Mathf.Lerp(0f, Id.IsHelicopter() ? 1500f : 2600f, power);
            spin = Mathf.MoveTowards(spin, rate, dt * (Wrecked ? 900f : 500f));
            foreach (var (t, axis, _) in rotors)
            {
                float a = spin * dt;
                var r = axis == 1 ? Quaternion.Euler(0f, a, 0f) : axis == 2 ? Quaternion.Euler(a * 1.6f, 0f, 0f) : Quaternion.Euler(0f, 0f, a);
                t.localRotation *= r;
            }
            if (gear != null)
            {
                gearShown = Mathf.MoveTowards(gearShown, gearDown ? 1f : 0f, dt * 0.8f);
                gear.localScale = new Vector3(1f, Mathf.Max(0.05f, gearShown), 1f);
                gear.gameObject.SetActive(gearShown > 0.06f);
            }
            if (smoke != null)
            {
                smokeClock += dt;
                if (smokeClock > 0.08f && Wrecked)
                {
                    smokeClock = 0f;
                    var at = body.TransformPoint(new Vector3(0f, 1.2f, 0.2f));
                    smoke.Emit(at, new Vector3(Random.Range(-0.4f, 0.4f), 2.6f, Random.Range(-0.4f, 0.4f)), 5f, 1.2f, 7f, new Color(0.12f, 0.12f, 0.13f, 0.75f));
                }
                if (Camera.main != null) smoke.Tick(dt, Camera.main);
            }
        }

        /// <summary>A crash: smoke, scorched paint, rotors stop, a few pieces thrown around. No explosion.</summary>
        public void Wreck()
        {
            if (Wrecked) return;
            Wrecked = true;
            paint.SetColor("_BaseColor", Color.Lerp(paint.GetColor("_BaseColor"), new Color(0.06f, 0.06f, 0.06f), 0.75f));
            smoke ??= new FxParticles(Root.transform.parent, "WreckSmoke", 90, Mats.Fx("fx.wrecksmoke", new Color(1f, 1f, 1f, 1f), Textures.SoftDot(), 5), -0.4f, 0.6f, false);
            foreach (var (t, axis, radius) in rotors)
            {
                // Rotor blades break off: the hub stays, a couple of pieces lie nearby.
                t.localScale = new Vector3(0.35f, 1f, 0.35f);
            }
            var rng = new System.Random(ModelName.Length * 31 + (int)Id);
            for (int i = 0; i < 6; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Kill(go.GetComponent<Collider>());
                go.name = "Debris";
                go.transform.SetParent(Root.transform.parent, false);
                float r = 3f + (float)rng.NextDouble() * Length * 0.6f;
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                go.transform.position = Root.transform.position + new Vector3(Mathf.Cos(a) * r, 0.1f, Mathf.Sin(a) * r);
                go.transform.rotation = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, 0f);
                go.transform.localScale = new Vector3(0.3f + (float)rng.NextDouble() * 0.8f, 0.05f, 0.2f + (float)rng.NextDouble() * 0.6f);
                go.GetComponent<MeshRenderer>().sharedMaterial = i % 2 == 0 ? paint : Mats.Lit("v.debris", new Color(0.08f, 0.08f, 0.09f), 0.3f);
                debris.Add(go);
            }
        }

        public void SetVisible(bool on) { if (Root.activeSelf != on) Root.SetActive(on); }

        public void Destroy()
        {
            foreach (var d in debris) if (d != null) Kill(d);
            debris.Clear();
            Kill(Root);
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}
