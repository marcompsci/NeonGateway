using System;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 phone pages: FRIENDS (each friend's level, progress, perks and what they're up to; TEXT opens their
    /// Messages thread), the invite card added to a Messages thread (pick a hangout; their reply shows underneath),
    /// CHALLENGES (today's three, the week's one, the streak) and DOG (your dog, or the way to the shelter).
    /// </summary>
    public sealed partial class PhoneUI
    {
        static readonly Color FriendGreen = new Color(0.45f, 1f, 0.6f);

        // MARK: Messages: the invite card

        void BuildMessagesSocial()
        {
            if (!(openThread is ContactID c)) return;
            var f = (FriendID)(int)c;
            var s = game.Social;
            var profile = Friends.Of(f);
            int level = Friends.Level(s, f);
            var card = Card(FriendGreen);
            Ui.Heading(card, $"Hang out with {profile.First}", FriendGreen, 28);
            Ui.Body(card, $"{Friends.Title(level)} (level {level}).  Free from {HourText(profile.FreeFrom)} to {HourText(profile.FreeTo)}.  Favourite: {profile.Favourite.Label().ToLowerInvariant()}.", 20);
            if (s.Active != null)
            {
                Ui.Body(card, s.Active.Friend == f ? $"You're out with {profile.First}: {s.Active.Kind.Label().ToLowerInvariant()} at {s.Active.Kind.Where()}." : $"You're out with {Friends.Of(s.Active.Friend).First} right now.", 22, Ui.Cream);
                if (s.Active.Friend == f) Ui.Button(card, "END THE HANGOUT", Ui.Dim, () => { Say(game.EndHangout()); Open(App.Messages); }, 22, 56);
            }
            else
            {
                var gridRt = Ui.Rect("Invites", card);
                var grid = gridRt.gameObject.AddComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2(330, 58); grid.spacing = new Vector2(10, 10);
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 3;
                Ui.Size(gridRt.gameObject.AddComponent<LayoutElement>(), 2 * 68);
                foreach (var k in Friends.Kinds)
                {
                    var kind = k;
                    var why = Friends.CanInvite(s, game.Session.Progress, f, k, game.Hour);
                    string label = k.Label().ToUpperInvariant() + (why == Friends.Refusal.WrongTime ? " (8 PM+)" : why == Friends.Refusal.Busy ? " (BUSY)" : "");
                    new NeonButton(gridRt, label, why == null ? Ui.Gold : Ui.Dim, () => { var reply = game.InviteFriend(f, kind); Open(App.Messages); Say(reply); }, 19);
                }
            }
            var reply0 = game.FriendReplies[(int)f];
            if (!string.IsNullOrEmpty(reply0))
            {
                var bubble = Card(new Color(0.45f, 1f, 0.6f, 0.6f));
                Ui.Body(bubble, $"{profile.First}: \"{reply0}\"", 22, Ui.Cream);
            }
        }

        static string HourText(float h)
        {
            int hh = (int)h % 24;
            return hh == 0 ? "midnight" : hh == 12 ? "noon" : hh < 12 ? $"{hh} am" : $"{hh - 12} pm";
        }

        /// <summary>For the smoke test: tap an invite button in a thread.</summary>
        public string ScriptInvite(FriendID f, HangoutKind k)
        {
            OpenMessages((ContactID)(int)f);
            var reply = game.InviteFriend(f, k);
            Open(App.Messages);
            return reply;
        }

        // MARK: Friends

        void BuildFriends()
        {
            var s = game.Social;
            var top = Card(FriendGreen);
            Ui.Heading(top, "Friends", FriendGreen, 32);
            Ui.Body(top, "Text a friend from Messages to hang out: shoot hoops, train at the beach gym, fish off the pier, eat at the Satellite Diner or go to the night car meet. Friendships grow with every hangout and unlock perks.", 21);
            if (s.Active != null)
            {
                var a = s.Active;
                var f0 = Friends.Of(a.Friend);
                string stage = a.Now == Hangout.Stage.Coming ? "on the way to you" : a.Now == Hangout.Stage.Activity ? "joining in" : "with you";
                Ui.Fact(top, "Out with", $"{f0.First}, {stage}", Ui.Good);
                Ui.Fact(top, "Plan", $"{a.Kind.Label()} at {a.Kind.Where()}");
                var row = Ui.Row(top, 60, 10);
                Ui.Size(Ui.Button(row.transform, "SET GPS", Ui.Gold, () => { game.SetWaypoint(Friends.Spot(a.Kind)); Say($"GPS set: {a.Kind.Where()}."); }, 22, 56).Rt, -1, -1, 1);
                Ui.Size(Ui.Button(row.transform, "END HANGOUT", Ui.Dim, () => { Say(game.EndHangout()); Open(App.Friends); }, 22, 56).Rt, -1, -1, 1);
            }
            foreach (var f in Friends.Ids)
            {
                var id = f;
                var pr = Friends.Of(f);
                int level = Friends.Level(s, f);
                var card = Card(level >= 3 ? Ui.Gold : FriendGreen);
                var row = Ui.Row(card, 64, 12);
                var name = Ui.Label(row.transform, $"{pr.Name}\n<size=19><color=#FFFFFF99>{Inbox.ContactOf((ContactID)(int)f).Role}</color></size>", 26, Ui.Cream);
                Ui.Size(name, -1, -1, 1);
                var text = Ui.Button(row.transform, "TEXT", FriendGreen, () => OpenMessages((ContactID)(int)id), 22, 58);
                Ui.Size(text.Rt, -1, 150, 0);
                var next = Friends.Next(s, f);
                Ui.Fact(card, Friends.Title(level), next != null ? $"level {level}  ·  {next.Value.into}/{next.Value.need} to the next" : $"level {level} (top)", level >= 3 ? Ui.Gold : Ui.Good, 22);
                Ui.Fact(card, "Hangouts", $"{s.Hangouts[(int)f]}  ·  free {HourText(pr.FreeFrom)}-{HourText(pr.FreeTo)}", null, 20);
                foreach (var (l, perk) in Friends.Perks(f))
                    Ui.Body(card, (level >= l ? "<color=#73FF99>UNLOCKED</color>  " : $"<color=#FFFFFF66>LEVEL {l}</color>  ") + perk, 20, level >= l ? Ui.Cream : Ui.Dim);
            }
        }

        // MARK: Challenges

        /// <summary>Rows shown in the Challenges app last (the smoke test reads it).</summary>
        public int ChallengesShown { get; private set; }

        void BuildChallenges()
        {
            var p = game.Session.Progress;
            var s = game.Social;
            var b = s.Board;
            int day = Bootstrap.Today;
            Challenges.Refresh(b, p, s, day);
            ChallengesShown = 0;
            var top = Card(Ui.Gold);
            Ui.Heading(top, b.Streak > 0 ? $"Challenges  ·  {b.Streak}-day streak" : "Challenges", Ui.Gold, 32);
            Ui.Body(top, Challenges.StreakText(b, day), 21, Ui.Cream);
            var mile = Challenges.NextMilestone(b);
            if (mile != null) Ui.Body(top, $"Next streak bonus at {mile.Value.days} days: {Ui.Credits(mile.Value.bonus)}. Missed days never cost you anything.", 19);
            Ui.Heading(pageContent, "Today", Ui.Magenta, 26);
            for (int i = 0; i < ChallengeBoard.DailyCount; i++) ChallengeRow(b.Daily[i], p, s);
            if (b.Daily[0].Done && b.Daily[1].Done && b.Daily[2].Done) Ui.Body(pageContent, $"All three done today (+{Ui.Credits(Challenges.AllThreeBonus)} bonus). New ones tomorrow.", 20, Ui.Good);
            Ui.Heading(pageContent, "This week", Ui.Magenta, 26);
            ChallengeRow(b.Weekly, p, s);
            var stats = Card(Ui.Dim);
            Ui.Fact(stats, "Dailies done", b.DailiesDone.ToString(), null, 22);
            Ui.Fact(stats, "Weeklies done", b.WeekliesDone.ToString(), null, 22);
            Ui.Fact(stats, "Best streak", $"{b.BestStreak} days", null, 22);
            Ui.Fact(stats, "Earned from challenges", Ui.Credits(b.Paid), Ui.Gold, 22);
        }

        void ChallengeRow(ChallengeSlot slot, PlayerProgress p, SocialState s)
        {
            if (slot.Def < 0) return;
            ChallengesShown++;
            var d = Challenges.All[slot.Def];
            var card = Card(slot.Done ? Ui.Good : Ui.Gold);
            var row = Ui.Row(card, 44, 10);
            var t = Ui.Label(row.transform, (slot.Done ? "DONE  " : "") + d.Text, 24, slot.Done ? Ui.Good : Ui.Cream);
            Ui.Size(t, -1, -1, 1);
            var r = Ui.Label(row.transform, $"+{Ui.Credits(d.Reward)}", 22, Ui.Gold, TextAnchor.MiddleRight);
            Ui.Size(r, -1, 140, 0);
            double frac = d.Goal > 0 ? Challenges.Progress(slot, p, s) / d.Goal : 1;
            var bar = Ui.Panel(card, "Bar", new Color(1, 1, 1, 0.08f), null, false);
            Ui.Size(bar, 14);
            var fill = Ui.Rect("Fill", bar.rectTransform).gameObject.AddComponent<Image>();
            fill.color = slot.Done ? Ui.Good : Ui.Gold;
            fill.raycastTarget = false;
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)frac), 1);
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            Ui.Body(card, Challenges.ProgressText(slot, p, s), 19);
        }

        // MARK: Dog

        void BuildDog()
        {
            var s = game.Social;
            var top = Card(new Color(1f, 0.62f, 0.25f));
            if (!s.HasDog)
            {
                Ui.Heading(top, "No dog yet", new Color(1f, 0.62f, 0.25f), 32);
                Ui.Body(top, $"The {Pets.ShelterName} on Harbor Avenue has dogs looking for a home (adoption fee {Ui.Credits(Pets.AdoptionFee)}, to the shelter). Walk up to the door to meet them.", 22, Ui.Cream);
                Ui.Button(top, "SET GPS TO THE SHELTER", Ui.Gold, () => { game.SetWaypoint(SocialSpots.Shelter); Say("GPS set: the Tidewag Rescue House."); }, 22, 58);
                return;
            }
            var shape = Pets.Shape(s.Breed);
            Ui.Heading(top, s.DogName, new Color(1f, 0.62f, 0.25f), 34);
            Ui.Body(top, $"{shape.Name}, {Pets.Coat(s.Coat).Name.ToLowerInvariant()} coat. {shape.Blurb}", 21, Ui.Cream);
            Ui.Fact(top, "Bond", Pets.BondTitle(s.DogBond), Ui.Good);
            Ui.Fact(top, "Pats", s.DogPats.ToString());
            Ui.Fact(top, "Drives together", s.DogRides.ToString());
            Ui.Fact(top, "Where", s.DogAtHome ? $"Waiting at the {game.HomeNow.Spec().Name}" : game.DogRiding ? "In the car with you" : "With you");
            var row = Ui.Row(top, 60, 10);
            Ui.Size(Ui.Button(row.transform, s.DogAtHome ? "CALL OVER" : "LEAVE AT HOME", Ui.Gold, () => { Say(game.SetDogAtHome(!s.DogAtHome)); Open(App.Dog); }, 22, 56).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, s.DogSeat == 0 ? "RIDES: FRONT SEAT" : "RIDES: BACK SEAT", Ui.Teal, () => { game.SetDogSeat(1 - s.DogSeat); Open(App.Dog); }, 22, 56).Rt, -1, -1, 1);
            Ui.Body(pageContent, $"Walk up to {s.DogName} and tap PET. They follow you on foot, sit when you stop, stop to sniff now and then, and hop in when you get in a car (not on a bike: they catch up when you're back on foot).", 20);
        }
    }
}
