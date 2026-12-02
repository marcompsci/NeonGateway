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
  newest_src=$(find Assets Tools -type f \( -name '*.cs' -o -name '*.bytes' -o -name '*.mm' -o -path '*/Localization/*.txt' \) -newer "$S" | head -1)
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
  # Round 8 UX: one smoke line per area (Assets/Game/Meta/UxSmoke8.cs).
  missing=""
  for area in "app unlocks" "notification centre" "controller remap" haptics spanish; do
    grep -q "\[NG Smoke\] $area ok" "$S" || missing="$missing [$area]"
  done
  [ -z "$missing" ] && PASS "smoke test round 8 UX: app unlock + toast + intro, notification centre collects and opens, remap swap/save/reset, haptic intensity + categories, Spanish and back" || FAIL "round-8 UX smoke areas missing from $S:$missing"
  # Round 8 performance (Assets/Game/Render/PerfSmoke.cs).
  missing=""
  for area in prewarm "hitch journal" "crash guard" "atomic save" "battery saver"; do
    grep -q "\[NG Smoke\] $area ok" "$S" || missing="$missing [$area]"
  done
  [ -z "$missing" ] && PASS "smoke test round 8 performance: shader prewarm, hitch journal, crash guard, atomic saves, battery saver" || FAIL "round-8 performance smoke areas missing from $S:$missing"
  # Round 9 Game Center (Assets/Game/Meta/GameCenterSmoke9.cs, on the mock: no Apple, no network).
  missing=""
  for area in "game center catalog" "game center signed out" "game center sign-in" "game center score submit" "game center achievement report" "game center dashboard" "game center offline"; do
    grep -q "\[NG Smoke\] $area ok" "$S" || missing="$missing [$area]"
  done
  [ -z "$missing" ] && PASS "smoke test round 9 Game Center (mock): catalog valid, signed-out play, one sign-in per launch, scores, achievements + banner, dashboard, offline retry" || FAIL "round-9 Game Center smoke areas missing from $S:$missing"
  # Round 10 cash top-ups + Game Center racing (Assets/Game/Meta/StoreSmoke10.cs, on mocks: no Apple, no network).
  missing=""
  for area in "store off" "store blocked" "store purchase" "store cancel" "store replay" "store waits for save" "store settings" "game center racing"; do
    grep -q "\[NG Smoke\] $area ok" "$S" || missing="$missing [$area]"
  done
  [ -z "$missing" ] && PASS "smoke test round 10 store + racing (mocks): earn-only sheet, no offer while racing, buy saved then finished, cancel/fail/Ask to Buy, replay without double grant, held until the save loads, Settings row, racing boards + own rank" || FAIL "round-10 store/racing smoke areas missing from $S:$missing"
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
  # Round 9: Game Center is the only capability, and only when Logs/enable_game_center was there for the build.
  gcent=$(find "$X" -name '*.entitlements' -maxdepth 3 2>/dev/null | xargs grep -l "com.apple.developer.game-center" 2>/dev/null)
  gcplist=$(pl NGGameCenter)
  if [ -f Logs/enable_game_center ]; then
    [ -n "$gcent" ] && [ "$gcplist" = "true" ] && PASS "Game Center ON for this build: entitlement in $gcent and Info.plist NGGameCenter = YES (flag Logs/enable_game_center)" \
      || FAIL "Logs/enable_game_center is set but the export has entitlement='${gcent:-none}', NGGameCenter='${gcplist:-missing}': rebuild"
    MANUAL "Game Center: the signing profiles (Neon Getaway Dev and the App Store one) include com.apple.developer.game-center, and every leaderboard/achievement in docs/GAME_CENTER_SETUP.md exists in App Store Connect and is added to this version"
  else
    [ -z "$gcent" ] && [ "$gcplist" != "true" ] && PASS "Game Center off for this build (no flag file, no entitlement, NGGameCenter = NO)" \
      || FAIL "Game Center entitlement or NGGameCenter = YES present without Logs/enable_game_center: entitlement='${gcent:-none}', NGGameCenter='${gcplist:-missing}'"
  fi
  # Round 10: cash top-ups (in-app purchases) only when Logs/enable_iap was there for the build: Info.plist NGStore,
  # StoreKit.framework and the NG_STOREKIT=1 define (NGStore.mm compiles its store code only with it) must all agree.
  PBX="$X/Unity-iPhone.xcodeproj/project.pbxproj"
  iapplist=$(pl NGStore)
  skfw=$(grep -c "StoreKit.framework in Frameworks" "$PBX" 2>/dev/null)
  skdef=$(grep -c "NG_STOREKIT=1" "$PBX" 2>/dev/null)
  if [ -f Logs/enable_iap ]; then
    [ "$iapplist" = "true" ] && [ "${skfw:-0}" -gt 0 ] && [ "${skdef:-0}" -gt 0 ] && PASS "purchases ON for this build: NGStore = YES, StoreKit linked, NG_STOREKIT=1 (flag Logs/enable_iap)" \
      || FAIL "Logs/enable_iap is set but the export has NGStore='${iapplist:-missing}', StoreKit links=${skfw:-0}, NG_STOREKIT defines=${skdef:-0}: rebuild"
    MANUAL "In-App Purchases: every product in docs/IAP_SETUP.md exists in App Store Connect (Ready to Submit), is attached to this app version, and the Paid Applications agreement + banking/tax are active"
  else
    [ "$iapplist" != "true" ] && [ "${skfw:-0}" = "0" ] && [ "${skdef:-0}" = "0" ] && PASS "purchases off for this build (no flag file: NGStore = NO, no StoreKit, no NG_STOREKIT)" \
      || FAIL "purchase pieces present without Logs/enable_iap: NGStore='${iapplist:-missing}', StoreKit links=${skfw:-0}, NG_STOREKIT defines=${skdef:-0}"
  fi
  other=$(find "$X" -name '*.entitlements' -maxdepth 3 2>/dev/null | xargs grep -ohE "<key>[^<]+</key>" 2>/dev/null | sed 's/<[^>]*>//g' | grep -vE "^com\.apple\.developer\.game-center$" | sort -u | tr '\n' ' ')
  [ -z "$other" ] && PASS "no entitlements besides Game Center" || MANUAL "other entitlements in the export, check each: $other"
  ent=$(find "$X" -name '*.entitlements' -maxdepth 3 2>/dev/null | xargs grep -lE "aps-environment|icloud|ubiquity" 2>/dev/null)
  [ -z "$ent" ] && PASS "no push-notification or iCloud entitlements" || FAIL "entitlements ask for push/iCloud: $ent"
  # Round 8: Spanish is in the game; the App Store lists a language only if the binary declares it.
  if /usr/libexec/PlistBuddy -c "Print :CFBundleLocalizations" "$PLIST" 2>/dev/null | grep -qx " *es"; then PASS "Info.plist declares the Spanish localization (CFBundleLocalizations has es)"
  else MANUAL "Info.plist has no CFBundleLocalizations with es: the game is in Spanish but the App Store won't list Spanish until the iOS post-process adds it (en, es)"; fi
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
  # Round 10: what the archived binary really links (StoreKit only with the purchases flag).
  UFW="$APPP/Frameworks/UnityFramework.framework/UnityFramework"
  if [ -f "$UFW" ]; then
    sklink=$(otool -L "$UFW" 2>/dev/null | grep -c "StoreKit.framework")
    if [ -f Logs/enable_iap ]; then [ "${sklink:-0}" -gt 0 ] && PASS "archived UnityFramework links StoreKit (purchases build)" || FAIL "purchases flag set but the archived UnityFramework doesn't link StoreKit"
    else [ "${sklink:-0}" = "0" ] && PASS "archived UnityFramework does not link StoreKit (no purchases in this build)" || FAIL "archived UnityFramework links StoreKit without Logs/enable_iap"; fi
  else NOTRUN "UnityFramework binary not found in the archive ($UFW)"; fi
