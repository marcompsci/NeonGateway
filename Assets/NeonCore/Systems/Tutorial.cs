namespace NeonCore
{
    /// <summary>
    /// The first-launch tutorial (Unity): five short prompts, each finished by doing it. Pure rules so the
    /// game and the tests agree on what counts.
    /// </summary>
    public static class Tutorial
    {
        public enum Step { Drive, Brake, GetOut, GetIn, TakeJob }
        public const int StepCount = 5;

        public static readonly string[] Prompts =
        {
            "Push the stick where you want to drive. Take her down the road.",
            "Hold BRAKE to slow down. Hold it when stopped to reverse.",
            "Stop, then tap EXIT to get out and walk.",
            "Walk up to a car and tap ENTER. Yours, or anyone's (that's a theft: cops notice).",
            "Open the phone (top right) and take a job from JOBS.",
        };

        /// <summary>What the game saw this frame.</summary>
        public struct Snapshot
        {
            /// <summary>Points driven since the step began.</summary>
            public double Driven;
            public bool Braking;
            public double Speed;
            public bool OnFoot;
            public bool JobActive;
        }

        /// <summary>True when `step` is done.</summary>
        public static bool Done(int step, Snapshot s)
        {
            switch ((Step)step)
            {
                case Step.Drive: return !s.OnFoot && s.Driven > 30 * 12.8;
                case Step.Brake: return !s.OnFoot && s.Braking && s.Speed < 40;
                case Step.GetOut: return s.OnFoot;
                case Step.GetIn: return !s.OnFoot;
                case Step.TakeJob: return s.JobActive;
                default: return true;
            }
        }

        public static string Prompt(int step) => step >= 0 && step < StepCount ? Prompts[step] : "";
    }
}
