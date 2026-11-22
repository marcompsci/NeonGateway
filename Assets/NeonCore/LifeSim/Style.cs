using System;
using System.Collections.Generic;

namespace NeonCore
{
    public enum ClothingSlot { Top, Jacket, Bottom, Shoes, Hat }

    /// <summary>A piece of clothing the store sells (any colour of the palette, same price).</summary>
    public readonly struct ClothingItem
    {
        public readonly string Id, Name, Blurb;
        public readonly ClothingSlot Slot;
        /// <summary>Index into the game's enum for the slot (TopKind, JacketKind, BottomKind, ShoeKind, HatKind).</summary>
        public readonly int Kind;
        public readonly int Price;

        public ClothingItem(string id, string name, ClothingSlot slot, int kind, int price, string blurb)
        {
            Id = id; Name = name; Slot = slot; Kind = kind; Price = price; Blurb = blurb;
        }
    }

    /// <summary>
    /// Loom &amp; Lantern, the clothing store on Harbor Avenue: buy clothes (a style in a colour) for credits, try them on
    /// first, then wear any mix of what you own at home or in the store. What you own is saved as "itemId/colour".
    /// </summary>
    public static class Wardrobe
    {
        public const string StoreName = "Loom & Lantern";

        public static readonly IReadOnlyList<ClothingItem> Catalogue = new[]
        {
            new ClothingItem("top.tee", "Heavy tee", ClothingSlot.Top, 0, 80, "Thick cotton, boxy fit."),
            new ClothingItem("top.long", "Long-sleeve tee", ClothingSlot.Top, 1, 110, "For the foggy mornings."),
            new ClothingItem("top.shirt", "Button-up shirt", ClothingSlot.Top, 2, 160, "Smart enough for the bank, loose enough for the street."),
            new ClothingItem("top.tank", "Training tank", ClothingSlot.Top, 3, 70, "Gym days and beach days."),
            new ClothingItem("top.hoodie", "Pullover hoodie", ClothingSlot.Top, 4, 180, "Warm, roomy, a pocket for everything."),
            new ClothingItem("top.dress", "Day dress", ClothingSlot.Top, 5, 220, "Easy and bright."),
            new ClothingItem("jacket.classic", "Coach jacket", ClothingSlot.Jacket, 0, 260, "A light zip jacket that goes with anything."),
            new ClothingItem("jacket.denim", "Denim jacket", ClothingSlot.Jacket, 1, 240, "Gets better every year you wear it."),
            new ClothingItem("jacket.puffer", "Puffer", ClothingSlot.Jacket, 2, 320, "Quilted and warm for night drives."),
            new ClothingItem("jacket.vest", "Work vest", ClothingSlot.Jacket, 3, 150, "Pockets for keys, phone and receipts."),
            new ClothingItem("jacket.bomber", "Bomber", ClothingSlot.Jacket, 4, 300, "Ribbed cuffs, satin shine."),
            new ClothingItem("bottom.trousers", "Straight trousers", ClothingSlot.Bottom, 0, 140, "Everyday trousers."),
            new ClothingItem("bottom.shorts", "Court shorts", ClothingSlot.Bottom, 1, 90, "Made for the half-court."),
            new ClothingItem("bottom.skirt", "A-line skirt", ClothingSlot.Bottom, 2, 120, "Knee length, swishy."),
            new ClothingItem("bottom.board", "Board shorts", ClothingSlot.Bottom, 3, 100, "Quick-dry, for the beach and the pier."),
            new ClothingItem("shoes.sneaker", "Court sneakers", ClothingSlot.Shoes, 0, 150, "Grippy soles for skating and shooting hoops."),
            new ClothingItem("shoes.boot", "Work boots", ClothingSlot.Shoes, 1, 190, "Steel-free, stomp-ready."),
            new ClothingItem("shoes.dress", "Leather lace-ups", ClothingSlot.Shoes, 2, 210, "For meetings with the bank."),
            new ClothingItem("shoes.heel", "Block heels", ClothingSlot.Shoes, 3, 200, "Comfortable enough to walk the boardwalk."),
            new ClothingItem("hat.beanie", "Knit beanie", ClothingSlot.Hat, 1, 60, "Fog-proof."),
            new ClothingItem("hat.cap", "Six-panel cap", ClothingSlot.Hat, 2, 55, "Curved brim, plain front."),
            new ClothingItem("hat.bucket", "Bucket hat", ClothingSlot.Hat, 3, 70, "Sun on the pier, rain on the street."),
            new ClothingItem("hat.sun", "Wide sun hat", ClothingSlot.Hat, 4, 85, "Beach shade you can wear."),
        };

        public static int Colours => PlayerProfile.ClothColours.Length;

