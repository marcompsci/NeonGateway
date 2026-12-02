using System;
using System.Collections.Generic;
using NeonCore;

namespace NeonGateway
{
    // Round 8 (phases 25-28): the rules behind progressive app unlocks, the in-game notification centre, controller
    // remapping and the haptics categories, kept free of UnityEngine like UxCore.cs. The Unity side is in
    // UI/UxFeatures8.cs, UI/PhoneRound8.cs, UI/ControllerPanel.cs and the settings panel.

    // MARK: Progressive unlocks (phase 25)

    /// <summary>
    /// Which phone apps a player has. A new player starts with the everyday apps (map, messages, jobs, garage, radio,
    /// help, settings); the rest arrive as they play (first job, first business, exploring, time in the city...). Apps
    /// are named by their `PhoneUI.App` name in capitals ("TROPHIES"); an app with no rule (one added later) is always
    /// there. A save made before round 8 keeps every app its progress shows it has used. Settings › Phone › "Show all
    /// apps" turns the whole thing off.
    /// </summary>
    public static class AppUnlocks
    {
        public static readonly HashSet<string> Always = new HashSet<string> { "HOME", "MAP", "MESSAGES", "JOBS", "GARAGE", "RADIO", "HELP" };

        static bool Damaged(PlayerProgress p)
        {
            foreach (var c in p.Garage) if (c.Damage != null && !c.Damage.IsClear) return true;
            return false;
        }

        /// <summary>App name, then what opens it. Kept in the order a typical player meets them.</summary>
        public static readonly List<(string app, Func<PlayerProgress, SlotState, bool> when)> Rules = new List<(string, Func<PlayerProgress, SlotState, bool>)>
        {
            ("TROPHIES", (p, s) => p.CompletedJobs >= 1 || p.NotifiedAchievements.Count > 0),
            ("GALLERY", (p, s) => p.Career.Photos > 0 || p.CompletedJobs >= 1),
            ("CHALLENGES", (p, s) => p.CompletedJobs >= 1 || p.PlaytimeSeconds >= 420),
            ("LIFE", (p, s) => p.CompletedJobs >= 1 || p.PlaytimeSeconds >= 300),
            ("MECHANIC", (p, s) => p.CompletedJobs >= 1 || Damaged(p) || p.Credits >= 2500),
            ("BUSINESS", (p, s) => p.Credits >= 500 || p.Properties.Count > 0 || p.CompletedJobs >= 2),
            ("AURORA", (p, s) => p.Log.Areas.Count >= 2),
            ("TAXI", (p, s) => p.Log.Areas.Count >= 3),
            ("NEWS", (p, s) => p.CompletedJobs >= 2 || p.PlaytimeSeconds >= 900),
            ("DEALER", (p, s) => p.RepLevel >= 1 || p.Credits >= 3000 || p.Garage.Count > 1),
            ("RIDESHARE", (p, s) => p.CompletedJobs >= 3 || p.PlaytimeSeconds >= 700),
            ("FRIENDS", (p, s) => s.Arrived.Count >= 4 || p.PlaytimeSeconds >= 900),
            ("HOMES", (p, s) => p.RepLevel >= 2 || p.Properties.Count > 0 || p.Homes.Count > 0),
            ("HUSTLE", (p, s) => p.Properties.Count > 0 || p.Log.SkateSessions >= 1),
            ("DOG", (p, s) => p.PlaytimeSeconds >= 1500 || SocialState.Of(p).HasDog),
            ("FLIPS", (p, s) => p.Properties.Count > 0 && p.PlaytimeSeconds >= 1200),
        };

        /// <summary>Another part of the game gates its own app (replaces an existing rule of the same name).</summary>
        public static void Register(string app, Func<PlayerProgress, SlotState, bool> when)
        {
            app = app.ToUpperInvariant();
            for (int i = 0; i < Rules.Count; i++) if (Rules[i].app == app) { Rules[i] = (app, when); return; }
            Rules.Add((app, when));
        }

        public static Func<PlayerProgress, SlotState, bool> RuleFor(string app)
        {
            for (int i = 0; i < Rules.Count; i++) if (Rules[i].app == app) return Rules[i].when;
            return null;
        }

        public static bool HasRule(string app)
        {
            for (int i = 0; i < Rules.Count; i++) if (Rules[i].app == app) return true;
            return false;
        }

        public static bool IsUnlocked(SlotState s, string app, bool allApps) =>
            allApps || app == null || Always.Contains(app) || !HasRule(app) || (s != null && s.Unlocked.Contains(app));

