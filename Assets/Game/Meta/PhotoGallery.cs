using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Photo mode's gallery: PNGs in the app's own data folder (Application.persistentDataPath/Photos). Nothing is
    /// written to the Photos library, so the app asks for no photo permission; the phone's Gallery app shows,
    /// enlarges and deletes them. `FolderOverride` lets the Editor smoke test use a scratch folder.
    /// </summary>
    public static class PhotoGallery
    {
        public static string FolderOverride;
        /// <summary>Round 7: called just before the photo camera renders into its target (photo stickers lay themselves
        /// out for the target's size, so they're in the saved picture exactly where they were on screen).</summary>
        public static Action BeforeRender;
        public const int MaxPhotos = 60;
        public const int Width = 1920, Height = 1080;

        public static string Folder => FolderOverride ?? Path.Combine(Application.persistentDataPath, "Photos");
        static string ThumbFolder => Path.Combine(Folder, "thumbs");
        static string ThumbOf(string photo) => Path.Combine(ThumbFolder, Path.GetFileName(photo));

        /// <summary>Newest first.</summary>
        public static List<string> List()
        {
            var list = new List<string>();
            try
            {
                if (!Directory.Exists(Folder)) return list;
                list.AddRange(Directory.GetFiles(Folder, "photo_*.png"));
                list.Sort((a, b) => string.CompareOrdinal(b, a));
            }
            catch (Exception e) { Debug.LogWarning("[NG Photo] list failed: " + e.Message); }
            return list;
        }

        /// <summary>Renders `cam` (no HUD: the overlay canvases aren't drawn into a camera target) and saves it.
        /// Returns the file path, or null when it couldn't be saved (full gallery or a disk error).</summary>
        public static string Capture(Camera cam)
        {
            var existing = List();
            if (existing.Count >= MaxPhotos) return null;
            float aspect = cam.pixelHeight > 0 ? (float)cam.pixelWidth / cam.pixelHeight : 16f / 9f;
            int h = Height, w = Mathf.Clamp(Mathf.RoundToInt(h * aspect), 960, 2560);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var old = cam.targetTexture;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture prev = null;
            try
            {
                cam.targetTexture = rt;
                BeforeRender?.Invoke();
                cam.Render();
                prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new UnityEngine.Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                Directory.CreateDirectory(Folder);
                var name = $"photo_{DateTime.Now:yyyyMMdd_HHmmss}_{existing.Count:00}.png";
                var path = Path.Combine(Folder, name);
                for (int i = 1; File.Exists(path); i++) path = Path.Combine(Folder, $"photo_{DateTime.Now:yyyyMMdd_HHmmss}_{existing.Count:00}_{i}.png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                // A small copy for the Gallery grid (so it never holds sixteen full-size photos in memory).
                int tw = 320, th = Mathf.RoundToInt(320f * h / w);
                var small = RenderTexture.GetTemporary(tw, th, 0, RenderTextureFormat.ARGB32);
                var thumb = new Texture2D(tw, th, TextureFormat.RGB24, false);
                try
                {
                    Graphics.Blit(rt, small);
                    RenderTexture.active = small;
                    thumb.ReadPixels(new UnityEngine.Rect(0, 0, tw, th), 0, 0);
                    thumb.Apply();
                    RenderTexture.active = prev;
                    Directory.CreateDirectory(ThumbFolder);
                    File.WriteAllBytes(ThumbOf(path), thumb.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.ReleaseTemporary(small);
                    Kill(thumb);
                }
                return path;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[NG Photo] capture failed: " + e.Message);
                return null;
            }
            finally
            {
                cam.targetTexture = old;
                RenderTexture.ReleaseTemporary(rt);
                Kill(tex);
            }
        }

        /// <summary>Only files inside the gallery folder can be deleted.</summary>
        public static bool Delete(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                var full = Path.GetFullPath(path);
                if (!full.StartsWith(Path.GetFullPath(Folder), StringComparison.Ordinal)) return false;
                File.Delete(full);
                var thumb = ThumbOf(full);
                if (File.Exists(thumb)) File.Delete(thumb);
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[NG Photo] delete failed: " + e.Message); return false; }
        }

        /// <summary>The small copy for the grid (falls back to the photo itself). The caller destroys the texture.</summary>
        public static Texture2D LoadThumb(string path)
        {
            var thumb = ThumbOf(path);
            return Load(File.Exists(thumb) ? thumb : path);
        }

        /// <summary>Loads a photo for the Gallery app (the caller destroys the texture).</summary>
        public static Texture2D Load(string path)
        {
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = Path.GetFileName(path) };
                if (tex.LoadImage(File.ReadAllBytes(path), true)) return tex;
                Kill(tex);
            }
            catch (Exception e) { Debug.LogWarning("[NG Photo] load failed: " + e.Message); }
            return null;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
