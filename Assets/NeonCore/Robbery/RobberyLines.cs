using System;

namespace NeonCore
{
    /// <summary>Which bank of lines a robbery moment draws from. Stages escalate (…1 → …2 → …3) with each threat.</summary>
    public enum RobLine : byte
    {
        // Cash hold-ups.
        CashComply, CashHaggle1, CashHaggle2, CashHaggle3, CashStall1, CashStall2, CashStall3,
        FakeHandOver, FakeReveal, FakeCaught, BoltStart, BoltCaught,
        FightStart, FightPunch, FightFold, FightDown, BrandishWarn, BrandishSwing, Scream, ScreamGive,
        RobbedAgain, UnarmedOpen,
        // Product (crew members and hood corners).
        ProductComply, ProductProtect1, ProductProtect2, ProductProtect3, ProductFight, ProductWeapon, ProductBolt, ProductFakeReveal,
        // Cars.
        CarComply, CarLock1, CarLock2, CarSmash, CarFloor, CarDrag, CarArgue1, CarArgue2, CarArgue3,
        CarFriendLeave, CarFriendBack, CarChase, CarDazed, CarFold,
        // Aftermath.
        AfterCash, AfterProduct, AfterCar, AfterComplaint, AfterBolted,
        // Bystanders.
        Film, Intervene, InterveneBackOff,
        // Round 11: the locked-doors stand-off runs out (the light changes, they pull away).
        CarLockGone,
    }

    /// <summary>
    /// Round 10: the robbery line bank - what people say when someone tries to take their cash, their packages or
    /// their car. Original, short, funny-but-aggressive; escalating with each threat; no slurs, no stereotypes, nothing
    /// crude (mild words at most), products are only ever "packages". Everyone is an adult.
    /// </summary>
    public static partial class RobberyLines
    {
        static readonly string[][] Bank = new string[Enum.GetValues(typeof(RobLine)).Length][];

        static void Put(RobLine k, params string[] lines) => Bank[(int)k] = lines;

