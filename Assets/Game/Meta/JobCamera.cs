using System;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Short camera moves at a job's start (a sweep from high in front of the car round to the chase view) and
    /// finish (a slow orbit round the player). The street waits while one plays; a tap anywhere skips it. With
    /// reduced motion the camera doesn't fly: a still wide shot, then a cut.
    /// </summary>
    public sealed class JobCamera
    {
        public enum Kind { Intro, Outro }
        public bool Active { get; private set; }
        public Kind Current { get; private set; }
        public int Played { get; private set; }
        float t, duration, startFov;
        Vector3 focus;
        float yaw;
        bool still;
        Action done;
        readonly RectTransform overlay;
        readonly Text caption;

        public JobCamera(RectTransform parent)
        {
            overlay = Ui.Rect("JobCamera", parent);
            Ui.Stretch(overlay, -400, -400, -400, -400);
            var hit = overlay.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            var b = overlay.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(Skip);
            // Letterbox bars.
            for (int i = 0; i < 2; i++)
            {
                var bar = Ui.Rect("Bar", overlay);
                bar.anchorMin = new Vector2(0, i == 0 ? 0 : 1); bar.anchorMax = new Vector2(1, i == 0 ? 0 : 1);
                bar.pivot = new Vector2(0.5f, i == 0 ? 0 : 1);
                bar.sizeDelta = new Vector2(0, 470);
                bar.anchoredPosition = Vector2.zero;
                var bi = bar.gameObject.AddComponent<Image>();
                bi.color = new Color(0, 0, 0, 0.85f); bi.raycastTarget = false;
            }
            caption = Ui.Label(overlay, "", 30, Ui.Cream, TextAnchor.LowerCenter);
            caption.rectTransform.anchorMin = new Vector2(0.5f, 0); caption.rectTransform.anchorMax = new Vector2(0.5f, 0);
            caption.rectTransform.pivot = new Vector2(0.5f, 0);
            caption.rectTransform.sizeDelta = new Vector2(1200, 60);
            caption.rectTransform.anchoredPosition = new Vector2(0, 430);
            overlay.gameObject.SetActive(false);
        }

        public void Intro(Vector3 focus, float yaw, string title, bool reducedMotion, Action onDone) => Begin(Kind.Intro, focus, yaw, title, reducedMotion, onDone);
        public void Outro(Vector3 focus, float yaw, string title, bool reducedMotion, Action onDone) => Begin(Kind.Outro, focus, yaw, title, reducedMotion, onDone);

        void Begin(Kind kind, Vector3 focus, float yaw, string title, bool reducedMotion, Action onDone)
        {
            if (Active) Finish();
            Current = kind;
            this.focus = focus;
            this.yaw = yaw;
            still = reducedMotion;
            duration = reducedMotion ? 1.2f : kind == Kind.Intro ? 2.4f : 2.6f;
            t = 0;
            done = onDone;
            Active = true;
            Played++;
            caption.text = $"{title}\n<size=20><color=#FFFFFF88>TAP TO SKIP</color></size>";
            overlay.SetAsLastSibling();
            overlay.gameObject.SetActive(true);
        }

        /// <summary>Stops without running the "done" step (leaving for the title).</summary>
        public void Cancel()
        {
            if (!Active) return;
            done = null;
            Finish();
        }

        public void Skip()
        {
            if (!Active) return;
            Ui.Clicked?.Invoke();
            Finish();
        }

        void Finish()
        {
            Active = false;
            overlay.gameObject.SetActive(false);
            var d = done;
            done = null;
            d?.Invoke();
        }

        /// <summary>Drives the camera while a move plays. True when it has the camera this frame.</summary>
        public bool Tick(float dt, Camera cam)
        {
            if (!Active) return false;
            if (t == 0) startFov = cam.fieldOfView;
            t += dt;
            float u = Mathf.Clamp01(t / duration);
            float e = u * u * (3 - 2 * u);
            var rot = Quaternion.Euler(0, yaw, 0);
            Vector3 eye, look = focus + Vector3.up * 1.1f;
            float fov;
            if (Current == Kind.Intro)
            {
                var from = focus + rot * new Vector3(4f, 7.5f, 13f);
                var to = focus + rot * new Vector3(0f, 2.6f, -7.5f);
                eye = still ? focus + rot * new Vector3(5f, 5f, 11f) : Vector3.Lerp(from, to, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 2f;
                fov = still ? 50f : Mathf.Lerp(46f, 58f, e);
            }
            else
            {
                float a = (yaw + 140f + (still ? 0f : e * 70f)) * Mathf.Deg2Rad;
                eye = focus + new Vector3(Mathf.Sin(a) * 8f, 3.2f - (still ? 0 : e * 1.2f), Mathf.Cos(a) * 8f);
                fov = 44f;
            }
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
            cam.fieldOfView = fov;
            if (u >= 1f) { cam.fieldOfView = startFov; Finish(); }
            return true;
        }
    }
}
