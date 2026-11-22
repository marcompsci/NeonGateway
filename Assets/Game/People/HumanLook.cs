using System;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>What a body is doing. Sit: a car seat; Ride: on a bike; Seated: a bench or ledge (the
    /// root is the seat); Cower: crouched, hands over the head; Surrender: hands up, then kneeling.</summary>
    public enum HumanMotion { Stand, Walk, Run, Sit, Punch, Down, Flee, Ride, Seated, Cower, Surrender }

    // The order of these matches Tools/people (file names are the lower-case names).
    public enum HairStyle { Bald, Buzz, Crop, Fade, Afro, CurlyTop, Braids, Locs, Ponytail, Bob, Long, Bun, Cornrows }
    public enum BeardStyle { None, Stubble, Short, Full, Goatee, Moustache }
    public enum TopKind { Tee, LongSleeve, Shirt, Tank, Hoodie, Dress }
    public enum BottomKind { Trousers, Shorts, Skirt, BoardShorts }
    public enum ShoeKind { Sneaker, Boot, Dress, Heel }
    public enum ClothPattern { Solid, Stripes, Plaid, Denim, Knit, Dots, Canvas, Swim, HiVis }
    public enum HatKind { None, Beanie, Cap, Bucket, SunHat }
    public enum GlassesKind { None, Clear, Sun }
    /// <summary>Round 5: what the jacket layer is (HumanLook.Jacket must be on). Classic and Denim
    /// and Bomber share the jacket cut; Puffer is quilted and fuller; WorkVest is sleeveless.</summary>
    public enum JacketKind { Classic, Denim, Puffer, WorkVest, Bomber }
    /// <summary>Round 5: where a passer-by is dressed for (see HumanLook.Area).</summary>
    public enum LookArea { Street, Beach }

    /// <summary>
    /// Everything that makes one person look like themselves. Plain data; HumanView builds the
    /// character from it. Random(seed) is deterministic (same seed, same person on every device).
    /// </summary>
    [Serializable]
    public sealed class HumanLook
    {
        public int Frame;                 // 0 male frame, 1 female frame
        public int Build = 1;             // 0 slim, 1 average, 2 athletic, 3 broad
        public float Height = 1f;         // uniform scale of the whole person (1 = 1.75 m)
        public float Age = 30f;           // years: greying, posture, stride
        public int SkinTone = 4;          // 0 (lightest) .. 9 (deepest)
        public Color SkinTint = Color.white;   // a small per-person variation on the tone
        public int EyeColour;             // index into HumanTextures.EyeColours
        public HairStyle Hair = HairStyle.Crop;
        public Color HairColour = new Color(0.12f, 0.08f, 0.05f);
        public BeardStyle Beard = BeardStyle.None;
        public TopKind Top = TopKind.Tee;
        public Color TopColour = new Color(0.8f, 0.25f, 0.2f);
        public Color TopAccent = Color.white;
        public ClothPattern TopPattern = ClothPattern.Solid;
        public int TopPrint;              // 0 none, 1..4 simple graphic on the chest
        public bool Jacket;
        public Color JacketColour = new Color(0.15f, 0.15f, 0.16f);
        public BottomKind Bottom = BottomKind.Trousers;
        public Color BottomColour = new Color(0.18f, 0.24f, 0.4f);
        public ClothPattern BottomPattern = ClothPattern.Denim;
        public ShoeKind Shoes = ShoeKind.Sneaker;
        public Color ShoeColour = Color.white;
        public Color SoleColour = new Color(0.93f, 0.93f, 0.92f);
        public Color ShoeAccent = new Color(0.8f, 0.15f, 0.15f);
        public HatKind Hat = HatKind.None;
        public Color HatColour = new Color(0.1f, 0.1f, 0.12f);
        public GlassesKind Glasses = GlassesKind.None;
        public Color Lipstick = new Color(0, 0, 0, 0);   // alpha 0 = none
        public float Liner;               // eyeliner 0..1

        // Realism pass: skin marks, accessories and personality of movement.
        public int Marks;                 // seed for moles, freckle placement, blush strength, facial asymmetry
        public float Freckles;            // 0..1
        public int Watch;                 // 0 none, 1 classic, 2 sport
        public int Chain;                 // 0 none, 1 fine, 2 heavy
        public int Earrings;              // 0 none, 1 studs, 2 hoops
        public int Bag;                   // 0 none, 1 crossbody, 2 backpack
        public bool Gold;                 // metal colour of jewellery
        public Color BagColour = new Color(0.12f, 0.12f, 0.13f);
        public int Persona;               // seed for gait and idle habits

        // Round 5: crowd variety.
        public JacketKind JacketStyle;    // which jacket when Jacket is on

        /// <summary>
        /// Where new passers-by are dressed for: Random(seed) gives beachwear (modest swim tops
        /// and board shorts, sun hats) while this is Beach. Set from the camera's surroundings by
        /// BootstrapAnimation; the same seed in the same area is still the same person everywhere.
        /// </summary>
        public static LookArea Area = LookArea.Street;

        public HumanLook Clone() => (HumanLook)MemberwiseClone();

        /// <summary>The player's default look.</summary>
        public static HumanLook Player()
        {
            return new HumanLook
            {
                Frame = 0, Build = 2, Height = 1.0f, Age = 27, SkinTone = 7, EyeColour = 1,
                Hair = HairStyle.Fade, HairColour = new Color(0.06f, 0.045f, 0.04f), Beard = BeardStyle.Short,
                Top = TopKind.Tee, TopColour = new Color(0.92f, 0.92f, 0.9f), TopAccent = new Color(0.95f, 0.3f, 0.55f), TopPrint = 2,
                Jacket = true, JacketColour = new Color(0.09f, 0.09f, 0.1f),
                Bottom = BottomKind.Trousers, BottomColour = new Color(0.12f, 0.16f, 0.26f), BottomPattern = ClothPattern.Denim,
                Shoes = ShoeKind.Sneaker, ShoeColour = new Color(0.95f, 0.95f, 0.95f), SoleColour = new Color(0.95f, 0.95f, 0.94f),
                ShoeAccent = new Color(0.1f, 0.75f, 0.85f),
                Marks = 17, Watch = 2, Chain = 1, Gold = true, Persona = 3,
            };
        }

        // ------------------------------------------------------------ random people

        struct Rng
        {
            ulong s;
            public Rng(ulong seed) { s = seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL; Next(); Next(); }

            public ulong Next()
            {
                // SplitMix64.
                s += 0x9E3779B97F4A7C15UL;
                ulong z = s;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }

            public float Value() => (Next() >> 40) / 16777216f;
            public int Range(int n) => (int)(Next() % (ulong)n);
            public float Range(float a, float b) => a + (b - a) * Value();
            public bool Chance(float p) => Value() < p;

            public int Pick(float[] weights)
            {
                float total = 0;
                for (int i = 0; i < weights.Length; i++) total += weights[i];
                float r = Value() * total;
                for (int i = 0; i < weights.Length; i++)
                {
                    r -= weights[i];
                    if (r < 0) return i;
                }
                return weights.Length - 1;
            }
        }

        static readonly Color[] NaturalHair =
        {
            new Color(0.05f, 0.04f, 0.035f), new Color(0.10f, 0.07f, 0.05f), new Color(0.18f, 0.11f, 0.06f),
            new Color(0.30f, 0.19f, 0.10f), new Color(0.45f, 0.30f, 0.16f), new Color(0.70f, 0.55f, 0.32f),
            new Color(0.82f, 0.70f, 0.46f), new Color(0.48f, 0.18f, 0.08f), new Color(0.62f, 0.27f, 0.10f),
        };
        static readonly Color[] DyedHair =
        {
            new Color(0.85f, 0.35f, 0.6f), new Color(0.2f, 0.45f, 0.85f), new Color(0.35f, 0.75f, 0.6f), new Color(0.9f, 0.88f, 0.86f),
        };
        static readonly Color[] Clothes =
        {
            new Color(0.92f, 0.92f, 0.90f), new Color(0.08f, 0.08f, 0.09f), new Color(0.45f, 0.47f, 0.5f), new Color(0.75f, 0.18f, 0.16f),
            new Color(0.15f, 0.25f, 0.5f), new Color(0.2f, 0.42f, 0.3f), new Color(0.88f, 0.72f, 0.3f), new Color(0.55f, 0.35f, 0.22f),
            new Color(0.55f, 0.6f, 0.68f), new Color(0.82f, 0.45f, 0.55f), new Color(0.35f, 0.25f, 0.45f), new Color(0.95f, 0.55f, 0.2f),
            new Color(0.2f, 0.62f, 0.7f), new Color(0.72f, 0.68f, 0.58f), new Color(0.3f, 0.12f, 0.15f), new Color(0.6f, 0.75f, 0.35f),
        };
        static readonly Color[] Denims = { new Color(0.16f, 0.22f, 0.38f), new Color(0.3f, 0.4f, 0.55f), new Color(0.1f, 0.1f, 0.12f), new Color(0.45f, 0.52f, 0.62f) };
        static readonly Color[] Trousers = { new Color(0.12f, 0.12f, 0.13f), new Color(0.4f, 0.36f, 0.28f), new Color(0.25f, 0.27f, 0.3f), new Color(0.6f, 0.55f, 0.45f), new Color(0.2f, 0.25f, 0.18f) };
        static readonly Color[] Lipsticks = { new Color(0.62f, 0.18f, 0.22f, 1), new Color(0.75f, 0.35f, 0.4f, 1), new Color(0.45f, 0.15f, 0.2f, 1), new Color(0.8f, 0.42f, 0.38f, 1) };

        static Color Pick(ref Rng r, Color[] list) => list[r.Range(list.Length)];

        static Color Jitter(ref Rng r, Color c, float amount)
        {
            float k = 1f + r.Range(-amount, amount);
            return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), c.a);
        }

        /// <summary>
        /// Beachwear for Sundial Beach (round 5), modest and everyday: a short-sleeved rash guard
        /// or a tee/tank over knee-length board shorts for everyone, sneakers, often a sun hat or
        /// bucket hat or cap, sunglasses; no jackets.
        /// </summary>
        static void DressForBeach(ref Rng r, HumanLook l)
        {
            bool fem = l.Frame == 1;
            float t = r.Value();
            l.Top = t < 0.55f ? TopKind.Tee : t < 0.8f ? TopKind.Tank : TopKind.Shirt;
            l.TopPattern = l.Top == TopKind.Tee && r.Chance(0.6f) ? ClothPattern.Swim : l.Top == TopKind.Shirt ? (r.Chance(0.5f) ? ClothPattern.Dots : ClothPattern.Solid) : ClothPattern.Solid;
            l.TopPrint = l.TopPattern == ClothPattern.Solid && l.Top == TopKind.Tee && r.Chance(0.4f) ? 1 + r.Range(4) : 0;
            l.TopColour = Jitter(ref r, new[] { new Color(0.15f, 0.45f, 0.75f), new Color(0.95f, 0.55f, 0.2f), new Color(0.92f, 0.92f, 0.9f), new Color(0.2f, 0.62f, 0.7f), new Color(0.85f, 0.35f, 0.45f), new Color(0.95f, 0.85f, 0.35f) }[r.Range(6)], 0.06f);
            l.TopAccent = Pick(ref r, Clothes);
            l.Jacket = false;
            l.Bottom = BottomKind.BoardShorts;
            l.BottomPattern = r.Chance(0.4f) ? ClothPattern.Stripes : ClothPattern.Solid;
            l.BottomColour = Jitter(ref r, new[] { new Color(0.1f, 0.25f, 0.5f), new Color(0.2f, 0.55f, 0.45f), new Color(0.85f, 0.3f, 0.25f), new Color(0.12f, 0.12f, 0.14f), new Color(0.9f, 0.75f, 0.35f) }[r.Range(5)], 0.06f);
            l.Shoes = ShoeKind.Sneaker;
            l.ShoeColour = r.Chance(0.5f) ? new Color(0.95f, 0.95f, 0.95f) : Pick(ref r, Clothes);
            l.SoleColour = new Color(0.95f, 0.95f, 0.93f);
            float h = r.Value();
            l.Hat = h < 0.25f ? (fem ? HatKind.SunHat : HatKind.Bucket) : h < 0.45f ? HatKind.Cap : h < 0.55f ? HatKind.Bucket : HatKind.None;
            l.HatColour = new[] { new Color(0.9f, 0.85f, 0.7f), new Color(0.95f, 0.95f, 0.93f), new Color(0.2f, 0.3f, 0.5f), new Color(0.75f, 0.6f, 0.4f) }[r.Range(4)];
            if (r.Chance(0.45f)) l.Glasses = GlassesKind.Sun;
            l.Bag = r.Chance(0.3f) ? 2 : 0;
        }

        /// <summary>A deterministic, varied passer-by.</summary>
        public static HumanLook Random(ulong seed)
        {
            var r = new Rng(seed);
            var l = new HumanLook();
            l.Frame = r.Chance(0.5f) ? 1 : 0;
            bool fem = l.Frame == 1;
            // Ages: everyone is clearly an adult (round 5: no teens) - young adults, most 25-40,
            // some older.
            int ageBand = r.Pick(new[] { 0.14f, 0.49f, 0.24f, 0.13f });
            l.Age = ageBand == 0 ? r.Range(20f, 25f) : ageBand == 1 ? r.Range(25f, 40f) : ageBand == 2 ? r.Range(40f, 60f) : r.Range(60f, 82f);
            l.Build = r.Pick(ageBand == 0 ? new[] { 0.55f, 0.35f, 0.08f, 0.02f } : ageBand >= 2 ? new[] { 0.12f, 0.38f, 0.15f, 0.35f } : new[] { 0.25f, 0.4f, 0.22f, 0.13f });
            float h = fem ? r.Range(0.89f, 0.99f) : r.Range(0.95f, 1.06f);
            if (ageBand == 3) h *= 0.98f;
            l.Height = h;
            l.SkinTone = r.Range(10);
            l.SkinTint = new Color(1f + r.Range(-0.03f, 0.03f), 1f + r.Range(-0.03f, 0.03f), 1f + r.Range(-0.04f, 0.03f), 1f);
            l.EyeColour = l.SkinTone >= 5 ? r.Pick(new[] { 0.55f, 0.35f, 0.08f, 0.01f, 0.005f, 0.005f }) : r.Pick(new[] { 0.2f, 0.25f, 0.18f, 0.12f, 0.17f, 0.08f });

            // Hair: styles by frame, colours by tone, greying with age.
            l.Hair = fem
                ? (HairStyle)new[] { 2, 4, 5, 6, 7, 8, 9, 10, 11, 1, 12 }[r.Pick(new[] { 0.06f, 0.1f, 0.08f, 0.1f, 0.06f, 0.13f, 0.14f, 0.18f, 0.1f, 0.02f, 0.03f })]
                : (HairStyle)new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 12 }[r.Pick(new[] { 0.07f, 0.12f, 0.22f, 0.18f, 0.08f, 0.1f, 0.03f, 0.06f, 0.03f, 0.04f, 0.07f })];
            if (!fem && l.Age > 50 && r.Chance(0.35f)) l.Hair = HairStyle.Bald;
            Color hair = l.SkinTone >= 6 ? NaturalHair[r.Range(3)] : NaturalHair[r.Range(NaturalHair.Length)];
            if (l.Age < 35 && r.Chance(0.07f)) hair = Pick(ref r, DyedHair);
            float grey = Mathf.Clamp01((l.Age - 38f) / 35f) * r.Range(0.6f, 1.1f);
            if (l.Age > 30f && r.Chance(0.2f)) grey = Mathf.Max(grey, r.Range(0.15f, 0.35f));   // early salt-and-pepper
            l.HairColour = Color.Lerp(Jitter(ref r, hair, 0.1f), new Color(0.78f, 0.77f, 0.75f), grey);
            if (!fem)
            {
                int b = r.Pick(new[] { 0.42f, 0.2f, 0.16f, 0.1f, 0.07f, 0.05f });
                l.Beard = (BeardStyle)b;
            }

            // Clothes.
            if (fem && r.Chance(0.2f)) l.Top = TopKind.Dress;
            else l.Top = (TopKind)r.Pick(new[] { 0.34f, 0.16f, 0.16f, fem ? 0.12f : 0.06f, 0.18f });
            l.TopColour = Jitter(ref r, Pick(ref r, Clothes), 0.08f);
            l.TopAccent = Pick(ref r, Clothes);
            if (l.TopAccent == l.TopColour) l.TopAccent = Color.white;
            l.TopPattern = l.Top == TopKind.Shirt ? (ClothPattern)new[] { 0, 1, 2, 2 }[r.Range(4)]
                         : l.Top == TopKind.Dress ? (ClothPattern)new[] { 0, 0, 1, 5 }[r.Range(4)]
                         : l.Top == TopKind.LongSleeve ? (ClothPattern)new[] { 0, 1, 4 }[r.Range(3)]
                         : (ClothPattern)new[] { 0, 0, 0, 1, 5 }[r.Range(5)];
            l.TopPrint = (l.Top == TopKind.Tee || l.Top == TopKind.Hoodie) && l.TopPattern == ClothPattern.Solid && r.Chance(0.45f) ? 1 + r.Range(4) : 0;
            l.Jacket = l.Top != TopKind.Hoodie && l.Top != TopKind.Dress && r.Chance(0.24f);
            l.JacketColour = Jitter(ref r, new[] { new Color(0.08f, 0.08f, 0.09f), new Color(0.35f, 0.24f, 0.15f), new Color(0.22f, 0.28f, 0.2f), new Color(0.25f, 0.3f, 0.45f), new Color(0.55f, 0.5f, 0.42f) }[r.Range(5)], 0.08f);
            if (fem && l.Top != TopKind.Dress && r.Chance(0.3f)) l.Bottom = r.Chance(0.6f) ? BottomKind.Skirt : BottomKind.Shorts;
            else l.Bottom = !fem && r.Chance(0.15f) ? BottomKind.Shorts : BottomKind.Trousers;
            if (l.Bottom == BottomKind.Trousers && r.Chance(0.6f))
            {
                l.BottomPattern = ClothPattern.Denim; l.BottomColour = Jitter(ref r, Pick(ref r, Denims), 0.08f);
            }
            else
            {
                l.BottomPattern = l.Bottom == BottomKind.Skirt && r.Chance(0.3f) ? ClothPattern.Plaid : ClothPattern.Solid;
                l.BottomColour = Jitter(ref r, l.Bottom == BottomKind.Skirt ? Pick(ref r, Clothes) : Pick(ref r, Trousers), 0.08f);
            }

            // Shoes.
            bool dressy = l.Top == TopKind.Dress || l.Bottom == BottomKind.Skirt;
            l.Shoes = fem && dressy && r.Chance(0.5f) ? ShoeKind.Heel
                    : (ShoeKind)r.Pick(new[] { 0.55f, 0.2f, l.Top == TopKind.Shirt ? 0.4f : 0.1f, 0f });
            switch (l.Shoes)
            {
                case ShoeKind.Sneaker:
                    l.ShoeColour = r.Chance(0.5f) ? new Color(0.95f, 0.95f, 0.95f) : Pick(ref r, Clothes);
                    l.SoleColour = r.Chance(0.75f) ? new Color(0.95f, 0.95f, 0.93f) : new Color(0.1f, 0.1f, 0.1f);
                    l.ShoeAccent = Pick(ref r, Clothes);
                    break;
                case ShoeKind.Boot:
                    l.ShoeColour = new[] { new Color(0.35f, 0.22f, 0.12f), new Color(0.08f, 0.07f, 0.07f), new Color(0.55f, 0.42f, 0.28f) }[r.Range(3)];
                    l.SoleColour = new Color(0.1f, 0.08f, 0.07f);
                    l.ShoeAccent = new Color(0.6f, 0.5f, 0.32f);
                    break;
                default:
                    l.ShoeColour = r.Chance(0.6f) ? new Color(0.07f, 0.06f, 0.06f) : r.Chance(0.5f) ? new Color(0.32f, 0.18f, 0.1f) : Pick(ref r, Clothes);
                    l.SoleColour = new Color(0.06f, 0.05f, 0.05f);
                    l.ShoeAccent = new Color(0.06f, 0.05f, 0.05f);
                    break;
            }

            // Accessories and make-up.
            l.HatColour = Pick(ref r, Clothes);
            l.Glasses = r.Chance(l.Age > 45 ? 0.35f : 0.12f) ? (r.Chance(0.3f) ? GlassesKind.Sun : GlassesKind.Clear) : GlassesKind.None;
            if (fem && r.Chance(0.4f)) l.Lipstick = Lipsticks[r.Range(Lipsticks.Length)];
            l.Liner = fem ? r.Range(0.1f, 0.6f) : 0f;

            // Round 5 variety: jacket kinds, workwear, more hats, and the beach.
            l.JacketStyle = (JacketKind)r.Pick(new[] { 0.34f, 0.2f, 0.18f, 0.08f, 0.2f });
            if (l.JacketStyle == JacketKind.Denim) l.JacketColour = Jitter(ref r, Pick(ref r, Denims), 0.06f);
            if (l.JacketStyle == JacketKind.Bomber) l.JacketColour = Jitter(ref r, new[] { new Color(0.22f, 0.26f, 0.18f), new Color(0.08f, 0.08f, 0.1f), new Color(0.45f, 0.12f, 0.12f) }[r.Range(3)], 0.06f);
            if (l.JacketStyle == JacketKind.Puffer) l.JacketColour = Jitter(ref r, Pick(ref r, Clothes), 0.06f);
            bool work = l.Top != TopKind.Dress && l.Age >= 20f && r.Chance(0.1f);
            if (work)
            {
                // Workwear: a hi-vis or canvas vest over a tee, canvas work trousers, boots, maybe a cap.
                l.Top = r.Chance(0.6f) ? TopKind.Tee : TopKind.LongSleeve;
                l.TopPattern = ClothPattern.Solid; l.TopPrint = 0;
                l.Jacket = true; l.JacketStyle = JacketKind.WorkVest;
                bool hv = r.Chance(0.65f);
                l.JacketColour = hv ? (r.Chance(0.6f) ? new Color(0.85f, 0.95f, 0.15f) : new Color(1f, 0.45f, 0.05f)) : new Color(0.55f, 0.42f, 0.26f);
                l.Bottom = BottomKind.Trousers; l.BottomPattern = ClothPattern.Canvas;
                l.BottomColour = Jitter(ref r, new[] { new Color(0.55f, 0.43f, 0.28f), new Color(0.2f, 0.22f, 0.28f), new Color(0.35f, 0.33f, 0.28f) }[r.Range(3)], 0.05f);
                l.Shoes = ShoeKind.Boot;
                l.ShoeColour = new[] { new Color(0.4f, 0.26f, 0.13f), new Color(0.12f, 0.1f, 0.09f) }[r.Range(2)];
                l.SoleColour = new Color(0.1f, 0.08f, 0.07f); l.ShoeAccent = new Color(0.6f, 0.5f, 0.32f);
            }
            l.Hat = HatKind.None;
            float hp = r.Value();
            if (hp < 0.07f) l.Hat = HatKind.Cap;
            else if (hp < 0.11f) l.Hat = HatKind.Beanie;
            else if (hp < 0.14f) l.Hat = HatKind.Bucket;
            else if (hp < 0.155f && fem) l.Hat = HatKind.SunHat;
            if (work && r.Chance(0.35f)) l.Hat = HatKind.Cap;
            if (Area == LookArea.Beach) DressForBeach(ref r, l);
            if (l.Hat != HatKind.None && (l.Hair == HairStyle.Afro || l.Hair == HairStyle.Bun || l.Hair == HairStyle.CurlyTop))
                l.Hair = fem ? HairStyle.Long : HairStyle.Crop;

            // Marks, accessories (unbranded) and movement personality.
            l.Marks = r.Range(1 << 20);
            l.Freckles = l.SkinTone <= 3 && r.Chance(0.3f) ? r.Range(0.3f, 1f) : l.SkinTone <= 6 && r.Chance(0.08f) ? r.Range(0.2f, 0.5f) : 0f;
            l.Watch = r.Chance(l.Age > 30 ? 0.4f : 0.22f) ? (r.Chance(0.5f) ? 1 : 2) : 0;
            l.Chain = r.Chance(fem ? 0.3f : 0.15f) ? (r.Chance(fem ? 0.85f : 0.5f) ? 1 : 2) : 0;
            l.Earrings = r.Chance(fem ? 0.6f : 0.1f) ? (r.Chance(fem ? 0.5f : 0.1f) ? 2 : 1) : 0;
            l.Bag = r.Chance(0.25f) ? (r.Chance(0.5f) ? 1 : 2) : 0;
            l.Gold = r.Chance(0.5f);
            l.BagColour = Jitter(ref r, new[] { new Color(0.08f, 0.08f, 0.09f), new Color(0.3f, 0.2f, 0.12f), new Color(0.25f, 0.3f, 0.22f), new Color(0.18f, 0.22f, 0.35f), new Color(0.6f, 0.52f, 0.4f) }[r.Range(5)], 0.06f);
            l.Persona = r.Range(1 << 20);
            return l;
        }
    }
}
