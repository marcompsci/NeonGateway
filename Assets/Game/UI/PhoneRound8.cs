using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 phone (phases 25-26): the home screen shows only the apps this player has (AppUnlocks; Settings › Phone ›
    /// Show all apps shows every one), a badge on each tile for its unread notices, a one-screen intro card the first
    /// time an unlocked app opens, and the notification centre: the bell in the phone's top bar (or a swipe down on the
    /// bar) lists the latest notices, newest first; a tap opens the app it's about; CLEAR ALL empties it. All in-game:
    /// the game asks the system for no notifications. Badge counts are re-checked four times a second without allocating.
    /// </summary>
    public sealed partial class PhoneUI
    {
        sealed class Tile
        {
            public string Key;
            public App App;
            public GameObject Go;
            public GameObject Badge;
            public Text BadgeText;
            public int Shown = -1;
        }

        readonly List<Tile> tileList = new List<Tile>();
        RectTransform noticesRt, noticeList, introRt;
        Text introTitle, introBody, bellCount;
        Image introIcon;
        GameObject bellBadge;
        NeonButton bell;
        int bellShown = -1, tilesUnlocked = -1;
        bool tilesAll;
        SlotState tilesSlot;
        float badgeClock;

        /// <summary>An app's key for the unlock rules and notices: its enum name in capitals (Settings is "HOME").</summary>
        public static string KeyOf(App app) => app.ToString().ToUpperInvariant();

        /// <summary>The name on an app's tile (English; Loc translates it), for a key like "TROPHIES".</summary>
        public static string DisplayName(string key)
        {
            foreach (var a in Apps) if (KeyOf(a.app) == key) return a.name;
            return key;
        }

        public static bool TryApp(string key, out App app)
        {
            app = App.Home;
            if (string.IsNullOrEmpty(key)) return false;
            foreach (var a in Apps) if (KeyOf(a.app) == key) { app = a.app; return true; }
            return Enum.TryParse(key, true, out app);
        }

        void RegisterTile(App app, string name, RectTransform tile)
        {
            var t = new Tile { Key = KeyOf(app), App = app, Go = tile.gameObject };
            if (app != App.Messages)
            {
                var rt = Ui.Rect("NoticeBadge", tile);
                Ui.Place(rt, new Vector2(1, 1), new Vector2(-6, -6), new Vector2(44, 44));
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = Ui.Circle; img.color = Ui.Gold; img.raycastTarget = false;
                t.BadgeText = Ui.Label(rt, "", 22, Ui.Ink, TextAnchor.MiddleCenter);
                Ui.Stretch(t.BadgeText.rectTransform);
                t.Badge = rt.gameObject;
                t.Badge.SetActive(false);
            }
            tileList.Add(t);
        }

        void BuildRound8(RectTransform screen, RectTransform bar)
        {
            // The bell sits between the clock and the X; the clock moves left to make room.
            Ui.Stretch(clock.rectTransform, 0, 240, 0, 0);
            bell = Ui.Button(bar, "", Ui.Gold, ShowNotices, 26);
            Ui.Place(bell.Rt, new Vector2(1, 0.5f), new Vector2(-128, 0), new Vector2(96, 62));
            var icon = Icons.Add(bell.Rt, Icons.Kind.Bell, Ui.Gold, 36);
            Ui.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34, 34));
            var badgeRt = Ui.Rect("Count", bell.Rt);
            Ui.Place(badgeRt, new Vector2(1, 1), new Vector2(10, 10), new Vector2(34, 34));
            var bi = badgeRt.gameObject.AddComponent<Image>();
            bi.sprite = Ui.Circle; bi.color = Ui.Danger; bi.raycastTarget = false;
            bellCount = Ui.Label(badgeRt, "", 19, Color.white, TextAnchor.MiddleCenter);
            Ui.Stretch(bellCount.rectTransform);
            bellBadge = badgeRt.gameObject;
            bellBadge.SetActive(false);

            // Swipe down on the top bar opens the notification centre too.
            var hit = bar.gameObject.GetComponent<Image>();
            if (hit == null) { hit = bar.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0.001f); }
            bar.gameObject.AddComponent<SwipeDown>().Swiped += ShowNotices;

            // The notification centre: a sheet over the page.
            var sheet = Ui.Panel(screen, "Notices", new Color(0.05f, 0.04f, 0.11f, 0.99f), Ui.Gold);
            noticesRt = sheet.rectTransform;
            Ui.Stretch(noticesRt, 26, 26, 96, 20);
            var head = Ui.Rect("Head", noticesRt);
            head.anchorMin = new Vector2(0, 1); head.anchorMax = new Vector2(1, 1); head.pivot = new Vector2(0.5f, 1);
            head.sizeDelta = new Vector2(-36, 70); head.anchoredPosition = new Vector2(0, -12);
            var h = Ui.Label(head, "NOTIFICATIONS", 32, Ui.Gold);
            Ui.Stretch(h.rectTransform, 0, 470, 0, 0);
            var clear = Ui.Button(head, "CLEAR ALL", Ui.Sunset, ClearNotices, 22);
            Ui.Place(clear.Rt, new Vector2(1, 0.5f), new Vector2(-220, 0), new Vector2(230, 60));
            var close = Ui.Button(head, "CLOSE", Ui.Teal, HideNotices, 22);
            Ui.Place(close.Rt, new Vector2(1, 0.5f), new Vector2(0, 0), new Vector2(200, 60));
            var body = Ui.Rect("Body", noticesRt);
            Ui.Stretch(body, 18, 18, 92, 14);
            noticeList = Ui.Scroll(body, 10, 4);
            noticesRt.gameObject.SetActive(false);

            // The intro card for a newly unlocked app.
            var dim = Ui.Rect("Intro", screen);
            Ui.Stretch(dim, 0, 0, 84, 0);
            var di = dim.gameObject.AddComponent<Image>();
            di.color = new Color(0.02f, 0.01f, 0.05f, 0.85f);
            introRt = dim;
            var card = Ui.Panel(dim, "Card", Ui.Ink, Ui.Gold);
            Ui.Place(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 400));
            introIcon = Icons.Add(card.rectTransform, Icons.Kind.Star, Ui.Gold, 80);
            Ui.Place(introIcon.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(80, 80));
            introTitle = Ui.Label(card.rectTransform, "", 38, Ui.Gold, TextAnchor.UpperCenter);
            Ui.Place(introTitle.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -118), new Vector2(760, 52));
            introBody = Ui.Label(card.rectTransform, "", 26, Ui.Cream, TextAnchor.UpperCenter, false);
            Ui.Place(introBody.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -180), new Vector2(740, 110));
            var ok = Ui.Button(card.rectTransform, "GOT IT", Ui.Gold, DismissIntro, 28);
            Ui.Place(ok.Rt, new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(300, 74));
            introRt.gameObject.SetActive(false);
        }

        // MARK: Tiles

        /// <summary>Shows the tiles this player has (and hides the rest). Cheap when nothing changed.</summary>
        public void RefreshTiles(bool force = false)
        {
            var s = game.Session.Slot;
            bool all = game.Session.Ux.AllApps;
            int n = s.Unlocked.Count;
            if (!force && n == tilesUnlocked && all == tilesAll && ReferenceEquals(s, tilesSlot)) return;
            tilesUnlocked = n; tilesAll = all; tilesSlot = s;
            for (int i = 0; i < tileList.Count; i++)
            {
                var t = tileList[i];
                bool on = AppUnlocks.IsUnlocked(s, t.Key, all);
                if (t.Go.activeSelf != on) t.Go.SetActive(on);
            }
        }

        /// <summary>Is an app's tile on the home screen now (smoke test)?</summary>
        public bool TileShown(App app)
        {
            var key = KeyOf(app);
            foreach (var t in tileList) if (t.Key == key) return t.Go.activeSelf;
            return false;
        }

        public int TilesShown
        {
            get { int n = 0; foreach (var t in tileList) if (t.Go.activeSelf) n++; return n; }
        }

        void Tick8(float dt)
        {
            badgeClock -= dt;
            if (badgeClock > 0) return;
            badgeClock = 0.25f;
            var s = game.Session.Slot;
            RefreshTiles();
            for (int i = 0; i < tileList.Count; i++)
            {
                var t = tileList[i];
                if (t.Badge == null) continue;
                int n = NoticeRules.UnreadFor(s, t.Key);
                if (n == t.Shown) continue;
                t.Shown = n;
                t.Badge.SetActive(n > 0);
                t.BadgeText.text = n > 9 ? "9+" : n.ToString();
            }
            int all = NoticeRules.Unread(s);
            if (all != bellShown)
            {
                bellShown = all;
                bellBadge.SetActive(all > 0);
                bellCount.text = all > 9 ? "9+" : all.ToString();
            }
        }

        /// <summary>Unread notices on the bell (smoke test).</summary>
        public int BellShown => bellShown;

        // MARK: Opening an app

        /// <summary>From Open: an app opened by a text's button or the pause menu is unlocked by that; its notices are
        /// read; the first visit to an unlocked app shows its intro card.</summary>
        void BeforeOpen8(App app)
        {
            if (noticesRt != null) noticesRt.gameObject.SetActive(false);
            if (introRt != null) introRt.gameObject.SetActive(false);
            if (app == App.Home) { RefreshTiles(); return; }
            var s = game.Session.Slot;
            var key = KeyOf(app);
            if (AppUnlocks.Grant(s, key)) RefreshTiles();
            if (app != App.Messages) NoticeRules.MarkRead(s, key);
            if (IntroCards && AppUnlocks.HasRule(key) && !s.IntroSeen.Contains(key)) ShowIntro(app, key);
        }

        /// <summary>Intro cards are skipped in batch mode (the Editor's screenshot and smoke runs open apps directly and
        /// shouldn't capture a card over the page); the round-8 smoke test switches them on for its own check.</summary>
        public static bool? IntroCardsOverride;
        static bool IntroCards => IntroCardsOverride ?? !Application.isBatchMode;

        /// <summary>The app whose intro card is up (smoke test), or null.</summary>
        public string IntroShown => introRt != null && introRt.gameObject.activeSelf ? introKey : null;
        string introKey;

        void ShowIntro(App app, string key)
        {
            game.Session.Slot.IntroSeen.Add(key);   // once, even if the phone is closed on it
            introKey = key;
            Icons.Kind kind = Icons.Kind.Star;
            Color colour = Ui.Gold;
            foreach (var a in Apps) if (a.app == app) { kind = a.icon; colour = a.colour; break; }
            introIcon.sprite = Icons.Get(kind);
            introIcon.color = colour;
            introTitle.text = Loc.F("NEW APP: {0}", Loc.T(DisplayName(key)));
            introTitle.color = colour;
            introBody.text = Loc.T(AppUnlocks.Blurb(key));
            introRt.SetAsLastSibling();
            introRt.gameObject.SetActive(true);
        }

        void DismissIntro()
        {
            if (introRt != null) introRt.gameObject.SetActive(false);
            introKey = null;
        }

        public void ScriptDismissIntro() => DismissIntro();

        // MARK: Notification centre

        public bool NoticesOpen => noticesRt != null && noticesRt.gameObject.activeSelf;
        /// <summary>Rows listed when the centre last opened (smoke test).</summary>
        public int NoticesShown { get; private set; }
        readonly List<int> shownIds = new List<int>();

        public void ShowNotices()
        {
            if (noticesRt == null) return;
            if (!IsOpen) Show(Current);
            DismissIntro();
            var s = game.Session.Slot;
            Ui.Clear(noticeList);
            noticeList.anchoredPosition = Vector2.zero;
            shownIds.Clear();
            NoticesShown = 0;
            if (s.Notices.Count == 0)
                Ui.Body(noticeList, "Nothing new. Texts, trophies, challenges, city events and full tills show up here.", 24, Ui.Cream);
            for (int i = s.Notices.Count - 1; i >= 0; i--)
            {
                var n = s.Notices[i];
                int id = n.Id;
                var colour = ColourOf(n.Kind);
                var row = Ui.Panel(noticeList, "Notice", n.Read ? Ui.Card : new Color(colour.r * 0.2f, colour.g * 0.2f, colour.b * 0.2f, 0.98f), n.Read ? (Color?)null : colour);
                Ui.Size(row, 92);
                var label = Ui.Label(row.rectTransform, $"<size=19><color=#{ColorUtility.ToHtmlStringRGB(colour)}>{Loc.T(NoticeRules.KindLabel(n.Kind)).ToUpperInvariant()}</color>  <color=#FFFFFF88>{Ago(game.Session.Now - n.At)}</color></size>\n{Loc.Toast(n.Text)}", 23, Ui.Cream, TextAnchor.MiddleLeft, false);
                Ui.Stretch(label.rectTransform, 22, n.App != null ? 200 : 22, 6, 6);
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                label.verticalOverflow = VerticalWrapMode.Truncate;
                if (n.App != null)
                {
                    var open = Ui.Button(row.rectTransform, "OPEN", colour, () => OpenNotice(id), 20);
                    Ui.Place(open.Rt, new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(170, 58));
                }
                var b = row.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() => { Ui.Clicked?.Invoke(); OpenNotice(id); });
                row.gameObject.AddComponent<PressScale>();
                shownIds.Add(id);
                NoticesShown++;
            }
            // Looking at the list reads it (the rows above keep their "new" colour until it's next opened).
            NoticeRules.MarkAllRead(s);
            noticesRt.SetAsLastSibling();
            noticesRt.gameObject.SetActive(true);
            Opened?.Invoke();
        }

        void HideNotices()
        {
            if (noticesRt != null) noticesRt.gameObject.SetActive(false);
        }

        void ClearNotices()
        {
            NoticeRules.ClearAll(game.Session.Slot);
            Say(Loc.T("Notifications cleared."));
            ShowNotices();
        }

        /// <summary>A tapped notice: opens the app it's about (or just closes the list).</summary>
        void OpenNotice(int id)
        {
            var s = game.Session.Slot;
            var n = NoticeRules.Find(s, id);
            HideNotices();
            if (n == null) return;
            n.Read = true;
            if (n.App != null && TryApp(n.App, out var app))
            {
                if (app == App.Home && n.App == "HOME") { game.OpenSettings(); return; }
                if (app == App.Messages && n.Kind == NoticeKind.Text) openThread = null;
                Open(app);
            }
        }

        /// <summary>For the smoke test: open the centre, tap the newest notice, clear everything.</summary>
        public void ScriptOpenNotices() => ShowNotices();
        public void ScriptTapNotice(int row) { if (row >= 0 && row < shownIds.Count) OpenNotice(shownIds[row]); }
        public bool ScriptTapNoticeFor(string app)
        {
            var s = game.Session.Slot;
            foreach (var id in shownIds) { var n = NoticeRules.Find(s, id); if (n != null && n.App == app) { OpenNotice(id); return true; } }
            return false;
        }
        public void ScriptClearNotices() => ClearNotices();

        static Color ColourOf(NoticeKind k)
        {
            switch (k)
            {
                case NoticeKind.Text: return Ui.Good;
                case NoticeKind.Trophy: return Ui.Gold;
                case NoticeKind.Challenge: return Ui.Sunset;
                case NoticeKind.Event: return Ui.Magenta;
                case NoticeKind.Business: return Ui.Teal;
                case NoticeKind.NewApp: return Ui.Violet;
                default: return Ui.Cream;
            }
        }

        static string Ago(double seconds)
        {
            if (seconds < 60) return Loc.T("just now");
            int m = (int)(seconds / 60);
            return m < 60 ? Loc.F("{0} min ago", m) : Loc.F("{0} h ago", m / 60);
        }
    }

    /// <summary>A downward swipe on a bar (the phone's top bar opens the notification centre).</summary>
    public sealed class SwipeDown : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public event Action Swiped;
        float pulled;
        bool fired;
        public void OnBeginDrag(PointerEventData e) { pulled = 0; fired = false; }
        public void OnDrag(PointerEventData e)
        {
            pulled += e.delta.y;
            if (!fired && pulled < -60f) { fired = true; Swiped?.Invoke(); }
        }
        public void OnEndDrag(PointerEventData e) { pulled = 0; }
    }
}
