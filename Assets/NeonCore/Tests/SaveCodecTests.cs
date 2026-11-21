using System.Collections.Generic;
using System.Linq;

namespace NeonCore.Tests
{
    /// <summary>Unity save round trips, damaged blobs, and the one-way import of the Swift app's saves (fixtures
    /// below are shaped like the Swift `JSONEncoder` output of `PlayerProgress` / `GameSettings`).</summary>
    public sealed class SaveCodecTests
    {
        /// <summary>From Swift SaveCodecTests.testPhase2SaveWithoutMissionBestsStillLoads (schema 1).</summary>
        public const string SwiftSchema1 = @"
        {""schemaVersion"":1,""credits"":420,""reputationXP"":15,""completedJobs"":2,""bestEscapeStreak"":0,
         ""currentEscapeStreak"":0,""upgrades"":{""speed"":1,""handling"":0,""durability"":0},
         ""lastUpdated"":""2026-10-09T12:00:00Z""}";

        /// <summary>A schema-4 Swift save with every section, including ones the Unity build doesn't use and a
        /// ledger entry from a category this build doesn't know.</summary>
        public const string SwiftSchema4 = @"{
  ""schemaVersion"" : 4, ""credits"" : 5230, ""reputationXP"" : 640, ""completedJobs"" : 17,
  ""bestEscapeStreak"" : 3, ""currentEscapeStreak"" : 1,
  ""upgrades"" : { ""speed"" : 2, ""handling"" : 1, ""durability"" : 9 },
  ""missionBests"" : { ""coldCrate"" : { ""bestScore"" : 1300, ""bestTime"" : 18.4, ""timesCompleted"" : 3 },
                     ""tideLineRun"" : { ""bestScore"" : 1100, ""timesCompleted"" : 1 } },
  ""lastUpdated"" : ""2026-11-02T18:22:05Z"",
  ""inventory"" : { ""owned"" : [ ""pistol"", ""bat"" ], ""ammo"" : { ""pistol"" : 30 }, ""equipped"" : ""pistol"", ""capped"" : [ ""pistol"" ] },
  ""garage"" : [ { ""model"" : ""vesper"" }, { ""model"" : ""razorNoir"", ""design"" : ""mine.0"", ""wear"" : { ""engine"" : 0.2 } },
               { ""model"" : ""harborPatrol"" }, { ""model"" : ""hoverboard"" } ],
  ""selectedVehicle"" : 1,
  ""books"" : { ""entries"" : [
      { ""id"" : 0, ""date"" : ""2026-11-01T10:00:00Z"", ""amount"" : 200, ""category"" : ""jobPay"", ""note"" : ""Cold Crate"" },
      { ""id"" : 1, ""date"" : ""2026-11-01T10:05:00Z"", ""amount"" : -300, ""category"" : ""weapons"", ""note"" : ""Bought SMG"" },
      { ""id"" : 2, ""date"" : ""2026-11-01T10:06:00Z"", ""amount"" : 5, ""category"" : ""somethingNewer"", ""note"" : ""?"" } ],
    ""totals"" : { ""jobPay"" : 6400, ""weapons"" : -300, ""investments"" : -2400, ""businessRevenue"" : 900, ""businessCosts"" : -400 },
    ""nextID"" : 41 },
  ""profile"" : { ""name"" : ""  Rook   Vega "", ""skin"" : 1, ""hair"" : 2, ""jacket"" : 6, ""starter"" : ""pistol"",
                 ""hairStyle"" : 2, ""outfit"" : 2, ""build"" : 2, ""frame"" : 0, ""facialHair"" : 2 },
  ""designs"" : [], ""listings"" : [], ""marketDay"" : 4, ""designSerial"" : 1,
  ""league"" : { ""week"" : 43, ""earnings"" : 900 }, ""daily"" : { ""lastDay"" : 300, ""streak"" : 2 },
  ""bank"" : { ""balance"" : 1000 },
  ""properties"" : [ { ""kind"" : ""tacoTruck"", ""level"" : 2, ""lastCollected"" : ""2026-11-02T18:00:00Z"", ""invested"" : 2400, ""lifetimeProfit"" : 512 },
                   { ""kind"" : ""spaceElevator"", ""level"" : 1, ""lastCollected"" : ""2026-11-02T18:00:00Z"", ""invested"" : 9 } ],
  ""skills"" : { ""xp"" : { ""driving"" : 300, ""hustle"" : 40 } },
  ""career"" : { ""driven"" : 120000.5, ""run"" : 9000, ""hitsLanded"" : 12, ""tickets"" : 1, ""photos"" : 0 },
  ""claimedAchievements"" : [ ""firstJob"" ], ""online"" : {},
  ""challenge"" : { ""week"" : 44, ""bestTime"" : 61.25, ""medal"" : ""silver"", ""attempts"" : 3, ""golds"" : 1,
                   ""ghost"" : { ""frames"" : [ { ""t"" : 0, ""x"" : 1, ""y"" : 2, ""heading"" : 0 } ], ""vehicle"" : ""vesper"" } }
}";

