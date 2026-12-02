using System;

namespace NeonCore
{
    /// <summary>What an NPC can sense this frame (filled by the Unity side from the street; plain values only).</summary>
    public struct NpcContext
    {
        public bool Standing, Walking, Down;
        public float Hour;
        public WeatherFeel Weather;
        /// <summary>Music from a car within earshot (metres to it; 0 = none).</summary>
        public float MusicDistance;
        public float PlayerDistance;
        public bool PlayerOnFoot;
        /// <summary>The player's car: speed (m/s) and whether it's worth filming.</summary>
        public float PlayerCarSpeed;
        public bool PlayerCarFancy;
        /// <summary>A car just nearly hit them / a crash nearby (edges, true for one frame).</summary>
        public bool NearMiss, Crash;
        /// <summary>Someone they could talk or argue with is standing close.</summary>
        public bool Company;
        public bool Festival;
        /// <summary>Held up by something more important (a stare reaction, a bubble already up, combat nearby).</summary>
        public bool Busy;
        public PropHeld Prop;
    }

    /// <summary>What the brain wants this frame. Act None = nothing new.</summary>
    public struct NpcIntent
    {
        public LifeAct Act;
        public float Seconds;
        /// <summary>Stop walking for this long (0 = keep walking).</summary>
        public float Hold;
        /// <summary>Jog for this long (a hurry: late for something).</summary>
        public float Jog;
        /// <summary>Something to say with it (None = nothing).</summary>
        public LineCat Say;
        /// <summary>The act is aimed at the player / the player's car (look, point, film).</summary>
        public bool AtPlayer;
        public bool Surprise;
    }

    /// <summary>
    /// Round 10 (phase 2): one NPC's day-to-day behaviour. Mood swings on its own clock (weather and festivals push it),
    /// habits come from the routine with random deviations, reactions come from what happens near them, and now and
    /// then a surprise: a sudden dance, dropping something, an argument with whoever is standing close, filming the
    /// player's car, breaking into a jog, a big wave to someone across the street. Every decision is drawn from a
    /// seeded generator, so a test can replay it exactly; a player never sees the same street twice.
    /// No allocation: a class only so the Unity side can pool them.
    /// </summary>
    public sealed class NpcBrain
    {
        public NpcPersona Persona;
        public NpcMood Mood;
        NpcRng rng;
        float time, nextMood, nextAct, actLeft, holdLeft, reactCool;
        public LifeAct Current { get; private set; }
        public int Surprises { get; private set; }
        public int Decisions { get; private set; }
        public float Time => time;
        public bool Holding => holdLeft > 0f;

        public NpcBrain() { }

        /// <summary>Become person `id` (pooled brains are reused).</summary>
        public void Reset(int id, PropHeld prop, int salt = 0)
        {
            Persona = NpcPersona.Of(id, prop, salt);
            rng = NpcRng.Of(id, salt + 77);
            Mood = Persona.BaseMood;
            time = 0f;
            nextMood = rng.Range(15f, 50f);
            nextAct = rng.Range(1.5f, 9f);
            actLeft = holdLeft = reactCool = 0f;
            Current = LifeAct.None;
            Surprises = Decisions = 0;
        }

        /// <summary>Something else (the stare watcher, a scripted call) started an act: the brain waits for it.</summary>
        public void Occupy(LifeAct act, float seconds, float hold = 0f)
        {
            Current = act;
            actLeft = Math.Max(actLeft, seconds);
            holdLeft = Math.Max(holdLeft, hold);
        }

        public float Rand() => rng.F();

