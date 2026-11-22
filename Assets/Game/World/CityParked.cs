using System.Collections.Generic;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Parked cars that are scenery: copies of the game's own car models (VehicleLibrary, read only) baked into the
    /// chunk meshes in driveways and carports, where nothing can drive into them (the drivable car parks get real,
    /// enterable cars from NeonCore's RegionParked instead). A handful of paint colours keep the draw calls down.
    /// Plus café tables on the boardwalk.
    /// </summary>
    public sealed partial class CityBuilder
    {
        static readonly string[] StaticModels = { "kestrel", "meridian", "haulmark", "razor" };
        static readonly Color[] StaticPaints =
        {
            new Color(0.86f, 0.87f, 0.88f), new Color(0.08f, 0.09f, 0.1f), new Color(0.5f, 0.52f, 0.55f),
            new Color(0.55f, 0.08f, 0.06f), new Color(0.12f, 0.22f, 0.45f), new Color(0.75f, 0.65f, 0.45f),
        };
        static Material[] staticPaintMats;
        readonly List<Vector3> sv = new List<Vector3>(), sn = new List<Vector3>();
        readonly List<Vector2> suv = new List<Vector2>();
        readonly List<int> st = new List<int>();
        public int StaticCars { get; private set; }

        /// <summary>A parked car baked into the chunk under it (nose along `yaw`).</summary>
        void StaticCar(Vector3 at, float yaw, int seed)
        {
            if (staticPaintMats == null)
            {
                staticPaintMats = new Material[StaticPaints.Length];
                for (int i = 0; i < StaticPaints.Length; i++) staticPaintMats[i] = Mats.Lit("car.static" + i, StaticPaints[i], 0.75f, 0.1f);
            }
            VehicleLibrary.Model model;
            try { model = VehicleLibrary.Load(StaticModels[Mathf.Abs(seed) % StaticModels.Length]); }
            catch (System.Exception) { return; }
            var paint = staticPaintMats[Mathf.Abs(seed * 7 + 3) % staticPaintMats.Length];
            var b = cars.At(at);
            var xf = Matrix4x4.TRS(new Vector3(at.x, Kerb + 0.02f, at.z), Quaternion.Euler(0, yaw, 0), Vector3.one);
            // Scenery copies: opaque glass and no interior (seats, dash, gauges) - nobody looks in, and it keeps the chunk light.
            // Round 6: the exterior copy (interior left out, plain parts merged into the shared atlas material).
            var mats = new Material[model.ExteriorSlots.Length];
            VehicleLibrary.Fill(mats, model.ExteriorSlots, paint, default, false, false, null, model, true);
            for (int s = 0; s < model.ExteriorMesh.subMeshCount && s < mats.Length; s++)
                b.Append(model.ExteriorMesh, s, mats[s], xf, sv, sn, suv, st);
            foreach (var p in model.Rig)
            {
                if (p.Kind != 0 || model.Wheels.Length == 0) continue;
                int wi = Mathf.Min(p.WheelMesh, model.Wheels.Length - 1);
                var wxf = xf * Matrix4x4.TRS(p.Position, Quaternion.identity, p.Position.x > 0 ? new Vector3(-1, 1, 1) : Vector3.one);
                var wm = VehicleLibrary.Materials(model.WheelSlots[wi], paint);
                for (int s = 0; s < model.Wheels[wi].subMeshCount && s < wm.Length; s++) b.Append(model.Wheels[wi], s, wm[s], wxf, sv, sn, suv, st);
            }
            // The far layer gets a painted box (round 6: a matte copy of the paint, so it folds into the chunk's
            // shared plain-colour material instead of costing a draw per paint colour per far chunk).
            var bounds = model.Mesh.bounds;
            int pi = Mathf.Abs(seed * 7 + 3) % StaticPaints.Length;
            var farPaint = Mats.Lit("car.static.far" + pi, StaticPaints[pi], 0.5f);
            far.At(at).OrientedBox(farPaint, farPaint, new Vector3(at.x, Kerb, at.z), new Vector3(bounds.size.x, bounds.size.y * 0.8f, bounds.size.z), yaw);
            StaticCars++;
        }

        void ParkedAndProps()
        {
            // Café tables along the boardwalk by the shacks.
            for (int r = 27; r < d.Rows; r += 4)
            {
                int c = 102;
                if (LU(c, r) != 'K') continue;
                Rect(c, r, out float x0, out float z0, out _, out _);
                CafeTable(new Vector3(x0 + 3f, Kerb, z0 + 5f), r);
            }
        }
    }
}
