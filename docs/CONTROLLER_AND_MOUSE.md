# Controller and mouse controls

Choose **Controller** in the launcher's **Controls** tab. In the game's settings,
select a controller action and press the desired button. Jump, Interact, Slide,
Aim, Quick Reset, Map Overlay and Wallrun can be rebound. Triggers are supported;
assigning an occupied button swaps the conflicting action. Menu A/B swapping is
separate from gameplay bindings. Movement and camera sticks are not rebindable.

## Android handheld movement

Version 0.1.41-beta reads Android's left-stick X/Y and D-pad hat/key events directly
alongside Unity's legacy joystick input. This addresses a potential failure path
where a controller's buttons work but its movement axes do not. The #68 reporter
confirmed that movement works on Retroid Pocket 4, while camera and menus still
needed attention.

Version 0.1.45-beta extends that fallback to right-stick camera control and
left-stick/D-pad menu navigation. It recognizes centered Z/RZ and RX/RY right
sticks, preserves camera settings and keyboard navigation, and uses native
neutral samples so stale Unity axes cannot keep the camera or menu moving.
Physical Retroid confirmation is still pending; see
[0.1.45 validation](ANDROID_0.1.45_VALIDATION.md).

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
The #66 reporter confirmed continuous capture/rotation in Samsung DeX on
0.1.41, but reported a keyboard regression. Version 0.1.43 fixes physical
keyboard event routing while the game surface has focus; DeX confirmation of
that follow-up remains pending. See [0.1.43 validation](ANDROID_0.1.43_VALIDATION.md).

The 0.1.41 candidate was tested on a Xiaomi Redmi 12C running Android 17 with
virtual USB HID gamepad and mouse devices routed through Android's input stack.
Left-stick and D-pad movement, continuous mouse rotation in both directions,
touch movement, pause/resume, level-up menus, app switching and device removal
were exercised. Device testing exposed and fixed a surface-focus problem that
prevented captured mouse events from reaching Unity. This is not a substitute
for Retroid Pocket 4 or Samsung DeX testing; those reports remain open.

## Launcher tap / hold rules (0.1.42-beta)

In **Launcher → Controls → Controller tap / hold**, enable custom button rules
and choose A, B, X, Y, LB, RB, LT or RT. Each button has its own **Use custom
rule** switch. Both switches must be on; otherwise the usual in-game binding
is used. A rule replaces only that button's gameplay binding. Menu controls
and other buttons retain their existing behavior.

Choose a normal action and a hold action independently. **Jump** and **Jump
(Ignore Extra Jumps)** are separate choices: the latter uses the game's
`CanBhopJump` check rather than spending an extra airborne jump. Interact,
Slide, Aim, Map overlay, Wallrun and Quick reset are also available. Their
existing gameplay conditions and hold/toggle settings still apply.

- **Start normal action on press:** runs the normal action immediately. Turn
  this off to emit it only when releasing a short press.
- **Keep normal action active during a long hold:** with on-press activation,
  lets the normal action continue alongside the hold action. Otherwise the
  hold action replaces it once the delay expires. An already executed jump
  cannot be undone.
- **Hold delay:** 100–3000 ms before the hold action starts.
- **Repeat the hold action:** alternate a press of 1–2000 ms with a released
  gap of 20–2000 ms. With repeat off, the hold action stays held until release.
  Timing is evaluated on game frames, with at least one frame for each phase;
  it cannot guarantee sub-frame precision or replay missed pulses after a hitch.

For an RB jump/bhop rule, use normal **Jump**, hold **Jump (Ignore Extra Jumps)**,
a 300 ms hold delay, and repeat enabled. Adjust press duration and gap to taste.
Choose normal-on-release if only short taps should perform the normal jump.

**Save** applies the draft; **Cancel** leaves the saved rule untouched. The
master switch can disable all rules without deleting them. Rules are stored
in `controller-activators.json` separately from normal in-game bindings and
reload when the game starts or regains focus. Menus, focus loss, app suspension
and controller disconnects cancel active rules; release the button before
activating it again. The same rules apply to connected controllers using the
standard Android button events and Unity trigger axes; labels use Xbox names.
Digital rules use native Android press/release state so a stale Unity button
state cannot keep a repeat running after release.

This configurator emits gameplay actions, not OS keyboard events. It does not
import Steam layouts or emulate an arbitrary J-key binding. A future importer
would need to translate supported Steam activators and action/key mappings,
report unsupported behavior, and handle device-specific inputs where Android's
standard mapping is insufficient.

Developer checks: `tools/controller-activators-check/run.sh` tests the timing
policy; `config-check.sh` tests launcher schema validation. Their required
compiler/library paths are supplied through the environment variables named in
the scripts. `tools/android-device-input-check/check.py` includes disconnect
and pause invalidation checks.

Device validation (2026-12-10): built with Unity 2023.2.22f1 and installed as
`com.openbonk.controllerrulestest` on the connected iPlay 70 mini Pro. Verified
launcher save/restart persistence, invalid timing rejection without overwriting
saved values, short RB taps, the 300 ms hold transition, repeat/release, blocking
in upgrade menus, release-before-reactivation, and virtual-controller removal.
The device check used a virtual HID controller; physical Retroid/Steam layout
compatibility is not established by this test. The pure timing, JSON schema,
and native event/lifecycle suites pass 29, 20, and 37 checks respectively.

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