        /// <summary>Played long enough before round 8 that the phone was already full of apps.</summary>
        public const double LegacyEverything = 1800;

        /// <summary>A save that existed before round 8 (or a Swift import), as opposed to a brand-new player.</summary>
        public static bool IsLegacy(PlayerProgress p) =>
            p != null && (p.PlaytimeSeconds > 120 || p.CompletedJobs > 0 || p.ImportedFromSwift || p.Properties.Count > 0);

        /// <summary>First look at a slot: a new player gets the everyday apps; an older save gets every app its progress
        /// shows (and everything after half an hour of play), with no "new app" toasts or intro cards. Returns how many
        /// apps the migration unlocked.</summary>
        public static int Init(PlayerProgress p, SlotState s)
        {
            if (s == null || s.UnlockReady) return 0;
            s.UnlockReady = true;
            if (!IsLegacy(p)) return 0;
            int n = 0;
            bool everything = p.PlaytimeSeconds >= LegacyEverything || p.ImportedFromSwift;
            foreach (var (app, when) in Rules)
            {
                bool ok;
                try { ok = everything || when(p, s); } catch { ok = false; }
                if (!ok || !s.Unlocked.Add(app)) continue;
                s.IntroSeen.Add(app);
                n++;
            }
            return n;
        }

        /// <summary>Unlocks every app whose time has come; adds their names to `newly` (cleared first). No allocation
        /// when nothing changes.</summary>
        public static int Check(PlayerProgress p, SlotState s, List<string> newly)
        {
            newly?.Clear();
            if (p == null || s == null || p.Profile == null) return 0;
            if (!s.UnlockReady) Init(p, s);
            int n = 0;
            for (int i = 0; i < Rules.Count; i++)
            {
                var (app, when) = Rules[i];
                if (s.Unlocked.Contains(app)) continue;
                bool ok;
                try { ok = when(p, s); } catch { ok = false; }
                if (!ok) continue;
                s.Unlocked.Add(app);
                newly?.Add(app);
                n++;
            }
            return n;
        }

        /// <summary>Opening an app some other way (a text's button, the pause menu's Help) unlocks it. True if it was locked.</summary>
        public static bool Grant(SlotState s, string app)
        {
            if (s == null || app == null || Always.Contains(app) || !HasRule(app)) return false;
            return s.Unlocked.Add(app);
        }

        /// <summary>The one-screen intro card's line for an app (English source text; the UI localizes it).</summary>
        public static string Blurb(string app)
        {
            switch (app)
            {
                case "TROPHIES": return "Trophies pay credits when you claim them, and Records keeps your best numbers.";
                case "GALLERY": return "Photos from photo mode live here, inside the game. Nothing goes to your photo library.";
                case "CHALLENGES": return "Three small goals a day and a bigger one each week. Each pays the moment it's done.";
                case "LIFE": return "Your stats, clothes, food and the places around town: the gym, the court, the pier.";
                case "MECHANIC": return "Upgrades for every car you own, repairs, dents and new wheels.";
                case "BUSINESS": return "Your books, your savings and businesses to buy. Their tills fill while you play.";
                case "AURORA": return "Everything there is to find in Port Aurora, and what you've found so far.";
                case "TAXI": return "A cab to any neighbourhood you've already been to.";
                case "NEWS": return "The city's news feed writes up what you've been doing.";
                case "DEALER": return "New cars and free test drives, delivered to your nearest home.";
                case "RIDESHARE": return "Pick up riders around town. Watch the fuel: it comes out of your take-home.";
                case "FRIENDS": return "Your friends, how close you are and the perks each friendship unlocks.";
                case "HOMES": return "Places to live in other neighbourhoods. You wake up at the nearest one.";
                case "HUSTLE": return "Side hustles: the food truck, street soccer, coaching and the skate comp.";
                case "DOG": return "Adopt a dog from the rescue house, and call them over or leave them at home.";
                case "FLIPS": return "Buy a run-down house, renovate it and sell it on. Do the sums first.";
                default: return "A new app on your phone.";
            }
        }
    }

    // MARK: Notification centre (phase 26)

    /// <summary>What a notice is about (the list colours and filters by it).</summary>
    public enum NoticeKind { Text, Trophy, Challenge, Event, Business, NewApp, Other }

    /// <summary>One line in the phone's notification centre (in-game only: the game asks for no system notifications).</summary>
    public sealed class Notice
    {
        public int Id;
        public NoticeKind Kind;
        public string Text = "";
        /// <summary>The phone app a tap opens (`PhoneUI.App` name in capitals), or null.</summary>
        public string App;
        public double At;
        public bool Read;

