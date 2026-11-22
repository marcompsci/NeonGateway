#if UNITY_EDITOR
using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The Round 6 life-sim part of the Editor smoke test (FeatureSmoke.Run calls it): into a home and out again with a
    /// night's sleep, an outfit bought and worn, a haircut, food that heals, a gym session that raises a stat, a basket
    /// made, a fish caught and sold, a car-meet score, a street event completed, a business-week effect and decision
    /// applied, and news written (shown in the News app), then the schema-4 save. One "[NG Smoke] ... ok" line each;
    /// any failure throws.
    /// </summary>
    public static class LifeSimSmoke
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("round 6 life: " + what); }

        /// <summary>Walks (teleports) to a place on foot and waits for its prompt.</summary>
        static void At(Bootstrap game, Vec2 where, Bootstrap.LifePrompt want, float dt)
        {
            game.City.Teleport(where, Math.PI / 2);
            game.City.Pursuit.CalmDown();
            for (int i = 0; i < 40 && game.Prompt != want; i++) game.Tick(dt);
            Need(game.Prompt == want, $"no {want} prompt at {where.X:0},{where.Y:0} (got {game.Prompt})");
        }

        public static void Run(Bootstrap game, float dt)
        {
            var p = game.Session.Progress;
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 10, dt);
            var life = p.Life;
            Need(life.HasOutfit, "no outfit seeded");
            int news0 = game.NewsAdded;
            game.ScriptClearEvent();
            p.Credits += 5000;

            // 1. Home: in through the door, to the bed, sleep till morning, out again.
            At(game, Homes.Spawn(HomeID.SafehouseRow, game.City.District).Position, Bootstrap.LifePrompt.Home, dt);
            game.SetHour(22f);
            int day = life.Day, sleeps = life.Sleeps;
            game.UseLifePrompt();
            for (int i = 0; i < 90 && !game.Indoors; i++) game.Tick(dt);
            Need(game.Indoors && game.RoomKind == InteriorKind.Home && game.Frozen, "not inside the home");
            Need(game.LifeUi.Open == LifeSimPanels.Sheet.Room, "no room sheet");
            Need(game.GoToSpot("bed"), "the home has no bed point");
            Ticks(game, 70, dt);
            var line = game.Sleep(true);
            Need(Mathf.Abs(game.Hour - 8f) < 0.01f && life.Sleeps == sleeps + 1 && life.Day == day + 1, "sleep didn't move the clock to morning: " + line);
            Need(Math.Abs(game.City.Health - City.MaxHealth) < 1e-6, "sleep didn't restore health");
            game.LeaveRoom();
            for (int i = 0; i < 90 && game.Indoors; i++) game.Tick(dt);
            Ticks(game, 2, dt);
            Need(!game.Indoors && !game.Frozen && game.LifeUi.Open == LifeSimPanels.Sheet.None, "didn't leave the home");
            Debug.Log($"[NG Smoke] home ok: in, slept to {game.ClockText} (day {life.Day}), out; {game.RoomSpots().Count} interaction points");

            // 2. Clothing store: buy a hoodie and a cap, wear them.
            At(game, LifeSpots.ClothingDoor, Bootstrap.LifePrompt.Clothing, dt);
            game.UseLifePrompt();
            for (int i = 0; i < 90 && !game.Indoors; i++) game.Tick(dt);
            Need(game.Indoors && game.RoomKind == InteriorKind.ClothingStore, "not in the clothing store");
            int credits = p.Credits;
            game.BuyClothing("top.hoodie", 5);
            game.BuyClothing("hat.cap", 2);
            var o = Wardrobe.Current(p);
            o.Top = 4; o.TopColour = 5; o.Hat = 2; o.HatColour = 2;
            game.PreviewOutfit(o);
            Need(game.PlayerView.Look.Top == TopKind.Hoodie, "try-on not shown");
            game.WearOutfit(o);
            Need(Wardrobe.Current(p).Top == 4 && Wardrobe.Current(p).Hat == 2 && game.PlayerView.Look.Top == TopKind.Hoodie && game.PlayerView.Look.Hat == HatKind.Cap, "outfit not worn");
            Need(p.Credits == credits - Wardrobe.Find("top.hoodie").Value.Price - Wardrobe.Find("hat.cap").Value.Price, "wrong price");
            game.LeaveRoom();
            for (int i = 0; i < 90 && game.Indoors; i++) game.Tick(dt);
            Ticks(game, 2, dt);
            Debug.Log($"[NG Smoke] outfit ok: hoodie + cap bought for {credits - p.Credits}, worn; {life.Owned.Count} pieces owned");

            // 3. Barber: a new cut and colour.
            At(game, LifeSpots.BarberDoor, Bootstrap.LifePrompt.Barber, dt);
            game.UseLifePrompt();
            for (int i = 0; i < 90 && !game.Indoors; i++) game.Tick(dt);
            Need(game.Indoors && game.RoomKind == InteriorKind.BarberShop, "not in the barber's");
            int hair = (p.Profile.Hair + 3) % PlayerProfile.HairStyles.Length, colour = (p.Profile.HairColour + 1) % PlayerProfile.HairColours.Length;
            game.PreviewHair(hair, colour, p.Profile.Beard);
            credits = p.Credits;
            line = game.GetHaircut(hair, colour, p.Profile.Beard);
            Need(p.Profile.Hair == hair && p.Profile.HairColour == colour && game.PlayerView.Look.Hair == (HairStyle)hair, "haircut not applied: " + line);
            Need(credits - p.Credits == Barber.CutPrice + Barber.ColourPrice, "haircut price");
            game.LeaveRoom();
            for (int i = 0; i < 90 && game.Indoors; i++) game.Tick(dt);
            Ticks(game, 2, dt);
            Debug.Log($"[NG Smoke] barber ok: {PlayerProfile.HairStyles[hair]}, {PlayerProfile.HairColours[colour].name} for {credits - p.Credits}");

            // 4. Food heals (and boosts).
            At(game, Food.Vendors[0].At, Bootstrap.LifePrompt.Food, dt);
            game.City.SetHealth(40);
            game.UseLifePrompt();
            Ticks(game, 2, dt);
            Need(game.LifeUi.Open == LifeSimPanels.Sheet.Food, "no food menu");
            line = game.Eat(0, "burrito");
            Need(Math.Abs(game.City.Health - 85) < 1e-6 && Food.Boost(life, game.Session.Now) > 1, "food didn't heal/boost: " + line);
            game.LifeUi.Close();
            Ticks(game, 2, dt);
            Need(!game.Frozen, "food menu didn't close");
            Debug.Log($"[NG Smoke] food ok: {line}");

            // 5. The beach gym: a pull-up set on the beat raises Strength.
            At(game, LifeSpots.Gym, Bootstrap.LifePrompt.Gym, dt);
            game.UseLifePrompt();
            Ticks(game, 2, dt);
            Need(game.LifeUi.Open == LifeSimPanels.Sheet.Gym, "no gym sheet");
            double str = life.Xp[(int)LifeStat.Strength];
            int workouts = life.Workouts;
            var w = game.StartWorkout(Exercise.PullUps);
            for (int i = 0; i < 60 * 20 && life.Workouts == workouts; i++)
            {
                game.Tick(dt);
                int next = w.NextBeat;
                if (next < Workout.Beats && Math.Abs(w.Time - w.BeatTime(next)) <= dt * 0.75) w.Tap();
            }
            Need(life.Workouts == workouts + 1 && life.Xp[(int)LifeStat.Strength] > str, $"workout didn't raise Strength (time {w.Time:0.0}, judged {w.Judged}, done {w.Done}, workouts {workouts}->{life.Workouts} / session {game.Session.Progress.Life.Workouts}, same life {ReferenceEquals(life, game.Session.Progress.Life)}, xp {str:0.0}->{life.Xp[(int)LifeStat.Strength]:0.0}, sheet {game.LifeUi.Open}, current {ReferenceEquals(w, game.CurrentWorkout)})");
            Need(w.Perfect + w.Good >= Workout.Beats - 2, $"taps not judged on the beat ({w.Perfect} perfect, {w.Good} good)");
            game.LifeUi.Close();
            Ticks(game, 2, dt);
            Debug.Log($"[NG Smoke] gym ok: {w.Perfect} perfect / {w.Good} good, Strength {str:0} -> {life.Xp[(int)LifeStat.Strength]:0} xp (level {LifeStats.Level(life, LifeStat.Strength)})");

            // 6. The half-court: a basket.
            At(game, LifeSpots.Court, Bootstrap.LifePrompt.Court, dt);
            game.UseLifePrompt();
            Ticks(game, 2, dt);
            Need(game.LifeUi.Open == LifeSimPanels.Sheet.Court && game.CurrentCourt != null, "no court");
            int baskets = life.Baskets;
            var r = game.Shoot(Court.Sweet);
            Ticks(game, 30, dt);
            Need(r != null && Court.Scores(r.Value) && game.CurrentCourt.Made == 1, "shot in the green didn't score");
            game.LifeUi.Close();
            Ticks(game, 2, dt);
            Need(life.Baskets == baskets + 1 && life.CourtBest >= 1, "basket not recorded");
            Debug.Log($"[NG Smoke] court ok: {r} from the free-throw line, best {life.CourtBest}, {game.LifeProps.PropsBuilt} props");

            // 7. The pier: cast, hook, reel, land; sell at the bait shop.
            At(game, LifeSpots.FishingSpot, Bootstrap.LifePrompt.Fish, dt);
            game.UseLifePrompt();
            Ticks(game, 2, dt);
            Need(game.LifeUi.Open == LifeSimPanels.Sheet.Fishing, "no fishing sheet");
            string landed = null;
            for (int attempt = 0; attempt < 4 && landed == null; attempt++)
            {
                game.Cast();
                var f = game.CurrentFishing;
                for (int i = 0; i < 60 * 12 && f.Now != FishingSession.Stage.Bite && !f.Finished; i++) game.Tick(dt);
                if (f.Now != FishingSession.Stage.Bite) continue;
                Need(game.LifeProps.BobberShown, "no bobber");
                f.Tap();
                for (int i = 0; i < 60 * 30 && !f.Finished; i++)
                {
                    game.Tick(dt);
                    if (f.InGreen && Math.Abs(f.Marker - 0.5) < f.Green * 0.6) f.Tap();
                }
                if (f.Now == FishingSession.Stage.Landed) landed = game.LandFish();
            }
            Need(landed != null && life.Bag.Count > 0, "no fish landed");
            game.LifeUi.Close();
            Ticks(game, 2, dt);
            int bag = Fishing.BagValue(life);
            At(game, LifeSpots.BaitShop, Bootstrap.LifePrompt.Bait, dt);
            credits = p.Credits;
            game.UseLifePrompt();
            Need(p.Credits == credits + bag && life.Bag.Count == 0 && life.FishSold > 0, "catch not sold");
            Debug.Log($"[NG Smoke] fishing ok: {landed} Sold for {bag}.");

            // 8. The night meet: park the own car in a bay, show it.
            game.SetHour(22f);
            game.ScriptDriveOwnCar();
            game.City.Teleport(LifeSpots.MeetBays[2], -Math.PI / 2);
            game.City.Pursuit.CalmDown();
            for (int i = 0; i < 60 && game.Prompt != Bootstrap.LifePrompt.Meet; i++) game.Tick(dt);
            Need(game.Prompt == Bootstrap.LifePrompt.Meet, $"no meet prompt (prompt {game.Prompt})");
            int rep = life.MeetRep;
            game.UseLifePrompt();
            Ticks(game, 2, dt);
            Need(game.LifeUi.Open == LifeSimPanels.Sheet.Meet, "no meet card");
            line = game.ShowAtMeet(game.PromptIndex >= 0 ? game.PromptIndex : p.SelectedVehicle);
            Need(life.MeetRep > rep && life.Meets > 0, "no meet rep: " + line);
            game.LifeUi.Close();
            Ticks(game, 60, dt);
            Debug.Log($"[NG Smoke] car meet ok: {line}");

            // 9. A street event: a vendor's delivery, picked up and dropped off.
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 5, dt);
            game.City.Teleport(Food.Vendors[0].At + new Vec2(0, -60), 0);
            Ticks(game, 3, dt);
            int finished = game.LifeEventsFinished, done = StreetEvents.Done(life);
            Need(game.StartStreetEvent(StreetEventKind.VendorDelivery), "no delivery event");
            var ev = game.LifeEvent;
            Ticks(game, 5, dt);
            Need(game.LifeProps.BeaconShown && game.LifeUi.PingShown, "no beacon / minimap ping");
            game.City.Teleport(ev.Spot, 0);
            Ticks(game, 3, dt);
            Need(ev.Now == StreetEvent.Stage.Carrying, "order not picked up");
            game.City.Teleport(ev.Goal, 0);
            credits = p.Credits;
            Ticks(game, 3, dt);
            Need(game.LifeEventsFinished == finished + 1 && StreetEvents.Done(life) == done + 1 && p.Credits > credits && game.LifeEvent == null, "delivery not completed");
            Debug.Log($"[NG Smoke] street event ok: delivery to {ev.GoalName}, +{p.Credits - credits}");

            // 10. Business week: festival week boosts the taco truck; a marketing push is applied.
            if (Properties.Owned(PropertyID.TacoTruck, p) == null) Properties.Buy(PropertyID.TacoTruck, p, game.Session.Now);
            var taco = Properties.Owned(PropertyID.TacoTruck, p);
            taco.LastCollected = game.Session.Now - 300;
            life.MarketWeek = BusinessWeek.Week(game.Session.Now);
            life.Market = MarketKind.FestivalWeek;
            var plain = Properties.TillOf(taco, p.Skills.Level(Skill.Hustle), game.Session.Now);
            var fest = Properties.TillFor(p, taco, game.Session.Now);
            Need(fest.Revenue > plain.Revenue, "festival didn't boost the taco truck");
            life.Offer = (int)BusinessChoice.Marketing;
            life.OfferFor = PropertyID.TacoTruck;
            line = game.DecideBusiness(true);
            Need(life.Marketing && life.DecisionFor == PropertyID.TacoTruck && life.Offer == -1, "decision not applied: " + line);
            game.OpenPhone(PhoneUI.App.Business);
            Ticks(game, 2, dt);
            game.Phone.Close();
            Debug.Log($"[NG Smoke] business event ok: festival week taco takings {plain.Revenue} -> {fest.Revenue}; {line}");

            // 11. The news: stories written from all that, shown in the app.
            Need(game.NewsAdded > news0 && life.News.Count > 0, "no news");
            game.OpenPhone(PhoneUI.App.News);
            Ticks(game, 2, dt);
            Need(game.Phone.NewsShown == life.News.Count, "news app didn't list the stories");
            game.Phone.Open(PhoneUI.App.Life);
            Ticks(game, 2, dt);
            game.Phone.Close();
            Debug.Log($"[NG Smoke] news ok: {game.NewsAdded - news0} new stories, latest \"{life.News[life.News.Count - 1].Headline}\"");

            // Saved: schema 4 with the life block.
            game.Session.Save();
            var back = SaveCodec.Decode(SaveBridge.Read(SaveCodec.UnityProgressKey));
            Need(back != null && back.SchemaVersion >= 4 && back.Life.Owned.Count == life.Owned.Count && back.Life.Worn.Equals(life.Worn)
                 && back.Life.MeetRep == life.MeetRep && back.Life.FishSold == life.FishSold && back.Life.News.Count == life.News.Count, "life not saved");
            Debug.Log($"[NG Smoke] round 6 life save ok: schema {back.SchemaVersion}, {back.Life.Owned.Count} clothes, {back.Life.News.Count} stories");
            game.RestartAtSafehouse();
            game.City.Pursuit.CalmDown();
            Ticks(game, 10, dt);
        }
    }
}
#endif
