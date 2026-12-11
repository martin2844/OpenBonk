# Android 0.1.43 keyboard regression validation

On 2026-12-11, the reporter on [#66](https://github.com/martin2844/OpenBonk/issues/66#issuecomment-7614348869)
confirmed continuous mouse rotation in Samsung DeX on 0.1.41, but reported
broken WASD/Escape and an Up Arrow release that did not stop movement.

## Cause and change

Pointer capture requires focusing the game surface. That surface can consume
keyboard events before GameActivity delivers them to Unity. The 0.1.42 fix
bypassed view dispatch for controller events only. Physical keyboard down/up
now also reach GameActivity's native callbacks directly while the game surface
owns focus, including menus after pointer capture is released. Keyboard arrows
do not populate the controller fallback state or activate custom button rules.

System keys, soft-keyboard events, ACTION_MULTIPLE, unknown input sources and
keyboard events directed at another focused view retain normal Android dispatch.
Controller and captured mouse handling retain their existing paths.

## Automated checks

`tools/android-device-input-check/check.py`: **86 assertions pass**. The new
keyboard-edge test fails against the 0.1.42 activity before the fix. Tests cover
WASD, Escape, arrows and Space, repeated down events, exactly-once releases with
capture on/off, and the dispatch exclusions above. Existing controller,
relative-mouse and lifecycle tests still pass. Gradle compiles the activity
against the actual Unity/Android dependencies.

## Xiaomi device checks

Tested the signed public APK on Xiaomi Redmi 12C (22126RN91Y), Android 17, using
virtual USB HID keyboard, mouse and gamepad devices through Android's input
stack. This is not a Samsung DeX hardware test.

- Reproduced an unresponsive Escape key during gameplay in the public 0.1.42 APK.
- In 0.1.43, W moves the player, and Up Arrow moves then stops after release;
  screenshots several game seconds apart show the same stationary scene after
  release. A/S/D press/release events were also exercised during gameplay.
- Escape pauses repeatedly; Enter resumes. These work after an upgrade menu,
  after restarting a run, and after HOME/return through Android Recents.
- Android reports RELATIVE pointer capture in gameplay and UNCAPTURED while
  paused. Mouse movement rotates the camera after keyboard-driven resume.
- Controller A resumes and Start pauses again with the keyboard/mouse attached.
- No fatal, NullReferenceException or AndroidJavaException entries were found
  in the captured game-process log.

## Release and upgrade integrity

- Version `0.1.43-beta`, version code **45**, package
  `com.megabonk.nativeport.splittest`, existing beta signing certificate.
- Installed over 0.1.42. All 12 save files and 20 mod files matched their
  pre-install copies byte for byte before launching the updated game.
- Version-45 OBB reused existing data and matches SHA-256
  `5e57197c6ed213095b3dc66fb518b9d1cfd6318d8961baed50a7a187383e445d`.
- Java-only fix: IL2CPP library and game assets match 0.1.42 byte for byte.
  Gradle rebuilt the GameActivity/swappy bridge libraries; their loadable ELF
  sections match 0.1.42 except build IDs (other differences are debug data).
  The Android execution profile was regenerated. No OBB or diagnostic probe
  is embedded in the APK.
- APK size: **64,972,516 bytes**. SHA-256:
  `62e50d57f53b324afe016e615efce70056359b4b9b98397af70278a3fc25f0e2`.

## Open issue follow-up

All six open issues were reviewed on 2026-12-11:

- #66: mouse capture confirmed by reporter; this release addresses the new
  keyboard regression. DeX confirmation remains required.
- #68: reporter confirms left-stick/D-pad movement on 0.1.41, but right-stick
  camera and menu navigation remain broken on Retroid Pocket 4. This separate
  axis-routing issue is not claimed fixed by the keyboard change.
- #71 / #72: controller release fix shipped in 0.1.42; reporter confirmation is
  still pending. #71 was updated with the available fix.
- #67: launcher tap/hold settings shipped in 0.1.42; configuration instructions
  were posted. Steam/Droiddeck layout import remains unimplemented.
- #65: installation-error details are still missing; no new reporter reply.
