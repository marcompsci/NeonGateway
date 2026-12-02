using UnityEngine;

namespace NeonGateway
{
    /// <summary>How a weapon is held this frame (set by the combat layer before the view is posed).</summary>
    public struct GunPose
    {
        /// <summary>0..1: the weapon up and pointed (0 = lowered or holstered).</summary>
        public float Weight;
        /// <summary>0..1: aimed down the sights (brought up to the eye).</summary>
        public float Ads;
        /// <summary>World direction it points.</summary>
        public Vector3 Dir;
        public bool TwoHanded, Melee;
        /// <summary>The weapon (parented to the right hand) and where the left hand holds it, in its space.</summary>
        public Transform Weapon;
        public Vector3 Support;
        /// <summary>0..1 recoil impulse (decays in the animator).</summary>
        public float Kick;
        /// <summary>0..1 through a reload, -1 not reloading.</summary>
        public float Reload;
        /// <summary>0..1 through a melee swing, -1 none.</summary>
        public float Swing;
        /// <summary>Lean the shoulders when the camera's shoulder swaps (-1 left, +1 right).</summary>
        public float Shoulder;

        public static GunPose None => new GunPose { Reload = -1f, Swing = -1f, Shoulder = 1f };
    }

    /// <summary>
    /// Round 9 combat poses on top of everything else: a weapon held in both hands (or one, for a pistol held out with
    /// the other cupping it), the chest and shoulders turned into the aim, brought up to the eye for ADS, a recoil kick
    /// through the arms and shoulders that settles, a reload (weapon tipped, the support hand to the magazine and back),
    /// a two-handed melee swing, and hit reactions through the existing flinch. Two-bone IK puts the hands on the
    /// weapon; the firing hand is turned so the barrel follows the aim exactly.
    /// </summary>
    public sealed partial class HumanAnimator
    {
        public GunPose Gun = GunPose.None;
        float gunW, kickV, kickX;

        public Transform HandBone(int side) => bones[hand[side == 0 ? 0 : 1]];
        public Transform ChestBone => bones[iChest];
        public Transform HipsBone => bones[iHips];
        public Transform SpineBone => bones[iSpine];
        public Transform HeadBone => bones[iHead];
        /// <summary>The weapon pose weight actually shown (eased).</summary>
        public float GunWeight => gunW;

        void ResetGun() { Gun = GunPose.None; gunW = 0f; kickV = kickX = 0f; }

        void CombatPose(float dt, float down)
        {
            var g = Gun;
            float want = g.Weapon != null && down < 0.3f ? Mathf.Clamp01(g.Weight) * (1f - Smooth(sitW) ) * (1f - Smooth(rideW)) : 0f;
            gunW = Mathf.MoveTowards(gunW, want, dt / 0.18f);
            // The kick is a spring: an impulse in, a quick recoil and a settle.
            if (g.Kick > 0f) { kickV += g.Kick * 22f; Gun.Kick = 0f; }
            kickV += (-160f * kickX - 18f * kickV) * dt;
            kickX = Mathf.Clamp(kickX + kickV * dt, -0.4f, 1.4f);
            float w = Smooth(gunW);
            if (w <= 0.001f || g.Weapon == null) return;

            var dir = g.Dir.sqrMagnitude > 1e-6f ? g.Dir.normalized : root.forward;
            var local = Quaternion.Inverse(root.rotation) * dir;
            float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -70f, 70f);
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -60f, 60f);
            float ads = Smooth(g.Ads);
            float k = kickX;

            if (g.Melee) { MeleePose(g, w, yaw, dt); return; }

            // Torso into the aim: the spine and chest share the turn and the pitch; the shoulders square up when aimed.
            Rot(iSpine, Ax(yaw * 0.3f * w, Y) * Ax(-pitch * 0.2f * w, X));
            Rot(iChest, Ax(yaw * 0.35f * w, Y) * Ax(-pitch * 0.35f * w + k * 3f * w, X) * Ax(-g.Shoulder * 3f * ads * w, Z));
            Rot(iNeck, Ax(-pitch * 0.15f * w, X));