        public Notice Clone() => (Notice)MemberwiseClone();
    }

    public static class NoticeRules
    {
        /// <summary>Oldest notices drop off past this many.</summary>
        public const int Max = 40;
        /// <summary>The same text again within this many seconds of play is the same notice.</summary>
        public const double Repeat = 5;

        enum Match { Prefix, Contains, Suffix }

        static readonly List<(Match how, string text, NoticeKind kind, string app)> rules = new List<(Match, string, NoticeKind, string)>
        {
            (Match.Prefix, "TEXT from ", NoticeKind.Text, "MESSAGES"),
            (Match.Prefix, "TROPHY: ", NoticeKind.Trophy, "TROPHIES"),
            (Match.Prefix, "NEW DAILY CHALLENGES", NoticeKind.Challenge, "CHALLENGES"),
            (Match.Prefix, "CHALLENGE DONE: ", NoticeKind.Challenge, "CHALLENGES"),
            (Match.Prefix, "WEEKLY DONE: ", NoticeKind.Challenge, "CHALLENGES"),
            (Match.Prefix, "ALL THREE DAILIES DONE", NoticeKind.Challenge, "CHALLENGES"),
            (Match.Contains, "-DAY STREAK", NoticeKind.Challenge, "CHALLENGES"),
            (Match.Prefix, "FLIPS: ", NoticeKind.Business, "FLIPS"),
            (Match.Prefix, "NEW WEEK: ", NoticeKind.Business, "BUSINESS"),
            (Match.Prefix, "TILL FULL: ", NoticeKind.Business, "BUSINESS"),
            (Match.Prefix, "NEW APP: ", NoticeKind.NewApp, null),
            (Match.Contains, "FRIENDSHIP LEVEL", NoticeKind.Other, "FRIENDS"),
            (Match.Prefix, "DISCOVERED: ", NoticeKind.Other, "AURORA"),
            (Match.Contains, " UP: level ", NoticeKind.Other, "LIFE"),
            (Match.Prefix, "MEET REWARD: ", NoticeKind.Event, "LIFE"),
            (Match.Contains, " SORTED  +", NoticeKind.Event, "NEWS"),
        };

        /// <summary>Lets another system (e.g. city events) send its toasts to the notification centre.</summary>
        public static void AddPrefix(string prefix, NoticeKind kind, string app) => rules.Add((Match.Prefix, prefix, kind, app?.ToUpperInvariant()));

        /// <summary>Is this toast (English text, as the game shows it) one for the notification centre?</summary>
        public static bool Classify(string toast, out NoticeKind kind, out string app)
        {
            kind = NoticeKind.Other; app = null;
            if (string.IsNullOrEmpty(toast)) return false;
            for (int i = 0; i < rules.Count; i++)
            {
                var r = rules[i];
                bool hit = r.how == Match.Prefix ? toast.StartsWith(r.text, StringComparison.Ordinal)
                         : r.how == Match.Suffix ? toast.EndsWith(r.text, StringComparison.Ordinal)
                         : toast.IndexOf(r.text, StringComparison.Ordinal) >= 0;
                if (!hit) continue;
                kind = r.kind; app = r.app;
                return true;
            }
            return false;
        }

        /// <summary>Adds a notice (newest last). Returns it, or null for a repeat of the newest within `Repeat` seconds.</summary>
        public static Notice Post(SlotState s, NoticeKind kind, string text, string app, double now)
        {
            if (s == null || string.IsNullOrEmpty(text)) return null;
            if (s.Notices.Count > 0)
            {
                var last = s.Notices[s.Notices.Count - 1];
                if (last.Text == text && now - last.At < Repeat) return null;
            }
            var n = new Notice { Id = ++s.NoticeSerial, Kind = kind, Text = text, App = app, At = now };
            s.Notices.Add(n);
            while (s.Notices.Count > Max) s.Notices.RemoveAt(0);
            return n;
        }

        public static int Unread(SlotState s, string exceptApp = null)
        {
            if (s == null) return 0;
            int n = 0;
            for (int i = 0; i < s.Notices.Count; i++) if (!s.Notices[i].Read && (exceptApp == null || s.Notices[i].App != exceptApp)) n++;
            return n;
        }

        public static int UnreadFor(SlotState s, string app)
        {
            if (s == null || app == null) return 0;
            int n = 0;
            for (int i = 0; i < s.Notices.Count; i++) if (!s.Notices[i].Read && s.Notices[i].App == app) n++;
            return n;
        }

