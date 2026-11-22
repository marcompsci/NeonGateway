using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 4 preview renders of Port Aurora (added to Shots.All): each neighbourhood at street level, the
    /// expressway, the coast and the port, an aerial view, golden hour, the morning marine layer and night.
    /// World coordinates: x = column × 10 + 5, z = (63 − row) × 10 + 5 for a tile's centre.
    /// </summary>
    public static class WorldShots
    {
        static Vector3 T(float col, float row, float y) => new Vector3(col * 10f + 5f, y, (63f - row) * 10f + 5f);

        static Shots.Shot S(string name, float hour, Vector3 eye, Vector3 at, float fov)
            => new Shots.Shot { Name = name, Hour = hour, Build = (root, sky) => { sky.UpdateLamps(eye); return (eye, at, fov); } };

        public static void Add(List<Shots.Shot> list)
        {
            // The whole city from over the bay, late morning.
            list.Add(S("world_aerial_day", 11.5f, new Vector3(-180f, 300f, -330f), new Vector3(640f, 0f, 380f), 55f));
            // Lantern Heights: up Marlin Street between the Victorian rows (the rows step up the hill).
            list.Add(S("world_hills", 16.2f, T(10.2f, 15.6f, 1.7f), T(10.5f, 3f, 9f), 58f));
            list.Add(S("world_victorians", 10.2f, T(12.9f, 11.2f, 1.6f), T(16f, 6.5f, 6f), 55f));
            // Paloma Hills: Calle Lucero, bungalows and jacarandas.
            list.Add(S("world_paloma", 15.0f, T(74.4f, 26.5f, 1.7f), T(74.4f, 12f, 4f), 58f));
            // Aurora Center: east along Harbor Avenue between the towers.
            list.Add(S("world_downtown", 13.5f, T(36.5f, 36.6f, 1.7f), T(62f, 35f, 34f), 60f));
            // Brisa Boulevard toward the pier and the wheel.
            list.Add(S("world_boulevard", 17.4f, T(67f, 37.4f, 1.8f), T(110f, 35.5f, 9f), 58f));
            list.Add(S("world_diner", 20.1f, T(89f, 36.3f, 1.6f), T(85.5f, 32.5f, 4f), 55f));
            // The expressway, eastbound.
            list.Add(S("world_expressway", 12.5f, T(43f, 47.7f, 1.5f), T(70f, 47.5f, 4f), 60f));
            // The coast: the beach, the pier and the wheel; then south to the bridge.
            list.Add(S("world_coast", 18.6f, T(105f, 44f, 1.8f), T(115f, 35f, 12f), 58f));
            list.Add(S("world_bridge", 17.8f, T(104f, 30f, 3f), new Vector3(1350f, 60f, -700f), 52f));
            // Ironside Terminal: cranes and the ship from Tide Road.
            list.Add(S("world_port", 15.0f, T(44f, 52.4f, 2.0f), T(52f, 61f, 20f), 60f));
            // Golden hour from Ember Hill, looking south over downtown to the bay.
            list.Add(S("world_golden_hour", 19.25f, T(52f, 17f, 46f), new Vector3(760f, 0f, -60f), 55f));
            // Morning marine layer over the wharf and the bay.
            list.Add(S("world_morning_fog", 7.3f, T(80f, 51.5f, 6f), new Vector3(850f, 10f, -300f), 58f));
            // Night downtown and on the boulevard.
            list.Add(S("world_night", 22.4f, T(37f, 36.4f, 1.8f), T(60f, 35f, 22f), 60f));
            list.Add(S("world_night_boulevard", 21.6f, T(70f, 37.6f, 1.8f), T(100f, 34f, 10f), 58f));

            // Round 5: the Sundial wheel (turning, gondolas level, bulbs chasing) by night and by day; the sky at
            // sunset; the bay's water; the far shore's lights, the bridge traffic and beacons; a storm with lightning;
            // the harbour boats.
            list.Add(Wheel("world_pier_wheel", 21.4f, new Vector3(-62f, -12f, 16f)));
            list.Add(Wheel("world_pier_day", 16.4f, new Vector3(-48f, -15f, -44f)));
            list.Add(S("world_clouds_sunset", 19.4f, T(52f, 17f, 46f), T(52f, 17f, 46f) + new Vector3(-400f, 90f, 330f), 62f));
            list.Add(S("world_clouds_day", 14.5f, T(52f, 17f, 46f), T(52f, 17f, 46f) + new Vector3(200f, 140f, 400f), 64f));
            list.Add(S("world_bay_water", 11.2f, new Vector3(520f, 4f, -40f), new Vector3(760f, -2f, -420f), 55f));
            list.Add(S("world_bay_dusk", 19.6f, new Vector3(520f, 6f, -40f), new Vector3(300f, 0f, -500f), 55f));
            list.Add(new Shots.Shot
            {
                Name = "world_night_skyline", Hour = 22.2f,
                Build = (root, sky) =>
                {
                    float W = NeonCore.District.PortAurora.Cols * 10f;
                    var eye = new Vector3(W - 160f, 22f, -60f);
                    CityBuilder.Last?.TickNeon(sky.Night, 12.3f);
                    sky.UpdateLamps(eye);
                    return (eye, new Vector3(W + 260f, 70f, -1150f), 50f);
                },
            });
            list.Add(new Shots.Shot
            {
                Name = "world_storm", Hour = 16f,
                Build = (root, sky) =>
                {
                    var eye = T(67f, 37.4f, 1.8f); var at = T(110f, 35.5f, 14f);
                    var weather = new WeatherView(root, CityBuilder.Last, sky);
                    weather.PlaceForShot(eye, at);
                    sky.HoldLightning = true;
                    sky.ForceLightning(1.2f);
                    sky.SetHour(16f);
                    return (eye, at, 60f);
                },
            });
            list.Add(new Shots.Shot
            {
                Name = "world_harbour", Hour = 15.5f,
                Build = (root, sky) =>
                {
                    var c = CityBuilder.Last;
                    var spot = c != null ? c.HarbourSpot : new Vector3(300f, 0f, 60f);
                    c?.TickNeon(sky.Night, 4.2f);
                    var eye = spot + new Vector3(-30f, 9f, -26f);
                    sky.UpdateLamps(eye);
                    return (eye, spot + new Vector3(4f, 0f, 6f), 55f);
                },
            });
        }

        static Shots.Shot Wheel(string name, float hour, Vector3 offset)
            => new Shots.Shot
            {
                Name = name, Hour = hour,
                Build = (root, sky) =>
                {
                    var c = CityBuilder.Last;
                    var hub = c != null ? c.WheelHub : new Vector3(1100f, 18f, 350f);
                    c?.TickNeon(sky.Night, 37f);
                    var eye = hub + offset;
                    if (eye.y < 1.7f) eye.y = 1.7f;
                    sky.UpdateLamps(eye);
                    return (eye, hub + Vector3.down * 2f, 55f);
                },
            };
    }
}
