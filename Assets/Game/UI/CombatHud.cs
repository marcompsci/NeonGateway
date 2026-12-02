using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 combat HUD, on the main HUD: the crosshair (dot, cross, circle or chevron in the chosen colour; its gap
    /// opens with the weapon's spread, it tightens when aimed and goes red over a threat), a hit marker (bigger on a
    /// takedown), the weapon and its rounds (magazine / reserve) with a reload bar, armour under the health bar, the
    /// Heartline meter, tag markers on the people tagged in Heartline, a faint red edge when hurt, and the subtle
    /// "sirens" clock after violence in a hood. Text only changes when its value does (no allocation per frame).
    /// </summary>
    public sealed class CombatHud
    {
        public readonly RectTransform Root;
        readonly RectTransform cross;
        readonly Image[] ticks = new Image[4];
        readonly Image dot, ring, chevL, chevR;
        readonly RectTransform hitRt;
        readonly Image[] hit = new Image[4];
        readonly Text weaponName, ammo, reserveText, sirens, sirensTime, prompt;
        /// <summary>Number strings made once (the ammo and the sirens clock never build strings in a firefight).</summary>
        static readonly string[] Numbers = MakeNumbers(1000);
        static readonly string[] Clock = MakeClock(301);
        static string[] MakeNumbers(int n) { var a = new string[n]; for (int i = 0; i < n; i++) a[i] = i.ToString(); return a; }
        static string[] MakeClock(int n) { var a = new string[n]; for (int i = 0; i < n; i++) a[i] = (i / 60) + ":" + (i % 60).ToString("00"); return a; }
        static string Num(int n) => n >= 0 && n < Numbers.Length ? Numbers[n] : n.ToString();
        readonly Image reloadBar, reloadBack, armor, armorBack, meter, meterBack, hurt;
        readonly RectTransform[] tagRt = new RectTransform[HeartlineRules.MaxTags];
        readonly RectTransform weaponBlock;
        float hitT, hurtT;
        bool hitKill;
        int shownMag = -1, shownReserve = -1, shownSirens = -1;
        WeaponID? shownWeapon;
        string shownPrompt;
        public bool CrosshairShown => cross.gameObject.activeSelf;
        public bool HitMarkerShown => hitRt.gameObject.activeSelf;
        public string AmmoText => ammo.text + " / " + reserveText.text;
        public string SirensText => sirens.gameObject.activeSelf ? sirens.text + " " + sirensTime.text : "";
        public float MeterShown => meter.fillAmount;
        public Color CrosshairColour { get; private set; }

        public CombatHud(RectTransform hudRoot)
        {
            Root = Ui.Rect("Combat", hudRoot);
            Ui.Stretch(Root);
            // Crosshair at the screen centre.
            cross = Ui.Rect("Crosshair", Root);
            Ui.Place(cross, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80, 80));
            for (int i = 0; i < 4; i++) ticks[i] = Img(cross, "Tick" + i, Color.white);
            dot = Img(cross, "Dot", Color.white); dot.sprite = Ui.Circle;
            Ui.Place(dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6, 6));
            ring = Img(cross, "Ring", Color.white); ring.sprite = Ui.CircleRing;
            chevL = Img(cross, "ChevL", Color.white); chevR = Img(cross, "ChevR", Color.white);
            hitRt = Ui.Rect("Hit", Root);
            Ui.Place(hitRt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60, 60));
            for (int i = 0; i < 4; i++)
            {
                hit[i] = Img(hitRt, "HitTick" + i, Color.white);
                var rt = hit[i].rectTransform;
                float a = 45f + 90f * i;
                rt.anchoredPosition = Quaternion.Euler(0, 0, a) * new Vector3(16, 0, 0);
                rt.sizeDelta = new Vector2(14, 3);
                rt.localRotation = Quaternion.Euler(0, 0, a);
            }
            hitRt.gameObject.SetActive(false);

            // Weapon block: right side, above the buttons.
            weaponBlock = Ui.Rect("Weapon", Root);
            Ui.Place(weaponBlock, new Vector2(1, 0), new Vector2(-40, 430), new Vector2(360, 90));
            weaponBlock.pivot = new Vector2(1, 0);
            weaponName = Ui.Label(weaponBlock, "", 24, Ui.Cream, TextAnchor.UpperRight);
            Ui.Place(weaponName.rectTransform, new Vector2(1, 1), Vector2.zero, new Vector2(360, 30));
            weaponName.rectTransform.pivot = new Vector2(1, 1);
            ammo = Ui.Label(weaponBlock, "", 40, Ui.Teal, TextAnchor.UpperRight);
            Ui.Place(ammo.rectTransform, new Vector2(1, 1), new Vector2(-110, -28), new Vector2(250, 48));
            ammo.rectTransform.pivot = new Vector2(1, 1);
            reserveText = Ui.Label(weaponBlock, "", 28, Ui.Dim, TextAnchor.UpperRight);
            Ui.Place(reserveText.rectTransform, new Vector2(1, 1), new Vector2(0, -36), new Vector2(100, 40));
            reserveText.rectTransform.pivot = new Vector2(1, 1);
            reloadBack = Ui.Panel(weaponBlock, "ReloadBack", new Color(0, 0, 0, 0.5f), null, false);
            Ui.Place(reloadBack.rectTransform, new Vector2(1, 0), new Vector2(0, 0), new Vector2(200, 8));
            reloadBack.rectTransform.pivot = new Vector2(1, 0);
            reloadBar = Fill(reloadBack.rectTransform, Ui.Sunset);

            // Armour under the health bar; the Heartline meter under that.
            armorBack = Ui.Panel(Root, "ArmorBack", new Color(0, 0, 0, 0.5f), null, false);
            Ui.Place(armorBack.rectTransform, new Vector2(0, 1), new Vector2(36, -304), new Vector2(190, 12));
            armor = Fill(armorBack.rectTransform, new Color(0.55f, 0.75f, 1f));
            meterBack = Ui.Panel(Root, "HeartlineBack", new Color(0, 0, 0, 0.5f), null, false);
            Ui.Place(meterBack.rectTransform, new Vector2(0, 1), new Vector2(36, -322), new Vector2(190, 10));
            meter = Fill(meterBack.rectTransform, new Color(1f, 0.32f, 0.38f));

            // The sirens clock: small and dim, under the job panel.
            sirens = Ui.Label(Root, "Sirens in", 22, new Color(0.75f, 0.8f, 1f, 0.7f), TextAnchor.MiddleRight, false);
            Ui.Place(sirens.rectTransform, new Vector2(0.5f, 1), new Vector2(-40, -128), new Vector2(240, 30));
            sirensTime = Ui.Label(sirens.rectTransform, "", 22, new Color(0.75f, 0.8f, 1f, 0.7f), TextAnchor.MiddleLeft, false);
            Ui.Place(sirensTime.rectTransform, new Vector2(1, 0.5f), new Vector2(8, 0), new Vector2(90, 30));
            sirensTime.rectTransform.pivot = new Vector2(0, 0.5f);
            sirens.gameObject.SetActive(false);
            prompt = Ui.Label(Root, "", 26, Ui.Gold, TextAnchor.MiddleCenter);
            Ui.Place(prompt.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 210), new Vector2(700, 36));

            for (int i = 0; i < tagRt.Length; i++)
            {
                var img = Img(Root, "Tag" + i, new Color(1f, 0.25f, 0.2f, 0.95f));
                tagRt[i] = img.rectTransform;
                tagRt[i].sizeDelta = new Vector2(22, 22);
                tagRt[i].localRotation = Quaternion.Euler(0, 0, 45);
                tagRt[i].anchorMin = tagRt[i].anchorMax = Vector2.zero;
                img.gameObject.SetActive(false);
            }
            hurt = Img(Root, "Hurt", new Color(0.8f, 0.05f, 0.05f, 0f));
            hurt.sprite = Ui.Glow;
            Ui.Stretch(hurt.rectTransform, -200, -200, -200, -200);
            hurt.transform.SetAsFirstSibling();
        }

        static Image Img(Transform parent, string name, Color c)
        {
            var rt = Ui.Rect(name, parent);
            var i = rt.gameObject.AddComponent<Image>();
            i.color = c;
            i.raycastTarget = false;
            return i;
        }

        static Image Fill(RectTransform back, Color c)
        {
            var rt = Ui.Rect("Fill", back);
            Ui.Stretch(rt, 2, 2, 2, 2);
            var i = rt.gameObject.AddComponent<Image>();
            i.sprite = Ui.Rounded; i.type = Image.Type.Filled; i.fillMethod = Image.FillMethod.Horizontal;
            i.color = c; i.raycastTarget = false;
            return i;
        }

        public void HitMarker(bool kill) { hitT = kill ? 0.35f : 0.16f; hitKill = kill; }
        public void Hurt(float amount) => hurtT = Mathf.Min(1f, hurtT + amount * 0.04f + 0.15f);

        /// <summary>The interaction line (RAID THE STASH, OPEN THE CASE...) or null.</summary>
        public void Prompt(string text)
        {
            if (text == shownPrompt) return;
            shownPrompt = text;
            prompt.text = text == null ? "" : Loc.T(text);
            prompt.gameObject.SetActive(text != null);
        }

        public void Sirens(double secondsLeft)
        {
            int s = secondsLeft > 0 ? Mathf.CeilToInt((float)secondsLeft) : -1;
            if (s == shownSirens) return;
            shownSirens = s;
            sirens.gameObject.SetActive(s > 0);
            if (s > 0) sirensTime.text = s < Clock.Length ? Clock[s] : Clock[Clock.Length - 1];
        }

        public void Tick(float dt, bool armed, bool showCross, WeaponID? weapon, int mag, int reserve, float reload, float spreadPx,
                         bool ads, bool onThreat, AimPrefs prefs, float armorFrac, float meterFrac, bool meterLive)
        {
            // Weapon block.
            weaponBlock.gameObject.SetActive(armed && weapon != null);
            if (weapon != shownWeapon)
            {
                shownWeapon = weapon;
                weaponName.text = weapon is WeaponID w ? Arms.Info(w).Maker + "  " + Loc.T(Arms.Info(w).Model) : "";
                shownMag = shownReserve = -2;
            }
            bool melee = weapon is WeaponID mw && Arms.Info(mw).IsMelee;
            if (mag != shownMag || reserve != shownReserve)
            {
                shownMag = mag; shownReserve = reserve;
                ammo.text = melee ? "" : Num(mag);
                reserveText.text = melee ? "" : Num(reserve);
                ammo.color = mag == 0 ? Ui.Danger : Ui.Teal;
            }
            reloadBack.gameObject.SetActive(reload >= 0f && reload < 1f);
            if (reload >= 0f) reloadBar.fillAmount = reload;

            // Crosshair.
            cross.gameObject.SetActive(showCross);
            if (showCross)
            {
                var c = Ui.ToColor(AimPrefs.CrosshairColours[prefs.CrosshairColour]);
                if (onThreat) c = new Color(1f, 0.3f, 0.28f);
                CrosshairColour = c;
                float gap = Mathf.Clamp(spreadPx, 3f, 60f);
                var style = prefs.Crosshair;
                for (int i = 0; i < 4; i++)
                {
                    ticks[i].enabled = style == CrosshairStyle.Cross;
                    if (!ticks[i].enabled) continue;
                    ticks[i].color = c;
                    var rt = ticks[i].rectTransform;
                    bool vert = i % 2 == 1;
                    float sgn = i < 2 ? 1f : -1f;
                    rt.sizeDelta = vert ? new Vector2(3, 12) : new Vector2(12, 3);
                    rt.anchoredPosition = vert ? new Vector2(0, sgn * (gap + 6)) : new Vector2(sgn * (gap + 6), 0);
                }
                dot.enabled = style != CrosshairStyle.Chevron;
                dot.color = c;
                ring.enabled = style == CrosshairStyle.Circle;
                if (ring.enabled) { ring.color = c; ring.rectTransform.sizeDelta = Vector2.one * (gap * 2f + 10f); }
                chevL.enabled = chevR.enabled = style == CrosshairStyle.Chevron;
                if (chevL.enabled)
                {
                    chevL.color = chevR.color = c;
                    chevL.rectTransform.sizeDelta = chevR.rectTransform.sizeDelta = new Vector2(14, 3);
                    chevL.rectTransform.anchoredPosition = new Vector2(-5 - gap * 0.3f, -6 - gap * 0.3f);
                    chevR.rectTransform.anchoredPosition = new Vector2(5 + gap * 0.3f, -6 - gap * 0.3f);
                    chevL.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                    chevR.rectTransform.localRotation = Quaternion.Euler(0, 0, -45);
                }
                cross.localScale = Vector3.one * (ads ? 0.85f : 1f);
            }
            if (hitT > 0f)
            {
                hitT -= dt;
                if (!hitRt.gameObject.activeSelf) hitRt.gameObject.SetActive(true);
                var hc = hitKill ? new Color(1f, 0.35f, 0.3f) : Color.white;
                for (int i = 0; i < 4; i++) hit[i].color = hc;
                hitRt.localScale = Vector3.one * (hitKill ? 1.35f : 1f);
                if (hitT <= 0f) hitRt.gameObject.SetActive(false);
            }

            armorBack.gameObject.SetActive(armorFrac > 0.001f);
            armor.fillAmount = armorFrac;
            meter.fillAmount = meterFrac;
            meter.color = meterLive ? new Color(1f, 0.32f, 0.38f) : new Color(1f, 0.32f, 0.38f, 0.55f);
            hurtT = Mathf.MoveTowards(hurtT, 0f, dt * 0.8f);
            hurt.color = new Color(0.8f, 0.05f, 0.05f, hurtT * 0.45f);
        }

        /// <summary>Tag markers at screen points (canvas units); count beyond the given are hidden.</summary>
        public void Tags(Vector2[] screen, int count, float canvasScale)
        {
            for (int i = 0; i < tagRt.Length; i++)
            {
                bool on = i < count;
                if (tagRt[i].gameObject.activeSelf != on) tagRt[i].gameObject.SetActive(on);
                if (on) tagRt[i].anchoredPosition = screen[i] / Mathf.Max(0.01f, canvasScale);
            }
        }

        public void SetVisible(bool on) { if (Root.gameObject.activeSelf != on) Root.gameObject.SetActive(on); }
    }
}