        public static int MarkRead(SlotState s, string app)
        {
            if (s == null || app == null) return 0;
            int n = 0;
            for (int i = 0; i < s.Notices.Count; i++) if (!s.Notices[i].Read && s.Notices[i].App == app) { s.Notices[i].Read = true; n++; }
            return n;
        }

        public static void MarkAllRead(SlotState s)
        {
            if (s == null) return;
            for (int i = 0; i < s.Notices.Count; i++) s.Notices[i].Read = true;
        }

        public static void ClearAll(SlotState s) => s?.Notices.Clear();

        public static Notice Find(SlotState s, int id)
        {
            if (s == null) return null;
            for (int i = 0; i < s.Notices.Count; i++) if (s.Notices[i].Id == id) return s.Notices[i];
            return null;
        }

        public static string KindLabel(NoticeKind k)
        {
            switch (k)
            {
                case NoticeKind.Text: return "Text";
                case NoticeKind.Trophy: return "Trophy";
                case NoticeKind.Challenge: return "Challenge";
                case NoticeKind.Event: return "Event";
                case NoticeKind.Business: return "Business";
                case NoticeKind.NewApp: return "New app";
                default: return "Update";
            }
        }
    }

    // MARK: Controller remapping (phase 27)

    /// <summary>Buttons on a standard game controller (Input System `Gamepad`).</summary>
    public enum PadButton { South, East, West, North, LeftShoulder, RightShoulder, LeftTrigger, RightTrigger, Start, Select, LeftStick, RightStick, DpadUp, DpadDown, DpadLeft, DpadRight }

    /// <summary>What a button can do. Driving and on-foot actions only clash with others of the same context; Pause and
    /// Phone work everywhere; Back works in the menus.</summary>
    public enum PadAction { DriveBrake, DriveBrakeAlt, DriveDrift, DriveExit, DriveRadio, DriveUse, FootRun, FootEnter, FootPunch, FootUse, FootRadio, Pause, Phone, MenuBack,
        // Round 9 (vehicles): appended so saved maps keep their meaning.
        DriveNitro, FlyYawLeft, FlyYawRight, FlyGear, FlyView,
        // Round 9 (movement): jump / vault / climb on foot.
        FootJump }

    public enum PadContext { Driving, OnFoot, Menus, Everywhere, /* round 9 */ Flying }

    public static class PadMapRules
    {
        public static readonly PadAction[] Actions = (PadAction[])Enum.GetValues(typeof(PadAction));
        public static readonly PadButton[] Buttons = (PadButton[])Enum.GetValues(typeof(PadButton));

        public static int[] Defaults()
        {
            var m = new int[Actions.Length];
            foreach (var a in Actions) m[(int)a] = (int)Default(a);
            return m;
        }

        public static PadButton Default(PadAction a)
        {
            switch (a)
            {
                case PadAction.DriveBrake: return PadButton.LeftTrigger;
                case PadAction.DriveBrakeAlt: return PadButton.East;
                case PadAction.DriveDrift: return PadButton.RightTrigger;
                case PadAction.DriveExit: return PadButton.South;
                case PadAction.DriveRadio: return PadButton.North;
                case PadAction.DriveUse: return PadButton.RightShoulder;
                case PadAction.FootRun: return PadButton.RightTrigger;
                case PadAction.FootEnter: return PadButton.South;
                case PadAction.FootPunch: return PadButton.West;
                case PadAction.FootUse: return PadButton.RightShoulder;
                case PadAction.FootRadio: return PadButton.North;
                case PadAction.Pause: return PadButton.Start;
                case PadAction.Phone: return PadButton.Select;
                case PadAction.DriveNitro: return PadButton.West;
                case PadAction.FlyYawLeft: return PadButton.LeftShoulder;
                case PadAction.FlyYawRight: return PadButton.RightShoulder;
                case PadAction.FlyGear: return PadButton.North;
                case PadAction.FlyView: return PadButton.West;
                case PadAction.FootJump: return PadButton.East;
                default: return PadButton.East;
            }
        }

        public static PadContext Context(PadAction a) =>
            a == PadAction.FootJump ? PadContext.OnFoot :   // Round 9 movement
            a == PadAction.DriveNitro ? PadContext.Driving : a > PadAction.DriveNitro ? PadContext.Flying
            : a <= PadAction.DriveUse ? PadContext.Driving : a <= PadAction.FootRadio ? PadContext.OnFoot : a == PadAction.MenuBack ? PadContext.Menus : PadContext.Everywhere;

        public static bool Overlap(PadContext a, PadContext b) => a == b || a == PadContext.Everywhere || b == PadContext.Everywhere;

