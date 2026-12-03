namespace NeonCore
{
    /// <summary>
    /// Round 11 (phase 15): more robbery lines, written where a simulated 30 minutes of a busy player's hold-ups and
    /// carjacks (<see cref="ChatterSim11"/>) showed the same lines coming round most often, plus the end of the
    /// locked-doors stand-off. Same rules as round 10: original, short, funny-but-aggressive, no slurs or stereotypes,
    /// mild words at most, products are only ever "packages", everyone an adult.
    /// </summary>
    public static partial class RobberyLines
    {
        static void More11()
        {
            Put(RobLine.CarLockGone,
                "Green light! Bye forever!",
                "Light's changed. Enjoy the sidewalk!",
                "Saved by the signal! Ha!",
                "That's green, genius. Later!",
                "Traffic waits for no thief!",
                "Look at that, my light. Toodles!",
                "And I'm gone. Tell the window I said sorry.",
                "Green means go. Go means away from you!");

            Add(RobLine.CashComply,
                "Take it. I'm going to tell my plants about you.",
                "Fine. That was my 'treat myself' fund. Treat yourself, I guess.",
                "Here. Count it. Slowly. Think about your choices.",
                "There you go. Hope it's enough to buy some decency.",
                "Take it. I've been robbed by better. Not today, but in general.");
            Add(RobLine.AfterCash,
                "I'm telling the whole bus about you!",
                "That was my lucky twenty! Enjoy the bad luck!",
                "I hope your socks fall down inside your shoes!",
                "Enjoy it! It's got gum on it!",
                "May your coffee always be lukewarm!",
                "I'm drawing a picture of you for the police! A mean one!");
            Add(RobLine.AfterComplaint,
                "Excuse me, lamppost? You saw nothing? Typical.",
                "Hey, bench. Did you see that? Of course you didn't.",
                "I'm writing a strongly worded letter to the whole street.",
                "Can somebody hold me? Not you, seagull.",
                "Great. Now I have to walk home AND be sad.");
            Add(RobLine.AfterCar,
                "That car pulls left! Good luck, thief!",
                "The radio only gets one station! It's TALK RADIO!",
                "There's a smell in the back I never found! It's yours now!",
                "Wave to my dashboard bobblehead! He's judging you!");
            Add(RobLine.CarChase,
                "I've got cardio and a grudge!",
                "You can't outrun my anger! You can outrun ME, but not the anger!",
                "Pull over! I just want to talk! And yell!",
                "That's my favourite parking space you're leaving!");
            Add(RobLine.CarFold,
                "Okay! Okay! It's yours! Mind the cup holder!",
                "Take it! It needs an oil change anyway!",
                "Fine! It's leased! It's THEIR problem now!",
                "Out! I'm out! Don't adjust my mirrors!");
            Add(RobLine.Film,
                "Hold still, robber, you're blurry.",
                "Getting this in slow motion. For the drama.",
                "This is better than anything on my phone today.",
                "Oh, you're going viral. Not in a good way.",
                "Vertical or horizontal? Doesn't matter, you're busted.",
                "Narrating this for the people at home: rude.");
            Add(RobLine.Intervene,
                "Hey! Step away! I'm trained! In something!",
                "Leave them be! I've got a whistle and I WILL use it!",
                "Back off! I'm counting to three! I'm good at counting!",
                "Not in front of me, you don't! Shoo!",
                "Hey! That's my neighbour! I think! Leave them alone!");
            Add(RobLine.InterveneBackOff,
                "Never mind! I'm a talker, not a hero!",
                "Okay! New plan! I go home!",
                "I didn't see anything! My eyes were shut the whole time! Bye!",
                "On second thought, good luck, friend!");
        }
    }
}
