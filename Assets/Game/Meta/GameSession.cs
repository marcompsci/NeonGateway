using System;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The player's saved world: progress (credits, garage and paint, jobs, businesses, the created player,
    /// tutorial, play time) and settings, loaded and saved through SaveBridge under the Unity keys. On the first
    /// launch of the Unity build it imports the Swift app's progress and settings once (read only; the Swift
    /// keys are never written). Every money action goes through here so it's saved straight away.
    /// </summary>
    public sealed class GameSession
    {
        public PlayerProgress Progress { get; private set; }
        public GameSettings Settings { get; private set; }
        /// <summary>A save existed (or was imported) when the game started: Continue makes sense.</summary>
        public bool HasSave { get; private set; }
        public bool Imported { get; private set; }
        public event Action SettingsChanged;
        public int Saves { get; private set; }

        public double Now => Progress.PlaytimeSeconds;

        GameSession() { }

        public static GameSession Load()
        {
            var s = new GameSession();
            var json = SaveBridge.Read(SaveCodec.UnityProgressKey);
            var progress = SaveCodec.Decode(json);
            if (progress != null) s.HasSave = true;
            else
            {
                // First Unity launch: bring the Swift player's progress across, once.
                progress = SaveCodec.ImportSwift(SaveBridge.Read(SaveCodec.SwiftProgressKey));
                if (progress != null)
                {
                    s.HasSave = true;
                    s.Imported = true;
                    Debug.Log($"[NG Save] imported the Swift save: {progress.Credits} credits, {progress.Garage.Count} cars, {progress.Properties.Count} businesses");
                }
                else progress = new PlayerProgress();
            }
            s.Progress = progress;
            s.Settings = SaveCodec.DecodeSettings(SaveBridge.Read(SaveCodec.UnitySettingsKey))
                         ?? progress.Settings?.Normalized()
                         ?? SaveCodec.ImportSwiftSettings(SaveBridge.Read(SaveCodec.SwiftSettingsKey))
                         ?? new GameSettings();
            if (s.Imported) s.Save();
            return s;
        }

        /// <summary>Writes progress and settings (Unity keys only).</summary>
        public void Save()
        {
            Progress.Settings = Settings.Clone();
            SaveBridge.Write(SaveCodec.UnityProgressKey, SaveCodec.Encode(Progress));
            SaveBridge.Write(SaveCodec.UnitySettingsKey, SaveCodec.EncodeSettings(Settings));
            HasSave = true;
            Saves++;
        }

        public void SaveSettings()
        {
            SaveBridge.Write(SaveCodec.UnitySettingsKey, SaveCodec.EncodeSettings(Settings));
        }

        public void ChangeSettings(Action<GameSettings> change)
        {
            var next = Settings.Clone();
            change(next);
            Settings = next.Normalized();
            SaveSettings();
            SettingsChanged?.Invoke();
        }

        /// <summary>Starts over (settings are kept). The Swift save stays untouched either way.</summary>
        public void NewGame()
        {
            Progress = new PlayerProgress { Settings = Settings.Clone() };
            Save();
        }

        public void AddPlaytime(double dt) => Progress.PlaytimeSeconds += Math.Max(0, dt);

        public void CreatePlayer(PlayerProfile profile)
        {
            Progress.Profile = profile.Normalized();
            Progress.TutorialStep = 0;
            Progress.TutorialDone = false;
            Save();
        }

        // MARK: Money

        public string BuyBusiness(PropertyID id)
        {
            var r = Properties.Buy(id, Progress, Now);
            if (r != null) return r.Value.Message();
            Save();
            return $"The {id.Spec().Name} is yours. It starts earning now.";
        }

        public string UpgradeBusiness(PropertyID id)
        {
            var r = Properties.Upgrade(id, Progress, Now);
            if (r != null) return r.Value.Message();
            Save();
            return $"{id.Spec().Name} is level {Properties.Owned(id, Progress).Level}: more customers, a bigger till.";
        }

        public Properties.Till? CollectBusiness(PropertyID id)
        {
            var t = Properties.Collect(id, Progress, Now);
            if (t != null) Save();
            return t;
        }

        public Properties.Till CollectAll()
        {
            var t = Properties.CollectAll(Progress, Now);
            if (t.Revenue > 0) Save();
            return t;
        }

        public int? SellBusiness(PropertyID id)
        {
            var v = Properties.Sell(id, Progress, Now);
            if (v != null) Save();
            return v;
        }

        public PaintShop.Refusal? Respray(int slot, int colour, PaintFinish finish)
        {
            var r = PaintShop.Respray(Progress, slot, colour, finish, Now);
            if (r == null) Save();
            return r;
        }

        public void SelectCar(int slot)
        {
            if (slot < 0 || slot >= Progress.Garage.Count) return;
            Progress.SelectedVehicle = slot;
            Save();
        }

        public bool KeepCar(VehicleID model)
        {
            bool ok = GarageRules.Keep(model, Progress);
            if (ok) Save();
            return ok;
        }

        public int? SellCar(int slot)
        {
            var v = GarageRules.Sell(slot, Progress, Now);
            if (v != null) Save();
            return v;
        }

        // MARK: Round 3 shops (dealership, homes, garage, trophies, bank)

        /// <summary>Today's bank day (local calendar, Swift `GameClock.day`).</summary>
        public static int Today => Bank.Day(DateTime.UtcNow, TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow));

        public CarRefusal? BuyCar(VehicleID model)
        {
            var r = CarLineup.Acquire(model, Progress, Now);
            if (r == null) Save();
            return r;
        }

        public Homes.Refusal? BuyHome(HomeID id)
        {
            var r = Homes.Buy(id, Progress, Now);
            if (r == null) Save();
            return r;
        }

        public UpgradeShop.Refusal? BuyUpgrade(UpgradeTrack track)
        {
            var r = UpgradeShop.Buy(track, Progress, Now);
            if (r == null) Save();
            return r;
        }

        public int? FixPart(CarPart part, int slot)
        {
            var paid = Mechanic.Fix(part, slot, Progress, Now);
            if (paid != null) Save();
            return paid;
        }

        public CollisionRepair.Refusal? RepairBody(int slot)
        {
            var r = CollisionRepair.Repair(Progress, slot, Now);
            if (r == null) Save();
            return r;
        }

        public int? FitRims(RimSetup setup, int slot)
        {
            var r = RimShop.Fit(setup, slot, Progress, Now);
            if (r == null) Save();
            return r;
        }

        public Achievements.Refusal? ClaimTrophy(string id)
        {
            var r = Achievements.Claim(id, Progress, Now);
            if (r == null) Save();
            return r;
        }

        public Bank.Refusal? Deposit(int amount)
        {
            var r = Bank.Deposit(amount, Progress, Today, Now);
            if (r == null) Save();
            return r;
        }

        public Bank.Refusal? Withdraw(int amount)
        {
            var r = Bank.Withdraw(amount, Progress, Today, Now);
            if (r == null) Save();
            return r;
        }

        /// <summary>Interest since the last visit (when the Business app opens).</summary>
        public int AccrueInterest()
        {
            if (Progress.Bank.Balance <= 0 && Progress.Bank.LastInterestDay < 0) return 0;
            int paid = Bank.Accrue(Progress, Today, Now);
            if (paid > 0) Save();
            return paid;
        }

        public int ChargeFee(CityEventKind kind)
        {
            int paid = kind == CityEventKind.Busted ? StreetFees.Busted(Progress, Now)
                     : kind == CityEventKind.KnockedOut ? StreetFees.KnockedOut(Progress, Now)
                     : kind == CityEventKind.Ticketed ? StreetFees.Ticket(Progress, Now) : 0;
            if (paid > 0) Save();
            return paid;
        }
    }
}
