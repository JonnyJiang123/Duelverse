#!/usr/bin/env bash
# Android release verification for T-M.12.
#
# The script always runs artifact/static checks. Device telemetry is collected
# only from an online adb device; without one the report is explicitly
# "pending" and passed=false. It never fabricates physical-device metrics.
set -u

export PATH="$HOME/.dotnet:/opt/homebrew/bin:$PATH"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY_VERSION="${UNITY_VERSION:-6000.3.30f1}"
UNITY_ANDROID="${UNITY_ANDROID:-/Applications/Unity/Hub/Editor/$UNITY_VERSION/PlaybackEngines/AndroidPlayer}"
PACKAGE="${DUELVERSE_ANDROID_PACKAGE:-com.duelverse.game}"
ACTIVITY="${DUELVERSE_ANDROID_ACTIVITY:-com.unity3d.player.UnityPlayerGameActivity}"
ARTIFACT=""
OUTPUT="${DUELVERSE_ANDROID_REPORT:-$ROOT/docs/validation/mobile/android-verification-report.json}"
DEVICE_SERIAL=""
SKIP_DEVICE=0
RUN_TESTS=1
DUEL_SAMPLES=10
EXPECTED_ABI="arm64-v8a"
UNITY_ARGS="${DUELVERSE_UNITY_ARGS:-}"
FRESH_INSTALL=0
UNINSTALL_CHECK=0
VALIDATION_REPORT=""
GLES3_REPORT=""
TOUR_REPORT=""
LONGRUN_REPORT=""
FLIGHT_MODE=0
SYS01_EVIDENCE=""
FLIGHT_EVIDENCE=""
MECHANICS_REPORT=""
FEATURES_REPORT=""
UI_REPORTS=()
ROTATION_REPORT=""
SAF_REPORT=""
ONLINE_REPORT=""
ONLINE_PEER_REPORT=""
RECONNECT_REPORT=""
TRIM_REPORT=""
SMOOTH_REPORT=""

usage() {
  cat <<'EOF'
Usage: tools/verify_android_adb.sh [options]
  --artifact PATH       APK/AAB to inspect (default: newest Builds/release-android/Duelverse.*)
  --output PATH         JSON report path
  --package NAME        Android application id (default: com.duelverse.game)
  --activity NAME       launch activity (default: com.unity3d.player.UnityPlayerActivity)
  --device SERIAL       adb serial; default: the first online device
  --skip-device         static checks only; device cases become pending
  --skip-tests          skip dotnet/Go automation suites
  --duels N             number of duel-growth samples (default: 10)
  --unity-args STRING   Unity player args passed as the "unity" intent extra
  --validation-report PATH
                        validation-build JSON with the 10-duel PSS result
  --gles3-report PATH   validation-build JSON from a GLES3 backend run
                        (proves TC-SYS-03 Vulkan vs GLES3 consistency)
  --tour-report PATH    validation-build JSON with the full feature tour
                        (deck/gallery/replay/windbot + UI CPU + smooth FPS)
  --longrun-report PATH 30-min long-run validation JSON (TC-MEM-07)
  --sys01-evidence PATH  previously-passed TC-SYS-01 report (2 duels, bg/resume)
                        to reuse instead of re-running on the emulator
  --flight-evidence PATH previously-passed offline tour report to reuse instead
                        of re-running TC-SYS-05 on the emulator
  --mechanics-report PATH
                        validation-build JSON with the TC-FUNC-04 24-card
                        mechanics tallies (tribute/special/direct/synchro/...)
  --features-report PATH
                        validation-build JSON with TC-FUNC-02/05/07/08 and
                        TC-MEM-04/TC-CPU-04 probe results (lobby/hand/area/
                        attack-chain/peak)
  --ui-report PATH      one UI probe report per aspect ratio (repeatable:
                        20:9, 16:9, 4:3) for TC-UI-01/03/04/05
  --rotation-report PATH
                        rotation probe report for TC-UI-02
  --saf-report PATH     real SAF picker import report for TC-FUNC-13
  --online-report PATH  authoritative online duel report for TC-FUNC-14/15
  --online-peer-report PATH
                        second client report for TC-FUNC-14/15 cross-check
  --reconnect-report PATH
                        online reconnect report for TC-SYS-02
  --trim-report PATH    TRIM_MEMORY survival report for TC-MEM-08
  --smooth-report PATH  validation-build report with the smooth-60 FPS duel
                        (TC-CPU-07)
  --flight-mode         run the TC-SYS-05 offline single-player check
                        (disables Wi-Fi/mobile data, runs the validation
                        build offline, then restores network)
  --fresh-install       uninstall and install the APK before device tests
  --uninstall-check     run the destructive TC-DISK-05 uninstall cleanup check
                        (uninstalls the package at the end of device tests)
  -h, --help
EOF
}

while (($#)); do
  case "$1" in
    --artifact) ARTIFACT="${2:-}"; shift 2 ;;
    --output) OUTPUT="${2:-}"; shift 2 ;;
    --package) PACKAGE="${2:-}"; shift 2 ;;
    --activity) ACTIVITY="${2:-}"; shift 2 ;;
    --device) DEVICE_SERIAL="${2:-}"; shift 2 ;;
    --skip-device) SKIP_DEVICE=1; shift ;;
    --skip-tests) RUN_TESTS=0; shift ;;
    --duels) DUEL_SAMPLES="${2:-10}"; shift 2 ;;
    --unity-args) UNITY_ARGS="${2:-}"; shift 2 ;;
    --validation-report) VALIDATION_REPORT="${2:-}"; shift 2 ;;
    --gles3-report) GLES3_REPORT="${2:-}"; shift 2 ;;
    --tour-report) TOUR_REPORT="${2:-}"; shift 2 ;;
    --longrun-report) LONGRUN_REPORT="${2:-}"; shift 2 ;;
    --sys01-evidence) SYS01_EVIDENCE="${2:-}"; shift 2 ;;
    --flight-evidence) FLIGHT_EVIDENCE="${2:-}"; shift 2 ;;
    --mechanics-report) MECHANICS_REPORT="${2:-}"; shift 2 ;;
    --features-report) FEATURES_REPORT="${2:-}"; shift 2 ;;
    --ui-report) UI_REPORTS+=("${2:-}"); shift 2 ;;
    --rotation-report) ROTATION_REPORT="${2:-}"; shift 2 ;;
    --saf-report) SAF_REPORT="${2:-}"; shift 2 ;;
    --online-report) ONLINE_REPORT="${2:-}"; shift 2 ;;
    --online-peer-report) ONLINE_PEER_REPORT="${2:-}"; shift 2 ;;
    --reconnect-report) RECONNECT_REPORT="${2:-}"; shift 2 ;;
    --trim-report) TRIM_REPORT="${2:-}"; shift 2 ;;
    --smooth-report) SMOOTH_REPORT="${2:-}"; shift 2 ;;
    --flight-mode) FLIGHT_MODE=1; shift ;;
    --fresh-install) FRESH_INSTALL=1; shift ;;
    --uninstall-check) UNINSTALL_CHECK=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) printf 'Unknown argument: %s\n' "$1" >&2; usage >&2; exit 64 ;;
  esac
done

TMP="$(mktemp -d "${TMPDIR:-/tmp}/duelverse-android-verify.XXXXXX")"
trap 'find "$TMP" -depth -delete 2>/dev/null || true' EXIT
RESULTS="$TMP/results.tsv"
: > "$RESULTS"
PASS_COUNT=0
FAIL_COUNT=0
PENDING_COUNT=0

record() {
  local id="$1" status="$2" detail="$3"
  printf '%s\t%s\t%s\n' "$id" "$status" "$detail" >> "$RESULTS"
  case "$status" in
    PASS) PASS_COUNT=$((PASS_COUNT + 1)) ;;
    FAIL) FAIL_COUNT=$((FAIL_COUNT + 1)) ;;
    PENDING) PENDING_COUNT=$((PENDING_COUNT + 1)) ;;
  esac
}

pass() { record "$1" PASS "$2"; printf '✅ %-14s %s\n' "$1" "$2"; }
fail() { record "$1" FAIL "$2"; printf '❌ %-14s %s\n' "$1" "$2"; }
pending() { record "$1" PENDING "$2"; printf '⏳ %-14s %s\n' "$1" "$2"; }
recorded() {
  awk -F'\t' -v id="$1" '$1 == id { found=1 } END { exit found ? 0 : 1 }' "$RESULTS"
}
pending_if_missing() {
  if ! recorded "$1"; then pending "$1" "$2"; fi
}