else NOTRUN "Release archive (touch Logs/ios_archive Logs/ios_request Logs/check_request to make one)"; fi

# --- 3. Source scans ---------------------------------------------------------------------------
SRC="Assets/Game Assets/NeonCore Assets/Plugins Assets/Editor Tools"
sec=$(grep -rIlE "BEGIN (EC |RSA )?PRIVATE KEY|AuthKey_[A-Z0-9]{10}|sk_live_|AKIA[0-9A-Z]{16}|api[_-]?key *[:=] *\"[A-Za-z0-9]{20,}" $SRC 2>/dev/null | grep -v release_gate.sh)
[ -z "$sec" ] && PASS "no secrets or private keys in the source" || FAIL "possible secrets: $sec"
[ -z "$(find . \( -name '*.p8' -o -name '*.p12' -o -name '*.mobileprovision' \) 2>/dev/null | grep -vE '^./(Library|Builds)/' | head -1)" ] && PASS "no certificates, keys or profiles in the project folder (built apps under Builds/ carry their own embedded profile)" || FAIL "certificate/key/profile file inside the project"
# Round 9: Game Center (GameKit, Apple's service) is the only online code. Everything else stays offline.
# Round 10: the App Store purchase calls (StoreKit, Apple's service) are allowed too, only in NGStore.mm (checked below).
net=$(grep -rIlE "UnityWebRequest|\bWWW\(|HttpClient|WebClient|HttpWebRequest|WebRequest\.Create|TcpClient|UdpClient|TcpListener|Socket\(|System\.Net\.Sockets|NSURLSession|NSURLConnection|NSURLRequest|CFStreamCreatePairWith|CFHTTP|nw_connection|NWConnection|getaddrinfo|NSNetService|MultipeerConnectivity|MCSession|WKWebView|UIWebView|SFSafariViewController|ASWebAuthenticationSession|Application\.OpenURL|openURL:|Unity\.Services|UnityEngine\.Analytics|UnityEngine\.Networking" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null)
[ -z "$net" ] && PASS "no networking code besides Game Center (no web requests, sockets, web views, URL opening or analytics)" || FAIL "networking code found, privacy answers and docs must change: $net"
gk=$(grep -rIlE "GameKit|GKLocalPlayer|GKLeaderboard|GKAchievement|GKGameCenter|GKAccessPoint" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null | grep -vE "^Assets/Plugins/iOS/NGGameCenter\.mm$|^Assets/Game/Online/")
[ -z "$gk" ] && PASS "GameKit is used only by the Game Center bridge (Plugins/iOS/NGGameCenter.mm, Game/Online)" || FAIL "GameKit used outside the Game Center bridge: $gk"
gkx=$(grep -rIlE "GKMatch|GKMatchmaker|GKVoiceChat|GKTurnBased|GKGameSession|loadFriends|loadRecentPlayers|GKFriendRequest|NSGKFriendListUsageDescription|GKSavedGame|fetchSavedGames|loadEntriesForPlayerScope|GKLeaderboardPlayerScopeFriendsOnly|loadScoresWithCompletionHandler|GKLeaderboardSet" Assets/Game Assets/NeonCore Assets/Plugins Assets/Editor 2>/dev/null)
[ -z "$gkx" ] && PASS "Game Center limited to sign-in, scores, achievements, Apple's screens and the player's own rank (no multiplayer, voice chat, friends list, cloud saves or other players' scores)" || FAIL "Game Center features beyond leaderboards/achievements/own rank: $gkx"
# Round 10: the local player's own rank only: loadEntriesForPlayers, only in NGGameCenter.mm, only for the local player.
le=$(grep -rIlE "loadEntries" Assets/Game Assets/NeonCore Assets/Plugins Assets/Editor 2>/dev/null | grep -vE "^Assets/Plugins/iOS/NGGameCenter\.mm$")
lecalls=$(grep -vE "^ *//" Assets/Plugins/iOS/NGGameCenter.mm 2>/dev/null | grep -cE "loadEntries")
lelocal=$(grep -cE "loadEntriesForPlayers:@\[\[GKLocalPlayer localPlayer\]\]" Assets/Plugins/iOS/NGGameCenter.mm 2>/dev/null)
[ -z "$le" ] && [ "${lecalls:-0}" = "${lelocal:-0}" ] && PASS "leaderboard reads are the local player's own entry only (loadEntriesForPlayers with the local player, ${lelocal:-0} call in NGGameCenter.mm)" || FAIL "leaderboard entries read beyond the local player: outside=${le:-none}, calls=${lecalls:-0}, local-only=${lelocal:-0}"
gcids=$(grep -ohE 'new Gc(Leaderboard|Achievement)\("[A-Za-z0-9]+",' Assets/Game/Online/GameCenterCatalog.cs 2>/dev/null | sed -E 's/.*\("//; s/",$//' | sort -u)
if [ -z "$gcids" ]; then FAIL "Game Center catalog not found (Assets/Game/Online/GameCenterCatalog.cs)"
else
  gcmiss=""
  for k in $gcids; do grep -qE "neongetaway\.(leaderboard|achievement)\.$k\b" docs/GAME_CENTER_SETUP.md 2>/dev/null || gcmiss="$gcmiss $k"; done
  # Round 10: the per-region racing boards are built in a loop: sprint<Region> and circuit<Region> for every race region.
  for r in $(grep -oE 'new GcRaceRegion\("[a-zA-Z]+"' Assets/Game/Online/GameCenterCatalog.cs | sed -E 's/.*\("//; s/"$//'); do
    R="$(echo ${r:0:1} | tr a-z A-Z)${r:1}"
    for k in sprint$R circuit$R; do gcids="$gcids $k"; grep -qE "neongetaway\.leaderboard\.$k\b" docs/GAME_CENTER_SETUP.md 2>/dev/null || gcmiss="$gcmiss $k"; done
  done
  [ -z "$gcmiss" ] && PASS "every Game Center ID in the code is in docs/GAME_CENTER_SETUP.md ($(echo $gcids | wc -w | tr -d ' ') IDs)" || FAIL "Game Center IDs missing from docs/GAME_CENTER_SETUP.md:$gcmiss"
