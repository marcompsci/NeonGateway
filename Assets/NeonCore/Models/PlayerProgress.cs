using System;
using System.Collections.Generic;
using System.Text;

namespace NeonCore
{
    public struct MissionBest : IEquatable<MissionBest>
    {
        public int BestScore;
        public double? BestTime;
        public int TimesCompleted;
        public MissionBest(int bestScore, double? bestTime, int timesCompleted) { BestScore = bestScore; BestTime = bestTime; TimesCompleted = timesCompleted; }
        public bool Equals(MissionBest o) => BestScore == o.BestScore && BestTime == o.BestTime && TimesCompleted == o.TimesCompleted;
        public override bool Equals(object obj) => obj is MissionBest o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(BestScore, BestTime, TimesCompleted);
    }

    /// <summary>
    /// The player's character, made on first launch (Swift `PlayerProfile`, reshaped for the 3D people:
    /// every field is an index the game turns into a `HumanLook`). Colours are indices into the palettes below.
    /// </summary>
    public sealed class PlayerProfile
    {
        public static readonly string[] Frames = { "Straight", "Curvy" };
        public static readonly string[] Builds = { "Slim", "Average", "Athletic", "Broad" };
        public const int SkinTones = 10;
        /// <summary>Same order as the game's `HairStyle` enum.</summary>
        public static readonly string[] HairStyles = { "Bald", "Buzz", "Crop", "Fade", "Afro", "Curly top", "Braids", "Locs", "Ponytail", "Bob", "Long", "Bun", "Cornrows" };
        /// <summary>Same order as the game's `BeardStyle` enum.</summary>
        public static readonly string[] Beards = { "None", "Stubble", "Short", "Full", "Goatee", "Moustache" };
        /// <summary>Same order as the game's `TopKind` enum.</summary>
        public static readonly string[] Tops = { "Tee", "Long sleeve", "Shirt", "Tank top", "Hoodie", "Dress" };
        /// <summary>Same order as the game's `BottomKind` enum.</summary>
        public static readonly string[] Bottoms = { "Trousers", "Shorts", "Skirt" };

        public static readonly (string name, Rgb colour)[] HairColours =
        {
            ("Black", new Rgb(0.06f, 0.045f, 0.04f)), ("Brown", new Rgb(0.3f, 0.18f, 0.1f)), ("Blond", new Rgb(0.78f, 0.62f, 0.3f)),
            ("Red", new Rgb(0.6f, 0.2f, 0.1f)), ("Silver", new Rgb(0.78f, 0.8f, 0.83f)), ("Auburn", new Rgb(0.42f, 0.14f, 0.08f)),
            ("Electric blue", new Rgb(0.1f, 0.35f, 0.9f)), ("Bubblegum", new Rgb(0.95f, 0.4f, 0.65f)),
        };

        public static readonly (string name, Rgb colour)[] ClothColours =
        {
            ("Magenta", new Rgb(0.9f, 0.16f, 0.55f)), ("Teal", new Rgb(0.1f, 0.75f, 0.72f)), ("Sunset", new Rgb(0.98f, 0.52f, 0.2f)),
            ("Cream", new Rgb(0.93f, 0.9f, 0.82f)), ("Violet", new Rgb(0.56f, 0.42f, 1f)), ("Lime", new Rgb(0.48f, 0.82f, 0.29f)),
            ("Cobalt", new Rgb(0.24f, 0.48f, 1f)), ("Black", new Rgb(0.09f, 0.09f, 0.1f)), ("White", new Rgb(0.94f, 0.94f, 0.93f)),
            ("Denim", new Rgb(0.14f, 0.2f, 0.34f)), ("Olive", new Rgb(0.3f, 0.33f, 0.18f)), ("Charcoal", new Rgb(0.22f, 0.22f, 0.24f)),
            ("Brick", new Rgb(0.55f, 0.16f, 0.12f)), ("Khaki", new Rgb(0.66f, 0.58f, 0.42f)),
        };

        public string Name = "Ace";
        public int Frame;
        public int Build = 2;
        public int SkinTone = 7;
        public int Hair = 3;
        public int HairColour;
        public int Beard = 2;
        public int Top;
        public bool Jacket = true;
        public int TopColour = 8;
        public int Bottom;
        public int BottomColour = 9;
        public int ShoeColour = 8;

        public PlayerProfile Clone() => (PlayerProfile)MemberwiseClone();

        static int Wrap(int v, int n) => ((v % n) + n) % n;