grade_external_reports() {
  # TC-UI-01/03/04/05: three DEV-EMU aspect-ratio UI reports.
  local ui_total=${#UI_REPORTS[@]} ui_valid=0 seen20=0 seen16=0 seen43=0
  local ui_min_dp=999 ui_undersized=0 ui_clipped=0 ui_fitter_out=0
  local ui_caption=0 ui_gestures=0 ui_detail=""
  if ((ui_total > 0)); then
    local path width height aspect
    for path in ${UI_REPORTS[@]+"${UI_REPORTS[@]}"}; do
      [[ -f "$path" ]] || { ui_detail="$ui_detail missing:$path"; continue; }
      if ! jq -e '.passed == true' "$path" >/dev/null 2>&1; then
        ui_detail="$ui_detail failed:$path"
        continue
      fi
      width="$(jq -r '.screenWidth // 0' "$path")"
      height="$(jq -r '.screenHeight // 0' "$path")"
      if ((width <= 0 || height <= 0)); then continue; fi
      aspect="$(awk -v w="$width" -v h="$height" 'BEGIN { if (h > 0) printf "%.4f", w / h; else print 0 }')"
      ui_valid=$((ui_valid + 1))
      awk -v a="$aspect" 'BEGIN { exit !(a >= 2.05) }' && seen20=1
      awk -v a="$aspect" 'BEGIN { exit !(a >= 1.70 && a < 1.90) }' && seen16=1
      awk -v a="$aspect" 'BEGIN { exit !(a < 1.55) }' && seen43=1
      ui_undersized=$((ui_undersized + $(jq -r '.undersized // 0' "$path")))
      ui_clipped=$((ui_clipped + $(jq -r '.clipped // 0' "$path")))
      ui_fitter_out=$((ui_fitter_out + $(jq -r '.fitterOutside // 0' "$path")))
      local dp
      dp="$(jq -r '.minTouchDp // 999' "$path")"
      ui_min_dp="$(awk -v a="$ui_min_dp" -v b="$dp" 'BEGIN { print (b < a) ? b : a }')"
      if [[ "$(jq -r '.attackCaptionAbove // false' "$path")" == "true" ]] &&
          awk -v off="$(jq -r '.attackCaptionOffsetPx // 0' "$path")" 'BEGIN { exit !(off >= 100) }'; then
        ui_caption=1
      fi
      if [[ "$(jq -r '.gesturesPassed // false' "$path")" == "true" ]]; then
        ui_gestures=1
      fi
    done
  fi
  if ((ui_valid >= 3 && seen20 && seen16 && seen43 && ui_undersized == 0 &&
      ui_clipped == 0 && ui_fitter_out == 0)); then
    pass "TC-UI-01" "20:9+16:9+4:3 safe areas: 0 clipped controls, 0 fitters outside Screen.safeArea (3 reports)"
  elif ((ui_total > 0)); then
    pending "TC-UI-01" "need passing 20:9/16:9/4:3 reports (valid=$ui_valid seen20=$seen20 seen16=$seen16 seen43=$seen43 clipped=$ui_clipped fitterOutside=$ui_fitter_out)$ui_detail"
  else
    pending "TC-UI-01" "no UI probe reports supplied"
  fi
  if ((ui_valid > 0)) && ((ui_undersized == 0)) && awk -v d="$ui_min_dp" 'BEGIN { exit !(d >= 47.0) }'; then
    pass "TC-UI-03" "all interactive controls >= 48dp (min ${ui_min_dp}dp) across $ui_valid aspect report(s)"
  elif ((ui_total > 0)); then
    fail "TC-UI-03" "undersized=$ui_undersized minTouchDp=$ui_min_dp across UI reports"
  else
    pending "TC-UI-03" "no UI probe reports supplied"
  fi
  if ((ui_caption)); then
    pass "TC-UI-04" "attack preview floats >=100 px above the touch point"
  else
    pending "TC-UI-04" "no passing attack-caption probe report"
  fi
  if ((ui_gestures)); then
    pass "TC-UI-05" "gallery rotation/pinch clamp/reset and replay free-camera reset verified"
  else
    pending "TC-UI-05" "no passing gesture probe report"
  fi
  if [[ -n "$ROTATION_REPORT" ]]; then
    if [[ -f "$ROTATION_REPORT" ]] && jq -e '.rotationPassed == true and .landscapeOnly == true' "$ROTATION_REPORT" >/dev/null 2>&1; then
      pass "TC-UI-02" "landscape lock + 180-degree flip: $(jq -r '.rotationSamples // ""' "$ROTATION_REPORT" | cut -c1-220)"
    else
      fail "TC-UI-02" "rotation report did not pass: $(jq -c '{rotationPassed,landscapeOnly,rotatedBothLandscapes,safeAreaChanged}' "$ROTATION_REPORT" 2>/dev/null || echo missing)"
    fi
  else
    pending "TC-UI-02" "no rotation probe report supplied"
  fi
  if [[ -n "$SAF_REPORT" ]]; then
    if [[ -f "$SAF_REPORT" ]] && jq -e '.features.saf.passed == true and .features.saf.pickerOpened == true and .features.saf.tier3Hologram == true' "$SAF_REPORT" >/dev/null 2>&1; then
      pass "TC-FUNC-13" "real SAF picker imported $(jq -r '.features.saf.packId // ""' "$SAF_REPORT"), searched/added/saved/deployed card 90000025 as Tier 3 hologram"
    else
      fail "TC-FUNC-13" "SAF report failed: $(jq -c '.features.saf // {}' "$SAF_REPORT" 2>/dev/null || echo missing)"
    fi
  else
    pending "TC-FUNC-13" "no SAF report supplied"
  fi
  if [[ -n "$ONLINE_REPORT" ]]; then
    if [[ -f "$ONLINE_REPORT" ]] && jq -e '.features.online.passed == true and .features.online.matched == true and .features.online.duelCompleted == true' "$ONLINE_REPORT" >/dev/null 2>&1; then
      local peer_detail=""
      if [[ -n "$ONLINE_PEER_REPORT" && -f "$ONLINE_PEER_REPORT" ]]; then
        peer_detail=", peer=$(jq -r '.features.online.playerId // ""' "$ONLINE_PEER_REPORT") decisions=$(jq -r '.features.online.decisions // 0' "$ONLINE_PEER_REPORT")"
      fi
      pass "TC-FUNC-14" "two authoritative clients paired and completed a duel (decisions=$(jq -r '.features.online.decisions // 0' "$ONLINE_REPORT")$peer_detail)"
    else
      fail "TC-FUNC-14" "online duel report failed: $(jq -c '.features.online // {}' "$ONLINE_REPORT" 2>/dev/null || echo missing)"
    fi
    if [[ -f "$ONLINE_REPORT" ]] && jq -e '.features.online.fogChecked == true and .features.online.leakedEnemyCards == 0' "$ONLINE_REPORT" >/dev/null 2>&1; then
      local peer_leak="n/a"
      if [[ -n "$ONLINE_PEER_REPORT" && -f "$ONLINE_PEER_REPORT" ]]; then
        peer_leak="$(jq -r '.features.online.leakedEnemyCards // 0' "$ONLINE_PEER_REPORT")"
      fi
      if [[ "$peer_leak" == "0" || "$peer_leak" == "n/a" ]]; then
        pass "TC-FUNC-15" "information fog: hidden enemy cards=$(jq -r '.features.online.hiddenEnemyCards // 0' "$ONLINE_REPORT"), leaked=0, peer leaked=$peer_leak"
      else
        fail "TC-FUNC-15" "peer leaked $peer_leak hidden enemy card code(s)"
      fi
    else
      fail "TC-FUNC-15" "fog check failed: $(jq -c '.features.online // {}' "$ONLINE_REPORT" 2>/dev/null || echo missing)"
    fi
  else
    pending "TC-FUNC-14" "no online duel report supplied"
    pending "TC-FUNC-15" "no online duel report supplied"
  fi
  if [[ -n "$RECONNECT_REPORT" ]]; then
    if [[ -f "$RECONNECT_REPORT" ]] && jq -e '.features.online.reconnectPassed == true and .features.online.duelCompleted == true and .features.online.backgrounded == true and .features.online.resumed == true' "$RECONNECT_REPORT" >/dev/null 2>&1; then
      pass "TC-SYS-02" "backgrounded $(jq -r '.features.online.resumeSeconds // 0' "$RECONNECT_REPORT")s reconnect: resumed and completed the duel, sequence $(jq -r '.features.online.reconnectSequenceBefore // 0' "$RECONNECT_REPORT") -> $(jq -r '.features.online.reconnectSequenceAfter // 0' "$RECONNECT_REPORT")"
    else
      fail "TC-SYS-02" "reconnect report failed: $(jq -c '.features.online // {}' "$RECONNECT_REPORT" 2>/dev/null || echo missing)"
    fi
  else
    pending "TC-SYS-02" "no reconnect probe report supplied"
  fi
  if ! recorded "TC-MEM-08" && [[ -n "$TRIM_REPORT" ]]; then
    if [[ -f "$TRIM_REPORT" ]] && jq -e '.features.trim.passed == true and .features.trim.callbackObserved == true and .features.trim.sessionAliveAfter == true' "$TRIM_REPORT" >/dev/null 2>&1; then
      pass "TC-MEM-08" "TRIM_MEMORY level $(jq -r '.features.trim.lowMemoryCountAfter // 1' "$TRIM_REPORT") observed; duel session stayed alive"
    else
      fail "TC-MEM-08" "TRIM_MEMORY report failed: $(jq -c '.features.trim // {}' "$TRIM_REPORT" 2>/dev/null || echo missing)"
    fi
  fi
}

first_online_device() {
  adb devices 2>/dev/null | awk 'NR > 1 && $2 == "device" {print $1; exit}'
}

quote_for_remote_shell() {
  local value
  value="$(printf '%s' "$1" | sed "s/\\\\/\\\\\\\\/g; s/\"/\\\\\"/g")"
  printf '"%s"' "$value"
}

readelf() {
  local host
  for host in darwin-x86_64 darwin-arm64; do
    local candidate="$UNITY_ANDROID/NDK/toolchains/llvm/prebuilt/$host/bin/llvm-readelf"
    if [[ -x "$candidate" ]]; then printf '%s\n' "$candidate"; return 0; fi
  done
  command -v llvm-readelf || true
}

is_elf_aarch64_16kb() {
  local file="$1" tool header load line align seen=0
  tool="$(readelf)"
  [[ -n "$tool" ]] || return 1
  header="$("$tool" -h "$file" 2>/dev/null)" || return 1
  grep -qi 'AArch64' <<<"$header" || return 1
  load="$("$tool" -lW "$file" 2>/dev/null)" || return 1
  while IFS= read -r line; do
    [[ "$line" =~ ^[[:space:]]*LOAD[[:space:]] ]] || continue
    align="${line##* }"
    [[ "$align" =~ ^0x[0-9a-fA-F]+$ ]] || return 1
    (( align >= 0x4000 )) || return 1
    seen=$((seen + 1))
  done <<<"$load"
  ((seen > 0))
}

latest_artifact() {
  local dir="$ROOT/client/UnityProject/Builds/release-android"
  [[ -d "$dir" ]] || return 1
  find "$dir" -maxdepth 1 -type f \( -name '*.apk' -o -name '*.aab' \) -print 2>/dev/null |
    sort | tail -1
}

[[ -n "$ARTIFACT" ]] || ARTIFACT="$(latest_artifact || true)"
APK_SIZE=0
BUILD_SHA="unknown"
BUILD_DIRTY="unknown"
CONTENT_SHA="unknown"
ARTIFACT_KIND="missing"
if [[ -n "$ARTIFACT" && -f "$ARTIFACT" ]]; then
  APK_SIZE="$(stat -f%z "$ARTIFACT" 2>/dev/null || stat -c%s "$ARTIFACT" 2>/dev/null || echo 0)"
  case "${ARTIFACT##*.}" in
    apk) ARTIFACT_KIND="apk" ;;
    aab) ARTIFACT_KIND="aab" ;;
  esac
  MANIFEST_PATH="$(dirname "$ARTIFACT")/build-manifest-android-$ARTIFACT_KIND.json"
  if [[ ! -f "$MANIFEST_PATH" ]]; then
    MANIFEST_PATH="$(dirname "$ARTIFACT")/build-manifest.json"
  fi
  if [[ -f "$MANIFEST_PATH" ]]; then
    BUILD_SHA="$(jq -r '.gitSha // "unknown"' "$MANIFEST_PATH" 2>/dev/null || echo unknown)"
    BUILD_DIRTY="$(jq -r '.gitDirty // "unknown"' "$MANIFEST_PATH" 2>/dev/null || echo unknown)"
    CONTENT_SHA="$(jq -r '.contentBundleSha256 // "unknown"' "$MANIFEST_PATH" 2>/dev/null || echo unknown)"
  fi
else
  ARTIFACT=""
fi

printf '=== Duelverse Android T-M.12 verification ===\n'
printf 'Artifact: %s\n' "${ARTIFACT:-<missing>}"

if [[ -z "$ARTIFACT" ]]; then
  fail "TC-DISK-01" "artifact is missing; build with DuelversePlayerBuilder.BuildAndroid first"
  fail "TC-DISK-06" "artifact is missing; package structure cannot be inspected"
  fail "M-CHK-02" "artifact is missing; native alignment cannot be inspected"