        public NpcIntent Step(float dt, in NpcContext c)
        {
            var it = new NpcIntent();
            time += dt;
            if (holdLeft > 0f) holdLeft -= dt;
            if (reactCool > 0f) reactCool -= dt;
            if (actLeft > 0f) { actLeft -= dt; if (actLeft <= 0f) Current = LifeAct.None; }

            // ---- mood swings: on their own clock, nudged by the weather and the city.
            if (time >= nextMood)
            {
                nextMood = time + rng.Range(18f, 70f) * (1.2f - Persona.MoodSwing * 0.7f);
                if (rng.Chance(0.25f + Persona.MoodSwing * 0.6f)) Mood = PickMood(c);
                else Mood = Persona.BaseMood;
            }
            if (c.Down) return it;

            // ---- reactions first (they interrupt habits).
            if (c.NearMiss && reactCool <= 0f)
            {
                reactCool = 2.5f;
                float u = rng.F();
                LifeAct a = u < 0.3f ? LifeAct.Gasp : u < 0.55f ? LifeAct.WhatPalms : u < 0.7f ? LifeAct.Point
                    : u < 0.82f ? LifeAct.Facepalm : u < 0.92f ? LifeAct.Shrug : LifeAct.HeadShake;
                if (Persona.Temper > 0.65f && rng.Chance(0.5f)) a = LifeAct.WhatPalms;
                if (Persona.Humour > 0.7f && rng.Chance(0.35f)) a = LifeAct.Laugh;
                return Start(ref it, a, c, LineCat.NearMiss, true, rng.Chance(0.6f) ? 1.6f : 0f);
            }
            if (c.Crash && reactCool <= 0f)
            {
                reactCool = 4f;
                float u = rng.F();
                LifeAct a = u < 0.35f ? LifeAct.Gasp : u < 0.55f ? LifeAct.Point : u < 0.68f ? LifeAct.Facepalm : u < 0.8f ? LifeAct.LookBehind : LifeAct.Clap;
                if (Persona.Nosiness > 0.6f && Motion10.Fits(LifeAct.FilmCar, c.Prop, false) && rng.Chance(0.5f)) a = LifeAct.FilmCar;
                if (Persona.Humour > 0.75f && rng.Chance(0.3f)) a = LifeAct.Laugh;
                return Start(ref it, a, c, LineCat.Crash, true, Motion10.Info(a).Standing ? 4f : 0f);
            }
            if (c.Busy || actLeft > 0f) return it;

            // ---- car music close by: the brave, cheerful and funny start dancing (stopping to do it).
            if (c.MusicDistance > 0f && c.MusicDistance < 12f && time >= nextAct - 4f)
            {
                float want = 0.02f + Persona.Humour * 0.2f + Persona.Boldness * 0.15f + Persona.Energy * 0.1f + (Mood == NpcMood.Cheerful ? 0.15f : Mood == NpcMood.Grumpy ? -0.2f : 0f);
                nextAct = time + rng.Range(5f, 12f);
                if (rng.Chance(want))
                {
                    var dance = (LifeAct)((int)LifeAct.DanceBounce + rng.Below(4));
                    if (Motion10.Fits(dance, c.Prop, false))
                        return Start(ref it, dance, c, rng.Chance(0.5f) ? LineCat.Music : LineCat.None, false, 99f);
                }
                if (rng.Chance(0.25f)) return Start(ref it, LifeAct.Nod, c, LineCat.None, true, 0f);
            }

            if (time < nextAct) return it;
            Decisions++;
            float pace = Persona.RoutineEnergy(c.Hour) * (0.6f + Persona.Energy * 0.8f);
            nextAct = time + rng.Range(5f, 16f) / Math.Max(0.45f, Math.Min(1.6f, pace));

            // ---- a surprise now and then (rarer for the shy, commoner at night and at the festival).
            float surprise = 0.045f + Persona.Boldness * 0.04f + (c.Hour >= 21f || c.Hour < 3f ? 0.03f : 0f) + (c.Festival ? 0.04f : 0f);
            if (rng.Chance(surprise))
            {
                var s = PickSurprise(c, out var say, out float hold, out float jog, out bool atPlayer);
                if (s != LifeAct.None || jog > 0f)
                {
                    Surprises++;
                    Start(ref it, s, c, say, atPlayer, hold);
                    it.Jog = jog;
                    it.Surprise = true;
                    return it;
                }
            }

            // ---- habits: the routine's, the weather's, the mood's; one in six times something off-routine.
            var act = rng.Chance(0.16f) ? AnyFitting(c) : Habit(c);
            if (act == LifeAct.None) return it;
            bool needsStop = Motion10.Info(act).Standing;
            if (c.Walking && needsStop)
            {
                // Stopping to do it: more likely for low-energy, curious or tourist types.
                float stop = 0.25f + (1f - Persona.Energy) * 0.25f + (Persona.Routine == NpcRoutine.Tourist ? 0.2f : 0f) + (Persona.Routine == NpcRoutine.Commuter ? -0.15f : 0f);
                if (!rng.Chance(stop)) return it;
            }
            var cat = LineCat.None;
            if (act == LifeAct.PhoneCall) cat = LineCat.PhoneCall;
            else if (act == LifeAct.Shiver || act == LifeAct.RubHands) cat = c.Weather == WeatherFeel.Wet ? LineCat.Rain : LineCat.Fog;
            else if (act == LifeAct.FanFace || act == LifeAct.WipeBrow) cat = LineCat.Heat;
            return Start(ref it, act, c, cat, false, needsStop ? 0.5f : 0f);
        }

