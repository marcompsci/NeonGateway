using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 (phase 22): place icons on the maps (homes, shops, jobs, food, the gym, courts, fishing, the car meet,
    /// garages, the paint bay, taxi stands), drawn under the job and patrol markers and hidden by the map filters. On the
    /// phone's map they are buttons (a tap shows the place's card); on the minimap only the ones inside the circle show.
    /// The icons are pooled; Update allocates nothing.
    /// </summary>
    public sealed partial class MapView
    {
        readonly List<Image> placeIcons = new List<Image>();
        List<MapPlace> places;
        int placeFilters = MapPlaces.AllFilters;
        /// <summary>Phone map: a place icon was tapped (index into the list given to SetPlaces).</summary>
        public event Action<int> PlaceTapped;
        public int PlacesShown { get; private set; }

        public static Icons.Kind IconOf(PlaceKind k)
        {
            switch (k)
            {
                case PlaceKind.Home: return Icons.Kind.House;
                case PlaceKind.Shop: return Icons.Kind.Shop;
                case PlaceKind.Job: return Icons.Kind.Jobs;
                case PlaceKind.Food: return Icons.Kind.Food;
                case PlaceKind.Gym: return Icons.Kind.Gym;
                case PlaceKind.Court: return Icons.Kind.Court;
                case PlaceKind.Fishing: return Icons.Kind.Fish;
                case PlaceKind.CarMeet: return Icons.Kind.CarMeet;
                case PlaceKind.Garage: return Icons.Kind.Garage;
                case PlaceKind.Paint: return Icons.Kind.Paint;
                default: return Icons.Kind.Taxi;
            }
        }

        public static Color ColourOf(PlaceKind k)
        {
            switch (k)
            {
                case PlaceKind.Home: return Ui.MarkerHome;
                case PlaceKind.Shop: return new Color(1f, 0.62f, 0.25f);
                case PlaceKind.Job: return Ui.Gold;
                case PlaceKind.Food: return new Color(1f, 0.45f, 0.5f);
                case PlaceKind.Gym: return new Color(0.62f, 0.5f, 1f);
                case PlaceKind.Court: return new Color(1f, 0.55f, 0.15f);
                case PlaceKind.Fishing: return new Color(0.35f, 0.75f, 1f);
                case PlaceKind.CarMeet: return Ui.Magenta;
                case PlaceKind.Garage: return new Color(0.75f, 0.78f, 0.85f);
                case PlaceKind.Paint: return new Color(0.45f, 1f, 0.6f);
                default: return new Color(1f, 0.85f, 0.15f);
            }
        }

        /// <summary>The places to draw and the filters (bit per PlaceKind).</summary>
        public void SetPlaces(List<MapPlace> list, int filters)
        {
            places = list;
            placeFilters = filters;
            int n = list?.Count ?? 0;
            float iconSize = rotating ? 20 : 28;
            while (placeIcons.Count < n)
            {
                int index = placeIcons.Count;
                var img = Icons.Add(content, Icons.Kind.Dot, Color.white, iconSize);
                img.gameObject.name = "Place";
                img.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
                // Above the tiles, below the homes, jobs, patrols and the player.
                img.rectTransform.SetSiblingIndex(map.GetSiblingIndex() + 1);
                if (!rotating)
                {
                    img.raycastTarget = true;
                    var b = img.gameObject.AddComponent<Button>();
                    b.transition = Selectable.Transition.None;
                    b.onClick.AddListener(() => PlaceTapped?.Invoke(index));
                    img.gameObject.AddComponent<PressScale>();
                }
                img.gameObject.SetActive(false);
                placeIcons.Add(img);
            }
            for (int i = 0; i < placeIcons.Count; i++)
            {
                if (i >= n) { placeIcons[i].gameObject.SetActive(false); continue; }
                var p = list[i];
                placeIcons[i].sprite = Icons.Get(IconOf(p.Kind));
                placeIcons[i].color = ColourOf(p.Kind);
            }
        }

        void UpdatePlaces(Vec2 me, float cos, float sin)
        {
            PlacesShown = 0;
            if (places == null) return;
            float r = size * 0.5f - 10;
            for (int i = 0; i < placeIcons.Count; i++)
            {
                var go = placeIcons[i].gameObject;
                bool on = i < places.Count && MapPlaces.Shown(placeFilters, places[i].Kind);
                Vector2 at = Vector2.zero;
                if (on)
                {
                    at = Local(places[i].At, me, cos, sin);
                    if (rotating && at.sqrMagnitude > r * r) on = false;
                }
                if (go.activeSelf != on) go.SetActive(on);
                if (!on) continue;
                placeIcons[i].rectTransform.anchoredPosition = at;
                PlacesShown++;
            }
        }

        /// <summary>For the smoke test: a tap on place icon `i`.</summary>
        public void ScriptTapPlace(int i) => PlaceTapped?.Invoke(i);
    }
}