            var right = root.right;
            var up = Vector3.Cross(dir, right).normalized;
            if (up.y < 0f) up = -up;
            var chest = bones[iChest].position;
            float s = Scale;
            Vector3 hold;
            if (g.TwoHanded)
            {
                // Stock to the shoulder: low ready from the hip, up to the cheek aimed.
                var shoulder = chest + right * 0.16f * s + Vector3.up * 0.08f * s;
                hold = Vector3.Lerp(shoulder + dir * 0.3f * s - up * 0.12f * s - right * 0.02f * s,
                                    shoulder + dir * 0.26f * s + up * 0.07f * s - right * 0.1f * s, ads);
            }
            else
            {
                // A pistol pushed out in front: further out and up to eye height when aimed.
                var mid = chest + right * 0.07f * s + Vector3.up * 0.05f * s;
                hold = Vector3.Lerp(mid + dir * 0.4f * s - up * 0.1f * s, mid + dir * 0.52f * s + up * 0.1f * s - right * 0.05f * s, ads);
            }
            // Recoil: back and up through the arms.
            hold += -dir * (0.06f * k * s) + up * (0.025f * k * s);
            // Reload: the weapon comes down and in, tipped over.
            float rl = g.Reload >= 0f ? Mathf.Sin(Mathf.Clamp01(g.Reload) * Mathf.PI) : 0f;
            hold += -up * (0.1f * rl * s) - dir * (0.08f * rl * s);

            ArmIKWorld(1, hold, root.rotation * new Vector3(0.9f, -0.8f, -0.4f), w, 0.92f);
            var aimRot = Quaternion.LookRotation(dir, up) * Quaternion.Euler(-k * 7f, 0f, rl * 35f);
            var hb = bones[hand[1]];
            hb.rotation = Quaternion.Slerp(hb.rotation, aimRot * Quaternion.Inverse(g.Weapon.localRotation), w);

            // The other hand: on the fore-end (or cupping the pistol grip); mid-reload it goes to the magazine.
            var support = g.Weapon.TransformPoint(g.Support);
            if (rl > 0f) support = Vector3.Lerp(support, g.Weapon.position - up * 0.12f * s, Smooth(rl * 1.6f));
            ArmIKWorld(0, support, root.rotation * new Vector3(-0.9f, -0.9f, -0.2f), w, 0.85f);
            var lb = bones[hand[0]];
            lb.rotation = Quaternion.Slerp(lb.rotation, Quaternion.LookRotation(dir, up) * Ax(g.TwoHanded ? -70f : -30f, Z), w * 0.8f);
        }

        void MeleePose(GunPose g, float w, float yaw, float dt)
        {
            // Ready: up on the right shoulder. Swing: a diagonal arc across the body, chest leading, then follow-through.
            float t = g.Swing >= 0f ? Mathf.Clamp01(g.Swing) : -1f;
            float arc = t < 0f ? 0f : t < 0.25f ? -Smooth(t / 0.25f) * 0.35f : Smooth((t - 0.25f) / 0.45f);
            float s = Scale;
            Rot(iSpine, Ax((yaw * 0.3f + Mathf.Lerp(15f, -35f, Mathf.Clamp01(arc))) * w, Y));
            Rot(iChest, Ax((yaw * 0.3f + Mathf.Lerp(10f, -30f, Mathf.Clamp01(arc))) * w, Y));
            var fwd = root.forward; var right = root.right;
            var chest = bones[iChest].position;
            var ready = chest + right * 0.22f * s + Vector3.up * 0.1f * s - fwd * 0.05f * s;
            var through = chest - right * 0.25f * s - Vector3.up * 0.15f * s + fwd * 0.45f * s;
            var hold = Vector3.Lerp(ready, through, Mathf.Clamp01(arc));
            ArmIKWorld(1, hold, root.rotation * new Vector3(1f, -0.4f, -0.6f), w, 0.95f);
            ArmIKWorld(0, hold - right * 0.06f * s - Vector3.up * 0.06f * s, root.rotation * new Vector3(-1f, -0.6f, -0.3f), w, 0.95f);
            var bladeDir = Vector3.Slerp((Vector3.up * 0.8f - fwd * 0.4f + right * 0.2f).normalized, (fwd * 0.8f - right * 0.6f).normalized, Mathf.Clamp01(arc));
            var hb = bones[hand[1]];
            hb.rotation = Quaternion.Slerp(hb.rotation, Quaternion.LookRotation(bladeDir, fwd) * Quaternion.Inverse(g.Weapon.localRotation), w);
        }
    }
}