        NpcIntent Start(ref NpcIntent it, LifeAct a, in NpcContext c, LineCat say, bool atPlayer, float hold)
        {
            if (a != LifeAct.None && !Motion10.Fits(a, c.Prop, false)) a = LifeAct.Shrug;
            if (a != LifeAct.None && !Motion10.Fits(a, c.Prop, false)) a = LifeAct.Nod;
            var info = Motion10.Info(a);
            float secs = a == LifeAct.None ? 0f : rng.Range(info.MinSeconds, info.MaxSeconds);
            if (c.Walking && info.Standing && hold <= 0f) hold = 0.4f;
            if (hold > 0f && info.Standing) hold = Math.Max(hold, secs + 0.4f);
            if (hold > 90f) hold = secs + 0.4f;
            it.Act = a; it.Seconds = secs; it.Say = say; it.AtPlayer = atPlayer;
            it.Hold = c.Walking || info.Standing ? hold : 0f;
            Current = a;
            actLeft = secs;
            if (it.Hold > 0f) holdLeft = it.Hold;
            return it;
        }

        NpcMood PickMood(in NpcContext c)
        {
            float cheer = 0.2f + Persona.Warmth * 0.4f + (c.Festival ? 0.35f : 0f) + (c.Weather == WeatherFeel.Mild ? 0.1f : 0f);
            float grump = 0.1f + Persona.Temper * 0.4f + (c.Weather == WeatherFeel.Wet ? 0.25f : 0f) + (c.Weather == WeatherFeel.Hot ? 0.1f : 0f);
            float anx = 0.05f + (1f - Persona.Boldness) * 0.3f;
            float tired = 0.08f + (1f - Persona.Energy) * 0.3f + (c.Hour < 6f || c.Hour > 23f ? 0.2f : 0f) + (c.Weather == WeatherFeel.Hot ? 0.2f : 0f);
            float neutral = 0.3f;
            float sum = cheer + grump + anx + tired + neutral, u = rng.F() * sum;
            if ((u -= cheer) < 0f) return NpcMood.Cheerful;
            if ((u -= grump) < 0f) return NpcMood.Grumpy;
            if ((u -= anx) < 0f) return NpcMood.Anxious;
            if ((u -= tired) < 0f) return NpcMood.Tired;
            return NpcMood.Neutral;
        }

        LifeAct PickSurprise(in NpcContext c, out LineCat say, out float hold, out float jog, out bool atPlayer)
        {
            say = LineCat.None; hold = 0f; jog = 0f; atPlayer = false;
            for (int tries = 0; tries < 6; tries++)
            {
                int k = rng.Below(7);
                switch (k)
                {
                    case 0:   // a sudden dance, no music needed
                    {
                        var d = (LifeAct)((int)LifeAct.DanceBounce + rng.Below(4));
                        if (!Motion10.Fits(d, c.Prop, false)) continue;
                        say = rng.Chance(0.5f) ? LineCat.Dance : LineCat.None; hold = 99f;
                        return d;
                    }
                    case 1:
                        if (!Motion10.Fits(LifeAct.DropAndPick, c.Prop, false)) continue;
                        hold = 99f; return LifeAct.DropAndPick;
                    case 2:
                        if (!c.Company || !Motion10.Fits(LifeAct.Argue, c.Prop, false)) continue;
                        say = LineCat.ArgueA; hold = 99f; return LifeAct.Argue;
                    case 3:
                        if (c.PlayerOnFoot || c.PlayerDistance > 30f || c.PlayerCarSpeed > 25f || !Motion10.Fits(LifeAct.FilmCar, c.Prop, false)) continue;
                        if (!c.PlayerCarFancy && !rng.Chance(0.3f)) continue;
                        say = c.PlayerCarFancy ? LineCat.CarAdmire : LineCat.None; hold = 99f; atPlayer = true;
                        return LifeAct.FilmCar;
                    case 4:
                        if (!c.Walking || Persona.Energy < 0.35f) continue;
                        jog = rng.Range(4f, 9f);
                        return LifeAct.CheckWatch;   // a glance at the time, then off at a jog
                    case 5:
                        say = rng.Chance(0.4f) ? LineCat.Greeting : LineCat.None;
                        return LifeAct.WaveFriend;
                    default:
                        if (!Motion10.Fits(LifeAct.PocketSearch, c.Prop, false)) continue;
                        hold = 99f; return LifeAct.PocketSearch;
                }
            }
            return LifeAct.None;
        }