        /// <summary>Indices kept in range, whatever was saved.</summary>
        public PlayerProfile Normalized()
        {
            var p = Clone();
            p.Frame = Wrap(Frame, Frames.Length);
            p.Build = Wrap(Build, Builds.Length);
            p.SkinTone = Wrap(SkinTone, SkinTones);
            p.Hair = Wrap(Hair, HairStyles.Length);
            p.HairColour = Wrap(HairColour, HairColours.Length);
            p.Beard = Wrap(Beard, Beards.Length);
            p.Top = Wrap(Top, Tops.Length);
            p.TopColour = Wrap(TopColour, ClothColours.Length);
            p.Bottom = Wrap(Bottom, Bottoms.Length);
            p.BottomColour = Wrap(BottomColour, ClothColours.Length);
            p.ShoeColour = Wrap(ShoeColour, ClothColours.Length);
            p.Name = CleanName(Name) ?? "Ace";
            return p;
        }

        public bool SameAs(PlayerProfile o) =>
            o != null && Name == o.Name && Frame == o.Frame && Build == o.Build && SkinTone == o.SkinTone && Hair == o.Hair &&
            HairColour == o.HairColour && Beard == o.Beard && Top == o.Top && Jacket == o.Jacket && TopColour == o.TopColour &&
            Bottom == o.Bottom && BottomColour == o.BottomColour && ShoeColour == o.ShoeColour;

        /// <summary>A tidy name, or null if it can't be used: 2–16 characters of letters, numbers, spaces, hyphens,
        /// apostrophes or dots, with spaces trimmed and runs of spaces squeezed (Swift `cleanName`, offline).</summary>
        public static string CleanName(string raw)
        {
            if (raw == null) return null;
            var parts = raw.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var squeezed = string.Join(" ", parts);
            if (squeezed.Length < 2 || squeezed.Length > 16) return null;
            bool any = false;
            foreach (var ch in squeezed)
            {
                if (char.IsLetterOrDigit(ch)) { any = true; continue; }
                if (ch == ' ' || ch == '-' || ch == '\'' || ch == '.') continue;
                return null;
            }
            return any ? squeezed : null;
        }

        /// <summary>A random look for the dice button. The name is left alone.</summary>
        public static PlayerProfile Random(ulong seed, string name)
        {
            var rng = new SplitMix64(seed);
            int R(int n) => (int)(rng.Next() % (ulong)n);
            return new PlayerProfile
            {
                Name = name, Frame = R(2), Build = R(4), SkinTone = R(SkinTones), Hair = R(HairStyles.Length),
                HairColour = R(5), Beard = R(2) == 0 ? 0 : R(Beards.Length), Top = R(5), Jacket = R(2) == 0,
                TopColour = R(ClothColours.Length), Bottom = R(2), BottomColour = R(ClothColours.Length), ShoeColour = R(ClothColours.Length),
            };
        }
    }

    public enum GraphicsQuality { Performance, Quality }

    /// <summary>Player-facing options (Unity build; saved under its own key).</summary>
    public sealed class GameSettings
    {
        public float MasterVolume = 1f;
        public float MusicVolume = 0.7f;
        public float SfxVolume = 0.9f;
        public bool Haptics = true;
        /// <summary>Drag-to-look speed, 0.3...2.</summary>
        public float CameraSensitivity = 1f;
        public bool InvertLook;
        public GraphicsQuality Graphics = GraphicsQuality.Quality;
        /// <summary>30 to save battery, or 60.</summary>
        public int FrameRate = 60;
        public bool UseMph;
        /// <summary>Stick on the right, buttons on the left.</summary>
        public bool LeftHanded;
        public bool RadioOn = true;
        /// <summary>Which station plays (index into `AuroraFM.Stations`).</summary>
        public int RadioStation;
        /// <summary>Never rain (the weather otherwise changes now and then).</summary>
        public bool ClearWeatherOnly;
        // Accessibility.
        /// <summary>Text size, 0.85...1.4.</summary>
        public float TextScale = 1f;
        /// <summary>Map and world markers in a colour-blind-safe palette (blue / orange / yellow).</summary>
        public bool ColourBlindMarkers;
        /// <summary>No camera shake or speed zoom, gentler transitions, cut instead of fly-through cameras.</summary>
        public bool ReducedMotion;
        /// <summary>Solid backing behind HUD text and brighter colours.</summary>
        public bool HighContrastHud;
        /// <summary>Captions for important sounds and radio track names.</summary>
        public bool Subtitles;
        // Performance.
        /// <summary>Lower resolution, shadows and crowd distance on their own to hold the frame rate.</summary>
        public bool AdaptiveQuality = true;
        /// <summary>A small frame-time readout in the corner.</summary>
        public bool PerfOverlay;

