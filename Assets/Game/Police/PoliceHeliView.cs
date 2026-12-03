using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phase 21): Harbor Patrol's helicopter, an original light twin-blade design in the patrol's navy and white
    /// with a teal band: a rounded cabin with a tinted canopy, a tapered tail boom with a fin and a shrouded tail rotor,
    /// skids, a spinning main rotor (two blades and a faint blur disc), red/green/white navigation lights and a nose-mounted
    /// searchlight - a cheap see-through cone (one alpha mesh) plus one spot light - that tracks the sim's spot on the
    /// ground. The rotor is its own looping 3-D audio source (a procedural blade-slap loop, made once).
    /// </summary>
    public sealed class PoliceHeliView
    {
        public readonly GameObject Root;
        readonly Transform body, rotor, tailRotor, cone, beamPivot;
        readonly Light spot;
        readonly Material coneMat;
        readonly GlowSprites lights;
        readonly AudioSource audio;
        float spin, blink;
        public bool Visible => Root.activeSelf;
        public int DrawCalls { get; private set; }
        public Vector3 SpotWorld { get; private set; }
        public float ConeLength { get; private set; }

        public PoliceHeliView(Transform parent)
        {
            Root = new GameObject("PoliceHelicopter");
            Root.transform.SetParent(parent, false);
            body = new GameObject("Body").transform;
            body.SetParent(Root.transform, false);

            var navy = Mats.Lit("r8.heliNavy", new Color(0.2f, 0.27f, 0.46f), 0.55f, 0.2f);   // round 11: lighter, it vanished at night
            var white = Mats.Lit("r8.heliWhite", new Color(0.9f, 0.91f, 0.92f), 0.55f);
            var teal = Mats.Glow("r11.heliTeal", new Color(0.1f, 0.72f, 0.7f), new Color(0.06f, 0.5f, 0.48f), 0.5f);   // round 11: a lit band, the body's outline at night
            var dark = Mats.Lit("r8.heliDark", new Color(0.05f, 0.05f, 0.06f), 0.4f, 0.4f);
            var glass = Mats.Clear("r8.heliGlass", new Color(0.12f, 0.16f, 0.2f, 0.7f), 0.95f);
            var b = new MeshBuilder();
            // Cabin: a rounded body, white lower half, the teal band, the canopy at the front.
            b.Blob(navy, new Vector3(0, 1.45f, 0.2f), new Vector3(1.15f, 1.05f, 2.3f));
            b.Blob(white, new Vector3(0, 1.05f, 0.25f), new Vector3(1.12f, 0.7f, 2.2f));
            b.OrientedBox(teal, teal, new Vector3(0, 1.18f, 0.2f), new Vector3(2.26f, 0.16f, 3.2f), 0f);
            b.Blob(glass, new Vector3(0, 1.6f, 1.55f), new Vector3(0.95f, 0.75f, 1.0f));
            // Tail boom, fin, tail rotor shroud, the stabiliser.
            b.Beam(navy, new Vector3(0, 1.55f, -1.6f), new Vector3(0, 1.75f, -6.4f), 0.36f);
            b.OrientedBox(navy, navy, new Vector3(0, 1.75f, -6.5f), new Vector3(0.1f, 1.5f, 0.9f), 0f);
            b.OrientedBox(white, white, new Vector3(0, 1.72f, -5.7f), new Vector3(1.8f, 0.07f, 0.45f), 0f);
            b.Cylinder(dark, dark, new Vector3(0.12f, 2.05f, -6.5f), 0.42f, 0.12f, 10);
            // Skids.
            for (int s = -1; s <= 1; s += 2)
            {
                b.Beam(dark, new Vector3(s * 0.95f, 0.08f, -1.4f), new Vector3(s * 0.95f, 0.08f, 1.7f), 0.08f);
                b.Beam(dark, new Vector3(s * 0.95f, 0.08f, 1.7f), new Vector3(s * 0.95f, 0.22f, 2.0f), 0.08f);
                b.Beam(dark, new Vector3(s * 0.95f, 0.08f, 0.9f), new Vector3(s * 0.6f, 0.65f, 0.9f), 0.06f);
                b.Beam(dark, new Vector3(s * 0.95f, 0.08f, -0.7f), new Vector3(s * 0.6f, 0.65f, -0.7f), 0.06f);
            }
            // Mast and the searchlight housing under the nose.
            b.Cylinder(dark, dark, new Vector3(0, 2.4f, 0.1f), 0.16f, 0.4f, 8);
            b.Blob(dark, new Vector3(0, 0.55f, 1.6f), new Vector3(0.28f, 0.22f, 0.28f));
            b.MergePlain(Mats.PlainCity());
            var bodyGo = b.Bake("HeliBody", body, true, false, false);
            DrawCalls = bodyGo.GetComponent<MeshRenderer>().sharedMaterials.Length;

            // Main rotor: two blades and a faint blur disc.
            rotor = new GameObject("Rotor").transform;
            rotor.SetParent(body, false);
            rotor.localPosition = new Vector3(0, 2.82f, 0.1f);
            var rb = new MeshBuilder();
            rb.OrientedBox(dark, dark, new Vector3(0, 0, 0), new Vector3(0.28f, 0.05f, 10.4f), 0f);
            rb.Cylinder(dark, dark, new Vector3(0, -0.06f, 0), 0.18f, 0.14f, 8);
            rb.Bake("Blades", rotor, true, false, false);
            var disc = new GameObject("Blur");
            disc.transform.SetParent(rotor.parent, false);
            disc.transform.localPosition = rotor.localPosition + Vector3.up * 0.02f;
            disc.AddComponent<MeshFilter>().sharedMesh = DiscMesh(5.2f, 28);
            var dr = disc.AddComponent<MeshRenderer>();
            dr.sharedMaterial = Mats.Fx("r8.rotorBlur", new Color(0.1f, 0.1f, 0.12f, 0.22f), null, 2);
            dr.shadowCastingMode = ShadowCastingMode.Off;
            dr.receiveShadows = false;
            tailRotor = new GameObject("TailRotor").transform;
            tailRotor.SetParent(body, false);
            tailRotor.localPosition = new Vector3(0.2f, 2.05f, -6.5f);
            var tb = new MeshBuilder();
            tb.OrientedBox(dark, dark, new Vector3(0, -0.05f, 0), new Vector3(0.04f, 0.1f, 0.8f), 0f);
            tb.Bake("TailBlades", tailRotor, false, false, false);

            // The searchlight: a pivot at the housing that aims the cone and the spot at the ground.
            beamPivot = new GameObject("Searchlight").transform;
            beamPivot.SetParent(Root.transform, false);
            cone = new GameObject("Cone").transform;
            cone.SetParent(beamPivot, false);
            cone.gameObject.AddComponent<MeshFilter>().sharedMesh = ConeMesh(20);
            var cr = cone.gameObject.AddComponent<MeshRenderer>();
            coneMat = Mats.Fx("r8.searchCone", new Color(0.9f, 0.95f, 1f, 0.12f), null, 5);
            cr.sharedMaterial = coneMat;
            cr.shadowCastingMode = ShadowCastingMode.Off;
            cr.receiveShadows = false;
            var lg = new GameObject("Spot");
            lg.transform.SetParent(beamPivot, false);
            spot = lg.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.spotAngle = 22f;
            spot.innerSpotAngle = 10f;
            spot.range = 120f;
            spot.intensity = 60f;
            spot.color = new Color(0.92f, 0.96f, 1f);
            spot.shadows = LightShadows.None;

            lights = new GlowSprites(Root.transform, "HeliLights", 8, Mats.Fx("r8.heliLights", Color.white, Textures.SoftDot(), 8));

            audio = Root.AddComponent<AudioSource>();
            audio.clip = RotorClip();
            audio.loop = true;
            audio.spatialBlend = 1f;
            audio.rolloffMode = AudioRolloffMode.Linear;
            audio.minDistance = 25f;
            audio.maxDistance = 420f;
            audio.dopplerLevel = 0.4f;
            audio.volume = 0.75f;
            audio.playOnAwake = false;
            Root.SetActive(false);
        }

        static Mesh DiscMesh(float r, int n)
        {
            var v = new Vector3[n + 1];
            var c = new Color32[n + 1];
            var t = new int[n * 3];
            v[0] = Vector3.zero;
            c[0] = new Color32(255, 255, 255, 120);
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n;
                v[1 + i] = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                c[1 + i] = new Color32(255, 255, 255, 255);
                t[i * 3] = 0; t[i * 3 + 1] = 1 + (i + 1) % n; t[i * 3 + 2] = 1 + i;
            }
            var all = new int[t.Length * 2];
            for (int i = 0; i < t.Length; i += 3) { all[i] = t[i]; all[i + 1] = t[i + 1]; all[i + 2] = t[i + 2]; all[t.Length + i] = t[i]; all[t.Length + i + 1] = t[i + 2]; all[t.Length + i + 2] = t[i + 1]; }
            var m = new Mesh { name = "rotorDisc", vertices = v, colors32 = c, triangles = all };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A unit-length cone along +z (scaled per frame to reach the ground), bright at the lamp, fading out at
        /// the rim and toward the ground; double-sided.</summary>
        static Mesh ConeMesh(int sides)
        {
            var v = new Vector3[1 + sides * 2];
            var c = new Color32[v.Length];
            v[0] = Vector3.zero;
            c[0] = new Color32(255, 255, 255, 230);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                v[1 + i] = dir * 0.5f + new Vector3(0, 0, 1f);
                c[1 + i] = new Color32(255, 255, 255, 40);
                v[1 + sides + i] = dir * 0.15f + new Vector3(0, 0, 0.3f);
                c[1 + sides + i] = new Color32(255, 255, 255, 150);
            }
            var tris = new System.Collections.Generic.List<int>();
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                int a0 = 1 + sides + i, a1 = 1 + sides + j, b0 = 1 + i, b1 = 1 + j;
                foreach (var tri in new[] { (0, a1, a0), (a0, a1, b1), (a0, b1, b0) })
                {
                    tris.Add(tri.Item1); tris.Add(tri.Item2); tris.Add(tri.Item3);
                    tris.Add(tri.Item1); tris.Add(tri.Item3); tris.Add(tri.Item2);
                }
            }
            var m = new Mesh { name = "searchCone", vertices = v, colors32 = c, triangles = tris.ToArray() };
            m.bounds = new Bounds(new Vector3(0, 0, 0.5f), new Vector3(1.2f, 1.2f, 1.2f));
            return m;
        }

        /// <summary>One second of rotor: the blade slap (about 11 per second) over a low turbine hum, looped.</summary>
        static AudioClip RotorClip()
        {
            const int rate = 22050;
            int n = rate;
            var data = new float[n];
            uint r = 1234567u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                r ^= r << 13; r ^= r >> 17; r ^= r << 5;
                float noise = ((r & 0xFFFF) / 32768f) - 1f;
                lp += (noise - lp) * 0.08f;
                float phase = (t * 11f) % 1f;
                float slap = Mathf.Exp(-phase * 14f);
                float hum = 0.25f * Mathf.Sin(t * Mathf.PI * 2f * 88f) + 0.12f * Mathf.Sin(t * Mathf.PI * 2f * 176f);
                data[i] = Mathf.Clamp(lp * 2.2f * (0.25f + slap) + hum * 0.4f + Mathf.Sin(t * Mathf.PI * 2f * 44f) * slap * 0.5f, -1f, 1f) * 0.7f;
            }
            var clip = AudioClip.Create("r8.rotor", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public void Hide()
        {
            if (!Root.activeSelf) return;
            if (audio.isPlaying) audio.Stop();
            Root.SetActive(false);
        }

        /// <summary>Per frame: where it is (sim), which way it flies, where the light hits, whether it sees the player.</summary>
        public void Pose(PoliceHelicopter h, Camera cam, float dt, bool lit)
        {
            if (!h.Active) { Hide(); return; }
            if (!Root.activeSelf) Root.SetActive(true);
            if (!audio.isPlaying && Application.isPlaying) audio.Play();
            var at = Units.ToWorld(h.Position, (float)PoliceHelicopter.Altitude);
            float yaw = Units.Yaw(h.Heading);
            // Banked a little into the circle, nose a touch down.
            Root.transform.SetPositionAndRotation(at, Quaternion.Euler(6f, yaw, h.Leaving ? 0f : -12f));
            spin += dt * 1500f;
            rotor.localRotation = Quaternion.Euler(0, spin % 360f, 0);
            tailRotor.localRotation = Quaternion.Euler((spin * 2.3f) % 360f, 0, 0);

            var ground = EventsGround.At(h.Spot);
            SpotWorld = ground;
            var lamp = Root.transform.TransformPoint(new Vector3(0, 0.45f, 1.7f));
            var to = ground - lamp;
            ConeLength = to.magnitude;
            beamPivot.SetPositionAndRotation(lamp, Quaternion.LookRotation(to.sqrMagnitude > 0.01f ? to : Vector3.down));
            bool on = lit && !h.Leaving;
            if (cone.gameObject.activeSelf != on) cone.gameObject.SetActive(on);
            spot.enabled = on;
            float radius = (float)(PoliceHelicopter.SpotRadius / Units.PointsPerMetre);
            cone.localScale = new Vector3(radius * 2.2f, radius * 2.2f, ConeLength);
            // Brighter when it has you.
            coneMat.color = new Color(0.9f, 0.95f, 1f, h.Sees ? 0.14f : 0.09f);
            spot.spotAngle = Mathf.Clamp(Mathf.Atan2(radius * 1.2f, ConeLength) * Mathf.Rad2Deg * 2f, 6f, 60f);
            spot.range = ConeLength + 20f;

            blink += dt;
            lights.Begin(cam);
            lights.Add(Root.transform.TransformPoint(new Vector3(-1.15f, 1.3f, 0.3f)), 0.6f, new Color32(255, 40, 40, 220));
            lights.Add(Root.transform.TransformPoint(new Vector3(1.15f, 1.3f, 0.3f)), 0.6f, new Color32(40, 255, 90, 220));
            if (blink % 1.1f < 0.08f) lights.Add(Root.transform.TransformPoint(new Vector3(0, 2.2f, -6.5f)), 1.6f, new Color32(255, 255, 255, 255));
            if ((blink + 0.5f) % 1.1f < 0.08f) lights.Add(Root.transform.TransformPoint(new Vector3(0, 0.1f, 0.2f)), 1.2f, new Color32(255, 60, 60, 255));
            lights.End();
        }
    }
}
