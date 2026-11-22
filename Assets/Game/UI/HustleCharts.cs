using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 phase 24: the Business app's charts, drawn with plain UI images. Built once when the page opens; `Draw`
    /// only moves and sizes bars (no allocation; the scale label's text changes only when the scale does). The business
    /// chart shows each of the last seven business days: revenue (green) and costs (red) side by side with profit as a
    /// gold tick; the hustle chart shows each day's take-home from side hustles (teal up, red below the line for a loss)
    /// and, under it, the week's take-home by kind of hustle.
    /// </summary>
    public sealed class HustleChart
    {
        public const float Height = 190;
        readonly RectTransform area;
        readonly RectTransform[] income = new RectTransform[Dashboard.Days], costs = new RectTransform[Dashboard.Days], profit = new RectTransform[Dashboard.Days];
        readonly Image[] profitImg = new Image[Dashboard.Days], incomeImg = new Image[Dashboard.Days];
        readonly RectTransform[] dayLabels = new RectTransform[Dashboard.Days];
        readonly RectTransform[] kinds = new RectTransform[HustleKindExtensions.Count];
        readonly Text scaleText;
        readonly Text[] kindText = new Text[HustleKindExtensions.Count];
        readonly int[] kindShown = new int[HustleKindExtensions.Count];
        readonly bool hustle;
        int scaleShown = -1;
        /// <summary>Bars drawn last time (the smoke test checks the chart rendered).</summary>
        public int BarsDrawn { get; private set; }

        public HustleChart(Transform parent, bool hustle)
        {
            this.hustle = hustle;
            var panel = Ui.Panel(parent, hustle ? "HustleChart" : "BusinessChart", new Color(0, 0, 0, 0.25f), null, false);
            Ui.Size(panel, Height + 34);
            var rt = panel.rectTransform;
            area = Ui.Rect("Plot", rt);
            Ui.Stretch(area, 12, 70, 8, 30);
            var axis = Ui.Rect("Axis", area);
            axis.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.25f);
            axis.anchorMin = new Vector2(0, hustle ? 0.5f : 0); axis.anchorMax = new Vector2(1, hustle ? 0.5f : 0);
            axis.pivot = new Vector2(0.5f, 0.5f); axis.sizeDelta = new Vector2(0, 2); axis.anchoredPosition = Vector2.zero;
            for (int i = 0; i < Dashboard.Days; i++)
            {
                income[i] = Bar(hustle ? Ui.Teal : Ui.Good);
                incomeImg[i] = income[i].GetComponent<Image>();
                if (!hustle)
                {
                    costs[i] = Bar(Ui.Danger);
                    profit[i] = Bar(Ui.Gold);
                    profitImg[i] = profit[i].GetComponent<Image>();
                }
                var day = Ui.Label(rt, i == Dashboard.Days - 1 ? "today" : $"-{Dashboard.Days - 1 - i}d", 16, Ui.Dim, TextAnchor.MiddleCenter);
                day.rectTransform.anchorMin = new Vector2(0, 0); day.rectTransform.anchorMax = new Vector2(0, 0);
                day.rectTransform.pivot = new Vector2(0.5f, 0);
                day.rectTransform.sizeDelta = new Vector2(80, 26);
                dayLabels[i] = day.rectTransform;
            }
            scaleText = Ui.Label(rt, "", 16, Ui.Dim, TextAnchor.UpperRight);
            Ui.Place(scaleText.rectTransform, new Vector2(1, 1), new Vector2(-6, -6), new Vector2(64, 24));
            if (hustle)
            {
                var list = Ui.Rect("Kinds", parent);
                var col = Ui.Column(list, 4);
                Ui.Size(list, HustleKindExtensions.Count * 30 + 4);
                for (int k = 0; k < HustleKindExtensions.Count; k++)
                {
                    var row = Ui.Rect("Kind" + k, list);
                    Ui.Size(row, 26);
                    var label = Ui.Label(row, HustleKindExtensions.AllCases[k].Label(), 18, Ui.Cream, TextAnchor.MiddleLeft);
                    Ui.Place(label.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(260, 26));
                    label.rectTransform.pivot = new Vector2(0, 0.5f);
                    var bar = Ui.Rect("Bar", row);
                    bar.gameObject.AddComponent<Image>().color = KindColour(k);
                    bar.anchorMin = bar.anchorMax = new Vector2(0, 0.5f); bar.pivot = new Vector2(0, 0.5f);
                    bar.anchoredPosition = new Vector2(270, 0); bar.sizeDelta = new Vector2(0, 16);
                    kinds[k] = bar;
                    kindText[k] = Ui.Label(row, "", 18, Ui.Dim, TextAnchor.MiddleRight);
                    Ui.Place(kindText[k].rectTransform, new Vector2(1, 0.5f), new Vector2(0, 0), new Vector2(150, 26));
                    kindText[k].rectTransform.pivot = new Vector2(1, 0.5f);
                    kindShown[k] = int.MinValue;
                }
            }
        }

        public static Color KindColour(int k)
        {
            switch (k)
            {
                case 0: return Ui.Gold;
                case 1: return Ui.Good;
                case 2: return Ui.Sunset;
                case 3: return Ui.Violet;
                default: return Ui.Teal;
            }
        }

        RectTransform Bar(Color c)
        {
            var rt = Ui.Rect("Bar", area);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c; img.raycastTarget = false;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 0); rt.pivot = new Vector2(0, 0);
            return rt;
        }

        /// <summary>Redraws for the window ending `today` (business -1 = all businesses).</summary>
        public void Draw(HustleState h, int today, int business)
        {
            float w = area.rect.width, ht = area.rect.height;
            if (w <= 1 || ht <= 1) return;
            float group = w / Dashboard.Days;
            int scale = 1;
            for (int i = 0; i < Dashboard.Days; i++)
            {
                int day = today - (Dashboard.Days - 1 - i);
                if (day < 0) continue;
                if (hustle) { int v = Dashboard.Hustle(h, day); if (v < 0) v = -v; if (v > scale) scale = v; }
                else { int a = Dashboard.Income(h, day, business), b = Dashboard.Costs(h, day, business); if (a > scale) scale = a; if (b > scale) scale = b; }
            }
            int drawn = 0;
            float baseY = hustle ? ht * 0.5f : 0, span = hustle ? ht * 0.5f : ht;
            for (int i = 0; i < Dashboard.Days; i++)
            {
                int day = today - (Dashboard.Days - 1 - i);
                float x = group * i;
                dayLabels[i].anchoredPosition = new Vector2(12 + x + group * 0.5f, 4);
                if (hustle)
                {
                    int v = day >= 0 ? Dashboard.Hustle(h, day) : 0;
                    float bh = Mathf.Abs(v) / (float)scale * span;
                    income[i].anchoredPosition = new Vector2(x + group * 0.2f, v >= 0 ? baseY : baseY - bh);
                    income[i].sizeDelta = new Vector2(group * 0.6f, bh);
                    var c = v >= 0 ? Ui.Teal : Ui.Danger;
                    if (incomeImg[i].color != c) incomeImg[i].color = c;
                    if (v != 0) drawn++;
                }
                else
                {
                    int a = day >= 0 ? Dashboard.Income(h, day, business) : 0, b = day >= 0 ? Dashboard.Costs(h, day, business) : 0;
                    income[i].anchoredPosition = new Vector2(x + group * 0.12f, 0);
                    income[i].sizeDelta = new Vector2(group * 0.36f, a / (float)scale * span);
                    costs[i].anchoredPosition = new Vector2(x + group * 0.52f, 0);
                    costs[i].sizeDelta = new Vector2(group * 0.36f, b / (float)scale * span);
                    int pr = a - b;
                    profit[i].anchoredPosition = new Vector2(x + group * 0.08f, Mathf.Max(0, pr) / (float)scale * span - 2);
                    profit[i].sizeDelta = new Vector2(group * 0.84f, a != 0 || b != 0 ? 4 : 0);
                    var c = pr >= 0 ? Ui.Gold : Ui.Danger;
                    if (profitImg[i].color != c) profitImg[i].color = c;
                    if (a != 0 || b != 0) drawn++;
                }
            }
            BarsDrawn = drawn;
            if (scale != scaleShown) { scaleShown = scale; scaleText.text = Ui.Credits(scale); }
            if (!hustle) return;
            int max = 1;
            for (int k = 0; k < HustleKindExtensions.Count; k++) { int v = Week(h, today, k); if (v < 0) v = -v; if (v > max) max = v; }
            float full = Mathf.Max(10, ((RectTransform)kinds[0].parent).rect.width - 270 - 160);
            for (int k = 0; k < HustleKindExtensions.Count; k++)
            {
                int v = Week(h, today, k);
                kinds[k].sizeDelta = new Vector2(Mathf.Abs(v) / (float)max * full, 16);
                if (v != kindShown[k]) { kindShown[k] = v; kindText[k].text = Ui.Credits(v); }
            }
        }

        static int Week(HustleState h, int today, int kind)
        {
            int s = 0;
            for (int i = 0; i < Dashboard.Days; i++) { int day = today - i; if (day < 0) break; s += Dashboard.Hustle(h, day, kind); }
            return s;
        }
    }
}
