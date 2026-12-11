package com.megabonk.launcher;

import android.content.pm.PackageManager;
import android.os.Build;
import android.util.Log;
import android.view.MotionEvent;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.hardware.input.InputManager;
import android.os.Bundle;
import android.view.accessibility.AccessibilityEvent;
import android.view.accessibility.AccessibilityNodeProvider;

import com.unity3d.player.UnityPlayerGameActivity;

public final class OpenBonkGameActivity extends UnityPlayerGameActivity {
    private boolean menuReady;
    // UI thread writes; UnityMain reads a coherent snapshot once per frame.
    private final Object inputLock = new Object();
    private float stickX, stickY, lookX, lookY, hatX, hatY, mouseX, mouseY;
    private boolean controllerAxes, controllerLookAxes;
    private int controllerId = -1, mouseButtons, controllerRevision, controllerButtons;
    private boolean dpadLeft, dpadRight, dpadUp, dpadDown, pointerCaptured;
    private boolean captureWanted, captureRequested;
    private InputManager inputManager;
    private final InputManager.InputDeviceListener devices = new InputManager.InputDeviceListener() {
        public void onInputDeviceAdded(int id) { }
        public void onInputDeviceChanged(int id) { clearController(id); }
        public void onInputDeviceRemoved(int id) { clearController(id); }
    };

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        inputManager = (InputManager)getSystemService(INPUT_SERVICE);
        if (inputManager != null) inputManager.registerInputDeviceListener(devices, null);
    }

    private void clearController(int id) {
        synchronized (inputLock) {
            controllerRevision++;
            if (id != controllerId) return;
            stickX = stickY = lookX = lookY = hatX = hatY = 0;
            controllerAxes = controllerLookAxes = false;
            controllerButtons = 0;
            dpadLeft = dpadRight = dpadUp = dpadDown = false;
            controllerId = -1;
        }
    }

    @Override public boolean dispatchGenericMotionEvent(MotionEvent event) {
        if (event.isFromSource(InputDevice.SOURCE_JOYSTICK) && event.getActionMasked() == MotionEvent.ACTION_MOVE) {
            synchronized (inputLock) {
                if (controllerId != event.getDeviceId()) clearController(controllerId);
                controllerId = event.getDeviceId();
                stickX = event.getAxisValue(MotionEvent.AXIS_X);
                stickY = -event.getAxisValue(MotionEvent.AXIS_Y);
                InputDevice device = event.getDevice();
                int rightX = MotionEvent.AXIS_Z, rightY = MotionEvent.AXIS_RZ;
                if (!centeredAxis(device, rightX) || !centeredAxis(device, rightY)) {
                    rightX = MotionEvent.AXIS_RX; rightY = MotionEvent.AXIS_RY;
                }
                controllerLookAxes = centeredAxis(device, rightX) && centeredAxis(device, rightY);
                lookX = controllerLookAxes ? event.getAxisValue(rightX) : 0;
                lookY = controllerLookAxes ? event.getAxisValue(rightY) : 0;
                controllerAxes = true;
                hatX = event.getAxisValue(MotionEvent.AXIS_HAT_X);
                hatY = -event.getAxisValue(MotionEvent.AXIS_HAT_Y);
            }
        }
        // Preserve Unity's trigger, button and menu handling.
        return super.dispatchGenericMotionEvent(event);
    }

    private static boolean centeredAxis(InputDevice device, int axis) {
        InputDevice.MotionRange range = device == null ? null : device.getMotionRange(axis, InputDevice.SOURCE_JOYSTICK);
        // Do not mistake a one-sided trigger range for a right stick.
        return range != null && range.getMin() < 0 && range.getMax() > 0;
    }

    @Override public boolean dispatchKeyEvent(KeyEvent event) {
        int code = event.getKeyCode();
        boolean controller = event.isFromSource(InputDevice.SOURCE_GAMEPAD) || event.isFromSource(InputDevice.SOURCE_DPAD)
                || event.isFromSource(InputDevice.SOURCE_JOYSTICK);
        if (controller) {
            int button = code == KeyEvent.KEYCODE_BUTTON_A ? 0 : code == KeyEvent.KEYCODE_BUTTON_B ? 1
                : code == KeyEvent.KEYCODE_BUTTON_X ? 2 : code == KeyEvent.KEYCODE_BUTTON_Y ? 3
                : code == KeyEvent.KEYCODE_BUTTON_L1 ? 4 : code == KeyEvent.KEYCODE_BUTTON_R1 ? 5
                : code == KeyEvent.KEYCODE_BUTTON_L2 ? 6 : code == KeyEvent.KEYCODE_BUTTON_R2 ? 7 : -1;
            if (button >= 0) synchronized (inputLock) {
                if (controllerId != -1 && controllerId != event.getDeviceId()) clearController(controllerId);
                controllerId = event.getDeviceId();
                if (event.getAction() == KeyEvent.ACTION_DOWN && event.getRepeatCount() == 0) controllerButtons |= 1 << button;
                else if (event.getAction() == KeyEvent.ACTION_UP) controllerButtons &= ~(1 << button);
            }
            if (code >= KeyEvent.KEYCODE_DPAD_UP && code <= KeyEvent.KEYCODE_DPAD_RIGHT) {
                synchronized (inputLock) {
                    if (controllerId != event.getDeviceId()) clearController(controllerId);
                    controllerId = event.getDeviceId();
                    boolean down = event.getAction() == KeyEvent.ACTION_DOWN;
                    if (code == KeyEvent.KEYCODE_DPAD_LEFT) dpadLeft = down;
                    if (code == KeyEvent.KEYCODE_DPAD_RIGHT) dpadRight = down;
                    if (code == KeyEvent.KEYCODE_DPAD_UP) dpadUp = down;
                    if (code == KeyEvent.KEYCODE_DPAD_DOWN) dpadDown = down;
                }
            }
        }
        // Pointer capture leaves the game surface focused even after release.
        // That surface can consume physical keyboard events as well as controller
        // events. Bypass it for both edges, including in menus after capture ends.
        // Leave IME input, system keys and other focused views on Android's path.
        boolean keyboard = event.isFromSource(InputDevice.SOURCE_KEYBOARD)
                && (event.getFlags() & KeyEvent.FLAG_SOFT_KEYBOARD) == 0 && !event.isSystem()
                && mSurfaceView != null && mSurfaceView.hasFocus();
        if (controller || keyboard) {
            if (event.getAction() == KeyEvent.ACTION_DOWN) return super.onKeyDown(code, event);
            if (event.getAction() == KeyEvent.ACTION_UP) return super.onKeyUp(code, event);
        }
        return super.dispatchKeyEvent(event);
    }

    public int getOpenBonkControllerButtons() { synchronized (inputLock) { return controllerButtons; } }

    public int getOpenBonkControllerRevision() { synchronized (inputLock) { return controllerRevision; } }

    public float[] pollOpenBonkInput() {
        synchronized (inputLock) {
            float dx = dpadLeft == dpadRight ? 0 : dpadLeft ? -1 : 1;
            float dy = dpadUp == dpadDown ? 0 : dpadUp ? 1 : -1;
            float[] result = { stickX, stickY, Math.abs(dx) > Math.abs(hatX) ? dx : hatX,
                Math.abs(dy) > Math.abs(hatY) ? dy : hatY, mouseX, mouseY,
                pointerCaptured ? 1 : 0, (mouseButtons & MotionEvent.BUTTON_SECONDARY) != 0 ? 1 : 0,
                lookX, lookY, controllerAxes ? 1 : 0, controllerLookAxes ? 1 : 0 };
            mouseX = mouseY = 0;
            return result;
        }
    }

    public void setOpenBonkPointerCapture(boolean wanted) {
        runOnUiThread(() -> { captureWanted = wanted; updatePointerCapture(); });
    }

    private void updatePointerCapture() {
        if (Build.VERSION.SDK_INT < 26 || mSurfaceView == null) return;
        boolean wanted = captureWanted && hasWindowFocus() && !isFinishing();
        if (wanted == captureRequested) return;
        captureRequested = wanted;
        if (wanted) {
            // GameActivity initially focuses its parent FrameLayout. Captured
            // events go to the focused view, not necessarily the requesting
            // view, so make our handler the focused recipient first.
            mSurfaceView.setFocusableInTouchMode(true);
            mSurfaceView.requestFocus();
            mSurfaceView.setOnCapturedPointerListener((view, event) -> mSurfaceView.onCapturedPointerEvent(event));
            mSurfaceView.requestPointerCapture();
        }
        else {
            mSurfaceView.releasePointerCapture();
            synchronized (inputLock) { mouseX = mouseY = 0; mouseButtons = 0; pointerCaptured = false; }
        }
    }

    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        if (!focused) clearController(controllerId);
        updatePointerCapture();
    }

    @Override protected void onPause() {
        captureWanted = false;
        updatePointerCapture();
        clearController(controllerId);
        super.onPause();
    }

    @Override protected void onDestroy() {
        if (inputManager != null) inputManager.unregisterInputDeviceListener(devices);
        super.onDestroy();
    }

    @Override protected String updateUnityCommandLineArguments(String commandLine) {
        // The Redmi 12C (aether) was verified with Unity's Vulkan graphics jobs.
        if (!"Xiaomi".equalsIgnoreCase(Build.MANUFACTURER) || !"aether".equals(Build.DEVICE)
                || !getPackageManager().hasSystemFeature(PackageManager.FEATURE_VULKAN_HARDWARE_VERSION)) {
            return commandLine;
        }
        if (commandLine != null && (commandLine.contains("-force-gfx-") || commandLine.contains("-force-gles"))) {
            return commandLine;
        }
        final String graphicsJobs = "-force-gfx-jobs native";
        Log.i("OpenBonk", "Enabling native graphics jobs on " + Build.DEVICE);
        return commandLine == null || commandLine.isEmpty() ? graphicsJobs : commandLine + " " + graphicsJobs;
    }

    @Override protected InputEnabledSurfaceView createSurfaceView() {
        return new InputEnabledSurfaceView(this) {
            @Override public void onPointerCaptureChange(boolean captured) {
                super.onPointerCaptureChange(captured);
                synchronized (inputLock) {
                    pointerCaptured = captured;
                    mouseX = mouseY = 0;
                    mouseButtons = 0;
                }
            }

            @Override public boolean onCapturedPointerEvent(MotionEvent event) {
                synchronized (inputLock) {
                    if (!pointerCaptured) return false;
                    if (event.getActionMasked() == MotionEvent.ACTION_MOVE) {
                        for (int i = 0; i < event.getHistorySize(); i++) {
                            mouseX += event.getHistoricalX(i);
                            mouseY += event.getHistoricalY(i);
                        }
                        mouseX += event.getX(); mouseY += event.getY();
                    }
                    mouseButtons = event.getButtonState();
                }
                return true;
            }

            @Override public AccessibilityNodeProvider getAccessibilityNodeProvider() {
                // Unity's provider can call into scripting before UnityMain has initialized it.
                return menuReady ? super.getAccessibilityNodeProvider() : null;
            }

            @Override public boolean dispatchHoverEvent(MotionEvent event) {
                // Unity's accessibility delegate also runs a native hit test on hover.
                return menuReady && super.dispatchHoverEvent(event);
            }
        };
    }

    void markMenuReady() {
        runOnUiThread(() -> {
            if (menuReady || isFinishing() || isDestroyed()) return;
            menuReady = true;
            mSurfaceView.sendAccessibilityEvent(AccessibilityEvent.TYPE_WINDOW_CONTENT_CHANGED);
        });
    }
}
