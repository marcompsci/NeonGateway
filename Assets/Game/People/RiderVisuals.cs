using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phase 10): the Gullway rider as a person. Read from the ride's stage every frame (Meta/HustleFeatures.cs
    /// runs the rules): while you drive to the pickup they wait at the kerb on their phone, watching for the car; when
    /// you stop (Boarding) they walk to the rear door on the kerb side (the front passenger door in a two-door), open it,
    /// duck in and pull it shut (VehicleTransition with seat 2); they ride in the back seat swaying with the car; at the
    /// drop-off they open the door, climb out, push it shut and walk off down the pavement. The car is held on the brake
    /// while they get in or out (as for the player's own transition), at most a few seconds.
    /// </summary>
    public sealed partial class Bootstrap
    {
        enum RiderStage { None, Waiting, Boarding, Seated, Alighting, Leaving }

        HumanView riderView;
        RiderStage riderStage;
        readonly VehicleTransition riderMove = new VehicleTransition();
        VehicleView riderCar;
        Vector3 riderSpot;
        float riderSpotYaw, riderLeaveT, riderHoldT, riderLookT;
        int riderRequestSerial = -1;

        /// <summary>The rider (null when there's none), whether they're in the back seat, and counts for the smoke test.</summary>
        public HumanView RiderView => riderView;
        public bool RiderSeated => riderStage == RiderStage.Seated;
        public string RiderStageName => riderStage.ToString();
        public int RidersBoarded { get; private set; }
        public int RidersAlighted { get; private set; }

        /// <summary>The rider is getting in or out: the car waits (capped at 6 s so nothing can hold it for ever).</summary>
        bool RiderHolds => (riderStage == RiderStage.Boarding || riderStage == RiderStage.Alighting) && riderMove.Active && riderHoldT < 6f;

        const float RiderSpawnRange = 70f;

        /// <summary>Per frame, from PoseSitters (after the cars are posed).</summary>
        void PoseRider(Vector3 camPos, float dt)
        {
            if (Ride == null || City == null) { DropRider(); return; }
            var stage = Ride.Online ? Ride.Now : RideShift.Stage.Offline;
            var carIndex = City.CurrentVehicleIndex ?? -1;
            var car = CarView(carIndex);
            switch (riderStage)
            {
                case RiderStage.None:
                {
                    // Between rides the next request may reuse a serial (a new shift starts counting again).
                    if (stage != RideShift.Stage.ToPickup && stage != RideShift.Stage.Boarding) { riderRequestSerial = -1; return; }
                    var r = Ride.Request;
                    if (r.Rider == null || Ride.Serial == riderRequestSerial) return;
                    var pick = Units.ToWorld(r.Pickup);
                    var from = car != null ? car.Root.transform.position : Units.ToWorld(City.PlayerPosition);
                    if ((pick - from).sqrMagnitude > RiderSpawnRange * RiderSpawnRange) return;
                    SpawnRider(r, Ride.Serial);
                    break;
                }
                case RiderStage.Waiting:
                {
                    if (stage != RideShift.Stage.ToPickup && stage != RideShift.Stage.Boarding && stage != RideShift.Stage.Riding) { DropRider(); return; }
                    riderView.SetIdle(IdleActivity.Phone);
                    // Looks up from the phone at the car as it comes close.
                    if (car != null && (car.Root.transform.position - riderSpot).sqrMagnitude < 30f * 30f)
                    {
                        riderView.SetIdle(IdleActivity.None);
                        riderView.SetAttention(car.Root.transform.position + Vector3.up * 1.1f);
                    }
                    riderView.Pose(riderSpot, riderSpotYaw, 0f, HumanMotion.Stand, dt);
                    bool stopped = car != null && !car.IsBike && Mathf.Abs(car.Speed) < 2.2f;
                    if ((stage == RideShift.Stage.Boarding || stage == RideShift.Stage.Riding) && stopped)
                    {
                        // Too far to walk (the sim's stop radius is ~9 m): they come to the car's side first.
                        var door = car.DoorStandWorldOf(car.DoorForSeat(2));
                        if ((door - riderSpot).sqrMagnitude > 16f * 16f) riderSpot = door + (riderSpot - door).normalized * 6f;
                        riderCar = car;
                        riderView.SetIdle(IdleActivity.None);
                        riderView.SetAttention(null);
                        riderMove.BeginEnter(car, riderSpot, riderSpotYaw, 2);
                        riderStage = RiderStage.Boarding;
                        riderHoldT = 0f;
                    }
                    break;
                }
                case RiderStage.Boarding:
                {
                    riderHoldT += dt;
                    if (riderCar == null || riderCar != car) { SeatRiderNow(car); break; }
                    if (!riderMove.Pose(riderView, dt, out _))
                    {
                        riderStage = RiderStage.Seated;
                        RidersBoarded++;
                        PoseRiderSeated(dt);
                    }
                    break;
                }
                case RiderStage.Seated:
                {
                    if (riderCar == null || car != riderCar)
                    {
                        // You got out (or the car was swapped): they leave the car where it stands.
                        if (riderCar != null && riderCar.Root.activeSelf) { StartRiderExit(); break; }
                        DropRider();
                        return;
                    }
                    bool done = stage != RideShift.Stage.Riding && stage != RideShift.Stage.Boarding;
                    if (done && Mathf.Abs(riderCar.Speed) < 2.2f) { StartRiderExit(); break; }
                    PoseRiderSeated(dt);
                    break;
                }
                case RiderStage.Alighting:
                {
                    riderHoldT += dt;
                    if (riderCar == null || !riderMove.Pose(riderView, dt, out var at))
                    {
                        riderMove.Cancel(riderView);
                        RidersAlighted++;
                        riderStage = RiderStage.Leaving;
                        riderLeaveT = 0f;
                        riderSpot = riderView.DrawnPosition;
                        // Off along the pavement, the way the car faces (away from its open door).
                        var f = riderCar != null ? riderCar.Root.transform.forward : riderView.Root.transform.forward;
                        riderSpotYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                    }
                    break;
                }
                case RiderStage.Leaving:
                {
                    riderLeaveT += dt;
                    var dir = Quaternion.Euler(0f, riderSpotYaw, 0f) * Vector3.forward;
                    riderSpot += dir * (1.35f * dt);
                    riderSpot.y = HumanView.GroundHeight != null ? HumanView.GroundHeight(riderSpot) : riderSpot.y;
                    riderView.Pose(riderSpot, riderSpotYaw, 1.35f, HumanMotion.Walk, dt);
                    if (riderLeaveT > 6f || (riderSpot - camPos).sqrMagnitude > 60f * 60f) DropRider();
                    break;
                }
            }
        }

        void SpawnRider(RideRequest r, int serial)
        {
            riderRequestSerial = serial;
            riderView = humanPool.Get(HumanLook.Random((ulong)serial * 2654435761UL + (ulong)r.Rider.Length * 977UL + 11UL));
            riderView.TrustSpeed = true;
            riderView.SmoothYaw = true;
            // On the pavement nearest the pickup point, facing the road.
            var d = City.District;
            var c = d.Coord(r.Pickup);
            Vec2 best = r.Pickup; double bd = double.MaxValue;
            for (int dr = -3; dr <= 3; dr++)
                for (int dc = -3; dc <= 3; dc++)
                {
                    var t = new TileCoord(c.Col + dc, c.Row + dr);
                    var k = d.Tile(t);
                    if (k != TileKind.Sidewalk && k != TileKind.Plaza) continue;
                    var at = d.Center(t);
                    // The road side of the tile: part way toward the pickup point, if that's still pavement.
                    var step = at + (r.Pickup - at) * 0.35;
                    var sk = d.Tile(step);
                    if (sk == TileKind.Sidewalk || sk == TileKind.Plaza) at = step;
                    double dist = (at - r.Pickup).Length;
                    if (dist < bd) { bd = dist; best = at; }
                }
            riderSpot = Units.ToWorld(best, CityBuilder.Kerb * KerbAt(best));
            var face = Units.ToWorld(r.Pickup) - riderSpot; face.y = 0f;
            riderSpotYaw = face.sqrMagnitude > 0.01f ? Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg : 0f;
            riderStage = RiderStage.Waiting;
        }

        void SeatRiderNow(VehicleView car)
        {
            riderMove.Cancel(riderView);
            if (car == null || car.IsBike) { DropRider(); return; }
            riderCar = car;
            riderStage = RiderStage.Seated;
            RidersBoarded++;
            PoseRiderSeated(0f);
        }

        void PoseRiderSeated(float dt)
        {
            var car = riderCar;
            float yaw = car.Root.transform.eulerAngles.y;
            riderView.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * car.SeatRotation;
            riderView.SetVehicle(car, 0f, 0f, true);
            // Now and then they glance out of the window, or forward at the road.
            riderLookT -= dt;
            if (riderLookT <= 0f)
            {
                riderLookT = 2.5f + Mathf.Repeat(Time.time * 0.37f, 3f);
                int pick = (int)Mathf.Repeat(Time.time * 7.3f, 3f);
                var side = car.Root.transform.right * car.DoorSideOf(car.DoorForSeat(2));
                riderView.SetAttention(pick == 0 ? car.SeatWorldOf(2) + side * 4f + Vector3.up * 0.6f : pick == 1 ? car.SeatWorldOf(2) + car.Root.transform.forward * 8f + Vector3.up * 0.7f : (Vector3?)null);
            }
            riderView.Pose(car.SeatWorldOf(2), yaw, 0f, HumanMotion.Sit, dt);
        }

        void StartRiderExit()
        {
            var car = riderCar;
            int door = car.DoorForSeat(2);
            var outAt = car.DoorOutWorldOf(door) + car.Root.transform.right * (car.DoorSideOf(door) * 1.3f) + car.Root.transform.forward * 0.6f;
            outAt.y = HumanView.GroundHeight != null ? HumanView.GroundHeight(outAt) : 0f;
            float yaw = car.Root.transform.eulerAngles.y;
            riderView.SetAttention(null);
            riderMove.BeginExit(car, outAt, yaw, 2);
            riderStage = RiderStage.Alighting;
            riderHoldT = 0f;
        }

        void DropRider()
        {
            if (riderView != null)
            {
                riderMove.Cancel(riderView);
                riderView.SetAttention(null);
                riderView.SetIdle(IdleActivity.None);
                riderView.Tilt = Quaternion.identity;
                riderView.SetVehicle(null, 0f, 0f);
                humanPool.Release(riderView);
            }
            if (riderCar != null) { riderCar.SetDoor(3, 0f); riderCar.SetDoor(1, 0f); riderCar.UsePassengerDoors(false); }
            riderView = null;
            riderCar = null;
            riderStage = RiderStage.None;
        }

        // MARK: Smoke-test and shot hooks

        /// <summary>Puts a rider at a kerb point for a ride request (the smoke test drives the rest through the stages).</summary>
        public void ScriptSpawnRider() { if (Ride != null && Ride.Request.Rider != null) SpawnRider(Ride.Request, Ride.Serial); }
    }
}
