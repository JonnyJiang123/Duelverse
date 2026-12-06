#!/bin/sh
set -eu

repo_root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
project="$repo_root/engine/Duelverse.WindBotWorker/Duelverse.WindBotWorker.csproj"
output="$repo_root/tools/windbot/publish/win-x64"
sqlite_library="$repo_root/tools/native/windows/x64/sqlite3.dll"

if [ ! -f "$repo_root/engine/windbot-ignite/ExecutorBase/Game/GameAI.cs" ]; then
  git -C "$repo_root" submodule update --init --recursive engine/windbot-ignite
fi
if [ ! -f "$sqlite_library" ]; then
  echo "Missing $sqlite_library; run tools/build_ocgcore_windows.sh first." >&2
  exit 1
fi

dotnet publish "$project" \
  --configuration Release \
  --runtime win-x64 \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:PublishTrimmed=false \
  --output "$output"

cp "$sqlite_library" "$output/sqlite3.dll"
test -f "$output/Duelverse.WindBotWorker.exe"
test -f "$output/sqlite3.dll"
file "$output/Duelverse.WindBotWorker.exe"
printf 'Windows WindBot worker published to %s\n' "$output"
