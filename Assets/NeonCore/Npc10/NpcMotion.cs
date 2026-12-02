using System;

namespace NeonCore
{
    // Round 10 NPC life (phase 1): the layered, procedural animation vocabulary. Nothing here is a clip: every value
    // below is a set of numbers the Unity animator (Game/People10/HumanAnimatorLife10.cs) turns into bone rotations and
    // IK targets, stacked on top of the round-4 locomotion. A person's look on the street is one value from every
    // axis at once; Motion10.CountCombinations counts the combinations that can really be shown together.

    /// <summary>How someone walks (12 ways), on top of the per-person gait the look already gives them.</summary>
    public enum GaitStyle : byte { Stroll, Brisk, Swagger, Shuffle, Bouncy, Weary, Proud, Hunched, Glide, March, Sway, Amble }

    /// <summary>The mood they're in right now (it swings, see NpcBrain): posture, pace and face.</summary>
    public enum NpcMood : byte { Cheerful, Neutral, Grumpy, Anxious, Tired }

    /// <summary>What the free hands do while walking.</summary>
    public enum ArmCarriage : byte { Natural, Pockets, OnePocket, BehindBack, StrapHold, Clasped, WideSwing, Tight }

    /// <summary>Something carried (the same four as the animator's CarryKind).</summary>
    public enum PropHeld : byte { None, Coffee, Bag, Phone }

    /// <summary>How the weather feels to them: hunched against fog and cold, slow in the heat, quick in the rain.</summary>
    public enum WeatherFeel : byte { Mild, Cold, Hot, Wet, Windy }

    /// <summary>The body's little lopsidedness: a heavier side, a head that sits tilted.</summary>
    public enum Asymmetry : byte { Even, LeftHeavy, RightHeavy, HeadTilted }

    /// <summary>How their attention moves: scanning the street, shy glances, nosy stares, daydreaming, eyes front.</summary>
    public enum LookStyle : byte { Scanner, Shy, Nosy, Dreamy, Fixed }

    /// <summary>The moment layer: one act at a time (an idle habit, a gesture, a reaction, a surprise or a dance).</summary>
    public enum LifeAct : byte
    {
        None,
        // fidgets and habits (standing)
        WeightShift, TapFoot, HandsOnHips, CheckWatch, Stretch, NeckRoll, TieShoe, PhoneCall, PhoneLaugh, Yawn,
        ScratchHead, AdjustHat, Selfie, FilmCar, LookBehind, PocketSearch, DropAndPick,
        // weather
        Shiver, FanFace, WipeBrow, RubHands,
        // social
        WaveFriend, Laugh, Argue, Shrug, Facepalm, Clap, ThumbsUp, Point, FistPump, Nod, HeadShake,
        // dancing (to car music, or just because)
        DanceBounce, DanceShimmy, DanceArms, DanceTwoStep,
        // reactions (staring, outfits, near misses)
        DoubleTake, WaveOff, WhatPalms, Flustered, Flattered, CreepedOut, Annoyed, StareBack, Gasp, TipSalute,
    }

    public enum ActKind : byte { Idle, Weather, Social, Dance, Reaction }

    /// <summary>Hands an act or a carriage needs (bit 1 left, bit 2 right).</summary>
    [Flags] public enum HandUse : byte { None = 0, Left = 1, Right = 2, Both = 3 }

    /// <summary>One act's rules: which hands, whether it needs standing still, how long it runs.</summary>
    public readonly struct ActInfo
    {
        public readonly LifeAct Act;
        public readonly ActKind Kind;
        public readonly HandUse Hands;
        /// <summary>Uses the legs (crouch, dance, foot tap): only while standing.</summary>
        public readonly bool Standing;
        /// <summary>Shows the phone in the right hand.</summary>
        public readonly bool Phone;
        public readonly float MinSeconds, MaxSeconds;

        public ActInfo(LifeAct act, ActKind kind, HandUse hands, bool standing, float min, float max, bool phone = false)
        {
            Act = act; Kind = kind; Hands = hands; Standing = standing; MinSeconds = min; MaxSeconds = max; Phone = phone;
        }
    }

    /// <summary>Multipliers and offsets for the animator's gait (Stride, Arm, Bounce, Sway, Cadence are multipliers;
    /// the rest are degrees added), plus posture: chest lift, head pitch (deg, + is down).</summary>
    public readonly struct GaitShape
    {
        public readonly float Stride, Arm, Bounce, Sway, Cadence, Lean, Elbow, ToeOut, Shoulders, HeadPitch, Chest;
        public GaitShape(float stride, float arm, float bounce, float sway, float cadence, float lean, float elbow, float toeOut, float shoulders, float headPitch, float chest)
        {
            Stride = stride; Arm = arm; Bounce = bounce; Sway = sway; Cadence = cadence; Lean = lean; Elbow = elbow;
            ToeOut = toeOut; Shoulders = shoulders; HeadPitch = headPitch; Chest = chest;
        }

        public float[] ToArray() => new[] { Stride, Arm, Bounce, Sway, Cadence, Lean, Elbow, ToeOut, Shoulders, HeadPitch, Chest };
    }

