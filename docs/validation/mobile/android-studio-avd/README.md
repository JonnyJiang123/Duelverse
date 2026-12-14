# Android Studio AVD validation (Android Studio 2026.2, Apple M1 Pro)

## Toolchain

- IDE: `/Applications/Android Studio.app` 2026.2, arm64 JBR 25.0.4.1.
- SDK: `~/Library/Android/sdk` (Android Studio SDK; emulator 37.3.10, platform-tools 37.0.3, build-tools 36.0.0).
- The 7 GB 16 KB system image is shared from the Unity SDK to avoid a duplicate copy:
  `~/Library/Android/sdk/system-images -> .../AndroidPlayer/SDK/system-images`,
  `~/Library/Android/sdk/platforms/android-35 -> .../AndroidPlayer/SDK/platforms/android-35`.
- AVD: `Duelverse_Studio_API35_16K` (Pixel 6, API 35 `google_apis_ps16k`, arm64,
  8 vCPU / 6 GB, 1080x2400 @ 420 dpi). Created with the Android Studio SDK root;
  launched with the Android Studio emulator and `-gpu host`.

Verified on boot:

```text
ro.build.version.sdk = 35
ro.product.cpu.abi   = arm64-v8a
getconf PAGE_SIZE    = 16384
wm size              = 1080x2400, density 420
```

## Results

- `studio-sdk-1-duel-tour-2.json`: **passed=true**, 1/1 duel, 81 decisions,
  lobby PSS 259,558 KB, duel peak 285,354 KB, `avgFps 29.98`, `jank 0.0%`,
  `smooth60 33.77 FPS`. All tour features passed (deck/gallery/replay/windbot/
  settings/performance/mechanics/lobby/hand/area/attack/peak). This run was
  performed after quitting the IDE.
- `studio-10-duel.json`: **10/10 duels**, 409 decisions, PSS growth 14,249 KB,
  duel peak 266,601 KB, `avgFps 29.91`, `jank 0.0%`. `passed=false` only because
  the tour was not requested and the report's tour-feature defaults are false.
- `studio-sdk-10-duel-tour.json`: 10/10 duels, 626 decisions, all functional tour
  features passed, but `performance` failed (`avgFps 27.16`, `jank 0.91%`) while
  Android Studio was indexing the Duelverse project at ~640% CPU. After quitting
  the IDE, the 1-duel+tour run above returned to 29.98 FPS / 0% jank. Keep the IDE
  closed during performance/thermal measurements.
- `studio-ui.json` + `studio-ui.log`: UI probe **passed** at 2400x1080 @ 420:
  9 surfaces, 89 interactables, **0 undersized, 0 clipped, 0 fitters outside**,
  min touch **47.9 dp**, gestures/attack caption (+130 px)/gallery pinch-reset/
  replay free-camera all true.
- `studio-rotation.log`: rotation probe failed on this AVD because the emulator
  did not cycle LandscapeLeft/LandscapeRight and the safe area never changed
  (`landscapeOnly=true bothLandscapes=false safeAreaChanged=false`). This is an
  emulator rotation limitation; the API35 16K AVD rotation evidence remains
  `emulator-api35-16k/ui-rotation.json`.
- `studio-lobby.png`: release APK running on the Android Studio AVD.

## Remaining gate

`TC-CPU-07` still requires a DEV-HIGH 120 Hz physical device: the 1080p smooth-60
probe reached only 33.77 FPS on this AVD. Android Studio's emulator improves the
developer loop, not the physical 60 FPS/thermal signature.
