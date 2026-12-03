using System;

namespace NeonCore
{
    /// <summary>
    /// Round 11 (phase 15): more of what Port Aurora's people say, written where a simulated 30 minutes of play
    /// (<see cref="ChatterSim11"/>) showed the same lines coming round too often, plus the night meet's crowd. Same rules
    /// as round 10: original, no slurs, nothing about anyone's body, race, religion, gender, disability or sexuality,
    /// nothing sexual, mild words at most, no real names or brands, everyone an adult. "tone|text" as in NpcLines.cs.
    /// </summary>
    public static partial class NpcLines
    {
        static readonly string[] None0 = new string[0];

        /// <summary>Lines appended to a round-10 category (same category, after its own lines).</summary>
        static string[] Extra(LineCat c)
        {
            switch (c)
            {
                case LineCat.CarFast: return CarFast11;
                case LineCat.CarAdmire: return CarAdmire11;
                case LineCat.CarBeatUp: return CarBeatUp11;
                case LineCat.CarBus: return CarBus11;
                case LineCat.CarTow: return CarTow11;
                case LineCat.CarScooter: return CarScooter11;
                case LineCat.CarVan: return CarVan11;
                case LineCat.CarPolice: return CarPolice11;
                case LineCat.CarBike: return CarBike11;
                case LineCat.NearMiss: return NearMiss11;
                case LineCat.Crash: return Crash11;
                case LineCat.Music: return Music11;
                case LineCat.Greeting: return Greeting11;
                case LineCat.Dance: return Dance11;
                case LineCat.Laugh: return Laugh11;
                case LineCat.Festival: return Festival11;
                case LineCat.Storm: return Storm11;
                case LineCat.CallbackCrash: return CallbackCrash11;
                case LineCat.CallbackNearMiss: return CallbackNearMiss11;
                case LineCat.CallbackStare: return CallbackStare11;
                case LineCat.CallbackOutfit: return CallbackOutfit11;
                case LineCat.CallbackAny: return CallbackAny11;
                case LineCat.ArgueA: return ArgueA11;
                case LineCat.ArgueB: return ArgueB11;
                default: return None0;
            }
        }

        /// <summary>Round 11 categories (after every round-10 one).</summary>
        static (LineCat, string[])[] Added() => new (LineCat, string[])[]
        {
            (LineCat.MeetCheer, MeetCheer), (LineCat.MeetRev, MeetRev),
        };

        static readonly string[] CarFast11 =
        {
            "g|Hey! This is a street, not a runway!",
            "s|I blinked and missed a whole car.",
            "d|Ah yes, the fast lane. Also known as the middle of everything.",
            "n|My shopping bag just tried to follow you.",
            "s|Was that a car, or did the wind get a job?",
            "g|Some of us are trying to cross here, chief!",
            "d|And there goes the quiet afternoon.",
            "m|Show-off. ...Do it again.",
            "s|That car left before it arrived.",
            "g|Speed bumps! We need speed bumps! Big ones!",
            "d|Somebody's running from a parking ticket.",
            "n|Where's the fire? Is there a fire? Should I run?",
        };

        static readonly string[] CarAdmire11 =
        {
            "w|Ooh. I'd pose next to that car and pretend it's mine.",
            "m|Nice wheels. Mine are on the bus.",
            "s|That car's prettier than my whole apartment.",
            "d|Someone saved up. Or someone didn't pay something back.",
            "w|Clean lines, good paint. Somebody loves that car.",
            "n|Can I touch it? I won't touch it. I want to touch it.",
        };

        static readonly string[] CarBeatUp11 =
        {
            "d|That car's had a long life and most of it was bad.",
            "s|Is the rust load-bearing?",
            "w|Keep going, little car. You've got this.",
            "g|One more pothole and that thing's a kit.",
        };

        static readonly string[] CarBus11 =
        {
            "g|That bus never stops for me either.",
            "s|Next stop: wherever this driver feels like!",
            "d|That's the fastest the Harbor Loop has ever run.",
            "n|Should I wave it down? Is that how this works now?",
        };

        static readonly string[] CarTow11 =
        {
            "d|A tow truck in a hurry. Somebody's day is about to end.",
            "s|Run, parked cars! Run!",
            "g|That truck took my cousin's car once. I hold grudges.",
            "n|Is that hook swinging? That hook is swinging.",
        };

