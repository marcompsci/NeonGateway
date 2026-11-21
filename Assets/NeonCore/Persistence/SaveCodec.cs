using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Saves for the Unity build, plus a one-way import of the Swift app's saves.
    ///
    /// Unity keys (written): "neon.unity.progress.v1", "neon.unity.settings.v1".
    /// Swift keys (read only, never written): "neon.progress.v1", "neon.settings.v1".
    ///
    /// Like Swift `SaveCodec`, reading never throws: a damaged blob gives a fresh value, missing fields keep
    /// their defaults, unknown fields are ignored, and a schema newer than this build knows counts as fresh.
    /// </summary>
    public static class SaveCodec
    {
        public const string UnityProgressKey = "neon.unity.progress.v1";
        public const string UnitySettingsKey = "neon.unity.settings.v1";
        public const string SwiftProgressKey = "neon.progress.v1";
        public const string SwiftSettingsKey = "neon.settings.v1";

        // MARK: Unity progress

        public static string Encode(PlayerProgress p)
        {
            var bests = new Dictionary<string, object>();
            foreach (var kv in p.MissionBests)
                bests[kv.Key] = new Dictionary<string, object>
                {
                    ["bestScore"] = kv.Value.BestScore, ["bestTime"] = kv.Value.BestTime, ["timesCompleted"] = kv.Value.TimesCompleted,
                };
            var garage = new List<object>();
            foreach (var v in p.Garage)
                garage.Add(new Dictionary<string, object> { ["model"] = VehicleRaw(v.Model), ["colour"] = v.Colour, ["finish"] = v.Finish.ToString().ToLowerInvariant() });
            var entries = new List<object>();
            foreach (var e in p.Books.Entries)
                entries.Add(new Dictionary<string, object> { ["id"] = e.Id, ["time"] = e.Time, ["amount"] = e.Amount, ["category"] = e.Category.RawValue(), ["note"] = e.Note });
            var totals = new Dictionary<string, object>();
            foreach (var kv in p.Books.Totals) totals[kv.Key] = kv.Value;
            var props = new List<object>();
            foreach (var o in p.Properties)
                props.Add(new Dictionary<string, object>
                {
                    ["kind"] = o.Kind.RawValue(), ["level"] = o.Level, ["lastCollected"] = o.LastCollected, ["invested"] = o.Invested, ["lifetimeProfit"] = o.LifetimeProfit,
                });
            var skills = new Dictionary<string, object>();
            foreach (var kv in p.Skills.Xp) skills[kv.Key] = kv.Value;
            var root = new Dictionary<string, object>
            {
                ["schemaVersion"] = p.SchemaVersion,
                ["credits"] = p.Credits,
                ["reputationXP"] = p.ReputationXP,
                ["completedJobs"] = p.CompletedJobs,
                ["bestEscapeStreak"] = p.BestEscapeStreak,
                ["currentEscapeStreak"] = p.CurrentEscapeStreak,
                ["upgrades"] = new Dictionary<string, object> { ["speed"] = p.Upgrades.Speed, ["handling"] = p.Upgrades.Handling, ["durability"] = p.Upgrades.Durability },
                ["missionBests"] = bests,
                ["garage"] = garage,
                ["selectedVehicle"] = p.SelectedVehicle,
                ["books"] = new Dictionary<string, object> { ["entries"] = entries, ["totals"] = totals, ["nextID"] = p.Books.NextID },
                ["profile"] = p.Profile == null ? null : EncodeProfile(p.Profile),
                ["properties"] = props,
                ["skills"] = new Dictionary<string, object> { ["xp"] = skills },
                ["challenge"] = new Dictionary<string, object>
                {
                    ["week"] = p.Challenge.Week, ["bestTime"] = p.Challenge.BestTime, ["medal"] = p.Challenge.Medal?.RawValue(),
                    ["attempts"] = p.Challenge.Attempts, ["golds"] = p.Challenge.Golds,
                },
                ["playtime"] = p.PlaytimeSeconds,
                ["tutorialStep"] = p.TutorialStep,
                ["tutorialDone"] = p.TutorialDone,
                ["jobBoardSeed"] = p.JobBoardSeed,
                ["importedFromSwift"] = p.ImportedFromSwift,
                ["settings"] = p.Settings == null ? null : EncodeSettingsObject(p.Settings),
            };
            return Json.Write(root);
        }

        /// <summary>Null when there's no save, it's damaged, or it's from a newer schema.</summary>
        public static PlayerProgress Decode(string json)
        {
            var d = Json.ParseObject(json);
            if (d == null) return null;
            int schema = d.Int("schemaVersion", PlayerProgress.CurrentSchema);
            if (schema > PlayerProgress.CurrentSchema) return null;
            var p = new PlayerProgress
            {
                Credits = d.Int("credits"),
                ReputationXP = d.Int("reputationXP"),
                CompletedJobs = d.Int("completedJobs"),
                BestEscapeStreak = d.Int("bestEscapeStreak"),
                CurrentEscapeStreak = d.Int("currentEscapeStreak"),
                Upgrades = DecodeUpgrades(d.Obj("upgrades")),
                SelectedVehicle = d.Int("selectedVehicle"),
                PlaytimeSeconds = Math.Max(0, d.Double("playtime")),
                TutorialStep = d.Int("tutorialStep"),
                TutorialDone = d.Bool("tutorialDone"),
                JobBoardSeed = d.Long("jobBoardSeed", 1),
                ImportedFromSwift = d.Bool("importedFromSwift"),
            };
            DecodeBests(d.Obj("missionBests"), p);
            var garage = new List<OwnedVehicle>();
            foreach (var item in d.Arr("garage") ?? new List<object>())
            {
                if (!(item is Dictionary<string, object> g) || !(VehicleFromRaw(g.Str("model")) is VehicleID model)) continue;
                var v = new OwnedVehicle(model) { Colour = g.Int("colour", -1) };
                var f = g.Str("finish");
                v.Finish = f == "metallic" ? PaintFinish.Metallic : f == "matte" ? PaintFinish.Matte : PaintFinish.Gloss;
                if (v.Colour >= PaintShop.Colours.Count) v.Colour = -1;
                garage.Add(v);
            }
            if (garage.Count > 0) p.Garage = garage;
            if (p.SelectedVehicle < 0 || p.SelectedVehicle >= p.Garage.Count) p.SelectedVehicle = 0;
            p.Books = DecodeBooks(d.Obj("books"), unity: true);
            if (d.Obj("profile") is Dictionary<string, object> prof) p.Profile = DecodeProfile(prof);
            foreach (var item in d.Arr("properties") ?? new List<object>())
            {
                if (!(item is Dictionary<string, object> o) || !(PropertyIDExtensions.FromRaw(o.Str("kind")) is PropertyID kind)) continue;
                if (Properties.Owned(kind, p) != null) continue;
                p.Properties.Add(new OwnedProperty
                {
                    Kind = kind, Level = Math.Min(Properties.MaxLevel, Math.Max(1, o.Int("level", 1))),
                    LastCollected = o.Double("lastCollected"), Invested = o.Int("invested"), LifetimeProfit = o.Int("lifetimeProfit"),
                });
            }
            DecodeSkills(d.Obj("skills"), p);
            DecodeChallenge(d.Obj("challenge"), p);
            if (d.Obj("settings") is Dictionary<string, object> s) p.Settings = DecodeSettingsObject(s);
            return p;
        }

        /// <summary>Swift `SaveCodec.loadProgress`: always a usable value.</summary>
        public static PlayerProgress LoadProgress(string json) => Decode(json) ?? new PlayerProgress();

        // MARK: Swift import (read-only)

        /// <summary>
        /// Converts the Swift app's "neon.progress.v1" JSON (schema 1...4) into a Unity save: cash, reputation,
        /// jobs, streaks, upgrades, mission bests, the garage, the ledger, the character, businesses (their tills
        /// restart empty: the Swift ones ran on the wall clock), skills and the challenge record. Weapons, designs,
        /// the league, the bank and online state don't exist in the Unity build and are left out. Null if the blob
        /// is missing, damaged or newer than the Swift schema this knows (4).
        /// </summary>
        public static PlayerProgress ImportSwift(string json)
        {
            var d = Json.ParseObject(json);
            if (d == null) return null;
            if (d.Int("schemaVersion", 4) > 4) return null;
            var p = new PlayerProgress
            {
                Credits = Math.Max(0, d.Int("credits")),
                ReputationXP = Math.Max(0, d.Int("reputationXP")),
                CompletedJobs = d.Int("completedJobs"),
                BestEscapeStreak = d.Int("bestEscapeStreak"),
                CurrentEscapeStreak = d.Int("currentEscapeStreak"),
                Upgrades = DecodeUpgrades(d.Obj("upgrades")),
                SelectedVehicle = d.Int("selectedVehicle"),
                ImportedFromSwift = true,
            };
            DecodeBests(d.Obj("missionBests"), p);
            var garage = new List<OwnedVehicle>();
            foreach (var item in d.Arr("garage") ?? new List<object>())
                if (item is Dictionary<string, object> g && VehicleFromRaw(g.Str("model")) is VehicleID model && model != VehicleID.HarborPatrol && model != VehicleID.Hauler)
                    garage.Add(new OwnedVehicle(model));
            if (garage.Count > 0) p.Garage = garage;
            if (p.SelectedVehicle < 0 || p.SelectedVehicle >= p.Garage.Count) p.SelectedVehicle = 0;
            p.Books = DecodeBooks(d.Obj("books"), unity: false);
            if (d.Obj("profile") is Dictionary<string, object> prof) p.Profile = ImportSwiftProfile(prof);
            foreach (var item in d.Arr("properties") ?? new List<object>())
            {
                if (!(item is Dictionary<string, object> o) || !(PropertyIDExtensions.FromRaw(o.Str("kind")) is PropertyID kind)) continue;
                if (Properties.Owned(kind, p) != null) continue;
                p.Properties.Add(new OwnedProperty
                {
                    Kind = kind, Level = Math.Min(Properties.MaxLevel, Math.Max(1, o.Int("level", 1))),
                    LastCollected = 0, Invested = o.Int("invested", kind.Spec().Price), LifetimeProfit = o.Int("lifetimeProfit"),
                });
            }
            DecodeSkills(d.Obj("skills"), p);
            DecodeChallenge(d.Obj("challenge"), p);
            // A Swift player who made a character already knows the controls.
            if (p.Profile != null) { p.TutorialDone = true; p.TutorialStep = Tutorial.StepCount; }
            return p;
        }

        /// <summary>Swift skin 0 is the deepest of 5 tones; Unity tone 0 is the lightest of 10.</summary>
        static readonly int[] SwiftSkin = { 9, 7, 5, 3, 1 };
        /// <summary>Swift hair styles ("Short", "Buzz", "Curls", "Long", "Bun", "Locs", "Bob & bangs", "Ponytail", "Bald").</summary>
        static readonly int[] SwiftHair = { 2, 1, 5, 10, 11, 7, 9, 8, 0 };

        public static PlayerProfile ImportSwiftProfile(Dictionary<string, object> d)
        {
            int Wrap(int v, int n) => ((v % n) + n) % n;
            var p = new PlayerProfile
            {
                Name = PlayerProfile.CleanName(d.Str("name")) ?? "Ace",
                SkinTone = SwiftSkin[Wrap(d.Int("skin"), SwiftSkin.Length)],
                HairColour = Wrap(d.Int("hair"), 5),
                TopColour = Wrap(d.Int("jacket"), 8),
                Hair = SwiftHair[Wrap(d.Int("hairStyle"), SwiftHair.Length)],
                Build = Wrap(d.Int("build", 1), 4),
                Frame = Wrap(d.Int("frame"), 2),
            };
            int facial = Wrap(d.Int("facialHair"), 3);
            p.Beard = facial == 0 ? 0 : facial == 1 ? 1 : 3;
            // Outfits: Jacket, T-shirt, Hoodie, Tank top, Plaid shirt, Jumpsuit, Blouse & skirt, Cardigan.
            switch (Wrap(d.Int("outfit"), 8))
            {
                case 0: p.Top = 0; p.Jacket = true; break;
                case 1: p.Top = 0; p.Jacket = false; break;
                case 2: p.Top = 4; p.Jacket = false; break;
                case 3: p.Top = 3; p.Jacket = false; break;
                case 4: p.Top = 2; p.Jacket = false; break;
                case 5: p.Top = 1; p.Jacket = false; p.BottomColour = p.TopColour; break;
                case 6: p.Top = 2; p.Jacket = false; p.Bottom = 2; break;
                default: p.Top = 1; p.Jacket = true; break;
            }
            return p.Normalized();
        }

        /// <summary>The Swift "neon.settings.v1" options that mean something here (sound, haptics, frame rate,
        /// hand, radio). Null if missing or damaged.</summary>
        public static GameSettings ImportSwiftSettings(string json)
        {
            var d = Json.ParseObject(json);
            if (d == null) return null;
            var s = new GameSettings
            {
                Haptics = d.Bool("hapticsOn", true),
                LeftHanded = d.Bool("leftHanded"),
                RadioOn = d.Bool("radioOn", true),
                FrameRate = d.Int("frameRate", 60) <= 30 ? 30 : 60,
            };
            if (!d.Bool("soundOn", true)) s.MasterVolume = 0;
            if (s.FrameRate == 30) s.Graphics = GraphicsQuality.Performance;
            return s.Normalized();
        }

        // MARK: Settings

        public static string EncodeSettings(GameSettings s) => Json.Write(EncodeSettingsObject(s));

        public static GameSettings DecodeSettings(string json)
        {
            var d = Json.ParseObject(json);
            return d == null ? null : DecodeSettingsObject(d);
        }

        static Dictionary<string, object> EncodeSettingsObject(GameSettings s) => new Dictionary<string, object>
        {
            ["masterVolume"] = (double)s.MasterVolume, ["musicVolume"] = (double)s.MusicVolume, ["sfxVolume"] = (double)s.SfxVolume,
            ["haptics"] = s.Haptics, ["cameraSensitivity"] = (double)s.CameraSensitivity, ["invertLook"] = s.InvertLook,
            ["graphics"] = s.Graphics == GraphicsQuality.Performance ? "performance" : "quality", ["frameRate"] = s.FrameRate,
            ["useMph"] = s.UseMph, ["leftHanded"] = s.LeftHanded, ["radioOn"] = s.RadioOn, ["radioStation"] = s.RadioStation,
        };

        static GameSettings DecodeSettingsObject(Dictionary<string, object> d)
        {
            var def = new GameSettings();
            return new GameSettings
            {
                MasterVolume = (float)d.Double("masterVolume", def.MasterVolume),
                MusicVolume = (float)d.Double("musicVolume", def.MusicVolume),
                SfxVolume = (float)d.Double("sfxVolume", def.SfxVolume),
                Haptics = d.Bool("haptics", def.Haptics),
                CameraSensitivity = (float)d.Double("cameraSensitivity", def.CameraSensitivity),
                InvertLook = d.Bool("invertLook", def.InvertLook),
                Graphics = d.Str("graphics") == "performance" ? GraphicsQuality.Performance : GraphicsQuality.Quality,
                FrameRate = d.Int("frameRate", def.FrameRate),
                UseMph = d.Bool("useMph", def.UseMph),
                LeftHanded = d.Bool("leftHanded", def.LeftHanded),
                RadioOn = d.Bool("radioOn", def.RadioOn),
                RadioStation = d.Int("radioStation", def.RadioStation),
            }.Normalized();
        }

        // MARK: Shared pieces

        static Dictionary<string, object> EncodeProfile(PlayerProfile p) => new Dictionary<string, object>
        {
            ["name"] = p.Name, ["frame"] = p.Frame, ["build"] = p.Build, ["skinTone"] = p.SkinTone, ["hair"] = p.Hair,
            ["hairColour"] = p.HairColour, ["beard"] = p.Beard, ["top"] = p.Top, ["jacket"] = p.Jacket, ["topColour"] = p.TopColour,
            ["bottom"] = p.Bottom, ["bottomColour"] = p.BottomColour, ["shoeColour"] = p.ShoeColour,
        };

        static PlayerProfile DecodeProfile(Dictionary<string, object> d)
        {
            var def = new PlayerProfile();
            return new PlayerProfile
            {
                Name = d.Str("name", def.Name), Frame = d.Int("frame", def.Frame), Build = d.Int("build", def.Build),
                SkinTone = d.Int("skinTone", def.SkinTone), Hair = d.Int("hair", def.Hair), HairColour = d.Int("hairColour", def.HairColour),
                Beard = d.Int("beard", def.Beard), Top = d.Int("top", def.Top), Jacket = d.Bool("jacket", def.Jacket),
                TopColour = d.Int("topColour", def.TopColour), Bottom = d.Int("bottom", def.Bottom),
                BottomColour = d.Int("bottomColour", def.BottomColour), ShoeColour = d.Int("shoeColour", def.ShoeColour),
            }.Normalized();
        }

        static UpgradeLevels DecodeUpgrades(Dictionary<string, object> u) =>
            u == null ? default : new UpgradeLevels(Clamp(u.Int("speed")), Clamp(u.Int("handling")), Clamp(u.Int("durability")));

        static int Clamp(int level) => Math.Min(UpgradeShop.MaxLevel, Math.Max(0, level));

        static void DecodeBests(Dictionary<string, object> bests, PlayerProgress p)
        {
            if (bests == null) return;
            foreach (var kv in bests)
                if (kv.Value is Dictionary<string, object> b)
                    p.MissionBests[kv.Key] = new MissionBest(b.Int("bestScore"), b.OptDouble("bestTime"), b.Int("timesCompleted"));
        }

        static Books DecodeBooks(Dictionary<string, object> d, bool unity)
        {
            var books = new Books();
            if (d == null) return books;
            foreach (var item in d.Arr("entries") ?? new List<object>())
            {
                // Entries with a category this build doesn't know are skipped, not fatal (Swift `Lossy`).
                if (!(item is Dictionary<string, object> e) || !(LedgerCategoryExtensions.FromRaw(e.Str("category")) is LedgerCategory cat)) continue;
                books.Entries.Add(new LedgerEntry
                {
                    Id = e.Int("id"), Time = unity ? e.Double("time") : 0, Amount = e.Int("amount"), Category = cat, Note = e.Str("note", ""),
                });
            }
            if (d.Obj("totals") is Dictionary<string, object> totals)
                foreach (var kv in totals)
                    if (kv.Value is double n) books.Totals[kv.Key] = (int)n;
            books.NextID = d.Int("nextID", books.Entries.Count);
            if (books.Entries.Count > Books.KeepEntries) books.Entries.RemoveRange(0, books.Entries.Count - Books.KeepEntries);
            return books;
        }

        static void DecodeSkills(Dictionary<string, object> d, PlayerProgress p)
        {
            if (d?.Obj("xp") is Dictionary<string, object> xp)
                foreach (var kv in xp)
                    if (kv.Value is double n && n > 0) p.Skills.Xp[kv.Key] = (int)n;
        }

        static void DecodeChallenge(Dictionary<string, object> c, PlayerProgress p)
        {
            if (c == null) return;
            p.Challenge = new ChallengeState
            {
                Week = c.Int("week", -1), BestTime = c.OptDouble("bestTime"), Medal = MedalExtensions.FromRaw(c.Str("medal")),
                Attempts = c.Int("attempts"), Golds = c.Int("golds"),
            };
        }

        /// <summary>Swift `VehicleID` raw values are the case names in camelCase ("vesper", "razorNoir").</summary>
        public static string VehicleRaw(VehicleID id)
        {
            var s = id.ToString();
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        public static VehicleID? VehicleFromRaw(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            foreach (var id in VehicleIDExtensions.AllCases) if (VehicleRaw(id) == raw) return id;
            return null;
        }
    }
}
