using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 7: draws Neon Lane Dash (NeonCore.LaneDash) into a small pixel texture - a three-lane neon road scrolling
    /// down, blocks and coins, the little car, the score and the best - shown on the arcade cabinet's screen (emissive,
    /// so it glows in the dark room) and full screen when the player plays (WaterFeatures' cabinet overlay). Pixels are
    /// written into one fixed array (no allocation per frame). The cabinet runs attract mode when nobody is playing.
    /// </summary>
    public sealed class ArcadeScreen
    {
        public const int W = 96, H = 128;
        public readonly Texture2D Texture;
        public readonly Material Material;
        readonly Color32[] px = new Color32[W * H];
        float scroll;

        /// <summary>The cabinet in Pixel Pier Arcade (attract mode until someone plays).</summary>
        public static ArcadeScreen Shared => shared ??= new ArcadeScreen();
        static ArcadeScreen shared;

        /// <summary>The attract-mode game the cabinet shows when nobody is playing.</summary>
        public readonly LaneDash Attract = new LaneDash(77);
        public int Frames { get; private set; }

        public ArcadeScreen()
        {
            Texture = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "arcade.screen", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Material = new Material(Mats.Mapped("i.arcade.screen.base", Texture, Texture, Color.white * 1.6f, 0.9f)) { name = "i.arcade.screen" };
            Material.SetTexture("_BaseMap", Texture);
            Material.SetTexture("_EmissionMap", Texture);
            Material.SetColor("_EmissionColor", Color.white * 2.4f);
            Draw(Attract, 0, true);
        }

        /// <summary>Advances the attract game (when nobody plays) and redraws.</summary>
        public void TickAttract(float dt, int best)
        {
            if (!Attract.Alive) Attract.Reset((ulong)(Frames * 31 + 7));
            Attract.Step(dt, Attract.SuggestMove());
            Draw(Attract, best, true, dt);
        }

        static readonly Color32 Night = new Color32(6, 4, 18, 255), Road = new Color32(34, 26, 80, 255), Edge = new Color32(255, 60, 200, 255),
            Dash = new Color32(80, 230, 255, 255), Block = new Color32(255, 90, 60, 255), BlockHi = new Color32(255, 200, 80, 255),
            Coin = new Color32(255, 220, 40, 255), Car = new Color32(90, 255, 170, 255), CarHi = new Color32(230, 255, 240, 255), Text = new Color32(245, 245, 255, 255);

        void Fill(int x0, int y0, int x1, int y1, Color32 c)
        {
            x0 = Mathf.Clamp(x0, 0, W); x1 = Mathf.Clamp(x1, 0, W); y0 = Mathf.Clamp(y0, 0, H); y1 = Mathf.Clamp(y1, 0, H);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) px[y * W + x] = c;
        }

        /// <summary>Field y (0 top .. 1 bottom) to a texture row (texture y grows upward).</summary>
        static int Row(double fieldY) => H - 1 - (int)(fieldY * (H - 16)) - 14;

        static int LaneX(double lane) => 18 + (int)(lane * 30);

        public void Draw(LaneDash g, int best, bool attract, float dt = 0f)
        {
            Frames++;
            scroll = (scroll + (float)g.Speed * dt * (H - 16)) % 12f;
            Fill(0, 0, W, H, Night);
            Fill(6, 0, W - 6, H - 14, Road);
            Fill(4, 0, 6, H - 14, Edge);
            Fill(W - 6, 0, W - 4, H - 14, Edge);
            for (int lane = 1; lane < LaneDash.Lanes; lane++)
            {
                int x = LaneX(lane - 0.5);
                for (int y = -12 + (int)scroll; y < H - 14; y += 12) Fill(x - 1, y, x + 1, y + 6, Dash);
            }
            foreach (var it in g.Items)
            {
                if (it.Taken) continue;
                int cx = LaneX(it.Lane), cy = Row(it.Y);
                if (it.Kind == LaneDash.ItemKind.Block) { Fill(cx - 10, cy - 5, cx + 10, cy + 5, Block); Fill(cx - 10, cy + 3, cx + 10, cy + 5, BlockHi); }
                else { Fill(cx - 3, cy - 3, cx + 3, cy + 3, Coin); Fill(cx - 1, cy - 4, cx + 1, cy + 4, Coin); }
            }
            int carX = LaneX(g.CarX), carY = Row(LaneDash.CarY);
            Fill(carX - 6, carY - 7, carX + 6, carY + 7, g.Alive ? Car : Block);
            Fill(carX - 4, carY + 2, carX + 4, carY + 5, CarHi);
            Fill(carX - 7, carY - 6, carX - 5, carY - 2, Text); Fill(carX + 5, carY - 6, carX + 7, carY - 2, Text);
            Fill(carX - 7, carY + 2, carX - 5, carY + 6, Text); Fill(carX + 5, carY + 2, carX + 7, carY + 6, Text);
            // The band at the top: score on the left, best on the right; a prompt in attract mode or after a crash.
            Fill(0, H - 14, W, H, Night);
            Print(g.Score.ToString(), 2, H - 11, Text);
            string b = "HI " + Mathf.Max(best, g.Score);
            Print(b, W - 2 - TextWidth(b), H - 11, Coin);
            if (attract && (Frames / 30) % 2 == 0) Print("PRESS PLAY", (W - TextWidth("PRESS PLAY")) / 2, H / 2, Text);
            if (!g.Alive && !attract) Print("GAME OVER", (W - TextWidth("GAME OVER")) / 2, H / 2 + 6, Text);
            Texture.SetPixels32(px);
            Texture.Apply(false, false);
        }

        static int TextWidth(string s) => s.Length * 6 - 1;

        void Print(string s, int x, int y, Color32 c)
        {
            foreach (var ch in s)
            {
                var g = SignAtlas.Glyph(char.ToUpperInvariant(ch));
                if (g != null)
                    for (int gy = 0; gy < 7; gy++)
                        for (int gx = 0; gx < 5; gx++)
                        {
                            if (g[gy][gx] != '#') continue;
                            int X = x + gx, Y = y + (6 - gy);
                            if (X >= 0 && X < W && Y >= 0 && Y < H) px[Y * W + X] = c;
                        }
                x += 6;
            }
        }
    }
}
