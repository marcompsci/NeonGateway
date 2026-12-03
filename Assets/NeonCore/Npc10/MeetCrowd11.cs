namespace NeonCore
{
    /// <summary>What's happening at the night meet that the crowd reacts to.</summary>
    public enum MeetMoment : byte { Idle, Rev, Countdown, Go, Finish }

    /// <summary>One crowd member's reaction: an act from the life layer, after a short delay, maybe with a line.</summary>
    public struct MeetReaction
    {
        public LifeAct Act;
        public float Seconds, Delay;
        public LineCat Say;
        /// <summary>Filming (aimed at the cars; the phone comes out).</summary>
        public bool Film;
    }

    /// <summary>
    /// Round 11 (phase 14): the night meet's crowd. Between races people hang about - filming the parked cars, taking
    /// selfies, laughing at their phones, bouncing to the music. When an engine revs they point, gasp, nod, or pump a
    /// fist; during the countdown they film and wave; on GO they cheer (claps, fist pumps, a bounce, a whoop) and the
    /// keen ones film the launch; at the finish they clap. Who does what comes from each person's seeded traits
    /// (<see cref="NpcPersona"/>: bold and funny people cheer loudest, nosy ones film, shy ones nod and clap), with a
    /// staggered delay so the crowd ripples instead of moving as one. Deterministic, no allocation.
    /// </summary>
    public static class MeetCrowd11
    {
        /// <summary>Seconds between idle fidgets for one person (persona-scaled by the caller's rng).</summary>
        public const float IdleMin = 5f, IdleMax = 13f;

        public static MeetReaction React(in NpcPersona p, MeetMoment m, ref NpcRng rng)
        {
            var r = new MeetReaction();
            float u = rng.F();
            switch (m)
            {
                case MeetMoment.Go:
                    r.Delay = rng.Range(0f, 0.45f) + (1f - p.Energy) * 0.25f;
                    if (p.Nosiness > 0.55f && u < 0.45f) { r.Act = LifeAct.FilmCar; r.Film = true; }
                    else if (p.Boldness + p.Humour > 1.1f && u < 0.6f) r.Act = rng.Chance(0.6f) ? LifeAct.FistPump : LifeAct.DanceBounce;
                    else if (u < 0.7f) r.Act = LifeAct.Clap;
                    else if (u < 0.85f) r.Act = LifeAct.FistPump;
                    else r.Act = LifeAct.Point;
                    r.Seconds = r.Film ? rng.Range(4f, 7f) : rng.Range(1.6f, 3f);
                    if (rng.Chance(0.25f + p.Boldness * 0.2f)) r.Say = LineCat.MeetCheer;
                    break;
                case MeetMoment.Rev:
                    r.Delay = rng.Range(0.1f, 0.6f);
                    if (p.Boldness < 0.3f && u < 0.4f) r.Act = LifeAct.Gasp;
                    else if (u < 0.3f) r.Act = LifeAct.Point;
                    else if (u < 0.55f) r.Act = LifeAct.FistPump;
                    else if (u < 0.75f) r.Act = LifeAct.Nod;
                    else if (p.Humour > 0.6f) r.Act = LifeAct.Laugh;
                    else r.Act = LifeAct.ThumbsUp;
                    r.Seconds = rng.Range(1.2f, 2.2f);
                    if (rng.Chance(0.15f + p.Humour * 0.15f)) r.Say = LineCat.MeetRev;
                    break;
                case MeetMoment.Countdown:
                    r.Delay = rng.Range(0f, 1.2f);
                    if (p.Nosiness > 0.45f && u < 0.6f) { r.Act = LifeAct.FilmCar; r.Film = true; r.Seconds = rng.Range(5f, 8f); }
                    else if (u < 0.5f) { r.Act = LifeAct.WaveFriend; r.Seconds = rng.Range(1.4f, 2.2f); }
                    else { r.Act = LifeAct.Clap; r.Seconds = rng.Range(1.2f, 2f); }
                    break;
                case MeetMoment.Finish:
                    r.Delay = rng.Range(0f, 0.8f);
                    r.Act = u < 0.55f ? LifeAct.Clap : u < 0.8f ? LifeAct.FistPump : LifeAct.ThumbsUp;
                    r.Seconds = rng.Range(1.5f, 2.6f);
                    if (rng.Chance(0.15f)) r.Say = LineCat.MeetCheer;
                    break;
                default:
                    // Hanging about between races.
                    r.Delay = 0f;
                    if (p.Nosiness > 0.5f && u < 0.3f) { r.Act = LifeAct.FilmCar; r.Film = true; }
                    else if (u < 0.45f) r.Act = p.Vanity > 0.5f ? LifeAct.Selfie : LifeAct.PhoneLaugh;
                    else if (u < 0.6f) r.Act = p.Humour + p.Energy > 1f ? LifeAct.DanceBounce : LifeAct.Nod;
                    else if (u < 0.75f) r.Act = LifeAct.Laugh;
                    else if (u < 0.88f) r.Act = LifeAct.Point;
                    else r.Act = LifeAct.WeightShift;
                    var info = Motion10.Info(r.Act);
                    r.Seconds = rng.Range(info.MinSeconds, info.MaxSeconds);
                    break;
            }
            return r;
        }
    }
}
