using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 props: the three food vendors (a taco truck, a coffee cart, a smoothie stand), the beach gym's bars and
    /// box, the half-court's hoop and lines, the bait shop kiosk and a rail at the pier end, the meet lot's bay lines
    /// and lamps, glowing door signs for the clothing store and the barber, a beacon over a street event, the
    /// basketball in flight and the fishing line and bobber. Built once; Tick allocates nothing.
    /// </summary>
    public sealed class LifeSimViews
    {
        readonly Transform root;
        readonly Mesh cube, cylinder, sphere;
        readonly Transform beacon, ball, bobber, line;
        readonly Material beaconMat;
        Vector3 ballFrom, ballTo, ballMiss;
        float ballT = -1;
        bool ballIn;
        public bool BallFlying => ballT >= 0 && ballT < 1;
        public bool BeaconShown => beacon.gameObject.activeSelf;
        public bool BobberShown => bobber.gameObject.activeSelf;
        public int PropsBuilt { get; private set; }

        public LifeSimViews(Transform parent)
        {
            root = new GameObject("Round6Props").transform;
            root.SetParent(parent, false);
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var metal = Mats.Lit("r6.metal", new Color(0.6f, 0.62f, 0.66f), 0.6f, 0.85f);
            var white = Mats.Lit("r6.white", new Color(0.93f, 0.93f, 0.9f), 0.4f);
            var wood = Mats.Lit("r6.wood", new Color(0.52f, 0.36f, 0.22f), 0.3f);
            var rubber = Mats.Lit("r6.rubber", new Color(0.12f, 0.12f, 0.13f), 0.2f);
            var orange = Mats.Lit("r6.orange", new Color(0.95f, 0.45f, 0.08f), 0.45f);
            var lineMat = Mats.Lit("r6.courtline", new Color(0.95f, 0.95f, 0.92f), 0.2f);

            // Food vendors.
            var taco = Mats.Lit("r6.taco", new Color(0.95f, 0.75f, 0.2f), 0.45f, 0.1f);
            var coffee = Mats.Lit("r6.coffee", new Color(0.35f, 0.22f, 0.14f), 0.4f);
            var mango = Mats.Lit("r6.mango", new Color(1f, 0.55f, 0.25f), 0.4f);
            var awning = Mats.Glow("r6.awning", new Color(0.95f, 0.3f, 0.5f), new Color(0.9f, 0.25f, 0.45f) * 0.5f);
            for (int i = 0; i < Food.Vendors.Count; i++)
            {
                var v = Food.Vendors[i];
                var at = Units.ToWorld(v.At) + new Vector3(0, 0, 2.2f);
                var g = Group(v.Name, at);
                if (v.Id == "tacos")
                {
                    Part(g, "Body", cube, taco, new Vector3(0, 1.45f, 0), new Vector3(5.6f, 2.5f, 2.3f));
                    Part(g, "Cab", cube, taco, new Vector3(3.3f, 1.1f, 0), new Vector3(1.3f, 1.8f, 2.2f));
                    Part(g, "Hatch", cube, awning, new Vector3(0, 2.45f, -1.35f), new Vector3(3.6f, 0.08f, 0.9f));
                    Part(g, "Counter", cube, white, new Vector3(0, 1.15f, -1.2f), new Vector3(3.4f, 0.08f, 0.35f));
                    foreach (float x in new[] { -1.9f, 1.9f, 3.3f })
                        Part(g, "Wheel", cylinder, rubber, new Vector3(x, 0.38f, -1.1f), new Vector3(0.75f, 0.12f, 0.75f), Quaternion.Euler(90, 0, 0));
                }
                else if (v.Id == "coffee")
                {
                    Part(g, "Cart", cube, coffee, new Vector3(0, 0.75f, 0), new Vector3(1.8f, 1.0f, 0.9f));
                    Part(g, "Top", cube, white, new Vector3(0, 1.28f, 0), new Vector3(1.9f, 0.06f, 1.0f));
                    Part(g, "Pole", cylinder, metal, new Vector3(0, 1.9f, 0), new Vector3(0.05f, 0.6f, 0.05f));
                    Part(g, "Umbrella", cylinder, awning, new Vector3(0, 2.5f, 0), new Vector3(2.2f, 0.04f, 2.2f));
                    foreach (float x in new[] { -0.7f, 0.7f })
                        Part(g, "Wheel", cylinder, rubber, new Vector3(x, 0.25f, -0.5f), new Vector3(0.5f, 0.05f, 0.5f), Quaternion.Euler(90, 0, 0));
                }
                else
                {
                    Part(g, "Stand", cube, mango, new Vector3(0, 0.6f, 0), new Vector3(2.4f, 1.2f, 1.1f));
                    Part(g, "Bar", cube, white, new Vector3(0, 1.23f, 0), new Vector3(2.5f, 0.06f, 1.2f));
                    foreach (float x in new[] { -1.1f, 1.1f })
                        Part(g, "Post", cube, wood, new Vector3(x, 1.8f, 0.45f), new Vector3(0.08f, 1.2f, 0.08f));
                    Part(g, "Roof", cube, awning, new Vector3(0, 2.45f, 0.1f), new Vector3(2.8f, 0.08f, 1.6f));
                }
            }

            // The beach gym: two pull-up bars, a plyo box, a bench, a mat.
            {
                var g = Group("BeachGym", Units.ToWorld(LifeSpots.Gym) + new Vector3(0, 0, 2.5f));
                foreach (float x in new[] { -1.6f, 1.6f })
                {
                    Part(g, "Upright", cylinder, metal, new Vector3(x - 0.9f, 1.25f, 0), new Vector3(0.09f, 1.25f, 0.09f));
                    Part(g, "Upright", cylinder, metal, new Vector3(x + 0.9f, 1.25f, 0), new Vector3(0.09f, 1.25f, 0.09f));
                    Part(g, "Bar", cylinder, metal, new Vector3(x, 2.45f, 0), new Vector3(0.05f, 0.92f, 0.05f), Quaternion.Euler(0, 0, 90));
                }
                Part(g, "Box", cube, wood, new Vector3(0, 0.3f, -1.8f), new Vector3(0.75f, 0.6f, 0.6f));
                Part(g, "Bench", cube, rubber, new Vector3(-2.6f, 0.45f, -1.6f), new Vector3(1.6f, 0.12f, 0.4f));
                Part(g, "Mat", cube, orange, new Vector3(1.5f, 0.02f, -1.7f), new Vector3(1.8f, 0.03f, 1.0f));
            }

            // The half-court: the hoop (pole, board, rim), the key and the arc in paint.
            {
                var hoop = Units.ToWorld(LifeSpots.Hoop);
                var g = Group("HalfCourt", hoop);
                Part(g, "Pole", cylinder, metal, new Vector3(0, 1.6f, 0.9f), new Vector3(0.14f, 1.6f, 0.14f));
                Part(g, "Arm", cube, metal, new Vector3(0, 3.2f, 0.55f), new Vector3(0.12f, 0.12f, 0.8f));
                Part(g, "Board", cube, white, new Vector3(0, 3.35f, 0.15f), new Vector3(1.8f, 1.05f, 0.05f));
                Part(g, "Rim", cylinder, orange, new Vector3(0, 3.05f, -0.15f), new Vector3(0.46f, 0.01f, 0.46f));
                // Court lines (the hoop is at the north end; the court runs south = -z in world).
                Part(g, "KeyL", cube, lineMat, new Vector3(-2.45f, 0.02f, -2.9f), new Vector3(0.06f, 0.01f, 5.8f), Quaternion.identity, false);
                Part(g, "KeyR", cube, lineMat, new Vector3(2.45f, 0.02f, -2.9f), new Vector3(0.06f, 0.01f, 5.8f), Quaternion.identity, false);
                Part(g, "FreeThrow", cube, lineMat, new Vector3(0, 0.02f, -5.8f), new Vector3(4.9f, 0.01f, 0.06f), Quaternion.identity, false);
                for (int i = 0; i <= 12; i++)
                {
                    float a = Mathf.Lerp(-80f, 80f, i / 12f) * Mathf.Deg2Rad;
                    Part(g, "Arc", cube, lineMat, new Vector3(Mathf.Sin(a) * 6.75f, 0.02f, -Mathf.Cos(a) * 6.75f), new Vector3(0.9f, 0.01f, 0.06f), Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0), false);
                }
            }

            // The pier: a rail at the end and the bait shop kiosk.
            {
                var g = Group("PierEnd", Units.ToWorld(LifeSpots.FishingSpot));
                Part(g, "Rail", cube, wood, new Vector3(1.4f, 1.0f, 0), new Vector3(0.08f, 0.08f, 4f));
                foreach (float z in new[] { -1.9f, 0f, 1.9f }) Part(g, "Post", cube, wood, new Vector3(1.4f, 0.5f, z), new Vector3(0.1f, 1f, 0.1f));
                Part(g, "Bucket", cylinder, orange, new Vector3(-0.4f, 0.18f, 0.6f), new Vector3(0.32f, 0.18f, 0.32f));
                var k = Group(Fishing.ShopName, Units.ToWorld(LifeSpots.BaitShop) + new Vector3(0, 0, 2.2f));
                Part(k, "Hut", cube, Mats.Lit("r6.bait", new Color(0.2f, 0.45f, 0.55f), 0.35f), new Vector3(0, 1.2f, 0), new Vector3(2.4f, 2.4f, 1.8f));
                Part(k, "Sign", cube, Mats.Glow("r6.baitsign", new Color(0.3f, 0.9f, 1f), new Color(0.3f, 0.9f, 1f) * 0.8f), new Vector3(0, 2.7f, -0.9f), new Vector3(2f, 0.4f, 0.05f));
                Part(k, "Counter", cube, white, new Vector3(0, 1.0f, -1.0f), new Vector3(2f, 0.08f, 0.35f));
            }

            // The meet lot: bay lines and two tall lamps.
            {
                var bayLine = Mats.Glow("r6.bayline", new Color(1f, 0.3f, 0.7f), new Color(1f, 0.25f, 0.7f) * 0.9f);
                foreach (var bay in LifeSpots.MeetBays)
                {
                    var c = Units.ToWorld(bay);
                    Part(root, "BayL", cube, bayLine, c + new Vector3(-1.5f, 0.02f, 0), new Vector3(0.1f, 0.01f, 5f), Quaternion.identity, false);
                    Part(root, "BayR", cube, bayLine, c + new Vector3(1.5f, 0.02f, 0), new Vector3(0.1f, 0.01f, 5f), Quaternion.identity, false);
                }
                var lot = Units.ToWorld(LifeSpots.MeetLot);
                var lamp = Mats.Glow("r6.lamp", new Color(1f, 0.9f, 0.7f), new Color(1.5f, 1.3f, 0.9f));
                foreach (float x in new[] { -30f, 30f })
                {
                    Part(root, "LampPost", cylinder, metal, lot + new Vector3(x, 4f, 6f), new Vector3(0.18f, 4f, 0.18f));
                    Part(root, "Lamp", cube, lamp, lot + new Vector3(x, 8.1f, 6f), new Vector3(1.2f, 0.2f, 0.5f), Quaternion.identity, false);
                }
            }

            // Door signs.
            Sign(Wardrobe.StoreName, LifeSpots.ClothingDoor, new Color(1f, 0.62f, 0.25f));
            Sign(Barber.ShopName, LifeSpots.BarberDoor, new Color(0.3f, 0.95f, 0.9f));

            // Live bits.
            beaconMat = Mats.Glow("r6.beacon", new Color(0.3f, 0.95f, 0.9f, 0.6f), new Color(0.3f, 1.4f, 1.3f));
            beacon = Part(root, "EventBeacon", cylinder, beaconMat, Vector3.zero, new Vector3(1.2f, 14f, 1.2f), Quaternion.identity, false);
            beacon.gameObject.SetActive(false);
            ball = Part(root, "Basketball", sphere, orange, Vector3.zero, Vector3.one * 0.24f, Quaternion.identity, false);
            ball.gameObject.SetActive(false);
            bobber = Part(root, "Bobber", sphere, Mats.Lit("r6.bobber", new Color(0.95f, 0.15f, 0.15f), 0.5f), Vector3.zero, Vector3.one * 0.12f, Quaternion.identity, false);
            bobber.gameObject.SetActive(false);
            line = Part(root, "FishingLine", cylinder, Mats.Lit("r6.fishline", new Color(0.9f, 0.9f, 0.9f), 0.4f), Vector3.zero, Vector3.one, Quaternion.identity, false);
            line.gameObject.SetActive(false);
        }

        void Sign(string name, Vec2 door, Color c)
        {
            var at = Units.ToWorld(door) + new Vector3(0, 3.4f, 1.2f);
            Part(root, name + " sign", cube, Mats.Glow("r6.sign." + name, c, c * 0.9f), at, new Vector3(3.2f, 0.55f, 0.08f), Quaternion.identity, false);
        }

        Transform Group(string name, Vector3 at)
        {
            var g = new GameObject(name).transform;
            g.SetParent(root, false);
            g.localPosition = at;
            return g;
        }

        Transform Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 scale, Quaternion? rot = null, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            PropsBuilt++;
            return go.transform;
        }

        /// <summary>A shot: the ball arcs from the hand to the rim; in, it drops through; out, it bounces off.</summary>
        public void Shoot(Vector3 from, Vector3 rim, Court.Result r)
        {
            ballFrom = from;
            ballTo = rim;
            ballIn = Court.Scores(r);
            ballMiss = rim + new Vector3(r == Court.Result.Rim ? 0.6f : 1.4f, -0.4f, r == Court.Result.Rim ? 0.3f : -0.8f);
            ballT = 0;
            ball.gameObject.SetActive(true);
        }

        public void EndActivity()
        {
            ballT = -1;
            ball.gameObject.SetActive(false);
            bobber.gameObject.SetActive(false);
            line.gameObject.SetActive(false);
        }

        public void Tick(City city, Vec2? ping, FishingSession fishing, Vector3 camera, float night, float dt)
        {
            // Event beacon.
            bool on = ping != null;
            if (beacon.gameObject.activeSelf != on) beacon.gameObject.SetActive(on);
            if (on) beacon.localPosition = Units.ToWorld(ping.Value) + Vector3.up * 14f;
            // The ball.
            if (ballT >= 0)
            {
                ballT += dt / 0.9f;
                Vector3 p;
                if (ballT < 1)
                {
                    p = Vector3.Lerp(ballFrom, ballTo, ballT);
                    p.y += Mathf.Sin(ballT * Mathf.PI) * 2.4f;
                }
                else
                {
                    float k = Mathf.Min(1, (ballT - 1) * 2f);
                    p = ballIn ? ballTo + Vector3.down * (k * 2.9f) : Vector3.Lerp(ballTo, ballMiss, k) + Vector3.down * (k * k * 2.4f);
                }
                ball.localPosition = p;
                if (ballT > 1.6f) { ballT = -1; ball.gameObject.SetActive(false); }
            }
            // The fishing line and bobber.
            bool fish = fishing != null && fishing.Now != FishingSession.Stage.Idle && fishing.Now != FishingSession.Stage.Lost && fishing.Now != FishingSession.Stage.Landed;
            if (bobber.gameObject.activeSelf != fish) { bobber.gameObject.SetActive(fish); line.gameObject.SetActive(fish); }
            if (fish)
            {
                var hand = Units.ToWorld(LifeSpots.FishingSpot) + new Vector3(0.9f, 2.3f, 0);
                float cast = fishing.Now == FishingSession.Stage.Casting ? Mathf.Clamp01((float)(fishing.Clock / FishingSession.CastSeconds)) : 1f;
                var water = Units.ToWorld(LifeSpots.FishingSpot) + new Vector3(9f * cast, -1.2f, 0);
                float bob = fishing.Now == FishingSession.Stage.Bite ? Mathf.Sin(Time.time * 30f) * 0.12f - 0.1f
                          : fishing.Now == FishingSession.Stage.Reeling ? -0.2f : Mathf.Sin(Time.time * 2f) * 0.03f;
                var b = water + Vector3.up * bob;
                if (cast < 1) b.y += Mathf.Sin(cast * Mathf.PI) * 2.5f;
                bobber.localPosition = b;
                var mid = (hand + b) * 0.5f;
                var d = b - hand;
                line.localPosition = mid;
                line.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                line.localScale = new Vector3(0.012f, d.magnitude * 0.5f, 0.012f);
            }
        }
    }
}
