#!/bin/bash
# Neon Getaway release gate: run before every TestFlight upload (docs/testflight-release-checklist.md).
# It reads the results of the last Unity check (Logs/check) and iOS export (Builds/iOS) and scans the
# source. Every line is PASS, FAIL, MANUAL (a person has to confirm it) or NOT RUN (the input it
# needs is missing). Only PASS counts as passed. Exit code: 1 if anything FAILed or did NOT RUN,
# else 0. A clean run still leaves MANUAL items: it is never the same as App Store approval.
#   bash Tools/release_gate.sh            (from the project folder on the Mac)
cd "$(dirname "$0")/.." || exit 2
pass=0; fail=0; manual=0; notrun=0
PASS()   { echo "PASS     $*"; pass=$((pass+1)); }
FAIL()   { echo "FAIL     $*"; fail=$((fail+1)); }
MANUAL() { echo "MANUAL   $*"; manual=$((manual+1)); }
NOTRUN() { echo "NOT RUN  $*"; notrun=$((notrun+1)); }
X=Builds/iOS
PLIST="$X/Info.plist"
pl() { /usr/libexec/PlistBuddy -c "Print :$1" "$PLIST" 2>/dev/null; }
echo "Neon Getaway release gate  $(date)"

# --- 1. Tests and the Unity check -------------------------------------------------------------
S=Logs/check/SUMMARY.txt
if [ ! -f "$S" ]; then NOTRUN "Unity check (no Logs/check/SUMMARY.txt: run Tools/unity_check.command)"
else
  newest_src=$(find Assets Tools -type f \( -name '*.cs' -o -name '*.bytes' -o -name '*.mm' \) -newer "$S" | head -1)
  [ -n "$newest_src" ] && FAIL "Unity check is older than the source ($newest_src changed since): run it again"
  grep -q "^DONE" "$S" && PASS "Unity check finished" || FAIL "Unity check did not finish (see $S)"
  grep -q "compile errors: 0" "$S" && PASS "C# compiles (0 errors)" || FAIL "compile errors (see $S)"
  t=$(grep -oE 'total="[0-9]+" passed="[0-9]+" failed="[0-9]+"' "$S")
  if [ -z "$t" ]; then NOTRUN "EditMode tests (no result in $S)"
  elif echo "$t" | grep -q 'failed="0"'; then PASS "EditMode tests: $t"; else FAIL "EditMode tests: $t"; fi
  grep -q "\[NG Smoke\] OK" "$S" && PASS "smoke test: boot, drive, exit, walk, knockout recovery" || FAIL "smoke test (see $S)"
  # Round 3: one smoke line per feature area (Assets/Game/Meta/FeatureSmoke.cs).
  missing=""
  for area in weather damage tyres lights dealer homes upgrades photo trophies controller ghost quality accessibility; do
    grep -q "\[NG Smoke\] $area ok" "$S" || missing="$missing $area"
  done
  [ -z "$missing" ] && PASS "smoke test: rain, damage + repair, tyres, night lights, dealer, homes, upgrades, photo + gallery, trophies, touch path, ghosts, adaptive quality, accessibility" || FAIL "smoke areas missing from $S:$missing"
  # Round 6: one smoke line per feature area (Assets/Game/Meta/UxSmoke.cs).
  missing=""
  for area in messages "map filters" retry difficulty "spatial audio" stations replay "save slots" help; do
    grep -q "\[NG Smoke\] $area ok" "$S" || missing="$missing [$area]"
  done
  [ -z "$missing" ] && PASS "smoke test round 6: texts + job links, map filters + GPS, checkpoint retry, difficulty + density, 3D voices + doppler + echo, new stations, instant replay, save slots, help" || FAIL "round-6 smoke areas missing from $S:$missing"
  # Round 7 social: one smoke line per area (Assets/Game/Meta/SocialSmoke.cs).
  missing=""
  for area in friends dog stickers challenges "round 7 trophies" "round 7 social save"; do
    grep -q "\[NG Smoke\] $area ok" "$S" || missing="$missing [$area]"
  done
  [ -z "$missing" ] && PASS "smoke test round 7 social: hangout + perk, dog follows/rides, sticker in a captured photo, daily challenge paid, new trophies, social save" || FAIL "round-7 social smoke areas missing from $S:$missing"
fi

