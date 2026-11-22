using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Small white icons drawn at runtime from simple shapes (supersampled), tinted by the Image colour. They replace
    /// symbol characters (♪ ▲ ≡ ★ ☆ ♦ ● ‹ ›) that the built-in UI font can't be relied on to contain on every device.
    /// </summary>
    public static class Icons
    {
        public enum Kind { Map, Jobs, Garage, Business, Radio, Settings, Dealer, Homes, Mechanic, Trophies, Gallery, Star, StarOutline, Diamond, Dot, Player, House, Back, Photo, Pad, Taxi, Compass,
            // Round 6: map places and the new phone apps.
            Shop, Food, Gym, Court, Fish, CarMeet, Paint, Messages, Help, Replay,
            // Round 8: the notification centre's bell.
            Bell }

        static readonly Dictionary<Kind, Sprite> cache = new Dictionary<Kind, Sprite>();

        public static Sprite Get(Kind k)
        {
            if (cache.TryGetValue(k, out var s)) return s;
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "icon." + k, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color32[N * N];
            var shape = Shape(k);
            const int SS = 3;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < SS; sy++)
                        for (int sx = 0; sx < SS; sx++)
                        {
                            float u = ((x + (sx + 0.5f) / SS) / N) * 2 - 1, v = ((y + (sy + 0.5f) / SS) / N) * 2 - 1;
                            if (shape(u, v)) hits++;
                        }
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(hits * 255 / (SS * SS)));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            s = Sprite.Create(t, new UnityEngine.Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100);
            cache[k] = s;
            return s;
        }

        // MARK: Shape tests in -1...1 (y up)

        static bool Circle(float x, float y, float cx, float cy, float r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;
        static bool Ring(float x, float y, float cx, float cy, float r, float w)
        {
            float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            return d <= r && d >= r - w;
        }
        static bool Box(float x, float y, float cx, float cy, float hw, float hh) => Mathf.Abs(x - cx) <= hw && Mathf.Abs(y - cy) <= hh;
        static bool RBox(float x, float y, float cx, float cy, float hw, float hh, float r)
        {
            float dx = Mathf.Max(Mathf.Abs(x - cx) - (hw - r), 0), dy = Mathf.Max(Mathf.Abs(y - cy) - (hh - r), 0);
            return dx * dx + dy * dy <= r * r;
        }
        static bool Rotated(float x, float y, float cx, float cy, float hw, float hh, float deg)
        {
            float a = -deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            float dx = x - cx, dy = y - cy;
            return Box(c * dx - s * dy, s * dx + c * dy, 0, 0, hw, hh);
        }
        static bool Poly(float x, float y, Vector2[] p)
        {
            bool inside = false;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                if ((p[i].y > y) != (p[j].y > y) && x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
            return inside;
        }

        static Vector2[] StarPoints(float outer, float inner)
        {
            var p = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI / 2 + i * Mathf.PI / 5;
                float r = i % 2 == 0 ? outer : inner;
                p[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r - 0.05f);
            }
            return p;
        }

        static readonly Vector2[] BigStar = StarPoints(0.95f, 0.4f), SmallStar = StarPoints(0.62f, 0.24f);
        static readonly Vector2[] Roof = { new Vector2(-0.9f, 0.05f), new Vector2(0f, 0.85f), new Vector2(0.9f, 0.05f) };
        static readonly Vector2[] Flag = { new Vector2(0.02f, 0.75f), new Vector2(0.5f, 0.45f), new Vector2(0.5f, 0.2f), new Vector2(0.02f, 0.5f) };
        static readonly Vector2[] Arrow = { new Vector2(0f, 0.9f), new Vector2(0.62f, -0.75f), new Vector2(0f, -0.4f), new Vector2(-0.62f, -0.75f) };
        static readonly Vector2[] Chevron = { new Vector2(0.45f, 0.8f), new Vector2(-0.4f, 0f), new Vector2(0.45f, -0.8f), new Vector2(0.45f, -0.4f), new Vector2(0.02f, 0f), new Vector2(0.45f, 0.4f) };
        static readonly Vector2[] Rhombus = { new Vector2(0, 0.9f), new Vector2(0.62f, 0), new Vector2(0, -0.9f), new Vector2(-0.62f, 0) };
        static readonly Vector2[] FishTail = { new Vector2(0.42f, 0f), new Vector2(0.9f, 0.4f), new Vector2(0.9f, -0.4f) };
        static readonly Vector2[] Bubble = { new Vector2(-0.5f, -0.4f), new Vector2(-0.15f, -0.4f), new Vector2(-0.6f, -0.85f) };
        static readonly Vector2[] ReplayHead = { new Vector2(-0.75f, 0.55f), new Vector2(-0.2f, 0.55f), new Vector2(-0.48f, 0.05f) };
        static readonly Vector2[] PlayTri = { new Vector2(-0.22f, 0.35f), new Vector2(0.35f, 0f), new Vector2(-0.22f, -0.35f) };

        static Func<float, float, bool> Shape(Kind k)
        {
            switch (k)
            {
                case Kind.Map: return (x, y) => Ring(x, y, 0, 0, 0.85f, 0.16f) || Circle(x, y, 0, 0, 0.22f) || Box(x, y, 0, 0.62f, 0.07f, 0.3f);
                case Kind.Jobs: return (x, y) => RBox(x, y, 0, -0.15f, 0.85f, 0.55f, 0.15f) && !Box(x, y, 0, 0.12f, 0.9f, 0.05f) || (Ring(x, y, 0, 0.45f, 0.38f, 0.13f) && y > 0.45f);
                case Kind.Garage:
                case Kind.Dealer:
                    return (x, y) =>
                    {
                        bool car = RBox(x, y, 0, -0.1f, 0.9f, 0.27f, 0.12f) || RBox(x, y, -0.05f, 0.25f, 0.5f, 0.22f, 0.12f);
                        bool wheels = Circle(x, y, -0.5f, -0.4f, 0.2f) || Circle(x, y, 0.5f, -0.4f, 0.2f);
                        bool hubs = Circle(x, y, -0.5f, -0.4f, 0.08f) || Circle(x, y, 0.5f, -0.4f, 0.08f);
                        bool tag = k == Kind.Dealer && (Ring(x, y, 0.62f, 0.62f, 0.3f, 0.1f));
                        return (car && !Circle(x, y, -0.5f, -0.4f, 0.27f) && !Circle(x, y, 0.5f, -0.4f, 0.27f)) || (wheels && !hubs) || tag;
                    };
                case Kind.Business: return (x, y) => Box(x, y, -0.6f, -0.55f, 0.16f, 0.3f) || Box(x, y, -0.1f, -0.35f, 0.16f, 0.5f) || Box(x, y, 0.4f, -0.1f, 0.16f, 0.75f) || Box(x, y, 0, -0.9f, 0.9f, 0.05f);
                case Kind.Radio: return (x, y) => Circle(x, y, -0.25f, -0.5f, 0.3f) || Box(x, y, 0.02f, 0.1f, 0.07f, 0.65f) || Poly(x, y, Flag);
                case Kind.Settings: return (x, y) => RBox(x, y, 0, 0.55f, 0.8f, 0.1f, 0.08f) || RBox(x, y, 0, 0, 0.8f, 0.1f, 0.08f) || RBox(x, y, 0, -0.55f, 0.8f, 0.1f, 0.08f);
                case Kind.Homes:
                case Kind.House: return (x, y) => (Poly(x, y, Roof) || Box(x, y, 0, -0.38f, 0.62f, 0.45f)) && !Box(x, y, 0, -0.55f, 0.16f, 0.3f);
                case Kind.Mechanic:
                    return (x, y) =>
                    {
                        bool teeth = false;
                        for (int i = 0; i < 8; i++) teeth |= Rotated(x, y, Mathf.Cos(i * Mathf.PI / 4) * 0.7f, Mathf.Sin(i * Mathf.PI / 4) * 0.7f, 0.14f, 0.12f, i * 45f);
                        return (Circle(x, y, 0, 0, 0.62f) || teeth) && !Circle(x, y, 0, 0, 0.26f);
                    };
                case Kind.Trophies: return (x, y) => (Ring(x, y, 0, 0.35f, 0.62f, 0.62f) && y > 0.05f && y < 0.85f) || Box(x, y, 0, -0.35f, 0.08f, 0.35f) || RBox(x, y, 0, -0.78f, 0.45f, 0.12f, 0.05f) || (Ring(x, y, -0.6f, 0.45f, 0.25f, 0.08f) && x < -0.6f) || (Ring(x, y, 0.6f, 0.45f, 0.25f, 0.08f) && x > 0.6f);
                case Kind.Gallery:
                case Kind.Photo: return (x, y) => (RBox(x, y, 0, -0.1f, 0.9f, 0.6f, 0.15f) && !Ring(x, y, 0, -0.1f, 0.48f, 0.12f) || Circle(x, y, 0, -0.1f, 0.24f)) || RBox(x, y, -0.35f, 0.58f, 0.25f, 0.12f, 0.05f);
                case Kind.Star: return (x, y) => Poly(x, y, BigStar);
                case Kind.StarOutline: return (x, y) => Poly(x, y, BigStar) && !Poly(x, y, SmallStar);
                case Kind.Diamond: return (x, y) => Poly(x, y, Rhombus);
                case Kind.Dot: return (x, y) => Circle(x, y, 0, 0, 0.8f);
                case Kind.Player: return (x, y) => Poly(x, y, Arrow);
                case Kind.Back: return (x, y) => Poly(x, y, Chevron);
                case Kind.Taxi:
                    return (x, y) =>
                    {
                        // A cab from the side, with the roof sign.
                        bool body = RBox(x, y, 0, -0.15f, 0.9f, 0.25f, 0.1f) || RBox(x, y, 0, 0.2f, 0.55f, 0.2f, 0.12f);
                        bool sign = Box(x, y, 0, 0.52f, 0.2f, 0.09f);
                        bool wheels = Circle(x, y, -0.5f, -0.45f, 0.19f) || Circle(x, y, 0.5f, -0.45f, 0.19f);
                        bool window = Box(x, y, -0.2f, 0.22f, 0.14f, 0.1f) || Box(x, y, 0.2f, 0.22f, 0.14f, 0.1f);
                        return ((body && !window) || sign || wheels) && !Circle(x, y, -0.5f, -0.45f, 0.07f) && !Circle(x, y, 0.5f, -0.45f, 0.07f);
                    };
                case Kind.Compass:
                    return (x, y) => Ring(x, y, 0, 0, 0.85f, 0.12f)
                                     || (Mathf.Abs(x) * 3.2f + Mathf.Abs(y) * 0.9f < 0.62f)
                                     || (Mathf.Abs(y) * 3.2f + Mathf.Abs(x) * 0.9f < 0.42f);
                // Round 6.
                case Kind.Shop: return (x, y) => (RBox(x, y, 0, -0.25f, 0.62f, 0.5f, 0.1f) && !Box(x, y, 0, -0.1f, 0.4f, 0.12f)) || (Ring(x, y, 0, 0.3f, 0.32f, 0.11f) && y > 0.3f);
                case Kind.Food: return (x, y) => Box(x, y, -0.45f, -0.05f, 0.07f, 0.8f) || (Box(x, y, -0.45f, 0.55f, 0.25f, 0.25f) && !Box(x, y, -0.45f, 0.6f, 0.06f, 0.22f)) || (Circle(x, y, 0.4f, 0.4f, 0.26f) || Box(x, y, 0.4f, -0.25f, 0.08f, 0.55f));
                case Kind.Gym: return (x, y) => Box(x, y, 0, 0, 0.55f, 0.07f) || RBox(x, y, -0.6f, 0, 0.1f, 0.42f, 0.05f) || RBox(x, y, 0.6f, 0, 0.1f, 0.42f, 0.05f) || RBox(x, y, -0.8f, 0, 0.07f, 0.26f, 0.03f) || RBox(x, y, 0.8f, 0, 0.07f, 0.26f, 0.03f);
                case Kind.Court: return (x, y) => Ring(x, y, 0, 0, 0.82f, 0.13f) || Box(x, y, 0, 0, 0.82f, 0.06f) || Box(x, y, 0, 0, 0.06f, 0.82f) || (Ring(x, y, -0.95f, 0, 0.7f, 0.1f) && x > -0.6f && Mathf.Abs(y) < 0.7f) || (Ring(x, y, 0.95f, 0, 0.7f, 0.1f) && x < 0.6f && Mathf.Abs(y) < 0.7f);
                case Kind.Fish: return (x, y) => ((x + 0.15f) * (x + 0.15f) / 0.36f + y * y / 0.13f <= 1f && !Circle(x, y, -0.4f, 0.08f, 0.07f)) || Poly(x, y, FishTail);
                case Kind.CarMeet: return (x, y) => ((RBox(x, y, -0.3f, -0.35f, 0.55f, 0.17f, 0.08f) || RBox(x, y, 0.3f, 0.3f, 0.55f, 0.17f, 0.08f)) && !Circle(x, y, -0.6f, -0.52f, 0.11f) && !Circle(x, y, 0.6f, 0.13f, 0.11f)) || Poly(x, y, SmallStar) && y > 0.55f;
                case Kind.Paint: return (x, y) => RBox(x, y, -0.1f, 0.5f, 0.75f, 0.25f, 0.08f) || Box(x, y, 0.6f, 0.05f, 0.07f, 0.25f) || Box(x, y, 0.2f, -0.2f, 0.45f, 0.06f) || RBox(x, y, 0.2f, -0.6f, 0.1f, 0.3f, 0.05f);
                case Kind.Messages: return (x, y) => (RBox(x, y, 0, 0.12f, 0.88f, 0.6f, 0.25f) && !(Circle(x, y, -0.4f, 0.12f, 0.1f) || Circle(x, y, 0, 0.12f, 0.1f) || Circle(x, y, 0.4f, 0.12f, 0.1f))) || Poly(x, y, Bubble);
                case Kind.Help: return (x, y) => Ring(x, y, 0, 0, 0.88f, 0.14f) || (Ring(x, y, 0, 0.22f, 0.32f, 0.13f) && (y > 0.22f || x > 0)) || Box(x, y, 0.02f, -0.18f, 0.07f, 0.12f) || Circle(x, y, 0.02f, -0.52f, 0.1f);
                case Kind.Bell: return (x, y) => (Circle(x, y, 0, 0.18f, 0.55f) && y > 0.05f) || Box(x, y, 0, -0.18f, 0.55f, 0.24f) || Box(x, y, 0, -0.48f, 0.8f, 0.08f) || Circle(x, y, 0, -0.68f, 0.17f) || Circle(x, y, 0, 0.8f, 0.11f);
                case Kind.Replay: return (x, y) => (Ring(x, y, 0, 0, 0.8f, 0.15f) && !(x < 0 && y > 0 && x > -0.5f)) || Poly(x, y, ReplayHead) || Poly(x, y, PlayTri);
                default: return (x, y) => RBox(x, y, 0, 0, 0.9f, 0.55f, 0.4f) && !Circle(x, y, 0.45f, 0.05f, 0.15f) && !Box(x, y, -0.45f, 0.05f, 0.2f, 0.06f) && !Box(x, y, -0.45f, 0.05f, 0.06f, 0.2f);
            }
        }

        /// <summary>An Image showing an icon, sized and tinted.</summary>
        public static UnityEngine.UI.Image Add(Transform parent, Kind k, Color colour, float size)
        {
            var rt = Ui.Rect("Icon " + k, parent);
            rt.sizeDelta = new Vector2(size, size);
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = Get(k);
            img.color = colour;
            img.raycastTarget = false;
            img.preserveAspect = true;
            return img;
        }
    }
}