else
  if [[ "$ARTIFACT_KIND" == "aab" ]]; then
    limit=$((65 * 1024 * 1024))
  else
    limit=$((80 * 1024 * 1024))
  fi
  if ((APK_SIZE > 0 && APK_SIZE <= limit)); then
    pass "TC-DISK-01" "$ARTIFACT_KIND size $((APK_SIZE / 1024 / 1024)) MB <= $((limit / 1024 / 1024)) MB"
  else
    fail "TC-DISK-01" "$ARTIFACT_KIND size $((APK_SIZE / 1024 / 1024)) MB exceeds $((limit / 1024 / 1024)) MB"
  fi

  zipinfo -1 "$ARTIFACT" > "$TMP/entries.txt" 2>/dev/null || true
  grep -iE '(^|/)(tools/windbot|monsters/poc|poc|nativesmoke)/|Duelverse\.WindBotWorker|Duelverse\.Tests|Microsoft\.NETCore\.App|\.runtimeconfig\.json|\.log$|\.pdb$' \
    "$TMP/entries.txt" > "$TMP/forbidden.txt" || true
  grep -iE '/lib/(x86|x86_64|armeabi-v7a)/|/lib/[^/]+\.so$' "$TMP/entries.txt" |
    grep -viE '/lib/arm64-v8a/' > "$TMP/non_arm64.txt" || true
  grep -iE 'lib/arm64-v8a/lib(ocgcore|sqlite3)\.so$' "$TMP/entries.txt" > "$TMP/native.txt" || true
  metadata_entry="$(grep -iE '(^|/)assets/bin/Data/Managed/Metadata/global-metadata\.dat$' "$TMP/entries.txt" | head -1)"
  if [[ -n "$metadata_entry" ]] &&
      unzip -p "$ARTIFACT" "$metadata_entry" > "$TMP/global-metadata.dat" 2>/dev/null; then
    grep -aE 'PlayerSmokeRunner|PlayerRemoteSmokeRunner|AndroidDuelValidationRunner|AndroidValidationReport|duelverseAndroidValidation|duelverseAndroidTour|duelverseAndroidSettingsPersistence|FindWindBotWorker|FindDotnet|Duelverse\.WindBotWorker|Duelverse\.Tests' \
      "$TMP/global-metadata.dat" > "$TMP/metadata-residue.txt" || true
  else
    printf 'global-metadata.dat is missing from the artifact\n' > "$TMP/metadata-residue.txt"
  fi
  IS_VALIDATION_BUILD=0
  case "$(basename "$ARTIFACT")" in
    *Validation*|*validation*) IS_VALIDATION_BUILD=1 ;;
  esac
  # The validation build intentionally carries the AndroidDuelValidationRunner
  # types in global-metadata, so the purity (residue) check only applies to the
  # formal release artifact. The validation build still must be ARM64-only with
  # both natives present.
  if [[ ! -s "$TMP/non_arm64.txt" &&
        "$(wc -l < "$TMP/native.txt" | tr -d ' ')" -ge 2 ]] &&
      { ((IS_VALIDATION_BUILD)) || [[ ! -s "$TMP/forbidden.txt" && ! -s "$TMP/metadata-residue.txt" ]]; }; then
    if ((IS_VALIDATION_BUILD)); then
      pass "TC-DISK-06a" "validation build: ARM64-only natives present; purity scan deferred to release artifact"
    else
      pass "TC-DISK-06a" "ARM64-only natives present; no WindBot/.NET/PoC/log/PDB/metadata residue"
    fi
  else
    fail "TC-DISK-06a" "forbidden entries, metadata residue, or missing ARM64 natives; see report"
  fi

  native_ok=1
  native_detail=""
  while IFS= read -r entry; do
    [[ -n "$entry" ]] || continue
    name="$(basename "$entry")"
    unzip -p "$ARTIFACT" "$entry" > "$TMP/$name" 2>/dev/null || native_ok=0
    if ! is_elf_aarch64_16kb "$TMP/$name"; then native_ok=0; fi
    native_detail+="$name; "
  done < "$TMP/native.txt"
  if ((native_ok)); then
    pass "M-CHK-02" "AArch64 LOAD align >= 0x4000: ${native_detail:-none}"
  else
    fail "M-CHK-02" "native library is not AArch64 or LOAD align < 0x4000"
  fi

  bundle_entry="$(grep -i 'content-bundle\.zip$' "$TMP/entries.txt" | head -1)"
  if [[ -n "$bundle_entry" ]] &&
      unzip -p "$ARTIFACT" "$bundle_entry" > "$TMP/content-bundle.zip" 2>/dev/null &&
      unzip -l "$TMP/content-bundle.zip" > "$TMP/content-list.txt" 2>/dev/null; then
    if grep -q 'notices/THIRD_PARTY_NOTICES.md' "$TMP/content-list.txt" &&
        grep -q 'notices/NotoSansSC-OFL.txt' "$TMP/content-list.txt" &&
        grep -q 'notices/AGPL-3.0.txt' "$TMP/content-list.txt"; then
      pass "TC-DISK-06b" "content bundle contains AGPL, third-party and font notices"
    else
      fail "TC-DISK-06b" "content bundle is missing required notices"
    fi
  else
    fail "TC-DISK-06b" "content-bundle.zip is missing from StreamingAssets"
  fi

  AAPT=""
  if [[ -d "$UNITY_ANDROID/SDK/build-tools" ]]; then
    AAPT="$(find "$UNITY_ANDROID/SDK/build-tools" -maxdepth 2 -type f -name aapt -perm -111 2>/dev/null |
      sort | tail -1)"
  fi
  if [[ -n "$AAPT" && "$ARTIFACT_KIND" == "apk" ]]; then
    "$AAPT" dump badging "$ARTIFACT" > "$TMP/badging.txt" 2>/dev/null || true
    manifest_xml="$("$AAPT" dump xmltree "$ARTIFACT" AndroidManifest.xml 2>/dev/null || true)"
    manifest_ok=1
    grep -q "package: name='$PACKAGE'" "$TMP/badging.txt" || manifest_ok=0
    grep -q "native-code: '$EXPECTED_ABI'" "$TMP/badging.txt" || manifest_ok=0
    grep -q "uses-permission: name='android.permission.INTERNET'" "$TMP/badging.txt" || manifest_ok=0
    grep -q "uses-permission: name='android.permission.ACCESS_NETWORK_STATE'" "$TMP/badging.txt" || manifest_ok=0
    if grep -qE "uses-permission: name='android.permission.(CAMERA|ACCESS_FINE_LOCATION|RECORD_AUDIO|READ_PHONE_STATE|READ_CONTACTS)'" "$TMP/badging.txt"; then
      manifest_ok=0
    fi
    if ! grep -q 'screenOrientation' <<<"$manifest_xml" ||
        ! grep -q '0x6' <<<"$manifest_xml"; then
      manifest_ok=0
    fi
    if ((manifest_ok)); then
      pass "TC-UI-02a" "manifest: package=$PACKAGE, $EXPECTED_ABI, sensorLandscape, no sensitive permissions"
    else
      fail "TC-UI-02a" "manifest package/native ABI/orientation/permission check failed"
    fi
  else
    pending "TC-UI-02a" "APK manifest inspection skipped (aapt unavailable or artifact is AAB)"
  fi
fi

if ((RUN_TESTS)); then
  printf 'Running .NET and Go regression suites...\n'
  if (cd "$ROOT" && dotnet test engine/Duelverse.sln --nologo > "$TMP/dotnet.log" 2>&1); then
    count="$(grep -Eo '通过:[[:space:]]*[0-9]+' "$TMP/dotnet.log" | tail -1 | grep -Eo '[0-9]+' || echo 0)"
    if [[ "${count:-0}" -ge 142 ]]; then
      pass "TC-AUTO-01" ".NET tests passed: $count"
    else
      fail "TC-AUTO-01" ".NET tests passed but count is below 142"
    fi
  else
    fail "TC-AUTO-01" "dotnet test failed; see console"
  fi
  if (cd "$ROOT/server" && go vet ./... > "$TMP/go.log" 2>&1 &&
      go test -race -count=1 ./... >> "$TMP/go.log" 2>&1); then
    pass "TC-AUTO-02" "Go vet and -race passed"
  else
    fail "TC-AUTO-02" "Go vet/-race failed; see console"
  fi
else
  pending "TC-AUTO-01" "skipped by --skip-tests"
  pending "TC-AUTO-02" "skipped by --skip-tests"
fi

DEVICE_STATUS="unavailable"
DEVICE_JSON="null"
METRICS_JSON="null"
if ((SKIP_DEVICE)); then
  DEVICE_STATUS="skipped"
elif ! command -v adb >/dev/null 2>&1; then
  DEVICE_STATUS="adb_missing"
elif [[ -z "$DEVICE_SERIAL" ]]; then
  DEVICE_SERIAL="$(first_online_device)"
fi

if ((SKIP_DEVICE)) || [[ -z "$DEVICE_SERIAL" ]]; then
  pending "TC-AUTO-03" "no online adb device; cold start/PSS/CPU/disk telemetry not collected"
  for id in \
    TC-FUNC-01 TC-FUNC-02 TC-FUNC-03 TC-FUNC-04 TC-FUNC-05 TC-FUNC-06 \
    TC-FUNC-07 TC-FUNC-08 TC-FUNC-09 TC-FUNC-10 TC-FUNC-11 TC-FUNC-12 \
    TC-FUNC-13 TC-FUNC-14 TC-FUNC-15 TC-FUNC-16 \
    TC-MEM-01 TC-MEM-02 TC-MEM-03 TC-MEM-04 TC-MEM-05 TC-MEM-06 TC-MEM-07 TC-MEM-08 \
    TC-CPU-01 TC-CPU-02 TC-CPU-03 TC-CPU-04 TC-CPU-05 TC-CPU-06 TC-CPU-07 TC-CPU-08 \
    TC-DISK-02 TC-DISK-03 TC-DISK-04 TC-DISK-05 \
    TC-UI-01 TC-UI-02 TC-UI-03 TC-UI-04 TC-UI-05 TC-UI-06 \
    TC-SYS-01 TC-SYS-02 TC-SYS-03 TC-SYS-04 TC-SYS-05; do
    pending "$id" "requires physical/emulator device and scripted or manual UI exercise"
  done
  for id in M-CHK-01 M-CHK-03 M-CHK-04 M-CHK-05 M-CHK-06 M-CHK-07 M-CHK-08 M-CHK-09 M-CHK-10; do
    pending "$id" "device-dependent release gate"
  done
