using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 7, phases 25-28, wired into the street loop (hooks called from GameFeatures.cs): friends you invite through
    /// Messages who walk over, go with you to the court, the gym, the pier, the diner or the night car meet and join in,
    /// with friendship levels and perks; the dog from the Tidewag Rescue House that follows you, rides in your car,
    /// stops for a pat and waits at home; photo stickers (UI/SocialPhoto.cs); and the daily / weekly challenges with
    /// HUD toasts. Rules are in NeonCore/Social; everything is saved in `PlayerProgress.Round7.Social` (schema 5).
    /// Per-frame work is allocation-free (labels are cached; the follow brains work on structs).
    /// </summary>
    public sealed partial class Bootstrap
    {
        public enum SocialPrompt { None, Adopt, Pet, CallDog, Treat, Diner }

        public SocialPanels SocialUi { get; private set; }
        public SocialPhoto Decor { get; private set; }
        public SocialState Social => SocialState.Of(Session.Progress);
        public DogView DogView => dogView;
        public DogSim DogNow => dog;
        public HumanView FriendView => friendView;
        public Hangout ActiveHangout => Social.Active;
        public SocialPrompt SocialPromptNow => socialPrompt;
        /// <summary>The dog is in the car with you (drawn on a seat).</summary>
        public bool DogRiding => dogView != null && dog.Mode == DogMode.InCar && dogView.Visible;
        public bool FriendRiding => friendRiding;
        public int ChallengesCompletedShown { get; private set; }
        /// <summary>The last reply a friend texted back (Messages shows it under the invite buttons).</summary>
        public readonly string[] FriendReplies = new string[SocialState.FriendCount];
        /// <summary>The smoke test turns the challenge payouts on (they're off in it otherwise so exact credit checks hold).</summary>
        public static bool ScriptSocial;
        /// <summary>Shifts the calendar day (the smoke test steps into tomorrow).</summary>
        public static int DayShift;
        public static int Today => GameSession.Today + DayShift;
        bool SocialFrozen => SocialUi != null && SocialUi.IsOpen;

        DogView dogView, previewDog;
        DogSim dog;
        HumanView friendView;
        WalkerSim walker;
        FriendID friendShown;
        bool dinerInside;
        bool friendRiding, friendLeaving, dogWasRiding, dogOnBike, raceIntelShown, sawBusy;
        float friendLeaveLeft, socialPromptClock, challengeClock, friendIdleClock, friendActClock;
        readonly Trail trail = new Trail();
        SplitMix64 socialRng = new SplitMix64(0xD06D06);
        SocialPrompt socialPrompt;
        int lastChallengeDay = int.MinValue, ridesCountedFor = -1;
        // What the activity started from (for the hangout's quality).
        int baseBaskets, baseWorkouts, baseFish, baseMeets, baseShots;
        string dogNameLabelFor;
        string petLabel, callLabel;
        static readonly string[] DinerLabels = MakeDinerLabels();
        const string AdoptLabel = "TIDEWAG RESCUE · ADOPT A DOG", TreatLabel = "BENNY'S TREAT · A FREE MEAL";

        static string[] MakeDinerLabels()
        {
            var a = new string[SocialState.FriendCount];
            for (int i = 0; i < a.Length; i++) a[i] = "EAT WITH " + Friends.All[i].First.ToUpperInvariant();
            return a;
        }

        void InitSocial()
        {
            SocialUi = new SocialPanels(menus, this);
            Decor = new SocialPhoto(transform, Photo, this);
            socialRng = new SplitMix64((ulong)Environment.TickCount | 3UL);
            MapPlaces.Register(PlaceKind.Shop, Pets.ShelterName, SocialSpots.Shelter, $"Dogs looking for a home (adoption fee ¢{Pets.AdoptionFee}, to the shelter).");
            MapPlaces.Register(PlaceKind.Food, "Satellite Diner counter", SocialSpots.Diner, "Eat with a friend (invite them from Messages).");
        }

        void CloseSocial()
        {
            SocialUi?.CloseSheet();
            Decor?.Close();
            EndHangoutNow();
            HidePreviewDog();
            if (dogView != null) dogView.Visible = false;
        }

        void ResetSocial()
        {
            CloseSocial();
            if (dogView != null) { dogView.Destroy(); dogView = null; }
            dog = new DogSim();
            ridesCountedFor = -1;
            raceIntelShown = false;
        }

        // MARK: Getting in and out (noticed every frame, however it happened: a door, a job, a respawn)

        bool wasInCar;

        void WatchCar()
        {
            bool inCar = City.CurrentVehicle != null;
            if (inCar == wasInCar) return;
            wasInCar = inCar;
            if (inCar) OnEnteredCar(City.CurrentVehicleIndex ?? -1);
            else OnExitedCar();
        }

        void OnEnteredCar(int index)
        {
            var s = Social;
            // A friend along for the hangout hops in too: round 8, round to the front passenger door and in beside you.
            if (friendView != null && s.Active != null && !friendLeaving)
            {
                if (s.Active.Now == Hangout.Stage.Coming) s.Active.Now = Hangout.Stage.Together;
                friendRiding = true;
                BoardFriend(ViewOf(index), true);
            }
            if (!s.HasDog || s.DogAtHome || dogView == null) return;
            bool bike = index >= 0 && index < City.Vehicles.Count && City.Vehicles[index].Model.IsMotorcycle();
            dogOnBike = bike;
            if ((dog.Position - City.PlayerPosition).Length > 12 * DogBrain.PPM) return;   // too far away to jump in
            DogBrain.Board(ref dog);
            if (!bike && ridesCountedFor != index) { ridesCountedFor = index; Pets.Ride(s); }
        }

        void OnExitedCar()
        {
            var at = City.Foot.Position;
            trail.Reset(at);
            if (friendRiding && friendView != null)
            {
                friendRiding = false;
                walker.Position = at + new Vec2(Math.Sin(City.Foot.Heading), -Math.Cos(City.Foot.Heading)) * (1.2 * Walker.PPM);
                walker.Speed = 0;
                friendView.Root.SetActive(true);
                // Round 8: out of the passenger door, round to your side.
                AlightFriend();
            }
            if (dog.Mode == DogMode.InCar)
            {
                var side = new Vec2(-Math.Sin(City.Foot.Heading), Math.Cos(City.Foot.Heading));
                DogBrain.Alight(ref dog, at + side * (0.9 * DogBrain.PPM), City.Foot.Heading);
                ridesCountedFor = -1;
            }
        }

        // MARK: While the street runs

        void StreetTickSocial(float dt)
        {
            if (State != Mode.Playing || City == null || Session.Progress.Profile == null) return;
            var s = Social;
            socialPromptClock -= dt;
            if (socialPromptClock <= 0) { socialPromptClock = 0.25f; RefreshSocialPrompt(); }
            challengeClock -= dt;
            if (challengeClock <= 0) { challengeClock = 1f; CheckChallenges(); }
            // Rook's race intel at the start of a race.
            if (Missions.Active && Missions.Def.Id == MissionID.StreetRace)
            {
                if (!raceIntelShown && Friends.RaceIntel(s)) { raceIntelShown = true; var intel = Friends.Intel(RaceSeries.IndexOf(Missions.Def)); if (intel != null) Hud.Toast(intel, Ui.Violet); }
            }
            else raceIntelShown = false;
        }

        void CheckChallenges()
        {
            if (SkipTitle && !ScriptSocial) return;
            var s = Social;
            var p = Session.Progress;
            int day = Today;
            if (s.Board.Day != day) lastChallengeDay = s.Board.Day;
            var news = Challenges.Check(s.Board, p, s, day, Session.Now);
            if (lastChallengeDay != s.Board.Day && lastChallengeDay != int.MinValue)
                Hud.Toast("NEW DAILY CHALLENGES  ·  see CHALLENGES on your phone", Ui.Teal);
            lastChallengeDay = s.Board.Day;
            if (!news.Any) return;
            ChallengesCompletedShown += news.Completed;
            if (news.LastDef >= 0)
            {
                var def = Challenges.All[news.LastDef];
                Hud.Toast($"{(def.Weekly ? "WEEKLY" : "CHALLENGE")} DONE: {def.Text}  +{Ui.Credits(def.Reward)}", Ui.Gold);
            }
            if (news.AllThree) Hud.Toast($"ALL THREE DAILIES DONE  +{Ui.Credits(Challenges.AllThreeBonus)}", Ui.Gold);
            if (news.StreakGrew && s.Board.Streak > 1) Hud.Toast($"{s.Board.Streak}-DAY STREAK", Ui.Sunset);
            if (news.Milestone > 0) Hud.Toast($"{news.Milestone}-DAY STREAK BONUS  ·  thanks for coming back!", Ui.Sunset);
            Hud.Caption("[Challenge chime]");
            Audio.MenuCue(Cue.Success);
            Haptics.Success();
            Session.Save();
        }

        /// <summary>The smoke test (and the phone) can run the challenge check right away.</summary>
        public void ScriptCheckChallenges() { challengeClock = 0; CheckChallenges(); }

        // MARK: Prompts

        void RefreshSocialPrompt()
        {
            socialPrompt = SocialPrompt.None;
            if (Frozen || Recovering > 0 || TaxiRiding || Skate.Active || Indoors || !City.IsOnFoot) { SocialUi.ShowPrompt(null, Prompt != LifePrompt.None); return; }
            var s = Social;
            var at = City.Foot.Position;
            if (s.Active != null && s.Active.Kind == HangoutKind.Diner && s.Active.Now == Hangout.Stage.Together && LifeSpots.Near(at, SocialSpots.Diner, 90))
                socialPrompt = SocialPrompt.Diner;
            else if (s.HasDog && !s.DogAtHome && dogView != null && dog.Mode != DogMode.InCar && (dog.Position - at).Length < 2.4 * DogBrain.PPM)
                socialPrompt = SocialPrompt.Pet;
            else if (s.HasDog && s.DogAtHome && dogView != null && dog.Mode == DogMode.AtHome && (dog.Position - at).Length < 3.5 * DogBrain.PPM)
                socialPrompt = SocialPrompt.CallDog;
            else if (!s.HasDog && LifeSpots.Near(at, SocialSpots.Shelter, 80))
                socialPrompt = SocialPrompt.Adopt;
            else if (Friends.FreeMealReady(s, Today) && LifeSpots.Near(at, Food.Vendors[0].At, 80))
                socialPrompt = SocialPrompt.Treat;
            SocialUi.ShowPrompt(SocialLabel(socialPrompt), Prompt != LifePrompt.None);
        }

        string SocialLabel(SocialPrompt k)
        {
            var s = Social;
            if (s.HasDog && !ReferenceEquals(dogNameLabelFor, s.DogName))
            {
                dogNameLabelFor = s.DogName;
                petLabel = "PET " + s.DogName.ToUpperInvariant();
                callLabel = "CALL " + s.DogName.ToUpperInvariant();
            }
            switch (k)
            {
                case SocialPrompt.Adopt: return AdoptLabel;
                case SocialPrompt.Pet: return petLabel;
                case SocialPrompt.CallDog: return callLabel;
                case SocialPrompt.Treat: return TreatLabel;
                case SocialPrompt.Diner: return DinerLabels[(int)s.Active.Friend];
                default: return null;
            }
        }

        /// <summary>The social prompt's button (or the smoke test).</summary>
        public void UseSocialPrompt()
        {
            var k = socialPrompt;
            socialPrompt = SocialPrompt.None;
            SocialUi.ShowPrompt(null, false);
            switch (k)
            {
                case SocialPrompt.Adopt: OpenShelter(); break;
                case SocialPrompt.Pet: PetDog(); break;
                case SocialPrompt.CallDog: CallDog(); break;
                case SocialPrompt.Treat: Hud.Toast(BennyTreat(), Ui.Good); break;
                case SocialPrompt.Diner: StartDiner(); break;
            }
        }

        /// <summary>A social sheet closed: back to the street.</summary>
        public void SocialSheetClosed()
        {
            HidePreviewDog();
            if (State == Mode.Playing && !Indoors && !LifeBusy && !Phone.IsOpen && !Pause.IsOpen) Controls.SetVisible(true);
            Camera.Snap();
        }

        // MARK: Friends and hangouts (phase 25)

        /// <summary>Texts a friend an invite. Returns their reply (and remembers it for the thread).</summary>
        public string InviteFriend(FriendID f, HangoutKind k)
        {
            var s = Social;
            var r = Friends.Invite(s, Session.Progress, f, k, hour, Session.Now);
            string reply = Friends.Reply(f, k, r);
            FriendReplies[(int)f] = reply;
            if (r != null) return reply;
            SpawnFriend(f);
            SetWaypoint(Friends.Spot(k));
            Hud.Toast($"{Friends.Of(f).First.ToUpperInvariant()} IS ON THE WAY  ·  then head to {k.Where()} (GPS set)", Ui.Good);
            Audio.MenuCue(Cue.Pickup);
            Haptics.Selection();
            return reply;
        }

        void SpawnFriend(FriendID f)
        {
            ReleaseFriend();
            friendShown = f;
            friendLeaving = false;
            friendView = humanPool.Get(FriendLooks.Of(f));
            friendView.TrustSpeed = true;
            friendView.SmoothYaw = true;
            var at = City.PlayerPosition;
            trail.Reset(City.IsOnFoot ? City.Foot.Position : at);
            if (!City.IsOnFoot)
            {
                // You're driving: they're waiting at the kerb and hop in (the HUD says so) - round 8: already in the seat.
                friendRiding = true;
                walker = new WalkerSim { Position = at };
                Social.Active.Now = Hangout.Stage.Together;
                BoardFriend(ViewOf(City.CurrentVehicleIndex ?? -1), false);
                return;
            }
            friendRiding = false;
            // Round the corner behind you: about 14 m back the way the camera looks from.
            var f3 = Camera.Cam.transform.forward;
            var back = new Vec2(-f3.x, -f3.z);
            double len = back.Length;
            back = len > 1e-3 ? back * (1 / len) : new Vec2(-1, 0);
            walker = new WalkerSim { Position = SocialSpots.Walkable(at + back * (14 * Walker.PPM)), Heading = Math.Atan2(-back.Y, -back.X) };
        }

        void ReleaseFriend()
        {
            if (friendView != null)
            {
                friendMove.Cancel(friendView);
                friendView.Tilt = Quaternion.identity;
                friendView.SetVehicle(null, 0f, 0f);
                friendView.SetAttention(null); friendView.SetIdle(IdleActivity.None); friendView.Talk(false); humanPool.Release(friendView);
            }
            if (friendCar != null) { friendCar.SetDoor(1, 0f); friendCar.UsePassengerDoors(false); }
            friendCar = null;
            friendSeated = false;
            friendView = null;
            friendRiding = false;
            friendLeaving = false;
        }

        /// <summary>Ends the hangout without points (dropped, a job started, the title).</summary>
        public void EndHangoutNow()
        {
            if (Social.Active != null) Friends.Cancel(Social);
            ReleaseFriend();
        }

        /// <summary>The Friends app's END button: a goodbye, and they walk off.</summary>
        public string EndHangout()
        {
            var s = Social;
            if (s.Active == null) return "You're not out with anyone.";
            var name = Friends.Of(s.Active.Friend).First;
            Friends.Cancel(s);
            LeaveFriend();
            return $"{name}: \"No worries, another time!\"";
        }

        void LeaveFriend()
        {
            if (friendView == null) return;
            if (friendRiding) { ReleaseFriend(); return; }
            friendLeaving = true;
            friendLeaveLeft = 5f;
        }

        void StepHangout(float dt)
        {
            var s = Social;
            var h = s.Active;
            if (h == null) return;
            // A job takes over: they leave you to it.
            if (Missions.Active) { Hud.Toast($"{Friends.Of(h.Friend).First}: \"Go do your job, catch you later!\"", Ui.Good); Friends.Cancel(s); LeaveFriend(); return; }
            // Out too long without doing anything: a friendly rain check.
            if (Session.Now - h.StartedAt > 8 * 60 && h.Now != Hangout.Stage.Activity)
            {
                Hud.Toast($"{Friends.Of(h.Friend).First}: \"I've got to head off. Rain check?\"", Ui.Good);
                Friends.Cancel(s);
                LeaveFriend();
                return;
            }
            if (h.Now == Hangout.Stage.Coming && friendView != null && (walker.Position - City.PlayerPosition).Length < 2.6 * Walker.PPM)
            {
                h.Now = Hangout.Stage.Together;
                Hud.Toast($"{Friends.Of(h.Friend).First.ToUpperInvariant()}: \"Hey! Let's go.\"  ·  {h.Kind.Label()} at {h.Kind.Where()}", Ui.Good);
            }
            if (h.Now == Hangout.Stage.Together && LifeBusy && LifeSheetMatches(h.Kind) && LifeSpots.Near(City.PlayerPosition, Friends.Spot(h.Kind), 260))
            {
                h.Now = Hangout.Stage.Activity;
                TakeActivityBase();
                friendActClock = 0;
                if (friendRiding && friendView != null) { friendRiding = false; friendView.Root.SetActive(true); }
            }
            else if (h.Now == Hangout.Stage.Activity && h.Kind != HangoutKind.Diner && !LifeBusy) FinishHangout(ActivityQuality(h.Kind));
            // Round 7 diner interior: walking in together starts it, walking out together ends it.
            else if (h.Kind == HangoutKind.Diner && h.Now == Hangout.Stage.Together && Indoors && roomKind == InteriorKind.Diner) { h.Now = Hangout.Stage.Activity; dinerInside = true; }
            else if (h.Kind == HangoutKind.Diner && h.Now == Hangout.Stage.Activity && dinerInside && !Indoors) { dinerInside = false; FinishHangout(0.8); }
        }

        bool LifeSheetMatches(HangoutKind k)
        {
            var open = LifeUi.Open;
            switch (k)
            {
                case HangoutKind.Hoops: return open == LifeSimPanels.Sheet.Court;
                case HangoutKind.Gym: return open == LifeSimPanels.Sheet.Gym;
                case HangoutKind.Fishing: return open == LifeSimPanels.Sheet.Fishing;
                case HangoutKind.CarMeet: return open == LifeSimPanels.Sheet.Meet;
                default: return false;
            }
        }

        static int FishTotal(LifeState l)
        {
            int n = 0;
            foreach (var kv in l.FishLog) n += kv.Value.Count;
            return n;
        }

        void TakeActivityBase()
        {
            var l = Session.Progress.Life;
            baseBaskets = l.Baskets; baseShots = l.Shots; baseWorkouts = l.Workouts; baseFish = FishTotal(l); baseMeets = l.Meets;
        }

        /// <summary>How the activity went, 0...1: baskets made, a workout finished, fish landed, a car shown.</summary>
        double ActivityQuality(HangoutKind k)
        {
            var l = Session.Progress.Life;
            switch (k)
            {
                case HangoutKind.Hoops: return Math.Min(1, (l.Baskets - baseBaskets) / 5.0) * 0.8 + (l.Shots > baseShots ? 0.2 : 0);
                case HangoutKind.Gym: return l.Workouts > baseWorkouts ? 1 : 0.2;
                case HangoutKind.Fishing: return Math.Min(1, (FishTotal(l) - baseFish) / 2.0) * 0.8 + 0.2;
                case HangoutKind.CarMeet: return l.Meets > baseMeets ? 1 : 0.3;
                default: return 1;
            }
        }

        public HangoutResult? LastHangout { get; private set; }

        void FinishHangout(double quality)
        {
            var s = Social;
            var p = Session.Progress;
            var h = s.Active;
            if (h == null) return;
            var friend = Friends.Of(h.Friend);
            string tip = h.Friend == FriendID.Marisol && Friends.Level(s, FriendID.Marisol) >= 2 ? Friends.Tip(s) : null;
            var r = Friends.Finish(s, p, quality, Today, Session.Now, Properties.Waiting(p, Session.Now));
            if (r == null) return;
            var res = r.Value;
            LastHangout = res;
            Hud.Toast($"GOOD TIMES WITH {friend.First.ToUpperInvariant()}  +{res.Xp} friendship  ·  {Friends.Title(res.LevelAfter)}", Ui.Good);
            if (res.LevelledUp)
            {
                Hud.Toast($"{friend.First.ToUpperInvariant()}: FRIENDSHIP LEVEL {res.LevelAfter}  ·  {PerkAt(h.Friend, res.LevelAfter) ?? "see FRIENDS on your phone"}", Ui.Gold);
                Audio.MenuCue(Cue.Success);
                Haptics.Success();
            }
            if (res.Paid > 0) Hud.Toast($"MARISOL'S TIP: \"{tip}\"  +{Ui.Credits(res.Paid)}", Ui.Gold);
            Hud.Caption("[Laughter]");
            LeaveFriend();
            Session.Save();
        }

        static string PerkAt(FriendID f, int level)
        {
            foreach (var (l, text) in Friends.Perks(f)) if (l == level) return "NEW PERK: " + text;
            return null;
        }

        // MARK: The diner hangout

        void StartDiner()
        {
            var s = Social;
            if (s.Active == null || s.Active.Kind != HangoutKind.Diner) return;
            HoldForSocial(City.District.Zones[ZoneID.SatelliteDiner].Rect.Center);
            s.Active.Now = Hangout.Stage.Activity;
            SocialUi.OpenDiner(s.Active.Friend);
        }

        /// <summary>The diner meal (the sheet's EAT button). Pays the bill (or Benny does), heals, finishes the hangout.</summary>
        public string EatAtDiner()
        {
            var s = Social;
            var p = Session.Progress;
            if (s.Active == null || s.Active.Kind != HangoutKind.Diner) return null;
            var f = Friends.Of(s.Active.Friend);
            int bill = Friends.DinerPrice * 2;
            bool free = Friends.FreeDiner(s);
            if (!free && p.Credits < bill) return $"The bill is {Ui.Credits(bill)} for two. Not enough cash.";
            if (!free) { p.Credits -= bill; p.Books.Record(-bill, LedgerCategory.Lifestyle, $"Satellite Diner with {f.First}", Session.Now); }
            p.Life.Meals++;
            City.SetHealth(City.Health + Friends.DinerHeal);
            FinishHangout(1);
            Audio.MenuCue(Cue.Cash);
            return free ? $"Two diner specials, on the house. +{Friends.DinerHeal:0} health." : $"Two diner specials: {Ui.Credits(bill)}. +{Friends.DinerHeal:0} health.";
        }

        void HoldForSocial(Vec2 lookAt)
        {
            var at = City.Foot.Position;
            var d = lookAt - at;
            City.Foot = new VehicleState(at, d.Length > 1 ? Math.Atan2(d.Y, d.X) : City.Foot.Heading);
            Controls.SetVisible(false);
        }

        /// <summary>Benny's perk: a free burrito at his truck once a day.</summary>
        public string BennyTreat()
        {
            var s = Social;
            var p = Session.Progress;
            int day = Today;
            if (!Friends.FreeMealReady(s, day)) return "Benny's treat is once a day.";
            var item = Food.Item(Food.Vendors[0], "burrito").Value;
            p.Credits += item.Price;   // Benny pays: the meal goes through the books as bought and paid back
            var r = Food.Eat(p, City, Food.Vendors[0].Id, item.Id, Session.Now);
            if (r != null) { p.Credits -= item.Price; return r.Value.Message(); }
            p.Books.Record(item.Price, LedgerCategory.Lifestyle, "On the house: Benny's treat", Session.Now);
            Friends.UseFreeMeal(s, day);
            s.FreeMeals++;
            Session.Save();
            Audio.MenuCue(Cue.Pickup);
            return $"Benny: \"On the house, friend!\"  {item.Name}: +{item.Heal:0} health.";
        }

        // MARK: Perks applied elsewhere (GameFeatures.cs)

        /// <summary>Tavi's mate rate on a repair just paid: a share back. Returns the line to add, or "".</summary>
        string TaviRebate(int paid)
        {
            int back = Friends.RepairRebate(Social, paid);
            if (back <= 0) return "";
            Session.Progress.Credits += back;
            Session.Progress.Books.Record(back, LedgerCategory.Upgrades, "Tavi's mate rate", Session.Now);
            return $" Tavi's mate rate: {Ui.Credits(back)} back.";
        }

        /// <summary>Juno's regulars tip on job pay; Rook's bonus on a won race; races won are counted.</summary>
        void SocialJobFinished(JobReport r)
        {
            if (r == null || !r.Success) return;
            var s = Social;
            var p = Session.Progress;
            int earned = r.CreditsAfter - r.CreditsBefore;
            if (r.Race is RaceSeries.Result race)
            {
                if (!race.Won) return;
                s.RacesWon++;
                int bonus = earned > 0 ? (int)Math.Floor(earned * Friends.RaceBonus(s)) : 0;
                if (bonus > 0) { p.Earn(bonus, LedgerCategory.Prizes, "Rook's bonus on a race win", Session.Now); Hud.Toast($"ROOK'S BONUS  +{Ui.Credits(bonus)}", Ui.Violet); }
                return;
            }
            int tip = Friends.JobTip(s, earned);
            if (tip > 0) { p.Earn(tip, LedgerCategory.JobPay, "Juno's regulars tip the driver", Session.Now); Hud.Toast($"JUNO'S REGULARS TIP  +{Ui.Credits(tip)}", Ui.Good); }
        }

        // MARK: The dog (phase 26)

        void OpenShelter()
        {
            HoldForSocial(SocialSpots.Shelter + new Vec2(0, 200));
            SocialUi.OpenShelter();
        }

        /// <summary>The shelter's preview: the chosen dog stands beside you so you can see them before adopting.</summary>
        public void ShowShelterDog(DogBreed breed, DogCoat coat)
        {
            var shape = Pets.Shape(breed);
            if (previewDog == null) previewDog = new DogView(shape, coat, world);
            else if (previewDog.Shape != shape || previewDog.CoatId != coat) previewDog.Rebuild(shape, coat);
            previewDog.Visible = true;
        }

        void HidePreviewDog()
        {
            if (previewDog != null) previewDog.Visible = false;
        }

        public string AdoptDog(DogBreed breed, DogCoat coat, string name)
        {
            var s = Social;
            var r = Pets.Adopt(s, Session.Progress, breed, coat, name, Session.Now);
            if (r != null) return r.Value.Message();
            EnsureDog();
            var at = City.Foot.Position;
            DogBrain.Place(ref dog, at + new Vec2(-Math.Sin(City.Foot.Heading), Math.Cos(City.Foot.Heading)) * (1.2 * DogBrain.PPM), City.Foot.Heading);
            trail.Reset(at);
            Session.Save();
            Audio.MenuCue(Cue.Success);
            Haptics.Success();
            Hud.Caption("[Happy bark]");
            return $"Welcome home, {s.DogName}! They'll follow you, ride in your car and wait at home. See DOG on your phone.";
        }

        /// <summary>Builds the dog's view for the saved dog (or rebuilds it after a new adoption).</summary>
        void EnsureDog()
        {
            var s = Social;
            if (!s.HasDog) { if (dogView != null) { dogView.Destroy(); dogView = null; } return; }
            var shape = Pets.Shape(s.Breed);
            if (dogView == null)
            {
                dogView = new DogView(shape, s.Coat, world);
                if (s.DogAtHome) DogBrain.StayHome(ref dog, DogHomeSpot());
                else DogBrain.Place(ref dog, City.PlayerPosition + new Vec2(-1, -1) * DogBrain.PPM, 0);
                trail.Reset(City.PlayerPosition);
            }
            else if (dogView.Shape != shape || dogView.CoatId != s.Coat) dogView.Rebuild(shape, s.Coat);
        }

        Vec2 DogHomeSpot()
        {
            var h = Homes.Spawn(HomeNow, City.District).Position;
            return h + new Vec2(1.6, 0.8) * DogBrain.PPM;
        }

        public string PetDog()
        {
            var s = Social;
            if (!s.HasDog || dogView == null) return "No dog to pet.";
            DogBrain.StartPat(ref dog, City.Foot.Position);
            bool counted = Pets.Pat(s, Today);
            Haptics.Selection();
            Hud.Caption("[Happy panting]");
            return counted ? $"{s.DogName} loves that. Bond: {Pets.BondTitle(s.DogBond)}." : $"{s.DogName} wags. (Bond grows from {Pets.PatsPerDay} pats a day.)";
        }

        /// <summary>Leaves the dog at home (it waits by the nearest home's door) or calls it back to your side.</summary>
        public string SetDogAtHome(bool atHome)
        {
            var s = Social;
            if (!s.HasDog) return "You don't have a dog yet: the Tidewag Rescue House is on Harbor Avenue.";
            s.DogAtHome = atHome;
            EnsureDog();
            if (atHome) DogBrain.StayHome(ref dog, DogHomeSpot());
            else { trail.Reset(City.PlayerPosition); DogBrain.Place(ref dog, trail.Behind(City.PlayerPosition, DogBrain.Gap), City.Player.Heading); }
            Session.Save();
            return atHome ? $"{s.DogName} is waiting at the {HomeNow.Spec().Name}." : $"{s.DogName} comes running!";
        }

        string CallDog()
        {
            var line = SetDogAtHome(false);
            Hud.Toast(line, Ui.Good);
            Hud.Caption("[Bark]");
            return line;
        }

        public void SetDogSeat(int seat)
        {
            Social.DogSeat = seat == 1 ? 1 : 0;
            Session.Save();
        }

        // MARK: Drawing (after the street is drawn, every frame)

        void LateSocial(float dt, float realDt)
        {
            if (City == null) return;
            LateSoccer(realDt);     // round 8: the 3D beach pitch takes the camera while its sheet is open (Meta/Soccer3D.cs)
            var s = Social;
            bool street = State == Mode.Playing || State == Mode.Title;
            if (s.HasDog && (dogView == null || dogView.Shape != Pets.Shape(s.Breed) || dogView.CoatId != s.Coat)) EnsureDog();
            if (!s.HasDog && dogView != null) EnsureDog();
            WatchCar();
            // The hangout moves on even while a street activity's panel holds the street.
            if (State == Mode.Playing) StepHangout(realDt);
            var car = City.CurrentVehicle;
            var ownerAt = car != null ? car.State.Position : City.Foot.Position;
            if (car == null) trail.Add(City.Foot.Position);
            PoseDog(s, street && !Indoors && !TaxiRiding, car, ownerAt, dt, realDt);
            PoseFriend(s, street && !Indoors && !TaxiRiding, car, ownerAt, dt, realDt);
            PosePreviewDog(realDt);
        }

        float GroundY(Vec2 at)
        {
            var w = Units.ToWorld(at);
            var g = HumanView.GroundHeight;
            return g != null ? g(w) : CityBuilder.Kerb * KerbAt(at);
        }

        void PoseDog(SocialState s, bool show, CityVehicle car, Vec2 ownerAt, float dt, float realDt)
        {
            if (dogView == null) return;
            if (!show) { dogView.Visible = false; return; }
            // Riding along.
            if (dog.Mode == DogMode.InCar)
            {
                var view = car != null ? ViewOf(City.CurrentVehicleIndex ?? -1) : null;
                if (car == null || view == null || view.IsBike || dogOnBike)
                {
                    // On a bike (or the car went away): it trots at the kerb and catches up when you're back on foot.
                    dogView.Visible = false;
                    if (car == null) DogBrain.Alight(ref dog, City.Foot.Position, City.Foot.Heading);
                    return;
                }
                dogView.Visible = true;
                var seat = view.Seat;
                // Round 8: a friend in the front passenger seat sends the dog to the back.
                int dogSeat = friendRiding && friendSeated ? 1 : s.DogSeat;
                var local = new Vector3(-seat.x, seat.y - 0.05f, dogSeat == 1 ? seat.z - 0.85f : seat.z);
                if (dogSeat == 1) local.x = 0;
                var rt = view.Root.transform;
                var world = rt.TransformPoint(local);
                dogView.Pose(world, rt.eulerAngles.y, 0, DogPose.Ride, null, realDt);
                dog.Position = Units.ToSim(world);
                return;
            }
            if (dog.Mode == DogMode.AtHome)
            {
                bool near = (dog.Position - ownerAt).Length < 120 * Units.PointsPerMetre;
                dogView.Visible = near;
                if (near) dogView.Pose(Units.ToWorld(dog.Position, GroundY(dog.Position)), Units.Yaw(dog.Heading), 0, DogPose.Lie,
                                       car == null ? player.Root.transform.position + Vector3.up : (Vector3?)null, realDt);
                return;
            }
            if (car != null)
            {
                // You drove off without it (it was too far away to jump in): it waits, then catches up later.
                dogView.Visible = (dog.Position - ownerAt).Length < 120 * Units.PointsPerMetre;
                if (dogView.Visible) dogView.Pose(Units.ToWorld(dog.Position, GroundY(dog.Position)), Units.Yaw(dog.Heading), 0, DogPose.Sit, null, realDt);
                return;
            }
            dogView.Visible = true;
            DogBrain.Step(ref dog, trail, City.Foot.Position, City.Foot.Speed, dt, ref socialRng);
            var pose = dog.Mode == DogMode.Sit ? DogPose.Sit : dog.Mode == DogMode.Sniff ? DogPose.Sniff : dog.Mode == DogMode.Petted ? DogPose.Petted : DogPose.Move;
            dogView.Pose(Units.ToWorld(dog.Position, GroundY(dog.Position)), Units.Yaw(dog.Heading), Units.Speed(dog.Speed), pose,
                         player.Root.transform.position + Vector3.up * 1.2f, realDt);
        }

        // MARK: Round 8 - the friend in the passenger seat

        readonly VehicleTransition friendMove = new VehicleTransition();
        VehicleView friendCar;
        bool friendSeated;
        float friendHoldT, friendTalkT, friendLookT;
        bool friendTalking;
        Vector3? friendLook;

        /// <summary>The friend is sitting in the front passenger seat (the smoke test and the shots read it).</summary>
        public bool FriendSeated => friendRiding && friendSeated && !friendMove.Active;
        public int FriendBoardings { get; private set; }
        /// <summary>Getting in beside you: the car waits a moment (at most 5 s).</summary>
        bool FriendHolds => friendMove.Active && friendMove.Entering && friendHoldT < 5f;

        /// <summary>The friend gets into `view`'s front passenger seat: walking round to it (`walk`) or straight into it
        /// (they were already waiting at the kerb). A bike has no seat for them: they wait, hidden, as before.</summary>
        void BoardFriend(VehicleView view, bool walk)
        {
            friendMove.Cancel(friendView);
            friendCar = view;
            friendSeated = false;
            if (view == null || view.IsBike || friendView == null) { if (friendView != null) friendView.Root.SetActive(false); return; }
            friendView.Root.SetActive(true);
            friendView.SetIdle(IdleActivity.None);
            friendView.SetAttention(null);
            var from = friendView.DrawnPosition;
            if (walk && (from - view.Root.transform.position).sqrMagnitude < 18f * 18f)
            {
                friendMove.BeginEnter(view, from, friendView.Root.transform.eulerAngles.y, 1);
                friendHoldT = 0f;
            }
            else friendSeated = true;
        }

        /// <summary>Out of the passenger door after you, then on with the walk.</summary>
        void AlightFriend()
        {
            var view = friendCar;
            friendSeated = false;
            friendView.SetAttention(null);
            friendView.Talk(false);
            friendTalking = false;
            if (view == null || view.IsBike || !view.Root.activeSelf) { friendMove.Cancel(friendView); friendView.Tilt = Quaternion.identity; friendView.SetVehicle(null, 0f, 0f); return; }
            var outAt = view.DoorOutWorldOf(1) + view.Root.transform.right * (view.DoorSideOf(1) * 1.2f) + view.Root.transform.forward * 0.4f;
            outAt.y = HumanView.GroundHeight != null ? HumanView.GroundHeight(outAt) : 0f;
            walker.Position = Units.ToSim(outAt);
            friendMove.BeginExit(view, outAt, view.Root.transform.eulerAngles.y, 1);
        }

        /// <summary>Seated beside you: swaying with the car, now and then turning to you to talk (mouth moving), or
        /// looking out at the road or the side window. False when there's no car to sit in (a bike).</summary>
        bool PoseFriendInCar(CityVehicle car, float realDt)
        {
            var view = car != null ? ViewOf(City.CurrentVehicleIndex ?? -1) : null;
            if (view == null || view.IsBike) return false;
            if (view != friendCar) { BoardFriend(view, false); }
            if (!friendView.Root.activeSelf) friendView.Root.SetActive(true);
            if (friendMove.Active && friendMove.Entering)
            {
                friendHoldT += realDt;
                if (friendMove.Pose(friendView, realDt, out _)) return true;
                friendMove.Cancel(friendView);
                friendSeated = true;
                FriendBoardings++;
            }
            friendSeated = true;
            float yaw = view.Root.transform.eulerAngles.y;
            friendView.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * view.SeatRotation;
            friendView.SetVehicle(view, 0f, 0f, true);
            // Idle head turns and chat: turn to you and talk for a few seconds, then look ahead or out of the window.
            friendTalkT -= realDt;
            if (friendTalkT <= 0f)
            {
                friendTalking = !friendTalking;
                friendTalkT = friendTalking ? 2.6f + (float)(socialRng.Next() % 100) * 0.02f : 3.5f + (float)(socialRng.Next() % 100) * 0.035f;
                friendView.Talk(friendTalking);
                friendLookT = 0f;
            }
            friendLookT -= realDt;
            if (friendLookT <= 0f)
            {
                friendLookT = 1.6f + (float)(socialRng.Next() % 100) * 0.02f;
                var seatAt = view.SeatWorldOf(1);
                int pick = (int)(socialRng.Next() % 3);
                friendLook = friendTalking ? player.HeadPosition
                           : pick == 0 ? seatAt + view.Root.transform.forward * 12f + Vector3.up * 0.8f
                           : pick == 1 ? seatAt + view.Root.transform.right * (view.DoorSideOf(1) * 6f) + view.Root.transform.forward * 3f + Vector3.up * 0.7f
                           : (Vector3?)null;
            }
            friendView.SetAttention(friendTalking ? player.HeadPosition : friendLook);
            friendView.Pose(view.SeatWorldOf(1), yaw, 0f, HumanMotion.Sit, realDt);
            walker.Position = car.State.Position;
            return true;
        }

        void PoseFriend(SocialState s, bool show, CityVehicle car, Vec2 ownerAt, float dt, float realDt)
        {
            if (friendView == null) return;
            if (friendLeaving)
            {
                friendLeaveLeft -= realDt;
                if (friendLeaveLeft <= 0 || friendRiding) { ReleaseFriend(); return; }
                // Walks off, waving goodbye.
                var away = walker.Position + new Vec2(Math.Cos(walker.Heading), Math.Sin(walker.Heading)) * (6 * Walker.PPM);
                Walker.Step(ref walker, away, 0, dt > 0 ? dt : realDt);
                friendView.SetAttention(null);
                friendView.Pose(Units.ToWorld(walker.Position, GroundY(walker.Position)), Units.Yaw(walker.Heading), Units.Speed(walker.Speed), HumanMotion.Walk, realDt);
                return;
            }
            var h = s.Active;
            if (h == null) { ReleaseFriend(); return; }
            if (Indoors && PoseFriendInDiner(h, realDt)) return;
            // Round 8: in the front passenger seat (or getting in / out of it).
            if (show && friendRiding && PoseFriendInCar(car, realDt)) return;
            if (show && !friendRiding && friendMove.Active && !friendMove.Entering)
            {
                if (!friendView.Root.activeSelf) friendView.Root.SetActive(true);
                if (friendMove.Pose(friendView, realDt, out var outAt)) { walker.Position = Units.ToSim(outAt); return; }
                friendMove.Cancel(friendView);
                friendView.SetVehicle(null, 0f, 0f);
                friendCar = null;
            }
            if (!show || friendRiding) { if (friendView.Root.activeSelf) friendView.Root.SetActive(false); return; }
            if (!friendView.Root.activeSelf) friendView.Root.SetActive(true);
            var head = player.Root.transform.position + Vector3.up * 1.6f;
            if (h.Now == Hangout.Stage.Activity)
            {
                // Joined in: beside you, facing what you face, taking part.
                var pw = player.Root.transform;
                var right = pw.right;
                var at = pw.position + right * (h.Kind == HangoutKind.Fishing ? 1.1f : 1.5f) - pw.forward * 0.2f;
                if (car != null && ViewOf(City.CurrentVehicleIndex ?? -1) is VehicleView cv)
                {
                    // At the meet you're in the car: they stand by the front wing admiring it.
                    var ct = cv.Root.transform;
                    at = ct.position + ct.right * 1.7f + ct.forward * 0.8f;
                }
                at.y = HumanView.GroundHeight != null ? HumanView.GroundHeight(at) : at.y;
                walker.Position = Units.ToSim(at);
                friendActClock += realDt;
                var motion = HumanMotion.Stand;
                float yaw = pw.eulerAngles.y;
                switch (h.Kind)
                {
                    case HangoutKind.Hoops: motion = (int)(friendActClock / 1.4f) % 3 == 2 ? HumanMotion.Punch : HumanMotion.Stand; break;
                    case HangoutKind.Gym: motion = (int)(friendActClock / 0.7f) % 2 == 0 ? HumanMotion.Punch : HumanMotion.Stand; break;
                    case HangoutKind.CarMeet:
                        if (car != null) yaw = Quaternion.LookRotation(ViewOf(City.CurrentVehicleIndex ?? -1).Root.transform.position - at).eulerAngles.y;
                        friendView.SetIdle(IdleActivity.ArmsFolded);
                        break;
                    case HangoutKind.Diner: friendView.SetIdle(IdleActivity.Talking); yaw = Quaternion.LookRotation(Flat(pw.position - at)).eulerAngles.y; break;
                    default: friendView.SetIdle(IdleActivity.LookAround); break;
                }
                friendView.SetAttention(h.Kind == HangoutKind.Diner ? head : (Vector3?)null);
                friendView.Pose(at, yaw, 0, motion, realDt);
                return;
            }
            // Left far behind (a cab ride, a teleport): they catch up out of sight.
            if (h.Now == Hangout.Stage.Together && (walker.Position - City.Foot.Position).Length > 40 * Walker.PPM)
            {
                walker.Position = Walker.Beside(trail, City.Foot.Position, City.Foot.Heading);
                walker.Speed = 0;
            }
            // Coming over, or walking with you.
            var target = h.Now == Hangout.Stage.Coming ? City.Foot.Position + (walker.Position - City.Foot.Position) * (1.6 * Walker.PPM / Math.Max(1, (walker.Position - City.Foot.Position).Length))
                                                        : Walker.Beside(trail, City.Foot.Position, City.Foot.Heading);
            Walker.Step(ref walker, target, City.Foot.Speed, dt);
            float speed = Units.Speed(walker.Speed);
            var motionNow = speed > 3f ? HumanMotion.Run : speed > 0.2f ? HumanMotion.Walk : HumanMotion.Stand;
            float yawNow = Units.Yaw(walker.Heading);
            if (motionNow == HumanMotion.Stand)
            {
                // Standing about: turn to you and chat now and then.
                var to = Flat(player.Root.transform.position - Units.ToWorld(walker.Position));
                if (to.sqrMagnitude > 0.01f) yawNow = Quaternion.LookRotation(to).eulerAngles.y;
                friendIdleClock += realDt;
                friendView.SetIdle((int)(friendIdleClock / 4f) % 2 == 0 ? IdleActivity.Talking : IdleActivity.HandsInPockets);
            }
            else friendView.SetIdle(IdleActivity.None);
            friendView.SetAttention(head);
            friendView.Pose(Units.ToWorld(walker.Position, GroundY(walker.Position)), yawNow, speed, motionNow, realDt);
        }

        /// <summary>A diner hangout inside the Satellite Diner (World/Interiors.cs): the friend sits across your booth
        /// (or waits in a booth until you sit down). False when this isn't that.</summary>
        bool PoseFriendInDiner(Hangout h, float realDt)
        {
            if (h.Kind != HangoutKind.Diner || room == null || roomKind != InteriorKind.Diner || friendView == null) return false;
            if (!friendView.Root.activeSelf) friendView.Root.SetActive(true);
            friendRiding = false;
            string spot = RoomSpot != null && RoomSpot.StartsWith("booth", StringComparison.Ordinal) && room.Seats.ContainsKey(RoomSpot) ? RoomSpot : null;
            string seatName = spot ?? (room.Seats.ContainsKey("booth2") ? "booth2" : room.Seats.ContainsKey("booth") ? "booth" : null);
            if (seatName == null || !RoomSeat(room, seatName, out var seat)) return false;
            float yaw = room.SeatYaw.TryGetValue(seatName, out float sy) ? sy : 0f;
            var at = seat;
            if (spot != null)
            {
                // Across the table from you.
                at = seat + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 1.15f;
                yaw += 180f;
            }
            friendView.SetIdle(IdleActivity.Talking);
            friendView.SetAttention(spot != null ? player.Root.transform.position + Vector3.up * 1.1f : (Vector3?)null);
            friendView.Pose(at, yaw, 0, HumanMotion.Seated, realDt);
            return true;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v : Vector3.forward; }

        void PosePreviewDog(float realDt)
        {
            if (previewDog == null || !previewDog.Visible) return;
            if (SocialUi.Open != SocialPanels.Sheet.Shelter) { previewDog.Visible = false; return; }
            // Beside the player, a little towards the camera, facing it.
            var pw = player.Root.transform.position;
            var cam = Camera.Cam.transform;
            var toCam = Flat(cam.position - pw).normalized;
            var right = Vector3.Cross(Vector3.up, toCam);
            var at = pw + toCam * 1.4f - right * 0.9f;
            at.y = HumanView.GroundHeight != null ? HumanView.GroundHeight(at) : pw.y;
            previewDog.Pose(at, Quaternion.LookRotation(toCam).eulerAngles.y + 25f, 0, DogPose.Sit, cam.position, realDt);
        }

        // MARK: Smoke-test hooks

        /// <summary>Puts the friend straight beside the player (as if they'd walked over).</summary>
        public void ScriptFriendArrives()
        {
            if (friendView == null || Social.Active == null) return;
            walker.Position = City.Foot.Position + new Vec2(1.5, 0) * Walker.PPM;
            walker.Speed = 0;
        }

        public bool ShelterPreviewShown => previewDog != null && previewDog.Visible;

        public void ScriptPlaceDog(Vec2 at) { DogBrain.Place(ref dog, at, 0); trail.Reset(City.Foot.Position); }
        public void ScriptFinishHangout(double quality) => FinishHangout(quality);
    }

    /// <summary>The five friends' looks (original characters; built on the people generator, then dressed to type).</summary>
    public static class FriendLooks
    {
        static readonly HumanLook[] cache = new HumanLook[SocialState.FriendCount];

        public static HumanLook Of(FriendID f)
        {
            int i = (int)f;
            if (cache[i] != null) return cache[i].Clone();
            var was = HumanLook.Area;
            HumanLook.Area = LookArea.Street;
            var l = HumanLook.Random(0xF12E0D00UL + (ulong)i * 7919UL);
            HumanLook.Area = was;
            switch (f)
            {
                case FriendID.Juno:
                    l.Frame = 1; l.Age = 31; l.Height = 0.95f; l.SkinTone = 6; l.Hair = HairStyle.Braids; l.HairColour = new Color(0.1f, 0.07f, 0.05f); l.Beard = BeardStyle.None;
                    l.Top = TopKind.Shirt; l.TopColour = new Color(0.92f, 0.9f, 0.85f); l.TopPattern = ClothPattern.Solid; l.Jacket = true; l.JacketStyle = JacketKind.Bomber;
                    l.JacketColour = new Color(0.55f, 0.12f, 0.2f); l.Bottom = BottomKind.Trousers; l.BottomColour = new Color(0.1f, 0.1f, 0.12f); l.BottomPattern = ClothPattern.Solid;
                    l.Shoes = ShoeKind.Sneaker; l.ShoeColour = Color.white; l.Hat = HatKind.None; l.Earrings = 2;
                    break;
                case FriendID.Tavi:
                    l.Frame = 0; l.Age = 42; l.Height = 1.02f; l.Build = 3; l.SkinTone = 4; l.Hair = HairStyle.Buzz; l.HairColour = new Color(0.2f, 0.14f, 0.1f); l.Beard = BeardStyle.Full;
                    l.Top = TopKind.Tee; l.TopColour = new Color(0.2f, 0.32f, 0.45f); l.TopPattern = ClothPattern.Solid; l.TopPrint = 0; l.Jacket = true; l.JacketStyle = JacketKind.WorkVest;
                    l.JacketColour = new Color(0.25f, 0.28f, 0.2f); l.Bottom = BottomKind.Trousers; l.BottomColour = new Color(0.28f, 0.25f, 0.2f); l.BottomPattern = ClothPattern.Canvas;
                    l.Shoes = ShoeKind.Boot; l.ShoeColour = new Color(0.35f, 0.22f, 0.12f); l.Hat = HatKind.Cap; l.HatColour = new Color(0.12f, 0.12f, 0.14f); l.Glasses = GlassesKind.None;
                    break;
                case FriendID.Marisol:
                    l.Frame = 1; l.Age = 52; l.Height = 0.93f; l.Build = 1; l.SkinTone = 8; l.Hair = HairStyle.Bun; l.HairColour = new Color(0.35f, 0.33f, 0.32f); l.Beard = BeardStyle.None;
                    l.Top = TopKind.Shirt; l.TopColour = new Color(0.95f, 0.55f, 0.2f); l.TopPattern = ClothPattern.Solid; l.Jacket = true; l.JacketStyle = JacketKind.Classic;
                    l.JacketColour = new Color(0.12f, 0.2f, 0.35f); l.Bottom = BottomKind.Trousers; l.BottomColour = new Color(0.12f, 0.2f, 0.35f); l.BottomPattern = ClothPattern.Solid;
                    l.Shoes = ShoeKind.Dress; l.ShoeColour = new Color(0.1f, 0.08f, 0.08f); l.Hat = HatKind.None; l.Glasses = GlassesKind.Clear; l.Earrings = 1; l.Gold = true;
                    break;
                case FriendID.Rook:
                    l.Frame = 0; l.Age = 28; l.Height = 1.0f; l.Build = 2; l.SkinTone = 2; l.Hair = HairStyle.Fade; l.HairColour = new Color(0.55f, 0.35f, 0.15f); l.Beard = BeardStyle.Stubble;
                    l.Top = TopKind.Hoodie; l.TopColour = new Color(0.1f, 0.1f, 0.12f); l.TopPattern = ClothPattern.Solid; l.TopPrint = 2; l.Jacket = false;
                    l.Bottom = BottomKind.Trousers; l.BottomColour = new Color(0.18f, 0.24f, 0.4f); l.BottomPattern = ClothPattern.Denim;
                    l.Shoes = ShoeKind.Sneaker; l.ShoeColour = new Color(0.95f, 0.3f, 0.15f); l.Hat = HatKind.Cap; l.HatColour = new Color(0.95f, 0.3f, 0.15f); l.Chain = 1;
                    break;
                default:
                    l.Frame = 0; l.Age = 46; l.Height = 0.97f; l.Build = 3; l.SkinTone = 3; l.Hair = HairStyle.Crop; l.HairColour = new Color(0.06f, 0.05f, 0.05f); l.Beard = BeardStyle.Goatee;
                    l.Top = TopKind.Tee; l.TopColour = new Color(0.98f, 0.8f, 0.2f); l.TopPattern = ClothPattern.Solid; l.TopPrint = 1; l.Jacket = false;
                    l.Bottom = BottomKind.Shorts; l.BottomColour = new Color(0.3f, 0.33f, 0.18f); l.BottomPattern = ClothPattern.Solid;
                    l.Shoes = ShoeKind.Sneaker; l.ShoeColour = new Color(0.2f, 0.2f, 0.22f); l.Hat = HatKind.Bucket; l.HatColour = new Color(0.9f, 0.88f, 0.8f);
                    break;
            }
            cache[i] = l;
            return l.Clone();
        }
    }
}
