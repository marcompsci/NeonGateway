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
        public const string Version = "0.24.0";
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
                // Round 7: launch goes storyboard -> loading screen in one colour (the generated launch image uses the
                // splash background), with no Unity splash fade and no black frame between.
                PlayerSettings.SplashScreen.show = false;
                PlayerSettings.SplashScreen.backgroundColor = LoadingScreen.Background;
                Application.targetFrameRate = 60;
                // Round 8: CPU (main/render thread) and GPU frame times in release builds for PerfLog's report and
                // hitch journal, and the incremental garbage collector (collections in slices, not one long pause).
                PlayerSettings.enableFrameTimingStats = true;
                PlayerSettings.gcIncremental = true;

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
                MakeShaderVariants();   // Round 8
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
            // Round 6: the vehicles' swatch atlas (base map + metallic/smoothness map in one material).
            var atl = new Material(lit) { name = "NGLitAtlas" };
            atl.SetTexture("_BaseMap", Texture2D.whiteTexture);
            atl.SetTexture("_MetallicGlossMap", Texture2D.whiteTexture);
            atl.SetFloat("_SmoothnessTextureChannel", 0f);
            atl.EnableKeyword("_METALLICSPECGLOSSMAP");
            Save(atl, "NGLitAtlas");
            // People: normal-mapped cloth (fold/seam normals, weave detail, smoothness in albedo alpha)
            // and the custom skin, hair and eye shaders (each falls back to Lit at runtime if missing).
            var cloth = new Material(lit) { name = "NGLitCloth" };
            cloth.SetTexture("_BaseMap", Texture2D.whiteTexture);
            cloth.EnableKeyword("_NORMALMAP");
            cloth.EnableKeyword("_DETAIL_MULX2");
            cloth.SetFloat("_SmoothnessTextureChannel", 1f);
            cloth.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            Save(cloth, "NGLitCloth");
            foreach (var (shaderName, matName) in new[] { ("NeonGetaway/Skin", "NGSkin"), ("NeonGetaway/Hair", "NGHair"), ("NeonGetaway/Eye", "NGEye") })
            {
                var sh = Shader.Find(shaderName);
                if (sh == null || !sh.isSupported) { Debug.LogWarning($"[NG Setup] shader {shaderName} missing or unsupported; people fall back to Lit"); continue; }
                Save(new Material(sh) { name = matName }, matName);
            }
            if (unlit != null) Save(new Material(unlit) { name = "NGUnlit" }, "NGUnlit");
            if (simple != null) Save(new Material(simple) { name = "NGSimple" }, "NGSimple");
            // Round 4: the city atlas shader and the water (Assets/Game/Render), so they're in the build.
            foreach (var (shaderName, matName) in new[] { ("NeonGetaway/City", "NGCity"), ("NeonGetaway/Water", "NGWater"), ("NeonGetaway/Paint", "NGPaint"), ("NeonGetaway/SkyDome", "NGSkyDome"), ("NeonGetaway/PulseRim", "NGPulseRim") })   // Round 9: the Heartline reveal
            {
                var sh = Shader.Find(shaderName);
                if (sh == null || !sh.isSupported) { Debug.LogWarning($"[NG Setup] shader {shaderName} missing or unsupported; the city falls back to Lit"); continue; }
                Save(new Material(sh) { name = matName }, matName);
            }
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

        /// <summary>
        /// Round 8: Resources/NGShaderVariants - every base material's keyword set (plus the keyword sets the game turns
        /// on at runtime: emission, normal maps, alpha-clipped hair cards), each with the main-light-shadow and
        /// additional-light keyword sets the city uses by day and by night, for the forward, unlit and shadow passes.
        /// ShaderPrewarm compiles these behind the loading screen. Variants a shader doesn't have are skipped.
        /// </summary>
        static void MakeShaderVariants()
        {
            var svc = new ShaderVariantCollection();
            var extras = new[] { new string[0], new[] { "_EMISSION" }, new[] { "_NORMALMAP" }, new[] { "_ALPHATEST_ON" }, new[] { "_NORMALMAP", "_ALPHATEST_ON" } };
            var globals = new[] { new string[0], new[] { "_MAIN_LIGHT_SHADOWS_CASCADE" }, new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_ADDITIONAL_LIGHTS" },
                                  new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT" }, new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT", "_ADDITIONAL_LIGHTS" } };
            var passes = new[] { PassType.ScriptableRenderPipeline, PassType.ScriptableRenderPipelineDefaultUnlit, PassType.ShadowCaster };
            int tried = 0;
            foreach (var path in Directory.GetFiles("Assets/Resources/Materials", "*.mat"))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path.Replace('\\', '/'));
                if (m == null || m.shader == null || m.shader.name.StartsWith("UI/") || m.shader.name.StartsWith("Skybox/")) continue;
                bool lit = m.shader.name == "Universal Render Pipeline/Lit";
                foreach (var extra in lit ? extras : new[] { new string[0] })
                    foreach (var g in globals)
                        foreach (var pass in passes)
                        {
                            var kws = m.shaderKeywords.Concat(extra).Concat(g).Distinct().ToArray();
                            tried++;
                            try { svc.Add(new ShaderVariantCollection.ShaderVariant(m.shader, pass, kws)); }
                            catch (Exception) { }   // the shader has no such pass or keyword set
                        }
            }
            const string path0 = "Assets/Resources/NGShaderVariants.shadervariants";
            var old = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(path0);
            if (old != null) { EditorUtility.CopySerialized(svc, old); EditorUtility.SetDirty(old); }
            else AssetDatabase.CreateAsset(svc, path0);
            Debug.Log($"[NG Setup] shader variants: {svc.variantCount} in {svc.shaderCount} shaders ({tried} combinations tried)");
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
        /// Round 10: a build for the iPhone simulator (Tools/sim_build.command, Logs/sim_request). Same game plus the
        /// NG_SIMTOUR define (Meta/SimTour.cs: an automatic tour that logs problems), simulator SDK, Builds/iOSSim.
        /// The device SDK and the defines are put back afterwards, so device and App Store builds never include the tour.
        /// </summary>
        public static void BuildIOSSimulator()
        {
            Setup();
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS);
            var named = UnityEditor.Build.NamedBuildTarget.iOS;
            string defines = PlayerSettings.GetScriptingDefineSymbols(named);
            var sdk = PlayerSettings.iOS.sdkVersion;
            try
            {
                PlayerSettings.SetScriptingDefineSymbols(named, string.IsNullOrEmpty(defines) ? "NG_SIMTOUR" : defines + ";NG_SIMTOUR");
                PlayerSettings.iOS.sdkVersion = iOSSdkVersion.SimulatorSDK;
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { MainScene },
                    locationPathName = "Builds/iOSSim",
                    target = BuildTarget.iOS,
                    options = BuildOptions.None,
                    extraScriptingDefines = new[] { "NG_SIMTOUR" },
                };
                var report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result == BuildResult.Succeeded) Debug.Log("[NG BuildIOSSim] OK");
                else
                {
                    Debug.LogError($"[NG BuildIOSSim] FAILED {report.summary.result} errors={report.summary.totalErrors}");
                    if (Application.isBatchMode) EditorApplication.Exit(1);
                }
            }
            finally
            {
                PlayerSettings.iOS.sdkVersion = sdk;
                PlayerSettings.SetScriptingDefineSymbols(named, defines);
                AssetDatabase.SaveAssets();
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
            int exceptions = 0;
            string firstException = null;
            Application.LogCallback onLog = (msg, trace, type) =>
            {
                if (type != LogType.Exception) return;
                exceptions++;
                firstException ??= msg + "\n" + trace;
            };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Application.logMessageReceived += onLog;
            try
            {
                Directory.CreateDirectory("Logs/shots");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                // Saves go to memory (never the developer's PlayerPrefs); boot straight into the street.
                SaveBridge.UseMemory = true;
                SaveBridge.Memory.Clear();
                Bootstrap.SkipTitle = true;
                var go = new GameObject("Neon Getaway");
                var game = go.AddComponent<Bootstrap>();
                game.Boot();
                if (game.State != Bootstrap.Mode.Playing) throw new Exception("did not boot into gameplay");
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

                // Pause: the street and the player hold still; settings apply live and persist.
                game.OpenPause();
                if (!game.Paused || !game.Frozen) throw new Exception("pause did not open");
                var held = game.City.PlayerPosition;
                game.ScriptStick = new Vector2(0, 1);
                for (int i = 0; i < 60; i++) game.Tick(dt);
                if ((game.City.PlayerPosition - held).Length > 0.001) throw new Exception("the street moved while paused");
                game.ScriptStick = Vector2.zero;
                game.OpenSettings();
                game.Settings.ScriptChooseUnits(1);
                if (!game.Session.Settings.UseMph) throw new Exception("settings change not applied");
                if (NeonCore.SaveCodec.DecodeSettings(SaveBridge.Read(NeonCore.SaveCodec.UnitySettingsKey))?.UseMph != true) throw new Exception("settings not saved");
                game.Settings.ScriptChooseUnits(0);
                game.Settings.Close();
                game.ClosePause();
                for (int i = 0; i < 10; i++) game.Tick(dt);
                if (game.Paused || game.Frozen) throw new Exception("pause did not close");
                Debug.Log("[NG Smoke] pause ok");

                // Save → load round trip, and the one-way Swift import (the Swift key is never written).
                game.Session.Progress.Credits += 1234;
                game.Session.Save();
                var reloaded = NeonCore.SaveCodec.Decode(SaveBridge.Read(NeonCore.SaveCodec.UnityProgressKey));
                if (reloaded == null || reloaded.Credits != game.Session.Progress.Credits) throw new Exception("save round trip failed");
                if (GameSession.Load().Progress.Credits != game.Session.Progress.Credits) throw new Exception("session reload failed");
                if (SaveBridge.Memory.ContainsKey(NeonCore.SaveCodec.SwiftProgressKey)) throw new Exception("wrote the Swift key");
                if (SaveBridge.Write(NeonCore.SaveCodec.SwiftProgressKey, "{}")) throw new Exception("the Swift key must be read-only");
                // The import only runs on a fresh install (no Unity save, no save slots yet): simulate one, then put
                // everything back.
                var keep = new System.Collections.Generic.Dictionary<string, string>(SaveBridge.Memory);
                SaveBridge.Memory.Clear();
                SaveBridge.Memory[NeonCore.SaveCodec.SwiftProgressKey] = NeonCore.Tests.SaveCodecTests.SwiftSchema4;
                var imported = GameSession.Load();
                if (!imported.Imported || imported.Progress.Credits != 5230) throw new Exception($"Swift import failed (imported {imported.Imported}, credits {imported.Progress.Credits})");
                if (SaveBridge.Memory[NeonCore.SaveCodec.SwiftProgressKey] != NeonCore.Tests.SaveCodecTests.SwiftSchema4) throw new Exception("Swift save changed");
                SaveBridge.Memory.Clear();
                foreach (var kv in keep) SaveBridge.Memory[kv.Key] = kv.Value;
                Debug.Log("[NG Smoke] save ok");

                // A story job: take it from the phone's board, drive into the drop, get paid.
                int before = game.Session.Progress.Credits;
                game.OpenPhone(PhoneUI.App.Jobs);
                for (int i = 0; i < 5; i++) game.Tick(dt);
                game.StartJob(NeonCore.Missions.ColdCrate);
                for (int i = 0; i < 10; i++) game.Tick(dt);
                if (!game.Missions.Active) throw new Exception("job did not start");
                var drop = game.City.District.Zones[NeonCore.ZoneID.LanternAlleyDrop].Rect.Center;
                game.City.Teleport(drop, Math.PI / 2);
                for (int i = 0; i < 10; i++) game.Tick(dt);
                var report = game.Missions.LastReport;
                if (report == null || !report.Success) throw new Exception("job did not complete: " + (report?.Outcome.ToString() ?? "still running"));
                if (game.Session.Progress.Credits <= before) throw new Exception("job paid nothing");
                if (!game.Results.IsOpen) throw new Exception("results screen not shown");
                game.Results.Close();
                for (int i = 0; i < 20; i++) game.Tick(dt);
                // Street work: a courier run from where the player is.
                var courier = game.Missions.Board(game.City)[2];
                game.StartJob(courier);
                for (int i = 0; i < 5; i++) game.Tick(dt);
                var target = game.Missions.ActiveZones()[0];
                game.City.Teleport(game.City.District.Zones[target].Rect.Center, 0);
                for (int i = 0; i < 10; i++) game.Tick(dt);
                if (game.Missions.LastReport == null || !game.Missions.LastReport.Success) throw new Exception("courier job did not complete");
                game.Results.Close();
                for (int i = 0; i < 20; i++) game.Tick(dt);
                Debug.Log($"[NG Smoke] jobs ok: paid {game.Session.Progress.Credits - before}, haptics {Haptics.Count}");

                // A business: buy, let the till fill for two business hours of play, collect.
                game.Session.Progress.Credits += 5000;
                game.Session.BuyBusiness(NeonCore.PropertyID.TacoTruck);
                if (NeonCore.Properties.Owned(NeonCore.PropertyID.TacoTruck, game.Session.Progress) == null) throw new Exception("business not bought");
                game.Session.AddPlaytime(NeonCore.Properties.SecondsPerHour * 2);
                var till = game.Session.CollectBusiness(NeonCore.PropertyID.TacoTruck);
                if (till == null || till.Value.Profit <= 0) throw new Exception("business paid nothing");
                Debug.Log($"[NG Smoke] business ok: {till.Value.Revenue} in, {till.Value.Costs} costs, {till.Value.Profit} profit");

                // Round 3: weather, damage and repair, tyres, lights, dealer, homes, upgrades, photo, trophies,
                // controller-free path, ghosts, adaptive quality, accessibility (Assets/Game/Meta/FeatureSmoke.cs).
                FeatureSmoke.Run(game, dt, "Logs/shots");

                // Every phone app opens and closes.
                game.OpenPhone();
                foreach (PhoneUI.App app in Enum.GetValues(typeof(PhoneUI.App)))
                {
                    game.Phone.Open(app);
                    for (int i = 0; i < 3; i++) game.Tick(dt);
                }
                game.Phone.Close();
                for (int i = 0; i < 20; i++) game.Tick(dt);
                if (game.Frozen) throw new Exception("phone did not close");

                // Round 7: the UI layout audit - every screen at three iPhone sizes with safe areas (contact sheets
                // Logs/shots/ui_*.png, findings Logs/check/ui_audit.txt).
                UiAudit.Run(game, dt, "Logs/shots", "Logs/check/ui_audit.txt");
                for (int i = 0; i < 20; i++) game.Tick(dt);
                if (game.Frozen) throw new Exception("the UI audit left a screen open");

                // Quit to the title, then make a character the way a new player would.
                game.QuitToTitle();
                for (int i = 0; i < 30; i++) game.Tick(dt);
                if (game.State != Bootstrap.Mode.Title) throw new Exception("quit to title failed");
                game.Session.NewGame();
                game.Title.ScriptContinue();
                if (game.State != Bootstrap.Mode.Creating) throw new Exception("no create-a-player on a fresh save");
                game.Creator.ScriptRandomize();
                for (int i = 0; i < 10; i++) game.Tick(dt);
                game.Creator.ScriptFinish("Smoke Test");
                if (game.State != Bootstrap.Mode.Playing || game.Session.Progress.Profile == null) throw new Exception("create-a-player failed");
                for (int i = 0; i < 30; i++) game.Tick(dt);
                Debug.Log("[NG Smoke] title and create-a-player ok");

                // A knockout must not leave the game stuck: the player wakes at the safehouse.
                game.City.SetHealth(0);
                for (int i = 0; i < 10; i++) game.Tick(dt);
                bool paused = game.Recovering > 0;
                for (int i = 0; i < 200; i++) game.Tick(dt);
                bool back = game.Recovering <= 0 && game.City.Health >= NeonCore.City.MaxHealth && game.City.IsOnFoot;
                Debug.Log($"[NG Smoke] knockout paused={paused} recovered={back}");
                if (!paused || !back) throw new Exception("knockout recovery failed");

                // Steady-state allocation per frame (the sim allocates a little; the views shouldn't).
                for (int i = 0; i < 30; i++) game.Tick(dt);
                long alloc0 = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 120; i++) game.Tick(dt);
                long perFrame = (GC.GetAllocatedBytesForCurrentThread() - alloc0) / 120;
                Debug.Log($"[NG Smoke] ~{perFrame} bytes allocated per frame; {clock.Elapsed.TotalSeconds:0.0}s");
                if (exceptions > 0) throw new Exception($"{exceptions} exception(s) logged: {firstException}");
                Debug.Log("[NG Smoke] OK");
            }
            catch (Exception e)
            {
                Debug.LogError("[NG Smoke] FAILED " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
            finally
            {
                Application.logMessageReceived -= onLog;
                SaveBridge.UseMemory = false;
                Bootstrap.SkipTitle = false;
                Bootstrap.ScriptJobCameras = false;
                PhotoGallery.FolderOverride = null;
                Fader.ReducedMotion = false;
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
