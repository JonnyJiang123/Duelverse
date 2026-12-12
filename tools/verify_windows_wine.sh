#!/usr/bin/env bash
set -euo pipefail

# Runs the packaged Windows x64 Player under Wine 9 inside an amd64 Linux
# container. The release directory is mounted read-only; logs and screenshots
# go to a throwaway sandbox. The player must boot the lobby (readable UI text),
# then complete one local OCGCore duel via -duelverseSmoke.
#
# Requirements: OrbStack/Docker with linux/amd64 emulation on Apple Silicon.
# Usage: tools/verify_windows_wine.sh [player-dir] [seconds]

project_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
player_dir="${1:-$project_root/client/UnityProject/Builds/release-windows-x64}"
seconds="${2:-180}"
attempts="${DUELVERSE_WINE_ATTEMPTS:-3}"
image="duelverse-wine:local"
dockerfile_dir="$(mktemp -d)"
sandbox="$(mktemp -d)"
trap 'rm -rf "$dockerfile_dir"' EXIT

if [[ ! -f "$player_dir/Duelverse.exe" ]]; then
  echo "Missing $player_dir/Duelverse.exe" >&2
  exit 1
fi
player_dir="$(cd "$player_dir" && pwd)"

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

# The release directory stays read-only; /out is the only writable surface.
resolutions=("1280 800" "1280 720")
for resolution in "${resolutions[@]}"; do
  read -r width height <<<"$resolution"
  tag="${width}x${height}"
  status=1
  for ((attempt = 1; attempt <= attempts; attempt++)); do
    if timeout "$((seconds + 120))" docker run --rm --platform linux/amd64 \
      -v "$player_dir":/app:ro \
      -v "$sandbox":/out \
      -e RES_WIDTH="$width" -e RES_HEIGHT="$height" -e RES_TAG="$tag" \
      "$image" bash -c '
      export WINEPREFIX=/tmp/wp WINEDEBUG=-all
      log="/out/player-${RES_TAG}.log"
      # Each attempt must start from an empty log: stale smoke markers from a
      # previous attempt would trigger lobby/arena captures before the UI is ready.
      : > "$log"
      Xvfb :77 -screen 0 "${RES_WIDTH}x$((RES_HEIGHT + 40))x24" >/tmp/xvfb.log 2>&1 &
      XVFB=$!
      sleep 2
      export DISPLAY=:77
      capture() {
        dest="$1"; raw="/tmp/duelverse-capture-${RES_TAG}.png"
        import -window root "$raw" 2>/dev/null || return 0
        convert "$raw" -crop "${RES_WIDTH}x${RES_HEIGHT}+0+29" +repage "$dest" 2>/dev/null || true
      }
      /usr/lib/wine/wine64 Z:/app/Duelverse.exe \
        -logFile "Z:$log" \
        -duelverseSmoke \
        -screen-width "$RES_WIDTH" -screen-height "$RES_HEIGHT" -screen-fullscreen 0 \
        -force-d3d11 &
      APP=$!
      lobby=0
      arena=0
      deadline=$((SECONDS + '"$seconds"'))
      while kill -0 $APP 2>/dev/null && [ $SECONDS -lt $deadline ]; do
        if [ $lobby -eq 0 ] && grep -q DUELVERSE_PLAYER_SMOKE_LOBBY "$log" 2>/dev/null; then
          sleep 2
          capture "/out/lobby-${RES_TAG}.png"
          lobby=1
        fi
        if [ $arena -eq 0 ] && grep -q DUELVERSE_PLAYER_SMOKE_ARENA "$log" 2>/dev/null; then
          # First-frame timing and duel duration vary across Wine/QEMU runs.
          # Keep a short burst of snapshots and let the host pick the live board.
          for shot in 1 2 3 4 5 6 7 8 9 10; do
            sleep 1
            capture "/out/arena-${RES_TAG}-$shot.png"
          done
          arena=1
        fi
        sleep 1
      done
      wait $APP
      status=$?
      ps -o pid,etime,rss,pcpu,comm -p $APP 2>/dev/null || true
      kill $XVFB 2>/dev/null || true
      exit $status
    '; then
      status=0
    else
      status=$?
    fi
    if [[ $status -eq 0 ]] && grep -q 'DUELVERSE_PLAYER_SMOKE_PASS' "$sandbox/player-$tag.log" 2>/dev/null; then
      break
    fi
    if [[ $attempt -lt $attempts ]]; then
      echo "Wine attempt $attempt failed at $tag (status=$status); retrying for transient Rosetta/Wine startup failures." >&2
      tail -40 "$sandbox/player-$tag.log" >&2 2>/dev/null || true
    fi
  done

  if [[ $status -ne 0 ]]; then
    echo "Windows player exited with status $status at $tag after $attempts attempts. Log:" >&2
    tail -120 "$sandbox/player-$tag.log" >&2 2>/dev/null || true
    exit "$status"
  fi

  if grep -qiE 'exception|crash|sigsegv' "$sandbox/player-$tag.log"; then
    echo "Player log at $tag reports an exception:" >&2
    grep -iE 'exception|crash|sigsegv' "$sandbox/player-$tag.log" >&2
    exit 3
  fi
  if ! grep -q 'DUELVERSE_PLAYER_SMOKE_PASS' "$sandbox/player-$tag.log"; then
    echo "Smoke duel at $tag did not report DUELVERSE_PLAYER_SMOKE_PASS:" >&2
    tail -120 "$sandbox/player-$tag.log" >&2
    exit 4
  fi