        static readonly string[] CarScooter11 =
        {
            "s|Vroom! Very small vroom.",
            "d|Fastest scooter in Port Aurora. Low bar.",
            "w|Aw, look at it go! It's trying its best!",
            "g|Ring a bell or something! You're silent and terrifying!",
        };

        static readonly string[] CarVan11 =
        {
            "s|That van's got stories. None I want to hear.",
            "d|A van like that has seen a lot of furniture.",
            "g|Nothing in a van is urgent enough to drive like that.",
            "n|Why is the van slowing down? Why is the van looking at me?",
        };

        static readonly string[] CarPolice11 =
        {
            "n|Is it me? It's me, isn't it? I didn't do anything!",
            "d|Lights on, siren off. Somebody's having fun with public property.",
            "s|Arrest me, officer! I'm guilty of having a great day!",
            "g|You're not fooling anyone in that thing.",
        };

        static readonly string[] CarBike11 =
        {
            "s|Is it a bike or a very loud hornet?",
            "d|Two wheels, zero patience.",
            "n|Please don't wheelie near me. Please. Please don't.",
            "w|Ride safe, friend! The potholes here have teeth.",
        };

        static readonly string[] NearMiss11 =
        {
            "g|I have the right of way! It's painted on the ground!",
            "n|My knees just filed a complaint.",
            "s|Missed me! Do a lap and try again! ...No! Don't!",
            "g|Signal! Brake! Something! Anything!",
            "n|I'm going to need a minute, a sit-down and a soft drink.",
            "d|Cool. Cool cool cool. My life is fine. Everything is fine.",
            "g|You almost parked on me!",
            "s|I didn't know I could jump that high.",
            "m|Ha! Can't catch me! ...Please don't try again.",
            "n|That bumper was close enough to read my mind.",
            "g|The crosswalk has stripes so you can SEE it!",
            "d|Well, that's my adrenaline for the year.",
        };

        static readonly string[] Crash11 =
        {
            "n|That noise is going to be in my dreams.",
            "d|And the street went quiet. Never a good sign.",
            "s|That car just learned what a wall is.",
            "g|Somebody's not getting their deposit back.",
        };

        static readonly string[] Music11 =
        {
            "s|Is this the remix? It sounds like the remix.",
            "w|Leave it on! Leave it on!",
            "d|My neighbours are going to think I'm having fun. Rumours.",
            "m|I knew this song before it was cool. Last week.",
            "s|The bass is talking and my feet are listening.",
        };

        static readonly string[] Greeting11 =
        {
            "w|Morning! Or evening. I've lost track.",
            "s|Hi! Don't step on the cracks, the city's watching.",
            "w|Hey, friend. Looking sharp out here.",
            "d|Hello. That's all I've got.",
            "n|Hi. Sorry. Hi. I say sorry a lot. Hi.",
            "w|Good to see a face that isn't on a billboard.",
            "s|Hello, fellow walker of streets.",
            "m|Hey. I'm doing great, thanks for asking. You didn't ask. Still great.",
            "d|Nice weather for standing about, isn't it?",
            "w|Take it easy out there, chief.",
            "s|Oh hey, it's you. Or someone shaped very much like you.",
            "n|Hi! I'm not lost. I'm meeting someone. Who's late. Probably.",
        };

        static readonly string[] Dance11 =
        {
            "s|My moves are free of charge and of judgement.",
            "w|Dance like the bus is never coming. Because it isn't.",
            "m|Yes, I'm good. No, I won't teach you.",
            "d|This isn't dancing. This is how I wait now.",
        };

        static readonly string[] Laugh11 =
        {
            "s|Hahaha! Wait, what were we laughing at?",
            "w|Oh, that's going in my diary.",
            "s|Heh heh heh... HA!",
            "d|Ha. I'm laughing on the inside. And a bit on the outside.",
        };

        static readonly string[] Festival11 =
        {
            "s|I've had four lantern cakes. I'm made of lantern cake now.",
            "w|Look at the bay! It's all lit up like a birthday!",
            "d|Every year I say I'll skip the festival. Every year, here I am, holding a balloon.",
            "s|The drummer's out of time and nobody cares. Perfect festival.",
            "w|Best night of the year, hands down.",
            "g|Somebody stepped on my foot during the parade. Worth it.",
        };

        static readonly string[] Storm11 =
        {
            "n|I'm not scared of thunder. I'm just hugging this lamppost for fun.",
            "d|The sky's having a worse day than me. Finally.",
            "s|One more rumble and I'm moving in with the pier crabs.",
            "g|Great. Thunder. My umbrella's already in the bay.",
        };

