using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Preview renders for the batch check (NGBuild.RenderShots, Editor only, no play mode): the
    /// vehicle line-up, a street at day and at night, and the people line-up. Each shot builds what
    /// it needs into a fresh root, renders one frame to a texture and returns PNG bytes.
    /// </summary>
    public static class Shots
    {
        public sealed class Shot
        {
            public string Name;
            public float Hour;
            public Func<Transform, Atmosphere, (Vector3 eye, Vector3 at, float fov)> Build;
        }

        public static List<Shot> All()
        {
            var list = new List<Shot>();
            list.Add(new Shot { Name = "cars_day", Hour = 15.5f, Build = (root, sky) => CarLine(root) });
            list.Add(new Shot { Name = "cars_closeup", Hour = 16.5f, Build = (root, sky) => { CarLine(root); return (new Vector3(13.5f, 1.3f, 115.5f), new Vector3(8.3f, 0.65f, 121f), 42f); } });
            list.Add(new Shot { Name = "street_day", Hour = 11f, Build = (root, sky) => Street(root) });
            list.Add(new Shot { Name = "street_dusk", Hour = 19.6f, Build = (root, sky) => Street(root) });
            list.Add(new Shot { Name = "street_night", Hour = 23f, Build = (root, sky) => Street(root) });
            list.Add(new Shot { Name = "aerial", Hour = 17f, Build = (root, sky) => (new Vector3(-60, 140, -40), new Vector3(200, 0, 240), 55f) });
            list.Add(new Shot { Name = "people", Hour = 14f, Build = (root, sky) => People(root) });
            return list;
        }

        static (Vector3, Vector3, float) CarLine(Transform root)
        {
            // Along the avenue in front of the safehouse (row 20-21), nose to the camera's right.
            var names = VehicleLibrary.Names;
            var colours = new[] { new Color(0.55f, 0.04f, 0.08f), new Color(0.95f, 0.5f, 0.03f), new Color(0.08f, 0.12f, 0.22f),
                                  new Color(0.86f, 0.87f, 0.9f), new Color(0.06f, 0.2f, 0.45f), new Color(0.1f, 0.25f, 0.75f) };
            float x = 6f;
            for (int i = 0; i < names.Length; i++)
            {
                var v = new VehicleView(names[i], colours[i], root);
                float len = v.Length;
                v.Pose(new Vector3(x + len / 2, 0, 121f), 90f, 0, i == 0 ? 0.4f : 0, false, false, 0);
                x += len + 2.5f;
            }
            return (new Vector3(30f, 3.2f, 105f), new Vector3(32f, 0.8f, 121f), 50f);
        }

        static (Vector3, Vector3, float) Street(Transform root)
        {
            var names = VehicleLibrary.Names;
            var rng = new System.Random(3);
            for (int i = 0; i < 6; i++)
            {
                var v = new VehicleView(names[i % 4], Color.HSVToRGB((float)rng.NextDouble(), 0.6f, 0.7f), root);
                v.Pose(new Vector3(40f + i * 13f, 0, i % 2 == 0 ? 117.5f : 123.5f), i % 2 == 0 ? 90f : -90f, 0, 0, false, true, 0);
            }
            PeopleShowcase.Line(root, 6, 11).ForEach(g => g.transform.position += new Vector3(38f, CityBuilder.Kerb, 106f));
            return (new Vector3(30f, 2.2f, 103.5f), new Vector3(70f, 3f, 124f), 55f);
        }

        static (Vector3, Vector3, float) People(Transform root)
        {
            var row = PeopleShowcase.Line(root, 8, 5);
            foreach (var g in row) g.transform.position += new Vector3(30f, CityBuilder.Kerb, 106f);
            return (new Vector3(34.2f, 1.35f, 112.5f), new Vector3(34.2f, 1.0f, 106f), 45f);
        }

        /// <summary>Renders one frame of an existing camera to PNG.</summary>
        public static byte[] Grab(Camera cam)
        {
            const int W = 1600, H = 740;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            // Outside play mode there is no frame loop, so skinned meshes keep their first pose
            // unless told to re-skin on every render (the shadow pass already uses the new pose).
            foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
                smr.forceMatrixRecalculationPerRender = true;
            cam.Render();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new UnityEngine.Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = old;
            return tex.EncodeToPNG();
        }

        public static byte[] Render(Shot shot)
        {
            var root = new GameObject("Shot " + shot.Name).transform;
            try
            {
                var builder = new CityBuilder(District.PortAuroraDocks, root);
                builder.Build();
                var sky = new Atmosphere(root, builder.NightGlow, builder.LampPositions);
                sky.SetHour(shot.Hour);
                var (eye, at, fov) = shot.Build(root, sky);
                var cam = new ChaseCamera(root).Cam;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                cam.fieldOfView = fov;
                sky.UpdateLamps(eye);
                const int W = 1600, H = 740;
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new UnityEngine.Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;
                return tex.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root.gameObject);
            }
        }
    }
}
