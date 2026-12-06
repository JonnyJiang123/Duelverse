#!/bin/sh
set -eu

repo_root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
project="$repo_root/server/duel-worker/Duelverse.DuelWorker.csproj"
output="$repo_root/tools/duel-worker/publish/win-x64"
native_dir="$repo_root/tools/native/windows/x64"

for file in ocgcore.dll sqlite3.dll; do
  if [ ! -f "$native_dir/$file" ]; then
    echo "Missing $native_dir/$file; run tools/build_ocgcore_windows.sh first." >&2
    exit 1
  fi
done

dotnet publish "$project" \
  --configuration Release \
  --runtime win-x64 \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:PublishTrimmed=false \
  --output "$output"

test -f "$output/Duelverse.DuelWorker.exe"
test -f "$output/ocgcore.dll"
test -f "$output/sqlite3.dll"
test -f "$output/Content/packs/astral_genesis/cards.cdb"
file "$output/Duelverse.DuelWorker.exe"
file "$output/ocgcore.dll"
printf 'Windows duel worker published to %s\n' "$output"
