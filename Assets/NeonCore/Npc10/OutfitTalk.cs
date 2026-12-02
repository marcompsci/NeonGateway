using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What an outfit comment is reacting to (for tests and the smoke log).</summary>
    public enum OutfitRemark : byte { Item, Colour, Matching, Clash, AllDark, Combo, WeatherMismatch }

    /// <summary>
    /// Round 10 (phase 4): strangers notice what the player is wearing (the round-6 wardrobe: Loom &amp; Lantern's tops,
    /// jackets, bottoms, shoes and hats in the 14 cloth colours) and say so. Comments are about the clothes only: a
    /// specific item, a colour, a matching or clashing combination, a pairing that makes no sense (a button-up with
    /// court shorts), or clothes that fight the weather (a tank top in the fog). Never about the body wearing them.
    /// Warm people compliment; funny or cranky people roast; vain people make it about themselves.
    /// </summary>
    public static class OutfitTalk
    {
        // [slot kind] compliments then roasts. Tops 0..5, jackets 0..4, bottoms 0..3, shoes 0..3, hats 1..4.
        static readonly string[][] TopNice =
        {
            new[] { "Clean tee. Simple. Confident. Like a chef who only makes one dish.", "That tee fits like it signed a contract." },
            new[] { "Long sleeves in Port Aurora. You understand the fog. Respect." },
            new[] { "Button-up! Look at you, about to approve somebody's loan.", "Sharp shirt. Very 'I have a meeting with a spreadsheet.'" },
            new[] { "Tank top. Brave. The wind respects you." },
            new[] { "That hoodie looks like a hug you can wear.", "Good hoodie. That's a hoodie with a pension plan." },
            new[] { "That dress is doing more for this street than the city council.", "Great dress. It swishes. I respect a swish." },
        };
        static readonly string[][] TopRoast =
        {
            new[] { "Plain tee. The 'I'm just here to pick something up' look.", "That tee has been through the wash and some other stuff." },
            new[] { "Long sleeves, short patience. I can tell." },
            new[] { "That shirt says job interview. Your walk says you're late for it." },
            new[] { "A tank top in Port Aurora? The fog's going to eat you alive." },
            new[] { "Hood up, hands in pockets. Very 'I didn't do it.'", "A hoodie with that much confidence? Are you a startup?" },
            new[] { "A whole dress to walk past a phone shop? Overachiever." },
        };
        static readonly string[][] JacketNice =
        {
            new[] { "Coach jacket. Very 'I could organise a team, but I won't.'" },
            new[] { "Denim jacket! It only gets better with age. Like cheese." },
            new[] { "That puffer looks like it could survive a winter on Mount Kodiak.", "Puffer! Warm AND dramatic. Love it." },
            new[] { "A work vest. Love it. Pockets for days." },
            new[] { "That bomber's got shine. You look like a movie poster." },
        };
        static readonly string[][] JacketRoast =
        {
            new[] { "A coach jacket? Who are you coaching? Not traffic, clearly." },
            new[] { "Denim jacket. Do you also have a motorcycle and a sad song?" },
            new[] { "A puffer? It's not THAT cold. Are you smuggling pillows?" },
            new[] { "Are you the parking attendant? Because I'd like to complain.", "That vest has so many pockets. What's in them? Smaller vests?" },
            new[] { "Satin bomber. Very 'I peaked in a music video.'" },
        };
        static readonly string[][] BottomNice =
        {
            new[] { "Good trousers. Solid. Dependable. Like a bridge you'd trust." },
            new[] { "Court shorts! Ready for a pickup game at a moment's notice." },
            new[] { "That skirt's got movement. It's practically dancing on its own." },
            new[] { "Board shorts! Came straight from the waves, huh?" },
        };
        static readonly string[][] BottomRoast =
        {
            new[] { "Those trousers are... trousers. Strong choice. Very neutral choice." },
            new[] { "Shorts in this city? Bold. The fog has opinions about that." },
            new[] { "That skirt is swishing like it's got somewhere better to be." },
            new[] { "Board shorts this far from the beach? The pier misses you." },
        };
        static readonly string[][] ShoeNice =
        {
            new[] { "Clean sneakers. Not one scuff. How? Do you float?" },
            new[] { "Work boots. Stomp-ready. The sidewalk fears you." },
            new[] { "Leather lace-ups. You look like you just closed a deal." },
            new[] { "Block heels on these hills? Elite. Absolutely elite." },
        };
        static readonly string[][] ShoeRoast =
        {
            new[] { "Fresh sneakers in this city? Give it a day. The puddles are waiting." },
            new[] { "I heard those boots coming from Harbor Avenue." },
            new[] { "Fancy shoes for a street with this many puddles. Optimistic." },
            new[] { "Heels on Ember Hill? That's not an outfit, that's a sport." },
        };
        static readonly string[][] HatNice =
        {
            new string[0],
            new[] { "Beanie! Fog-proof and good-looking." },
            new[] { "Nice cap. Plain front. Very mysterious. Very 'no logo, no problem.'" },
            new[] { "Bucket hat! Fishing chic. Love it." },
            new[] { "That sun hat could shade a small picnic." },
        };
        static readonly string[][] HatRoast =
        {
            new string[0],
            new[] { "Your beanie's slouching. Is it sad, or are you?" },
            new[] { "Your cap's on so straight it could do my taxes." },
            new[] { "A bucket hat. Are you going fishing, or hiding from the fish?" },
            new[] { "That hat's so wide you need a permit for it." },
        };

        // Colour index (PlayerProfile.ClothColours): compliment, roast.
        static readonly string[,] Colour =
        {
            { "That magenta is LOUD. In a good way. Like a fire alarm with taste.", "That much magenta... are you a highlighter?" },
            { "Teal! Very coastal. Very 'I own a boat I never use.'", "Teal again? Is it a phase or a lifestyle?" },
            { "That orange is like wearing a sunset. You're glowing.", "Bright orange. Are you directing traffic later?" },
            { "Cream! So clean. Do you ever eat soup?", "Cream, in this city? One splash and you're a latte." },
            { "Violet's a power move. You look like a neon sign that pays its bills.", "That violet is really... committed." },
            { "Lime green! You're a walking energy drink.", "Lime? You look like a tennis ball that got a job." },
            { "That cobalt pops. Like a swimming pool with ambition.", "That's a lot of blue. Are you a mailbox?" },
            { "Black. Mysterious. Possibly a spy.", "All that black. Who are we mourning?" },
            { "Crisp white. Brave, in a city made of puddles.", "White? In Port Aurora? The puddles have been notified." },
            { "Denim blue never misses.", "Denim colour. Very... denim." },
            { "Olive's classy. Very 'I know words about wine.'", "Olive. Like a snack nobody ordered." },
            { "Charcoal. Understated. Expensive-looking.", "Charcoal. Very 'my favourite colour is weather.'" },
            { "That brick red is warm. Like a fireplace with opinions.", "Brick red. Are you part of the building?" },
            { "Khaki! Safari-ready.", "Khaki. You look like you're about to give me a museum tour." },
        };

        static readonly string[] VainTail = { " Mine's better, but nice.", " I wore it first, though.", " Not bad. Not me, but not bad." };

        static bool Bright(int c) => c == 0 || c == 2 || c == 4 || c == 5 || c == 6;
        static bool Dark(int c) => c == 7 || c == 9 || c == 11;
        static string Name(int c) => PlayerProfile.ClothColours[((c % PlayerProfile.ClothColours.Length) + PlayerProfile.ClothColours.Length) % PlayerProfile.ClothColours.Length].name.ToLowerInvariant();

        static bool Clashes(int a, int b)
        {
            if (a == b) return false;
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            // magenta+lime, sunset+violet, magenta+sunset, lime+violet, cobalt+sunset, teal+magenta
            return (lo == 0 && hi == 5) || (lo == 2 && hi == 4) || (lo == 0 && hi == 2) || (lo == 4 && hi == 5) || (lo == 2 && hi == 6) || (lo == 0 && hi == 1);
        }

        /// <summary>
        /// A comment on `o`. Roast or compliment from the speaker's traits (and `rng`); `weather` and `hour` let them
        /// notice a puffer in a heatwave or a sun hat at midnight. Allocates the string (once per comment, not per frame).
        /// </summary>
        public static string Comment(Outfit o, in NpcPersona p, ref NpcRng rng, WeatherFeel weather, float hour, out OutfitRemark kind, out bool roast)
        {
            o = Wardrobe.Clean(o);
            float roastChance = Clamp(0.22f + p.Humour * 0.35f + p.Temper * 0.3f - p.Warmth * 0.3f, 0.1f, 0.85f);
            roast = rng.Chance(roastChance);
            bool night = hour >= 21f || hour < 5f;
            var specials = new List<(OutfitRemark, string)>(4);

            // Clothes against the weather or the clock.
            bool hot = weather == WeatherFeel.Hot, cold = weather == WeatherFeel.Cold || weather == WeatherFeel.Windy;
            if (hot && o.Jacket && o.JacketKind == 2) specials.Add((OutfitRemark.WeatherMismatch, "A puffer? In THIS heat? You're going to come out of there medium-rare."));
            if (hot && o.Hat == 1) specials.Add((OutfitRemark.WeatherMismatch, "A beanie in a heatwave. That's not a hat, that's a slow cooker."));
            if (cold && o.Top == 3 && !o.Jacket) specials.Add((OutfitRemark.WeatherMismatch, "Tank top in the fog? Somebody skipped the forecast."));
            if (cold && (o.Bottom == 1 || o.Bottom == 3)) specials.Add((OutfitRemark.WeatherMismatch, "Shorts, in this weather? The fog would like a word with you."));
            if (night && o.Hat == 4) specials.Add((OutfitRemark.WeatherMismatch, "A sun hat at night? Protecting yourself from the moon?"));
            if (weather == WeatherFeel.Wet && (o.TopColour == 3 || o.TopColour == 8)) specials.Add((OutfitRemark.WeatherMismatch, "Wearing " + Name(o.TopColour) + " in the rain. You really trust the puddles, huh?"));

            // Pairings.
            if (o.Top == 2 && (o.Bottom == 1 || o.Bottom == 3)) specials.Add((OutfitRemark.Combo, "Business on top, pickup game on the bottom. Ready for anything."));
            if (o.Bottom == 3 && o.Shoes == 2) specials.Add((OutfitRemark.Combo, "Board shorts and leather lace-ups. Beach meeting? Business surf?"));
            if (o.Top == 5 && o.Shoes == 1) specials.Add((OutfitRemark.Combo, "A dress and work boots. Elegant, but could also fix a sink. Love that."));
            if (o.Top == 3 && o.Jacket && o.JacketKind == 2) specials.Add((OutfitRemark.Combo, "A tank top under a puffer? Is it hot or cold? Pick a season!"));
            if (o.Top == 4 && o.Hat == 1) specials.Add((OutfitRemark.Combo, "Hoodie AND a beanie. Double hood. Maximum cosy."));
            if (o.Hat == 4 && o.Bottom == 3) specials.Add((OutfitRemark.Combo, "Sun hat and board shorts. You're on vacation and we're all just in it."));
            if (o.Shoes == 3 && o.Bottom == 3) specials.Add((OutfitRemark.Combo, "Block heels with board shorts. Fashion is a free country."));
            if (o.Hat == 3 && o.Jacket && o.JacketKind == 3) specials.Add((OutfitRemark.Combo, "Bucket hat and a work vest. You look like you're about to tell me fish facts."));
            if (o.Hat == 2 && o.Jacket && o.JacketKind == 4) specials.Add((OutfitRemark.Combo, "Bomber and a cap. Very 'I have a podcast.'"));
            if (o.Top == 2 && o.Shoes == 2) specials.Add((OutfitRemark.Combo, roast ? "Shirt and lace-ups. You look like you're here to fire me." : "Shirt and lace-ups. Somebody's ready to sign things."));
            if (o.Jacket && o.JacketKind == 1 && o.BottomColour == 9 && o.Bottom == 0) specials.Add((OutfitRemark.Combo, roast ? "Double denim. Bold. Brave. Possibly a cry for help." : "Double denim, done right. That's rare. That's art."));

            // Colour stories.
            int top = o.Jacket ? o.JacketColour : o.TopColour;
            bool allSame = o.TopColour == o.BottomColour && (!o.Jacket || o.JacketColour == o.TopColour);
            if (allSame) specials.Add((OutfitRemark.Matching, roast
                ? "Everything's " + Name(o.TopColour) + ". Did you get dressed in the dark, in a " + Name(o.TopColour) + " room?"
                : "Matching top to bottom in " + Name(o.TopColour) + ". Committed. Iconic. Possibly a uniform."));
            else if (Dark(o.TopColour) && Dark(o.BottomColour) && (!o.Jacket || Dark(o.JacketColour)))
                specials.Add((OutfitRemark.AllDark, roast ? "Head to toe dark. You look like the night shift at a heist." : "All dark, all business. Very after-hours."));
            else if (Clashes(top, o.BottomColour))
                specials.Add((OutfitRemark.Clash, roast
                    ? Cap(Name(top)) + " and " + Name(o.BottomColour) + ". My eyes would like to file a complaint."
                    : Cap(Name(top)) + " and " + Name(o.BottomColour) + "? That shouldn't work. It works. I'm upset about it."));

            string line;
            if (specials.Count > 0 && rng.Chance(0.7f))
            {
                var s = specials[rng.Below(specials.Count)];
                kind = s.Item1; line = s.Item2;
            }
            else
            {
                // One item or one colour.
                int k = rng.Below(o.Hat > 0 ? 6 : 5);
                if (k == 0 || (k == 1 && !o.Jacket)) { kind = OutfitRemark.Item; line = Pick(roast ? TopRoast[o.Top] : TopNice[o.Top], ref rng); }
                else if (k == 1) { kind = OutfitRemark.Item; line = Pick(roast ? JacketRoast[o.JacketKind] : JacketNice[o.JacketKind], ref rng); }
                else if (k == 2) { kind = OutfitRemark.Item; line = Pick(roast ? BottomRoast[o.Bottom] : BottomNice[o.Bottom], ref rng); }
                else if (k == 3) { kind = OutfitRemark.Item; line = Pick(roast ? ShoeRoast[o.Shoes] : ShoeNice[o.Shoes], ref rng); }
                else if (k == 5) { kind = OutfitRemark.Item; line = Pick(roast ? HatRoast[o.Hat] : HatNice[o.Hat], ref rng); }
                else { kind = OutfitRemark.Colour; line = Colour[Wrap(top, 14), roast ? 1 : 0]; }
            }
            if (!roast && p.Vanity > 0.72f && rng.Chance(0.5f)) line += VainTail[rng.Below(VainTail.Length)];
            return line;
        }

        static string Pick(string[] options, ref NpcRng rng) => options.Length == 0 ? "Nice look." : options[rng.Below(options.Length)];
        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        static int Wrap(int v, int n) => ((v % n) + n) % n;

        /// <summary>Every fixed outfit line (for the content tests).</summary>
        public static IEnumerable<string> FixedLines()
        {
            foreach (var g in new[] { TopNice, TopRoast, JacketNice, JacketRoast, BottomNice, BottomRoast, ShoeNice, ShoeRoast, HatNice, HatRoast })
                foreach (var arr in g) foreach (var s in arr) yield return s;
            for (int i = 0; i < Colour.GetLength(0); i++) { yield return Colour[i, 0]; yield return Colour[i, 1]; }
        }

        /// <summary>A number that changes when the outfit does (callbacks: "new outfit?").</summary>
        public static int Hash(Outfit o) => o.GetHashCode() ^ (o.ShoeColour * 7919) ^ (o.HatColour * 104729) ^ (o.JacketColour * 1299709);
    }
}
