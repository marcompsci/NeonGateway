using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 4 (animation realism), wired into the street loop. Bootstrap.cs calls these hooks:
    /// InitAnimation at boot, AnimEvents after each sim step, AnimHoldsInput while a body is busy
    /// (getting in or out, getting up), and the Pose* methods in place of posing people directly.
    /// Here: vehicle entry and exit (VehicleTransition), the driver and rider fed with the car's
    /// forces, punches that land on someone (their reaction meets the fist), people knocked down
    /// falling the way they were hit, the knocked-out and busted player, crowd reactions to crashes
    /// and shots, camera shake from impacts, officers that stand and point instead of running on the
    /// spot, and ambient sitters on any seats the world registers.
    /// </summary>
    public sealed partial class Bootstrap
    {
        readonly VehicleTransition ride = new VehicleTransition();
        System.Func<Vector3, float> groundFn;
        bool playerKnocked, playerBusted;
        readonly List<HumanView> sitters = new List<HumanView>(8);
        readonly List<int> sitterSeat = new List<int>(8);

        /// <summary>The crowd's dodges and startles, transitions finished (the smoke test reads these).</summary>
        public int AnimDodges => crowdLife.Dodges;
        public int AnimStartles => crowdLife.Startles;
        public int AnimTransitions => ride.Completed;
        public bool AnimTransitionActive => ride.Active;
        public HumanView PlayerView => player;
        public CrowdDirector CrowdLife => crowdLife;

        /// <summary>A body is busy (getting in or out of a vehicle, getting up): the controls wait.</summary>
        public bool AnimHoldsInput => ride.Active || (player != null && player.Animator != null && player.Animator.GettingUp) || RiderHolds || FriendHolds;

        void InitAnimation()
        {
            groundFn = GroundAt;
            HumanView.GroundHeight = groundFn;
            player.SmoothYaw = true;
        }

        /// <summary>Ground height under a world point: the kerb on sidewalks and plazas, the road elsewhere.</summary>
        float GroundAt(Vector3 world) => City == null ? 0f : CityBuilder.Kerb * KerbAt(Units.ToSim(world));

        /// <summary>The view of street vehicle `index`, or null.</summary>
        VehicleView CarView(int index) => index >= 0 && index < carViews.Count ? carViews[index] : null;

        void AnimEvents(List<CityEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case CityEventKind.Entered:
                    {
                        var v = CarView(e.Vehicle);
                        if (v != null && player != null)
                        {
                            ride.Cancel(player);
                            ride.BeginEnter(v, player.DrawnPosition, player.Root.transform.eulerAngles.y);
                        }
                        break;
                    }
                    case CityEventKind.Exited:
                    case CityEventKind.Wrecked:
                    {
                        var v = CarView(e.Vehicle);
                        if (v != null && player != null)
                        {
                            ride.Cancel(player);
                            var f = City.Foot;
                            ride.BeginExit(v, Units.ToWorld(f.Position, CityBuilder.Kerb * KerbAt(f.Position)), Units.Yaw(f.Heading));
                        }
                        if (e.Kind == CityEventKind.Wrecked) { Camera.Impact(0.9f); crowdLife.Noise(Units.ToWorld(City.PlayerPosition), 1f); }
                        break;
                    }
                    case CityEventKind.Punch:
                        if (e.Hit) PunchLanded(e.Strike);
                        break;
                    case CityEventKind.KnockedOut:
                        playerKnocked = true;
                        if (player != null) player.Knock(-player.Root.transform.forward + player.Root.transform.right * (Random.value - 0.5f), 0.55f, false);
                        break;
                    case CityEventKind.Busted:
                        if (City.IsOnFoot) playerBusted = true;
                        break;
                    case CityEventKind.Impact:
                    {
                        float a = (float)e.Amount;
                        Camera.Impact(a);
                        crowdLife.Noise(Units.ToWorld(City.PlayerPosition), 0.25f + 0.75f * a);
                        if (City.IsOnFoot && player != null && a > 0.1f) player.Hit(player.DrawnPosition + player.Root.transform.forward, 0.4f + a, 0f, false);
                        break;
                    }
                    case CityEventKind.PedestrianDown:
                        KnockPedestrian(e.Id);
                        break;
                    case CityEventKind.OfficerDown:
                        if (officerViews.TryGetValue(e.Id, out var ov))
                        {
                            var from = Units.ToWorld(City.PlayerPosition);
                            ov.Knock(ov.DrawnPosition - from, City.IsOnFoot ? 0.5f : 1f, !City.IsOnFoot);
                        }
                        break;
                    case CityEventKind.Shot:
                    case CityEventKind.CopShot:
                    {
                        crowdLife.Noise(Units.ToWorld(e.Trace.From), 1f);
                        if (e.Kind == CityEventKind.CopShot && e.Trace.Hit && City.IsOnFoot && player != null)
                            player.Hit(Units.ToWorld(e.Trace.From), 0.6f, 0.05f, false);
                        break;
                    }
                }
            }
        }

        /// <summary>Someone knocked flat: by the car (thrown the way it was going) or by a fist.</summary>
        void KnockPedestrian(int id)
        {
            if (!people.TryGetValue(id, out var h)) return;
            var car = City.CurrentVehicle;
            if (car != null)
            {
                var v = Units.Rotation(car.State.Heading) * Vector3.forward * Units.Speed(car.State.ForwardSpeed);
                h.Knock(v, Mathf.Clamp01(v.magnitude / 12f), true);
            }
            else
            {
                var from = Units.ToWorld(City.Foot.Position);
                h.Knock(h.DrawnPosition - from, 0.5f, false);
                h.DelayFall(player != null ? player.PunchContact : 0.12f);
            }
        }

        /// <summary>A punch connected: find who it hit (the sim's arc rule) and have them take it as the fist lands.</summary>
        void PunchLanded(Strike s)
        {
            var origin = City.Foot.Position;
            double centre = City.Foot.Heading + FistRules.Offset(s);
            double reach = FistRules.Reach(s) + FootDynamics.Radius + 14;
            double arc = FistRules.HalfArc(s) + 0.2;
            float delay = player != null ? player.PunchContact : 0.12f;
            var from = Units.ToWorld(origin, CityBuilder.Kerb * KerbAt(origin));
            HumanView best = null; double bestD = double.MaxValue;
            var crowd = City.Crowd.People;
            for (int k = 0; k < crowd.Count; k++)
            {
                var p = crowd[k];
                if (p.Mode == PedestrianMode.Inside) continue;
                double d = InArc(p.Position, origin, centre, reach, arc);
                if (d < bestD && people.TryGetValue(p.Id, out var h)) { bestD = d; best = h; }
            }
            for (int k = 0; k < City.Officers.Count; k++)
            {
                var o = City.Officers[k];
                double d = InArc(o.Position, origin, centre, reach, arc);
                if (d < bestD && officerViews.TryGetValue(o.Id, out var h)) { bestD = d; best = h; }
            }
            if (best == null) return;
            best.Hit(from, 0.85f, delay, true);
            best.DelayFall(delay);
            if (best.Animator.Motion != HumanMotion.Down) best.Knock(best.DrawnPosition - from, 0.45f, false);
        }

        static double InArc(Vec2 p, Vec2 origin, double centre, double reach, double arc)
        {
            var d = p - origin;
            double dist = d.Length;
            if (!(dist <= reach && dist > 0.5)) return double.MaxValue;
            if (!(System.Math.Abs(System.Math.IEEERemainder(System.Math.Atan2(d.Y, d.X) - centre, 2 * System.Math.PI)) <= arc)) return double.MaxValue;
            return dist;
        }

        // MARK: Posing

        /// <summary>The player at the wheel or on the bike (or still getting in).</summary>
        void PosePlayerInVehicle(VehicleView cityCar, float dt)
        {
            float throttle = Mathf.Max(0f, inputSteerThrottle), brakeIn = Braking ? 1f : 0f;
            cityCar.SetDriveInput(throttle, brakeIn);
            if (ride.Active)
            {
                if (ride.Entering && ride.Car == cityCar)
                {
                    if (ride.Pose(player, dt, out _)) return;
                }
                else ride.Cancel(player);
            }
            cityCar.HasRider = cityCar.IsBike;
            if (cityCar.HasSteeringWheel) cityCar.PrepareInterior();
            float yaw = cityCar.Root.transform.eulerAngles.y;
            player.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * cityCar.SeatRotation;
            player.SetVehicle(cityCar, throttle, brakeIn);
            player.Pose(cityCar.SeatWorld, yaw, 0f, cityCar.IsBike ? HumanMotion.Ride : HumanMotion.Sit, dt);
        }

        /// <summary>The player on foot (or still getting out); returns the point the camera should follow.</summary>
        Vector3 PosePlayerOnFoot(Vector3 pos, float yaw, float speed, HumanMotion motion, float dt)
        {
            if (ride.Active)
            {
                if (!ride.Entering)
                {
                    ride.UpdateEnd(pos, yaw);
                    if ((ride.Car.Root.transform.position - pos).sqrMagnitude < 15f * 15f && ride.Pose(player, dt, out var at)) return at;
                    if (ride.Active) ride.Cancel(player);
                }
                else ride.Cancel(player);
            }
            if (Recovering <= 0f) { playerKnocked = false; playerBusted = false; }
            if (playerKnocked) motion = HumanMotion.Down;
            else if (playerBusted) motion = HumanMotion.Surrender;
            player.Tilt = Quaternion.identity;
            player.Pose(pos, yaw, speed, motion, dt);
            return pos;
        }

        /// <summary>A pedestrian: stagger instead of a pop when shoved, the speed the body really
        /// moves, cowering when running away is blocked; then the crowd director's layer on top.</summary>
        void PosePedestrian(Pedestrian p, HumanView h, float dt)
        {
            if (RobberyPosesPerson10(p, h, dt)) return;   // Round 10: a robbery victim or bystander (Robbery/RobberyFeatures.cs)
            var motion = p.Mode == PedestrianMode.Down ? HumanMotion.Down : p.Mode == PedestrianMode.Flee ? HumanMotion.Flee : HumanMotion.Walk;
            float speed = Units.Speed(motion == HumanMotion.Flee ? Crowd.FleeSpeed : Crowd.WalkSpeed);
            h.AbsorbPushes = true;
            h.TrustSpeed = false;
            if (motion == HumanMotion.Flee && h.Animator.GroundSpeed < 0.25f && h.Animator.Fear > 0.5f) motion = HumanMotion.Cower;
            h.Pose(Units.ToWorld(p.Position, CityBuilder.Kerb * KerbAt(p.Position)), Units.Yaw(p.Heading), speed, motion, dt);
            crowdLife.Drive(p.Id, h, speed, motion, dt);
            PoseNpc10(p, h, motion, dt);   // Round 10 (People10/BootstrapNpc10.cs): personality, acts, chatter, stares
        }

        /// <summary>An officer on foot: running when moving, squared off and pointing at the player when stopped.</summary>
        void PoseOfficer(Officer o, HumanView h, float dt)
        {
            var motion = o.Health <= 0 ? HumanMotion.Down : HumanMotion.Run;
            h.AbsorbPushes = true;
            h.TrustSpeed = false;
            var c = HumanControls.None;
            if (o.Health > 0 && !o.Returning && City.Standoff.Kind != StandoffKind.None && h.Animator.GroundSpeed < 0.4f && player != null)
            {
                // "Freeze!": the right arm points at the player.
                var shoulder = h.DrawnPosition + Vector3.up * 1.42f * h.Root.transform.localScale.y;
                var to = player.DrawnPosition + Vector3.up * 1.2f - shoulder;
                c.Hand = 1; c.HandTarget = shoulder + to.normalized * 0.62f; c.HandWeight = 1f;
                h.SetAttention(player.DrawnPosition + Vector3.up * 1.6f);
            }
            else h.SetAttention(null);
            h.Controls = c;
            h.Pose(Units.ToWorld(o.Position, CityBuilder.Kerb * KerbAt(o.Position)), Units.Yaw(o.Heading), o.Health <= 0 ? 0 : 3.5f, motion, dt);
        }

        /// <summary>Ambient sitters on benches and ledges the world registered (CrowdDirector.RegisterSeat), near the camera only.</summary>
        float areaCheckT;

        /// <summary>Round 5: dress new passers-by for where the camera is (beachwear near the sand
        /// of Sundial Beach). Checked twice a second on a ring of points round the camera.</summary>
        void UpdateLookArea(Vector3 camPos, float dt)
        {
            areaCheckT -= dt;
            if (areaCheckT > 0f) return;
            areaCheckT = 0.5f;
            var d = City != null ? City.District : null;
            if (d == null) { HumanLook.Area = LookArea.Street; return; }
            int sand = 0;
            for (int k = 0; k < 9; k++)
            {
                float a = k * 0.698f, r = k == 0 ? 0f : 22f;
                var p = camPos + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                if (d.Tile(Units.ToSim(p)) == TileKind.Sand) sand++;
            }
            HumanLook.Area = sand >= 2 ? LookArea.Beach : LookArea.Street;
        }

        void PoseSitters(Vector3 camPos, float dt)
        {
            UpdateLookArea(camPos, dt);
            PoseDrivers(camPos, dt);
            PoseRider(camPos, dt);      // round 8: the Gullway rider (People/RiderVisuals.cs)
            UpdateTacoTruck(dt);        // round 8: the Tacoluna conversion on your van (Vehicles/TacoTruck.cs)
            var seats = crowdLife.Seats;
            // Drop sitters whose seat went out of range.
            for (int i = sitters.Count - 1; i >= 0; i--)
            {
                int si = sitterSeat[i];
                if (si < seats.Count && (seats[si].Position - camPos).sqrMagnitude < 34f * 34f) continue;
                humanPool.Release(sitters[i]);
                sitters.RemoveAt(i); sitterSeat.RemoveAt(i);
            }
            for (int si = 0; si < seats.Count && sitters.Count < 6; si++)
            {
                if ((seats[si].Position - camPos).sqrMagnitude > 30f * 30f || sitterSeat.Contains(si)) continue;
                // Not every seat is taken.
                if (((si * 2654435761u) >> 7) % 3u == 0u) continue;
                var h = humanPool.Get(HumanLook.Random((ulong)(si * 104729 + 3)));
                var acts = SitterIdles;
                h.SetIdle(acts[si % acts.Length]);
                sitters.Add(h); sitterSeat.Add(si);
            }
            for (int i = 0; i < sitters.Count; i++)
            {
                var s = seats[sitterSeat[i]];
                sitters[i].Pose(s.Position + Vector3.up * 0.09f, s.Yaw, 0f, HumanMotion.Seated, dt);
            }
        }

        // MARK: Drivers in the traffic and the patrol cruisers (near the camera only)

        readonly Dictionary<int, HumanView> drivers = new Dictionary<int, HumanView>();
        readonly List<int> driverKeys = new List<int>(8);
        const int MaxDrivers = 6;
        const float DriverRange = 32f;

        /// <summary>Someone at the wheel of moving traffic and chasing cruisers close to the camera.</summary>
        void PoseDrivers(Vector3 camPos, float dt)
        {
            int mine = City.CurrentVehicleIndex ?? -1;
            driverKeys.Clear();
            var traffic = City.Traffic;
            for (int k = 0; k < traffic.Count && driverKeys.Count < MaxDrivers; k++)
            {
                int i = traffic[k].Vehicle;
                var v = CarView(i);
                if (i == mine || v == null || !v.Root.activeSelf || City.Vehicles[i].Retired) continue;
                if ((v.Root.transform.position - camPos).sqrMagnitude > DriverRange * DriverRange) continue;
                PoseDriver(i, v, false, dt);
            }
            var patrols = City.Pursuit.Patrols;
            for (int k = 0; k < patrols.Count && driverKeys.Count < MaxDrivers; k++)
            {
                var p = patrols[k];
                if (p.Parked || !patrolViews.TryGetValue(p.Id, out var v)) continue;
                if ((v.Root.transform.position - camPos).sqrMagnitude > DriverRange * DriverRange) continue;
                PoseDriver(-1 - p.Id, v, true, dt);
            }
            scratch.Clear();
            foreach (var kv in drivers) if (!driverKeys.Contains(kv.Key)) scratch.Add(kv.Key);
            for (int k = 0; k < scratch.Count; k++) { humanPool.Release(drivers[scratch[k]]); drivers.Remove(scratch[k]); }
        }

        void PoseDriver(int key, VehicleView v, bool officer, float dt)
        {
            if (!drivers.TryGetValue(key, out var h))
            {
                h = humanPool.Get(officer ? Looks.Officer(-1 - key) : HumanLook.Random((ulong)(key * 7919 + 104729)));
                drivers[key] = h;
            }
            driverKeys.Add(key);
            float yaw = v.Root.transform.eulerAngles.y;
            v.HasRider = v.IsBike;
            h.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * v.SeatRotation;
            h.SetVehicle(v, v.ForwardAccel > 0.3f ? 0.4f : 0f, v.ForwardAccel < -1.5f ? 0.7f : 0f);
            h.Pose(v.SeatWorld, yaw, 0f, v.IsBike ? HumanMotion.Ride : HumanMotion.Sit, dt);
        }

        /// <summary>Round 8: the van you drive wears the Tacoluna box while you own the taco truck business; its hatch
        /// opens into an awning while you're selling (Truck.Open).</summary>
        void UpdateTacoTruck(float dt)
        {
            if (Session?.Progress == null || Truck == null) return;
            var own = OwnCar(out _, out int index);
            var view = own != null ? CarView(index) : null;
            if (view == null) return;
            bool taco = FoodTruck.IsTruck(own.Model) && Properties.Owned(PropertyID.TacoTruck, Session.Progress) != null;
            view.SetTacoTruck(taco);
            view.Taco?.SetSelling(Truck.Open);
        }

        /// <summary>A new game: hand back the drivers and sitters (the city they sat in is gone).</summary>
        void ResetAnimation()
        {
            foreach (var kv in drivers) humanPool.Release(kv.Value);
            drivers.Clear();
            for (int i = 0; i < sitters.Count; i++) humanPool.Release(sitters[i]);
            sitters.Clear(); sitterSeat.Clear();
            if (player != null) ride.Cancel(player);
            DropRider();
            playerKnocked = playerBusted = false;
        }

        static readonly IdleActivity[] SitterIdles = { IdleActivity.Phone, IdleActivity.Talking, IdleActivity.HandsInPockets, IdleActivity.Leaning, IdleActivity.ArmsFolded, IdleActivity.LookAround };
    }
}
