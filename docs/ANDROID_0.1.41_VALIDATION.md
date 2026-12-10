# Android 0.1.41-beta validation

Tested on 2026-12-10 on Xiaomi Redmi 12C (22126RN91Y, aether), Android 17,
arm64-v8a. APK version code 43, package `com.megabonk.nativeport.splittest`.

APK SHA-256:
`db18bd7a6159e69e413d408087466fd1a6e2020159fa4022d1675ed6235626d2`

## Device evidence

- In-place installation over 0.1.39 succeeded with the existing release signing
  certificate. Save and mod files matched their pre-install backups byte-for-byte
  before gameplay; the imported game-data OBB was reused unchanged.
- Launcher, profile loading, main menu, character/map selection and Forest
  gameplay worked. Settings and touch navigation remained usable.
- Virtual USB HID devices created through `/dev/uhid` were recognized by Android
  as a joystick/gamepad and a relative mouse. These were not physical peripherals.
- Left stick and D-pad hat moved the player; neutral stopped the commanded
  movement. Touch movement also worked.
- Recorded relative mouse motion of 7,200 counts in each horizontal direction
  produced continuous camera rotation beyond the screen boundary.
- Pointer capture was RELATIVE during gameplay, UNCAPTURED on pause and HOME,
  and RELATIVE again after returning through Recents and resuming. Level-up
  selection also released and reacquired capture. Removing the virtual devices
  during gameplay paused the game and released capture.
- Right-button press/release was exercised. Automated event tests verify its
  state and release handling; aim behavior still needs reporter confirmation.
- No JNI bridge warnings, exceptions or crash errors were found in the final
  gameplay process log. Test devices were removed afterward.

The first candidate exposed a real-device failure: capture was active but Unity's
parent view retained focus, so the surface did not receive relative motion.
The final activity explicitly focuses the surface and installs its captured
pointer listener before requesting capture. The JVM regression check models the
focus requirement and an existing consuming listener.

## Build and automated checks

- Fresh ARM64 IL2CPP build; packaged library matches the new output and differs
  from 0.1.40. Temporary diagnostic APKs were excluded from release selection.
- Existing release assets are unchanged except managed metadata and Android
  baseline profiles. No OBB is embedded in the APK.
- Android C# assembly and Java activity compiled against real Android 35/Unity APIs.
- 29 JVM event/lifecycle assertions, four Python input-definition tests, and
  Unity AndroidDeviceInputCheck passed. Unity checks include nine movement cases,
  existing input bindings, menu swapping and controller persistence.

## Remaining coverage

Retroid Pocket 4 (#68) and Samsung DeX (#66) require tests on the reporters'
hardware. This run does not establish compatibility with every physical
controller, mouse, desktop mode, chest menu or Android version.
The Redmi Note 13 installation report (#65) still needs its exact installer
error and APK/Android versions. Steam/Droiddeck layout import (#67) remains
unimplemented; existing action-button rebinding is documented separately.
