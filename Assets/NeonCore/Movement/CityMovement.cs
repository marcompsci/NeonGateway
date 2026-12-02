using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 9 movement, reachable from anywhere (the loot code sets the carried weight here).</summary>
    public static class Movement
    {
        /// <summary>The player's body (the last city that enabled movement), or null.</summary>
        public static Parkour Body { get; internal set; }
        static double carry;

        /// <summary>Loot carried, in kg (bags, watches...): slower, wider turns, no climbing above 20 kg.</summary>
        public static void SetCarryLoad(double kg)
        {
            carry = Math.Max(0, kg);
            Body?.SetCarryLoad(carry);
        }

        public static double CarryLoad => carry;
    }

    /// <summary>
    /// Round 9 movement (phases 13-16) hooked into the street sim: with <see cref="EnableMovement"/> the player's walk
    /// runs through <see cref="Parkour"/> (climbing, vaults, roofs, weighty locomotion) instead of FootDynamics. Off by
    /// default, so the Swift-era rules and their tests are unchanged.
    /// </summary>
    public sealed partial class City
    {
        /// <summary>The player's parkour body (null = the original walk).</summary>
        public Parkour Moves;
        /// <summary>What the game feeds the body each step: JUMP held, JUMP pressed (consumed by the next step).</summary>
        public MoveInput MoveIn;
        /// <summary>Combat stance from outside (the fight code's guard): the body moves fists-up.</summary>
        public bool MoveStance;
        /// <summary>Shoulder barges (fists up, sprinting into someone), and strikes thrown by moves (vault-punches, knees).</summary>
        public int Barges { get; private set; }
        public int MoveStrikes { get; private set; }

        Vec2 movesLastPos;
        bool movesWasOnFoot;
        double movesLastPunchCd, movesLastStrikeAt = -9, bargeCooldown;
        readonly List<CityEvent> moveEvents = new List<CityEvent>(4);

        /// <summary>Turns the round-9 body on. `map` is the world builders' climb map (Unity), or null for blocks
        /// derived from the district's tiles. A map without the district's fences gets them added.</summary>
        public Parkour EnableMovement(ClimbMap map = null)
        {
            if (map == null) { map = new ClimbMap(); map.AddDistrict(District); }
            else if (map.CountOf(-1) == 0) map.AddDistrict(District, buildings: map.Count == 0);
            Moves = new Parkour(map, District);
            Moves.SetCarryLoad(Movement.CarryLoad);
            Moves.Reset(Foot.Position);
            movesLastPos = Foot.Position;
            movesWasOnFoot = IsOnFoot;
            Movement.Body = Moves;
            return Moves;
        }

        /// <summary>How far above the street the player is (metres; 0 in a car or without the round-9 body).
        /// For the police: officers on foot can't reach someone up on a roof.</summary>
        public double PlayerElevation => IsOnFoot && Moves != null ? Moves.Above : 0;

        /// <summary>The walk through the parkour body. False = use the original walk.</summary>
        bool MovesWalk(VehicleInput input, double dt)
        {
            if (Moves == null || !Moves.Enabled || OnBoard) return false;
            var mv = Moves;
            if (!movesWasOnFoot || (Foot.Position - movesLastPos).Length > 3 * Parkour.M) mv.Reset(Foot.Position);

            // Fists up for a while after a punch (or while the fight code holds a guard).
            if (PunchCooldown > movesLastPunchCd + 0.02) movesLastStrikeAt = mv.Clock;
            mv.FistsUp = MoveStance || mv.Clock - movesLastStrikeAt < 2.6;

            var mi = MoveIn;
            mi.Stick = input.Move ?? Vec2.Zero;
            mi.Sprint = input.Sprint || MoveIn.Sprint;   // MoveIn.Sprint: a scripted sprint (tests)
            mi.FaceAt = null;
            AimLock = null;
            if (input.Aim && LockTarget(Foot.Position) is Vec2 found) { AimLock = found; mi.FaceAt = found; }

            mv.ClearCars();
            for (int i = 0; i < Vehicles.Count; i++)
            {
                var v = Vehicles[i];
                if (v.Retired) continue;
                if ((v.State.Position - Foot.Position).Length > 14 * Parkour.M) continue;
                mv.AddCar(v.State.Position, v.Spec.Radius, v.State.Speed, i);
            }

            var body = Foot;
            mv.Step(ref body, mi, dt, ref Stamina, NeonCore.Skills.RunMultiplier(Skills.Stamina));
            Stats.Run += body.Speed * dt;
            Foot = body;
            movesLastPos = body.Position;
            movesLastPunchCd = PunchCooldown;
            MoveIn.JumpPressed = false;

            if (mv.PendingDamage > 0)
            {
                Hurt(mv.PendingDamage);
                mv.PendingDamage = 0;
            }

            // Shoulder barge: fists up at a sprint, straight through whoever is in the way.
            bargeCooldown -= dt;
            if (mv.FistsUp && mv.Gear == MoveGear.Sprint && mv.State == MoveState.Ground && bargeCooldown <= 0)
            {
                var fwd = Vec2.Unit(body.Heading);
                for (int k = 0; k < Crowd.People.Count; k++)
                {
                    var p = Crowd.People[k];
                    if (!p.IsOut) continue;
                    var rel = p.Position - body.Position;
                    if (rel.Length > FootDynamics.Radius + Crowd.Radius + 4 || rel.Dot(fwd) <= 0) continue;
                    bargeCooldown = 0.6;
                    Barges++;
                    int id = p.Id;
                    moveEvents.AddRange(Crime(FistRules.AssaultHeat, p.Position, id));
                    moveEvents.AddRange(KnockDownPerson(k));
                    Crowd.Scare(p.Position, 220);
                    break;
                }
            }

            // A strike thrown by the move: a vault-punch as the feet land, a flying knee off a ledge or a jump.
            if (mv.PendingStrike == 1 || mv.PendingStrike == 3)
            {
                bool isKnee = mv.PendingStrike == 3;
                mv.PendingStrike = 0;
                double was = PunchPower;
                PunchPower = was * (isKnee ? 2.0 : 1.25);
                PunchCooldown = 0;
                var hit = StrikeWith(isKnee ? Strike.Right : Strike.Jab);
                PunchPower = was;
                moveEvents.AddRange(hit);
                MoveStrikes++;
                if (isKnee) mv.FlyingKnees++;
                movesLastStrikeAt = mv.Clock;
                movesLastPunchCd = PunchCooldown;
            }
            return true;
        }

        /// <summary>Puts the player on foot at `p`, standing on whatever is under `feet` metres (a roof).</summary>
        public void PlaceOnFoot(Vec2 p, double heading, double feet)
        {
            Teleport(p, heading);
            if (Moves == null) return;
            Moves.Reset(p, feet);
            movesLastPos = p;
            movesWasOnFoot = IsOnFoot;
        }

        /// <summary>A flying knee: from a hang or in the air the punch button drops into a knee instead.</summary>
        public bool QueueAirStrike()
        {
            if (Moves == null || !IsOnFoot) return false;
            var st = Moves.State;
            if (st != MoveState.Air && st != MoveState.Hang) return false;
            Moves.PendingStrike = 2;
            return true;
        }

        /// <summary>Called every step after the walk or the drive (City.Step): the body's events join the step's.</summary>
        void MovesAfterWalk(List<CityEvent> events)
        {
            movesWasOnFoot = IsOnFoot && Moves != null;
            if (moveEvents.Count == 0) return;
            events.AddRange(moveEvents);
            moveEvents.Clear();
        }
    }
}
