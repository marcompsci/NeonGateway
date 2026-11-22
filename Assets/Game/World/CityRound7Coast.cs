using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 by the water (phases 10, 14 and 15): Brightwater Marina between the wharf piers (a floating walkway on
    /// pilings with finger slips, cleats and lines, moored runabouts, the jet ski float with the rental fleet, a gangway
    /// down from the quay and the rental kiosk), the bay course's buoys, the Pixel Pier Arcade front on the Sundial
    /// boardwalk, and the beach pitch (lines, goals with nets, corner flags) beside a roped volleyball court.
    /// </summary>
    public sealed partial class CityBuilder
    {
        public int MarinaBoats { get; private set; }
        public int Buoys { get; private set; }
        /// <summary>The marina's walkway end and the kiosk (world), for the preview shot and the smoke test.</summary>
        public Vector3 MarinaPoint { get; private set; }
        public Vector3 KioskPoint { get; private set; }

        const float DeckY = BoatView.WaterLevel + 0.42f;

        void Round7Coast()
        {
            Marina();
            BayBuoys();
            ArcadeFront();
            BeachPitch();
        }

        static Vector3 MW(Vec2 sim, float y = 0f) => Units.ToWorld(sim, y);

        void Marina()
        {
            var b = props.At(825f, 25f);
            var deck = Mats.Lit("r7.pontoon", new Color(0.62f, 0.6f, 0.56f), 0.25f);
            var floatMat = Mats.Lit("r7.float", new Color(0.85f, 0.85f, 0.82f), 0.3f);
            var cleat = Mats.Lit("r7.cleat", new Color(0.55f, 0.57f, 0.6f), 0.55f, 0.7f);
            var rope = Mats.Lit("r7.rope", new Color(0.82f, 0.74f, 0.55f), 0.1f);
            // The walkway (x 823.5-826.5, z 10-40), its floats under, and the fingers off its west side.
            void Pontoon(float x0, float z0, float x1, float z1)
            {
                b.Box(deck, deck, new Vector3(x0, DeckY - 0.08f, z0), new Vector3(x1, DeckY, z1));
                b.Box(floatMat, floatMat, new Vector3(x0 + 0.1f, BoatView.WaterLevel - 0.3f, z0 + 0.1f), new Vector3(x1 - 0.1f, DeckY - 0.08f, z1 - 0.1f));
                // Plank seams across the deck.
                bool alongZ = z1 - z0 > x1 - x0;
                if (alongZ) for (float z = z0 + 0.6f; z < z1; z += 0.6f) b.Box(rope, rope, new Vector3(x0, DeckY, z - 0.01f), new Vector3(x1, DeckY + 0.004f, z + 0.01f));
                else for (float x = x0 + 0.6f; x < x1; x += 0.6f) b.Box(rope, rope, new Vector3(x - 0.01f, DeckY, z0), new Vector3(x + 0.01f, DeckY + 0.004f, z1));
            }
            Pontoon(823.5f, 10f, 826.5f, 40f);
            foreach (float z in new[] { 30f, 22f, 14f }) Pontoon(806f, z - 0.75f, 823.5f, z + 0.75f);
            Pontoon(827f, 14f, 833f, 20f);                      // the jet ski float
            // The gangway down from the quay (y 0) to the walkway, with hand rails.
            var gw0 = new Vector3(823.8f, 0.02f, 43.5f); var gw1 = new Vector3(826.2f, DeckY, 38.5f);
            b.Quad(deck, new Vector3(gw0.x, gw0.y, gw0.z), new Vector3(gw1.x, gw0.y, gw0.z), new Vector3(gw1.x, gw1.y, gw1.z), new Vector3(gw0.x, gw1.y, gw1.z), Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
            foreach (float x in new[] { gw0.x, gw1.x })
                b.Beam(cleat, new Vector3(x, gw0.y + 1f, gw0.z), new Vector3(x, gw1.y + 1f, gw1.z), 0.04f);
            // Pilings every six metres along the walkway and at the finger ends; cleats and a line to each moored boat.
            for (float z = 12f; z <= 40f; z += 6f)
                foreach (float x in new[] { 823.2f, 826.8f }) b.Cylinder(pile, pile, new Vector3(x, -6f, z), 0.2f, 6f + 1.6f, 8);
            foreach (float z in new[] { 30f, 22f, 14f }) b.Cylinder(pile, pile, new Vector3(805.6f, -6f, z), 0.2f, 7.4f, 8);
            for (float z = 13f; z < 40f; z += 4f)
                foreach (float x in new[] { 823.75f, 826.25f }) b.Box(cleat, cleat, new Vector3(x - 0.12f, DeckY, z - 0.04f), new Vector3(x + 0.12f, DeckY + 0.08f, z + 0.04f));
            // Moored runabouts in the slips (bow toward the walkway), and the rental jet skis on their float.
            var hulls = new[] { new Color(0.92f, 0.92f, 0.9f), new Color(0.12f, 0.24f, 0.46f), new Color(0.75f, 0.12f, 0.1f) };
            float[] slips = { 26f, 18f };
            for (int i = 0; i < slips.Length; i++)
            {
                var at = new Vector3(815.5f, BoatView.WaterLevel + 0.05f, slips[i]);
                var mtx = Matrix4x4.TRS(at, Quaternion.Euler(0.8f, 90f, 1.5f * (i % 2 == 0 ? 1 : -1)), Vector3.one);
                BoatShapes.Speedboat(b, mtx, Mats.Paint(hulls[i + 1], 0.7f, 0.05f), Mats.Lit("r7.stripe" + i, i == 0 ? new Color(0.95f, 0.75f, 0.1f) : new Color(0.9f, 0.9f, 0.88f), 0.5f),
                                     Mats.Lit("boat.white", new Color(0.93f, 0.93f, 0.91f), 0.6f), Mats.Lit("boat.dark", new Color(0.07f, 0.075f, 0.085f), 0.45f),
                                     Mats.Lit("boat.deck", new Color(0.55f, 0.56f, 0.55f), 0.2f), Mats.Clear("boat.glass", new Color(0.6f, 0.7f, 0.75f, 0.35f), 0.95f), PropKit.Steel);
                b.Beam(rope, new Vector3(818.4f, BoatView.WaterLevel + 0.7f, slips[i]), new Vector3(823.6f, DeckY + 0.05f, slips[i] + 0.4f), 0.025f);
                b.Beam(rope, new Vector3(812.6f, BoatView.WaterLevel + 0.6f, slips[i]), new Vector3(812f, DeckY + 0.05f, slips[i] + (i == 0 ? 3.25f : -3.25f)), 0.025f);
                MarinaBoats++;
            }
            for (int i = 0; i < 3; i++)
            {
                var at = new Vector3(828.4f + i * 1.9f, DeckY + 0.02f, 17f);
                var mtx = Matrix4x4.TRS(at + Vector3.up * 0.0f, Quaternion.Euler(-3f, 180f, 0f), Vector3.one * 0.92f);
                BoatShapes.JetSki(b, mtx, Mats.Paint(i == 1 ? new Color(0.05f, 0.55f, 0.6f) : new Color(0.95f, 0.45f, 0.08f), 0.75f, 0.05f),
                                  Mats.Lit("boat.accent", new Color(0.95f, 0.95f, 0.95f), 0.55f), Mats.Lit("boat.dark", new Color(0.07f, 0.075f, 0.085f), 0.45f), Mats.Lit("boat.white", new Color(0.93f, 0.93f, 0.91f), 0.6f));
                MarinaBoats++;
            }
            // The rental kiosk on the quay: a small cabin with a counter facing the water, an awning, the signs.
            float kx0 = 829.5f, kx1 = 836.5f, kz0 = 44f, kz1 = 48.5f;
            var kb = blocks.At((kx0 + kx1) * 0.5f, (kz0 + kz1) * 0.5f);
            kb.ABox(fac, CityAtlas.Board, C(0.95f, 0.95f, 0.92f), new Vector3(kx0, 0f, kz0), new Vector3(kx1, 3.1f, kz1), gnd, CityAtlas.RoofMembrane, C(0.8f, 0.8f, 0.8f));
            var counterTop = Mats.Lit("r7.counter", new Color(0.2f, 0.32f, 0.42f), 0.5f);
            kb.Box(counterTop, counterTop, new Vector3(kx0 + 0.6f, 0.95f, kz0 - 0.35f), new Vector3(kx1 - 0.6f, 1.05f, kz0 + 0.02f));
            kb.Box(Mats.Lit("r7.hatch", new Color(0.12f, 0.12f, 0.14f), 0.5f), Mats.Lit("r7.hatch", new Color(0.12f, 0.12f, 0.14f), 0.5f), new Vector3(kx0 + 0.8f, 1.05f, kz0 - 0.01f), new Vector3(kx1 - 0.8f, 2.3f, kz0 + 0.005f));
            var awn = awnings[2 % awnings.Length];
            Awning(dress.At(kx1, kz0), awn, new Vector3((kx0 + kx1) * 0.5f, 0f, kz0), Vector3.right, Vector3.back, kx1 - kx0 - 0.4f, 2.6f);
            BigSign(props.At(kx0, kz0), new Vector3((kx0 + kx1) * 0.5f, 3.55f, kz0 - 0.06f), Vector3.back, "BRIGHTWATER MARINA", 0.62f);
            BigSign(props.At(kx0, kz0), new Vector3((kx0 + kx1) * 0.5f, 2.95f, kz0 - 0.4f), Vector3.back, "BOATS & JET SKIS", 0.34f);
            solids.Box(new Vector3(kx0, 0f, kz0), new Vector3(kx1, 3.1f, kz1));
            FarBox(kx0, kz0, kx1, kz1, 3.1f, CityAtlas.Board, C(0.95f, 0.95f, 0.92f), CityAtlas.RoofMembrane);
            // A life ring on a post at the gangway, and a flag.
            var ring = Mats.Lit("r7.ring", new Color(0.95f, 0.35f, 0.1f), 0.4f);
            var post = new Vector3(821.8f, 0f, 43.2f);
            b.Box(pile, pile, post + new Vector3(-0.06f, 0f, -0.06f), post + new Vector3(0.06f, 1.5f, 0.06f));
            for (int k = 0; k < 10; k++)
            {
                float a0 = k * Mathf.PI / 5f, a1 = (k + 1) * Mathf.PI / 5f;
                b.Beam(ring, post + new Vector3(Mathf.Cos(a0) * 0.32f, 1.1f + Mathf.Sin(a0) * 0.32f, -0.1f), post + new Vector3(Mathf.Cos(a1) * 0.32f, 1.1f + Mathf.Sin(a1) * 0.32f, -0.1f), 0.07f);
            }
            var flagAt = new Vector3(838.5f, 0f, 46f);
            b.Cylinder(metal, metal, flagAt, 0.05f, 6.5f, 6);
            b.Quad(Mats.Lit("r7.flag", new Color(0.1f, 0.5f, 0.6f), 0.2f), flagAt + new Vector3(0f, 5.6f, 0f), flagAt + new Vector3(0f, 6.4f, 0f), flagAt + new Vector3(1.3f, 6.3f, 0.1f), flagAt + new Vector3(1.3f, 5.55f, 0.1f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            MarinaPoint = new Vector3(825f, DeckY, 14f);
            KioskPoint = new Vector3((kx0 + kx1) * 0.5f, 0f, kz0);
        }

        /// <summary>The bay course's buoys: an orange float with a mast and a flag at each, a pair either side of the start.</summary>
        void BayBuoys()
        {
            var b = new MeshBuilder();
            var orange = Mats.Lit("r7.buoy", new Color(1f, 0.42f, 0.05f), 0.5f);
            var white = Mats.Lit("r7.buoywhite", new Color(0.95f, 0.95f, 0.92f), 0.45f);
            var lamp = PropKit.Glow("r7.buoylamp", new Color(1f, 0.85f, 0.4f), new Color(0.3f, 0.25f, 0.1f), new Color(4f, 3.2f, 1.2f));
            var buoys = WaterCourses.BayBuoys;
            for (int i = 0; i < buoys.Length; i++)
            {
                var at = new Vector3((float)buoys[i].x, BoatView.WaterLevel, (float)buoys[i].z);
                foreach (float side in i == 0 ? new[] { -9f, 9f } : new[] { 0f })
                {
                    var p = at + new Vector3(side, 0f, 0f);
                    PropKit.Cone(b, Matrix4x4.identity, orange, p, 0.9f, 0.75f, -0.5f, 0.6f, 12);
                    PropKit.Cone(b, Matrix4x4.identity, white, p, 0.5f, 0.42f, 0.6f, 0.9f, 10);
                    PropKit.Bar(b, Matrix4x4.identity, white, p + Vector3.up * 0.9f, p + Vector3.up * 3.2f, 0.05f, 6);
                    PropKit.Box(b, Matrix4x4.identity, lamp, p + new Vector3(-0.12f, 3.2f, -0.12f), p + new Vector3(0.12f, 3.45f, 0.12f));
                    b.Quad(i == 0 ? Mats.Lit("r7.flagstart", new Color(0.1f, 0.75f, 0.35f), 0.2f) : orange, p + Vector3.up * 2.4f, p + Vector3.up * 3.1f, p + new Vector3(0.9f, 3.0f, 0f), p + new Vector3(0.9f, 2.45f, 0f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                    b.Quad(i == 0 ? Mats.Lit("r7.flagstart", new Color(0.1f, 0.75f, 0.35f), 0.2f) : orange, p + new Vector3(0.9f, 2.45f, 0f), p + new Vector3(0.9f, 3.0f, 0f), p + Vector3.up * 3.1f, p + Vector3.up * 2.4f, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                    Buoys++;
                }
            }
            b.MergePlain(Mats.PlainCity());
            b.Bake("BayBuoys", root, shadows: false, keepReadable: false);
        }

        /// <summary>Pixel Pier Arcade: a two-shack-wide front on the boardwalk (column 101, rows 44-45) - glass, neon bands, the sign.</summary>
        void ArcadeFront()
        {
            Rect(Round7Places.ArcadeCol, Round7Places.ArcadeCol, Round7Places.ArcadeRow0, Round7Places.ArcadeRow1, out float x0, out float z0, out float x1, out float z1);
            float sx0 = x0 + 0.6f, sx1 = x1 - 0.3f, sz0 = z0 + 0.6f, sz1 = z1 - 0.6f, h = 5.4f;
            var b = blocks.At((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
            var paint = C(0.18f, 0.12f, 0.3f);
            b.Wall(fac, new Vector3(sx0, 0, sz0), new Vector3(sx1, 0, sz0), 0f, h, CityAtlas.StuccoPlain, paint);
            b.Wall(fac, new Vector3(sx0, 0, sz1), new Vector3(sx0, 0, sz0), 0f, h, CityAtlas.StuccoPlain, paint);
            b.Wall(fac, new Vector3(sx1, 0, sz1), new Vector3(sx0, 0, sz1), 0f, h, CityAtlas.StuccoPlain, paint);
            b.Wall(fac, new Vector3(sx1, 0, sz0), new Vector3(sx1, 0, sz1), 0f, h, CityAtlas.Shopfront, C(0.6f, 0.5f, 0.85f, 0.9f));
            b.AFloor(gnd, sx0 - 0.3f, sz0 - 0.3f, sx1 + 0.3f, sz1 + 0.3f, h, CityAtlas.RoofMembrane, C(0.6f, 0.6f, 0.62f));
            // Neon bands along the front and a pixel-block frieze.
            var p = props.At(sx1, (sz0 + sz1) * 0.5f);
            foreach (float y in new[] { 0.35f, h - 0.25f }) p.Box(neonPink, neonPink, new Vector3(sx1 + 0.02f, y, sz0), new Vector3(sx1 + 0.1f, y + 0.12f, sz1));
            p.Box(neonTeal, neonTeal, new Vector3(sx1 + 0.02f, 0.35f, sz0), new Vector3(sx1 + 0.1f, h - 0.13f, sz0 + 0.12f));
            p.Box(neonTeal, neonTeal, new Vector3(sx1 + 0.02f, 0.35f, sz1 - 0.12f), new Vector3(sx1 + 0.1f, h - 0.13f, sz1));
            for (int k = 0; k < 12; k++)
            {
                float z = sz0 + 0.8f + k * (sz1 - sz0 - 1.6f) / 11f;
                var m = k % 3 == 0 ? neonGold : k % 3 == 1 ? neonPink : neonTeal;
                p.Box(m, m, new Vector3(sx1 + 0.05f, h + 0.05f + (k % 2) * 0.3f, z - 0.15f), new Vector3(sx1 + 0.25f, h + 0.35f + (k % 2) * 0.3f, z + 0.15f));
            }
            BigSign(dress.At(sx1, sz0), new Vector3(sx1 + 0.3f, h - 1.05f, (sz0 + sz1) * 0.5f), Vector3.right, "PIXEL PIER ARCADE", 0.95f);
            var awn = awnings[5 % awnings.Length];
            Awning(dress.At(sx1, sz0), awn, new Vector3(sx1, 0, (sz0 + sz1) * 0.5f), Vector3.forward, Vector3.right, 3.2f, 2.9f);
            FarBox(sx0, sz0, sx1, sz1, h, CityAtlas.StuccoPlain, paint, CityAtlas.RoofMembrane);
            solids.Box(new Vector3(sx0, 0, sz0), new Vector3(sx1, h, sz1));
        }

        /// <summary>The Sundial Beach pitch and the volleyball court (Round7Places): lines raked into the sand, two goals with
        /// nets, corner flags, the court's boundary rope and its net.</summary>
        void BeachPitch()
        {
            float x0 = (float)Round7Places.PitchX0, x1 = (float)Round7Places.PitchX1, z0 = (float)Round7Places.PitchZ0, z1 = (float)Round7Places.PitchZ1;
            float zc = (z0 + z1) * 0.5f, xc = (x0 + x1) * 0.5f;
            const float y = 0.075f, w = 0.07f;
            var m = marks.At(xc, zc);
            var chalk = Mats.Lit("r7.chalk", new Color(0.96f, 0.95f, 0.9f), 0.2f);
            void L(float ax, float az, float bx, float bz)
            {
                var a = new Vector3(ax, y, az); var e = new Vector3(bx, y, bz);
                var dir = (e - a).normalized; var s = Vector3.Cross(Vector3.up, dir) * w;
                m.Quad(chalk, a - s, e - s, e + s, a + s, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                m.Quad(chalk, a + s, e + s, e - s, a - s, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
            L(x0, z0, x1, z0); L(x1, z0, x1, z1); L(x1, z1, x0, z1); L(x0, z1, x0, z0);
            L(xc, z0, xc, z1);
            for (int k = 0; k < 24; k++)
            {
                float a0 = k * Mathf.PI / 12f, a1 = (k + 1) * Mathf.PI / 12f;
                L(xc + Mathf.Cos(a0) * 3f, zc + Mathf.Sin(a0) * 3f, xc + Mathf.Cos(a1) * 3f, zc + Mathf.Sin(a1) * 3f);
            }
            foreach (var (gx, dir) in new[] { (x0, 1f), (x1, -1f) })
            {
                // The goal box and the penalty spot.
                L(gx, zc - 4f, gx + dir * 5f, zc - 4f); L(gx + dir * 5f, zc - 4f, gx + dir * 5f, zc + 4f); L(gx + dir * 5f, zc + 4f, gx, zc + 4f);
                L(gx + dir * 6f - 0.15f, zc, gx + dir * 6f + 0.15f, zc);
                Goal(new Vector3(gx, 0.05f, zc), dir);
            }
            var pb = props.At(xc, zc);
            var flagMat = Mats.Lit("r7.cornerflag", new Color(0.95f, 0.85f, 0.15f), 0.3f);
            foreach (var (cx, cz) in new[] { (x0, z0), (x0, z1), (x1, z0), (x1, z1) })
            {
                var at = new Vector3(cx, 0.05f, cz);
                pb.Cylinder(chalk, chalk, at, 0.025f, 1.5f, 5);
                pb.Quad(flagMat, at + Vector3.up * 1.15f, at + Vector3.up * 1.5f, at + new Vector3(0.45f, 1.42f, 0.05f), at + new Vector3(0.45f, 1.2f, 0.05f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                pb.Quad(flagMat, at + new Vector3(0.45f, 1.2f, 0.05f), at + new Vector3(0.45f, 1.42f, 0.05f), at + Vector3.up * 1.5f, at + Vector3.up * 1.15f, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
            // Volleyball: a blue boundary rope on pegs, the net across the middle.
            float vx0 = (float)Round7Places.VolleyX0, vx1 = (float)Round7Places.VolleyX1, vz0 = (float)Round7Places.VolleyZ0, vz1 = (float)Round7Places.VolleyZ1;
            var ropeBlue = Mats.Lit("r7.rope.blue", new Color(0.15f, 0.35f, 0.8f), 0.3f);
            var vb = props.At((vx0 + vx1) * 0.5f, (vz0 + vz1) * 0.5f);
            void Rope(float ax, float az, float bx, float bz) => vb.Box(ropeBlue, ropeBlue, new Vector3(Mathf.Min(ax, bx) - 0.03f, 0.05f, Mathf.Min(az, bz) - 0.03f), new Vector3(Mathf.Max(ax, bx) + 0.03f, 0.1f, Mathf.Max(az, bz) + 0.03f));
            Rope(vx0, vz0, vx1, vz0); Rope(vx0, vz1, vx1, vz1); Rope(vx0, vz0, vx0, vz1); Rope(vx1, vz0, vx1, vz1);
            float nx = (vx0 + vx1) * 0.5f;
            var netMat = Mats.Clear("r7.net", new Color(0.12f, 0.12f, 0.12f, 0.55f), 0.2f);
            foreach (float z in new[] { vz0 - 0.8f, vz1 + 0.8f }) vb.Cylinder(metal, metal, new Vector3(nx, 0f, z), 0.06f, 2.55f, 6);
            vb.Box(chalk, chalk, new Vector3(nx - 0.02f, 2.3f, vz0 - 0.8f), new Vector3(nx + 0.02f, 2.43f, vz1 + 0.8f));
            vb.Quad(netMat, new Vector3(nx, 1.6f, vz0 - 0.8f), new Vector3(nx, 2.3f, vz0 - 0.8f), new Vector3(nx, 2.3f, vz1 + 0.8f), new Vector3(nx, 1.6f, vz1 + 0.8f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            vb.Quad(netMat, new Vector3(nx, 1.6f, vz1 + 0.8f), new Vector3(nx, 2.3f, vz1 + 0.8f), new Vector3(nx, 2.3f, vz0 - 0.8f), new Vector3(nx, 1.6f, vz0 - 0.8f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            // A ball by the court and one on the centre spot.
            var ball = Mats.Lit("r7.ball", new Color(0.95f, 0.95f, 0.92f), 0.45f);
            vb.Blob(ball, new Vector3(vx0 + 2f, 0.16f, vz0 - 1.2f), Vector3.one * 0.11f);
            pb.Blob(ball, new Vector3(xc, 0.16f, zc), Vector3.one * 0.11f);
        }

        void Goal(Vector3 mouth, float dir)
        {
            const float W = (float)Round7Places.GoalWidthMetres, H = (float)Round7Places.GoalHeightMetres, Depth = 1.4f;
            var b = props.At(mouth);
            var white = Mats.Lit("r7.goal", new Color(0.95f, 0.95f, 0.93f), 0.45f);
            var net = Mats.Clear("r7.goalnet", new Color(0.9f, 0.9f, 0.9f, 0.28f), 0.2f);
            float hw = W * 0.5f;
            var back = Vector3.right * (-dir * Depth);
            Vector3 P(float dz, float yy, bool rear = false) => mouth + new Vector3(0f, yy, dz) + (rear ? back : Vector3.zero);
            b.Beam(white, P(-hw, 0f), P(-hw, H), 0.06f);
            b.Beam(white, P(hw, 0f), P(hw, H), 0.06f);
            b.Beam(white, P(-hw, H), P(hw, H), 0.06f);
            b.Beam(white, P(-hw, H), P(-hw, 0f, true), 0.035f);
            b.Beam(white, P(hw, H), P(hw, 0f, true), 0.035f);
            b.Beam(white, P(-hw, 0f, true), P(hw, 0f, true), 0.035f);
            // Net: the back slope and two sides (both faces).
            void Two(Vector3 a, Vector3 e, Vector3 c, Vector3 dd)
            {
                b.Quad(net, a, e, c, dd, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
                b.Quad(net, dd, c, e, a, Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
            Two(P(-hw, 0f, true), P(-hw, H), P(hw, H), P(hw, 0f, true));
            Two(P(-hw, 0f), P(-hw, H), P(-hw, 0f, true), P(-hw, 0f, true));
            Two(P(hw, 0f), P(hw, H), P(hw, 0f, true), P(hw, 0f, true));
        }
    }
}
