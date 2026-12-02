using System;
using System.Collections.Generic;
using System.Text;

namespace NeonCore
{
    /// <summary>Round 10 paint types (all visible: the paint shader's clear coat, flake, pearl and smoothness).</summary>
    public enum PaintType { Gloss, Metallic, Pearl, Matte, Satin, Chrome, ColourShift }

    /// <summary>How the second colour is laid on the body.</summary>
    public enum TwoTone { None, Roof, Lower, FrontBack, Shoulder }

    /// <summary>Wrap / livery patterns (invented designs, drawn procedurally on the body).</summary>
    public enum Livery { None, TwinStripes, SideFlash, Chevrons, Checker, Splinter, Fade, Pinstripe, Hexes, EmberLick }

    /// <summary>Invented door decals (no real logos).</summary>
    public enum Decal { None, Number, Bolt, Star, Wings, Eye, Wave, Crown }

    /// <summary>
    /// What a car looks like after the body shop: everything here is VISIBLE on the car (paint, two-tone, rims and
    /// calipers, a wrap/livery and a door decal, a body kit, wheels, tint, lamp tint, underglow, the plate, exhaust tips).
    /// Defaults are the factory look. Colour indices go into <see cref="BodyCatalog.Palette"/>.
    /// </summary>
    public sealed class CarLook : IEquatable<CarLook>
    {
        public PaintType Paint = PaintType.Gloss;
        /// <summary>-1 = the factory colour.</summary>
        public int Primary = -1;
        public int Secondary = 1;
        public TwoTone Tone = TwoTone.None;
        public int RimColour;            // RimColors index
        public int Calipers = -1;        // palette index, -1 = factory red
        public Livery Wrap = Livery.None;
        public int WrapColour = 2;
        public Decal Decal = Decal.None;
        public int DecalColour = 7;
        public int DecalNumber = 7;      // 0..99 for the number roundel
        // Body kit (0 = factory).
        public int FrontBumper, SideSkirts, Spoiler, Hood, Diffuser;
        // Wheels: design 0 = factory, size 0..4 (bigger rim face), offset 0..4 (wider stance).
        public int RimDesign, RimSize, RimOffset;
        public int WindowTint;           // 0 factory, 1 light, 2 dark, 3 limo
        public int LampTint;             // 0 clear, 1 smoked, 2 blacked
        public int Underglow = -1;       // palette index, -1 none
        public string Plate = "";        // up to 8 chars, empty = the factory plate
        public int ExhaustTip;           // 0 factory, 1 twin round, 2 quad, 3 big single, 4 center

        public CarLook Clone() => (CarLook)MemberwiseClone();

        public bool IsFactory => Equals(new CarLook());

        public bool Equals(CarLook o) => o != null && Paint == o.Paint && Primary == o.Primary && Secondary == o.Secondary && Tone == o.Tone
            && RimColour == o.RimColour && Calipers == o.Calipers && Wrap == o.Wrap && WrapColour == o.WrapColour && Decal == o.Decal
            && DecalColour == o.DecalColour && DecalNumber == o.DecalNumber && FrontBumper == o.FrontBumper && SideSkirts == o.SideSkirts
            && Spoiler == o.Spoiler && Hood == o.Hood && Diffuser == o.Diffuser && RimDesign == o.RimDesign && RimSize == o.RimSize
            && RimOffset == o.RimOffset && WindowTint == o.WindowTint && LampTint == o.LampTint && Underglow == o.Underglow
            && (Plate ?? "") == (o.Plate ?? "") && ExhaustTip == o.ExhaustTip;
        public override bool Equals(object obj) => obj is CarLook o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Paint, Primary, Secondary, Wrap, Spoiler, RimDesign, Underglow, Plate);

