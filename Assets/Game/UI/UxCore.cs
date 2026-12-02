using System;
using System.Collections.Generic;
using NeonCore;

namespace NeonGateway
{
    // Round 6 (phases 21-30): the rules behind the new player-experience features, kept free of UnityEngine so they
    // can be checked outside Unity: difficulty, the Messages app's contacts and texts, map places and filters, the
    // Help hub, save slots and the round-6 prefs. The Unity side is in UI/UxFeatures.cs and the panels next to it.

    // MARK: Difficulty (phase 24)

    public enum Difficulty { Easy, Normal, Hard }

    public static class DifficultyRules
    {
        public static readonly string[] Labels = { "Easy", "Normal", "Hard" };

        /// <summary>Street traffic at the start of a city (Bootstrap builds 14 cars at density 1, Normal).</summary>
        public const int BaseTraffic = 14, MaxTraffic = 32;
        public const float MinTrafficDensity = 0f, MaxTrafficDensity = 2f, MinPeopleDensity = 0.25f, MaxPeopleDensity = 1f;

        public static double TrafficScale(Difficulty d) => d == Difficulty.Easy ? 0.75 : d == Difficulty.Hard ? 1.3 : 1.0;
        /// <summary>Police aggression: how fast heat builds (every rise in heat is scaled by this).</summary>
        public static double HeatGain(Difficulty d) => d == Difficulty.Easy ? 0.7 : d == Difficulty.Hard ? 1.35 : 1.0;
        /// <summary>How fast heat falls once out of sight.</summary>
        public static double HeatDecay(Difficulty d) => d == Difficulty.Easy ? 1.5 : d == Difficulty.Hard ? 0.7 : 1.0;
        /// <summary>Job clocks (races and the weekly challenge keep their own clocks: their rivals set the time).</summary>
        public static double TimerScale(Difficulty d) => d == Difficulty.Easy ? 1.25 : d == Difficulty.Hard ? 0.85 : 1.0;
        /// <summary>Damage taken: lost health on foot and hits on the player's car.</summary>
        public static double DamageScale(Difficulty d) => d == Difficulty.Easy ? 0.6 : d == Difficulty.Hard ? 1.4 : 1.0;

        public static int TrafficTarget(Difficulty d, double density)
        {
            if (double.IsNaN(density)) density = 1;
            density = Math.Max(MinTrafficDensity, Math.Min(MaxTrafficDensity, density));
            return Math.Max(0, Math.Min(MaxTraffic, (int)Math.Round(BaseTraffic * density * TrafficScale(d), MidpointRounding.AwayFromZero)));
        }

        /// <summary>How many of `built` pedestrians are out on the street.</summary>
        public static int PeopleTarget(int built, double density)
        {
            if (double.IsNaN(density)) density = 1;
            density = Math.Max(MinPeopleDensity, Math.Min(MaxPeopleDensity, density));
            return Math.Max(0, Math.Min(built, (int)Math.Round(built * density, MidpointRounding.AwayFromZero)));
        }

        /// <summary>A fall in heat bigger than this in one step is a reset, not cooling (cooling is well under a point a step).</summary>
        public const double ResetDrop = 5;

        /// <summary>Heat after a step, re-scaled: a rise is multiplied by HeatGain, a fall by HeatDecay.</summary>
        public static double AdjustHeat(double before, double after, Difficulty d)
        {
            double delta = after - before;
            if (delta == 0 || d == Difficulty.Normal) return after;
            // A reset (the safehouse, a respray, a respawn) is a reset on every difficulty.
            if (after <= 0 || delta < -ResetDrop) return after;
            double scaled = before + delta * (delta > 0 ? HeatGain(d) : HeatDecay(d));
            return Math.Max(0, Math.Min(HeatRules.MaxPoints, scaled));
        }

        /// <summary>Lost health re-scaled for the difficulty.</summary>
        public static double ScaleLoss(double loss, Difficulty d) => loss <= 0 || d == Difficulty.Normal ? loss : loss * DamageScale(d);

        /// <summary>Whole hull hits after scaling `hits` new ones (fractions carry to the next hit).</summary>
        public static int ScaleHits(int hits, Difficulty d, ref double carry)
        {
            if (hits <= 0 || d == Difficulty.Normal) return hits;
            double want = hits * DamageScale(d) + carry;
            int whole = (int)Math.Floor(want + 1e-9);
            carry = want - whole;
            return whole;
        }

        public static bool KeepsOwnClock(MissionDef def) => def.Id == MissionID.StreetRace || def.Id == MissionID.StreetChallenge;

        /// <summary>The job with its clock scaled for the difficulty (the same object when nothing changes).</summary>
        public static MissionDef Scaled(MissionDef def, Difficulty d)
        {
            if (def == null || !(def.TimeLimit is double limit) || d == Difficulty.Normal || KeepsOwnClock(def)) return def;
            double l = Math.Round(limit * TimerScale(d));
            return new MissionDef(def.Id, def.Title, def.Brief, def.Kind, def.RequiredRepLevel, def.Start, def.Objectives, l, def.BaseReward,
                                  def.BaseRepXP, def.ObjectiveLines, def.StartingHeat, def.PickupHeat, def.ClockedObjectives, def.Alarm,
                                  def.StartsOnFoot, def.CollectLabel, def.StartsHere, def.Vehicle);
        }
    }

    // MARK: Checkpoints (phase 23)

    /// <summary>Where a job can be picked up again after a failure: the objective reached, what was collected, the clock.</summary>
    public sealed class JobCheckpoint
    {
        public int ObjectiveIndex;
        public double Elapsed, ClockElapsed;
        public readonly List<ZoneID> Collected = new List<ZoneID>(8);
        public Vec2 Position;
        public double Heading;
        public bool InVehicle;
        public bool Valid;

        public void Clear() { Valid = false; ObjectiveIndex = 0; Elapsed = ClockElapsed = 0; Collected.Clear(); }
    }

    public static class CheckpointRules
    {
        /// <summary>Seconds between the extra mid-objective checkpoints on long jobs (only taken with no heat).</summary>
        public const double Every = 40;

        /// <summary>Long jobs get checkpoints: two or more objectives, or a clock of 90 s or more.</summary>
        public static bool IsLong(MissionDef def) =>
            def != null && def.Id != MissionID.StreetChallenge && (def.Objectives.Count >= 2 || (def.TimeLimit is double l && l >= 90 && l < 900));

        /// <summary>Failed for a reason worth a retry (a dropped job isn't).</summary>
        public static bool CanRetry(MissionOutcome o) => o == MissionOutcome.TimeUp || o == MissionOutcome.Busted || o == MissionOutcome.Wrecked || o == MissionOutcome.KnockedOut;

        public static void Take(JobCheckpoint cp, MissionRunState run, Vec2 at, double heading, bool inVehicle)
        {
            cp.ObjectiveIndex = run.ObjectiveIndex;
            cp.Elapsed = run.Elapsed;
            cp.ClockElapsed = run.ClockElapsed;
            cp.Collected.Clear();
            foreach (var z in run.Collected) cp.Collected.Add(z);
            cp.Position = at;
            cp.Heading = heading;
            cp.InVehicle = inVehicle;
            cp.Valid = true;
        }

