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
            plist.WriteToFile(plistPath);

            File.WriteAllText(Path.Combine(path, "PrivacyInfo.xcprivacy"), PrivacyManifest);
            var projPath = PBXProject.GetPBXProjectPath(path);
            var proj = new PBXProject();
            proj.ReadFromFile(projPath);
            var app = proj.GetUnityMainTargetGuid();
            var fileGuid = proj.FindFileGuidByProjectPath("PrivacyInfo.xcprivacy") ?? proj.AddFile("PrivacyInfo.xcprivacy", "PrivacyInfo.xcprivacy", PBXSourceTree.Source);
            proj.AddFileToBuildSection(app, proj.GetResourcesBuildPhaseByTarget(app), fileGuid);
            proj.WriteToFile(projPath);
            UnityEngine.Debug.Log("[NG PostBuild] OK encryption=NO, ATS clean, privacy manifest added");
#endif
        }
    }
}
