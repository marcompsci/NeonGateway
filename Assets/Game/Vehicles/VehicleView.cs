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

        public VehicleView(string modelName, Color colour, Transform parent)
        {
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
