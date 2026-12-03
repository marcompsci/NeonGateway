using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>Ground height for round-8 dressing: the raised sidewalks and plazas, the pier deck, the canyon road.</summary>
    public static class EventsGround
    {
        public static float Y(Vec2 p)
        {
            var d = District.PortAurora;
            var k = d.Tile(p);
            float y = k == TileKind.Sidewalk || k == TileKind.Plaza ? CityBuilder.Kerb : k == TileKind.Dock ? 0.06f : 0.02f;
            return y + WorldGround.HeightSim(p);
        }

        public static Vector3 At(Vec2 p, float up = 0f) => Units.ToWorld(p, Y(p) + up);
        public static Vector3 Dir(double heading) => new Vector3(Mathf.Cos((float)heading), 0f, Mathf.Sin((float)heading));
    }

    /// <summary>
    /// Round 8 (phases 18 and 19): the dressing for the Tidelight Festival and the Aurora Night Market, built once and
    /// shown while they're on. Festival: string lights with paper lanterns across Brisa Boulevard on poles at both kerbs,
    /// eight food stalls with striped canopies on the north sidewalk, lantern posts along Sundial Pier; fireworks over the
    /// bay (one FxParticles mesh of streaks with a flash light). Night market: six stalls in two rows in Aurora Plaza,
    /// zig-zag bulbs over the aisle and a lit gate. Each set is one baked mesh (plain colours fold to a few materials);
    /// bulb halos are one GlowSprites draw rebuilt per frame near the camera at night. No per-frame allocation.
    /// </summary>
    public sealed class FestivalDressing
    {
        readonly Transform root;
        readonly GameObject festival, market;
        readonly Material lanternMat, bulbMat, signMat;
        readonly Material[] lanternMats = new Material[3];
        static readonly Color[] LanternGlow = { new Color(1f, 0.25f, 0.18f), new Color(1f, 0.62f, 0.12f), new Color(1f, 0.3f, 0.55f) };
        readonly List<Light> festivalLights = new List<Light>(), marketLights = new List<Light>();
        readonly GlowSprites halos;
        readonly FxParticles sparks;
        readonly Light flash;
        readonly List<Vector3> festivalBulbs = new List<Vector3>(), marketBulbs = new List<Vector3>();
        readonly List<Color32> festivalBulbColours = new List<Color32>(), marketBulbColours = new List<Color32>();
        readonly Vector3 fireworksAt;
        float launchClock, flashLeft;
        uint rng = 0x51DE11u;
        // Rockets on their way up (position, velocity, fuse, colour).
        readonly Vector3[] rocketPos = new Vector3[6], rocketVel = new Vector3[6];
        readonly float[] rocketFuse = new float[6];
        readonly int[] rocketColour = new int[6];

        public bool FestivalShown => festival.activeSelf;
        public bool MarketShown => market.activeSelf;
        public int FestivalBulbs => festivalBulbs.Count;
        public int MarketBulbs => marketBulbs.Count;
        public int StallCount { get; private set; }
        public int Launched { get; private set; }
        public int Bursts { get; private set; }
        public int SparksAlive => sparks.Alive;
        public int HalosDrawn => halos.Count;
        /// <summary>Draw calls of the two baked sets (sub-meshes) - for the performance notes.</summary>
        public int DrawCalls { get; private set; }

        static readonly Color[] Canopy =
        {
            new Color(0.85f, 0.18f, 0.22f), new Color(0.1f, 0.55f, 0.62f), new Color(0.95f, 0.66f, 0.12f), new Color(0.42f, 0.24f, 0.62f),
            new Color(0.95f, 0.45f, 0.12f), new Color(0.15f, 0.42f, 0.25f),
        };
        static readonly Color32[] BulbColours =
        {
            new Color32(255, 214, 140, 255), new Color32(255, 170, 90, 255), new Color32(255, 120, 150, 255), new Color32(140, 230, 255, 255),
        };
        static readonly Color[] Burst =
        {
            new Color(1f, 0.3f, 0.65f), new Color(0.3f, 0.95f, 0.9f), new Color(1f, 0.82f, 0.3f), new Color(0.65f, 0.5f, 1f), new Color(1f, 0.55f, 0.2f), new Color(0.95f, 0.95f, 1f),
        };

        float R() { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return (rng & 0xFFFFFF) / 16777216f; }

        public FestivalDressing(Transform parent)
        {
            root = new GameObject("Round8Events").transform;
            root.SetParent(parent, false);
            lanternMat = Mats.Glow("r8.lantern", new Color(1f, 0.55f, 0.25f), new Color(1f, 0.45f, 0.15f) * 0.4f, 0.3f);
            bulbMat = Mats.Glow("r8.bulb", new Color(1f, 0.9f, 0.7f), new Color(1f, 0.8f, 0.5f) * 0.5f, 0.6f);
            signMat = Mats.Glow("r8.sign", new Color(0.15f, 0.1f, 0.2f), new Color(1f, 0.3f, 0.6f) * 0.3f, 0.5f);
            for (int i = 0; i < lanternMats.Length; i++) lanternMats[i] = Mats.Glow("r8.lantern" + i, LanternGlow[i], LanternGlow[i] * 0.4f, 0.3f);
            festival = BuildFestival();
            market = BuildMarket();
            festival.SetActive(false);
            market.SetActive(false);
            halos = new GlowSprites(root, "R8Halos", 720, Mats.Fx("r8.halo", Color.white, Textures.SoftDot(), 8));
            sparks = new FxParticles(root, "R8Fireworks", 900, Mats.Fx("r8.sparks", Color.white, Textures.Streak(), 9), 3.2f, 0.55f, true);
            var lg = new GameObject("FireworksFlash");
            lg.transform.SetParent(root, false);
            flash = lg.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 220f;
            flash.shadows = LightShadows.None;
            flash.intensity = 0f;
            flash.enabled = false;
            fireworksAt = Units.ToWorld(Festival.FireworksAt);
        }

        // MARK: Building

        static Material Plain(string key, Color c, float smooth = 0.35f) => Mats.Lit(key, c, smooth);

        /// <summary>A sagging wire between two points with bulbs (and every `lanternEvery`-th a paper lantern) hung under it.</summary>
        void Wire(MeshBuilder b, Vector3 a, Vector3 e, float sag, float bulbSpacing, int lanternEvery, List<Vector3> bulbs, List<Color32> colours)
        {
            var wire = Plain("r8.wire", new Color(0.08f, 0.08f, 0.09f), 0.3f);
            const int segs = 14;
            var prev = a;
            for (int i = 1; i <= segs; i++)
            {
                float t = i / (float)segs;
                var p = Vector3.Lerp(a, e, t) + Vector3.down * (sag * 4f * t * (1f - t));
                b.Beam(wire, prev, p, 0.035f);
                prev = p;
            }
            float len = (e - a).magnitude;
            int n = Mathf.Max(2, Mathf.RoundToInt(len / bulbSpacing));
            for (int i = 1; i < n; i++)
            {
                float t = i / (float)n;
                var p = Vector3.Lerp(a, e, t) + Vector3.down * (sag * 4f * t * (1f - t));
                if (lanternEvery > 0 && i % lanternEvery == 0)
                {
                    b.Beam(wire, p, p + Vector3.down * 0.25f, 0.02f);
                    var c = p + Vector3.down * 0.55f;
                    int lc = (i / lanternEvery) % 3;
                    b.Blob(lanternMats[lc], c, new Vector3(0.24f, 0.3f, 0.24f));
                    bulbs.Add(c);
                    colours.Add(lc == 0 ? new Color32(255, 90, 60, 255) : lc == 1 ? new Color32(255, 160, 50, 255) : new Color32(255, 90, 150, 255));
                }
                else
                {
                    var c = p + Vector3.down * 0.12f;
                    b.Blob(bulbMat, c, new Vector3(0.07f, 0.09f, 0.07f));
                    bulbs.Add(c);
                    colours.Add(BulbColours[i % BulbColours.Length]);
                }
            }
        }

        void Pole(MeshBuilder b, Vector3 foot, float h)
        {
            var steel = Plain("r8.pole", new Color(0.18f, 0.19f, 0.2f), 0.45f);
            b.Cylinder(steel, steel, foot, 0.07f, h, 6);
            b.Cylinder(steel, steel, foot, 0.14f, 0.25f, 6);
        }

        /// <summary>A market/festival stall: counter, four posts, a striped canopy sloping to the front, a sign board.</summary>
        void Stall(MeshBuilder b, Vector3 at, Vector3 fwd, int colour, List<Vector3> bulbs, List<Color32> colours, float width = 2.6f)
        {
            var right = new Vector3(fwd.z, 0f, -fwd.x);
            float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            var wood = Plain("r8.wood", new Color(0.45f, 0.3f, 0.18f), 0.3f);
            var top = Plain("r8.countertop", new Color(0.82f, 0.78f, 0.7f), 0.45f);
            var post = Plain("r8.post", new Color(0.92f, 0.9f, 0.86f), 0.4f);
            b.OrientedBox(wood, top, at + fwd * 0.55f, new Vector3(width, 0.95f, 0.6f), yaw);
            b.OrientedBox(wood, wood, at - fwd * 0.45f, new Vector3(width * 0.9f, 1.25f, 0.4f), yaw);   // back shelf
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Cylinder(post, post, at + right * (sx * width * 0.5f) + fwd * (sz * 0.8f), 0.04f, sz > 0 ? 2.25f : 2.55f, 5);
            // Canopy stripes: front edge lower than the back.
            var c0 = Plain("r8.canopy" + colour, Canopy[colour % Canopy.Length], 0.2f);
            var c1 = Plain("r8.canopyWhite", new Color(0.95f, 0.93f, 0.88f), 0.2f);
            int stripes = 6;
            for (int i = 0; i < stripes; i++)
            {
                float x0 = -width * 0.6f + i * width * 1.2f / stripes, x1 = x0 + width * 1.2f / stripes;
                var m = i % 2 == 0 ? c0 : c1;
                var fl = at + right * x0 + fwd * 1.05f + Vector3.up * 2.2f;
                var fr = at + right * x1 + fwd * 1.05f + Vector3.up * 2.2f;
                var bl = at + right * x0 - fwd * 0.95f + Vector3.up * 2.62f;
                var br = at + right * x1 - fwd * 0.95f + Vector3.up * 2.62f;
                b.Quad(m, fl, bl, br, fr, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(m, fr, br, bl, fl, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                // The valance (a short drop along the front).
                b.Quad(m, fl + Vector3.down * 0.22f, fl, fr, fr + Vector3.down * 0.22f, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
            // Sign board over the back, lit a little at night.
            b.OrientedBox(signMat, signMat, at - fwd * 0.95f + Vector3.up * 2.62f, new Vector3(width * 0.8f, 0.42f, 0.06f), yaw);
            // Bulbs along the canopy's front edge.
            for (int i = 0; i <= 4; i++)
            {
                var p = at + right * (-width * 0.55f + i * width * 1.1f / 4) + fwd * 1.08f + Vector3.up * 1.95f;
                b.Blob(bulbMat, p, new Vector3(0.06f, 0.07f, 0.06f));
                bulbs.Add(p);
                colours.Add(BulbColours[(i + colour) % BulbColours.Length]);
            }
            // Wares on the counter: a few boxes and jars in bright colours.
            for (int i = 0; i < 4; i++)
            {
                var c = Plain("r8.ware" + ((i + colour) % 5), Canopy[(i + colour + 2) % Canopy.Length] * 0.9f + new Color(0.1f, 0.1f, 0.1f), 0.5f);
                b.OrientedBox(c, c, at + fwd * 0.6f + right * (-width * 0.35f + i * width * 0.23f) + Vector3.up * 0.95f, new Vector3(0.3f, 0.18f + 0.06f * (i % 2), 0.25f), yaw + i * 9f);
            }
            StallCount++;
        }

        GameObject BuildFestival()
        {
            var b = new MeshBuilder();
            // String lights across Brisa Boulevard.
            foreach (var c in Festival.StringColumns)
            {
                var n = EventsGround.At(EventPlaces.T(c + 0.5, Festival.NorthPoleRow));
                var s = EventsGround.At(EventPlaces.T(c + 0.5, Festival.SouthPoleRow));
                Pole(b, n, 6.2f);
                Pole(b, s, 6.2f);
                Wire(b, n + Vector3.up * 6.0f, s + Vector3.up * 6.0f, 1.4f, 1.5f, 3, festivalBulbs, festivalBulbColours);
            }
            // Along each kerb, pole to pole: a lower run of lanterns.
            for (int i = 0; i + 1 < Festival.StringColumns.Length; i++)
            {
                double c0 = Festival.StringColumns[i] + 0.5, c1 = Festival.StringColumns[i + 1] + 0.5;
                if (c1 - c0 > 4) continue;   // not across a side street
                foreach (var row in new[] { Festival.NorthPoleRow, Festival.SouthPoleRow })
                    Wire(b, EventsGround.At(EventPlaces.T(c0, row), 4.6f), EventsGround.At(EventPlaces.T(c1, row), 4.6f), 0.6f, 2.2f, 2, festivalBulbs, festivalBulbColours);
            }
            // Food stalls on the north sidewalk, facing the road.
            for (int i = 0; i < Festival.StallColumns.Length; i++)
                Stall(b, EventsGround.At(EventPlaces.T(Festival.StallColumns[i], Festival.StallRow)), EventsGround.Dir(EventPlaces.South), i, festivalBulbs, festivalBulbColours);
            // Lantern posts on the pier.
            var post = Plain("r8.pierpost", new Color(0.3f, 0.22f, 0.15f), 0.3f);
            foreach (var at in Festival.PierLanterns())
            {
                var foot = EventsGround.At(at);
                b.Cylinder(post, post, foot, 0.05f, 2.3f, 5);
                var c = foot + Vector3.up * 2.05f;
                int lc = festivalBulbs.Count % 3;
                b.Blob(lanternMats[lc], c, new Vector3(0.22f, 0.27f, 0.22f));
                festivalBulbs.Add(c);
                festivalBulbColours.Add(lc == 0 ? new Color32(255, 90, 60, 255) : lc == 1 ? new Color32(255, 160, 50, 255) : new Color32(255, 90, 150, 255));
            }
            b.MergePlain(Mats.PlainCity());
            var go = b.Bake("TidelightFestival", root, true, true, false);
            // Warm light spilling from the stall rows (three lamps for eight stalls).
            for (int i = 0; i < 3; i++)
                festivalLights.Add(Lamp(go.transform, EventsGround.At(EventPlaces.T(Festival.StallColumns[i * 3] + 1.2, Festival.StallRow + 0.3), 2.6f), 22f));
            DrawCalls += go.GetComponent<MeshRenderer>().sharedMaterials.Length;
            return go;
        }

        GameObject BuildMarket()
        {
            var b = new MeshBuilder();
            var tops = new List<Vector3>();
            for (int i = 0; i < NightMarket.Stalls.Length; i++)
            {
                var st = NightMarket.Stalls[i];
                var at = EventsGround.At(EventPlaces.T(st.col, st.row));
                Stall(b, at, EventsGround.Dir(st.heading), (int)st.kind * 2 + i, marketBulbs, marketBulbColours, 2.8f);
                tops.Add(at + Vector3.up * 3.1f - EventsGround.Dir(st.heading) * 0.9f);
            }
            // Zig-zag bulbs over the aisle from one row's canopies to the other's.
            for (int i = 0; i < 3; i++)
            {
                Wire(b, tops[i], tops[3 + i], 0.5f, 0.9f, 0, marketBulbs, marketBulbColours);
                if (i < 2) Wire(b, tops[3 + i], tops[i + 1], 0.5f, 0.9f, 0, marketBulbs, marketBulbColours);
            }
            // The gate at the north end: two posts and a lit board.
            var g0 = EventsGround.At(EventPlaces.T(45.3, 28.15));
            var g1 = EventsGround.At(EventPlaces.T(48.7, 28.15));
            Pole(b, g0, 4.2f);
            Pole(b, g1, 4.2f);
            var mid = (g0 + g1) * 0.5f + Vector3.up * 4.0f;
            b.OrientedBox(signMat, signMat, mid - Vector3.up * 0.35f, new Vector3((g1 - g0).magnitude * 0.82f, 0.7f, 0.12f), 0f);
            Wire(b, g0 + Vector3.up * 4.15f, g1 + Vector3.up * 4.15f, 0.05f, 0.5f, 0, marketBulbs, marketBulbColours);
            b.MergePlain(Mats.PlainCity());
            var go = b.Bake("AuroraNightMarket", root, true, true, false);
            marketLights.Add(Lamp(go.transform, EventsGround.At(EventPlaces.T(47, 29.8), 3.2f), 18f));
            marketLights.Add(Lamp(go.transform, EventsGround.At(EventPlaces.T(47, 33.0), 3.2f), 18f));
            DrawCalls += go.GetComponent<MeshRenderer>().sharedMaterials.Length;
            return go;
        }

        static Light Lamp(Transform parent, Vector3 at, float range)
        {
            var go = new GameObject("StallLight");
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.color = new Color(1f, 0.72f, 0.42f);
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            return l;
        }

        // MARK: Per frame

        public void Show(bool festivalOn, bool marketOn)
        {
            if (festival.activeSelf != festivalOn) festival.SetActive(festivalOn);
            if (market.activeSelf != marketOn) market.SetActive(marketOn);
            if (!festivalOn) { sparks.Clear(); flashLeft = 0; flash.enabled = false; for (int i = 0; i < rocketFuse.Length; i++) rocketFuse[i] = 0; }
        }

        float lastNight = -1f;

        /// <summary>Glow by the time of day, halos near the camera, fireworks while they're on.</summary>
        public void Tick(float dt, Camera cam, float night, bool fireworks)
        {
            if (Mathf.Abs(night - lastNight) > 0.02f)
            {
                lastNight = night;
                lanternMat.SetColor("_EmissionColor", new Color(1f, 0.45f, 0.15f) * Mathf.Lerp(0.25f, 3.2f, night));
                bulbMat.SetColor("_EmissionColor", new Color(1f, 0.82f, 0.55f) * Mathf.Lerp(0.3f, 4.0f, night));
                signMat.SetColor("_EmissionColor", new Color(1f, 0.3f, 0.6f) * Mathf.Lerp(0.2f, 1.6f, night));
                for (int i = 0; i < lanternMats.Length; i++) lanternMats[i].SetColor("_EmissionColor", LanternGlow[i] * Mathf.Lerp(0.25f, 1.5f, night));
                foreach (var l in festivalLights) { l.intensity = night * 5f; l.enabled = night > 0.2f; }
                foreach (var l in marketLights) { l.intensity = night * 45f; l.range = 26f; l.enabled = night > 0.2f; }   // round 11: 7 left the stalls' customers in the dark
            }
            halos.Begin(cam);
            if (night > 0.2f)
            {
                var cp = cam.transform.position;
                byte a = (byte)(Mathf.Clamp01((night - 0.2f) * 1.6f) * 150);
                if (festival.activeSelf) AddHalos(festivalBulbs, festivalBulbColours, cp, a);
                if (market.activeSelf) AddHalos(marketBulbs, marketBulbColours, cp, a);
            }
            halos.End();

            if (fireworks && festival.activeSelf) StepFireworks(dt);
            if (flashLeft > 0f)
            {
                flashLeft -= dt;
                flash.intensity = Mathf.Max(0f, flashLeft) * 9f;
                flash.enabled = flashLeft > 0f;
            }
            sparks.Tick(dt, cam);
        }

        void AddHalos(List<Vector3> pts, List<Color32> cols, Vector3 cam, byte alpha)
        {
            for (int i = 0; i < pts.Count; i++)
            {
                float d2 = (pts[i] - cam).sqrMagnitude;
                if (d2 > 160f * 160f) continue;
                var c = cols[i];
                c.a = alpha;
                halos.Add(pts[i], c.r == 255 && c.g == 150 ? 1.5f : 0.55f, c);
            }
        }

        void StepFireworks(float dt)
        {
            launchClock -= dt;
            if (launchClock <= 0f)
            {
                launchClock = 0.9f + R() * 1.4f;
                Launch();
            }
            for (int i = 0; i < rocketFuse.Length; i++)
            {
                if (rocketFuse[i] <= 0f) continue;
                rocketFuse[i] -= dt;
                rocketVel[i] += Vector3.down * (3.2f * dt);
                rocketPos[i] += rocketVel[i] * dt;
                // The rising trail.
                sparks.Emit(rocketPos[i], -rocketVel[i] * 0.15f + new Vector3(R() - 0.5f, 0, R() - 0.5f), 0.35f, 0.5f, 0.15f, new Color(1f, 0.85f, 0.6f, 0.9f));
                if (rocketFuse[i] <= 0f) Explode(rocketPos[i], Burst[rocketColour[i]]);
            }
        }

        /// <summary>Sends one rocket up over the bay.</summary>
        public void Launch()
        {
            for (int i = 0; i < rocketFuse.Length; i++)
            {
                if (rocketFuse[i] > 0f) continue;
                rocketPos[i] = fireworksAt + new Vector3((R() - 0.5f) * 90f, 0.5f, (R() - 0.5f) * 50f);
                float h = Mathf.Lerp((float)Festival.BurstLow, (float)Festival.BurstHigh, R());
                // Fuse and speed so it bursts near height h (it slows a little on the way up).
                rocketFuse[i] = 2.0f + R() * 0.4f;
                rocketVel[i] = new Vector3((R() - 0.5f) * 3f, h / rocketFuse[i] + 1.6f * rocketFuse[i], (R() - 0.5f) * 3f);
                rocketColour[i] = (int)(R() * Burst.Length) % Burst.Length;
                Launched++;
                return;
            }
        }

        /// <summary>A burst: a sphere of streaks in one colour (two-tone now and then), and the flash.</summary>
        public void Explode(Vector3 at, Color colour)
        {
            Bursts++;
            var second = Burst[(int)(R() * Burst.Length) % Burst.Length];
            bool twoTone = R() < 0.35f;
            int n = 70;
            float speed = 15f + R() * 7f;
            for (int k = 0; k < n; k++)
            {
                // Even-ish directions on a sphere (golden spiral).
                float t = (k + 0.5f) / n;
                float inc = Mathf.Acos(1f - 2f * t), az = Mathf.PI * (1f + Mathf.Sqrt(5f)) * k;
                var dir = new Vector3(Mathf.Sin(inc) * Mathf.Cos(az), Mathf.Cos(inc), Mathf.Sin(inc) * Mathf.Sin(az));
                var c = twoTone && (k & 1) == 1 ? second : colour;
                sparks.Emit(at, dir * (speed * (0.85f + 0.3f * R())), 1.8f + R() * 0.8f, 2.2f, 0.6f, c);
            }
            flash.transform.position = at;
            flash.color = colour;
            flashLeft = 0.45f;
            flash.enabled = true;
        }

        /// <summary>Preview shots: a sky full of bursts at once (no frame loop).</summary>
        public void ShowBurstsForShot(Camera cam, int n)
        {
            for (int i = 0; i < n; i++)
            {
                var at = fireworksAt + new Vector3((R() - 0.5f) * 110f, Mathf.Lerp((float)Festival.BurstLow, (float)Festival.BurstHigh, R()), (R() - 0.5f) * 40f);
                Explode(at, Burst[i % Burst.Length]);
            }
            for (int k = 0; k < 14; k++) sparks.Tick(1f / 30f, cam);
            flash.intensity = 4f;
        }
    }
}
