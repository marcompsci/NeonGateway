using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 phone pages from the life-sim side: LIFE (the four stats with what they do, the look you wear, the
    /// court, the pier's catch log, car-meet rep and rewards, the street event on now and the ones you've helped with),
    /// NEWS (The Tidewire), and the Business app's "this week" card (the market and the decision on offer, with the
    /// numbers and the lesson behind it). Registered in PhoneUI's app list and switch.
    /// </summary>
    public sealed partial class PhoneUI
    {
        /// <summary>Headlines on the News page last time (the smoke test reads it).</summary>
        public int NewsShown { get; private set; }

        void BuildLife()
        {
            var p = game.Session.Progress;
            var life = p.Life;
            double now = game.Session.Now;
            var stats = Card(Ui.Violet);
            Ui.Heading(stats, "Your stats", Ui.Violet, 32);
            Ui.Body(stats, "They grow by doing: run, train at the beach gym, drive, ride. Each level is a small bonus, and they stop at level 5 so nobody is out of reach.", 21);
            foreach (var s in LifeStats.AllCases)
            {
                int level = LifeStats.Level(life, s);
                var next = LifeStats.Next(life, s);
                string bar = new string('|', level) + new string('.', LifeStats.MaxLevel - level);
                Ui.Fact(stats, $"{s.Name()}  {bar}", next is (double into, double need) ? $"level {level} · {into:0}/{need:0} xp" : "level 5 · max", Ui.Teal, 24);
                Ui.Body(stats, LifeStats.Explain(s) + $"  Now: +{Mathf.RoundToInt((float)LifeStats.Bonus(life, s) * 100)}%.", 19);
            }
            double boost = Food.Boost(life, now);
            if (boost > 1) Ui.Body(stats, $"Food boost: sprints last {Mathf.RoundToInt((float)(boost - 1) * 100)}% longer for {life.BoostUntil - now:0} more seconds.", 21, Ui.Good);

            if (game.LifeEvent is StreetEvent e)
            {
                var ev = Card(Ui.Teal);
                Ui.Heading(ev, $"Now: {e.Title}", Ui.Teal, 28);
                Ui.Body(ev, StreetEvents.Brief(e) + $"  {e.TimeLeft:0} s left · pays about {Ui.Credits(e.Reward)}. Follow the teal beacon and the minimap diamond.", 21, Ui.Cream);
            }

            var look = Card(Ui.Sunset);
            Ui.Heading(look, "Your look", Ui.Sunset, 28);
            var o = Wardrobe.Current(p);
            string Piece(ClothingSlot slot, int kind, int colour) => Wardrobe.Find(slot, kind) is ClothingItem it ? $"{it.Name} ({PlayerProfile.ClothColours[colour].name})" : "none";
            Ui.Body(look, $"{Piece(ClothingSlot.Top, o.Top, o.TopColour)}{(o.Jacket ? ", " + Piece(ClothingSlot.Jacket, o.JacketKind, o.JacketColour) : "")}, {Piece(ClothingSlot.Bottom, o.Bottom, o.BottomColour)}, {Piece(ClothingSlot.Shoes, o.Shoes, o.ShoeColour)}{(o.Hat > 0 ? ", " + Piece(ClothingSlot.Hat, o.Hat, o.HatColour) : "")}.", 21, Ui.Cream);
            Ui.Body(look, $"{life.Owned.Count} pieces owned. Change at any home's wardrobe; buy more at {Wardrobe.StoreName} (Harbor Avenue). Haircuts at {Barber.ShopName}, a block east.", 20);

            var play = Card(Ui.Gold);
            Ui.Heading(play, "Around town", Ui.Gold, 28);
            Ui.Fact(play, "Half-court: today · record", $"{(life.CourtDay == life.Day ? life.CourtDailyBest : 0)} · {life.CourtBest} pts", Ui.Cream, 22);
            Ui.Fact(play, "Baskets made · shots", $"{life.Baskets} · {life.Shots}", Ui.Cream, 22);
            Ui.Fact(play, "Workouts · best score", $"{life.Workouts} · {life.BestWorkout}", Ui.Cream, 22);
            Ui.Fact(play, "Meals · nights slept", $"{life.Meals} · {life.Sleeps}", Ui.Cream, 22);
            Ui.Fact(play, "Street events helped", StreetEvents.Done(life).ToString(), Ui.Cream, 22);

            var fish = Card(Ui.Teal);
            Ui.Heading(fish, $"Catch log  ·  {Fishing.Caught(life)} caught, {life.FishSold} sold ({Ui.Credits(life.FishEarned)})", Ui.Teal, 26);
            foreach (var s in Fishing.Species)
                Ui.Fact(fish, s.Name, life.FishLog.TryGetValue(s.Id, out var r) ? $"{r.Count} · best {r.Best:0.0} cm" : "not yet", Ui.Cream, 21);
            Ui.Body(fish, $"In the bag: {life.Bag.Count}/{Fishing.BagSize}, worth {Ui.Credits(Fishing.BagValue(life))} at {Fishing.ShopName}.", 20);

            var meet = Card(Ui.Magenta);
            Ui.Heading(meet, $"{CarMeet.Name}  ·  rep {life.MeetRep}", Ui.Magenta, 26);
            Ui.Body(meet, $"After 8 pm, drive one of your cars into a bay at the Ironside waterfront lot. Best showing: {(life.MeetBest > 0 ? $"{life.MeetBest} ({life.MeetBestCar})" : "none yet")}.", 20);
            foreach (var (rep, tag, reward) in CarMeet.Rewards)
                Ui.Fact(meet, reward, life.Has(tag) ? "UNLOCKED" : $"{rep} rep", life.Has(tag) ? Ui.Good : Ui.Dim, 20);
        }

        void BuildNews()
        {
            var life = game.Session.Progress.Life;
            var top = Card(Ui.Magenta);
            Ui.Heading(top, News.Outlet, Ui.Magenta, 34);
            Ui.Body(top, "Port Aurora's news, written from what happens in your city. Nothing here comes from the internet.", 20);
            NewsShown = 0;
            if (life.News.Count == 0) { Ui.Body(pageContent, "Quiet day. Check back soon.", 22, Ui.Cream); return; }
            for (int i = life.News.Count - 1; i >= 0; i--)
            {
                var n = life.News[i];
                var c = Card(n.Tag == "you" ? Ui.Gold : n.Tag == "business" ? Ui.Good : n.Tag == "sports" ? Ui.Sunset : Ui.Dim);
                Ui.Heading(c, n.Headline, Ui.Cream, 26);
                Ui.Body(c, n.Body, 20);
                Ui.Body(c, (n.Tag == "you" ? "ABOUT YOU" : n.Tag.ToUpperInvariant()), 16, Ui.Teal);
                NewsShown++;
            }
        }

        /// <summary>The Business app's card for this week's market and decision.</summary>
        void BusinessWeekCard()
        {
            var p = game.Session.Progress;
            var life = p.Life;
            if (life.MarketWeek < 0) return;
            int hustle = p.Skills.Level(Skill.Hustle);
            var c = Card(Ui.Sunset);
            int left = (int)Math.Ceiling(((life.MarketWeek + 1) * BusinessWeek.WeekSeconds - game.Session.Now) / Properties.SecondsPerHour);
            Ui.Heading(c, $"This week: {BusinessWeek.Title(life.Market)}", Ui.Sunset, 30);
            Ui.Body(c, BusinessWeek.Explain(life.Market) + $"  ({Math.Max(0, left)} business hours left this week.)", 21, Ui.Cream);
            foreach (var o in p.Properties)
            {
                double normal = Properties.ProfitPerHour(o.Kind, o.Level, hustle);
                double now = BusinessWeek.ProfitPerHour(life, o, hustle);
                if (Math.Abs(now - normal) < 0.5) continue;
                Ui.Fact(c, o.Kind.Spec().Name, $"{Ui.Credits(Mathf.RoundToInt((float)now))}/h (normally {Ui.Credits(Mathf.RoundToInt((float)normal))})", now >= normal ? Ui.Good : Ui.Danger, 21);
            }
            if (life.Helper || life.Marketing || life.PriceChange != 0)
                Ui.Body(c, $"Your decision this week: {(life.Helper ? "a helper" : life.Marketing ? "a marketing push" : life.PriceChange > 0 ? "prices up 15%" : "prices down 15%")} at the {life.DecisionFor.Spec().Name}.", 21, Ui.Teal);
            if (life.Offer >= 0 && Properties.Owned(life.OfferFor, p) is OwnedProperty owned)
            {
                var choice = (BusinessChoice)life.Offer;
                var d = Card(Ui.Gold);
                Ui.Heading(d, $"{owned.Kind.Spec().Name}: {BusinessWeek.ChoiceTitle(choice)}", Ui.Gold, 28);
                double before = BusinessWeek.ProfitPerHour(life, owned, hustle), after = BusinessWeek.ProfitPerHour(life, owned, hustle, choice);
                Ui.Fact(d, "Profit per business hour now", Ui.Credits(Mathf.RoundToInt((float)before)), Ui.Cream, 22);
                Ui.Fact(d, "If you say yes", Ui.Credits(Mathf.RoundToInt((float)after)), after >= before ? Ui.Good : Ui.Danger, 22);
                if (choice == BusinessChoice.Marketing)
                {
                    int cost = BusinessWeek.MarketingCost(owned.Kind);
                    double gain = after - before;
                    Ui.Fact(d, "Up-front cost", Ui.Credits(cost), Ui.Sunset, 22);
                    Ui.Body(d, gain > 0 ? $"It pays for itself after about {Math.Ceiling(cost / gain):0} business hours (of {Math.Max(0, left)} left this week)." : "It wouldn't pay for itself this week.", 20, Ui.Cream);
                }
                Ui.Body(d, BusinessWeek.Lesson(choice), 20);
                var row = Ui.Row(d, 66, 12);
                Ui.Size(Ui.Button(row.transform, "YES", Ui.Good, () => { Say(game.DecideBusiness(true)); Open(App.Business); }, 24, 62).Rt, -1, -1, 1);
                Ui.Size(Ui.Button(row.transform, "NO THANKS", Ui.Cream, () => { Say(game.DecideBusiness(false)); Open(App.Business); }, 24, 62).Rt, -1, -1, 1);
            }
            else if (p.Properties.Count == 0) Ui.Body(c, "Own a business and you'll get a decision to make each week.", 20);
        }
    }
}