        static RobberyLines()
        {
            // ---------------------------------------------------------------- cash
            Put(RobLine.CashComply,
                "Take it. I hope it's cursed.",
                "Here. Buy yourself some manners.",
                "Fine! That's my laundry money. Enjoy smelling like me.",
                "Take it and choke on the exact change.",
                "There. My therapist is going to love this.",
                "Wallet's yours. The guilt's free.",
                "Here! It's mostly receipts, you vulture.",
                "I was saving that for a worse day. Congrats, it's today.",
                "Take it. My grandma has steadier hands than you.",
                "Fine. But I'm telling everyone you had bad shoes.",
                "Here. That's forty bucks of pure resentment.",
                "Take it. I'll just eat air for lunch, apparently.",
                "Go on. Karma has my address and yours.",
                "Fine! You're officially the worst part of my week.",
                "Here's my cash. Don't spend it all on a personality.");
            Put(RobLine.CashHaggle1,
                "I've got eleven dollars and a coupon. The coupon's expired.",
                "How about four bucks and a sincere apology?",
                "I can do a bus pass and half a granola bar.",
                "Would you take exposure? I'll mention you to my friends.",
                "Seven dollars. Final offer. Opening offer. Whatever.",
                "Three coins and a button. The button's vintage.",
                "I can pay you back Tuesday. Which Tuesday? Great question.",
                "Here's a dollar. Consider it a tip for the effort.",
                "Can I interest you in a lightly used stick of gum?");
            Put(RobLine.CashHaggle2,
                "Okay, okay, twenty. That's my whole snack budget, you monster.",
                "Fine, here's more. You haggle like my landlord.",
                "Twenty-two and I keep my dignity. No? Keep that too, then.",
                "Alright, the emergency twenty. I guess this counts.",
                "Take this and my loyalty card. Two stamps from a free sandwich.",
                "Here's the shoe money. Yes, from my actual shoe. You asked.",
                "More? You're robbing me like it's a subscription.",
                "This is the money I hide from myself. I'm furious at us both.");
            Put(RobLine.CashHaggle3,
                "Fine! All of it! I hope your socks are always slightly damp!",
                "Everything! Take it! May every light you hit be red!",
                "There! That's rent! I live in your conscience now.",
                "Take the lot. I'm writing a strongly worded song about you.",
                "All of it! I was going to buy a plant! A PLANT!",
                "Here! May your phone always be at one percent!",
                "Take it! My cat is going to be so disappointed in you.",
                "That's everything! Even the lucky dollar! Look how lucky it was!");
            Put(RobLine.CashStall1,
                "Whoa, let's both take a breath. You first. Longer.",
                "Before you do this - ever considered a career in sales?",
                "Is this a prank show? Wave if this is a prank show.",
                "Hold on, I think we go to the same dentist.",
                "Can we circle back on this robbery? Send me an email.",
                "You seem stressed. Is it work? It's work, isn't it.",
                "Hang on, my horoscope warned me. Let me check the details.",
                "Do you have an appointment? The robbing desk closes at five.");
            Put(RobLine.CashStall2,
                "Okay but hear me out: what if you just... didn't?",
                "I'm sensing a lot of anger. Have you tried journaling?",
                "Let me put you on hold. Enjoy the music. Hmm hmm hmmm.",
                "Can I see some ID? Robbers have to be licensed now.",
                "My wallet's in my other pants. My other pants are in another town.",
                "Let's do this properly. Who's your manager?",
                "I'm going to stand here and be very, very slow about this.",
                "Is that thing real? It's so shiny. Did you polish it for me?");
            Put(RobLine.CashStall3,
                "Fine! I was keeping you here till the cops came, okay?",
                "Alright, alright! Take it, the motivational speech is over!",
                "Okay! I'm out of stalling material! Here!",
                "You win! I did eleven minutes of improv for nothing!",
                "Ugh, fine. You're very hard to bore.",
                "Take it! But you missed the best part of my story.",
                "Here! That stalling was worth way more than this cash.");
            Put(RobLine.FakeHandOver,
                "Here! Take it! It's all I have!",
                "Okay, okay! Here's my wallet!",
                "Please, just take it and go!",
                "My life savings! Be gentle with it!",
                "Here. That's everything. Totally everything.",
                "Take it, you beast! Oh, the humanity!");
            Put(RobLine.FakeReveal,
                "Enjoy the gift card! The store closed years ago!",
                "That wallet's a sandwich! Ham! Good luck!",
                "That's play money from a board game! Roll again, genius!",
                "Those are expired coupons! Even the good ones!",
                "It's a wallet full of receipts! Itemised disrespect!",
                "That's my decoy! I've been robbed before, rookie!",
                "Nice haul! It's a bus timetable from ten years ago!",
                "You just stole an empty phone case! Champion!",
                "Hope you like loyalty cards! None of them are full!");
            Put(RobLine.FakeCaught,
                "Okay, fair, the sandwich was a bit much. Here's the real one.",
                "Worth a shot! Here, here, the actual wallet.",
                "You noticed? Most people don't notice. Fine.",
                "Damn, you're quicker than the last one. Here.",
                "Alright! Real wallet! I respect the attention to detail.",
                "You can't blame a person for trying the decoy.");
            Put(RobLine.BoltStart,
                "Nope! Cardio day!",
                "Not today! My legs have opinions!",
                "Catch me first, slowpoke!",
                "Bye! I'm faster than my bills!",
                "Absolutely not! I do this at the gym for free!",
                "You'll have to outrun my anxiety first!",
                "I didn't stretch but I'm GOING!",
                "See you never! Leg day finally pays off!",
                "Running! Tell my sneakers I love them!",
                "Wrong person! I've got a marathon in my soul!");
            Put(RobLine.BoltCaught,
                "Okay! Okay! You're fast! Respect! Here!",
                "Wheeze... take it... I need... a bench...",
                "Fine! You win the race! The prize is my wallet!",
                "I regret every run I skipped. Here.",
                "My lungs have filed for divorce. Take the cash.",
                "Do you train? You have to train. Here.");
            Put(RobLine.FightStart,
                "Oh, you picked the WRONG commuter today!",
                "I've been waiting all week for a reason to swing!",
                "Put 'em up! I watched a video about this!",
                "You want my money? Come and earn it!",
                "I just got off a double shift. Bring it.",
                "Hold my coffee. Actually no, I'll fight with it.",
                "Big mistake. I'm the angriest person on this block.",
                "I fold laundry for six people. I fear nothing!",
                "Try it! I've got nothing to lose but this wallet!",
                "You chose violence? So did I, at breakfast!",
                "Let's go! My knuckles have been bored!",
                "Oh, you're getting the whole commute's worth of rage!");
            Put(RobLine.FightPunch,
                "That's for my lunch!",
                "And THAT'S for interest!",
                "Feel that? That's customer service!",
                "Stay down! Stay humble!",
                "Here's your withdrawal!",
                "I'll punch the robbery right out of you!",
                "You want change? Here's some change!",
                "Ha! I've been practising on pillows!");
            Put(RobLine.FightFold,
                "Okay, okay! That's not a fair fight! Here!",
                "Alright! You brought a bigger argument. Take it.",
                "Fine! But I was winning on points!",
                "Truce! Here's the cash! Put that thing away!",
                "You win this round. The rematch is at my place.",
                "Here! I'm a fighter, not an idiot!");
            Put(RobLine.FightDown,
                "Ow... take it... my pride's down here too...",
                "That's... my wallet... and my last nerve...",
                "I'm just going to lie here and think about my choices.",
                "Okay, the floor wins. And you, I guess.",
                "Fine... it's on the ground... like me...");
            Put(RobLine.BrandishWarn,
                "Funny. I brought one too.",
                "You sure? 'Cause I'm real sure.",
                "Walk away. I'm asking nicely exactly once.",
                "This is my block. That makes you a visitor.",
                "You've got three seconds, and I'm bad at counting.",
                "Wrong pocket to reach into, friend.",
                "Oh, you thought I was a wallet with legs?",
                "Try me. I've been in a mood since Tuesday.",
                "This is the part where you leave.",
                "You're about to have a very educational afternoon.");
            Put(RobLine.BrandishSwing,
                "Told you!",
                "Lesson time!",
                "Should've listened!",
                "That's the warning! Next one's the sermon!",
                "Class is in session!");
            Put(RobLine.Scream,
                "HELP! I'M BEING ROBBED BY A VERY RUDE PERSON!",
                "POLICE! POLICE! ALSO ANYONE WITH ARMS!",
                "Somebody call the cops! And my mom!",
                "HELP! No mask! Everyone memorise this face!",
                "AAAH! ROBBERY! THIS IS A ROBBERY! SOMEBODY FILM IT!",
                "Somebody! Anybody! Even you, pigeon!",
                "HEEELP! I KNOW KARATE BUT ONLY THE THEORY!",
                "Cops! Neighbours! Someone with a big dog!",
                "THIEF! THIEF! Somebody throw a shoe!",
                "HELP! I pay taxes for exactly this moment!");
            Put(RobLine.ScreamGive,
                "Fine! Take it! Still screaming though! AAAH!",
                "Here! But everyone heard you! EVERYONE!",
                "Take it and run! I already called the cops in my head!",
                "Here! Here! I'm still yelling, it's a reflex!",
                "Fine! But your face is famous now!");
            Put(RobLine.RobbedAgain,
                "AGAIN? You robbed me twenty minutes ago!",
                "Are you kidding? I'm still recovering from round one!",
                "You again?! I don't have anything left!",
                "What is this, a membership program?",
                "I already gave! To you! Earlier!",
                "Seriously? I'm starting a support group because of you.");
            Put(RobLine.UnarmedOpen,
                "You're robbing me with... your hands? Bold.",
                "Where's your weapon? Oh, you ARE the weapon? Cute.",
                "No gun, no knife, just vibes? Respect, but no.",
                "You're mugging me with a strongly worded stare?",
                "Are you asking or robbing? Your tone's unclear.",
                "You forgot the scary part of the robbery.");

            // ---------------------------------------------------------------- product
            Put(RobLine.ProductComply,
                "Take the package. Explain it to the people who own it.",
                "Here. You just bought yourself a very bad week.",
                "Fine. But they'll ask who took it, and I'm a talker.",
                "Go on. I'll tell them you looked taller.",
                "Take it. You know whose that is, right? You'll find out.",
                "Here. I was tired of carrying it anyway.",
                "Enjoy that. It comes with a free grudge.");
            Put(RobLine.ProductProtect1,
                "The packages stay with me. It's a whole thing.",
                "These? These are spoken for. Very loudly spoken for.",
                "That's not cash, that's a commitment.",
                "You don't want this. It comes with paperwork. Angry paperwork.",
                "Step back. I signed for this.",
                "Nah. This bag has a better security team than the bank.");
            Put(RobLine.ProductProtect2,
                "You're really doing this? On OUR street?",
                "Every window on this block just learned your face.",
                "One chance to remember you're lost.",
                "My boss is going to make a spreadsheet about you.",
                "You're not robbing me. You're robbing everybody I know.",
                "Last chance to keep this a funny story.");
            Put(RobLine.ProductProtect3,
                "Fine. Take it. Hope you like being popular.",
                "Here. Run fast. Run forever.",
                "Take it. I'll see you soon. Like, really soon.",
                "Go on, then. They'll want it back with interest.",
                "There. Your name's going on a list. Not a nice list.");
            Put(RobLine.ProductFight,
                "Oh, you're not leaving with that. Or your teeth.",
                "Package stays. You go. Horizontally.",
                "Nobody rips me off on my own corner!",
                "This is why I do push-ups, robber!",
                "You came to the wrong corner, buddy!");
            Put(RobLine.ProductWeapon,
                "Bad move. Real bad move.",
                "Robbing us? On our turf? Bold. Brief, but bold.",
                "Everybody! We got a comedian!",
                "You picked the one corner that shoots back.",
                "Say goodnight to your afternoon.",
                "Wrong crew, wrong day, wrong life choices.",
                "Hey! Somebody's lost! Let's help them find the floor!");
            Put(RobLine.ProductBolt,
                "Not the packages! Never the packages!",
                "Me and this package are leaving! Together! Forever!",
                "You'll have to catch us both!",
                "This parcel's got a delivery date and it's NOT you!");
            Put(RobLine.ProductFakeReveal,
                "That's a shoebox of socks, genius! Clean ones, at least!",
                "You just robbed my laundry! Enjoy the lint!",
                "Congratulations! You stole a box of decoy bricks!",
                "The real ones are long gone! That's rocks with a bow on!",
                "Package of pure disappointment, special delivery!");

            // ---------------------------------------------------------------- cars
            Put(RobLine.CarComply,
                "Take it! The brakes squeal and the radio's haunted. Enjoy!",
                "Fine! The engine light's been on since spring!",
                "It's yours! Payments are due on the fifth!",
                "Take it. Mind the passenger seat, it's sticky. Don't ask.",
                "Go on. It pulls left. Like your morals.",
                "Fine! Fill it up, it's running on hope!",
                "Here! Hope you like my playlist. It's all whale sounds.",
                "Take it! I was going to be late anyway!",
                "Have it. I've been trying to sell it for a year.",
                "Enjoy! The cupholder's full of old fries!",
                "Fine! But the seat's set for MY back. You'll suffer!");
            Put(RobLine.CarLock1,
                "Doors are locked! I'm not getting out! I live here now!",
                "Nope! Locked! Every lock! Even the glovebox!",
                "I'm not opening this door for you or anyone!",
                "Try the handle! It's locked! Ha! It's locked!",
                "Go away! Windows up, attitude down!",
                "I'm staying in! I've got snacks and spite!");
            Put(RobLine.CarLock2,
                "Knock all you want! I can't hear you over my seatbelt!",
                "I'm calling the cops! On speaker! Say hi!",
                "Do not touch that window! I JUST cleaned it!",
                "I'll honk! I'll honk so hard!",
                "You're fogging up my glass, you animal!",
                "This is a no-robbing vehicle! There's a sticker!");
            Put(RobLine.CarSmash,
                "MY WINDOW! I just paid that off!",
                "Glass everywhere! You're cleaning that!",
                "Okay! Okay! I'm getting out! You're so dramatic!",
                "Was that necessary? I was ALMOST opening it emotionally!",
                "Fine! You're vacuuming this car, you hear me?!");
            Put(RobLine.CarFloor,
                "NOPE!",
                "Green light! Bye, loser!",
                "Not my car, not today!",
                "Eat my exhaust! Literally, it's terrible!",
                "Hold on to nothing!",
                "Later! I've got a dentist to be late for!",
                "You want this car? Chase it!",
                "I drive like this every day, buddy!");
            Put(RobLine.CarDrag,
                "Let go of my car! You're not a sticker!",
                "Hang on, then! Free ride! Terrible service!",
                "You're scuffing my paint with your FACE!",
                "I'm not stopping! You're the one who grabbed!",
                "Get off! You're blocking my mirror!",
                "Enjoy the tour! Next stop: the pavement!",
                "Who holds on to a moving car?! Who raised you?!");
            Put(RobLine.CarArgue1,
                "Excuse me? I have the right of way AND the right to this car.",
                "Can't you see I'm parallel parking? Emotionally?",
                "You can't take my car. I named it.",
                "Do you even have a licence? To rob?",
                "No. Absolutely not. Next question.",
                "This is a nice street. Have some decency.");
            Put(RobLine.CarArgue2,
                "I'm not getting out. My seat is perfectly adjusted.",
                "Do you know how long I waited for this light?",
                "My insurance doesn't cover YOU.",
                "I've got ice cream in the back! It's melting! Because of you!",
                "If you take this car, who drives me to my feelings?",
                "I'm memorising your face. Hold still.");
            Put(RobLine.CarArgue3,
                "FINE! But I'm keeping the air freshener!",
                "Take it! I'll walk! My calves will thank me, unlike you!",
                "Ugh! Out! I'm out! Happy now?",
                "This is the worst traffic I've ever been in!",
                "Fine! The radio's stuck on talk radio! Suffer!",
                "There! Take it! Return it washed!");
            Put(RobLine.CarFriendLeave,
                "Fine. I'm calling my cousin. My BIG cousin.",
                "Enjoy it while you can. I know people. Tall people.",
                "Take it. I'll be back with Big Dee.",
                "Okay. I'm getting my gym buddy. He's been looking for a reason.",
                "You just made my whole bowling team very angry.",
                "Keep the engine warm. I'm bringing backup.");
            Put(RobLine.CarFriendBack,
                "THAT'S THEM! The one with the face!",
                "Told you I'd be back! This is my cousin! Say hi, cousin!",
                "Remember me? I remember you. So does my friend.",
                "Bowling team's here! We brought our anger!",
                "Round two! I brought a tag-team partner!",
                "You took my car. We took a bus. We're furious.",
                "That's my car thief! Get 'em, Big Dee!",
                "Hi! We'd like to file a complaint! With our fists!");
            Put(RobLine.CarChase,
                "COME BACK HERE WITH MY CAR!",
                "I'm faster than I look! I'm not, but I'm angry!",
                "Stop! Thief! Also, bad driver!",
                "That's my car! At least use your indicator!",
                "Hey! The seat warmer's MINE!",
                "I will run all the way to wherever you're going!",
                "STOP! There's a parking ticket in there with MY name on it!",
                "You don't even know where the headlights are!");
            Put(RobLine.CarDazed,
                "Did you just - you hit me and NOW you're robbing me?!",
                "First you crash into me, now this? What's next, my birthday?",
                "Oh, perfect. A crash AND a carjacking. Love my Tuesdays.",
                "Can we swap insurance details before you steal it?",
                "My neck hurts, and now my feelings do too.");
            Put(RobLine.CarFold,
                "Okay! Okay! Keys are in it! I'm leaving!",
                "You win! Take it! I'm a pedestrian now!",
                "Out! I'm out! Don't scratch it more than I did!",
                "Easy! It's just a car! A car I love! Take it!",
                "Take it! I was never here! Neither was the car!");

            // ---------------------------------------------------------------- aftermath
            Put(RobLine.AfterCash,
                "I HOPE YOU STEP IN SOMETHING WET!",
                "Enjoy my money! It's been in my shoe!",
                "You've got the posture of a guilty person!",
                "I'm going to describe you SO unflatteringly!",
                "Run! Run, you discount villain!",
                "Spend it on a personality!",
                "I'll remember those shoes forever!",
                "My lawyer's gonna hear about this! My lawyer is my aunt!",
                "I hope every vending machine eats your coins!",
                "That's going in my journal! In red ink!",
                "Your mother would be so disappointed! Probably!",
                "I'm posting about you! With a bad photo!",
                "May your shoelaces come untied at every crosswalk!",
                "I've had bad days, but YOU are a bad day!");
            Put(RobLine.AfterProduct,
                "Run while you can! Everybody knows now!",
                "You're famous on this block now! Not the good famous!",
                "Hey everybody! Somebody wants a new enemy!",
                "Enjoy the packages! And the follow-up visits!",
                "We know your walk! We know your WALK!",
                "Keep looking over your shoulder! Both of them!");
            Put(RobLine.AfterCar,
                "I hope you hit every red light in Port Aurora!",
                "That car has a funny smell and it's YOURS now!",
                "I'm reporting it stolen AND ugly!",
                "The fuel light lies! Have fun!",
                "Return it with a full tank, you goblin!",
                "The horn plays a weird song! You'll see!",
                "I hope the seat's too hot all summer!",
                "Your parking will be terrible! I can feel it!",
                "Mind the pothole on the corner! Actually, don't!",
                "Enjoy my car! It hates everyone too!",
                "I'm taking the bus! The bus has more class than you!",
                "I'll be at the police station! In my socks!");
            Put(RobLine.AfterComplaint,
                "Excuse me, pigeon? I'd like to report a crime.",
                "Did you see that, seagull? You're my witness.",
                "I'm filing a complaint with this lamp post.",
                "Somebody write that down! Anybody! You, the bin!",
                "Pigeon, I need you to fly to the police. Now. Go.",
                "Squirrel! Did you get the plate?",
                "I'm leaving a one-star review on this sidewalk.",
                "Dear diary. Today, crime. Again.",
                "I'm telling the bus driver. They know everyone.",
                "You hear that, city? THIS is why I'm moving!",
                "Note to self: wear the decoy pants.",
                "I'm calling the newspaper! Does anyone still have a newspaper?");
            Put(RobLine.AfterBolted,
                "Too slow! Try stretching!",
                "Ha! Still got my wallet AND my dignity!",
                "Catch you never!",
                "Better luck next time! There won't be a next time!",
                "Couldn't even catch a commuter! Embarrassing!",
                "That's why I take the stairs, baby!");

            // ---------------------------------------------------------------- bystanders
            Put(RobLine.Film,
                "I'm getting all of this. Smile, robber!",
                "This is going on my channel. Like and subscribe.",
                "Let me get your good side. Oh. There isn't one.",
                "Recording! Say 'I'm a criminal' for the people!",
                "Live from the sidewalk: we've got a robbery, folks!",
                "High definition, sixty frames. Every pore, buddy.",
                "The lighting's honestly great for a crime.",
                "Chat says you're doing it wrong.");
            Put(RobLine.Intervene,
                "Hey! Leave them alone or deal with me!",
                "Not on my street! Back off!",
                "Oi! Pick on someone who lifts!",
                "Walk away, champ. I'm in a mood.",
                "I've got your back, friend! Hey, you, step off!",
                "You want their wallet? Get through me and my yoga practice.",
                "Nope! Not today! I'm the neighbourhood watch now!",
                "Hey! I'm calling your mother!");
            Put(RobLine.InterveneBackOff,
                "Whoa! Okay! I was never here!",
                "Hero shift's over! Bye!",
                "You know what? They're on their own.",
                "Nope. I just remembered a dentist appointment.",
                "Never mind! Carry on! Terribly, but carry on!");
            More11();   // Round 11 (RobberyLines11.cs): more lines where 30 minutes of play showed repeats
        }

