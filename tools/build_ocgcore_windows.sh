#!/bin/sh
set -eu

repo_root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
core_dir="$repo_root/engine/ocgcore"
native_dir="$repo_root/tools/native/windows/x64"
build_dir="$repo_root/tools/native/.build"
sqlite_version=3540100
sqlite_url="https://www.sqlite.org/2026/sqlite-amalgamation-$sqlite_version.zip"
sqlite_sha256=0a9c8e34352dad46006aa82836d5383bff9dc6bc9ce5a60553c05aa30e6ad1f9

for command in git curl unzip shasum premake5 make x86_64-w64-mingw32-gcc x86_64-w64-mingw32-g++ x86_64-w64-mingw32-ar x86_64-w64-mingw32-windres x86_64-w64-mingw32-strip; do
  command -v "$command" >/dev/null || {
    echo "Missing command: $command. Run: brew install mingw-w64 premake" >&2
    exit 1
  }
done

git -C "$repo_root" submodule update --init --recursive -- engine/ocgcore
grep -Eq '^#define OCG_VERSION_MAJOR 11$' "$core_dir/ocgapi_types.h"
grep -Eq '^#define OCG_VERSION_MINOR 0$' "$core_dir/ocgapi_types.h"

cd "$core_dir"
premake5 --os=windows --arch=x86_64 gmake
make -C build ocgcoreshared config=release_x64 \
  CC=x86_64-w64-mingw32-gcc \
  CXX=x86_64-w64-mingw32-g++ \
  AR=x86_64-w64-mingw32-ar \
  RESCOMP=x86_64-w64-mingw32-windres \
  -j"${DUELVERSE_BUILD_JOBS:-4}"

library="$core_dir/bin/x64/release/ocgcore.dll"
test -f "$library"

mkdir -p "$native_dir" "$build_dir"
cp "$library" "$native_dir/ocgcore.dll"
x86_64-w64-mingw32-strip --strip-unneeded "$native_dir/ocgcore.dll"

sqlite_zip="$build_dir/sqlite-amalgamation-$sqlite_version.zip"
sqlite_source="$build_dir/sqlite-amalgamation-$sqlite_version"
if [ ! -f "$sqlite_zip" ]; then
  curl -fsSL -o "$sqlite_zip" "$sqlite_url"
fi
actual_sha256=$(shasum -a 256 "$sqlite_zip" | awk '{print $1}')
if [ "$actual_sha256" != "$sqlite_sha256" ]; then
  echo "SQLite source checksum mismatch: $actual_sha256" >&2
  exit 1
fi
if [ ! -f "$sqlite_source/sqlite3.c" ]; then
  unzip -q "$sqlite_zip" -d "$build_dir"
fi

x86_64-w64-mingw32-gcc \
  -O2 \
  -shared \
  -DNDEBUG \
  -DSQLITE_ENABLE_COLUMN_METADATA \
  -DSQLITE_ENABLE_FTS5 \
  -DSQLITE_THREADSAFE=1 \
  "$sqlite_source/sqlite3.c" \
  -o "$native_dir/sqlite3.dll" \
  -Wl,--out-implib,"$build_dir/libsqlite3.dll.a"

file "$native_dir/ocgcore.dll" | grep -q 'PE32+.*x86-64'
file "$native_dir/sqlite3.dll" | grep -q 'PE32+.*x86-64'
printf 'Built Windows x64 natives: %s\n' "$native_dir"