        /// <summary>Menu and everywhere actions keep off the d-pad and the select button (A / Cross), which the menus use.</summary>
        public static bool Allowed(PadAction a, PadButton b)
        {
            var c = Context(a);
            if (c == PadContext.Driving || c == PadContext.OnFoot || c == PadContext.Flying) return true;
            return b != PadButton.South && b != PadButton.DpadUp && b != PadButton.DpadDown && b != PadButton.DpadLeft && b != PadButton.DpadRight;
        }

        public static PadButton Get(int[] map, PadAction a) => map != null && (int)a < map.Length ? (PadButton)map[(int)a] : Default(a);

        /// <summary>The action `a` clashes with (same button, overlapping contexts), or null.</summary>
        public static PadAction? ClashOf(int[] map, PadAction a)
        {
            var b = Get(map, a);
            foreach (var o in Actions)
                if (o != a && Get(map, o) == b && Overlap(Context(a), Context(o))) return o;
            return null;
        }

        public static int Clashes(int[] map)
        {
            int n = 0;
            foreach (var a in Actions) if (ClashOf(map, a) != null) n++;
            return n / 2 + n % 2;
        }

        public enum AssignResult { Same, Set, Swapped, Clash, NotAllowed }

        /// <summary>Puts `a` on button `b`. If another action in the same context had `b`, it takes `a`'s old button when
        /// it can (Swapped, `other` set); otherwise both stay and the clash is shown (Clash).</summary>
        public static AssignResult Assign(int[] map, PadAction a, PadButton b, out PadAction? other)
        {
            other = null;
            if (map == null || (int)a >= map.Length) return AssignResult.NotAllowed;
            if (!Allowed(a, b)) return AssignResult.NotAllowed;
            var old = Get(map, a);
            if (old == b) return AssignResult.Same;
            map[(int)a] = (int)b;
            var clash = ClashOf(map, a);
            if (clash == null) return AssignResult.Set;
            other = clash;
            if (Allowed(clash.Value, old))
            {
                map[(int)clash.Value] = (int)old;
                if (ClashOf(map, clash.Value) == null) return AssignResult.Swapped;
                map[(int)clash.Value] = (int)b;   // the swap would clash too: leave it and show it
            }
            return AssignResult.Clash;
        }

        public static void Reset(int[] map)
        {
            if (map == null) return;
            foreach (var a in Actions) if ((int)a < map.Length) map[(int)a] = (int)Default(a);
        }

        public static bool IsDefault(int[] map)
        {
            foreach (var a in Actions) if (Get(map, a) != Default(a)) return false;
            return true;
        }

        /// <summary>A map read from disk: right length, known buttons, allowed per action (else that action's default).</summary>
        public static int[] Normalize(int[] map)
        {
            var m = Defaults();
            if (map == null) return m;
            for (int i = 0; i < m.Length && i < map.Length; i++)
                if (map[i] >= 0 && map[i] < Buttons.Length && Allowed(Actions[i], (PadButton)map[i])) m[i] = map[i];
            return m;
        }

        public static string ActionLabel(PadAction a)
        {
            switch (a)
            {
                case PadAction.DriveBrake: return "Brake / reverse";
                case PadAction.DriveBrakeAlt: return "Brake (second button)";
                case PadAction.DriveDrift: return "Drift";
                case PadAction.DriveExit: return "Get out";
                case PadAction.DriveRadio: return "Change station";
                case PadAction.DriveUse: return "Use place (driving)";
                case PadAction.FootRun: return "Run";
                case PadAction.FootEnter: return "Get in";
                case PadAction.FootPunch: return "Punch";
                case PadAction.FootUse: return "Use place";
                case PadAction.FootRadio: return "Change station (on foot)";
                case PadAction.Pause: return "Pause";
                case PadAction.Phone: return "Phone";
                case PadAction.DriveNitro: return "Nitro";
                case PadAction.FlyYawLeft: return "Yaw left (flying)";
                case PadAction.FlyYawRight: return "Yaw right (flying)";
                case PadAction.FlyGear: return "Landing gear";
                case PadAction.FlyView: return "Overlook camera";
                case PadAction.FootJump: return "Jump / vault / climb";
                default: return "Back";
            }
        }

        public static string ContextLabel(PadContext c) =>
            c == PadContext.Driving ? "Driving" : c == PadContext.OnFoot ? "On foot" : c == PadContext.Menus ? "Menus" : c == PadContext.Flying ? "Flying" : "Everywhere";
    }

    // MARK: Haptics categories (phase 28)

    public enum HapticCategory { Crashes, Punches, Ui, Events }
}
