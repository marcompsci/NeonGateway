using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// One vehicle on screen: the body, four (or six, or two) wheels that spin with the road
    /// speed and steer, brake and head lights, a little body roll and pitch from the forces, and a
    /// suspension bob. Driven from the sim each frame through Pose().
    /// </summary>
    public sealed class VehicleView
    {
        public readonly GameObject Root;
        readonly Transform body;
        readonly MeshRenderer bodyRenderer;
        readonly List<(Transform t, VehicleLibrary.RigPoint p)> wheels = new List<(Transform, VehicleLibrary.RigPoint)>();
        readonly VehicleLibrary.Model model;
        readonly Material paint;
        float spin, roll, pitch, lastSpeed, lastYaw;
        bool lights, brake;
        public Vector3 Seat { get; private set; }
        public Vector3 SteeringWheel { get; private set; }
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
            body.gameObject.AddComponent<MeshFilter>().sharedMesh = model.Mesh;
            bodyRenderer = body.gameObject.AddComponent<MeshRenderer>();
            paint = Mats.Paint(colour);
            bodyRenderer.sharedMaterials = VehicleLibrary.Materials(model.Slots, paint);
            foreach (var p in model.Rig)
            {
                if (p.Kind == 1) SteeringWheel = p.Position;
                if (p.Kind == 2) Seat = p.Position;
                if (p.Kind == 3) bike = true;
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
                wheels.Add((pivot, p));
            }
            // The rig's seat point is the cushion top; a seated driver's hip joint sits lower in the
            // bucket (and the body is taller than the cabin allows otherwise), so drop it in cars.
            if (!bike) Seat += Vector3.down * 0.2f;
        }

        bool bike;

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
            if (on == lights && braking == brake) return;
            lights = on; brake = braking;
            bodyRenderer.sharedMaterials = VehicleLibrary.Materials(model.Slots, paint, on, braking);
        }

        /// <summary>Place the car. speed in m/s (signed, forward +), steer -1..1.</summary>
        public void Pose(Vector3 position, float yaw, float speed, float steer, bool braking, bool lightsOn, float dt)
        {
            Root.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            SetLights(lightsOn, braking);
            if (dt <= 0) return;
            // Body: pitch from acceleration, roll from yaw rate × speed, both springy.
            float accel = (speed - lastSpeed) / dt;
            float yawRate = Mathf.DeltaAngle(lastYaw, yaw) / dt;
            lastSpeed = speed; lastYaw = yaw;
            float rollTarget = IsBike ? Mathf.Clamp(-yawRate * Mathf.Abs(speed) * 0.012f, -40f, 40f)
                                      : Mathf.Clamp(yawRate * Mathf.Abs(speed) * 0.0022f, -4.5f, 4.5f);
            float pitchTarget = Mathf.Clamp(-accel * 0.18f, -2.5f, 2.5f);
            float k = 1f - Mathf.Exp(-dt * 7f);
            roll = Mathf.Lerp(roll, rollTarget, k);
            pitch = Mathf.Lerp(pitch, pitchTarget, k);
            float bob = Mathf.Sin(Time.time * 9f) * Mathf.Min(Mathf.Abs(speed), 20f) * 0.0004f;
            if (IsBike) Root.transform.rotation = Quaternion.Euler(0, yaw, roll);
            else body.localRotation = Quaternion.Euler(pitch, 0, roll);
            body.localPosition = new Vector3(0, bob, 0);
            foreach (var (t, p) in wheels)
            {
                float steerAngle = p.Front ? steer * (IsBike ? 18f : 32f) : 0f;
                t.localRotation = Quaternion.Euler(0, steerAngle, 0);
            }
            float r = wheels.Count > 0 ? wheels[0].p.Radius : 0.33f;
            spin = (spin + speed * dt / r * Mathf.Rad2Deg) % 360f;
            foreach (var (t, _) in wheels) t.GetChild(0).localRotation = Quaternion.Euler(spin, 0, 0);
        }
    }
}
