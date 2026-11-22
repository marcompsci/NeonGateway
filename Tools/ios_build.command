#!/bin/bash
# Neon Getaway (Unity): build for iPhone and install over the current app (same bundle ID).
#   1. Unity exports the Xcode project to Builds/iOS (manual signing: team X6LZQ3FS36,
#      profile "Neon Getaway Dev" 76558bca-ef0f-41f4-a012-af491bf71026, set by NGBuild.Setup)
#   2. xcodebuild compiles and signs it
#   3. installs and launches on every reachable iPhone, copying the last session's Documents/perf.txt
#      (PerfLog's frame-time report) to Logs/ios/perf.txt and Documents/errors.txt (CrashGuard's error log) to
#      Logs/ios/errors.txt between the install and the launch
# Results: Logs/ios/SUMMARY.txt
cd "$(dirname "$0")/.." || exit 1
pause_end() { [ -z "$NG_NO_PAUSE" ] && read -r -p "Press Return to close." _; }
PROJ="$(pwd)"
OUT="$PROJ/Logs/ios"
mkdir -p "$OUT"; rm -f "$OUT"/*
say() { echo "$@" | tee -a "$OUT/SUMMARY.txt"; }
BUNDLE="com.phoronomicstudios.neongetaway"
WANT="$(grep -m1 m_EditorVersion: ProjectSettings/ProjectVersion.txt | awk '{print $2}')"
UNITY="/Applications/Unity/Hub/Editor/$WANT/Unity.app/Contents/MacOS/Unity"
[ -x "$UNITY" ] || UNITY="$(ls -d /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MacOS/Unity 2>/dev/null | sort -V | tail -1)"
say "Neon Getaway iOS build  $(date)"

say "[1/3] Unity: exporting the Xcode project..."
"$UNITY" -batchmode -nographics -projectPath "$PROJ" -buildTarget iOS -logFile "$OUT/unity.log" \
  -executeMethod NeonGateway.EditorTools.NGBuild.BuildIOS -quit
if ! grep -q "\[NG BuildIOS\] OK" "$OUT/unity.log"; then
  say "      FAILED (Logs/ios/unity.log)"
  grep -E "NG BuildIOS|error CS|Error building|BuildFailedException|Exception" "$OUT/unity.log" | head -20 | tee -a "$OUT/SUMMARY.txt"
  pause_end; exit 1
fi
say "      OK"

say "[2/3] Xcode: compiling and signing..."
xcodebuild -project Builds/iOS/Unity-iPhone.xcodeproj -scheme Unity-iPhone -configuration Release \
  -destination "generic/platform=iOS" -derivedDataPath Builds/DerivedData build > "$OUT/xcodebuild.log" 2>&1
if ! grep -q "BUILD SUCCEEDED" "$OUT/xcodebuild.log"; then
  say "      FAILED (Logs/ios/xcodebuild.log)"
  grep -E "error:|BUILD FAILED" "$OUT/xcodebuild.log" | sort -u | head -20 | tee -a "$OUT/SUMMARY.txt"
  pause_end; exit 1
fi
APP="$(ls -d Builds/DerivedData/Build/Products/Release-iphoneos/*.app 2>/dev/null | head -1)"
say "      OK: $APP"

if [ -f Logs/ios_archive ]; then
  rm -f Logs/ios_archive
  say "[+] Xcode: Release archive (same signing, nothing uploaded)..."
  xcodebuild -project Builds/iOS/Unity-iPhone.xcodeproj -scheme Unity-iPhone -configuration Release \
    -destination "generic/platform=iOS" -derivedDataPath Builds/DerivedData \
    -archivePath Builds/NeonGetaway.xcarchive archive > "$OUT/archive.log" 2>&1
  grep -q "ARCHIVE SUCCEEDED" "$OUT/archive.log" && say "      OK: Builds/NeonGetaway.xcarchive" || say "      FAILED (Logs/ios/archive.log)"
fi
say "[gate] Release gate (Logs/ios/gate.txt)..."
bash Tools/release_gate.sh > "$OUT/gate.txt" 2>&1
grep -E "^(FAIL|NOT RUN)" "$OUT/gate.txt" | sed 's/^/      /' | tee -a "$OUT/SUMMARY.txt"
say "      $(grep -E '^PASS [0-9]' "$OUT/gate.txt")  $(grep '^GATE:' "$OUT/gate.txt")"

if [ -f Logs/ios_noinstall ]; then rm -f Logs/ios_noinstall; say "[3/3] Skipped install (build check only)."; say "DONE."; pause_end; exit 0; fi
say "[3/3] Installing..."
xcrun devicectl list devices --json-output "$OUT/devices.json" > "$OUT/devices.txt" 2>&1
DEV_IDS=$(/usr/bin/python3 - "$OUT/devices.json" <<'PY'
import json, sys
try: devices = json.load(open(sys.argv[1]))["result"]["devices"]
except Exception: devices = []
rank = {"connected": 0, "disconnected": 1}
phones = [d for d in devices if d.get("hardwareProperties", {}).get("platform") == "iOS"
          and d.get("connectionProperties", {}).get("tunnelState") in rank]
phones.sort(key=lambda d: rank[d["connectionProperties"]["tunnelState"]])
print(" ".join(d["identifier"] for d in phones))
PY
)
say "      devices: ${DEV_IDS:-none reachable}"
: > "$OUT/install.log"
PERF_DONE=""
# Round 7: the last play session's frame-time report (PerfLog writes Documents/perf.txt on pause/background and once a
# minute). Installing an update keeps the app's data container, so it is copied after the install and before the new
# build launches (a launch starts a fresh report). Absent on a first install or before any play: "no perf.txt yet".
pull_perf() {
  [ -n "$PERF_DONE" ] && return
  if xcrun devicectl device copy from --device "$1" --domain-type appDataContainer --domain-identifier "$BUNDLE" \
       --source Documents/perf.txt --destination Logs/ios/perf.txt > "$OUT/perf_copy.log" 2>&1 && [ -s Logs/ios/perf.txt ]; then
    PERF_DONE=1
    say "      perf.txt copied from $1 (Logs/ios/perf.txt): $(grep -m1 '^session' Logs/ios/perf.txt | cut -c14-)"
  else
    say "      no perf.txt yet on $1"
  fi
  # Round 8: the in-app error log (CrashGuard writes Documents/errors.txt; it never leaves the phone otherwise).
  if xcrun devicectl device copy from --device "$1" --domain-type appDataContainer --domain-identifier "$BUNDLE" \
       --source Documents/errors.txt --destination Logs/ios/errors.txt > "$OUT/errors_copy.log" 2>&1 && [ -s Logs/ios/errors.txt ]; then
    say "      errors.txt copied (Logs/ios/errors.txt): $(grep -c '^20' Logs/ios/errors.txt) entries"
  else
    rm -f Logs/ios/errors.txt
    say "      no errors.txt on $1 (nothing logged)"
  fi
}
for D in $DEV_IDS; do
  if xcrun devicectl device install app --device "$D" "$APP" >> "$OUT/install.log" 2>&1; then
    say "      installed on $D"
    pull_perf "$D"
    xcrun devicectl device process launch --device "$D" --terminate-existing "$BUNDLE" > "$OUT/launch.log" 2>&1
    say "      launch exit $? (fails if the phone is locked)"
  else
    say "      install FAILED on $D: $(grep -m1 -iE 'error' "$OUT/install.log" | tail -c 200)"
    pull_perf "$D"
  fi
done
say "DONE."
pause_end
