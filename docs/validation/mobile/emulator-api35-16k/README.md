# Duelverse DEV-EMU validation evidence

This directory records Android emulator evidence only. It does not replace the
DEV-BASE, DEV-HIGH or two-device release gates in
`docs/12-mobile-verification-test-cases.md`.

## Environment

- Device: `emulator-5554`
- Model: `sdk_gphone16k_arm64`
- Android 15 / API 35, ARM64, 8 cores
- Page size: `16384`
- Graphics: Vulkan via `-force-vulkan`

## Validation build

Build:

```sh
DUELVERSE_ANDROID_EXTRA_DEFINES=DUELVERSE_ANDROID_VALIDATION \
DUELVERSE_PLAYER_OUTPUT="$PWD/client/UnityProject/Builds/validation-android/DuelverseValidation.apk" \
DUELVERSE_CLEAN_OUTPUT=1 \
tools/build_android.sh --apk --allow-dirty
```

Run in two phases so that settings persistence survives process termination:

```sh
adb shell "am start -W -n com.duelverse.game/com.unity3d.player.UnityPlayerGameActivity \
  --es unity '-duelverseAndroidValidation -duelverseAndroidDuels 10 \
  -duelverseAndroidTour -duelverseAndroidSettingsPersistence -force-vulkan'"
```

Wait for `DUELVERSE_SETTINGS_RESTART_PHASE1` and let the process exit naturally
so Android finishes flushing PlayerPrefs, then run the same command again. The
second launch writes `DUELVERSE_ANDROID_VALIDATION_RESULT`.

## Results

- Final run: `passed=true` — 10/10 local duels, 584 decisions, 10/10 result panels
- Lobby PSS 265,524 KB to 271,339 KB; growth 5,815 KB (5.7 MB), below +30 MB
- Duel peak PSS 275,907 KB (269.4 MB), below 512 MB
- Deck builder, gallery, replay, in-process WindBot and settings tours all passed
- Deck builder lobby return +2,560 KB, below the +10 MB gate (measured after
  the full TC-MEM-02 cycle: build -> save -> custom-deck duel -> lobby)
- Gallery lobby return +352 KB; replay lobby return 0 KB
- WindBot: 11+ turns, zero child processes
- Settings: 30/60 FPS and Gateway URL survived process restart
- Performance: avgFps 29.97 (target 30), jank 0.0%, CPU normalized avg 3.21% /
  P95 3.98% / peak 6.69% (budget ≤ 20%)
- TC-CPU-05 deck-builder + gallery interaction CPU: avg 2.75% / P95 3.20%
  (16 samples), below the 16% gate