        /// <summary>Puts a fresh run back where the checkpoint was.</summary>
        public static void Restore(JobCheckpoint cp, MissionRunState run)
        {
            run.ObjectiveIndex = cp.ObjectiveIndex;
            run.Elapsed = cp.Elapsed;
            run.ClockElapsed = cp.ClockElapsed;
            run.Collected.Clear();
            for (int i = 0; i < cp.Collected.Count; i++) run.Collected.Add(cp.Collected[i]);
            run.Outcome = null;
        }
    }

    // MARK: Prefs (settings-type data, kept in the settings key under "round6")

    public sealed class UxPrefs
    {
        public Difficulty Difficulty = Difficulty.Normal;
        public float TrafficDensity = 1f, PeopleDensity = 1f;
        /// <summary>Map filters: bit n on = places of kind n are shown (all on by default).</summary>
        public int MapFilters = MapPlaces.AllFilters;
        /// <summary>The save slot in use, 1...3.</summary>
        public int ActiveSlot = 1;
        /// <summary>The single save has been moved into the slots (after this the slots are the truth).</summary>
        public bool SlotsReady;
        // Round 8 (kept in the settings key under "round8").
        /// <summary>"system", "en" or "es".</summary>
        public string Language = "system";
        /// <summary>Settings › Phone › Show all apps: skips the progressive unlocks.</summary>
        public bool AllApps;
        /// <summary>Haptic strength while haptics are on: 1 light, 2 full (off is GameSettings.Haptics = false).</summary>
        public int HapticLevel = 2;
        public bool HapticCrashes = true, HapticPunches = true, HapticUi = true, HapticEvents = true;
        /// <summary>Touch buttons: size and opacity.</summary>
        public float TouchScale = 1f, TouchOpacity = 1f;
        /// <summary>Controller map: button index per PadAction (PadMapRules).</summary>
        public int[] PadMap = PadMapRules.Defaults();

        public const float MinTouchScale = 0.8f, MaxTouchScale = 1.3f, MinTouchOpacity = 0.3f, MaxTouchOpacity = 1f;

        public UxPrefs Clone()
        {
            var c = (UxPrefs)MemberwiseClone();
            c.PadMap = (int[])(PadMap ?? PadMapRules.Defaults()).Clone();
            return c;
        }

        public UxPrefs Normalized()
        {
            var p = Clone();
            if (!Enum.IsDefined(typeof(Difficulty), p.Difficulty)) p.Difficulty = Difficulty.Normal;
            p.TrafficDensity = float.IsNaN(TrafficDensity) ? 1f : Math.Max(DifficultyRules.MinTrafficDensity, Math.Min(DifficultyRules.MaxTrafficDensity, TrafficDensity));
            p.PeopleDensity = float.IsNaN(PeopleDensity) ? 1f : Math.Max(DifficultyRules.MinPeopleDensity, Math.Min(DifficultyRules.MaxPeopleDensity, PeopleDensity));
            p.MapFilters &= MapPlaces.AllFilters;
            p.ActiveSlot = Math.Max(1, Math.Min(SaveSlots.Count, ActiveSlot));
            p.Language = Language == "en" || Language == "es" ? Language : "system";
            p.HapticLevel = HapticLevel <= 1 ? 1 : 2;
            p.TouchScale = float.IsNaN(TouchScale) ? 1f : Math.Max(MinTouchScale, Math.Min(MaxTouchScale, TouchScale));
            p.TouchOpacity = float.IsNaN(TouchOpacity) ? 1f : Math.Max(MinTouchOpacity, Math.Min(MaxTouchOpacity, TouchOpacity));
            p.PadMap = PadMapRules.Normalize(PadMap);
            return p;
        }

        public Dictionary<string, object> ToObject() => new Dictionary<string, object>
        {
            ["difficulty"] = DifficultyRules.Labels[(int)Difficulty].ToLowerInvariant(),
            ["trafficDensity"] = (double)TrafficDensity,
            ["peopleDensity"] = (double)PeopleDensity,
            ["mapFilters"] = MapFilters,
            ["activeSlot"] = ActiveSlot,
            ["slotsReady"] = SlotsReady,
        };

        public static UxPrefs From(Dictionary<string, object> d)
        {
            var p = new UxPrefs();
            if (d == null) return p;
            var diff = d.Str("difficulty", "normal");
            p.Difficulty = diff == "easy" ? Difficulty.Easy : diff == "hard" ? Difficulty.Hard : Difficulty.Normal;
            p.TrafficDensity = (float)d.Double("trafficDensity", 1);
            p.PeopleDensity = (float)d.Double("peopleDensity", 1);
            p.MapFilters = d.Int("mapFilters", MapPlaces.AllFilters);
            p.ActiveSlot = d.Int("activeSlot", 1);
            p.SlotsReady = d.Bool("slotsReady", false);
            return p.Normalized();
        }

        /// <summary>Adds the prefs to a settings JSON (the GameSettings fields are left exactly as encoded).</summary>
        public static string Merge(string settingsJson, UxPrefs prefs)
        {
            var d = Json.ParseObject(settingsJson) ?? new Dictionary<string, object>();
            d["round6"] = prefs.ToObject();
            d["round8"] = prefs.Round8Object();
            return Json.Write(d);
        }

        public static UxPrefs FromSettings(string settingsJson)
        {
            var d = Json.ParseObject(settingsJson);
            var p = From(d?.Obj("round6"));
            p.ReadRound8(d?.Obj("round8"));
            return p.Normalized();
        }

        // Round 8: language, all apps, haptics, touch buttons, the controller map.
        public Dictionary<string, object> Round8Object()
        {
            var map = new List<object>();
            foreach (var b in PadMap ?? PadMapRules.Defaults()) map.Add(b);
            return new Dictionary<string, object>
            {
                ["language"] = Language ?? "system",
                ["allApps"] = AllApps,
                ["hapticLevel"] = HapticLevel,
                ["hapticCrashes"] = HapticCrashes,
                ["hapticPunches"] = HapticPunches,
                ["hapticUi"] = HapticUi,
                ["hapticEvents"] = HapticEvents,
                ["touchScale"] = (double)TouchScale,
                ["touchOpacity"] = (double)TouchOpacity,
                ["padMap"] = map,
            };
        }

        public void ReadRound8(Dictionary<string, object> d)
        {
            if (d == null) return;
            Language = d.Str("language", "system");
            AllApps = d.Bool("allApps", false);
            HapticLevel = d.Int("hapticLevel", 2);
            HapticCrashes = d.Bool("hapticCrashes", true);
            HapticPunches = d.Bool("hapticPunches", true);
            HapticUi = d.Bool("hapticUi", true);
            HapticEvents = d.Bool("hapticEvents", true);
            TouchScale = (float)d.Double("touchScale", 1);
            TouchOpacity = (float)d.Double("touchOpacity", 1);
            if (d.Arr("padMap") is List<object> list)
            {
                var m = new int[list.Count];
                for (int i = 0; i < list.Count; i++) m[i] = list[i] is double v ? (int)v : list[i] is int iv ? iv : -1;
                PadMap = m;
            }
        }
    }

    // MARK: Save slots (phase 28)