        public const float MinTextScale = 0.85f, MaxTextScale = 1.4f;

        public GameSettings Clone() => (GameSettings)MemberwiseClone();

        public GameSettings Normalized()
        {
            var s = Clone();
            s.MasterVolume = Clamp01(MasterVolume);
            s.MusicVolume = Clamp01(MusicVolume);
            s.SfxVolume = Clamp01(SfxVolume);
            s.CameraSensitivity = Math.Min(2f, Math.Max(0.3f, float.IsNaN(CameraSensitivity) ? 1f : CameraSensitivity));
            s.FrameRate = FrameRate <= 30 ? 30 : 60;
            if (s.RadioStation < 0 || s.RadioStation >= AuroraFM.Stations.Count) s.RadioStation = 0;
            s.TextScale = float.IsNaN(TextScale) ? 1f : Math.Min(MaxTextScale, Math.Max(MinTextScale, TextScale));
            return s;
        }

        static float Clamp01(float v) => float.IsNaN(v) ? 1f : Math.Min(1f, Math.Max(0f, v));

        /// <summary>Render scale for the graphics preset.</summary>
        public float RenderScale => Graphics == GraphicsQuality.Performance ? 0.75f : 1f;

        public bool SameAs(GameSettings o) =>
            o != null && MasterVolume == o.MasterVolume && MusicVolume == o.MusicVolume && SfxVolume == o.SfxVolume &&
            Haptics == o.Haptics && CameraSensitivity == o.CameraSensitivity && InvertLook == o.InvertLook &&
            Graphics == o.Graphics && FrameRate == o.FrameRate && UseMph == o.UseMph && LeftHanded == o.LeftHanded &&
            RadioOn == o.RadioOn && RadioStation == o.RadioStation && ClearWeatherOnly == o.ClearWeatherOnly &&
            TextScale == o.TextScale && ColourBlindMarkers == o.ColourBlindMarkers && ReducedMotion == o.ReducedMotion &&
            HighContrastHud == o.HighContrastHud && Subtitles == o.Subtitles && AdaptiveQuality == o.AdaptiveQuality &&
            PerfOverlay == o.PerfOverlay;
    }

    /// <summary>
    /// Everything the Unity build saves (Swift `PlayerProgress`, trimmed to what the Unity game uses and
    /// with the Unity additions: paint, the created player, the tutorial, play time and the settings copy).
    /// A Swift struct full of collections → a class with a deep `Clone()`.
    /// </summary>
    public sealed class PlayerProgress
    {
        /// <summary>1: the first Unity save format. 2: career and records, trophies, the bank, homes, designs,
        /// per-car wear, rims and damage, the saved Street Challenge ghost. 3 (Round 5): the city log (neighbourhoods
        /// and landmarks found, races, skate plaza, deliveries, tows, taxi rides, getaways, chapter 2 unlocks, waypoint).
        /// 4 (Round 6): life in the city (`Life`: clothes owned and worn, stats, food boost, home and gym, court, pier,
        /// car meets, street events, business weeks, news). 5 (Round 7): `Round7` (side hustles: rideshare, street soccer,
        /// coaching, skate comps, house flips, staff, the food truck, fuel, the business dashboard; plus the other round-7
        /// blocks added to `Round7State` by their own partial files) and a fuel level on every owned car.</summary>
        public const int CurrentSchema = 5;