        LifeAct Habit(in NpcContext c)
        {
            // Weather first when it bites.
            if (c.Weather == WeatherFeel.Cold && rng.Chance(0.45f)) return rng.Chance(0.6f) ? LifeAct.Shiver : LifeAct.RubHands;
            if (c.Weather == WeatherFeel.Hot && rng.Chance(0.45f)) return rng.Chance(0.6f) ? LifeAct.FanFace : LifeAct.WipeBrow;
            if (c.Weather == WeatherFeel.Wet && rng.Chance(0.25f)) return LifeAct.Shiver;
            if (Mood == NpcMood.Tired && rng.Chance(0.35f)) return rng.Chance(0.5f) ? LifeAct.Yawn : LifeAct.NeckRoll;
            if (Mood == NpcMood.Anxious && rng.Chance(0.35f)) return rng.Chance(0.5f) ? LifeAct.CheckWatch : LifeAct.LookBehind;
            if (Mood == NpcMood.Grumpy && rng.Chance(0.3f)) return rng.Chance(0.5f) ? LifeAct.HandsOnHips : LifeAct.TapFoot;
            if (Mood == NpcMood.Cheerful && rng.Chance(0.2f)) return rng.Chance(0.5f) ? LifeAct.WaveFriend : LifeAct.PhoneLaugh;
            if (c.Company && rng.Chance(0.3f)) { float u = rng.F(); return u < 0.4f ? LifeAct.Laugh : u < 0.65f ? LifeAct.Nod : u < 0.85f ? LifeAct.Shrug : LifeAct.Facepalm; }
            float r = rng.F();
            switch (Persona.Routine)
            {
                case NpcRoutine.Commuter: return r < 0.35f ? LifeAct.CheckWatch : r < 0.65f ? LifeAct.PhoneCall : r < 0.8f ? LifeAct.TapFoot : LifeAct.WeightShift;
                case NpcRoutine.Jogger: return r < 0.4f ? LifeAct.Stretch : r < 0.6f ? LifeAct.TieShoe : r < 0.8f ? LifeAct.CheckWatch : LifeAct.WipeBrow;
                case NpcRoutine.Shopper: return r < 0.3f ? LifeAct.PocketSearch : r < 0.55f ? LifeAct.PhoneCall : r < 0.75f ? LifeAct.LookBehind : LifeAct.WeightShift;
                case NpcRoutine.Tourist: return r < 0.35f ? LifeAct.Selfie : r < 0.55f ? LifeAct.Point : r < 0.75f ? LifeAct.ScratchHead : LifeAct.LookBehind;
                case NpcRoutine.NightOwl: return r < 0.3f ? LifeAct.PhoneLaugh : r < 0.5f ? LifeAct.DanceBounce : r < 0.7f ? LifeAct.Yawn : LifeAct.Laugh;
                case NpcRoutine.Worker: return r < 0.35f ? LifeAct.NeckRoll : r < 0.6f ? LifeAct.Stretch : r < 0.8f ? LifeAct.PhoneCall : LifeAct.HandsOnHips;
                default: return r < 0.25f ? LifeAct.WeightShift : r < 0.45f ? LifeAct.AdjustHat : r < 0.6f ? LifeAct.ScratchHead : r < 0.8f ? LifeAct.PhoneCall : LifeAct.WaveFriend;
            }
        }

        LifeAct AnyFitting(in NpcContext c)
        {
            for (int tries = 0; tries < 8; tries++)
            {
                var a = (LifeAct)(1 + rng.Below((int)LifeAct.TipSalute));
                var k = Motion10.Info(a).Kind;
                if (k == ActKind.Reaction || k == ActKind.Dance) continue;
                if (a == LifeAct.Argue && !c.Company) continue;
                if (a == LifeAct.FilmCar) continue;
                if (Motion10.Fits(a, c.Prop, false)) return a;
            }
            return LifeAct.None;
        }
    }
}