    /// <summary>One slot's saved state: the summary the picker shows, the progress JSON and the slot's own extras.</summary>
    public sealed class SlotEnvelope
    {
        public string Name = "";
        public double Playtime;
        public int Credits;
        public string Area = "";
        public string SavedAt = "";
        /// <summary>SaveCodec.Encode output (whatever schema the build writes).</summary>
        public string Progress;
        public SlotState State = new SlotState();
    }

    public static class SaveSlots
    {
        public const int Count = 3;
        public static string Key(int slot) => $"neon.unity.slot{slot}.v1";

        public static string Encode(SlotEnvelope e) => Json.Write(new Dictionary<string, object>
        {
            ["v"] = 1,
            ["name"] = e.Name ?? "",
            ["playtime"] = e.Playtime,
            ["credits"] = e.Credits,
            ["area"] = e.Area ?? "",
            ["savedAt"] = e.SavedAt ?? "",
            ["progress"] = e.Progress ?? "",
            ["state"] = (e.State ?? new SlotState()).ToObject(),
        });

        /// <summary>Null for an empty (never written or deleted) or damaged slot.</summary>
        public static SlotEnvelope Decode(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var d = Json.ParseObject(json);
            if (d == null) return null;
            var progress = d.Str("progress");
            if (string.IsNullOrEmpty(progress)) return null;
            return new SlotEnvelope
            {
                Name = d.Str("name", ""), Playtime = d.Double("playtime"), Credits = d.Int("credits"), Area = d.Str("area", ""),
                SavedAt = d.Str("savedAt", ""), Progress = progress, State = SlotState.From(d.Obj("state")),
            };
        }

        public static SlotEnvelope Make(PlayerProgress p, string progressJson, string area, SlotState state, DateTime when) => new SlotEnvelope
        {
            Name = p.Profile?.Name ?? "New player", Playtime = p.PlaytimeSeconds, Credits = p.Credits, Area = area ?? "",
            SavedAt = when.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            Progress = progressJson, State = state?.Clone() ?? new SlotState(),
        };

        public static string Playtime(double seconds)
        {
            int m = (int)(Math.Max(0, seconds) / 60);
            return m >= 60 ? $"{m / 60} h {m % 60:00} min" : $"{m} min";
        }
    }

    /// <summary>Per-slot round-6 data: which texts arrived and were read, and the last checkpoint-free details.</summary>
    public sealed class SlotState
    {
        public readonly List<string> Arrived = new List<string>();
        public readonly Dictionary<string, double> ArrivedAt = new Dictionary<string, double>();
        public readonly HashSet<string> Read = new HashSet<string>();
        public double LastDelivered = -1e9;
        // Round 8 (saved under "round8"): the apps this player has, the intro cards seen, the notification centre.
        public bool UnlockReady;
        public readonly HashSet<string> Unlocked = new HashSet<string>();
        public readonly HashSet<string> IntroSeen = new HashSet<string>();
        public readonly List<Notice> Notices = new List<Notice>();
        public int NoticeSerial;

        public SlotState Clone()
        {
            var s = new SlotState { LastDelivered = LastDelivered, UnlockReady = UnlockReady, NoticeSerial = NoticeSerial };
            s.Arrived.AddRange(Arrived);
            foreach (var kv in ArrivedAt) s.ArrivedAt[kv.Key] = kv.Value;
            foreach (var r in Read) s.Read.Add(r);
            foreach (var a in Unlocked) s.Unlocked.Add(a);
            foreach (var a in IntroSeen) s.IntroSeen.Add(a);
            foreach (var n in Notices) s.Notices.Add(n.Clone());
            return s;
        }

        public Dictionary<string, object> ToObject()
        {
            var at = new Dictionary<string, object>();
            foreach (var kv in ArrivedAt) at[kv.Key] = kv.Value;
            var read = new List<object>();
            foreach (var r in Read) read.Add(r);
            var arrived = new List<object>();
            foreach (var a in Arrived) arrived.Add(a);
            var unlocked = new List<object>();
            foreach (var a in Unlocked) unlocked.Add(a);
            var intro = new List<object>();
            foreach (var a in IntroSeen) intro.Add(a);
            var notices = new List<object>();
            foreach (var n in Notices)
                notices.Add(new Dictionary<string, object> { ["id"] = n.Id, ["kind"] = n.Kind.ToString(), ["text"] = n.Text ?? "", ["app"] = n.App ?? "", ["at"] = n.At, ["read"] = n.Read });
            var round8 = new Dictionary<string, object> { ["ready"] = UnlockReady, ["unlocked"] = unlocked, ["introSeen"] = intro, ["notices"] = notices, ["serial"] = NoticeSerial };
            return new Dictionary<string, object> { ["arrived"] = arrived, ["arrivedAt"] = at, ["read"] = read, ["lastDelivered"] = LastDelivered, ["round8"] = round8 };
        }

        public static SlotState From(Dictionary<string, object> d)
        {
            var s = new SlotState();
            if (d == null) return s;
            if (d.Arr("arrived") is List<object> a) foreach (var o in a) if (o is string id && Inbox.Find(id) != null && !s.Arrived.Contains(id)) s.Arrived.Add(id);
            if (d.Obj("arrivedAt") is Dictionary<string, object> at) foreach (var kv in at) if (kv.Value is double t) s.ArrivedAt[kv.Key] = t;
            if (d.Arr("read") is List<object> r) foreach (var o in r) if (o is string id) s.Read.Add(id);
            s.LastDelivered = d.Double("lastDelivered", -1e9);
            // Round 8. A slot saved before round 8 has none of this: AppUnlocks.Init migrates it on first look.
            if (d.Obj("round8") is Dictionary<string, object> r8)
            {
                s.UnlockReady = r8.Bool("ready", false);
                if (r8.Arr("unlocked") is List<object> u) foreach (var o in u) if (o is string id) s.Unlocked.Add(id);
                if (r8.Arr("introSeen") is List<object> iv) foreach (var o in iv) if (o is string id) s.IntroSeen.Add(id);
                s.NoticeSerial = r8.Int("serial", 0);
                if (r8.Arr("notices") is List<object> ns)
                    foreach (var o in ns)
                    {
                        if (!(o is Dictionary<string, object> nd)) continue;
                        var text = nd.Str("text", "");
                        if (string.IsNullOrEmpty(text)) continue;
                        Enum.TryParse(nd.Str("kind", "Other"), out NoticeKind kind);
                        var app = nd.Str("app", "");
                        s.Notices.Add(new Notice { Id = nd.Int("id", 0), Kind = kind, Text = text, App = app.Length == 0 ? null : app, At = nd.Double("at", 0), Read = nd.Bool("read", false) });
                        if (s.Notices.Count > NoticeRules.Max) s.Notices.RemoveAt(0);
                    }
            }
            return s;
        }
    }

    // MARK: Messages and contacts (phase 21)

    public enum ContactID { Juno, Tavi, Marisol, Rook, Benny }

    public sealed class Contact
    {
        public readonly ContactID Id;
        public readonly string Name, Role;
        public Contact(ContactID id, string name, string role) { Id = id; Name = name; Role = role; }
    }

    /// <summary>Where a text's button goes.</summary>
    public enum LinkKind { None, StoryJob, ChapterJob, Race, Delivery, Tow, StreetWork, OpenApp }

