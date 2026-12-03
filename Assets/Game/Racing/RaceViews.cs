using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 race visuals: the next two gates (neon pillars and a bar; the finish in gold), racers' paint and
    /// underglow (moved off a pooled car view when it goes back to the pool), a challenger's headlight flash, the night
    /// meet (neon light poles, a glow on the tarmac, a crowd from the people pool) and the finish celebration (one
    /// particle system). Everything is pooled; nothing is built per frame.
    /// </summary>
    public sealed class RaceViews
    {
        readonly Transform root;
        readonly Gate[] gates = new Gate[2];

        sealed class Gate
        {
            public GameObject Root;
            public Transform Left, Right, Bar;
            public Renderer[] Parts;
        }

        sealed class Painted
        {
            public RacerProfile Who;
            public VehicleView View;
            public GameObject Glow;
        }
        readonly Dictionary<int, Painted> painted = new Dictionary<int, Painted>();
        readonly List<GameObject> glowPool = new List<GameObject>();
        readonly List<int> scratch = new List<int>();

        // Flash.
        int flashCar = -1;
        float flashLeft;
        readonly GameObject flashL, flashR;

        // Meet.
        readonly GameObject meet;
        readonly Transform[] poles = new Transform[2];
        readonly Transform pad;
        readonly List<HumanView> crowd = new List<HumanView>();
        readonly List<(Vector3 at, float yaw, float phase)> crowdSpots = new List<(Vector3, float, float)>();
        HumanPool crowdPool;
        public int CrowdShown => crowd.Count;
        /// <summary>Round 11 (People10/StreetLife11.cs plays their reactions on top of the pose here).</summary>
        public List<HumanView> CrowdViews => crowd;
        public bool MeetShown => meet.activeSelf;

        // Celebration.
        readonly ParticleSystem confetti;
        public int Celebrations { get; private set; }

        public int GatesShown { get; private set; }

        public RaceViews(Transform parent)
        {
            root = new GameObject("Racing10").transform;
            root.SetParent(parent, false);
            var pillar = Mats.Glow("race.gate", new Color(1f, 0.25f, 0.7f), new Color(1f, 0.25f, 0.7f) * 2.2f);
            var finish = Mats.Glow("race.finish", new Color(1f, 0.84f, 0.3f), new Color(1f, 0.84f, 0.3f) * 2.2f);
            _ = finish;
            for (int i = 0; i < gates.Length; i++)
            {
                var g = new Gate { Root = new GameObject("Gate" + i) };
                g.Root.transform.SetParent(root, false);
                g.Left = Box(g.Root.transform, "L", pillar);
                g.Right = Box(g.Root.transform, "R", pillar);
                g.Bar = Box(g.Root.transform, "Bar", pillar);
                g.Parts = new[] { g.Left.GetComponent<Renderer>(), g.Right.GetComponent<Renderer>(), g.Bar.GetComponent<Renderer>() };
                g.Root.SetActive(false);
                gates[i] = g;
            }
            flashL = Glow("FlashL", new Color(0.95f, 0.97f, 1f), 1.6f);
            flashR = Glow("FlashR", new Color(0.95f, 0.97f, 1f), 1.6f);
            flashL.SetActive(false); flashR.SetActive(false);

            meet = new GameObject("Meet");
            meet.transform.SetParent(root, false);
            var poleMat = Mats.Lit("race.pole", new Color(0.12f, 0.12f, 0.14f), 0.4f, 0.6f);
            var neon = Mats.Glow("race.neon", new Color(0.25f, 0.96f, 0.93f), new Color(0.25f, 0.96f, 0.93f) * 2.4f);
            for (int i = 0; i < poles.Length; i++)
            {
                var p = new GameObject("Pole" + i).transform;
                p.SetParent(meet.transform, false);
                var shaft = Box(p, "Shaft", poleMat);
                shaft.localScale = new Vector3(0.25f, 7f, 0.25f); shaft.localPosition = new Vector3(0, 3.5f, 0);
                var tube = Box(p, "Neon", i == 0 ? neon : pillar);
                tube.localScale = new Vector3(0.18f, 4.5f, 0.18f); tube.localPosition = new Vector3(0.3f, 3.6f, 0);
                var head = Box(p, "Head", neon);
                head.localScale = new Vector3(1.6f, 0.15f, 0.5f); head.localPosition = new Vector3(0.6f, 7f, 0);
                poles[i] = p;
            }
            var padGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.Destroy(padGo.GetComponent<Collider>());
            padGo.name = "Glow";
            padGo.transform.SetParent(meet.transform, false);
            padGo.transform.localRotation = Quaternion.Euler(90, 0, 0);
            padGo.transform.localScale = new Vector3(26, 18, 1);
            padGo.GetComponent<Renderer>().sharedMaterial = Mats.Fx("race.pad", new Color(1f, 0.25f, 0.7f, 0.22f), Ui.Glow.texture);
            pad = padGo.transform;
            meet.SetActive(false);

            var cgo = new GameObject("Confetti");
            cgo.transform.SetParent(root, false);
            confetti = cgo.AddComponent<ParticleSystem>();
            confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = confetti.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            main.gravityModifier = 0.55f;
            main.maxParticles = 260;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.25f, 0.68f), new Color(0.25f, 0.96f, 0.93f));
            var em = confetti.emission;
            em.rateOverTime = 0;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 160), new ParticleSystem.Burst(0.35f, 80) });
            var shape = confetti.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 1.2f;
            shape.rotation = new Vector3(-90, 0, 0);
            var rot = confetti.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var r = cgo.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mats.Fx("race.confetti", Color.white);
        }

        static Transform Box(Transform parent, string name, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        GameObject Glow(string name, Color c, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.localScale = new Vector3(size, size, 1);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Mats.Fx("race.glow." + ColorUtility.ToHtmlStringRGB(c), c, Ui.Glow.texture, 5);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        public void Clear()
        {
            for (int i = 0; i < gates.Length; i++) gates[i].Root.SetActive(false);
            scratch.Clear();
            foreach (var kv in painted) scratch.Add(kv.Key);
            foreach (int k in scratch) Unpaint(k);
            flashCar = -1;
            flashL.SetActive(false); flashR.SetActive(false);
            HideMeet();
        }

        // MARK: Gates

        public void Gates(Vec2? next, double heading, Vec2? after, double heading2, double halfWidth, bool finishNext)
        {
            GatesShown = 0;
            Place(gates[0], next, heading, halfWidth, finishNext, 1f);
            Place(gates[1], finishNext ? null : after, heading2, halfWidth, false, 0.6f);
        }

        void Place(Gate g, Vec2? at, double heading, double halfWidth, bool finish, float scale)
        {
            if (at == null) { if (g.Root.activeSelf) g.Root.SetActive(false); return; }
            GatesShown++;
            if (!g.Root.activeSelf) g.Root.SetActive(true);
            var p = at.Value;
            float ground = WorldGround.HeightSim(p);
            g.Root.transform.SetPositionAndRotation(Units.ToWorld(p, ground), Units.Rotation(heading));
            float half = (float)(halfWidth + 70) * Units.Metre;
            float h = 5.5f * scale;
            g.Left.localPosition = new Vector3(-half, h / 2, 0); g.Left.localScale = new Vector3(0.45f, h, 0.45f);
            g.Right.localPosition = new Vector3(half, h / 2, 0); g.Right.localScale = new Vector3(0.45f, h, 0.45f);
            g.Bar.localPosition = new Vector3(0, h, 0); g.Bar.localScale = new Vector3(half * 2 + 0.45f, 0.35f, 0.35f);
            var m = finish ? Mats.Find("race.finish") : Mats.Find("race.gate");
            if (m != null) for (int i = 0; i < g.Parts.Length; i++) if (g.Parts[i].sharedMaterial != m) g.Parts[i].sharedMaterial = m;
        }

        // MARK: Racers' paint and underglow

        public void PaintCar(int carIndex, RacerProfile who)
        {
            if (carIndex < 0 || who == null) return;
            if (painted.TryGetValue(carIndex, out var p) && ReferenceEquals(p.Who, who)) return;
            if (p != null) Unpaint(carIndex);
            painted[carIndex] = new Painted { Who = who };
        }

        static Color Hex(uint hex) => new Color(((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f);

        void Unpaint(int carIndex)
        {
            if (!painted.TryGetValue(carIndex, out var p)) return;
            if (p.Glow != null) { p.Glow.transform.SetParent(root, false); p.Glow.SetActive(false); glowPool.Add(p.Glow); }
            painted.Remove(carIndex);
        }

        public int Underglows { get; private set; }

        public void Tick(Bootstrap game, List<VehicleView> views, float dt, float realDt)
        {
            var city = game.City;
            scratch.Clear();
            Underglows = 0;
            foreach (var kv in painted)
            {
                int i = kv.Key;
                var p = kv.Value;
                if (i >= city.Vehicles.Count || city.Vehicles[i].Retired) { scratch.Add(i); continue; }
                var view = i < views.Count ? views[i] : null;
                if (!ReferenceEquals(view, p.View))
                {
                    // The pool handed this car a (new) view, or took it back: move the glow, repaint.
                    if (p.Glow != null) { p.Glow.transform.SetParent(root, false); p.Glow.SetActive(false); }
                    p.View = view;
                    if (view != null)
                    {
                        view.SetPaint(Hex(p.Who.Paint), 0.86f, 0.4f);
                        if (p.Glow == null)
                        {
                            if (glowPool.Count > 0) { p.Glow = glowPool[glowPool.Count - 1]; glowPool.RemoveAt(glowPool.Count - 1); }
                            else p.Glow = Glow("Underglow", Color.white, 1f);
                        }
                        var c = Hex(p.Who.Glow);
                        p.Glow.GetComponent<Renderer>().sharedMaterial = Mats.Fx("race.glow." + ColorUtility.ToHtmlStringRGB(c), new Color(c.r, c.g, c.b, 0.75f), Ui.Glow.texture, 5);
                        p.Glow.transform.SetParent(view.Root.transform, false);
                        p.Glow.transform.localPosition = new Vector3(0, 0.06f, 0);
                        p.Glow.transform.localRotation = Quaternion.Euler(90, 0, 0);
                        p.Glow.transform.localScale = new Vector3(3.4f, Mathf.Max(5f, view.Length * 1.3f), 1);
                        p.Glow.SetActive(true);
                    }
                }
                if (p.Glow != null && p.Glow.activeInHierarchy) Underglows++;
            }
            foreach (int k in scratch) Unpaint(k);

            // Headlight flash (a challenger asking).
            if (flashLeft > 0 && flashCar >= 0 && flashCar < views.Count && views[flashCar] != null)
            {
                flashLeft -= dt;
                var v = views[flashCar];
                bool on = Mathf.Repeat(flashLeft, 0.4f) > 0.2f && flashLeft > 0;
                if (flashL.activeSelf != on) { flashL.SetActive(on); flashR.SetActive(on); }
                if (on)
                {
                    var cam = game.Camera.Cam.transform;
                    flashL.transform.SetPositionAndRotation(v.HeadLeftWorld, cam.rotation);
                    flashR.transform.SetPositionAndRotation(v.HeadRightWorld, cam.rotation);
                }
            }
            else if (flashL.activeSelf) { flashL.SetActive(false); flashR.SetActive(false); }

            // The meet's crowd: standing about, turning to watch the cars.
            if (meet.activeSelf)
            {
                var focus = Units.ToWorld(city.PlayerPosition);
                for (int i = 0; i < crowd.Count; i++)
                {
                    var (at, yaw, phase) = crowdSpots[i];
                    var to = focus - at;
                    float look = to.sqrMagnitude > 1 ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : yaw;
                    float y = Mathf.LerpAngle(yaw, look, 0.6f) + Mathf.Sin(Time.time * 0.7f + phase) * 6f;
                    crowd[i].Pose(at, y, 0, HumanMotion.Stand, dt);
                }
            }
        }

        public void Flash(int carIndex)
        {
            flashCar = carIndex;
            flashLeft = 1.6f;
        }

        // MARK: The meet

        public void ShowMeet(Vector3 at, float yaw, int seed, Vec2 sim, District d, HumanPool pool = null)
        {
            meet.SetActive(true);
            float ground = WorldGround.HeightSim(sim);
            meet.transform.SetPositionAndRotation(new Vector3(at.x, ground, at.z), Quaternion.Euler(0, yaw, 0));
            poles[0].localPosition = new Vector3(-9, 0, 14);
            poles[1].localPosition = new Vector3(9, 0, 14);
            pad.localPosition = new Vector3(0, 0.05f, 18);
            if (pool != null) Crowd(pool, sim, yaw, seed, d);
        }

        void Crowd(HumanPool pool, Vec2 sim, float yaw, int seed, District d)
        {
            crowdPool = pool;
            var rng = new System.Random(seed);
            var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            var basePos = Units.ToWorld(sim, WorldGround.HeightSim(sim));
            for (int i = 0; i < 12; i++)
            {
                // Two loose rows facing the cars, a few metres back from them.
                float side = (i % 6 - 2.5f) * 2.1f + (float)(rng.NextDouble() - 0.5);
                float back = 14f + (i / 6) * 2.2f + (float)rng.NextDouble();
                var at = basePos + fwd * back + right * side;
                var simAt = Units.ToSim(at);
                // Round 10 integration: a meet lot may face a wall (Port Aurora's anchors have no set heading); stand
                // the row on the other side of the cars, or on the nearest open ground, instead of dropping it.
                if (d.Tile(simAt).IsSolid()) { at = basePos - fwd * back + right * side; simAt = Units.ToSim(at); }
                for (int ring = 1; ring <= 4 && d.Tile(simAt).IsSolid(); ring++)
                    for (int k = 0; k < 8 && d.Tile(simAt).IsSolid(); k++)
                    {
                        float ang = k * Mathf.PI / 4f;
                        var tryAt = basePos + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * (ring * 4f) + right * side * 0.5f;
                        var trySim = Units.ToSim(tryAt);
                        if (!d.Tile(trySim).IsSolid()) { at = tryAt; simAt = trySim; }
                    }
                if (d.Tile(simAt).IsSolid()) continue;
                at.y = WorldGround.HeightSim(simAt);
                var h = pool.Get(HumanLook.Random((ulong)(seed * 977 + i * 7919 + 3)));
                crowd.Add(h);
                crowdSpots.Add((at, yaw + 180f + (float)(rng.NextDouble() - 0.5) * 40f, (float)rng.NextDouble() * 6f));
            }
        }

        public void HideMeet()
        {
            if (meet.activeSelf) meet.SetActive(false);
            if (crowdPool != null) foreach (var h in crowd) crowdPool.Release(h);
            crowd.Clear();
            crowdSpots.Clear();
        }

        // MARK: Finish

        public void Celebrate(Vector3 at, bool big)
        {
            confetti.transform.position = at + Vector3.up * 1.5f;
            var main = confetti.main;
            main.startColor = big ? new ParticleSystem.MinMaxGradient(new Color(1f, 0.84f, 0.3f), new Color(1f, 0.95f, 0.7f))
                : new ParticleSystem.MinMaxGradient(new Color(1f, 0.25f, 0.68f), new Color(0.25f, 0.96f, 0.93f));
            confetti.Clear();
            confetti.Play();
            Celebrations++;
        }
    }
}
