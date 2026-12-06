#!/usr/bin/env bash
set -euo pipefail

# Runs the packaged Windows x64 Player under Wine 9 inside an amd64 Linux
# container. This proves the PE binary, managed assemblies, D3D11 render
# path and main loop boot on a Windows-compatible layer; it is not a
# substitute for a native Windows real-machine run.
#
# Requirements: OrbStack/Docker with linux/amd64 emulation on Apple Silicon.
# Usage: tools/verify_windows_wine.sh [player-dir] [seconds]

project_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
player_dir="${1:-$project_root/client/UnityProject/Builds/release-windows-x64}"
seconds="${2:-45}"
image="duelverse-wine:local"
dockerfile_dir="$(mktemp -d)"
trap 'rm -rf "$dockerfile_dir"' EXIT

if [[ ! -x "$player_dir/Duelverse.exe" ]]; then
  echo "Missing $player_dir/Duelverse.exe" >&2
  exit 1
fi

cat >"$dockerfile_dir/Dockerfile" <<'EOF'
FROM ubuntu:24.04
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    wine64 xvfb xauth mesa-utils libgl1-mesa-dri \
    cabextract winbind x11-apps imagemagick procps \
    && rm -rf /var/lib/apt/lists/*
ENV WINEDEBUG=-all DISPLAY=:99
EOF

if ! docker image inspect "$image" >/dev/null 2>&1; then
  echo "Building $image ..."
  docker build --platform linux/amd64 -t "$image" "$dockerfile_dir"
fi

rm -f "$player_dir/wine-player.log" "$player_dir/wine-shot.png"

timeout "$((seconds + 120))" docker run --rm --platform linux/amd64 \
  -v "$player_dir":/app "$image" sh -c "
    export WINEPREFIX=/tmp/wp WINEDEBUG=-all
    Xvfb :77 -screen 0 1280x800x24 >/tmp/xvfb.log 2>&1 &
    XVFB=\$!
    sleep 2
    export DISPLAY=:77
    /usr/lib/wine/wine64 Z:/app/Duelverse.exe \
      -logFile Z:/app/wine-player.log \
      -screen-width 1280 -screen-height 800 -screen-fullscreen 0 \
      -force-d3d11 &
    APP=\$!
    sleep $seconds
    if ! ps -p \$APP >/dev/null; then echo 'Player exited early'; exit 2; fi
    import -window root /app/wine-shot.png 2>/dev/null || true
    ps -o pid,etime,rss,pcpu,comm -p \$APP
    kill \$APP 2>/dev/null || true
    sleep 2
    kill \$XVFB 2>/dev/null || true
"

if grep -qiE 'exception|crash|sigsegv' "$player_dir/wine-player.log"; then
  echo "Player log reports an exception:" >&2
  grep -iE 'exception|crash|sigsegv' "$player_dir/wine-player.log" >&2
  exit 3
fi

echo "PASS Wine Windows Player boot: $player_dir/wine-player.log"
