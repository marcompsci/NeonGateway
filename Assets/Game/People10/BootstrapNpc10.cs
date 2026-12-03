using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 NPC life, wired into the street loop. GameFeatures.cs calls InitNpc10 / ResetNpc10 / CloseNpc10 /
    /// StepNpc10 / LateNpc10; BootstrapAnimation.PosePedestrian calls PoseNpc10 for each pedestrian after the crowd
    /// director. The first PoseNpc10 of a frame gathers what the street knows (camera, player, car, weather, outfit).
    /// </summary>
    public sealed partial class Bootstrap
    {
        public NpcLife10 Npc10 { get; private set; }
        public SpeechBubbles10 Bubbles10 { get; private set; }
        bool npc10Begun;
        float npc10OutfitT;
        Outfit npc10Outfit;
        bool npc10HasOutfit;
        PlayerProfile npc10Profile;

        partial void InitNpc10()
        {
            Bubbles10 = new SpeechBubbles10(world);
            Npc10 = new NpcLife10(Bubbles10);
            NpcVoice.Bubbles = Bubbles10;
            NpcVoice.Life = Npc10;
            InitLife11();   // Round 11 (People10/StreetLife11.cs): People settings, racers' engines, the meet's crowd
        }

        partial void ResetNpc10()
        {
            Npc10?.Reset();
            npc10Begun = false;
            ResetLife11();   // Round 11
        }

        partial void CloseNpc10()
        {
            Npc10?.Reset();
            if (City != null && City.Crowd != null && ReferenceEquals(City.Crowd.PaceHook, Npc10)) City.Crowd.PaceHook = null;
        }

        partial void StepNpc10(List<CityEvent> events)
        {
            if (Npc10 == null || City == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if ((e.Kind == CityEventKind.Impact && e.Amount > 0.4) || e.Kind == CityEventKind.Wrecked)
                    Npc10.Crash(Units.ToWorld(City.PlayerPosition));
            }
        }

        partial void LateNpc10(float dt, float realDt)
        {
            npc10Begun = false;
            HumanAnimator.NewFrame10();
            if (Bubbles10 == null) return;
            Bubbles10.Hud = Hud;
            Bubbles10.HighContrast = Hud != null && Hud.HighContrast;
            Bubbles10.ReducedMotion = reducedMotion;
            Bubbles10.Tick(realDt, Camera != null ? Camera.Cam : null);
            LateLife11(dt, realDt);   // Round 11: racers' engines, the meet's crowd
        }

        WeatherFeel Npc10Weather()
        {
            if (WeatherKind8 == WeatherEvent.Heatwave && WeatherStrength8 > 0.3f) return WeatherFeel.Hot;
            if (WeatherKind8 == WeatherEvent.Thunderstorm && WeatherStrength8 > 0.3f) return Weather != null && Weather.Raining ? WeatherFeel.Wet : WeatherFeel.Windy;
            if (Weather != null && Weather.Raining) return WeatherFeel.Wet;
            if (WeatherKind8 == WeatherEvent.MarineFog && WeatherStrength8 > 0.3f) return WeatherFeel.Cold;
            return WeatherFeel.Mild;
        }

        static LineCat Npc10CarKind(VehicleID id)
        {
            switch (id)
            {
                case VehicleID.Bus: return LineCat.CarBus;
                case VehicleID.TowTruck: case VehicleID.FlatbedTow: return LineCat.CarTow;
                case VehicleID.Scooter: return LineCat.CarScooter;
                case VehicleID.Ridgeback: return LineCat.CarVan;
                case VehicleID.HarborPatrol: return LineCat.CarPolice;
            }
            return id.IsMotorcycle() ? LineCat.CarBike : LineCat.None;
        }

        static bool Npc10Fancy(VehicleID id) =>
            id == VehicleID.RazorNoir || id == VehicleID.KestrelMidnight || id == VehicleID.Stormhawk || id == VehicleID.Seabreeze || id == VehicleID.Ombra
            || (id >= VehicleID.Tempesta && !id.IsAircraft() && !id.IsService());

        void BeginNpc10(float dt)
        {
            var cam = Camera != null ? Camera.Cam : null;
            if (cam == null || player == null) return;
            if (City.Crowd != null && !ReferenceEquals(City.Crowd.PaceHook, Npc10)) City.Crowd.PaceHook = Npc10;
            npc10OutfitT -= dt;
            if (npc10OutfitT <= 0f && Session != null && Session.Progress != null)
            {
                npc10OutfitT = 1f;
                var pr = Session.Progress;
                // The worn outfit (no allocation); a save that never picked one is read from the profile once.
                if (pr.Life != null && pr.Life.HasOutfit) { npc10Outfit = pr.Life.Worn; npc10HasOutfit = true; }
                else if (!ReferenceEquals(npc10Profile, pr.Profile)) { npc10Profile = pr.Profile; npc10Outfit = Wardrobe.Current(pr); npc10HasOutfit = true; }
            }
            var fr = new NpcLife10.Frame
            {
                CamPos = cam.transform.position, CamFwd = cam.transform.forward,
                PlayerHead = player.HeadPosition, PlayerFwd = player.Root.transform.forward,
                OnFoot = City.IsOnFoot, Playing = State == Mode.Playing && !Frozen,
                Festival = FestivalOn8, Hour = hour, Weather = Npc10Weather(), Day = CityDay,
                Subtitles = Hud != null && Hud.Subtitles,
                Outfit = npc10Outfit, HasOutfit = npc10HasOutfit,
            };
            var an = player.Animator;
            fr.Combat = (an != null && (an.GunWeight > 0.15f || an.Guarding || an.Punching)) || punchTimer > 0f || City.Standoff.Kind != StandoffKind.None;
            var car = City.CurrentVehicle;
            if (car != null)
            {
                fr.CarSpeed = Mathf.Abs(Units.Speed(car.State.ForwardSpeed));
                fr.CarPos = Units.ToWorld(car.State.Position);
                fr.CarKind = Npc10CarKind(car.Model);
                fr.CarFancy = Npc10Fancy(car.Model);
                fr.CarBeat = car.Spec.MaxIntegrity > 0 && car.Damage > car.Spec.MaxIntegrity * 0.4f;
                fr.Music = Audio != null && Audio.RadioAudible;
            }
            Npc10.SetWeather(fr.Weather);
            Npc10.Begin(fr, dt);
        }

        /// <summary>Round 10: one pedestrian's life (BootstrapAnimation.PosePedestrian calls this after the crowd director).</summary>
        void PoseNpc10(Pedestrian p, HumanView h, HumanMotion motion, float dt)
        {
            if (Npc10 == null) return;
            long before = Npc10MeasureAlloc ? System.GC.GetAllocatedBytesForCurrentThread() : 0L;
            if (!npc10Begun) { npc10Begun = true; BeginNpc10(dt); }
            Npc10.Drive(p.Id, h, motion, dt);
            if (Npc10MeasureAlloc) Npc10Allocated += System.GC.GetAllocatedBytesForCurrentThread() - before;
        }

        // ---- for the smoke test
        public bool Npc10MeasureAlloc;
        public long Npc10Allocated;

        /// <summary>Distinct walking styles among the people drawn now.</summary>
        /// <summary>Distinct walking styles among every person the NPC life knows (in view or not).</summary>
        public int Npc10KnownGaits() => Npc10 != null ? Npc10.DistinctGaits() : 0;

        public int Npc10Gaits()
        {
            int mask = 0;
            foreach (var kv in people)
            {
                var a = kv.Value != null ? kv.Value.Animator : null;
                if (a != null && kv.Value.Root.activeSelf && a.Life10.On) mask |= 1 << (int)a.Life10.Gait;
            }
            int n = 0;
            for (int i = 0; i < 16; i++) if ((mask & (1 << i)) != 0) n++;
            return n;
        }

        /// <summary>The drawn pedestrian nearest the player that is out walking (id, view), or false.</summary>
        public bool Npc10Nearest(out int id, out HumanView view, float minDistance = 2f)
        {
            id = -1; view = null;
            if (player == null) return false;
            float best = float.MaxValue;
            var at = player.DrawnPosition;
            var crowd = City.Crowd.People;
            for (int i = 0; i < crowd.Count; i++)
            {
                var p = crowd[i];
                if (p.Mode != PedestrianMode.Walk || p.Errand != PedestrianErrand.None || !people.TryGetValue(p.Id, out var h) || h == null || !h.Root.activeSelf) continue;
                float d = (h.DrawnPosition - at).sqrMagnitude;
                if (d < minDistance * minDistance || d >= best) continue;
                best = d; id = p.Id; view = h;
            }
            return view != null;
        }

        /// <summary>The simulated position of pedestrian `id` (sim points), or null.</summary>
        public Vec2? Npc10SimPosition(int id)
        {
            var crowd = City.Crowd.People;
            for (int i = 0; i < crowd.Count; i++) if (crowd[i].Id == id) return crowd[i].Position;
            return null;
        }
    }
}
