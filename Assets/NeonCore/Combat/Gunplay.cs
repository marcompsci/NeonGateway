using System;

namespace NeonCore
{
    /// <summary>
    /// Round 9: one weapon in the hands, frame by frame, with no allocation. Rounds in the magazine (the rest are the
    /// reserve in `Inventory`), reloads that take time, a fire-rate clock, bloom that grows with each shot and
    /// settles, and recoil: each shot kicks the camera up and to a side, then it eases back (`KickPitch`/`KickYaw`
    /// are what the camera adds this frame). Spread per pellet comes from a seeded generator, so tests repeat.
    /// </summary>
    public struct GunHandling
    {
        public WeaponID Weapon;
        public int InMag;
        /// <summary>Seconds left on a reload (0 = not reloading).</summary>
        public float Reloading;
        public float ReloadTotal;
        public float Cooldown;
        /// <summary>Degrees of extra spread from firing.</summary>
        public float Bloom;
        /// <summary>Camera recoil (degrees) still applied; eases back to 0.</summary>
        public float KickPitch, KickYaw;
        /// <summary>Seconds since the last shot (animation and HUD).</summary>
        public float SinceShot;
        public int ShotsFired;
        SplitMix64 rng;

        public const int MaxPellets = 12;

        public GunHandling(WeaponID w, int inMag, ulong seed)
        {
            Weapon = w; InMag = inMag; Reloading = 0; ReloadTotal = 0; Cooldown = 0; Bloom = 0; KickPitch = 0; KickYaw = 0;
            SinceShot = 99; ShotsFired = 0; rng = new SplitMix64(seed);
        }

        public bool IsReloading => Reloading > 0;
        /// <summary>0..1 through the reload (1 when not reloading).</summary>
        public float ReloadProgress => ReloadTotal > 0 && Reloading > 0 ? 1f - Reloading / ReloadTotal : 1f;

        /// <summary>Spread half-angle (degrees) right now: hip or aimed, plus bloom, plus moving.</summary>
        public float Spread(in ArmsInfo a, bool ads, float move01) =>
            (ads ? a.AdsSpread : a.HipSpread) + Bloom + Math.Max(0f, Math.Min(1f, move01)) * a.MoveSpread * (ads ? 0.5f : 1f);

        /// <summary>Swap weapons: the magazine of the new one starts loaded from `reserve`.</summary>
        public void Switch(WeaponID w, int reserve, in ArmsInfo a)
        {
            Weapon = w;
            InMag = a.IsMelee ? 0 : Math.Min(a.Magazine, Math.Max(0, reserve));
            Reloading = ReloadTotal = 0;
            Cooldown = 0.35f;   // drawing it
            Bloom = 0;
        }

        /// <summary>The clocks. `reserve` is every round owned (magazine included); a finished reload fills from it.
        /// Returns true on the frame a reload completes.</summary>
        public bool Step(float dt, in ArmsInfo a, int reserve)
        {
            bool done = false;
            SinceShot += dt;
            if (Cooldown > 0) Cooldown = Math.Max(0, Cooldown - dt);
            if (Reloading > 0)
            {
                Reloading -= dt;
                if (Reloading <= 0)
                {
                    Reloading = 0;
                    InMag = Math.Min(a.Magazine, Math.Max(0, reserve));
                    done = true;
                }
            }
            if (SinceShot > 0.12f) Bloom = Math.Max(0, Bloom - a.BloomRecover * dt);
            float k = 1f - (float)Math.Exp(-a.KickRecover * dt);
            KickPitch -= KickPitch * k;
            KickYaw -= KickYaw * k;
            return done;
        }

        /// <summary>Starts a reload if the magazine isn't full and there are rounds to put in it.</summary>
        public bool StartReload(in ArmsInfo a, int reserve)
        {
            if (a.IsMelee || Reloading > 0 || InMag >= a.Magazine || reserve <= InMag) return false;
            Reloading = ReloadTotal = a.ReloadSeconds;
            return true;
        }

        public bool CanFire(in ArmsInfo a) => Cooldown <= 0 && Reloading <= 0 && (a.IsMelee || InMag > 0);

