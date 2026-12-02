using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 Settings › Aiming: the rows the settings screen shows, and the saved preferences behind them (their own
    /// key, `AimPrefs.SaveKey`, written through SaveBridge like the other settings; a new game keeps them).
    /// </summary>
    public static class CombatSettings
    {
        static AimPrefs prefs;
        public static event Action Changed;

        public static AimPrefs Prefs
        {
            get
            {
                if (prefs == null) prefs = AimPrefs.Decode(SaveBridge.Read(AimPrefs.SaveKey));
                return prefs;
            }
        }

        public static void Change(Action<AimPrefs> change)
        {
            var next = Prefs.Clone();
            change(next);
            prefs = next.Normalized();
            SaveBridge.Write(AimPrefs.SaveKey, prefs.Encode());
            Changed?.Invoke();
        }

        /// <summary>Reloads from storage (tests).</summary>
        public static void Reload() { prefs = null; _ = Prefs; Changed?.Invoke(); }

        static NeonSlider hip, ads, shake;
        static Segmented assist, crosshair, colour, adsMode;
        static NeonSwitch snap, autoFire, invert, gyro, haptic;
        static readonly List<Segmented> padRows = new List<Segmented>();
        static readonly string[] PadNames = { "A / Cross", "B / Circle", "X / Square", "Y / Triangle", "LB / L1", "RB / R1", "LT / L2", "RT / R2", "Menu", "View", "L3", "R3", "D-pad up", "D-pad down", "D-pad left", "D-pad right" };
        static readonly int[] PadChoices = { 6, 7, 2, 4, 5, 10, 11, 12, 13, 3 };

        /// <summary>The Aiming section of the settings list.</summary>
        public static void Build(RectTransform list)
        {
            var p = Prefs;
            Ui.Heading(list, "Aiming", Ui.Magenta, 32);
            hip = Ui.Slider(list, "Aim sensitivity (hip)", p.HipSensitivity, v => Change(x => x.HipSensitivity = Mathf.Round(v * 20f) / 20f), AimPrefs.MinSensitivity, AimPrefs.MaxSensitivity);
            ads = Ui.Slider(list, "Aim sensitivity (aimed)", p.AdsSensitivity, v => Change(x => x.AdsSensitivity = Mathf.Round(v * 20f) / 20f), AimPrefs.MinSensitivity, AimPrefs.MaxSensitivity);
            assist = Ui.Choice(list, "Aim assist", new[] { "Off", "Low", "Medium", "High" }, (int)p.Assist, i => Change(x => x.Assist = (AssistLevel)i));
            snap = Ui.Switch(list, "Snap to target when aiming", p.Snap, v => Change(x => x.Snap = v));
            autoFire = Ui.Switch(list, "Auto-fire when on target", p.AutoFire, v => Change(x => x.AutoFire = v));
            invert = Ui.Switch(list, "Invert aim (up/down)", p.InvertY, v => Change(x => x.InvertY = v));
            adsMode = Ui.Choice(list, "Aim button", new[] { "Hold", "Toggle" }, p.AdsToggle ? 1 : 0, i => Change(x => x.AdsToggle = i == 1));
            crosshair = Ui.Choice(list, "Crosshair", new[] { "Dot", "Cross", "Circle", "Chevron" }, (int)p.Crosshair, i => Change(x => x.Crosshair = (CrosshairStyle)i));
            colour = Ui.Choice(list, "Crosshair colour", AimPrefs.CrosshairColourNames, p.CrosshairColour, i => Change(x => x.CrosshairColour = i));
            shake = Ui.Slider(list, "Recoil camera shake", p.RecoilShake, v => Change(x => x.RecoilShake = Mathf.Round(v * 20f) / 20f), 0f, 1.5f);
            gyro = Ui.Switch(list, "Gyro aiming (tilt the phone)", p.Gyro, v => Change(x => x.Gyro = v));
            haptic = Ui.Switch(list, "Haptics on fire", p.HapticFire, v => Change(x => x.HapticFire = v));
            Ui.Body(list, "Aim assist pulls the crosshair gently toward threats (people shooting at you or hunting you), never bystanders. Snap jumps to the nearest one when you start aiming. Gyro aiming adds the phone's tilt while aiming. Reduced motion turns the recoil shake off.", 22);
            Ui.Heading(list, "Controller (combat)", Ui.Magenta, 28);
            padRows.Clear();
            var names = new string[PadChoices.Length];
            for (int i = 0; i < names.Length; i++) names[i] = PadNames[PadChoices[i]];
            foreach (CombatPadAction a in Enum.GetValues(typeof(CombatPadAction)))
            {
                var action = a;
                int idx = Array.IndexOf(PadChoices, p.Pad[(int)a]);
                padRows.Add(Ui.Choice(list, ActionName(a), names, Mathf.Max(0, idx), i => Change(x => x.Remap(action, PadChoices[i]))));
            }
            Ui.Body(list, "Choosing a button another combat action uses swaps the two. While a gun is out, fire replaces run on its trigger and reload replaces punch.", 22);
        }

        public static string ActionName(CombatPadAction a) =>
            a == CombatPadAction.Aim ? "Aim" : a == CombatPadAction.Fire ? "Fire" : a == CombatPadAction.Reload ? "Reload" :
            a == CombatPadAction.Wheel ? "Weapon wheel (hold)" : a == CombatPadAction.Heartline ? Heartline.Name + " (hold)" : "Swap shoulder";

        /// <summary>Settings opened: show the saved values.</summary>
        public static void Refresh()
        {
            if (hip == null) return;
            var p = Prefs;
            hip.Set(p.HipSensitivity); ads.Set(p.AdsSensitivity); assist.Set((int)p.Assist); snap.Set(p.Snap); autoFire.Set(p.AutoFire);
            invert.Set(p.InvertY); adsMode.Set(p.AdsToggle ? 1 : 0); crosshair.Set((int)p.Crosshair); colour.Set(p.CrosshairColour);
            shake.Set(p.RecoilShake); gyro.Set(p.Gyro); haptic.Set(p.HapticFire);
            for (int i = 0; i < padRows.Count; i++) padRows[i].Set(Mathf.Max(0, Array.IndexOf(PadChoices, p.Pad[i])));
        }

        // For the smoke test: the taps a player would make.
        public static void ScriptAssist(int i) => assist?.Click(i);
        public static void ScriptToggleAutoFire() => autoFire?.Toggle();
        public static void ScriptCrosshair(int i) => crosshair?.Click(i);
        public static void ScriptColour(int i) => colour?.Click(i);
        public static void ScriptAdsMode(int i) => adsMode?.Click(i);
        public static bool Built => hip != null;
    }

    /// <summary>
    /// Round 9 gun shop (anchor GunShop): the one-time carry permit, then every standard weapon by class (never the
    /// rares), ammo, attachments for the weapon you pick, body armour, and Heartline training (meter upgrades).
    /// </summary>
    public sealed class CombatShop
    {
        public readonly Fader Fader;
        readonly RectTransform list;
        readonly UnityEngine.UI.Text title, cash, note;
        Func<PlayerProgress> progress;
        Func<CombatState> state;
        Action changed;
        WeaponID? picked;
        public bool IsOpen => Fader.Shown;
        public event Action Closed;
        public string ShopName { get; private set; } = "";

        public CombatShop(RectTransform parent)
        {
            var root = Ui.Rect("GunShop", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -40));
            Ui.Dimmer(root, 0.6f);
            var panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Sunset);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100, 690));
            title = Ui.Label(panel.rectTransform, "GUN SHOP", 40, Ui.Sunset);
            Ui.Place(title.rectTransform, new Vector2(0, 1), new Vector2(40, -20), new Vector2(640, 60));
            cash = Ui.Label(panel.rectTransform, "", 30, Ui.Gold, TextAnchor.MiddleRight);
            Ui.Place(cash.rectTransform, new Vector2(1, 1), new Vector2(-230, -24), new Vector2(300, 56));
            var done = Ui.Button(panel.rectTransform, "DONE", Ui.Sunset, Close, 28);
            Ui.Place(done.Rt, new Vector2(1, 1), new Vector2(-30, -20), new Vector2(180, 66));
            note = Ui.Label(panel.rectTransform, "", 22, Ui.Sunset, TextAnchor.MiddleCenter, false);
            Ui.Place(note.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(1000, 34));
            var body = Ui.Rect("Body", panel.rectTransform);
            Ui.Stretch(body, 40, 40, 96, 50);
            list = Ui.Scroll(body, 12, 4);
        }

        public void Open(string name, Func<PlayerProgress> progress, Func<CombatState> state, Action changed)
        {
            this.progress = progress; this.state = state; this.changed = changed;
            ShopName = name;
            title.text = name.ToUpperInvariant();
            note.text = "";
            Rebuild();
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
        }

        public void Close()
        {
            if (!Fader.Shown) return;
            Fader.Show(false);
            Closed?.Invoke();
        }

        public void Tick(float dt) => Fader.Tick(dt);

        void Say(GunShopRules.Result r, string ok)
        {
            note.text = Loc.T(r == GunShopRules.Result.Ok ? ok : r == GunShopRules.Result.NeedPermit ? "You need a carry permit first."
                : r == GunShopRules.Result.TooPoor ? "Not enough cash." : r == GunShopRules.Result.AlreadyOwned ? "You already have that."
                : r == GunShopRules.Result.Full ? "You can't carry any more." : r == GunShopRules.Result.DoesNotFit ? "That doesn't fit this weapon." : "Not for sale here.");
            if (r == GunShopRules.Result.Ok) { Haptics.Success(); changed?.Invoke(); }
            Rebuild();
        }

        void Rebuild()
        {
            var p = progress(); var s = state();
            cash.text = Ui.Credits(p.Credits);
            Ui.Clear(list);
            if (!s.Permit)
            {
                Ui.Heading(list, "Carry permit", Ui.Gold, 30);
                Ui.Body(list, "Selling you a gun needs a carry permit on file. It's a one-time fee. Melee and armour don't need one.", 22);
                Ui.Button(list, Loc.F("BUY PERMIT  ·  {0}", Ui.Credits(GunShopRules.PermitPrice)), Ui.Gold, () => Say(GunShopRules.BuyPermit(progress(), state()), "Permit on file. Welcome."), 26, 66);
            }
            else Ui.Body(list, "Carry permit: on file.", 22, Ui.Good);

            Ui.Heading(list, "Armour", Ui.Teal, 28);
            Ui.Button(list, Loc.F("BODY ARMOUR ({0}/{1})  ·  {2}", s.Armor, GunShopRules.ArmorFull, Ui.Credits(GunShopRules.ArmorPrice)), Ui.Teal,
                      () => Say(GunShopRules.BuyArmor(progress(), state()), "Armour on."), 24, 60);

            WeaponClass? lastClass = null;
            foreach (var w in Arms.Standard)
            {
                var info = Arms.Info(w);
                if (info.Class != lastClass) { Ui.Heading(list, Arms.ClassName(info.Class), Ui.Sunset, 28); lastClass = info.Class; }
                var weapon = w;
                if (s.Owns(w))
                {
                    var row = Ui.Row(list, 60);
                    Ui.Size(Ui.Label(row.transform, $"{info.Maker} {Loc.T(info.Model)}  ·  {(info.IsMelee ? Loc.T("owned") : s.AmmoOf(w) + "/" + s.AmmoCap(w))}", 22, Ui.Cream), -1, -1, 1);
                    if (!info.IsMelee)
                    {
                        Ui.Size(Ui.Button(row.transform, Loc.F("AMMO +{0}  ·  {1}", w.Spec().AmmoPack, Ui.Credits(w.Spec().AmmoPrice)), Ui.Teal, () => Say(GunShopRules.BuyAmmo(progress(), state(), weapon), "Ammo bought."), 20, 56).Rt, 56, 300);
                        Ui.Size(Ui.Button(row.transform, "PARTS", Ui.Violet, () => { picked = weapon; Rebuild(); }, 20, 56).Rt, 56, 120);
                    }
                    if (picked == w && !info.IsMelee)
                        foreach (var a in Arms.AllAttachments)
                        {
                            if (!Arms.FitsOn(w, a)) continue;
                            var att = a;
                            bool has = (s.AttachmentsOf(w) & a) != 0;
                            Ui.Button(list, has ? Loc.F("{0}: fitted", Loc.T(Arms.Name(a))) : Loc.F("{0} ({1})  ·  {2}", Loc.T(Arms.Name(a)), Loc.T(Arms.Effect(a)), Ui.Credits(Arms.Price(a))),
                                      has ? Ui.Dim : Ui.Violet, () => Say(GunShopRules.BuyAttachment(progress(), state(), weapon, att), "Fitted."), 20, 54);
                        }
                }
                else
                {
                    Ui.Button(list, $"{info.Maker} {Loc.T(info.Model)}  ·  {Ui.Credits(w.Spec().Price)}", s.Permit || info.IsMelee ? Ui.Sunset : Ui.Dim,
                              () => Say(GunShopRules.BuyWeapon(progress(), state(), weapon), "Bought. It's yours."), 22, 58);
                    Ui.Body(list, w.Pitch(), 20);
                }
            }

            Ui.Heading(list, Loc.F("{0} training", Heartline.Name), new Color(1f, 0.32f, 0.4f), 28);
            int lvl = s.HeartlineLevel, price = HeartlineRules.UpgradePrice(lvl);
            Ui.Body(list, Loc.F("Range time with an instructor. Level {0}: {1} s of focus, {2} tags.", lvl, HeartlineRules.Seconds(lvl), HeartlineRules.Tags(lvl)), 22);
            if (price > 0)
                Ui.Button(list, Loc.F("TRAIN TO LEVEL {0}  ·  {1}", lvl + 1, Ui.Credits(price)), new Color(1f, 0.32f, 0.4f),
                          () => { bool ok = HeartlineRules.Upgrade(progress(), state()); note.text = Loc.T(ok ? "Training done." : "Not enough cash."); if (ok) changed?.Invoke(); Rebuild(); }, 22, 58);
            Ui.Body(list, "Rare pieces aren't sold anywhere. People say they turn up in big houses, up in the mountains and in places nobody looks.", 20, Ui.Dim);
        }

        // Smoke test taps.
        public void ScriptBuyPermit() => Say(GunShopRules.BuyPermit(progress(), state()), "Permit on file. Welcome.");
        public void ScriptBuy(WeaponID w) => Say(GunShopRules.BuyWeapon(progress(), state(), w), "Bought. It's yours.");
        public void ScriptAttach(WeaponID w, Attachment a) => Say(GunShopRules.BuyAttachment(progress(), state(), w, a), "Fitted.");
        public string Note => note.text;
    }
}