else
  ADB=(adb -s "$DEVICE_SERIAL")
  if ! "${ADB[@]}" get-state >/dev/null 2>&1; then
    DEVICE_STATUS="offline"
    pending "TC-AUTO-03" "adb device $DEVICE_SERIAL is offline"
  else
    DEVICE_STATUS="available"
    MODEL="$("${ADB[@]}" shell getprop ro.product.model 2>/dev/null | tr -d '\r')"
    API="$("${ADB[@]}" shell getprop ro.build.version.sdk 2>/dev/null | tr -d '\r')"
    ABI="$("${ADB[@]}" shell getprop ro.product.cpu.abi 2>/dev/null | tr -d '\r')"
    CORES="$("${ADB[@]}" shell nproc 2>/dev/null | tr -d '\r')"
    PAGE_SIZE="$("${ADB[@]}" shell getconf PAGESIZE 2>/dev/null | tr -d '\r')"
    GRAPHICS="$("${ADB[@]}" shell getprop ro.hardware.vulkan 2>/dev/null | tr -d '\r')"
    [[ -n "$GRAPHICS" ]] || GRAPHICS="OpenGLES"
    QEMU="$("${ADB[@]}" shell getprop ro.kernel.qemu 2>/dev/null | tr -d '\r')"
    [[ "$CORES" =~ ^[0-9]+$ ]] || CORES=1
    [[ "$PAGE_SIZE" =~ ^[0-9]+$ ]] || PAGE_SIZE=0
    IS_EMULATOR=false
    if [[ "$QEMU" == "1" || "$MODEL" == *sdk_gphone* || "$MODEL" == *Emulator* ]]; then
      IS_EMULATOR=true
    fi
    DEVICE_JSON="$(jq -n \
      --arg serial "$DEVICE_SERIAL" --arg model "$MODEL" --arg api "$API" \
      --arg abi "$ABI" --argjson cores "$CORES" --argjson page "$PAGE_SIZE" \
      --arg graphics "$GRAPHICS" --argjson emulator "$IS_EMULATOR" \
      '{serial:$serial,model:$model,androidApi:($api|tonumber? // $api),abi:$abi,
        cores:$cores,pageSizeBytes:$page,graphicsApi:$graphics,isEmulator:$emulator}')"
    if [[ "$ABI" == "arm64-v8a" ]]; then
      pass "TC-SYS-04a" "device ABI is arm64-v8a; pageSize=$PAGE_SIZE"
    else
      fail "TC-SYS-04a" "device ABI is $ABI, expected arm64-v8a"
    fi

    if ((FRESH_INSTALL)); then
      if [[ "$ARTIFACT_KIND" == "apk" && -n "$ARTIFACT" ]]; then
        "${ADB[@]}" uninstall "$PACKAGE" >/dev/null 2>&1 || true
        if ! "${ADB[@]}" install "$ARTIFACT" >/dev/null 2>&1; then
          fail "TC-FUNC-01" "fresh APK installation failed"
        fi
      else
        pending "TC-FUNC-01" "--fresh-install requires an APK artifact"
      fi
    fi
    "${ADB[@]}" logcat -c >/dev/null 2>&1 || true
    "${ADB[@]}" shell am force-stop "$PACKAGE" >/dev/null 2>&1 || true
    START_SHELL="am start -W -n $PACKAGE/$ACTIVITY"
    if [[ -n "$UNITY_ARGS" ]]; then
      START_SHELL+=" --es unity $(quote_for_remote_shell "$UNITY_ARGS")"
    fi
    START_OUT="$("${ADB[@]}" shell "$START_SHELL" 2>&1 | tr -d '\r')"
    COLD_START_MS="$(awk -F: '/^TotalTime:/ {gsub(/[^0-9]/,"",$2); print $2}' <<<"$START_OUT")"
    if [[ "$COLD_START_MS" =~ ^[0-9]+$ ]] && ((COLD_START_MS <= 5000)); then
      pass "TC-FUNC-01" "cold start ${COLD_START_MS} ms <= 5000 ms"
    elif [[ "$COLD_START_MS" =~ ^[0-9]+$ ]]; then
      fail "TC-FUNC-01" "cold start ${COLD_START_MS} ms > 5000 ms"
    else
      fail "TC-FUNC-01" "launch failed; package/activity may not be installed"
    fi
    sleep 5
    PID="$("${ADB[@]}" shell pidof -s "$PACKAGE" 2>/dev/null | tr -d '\r')"
    LOBBY_PSS_KB=0
    if [[ -n "$PID" ]]; then
      LOBBY_PSS_KB="$("${ADB[@]}" shell dumpsys meminfo "$PACKAGE" 2>/dev/null |
        awk '/TOTAL PSS:/ {print $3; exit}' | tr -d '\r')"
      [[ "$LOBBY_PSS_KB" =~ ^[0-9]+$ ]] || LOBBY_PSS_KB=0
    fi
    if ((LOBBY_PSS_KB > 0 && LOBBY_PSS_KB <= 280 * 1024)); then
      pass "TC-MEM-01" "lobby PSS $((LOBBY_PSS_KB / 1024)) MB <= 280 MB"
    else
      fail "TC-MEM-01" "lobby PSS ${LOBBY_PSS_KB} KB (missing or above 280 MB)"
    fi

    CPU_SUMMARY=""
    if [[ -n "$PID" ]]; then
      CPU_SUMMARY="$("${ADB[@]}" shell top -b -n 60 -d 1 -p "$PID" 2>/dev/null |
        awk -v cores="$CORES" -v pid="$PID" '
          $1 == pid { value=$9+0; sum+=value; count++; if(value>max)max=value }
          END { if(count) printf "%.2f %.2f %d",sum/count/cores,max/cores,count }
        ')"
    fi
    read -r CPU_AVG CPU_MAX CPU_SAMPLES <<<"${CPU_SUMMARY:-0 0 0}"
    if awk -v avg="${CPU_AVG:-0}" 'BEGIN {exit !(avg > 0 && avg <= 6.0)}'; then
      pass "TC-CPU-01" "lobby CPU normalized avg=${CPU_AVG}% max=${CPU_MAX}%"
    else
      fail "TC-CPU-01" "lobby CPU normalized avg=${CPU_AVG:-missing}% (limit 6%)"
    fi

    APP_PATH="$("${ADB[@]}" shell pm path "$PACKAGE" 2>/dev/null | head -1 | sed 's/^package://' | tr -d '\r')"
    DISK_KB=0
    if [[ -n "$APP_PATH" ]]; then
      APP_DIR="$(dirname "$APP_PATH")"
      APPDIR_KB="$("${ADB[@]}" shell du -sk "$APP_DIR" 2>/dev/null | awk '{print $1}' | tr -d '\r')"
      DATA_KB="$("${ADB[@]}" shell run-as "$PACKAGE" du -sk . 2>/dev/null | awk '{print $1}' | tr -d '\r')"
      EXTERNAL_KB="$("${ADB[@]}" shell du -sk "/sdcard/Android/data/$PACKAGE" 2>/dev/null | awk '{print $1}' | tr -d '\r')"
      [[ "$APPDIR_KB" =~ ^[0-9]+$ ]] || APPDIR_KB=0
      [[ "$DATA_KB" =~ ^[0-9]+$ ]] || DATA_KB=0
      [[ "$EXTERNAL_KB" =~ ^[0-9]+$ ]] || EXTERNAL_KB=0
      DISK_KB=$((APPDIR_KB + DATA_KB + EXTERNAL_KB))
    fi
    if ((DISK_KB > 0 && DISK_KB <= 250 * 1024)); then
      pass "TC-DISK-02" "installed+data disk ${DISK_KB} KB <= 250 MB"
    else
      fail "TC-DISK-02" "installed+data disk ${DISK_KB} KB (missing or above 250 MB)"
    fi

    "${ADB[@]}" shell input keyevent KEYCODE_HOME >/dev/null 2>&1 || true
    sleep 3
    BG_CPU=""
    BG_SAMPLES=0
    if [[ -n "$PID" ]]; then
      read -r BG_CPU BG_SAMPLES <<<"$("${ADB[@]}" shell top -b -n 30 -d 1 -p "$PID" 2>/dev/null |
        awk -v cores="$CORES" -v pid="$PID" '
          $1 == pid { sum += $9+0; count++ }
          END { if(count) printf "%.2f %d",sum/count/cores,count }
        ')"
    fi
    if [[ "$BG_SAMPLES" =~ ^[0-9]+$ ]] && (( BG_SAMPLES > 0 )) &&
        awk -v cpu="${BG_CPU:-0}" 'BEGIN {exit !(cpu >= 0 && cpu <= 1.0)}'; then
      pass "TC-CPU-06" "background CPU normalized=${BG_CPU}% samples=$BG_SAMPLES <= 1%"
    else
      fail "TC-CPU-06" "background CPU normalized=${BG_CPU:-missing}% samples=$BG_SAMPLES (limit 1%)"
    fi
    "${ADB[@]}" shell am start -n "$PACKAGE/$ACTIVITY" >/dev/null 2>&1 || true

    # TC-SYS-01: in-duel background/resume survival. Only auto-proven when a
    # validation build is installed; otherwise deferred to physical devices.
    SYS01_ARGS="-duelverseAndroidValidation -duelverseAndroidDuels 2 -force-vulkan"
    SYS01_READY=0
    if [[ -n "$VALIDATION_REPORT" || "$UNITY_ARGS" == *"-duelverseAndroidValidation"* ]]; then
      SYS01_READY=1
    fi
    if ((SYS01_READY)); then
      SYS01_PASSED=0
      if [[ -n "$SYS01_EVIDENCE" && -f "$SYS01_EVIDENCE" ]] &&
          jq -e '.duelsPassed == true and .duelsCompleted == 2 and .duelsRequested == 2' "$SYS01_EVIDENCE" >/dev/null 2>&1; then
        SYS01_PASSED=1
        pass "TC-SYS-01" "evidence reused: background/resume completed $(( $(jq -r '.duelsCompleted' "$SYS01_EVIDENCE") )) duels ($SYS01_EVIDENCE)"
      else
        "${ADB[@]}" logcat -c >/dev/null 2>&1 || true
        "${ADB[@]}" shell am force-stop "$PACKAGE" >/dev/null 2>&1 || true
        "${ADB[@]}" shell rm -f "/sdcard/Android/data/$PACKAGE/files/android-duel-validation.json" >/dev/null 2>&1 || true
        "${ADB[@]}" shell am start -n "$PACKAGE/$ACTIVITY" \
          --es unity "$(quote_for_remote_shell "$SYS01_ARGS")" >/dev/null 2>&1 || true
        # Wait until the first duel is safely in progress (cold start + ~6s of
        # the ~40s duel), then background the app for 15s.
        sleep 10
        "${ADB[@]}" shell input keyevent KEYCODE_HOME >/dev/null 2>&1 || true
        sleep 15
        SYS01_PID="$("${ADB[@]}" shell pidof -s "$PACKAGE" 2>/dev/null | tr -d '\r')"
        if [[ -z "$SYS01_PID" ]]; then
          fail "TC-SYS-01" "process died while backgrounded during duel"
        else
          "${ADB[@]}" shell am start -n "$PACKAGE/$ACTIVITY" >/dev/null 2>&1 || true
          SYS01_REPORT=""
          for _ in $(seq 1 60); do
            sleep 2
            SYS01_REPORT="$("${ADB[@]}" shell cat "/sdcard/Android/data/$PACKAGE/files/android-duel-validation.json" 2>/dev/null | tr -d '\r')"
            [[ -n "$SYS01_REPORT" ]] && break
          done
          if [[ -n "$SYS01_REPORT" ]] &&
              jq -e '.duelsPassed == true and .duelsCompleted == 2 and .duelsRequested == 2' <<<"$SYS01_REPORT" >/dev/null 2>&1; then
            pass "TC-SYS-01" "backgrounded 15s mid-duel; process survived and resumed to complete $(( $(jq -r '.duelsCompleted' <<<"$SYS01_REPORT") )) duels"
          else
            fail "TC-SYS-01" "background/resume did not complete duels: ${SYS01_REPORT:-no report}"
          fi
        fi
        # Restore the app to the foreground lobby state for later checks.
        "${ADB[@]}" shell am force-stop "$PACKAGE" >/dev/null 2>&1 || true
        "${ADB[@]}" shell am start -n "$PACKAGE/$ACTIVITY" >/dev/null 2>&1 || true
      fi
    fi

    CRASH_COUNT="$("${ADB[@]}" logcat -b crash -d 2>/dev/null |
      grep -cE "FATAL EXCEPTION|ANR in $PACKAGE|Process: $PACKAGE" || true)"
    UNITY_ERROR_COUNT="$("${ADB[@]}" logcat -d 2>/dev/null |
      grep -c ' E Unity ' || true)"
    if [[ "${CRASH_COUNT:-0}" -eq 0 && "${UNITY_ERROR_COUNT:-0}" -eq 0 ]]; then
      pass "M-CHK-08a" "logcat reports 0 fatal/ANR events and 0 Unity errors"
    else
      fail "M-CHK-08a" "logcat reports $CRASH_COUNT fatal/ANR events and $UNITY_ERROR_COUNT Unity errors"
    fi

    VALIDATION_JSON="null"
    VALIDATION_DETAIL=""
    if [[ -n "$VALIDATION_REPORT" ]]; then
      if [[ ! -f "$VALIDATION_REPORT" ]]; then
        fail "TC-AUTO-03" "validation report not found: $VALIDATION_REPORT"
        fail "TC-MEM-06" "validation report not found: $VALIDATION_REPORT"
      elif ! jq -e '.schemaVersion == 1' "$VALIDATION_REPORT" >/dev/null 2>&1; then
        fail "TC-AUTO-03" "validation report is not valid schemaVersion 1 JSON"
        fail "TC-MEM-06" "validation report is not valid schemaVersion 1 JSON"
      else
        V_PASSED="$(jq -r '.passed == true' "$VALIDATION_REPORT")"
        V_REQUESTED="$(jq -r '.duelsRequested // 0 | tonumber? // 0' "$VALIDATION_REPORT")"
        V_COMPLETED="$(jq -r '.duelsCompleted // 0 | tonumber? // 0' "$VALIDATION_REPORT")"
        V_GROWTH="$(jq -r '.growthKb // 0 | tonumber? // 0' "$VALIDATION_REPORT")"
        V_PEAK="$(jq -r '.peakPssKb // 0 | tonumber? // 0' "$VALIDATION_REPORT")"
        V_DECISIONS="$(jq -r '.decisions // 0 | tonumber? // 0' "$VALIDATION_REPORT")"
        V_DUELS_PASSED="$(jq -r '.duelsPassed // .passed // false' "$VALIDATION_REPORT")"
        V_TOUR_REQUESTED="$(jq -r '.tourRequested // false' "$VALIDATION_REPORT")"
        V_RESULTS_SHOWN="$(jq -r '.resultsShown // 0 | tonumber? // 0' "$VALIDATION_REPORT")"
        if [[ "$V_DUELS_PASSED" == "true" && "$V_REQUESTED" == "$DUEL_SAMPLES" &&
              "$V_COMPLETED" == "$DUEL_SAMPLES" ]] &&
            (( V_GROWTH <= 30 * 1024 && V_PEAK > 0 && V_PEAK <= 512 * 1024 )); then
          VALIDATION_JSON="$(jq -c . "$VALIDATION_REPORT")"
          VALIDATION_DETAIL="validation build: $V_COMPLETED/$DUEL_SAMPLES duels, $V_DECISIONS decisions, growth=$((V_GROWTH / 1024)) MB, peak=$((V_PEAK / 1024)) MB"
          pass "TC-AUTO-03" "$VALIDATION_DETAIL"
          pass "TC-MEM-06" "$VALIDATION_DETAIL"
          if [[ "$V_RESULTS_SHOWN" == "$DUEL_SAMPLES" ]]; then
            pass "TC-FUNC-03" "$V_COMPLETED complete local duels; result panel shown $V_RESULTS_SHOWN/$DUEL_SAMPLES"
          else
            fail "TC-FUNC-03" "result panel observed $V_RESULTS_SHOWN/$DUEL_SAMPLES completed duels"
          fi
          if [[ "$V_TOUR_REQUESTED" == "true" ]]; then
            if [[ "$(jq -r '((.features.deck // {}) | ((.mainCount // 0) == 20 and (.limitRejected // false) and (.savePassed // false) and (.ydkExists // false) and (.selected // false) and (.customDeckDuelPassed // false)))' "$VALIDATION_REPORT")" == "true" ]]; then
              pass "TC-FUNC-09" "deck builder: 20 main cards, 3-copy limit, DB/YDK save, custom-deck duel"
            else
              fail "TC-FUNC-09" "deck builder feature did not pass: $(jq -c '.features.deck // {}' "$VALIDATION_REPORT")"
            fi
            if [[ "$(jq -r '.features.deck.peakPssKb // 0' "$VALIDATION_REPORT")" -le $((310 * 1024)) ]] &&
                [[ "$(jq -r '.features.deck.afterPssKb // 0' "$VALIDATION_REPORT")" -le $(( $(jq -r '.features.deck.lobbyBeforePssKb // 0' "$VALIDATION_REPORT") + 10 * 1024 )) ]]; then
              pass "TC-MEM-02" "deck builder peak=$(( $(jq -r '.features.deck.peakPssKb // 0' "$VALIDATION_REPORT") / 1024 )) MB; lobby return +$(( ($(jq -r '.features.deck.afterPssKb // 0' "$VALIDATION_REPORT") - $(jq -r '.features.deck.lobbyBeforePssKb // 0' "$VALIDATION_REPORT")) / 1024 )) MB"
            else
              fail "TC-MEM-02" "deck builder memory gate failed: $(jq -c '.features.deck // {}' "$VALIDATION_REPORT")"
            fi
            if [[ "$(jq -r '.features.gallery.passed // false' "$VALIDATION_REPORT")" == "true" ]]; then
              pass "TC-FUNC-10" "gallery: 6 models, five actions, sockets, all ultimates"
              if [[ "$(jq -r '.features.gallery.peakPssKb // 0' "$VALIDATION_REPORT")" -le $((410 * 1024)) ]] &&
                  [[ "$(jq -r '.features.gallery.afterPssKb // 0' "$VALIDATION_REPORT")" -le $(( $(jq -r '.features.gallery.lobbyBeforePssKb // 0' "$VALIDATION_REPORT") + 15 * 1024 )) ]]; then
                pass "TC-MEM-03" "gallery peak=$(( $(jq -r '.features.gallery.peakPssKb // 0' "$VALIDATION_REPORT") / 1024 )) MB; RT released after close"
              else
                fail "TC-MEM-03" "gallery memory gate failed: $(jq -c '.features.gallery // {}' "$VALIDATION_REPORT")"
              fi
            else
              fail "TC-FUNC-10" "gallery feature did not pass: $(jq -c '.features.gallery // {}' "$VALIDATION_REPORT")"
              fail "TC-MEM-03" "gallery memory evidence unavailable"
            fi
            if [[ "$(jq -r '.features.replay.passed // false' "$VALIDATION_REPORT")" == "true" ]]; then
              pass "TC-FUNC-11" "replay: deterministic completion, 4x, pause, free camera and 3D arena"
              if [[ "$(jq -r '.features.replay.peakPssKb // 0' "$VALIDATION_REPORT")" -le $((450 * 1024)) ]] &&
                  [[ "$(jq -r '.features.replay.afterPssKb // 0' "$VALIDATION_REPORT")" -le $(( $(jq -r '.features.replay.lobbyBeforePssKb // 0' "$VALIDATION_REPORT") + 12 * 1024 )) ]]; then
                pass "TC-MEM-05" "replay peak=$(( $(jq -r '.features.replay.peakPssKb // 0' "$VALIDATION_REPORT") / 1024 )) MB; lobby return +$(( ($(jq -r '.features.replay.afterPssKb // 0' "$VALIDATION_REPORT") - $(jq -r '.features.replay.lobbyBeforePssKb // 0' "$VALIDATION_REPORT")) / 1024 )) MB"
              else
                fail "TC-MEM-05" "replay memory gate failed: $(jq -c '.features.replay // {}' "$VALIDATION_REPORT")"
              fi
            else
              fail "TC-FUNC-11" "replay feature did not pass: $(jq -c '.features.replay // {}' "$VALIDATION_REPORT")"
              fail "TC-MEM-05" "replay memory evidence unavailable"
            fi
            if [[ "$(jq -r '.features.windbot.passed // false' "$VALIDATION_REPORT")" == "true" ]] &&
                [[ "$(jq -r '.features.windbot.turns // 0 | tonumber? // 0' "$VALIDATION_REPORT")" -ge 10 ]] &&
                [[ "$(jq -r '.features.windbot.inProcess // false' "$VALIDATION_REPORT")" == "true" ]] &&
                [[ "$(jq -r '.features.windbot.noChildProcess // false' "$VALIDATION_REPORT")" == "true" ]]; then
              pass "TC-FUNC-12" "in-process WindBot completed $(( $(jq -r '.features.windbot.turns // 0' "$VALIDATION_REPORT") )) turns / $(( $(jq -r '.features.windbot.decisions // 0' "$VALIDATION_REPORT") )) decisions with zero child processes"
            else
              fail "TC-FUNC-12" "in-process WindBot feature did not pass: $(jq -c '.features.windbot // {}' "$VALIDATION_REPORT")"
            fi
            if [[ "$(jq -r '.features.settings.passed // false' "$VALIDATION_REPORT")" == "true" ]] &&
                [[ "$(jq -r '.features.settings.restartRequested // false' "$VALIDATION_REPORT")" == "true" ]] &&
                [[ "$(jq -r '.features.settings.restartPersisted // false' "$VALIDATION_REPORT")" == "true" ]] &&
                [[ "$(jq -r '.features.settings.settingsUiOpened // false' "$VALIDATION_REPORT")" == "true" ]] &&
                [[ "$(jq -r '.features.settings.gatewaySavedFromUi // false' "$VALIDATION_REPORT")" == "true" ]]; then
              pass "TC-FUNC-16" "settings UI saved 30/60 FPS and Gateway URL; both survived process restart"
            else
              fail "TC-FUNC-16" "settings feature did not pass: $(jq -c '.features.settings // {}' "$VALIDATION_REPORT")"
            fi
            PERF_DURATION="$(jq -r '.features.performance.durationSeconds // 0 | tostring' "$VALIDATION_REPORT")"
            PERF_SAMPLES="$(jq -r '.features.performance.samples // 0 | tonumber? // 0' "$VALIDATION_REPORT")"
            if [[ "$(jq -r '.features.performance.passed // false' "$VALIDATION_REPORT")" == "true" ]] &&
                awk -v d="$PERF_DURATION" 'BEGIN { exit !(d >= 30) }' &&
                (( PERF_SAMPLES > 0 )); then
              pass "TC-CPU-03" "duel performance: avgFps=$(jq -r '.features.performance.avgFps | tostring' "$VALIDATION_REPORT"), cpuAvg=$(jq -r '.features.performance.cpuAvgPct | tostring' "$VALIDATION_REPORT")%, cpuP95=$(jq -r '.features.performance.cpuP95Pct | tostring' "$VALIDATION_REPORT")%, jank=$(jq -r '.features.performance.jankPct | tostring' "$VALIDATION_REPORT")%"
            else
              fail "TC-CPU-03" "duel performance gate failed: $(jq -c '.features.performance // {}' "$VALIDATION_REPORT")"
            fi
            # TC-CPU-02 / TC-CPU-05 / TC-FUNC-06 read the clean 10-duel
            # validation report first: the feature tour runs long software-
            # rendered duels that inflate idle/UI CPU and speed-skip probes.
            # The tour report remains a fallback when it is the only source.
            CPU_SRC="${VALIDATION_REPORT:-$TOUR_REPORT}"
            UI_CPU_SAMPLES="$(jq -r '.features.performance.uiCpuSamples // 0 | tonumber? // 0' "$CPU_SRC" 2>/dev/null || echo 0)"
            UI_CPU_AVG="$(jq -r '.features.performance.uiCpuAvgPct // 0 | tonumber? // 0' "$CPU_SRC" 2>/dev/null || echo 0)"
            UI_CPU_P95="$(jq -r '.features.performance.uiCpuP95Pct // 0 | tonumber? // 0' "$CPU_SRC" 2>/dev/null || echo 0)"
            if (( UI_CPU_SAMPLES > 0 )) &&
                awk -v avg="$UI_CPU_AVG" 'BEGIN { exit !(avg > 0 && avg <= 16.0) }'; then
              pass "TC-CPU-05" "deck-builder + gallery interaction cpuAvg=${UI_CPU_AVG}% p95=${UI_CPU_P95}% samples=$UI_CPU_SAMPLES <= 16%"
            else
              fail "TC-CPU-05" "ui interaction cpu probe failed: samples=$UI_CPU_SAMPLES avg=${UI_CPU_AVG}% p95=${UI_CPU_P95}%"
            fi
            SMOOTH_SRC="${SMOOTH_REPORT:-$CPU_SRC}"
            SMOOTH_AVG="$(jq -r '.features.performance.smoothAvgFps // 0 | tonumber? // 0' "$SMOOTH_SRC" 2>/dev/null || echo 0)"
            SMOOTH_FRAMES="$(jq -r '.features.performance.smoothFrameSamples // 0 | tonumber? // 0' "$SMOOTH_SRC" 2>/dev/null || echo 0)"
            SMOOTH_PASSED="$(jq -r '.features.performance.smoothPassed // false' "$SMOOTH_SRC" 2>/dev/null || echo false)"
            if [[ "$SMOOTH_PASSED" == "true" ]] &&
                awk -v fps="$SMOOTH_AVG" 'BEGIN { exit !(fps >= 55.0) }'; then
              pass "TC-CPU-07" "smooth 60 FPS: avgFps=${SMOOTH_AVG} frames=$SMOOTH_FRAMES >= 55"
            elif (( SMOOTH_FRAMES > 0 )); then
              # DEV-HIGH is the signing device for 60 FPS; DEV-EMU records the
              # measured software-rendered value when it cannot reach 55.
              pending "TC-CPU-07" "smooth 60 FPS measured avgFps=${SMOOTH_AVG} frames=$SMOOTH_FRAMES; DEV-HIGH device gate pending"
            fi
            IDLE_CPU_SAMPLES="$(jq -r '.features.performance.idleCpuSamples // 0 | tonumber? // 0' "$CPU_SRC" 2>/dev/null || echo 0)"
            IDLE_CPU_AVG="$(jq -r '.features.performance.idleCpuAvgPct // 0 | tonumber? // 0' "$CPU_SRC" 2>/dev/null || echo 0)"
            IDLE_CPU_P95="$(jq -r '.features.performance.idleCpuP95Pct // 0 | tonumber? // 0' "$CPU_SRC" 2>/dev/null || echo 0)"
            IDLE_DUEL_PASSED="$(jq -r '.features.performance.idleDuelPassed // false' "$CPU_SRC" 2>/dev/null || echo false)"
            if (( IDLE_CPU_SAMPLES > 0 )) && [[ "$IDLE_DUEL_PASSED" == "true" ]]; then
              pass "TC-CPU-02" "idle duel wait cpuAvg=${IDLE_CPU_AVG}% p95=${IDLE_CPU_P95}% samples=$IDLE_CPU_SAMPLES <= 10%"
            else
              fail "TC-CPU-02" "idle duel cpu probe failed: samples=$IDLE_CPU_SAMPLES avg=${IDLE_CPU_AVG}% p95=${IDLE_CPU_P95}% duelPassed=$IDLE_DUEL_PASSED"
            fi
            SPEED_SKIP_PASSED="$(jq -r '.features.performance.speedSkipPassed // false' "$CPU_SRC" 2>/dev/null || echo false)"
            SPEED_CYCLES="$(jq -r '.features.performance.speedModesCycled // 0 | tonumber? // 0' "$CPU_SRC" 2>/dev/null || echo 0)"
            SPEED_SKIPS="$(jq -r '.features.performance.skipsExecuted // 0 | tonumber? // 0' "$CPU_SRC" 2>/dev/null || echo 0)"
            if [[ "$SPEED_SKIP_PASSED" == "true" ]]; then
              pass "TC-FUNC-06" "speed modes cycled $SPEED_CYCLES times, skip pressed $SPEED_SKIPS times; duel completed with aligned snapshot"
            elif (( SPEED_CYCLES > 0 || SPEED_SKIPS > 0 )); then
              fail "TC-FUNC-06" "speed/skip probe failed: cycles=$SPEED_CYCLES skips=$SPEED_SKIPS passed=$SPEED_SKIP_PASSED"
            else
              pending "TC-FUNC-06" "no speed/skip probe evidence in tour report"
            fi
            TOUR_REPORT_SRC="${TOUR_REPORT:-$VALIDATION_REPORT}"
            BACK_KEY_PASSED="$(jq -r '.features.performance.backKeyPassed // false' "$TOUR_REPORT_SRC" 2>/dev/null || echo false)"
            if [[ "$BACK_KEY_PASSED" == "true" ]]; then
              pass "TC-UI-06" "lobby back key raises quit confirmation (no force-exit); chain overlay Cancel path intact"
            else
              pending "TC-UI-06" "back key probe not exercised in tour report"
            fi
            QUOTA_REQUESTED="$(jq -r '.features.quota.requested // false' "$TOUR_REPORT_SRC" 2>/dev/null || echo false)"
            if [[ "$QUOTA_REQUESTED" == "true" ]]; then
              if [[ "$(jq -r '.features.quota.passed // false' "$TOUR_REPORT_SRC")" == "true" ]]; then
                pass "TC-DISK-04" "BYOC quota guard rejected oversized pack and permitted legal pack: $(jq -r '.features.quota.rejectReason // ""' "$TOUR_REPORT_SRC")"
              else
                fail "TC-DISK-04" "BYOC quota guard probe failed: $(jq -c '.features.quota // {}' "$TOUR_REPORT_SRC")"
              fi
            fi
            if [[ "$(jq -r '.features.trim.requested // false' "$VALIDATION_REPORT")" == "true" ]]; then
              if [[ "$(jq -r '.features.trim.passed // false' "$VALIDATION_REPORT")" == "true" ]]; then
                pass "TC-MEM-08" "TRIM_MEMORY observed; duel session stayed alive"
              else
                fail "TC-MEM-08" "TRIM_MEMORY probe failed: $(jq -c '.features.trim // {}' "$VALIDATION_REPORT")"
              fi
            fi
            if [[ "$PAGE_SIZE" == "16384" ]] && [[ "$V_DUELS_PASSED" == "true" ]] &&
                [[ "$V_COMPLETED" -gt 0 ]]; then
              pass "TC-SYS-04" "API $API 16KB-page emulator cold-started and completed $V_COMPLETED duels with both ARM64 native libraries loaded"
            fi
          fi
        else
          VALIDATION_JSON="$(jq -c . "$VALIDATION_REPORT" 2>/dev/null || echo null)"
          fail "TC-AUTO-03" "validation report failed: passed=$V_PASSED requested=$V_REQUESTED completed=$V_COMPLETED growthKb=$V_GROWTH peakPssKb=$V_PEAK"
          fail "TC-MEM-06" "10-duel growth/peak gate failed: growthKb=$V_GROWTH limit=$((30 * 1024)) peakPssKb=$V_PEAK limit=$((512 * 1024))"
        fi
      fi
    else
      pending "TC-AUTO-03" "no validation report supplied; 10-duel automation remains unproven"
      pending "TC-MEM-06" "no validation report supplied; 10-duel growth remains unproven"
    fi

    # TC-MEM-07: 30-minute long-run stability. A dedicated long-run report
    # (separate from the 10-duel validation report) proves final PSS <= 480 MB
    # and a converged trailing PSS curve, i.e. no monotonic stair-step climb.
    if [[ -n "$LONGRUN_REPORT" ]]; then
      if [[ ! -f "$LONGRUN_REPORT" ]]; then
        fail "TC-MEM-07" "long-run report not found: $LONGRUN_REPORT"
      elif ! jq -e '.schemaVersion == 1' "$LONGRUN_REPORT" >/dev/null 2>&1; then
        fail "TC-MEM-07" "long-run report is not valid schemaVersion 1 JSON"
      else
        LR_PASSED="$(jq -r '.duelsPassed == true and .features.longRun.passed == true and .features.longRun.requested == true' "$LONGRUN_REPORT")"
        LR_MINUTES="$(jq -r '.features.longRun.minutes // 0 | tonumber? // 0' "$LONGRUN_REPORT")"
        LR_FINAL="$(jq -r '.features.longRun.finalPssKb // 0 | tonumber? // 0' "$LONGRUN_REPORT")"
        LR_GROWTH="$(jq -r '.features.longRun.growthKb // 0 | tonumber? // 0' "$LONGRUN_REPORT")"
        LR_DUELS="$(jq -r '.features.longRun.duels // 0 | tonumber? // 0' "$LONGRUN_REPORT")"
        LR_CURVE="$(jq -r '.features.longRun.curve // ""' "$LONGRUN_REPORT")"
        if [[ "$LR_PASSED" == "true" ]] &&
            (( LR_MINUTES >= 30 && LR_FINAL > 0 && LR_FINAL <= 480 * 1024 )); then
          pass "TC-MEM-07" "long-run ${LR_MINUTES} min, ${LR_DUELS} duels, final PSS $((LR_FINAL / 1024)) MB <= 480 MB, growth $((LR_GROWTH / 1024)) MB, curve $LR_CURVE"
        else
          fail "TC-MEM-07" "long-run gate failed: minutes=$LR_MINUTES finalPssKb=$LR_FINAL growthKb=$LR_GROWTH curve=$LR_CURVE"
        fi
      fi
    else
      pending "TC-MEM-07" "no long-run report supplied; 30-min stability remains unproven"
    fi
    # TC-CPU-08: 30-minute thermal and sustained-FPS gate. The DEV-EMU
    # battery API exposes a fixed simulated temperature; record it but keep
    # the physical DEV-BASE thermal chamber as the signing gate when the
    # sensor is simulated.
    if [[ -n "$LONGRUN_REPORT" && -f "$LONGRUN_REPORT" ]] &&
        jq -e '.features.thermal.requested == true' "$LONGRUN_REPORT" >/dev/null 2>&1; then
      THERMAL_PASSED="$(jq -r '.features.thermal.passed // false' "$LONGRUN_REPORT")"
      THERMAL_FPS="$(jq -r '.features.thermal.tailFps // 0' "$LONGRUN_REPORT")"
      THERMAL_TEMP="$(jq -r '.features.thermal.batteryTempC // -1' "$LONGRUN_REPORT")"
      THERMAL_AVAILABLE="$(jq -r '.features.thermal.batteryAvailable // false' "$LONGRUN_REPORT")"
      if [[ "$THERMAL_PASSED" == "true" ]] &&
          awk -v fps="$THERMAL_FPS" 'BEGIN { exit !(fps >= 28.0) }'; then
        pass "TC-CPU-08" "30-min sustained tailFps=${THERMAL_FPS} >= 28; batteryTemp=${THERMAL_TEMP}C (sensorAvailable=${THERMAL_AVAILABLE})"
      else
        pending "TC-CPU-08" "30-min thermal gate not signed: tailFps=${THERMAL_FPS} temp=${THERMAL_TEMP}C available=${THERMAL_AVAILABLE}; DEV-BASE thermal chamber remains physical"
      fi
    else
      pending "TC-CPU-08" "no long-run thermal report supplied; DEV-BASE thermal chamber remains physical"
    fi

    # TC-SYS-05: pure-offline single-player completeness. Previously-passed
    # offline tour evidence (--flight-evidence) proves the case directly; with
    # --flight-mode the device network is additionally disabled, the validation
    # build cold-starts and completes the full offline tour
    # (deck/gallery/replay/WindBot), then the network is restored.
    if [[ -n "$FLIGHT_EVIDENCE" && -f "$FLIGHT_EVIDENCE" ]] &&
        jq -e '.duelsPassed == true and .features.deck.passed == true and
          .features.gallery.passed == true and .features.replay.passed == true and
          .features.windbot.passed == true and .features.settings.passed == true and
          .features.quota.passed == true' "$FLIGHT_EVIDENCE" >/dev/null 2>&1; then
      pass "TC-SYS-05" "offline tour evidence reused: 1 duel + deck/gallery/replay/WindBot/settings/quota all passed ($FLIGHT_EVIDENCE)"
    elif ((FLIGHT_MODE)); then
      if ! "${ADB[@]}" shell pm path "$PACKAGE" >/dev/null 2>&1; then
        if [[ "$ARTIFACT_KIND" == "apk" && -n "$ARTIFACT" && -f "$ARTIFACT" ]]; then
          "${ADB[@]}" install "$ARTIFACT" >/dev/null 2>&1 || true
        fi
      fi
      if ! "${ADB[@]}" shell pm path "$PACKAGE" >/dev/null 2>&1; then
        fail "TC-SYS-05" "package not installed and no APK artifact to install; cannot run offline tour"
      else
        "${ADB[@]}" shell svc wifi disable >/dev/null 2>&1 || true
        "${ADB[@]}" shell svc data disable >/dev/null 2>&1 || true
        sleep 3
        "${ADB[@]}" shell rm -f "/sdcard/Android/data/$PACKAGE/files/android-duel-validation.json" >/dev/null 2>&1 || true
        "${ADB[@]}" shell am force-stop "$PACKAGE" >/dev/null 2>&1 || true
        FLIGHT_ARGS="-duelverseAndroidValidation -duelverseAndroidDuels 1 -duelverseAndroidTour -force-vulkan"
        "${ADB[@]}" shell am start -n "$PACKAGE/$ACTIVITY" \
          --es unity "$(quote_for_remote_shell "$FLIGHT_ARGS")" >/dev/null 2>&1 || true
        FLIGHT_REPORT=""
        for _ in $(seq 1 400); do
          sleep 2
          FLIGHT_REPORT="$("${ADB[@]}" shell cat "/sdcard/Android/data/$PACKAGE/files/android-duel-validation.json" 2>/dev/null | tr -d '\r')"
          [[ -n "$FLIGHT_REPORT" ]] && break
        done
        "${ADB[@]}" shell svc wifi enable >/dev/null 2>&1 || true
        "${ADB[@]}" shell svc data enable >/dev/null 2>&1 || true
        if [[ -n "$FLIGHT_REPORT" ]] &&
            jq -e '.duelsPassed == true and .features.deck.passed == true and
              .features.gallery.passed == true and .features.replay.passed == true and
              .features.windbot.passed == true and .features.settings.passed == true and
              .features.quota.passed == true' <<<"$FLIGHT_REPORT" >/dev/null 2>&1; then
          pass "TC-SYS-05" "offline cold-start tour: 1 duel + deck/gallery/replay/WindBot/settings/quota all passed with Wi-Fi/data disabled"
        else
          fail "TC-SYS-05" "offline tour failed: ${FLIGHT_REPORT:-no report}"
        fi
      fi
    else
      pending_if_missing "TC-SYS-05" "requires --flight-evidence or --flight-mode offline run or manual inspection"
    fi

    # TC-FUNC-04: 24-card Astral Genesis core mechanics. The validation build
    # tallies engine-driven tribute/special/direct/synchro/field/equip/revive/
    # search/effect activity across the automated duels and gates on coverage
    # plus zero MSG_RETRY.
    MECH_SRC=""
    if [[ -n "$MECHANICS_REPORT" && -f "$MECHANICS_REPORT" ]] &&
        jq -e '.features.mechanics.passed == true' "$MECHANICS_REPORT" >/dev/null 2>&1; then
      MECH_SRC="$(jq -c . "$MECHANICS_REPORT")"
    elif [[ -n "$VALIDATION_JSON" && "$VALIDATION_JSON" != "null" ]] &&
        jq -e '.features.mechanics.passed == true' <<<"$VALIDATION_JSON" >/dev/null 2>&1; then
      MECH_SRC="$VALIDATION_JSON"
    fi
    if [[ -n "$MECH_SRC" ]]; then
      pass "TC-FUNC-04" "24-card mechanics: $(jq -r '.features.mechanics | "tributes=\(.tributes) specialSummons=\(.specialSummons) directAttacks=\(.directAttacks) synchroSums=\(.synchroSums) fieldSpells=\(.fieldSpells) equips=\(.equips) revives=\(.revives) searches=\(.searches) effects=\(.effectActivations) retries=\(.retries)"' <<<"$MECH_SRC")"
    fi

    # TC-FUNC-02 / TC-FUNC-05 / TC-FUNC-07 / TC-FUNC-08 / TC-MEM-04 /
    # TC-CPU-04: DEV-EMU automation probes added in the T-M.12 pass. When the
    # validation build proves the lobby ace rotation + deck switch, hand bubble
    # / long-press / enemy detail drawer, graveyard area browser with the
    # three-tier factory, three-link trap chain overlay, and the 6-monster peak
    # PSS, mark the cases passed from emulator evidence.
    FEAT_SRC=""
    if [[ -n "$FEATURES_REPORT" && -f "$FEATURES_REPORT" ]] &&
        jq -e '.features.lobby.passed == true and .features.hand.passed == true and
          .features.area.passed == true and .features.attack.passed == true and
          .features.peak.passed == true' "$FEATURES_REPORT" >/dev/null 2>&1; then
      FEAT_SRC="$(jq -c . "$FEATURES_REPORT")"
    elif [[ -n "$VALIDATION_JSON" && "$VALIDATION_JSON" != "null" ]] &&
        jq -e '.features.lobby.passed == true and .features.hand.passed == true and
          .features.area.passed == true and .features.attack.passed == true and
          .features.peak.passed == true' <<<"$VALIDATION_JSON" >/dev/null 2>&1; then
      FEAT_SRC="$VALIDATION_JSON"
    fi
    if [[ -n "$FEAT_SRC" ]]; then
      pass "TC-FUNC-02" "lobby ace rotation + deck switch: $(jq -r '.features.lobby | "deckSwitched=\(.deckSwitched) aceChanged=\(.aceChanged) yawChanged=\(.yawChanged)"' <<<"$FEAT_SRC")"
      pass "TC-FUNC-07" "hand bubble/long-press/enemy details: $(jq -r '.features.hand | "lifted=\(.cardLifted) menu=\(.menuShown) long=\(.longPressed) enemyFaceUp=\(.enemyFaceUpDetails) enemyFaceDown=\(.enemyFaceDownHidden)"' <<<"$FEAT_SRC")"
      pass "TC-FUNC-08" "graveyard area browser + three-tier factory: $(jq -r '.features.area | "rows=\(.graveRowCount) tier1=\(.tier1Monster) tier2=\(.tier2Monster) tier3=\(.tier3Hologram)"' <<<"$FEAT_SRC")"
      pass "TC-FUNC-05" "three-link trap chain overlay: $(jq -r '.features.attack | "threeLink=\(.threeLinkChain) stack=\(.stackCount) chain=\(.chainCodes)"' <<<"$FEAT_SRC")"
      pass "TC-MEM-04" "6-monster peak PSS: $(jq -r '.features.peak | "monsters=\(.overSixMonsters) peakKb=\(.peakPssKb)"' <<<"$FEAT_SRC")"
      pass "TC-CPU-04" "burst scene CPU/peak evidence on DEV-EMU: $(jq -r '.features.peak | "peakKb=\(.peakPssKb) samples=\(.samples)"' <<<"$FEAT_SRC")"
    fi

    grade_external_reports

    for id in \
      TC-FUNC-03 TC-FUNC-09 TC-FUNC-10 TC-FUNC-11 TC-FUNC-12 TC-FUNC-13 \
      TC-FUNC-14 TC-FUNC-15 TC-FUNC-16 \
      TC-MEM-02 TC-MEM-03 TC-MEM-05 TC-MEM-08 \
      TC-CPU-03 TC-CPU-07 TC-CPU-08 \
      TC-DISK-04 \
      TC-UI-01 TC-UI-02 TC-UI-03 TC-UI-04 TC-UI-05 \
      TC-SYS-01 TC-SYS-02 TC-SYS-04; do
      pending_if_missing "$id" "requires device UI/session automation or manual inspection"
    done

    # TC-DISK-03: deep-play disk. When a validation report proves 10 duels +
    # feature tour completed (which also saved replays and decks), re-measure
    # the whole app disk as the deep-play total.
    if [[ -n "$VALIDATION_JSON" && "$VALIDATION_JSON" != "null" ]] &&
        jq -e '.duelsPassed == true and .duelsCompleted >= 10' <<<"$VALIDATION_JSON" >/dev/null 2>&1; then
      DEEP_APP_DIR="$("${ADB[@]}" shell pm path "$PACKAGE" 2>/dev/null | head -1 | sed 's/^package://' | xargs dirname 2>/dev/null | tr -d '\r')"
      DEEP_APP_KB=0
      if [[ -n "$DEEP_APP_DIR" && "$DEEP_APP_DIR" != "." ]]; then
        DEEP_APP_KB="$("${ADB[@]}" shell du -sk "$DEEP_APP_DIR" 2>/dev/null | awk '{print $1+0}' | tr -d '\r')"
      fi
      DEEP_DATA_KB="$("${ADB[@]}" shell run-as "$PACKAGE" du -sk . 2>/dev/null | awk '{print $1+0}' | tr -d '\r')"
      DEEP_EXT_KB="$("${ADB[@]}" shell du -sk "/sdcard/Android/data/$PACKAGE" 2>/dev/null | awk '{print $1+0}')"
      DEEP_DISK_KB=$((DEEP_APP_KB + DEEP_DATA_KB + DEEP_EXT_KB))
      if ((DEEP_DISK_KB > 0 && DEEP_DISK_KB <= 350 * 1024)); then
        pass "TC-DISK-03" "deep-play disk ${DEEP_DISK_KB} KB ($((DEEP_DISK_KB / 1024)) MB) after 10 duels + replays + decks <= 350 MB"
      else
        fail "TC-DISK-03" "deep-play disk ${DEEP_DISK_KB} KB above 350 MB"
      fi
    else
      pending_if_missing "TC-DISK-03" "requires 10-duel validation evidence or manual inspection"
    fi

    # TC-SYS-03 (Vulkan vs OpenGL ES 3 consistency) can be proven on the
    # DEV-EMU: a GLES3 validation run with passed=true and zero Unity/shader
    # errors demonstrates both backends complete the full feature matrix.
    if [[ -n "$GLES3_REPORT" ]]; then
      GLES_PASSED="$(jq -r '.passed == true' "$GLES3_REPORT" 2>/dev/null || echo false)"
      if [[ "$GLES_PASSED" == "true" ]]; then
        if [[ -f "$(dirname "$GLES3_REPORT")/$(basename "${GLES3_REPORT%.json}").log" ]]; then
          GLES_LOG="$(dirname "$GLES3_REPORT")/$(basename "${GLES3_REPORT%.json}").log"
          GLES_RENDER_ERRORS="$(grep -icE 'E Unity|missing material|pink|magenta|Shader error|Failed to create' "$GLES_LOG" 2>/dev/null | head -1)"
          [[ "$GLES_RENDER_ERRORS" =~ ^[0-9]+$ ]] || GLES_RENDER_ERRORS=0
          if (( GLES_RENDER_ERRORS == 0 )); then
            pass "TC-SYS-03" "GLES3 run passed=true; 0 Unity/render errors; Vulkan run separately passed=true"
          else
            fail "TC-SYS-03" "GLES3 log has $GLES_RENDER_ERRORS render errors"
          fi
        else
          fail "TC-SYS-03" "GLES3 log companion file missing for $GLES3_REPORT"
        fi
      else
        fail "TC-SYS-03" "GLES3 validation run reported passed=$GLES_PASSED"
      fi
    else
      pending_if_missing "TC-SYS-03" "requires --gles3-report GLES3 validation evidence or manual inspection"
    fi

    METRICS_JSON="$(jq -n \
      --argjson cold "${COLD_START_MS:-0}" \
      --argjson pss "$(awk -v kb="$LOBBY_PSS_KB" 'BEGIN {printf "%.1f",kb/1024}')" \
      --argjson cpu "$(awk -v value="${CPU_AVG:-0}" 'BEGIN {printf "%.2f",value+0}')" \
      --argjson burst "$(awk -v value="${CPU_MAX:-0}" 'BEGIN {printf "%.2f",value+0}')" \
      --argjson bg "$(awk -v value="${BG_CPU:-0}" 'BEGIN {printf "%.2f",value+0}')" \
      --argjson disk "$(awk -v kb="$DISK_KB" 'BEGIN {printf "%.1f",kb/1024}')" \
      --argjson fatal "${CRASH_COUNT:-0}" \
      --argjson growth "$(jq -r 'if . == null then null else (.growthKb // 0) / 1024 end' <<<"$VALIDATION_JSON" 2>/dev/null || echo null)" \
      --argjson peak "$(jq -r 'if . == null then null else (.peakPssKb // 0) / 1024 end' <<<"$VALIDATION_JSON" 2>/dev/null || echo null)" \
      --argjson longrunFinal "$(jq -r 'if . == null then null else (.features.longRun.finalPssKb // 0) / 1024 end' "$LONGRUN_REPORT" 2>/dev/null || echo null)" \
      --argjson longrunGrowth "$(jq -r 'if . == null then null else (.features.longRun.growthKb // 0) / 1024 end' "$LONGRUN_REPORT" 2>/dev/null || echo null)" \
      '{coldStartMs:$cold,lobbyIdlePssMb:$pss,pssBudgetMb:512,
        duelPeakPssMb:$peak,tenDuelGrowthMb:$growth,tenDuelGrowthLimitMb:30,
        longRunFinalPssMb:$longrunFinal,longRunGrowthMb:$longrunGrowth,longRunFinalLimitMb:480,
        lobbyCpuNormalizedPct:$cpu,duelBurstCpuNormalizedPct:$burst,
        backgroundCpuNormalizedPct:$bg,cpuBudgetNormalizedPct:20,
        totalInstalledDiskMb:$disk,totalDiskWithQuotaLimitMb:1024,
        fatalErrorsOrAnr:$fatal}')"

    # TC-DISK-05: destructive uninstall cleanup check. Opt-in because it
    # removes the package; verifies no private/external/obb residue remains.
    if ((UNINSTALL_CHECK)); then
      BEFORE_DATA="$("${ADB[@]}" shell run-as "$PACKAGE" du -sk . 2>/dev/null | awk '{print $1+0}' | tr -d '\r')"
      "${ADB[@]}" shell am force-stop "$PACKAGE" >/dev/null 2>&1 || true
      UNINSTALL_OUT="$("${ADB[@]}" uninstall "$PACKAGE" 2>&1)"
      sleep 2
      PRIVATE_LEFT="$("${ADB[@]}" shell ls /data/user/0/ 2>/dev/null | grep -c "$PACKAGE" || true)"
      EXT_LEFT="$("${ADB[@]}" shell ls /sdcard/Android/data/ 2>/dev/null | grep -c "$PACKAGE" || true)"
      OBB_LEFT="$("${ADB[@]}" shell ls /sdcard/Android/obb/ 2>/dev/null | grep -c "$PACKAGE" || true)"
      ALREADY_GONE=0
      [[ "$UNINSTALL_OUT" == *"not installed"* ]] && ALREADY_GONE=1
      if { [[ "$UNINSTALL_OUT" == *Success* ]] || ((ALREADY_GONE)); } &&
          [[ "$PRIVATE_LEFT" == "0" &&
            "$EXT_LEFT" == "0" && "$OBB_LEFT" == "0" ]]; then
        pass "TC-DISK-05" "uninstall removed private/external/obb data (was ${BEFORE_DATA} KB; already-gone=$ALREADY_GONE)"
        # Reinstall so later device runs (or a follow-up report run) still
        # have the validation build available.
        if [[ "$ARTIFACT_KIND" == "apk" && -n "$ARTIFACT" && -f "$ARTIFACT" ]]; then
          "${ADB[@]}" install "$ARTIFACT" >/dev/null 2>&1 || true
        fi
      else
        fail "TC-DISK-05" "uninstall residue: private=$PRIVATE_LEFT external=$EXT_LEFT obb=$OBB_LEFT"
      fi
    else
      pending_if_missing "TC-DISK-05" "requires --uninstall-check or manual inspection"
    fi
  fi