    public sealed class TextMessage
    {
        public readonly string Id;
        public readonly ContactID From;
        public readonly string Body;
        public readonly Func<PlayerProgress, bool> When;
        public readonly LinkKind Link;
        public readonly MissionID Job;
        public readonly int Race;
        /// <summary>LinkKind.OpenApp: the phone app's name ("MECHANIC", "BUSINESS"...).</summary>
        public readonly string App;
        public readonly string LinkLabel;

        public TextMessage(string id, ContactID from, string body, Func<PlayerProgress, bool> when, LinkKind link = LinkKind.None,
                           MissionID job = MissionID.ColdCrate, int race = 0, string app = null, string linkLabel = null)
        {
            Id = id; From = from; Body = body; When = when; Link = link; Job = job; Race = race; App = app; LinkLabel = linkLabel;
        }

        public bool HasLink => Link != LinkKind.None;
    }

    /// <summary>
    /// The Messages app's texts: original contacts who hand out work and tips and react to what the player has done.
    /// A text arrives once its condition holds, at most one every `Gap` seconds of play (so they trickle in), in list
    /// order. Pure rules: `Deliver` is called by the game a couple of times a second.
    /// </summary>
    public static class Inbox
    {
        public const double Gap = 25;

        public static readonly IReadOnlyList<Contact> Contacts = new[]
        {
            new Contact(ContactID.Juno, ChapterTwo.Contact, "Satellite Diner, night window"),
            new Contact(ContactID.Tavi, "Tavi Brandt", "Mechanic, Low Tide Body & Paint"),
            new Contact(ContactID.Marisol, "Marisol Achebe", "Business mentor, runs three shops on Brisa"),
            new Contact(ContactID.Rook, "Rook Ashby", "Street race organiser"),
            new Contact(ContactID.Benny, "Benny Quan", "Owner, the " + (Food.Vendor("tacos")?.Name ?? "Tacoluna Truck") + " food truck"),
        };

        public static Contact ContactOf(ContactID id) => Contacts[(int)id];

        // ChapterTwo.Done caches the raw id strings (no allocation in the twice-a-second check).
        static bool Done(PlayerProgress p, MissionID id) => ChapterTwo.Done(id, p);
        static bool AnyDamage(PlayerProgress p)
        {
            foreach (var c in p.Garage) if (c.Damage != null && !c.Damage.IsClear) return true;
            return false;
        }

