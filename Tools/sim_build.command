#!/bin/bash
# Neon Getaway (Unity), round 10: build for the iPhone simulator and run the automatic tour on an iPhone 17 Pro.
#   1. Unity exports Builds/iOSSim (simulator SDK + NG_SIMTOUR define: Meta/SimTour.cs, never in device builds)
#   2. xcodebuild for the simulator (no signing)
#   3. boots an "iPhone 17 Pro" simulator (creates "NG iPhone 17 Pro" if there isn't one), installs, launches, takes a
#      screenshot every 4 s while the tour runs (up to 4 min), then copies the tour log, perf.txt and errors.txt
# Triggered by Logs/sim_request riding along with Logs/check_request (see unity_check.command).
# Results: Logs/sim/SUMMARY.txt, Logs/sim/shots/*.png, Logs/sim/tour.txt
cd "$(dirname "$0")/.." || exit 1
PROJ="$(pwd)"
OUT="$PROJ/Logs/sim"
mkdir -p "$OUT/shots"; rm -f "$OUT"/*.txt "$OUT"/*.log "$OUT"/shots/*.png
say() { echo "$@" | tee -a "$OUT/SUMMARY.txt"; }
BUNDLE="com.phoronomicstudios.neongetaway"
WANT="$(grep -m1 m_EditorVersion: ProjectSettings/ProjectVersion.txt | awk '{print $2}')"
UNITY="/Applications/Unity/Hub/Editor/$WANT/Unity.app/Contents/MacOS/Unity"
[ -x "$UNITY" ] || UNITY="$(ls -d /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MacOS/Unity 2>/dev/null | sort -V | tail -1)"
say "Neon Getaway simulator run  $(date)"

# Logs/sim_reuse: run the tour again on the last simulator build (no Unity/Xcode build).
REUSE=""
if [ -f Logs/sim_reuse ]; then rm -f Logs/sim_reuse; ls -d Builds/DerivedDataSim/Build/Products/Release-iphonesimulator/*.app > /dev/null 2>&1 && REUSE=1; fi
if [ -n "$REUSE" ]; then
  say "[1-2/4] Reusing the last simulator build"
else
say "[1/4] Unity: exporting the simulator Xcode project..."
"$UNITY" -batchmode -nographics -projectPath "$PROJ" -buildTarget iOS -logFile "$OUT/unity.log" \
  -executeMethod NeonGateway.EditorTools.NGBuild.BuildIOSSimulator -quit
if ! grep -q "\[NG BuildIOSSim\] OK" "$OUT/unity.log"; then
  say "      FAILED (Logs/sim/unity.log)"
  grep -E "NG BuildIOSSim|error CS|Error building|BuildFailedException|Exception" "$OUT/unity.log" | head -20 | tee -a "$OUT/SUMMARY.txt"
  say "DONE."; exit 1
fi
say "      OK"

say "[2/4] Xcode: compiling for the simulator..."
xcodebuild -project Builds/iOSSim/Unity-iPhone.xcodeproj -scheme Unity-iPhone -configuration Release \
  -sdk iphonesimulator -destination "generic/platform=iOS Simulator" -derivedDataPath Builds/DerivedDataSim \
  CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO build > "$OUT/xcodebuild.log" 2>&1
if ! grep -q "BUILD SUCCEEDED" "$OUT/xcodebuild.log"; then
  say "      FAILED (Logs/sim/xcodebuild.log)"
  grep -E "error:|BUILD FAILED" "$OUT/xcodebuild.log" | sort -u | head -20 | tee -a "$OUT/SUMMARY.txt"
  say "DONE."; exit 1
fi
fi
APP="$(ls -d Builds/DerivedDataSim/Build/Products/Release-iphonesimulator/*.app 2>/dev/null | head -1)"
say "      OK: $APP"

say "[3/4] Simulator: iPhone 17 Pro..."
UDID=$(xcrun simctl list devices available -j | /usr/bin/python3 -c '
import json, sys
d = json.load(sys.stdin)["devices"]
best = None
for rt, devs in d.items():
    if "iOS" not in rt: continue
    for x in devs:
        if x["name"] in ("iPhone 17 Pro", "NG iPhone 17 Pro"):
            if best is None or rt > best[0]: best = (rt, x["udid"])
print(best[1] if best else "")')
if [ -z "$UDID" ]; then
  RT=$(xcrun simctl list runtimes -j | /usr/bin/python3 -c '
import json, sys
r = [x for x in json.load(sys.stdin)["runtimes"] if x.get("platform") == "iOS" and x.get("isAvailable")]
print(sorted(r, key=lambda x: x["version"])[-1]["identifier"] if r else "")')
  DT=$(xcrun simctl list devicetypes -j | /usr/bin/python3 -c '
import json, sys
t = [x for x in json.load(sys.stdin)["devicetypes"] if x["name"] == "iPhone 17 Pro"]
print(t[0]["identifier"] if t else "")')
  if [ -n "$RT" ] && [ -n "$DT" ]; then UDID=$(xcrun simctl create "NG iPhone 17 Pro" "$DT" "$RT"); fi
fi
if [ -z "$UDID" ]; then say "      FAILED: no iPhone 17 Pro simulator or runtime (Xcode > Settings > Platforms)"; say "DONE."; exit 1; fi
say "      device $UDID"
xcrun simctl boot "$UDID" > /dev/null 2>&1
xcrun simctl bootstatus "$UDID" -b > "$OUT/boot.log" 2>&1
xcrun simctl ui "$UDID" appearance dark > /dev/null 2>&1
xcrun simctl uninstall "$UDID" "$BUNDLE" > /dev/null 2>&1
if ! xcrun simctl install "$UDID" "$APP" > "$OUT/install.log" 2>&1; then
  say "      install FAILED: $(tail -c 300 "$OUT/install.log")"; say "DONE."; exit 1
fi
say "      installed"

say "[4/4] Tour (landscape, screenshots every 4 s)..."
# Landscape: the game is landscape-only; rotate the simulator window's device.
osascript -e 'tell application "Simulator" to activate' > /dev/null 2>&1
# --console-pty keeps the app's stdout/stderr (Unity's log, Metal validation messages) in Logs/sim/console.log.
xcrun simctl launch --console-pty --terminate-running-process "$UDID" "$BUNDLE" > "$OUT/console.log" 2>&1 &
CONSOLE_PID=$!
sleep 2
say "      launched"
DATA=$(xcrun simctl get_app_container "$UDID" "$BUNDLE" data 2>/dev/null)
APPNAME="$(basename "$APP")"
N=0; MISSING=0
for i in $(seq 1 75); do
  sleep 4
  N=$((N+1))
  xcrun simctl io "$UDID" screenshot --type=png "$OUT/shots/$(printf 'tour_%02d' $N).png" > /dev/null 2>&1
  if [ -n "$DATA" ] && [ -f "$DATA/Documents/tour_done.txt" ]; then break; fi
  # The simulated app is a process on this Mac: its executable sits inside the simulator's copy of the .app.
  if [ $N -ge 4 ] && ! pgrep -f "Containers/Bundle/Application/.*/$APPNAME/" > /dev/null; then
    MISSING=$((MISSING+1))
    if [ $MISSING -ge 2 ]; then say "      the app stopped running after ${N}x4 s (crash?)"; break; fi
  else MISSING=0; fi
