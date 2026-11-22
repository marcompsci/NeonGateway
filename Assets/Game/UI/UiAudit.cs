#if UNITY_EDITOR
// Editor-only layout audit (NGBuild.Smoke); never ships in the player.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// Round 7 (Editor check only): the UI layout audit. On a booted game it opens every screen in turn - the HUD, the
    /// phone's home grid and every app, pause, settings, results, the life-sim sheets and prompt, and the loading
    /// screen - and renders each at three iPhone sizes with their safe areas simulated (2556x1179 and 2796x1290 with
    /// the 59 pt side insets and 21 pt home-indicator inset of the Dynamic Island phones in landscape, 1334x750 with
    /// none), tiled into contact sheets (Logs/shots/ui_WxH_k.png). Alongside it measures every visible label and
    /// button and writes Logs/check/ui_audit.txt: text below the readable size, text cut off or spilling out of its
    /// box, buttons outside the safe area or the screen, and buttons overlapping each other.
    /// </summary>
    public static class UiAudit
    {
        public struct Res { public int W, H; public float Left, Right, Bottom, Top; public float MinTextPx; }

        public static readonly Res[] Sizes =
        {
            new Res { W = 2556, H = 1179, Left = 177, Right = 177, Bottom = 63, MinTextPx = 30 },   // 6.1" Pro class, 3x
            new Res { W = 2796, H = 1290, Left = 177, Right = 177, Bottom = 63, MinTextPx = 30 },   // 6.7" Pro Max class, 3x
            new Res { W = 1334, H = 750, MinTextPx = 20 },                                          // 4.7" SE class, 2x
        };

        const int ThumbW = 960, Cols = 2, Rows = 3;

        sealed class Capture { public string Name; public Texture2D[] Thumbs = new Texture2D[Sizes.Length]; }

        /// <summary>Runs the audit (Editor, no play mode). Returns the number of findings.</summary>
        public static int Run(Bootstrap game, float dt, string shots, string reportPath)
        {
            var caps = new List<Capture>();
            var report = new StringBuilder();
            int findings = 0;
            var cam = game.Camera.Cam;
            void Ticks(int n) { for (int i = 0; i < n; i++) game.Tick(dt); }
            void Shoot(string name)
            {
                var c = new Capture { Name = name };
                for (int r = 0; r < Sizes.Length; r++) c.Thumbs[r] = Render(cam, Sizes[r], name, report, ref findings);
                caps.Add(c);
            }
            void Step(string name, Action open, Action close, int ticks = 15)
            {
                try { open(); Ticks(ticks); Shoot(name); }
                catch (Exception e) { report.AppendLine($"[{name}] could not open: {e.GetType().Name}: {e.Message}"); findings++; Debug.LogWarning($"[NG UiAudit] {name}: {e}"); }
                finally { try { close?.Invoke(); Ticks(12); } catch (Exception e) { Debug.LogWarning($"[NG UiAudit] closing {name}: {e.Message}"); } }
            }

            game.ClosePause();
            game.Phone.Close();
            game.Results.Close();
            game.LifeUi?.CloseSheet();
            Ticks(20);
            game.Hud.SetVisible(true);
            game.Controls.SetVisible(true);
            Step("hud", () => { }, null);
            Step("life_prompt", () => game.LifeUi.ShowPrompt("SHOP · LOOM & LANTERN"), () => game.LifeUi.ShowPrompt(null), 2);
            foreach (PhoneUI.App app in Enum.GetValues(typeof(PhoneUI.App)))
                Step("phone_" + app.ToString().ToLowerInvariant(), () => game.OpenPhone(app), () => game.Phone.Close());
            Step("pause", game.OpenPause, null);
            Step("settings", game.OpenSettings, () => { game.Settings.Close(); game.ClosePause(); });
            var job = game.Missions.LastReport;
            if (job != null) Step("results", () => game.Results.Open(job), () => game.Results.Close(), 60);
            else report.AppendLine("[results] no finished job in this run: not rendered");
            var life = game.LifeUi;
            Step("life_food", () => life.OpenFood(0), life.CloseSheet);
            Step("life_gym", life.OpenGym, life.CloseSheet);
            Step("life_court", life.OpenCourt, life.CloseSheet);
            Step("life_fishing", life.OpenFishing, life.CloseSheet);
            if (game.Session.Progress.Garage.Count > 0) Step("life_meet", () => life.OpenMeet(0), life.CloseSheet);
            Step("life_home", () => life.OpenRoom(InteriorKind.Home), life.CloseSheet);
            Step("life_store", () => life.OpenRoom(InteriorKind.ClothingStore), life.CloseSheet);
            Step("life_barber", () => life.OpenRoom(InteriorKind.BarberShop), life.CloseSheet);
            LoadingScreen loading = null;
            Step("loading", () => { loading = new LoadingScreen(game.transform); loading.Step(0.6f, "Filling the streets"); for (int i = 0; i < 6; i++) loading.Tick(0.1f); },
                 () => loading?.Destroy(), 0);

            // Contact sheets, six screens a sheet.
            int perSheet = Cols * Rows;
            for (int r = 0; r < Sizes.Length; r++)
            {
                var s = Sizes[r];
                int th = Mathf.RoundToInt(ThumbW * (float)s.H / s.W);
                for (int k = 0; k * perSheet < caps.Count; k++)
                {
                    var sheet = new Texture2D(ThumbW * Cols, th * Rows, TextureFormat.RGB24, false);
                    var px = new Color32[sheet.width * sheet.height];
                    for (int i = 0; i < px.Length; i++) px[i] = new Color32(20, 18, 30, 255);
                    sheet.SetPixels32(px);
                    for (int j = 0; j < perSheet && k * perSheet + j < caps.Count; j++)
                    {
                        var t = caps[k * perSheet + j].Thumbs[r];
                        if (t == null) continue;
                        int col = j % Cols, row = j / Cols;
                        sheet.SetPixels(col * ThumbW, (Rows - 1 - row) * th, t.width, t.height, t.GetPixels());
                    }
                    sheet.Apply();
                    File.WriteAllBytes(Path.Combine(shots, $"ui_{s.W}x{s.H}_{k + 1}.png"), sheet.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(sheet);
                }
            }
            foreach (var c in caps) foreach (var t in c.Thumbs) if (t != null) UnityEngine.Object.DestroyImmediate(t);
            var head = $"UI layout audit: {caps.Count} screens x {Sizes.Length} sizes, {findings} findings\n" +
                       "screens (sheet order, 6 a sheet, left to right): " + string.Join(", ", caps.ConvertAll(c => c.Name)) + "\n\n";
            try { File.WriteAllText(reportPath, head + report); } catch (Exception e) { Debug.LogWarning("[NG UiAudit] report: " + e.Message); }
            Debug.Log($"[NG UiAudit] {caps.Count} screens at {Sizes.Length} sizes, {findings} findings (ui_audit.txt)");
            return findings;
        }

        /// <summary>Renders the game camera with every screen-space canvas drawn by it at size `s` (safe area simulated),
        /// checks the layout, and returns a thumbnail.</summary>
        static Texture2D Render(Camera cam, Res s, string name, StringBuilder report, ref int findings)
        {
            var canvases = new List<Canvas>();
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) canvases.Add(c);
            // A tag in the corner naming the screen and size (its own canvas, on top).
            var tagGo = new GameObject("AuditTag");
            var tagCanvas = tagGo.AddComponent<Canvas>();
            tagCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            tagCanvas.sortingOrder = 32000;
            var tag = Ui.Label(tagGo.transform, $"{name}  {s.W}x{s.H}", 22, Color.white, TextAnchor.UpperLeft);
            tag.fontSize = Mathf.RoundToInt(s.H / 30f);
            tag.rectTransform.anchorMin = new Vector2(0, 1); tag.rectTransform.anchorMax = new Vector2(0, 1); tag.rectTransform.pivot = new Vector2(0, 1);
            tag.rectTransform.anchoredPosition = new Vector2(8, -6); tag.rectTransform.sizeDelta = new Vector2(s.W, s.H / 20f);
            tag.gameObject.AddComponent<Outline>().effectColor = Color.black;
            canvases.Add(tagCanvas);

            var rt = new RenderTexture(s.W, s.H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            var oldTarget = cam.targetTexture;
            cam.targetTexture = rt;
            var safes = UnityEngine.Object.FindObjectsByType<SafeArea>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            try
            {
                foreach (var c in canvases)
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = cam.nearClipPlane + 0.02f + (32000 - c.sortingOrder) * 1e-6f;
                    var sc = c.GetComponent<CanvasScaler>();
                    if (sc != null && sc.enabled) { sc.enabled = false; sc.enabled = true; }
                }
                var safeRect = new Rect(s.Left, s.Bottom, s.W - s.Left - s.Right, s.H - s.Bottom - s.Top);
                foreach (var sa in safes)
                {
                    var r = (RectTransform)sa.transform;
                    r.anchorMin = new Vector2(safeRect.xMin / s.W, safeRect.yMin / s.H);
                    r.anchorMax = new Vector2(safeRect.xMax / s.W, safeRect.yMax / s.H);
                    r.offsetMin = r.offsetMax = Vector2.zero;
                }
                Canvas.ForceUpdateCanvases();
                Check(cam, canvases, s, safeRect, name, report, ref findings);
                foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) smr.forceMatrixRecalculationPerRender = true;
                cam.Render();
                cam.Render();
                var thumbH = Mathf.RoundToInt(ThumbW * (float)s.H / s.W);
                var small = RenderTexture.GetTemporary(ThumbW, thumbH, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(rt, small);
                RenderTexture.active = small;
                var tex = new Texture2D(ThumbW, thumbH, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, ThumbW, thumbH), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                RenderTexture.ReleaseTemporary(small);
                return tex;
            }
            finally
            {
                cam.targetTexture = oldTarget;
                foreach (var c in canvases)
                {
                    if (c == null) continue;
                    c.renderMode = RenderMode.ScreenSpaceOverlay;
                    var sc = c.GetComponent<CanvasScaler>();
                    if (sc != null && sc.enabled) { sc.enabled = false; sc.enabled = true; }
                }
                foreach (var sa in safes)
                {
                    if (sa == null) continue;
                    var r = (RectTransform)sa.transform;
                    r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                }
                UnityEngine.Object.DestroyImmediate(tagGo);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        static float Alpha(Component c)
        {
            float a = 1f;
            foreach (var g in c.GetComponentsInParent<CanvasGroup>()) { a *= g.alpha; if (g.ignoreParentGroups) break; }
            return a;
        }

        static readonly Vector3[] corners = new Vector3[4];

        static Rect ScreenRect(RectTransform r, Camera cam)
        {
            r.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                var p = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
                min = Vector2.Min(min, p); max = Vector2.Max(max, p);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static bool Clipped(RectTransform r)
        {
            // Inside a scroll view / mask: what's outside its viewport is meant to be hidden.
            return r.GetComponentInParent<RectMask2D>() != null || r.GetComponentInParent<Mask>() != null;
        }

        static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (var p = t.parent; p != null && p.parent != null; p = p.parent) sb.Insert(0, p.name + "/");
            return sb.ToString();
        }

        static void Check(Camera cam, List<Canvas> canvases, Res s, Rect safe, string name, StringBuilder report, ref int findings)
        {
            var screen = new Rect(0, 0, s.W, s.H);
            var seen = new HashSet<string>();
            var buttons = new List<(Rect r, string path)>();
            int found = 0;
            void Note(string what) { if (seen.Add(what)) { report.Append($"[{name} {s.W}x{s.H}] ").AppendLine(what); found++; } }
            foreach (var c in canvases)
            {
                if (c.name == "AuditTag") continue;
                foreach (var t in c.GetComponentsInChildren<Text>(false))
                {
                    if (!t.isActiveAndEnabled || t.color.a < 0.1f || string.IsNullOrEmpty(t.text) || Alpha(t) < 0.1f) continue;
                    var rr = ScreenRect(t.rectTransform, cam);
                    if (rr.width < 1 || rr.height < 1) continue;
                    bool masked = Clipped(t.rectTransform);
                    if (masked && !rr.Overlaps(screen)) continue;
                    string label = t.text.Length > 28 ? t.text.Substring(0, 28) + "..." : t.text;
                    label = label.Replace("\n", " ");
                    // Rendered glyph size in screen pixels (best-fit labels report the size they shrank to, already in pixels).
                    float px = t.resizeTextForBestFit && t.cachedTextGenerator.fontSizeUsedForBestFit > 0 ? t.cachedTextGenerator.fontSizeUsedForBestFit : t.fontSize * c.scaleFactor;
                    if (px < s.MinTextPx) Note($"tiny text {px:0} px (< {s.MinTextPx:0}): \"{label}\" ({PathOf(t.transform)})");
                    var size = t.rectTransform.rect.size;
                    var settings = t.GetGenerationSettings(new Vector2(t.horizontalOverflow == HorizontalWrapMode.Wrap ? size.x : 0f, 0f));
                    float prefH = t.cachedTextGeneratorForLayout.GetPreferredHeight(t.text, settings) / t.pixelsPerUnit;
                    float prefW = t.cachedTextGeneratorForLayout.GetPreferredWidth(t.text, settings) / t.pixelsPerUnit;
                    if (!t.resizeTextForBestFit)
                    {
                        if (t.verticalOverflow == VerticalWrapMode.Truncate && prefH > size.y + 2f) Note($"text cut off ({prefH:0}/{size.y:0} high): \"{label}\" ({PathOf(t.transform)})");
                        else if (t.verticalOverflow == VerticalWrapMode.Overflow && prefH > size.y * 1.35f + 6f && !masked) Note($"text spills out of its box ({prefH:0}/{size.y:0} high): \"{label}\" ({PathOf(t.transform)})");
                        if (t.horizontalOverflow == HorizontalWrapMode.Overflow && prefW > size.x + 6f && !masked) Note($"text wider than its box ({prefW:0}/{size.x:0}): \"{label}\" ({PathOf(t.transform)})");
                    }
                    if (!masked && (rr.xMin < -1 || rr.yMin < -1 || rr.xMax > s.W + 1 || rr.yMax > s.H + 1)) Note($"text off screen: \"{label}\" ({PathOf(t.transform)})");
                }
                foreach (var b in c.GetComponentsInChildren<Selectable>(false))
                {
                    if (!b.isActiveAndEnabled || !b.interactable || Alpha(b) < 0.1f || b is Scrollbar) continue;
                    var rtb = (RectTransform)b.transform;
                    var rr = ScreenRect(rtb, cam);
                    if (rr.width < 2 || rr.height < 2) continue;
                    bool masked = Clipped(rtb);
                    if (masked && !rr.Overlaps(screen)) continue;
                    var path = PathOf(b.transform);
                    if (!masked && (rr.xMin < safe.xMin - 2 || rr.xMax > safe.xMax + 2 || rr.yMin < safe.yMin - 2 || rr.yMax > safe.yMax + 2))
                        Note($"button outside the safe area: {path}");
                    // Tap size: Apple's 44 pt is ~11% of the landscape screen height; flag under ~30 pt (7.5%).
                    float minTap = s.H * 0.075f;
                    if (rr.height < minTap && rr.width < minTap * 3f) Note($"small tap target {rr.width:0}x{rr.height:0} px: {path}");
                    buttons.Add((rr, path));
                }
            }
            for (int i = 0; i < buttons.Count; i++)
                for (int j = i + 1; j < buttons.Count; j++)
                {
                    var a = buttons[i].r; var b = buttons[j].r;
                    if (!a.Overlaps(b)) continue;
                    // nested (a toggle inside a row button) or fully contained: not an overlap of two separate controls
                    if (buttons[i].path.StartsWith(buttons[j].path + "/") || buttons[j].path.StartsWith(buttons[i].path + "/")) continue;
                    float ox = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), oy = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                    if (ox > 4 && oy > 4) Note($"buttons overlap ({ox:0}x{oy:0} px): {buttons[i].path}  <>  {buttons[j].path}");
                }
            if (found == 0) report.AppendLine($"[{name} {s.W}x{s.H}] clean");
            findings += found;
        }
    }
}
#endif