        public static readonly IReadOnlyList<TextMessage> All = new[]
        {
            new TextMessage("juno.hello", ContactID.Juno,
                "Hey, new face. I'm Juno, I run the night window at the Satellite Diner. I always need a fast driver. First run's an easy one: food up the Ember Hill steps.",
                p => p.Profile != null, LinkKind.ChapterJob, MissionID.DinerRun, linkLabel: "START: DINER RUN"),
            new TextMessage("benny.hello", ContactID.Benny,
                "Benny here, I run the taco truck by Aurora Plaza. Juno says you can ride. Half the kitchens in town owe me a favour and need riders: there's a scooter you can borrow. Tips are good if it's hot when it lands.",
                p => p.Profile != null && p.PlaytimeSeconds > 60, LinkKind.Delivery, linkLabel: "START A DELIVERY"),
            new TextMessage("marisol.hello", ContactID.Marisol,
                "Marisol Achebe. I've run shops on Brisa for twenty years. One lesson for free: revenue is what comes in, profit is what you keep. Write both down. Open your Business app and look at the numbers.",
                p => p.Profile != null && p.Credits >= 500, LinkKind.OpenApp, app: "BUSINESS", linkLabel: "OPEN BUSINESS"),
            new TextMessage("juno.dinerDone", ContactID.Juno,
                "The steps crew loved you. Next: three envelopes up in the hills, any order, receipts back to me.",
                p => Done(p, MissionID.DinerRun), LinkKind.ChapterJob, MissionID.HillCourier, linkLabel: "START: HILL COURIER"),
            new TextMessage("tavi.dents", ContactID.Tavi,
                "Tavi at Low Tide Body & Paint. Saw your car roll past with a fresh dent. Dents slow nothing down but they cost more the longer you leave them. The Mechanic app books a repair.",
                p => AnyDamage(p), LinkKind.OpenApp, app: "MECHANIC", linkLabel: "OPEN MECHANIC"),
            new TextMessage("rook.races", ContactID.Rook,
                "Rook Ashby. I run the street race series: three rivals, three routes, checkpoints in order. Wren Calloway's first, up the Heights switchbacks. Beat her and you're on the board.",
                p => RaceSeries.IsUnlocked(p), LinkKind.Race, race: 0, linkLabel: "RACE: HEIGHTS SPRINT"),
            new TextMessage("benny.tips", ContactID.Benny,
                "That's a delivery done! Pro tip: the tip is biggest when you're quick and you don't bump anything. Want another?",
                p => p.Log.Deliveries >= 1, LinkKind.Delivery, linkLabel: "ANOTHER DELIVERY"),
            new TextMessage("marisol.firstShop", ContactID.Marisol,
                "You own a business now. Congratulations: the till fills while you're out. Collect often, and work out the payback: price divided by profit per hour.",
                p => p.Properties.Count >= 1, LinkKind.OpenApp, app: "BUSINESS", linkLabel: "OPEN BUSINESS"),
            new TextMessage("tavi.upgrades", ContactID.Tavi,
                "If you're going to keep racing Rook's crowd, put money into tyres before engine. Grip wins corners. Upgrades are in the Mechanic app.",
                p => p.Log.RaceWins.Count >= 1 || p.Credits >= 2500, LinkKind.OpenApp, app: "MECHANIC", linkLabel: "OPEN MECHANIC"),
            new TextMessage("rook.won", ContactID.Rook,
                "Word travels. You beat a rival on my series. Dash Okoro is next on Brisa Boulevard, and he doesn't lose quietly.",
                p => p.Log.RaceWins.Count >= 1, LinkKind.Race, race: 1, linkLabel: "RACE: BOULEVARD RUN"),
            new TextMessage("juno.lookout", ContactID.Juno,
                "Customs can wait. A photographer's stuck at the Gull Point lookout without a lens. Up Tidewater Drive, fast and clean.",
                p => Done(p, MissionID.TerminalTail), LinkKind.ChapterJob, MissionID.LookoutDrop, linkLabel: "START: LOOKOUT DROP"),
            new TextMessage("marisol.savings", ContactID.Marisol,
                "Cash in your pocket pays for tickets. Cash in Harbor Savings earns interest. Keep a cushion in the bank for the bad days.",
                p => p.Credits >= 3000 && p.Bank.Balance <= 0, LinkKind.OpenApp, app: "BUSINESS", linkLabel: "OPEN BUSINESS"),
            new TextMessage("tavi.tow", ContactID.Tavi,
                "Hookline's tow yard is hiring drivers now. Honest work, steady pay, and you'll learn every street in Port Aurora.",
                p => p.Log.Has("towJobs"), LinkKind.Tow, linkLabel: "START A TOW JOB"),
            new TextMessage("rook.champ", ContactID.Rook,
                "All three rivals beaten. You're the series champion. The board's yours until someone faster shows up.",
                p => p.Log.RaceWins.Count >= RaceSeries.Count),
            new TextMessage("juno.family", ContactID.Juno,
                "Last Call's done. You're family now. The diner door is always open.",
                p => Done(p, MissionID.LastCall)),
            new TextMessage("benny.regular", ContactID.Benny,
                "Ten deliveries! You're my best rider. If you ever want to run your own kitchen, Marisol can tell you what it really costs.",
                p => p.Log.Deliveries >= 10),
            new TextMessage("marisol.street", ContactID.Marisol,
                "Quick work is fine work. The street job board on your phone changes after every job: short runs, fair pay, no boss.",
                p => p.Profile != null && p.PlaytimeSeconds > 600, LinkKind.StreetWork, linkLabel: "SEE STREET WORK"),
            // Round 7 (phases 25-28): hanging out, the friendship perks, the dog, the challenges.
            new TextMessage("juno.challenges", ContactID.Juno,
                "Slow night? The CHALLENGES app has three small goals a day and a bigger one each week. Do one a day and watch your streak grow. Miss a day? No harm done.",
                p => p.Profile != null && p.PlaytimeSeconds > 420, LinkKind.OpenApp, app: "CHALLENGES", linkLabel: "OPEN CHALLENGES"),
            new TextMessage("rook.hangout", ContactID.Rook,
                "Not every night's a race night. Fancy shooting some hoops? Text me back from here any afternoon or evening. Same goes for the others: everyone likes company.",
                p => p.Profile != null && p.PlaytimeSeconds > 900, LinkKind.OpenApp, app: "FRIENDS", linkLabel: "OPEN FRIENDS"),
            new TextMessage("benny.shelter", ContactID.Benny,
                "There's a pup at the " + Pets.ShelterName + " on Harbor Avenue who stares at my tacos every lunch. Someone should give that dog a home.",
                p => p.Profile != null && p.PlaytimeSeconds > 1500 && !SocialState.Of(p).HasDog, LinkKind.OpenApp, app: "DOG", linkLabel: "OPEN DOG"),
            new TextMessage("tavi.mates", ContactID.Tavi,
                "You're alright, you know that? Mates get mates' rates: bring the car to Low Tide and I'll knock a bit off every repair.",
                p => Friends.Level(SocialState.Of(p), FriendID.Tavi) >= 1, LinkKind.OpenApp, app: "MECHANIC", linkLabel: "OPEN MECHANIC"),
            new TextMessage("rook.intel", ContactID.Rook,
                "You've earned my notes. Before every race I'll send you what I know about the rival: their time and where they lose it.",
                p => Friends.Level(SocialState.Of(p), FriendID.Rook) >= 1),
            new TextMessage("benny.free", ContactID.Benny,
                "Friends eat free at my truck. Once a day, though, don't push it!",
                p => Friends.Level(SocialState.Of(p), FriendID.Benny) >= 1),
            new TextMessage("juno.regulars", ContactID.Juno,
                "My regulars keep asking for \"Juno's driver\". They tip better when it's you: a little extra on every job from now on.",
                p => Friends.Level(SocialState.Of(p), FriendID.Juno) >= 2),
            // Round 7 side hustles (Hustle/*): tips from the contacts.
            new TextMessage("marisol.flips", ContactID.Marisol,
                "Thinking about flipping a house? Work it out first: buy price plus renovations plus holding and selling costs, against what the street will pay. Don't over-improve for the neighbourhood. Staff are the same sum: wages against the extra customers and your own time.",
                p => p.Profile != null && p.Properties.Count >= 1 && p.PlaytimeSeconds > 1200, LinkKind.OpenApp, app: "FLIPS", linkLabel: "OPEN FLIPS"),
            new TextMessage("rook.skatecomp", ContactID.Rook,
                "Sundial Sessions runs every week at the plaza: three judges, best of three runs, a prize pool for the top three. Variety scores, not just big numbers. Go show them.",
                p => p.Profile != null && p.Log.SkateSessions >= 1, LinkKind.OpenApp, app: "HUSTLE", linkLabel: "OPEN HUSTLE"),
            new TextMessage("benny.truck", ContactID.Benny,
                "Own a food truck? Take it where the crowds are: the event spots change by the hour and the weather. Buy your stock up front and don't over-order. Rain empties the boardwalk fast.",
                p => p.Profile != null && p.Properties.Count >= 1 && p.PlaytimeSeconds > 900, LinkKind.OpenApp, app: "HUSTLE", linkLabel: "OPEN HUSTLE"),
            new TextMessage("tavi.fuel", ContactID.Tavi,
                "Watch that fuel gauge, especially if you're driving for Gullway. Run dry and you limp along until a tow drags you to a pump. And every kilometre wears the car a bit: count it in your take-home.",
                p => p.Profile != null && p.PlaytimeSeconds > 700, LinkKind.OpenApp, app: "RIDESHARE", linkLabel: "OPEN GULLWAY"),
            new TextMessage("marisol.mentor", ContactID.Marisol,
                "Come and train with me any time. Each day we do, I'll give you one tip for the shops and a little boost for the books.",
                p => Friends.Level(SocialState.Of(p), FriendID.Marisol) >= 2, LinkKind.OpenApp, app: "BUSINESS", linkLabel: "OPEN BUSINESS"),
            // Round 8 (NeonCore Events/*): the festival, the night market, the league, stunt ramps and neon tags.
            new TextMessage("marisol.market", ContactID.Marisol,
                "Friday and Saturday nights the Aurora Night Market sets up in the plaza: good food, crafts, and a used-parts stall that sometimes has paint you won't find in any body shop. Check the CALENDAR.",
                p => p.Profile != null && p.PlaytimeSeconds > 240, LinkKind.OpenApp, app: "CALENDAR", linkLabel: "OPEN CALENDAR"),
            new TextMessage("benny.tidelight", ContactID.Benny,
                "The Tidelight Festival's three days of lanterns on Brisa and fireworks over the bay. My truck never sells more. Own a business? Those days pay. And the lantern crew always needs drivers.",
                p => p.Profile != null && p.PlaytimeSeconds > 480, LinkKind.OpenApp, app: "CALENDAR", linkLabel: "OPEN CALENDAR"),
            new TextMessage("rook.league", ContactID.Rook,
                "The series is a league now. Every week's a season: race my three routes for points, and on Thursday the best race the finals against all three rivals at once, over the canyon and along the Harborline. Your points are in the CALENDAR.",
                p => RaceSeries.IsUnlocked(p) && p.PlaytimeSeconds > 600, LinkKind.OpenApp, app: "CALENDAR", linkLabel: "OPEN CALENDAR"),
            new TextMessage("tavi.stunts", ContactID.Tavi,
                "Seen the yellow-and-black kickers around town? Somebody's been building stunt ramps. Hit one fast and straight and you'll fly. You didn't hear it from me. The COLLECT app keeps score.",
                p => p.Profile != null && p.PlaytimeSeconds > 900, LinkKind.OpenApp, app: "COLLECT", linkLabel: "OPEN COLLECT"),
            new TextMessage("juno.tags", ContactID.Juno,
                "Somebody's been leaving little neon murals on walls all over town. Thirty of them, the regulars say. Easiest to spot at night: they glow.",
                p => p.Profile != null && p.PlaytimeSeconds > 1200, LinkKind.OpenApp, app: "COLLECT", linkLabel: "OPEN COLLECT"),
        };

