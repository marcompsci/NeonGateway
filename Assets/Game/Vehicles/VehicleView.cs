using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// One vehicle on screen: the body, four (or six, or two) wheels that spin with the road
    /// speed and steer, brake and head lights. Driven from the sim each frame through Pose().
    ///
    /// Round 4 (motion): the body rides on damped springs - it squats under acceleration, dives
    /// under braking and rolls in corners with a little overshoot as the weight settles, softer and
    /// slower on the van and the truck; front wheels turn to the angle the car is really turning
    /// (Ackermann: the inner wheel more); driven wheels spin up on a hard launch and lock under hard
    /// braking; a bike leans at the angle its speed and turn rate need (and rests on its stand when
    /// parked). The driver's door can open on its front hinge and the steering wheel turns with the
    /// steering (both cut out of the body mesh the first time they are needed), and the view tells
    /// a driver or rider where the wheel, grips, pegs and seat are.
    /// </summary>
    public sealed class VehicleView
    {
        public readonly GameObject Root;
        readonly Transform body;
        readonly MeshRenderer bodyRenderer;
        readonly List<(Transform t, VehicleLibrary.RigPoint p)> wheels = new List<(Transform, VehicleLibrary.RigPoint)>();
        readonly List<(MeshRenderer r, VehicleLibrary.Slot[] slots)> wheelRenderers = new List<(MeshRenderer, VehicleLibrary.Slot[])>();
        readonly MeshFilter bodyFilter;
        readonly VehicleLibrary.Model model;
        readonly Material paint;
        float spinF, spinR, roll, pitch, rollV, pitchV, heave, heaveV, lastSpeed, lastYaw, lonA, latA, yawRate, steerVis, lean, leanV;
        float throttleIn, brakeIn, speedNow;
        bool lights, brake, posed;
        Vector3 lastPos;
        public Vector3 Seat { get; private set; }
        public Vector3 SteeringWheel { get; private set; }
        /// <summary>Bike handlebar centre (model space) and half width.</summary>
        public Vector3 Handlebar { get; private set; }
        float handlebarHalf = 0.3f, wheelRadiusRig = 0.17f;
        readonly float wheelbase, springHz, springZeta, pitchGain, rollGain;
        public bool IsBike => model.Name == "vexa";
        public float Length => model.Bounds.size.z;

        public readonly string ModelName;

        public VehicleView(string modelName, Color colour, Transform parent)
        {
            ModelName = modelName;
            model = VehicleLibrary.Load(modelName);
            Root = new GameObject("Vehicle " + modelName);
            Root.transform.SetParent(parent, false);
            body = new GameObject("Body").transform;
            body.SetParent(Root.transform, false);
            bodyFilter = body.gameObject.AddComponent<MeshFilter>();
            bodyFilter.sharedMesh = model.Mesh;
            bodyRenderer = body.gameObject.AddComponent<MeshRenderer>();
            paint = Mats.Paint(colour);
            bodyRenderer.sharedMaterials = VehicleLibrary.Materials(model.Slots, paint);
            float zf = float.MinValue, zr = float.MaxValue;
            foreach (var p in model.Rig)
            {
                if (p.Kind == 1) { SteeringWheel = p.Position; wheelRadiusRig = p.Radius > 0.05f ? p.Radius : 0.17f; hasWheelRig = true; }
                if (p.Kind == 2) Seat = p.Position;
                if (p.Kind == 3) { bike = true; Handlebar = p.Position; handlebarHalf = p.Radius > 0.05f ? p.Radius : 0.3f; }
                if (p.Kind == 0) { zf = Mathf.Max(zf, p.Position.z); zr = Mathf.Min(zr, p.Position.z); }
                if (p.Kind != 0 || model.Wheels.Length == 0) continue;
                int wi = Mathf.Min(p.WheelMesh, model.Wheels.Length - 1);
                var pivot = new GameObject(p.Front ? "WheelF" : "WheelR").transform;
                pivot.SetParent(Root.transform, false);
                pivot.localPosition = p.Position;
                var spinner = new GameObject("Spin").transform;
                spinner.SetParent(pivot, false);
                // The wheel mesh's outer face is +x after loading (generator -x mirrored); the left
                // wheels are mirrored so their face points outward too.
                if (p.Position.x > 0) spinner.localScale = new Vector3(-1, 1, 1);
                spinner.gameObject.AddComponent<MeshFilter>().sharedMesh = model.Wheels[wi];
                var r = spinner.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterials = VehicleLibrary.Materials(model.WheelSlots[wi], paint);
                wheelRenderers.Add((r, model.WheelSlots[wi]));
                wheels.Add((pivot, p));
            }
            // The rig's seat point is the cushion top; a seated driver's hip joint sits lower in the
            // bucket (and the body is taller than the cabin allows otherwise), so drop it in cars.
            // Port Aurora drives on the right with the wheel on the left (the sim lets the driver out
            // on the left): the models carry it on the right, so the wheel moves across (the dash
            // and both seats are symmetric) and the driver sits on the left.
            baseMesh = model.Mesh;
            if (!bike && hasWheelRig && SteeringWheel.x > 0.05f)
            {
                baseMesh = LeftHandDrive(model, SteeringWheel);
                SteeringWheel = new Vector3(-SteeringWheel.x, SteeringWheel.y, SteeringWheel.z);
                Seat = new Vector3(-Seat.x, Seat.y, Seat.z);
                bodyFilter.sharedMesh = baseMesh;
            }
            seatRig = Seat;
            if (!bike) Seat += Vector3.down * 0.2f;
            wheelbase = zf > zr ? zf - zr : 2.6f;
            // Springs: sports cars stiff and quick, the saloon softer, the SUV and the van softest.
            switch (modelName)
            {
                case "razor": case "kestrel": springHz = 1.9f; springZeta = 0.55f; pitchGain = 0.2f; rollGain = 0.32f; break;
                case "meridian": springHz = 1.5f; springZeta = 0.45f; pitchGain = 0.3f; rollGain = 0.48f; break;
                case "haulmark": springHz = 1.25f; springZeta = 0.42f; pitchGain = 0.36f; rollGain = 0.7f; break;
                case "atlas": springHz = 1.05f; springZeta = 0.38f; pitchGain = 0.42f; rollGain = 0.85f; break;
                default: springHz = 1.6f; springZeta = 0.5f; pitchGain = 0.28f; rollGain = 0.45f; break;
            }
        }

        bool bike, hasWheelRig;
        Vector3 seatRig;
        Mesh baseMesh;
        static readonly Dictionary<string, Mesh> lhd = new Dictionary<string, Mesh>();

        /// <summary>The body with its steering wheel moved to the left side (shared per model).</summary>
        static Mesh LeftHandDrive(VehicleLibrary.Model m, Vector3 sw)
        {
            if (lhd.TryGetValue(m.Name, out var mesh)) return mesh;
            mesh = Object.Instantiate(m.Mesh);
            mesh.name = m.Mesh.name + " (lhd)";
            var v = mesh.vertices;
            var moved = new bool[v.Length];
            for (int k = 0; k < mesh.subMeshCount; k++)
            {
                if (m.Slots[k] != VehicleLibrary.Slot.Trim) continue;
                var idx = mesh.GetTriangles(k);
                for (int t = 0; t < idx.Length; t += 3)
                {
                    int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                    if ((v[a] - sw).sqrMagnitude < 0.04f && (v[b] - sw).sqrMagnitude < 0.04f && (v[c] - sw).sqrMagnitude < 0.04f)
                    { moved[a] = moved[b] = moved[c] = true; }
                }
            }
            var dx = new Vector3(-2f * sw.x, 0f, 0f);
            for (int i = 0; i < v.Length; i++) if (moved[i]) v[i] += dx;
            mesh.vertices = v;
            mesh.RecalculateBounds();
            lhd[m.Name] = mesh;
            return mesh;
        }

        public void SetColour(Color c) => paint.SetColor("_BaseColor", c);

        /// <summary>Colour plus clear-coat: gloss, metallic flake or matte.</summary>
        public void SetPaint(Color c, float smoothness, float metallic)
        {
            paint.SetColor("_BaseColor", c);
            paint.SetFloat("_Smoothness", smoothness);
            paint.SetFloat("_Metallic", metallic);
        }

        // MARK: Harbor Patrol lightbar

        Transform lightbar;
        MeshRenderer barRed, barBlue;
        Light flash;
        bool sirenWas;
        float sirenClock;

        /// <summary>A roof lightbar (red left, blue right) and a door stripe: recognisably Harbor Patrol.</summary>
        public void AddPoliceKit()
        {
            if (lightbar != null) return;
            var b = model.Bounds;
            lightbar = new GameObject("Lightbar").transform;
            lightbar.SetParent(body, false);
            float roofZ = b.center.z - b.size.z * 0.05f;
            lightbar.localPosition = new Vector3(0, b.max.y + 0.04f, roofZ);
            var mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Transform Part(string name, Vector3 pos, Vector3 scale, Material m, Transform parent, out MeshRenderer r)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = pos;
                go.transform.localScale = scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return go.transform;
            }
            float w = Mathf.Min(1.3f, b.size.x * 0.62f);
            Part("Base", new Vector3(0, 0.03f, 0), new Vector3(w + 0.06f, 0.06f, 0.3f), Mats.Lit("v.police.base", new Color(0.05f, 0.05f, 0.06f), 0.5f), lightbar, out _);
            Part("Red", new Vector3(-w * 0.27f, 0.1f, 0), new Vector3(w * 0.46f, 0.1f, 0.24f), RedOff, lightbar, out barRed);
            Part("Blue", new Vector3(w * 0.27f, 0.1f, 0), new Vector3(w * 0.46f, 0.1f, 0.24f), BlueOff, lightbar, out barBlue);
            // Door stripes, both sides.
            var stripe = Mats.Lit("v.police.stripe", new Color(0.05f, 0.14f, 0.45f), 0.7f, 0.1f);
            float y = b.center.y - b.size.y * 0.05f;
            Part("StripeL", new Vector3(b.min.x - 0.005f, y, b.center.z), new Vector3(0.02f, 0.14f, b.size.z * 0.62f), stripe, body, out _);
            Part("StripeR", new Vector3(b.max.x + 0.005f, y, b.center.z), new Vector3(0.02f, 0.14f, b.size.z * 0.62f), stripe, body, out _);
            var lightGo = new GameObject("Flash");
            lightGo.transform.SetParent(lightbar, false);
            lightGo.transform.localPosition = new Vector3(0, 0.5f, 0);
            flash = lightGo.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 14f;
            flash.intensity = 0;
            flash.shadows = LightShadows.None;
            flash.enabled = false;
        }

        static Material RedOn => Mats.Glow("v.police.red.on", new Color(1f, 0.1f, 0.1f), new Color(9f, 0.4f, 0.3f), 0.9f);
        static Material RedOff => Mats.Glow("v.police.red.off", new Color(0.45f, 0.04f, 0.05f), new Color(0.1f, 0f, 0f), 0.9f);
        static Material BlueOn => Mats.Glow("v.police.blue.on", new Color(0.1f, 0.25f, 1f), new Color(0.4f, 1.2f, 9f), 0.9f);
        static Material BlueOff => Mats.Glow("v.police.blue.off", new Color(0.04f, 0.08f, 0.4f), new Color(0f, 0f, 0.1f), 0.9f);

        /// <summary>Flashes red / blue while chasing; the point light only at night (it's costly and invisible by day).</summary>
        public void SetSiren(bool on, bool night, float dt)
        {
            if (lightbar == null) return;
            if (!on)
            {
                if (sirenWas) { barRed.sharedMaterial = RedOff; barBlue.sharedMaterial = BlueOff; flash.enabled = false; sirenWas = false; }
                return;
            }
            sirenWas = true;
            sirenClock += dt;
            // Double-flash pattern: red red, blue blue.
            float cycle = sirenClock % 0.8f;
            bool red = cycle < 0.4f;
            bool lit = (cycle % 0.4f) < 0.12f || ((cycle % 0.4f) > 0.2f && (cycle % 0.4f) < 0.32f);
            barRed.sharedMaterial = red && lit ? RedOn : RedOff;
            barBlue.sharedMaterial = !red && lit ? BlueOn : BlueOff;
            flash.enabled = night;
            if (night)
            {
                flash.color = red ? new Color(1f, 0.15f, 0.12f) : new Color(0.15f, 0.3f, 1f);
                flash.intensity = lit ? 6f : 0.6f;
            }
        }

        public bool IsPolice => lightbar != null;

        public void SetVisible(bool on)
        {
            if (Root.activeSelf != on) Root.SetActive(on);
        }

        void SetLights(bool on, bool braking)
        {
            if (ghost != null || on == lights && braking == brake) return;
            lights = on; brake = braking;
            RefreshBody();
        }

        void RefreshBody()
        {
            bool head = (broken & (DamageState.Lamp.HeadLeft | DamageState.Lamp.HeadRight)) != 0;
            bool tail = (broken & (DamageState.Lamp.TailLeft | DamageState.Lamp.TailRight)) != 0;
            bodyRenderer.sharedMaterials = VehicleLibrary.Materials(model.Slots, paint, lights, brake, head, tail);
            if (doorRenderer != null) doorRenderer.sharedMaterials = bodyRenderer.sharedMaterials;
            if (swRenderer != null) swRenderer.sharedMaterials = bodyRenderer.sharedMaterials;
        }

        public bool LightsOn => lights;
        public bool Braking => brake;

        // MARK: Lamps, wheels and body points (glows, beams, skid marks, smoke)

        public VehicleLibrary.Model Model => model;
        public DamageState.Lamp BrokenLamps => broken;
        public Vector3 HeadLeftWorld => body.TransformPoint(model.HeadLeft);
        public Vector3 HeadRightWorld => body.TransformPoint(model.HeadRight);
        public Vector3 TailLeftWorld => body.TransformPoint(model.TailLeft);
        public Vector3 TailRightWorld => body.TransformPoint(model.TailRight);
        /// <summary>Over the engine (hood smoke) and under the middle (sparks).</summary>
        public Vector3 HoodWorld => body.TransformPoint(new Vector3(0, model.Bounds.max.y * 0.75f, model.Bounds.center.z + model.Bounds.extents.z * 0.6f));
        public Vector3 UnderWorld => body.TransformPoint(new Vector3(0, 0.12f, model.Bounds.center.z));
        public int WheelCount => wheels.Count;
        public bool WheelIsFront(int i) => wheels[i].p.Front;
        /// <summary>Where wheel i touches the road (world).</summary>
        public Vector3 WheelContact(int i) => Root.transform.TransformPoint(wheels[i].p.Position + Vector3.down * wheels[i].p.Radius);
        public float WheelWidth(int i) => Mathf.Max(0.12f, wheels[i].p.Width);

        // MARK: Damage

        Mesh dented;
        Vector3[] baseVerts, workVerts;
        DamageState.Lamp broken;
        int dentHash;

        /// <summary>Dents in the body near each impact, cracked lamps. Null or clear puts the factory body back.
        /// Only rebuilt when the damage changed (a fresh hit), never per frame.</summary>
        public void ShowDamage(DamageState d)
        {
            var lamps = d?.Broken ?? DamageState.Lamp.None;
            if (lamps != broken) { broken = lamps; if (ghost == null) RefreshBody(); }
            int hash = 17;
            if (d != null) foreach (var dent in d.Dents) hash = hash * 31 + dent.GetHashCode();
            if (hash == dentHash) return;
            dentHash = hash;
            if (d == null || d.Dents.Count == 0)
            {
                bodyFilter.sharedMesh = split != null ? split.Body : baseMesh;
                return;
            }
            if (dented == null)
            {
                dented = Object.Instantiate(baseMesh);
                dented.name = model.Mesh.name + " (dented)";
                baseVerts = baseMesh.vertices;
                workVerts = new Vector3[baseVerts.Length];
            }
            var centre = model.Bounds.center;
            const float R = 0.7f;
            for (int i = 0; i < baseVerts.Length; i++)
            {
                var v = baseVerts[i];
                var disp = Vector3.zero;
                for (int k = 0; k < d.Dents.Count; k++)
                {
                    var dent = d.Dents[k];
                    var p = new Vector3((float)dent.X, (float)dent.Y, (float)dent.Z);
                    float dist = (v - p).magnitude;
                    if (dist >= R) continue;
                    float w = 1f - dist / R;
                    w *= w;
                    var inward = centre - p;
                    inward.y *= 0.3f;
                    disp += inward.normalized * ((float)dent.Depth * w);
                }
                workVerts[i] = v + disp;
            }
            dented.SetVertices(workVerts);
            if (split != null) for (int k = 0; k < split.BodyTris.Length; k++) dented.SetTriangles(split.BodyTris[k], k, false);
            dented.RecalculateBounds();
            bodyFilter.sharedMesh = dented;
        }

        /// <summary>A car-local point on the body (Unity space, metres) in the direction `localDir` from the centre.</summary>
        public Vector3 SurfacePoint(Vector3 localDir)
        {
            var b = model.Bounds;
            var dir = new Vector3(localDir.x, 0, localDir.z);
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            dir.Normalize();
            // Ellipse through the bumpers and the doors.
            float t = 1f / Mathf.Sqrt(dir.x * dir.x / (b.extents.x * b.extents.x) + dir.z * dir.z / (b.extents.z * b.extents.z));
            var p = b.center + dir * t;
            p.y = b.min.y + b.size.y * 0.42f;
            return p;
        }

        // MARK: Rims and the ghost look

        public void SetRims(RimSetup? rims)
        {
            var rim = rims is RimSetup r ? VehicleLibrary.RimMaterial(r) : null;
            foreach (var (wr, slots) in wheelRenderers)
                wr.sharedMaterials = ghost != null ? Fill(slots.Length, ghost) : VehicleLibrary.Materials(slots, paint, rim: rim);
        }

        Material ghost;

        /// <summary>Draws the whole car see-through in one colour (Street Challenge ghosts).</summary>
        public void SetGhost(Material m)
        {
            ghost = m;
            bodyRenderer.sharedMaterials = Fill(model.Slots.Length, m);
            if (doorRenderer != null) doorRenderer.sharedMaterials = bodyRenderer.sharedMaterials;
            if (swRenderer != null) swRenderer.sharedMaterials = bodyRenderer.sharedMaterials;
            bodyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var (wr, slots) in wheelRenderers)
            {
                wr.sharedMaterials = Fill(slots.Length, m);
                wr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static Material[] Fill(int n, Material m)
        {
            var a = new Material[n];
            for (int i = 0; i < n; i++) a[i] = m;
            return a;
        }

        /// <summary>Destroys the view and what it owns (its paint and any dented body copy).</summary>
        public void Dispose()
        {
            void Kill(Object o)
            {
                if (o == null) return;
                if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
            }
            Kill(Root);
            Kill(dented);
            Kill(paint);
            dented = null;
        }

        /// <summary>Back to a plain street car (the pool hands views out again).</summary>
        public void ResetLook()
        {
            ShowDamage(null);
            SetRims(null);
            DoorOpen = 0f;
            HasRider = false;
            posed = false;
            throttleIn = brakeIn = 0f;
        }

        /// <summary>Place the car. speed in m/s (signed, forward +), steer -1..1 (0 for traffic: the
        /// wheels then follow the real turn).</summary>
        public void Pose(Vector3 position, float yaw, float speed, float steer, bool braking, bool lightsOn, float dt)
        {
            if (posed && (position - lastPos).sqrMagnitude > 25f) posed = false;     // teleported: no fake forces
            Root.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            SetLights(lightsOn, braking);
            speedNow = speed;
            if (dt <= 0)
            {
                if (!posed) { ApplyBody(yaw); SteerWheels(steer, speed, 0f); }
                return;
            }
            if (!posed)
            {
                lastSpeed = speed; lastYaw = yaw; lastPos = position; posed = true;
                lonA = latA = yawRate = 0f; rollV = pitchV = heaveV = leanV = 0f; roll = pitch = heave = 0f;
                lean = bike && !HasRider && Mathf.Abs(speed) < 0.5f ? StandLean : 0f;
            }
            // Forces: forward acceleration and the sideways (cornering) one, lightly filtered.
            float a = (speed - lastSpeed) / dt;
            float yr = Mathf.DeltaAngle(lastYaw, yaw) / dt;
            lastSpeed = speed; lastYaw = yaw; lastPos = position;
            float f = 1f - Mathf.Exp(-dt * 12f);
            lonA += (Mathf.Clamp(a, -30f, 30f) - lonA) * f;
            yawRate += (Mathf.Clamp(yr, -400f, 400f) - yawRate) * f;
            latA = speed * yawRate * Mathf.Deg2Rad;
            if (bike)
            {
                // Lean = atan(v * yaw rate / g); parked it rests on the stand, stopped with a rider a touch left.
                float target = -Mathf.Atan2(speed * yawRate * Mathf.Deg2Rad, 9.81f) * Mathf.Rad2Deg * 0.92f;
                if (Mathf.Abs(speed) < 0.6f) target = HasRider ? 3f : StandLean;
                target = Mathf.Clamp(target, -48f, 48f);
                float w = 7f;
                leanV += (w * w * (target - lean) - 2f * 0.85f * w * leanV) * dt;
                lean += leanV * dt;
                pitch = Spring(pitch, ref pitchV, Mathf.Clamp(-lonA * 0.12f, -2.5f, 2.5f), 2.4f, 0.6f, dt);
            }
            else
            {
                // Pitch (dive / squat), roll (outward in a corner) and heave on damped springs.
                pitch = Spring(pitch, ref pitchV, Mathf.Clamp(-lonA * pitchGain, -4f, 4f), springHz, springZeta, dt);
                roll = Spring(roll, ref rollV, Mathf.Clamp(latA * rollGain, -6.5f, 6.5f), springHz * 0.95f, springZeta, dt);
                float bump = Mathf.Sin(Time.time * 11f + position.x * 0.7f) * Mathf.Sin(Time.time * 7.3f + position.z * 0.5f) * Mathf.Min(Mathf.Abs(speed), 25f) * 0.00035f;
                heave = Spring(heave, ref heaveV, -Mathf.Abs(lonA) * 0.0015f - Mathf.Abs(latA) * 0.001f + bump, springHz * 1.3f, springZeta, dt);
            }
            ApplyBody(yaw);
            SteerWheels(steer, speed, dt);
            SpinWheels(speed, dt);
            if (split != null) UpdateParts(dt);
        }

        const float StandLean = 9f;

        static float Spring(float x, ref float v, float target, float hz, float zeta, float dt)
        {
            float w = hz * Mathf.PI * 2f;
            v += (w * w * (target - x) - 2f * zeta * w * v) * dt;
            return x + v * dt;
        }

        void ApplyBody(float yaw)
        {
            if (bike)
            {
                Root.transform.rotation = Quaternion.Euler(0, yaw, lean);
                body.localRotation = Quaternion.Euler(pitch, 0, 0);
                body.localPosition = Vector3.zero;
            }
            else
            {
                body.localRotation = Quaternion.Euler(pitch, 0, roll);
                body.localPosition = new Vector3(0, heave, 0);
            }
        }

        void SteerWheels(float steer, float speed, float dt)
        {
            // The player's input, or for traffic the angle its turn needs (bicycle model).
            float lockDeg = bike ? 18f : 32f;
            float want = Mathf.Abs(steer) > 0.01f ? steer * lockDeg
                : Mathf.Atan(wheelbase * yawRate * Mathf.Deg2Rad / Mathf.Max(Mathf.Abs(speed), 2f)) * Mathf.Rad2Deg * Mathf.Sign(speed == 0 ? 1 : speed);
            want = Mathf.Clamp(want, -lockDeg - 3f, lockDeg + 3f);
            steerVis = dt > 0 ? Mathf.Lerp(steerVis, want, 1f - Mathf.Exp(-dt * 10f)) : want;
            foreach (var (t, p) in wheels)
            {
                if (!p.Front) { t.localRotation = Quaternion.identity; continue; }
                // Ackermann: the inside wheel turns a little more.
                float inner = (steerVis > 0) == (p.Position.x > 0) ? 1.1f : 0.93f;
                t.localRotation = Quaternion.Euler(0, steerVis * (bike ? 1f : inner), 0);
            }
            SteeringWheelAngle = Mathf.Clamp(steerVis / lockDeg * 110f, -115f, 115f);
        }

        void SpinWheels(float speed, float dt)
        {
            float r = wheels.Count > 0 ? wheels[0].p.Radius : 0.33f;
            float roadRate = speed * dt / r * Mathf.Rad2Deg;
            // Hard launch: the driven (rear) wheels spin faster than the road; hard braking locks them.
            float slip = throttleIn > 0.8f && Mathf.Abs(speed) < 9f ? throttleIn * (1f - Mathf.Abs(speed) / 9f) * 1400f * dt : 0f;
            float lockK = brakeIn > 0.9f && Mathf.Abs(speed) > 4f ? 0.25f : 1f;
            spinF = (spinF + roadRate * lockK) % 360f;
            spinR = (spinR + roadRate * lockK + slip) % 360f;
            foreach (var (t, p) in wheels) t.GetChild(0).localRotation = Quaternion.Euler(p.Front ? spinF : spinR, 0, 0);
        }

        /// <summary>Throttle and brake (0..1) for the wheel visuals (the player's car).</summary>
        public void SetDriveInput(float throttle, float brakeAmount) { throttleIn = throttle; brakeIn = brakeAmount; }

        // MARK: For a driver or rider

        /// <summary>Signed speed (m/s), cornering and forward acceleration (m/s²), yaw rate (deg/s, + right).</summary>
        public float Speed => speedNow;
        public float LateralAccel => latA;
        public float ForwardAccel => lonA;
        public float YawRate => yawRate;
        /// <summary>Bike lean in degrees (+ = left).</summary>
        public float Lean => lean;
        /// <summary>Someone is on the bike (it stands up instead of resting on its stand).</summary>
        public bool HasRider { get; set; }
        public Vector3 BodyForward => body.forward;
        public Vector3 BodyUp => body.up;
        /// <summary>Where a seated driver's hips go (world), and the seat's rotation (the body's: roll and pitch included).</summary>
        public Vector3 SeatWorld => bike ? body.TransformPoint(Seat + new Vector3(0f, 0.07f, 0f)) : body.TransformPoint(Seat);
        public Quaternion SeatRotation => body.rotation;
        public bool HasSteeringWheel => hasWheelRig && !bike;
        public Vector3 SteeringWheelWorld => body.TransformPoint(SteeringWheel);
        public float SteeringWheelRadius => wheelRadiusRig * 0.94f;
        /// <summary>Steering-wheel angle in degrees (+ = turned right), follows the front wheels.</summary>
        public float SteeringWheelAngle { get; private set; }

        public void Grips(out Vector3 left, out Vector3 right)
        {
            left = body.TransformPoint(Handlebar + new Vector3(-handlebarHalf * 0.88f, -0.01f, -0.04f));
            right = body.TransformPoint(Handlebar + new Vector3(handlebarHalf * 0.88f, -0.01f, -0.04f));
        }

        public void Pegs(out Vector3 left, out Vector3 right)
        {
            left = body.TransformPoint(new Vector3(-0.21f, 0.42f, Seat.z + 0.2f));
            right = body.TransformPoint(new Vector3(0.21f, 0.42f, Seat.z + 0.2f));
        }

        /// <summary>Stopped on a bike: where the left foot goes down (world, on the road).</summary>
        public Vector3 FootDownPoint => Root.transform.TransformPoint(new Vector3(-0.36f, 0f, Seat.z + 0.25f));

        // MARK: Door and steering wheel (cut from the body mesh when first needed)

        sealed class Split
        {
            public Mesh Body, Door, Wheel;
            public int[][] BodyTris;
            public Vector3 Hinge, WheelCentre;
            public float Side, DoorRear, DoorTop, DoorFront;
        }

        static readonly Dictionary<string, Split> splits = new Dictionary<string, Split>();
        Split split;
        Transform doorPivot, swPivot;
        MeshRenderer doorRenderer, swRenderer;
        float doorOpen;

        /// <summary>Driver's door: 0 shut .. 1 open (about 68 degrees on its front hinge).</summary>
        public float DoorOpen
        {
            get => doorOpen;
            set
            {
                doorOpen = Mathf.Clamp01(value);
                if (doorOpen > 0f && !bike) EnsureSplit();
                if (doorPivot != null) doorPivot.localRotation = Quaternion.Euler(0f, -split.Side * 68f * doorOpen, 0f);
            }
        }

        public bool HasDoor => !bike;
        /// <summary>+1 if the driver's door is on the right (+x), -1 on the left.</summary>
        public float DoorSide => Seat.x >= 0f ? 1f : -1f;

        /// <summary>Where someone stands to open the driver's door (world, on the road, behind the door's swing).</summary>
        public Vector3 DoorStandWorld
        {
            get
            {
                var b = model.Bounds;
                if (bike) return Root.transform.TransformPoint(new Vector3(-0.62f, 0f, Seat.z - 0.05f));
                float rear = split != null ? split.DoorRear : seatRig.z - 0.5f;
                return Root.transform.TransformPoint(new Vector3(DoorSide * (b.extents.x + 0.4f), 0f, rear - 0.24f));
            }
        }

        /// <summary>Where a driver getting out stands once clear of the seat, beside the open door (world, road level).</summary>
        public Vector3 DoorOutWorld
        {
            get
            {
                var b = model.Bounds;
                if (bike) return Root.transform.TransformPoint(new Vector3(-0.6f, 0f, Seat.z - 0.05f));
                return Root.transform.TransformPoint(new Vector3(DoorSide * (b.extents.x + 0.36f), 0f, seatRig.z - 0.05f));
            }
        }

        /// <summary>Half the body's length and width (for walking round it).</summary>
        public Vector2 HalfSize => new Vector2(model.Bounds.extents.x, model.Bounds.extents.z);
        public Vector3 CentreWorld => Root.transform.TransformPoint(new Vector3(0f, 0f, model.Bounds.center.z));

        /// <summary>The outside door handle (world; moves with the door).</summary>
        public Vector3 DoorHandleWorld => DoorPoint(new Vector3(0.03f, 0f, 0.15f), 0.6f);
        /// <summary>The inside of the door near its rear edge, where a seated driver pulls it shut.</summary>
        public Vector3 DoorInsideWorld => DoorPoint(new Vector3(-0.1f, 0f, 0.28f), 0.55f);
        /// <summary>The top of the door's rear edge (where a hand pushes it shut from outside).</summary>
        public Vector3 DoorEdgeWorld => DoorPoint(new Vector3(0.02f, 0f, 0.03f), 0.92f);

        /// <summary>A point on the door: x outward, z forward from the rear edge (model metres), y as a
        /// fraction of the way from the sill to the top of the door.</summary>
        Vector3 DoorPoint(Vector3 off, float yFrac)
        {
            var b = model.Bounds;
            if (bike) return Root.transform.TransformPoint(Handlebar);
            if (split == null)
            {
                float rear = seatRig.z - 0.45f, top = b.max.y * 0.78f;
                return body.TransformPoint(new Vector3(DoorSide * (b.extents.x + off.x), Mathf.Lerp(0.35f, top, yFrac), rear + off.z));
            }
            float y = Mathf.Lerp(0.35f, split.DoorTop, yFrac);
            var local = new Vector3(split.Hinge.x + split.Side * (0.04f + off.x), y, split.DoorRear + off.z) - split.Hinge;
            return doorPivot.TransformPoint(local);
        }

        void EnsureSplit()
        {
            if (split != null || bike) return;
            if (!splits.TryGetValue(model.Name, out split))
            {
                split = BuildSplit(model, baseMesh, seatRig, SteeringWheel, wheelRadiusRig, hasWheelRig, wheels);
                splits[model.Name] = split;
            }
            if (split == null) return;
            if (bodyFilter.sharedMesh == baseMesh) bodyFilter.sharedMesh = split.Body;
            else if (dented != null && bodyFilter.sharedMesh == dented)
                for (int k = 0; k < split.BodyTris.Length; k++) dented.SetTriangles(split.BodyTris[k], k, false);
            doorPivot = new GameObject("Door").transform;
            doorPivot.SetParent(body, false);
            doorPivot.localPosition = split.Hinge;
            var dgo = new GameObject("Panel");
            dgo.transform.SetParent(doorPivot, false);
            dgo.AddComponent<MeshFilter>().sharedMesh = split.Door;
            doorRenderer = dgo.AddComponent<MeshRenderer>();
            doorRenderer.sharedMaterials = bodyRenderer.sharedMaterials;
            if (split.Wheel != null)
            {
                swPivot = new GameObject("SteeringWheel").transform;
                swPivot.SetParent(body, false);
                swPivot.localPosition = split.WheelCentre;
                var sgo = new GameObject("Rim");
                sgo.transform.SetParent(swPivot, false);
                sgo.AddComponent<MeshFilter>().sharedMesh = split.Wheel;
                swRenderer = sgo.AddComponent<MeshRenderer>();
                swRenderer.sharedMaterials = bodyRenderer.sharedMaterials;
                swRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (ghost != null) SetGhost(ghost);
        }

        /// <summary>Show the turning steering wheel (the player's car).</summary>
        public void PrepareInterior() => EnsureSplit();

        void UpdateParts(float dt)
        {
            if (swPivot != null) swPivot.localRotation = Quaternion.Euler(0f, 0f, -SteeringWheelAngle);
        }

        static Split BuildSplit(VehicleLibrary.Model m, Mesh mesh, Vector3 seat, Vector3 sw, float swR, bool hasWheel, List<(Transform t, VehicleLibrary.RigPoint p)> wheels)
        {
            var verts = mesh.vertices;
            var norms = mesh.normals;
            var b = m.Bounds;
            float side = seat.x >= 0f ? 1f : -1f;
            float zf = float.MaxValue, zr = float.MinValue, rr = 0.33f;
            foreach (var (_, p) in wheels)
            {
                rr = p.Radius;
                if (p.Front) zf = Mathf.Min(zf, p.Position.z); else zr = Mathf.Max(zr, p.Position.z);
            }
            if (zf == float.MaxValue) zf = b.max.z - 0.9f;
            if (zr == float.MinValue) zr = b.min.z + 0.9f;
            float doorFront = Mathf.Min(seat.z + 0.95f, zf - rr - 0.1f);
            float doorRear = Mathf.Max(seat.z - 0.5f, zr + rr + 0.1f);
            float yMin = rr * 0.6f, yMax = b.max.y - 0.05f;
            float xMin = b.extents.x * 0.45f;
            int subs = mesh.subMeshCount;
            var bodyTris = new int[subs][];
            var doorTris = new List<int>[subs];
            var wheelTris = new List<int>[subs];
            float doorTop = 0f, hingeX = 0f;
            int doorCount = 0;
            for (int k = 0; k < subs; k++)
            {
                var idx = mesh.GetTriangles(k);
                var keep = new List<int>(idx.Length);
                doorTris[k] = new List<int>();
                wheelTris[k] = new List<int>();
                var slot = m.Slots[k];
                bool doorSlot = slot == VehicleLibrary.Slot.Paint || slot == VehicleLibrary.Slot.Glass || slot == VehicleLibrary.Slot.Trim || slot == VehicleLibrary.Slot.Chrome;
                for (int t = 0; t < idx.Length; t += 3)
                {
                    int i0 = idx[t], i1 = idx[t + 1], i2 = idx[t + 2];
                    Vector3 a = verts[i0], c1 = verts[i1], c2 = verts[i2];
                    if (hasWheel && slot == VehicleLibrary.Slot.Trim
                        && (a - sw).sqrMagnitude < 0.04f && (c1 - sw).sqrMagnitude < 0.04f && (c2 - sw).sqrMagnitude < 0.04f)
                    {
                        wheelTris[k].Add(i0); wheelTris[k].Add(i1); wheelTris[k].Add(i2);
                        continue;
                    }
                    if (doorSlot)
                    {
                        bool inside = true;
                        for (int q = 0; q < 3 && inside; q++)
                        {
                            var v = q == 0 ? a : q == 1 ? c1 : c2;
                            inside = v.x * side > xMin && v.z < doorFront && v.z > doorRear && v.y > yMin && v.y < yMax;
                        }
                        var n = norms[i0] + norms[i1] + norms[i2];
                        if (inside && n.x * side > 0.35f * n.magnitude)
                        {
                            doorTris[k].Add(i0); doorTris[k].Add(i1); doorTris[k].Add(i2);
                            doorTop = Mathf.Max(doorTop, Mathf.Max(a.y, Mathf.Max(c1.y, c2.y)));
                            hingeX = side > 0 ? Mathf.Max(hingeX, Mathf.Max(a.x, Mathf.Max(c1.x, c2.x))) : Mathf.Min(hingeX, Mathf.Min(a.x, Mathf.Min(c1.x, c2.x)));
                            doorCount++;
                            continue;
                        }
                    }
                    keep.Add(i0); keep.Add(i1); keep.Add(i2);
                }
                bodyTris[k] = keep.ToArray();
            }
            if (doorCount < 6) return null;
            var split = new Split
            {
                BodyTris = bodyTris, Side = side, DoorRear = doorRear, DoorFront = doorFront, DoorTop = doorTop,
                Hinge = new Vector3(hingeX - side * 0.04f, 0f, doorFront),
                WheelCentre = sw,
            };
            split.Body = Object.Instantiate(mesh);
            split.Body.name = mesh.name + " (doorless)";
            for (int k = 0; k < subs; k++) split.Body.SetTriangles(bodyTris[k], k, false);
            split.Door = Part(mesh.name + " door", verts, norms, mesh.uv, doorTris, split.Hinge);
            bool anyWheel = false;
            foreach (var l in wheelTris) anyWheel |= l.Count > 0;
            split.Wheel = anyWheel ? Part(mesh.name + " wheel", verts, norms, mesh.uv, wheelTris, sw) : null;
            return split;
        }

        /// <summary>A compact mesh of some triangles of the body, positioned relative to `origin`.</summary>
        static Mesh Part(string name, Vector3[] verts, Vector3[] norms, Vector2[] uvs, List<int>[] tris, Vector3 origin)
        {
            var map = new Dictionary<int, int>();
            var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>();
            var subs = new List<int>[tris.Length];
            for (int k = 0; k < tris.Length; k++)
            {
                subs[k] = new List<int>(tris[k].Count);
                foreach (int i in tris[k])
                {
                    if (!map.TryGetValue(i, out int j))
                    {
                        j = v.Count; map[i] = j;
                        v.Add(verts[i] - origin); n.Add(norms[i]); u.Add(uvs != null && i < uvs.Length ? uvs[i] : Vector2.zero);
                    }
                    subs[k].Add(j);
                }
            }
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u);
            mesh.subMeshCount = tris.Length;
            for (int k = 0; k < tris.Length; k++) mesh.SetTriangles(subs[k], k);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
    }
}