        /// <summary>
        /// Fires once if it can: uses a round, starts the fire-rate clock, adds bloom and recoil. Writes each pellet's
        /// direction offset (degrees yaw, pitch) inside the current spread into `yaw`/`pitch` (length >= MaxPellets).
        /// Returns the pellet count, 0 if it didn't fire. `interval` is seconds between shots (WeaponSpec.FireInterval).
        /// `steady` (0..1): the Heartline steadies aim (less spread and kick).
        /// </summary>
        public int Fire(in ArmsInfo a, float interval, bool ads, float move01, float steady, float[] yaw, float[] pitch)
        {
            if (!CanFire(a)) return 0;
            Cooldown = interval;
            SinceShot = 0;
            ShotsFired++;
            if (a.IsMelee) { yaw[0] = 0; pitch[0] = 0; return 1; }
            InMag--;
            float spread = Spread(a, ads, move01) * (1f - 0.6f * steady);
            int n = Math.Max(1, Math.Min(MaxPellets, a.Pellets));
            for (int i = 0; i < n; i++)
            {
                // Uniform over the disc (sqrt radius), so the centre isn't overweighted.
                double r = Math.Sqrt(Unit()) * spread, t = Unit() * Math.PI * 2;
                yaw[i] = (float)(Math.Cos(t) * r);
                pitch[i] = (float)(Math.Sin(t) * r);
            }
            Bloom = Math.Min(a.BloomMax, Bloom + a.Bloom);
            float kick = 1f - 0.5f * steady;
            KickPitch += a.KickPitch * kick * (ads ? 0.75f : 1f);
            KickYaw += (float)(Unit() * 2 - 1) * a.KickYaw * kick;
            return n;
        }

