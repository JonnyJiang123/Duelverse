#!/bin/sh
set -eu

repo_root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
project="$repo_root/server/duel-worker/Duelverse.DuelWorker.csproj"
output="$repo_root/tools/duel-worker/publish/osx-arm64"
native_library="$repo_root/engine/ocgcore/bin/release/libocgcore.dylib"

if [ "$(uname -s)" != "Darwin" ] || [ "$(uname -m)" != "arm64" ]; then
  echo "This build requires macOS running natively on arm64." >&2
  exit 1
fi
if [ ! -f "$native_library" ]; then
  echo "Missing $native_library; run tools/build_ocgcore_macos.sh first." >&2
  exit 1
fi

dotnet publish "$project" \
  --configuration Release \
  --runtime osx-arm64 \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:PublishTrimmed=false \
  --output "$output"

test -x "$output/Duelverse.DuelWorker"
test -f "$output/libocgcore.dylib"
test -f "$output/Content/packs/astral_genesis/cards.cdb"
printf 'Duel worker published to %s\n' "$output/Duelverse.DuelWorker"