    /// <summary>One person's walking signature: a value of every base axis.</summary>
    public struct MotionSignature : IEquatable<MotionSignature>
    {
        public GaitStyle Gait;
        public NpcMood Mood;
        public ArmCarriage Carriage;
        public PropHeld Prop;
        public WeatherFeel Weather;
        public Asymmetry Asym;
        public LookStyle Look;

        public bool Equals(MotionSignature o) => Gait == o.Gait && Mood == o.Mood && Carriage == o.Carriage && Prop == o.Prop && Weather == o.Weather && Asym == o.Asym && Look == o.Look;
        public override bool Equals(object obj) => obj is MotionSignature o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Gait, Mood, Carriage, Prop, Weather, Asym, Look);
    }

    public static class Motion10
    {
        public const int Gaits = 12, Moods = 5, Carriages = 8, Props = 4, Weathers = 5, Asyms = 4, Looks = 5;
        public static int Acts => Table.Length;   // includes None

        static readonly GaitShape[] Gaits12 =
        {
            //               stride arm   bounce sway  cad   lean  elbow toe  shldr head  chest
            new GaitShape(0.92f, 0.85f, 0.9f,  1.1f,  0.9f,  0f,   2f,   2f,  0f,   1f,   0f),    // Stroll
            new GaitShape(1.08f, 1.15f, 0.8f,  0.8f,  1.14f, 3f,   10f,  0f,  0f,   2f,   2f),    // Brisk
            new GaitShape(1.0f,  1.45f, 1.25f, 1.6f,  0.92f, -3f,  4f,   7f,  5f,  -3f,   5f),    // Swagger
            new GaitShape(0.7f,  0.5f,  0.55f, 0.7f,  1.05f, 5f,   0f,   1f, -2f,   6f,  -3f),    // Shuffle
            new GaitShape(1.0f,  1.2f,  1.85f, 1.0f,  1.08f, 1f,   6f,   3f,  0f,  -1f,   2f),    // Bouncy
            new GaitShape(0.82f, 0.6f,  0.7f,  1.2f,  0.85f, 6f,   0f,   4f, -4f,   8f,  -5f),    // Weary
            new GaitShape(1.04f, 0.95f, 0.85f, 0.9f,  0.96f, -4f,  3f,   5f,  3f,  -5f,   7f),    // Proud
            new GaitShape(0.88f, 0.7f,  0.75f, 0.8f,  1.02f, 9f,   8f,   0f, -6f,  10f,  -6f),    // Hunched
            new GaitShape(1.06f, 0.75f, 0.45f, 0.6f,  0.95f, 0f,   2f,   2f,  1f,  -1f,   3f),    // Glide
            new GaitShape(1.1f,  1.35f, 0.9f,  0.5f,  1.12f, -1f,  16f, -2f,  2f,  -2f,   6f),    // March
            new GaitShape(0.95f, 1.05f, 1.0f,  2.0f,  0.94f, 0f,   5f,   6f,  0f,   0f,   2f),    // Sway
            new GaitShape(0.86f, 0.9f,  1.05f, 1.25f, 0.88f, 2f,   3f,   8f, -1f,   3f,  -1f),    // Amble
        };

        static readonly GaitShape[] Moods5 =
        {
            new GaitShape(1.03f, 1.1f,  1.2f,  1.05f, 1.04f, -1f,  2f,   0f,  1f,  -3f,   3f),    // Cheerful
            new GaitShape(1f,    1f,    1f,    1f,    1f,    0f,   0f,   0f,  0f,   0f,   0f),    // Neutral
            new GaitShape(1.02f, 0.85f, 0.8f,  0.85f, 1.06f, 3f,   6f,   0f,  2f,   4f,   1f),    // Grumpy
            new GaitShape(0.95f, 0.75f, 0.85f, 0.8f,  1.1f,  4f,   12f,  -2f, -3f,  5f,  -2f),    // Anxious
            new GaitShape(0.9f,  0.8f,  0.75f, 1.15f, 0.9f,  4f,   0f,   2f, -3f,   7f,  -4f),    // Tired
        };

        /// <summary>Gait numbers for a walking style.</summary>
        public static GaitShape Gait(GaitStyle g) => Gaits12[(int)g % Gaits12.Length];

        /// <summary>The mood's change to the gait and posture.</summary>
        public static GaitShape Mood(NpcMood m) => Moods5[(int)m % Moods5.Length];

        static readonly ActInfo[] Table =
        {
            new ActInfo(LifeAct.None, ActKind.Idle, HandUse.None, false, 0f, 0f),
            new ActInfo(LifeAct.WeightShift, ActKind.Idle, HandUse.None, true, 3f, 6f),
            new ActInfo(LifeAct.TapFoot, ActKind.Idle, HandUse.None, true, 2.5f, 5f),
            new ActInfo(LifeAct.HandsOnHips, ActKind.Idle, HandUse.Both, true, 3f, 6f),
            new ActInfo(LifeAct.CheckWatch, ActKind.Idle, HandUse.Left, false, 1.6f, 2.6f),
            new ActInfo(LifeAct.Stretch, ActKind.Idle, HandUse.Both, true, 3.2f, 4.5f),
            new ActInfo(LifeAct.NeckRoll, ActKind.Idle, HandUse.Right, false, 2.5f, 3.5f),
            new ActInfo(LifeAct.TieShoe, ActKind.Idle, HandUse.Both, true, 4f, 6f),
            new ActInfo(LifeAct.PhoneCall, ActKind.Idle, HandUse.Right, false, 6f, 14f, true),
            new ActInfo(LifeAct.PhoneLaugh, ActKind.Idle, HandUse.Both, true, 3f, 5f, true),
            new ActInfo(LifeAct.Yawn, ActKind.Idle, HandUse.Both, false, 2.2f, 3f),
            new ActInfo(LifeAct.ScratchHead, ActKind.Idle, HandUse.Right, false, 1.6f, 2.8f),
            new ActInfo(LifeAct.AdjustHat, ActKind.Idle, HandUse.Both, false, 1.4f, 2f),
            new ActInfo(LifeAct.Selfie, ActKind.Idle, HandUse.Both, true, 3.5f, 6f, true),
            new ActInfo(LifeAct.FilmCar, ActKind.Idle, HandUse.Both, true, 3f, 6f, true),
            new ActInfo(LifeAct.LookBehind, ActKind.Idle, HandUse.None, false, 1.5f, 2.5f),
            new ActInfo(LifeAct.PocketSearch, ActKind.Idle, HandUse.Both, true, 3f, 4.5f),
            new ActInfo(LifeAct.DropAndPick, ActKind.Idle, HandUse.Right, true, 2.4f, 3.2f),
            new ActInfo(LifeAct.Shiver, ActKind.Weather, HandUse.Both, false, 3f, 6f),
            new ActInfo(LifeAct.FanFace, ActKind.Weather, HandUse.Right, false, 3f, 5f),
            new ActInfo(LifeAct.WipeBrow, ActKind.Weather, HandUse.Right, false, 1.4f, 2f),
            new ActInfo(LifeAct.RubHands, ActKind.Weather, HandUse.Both, true, 3f, 5f),
            new ActInfo(LifeAct.WaveFriend, ActKind.Social, HandUse.Right, false, 1.8f, 3f),
            new ActInfo(LifeAct.Laugh, ActKind.Social, HandUse.Both, false, 2f, 3.5f),
            new ActInfo(LifeAct.Argue, ActKind.Social, HandUse.Both, true, 4f, 8f),
            new ActInfo(LifeAct.Shrug, ActKind.Social, HandUse.Both, false, 1.2f, 1.8f),
            new ActInfo(LifeAct.Facepalm, ActKind.Social, HandUse.Right, false, 1.6f, 2.4f),
            new ActInfo(LifeAct.Clap, ActKind.Social, HandUse.Both, false, 1.6f, 2.8f),
            new ActInfo(LifeAct.ThumbsUp, ActKind.Social, HandUse.Right, false, 1.2f, 1.8f),
            new ActInfo(LifeAct.Point, ActKind.Social, HandUse.Right, false, 1.4f, 2.2f),
            new ActInfo(LifeAct.FistPump, ActKind.Social, HandUse.Right, false, 1.2f, 1.8f),
            new ActInfo(LifeAct.Nod, ActKind.Social, HandUse.None, false, 1f, 1.6f),
            new ActInfo(LifeAct.HeadShake, ActKind.Social, HandUse.None, false, 1f, 1.6f),
            new ActInfo(LifeAct.DanceBounce, ActKind.Dance, HandUse.Both, true, 4f, 9f),
            new ActInfo(LifeAct.DanceShimmy, ActKind.Dance, HandUse.Both, true, 4f, 8f),
            new ActInfo(LifeAct.DanceArms, ActKind.Dance, HandUse.Both, true, 4f, 8f),
            new ActInfo(LifeAct.DanceTwoStep, ActKind.Dance, HandUse.Both, true, 4f, 9f),
            new ActInfo(LifeAct.DoubleTake, ActKind.Reaction, HandUse.None, false, 1.2f, 1.6f),
            new ActInfo(LifeAct.WaveOff, ActKind.Reaction, HandUse.Right, false, 1.2f, 1.8f),
            new ActInfo(LifeAct.WhatPalms, ActKind.Reaction, HandUse.Both, false, 1.4f, 2.2f),
            new ActInfo(LifeAct.Flustered, ActKind.Reaction, HandUse.Right, false, 2f, 3f),
            new ActInfo(LifeAct.Flattered, ActKind.Reaction, HandUse.Both, false, 2f, 3f),
            new ActInfo(LifeAct.CreepedOut, ActKind.Reaction, HandUse.Both, false, 2f, 3f),
            new ActInfo(LifeAct.Annoyed, ActKind.Reaction, HandUse.Both, false, 2.2f, 3.5f),
            new ActInfo(LifeAct.StareBack, ActKind.Reaction, HandUse.Both, true, 2.5f, 4f),
            new ActInfo(LifeAct.Gasp, ActKind.Reaction, HandUse.Right, false, 1.2f, 2f),
            new ActInfo(LifeAct.TipSalute, ActKind.Reaction, HandUse.Right, false, 1.2f, 1.8f),
        };

        /// <summary>The rules for an act.</summary>
        public static ActInfo Info(LifeAct a)
        {
            int i = (int)a;
            return i >= 0 && i < Table.Length ? Table[i] : Table[0];
        }

        /// <summary>The hand a prop occupies (coffee and phone in the right, a shopping bag in the left).</summary>
        public static HandUse PropHands(PropHeld p) => p == PropHeld.None ? HandUse.None : p == PropHeld.Bag ? HandUse.Left : HandUse.Right;

        /// <summary>The hands a walking carriage occupies.</summary>
        public static HandUse CarriageHands(ArmCarriage c)
        {
            switch (c)
            {
                case ArmCarriage.Pockets:
                case ArmCarriage.BehindBack:
                case ArmCarriage.StrapHold:
                case ArmCarriage.Clasped: return HandUse.Both;
                case ArmCarriage.OnePocket: return HandUse.Left;
                default: return HandUse.None;
            }
        }

        /// <summary>A carriage that can go with a prop: they don't both need the same hand.</summary>
        public static bool Fits(ArmCarriage c, PropHeld p) => (CarriageHands(c) & PropHands(p)) == 0;

        /// <summary>An act that can be played with this prop in hand (the prop's hand stays on the prop), in this
        /// state (walking: only acts that leave the legs alone).</summary>
        public static bool Fits(LifeAct a, PropHeld p, bool walking)
        {
            var info = Info(a);
            if (walking && info.Standing) return false;
            if (info.Phone) return p == PropHeld.None || p == PropHeld.Phone;
            return (info.Hands & PropHands(p)) == 0;
        }

        /// <summary>
        /// Counts the distinct whole-body animation states the layers can show: every walking signature (gait × mood ×
        /// carriage × prop × weather × asymmetry × look style, where carriage and prop don't fight over a hand) times
        /// every moment that fits it (no act, or one act playable with that prop, walking or standing). Continuous
        /// per-person noise (breathing rate, sway phase, proportions) is not counted.
        /// </summary>
        public static long CountCombinations(out long signatures)
        {
            // Moments per prop: standing and walking acts counted separately (a walking wave and a standing wave look
            // different: one has the legs walking under it).
            var momentsPerProp = new long[Props];
            for (int p = 0; p < Props; p++)
            {
                long n = 2;   // no act, standing or walking
                for (int a = 1; a < Table.Length; a++)
                {
                    if (Fits((LifeAct)a, (PropHeld)p, false)) n++;
                    if (Fits((LifeAct)a, (PropHeld)p, true)) n++;
                }
                momentsPerProp[p] = n;
            }
            long sig = 0, total = 0;
            long rest = (long)Gaits * Moods * Weathers * Asyms * Looks;
            for (int c = 0; c < Carriages; c++)
                for (int p = 0; p < Props; p++)
                {
                    if (!Fits((ArmCarriage)c, (PropHeld)p)) continue;
                    sig += rest;
                    total += rest * momentsPerProp[p];
                }
            signatures = sig;
            return total;
        }

        public static long CountCombinations() => CountCombinations(out _);
    }
}