        public int SchemaVersion = CurrentSchema;
        public int Credits;
        public int ReputationXP;
        public int CompletedJobs;
        public int BestEscapeStreak;
        public int CurrentEscapeStreak;
        public UpgradeLevels Upgrades;
        /// <summary>Keyed by `MissionID.RawValue()`.</summary>
        public Dictionary<string, MissionBest> MissionBests = new Dictionary<string, MissionBest>();
        /// <summary>Slot 0 is always the starter Vesper.</summary>
        public List<OwnedVehicle> Garage = new List<OwnedVehicle> { new OwnedVehicle(VehicleID.Vesper) };
        public int SelectedVehicle;
        public Books Books = new Books();
        /// <summary>Null until the player has been created.</summary>
        public PlayerProfile Profile;
        public List<OwnedProperty> Properties = new List<OwnedProperty>();
        public SkillBook Skills = new SkillBook();
        public ChallengeState Challenge = new ChallengeState();
        /// <summary>Seconds of play (the clock business tills fill on).</summary>
        public double PlaytimeSeconds;
        /// <summary>0...TutorialSteps; at the end the tutorial is done.</summary>
        public int TutorialStep;
        public bool TutorialDone;
        /// <summary>Bumped after every finished job so the street-work board changes.</summary>
        public long JobBoardSeed = 1;
        /// <summary>This save began as an import of the Swift app's progress.</summary>
        public bool ImportedFromSwift;
        /// <summary>A copy of the settings (the settings key is the source of truth).</summary>
        public GameSettings Settings;
        /// <summary>Lifetime totals and personal records.</summary>
        public CareerStats Career = new CareerStats();
        /// <summary>Trophies whose reward has been collected (Swift ids).</summary>
        public List<string> ClaimedAchievements = new List<string>();
        /// <summary>Trophies whose unlock toast has been shown.</summary>
        public List<string> NotifiedAchievements = new List<string>();
        /// <summary>Harbor Savings.</summary>
        public BankAccount Bank = new BankAccount();
        /// <summary>Homes bought in other neighbourhoods (`HomeID` raw values; the Safehouse is always yours).</summary>
        public List<string> Homes = new List<string>();
        /// <summary>Paint designs the player owns (imported from the Swift app; drawn on no car yet in Unity).</summary>
        public List<PaintDesign> Designs = new List<PaintDesign>();
        /// <summary>Numbers the player's own designs ("mine.0", ...).</summary>
        public int DesignSerial;
        /// <summary>Round 5: the city log.</summary>
        public CityLog Log = new CityLog();
        /// <summary>Round 6: life in the city (clothes, stats, court, pier, meets, street events, business weeks, news).</summary>
        public LifeState Life = new LifeState();
        /// <summary>Round 7 (schema 5, saved under "round7"): see `Round7State`. Other round-7 systems extend it with
        /// their own partial files.</summary>
        public Round7State Round7 = new Round7State();
        /// <summary>Round 8 (saved under "round8", no schema bump: a save without it is migrated): see `Round8State`.</summary>
        public Round8State Round8 = new Round8State();
        /// <summary>Round 9 (saved under "round9", no schema bump): keyed per-system blocks, see `Round9State`.</summary>
        public Round9State Round9 = new Round9State();

        public VehicleID SelectedModel => SelectedVehicle >= 0 && SelectedVehicle < Garage.Count ? Garage[SelectedVehicle].Model : VehicleID.Vesper;
        public OwnedVehicle SelectedCar => SelectedVehicle >= 0 && SelectedVehicle < Garage.Count ? Garage[SelectedVehicle] : Garage[0];
        public int RepLevel => ProgressionRules.Level(ReputationXP);

        /// <summary>Money earned: into credits and the books (Swift `earn`, no league offline).</summary>
        public void Earn(int amount, LedgerCategory category, string note, double now = 0)
        {
            if (amount == 0) return;
            Credits += amount;
            Books.Record(amount, category, note, now);
        }

        public PlayerProgress Clone()
        {
            var c = (PlayerProgress)MemberwiseClone();
            c.MissionBests = new Dictionary<string, MissionBest>(MissionBests);
            c.Garage = Garage.ConvertAll(v => v.Clone());
            c.Books = Books.Clone();
            c.Profile = Profile?.Clone();
            c.Properties = Properties.ConvertAll(p => p.Clone());
            c.Skills = Skills.Clone();
            c.Challenge = Challenge.Clone();
            c.Settings = Settings?.Clone();
            c.Career = Career.Clone();
            c.ClaimedAchievements = new List<string>(ClaimedAchievements);
            c.NotifiedAchievements = new List<string>(NotifiedAchievements);
            c.Bank = Bank.Clone();
            c.Homes = new List<string>(Homes);
            c.Designs = Designs.ConvertAll(d => d.Clone());
            c.Log = Log.Clone();
            c.Life = Life.Clone();
            c.Round7 = Round7.Clone();
            c.Round8 = (Round8 ?? new Round8State()).Clone();
            c.Round9 = (Round9 ?? new Round9State()).Clone();
            return c;
        }

        /// <summary>Net worth: cash and savings plus what the cars, businesses and homes are worth.</summary>
        public int NetWorth
        {
            get
            {
                int v = Credits + Bank.Balance + NeonCore.Homes.AssetValue(this);
                foreach (var car in Garage) v += car.Model.MarketValue();
                foreach (var b in Properties) v += NeonCore.Properties.ResaleValue(b);
                if (Round7 != null) v += Flips.AssetValue(this, PlaytimeSeconds);   // Round 7: houses being flipped
                return v;
            }
        }
    }
}