        public static ClothingItem? Find(string id)
        {
            foreach (var c in Catalogue) if (c.Id == id) return c;
            return null;
        }

        public static ClothingItem? Find(ClothingSlot slot, int kind)
        {
            foreach (var c in Catalogue) if (c.Slot == slot && c.Kind == kind) return c;
            return null;
        }

        public static string Key(string id, int colour) => id + "/" + colour;

        public static bool Owns(LifeState life, string id, int colour) => life.Owned.Contains(Key(id, colour));

        /// <summary>Owned (or free: no jacket, no hat) for this slot, kind and colour.</summary>
        public static bool Owns(LifeState life, ClothingSlot slot, int kind, int colour)
        {
            if (slot == ClothingSlot.Hat && kind == 0) return true;
            return Find(slot, kind) is ClothingItem item && Owns(life, item.Id, colour);
        }

        /// <summary>Every part of the outfit is owned (no jacket and no hat are always fine).</summary>
        public static bool OwnsAll(LifeState life, Outfit o) =>
            Owns(life, ClothingSlot.Top, o.Top, o.TopColour) && (!o.Jacket || Owns(life, ClothingSlot.Jacket, o.JacketKind, o.JacketColour)) &&
            Owns(life, ClothingSlot.Bottom, o.Bottom, o.BottomColour) && Owns(life, ClothingSlot.Shoes, o.Shoes, o.ShoeColour) &&
            Owns(life, ClothingSlot.Hat, o.Hat, o.HatColour);

        public enum Refusal { NoSuchItem, AlreadyOwned, NotEnoughCredits, NotOwned }

        public static string Message(this Refusal r)
        {
            switch (r)
            {
                case Refusal.AlreadyOwned: return "You already own that.";
                case Refusal.NotEnoughCredits: return "Not enough cash for that.";
                case Refusal.NotOwned: return "Buy it first.";
                default: return "The store doesn't sell that.";
            }
        }

        /// <summary>Buys a style in a colour. Null when bought.</summary>
        public static Refusal? Buy(PlayerProgress p, string id, int colour, double now = 0)
        {
            if (!(Find(id) is ClothingItem item) || colour < 0 || colour >= Colours) return Refusal.NoSuchItem;
            var life = p.Life;
            if (Owns(life, id, colour)) return Refusal.AlreadyOwned;
            if (p.Credits < item.Price) return Refusal.NotEnoughCredits;
            p.Credits -= item.Price;
            p.Books.Record(-item.Price, LedgerCategory.Lifestyle, $"{item.Name} ({PlayerProfile.ClothColours[colour].name})", now);
            life.Owned.Add(Key(id, colour));
            life.OutfitsBought++;
            return null;
        }

        /// <summary>What the player has on now (from the profile when nothing was picked yet).</summary>
        public static Outfit Current(PlayerProgress p)
        {
            if (p.Life.HasOutfit) return p.Life.Worn;
            return FromProfile(p.Profile ?? new PlayerProfile());
        }

        /// <summary>The created player's clothes as an outfit (a black coach jacket and sneakers, like the default look).</summary>
        public static Outfit FromProfile(PlayerProfile profile)
        {
            var pr = profile.Normalized();
            return new Outfit
            {
                Top = pr.Top, TopColour = pr.TopColour,
                Jacket = pr.Jacket && pr.Top != 4 && pr.Top != 5, JacketKind = 0, JacketColour = 7,
                Bottom = pr.Bottom, BottomColour = pr.BottomColour,
                Shoes = 0, ShoeColour = pr.ShoeColour, Hat = 0, HatColour = 7,
            };
        }

        /// <summary>The clothes the player already has on become theirs (new saves, and saves from before round 6).</summary>
        public static void Seed(PlayerProgress p)
        {
            var life = p.Life;
            var o = Current(p);
            void Give(ClothingSlot slot, int kind, int colour)
            {
                if (Find(slot, kind) is ClothingItem item && !Owns(life, item.Id, colour)) life.Owned.Add(Key(item.Id, colour));
            }
            Give(ClothingSlot.Top, o.Top, o.TopColour);
            if (o.Jacket) Give(ClothingSlot.Jacket, o.JacketKind, o.JacketColour);
            Give(ClothingSlot.Bottom, o.Bottom, o.BottomColour);
            Give(ClothingSlot.Shoes, o.Shoes, o.ShoeColour);
            if (o.Hat > 0) Give(ClothingSlot.Hat, o.Hat, o.HatColour);
            life.Worn = o;
            life.HasOutfit = true;
        }