done

cat >"$sandbox/validate-shot.sh" <<'EOF'
#!/bin/bash
set -euo pipefail
label="$1"; file="$2"; width="$3"; height="$4"
colors="$(convert "$file" -format %k info:)"
# The lobby checks its right-hand button column; the arena checks the top HUD
# and the bottom-left own-LP strip. Both contain near-white Chinese glyphs.
if [[ "$label" == "arena" ]]; then
  crop="${width}x240+0+0"
  bottom_y=$((height - 100))
  lp_crop="420x100+0+${bottom_y}"
  edge_crop="${width}x8+0+$((height - 8))"
else
  crop="540x500+690+140"
fi
bright="$(convert "$file" -crop "$crop" +repage -colorspace gray \
  -threshold 58% -format '%[fx:mean*100]' info:)"
echo "$label ${width}x${height} colors=$colors bright_text_percent=$bright"
if [[ "$label" == "arena" ]]; then
  lp_bright="$(convert "$file" -crop "$lp_crop" +repage -colorspace gray \
    -threshold 58% -format '%[fx:mean*100]' info:)"
  echo "$label own_lp_bright_percent=$lp_bright crop=$lp_crop"
  awk "BEGIN {exit !($lp_bright > 0.12)}" || {
    echo "$label own LP strip is missing or unreadable"; exit 8;
  }
  edge_bright="$(convert "$file" -crop "$edge_crop" +repage -colorspace gray \
    -threshold 58% -format '%[fx:mean*100]' info:)"
  echo "$label bottom_edge_bright_percent=$edge_bright crop=$edge_crop"
  awk "BEGIN {exit !($edge_bright < 0.5)}" || {
    echo "$label HUD reaches the bottom edge; LP text may be clipped"; exit 9;
  }
fi
[[ "$colors" -ge 64 ]] || { echo "$label looks blank (colors=$colors)"; exit 6; }
awk "BEGIN {exit !($bright > 0.4)}" || {
  echo "$label has no readable bright text in its expected HUD region"; exit 7;
}
EOF
chmod +x "$sandbox/validate-shot.sh"

require_readable() {
  local shot="$1" label="$2" width="$3" height="$4"
  [[ -f "$shot" ]] || { echo "Missing $label screenshot: $shot" >&2; exit 5; }
  docker run --rm -v "$sandbox":/out "$image" \
    bash /out/validate-shot.sh "$label" "/out/$(basename "$shot")" "$width" "$height"
}

for resolution in "${resolutions[@]}"; do
  read -r width height <<<"$resolution"
  tag="${width}x${height}"
  if compgen -G "$sandbox/arena-$tag-*.png" >/dev/null; then
    # Pick a rendered board frame that also proves the bottom HUD safety
    # margin is not occupied by transient attack overlays or clipped content.
    best="$(docker run --rm -v "$sandbox":/out "$image" bash -c '
      tag="$1"; best=""; best_colors=0
      for f in /out/arena-$tag-*.png; do
        colors="$(convert "$f" -format %k info:)"
        width="$(identify -format %w "$f")"; height="$(identify -format %h "$f")"
        lp_crop="420x100+0+$((height - 100))"
        edge_crop="${width}x8+0+$((height - 8))"
        lp="$(convert "$f" -crop "$lp_crop" +repage -colorspace gray \
          -threshold 58% -format "%[fx:mean*100]" info:)"
        edge="$(convert "$f" -crop "$edge_crop" +repage -colorspace gray \
          -threshold 58% -format "%[fx:mean*100]" info:)"
        if ! awk "BEGIN {exit !($edge < 0.5 && $lp > 0.12)}"; then continue; fi
        if [ "$colors" -gt "$best_colors" ]; then best="$f"; best_colors="$colors"; fi
      done
      [ -n "$best" ] && basename "$best"
    ' _ "$tag")"
    [[ -n "$best" ]] || {
      echo "No stable arena frame at $tag passed the LP/edge precheck" >&2;
      exit 10;
    }
    cp "$sandbox/$best" "$sandbox/arena-$tag.png"
  fi
  require_readable "$sandbox/lobby-$tag.png" lobby "$width" "$height"
  require_readable "$sandbox/arena-$tag.png" arena "$width" "$height"
done

echo "PASS Wine Windows Player: lobby+arena readable at 1280x800 and 1280x720, own LP visible, local OCGCore duel completed"
echo "Artifacts: $sandbox"
