using System;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 6 (phase 27): the instant replay's memory. A ring buffer of the last 12 seconds at 30 samples a second:
    /// per sample, up to `Tracks` transforms (the player, the player's car, the nearest cars and patrols), each with a
    /// key saying whose it is. Everything is preallocated; recording and reading allocate nothing.
    /// Round 7: people's tracks also hold their pose state (motion, speed, yaw) so playback re-poses them through
    /// HumanView.Pose (walking, running, sitting at the wheel) instead of sliding a frozen body.
    /// </summary>
    public sealed class ReplayBuffer
    {
        public const float Seconds = 12f, Rate = 30f;
        public const int Frames = (int)(Seconds * Rate) + 2, Tracks = 20;
        /// <summary>Street cars besides the player's own (the rest of the tracks: the player, their car, patrols, people).</summary>
        public const int CarSlots = 11, PeopleSlots = 5;

        readonly Vector3[] pos = new Vector3[Frames * Tracks];
        readonly Quaternion[] rot = new Quaternion[Frames * Tracks];
        readonly int[] key = new int[Frames * Tracks];
        readonly sbyte[] motion = new sbyte[Frames * Tracks];       // -1: not a person
        readonly float[] speed = new float[Frames * Tracks];
        readonly float[] yaw = new float[Frames * Tracks];
        readonly float[] time = new float[Frames];
        int head = -1, count, writing = -1, put;
        float clock;

        /// <summary>Seconds held right now.</summary>
        public float Length => count < 2 ? 0f : time[head] - time[Oldest];
        public int Count => count;
        int Oldest => (head - count + 1 + Frames) % Frames;
        public float Clock => clock;

        public void Clear() { head = -1; count = 0; writing = -1; clock = 0; }

        /// <summary>Starts a sample at the recording clock + dt. Returns false when it isn't time for one yet.</summary>
        public bool Begin(float dt, ref float since)
        {
            clock += dt;
            since += dt;
            if (since < 1f / Rate && count > 0) return false;
            since = 0;
            writing = (head + 1) % Frames;
            time[writing] = clock;
            put = 0;
            int b = writing * Tracks;
            for (int i = 0; i < Tracks; i++) key[b + i] = -1;
            return true;
        }

        public void Put(int k, Vector3 p, Quaternion r)
        {
            if (writing < 0 || put >= Tracks) return;
            int at = writing * Tracks + put++;
            key[at] = k; pos[at] = p; rot[at] = r; motion[at] = -1;
        }

        /// <summary>A person: their sim position, Tilt (as the rotation) and the pose inputs.</summary>
        public void PutPerson(int k, Vector3 p, Quaternion tilt, HumanMotion m, float spd, float yawDeg)
        {
            if (writing < 0 || put >= Tracks) return;
            int at = writing * Tracks + put++;
            key[at] = k; pos[at] = p; rot[at] = tilt; motion[at] = (sbyte)m; speed[at] = spd; yaw[at] = yawDeg;
        }

        /// <summary>Pose state of a person track at the blend of frames a and b (false if the track isn't a person).
        /// Motion is the nearer sample's; speed and yaw are blended.</summary>
        public bool Person(int a, int b, float blend, int track, out HumanMotion m, out float spd, out float yawDeg)
        {
            int ia = a * Tracks + track;
            m = HumanMotion.Stand; spd = 0f; yawDeg = 0f;
            if (key[ia] < 0 || motion[ia] < 0) return false;
            m = (HumanMotion)motion[ia]; spd = speed[ia]; yawDeg = yaw[ia];
            int bb = b * Tracks;
            for (int i = 0; i < Tracks; i++)
            {
                int ib = bb + i;
                if (key[ib] != key[ia] || motion[ib] < 0) continue;
                spd = Mathf.Lerp(spd, speed[ib], blend);
                yawDeg = Mathf.LerpAngle(yawDeg, yaw[ib], blend);
                if (blend >= 0.5f) m = (HumanMotion)motion[ib];
                break;
            }
            return true;
        }

        /// <summary>The key of the car track in frame `frame` that sits where track key `mineKey` is (the car the player was
        /// in), within [carMin, carMax); -1 if none.</summary>
        public int CarAt(int frame, int mineKey, int carMin, int carMax)
        {
            int b = frame * Tracks;
            int mi = -1;
            for (int i = 0; i < Tracks; i++) if (key[b + i] == mineKey) { mi = b + i; break; }
            if (mi < 0) return -1;
            for (int i = 0; i < Tracks; i++)
            {
                int k = key[b + i];
                if (k >= carMin && k < carMax && (pos[b + i] - pos[mi]).sqrMagnitude < 1e-6f) return k;
            }
            return -1;
        }

        public void End()
        {
            if (writing < 0) return;
            head = writing;
            writing = -1;
            if (count < Frames) count++;
        }

        /// <summary>The two samples around replay time `t` (0 = the oldest held) and the blend between them.</summary>
        public void Find(float t, out int a, out int b, out float blend)
        {
            int o = Oldest;
            float t0 = time[o] + Mathf.Clamp(t, 0, Length);
            a = o; b = o; blend = 0;
            for (int i = 0; i < count - 1; i++)
            {
                int f = (o + i) % Frames, g = (f + 1) % Frames;
                if (time[g] >= t0)
                {
                    a = f; b = g;
                    float span = time[g] - time[f];
                    blend = span > 1e-5f ? Mathf.Clamp01((t0 - time[f]) / span) : 0;
                    return;
                }
            }
            a = b = head < 0 ? 0 : head;
        }

        public int KeyAt(int frame, int track) => key[frame * Tracks + track];

        /// <summary>Track `track`'s pose at the blend of frames a and b (b's track of the same key, or a's alone).</summary>
        public bool Pose(int a, int b, float blend, int track, out int k, out Vector3 p, out Quaternion r)
        {
            int ia = a * Tracks + track;
            k = key[ia];
            p = pos[ia]; r = rot[ia];
            if (k < 0) return false;
            int bb = b * Tracks;
            for (int i = 0; i < Tracks; i++)
            {
                if (key[bb + i] != k) continue;
                p = Vector3.LerpUnclamped(p, pos[bb + i], blend);
                r = Quaternion.SlerpUnclamped(r, rot[bb + i], blend);
                break;
            }
            return true;
        }

        /// <summary>Where track key `k` is at replay time `t` (false if it isn't held then).</summary>
        public bool PoseOf(int k, float t, out Vector3 p, out Quaternion r)
        {
            Find(t, out int a, out int b, out float blend);
            for (int i = 0; i < Tracks; i++)
                if (key[a * Tracks + i] == k) return Pose(a, b, blend, i, out _, out p, out r);
            p = Vector3.zero; r = Quaternion.identity;
            return false;
        }
    }

    /// <summary>
    /// The instant replay screen (from the pause menu): plays the buffer back with three camera angles (chase,
    /// trackside, helicopter), slow motion (1×, ½×, ¼×), restart, a quick snapshot into the Gallery and full photo mode
    /// on the held frame. The game poses the scene from the buffer each frame while it's open.
    /// </summary>
    public sealed class ReplayPanel
    {
        public static readonly string[] Angles = { "CHASE", "TRACKSIDE", "HELICOPTER" };
        public static readonly float[] Speeds = { 1f, 0.5f, 0.25f };

        public readonly Fader Fader;
        public event Action Done, Snap, PhotoMode;
        readonly NeonButton angleButton, speedButton, playButton;
        readonly Image bar;
        readonly Text message, clockText;
        float messageTime;
        int clockShown = -1;

        public int Angle { get; private set; }
        public int Speed { get; private set; }
        public bool Playing { get; private set; } = true;
        /// <summary>Replay time (seconds from the oldest sample).</summary>
        public float T;
        public float Length;
        public bool IsOpen => Fader.Shown;

        public ReplayPanel(RectTransform parent)
        {
            var root = Ui.Rect("Replay", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -40));
            var title = Ui.Label(root, "INSTANT REPLAY", 40, Ui.Magenta, TextAnchor.UpperLeft);
            Ui.Place(title.rectTransform, new Vector2(0, 1), new Vector2(30, -20), new Vector2(600, 56));
            title.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
            clockText = Ui.Label(root, "", 26, Ui.Cream, TextAnchor.UpperRight);
            Ui.Place(clockText.rectTransform, new Vector2(1, 1), new Vector2(-30, -26), new Vector2(400, 40));
            clockText.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
            message = Ui.Label(root, "", 26, Ui.Gold, TextAnchor.UpperCenter);
            Ui.Place(message.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(900, 40));

            var panel = Ui.Panel(root, "Bar", Ui.Ink, Ui.Magenta);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(1240, 150));
            var track = Ui.Panel(panel.rectTransform, "Progress", new Color(1, 1, 1, 0.1f), null, false);
            track.rectTransform.anchorMin = new Vector2(0, 1); track.rectTransform.anchorMax = new Vector2(1, 1);
            track.rectTransform.pivot = new Vector2(0.5f, 1);
            track.rectTransform.sizeDelta = new Vector2(-40, 12);
            track.rectTransform.anchoredPosition = new Vector2(0, -14);
            var fill = Ui.Rect("Fill", track.rectTransform);
            Ui.Stretch(fill);
            bar = fill.gameObject.AddComponent<Image>();
            bar.sprite = Ui.Rounded; bar.type = Image.Type.Filled; bar.fillMethod = Image.FillMethod.Horizontal; bar.color = Ui.Magenta;
            var row = Ui.Rect("Buttons", panel.rectTransform);
            Ui.Stretch(row, 20, 20, 40, 16);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 12; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            playButton = new NeonButton(row, "PAUSE", Ui.Teal, TogglePlay, 22);
            new NeonButton(row, "RESTART", Ui.Teal, () => { T = 0; Playing = true; playButton.SetLabel("PAUSE"); }, 22);
            angleButton = new NeonButton(row, "CAM: CHASE", Ui.Gold, () => SetAngle((Angle + 1) % Angles.Length), 22);
            speedButton = new NeonButton(row, "SPEED: 1x", Ui.Violet, () => SetSpeed((Speed + 1) % Speeds.Length), 22);
            new NeonButton(row, "SNAP", Ui.Sunset, () => Snap?.Invoke(), 22);
            new NeonButton(row, "PHOTO MODE", Ui.Sunset, () => PhotoMode?.Invoke(), 22);
            new NeonButton(row, "DONE", Ui.Magenta, () => Done?.Invoke(), 22);
        }

        public void Open(float length)
        {
            Length = length;
            T = 0;
            Playing = true;
            playButton.SetLabel("PAUSE");
            message.text = "";
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
        }

        public void Close() => Fader.Show(false);

        void TogglePlay()
        {
            Playing = !Playing;
            if (Playing && T >= Length - 0.01f) T = 0;
            playButton.SetLabel(Playing ? "PAUSE" : "PLAY");
        }

        public void SetAngle(int a) { Angle = a; angleButton.SetLabel("CAM: " + Angles[a]); }
        public void SetSpeed(int s) { Speed = s; speedButton.SetLabel(s == 0 ? "SPEED: 1x" : s == 1 ? "SPEED: 1/2x" : "SPEED: 1/4x"); }
        public void Hold() { Playing = false; playButton.SetLabel("PLAY"); }
        public void Say(string s) { message.text = s; messageTime = 2.5f; }

        /// <summary>Advances replay time (real seconds × the slow-motion speed). Loops back to the start after a beat.</summary>
        public void Tick(float dt)
        {
            Fader.Tick(dt);
            if (!Fader.Visible) return;
            if (messageTime > 0) { messageTime -= dt; if (messageTime <= 0) message.text = ""; }
            if (Fader.Shown && Playing)
            {
                T += dt * Speeds[Speed];
                if (T > Length + 0.6f) T = 0;
            }
            bar.fillAmount = Length > 0 ? Mathf.Clamp01(T / Length) : 0;
            // Only when the tenths change (no string every frame).
            int left = Mathf.RoundToInt(Mathf.Max(0, Length - T) * 10f) * 4 + Speed;
            if (left != clockShown)
            {
                clockShown = left;
                clockText.text = $"-{left / 4 / 10f:0.0} s  ·  {(Speed == 0 ? "1x" : Speed == 1 ? "1/2x" : "1/4x")}";
            }
        }

        public void ScriptDone() => Done?.Invoke();
        public void ScriptSnap() => Snap?.Invoke();
    }
}
