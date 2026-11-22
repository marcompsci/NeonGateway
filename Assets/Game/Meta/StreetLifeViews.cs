using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 5's simple props, built once and posed without allocating: the Sundial skate plaza (ramps, the ledge, the
    /// start pad), canopies over the two parking garages, the body shop's spray booth, Harbor Loop stop signs, sawhorse
    /// barriers between a roadblock's cruisers, the GPS ground arrow, the player's skateboard and a tow truck's line.
    /// Round 6: the plaza features, garages, booth, shelters, barricades (with cones) and the tow hook are modelled by
    /// PropKit and baked one object per structure; the arrow and the skateboard are still simple shapes.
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
        readonly GameObject towLine, towHook;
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
            var hb = new MeshBuilder();
            PropKit.Hook(hb, Matrix4x4.identity);
            towHook = PropKit.Bake(hb, "TowHook", root, false);
            towHook.SetActive(false);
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

        // Round 6: the props are modelled (PropKit) and baked into one object per structure.

        static Matrix4x4 Frame(Vector3 at, float yaw) => Matrix4x4.TRS(at, Quaternion.Euler(0f, yaw, 0f), Vector3.one);

        /// <summary>The yaw that turns local -z toward the side of `rect` that has a road next to it (the entrance).</summary>
        float StreetYaw(NeonCore.Rect rect)
        {
            var c = rect.Center;
            double hx = rect.Width * 0.5 + 64, hy = rect.Height * 0.5 + 64;
            var sides = new[] { (new Vec2(c.X, c.Y - hy), 0f), (new Vec2(c.X, c.Y + hy), 180f), (new Vec2(c.X - hx, c.Y), 90f), (new Vec2(c.X + hx, c.Y), 270f) };
            foreach (var (p, yaw) in sides)
            {
                var k = district.Tile(p);
                if (k == TileKind.Road || k == TileKind.Highway) return yaw;
            }
            return 0f;
        }

        void BuildPlaza()
        {
            if (!SkatePlaza.Has(district)) return;
            var area = SkatePlaza.Area(district);
            var b = new MeshBuilder();
            var id = Matrix4x4.identity;
            // A concrete deck over the sand with a kerb round it.
            var c = Units.ToWorld(area.Center);
            float aw = (float)area.Width * Units.Metre, ah = (float)area.Height * Units.Metre;
            var deckM = Frame(c, 0f);
            PropKit.ABox(b, deckM, CityAtlas.Sidewalk, new Color32(236, 232, 224, 255), new Vector3(-aw * 0.5f, 0f, -ah * 0.5f), new Vector3(aw * 0.5f, 0.06f, ah * 0.5f));
            foreach (var f in SkatePlaza.Features(district))
            {
                var fc = Units.ToWorld(f.Area.Center) + new Vector3(0f, 0.06f, 0f);
                float w = (float)f.Area.Width * Units.Metre, h = (float)f.Area.Height * Units.Metre, height = (float)f.Height;
                if (f.Grind)
                {
                    bool alongX = w >= h;
                    PropKit.Ledge(b, Frame(fc, alongX ? 0f : 90f), Mathf.Max(w, h), Mathf.Clamp(Mathf.Min(w, h) * 0.4f, 0.42f, 0.7f), height);
                }
                else
                {
                    var up = new Vector3((float)f.Up.X, 0, (float)f.Up.Y);
                    float yaw = Quaternion.LookRotation(up, Vector3.up).eulerAngles.y;
                    bool alongX = Mathf.Abs(up.x) > 0.5f;
                    float length = alongX ? w : h, width = alongX ? h : w;
                    var m = Frame(fc, yaw);
                    switch (f.Name)
                    {
                        case "Funbox": PropKit.Funbox(b, m, width, length, height); break;
                        case "Quarter pipe": PropKit.QuarterPipe(b, m, width, length, height); break;
                        case "Hip": PropKit.Hip(b, m, width, length, height); break;
                        default: PropKit.Kicker(b, m, width, length, height); break;
                    }
                }
                RampsBuilt++;
            }
            PropKit.Bake(b, "SkatePlaza", root);
            var pad = SkatePlaza.StartPad(district);
            Part(root, "StartPad", cube, padMat, Units.ToWorld(pad.Center) + new Vector3(0, 0.075f, 0),
                 new Vector3((float)pad.Width * Units.Metre, 0.02f, (float)pad.Height * Units.Metre), Quaternion.identity, false);
        }

        void BuildGarages()
        {
            foreach (var z in district.Zones.Values)
            {
                if (z.Kind != ZoneKind.Hideout) continue;
                var c = Units.ToWorld(z.Rect.Center);
                float w = (float)z.Rect.Width * Units.Metre, h = (float)z.Rect.Height * Units.Metre;
                float yaw = StreetYaw(z.Rect);
                bool turned = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, 270f)) < 1f;
                var b = new MeshBuilder();
                PropKit.Garage(b, Frame(c, yaw), turned ? h + 1f : w + 1f, turned ? w + 1f : h + 1f, z.Name);
                PropKit.Bake(b, "Garage " + z.Name, root);
            }
        }

        void BuildBodyShop()
        {
            if (!district.Zones.TryGetValue(ZoneID.PaintBay, out var bay)) return;
            var c = Units.ToWorld(bay.Rect.Center);
            float w = (float)bay.Rect.Width * Units.Metre, h = (float)bay.Rect.Height * Units.Metre;
            float yaw = StreetYaw(bay.Rect);
            bool turned = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, 270f)) < 1f;
            var b = new MeshBuilder();
            PropKit.SprayBooth(b, Frame(c, yaw), turned ? h : w, turned ? w : h);
            PropKit.Bake(b, "BodyShop", root);
        }

        void BuildStops()
        {
            var line = BusLines.HarborLoop(district);
            if (line == null) return;
            bool same = PropKit.StopNames.Count == line.Stops.Count;
            for (int i = 0; same && i < line.Stops.Count; i++) same = PropKit.StopNames[i] == line.Stops[i].Name;
            if (!same)
            {
                PropKit.StopNames.Clear();
                foreach (var s in line.Stops) PropKit.StopNames.Add(s.Name);
                PropKit.ResetBoards();
            }
            foreach (var s in line.Stops)
            {
                var at = Units.ToWorld(s.Door, CityBuilder.Kerb);
                var b = new MeshBuilder();
                PropKit.Shelter(b, Matrix4x4.TRS(at, Units.Rotation(s.Heading), Vector3.one), s.Name);
                PropKit.Bake(b, "Stop " + s.Name, root);
                StopSignsBuilt++;
            }
        }

        GameObject Sawhorse(int i)
        {
            var b = new MeshBuilder();
            PropKit.Barricade(b, Matrix4x4.identity, 3);
            var g = PropKit.Bake(b, "Barrier " + i, root);
            g.SetActive(false);
            return g;
        }

        /// <summary>Round 6 preview aid: shows both barricades across the road between two points (world).</summary>
        public void ShowBarriersForShot(Vector3 a, Vector3 b)
        {
            var across = b - a;
            var along = Vector3.Cross(across.normalized, Vector3.up);
            for (int i = 0; i < barriers.Count; i++)
            {
                barriers[i].SetActive(true);
                barriers[i].transform.position = (a + b) * 0.5f + along * (i == 0 ? 3.2f : -3.2f) + across.normalized * (i == 0 ? -1.4f : 1.4f);
                barriers[i].transform.rotation = Quaternion.LookRotation(i == 0 ? along : -along, Vector3.up);
            }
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
            if (towHook.activeSelf != on) towHook.SetActive(on);
            if (!on) return;
            var a = from.Value; var b = to.Value;
            // Round 6: the hook hangs at the car end, its swivel on the line.
            var dir = (a - b).sqrMagnitude > 1e-6f ? (a - b).normalized : Vector3.up;
            towHook.transform.position = b - dir * 0.0f;
            towHook.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir);
            b += dir * 0.24f;
            var mid = (a + b) * 0.5f;
            float len = Vector3.Distance(a, b);
            towLine.transform.position = mid;
            towLine.transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            towLine.transform.localScale = new Vector3(0.05f, len * 0.5f, 0.05f);
        }
    }
}
