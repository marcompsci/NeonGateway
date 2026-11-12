#!/bin/bash
# Neon Getaway (Unity): watch mode. Double-click once and leave the window open. Each time
# Logs/check_request appears this runs Tools/unity_check.command (or the iOS build when
# Logs/ios_request is there too). Close the window to stop.
cd "$(dirname "$0")/.." || exit 1
mkdir -p Logs
REQ="Logs/check_request"
echo "Watching $PWD/$REQ (started $(date))"
while true; do
  if [ -f "$REQ" ]; then
    rm -f "$REQ"
    echo ""; echo "=== Check requested $(date) ==="
    NG_NO_PAUSE=1 bash Tools/unity_check.command
    date > Logs/check_finished
    echo "=== Finished $(date). Waiting... ==="
  fi
  sleep 5
done
