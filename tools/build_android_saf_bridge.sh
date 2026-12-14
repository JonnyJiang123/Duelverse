#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY_ROOT="${UNITY_ANDROID_ROOT:-/Applications/Unity/Hub/Editor/6000.3.30f1/PlaybackEngines/AndroidPlayer}"
ANDROID_JAR="${ANDROID_JAR:-$UNITY_ROOT/SDK/platforms/android-34/android.jar}"
JAVAC="$UNITY_ROOT/OpenJDK/bin/javac"
JAR="$UNITY_ROOT/OpenJDK/bin/jar"
SOURCE="$ROOT/tools/android-saf-bridge"
OUTPUT="$ROOT/client/UnityProject/Assets/Plugins/Android/duelverse-saf.jar"
BUILD="$ROOT/tools/native/android-saf"

if [[ ! -x "$JAVAC" ]]; then
  echo "Unity OpenJDK javac not found: $JAVAC" >&2
  exit 1
fi
if [[ ! -f "$ANDROID_JAR" ]]; then
  echo "Android SDK android.jar not found: $ANDROID_JAR" >&2
  exit 1
fi

mkdir -p "$BUILD/classes" "$(dirname "$OUTPUT")"
rm -rf "$BUILD/classes"
mkdir -p "$BUILD/classes"
SOURCES=$(find "$SOURCE" -name '*.java' -print)
# Paths are repository-controlled and contain no whitespace.
"$JAVAC" --release 8 -Xlint:-options -classpath "$ANDROID_JAR" \
  -d "$BUILD/classes" $SOURCES
"$JAR" --create --file "$OUTPUT" -C "$BUILD/classes" .
echo "Android SAF bridge: $OUTPUT"
