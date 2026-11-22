using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 panels (phases 9-16): the "use this place" prompt, the room sheet (home: wardrobe, bed, TV, save; the
    /// clothing store; the barber), the food menu, the beach gym's rhythm workout, the half-court's shot meter, the
    /// pier's cast-hook-reel, the car meet's score card, the fade into rooms and the street-event ping on the minimap.
    /// The sheet sits on the right so the player stays in view. Live widgets update without allocating unless their
    /// text changes.
    /// </summary>
    public sealed class LifeSimPanels
    {
        public enum Sheet { None, Room, Food, Gym, Court, Fishing, Meet }

        readonly Bootstrap game;
        readonly RectTransform root, sheet, content;
        readonly Text title, message;
        readonly NeonButton promptButton, closeButton;
        readonly GameObject padBadge;
        readonly Text padHint;
        readonly Image fade, ping;
        public Sheet Open { get; private set; }
        public bool IsOpen => Open != Sheet.None;
        public string PromptShown { get; private set; }
        public bool PingShown => ping.gameObject.activeSelf;
        public string LastMessage => message.text;

        // Room state.
        InteriorKind roomKind;
        string roomView;
        Outfit draft;
        int storeSlot, storeItem, storeColour, hairStyle, hairColour, beard;
        Text quote;
        // Live widgets.
        readonly List<Image> beatDots = new List<Image>(Workout.Beats);
        Text liveText;
        NeonButton liveButton;
        RectTransform meterMarker, meterGreen, meterTrack;
        int shownJudged = -1, shownTaken = -1, shownHits = -1;
        FishingSession.Stage shownStage = (FishingSession.Stage)(-1);
        int foodVendor, meetSlot;
        float autoClose;

        public LifeSimPanels(RectTransform parent, Bootstrap game)
        {
            this.game = game;
            root = Ui.Rect("LifeSim", parent);
            Ui.Stretch(root);

            var promptRt = Ui.Rect("Prompt", root);
            Ui.Place(promptRt, new Vector2(0.5f, 0), new Vector2(0, 190), new Vector2(520, 84));
            promptButton = Ui.Button(promptRt, "", Ui.Teal, () => game.UseLifePrompt(), 28, 84);
            Ui.Stretch(promptButton.Rt);
            // Round 7: with a controller in use, a button badge on the prompt (RB / R1) says how to use it.
            var badge = Ui.Panel(promptRt, "PadBadge", Ui.Ink, Ui.Gold, false);
            Ui.Place(badge.rectTransform, new Vector2(0, 0.5f), new Vector2(-4, 0), new Vector2(76, 56));
            badge.rectTransform.pivot = new Vector2(1, 0.5f);
            padHint = Ui.Label(badge.rectTransform, "RB", 26, Ui.Gold, TextAnchor.MiddleCenter);
            Ui.Stretch(padHint.rectTransform);
            padHint.raycastTarget = false;
            padBadge = badge.gameObject;
            padBadge.SetActive(false);
            promptRt.gameObject.SetActive(false);

            var body = Ui.Panel(root, "Sheet", new Color(0.03f, 0.025f, 0.07f, 0.94f), Ui.Teal);
            sheet = body.rectTransform;
            Ui.Place(sheet, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(720, 700));
            var bar = Ui.Rect("Bar", sheet);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1);
            bar.sizeDelta = new Vector2(0, 76); bar.anchoredPosition = Vector2.zero;
            title = Ui.Label(bar, "", 32, Ui.Cream, TextAnchor.MiddleLeft);
            Ui.Stretch(title.rectTransform, 24, 170, 0, 0);
            closeButton = Ui.Button(bar, "DONE", Ui.Magenta, Close, 24, 60);
            Ui.Place(closeButton.Rt, new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(150, 58));
            var page = Ui.Rect("Page", sheet);
            Ui.Stretch(page, 18, 18, 80, 64);
            content = Ui.Scroll(page, 12, 4);
            message = Ui.Label(sheet, "", 22, Ui.Sunset, TextAnchor.MiddleCenter, false);
            message.rectTransform.anchorMin = new Vector2(0, 0); message.rectTransform.anchorMax = new Vector2(1, 0);
            message.rectTransform.pivot = new Vector2(0.5f, 0);
            message.rectTransform.sizeDelta = new Vector2(-30, 58);
            message.rectTransform.anchoredPosition = new Vector2(0, 4);
            sheet.gameObject.SetActive(false);

            var fadeRt = Ui.Rect("Fade", root);
            Ui.Stretch(fadeRt, -400, -400, -400, -400);
            fade = fadeRt.gameObject.AddComponent<Image>();
            fade.color = new Color(0, 0, 0, 0);
            fade.raycastTarget = false;
            fadeRt.gameObject.SetActive(false);

            var pingRt = Ui.Rect("EventPing", game.Hud.Minimap.Rt);
            pingRt.sizeDelta = new Vector2(22, 22);
            ping = pingRt.gameObject.AddComponent<Image>();
            ping.sprite = Icons.Get(Icons.Kind.Diamond);
            ping.color = new Color(0.3f, 0.95f, 0.9f);
            ping.raycastTarget = false;
            pingRt.gameObject.SetActive(false);
        }

        void Say(string s) => message.text = s ?? "";

        // MARK: Prompt, fade, ping

        public void ShowPrompt(string label)
        {
            bool on = label != null && !IsOpen && !game.Indoors && !game.Phone.IsOpen && !game.Pause.IsOpen;
            var go = promptButton.Rt.parent.gameObject;
            if (go.activeSelf != on) go.SetActive(on);
            if (on && !ReferenceEquals(label, PromptShown)) promptButton.SetLabel(label);
            PromptShown = on ? label : null;
            bool pad = on && game.Pad != null && game.Pad.Active;
            if (padBadge.activeSelf != pad) padBadge.SetActive(pad);
            if (pad && !ReferenceEquals(padHint.text, game.Pad.UseLabel)) padHint.text = game.Pad.UseLabel;
            if (on) root.SetAsLastSibling();
        }

        public void Fade(float a)
        {
            bool on = a > 0.001f;
            if (fade.gameObject.activeSelf != on) fade.gameObject.SetActive(on);
            if (on) { fade.color = new Color(0, 0, 0, a); fade.transform.SetAsLastSibling(); root.SetAsLastSibling(); }
        }

        /// <summary>The street event's marker on the minimap (same maths as the minimap's own markers).</summary>
        public void Ping(Vec2? at, Vec2 player, float cameraYaw)
        {
            bool on = at != null;
            if (ping.gameObject.activeSelf != on) ping.gameObject.SetActive(on);
            if (!on) return;
            var map = game.Hud.Minimap.Rt;
            float radius = map.rect.width * 0.5f;
            float scale = radius / 1100f;
            float rad = cameraYaw * Mathf.Deg2Rad, cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            float dx = (float)(at.Value.X - player.X) * scale, dy = (float)(at.Value.Y - player.Y) * scale;
            var v = new Vector2(dx * cos - dy * sin, dx * sin + dy * cos);
            float r = radius - 14;
            if (v.sqrMagnitude > r * r) v = v.normalized * r;
            ping.rectTransform.anchoredPosition = v;
            ping.rectTransform.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(Time.unscaledTime * 6f));
        }

        // MARK: Sheets

        RectTransform Begin(Sheet kind, string heading, Color rim)
        {
            Open = kind;
            sheet.gameObject.SetActive(true);
            root.SetAsLastSibling();
            title.text = heading;
            title.color = rim;
            Ui.Clear(content);
            content.anchoredPosition = Vector2.zero;
            beatDots.Clear();
            liveText = null; liveButton = null; meterMarker = meterGreen = meterTrack = null; quote = null;
            shownJudged = shownTaken = shownHits = -1;
            shownStage = (FishingSession.Stage)(-1);
            autoClose = 0;
            ShowPrompt(null);
            return content;
        }

        RectTransform Card(Color rim)
        {
            var c = Ui.Panel(content, "Card", Ui.Card, rim);
            Ui.Column(c.rectTransform, 8, 16);
            return c.rectTransform;
        }

        /// <summary>DONE: leaves a room, or closes a street activity (filing a round in progress).</summary>
        public void Close()
        {
            if (Open == Sheet.Room) { game.LeaveRoom(); return; }
            if (Open == Sheet.Court && game.CurrentCourt != null && game.CurrentCourt.Taken > 0) Say(game.FinishCourt());
            CloseSheet();
        }

        public void CloseSheet()
        {
            if (Open == Sheet.None) return;
            Open = Sheet.None;
            sheet.gameObject.SetActive(false);
            game.LifeSheetClosed();
        }

        // MARK: Rooms

        public void OpenRoom(InteriorKind kind)
        {
            roomKind = kind;
            roomView = null;
            draft = Wardrobe.Current(game.Session.Progress);
            var pr = game.Session.Progress.Profile ?? new PlayerProfile();
            hairStyle = pr.Hair; hairColour = pr.HairColour; beard = pr.Beard;
            BuildRoom();
            Say(kind == InteriorKind.Home ? "Welcome home. The street waits while you're inside." : null);
        }

        void BuildRoom()
        {
            var p = game.Session.Progress;
            string heading = roomKind == InteriorKind.Home ? game.RoomHome.Spec().Name : roomKind == InteriorKind.ClothingStore ? Wardrobe.StoreName : Barber.ShopName;
            Begin(Sheet.Room, heading, roomKind == InteriorKind.Home ? Ui.Teal : roomKind == InteriorKind.ClothingStore ? Ui.Sunset : Ui.Violet);
            closeButton.SetLabel("LEAVE");
            if (roomKind == InteriorKind.Home) BuildHome(p);
            else if (roomKind == InteriorKind.ClothingStore) BuildStore(p);
            else BuildBarber(p);
        }

        void SpotButtons(params (string spot, string label)[] spots)
        {
            var row = Ui.Row(content, 60, 10);
            foreach (var (spot, label) in spots)
            {
                if (!game.RoomHas(spot)) continue;
                var s = spot;
                var b = Ui.Button(row.transform, label, game.RoomSpot == spot ? Ui.Teal : Ui.Dim, () => { game.GoToSpot(s); roomView = s; BuildRoom(); }, 20, 58);
                Ui.Size(b.Rt, -1, -1, 1);
            }
        }

        void BuildHome(PlayerProgress p)
        {
            SpotButtons(("wardrobe", "WARDROBE"), ("bed", "BED"), ("tv", "TV"), ("mirror", "MIRROR"));
            string v = roomView ?? game.RoomSpot ?? "wardrobe";
            if (v == "wardrobe" || v == "mirror") OutfitEditor(p, false);
            else if (v == "bed")
            {
                var c = Card(Ui.Teal);
                Ui.Heading(c, "Sleep", Ui.Teal, 28);
                Ui.Body(c, $"It's {game.ClockText}. Sleep restores your health and stamina and saves. The clock jumps; your businesses' tills don't (they fill while you play).", 21);
                var row = Ui.Row(c, 66, 10);
                Ui.Size(Ui.Button(row.transform, "UNTIL MORNING", Ui.Gold, () => { Say(game.Sleep(true)); BuildRoom(); }, 22, 62).Rt, -1, -1, 1);
                Ui.Size(Ui.Button(row.transform, "UNTIL EVENING", Ui.Violet, () => { Say(game.Sleep(false)); BuildRoom(); }, 22, 62).Rt, -1, -1, 1);
            }
            else if (v == "tv")
            {
                var c = Card(Ui.Magenta);
                Ui.Heading(c, News.Outlet, Ui.Magenta, 28);
                var news = p.Life.News;
                if (news.Count == 0) Ui.Body(c, "Nothing on yet.", 21);
                for (int i = news.Count - 1, n = 0; i >= 0 && n < 4; i--, n++) Ui.Body(c, $"<b>{news[i].Headline}</b>\n{news[i].Body}", 20, Ui.Cream);
                Ui.Button(c, "OPEN THE NEWS APP", Ui.Magenta, () => game.OpenPhone(PhoneUI.App.News), 22, 60);
            }
            var save = Card(Ui.Gold);
            Ui.Heading(save, "Your place", Ui.Gold, 26);
            Ui.Body(save, $"Visits {p.Life.HomeVisits}  ·  nights slept {p.Life.Sleeps}  ·  health {Mathf.RoundToInt((float)game.PlayerHealth)}/{(int)City.MaxHealth}", 20);
            Ui.Button(save, "SAVE THE GAME", Ui.Gold, () => Say(game.SaveAtHome()), 22, 60);
        }

        static readonly string[] SlotNames = { "Tops", "Jackets", "Bottoms", "Shoes", "Hats" };

        static Color[] ClothSwatches()
        {
            var c = new Color[PlayerProfile.ClothColours.Length];
            for (int i = 0; i < c.Length; i++) c[i] = Ui.ToColor(PlayerProfile.ClothColours[i].colour);
            return c;
        }

        static ref int KindOf(ref Outfit o, ClothingSlot s)
        {
            switch (s)
            {
                case ClothingSlot.Top: return ref o.Top;
                case ClothingSlot.Jacket: return ref o.JacketKind;
                case ClothingSlot.Bottom: return ref o.Bottom;
                case ClothingSlot.Shoes: return ref o.Shoes;
                default: return ref o.Hat;
            }
        }

        static ref int ColourOf(ref Outfit o, ClothingSlot s)
        {
            switch (s)
            {
                case ClothingSlot.Top: return ref o.TopColour;
                case ClothingSlot.Jacket: return ref o.JacketColour;
                case ClothingSlot.Bottom: return ref o.BottomColour;
                case ClothingSlot.Shoes: return ref o.ShoeColour;
                default: return ref o.HatColour;
            }
        }

        /// <summary>Mix and match what you own: one row per slot, tap to try it on, WEAR to keep it on.</summary>
        void OutfitEditor(PlayerProgress p, bool inStore)
        {
            var life = p.Life;
            var c = Card(Ui.Teal);
            Ui.Heading(c, inStore ? "Your clothes" : "Wardrobe", Ui.Teal, 28);
            Ui.Body(c, $"{life.Owned.Count} pieces. Tap to try on; WEAR keeps the look.", 20);
            foreach (ClothingSlot slot in Enum.GetValues(typeof(ClothingSlot)))
            {
                Ui.Body(c, SlotNames[(int)slot], 20, Ui.Teal);
                var grid = Ui.Rect("Owned", c);
                var g = grid.gameObject.AddComponent<GridLayoutGroup>();
                g.cellSize = new Vector2(205, 50); g.spacing = new Vector2(8, 8);
                g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 3;
                int count = 0;
                var s = slot;
                if (slot == ClothingSlot.Jacket || slot == ClothingSlot.Hat)
                {
                    bool none = slot == ClothingSlot.Jacket ? !draft.Jacket : draft.Hat == 0;
                    new NeonButton(grid, "None", none ? Ui.Gold : Ui.Dim, () =>
                    {
                        if (s == ClothingSlot.Jacket) draft.Jacket = false; else draft.Hat = 0;
                        game.PreviewOutfit(draft); BuildRoom();
                    }, 18);
                    count++;
                }
                foreach (var key in life.Owned)
                {
                    int slash = key.LastIndexOf('/');
                    if (!(Wardrobe.Find(key.Substring(0, slash)) is ClothingItem item) || item.Slot != slot) continue;
                    int colour = int.Parse(key.Substring(slash + 1));
                    var d = draft;
                    bool on = KindOf(ref d, slot) == item.Kind && ColourOf(ref d, slot) == colour && (slot != ClothingSlot.Jacket || draft.Jacket) && (slot != ClothingSlot.Hat || draft.Hat > 0);
                    var it = item;
                    var b = new NeonButton(grid, $"{item.Name} · {PlayerProfile.ClothColours[colour].name}", on ? Ui.Gold : Ui.Cream, () =>
                    {
                        KindOf(ref draft, s) = it.Kind;
                        ColourOf(ref draft, s) = colour;
                        if (s == ClothingSlot.Jacket) draft.Jacket = true;
                        draft = Wardrobe.Clean(draft);
                        game.PreviewOutfit(draft);
                        BuildRoom();
                    }, 16);
                    count++;
                }
                Ui.Size(grid.gameObject.AddComponent<LayoutElement>(), Mathf.Ceil(count / 3f) * 58);
            }
            var row = Ui.Row(c, 64, 10);
            Ui.Size(Ui.Button(row.transform, "WEAR THIS", Ui.Gold, () => { Say(game.WearOutfit(draft)); draft = Wardrobe.Current(game.Session.Progress); BuildRoom(); }, 22, 60).Rt, -1, -1, 1);
            Ui.Size(Ui.Button(row.transform, "PUT BACK", Ui.Dim, () => { draft = Wardrobe.Current(game.Session.Progress); game.EndPreview(); BuildRoom(); }, 22, 60).Rt, -1, -1, 1);
        }

        void BuildStore(PlayerProgress p)
        {
            var life = p.Life;
            var c = Card(Ui.Sunset);
            Ui.Heading(c, "The racks", Ui.Sunset, 28);
            Ui.Body(c, $"Pick a piece and a colour: it goes on you in the mirror. Buy what you like. Cash {Ui.Credits(p.Credits)}.", 20);
            Ui.Choice(c, null, SlotNames, storeSlot, i => { storeSlot = i; storeItem = 0; BuildRoom(); }, Ui.Sunset);
            var items = new List<ClothingItem>();
            foreach (var it in Wardrobe.Catalogue) if ((int)it.Slot == storeSlot) items.Add(it);
            storeItem = Mathf.Clamp(storeItem, 0, items.Count - 1);
            var names = new string[items.Count];
            for (int i = 0; i < names.Length; i++) names[i] = items[i].Name;
            var grid = Ui.Rect("Items", c);
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(205, 54); g.spacing = new Vector2(8, 8);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 3;
            for (int i = 0; i < items.Count; i++)
            {
                int k = i;
                new NeonButton(grid, $"{items[i].Name}\n<size=15>{Ui.Credits(items[i].Price)}</size>", k == storeItem ? Ui.Gold : Ui.Cream, () => { storeItem = k; TryOnSelection(items[k]); BuildRoom(); }, 16);
            }
            Ui.Size(grid.gameObject.AddComponent<LayoutElement>(), Mathf.Ceil(items.Count / 3f) * 62);
            var item = items[storeItem];
            Ui.Swatches(c, "Colour", ClothSwatches(), storeColour, i => { storeColour = i; TryOnSelection(item); BuildRoom(); });
            bool owned = Wardrobe.Owns(life, item.Id, storeColour);
            Ui.Body(c, $"<b>{item.Name}</b> in {PlayerProfile.ClothColours[storeColour].name.ToLowerInvariant()}: {item.Blurb}  {(owned ? "You own this." : Ui.Credits(item.Price))}", 21, Ui.Cream);
            var row = Ui.Row(c, 64, 10);
            Ui.Size(Ui.Button(row.transform, "TRY ON", Ui.Teal, () => { TryOnSelection(item); Say("Looking in the mirror."); }, 22, 60).Rt, -1, -1, 1);
            var buy = Ui.Button(row.transform, owned ? "OWNED" : $"BUY · {Ui.Credits(item.Price)}", Ui.Gold, () => { Say(game.BuyClothing(item.Id, storeColour)); TryOnSelection(item); BuildRoom(); }, 22, 60);
            Ui.Size(buy.Rt, -1, -1, 1);
            buy.Enabled = !owned && p.Credits >= item.Price;
            int complete = Wardrobe.CostToComplete(life, draft);
            var wear = Ui.Button(c, complete > 0 ? $"BUY THE REST & WEAR · {Ui.Credits(complete)}" : "WEAR THIS LOOK", Ui.Sunset, () =>
            {
                BuyMissing(p);
                Say(game.WearOutfit(draft));
                BuildRoom();
            }, 22, 60);
            wear.Enabled = p.Credits >= complete;
            OutfitEditor(p, true);
        }

        void BuyMissing(PlayerProgress p)
        {
            var d = draft;
            void Need(ClothingSlot s, int kind, int colour)
            {
                if (Wardrobe.Owns(p.Life, s, kind, colour)) return;
                if (Wardrobe.Find(s, kind) is ClothingItem it) game.BuyClothing(it.Id, colour);
            }
            Need(ClothingSlot.Top, d.Top, d.TopColour);
            if (d.Jacket) Need(ClothingSlot.Jacket, d.JacketKind, d.JacketColour);
            Need(ClothingSlot.Bottom, d.Bottom, d.BottomColour);
            Need(ClothingSlot.Shoes, d.Shoes, d.ShoeColour);
            if (d.Hat > 0) Need(ClothingSlot.Hat, d.Hat, d.HatColour);
        }

        void TryOnSelection(ClothingItem item)
        {
            KindOf(ref draft, item.Slot) = item.Kind;
            ColourOf(ref draft, item.Slot) = storeColour;
            if (item.Slot == ClothingSlot.Jacket) draft.Jacket = true;
            draft = Wardrobe.Clean(draft);
            game.PreviewOutfit(draft);
        }

        void BuildBarber(PlayerProgress p)
        {
            var pr = p.Profile ?? new PlayerProfile();
            var c = Card(Ui.Violet);
            Ui.Heading(c, "In the chair", Ui.Violet, 28);
            Ui.Body(c, $"Cut {Ui.Credits(Barber.CutPrice)}  ·  colour {Ui.Credits(Barber.ColourPrice)}  ·  beard {Ui.Credits(Barber.BeardPrice)}. You only pay for what changes. Watch the mirror.", 20);
            var grid = Ui.Rect("Styles", c);
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(158, 50); g.spacing = new Vector2(8, 8);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 4;
            for (int i = 0; i < PlayerProfile.HairStyles.Length; i++)
            {
                int k = i;
                new NeonButton(grid, PlayerProfile.HairStyles[i], k == hairStyle ? Ui.Gold : Ui.Cream, () => { hairStyle = k; Preview(); BuildRoom(); }, 17);
            }
            Ui.Size(grid.gameObject.AddComponent<LayoutElement>(), Mathf.Ceil(PlayerProfile.HairStyles.Length / 4f) * 58);
            var hc = new Color[PlayerProfile.HairColours.Length];
            for (int i = 0; i < hc.Length; i++) hc[i] = Ui.ToColor(PlayerProfile.HairColours[i].colour);
            Ui.Swatches(c, "Hair colour", hc, hairColour, i => { hairColour = i; Preview(); BuildRoom(); });
            if (Barber.BeardAllowed(pr)) Ui.Choice(c, "Beard", PlayerProfile.Beards, beard, i => { beard = i; Preview(); BuildRoom(); }, Ui.Violet);
            int price = Barber.Quote(pr, hairStyle, hairColour, beard);
            quote = Ui.Body(c, price > 0 ? $"That's {Ui.Credits(price)}. You have {Ui.Credits(p.Credits)}." : "That's your look now.", 22, Ui.Cream);
            var row = Ui.Row(c, 64, 10);
            var pay = Ui.Button(row.transform, price > 0 ? $"CUT IT · {Ui.Credits(price)}" : "NO CHANGE", Ui.Gold, () => { Say(game.GetHaircut(hairStyle, hairColour, beard)); BuildRoom(); }, 22, 60);
            Ui.Size(pay.Rt, -1, -1, 1);
            pay.Enabled = price > 0 && p.Credits >= price;
            Ui.Size(Ui.Button(row.transform, "AS I WAS", Ui.Dim, () => { hairStyle = pr.Hair; hairColour = pr.HairColour; beard = pr.Beard; game.EndPreview(); BuildRoom(); }, 22, 60).Rt, -1, -1, 1);
        }

        void Preview() => game.PreviewHair(hairStyle, hairColour, beard);

        // MARK: Food

        public void OpenFood(int vendor)
        {
            foodVendor = vendor;
            BuildFood();
            Say(null);
        }

        void BuildFood()
        {
            var v = Food.Vendors[foodVendor];
            var p = game.Session.Progress;
            Begin(Sheet.Food, v.Name, Ui.Sunset);
            closeButton.SetLabel("DONE");
            var c = Card(Ui.Sunset);
            Ui.Body(c, $"{v.Blurb} Food heals; some gives a short sprint boost. Skipping meals never hurts you.", 20);
            Ui.Fact(c, "Health", $"{Mathf.RoundToInt((float)game.PlayerHealth)}/{(int)City.MaxHealth}", Ui.Good, 22);
            double boost = Food.Boost(p.Life, game.Session.Now);
            if (boost > 1) Ui.Fact(c, "Sprint boost", $"+{Mathf.RoundToInt((float)(boost - 1) * 100)}% for {p.Life.BoostUntil - game.Session.Now:0} s", Ui.Teal, 22);
            foreach (var item in v.Menu)
            {
                var it = item;
                string extra = it.BoostSeconds > 0 ? $"  ·  sprint +{Mathf.RoundToInt((float)(it.BoostScale - 1) * 100)}% for {it.BoostSeconds:0} s" : "";
                var b = Ui.Button(content, $"{it.Name}  ·  {Ui.Credits(it.Price)}\n<size=17>+{it.Heal:0} health{extra}</size>", Ui.Cream, () => { Say(game.Eat(foodVendor, it.Id)); string m = message.text; BuildFood(); Say(m); }, 22, 76);
                b.Enabled = p.Credits >= it.Price;
            }
        }

        // MARK: Gym

        public void OpenGym()
        {
            Begin(Sheet.Gym, "Sundial beach gym", Ui.Violet);
            closeButton.SetLabel("DONE");
            var p = game.Session.Progress;
            var c = Card(Ui.Violet);
            Ui.Body(c, "Pick a set, then tap on every beat when the dot lights. Perfect taps earn the most. Free, and as often as you like (a second set within two minutes counts half: rest helps).", 20);
            foreach (var s in new[] { LifeStat.Strength, LifeStat.Stamina })
                Ui.Fact(c, s.Name(), $"level {LifeStats.Level(p.Life, s)}  ·  +{Mathf.RoundToInt((float)LifeStats.Bonus(p.Life, s) * 100)}%", Ui.Teal, 22);
            foreach (Exercise e in Enum.GetValues(typeof(Exercise)))
            {
                var ex = e;
                Ui.Button(content, $"{Workout.Label(e).ToUpperInvariant()}  ·  {Workout.Detail(e)}", Ui.Violet, () => StartSet(ex), 22, 68);
            }
            Say(p.Life.BestWorkout > 0 ? $"Best session score: {p.Life.BestWorkout}." : null);
        }

        void StartSet(Exercise e)
        {
            var w = game.StartWorkout(e);
            Begin(Sheet.Gym, Workout.Label(e), Ui.Violet);
            closeButton.SetLabel("STOP");
            var c = Card(Ui.Violet);
            var dots = Ui.Rect("Beats", c);
            var g = dots.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(34, 34); g.spacing = new Vector2(6, 6);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 8;
            for (int i = 0; i < Workout.Beats; i++)
            {
                var dot = Ui.Rect("Beat", dots).gameObject.AddComponent<Image>();
                dot.sprite = Ui.Circle;
                dot.color = new Color(1, 1, 1, 0.18f);
                beatDots.Add(dot);
            }
            Ui.Size(dots.gameObject.AddComponent<LayoutElement>(), 80);
            liveText = Ui.Body(c, "Get ready…", 24, Ui.Cream);
            liveButton = Ui.Button(content, "TAP", Ui.Gold, () => { var j = game.CurrentWorkout?.Tap(); if (j != null) Haptics.Selection(); }, 40, 150);
            Say(null);
        }

        // MARK: Court

        public void OpenCourt()
        {
            Begin(Sheet.Court, "Ember Hill half-court", Ui.Sunset);
            closeButton.SetLabel("DONE");
            var p = game.Session.Progress;
            var c = Card(Ui.Sunset);
            Ui.Body(c, $"Ten shots. Let go when the marker is in the green. Free throw 1 pt (wide green), three 3 pts (narrow). Prizes: {Court.CreditsPerPoint} per point, +{Court.DailyBestBonus} for a new daily best, up to {Ui.Credits(Court.DailyCap)} a day.", 20);
            Ui.Fact(c, "Today's best · record", $"{(p.Life.CourtDay == p.Life.Day ? p.Life.CourtDailyBest : 0)} · {p.Life.CourtBest}", Ui.Gold, 22);
            Ui.Choice(c, null, new[] { "FREE THROW", "THREE" }, game.CurrentCourt != null && game.CurrentCourt.Kind == ShotKind.Three ? 1 : 0, i => game.SetShot(i == 1 ? ShotKind.Three : ShotKind.FreeThrow), Ui.Sunset);
            // The meter: a bar, the green, the marker.
            var track = Ui.Panel(c, "Meter", new Color(1, 1, 1, 0.1f), null, false);
            Ui.Size(track, 44);
            meterTrack = track.rectTransform;
            var green = Ui.Rect("Green", meterTrack);
            green.gameObject.AddComponent<Image>().color = new Color(0.45f, 1f, 0.6f, 0.75f);
            green.anchorMin = new Vector2(0, 0); green.anchorMax = new Vector2(0, 1); green.pivot = new Vector2(0.5f, 0.5f);
            meterGreen = green;
            var marker = Ui.Rect("Marker", meterTrack);
            marker.gameObject.AddComponent<Image>().color = Ui.Cream;
            marker.anchorMin = new Vector2(0, 0); marker.anchorMax = new Vector2(0, 1); marker.pivot = new Vector2(0.5f, 0.5f);
            marker.sizeDelta = new Vector2(8, 10);
            meterMarker = marker;
            liveText = Ui.Body(c, "", 24, Ui.Cream);
            liveButton = Ui.Button(content, "SHOOT", Ui.Gold, () =>
            {
                var court = game.CurrentCourt;
                if (court == null) return;
                if (court.Done) { Say(game.FinishCourt()); return; }
                var r = game.Shoot();
                if (r != null) Say(r == Court.Result.Swish ? "Swish!" : r == Court.Result.Make ? "Bucket." : r == Court.Result.Rim ? "Off the rim." : "Airball.");
                if (game.CurrentCourt.Done) Say(game.FinishCourt());
            }, 40, 140);
            Say(null);
        }

        // MARK: Fishing

        public void OpenFishing()
        {
            Begin(Sheet.Fishing, "Sundial Pier", Ui.Teal);
            closeButton.SetLabel("DONE");
            var p = game.Session.Progress;
            var c = Card(Ui.Teal);
            Ui.Body(c, $"CAST, wait for the bite, tap HOOK fast, then REEL when the marker is in the green: three good pulls land it. Sell your catch at {Fishing.ShopName} where the pier starts.", 20);
            var track = Ui.Panel(c, "Reel", new Color(1, 1, 1, 0.1f), null, false);
            Ui.Size(track, 40);
            meterTrack = track.rectTransform;
            var green = Ui.Rect("Green", meterTrack);
            green.gameObject.AddComponent<Image>().color = new Color(0.35f, 0.85f, 1f, 0.7f);
            green.anchorMin = new Vector2(0, 0); green.anchorMax = new Vector2(0, 1); green.pivot = new Vector2(0.5f, 0.5f);
            meterGreen = green;
            var marker = Ui.Rect("Marker", meterTrack);
            marker.gameObject.AddComponent<Image>().color = Ui.Cream;
            marker.anchorMin = new Vector2(0, 0); marker.anchorMax = new Vector2(0, 1); marker.pivot = new Vector2(0.5f, 0.5f);
            marker.sizeDelta = new Vector2(8, 10);
            meterMarker = marker;
            liveText = Ui.Body(c, "", 24, Ui.Cream);
            liveButton = Ui.Button(content, "CAST", Ui.Gold, FishTap, 40, 140);
            var log = Card(Ui.Dim);
            Ui.Heading(log, $"Catch log  ·  {Fishing.Caught(p.Life)} caught  ·  bag {p.Life.Bag.Count}/{Fishing.BagSize} ({Ui.Credits(Fishing.BagValue(p.Life))})", Ui.Cream, 22);
            foreach (var s in Fishing.Species)
                Ui.Fact(log, s.Name, p.Life.FishLog.TryGetValue(s.Id, out var r) ? $"{r.Count} · best {r.Best:0.0} cm" : "—", Ui.Cream, 20);
            Say(null);
        }

        void FishTap()
        {
            var f = game.CurrentFishing;
            if (f == null) return;
            if (f.Now == FishingSession.Stage.Idle || f.Finished) { game.Cast(); return; }
            f.Tap();
            Haptics.Selection();
            if (f.Now == FishingSession.Stage.Landed) { Say(game.LandFish()); OpenFishingKeepMessage(); }
            else if (f.Now == FishingSession.Stage.Lost) Say("It got away. Cast again.");
        }

        void OpenFishingKeepMessage()
        {
            string m = message.text;
            OpenFishing();
            Say(m);
        }

        // MARK: Meet

        public void OpenMeet(int slot)
        {
            meetSlot = slot;
            var p = game.Session.Progress;
            Begin(Sheet.Meet, CarMeet.Name, Ui.Magenta);
            closeButton.SetLabel("DONE");
            var car = p.Garage[Mathf.Clamp(slot, 0, p.Garage.Count - 1)];
            var s = game.MeetScoreFor(slot) ?? default;
            var c = Card(Ui.Magenta);
            Ui.Heading(c, $"Your {car.Model.Spec().DisplayName}: {s.Total}", Ui.Magenta, 30);
            Ui.Fact(c, "Build (upgrades)", s.Build.ToString(), Ui.Cream, 22);
            Ui.Fact(c, "Paint, rims, design", s.Paint.ToString(), Ui.Cream, 22);
            Ui.Fact(c, "Clean and straight", s.Clean.ToString(), s.Clean < 10 ? Ui.Sunset : Ui.Cream, 22);
            Ui.Fact(c, "Rarity", s.Rarity.ToString(), Ui.Cream, 22);
            Ui.Body(c, "Upgrades at the Mechanic, paint and rims, a wash and a repair all raise the score. Your best showing each night adds to your meet rep.", 20);
            Ui.Fact(c, "Meet rep", p.Life.MeetRep.ToString(), Ui.Gold, 24);
            if (CarMeet.NextReward(p.Life) is (int rep, string reward)) Ui.Body(c, $"Next: {reward} at {rep} rep.", 21, Ui.Teal);
            else Ui.Body(c, "Every meet reward unlocked.", 21, Ui.Teal);
            Ui.Button(content, "SHOW IT", Ui.Gold, () => { string m = game.ShowAtMeet(meetSlot); OpenMeet(meetSlot); Say(m); }, 30, 90);
            Say(null);
        }

        // MARK: Live updates

        public void Tick(float dt)
        {
            if (autoClose > 0) { autoClose -= dt; if (autoClose <= 0) CloseSheet(); }
            switch (Open)
            {
                case Sheet.Gym: TickGym(); break;
                case Sheet.Court: TickCourt(); break;
                case Sheet.Fishing: TickFishing(); break;
            }
        }

        void TickGym()
        {
            var w = game.CurrentWorkout;
            if (w == null || beatDots.Count == 0) return;
            int next = w.NextBeat;
            for (int i = 0; i < beatDots.Count; i++)
            {
                var j = w.BeatJudge(i);
                Color c;
                if (j == Workout.Judge.Perfect) c = Ui.Gold;
                else if (j == Workout.Judge.Good) c = Ui.Teal;
                else if (j == Workout.Judge.Miss) c = new Color(1f, 0.33f, 0.38f, 0.6f);
                else if (i == next) c = Mathf.Abs((float)(w.Time - w.BeatTime(i))) < 0.18f ? Ui.Cream : new Color(1, 1, 1, 0.4f);
                else c = new Color(1, 1, 1, 0.18f);
                if (beatDots[i].color != c) beatDots[i].color = c;
            }
            if (w.Judged != shownJudged && liveText != null)
            {
                shownJudged = w.Judged;
                liveText.text = $"{w.Last}  ·  combo {w.Combo}  ·  {w.Perfect} perfect, {w.Good} good, {w.Missed} missed";
            }
        }

        /// <summary>The game finished the workout (it files the XP whether or not this sheet drew the beats).</summary>
        public void WorkoutFinished(string line)
        {
            if (line == null || Open != Sheet.Gym) return;
            Say(line);
            if (liveButton != null) liveButton.Enabled = false;
        }

        void TickCourt()
        {
            var court = game.CurrentCourt;
            if (court == null || meterTrack == null) return;
            float w = meterTrack.rect.width;
            meterMarker.anchoredPosition = new Vector2((float)court.Meter * w, 0);
            float half = (float)Court.HalfGreen(court.Kind);
            meterGreen.anchoredPosition = new Vector2((float)Court.Sweet * w, 0);
            meterGreen.sizeDelta = new Vector2(half * 2 * w, 0);
            if (court.Taken != shownTaken && liveText != null)
            {
                shownTaken = court.Taken;
                liveText.text = $"Shot {Math.Min(court.Taken + 1, Court.ShotsPerRound)} of {Court.ShotsPerRound}  ·  {court.Made} made  ·  {court.Points} pts";
                liveButton?.SetLabel(court.Done ? "NEW ROUND" : "SHOOT");
            }
        }

        void TickFishing()
        {
            var f = game.CurrentFishing;
            if (f == null || meterTrack == null) return;
            float w = meterTrack.rect.width;
            bool reeling = f.Now == FishingSession.Stage.Reeling;
            meterMarker.anchoredPosition = new Vector2((reeling ? (float)f.Marker : 0.5f) * w, 0);
            meterGreen.anchoredPosition = new Vector2(0.5f * w, 0);
            meterGreen.sizeDelta = new Vector2(reeling ? (float)f.Green * 2 * w : 0, 0);
            if ((f.Now != shownStage || f.Hits * 10 + f.Misses != shownHits) && liveText != null)
            {
                shownStage = f.Now;
                shownHits = f.Hits * 10 + f.Misses;
                switch (f.Now)
                {
                    case FishingSession.Stage.Casting: liveText.text = "Casting…"; liveButton.SetLabel("WAIT"); break;
                    case FishingSession.Stage.Waiting: liveText.text = "Waiting for a bite. Don't tap yet."; liveButton.SetLabel("WAIT"); break;
                    case FishingSession.Stage.Bite: liveText.text = "BITE! Tap HOOK now!"; liveButton.SetLabel("HOOK!"); Haptics.Impact(0.5f, HapticCategory.Events); break;
                    case FishingSession.Stage.Reeling: liveText.text = $"Reel in the green: {f.Hits}/{FishingSession.HitsToLand}  ·  slips {f.Misses}/{FishingSession.MissesToLose}"; liveButton.SetLabel("REEL"); break;
                    case FishingSession.Stage.Lost: liveText.text = "It got away."; liveButton.SetLabel("CAST AGAIN"); break;
                    case FishingSession.Stage.Landed: liveText.text = "Landed!"; liveButton.SetLabel("CAST AGAIN"); break;
                    default: liveText.text = "Ready."; liveButton.SetLabel("CAST"); break;
                }
            }
        }
    }
}