# --- 2. Exported Xcode project -----------------------------------------------------------------
if [ ! -f "$PLIST" ]; then NOTRUN "Info.plist checks (no $PLIST: run Tools/ios_build.command)"
else
  [ "$(pl ITSAppUsesNonExemptEncryption)" = "false" ] && PASS "export compliance: ITSAppUsesNonExemptEncryption = NO" || FAIL "ITSAppUsesNonExemptEncryption missing or not NO"
  if /usr/libexec/PlistBuddy -c "Print :NSAppTransportSecurity" "$PLIST" 2>/dev/null | grep -q "AllowsArbitraryLoads"; then FAIL "ATS: arbitrary loads allowed"
  else PASS "ATS: no arbitrary-loads exception"; fi
  # Photo mode keeps pictures inside the app: no Photos-library, camera or microphone permission may appear.
  media=$(grep -oE "NS(PhotoLibrary|PhotoLibraryAdd|Camera|Microphone)UsageDescription" "$PLIST" | sort -u | tr '\n' ' ')
  [ -z "$media" ] && PASS "no Photos, camera or microphone permission keys (photo mode saves in the app only)" || FAIL "media permission keys present: $media"
  # Round 6: still no notifications, no background modes, no tracking prompt, no iCloud.
  extra=$(grep -oE "UIBackgroundModes|NSUserTrackingUsageDescription|aps-environment|NSUbiquitousContainers|NSSpeechRecognitionUsageDescription" "$PLIST" | sort -u | tr '\n' ' ')
  [ -z "$extra" ] && PASS "no notification, background-mode, tracking, speech or iCloud keys in Info.plist" || FAIL "unexpected capability keys: $extra"
  ent=$(find "$X" -name '*.entitlements' -maxdepth 3 2>/dev/null | xargs grep -lE "aps-environment|icloud|ubiquity" 2>/dev/null)
  [ -z "$ent" ] && PASS "no push-notification or iCloud entitlements" || FAIL "entitlements ask for push/iCloud: $ent"
  usage=$(grep -oE "NS[A-Za-z]+UsageDescription" "$PLIST" | sort -u | tr '\n' ' ')
  [ -z "$usage" ] && PASS "no permission prompts declared (the game asks for none)" || MANUAL "permission strings present, check each is used and explained: $usage"
  ver=$(pl CFBundleShortVersionString); build=$(pl CFBundleVersion)
  last=$(cat Tools/last_uploaded_build.txt 2>/dev/null | tr -d '[:space:]')
  if ! [[ "$build" =~ ^[0-9]+$ ]]; then FAIL "build number '$build' is not a whole number"
  elif [ -n "$last" ] && [ "$build" -le "$last" ]; then FAIL "build $build is not higher than the last upload ($last, Tools/last_uploaded_build.txt)"
  else PASS "version $ver build $build (last upload ${last:-unknown})"; fi
  [[ "$(pl UISupportedInterfaceOrientations)" == *Landscape* ]] && PASS "landscape orientations declared" || FAIL "orientations"
  [ "$(pl UIRequiresFullScreen)" = "true" ] && PASS "full screen" || MANUAL "UIRequiresFullScreen not set"
  if [ -f "$X/PrivacyInfo.xcprivacy" ] && grep -q "PrivacyInfo.xcprivacy in Resources" "$X/Unity-iPhone.xcodeproj/project.pbxproj"; then
    plutil -lint "$X/PrivacyInfo.xcprivacy" >/dev/null 2>&1 && PASS "app privacy manifest present, valid, in Copy Bundle Resources" || FAIL "app privacy manifest does not parse"
    grep -q "CA92.1" "$X/PrivacyInfo.xcprivacy" && PASS "UserDefaults required-reason declared (CA92.1)" || FAIL "UserDefaults reason missing"
  else FAIL "app privacy manifest not in the exported project"; fi
  [ -f "$X/UnityFramework/PrivacyInfo.xcprivacy" ] && PASS "UnityFramework privacy manifest present" || FAIL "UnityFramework privacy manifest missing"
  ICON_DIR="$X/Unity-iPhone/Images.xcassets/AppIcon.appiconset"
  big=$(ls "$ICON_DIR" 2>/dev/null | grep -E "1024" | head -1)
  if [ -z "$big" ]; then FAIL "no 1024 px App Store icon in $ICON_DIR"
  else
    alpha=$(sips -g hasAlpha "$ICON_DIR/$big" 2>/dev/null | awk '/hasAlpha/{print $2}')
    [ "$alpha" = "no" ] && PASS "1024 px App Store icon, no transparency ($big)" || FAIL "App Store icon has an alpha channel ($big)"
    MANUAL "look at the icon on the home screen: it should be the Neon Getaway sunset, not the Unity logo"
  fi
  grep -q "Distribution\|App Store" <<<"$(grep -oE 'CODE_SIGN_IDENTITY[^;]*' "$X/Unity-iPhone.xcodeproj/project.pbxproj" | sort -u)" \
    && PASS "distribution signing configured" \
    || MANUAL "signing is the development profile (Neon Getaway Dev): uploading needs App Store distribution signing (Omari to approve)"
