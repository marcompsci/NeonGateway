using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 5 vehicle previews (added to Shots.All): every model lined up by day, three-quarter close-ups of the new
    /// ones (a contact sheet), cockpit views with live gauges, the lamps at night (indicators, brake, reverse, the
    /// police road glow), paint finishes and dirt, and rain beading on the paint.
    /// </summary>
    public static class VehicleShots
    {
        static readonly Color[] Colours =
        {
            new Color(0.55f, 0.04f, 0.08f), new Color(0.95f, 0.5f, 0.03f), new Color(0.08f, 0.12f, 0.22f), new Color(0.86f, 0.87f, 0.9f),
            new Color(0.06f, 0.2f, 0.45f), new Color(0.1f, 0.25f, 0.75f), new Color(0.2f, 0.52f, 0.44f), new Color(0.2f, 0.22f, 0.2f),
            new Color(0.9f, 0.9f, 0.9f), new Color(0.9f, 0.9f, 0.9f), new Color(0.1f, 0.12f, 0.16f), new Color(0.85f, 0.2f, 0.15f),
            new Color(0.5f, 0.8f, 0.78f), new Color(0.88f, 0.89f, 0.9f),
        };

        public static void Add(List<Shots.Shot> list)
        {
            list.Add(new Shots.Shot { Name = "veh_lineup_day", Hour = 15.5f, Build = (root, sky) => LineUp(root, out _) });
            list.Add(Sheet("veh_closeups", 16.2f, Closeups));
            list.Add(Sheet("veh_interiors", 15.0f, Interiors));
            list.Add(Sheet("veh_interiors_night", 22.0f, Interiors));
            list.Add(new Shots.Shot { Name = "veh_lights_night", Hour = 22.5f, Build = (root, sky) => Lights(root) });
            list.Add(new Shots.Shot { Name = "veh_paint", Hour = 16.8f, Build = (root, sky) => Paint(root, false) });
            list.Add(new Shots.Shot { Name = "veh_paint_rain", Hour = 13.0f, Build = (root, sky) => { sky.Overcast = 1f; sky.SetHour(13f); return Paint(root, true); } });
        }

        static Shots.Shot Sheet(string name, float hour, System.Func<Transform, List<(Vector3, Vector3, float)>> build)
        {
            List<(Vector3, Vector3, float)> frames = null;
            var shot = new Shots.Shot { Name = name, Hour = hour };
            shot.Build = (root, sky) => { frames = build(root); shot.Frames = frames.Count; return frames[0]; };
            shot.Frame = i => frames[i];
            return shot;
        }

        /// <summary>All fourteen models along the avenue in two rows, noses to the right.</summary>
        static (Vector3, Vector3, float) LineUp(Transform root, out List<VehicleView> views)
        {
            views = new List<VehicleView>();
            var names = VehicleLibrary.All;
            float x = 6f, x2 = 6f;
            for (int i = 0; i < names.Length; i++)
            {
                bool back = i >= 7;
                var v = new VehicleView(names[i], Colours[i % Colours.Length], root);
                float len = v.Length;
                float at = back ? x2 : x;
                v.Pose(new Vector3(at + len / 2, 0, back ? 124.5f : 118.5f), 90f, 0, i == 0 ? 0.4f : 0, false, false, 0);
                if (back) x2 += len + 2.2f; else x += len + 2.2f;
                views.Add(v);
            }
            return (new Vector3(34f, 6.5f, 98f), new Vector3(40f, 0.9f, 121.5f), 58f);
        }

        /// <summary>A front three-quarter close-up of each round 5 model (contact sheet).</summary>
        static List<(Vector3, Vector3, float)> Closeups(Transform root)
        {
            var frames = new List<(Vector3, Vector3, float)>();
            var names = VehicleLibrary.Round5;
            for (int i = 0; i < names.Length; i++)
            {
                var v = new VehicleView(names[i], Colours[6 + i], root);
                var p = new Vector3(20f + i * 16f, 0f, 120f);
                v.Pose(p, 90f, 0, 0.25f, false, false, 0);
                var b = v.Model.Bounds;
                float s = Mathf.Max(b.size.z, 2.4f);
                var c = p + Vector3.up * (b.size.y * 0.45f);
                frames.Add((c + new Vector3(s * 0.75f + 1.2f, b.size.y * 0.35f + 0.4f, -(s * 0.62f + 1.6f)), c + Vector3.right * (s * 0.08f), 40f));
            }
            return frames;
        }

        /// <summary>From the driver's eyes: dash, gauges at speed (needles live), wheel, mirrors.</summary>
        static List<(Vector3, Vector3, float)> Interiors(Transform root)
        {
            var frames = new List<(Vector3, Vector3, float)>();
            var names = new[] { "kestrel", "aerin", "metrocab", "bastion", "seabreeze", "tidebus", "pipit", "hookline" };
            for (int i = 0; i < names.Length; i++)
            {
                var v = new VehicleView(names[i], Colours[i + 3], root);
                var p = new Vector3(20f + i * 16f, 0f, 120f);
                v.PrepareInterior();
                v.SetDriveInput(0.6f, 0f);
                v.Pose(p, 90f, 9f + i * 3.5f, -0.15f, false, true, 0);
                var eye = v.CockpitEyeWorld + v.BodyForward * 0.1f;
                frames.Add((eye, eye + v.BodyForward * 3f + Vector3.down * 0.55f, 68f));
            }
            return frames;
        }

        /// <summary>Night: left and right indicators, hazards, brake lights, reversing, a police car's road glow.</summary>
        static (Vector3, Vector3, float) Lights(Transform root)
        {
            VehicleView.PreviewBlinkOn = true;
            var set = new (string model, int signal, bool brake, float speed)[]
            {
                ("aerin", -1, false, 0f), ("metrocab", 1, true, 0f), ("pipit", 2, false, 0f), ("bastion", 0, false, -1.2f), ("kestrel", 0, true, 0f),
            };
            float x = 30f;
            for (int i = 0; i < set.Length; i++)
            {
                var v = new VehicleView(set[i].model, Colours[(i * 3) % Colours.Length], root);
                if (set[i].signal != 0) v.ForceIndicator(set[i].signal);
                // Facing away from the camera (tails toward it), alternating so some show their noses.
                float yaw = i % 2 == 0 ? 0f : 180f;
                v.Pose(new Vector3(x, 0, 118f), yaw, set[i].speed, 0, set[i].brake, true, 0);
                x += 4.2f;
            }
            var cop = new VehicleView("meridian", new Color(0.92f, 0.93f, 0.95f), root);
            cop.AddPoliceKit();
            cop.Pose(new Vector3(x + 2f, 0, 119f), 20f, 0, 0, false, true, 0);
            cop.SetSiren(true, true, 0.01f);
            VehicleView.PreviewBlinkOn = false;
            return (new Vector3(36f, 2.6f, 107f), new Vector3(39f, 0.8f, 118.5f), 52f);
        }

        /// <summary>Gloss, metallic flake, matte, pearl, then dusty and filthy (dry), or the same in the rain (beads).</summary>
        static (Vector3, Vector3, float) Paint(Transform root, bool wet)
        {
            if (wet && CityBuilder.Last != null) CityBuilder.Last.SetWet(1f);
            var c = new Color(0.62f, 0.05f, 0.09f);
            for (int i = 0; i < 6; i++)
            {
                var v = new VehicleView(i % 2 == 0 ? "aerin" : "kestrel", c, root);
                switch (i)
                {
                    case 0: v.SetPaint(c, 0.74f, 0.05f); break;
                    case 1: v.SetPaint(new Color(0.12f, 0.22f, 0.5f), 0.86f, 0.7f); break;
                    case 2: v.SetPaint(new Color(0.18f, 0.2f, 0.19f), 0.2f, 0f); break;
                    case 3: v.SetPaint(new Color(0.9f, 0.9f, 0.88f), 0.8f, 0.2f); v.SetFinish(1f, 0.4f, 1f, new Color(0.55f, 0.75f, 1f)); break;
                    case 4: v.SetPaint(new Color(0.1f, 0.1f, 0.11f), 0.8f, 0.3f); v.Dirt = 0.45f; break;
                    default: v.SetPaint(new Color(0.85f, 0.86f, 0.88f), 0.74f, 0.05f); v.Dirt = 1f; break;
                }
                v.Pose(new Vector3(24f + i * 5.4f, 0, 120f), 30f, 0, 0, false, false, 0);
            }
            return (new Vector3(36f, 3.2f, 109f), new Vector3(37.5f, 0.7f, 120f), 48f);
        }
    }
}