fi
photos=$(grep -rIlE "UIImageWriteToSavedPhotosAlbum|PHPhotoLibrary|PHAssetChangeRequest|ALAssetsLibrary|NSPhotoLibrary|ScreenCapture\.CaptureScreenshot|UIActivityViewController|AVCaptureDevice|Microphone\.Start|WebCamTexture" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null)
[ -z "$photos" ] && PASS "no Photos-library, share-sheet, camera or microphone code" || FAIL "media/sharing code found (would need permission strings and privacy answers): $photos"
# Round 6: no notifications (local or push), no microphone, no permission strings written by the build scripts.
notif=$(grep -rIlE "UNUserNotificationCenter|UNNotificationRequest|NotificationServices|Unity\.Notifications|LocalNotification|RegisterForRemoteNotifications|requestAuthorization" Assets/Game Assets/NeonCore Assets/Plugins Assets/Editor 2>/dev/null)
[ -z "$notif" ] && PASS "no notification code (no local or push notifications, no permission prompt)" || FAIL "notification code found (needs a permission prompt and review notes): $notif"
# Round 8: the phone's notification centre is in-game only. No UserNotifications framework, no authorization request,
# no remote-notification registration anywhere (C#, the iOS plugins or the build scripts).
un=$(grep -rIlE "UserNotifications|UNMutableNotificationContent|UNAuthorizationOption|UIUserNotificationSettings|registerForRemoteNotifications|registerUserNotificationSettings|UNNotificationTrigger|UNTimeIntervalNotificationTrigger" Assets/Game Assets/NeonCore Assets/Plugins Assets/Editor 2>/dev/null)
[ -z "$un" ] && PASS "the notification centre is in-game only (no UserNotifications framework, authorization or remote registration)" || FAIL "system notification code found: $un"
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
# Round 10: purchases (optional consumable cash top-ups) talk to Apple only through Plugins/iOS/NGStore.mm, whose store code
# is compiled only with NG_STOREKIT=1 (the Logs/enable_iap flag). No Unity IAP package, no receipt upload, no random rewards.
iap=$(grep -rIlE "StoreKit|SKPaymentQueue|SKProduct|SKPayment|SKReceipt|AppStore\.sync|Transaction\.updates" Assets/Game Assets/NeonCore Assets/Plugins 2>/dev/null | grep -vE "^Assets/Plugins/iOS/NGStore\.mm$")
[ -z "$iap" ] && PASS "App Store purchase calls only in Plugins/iOS/NGStore.mm" || FAIL "purchase code outside NGStore.mm: $iap"
uiap=$(grep -rIlE "UnityEngine\.Purchasing|Unity\.Services|com\.unity\.purchasing" Assets Packages/manifest.json 2>/dev/null)
[ -z "$uiap" ] && PASS "no Unity IAP / Unity services package" || FAIL "Unity purchasing/services found: $uiap"
grep -qE "^#if defined\(NG_STOREKIT\) && NG_STOREKIT" Assets/Plugins/iOS/NGStore.mm 2>/dev/null && [ "$(grep -n '#import <StoreKit' Assets/Plugins/iOS/NGStore.mm | cut -d: -f1)" -gt "$(grep -n '^#if defined(NG_STOREKIT)' Assets/Plugins/iOS/NGStore.mm | cut -d: -f1)" ] 2>/dev/null \
  && PASS "NGStore.mm imports StoreKit only inside #if NG_STOREKIT (a build without the flag has no purchase code)" || FAIL "NGStore.mm store code is not behind NG_STOREKIT"