        public static TextMessage Find(string id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].Id == id) return All[i];
            return null;
        }

        /// <summary>Delivers the next text whose time has come (one per call, `Gap` seconds apart). Returns it, or null.
        /// `force` ignores the gap (the smoke test and the very first text).</summary>
        public static TextMessage Deliver(PlayerProgress p, SlotState s, double now, bool force = false)
        {
            if (p == null || s == null) return null;
            bool first = s.Arrived.Count == 0;
            if (!force && !first && now - s.LastDelivered < Gap) return null;
            for (int i = 0; i < All.Count; i++)
            {
                var m = All[i];
                if (s.ArrivedAt.ContainsKey(m.Id)) continue;
                bool ok;
                try { ok = m.When(p); } catch { ok = false; }
                if (!ok) continue;
                s.Arrived.Add(m.Id);
                s.ArrivedAt[m.Id] = now;
                s.LastDelivered = now;
                return m;
            }
            return null;
        }

        public static int Unread(SlotState s)
        {
            if (s == null) return 0;
            int n = 0;
            for (int i = 0; i < s.Arrived.Count; i++) if (!s.Read.Contains(s.Arrived[i])) n++;
            return n;
        }

        public static int UnreadFrom(SlotState s, ContactID c)
        {
            int n = 0;
            for (int i = 0; i < s.Arrived.Count; i++)
            {
                var m = Find(s.Arrived[i]);
                if (m != null && m.From == c && !s.Read.Contains(m.Id)) n++;
            }
            return n;
        }

        /// <summary>A contact's texts, oldest first.</summary>
        public static List<TextMessage> Thread(SlotState s, ContactID c)
        {
            var list = new List<TextMessage>();
            for (int i = 0; i < s.Arrived.Count; i++)
            {
                var m = Find(s.Arrived[i]);
                if (m != null && m.From == c) list.Add(m);
            }
            return list;
        }

        public static void MarkRead(SlotState s, ContactID c)
        {
            foreach (var m in Thread(s, c)) s.Read.Add(m.Id);
        }

        /// <summary>The contact whose newest text is most recent first (threads list order).</summary>
        public static List<ContactID> ThreadOrder(SlotState s)
        {
            var order = new List<ContactID>();
            for (int i = s.Arrived.Count - 1; i >= 0; i--)
            {
                var m = Find(s.Arrived[i]);
                if (m != null && !order.Contains(m.From)) order.Add(m.From);
            }
            return order;
        }
    }

    // MARK: Map places (phase 22)

    public enum PlaceKind { Home, Shop, Job, Food, Gym, Court, Fishing, CarMeet, Garage, Paint, Taxi }

    public readonly struct MapPlace
    {
        public readonly PlaceKind Kind;
        public readonly string Name, Detail;
        public readonly Vec2 At;
        public MapPlace(PlaceKind kind, string name, Vec2 at, string detail = null) { Kind = kind; Name = name; At = at; Detail = detail; }
    }

    public static class MapPlaces
    {
        public static readonly PlaceKind[] Kinds = (PlaceKind[])Enum.GetValues(typeof(PlaceKind));
        public static readonly int AllFilters = (1 << Kinds.Length) - 1;

        public static string Label(PlaceKind k)
        {
            switch (k)
            {
                case PlaceKind.Home: return "Homes";
                case PlaceKind.Shop: return "Shops";
                case PlaceKind.Job: return "Jobs";
                case PlaceKind.Food: return "Food";
                case PlaceKind.Gym: return "Gym";
                case PlaceKind.Court: return "Courts";
                case PlaceKind.Fishing: return "Fishing";
                case PlaceKind.CarMeet: return "Car meet";
                case PlaceKind.Garage: return "Garages";
                case PlaceKind.Paint: return "Paint";
                default: return "Taxi";
            }
        }

        public static bool Shown(int filters, PlaceKind k) => (filters & (1 << (int)k)) != 0;
        public static int Toggle(int filters, PlaceKind k) => filters ^ (1 << (int)k);

        /// <summary>Places other parts of the game add (e.g. the life-sim places), shown with the built-in ones. Names
        /// are de-duplicated, so registering the same place twice is harmless.</summary>
        public static readonly List<MapPlace> Extra = new List<MapPlace>();

        public static void Register(PlaceKind kind, string name, Vec2 at, string detail = null)
        {
            for (int i = 0; i < Extra.Count; i++) if (Extra[i].Name == name) { Extra[i] = new MapPlace(kind, name, at, detail); return; }
            Extra.Add(new MapPlace(kind, name, at, detail));
        }

        static bool Zone(District d, ZoneID id, out Vec2 at, out string name)
        {
            if (d.Zones.TryGetValue(id, out var z)) { at = z.Rect.Center; name = z.Name; return true; }
            at = Vec2.Zero; name = null;
            return false;
        }

        /// <summary>Every place on the map for this district (and this player's homes). Allocates: call when the map opens.</summary>
        public static List<MapPlace> Build(District d, PlayerProgress p)
        {
            var list = new List<MapPlace>(40);
            void Add(PlaceKind k, ZoneID id, string name = null, string detail = null)
            {
                if (Zone(d, id, out var at, out var zn)) list.Add(new MapPlace(k, name ?? zn, at, detail));
            }
            void At(PlaceKind k, int col, int row, string name, string detail)
            {
                if (col < 0 || row < 0 || col >= d.Cols || row >= d.Rows) return;
                list.Add(new MapPlace(k, name, d.Center(new TileCoord(col, row)), detail));
            }
            // Homes: the player's own and the ones for sale.
            foreach (var h in Homes.AllCases)
            {
                var spec = h.Spec();
                bool owned = p != null && Homes.Owns(h, p);
                list.Add(new MapPlace(PlaceKind.Home, spec.Name, Homes.Spawn(h, d).Position, owned ? "Yours: you wake up at the nearest home." : $"For sale: {spec.Price:N0} credits (Homes app)."));
            }
            // Shops.
            foreach (var z in d.Zones.Values) if (z.Kind == ZoneKind.Shop) list.Add(new MapPlace(PlaceKind.Shop, z.Name, z.Rect.Center, "Walk in to shop."));
            list.Add(new MapPlace(PlaceKind.Shop, CarLineup.DealerName, d.Center(District.RegionDealer), "New cars and test drives (Dealer app)."));
            Add(PlaceKind.Shop, ZoneID.SunburstFuel, null, "Fuel stop and corner shop.");
            // Jobs.
            Add(PlaceKind.Job, ZoneID.SatelliteDiner, "Satellite Diner (Juno's jobs)", "Story chapter 2 starts here.");
            Add(PlaceKind.Job, ZoneID.TowYard, "Ironside tow yard", "Tow work, once Juno opens it up.");
            for (int i = 0; i < RaceSeries.Count; i++)
                list.Add(new MapPlace(PlaceKind.Job, RaceSeries.Def(i).Title, RaceSeries.Def(i).Start.Position, $"Rival: {RaceSeries.Rivals[i].Name}."));
            // Food: the delivery kitchens and the street-food vendors.
            Add(PlaceKind.Food, ZoneID.LuceroTaqueria, null, "Tacos (a delivery kitchen).");
            Add(PlaceKind.Food, ZoneID.EmberNoodles, null, "Noodles (a delivery kitchen).");
            Add(PlaceKind.Food, ZoneID.WharfMarket, null, "Fresh fish and a lunch counter.");
            // The street-life places (clothing store, barber, street food, beach gym, half-court, pier fishing, bait shop,
            // the night car meet) are registered by Meta/LifeSimFeatures.cs through `Register` and added below.
            // Garages and paint.
            Add(PlaceKind.Garage, ZoneID.Safehouse, "Safehouse garage", "Keep and swap your cars.");
            Add(PlaceKind.Garage, ZoneID.GarageBrisa, null, "Hide here to cool off fast.");
            Add(PlaceKind.Garage, ZoneID.GarageWharf, null, "Hide here to cool off fast.");
            Add(PlaceKind.Paint, ZoneID.PaintBay, null, "A respray loses your description.");
            // Taxi stands.
            Add(PlaceKind.Taxi, ZoneID.AuroraPlaza, "Aurora Cabs stand (Plaza)", "Or call one from the Taxi app.");
            Add(PlaceKind.Taxi, ZoneID.DriftwoodMotel, "Aurora Cabs stand (Driftwood)", "Or call one from the Taxi app.");
            // Places the rest of the game registered (replace a built-in one of the same name).
            foreach (var e in Extra)
            {
                int same = list.FindIndex(x => x.Name == e.Name);
                if (same >= 0) list[same] = e; else list.Add(e);
            }
            return list;
        }

        /// <summary>The place nearest `at` within `radius` (sim points) among the shown kinds, or -1.</summary>
        public static int Nearest(List<MapPlace> places, Vec2 at, double radius, int filters)
        {
            int best = -1;
            double bd = radius;
            for (int i = 0; i < places.Count; i++)
            {
                if (!Shown(filters, places[i].Kind)) continue;
                double dd = (places[i].At - at).Length;
                if (dd < bd) { bd = dd; best = i; }
            }
            return best;
        }
    }

    // MARK: Help hub (phase 29)

    public sealed class HelpTopic
    {
        public readonly string Section, Title, Body;
        public HelpTopic(string section, string title, string body) { Section = section; Title = title; Body = body; }
    }

    public static class HelpHub
    {
        public static readonly string[] Sections = { "Controls", "Free play", "Jobs", "Heat & police", "Businesses", "Homes", "Stats", "City life", "Phone", "Tips" };

        public static readonly IReadOnlyList<HelpTopic> Topics = new[]
        {
            new HelpTopic("Controls", "Touch: driving", "Left half of the screen steers. BRAKE slows down and reverses, DRIFT slides the back out. Drag the right half to look around. CAM changes the camera."),
            new HelpTopic("Controls", "Touch: on foot", "Left half walks, RUN sprints, PUNCH throws a jab. ENTER gets into the nearest car; EXIT gets out."),
            new HelpTopic("Controls", "Game controller", "Left stick drives or walks, right stick looks. Left trigger (or B) brakes, right trigger drifts or runs, A gets in or out, X punches, Y changes the radio station, Menu pauses, View opens the phone. In menus: d-pad to choose, A to select, B to go back. Touch the screen to switch back to touch controls."),
            new HelpTopic("Controls", "Menus", "The phone button (top right) opens the apps. The pause button has Instant Replay, Photo mode, Settings, Help, Restart and Quit."),
            // Round 9: free play and loot (Loot/LootFeatures.cs).
            new HelpTopic("Free play", "No story, your city", "There's no storyline to follow. Work the city however you like: side jobs, businesses, homes, races, and loot. The old story jobs are still in JOBS as optional classic jobs, in any order."),
            new HelpTopic("Free play", "Keep it home", "Loot you pick up - cash bags, watches, jewellery, art, packages, a stolen car - is only yours once you store it at one of your homes (STORE YOUR LOOT at the door: that also saves). Killed or busted on the way and you lose what you're carrying."),
            new HelpTopic("Free play", "Safes and stashes", "Break into mansions, houses, warehouses, stash houses and cabins. Every safe's code is written down somewhere in the same room: a note, a calendar with circled dates, the back of a photo, a sticky note under the lamp, a word on a painting or a book spine. Three wrong tries trip the alarm and the police arrive. Cash stashes (mattress, freezer, vent...) glow faintly when you're close and looking at them."),
            new HelpTopic("Free play", "Stolen supercars", "Mansions and warehouses keep expensive cars in the drive. Get one to a home and choose: sell it to the chop shop, or pay papers & plates to keep it (always more than selling pays). Short on cash? Sell one of your other cars right there."),
            new HelpTopic("Free play", "Junkyards, rebuilds and the impound", "Buy a wreck at a junkyard, tow it home and rebuild it stage by stage (frame, engine, body, paint: parts plus time) to sell at a profit or keep. Busted in your own car? It waits at the impound lot for a fee. Robbing the lot brings the whole force."),
            new HelpTopic("Free play", "Rare watches and the fence", "Rumours in your texts and the news, collectors' riddles, trails of hidden clues and mansion vaults lead to rare Aubervane and Kairovant watches worth ¢100,000-¢500,000. Show them off in the case at home, or sell them, jewellery and art to the fence. Side jobs (LOOT app) pay clean cash."),
            new HelpTopic("Free play", "Street races: challenges", "While you drive, a racer may come up behind you, pull alongside and flash their lights. RACE (or the pad's Use button) accepts; drive off to pass. They say what it's for: cash (a wager in in-game cash, never more than you can cover and never a car), the ladder, or just for fun. A 3-2-1 rolling start, then follow the gates: miss one and it's +5 seconds."),
            new HelpTopic("Free play", "Night meets and race types", "After 8 PM every meet spot (RACING app, Night meets) has a crowd, tuned cars and a sheet of races: sprints, circuits, highway runs, drag (launch on GREEN, SHIFT in the green band), drift battles (scored on angle, speed and line, linked slides multiply), the mountain pass and the coast run. Entry is ¢200; the purse pays the top three. Traffic stays on, near misses fill your nitro, and patrols notice a highway run."),
            new HelpTopic("Free play", "Fair racers", "The other racers drive the same car model you do: they brake for bends, slide, get shoved, dented and wrecked by the same knocks, and make mistakes by skill. They never get speed their car doesn't have. Stuck? RESET puts you back on the road for +2 s (they get the same)."),
            new HelpTopic("Free play", "Ladders, rivals and side missions", "Beating racers earns ladder points in that region (Port Aurora, the Bay, the Coast, the Valley, the Grizzly Mountains, the Desert). Rivals remember results and come back for rematches. The RACING app lists today's big-money side missions: sponsor runs (win with few knocks), grudge matches and escort runs across the state."),
            new HelpTopic("Free play", "The State Race", "Top a region's ladder (or Game Center's driver points board) and your phone may ring: Rae Castellan of the Solara Street Circuit invites you to the State Race, a long run from Pier 9 across the bay and over the Grizzly Pass against the best driver of every region. Win it for the title Solara's Best Driver and the banner that goes with it."),
            new HelpTopic("Jobs", "Taking a job", "Phone > JOBS lists street work (starts where you are), the classic jobs, Juno's jobs, races and the weekly Street Challenge - all optional, in any order. Phone > LOOT has the day's side jobs. Texts in MESSAGES link straight to jobs."),
            new HelpTopic("Jobs", "Checkpoints and retries", "Long jobs save a checkpoint after each objective (and every so often when you're not wanted). If a job fails you can retry from the last checkpoint or from the start, free of charge."),
            new HelpTopic("Jobs", "Getting paid", "Pay is the base price, a time bonus for every second left, a drift bonus, minus damage. Reputation unlocks better jobs."),
            new HelpTopic("Heat & police", "Heat stars", "Crashing into patrols, stealing cars and some jobs raise heat. One to five stars: more stars, more patrols, then roadblocks and PIT moves."),
            new HelpTopic("Heat & police", "Losing the heat", "Get out of sight: heat cools after a few seconds unseen. Hiding in a parking garage or getting a respray at the paint bay cools it much faster. Swapping cars quietly helps too."),
            new HelpTopic("Heat & police", "Busted and knocked out", "Busted costs an impound fee, knocked out a clinic bill. You wake up at your nearest home with your car outside. Nobody is ever killed."),
            new HelpTopic("Heat & police", "Difficulty", "Settings > Difficulty: Easy gives longer job clocks, less damage and heat that builds slower and fades faster; Hard the opposite. Traffic and pedestrian sliders set how busy the streets are."),
            new HelpTopic("Businesses", "Owning a business", "Phone > BUSINESS. Buy a business and its till fills while you play (one business hour is a minute of play). Collect to bank the profit; upgrade for a bigger till."),
            new HelpTopic("Businesses", "Revenue, profit and margin", "Revenue is what comes in. Profit is what's left after running costs. Margin is the share of each credit you keep. Payback is price divided by profit per hour."),
            new HelpTopic("Businesses", "Savings", "Harbor Savings pays daily interest on money you deposit. Tickets and fees only come out of cash, so a cushion in the bank is safe."),
            new HelpTopic("Homes", "Places to live", "Phone > HOMES. Buy a place in another neighbourhood and you wake up at the nearest home after a bust or a knockout, with your car parked outside. Homes are assets: worth money, not money yet."),
            new HelpTopic("Homes", "Garages", "At a home or the Safehouse you can keep the car you're driving (Garage app), pick which car waits outside and respray it."),
            new HelpTopic("Stats", "Reputation", "Jobs pay reputation XP. Each rep level opens new jobs, cars, homes and businesses."),
            new HelpTopic("Stats", "Skills and records", "Hustle makes businesses earn more. Records (Trophies app) keep your top speed, longest drift, distance driven and more. Trophies pay credits when you claim them."),
            new HelpTopic("Stats", "Health", "On foot your health bar is under the minimap. It refills when you rest at home or recover after a knockout."),
            new HelpTopic("City life", "Food", "Street food stands and the delivery kitchens are on the map (Food). Eating heals you and some food gives a short sprint boost. Nothing bad happens if you never eat."),
            new HelpTopic("City life", "Gym, court and fishing", "Work out at the beach gym to raise your stats, shoot free throws and threes at the Ember Hill half-court, and fish off the end of Sundial Pier. Walk up and use the prompt."),
            new HelpTopic("City life", "Car meet", "At night the Ironside lot hosts a car meet: park in a bay and your build, paint and condition are scored."),
            new HelpTopic("City life", "Clothes, haircuts and home", "Buy clothes at the clothing store and get a cut at the barber. Walk into a home you own to change, sleep or save."),
            new HelpTopic("City life", "Friends and hangouts", "Open a contact's thread in Messages and pick a hangout: shoot hoops, a gym session, fishing, the diner or the night car meet. They walk over and come with you (and hop in when you drive). Use the place as usual and they join in. Friendships grow with every hangout and unlock perks: Tavi's repair discount, Marisol's business boost, Rook's race intel, Benny's free meal, Juno's job tips. See FRIENDS on the phone."),
            new HelpTopic("City life", "Your dog", "Adopt a dog at the Tidewag Rescue House on Harbor Avenue (a small fee to the shelter). Your dog follows you on foot, sits when you stop, rides in your car, and loves a pat. The DOG app can leave them at home or call them over."),
            new HelpTopic("City life", "News and the business week", "The city's news feed writes up what you do. Each week your businesses face a decision that changes their numbers."),
            new HelpTopic("Phone", "Map and GPS", "Phone > MAP. Icons show homes, shops, jobs, food, the beach gym, the Ember Hill half-court, fishing off Sundial Pier, the Ironside car meet, garages, the paint bay and taxi stands. Use the filters to hide kinds; tap an icon for its name and SET GPS for a route."),
            new HelpTopic("Phone", "Messages", "Contacts text you work, tips and reactions. A number on the phone button means unread texts. Buttons in a text start the job or open the app."),
            new HelpTopic("Phone", "Radio", "Four original stations made on your phone as you listen: Aurora FM, Low Tide 88.1, Velvet Hour 94.7 and Driftwood Lo-Fi. Change station from the HUD's FM button or the Radio app."),
            new HelpTopic("Phone", "Instant replay and photos", "Pause > INSTANT REPLAY plays the last 12 seconds with three camera angles and slow motion. PHOTO saves the frame into the Gallery (never to your photo library)."),
            new HelpTopic("Phone", "Challenges and streaks", "CHALLENGES lists three daily challenges and a weekly one, drawn from everything in the city. Each pays credits the moment it's done. Finishing one a day grows your streak, with bonuses at 3, 7, 14 and 30 days. Missing a day never costs you anything: rest days cover gaps, and a new streak starts whenever you're back."),
            new HelpTopic("Phone", "Photo stickers and frames", "In photo mode, DECORATE adds stickers, text labels, frames and filters. Drag a sticker to move it, tap it to resize, turn or recolour it. CAPTURE saves the photo with its decorations into the Gallery (never to your photo library)."),
            new HelpTopic("Phone", "Save slots", "The title screen's SAVE SLOTS keeps three separate games on this phone: load, copy or delete them. Everything stays on the device."),
            new HelpTopic("Tips", "Earning more", "Clean, quick jobs pay the best bonuses. Deliveries tip more when nothing gets bumped. Businesses pay while you do other things."),
            new HelpTopic("Tips", "Staying out of trouble", "Red lights in front of a patrol cost heat. Slow down near roadblocks and look for an alley."),
            new HelpTopic("Tips", "Look after your car", "Dents and worn parts cost more the longer you leave them. Tyres first: grip wins corners."),
        };

        /// <summary>Topics matching every word of `query` (in the title, body or section), in list order. An empty query
        /// or a section name lists that section / everything.</summary>
        public static List<HelpTopic> Search(string query, string section = null)
        {
            var list = new List<HelpTopic>();
            var words = (query ?? "").Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var t in Topics)
            {
                if (section != null && t.Section != section) continue;
                // Round 8: the translated section and title match too (the bodies are English).
                string hay = (t.Section + " " + t.Title + " " + t.Body + " " + Loc.T(t.Section) + " " + Loc.T(t.Title)).ToLowerInvariant();
                bool all = true;
                foreach (var w in words) if (hay.IndexOf(w, StringComparison.Ordinal) < 0) { all = false; break; }
                if (all) list.Add(t);
            }
            return list;
        }
    }
}
