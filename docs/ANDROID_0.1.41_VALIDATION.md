# Android 0.1.41-beta validation

**Follow-up:** controller button releases regressed in gameplay. See the
unreleased fix validation below; the original checks did not cover this path.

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

## Controller release regression follow-up (#71 / #72)

On 2026-12-10, the Xiaomi Redmi 12C reproduced stuck Unity controller buttons
with launcher custom rules disabled. Android reported released keys while
Unity retained RB, A, B and Start. A controller-only virtual HID reproduced the
same failure: RB released correctly before gameplay, then remained held after
entering gameplay. A connected mouse was not required.

The fix forwards controller/D-pad down and up events directly to GameActivity's
native key callbacks, bypassing focused-view dispatch that can consume a key-up.
Each edge is delivered once; ordinary keyboard dispatch and captured mouse
motion retain their existing paths. This fixes normal bindings and menu buttons,
independently of launcher tap/hold rules.

Validated in an isolated `com.openbonk.controllerrulestest` APK on the Xiaomi:

- Repeated RB presses and releases return Unity's raw button mask to zero during
  gameplay, with custom rules disabled.
- A, B and Start release correctly. Start opens pause; A resumes and can select
  an upgrade. RB still works after menu transitions.
- Controller releases work with a virtual mouse attached; relative mouse
  motion rotates the camera. Capture is RELATIVE in gameplay and UNCAPTURED
  during pause and HOME. Menu button press/release also works after returning
  from HOME.
- The Java activity compiles against the real Unity/Android build dependencies.
  All 40 native event/lifecycle assertions pass. Running the new test against
  the previous activity fails on forwarding controller edges through a focused
  surface, confirming that it detects this regression.

Test APK SHA-256:
`21808e1b3b43b9a34fd67f0ac1de0862d3e9c2953bf6e10da99de54a5d487967`

This is an unreleased fix, tested with virtual HID input rather than the
reporters' physical controllers. The diagnostic APK auto-starts a test run and
is not a public release artifact. The normal installed package and saves were
not replaced.

## 0.1.42 public release verification

The controller fix above is included in `v0.1.42-beta` (version code 44), together
with opt-in launcher tap/hold rules. The isolated test APK described above was
not published.

- All 89 targeted checks pass: 40 Android event/lifecycle assertions, 29
  controller timing assertions, and 20 launcher configuration assertions.
- Fresh ARM64 IL2CPP public build, signed with the existing release certificate.
  No controller diagnostic auto-start probe is present. Existing APK assets
  match 0.1.41 except managed metadata and regenerated Android baseline profiles.
- Installed the exact signed release APK over 0.1.41 on the Xiaomi Redmi 12C.
  All 12 save files and 20 mod files matched their pre-upgrade copies byte for
  byte before launching the game.
- The launcher displays 0.1.42-beta and the controller rule settings. Existing
  game data is reused; the version-44 OBB has the expected unchanged SHA-256
  `5e57197c6ed213095b3dc66fb518b9d1cfd6318d8961baed50a7a187383e445d`.
- The public APK reaches the main menu and gameplay. With custom rules disabled,
  virtual controller A/B navigate menus, Start pauses, A resumes, and another
  Start press pauses again. No fatal or managed/JNI exceptions were found in
  the captured game-process log.

Public `OpenBonk.apk`: 64,972,516 bytes. SHA-256:
`09286a3c8899835e868393bb6456e5d018a4a3f22e2cee701966fda24842ae6f`.
Physical controller coverage remains limited to the hardware actually tested;
reporter confirmation on #71/#72 is still requested.