fi
A=Builds/NeonGetaway.xcarchive
APPP="$A/Products/Applications/NeonGetaway.app"
if [ -d "$A" ]; then
  if [ "$A" -ot "$PLIST" ]; then FAIL "Release archive is older than the last export: make a new one"
  else PASS "Release archive exists ($A, $(date -r "$A" '+%d %b %H:%M'))"; fi
  # Read what actually ships: the archived app's own Info.plist (the Xcode project's other targets don't matter).
  info=$(/usr/bin/python3 -c "import plistlib,sys;p=plistlib.load(open(sys.argv[1],'rb'));print(p.get('UIDeviceFamily'),'|',p.get('CFBundleIcons',{}).get('CFBundlePrimaryIcon',{}).get('CFBundleIconName'),'|',p.get('DTSDKName'),'|',p.get('ITSAppUsesNonExemptEncryption'))" "$APPP/Info.plist" 2>/dev/null)
  IFS='|' read -r fam iconname sdk enc <<<"$info"
  [ "$(echo $fam)" = "[1]" ] && PASS "archived app is iPhone only (UIDeviceFamily [1], matches the App Store Connect record)" || FAIL "archived app device family: $fam"
  [ "$(echo $iconname)" = "AppIcon" ] && PASS "archived app icon set in the asset catalog (CFBundleIconName AppIcon)" || FAIL "CFBundleIconName missing"
  [ "$(echo $enc)" = "False" ] && PASS "archived app declares no non-exempt encryption" || FAIL "archived app encryption key: $enc"
  [ -f "$APPP/PrivacyInfo.xcprivacy" ] && PASS "privacy manifest is inside the archived app" || FAIL "privacy manifest not in the archived app"
  MANUAL "SDK used: $(echo $sdk). Check Apple's current minimum SDK for uploads"
else NOTRUN "Release archive (touch Logs/ios_archive Logs/ios_request Logs/check_request to make one)"; fi