        double Unit() => (rng.Next() >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>Aim assist strength (Settings › Aiming).</summary>
    public enum AssistLevel { Off, Low, Medium, High }

    /// <summary>Something the crosshair could settle on, as angles from the camera (degrees) and metres away.</summary>
    public struct AimTarget
    {
        public float Yaw, Pitch, Distance;
        /// <summary>Shooting back or hunting the player (crew gunmen, armed police).</summary>
        public bool Threat;
        public bool Visible;
        public int Id;
    }

    /// <summary>
    /// Round 9 aim assist (AimLock): a soft lock that drags the aim toward the nearest threat inside a cone around the crosshair
    /// (cone and pull grow with the strength setting, more while aiming down the sights), and a snap that puts the
    /// crosshair straight on the nearest threat in a wider cone the moment ADS starts. Off does nothing. Pure maths on
    /// angles so it runs without allocation and can be tested.
    /// </summary>
    public static class AimLock
    {
        /// <summary>Soft-lock cone (degrees) per level.</summary>
        public static float Cone(AssistLevel l, bool ads)
        {
            float c = l == AssistLevel.Low ? 3f : l == AssistLevel.Medium ? 5f : l == AssistLevel.High ? 8f : 0f;
            return ads ? c * 1.35f : c;
        }

        /// <summary>Fraction of the gap closed per second while locked.</summary>
        public static float Pull(AssistLevel l) => l == AssistLevel.Low ? 2.5f : l == AssistLevel.Medium ? 5f : l == AssistLevel.High ? 9f : 0f;

        /// <summary>The snap cone on ADS (degrees).</summary>
        public static float SnapCone(AssistLevel l) => l == AssistLevel.Off ? 0f : 10f + 6f * (int)l;

        static float Delta(float a, float b)
        {
            float d = (a - b) % 360f;
            if (d > 180f) d -= 360f;
            if (d < -180f) d += 360f;
            return d;
        }

        /// <summary>The visible threat nearest the crosshair inside `cone` degrees (-1 if none). Nearer targets win ties.</summary>
        public static int Nearest(float aimYaw, float aimPitch, AimTarget[] targets, int count, float cone, bool threatsOnly = true)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var t = targets[i];
                if (!t.Visible || threatsOnly && !t.Threat) continue;
                float dy = Delta(t.Yaw, aimYaw), dp = t.Pitch - aimPitch;
                float ang = (float)Math.Sqrt(dy * dy + dp * dp);
                if (ang > cone) continue;
                float score = ang + t.Distance * 0.02f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        /// <summary>
        /// One frame of soft lock: how far (degrees) to move the aim this frame toward the chosen target. Returns the
        /// target index or -1. Friction near the target (the pull eases as the gap closes) keeps it from feeling sticky.
        /// </summary>
        public static int Soft(float aimYaw, float aimPitch, AimTarget[] targets, int count, AssistLevel level, bool ads, float dt,
                               out float yawStep, out float pitchStep)
        {
            yawStep = pitchStep = 0;
            if (level == AssistLevel.Off) return -1;
            int i = Nearest(aimYaw, aimPitch, targets, count, Cone(level, ads));
            if (i < 0) return -1;
            float dy = Delta(targets[i].Yaw, aimYaw), dp = targets[i].Pitch - aimPitch;
            float k = 1f - (float)Math.Exp(-Pull(level) * dt);
            yawStep = dy * k;
            pitchStep = dp * k;
            return i;
        }

        /// <summary>ADS just started: the threat to snap to (or -1).</summary>
        public static int Snap(float aimYaw, float aimPitch, AimTarget[] targets, int count, AssistLevel level) =>
            level == AssistLevel.Off ? -1 : Nearest(aimYaw, aimPitch, targets, count, SnapCone(level));

        /// <summary>Auto-fire: the crosshair (with the weapon's spread) is on a threat.</summary>
        public static bool OnTarget(float aimYaw, float aimPitch, AimTarget[] targets, int count, float spread) =>
            Nearest(aimYaw, aimPitch, targets, count, Math.Max(1.2f, spread)) >= 0;
    }

    /// <summary>
    /// Round 9 "Heartline": our own focus mechanic. Hold the button on the left of the screen and the world slows while
    /// the meter drains; your heartbeat and breath fill the silence, colour drains away and every threat in range shows
    /// in red through walls (people in white, police in blue). Aiming in Heartline tags targets (up to `TagLimit`);
    /// letting go fires one shot at each. The meter refills after a pause and on takedowns; upgrades lengthen it and add
    /// tags. Real time (not slowed time) drives the meter.
    /// </summary>
    public sealed class Heartline
    {
        public const string Name = "Heartline";
        public const float SlowScale = 0.3f;
        public const float MinStart = 1f;
        public const float DrainPerSecond = 1f;
        public const float RefillPerSecond = 0.35f;
        public const float RefillDelay = 2f;
        public const float TakedownRefill = 0.6f;

        public int Level { get; private set; }
        public float Meter { get; private set; }
        public bool Active { get; private set; }
        /// <summary>0..1 eased: how far into the slow-down the world is (the time scale and the visuals follow it).</summary>
        public float Amount { get; private set; }
        public float SinceEnd { get; private set; } = 99f;
        readonly int[] tags = new int[HeartlineRules.MaxTags];
        public int TagCount { get; private set; }

        public Heartline(int level) { SetLevel(level); Meter = Max; }

        public void SetLevel(int level)
        {
            Level = Math.Max(0, Math.Min(HeartlineRules.MaxLevel, level));
            Meter = Math.Min(Meter, Max);
        }

        public float Max => HeartlineRules.Seconds(Level);
        public int TagLimit => HeartlineRules.Tags(Level);
        public float TimeScale => 1f - (1f - SlowScale) * Amount;
        public int Tag(int i) => tags[i];

        /// <summary>Pressed: starts if there's enough in the meter.</summary>
        public bool Begin()
        {
            if (Active || Meter < MinStart) return false;
            Active = true;
            TagCount = 0;
            return true;
        }

        /// <summary>Released (or ran dry). The tags stay readable until the next Begin; returns how many there are.</summary>
        public int End()
        {
            if (!Active) return 0;
            Active = false;
            SinceEnd = 0;
            return TagCount;
        }

        /// <summary>Tags a target (by id) while active. False if full, already tagged or not active.</summary>
        public bool TagTarget(int id)
        {
            if (!Active || TagCount >= TagLimit) return false;
            for (int i = 0; i < TagCount; i++) if (tags[i] == id) return false;
            tags[TagCount++] = id;
            return true;
        }

        public void ClearTags() => TagCount = 0;

        /// <summary>A takedown tops the meter up a little.</summary>
        public void Takedown() => Meter = Math.Min(Max, Meter + TakedownRefill);

        /// <summary>Real-time step. Returns true on the frame it runs dry.</summary>
        public bool Step(float realDt)
        {
            bool dry = false;
            if (Active)
            {
                Meter = Math.Max(0, Meter - DrainPerSecond * realDt);
                if (Meter <= 0) { End(); dry = true; }
            }
            else
            {
                SinceEnd += realDt;
                if (SinceEnd > RefillDelay) Meter = Math.Min(Max, Meter + RefillPerSecond * realDt);
            }
            // Ease in over ~0.35 s and out over ~0.25 s (smooth, never a hard cut).
            float target = Active ? 1f : 0f;
            float rate = Active ? 1f / 0.35f : 1f / 0.25f;
            Amount = target > Amount ? Math.Min(target, Amount + rate * realDt) : Math.Max(target, Amount - rate * realDt);
            return dry;
        }

        public void Refill() { Meter = Max; Active = false; Amount = 0; TagCount = 0; }
    }

    public static class HeartlineRules
    {
        public const int MaxLevel = 3;
        public const int MaxTags = 6;
        /// <summary>Seconds of meter: 6, 8, 10, 12.</summary>
        public static float Seconds(int level) => 6f + 2f * Math.Max(0, Math.Min(MaxLevel, level));
        /// <summary>Targets that can be tagged: 3, 4, 5, 6.</summary>
        public static int Tags(int level) => 3 + Math.Max(0, Math.Min(MaxLevel, level));
        /// <summary>The price of the next upgrade (0 at the top).</summary>
        public static int UpgradePrice(int level) => level == 0 ? 1500 : level == 1 ? 3000 : level == 2 ? 5000 : 0;
        /// <summary>Metres within which Heartline shows people through walls.</summary>
        public const float RevealRange = 60f;

        public static bool Upgrade(PlayerProgress p, CombatState s)
        {
            int price = UpgradePrice(s.HeartlineLevel);
            if (price <= 0 || p.Credits < price) return false;
            p.Credits -= price;
            s.HeartlineLevel++;
            return true;
        }
    }
}
