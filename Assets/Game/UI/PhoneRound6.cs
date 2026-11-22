using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 phone pages: Messages (phase 21), the Map's legend, filters and place cards (phase 22), Help (phase 29),
    /// the Radio app's station picker (phase 26), and the home screen's scrolling grid with the unread badge.
    /// </summary>
    public sealed partial class PhoneUI
    {
        // MARK: Home grid and badge

        Image badge;
        Text badgeText;
        int badgeShown = -1;

        RectTransform HomeGrid(RectTransform homeRt)
        {
            var view = Ui.Rect("Apps", homeRt);
            Ui.Stretch(view);
            view.gameObject.AddComponent<RectMask2D>();
            var hit = view.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 30;
            var content = Ui.Rect("Grid", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(164, 150);
            grid.spacing = new Vector2(14, 16);
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 6;
            grid.padding = new RectOffset(0, 0, 4, 4);
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = content;
            sr.viewport = view;
            return content;
        }

        void AddBadge(RectTransform tile)
        {
            var rt = Ui.Rect("Badge", tile);
            Ui.Place(rt, new Vector2(1, 1), new Vector2(-6, -6), new Vector2(44, 44));
            badge = rt.gameObject.AddComponent<Image>();
            badge.sprite = Ui.Circle;
            badge.color = Ui.Danger;
            badge.raycastTarget = false;
            badgeText = Ui.Label(rt, "", 22, Color.white, TextAnchor.MiddleCenter);
            Ui.Stretch(badgeText.rectTransform);
            rt.gameObject.SetActive(false);
        }

        /// <summary>Unread texts shown on the Messages tile (the smoke test reads it).</summary>
        public int BadgeShown => badgeShown;

        void TickRound6(float dt)
        {
            int unread = Inbox.Unread(game.Session.Slot);
            if (unread != badgeShown && badge != null)
            {
                badgeShown = unread;
                badge.gameObject.SetActive(unread > 0);
                badgeText.text = unread > 9 ? "9+" : unread.ToString();
            }
            // A text arriving while the threads list is open shows up straight away.
            if (Current == App.Messages && game.Session.Slot.Arrived.Count != messagesShown) Open(App.Messages);
        }

        // MARK: Messages

        ContactID? openThread;
        int messagesShown;

        /// <summary>The thread open in Messages (null = the list), for the smoke test.</summary>
        public ContactID? OpenThread => openThread;

        public void OpenMessages(ContactID? thread)
        {
            openThread = thread;
            if (Current != App.Messages || !IsOpen) Show(App.Messages); else Open(App.Messages);
        }

        void BuildMessages()
        {
            var slot = game.Session.Slot;
            messagesShown = slot.Arrived.Count;
            if (openThread is ContactID c)
            {
                var contact = Inbox.ContactOf(c);
                Inbox.MarkRead(slot, c);
                var head = Card(Ui.Good);
                Ui.Heading(head, contact.Name, Ui.Good, 32);
                Ui.Body(head, contact.Role, 22);
                Ui.Button(head, "< ALL MESSAGES", Ui.Teal, () => { openThread = null; Open(App.Messages); }, 22, 58);
                foreach (var m in Inbox.Thread(slot, c))
                {
                    var msg = m;
                    var bubble = Card(new Color(0.45f, 1f, 0.6f, 0.6f));
                    Ui.Body(bubble, m.Body, 24, Ui.Cream);
                    if (slot.ArrivedAt.TryGetValue(m.Id, out double at))
                        Ui.Body(bubble, $"{SaveSlots.Playtime(at)} into your game", 18);
                    if (m.HasLink)
                    {
                        var b = Ui.Button(bubble, m.LinkLabel ?? "OPEN", Ui.Gold, () => { var why = game.FollowText(msg); if (why != null) Say(why); }, 24, 64);
                        var why0 = game.TextLinkProblem(msg);
                        if (why0 != null) b.SetLabel((m.LinkLabel ?? "OPEN") + "  ·  " + why0);
                    }
                }
                return;
            }
            var top = Card(Ui.Good);
            int unread = Inbox.Unread(slot);
            Ui.Heading(top, unread > 0 ? $"Messages  ·  {unread} unread" : "Messages", Ui.Good, 32);
            Ui.Body(top, "People around Port Aurora text you work, tips and news. Buttons in a text start the job or open the app.", 21);
            var order = Inbox.ThreadOrder(slot);
            if (order.Count == 0) { Ui.Body(pageContent, "No messages yet. Make your player and drive around: people will be in touch.", 24, Ui.Cream); return; }
            foreach (var id in order)
            {
                var contactId = id;
                var contact = Inbox.ContactOf(id);
                var thread = Inbox.Thread(slot, id);
                int n = Inbox.UnreadFrom(slot, id);
                var card = Card(n > 0 ? Ui.Good : Ui.Dim);
                var row = Ui.Row(card, 70, 12);
                var l = Ui.Label(row.transform, $"{contact.Name}{(n > 0 ? $"  <color=#73FF99>({n} new)</color>" : "")}\n<size=19><color=#FFFFFF99>{contact.Role}</color></size>", 26, Ui.Cream);
                Ui.Size(l, -1, -1, 1);
                var open = Ui.Button(row.transform, "OPEN", Ui.Good, () => { openThread = contactId; Open(App.Messages); }, 22, 60);
                Ui.Size(open.Rt, -1, 170, 0);
                var last = thread[thread.Count - 1].Body;
                Ui.Body(card, last.Length > 110 ? last.Substring(0, 107) + "..." : last, 21);
            }
        }

        // MARK: Map: legend, filters, a tapped place

        Text placeName, placeDetail;
        NeonButton placeGps;
        RectTransform placeCard;
        readonly List<(PlaceKind kind, NeonButton button)> filterButtons = new List<(PlaceKind, NeonButton)>();
        int selectedPlace = -1;

        /// <summary>The place card shown (the smoke test reads it); null = none.</summary>
        public string PlaceShown => placeCard != null && placeCard.gameObject.activeSelf ? placeName.text : null;

        void BuildMapPanel(RectTransform legend)
        {
            legend.anchorMin = new Vector2(1, 0); legend.anchorMax = new Vector2(1, 1); legend.pivot = new Vector2(1, 0.5f);
            legend.sizeDelta = new Vector2(520, 0); legend.anchoredPosition = new Vector2(-6, 0);
            var list = Ui.Scroll(legend, 8, 4);
            Ui.Heading(list, "Port Aurora", Ui.Teal, 32);

            // A tapped place: name, what it is, SET GPS.
            var pc = Ui.Panel(list, "Place", Ui.Card, Ui.Gold);
            placeCard = pc.rectTransform;
            Ui.Column(placeCard, 4, 14);
            placeName = Ui.Heading(placeCard, "", Ui.Gold, 26);
            placeDetail = Ui.Body(placeCard, "", 20);
            placeGps = Ui.Button(placeCard, "SET GPS", Ui.Gold, () =>
            {
                var places = game.Places;
                if (selectedPlace < 0 || selectedPlace >= places.Count) return;
                var pl = places[selectedPlace];
                game.SetWaypoint(pl.At);
                Say($"GPS set: {pl.Name}. Follow the blue line.");
            }, 22, 56);
            placeCard.gameObject.SetActive(false);

            Ui.Body(list, "Tap an icon for its name. Tap the map anywhere else to drop a waypoint.", 19);
            // Filters: one toggle per kind of place.
            Ui.Heading(list, "Show on the map", Ui.Magenta, 24);
            var gridRt = Ui.Rect("Filters", list);
            var grid = gridRt.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(240, 52); grid.spacing = new Vector2(8, 8);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 2;
            Ui.Size(gridRt.gameObject.AddComponent<LayoutElement>(), Mathf.Ceil(MapPlaces.Kinds.Length / 2f) * 60);
            filterButtons.Clear();
            foreach (var k in MapPlaces.Kinds)
            {
                var kind = k;
                var b = new NeonButton(gridRt, MapPlaces.Label(k), MapView.ColourOf(k), () => ToggleFilter(kind), 20);
                b.Text.alignment = TextAnchor.MiddleLeft;
                Ui.Stretch(b.Text.rectTransform, 54, 8, 0, 0);
                var icon = Icons.Add(b.Rt, MapView.IconOf(k), MapView.ColourOf(k), 34);
                Ui.Place(icon.rectTransform, new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(34, 34));
                filterButtons.Add((k, b));
            }
            var row = Ui.Row(list, 56, 8);
            Ui.Size(Ui.Button(row.transform, "SHOW ALL", Ui.Teal, () => SetFilters(MapPlaces.AllFilters), 20, 52).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, "HIDE ALL", Ui.Dim, () => SetFilters(0), 20, 52).Rt, -1, -1, 1);
            PaintFilters();

            Ui.Heading(list, "Legend", Ui.Magenta, 24);
            LegendRow(list, Icons.Kind.Player, Ui.Cream, "You");
            LegendRow(list, Icons.Kind.Diamond, Ui.MarkerTarget, "Where the job wants you");
            LegendRow(list, Icons.Kind.Diamond, new Color(0.35f, 0.85f, 1f), "Your waypoint and GPS route");
            LegendRow(list, Icons.Kind.House, Ui.MarkerHome, "The Safehouse and your homes");
            LegendRow(list, Icons.Kind.Dot, Ui.MarkerDanger, "Harbor Patrol (flashing: chasing you)");
            LegendRow(list, Icons.Kind.Dot, new Color(1f, 0.55f, 0.2f), "Search cone: a unit sweeping for you");
            foreach (var k in MapPlaces.Kinds) LegendRow(list, MapView.IconOf(k), MapView.ColourOf(k), MapPlaces.Label(k));
            Ui.Button(list, "CLEAR WAYPOINT", new Color(0.35f, 0.85f, 1f), () => { game.ClearWaypoint(); Say("Waypoint cleared."); }, 22, 54);

            bigMap.PlaceTapped += ShowPlace;
        }

        void ShowPlace(int i)
        {
            var places = game.Places;
            if (i < 0 || i >= places.Count || placeCard == null) return;
            selectedPlace = i;
            var p = places[i];
            placeCard.gameObject.SetActive(true);
            placeName.text = p.Name;
            placeName.color = MapView.ColourOf(p.Kind);
            placeDetail.text = $"{MapPlaces.Label(p.Kind)}  ·  {game.City.District.NeighborhoodName(p.At) ?? "Port Aurora"}" + (p.Detail != null ? "\n" + p.Detail : "");
            Ui.Clicked?.Invoke();
        }

        void ToggleFilter(PlaceKind k) => SetFilters(MapPlaces.Toggle(game.Session.Ux.MapFilters, k));

        public void SetFilters(int filters)
        {
            game.Session.ChangeUx(u => u.MapFilters = filters);
            bigMap?.SetPlaces(game.Places, game.Session.Ux.MapFilters);
            game.Hud.Minimap.SetPlaces(game.Places, game.Session.Ux.MapFilters);
            PaintFilters();
        }

        void PaintFilters()
        {
            int f = game.Session.Ux.MapFilters;
            foreach (var (kind, b) in filterButtons) b.SetColour(MapPlaces.Shown(f, kind) ? MapView.ColourOf(kind) : new Color(0.45f, 0.43f, 0.5f));
        }

        /// <summary>For the smoke test: tap a place icon / a filter toggle the way a finger would.</summary>
        public void ScriptTapPlace(int i) => ShowPlace(i);
        public void ScriptToggleFilter(PlaceKind k) => ToggleFilter(k);
        public void ScriptSetGps() => placeGps?.Click();

        // MARK: Radio: station picker

        void StationPicker(Transform parent)
        {
            var names = new string[AuroraFM.Stations.Count];
            for (int i = 0; i < names.Length; i++)
            {
                var n = AuroraFM.Stations[i].Name;
                int sp = n.IndexOf(' ', n.IndexOf(' ') + 1);
                names[i] = (sp > 0 ? n.Substring(0, sp) : n).ToUpperInvariant();
            }
            Ui.Choice(parent, "Station", names, game.Audio.RadioOn ? game.Audio.Station : -1, i => { game.TuneStation(i); Open(App.Radio); }, Ui.Teal);
        }

        // MARK: Help

        string helpQuery = "", helpSection;
        RectTransform helpResults;
        InputField helpInput;

        /// <summary>Topics listed last (the smoke test reads it).</summary>
        public int HelpShown { get; private set; }

        void BuildHelp()
        {
            var top = Card(new Color(1f, 0.95f, 0.6f));
            Ui.Heading(top, "Help", new Color(1f, 0.95f, 0.6f), 32);
            Ui.Body(top, "How everything works. Search, or pick a topic. Also on the pause menu.", 21);
            helpInput = SearchBox(top, helpQuery, q => { helpQuery = q ?? ""; FillHelp(); });
            var chipsRt = Ui.Rect("Sections", pageContent);
            var grid = chipsRt.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(250, 54); grid.spacing = new Vector2(10, 10);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 4;
            int chips = HelpHub.Sections.Length + 1;
            Ui.Size(chipsRt.gameObject.AddComponent<LayoutElement>(), Mathf.Ceil(chips / 4f) * 64);
            new NeonButton(chipsRt, "ALL", helpSection == null ? Ui.Gold : Ui.Dim, () => { helpSection = null; Open(App.Help); }, 20);
            foreach (var sec in HelpHub.Sections)
            {
                var section = sec;
                new NeonButton(chipsRt, sec.ToUpperInvariant(), helpSection == sec ? Ui.Gold : Ui.Dim, () => { helpSection = section; Open(App.Help); }, 20);
            }
            var res = Ui.Rect("Results", pageContent);
            Ui.Column(res, 12);
            helpResults = res;
            FillHelp();
        }

        void FillHelp()
        {
            if (helpResults == null) return;
            Ui.Clear(helpResults);
            var found = HelpHub.Search(helpQuery, helpSection);
            HelpShown = found.Count;
            if (found.Count == 0) { Ui.Body(helpResults, Loc.F("Nothing found for \"{0}\". Try another word.", helpQuery), 22, Ui.Cream); return; }
            string section = null;
            foreach (var t in found)
            {
                if (t.Section != section) { section = t.Section; Ui.Heading(helpResults, section, Ui.Magenta, 28); }
                var c = Ui.Panel(helpResults, "Topic", Ui.Card, new Color(1f, 0.95f, 0.6f, 0.6f));
                Ui.Column(c.rectTransform, 6, 16);
                Ui.Heading(c.rectTransform, t.Title, Ui.Cream, 26);
                Ui.Body(c.rectTransform, t.Body, 22);
            }
        }

        /// <summary>For the smoke test: type into the Help search.</summary>
        public void ScriptHelpSearch(string q)
        {
            if (helpInput != null) helpInput.text = q; else { helpQuery = q; FillHelp(); }
        }

        /// <summary>A one-line text field (the iOS keyboard opens on tap; nothing is sent anywhere).</summary>
        static InputField SearchBox(Transform parent, string value, Action<string> changed)
        {
            var bg = Ui.Panel(parent, "Search", new Color(1, 1, 1, 0.08f), Ui.Teal);
            Ui.Size(bg, 66);
            var text = Ui.Label(bg.rectTransform, "", 26, Ui.Cream, TextAnchor.MiddleLeft, false);
            Ui.Stretch(text.rectTransform, 22, 22, 4, 4);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var hint = Ui.Label(bg.rectTransform, "Search help (e.g. heat, garage, controller)", 24, Ui.Dim, TextAnchor.MiddleLeft, false);
            Ui.Stretch(hint.rectTransform, 22, 22, 4, 4);
            hint.fontStyle = FontStyle.Italic;
            var input = bg.gameObject.AddComponent<InputField>();
            input.textComponent = text;
            input.placeholder = hint;
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 40;
            input.targetGraphic = bg;
            input.SetTextWithoutNotify(value ?? "");
            input.onValueChanged.AddListener(q => changed?.Invoke(q));
            return input;
        }
    }
}
