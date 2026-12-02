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
    public static partial class Shots
    {
        public sealed class Shot
        {
            public string Name;
            public float Hour;
            public Func<Transform, Atmosphere, (Vector3 eye, Vector3 at, float fov)> Build;
            /// <summary>Sequence shots (round 4): after Build, Frame(i) advances the scene to frame i and
            /// returns its framing; the frames are tiled into one contact sheet.</summary>
            public int Frames;
            public Func<int, (Vector3 eye, Vector3 at, float fov)> Frame;
            /// <summary>Round 9: a far clip plane for views over the whole state (0 = the default).</summary>
            public float FarClip;
        }

        /// <summary>Round 8 event previews (World/FestivalShots.cs; compiles away without it).</summary>
        static partial void AddRound8(List<Shot> list);

        public static List<Shot> All()
        {
            var list = new List<Shot>();
            list.Add(new Shot { Name = "cars_day", Hour = 15.5f, Build = (root, sky) => CarLine(root) });
            list.Add(new Shot { Name = "cars_closeup", Hour = 16.5f, Build = (root, sky) => { CarLine(root); return (new Vector3(13.5f, 1.3f, 115.5f), new Vector3(8.3f, 0.65f, 121f), 42f); } });
            list.Add(new Shot { Name = "street_day", Hour = 11f, Build = (root, sky) => Street(root) });
            list.Add(new Shot { Name = "street_dusk", Hour = 19.6f, Build = (root, sky) => Street(root) });
            list.Add(new Shot { Name = "street_night", Hour = 23f, Build = (root, sky) => Street(root) });
            list.Add(new Shot { Name = "rain_night", Hour = 22.5f, Build = (root, sky) => RainNight(root, sky) });
            list.Add(new Shot { Name = "damage", Hour = 15.5f, Build = (root, sky) => Damage(root) });
            list.Add(new Shot { Name = "aerial", Hour = 17f, Build = (root, sky) => (new Vector3(-60, 140, -40), new Vector3(200, 0, 240), 55f) });
            list.Add(new Shot { Name = "people", Hour = 14f, Build = (root, sky) => People(root) });
            list.Add(new Shot { Name = "people_faces", Hour = 15.5f, Build = (root, sky) => Faces(root, 0) });
            list.Add(new Shot { Name = "people_faces2", Hour = 10.5f, Build = (root, sky) => Faces(root, 1) });
            list.Add(new Shot { Name = "people_portrait", Hour = 16.5f, Build = (root, sky) => Portrait(root) });
            list.Add(new Shot { Name = "people_idle", Hour = 17.2f, Build = (root, sky) => Idles(root) });
            list.Add(new Shot { Name = "people_shoes", Hour = 13.5f, Build = (root, sky) => Shoes(root) });
            list.Add(new Shot { Name = "people_dusk", Hour = 19.7f, Build = (root, sky) => People(root) });
            list.Add(new Shot { Name = "people_night", Hour = 22.5f, Build = (root, sky) => Night(root, sky) });
            // Round 5 people close-ups: every hair style, the cards alone, beards and brows.
            list.Add(new Shot { Name = "people_hair", Hour = 15.5f, Build = (root, sky) => HairStyles(root, false) });
            list.Add(new Shot { Name = "people_hair_cards", Hour = 15.5f, Build = (root, sky) => HairStyles(root, true) });
            list.Add(new Shot { Name = "people_beards", Hour = 15.5f, Build = (root, sky) => Beards(root) });
            AnimSequences.Add(list);
            WorldShots.Add(list);
            VehicleShots.Add(list);
            Round6Shots.Add(list);
            Round7Shots.Add(list);   // round 7 world: marina, boats, canyon road, tunnel, diner, arcade, pitch
            Round8Shots.Add(list);   // round 8 visuals: penalty + keeper, rider, friend seat, jet ski hands, taco livery, tunnel hill
            AddRound8(list);   // round 8 events (World/FestivalShots.cs): festival night, night market, helicopter, stunt jump, neon tag
            LootShots.Add(list);
            StateShots.Add(list);   // round 9 map (World/State/StateShots.cs): the whole state, the bay, the mountains, the valley city, the south, the desert   // round 9 loot (Loot/LootShots.cs): stash glow, junkyard tow, rebuild stages, watch case, watch close-ups
            Round9VehicleShots.Add(list);   // round 9 vehicles: exotics, bikes, drift on nitro, aircraft, clouds, overlook, tow
            DriveShots10.Add(list);   // round 10 driving (Driving/DriveShots10.cs): brake-to-drift sequence, clean exit at night
            GarageShots.Add(list);   // round 10 garages (Garage/GarageShots.cs): before/after, three builds, rims, a state repair bay, a tuning garage at night, the Port Aurora canopy
            MoveShots9.Add(list);   // round 9 movement (Movement/MoveShots9.cs): vault, climbing a house, rooftops, fists-out, turning
            Npc10Shots.Add(list);   // round 10 NPC life (People10/Npc10Shots.cs): crowd, walkers, bubble, outfit comment, acts, a stare
            return list;
        }

        // People previews stand by the docks (x ~ 34, z ~ 106); each person is put on the ground
        // height of the tile under them (raised sidewalk/plaza or road).
        internal static readonly Vector3 Plaza = new Vector3(34.2f, 0f, 106f);

        internal static float GroundAt(Vector3 p)
        {
            var k = District.PortAurora.Tile(Units.ToSim(p));
            return k == TileKind.Sidewalk || k == TileKind.Plaza ? CityBuilder.Kerb : 0f;
        }

        /// <summary>Six walkers and standers, seen from a three-quarter angle at street level.</summary>
        static (Vector3, Vector3, float) People(Transform root)
        {
            var spots = new List<PeopleShowcase.Spot>();
            for (int i = 0; i < 6; i++)
            {
                bool stand = i % 3 == 2;
                spots.Add(new PeopleShowcase.Spot
                {
                    Look = PeopleShowcase.LookFor(i == 0 ? 0UL : 5000003UL + (ulong)i * 7919UL),
                    Position = Plaza + new Vector3(-2.6f + i * 1.05f, 0f, (i % 2) * 0.7f),
                    Yaw = stand ? -15f + i * 4f : 25f,
                    Speed = stand ? 0f : 1.35f,
                    Motion = stand ? HumanMotion.Stand : HumanMotion.Walk,
                    Idle = stand ? (i == 2 ? IdleActivity.Phone : IdleActivity.HandsInPockets) : IdleActivity.None,
                });
            }
            PeopleShowcase.Group(root, spots, 45, 1f / 30f, GroundAt);
            var at = Plaza + new Vector3(0f, 1.0f, 0.3f);
            return (at + new Vector3(2.6f, 0.45f, 4.6f), at, 42f);
        }

        /// <summary>Head-and-shoulders of six varied people looking at the camera (two rows).</summary>
        static (Vector3, Vector3, float) Faces(Transform root, int set)
        {
            // Facing -z so the afternoon/morning sun lights the faces from the front-left.
            var eye = Plaza + new Vector3(0f, 1.72f, -2.5f);
            var spots = new List<PeopleShowcase.Spot>();
            for (int i = 0; i < 6; i++)
            {
                int row = i / 3, col = i % 3;
                var pos = Plaza + new Vector3((col - 1) * 0.62f + row * 0.31f - 0.15f, row == 1 ? 0.38f : 0f, row == 1 ? 0.75f : 0f);
                ulong seed = set == 0 ? (i == 0 ? 0UL : 77001UL + (ulong)i * 104729UL) : 99991UL + (ulong)i * 15485863UL;
                var look = PeopleShowcase.LookFor(seed);
                look.Hat = HatKind.None;
                look.Glasses = GlassesKind.None;
                // Shorter people are lifted so every face sits in the frame.
                pos.y += (1f - look.Height) * 1.7f;
                spots.Add(new PeopleShowcase.Spot
                {
                    Look = look, Position = pos, Yaw = 180f + (col - 1) * 16f, Motion = HumanMotion.Stand,
                    LookAt = eye + new Vector3(0f, -0.05f, 0f),
                });
            }
            PeopleShowcase.Group(root, spots, 60, 1f / 30f, GroundAt);
            var at = Plaza + new Vector3(0f, 1.62f, 0.3f);
            return (eye, at, 30f);
        }

        /// <summary>Round 5: the twelve hair styles in two rows of six heads (three-quarter view), in
        /// a mid brown so strands read; `cardsOnly` hides the shells under the close-up cards.</summary>
        static (Vector3, Vector3, float) HairStyles(Transform root, bool cardsOnly)
        {
            var styles = new[] { HairStyle.Buzz, HairStyle.Fade, HairStyle.Crop, HairStyle.CurlyTop, HairStyle.Afro, HairStyle.Cornrows,
                                 HairStyle.Braids, HairStyle.Locs, HairStyle.Ponytail, HairStyle.Bun, HairStyle.Bob, HairStyle.Long };
            var eye = Plaza + new Vector3(0f, 1.95f, -2.3f);
            var spots = new List<PeopleShowcase.Spot>();
            for (int i = 0; i < styles.Length; i++)
            {
                int row = i / 6, col = i % 6;
                var look = HumanLook.Random(300007UL + (ulong)i * 7919UL);
                look.Hair = styles[i]; look.Hat = HatKind.None; look.Glasses = GlassesKind.None; look.Beard = BeardStyle.None;
                look.Frame = i >= 8 ? 1 : 0; look.Height = 1f; look.Age = 30f;
                look.HairColour = new Color(0.36f, 0.22f, 0.12f);
                var pos = Plaza + new Vector3((col - 2.5f) * 0.4f + (row == 0 ? 0.2f : 0f), row == 0 ? 0.42f : 0f, row == 0 ? 0.6f : 0f);
                spots.Add(new PeopleShowcase.Spot { Look = look, Position = pos, Yaw = 155f, Motion = HumanMotion.Stand, LookAt = eye + new Vector3(-0.6f, -0.1f, 0f) });
            }
            HumanView.CardsOnlyPreview = cardsOnly;
            try { PeopleShowcase.Group(root, spots, 30, 1f / 30f, GroundAt); }
            finally { HumanView.CardsOnlyPreview = false; }
            return (eye, Plaza + new Vector3(0.1f, 1.85f, 0.3f), 38f);
        }

        /// <summary>Round 5: beards (short, full, goatee, moustache, stubble) and card brows up close.</summary>
        static (Vector3, Vector3, float) Beards(Transform root)
        {
            var beards = new[] { BeardStyle.Short, BeardStyle.Full, BeardStyle.Goatee, BeardStyle.Moustache, BeardStyle.Stubble };
            var eye = Plaza + new Vector3(0f, 1.68f, -1.9f);
            var spots = new List<PeopleShowcase.Spot>();
            for (int i = 0; i < beards.Length; i++)
            {
                var look = HumanLook.Random(51203UL + (ulong)i * 104729UL);
                look.Frame = 0; look.Beard = beards[i]; look.Hat = HatKind.None; look.Glasses = GlassesKind.None; look.Height = 1f; look.Age = 34f;
                look.Hair = i % 2 == 0 ? HairStyle.Crop : HairStyle.Fade;
                look.HairColour = i == 2 ? new Color(0.45f, 0.3f, 0.16f) : i == 4 ? new Color(0.25f, 0.15f, 0.08f) : new Color(0.08f, 0.06f, 0.05f);
                look.SkinTone = new[] { 7, 2, 4, 8, 3 }[i];
                var pos = Plaza + new Vector3((i - 2f) * 0.38f, 0f, Mathf.Abs(i - 2f) * 0.12f);
                spots.Add(new PeopleShowcase.Spot { Look = look, Position = pos, Yaw = 180f + (i - 2f) * 10f, Motion = HumanMotion.Stand, LookAt = eye });
            }
            PeopleShowcase.Group(root, spots, 30, 1f / 30f, GroundAt);
            return (eye, Plaza + new Vector3(0f, 1.6f, 0.2f), 30f);
        }

        /// <summary>A close portrait of the player's face: skin, eyes, lashes, brows, hair.</summary>
        static (Vector3, Vector3, float) Portrait(Transform root)
        {
            var pos = Plaza;
            var eye = pos + new Vector3(-0.05f, 1.66f, -1.05f);
            var other = HumanLook.Random(424247);
            other.Frame = 1; other.Hat = HatKind.None; other.Glasses = GlassesKind.None; other.Beard = BeardStyle.None;
            other.Hair = HairStyle.Long; other.SkinTone = 2; other.Age = 29f; other.Height = 1f; other.Lipstick = new Color(0.62f, 0.25f, 0.28f, 1f);
            var spots = new List<PeopleShowcase.Spot>
            {
                new PeopleShowcase.Spot { Look = HumanLook.Player(), Position = pos + new Vector3(0.2f, 0f, 0f), Yaw = 192f, Motion = HumanMotion.Stand, LookAt = eye },
                new PeopleShowcase.Spot { Look = other, Position = pos + new Vector3(-0.24f, 0f, 0.05f), Yaw = 164f, Motion = HumanMotion.Stand, LookAt = eye },
            };
            PeopleShowcase.Group(root, spots, 60, 1f / 30f, GroundAt);
            return (eye, pos + new Vector3(-0.02f, 1.6f, 0f), 24f);
        }

        /// <summary>Shoes, hems and hands up close: sneakers (leather, knit, canvas), boots, dress shoes, heels; watches and bags.</summary>
        static (Vector3, Vector3, float) Shoes(Transform root)
        {
            var kinds = new[] { ShoeKind.Sneaker, ShoeKind.Sneaker, ShoeKind.Boot, ShoeKind.Dress, ShoeKind.Heel, ShoeKind.Sneaker };
            var spots = new List<PeopleShowcase.Spot>();
            for (int i = 0; i < kinds.Length; i++)
            {
                var look = HumanLook.Random(60601UL + (ulong)i * 3571UL);
                look.Shoes = kinds[i];
                look.Persona = i;                         // sneaker variants: leather, knit, canvas
                look.Watch = i % 2 == 0 ? 1 : 2;
                look.Bag = i == 1 ? 1 : i == 4 ? 2 : 0;
                if (kinds[i] == ShoeKind.Heel) { look.Frame = 1; look.Top = TopKind.Dress; }
                if (kinds[i] == ShoeKind.Boot) { look.ShoeColour = new Color(0.36f, 0.22f, 0.12f); look.SoleColour = new Color(0.1f, 0.08f, 0.07f); }
                if (kinds[i] == ShoeKind.Dress) { look.ShoeColour = new Color(0.08f, 0.06f, 0.05f); look.Bottom = BottomKind.Trousers; }
                if (i == 0) { look.ShoeColour = new Color(0.95f, 0.95f, 0.94f); look.ShoeAccent = new Color(0.15f, 0.3f, 0.6f); }
                if (i == 1) { look.ShoeColour = new Color(0.2f, 0.22f, 0.25f); look.SoleColour = new Color(0.94f, 0.93f, 0.9f); }
                if (i == 5) { look.ShoeColour = new Color(0.7f, 0.15f, 0.12f); look.SoleColour = new Color(0.95f, 0.94f, 0.9f); }
                spots.Add(new PeopleShowcase.Spot
                {
                    Look = look, Position = Plaza + new Vector3(-1.5f + i * 0.6f, 0f, (i % 2) * 0.25f),
                    Yaw = 20f - i * 3f, Motion = i == 3 ? HumanMotion.Walk : HumanMotion.Stand, Speed = i == 3 ? 1.3f : 0f,
                });
            }
            PeopleShowcase.Group(root, spots, 45, 1f / 30f, GroundAt);
            var at = Plaza + new Vector3(0f, 0.45f, 0.1f);
            return (at + new Vector3(0.5f, 0.55f, 2.4f), at, 50f);
        }

        /// <summary>People standing about: phone, arms folded, pockets, talking pair, hip-shot, plus walkers.</summary>
        static (Vector3, Vector3, float) Idles(Transform root)
        {
            var cam = Plaza + new Vector3(1.8f, 1.55f, 5.2f);
            var acts = new[] { IdleActivity.Phone, IdleActivity.ArmsFolded, IdleActivity.Talking, IdleActivity.Talking, IdleActivity.HandsInPockets, IdleActivity.Leaning };
            var yaws = new[] { 10f, -20f, 80f, -60f, 20f, -10f };
            var spots = new List<PeopleShowcase.Spot>();
            for (int i = 0; i < acts.Length; i++)
            {
                var pos = Plaza + new Vector3(-2.4f + i * 0.95f + (i == 3 ? -0.15f : 0f), 0f, (i % 2) * -0.5f);
                spots.Add(new PeopleShowcase.Spot
                {
                    Look = HumanLook.Random(31337UL + (ulong)i * 7907UL),
                    Position = pos, Yaw = yaws[i], Motion = HumanMotion.Stand, Idle = acts[i],
                    LookAt = i == 1 || i == 4 ? cam : i == 2 ? Plaza + new Vector3(-2.4f + 3 * 0.95f - 0.15f, 1.6f, -0.5f) : i == 3 ? Plaza + new Vector3(-2.4f + 2 * 0.95f, 1.6f, 0f) : (Vector3?)null,
                });
            }
            PeopleShowcase.Group(root, spots, 70, 1f / 30f, GroundAt);
            return (cam, Plaza + new Vector3(0f, 1.0f, -0.2f), 44f);
        }

        /// <summary>The line-up at night under a street lamp.</summary>
        static (Vector3, Vector3, float) Night(Transform root, Atmosphere sky)
        {
            // The lamp nearest the plaza; people stand just off its pool of light.
            var lamp = Plaza + new Vector3(0f, 6.6f, 0f);
            float best = float.MaxValue;
            foreach (var l in sky.Lamps)
            {
                float d = (new Vector2(l.x, l.z) - new Vector2(Plaza.x, Plaza.z)).sqrMagnitude;
                if (d < best) { best = d; lamp = l; }
            }
            var c = new Vector3(lamp.x, 0f, lamp.z);
            var spots = new List<PeopleShowcase.Spot>();
            for (int i = 0; i < 4; i++)
            {
                spots.Add(new PeopleShowcase.Spot
                {
                    Look = PeopleShowcase.LookFor(i == 0 ? 0UL : 880001UL + (ulong)i * 6151UL),
                    Position = c + new Vector3(-1.3f + i * 0.9f, 0f, 0.4f + (i % 2) * 0.5f),
                    Yaw = -10f + i * 8f, Motion = HumanMotion.Stand,
                    Idle = new[] { IdleActivity.None, IdleActivity.Phone, IdleActivity.ArmsFolded, IdleActivity.HandsInPockets }[i],
                });
            }
            PeopleShowcase.Group(root, spots, 45, 1f / 30f, GroundAt);
            var at = c + new Vector3(0f, 1.2f, 0.6f);
            return (at + new Vector3(0.8f, 0.35f, 3.9f), at, 46f);
        }

        // Kept for reference: the old line-up framing.
        static (Vector3, Vector3, float) LineUp(Transform root)
        {
            var row = PeopleShowcase.Line(root, 8, 5);
            foreach (var g in row) g.transform.position += new Vector3(30f, CityBuilder.Kerb, 106f);
            return (new Vector3(34.2f, 1.35f, 112.5f), new Vector3(34.2f, 1.0f, 106f), 45f);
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
                var v = new VehicleView(names[i], colours[i % colours.Length], root);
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

        /// <summary>The night street in the rain: soaked asphalt and puddles, overcast, streaks in front of the lens.</summary>
        static (Vector3, Vector3, float) RainNight(Transform root, Atmosphere sky)
        {
            var shot = Street(root);
            var weather = new WeatherView(root, CityBuilder.Last, sky);
            weather.PlaceForShot(shot.Item1, shot.Item2);
            sky.SetHour(22.5f);
            return shot;
        }

        /// <summary>Three cars from clean to battered: dents at the corners, a door hit, cracked lamps.</summary>
        static (Vector3, Vector3, float) Damage(Transform root)
        {
            var colours = new[] { new Color(0.55f, 0.04f, 0.08f), new Color(0.1f, 0.25f, 0.6f), new Color(0.85f, 0.86f, 0.88f) };
            var names = new[] { "kestrel", "meridian", "razor" };
            float x = 26f;
            for (int i = 0; i < 3; i++)
            {
                var v = new VehicleView(names[i], colours[i % colours.Length], root);
                var dmg = new DamageState();
                var b = v.Model.Bounds;
                float half = b.extents.z;
                if (i >= 1)
                {
                    var front = v.SurfacePoint(new Vector3(-0.5f, 0, 1f));
                    dmg.AddImpact(front.x, front.y, front.z, 0.8f, half);
                    var side = v.SurfacePoint(new Vector3(1f, 0, 0.1f));
                    dmg.AddImpact(side.x, side.y, side.z, 0.6f, half);
                }
                if (i == 2)
                {
                    var rear = v.SurfacePoint(new Vector3(0.6f, 0, -1f));
                    dmg.AddImpact(rear.x, rear.y, rear.z, 1f, half);
                    var nose = v.SurfacePoint(new Vector3(0.4f, 0, 1f));
                    dmg.AddImpact(nose.x, nose.y, nose.z, 1f, half);
                    dmg.Hull = 4;
                }
                v.ShowDamage(dmg);
                v.Pose(new Vector3(x + b.size.x / 2f, 0, 121f), 25f, 0, 0, false, false, 0);
                x += 5.2f;
            }
            return (new Vector3(32f, 2.4f, 113.5f), new Vector3(31.5f, 0.6f, 121f), 46f);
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
                var builder = new CityBuilder(District.PortAurora, root);
                builder.Build();
                var sky = new Atmosphere(root, builder.NightGlow, builder.LampPositions);
                sky.SetHour(shot.Hour);
                var groundWas = HumanView.GroundHeight;
                HumanView.GroundHeight = GroundAt;
                var (eye, at, fov) = shot.Build(root, sky);
                var cam = new ChaseCamera(root).Cam;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                cam.fieldOfView = fov;
                if (shot.Name.StartsWith("people") || shot.Name.StartsWith("anim") || shot.Name.StartsWith("veh")) cam.nearClipPlane = 0.05f;
                if (shot.Name.StartsWith("world") || shot.Name == "aerial") { cam.farClipPlane = 3000f; sky.ViewDistance = 3000f; sky.SetHour(shot.Hour); }
                if (shot.FarClip > 0) { cam.farClipPlane = shot.FarClip; cam.nearClipPlane = Mathf.Max(cam.nearClipPlane, shot.FarClip / 20000f); sky.ViewDistance = shot.FarClip; sky.SetHour(shot.Hour); }
                sky.UpdateLamps(eye);
                sky.ProbeForShot(eye);
                // Round 5: what this view costs (estimated draws and triangles; see RenderStats).
                Debug.Log($"[NG Perf] shot {shot.Name}: {RenderStats.Estimate(cam)}");
                if (shot.Frames > 0)
                {
                    var sheet = AnimSequences.Sheet(shot, cam, sky);
                    HumanView.GroundHeight = groundWas;
                    return sheet;
                }
                HumanView.GroundHeight = groundWas;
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