        public const string SwiftSettings = @"{""soundOn"":true,""hapticsOn"":false,""crtOn"":false,""aimAssist"":""standard"",
            ""frameRate"":30,""controlScale"":1,""controlOpacity"":1,""leftHanded"":true,""liveWeather"":true,
            ""controlStyle"":""racer"",""driveOpacity"":0.65,""autoFire"":false,""radioOn"":false,""footView"":""close"",
            ""street3D"":true,""layoutVersion"":2}";

        static PlayerProgress Rich()
        {
            var p = new PlayerProgress { Credits = 1250, ReputationXP = 340, PlaytimeSeconds = 812.5, TutorialStep = 3, JobBoardSeed = 9 };
            p.Upgrades.Handling = 2;
            p.MissionBests["coldCrate"] = new MissionBest(1300, 18.4, 3);
            p.MissionBests["tideLineRun"] = new MissionBest(900, null, 1);
            GarageRules.Keep(VehicleID.Kestrel, p);
            p.Garage[1].Colour = 6;
            p.Garage[1].Finish = PaintFinish.Matte;
            p.SelectedVehicle = 1;
            p.Earn(200, LedgerCategory.JobPay, "Cold \"Crate\"\n", 12);
            p.Profile = new PlayerProfile { Name = "Rook", Frame = 1, Hair = 7, HairColour = 6, Top = 4, Jacket = false, TopColour = 2 };
            p.Credits += 5000;
            Properties.Buy(PropertyID.TacoTruck, p, 30);
            p.Skills.Add(Skill.Driving, 77);
            p.Challenge = new ChallengeState { Week = 40, BestTime = 55.5, Medal = Medal.Gold, Attempts = 2, Golds = 1 };
            p.Settings = new GameSettings { MusicVolume = 0.25f, UseMph = true };
            return p;
        }

        static void SameProgress(PlayerProgress a, PlayerProgress b)
        {
            Check.Equal(a.Credits, b.Credits);
            Check.Equal(a.ReputationXP, b.ReputationXP);
            Check.Equal(a.Upgrades, b.Upgrades);
            Check.Equal(a.MissionBests.Count, b.MissionBests.Count);
            foreach (var kv in a.MissionBests) Check.Equal(kv.Value, b.MissionBests[kv.Key]);
            Check.Equal(a.Garage.Count, b.Garage.Count);
            for (int i = 0; i < a.Garage.Count; i++)
            {
                Check.Equal(a.Garage[i].Model, b.Garage[i].Model);
                Check.Equal(a.Garage[i].Colour, b.Garage[i].Colour);
                Check.Equal(a.Garage[i].Finish, b.Garage[i].Finish);
            }
            Check.Equal(a.SelectedVehicle, b.SelectedVehicle);
            Check.True(a.Books.Entries.SequenceEqual(b.Books.Entries), "ledger entries");
            Check.True(a.Books.Totals.OrderBy(k => k.Key).SequenceEqual(b.Books.Totals.OrderBy(k => k.Key)), "ledger totals");
            Check.Equal(a.Books.NextID, b.Books.NextID);
            Check.True(a.Profile == null ? b.Profile == null : a.Profile.SameAs(b.Profile), "profile");
            Check.Equal(a.Properties.Count, b.Properties.Count);
            for (int i = 0; i < a.Properties.Count; i++)
            {
                Check.Equal(a.Properties[i].Kind, b.Properties[i].Kind);
                Check.Equal(a.Properties[i].Level, b.Properties[i].Level);
                Check.Equal(a.Properties[i].LastCollected, b.Properties[i].LastCollected);
                Check.Equal(a.Properties[i].Invested, b.Properties[i].Invested);
            }
            Check.True(a.Skills.Xp.OrderBy(k => k.Key).SequenceEqual(b.Skills.Xp.OrderBy(k => k.Key)), "skills");
            Check.Equal(a.Challenge.Week, b.Challenge.Week);
            Check.Equal(a.Challenge.BestTime, b.Challenge.BestTime);
            Check.Equal(a.Challenge.Medal, b.Challenge.Medal);
            Check.Equal(a.PlaytimeSeconds, b.PlaytimeSeconds);
            Check.Equal(a.TutorialStep, b.TutorialStep);
            Check.Equal(a.TutorialDone, b.TutorialDone);
            Check.Equal(a.JobBoardSeed, b.JobBoardSeed);
            Check.True(a.Settings == null ? b.Settings == null : a.Settings.SameAs(b.Settings), "settings copy");
        }

        public void TestProgressRoundTrips()
        {
            var p = Rich();
            var back = SaveCodec.Decode(SaveCodec.Encode(p));
            Check.NotNull(back);
            SameProgress(p, back);
            Check.Equal(SaveCodec.Encode(p), SaveCodec.Encode(back), "stable encoding");
        }

        public void TestAFreshSaveRoundTrips() => SameProgress(new PlayerProgress(), SaveCodec.Decode(SaveCodec.Encode(new PlayerProgress())));

        public void TestDamagedBlobFallsBackToFreshSave()
        {
            Check.Null(SaveCodec.Decode("{not json"));
            Check.Null(SaveCodec.Decode(""));
            Check.Null(SaveCodec.Decode(null));
            Check.Null(SaveCodec.Decode("[1,2]"));
            var fresh = SaveCodec.LoadProgress("{\"credits\":");
            Check.Equal(0, fresh.Credits);
            Check.Equal(1, fresh.Garage.Count);
        }

        public void TestNewerSchemaIsIgnored() =>
            Check.Null(SaveCodec.Decode("{\"schemaVersion\":" + (PlayerProgress.CurrentSchema + 1) + ",\"credits\":99}"));

        public void TestMissingAndWrongTypedFieldsKeepDefaults()
        {
            var p = SaveCodec.Decode("{\"credits\":\"lots\",\"garage\":[{\"model\":\"warpDrive\"}],\"selectedVehicle\":7,\"properties\":[{\"kind\":\"tacoTruck\",\"level\":99}]}");
            Check.Equal(0, p.Credits);
            Check.Equal(1, p.Garage.Count, "unknown cars are dropped, the starter stays");
            Check.Equal(0, p.SelectedVehicle);
            Check.Equal(Properties.MaxLevel, p.Properties[0].Level);
            Check.Null(p.Profile);
        }

        public void TestSettingsRoundTripAndDefaults()
        {
            var s = new GameSettings { MasterVolume = 0.5f, Haptics = false, Graphics = GraphicsQuality.Performance, FrameRate = 30, LeftHanded = true, CameraSensitivity = 1.5f, InvertLook = true, RadioStation = 1 };
            Check.True(s.SameAs(SaveCodec.DecodeSettings(SaveCodec.EncodeSettings(s))));
            Check.Null(SaveCodec.DecodeSettings("nope"));
            var clamped = SaveCodec.DecodeSettings("{\"masterVolume\":7,\"frameRate\":144,\"cameraSensitivity\":0}");
            Check.Equal(1f, clamped.MasterVolume);
            Check.Equal(60, clamped.FrameRate);
            Check.Equal(0.3f, clamped.CameraSensitivity);
            Check.Equal(0.75f, new GameSettings { Graphics = GraphicsQuality.Performance }.RenderScale);
        }

        public void TestSwiftSchema1Imports()
        {
            var p = SaveCodec.ImportSwift(SwiftSchema1);
            Check.NotNull(p);
            Check.Equal(420, p.Credits);
            Check.Equal(15, p.ReputationXP);
            Check.Equal(1, p.Upgrades.Speed);
            Check.Equal(0, p.MissionBests.Count);
            Check.Equal(1, p.Garage.Count, "the starter car");
            Check.Null(p.Profile, "no character yet: onboarding will make one");
            Check.True(p.ImportedFromSwift);
            Check.False(p.TutorialDone);
        }

        public void TestSwiftSchema4Imports()
        {
            var p = SaveCodec.ImportSwift(SwiftSchema4);
            Check.NotNull(p);
            Check.Equal(5230, p.Credits);
            Check.Equal(640, p.ReputationXP);
            Check.Equal(3, p.RepLevel);
            Check.Equal(17, p.CompletedJobs);
            Check.Equal(3, p.BestEscapeStreak);
            Check.Equal(new UpgradeLevels(2, 1, UpgradeShop.MaxLevel), p.Upgrades, "levels clamped");
            Check.Equal(new MissionBest(1300, 18.4, 3), p.MissionBests["coldCrate"]);
            Check.Null(p.MissionBests["tideLineRun"].BestTime);
            Check.True(p.Garage.Select(g => g.Model).SequenceEqual(new[] { VehicleID.Vesper, VehicleID.RazorNoir }), "cruisers and unknown models are dropped");
            Check.Equal(1, p.SelectedVehicle);
            Check.Equal(2, p.Books.Entries.Count, "the unknown category is skipped");
            Check.Equal(6400, p.Books.Total(LedgerCategory.JobPay));
            Check.Equal(2400, p.Books.Invested);
            Check.Equal(41, p.Books.NextID);
            Check.Equal("Rook Vega", p.Profile.Name, "name tidied");
            Check.Equal(7, p.Profile.SkinTone, "Swift tone 1 of 5 (deep) → Unity 7 of 10");
            Check.Equal(5, p.Profile.Hair, "Curls → Curly top");
            Check.Equal(4, p.Profile.Top, "Hoodie");
            Check.Equal(6, p.Profile.TopColour, "Cobalt");
            Check.Equal(3, p.Profile.Beard, "Beard → Full");
            Check.Equal(1, p.Properties.Count, "unknown businesses are dropped");
            Check.Equal(PropertyID.TacoTruck, p.Properties[0].Kind);
            Check.Equal(2, p.Properties[0].Level);
            Check.Equal(0.0, p.Properties[0].LastCollected, "tills restart on the play-time clock");
            Check.Equal(512, p.Properties[0].LifetimeProfit);
            Check.Equal(300, p.Skills.XpOf(Skill.Driving));
            Check.Equal(44, p.Challenge.Week);
            Check.Equal(Medal.Silver, p.Challenge.Medal.Value);
            Check.True(p.TutorialDone, "a Swift player who made a character skips the tutorial");
        }

        public void TestSwiftImportSurvivesAUnityRoundTrip()
        {
            var p = SaveCodec.ImportSwift(SwiftSchema4);
            SameProgress(p, SaveCodec.Decode(SaveCodec.Encode(p)));
        }

        public void TestBadSwiftBlobsImportNothing()
        {
            Check.Null(SaveCodec.ImportSwift(null));
            Check.Null(SaveCodec.ImportSwift("{\"credits\":"));
            Check.Null(SaveCodec.ImportSwift("{\"schemaVersion\":5,\"credits\":10}"), "a newer Swift schema is left alone");
        }

        public void TestSwiftSettingsImport()
        {
            var s = SaveCodec.ImportSwiftSettings(SwiftSettings);
            Check.False(s.Haptics);
            Check.True(s.LeftHanded);
            Check.False(s.RadioOn);
            Check.Equal(30, s.FrameRate);
            Check.Equal(GraphicsQuality.Performance, s.Graphics);
            Check.Equal(1f, s.MasterVolume);
            Check.Equal(0f, SaveCodec.ImportSwiftSettings("{\"soundOn\":false}").MasterVolume);
            Check.Null(SaveCodec.ImportSwiftSettings("garbage"));
        }

        public void TestKeysAreDistinctFromTheSwiftOnes()
        {
            Check.NotEqual(SaveCodec.UnityProgressKey, SaveCodec.SwiftProgressKey);
            Check.NotEqual(SaveCodec.UnitySettingsKey, SaveCodec.SwiftSettingsKey);
            Check.Equal("neon.progress.v1", SaveCodec.SwiftProgressKey);
            Check.Equal("neon.unity.progress.v1", SaveCodec.UnityProgressKey);
        }

        public void TestProfileNamesAreCleaned()
        {
            Check.Equal("Rook Vega", PlayerProfile.CleanName("  Rook    Vega "));
            Check.Null(PlayerProfile.CleanName("x"));
            Check.Null(PlayerProfile.CleanName("bad<name>"));
            Check.Null(PlayerProfile.CleanName("-- .."));
            Check.Equal("D'Andre Jr.", PlayerProfile.CleanName("D'Andre Jr."));
            var odd = new PlayerProfile { SkinTone = 42, Hair = -1, Name = "!" }.Normalized();
            Check.Equal(2, odd.SkinTone);
            Check.Equal(PlayerProfile.HairStyles.Length - 1, odd.Hair);
            Check.Equal("Ace", odd.Name);
        }
    }

    public sealed class JsonTests
    {
        public void TestParsesWhatSwiftWrites()
        {
            var d = Json.ParseObject("{ \"a\" : 1.5, \"b\" : [true, false, null], \"c\" : \"x\\\"y\\u00e9\\/\", \"d\" : { } }");
            Check.Equal(1.5, d.Double("a"));
            Check.Equal(3, d.Arr("b").Count);
            Check.Equal("x\"yé/", d.Str("c"));
            Check.NotNull(d.Obj("d"));
            Check.Equal(7, d.Int("missing", 7));
        }

        public void TestWriterRoundTrips()
        {
            var src = new Dictionary<string, object> { ["n"] = 3, ["f"] = 0.1, ["s"] = "a\nb\t\"c\"", ["l"] = new List<object> { 1, "two", null }, ["big"] = 1_234_567_890_123L };
            var back = Json.ParseObject(Json.Write(src));
            Check.Equal(3, back.Int("n"));
            Check.Equal(0.1, back.Double("f"));
            Check.Equal("a\nb\t\"c\"", back.Str("s"));
            Check.Equal(3, back.Arr("l").Count);
            Check.Equal(1_234_567_890_123L, back.Long("big"));
        }

        public void TestGarbageGivesNull()
        {
            foreach (var bad in new[] { "{", "[1,", "{\"a\" 1}", "tru", "{\"a\":1} x", "\"unterminated" })
                Check.Null(Json.Parse(bad), bad);
        }
    }
}