        /// <summary>Puts on an outfit made of owned clothes. The profile's own clothing fields follow (board shorts are
        /// "shorts" there), so the old look code still dresses the player sensibly.</summary>
        public static Refusal? Wear(PlayerProgress p, Outfit o)
        {
            o = Clean(o);
            if (!OwnsAll(p.Life, o)) return Refusal.NotOwned;
            p.Life.Worn = o;
            p.Life.HasOutfit = true;
            if (p.Profile != null)
            {
                p.Profile.Top = o.Top;
                p.Profile.TopColour = o.TopColour;
                p.Profile.Jacket = o.Jacket;
                p.Profile.Bottom = o.Bottom == 3 ? 1 : o.Bottom;
                p.Profile.BottomColour = o.BottomColour;
                p.Profile.ShoeColour = o.ShoeColour;
            }
            return null;
        }

        static int Wrap(int v, int n) => ((v % n) + n) % n;

        /// <summary>Indices in range; no jacket over a hoodie or a dress.</summary>
        public static Outfit Clean(Outfit o)
        {
            int c = Colours;
            o.Top = Wrap(o.Top, 6); o.TopColour = Wrap(o.TopColour, c);
            o.JacketKind = Wrap(o.JacketKind, 5); o.JacketColour = Wrap(o.JacketColour, c);
            if (o.Top == 4 || o.Top == 5) o.Jacket = false;
            o.Bottom = Wrap(o.Bottom, 4); o.BottomColour = Wrap(o.BottomColour, c);
            o.Shoes = Wrap(o.Shoes, 4); o.ShoeColour = Wrap(o.ShoeColour, c);
            o.Hat = Wrap(o.Hat, 5); o.HatColour = Wrap(o.HatColour, c);
            return o;
        }

        /// <summary>What buying everything in `o` that isn't owned yet would cost.</summary>
        public static int CostToComplete(LifeState life, Outfit o)
        {
            int sum = 0;
            void Add(ClothingSlot slot, int kind, int colour)
            {
                if (Owns(life, slot, kind, colour)) return;
                if (Find(slot, kind) is ClothingItem item) sum += item.Price;
            }
            Add(ClothingSlot.Top, o.Top, o.TopColour);
            if (o.Jacket) Add(ClothingSlot.Jacket, o.JacketKind, o.JacketColour);
            Add(ClothingSlot.Bottom, o.Bottom, o.BottomColour);
            Add(ClothingSlot.Shoes, o.Shoes, o.ShoeColour);
            Add(ClothingSlot.Hat, o.Hat, o.HatColour);
            return sum;
        }
    }

    /// <summary>Gull Point Clippers: a new hairstyle, a colour or a beard trim, paid per change.</summary>
    public static class Barber
    {
        public const string ShopName = "Gull Point Clippers";
        public const int CutPrice = 45, ColourPrice = 70, BeardPrice = 25;

        /// <summary>The created player's frame has a beard option (the curvy frame is always clean-shaven).</summary>
        public static bool BeardAllowed(PlayerProfile p) => p != null && p.Frame == 0;

        public static int Quote(PlayerProfile now, int hair, int colour, int beard)
        {
            if (now == null) return 0;
            int sum = 0;
            if (hair != now.Hair) sum += CutPrice;
            if (colour != now.HairColour) sum += ColourPrice;
            if (beard != now.Beard && BeardAllowed(now)) sum += BeardPrice;
            return sum;
        }

        public enum Refusal { NoProfile, NoChange, NotEnoughCredits }

        public static string Message(this Refusal r) =>
            r == Refusal.NoChange ? "That's the look you have now." : r == Refusal.NotEnoughCredits ? "Not enough cash for that." : "Make a player first.";

        /// <summary>Changes hair, colour and beard (indices into the profile's lists) and charges for what changed.</summary>
        public static Refusal? Apply(PlayerProgress p, int hair, int colour, int beard, double now = 0)
        {
            var pr = p.Profile;
            if (pr == null) return Refusal.NoProfile;
            hair = ((hair % PlayerProfile.HairStyles.Length) + PlayerProfile.HairStyles.Length) % PlayerProfile.HairStyles.Length;
            colour = ((colour % PlayerProfile.HairColours.Length) + PlayerProfile.HairColours.Length) % PlayerProfile.HairColours.Length;
            beard = BeardAllowed(pr) ? ((beard % PlayerProfile.Beards.Length) + PlayerProfile.Beards.Length) % PlayerProfile.Beards.Length : pr.Beard;
            int price = Quote(pr, hair, colour, beard);
            if (price == 0) return Refusal.NoChange;
            if (p.Credits < price) return Refusal.NotEnoughCredits;
            p.Credits -= price;
            p.Books.Record(-price, LedgerCategory.Lifestyle, $"{ShopName}: {PlayerProfile.HairStyles[hair].ToLowerInvariant()}", now);
            pr.Hair = hair;
            pr.HairColour = colour;
            pr.Beard = beard;
            p.Life.Haircuts++;
            return null;
        }
    }
}