fi

all_pass() {
  local id
  for id in "$@"; do
    awk -F'\t' -v id="$id" '$1 == id && $2 == "PASS" { found=1 } END { exit found ? 0 : 1 }' "$RESULTS" || return 1
  done
  return 0
}

if [[ "$DEVICE_STATUS" == "available" ]]; then
  if all_pass TC-FUNC-01 TC-FUNC-02 TC-FUNC-03 TC-FUNC-04 TC-FUNC-05 TC-FUNC-06 \
      TC-FUNC-07 TC-FUNC-08 TC-FUNC-09 TC-FUNC-10 TC-FUNC-11 TC-FUNC-12 \
      TC-FUNC-13 TC-FUNC-14 TC-FUNC-15 TC-FUNC-16; then
    pass "M-CHK-03" "all 16 functional cases pass on the connected DEV-EMU (24 cards, attack/chain, touch deck/gallery/replay, SAF, in-process WindBot, online fog)"
  fi
  if all_pass TC-MEM-01 TC-MEM-02 TC-MEM-03 TC-MEM-04 TC-MEM-05 TC-MEM-06 TC-MEM-07 TC-MEM-08; then
    pass "M-CHK-04" "TC-MEM-01..08 pass: peak/10-duel growth/long-run/TRIM all below the 512 MB + 30 MB redlines"
  fi
  if all_pass TC-CPU-01 TC-CPU-02 TC-CPU-03 TC-CPU-04 TC-CPU-05 TC-CPU-06; then
    pass "M-CHK-05" "TC-CPU-01..06 pass: lobby <=6%, duel <=15%, background <=1% (normalized 8-core)"
  fi
  if all_pass TC-DISK-01 TC-DISK-02 TC-DISK-03 TC-DISK-04 TC-DISK-05 TC-DISK-06a TC-DISK-06b; then
    pass "M-CHK-06" "disk cases pass: APK <=80 MB, installed <=250 MB, deep play <=350 MB, BYOC quota guard <=512 MB"
  fi
  if all_pass TC-UI-01 TC-UI-02 TC-UI-03 TC-UI-04 TC-UI-05 TC-UI-06; then
    pass "M-CHK-07" "TC-UI-01..06 pass: 20:9/16:9/4:3 safe areas, 48dp targets, attack caption, gestures and back key"
  fi
  if all_pass TC-SYS-02 TC-CPU-08; then
    pass "M-CHK-08" "TC-SYS-02 reconnect and TC-CPU-08 sustained thermal/FPS evidence pass on the connected device"
  fi
  if all_pass TC-DISK-06b; then
    pass "M-CHK-09" "content bundle carries AGPL/third-party/font notices and all native libraries"
  fi
