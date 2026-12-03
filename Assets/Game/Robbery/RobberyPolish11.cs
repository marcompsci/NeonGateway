using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 11 robbery polish (phase 13). A crew member being held up now reacts with their body like anyone else (hands
    /// up, cowering, bolting, squaring up) - the combat pose asks <see cref="RobberySlotPose11"/> first. A smashed car
    /// window throws glass (a pooled shower of shards plus glints settling on the road; two particle meshes, one draw
    /// each) and leaves the driver's window broken on that car's view (a pooled cracked-glass panel that goes when the
    /// car or its view does). The locked-doors stand-off now ends on its own (Carjack: the light changes after 8-12 s
    /// and the driver pulls away). No allocation per frame; the panels and particles are made once.
    /// </summary>
    public sealed partial class Bootstrap
    {
        FxParticles glassShards, glassGlints;
        Material brokenGlassMat;

        struct BrokenWindow
        {
            public GameObject Panel;
            public VehicleView View;
            public int Vehicle, CarId;
            public bool Live;
        }

        readonly BrokenWindow[] brokenWindows = new BrokenWindow[4];
        /// <summary>Windows smashed so far, and the panels showing now (smoke, notes).</summary>
        public int WindowsSmashed { get; private set; }
        public int BrokenWindowsShown { get { int n = 0; foreach (var b in brokenWindows) if (b.Live && b.Panel != null && b.Panel.activeInHierarchy) n++; return n; } }
        public int GlassAlive => (glassShards != null ? glassShards.Alive : 0) + (glassGlints != null ? glassGlints.Alive : 0);
        /// <summary>The crew member held up is posed by the robbery (hands up etc.) this frame.</summary>
        public HumanMotion CrewHoldMotion { get; private set; } = HumanMotion.Stand;
        public int CrewHoldPoses { get; private set; }
        /// <summary>Frames a held-up crew member spent with their hands up, and broken-window panels put on cars.</summary>
        public int CrewSurrenders { get; private set; }
        public int BrokenWindowsMade { get; private set; }

        // ------------------------------------------------------------ crew members' bodies (CombatFeatures.PoseHostiles asks)

        /// <summary>The held-up crew member's motion and look (true: the robbery has them; the combat pose uses these).
        /// Their own weapon stays down unless they're squaring up to fight.</summary>
        bool RobberySlotPose11(int slot, HumanView view, WeaponProps props, ref HumanMotion motion, ref Vector3 target)
        {
            if (HoldUp10 == null || holdSlot != slot || slot < 0 || view == null || !(HoldUp10.Active || holdSlot >= 0)) return false;
            if (slot >= Fight.Count || Fight.H[slot].IsDown) return false;
            var me = City.Foot.Position;
            bool aimedAt = Drawn && (Aiming || (holdSpot - me).Length < 6 * Units.PointsPerMetre);
            bool fighting = HoldUp10.Phase == HoldPhase.Fighting || HoldUp10.Phase == HoldPhase.Brandishing;
            switch (HoldUp10.Phase)
            {
                case HoldPhase.Bolting: motion = HumanMotion.Run; break;
                case HoldPhase.Fighting: motion = HoldUp10.Swing >= 0f ? HumanMotion.Punch : holdSpeed > 0.4f ? HumanMotion.Run : HumanMotion.Stand; break;
                case HoldPhase.Brandishing: motion = HumanMotion.Stand; break;
                case HoldPhase.Screaming: motion = aimedAt ? HumanMotion.Cower : HumanMotion.Stand; break;
                case HoldPhase.Aftermath: motion = holdSpeed > 0.4f ? HumanMotion.Run : HumanMotion.Stand; break;
                default: motion = aimedAt ? HumanMotion.Surrender : HumanMotion.Stand; break;
            }
            if (!fighting && props != null)
            {
                // Hands up means the gun goes away: no weapon in the hand that's raised.
                props.Set(null, false, Attachment.None);
                var g = view.Animator.Gun;
                g.Weapon = null; g.Weight = 0f; g.Ads = 0f;
                view.Animator.Gun = g;
            }
            target = player.DrawnPosition + Vector3.up * 1.6f;
            view.Talk(Speech.SpeakingKey(VictimKey));
            CrewHoldMotion = motion;
            CrewHoldPoses++;
            if (motion == HumanMotion.Surrender) CrewSurrenders++;
            return true;
        }

        // ------------------------------------------------------------ the smashed window

        void InitGlass11()
        {
            if (glassShards != null) return;
            glassShards = new FxParticles(world, "GlassShards11", 96, Mats.Fx("fx.glass11", new Color(0.86f, 0.95f, 1f, 0.95f), Textures.Streak(), 7), 9.8f, 0.5f, true);
            glassGlints = new FxParticles(world, "GlassGlints11", 64, Mats.Fx("fx.glint11", new Color(0.9f, 0.97f, 1f, 0.9f), Textures.SoftDot(), 7), 0f, 6f, false);
            brokenGlassMat = Mats.Fx("glass11.broken", Color.white, BrokenGlassTexture(), 2);
        }

        /// <summary>The driver's window of car `vi` just went: glass everywhere and the window stays broken.</summary>
        void SmashWindow11(int vi)
        {
            if (vi < 0 || vi >= City.Vehicles.Count) return;
            InitGlass11();
            WindowsSmashed++;
            var view = CarView(vi);
            var car = City.Vehicles[vi];
            Vector3 at, outward;
            if (view != null)
            {
                var b = view.Model.Bounds;
                float side = view.DoorSide;
                var local = new Vector3(b.center.x + side * (b.extents.x + 0.01f), view.Seat.y + 0.8f, view.Seat.z + 0.1f);
                at = view.BodyTransform.TransformPoint(local);
                outward = view.BodyTransform.TransformDirection(new Vector3(side, 0f, 0f)).normalized;
                ShowBrokenWindow(vi, car.Id, view, local);
            }
            else
            {
                at = Units.ToWorld(car.State.Position, 1.2f);
                outward = (player.DrawnPosition - at).normalized;
            }
            // The shower: most of it falls into the car, a spray out at the player.
            var rng = crowdRng;
            for (int i = 0; i < 46; i++)
            {
                float outish = rng.F() < 0.35f ? 1f : -0.6f;
                var v = outward * (outish * (0.6f + rng.F() * 2.2f)) + Vector3.up * (0.3f + rng.F() * 1.8f)
                        + new Vector3(rng.F() - 0.5f, 0f, rng.F() - 0.5f) * 1.6f;
                var p = at + new Vector3(rng.F() - 0.5f, rng.F() - 0.5f, rng.F() - 0.5f) * 0.4f;
                glassShards.Emit(p, v, 0.35f + rng.F() * 0.35f, 0.035f + rng.F() * 0.03f, 0.02f, new Color(0.86f, 0.95f, 1f, 0.95f));
            }
            // Bits on the road by the door that catch the light for a while.
            float ground = at.y - 1.05f;
            for (int i = 0; i < 24; i++)
            {
                var p = at + outward * (0.2f + rng.F() * 0.9f) + new Vector3(rng.F() - 0.5f, 0f, rng.F() - 0.5f) * 1.1f;
                p.y = ground + 0.03f;
                glassGlints.Emit(p, Vector3.zero, 5f + rng.F() * 4f, 0.06f + rng.F() * 0.05f, 0.05f, new Color(0.9f, 0.97f, 1f, 0.55f + rng.F() * 0.4f));
            }
            crowdRng = rng;
        }

        void ShowBrokenWindow(int vi, int carId, VehicleView view, Vector3 local)
        {
            int slot = -1;
            for (int i = 0; i < brokenWindows.Length; i++) if (brokenWindows[i].Live && brokenWindows[i].Vehicle == vi) { slot = i; break; }
            for (int i = 0; i < brokenWindows.Length && slot < 0; i++) if (!brokenWindows[i].Live) slot = i;
            if (slot < 0) { slot = 0; HideBrokenWindow(0); }
            ref var w = ref brokenWindows[slot];
            if (w.Panel == null)
            {
                w.Panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.Destroy(w.Panel.GetComponent<Collider>());
                w.Panel.name = "BrokenWindow11";
                var r = w.Panel.GetComponent<Renderer>();
                r.sharedMaterial = brokenGlassMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            w.Panel.transform.SetParent(view.BodyTransform, false);
            w.Panel.transform.localPosition = local;
            w.Panel.transform.localRotation = Quaternion.Euler(0f, 90f * view.DoorSide, 0f);
            w.Panel.transform.localScale = new Vector3(0.78f, 0.42f, 1f);
            w.Panel.SetActive(true);
            w.View = view; w.Vehicle = vi; w.CarId = carId; w.Live = true;
            BrokenWindowsMade++;
        }

        void HideBrokenWindow(int i)
        {
            ref var w = ref brokenWindows[i];
            if (w.Panel != null)
            {
                w.Panel.SetActive(false);
                w.Panel.transform.SetParent(world, false);
            }
            w.Live = false; w.View = null; w.Vehicle = -1;
        }

        /// <summary>After the views: particles, and broken windows follow their car (gone with it or its view).</summary>
        void GlassLate11(float realDt)
        {
            if (glassShards == null) return;
            var cam = Camera != null ? Camera.Cam : null;
            if (cam != null) { glassShards.Tick(realDt, cam); glassGlints.Tick(realDt, cam); }
            for (int i = 0; i < brokenWindows.Length; i++)
            {
                ref var w = ref brokenWindows[i];
                if (!w.Live) continue;
                bool gone = w.Panel == null || w.View == null || w.View.Root == null || w.Vehicle < 0 || w.Vehicle >= City.Vehicles.Count
                            || City.Vehicles[w.Vehicle].Id != w.CarId || City.Vehicles[w.Vehicle].Retired || !ReferenceEquals(CarView(w.Vehicle), w.View);
                if (gone) { if (w.Panel == null) w.Live = false; else HideBrokenWindow(i); }
            }
        }

        void ResetGlass11()
        {
            glassShards?.Clear(); glassGlints?.Clear();
            for (int i = 0; i < brokenWindows.Length; i++) if (brokenWindows[i].Live) HideBrokenWindow(i);
        }

        /// <summary>A cracked side window: a dark hole in the middle with jagged edges and white cracks running out.</summary>
        static Texture2D BrokenGlassTexture()
        {
            const int W = 128, H = 72;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "glass11.broken", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[W * H];
            var rng = NpcRng.Of(1111, 7);
            const int Rays = 13;
            var ang = new float[Rays];
            for (int k = 0; k < Rays; k++) ang[k] = (k + rng.F() * 0.7f) / Rays * Mathf.PI * 2f;
            float cx = W * 0.42f, cy = H * 0.55f;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x - cx) / (W * 0.5f), dy = (y - cy) / (H * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx);
                    // The hole: irregular, dark (the inside of the car), a little see-through.
                    float hole = 0.34f + 0.08f * Mathf.Sin(a * 5f + 1.3f) + 0.05f * Mathf.Sin(a * 11f);
                    Color32 c = new Color32(0, 0, 0, 0);
                    if (r < hole) c = new Color32(8, 10, 16, 150);
                    else
                    {
                        // Glass left in the frame: faint, with cracks running out from the hole and a ring around it.
                        byte crack = 0;
                        for (int k = 0; k < Rays; k++)
                        {
                            float da = Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, ang[k] * Mathf.Rad2Deg + 9f * Mathf.Sin(r * 9f + k)));
                            float w = Mathf.Lerp(3.2f, 0.9f, Mathf.Clamp01(r));
                            if (da < w) crack = (byte)Mathf.Max(crack, 235 * (1f - da / w));
                        }
                        float ring = Mathf.Abs(r - hole - 0.12f - 0.03f * Mathf.Sin(a * 7f));
                        if (ring < 0.025f) crack = (byte)Mathf.Max(crack, 200 * (1f - ring / 0.025f));
                        if (r - hole < 0.03f) crack = 255;
                        c = crack > 0 ? new Color32(235, 245, 255, crack) : new Color32(150, 180, 200, 28);
                    }
                    // Fade at the frame so the panel edge doesn't show as a box.
                    float ex = Mathf.Min(x, W - 1 - x) / 4f, ey = Mathf.Min(y, H - 1 - y) / 4f;
                    float edge = Mathf.Clamp01(Mathf.Min(ex, ey));
                    c.a = (byte)(c.a * edge);
                    px[y * W + x] = c;
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }
    }
}
