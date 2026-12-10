# Controller and mouse controls

Choose **Controller** in the launcher's **Controls** tab. In the game's settings,
select a controller action and press the desired button. Jump, Interact, Slide,
Aim, Quick Reset, Map Overlay and Wallrun can be rebound. Triggers are supported;
assigning an occupied button swaps the conflicting action. Menu A/B swapping is
separate from gameplay bindings. Movement and camera sticks are not rebindable.

## Android handheld movement

Version 0.1.41-beta reads Android's left-stick X/Y and D-pad hat/key events directly
alongside Unity's legacy joystick input. This addresses a potential failure path
where a controller's buttons work but its movement axes do not. It does not
establish that the Retroid Pocket 4 report is fixed on that device yet.

If movement still fails, report the exact OpenBonk version, Android version,
controller model, handheld controller mode, whether left/right sticks work, and
whether the D-pad works in menus versus gameplay. Test without a touchscreen
mapping overlay so it does not intercept the physical controller.

## Samsung DeX and physical mice

Version 0.1.41-beta requests native Android pointer capture during active gameplay.
Captured relative movement feeds the camera, and the right mouse button still
aims. Pause, encounter menus, cutscenes, death and loss of focus release capture.
Touchscreen and controller camera input remain available.

Device validation should include continuous 360-degree rotation in both
directions, right-button aiming, pause/resume, chest and level-up menus,
switching apps, disconnecting the mouse, and returning to the main menu.
Samsung DeX hardware validation is still required.

The 0.1.41 candidate was tested on a Xiaomi Redmi 12C running Android 17 with
virtual USB HID gamepad and mouse devices routed through Android's input stack.
Left-stick and D-pad movement, continuous mouse rotation in both directions,
touch movement, pause/resume, level-up menus, app switching and device removal
were exercised. Device testing exposed and fixed a surface-focus problem that
prevented captured mouse events from reaching Unity. This is not a substitute
for Retroid Pocket 4 or Samsung DeX testing; those reports remain open.

## Steam layouts

OpenBonk does **not** import Steam Input or Droiddeck layouts. Its current
configurator covers the action buttons listed above. Recreate simple button
assignments manually; Steam action sets, layers, chords, gyro, trackpads and
keyboard/mouse emulation cannot be represented by these bindings. A Steam
profile is not an OpenBonk save/profile ZIP and should not be imported as one.

For an importer feature request, provide the export format and a minimal layout
example containing only controller bindings (remove account identifiers and
other personal data). An importer needs explicit supported mappings, a preview
of unsupported bindings and a way to cancel without replacing existing controls.
Steam layout import remains a separate, unimplemented feature request (#67).

## Developer checks

Run `python3 tools/android-device-input-check/check.py` with a JDK on PATH (or
set `OPENBONK_JAVAC` and `OPENBONK_JAVA`). It exercises the real activity against
small Android/Unity fakes: event forwarding, stick/hat/key input, disconnects,
focus, relative-motion history, button release and capture lifecycle.

In a prepared Unity workspace, run `AndroidDeviceInputCheck.Run` in batch mode.
It checks movement composition and runs the existing input bindings, menu swap
and controller persistence checks. Compile the Android player C# assembly and
the Java activity against the real Android/Unity APIs as well; the JVM fakes
alone cannot detect API mismatches or prove physical-device compatibility.
