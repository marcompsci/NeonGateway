using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>Round 9: Solara State's landmarks, all original designs, built into the chunk under their centre.</summary>
    public sealed partial class StateChunkBuilder
    {
        // A 5 × 7 block font for the hillside sign (rows top to bottom, '#' = a panel).
        static readonly string[] Glyphs =
        {
            "S", " ####,#    ,#    , ### ,    #,    #,#### ",
            "T", "#####,  #  ,  #  ,  #  ,  #  ,  #  ,  #  ",
            "A", " ### ,#   #,#   #,#####,#   #,#   #,#   #",
            "R", "#### ,#   #,#   #,#### ,# #  ,#  # ,#   #",
            "L", "#    ,#    ,#    ,#    ,#    ,#    ,#####",
            "I", "#####,  #  ,  #  ,  #  ,  #  ,  #  ,#####",
            "N", "#   #,##  #,# # #,#  ##,#   #,#   #,#   #",
            "E", "#####,#    ,#    ,#### ,#    ,#    ,#####",
        };

        static string[] Glyph(char ch)
        {
            for (int i = 0; i < Glyphs.Length; i += 2) if (Glyphs[i][0] == ch) return Glyphs[i + 1].Split(',');
            return null;
        }

        void Landmarks()
        {
            foreach (int li in ch.Landmarks)
            {
                var l = SolaraLandmarks.All[li];
                int gc = SolaraFrame.GeoCol(l.X), gr = SolaraFrame.GeoRow(l.Y);
                if (gc < ch.Col0 || gc >= ch.Col0 + StateChunk.N || gr < ch.Row0 || gr >= ch.Row0 + StateChunk.N) continue;
                var at = P(l.X, l.Y);
                switch (l.Kind)
                {
                    case StateLandmarkKind.HillSign: HillSign(l, "STARLINE"); break;
                    case StateLandmarkKind.Observatory: Observatory(at); break;
                    case StateLandmarkKind.PierWheel: PierWheel(l); break;
                    case StateLandmarkKind.GlowTower: GlowTower(at); break;
                    case StateLandmarkKind.Arches: Arches(at); break;
                    case StateLandmarkKind.Geyser: m.Cone(StateMeshData.Plain, at - new Vector3(0, 0.5f, 0), 9f, 1.5f, 3f, 8, C(0.85f, 0.8f, 0.7f), C(0.85f, 0.8f, 0.7f)); break;
                    case StateLandmarkKind.GiantTrees: Giants(l); break;
                    case StateLandmarkKind.Capitol: Capitol(at); break;
                    case StateLandmarkKind.WaterTower: WaterTower(at); break;
                    case StateLandmarkKind.MarqueeTheatre: Marquee(at); break;
                    case StateLandmarkKind.Stadium: Stadium(at); break;
                    case StateLandmarkKind.Derricks: Field(l, 14, Derrick); break;
                    case StateLandmarkKind.WindFarm: Field(l, 18, Turbine); break;
                    case StateLandmarkKind.Lighthouse: Lighthouse(at); break;
                    case StateLandmarkKind.CliffCastle: Castle(at); break;
                    case StateLandmarkKind.Mission: MissionChurch(at); break;
                    case StateLandmarkKind.SkyTower: SkyTower(at, l.Name.Contains("Crown") ? 250f : 205f); break;
                    case StateLandmarkKind.SunkenGardens: m.Block(at + new Vector3(-12, -0.2f, -9), at + new Vector3(12, 0.6f, 9), C(0.7f, 0.62f, 0.5f)); break;
                }
            }
        }

        /// <summary>Nine-metre letters of white panels on posts, stepping along the hillside (geo east), facing the basin.</summary>
        void HillSign(StateLandmark l, string text)
        {
            var white = C(0.97f, 0.97f, 0.95f); var post = C(0.4f, 0.4f, 0.42f);
            const float cell = 1.9f, gap = 3.4f;
            float letterW = cell * 5 + gap;
            for (int i = 0; i < text.Length; i++)
            {
                var g = Glyph(text[i]);
                if (g == null) continue;
                double lx = l.X + (i - text.Length * 0.5) * letterW / 1000.0;
                double ly = l.Y;
                float baseH = (float)H(lx, ly) + 0.4f;
                for (int row = 0; row < 7; row++)
                    for (int col = 0; col < 5; col++)
                    {
                        if (g[row][col] != '#') continue;
                        // Unity: geo east is -x; the sign faces geo south (Unity +z).
                        float x = (float)(-lx * 1000.0) - col * cell;
                        float y = baseH + (6 - row) * cell;
                        float z = (float)(-ly * 1000.0);
                        m.Block(new Vector3(x - cell, y, z - 0.3f), new Vector3(x, y + cell, z + 0.15f), white);
                    }
                m.Beam(StateMeshData.Plain, new Vector3((float)(-lx * 1000.0) - cell * 2.5f, baseH - 2, (float)(-ly * 1000.0) - 1.5f),
                       new Vector3((float)(-lx * 1000.0) - cell * 2.5f, baseH + cell * 6, (float)(-ly * 1000.0) - 0.4f), 0.3f, post);
            }
        }

        void Observatory(Vector3 at)
        {
            var wall = C(0.96f, 0.93f, 0.86f, 0.3f); var copper = C(0.36f, 0.6f, 0.52f);
            m.Box(StateMeshData.Facade, Deco.i, Deco.w, Deco.h, wall, at + new Vector3(-30, -1, -9), at + new Vector3(30, 10, 9), StateMeshData.Ground, RoofMembrane, 6, C(0.8f, 0.8f, 0.8f));
            m.Blob(StateMeshData.Plain, at + new Vector3(0, 14, 0), new Vector3(9, 8, 9), copper, C(0.5f, 0.75f, 0.66f));
            m.Cone(StateMeshData.Plain, at + new Vector3(0, 9.9f, 0), 9f, 9f, 4f, 10, wall, wall);
            foreach (float x in new[] { -24f, 24f })
                m.Blob(StateMeshData.Plain, at + new Vector3(x, 12.5f, 0), new Vector3(5, 4, 5), copper, C(0.5f, 0.75f, 0.66f));
        }

        void PierWheel(StateLandmark l)
        {
            var planks = C(0.6f, 0.48f, 0.36f); var steel = C(0.9f, 0.9f, 0.92f); var red = C(0.9f, 0.2f, 0.25f);
            // The pier runs out to sea (geo south) from the beach.
            var a = P(l.X, l.Y + 0.05, 0); a.y = 4f;
            var b = a + new Vector3(0, 0, 320f);
            m.Block(new Vector3(a.x - 9, 3.4f, a.z), new Vector3(a.x + 9, 4.2f, b.z), planks);
            for (float z = a.z; z < b.z; z += 18f)
            {
                m.Block(new Vector3(a.x - 8, -6, z), new Vector3(a.x - 7, 3.4f, z + 1), planks);
                m.Block(new Vector3(a.x + 7, -6, z), new Vector3(a.x + 8, 3.4f, z + 1), planks);
            }
            var hub = new Vector3(a.x, 4.2f + 30f, a.z + 120f);
            const int spokes = 16;
            for (int i = 0; i < spokes; i++)
            {
                float t0 = i * Mathf.PI * 2 / spokes, t1 = (i + 1) * Mathf.PI * 2 / spokes;
                var p0 = hub + new Vector3(Mathf.Cos(t0) * 27, Mathf.Sin(t0) * 27, 0); var p1 = hub + new Vector3(Mathf.Cos(t1) * 27, Mathf.Sin(t1) * 27, 0);
                m.Beam(StateMeshData.Plain, p0, p1, 0.8f, steel);
                m.Beam(StateMeshData.Plain, hub, p0, 0.3f, steel);
                m.Block(p0 + new Vector3(-1.2f, -2.4f, -1.2f), p0 + new Vector3(1.2f, -0.4f, 1.2f), i % 2 == 0 ? red : C(0.2f, 0.6f, 0.9f));
            }
            m.Beam(StateMeshData.Plain, hub, new Vector3(hub.x - 10, 4.2f, hub.z), 1.2f, steel);
            m.Beam(StateMeshData.Plain, hub, new Vector3(hub.x + 10, 4.2f, hub.z), 1.2f, steel);
        }

        void GlowTower(Vector3 at)
        {
            var body = C(0.2f, 0.2f, 0.25f);
            m.Cone(StateMeshData.Plain, at, 7f, 2.2f, 96f, 8, body, body);
            m.Cone(StateMeshData.Plain, at + new Vector3(0, 96, 0), 2.2f, 0f, 30f, 8, body, body);
            for (int k = 0; k < 7; k++)
            {
                float y = 14 + k * 12, r = 7f - (7f - 2.2f) * (y / 96f) + 0.6f;
                m.Cone(StateMeshData.Glow, at + new Vector3(0, y, 0), r, r, 1.4f, 10, C(1, 0.3f, 0.8f), C(1, 0.3f, 0.8f));
            }
            m.Blob(StateMeshData.Glow, at + new Vector3(0, 80, 0), new Vector3(8, 4, 8), C(0.3f, 0.9f, 1f), C(0.3f, 0.9f, 1f));
        }

        void Arches(Vector3 at)
        {
            var rock = C(0.82f, 0.42f, 0.28f);
            for (int k = 0; k < 3; k++)
            {
                var c = at + new Vector3(k * 34 - 34, 0, k * 9 - 9);
                float span = 18 + k * 5, rise = 16 + k * 6;
                Vector3 prev = c + new Vector3(-span, 0, 0);
                for (int i = 1; i <= 8; i++)
                {
                    float t = i / 8f;
                    var p = c + new Vector3(-span + 2 * span * t, Mathf.Sin(t * Mathf.PI) * rise, 0);
                    m.Beam(StateMeshData.Plain, prev, p, 4.5f - Mathf.Sin(t * Mathf.PI) * 1.5f, rock);
                    prev = p;
                }
            }
            m.Blob(StateMeshData.Plain, at + new Vector3(50, 4, 20), new Vector3(16, 12, 12), rock, C(0.9f, 0.5f, 0.32f));
        }

        void Giants(StateLandmark l)
        {
            var bark = C(0.5f, 0.24f, 0.14f);
            for (int i = 0; i < 14; i++)
            {
                double dx = (Geo.Hash(i, 1, 41) - 0.5) * 0.14, dy = (Geo.Hash(i, 2, 41) - 0.5) * 0.14;
                var at = P(l.X + dx, l.Y + dy, -0.4);
                float h = 62 + 24 * (float)Geo.Hash(i, 3, 41);
                m.Cone(StateMeshData.Plain, at, 3.4f, 1.6f, h * 0.45f, 8, bark, bark);
                m.Cone(StateMeshData.Plain, at + new Vector3(0, h * 0.4f, 0), 6.5f, 0, h * 0.62f, 8, C(0.12f, 0.27f, 0.13f), C(0.2f, 0.34f, 0.16f));
            }
        }

        void Capitol(Vector3 at)
        {
            var stone = C(0.97f, 0.95f, 0.9f, 0.3f);
            m.Box(StateMeshData.Facade, Arcade.i, Arcade.w, Arcade.h, stone, at + new Vector3(-55, -1, -22), at + new Vector3(55, 18, 22), StateMeshData.Ground, RoofMembrane, 6, C(0.85f, 0.85f, 0.85f));
            m.Cone(StateMeshData.Plain, at + new Vector3(0, 18, 0), 14f, 14f, 12f, 16, stone, stone);
            m.Blob(StateMeshData.Plain, at + new Vector3(0, 33, 0), new Vector3(14, 12, 14), C(0.85f, 0.72f, 0.38f), C(1f, 0.88f, 0.5f));
            m.Cone(StateMeshData.Plain, at + new Vector3(0, 44, 0), 1.6f, 0f, 10f, 8, C(0.85f, 0.72f, 0.38f), C(1f, 0.9f, 0.5f));
            for (int k = -5; k <= 5; k++) m.Cone(StateMeshData.Plain, at + new Vector3(k * 8, 0, 24), 1.1f, 1.1f, 15f, 6, stone, stone);
        }

        void WaterTower(Vector3 at)
        {
            // Ashgrove's old water tower: a tall round brick shaft with a green conical cap and a lantern.
            var brick = C(0.72f, 0.38f, 0.28f); var cap = C(0.25f, 0.42f, 0.32f);
            m.Cone(StateMeshData.Plain, at, 6.5f, 5.5f, 30f, 12, brick, brick);
            m.Cone(StateMeshData.Plain, at + new Vector3(0, 30, 0), 6.6f, 6.6f, 2f, 12, C(0.9f, 0.85f, 0.75f), C(0.9f, 0.85f, 0.75f));
            m.Cone(StateMeshData.Plain, at + new Vector3(0, 32, 0), 7.6f, 0, 9f, 12, cap, cap);
            m.Cone(StateMeshData.Glow, at + new Vector3(0, 40.5f, 0), 1f, 0.8f, 2f, 8, C(1f, 0.85f, 0.5f), C(1f, 0.85f, 0.5f));
        }

        void Marquee(Vector3 at)
        {
            var wall = C(0.95f, 0.88f, 0.72f, 0.4f);
            m.Box(StateMeshData.Facade, Deco.i, Deco.w, Deco.h, wall, at + new Vector3(-14, -1, -18), at + new Vector3(14, 14, 18), StateMeshData.Ground, RoofMembrane, 6, C(0.8f, 0.8f, 0.8f));
            // The spire with its lit fins, and the marquee canopy.
            m.Cone(StateMeshData.Plain, at + new Vector3(0, 14, -12), 2.6f, 1.2f, 24f, 6, wall, wall);
            for (int k = 0; k < 5; k++) m.Cone(StateMeshData.Glow, at + new Vector3(0, 16 + k * 4.5f, -12), 2.9f - k * 0.3f, 2.9f - k * 0.3f, 0.9f, 6, C(1f, 0.4f, 0.65f), C(1f, 0.4f, 0.65f));
            m.Block(at + new Vector3(-9, 4.5f, -21), at + new Vector3(9, 6.2f, -18), C(0.15f, 0.12f, 0.12f));
            m.Block(at + new Vector3(-9, 6.2f, -20.5f), at + new Vector3(9, 6.6f, -18.5f), C(1f, 0.85f, 0.5f));
        }

        void Stadium(Vector3 at)
        {
            var stands = C(0.7f, 0.7f, 0.72f); var field = C(0.32f, 0.55f, 0.22f); var dirt = C(0.72f, 0.48f, 0.32f);
            m.Block(at + new Vector3(-38, -0.4f, -38), at + new Vector3(38, 0.15f, 38), field);
            m.Block(at + new Vector3(-12, 0.15f, -12), at + new Vector3(12, 0.22f, 12), dirt);
            for (int k = 0; k < 20; k++)
            {
                float a = k * Mathf.PI * 2 / 20f;
                if (a > Mathf.PI * 0.25f && a < Mathf.PI * 0.75f) continue;   // the open outfield
                var p = at + new Vector3(Mathf.Cos(a) * 44, 0, Mathf.Sin(a) * 44);
                m.OBox(StateMeshData.Plain, p, new Vector3(15, 9 + (k % 3), 9), -a * Mathf.Rad2Deg + 90, stands);
            }
            foreach (var c in new[] { new Vector3(-40, 0, -40), new Vector3(40, 0, -40), new Vector3(-40, 0, 40), new Vector3(40, 0, 40) })
            {
                m.Beam(StateMeshData.Plain, at + c, at + c + new Vector3(0, 28, 0), 0.6f, stands);
                m.Block(at + c + new Vector3(-2.5f, 28, -0.3f), at + c + new Vector3(2.5f, 31, 0.3f), C(1f, 0.95f, 0.8f));
            }
        }

        void Field(StateLandmark l, int count, Action<Vector3, float> make)
        {
            for (int i = 0; i < count; i++)
            {
                double dx = (Geo.Hash(i, 5, 61) - 0.5) * 0.5, dy = (Geo.Hash(i, 6, 61) - 0.5) * 0.4;
                double x = l.X + dx, y = l.Y + dy;
                var k = SolaraTiles.Instance.GeoTile(SolaraFrame.GeoCol(x), SolaraFrame.GeoRow(y));
                if (k.IsSolid() || k.IsRoad()) continue;
                // Only the part of the field inside this chunk (the field spills over chunk edges).
                double lc = (x - x0Km) * 100.0, lr = (y0Km - y) * 100.0;
                if (lc < 0 || lr < 0 || lc >= StateChunk.N || lr >= StateChunk.N) continue;
                make(P(x, y), (float)Geo.Hash(i, 7, 61));
            }
        }

        void Derrick(Vector3 at, float r)
        {
            var dark = C(0.2f, 0.2f, 0.22f); var head = C(0.8f, 0.6f, 0.15f);
            m.Beam(StateMeshData.Plain, at + new Vector3(-1.5f, 0, 0), at + new Vector3(0, 5, 0), 0.4f, dark);
            m.Beam(StateMeshData.Plain, at + new Vector3(1.5f, 0, 0), at + new Vector3(0, 5, 0), 0.4f, dark);
            m.Beam(StateMeshData.Plain, at + new Vector3(-4, 5.5f + r, 0), at + new Vector3(4, 4.5f - r, 0), 0.6f, dark);
            m.Block(at + new Vector3(3.6f, 3.2f - r, -0.6f), at + new Vector3(5f, 5.2f - r, 0.6f), head);
        }

        void Turbine(Vector3 at, float r)
        {
            var white = C(0.95f, 0.95f, 0.96f);
            var hub = at + new Vector3(0, 60, 0);
            m.Cone(StateMeshData.Plain, at, 1.8f, 1.0f, 60f, 6, white, white);
            m.Block(hub + new Vector3(-1.2f, -1.2f, -4), hub + new Vector3(1.2f, 1.2f, 2), white);
            for (int b = 0; b < 3; b++)
            {
                float a = r * 6f + b * Mathf.PI * 2 / 3;
                m.Beam(StateMeshData.Plain, hub + new Vector3(0, 0, -4.2f), hub + new Vector3(Mathf.Cos(a) * 32, Mathf.Sin(a) * 32, -4.2f), 1.2f, white);
            }
        }

        void Lighthouse(Vector3 at)
        {
            var white = C(0.97f, 0.97f, 0.97f);
            m.Cone(StateMeshData.Plain, at, 3.6f, 2.4f, 20f, 10, white, white);
            m.Cone(StateMeshData.Glow, at + new Vector3(0, 20, 0), 2.2f, 2.2f, 2.6f, 8, C(1f, 0.95f, 0.7f), C(1f, 0.95f, 0.7f));
            m.Cone(StateMeshData.Plain, at + new Vector3(0, 22.6f, 0), 2.8f, 0f, 2.8f, 8, C(0.2f, 0.2f, 0.22f), C(0.2f, 0.2f, 0.22f));
            m.Box(StateMeshData.Facade, Stucco.i, Stucco.w, Stucco.h, C(0.98f, 0.98f, 0.96f, 0.2f), at + new Vector3(4, -1, -5), at + new Vector3(14, 5, 5));
        }

        void Castle(Vector3 at)
        {
            var stone = C(0.97f, 0.92f, 0.82f, 0.4f);
            m.Box(StateMeshData.Facade, StuccoArched.i, StuccoArched.w, StuccoArched.h, stone, at + new Vector3(-22, -1, -14), at + new Vector3(22, 16, 14), StateMeshData.Ground, Clay, 2, C(1, 1, 1));
            foreach (float x in new[] { -16f, 16f })
            {
                m.Cone(StateMeshData.Plain, at + new Vector3(x, 0, -14), 4.5f, 4f, 30f, 8, stone, stone);
                m.Cone(StateMeshData.Plain, at + new Vector3(x, 30, -14), 4.6f, 0, 8f, 8, C(0.75f, 0.38f, 0.28f), C(0.75f, 0.38f, 0.28f));
            }
        }

        void MissionChurch(Vector3 at)
        {
            var adobe = C(0.98f, 0.9f, 0.78f, 0.3f);
            m.Box(StateMeshData.Facade, StuccoPlain.i, StuccoPlain.w, StuccoPlain.h, adobe, at + new Vector3(-8, -1, -20), at + new Vector3(8, 9, 20));
            Roof(new Vector3(-8.5f, at.y + 9, -20.5f) + new Vector3(at.x, 0, at.z), new Vector3(8.5f, at.y + 9, 20.5f) + new Vector3(at.x, 0, at.z), 4f, Clay);
            // The bell wall: a stepped gable with three openings (drawn as dark panels).
            m.Block(at + new Vector3(-10, 0, -21.5f), at + new Vector3(10, 16, -20), adobe);
            m.Block(at + new Vector3(-6, 16, -21.5f), at + new Vector3(6, 21, -20), adobe);
            foreach (float x in new[] { -5f, 0f, 5f }) m.Block(at + new Vector3(x - 1.1f, 12, -21.6f), at + new Vector3(x + 1.1f, 15, -21.4f), C(0.15f, 0.12f, 0.1f));
        }

        void SkyTower(Vector3 at, float height)
        {
            var glass = C(0.5f, 0.72f, 0.82f, 0.6f);
            float w = 22f;
            m.Box(StateMeshData.Facade, Curtain.i, Curtain.w, Curtain.h, glass, at + new Vector3(-w, -1, -w), at + new Vector3(w, height * 0.6f, w), StateMeshData.Ground, RoofMembrane, 6, C(0.8f, 0.8f, 0.8f));
            m.Box(StateMeshData.Facade, Curtain.i, Curtain.w, Curtain.h, glass, at + new Vector3(-w * 0.72f, height * 0.6f, -w * 0.72f), at + new Vector3(w * 0.72f, height * 0.88f, w * 0.72f), StateMeshData.Ground, RoofMembrane, 6, C(0.8f, 0.8f, 0.8f));
            m.Cone(StateMeshData.Plain, at + new Vector3(0, height * 0.88f, 0), w * 0.55f, 0, height * 0.12f, 4, C(0.8f, 0.82f, 0.85f), C(0.9f, 0.92f, 0.95f));
            m.Cone(StateMeshData.Glow, at + new Vector3(0, height, 0), 0.8f, 0.4f, 8f, 6, C(1f, 0.2f, 0.2f), C(1f, 0.2f, 0.2f));
        }
    }
}
