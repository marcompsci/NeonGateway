#!/bin/bash
# Neon Getaway (Unity): one-click check, no Editor window.
#   1. import + compile every script
#   2. NGBuild.Setup: player settings (bundle com.phoronomicstudios.neongetaway, "Neon Getaway Dev"
#      profile), URP for iPhone, base materials, Main scene
#   3. EditMode tests (the shared NeonCore rules)
#   4. preview renders into Logs/shots
# Results: Logs/check/SUMMARY.txt. Close this project in the Unity Editor first.
# Requests ride along: Logs/ios_request builds and installs on the iPhone instead.
cd "$(dirname "$0")/.." || exit 1
pause_end() { [ -z "$NG_NO_PAUSE" ] && read -r -p "Press Return to close." _; }
# Round 10: Logs/sim_request builds for the iPhone 17 Pro simulator and runs the automatic tour instead.
if [ -f Logs/sim_request ]; then rm -f Logs/sim_request; exec bash Tools/sim_build.command; fi
if [ -f Logs/ios_request ]; then rm -f Logs/ios_request; exec bash Tools/ios_build.command; fi
PROJ="$(pwd)"
OUT="$PROJ/Logs/check"
mkdir -p "$OUT" "$PROJ/Logs/shots"
rm -f "$OUT"/*
WANT="$(grep -m1 m_EditorVersion: ProjectSettings/ProjectVersion.txt | awk '{print $2}')"
UNITY="/Applications/Unity/Hub/Editor/$WANT/Unity.app/Contents/MacOS/Unity"
[ -x "$UNITY" ] || UNITY="$(ls -d /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MacOS/Unity 2>/dev/null | sort -V | tail -1)"
say() { echo "$@" | tee -a "$OUT/SUMMARY.txt"; }
if [ -z "$UNITY" ]; then say "Unity not found under /Applications/Unity/Hub/Editor"; pause_end; exit 1; fi
say "Neon Getaway Unity check  $(date)"
say "Unity: $UNITY"

say "[1/4] Importing and compiling..."
"$UNITY" -batchmode -nographics -projectPath "$PROJ" -logFile "$OUT/1_compile.log" -quit
grep -E "error CS[0-9]+" "$OUT/1_compile.log" | sort -u > "$OUT/compile_errors.txt"
ERRS=$(wc -l < "$OUT/compile_errors.txt" | tr -d ' ')
say "      compile errors: $ERRS"
if grep -q "another Unity instance is running\|It looks like another Unity instance" "$OUT/1_compile.log"; then
  say "      The project is open in the Unity Editor: close it and run again."; pause_end; exit 1
fi
if [ "$ERRS" != "0" ]; then
  head -40 "$OUT/compile_errors.txt" | tee -a "$OUT/SUMMARY.txt"
  say "STOPPED at compile errors."; pause_end; exit 1
fi

# Reference assemblies (read-only copies) so C# can be compile-checked away from the Mac.
mkdir -p Logs/refs
for f in $(grep -hoE "<HintPath>[^<]+\.dll" Assembly-CSharp.csproj Assembly-CSharp-Editor.csproj 2>/dev/null | sed 's/<HintPath>//' | sort -u); do
  [ -f "$f" ] && cp -f "$f" Logs/refs/ 2>/dev/null
done
cp -f Library/ScriptAssemblies/*.dll Logs/refs/ 2>/dev/null
say "[2/4] Setup (player settings, materials, scene)..."
"$UNITY" -batchmode -nographics -projectPath "$PROJ" -logFile "$OUT/2_setup.log" -executeMethod NeonGateway.EditorTools.NGBuild.Setup -quit
if grep -q "\[NG Setup\] OK" "$OUT/2_setup.log"; then say "      OK"; else say "      FAILED"; grep -E "NG Setup|Exception|error" "$OUT/2_setup.log" | head -15 | tee -a "$OUT/SUMMARY.txt"; fi

say "[3/4] EditMode tests..."
"$UNITY" -batchmode -nographics -projectPath "$PROJ" -runTests -testPlatform EditMode -testResults "$OUT/EditMode.xml" -logFile "$OUT/3_tests.log"
if [ -f "$OUT/EditMode.xml" ]; then
  say "      $(grep -m1 "<test-run" "$OUT/EditMode.xml" | grep -oE '(total|passed|failed|skipped)="[0-9]+"' | tr '\n' ' ')"
  grep -oE '<test-case [^>]*name="[^"]*"[^>]*result="Failed"' "$OUT/EditMode.xml" | grep -oE ' name="[^"]*"' | head -30 | sed 's/^/      FAILED/' | tee -a "$OUT/SUMMARY.txt"
else say "      no results (Logs/check/3_tests.log)"; fi

say "[4/4] Preview renders..."
rm -f Logs/shots/*.png
"$UNITY" -batchmode -projectPath "$PROJ" -logFile "$OUT/4_shots.log" -executeMethod NeonGateway.EditorTools.NGBuild.RenderShots -quit
if grep -q "\[NG Shots\] OK" "$OUT/4_shots.log"; then say "      OK: $(ls Logs/shots | tr '\n' ' ')"; else say "      FAILED"; grep -E "NG Shots|Exception|error" "$OUT/4_shots.log" | head -15 | tee -a "$OUT/SUMMARY.txt"; fi
say "[5/5] Smoke test (boot, drive, get out, walk)..."
"$UNITY" -batchmode -projectPath "$PROJ" -logFile "$OUT/5_smoke.log" -executeMethod NeonGateway.EditorTools.NGBuild.Smoke -quit
grep -E "\[NG Smoke\]" "$OUT/5_smoke.log" | sed 's/^/      /' | tee -a "$OUT/SUMMARY.txt"
grep -E "Exception" "$OUT/5_smoke.log" | sort | uniq -c | sort -rn | head -8 | sed 's/^/      /' | tee -a "$OUT/SUMMARY.txt"
say "DONE."
pause_end
