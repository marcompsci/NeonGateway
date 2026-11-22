using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 7, phases 17-24: side hustles and running the businesses, wired into the street loop (hooks called from
    /// GameFeatures.cs; the rules are in NeonCore/Hustle and NeonCore/Economy). Gullway rideshare shifts in your own car,
    /// fuel on every owned car (HUD gauge, stations, limp mode and a tow when it runs dry), the taco truck trading at event
    /// spots, street soccer and the pickup clinic at the Sundial Beach pitch, the weekly skate comp (judged from the plaza
    /// line), house flips ticking over, and the staff. Saved in `PlayerProgress.Round7.Hustle` (schema 5). The panels and
    /// the HUD bits are in UI/HustlePanels.cs, the phone pages in UI/HustlePhone.cs.
    /// </summary>
    public sealed partial class Bootstrap
    {
        public enum HustlePrompt { None, Pitch, Refuel, Truck, Tow }

        public HustlePanels HustleUi { get; private set; }
        public RideShift Ride { get; private set; }
        public TruckEvent Truck { get; private set; }
        public HustlePrompt HPrompt => hPrompt;
        public int HPromptIndex => hPromptIndex;
        /// <summary>A hustle panel (the pitch) holds the street.</summary>
        public bool HustleBusy => HustleUi != null && HustleUi.IsOpen;
        bool HustleFrozen => HustleBusy;
        public Shootout CurrentShootout { get; private set; }
        public Juggle CurrentJuggle { get; private set; }
        public Clinic CurrentClinic { get; private set; }
        /// <summary>The last comp run judged (for the smoke test and the toast).</summary>
        public double LastCompRun { get; private set; } = -1;
        public int RidesFinished { get; private set; }

        HustleState Hustle => Session.Progress.Round7.Hustle;
        HustlePrompt hPrompt;
        int hPromptIndex = -1;
        float hPromptClock, hustleClock;
        double hustleDriven;
        int limpIndex = -1;
        double limpSpeed;
        bool warnedEmpty, warnedLow;
        SkatePlaza watchedSkate;
        int skateSessionsSeen = -1;
        readonly double[] judges = new double[3];
        SplitMix64 hustleRng = new SplitMix64(0x5EED);

        void InitHustle()
        {
            Ride = new RideShift();
            Truck = new TruckEvent();
            HustleUi = new HustlePanels(menus, this);
            hustleRng = new SplitMix64((ulong)Environment.TickCount | 3UL);
            MapPlaces.Register(PlaceKind.Court, "Sundial Beach pitch", StreetSoccer.PenaltySpot, "Penalties, keepie-uppies and a daily pickup clinic you can coach.");
            foreach (var s in Fuel.Stations) MapPlaces.Register(PlaceKind.Garage, s.Name, s.At, s.Charger ? "Fuel and EV charging." : "Fuel.");
            foreach (var s in FoodTruck.Spots) MapPlaces.Register(PlaceKind.Food, "Truck spot: " + s.Name, s.At, $"{s.Blurb} Open {s.Opens:00}:00-{s.Closes:00}:00.");
        }

        void CloseHustle()
        {
            if (Ride != null && Ride.Online && Session?.Progress != null) Ride.GoOffline(Session.Progress);
            if (Truck != null && Truck.Open) Truck.Close(Session.Progress, "Closed up", Session.Now);
            EndPitch();
            HustleUi?.CloseSheet();
        }

        void ResetHustle()
        {
            CloseHustle();
            hustleDriven = 0;
            limpIndex = -1;
            warnedEmpty = warnedLow = false;
            watchedSkate = null;
            skateSessionsSeen = -1;
        }

        /// <summary>The player's own car they're driving, or null (and its garage slot).</summary>
        OwnedVehicle OwnCar(out int slot, out int index)
        {
            slot = index = -1;
            if (City == null || !(City.CurrentVehicleIndex is int i) || !ownedSlot.TryGetValue(i, out int s) || s < 0 || s >= Session.Progress.Garage.Count) return null;
            slot = s; index = i;
            return Session.Progress.Garage[s];
        }

        public bool InTruck => OwnCar(out _, out _) is OwnedVehicle v && FoodTruck.IsTruck(v.Model);

        // MARK: Per fixed step

        void StepHustle(List<CityEvent> events)
        {
            if (City == null || Session.Progress.Profile == null || Ride == null) return;
            var p = Session.Progress;
            double impact = 0;
            for (int i = 0; i < events.Count; i++) if (events[i].Kind == CityEventKind.Impact && events[i].Amount > impact) impact = events[i].Amount;
            if (City.Stats.Driven < hustleDriven) hustleDriven = City.Stats.Driven;
            double driven = City.Stats.Driven - hustleDriven;
            hustleDriven = City.Stats.Driven;
            var car = OwnCar(out int slot, out int index);
            // Fuel (phase 23).
            if (car != null)
            {
                if (driven > 0) Fuel.Burn(car, driven / Rideshare.PointsPerKm);
                var v = City.Vehicles[index];
                if (Fuel.Empty(car))
                {
                    // Limp mode: a third of the top speed (re-applied if the garage tuning reset the spec).
                    if (limpIndex != index || v.Spec.MaxSpeed > limpSpeed * 1.01)
                    {
                        limpIndex = index;
                        limpSpeed = v.Spec.MaxSpeed * Fuel.LimpSpeedShare;
                        var spec = v.Spec; spec.MaxSpeed = limpSpeed; v.Spec = spec;
                    }
                    if (!warnedEmpty)
                    {
                        warnedEmpty = true;
                        Hud.Toast(Fuel.Spec(car.Model).Electric ? "BATTERY FLAT: limping. Charge up or call a tow" : "OUT OF FUEL: limping. Get to a station or call a tow", Ui.Danger);
                        Audio.MenuCue(Cue.Failure);
                    }
                }
                else
                {
                    if (limpIndex == index) { limpIndex = -1; PrepareOwned(index, keepHull: true); }
                    warnedEmpty = false;
                    if (Fuel.Low(car) && !warnedLow) { warnedLow = true; Hud.Toast($"Low {(Fuel.Spec(car.Model).Electric ? "battery" : "fuel")}: about {Fuel.RangeLeft(car):0.0} km left. Stations are on the map", Ui.Sunset); }
                    else if (!Fuel.Low(car)) warnedLow = false;
                }
            }
            // Gullway (phase 17).
            if (Ride.Online)
            {
                var cv = City.CurrentVehicle;
                var input = new RideInput
                {
                    Position = City.PlayerPosition, Speed = cv != null ? cv.State.Speed : 0, Dt = VehicleDynamics.FixedStep,
                    Driven = car != null ? driven : 0, Impact = impact, InOwnCar = car != null, Busy = Missions.Active,
                    HeatStars = City.Pursuit.Heat.Stars, Hour = hour, Day = p.Life.Day, Raining = Weather.Raining,
                    Dirt = cv != null ? cv.Dirt : 0, FuelPerKm = car != null ? Fuel.Spec(car.Model).CostPerKm : 0,
                };
                RideEvent(Ride.Step(p, City.District, input, Session.Now));
            }
            // The food truck (phase 22).
            if (Truck.Open)
            {
                var cv = City.CurrentVehicle;
                Truck.Step(p, City.PlayerPosition, cv != null ? cv.State.Speed : 99, hour, Weather.Raining, VehicleDynamics.FixedStep, Session.Now);
                if (!Truck.Open) TruckClosed();
            }
        }

        void RideEvent(RideShift.Event e)
        {
            var r = Ride.Request;
            switch (e)
            {
                case RideShift.Event.NewRequest:
                    Hud.Toast($"{Rideshare.AppName.ToUpperInvariant()}: {r.Rider} · {r.PickupName} → {r.DropName} · {Ui.Credits(r.Fare)}{(r.Surge > 1 ? $" (×{r.Surge:0.0} surge)" : "")}", Ui.Gold);
                    Audio.MenuCue(Cue.Pickup);
                    Haptics.Selection();
                    break;
                case RideShift.Event.Expired:
                    Hud.Toast("Request expired: someone else took it", Ui.Dim);
                    break;
                case RideShift.Event.Arrived:
                    Hud.Toast($"{r.Rider.Split(',')[0]} is getting in…", Ui.Teal);
                    break;
                case RideShift.Event.PickedUp:
                    SetWaypoint(r.Drop);
                    Hud.Toast($"Take them to {r.DropName}, {r.ToArea}. Smooth and on time for five stars", Ui.Teal);
                    Hud.Caption("[Car door]");
                    break;
                case RideShift.Event.Dropped:
                    RidesFinished++;
                    if (Session.Progress.Log.Waypoint is Vec2 w && (w - r.Drop).Length < 200) ClearWaypoint();
                    Hud.Toast($"{new string('*', Ride.LastStars)} {Rideshare.Explain(Ride.LastNotes)}  Fare {Ui.Credits(Ride.LastFare)} − fee {Ui.Credits(Ride.LastFee)} + tip {Ui.Credits(Ride.LastTip)}  ·  after fuel & wear {Ui.Credits(Ride.LastTakeHome)}", Ride.LastStars >= 4 ? Ui.Good : Ui.Sunset);
                    Audio.MenuCue(Cue.Cash);
                    Haptics.Success();
                    Session.Save();
                    break;
            }
        }

        void TruckClosed()
        {
            Hud.Toast($"TACO TRUCK: {Truck.Closed}. {Truck.Sold} sold, {Ui.Credits(Truck.Revenue)} in (food cost {Ui.Credits(Truck.Sold * FoodTruck.PortionCost)}, margin {Ui.Credits(Truck.Margin)})", Ui.Good);
            Audio.MenuCue(Cue.Cash);
            Session.Save();
        }

        // MARK: While the street runs

        void StreetTickHustle(float dt)
        {
            if (State != Mode.Playing || City == null || Session.Progress.Profile == null || HustleUi == null) return;
            var p = Session.Progress;
            hPromptClock -= dt;
            if (hPromptClock <= 0) { hPromptClock = 0.25f; RefreshHustlePrompt(); }
            // The skate comp: a plaza line that ended and was filed is a judged run.
            if (skateSessionsSeen < 0) skateSessionsSeen = p.Log.SkateSessions;
            if (Skate != null && Skate.Active) watchedSkate = Skate;
            else if (watchedSkate != null)
            {
                var run = watchedSkate;
                watchedSkate = null;
                if (p.Log.SkateSessions > skateSessionsSeen) CompRun(run.Score, run.Airs, run.Grinds, run.Tricks);
            }
            skateSessionsSeen = p.Log.SkateSessions;
            hustleClock -= dt;
            if (hustleClock <= 0)
            {
                hustleClock = 2f;
                if (Flips.Advance(p, Session.Now) > 0) { Hud.Toast("FLIPS: a renovation is finished. See the FLIPS app", Ui.Teal); Session.Save(); }
            }
        }

        void CompRun(int score, int airs, int grinds, int tricks)
        {
            var p = Session.Progress;
            int week = BusinessWeek.Week(Session.Now);
            if (!SkateComp.Skating(Hustle, week)) return;
            double s = SkateComp.RecordRun(p, week, score, airs, grinds, tricks, Session.Now, judges);
            LastCompRun = s;
            var h = Hustle;
            string line = $"{SkateComp.Name.ToUpperInvariant()} RUN {h.CompRuns}/{SkateComp.Runs}: judges {judges[0]:0.0} · {judges[1]:0.0} · {judges[2]:0.0} = {s:0.0}";
            if (h.CompFiled) line += $"  ·  you finish {SkateComp.Ordinal(h.CompPlace)}" + (SkateComp.Prize(h.CompPlace) > 0 ? $", +{Ui.Credits(SkateComp.Prize(h.CompPlace))}" : "");
            Hud.Toast(line, Ui.Gold);
            Audio.MenuCue(h.CompFiled && h.CompPlace <= 3 ? Cue.Success : Cue.Checkpoint);
            Session.Save();
        }

        void RefreshHustlePrompt()
        {
            hPrompt = HustlePrompt.None;
            hPromptIndex = -1;
            if (Frozen || Recovering > 0 || TaxiRiding || (Skate != null && Skate.Active) || Missions.Active) { HustleUi.ShowPrompt(null); return; }
            var p = Session.Progress;
            var car = OwnCar(out int slot, out _);
            if (City.IsOnFoot)
            {
                if (LifeSpots.Near(City.PlayerPosition, StreetSoccer.PenaltySpot, StreetSoccer.UseRadius)) hPrompt = HustlePrompt.Pitch;
            }
            else if (car != null && City.CurrentVehicle.State.Speed < 40)
            {
                int st = Fuel.StationAt(City.PlayerPosition);
                if (Fuel.Empty(car)) { hPrompt = HustlePrompt.Tow; hPromptIndex = slot; }
                if (st >= 0 && car.Fuel < 0.98) { hPrompt = HustlePrompt.Refuel; hPromptIndex = st; }
                else if (!Truck.Open && FoodTruck.IsTruck(car.Model) && Properties.Owned(PropertyID.TacoTruck, p) != null && FoodTruck.SpotAt(City.PlayerPosition, hour) >= 0)
                { hPrompt = HustlePrompt.Truck; hPromptIndex = FoodTruck.SpotAt(City.PlayerPosition, hour); }
            }
            HustleUi.ShowPrompt(hPrompt == HustlePrompt.None ? null : PromptText());
        }

        string promptCache;
        HustlePrompt promptCacheKind;
        int promptCacheIndex = -2, promptCacheCost = -1;

        /// <summary>Prompt labels, rebuilt only when what they say changes (the prompt refreshes four times a second).</summary>
        string PromptText()
        {
            int cost = -1;
            if (hPrompt == HustlePrompt.Refuel && OwnCar(out _, out _) is OwnedVehicle car) cost = Fuel.CostToFill(car, Fuel.Stations[hPromptIndex]);
            if (hPrompt == promptCacheKind && hPromptIndex == promptCacheIndex && cost == promptCacheCost && promptCache != null) return promptCache;
            promptCacheKind = hPrompt; promptCacheIndex = hPromptIndex; promptCacheCost = cost;
            switch (hPrompt)
            {
                case HustlePrompt.Pitch: promptCache = "PLAY · BEACH PITCH"; break;
                case HustlePrompt.Refuel: promptCache = $"{(Fuel.Spec(OwnCar(out _, out _).Model).Electric ? "CHARGE" : "FILL UP")} · {Ui.Credits(cost)}"; break;
                case HustlePrompt.Truck: promptCache = "OPEN THE TRUCK · " + FoodTruck.Spots[hPromptIndex].Name.ToUpperInvariant(); break;
                case HustlePrompt.Tow: promptCache = $"CALL A TOW · {Ui.Credits(Math.Min(Fuel.TowFee, Math.Max(0, Session.Progress.Credits)))}"; break;
                default: promptCache = null; break;
            }
            return promptCache;
        }

        /// <summary>The hustle prompt button (or the smoke test) uses it.</summary>
        public void UseHustlePrompt()
        {
            var k = hPrompt;
            hPrompt = HustlePrompt.None;
            HustleUi.ShowPrompt(null);
            switch (k)
            {
                case HustlePrompt.Pitch: OpenPitch(); break;
                case HustlePrompt.Refuel: Hud.Toast(Refuel(), Ui.Good); break;
                case HustlePrompt.Truck: Hud.Toast(OpenTruck(), Ui.Good); break;
                case HustlePrompt.Tow: Hud.Toast(CallTow(), Ui.Teal); break;
            }
        }

        // MARK: Every frame

        void TickHustle(float dt)
        {
            if (HustleUi == null) return;
            if (State != Mode.Playing || (Frozen && HustleUi.PromptShown != null)) HustleUi.ShowPrompt(null);
            if (HustleBusy && !Phone.IsOpen && !Pause.IsOpen) Controls.SetVisible(false);
            if (CurrentShootout != null) CurrentShootout.Advance(dt);
            if (CurrentJuggle != null && !CurrentJuggle.Done)
            {
                CurrentJuggle.Advance(dt);
                if (CurrentJuggle.Done) HustleUi.Said(FinishJuggle());
            }
            if (CurrentClinic != null && !CurrentClinic.Done)
            {
                CurrentClinic.Advance(dt);
                if (CurrentClinic.Done) HustleUi.Said(FinishClinic());
            }
            var car = State == Mode.Playing && City != null ? OwnCar(out _, out _) : null;
            HustleUi.Tick(dt, car, Ride, Missions.Active);
        }

        // MARK: Gullway (phase 17)

        public string GoOnline()
        {
            if (Ride.Online) return "You're already online.";
            if (OwnCar(out _, out _) == null) return $"Get in one of your own cars first: {Rideshare.AppName} drivers use their own car.";
            Ride.GoOnline(hustleRng.Next());
            Audio.MenuCue(Cue.Checkpoint);
            return $"Online. Surge now ×{Rideshare.Surge(hour, Session.Progress.Life.Day, Weather.Raining):0.0} ({Rideshare.SurgeWhy(hour, Session.Progress.Life.Day, Weather.Raining)}). Requests pop up on screen.";
        }

        public string GoOffline()
        {
            if (!Ride.Online) return "You're offline.";
            var t = Ride.GoOffline(Session.Progress);
            Session.Save();
            return $"Shift over: {t.Rides} rides, take-home {Ui.Credits(t.TakeHome)} ({Ui.Credits((int)Math.Round(t.PerHour))} per business hour).";
        }

        public bool AcceptRide()
        {
            if (!Ride.Accept()) return false;
            SetWaypoint(Ride.Request.Pickup);
            Hud.Toast($"Pick up {Ride.Request.Rider.Split(',')[0]} at {Ride.Request.PickupName}. Follow the blue line", Ui.Teal);
            return true;
        }

        public bool DeclineRide() => Ride.Decline();

        public void CancelRide()
        {
            bool aboard = Ride.Now == RideShift.Stage.Riding || Ride.Now == RideShift.Stage.Boarding;
            Ride.Cancel(Session.Progress);
            ClearWaypoint();
            Hud.Toast(aboard ? "Ride cancelled with the rider aboard: one star, no fare" : "Ride cancelled", Ui.Sunset);
        }

        // MARK: Fuel (phase 23)

        public string Refuel()
        {
            var car = OwnCar(out int slot, out int index);
            if (car == null) return "Drive one of your own cars to a station.";
            int st = Fuel.StationAt(City.PlayerPosition);
            var r = Fuel.Refuel(Session.Progress, slot, st, out int paid, Session.Now);
            if (r != null) return r == Fuel.Refusal.AlreadyFull ? "The tank's full." : r == Fuel.Refusal.NoCash ? "No cash on you (a tow is free when you're broke)." : "Pull in at a station first.";
            if (limpIndex == index) { limpIndex = -1; PrepareOwned(index, keepHull: true); }
            warnedEmpty = warnedLow = false;
            Audio.MenuCue(Cue.Cash);
            Hud.Caption(Fuel.Spec(car.Model).Electric ? "[Charger click]" : "[Fuel pump]");
            Session.Save();
            return $"{(Fuel.Spec(car.Model).Electric ? "Charged" : "Filled up")} at {Fuel.Stations[st].Name}: {Ui.Credits(paid)} · {Mathf.RoundToInt((float)car.Fuel * 100)}%";
        }

        public string CallTow()
        {
            var car = OwnCar(out int slot, out int index);
            if (car == null) return "Tows are for your own cars.";
            int st = Fuel.Tow(Session.Progress, City.PlayerPosition, out int fee, Session.Now);
            var at = Fuel.Stations[st].At;
            City.Teleport(at, City.CurrentVehicle.State.Heading);
            City.Pursuit.CalmDown();
            Camera.Snap();
            Session.Save();
            return $"Towed to {Fuel.Stations[st].Name}" + (fee > 0 ? $" for {Ui.Credits(fee)}" : " (free: you're broke)") + ". Fill up here.";
        }

        // MARK: The food truck (phase 22)

        public string IssueTruck()
        {
            var r = FoodTruck.IssueTruck(Session.Progress);
            if (r != null) return "Buy the taco truck business first (Business app).";
            Session.Save();
            return "The truck's in your garage (a Ridgeback van). Pick it in the Garage app, stock up, and drive to an event spot.";
        }

        public string Restock(int portions)
        {
            int n = FoodTruck.Restock(Session.Progress, portions, Session.Now, out var why);
            if (n > 0) { Audio.MenuCue(Cue.Cash); Session.Save(); return $"Bought {n} portions for {Ui.Credits(n * FoodTruck.PortionCost)}. On board: {Hustle.TruckStock}."; }
            return why == FoodTruck.Refusal.Full ? "The fridge is full." : why == FoodTruck.Refusal.NoCash ? "Not enough cash." : "You need the taco truck business.";
        }

        public string OpenTruck()
        {
            var cv = City.CurrentVehicle;
            var r = Truck.Start(Session.Progress, City.PlayerPosition, cv != null ? cv.State.Speed : 99, hour, InTruck);
            switch (r)
            {
                case null:
                    Audio.MenuCue(Cue.Checkpoint);
                    return $"Hatch open at {FoodTruck.Spots[Truck.Spot].Name}: about {FoodTruck.Customers(Truck.Spot, Session.Progress.Life, Weather.Raining):0} customers an hour. {Hustle.TruckStock} portions on board.";
                case FoodTruck.Refusal.NoStock: return "No food on board: restock in the Hustle app first.";
                case FoodTruck.Refusal.Closed: return "The crowd isn't here at this hour.";
                case FoodTruck.Refusal.NotParked: return "Park first.";
                case FoodTruck.Refusal.NoTruck: return "Drive the truck (any van) here.";
                case FoodTruck.Refusal.NoBusiness: return "Buy the taco truck business first.";
                default: return "Not an event spot. They're on the map.";
            }
        }

        public void CloseTruck()
        {
            if (!Truck.Open) return;
            Truck.Close(Session.Progress, "Closed up", Session.Now);
            TruckClosed();
        }

        // MARK: Street soccer (phase 18)

        int SoccerDay => Session.Progress.Life.Day;

        public void OpenPitch()
        {
            var at = City.Foot.Position;
            var goal = StreetSoccer.Goal - at;
            City.Foot = new VehicleState(at, goal.Length > 1 ? Math.Atan2(goal.Y, goal.X) : City.Foot.Heading);
            Controls.SetVisible(false);
            HustleUi.OpenPitch();
            BeginSoccer();      // round 8: the 3D pitch (Meta/Soccer3D.cs)
        }

        public Shootout StartShootout()
        {
            CurrentJuggle = null; CurrentClinic = null;
            CurrentShootout = new Shootout(hustleRng.Next());
            return CurrentShootout;
        }

        public KickResult? Kick(double? power = null)
        {
            var s = CurrentShootout;
            if (s == null || s.Done) return null;
            double used = power ?? s.Power;
            var r = s.ShootWith(used);
            SoccerKicked(s, r, used);
            Hud.Caption(r == KickResult.Goal ? "[Net ripples]" : r == KickResult.Post ? "[Clang]" : r == KickResult.Saved ? "[Glove smack]" : "[Whoosh]");
            Audio.MenuCue(r == KickResult.Goal ? Cue.Checkpoint : Cue.Failure);
            if (r == KickResult.Goal) Haptics.Selection();
            return r;
        }

        public string FinishShootout()
        {
            var s = CurrentShootout;
            if (s == null || s.Taken == 0) return null;
            CurrentShootout = null;
            int prize = StreetSoccer.RecordShootout(Session.Progress, SoccerDay, s.Goals, s.Taken, Session.Now);
            Session.Save();
            return $"{s.Goals}/{s.Taken} scored. Today's best {Hustle.PenaltyDailyBest}, record {Hustle.PenaltyBest}." + (prize > 0 ? $"  +{Ui.Credits(prize)}" : "  (today's prizes are paid out)");
        }

        public Juggle StartJuggle()
        {
            CurrentShootout = null; CurrentClinic = null;
            CurrentJuggle = new Juggle();
            return CurrentJuggle;
        }

        public bool JuggleTap()
        {
            var j = CurrentJuggle;
            if (j == null || j.Done) return false;
            bool ok = j.Tap();
            if (ok) { Haptics.Selection(); Soccer?.Touch(); }
            if (j.Done) HustleUi.Said(FinishJuggle());
            return ok;
        }

        public string FinishJuggle()
        {
            var j = CurrentJuggle;
            if (j == null) return null;
            CurrentJuggle = null;
            int prize = StreetSoccer.RecordJuggle(Session.Progress, SoccerDay, j.Touches, Session.Now);
            Session.Save();
            return $"{j.Touches} touches ({j.Perfects} perfect). Today's best {Hustle.JuggleDailyBest}, record {Hustle.JuggleBest}." + (prize > 0 ? $"  +{Ui.Credits(prize)}" : "");
        }

        public Clinic StartClinic()
        {
            if (!Clinic.CanRun(Hustle, SoccerDay)) return null;
            CurrentShootout = null; CurrentJuggle = null;
            CurrentClinic = new Clinic(hustleRng.Next());
            return CurrentClinic;
        }

        public bool ClinicCall(int choice)
        {
            var c = CurrentClinic;
            if (c == null || c.Done) return false;
            bool ok = c.Call(choice);
            Audio.MenuCue(ok ? Cue.Checkpoint : Cue.Failure);
            if (c.Done) HustleUi.Said(FinishClinic());
            return ok;
        }

        public string FinishClinic()
        {
            var c = CurrentClinic;
            if (c == null || !c.Done) return null;
            CurrentClinic = null;
            int players = Clinic.Players(Hustle.ClinicRep);
            int profit = Clinic.Record(Session.Progress, SoccerDay, c.Score, Session.Now);
            Session.Save();
            Audio.MenuCue(Cue.Cash);
            return $"Clinic done: {c.Score}/{Clinic.Calls} calls right with {players} players. Profit {Ui.Credits(profit)} after the {Ui.Credits(Clinic.Permit)} permit. Word of mouth {Hustle.ClinicRep}/100.";
        }

        void EndPitch()
        {
            CurrentShootout = null;
            CurrentJuggle = null;
            CurrentClinic = null;
        }

        /// <summary>The pitch sheet closed: file what was played, back to the street.</summary>
        public void HustleSheetClosed()
        {
            if (CurrentShootout != null && CurrentShootout.Taken > 0) Hud.Toast(FinishShootout(), Ui.Gold);
            if (CurrentJuggle != null && CurrentJuggle.Touches > 0) Hud.Toast(FinishJuggle(), Ui.Gold);
            EndPitch();
            EndSoccer();
            if (State == Mode.Playing && !Indoors && !Phone.IsOpen && !Pause.IsOpen && !LifeBusy) Controls.SetVisible(true);
            Camera.Snap();
        }

        // MARK: The skate comp (phase 19)

        public string EnterComp()
        {
            int week = BusinessWeek.Week(Session.Now);
            var r = SkateComp.Enter(Session.Progress, week, Session.Now);
            if (r == SkateComp.Refusal.AlreadyEntered) return "You're already in this week's comp.";
            if (r == SkateComp.Refusal.NotEnoughCredits) return $"The entry fee is {Ui.Credits(SkateComp.EntryFee)}.";
            Session.Save();
            return $"Entered {SkateComp.Name}. Skate three lines at the Sundial skate plaza (step on the start pad); your best run counts.";
        }

        // MARK: Flips (phase 20)

        public string BuyFlip(int listing)
        {
            var offers = Flips.Listings(BusinessWeek.Week(Session.Now));
            if (listing < 0 || listing >= offers.Count) return Flips.Message(Flips.Refusal.NotListed);
            var r = Flips.Buy(Session.Progress, offers[listing], Session.Now);
            if (r != null) return Flips.Message(r.Value);
            Audio.MenuCue(Cue.Cash);
            Session.Save();
            return $"Bought {offers[listing].House.Address} for {Ui.Credits(offers[listing].Asking)}. Holding costs start now: {Ui.Credits(Flips.HoldingPerHour(offers[listing].House))} per business hour.";
        }

        public string Renovate(string house, Renovation r)
        {
            var why = Flips.Renovate(Session.Progress, house, r, Session.Now);
            if (why != null) return Flips.Message(why.Value);
            Session.Save();
            return $"{Flips.Name(r)}: the crew starts now, done in {Flips.Hours(r):0} business hours.";
        }

        public string SellFlip(string house)
        {
            var q = Flips.Sell(Session.Progress, house, Session.Now, out var why);
            if (q == null) return Flips.Message(why.Value);
            var v = q.Value;
            Audio.MenuCue(v.Profit >= 0 ? Cue.Success : Cue.Failure);
            Session.Save();
            return $"Sold for {Ui.Credits(v.SalePrice)}. Profit {Ui.Credits(v.Profit)} on {Ui.Credits(v.CashIn)} put in: ROI {v.Roi * 100:0.0}%.";
        }

        // MARK: Staff (phase 21)

        public string Hire(PropertyID id, int pay)
        {
            var r = Staffing.Hire(Session.Progress, id, pay, Session.Now);
            if (r == Staffing.Refusal.Full) return $"{Staffing.MaxPerBusiness} people is all it has room for.";
            if (r == Staffing.Refusal.NotEnoughCredits) return $"Recruiting and training costs {Ui.Credits(Staffing.HiringCost(id))}.";
            if (r == Staffing.Refusal.NotOwned) return "Buy the business first.";
            Audio.MenuCue(Cue.Cash);
            Session.Save();
            var s = Hustle.Staff[Hustle.Staff.Count - 1];
            return $"{Staffing.Names[s.Name]} starts at the {id.Spec().Name}: {Ui.Credits(Staffing.Wage(id, pay))} per business hour.";
        }

        public string LetGo(PropertyID id)
        {
            var r = Staffing.LetGo(Session.Progress, id, Session.Now);
            Session.Save();
            return r == null ? "They've moved on. Wages stop now." : "Nobody works there.";
        }

        public string SetPay(PropertyID id, int pay)
        {
            Staffing.SetPay(Session.Progress, id, pay, Session.Now);
            Session.Save();
            return $"Pay at the {id.Spec().Name}: {Staffing.PayLabels[pay].ToLowerInvariant()} ({Ui.Credits(Staffing.Wage(id, pay))}/h each). Morale follows over the next few hours.";
        }

        // MARK: Smoke-test hooks

        /// <summary>Moves the player's car (with them in it) to a point, stopped.</summary>
        public void ScriptPlaceCar(Vec2 at, double heading = 0)
        {
            City.Teleport(at, heading);
            if (City.CurrentVehicle is CityVehicle v) { var s = v.State; s.Velocity = Vec2.Zero; v.State = s; }
        }

        public int ScriptOwnSlot() => OwnCar(out int slot, out _) != null ? slot : -1;
    }
}
