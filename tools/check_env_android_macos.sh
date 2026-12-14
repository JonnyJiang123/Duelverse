#!/usr/bin/env bash
set -u

# Duelverse Android (arm64-v8a) build toolchain self-check for macOS Apple Silicon.
# Verifies Unity Android Build Support, NDK, SDK, OpenJDK, adb and required repos.
# T-M.1 in docs/07-implementation-todolist.md.

export PATH="$HOME/.dotnet:/opt/homebrew/bin:$PATH"
failures=0
check() {
  local label="$1"
  shift
  if "$@" >/dev/null 2>&1; then
    printf '✅ %s\n' "$label"
  else
    printf '❌ %s\n' "$label"
    failures=$((failures + 1))
  fi
}

unity_version="6000.3.30f1"
unity_android="/Applications/Unity/Hub/Editor/$unity_version/PlaybackEngines/AndroidPlayer"
if [[ ! -d "$unity_android" ]]; then
  unity_android="$HOME/Applications/Unity/Hub/Editor/$unity_version/PlaybackEngines/AndroidPlayer"
fi
export UNITY_ANDROID="$unity_android"
ndk_root="$unity_android/NDK"
llvm_root="$ndk_root/toolchains/llvm/prebuilt/darwin-x86_64"
sdk_root="$unity_android/SDK"
openjdk_root="$unity_android/OpenJDK"

printf '=== Duelverse Android 环境检查 (T-M.1) ===\n'
printf 'Unity Android 根目录：%s\n' "$unity_android"
check 'macOS Apple Silicon (arm64)' bash -c '[[ "$(uname -s)" == Darwin && "$(uname -m)" == arm64 ]]'
check 'Unity 6 LTS $unity_version' bash -c '"$HOME/.unity/bin/unity" --version'
check "Unity Android Build Support ($unity_android)" test -d "$unity_android"
check 'Android NDK (r27c)' bash -c "grep -q 'Pkg.Revision = 27' \"$ndk_root/source.properties\""
check 'aarch64-linux-android26 clang (16KB 页编译)' bash -c "\"$llvm_root/bin/aarch64-linux-android26-clang\" --version"
check 'aarch64-linux-android26 clang++ (c++_static)' bash -c "\"$llvm_root/bin/aarch64-linux-android26-clang++\" --version"
check 'llvm-strip' bash -c "\"$llvm_root/bin/llvm-strip\" --version"
check 'llvm-readelf' bash -c "\"$llvm_root/bin/llvm-readelf\" --version"
check "Android SDK ($sdk_root)" test -d "$sdk_root"
check 'Android SDK platform-tools (adb)' test -x "$sdk_root/platform-tools/adb"
check "Android OpenJDK ($openjdk_root)" bash -c "\"$openjdk_root/bin/java\" -version"
check 'Homebrew adb (android-platform-tools)' bash -c 'command -v adb'
check 'Git' git --version
check 'Git submodules initialized' bash -c 'git submodule status | awk "{print \$1}" | grep -q "^[0-9a-f]\+$"'
check '.NET 8 SDK' bash -c 'dotnet --list-sdks | grep -Eq "^8\\.0\\."'
check 'Go' go version

adb_device=""
if command -v adb >/dev/null 2>&1; then
  adb_device="$(adb devices | awk 'NR > 1 && $2 == "device" {print $1; exit}')"
fi
if [[ -n "$adb_device" ]]; then
  abi="$(adb -s "$adb_device" shell getprop ro.product.cpu.abi | tr -d '\r')"
  api="$(adb -s "$adb_device" shell getprop ro.build.version.sdk | tr -d '\r')"
  printf '✅ 已连接测试手机：%s (ABI=%s, API=%s)\n' "$adb_device" "$abi" "$api"
  check '测试手机为 arm64-v8a' bash -c "[[ \"$abi\" == arm64-v8a ]]"
else
  printf 'ℹ️  未检测到 adb 在线设备：`adb devices` 状态应为 `device`（T-M.1 验证标准需要连接测试手机）。\n'
fi

free_kib=$(df -Pk "$(dirname "$0")/.." | awk 'NR == 2 {print $4}')
if [[ "$free_kib" =~ ^[0-9]+$ ]] && (( free_kib >= 40 * 1024 * 1024 )); then
  printf '✅ 可用磁盘空间：%.1f GiB（至少 40 GiB）\n' "$(awk "BEGIN {print $free_kib / 1048576}")"
else
  printf '❌ 可用磁盘空间不足 40 GiB 或无法读取\n'
  failures=$((failures + 1))
fi

if (( failures )); then
  printf '❌ Android 环境检查未通过：%d 项需要处理。\n' "$failures"
  exit 1
fi
printf '✅ T-M.1 Android 工具链自检通过（未连接真机时仅缺设备项）。\n'
