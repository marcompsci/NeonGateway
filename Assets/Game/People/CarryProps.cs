using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonGateway
{
    /// <summary>
    /// Small things people carry (round 4): a takeaway cup with a lid and sleeve, a paper shopping
    /// bag with handles, a phone. Meshes are built once in code and shared; materials are the
    /// shared keyed ones (Mats), a few colours by persona.
    /// </summary>
    public static class CarryProps
    {
        static Mesh cup, bag;

        public static GameObject Make(string name, Transform parent, Mesh mesh, Material[] mats, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            return go;
        }

        public static GameObject Make(string name, Transform parent, Mesh mesh, Material mat, bool shadows) =>
            Make(name, parent, mesh, new[] { mat }, shadows);

        static readonly Color[] Sleeves =
        {
            new Color(0.55f, 0.36f, 0.2f), new Color(0.12f, 0.32f, 0.24f), new Color(0.6f, 0.12f, 0.1f), new Color(0.85f, 0.83f, 0.78f),
        };

        static readonly Color[] Bags =
        {
            new Color(0.72f, 0.56f, 0.38f), new Color(0.9f, 0.88f, 0.84f), new Color(0.08f, 0.08f, 0.09f), new Color(0.55f, 0.1f, 0.18f), new Color(0.2f, 0.35f, 0.55f),
        };

        public static Material[] CupMaterial(int persona)
        {
            int i = ((persona % Sleeves.Length) + Sleeves.Length) % Sleeves.Length;
            var c = Sleeves[i];
            return new[]
            {
                Mats.Lit("p.cup.paper", new Color(0.93f, 0.92f, 0.89f), 0.25f),
                Mats.Lit($"p.cup.sleeve{i}", c, 0.2f),
                Mats.Lit("p.cup.lid", new Color(0.08f, 0.08f, 0.085f), 0.55f),
            };
        }

        public static Material[] BagMaterial(int persona)
        {
            int i = ((persona % Bags.Length) + Bags.Length) % Bags.Length;
            return new[]
            {
                Mats.Lit($"p.bag{i}", Bags[i], 0.18f),
                Mats.Lit("p.bag.handle", Bags[i] * 0.6f, 0.2f),
            };
        }

        public static Material PhoneMaterial() => Mats.Lit("p.phone", new Color(0.03f, 0.03f, 0.035f), 0.9f);

        /// <summary>A 9 cm takeaway cup (origin where the fingers hold it): paper, a sleeve, a lid.</summary>
        public static Mesh Cup()
        {
            if (cup != null) return cup;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t0 = new List<int>(); var t1 = new List<int>(); var t2 = new List<int>();
            const int seg = 14;
            float y0 = -0.045f, y1 = 0.045f;
            // Rings: bottom, sleeve start, sleeve end, top; tapered.
            float[] ys = { y0, -0.02f, 0.02f, y1, y1 + 0.004f, y1 + 0.012f };
            float[] rs = { 0.029f, 0.032f, 0.036f, 0.039f, 0.041f, 0.036f };
            int ring = seg + 1;
            for (int r = 0; r < ys.Length; r++)
                for (int i = 0; i <= seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    v.Add(dir * rs[r] + Vector3.up * ys[r]);
                    n.Add((dir + Vector3.up * (r >= 4 ? 0.8f : 0.08f)).normalized);
                }
            for (int r = 0; r < ys.Length - 1; r++)
            {
                var list = r == 1 ? t1 : r >= 3 ? t2 : t0;
                for (int i = 0; i < seg; i++)
                {
                    int a = r * ring + i, b = a + 1, c = a + ring, d = c + 1;
                    list.Add(a); list.Add(c); list.Add(b);
                    list.Add(b); list.Add(c); list.Add(d);
                }
            }
            // Lid top and base caps.
            int top = v.Count; v.Add(Vector3.up * (y1 + 0.014f)); n.Add(Vector3.up);
            int bot = v.Count; v.Add(Vector3.up * y0); n.Add(Vector3.down);
            for (int i = 0; i < seg; i++)
            {
                int a = 5 * ring + i;
                t2.Add(top); t2.Add(a + 1); t2.Add(a);
                t0.Add(bot); t0.Add(i); t0.Add(i + 1);
            }
            cup = new Mesh { name = "people/cup" };
            cup.SetVertices(v); cup.SetNormals(n);
            cup.subMeshCount = 3;
            cup.SetTriangles(t0, 0); cup.SetTriangles(t1, 1); cup.SetTriangles(t2, 2);
            cup.RecalculateBounds();
            return cup;
        }

        /// <summary>A paper shopping bag hanging from its handles (origin at the grip).</summary>
        public static Mesh ShoppingBag()
        {
            if (bag != null) return bag;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t0 = new List<int>(); var t1 = new List<int>();
            void Box(Vector3 c, Vector3 h, List<int> tris)
            {
                for (int f = 0; f < 6; f++)
                {
                    var nn = f == 0 ? Vector3.right : f == 1 ? Vector3.left : f == 2 ? Vector3.up : f == 3 ? Vector3.down : f == 4 ? Vector3.forward : Vector3.back;
                    var u = Mathf.Abs(nn.y) > 0.5f ? Vector3.right : Vector3.up;
                    var w = Vector3.Cross(nn, u);
                    int b = v.Count;
                    var fc = c + Vector3.Scale(nn, h);
                    var hu = Vector3.Scale(u, h); var hw = Vector3.Scale(w, h);
                    v.Add(fc - hu - hw); v.Add(fc + hu - hw); v.Add(fc + hu + hw); v.Add(fc - hu + hw);
                    for (int k = 0; k < 4; k++) n.Add(nn);
                    tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
                }
            }
            // Body: 26 x 30 x 11 cm, hanging 6 cm under the hand.
            Box(new Vector3(0f, -0.21f, 0f), new Vector3(0.055f, 0.15f, 0.13f), t0);
            // Two rope handles up to the grip.
            for (int s = -1; s <= 1; s += 2)
            {
                Box(new Vector3(0f, -0.035f, s * 0.035f), new Vector3(0.004f, 0.03f, 0.004f), t1);
                Box(new Vector3(0f, 0f, 0f), new Vector3(0.006f, 0.006f, 0.04f), t1);
            }
            bag = new Mesh { name = "people/shopping_bag" };
            bag.SetVertices(v); bag.SetNormals(n);
            bag.subMeshCount = 2;
            bag.SetTriangles(t0, 0); bag.SetTriangles(t1, 1);
            bag.RecalculateBounds();
            return bag;
        }
    }
}
