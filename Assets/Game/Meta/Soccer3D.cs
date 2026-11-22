using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phase 9): the beach-pitch games in 3D. The rules stay in NeonCore (Shootout / Juggle decide every kick and
    /// touch); this plays them: a real ball (a stitched-panel sphere on a ballistic arc with spin and a little curve,
    /// bouncing on the sand), a goalkeeper (a HumanView) who sets himself on the line and dives toward where he guessed
    /// (StreetSoccer.KeeperDive: the side the sim chose), reaching for the ball with the near hand, a net that bulges and
    /// ripples where the ball hits it, and the player as the shooter (run-up, plant, the right foot swung through the
    /// ball). The camera stands behind the shooter; the pitch sheet becomes a see-through overlay with the aim and power.
    /// Used by the game (Bootstrap.OpenPitch .. HustleSheetClosed) and by the preview shots (Round8Shots).
    /// </summary>
    public sealed class Soccer3D
    {
        public const float BallRadius = 0.11f;
        const float G = 9.81f;

        public readonly GameObject Root;
        readonly Transform ball;
        readonly HumanView shooter, keeper;
        readonly GoalNet net;
        readonly Vector3 goal, spot;          // goal-line centre (feet on the sand) and the penalty spot
        readonly Vector3 toGoal, across;      // unit: spot -> goal; the shooter's right (= aim +x)
        readonly float half, height;

        public Vector3 GoalCentre => goal;
        public Vector3 Spot => spot;
        public HumanView Keeper => keeper;
        public Vector3 BallPosition => ball.position;
        public bool BallInNet { get; private set; }
        public int NetHits { get; private set; }
        public int Dives { get; private set; }
        /// <summary>How far the keeper has moved off his line's centre (m), for the smoke test.</summary>
        public float KeeperOffset => Vector3.Dot(keeperNow - goal, across);
        public KickResult? Playing => playing;

        // The shot being played.
        KickResult? playing;
        float t = -1f, flight, runUp = 0.5f;
        Vector3 target, v0, ballPos, ballVel, spinAxis;
        float spinRate, curve;
        int dive;
        bool past, hitNet;
        Vector3 keeperAt, keeperReach, keeperNow;
        float keeperYaw;
        // Keepie-uppie.
        bool juggling;
        float touchT = -1f, lastHeight;

        public Soccer3D(Transform parent, HumanView shooter, HumanView keeper, GoalNet net, Vector3 goalCentre, Vector3 penaltySpot)
        {
            this.shooter = shooter;
            this.keeper = keeper;
            this.net = net;
            goal = goalCentre; spot = penaltySpot;
            var d = spot - goal; d.y = 0f;
            toGoal = -d.normalized;
            across = Vector3.Cross(Vector3.up, toGoal).normalized;     // the shooter's right
            half = (float)Round7Places.GoalWidthMetres * 0.5f;
            height = (float)Round7Places.GoalHeightMetres;
            Root = new GameObject("Soccer3D");
            Root.transform.SetParent(parent, false);
            ball = new GameObject("Ball").transform;
            ball.SetParent(Root.transform, false);
            ball.gameObject.AddComponent<MeshFilter>().sharedMesh = BallMesh();
            var mr = ball.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.PlainCity();
            keeperAt = goal + toGoal * -0.35f;
            keeperYaw = Mathf.Atan2(-toGoal.x, -toGoal.z) * Mathf.Rad2Deg;
            keeperNow = keeperAt;
            ResetBall();
        }

        public void Destroy()
        {
            if (Application.isPlaying) Object.Destroy(Root); else Object.DestroyImmediate(Root);
        }

        void ResetBall()
        {
            ballPos = spot + Vector3.up * BallRadius;
            ballVel = Vector3.zero;
            ball.SetPositionAndRotation(ballPos, Quaternion.identity);
            BallInNet = false;
        }

        /// <summary>Ready for the next kick: the ball back on the spot, the keeper up on his line.</summary>
        public void Ready()
        {
            playing = null; t = -1f; juggling = false;
            ResetBall();
        }

        /// <summary>Plays a kick the sim has decided: the shooter's aim (`aimX` -1 left post .. +1 right post, `aimY` 0 ground
        /// .. 1 the bar, as Shootout.Aim), its power, where the keeper dived (-1, 0, +1 in the same frame) and the result.</summary>
        public void Shoot(KickResult result, double aimX, double aimY, double power, int keeperDive)
        {
            juggling = false;
            playing = result;
            dive = keeperDive;
            Dives += keeperDive != 0 ? 1 : 0;
            t = 0f; past = false; hitNet = false; BallInNet = false;
            ResetBall();
            float x = Mathf.Clamp((float)aimX, -1.2f, 1.2f), y = Mathf.Clamp((float)aimY, 0f, 1.2f);
            float pw = Mathf.Clamp01((float)power);
            // Where it crosses the line, for what the sim decided.
            switch (result)
            {
                case KickResult.Goal: x = Mathf.Clamp(x, -0.88f, 0.88f); y = Mathf.Clamp(y, 0.08f, 0.86f); break;
                case KickResult.Post: x = Mathf.Abs(x) >= y && Mathf.Abs(x) > 0.3f ? Mathf.Sign(x == 0 ? 1 : x) * 1.0f : Mathf.Clamp(x, -0.9f, 0.9f); if (Mathf.Abs(x) < 0.99f) y = 1.0f; break;
                case KickResult.Wide: x = Mathf.Sign(x == 0 ? 1 : x) * Mathf.Max(1.14f, Mathf.Abs(x) + 0.1f); y = Mathf.Clamp(y, 0.1f, 0.8f); break;
                case KickResult.Over: y = Mathf.Max(1.18f, y + 0.15f); x = Mathf.Clamp(x, -1f, 1f); break;
                case KickResult.Saved: x = Mathf.Clamp(x, dive * 0.6f - 0.4f, dive * 0.6f + 0.4f); y = Mathf.Clamp(y, 0.05f, 0.85f); break;
            }
            target = goal + across * (x * half) + Vector3.up * (y * height + (result == KickResult.Post && Mathf.Abs(x) < 0.99f ? 0.06f : 0f));
            float speed = 9f + pw * 19f;
            var start = spot + Vector3.up * BallRadius;
            flight = Mathf.Clamp((target - start).magnitude / speed, 0.22f, 0.9f);
            // A little curve away from the middle on firm shots (sidespin), corrected so it still arrives at the target.
            curve = (x >= 0 ? 1f : -1f) * Mathf.Lerp(0.6f, 3.2f, pw) * (Mathf.Abs(x) > 0.2f ? 1f : 0.3f);
            v0 = (target - start) / flight + Vector3.up * (0.5f * G * flight) - across * (0.5f * curve * flight);
            spinAxis = (Vector3.Cross(Vector3.up, v0).normalized * 0.8f + Vector3.up * (curve > 0 ? -0.6f : 0.6f)).normalized;
            spinRate = v0.magnitude / BallRadius * 0.35f * Mathf.Rad2Deg;
            // The keeper: where his hands go (the ball, if he guessed right, else short of it where he dived).
            var diveAt = goal + across * (dive * 0.6f * half);
            keeperReach = result == KickResult.Saved ? target : Vector3.Lerp(diveAt + Vector3.up * Mathf.Clamp(y * height, 0.4f, 1.6f), target, 0.25f);
        }

        /// <summary>Keepie-uppie: the ball follows the Juggle's height over the shooter's right foot (null = dropped).</summary>
        public void Juggle(Juggle j)
        {
            if (!juggling) { juggling = true; playing = null; t = -1f; }
            if (j == null)
            {
                // Dropped: let it fall where it is and roll away.
                if (touchT > -0.5f || lastHeight > 0f) { lastHeight = 0f; touchT = -1f; ballVel = toGoal * 0.8f + across * 0.4f; }
                return;
            }
            float h = (float)j.Height;
            if (h < lastHeight - 0.5f) { }   // (a new touch resets the arc)
            lastHeight = h;
        }

        /// <summary>A touch (TAP): the foot comes up under the ball.</summary>
        public void Touch() { touchT = 0f; }

        /// <summary>Advances everything by `dt` and poses the shooter, the keeper and the ball. `juggleHeight` is the
        /// current keepie-uppie height (or negative when not juggling).</summary>
        public void Tick(float dt, float juggleHeight = -1f)
        {
            var shooterYaw = Mathf.Atan2(toGoal.x, toGoal.z) * Mathf.Rad2Deg;
            var c = HumanControls.None;
            Vector3 shooterAt = spot - toGoal * 0.55f + across * -0.28f;
            float shooterSpeed = 0f;
            var motion = HumanMotion.Stand;
            var keeperC = HumanControls.None;
            var keeperTilt = Quaternion.identity;
            var keeperPos = keeperAt;
            var keeperMotion = HumanMotion.Stand;

            if (juggling)
            {
                // The ball over the right foot: up and down with the Juggle's arc; the foot flicks on a touch.
                var foot = spot + across * 0.12f + toGoal * 0.18f;
                shooterAt = spot - toGoal * 0.1f;
                if (juggleHeight >= 0f)
                {
                    ballPos = foot + Vector3.up * (0.22f + juggleHeight * 1.25f);
                    ballVel = Vector3.zero;
                    ball.position = ballPos;
                    ball.rotation *= Quaternion.AngleAxis(240f * dt, across);
                }
                else Bounce(dt);
                if (touchT >= 0f)
                {
                    touchT += dt;
                    float u = touchT / 0.28f;
                    c.Leg = 1; c.LegTarget = foot + Vector3.up * (0.1f + 0.28f * Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI)); c.LegWeight = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
                    if (u >= 1f) touchT = -1f;
                }
                keeperC.Hand = -1;
                keeper?.SetIdle(IdleActivity.ArmsFolded);
                keeper?.SetAttention(ball.position);
                shooter?.SetAttention(ball.position);
            }
            else if (playing != null && t >= 0f)
            {
                t += dt;
                // The shooter: a short run-up to the ball, plant the left foot, swing the right through it.
                if (t < runUp)
                {
                    float u = t / runUp;
                    var from = spot - toGoal * 2.6f + across * -0.6f;
                    var to = spot - toGoal * 0.32f + across * -0.26f;
                    shooterAt = Vector3.Lerp(from, to, u);
                    shooterSpeed = 2.6f / runUp * 0.9f;
                    motion = u < 0.85f ? HumanMotion.Run : HumanMotion.Walk;
                }
                else
                {
                    shooterAt = spot - toGoal * 0.32f + across * -0.26f;
                    float k = (t - runUp) / 0.35f;
                    if (k < 1f)
                    {
                        // Backswing, contact, follow-through up toward the target.
                        var contact = spot + Vector3.up * 0.12f - toGoal * 0.05f;
                        var back = spot - toGoal * 0.5f + Vector3.up * 0.35f;
                        var follow = spot + toGoal * 0.55f + Vector3.up * 0.65f;
                        var at = k < 0.35f ? Vector3.Lerp(back, contact, k / 0.35f) : Vector3.Lerp(contact, follow, (k - 0.35f) / 0.65f);
                        c.Leg = 1; c.LegTarget = at; c.LegWeight = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * 0.9f + 0.1f;
                    }
                }
                shooter?.SetAttention(ball.position);
                // The ball.
                float tf = t - runUp - 0.12f;            // contact a beat into the swing
                if (tf < 0f) { ballPos = spot + Vector3.up * BallRadius; }
                else if (tf < flight)
                {
                    var start = spot + Vector3.up * BallRadius;
                    ballPos = start + v0 * tf + Vector3.down * (0.5f * G * tf * tf) + across * (0.5f * curve * tf * tf);
                    ballVel = v0 + Vector3.down * (G * tf) + across * (curve * tf);
                    ball.rotation = Quaternion.AngleAxis(spinRate * dt, spinAxis) * ball.rotation;
                }
                else
                {
                    if (!past)
                    {
                        past = true;
                        ballPos = target;
                        AtTheLine();
                    }
                    Bounce(dt);
                }
                ball.position = ballPos;
                // The keeper: set, then the dive from just before contact.
                float kd = tf + 0.08f;
                if (kd <= 0f)
                {
                    keeperPos = keeperAt;
                    keeperC.Duck = 0f;
                    keeper?.SetAttention(ball.position + Vector3.up * 0.3f);
                }
                else
                {
                    float diveT = Mathf.Max(0.32f, flight + 0.05f);
                    float u = Mathf.Clamp01(kd / diveT);
                    float e = u * u * (3f - 2f * u);
                    float side = dive;
                    // Sideways and up off the ground, then down onto the sand; tipped over toward the side he goes.
                    var lateral = across * (side * Mathf.Min(half * 0.62f, 1.7f) * e);
                    float lift = side != 0 ? Mathf.Sin(Mathf.Clamp01(u * 1.1f) * Mathf.PI) * 0.45f : Mathf.Sin(u * Mathf.PI) * 0.25f;
                    float lie = Mathf.Clamp01((kd - diveT) / 0.5f);
                    keeperPos = keeperAt + lateral + Vector3.up * lift * (1f - lie);
                    // Tilt about his own forward axis: + leans to his left (= the shooter's right, +across).
                    float roll = side * Mathf.Lerp(0f, 72f, Mathf.SmoothStep(0f, 1f, u * 1.2f)) + side * 10f * lie;
                    keeperTilt = Quaternion.Euler(0f, 0f, roll);
                    // The near hand reaches for the ball (both arms up if he stays).
                    keeperC.Hand = side > 0 ? 0 : 1;    // facing the shooter his left hand is on the +across side
                    keeperC.HandTarget = past && playing == KickResult.Saved ? ball.position : keeperReach;
                    keeperC.HandWeight = Mathf.Clamp01(u * 2.2f) * (1f - lie * 0.6f);
                    keeperC.Hold = true;
                    keeper?.SetAttention(ball.position);
                }
                // Done: back to the line, ball back on the spot.
                if (tf > flight + 2.4f) { Ready(); }
            }
            else
            {
                keeper?.SetAttention(ball.position + Vector3.up * 0.3f);
                shooter?.SetAttention(ball.position);
            }
            net?.Tick(dt);
            keeperNow = keeperPos;
            if (shooter != null)
            {
                shooter.Controls = c;
                shooter.Tilt = Quaternion.identity;
                float gy = HumanView.GroundHeight != null ? HumanView.GroundHeight(shooterAt) : shooterAt.y;
                shooterAt.y = gy;
                shooter.Pose(shooterAt, shooterYaw, shooterSpeed, motion, dt);
            }
            if (keeper != null)
            {
                keeper.Controls = keeperC;
                keeper.Tilt = keeperTilt;
                keeper.Pose(keeperPos, keeperYaw, 0f, keeperMotion, dt);
            }
        }

        /// <summary>The ball reaches the goal line: what happens next depends on the result.</summary>
        void AtTheLine()
        {
            var v = ballVel;
            float along = Vector3.Dot(v, toGoal);
            switch (playing)
            {
                case KickResult.Goal:
                    ballVel = v;                      // on into the net
                    break;
                case KickResult.Saved:
                    // Palmed away: back out and wide, losing most of its pace.
                    ballVel = -toGoal * (along * 0.3f) + across * (dive != 0 ? dive * 3.2f : (Vector3.Dot(v, across) >= 0 ? 2f : -2f)) + Vector3.up * 2.2f;
                    break;
                case KickResult.Post:
                    // Off the frame: straight back off a post, down off the bar.
                    ballVel = -toGoal * (along * 0.45f) + across * (-Vector3.Dot(target - goal, across) * 0.8f) + Vector3.up * (target.y > height ? -1.5f : 1.8f);
                    break;
                default:
                    ballVel = v;                      // wide or over: on into the sand behind
                    break;
            }
        }

        /// <summary>Free flight after the line: gravity, the net (a goal), the sand (bounces, rolling friction).</summary>
        void Bounce(float dt)
        {
            if (dt <= 0f) return;
            ballVel += Vector3.down * (G * dt);
            var next = ballPos + ballVel * dt;
            if (playing == KickResult.Goal && !hitNet)
            {
                // The net's back slope: from the crossbar back and down to the ground 1.4 m behind the line.
                float depth = Vector3.Dot(next - goal, toGoal);          // how far behind the line
                float allowed = GoalNet.Depth * (1f - Mathf.Clamp01((next.y - BallRadius) / height));
                if (depth > allowed - BallRadius)
                {
                    hitNet = true;
                    NetHits++;
                    BallInNet = true;
                    net?.Ripple(next, Mathf.Clamp01(ballVel.magnitude / 20f));
                    // The net takes the pace out of it; it drops inside the goal.
                    ballVel = toGoal * 0.4f + Vector3.up * 0.2f + across * (Vector3.Dot(ballVel, across) * 0.1f);
                    next = ballPos + ballVel * dt;
                }
            }
            float floor = spot.y + BallRadius;
            if (next.y < floor)
            {
                next.y = floor;
                if (ballVel.y < -0.6f) ballVel.y = -ballVel.y * 0.42f; else ballVel.y = 0f;
                ballVel.x *= 1f - Mathf.Min(1f, 2.2f * dt * 4f) * 0.25f;
                ballVel.z *= 1f - Mathf.Min(1f, 2.2f * dt * 4f) * 0.25f;
            }
            // Keep it inside the goal once it's in.
            if (BallInNet)
            {
                float depth = Vector3.Dot(next - goal, toGoal);
                if (depth > GoalNet.Depth - BallRadius) next -= toGoal * (depth - (GoalNet.Depth - BallRadius));
                float side = Vector3.Dot(next - goal, across);
                if (Mathf.Abs(side) > half - BallRadius) next -= across * (side - Mathf.Sign(side) * (half - BallRadius));
            }
            var moved = next - ballPos;
            if (moved.sqrMagnitude > 1e-8f)
            {
                var axis = Vector3.Cross(Vector3.up, moved);
                if (axis.sqrMagnitude > 1e-8f) ball.rotation = Quaternion.AngleAxis(moved.magnitude / BallRadius * Mathf.Rad2Deg, axis.normalized) * ball.rotation;
            }
            ballPos = next;
            ball.position = ballPos;
        }

        /// <summary>The view behind the shooter, looking at the goal (a little higher for keepie-uppies).</summary>
        public void CameraPose(out Vector3 eye, out Vector3 at, out float fov)
        {
            if (juggling)
            {
                eye = spot - toGoal * 3.4f + across * 1.6f + Vector3.up * 1.5f;
                at = spot + Vector3.up * 0.85f;
                fov = 50f;
                return;
            }
            eye = spot - toGoal * 4.3f + across * 0.55f + Vector3.up * 1.85f;
            // The goal sits left of centre: the see-through pitch sheet is on the right of the screen.
            at = goal + Vector3.up * 0.95f + toGoal * 0.6f + across * 1.5f;
            fov = 48f;
        }

        static Mesh ballMesh;

        /// <summary>A sphere with the classic look of a ball: flat-shaded faces, white with dark panels round twelve
        /// evenly spread points (vertex colour on the shared plain material).</summary>
        static Mesh BallMesh()
        {
            if (ballMesh != null) return ballMesh;
            const int Lon = 18, Lat = 12;
            float phi = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var centres = new[]
            {
                new Vector3(-1, phi, 0), new Vector3(1, phi, 0), new Vector3(-1, -phi, 0), new Vector3(1, -phi, 0),
                new Vector3(0, -1, phi), new Vector3(0, 1, phi), new Vector3(0, -1, -phi), new Vector3(0, 1, -phi),
                new Vector3(phi, 0, -1), new Vector3(phi, 0, 1), new Vector3(-phi, 0, -1), new Vector3(-phi, 0, 1),
            };
            for (int i = 0; i < centres.Length; i++) centres[i] = centres[i].normalized;
            var verts = new System.Collections.Generic.List<Vector3>();
            var norms = new System.Collections.Generic.List<Vector3>();
            var cols = new System.Collections.Generic.List<Color32>();
            var tris = new System.Collections.Generic.List<int>();
            Vector3 P(int i, int j)
            {
                float th = j / (float)Lat * Mathf.PI, ph = i / (float)Lon * Mathf.PI * 2f;
                return new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
            }
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                var n = (a + b + c).normalized;
                bool dark = false;
                foreach (var cc in centres) if (Vector3.Dot(n, cc) > 0.93f) { dark = true; break; }
                var col = dark ? new Color32(28, 30, 36, 255) : new Color32(246, 246, 240, 255);
                int s = verts.Count;
                verts.Add(a * BallRadius); verts.Add(b * BallRadius); verts.Add(c * BallRadius);
                norms.Add(a); norms.Add(b); norms.Add(c);
                cols.Add(col); cols.Add(col); cols.Add(col);
                // Outward-facing (Unity: clockwise from the front).
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) { tris.Add(s); tris.Add(s + 1); tris.Add(s + 2); }
                else { tris.Add(s); tris.Add(s + 2); tris.Add(s + 1); }
            }
            for (int j = 0; j < Lat; j++)
                for (int i = 0; i < Lon; i++)
                {
                    var a = P(i, j); var b = P(i + 1, j); var c = P(i + 1, j + 1); var d = P(i, j + 1);
                    if (j > 0) Tri(a, b, c);
                    if (j < Lat - 1) Tri(a, c, d);
                }
            ballMesh = new Mesh { name = "ball" };
            ballMesh.SetVertices(verts); ballMesh.SetNormals(norms); ballMesh.SetColors(cols); ballMesh.SetTriangles(tris, 0);
            ballMesh.RecalculateBounds();
            return ballMesh;
        }
    }

    /// <summary>
    /// Round 8: a goal's net as its own mesh (CityRound7Coast builds one per goal on the beach pitch): the back slope from
    /// the crossbar to the ground 1.4 m behind, and the two side panels, drawn with a knotted-mesh texture (see-through,
    /// both faces). Ripple(point) bulges the back slope where the ball hit and sends rings out from there; between hits it
    /// costs nothing (the mesh is only rewritten while a ripple is alive).
    /// </summary>
    public sealed class GoalNet
    {
        public const float Depth = 1.4f;
        const int NU = 14, NV = 7;           // back slope grid: across x up
        public readonly GameObject Go;
        readonly Mesh mesh;
        readonly Vector3[] rest, verts;
        readonly Vector3 normal;             // the back slope's outward normal
        readonly int backCount;
        Vector3 hit;
        float hitT = -1f, strength;

        public int Ripples { get; private set; }
        public bool Rippling => hitT >= 0f;
        /// <summary>The largest displacement right now (m): the smoke test checks the net moved.</summary>
        public float Bulge { get; private set; }

        /// <summary>`mouth`: the goal line's centre on the ground; `dir`: +1 if the goal faces +x (its back is toward -x).</summary>
        public GoalNet(Transform parent, Vector3 mouth, float dir, float width, float height)
        {
            Go = new GameObject("GoalNet");
            Go.transform.SetParent(parent, false);
            float hw = width * 0.5f;
            var back = Vector3.right * (-dir * Depth);
            var v = new System.Collections.Generic.List<Vector3>();
            var uv = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();
            // Back slope grid.
            for (int j = 0; j <= NV; j++)
                for (int i = 0; i <= NU; i++)
                {
                    float u = i / (float)NU, w = j / (float)NV;
                    var top = mouth + new Vector3(0f, height, -hw + u * width);
                    var bot = mouth + back + new Vector3(0f, 0f, -hw + u * width);
                    v.Add(Vector3.Lerp(bot, top, w));
                    uv.Add(new Vector2(u * width / 0.12f, w * Mathf.Sqrt(height * height + Depth * Depth) / 0.12f));
                }
            for (int j = 0; j < NV; j++)
                for (int i = 0; i < NU; i++)
                {
                    int a = j * (NU + 1) + i;
                    tris.Add(a); tris.Add(a + NU + 1); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(a + NU + 1); tris.Add(a + NU + 2);
                }
            backCount = v.Count;
            // Side panels: triangles post-foot, post-top, back-foot.
            foreach (float s in new[] { -1f, 1f })
            {
                int b0 = v.Count;
                var foot = mouth + new Vector3(0f, 0f, s * hw); var top = foot + Vector3.up * height; var bf = foot + back;
                v.Add(foot); v.Add(top); v.Add(bf);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(0f, height / 0.12f)); uv.Add(new Vector2(Depth / 0.12f, 0f));
                tris.Add(b0); tris.Add(b0 + 1); tris.Add(b0 + 2);
            }
            rest = v.ToArray();
            verts = (Vector3[])rest.Clone();
            mesh = new Mesh { name = "goalnet" };
            mesh.MarkDynamic();
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.bounds = new Bounds(mouth + new Vector3(-dir * Depth * 0.5f, height * 0.5f, 0f), new Vector3(Depth + 1f, height + 1f, width + 1f));
            Go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = Go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.Fx("r8.goalnet", new Color(0.97f, 0.97f, 0.95f, 0.9f), NetTexture(), 1);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            normal = Vector3.Cross(new Vector3(0f, 0f, 1f), (Vector3.up * height - back)).normalized;
            if (Vector3.Dot(normal, back) < 0f) normal = -normal;
        }

        static Texture2D netTex;

        /// <summary>A 32 px knotted-mesh cell: thin cord lines, see-through between.</summary>
        public static Texture2D NetTexture()
        {
            if (netTex != null) return netTex;
            const int N = 32;
            var px = new Color32[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    // Diamond mesh: lines along both diagonals.
                    int a = (i + j) % N, b = (i - j + N) % N;
                    float da = Mathf.Min(a, N - a), db = Mathf.Min(b, N - b);
                    float line = Mathf.Max(Mathf.Clamp01(1.6f - da), Mathf.Clamp01(1.6f - db));
                    px[j * N + i] = new Color32(255, 255, 255, (byte)(line * 230f));
                }
            netTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "goal.net", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
            netTex.SetPixels32(px);
            netTex.Apply(true, true);
            return netTex;
        }

        /// <summary>The ball hit the net at `world` with `power` 0..1: a bulge there and rings running out.</summary>
        public void Ripple(Vector3 world, float power)
        {
            hit = world; hitT = 0f; strength = Mathf.Clamp(power, 0.25f, 1f);
            Ripples++;
        }

        public void Tick(float dt)
        {
            if (hitT < 0f || dt <= 0f) return;
            hitT += dt;
            float bulgeMax = 0f;
            for (int i = 0; i < backCount; i++)
            {
                float r = Vector3.Distance(rest[i], hit);
                // Pushed out where the ball went in (eases back), plus rings running out and dying away.
                float push = 0.32f * strength * Mathf.Exp(-r * r / 0.35f) * Mathf.Exp(-hitT * 3.2f) * Mathf.Clamp01(hitT * 18f);
                float ring = 0.07f * strength * Mathf.Sin(hitT * 16f - r * 7f) * Mathf.Exp(-hitT * 2.6f) * Mathf.Exp(-r * 0.6f) * Mathf.Clamp01(hitT * 16f - r * 7f + 1f);
                // The edges are tied to the frame and the ground.
                int col = i % (NU + 1), row = i / (NU + 1);
                float tie = Mathf.Clamp01(Mathf.Min(Mathf.Min(col, NU - col), Mathf.Min(row, NV - row)) / 2f);
                float d = (push + ring) * tie;
                verts[i] = rest[i] + normal * d;
                bulgeMax = Mathf.Max(bulgeMax, Mathf.Abs(d));
            }
            Bulge = bulgeMax;
            mesh.SetVertices(verts);
            if (hitT > 2.5f) { hitT = -1f; Bulge = 0f; mesh.SetVertices(rest); }
        }
    }

    /// <summary>Round 8 (phase 9): the 3D pitch in the game - opened with the pitch sheet, closed with it.</summary>
    public sealed partial class Bootstrap
    {
        public Soccer3D Soccer { get; private set; }
        HumanView soccerKeeper;

        /// <summary>The 3D pitch is up (the camera and the player belong to it).</summary>
        public bool SoccerActive => Soccer != null;

        void BeginSoccer()
        {
            EndSoccer();
            var pts = PitchPointsWorld;
            var look = HumanLook.Random(0x6EE9E7UL);
            look.Top = TopKind.LongSleeve; look.TopColour = new Color(0.18f, 0.85f, 0.35f); look.TopPattern = ClothPattern.Solid; look.TopPrint = 0;
            look.Bottom = BottomKind.Shorts; look.BottomColour = new Color(0.08f, 0.08f, 0.1f); look.Bag = 0; look.Hat = HatKind.None; look.Jacket = false;
            soccerKeeper = humanPool.Get(look);
            soccerKeeper.TrustSpeed = true;
            Soccer = new Soccer3D(world, player, soccerKeeper, cityBuilder?.GoalNetA, pts["goal_a"], pts["penalty_spot"]);
        }

        void EndSoccer()
        {
            if (Soccer == null) return;
            Soccer.Destroy();
            Soccer = null;
            if (soccerKeeper != null)
            {
                soccerKeeper.Tilt = Quaternion.identity;
                soccerKeeper.Controls = HumanControls.None;
                soccerKeeper.SetAttention(null);
                soccerKeeper.SetIdle(IdleActivity.None);
                humanPool.Release(soccerKeeper);
            }
            soccerKeeper = null;
            if (player != null) { player.Controls = HumanControls.None; player.SetAttention(null); }
            Camera.Snap();
        }

        /// <summary>A kick the sim decided: play it in 3D.</summary>
        void SoccerKicked(Shootout s, KickResult r, double power)
        {
            if (Soccer == null || s == null) return;
            Soccer.Shoot(r, s.AimX, s.AimY, power, s.LastDive);
        }

        /// <summary>After the street is drawn: the pitch's people and ball, and the camera behind the shooter.</summary>
        void LateSoccer(float realDt)
        {
            if (Soccer == null) return;
            if (!HustleBusy || State != Mode.Playing) { EndSoccer(); return; }
            var j = CurrentJuggle;
            bool juggle = HustleUi.Showing == HustlePanels.Mode.Juggle;
            if (juggle) Soccer.Juggle(j);
            else if (Soccer.Playing == null && Soccer.BallInNet) Soccer.Ready();
            Soccer.Tick(realDt, juggle && j != null ? (float)j.Height : -1f);
            Soccer.CameraPose(out var eye, out var at, out float fov);
            var cam = Camera.Cam;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
            cam.fieldOfView = fov;
            VehicleView.CameraPosition = eye;
        }
    }
}