done
say "      $N screenshots"
for f in tour.txt perf.txt errors.txt; do
  [ -n "$DATA" ] && [ -f "$DATA/Documents/$f" ] && cp "$DATA/Documents/$f" "$OUT/$f"
done
[ -f "$OUT/tour.txt" ] && say "      tour: $(grep -c '^ *[0-9.]*s  STOP' "$OUT/tour.txt") stops, $(grep -c 'PROBLEM' "$OUT/tour.txt") problems, $(grep -c 'ERROR' "$OUT/tour.txt") errors, $(grep -c 'slow frame' "$OUT/tour.txt") slow frames" || say "      no tour log"
# The newest crash report for the app, if any.
CR=$(ls -t ~/Library/Logs/DiagnosticReports/*NeonGetaway* ~/Library/Logs/DiagnosticReports/*Unity* 2>/dev/null | head -1)
[ -n "$CR" ] && [ "$CR" -nt "$OUT/install.log" ] && cp "$CR" "$OUT/crash.ips" && say "      crash report: Logs/sim/crash.ips"
xcrun simctl terminate "$UDID" "$BUNDLE" > /dev/null 2>&1
kill $CONSOLE_PID > /dev/null 2>&1
grep -iE "failed assertion|validation|exception|error" "$OUT/console.log" | sort | uniq -c | sort -rn | head -8 | sed 's/^/      console: /' | cut -c1-260 | tee -a "$OUT/SUMMARY.txt"
say "DONE."
