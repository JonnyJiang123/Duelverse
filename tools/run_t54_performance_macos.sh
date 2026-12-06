#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd "$(dirname "$0")/.." && pwd)"
project="$repo_root/client/UnityProject"
unity="/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity"
app="${DUELVERSE_PERF_APP:-$project/Builds/DuelverseT54.app}"
report="${DUELVERSE_PERF_RESULT:-$repo_root/docs/validation/t54-performance.json}"
build_log="${DUELVERSE_PERF_BUILD_LOG:-$repo_root/docs/validation/t54-build.log}"
run_log="${DUELVERSE_PERF_RUN_LOG:-$repo_root/docs/validation/t54-player.log}"

if [[ ! -x "$unity" ]]; then
  echo "Unity 6000.3.30f1 is required at: $unity" >&2
  exit 2
fi

if [[ "${1:-}" == "--build" || ! -d "$app" ]]; then
  rm -rf "$app"
  mkdir -p "$(dirname "$app")" "$(dirname "$build_log")"
  DUELVERSE_PLAYER_OUTPUT="$app" "$unity" \
    -batchmode -quit -projectPath "$project" \
    -executeMethod DuelversePlayerBuilder.Build \
    -logFile "$build_log"
fi

executable="$app/Contents/MacOS/Duelverse"
if [[ ! -x "$executable" ]]; then
  echo "Duelverse executable is missing: $executable" >&2
  exit 3
fi

mkdir -p "$(dirname "$report")"
rm -f "$report" "$report.progress" "$run_log" "$run_log.peak"
MTL_HUD_ENABLED=1 DUELVERSE_PERF_RESULT="$report" \
  "$executable" -duelversePerformance -screen-width 1920 -screen-height 1080 \
  -screen-fullscreen 0 -logFile "$run_log" &
app_pid=$!

peak=0
while kill -0 "$app_pid" 2>/dev/null; do
  rss="$(ps -o rss= -p "$app_pid" 2>/dev/null | tr -d ' ' || true)"
  if [[ "$rss" =~ ^[0-9]+$ ]] && (( rss > peak )); then
    peak="$rss"
    echo "$peak" > "$run_log.peak"
  fi
  sleep 1
done

status=0
wait "$app_pid" || status=$?
if (( status != 0 )); then
  echo "Performance player exited with status $status" >&2
  exit "$status"
fi

if [[ ! -f "$report" ]]; then
  echo "Performance report was not written. Inspect $run_log" >&2
  exit 4
fi

echo "T54 report: $report"
echo "T54 player log: $run_log"
