#!/bin/sh
set -eu

repo_root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
project="$repo_root/engine/Duelverse.WindBotWorker/Duelverse.WindBotWorker.csproj"
output="$repo_root/tools/windbot/publish/osx-arm64"

if [ ! -f "$repo_root/engine/windbot-ignite/ExecutorBase/Game/GameAI.cs" ]; then
  git -C "$repo_root" submodule update --init --recursive engine/windbot-ignite
fi

dotnet publish "$project" \
  --configuration Release \
  --runtime osx-arm64 \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:PublishTrimmed=false \
  --output "$output"

printf 'WindBot worker published to %s\n' "$output/Duelverse.WindBotWorker"
