using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 (phase 27): procedural meshes for the invented watches (NeonCore/Loot/Watches.cs), built from each watch's
    /// design fields: the case shape (round, cushion, tonneau, the Kairovant shield, barrel), metal, bezel (dive ticks, a
    /// stepped ring, the Aubervane tide ring), dial colour and finish (sunburst rays, wave lines, open-work rings), the
    /// markers, the hands, complications (a moon window, chronograph sub-dials, the orbital satellites, a big date, a
    /// power-reserve arc), the crown (at three, or at four on a Kairovant) and the strap. Built at 1:1 scale (a 40 mm watch
    /// is 0.04 m across) lying face up, 12 o'clock toward +z; scale the object to show it bigger. One baked mesh each.
    /// Nothing copies a real maker's design: no crown logos, no screwed octagon bezels.
    /// </summary>
    public static class WatchModels
    {
        static Color Metal(WatchMetal m) => m switch
        {
            WatchMetal.RoseGold => new Color(0.86f, 0.56f, 0.44f),
            WatchMetal.YellowGold => new Color(0.9f, 0.72f, 0.32f),
            WatchMetal.Titanium => new Color(0.55f, 0.56f, 0.58f),
            WatchMetal.BlackCeramic => new Color(0.06f, 0.06f, 0.07f),
            WatchMetal.Platinum => new Color(0.82f, 0.83f, 0.85f),
            _ => new Color(0.75f, 0.76f, 0.78f),
        };

        static Material MetalMat(WatchMetal m) => Mats.Lit("w.metal." + m, Metal(m), m == WatchMetal.BlackCeramic ? 0.85f : 0.8f, m == WatchMetal.BlackCeramic ? 0.1f : 0.95f);
        static Color ToColor(Rgb c) => new Color(c.R, c.G, c.B);
        static Material Flat(string key, Color c, float smooth = 0.5f) => Mats.Lit("w." + key, c, smooth);

        /// <summary>The case outline at radius scale 1 for angle a (radians, 0 = 12 o'clock, clockwise).</summary>
        static Vector2 Outline(WatchCase cs, float a)
        {
            float s = Mathf.Sin(a), c = Mathf.Cos(a);
            switch (cs)
            {
                case WatchCase.Cushion:
                {
                    // A squircle: round corners on a square.
                    float p = 4f;
                    float r = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(s), p) + Mathf.Pow(Mathf.Abs(c), p), 1f / p);
                    return new Vector2(s, c) * r * 0.92f;
                }
                case WatchCase.Tonneau:
                {
                    // Taller than wide, barrel sides.
                    float r = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(s) / 0.82f, 3f) + Mathf.Pow(Mathf.Abs(c) / 1.12f, 3f), 1f / 3f);
                    return new Vector2(s, c) * r;
                }
                case WatchCase.Barrel:
                {
                    float r = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(s) / 1.08f, 3f) + Mathf.Pow(Mathf.Abs(c) / 0.9f, 3f), 1f / 3f);
                    return new Vector2(s, c) * r;
                }
                case WatchCase.Shield:
                {
                    // Kairovant's asymmetric shield: a flat top, a pointed bottom, the right flank pushed out for the crown at four.
                    float r = 1f;
                    if (c > 0.55f) r = 0.9f / c * 0.62f + 0.38f;            // flat-ish top
                    else if (c < -0.4f) r = 1.12f - 0.25f * Mathf.Abs(s);    // the point
                    if (s > 0.2f && c < 0.2f) r *= 1.06f;                    // the crown guard
                    return new Vector2(s, c) * Mathf.Clamp(r, 0.85f, 1.15f);
                }
                default: return new Vector2(s, c);
            }
        }

        /// <summary>Builds a watch under `parent` (local origin at the centre of the case back).</summary>
        public static GameObject Build(WatchDef w, Transform parent, bool shadows = false)
        {
            var b = new MeshBuilder();
            var m = Matrix4x4.identity;
            float R = w.Size * 0.0005f;           // case radius in metres
            float h = R * 0.32f;                  // case height
            var metal = MetalMat(w.Metal);
            var dial = Mats.Lit("w.dial." + w.Id, ToColor(w.Dial), w.Finish == DialFinish.Lacquer ? 0.9f : 0.55f, 0.1f);
            const int N = 40;
            // Case: side walls and the top rim (outline at R, the dial opening at 0.82R).
            for (int i = 0; i < N; i++)
            {
                float a0 = i * Mathf.PI * 2f / N, a1 = (i + 1) * Mathf.PI * 2f / N;
                var o0 = Outline(w.Case, a0) * R; var o1 = Outline(w.Case, a1) * R;
                var i0 = Outline(w.Case, a0) * R * 0.84f; var i1 = Outline(w.Case, a1) * R * 0.84f;
                Vector3 P(Vector2 v, float y) => new Vector3(v.x, y, v.y);
                PropKit.Q(b, m, metal, P(o0, 0), P(o1, 0), P(o1, h), P(o0, h), new Vector3(o0.x + o1.x, 0, o0.y + o1.y));
                PropKit.Q(b, m, metal, P(o0, h), P(o1, h), P(i1, h * 1.08f), P(i0, h * 1.08f), Vector3.up);
                // Dial: a fan of triangles at h*0.82 (shows the finish through the vertex tint).
                float shade = w.Finish == DialFinish.Sunburst ? 0.82f + 0.18f * Mathf.Abs(Mathf.Sin(a0 * 6f))
                            : w.Finish == DialFinish.TideWave ? 0.88f + 0.12f * Mathf.Sin(a0 * 14f)
                            : w.Finish == DialFinish.Stone ? 0.85f + 0.15f * Mathf.PerlinNoise(a0 * 3f, 0.3f) : 1f;
                var tint = new Color(shade, shade, shade);
                PropKit.Q(b, m, dial, Vector3.up * h * 0.82f, P(i0, h * 0.82f), P(i1, h * 0.82f), Vector3.up * h * 0.82f, Vector3.up, tint);
                // Inner wall between the dial and the rim.
                PropKit.Q(b, m, metal, P(i0, h * 0.82f), P(i1, h * 0.82f), P(i1, h * 1.08f), P(i0, h * 1.08f), -new Vector3(i0.x + i1.x, 0, i0.y + i1.y));
            }
            float top = h * 0.83f, dialR = R * 0.82f;
            Vector3 D(float a, float r, float y = 0f) => new Vector3(Mathf.Sin(a) * r, top + y, Mathf.Cos(a) * r);

            // Open-work: a darker ring of "wheels" through the dial.
            if (w.Finish == DialFinish.OpenWork)
            {
                var gear = Flat("gear", new Color(0.72f, 0.6f, 0.35f), 0.7f);
                foreach (var (gx, gz, gr) in new[] { (0.3f, 0.25f, 0.28f), (-0.32f, 0.1f, 0.22f), (0.05f, -0.35f, 0.25f) })
                    for (int k = 0; k < 14; k++)
                    {
                        float a0 = k * Mathf.PI / 7f, a1 = (k + 1) * Mathf.PI / 7f;
                        var c0 = new Vector3(gx * dialR, top + 0.0002f, gz * dialR);
                        PropKit.Q(b, m, gear, c0 + new Vector3(Mathf.Sin(a0), 0, Mathf.Cos(a0)) * gr * dialR, c0 + new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1)) * gr * dialR,
                                  c0 + new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1)) * gr * dialR * 0.7f, c0 + new Vector3(Mathf.Sin(a0), 0, Mathf.Cos(a0)) * gr * dialR * 0.7f, Vector3.up);
                    }
            }

            // Bezel.
            var bezelMat = w.Bezel == BezelStyle.DiveTicks ? Flat("bezel.dive", new Color(0.05f, 0.06f, 0.09f), 0.8f) : metal;
            if (w.Bezel != BezelStyle.Plain)
                for (int i = 0; i < 60; i++)
                {
                    float a = i * Mathf.PI * 2f / 60f;
                    bool major = i % 5 == 0;
                    float len = w.Bezel == BezelStyle.DiveTicks ? (major ? 0.09f : 0.05f) : w.Bezel == BezelStyle.TideRing ? 0.04f + 0.03f * (i % 2) : 0.03f;
                    if (w.Bezel == BezelStyle.Stepped && i % 3 != 0) continue;
                    var p0 = D(a, R * 0.93f, h * 0.27f); var p1 = D(a, R * (0.93f - len), h * 0.27f);
                    PropKit.Bar(b, m, w.Bezel == BezelStyle.DiveTicks ? Flat("bezel.tick", new Color(0.92f, 0.92f, 0.88f)) : bezelMat, p0, p1, R * 0.012f, 4);
                }

            // Markers.
            var mark = Flat("mark." + w.Metal, Metal(w.Metal == WatchMetal.BlackCeramic ? WatchMetal.Steel : w.Metal), 0.7f);
            var lume = Mats.Glow("w.lume", new Color(0.85f, 0.95f, 0.8f), new Color(0.25f, 0.45f, 0.3f), 0.5f);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f;
                if (w.Maker == WatchMaker.Aubervane && i == 0) continue;   // the open triangle goes there
                if (w.Complication == Complication.Moonphase && i == 6) continue;
                var outer = D(a, dialR * 0.88f, 0.0002f); var inner = D(a, dialR * 0.72f, 0.0002f);
                switch (w.Markers)
                {
                    case MarkerStyle.Dots: PropKit.Cone(b, m, lume, D(a, dialR * 0.8f), dialR * 0.055f, dialR * 0.055f, 0f, 0.0003f, 8); break;
                    case MarkerStyle.Diamonds: PropKit.Cone(b, m, Mats.Lit("w.diamond", new Color(0.95f, 0.97f, 1f), 0.95f, 0.2f), D(a, dialR * 0.8f), dialR * 0.05f, 0f, 0f, 0.0008f, 4); break;
                    case MarkerStyle.Arrows: PropKit.Bar(b, m, i % 3 == 0 ? lume : mark, outer, inner, dialR * 0.035f, 3); break;
                    case MarkerStyle.Numerals: PropKit.Bar(b, m, mark, outer, D(a, dialR * (i % 3 == 0 ? 0.66f : 0.76f), 0.0002f), dialR * 0.028f, 4); break;
                    default: PropKit.Bar(b, m, mark, outer, inner, dialR * 0.022f, 4); break;
                }
            }
            if (w.Maker == WatchMaker.Aubervane)
            {
                // The signature: an open triangle at twelve.
                var t0 = D(0, dialR * 0.9f, 0.0003f); var tl = D(-0.11f, dialR * 0.7f, 0.0003f); var tr = D(0.11f, dialR * 0.7f, 0.0003f);
                PropKit.Bar(b, m, mark, t0, tl, dialR * 0.02f, 4);
                PropKit.Bar(b, m, mark, t0, tr, dialR * 0.02f, 4);
                PropKit.Bar(b, m, mark, tl, tr, dialR * 0.02f, 4);
            }

            // Complications.
            var sub = Flat("sub." + w.Id, ToColor(w.Dial) * 0.75f + new Color(0.05f, 0.05f, 0.05f), 0.5f);
            switch (w.Complication)
            {
                case Complication.Moonphase:
                    PropKit.Cone(b, m, Flat("moonsky", new Color(0.05f, 0.08f, 0.25f)), D(Mathf.PI, dialR * 0.45f), dialR * 0.24f, dialR * 0.24f, 0f, 0.0003f, 18);
                    PropKit.Cone(b, m, Mats.Lit("w.moon", new Color(0.95f, 0.82f, 0.4f), 0.9f, 0.9f), D(Mathf.PI, dialR * 0.45f) + new Vector3(dialR * 0.07f, 0, 0), dialR * 0.1f, dialR * 0.1f, 0.0003f, 0.0006f, 14);
                    break;
                case Complication.Chrono:
                    foreach (float a in new[] { Mathf.PI * 0.5f, Mathf.PI, Mathf.PI * 1.5f })
                        PropKit.Cone(b, m, sub, D(a, dialR * 0.45f), dialR * 0.2f, dialR * 0.2f, 0f, 0.0003f, 16);
                    break;
                case Complication.BigDate:
                    PropKit.Box(b, m, Flat("date", new Color(0.97f, 0.97f, 0.95f)), D(0, dialR * 0.5f) + new Vector3(-dialR * 0.18f, 0, -dialR * 0.08f), D(0, dialR * 0.5f) + new Vector3(dialR * 0.18f, 0.0004f, dialR * 0.08f));
                    break;
                case Complication.PowerReserve:
                    for (int k = 0; k < 9; k++) PropKit.Bar(b, m, lume, D(-0.9f + k * 0.22f, dialR * 0.58f, 0.0003f), D(-0.9f + k * 0.22f, dialR * 0.5f, 0.0003f), dialR * 0.012f, 3);
                    break;
                case Complication.Orbital:
                    // Three satellites on the orbit ring (no hands): the one at the top reads the hour.
                    for (int k = 0; k < 3; k++)
                    {
                        float a = k * Mathf.PI * 2f / 3f + 0.35f;
                        PropKit.Cone(b, m, Mats.Lit("w.sat", new Color(0.95f, 0.4f, 0.75f), 0.8f, 0.6f), D(a, dialR * 0.62f), dialR * 0.07f, dialR * 0.07f, 0.0003f, 0.0012f, 10);
                    }
                    for (int k = 0; k < 36; k++) PropKit.Bar(b, m, mark, D(k * Mathf.PI / 18f, dialR * 0.62f, 0.0002f), D((k + 0.5f) * Mathf.PI / 18f, dialR * 0.62f, 0.0002f), dialR * 0.008f, 3);
                    break;
            }

            // Hands at about ten past ten (none on an orbital).
            if (w.Complication != Complication.Orbital)
            {
                var hand = w.Hands == HandStyle.Lantern || w.Hands == HandStyle.Arrow ? lume : mark;
                float hw = w.Hands == HandStyle.Needle ? 0.018f : w.Hands == HandStyle.Leaf ? 0.04f : 0.03f;
                PropKit.Bar(b, m, hand, D(0, 0, 0.0006f), D(-1.05f, dialR * 0.52f, 0.0006f), dialR * hw, 4);
                PropKit.Bar(b, m, hand, D(0, 0, 0.0009f), D(0.38f, dialR * 0.76f, 0.0009f), dialR * hw * 0.8f, 4);
                var secs = w.Maker == WatchMaker.Kairovant ? Flat("secs.k", new Color(0.95f, 0.2f, 0.45f)) : Flat("secs.a", new Color(0.95f, 0.45f, 0.1f));
                if (w.Maker == WatchMaker.Kairovant)
                {
                    // The split, lightning-cut seconds hand.
                    var s0 = D(2.3f, dialR * 0.15f, 0.0012f); var s1 = D(2.45f, dialR * 0.45f, 0.0012f); var s2 = D(2.3f, dialR * 0.55f, 0.0012f); var s3 = D(2.42f, dialR * 0.85f, 0.0012f);
                    PropKit.Bar(b, m, secs, s0, s1, dialR * 0.01f, 3); PropKit.Bar(b, m, secs, s1, s2, dialR * 0.01f, 3); PropKit.Bar(b, m, secs, s2, s3, dialR * 0.01f, 3);
                }
                else PropKit.Bar(b, m, secs, D(2.4f + Mathf.PI, dialR * 0.15f, 0.0012f), D(2.4f, dialR * 0.85f, 0.0012f), dialR * 0.008f, 3);
                PropKit.Cone(b, m, metal, D(0, 0), dialR * 0.04f, dialR * 0.04f, 0f, 0.0015f, 8);
            }

            // Crown: at three, or at four on a Kairovant (with its guard).
            float ca = w.Maker == WatchMaker.Kairovant ? Mathf.PI * 2f / 3f : Mathf.PI / 2f;
            var cdir = new Vector3(Mathf.Sin(ca), 0, Mathf.Cos(ca));
            var cbase = cdir * R * Outline(w.Case, ca).magnitude + Vector3.up * h * 0.5f;
            PropKit.Bar(b, m, metal, cbase, cbase + cdir * R * 0.18f, R * 0.09f, 10, null, true);

            // Lugs and strap (12 o'clock up = +z).
            var strapMat = w.Strap == StrapStyle.Link || w.Strap == StrapStyle.Mesh ? metal : Mats.Lit("w.strap." + w.Id, ToColor(w.StrapColour), w.Strap == StrapStyle.Rubber ? 0.3f : 0.25f);
            float sw = R * 1.05f;
            for (int side = -1; side <= 1; side += 2)
            {
                float z0 = side * R * 0.85f;
                for (int k = 0; k < 6; k++)
                {
                    float z = z0 + side * k * R * 0.42f;
                    float drop = -k * k * R * 0.02f;
                    var a = new Vector3(-sw * 0.5f, h * 0.35f + drop, z);
                    var c2 = new Vector3(sw * 0.5f, h * 0.35f + drop - (2 * k + 1) * R * 0.02f, z + side * R * 0.42f);
                    PropKit.Box(b, m, strapMat, a, c2 + Vector3.up * R * 0.12f);
                    if (w.Strap == StrapStyle.Link && k % 1 == 0) PropKit.Box(b, m, metal, new Vector3(-sw * 0.18f, a.y + R * 0.12f, z), new Vector3(sw * 0.18f, a.y + R * 0.13f, z + side * R * 0.42f));
                }
            }
            b.MergePlain(Mats.PlainCity());
            var go = b.Bake("Watch " + w.Id, parent, shadows, true);
            return go;
        }
    }
}