        /// <summary>Clamps everything into range (save decoding, UI).</summary>
        public void Clamp()
        {
            int pal = BodyCatalog.Palette.Length;
            Primary = Math.Max(-1, Math.Min(pal - 1, Primary));
            Secondary = Math.Max(0, Math.Min(pal - 1, Secondary));
            WrapColour = Math.Max(0, Math.Min(pal - 1, WrapColour));
            DecalColour = Math.Max(0, Math.Min(pal - 1, DecalColour));
            Calipers = Math.Max(-1, Math.Min(pal - 1, Calipers));
            Underglow = Math.Max(-1, Math.Min(pal - 1, Underglow));
            RimColour = Math.Max(0, Math.Min(RimColors.Names.Length - 1, RimColour));
            DecalNumber = Math.Max(0, Math.Min(99, DecalNumber));
            FrontBumper = C(FrontBumper, BodyCatalog.FrontBumpers.Length); SideSkirts = C(SideSkirts, BodyCatalog.SideSkirts.Length);
            Spoiler = C(Spoiler, BodyCatalog.Spoilers.Length); Hood = C(Hood, BodyCatalog.Hoods.Length); Diffuser = C(Diffuser, BodyCatalog.Diffusers.Length);
            RimDesign = C(RimDesign, BodyCatalog.RimDesigns.Length); RimSize = C(RimSize, 5); RimOffset = C(RimOffset, 5);
            WindowTint = C(WindowTint, 4); LampTint = C(LampTint, 3); ExhaustTip = C(ExhaustTip, BodyCatalog.ExhaustTips.Length);
            Plate = BodyCatalog.CleanPlate(Plate);
            if (!Enum.IsDefined(typeof(PaintType), Paint)) Paint = PaintType.Gloss;
            if (!Enum.IsDefined(typeof(TwoTone), Tone)) Tone = TwoTone.None;
            if (!Enum.IsDefined(typeof(Livery), Wrap)) Wrap = Livery.None;
            if (!Enum.IsDefined(typeof(Decal), Decal)) Decal = Decal.None;
        }

