using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 on-screen bits: the place prompt (a night-market stall, the festival info kiosk, the finals start), the
    /// stall sheet (buy food, crafts, rare paint or the week's rim deal), a big banner for stunt jumps, finals results and
    /// finds, the finals HUD line (time, place, next gate) and the helicopter line. Labels are only rewritten when their
    /// text changes.
    /// </summary>
    public sealed class EventsPanels
    {
        readonly Bootstrap game;
        readonly RectTransform root, sheet, content, promptRt;
        readonly Text title, message, banner, finalsLine, heliLine;
        readonly NeonButton promptButton;
        float bannerLeft;
        string finalsShown, heliShown;
        public int StallOpen { get; private set; } = -1;
        public bool IsOpen => StallOpen >= 0;
        public string PromptShown { get; private set; }
        public string BannerText => banner.text;
        public string LastMessage => message.text;

        public EventsPanels(RectTransform parent, Bootstrap game)
        {
            this.game = game;
            root = Ui.Rect("Events8", parent);
            Ui.Stretch(root);

            promptRt = Ui.Rect("EventsPrompt", root);
            Ui.Place(promptRt, new Vector2(0.5f, 0), new Vector2(0, 390), new Vector2(560, 76));
            promptButton = Ui.Button(promptRt, "", Ui.Sunset, () => game.UseEventsPrompt(), 26, 76);
            Ui.Stretch(promptButton.Rt);
            promptRt.gameObject.SetActive(false);

            banner = Ui.Label(root, "", 44, Ui.Gold, TextAnchor.MiddleCenter);
            banner.rectTransform.anchorMin = banner.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            banner.rectTransform.pivot = new Vector2(0.5f, 1f);
            banner.rectTransform.sizeDelta = new Vector2(1500, 130);
            banner.rectTransform.anchoredPosition = new Vector2(0, -210);
            var shadow = banner.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(3, -3);
            banner.raycastTarget = false;

            finalsLine = Ui.Label(root, "", 30, Ui.Cream, TextAnchor.MiddleCenter);
            finalsLine.rectTransform.anchorMin = finalsLine.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            finalsLine.rectTransform.pivot = new Vector2(0.5f, 1f);
            finalsLine.rectTransform.sizeDelta = new Vector2(1400, 50);
            finalsLine.rectTransform.anchoredPosition = new Vector2(0, -150);
            finalsLine.raycastTarget = false;
            finalsLine.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);

            heliLine = Ui.Label(root, "", 24, new Color(0.75f, 0.9f, 1f), TextAnchor.MiddleCenter);
            heliLine.rectTransform.anchorMin = heliLine.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            heliLine.rectTransform.pivot = new Vector2(0.5f, 1f);
            heliLine.rectTransform.sizeDelta = new Vector2(1200, 40);
            heliLine.rectTransform.anchoredPosition = new Vector2(0, -112);
            heliLine.raycastTarget = false;
            heliLine.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);

            var body = Ui.Panel(root, "Stall", new Color(0.03f, 0.025f, 0.07f, 0.94f), Ui.Sunset);
            sheet = body.rectTransform;
            Ui.Place(sheet, new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(720, 700));
            var bar = Ui.Rect("Bar", sheet);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1);
            bar.sizeDelta = new Vector2(0, 76); bar.anchoredPosition = Vector2.zero;
            title = Ui.Label(bar, "", 30, Ui.Cream, TextAnchor.MiddleLeft);
            Ui.Stretch(title.rectTransform, 24, 170, 0, 0);
            var close = Ui.Button(bar, "DONE", Ui.Magenta, Close, 24, 60);
            Ui.Place(close.Rt, new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(150, 58));
            var page = Ui.Rect("Page", sheet);
            Ui.Stretch(page, 18, 18, 80, 64);
            content = Ui.Scroll(page, 12, 4);
            message = Ui.Label(sheet, "", 22, Ui.Sunset, TextAnchor.MiddleCenter, false);
            message.rectTransform.anchorMin = new Vector2(0, 0); message.rectTransform.anchorMax = new Vector2(1, 0);
            message.rectTransform.pivot = new Vector2(0.5f, 0);
            message.rectTransform.sizeDelta = new Vector2(-30, 58);
            message.rectTransform.anchoredPosition = new Vector2(0, 4);
            sheet.gameObject.SetActive(false);
        }

        public void ShowPrompt(string label)
        {
            bool on = label != null && !IsOpen && !game.Phone.IsOpen && !game.Pause.IsOpen;
            if (promptRt.gameObject.activeSelf != on) promptRt.gameObject.SetActive(on);
            if (on)
            {
                if (!ReferenceEquals(label, PromptShown)) promptButton.SetLabel(label);
                root.SetAsLastSibling();
            }
            PromptShown = on ? label : null;
        }

        public void Banner(string text, Color colour, float seconds = 3.5f)
        {
            banner.text = text ?? "";
            banner.color = colour;
            bannerLeft = seconds;
            root.SetAsLastSibling();
        }

        public void FinalsLine(string text)
        {
            if (ReferenceEquals(text, finalsShown)) return;
            finalsShown = text;
            finalsLine.text = text ?? "";
        }

        public void HeliLine(string text)
        {
            if (ReferenceEquals(text, heliShown)) return;
            heliShown = text;
            heliLine.text = text ?? "";
        }

        public void Tick(float dt)
        {
            if (bannerLeft > 0f)
            {
                bannerLeft -= dt;
                var c = banner.color;
                c.a = Mathf.Clamp01(bannerLeft / 0.6f);
                banner.color = c;
                if (bannerLeft <= 0f) banner.text = "";
            }
        }

        // MARK: The stall sheet

        RectTransform Card(Color rim)
        {
            var c = Ui.Panel(content, "Card", Ui.Card, rim);
            Ui.Column(c.rectTransform, 8, 16);
            return c.rectTransform;
        }

        public void OpenStall(int stall)
        {
            if (stall < 0 || stall >= NightMarket.Stalls.Length) return;
            StallOpen = stall;
            sheet.gameObject.SetActive(true);
            root.SetAsLastSibling();
            message.text = "";
            ShowPrompt(null);
            Rebuild();
        }

        void Rebuild()
        {
            if (StallOpen < 0) return;
            var kind = NightMarket.Stalls[StallOpen].kind;
            title.text = NightMarket.StallName(kind).ToUpperInvariant();
            Ui.Clear(content);
            content.anchoredPosition = Vector2.zero;
            var p = game.Session.Progress;
            var s = Round8State.Of(p);
            int week = EventCalendar.Week(EventCalendar.MarketNightNow(s.Day, game.Hour));
            var top = Card(Ui.Sunset);
            Ui.Body(top, kind == StallKind.Food ? "Hot from the pan: a little health back, and some give you a burst of extra sprint."
                       : kind == StallKind.Crafts ? $"Made by hand in Port Aurora. Souvenirs you keep: {s.Souvenirs.Count}/{NightMarket.Souvenirs}."
                       : "Second Gear Swap: used parts and the odd rare tin of paint. Paint unlocks in every body shop; the rim set is fitted to your selected car.", 21, Ui.Cream);
            Ui.Fact(top, "Cash", Ui.Credits(p.Credits), Ui.Gold, 22);
            foreach (var it in NightMarket.Items)
            {
                if (it.Stall != kind) continue;
                var item = it;
                int price = NightMarket.PriceOf(item, week);
                bool owned = kind == StallKind.Crafts && s.Souvenirs.Contains(item.Id) || item.Unlock != null && s.Has(item.Unlock)
                             || item.Id == NightMarket.RimDealId && s.RimDealWeek == week;
                string name = item.Name;
                if (item.Id == NightMarket.RimDealId)
                {
                    var deal = NightMarket.RimDeal(week);
                    name = $"Used {deal.Style.Name().ToLowerInvariant()} rims, {RimColors.Names[deal.Color].ToLowerInvariant()} (new: {Ui.Credits(deal.Style.Price() + RimColors.Price)})";
                }
                var card = Card(owned ? Ui.Dim : Ui.Sunset);
                Ui.Body(card, name, 22, Ui.Cream);
                Ui.Button(card, owned ? (kind == StallKind.Crafts || item.Unlock != null ? "OWNED" : "SOLD THIS WEEK") : $"BUY  {Ui.Credits(price)}",
                          owned ? Ui.Dim : Ui.Sunset, () => { message.text = game.BuyAtMarket(item.Id); Rebuild(); }, 24, 60);
            }
        }

        public void Close()
        {
            if (StallOpen < 0) return;
            StallOpen = -1;
            sheet.gameObject.SetActive(false);
        }

        /// <summary>For the smoke test: tap BUY on an item.</summary>
        public string ScriptBuy(string id)
        {
            var r = game.BuyAtMarket(id);
            message.text = r;
            Rebuild();
            return r;
        }
    }
}
