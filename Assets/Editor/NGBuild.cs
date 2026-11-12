using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NeonGateway.EditorTools
{
    /// <summary>
    /// Batch-mode entry points used by Tools/unity_check.command and Tools/ios_build.command.
    ///   Setup()      player settings (same bundle ID and signing profile as the Swift app), URP for
    ///                iPhone, the base materials the game clones at runtime, and the Main scene.
    ///   BuildIOS()   exports the Xcode project to Builds/iOS.
    ///   RenderShots() renders preview PNGs of the city and the cars into Logs/shots.
    /// Each prints "[NG ...] OK" on success so the scripts can tell.
    /// </summary>
    public static class NGBuild
    {
        public const string Bundle = "com.phoronomicstudios.neongetaway";
        public const string Team = "X6LZQ3FS36";
        public const string Profile = "76558bca-ef0f-41f4-a012-af491bf71026";
        public const string Version = "0.18.0";
        const string MainScene = "Assets/Scenes/Main.unity";

        [MenuItem("Neon Getaway/Setup Project")]
        public static void Setup()
        {
            try
            {
                PlayerSettings.companyName = "Phoronomic Studios";
                PlayerSettings.productName = "Neon Getaway";
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, Bundle);
                PlayerSettings.bundleVersion = Version;
                PlayerSettings.iOS.buildNumber = DateTime.UtcNow.ToString("yyMMddHH");
                PlayerSettings.iOS.targetOSVersionString = "17.0";
                PlayerSettings.iOS.appleEnableAutomaticSigning = false;
                PlayerSettings.iOS.appleDeveloperTeamID = Team;
                PlayerSettings.iOS.iOSManualProvisioningProfileID = Profile;
                PlayerSettings.iOS.iOSManualProvisioningProfileType = ProvisioningProfileType.Development;
                // iPhone only, like the Swift app on App Store Connect (adding iPad would need iPad screenshots).
                PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneOnly;
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
                PlayerSettings.allowedAutorotateToLandscapeLeft = true;
                PlayerSettings.allowedAutorotateToLandscapeRight = true;
                PlayerSettings.allowedAutorotateToPortrait = false;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
                PlayerSettings.statusBarHidden = true;
                PlayerSettings.colorSpace = ColorSpace.Linear;
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.iOS, ManagedStrippingLevel.Low);
                PlayerSettings.iOS.requiresPersistentWiFi = false;
                PlayerSettings.iOS.hideHomeButton = true;
                PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.All;
                PlayerSettings.SplashScreen.showUnityLogo = false;
                Application.targetFrameRate = 60;

                // URP: the mobile asset everywhere (the template's PC asset stays for the Editor's Game view).
                var mobile = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
                if (mobile != null)
                {
                    GraphicsSettings.defaultRenderPipeline = mobile;
                    var names = QualitySettings.names;
                    for (int i = 0; i < names.Length; i++)
                    {
                        QualitySettings.SetQualityLevel(i, false);
                        QualitySettings.renderPipeline = mobile;
                    }
                    QualitySettings.SetQualityLevel(names.Length - 1, false);
                    var so = new SerializedObject(mobile);
                    Set(so, "m_SupportsHDR", true);
                    Set(so, "m_MSAA", 4);
                    Set(so, "m_RenderScale", 1f);
                    Set(so, "m_MainLightShadowsSupported", true);
                    Set(so, "m_MainLightShadowmapResolution", 2048);
                    Set(so, "m_ShadowDistance", 70f);
                    Set(so, "m_ShadowCascadeCount", 2);
                    Set(so, "m_SoftShadowsSupported", true);
                    Set(so, "m_AdditionalLightsRenderingMode", 1);
                    Set(so, "m_AdditionalLightsPerObjectLimit", 4);
                    Set(so, "m_RequireOpaqueTexture", false);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                SetIcon();
                DisableEngineDiagnostics();
                MakeMaterials();
                MakeScene();
                AssetDatabase.SaveAssets();
                Debug.Log("[NG Setup] OK");
            }
            catch (Exception e)
            {
                Debug.LogError("[NG Setup] FAILED " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// The original Neon Getaway icon (Assets/Art/AppIcon.png, 1024 px, no alpha) for every iOS
        /// icon slot, including the 1024 px App Store icon (Unity's default icon is not allowed).
        /// </summary>
        static void SetIcon()
        {
            const string path = "Assets/Art/AppIcon.png";
            if (AssetImporter.GetAtPath(path) is TextureImporter imp)
            {
                bool dirty = imp.npotScale != TextureImporterNPOTScale.None || imp.mipmapEnabled || imp.textureCompression != TextureImporterCompression.Uncompressed || imp.alphaSource != TextureImporterAlphaSource.None;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.mipmapEnabled = false;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.alphaSource = TextureImporterAlphaSource.None;
                if (dirty) imp.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) throw new Exception("App icon missing: " + path);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { tex }, IconKind.Any);
            int slots = 0;
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.iOS))
            {
                var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.iOS, kind);
                foreach (var icon in icons) { icon.SetTexture(tex); slots++; }
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.iOS, kind, icons);
            }
            Debug.Log($"[NG Setup] icon set in {slots} iOS slots");
        }

        /// <summary>
        /// No data leaves the device: switch off Unity's engine diagnostics (crash/engine reports to
        /// Unity). Analytics, Ads, IAP, cloud diagnostics and performance reporting are already off.
        /// </summary>
        static void DisableEngineDiagnostics()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/UnityConnectSettings.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            foreach (var name in new[] { "InsightsSettings.m_EngineDiagnosticsEnabled", "InsightsSettings.m_Enabled", "CrashReportingSettings.m_EnableCloudDiagnosticsReporting", "UnityAnalyticsSettings.m_Enabled", "UnityAdsSettings.m_Enabled", "UnityPurchasingSettings.m_Enabled", "PerformanceReportingSettings.m_Enabled" })
            {
                var p = so.FindProperty(name);
                if (p != null) p.boolValue = false;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Set(SerializedObject so, string name, object value)
        {
            var p = so.FindProperty(name);
            if (p == null) return;
            switch (value)
            {
                case bool b: p.boolValue = b; break;
                case int i: p.intValue = i; break;
                case float f: p.floatValue = f; break;
            }
        }

        /// <summary>The base materials the game clones (so the shader variants are in the build).</summary>
        static void MakeMaterials()
        {
            Directory.CreateDirectory("Assets/Resources/Materials");
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            var simple = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (lit == null) throw new Exception("URP Lit shader not found");
            Save(new Material(lit) { name = "NGLit" }, "NGLit");
            var em = new Material(lit) { name = "NGLitEmissive" };
            em.EnableKeyword("_EMISSION");
            em.SetColor("_EmissionColor", Color.white);
            em.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            Save(em, "NGLitEmissive");
            var tr = new Material(lit) { name = "NGLitTransparent" };
            tr.SetFloat("_Surface", 1);
            tr.SetFloat("_Blend", 0);
            tr.SetOverrideTag("RenderType", "Transparent");
            tr.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            tr.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            tr.SetInt("_ZWrite", 0);
            tr.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            tr.renderQueue = (int)RenderQueue.Transparent;
            Save(tr, "NGLitTransparent");
            var tex = new Material(lit) { name = "NGLitMapped" };
            tex.SetTexture("_BaseMap", Texture2D.whiteTexture);
            tex.EnableKeyword("_EMISSION");
            tex.SetTexture("_EmissionMap", Texture2D.whiteTexture);
            Save(tex, "NGLitMapped");
            if (unlit != null) Save(new Material(unlit) { name = "NGUnlit" }, "NGUnlit");
            if (simple != null) Save(new Material(simple) { name = "NGSimple" }, "NGSimple");
            var skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                var sky = new Material(skyShader) { name = "NGSky" };
                sky.SetFloat("_SunDisk", 2);
                Save(sky, "NGSky");
            }
            var ui = Shader.Find("UI/Default");
            if (ui != null) Save(new Material(ui) { name = "NGUI" }, "NGUI");
        }

        static void Save(Material m, string name)
        {
            var path = $"Assets/Resources/Materials/{name}.mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { EditorUtility.CopySerialized(m, old); EditorUtility.SetDirty(old); }
            else AssetDatabase.CreateAsset(m, path);
        }

        static void MakeScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Neon Getaway");
            go.AddComponent<Bootstrap>();
            EditorSceneManager.SaveScene(scene, MainScene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MainScene, true) };
        }

        [MenuItem("Neon Getaway/Build iOS")]
        public static void BuildIOS()
        {
            Setup();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainScene },
                locationPathName = "Builds/iOS",
                target = BuildTarget.iOS,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded) Debug.Log("[NG BuildIOS] OK");
            else
            {
                Debug.LogError($"[NG BuildIOS] FAILED {report.summary.result} errors={report.summary.totalErrors}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Smoke test without play mode: boots the game, drives up the street for a few seconds,
        /// gets out and walks, and renders what the chase camera sees at each stage. Any exception
        /// fails the check. Writes Logs/shots/play_*.png and prints positions.
        /// </summary>
        [MenuItem("Neon Getaway/Smoke Test")]
        public static void Smoke()
        {
            try
            {
                Directory.CreateDirectory("Logs/shots");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var go = new GameObject("Neon Getaway");
                var game = go.AddComponent<Bootstrap>();
                game.Boot();
                const float dt = 1f / 60f;
                for (int i = 0; i < 30; i++) game.Tick(dt);
                File.WriteAllBytes("Logs/shots/play_start.png", Shots.Grab(game.Camera.Cam));
                var start = game.City.PlayerPosition;
                game.ScriptStick = new Vector2(0, 1);
                for (int i = 0; i < 240; i++) game.Tick(dt);
                File.WriteAllBytes("Logs/shots/play_drive.png", Shots.Grab(game.Camera.Cam));
                var after = game.City.PlayerPosition;
                Debug.Log($"[NG Smoke] driving={!game.City.IsOnFoot} moved={(after - start).Length / 12.8:0.0} m");
                game.ScriptStick = Vector2.zero;
                for (int i = 0; i < 180; i++) game.Tick(dt);
                game.ScriptEnterExit();
                for (int i = 0; i < 30; i++) game.Tick(dt);
                game.ScriptStick = new Vector2(1, 0.3f);
                for (int i = 0; i < 120; i++) game.Tick(dt);
                File.WriteAllBytes("Logs/shots/play_walk.png", Shots.Grab(game.Camera.Cam));
                Debug.Log($"[NG Smoke] onFoot={game.City.IsOnFoot} people={game.City.Crowd.People.Count} vehicles={game.City.Vehicles.Count}");
                var foot = game.City.Foot.Position;
                float nearest = float.MaxValue;
                foreach (var v in game.City.Vehicles) nearest = Mathf.Min(nearest, (float)((v.State.Position - foot).Length / 12.8));
                Debug.Log($"[NG Smoke] player at {foot.X / 12.8:0.0},{foot.Y / 12.8:0.0} m speed={game.City.Foot.Speed / 12.8:0.00} m/s nearest car {nearest:0.0} m");
                // A second look from higher up, so the player and the parked car are both in frame.
                var cam = game.Camera.Cam.transform;
                var at = cam.position + cam.forward * 6f;
                cam.SetPositionAndRotation(at - cam.forward * 9f + Vector3.up * 7f, Quaternion.LookRotation(at - (at - cam.forward * 9f + Vector3.up * 7f)));
                File.WriteAllBytes("Logs/shots/play_walk_high.png", Shots.Grab(game.Camera.Cam));
                // A knockout must not leave the game stuck: the player wakes at the safehouse.
                game.City.SetHealth(0);
                for (int i = 0; i < 10; i++) game.Tick(dt);
                bool paused = game.Recovering > 0;
                for (int i = 0; i < 200; i++) game.Tick(dt);
                bool back = game.Recovering <= 0 && game.City.Health >= NeonCore.City.MaxHealth && game.City.IsOnFoot;
                Debug.Log($"[NG Smoke] knockout paused={paused} recovered={back}");
                if (!paused || !back) throw new Exception("knockout recovery failed");
                Debug.Log("[NG Smoke] OK");
            }
            catch (Exception e)
            {
                Debug.LogError("[NG Smoke] FAILED " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        /// <summary>Preview renders (needs graphics, so the check runs this without -nographics).</summary>
        [MenuItem("Neon Getaway/Render Shots")]
        public static void RenderShots()
        {
            try
            {
                Directory.CreateDirectory("Logs/shots");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var shots = Shots.All();
                foreach (var s in shots)
                {
                    var png = Shots.Render(s);
                    File.WriteAllBytes($"Logs/shots/{s.Name}.png", png);
                }
                Debug.Log($"[NG Shots] OK {shots.Count}");
            }
            catch (Exception e)
            {
                Debug.LogError("[NG Shots] FAILED " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }
    }
}
