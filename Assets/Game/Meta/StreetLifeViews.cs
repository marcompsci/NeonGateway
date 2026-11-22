using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 5's simple props, built once and posed without allocating: the Sundial skate plaza (ramps, the ledge, the
    /// start pad), canopies over the two parking garages, the body shop's spray booth, Harbor Loop stop signs, sawhorse
    /// barriers between a roadblock's cruisers, the GPS ground arrow, the player's skateboard and a tow truck's line.
    /// Plain lit materials; the World and Vehicles agents can replace any of it with proper models.
    /// </summary>
    public sealed class StreetLifeViews
    {
        readonly Transform root;
        readonly District district;
        static Mesh cube, cylinder, wedge, chevron;
        readonly Material concrete, metal, paintOrange, paintWhite, loopTeal, arrowMat, deckMat, wheelMat, padMat, canopyMat, lineMat;
        readonly GameObject arrow, board;
        readonly Transform deck;
        readonly List<GameObject> barriers = new List<GameObject>();
        readonly GameObject towLine;
        float t;

        public bool ArrowShown => arrow.activeSelf;
        public bool BoardShown => board.activeSelf;
        public int BarriersShown { get; private set; }
        public int RampsBuilt { get; private set; }
        public int StopSignsBuilt { get; private set; }

        public StreetLifeViews(Transform parent, District d)
        {
            district = d;
            root = new GameObject("Round5Props").transform;
            root.SetParent(parent, false);
            cube ??= Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            cylinder ??= Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            wedge ??= MakeWedge();
            chevron ??= MakeChevron();
            concrete = Mats.Lit("r5.concrete", new Color(0.72f, 0.7f, 0.66f), 0.2f);
            metal = Mats.Lit("r5.metal", new Color(0.55f, 0.57f, 0.6f), 0.6f, 0.8f);
            paintOrange = Mats.Lit("r5.orange", new Color(0.95f, 0.45f, 0.08f), 0.4f);
            paintWhite = Mats.Lit("r5.white", new Color(0.93f, 0.93f, 0.9f), 0.4f);
            loopTeal = Mats.Glow("r5.loop", new Color(0.05f, 0.55f, 0.58f), new Color(0.1f, 0.9f, 0.95f) * 0.6f);
            arrowMat = Mats.Clear("r5.gpsarrow", new Color(0.35f, 0.85f, 1f, 0.55f), 0.3f);
            deckMat = Mats.Lit("r5.deck", new Color(0.12f, 0.1f, 0.14f), 0.3f);
            wheelMat = Mats.Lit("r5.wheel", new Color(0.95f, 0.85f, 0.4f), 0.5f);
            padMat = Mats.Glow("r5.pad", new Color(1f, 0.3f, 0.7f), new Color(1.6f, 0.4f, 1f));
            canopyMat = Mats.Lit("r5.canopy", new Color(0.36f, 0.37f, 0.4f), 0.25f);
            lineMat = Mats.Lit("r5.line", new Color(0.08f, 0.08f, 0.08f), 0.5f, 0.6f);
            BuildPlaza();
            BuildGarages();
            BuildBodyShop();
            BuildStops();
            arrow = Part(root, "GpsArrow", chevron, arrowMat, Vector3.zero, Vector3.one, Quaternion.identity, false).gameObject;
            arrow.SetActive(false);
            board = new GameObject("Skateboard");
            board.transform.SetParent(root, false);
            deck = Part(board.transform, "Deck", cube, deckMat, new Vector3(0, 0.09f, 0), new Vector3(0.22f, 0.025f, 0.8f), Quaternion.identity, false);
            foreach (float z in new[] { -0.27f, 0.27f })
                foreach (float x in new[] { -0.09f, 0.09f })
                    Part(deck, "Wheel", cylinder, wheelMat, new Vector3(x / 0.22f, -1.8f, z / 0.8f), new Vector3(0.25f, 0.6f, 0.07f), Quaternion.Euler(0, 0, 90), false);
            board.SetActive(false);
            for (int i = 0; i < 2; i++) barriers.Add(Sawhorse(i));
            towLine = Part(root, "TowLine", cylinder, lineMat, Vector3.zero, Vector3.one, Quaternion.identity, false).gameObject;
            towLine.SetActive(false);
        }

        static Transform Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 scale, Quaternion rot, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>A ramp: rises along +z from 0 to 1 (unit box footprint, centred).</summary>
        static Mesh MakeWedge()
        {
            var m = new Mesh { name = "r5.wedge" };
            var v = new[]
            {
                new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f),
                new Vector3(-0.5f, 1, 0.5f), new Vector3(0.5f, 1, 0.5f),
            };
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Tri(int a, int b, int c) { int i = verts.Count; verts.Add(v[a]); verts.Add(v[b]); verts.Add(v[c]); tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); }
            Tri(0, 4, 5); Tri(0, 5, 1);          // the slope
            Tri(3, 2, 5); Tri(3, 5, 4);          // the back (the lip face)
            Tri(0, 3, 4); Tri(1, 5, 2);          // the sides
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A flat double chevron pointing along +z.</summary>
        static Mesh MakeChevron()
        {
            var m = new Mesh { name = "r5.chevron" };
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Chev(float z0)
            {
                int i = verts.Count;
                verts.Add(new Vector3(-1.1f, 0, z0)); verts.Add(new Vector3(0, 0, z0 + 1.0f)); verts.Add(new Vector3(1.1f, 0, z0));
                verts.Add(new Vector3(0.75f, 0, z0 - 0.1f)); verts.Add(new Vector3(0, 0, z0 + 0.55f)); verts.Add(new Vector3(-0.75f, 0, z0 - 0.1f));
                int[] t = { 0, 1, 4, 0, 4, 5, 4, 1, 2, 4, 2, 3 };
                foreach (var k in t) tris.Add(i + k);
            }
            Chev(-0.9f);
            Chev(0.1f);
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        void BuildPlaza()
        {
            if (!SkatePlaza.Has(district)) return;
            var area = SkatePlaza.Area(district);
            var deckRoot = new GameObject("SkatePlaza").transform;
            deckRoot.SetParent(root, false);
            // A concrete deck over the sand.
            var c = Units.ToWorld(area.Center);
            Part(deckRoot, "Deck", cube, concrete, c + new Vector3(0, 0.02f, 0), new Vector3((float)area.Width * Units.Metre, 0.04f, (float)area.Height * Units.Metre), Quaternion.identity);
            foreach (var f in SkatePlaza.Features(district))
            {
                var fc = Units.ToWorld(f.Area.Center);
                float w = (float)f.Area.Width * Units.Metre, h = (float)f.Area.Height * Units.Metre;
                if (f.Grind)
                {
                    Part(deckRoot, f.Name, cube, concrete, fc + new Vector3(0, (float)f.Height * 0.5f, 0), new Vector3(w, (float)f.Height, Mathf.Max(0.35f, h)), Quaternion.identity);
                    Part(deckRoot, f.Name + " edge", cube, metal, fc + new Vector3(0, (float)f.Height + 0.01f, 0), new Vector3(w, 0.03f, 0.08f), Quaternion.identity, false);
                }
                else
                {
                    // Rising toward the lip (the Up side).
                    var up = new Vector3((float)f.Up.X, 0, (float)f.Up.Y);
                    var rot = Quaternion.LookRotation(up, Vector3.up);
                    bool alongX = Mathf.Abs(up.x) > 0.5f;
                    float length = alongX ? w : h, width = alongX ? h : w;
                    Part(deckRoot, f.Name, wedge, concrete, fc + new Vector3(0, 0.04f, 0), new Vector3(width, (float)f.Height, length), rot);
                    Part(deckRoot, f.Name + " coping", cube, metal, fc + up * (length * 0.5f) + new Vector3(0, (float)f.Height + 0.05f, 0),
                         new Vector3(width, 0.07f, 0.07f), rot, false);
                }
                RampsBuilt++;
            }
            var pad = SkatePlaza.StartPad(district);
            Part(deckRoot, "StartPad", cube, padMat, Units.ToWorld(pad.Center) + new Vector3(0, 0.05f, 0),
                 new Vector3((float)pad.Width * Units.Metre, 0.02f, (float)pad.Height * Units.Metre), Quaternion.identity, false);
        }

        void BuildGarages()
        {
            foreach (var z in district.Zones.Values)
            {
                if (z.Kind != ZoneKind.Hideout) continue;
                var g = new GameObject("Garage " + z.Name).transform;
                g.SetParent(root, false);
                var c = Units.ToWorld(z.Rect.Center);
                float w = (float)z.Rect.Width * Units.Metre, h = (float)z.Rect.Height * Units.Metre;
                // A deck on columns: the roof that hides you from the patrols' eyes.
                Part(g, "Roof", cube, canopyMat, c + new Vector3(0, 3.6f, 0), new Vector3(w + 1f, 0.45f, h + 1f), Quaternion.identity);
                for (float x = -w / 2 + 0.6f; x <= w / 2 - 0.5f; x += Mathf.Max(4f, (w - 1.2f) / 3))
                    foreach (float zz in new[] { -h / 2 + 0.5f, h / 2 - 0.5f })
                        Part(g, "Column", cube, concrete, c + new Vector3(x, 1.8f, zz), new Vector3(0.45f, 3.6f, 0.45f), Quaternion.identity);
                Part(g, "Sign", cube, loopTeal, c + new Vector3(0, 4.3f, -h / 2 - 0.4f), new Vector3(2.2f, 0.9f, 0.12f), Quaternion.identity, false);
            }
        }

        void BuildBodyShop()
        {
            if (!district.Zones.TryGetValue(ZoneID.PaintBay, out var bay)) return;
            var g = new GameObject("BodyShop").transform;
            g.SetParent(root, false);
            var c = Units.ToWorld(bay.Rect.Center);
            float w = (float)bay.Rect.Width * Units.Metre, h = (float)bay.Rect.Height * Units.Metre;
            Part(g, "BoothRoof", cube, paintWhite, c + new Vector3(0, 4.2f, 0), new Vector3(w * 0.6f, 0.3f, h * 0.8f), Quaternion.identity);
            foreach (float x in new[] { -w * 0.3f, w * 0.3f })
                foreach (float z in new[] { -h * 0.4f, h * 0.4f })
                    Part(g, "Post", cube, paintOrange, c + new Vector3(x, 2.1f, z), new Vector3(0.3f, 4.2f, 0.3f), Quaternion.identity);
            Part(g, "Sign", cube, padMat, c + new Vector3(0, 4.9f, -h * 0.4f), new Vector3(w * 0.45f, 0.8f, 0.12f), Quaternion.identity, false);
        }

        void BuildStops()
        {
            var line = BusLines.HarborLoop(district);
            if (line == null) return;
            foreach (var s in line.Stops)
            {
                var at = Units.ToWorld(s.Door, CityBuilder.Kerb);
                var g = new GameObject("Stop " + s.Name).transform;
                g.SetParent(root, false);
                g.position = at;
                g.rotation = Units.Rotation(s.Heading);
                Part(g, "Pole", cylinder, metal, new Vector3(0.9f, 1.4f, 0), new Vector3(0.08f, 1.4f, 0.08f), Quaternion.identity);
                Part(g, "Sign", cube, loopTeal, new Vector3(0.9f, 2.7f, 0), new Vector3(0.05f, 0.6f, 0.5f), Quaternion.identity, false);
                Part(g, "Bench", cube, metal, new Vector3(-1.4f, 0.45f, 0.2f), new Vector3(1.6f, 0.08f, 0.45f), Quaternion.identity);
                StopSignsBuilt++;
            }
        }

        GameObject Sawhorse(int i)
        {
            var g = new GameObject("Barrier " + i);
            g.transform.SetParent(root, false);
            Part(g.transform, "Bar", cube, paintOrange, new Vector3(0, 0.9f, 0), new Vector3(2.6f, 0.25f, 0.08f), Quaternion.identity);
            Part(g.transform, "Stripe", cube, paintWhite, new Vector3(0, 0.9f, -0.045f), new Vector3(0.5f, 0.25f, 0.02f), Quaternion.identity, false);
            foreach (float x in new[] { -1.1f, 1.1f })
            {
                Part(g.transform, "LegA", cube, paintWhite, new Vector3(x, 0.45f, 0.15f), new Vector3(0.07f, 0.95f, 0.07f), Quaternion.Euler(-12, 0, 0));
                Part(g.transform, "LegB", cube, paintWhite, new Vector3(x, 0.45f, -0.15f), new Vector3(0.07f, 0.95f, 0.07f), Quaternion.Euler(12, 0, 0));
            }
            g.SetActive(false);
            return g;
        }

        /// <summary>Per frame (no allocations).</summary>
        public void Update(City city, GpsRoute gps, SkatePlaza skate, bool skating, Vector3 playerWorld, float playerYaw, float dt)
        {
            t += dt;
            // GPS arrow: a few metres ahead along the route.
            bool showArrow = gps != null && gps.Active && gps.Remaining(city.PlayerPosition) > 350;
            if (arrow.activeSelf != showArrow) arrow.SetActive(showArrow);
            if (showArrow)
            {
                var dir = gps.Direction(city.PlayerPosition);
                var d = new Vector3((float)dir.X, 0, (float)dir.Y);
                float ahead = city.IsOnFoot ? 3.5f : 9f;
                var pos = Units.ToWorld(city.PlayerPosition) + d * ahead;
                arrow.transform.position = pos + Vector3.up * (0.35f + 0.08f * Mathf.Sin(t * 3f));
                if (d.sqrMagnitude > 1e-4f) arrow.transform.rotation = Quaternion.LookRotation(d, Vector3.up);
                arrow.transform.localScale = Vector3.one * (city.IsOnFoot ? 0.45f : 1.1f);
            }

            // The board under the rider: up in the air, flipping for a trick.
            if (board.activeSelf != skating) board.SetActive(skating);
            if (skating)
            {
                float air = (float)skate.AirHeight;
                board.transform.position = playerWorld + Vector3.up * air;
                var spin = Quaternion.identity;
                if (city.Skate.AirTrick is SkateSession.Trick trick)
                {
                    float k = 1f - (float)(city.Skate.AirLeft / trick.Airtime());
                    spin = trick == SkateSession.Trick.Kickflip ? Quaternion.Euler(0, 0, k * 360f)
                         : trick == SkateSession.Trick.Shuvit ? Quaternion.Euler(0, k * 180f, 0) : Quaternion.Euler(-12f * Mathf.Sin(k * Mathf.PI), 0, 0);
                }
                board.transform.rotation = Quaternion.Euler(0, playerYaw, 0) * spin;
            }

            // Roadblock barriers between the parked cruisers.
            BarriersShown = 0;
            var p = city.Pursuit;
            Patrol a = null, b = null;
            if (p.RoadblockUp)
                for (int i = 0; i < p.Patrols.Count; i++)
                {
                    if (!p.Patrols[i].Roadblock) continue;
                    if (a == null) a = p.Patrols[i]; else if (b == null) b = p.Patrols[i];
                }
            bool show = a != null && b != null;
            for (int i = 0; i < barriers.Count; i++)
            {
                if (barriers[i].activeSelf != show) barriers[i].SetActive(show);
                if (!show) continue;
                var pa = Units.ToWorld(a.Car.Position, CityBuilder.Kerb * 0f);
                var pb = Units.ToWorld(b.Car.Position);
                var across = pb - pa;
                var along = Vector3.Cross(across.normalized, Vector3.up);
                var mid = (pa + pb) * 0.5f + along * (i == 0 ? 3.2f : -3.2f);
                barriers[i].transform.position = mid;
                barriers[i].transform.rotation = Quaternion.LookRotation(along, Vector3.up);
                BarriersShown++;
            }
        }

        /// <summary>The line from the tow truck's boom to the hooked car (null hides it).</summary>
        public void TowLine(Vector3? from, Vector3? to)
        {
            bool on = from != null && to != null;
            if (towLine.activeSelf != on) towLine.SetActive(on);
            if (!on) return;
            var a = from.Value; var b = to.Value;
            var mid = (a + b) * 0.5f;
            float len = Vector3.Distance(a, b);
            towLine.transform.position = mid;
            towLine.transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            towLine.transform.localScale = new Vector3(0.05f, len * 0.5f, 0.05f);
        }
    }
}