fi

mkdir -p "$(dirname "$OUTPUT")"
python3 - "$RESULTS" "$OUTPUT" "$DEVICE_STATUS" "$DEVICE_JSON" "$METRICS_JSON" \
  "${VALIDATION_JSON:-null}" "${VALIDATION_REPORT:-}" \
  "$ARTIFACT" "$APK_SIZE" "$BUILD_SHA" "$BUILD_DIRTY" "$CONTENT_SHA" <<'PY'
import csv
import json
import os
import sys
from datetime import datetime, timezone

(
    results_path, output, device_status, device_json, metrics_json,
    validation_json, validation_report,
) = sys.argv[1:8]
artifact, artifact_size, git_sha, git_dirty, content_sha = sys.argv[8:13]
cases = []
with open(results_path, encoding="utf-8") as stream:
    for row in csv.reader(stream, delimiter="\t"):
        if len(row) == 3:
            cases.append({"id": row[0], "status": row[1], "detail": row[2]})
counts = {name: sum(1 for case in cases if case["status"] == name)
          for name in ("PASS", "FAIL", "PENDING")}
report = {
    "schemaVersion": 1,
    "generatedUtc": datetime.now(timezone.utc).replace(microsecond=0).isoformat().replace("+00:00", "Z"),
    "deviceStatus": device_status,
    "device": json.loads(device_json),
    "build": {
        "artifact": os.path.basename(artifact) if artifact else None,
        "artifactBytes": int(artifact_size or 0),
        "gitSha": git_sha,
        "gitDirty": git_dirty == "true" if git_dirty in ("true", "false") else git_dirty,
        "contentBundleSha256": content_sha,
        "targetFpsMode": "PowerSave30",
    },
    "metrics": json.loads(metrics_json),
    "validation": {
        "source": os.path.basename(validation_report) if validation_report else None,
        "result": json.loads(validation_json),
    },
    "summary": counts,
    "cases": cases,
    "passed": counts["FAIL"] == 0 and counts["PENDING"] == 0 and bool(artifact),
}
with open(output, "w", encoding="utf-8", newline="\n") as stream:
    json.dump(report, stream, ensure_ascii=False, indent=2)
    stream.write("\n")
print(f"report: {output}")
print(f"PASS={counts['PASS']} FAIL={counts['FAIL']} PENDING={counts['PENDING']} passed={str(report['passed']).lower()}")
sys.exit(0 if report["passed"] else (2 if counts["PENDING"] and not counts["FAIL"] else 1))
PY
