#!/usr/bin/env bash
set -u

# Homebrew's keg-only tools and the per-user .NET installation need not be in PATH.
export PATH="/opt/homebrew/opt/python@3.12/bin:$HOME/.dotnet:$PATH"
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

printf '=== Duelverse macOS 环境检查 ===\n'
check 'macOS Apple Silicon (arm64)' bash -c '[[ "$(uname -s)" == Darwin && "$(uname -m)" == arm64 ]]'
check 'Apple Command Line Tools' xcode-select -p
check 'Apple clang++' clang++ --version
check 'make' make --version
check 'Homebrew' brew --version
check 'Premake5' premake5 --version
check 'MinGW-w64 Windows x64 cross compiler' x86_64-w64-mingw32-g++ --version
check 'Git' git --version
check 'Git LFS' git lfs version
check 'SQLite' sqlite3 --version
check 'Python 3.12' python3.12 --version
check 'Blender CLI (asset pipeline)' bash -c 'command -v blender || ls /Applications/Blender.app/Contents/MacOS/Blender'
check '.NET 8 SDK' bash -c 'dotnet --list-sdks | grep -Eq "^8\\.0\\."'
check 'Go' go version
check 'Unity CLI' bash -c '"$HOME/.unity/bin/unity" --version'
free_kib=$(df -Pk "$(dirname "$0")" | awk 'NR == 2 {print $4}')
if [[ "$free_kib" =~ ^[0-9]+$ ]] && (( free_kib >= 40 * 1024 * 1024 )); then
  printf '✅ 可用磁盘空间：%.1f GiB（至少 40 GiB）\n' "$(awk "BEGIN {print $free_kib / 1048576}")"
else
  printf '❌ 可用磁盘空间不足 40 GiB或无法读取\n'
  failures=$((failures + 1))
fi
if (( failures )); then
  printf '环境检查未通过：%d 项需要处理。\n' "$failures"
  exit 1
fi
printf '✅ T-0.1 环境检查通过。\n'
