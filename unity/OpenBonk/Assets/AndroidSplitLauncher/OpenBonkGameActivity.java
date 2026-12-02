package com.megabonk.launcher;

import android.content.pm.PackageManager;
import android.os.Build;
import android.util.Log;
import android.view.MotionEvent;
import android.view.accessibility.AccessibilityEvent;
import android.view.accessibility.AccessibilityNodeProvider;

import com.unity3d.player.UnityPlayerGameActivity;

public final class OpenBonkGameActivity extends UnityPlayerGameActivity {
    private boolean menuReady;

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
