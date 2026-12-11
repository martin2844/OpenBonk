# Android 0.1.45 controller-axis validation

[#68](https://github.com/martin2844/OpenBonk/issues/68) reports working left-stick
and D-pad movement on Retroid Pocket 4, but missing right-stick camera input
and menu navigation. The reporter uses Controller mode without a touch overlay.

## Change

The native Android fallback previously supplied gameplay movement only. Camera
and menu navigation depended on Unity's device-specific joystick mappings.

- Native snapshots now include right-stick values and separate availability
  flags for movement/menu axes and camera axes.
- The right stick uses Android Z/RZ, or RX/RY when the standard pair is absent.
  Both axes must have centered ranges; one-sided trigger ranges are rejected.
  Unsupported right-stick layouts retain the Unity camera fallback.
- Camera input uses the native right stick when available, including neutral
  samples. Existing sensitivity, inversion, smoothing, touch and mouse handling
  stay in the camera action path. A 0.2 per-axis dead zone matches existing look
  axis configuration.
- Both game-specific UI actions and Unity's StandaloneInputModule receive native
  left-stick/D-pad navigation. Keyboard arrows/WASD remain available, including
  the chest setting that excludes A/D while retaining arrows and controllers.
- Stale Unity axes cannot override a native neutral sample, double navigation,
  or synthesize an axis-button menu step. Unity's normal vector/direction repeat
  handling still controls held navigation.
- Focus loss, app pause, controller removal and replacement clear native look
  alongside movement. The previous keyboard/controller key-release fixes remain.

## Automated checks

`tools/android-device-input-check/check.py`: **109 assertions pass**. Tests cover
both right-stick axis pairs, centered-range validation, trigger rejection,
neutral/held samples, device changes, disconnects, focus loss and keyboard/mouse
regressions. The suite rejects the released 0.1.43 activity.

Unity `AndroidDeviceInputCheck.Run` passes movement/dead-zone checks, native
camera action routing, menu routing with missing or stale Unity axes, keyboard
arbitration, chest A/D restrictions and actual BaseInput override queries.
Existing binding, A/B menu swap and controller persistence checks also pass.
The final export compiles the production Android path with Unity 2023.2.22f1.

## Coverage limits

The connected device is a Xiaomi Redmi 12C, not the reporter's Retroid Pocket 4.
Standard and RX/RY virtual HID controllers already expose camera input through
Unity on the Xiaomi baseline. Thus this does not reproduce the Retroid's exact
failure: tests explicitly exercise missing/stale legacy mappings, and device
checks validate the new native path. Reporter confirmation remains required.

## Signed APK and device checks

The public ARM64 APK was rebuilt with the leaderboard submission queue from
0.1.44, signed with the existing beta certificate, and installed over 0.1.43
on the Xiaomi Redmi 12C (Android 17), without uninstalling.

- Package `com.megabonk.nativeport.splittest`, version `0.1.45-beta`, code **47**.
- Saves and installed mods were byte-for-byte identical immediately after upgrade.
- Standard Z/RZ virtual HID: D-pad moves main-menu focus from Play to Unlocks;
  left stick moves it to Quests. Neutral samples stop repeat navigation.
- Right-stick horizontal and vertical input rotates the in-game camera; the
  released stick leaves the view stationary after smoothing settles.
- Start opens pause, D-pad navigates to Map, left stick navigates back, and A
  resumes gameplay.
- Replacing the controller with an RX/RY-only virtual HID also permits camera
  yaw/pitch and left-stick pause-menu navigation. These are Android UHID events,
  not shell key events or an injected game probe.
- No fatal errors, JNI input failures or null-reference exceptions were found
  for the game process during these checks. The game was stopped after testing.
- Installed game-data OBB SHA-256 remains
  `5e57197c6ed213095b3dc66fb518b9d1cfd6318d8961baed50a7a187383e445d`.
- Compared with the published 0.1.44 APK, only managed metadata and Android
  execution profiles changed under `assets/`. Native IL2CPP was freshly built;
  metadata includes the controller fallback and leaderboard queue. No OBB or
  controller QA probes are embedded in the APK.

APK size: **64,980,708 bytes**. SHA-256:
`5395fe7692e4f2b4e3cd7072b1dc557bf802af41835f5a5c4e35edbc9968a99a`.
