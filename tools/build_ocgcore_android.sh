#!/usr/bin/env bash
set -euo pipefail

# Cross-compile engine/ocgcore (edo9300/ygopro-core v11.0) for Android arm64-v8a.
# Produces a 16 KB page-aligned libocgcore.so and deploys it to
# client/UnityProject/Assets/Plugins/Android/arm64-v8a/.
# T-M.2 in docs/07-implementation-todolist.md.

root_dir="$(cd "$(dirname "$0")/.." && pwd)"
core_dir="$root_dir/engine/ocgcore"
output_dir="$root_dir/tools/native/.build/android-ocgcore"
plugin_dir="$root_dir/client/UnityProject/Assets/Plugins/Android/arm64-v8a"

unity_version="6000.3.30f1"
unity_android="/Applications/Unity/Hub/Editor/$unity_version/PlaybackEngines/AndroidPlayer"
if [[ ! -d "$unity_android" ]]; then
  unity_android="$HOME/Applications/Unity/Hub/Editor/$unity_version/PlaybackEngines/AndroidPlayer"
fi
ndk_root="$unity_android/NDK"
llvm_root="$ndk_root/toolchains/llvm/prebuilt/darwin-x86_64"
sysroot="$llvm_root/sysroot"
clang="$llvm_root/bin/aarch64-linux-android26-clang"
clangxx="$llvm_root/bin/aarch64-linux-android26-clang++"
strip="$llvm_root/bin/llvm-strip"

[[ -x "$clang" && -x "$clangxx" ]] || { echo "Android NDK clang not found under $llvm_root" >&2; exit 1; }
git -C "$root_dir" submodule update --init --recursive -- engine/ocgcore
grep -Eq '^#define OCG_VERSION_MAJOR 11$' "$core_dir/ocgapi_types.h"
grep -Eq '^#define OCG_VERSION_MINOR 0$' "$core_dir/ocgapi_types.h"

mkdir -p "$output_dir/obj" "$plugin_dir"

# Compile ocgcore's patched Lua as a static library. Lua is compiled as C++ (as
# upstream premake does) so its API symbols carry the same C++ linkage as the
# ocgcore C++ objects that reference them (default LUA_INT_TYPE = long long,
# which matches ocgcore's own compilation). luaconf-customize.h fixes the
# decimal point to '.' on Android, avoiding a libc localeconv dependency.
lua_files=""
for source in "$core_dir"/lua/src/*.c; do
  base="$(basename "$source")"
  case "$base" in
    lbitlib.c|lcorolib.c|ldblib.c|linit.c|loadlib.c|loslib.c|ltests.c|lua.c|luac.c|lutf8lib.c|onelua.c)
      continue ;;
  esac
  object="$output_dir/obj/lua_cpp_${base%.c}.o"
  if [[ ! -f "$object" || "$source" -nt "$object" ]]; then
    "$clangxx" -x c++ -O2 -fPIC -fexceptions -fno-rtti \
      -D__ANDROID__ \
      -include "$core_dir/lua/luaconf-customize.h" -Wno-deprecated \
      -I "$core_dir/lua/src" -c "$source" -o "$object"
  fi
  lua_files="$lua_files $object"
done
ar="$llvm_root/bin/llvm-ar"
rm -f "$output_dir/liblua-ocgcore.a"
"$ar" rcs "$output_dir/liblua-ocgcore.a" $lua_files

# Compile ocgcore shared library (same set as Android.mk LOCAL_SRC_FILES).
ocgcore_sources=(
  card.cpp duel.cpp effect.cpp field.cpp interpreter.cpp libcard.cpp
  libdebug.cpp libduel.cpp libeffect.cpp libgroup.cpp ocgapi.cpp operations.cpp
  playerop.cpp processor.cpp processor_visit.cpp scriptlib.cpp
)
objects=""
for source in "${ocgcore_sources[@]}"; do
  full="$core_dir/$source"
  object="$output_dir/obj/ocgcore_${source//\//_}.o"
  if [[ ! -f "$object" || "$full" -nt "$object" ]]; then
    "$clangxx" -O2 -fPIC -fvisibility=hidden -fexceptions -fno-rtti -DNDEBUG \
      -DOCGCORE_EXPORT_FUNCTIONS -std=c++17 -Wno-unused-parameter -Wno-pedantic \
      -I "$core_dir" -I "$core_dir/lua/src" -c "$full" -o "$object"
  fi
  objects="$objects $object"
done

rm -f "$output_dir/liblua-ocgcore.a"
"$ar" rcs "$output_dir/liblua-ocgcore.a" $lua_files
"$clangxx" -shared -o "$output_dir/libocgcore.so" \
  -Wl,--whole-archive "$output_dir/liblua-ocgcore.a" -Wl,--no-whole-archive \
  $objects \
  -static-libstdc++ -static-libgcc \
  -Wl,-z,max-page-size=16384 -Wl,-z,common-page-size=16384 -Wl,--gc-sections \
  -Wl,--no-undefined

"$strip" --strip-unneeded "$output_dir/libocgcore.so"
cp "$output_dir/libocgcore.so" "$plugin_dir/libocgcore.so"

printf 'Built %s\n' "$plugin_dir/libocgcore.so"
"$llvm_root/bin/llvm-readelf" -h "$plugin_dir/libocgcore.so" | grep -E 'Class|Machine'
"$llvm_root/bin/llvm-readelf" -l "$plugin_dir/libocgcore.so" | grep -E 'LOAD' -A 1 | grep Align
