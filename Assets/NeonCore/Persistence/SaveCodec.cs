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
            foreach (var v in p.Garage) garage.Add(EncodeCar(v));
            var entries = new List<object>();
            foreach (var e in p.Books.Entries)
            {
                var entry = new Dictionary<string, object> { ["id"] = e.Id, ["time"] = e.Time, ["amount"] = e.Amount, ["category"] = e.Category.RawValue(), ["note"] = e.Note };
                if (e.Date != null) entry["date"] = e.Date;
                entries.Add(entry);
            }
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
                    ["ghost"] = p.Challenge.Ghost == null ? null : EncodeGhost(p.Challenge.Ghost),
                },
                ["career"] = EncodeCareer(p.Career),
                ["claimedAchievements"] = new List<string>(p.ClaimedAchievements),
                ["notifiedAchievements"] = new List<string>(p.NotifiedAchievements),
                ["bank"] = new Dictionary<string, object> { ["balance"] = p.Bank.Balance, ["lastInterestDay"] = p.Bank.LastInterestDay, ["interestEarned"] = p.Bank.InterestEarned },
                ["homes"] = new List<string>(p.Homes),
                ["designs"] = p.Designs.ConvertAll(EncodeDesign),
                ["designSerial"] = p.DesignSerial,
                ["playtime"] = p.PlaytimeSeconds,
                ["tutorialStep"] = p.TutorialStep,
                ["tutorialDone"] = p.TutorialDone,
                ["jobBoardSeed"] = p.JobBoardSeed,
                ["importedFromSwift"] = p.ImportedFromSwift,
                ["settings"] = p.Settings == null ? null : EncodeSettingsObject(p.Settings),
                ["cityLog"] = EncodeLog(p.Log),
                ["life"] = LifeCodec.Encode(p.Life),
                ["round7"] = Round7Codec.Encode(p.Round7),
                ["round8"] = Round8Codec.Encode(p.Round8),
                ["round9"] = (p.Round9 ?? new Round9State()).Encode(),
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
                DecodeCarExtras(g, v);
                v.Damage = DecodeDamage(g.Obj("damage"));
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
            DecodeShared(d, p);
            p.NotifiedAchievements = Strings(d.Arr("notifiedAchievements"));
            foreach (var raw in Strings(d.Arr("homes")))
                if (Homes.FromRaw(raw) is HomeID h && h != HomeID.SafehouseRow && !p.Homes.Contains(raw)) p.Homes.Add(raw);
            // Round 5 (schema 3): the city log. Older saves start one, seeded from what they've evidently seen.
            p.Log = DecodeLog(d.Obj("cityLog")) ?? new CityLog();
            if (schema < 3) MigrateLog(p);
            // Round 6 (schema 4): life in the city. Older saves start one, seeded from the clothes on and the career.
            p.Life = LifeCodec.Decode(d.Obj("life")) ?? new LifeState();
            if (schema < 4 || d.Obj("life") == null) LifeCodec.Migrate(p);
            // Round 7 (schema 5): side hustles and the other round-7 blocks. Older saves start a fresh block.
            p.Round7 = Round7Codec.Decode(d.Obj("round7")) ?? new Round7State();
            if (schema < 5 || d.Obj("round7") == null) Round7Codec.Migrate(p);
            // Round 8 (same schema): events, collectibles and the calendar. A save without the block starts one.
            p.Round8 = Round8Codec.Decode(d.Obj("round8"));
            if (p.Round8 == null) Round8Codec.Migrate(p);
            // Round 9 (same schema): per-system blocks, decoded lazily (a missing block is created and migrated on first use).
            p.Round9 = Round9State.Decode(d.Obj("round9")) ?? new Round9State();
            p.SchemaVersion = PlayerProgress.CurrentSchema;
            // A save from before trophies were announced: don't toast everything at once.
            if (d.Arr("notifiedAchievements") == null || schema < 3) Achievements.MarkAllAnnounced(p);
            return p;
        }

        /// <summary>Swift `SaveCodec.loadProgress`: always a usable value.</summary>
        public static PlayerProgress LoadProgress(string json) => Decode(json) ?? new PlayerProgress();

        // MARK: Swift import (read-only)

        /// <summary>
        /// Converts the Swift app's "neon.progress.v1" JSON (schema 1...4) into a Unity save: cash, reputation,
        /// jobs, streaks, upgrades, mission bests, the garage (with each car's design id, rims and wear), the ledger
        /// (entries keep their calendar date), the character, businesses (their tills restart empty: the Swift ones ran
        /// on the wall clock), skills, the bank, career totals, claimed trophies, paint designs and the challenge record
        /// with its ghost. Weapons, the league, daily streaks, design listings and online state don't exist in the Unity
        /// build and are left out. Every field is optional. Null if the blob is missing, damaged or newer than the
        /// Swift schema this knows (4).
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
                {
                    var car = new OwnedVehicle(model);
                    DecodeCarExtras(g, car);
                    garage.Add(car);
                }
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
            DecodeShared(d, p);
            // A Swift player who made a character already knows the controls.
            if (p.Profile != null) { p.TutorialDone = true; p.TutorialStep = Tutorial.StepCount; }
            MigrateLog(p);
            LifeCodec.Migrate(p);
            Round7Codec.Migrate(p);
            Round8Codec.Migrate(p);
            Achievements.MarkAllAnnounced(p);
            return p;
        }

        // MARK: Round 5 city log

        static Dictionary<string, object> EncodeLog(CityLog l)
        {
            var best = new Dictionary<string, object>();
            foreach (var kv in l.RaceBest) best[kv.Key] = Round(kv.Value);
            var o = new Dictionary<string, object>
            {
                ["areas"] = new List<string>(l.Areas), ["landmarks"] = new List<string>(l.Landmarks),
                ["deliveries"] = l.Deliveries, ["tows"] = l.Tows, ["taxiRides"] = l.TaxiRides, ["resprays"] = l.Resprays,
                ["carSwitches"] = l.CarSwitches, ["redLights"] = l.RedLights, ["roadblocks"] = l.Roadblocks,
                ["skateBest"] = l.SkateBest, ["skateSessions"] = l.SkateSessions, ["raceBest"] = best,
                ["raceWins"] = new List<string>(l.RaceWins), ["unlocks"] = new List<string>(l.Unlocks),
                ["completionPaid"] = l.CompletionPaid,
            };
            if (l.HasWaypoint) o["waypoint"] = new Dictionary<string, object> { ["x"] = Round(l.WaypointX), ["y"] = Round(l.WaypointY) };
            return o;
        }

        static CityLog DecodeLog(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var l = new CityLog
            {
                Deliveries = Math.Max(0, d.Int("deliveries")), Tows = Math.Max(0, d.Int("tows")), TaxiRides = Math.Max(0, d.Int("taxiRides")),
                Resprays = Math.Max(0, d.Int("resprays")), CarSwitches = Math.Max(0, d.Int("carSwitches")),
                RedLights = Math.Max(0, d.Int("redLights")), Roadblocks = Math.Max(0, d.Int("roadblocks")),
                SkateBest = Math.Max(0, d.Int("skateBest")), SkateSessions = Math.Max(0, d.Int("skateSessions")),
                CompletionPaid = d.Bool("completionPaid"),
            };
            var areas = new HashSet<string>(Discovery.Areas(District.PortAurora));
            foreach (var a in Strings(d.Arr("areas"))) if (areas.Contains(a) && !l.Areas.Contains(a)) l.Areas.Add(a);
            foreach (var id in Strings(d.Arr("landmarks")))
                if (!l.Landmarks.Contains(id) && KnownLandmark(id)) l.Landmarks.Add(id);
            if (d.Obj("raceBest") is Dictionary<string, object> best)
                foreach (var kv in best)
                    if (Array.IndexOf(RaceSeries.Ids, kv.Key) >= 0 && best.Double(kv.Key) is double t && t > 0) l.RaceBest[kv.Key] = t;
            foreach (var id in Strings(d.Arr("raceWins"))) if (Array.IndexOf(RaceSeries.Ids, id) >= 0 && !l.RaceWins.Contains(id)) l.RaceWins.Add(id);
            foreach (var tag in Strings(d.Arr("unlocks"))) l.Unlock(tag);
            if (d.Obj("waypoint") is Dictionary<string, object> w) l.Waypoint = new Vec2(w.Double("x"), w.Double("y"));
            return l;
        }

        static bool KnownLandmark(string id)
        {
            foreach (var m in Discovery.Landmarks) if (m.Id == id) return true;
            return false;
        }

        /// <summary>
        /// Schema 2 → 3 (and the Swift import): the city log starts with the neighbourhoods the player has evidently
        /// been to — the old docks map (where every earlier job ran), and wherever they own a home or finished a job —
        /// so the taxi has somewhere to go and nobody is paid again for streets they know. Chapter-2 unlocks earned by
        /// jobs already done are given too.
        /// </summary>
        public static void MigrateLog(PlayerProgress p)
        {
            var region = District.PortAurora;
            var log = p.Log ??= new CityLog();
            void Add(string area)
            {
                if (!string.IsNullOrEmpty(area) && area != region.Name && !log.Areas.Contains(area)) log.Areas.Add(area);
            }
            foreach (var n in District.PortAuroraDocks.Neighborhoods) Add(n.Name);
            foreach (var h in Homes.Owned(p)) Add(region.NeighborhoodName(Homes.Spawn(h, region).Position));
            foreach (var def in Missions.All)
            {
                if (!p.MissionBests.ContainsKey(def.Id.RawValue())) continue;
                foreach (var o in def.Objectives)
                    foreach (var z in o.Zones)
                        if (region.Zones.TryGetValue(z, out var zone)) Add(region.NeighborhoodName(zone.Rect.Center));
            }
            foreach (var def in ChapterTwo.All)
                if (p.MissionBests.ContainsKey(def.Id.RawValue()) && ChapterTwo.UnlockFor(def.Id) is (string tag, string _)) log.Unlock(tag);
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
            // Swift `reduceMotionOverride` (null = follow iOS): only an explicit true carries over.
            if (d.Get("reduceMotionOverride") is bool reduce && reduce) s.ReducedMotion = true;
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
            ["clearWeatherOnly"] = s.ClearWeatherOnly, ["textScale"] = (double)s.TextScale, ["colourBlindMarkers"] = s.ColourBlindMarkers,
            ["reducedMotion"] = s.ReducedMotion, ["highContrastHud"] = s.HighContrastHud, ["subtitles"] = s.Subtitles,
            ["adaptiveQuality"] = s.AdaptiveQuality, ["perfOverlay"] = s.PerfOverlay,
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
                ClearWeatherOnly = d.Bool("clearWeatherOnly", def.ClearWeatherOnly),
                TextScale = (float)d.Double("textScale", def.TextScale),
                ColourBlindMarkers = d.Bool("colourBlindMarkers", def.ColourBlindMarkers),
                ReducedMotion = d.Bool("reducedMotion", def.ReducedMotion),
                HighContrastHud = d.Bool("highContrastHud", def.HighContrastHud),
                Subtitles = d.Bool("subtitles", def.Subtitles),
                AdaptiveQuality = d.Bool("adaptiveQuality", def.AdaptiveQuality),
                PerfOverlay = d.Bool("perfOverlay", def.PerfOverlay),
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
                    Date = e.Str("date"),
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
                Attempts = c.Int("attempts"), Golds = c.Int("golds"), Ghost = DecodeGhost(c.Obj("ghost")),
            };
        }

        // MARK: Round 3 pieces (shared by the Unity save and the Swift import)

        /// <summary>Bank, career, claimed trophies, designs: the same JSON shape in both saves (Swift fields are a subset).</summary>
        static void DecodeShared(Dictionary<string, object> d, PlayerProgress p)
        {
            if (d.Obj("bank") is Dictionary<string, object> b)
                p.Bank = new BankAccount { Balance = Math.Max(0, b.Int("balance")), LastInterestDay = b.Int("lastInterestDay", -1), InterestEarned = Math.Max(0, b.Int("interestEarned")) };
            if (d.Obj("career") is Dictionary<string, object> c)
                p.Career = new CareerStats
                {
                    Driven = Math.Max(0, c.Double("driven")), Run = Math.Max(0, c.Double("run")), HitsLanded = Math.Max(0, c.Int("hitsLanded")),
                    Tickets = Math.Max(0, c.Int("tickets")), Photos = Math.Max(0, c.Int("photos")),
                    TopSpeed = Math.Max(0, c.Double("topSpeed")), LongestDrift = Math.Max(0, c.Double("longestDrift")),
                    Wrecks = Math.Max(0, c.Int("wrecks")), Repairs = Math.Max(0, c.Int("repairs")),
                    CarsBought = Math.Max(0, c.Int("carsBought")), UpgradesBought = Math.Max(0, c.Int("upgradesBought")),
                };
            foreach (var id in Strings(d.Arr("claimedAchievements"))) if (!p.ClaimedAchievements.Contains(id)) p.ClaimedAchievements.Add(id);
            foreach (var item in d.Arr("designs") ?? new List<object>())
                if (item is Dictionary<string, object> g && DecodeDesign(g) is PaintDesign design && !p.Designs.Exists(x => x.Id == design.Id)) p.Designs.Add(design);
            p.DesignSerial = Math.Max(0, d.Int("designSerial"));
        }

        static List<string> Strings(List<object> list)
        {
            var outList = new List<string>();
            if (list == null) return outList;
            foreach (var o in list) if (o is string str && str.Length > 0 && str.Length < 64) outList.Add(str);
            return outList;
        }

        static Dictionary<string, object> EncodeCareer(CareerStats c) => new Dictionary<string, object>
        {
            ["driven"] = c.Driven, ["run"] = c.Run, ["hitsLanded"] = c.HitsLanded, ["tickets"] = c.Tickets, ["photos"] = c.Photos,
            ["topSpeed"] = c.TopSpeed, ["longestDrift"] = c.LongestDrift, ["wrecks"] = c.Wrecks, ["repairs"] = c.Repairs,
            ["carsBought"] = c.CarsBought, ["upgradesBought"] = c.UpgradesBought,
        };

        static Dictionary<string, object> EncodeCar(OwnedVehicle v)
        {
            var g = new Dictionary<string, object> { ["model"] = VehicleRaw(v.Model), ["colour"] = v.Colour, ["finish"] = v.Finish.ToString().ToLowerInvariant() };
            if (v.Design != null) g["design"] = v.Design;
            if (v.Rims is RimSetup r) g["rims"] = new Dictionary<string, object> { ["style"] = RimRaw(r.Style), ["color"] = r.Color };
            if (v.Wear != null && v.Wear.Parts.Count > 0)
            {
                var w = new Dictionary<string, object>();
                foreach (var kv in v.Wear.Parts) w[kv.Key] = kv.Value;
                g["wear"] = w;
            }
            if (v.Damage != null && !v.Damage.IsClear)
            {
                var dents = new List<object>();
                foreach (var dent in v.Damage.Dents) dents.Add(new[] { Round(dent.X), Round(dent.Y), Round(dent.Z), Round(dent.Depth) });
                g["damage"] = new Dictionary<string, object> { ["hull"] = v.Damage.Hull, ["broken"] = (int)v.Damage.Broken, ["dents"] = dents };
            }
            // Round 7 (schema 5): the tank (left out when full).
            if (v.Fuel < 1) g["fuel"] = Round(Math.Max(0, v.Fuel));
            return g;
        }

        static double Round(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

        /// <summary>Design id, rims and wear (Swift `OwnedVehicle` fields; unknown or bad values are dropped).</summary>
        static void DecodeCarExtras(Dictionary<string, object> g, OwnedVehicle v)
        {
            var design = g.Str("design");
            v.Design = string.IsNullOrEmpty(design) || design.Length > 64 ? null : design;
            if (g.Obj("rims") is Dictionary<string, object> r && RimFromRaw(r.Str("style")) is RimStyle style)
            {
                int colour = r.Int("color");
                v.Rims = new RimSetup(style, colour >= 0 && colour < RimColors.Names.Length ? colour : 0);
            }
            if (g.Obj("wear") is Dictionary<string, object> w)
            {
                var wear = new CarWear();
                foreach (var kv in w)
                    if (kv.Value is double n && !double.IsNaN(n) && n > 0) wear.Parts[kv.Key] = Math.Min(1, n);
                v.Wear = wear.Parts.Count > 0 ? wear : null;
            }
            // Round 7: fuel 0...1 (missing = full, so older saves and the Swift import start with a full tank).
            double fuel = g.Double("fuel", 1);
            v.Fuel = double.IsNaN(fuel) || double.IsInfinity(fuel) ? 1 : Math.Min(1, Math.Max(0, fuel));
        }

        static DamageState DecodeDamage(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var s = new DamageState { Hull = Math.Max(0, Math.Min(99, d.Int("hull"))), Broken = (DamageState.Lamp)(d.Int("broken") & 15) };
            foreach (var item in d.Arr("dents") ?? new List<object>())
            {
                if (!(item is List<object> a) || a.Count < 4 || !(a[0] is double x) || !(a[1] is double y) || !(a[2] is double z) || !(a[3] is double depth)) continue;
                if (s.Dents.Count >= DamageState.MaxDents) break;
                s.Dents.Add(new Dent(x, y, z, Math.Min(DamageState.MaxDepth * 1.6, Math.Max(0, depth))));
            }
            return s.IsClear ? null : s;
        }

        static object EncodeDesign(PaintDesign g)
        {
            var cells = new int[g.Cells.Length];
            for (int i = 0; i < cells.Length; i++) cells[i] = g.Cells[i];
            return new Dictionary<string, object> { ["id"] = g.Id, ["name"] = g.Name, ["creator"] = g.Creator, ["cells"] = cells, ["price"] = g.Price };
        }

        static PaintDesign DecodeDesign(Dictionary<string, object> g)
        {
            var id = g.Str("id");
            var cells = g.Arr("cells");
            if (string.IsNullOrEmpty(id) || cells == null || cells.Count != PaintDesign.Width * PaintDesign.Height) return null;
            var bytes = new byte[cells.Count];
            for (int i = 0; i < cells.Count; i++)
            {
                if (!(cells[i] is double n) || n < 0 || n > PaintDesign.ColorCount) return null;
                bytes[i] = (byte)n;
            }
            var design = new PaintDesign(id, g.Str("name", "Design"), g.Str("creator", ""), bytes, Math.Max(0, g.Int("price")));
            return design.IsValid ? design : null;
        }

        /// <summary>Flat [t, x, y, heading, ...] in the Unity save (compact); Swift objects on import.</summary>
        static Dictionary<string, object> EncodeGhost(Ghost g)
        {
            var flat = new double[g.Frames.Count * 4];
            for (int i = 0; i < g.Frames.Count; i++)
            {
                var f = g.Frames[i];
                flat[i * 4] = Math.Round(f.T, 3); flat[i * 4 + 1] = Math.Round(f.X, 2); flat[i * 4 + 2] = Math.Round(f.Y, 2); flat[i * 4 + 3] = Math.Round(f.Heading, 4);
            }
            return new Dictionary<string, object> { ["vehicle"] = VehicleRaw(g.Vehicle), ["flat"] = flat };
        }

        static Ghost DecodeGhost(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var g = new Ghost { Vehicle = VehicleFromRaw(d.Str("vehicle")) ?? VehicleID.Vesper };
            if (d.Arr("flat") is List<object> flat)
            {
                for (int i = 0; i + 3 < flat.Count && g.Frames.Count < Ghost.MaxFrames; i += 4)
                    if (flat[i] is double t && flat[i + 1] is double x && flat[i + 2] is double y && flat[i + 3] is double h)
                        g.Frames.Add(new GhostFrame(t, x, y, h));
            }
            else
            {
                foreach (var item in d.Arr("frames") ?? new List<object>())
                {
                    if (g.Frames.Count >= Ghost.MaxFrames) break;
                    if (item is Dictionary<string, object> f) g.Frames.Add(new GhostFrame(f.Double("t"), f.Double("x"), f.Double("y"), f.Double("heading")));
                }
            }
            return g.Frames.Count > 0 ? g : null;
        }

        public static string RimRaw(RimStyle s)
        {
            var n = s.ToString();
            return char.ToLowerInvariant(n[0]) + n.Substring(1);
        }

        public static RimStyle? RimFromRaw(string raw)
        {
            foreach (RimStyle s in Enum.GetValues(typeof(RimStyle))) if (RimRaw(s) == raw) return s;
            return null;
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