        /// <summary>Appends lines to a bank (round 11).</summary>
        static void Add(RobLine k, params string[] lines)
        {
            var old = Bank[(int)k] ?? new string[0];
            var all = new string[old.Length + lines.Length];
            Array.Copy(old, all, old.Length);
            Array.Copy(lines, 0, all, old.Length, lines.Length);
            Bank[(int)k] = all;
        }

        /// <summary>The lines of one bank (read-only; never empty).</summary>
        public static string[] Of(RobLine k) => Bank[(int)k];

        /// <summary>Every line in the bank (tests, the release agent's translation pass).</summary>
        public static int Total
        {
            get
            {
                int n = 0;
                foreach (var b in Bank) n += b?.Length ?? 0;
                return n;
            }
        }
    }

    /// <summary>
    /// Picks lines without repeating any of the last <see cref="Memory"/> picks, deterministically from a seed. A struct
    /// with a fixed ring (no allocation per pick); one deck per speaker or encounter.
    /// </summary>
    public struct LineDeck
    {
        public const int Memory = 8;
        SplitMix64 rng;
        // Packed (bank << 8 | index) + 1 of recent picks; 0 = empty. Eight fields so the struct needs no array.
        int r0, r1, r2, r3, r4, r5, r6, r7, next;

        public LineDeck(ulong seed) { rng = new SplitMix64(seed ^ 0x11E5UL); r0 = r1 = r2 = r3 = r4 = r5 = r6 = r7 = 0; next = 0; }

