using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum DecorKind { Sticker, Label }

    /// <summary>One sticker or text label on a photo: where (0...1 across and up the frame), how big, how turned.</summary>
    public sealed class DecorItem
    {
        public DecorKind Kind;
        /// <summary>Index into `PhotoDecor.Stickers` or `PhotoDecor.Labels`.</summary>
        public int Index;
        public double X = 0.5, Y = 0.5, Scale = 1, Rotation;
        /// <summary>Index into `PhotoDecor.Colours`.</summary>
        public int Colour;
        public DecorItem Clone() => (DecorItem)MemberwiseClone();
    }

    /// <summary>
    /// Round 7 phase 27: photo-mode decorations. Original stickers (drawn by the game from simple shapes), text labels,
    /// frames and extra filters, placed by drag before CAPTURE; the photo is saved into the in-app gallery as before (no
    /// Photos permission). This is the layout model the view draws from.
    /// </summary>
    public sealed class PhotoLayout
    {
        public const int MaxItems = 12;
        public const double MinScale = 0.5, MaxScale = 2.5, Edge = 0.03, MaxTurn = 45;
        public readonly List<DecorItem> Items = new List<DecorItem>(MaxItems);
        public int Frame, Overlay;

        public bool IsDecorated => Items.Count > 0 || Frame != 0 || Overlay != 0;

        /// <summary>Adds a sticker or label in the middle (staggered so a second one doesn't hide the first). Null when full.</summary>
        public DecorItem Add(DecorKind kind, int index)
        {
            int n = kind == DecorKind.Sticker ? PhotoDecor.Stickers.Length : PhotoDecor.Labels.Length;
            if (Items.Count >= MaxItems || index < 0 || index >= n) return null;
            int k = Items.Count;
            var item = new DecorItem
            {
                Kind = kind, Index = index, X = 0.5 + ((k % 3) - 1) * 0.12, Y = 0.5 + ((k / 3 % 3) - 1) * 0.12,
                Scale = kind == DecorKind.Label ? 1 : 1.2, Colour = kind == DecorKind.Label ? 0 : PhotoDecor.DefaultColour(index),
            };
            Items.Add(item);
            return item;
        }

        public static double Clamp01(double v, double edge) => double.IsNaN(v) ? 0.5 : Math.Max(edge, Math.Min(1 - edge, v));

        /// <summary>Moves an item, kept inside the frame.</summary>
        public void Move(DecorItem item, double x, double y)
        {
            if (item == null) return;
            item.X = Clamp01(x, Edge);
            item.Y = Clamp01(y, Edge);
        }

        public void Resize(DecorItem item, double scale)
        {
            if (item == null) return;
            item.Scale = double.IsNaN(scale) ? 1 : Math.Max(MinScale, Math.Min(MaxScale, scale));
        }

        public void Turn(DecorItem item, double degrees)
        {
            if (item == null) return;
            item.Rotation = double.IsNaN(degrees) ? 0 : Math.Max(-MaxTurn, Math.Min(MaxTurn, degrees));
        }

        public void Recolour(DecorItem item, int colour)
        {
            if (item == null) return;
            item.Colour = ((colour % PhotoDecor.Colours.Length) + PhotoDecor.Colours.Length) % PhotoDecor.Colours.Length;
        }

        public bool Remove(DecorItem item) => Items.Remove(item);

        public void SetFrame(int f) => Frame = ((f % PhotoDecor.Frames.Length) + PhotoDecor.Frames.Length) % PhotoDecor.Frames.Length;
        public void SetOverlay(int o) => Overlay = ((o % PhotoDecor.Overlays.Length) + PhotoDecor.Overlays.Length) % PhotoDecor.Overlays.Length;

        public void Clear()
        {
            Items.Clear();
            Frame = 0;
            Overlay = 0;
        }

        /// <summary>The topmost item whose box (`size` across, in frame units at scale 1) holds the point, or null.</summary>
        public DecorItem HitTest(double x, double y, double size = 0.09)
        {
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                var it = Items[i];
                double hw = size * it.Scale * (it.Kind == DecorKind.Label ? 2.4 : 1), hh = size * it.Scale * (it.Kind == DecorKind.Label ? 0.6 : 1);
                if (Math.Abs(x - it.X) <= hw && Math.Abs(y - it.Y) <= hh) return it;
            }
            return null;
        }
    }

    public static class PhotoDecor
    {
        /// <summary>Sticker ids (the game draws each from shapes): names shown on the buttons.</summary>
        public static readonly string[] Stickers = { "Star", "Heart", "Bolt", "Flame", "Sparkle", "Wave", "Sun", "Paw", "Crown", "Note", "Palm", "Smile" };
        /// <summary>Text labels. "{name}" becomes the player's name, "{dog}" the dog's.</summary>
        public static readonly string[] Labels = { "PORT AURORA", "NIGHT DRIVE", "GOOD TIMES", "SUNDIAL SUNSET", "THE CREW", "BEST BUDS", "ON THE ROAD", "{name}", "{dog} + ME" };
        public static readonly string[] Frames = { "None", "Neon rim", "Snapshot", "Film strip", "Postcard", "Arcade" };
        /// <summary>Extra filters drawn over the photo (on top of photo mode's colour grades).</summary>
        public static readonly string[] Overlays = { "None", "Vignette", "Scanlines", "Warm haze", "Cool night", "Dreamy" };
        public static readonly (string name, Rgb colour)[] Colours =
        {
            ("White", new Rgb(1f, 1f, 1f)), ("Gold", new Rgb(1f, 0.84f, 0.3f)), ("Magenta", new Rgb(1f, 0.25f, 0.68f)),
            ("Teal", new Rgb(0.25f, 0.96f, 0.93f)), ("Sunset", new Rgb(1f, 0.55f, 0.22f)), ("Violet", new Rgb(0.62f, 0.5f, 1f)),
            ("Lime", new Rgb(0.55f, 1f, 0.4f)), ("Red", new Rgb(1f, 0.3f, 0.32f)),
        };

        static readonly int[] StickerColours = { 1, 7, 1, 4, 0, 3, 1, 0, 1, 5, 6, 1 };
        public static int DefaultColour(int sticker) => sticker >= 0 && sticker < StickerColours.Length ? StickerColours[sticker] : 0;

        /// <summary>The label's words for this player (placeholders filled; a missing dog name says "PUP").</summary>
        public static string LabelText(int index, string playerName, string dogName)
        {
            if (index < 0 || index >= Labels.Length) return "";
            return Labels[index].Replace("{name}", (playerName ?? "ME").ToUpperInvariant()).Replace("{dog}", string.IsNullOrEmpty(dogName) ? "PUP" : dogName.ToUpperInvariant());
        }
    }
}
