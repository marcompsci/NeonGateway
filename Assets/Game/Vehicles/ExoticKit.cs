using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: the moving extras on the new vehicles (Tools/vehicles/round9.py writes them as separate parts):
    /// * an active rear wing (tempesta, kreis, thunderline, ion): flat and tucked at low speed, rises and tilts at
    ///   speed, stands up as an air brake under hard braking;
    /// * the flatbed's tilting deck (deckhand): <see cref="DeckTilt"/> 0 level ... 1 down at the ground behind;
    /// * door styles: scissor (swings straight up and a touch out: tempesta) and butterfly (up and out: raijin, ion);
    ///   VehicleView's door pivots use <see cref="DoorRotation"/>.
    /// One draw call per part; no allocation per frame.
    /// </summary>
    public sealed class ExoticKit
    {
        public enum Doors { Normal, Scissor, Butterfly }

        static readonly Dictionary<string, (Mesh mesh, VehicleLibrary.Slot[] slots)> parts = new Dictionary<string, (Mesh, VehicleLibrary.Slot[])>();

        public Transform Wing { get; private set; }
        public Transform Deck { get; private set; }
        /// <summary>0 tucked ... 1 fully raised (speed), and the air-brake angle 0..1.</summary>
        public float WingLift { get; private set; }
        public float AirBrake { get; private set; }
        public float DeckTilt;
        float deckShown;
        Vector3 wingRest, deckRest;

        public static Doors DoorStyle(string model) =>
            model == "tempesta" ? Doors.Scissor : model == "raijin" || model == "ion" ? Doors.Butterfly : Doors.Normal;

        /// <summary>The door pivot's rotation for `open` 0..1 (side: +1 / -1 as VehicleView's door cut).</summary>
        public static Quaternion DoorRotation(string model, float side, float open)
        {
            switch (DoorStyle(model))
            {
                case Doors.Scissor: return Quaternion.Euler(78f * open, -side * 10f * open, 0f);
                case Doors.Butterfly: return Quaternion.Euler(58f * open, -side * 32f * open, side * 14f * open);
                default: return Quaternion.Euler(0f, -side * 68f * open, 0f);
            }
        }

        static bool TryPart(string name, out Mesh mesh, out VehicleLibrary.Slot[] slots)
        {
            if (parts.TryGetValue(name, out var p)) { mesh = p.mesh; slots = p.slots; return mesh != null; }
            var asset = Resources.Load<TextAsset>("Vehicles/" + name);
            mesh = null; slots = null;
            if (asset != null) VehicleLibrary.Parse(asset.bytes, out mesh, out slots, null, name);
            parts[name] = (mesh, slots);
            return mesh != null;
        }

        static Transform Attach(Transform parent, string name, Mesh mesh, VehicleLibrary.Slot[] slots, Material paint, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = VehicleLibrary.Materials(slots, paint);
            return go.transform;
        }

        /// <summary>Adds the model's parts to a new view, or returns null when it has none.</summary>
        public static ExoticKit TryAttach(VehicleView view, Transform body, VehicleLibrary.Model model)
        {
            ExoticKit kit = null;
            foreach (var p in model.Rig)
            {
                if (p.Kind == 9 && TryPart(model.Name + "_wing", out var wm, out var ws))
                {
                    kit ??= new ExoticKit();
                    kit.Wing = Attach(body, "ActiveWing", wm, ws, view.PaintMaterial, p.Position);
                    kit.wingRest = p.Position;
                }
                if (p.Kind == 10 && TryPart(model.Name + "_deck", out var dm, out var ds))
                {
                    kit ??= new ExoticKit();
                    kit.Deck = Attach(body, "Deck", dm, ds, view.PaintMaterial, p.Position);
                    kit.deckRest = p.Position;
                }
            }
            return kit;
        }

        public void Tick(float speed, bool braking, float dt)
        {
            if (dt <= 0f) return;
            float v = Mathf.Abs(speed);
            if (Wing != null)
            {
                float lift = Mathf.Clamp01((v - 14f) / 16f);
                float brake = braking && v > 12f ? 1f : 0f;
                float k = 1f - Mathf.Exp(-dt * 4f);
                WingLift += (lift - WingLift) * k;
                AirBrake += (brake - AirBrake) * (1f - Mathf.Exp(-dt * 9f));
                Wing.localPosition = wingRest + new Vector3(0f, 0.12f * Mathf.Max(WingLift, AirBrake), -0.02f * WingLift);
                Wing.localRotation = Quaternion.Euler(-6f * WingLift - 38f * AirBrake, 0f, 0f);
            }
            if (Deck != null)
            {
                deckShown = Mathf.MoveTowards(deckShown, Mathf.Clamp01(DeckTilt), dt * 0.6f);
                PoseDeck();
            }
        }

        public float DeckShown => deckShown;

        /// <summary>Round 11: the deck slides back first, then tips until its tail rests on the road (it used to stop a
        /// metre up in the air), so a car can drive up it.</summary>
        void PoseDeck()
        {
            float slide = Mathf.Clamp01(deckShown * 1.6f), tip = Mathf.Clamp01(deckShown * 1.6f - 0.6f);
            Deck.localPosition = deckRest + new Vector3(0f, -1.13f * tip, -2.0f * slide);
            Deck.localRotation = Quaternion.Euler(-14f * tip, 0f, 0f);
        }

        /// <summary>Previews: put the deck / wing straight to a state (no easing).</summary>
        public void Snap(float deck, float wingLift, float airBrake)
        {
            deckShown = DeckTilt = deck;
            WingLift = wingLift; AirBrake = airBrake;
            if (Wing != null)
            {
                Wing.localPosition = wingRest + new Vector3(0f, 0.12f * Mathf.Max(WingLift, AirBrake), -0.02f * WingLift);
                Wing.localRotation = Quaternion.Euler(-6f * WingLift - 38f * AirBrake, 0f, 0f);
            }
            if (Deck != null)
            {
                PoseDeck();
            }
        }
    }
}