        bool Recent(int key) => key == r0 || key == r1 || key == r2 || key == r3 || key == r4 || key == r5 || key == r6 || key == r7;

        void Remember(int key)
        {
            switch (next++ & 7)
            {
                case 0: r0 = key; break; case 1: r1 = key; break; case 2: r2 = key; break; case 3: r3 = key; break;
                case 4: r4 = key; break; case 5: r5 = key; break; case 6: r6 = key; break; default: r7 = key; break;
            }
        }

        /// <summary>Round 11: what the whole street said lately, across encounters (the game sets one; null = off, as in
        /// the tests, so a deck stays a pure function of its seed).</summary>
        public static RobLineMemory Street;

        /// <summary>A line from bank `k` not said recently by this deck (nor, when <see cref="Street"/> is set, by
        /// anyone in the last few encounters).</summary>
        public string Pick(RobLine k)
        {
            var lines = RobberyLines.Of(k);
            int n = lines.Length;
            int start = (int)(rng.Next() % (ulong)n);
            var street = Street;
            for (int pass = street != null ? 0 : 1; pass < 2; pass++)
                for (int t = 0; t < n; t++)
                {
                    int i = (start + t) % n;
                    int key = ((int)k << 8 | i) + 1;
                    if (Recent(key) || pass == 0 && street.Has(key)) continue;
                    Remember(key);
                    street?.Add(key);
                    return lines[i];
                }
            Remember(((int)k << 8 | start) + 1);
            street?.Add(((int)k << 8 | start) + 1);
            return lines[start];
        }

        /// <summary>A uniform 0..1 draw from the deck's generator (shared so encounters stay reproducible).</summary>
        public double Roll() => (rng.Next() >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>Round 11 (phase 15): a ring of recently said robbery lines shared by every encounter, so a busy player
    /// doesn't hear the same comeback from three different victims. Fixed size, no allocation per pick.</summary>
    public sealed class RobLineMemory
    {
        readonly int[] ring;
        int head, count;

        public RobLineMemory(int size = 48) { ring = new int[Math.Max(1, size)]; }

        public bool Has(int key)
        {
            for (int i = 0; i < count; i++) if (ring[i] == key) return true;
            return false;
        }

        public void Add(int key)
        {
            ring[head] = key;
            head = (head + 1) % ring.Length;
            if (count < ring.Length) count++;
        }

        public void Clear() { head = count = 0; }
    }
}
