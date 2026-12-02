using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif

namespace NeonGateway.EditorTools
{
    /// <summary>
    /// App Store / TestFlight settings Unity doesn't expose, applied to the exported Xcode project
    /// after every iOS build (see docs/apple-compliance-report.md):
    ///   - ITSAppUsesNonExemptEncryption = NO (the game has no networking and no custom crypto),
    ///     so App Store Connect doesn't ask the export-compliance question for each build.
    ///   - No App Transport Security exceptions: any NSAllowsArbitraryLoads* key is removed.
    ///   - An app-level privacy manifest: no tracking, no data collected, and UserDefaults
    ///     (PlayerPrefs and the save bridge) declared with reason CA92.1.
    ///   - The App Store category (racing games), as the Swift app had.
    ///   - Round 9: GameKit linked (Plugins/iOS/NGGameCenter.mm). The Game Center entitlement
    ///     (com.apple.developer.game-center) and Info.plist NGGameCenter = YES are added ONLY when the flag file
    ///     Logs/enable_game_center exists in the project folder on the Mac (default off: the "Neon Getaway Dev"
    ///     profile must include Game Center first, or signing fails). Without the flag the build has no entitlement,
    ///     NGGameCenter = NO and the game never calls GameKit (docs/GAME_CENTER_SETUP.md).
    /// </summary>
    public static class NGPostBuild
    {
        public const string PrivacyManifest =
@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE plist PUBLIC ""-//Apple//DTD PLIST 1.0//EN"" ""http://www.apple.com/DTDs/PropertyList-1.0.dtd"">
<plist version=""1.0"">
<dict>
	<!-- Neon Getaway collects no data and does no tracking. It keeps settings and progress on the
	     device with UserDefaults (PlayerPrefs and NGDefaults.mm), a ""required reason"" API. -->
	<key>NSPrivacyTracking</key>
	<false/>
	<key>NSPrivacyTrackingDomains</key>
	<array/>
	<key>NSPrivacyCollectedDataTypes</key>
	<array/>
	<key>NSPrivacyAccessedAPITypes</key>
	<array>
		<dict>
			<key>NSPrivacyAccessedAPIType</key>
			<string>NSPrivacyAccessedAPICategoryUserDefaults</string>
			<key>NSPrivacyAccessedAPITypeReasons</key>
			<array>
				<string>CA92.1</string>
			</array>
		</dict>
	</array>
</dict>
</plist>
";

        /// <summary>Round 9: the flag file that switches Game Center on for a build (project folder relative).</summary>
        public const string GameCenterFlag = "Logs/enable_game_center";
        public const string GameCenterEntitlement = "com.apple.developer.game-center";
        public const string DefaultEntitlements = "Unity-iPhone/NeonGetaway.entitlements";

        public static bool GameCenterEnabled => File.Exists(Path.Combine(Directory.GetCurrentDirectory(), GameCenterFlag));

        [PostProcessBuild(100)]
        public static void OnPostprocessBuild(BuildTarget target, string path)
        {
#if UNITY_IOS
            if (target != BuildTarget.iOS) return;

            var plistPath = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            var root = plist.root;
            root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
            root.SetString("LSApplicationCategoryType", "public.app-category.racing-games");
            // Round 8: the game ships English and Spanish UI strings (Assets/Game/Localization).
            var langs = root.CreateArray("CFBundleLocalizations");
            langs.AddString("en");
            langs.AddString("es");
            if (root.values.TryGetValue("NSAppTransportSecurity", out var ats) && ats is PlistElementDict atsDict)
            {
                foreach (var key in new[] { "NSAllowsArbitraryLoads", "NSAllowsArbitraryLoadsInWebContent", "NSAllowsArbitraryLoadsForMedia", "NSAllowsLocalNetworking" })
                    atsDict.values.Remove(key);
                if (atsDict.values.Count == 0) root.values.Remove("NSAppTransportSecurity");
            }
            // Round 9: the plugin reads this to know whether Game Center is on in this build.
            bool gameCenter = GameCenterEnabled;
            root.SetBoolean("NGGameCenter", gameCenter);
            plist.WriteToFile(plistPath);

            File.WriteAllText(Path.Combine(path, "PrivacyInfo.xcprivacy"), PrivacyManifest);
            var projPath = PBXProject.GetPBXProjectPath(path);
            var proj = new PBXProject();
            proj.ReadFromFile(projPath);
            var app = proj.GetUnityMainTargetGuid();
            var fileGuid = proj.FindFileGuidByProjectPath("PrivacyInfo.xcprivacy") ?? proj.AddFile("PrivacyInfo.xcprivacy", "PrivacyInfo.xcprivacy", PBXSourceTree.Source);
            proj.AddFileToBuildSection(app, proj.GetResourcesBuildPhaseByTarget(app), fileGuid);

            // Round 9: GameKit for NGGameCenter.mm (always linked; it is only used when NGGameCenter = YES).
            proj.AddFrameworkToProject(proj.GetUnityFrameworkTargetGuid(), "GameKit.framework", false);
            // The Game Center entitlement, only with the flag file. Signing/provisioning settings are not touched.
            string entRel = proj.GetBuildPropertyForAnyConfig(app, "CODE_SIGN_ENTITLEMENTS");
            if (string.IsNullOrEmpty(entRel)) entRel = DefaultEntitlements;
            string entPath = Path.Combine(path, entRel);
            bool hadFile = File.Exists(entPath);
            if (gameCenter || hadFile)
            {
                var ent = new PlistDocument();
                if (hadFile) ent.ReadFromFile(entPath);
                if (gameCenter) ent.root.SetBoolean(GameCenterEntitlement, true);
                else ent.root.values.Remove(GameCenterEntitlement);
                ent.WriteToFile(entPath);
                if (gameCenter && proj.FindFileGuidByProjectPath(entRel) == null) proj.AddFile(entRel, entRel, PBXSourceTree.Source);
                if (gameCenter) proj.SetBuildProperty(app, "CODE_SIGN_ENTITLEMENTS", entRel);
            }
            proj.WriteToFile(projPath);
            UnityEngine.Debug.Log($"[NG PostBuild] OK encryption=NO, ATS clean, privacy manifest added, Game Center {(gameCenter ? "ON (entitlement added)" : "off (no entitlement; touch " + GameCenterFlag + " to switch on)")}");
#endif
        }
    }
}
