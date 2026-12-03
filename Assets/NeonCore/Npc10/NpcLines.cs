using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a line is about (the Unity side picks a category from what's happening).</summary>
    public enum LineCat : byte
    {
        None, Ambient, PhoneCall, Fog, Heat, Rain, Storm, Night, Morning, City,
        CarFast, CarAdmire, CarBeatUp, CarBus, CarTow, CarScooter, CarVan, CarPolice, CarBike,
        NearMiss, Crash, Music, Greeting, Dance, Laugh, Festival,
        StareGlance, StareAsk, StareAnnoyed, StareFlustered, StareFlattered, StareCreeped, StareWalkOff, StareBack, StareLaugh,
        CallbackCrash, CallbackNearMiss, CallbackStare, CallbackOutfit, CallbackAny,
        ArgueA, ArgueB,
        // Round 11: the night meet's crowd (a race starting, an engine revving).
        MeetCheer, MeetRev,
    }

    /// <summary>How a line lands: personality decides which tones someone reaches for.</summary>
    public enum NpcTone : byte { Warm, Dry, Grumpy, Silly, Nervous, Smug }

    public readonly struct NpcLine
    {
        public readonly string Text;
        public readonly LineCat Cat;
        public readonly NpcTone Tone;
        public NpcLine(string text, LineCat cat, NpcTone tone) { Text = text; Cat = cat; Tone = tone; }
    }

    /// <summary>
    /// Round 10 (phase 3): everything Port Aurora's people say out loud. All original; places are the game's own
    /// (Ember Hill, Sundial Pier, the Satellite Diner, the Harborline, the Tidewire...). Rules kept: no slurs, nothing
    /// about anyone's body, race, religion, gender, disability or sexuality, nothing sexual, mild words at most,
    /// nobody is addressed by gender ("pal", "friend", "chief" only). Each entry is "tone|text": w warm, d dry,
    /// g grumpy, s silly, n nervous, m smug. ArgueA[i] is answered by ArgueB[i].
    /// </summary>
    public static partial class NpcLines
    {
        static readonly string[] Ambient =
        {
            "d|I told my landlord the leak is a feature. He raised the rent.",
            "s|My horoscope said 'avoid big decisions.' So I had cereal for dinner. Nailed it.",
            "g|I'm not saying the bus is late. I'm saying I've aged.",
            "d|I've been 'five minutes away' for forty minutes. Spiritually, I'm there.",
            "s|My plant died. I watered it, I talked to it. I think it heard what I said about it.",
            "d|I have a gym membership. It's more of a donation.",
            "g|Every time I parallel park, a small crowd gathers. Not to help.",
            "s|I tried meditating. Got bored. Meditated about being bored.",
            "n|My smart fridge sends me notifications. It's judging me. I can feel it.",
            "m|I'm not lost. I'm exploring with commitment.",
            "d|My cousin says he's 'in crypto.' He means he found a new way to lose money.",
            "s|I tipped the street performer. He was just standing still. He was very good at it.",
            "w|I walked past this mural every day for a year. Today I noticed it's a cat. Big day.",
            "g|If one more seagull laughs at me, I'm moving inland.",
            "n|I don't trust anybody who walks faster than me. Where are you going? What do you know?",
            "d|My therapist says I deflect with humour. Anyway, how about this weather.",
            "g|Rent's so high my apartment has its own toll booth.",
            "s|I just watched a pigeon get on the bus. Pretty sure it paid less than me.",
            "d|Ever notice 'no rush' always means rush?",
            "g|My boss said 'circle back' four times today. We're a carousel now.",
            "d|My phone's at three percent and so am I.",
            "n|I texted 'k' and now we're not speaking.",
            "g|They put a juice bar where the bakery was. I miss carbohydrates.",
            "s|If you see my motivation, tell it I'm by the fountain.",
            "d|Groceries cost more than my first car. My first car cost a sandwich.",
            "s|My neighbour's dog barks in code. I cracked it. It's mostly complaints.",
            "d|I bought a standing desk. Now I sit next to it.",
            "d|I'm on a budget. The budget is 'no.'",
            "m|I'm saving for a house. I've got the doormat. Phase one complete.",
            "s|I said I'd be there at eight. I never said which eight.",
            "g|Every street in this city is uphill. Both ways. I've checked.",
            "w|Sometimes I wave back at people who were waving at someone else. I commit to it.",
            "g|My alarm went off and I took it personally.",
            "d|Nobody tells you being a grown-up is mostly emails.",
            "s|I put my keys somewhere safe. They're very safe. From me, specifically.",
            "d|My diet starts tomorrow. It's been starting tomorrow since spring.",
            "m|I'm not arguing. I'm explaining why I'm right. Loudly.",
            "g|Somebody took my parking spot. I don't have a car. Still upset.",
            "s|I've got two moods: hungry, and about to be hungry.",
            "g|A seagull on Sundial Pier took my fries and made eye contact the whole time.",
            "m|I stand here so the street knows I'm watching it.",
            "d|I asked a guy for directions and he pointed at the sky. Technically not wrong.",
            "g|My watch told me to stand up. I was standing. It wants more from me.",
            "n|I don't jog. If you ever see me running, run too.",
            "d|I keep my receipts so I can feel bad later. On a schedule.",
            "s|My mom texts like she's defusing a bomb. 'CALL. ME. NOW.' It's about soup.",
            "d|I joined a book club. I go for the snacks. The book is a coaster.",
            "n|I tried to cancel a subscription and it asked if I was sure four times. Now I'm not sure of anything.",
            "w|I love this city. It's like a big friend who keeps borrowing money.",
            "s|I'm one bad haircut away from starting a band.",
            "s|My fortune cookie just said 'yes.' Yes to what? I've been saying yes to everything all day.",
            "d|If a meeting could've been an email, my week could've been a nap.",
            "m|I'm fluent in two languages. Sarcasm and snacks.",
            "n|I never know what to do with my hands. Like now. Look at them. Doing this.",
            "d|Why does every sandwich place have a name like a jazz album?",
            "g|My car's been in the shop longer than it's been in my life.",
            "m|I wear sunglasses in the fog so the fog knows I'm not intimidated.",
            "d|This is my thinking spot. I don't think here. But it's my spot.",
            "w|The cook at the Satellite Diner remembers my order. I've never felt so seen. Or so predictable.",
            "s|I almost went to the gym today. Got as far as the shoes. Big step.",
            "w|I've got a plan. It's mostly snacks and hope, but it's a plan.",
            "s|Do you think pigeons know they live in a city? Do I?",
            "d|I wrote a to-do list. Then I did a completely different list.",
            "g|My GPS said 'recalculating' in a very disappointed voice.",
            "g|That car alarm's been going since breakfast. It's a lifestyle now.",
            "m|I'm not nosy. I'm a journalist with no editor.",
            "s|I went to the beach to relax and a crab challenged me to a fight.",
            "d|If I had a dollar for every time I said 'I'm fine,' I'd actually be fine.",
            "w|Some days my shoelaces are the most reliable thing I own.",
            "n|Another phone repair shop opened. That's six on this block. Who is dropping all these phones?",
            "g|My landlord fixed the heater. Now it only works in summer.",
            "d|I've got the energy of a phone at eleven percent.",
            "s|If you hear a scream, it's just me checking my bank balance.",
            "s|I learned to juggle last week. This week I learned it costs three plates.",
            "g|The fortune teller on Neon Row charged me forty bucks to tell me I'd lose forty bucks. She was right.",
            "n|Every time I buy fancy cheese I panic and eat it standing up.",
            "s|My hobbies are walking and then stopping. Watch. Stopping. Very good at it.",
            "d|I microwaved my coffee three times today. It's not coffee anymore. It's a decision.",
            "w|A stranger complimented my laugh once. I've been laughing at nothing ever since.",
            "s|I'm not procrastinating. I'm giving my future self something to do.",
            "g|The self-checkout told me there's an unexpected item in the bagging area. It's my disappointment.",
            "d|I said 'you too' to a waiter who told me to enjoy my meal. I'm still recovering.",
            "s|Somebody on Brisa Boulevard is selling hats for dogs. I don't have a dog. I'm thinking about it.",
            "m|I have excellent taste. It's just very expensive and I'm broke.",
            "n|I locked myself out twice this week. My door and I are not on speaking terms.",
            "w|My grandpa says the city used to be quieter. Then he turns his radio up to forty.",
            "d|Life hack: if you walk fast enough, nobody asks you to help them move.",
        };

        static readonly string[] PhoneCall =
        {
            "s|No, YOU hang up. ...No, you. ...Hello? He hung up.",
            "d|Mom, I'm eating vegetables. ...Fries are vegetables, Mom.",
            "d|Yeah, I'm on my way. ...I'm putting shoes on. That counts as on my way.",
            "g|Can you hear me now? ...How about now? ...I'm just going to yell.",
            "n|Tell him I said hi. ...No, a normal hi. Not THAT hi.",
            "d|I'm not saying it's your fault. I'm saying it's your fault, quietly.",
            "n|Wait, who's 'we'? I thought I was 'we.'",
            "s|What do you mean the cat ordered it? The cat doesn't have my card. ...Does the cat have my card?",
            "n|Put me on speaker. ...Hi, everyone. ...Why is everyone there?",
            "m|Fine, I'll bring the dip. Do NOT tell anyone I brought the dip. I want it to be a mystery.",
            "d|Uh-huh. ...Uh-huh. ...I stopped listening a while ago, but uh-huh.",
            "d|No, I'm outside. I'm being outside on purpose.",
            "n|Hello, bank? No, I did not buy forty pizzas. ...I bought thirty-nine.",
            "n|You're breaking up. ...The call! The call's breaking up. We're fine. Are we fine?",
            "w|Grandma, you don't have to say 'over' when you're done talking. ...Okay. Over.",
            "m|It's not a scheme. It's a side hustle with ambitions.",
            "n|Yes, I fed the fish. ...Define 'fed.'",
            "s|Where am I? Hold on, I'll ask the street. ...It says 'one way.'",
            "s|I left the oven on? I don't own an oven.",
            "g|I can't talk right now. ...I know I'm talking. That's the problem.",
            "m|Did you read my text? The long one? Read it again, with feeling.",
            "g|The address says 'the blue house.' They're ALL blue, Kevin.",
            "n|Sorry, my phone changed 'love you' to 'leave you.' Big difference. Huge difference.",
            "m|The meeting went great. I said 'synergy' twice and nobody stopped me.",
            "s|If he calls again, tell him I moved to the Ember Desert. With a camel. Named Kevin.",
            "d|No, I didn't forget your birthday. I'm celebrating it in my heart. Late.",
            "s|You're on speaker. ...So is the whole bus. Say hi to the bus.",
            "g|I'm not mad. This is my normal voice. My normal voice is mad.",
        };

        static readonly string[] Fog =
        {
            "s|This fog is so thick I just apologised to a lamppost.",
            "m|Can't see a thing. Love it. Nobody can see what I'm wearing either.",
            "d|The fog rolled in like it pays rent here.",
            "s|I waved at someone through the fog. It was a mailbox. It didn't wave back. Rude mailbox.",
            "g|Marine fog again. My hair gave up and went home without me.",
            "n|I can't see the Glow Tower. Did they finally turn it off? Is it gone? Are we gone?",
            "s|Fog this thick, the seagulls are walking.",
            "d|I followed some tail-lights for ten minutes. The car was parked.",
            "s|The fog got into my coffee. It's a fog latte now.",
            "g|Somewhere behind this fog is the view I pay extra rent for.",
            "g|It's like walking around inside a cloud that doesn't like me.",
            "d|I'm shivering. Partly the cold. Mostly disappointment.",
            "s|My glasses fogged up in the fog. Double fog. Fog squared.",
            "d|Even my shadow stayed home today.",
            "g|If this fog gets any thicker I'm charging it rent.",
            "w|Fog days are the best days to wear the big jacket. I own one big jacket. Today's its day.",
        };

        static readonly string[] Heat =
        {
            "s|It's so hot the pavement's asking for sunscreen.",
            "m|I'm not sweating, I'm glistening with regret.",
            "g|My iced coffee is just coffee now. It lasted one block.",
            "d|Heatwave in Port Aurora. The fog must be on vacation.",
            "s|I opened my car door and it breathed on me.",
            "d|It's so hot the seagulls are standing in the shade. Smart birds.",
            "g|I'd do anything for a cloud. Any cloud. Even a small rude one.",
            "n|My phone overheated. Then I overheated looking at the warning.",
            "g|This heat is personal. It's following me around.",
            "s|I put my hand on a bench and the bench won.",
            "d|I've been moving from shade to shade like a nervous lizard all day.",
            "g|Who set the city to 'broil'?",
            "s|My sunglasses are sweating. I didn't know they could do that.",
            "w|I complain about the fog all year. I'd like to formally apologise to the fog.",
            "d|Even the ice cream truck looks tired.",
        };

        static readonly string[] Rain =
        {
            "g|The rain's coming in sideways. Like it's looking for me specifically.",
            "s|My umbrella flipped inside out and flew to Ember Hill. It's free now.",
            "m|I'm not wet. I'm fully committed.",
            "g|Rain. On my day off. Classic.",
            "d|These shoes were waterproof. Were.",
            "s|Every puddle in this city is secretly a lake.",
            "n|A car splashed me and I said 'thank you.' Why did I say thank you?",
            "d|I can hear my socks.",
            "w|Rain makes the neon look amazing. My hair, less so.",
            "s|I've got a puddle in my left shoe with its own little ecosystem.",
            "d|Should've worn the boots. The boots knew.",
            "g|Great. The drains are singing again.",
        };

        static readonly string[] Storm =
        {
            "s|That thunder sounded like the sky dropped its keys.",
            "n|Lightning! Everybody act natural.",
            "d|I don't mind storms. I mind storms that know where I live.",
            "g|If the power goes out I'm blaming the Glow Tower. It's been asking for it.",
            "g|The thunder made me drop my sandwich. Now THAT is a tragedy.",
            "d|Thunderstorm, Thursday, and no coat. Story of my life.",
            "s|Nature's revving the engine tonight.",
            "n|Every flash, I check my phone like someone took a picture of me.",
        };

        static readonly string[] Night =
        {
            "w|Port Aurora at night. Every sign is shouting and I love it.",
            "w|It's late, I'm hungry, and the Satellite Diner never closes. That's love.",
            "s|Night shift brain: everything's funny and nothing's finished.",
            "m|The city's prettier at night. So am I. Lighting is everything.",
            "d|Is it late or early? I genuinely can't tell anymore.",
            "d|Neon Row's buzzing tonight. Literally. One of the signs is broken.",
            "d|Nothing good happens after two in the morning, except the diner's pancakes.",
            "s|My bedtime was three hours ago. I'm freelancing now.",
            "d|Moon's out. Rent's due. Life goes on.",
            "s|Breeze off the bay. Smells like salt and bad decisions.",
        };

        static readonly string[] Morning =
        {
            "g|Morning. Allegedly.",
            "g|I haven't had coffee yet, so please use short words.",
            "d|The early bird gets the worm. I don't want the worm.",
            "g|The sun's up. Why? Who asked it?",
            "m|I'm a morning person, as long as the morning starts at noon.",
            "d|Too early for small talk. Too late to go back to bed.",
            "s|My eyes are open, but my brain is still loading.",
            "w|Morning commute. Twenty minutes of everyone avoiding eye contact. Beautiful.",
        };

        static readonly string[] City =
        {
            "s|Another juice place on Brisa Boulevard. We're going to run out of fruit.",
            "d|I tried to climb Ember Hill once. The hill won.",
            "d|The Sundial Wheel is just a slow way to see the fog from higher up.",
            "g|The Tidewire says traffic's 'moderate.' The Tidewire doesn't drive.",
            "s|I got lost in The Alleys once. Came out with a new friend and one less shoe.",
            "n|The Harborline is the only road where the cars go fast and the people go 'nope.'",
            "g|Lucero Taqueria changed the salsa and the whole block noticed.",
            "s|Paloma Canyon Road has more curves than my career.",
            "d|Everyone in Aurora Plaza looks like they're waiting for a sequel.",
            "w|Ever been up to Lantern Heights? Great view. Terrible stairs. Worth it. Barely.",
            "g|The Pixel Pier Arcade ate my last token and looked proud of itself.",
            "m|Customs Yard at night. Cranes and attitude.",
            "s|I asked for a table at the Satellite Diner. I got a stool and a story.",
            "n|The night market's back. My wallet's already nervous.",
            "w|Tidelight Festival's coming up. I'm emotionally ready. Financially, no.",
            "d|East Harbor smells like fish and opportunity. Mostly fish.",
            "g|Gullway surge pricing again. I'll walk. Uphill. With pride.",
            "s|Loom & Lantern has a sale on. I'm going to buy a hat I'll never wear.",
            "w|The view from the Dawnline bridge never gets old. The traffic on it, though.",
            "d|Someone painted a neon tag on the bakery. It's actually good. Don't tell the bakery.",
            "s|The Sundial Pier seagulls have a union now. I'm sure of it.",
            "g|My rent went up because 'the area's improving.' We got a second phone shop.",
            "d|They're filming something on Harbor Avenue. I've been an extra in my own commute.",
            "s|Want a quiet beach? Not Sundial Beach. Want a loud one? Perfect.",
            "w|Mirrormere's so pretty it makes me want to start a journal. I won't. But I want to.",
            "n|The helicopter's out again. Somebody's having a worse day than me.",
            "d|My uncle says you can see the Glow Tower from space. My uncle has never been to space.",
            "s|Brisa Boulevard on a Friday is a parade where nobody knows the route.",
            "w|The Harbor Loop bus driver knows everyone's business. He's basically the mayor.",
            "m|Port Aurora. The coffee's strong and parking is a myth.",
            "d|The Tidewire ran a story about a pothole. The pothole had a better week than me.",
            "s|There's a guy on Wick Street who sells umbrellas when it rains and sunglasses when it doesn't. Genius.",
        };

        static readonly string[] CarFast =
        {
            "g|Easy! The road's not going anywhere!",
            "s|Whoa! Was that a car or a rumour?",
            "d|Somebody's late for something important. Like a crime.",
            "s|Slow down! You'll miss the scenery! The scenery is us!",
            "s|That car went by so fast my hat's still deciding what happened.",
            "g|The speed limit's a suggestion now? Somebody tell the signs.",
            "d|I've seen slower lightning.",
            "n|I felt that one in my teeth.",
            "n|Did anyone get the plate? Did anyone get the CAR?",
            "d|There goes somebody's insurance.",
            "d|Must be nice to have somewhere to be that badly.",
            "s|My hair moved. I didn't tell it to move.",
            "g|That's how you lose a muffler, friend!",
            "m|Was that legal? No. Was it cool? ...Okay. A little.",
            "g|You dropped your patience back there!",
            "g|Brakes! They come with the car!",
            "n|That car just aged me a year.",
            "d|Somebody's in a real hurry to get towed.",
            "s|That driver owes the wind an apology.",
            "d|Zoom. Wow. Okay. Zoom.",
        };

        static readonly string[] CarAdmire =
        {
            "w|Now THAT is a car. I'd trade my car for it. And my couch. And my cousin's couch.",
            "s|That paint job is louder than my whole family.",
            "d|Look at the shine on that. I can see my regrets in it.",
            "d|Nice ride. Does it come with the money to afford it?",
            "s|I bet it smells like new money in there. Nervous new money.",
            "g|My car has a tape deck and a family of spiders. Yours looks nice.",
            "n|Is that the kind where the doors go up? Please say the doors go up.",
            "d|That's not a car. That's a decision.",
            "n|Careful. A car that pretty attracts paperwork.",
            "w|I'd wash that car for free. Just to be near it.",
            "s|That thing has more horsepower than my whole street.",
            "m|Okay, show-off. Tasteful show-off.",
        };

        static readonly string[] CarBeatUp =
        {
            "s|Is it supposed to make that noise? It sounds like it's apologising.",
            "d|That car's held together by tape and optimism.",
            "s|Your bumper's waving at me.",
            "g|I've seen nicer cars at the bottom of the bay.",
            "d|That dent has a dent.",
            "s|Did you drive here, or lose a fight with a wall?",
            "n|Is that smoke a feature?",
            "w|That car's been through things. I can tell. I've been through things too.",
            "s|Your mirror's hanging on by a thread and a dream.",
            "w|Respect. That car refuses to die.",
            "d|That car's running on spite and nothing else.",
            "g|Your car sounds like my knees on the stairs.",
        };

        static readonly string[] CarBus =
        {
            "n|Did you just... steal a bus? Can I get on?",
            "g|Is this the Harbor Loop? You missed my stop by about a mile.",
            "s|A bus doing donuts. I've seen everything now. I can go home.",
            "d|Bus is early for once. Because it's stolen.",
        };

        static readonly string[] CarTow =
        {
            "s|A tow truck going that fast? Somebody's car is about to have a very surprising day.",
            "d|Tow truck with places to be. That's never good news for someone.",
            "n|Please don't tow my car. I don't have a car. Please don't tow my bench.",
        };

        static readonly string[] CarScooter =
        {
            "s|Scooter at full throttle. Terrifying for absolutely nobody.",
            "d|That's the angriest scooter I've ever seen.",
            "g|Is that a delivery? Where's my food? I ordered an hour ago!",
            "s|Beep beep, little scooter. Beep beep.",
        };

        static readonly string[] CarVan =
        {
            "d|Nice van. Very 'I know a guy.'",
            "n|A van that fast? Either somebody's late or somebody's moving out in a hurry.",
            "s|That van's got the energy of an uncle on a mission.",
        };

        static readonly string[] CarPolice =
        {
            "n|Officer? ...You're not an officer, are you.",
            "s|Since when do the cops play music that loud?",
            "d|That cop just waved at me. That cop is not a cop.",
            "g|Great. Now even the police are driving like that.",
        };

        static readonly string[] CarBike =
        {
            "w|Helmet! Wear a helmet! ...I sound like my mother.",
            "g|Bikes that loud should come with an apology.",
            "m|A wheelie, here? Bold. Probably stupid. But bold.",
            "s|That bike sounds like an angry bee with a mortgage.",
        };

        static readonly string[] NearMiss =
        {
            "g|HEY! I'm walking here! I'm walking ALL over here!",
            "s|I just saw my whole life flash by. It was mostly naps.",
            "n|You missed me! On purpose, I hope!",
            "n|Okay. That's my heart rate for the whole week.",
            "g|Are you trying to give me a new haircut?",
            "g|Watch it! I just bought these shoes!",
            "s|My life flashed before my eyes and it was buffering.",
            "n|Two inches! That was two inches! I measured!",
            "g|Do I look like a traffic cone to you?",
            "n|I need to sit down. I need to sit down somewhere far away from you.",
            "g|The sidewalk is for walking, not for your car's hobbies!",
            "m|Not today! Not today, car!",
            "n|I felt the wind of that one in my soul.",
            "d|Wow. Okay. Cool. I'll just die some other time then.",
            "s|That was close enough to count as a hug.",
            "n|My coffee! You made me spill my... no, it's fine. It's everywhere. But it's fine.",
            "g|I'm calling my mom. I'm calling YOUR mom.",
            "g|You nearly turned me into a hood ornament!",
            "d|Nearly hit by a bus, a bike and a scooter today. You're my favourite so far.",
            "s|Nope. That's it. I'm moving to the Ember Desert. No cars. Just sand. Sand doesn't drive.",
            "g|Did you learn to drive on a pinball machine?",
            "g|Use your eyes! The round things! On your face!",
            "d|Thanks for the cardio.",
            "w|Somebody give that driver a map and a hug.",
            "m|You're lucky I'm fast. I'm not fast. You're just lucky.",
            "n|One more step and I'd be on the front page of the Tidewire.",
            "n|I yield! I yield! Everybody yield!",
            "s|That's it. From now on I'm walking on the roofs.",
            "n|Did my soul leave? Can somebody check if my soul left?",
            "d|I've been nearly run over in nicer cars than that.",
        };

        static readonly string[] Crash =
        {
            "d|Ooh. That'll buff out. ...That will not buff out.",
            "n|Everybody okay? The car's not okay. The car's having a moment.",
            "s|I heard that one in my fillings.",
            "d|And that's why we keep our eyes on the road. Or whatever that was.",
            "n|Somebody call somebody!",
            "d|Ten points for style. Zero for steering.",
            "s|Is that wall okay? That wall looks shaken.",
            "d|I'm no mechanic, but I think it's supposed to be car-shaped.",
            "s|Did that lamppost jump out at you? They do that.",
            "d|Oof. Insurance is going to have questions.",
            "m|I'm filming this. For science.",
            "s|That car folded like my willpower at a bakery.",
            "d|Wow. Somebody parked HARD.",
            "s|I've seen that move at the demolition derby. On purpose, though.",
            "w|The hydrant didn't deserve that.",
            "m|Is it bad that I'm a little impressed?",
            "d|Physics, one. Driver, zero.",
            "s|That's the loudest 'oops' I've ever heard.",
        };

        static readonly string[] Music =
        {
            "s|Ooh, turn it up! ...Not THAT up!",
            "d|Is that your music? I don't hate it. I'm upset that I don't hate it.",
            "w|This is my song! I don't know it, but it's my song now.",
            "s|Can't stop. Won't stop. Might pull something.",
            "s|My feet are doing this on their own. I'm just along for the ride.",
            "w|Nice track. Mind if I dance badly at you?",
            "m|Okay, I'm dancing, but ironically. Mostly ironically.",
            "s|Your speakers are rattling my teeth. In a good way.",
            "m|Somebody's got taste. Loud taste.",
            "d|I'm adding this to my workout list. I don't work out. Maybe now I do.",
            "s|If this is a car commercial, I want royalties.",
            "s|That bass just rearranged my whole lunch.",
            "g|Don't look at me. I'm busy.",
        };

        static readonly string[] Greeting =
        {
            "w|Hey there.",
            "w|Nice day for it. Whatever 'it' is.",
            "s|Watch your step. The pigeons are organised today.",
            "n|Oh, hi! Sorry, I thought you were someone. You are someone. Hi, someone.",
            "s|You look like you know where you're going. Mind if I follow you?",
            "n|Have we met? You have a very 'we've met' face.",
            "m|Don't mind me. I'm just standing here professionally.",
            "d|Excuse me, do you know what time it is? ...Actually, don't tell me.",
            "n|Ah! Oh. You startled me. In a nice way.",
            "w|Lovely day to be outside and slightly confused.",
            "d|If you're selling something, I already have one.",
            "w|After you. No, after you. ...Okay, I'll go.",
        };

        static readonly string[] Dance =
        {
            "s|Don't mind me. My feet heard a song my ears didn't.",
            "m|I'm practising for a wedding I'm not invited to.",
            "d|My cardio is dancing in public. It's working.",
            "s|If anyone asks, this is a stretch.",
            "w|Life's short. Dance at the bus stop.",
        };

        static readonly string[] Laugh =
        {
            "s|HA! Oh, that's good.",
            "s|Hahaha... no, I'm fine, I'm fine.",
            "s|Stop! I can't breathe!",
            "w|Ha! I needed that.",
            "d|Heh. Okay. That was funny. Don't tell anyone I laughed.",
            "s|Hoo! My stomach!",
        };

        static readonly string[] Festival =
        {
            "w|Tidelight Festival! Lanterns everywhere and my wallet's already crying.",
            "w|Did you see the fireworks? I saw them with my whole face.",
            "s|I won a stuffed seagull. I don't want a stuffed seagull. Want a stuffed seagull?",
            "d|Festival food is regular food with a bigger price and more glitter.",
            "d|The lanterns are pretty. The line for the lanterns is a lifestyle.",
            "w|Someone's playing a trumpet badly and it's perfect.",
        };

        static readonly string[] StareGlance = { "d|...?", "n|Hm?", "d|Huh.", "w|Oh. Hello.", "d|Yes?", "n|Um.", "n|...Hi?", "g|What." };

        static readonly string[] StareAsk =
        {
            "w|Can I help you?",
            "n|Do I owe you money?",
            "n|Is there something on my face? It's my face, isn't it.",
            "s|You're looking at me like I'm the last slice.",
            "w|Are you lost, or just very interested?",
            "n|Do we know each other? Did I borrow something?",
            "m|Is this a staring contest? Because I'm very competitive.",
            "w|Hi. You've been looking at me a while. Just checking in.",
            "n|Is it the stain? It's the stain, isn't it.",
            "s|If you're from the bank, I'm not here.",
            "d|I'm not a statue. People keep making that mistake.",
            "g|You need directions, or a hobby?",
            "d|Okay. Blink. Please blink.",
            "s|Trying to remember my name? It's not Steve. Everyone thinks it's Steve.",
            "n|Is this about the parking ticket? That wasn't me. Probably.",
            "m|Do I look like someone famous? Go on. Say it.",
            "n|Am I in your way? I can be in someone else's way.",
            "d|I can feel you looking. Sixth sense. Also peripheral vision.",
            "g|What. Did I. Do. Now.",
            "d|You've got the face of someone about to ask me a favour.",
        };

        static readonly string[] StareAnnoyed =
        {
            "g|Okay, that's enough of that.",
            "g|Take a picture, it'll last longer. Actually, don't.",
            "g|I'm going to count to three, and then I'm going to keep standing here, annoyed.",
            "d|Rude. Very rude. Medium-to-very rude.",
            "g|Do you stare at everyone, or am I special?",
            "g|Eyes on your own sidewalk, pal.",
            "g|I've had a long day and you're making it longer.",
            "d|I don't charge for staring. But I'm thinking about it.",
            "g|Seriously? Go look at a mural. There's one right there.",
            "d|Your free trial has ended. That'll be five bucks.",
            "g|Whatever you're thinking, the answer is no.",
            "s|I'm calling the staring police. ...They're very busy. But I'm calling.",
            "d|Wow. Okay. Weird. Weird, and okay.",
            "g|Mind your business. It's a big city. There's plenty of business.",
            "g|Your staring is louder than that car alarm.",
        };

        static readonly string[] StareFlustered =
        {
            "n|Oh! Um. Hi. I'm going to look at this wall now.",
            "n|Why are you looking? Is my hair doing the thing?",
            "n|Stop it, I'm blushing. I'm blushing in public.",
            "n|Oh no. Eye contact. Abort. Abort.",
            "n|I'm not good at being looked at. I'm much better at being ignored.",
            "n|Ha. Ha ha. Okay. This is fine. I'm fine.",
            "n|Was I talking to myself again? I was, wasn't I.",
            "n|Sorry! Sorry. Why am I sorry? Sorry.",
            "n|I'm going to pretend I got a text.",
            "n|Me? Who, me? Okay. Hi.",
            "n|I panic when people look at me. I'm panicking politely.",
            "n|Is something happening? I don't like it when something is happening.",
        };

        static readonly string[] StareFlattered =
        {
            "m|I know. It's the jacket. Everyone stares at the jacket.",
            "m|Go on. Take it all in. I'll wait.",
            "m|Honestly? I'd stare at me too.",
            "s|A fan! Finally. Autographs are free today.",
            "m|It's the posture. I've been working on the posture.",
            "m|You've got good taste. In people to look at.",
            "m|I woke up like this. Well, I woke up, and then I did all of this.",
            "s|Thank you, thank you. Please, hold your applause.",
            "m|Mm-hm. I see you seeing me.",
            "m|You're welcome.",
            "m|Yeah, I'm kind of a big deal on this block.",
            "s|Look all you like. I'm basically a public landmark now.",
        };

        static readonly string[] StareCreeped =
        {
            "n|Okay. I'm going to walk away now. Slowly. Then quickly.",
            "n|This is how documentaries start.",
            "g|Nope. Not today. Not on my lunch break.",
            "n|Blink twice if you're a normal person.",
            "n|I'm sharing my location with three friends right now. Hi, friends.",
            "n|That's a lot of eye. That's too much eye.",
            "n|You're freaking me out a little. Like, a medium amount.",
            "n|I'm going to go and stand near a security camera.",
            "d|I don't know what you want, but I don't have it.",
            "n|Every scary movie starts with someone looking at someone exactly like that.",
            "d|Whatever this is, I'm not part of it.",
            "n|I'm backing away. Please don't follow my backing away.",
        };

        static readonly string[] StareWalkOff =
        {
            "g|I'm going. I'm gone. Enjoy the empty space.",
            "d|Bye. Forever, ideally.",
            "s|Have fun staring at the spot where I used to be.",
            "d|I'll be over there. Far over there.",
            "g|This sidewalk isn't big enough for your eyes.",
            "s|New plan: I live somewhere else now.",
            "d|I'm taking my face and leaving.",
            "d|Nice talk. Didn't happen. Bye.",
        };

        static readonly string[] StareBack =
        {
            "m|Oh, we're doing this? Fine. I don't blink. I've trained.",
            "m|Two can play this game. I'm unbeatable. My eyes are drying out. Unbeatable.",
            "m|I've stared down seagulls. You're nothing.",
            "m|Go on. Blink. I dare you.",
            "s|You blinked! ...Did you? I blinked. Rematch.",
            "d|I can do this all day. I've got nothing on all day.",
            "m|Staring contest champion, Aurora Plaza, three years running.",
            "s|Whoever looks away first buys the coffee.",
        };

        static readonly string[] StareLaugh =
        {
            "s|Ha! Okay, you got me. What's the joke? Is it me?",
            "s|You look like you're about to tell me something incredible. Is it about the weather?",
            "n|I'm laughing because I'm uncomfortable. Ha. Ha.",
            "w|This is the most attention I've had all week. I'll take it.",
            "s|Trying to read my mind? It's ninety percent song lyrics.",
            "w|If you're looking for wisdom, here's some: never trust a seagull.",
        };

        static readonly string[] CallbackCrash =
        {
            "s|Weren't you the one who hit that hydrant? The hydrant's still talking about you.",
            "s|You again! The crash celebrity!",
            "d|The Tidewire called you 'a local driver.' Ouch. That's their meanest phrase.",
            "n|I heard a bang earlier. Let me guess. You?",
        };

        static readonly string[] CallbackNearMiss =
        {
            "g|You! You nearly hit me earlier! I've been telling everyone!",
            "d|My friend said a car nearly flattened them today. I bet it was you. You've got the face.",
            "g|Every time I hear tyres squeal I think, 'that's probably them.' And look. It's you.",
            "s|Hey, it's my near-death experience! How've you been?",
        };

        static readonly string[] CallbackStare =
        {
            "s|You're the starer! Everybody, it's the starer!",
            "d|Still staring at people? Get a hobby. Try birds.",
            "n|I heard about you. Someone said there's a person who just... looks. A lot.",
        };

        static readonly string[] CallbackOutfit =
        {
            "w|New outfit? I liked the old one. Kidding, this one's better.",
            "m|Changed clothes, huh? Somebody took the advice.",
            "d|Different outfit, same energy.",
        };

        static readonly string[] CallbackAny =
        {
            "d|I know you. You're the one with the car and the problems.",
            "s|I recognise you! ...No, I don't. I just say that to everybody.",
            "n|Didn't I see you earlier? Running? From something?",
            "w|Oh, it's you again. The street feels busier when you're around.",
        };

        static readonly string[] ArgueA =
        {
            "g|You said left!",
            "g|That was MY parking spot.",
            "m|Pineapple goes on pizza.",
            "g|You ate my leftovers.",
            "d|That's a seagull.",
            "g|We agreed on seven o'clock!",
            "g|You never listen to me!",
            "d|Fog is weather.",
            "m|The diner has the best pancakes in the city.",
            "g|I am NOT shouting!",
            "g|Give me back my hat.",
            "g|You spoiled the ending!",
            "m|A hot dog is a sandwich.",
            "g|You owe me ten bucks.",
            "g|Who leaves a shopping cart in the middle of the street?",
            "g|Admit it. You got us lost.",
        };

        static readonly string[] ArgueB =
        {
            "g|I said 'right!' As in 'correct!'",
            "g|You don't even have a car!",
            "g|Pineapple goes in jail.",
            "m|They were in the fridge! The fridge is a community!",
            "s|It's a pigeon in a costume.",
            "d|Seven-ish! 'Ish' is a whole hour!",
            "d|What?",
            "s|Fog is a mood.",
            "d|They're the only pancakes you've ever had in the city.",
            "g|Then why can the whole bay hear you?",
            "m|It's OUR hat! We share the hat!",
            "g|It's a cooking show! He cooks the thing! That's the ending!",
            "g|Say that again and I'm walking home.",
            "w|I owe you emotional support. That's worth way more.",
            "s|An artist!",
            "m|We're not lost. We're on a scenic detour.",
        };

        static NpcLine[] all;
        static int[] start, count;

        static void Build()
        {
            if (all != null) return;
            var groups = new (LineCat, string[])[]
            {
                (LineCat.Ambient, Ambient), (LineCat.PhoneCall, PhoneCall), (LineCat.Fog, Fog), (LineCat.Heat, Heat),
                (LineCat.Rain, Rain), (LineCat.Storm, Storm), (LineCat.Night, Night), (LineCat.Morning, Morning),
                (LineCat.City, City), (LineCat.CarFast, CarFast), (LineCat.CarAdmire, CarAdmire), (LineCat.CarBeatUp, CarBeatUp),
                (LineCat.CarBus, CarBus), (LineCat.CarTow, CarTow), (LineCat.CarScooter, CarScooter), (LineCat.CarVan, CarVan),
                (LineCat.CarPolice, CarPolice), (LineCat.CarBike, CarBike), (LineCat.NearMiss, NearMiss), (LineCat.Crash, Crash),
                (LineCat.Music, Music), (LineCat.Greeting, Greeting), (LineCat.Dance, Dance), (LineCat.Laugh, Laugh),
                (LineCat.Festival, Festival), (LineCat.StareGlance, StareGlance), (LineCat.StareAsk, StareAsk),
                (LineCat.StareAnnoyed, StareAnnoyed), (LineCat.StareFlustered, StareFlustered), (LineCat.StareFlattered, StareFlattered),
                (LineCat.StareCreeped, StareCreeped), (LineCat.StareWalkOff, StareWalkOff), (LineCat.StareBack, StareBack),
                (LineCat.StareLaugh, StareLaugh), (LineCat.CallbackCrash, CallbackCrash), (LineCat.CallbackNearMiss, CallbackNearMiss),
                (LineCat.CallbackStare, CallbackStare), (LineCat.CallbackOutfit, CallbackOutfit), (LineCat.CallbackAny, CallbackAny),
                (LineCat.ArgueA, ArgueA), (LineCat.ArgueB, ArgueB),
            };
            int cats = Enum.GetValues(typeof(LineCat)).Length;
            start = new int[cats]; count = new int[cats];
            var list = new List<NpcLine>(640);
            foreach (var (cat, lines) in groups)
            {
                start[(int)cat] = list.Count;
                count[(int)cat] = lines.Length;
                foreach (var raw in lines)
                {
                    var tone = ToneOf(raw[0]);
                    list.Add(new NpcLine(raw.Substring(2), cat, tone));
                }
                // Round 11 (NpcLines11.cs): more lines where 30 minutes of play showed repeats, kept in the same category.
                var more = Extra(cat);
                count[(int)cat] += more.Length;
                foreach (var raw in more) list.Add(new NpcLine(raw.Substring(2), cat, ToneOf(raw[0])));
            }
            foreach (var (cat, lines) in Added())
            {
                start[(int)cat] = list.Count;
                count[(int)cat] = lines.Length;
                foreach (var raw in lines) list.Add(new NpcLine(raw.Substring(2), cat, ToneOf(raw[0])));
            }
            all = list.ToArray();
        }

        static NpcTone ToneOf(char c)
        {
            switch (c)
            {
                case 'w': return NpcTone.Warm;
                case 'g': return NpcTone.Grumpy;
                case 's': return NpcTone.Silly;
                case 'n': return NpcTone.Nervous;
                case 'm': return NpcTone.Smug;
                default: return NpcTone.Dry;
            }
        }

        /// <summary>Every line (built once).</summary>
        public static NpcLine[] All { get { Build(); return all; } }
        public static int Count => All.Length;
        public static NpcLine Get(int index) { Build(); return all[index]; }
        /// <summary>First index of a category's lines and how many there are.</summary>
        public static int Start(LineCat cat) { Build(); return start[(int)cat]; }
        public static int CountOf(LineCat cat) { Build(); return count[(int)cat]; }
        /// <summary>The answer to argument opener `indexA` (an ArgueA index).</summary>
        public static int ArgueReply(int indexA)
        {
            Build();
            int k = indexA - start[(int)LineCat.ArgueA];
            if (k < 0 || k >= count[(int)LineCat.ArgueB]) return -1;
            return start[(int)LineCat.ArgueB] + k;
        }

        /// <summary>How much someone with these traits reaches for each tone (0..1+).</summary>
        public static float ToneWeight(NpcTone t, in NpcPersona p, NpcMood mood)
        {
            switch (t)
            {
                case NpcTone.Warm: return 0.2f + p.Warmth * 0.9f + (mood == NpcMood.Cheerful ? 0.4f : 0f) - (mood == NpcMood.Grumpy ? 0.2f : 0f);
                case NpcTone.Dry: return 0.45f + p.Humour * 0.35f;
                case NpcTone.Grumpy: return 0.1f + p.Temper * 0.9f + (mood == NpcMood.Grumpy ? 0.6f : 0f) - p.Warmth * 0.2f;
                case NpcTone.Silly: return 0.15f + p.Humour * 1.0f + (mood == NpcMood.Cheerful ? 0.2f : 0f);
                case NpcTone.Nervous: return 0.1f + (1f - p.Boldness) * 0.8f + (mood == NpcMood.Anxious ? 0.6f : 0f);
                default: return 0.1f + p.Vanity * 0.9f + p.Boldness * 0.2f;
            }
        }
    }
}
