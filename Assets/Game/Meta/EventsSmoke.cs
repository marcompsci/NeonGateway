#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    public static partial class FeatureSmoke
    {
        static partial void RunEvents8(Bootstrap game, float dt) => EventsSmoke.Run(game, dt);
    }

    /// <summary>
    /// The round-8 events part of the Editor smoke test (FeatureSmoke calls Run): fog, heat and storm on and off, the
    /// festival's dressing and its trade, a night-market purchase, the league finals with three rivals, the helicopter
    /// at five stars losing sight under the tunnel, a scored stunt jump, a neon tag, a verified landmark photo, the
    /// calendar and the round-8 save. One "[NG Smoke] ... ok" line each; any failure throws.
    /// </summary>
    public static class EventsSmoke
    {
        static void Ticks(Bootstrap game, int n, float dt) { for (int i = 0; i < n; i++) game.Tick(dt); }

        static void Need(bool ok, string what) { if (!ok) throw new Exception("events8: " + what); }

        static void OnFoot(Bootstrap game, float dt)
        {
            for (int i = 0; i < 40 && game.City.CurrentVehicle != null; i++) { game.City.CurrentVehicle.State.Velocity = Vec2.Zero; game.Tick(dt); }
            if (game.City.CurrentVehicle != null) { game.ScriptEnterExit(); Ticks(game, 70, dt); }
            Need(game.City.IsOnFoot, "couldn't get out of the car");
        }

        static void Day(Bootstrap game, int day, float hour)
        {
            var s = game.Events8;
            game.SetHour(hour);
            s.Day = day;
            s.LastHour = hour;
        }

        public static void Run(Bootstrap game, float dt, string shots = "Logs/shots")
        {
            var p = game.Session.Progress;
            var s = game.Events8;
            var d = game.City.District;
            game.RestartAtSafehouse();
            Ticks(game, 10, dt);
            float keepHour = game.Hour;
            try
            {
                Weather(game, dt, s, d);
                FestivalAndMarket(game, dt, p, s, shots);
                Finals(game, dt, p, s);
                Helicopter(game, dt, s, shots);
                Stunt(game, dt, s);
                TagsAndPhotos(game, dt, s);
                CalendarAndSave(game, dt, p, s);
            }
            finally
            {
                game.ForceWeather = null;
                game.ForceFestival = game.ForceMarket = game.ForceFireworks = null;
                game.Heli.Reset();
                game.City.Pursuit.CalmDown();
                game.EventsUi.Close();
                if (game.Phone.IsOpen) game.Phone.Close();
                Day(game, 3, keepHour);
                game.RestartAtSafehouse();
                Ticks(game, 10, dt);
            }
        }

        static void Weather(Bootstrap game, float dt, EventsState s, District d)
        {
            Day(game, 2, 22f);
            var wharf = EventPlaces.T(85, 51.5);
            game.City.Teleport(wharf, 0);
            game.ForceWeather = WeatherEvent.MarineFog;
            Ticks(game, 30, dt);
            float bayFog = game.Sky8.FogBank, fogEnd = RenderSettings.fogEndDistance;
            Need(bayFog > 0.9f && fogEnd < 200f, $"no fog bank at the wharf ({bayFog:0.00}, fog to {fogEnd:0} m)");
            game.City.Teleport(EventPlaces.T(20, 10), 0);
            Ticks(game, 30, dt);
            float hillFog = game.Sky8.FogBank;
            Need(hillFog < bayFog && hillFog > 0.1f, $"hill fog {hillFog:0.00} vs bay {bayFog:0.00}");

            Day(game, 2, 14f);
            game.City.Teleport(EventPlaces.T(44.6, 31.5), 0);   // beside Aurora Plaza's shade
            game.ForceWeather = WeatherEvent.Heatwave;
            int turned = game.ShadeTurns;
            Ticks(game, 200, dt);
            Need(game.Sky8.Heat > 0.9f && game.Sky8.FogBank < 0.01f, $"heat {game.Sky8.Heat:0.00}, fog left {game.Sky8.FogBank:0.00}");
            Need(game.WeatherFx8.ShimmerAlpha > 0.01f, "no heat shimmer");
            Debug.Log($"[NG Smoke] heatwave: {game.ShadeTurns - turned} people turned for the shade near the plaza");

            game.ForceWeather = WeatherEvent.Thunderstorm;
            Ticks(game, 5, dt);
            game.Weather.SetRain(true, instant: true);   // soak the street now (it takes ~25 s by itself)
            int paced = game.PacedCars;
            Ticks(game, 80, dt);
            Need(game.StormRaining && game.Weather.Raining && game.Weather.Wind > 0.9f, $"storm: rain {game.Weather.Raining}, wind {game.Weather.Wind:0.00}");
            Need(game.City.Weather == NeonCore.Weather.Rain, "no wet-road grip in the storm");
            Need(game.WeatherFx8.SplashesAlive > 0, "no puddle splashes");
            int trafficNow = game.City.Traffic.Count;
            int capped = CityWeather.CappedCars(game.City);
            // Cars may already carry the storm cap from an earlier pace pass, so check the caps, not just new changes.
            Need(trafficNow == 0 || capped == trafficNow || game.PacedCars > paced, $"storm traffic not slowed ({capped}/{trafficNow} cars capped)");

            game.ForceWeather = WeatherEvent.Clear;
            Ticks(game, 30, dt);
            Need(!game.StormRaining && game.Sky8.FogBank < 0.01f && game.Sky8.Heat < 0.01f, "the weather events didn't switch off");
            game.ForceWeather = null;
            Need(s.WeatherSeen[1] > 0 && s.WeatherSeen[2] > 0 && s.WeatherSeen[3] > 0 && s.WeatherLog.Count >= 3, "not in the weather log");
            Debug.Log($"[NG Smoke] weather events ok: fog bank {bayFog:0.00} at the wharf (fog to {fogEnd:0} m) / {hillFog:0.00} in the hills, heat haze + shimmer, storm rain + wind + {game.WeatherFx8.SplashesAlive} splashes, {game.PacedCars - paced} traffic caps over {trafficNow} cars, all off again; log {s.WeatherLog.Count}");
        }

        static void FestivalAndMarket(Bootstrap game, float dt, PlayerProgress p, EventsState s, string shots)
        {
            // A taco truck to show the trade.
            if (Properties.Owned(PropertyID.TacoTruck, p) == null) p.Properties.Add(new OwnedProperty { Kind = PropertyID.TacoTruck, Level = 1, LastCollected = game.Session.Now });
            var taco = Properties.Owned(PropertyID.TacoTruck, p);
            Day(game, 5, 15f);
            Ticks(game, 70, dt);
            Need(!game.FestivalOn8, "festival on a normal day");
            BusinessWeek.Advance(p, game.Session.Now);
            if (p.Life.Market == MarketKind.FestivalWeek) { p.Life.Market = MarketKind.Steady; s.MarketForced = false; }
            int quiet = Properties.TillFor(p, taco, game.Session.Now + 900).Revenue;

            Day(game, EventCalendar.FestivalStart, 21.2f);   // a festival day, fireworks time
            game.City.Teleport(Festival.Centre, 0);
            game.Camera.Snap();
            Ticks(game, 75, dt);
            Need(game.FestivalOn8 && game.Dressing8.FestivalShown, "the festival isn't on");
            Need(game.Dressing8.StallCount >= Festival.StallColumns.Length + NightMarket.Stalls.Length && game.Dressing8.FestivalBulbs > 100, $"dressing: {game.Dressing8.StallCount} stalls, {game.Dressing8.FestivalBulbs} bulbs");
            Need(p.Life.Market == MarketKind.FestivalWeek && s.MarketForced, $"market is {p.Life.Market}");
            int busy = Properties.TillFor(p, taco, game.Session.Now + 900).Revenue;
            Need(busy > quiet, $"takings not boosted ({quiet} -> {busy})");
            Need(s.FestivalsVisited > 0 && s.FireworksSeen > 0, "visit / fireworks not counted");
            Ticks(game, 240, dt);
            Need(game.Dressing8.Launched > 0 && game.Dressing8.Bursts > 0, $"fireworks: {game.Dressing8.Launched} up, {game.Dressing8.Bursts} bursts");
            Need(game.EventCrowdShown > 0, "no festival crowd");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_festival.png"), Shots.Grab(game.Camera.Cam));
            var jobs = game.FestivalJobs();
            Need(jobs.Count == 2, "festival jobs");
            game.StartJob(jobs[0]);
            Need(game.Missions.Active && Festival.IsFestivalJob(game.Missions.Def), "festival job didn't start");
            game.Missions.End(MissionOutcome.Quit);
            Ticks(game, 5, dt);
            Debug.Log($"[NG Smoke] festival ok: {game.Dressing8.StallCount} stalls, {game.Dressing8.FestivalBulbs} lights, {game.Dressing8.DrawCalls} draws, {game.EventCrowdShown} people, {game.Dressing8.Bursts} fireworks bursts ({game.Dressing8.SparksAlive} sparks), taco till {quiet} -> {busy}, job \"{jobs[0].Title}\" ¢{jobs[0].BaseReward} started");

            Day(game, EventCalendar.FestivalStart + EventCalendar.FestivalDays + 1, 15f);
            Ticks(game, 70, dt);
            Need(!game.FestivalOn8 && !s.MarketForced && p.Life.Market != MarketKind.FestivalWeek || BusinessWeek.ConditionFor(p.Life.MarketWeek) == MarketKind.FestivalWeek, "the market wasn't put back");

            // Night market: Friday night, the parts stall.
            Day(game, 7, 20.5f);
            OnFoot(game, dt);
            game.City.Teleport(NightMarket.CounterAt(3), NightMarket.Stalls[3].heading + Math.PI);
            game.Camera.Snap();
            Ticks(game, 75, dt);
            Need(game.MarketOn8 && game.Dressing8.MarketShown, "the market isn't open");
            Need(game.EventsUi.PromptShown != null && game.EventsUi.PromptShown.Contains("SECOND GEAR"), $"prompt: {game.EventsUi.PromptShown}");
            game.UseEventsPrompt();
            Need(game.EventsUi.IsOpen && game.EventsUi.StallOpen == 3, "the stall sheet didn't open");
            p.Credits += 3_000;
            int before = p.Credits;
            var line = game.EventsUi.ScriptBuy("paintFogline");
            Need(s.Has(EventPaints.Fogline) && PaintShop.Unlocked(EventPaints.ColourOf(EventPaints.Fogline), p) && p.Credits == before - 900, "paint: " + line);
            var food = game.BuyAtMarket("garlicNoodles");
            Need(s.Snacks > 0, "food: " + food);
            game.EventsUi.Close();
            Need(s.MarketsVisited > 0, "market visit not counted");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_market.png"), Shots.Grab(game.Camera.Cam));
            Debug.Log($"[NG Smoke] night market ok: {game.Dressing8.MarketBulbs} bulbs, {game.EventCrowdShown} people, bought \"{line}\" and \"{food}\"");
        }

        static void Finals(Bootstrap game, float dt, PlayerProgress p, EventsState s)
        {
            p.Log.Unlock(RaceSeries.Unlock);
            Day(game, 6, 15f);   // Thursday
            RaceLeague.Roll(s, s.Day);
            s.Points[0] = 10; s.Points[1] = 7; s.Points[2] = 2;
            Need(RaceLeague.CanRace(p, s.Day) == null, "not qualified");
            var why = game.StartFinals();
            Need(why == null, "finals refused: " + why);
            Need(game.FinalsRunning && game.FinalsCountdown > 0f && game.City.CurrentVehicle != null, "no countdown in the car");
            Ticks(game, 220, dt);
            Need(game.Finals.Running, "the finals didn't start after the countdown");
            for (int k = 0; k < 3; k++) Need(game.FinalsGhost(k) != null && game.FinalsGhost(k).Root.activeSelf, $"rival {k} isn't on the road");
            var g0 = game.FinalsGhost(2).Root.transform.position;
            Ticks(game, 120, dt);
            float moved = (game.FinalsGhost(2).Root.transform.position - g0).magnitude;
            Need(moved > 3f, $"the rivals aren't racing ({moved:0.0} m)");
            // Through the gates in order.
            var gates = RaceLeague.Gates;
            for (int k = 1; k < gates.Count && game.Finals != null; k++)
            {
                var car = game.City.CurrentVehicle;
                Need(car != null, "fell out of the car");
                game.City.Teleport(gates[k].At, car.State.Heading);
                Ticks(game, 3, dt);
            }
            Need(game.LastFinals != null && !game.FinalsRunning, "the finals didn't finish");
            var r = game.LastFinals.Value;
            Need(r.Place >= 1 && r.Place <= 4 && s.FinalsRuns > 0, "no placing");
            Debug.Log($"[NG Smoke] league finals ok: {RaceSeries.Rivals[0].Name}, {RaceSeries.Rivals[1].Name} and {RaceSeries.Rivals[2].Name} raced as ghosts ({RaceLeague.RivalTime(0):0.0}/{RaceLeague.RivalTime(1):0.0}/{RaceLeague.RivalTime(2):0.0} s), {gates.Count} gates, P{r.Place}, prize {r.Prize}, paint {(r.PaintUnlocked ? "unlocked" : "no")}");
        }

        static void Helicopter(Bootstrap game, float dt, EventsState s, string shots)
        {
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
            Day(game, 4, 22.5f);
            var open = EventPlaces.T(60, 36.5);   // Harbor Avenue
            game.City.Teleport(open, 0);
            game.Camera.Snap();
            game.City.Pursuit.Heat.Points = 95;
            Ticks(game, 3, dt);
            Need(game.Heli.Active, $"no helicopter at {game.City.Pursuit.Heat.Stars} stars");
            int chases = s.HeliChases;
            bool seen = false;
            for (int i = 0; i < 400 && !seen; i++)
            {
                game.City.Pursuit.Heat.Points = Math.Max(game.City.Pursuit.Heat.Points, 92);
                game.City.Teleport(open, 0);
                game.Tick(dt);
                seen = game.Heli.Sees;
            }
            Need(seen, "the searchlight never found the player in the open");
            Need(game.HeliView.Visible && game.HeliView.ConeLength > 20f, $"helicopter view: visible {game.HeliView.Visible}, cone {game.HeliView.ConeLength:0} m");
            Need(game.City.Pursuit.Heat.TimeUnseen < 0.1, "being seen didn't hold the heat");
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, "play_helicopter.png"), Shots.Grab(game.Camera.Cam));
            var tunnel = Round7Places.EmberTunnel.Center + new Vec2(0, 1.4 * game.City.District.TileSize);
            game.City.Teleport(tunnel, 0);
            Ticks(game, 3, dt);
            Need(PoliceHelicopter.Covered(game.City.District, game.City.PlayerPosition) && !game.Heli.Sees, "still seen in the tunnel");
            game.City.Pursuit.Heat.Points = 20;
            Ticks(game, 3, dt);
            Need(game.Heli.Leaving || !game.Heli.Active, "it didn't head home at one star");
            Debug.Log($"[NG Smoke] helicopter ok: up at 5 stars ({s.HeliChases - chases + 1 > 0}), spotlight on the player, cone {game.HeliView.ConeLength:0} m, {game.HeliView.DrawCalls} draws, lost sight in {Round7Places.TunnelName}, leaving at 1 star");
            game.City.Pursuit.CalmDown();
            game.Heli.Reset();
            Ticks(game, 3, dt);
        }

        static void Stunt(Bootstrap game, float dt, EventsState s)
        {
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
            Day(game, 4, 13f);
            game.ScriptDriveOwnCar();
            Ticks(game, 5, dt);
            StuntResult? res = null;
            int ramp = -1;
            foreach (int i in new[] { 3, 6, 9, 5 })
            {
                res = game.ScriptStunt(i, StuntJumps.All[i].MinSpeed + 4, dt);
                ramp = i;
                if (res != null && res.Value.Cleared) break;
            }
            Need(res != null, "no jump happened");
            Need(res.Value.Cleared && s.Stunts.Contains(StuntJumps.All[ramp].Id), $"jump not cleared at {StuntJumps.All[ramp].Name}: {res.Value.Distance:0.0} m, crashed {res.Value.Crashed}");
            Need(game.LastStuntLift > 0.8f, $"the car wasn't lifted in the air ({game.LastStuntLift:0.00} m)");
            Need(Time.timeScale == 1f, "time stayed slowed");
            Debug.Log($"[NG Smoke] stunt jump ok: {StuntJumps.All[ramp].Name} cleared, {res.Value.Distance:0.0} m, {res.Value.Air:0.00} s air, peak lift {game.LastStuntLift:0.0} m, {res.Value.Score} pts; ramps {game.Collectibles8.RampDraws} draws");
        }

        static void TagsAndPhotos(Bootstrap game, float dt, EventsState s)
        {
            game.RestartAtSafehouse();
            Ticks(game, 5, dt);
            OnFoot(game, dt);
            int k = -1;
            for (int i = 0; i < NeonTags.Count; i++) if (!NeonTags.Found(s, i)) { k = i; break; }
            Need(k >= 0, "every tag already found");
            var t = NeonTags.All[k];
            game.City.Teleport(t.At + new Vec2(Math.Cos(t.Facing), Math.Sin(t.Facing)) * (2.5 * Units.PointsPerMetre), t.Facing + Math.PI);
            Ticks(game, 25, dt);
            Need(NeonTags.Found(s, k), $"tag {t.Name} not collected");
            Debug.Log($"[NG Smoke] neon tag ok: {t.Name} ({game.City.District.NeighborhoodName(t.At)}), {s.Tags.Count}/{NeonTags.Count}, tags {game.Collectibles8.TagDraws} draws");

            int w = PhotoHunt.IndexOf("wheel");
            var target = PhotoHunt.All[w];
            var at = new Vector3((float)(target.At.X / Units.PointsPerMetre), (float)target.Height, (float)(target.At.Y / Units.PointsPerMetre));
            var eye = at + new Vector3(-45f, -13f, -10f);
            var cam = game.Camera.Cam;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
            var line = game.SnapHunt();
            Need(line != null && s.Photos.Contains("wheel"), "the wheel photo wasn't verified");
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(eye - at));
            Need(game.SnapHunt() == null, "a photo looking away counted");
            Debug.Log($"[NG Smoke] photo hunt ok: {line}");
        }

        static void CalendarAndSave(Bootstrap game, float dt, PlayerProgress p, EventsState s)
        {
            Day(game, 5, 9f);
            s.RemindedDay = -1;
            Ticks(game, 70, dt);
            Need(s.RemindedDay == s.Day, "no morning reminders");
            var list = new List<CalendarEntry>();
            EventCalendar.Upcoming(s.Day, 10, list);
            bool fest = list.Exists(e => e.Kind == CalendarKind.Festival), market = list.Exists(e => e.Kind == CalendarKind.NightMarket), finals = list.Exists(e => e.Kind == CalendarKind.LeagueFinals);
            Need(fest && market && finals, $"calendar: festival {fest}, market {market}, finals {finals}");
            game.OpenPhone();
            game.Phone.Open(PhoneUI.App.Calendar);
            Need(game.Phone.Current == PhoneUI.App.Calendar, "the Calendar app didn't open");
            game.Phone.Open(PhoneUI.App.Collect);
            Need(game.Phone.Current == PhoneUI.App.Collect, "the Collect app didn't open");
            game.Phone.Close();
            Ticks(game, 3, dt);

            var json = SaveCodec.Encode(p);
            var back = SaveCodec.Decode(json);
            Need(back != null && back.Round8 != null, "round-8 save didn't decode");
            string a = Json.Write(EventsCodec.Encode(s)), b = Json.Write(EventsCodec.Encode(Round8State.Of(back)));
            Need(a == b, "round-8 block changed on the round trip");
            game.Session.Save();
            Debug.Log($"[NG Smoke] calendar and round-8 save ok: {list.Count} entries in 10 days, reminders shown, CALENDAR + COLLECT apps, {a.Length} bytes round-tripped");
        }
    }
}
#endif
