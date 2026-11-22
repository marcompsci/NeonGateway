using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Getting into and out of a vehicle, played on a HumanView (round 4). The sim switches the
    /// player between car and street in one step; this plays the moment in between and the game
    /// holds the controls until it is done (about 1.5-2.5 s).
    ///
    /// Car, in: walk (round the car if needed) to just behind the driver's door, reach for the
    /// handle and pull the door open, step in leading with the inside leg while ducking under the
    /// roof, sit, pull the door shut from inside, hands to the wheel. Out: push the door open,
    /// swing the outside leg out and plant it, stand up ducking, step clear, push the door shut and
    /// walk to where the sim put you. Bike: walk up on the left, hands to the grips, swing the right
    /// leg over the seat and settle; off is the reverse.
    /// </summary>
    public sealed class VehicleTransition
    {
        VehicleView car;
        bool entering, bike;
        int seatIdx, doorIdx;
        float t = -1f, approach, total;
        Vector3 start, lastPos, endPos;
        float startYaw, endYaw;
        readonly Vector3[] path = new Vector3[4];
        readonly float[] pathLen = new float[4];
        int pathCount;
        bool plantedLead, plantedTrail;

        public bool Active => t >= 0f;
        public bool Entering => entering && t >= 0f;
        public VehicleView Car => car;
        /// <summary>Round 8: the seat this transition gets into or out of (0 driver, 1 front passenger, 2 rear kerb side).</summary>
        public int Seat => seatIdx;
        /// <summary>Round 8: a passenger's hands rest on their lap at the end instead of taking the wheel.</summary>
        bool Passenger => seatIdx != 0;
        public int Completed { get; private set; }
        /// <summary>Seconds left.</summary>
        public float Remaining => t >= 0f ? Mathf.Max(0f, total - t) : 0f;

        const float Open = 0.5f, Into = 0.98f, Shut = 0.42f;          // car, in
        const float OOpen = 0.42f, Out = 0.78f, Clear = 0.75f;          // car, out
        const float Mount = 0.95f, Dismount = 0.85f;                   // bike

        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float Bell(float x) => x <= 0f || x >= 1f ? 0f : Mathf.Sin(Mathf.PI * x);
        static float G(Vector3 p) => HumanView.GroundHeight != null ? HumanView.GroundHeight(p) : 0f;

        /// <summary>Start walking to `v` from where the body stands now (round 8: to `seat`'s door; a passenger
        /// leaves the bike, the wheel and the driver's door alone).</summary>
        public void BeginEnter(VehicleView v, Vector3 from, float fromYaw, int seat = 0)
        {
            car = v; entering = true; bike = v.IsBike;
            seatIdx = bike ? 0 : seat;
            doorIdx = bike ? 0 : v.DoorForSeat(seatIdx);
            if (doorIdx != 0) v.UsePassengerDoors(true);
            if (!bike) v.PrepareInterior();
            if (!Passenger) v.HasRider = bike;
            start = from; startYaw = fromYaw; lastPos = from;
            // The way to the door: straight, or round the nearer end of the car if starting on the far side.
            var target = v.DoorStandWorldOf(doorIdx);
            target.y = G(target);
            pathCount = 0;
            path[pathCount++] = from;
            var local = v.Root.transform.InverseTransformPoint(from);
            float side = bike ? -1f : v.DoorSideOf(doorIdx);
            var half = v.HalfSize;
            if (local.x * side < half.x * 0.6f && Mathf.Abs(local.z) < half.y + 0.3f)
            {
                float zEnd = (local.z >= 0f ? 1f : -1f) * (half.y + 0.7f);
                if (local.x * side < 0f) path[pathCount++] = Corner(v, -side * (half.x + 0.6f), zEnd);
                path[pathCount++] = Corner(v, side * (half.x + 0.6f), zEnd);
            }
            path[pathCount++] = target;
            float len = 0f;
            for (int i = 1; i < pathCount; i++) { len += Vector3.Distance(path[i - 1], path[i]); pathLen[i] = len; }
            pathLen[0] = 0f;
            approach = len < 0.25f ? 0.15f : Mathf.Clamp(len / 3.6f + 0.15f, 0.3f, 2.2f);
            total = approach + (bike ? Mount : Open + Into + Shut);
            t = 0f;
            plantedLead = plantedTrail = false;
        }

        static Vector3 Corner(VehicleView v, float x, float z)
        {
            var p = v.Root.transform.TransformPoint(new Vector3(x, 0f, z));
            p.y = G(p);
            return p;
        }

        /// <summary>Start getting out of `v`; the sim has put the player on foot at `to` (round 8: out of `seat`).</summary>
        public void BeginExit(VehicleView v, Vector3 to, float toYaw, int seat = 0)
        {
            car = v; entering = false; bike = v.IsBike;
            seatIdx = bike ? 0 : seat;
            doorIdx = bike ? 0 : v.DoorForSeat(seatIdx);
            if (doorIdx != 0) v.UsePassengerDoors(true);
            if (!bike) v.PrepareInterior();
            endPos = to; endYaw = toYaw;
            start = v.SeatWorldOf(seatIdx); lastPos = start;
            total = bike ? Dismount + Clear : OOpen + Out + Clear;
            t = 0f;
            plantedLead = plantedTrail = false;
        }

        /// <summary>The sim moved the end point (or it moved on its own): follow it.</summary>
        public void UpdateEnd(Vector3 to, float toYaw) { endPos = to; endYaw = toYaw; }

        public void Cancel(HumanView body)
        {
            if (t < 0f) return;
            t = -1f;
            if (body != null) { body.Controls = HumanControls.None; body.Tilt = Quaternion.identity; }
            if (car != null) { car.SetDoor(doorIdx, 0f); if (!entering && !Passenger) car.HasRider = false; }
        }

        Vector3 Along(float u)
        {
            float d = u * pathLen[pathCount - 1];
            for (int i = 1; i < pathCount; i++)
                if (d <= pathLen[i] || i == pathCount - 1)
                {
                    float seg = Mathf.Max(1e-4f, pathLen[i] - pathLen[i - 1]);
                    return Vector3.Lerp(path[i - 1], path[i], Mathf.Clamp01((d - pathLen[i - 1]) / seg));
                }
            return path[pathCount - 1];
        }

        /// <summary>Poses the body for this frame. Returns false once finished (Controls are cleared;
        /// pose the body normally from then on). `at` is where the body is drawn.</summary>
        public bool Pose(HumanView body, float dt, out Vector3 at)
        {
            at = lastPos;
            if (t < 0f || car == null || body == null) return false;
            t += dt;
            if (t >= total)
            {
                Finish(body);
                return false;
            }
            var c = HumanControls.None;
            c.Hold = true;
            float carYaw = car.Root.transform.eulerAngles.y;
            var seatRot = car.SeatRotation;
            var flat = Quaternion.Euler(0f, carYaw, 0f);
            Quaternion tilt = Quaternion.identity;
            Vector3 pos; float yaw; float speed = 0f;
            HumanMotion motion = HumanMotion.Stand;
            float side = bike ? -1f : car.DoorSideOf(doorIdx);
            float faceDoor = carYaw - side * 90f;
            if (entering)
            {
                if (t < approach)
                {
                    // Walk (or jog) the path, turning to face the door as we arrive.
                    float u = t / approach;
                    float e = u * u * (3f - 2f * u) * 0.35f + u * 0.65f;
                    pos = Along(e);
                    var dir = Along(Mathf.Min(1f, e + 0.05f)) - pos; dir.y = 0f;
                    float walkYaw = dir.sqrMagnitude > 1e-4f ? Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg : startYaw;
                    yaw = Mathf.LerpAngle(walkYaw, bike ? carYaw : faceDoor, Ease((u - 0.6f) / 0.4f));
                    motion = HumanMotion.Walk;
                    c.Hold = false;
                }
                else if (bike)
                {
                    // Mount: hands to the grips (the ride pose), right leg up and over the seat.
                    float u = (t - approach) / Mount;
                    var door = car.DoorStandWorldOf(doorIdx); door.y = G(door);
                    var seat = car.SeatWorldOf(seatIdx);
                    float e = Ease(u);
                    pos = Vector3.Lerp(door, seat, Ease((u - 0.25f) / 0.75f));
                    yaw = carYaw;
                    c.Ride = e;
                    c.LeadLeg = 1;
                    tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(flat) * seatRot, e);
                    // The swinging leg: up behind the seat, over, and down to the right peg.
                    car.Pegs(out _, out var pegR);
                    var over = car.Root.transform.TransformPoint(new Vector3(0.05f, car.SeatWorldOf(seatIdx).y - car.Root.transform.position.y + 0.32f, car.Seat.z - 0.5f));
                    float lu = Mathf.Clamp01((u - 0.1f) / 0.7f);
                    var from = door + flat * new Vector3(0.14f, 0f, 0f);
                    var leg = lu < 0.5f ? Vector3.Lerp(from, over, Ease(lu * 2f)) : Vector3.Lerp(over, pegR, Ease(lu * 2f - 1f));
                    c.Leg = 1; c.LegTarget = leg + Vector3.up * 0.098f; c.LegWeight = Bell(lu) * 0.9f + (lu > 0.5f ? 0.1f : 0f);
                    if (!plantedLead) { plantedLead = true; body.PlantFoot(0, door + flat * new Vector3(-0.12f, 0f, 0f), carYaw); body.PlantFoot(1, door + flat * new Vector3(0.12f, 0f, 0f), carYaw); }
                }
                else
                {
                    float tb = t - approach;
                    var door = car.DoorStandWorldOf(doorIdx); door.y = G(door);
                    int pull = side > 0f ? 1 : 0;              // facing the car, the handle is ahead on the front-side hand
                    if (tb < Open)
                    {
                        // Reach for the handle and pull the door open, leaning back as it swings.
                        float u = tb / Open;
                        pos = door; yaw = faceDoor;
                        c.Hand = pull; c.HandTarget = car.DoorHandleWorldOf(doorIdx); c.HandWeight = Ease(u / 0.3f);
                        car.SetDoor(doorIdx, Ease((u - 0.28f) / 0.72f));
                    }
                    else if (tb < Open + Into)
                    {
                        // A side-step into the opening (letting go of the door), then in: the inside
                        // leg first, head down under the roof, sit.
                        float u = (tb - Open) / Into;
                        var outAt = car.DoorOutWorldOf(doorIdx); outAt.y = G(outAt);
                        var seat = car.SeatWorldOf(seatIdx);
                        float v = Mathf.Clamp01((u - 0.28f) / 0.72f);
                        float e = Ease(v);
                        if (u < 0.28f) { pos = Vector3.Lerp(door, outAt, Ease(u / 0.28f)); motion = HumanMotion.Walk; c.Hold = false; }
                        else { pos = Vector3.Lerp(outAt, seat, e); pos.y = Mathf.Lerp(outAt.y, seat.y, e); }
                        yaw = Mathf.LerpAngle(faceDoor, carYaw, Ease(u * 1.3f));
                        c.Sit = e; c.LeadLeg = side > 0f ? 0 : 1;
                        c.Duck = Bell(Mathf.Clamp01(v * 1.1f)) * 0.95f; c.DuckSide = -side;
                        c.Hand = pull; c.HandTarget = car.DoorHandleWorldOf(doorIdx); c.HandWeight = 1f - Ease(u / 0.22f);
                        tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(flat) * seatRot, e);
                        car.SetDoor(doorIdx, 1f);
                    }
                    else
                    {
                        // Pull the door shut from inside, then hands to the wheel.
                        float u = (tb - Open - Into) / Shut;
                        pos = car.SeatWorldOf(seatIdx); yaw = carYaw;
                        tilt = Quaternion.Inverse(flat) * seatRot;
                        c.Sit = 1f; c.Hold = false;
                        int reach = side > 0f ? 1 : 0;           // the outside hand
                        c.Hand = reach; c.HandTarget = car.DoorInsideWorldOf(doorIdx); c.HandWeight = Bell(Mathf.Clamp01(u * 1.15f));
                        car.SetDoor(doorIdx, 1f - Ease((u - 0.2f) / 0.55f));
                        motion = HumanMotion.Sit;
                    }
                }
            }
            else
            {
                if (bike)
                {
                    if (t < Dismount)
                    {
                        float u = t / Dismount;
                        var door = car.DoorStandWorldOf(doorIdx); door.y = G(door);
                        var seat = car.SeatWorldOf(seatIdx);
                        float e = 1f - Ease(u);
                        pos = Vector3.Lerp(seat, door, Ease((u - 0.3f) / 0.7f));
                        yaw = carYaw;
                        c.Ride = e; c.LeadLeg = 1;
                        tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(flat) * seatRot, e);
                        car.Pegs(out _, out var pegR);
                        var over = car.Root.transform.TransformPoint(new Vector3(0.05f, car.SeatWorldOf(seatIdx).y - car.Root.transform.position.y + 0.32f, car.Seat.z - 0.5f));
                        float lu = Mathf.Clamp01(u / 0.7f);
                        var to = door + flat * new Vector3(0.14f, 0f, 0f);
                        var leg = lu < 0.5f ? Vector3.Lerp(pegR, over, Ease(lu * 2f)) : Vector3.Lerp(over, to, Ease(lu * 2f - 1f));
                        c.Leg = 1; c.LegTarget = leg + Vector3.up * 0.098f; c.LegWeight = Bell(lu);
                        if (!plantedLead && u > 0.2f) { plantedLead = true; body.PlantFoot(0, door + flat * new Vector3(-0.12f, 0f, 0f), carYaw); }
                        if (!plantedTrail && u > 0.7f) { plantedTrail = true; body.PlantFoot(1, to, carYaw); }
                    }
                    else
                    {
                        if (!Passenger) car.HasRider = false;
                        WalkClear(t - Dismount, car.DoorStandWorldOf(doorIdx), carYaw, out pos, out yaw, out speed);
                        motion = speed > 0.2f ? HumanMotion.Walk : HumanMotion.Stand;
                        c.Hold = false;
                    }
                }
                else
                {
                    var outAt = car.DoorOutWorldOf(doorIdx); outAt.y = G(outAt);
                    float exitYaw = carYaw + side * 75f;
                    int push = side > 0f ? 1 : 0;                 // seated: the outside hand opens the door
                    if (t < OOpen)
                    {
                        float u = t / OOpen;
                        pos = car.SeatWorldOf(seatIdx); yaw = carYaw;
                        tilt = Quaternion.Inverse(flat) * seatRot;
                        c.Sit = 1f;
                        c.Hand = push; c.HandTarget = car.DoorInsideWorldOf(doorIdx); c.HandWeight = Ease(u / 0.35f);
                        car.SetDoor(doorIdx, Ease((u - 0.3f) / 0.7f));
                        c.Duck = 0.25f * Ease(u); c.DuckSide = side;
                        motion = HumanMotion.Sit;
                    }
                    else if (t < OOpen + Out)
                    {
                        // Out: the outside leg first, planted on the road; stand up ducking.
                        float u = (t - OOpen) / Out;
                        float e = Ease(u);
                        var seat = car.SeatWorldOf(seatIdx);
                        pos = Vector3.Lerp(seat, outAt, e);
                        pos.y = Mathf.Lerp(seat.y, outAt.y, e);
                        yaw = Mathf.LerpAngle(carYaw, exitYaw, Ease(u * 1.3f));
                        // (The seat blend runs backwards here, so the inside leg is the "lead": the outside one leaves first.)
                        c.Sit = 1f - e; c.LeadLeg = side > 0f ? 0 : 1;
                        c.Duck = Mathf.Max(0.25f * (1f - u), Bell(u) * 0.95f); c.DuckSide = side;
                        c.Hand = push; c.HandTarget = car.DoorInsideWorldOf(doorIdx); c.HandWeight = 1f - Ease(u / 0.25f);
                        tilt = Quaternion.Slerp(Quaternion.Inverse(flat) * seatRot, Quaternion.identity, e);
                        car.SetDoor(doorIdx, 1f);
                        var ow = flat * new Vector3(side, 0f, 0f);
                        var fw = flat * Vector3.forward;
                        if (!plantedLead && u > 0.12f)
                        {
                            plantedLead = true;
                            int lead = side > 0f ? 1 : 0;
                            body.PlantFoot(lead, outAt + ow * 0.12f + fw * 0.12f, exitYaw);
                        }
                        if (!plantedTrail && u > 0.45f)
                        {
                            plantedTrail = true;
                            int trail = side > 0f ? 0 : 1;
                            body.PlantFoot(trail, outAt - ow * 0.08f - fw * 0.1f, exitYaw);
                        }
                    }
                    else
                    {
                        // Step clear, push the door shut, walk to where the sim put us.
                        float tc = t - OOpen - Out;
                        WalkClear(tc, outAt, exitYaw, out pos, out yaw, out speed);
                        motion = speed > 0.2f ? HumanMotion.Walk : HumanMotion.Stand;
                        int shove = side > 0f ? 0 : 1;            // facing out, the door is on this hand's side
                        float u = tc / Clear;
                        // Once past the door's rear edge, a push sends it shut behind.
                        c.Hand = shove; c.HandTarget = car.DoorEdgeWorldOf(doorIdx); c.HandWeight = Bell(Mathf.Clamp01((u - 0.22f) / 0.4f)) * 0.9f;
                        car.SetDoor(doorIdx, 1f - Ease((u - 0.38f) / 0.42f));
                        c.Hold = false;
                    }
                }
            }
            if (dt > 0f && motion != HumanMotion.Sit) speed = Mathf.Max(speed, new Vector2(pos.x - lastPos.x, pos.z - lastPos.z).magnitude / dt);
            lastPos = pos;
            body.Tilt = tilt;
            body.Controls = c;
            if (bike && (c.Ride >= 0f)) body.SetVehicle(car, 0f, 0f);
            if (!bike && (c.Sit > 0.01f || motion == HumanMotion.Sit)) body.SetVehicle(car, 0f, 0f, Passenger);
            if (motion == HumanMotion.Walk && speed > 3f) motion = HumanMotion.Run;
            body.Pose(pos, yaw, speed, motion, dt);
            at = pos;
            return true;
        }

        void WalkClear(float tc, Vector3 from, float fromYaw, out Vector3 pos, out float yaw, out float speed)
        {
            float u = Mathf.Clamp01(tc / Clear);
            var to = endPos;
            to.y = G(to);
            float e = Ease(u);
            pos = Vector3.Lerp(from, to, e);
            var dir = to - from; dir.y = 0f;
            float walkYaw = dir.sqrMagnitude > 0.04f ? Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg : fromYaw;
            yaw = Mathf.LerpAngle(Mathf.LerpAngle(fromYaw, walkYaw, Ease(u * 2.5f)), endYaw, Ease((u - 0.7f) / 0.3f));
            speed = 0f;
        }

        void Finish(HumanView body)
        {
            t = -1f;
            Completed++;
            body.Controls = HumanControls.None;
            if (car != null)
            {
                car.SetDoor(doorIdx, 0f);
                if (entering) { body.Tilt = Quaternion.Inverse(Quaternion.Euler(0f, car.Root.transform.eulerAngles.y, 0f)) * car.SeatRotation; if (!Passenger) car.HasRider = bike; }
                else { body.Tilt = Quaternion.identity; if (!Passenger) car.HasRider = false; }
                if (Passenger) car.UsePassengerDoors(false);     // all shut: back to the cheaper driver-door cut
            }
        }
    }
}
