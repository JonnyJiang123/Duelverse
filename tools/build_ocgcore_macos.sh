#!/usr/bin/env bash
set -euo pipefail

root_dir="$(cd "$(dirname "$0")/.." && pwd)"
core_dir="$root_dir/engine/ocgcore"
plugin_dir="$root_dir/client/UnityProject/Assets/Plugins/macOS"

if [[ "$(uname -s)" != Darwin || "$(uname -m)" != arm64 ]]; then
  echo 'This build requires macOS running natively on arm64.' >&2
  exit 1
fi
for command in git premake5 make clang++ lipo codesign; do
  command -v "$command" >/dev/null || { echo "Missing command: $command" >&2; exit 1; }
done

git -C "$root_dir" submodule update --init --recursive -- engine/ocgcore
grep -Eq '^#define OCG_VERSION_MAJOR 11$' "$core_dir/ocgapi_types.h"
grep -Eq '^#define OCG_VERSION_MINOR 0$' "$core_dir/ocgapi_types.h"

cd "$core_dir"
premake5 gmake2
# Limit concurrent C++ compilations on 16 GB machines; override if needed.
make -C build ocgcoreshared config=release -j"${DUELVERSE_BUILD_JOBS:-4}"

library="$core_dir/bin/release/libocgcore.dylib"
[[ -f "$library" ]] || { echo "Missing build output: $library" >&2; exit 1; }
[[ "$(lipo -archs "$library")" == arm64 ]] || { echo 'Output is not exclusively arm64.' >&2; exit 1; }
codesign --force --sign - "$library"
codesign --verify --verbose "$library"
mkdir -p "$plugin_dir"
cp "$library" "$plugin_dir/libocgcore.dylib"
codesign --verify --verbose "$plugin_dir/libocgcore.dylib"
lipo -info "$plugin_dir/libocgcore.dylib"
printf 'Built and signed %s\n' "$plugin_dir/libocgcore.dylib"