        static int C(int v, int n) => Math.Max(0, Math.Min(n - 1, v));
    }

    /// <summary>The body shop's catalogue: colours, kit parts, wheels, wraps and decals (invented names) and prices.</summary>
    public static class BodyCatalog
    {
        /// <summary>Every colour the paint, wrap, decal, caliper and underglow pickers offer: the classic body-shop
        /// colours (PaintShop.Colours, same indices, same unlocks) then twelve garage colours.</summary>
        public static readonly PaintShop.Swatch[] Palette = BuildPalette();

        static PaintShop.Swatch[] BuildPalette()
        {
            var list = new List<PaintShop.Swatch>(PaintShop.Colours);
            list.Add(new PaintShop.Swatch("Arctic White", 0.95f, 0.96f, 0.97f));
            list.Add(new PaintShop.Swatch("Graphite", 0.12f, 0.13f, 0.15f));
            list.Add(new PaintShop.Swatch("Cobalt", 0.05f, 0.25f, 0.85f));
            list.Add(new PaintShop.Swatch("Signal Yellow", 1.0f, 0.86f, 0.0f));
            list.Add(new PaintShop.Swatch("Lime Fizz", 0.5f, 0.95f, 0.1f));
            list.Add(new PaintShop.Swatch("Sky Wash", 0.45f, 0.72f, 0.95f));
            list.Add(new PaintShop.Swatch("Plum Night", 0.2f, 0.05f, 0.25f));
            list.Add(new PaintShop.Swatch("Coral Pop", 1.0f, 0.42f, 0.38f));
            list.Add(new PaintShop.Swatch("Olive Drab", 0.3f, 0.33f, 0.18f));
            list.Add(new PaintShop.Swatch("Bronze Age", 0.55f, 0.36f, 0.18f));
            list.Add(new PaintShop.Swatch("Ultraviolet", 0.45f, 0.1f, 0.95f));
            list.Add(new PaintShop.Swatch("Mint Glow", 0.4f, 1.0f, 0.75f));
            return list.ToArray();
        }

        public static bool Unlocked(int colour, PlayerProgress p) => colour < 0 || colour >= PaintShop.Colours.Count || PaintShop.Unlocked(colour, p);

        public static string PaintName(PaintType t) => t == PaintType.ColourShift ? "Colour-shift" : t.ToString();
        public static int PaintPrice(PaintType t)
        {
            switch (t)
            {
                case PaintType.Gloss: return 400;
                case PaintType.Metallic: return 650;
                case PaintType.Pearl: return 900;
                case PaintType.Matte: return 700;
                case PaintType.Satin: return 750;
                case PaintType.Chrome: return 2400;
                default: return 1800;
            }
        }

        public static readonly string[] TwoToneNames = { "None", "Contrast roof", "Lower half", "Front / back", "Shoulder line" };
        public static readonly string[] WrapNames = { "None", "Twin stripes", "Side flash", "Chevrons", "Checker band", "Splinter camo", "Fade", "Pinstripe", "Hex grid", "Ember lick" };
        public static readonly string[] DecalNames = { "None", "Race number", "Bolt", "Star", "Wings", "Eye", "Wave", "Crown" };
        public static readonly string[] FrontBumpers = { "Factory", "Street lip", "Wide splitter", "Time-attack canards" };
        public static readonly string[] SideSkirts = { "Factory", "Slim skirts", "Wide-body skirts" };
        public static readonly string[] Spoilers = { "None", "Ducktail", "Low wing", "Swan-neck wing", "Big GT wing" };
        public static readonly string[] Hoods = { "Factory", "Vented hood", "Scoop hood", "Carbon hood" };
        public static readonly string[] Diffusers = { "Factory", "Street diffuser", "Race diffuser" };
        /// <summary>Invented rim designs (index 0 = the factory wheel).</summary>
        public static readonly string[] RimDesigns = { "Factory", "Halo Six", "Gridline Mesh", "Turbine Fan", "Starburst Ten", "Deep Dish Twin", "Blade Five", "Monoblock Y" };
        public static readonly int[] RimSpokes = { 0, 6, 12, 14, 10, 5, 5, 6 };
        public static readonly string[] Tints = { "Factory", "Light", "Dark", "Limo" };
        public static readonly string[] LampTints = { "Clear", "Smoked", "Blacked out" };
        public static readonly string[] ExhaustTips = { "Factory", "Twin round", "Quad", "Big single", "Centre exit" };

        public const int RimDesignPrice = 1400, RimSizePrice = 300, RimOffsetPrice = 250, RimColourPrice = 250;
        public const int TwoTonePrice = 500, WrapPrice = 1200, WrapColourPrice = 200, DecalPrice = 250, CaliperPrice = 200;
        public const int TintPrice = 250, LampTintPrice = 300, UnderglowPrice = 900, PlatePrice = 150, ExhaustPrice = 400;
        public static int KitPrice(int level, int perLevel) => level == 0 ? 0 : perLevel * level;
        public const int BumperStep = 700, SkirtStep = 550, SpoilerStep = 450, HoodStep = 500, DiffuserStep = 600;

        /// <summary>Plates: A-Z, 0-9, spaces and dashes, up to 8 characters, upper case.</summary>
        public static string CleanPlate(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(8);
            foreach (var ch in s.ToUpperInvariant())
            {
                if (sb.Length >= 8) break;
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == ' ' || ch == '-') sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        /// <summary>The rim design's closest classic RimStyle (keeps the rim material and the car meet's score in step).</summary>
        public static RimStyle StyleOf(int design)
        {
            switch (design)
            {
                case 0: return RimStyle.Stock;
                case 2: return RimStyle.Mesh;
                case 3: return RimStyle.Turbofan;
                case 5: return RimStyle.DeepDish;
                case 4: return RimStyle.Wire;
                default: return RimStyle.FiveSplit;
            }
        }

        public static Rgb Colour(int index) => index >= 0 && index < Palette.Length ? Palette[index].Colour : Palette[0].Colour;
    }
}
