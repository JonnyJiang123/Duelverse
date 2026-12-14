#!/usr/bin/env bash
set -euo pipefail

# Cross-compile the Public Domain SQLite amalgamation for Android arm64-v8a.
# Produces a 16 KB page-aligned libsqlite3.so and deploys it to
# client/UnityProject/Assets/Plugins/Android/arm64-v8a/.
# T-M.2 in docs/07-implementation-todolist.md.

root_dir="$(cd "$(dirname "$0")/.." && pwd)"
sqlite_dir="$root_dir/tools/native/.build/sqlite-amalgamation-3540100"
output_dir="$root_dir/tools/native/.build/android-sqlite"
plugin_dir="$root_dir/client/UnityProject/Assets/Plugins/Android/arm64-v8a"

unity_version="6000.3.30f1"
unity_android="/Applications/Unity/Hub/Editor/$unity_version/PlaybackEngines/AndroidPlayer"
if [[ ! -d "$unity_android" ]]; then
  unity_android="$HOME/Applications/Unity/Hub/Editor/$unity_version/PlaybackEngines/AndroidPlayer"
fi
llvm_root="$unity_android/NDK/toolchains/llvm/prebuilt/darwin-x86_64"
clang="$llvm_root/bin/aarch64-linux-android26-clang"
strip="$llvm_root/bin/llvm-strip"

[[ -x "$clang" ]] || { echo "Android NDK clang not found under $llvm_root" >&2; exit 1; }
[[ -f "$sqlite_dir/sqlite3.c" && -f "$sqlite_dir/sqlite3.h" ]] || {
  echo "SQLite amalgamation missing at $sqlite_dir" >&2
  exit 1
}
grep -q 'define SQLITE_VERSION        "3.54.1"' "$sqlite_dir/sqlite3.h"

mkdir -p "$output_dir" "$plugin_dir"
"$clang" -O2 -fPIC -DSQLITE_THREADSAFE=1 \
  -DSQLITE_ENABLE_FTS3 -DSQLITE_ENABLE_COLUMN_METADATA \
  -I "$sqlite_dir" -c "$sqlite_dir/sqlite3.c" -o "$output_dir/sqlite3.o"
"$clang" -shared -o "$output_dir/libsqlite3.so" "$output_dir/sqlite3.o" \
  -Wl,-z,max-page-size=16384 -Wl,-z,common-page-size=16384 -Wl,--gc-sections \
  -Wl,--no-undefined
"$strip" --strip-unneeded "$output_dir/libsqlite3.so"
cp "$output_dir/libsqlite3.so" "$plugin_dir/libsqlite3.so"

printf 'Built %s\n' "$plugin_dir/libsqlite3.so"
"$llvm_root/bin/llvm-readelf" -h "$plugin_dir/libsqlite3.so" | grep -E 'Class|Machine'
"$llvm_root/bin/llvm-readelf" -l "$plugin_dir/libsqlite3.so" | grep -A1 'LOAD' | grep Align
"$llvm_root/bin/llvm-nm" -D "$plugin_dir/libsqlite3.so" | grep -E ' T sqlite3_open_v2| T sqlite3_prepare_v2' | head