- TC-DISK-04 BYOC quota: DiskQuotaGuard rejected a 601 MB pack ("超过 512 MB
  用户内容配额") and permitted a 10 MB pack
- Runtime log: 0 Unity errors, 0 fatal/ANR events

Fresh-install run (`10-duel-validation-fresh-install.json`, passed=true):

- After `adb uninstall` (TC-DISK-05: no leftover private/external/obb data),
  a fresh reinstall cold-started, unpacked `builtin_content` (~10 MB external
  data) and completed 10/10 duels + full feature tour
- Deck builder lobby return +1,632 KB (1.6 MB) after the TC-MEM-02 full cycle
- Deep-play disk (TC-DISK-03): 10 duels + 25 replay `.dvr` (3.6 MB total) +
  saved decks = 163 MB total app disk, well below the 350 MB gate
- Uninstall cleanup (TC-DISK-05): `adb uninstall` leaves zero residue under
  `/data/user/0`, `/sdcard/Android/data` and `/sdcard/Android/obb`

Graphics backend consistency (TC-SYS-03, DEV-EMU evidence):

- Vulkan run: `10-duel-validation.json` (passed=true), avgFps 30.01, jank 0.0%
- OpenGL ES 3 (`-force-gles3`) run: `10-duel-validation-gles3.json`
  (passed=true), 10/10 duels, avgFps 30.02, jank 0.0%, CPU avg 3.48%
- GLES3 log: 0 Unity errors, 0 missing/pink material, 0 glError / shader errors;
  only normal EGL/vulkan init statistics
- Both backends completed deck builder, gallery, replay, WindBot and settings
  tours with identical feature results

30-minute long-run stability (TC-MEM-07, DEV-EMU evidence):

- Run: `-duelverseAndroidValidation -duelverseAndroidLongRun 30 -force-vulkan`
- 215 consecutive local duels over 30 minutes (2-minute PSS samples)
- Final PSS 303,402 KB (296.3 MB), well below the 480 MB gate
- PSS curve 268 -> 304 MB; trailing slope converged (avg +3.0 MB per
  two-minute sample over the last 5 samples, below the 5 MB gate), no
  monotonic stair-step climb
- Growth 45.8 MB from first to last lobby sample (includes per-duel
  Addressables/arena lifetime churn; the 10-duel TC-MEM-06 growth gate of
  +30 MB still applies to the 10-duel report)
- avgFps 30.07, jank 0.0%, CPU normalized avg 3.15% / P95 3.87% / peak
  6.36% (budget <= 20%); 0 Unity errors, 0 fatal/ANR over 30 minutes
- TC-MEM-07 is auto-graded by `tools/verify_android_adb.sh --longrun-report`

Offline single-player completeness (TC-SYS-05, DEV-EMU evidence):

- `--flight-mode` disables Wi-Fi + mobile data, cold-starts the validation
  build and completes 1 duel + the full tour (deck/gallery/replay/WindBot/
  settings/quota all `passed=true`), then restores network
- 0 Unity errors, 0 fatal/ANR while offline

Formal APK device smoke:

- Cold start 223 ms; lobby PSS 206.1 MB
- Lobby CPU normalized avg 2.25%, peak 2.62%; background 0.03%
- Installed plus data disk 157.8 MB
- 35 PASS / 0 FAIL / 22 PENDING (`passed=false` until physical gates complete)

Files:

- `10-duel-validation.json`: final machine-readable result
- `10-duel-validation.log`: filtered device log for the second launch
- `10-duel-validation-gles3.json` / `.log`: OpenGL ES 3 backend consistency run
- `10-duel-validation-fresh-install.json` / `.log`: uninstall -> reinstall ->
  10-duel validation run (TC-DISK-03/05 evidence)
- `30-min-longrun.json` / `.log`: 30-minute long-run validation
  (`features.longRun.passed=true`, TC-MEM-07 evidence)
- `settings-restart-phase1.log`: filtered first-launch persistence probe
- `validation-build-manifest.json`: validation APK build metadata
- `validation-apk-sha256.txt`: validation APK digest
- `formal-artifacts-sha256.txt`: release APK and AAB digests
- `evidence-sha256.txt`: digests for the archived evidence files

Formal release reports are stored one directory above:

- `android-verification-report-emulator.json`: 35 PASS / 0 FAIL / 22 PENDING
- APK static report: 7 PASS / 0 FAIL / 57 PENDING
- AAB static report: 6 PASS / 0 FAIL / 58 PENDING

All reports remain `passed=false` until the physical-device matrix is complete.

## Final DEV-EMU host-GPU pass (2026-12-13)

The final T-M.12 pass runs the emulator with `-gpu host` (Apple M1 Pro Metal
through the Android emulator's Vulkan/OpenGL translator) instead of
SwiftShader. This is the profile that reproduces the original 30 FPS baseline;
software rendering is recorded separately below as a fill-rate diagnostic.

- Device: `emulator-5554`, `sdk_gphone16k_arm64`, Android 15 / API 35, 8 cores,
  2400x1080 @ 420 dpi, 16KB pages, Vulkan, host GPU.
- Build: validation APK with `DUELVERSE_ANDROID_VALIDATION`.
- 10 duels + full feature tour: `passed=true`, 10/10 duels, 415 decisions,
  10/10 result panels, PSS growth 18,145 KB (17.7 MB), peak 263,120 KB
  (257.0 MB), duel peak 285,739 KB (279.0 MB).
- Performance: avgFps 29.99, jank 0.045%, normalized CPU avg 3.54% / P95 4.86%
  / peak 7.04%, deck+gallery UI CPU avg 2.87%, idle duel CPU 2.77%.
- WindBot: 11 turns / 432 decisions, in-process, zero child processes.
- UI (`TC-UI-01/03/04/05`): 20:9 hole-cutout, 16:9 and 4:3 reports all pass;
  0 clipped controls, 0 fitters outside `Screen.safeArea`, min touch target
  47.9 dp (20:9 420 dpi), attack preview 130 px above the finger, gallery
  pinch/rotation/reset and replay free-camera reset pass.
- Rotation (`TC-UI-02`): LandscapeLeft/Right both observed, safe area changed,
  portrait request stayed landscape.
- SAF (`TC-FUNC-13`): real `ACTION_OPEN_DOCUMENT` picker, `byoc_test` imported,
  card 90000025 searched/added/saved and deployed as a Tier 3 hologram.
- Online (`TC-FUNC-14/15`): two authoritative clients, 112/95 decisions,
  6 hidden enemy cards per seat, 0 leaked card codes.
- Reconnect (`TC-SYS-02`): 60-second TCP blackhole + Home background, resumed
  1.48 s after foreground, gateway replayed/resynced sequence 2 -> 3, duel
  completed.
- TRIM (`TC-MEM-08`): `RUNNING_CRITICAL` observed through the Android
  ComponentCallbacks2 bridge, session alive and duel completed.
- 30-minute long-run (`TC-MEM-07`/`TC-CPU-08`): 194 consecutive duels, final
  PSS 307,116 KB (299.9 MB), growth 49,774 KB, tailFps 30.0, jank 0.0%,
  normalized CPU avg 3.39% / P95 4.25% / peak 7.38%. The emulator battery API
  reports a fixed 25.0 C; this is DEV-EMU evidence, not a thermal-chamber
  signature.
- Full verifier: **63 PASS / 0 FAIL / 1 PENDING**
  (`docs/validation/mobile/android-verification-report-final.json`). The only
  pending case is `TC-CPU-07` (1080p smooth-60 measured 38.4 FPS; DEV-HIGH
  120 Hz physical device remains the signing gate). `M-CHK-02` ~ `M-CHK-09`
  pass from this evidence; `M-CHK-01` (clean commit / dual-endpoint package
  SHA) and `M-CHK-10` (DEV-BASE/DEV-A15 archive) remain formal manual items.

Release artifacts rebuilt from the final worktree: APK `55,808,551` bytes
(SHA-256 `6bc56f38decea7ee0253508754ef817c3245a1749ecc77e15843e9ee49bb3270`),
AAB `54,687,710` bytes (SHA-256
`683573d10bd174c6c12a74b2c497b4dfe11c8c9e22c6baa2ea127eafee514167`).
Validation APK: `55,959,451` bytes (SHA-256
`ade4b6c59b27b181efd30bcf5a4318bc983ad819164307ba47e26ad26b475d6c`).

Evidence files: `10-duel-validation-settings.json` (10-duel + tour + settings
restart), `10-duel-validation-final.json`, `ui-20x9.json`, `ui-16x9.json`,
`ui-4x3.json`, `ui-rotation.json`, `saf-report.json`, `online-report.json`,
`online-peer-report.json`, `online-reconnect-report.json`, `trim-report.json`,
`longrun-final.json`, `smooth60-final.json`,
`10-duel-validation-gles3.json` / `.log`. The final gate report is
`../android-verification-report-final.json` (63 PASS / 0 FAIL / 1 PENDING).

## MuMu Player attempt (2026-12-13)

- Installed app: `/Applications/MuMuPlayer.app`, version `1.10.10`; device `#0`
  is configured as arm64 QEMU (`libqemu-aarch64-softmmu.dylib`), 4 vCPU / 4 GB,
  2560x1440 @ 360 DPI.
- `mumu-cli open 0` returned `ManagerAndroPlayError.userUnauthroized`; the GUI
  play button raised the sheet **"请先购买 SVIP 会员 / 您的 SVIP 会员权益已过期，
  继续使用请先购买。"** No VM boots, so no ADB serial appears and the APK cannot
  be installed. This is a MuMu subscription gate, not an ABI/API failure.
- MuMu cannot replace the DEV-HIGH/DEV-BASE physical signatures even after
  activation: its battery/thermal values are virtual and its kernel page size is
  not the 16 KB target (to be confirmed after boot). It can only provide
  supplementary performance/API coverage. The existing AOSP AVD remains the
  source of the 63 PASS / 0 FAIL / 1 PENDING DEV-EMU evidence.

## Android Studio AVD

The proper Android Studio 2026.2 SDK/emulator run (Pixel 6, API 35, arm64, 16 KB
pages, 8 vCPU / 6 GB) is documented in
[`../android-studio-avd/README.md`](../android-studio-avd/README.md). Its clean
1-duel + full-tour report is `passed=true` (29.98 FPS / 0% jank, smooth60
33.77 FPS); 10/10 duels also pass. The old AOSP AVD remains the source of the
63 PASS / 0 FAIL / 1 PENDING gate report because its full probe set is complete.
