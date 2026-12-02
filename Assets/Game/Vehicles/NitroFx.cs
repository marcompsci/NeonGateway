using UnityEngine;

namespace NeonGateway
{
    /// <summary>Round 9: the boost's exhaust flames - flickering blue-white cores in orange tongues off the tail, one
    /// batched billboard mesh (one draw), plus a short heat shimmer of faint sprites. No allocation per frame.</summary>
    public sealed class NitroFx
    {
        readonly GlowSprites flames;
        float clock;

        public NitroFx(Transform parent)
        {
            flames = new GlowSprites(parent, "NitroFlames", 24, Mats.Fx("fx.nitro", Color.white, Textures.SoftDot(), 8));
        }

        /// <summary>`amount` 0..1 (0 = nothing drawn).</summary>
        public void Tick(Camera cam, VehicleView car, float amount, float dt)
        {
            flames.Begin(cam);
            if (car != null && amount > 0.01f)
            {
                clock += dt;
                var back = -car.BodyForward;
                var b = car.Model.Bounds;
                // The exhaust tips: low at the tail, either side of the centre (bikes: one, under the tail).
                float y = Mathf.Max(0.28f, b.min.y + b.size.y * 0.28f);
                for (int s = car.IsBike ? 0 : -1; s <= 1; s += 2)
                {
                    var tip = car.BodyTransform.TransformPoint(new Vector3(car.IsBike ? 0.1f : s * b.extents.x * 0.35f, y, b.min.z - 0.05f));
                    for (int k = 0; k < 4; k++)
                    {
                        float f = 0.75f + 0.25f * Mathf.PerlinNoise(clock * 23f + k * 3.1f, s * 7.7f);
                        var p = tip + back * (0.12f + 0.16f * k) * f * amount;
                        float size = (0.5f - 0.07f * k) * f * amount;
                        var col = k == 0 ? new Color(0.75f, 0.9f, 1f, 0.95f * amount) : k == 1 ? new Color(0.35f, 0.55f, 1f, 0.8f * amount)
                                : new Color(1f, 0.55f, 0.15f, (0.55f - 0.12f * k) * amount);
                        flames.Add(p, size, col);
                    }
                }
            }
            flames.End();
        }
    }
}
