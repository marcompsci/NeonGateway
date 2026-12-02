using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 (phase 28): the "short on cash" sheet behind CashTopUp.Offer. Built once on its own overlay canvas (above
    /// the garage screens), reused for every offer, no per-frame work (it only refreshes on store events).
    ///   SHORT ON CASH
    ///   Respray needs ¢1,200 more.
    ///   [Pocket Cash  +¢5,000   $0.99] ... up to three packs, Apple's localized prices (purchases builds only)
    ///   Or earn it: [FIND A SIDE JOB] [FIND A RACE]
    ///   [NOT NOW]
    ///   Purchases are optional... (and the parental note)
    /// </summary>
    public sealed class CashTopUpSheet
    {
        static CashTopUpSheet sheet;
        /// <summary>The open sheet (smoke), or null.</summary>
        public static CashTopUpSheet Current => sheet != null && sheet.IsOpen ? sheet : null;
        public static int Opened { get; private set; }

        readonly GameObject root;
        readonly Text title, need, status, packsHeading, foot;
        readonly RectTransform packsBox;
        readonly NeonButton[] buy = new NeonButton[CashPacks.Shown];
        readonly Text[] packName = new Text[CashPacks.Shown];
        readonly GameObject[] packRow = new GameObject[CashPacks.Shown];
        readonly string[] packId = new string[CashPacks.Shown];
        readonly NeonButton notNow, sideJob, race;
        readonly List<CashPack> packs = new List<CashPack>(CashPacks.Shown);
        Action<bool> done;
        long shortfall;

        public bool IsOpen => root != null && root.activeSelf;
        public string NeedText => need.text;
        public string StatusText => status.text;
        /// <summary>Packs shown with a price (0 when purchases are off).</summary>
        public int PacksShown { get; private set; }
        public string PackProduct(int i) => i >= 0 && i < PacksShown ? packId[i] : null;
        public string PackPrice(int i) => i >= 0 && i < PacksShown ? buy[i].Text.text : null;

        /// <summary>CashTopUp.Offer.</summary>
        public static void Offer(long shortfall, string reason, Action<bool> done)
        {
            if (StoreService.IsBlocked || shortfall <= 0 || Current != null) { done?.Invoke(false); return; }
            try
            {
                if (sheet == null || sheet.root == null) sheet = new CashTopUpSheet();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[NG Store] sheet could not be built: " + e.Message);
                done?.Invoke(false);
                return;
            }
            sheet.Open(shortfall, reason, done);
        }

        CashTopUpSheet()
        {
            var safe = Ui.Canvas(null, "NG CashTopUp", 850, out var canvas);   // above the menus (20), below the loading screen (900)
            root = canvas.gameObject;
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(root);   // (the editor smoke runs without play mode)
            Ui.Dimmer(safe, 0.65f);
            var panel = Ui.Panel(safe, "Panel", Ui.Ink, Ui.Gold);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 640));
            var body = Ui.Rect("Body", panel.rectTransform);
            Ui.Stretch(body, 36, 36, 24, 24);
            var list = Ui.Scroll(body, 12, 2);

            title = Ui.Heading(list, "SHORT ON CASH", Ui.Gold, 38);
            need = Ui.Body(list, "", 26, Ui.Cream);
            packsHeading = Ui.Label(list, "Top up (optional)", 24, Ui.Teal);
            Ui.Size(packsHeading, 34);
            packsBox = Ui.Rect("Packs", list);
            Ui.Column(packsBox, 8);
            for (int i = 0; i < CashPacks.Shown; i++)
            {
                int k = i;
                var row = Ui.Row(packsBox, 66, 14);
                packRow[i] = row.gameObject;
                packName[i] = Ui.Label(row.transform, "", 24, Ui.Cream);
                Ui.Size(packName[i], -1, -1, 1);
                buy[i] = new NeonButton(row.transform, "...", Ui.Gold, () => Buy(k), 26);
                Ui.Size(buy[i].Rt, 62, 200);
            }
            status = Ui.Body(list, "", 22, Ui.Dim);
            Ui.Label(list, "Or earn it", 24, Ui.Teal).gameObject.AddComponent<LayoutElement>().minHeight = 34;
            var earn = Ui.Row(list, 66, 14);
            sideJob = new NeonButton(earn.transform, "FIND A SIDE JOB", Ui.Teal, () => Earn(AnchorKind.SideMission), 24);
            Ui.Size(sideJob.Rt, 62, -1, 1);
            race = new NeonButton(earn.transform, "FIND A RACE", Ui.Teal, () => Earn(AnchorKind.RaceMeet), 24);
            Ui.Size(race.Rt, 62, -1, 1);
            notNow = Ui.Button(list, "NOT NOW", Ui.Dim, () => Close(false), 26, 66);
            foot = Ui.Body(list, "Purchases are optional: every repair, part, paint job and race can be paid with cash you earn in the game. Apple shows the price and asks you to confirm; Ask to Buy and Screen Time limits apply.", 20);
            root.SetActive(false);
        }

        void Open(long shortfall, string reason, Action<bool> done)
        {
            this.shortfall = shortfall;
            this.done = done;
            Opened++;
            string job = string.IsNullOrEmpty(reason) ? Loc.T("This job") : Loc.T(reason);
            need.text = Loc.F("{0} needs {1} more.", job, Ui.Credits((int)Math.Min(int.MaxValue, shortfall)));
            StoreService.RetryProducts();
            StoreService.Changed -= Refresh;
            StoreService.Changed += Refresh;
            root.SetActive(true);
            Refresh();
        }

        void Refresh()
        {
            if (!IsOpen) return;
            CashPacks.ForShortfall(shortfall, packs);
            bool ready = StoreService.Ready && !StoreService.IsBlocked;
            PacksShown = 0;
            for (int i = 0; ready && i < packs.Count && PacksShown < CashPacks.Shown; i++)
            {
                StoreProduct prod = StoreService.Product(packs[i].ProductId);
                if (prod == null) continue;   // Apple doesn't sell this one (yet): skip it
                int slot = PacksShown++;
                var pack = packs[i];
                packId[slot] = pack.ProductId;
                string name = string.IsNullOrEmpty(prod.Title) ? Loc.T(pack.DisplayName) : prod.Title;
                packName[slot].text = name + "   <color=#FFD64D>+" + Ui.Credits(pack.Credits) + "</color>";
                buy[slot].Text.text = prod.Price;   // Apple's own localized price, as given
                buy[slot].Enabled = !StoreService.Busy;
            }
            for (int i = 0; i < CashPacks.Shown; i++) packRow[i].SetActive(i < PacksShown);
            packsHeading.gameObject.SetActive(PacksShown > 0);
            packsBox.gameObject.SetActive(PacksShown > 0);
            sideJob.Enabled = race.Enabled = notNow.Enabled = !StoreService.Busy;

            string line;
            if (StoreService.Busy) line = Loc.T("Waiting for the App Store...");
            else if (!StoreService.Enabled) line = Loc.T("Take a side job or win a race nearby: the cash is out there.");
            else if (StoreService.LastMessage != null) line = StoreService.LastMessage;
            else if (PacksShown == 0) line = StoreService.StatusLine();
            else line = "";
            status.text = line;
            status.gameObject.SetActive(line.Length > 0);
            foot.gameObject.SetActive(StoreService.Enabled);
        }

        void Buy(int slot)
        {
            if (StoreService.Busy || slot < 0 || slot >= PacksShown) return;
            StoreService.Buy(packId[slot], (ok, credits) =>
            {
                if (ok) { Close(true); return; }
                Refresh();
            });
            Refresh();
        }

        void Earn(AnchorKind kind)
        {
            var g = Bootstrap.Instance;
            if (g != null && g.City != null)
            {
                var a = StateAnchors.Nearest(kind, g.City.PlayerPosition);
                if (a != null)
                {
                    g.SetWaypoint(a.Value.Position);
                    g.Hud?.Toast(Loc.F("Waypoint set: {0}.", a.Value.Name), Ui.Teal);
                }
            }
            Close(false);
        }

        void Close(bool ok)
        {
            StoreService.Changed -= Refresh;
            if (root != null) root.SetActive(false);
            var d = done;
            done = null;
            d?.Invoke(ok);
        }

        // MARK: Smoke helpers (taps the way a finger would)

        public void ScriptBuy(int slot) => buy[Mathf.Clamp(slot, 0, CashPacks.Shown - 1)].Click();
        public void ScriptNotNow() => notNow.Click();
        public void ScriptEarnRace() => race.Click();
    }
}
