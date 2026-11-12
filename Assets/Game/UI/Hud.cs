using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>Heads-up display: clock, health bar, wanted level, speedometer and short toasts.</summary>
    public sealed class Hud
    {
        readonly Text clock, speed, wanted, toast;
        readonly Image health;
        float toastTime;

        public Hud(RectTransform root)
        {
            var safe = root.Find("Safe") as RectTransform ?? root;
            clock = Label(safe, "Clock", new Vector2(0, 1), new Vector2(24, -18), 30, TextAnchor.UpperLeft);
            wanted = Label(safe, "Wanted", new Vector2(1, 1), new Vector2(-24, -18), 34, TextAnchor.UpperRight);
            wanted.color = new Color(1f, 0.82f, 0.25f);
            speed = Label(safe, "Speed", new Vector2(1, 0), new Vector2(-330, 30), 44, TextAnchor.LowerRight);
            toast = Label(safe, "Toast", new Vector2(0.5f, 1), new Vector2(0, -70), 30, TextAnchor.UpperCenter);
            toast.color = new Color(0.5f, 1f, 0.95f);
            var bar = new GameObject("HealthBack", typeof(RectTransform)).GetComponent<RectTransform>();
            bar.SetParent(safe, false);
            bar.anchorMin = bar.anchorMax = new Vector2(0, 1);
            bar.pivot = new Vector2(0, 1);
            bar.anchoredPosition = new Vector2(24, -62);
            bar.sizeDelta = new Vector2(220, 12);
            bar.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.45f);
            var fill = new GameObject("Health", typeof(RectTransform)).GetComponent<RectTransform>();
            fill.SetParent(bar, false);
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one; fill.offsetMin = new Vector2(2, 2); fill.offsetMax = new Vector2(-2, -2);
            health = fill.gameObject.AddComponent<Image>();
            health.color = new Color(0.3f, 0.95f, 0.55f);
            health.type = Image.Type.Filled;
            health.fillMethod = Image.FillMethod.Horizontal;
            health.sprite = TouchControls.Circle;
        }

        static Text Label(RectTransform parent, string name, Vector2 anchor, Vector2 pos, int size, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(600, 60);
            var t = go.AddComponent<Text>();
            t.font = TouchControls.Font; t.fontSize = size; t.alignment = align; t.fontStyle = FontStyle.Bold;
            t.color = Color.white; t.raycastTarget = false;
            go.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
            return t;
        }

        public void Show(CityVehicle car, float hour, City city)
        {
            int h = (int)hour, m = (int)((hour - h) * 60);
            clock.text = $"{(h % 12 == 0 ? 12 : h % 12)}:{m:00} {(h < 12 ? "AM" : "PM")}";
            speed.text = car != null ? $"{Mathf.RoundToInt(Units.Speed(car.State.Speed) * 3.6f)} <size=24>km/h</size>" : "";
            speed.supportRichText = true;
            health.fillAmount = Mathf.Clamp01((float)(city.Health / City.MaxHealth));
            int stars = Mathf.Clamp(city.Pursuit.Heat.Stars, 0, 5);
            wanted.text = stars > 0 ? new string('★', stars) + new string('☆', 5 - stars) : "";
            if (toastTime > 0) { toastTime -= Time.deltaTime; toast.color = new Color(toast.color.r, toast.color.g, toast.color.b, Mathf.Clamp01(toastTime)); }
            else toast.text = "";
        }

        public void Toast(string text)
        {
            toast.text = text;
            toastTime = 2.5f;
        }

        public void Events(List<CityEvent> events)
        {
            foreach (var e in events)
            {
                string s = e.ToString();
                if (s.Contains("Entered")) Toast(s.Contains("True") || s.Contains("stolen: true") ? "Stolen ride" : "Your ride");
            }
        }
    }
}