        static readonly string[] CallbackCrash11 =
        {
            "d|You're the reason that lamppost leans now, aren't you?",
            "s|The bang earlier! Was that you? You've got 'bang' written all over you.",
            "g|My cousin's car alarm still hasn't stopped since your little show.",
            "w|Glad you're walking around after that crash. Walk slower than you drive, okay?",
        };

        static readonly string[] CallbackNearMiss11 =
        {
            "n|Oh no, it's the driver. Everybody step back from the kerb.",
            "g|I recognise that face. I recognise it from a windscreen.",
            "s|You again! I look both ways four times now because of you.",
            "d|You nearly clipped me earlier. Out of a car you seem almost harmless.",
        };

        static readonly string[] CallbackStare11 =
        {
            "g|Oh, it's the staring champion again. Blink, friend. Blink.",
            "s|My friend told me about you. You're famous for looking.",
            "d|You stared at someone on Ember Hill for five full seconds. Word gets around.",
            "n|Please don't do the staring thing. I heard about the staring thing.",
            "s|Look who it is! Literally. Look who it is.",
            "d|I heard there's someone going round making eye contact on purpose. Brave.",
            "w|No hard feelings about the staring. Just... maybe use your words next time.",
            "m|I bet you'll stare at me too. Go on. I'm worth it.",
        };

        static readonly string[] CallbackOutfit11 =
        {
            "s|You changed! I liked the last look, but this one's got range.",
            "w|Fresh fit! Somebody listened to the street.",
            "d|The outfit's different. The walk's the same. I respect the walk.",
            "m|New clothes, huh? I'll take the credit for that.",
        };

        static readonly string[] CallbackAny11 =
        {
            "d|You're becoming a local legend. Not a good one. But a legend.",
            "s|The whole block's talking about you. Mostly in whispers.",
            "n|You've had a busy day, haven't you? I can tell. The street can tell.",
            "w|Port Aurora's never boring with you around.",
        };

        static readonly string[] ArgueA11 =
        {
            "g|You told the waiter it was my birthday!",
            "d|The bay is basically a lake.",
            "g|You took the last umbrella.",
            "m|I'm the better driver.",
        };

        static readonly string[] ArgueB11 =
        {
            "s|Free cake is free cake!",
            "g|The bay has a tide! Lakes don't have tides!",
            "m|I took the BEST umbrella. Different thing.",
            "d|You've reversed into the same bin twice.",
        };

        static readonly string[] MeetCheer =
        {
            "s|GO GO GO!",
            "w|Clean launch! Did you see that launch?",
            "m|My money's on the loud one.",
            "s|Somebody hold my coffee, I'm too excited.",
            "w|They're off! Somebody tell my heart to calm down.",
            "d|And that's why I don't sit in the front row.",
            "s|Whoo! I felt that in my teeth!",
            "m|Called it. I always call it.",
            "w|Look at them go! Beautiful.",
            "n|Okay, I'm watching through my fingers.",
            "s|That's the best two seconds of my week!",
            "d|I came for the cars. I stayed for the cars.",
            "w|Go on, go on, GO ON!",
            "m|I've seen better starts. Not many. But some.",
            "s|My ears are ringing and I love it.",
            "g|Move your head, I'm filming!",
            "s|Tell me you got that on video!",
            "w|Lights out and gone. That never gets old.",
            "d|And now we wait for them to come back around.",
            "n|Is it supposed to smell like that? Exciting. Exciting smell.",
        };

        static readonly string[] MeetRev =
        {
            "s|Ooh, it's angry!",
            "w|Listen to that thing sing!",
            "m|That's not an engine, that's a statement.",
            "d|And the neighbours just woke up.",
            "s|Rev it again! For science!",
            "n|Why does it sound hungry?",
            "w|Okay, that one gave me goosebumps.",
            "g|Alright, alright, we heard you.",
            "s|My chest is buzzing. Is that the car or me?",
            "m|You can tell a lot about a person from their rev.",
            "d|Somebody is very proud of their first gear.",
            "s|BRAP BRAP! Sorry. I got carried away.",
            "w|That idle is pure music.",
            "n|Are they allowed to do that this close to me?",
            "s|That one sounds like a dragon clearing its throat.",
            "d|Lovely. Now say it slower.",
        };
    }
}
