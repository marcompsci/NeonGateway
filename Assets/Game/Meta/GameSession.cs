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

        // Round 6: difficulty, densities, map filters and the active save slot (settings-type, kept in the settings key
        // under "round6"), and the slot's own extras (texts received and read).
        public UxPrefs Ux { get; private set; } = new UxPrefs();
        public SlotState Slot { get; private set; } = new SlotState();
        /// <summary>The neighbourhood the player was in at the last save (the slot picker shows it).</summary>
        public string LastArea = "";
        public event Action UxChanged;
        /// <summary>A save slot was loaded, copied over or deleted (the game rebuilds the street).</summary>
        public event Action SlotLoaded;

        public double Now => Progress.PlaytimeSeconds;

        GameSession() { }

        public static GameSession Load()
        {
            var s = new GameSession();
            var settingsJson = SaveBridge.Read(SaveCodec.UnitySettingsKey);
            s.Ux = UxPrefs.FromSettings(settingsJson);
            // Round 6: the active save slot is the truth once the single save has been moved into slot 1.
            PlayerProgress progress = null;
            bool fromSlot = false;
            if (s.Ux.SlotsReady)
            {
                var env = SaveSlots.Decode(SaveBridge.Read(SaveSlots.Key(s.Ux.ActiveSlot)));
                progress = env != null ? SaveCodec.Decode(env.Progress) : null;
                if (env != null) { s.Slot = env.State ?? new SlotState(); s.LastArea = env.Area ?? ""; }
                fromSlot = true;
            }
            if (!fromSlot) progress = SaveCodec.Decode(SaveBridge.Read(SaveCodec.UnityProgressKey));
            if (progress != null) s.HasSave = true;
            else if (fromSlot) progress = new PlayerProgress();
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
            s.Settings = SaveCodec.DecodeSettings(settingsJson)
                         ?? progress.Settings?.Normalized()
                         ?? SaveCodec.ImportSwiftSettings(SaveBridge.Read(SaveCodec.SwiftSettingsKey))
                         ?? new GameSettings();
            if (!s.Ux.SlotsReady)
            {
                // Round 6 migration: the existing save (or the Swift import) becomes slot 1. The Swift keys are only read.
                s.Ux.SlotsReady = true;
                s.Ux.ActiveSlot = 1;
                if (s.HasSave) s.Save();
                else s.SaveSettings();
                Debug.Log($"[NG Save] save slots ready: {(s.HasSave ? "the existing save is slot 1" : "no save yet")}");
            }
            else if (s.Imported) s.Save();
            return s;
        }

        /// <summary>Writes progress and settings (Unity keys only).</summary>
        public void Save()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();   // Round 8: perf.txt reports the main-thread cost
            Progress.Settings = Settings.Clone();
            var json = SaveCodec.Encode(Progress);
            SaveBridge.Write(SaveCodec.UnityProgressKey, json);
            SaveSettings();
            // Round 6: the same save, with its summary and extras, in the active slot (not a blank game nobody has
            // played yet, e.g. a save while the title is up after the slot was deleted).
            if (Progress.Profile != null || Progress.PlaytimeSeconds > 1)
                SaveBridge.Write(SaveSlots.Key(Ux.ActiveSlot), SaveSlots.Encode(SaveSlots.Make(Progress, json, LastArea, Slot, DateTime.Now)));
            HasSave = true;
            Saves++;
            SaveCount++;
            SaveMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        /// <summary>Round 8: every Save this session and the main-thread milliseconds they took (perf.txt).</summary>
        public static int SaveCount;
        public static double SaveMs;

        public void SaveSettings()
        {
            SaveBridge.Write(SaveCodec.UnitySettingsKey, UxPrefs.Merge(SaveCodec.EncodeSettings(Settings), Ux));
        }

        // MARK: Round 6 prefs and save slots

        public void ChangeUx(Action<UxPrefs> change)
        {
            var next = Ux.Clone();
            change(next);
            Ux = next.Normalized();
            SaveSettings();
            UxChanged?.Invoke();
        }

        public SlotEnvelope SlotInfo(int slot) => SaveSlots.Decode(SaveBridge.Read(SaveSlots.Key(slot)));

        /// <summary>Switches to `slot` (an empty slot starts a fresh game there). Returns true if it held a save.</summary>
        public bool LoadSlot(int slot)
        {
            slot = Math.Max(1, Math.Min(SaveSlots.Count, slot));
            var env = SlotInfo(slot);
            var progress = env != null ? SaveCodec.Decode(env.Progress) : null;
            Ux = Ux.Clone();
            Ux.ActiveSlot = slot;
            Ux.SlotsReady = true;
            Ux = Ux.Normalized();
            Progress = progress ?? new PlayerProgress { Settings = Settings.Clone() };
            Slot = progress != null ? env.State ?? new SlotState() : new SlotState();
            LastArea = progress != null ? env.Area ?? "" : "";
            HasSave = progress != null;
            if (HasSave) Save(); else { SaveBridge.Write(SaveCodec.UnityProgressKey, ""); SaveSettings(); }
            SlotLoaded?.Invoke();
            return HasSave;
        }

        /// <summary>Copies slot `from` over slot `to` (the active slot is saved first so the copy is current).</summary>
        public bool CopySlot(int from, int to)
        {
            if (from == to || from < 1 || to < 1 || from > SaveSlots.Count || to > SaveSlots.Count) return false;
            if (from == Ux.ActiveSlot && HasSave) Save();
            var raw = SaveBridge.Read(SaveSlots.Key(from));
            if (SaveSlots.Decode(raw) == null) return false;
            if (!SaveBridge.Write(SaveSlots.Key(to), raw)) return false;
            if (to == Ux.ActiveSlot) LoadSlot(to);
            return true;
        }

        /// <summary>Empties a slot. Deleting the slot in use leaves a fresh game in it.</summary>
        public bool DeleteSlot(int slot)
        {
            if (slot < 1 || slot > SaveSlots.Count) return false;
            if (!SaveBridge.Write(SaveSlots.Key(slot), "")) return false;
            if (slot == Ux.ActiveSlot)
            {
                Progress = new PlayerProgress { Settings = Settings.Clone() };
                Slot = new SlotState();
                LastArea = "";
                HasSave = false;
                SaveBridge.Write(SaveCodec.UnityProgressKey, "");
                SlotLoaded?.Invoke();
            }
            return true;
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
            Slot = new SlotState();
            LastArea = "";
            // Round 6: the slot's old game is replaced (it fills again once the new player is made).
            SaveBridge.Write(SaveSlots.Key(Ux.ActiveSlot), "");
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