# --- 3. Source scans ---------------------------------------------------------------------------
SRC="Assets/Game Assets/NeonCore Assets/Plugins Assets/Editor Tools"
sec=$(grep -rIlE "BEGIN (EC |RSA )?PRIVATE KEY|AuthKey_[A-Z0-9]{10}|sk_live_|AKIA[0-9A-Z]{16}|api[_-]?key *[:=] *\"[A-Za-z0-9]{20,}" $SRC 2>/dev/null | grep -v release_gate.sh)
[ -z "$sec" ] && PASS "no secrets or private keys in the source" || FAIL "possible secrets: $sec"
[ -z "$(find . \( -name '*.p8' -o -name '*.p12' -o -name '*.mobileprovision' \) 2>/dev/null | grep -vE '^./(Library|Builds)/' | head -1)" ] && PASS "no certificates, keys or profiles in the project folder (built apps under Builds/ carry their own embedded profile)" || FAIL "certificate/key/profile file inside the project"
net=$(grep -rIlE "UnityWebRequest|\bWWW\(|HttpClient|TcpClient|Socket\(|NSURLSession|Application\.OpenURL" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null)
[ -z "$net" ] && PASS "no networking code (offline game, nothing sent anywhere)" || FAIL "networking code found, privacy answers and docs must change: $net"
photos=$(grep -rIlE "UIImageWriteToSavedPhotosAlbum|PHPhotoLibrary|PHAssetChangeRequest|ALAssetsLibrary|NSPhotoLibrary|ScreenCapture\.CaptureScreenshot|UIActivityViewController|AVCaptureDevice|Microphone\.Start|WebCamTexture" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null)
[ -z "$photos" ] && PASS "no Photos-library, share-sheet, camera or microphone code" || FAIL "media/sharing code found (would need permission strings and privacy answers): $photos"
# Round 6: no notifications (local or push), no microphone, no permission strings written by the build scripts.
notif=$(grep -rIlE "UNUserNotificationCenter|UNNotificationRequest|NotificationServices|Unity\.Notifications|LocalNotification|RegisterForRemoteNotifications|requestAuthorization" Assets/Game Assets/NeonCore Assets/Plugins Assets/Editor 2>/dev/null)
[ -z "$notif" ] && PASS "no notification code (no local or push notifications, no permission prompt)" || FAIL "notification code found (needs a permission prompt and review notes): $notif"
mic=$(grep -rIlE "Microphone\.|AVAudioRecorder|AVAudioSessionCategoryRecord|AVAudioSessionCategoryPlayAndRecord|SFSpeechRecognizer" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null)
[ -z "$mic" ] && PASS "no microphone or speech code (all sound is synthesized output)" || FAIL "microphone/speech code found: $mic"
keys=$(grep -rIoE "NS(PhotoLibrary|PhotoLibraryAdd|Camera|Microphone|UserTracking|SpeechRecognition|Location[A-Za-z]*|Contacts|Calendars|Motion|Bluetooth[A-Za-z]*)UsageDescription" Assets/Editor Assets/Plugins 2>/dev/null | sort -u | tr '\n' ' ')
[ -z "$keys" ] && PASS "build scripts add no permission strings to Info.plist" || FAIL "build scripts write permission strings: $keys"
# Saves stay in the app: UserDefaults keys through SaveBridge (the Swift keys refused), files only in persistentDataPath.
grep -q "IsSwiftKey(key)) return false" Assets/Game/Save/SaveBridge.cs 2>/dev/null && PASS "SaveBridge refuses to write the old Swift app's keys" || FAIL "SaveBridge no longer refuses the Swift keys"
grep -q 'neon.unity.slot{slot}.v1' Assets/Game/UI/UxCore.cs 2>/dev/null && PASS "save slots use the app's own keys (neon.unity.slot1-3.v1)" || FAIL "save slot keys changed: check Assets/Game/UI/UxCore.cs"
bad=""
for f in $(grep -rIlE "File\.(WriteAll|AppendAll|Create|Open|Move|Copy)|FileStream|StreamWriter|Directory\.CreateDirectory" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null); do
  head -1 "$f" | grep -q "^#if UNITY_EDITOR" && continue
  grep -q "persistentDataPath" "$f" || bad="$bad $f"
done
[ -z "$bad" ] && PASS "files are written only under the app's own data folder (persistentDataPath) or by Editor-only code" || FAIL "file writes outside persistentDataPath: $bad"
icl=$(grep -rIlE "NSUbiquitous|iCloud|CloudKit|NSFileManager.*ubiquity|UIDocument" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null)
[ -z "$icl" ] && PASS "no iCloud or document-sharing code (saves stay on this device)" || FAIL "iCloud/document code found: $icl"
iap=$(grep -rIlE "StoreKit|UnityEngine\.Purchasing|SKPaymentQueue|SKProduct" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null)
[ -z "$iap" ] && PASS "no in-app purchase code (the shops take in-game credits only)" || FAIL "purchase code found: $iap"
grep -q 'Path.Combine(Application.persistentDataPath, "Photos")' Assets/Game/Meta/PhotoGallery.cs 2>/dev/null \
  && PASS "photo gallery is in the app's own data folder (persistentDataPath/Photos)" || FAIL "photo gallery location changed: check Assets/Game/Meta/PhotoGallery.cs"
