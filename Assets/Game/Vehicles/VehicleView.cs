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
    ///
    /// Round 5: lamps follow what the car is doing - brake lights well above the tail level, reverse lamps when it
    /// rolls backwards, indicators that blink on the side it is turning (from the steering, held through the turn);
    /// the speedometer and rev-counter needles move (PrepareInterior); a cockpit eye point and a bonnet point for the
    /// first-person cameras; dust that builds up (Dirt 0..1) and washes off (Wash); the paint's clear coat, flake and
    /// pearl; a police car throws red and blue light on the road round it at night.
    /// </summary>
    public sealed class VehicleView
    {
        public readonly GameObject Root;
        readonly Transform body;
        readonly MeshRenderer bodyRenderer;
        readonly List<(Transform t, VehicleLibrary.RigPoint p)> wheels = new List<(Transform, VehicleLibrary.RigPoint)>();
        readonly List<(MeshRenderer r, VehicleLibrary.Slot[] slots)> wheelRenderers = new List<(MeshRenderer, VehicleLibrary.Slot[])>();
        readonly List<(MeshFilter f, int mesh)> wheelFilters = new List<(MeshFilter, int)>();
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
        readonly float wheelFront, wheelRear;
        public bool IsBike => bike;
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
            bodyMats = new Material[model.Slots.Length];
            VehicleLibrary.Fill(bodyMats, model.Slots, paint, default, false, false, null, model, false);
            bodyRenderer.sharedMaterials = bodyMats;
            blinkOffset = (++blinkSeed * 37 % 100) / 100f * 0.6f;
            float zf = float.MinValue, zr = float.MaxValue;
            foreach (var p in model.Rig)
            {
                if (p.Kind == 1) { SteeringWheel = p.Position; wheelRadiusRig = p.Radius > 0.05f ? p.Radius : 0.17f; hasWheelRig = true; }
                if (p.Kind == 2) Seat = p.Position;
                if (p.Kind == 3) { bike = true; Handlebar = p.Position; handlebarHalf = p.Radius > 0.05f ? p.Radius : 0.3f; }
                if (p.Kind == 4) { eyeRig = p.Position; hasEye = true; }
                if (p.Kind == 5) { speedoRig = p.Position; gaugeR = p.Radius; hasGauges = true; }
                if (p.Kind == 6) tachoRig = p.Position;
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
                var wf = spinner.gameObject.AddComponent<MeshFilter>();
                wf.sharedMesh = model.Wheels[wi];
                wheelFilters.Add((wf, wi));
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
            wheelFront = zf > float.MinValue ? zf : 0.7f; wheelRear = zr < float.MaxValue ? zr : -0.7f;
            // Springs: sports cars stiff and quick, the saloon softer, the SUV and the van softest.
            switch (modelName)
            {
                case "razor": case "kestrel": springHz = 1.9f; springZeta = 0.55f; pitchGain = 0.2f; rollGain = 0.32f; break;
                case "meridian": springHz = 1.5f; springZeta = 0.45f; pitchGain = 0.3f; rollGain = 0.48f; break;
                case "haulmark": springHz = 1.25f; springZeta = 0.42f; pitchGain = 0.36f; rollGain = 0.7f; break;
                case "atlas": springHz = 1.05f; springZeta = 0.38f; pitchGain = 0.42f; rollGain = 0.85f; break;
                case "tidebus": springHz = 0.95f; springZeta = 0.4f; pitchGain = 0.3f; rollGain = 0.75f; break;
                case "hookline": springHz = 1.15f; springZeta = 0.4f; pitchGain = 0.4f; rollGain = 0.75f; break;
                case "bastion": springHz = 1.3f; springZeta = 0.42f; pitchGain = 0.34f; rollGain = 0.62f; break;
                case "seabreeze": springHz = 1.1f; springZeta = 0.32f; pitchGain = 0.4f; rollGain = 0.7f; break;
                case "aerin": springHz = 1.7f; springZeta = 0.55f; pitchGain = 0.22f; rollGain = 0.38f; break;
                case "pipit": case "metrocab": springHz = 1.5f; springZeta = 0.45f; pitchGain = 0.32f; rollGain = 0.5f; break;
                // Round 9: exotics sit stiff and flat, the saloons a touch softer, the tow truck like the other trucks.
                case "tempesta": case "brezza": case "kreis": case "raijin": case "thunderline": case "ion": case "kaiten":
                    springHz = 2.1f; springZeta = 0.6f; pitchGain = 0.16f; rollGain = 0.26f; break;
                case "vierling": case "sovereign": case "regent": case "overdrive": case "lumen":
                    springHz = 1.7f; springZeta = 0.52f; pitchGain = 0.24f; rollGain = 0.38f; break;
                case "deckhand": springHz = 1.15f; springZeta = 0.4f; pitchGain = 0.4f; rollGain = 0.75f; break;
                default: springHz = 1.6f; springZeta = 0.5f; pitchGain = 0.28f; rollGain = 0.45f; break;
            }
            Exotic = ExoticKit.TryAttach(this, body, model);   // round 9: active wing, door style, deck (Vehicles/ExoticKit.cs)
        }

        /// <summary>Round 9: the active wing / tilting deck and door style, or null for an ordinary car.</summary>
        public ExoticKit Exotic { get; private set; }
        /// <summary>Round 9: the sprung body (parts that ride with the suspension hang here).</summary>
        public Transform BodyTransform => body;
        /// <summary>Round 9: the car's own paint (parts like the wing share it).</summary>
        public Material PaintMaterial => paint;
        /// <summary>Round 9 (bikes): nose-up degrees about the rear contact (a wheelie), negative = a stoppie about the front.</summary>
        public float Wheelie;
        /// <summary>Round 9 (bikes): 0 sitting up ... 1 tucked in behind the screen (the rider follows).</summary>
        public float Tuck;

        bool bike, hasWheelRig, hasEye, hasGauges;
        Vector3 eyeRig, speedoRig, tachoRig;
        float gaugeR = 0.05f;
        readonly Material[] bodyMats;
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
            var uvs = mesh.uv;
            var moved = new bool[v.Length];
            for (int k = 0; k < mesh.subMeshCount; k++)
            {
                bool atlas = m.Slots[k] == VehicleLibrary.Slot.Atlas;
                if (m.Slots[k] != VehicleLibrary.Slot.Trim && !atlas) continue;
                var idx = mesh.GetTriangles(k);
                for (int t = 0; t < idx.Length; t += 3)
                {
                    int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                    if (atlas && VehicleLibrary.AtlasSlotOf(uvs[a]) != VehicleLibrary.Slot.Trim) continue;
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

        /// <summary>Colour plus clear-coat: gloss, metallic flake or matte (the finish follows the numbers: a smooth
        /// paint gets the clear coat, a metallic one the flake, a rough one is matte).</summary>
        public void SetPaint(Color c, float smoothness, float metallic)
        {
            paint.SetColor("_BaseColor", c);
            paint.SetFloat("_Smoothness", smoothness);
            paint.SetFloat("_Metallic", metallic);
            SetFinish(smoothness > 0.5f ? 1f : 0f, metallic > 0.4f ? 1f : 0f, 0f);
        }

        /// <summary>Round 5 paint: clear coat 0..1 (a second sharp specular lobe over the base), metallic flake 0..1
        /// (sparkle in the highlight) and pearl 0..1 (the colour shifts toward `pearlTint` at grazing angles).</summary>
        public void SetFinish(float clearCoat, float flake, float pearl, Color? pearlTint = null)
        {
            paint.SetFloat("_ClearCoat", clearCoat);
            paint.SetFloat("_Flake", flake);
            paint.SetFloat("_Pearl", pearl);
            if (pearlTint is Color pt) paint.SetColor("_PearlTint", pt);
        }

        // MARK: Dirt and washing

        float dirt, washLeft;

        /// <summary>Dust and road grime on the paint, 0 (clean) .. 1 (filthy). Shown by the paint shader.</summary>
        public float Dirt
        {
            get => dirt;
            set { dirt = Mathf.Clamp01(value); paint.SetFloat("_Dirt", dirt); }
        }

        /// <summary>Starts a wash: the dirt runs off over a couple of seconds.</summary>
        public void Wash(float seconds = 2.5f) => washLeft = Mathf.Max(0.1f, seconds);
        public bool Washing => washLeft > 0f;

        /// <summary>Dust from driving: about a fifth of the way to filthy per 10 km (more on wet roads).</summary>
        public void AddDust(float metres, float wet)
        {
            if (washLeft > 0f || metres <= 0f) return;
            Dirt = dirt + metres * 0.00002f * (1f + wet);
        }

        void TickWash(float dt)
        {
            if (washLeft <= 0f) return;
            float k = Mathf.Min(1f, dt / washLeft);
            washLeft -= dt;
            Dirt = washLeft <= 0f ? 0f : dirt * (1f - k);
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
            // Cheap light on the road round the car: a big soft additive-looking blot under it, red or blue.
            var pool = new GameObject("RoadGlow");
            pool.transform.SetParent(Root.transform, false);
            pool.transform.localPosition = new Vector3(0f, 0.04f, b.center.z);
            pool.AddComponent<MeshFilter>().sharedMesh = GroundQuad;
            poolRenderer = pool.AddComponent<MeshRenderer>();
            poolRenderer.sharedMaterial = PoolRed;
            poolRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            poolRenderer.receiveShadows = false;
            pool.SetActive(false);
        }

        MeshRenderer poolRenderer;
        static Mesh groundQuad;
        static Mesh GroundQuad
        {
            get
            {
                if (groundQuad != null) return groundQuad;
                const float h = 6f;
                groundQuad = new Mesh { name = "roadglow" };
                groundQuad.vertices = new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) };
                groundQuad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                groundQuad.colors32 = new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) };
                groundQuad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                groundQuad.RecalculateBounds();
                return groundQuad;
            }
        }
        static Material PoolRed => Mats.Fx("v.police.pool.red", new Color(1f, 0.12f, 0.1f, 0.5f), Textures.SoftDot(), -5);
        static Material PoolBlue => Mats.Fx("v.police.pool.blue", new Color(0.15f, 0.3f, 1f, 0.55f), Textures.SoftDot(), -5);
        /// <summary>The road glow is showing (night chase).</summary>
        public bool PoliceGlowOn => poolRenderer != null && poolRenderer.gameObject.activeSelf;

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
                if (poolRenderer != null && poolRenderer.gameObject.activeSelf) poolRenderer.gameObject.SetActive(false);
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
            if (poolRenderer != null)
            {
                bool show = night && lit;
                if (poolRenderer.gameObject.activeSelf != show) poolRenderer.gameObject.SetActive(show);
                if (show) poolRenderer.sharedMaterial = red ? PoolRed : PoolBlue;
            }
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

        VehicleLibrary.Lamps lamps;
        int signal, forcedSignal;
        float signalHold, blinkOffset;
        static int blinkSeed;
        bool reversing;

        void SetLights(bool on, bool braking)
        {
            lights = on; brake = braking;
            var want = new VehicleLibrary.Lamps
            {
                On = on, Brake = braking, Night = on, Reverse = reversing,
                IndLeft = BlinkOn && (signal < 0 || signal == 2), IndRight = BlinkOn && (signal > 0 || signal == 2),
            };
            if (ghost != null || want.Same(lamps)) return;
            lamps = want;
            RefreshBody();
        }

        bool BlinkOn => signal != 0 && (PreviewBlinkOn || ((Time.realtimeSinceStartup + blinkOffset) % 0.7f) < 0.38f);
        /// <summary>Preview renders: signalling lamps show lit (no frame loop to blink them).</summary>
        public static bool PreviewBlinkOn;

        /// <summary>Indicators: -1 left, +1 right, 2 hazards, 0 automatic (from the steering, held through the turn).</summary>
        public void ForceIndicator(int side) { forcedSignal = side; signal = side; }
        /// <summary>The side signalling now (-1, 0, +1, 2 hazards) and whether each lamp is lit this instant.</summary>
        public int Signal => signal;
        public bool IndicatorLeftLit => lamps.IndLeft;
        public bool IndicatorRightLit => lamps.IndRight;
        public bool ReverseLit => lamps.Reverse;

        void UpdateSignals(float speed, float dt)
        {
            reversing = speed < -0.3f;
            if (forcedSignal != 0) { signal = forcedSignal; return; }
            // A real turn (front wheels past ~9 degrees while moving) starts the indicator on that side; it cancels
            // once the wheel comes back straight and a moment has passed.
            if (Mathf.Abs(steerVis) > 9f && Mathf.Abs(speed) > 0.3f && !bike || bike && Mathf.Abs(steerVis) > 6f && Mathf.Abs(speed) > 0.3f)
            {
                signal = steerVis > 0 ? 1 : -1;
                signalHold = 0.9f;
            }
            else if (signal != 0)
            {
                signalHold -= dt;
                if (signalHold <= 0f && Mathf.Abs(steerVis) < 4f) signal = 0;
            }
        }

        void RefreshBody()
        {
            bool head = (broken & (DamageState.Lamp.HeadLeft | DamageState.Lamp.HeadRight)) != 0;
            bool tail = (broken & (DamageState.Lamp.TailLeft | DamageState.Lamp.TailRight)) != 0;
            VehicleLibrary.Fill(bodyMats, model.Slots, paint, lamps, head, tail, null, model, false);
            AfterFill?.Invoke(bodyMats, model.Slots);   // round 10: window tint, lamp tint (Garage/CarKit.cs)
            if (farLook)
            {
                VehicleLibrary.Fill(farMats, model.FarSlots, paint, lamps, head, tail, null, model, false);
                AfterFill?.Invoke(farMats, model.FarSlots);
                bodyRenderer.sharedMaterials = farMats;
            }
            else bodyRenderer.sharedMaterials = bodyMats;
            PartMaterials(bodyMats);
            if (needleRenderers != null) foreach (var r in needleRenderers) if (r != null) r.sharedMaterial = NeedleMat(lamps.Night);
        }

        public bool LightsOn => lights;
        public bool Braking => brake;

        // MARK: Round 10 garage hooks (Garage/CarKit.cs)

        /// <summary>Round 10: called after the body's materials are filled (lamps change them): the body shop's window
        /// and lamp tint swap their slots here. Null for ordinary cars.</summary>
        public System.Action<Material[], VehicleLibrary.Slot[]> AfterFill;
        /// <summary>Round 10: lowers (negative) or lifts the sprung body over the wheels (metres): ride height.</summary>
        public float RideDrop;
        /// <summary>Round 10: told when a pooled view goes back to being a plain street car.</summary>
        public static System.Action<VehicleView> LookReset;
        /// <summary>Round 10: re-fills the body's materials now (after AfterFill changed).</summary>
        public void RefreshMaterials() { if (ghost == null) RefreshBody(); }
        /// <summary>Round 10: wheel i's steering pivot, its spinning child, and its rig point (model space).</summary>
        public Transform WheelPivot(int i) => wheels[i].t;
        public Transform WheelSpinner(int i) => wheels[i].t.GetChild(0);
        public Vector3 WheelRigPosition(int i) => wheels[i].p.Position;
        public float WheelRadius(int i) => wheels[i].p.Radius;
        public bool WheelIsLeft(int i) => wheels[i].p.Position.x < 0f;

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
                ForceNear();
                bodyFilter.sharedMesh = split != null ? split.Body : baseMesh;
                return;
            }
            ForceNear();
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

        Material rimMat;

        public void SetRims(RimSetup? rims)
        {
            rimMat = rims is RimSetup r ? VehicleLibrary.RimMaterial(r) : null;
            ApplyWheelMats();
        }

        void ApplyWheelMats()
        {
            for (int i = 0; i < wheelRenderers.Count; i++)
            {
                var (wr, _) = wheelRenderers[i];
                int wi = wheelFilters[i].mesh;
                var slots = farLook ? model.FarWheelSlots[wi] : model.WheelSlots[wi];
                wr.sharedMaterials = ghost != null ? Fill(slots.Length, ghost) : VehicleLibrary.Materials(slots, paint, rim: rimMat);
            }
        }

        // MARK: Distance look (round 5)

        /// <summary>The camera's position this frame (ChaseCamera sets it): cars far from it draw their far versions.</summary>
        public static Vector3 CameraPosition = new Vector3(1e6f, 0f, 0f);
        /// <summary>Distance-look thresholds (m): far beyond Far, near again inside Near.</summary>
        public const float FarAt = 24f, NearAt = 19f;
        bool farLook;
        Material[] farMats;
        public bool FarLook => farLook;

        void ForceNear()
        {
            if (!farLook) return;
            farLook = false;
            bodyFilter.sharedMesh = baseMesh;
            for (int i = 0; i < wheelFilters.Count; i++) wheelFilters[i].f.sharedMesh = model.Wheels[wheelFilters[i].mesh];
            ApplyWheelMats();
            if (ghost == null) RefreshBody();
        }

        void UpdateLook()
        {
            bool canFar = split == null && dented == null && ghost == null && needles == null && model.FarMesh != null;
            float d2 = (Root.transform.position - CameraPosition).sqrMagnitude;
            bool want = canFar && (farLook ? d2 > NearAt * NearAt : d2 > FarAt * FarAt);
            if (want == farLook) return;
            farLook = want;
            if (farLook && farMats == null) farMats = new Material[model.FarSlots.Length];
            bodyFilter.sharedMesh = farLook ? model.FarMesh : baseMesh;
            for (int i = 0; i < wheelFilters.Count; i++)
            {
                var (f, wi) = wheelFilters[i];
                f.sharedMesh = farLook ? model.FarWheels[wi] : model.Wheels[wi];
            }
            ApplyWheelMats();
            RefreshBody();
        }

        Material ghost;

        /// <summary>Draws the whole car see-through in one colour (Street Challenge ghosts).</summary>
        public void SetGhost(Material m)
        {
            ForceNear();
            ghost = m;
            bodyRenderer.sharedMaterials = Fill(model.Slots.Length, m);
            if (needleRenderers != null) foreach (var r in needleRenderers) if (r != null) r.enabled = false;
            PartMaterials(bodyRenderer.sharedMaterials);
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
            LookReset?.Invoke(this);   // round 10: the garage kit comes off
            ShowDamage(null);
            SetRims(null);
            for (int d = 0; d < 4; d++) SetDoor(d, 0f);
            UsePassengerDoors(false);
            SetTacoTruck(false);
            HasRider = false;
            posed = false;
            throttleIn = brakeIn = 0f;
            forcedSignal = signal = 0;
            washLeft = 0f;
            Dirt = 0f;
        }

        /// <summary>Place the car. speed in m/s (signed, forward +), steer -1..1 (0 for traffic: the
        /// wheels then follow the real turn).</summary>
        public void Pose(Vector3 position, float yaw, float speed, float steer, bool braking, bool lightsOn, float dt)
        {
            if (posed && (position - lastPos).sqrMagnitude > 25f) posed = false;     // teleported: no fake forces
            // Round 7: on raised ground (Paloma Canyon Road) the car rides the road's height and pitches with its slope.
            float ground = WorldGround.Height(position);
            if (ground != 0f || WorldGround.Height(position + Quaternion.Euler(0, yaw, 0) * Vector3.forward * (Length * 0.4f)) != 0f)
            {
                var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward * (Length * 0.4f);
                // Off the raised ground's edge a sample reads 0: use the height under the car there instead.
                float hf = WorldGround.Height(position + fwd), hb = WorldGround.Height(position - fwd);
                if (hf == 0f && ground > 0.3f) hf = ground;
                if (hb == 0f && ground > 0.3f) hb = ground;
                float slope = Mathf.Atan2(hf - hb, Length * 0.8f) * Mathf.Rad2Deg;
                position.y += ground;
                groundPitch = slope;
                Root.transform.SetPositionAndRotation(position, Quaternion.Euler(-slope, yaw, 0));
            }
            else { groundPitch = 0f; Root.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0)); }
            speedNow = speed;
            if (dt <= 0)
            {
                if (!posed) { ApplyBody(yaw); SteerWheels(steer, speed, 0f); }
                UpdateSignals(speed, 0f);
                SetLights(lightsOn, braking);
                UpdateNeedles(speed, 0f);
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
            UpdateSignals(speed, dt);
            SetLights(lightsOn, braking);
            UpdateLook();
            TickWash(dt);
            if (split != null) UpdateParts(dt);
            Taco?.Tick(dt);
            Exotic?.Tick(speed, braking, dt);
            UpdateNeedles(speed, dt);
        }

        // MARK: Instruments and the first-person points

        Transform[] needles;
        MeshRenderer[] needleRenderers;
        float rpmShown;
        static Mesh needleMesh;

        static Material NeedleMat(bool night) => night ? Mats.Glow("v.needle.on", new Color(1f, 0.35f, 0.1f), new Color(3f, 0.9f, 0.2f), 0.6f)
                                                       : Mats.Glow("v.needle.day", new Color(1f, 0.35f, 0.1f), new Color(0.9f, 0.25f, 0.05f), 0.6f);

        /// <summary>A thin double-sided needle along +y from the pivot (unit length).</summary>
        static Mesh NeedleMesh()
        {
            if (needleMesh != null) return needleMesh;
            needleMesh = new Mesh { name = "needle" };
            const float w = 0.06f;
            needleMesh.vertices = new[] { new Vector3(-w, -0.15f, 0), new Vector3(-w * 0.3f, 1f, 0), new Vector3(w * 0.3f, 1f, 0), new Vector3(w, -0.15f, 0) };
            needleMesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            needleMesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            needleMesh.RecalculateBounds();
            return needleMesh;
        }

        void EnsureNeedles()
        {
            if (needles != null || !hasGauges || bike) return;
            needles = new Transform[2];
            needleRenderers = new MeshRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject(i == 0 ? "Speedo" : "Tacho");
                go.transform.SetParent(body, false);
                go.transform.localPosition = (i == 0 ? speedoRig : tachoRig) + new Vector3(0f, 0f, -0.006f);
                go.transform.localScale = Vector3.one * gaugeR * 0.85f;
                go.AddComponent<MeshFilter>().sharedMesh = NeedleMesh();
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = NeedleMat(lamps.Night);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                needles[i] = go.transform;
                needleRenderers[i] = r;
            }
        }

        /// <summary>Speedometer: 0..260 km/h over 270 degrees. Rev counter: idle at rest, climbing through each of six gears.</summary>
        void UpdateNeedles(float speed, float dt)
        {
            if (needles == null) return;
            float v = Mathf.Abs(speed);
            SpeedoAngle = Mathf.Lerp(-135f, 135f, Mathf.Clamp01(v * 3.6f / 260f));
            float[] tops = Gears;
            float lo = 0f, rpm = 0.12f;
            for (int g = 0; g < tops.Length; g++)
            {
                if (v <= tops[g] || g == tops.Length - 1) { rpm = Mathf.Lerp(g == 0 ? 0.12f : 0.42f, 0.9f, Mathf.Clamp01((v - lo) / (tops[g] - lo))); break; }
                lo = tops[g];
            }
            rpm = Mathf.Max(rpm, 0.12f + 0.6f * throttleIn * (v < 1f ? 1f : 0.2f));
            rpmShown = dt > 0f ? Mathf.Lerp(rpmShown, rpm, 1f - Mathf.Exp(-dt * 8f)) : rpm;
            TachoAngle = Mathf.Lerp(-135f, 135f, rpmShown);
            // Clockwise as the driver sees it (looking along +z): a negative turn about z.
            needles[0].localRotation = Quaternion.Euler(0f, 0f, -SpeedoAngle);
            needles[1].localRotation = Quaternion.Euler(0f, 0f, -TachoAngle);
        }

        static readonly float[] Gears = { 9f, 17f, 26f, 36f, 48f, 75f };
        /// <summary>Needle angles in degrees (-135 at rest .. +135 flat out).</summary>
        public float SpeedoAngle { get; private set; } = -135f;
        public float TachoAngle { get; private set; } = -135f;
        public bool HasNeedles => needles != null;

        /// <summary>The driver's eyes (world): the cockpit camera's position. Falls back to above the seat.</summary>
        public Vector3 CockpitEyeWorld => body.TransformPoint(hasEye ? eyeRig : seatRig + new Vector3(0f, 0.66f, -0.1f));
        /// <summary>On the bonnet ahead of the windshield, on the centre line (the bonnet camera).</summary>
        public Vector3 BonnetWorld
        {
            get
            {
                var e = hasEye ? eyeRig : seatRig + new Vector3(0f, 0.66f, -0.1f);
                var b = model.Bounds;
                return body.TransformPoint(new Vector3(0f, e.y - 0.12f, Mathf.Min(e.z + 1.4f, b.max.z + 0.1f)));
            }
        }
        public Quaternion BodyRotation => body.rotation;
        public bool HasCockpit => hasEye && !bike;

        const float StandLean = 9f;

        static float Spring(float x, ref float v, float target, float hz, float zeta, float dt)
        {
            float w = hz * Mathf.PI * 2f;
            v += (w * w * (target - x) - 2f * zeta * w * v) * dt;
            return x + v * dt;
        }

        /// <summary>Round 7: the road's slope under the car (degrees, nose up positive), 0 on flat streets.</summary>
        float groundPitch;

        void ApplyBody(float yaw)
        {
            if (bike)
            {
                Root.transform.rotation = Quaternion.Euler(-groundPitch, yaw, lean);
                body.localRotation = Quaternion.Euler(pitch, 0, 0);
                body.localPosition = Vector3.zero;
                if (Wheelie > 0.05f || Wheelie < -0.05f)
                {
                    // Round 9: pivot about the rear tyre's contact (wheelie) or the front's (stoppie).
                    var contact = new Vector3(0f, 0f, Wheelie > 0f ? wheelRear : wheelFront);
                    var before = Root.transform.TransformPoint(contact);
                    Root.transform.rotation = Quaternion.Euler(-groundPitch - Wheelie, yaw, lean);
                    Root.transform.position += before - Root.transform.TransformPoint(contact);
                }
            }
            else
            {
                body.localRotation = Quaternion.Euler(pitch, 0, roll);
                body.localPosition = new Vector3(0, heave + RideDrop, 0);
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

        // MARK: Round 8 - the taco truck conversion (Vehicles/TacoTruck.cs)

        /// <summary>The Tacoluna kitchen box on this van (null when it's a plain van).</summary>
        public TacoTruckKit Taco { get; private set; }

        /// <summary>Fits (or removes) the taco truck's box, livery, hatch and menu: the player's own van while they own
        /// the taco truck business. The hatch is on the kerb side.</summary>
        public void SetTacoTruck(bool on)
        {
            if (on == (Taco != null) || bike) return;
            if (on) { ForceNear(); Taco = new TacoTruckKit(body, model.Bounds, -DoorSide); }
            else { Taco.Destroy(); Taco = null; }
        }

        // MARK: Doors and steering wheel (cut from the body mesh when first needed)
        //
        // Round 8: every side door can be cut out, not just the driver's. Door ids: 0 the driver's (front, left), 1 the
        // front passenger's (right), 3 the rear passenger's on the kerb side (right; four-door bodies only), 2 the rear
        // door behind the driver (cut with the others, kept shut). Seats: 0 the driver, 1 the front passenger (the
        // driver's seat mirrored), 2 the rear seat on the kerb side (falls back to seat 1 in a two-door). A car keeps
        // the driver-only cut (fewer draw calls) until someone uses a passenger door (`UsePassengerDoors`), then swaps to
        // the all-doors cut; four-door bodies use the same front door line either way, so the swap doesn't show.

        sealed class DoorCut
        {
            public Mesh Mesh;
            public int[] Subs;
            public Vector3 Hinge;
            public float Side, Rear, Front, Top;
        }

        sealed class Split
        {
            public Mesh Body, Wheel, Jamb;
            public int[][] BodyTris;
            /// <summary>Round 6: the body sub-mesh (material) each sub-mesh of the wheel and jamb parts uses - the parts
            /// carry only the sub-meshes they need (fewer draw calls).</summary>
            public int[] WheelSubs, JambSubs;
            public Vector3 WheelCentre;
            public readonly DoorCut[] Doors = new DoorCut[4];
        }

        /// <summary>Rear bench z (model metres, Tools/vehicles cockpit(rear=...)) of the bodies that have one, and whether
        /// they have rear doors (a convertible's rear bench is reached through the front door).</summary>
        static readonly Dictionary<string, (float z, bool doors)> rearSeats = new Dictionary<string, (float, bool)>
        {
            ["meridian"] = (-0.85f, true), ["haulmark"] = (-0.25f, true), ["pipit"] = (-0.95f, true), ["bastion"] = (-0.85f, true),
            ["metrocab"] = (-0.85f, true), ["aerin"] = (-0.9f, true), ["seabreeze"] = (-0.95f, false),
            // Round 9: the four-door fast saloons.
            ["vierling"] = (-0.9f, true), ["regent"] = (-0.95f, true), ["overdrive"] = (-0.88f, true), ["lumen"] = (-0.95f, true),
        };

        static readonly Dictionary<string, Split> splits = new Dictionary<string, Split>();
        static readonly Dictionary<string, Split> splitsAll = new Dictionary<string, Split>();
        Split split;
        bool splitAll;
        readonly Transform[] doorPivots = new Transform[4];
        readonly MeshRenderer[] doorRenderers = new MeshRenderer[4];
        readonly Material[][] doorMats = new Material[4][];
        Transform swPivot;
        MeshRenderer swRenderer, jambRenderer;
        Material[] swMats, jambMats;
        readonly float[] doorOpen = new float[4];

        /// <summary>The door, wheel and jamb parts take their materials from the body's (by sub-mesh), no allocation.</summary>
        void PartMaterials(Material[] from)
        {
            if (split == null) return;
            void Set(MeshRenderer r, Material[] mats, int[] subs)
            {
                if (r == null || mats == null || subs == null) return;
                for (int i = 0; i < subs.Length; i++) mats[i] = subs[i] < from.Length ? from[subs[i]] : from[0];
                r.sharedMaterials = mats;
            }
            for (int d = 0; d < 4; d++) if (split.Doors[d] != null) Set(doorRenderers[d], doorMats[d], split.Doors[d].Subs);
            Set(swRenderer, swMats, split.WheelSubs);
            Set(jambRenderer, jambMats, split.JambSubs);
        }

        /// <summary>Driver's door: 0 shut .. 1 open (about 68 degrees on its front hinge).</summary>
        public float DoorOpen
        {
            get => doorOpen[0];
            set => SetDoor(0, value);
        }

        /// <summary>Door `door` (0 driver, 1 front passenger, 2 rear left, 3 rear right): 0 shut .. 1 open.</summary>
        public float GetDoor(int door) => door >= 0 && door < 4 ? doorOpen[door] : 0f;

        public void SetDoor(int door, float value)
        {
            if (door < 0 || door > 3 || bike) return;
            value = Mathf.Clamp01(value);
            if (door != 0 && value > 0f) UsePassengerDoors(true);
            doorOpen[door] = value;
            if (doorOpen[door] > 0f) EnsureSplit();
            if (split != null && doorPivots[door] != null && split.Doors[door] != null)
                doorPivots[door].localRotation = ExoticKit.DoorRotation(ModelName, split.Doors[door].Side, doorOpen[door]);
        }

        /// <summary>Round 8: cut every side door (true) - before a passenger opens one - or go back to the driver-only
        /// cut once they're all shut (false; ignored while a passenger door is open).</summary>
        public void UsePassengerDoors(bool on)
        {
            if (bike) return;
            if (!on && (doorOpen[1] > 0f || doorOpen[2] > 0f || doorOpen[3] > 0f)) return;
            if (on == splitAll) return;
            splitAll = on;
            if (split != null) { TearDownParts(); split = null; EnsureSplit(); }
        }

        public bool PassengerDoorsCut => splitAll && split != null;
        public bool HasDoor => !bike;
        /// <summary>A rear seat (the rideshare rider's) and whether it has its own doors.</summary>
        public bool HasRearSeat => !bike && rearSeats.ContainsKey(ModelName);
        public bool HasRearDoors => !bike && rearSeats.TryGetValue(ModelName, out var r) && r.doors;
        /// <summary>+1 if the driver's door is on the right (+x), -1 on the left.</summary>
        public float DoorSide => Seat.x >= 0f ? 1f : -1f;
        /// <summary>The side door `door` is on (+1 right, -1 left).</summary>
        public float DoorSideOf(int door) => door == 0 || door == 2 ? DoorSide : -DoorSide;
        /// <summary>The door someone uses to reach `seat` (see the MARK above).</summary>
        public int DoorForSeat(int seat) => seat <= 0 ? 0 : seat == 2 && HasRearDoors ? 3 : 1;
        float RearZ => rearSeats.TryGetValue(ModelName, out var r) ? r.z : seatRig.z;
        /// <summary>The model-space hip point of `seat` (0 driver, 1 front passenger, 2 rear kerb side).</summary>
        public Vector3 SeatLocal(int seat)
        {
            if (seat <= 0 || bike) return bike ? Seat + new Vector3(0f, 0.07f, 0f) : Seat;
            if (seat == 2 && HasRearSeat) return new Vector3(-Seat.x * 0.94f, Seat.y + 0.03f, RearZ);
            return new Vector3(-Seat.x, Seat.y, Seat.z);
        }
        public Vector3 SeatWorldOf(int seat) => seat <= 0 ? SeatWorld : body.TransformPoint(SeatLocal(seat));

        /// <summary>Where someone stands to open the driver's door (world, on the road, behind the door's swing).</summary>
        public Vector3 DoorStandWorld => DoorStandWorldOf(0);

        public Vector3 DoorStandWorldOf(int door)
        {
            var b = model.Bounds;
            if (bike) return Root.transform.TransformPoint(new Vector3(-0.62f, 0f, Seat.z - 0.05f));
            var cut = split != null ? split.Doors[door] : null;
            float rear = cut != null ? cut.Rear : DoorRange(door, out _);
            return Root.transform.TransformPoint(new Vector3(DoorSideOf(door) * (b.extents.x + 0.4f), 0f, rear - 0.24f));
        }

        /// <summary>Where a driver getting out stands once clear of the seat, beside the open door (world, road level).</summary>
        public Vector3 DoorOutWorld => DoorOutWorldOf(0);

        public Vector3 DoorOutWorldOf(int door)
        {
            var b = model.Bounds;
            if (bike) return Root.transform.TransformPoint(new Vector3(-0.6f, 0f, Seat.z - 0.05f));
            float z = door >= 2 ? RearZ : seatRig.z;
            return Root.transform.TransformPoint(new Vector3(DoorSideOf(door) * (b.extents.x + 0.36f), 0f, z - 0.05f));
        }

        /// <summary>Half the body's length and width (for walking round it).</summary>
        public Vector2 HalfSize => new Vector2(model.Bounds.extents.x, model.Bounds.extents.z);
        public Vector3 CentreWorld => Root.transform.TransformPoint(new Vector3(0f, 0f, model.Bounds.center.z));

        /// <summary>The outside door handle (world; moves with the door).</summary>
        public Vector3 DoorHandleWorld => DoorPoint(0, new Vector3(0.03f, 0f, 0.15f), 0.6f);
        /// <summary>The inside of the door near its rear edge, where a seated driver pulls it shut.</summary>
        public Vector3 DoorInsideWorld => DoorPoint(0, new Vector3(-0.1f, 0f, 0.28f), 0.55f);
        /// <summary>The top of the door's rear edge (where a hand pushes it shut from outside).</summary>
        public Vector3 DoorEdgeWorld => DoorPoint(0, new Vector3(0.02f, 0f, 0.03f), 0.92f);
        public Vector3 DoorHandleWorldOf(int door) => DoorPoint(door, new Vector3(0.03f, 0f, 0.15f), 0.6f);
        public Vector3 DoorInsideWorldOf(int door) => DoorPoint(door, new Vector3(-0.1f, 0f, 0.28f), 0.55f);
        public Vector3 DoorEdgeWorldOf(int door) => DoorPoint(door, new Vector3(0.02f, 0f, 0.03f), 0.92f);

        /// <summary>A door's z range (model metres): front edge returned, rear edge out. Four-door bodies get a shorter
        /// front door and a rear door from its rear edge to the rear wheel arch.</summary>
        float DoorRange(int door, out float front)
        {
            float zf = float.MaxValue, zr = float.MinValue, rr = 0.33f;
            foreach (var (_, p) in wheels)
            {
                rr = p.Radius;
                if (p.Front) zf = Mathf.Min(zf, p.Position.z); else zr = Mathf.Max(zr, p.Position.z);
            }
            var b = model.Bounds;
            if (zf == float.MaxValue) zf = b.max.z - 0.9f;
            if (zr == float.MinValue) zr = b.min.z + 0.9f;
            return CutRange(door, seatRig, zf, zr, rr, HasRearDoors, RearZ, out front);
        }

        static float CutRange(int door, Vector3 seat, float zf, float zr, float rr, bool fourDoor, float rearZ, out float front)
        {
            float doorFront = Mathf.Min(seat.z + 0.95f, zf - rr - 0.1f);
            float doorRear = Mathf.Max(seat.z - 0.5f, zr + rr + 0.1f);
            if (fourDoor)
            {
                // A shorter front door (its rear edge just behind the front seat's back) and a rear door to the wheel arch.
                doorRear = Mathf.Max(Mathf.Min(seat.z - 0.32f, rearZ + 0.45f), zr + rr + 0.1f);
                if (door >= 2)
                {
                    front = doorRear - 0.012f;
                    return Mathf.Min(front - 0.45f, Mathf.Max(rearZ - 0.55f, zr + rr + 0.06f));
                }
            }
            front = doorFront;
            return doorRear;
        }

        /// <summary>A point on a door: x outward, z forward from the rear edge (model metres), y as a fraction of the way
        /// from the sill to the top of the door.</summary>
        Vector3 DoorPoint(int door, Vector3 off, float yFrac)
        {
            var b = model.Bounds;
            if (bike) return Root.transform.TransformPoint(Handlebar);
            var cut = split != null ? split.Doors[door] : null;
            float side = DoorSideOf(door);
            if (cut == null || doorPivots[door] == null)
            {
                float rear = DoorRange(door, out _) + 0.05f, top = b.max.y * 0.78f;
                return body.TransformPoint(new Vector3(side * (b.extents.x + off.x), Mathf.Lerp(0.35f, top, yFrac), rear + off.z));
            }
            float y = Mathf.Lerp(0.35f, cut.Top, yFrac);
            var local = new Vector3(cut.Hinge.x + cut.Side * (0.04f + off.x), y, cut.Rear + off.z) - cut.Hinge;
            return doorPivots[door].TransformPoint(local);
        }

        void TearDownParts()
        {
            void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }
            for (int d = 0; d < 4; d++)
            {
                if (doorPivots[d] != null) Kill(doorPivots[d].gameObject);
                doorPivots[d] = null; doorRenderers[d] = null; doorMats[d] = null;
            }
            if (swPivot != null) Kill(swPivot.gameObject);
            if (jambRenderer != null) Kill(jambRenderer.gameObject);
            swPivot = null; swRenderer = null; jambRenderer = null; swMats = null; jambMats = null;
        }

        void EnsureSplit()
        {
            if (split != null || bike) return;
            ForceNear();
            var cache = splitAll ? splitsAll : splits;
            if (!cache.TryGetValue(model.Name, out split))
            {
                split = BuildSplit(model, baseMesh, seatRig, SteeringWheel, wheelRadiusRig, hasWheelRig, wheels, splitAll, HasRearDoors, RearZ);
                cache[model.Name] = split;
            }
            if (split == null) return;
            if (dented != null && bodyFilter.sharedMesh == dented)
                for (int k = 0; k < split.BodyTris.Length; k++) dented.SetTriangles(split.BodyTris[k], k, false);
            else bodyFilter.sharedMesh = split.Body;
            for (int d = 0; d < 4; d++)
            {
                var cut = split.Doors[d];
                if (cut == null) continue;
                var pivot = new GameObject(d == 0 ? "Door" : "Door" + d).transform;
                pivot.SetParent(body, false);
                pivot.localPosition = cut.Hinge;
                var dgo = new GameObject("Panel");
                dgo.transform.SetParent(pivot, false);
                dgo.AddComponent<MeshFilter>().sharedMesh = cut.Mesh;
                doorRenderers[d] = dgo.AddComponent<MeshRenderer>();
                doorMats[d] = new Material[cut.Subs.Length];
                doorPivots[d] = pivot;
                pivot.localRotation = ExoticKit.DoorRotation(ModelName, cut.Side, doorOpen[d]);
            }
            if (split.Wheel != null)
            {
                swPivot = new GameObject("SteeringWheel").transform;
                swPivot.SetParent(body, false);
                swPivot.localPosition = split.WheelCentre;
                var sgo = new GameObject("Rim");
                sgo.transform.SetParent(swPivot, false);
                sgo.AddComponent<MeshFilter>().sharedMesh = split.Wheel;
                swRenderer = sgo.AddComponent<MeshRenderer>();
                swMats = new Material[split.WheelSubs.Length];
                swRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (split.Jamb != null)
            {
                // Round 6: the door openings' jambs, sills, headers and floor (solid with a door open).
                var jgo = new GameObject("Jamb");
                jgo.transform.SetParent(body, false);
                jgo.AddComponent<MeshFilter>().sharedMesh = split.Jamb;
                jambRenderer = jgo.AddComponent<MeshRenderer>();
                jambMats = new Material[split.JambSubs.Length];
                jambRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            PartMaterials(bodyRenderer.sharedMaterials);
            if (ghost != null) SetGhost(ghost);
        }

        /// <summary>Show the turning steering wheel (the player's car).</summary>
        public void PrepareInterior() { EnsureSplit(); EnsureNeedles(); }

        void UpdateParts(float dt)
        {
            if (swPivot != null) swPivot.localRotation = Quaternion.Euler(0f, 0f, -SteeringWheelAngle);
        }

        static Split BuildSplit(VehicleLibrary.Model m, Mesh mesh, Vector3 seat, Vector3 sw, float swR, bool hasWheel, List<(Transform t, VehicleLibrary.RigPoint p)> wheels,
                                bool all, bool fourDoor, float rearZ)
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
            // The doors to cut: (side, front, rear).
            int nd = all ? (fourDoor ? 4 : 2) : 1;
            var dSide = new float[4]; var dFront = new float[4]; var dRear = new float[4];
            for (int d = 0; d < nd; d++)
            {
                dSide[d] = d == 0 || d == 2 ? side : -side;
                dRear[d] = CutRange(d, seat, zf, zr, rr, fourDoor, rearZ, out dFront[d]);
            }
            float yMin = rr * 0.6f, yMax = b.max.y - 0.05f;
            float xMin = b.extents.x * 0.45f;
            int subs = mesh.subMeshCount;
            var bodyTris = new int[subs][];
            var doorTris = new List<int>[4][];
            for (int d = 0; d < 4; d++) { doorTris[d] = new List<int>[subs]; for (int k = 0; k < subs; k++) doorTris[d][k] = new List<int>(); }
            var wheelTris = new List<int>[subs];
            var doorTop = new float[4]; var hingeX = new float[4]; var doorCount = new int[4];
            var uvs = mesh.uv;
            for (int k = 0; k < subs; k++)
            {
                var idx = mesh.GetTriangles(k);
                var keep = new List<int>(idx.Length);
                wheelTris[k] = new List<int>();
                var subSlot = m.Slots[k];
                bool atlas = subSlot == VehicleLibrary.Slot.Atlas;
                for (int t = 0; t < idx.Length; t += 3)
                {
                    int i0 = idx[t], i1 = idx[t + 1], i2 = idx[t + 2];
                    Vector3 a = verts[i0], c1 = verts[i1], c2 = verts[i2];
                    // Round 6: inside the merged atlas sub-mesh the UV tells which part a triangle was.
                    var slot = atlas ? VehicleLibrary.AtlasSlotOf(uvs[i0]) : subSlot;
                    bool doorSlot = slot == VehicleLibrary.Slot.Paint || slot == VehicleLibrary.Slot.Glass || slot == VehicleLibrary.Slot.Trim || slot == VehicleLibrary.Slot.Chrome
                                    || slot == VehicleLibrary.Slot.Livery || slot == VehicleLibrary.Slot.Livery2;
                    // The door card (the body's inner skin, facing in) swings with the door too.
                    bool cardSlot = slot == VehicleLibrary.Slot.Dash;
                    if (hasWheel && slot == VehicleLibrary.Slot.Trim
                        && (a - sw).sqrMagnitude < 0.04f && (c1 - sw).sqrMagnitude < 0.04f && (c2 - sw).sqrMagnitude < 0.04f)
                    {
                        wheelTris[k].Add(i0); wheelTris[k].Add(i1); wheelTris[k].Add(i2);
                        continue;
                    }
                    bool taken = false;
                    if (doorSlot || cardSlot)
                    {
                        var n = norms[i0] + norms[i1] + norms[i2];
                        for (int d = 0; d < nd && !taken; d++)
                        {
                            float s = dSide[d];
                            bool inside = true;
                            for (int q = 0; q < 3 && inside; q++)
                            {
                                var v = q == 0 ? a : q == 1 ? c1 : c2;
                                inside = v.x * s > xMin && v.z < dFront[d] && v.z > dRear[d] && v.y > yMin && v.y < yMax;
                            }
                            if (!inside) continue;
                            if (!(doorSlot ? n.x * s > 0.35f * n.magnitude : n.x * s < -0.35f * n.magnitude && Mathf.Min(a.x * s, Mathf.Min(c1.x * s, c2.x * s)) > b.extents.x * 0.7f)) continue;
                            doorTris[d][k].Add(i0); doorTris[d][k].Add(i1); doorTris[d][k].Add(i2);
                            doorTop[d] = Mathf.Max(doorTop[d], Mathf.Max(a.y, Mathf.Max(c1.y, c2.y)));
                            hingeX[d] = s > 0 ? Mathf.Max(hingeX[d], Mathf.Max(a.x, Mathf.Max(c1.x, c2.x))) : Mathf.Min(hingeX[d], Mathf.Min(a.x, Mathf.Min(c1.x, c2.x)));
                            doorCount[d]++;
                            taken = true;
                        }
                    }
                    if (taken) continue;
                    keep.Add(i0); keep.Add(i1); keep.Add(i2);
                }
                bodyTris[k] = keep.ToArray();
            }
            if (doorCount[0] < 6) return null;
            // A door with too few triangles to be one goes back into the body.
            for (int d = 1; d < nd; d++)
            {
                if (doorCount[d] >= 6) continue;
                for (int k = 0; k < subs; k++)
                {
                    if (doorTris[d][k].Count == 0) continue;
                    var l = new List<int>(bodyTris[k]); l.AddRange(doorTris[d][k]); bodyTris[k] = l.ToArray();
                    doorTris[d][k].Clear();
                }
                doorCount[d] = 0;
            }
            var split = new Split { BodyTris = bodyTris, WheelCentre = sw };
            split.Body = Object.Instantiate(mesh);
            split.Body.name = mesh.name + (all ? " (doorless)" : " (driver door cut)");
            for (int k = 0; k < subs; k++) split.Body.SetTriangles(bodyTris[k], k, false);
            int paintSub = System.Array.IndexOf(m.Slots, VehicleLibrary.Slot.Paint);
            if (paintSub < 0) paintSub = System.Array.IndexOf(m.Slots, VehicleLibrary.Slot.Livery);
            int atlasSub = System.Array.IndexOf(m.Slots, VehicleLibrary.Slot.Atlas);
            int glassSub = System.Array.IndexOf(m.Slots, VehicleLibrary.Slot.Glass);
            var jamb = new PartMesh(null, null, null, Vector3.zero);
            for (int d = 0; d < nd; d++)
            {
                if (doorCount[d] < 6) continue;
                var cut = new DoorCut { Side = dSide[d], Rear = dRear[d], Front = dFront[d], Top = doorTop[d] };
                // The hinge on the door's front edge (every door here is front-hinged).
                cut.Hinge = new Vector3(hingeX[d] - dSide[d] * 0.04f, 0f, dFront[d]);
                var door = new PartMesh(verts, norms, uvs, cut.Hinge);
                for (int k = 0; k < subs; k++) door.Copy(k, doorTris[d][k]);
                var seatHere = d >= 2 ? new Vector3(seat.x, seat.y, rearZ) : seat;
                if (paintSub >= 0 && atlasSub >= 0)
                    Openings(verts, doorTris[d], glassSub, paintSub, atlasSub, dSide[d], dRear[d], dFront[d], doorTop[d], seatHere, b, cut.Hinge, door, jamb);
                cut.Mesh = door.Bake(mesh.name + " door" + d, out cut.Subs);
                split.Doors[d] = cut;
            }
            if (jamb.Count > 0) split.Jamb = jamb.Bake("jamb", out split.JambSubs);
            bool anyWheel = false;
            foreach (var l in wheelTris) anyWheel |= l.Count > 0;
            if (anyWheel)
            {
                var wheel = new PartMesh(verts, norms, uvs, sw);
                for (int k = 0; k < subs; k++) wheel.Copy(k, wheelTris[k]);
                split.Wheel = wheel.Bake(mesh.name + " wheel", out split.WheelSubs);
            }
            return split;
        }

        /// <summary>
        /// Round 6: what a cut-out door leaves behind, so the opening looks solid from outside and in. The body gets
        /// the hinge-pillar and lock-pillar faces (painted, the door's depth deep), the header over the window, a sill
        /// with a dark scuff plate and a carpeted floor across to the tunnel; the door gets its own depth - front, rear
        /// and bottom edges, the window ledge (rubber) and an inner card - all following the door skin's measured
        /// profile (outer half-width per height). Adds to `j` (body space, sub-meshes paint and atlas).
        /// </summary>
        static void Openings(Vector3[] verts, List<int>[] doorTris, int glassSub, int paintSub, int atlasSub, float side,
                             float rear, float front, float top, Vector3 seat, Bounds b, Vector3 hinge, PartMesh door, PartMesh j)
        {
            // The door skin's outer half-width per height (14 bands), from its own vertices.
            const int Bands = 14;
            float yBot = float.MaxValue, belt = float.MaxValue;
            for (int k = 0; k < doorTris.Length; k++)
                foreach (int i in doorTris[k])
                {
                    yBot = Mathf.Min(yBot, verts[i].y);
                    if (k == glassSub) belt = Mathf.Min(belt, verts[i].y);
                }
            if (yBot >= top) return;
            if (belt == float.MaxValue || belt < yBot + 0.2f) belt = Mathf.Lerp(yBot, top, 0.55f);
            float band = (top - yBot) / Bands;
            // per height band: the outermost door-skin vertex within a slice of z (the edge being modelled), gaps
            // filled from the neighbours, then a 3-band median (a mirror housing or a handle doesn't spike it)
            float[] Profile(float z0, float z1)
            {
                var xo = new float[Bands + 1];
                var has = new bool[Bands + 1];
                for (int k = 0; k < doorTris.Length; k++)
                    foreach (int i in doorTris[k])
                    {
                        var v = verts[i];
                        if (v.z < z0 || v.z > z1) continue;
                        int bi = Mathf.Clamp(Mathf.RoundToInt((v.y - yBot) / band), 0, Bands);
                        float x = v.x * side;
                        if (!has[bi] || x > xo[bi]) { xo[bi] = x; has[bi] = true; }
                    }
                for (int i = 0; i <= Bands; i++)
                {
                    if (has[i]) continue;
                    int lo = i - 1, hi = i + 1;
                    while (lo >= 0 && !has[lo]) lo--;
                    while (hi <= Bands && !has[hi]) hi++;
                    xo[i] = lo >= 0 && hi <= Bands ? Mathf.Lerp(xo[lo], xo[hi], (i - lo) / (float)(hi - lo)) : lo >= 0 ? xo[lo] : hi <= Bands ? xo[hi] : b.extents.x;
                }
                var med = new float[Bands + 1];
                for (int i = 0; i <= Bands; i++)
                {
                    float a0 = xo[Mathf.Max(0, i - 1)], a1 = xo[i], a2 = xo[Mathf.Min(Bands, i + 1)];
                    med[i] = Mathf.Max(Mathf.Min(a0, a1), Mathf.Min(Mathf.Max(a0, a1), a2));
                }
                return med;
            }
            var xRear = Profile(rear - 0.05f, rear + 0.25f);
            var xFront = Profile(front - 0.25f, front + 0.05f);
            var xAll = Profile(rear - 0.05f, front + 0.05f);
            float XP(float[] xo, float y)
            {
                float f = Mathf.Clamp((y - yBot) / band, 0f, Bands);
                int i = Mathf.Min((int)f, Bands - 1);
                return Mathf.Lerp(xo[i], xo[i + 1], f - i);
            }
            float X(float y) => XP(xAll, y);
            const float Depth = 0.085f;           // door and pillar depth
            var trim = VehicleLibrary.AtlasUv(VehicleLibrary.Slot.Trim);
            var carpet = VehicleLibrary.AtlasUv(VehicleLibrary.Slot.Seat);
            var card = VehicleLibrary.AtlasUv(VehicleLibrary.Slot.Dash);
            var plate = VehicleLibrary.AtlasUv(VehicleLibrary.Slot.Carbon);      // dark scuff plate
            Vector3 P(float x, float y, float z) => new Vector3(side * x, y, z);
            var outward = new Vector3(side, 0f, 0f);

            // --- the body: pillars, header, sill, floor
            float sill = Mathf.Clamp(seat.y - 0.24f, yBot + 0.07f, belt - 0.15f);
            float floorY = Mathf.Max(yBot + 0.02f, sill - 0.09f);
            float zf = front - 0.004f, zr = rear + 0.004f;
            for (int i = 0; i < Bands; i++)
            {
                float y0 = yBot + band * i, y1 = y0 + band;
                if (y1 <= sill) continue;
                y0 = Mathf.Max(y0, sill);
                float f0 = XP(xFront, y0) - 0.006f, f1 = XP(xFront, y1) - 0.006f;
                float r0 = XP(xRear, y0) - 0.006f, r1 = XP(xRear, y1) - 0.006f;
                // hinge pillar (faces the rear) and lock pillar (faces the front), painted like the car
                j.Quad(paintSub, P(f0, y0, zf), P(f0 - Depth, y0, zf), P(f1 - Depth, y1, zf), P(f1, y1, zf), Vector3.back, Vector2.zero);
                j.Quad(paintSub, P(r0, y0, zr), P(r0 - Depth, y0, zr), P(r1 - Depth, y1, zr), P(r1, y1, zr), Vector3.forward, Vector2.zero);
                // rubber seal strip along the inner edge of both pillars
                j.Quad(atlasSub, P(f0 - Depth, y0, zf), P(f0 - Depth, y0, zf + 0.02f), P(f1 - Depth, y1, zf + 0.02f), P(f1 - Depth, y1, zf), -outward, trim);
                j.Quad(atlasSub, P(r0 - Depth, y0, zr), P(r0 - Depth, y0, zr - 0.02f), P(r1 - Depth, y1, zr - 0.02f), P(r1 - Depth, y1, zr), -outward, trim);
            }
            // header over the opening (faces down)
            float ht = X(top) - 0.006f;
            j.Quad(paintSub, P(ht, top - 0.002f, zr), P(ht - Depth, top - 0.002f, zr), P(ht - Depth, top - 0.002f, zf), P(ht, top - 0.002f, zf), Vector3.down, Vector2.zero);
            // sill: painted outer face (behind the shut door), scuff plate on top, inner face down to the floor
            float sx = X(sill) - 0.012f;
            j.Quad(paintSub, P(sx, yBot + 0.01f, zr), P(sx, sill, zr), P(sx, sill, zf), P(sx, yBot + 0.01f, zf), outward, Vector2.zero);
            j.Quad(atlasSub, P(sx, sill, zr), P(sx - Depth - 0.05f, sill, zr), P(sx - Depth - 0.05f, sill, zf), P(sx, sill, zf), Vector3.up, plate);
            j.Quad(atlasSub, P(sx - Depth - 0.05f, sill, zr), P(sx - Depth - 0.05f, floorY, zr), P(sx - Depth - 0.05f, floorY, zf), P(sx - Depth - 0.05f, sill, zf), -outward, carpet);
            // sill ends (closing the box against the pillars)
            j.Quad(paintSub, P(sx, yBot + 0.01f, zf), P(sx, sill, zf), P(sx - Depth - 0.05f, sill, zf), P(sx - Depth - 0.05f, yBot + 0.01f, zf), Vector3.back, Vector2.zero);
            j.Quad(paintSub, P(sx, yBot + 0.01f, zr), P(sx, sill, zr), P(sx - Depth - 0.05f, sill, zr), P(sx - Depth - 0.05f, yBot + 0.01f, zr), Vector3.forward, Vector2.zero);
            // floor: carpet from the sill across to the middle of the car, the length of the opening
            float fx = sx - Depth - 0.05f;
            j.Quad(atlasSub, P(fx, floorY, zr - 0.1f), P(0.02f, floorY, zr - 0.1f), P(0.02f, floorY, zf + 0.15f), P(fx, floorY, zf + 0.15f), Vector3.up, carpet);

            // --- the door: its depth and inner card (door space = body space minus the hinge)
            var o = -hinge;
            float dr = rear + 0.006f, df = front - 0.006f;
            for (int i = 0; i < Bands; i++)
            {
                float y0 = yBot + band * i, y1 = y0 + band;
                float a0 = X(y0), a1 = X(y1);
                bool glass = y0 >= belt;
                // rear (lock) and front (hinge) edges: painted below the window; above it only a thin rubber
                // channel round the glass
                float d0 = glass ? 0.02f : Depth, d1 = glass ? 0.02f : Depth;
                int edgeSub = glass ? atlasSub : paintSub;
                var edgeUv = glass ? trim : Vector2.zero;
                float er0 = XP(xRear, y0), er1 = XP(xRear, y1), ef0 = XP(xFront, y0), ef1 = XP(xFront, y1);
                door.Quad(edgeSub, P(er0, y0, dr) + o, P(er0 - d0, y0, dr) + o, P(er1 - d1, y1, dr) + o, P(er1, y1, dr) + o, Vector3.back, edgeUv);
                door.Quad(edgeSub, P(ef0, y0, df) + o, P(ef0 - d0, y0, df) + o, P(ef1 - d1, y1, df) + o, P(ef1, y1, df) + o, Vector3.forward, edgeUv);
                if (glass) continue;
                // inner card, below the window
                float c1 = Mathf.Min(y1, belt);
                door.Quad(atlasSub, P(a0 - Depth, y0, dr) + o, P(a0 - Depth, y0, df) + o, P(X(c1) - Depth, c1, df) + o, P(X(c1) - Depth, c1, dr) + o, -outward, card);
            }
            // bottom edge (faces down) and the window ledge (faces up, rubber)
            float xb = X(yBot);
            door.Quad(paintSub, P(xb, yBot, dr) + o, P(xb - Depth, yBot, dr) + o, P(xb - Depth, yBot, df) + o, P(xb, yBot, df) + o, Vector3.down, Vector2.zero);
            float xl = X(belt);
            door.Quad(atlasSub, P(xl, belt, dr) + o, P(xl - Depth, belt, dr) + o, P(xl - Depth, belt, df) + o, P(xl, belt, df) + o, Vector3.up, trim);
        }

        /// <summary>A compact mesh from some triangles of the body plus extra quads: only the sub-meshes that have
        /// triangles, positioned relative to `origin`. `Src` keeps each sub-mesh's body sub-mesh (its material).</summary>
        sealed class PartMesh
        {
            readonly Vector3[] verts, norms;
            readonly Vector2[] uvs;
            readonly Vector3 origin;
            readonly Dictionary<int, int> map = new Dictionary<int, int>();
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> u = new List<Vector2>();
            readonly List<List<int>> t = new List<List<int>>();
            readonly List<int> src = new List<int>();
            public int Count => v.Count;

            public PartMesh(Vector3[] verts, Vector3[] norms, Vector2[] uvs, Vector3 origin)
            {
                this.verts = verts; this.norms = norms; this.uvs = uvs; this.origin = origin;
            }

            List<int> Sub(int s)
            {
                int i = src.IndexOf(s);
                if (i < 0) { src.Add(s); t.Add(new List<int>()); i = src.Count - 1; }
                return t[i];
            }

            public void Copy(int sub, List<int> tris)
            {
                if (tris.Count == 0) return;
                var l = Sub(sub);
                foreach (int i in tris)
                {
                    if (!map.TryGetValue(i, out int j))
                    {
                        j = v.Count; map[i] = j;
                        v.Add(verts[i] - origin); n.Add(norms[i]); u.Add(uvs != null && i < uvs.Length ? uvs[i] : Vector2.zero);
                    }
                    l.Add(j);
                }
            }

            /// <summary>A flat quad facing `normal` (the winding is fixed up to face it), one UV for all corners.</summary>
            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 uv)
            {
                if ((b - a).sqrMagnitude < 1e-8f && (c - b).sqrMagnitude < 1e-8f) return;
                var l = Sub(sub);
                int s = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                var nn = normal.normalized;
                n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
                u.Add(uv); u.Add(uv); u.Add(uv); u.Add(uv);
                // Unity's front faces wind clockwise seen from the front: Cross(b - a, c - a) points at the viewer.
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a), nn) < 0f;
                if (!flip) { l.Add(s); l.Add(s + 1); l.Add(s + 2); l.Add(s); l.Add(s + 2); l.Add(s + 3); }
                else { l.Add(s); l.Add(s + 2); l.Add(s + 1); l.Add(s); l.Add(s + 3); l.Add(s + 2); }
            }

            public Mesh Bake(string name, out int[] subs)
            {
                var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u);
                mesh.subMeshCount = t.Count;
                for (int k = 0; k < t.Count; k++) mesh.SetTriangles(t[k], k);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                subs = src.ToArray();
                return mesh;
            }
        }
    }
}
