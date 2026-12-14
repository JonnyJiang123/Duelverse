#!/usr/bin/env bash
# One-command Android release build for T-M.11.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY_VERSION="${UNITY_VERSION:-6000.3.30f1}"
UNITY="${UNITY_PATH:-/Applications/Unity/Hub/Editor/$UNITY_VERSION/Unity.app/Contents/MacOS/Unity}"
FORMAT="apk"
OUTPUT=""
LOG="$HOME/duelverse-validation/android-build.log"

usage() {
  cat <<'EOF'
Usage: tools/build_android.sh [options]
  --apk                 build APK (default)
  --aab                 build AAB
  --output PATH         artifact path
  --log PATH            Unity log path
  --allow-dirty         allow a non-release smoke build from a dirty worktree
  -h, --help
EOF
}

ALLOW_DIRTY="${DUELVERSE_ALLOW_DIRTY:-0}"
while (($#)); do
  case "$1" in
    --apk) FORMAT="apk"; shift ;;
    --aab) FORMAT="aab"; shift ;;
    --output) OUTPUT="${2:-}"; shift 2 ;;
    --log) LOG="${2:-}"; shift 2 ;;
    --allow-dirty) ALLOW_DIRTY=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) printf 'Unknown argument: %s\n' "$1" >&2; usage >&2; exit 64 ;;
  esac
done

[[ -x "$UNITY" ]] || { printf 'Unity executable not found: %s\n' "$UNITY" >&2; exit 1; }
mkdir -p "$(dirname "$LOG")"

export DUELVERSE_ANDROID_FORMAT="$FORMAT"
export DUELVERSE_ALLOW_DIRTY="$ALLOW_DIRTY"
if [[ -n "$OUTPUT" ]]; then
  export DUELVERSE_PLAYER_OUTPUT="$OUTPUT"
fi

printf 'Building Android %s: %s\n' "$(printf '%s' "$FORMAT" | tr '[:lower:]' '[:upper:]')" "$UNITY"
printf 'Log: %s\n' "$LOG"
exec "$UNITY" \
  -batchmode \
  -quit \
  -projectPath "$ROOT/client/UnityProject" \
  -executeMethod DuelversePlayerBuilder.BuildAndroid \
  -logFile "$LOG"