rcpt=$(grep -nE "appStoreReceiptURL|NSURL|receipt" Assets/Plugins/iOS/NGStore.mm 2>/dev/null | grep -v "^ *[0-9]*: *//" | grep -viE "//.*receipt")
[ -z "$rcpt" ] && PASS "no receipt reading or upload (Apple verifies; nothing sent to us)" || FAIL "receipt/URL code in NGStore.mm: $rcpt"
lb=$(grep -nE "Random|UnityEngine\.Random|System\.Random|NextDouble|Roll\(" Assets/Game/Store/*.cs Assets/NeonCore/Store/*.cs 2>/dev/null)
[ -z "$lb" ] && PASS "cash top-ups are fixed amounts (no random rewards for money in the store code)" || FAIL "randomness in the store code (loot-box risk): $lb"
iapids=$(grep -oE 'Prefix \+ "[a-z0-9]+"' Assets/NeonCore/Store/CashStore.cs 2>/dev/null | sed -E 's/.*"([a-z0-9]+)"/\1/')
if [ -z "$iapids" ]; then FAIL "cash packs not found (Assets/NeonCore/Store/CashStore.cs)"
else
  iapmiss=""
  for k in $iapids; do grep -q "com.phoronomicstudios.neongetaway.cash.$k" docs/IAP_SETUP.md 2>/dev/null || iapmiss="$iapmiss $k"; done
  [ -z "$iapmiss" ] && PASS "every cash pack product id is in docs/IAP_SETUP.md ($(echo $iapids | wc -w | tr -d ' ') products)" || FAIL "product ids missing from docs/IAP_SETUP.md:$iapmiss"
fi
# Purchase prompts never while driving or racing: the store refuses while StoreService.IsBlocked (on foot, no job, no race).
grep -q "if (!g.City.IsOnFoot && !inGarageBay) return true;" Assets/Game/Store/NativeStore.cs 2>/dev/null && grep -q "StoreService.IsBlocked" Assets/Game/Store/CashTopUpSheet.cs 2>/dev/null \
  && PASS "no purchase prompt while driving, on a job or racing; only on foot or parked in a garage bay with the garage open (StoreRunner.Blocked + CashTopUpSheet)" || FAIL "the driving/racing guard on purchases changed: check Store/NativeStore.cs and Store/CashTopUpSheet.cs"
grep -q 'Path.Combine(Application.persistentDataPath, "Photos")' Assets/Game/Meta/PhotoGallery.cs 2>/dev/null \
  && PASS "photo gallery is in the app's own data folder (persistentDataPath/Photos)" || FAIL "photo gallery location changed: check Assets/Game/Meta/PhotoGallery.cs"
# Round 9: other games and studios, car/bike makers, watch and gun makers, real gang names and real drug names.
# Word-bounded where a short name could be part of an ordinary word. This file and the tests are left out.
banned="ferrari|porsche|lamborghini|chevrolet|toyota|honda|\bducati|yamaha|kawasaki|\bbmw\b|mercedes|\bnike\b|adidas|rockstar|\bgta\b|grand theft|vice city|los santos|liberty city|red dead|need for speed|\brolex|audemars|piguet|patek philippe|\btesla\b|mclaren|bugatti|\bglock|beretta|\bcolt\b|smith ?& ?wesson|sig sauer|kalashnikov|\bak-?47\b|\buzi\b|harley.davidson|dead ?eye|eagle ?eye|\bnissan\b|\bford\b|\baudi\b|\bbloods\b|\bcrips\b|cocaine|heroin|\bmeth\b|fentanyl"
# Round 10: racing games and their mode names, tyre/parts/seat makers and more car makers (word-bounded where needed;
# "asphalt" alone is an ordinary road word, "CarX" an ordinary variable name).
banned="$banned|asphalt ?(8|9|legends)|carx (drift|street|racing)|real racing|gran turismo|\bforza\b|midnight club|burnout paradise|\bthe crew ?2|dirt rally|\bjuiced\b|most wanted|blacklist|heat level|\bpirelli|michelin|bridgestone|goodyear|\bbrembo|\brecaro|\bsparco\b|\benkei\b|\bgreddy\b|\bhks\b|\bsubaru|\bmazda|mitsubishi|\blexus\b|koenigsegg|\bpagani\b|maserati|aston martin|\bbentley|rolls.royce|volkswagen|hyundai|\bkia\b|\bchevy\b|\bcamaro\b|corvette|\bnismo\b|\bacura\b|\binfiniti\b"
brand=$(grep -rIniE "$banned" Assets/Game Assets/NeonCore Assets/Plugins Assets/Editor Tools 2>/dev/null | grep -v "release_gate.sh" | grep -v "/Tests/" | head -3)
[ -z "$brand" ] && PASS "no real brand, franchise, studio, watch/gun maker, gang or drug names in game code, text tables or asset generators" || FAIL "real names: $brand"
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
# Round 8: localization tables are plain data: only .txt files, every line a comment or "English = Translation",
# the same {n} placeholders on both sides, no links, markup or code. Long Spanish strings are listed for a look.
LOCDIR=Assets/Game/Localization/Resources
if [ ! -d "$LOCDIR" ]; then FAIL "localization tables missing ($LOCDIR)"
else
  other=$(find "$LOCDIR" -type f ! -name '*.txt' ! -name '*.meta' 2>/dev/null)
  [ -z "$other" ] && PASS "localization folder holds text tables only" || FAIL "non-table files in $LOCDIR: $other"
  locout=$(/usr/bin/env python3 -I - "$LOCDIR" <<'PYEOF'
import os, re, sys
root = sys.argv[1]
bad, long_, n = [], [], 0
ph = lambda s: sorted(set(re.findall(r"\{(\d+)\}", s)))
for dp, _, fs in os.walk(root):
    for f in fs:
        if not f.endswith(".txt"): continue
        path = os.path.join(dp, f)
        for i, line in enumerate(open(path, encoding="utf-8").read().split("\n"), 1):
            line = line.rstrip("\r")
            if not line or line.startswith("#"): continue
            if " = " not in line: bad.append(f"{f}:{i} not 'English = Translation'"); continue
            k, v = line.split(" = ", 1)
            n += 1
            if not k.strip() or not v.strip(): bad.append(f"{f}:{i} empty side")
            if ph(k) != ph(v): bad.append(f"{f}:{i} placeholders differ")
            if re.search(r"https?:|://|<script|<\?|\$\{|\beval\(|\bfunction\b|;\s*$", v): bad.append(f"{f}:{i} looks like code or a link")
            if len(k) <= 30 and len(v) > max(len(k) * 1.6, len(k) + 8): long_.append(f"{k} -> {v}")
print(f"ENTRIES {n}")
for b in bad: print("BAD " + b)
for l in long_: print("LONG " + l)
PYEOF
)
  entries=$(echo "$locout" | awk '/^ENTRIES/{print $2}')
  badl=$(echo "$locout" | grep "^BAD" | head -5 | tr '\n' ';')
  [ -n "$entries" ] && [ -z "$badl" ] && PASS "localization tables parse as plain data ($entries entries, placeholders match, no code or links)" || FAIL "localization tables: ${badl:-could not be checked (python3)}"
  longn=$(echo "$locout" | grep -c "^LONG")
  [ "$longn" = "0" ] || MANUAL "$longn short Spanish strings are over 1.6x their English length: check they fit on screen ($(echo "$locout" | grep "^LONG" | head -3 | sed 's/^LONG //' | tr '\n' ';'))"
fi
cs=ProjectSettings/UnityConnectSettings.asset
if [ ! -f "$cs" ]; then NOTRUN "Unity services check ($cs missing)"; else
on=$(grep -E "m_EngineDiagnosticsEnabled: 1|m_EnableCloudDiagnosticsReporting: 1" "$cs"; awk '/UnityAnalyticsSettings:|UnityAdsSettings:|UnityPurchasingSettings:|PerformanceReportingSettings:|InsightsSettings:/{s=$1} /^    m_Enabled: 1/{print s}' "$cs")
[ -z "$on" ] && PASS "Unity analytics, ads, purchasing, diagnostics and reporting all off" || FAIL "Unity services on: $on"
fi

# --- 4. Things only a person can confirm ------------------------------------------------------
MANUAL "fresh install on an iPhone: cold start, drive, get out, walk, punch, get busted, background/foreground"
MANUAL "on an iPhone: rain at night, photo mode capture/delete, a game controller (connect, drive, menus, disconnect), text size at 1.4x"
MANUAL "on an iPhone (round 6): sirens and passing cars pan and pitch past you, echo in a garage, all four stations, instant replay + snapshot, three save slots after a relaunch, Help search with the keyboard"
MANUAL "on an iPhone (round 7 social): invite a friend from Messages and finish a hangout (they walk over, ride along, join in); adopt a dog and watch it trot, run, sit, sniff, ride in the car (front and back seat) and lie at home - look closely at the dog's body and gait; stickers + a frame show in the saved Gallery photo; a challenge toast and the streak line"
MANUAL "on an iPhone (round 8): fresh install shows only the everyday apps and unlocks more (toast + intro card); the bell and a swipe down on the phone's top bar open the notification centre; remap with a real controller (press-to-set, swap, reset); haptics Light vs Full and each category on the device; touch button size/opacity"
MANUAL "Spanish at 1334x750 (iPhone SE/8 landscape) and on a notch iPhone: title, pause, every settings row, phone tiles, notification centre, remap screen, help chips, results, toasts and controller hints fit without overflow or clipping"
MANUAL "App Store Connect: add the Spanish (Mexico) localization (name, subtitle, description, keywords, What's New, screenshots) once the binary declares es"
MANUAL "App Store Connect: Paid Applications / beta agreement active (external testing needs it)"
MANUAL "App Store Connect: age rating questionnaire matches docs/app-review-notes.md (round 9: 18+; realistic violence and guns now frequent)"
MANUAL "App Store Connect: App Privacy = Data Not Collected (Game Center data and purchases go to Apple, not to us: docs/GAME_CENTER_SETUP.md section 7, docs/IAP_SETUP.md); privacy policy URL works and mentions Game Center and in-app purchases"
MANUAL "on an iPhone (round 10, purchases build only, Sandbox account): short for a repair shows the sheet with App Store prices; buy (Apple's sheet) adds the cash once; cancel adds nothing; kill the app between Apple's confirm and the toast, relaunch: the cash arrives once; Screen Time 'In-app Purchases: Don't Allow' shows the earn-only sheet; no sheet ever while driving or racing"
MANUAL "on an iPhone (round 9, Game Center build only): sign-in sheet at most once per launch, Settings › Game Center shows the name, a score and an achievement banner arrive in the sandbox, airplane mode doesn't stop play"
MANUAL "TestFlight: What to Test and Beta App Description updated for this build"

echo
echo "PASS $pass   FAIL $fail   NOT RUN $notrun   MANUAL $manual"
if [ $fail -gt 0 ] || [ $notrun -gt 0 ]; then echo "GATE: FAIL"; exit 1; fi
echo "GATE: CONDITIONAL (automated checks pass; the MANUAL items above are still open)"
exit 0