brand=$(grep -rIniE "ferrari|porsche|lamborghini|chevrolet|toyota|honda|ducati|yamaha|kawasaki|\bbmw\b|mercedes|nike|adidas|rockstar|\bgta\b|grand theft|vice city|los santos|liberty city" Assets/Game Assets/NeonCore Tools/vehicles Tools/people 2>/dev/null | grep -v release_gate.sh | grep -v "/Tests/" | head -3)
[ -z "$brand" ] && PASS "no real brand or franchise names in game text or asset generators" || FAIL "brand names: $brand"
# Round 7 social: friendships stay platonic (no dating or romance in the friend systems, the dog or the texts).
rom=$(grep -rIliE "dating|romanc|flirt|girlfriend|boyfriend|\bkiss|sweetheart|valentine|crush on|date night|wedding|marry" Assets/NeonCore/Social Assets/Game/Meta/Social*.cs Assets/Game/UI/Social*.cs Assets/Game/UI/UxCore.cs Assets/Game/Pets 2>/dev/null)
[ -z "$rom" ] && PASS "friends are platonic: no dating or romance words in the social code or the texts" || FAIL "romance/dating wording in: $rom"
# Round 7: the dog is generated in code (no imported model, texture or sound files to license).
pets=$(find Assets/Game/Pets -type f \( -iname '*.fbx' -o -iname '*.obj' -o -iname '*.blend' -o -iname '*.png' -o -iname '*.jpg' -o -iname '*.psd' -o -iname '*.wav' -o -iname '*.mp3' \) 2>/dev/null)
[ -z "$pets" ] && PASS "the dog is procedural (no imported model or texture files in Assets/Game/Pets)" || FAIL "imported pet assets need licence checks: $pets"
# Round 7: photo stickers are drawn into the in-app gallery photo; the sticker code itself writes no files and shares nothing.
stk=$(grep -nE "File\.|Directory\.|ScreenCapture|UIActivity|PHPhotoLibrary|Application\.OpenURL" Assets/Game/UI/SocialPhoto.cs 2>/dev/null)
[ -z "$stk" ] && PASS "photo stickers save only through the in-app gallery (no file, share or Photos code in SocialPhoto.cs)" || FAIL "sticker code touches files or sharing: $stk"
# Round 7: challenges and streaks only ever pay in-game credits (nothing is taken away for a missed day).
take=$(grep -nE "Credits *-=|Charge|Spend" Assets/NeonCore/Social/Challenges.cs 2>/dev/null)
[ -z "$take" ] && PASS "challenge streaks never take credits away (gentle streaks, in-game credits only)" || FAIL "challenge code takes credits: $take"
cs=ProjectSettings/UnityConnectSettings.asset
on=$(grep -E "m_EngineDiagnosticsEnabled: 1|m_EnableCloudDiagnosticsReporting: 1" "$cs"; awk '/UnityAnalyticsSettings:|UnityAdsSettings:|UnityPurchasingSettings:|PerformanceReportingSettings:|InsightsSettings:/{s=$1} /^    m_Enabled: 1/{print s}' "$cs")
[ -z "$on" ] && PASS "Unity analytics, ads, purchasing, diagnostics and reporting all off" || FAIL "Unity services on: $on"

# --- 4. Things only a person can confirm ------------------------------------------------------
MANUAL "fresh install on an iPhone: cold start, drive, get out, walk, punch, get busted, background/foreground"
MANUAL "on an iPhone: rain at night, photo mode capture/delete, a game controller (connect, drive, menus, disconnect), text size at 1.4x"
MANUAL "on an iPhone (round 6): sirens and passing cars pan and pitch past you, echo in a garage, all four stations, instant replay + snapshot, three save slots after a relaunch, Help search with the keyboard"
MANUAL "on an iPhone (round 7 social): invite a friend from Messages and finish a hangout (they walk over, ride along, join in); adopt a dog and watch it trot, run, sit, sniff, ride in the car (front and back seat) and lie at home - look closely at the dog's body and gait; stickers + a frame show in the saved Gallery photo; a challenge toast and the streak line"
MANUAL "App Store Connect: Paid Applications / beta agreement active (external testing needs it)"
MANUAL "App Store Connect: age rating questionnaire matches docs/app-review-notes.md"
MANUAL "App Store Connect: App Privacy = Data Not Collected; privacy policy URL works"
MANUAL "TestFlight: What to Test and Beta App Description updated for this build"

echo
echo "PASS $pass   FAIL $fail   NOT RUN $notrun   MANUAL $manual"
if [ $fail -gt 0 ] || [ $notrun -gt 0 ]; then echo "GATE: FAIL"; exit 1; fi
echo "GATE: CONDITIONAL (automated checks pass; the MANUAL items above are still open)"
exit 0
